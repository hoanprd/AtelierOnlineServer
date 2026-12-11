using System.Collections.Concurrent;
using System.Text.Json;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed class PlayerGameState
{
    public long NextItemId { get; set; } = 1000;
    public long NextRoomId { get; set; } = 10000;
    public PartyInfoData Party { get; set; } = new();
    public InventoryListData Inventory { get; set; } = new();
    public WealthListData Wealth { get; set; } = new();
    public UnlockGateListData Gates { get; set; } = new();
    public UnlockAreaListData Areas { get; set; } = new();
    public AlchemyUserInfoData Alchemy { get; set; } = new();
    public List<RecipeInfoData> Recipes { get; set; } = [];
    public List<PresentInfoData> Presents { get; set; } = [];
    public List<QuestDetailData> Quests { get; set; } = [];
}

/// <summary>
/// Manages persistent per-player gameplay progression (Party, Inventory, Wealth,
/// Recipes, Quests, Presents, Field spots, Battles, Alchemy, Forge, and Gacha)
/// for Atelier Online JP v3.15.3 Tutorial through Chapter 1 / Chapter 2 unlock.
/// </summary>
public sealed class PlayerStateService
{
    private const string SpawnListDir = @"E:\PostGitHub\atelier_online_data_unpack\public\jp\export\SpawnList";
    private const string EnemyMasterPath = @"E:\PostGitHub\atelier_online_data_unpack\public\jp\export\master\enemy.json";
    private const string AreaDetailMasterPath = @"E:\PostGitHub\atelier_online_data_unpack\public\jp\export\master\areaDetail.json";
    private const string ItemMasterPath = @"E:\PostGitHub\atelier_online_data_unpack\public\jp\export\master\item.json";
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };
    private static readonly Lazy<(HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind)> EnemyLookup = new(LoadEnemyLookup);
    private static readonly Lazy<Dictionary<int, int[]>> AreaDropsLookup = new(LoadAreaDropsLookup);
    private static readonly Lazy<Dictionary<int, int>> ItemCategoryLookup = new(LoadItemCategoryLookup);

    private sealed class FieldSessionState
    {
        public HashSet<int> PickedSpots { get; } = [];
        public HashSet<int> ActivatedGimmicks { get; } = [];
        public HashSet<int> KilledEnemies { get; } = [];
    }

    private readonly PlayerDatabase _db;
    private readonly object _lock = new();
    private readonly Dictionary<long, PlayerGameState> _states = new();
    private readonly ConcurrentDictionary<long, int> _roomToArea = new();
    private readonly ConcurrentDictionary<long, int> _playerCurrentArea = new();
    private readonly ConcurrentDictionary<(long PlayerId, int AreaId), FieldSessionState> _fieldSessions = new();
    private readonly ConcurrentDictionary<long, DateTime> _fairyPowderExpiryUtc = new();
    private readonly ConcurrentDictionary<long, (int SpotNo, int EnemyDf, int Level)> _activeBattleEnemy = new();
    private readonly ConcurrentDictionary<int, FieldDataPayload> _spawnTemplateCache = new();

    public PlayerStateService(PlayerDatabase db)
    {
        _db = db;
    }

    private static string NowJstString() => DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");
    private static string ToJstString(DateTime utc) => utc.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");

    private static int GetItemCategory(int df) =>
        ItemCategoryLookup.Value.TryGetValue(df, out var categ)
            ? categ
            : df switch
            {
                10200001 or 10340001 or 10350001 => 13,
                10490001 => 12,
                >= 10300000 and < 10600000 => 12,
                >= 10000000 and < 20000000 => 11,
                >= 20000000 and < 30000000 => 20,
                >= 30010000 and < 30020000 => 31,
                >= 30020000 and < 40000000 => 32,
                >= 40000000 and < 50000000 => 40,
                >= 50000000 => 50,
                _ => 11
            };

    private static Dictionary<int, int[]> LoadAreaDropsLookup()
    {
        var map = new Dictionary<int, int[]>();
        if (!File.Exists(AreaDetailMasterPath)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(AreaDetailMasterPath));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var el in prop.Value.EnumerateArray())
                {
                    if (!el.TryGetProperty("iAreaID", out var idEl) || !idEl.TryGetInt32(out var areaId)) continue;
                    if (!el.TryGetProperty("iItemIDList", out var arrEl) || arrEl.ValueKind != JsonValueKind.Array) continue;
                    var list = arrEl.EnumerateArray()
                        .Select(x => x.TryGetInt32(out var v) ? v : 0)
                        .Where(v => v > 0)
                        .ToArray();
                    if (list.Length > 0) map[areaId] = list;
                }
                break;
            }
        }
        catch { }
        return map;
    }

    private static Dictionary<int, int> LoadItemCategoryLookup()
    {
        var map = new Dictionary<int, int>();
        if (!File.Exists(ItemMasterPath)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(ItemMasterPath));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var el in prop.Value.EnumerateArray())
                {
                    if (el.TryGetProperty("DF", out var dfEl) && dfEl.TryGetInt32(out var df)
                        && el.TryGetProperty("CATEG", out var catEl) && catEl.TryGetInt32(out var categ))
                    {
                        map[df] = categ;
                    }
                }
                break;
            }
        }
        catch { }
        return map;
    }

    private static bool IsEquipCategory(int categ) => categ is >= 20 and <= 49;

    private static InventoryInfoData CreateInventoryItem(long id, int df, int categ, int qty = 50, int plc = 2, int ec = 0, int qtExp = 27631) => new()
    {
        ID = id,
        DF = df,
        CATEG = categ,
        QTY = qty,
        QTYLM = 100,
        QUA = 1,
        STT = IsEquipCategory(categ)
            ? new InventoryStatusData { LV = 1, LVCAP = 10, LVBRK = 0, EXP = 0 }
            : new InventoryStatusData { LV = 0, LVCAP = 0, LVBRK = 0, EXP = 0 },
        TRT = 0,
        HLD = 0,
        EC = ec,
        PLC = plc,
        NEW = 1,
        QTEXP = qtExp
    };

    private static void SyncInventoryCounts(InventoryListData inv)
    {
        inv.CON ??= [];
        inv.RCK ??= [];
        inv.EQU ??= [];
        inv.CD_EQU ??= [];
        inv.INFO ??= new InventoryListInfoData();
        inv.INFO.CON.CNT = inv.CON.Count;
        inv.INFO.CON.SZ = Math.Max(500, inv.INFO.CON.SZ);
        inv.INFO.RCK.CNT = inv.RCK.Count;
        inv.INFO.RCK.SZ = Math.Max(100, inv.INFO.RCK.SZ);
    }

    private static InventoryListData MakeInvAdd(params InventoryInfoData[] addedRck)
    {
        var list = addedRck.ToList();
        return new InventoryListData
        {
            INFO = new InventoryListInfoData
            {
                CON = new InventoryListHaveData { CNT = 0, SZ = 500 },
                RCK = new InventoryListHaveData { CNT = list.Count, SZ = 100 }
            },
            CON = [],
            RCK = list,
            EQU = [],
            CD_EQU = []
        };
    }

    private static QuestDetailData MakeQuest(
        int df,
        string name,
        string desc,
        int categ,
        int type,
        string questNo,
        int stt,
        int stp,
        QuestConditionsData[]? enm = null,
        QuestConditionsData[]? dlv = null,
        QuestConditionsData[]? reg = null,
        QuestConditionsData[]? talk = null) => new()
        {
            DF = df,
            NAME = name,
            DESC = desc,
            STT = stt,
            TL = string.Empty,
            CHA_ICON = string.Empty,
            QUEST_NO = questNo,
            CATEG = categ,
            TYPE = type,
            INT_VAL = 0,
            LAST_ON = 0,
            CST = null,
            ENM = enm ?? [],
            BTL = [],
            MIX = [],
            SKL = [],
            ACTSKL = [],
            DLV = dlv ?? [],
            GET = [],
            PIC = [],
            REG = reg ?? [],
            ARA = [],
            VIL = [],
            DUN = [],
            ARR = [],
            SPE = [],
            TALK = talk ?? [],
            CLR = 0,
            ALT = 0,
            STP = stp,
            UL = string.Empty,
            CT = 0,
            CC = 0,
            LT = string.Empty,
            LC = string.Empty
        };

    private static PlayerGameState CreateInitialState(PlayerAccount acc)
    {
        var gender = acc.Gender > 0 ? acc.Gender : 2;
        var inv = StarterStateBuilder.BuildInventory(gender);
        inv.CON ??= [];
        // Ensure starter alchemy materials exist cleanly alongside tutorial gathering
        inv.CON.Add(CreateInventoryItem(24, 10710001, 11, qty: 50, plc: 1, qtExp: 13090));
        inv.CON.Add(CreateInventoryItem(25, 10710001, 11, qty: 50, plc: 1, qtExp: 13090));
        inv.CON.Add(CreateInventoryItem(26, 10920001, 11, qty: 50, plc: 1, qtExp: 13090));
        inv.CON.Add(CreateInventoryItem(27, 10920001, 11, qty: 50, plc: 1, qtExp: 13090));
        SyncInventoryCounts(inv);

        var recipes = new List<RecipeInfoData>();
        int[] vl1Recipes = [10490001, 20090001];
        int[] vl2Recipes = [10340001, 10350001, 10790001, 10830001, 10840001, 10860001, 30010003, 30020001, 30020002, 30020003, 30020004];
        foreach (var df in vl1Recipes)
            recipes.Add(new RecipeInfoData { DF = df, VL = 1, NEW = 1, NUM = 0, GFDT = string.Empty });
        foreach (var df in vl2Recipes)
            recipes.Add(new RecipeInfoData { DF = df, VL = 2, NEW = 1, NUM = 0, GFDT = string.Empty });
        recipes.Sort((a, b) => a.DF.CompareTo(b.DF));

        return new PlayerGameState
        {
            NextItemId = 1000,
            NextRoomId = 10000,
            Party = StarterStateBuilder.BuildParty(acc),
            Inventory = inv,
            Wealth = StarterStateBuilder.BuildWealth(),
            Gates = StarterStateBuilder.BuildUnlockGates(),
            Areas = StarterStateBuilder.BuildUnlockAreas(),
            Alchemy = StarterStateBuilder.BuildAlchemy(),
            Recipes = recipes,
            Presents =
            [
                new PresentInfoData
                {
                    ID = 1001,
                    TTL = "入学祝いプレゼント",
                    MSG = "アカデミー入学おめでとうございます！",
                    ICON = 1,
                    EPR = "2099-12-31 23:59:59",
                    SND = NowJstString(),
                    ITEM = [new PresentItemInfoData { DF = 50010001, CNT = 1, QTY = 50, TRT = 0 }],
                    WTH = [new PresentWealthInfoData { DF = 1, CNT = 1000 }],
                    CHR = null
                }
            ],
            Quests =
            [
                MakeQuest(
                    df: 100001001,
                    name: "オルビュースの探索",
                    desc: "オルビュースの探索をしに行こう",
                    categ: 1,
                    type: 5011,
                    questNo: "1",
                    stt: 3,
                    stp: 2,
                    reg: [new QuestConditionsData { DF = 1, BDR = 1, NOW = 0, QTY = 0, kind = 0 }]),
                MakeQuest(
                    df: 300001003,
                    name: "ぷにぷにの討伐",
                    desc: "「ぷにぷに」の生態調査です。数体の討伐をお願いします。【報告】は不要です",
                    categ: 3,
                    type: 5001,
                    questNo: "0",
                    stt: 2,
                    stp: 1,
                    enm: [new QuestConditionsData { DF = 3101, BDR = 1, NOW = 0, QTY = 0, kind = 0 }]),
                MakeQuest(
                    df: 300001001,
                    name: "備蓄薬の納品",
                    desc: "「ヒーリングサルブ」を納品してください。お礼は品質40の「青リンゴ」です。【納品】はクエストの依頼にて",
                    categ: 3,
                    type: 5007,
                    questNo: "0",
                    stt: 2,
                    stp: 1,
                    dlv: [new QuestConditionsData { DF = 10490001, BDR = 1, NOW = 0, QTY = 0, kind = 0 }]),
                MakeQuest(
                    df: 300001002,
                    name: "ヒース草の納品",
                    desc: "「ヒース草」を納品してください。【納品】はクエストの依頼にて",
                    categ: 3,
                    type: 5007,
                    questNo: "0",
                    stt: 2,
                    stp: 1,
                    dlv: [new QuestConditionsData { DF = 10710001, BDR = 3, NOW = 0, QTY = 0, kind = 0 }])
            ]
        };
    }

    private PlayerGameState GetOrLoadLocked(PlayerAccount acc)
    {
        if (_states.TryGetValue(acc.Id, out var cached))
        {
            SyncInventoryCounts(cached.Inventory);
            return cached;
        }

        var json = _db.GetStateJson(acc.Id);
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<PlayerGameState>(json, JsonOpts);
                if (loaded is not null && loaded.Party.MMB is { Count: > 0 })
                {
                    loaded.Recipes.RemoveAll(r => r.DF == 10890001);
                    var presentPatched = false;
                    foreach (var p in loaded.Presents)
                    {
                        if (!DateTime.TryParse(p.SND, out _))
                        {
                            p.SND = NowJstString();
                            presentPatched = true;
                        }
                        if (!DateTime.TryParse(p.EPR, out _))
                        {
                            p.EPR = "2099-12-31 23:59:59";
                            presentPatched = true;
                        }
                        if (p.ITEM is { Length: 0 })
                        {
                            p.ITEM = null;
                            presentPatched = true;
                        }
                        if (p.WTH is { Length: 0 })
                        {
                            p.WTH = null;
                            presentPatched = true;
                        }
                        if (p.CHR is { Length: 0 })
                        {
                            p.CHR = null;
                            presentPatched = true;
                        }
                    }
                    SyncInventoryCounts(loaded.Inventory);
                    if (presentPatched)
                    {
                        SaveLocked(acc.Id, loaded);
                    }
                    _states[acc.Id] = loaded;
                    return loaded;
                }
            }
            catch
            {
                // Re-initialize corrupt/old state cleanly below
            }
        }

        var fresh = CreateInitialState(acc);
        _states[acc.Id] = fresh;
        SaveLocked(acc.Id, fresh);
        return fresh;
    }

    private void SaveLocked(long playerId, PlayerGameState state)
    {
        SyncInventoryCounts(state.Inventory);
        var json = JsonSerializer.Serialize(state, JsonOpts);
        _db.SaveStateJson(playerId, json);
    }

    public void ResetState(long playerId)
    {
        lock (_lock)
        {
            _states.Remove(playerId);
            _playerCurrentArea.TryRemove(playerId, out _);
            _activeBattleEnemy.TryRemove(playerId, out _);
            _fairyPowderExpiryUtc.TryRemove(playerId, out _);
            foreach (var k in _fieldSessions.Keys.Where(x => x.PlayerId == playerId).ToList())
            {
                _fieldSessions.TryRemove(k, out _);
            }
            _db.ResetPlayer(playerId);
        }
    }

    public void ResetAll()
    {
        lock (_lock)
        {
            _states.Clear();
            _roomToArea.Clear();
            _playerCurrentArea.Clear();
            _fieldSessions.Clear();
            _fairyPowderExpiryUtc.Clear();
            _activeBattleEnemy.Clear();
            _db.ResetAllPlayers();
        }
    }

    public void SyncAppearance(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var mk = StarterStateBuilder.BuildAppearance(acc);
            var hero = s.Party.MMB?.FirstOrDefault(m => m.DF == 1);
            if (hero is not null)
            {
                hero.GEN = mk.GEN;
                hero.NA = mk.NAME;
                hero.MK = mk;
            }
            // OG starts Protagonist in Rookie T-shirt & Shorts (30029999) for both genders; preserve it cleanly.
            SaveLocked(acc.Id, s);
        }
    }

    public (PartyInfoData Party, InventoryListData Inventory, WealthListData Wealth, UnlockGateListData Gates, UnlockAreaListData Areas, AlchemyUserInfoData Alchemy, PresentListData Presents, QuestSummaryData Quests)
        GetHomeSnapshot(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            return (
                s.Party,
                s.Inventory,
                s.Wealth,
                s.Gates,
                s.Areas,
                s.Alchemy,
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                new QuestSummaryData { LIST = [.. s.Quests] }
            );
        }
    }

    public PartyInfoData GetParty(PlayerAccount acc)
    {
        lock (_lock) return GetOrLoadLocked(acc).Party;
    }

    public InventoryListData GetInventory(PlayerAccount acc)
    {
        lock (_lock) return GetOrLoadLocked(acc).Inventory;
    }

    public WealthListData GetWealth(PlayerAccount acc)
    {
        lock (_lock) return GetOrLoadLocked(acc).Wealth;
    }

    public PresentListData GetPresentList(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            return new PresentListData { CNT = s.Presents.Count, LIST = s.Presents };
        }
    }

    public QuestSummaryData GetQuestSummary(PlayerAccount acc)
    {
        lock (_lock) return new QuestSummaryData { LIST = [.. GetOrLoadLocked(acc).Quests] };
    }

    public QuestDetailData GetQuest(PlayerAccount acc, int df)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            return s.Quests.FirstOrDefault(q => q.DF == df) ?? s.Quests[0];
        }
    }

    public DailyMissionInfoData BuildDailyMission() => new() { DF = 1, LST = [] };

    public FriendListData BuildFriendList() => new()
    {
        FRND = [],
        APLI = [],
        APLD = [],
        IGNR = [],
        RCNT = [],
        MAX = new FriendLimitData { FRND = 50, IGNR = 50, RCNT = 30 }
    };

    public BannerInfoData BuildBannerInfo() => new() { bannerList = [] };

    #region Room & Field & Gate

    public ExploreRoomCreateData CreateRoom(PlayerAccount acc, string? pho, int areaId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var rid = ++s.NextRoomId;
            var actualArea = areaId > 0 ? areaId : 1;
            _roomToArea[rid] = actualArea;
            // New field excursion respawns spots/gimmicks/enemies freshly
            _fieldSessions[(acc.Id, actualArea)] = new FieldSessionState();
            SaveLocked(acc.Id, s);
            return new ExploreRoomCreateData
            {
                RID = rid,
                PHO = string.IsNullOrEmpty(pho) ? $"room_{rid}" : pho
            };
        }
    }

    public int ResolveRoomArea(long rid) => _roomToArea.TryGetValue(rid, out var areaId) ? areaId : 1;

    private string ResolveFairyPowderExpr(long playerId) =>
        _fairyPowderExpiryUtc.TryGetValue(playerId, out var expiryUtc) && expiryUtc > DateTime.UtcNow
            ? ToJstString(expiryUtc)
            : string.Empty;

    public FieldDataPayload BuildFieldData(int areaId, long playerId = 0)
    {
        var key = areaId > 0 ? areaId : 1;
        var cached = _spawnTemplateCache.GetOrAdd(key, ParseSpawnListForArea);
        FieldSessionState? fs = null;
        if (playerId > 0)
        {
            _fieldSessions.TryGetValue((playerId, key), out fs);
        }

        var spt = cached.SPT.Select(p => new PickupSpotData
        {
            NO = p.NO,
            POS = p.POS,
            KILL = fs is not null && fs.PickedSpots.Contains(p.NO) ? 1 : 0,
            ICON = p.ICON,
            TL = p.TL,
            PK = p.PK
        }).ToArray();

        var gim = cached.GIM.Select(g =>
        {
            var act = fs is not null && fs.ActivatedGimmicks.Contains(g.NO);
            return new GimmickSpotData
            {
                NO = g.NO,
                POS = g.POS,
                DF = g.DF,
                STA = act ? 1 : g.STA,
                KILL = act ? 1 : 0
            };
        }).ToArray();

        var ens = cached.ENS.Select(e => new EnemySpotData
        {
            NO = e.NO,
            POS = e.POS,
            DF = e.DF,
            LV = e.LV,
            RP = e.RP,
            KILL = fs is not null && fs.KilledEnemies.Contains(e.NO) ? 1 : 0
        }).ToArray();

        return new FieldDataPayload
        {
            SPT = spt,
            GIM = gim,
            ENS = ens,
            NPC = cached.NPC,
            EXPR = playerId > 0 ? ResolveFairyPowderExpr(playerId) : string.Empty
        };
    }

    private static (HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind)
        LoadEnemyLookup()
    {
        var valid = new HashSet<int>();
        var byKc = new Dictionary<(int Kind, int Category), int>();
        var byKind = new Dictionary<int, int>();

        if (!File.Exists(EnemyMasterPath))
        {
            return (valid, byKc, byKind);
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(EnemyMasterPath));
        if (!doc.RootElement.TryGetProperty("m_vList", out var list))
        {
            return (valid, byKc, byKind);
        }

        foreach (var item in list.EnumerateArray())
        {
            if (!item.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
            valid.Add(df);

            if (item.TryGetProperty("eKind", out var ekEl) && ekEl.TryGetInt32(out var ek))
            {
                if (!byKind.TryGetValue(ek, out var prevK) || df < prevK)
                {
                    byKind[ek] = df;
                }
                if (item.TryGetProperty("iCategory", out var catEl) && catEl.TryGetInt32(out var cat))
                {
                    var key = (ek, cat);
                    if (!byKc.TryGetValue(key, out var prevKc) || df < prevKc)
                    {
                        byKc[key] = df;
                    }
                }
            }
        }

        return (valid, byKc, byKind);
    }

    private static int ResolveEnemyDf(int pos, int eKind, int sub)
    {
        var (validDfs, byKindCat, byKind) = EnemyLookup.Value;
        if (pos >= 1_000_000 && validDfs.Contains(pos)) return pos;
        var simpleDf = eKind * 100 + sub;
        if (validDfs.Contains(simpleDf)) return simpleDf;
        if (byKindCat.TryGetValue((eKind, sub), out var kcDf)) return kcDf;
        if (byKind.TryGetValue(eKind, out var kDf)) return kDf;
        return validDfs.Contains(3101) || validDfs.Count == 0 ? 3101 : simpleDf;
    }

    private FieldDataPayload ParseSpawnListForArea(int areaId)
    {
        var spt = new List<PickupSpotData>();
        var gim = new List<GimmickSpotData>();
        var ens = new List<EnemySpotData>();
        var npc = new List<NpcSpotData>();
        var seenPos = new HashSet<int>();

        var path = Path.Combine(SpawnListDir, $"SpawnList_{areaId:D2}_001.txt");
        if (File.Exists(path))
        {
            foreach (var raw in File.ReadLines(path))
            {
                var line = raw.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                var cols = line.Split(',');
                if (cols.Length < 10) continue;
                if (!int.TryParse(cols[0].Trim(), out var pos)) continue;
                if (!int.TryParse(cols[1].Trim(), out var spotType)) continue;
                if (!seenPos.Add(pos)) continue;

                var meta = cols[9].Trim();
                switch (spotType)
                {
                    case 4: // PickupSpot
                        spt.Add(new PickupSpotData
                        {
                            NO = pos,
                            POS = pos,
                            ICON = string.Empty,
                            TL = [],
                            PK = string.Empty
                        });
                        break;

                    case 3: // EnemySpot: eKind/sub/lv/12bits/5bits/...
                    {
                        // Skip inactive event/quest-specific boss spawns (pos >= 100_000) so they do not pile up at gates
                        if (pos >= 100_000) break;
                        var segs = meta.Split('/');
                        var eKind = segs.Length > 0 && int.TryParse(segs[0], out var ek) ? ek : 31;
                        var sub = segs.Length > 1 && int.TryParse(segs[1], out var sb) ? sb : 1;
                        var lv = segs.Length > 2 && int.TryParse(segs[2], out var elv) ? Math.Max(1, elv) : 1;
                        ens.Add(new EnemySpotData
                        {
                            NO = pos,
                            POS = pos,
                            DF = ResolveEnemyDf(pos, eKind, sub),
                            LV = lv,
                            RP = string.Empty
                        });
                        break;
                    }

                    case 9: // GimmickSpot
                    {
                        var slashIdx = meta.IndexOf('\\');
                        var dfStr = slashIdx >= 0 ? meta[..slashIdx] : meta.Split('/')[0];
                        var dfVal = int.TryParse(dfStr, out var gdf) ? gdf : 0;
                        gim.Add(new GimmickSpotData
                        {
                            NO = pos,
                            POS = pos,
                            DF = dfVal,
                            STA = 0
                        });
                        break;
                    }

                    case 11: // NPCSpot
                    {
                        var segs = meta.Split('/');
                        var dfVal = segs.Length > 0 && int.TryParse(segs[0], out var ndf) ? ndf : 1010;
                        npc.Add(new NpcSpotData
                        {
                            NO = pos,
                            POS = pos,
                            DF = dfVal
                        });
                        break;
                    }
                }
            }
        }

        // Guarantee valid fallback tutorial spots if SpawnList was absent
        if (areaId == 99 && spt.Count == 0)
        {
            spt.Add(new PickupSpotData { NO = 1, POS = 1 });
            spt.Add(new PickupSpotData { NO = 2, POS = 2 });
            spt.Add(new PickupSpotData { NO = 3, POS = 3 });
            spt.Add(new PickupSpotData { NO = 4, POS = 4 });
        }

        return new FieldDataPayload
        {
            SPT = [.. spt],
            GIM = [.. gim],
            ENS = [.. ens],
            NPC = [.. npc],
            EXPR = string.Empty
        };
    }

    public (FieldDataPayload Field, QuestSummaryData? QuestDelta, UnlockAreaListData Areas) OnEnterField(
        PlayerAccount acc,
        int areaId,
        bool isReload = false)
    {
        var targetArea = areaId > 0 ? areaId : 1;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            _playerCurrentArea[acc.Id] = targetArea;
            if (!isReload)
            {
                _fieldSessions.TryAdd((acc.Id, targetArea), new FieldSessionState());
            }

            var areas = (s.Areas.LIST ?? []).ToList();
            if (!areas.Any(a => a.DF == targetArea))
            {
                areas.Add(new UnlockAreaInfoData { DF = targetArea });
                s.Areas.LIST = [.. areas];
            }

            var changedQuests = new List<QuestDetailData>();

            // Chapter 1 Main Quest 100001001 ("オルビュースの探索") completes upon entering Area 1
            if (targetArea == 1)
            {
                var ch1 = s.Quests.FirstOrDefault(q => q.DF == 100001001);
                if (ch1 is not null && ch1.STT == 3)
                {
                    if (ch1.REG is null || ch1.REG.Length == 0)
                    {
                        ch1.REG = [new QuestConditionsData { DF = 1, BDR = 1, NOW = 1, QTY = 0, kind = 0 }];
                    }
                    else
                    {
                        ch1.REG[0].NOW = Math.Max(1, ch1.REG[0].BDR);
                    }
                    ch1.STT = 4; // EQuestSTT.Acheive
                    ch1.STP = 3; // EQuestSTP.OnAcheive
                    ch1.CLR = 1;
                    changedQuests.Add(ch1);

                    GrantChapter1ClearRewardsAndUnlockCh2Locked(acc, s, invAddItems: null, changedQuests: null);
                }
            }

            SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = changedQuests.Count > 0
                ? new QuestSummaryData { LIST = [.. changedQuests] }
                : null;
            return (BuildFieldData(targetArea, acc.Id), questDelta, s.Areas);
        }
    }

    private int ResolveDropItemDf(int areaId, int spotNo)
    {
        if (areaId == 99)
        {
            return (spotNo % 2 == 1) ? 10710001 : 10920001;
        }
        if (AreaDropsLookup.Value.TryGetValue(areaId, out var drops) && drops.Length > 0)
        {
            return drops[Math.Abs(spotNo) % drops.Length];
        }
        return (spotNo % 2 == 1) ? 10710001 : 10920001;
    }

    public (SpotPickData Data, InventoryListData InvAdd, InventoryListData FullInv) PickSpot(PlayerAccount acc, int spotNo, long useItemId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (useItemId > 0)
            {
                s.Inventory.RCK?.RemoveAll(x => x.ID == useItemId);
                s.Inventory.CON?.RemoveAll(x => x.ID == useItemId);
            }

            var areaId = _playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99;
            var fs = _fieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
            fs.PickedSpots.Add(spotNo);

            var itemDf = ResolveDropItemDf(areaId, spotNo);
            var picked = CreateInventoryItem(++s.NextItemId, itemDf, GetItemCategory(itemDf), qty: 50, plc: 2, qtExp: 13090);
            s.Inventory.RCK ??= [];
            s.Inventory.RCK.Add(picked);
            SaveLocked(acc.Id, s);

            var data = new SpotPickData
            {
                SPT_UP =
                [
                    new PickupSpotData
                    {
                        NO = spotNo,
                        POS = spotNo,
                        KILL = 1,
                        ICON = string.Empty,
                        TL = [],
                        PK = string.Empty
                    }
                ]
            };
            return (data, MakeInvAdd(picked), s.Inventory);
        }
    }

    public (GimmickActivateData Data, InventoryListData InvAdd) ActivateGimmick(PlayerAccount acc, int gimmickNo, long useItemId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (useItemId > 0)
            {
                s.Inventory.RCK?.RemoveAll(x => x.ID == useItemId);
                s.Inventory.CON?.RemoveAll(x => x.ID == useItemId);
            }

            var areaId = _playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 1;
            var fs = _fieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
            fs.ActivatedGimmicks.Add(gimmickNo);

            var dropDf = ResolveDropItemDf(areaId, gimmickNo + 3);
            var dropped = CreateInventoryItem(++s.NextItemId, dropDf, GetItemCategory(dropDf), qty: 50, plc: 2, qtExp: 13090);
            s.Inventory.RCK ??= [];
            s.Inventory.RCK.Add(dropped);
            SaveLocked(acc.Id, s);

            return (new GimmickActivateData { ACT = true }, MakeInvAdd(dropped));
        }
    }

    public InventoryListData UseFieldHealOrCure(PlayerAccount acc, long[] itemIds)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID));
                s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID));
            }
            SaveLocked(acc.Id, s);
            return s.Inventory;
        }
    }

    public (ItemSprinkleData Data, InventoryListData Inventory) UseFieldSprinkle(PlayerAccount acc, long[] itemIds)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID));
                s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID));
            }
            var expiryUtc = DateTime.UtcNow.AddHours(1);
            _fairyPowderExpiryUtc[acc.Id] = expiryUtc;
            SaveLocked(acc.Id, s);
            return (new ItemSprinkleData { EXPR = ToJstString(expiryUtc) }, s.Inventory);
        }
    }

    public InventoryListData DropInventoryItems(PlayerAccount acc, long[] itemIds)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID));
                s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID));
                s.Inventory.EQU?.RemoveAll(x => set.Contains(x.ID));
            }
            SaveLocked(acc.Id, s);
            return s.Inventory;
        }
    }

    public (QuestTalkData Data, QuestSummaryData? QuestDelta) NpcQuestTalk(PlayerAccount acc, int npcDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var q = s.Quests.FirstOrDefault(x => x.STT == 3 && x.TALK is { Length: > 0 });
            if (q is null)
            {
                return (
                    new QuestTalkData
                    {
                        QST = null,
                        PNT = new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }
                    },
                    null
                );
            }

            foreach (var cond in q.TALK!)
            {
                cond.NOW = Math.Max(1, cond.BDR);
            }
            q.STT = 4; // EQuestSTT.Acheive
            q.STP = 3; // EQuestSTP.OnAcheive
            q.CLR = 1;
            SaveLocked(acc.Id, s);

            return (
                new QuestTalkData
                {
                    QST = q,
                    PNT = new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }
                },
                new QuestSummaryData { LIST = [q] }
            );
        }
    }

    public GateOpenInfoData GetGateInfo(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            return new GateOpenInfoData
            {
                GT = s.Gates,
                UNM = 0
            };
        }
    }

    #endregion

    #region Battle

    private static BattlePlayerInfoData ToBattlePlayer(int formationNo, int ia, PartyMemberData mmb)
    {
        EquipSlotData ConvertEquip(EquipDataModel? e) => new()
        {
            HD = e?.HD ?? 0,
            WR = e?.WR ?? 0,
            WL = e?.WL ?? 0,
            BD = e?.BD ?? 0,
            AC = e?.AC?.Select(a => new EquipAccessorySlotData { NO = a.NO, ID = a.ID }).ToList() ?? [],
            HD_V = e?.HD_V ?? 0,
            SD_V = e?.SD_V ?? 0
        };

        var cdv = new int[9];
        if (mmb.CD_V is { Length: > 0 })
        {
            Array.Copy(mmb.CD_V, cdv, Math.Min(9, mmb.CD_V.Length));
        }

        return new BattlePlayerInfoData
        {
            DF = mmb.DF,
            ICON = mmb.ICON,
            EQU = ConvertEquip(mmb.EQU),
            SUB = [],
            ELM =
            [
                new ElementInfoData { DF = 1, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 2, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 3, ATK = 10, DEF = 10 }
            ],
            MK = mmb.MK,
            STT = new CharaStatusData
            {
                LV = mmb.LV,
                EXP = mmb.EXP,
                GRD = mmb.GRD,
                FDM = mmb.FDM,
                LVCAP = mmb.LVCAP,
                SEL = 0
            },
            CD_EQU = ConvertEquip(mmb.CD_EQU),
            CD_V = cdv,
            BAL = mmb.BAL ?? [],
            NO = formationNo,
            IA = ia
        };
    }

    private static CharaSpecData BuildEnemySpec(int enemyDf, int lv)
    {
        var scale = Math.Max(1, lv);
        var isWolf = enemyDf is >= 300 and < 400;
        var baseHp = isWolf ? 90 : 65;
        var baseSatk = isWolf ? 30 : 25;
        var baseSdef = isWolf ? 22 : 20;
        var baseSpd = isWolf ? 15 : 13;
        return new CharaSpecData
        {
            HP = baseHp + (scale - 1) * 12,
            EXP = isWolf ? 20 : 15,
            SATK = baseSatk + (scale - 1) * 4,
            SDEF = baseSdef + (scale - 1) * 3,
            MATK = 10,
            MDEF = 20,
            SPD = baseSpd,
            SDA = 100,
            LDA = 100,
            QTH = 10,
            DDG = 0,
            SADD = 100,
            ELM = new ElementPowerData
            {
                FIRE = 10,
                WATER = 10,
                WIND = 10,
                EARTH = 10,
                LIGHT = 10,
                DARK = 10
            }
        };
    }

    public BattleStartData StartBattle(PlayerAccount acc, int battleSpotNo)
    {
        var areaId = _playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99;
        var field = BuildFieldData(areaId);
        var spot = field.ENS.FirstOrDefault(e => e.NO == battleSpotNo);
        var enemyDf = spot?.DF > 0 ? spot.DF : (battleSpotNo == 102 ? 301 : 3101);
        var enemyLv = spot?.LV > 0 ? spot.LV : 1;
        _activeBattleEnemy[acc.Id] = (battleSpotNo, enemyDf, enemyLv);

        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var mmbs = s.Party.MMB ?? [];
            var frmList = s.Party.FRM ?? [];
            var pt = new List<BattlePlayerInfoData>();
            foreach (var f in frmList.OrderBy(x => x.NO))
            {
                var m = mmbs.FirstOrDefault(c => c.DF == f.DF);
                if (m is not null)
                {
                    pt.Add(ToBattlePlayer(f.NO, f.IA, m));
                }
            }

            var ptItems = (s.Party.ITM?.MANU?.LIST ?? [])
                .Select(i => new ManualItemInfoData { NO = i.NO, DF = i.DF })
                .ToArray();
            var ptAi = (s.Party.ITM?.AUTO ?? [])
                .Select(i => new AIItemInfoData { DF = i.DF })
                .ToArray();

            return new BattleStartData
            {
                ENM =
                [
                    new BattleEnemyInfoData
                    {
                        NO = 1,
                        DF = enemyDf,
                        LV = enemyLv,
                        DR = 1,
                        SPEC = BuildEnemySpec(enemyDf, enemyLv)
                    }
                ],
                PT = [.. pt],
                PT_ITEM = ptItems,
                PT_AI = ptAi
            };
        }
    }

    public BattleJoinData BuildBattleJoin(PlayerAccount acc, int battleSpotNo)
    {
        var start = StartBattle(acc, battleSpotNo);
        return new BattleJoinData
        {
            ENM = start.ENM,
            PT = start.PT,
            PT_HOST = start.PT,
            PT_ITEM = start.PT_ITEM,
            PT_AI = start.PT_AI
        };
    }

    public (BattleFinishData Data, InventoryListData InvAdd, PartyInfoData Party, QuestSummaryData? QuestDelta, WealthListData Wealth)
        FinishBattle(PlayerAccount acc, BattleFinishRequest? req)
    {
        var hasActive = _activeBattleEnemy.TryGetValue(acc.Id, out var active);
        var spotNo = hasActive ? active.SpotNo : (req?.BT ?? 0);
        var enemyDf = hasActive ? active.EnemyDf : 3101;
        var areaId = _playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99;

        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (req?.US is { Length: > 0 })
            {
                var usedIds = req.US.Select(u => u.ID).ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => usedIds.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => usedIds.Contains(i.ID));
            }

            if (spotNo > 0)
            {
                var fs = _fieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
                fs.KilledEnemies.Add(spotNo);
            }

            var isWolf = enemyDf is >= 300 and < 400;
            var isPuni = enemyDf is >= 3100 and < 3200;
            var dropDf = isWolf
                ? 10710001
                : (isPuni ? 10350001 : ResolveDropItemDf(areaId, Math.Max(1, spotNo + enemyDf)));
            var dropItem = CreateInventoryItem(++s.NextItemId, dropDf, GetItemCategory(dropDf), qty: 50, plc: 2);
            s.Inventory.RCK ??= [];
            s.Inventory.RCK.Add(dropItem);

            var killCount = Math.Max(1, req?.KD?.Length ?? 1);
            var gainedExp = 20 * killCount;
            var gainedEther = 50;
            AddWealthLocked(s, df: 2, delta: gainedEther);

            var ptResults = new List<BattleResultCharaInfoData>();
            var mmbs = s.Party.MMB ?? [];
            foreach (var f in (s.Party.FRM ?? []).OrderBy(x => x.NO))
            {
                var m = mmbs.FirstOrDefault(c => c.DF == f.DF);
                if (m is null) continue;
                var bf = new BattleResultExpData
                {
                    LV = m.LV,
                    LVCAP = m.LVCAP,
                    EXP = m.EXP,
                    THR_H = m.LV * 100,
                    THR_L = (m.LV - 1) * 100
                };
                m.EXP += gainedExp;
                while (m.EXP >= m.LV * 100 && m.LV < m.LVCAP)
                {
                    m.LV++;
                }
                var af = new BattleResultExpData
                {
                    LV = m.LV,
                    LVCAP = m.LVCAP,
                    EXP = m.EXP,
                    THR_H = m.LV * 100,
                    THR_L = (m.LV - 1) * 100
                };
                ptResults.Add(new BattleResultCharaInfoData { NO = f.NO, BF = bf, AF = af });
            }

            var achieves = new List<BattleFinishAchieveData>();
            var changedQuests = new List<QuestDetailData>();
            foreach (var q in s.Quests)
            {
                if (q.STT != 3 || q.ENM is not { Length: > 0 }) continue;
                var qChanged = false;
                foreach (var cond in q.ENM)
                {
                    if (cond.NOW >= cond.BDR) continue;
                    var matches = cond.DF == enemyDf
                        || (q.DF == 300001003 && (!isWolf || areaId == 1));
                    if (!matches) continue;
                    cond.NOW = Math.Min(cond.BDR, cond.NOW + killCount);
                    qChanged = true;
                }

                if (!qChanged) continue;
                if (q.ENM.All(e => e.NOW >= e.BDR))
                {
                    q.STT = 4; // EQuestSTT.Acheive
                    q.STP = 3;
                    q.CLR = 1;
                    if (q.DF == 300001003)
                    {
                        AddWealthLocked(s, df: 2, delta: 200);
                    }
                    RecruitCompanionForQuestLocked(s, q.DF);
                    achieves.Add(new BattleFinishAchieveData { NAME = q.NAME });
                }
                changedQuests.Add(q);
            }

            SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = changedQuests.Count > 0 ? new QuestSummaryData { LIST = [.. changedQuests] } : null;

            var data = new BattleFinishData
            {
                EXP = gainedExp,
                AET = gainedEther,
                DR = [new DropItemInfoData { NO = 1, ID = dropItem.ID }],
                PT = [.. ptResults],
                ENS_UP = spotNo > 0 ? [new BattleFinishEnemySpotData { NO = spotNo, RP = string.Empty, KILL = 1 }] : [],
                QST = new BattleFinishUpdateQuestData { ACH = [.. achieves] },
                SKL = [],
                MRS = null
            };
            return (data, MakeInvAdd(dropItem), s.Party, questDelta, s.Wealth);
        }
    }

    #endregion

    #region Alchemy & Forge

    public RecipeListData GetRecipes(PlayerAccount acc)
    {
        lock (_lock) return new RecipeListData { RCP = [.. GetOrLoadLocked(acc).Recipes] };
    }

    public AlchemyConfirmData ConfirmAlchemy(AlchemyConfirmRequest? req)
    {
        var recipeDf = req?.DF > 0 ? req.DF : 10490001;
        return new AlchemyConfirmData
        {
            GET = new AlchemyConfirmItemData
            {
                ID = 0,
                DF = recipeDf,
                QTY = 50,
                TRC = [new CandidateSkillData { DF = 300102, LW = 0, EV = 0, LWP = string.Empty }],
                EQU = new ItemParamData()
            }
        };
    }

    public (AlchemyAlterData Data, AlchemyUserInfoData Alc, InventoryListData InvAdd, InventoryListData FullInv)
        ExecuteAlchemy(PlayerAccount acc, AlchemyAlterRequest? req)
    {
        var recipeDf = req?.DF > 0 ? req.DF : 10490001;
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (req?.MAT is { Length: > 0 })
            {
                var matIds = req.MAT.Select(m => m.ID).ToHashSet();
                s.Inventory.CON?.RemoveAll(i => matIds.Contains(i.ID));
                s.Inventory.RCK?.RemoveAll(i => matIds.Contains(i.ID));
            }
            if (req?.FREE > 0)
            {
                s.Inventory.CON?.RemoveAll(i => i.ID == req.FREE);
                s.Inventory.RCK?.RemoveAll(i => i.ID == req.FREE);
            }

            var categ = GetItemCategory(recipeDf);
            var crafted = CreateInventoryItem(++s.NextItemId, recipeDf, categ, qty: 50, plc: 2);
            s.Inventory.RCK ??= [];
            s.Inventory.RCK.Add(crafted);

            s.Alchemy.EXP += 2;
            while (s.Alchemy.EXP >= s.Alchemy.EXN)
            {
                s.Alchemy.EXP -= s.Alchemy.EXN;
                s.Alchemy.LV++;
                s.Alchemy.EXN = s.Alchemy.LV * 3;
            }

            var rcp = s.Recipes.FirstOrDefault(r => r.DF == recipeDf);
            if (rcp is not null)
            {
                rcp.NUM++;
                rcp.NEW = 0;
            }

            if (req?.TUTO is { DF: > 0 })
            {
                _db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
            }

            SaveLocked(acc.Id, s);
            return (
                new AlchemyAlterData { GRT = 0, RNK_PT = 0 },
                s.Alchemy,
                MakeInvAdd(crafted),
                s.Inventory
            );
        }
    }

    private static InventoryInfoData? FindItemById(PlayerGameState s, long id) =>
        s.Inventory.EQU?.FirstOrDefault(x => x.ID == id)
        ?? s.Inventory.RCK?.FirstOrDefault(x => x.ID == id)
        ?? s.Inventory.CON?.FirstOrDefault(x => x.ID == id);

    public CompositeInfoResponseData GetForgeInfo(PlayerAccount acc, long targetId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var tar = (targetId > 0 ? FindItemById(s, targetId) : null)
                ?? s.Inventory.EQU?.FirstOrDefault(x => x.EC == 1 && x.CATEG == 20)
                ?? s.Inventory.RCK?.FirstOrDefault(x => IsEquipCategory(x.CATEG))
                ?? CreateInventoryItem(22, 20090001, 20, qty: 60, plc: 3, ec: 1);

            var mats = new List<CompositeMaterialData>();
            foreach (var item in (s.Inventory.RCK ?? []).Concat(s.Inventory.CON ?? []))
            {
                if (item.ID == tar.ID || !IsEquipCategory(item.CATEG)) continue;
                var stt = item.STT ?? new InventoryStatusData { LV = 1, LVCAP = 10, LVBRK = 0, EXP = 0 };
                mats.Add(new CompositeMaterialData
                {
                    DF = item.DF,
                    ID = item.ID,
                    QTY = item.QTY,
                    EXP = 30,
                    BRK = 1,
                    HLD = item.HLD,
                    STT = new CompositeInventoryStatusData { LV = stt.LV, LVCAP = stt.LVCAP, LVBRK = stt.LVBRK, EXP = stt.EXP },
                    TRT = item.TRT,
                    QTEXP = item.QTEXP,
                    PLC = item.PLC,
                    QTYLM = item.QTYLM
                });
            }

            var tarStt = tar.STT ?? new InventoryStatusData { LV = 1, LVCAP = 10, LVBRK = 0, EXP = 0 };
            return new CompositeInfoResponseData
            {
                INFO = new CompositeInfoData { MAG = 1.0, QTLM = 100 },
                TAR = new CompositeTargetData
                {
                    ID = tar.ID,
                    DF = tar.DF,
                    CATEG = tar.CATEG,
                    QTY = tar.QTY,
                    QTYLM = tar.QTYLM,
                    QUA = tar.QUA,
                    STT = new CompositeInventoryStatusData { LV = tarStt.LV, LVCAP = Math.Max(25, tarStt.LVCAP), LVBRK = tarStt.LVBRK, EXP = tarStt.EXP },
                    TRT = tar.TRT,
                    HLD = tar.HLD,
                    EC = tar.EC,
                    PLC = tar.PLC,
                    NEW = tar.NEW,
                    QTEXP = tar.QTEXP,
                    LV_LIMIT = new ForgeLevelInfoData { MIN_LV = 1, MAX_LV = 60 },
                    EXP_COEF = new FormulaData { G = 3.0, M = 20000, R = 60, B = 10 },
                    LV_LIMIT_FORGE_QTY = new ForgeLevelInfoData { MIN_LV = 1, MAX_LV = 60 },
                    EXP_COEF_FORGE_QTY = new FormulaData { G = 3.0, M = 20000, R = 60, B = 10 }
                },
                MAT = mats
            };
        }
    }

    public (RespireResultData Result, WealthListData Wealth, InventoryListData Inventory)
        ExecuteForgeEnforce(PlayerAccount acc, ForgeEnforceRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var tarId = req?.TAR ?? 22;
            var tar = FindItemById(s, tarId)
                ?? s.Inventory.EQU?.FirstOrDefault()
                ?? CreateInventoryItem(22, 20090001, 20, qty: 60, plc: 3, ec: 1);

            tar.STT ??= new InventoryStatusData { LV = 1, LVCAP = 25, LVBRK = 0, EXP = 0 };
            var bf = new RespireForgeResultExpData
            {
                LV = tar.STT.LV,
                EXP = tar.STT.EXP,
                LVCAP = Math.Max(25, tar.STT.LVCAP),
                LVBRK = tar.STT.LVBRK,
                QTEXP = tar.QTEXP,
                QTY = tar.QTY
            };

            var feedCount = req?.EXP?.Length ?? 0;
            if (req?.EXP is { Length: > 0 })
            {
                var feedIds = req.EXP.Select(f => f.ID).ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => feedIds.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => feedIds.Contains(i.ID));
            }

            tar.STT.LV += Math.Max(1, feedCount);
            tar.STT.EXP += 30 * Math.Max(1, feedCount);
            tar.STT.LVCAP = Math.Max(25, tar.STT.LVCAP);
            AddWealthLocked(s, df: 1, delta: -100);

            if (req?.TUTO is { DF: > 0 })
            {
                _db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
            }

            SaveLocked(acc.Id, s);

            var af = new RespireForgeResultExpData
            {
                LV = tar.STT.LV,
                EXP = tar.STT.EXP,
                LVCAP = tar.STT.LVCAP,
                LVBRK = tar.STT.LVBRK,
                QTEXP = tar.QTEXP,
                QTY = tar.QTY
            };
            var result = new RespireResultData
            {
                GET = new RespireResultItemData { ID = tar.ID, DF = tar.DF, QTY = tar.QTY, TRT = tar.TRT },
                INFO = new RespireForgeResultData { SUC = 1, MN = 100, BF = bf, AF = af }
            };
            return (result, s.Wealth, s.Inventory);
        }
    }

    #endregion

    #region Gacha

    public GachaInfoListData GetGachaInfo() => new()
    {
        CTG =
        [
            new GachaInfoData
            {
                NO = 1,
                NAME = "ノーマルガチャ",
                LIST =
                [
                    new GachaDataItem
                    {
                        DF = 10000,
                        CATEG = 1,
                        ICON = 1,
                        IMG = "banner_shop_event_S_00004",
                        NAME = "チュートリアルガチャ",
                        DESC = "チュートリアルガチャ",
                        BNR = new ShopBannerData { IMG = "banner_gacha_event_tutorial", URL = string.Empty, ATTRS = [] },
                        BNR_L = new ShopBannerData { IMG = "banner_gacha_event_tutorial", URL = string.Empty, ATTRS = [] },
                        MRK = new GachaEventInfoData { SALE = 0, EVE = 0 },
                        PRD = new GachaProductionInfoData { STA = string.Empty, END = string.Empty },
                        LMT = new GachaLimitInfoData(),
                        PRC = [new GachaPriceInfoData { DF = 1, CNT_1 = 0, CNT_10 = 0, CNT_P = 10 }],
                        SELL =
                        [
                            new GachaSellInfoData
                            {
                                SELLID = 1,
                                SELLGRPID = 1,
                                WTHDF = 1,
                                PAYONLY = 0,
                                WTHCNT = 0,
                                LOTCNT = 1
                            }
                        ],
                        DISPORDER = "1"
                    }
                ]
            }
        ]
    };

    public ShopGachaShowData GetGachaShow() => new()
    {
        PKU = new GachaShowPickupInfoData
        {
            CRD = [],
            CHR = [],
            ITM = [new GachaShowItemData { DF = 20090001, QTY = 60, TRT = [], LV = 1 }]
        },
        BENEINFO = []
    };

    public (ShopGachaLotData Lot, InventoryListData InvAdd, WealthListData Wealth, InventoryListData FullInv)
        ExecuteGachaLot(PlayerAccount acc, int count = 1)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var n = Math.Clamp(count, 1, 10);
            var lots = new List<GachaLotResultData>();
            var added = new List<InventoryInfoData>();

            for (var i = 1; i <= n; i++)
            {
                var item = CreateInventoryItem(++s.NextItemId, 20090001, 20, qty: 60, plc: 2, qtExp: 90358);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(item);
                added.Add(item);
                lots.Add(new GachaLotResultData
                {
                    NO = i,
                    DF = 20090001,
                    NEW = 1,
                    GRD = 2,
                    WTH = 0,
                    ID = item.ID,
                    QTY = 60,
                    TRT = 0,
                    LV = 1,
                    MAT = []
                });
            }

            SaveLocked(acc.Id, s);
            var data = new ShopGachaLotData
            {
                PRC = [new GachaLotPriceInfoData { DF = 1, CNT = 0 }],
                LOT = lots,
                BEN = []
            };
            return (data, MakeInvAdd([.. added]), s.Wealth, s.Inventory);
        }
    }

    #endregion

    #region Quests, Party, Presents

    public (QuestStartData Data, QuestSummaryData? QuestDelta) StartQuest(PlayerAccount acc, int questDf, int tutoDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            if (q is not null && q.STT < 3)
            {
                q.STT = 3;
                q.STP = 2;
            }
            if (tutoDf > 0)
            {
                _db.MarkTutorialFinished(acc.Id, tutoDf);
            }
            SaveLocked(acc.Id, s);

            var chosen = q ?? s.Quests[0];
            var startData = new QuestStartData
            {
                QST = new QuestInfoData
                {
                    DF = chosen.DF,
                    NAME = chosen.NAME,
                    DESC = chosen.DESC,
                    ST = NowJstString(),
                    LT = string.Empty
                }
            };
            QuestSummaryData? questDelta = q is not null ? new QuestSummaryData { LIST = [q] } : null;
            return (startData, questDelta);
        }
    }

    public (QuestDeliverData Data, QuestSummaryData QuestDelta, WealthListData Wealth, InventoryListData Inventory)
        DeliverQuest(PlayerAccount acc, int questDf, long[] itemIds)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => set.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => set.Contains(i.ID));
            }
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf) ?? s.Quests[0];
            if (q.DLV is { Length: > 0 })
            {
                q.DLV[0].NOW = q.DLV[0].BDR;
            }
            q.STT = 4; // EQuestSTT.Acheive
            q.STP = 3; // EQuestSTP.OnAcheive
            q.CLR = 1;
            AddWealthLocked(s, df: 2, delta: 200);
            RecruitCompanionForQuestLocked(s, q.DF);
            SaveLocked(acc.Id, s);

            var data = new QuestDeliverData
            {
                QST = new QuestInfoData { DF = q.DF, NAME = q.NAME, DESC = q.DESC, ST = NowJstString(), LT = string.Empty },
                PNT = new QuestDeliverPresentData { CNT = s.Presents.Count }
            };
            return (data, new QuestSummaryData { LIST = [q] }, s.Wealth, s.Inventory);
        }
    }

    public (QuestSummaryData? QuestDelta, InventoryListData InvAdd, WealthListData Wealth, PresentListData Presents)
        AchieveQuest(PlayerAccount acc, int questDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            var invAddItems = new List<InventoryInfoData>();
            var changed = new List<QuestDetailData>();
            var alreadyCleared = q?.CLR == 1;

            if (q is not null)
            {
                q.STT = 4; // EQuestSTT.Acheive
                q.STP = 3; // EQuestSTP.OnAcheive
                q.CLR = 1;
                if (!alreadyCleared)
                {
                    changed.Add(q);
                }
            }

            if (questDf == 100001001)
            {
                GrantChapter1ClearRewardsAndUnlockCh2Locked(acc, s, invAddItems, changed);
            }
            else if (questDf == 300001003 && !alreadyCleared)
            {
                AddWealthLocked(s, df: 2, delta: 200);
            }
            RecruitCompanionForQuestLocked(s, questDf);

            SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = changed.Count > 0 ? new QuestSummaryData { LIST = [.. changed] } : null;
            return (
                questDelta,
                MakeInvAdd([.. invAddItems]),
                s.Wealth,
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents }
            );
        }
    }

    private static readonly Dictionary<int, int> QuestRecruitMap = new()
    {
        [200001009] = 3, // ソレル
        [200001016] = 4, // アニスヒソップ
        [200002003] = 5, // クレソン
        [200010007] = 6  // アンゼリカ
    };

    private static void RecruitCompanionForQuestLocked(PlayerGameState s, int questDf)
    {
        if (!QuestRecruitMap.TryGetValue(questDf, out var charaDf))
        {
            return;
        }
        s.Party.MMB ??= [];
        if (s.Party.MMB.Any(m => m.DF == charaDf))
        {
            return;
        }
        var joined = StarterStateBuilder.CreateCompanionJoinData(charaDf, () => ++s.NextItemId);
        if (joined is null)
        {
            return;
        }
        s.Party.MMB.Add(joined.Value.Member);
        s.Inventory.EQU ??= [];
        s.Inventory.EQU.AddRange(joined.Value.Equips);
        s.Party.FRM ??= [];
        if (s.Party.FRM.Count < 4 && !s.Party.FRM.Any(f => f.DF == charaDf))
        {
            s.Party.FRM.Add(new FormationInfoData { NO = s.Party.FRM.Count + 1, DF = charaDf, IA = 1 });
        }
    }

    /// <summary>
    /// Idempotently grants Chapter 1 (100001001) OG clear rewards, adds Chapter 2 (100002001) as available (STT=2)
    /// without auto-forcing it open outside the gate, and seeds Present 1002 if DF=44 is unfinished.
    /// </summary>
    private void GrantChapter1ClearRewardsAndUnlockCh2Locked(
        PlayerAccount acc,
        PlayerGameState s,
        List<InventoryInfoData>? invAddItems,
        List<QuestDetailData>? changedQuests)
    {
        if (!s.Quests.Any(x => x.DF == 100002001))
        {
            // OG Chapter 1 Clear Reward: EXP Potion Small (50010001) x1 (QTY=50) + Ether (DF=2) x100
            var rewardPotion = CreateInventoryItem(++s.NextItemId, 50010001, 50, qty: 50, plc: 2);
            s.Inventory.RCK ??= [];
            s.Inventory.RCK.Add(rewardPotion);
            invAddItems?.Add(rewardPotion);
            AddWealthLocked(s, df: 2, delta: 100);

            var ch2 = MakeQuest(
                df: 100002001,
                name: "出会い",
                desc: "「ソレル」を誘って出かけよう",
                categ: 1,
                type: 5017,
                questNo: "1",
                stt: 2,
                stp: 1,
                talk: [new QuestConditionsData { DF = 0, BDR = 1, NOW = 0, QTY = 0, kind = 0 }]);
            s.Quests.Insert(0, ch2);
            changedQuests?.Add(ch2);
        }

        if (s.Presents.Count == 0 && !_db.GetCompletedTutorialDfs(acc.Id).Contains(44))
        {
            s.Presents.Add(new PresentInfoData
            {
                ID = 1002,
                TTL = "第1章クリア記念プレゼント",
                MSG = "第1章「オルビュースの探索」クリアおめでとうございます！",
                ICON = 1,
                EPR = "2099-12-31 23:59:59",
                SND = NowJstString(),
                ITEM = [new PresentItemInfoData { DF = 50010001, CNT = 1, QTY = 50, TRT = 0 }],
                WTH = [new PresentWealthInfoData { DF = 1, CNT = 500 }],
                CHR = null
            });
        }
    }

    public (QuestGiveupData Data, QuestSummaryData? QuestDelta) GiveupQuest(PlayerAccount acc, int questDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var q = s.Quests.FirstOrDefault(x => x.DF == questDf);
            if (q is not null && q.CATEG != 1)
            {
                q.STT = 2;
                q.STP = 1;
            }
            SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = q is not null ? new QuestSummaryData { LIST = [q] } : null;
            return (new QuestGiveupData { GV = 1 }, questDelta);
        }
    }

    /// <summary>
    /// Ensures <c>s.Party.ITM</c> is non-null with valid <c>MANU</c>, <c>AUTO</c>, and <c>ENB</c>
    /// populated from battle-usable items in the player's inventory.
    /// </summary>
    private static PartyItemInfoData EnsurePartyItemInfoLocked(PlayerGameState s)
    {
        s.Party.ITM ??= new PartyItemInfoData();
        s.Party.ITM.MANU ??= new PartyItemManualInfoData();
        s.Party.ITM.MANU.LIM = s.Party.ITM.MANU.LIM > 0 ? s.Party.ITM.MANU.LIM : 2;
        s.Party.ITM.MANU.LIST ??= [];
        s.Party.ITM.AUTO ??= [];

        s.Party.ITM.ENB = (s.Inventory.RCK ?? [])
            .Concat(s.Inventory.CON ?? [])
            .Where(x => x.CATEG is 12 or 13 or 14 or 15 or 16)
            .GroupBy(x => (x.DF, x.CATEG))
            .Select(g => g.Key)
            .OrderBy(k => k.DF)
            .Select(k => new PartyItemEnableData { DF = k.DF, CATEG = k.CATEG })
            .ToList();

        return s.Party.ITM;
    }

    public (PartyItemInfoData Itm, PartyInfoData Party, InventoryListData Inv) GetPartyItemInfo(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var itm = EnsurePartyItemInfoLocked(s);
            return (itm, s.Party, s.Inventory);
        }
    }

    public (PartyItemInfoData Itm, PartyInfoData Party) ChoosePartyItems(PlayerAccount acc, PartyItemChooseRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var itm = EnsurePartyItemInfoLocked(s);

            if (req?.ITEM is not null)
            {
                itm.MANU!.LIST = req.ITEM
                    .Where(x => x.DF > 0)
                    .Select(x => new PartyItemData { NO = x.NO, DF = x.DF, CNT = Math.Max(1, x.CNT) })
                    .ToList();
            }
            if (req?.AI is not null)
            {
                itm.AUTO = req.AI
                    .Where(x => x.DF > 0)
                    .Select(x => new PartyItemData { NO = x.NO, DF = x.DF, CNT = Math.Max(1, x.CNT) })
                    .ToList();
            }
            if (req?.TUTO is { DF: > 0 })
            {
                _db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
            }

            SaveLocked(acc.Id, s);
            return (itm, s.Party);
        }
    }

    public PartyInfoData ChoosePartyEquip(PlayerAccount acc, PartyEquipChooseRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (req is not null)
            {
                var charaDf = req.DF > 0 ? req.DF : 1;
                var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == charaDf);
                if (mmb is not null)
                {
                    mmb.EQU = new EquipDataModel
                    {
                        HD = req.EQU.HD,
                        WR = req.EQU.WR,
                        WL = req.EQU.WL,
                        BD = req.EQU.BD,
                        AC = req.EQU.AC.Select(a => new EquipAccessoryData { NO = a.NO, ID = a.ID }).ToList(),
                        HD_V = req.EQU.HD_V,
                        SD_V = req.EQU.SD_V
                    };
                    if (req.CD_V is { Length: 9 })
                    {
                        mmb.CD_V = [.. req.CD_V];
                    }
                    // Keep EC aligned across inventory
                    var equippedIds = new HashSet<long> { req.EQU.HD, req.EQU.WR, req.EQU.WL, req.EQU.BD };
                    foreach (var a in req.EQU.AC) equippedIds.Add(a.ID);
                    equippedIds.Remove(0);
                    foreach (var it in (s.Inventory.EQU ?? []).Concat(s.Inventory.RCK ?? []))
                    {
                        if (equippedIds.Contains(it.ID)) it.EC = charaDf;
                        else if (it.EC == charaDf) it.EC = 0;
                    }
                }
                if (req.TUTO is { DF: > 0 })
                {
                    _db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
                }
                SaveLocked(acc.Id, s);
            }
            return s.Party;
        }
    }

    private static CharaDetailExactData ToCharaDetailExact(PartyMemberData mmb)
    {
        static EquipSlotData ToSlot(EquipDataModel? e) => new()
        {
            HD = e?.HD ?? 0,
            WR = e?.WR ?? 0,
            WL = e?.WL ?? 0,
            BD = e?.BD ?? 0,
            AC = e?.AC?.Select(a => new EquipAccessorySlotData { NO = a.NO, ID = a.ID }).ToList() ?? [],
            HD_V = e?.HD_V ?? 0,
            SD_V = e?.SD_V ?? 0
        };
        var cdv = new int[9];
        if (mmb.CD_V is { Length: > 0 }) Array.Copy(mmb.CD_V, cdv, Math.Min(9, mmb.CD_V.Length));

        return new CharaDetailExactData
        {
            DF = mmb.DF,
            ICON = mmb.ICON,
            EQU = ToSlot(mmb.EQU),
            SUB = [],
            ELM = [],
            MK = mmb.MK,
            STT = new CharaStatusData { LV = mmb.LV, EXP = mmb.EXP, GRD = mmb.GRD, FDM = mmb.FDM, LVCAP = mmb.LVCAP, SEL = 0 },
            CD_EQU = ToSlot(mmb.CD_EQU),
            CD_V = cdv,
            BAL = mmb.BAL ?? []
        };
    }

    public PartyMemberShowData ShowPartyMember(PlayerAccount acc, int charaDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == (charaDf > 0 ? charaDf : 1)) ?? s.Party.MMB![0];
            return new PartyMemberShowData { CH = ToCharaDetailExact(mmb) };
        }
    }

    public PartyEquipRecommendData RecommendPartyEquip(PlayerAccount acc, int charaDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == (charaDf > 0 ? charaDf : 1)) ?? s.Party.MMB![0];
            return new PartyEquipRecommendData { CH = ToCharaDetailExact(mmb) };
        }
    }

    public (PresentReceiveData Data, PresentListData Presents, InventoryListData InvAdd, WealthListData Wealth, InventoryListData FullInv)
        ReceivePresents(PlayerAccount acc, long[] ids)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var targetSet = ids.Length > 0 ? ids.ToHashSet() : s.Presents.Select(p => p.ID).ToHashSet();
            var prd = new List<PresentReceiveItemResultData>();
            var added = new List<InventoryInfoData>();

            var toReceive = s.Presents.Where(p => targetSet.Contains(p.ID)).ToList();
            foreach (var p in toReceive)
            {
                foreach (var it in p.ITEM ?? [])
                {
                    var cnt = Math.Max(1, it.CNT);
                    for (var c = 0; c < cnt; c++)
                    {
                        var created = CreateInventoryItem(++s.NextItemId, it.DF, GetItemCategory(it.DF), qty: Math.Max(1, it.QTY), plc: 2);
                        s.Inventory.RCK ??= [];
                        s.Inventory.RCK.Add(created);
                        added.Add(created);
                    }
                }
                foreach (var w in p.WTH ?? [])
                {
                    AddWealthLocked(s, w.DF, w.CNT);
                }
                // OG PresentManager.CreateReceivedMessage treats PRD as failed items (valid REASON keys: 97, 113, 99999).
                s.Presents.Remove(p);
            }

            SaveLocked(acc.Id, s);
            return (
                new PresentReceiveData { PRD = prd, SORECE = 0 },
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                MakeInvAdd([.. added]),
                s.Wealth,
                s.Inventory
            );
        }
    }

    private static void AddWealthLocked(PlayerGameState s, int df, int delta)
    {
        s.Wealth.LIST ??= [];
        var entry = s.Wealth.LIST.FirstOrDefault(w => w.DF == df);
        if (entry is null)
        {
            entry = new WealthInfoData { DF = df, CHG = new WealthCompensationData { PRC = 0, GVN = 0 } };
            s.Wealth.LIST.Add(entry);
        }
        entry.CHG.GVN = Math.Max(0, entry.CHG.GVN + delta);
    }

    public PlayerInfoData GetPlayerInfo(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == 1) ?? s.Party.MMB![0];
            var cdv = new int[9];
            if (mmb.CD_V is { Length: > 0 })
            {
                Array.Copy(mmb.CD_V, cdv, Math.Min(9, mmb.CD_V.Length));
            }

            return new PlayerInfoData
            {
                UID = acc.Id,
                UCD = acc.Code,
                NA = acc.Name,
                TTL = new DegreeInfoData { DF = 1, STP = 1 },
                CMT = string.Empty,
                LAR = 1,
                LAT = NowJstString(),
                LLT = NowJstString(),
                LV = mmb.LV,
                LVCAP = mmb.LVCAP,
                DF = mmb.DF,
                MK = mmb.MK ?? new AppearanceInfoData(),
                GRD = mmb.GRD,
                EXP = mmb.EXP,
                FDM = mmb.FDM,
                EQU = mmb.EQU ?? new EquipDataModel(),
                SUB = [],
                INV = s.Inventory.EQU ?? [],
                CD_EQU = mmb.CD_EQU ?? new EquipDataModel(),
                CD_V = cdv,
                TTLS = []
            };
        }
    }

    #endregion
}
