using System.Collections.Concurrent;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Game.Services;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Game;

/// <summary>
/// Unit-of-Work state store with per-player re-entrant locking (eliminating global lock contention),
/// observer post-load migration pipeline, ephemeral session caches, and shared Layer-0 primitives.
/// </summary>
public sealed class PlayerStateStore
{
    internal static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };

    private readonly IPlayerRepository _db;
    private readonly IGameConfigProvider _configStore;
    private readonly ILocalizationProvider _loc;
    private readonly IMasterDataRepository _master;
    private readonly string _spawnListDir;
    private readonly Func<string, bool>? _hasVersionAsset;
    private readonly object _statesLock = new();
    private readonly object _globalLock = new();
    private readonly ConcurrentDictionary<long, object> _playerLocks = new();
    private readonly Dictionary<long, PlayerGameState> _states = new();
    private readonly List<Func<PlayerAccount, PlayerGameState, bool>> _postLoadHooks = [];
    private readonly List<Action<PlayerGameState>> _postCreateHooks = [];
    private readonly List<Func<PartyMemberData, bool>> _blazeArtsInitHooks = [];

    internal IPlayerRepository Db => _db;
    internal IGameConfigProvider ConfigStore => _configStore;
    internal ILocalizationProvider Loc => _loc;
    internal IMasterDataRepository Master => _master;
    internal string SpawnListDir => _spawnListDir;
    internal Func<string, bool>? HasVersionAsset => _hasVersionAsset;
    internal object GlobalLock => _globalLock;

    internal ConcurrentDictionary<long, int> RoomToArea { get; } = new();
    internal ConcurrentDictionary<long, int> PlayerCurrentArea { get; } = new();
    internal ConcurrentDictionary<(long PlayerId, int AreaId), FieldSessionState> FieldSessions { get; } = new();
    internal ConcurrentDictionary<(long PlayerId, int DungeonId, int FloorNo), FieldDataPayload> DungeonFloorCache { get; } = new();
    internal ConcurrentDictionary<long, (int DungeonId, int FloorNo)> ActiveDungeon { get; } = new();
    internal ConcurrentDictionary<long, DateTime> FairyPowderExpiryUtc { get; } = new();
    internal ConcurrentDictionary<long, ActiveBattleSession> ActiveBattleSessions { get; } = new();
    internal ConcurrentDictionary<int, FieldDataPayload> SpawnTemplateCache { get; } = new();
    internal ConcurrentDictionary<(int AreaId, int SpotNo), int> SpotKinds { get; } = new();
    internal ConcurrentDictionary<(int AreaId, int GimmickNo), string> GimmickPrefabs { get; } = new();
    internal ConcurrentDictionary<(long PlayerId, int DungeonId, int FloorNo, int SpotNo), DungeonSpotMeta> DungeonSpotMeta { get; } = new();
    internal ConcurrentDictionary<(long PlayerId, int DungeonId, int FloorNo, int GimmickNo), int> DungeonGimmickPos { get; } = new();
    internal ConcurrentDictionary<(long PlayerId, int DungeonId, int FloorNo), List<(int Pos, int Cnt)>> DungeonFloorQuestAreaAnchors { get; } = new();
    internal ConcurrentDictionary<int, List<EnemySpotData>> QuestEnemyTemplateCache { get; } = new();
    internal ConcurrentDictionary<int, List<GimmickSpotData>> QuestAreaTemplateCache { get; } = new();
    internal ConcurrentDictionary<(int AreaId, int Pos), (double X, double Z)> EnemySpotCoords { get; } = new();

    public PlayerStateStore(
        IPlayerRepository db,
        IGameConfigProvider configStore,
        ILocalizationProvider loc,
        IMasterDataRepository master,
        string spawnListDir,
        Func<string, bool>? hasVersionAsset = null)
    {
        _db = db;
        _configStore = configStore;
        _loc = loc;
        _master = master;
        _spawnListDir = spawnListDir;
        _hasVersionAsset = hasVersionAsset;
    }

    public object GetPlayerLock(long playerId) => _playerLocks.GetOrAdd(playerId, _ => new object());

    public void RegisterPostLoadHook(Func<PlayerAccount, PlayerGameState, bool> hook) => _postLoadHooks.Add(hook);
    public void RegisterPostCreateHook(Action<PlayerGameState> hook) => _postCreateHooks.Add(hook);
    public void RegisterBlazeArtsInitHook(Func<PartyMemberData, bool> hook) => _blazeArtsInitHooks.Add(hook);

    internal bool TryGetState(long playerId, out PlayerGameState state)
    {
        lock (_statesLock) return _states.TryGetValue(playerId, out state!);
    }

    public T ExecuteLocked<T>(PlayerAccount acc, Func<PlayerGameState, T> action)
    {
        lock (GetPlayerLock(acc.Id))
        {
            return action(GetOrLoadLocked(acc));
        }
    }

    public void ExecuteLocked(PlayerAccount acc, Action<PlayerGameState> action)
    {
        lock (GetPlayerLock(acc.Id))
        {
            action(GetOrLoadLocked(acc));
        }
    }

    internal void ClearVolatileFieldCaches()
    {
        SpawnTemplateCache.Clear();
        QuestEnemyTemplateCache.Clear();
        QuestAreaTemplateCache.Clear();
        SpotKinds.Clear();
        GimmickPrefabs.Clear();
        EnemySpotCoords.Clear();
    }


    internal string L(string idText, string fallbackJp) => _loc.T(idText, fallbackJp);

    internal string LF(string idText, string fallbackJp, params object[] args) => _loc.Format(idText, fallbackJp, args);

    internal GameConfigSnapshot Config => _configStore.Current;

    public void EvictPlayerState(long playerId)
    {
        lock (_statesLock)
        {
            _states.Remove(playerId);
        }
        PlayerCurrentArea.TryRemove(playerId, out _);
        ActiveDungeon.TryRemove(playerId, out _);
        FairyPowderExpiryUtc.TryRemove(playerId, out _);
        ActiveBattleSessions.TryRemove(playerId, out _);
        foreach (var k in FieldSessions.Keys.Where(x => x.PlayerId == playerId).ToList())
            FieldSessions.TryRemove(k, out _);
        foreach (var k in DungeonFloorCache.Keys.Where(x => x.PlayerId == playerId).ToList())
            DungeonFloorCache.TryRemove(k, out _);
        foreach (var k in DungeonSpotMeta.Keys.Where(x => x.PlayerId == playerId).ToList())
            DungeonSpotMeta.TryRemove(k, out _);
        foreach (var k in DungeonGimmickPos.Keys.Where(x => x.PlayerId == playerId).ToList())
            DungeonGimmickPos.TryRemove(k, out _);
        foreach (var k in DungeonFloorQuestAreaAnchors.Keys.Where(x => x.PlayerId == playerId).ToList())
            DungeonFloorQuestAreaAnchors.TryRemove(k, out _);
    }

    internal static string NowJstString() => DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");

    internal static string ToJstString(DateTime utc) => utc.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");

    internal int GetItemCategory(int df) =>
        _master.GetItemMasterLookup().ByDf.TryGetValue(df, out var item)
            ? item.Categ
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

    internal static int PickWeightedId((int Id, int Weight)[] pool, int fallback = 0)
    {
        if (pool.Length == 0) return fallback;
        var total = pool.Sum(p => Math.Max(1, p.Weight));
        var roll = Random.Shared.Next(total);
        var acc = 0;
        foreach (var entry in pool)
        {
            acc += Math.Max(1, entry.Weight);
            if (roll < acc) return entry.Id;
        }
        return pool[0].Id;
    }

    internal static bool IsEquipCategory(int categ) => categ is >= 20 and <= 49;

    internal int GetSubSlotLimit(int grade)
    {
        var g = Config.Global;
        return Math.Max(g.SubEquipBaseSlots, g.SubEquipBaseSlots + Math.Max(0, grade - g.SubEquipBaseGrade));
    }

    /// <summary>
    /// OG skill.json (313501..313505) durability uses loaded from GatherToolRule.csv (RuleType=ToolDurability).
    /// </summary>
    internal static int ResolveFairyToolMaxUses(int itemDf, int qty, GameConfigSnapshot cfg)
    {
        var snap = cfg;
        var exactMatch = snap.GatherToolRules
            .FirstOrDefault(r => r.RuleType == AoGatherToolRuleType.ToolDurability
                && r.ToolItemDf == itemDf
                && qty >= r.MinQty && qty <= r.MaxQty);
        if (exactMatch is not null)
        {
            return Math.Max(1, exactMatch.Value);
        }
        return 1;
    }

    internal const int MaxWealthAmount = 999_999_999;

    internal InventoryInfoData CreateInventoryItem(long id, int df, int categ, int qty = 50, int plc = 2, int ec = 0, int qtExp = -1, int trt = 0)
    {
        var snap = Config;
        var g = snap.Global;
        var isEquip = IsEquipCategory(categ);
        var defaultLimit = Math.Max(1, g.DefaultQualityLimit);
        var maxLimit = Math.Max(defaultLimit, g.LimitFloodTargetQualityLimit);
        var safeQty = isEquip ? Math.Clamp(qty, 1, maxLimit) : Math.Clamp(qty, 1, defaultLimit);
        var qtyLimit = isEquip && safeQty > defaultLimit ? maxLimit : defaultLimit;
        var tier = EnhanceService.ResolveEquipQualityTier(safeQty, qtyLimit, snap);
        return new()
        {
            ID = id,
            DF = df,
            CATEG = categ,
            QTY = safeQty,
            QTYLM = qtyLimit,
            QUA = ResolveFairyToolMaxUses(df, safeQty, snap),
            STT = isEquip
                ? new InventoryStatusData { LV = 1, LVCAP = tier.LvCap, LVBRK = tier.LvBrk, EXP = 0 }
                : new InventoryStatusData { LV = 0, LVCAP = 0, LVBRK = 0, EXP = 0 },
            TRT = trt,
            HLD = 0,
            EC = ec,
            PLC = plc,
            NEW = 0,
            QTEXP = qtExp >= 0 ? qtExp : EnhanceService.ComputeQualityExp(safeQty, snap)
        };
    }

    internal static InventoryInfoData CloneWithNewFlag(InventoryInfoData item, int newFlag = 1) => new()
    {
        ID = item.ID,
        DF = item.DF,
        CATEG = item.CATEG,
        QTY = item.QTY,
        QTYLM = item.QTYLM,
        QUA = item.QUA,
        STT = item.STT is null
            ? null
            : new InventoryStatusData { LV = item.STT.LV, LVCAP = item.STT.LVCAP, LVBRK = item.STT.LVBRK, EXP = item.STT.EXP },
        TRT = item.TRT,
        HLD = item.HLD,
        EC = item.EC,
        PLC = item.PLC,
        NEW = newFlag,
        QTEXP = item.QTEXP
    };

    internal int GetEffectiveContainerSize(PlayerGameState s) =>
        Config.Global.ContainerSize + Math.Max(0, s.ContainerExpandCount) * Math.Max(0, Config.Global.ContainerExpandStep);

    internal int GetEffectiveRucksackSize(PlayerGameState s) =>
        Config.Global.RucksackSize + Math.Max(0, s.RuckExpandCount) * Math.Max(0, Config.Global.RuckExpandStep);

    internal void SyncInventoryCounts(InventoryListData inv, PlayerGameState? state = null)
    {
        var g = Config.Global;
        inv.CON ??= [];
        inv.RCK ??= [];
        inv.EQU ??= [];
        inv.CD_EQU ??= [];
        inv.INFO ??= new InventoryListInfoData();
        inv.INFO.CON.CNT = inv.CON.Count;
        inv.INFO.CON.SZ = state is not null
            ? GetEffectiveContainerSize(state)
            : Math.Max(g.ContainerSize, inv.INFO.CON.SZ);
        inv.INFO.RCK.CNT = inv.RCK.Count;
        inv.INFO.RCK.SZ = state is not null
            ? GetEffectiveRucksackSize(state)
            : Math.Max(g.RucksackSize, inv.INFO.RCK.SZ);
    }

    internal InventoryListData MakeInvAdd(params InventoryInfoData[] addedRck)
    {
        var g = Config.Global;
        var list = addedRck.Select(x => CloneWithNewFlag(x, 1)).ToList();
        return new InventoryListData
        {
            INFO = new InventoryListInfoData
            {
                CON = new InventoryListHaveData { CNT = 0, SZ = g.ContainerSize },
                RCK = new InventoryListHaveData { CNT = list.Count, SZ = g.RucksackSize }
            },
            CON = [],
            RCK = list,
            EQU = [],
            CD_EQU = []
        };
    }

    internal PlayerGameState CreateInitialState(PlayerAccount acc)
    {
        var snap = Config;
        var gender = acc.Gender > 0 ? acc.Gender : 2;
        var inv = StarterStateBuilder.BuildInventory(gender, snap);
        SyncInventoryCounts(inv);

        var recipes = snap.StarterRecipes
            .Where(r => r.UnlockOnStart)
            .Select(r => new RecipeInfoData { DF = r.RecipeDf, VL = r.VisibilityLv, NEW = 1, NUM = 0, GFDT = string.Empty })
            .OrderBy(r => r.DF)
            .ToList();

        var starterPresents = snap.Presents
            .Where(p => p.TriggerKey == AoPresentTrigger.Starter)
            .Select(ToPresentInfoData)
            .ToList();

        var starterQuests = snap.Quests
            .Where(q => q.IsStarter)
            .Select(StarterStateBuilder.MakeQuestFromConfig)
            .ToList();

        var starter = new PlayerGameState
        {
            NextItemId = 1000,
            NextRoomId = 10000,
            Party = StarterStateBuilder.BuildParty(acc, snap),
            Inventory = inv,
            Wealth = StarterStateBuilder.BuildWealth(snap),
            Gates = StarterStateBuilder.BuildUnlockGates(),
            Areas = StarterStateBuilder.BuildUnlockAreas(),
            Alchemy = StarterStateBuilder.BuildAlchemy(snap),
            Recipes = recipes,
            Presents = starterPresents,
            Quests = starterQuests
        };
        foreach (var hook in _postCreateHooks) hook(starter);
        starter.AppliedMigrations.Add("companion_rookie_v1");
        starter.AppliedMigrations.Add("enhance_qtexp_lvcap_v1");
        starter.AppliedMigrations.Add("alchemy_exn_v1");
        starter.AppliedMigrations.Add("chara_lvcap_sync_v1");
        starter.AppliedMigrations.Add("equip_qtylm_sync_v1");
        return starter;
    }

    internal PresentInfoData ToPresentInfoData(PresentTemplateRow p) => new()
    {
        ID = p.PresentId,
        TTL = L($"SRV_PRESENT_{p.TriggerKey}_TITLE", p.Title),
        MSG = L($"SRV_PRESENT_{p.TriggerKey}_MSG", p.Message),
        ICON = p.Icon,
        EPR = string.IsNullOrWhiteSpace(p.ExpireDate) ? "2099-12-31 23:59:59" : p.ExpireDate,
        SND = NowJstString(),
        ITEM = p.Items.Length > 0
            ? p.Items.Select(x => new PresentItemInfoData { DF = x.Df, CNT = x.Cnt, QTY = x.Qty, TRT = x.Trt }).ToArray()
            : null,
        WTH = p.Wealth.Length > 0
            ? p.Wealth.Select(x => new PresentWealthInfoData { DF = x.Df, CNT = x.Amt }).ToArray()
            : null,
        CHR = null
    };

    internal static void SyncMemberRolesLocked(PlayerGameState state)
    {
        var battleSet = (state.Party.FRM ?? []).Where(f => f is not null && f.DF > 0).Select(f => f.DF).ToHashSet();
        var activeHuntMap = new Dictionary<int, (int Fid, string CmpDt)>();
        foreach (var slot in (state.TreasureSlots ?? []).OrderBy(sl => sl.Fid))
        {
            if (slot.Status == (int)AoHuntStatus.Idle || slot.Members is null) continue;
            var cmpDt = slot.CompleteAtUtc.HasValue ? ToJstString(slot.CompleteAtUtc.Value) : string.Empty;
            foreach (var m in slot.Members)
            {
                if (m is not null && m.DF > 0)
                {
                    activeHuntMap.TryAdd(m.DF, (slot.Fid, cmpDt));
                }
            }
        }

        foreach (var mmb in state.Party.MMB ?? [])
        {
            mmb.ROLE ??= new MemberRoleData();
            if (battleSet.Contains(mmb.DF))
            {
                mmb.ROLE.ROLETYPE = 1;
                mmb.ROLE.FID = 0;
                mmb.ROLE.ROLETM = string.Empty;
            }
            else if (activeHuntMap.TryGetValue(mmb.DF, out var h))
            {
                mmb.ROLE.ROLETYPE = 2;
                mmb.ROLE.FID = h.Fid;
                mmb.ROLE.ROLETM = h.CmpDt;
            }
            else
            {
                mmb.ROLE.ROLETYPE = 0;
                mmb.ROLE.FID = 0;
                mmb.ROLE.ROLETM = string.Empty;
            }
        }
    }

    internal bool NormalizePresentsLocked(PlayerGameState s)
    {
        s.Presents ??= [];
        if (s.Presents.Count == 0) return false;
        var (_, knownWealthDfs) = _master.GetWealthNameLookup();
        var skillsById = _master.GetSkillMasterLookup().ById;
        var changed = false;
        foreach (var p in s.Presents)
        {
            if (p.ICON != 0 && !knownWealthDfs.Contains(p.ICON))
            {
                p.ICON = 0;
                changed = true;
            }
            if (p.ITEM is { Length: > 0 })
            {
                foreach (var it in p.ITEM)
                {
                    if (it is not null && it.TRT > 0 && !skillsById.ContainsKey(it.TRT))
                    {
                        it.TRT = 0;
                        changed = true;
                    }
                }
            }
            if (!DateTime.TryParse(p.SND, out _))
            {
                p.SND = NowJstString();
                changed = true;
            }
            if (!DateTime.TryParse(p.EPR, out _))
            {
                p.EPR = "2099-12-31 23:59:59";
                changed = true;
            }
            if (p.ITEM is { Length: 0 })
            {
                p.ITEM = null;
                changed = true;
            }
            if (p.WTH is { Length: 0 })
            {
                p.WTH = null;
                changed = true;
            }
            if (p.CHR is { Length: 0 })
            {
                p.CHR = null;
                changed = true;
            }
        }
        return changed;
    }

    internal bool NormalizeGatesLocked(PlayerGameState s)
    {
        s.Gates ??= new();
        if (s.Gates.LIST is not { Length: > 0 } list) return false;
        var lookup = _master.GetGateNameLookup();
        var changed = false;
        foreach (var g in list)
        {
            if (g is null) continue;
            if (string.IsNullOrWhiteSpace(g.NA) || (g.DF == 14 && g.NA == "妖精郷へ"))
            {
                var nm = lookup.TryGetValue(g.DF, out var found) && !string.IsNullOrWhiteSpace(found)
                    ? found
                    : LF("SRV_GATE_FMT", "ゲート {0}", g.DF);
                if (g.NA != nm)
                {
                    g.NA = nm;
                    changed = true;
                }
            }
        }
        return changed;
    }

    internal UnlockGateListData BuildLocalizedGates(UnlockGateListData src)
    {
        if (src.LIST is not { Length: > 0 } list) return src;
        if (!_loc.IsEnglish) return src;
        return new UnlockGateListData
        {
            LIST = list.Select(g =>
            {
                if (g is null) return g!;
                var key = $"MST_gateInfo_{g.DF}_strName";
                var na = L(key, g.NA);
                if (g.DF == 14 && na == g.NA) na = L("MST_gateInfo_14_r19_strName", g.NA);
                return new UnlockGateData { DF = g.DF, NA = na };
            }).ToArray()
        };
    }

    internal AppearanceInfoData? BuildLocalizedAppearance(int charaDf, AppearanceInfoData? mk)
    {
        if (mk is null || !_loc.IsEnglish || charaDf == 1) return mk;
        return new AppearanceInfoData
        {
            NAME = L($"MST_chara_{charaDf}_NAME", mk.NAME),
            GEN = mk.GEN,
            HAI = mk.HAI,
            HAI_C = mk.HAI_C,
            SKI = mk.SKI,
            FAC = mk.FAC,
            EYE = mk.EYE
        };
    }

    internal PartyInfoData BuildLocalizedParty(PartyInfoData src)
    {
        if (!_loc.IsEnglish || src.MMB is not { Count: > 0 }) return src;
        return new PartyInfoData
        {
            ITM = src.ITM,
            FRM = src.FRM,
            BA_USG_CNT = src.BA_USG_CNT,
            MMB = src.MMB.Select(m =>
            {
                if (m is null) return m!;
                var descDf = m.DF == 1 && m.GEN == 2 ? 2 : m.DF;
                return new PartyMemberData
                {
                    DF = m.DF,
                    GEN = m.GEN,
                    NA = m.DF == 1 ? m.NA : L($"MST_chara_{m.DF}_NAME", m.NA),
                    ICON = m.ICON,
                    DESC = L($"MST_chara_{descDf}_DESC", m.DESC),
                    CTG = m.CTG,
                    LV = m.LV,
                    EXP = m.EXP,
                    EQU = m.EQU,
                    FAV = m.FAV,
                    MK = BuildLocalizedAppearance(m.DF, m.MK),
                    GRD = m.GRD,
                    FDM = m.FDM,
                    LVCAP = m.LVCAP,
                    CD_EQU = m.CD_EQU,
                    CD_V = m.CD_V,
                    EXP_LV = m.EXP_LV,
                    ROLE = m.ROLE,
                    BAL = m.BAL
                };
            }).ToList()
        };
    }

    internal QuestDetailData BuildLocalizedQuest(QuestDetailData q)
    {
        if (!_loc.IsEnglish || q.DF <= 0) return q;
        return new QuestDetailData
        {
            DF = q.DF,
            NAME = L($"MST_quest_{q.DF}_NAME", q.NAME),
            DESC = L($"MST_quest_{q.DF}_DESC", q.DESC),
            STT = q.STT,
            TL = q.TL,
            CHA_ICON = q.CHA_ICON,
            QUEST_NO = q.QUEST_NO,
            CATEG = q.CATEG,
            TYPE = q.TYPE,
            INT_VAL = q.INT_VAL,
            LAST_ON = q.LAST_ON,
            CST = q.CST,
            ENM = q.ENM,
            BTL = q.BTL,
            MIX = q.MIX,
            SKL = q.SKL,
            ACTSKL = q.ACTSKL,
            DLV = q.DLV,
            GET = q.GET,
            PIC = q.PIC,
            REG = q.REG,
            DUN = q.DUN,
            ARR = q.ARR,
            SPE = q.SPE,
            VIL = q.VIL,
            TALK = q.TALK,
            ARA = q.ARA,
            CLR = q.CLR,
            ALT = q.ALT,
            STP = q.STP,
            UL = q.UL,
            CT = q.CT,
            CC = q.CC,
            LT = q.LT,
            LC = q.LC
        };
    }

    internal QuestSummaryData BuildLocalizedQuestSummary(IEnumerable<QuestDetailData> quests) =>
        new() { LIST = quests.Select(BuildLocalizedQuest).ToArray() };

    internal void SaveLocked(long playerId, PlayerGameState state)
    {
        SyncInventoryCounts(state.Inventory, state);
        SyncMemberRolesLocked(state);
        var json = JsonSerializer.Serialize(state, JsonOpts);
        _db.SaveStateJson(playerId, json);
    }

    public void ResetState(long playerId)
    {
        lock (GetPlayerLock(playerId))
        {
            EvictPlayerState(playerId);
            _db.ResetPlayer(playerId);
        }
    }

    public void ResetAll()
    {
        lock (_globalLock)
        {
            lock (_statesLock)
            {
                _states.Clear();
            }
            PlayerCurrentArea.Clear();
            RoomToArea.Clear();
            FieldSessions.Clear();
            DungeonFloorCache.Clear();
            ActiveDungeon.Clear();
            FairyPowderExpiryUtc.Clear();
            ActiveBattleSessions.Clear();
            DungeonSpotMeta.Clear();
            DungeonGimmickPos.Clear();
            DungeonFloorQuestAreaAnchors.Clear();
            _db.ResetAllPlayers();
        }
    }

    public void SyncAppearance(PlayerAccount acc)
    {
        lock (GetPlayerLock(acc.Id))
        {
            var s = GetOrLoadLocked(acc);
            var mk = StarterStateBuilder.BuildAppearance(acc, Config);
            var hero = s.Party.MMB?.FirstOrDefault(m => m.DF == 1);
            if (hero is not null)
            {
                hero.GEN = mk.GEN;
                hero.NA = mk.NAME;
                hero.MK = mk;
            }
            SaveLocked(acc.Id, s);
        }
    }

    internal int GetHighestClearedMainChapterLocked(PlayerGameState s)
    {
        var catalog = _master.GetMasterQuestCatalog();
        return catalog.AllQuests
            .Where(q => q.Categ == (int)AoQuestCategory.Main && !q.Invisible && q.Chapter > 0)
            .GroupBy(q => q.Chapter)
            .Where(grp => grp.All(q => s.ClearedQuestDfs.Contains(q.Df)))
            .Select(grp => grp.Key)
            .DefaultIfEmpty(0)
            .Max();
    }

    public PartyInfoData GetParty(PlayerAccount acc)
    {
        lock (GetPlayerLock(acc.Id)) return BuildLocalizedParty(GetOrLoadLocked(acc).Party);
    }

    public InventoryListData GetInventory(PlayerAccount acc)
    {
        lock (GetPlayerLock(acc.Id)) return GetOrLoadLocked(acc).Inventory;
    }

    public WealthListData GetWealth(PlayerAccount acc)
    {
        lock (GetPlayerLock(acc.Id)) return GetOrLoadLocked(acc).Wealth;
    }

    public PresentListData GetPresentList(PlayerAccount acc)
    {
        lock (GetPlayerLock(acc.Id))
        {
            var s = GetOrLoadLocked(acc);
            if (NormalizePresentsLocked(s)) SaveLocked(acc.Id, s);
            return new PresentListData { CNT = s.Presents.Count, LIST = s.Presents };
        }
    }

    public QuestDetailData GetQuest(PlayerAccount acc, int df)
    {
        lock (GetPlayerLock(acc.Id))
        {
            var s = GetOrLoadLocked(acc);
            var existing = s.Quests.FirstOrDefault(q => q.DF == df);
            if (existing is not null) return BuildLocalizedQuest(existing);
            var catalog = _master.GetMasterQuestCatalog();
            if (catalog.QuestsByDf.TryGetValue(df, out var m))
            {
                return BuildLocalizedQuest(MasterQuestCatalog.BuildQuestDetail(m, (int)AoQuestState.Impossible, (int)AoQuestStep.BeforeOrder));
            }
            return new QuestDetailData { DF = df, STT = (int)AoQuestState.Impossible, STP = (int)AoQuestStep.BeforeOrder };
        }
    }

    public FriendListData BuildFriendList()
    {
        var g = Config.Global;
        return new()
        {
            FRND = [],
            APLI = [],
            APLD = [],
            IGNR = [],
            RCNT = [],
            MAX = new FriendLimitData { FRND = g.MaxFriends, IGNR = g.MaxIgnore, RCNT = g.MaxRecent }
        };
    }

    internal static InventoryInfoData? FindItemById(PlayerGameState s, long id) =>
        s.Inventory.EQU?.FirstOrDefault(x => x.ID == id)
        ?? s.Inventory.RCK?.FirstOrDefault(x => x.ID == id)
        ?? s.Inventory.CON?.FirstOrDefault(x => x.ID == id);

    internal static void AddWealthLocked(PlayerGameState s, int df, int delta)
    {
        s.Wealth.LIST ??= [];
        var entry = s.Wealth.LIST.FirstOrDefault(w => w.DF == df);
        if (entry is null)
        {
            entry = new WealthInfoData { DF = df, CHG = new WealthCompensationData { PRC = 0, GVN = 0 } };
            s.Wealth.LIST.Add(entry);
        }
        entry.CHG ??= new WealthCompensationData { PRC = 0, GVN = 0 };
        var curFree = Math.Max(0L, entry.CHG.GVN);
        var curPaid = Math.Max(0L, entry.CHG.PRC);
        if (delta >= 0)
        {
            var room = Math.Max(0L, MaxWealthAmount - (curFree + curPaid));
            var add = Math.Min((long)delta, room);
            entry.CHG.GVN = (int)(curFree + add);
            entry.CHG.PRC = (int)Math.Min(curPaid, MaxWealthAmount);
        }
        else
        {
            entry.CHG.GVN = (int)Math.Max(0L, curFree + delta);
        }
    }

    internal PlayerGameState? TryReadStateReadOnlyLocked(PlayerAccount acc)
    {
        lock (_statesLock)
        {
            if (_states.TryGetValue(acc.Id, out var cached))
                return cached;
        }

        var json = _db.GetStateJson(acc.Id);
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<PlayerGameState>(json, JsonOpts);
        }
        catch (Exception ex)
        {
            AoDiag.Warn("StateStore", $"Read-only inspect failed to parse state for player {acc.Id}", ex);
            return null;
        }
    }

    internal PlayerGameState GetOrLoadLocked(PlayerAccount acc)
    {
        lock (_statesLock)
        {
            if (_states.TryGetValue(acc.Id, out var cached))
            {
                SyncInventoryCounts(cached.Inventory, cached);
                return cached;
            }
        }

        var json = _db.GetStateJson(acc.Id);
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<PlayerGameState>(json, JsonOpts);
                if (loaded is not null && loaded.Party.MMB is { Count: > 0 })
                {
                    var presentPatched = NormalizePresentsLocked(loaded);
                    var gatePatched = NormalizeGatesLocked(loaded);
                    SyncInventoryCounts(loaded.Inventory, loaded);
                    loaded.SubEquips ??= new();
                    loaded.EquipFavCd ??= [];
                    loaded.EquipFavSub ??= [];
                    loaded.EquipFavs ??= [];
                    loaded.ClearedQuestDfs ??= [];
                    loaded.QuestClearCounts ??= new();
                    loaded.QuestLastClearedJst ??= new();
                    loaded.UnlockedFlags ??= new();
                    loaded.ObtainedItemDfs ??= [];
                    loaded.AppliedMigrations ??= [];
                    loaded.Stats ??= new();
                    loaded.Stats.KillsByEnemyKind ??= [];
                    loaded.Stats.KillsByEnemyDf ??= [];
                    loaded.DailyMission ??= new();
                    loaded.DailyMission.ProgressByNo ??= [];
                    loaded.TreasureSlots ??= [];
                    loaded.ShopPurchases ??= [];
                    loaded.LoginBonus ??= new();
                    loaded.ProfileComment ??= string.Empty;
                    loaded.EquippedTitle ??= new() { DF = 1, STP = 1 };

                    // Insert into _states BEFORE executing post-load hooks so re-entrant domain calls never recurse.
                    lock (_statesLock)
                    {
                        _states[acc.Id] = loaded;
                    }

                    var hookPatched = false;
                    foreach (var hook in _postLoadHooks)
                    {
                        if (hook(acc, loaded)) hookPatched = true;
                    }

                    SyncMemberRolesLocked(loaded);
                    if (presentPatched || gatePatched || hookPatched)
                    {
                        SaveLocked(acc.Id, loaded);
                    }
                    return loaded;
                }
            }
            catch (Exception ex)
            {
                AoDiag.Warn("StateStore", $"Re-initializing corrupt state for player {acc.Id}", ex);
            }
        }

        var fresh = CreateInitialState(acc);
        lock (_statesLock)
        {
            _states[acc.Id] = fresh;
        }
        SaveLocked(acc.Id, fresh);
        return fresh;
    }

    internal static int GetWealthAmountLocked(PlayerGameState s, int df)
    {
        var entry = s.Wealth.LIST?.FirstOrDefault(w => w.DF == df);
        if (entry?.CHG is null) return 0;
        var total = (long)Math.Max(0, entry.CHG.PRC) + Math.Max(0, entry.CHG.GVN);
        return (int)Math.Clamp(total, 0L, MaxWealthAmount);
    }

    internal static bool TrySpendWealthLocked(PlayerGameState s, int df, int amount)
    {
        if (amount <= 0) return true;
        var entry = s.Wealth.LIST?.FirstOrDefault(w => w.DF == df);
        if (entry?.CHG is null) return false;
        var free = Math.Max(0L, entry.CHG.GVN);
        var paid = Math.Max(0L, entry.CHG.PRC);
        if (free + paid < amount) return false;

        long rem = amount;
        var fromGvn = Math.Min(free, rem);
        entry.CHG.GVN = (int)(free - fromGvn);
        rem -= fromGvn;
        if (rem > 0)
        {
            entry.CHG.PRC = (int)Math.Max(0L, paid - rem);
        }
        return true;
    }

    internal BattleResultCharaInfoData ApplyMemberExpLocked(
        PartyMemberData m,
        int slotNo,
        int gainedExp,
        GameConfigSnapshot snap)
    {
        StarterStateBuilder.SyncLevelFromExp(m, snap);
        var bfBounds = StarterStateBuilder.GetExpBounds(m.EXP_LV, m.LV, snap);
        var bf = new BattleResultExpData
        {
            LV = m.LV,
            LVCAP = m.LVCAP,
            EXP = m.EXP,
            THR_H = bfBounds.Max,
            THR_L = bfBounds.Min
        };

        m.EXP += Math.Max(0, gainedExp);
        var cap = Math.Max(1, m.LVCAP > 0 ? m.LVCAP : snap.Global.DefaultHeroLvCap);
        while (m.LV < cap)
        {
            var curBounds = StarterStateBuilder.GetExpBounds(m.EXP_LV, m.LV, snap);
            if (m.EXP < curBounds.Max) break;
            m.LV++;
        }

        foreach (var hook in _blazeArtsInitHooks) hook(m);
        var afBounds = StarterStateBuilder.GetExpBounds(m.EXP_LV, m.LV, snap);
        var af = new BattleResultExpData
        {
            LV = m.LV,
            LVCAP = m.LVCAP,
            EXP = m.EXP,
            THR_H = afBounds.Max,
            THR_L = afBounds.Min
        };

        return new BattleResultCharaInfoData { NO = slotNo, BF = bf, AF = af };
    }

    internal static List<PopupInfoData> MakeEnhanceErrorPop(string caption, string message) =>
    [
        new PopupInfoData
        {
            TYPE = 1,
            CAP = caption,
            MSG = message,
            BTN = [new PopupButtonInfo { ACT = "CLOSE", NA = "OK" }]
        }
    ];

    internal InventoryListData BuildFilteredInventoryViewLocked(
        PlayerGameState s,
        Func<InventoryInfoData, bool>? equPred,
        Func<InventoryInfoData, bool>? rckPred,
        Func<InventoryInfoData, bool>? conPred)
    {
        var equ = equPred is null ? [] : (s.Inventory.EQU ?? []).Where(equPred).ToList();
        var rck = rckPred is null ? [] : (s.Inventory.RCK ?? []).Where(rckPred).ToList();
        var con = conPred is null ? [] : (s.Inventory.CON ?? []).Where(conPred).ToList();
        return new InventoryListData
        {
            INFO = new InventoryListInfoData
            {
                CON = new InventoryListHaveData { CNT = con.Count, SZ = GetEffectiveContainerSize(s) },
                RCK = new InventoryListHaveData { CNT = rck.Count, SZ = GetEffectiveRucksackSize(s) }
            },
            CON = con,
            RCK = rck,
            EQU = equ,
            CD_EQU = []
        };
    }
}
