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
    public List<EquipFavoInfoData> EquipFavs { get; set; } = [];
    public Dictionary<int, List<SubEquipData>> SubEquips { get; set; } = new();
    public List<EquipFavoInfoData> EquipFavCd { get; set; } = [];
    public List<EquipFavoSubInfoData> EquipFavSub { get; set; } = [];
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
    private const string GateMasterPath = @"E:\PostGitHub\atelier_online_data_unpack\public\jp\export\master\gateInfo.json";
    private const string DungeonMasterPath = @"E:\PostGitHub\atelier_online_data_unpack\public\jp\export\master\dungeonInfo.json";
    private const string CharaMasterPath = @"E:\PostGitHub\atelier_online_data_unpack\public\jp\export\master\chara.json";
    private const string SkillMasterPath = @"E:\PostGitHub\atelier_online_data_unpack\public\jp\export\master\skill.json";

    private sealed record FormulaCurve(double G, double M, double R, double B)
    {
        public int Eval(int lv)
        {
            if (lv <= 1 || R <= 1.0) return (int)Math.Round(B);
            var t = Math.Max(0.0, (lv - 1.0) / (R - 1.0));
            return (int)Math.Max(0, Math.Round(B + (M - B) * Math.Pow(t, G)));
        }
    }

    private sealed record ItemMasterData(
        int Df,
        int Categ,
        int Gen,
        int WpnKind,
        int Rar,
        string Name,
        HashSet<int> AllowedGenders,
        Dictionary<string, FormulaCurve> EquCurves,
        int Fire, int Water, int Wind, int Earth, int Light, int Dark);

    private sealed record EnemyMasterData(
        int Df,
        int Kind,
        int Category,
        bool IsBoss,
        int Size,
        string Desc,
        Dictionary<string, FormulaCurve> Spec,
        int Fire, int Water, int Wind, int Earth, int Light, int Dark);

    private sealed record ActiveBattleEnemy(int No, int EnemyDf, int Level, int DropTier);

    private sealed record ActiveBattleSession(int SpotNo, int AreaId, bool IsDungeon, List<ActiveBattleEnemy> Enemies);

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };
    private static readonly Lazy<(HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind, Dictionary<int, EnemyMasterData> ByDf)> EnemyLookup = new(LoadEnemyLookup);
    private static readonly Lazy<Dictionary<int, int[]>> AreaDropsLookup = new(LoadAreaDropsLookup);
    private static readonly Lazy<(Dictionary<int, ItemMasterData> ByDf, Dictionary<string, int> NameToDf)> ItemMasterLookup = new(LoadItemMasterLookup);
    private static readonly Lazy<Dictionary<int, (int Gen, HashSet<int> WeaponGens)>> CharaWeaponLookup = new(LoadCharaWeaponLookup);
    private static readonly Lazy<(int[] Lv1, int[] Lv2)> MaterialTraitLookup = new(LoadMaterialTraitLookup);
    private static readonly Lazy<Dictionary<int, string>> GateNameLookup = new(LoadGateNameLookup);
    private static readonly Lazy<Dictionary<int, (int ReturnArea, int MaxFloor)>> DungeonMasterLookup = new(LoadDungeonMasterLookup);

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
    private readonly ConcurrentDictionary<(long PlayerId, int DungeonId, int FloorNo), FieldDataPayload> _dungeonFloorCache = new();
    private readonly ConcurrentDictionary<long, (int DungeonId, int FloorNo)> _activeDungeon = new();
    private readonly ConcurrentDictionary<long, DateTime> _fairyPowderExpiryUtc = new();
    private readonly ConcurrentDictionary<long, ActiveBattleSession> _activeBattleSessions = new();
    private readonly ConcurrentDictionary<int, FieldDataPayload> _spawnTemplateCache = new();
    private readonly ConcurrentDictionary<(int AreaId, int SpotNo), int> _spotKinds = new();
    private readonly ConcurrentDictionary<(int AreaId, int GimmickNo), string> _gimmickPrefabs = new();

    public PlayerStateService(PlayerDatabase db)
    {
        _db = db;
    }

    private static string NowJstString() => DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");
    private static string ToJstString(DateTime utc) => utc.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");

    private static int GetItemCategory(int df) =>
        ItemMasterLookup.Value.ByDf.TryGetValue(df, out var item)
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

    private static Dictionary<int, string> LoadGateNameLookup()
    {
        var map = new Dictionary<int, string>();
        if (!File.Exists(GateMasterPath)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(GateMasterPath));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var el in prop.Value.EnumerateArray())
                {
                    if (el.TryGetProperty("iUnlockGateId", out var idEl) && idEl.TryGetInt32(out var id))
                    {
                        var name = el.TryGetProperty("strName", out var nmEl) ? (nmEl.GetString() ?? string.Empty) : string.Empty;
                        map[id] = name;
                    }
                }
                break;
            }
        }
        catch { }
        return map;
    }

    private static Dictionary<int, (int ReturnArea, int MaxFloor)> LoadDungeonMasterLookup()
    {
        var map = new Dictionary<int, (int ReturnArea, int MaxFloor)>();
        if (!File.Exists(DungeonMasterPath)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(DungeonMasterPath));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var el in prop.Value.EnumerateArray())
                {
                    if (!el.TryGetProperty("iDungeonId", out var idEl) || !idEl.TryGetInt32(out var id)) continue;
                    var retArea = el.TryGetProperty("iReturnArea", out var ra) && ra.TryGetInt32(out var rav) ? rav : 1;
                    var maxFlr = el.TryGetProperty("iMaxFloor", out var mf) && mf.TryGetInt32(out var mfv) ? mfv : 5;
                    map[id] = (retArea, maxFlr);
                }
                break;
            }
        }
        catch { }
        return map;
    }

    private static (Dictionary<int, ItemMasterData> ByDf, Dictionary<string, int> NameToDf) LoadItemMasterLookup()
    {
        var byDf = new Dictionary<int, ItemMasterData>();
        var nameToDf = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!File.Exists(ItemMasterPath)) return (byDf, nameToDf);
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(ItemMasterPath));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var el in prop.Value.EnumerateArray())
                {
                    if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                    var categ = el.TryGetProperty("CATEG", out var catEl) && catEl.TryGetInt32(out var cv) ? cv : 11;
                    var gen = el.TryGetProperty("GEN", out var genEl) && genEl.TryGetInt32(out var gv) ? gv : 0;
                    var wpnKind = el.TryGetProperty("WPN_KIND", out var wkEl) && wkEl.TryGetInt32(out var wkv) ? wkv : 0;
                    var rar = el.TryGetProperty("RAR", out var rarEl) && rarEl.TryGetInt32(out var rv) ? rv : 1;
                    var name = el.TryGetProperty("NAME", out var nmEl) ? (nmEl.GetString() ?? string.Empty) : string.Empty;

                    var allowedGenders = new HashSet<int>();
                    if (el.TryGetProperty("EQU_GND", out var gndArr) && gndArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var ge in gndArr.EnumerateArray())
                        {
                            var g = ge.TryGetProperty("GEN", out var geG) && geG.TryGetInt32(out var ggv) ? ggv : 0;
                            var enb = ge.TryGetProperty("ENB", out var geE) && geE.TryGetInt32(out var ev) ? ev : 0;
                            if (g > 0 && enb > 0) allowedGenders.Add(g);
                        }
                    }

                    var equCurves = new Dictionary<string, FormulaCurve>(StringComparer.Ordinal);
                    if (el.TryGetProperty("EQU", out var equEl) && equEl.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var ep in equEl.EnumerateObject())
                        {
                            if (ep.Value.ValueKind != JsonValueKind.Object) continue;
                            var cg = ep.Value.TryGetProperty("G", out var gEl) && gEl.TryGetDouble(out var gv2) ? gv2 : 1.0;
                            var cm = ep.Value.TryGetProperty("M", out var mEl) && mEl.TryGetDouble(out var mv2) ? mv2 : 0.0;
                            var cr = ep.Value.TryGetProperty("R", out var rEl) && rEl.TryGetDouble(out var rv2) ? rv2 : 60.0;
                            var cb = ep.Value.TryGetProperty("B", out var bEl) && bEl.TryGetDouble(out var bv2) ? bv2 : 0.0;
                            equCurves[ep.Name] = new FormulaCurve(cg, cm, cr, cb);
                        }
                    }

                    int fire = 0, water = 0, wind = 0, earth = 0, light = 0, dark = 0;
                    if (el.TryGetProperty("ELM", out var elmEl) && elmEl.ValueKind == JsonValueKind.Object)
                    {
                        if (elmEl.TryGetProperty("FIRE", out var vF) && vF.TryGetInt32(out var ivF)) fire = ivF;
                        if (elmEl.TryGetProperty("WATER", out var vWa) && vWa.TryGetInt32(out var ivWa)) water = ivWa;
                        if (elmEl.TryGetProperty("WIND", out var vWi) && vWi.TryGetInt32(out var ivWi)) wind = ivWi;
                        if (elmEl.TryGetProperty("EARTH", out var vEa) && vEa.TryGetInt32(out var ivEa)) earth = ivEa;
                        if (elmEl.TryGetProperty("LIGHT", out var vLi) && vLi.TryGetInt32(out var ivLi)) light = ivLi;
                        if (elmEl.TryGetProperty("DARK", out var vDa) && vDa.TryGetInt32(out var ivDa)) dark = ivDa;
                    }

                    byDf[df] = new ItemMasterData(df, categ, gen, wpnKind, rar, name, allowedGenders, equCurves, fire, water, wind, earth, light, dark);
                    if (!string.IsNullOrEmpty(name) && !nameToDf.ContainsKey(name))
                    {
                        nameToDf[name] = df;
                    }
                }
                break;
            }
        }
        catch { }
        return (byDf, nameToDf);
    }

    private static Dictionary<int, (int Gen, HashSet<int> WeaponGens)> LoadCharaWeaponLookup()
    {
        var map = new Dictionary<int, (int Gen, HashSet<int> WeaponGens)>();
        if (!File.Exists(CharaMasterPath)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(CharaMasterPath));
            if (!doc.RootElement.TryGetProperty("m_vList", out var list)) return map;
            foreach (var el in list.EnumerateArray())
            {
                if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                var gen = el.TryGetProperty("GEN", out var genEl) && genEl.TryGetInt32(out var gv) ? gv : 2;
                var wpnGens = new HashSet<int>();
                if (el.TryGetProperty("WEAPON", out var wpnArr) && wpnArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var w in wpnArr.EnumerateArray())
                    {
                        if (w.TryGetProperty("GEN", out var wg) && wg.TryGetInt32(out var wgv))
                        {
                            wpnGens.Add(wgv);
                        }
                    }
                }
                map[df] = (gen, wpnGens);
            }
        }
        catch { }
        return map;
    }

    private static (int[] Lv1, int[] Lv2) LoadMaterialTraitLookup()
    {
        var lv1 = new List<int>();
        var lv2 = new List<int>();
        if (!File.Exists(SkillMasterPath)) return ([], []);
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(SkillMasterPath));
            if (!doc.RootElement.TryGetProperty("m_vList", out var list)) return ([], []);
            foreach (var el in list.EnumerateArray())
            {
                if (!el.TryGetProperty("id", out var idEl) || !idEl.TryGetInt32(out var id)) continue;
                if (id is < 100000 or >= 120000) continue;
                var lv = el.TryGetProperty("skillLV", out var lvEl) && lvEl.TryGetInt32(out var lvv) ? lvv : 0;
                if (lv == 1) lv1.Add(id);
                else if (lv == 2) lv2.Add(id);
            }
        }
        catch { }
        return ([.. lv1], [.. lv2]);
    }

    private static bool IsEquipCategory(int categ) => categ is >= 20 and <= 49;

    private static int GetSubSlotLimit(int grade) => Math.Max(5, 5 + Math.Max(0, grade - 2));

    private static InventoryInfoData CreateInventoryItem(long id, int df, int categ, int qty = 50, int plc = 2, int ec = 0, int qtExp = -1, int trt = 0) => new()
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
        TRT = trt,
        HLD = 0,
        EC = ec,
        PLC = plc,
        NEW = 1,
        QTEXP = qtExp >= 0 ? qtExp : Math.Max(0, qty * 100)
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

    private static void SyncMemberRolesLocked(PlayerGameState state)
    {
        var activeDfs = (state.Party.FRM ?? []).Select(f => f.DF).ToHashSet();
        foreach (var mmb in state.Party.MMB ?? [])
        {
            mmb.ROLE ??= new MemberRoleData();
            mmb.ROLE.ROLETM ??= string.Empty;
            mmb.ROLE.ROLETYPE = activeDfs.Contains(mmb.DF) ? 1 : (mmb.ROLE.ROLETYPE == 2 ? 2 : 0);
        }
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
                    loaded.SubEquips ??= new();
                    loaded.EquipFavCd ??= [];
                    loaded.EquipFavSub ??= [];
                    loaded.EquipFavs ??= [];
                    var missingRole = loaded.Party.MMB.Any(m => m.ROLE is null);
                    SyncMemberRolesLocked(loaded);
                    if (presentPatched || missingRole)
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
        SyncMemberRolesLocked(state);
        var json = JsonSerializer.Serialize(state, JsonOpts);
        _db.SaveStateJson(playerId, json);
    }

    public void ResetState(long playerId)
    {
        lock (_lock)
        {
            _states.Remove(playerId);
            _playerCurrentArea.TryRemove(playerId, out _);
            _activeBattleSessions.TryRemove(playerId, out _);
            _activeDungeon.TryRemove(playerId, out _);
            _fairyPowderExpiryUtc.TryRemove(playerId, out _);
            foreach (var k in _fieldSessions.Keys.Where(x => x.PlayerId == playerId).ToList())
            {
                _fieldSessions.TryRemove(k, out _);
            }
            foreach (var k in _dungeonFloorCache.Keys.Where(x => x.PlayerId == playerId).ToList())
            {
                _dungeonFloorCache.TryRemove(k, out _);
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
            _dungeonFloorCache.Clear();
            _activeDungeon.Clear();
            _fairyPowderExpiryUtc.Clear();
            _activeBattleSessions.Clear();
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
            OC_00 = p.OC_00, OC_02 = p.OC_02, OC_04 = p.OC_04, OC_06 = p.OC_06, OC_08 = p.OC_08, OC_10 = p.OC_10,
            OC_12 = p.OC_12, OC_14 = p.OC_14, OC_16 = p.OC_16, OC_18 = p.OC_18, OC_20 = p.OC_20, OC_22 = p.OC_22,
            WEA_FIN = p.WEA_FIN, WEA_CLO = p.WEA_CLO, WEA_RAI = p.WEA_RAI, WEA_SNO = p.WEA_SNO, WEA_AFR = p.WEA_AFR,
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
                OC_00 = g.OC_00, OC_02 = g.OC_02, OC_04 = g.OC_04, OC_06 = g.OC_06, OC_08 = g.OC_08, OC_10 = g.OC_10,
                OC_12 = g.OC_12, OC_14 = g.OC_14, OC_16 = g.OC_16, OC_18 = g.OC_18, OC_20 = g.OC_20, OC_22 = g.OC_22,
                WEA_FIN = g.WEA_FIN, WEA_CLO = g.WEA_CLO, WEA_RAI = g.WEA_RAI, WEA_SNO = g.WEA_SNO, WEA_AFR = g.WEA_AFR,
                DF = g.DF,
                STA = act ? 1 : g.STA,
                KILL = act ? 1 : 0
            };
        }).ToArray();

        var ens = cached.ENS.Select(e => new EnemySpotData
        {
            NO = e.NO,
            POS = e.POS,
            OC_00 = e.OC_00, OC_02 = e.OC_02, OC_04 = e.OC_04, OC_06 = e.OC_06, OC_08 = e.OC_08, OC_10 = e.OC_10,
            OC_12 = e.OC_12, OC_14 = e.OC_14, OC_16 = e.OC_16, OC_18 = e.OC_18, OC_20 = e.OC_20, OC_22 = e.OC_22,
            WEA_FIN = e.WEA_FIN, WEA_CLO = e.WEA_CLO, WEA_RAI = e.WEA_RAI, WEA_SNO = e.WEA_SNO, WEA_AFR = e.WEA_AFR,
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

    private static (HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind, Dictionary<int, EnemyMasterData> ByDf)
        LoadEnemyLookup()
    {
        var valid = new HashSet<int>();
        var byKc = new Dictionary<(int Kind, int Category), int>();
        var byKind = new Dictionary<int, int>();
        var byDf = new Dictionary<int, EnemyMasterData>();

        if (!File.Exists(EnemyMasterPath))
        {
            return (valid, byKc, byKind, byDf);
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(EnemyMasterPath));
        if (!doc.RootElement.TryGetProperty("m_vList", out var list))
        {
            return (valid, byKc, byKind, byDf);
        }

        foreach (var item in list.EnumerateArray())
        {
            if (!item.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
            valid.Add(df);

            var ek = item.TryGetProperty("eKind", out var ekEl) && ekEl.TryGetInt32(out var ekv) ? ekv : 0;
            var cat = item.TryGetProperty("iCategory", out var catEl) && catEl.TryGetInt32(out var catv) ? catv : 0;
            var isBoss = item.TryGetProperty("bBoss", out var bossEl) && bossEl.TryGetInt32(out var bv) && bv != 0;
            var size = item.TryGetProperty("eSize", out var sizeEl) && sizeEl.TryGetInt32(out var sv) ? sv : 0;
            var desc = item.TryGetProperty("strDesc", out var descEl) ? (descEl.GetString() ?? string.Empty) : string.Empty;

            if (ek > 0)
            {
                if (!byKind.TryGetValue(ek, out var prevK) || df < prevK) byKind[ek] = df;
                if (cat > 0 && (!byKc.TryGetValue((ek, cat), out var prevKc) || df < prevKc)) byKc[(ek, cat)] = df;
            }

            var specMap = new Dictionary<string, FormulaCurve>(StringComparer.Ordinal);
            int fire = 10, water = 10, wind = 10, earth = 10, light = 10, dark = 10;
            if (item.TryGetProperty("sParam", out var sp))
            {
                if (sp.TryGetProperty("ELM", out var elm))
                {
                    if (elm.TryGetProperty("FIRE", out var fireEl)) fire = fireEl.GetInt32();
                    if (elm.TryGetProperty("WATER", out var waterEl)) water = waterEl.GetInt32();
                    if (elm.TryGetProperty("WIND", out var windEl)) wind = windEl.GetInt32();
                    if (elm.TryGetProperty("EARTH", out var earthEl)) earth = earthEl.GetInt32();
                    if (elm.TryGetProperty("LIGHT", out var lightEl)) light = lightEl.GetInt32();
                    if (elm.TryGetProperty("DARK", out var darkEl)) dark = darkEl.GetInt32();
                }
                if (sp.TryGetProperty("SPEC", out var spec))
                {
                    foreach (var p in spec.EnumerateObject())
                    {
                        var g = p.Value.TryGetProperty("G", out var gEl) ? gEl.GetDouble() : 1.0;
                        var m = p.Value.TryGetProperty("M", out var mEl) ? mEl.GetDouble() : 0.0;
                        var r = p.Value.TryGetProperty("R", out var rEl) ? rEl.GetDouble() : 60.0;
                        var b = p.Value.TryGetProperty("B", out var bEl) ? bEl.GetDouble() : 0.0;
                        specMap[p.Name] = new FormulaCurve(g, m, r, b);
                    }
                }
            }
            byDf[df] = new EnemyMasterData(df, ek, cat, isBoss, size, desc, specMap, fire, water, wind, earth, light, dark);
        }

        return (valid, byKc, byKind, byDf);
    }

    private static int ResolveEnemyDf(int pos, int eKind, int sub)
    {
        var (validDfs, byKindCat, byKind, _) = EnemyLookup.Value;
        if (pos >= 1_000_000 && validDfs.Contains(pos)) return pos;
        var simpleDf = eKind * 100 + sub;
        if (validDfs.Contains(simpleDf)) return simpleDf;
        if (byKindCat.TryGetValue((eKind, sub), out var kcDf)) return kcDf;
        if (byKind.TryGetValue(eKind, out var kDf)) return kDf;
        return validDfs.Contains(3101) || validDfs.Count == 0 ? 3101 : simpleDf;
    }

    private static int ResolveFieldEnemyLevel(int areaId, int spotNo, int enemyDf, string? fallbackLevelStr)
    {
        if (areaId == 99)
        {
            return (enemyDf is >= 300 and < 400) ? 3 : 1;
        }
        if (areaId == 1)
        {
            // OG MapArea_01_001 level zoning matching Game_Spawner_Manager.ResolveFieldEnemyLevel:
            // Academy gate Puni (12001) = Lv.1, Oregano/east meadow (12002..12007) = Lv.2, mid-north = Lv.3..5
            if (spotNo == 12001) return 1;
            if (spotNo is >= 12002 and <= 12007) return 2;
            if (spotNo is >= 12009 and <= 12014) return 3;
            if (spotNo is >= 12015 and <= 12019) return 4;
            if (spotNo is >= 12020 and <= 12026) return 5;
            return 2;
        }
        return int.TryParse(fallbackLevelStr, out var lv) ? Math.Clamp(lv, 1, 20) : 2;
    }

    private static int[] ResolveTimeMaskArray(int areaId, int enemyDf, string timeBitsStr)
    {
        var bits = new int[12];
        var hasRestrictive = false;
        if (!string.IsNullOrEmpty(timeBitsStr) && timeBitsStr.Length >= 12)
        {
            for (var i = 0; i < 12; i++)
            {
                bits[i] = timeBitsStr[i] == '1' ? 1 : 0;
                if (bits[i] == 0) hasRestrictive = true;
            }
            if (hasRestrictive && bits.Any(b => b == 1))
            {
                return bits;
            }
        }
        if (areaId != 99)
        {
            if (enemyDf == 301) // Wolf: night-only 18:00-06:00 (00,02,04,18,20,22)
                return [1, 1, 1, 0, 0, 0, 0, 0, 0, 1, 1, 1];
            if (enemyDf == 401) // Grey Ooze: daytime-only 06:00-18:00 (06..16)
                return [0, 0, 0, 1, 1, 1, 1, 1, 1, 0, 0, 0];
        }
        return [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1];
    }

    private static int[] ResolveWeatherMaskArray(string weatherBitsStr)
    {
        if (!string.IsNullOrEmpty(weatherBitsStr) && weatherBitsStr.Length >= 5)
        {
            var w = new int[5];
            for (var i = 0; i < 5; i++) w[i] = weatherBitsStr[i] == '1' ? 1 : 0;
            if (w.Any(x => x == 1)) return w;
        }
        return [1, 1, 1, 1, 1];
    }

    private static PickupToolData[] ResolveSpotTools(int areaId, int spotKind)
    {
        if (areaId == 99) return [];
        return spotKind switch
        {
            3 or 17 => [new PickupToolData { DF = 10440002 }],                    // 妖精のピッケル (Stone/StoneN)
            5 or 20 => [new PickupToolData { DF = 10460002 }],                    // 妖精のつりざお (Fishing/ShiningFishing)
            1 or 2 or 4 or 9 or 15 or 16 => [new PickupToolData { DF = 10470001 }], // 妖精の軍手 (Kinoko/Grass/Flower/Tree)
            _ => []
        };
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
                    case 4: // PickupSpot: eSpawnItemKind/min/max/...
                    {
                        var segs = meta.Split('/');
                        var kind = segs.Length > 0 && int.TryParse(segs[0], out var kv) ? kv : 2;
                        _spotKinds[(areaId, pos)] = kind;
                        spt.Add(new PickupSpotData
                        {
                            NO = pos,
                            POS = pos,
                            ICON = string.Empty,
                            TL = ResolveSpotTools(areaId, kind),
                            PK = string.Empty
                        });
                        break;
                    }

                    case 3: // EnemySpot: eKind/sub/aiType/12bits/5bits/level?/scale?/dummy?/dropRatio/isQuestOnly/...
                    {
                        // Skip inactive event/quest-specific boss spawns (pos >= 100_000) so they do not pile up at gates
                        if (pos >= 100_000) break;
                        var segs = meta.Split('/');
                        var isQuestOnly = segs.Length > 9 && int.TryParse(segs[9], out var qo) && qo != 0;
                        if (isQuestOnly) break;

                        var eKind = segs.Length > 0 && int.TryParse(segs[0], out var ek) ? ek : 31;
                        var sub = segs.Length > 1 && int.TryParse(segs[1], out var sb) ? sb : 1;
                        var df = ResolveEnemyDf(pos, eKind, sub);
                        // Rare Gold Puni (3112: spots 12024/12025) shouldn't spawn unconditionally right outside gates
                        if (df == 3112 && areaId == 1) break;

                        var lv = ResolveFieldEnemyLevel(areaId, pos, df, segs.Length > 5 ? segs[5] : null);
                        var oc = ResolveTimeMaskArray(areaId, df, segs.Length > 3 ? segs[3] : string.Empty);
                        var wea = ResolveWeatherMaskArray(segs.Length > 4 ? segs[4] : string.Empty);
                        ens.Add(new EnemySpotData
                        {
                            NO = pos,
                            POS = pos,
                            OC_00 = oc[0], OC_02 = oc[1], OC_04 = oc[2], OC_06 = oc[3], OC_08 = oc[4], OC_10 = oc[5],
                            OC_12 = oc[6], OC_14 = oc[7], OC_16 = oc[8], OC_18 = oc[9], OC_20 = oc[10], OC_22 = oc[11],
                            WEA_FIN = wea[0], WEA_CLO = wea[1], WEA_RAI = wea[2], WEA_SNO = wea[3], WEA_AFR = wea[4],
                            DF = df,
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
                        _gimmickPrefabs[(areaId, pos)] = meta;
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

    private static int PickWeightedItem((int Df, int Weight)[] pool)
    {
        if (pool.Length == 0) return 10710001;
        var total = pool.Sum(p => Math.Max(1, p.Weight));
        var roll = Random.Shared.Next(total);
        var acc = 0;
        foreach (var entry in pool)
        {
            acc += Math.Max(1, entry.Weight);
            if (roll < acc) return entry.Df;
        }
        return pool[0].Df;
    }

    private static (int Df, int Weight)[] ResolveGatherPool(int areaId, int spotKind)
    {
        if (areaId == 1)
        {
            return spotKind switch
            {
                2 => [(10710001, 35), (10900001, 20), (10710006, 20), (10200001, 15), (10920001, 10)],       // Grass: ヒース草, 小麦, リーキ, うに, 朝露の雫
                4 or 16 => [(10090005, 45), (10710001, 30), (10920001, 25)],                                 // Flower/FlowerN: 睡蓮花, ヒース草, 朝露の雫
                9 => [(10220001, 40), (10220002, 20), (10050002, 25), (10200001, 15)],                       // Tree: 青リンゴ, 完熟リンゴ, はちみつ, うに
                15 => [(10100001, 35), (10730001, 25), (10210002, 20), (10200001, 10), (10270001, 10)],      // TreeS: トネリコの枝, 木の蔓, ウォールナッツ, うに, 絹糸
                3 or 17 => [(10010002, 50), (10010003, 30), (10020002, 20)],                                 // Stone/StoneN: 鉄鉱石, 黒曜石, 水晶
                1 => [(10140001, 65), (10140006, 35)],                                                       // Kinoko: マッシュルーム, 消臭ゴケ
                5 or 20 => [(10180001, 55), (10170002, 45)],                                                 // Fishing: 魚のウロコ, サーモン
                8 => [(10920001, 55), (10170002, 20), (10090005, 25)],                                       // RainWater: 朝露の雫, サーモン, 睡蓮花
                10 => [(10910001, 60), (10130002, 40)],                                                      // FrogOil: ガマの油, カエルのタマゴ
                12 => [(10150001, 100)],                                                                     // Bird: ふわふわの羽毛
                13 => [(10310001, 100)],                                                                     // Rabbits: まるいフン
                14 => [(10900001, 30), (10220001, 30), (10050002, 20), (10710001, 20)],                      // Carriage
                _ => AreaDropsLookup.Value.TryGetValue(1, out var a1) && a1.Length > 0
                    ? a1.Select(df => (df, 10)).ToArray()
                    : [(10710001, 40), (10920001, 30), (10010002, 30)]
            };
        }

        if (AreaDropsLookup.Value.TryGetValue(areaId, out var areaDrops) && areaDrops.Length > 0)
        {
            return areaDrops.Select(df => (df, 10)).ToArray();
        }
        return ResolveGatherPool(1, spotKind);
    }

    private static (int Qty, int Trt) RollGatherQualityAndTrait(bool hasTool, bool hasPowder)
    {
        int qty;
        if (!hasTool && !hasPowder)
        {
            // Unbuffed OG: predominantly 1★ (10..29) with small chance of low 2★ (30..34)
            qty = Random.Shared.Next(100) < 85
                ? Random.Shared.Next(10, 30)
                : Random.Shared.Next(30, 35);
        }
        else if (hasTool && hasPowder)
        {
            qty = Random.Shared.Next(60, 86); // 3★..4★
        }
        else if (hasPowder)
        {
            qty = Random.Shared.Next(40, 73); // 2★..3★
        }
        else
        {
            qty = Random.Shared.Next(35, 65); // 2★..3★
        }

        var traits = MaterialTraitLookup.Value;
        var trt = 0;
        var buffed = hasTool || hasPowder;
        if (Random.Shared.Next(100) < (buffed ? 65 : 35))
        {
            if (buffed && traits.Lv2.Length > 0 && Random.Shared.Next(100) < 40)
                trt = traits.Lv2[Random.Shared.Next(traits.Lv2.Length)];
            else if (traits.Lv1.Length > 0)
                trt = traits.Lv1[Random.Shared.Next(traits.Lv1.Length)];
        }
        return (qty, trt);
    }

    private static void DecrementOrRemoveToolLocked(PlayerGameState s, long useItemId)
    {
        if (useItemId <= 0) return;
        foreach (var list in new[] { s.Inventory.RCK, s.Inventory.CON })
        {
            if (list is null) continue;
            var it = list.FirstOrDefault(x => x.ID == useItemId);
            if (it is null) continue;
            it.QUA -= 1;
            if (it.QUA <= 0)
            {
                list.Remove(it);
            }
            return;
        }
    }

    private static void TryAdvanceGatherQuestLocked(PlayerGameState s, int itemDf, HashSet<int> changedQuestDfs)
    {
        foreach (var q in s.Quests)
        {
            if (q.STT != 3) continue;
            var hit = false;
            foreach (var arr in new[] { q.GET, q.PIC })
            {
                if (arr is null) continue;
                foreach (var cond in arr)
                {
                    if (cond.NOW >= cond.BDR) continue;
                    if (cond.DF != itemDf && cond.DF != 0) continue;
                    cond.NOW = Math.Min(cond.BDR, cond.NOW + 1);
                    hit = true;
                }
            }
            if (!hit) continue;
            var getDone = q.GET is null || q.GET.All(c => c.NOW >= c.BDR);
            var picDone = q.PIC is null || q.PIC.All(c => c.NOW >= c.BDR);
            if (getDone && picDone)
            {
                q.STT = 4;
                q.STP = 3;
                q.CLR = 1;
            }
            changedQuestDfs.Add(q.DF);
        }
    }

    public (SpotPickData Data, InventoryListData InvAdd, InventoryListData FullInv, QuestSummaryData? QuestDelta) PickSpot(PlayerAccount acc, int spotNo, long useItemId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            DecrementOrRemoveToolLocked(s, useItemId);

            var areaId = _playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99;
            var fs = _fieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
            fs.PickedSpots.Add(spotNo);

            var dropped = new List<InventoryInfoData>();
            var changedQuestDfs = new HashSet<int>();
            var hasTool = useItemId > 0;
            var hasPowder = _fairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;

            if (areaId == 99)
            {
                // Deterministic tutorial pick so crafting & quest steps always have Herb / Morning Dew
                var itemDf = (spotNo % 2 == 1) ? 10710001 : 10920001;
                var qty = Random.Shared.Next(20, 31);
                var picked = CreateInventoryItem(++s.NextItemId, itemDf, GetItemCategory(itemDf), qty: qty, plc: 2);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(picked);
                dropped.Add(picked);
                TryAdvanceGatherQuestLocked(s, itemDf, changedQuestDfs);
            }
            else
            {
                if (!_spotKinds.ContainsKey((areaId, spotNo)))
                {
                    _spawnTemplateCache.GetOrAdd(areaId, ParseSpawnListForArea);
                }
                var spotKind = _spotKinds.TryGetValue((areaId, spotNo), out var sk) ? sk : 2;
                var pool = ResolveGatherPool(areaId, spotKind);

                var cntRoll = Random.Shared.Next(100);
                var dropCount = (hasTool || hasPowder)
                    ? (cntRoll < 15 ? 1 : cntRoll < 65 ? 2 : 3)
                    : (cntRoll < 45 ? 1 : cntRoll < 85 ? 2 : 3);

                s.Inventory.RCK ??= [];
                for (var i = 0; i < dropCount; i++)
                {
                    var itemDf = PickWeightedItem(pool);
                    var (qty, trt) = RollGatherQualityAndTrait(hasTool, hasPowder);
                    var item = CreateInventoryItem(++s.NextItemId, itemDf, GetItemCategory(itemDf), qty: qty, plc: 2, trt: trt);
                    s.Inventory.RCK.Add(item);
                    dropped.Add(item);
                    TryAdvanceGatherQuestLocked(s, itemDf, changedQuestDfs);
                }
            }

            SaveLocked(acc.Id, s);
            var qstDelta = changedQuestDfs.Count > 0
                ? new QuestSummaryData { LIST = [.. s.Quests.Where(q => changedQuestDfs.Contains(q.DF))] }
                : null;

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
            return (data, MakeInvAdd([.. dropped]), s.Inventory, qstDelta);
        }
    }

    public (GimmickActivateData Data, InventoryListData InvAdd, QuestSummaryData? QuestDelta) ActivateGimmick(PlayerAccount acc, int gimmickNo, long useItemId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            DecrementOrRemoveToolLocked(s, useItemId);

            var areaId = _playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 1;
            var fs = _fieldSessions.GetOrAdd((acc.Id, areaId), _ => new FieldSessionState());
            fs.ActivatedGimmicks.Add(gimmickNo);

            if (!_gimmickPrefabs.ContainsKey((areaId, gimmickNo)))
            {
                _spawnTemplateCache.GetOrAdd(areaId, ParseSpawnListForArea);
            }
            var meta = _gimmickPrefabs.TryGetValue((areaId, gimmickNo), out var m) ? m : string.Empty;
            (int Df, int Weight)[] pool;
            if (meta.Contains("tree", StringComparison.OrdinalIgnoreCase))
                pool = ResolveGatherPool(areaId, 9);
            else if (meta.Contains("IceBomb", StringComparison.OrdinalIgnoreCase))
                pool = [(10020002, 45), (10920001, 30), (10010002, 25)];
            else
                pool = [(10900001, 30), (10220001, 30), (10050002, 20), (10920001, 20)];

            var hasTool = useItemId > 0;
            var hasPowder = _fairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;
            var cntRoll = Random.Shared.Next(100);
            var dropCount = cntRoll < 40 ? 1 : cntRoll < 85 ? 2 : 3;

            var dropped = new List<InventoryInfoData>();
            var changedQuestDfs = new HashSet<int>();
            s.Inventory.RCK ??= [];
            for (var i = 0; i < dropCount; i++)
            {
                var itemDf = PickWeightedItem(pool);
                var (qty, trt) = RollGatherQualityAndTrait(hasTool, hasPowder);
                var item = CreateInventoryItem(++s.NextItemId, itemDf, GetItemCategory(itemDf), qty: qty, plc: 2, trt: trt);
                s.Inventory.RCK.Add(item);
                dropped.Add(item);
                TryAdvanceGatherQuestLocked(s, itemDf, changedQuestDfs);
            }

            SaveLocked(acc.Id, s);
            var qstDelta = changedQuestDfs.Count > 0
                ? new QuestSummaryData { LIST = [.. s.Quests.Where(q => changedQuestDfs.Contains(q.DF))] }
                : null;
            return (new GimmickActivateData { ACT = true }, MakeInvAdd([.. dropped]), qstDelta);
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
            var q = s.Quests.FirstOrDefault(x => x.STT == 3 && x.TALK is { Length: > 0 } && x.TALK.Any(t => t.DF == npcDf))
                ?? s.Quests.FirstOrDefault(x => x.STT == 3 && x.TALK is { Length: > 0 } && x.TALK.Any(t => t.DF == 0));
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

    public UnlockGateListData StampGate(PlayerAccount acc, int gateId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var list = (s.Gates.LIST ?? []).ToList();
            if (gateId > 0 && !list.Any(g => g.DF == gateId))
            {
                var gateName = GateNameLookup.Value.TryGetValue(gateId, out var nm) && !string.IsNullOrEmpty(nm)
                    ? nm
                    : $"ゲート {gateId}";
                list.Add(new UnlockGateData { DF = gateId, NA = gateName });
                s.Gates.LIST = [.. list];
                SaveLocked(acc.Id, s);
            }
            return s.Gates;
        }
    }

    public InventoryListData HoldInventoryItem(PlayerAccount acc, long itemId, bool hold)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var item = FindItemById(s, itemId);
            if (item is not null)
            {
                item.HLD = hold ? 1 : 0;
                SaveLocked(acc.Id, s);
            }
            return s.Inventory;
        }
    }

    public InventoryListData MoveInventoryItems(PlayerAccount acc, long[] itemIds, bool toRucksack)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                s.Inventory.CON ??= [];
                s.Inventory.RCK ??= [];
                var set = itemIds.ToHashSet();
                var src = toRucksack ? s.Inventory.CON : s.Inventory.RCK;
                var dst = toRucksack ? s.Inventory.RCK : s.Inventory.CON;
                var moving = src.Where(x => set.Contains(x.ID)).ToList();
                foreach (var it in moving)
                {
                    src.Remove(it);
                    it.PLC = toRucksack ? 2 : 1;
                    dst.Add(it);
                }
                SaveLocked(acc.Id, s);
            }
            return s.Inventory;
        }
    }

    public (InventoryListData Inv, WealthListData Wealth) DisposeInventoryItems(PlayerAccount acc, long[] itemIds)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (itemIds.Length > 0)
            {
                var set = itemIds.ToHashSet();
                var removed = 0;
                removed += s.Inventory.RCK?.RemoveAll(x => set.Contains(x.ID)) ?? 0;
                removed += s.Inventory.CON?.RemoveAll(x => set.Contains(x.ID)) ?? 0;
                if (removed > 0) AddWealthLocked(s, df: 1, delta: 20 * removed);
                SaveLocked(acc.Id, s);
            }
            return (s.Inventory, s.Wealth);
        }
    }

    #endregion

    #region Battle

    private static BattlePlayerInfoData ToBattlePlayer(PlayerGameState s, int formationNo, int ia, PartyMemberData mmb)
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
        var subs = s.SubEquips.TryGetValue(mmb.DF, out var list)
            ? list.Where(x => x.ID > 0).OrderBy(x => x.NO).Select(x => new SubEquipData { NO = x.NO, ID = x.ID }).ToList()
            : [];

        return new BattlePlayerInfoData
        {
            DF = mmb.DF,
            ICON = mmb.ICON,
            EQU = ConvertEquip(mmb.EQU),
            SUB = subs,
            ELM =
            [
                new ElementInfoData { DF = 1, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 2, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 3, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 4, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 5, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 6, ATK = 10, DEF = 10 }
            ],
            MK = mmb.MK,
            STT = new CharaStatusData
            {
                LV = mmb.LV,
                EXP = mmb.EXP,
                GRD = mmb.GRD,
                FDM = mmb.FDM,
                LVCAP = mmb.LVCAP,
                SEL = GetSubSlotLimit(mmb.GRD)
            },
            CD_EQU = ConvertEquip(mmb.CD_EQU),
            CD_V = cdv,
            BAL = mmb.BAL ?? [],
            NO = formationNo,
            IA = ia
        };
    }

    private static (int Df, int Weight, bool Rare)[] GetEnemyDropPool(int enemyDf, int areaId)
    {
        switch (enemyDf)
        {
            case 3101: // ぷにぷに
                return [(10060001, 70, false), (10060002, 30, true)];
            case 3102: // 赤ぷに
                return [(10060005, 70, false), (10060002, 30, true)];
            case 3112: // ぷにぷに？ (Golden Rare)
                return [(10330002, 100, true)];
            case 301: // ウォルフ
                return [(10190001, 50, false), (10250005, 35, false), (10190004, 15, true)];
            case 401: // グレイウーズ
                return [(10370007, 60, false), (10290001, 40, false)];
            case 201: // ゴブリン
                return [(10370007, 65, false), (10050003, 35, true)];
        }

        // Fallback: parse JP 「item」 references in enemy.json strDesc against item.json
        if (EnemyLookup.Value.ByDf.TryGetValue(enemyDf, out var em) && !string.IsNullOrEmpty(em.Desc))
        {
            var matched = new List<(int Df, int Weight, bool Rare)>();
            var desc = em.Desc;
            var nameToDf = ItemMasterLookup.Value.NameToDf;
            var pos = 0;
            while (pos < desc.Length)
            {
                var open = desc.IndexOf('「', pos);
                if (open < 0) break;
                var close = desc.IndexOf('」', open + 1);
                if (close < 0) break;
                var itemName = desc[(open + 1)..close];
                if (nameToDf.TryGetValue(itemName, out var foundDf))
                {
                    matched.Add((foundDf, 50, matched.Count > 0));
                }
                pos = close + 1;
            }
            if (matched.Count > 0) return [.. matched];
        }

        if (AreaDropsLookup.Value.TryGetValue(areaId, out var areaDrops) && areaDrops.Length > 0)
        {
            return areaDrops.Select((df, i) => (df, 20, i == areaDrops.Length - 1)).ToArray();
        }
        return [(10060001, 70, false), (10060002, 30, true)];
    }

    private static int PickEnemyChestItemDf(int enemyDf, int areaId, int dropTier)
    {
        var pool = GetEnemyDropPool(enemyDf, areaId);
        if (dropTier == 3)
        {
            var rarePool = pool.Where(x => x.Rare).ToArray();
            if (rarePool.Length > 0) pool = rarePool;
        }
        var total = pool.Sum(x => Math.Max(1, x.Weight));
        var roll = Random.Shared.Next(total);
        var acc = 0;
        foreach (var p in pool)
        {
            acc += Math.Max(1, p.Weight);
            if (roll < acc) return p.Df;
        }
        return pool[0].Df;
    }

    private static CharaSpecData BuildEnemySpec(int enemyDf, int lv)
    {
        var scale = Math.Max(1, lv);
        if (EnemyLookup.Value.ByDf.TryGetValue(enemyDf, out var master))
        {
            int Stat(string key, int fallback) =>
                master.Spec.TryGetValue(key, out var curve) ? curve.Eval(scale) : fallback;

            return new CharaSpecData
            {
                HP = Math.Max(10, Stat("HP", 65)),
                EXP = Math.Max(1, Stat("EXP", 1)),
                SATK = Stat("SATK", 150),
                SDEF = Stat("SDEF", 140),
                MATK = Stat("MATK", 0),
                MDEF = Stat("MDEF", 140),
                SPD = Math.Max(1, Stat("SPD", 13)),
                SDA = Stat("SDA", 100),
                LDA = Stat("LDA", 100),
                QTH = Stat("QTH", 10),
                DDG = Stat("DDG", 0),
                SADD = Stat("SADD", 100),
                ELM = new ElementPowerData
                {
                    FIRE = master.Fire,
                    WATER = master.Water,
                    WIND = master.Wind,
                    EARTH = master.Earth,
                    LIGHT = master.Light,
                    DARK = master.Dark
                }
            };
        }

        var isWolf = enemyDf is >= 300 and < 400;
        var baseHp = isWolf ? 90 : 65;
        return new CharaSpecData
        {
            HP = baseHp + (scale - 1) * 12,
            EXP = 1 + (scale - 1),
            SATK = (isWolf ? 160 : 150) + (scale - 1) * 20,
            SDEF = 140 + (scale - 1) * 20,
            MATK = 0,
            MDEF = 140 + (scale - 1) * 20,
            SPD = (isWolf ? 15 : 13) + (scale - 1) * 5,
            SDA = 100,
            LDA = 100,
            QTH = 10,
            DDG = 0,
            SADD = 100,
            ELM = new ElementPowerData { FIRE = 10, WATER = 10, WIND = 10, EARTH = 10, LIGHT = 10, DARK = 10 }
        };
    }

    private static int RollCompanionEnemyDf(int leadDf, int areaId)
    {
        if (areaId == 1 && Random.Shared.Next(100) < 30)
        {
            return leadDf switch
            {
                3101 => 401,  // Daytime meadow can mix Grey Ooze
                401 => 3101,
                301 => 3101,  // Night Wolf can mix 24h Puni
                201 => 3101,
                _ => leadDf
            };
        }
        return leadDf;
    }

    private static int RollChestTier(int areaId, int enemyDf, EnemyMasterData? master)
    {
        if (areaId == 99) return 1;
        if (enemyDf == 3112 || (master is not null && master.IsBoss)) return 3;
        var r = Random.Shared.Next(100);
        if (r < 12) return 3; // Rare Gold Chest (binary checks DR == 3.0)
        if (r < 75) return 1; // Normal Wood Chest
        return 0;             // No Chest
    }

    public BattleStartData StartBattle(PlayerAccount acc, int battleSpotNo, bool isDungeon = false)
    {
        var areaId = _playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99;
        EnemySpotData? spot = null;
        if (isDungeon && _activeDungeon.TryGetValue(acc.Id, out var dun)
            && _dungeonFloorCache.TryGetValue((acc.Id, dun.DungeonId, dun.FloorNo), out var dgnField))
        {
            spot = dgnField.ENS.FirstOrDefault(e => e.NO == battleSpotNo);
            if (DungeonMasterLookup.Value.TryGetValue(dun.DungeonId, out var dm))
            {
                areaId = dm.ReturnArea;
            }
        }
        else
        {
            var field = BuildFieldData(areaId);
            spot = field.ENS.FirstOrDefault(e => e.NO == battleSpotNo);
        }
        var leadDf = spot?.DF > 0 ? spot.DF : (battleSpotNo == 102 ? 301 : 3101);
        var leadLv = spot?.LV > 0 ? spot.LV : 1;

        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var mmbs = s.Party.MMB ?? [];
            var frmList = s.Party.FRM ?? [];
            var heroLv = mmbs.FirstOrDefault(m => m.DF == 1)?.LV ?? 1;
            var starterPuniQuestActive = s.Quests.Any(q => q.DF == 300001003 && q.STT == 3);
            EnemyLookup.Value.ByDf.TryGetValue(leadDf, out var leadMaster);

            var forceSolo = areaId == 99
                || (leadMaster is not null && (leadMaster.IsBoss || leadMaster.Size >= 2))
                || leadDf == 3112
                || (areaId == 1 && battleSpotNo == 12001 && (heroLv <= 1 || starterPuniQuestActive));

            int waveCount;
            if (forceSolo)
            {
                waveCount = 1;
            }
            else if (areaId == 1 && battleSpotNo is >= 12002 and <= 12007 && !isDungeon)
            {
                var wRoll = Random.Shared.Next(100);
                waveCount = wRoll < 35 ? 1 : wRoll < 80 ? 2 : 3;
            }
            else
            {
                var wRoll = Random.Shared.Next(100);
                waveCount = wRoll < 25 ? 1 : wRoll < 70 ? 2 : 3;
            }

            var waveEnemies = new List<ActiveBattleEnemy>(waveCount);
            for (var i = 0; i < waveCount; i++)
            {
                var eDf = i == 0 ? leadDf : RollCompanionEnemyDf(leadDf, areaId);
                var eLv = i == 0 ? leadLv : Math.Clamp(leadLv + Random.Shared.Next(-1, 1), 1, 20);
                EnemyLookup.Value.ByDf.TryGetValue(eDf, out var eMaster);
                var dr = RollChestTier(areaId, eDf, eMaster);
                waveEnemies.Add(new ActiveBattleEnemy(i + 1, eDf, eLv, dr));
            }
            if (waveEnemies.Count > 0 && waveEnemies.All(x => x.DropTier == 0))
            {
                var pick = Random.Shared.Next(waveEnemies.Count);
                var chosen = waveEnemies[pick];
                waveEnemies[pick] = chosen with { DropTier = 1 };
            }

            _activeBattleSessions[acc.Id] = new ActiveBattleSession(battleSpotNo, areaId, isDungeon, waveEnemies);

            var pt = new List<BattlePlayerInfoData>();
            foreach (var f in frmList.OrderBy(x => x.NO))
            {
                var m = mmbs.FirstOrDefault(c => c.DF == f.DF);
                if (m is not null)
                {
                    pt.Add(ToBattlePlayer(s, f.NO, f.IA, m));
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
                ENM = waveEnemies.Select(e => new BattleEnemyInfoData
                {
                    NO = e.No,
                    DF = e.EnemyDf,
                    LV = e.Level,
                    DR = e.DropTier,
                    SPEC = BuildEnemySpec(e.EnemyDf, e.Level)
                }).ToArray(),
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
        var hasSession = _activeBattleSessions.TryRemove(acc.Id, out var session);
        var spotNo = hasSession ? session!.SpotNo : (req?.BT ?? 0);
        var areaId = hasSession ? session!.AreaId : (_playerCurrentArea.TryGetValue(acc.Id, out var a) ? a : 99);
        var waveEnemies = hasSession && session!.Enemies.Count > 0
            ? session.Enemies
            : [new ActiveBattleEnemy(1, spotNo == 102 ? 301 : 3101, 1, 1)];

        var kdNos = req?.KD is { Length: > 0 }
            ? req.KD.Select(k => (int)k.NO).ToHashSet()
            : [];
        var killedEnemies = kdNos.Count > 0
            ? waveEnemies.Where(e => kdNos.Contains(e.No)).ToList()
            : waveEnemies;
        if (killedEnemies.Count == 0) killedEnemies = waveEnemies;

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

            var hasPowder = _fairyPowderExpiryUtc.TryGetValue(acc.Id, out var exp) && exp > DateTime.UtcNow;
            var traits = MaterialTraitLookup.Value;
            s.Inventory.RCK ??= [];

            var addedItems = new List<InventoryInfoData>();
            var dropRefs = new List<DropItemInfoData>();
            var changedQuestDfs = new HashSet<int>();
            var gainedExp = 0;
            var gainedEther = 0;

            foreach (var killed in killedEnemies)
            {
                var perExp = EnemyLookup.Value.ByDf.TryGetValue(killed.EnemyDf, out var em) && em.Spec.TryGetValue("EXP", out var expCurve)
                    ? Math.Max(5, expCurve.Eval(killed.Level) * 10)
                    : Math.Max(15, 10 + killed.Level * 10);
                gainedExp += perExp;
                gainedEther += Math.Max(15, 20 + killed.Level * 10);

                if (killed.DropTier > 0)
                {
                    var dropDf = PickEnemyChestItemDf(killed.EnemyDf, areaId, killed.DropTier);
                    int qty;
                    if (killed.DropTier == 3)
                    {
                        qty = Math.Clamp(Random.Shared.Next(45, 76) + (hasPowder ? 15 : 0), 45, 95);
                    }
                    else
                    {
                        qty = Math.Clamp(Random.Shared.Next(15, 39) + (hasPowder ? 20 : 0), 10, 75);
                    }

                    var trt = 0;
                    var traitChance = killed.DropTier == 3 ? 70 : 35;
                    if (Random.Shared.Next(100) < traitChance)
                    {
                        if (killed.DropTier == 3 && traits.Lv2.Length > 0 && Random.Shared.Next(100) < 50)
                            trt = traits.Lv2[Random.Shared.Next(traits.Lv2.Length)];
                        else if (traits.Lv1.Length > 0)
                            trt = traits.Lv1[Random.Shared.Next(traits.Lv1.Length)];
                    }

                    var dropItem = CreateInventoryItem(++s.NextItemId, dropDf, GetItemCategory(dropDf), qty: qty, plc: 2, trt: trt);
                    s.Inventory.RCK.Add(dropItem);
                    addedItems.Add(dropItem);
                    dropRefs.Add(new DropItemInfoData { NO = killed.No, ID = dropItem.ID });
                    TryAdvanceGatherQuestLocked(s, dropDf, changedQuestDfs);
                }
            }

            AddWealthLocked(s, df: 2, delta: gainedEther);

            // Also mark enemy killed in active dungeon floor cache if in dungeon
            if (_activeDungeon.TryGetValue(acc.Id, out var dun)
                && _dungeonFloorCache.TryGetValue((acc.Id, dun.DungeonId, dun.FloorNo), out var dgnField))
            {
                var dspot = dgnField.ENS.FirstOrDefault(e => e.NO == spotNo);
                if (dspot is not null) dspot.KILL = 1;
            }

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
            foreach (var q in s.Quests)
            {
                if (q.STT != 3 || q.ENM is not { Length: > 0 }) continue;
                var qChanged = false;
                foreach (var killed in killedEnemies)
                {
                    var isWolf = killed.EnemyDf is >= 300 and < 400;
                    foreach (var cond in q.ENM)
                    {
                        if (cond.NOW >= cond.BDR) continue;
                        var matches = cond.DF == killed.EnemyDf
                            || (q.DF == 300001003 && (!isWolf || areaId == 1));
                        if (!matches) continue;
                        cond.NOW = Math.Min(cond.BDR, cond.NOW + 1);
                        qChanged = true;
                    }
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
                changedQuestDfs.Add(q.DF);
            }

            SaveLocked(acc.Id, s);
            QuestSummaryData? questDelta = changedQuestDfs.Count > 0
                ? new QuestSummaryData { LIST = [.. s.Quests.Where(q => changedQuestDfs.Contains(q.DF))] }
                : null;

            var data = new BattleFinishData
            {
                EXP = gainedExp,
                AET = gainedEther,
                DR = [.. dropRefs],
                PT = [.. ptResults],
                ENS_UP = spotNo > 0 ? [new BattleFinishEnemySpotData { NO = spotNo, RP = string.Empty, KILL = 1 }] : [],
                QST = new BattleFinishUpdateQuestData { ACH = [.. achieves] },
                SKL = [],
                MRS = new BattleFinishMiniRankingScoreData()
            };
            return (data, MakeInvAdd([.. addedItems]), s.Party, questDelta, s.Wealth);
        }
    }

    public InventoryListData ConsumeBattleItems(PlayerAccount acc, BattleUseItemRequest[]? used)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (used is { Length: > 0 })
            {
                var usedIds = used.Select(u => u.ID).ToHashSet();
                s.Inventory.RCK?.RemoveAll(i => usedIds.Contains(i.ID));
                s.Inventory.CON?.RemoveAll(i => usedIds.Contains(i.ID));
                SaveLocked(acc.Id, s);
            }
            return s.Inventory;
        }
    }

    #endregion

    #region Dungeon & Village

    public DungeonInfoData GetDungeonInfo(PlayerAccount acc, int dungeonId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var unlocked = s.Quests.Any(q => q.DF == 100001001 && q.CLR == 1) ? 1 : 0;
            return new DungeonInfoData
            {
                DTY =
                [
                    new DungeonDifficultyData { NO = 1, NAME = "初級", ULK = 1, QST = [] },
                    new DungeonDifficultyData { NO = 2, NAME = "中級", ULK = unlocked, QST = [] }
                ],
                WPT = [new DungeonWayPointData { FLR = 1, DTY = 1 }],
                REACH_FLR_MAX = 1
            };
        }
    }

    public void CreateDungeon(PlayerAccount acc, int dungeonId)
    {
        var did = dungeonId > 0 ? dungeonId : 10002;
        _activeDungeon[acc.Id] = (did, 1);
    }

    public void LeaveDungeon(PlayerAccount acc)
    {
        _activeDungeon.TryRemove(acc.Id, out _);
    }

    public DungeonFloorInfoData GetDungeonFloorInfo(PlayerAccount acc, int dungeonId, int floorNo)
    {
        return new DungeonFloorInfoData { OPN = 1, AET = 0 };
    }

    public void CreateDungeonFloor(PlayerAccount acc, DungeonFloorCreateRequest? req)
    {
        var did = req?.DF > 0 ? req.DF : 10002;
        var flr = req?.NO > 0 ? req.NO : 1;
        _activeDungeon[acc.Id] = (did, flr);

        var parentArea = DungeonMasterLookup.Value.TryGetValue(did, out var dinfo) ? dinfo.ReturnArea : 1;
        var spt = new List<PickupSpotData>();
        var gim = new List<GimmickSpotData>();
        var ens = new List<EnemySpotData>();

        var idx = 1;
        foreach (var p in req?.PI?.SPT ?? [])
        {
            var cnt = Math.Max(1, p.CNT);
            for (var i = 0; i < cnt; i++)
                spt.Add(new PickupSpotData { NO = idx++, POS = p.POS, ICON = string.Empty, TL = [], PK = string.Empty });
        }
        idx = 1;
        foreach (var g in req?.PI?.GIM ?? [])
        {
            var cnt = Math.Max(1, g.CNT);
            for (var i = 0; i < cnt; i++)
                gim.Add(new GimmickSpotData { NO = idx++, POS = g.POS, DF = 1, STA = 0 });
        }
        idx = 1;
        int[] dgnEnemies = [3101, 401, 301];
        foreach (var e in req?.PI?.ENS ?? [])
        {
            var cnt = Math.Max(1, e.CNT);
            for (var i = 0; i < cnt; i++)
            {
                var df = dgnEnemies[(idx - 1) % dgnEnemies.Length];
                ens.Add(new EnemySpotData { NO = idx, POS = e.POS, DF = df, LV = Math.Clamp(flr + 1, 1, 5), RP = string.Empty });
                idx++;
            }
        }
        if (ens.Count == 0)
        {
            ens.Add(new EnemySpotData { NO = 1, POS = 1, DF = 3101, LV = Math.Clamp(flr + 1, 1, 5), RP = string.Empty });
        }
        _ = parentArea;
        _dungeonFloorCache[(acc.Id, did, flr)] = new FieldDataPayload
        {
            SPT = [.. spt],
            GIM = [.. gim],
            ENS = [.. ens],
            NPC = [],
            EXPR = ResolveFairyPowderExpr(acc.Id)
        };
    }

    public DungeonFieldData EnterDungeonFloor(PlayerAccount acc, int dungeonId, int floorNo)
    {
        var did = dungeonId > 0 ? dungeonId : 10002;
        var flr = floorNo > 0 ? floorNo : 1;
        _activeDungeon[acc.Id] = (did, flr);
        if (!_dungeonFloorCache.TryGetValue((acc.Id, did, flr), out var payload))
        {
            CreateDungeonFloor(acc, new DungeonFloorCreateRequest { DF = did, NO = flr });
            payload = _dungeonFloorCache[(acc.Id, did, flr)];
        }
        return new DungeonFieldData
        {
            DGN = payload,
            DTY = 1,
            ULK = [new DungeonUnlockData { DTY = 1 }],
            REACH_FLR_MAX = Math.Max(1, flr)
        };
    }

    public FieldDataPayload LeaveDungeonFloor(PlayerAccount acc, int dungeonId)
    {
        var parentArea = DungeonMasterLookup.Value.TryGetValue(dungeonId, out var dinfo) ? dinfo.ReturnArea : 1;
        _activeDungeon.TryRemove(acc.Id, out _);
        _playerCurrentArea[acc.Id] = parentArea;
        return BuildFieldData(parentArea, acc.Id);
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

    public (PartyInfoData Party, InventoryListData Inventory) ChoosePartyMembers(PlayerAccount acc, FormationInfoData[]? pt)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (pt is { Length: > 0 })
            {
                s.Party.FRM = pt
                    .Where(f => f.DF > 0)
                    .OrderBy(f => f.NO)
                    .Select(f => new FormationInfoData { NO = f.NO, DF = f.DF, IA = f.IA })
                    .ToList();
                SaveLocked(acc.Id, s);
            }
            return (s.Party, s.Inventory);
        }
    }

    private static EquipFavoListData BuildEquipFavListLocked(PlayerGameState s, int df) => new()
    {
        MAX = 10,
        FAV = [.. s.EquipFavs.Where(f => f.CHARA_DF == df).OrderBy(f => f.NO)],
        CD = [.. s.EquipFavCd.Where(f => f.CHARA_DF == df).OrderBy(f => f.NO)],
        SUB = [.. s.EquipFavSub.Where(f => f.CHARA_DF == df).OrderBy(f => f.NO)]
    };

    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) GetEquipFavList(PlayerAccount acc, int charaDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var df = charaDf > 0 ? charaDf : 1;
            return (BuildEquipFavListLocked(s, df), s.Party, s.Inventory);
        }
    }

    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) RegisterEquipFav(PlayerAccount acc, PartyEquipFavRegisterRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var df = req?.DF > 0 ? req.DF : 1;
            var no = req?.NO > 0 ? req.NO : 1;
            var kind = req?.KIND ?? 0;
            var name = string.IsNullOrEmpty(req?.NAME) ? $"セット{no}" : req.NAME;

            static EquipDataModel CloneModel(EquipDataModel? e) => new()
            {
                HD = e?.HD ?? 0,
                WR = e?.WR ?? 0,
                WL = e?.WL ?? 0,
                BD = e?.BD ?? 0,
                AC = e?.AC?.Where(a => a.ID > 0).Select(a => new EquipAccessoryData { NO = a.NO, ID = a.ID }).ToList() ?? [],
                HD_V = e?.HD_V ?? 0,
                SD_V = e?.SD_V ?? 0
            };

            if (kind == 1)
            {
                s.EquipFavSub.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
                s.EquipFavSub.Add(new EquipFavoSubInfoData
                {
                    FAV_NAME = name,
                    CHARA_DF = df,
                    NO = no,
                    FAV_SUB = req?.SUB?.Where(x => x.ID > 0).Select(x => new SubEquipData { ID = x.ID, NO = x.NO }).ToList() ?? []
                });
            }
            else if (kind == 2)
            {
                s.EquipFavCd.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
                s.EquipFavCd.Add(new EquipFavoInfoData
                {
                    FAV_NAME = name,
                    CHARA_DF = df,
                    NO = no,
                    FAV_EQUIP = CloneModel(req?.EQU)
                });
            }
            else
            {
                s.EquipFavs.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
                s.EquipFavs.Add(new EquipFavoInfoData
                {
                    FAV_NAME = name,
                    CHARA_DF = df,
                    NO = no,
                    FAV_EQUIP = CloneModel(req?.EQU)
                });
            }

            SaveLocked(acc.Id, s);
            return (BuildEquipFavListLocked(s, df), s.Party, s.Inventory);
        }
    }

    public (EquipFavoListData Data, PartyInfoData Party, InventoryListData Inv) EraseEquipFav(PlayerAccount acc, PartyEquipFavEraseRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var df = req?.DF > 0 ? req.DF : 1;
            var no = req?.NO ?? 1;
            var kind = req?.KIND ?? 0;

            if (kind == 1)
                s.EquipFavSub.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
            else if (kind == 2)
                s.EquipFavCd.RemoveAll(f => f.CHARA_DF == df && f.NO == no);
            else
                s.EquipFavs.RemoveAll(f => f.CHARA_DF == df && f.NO == no);

            SaveLocked(acc.Id, s);
            return (BuildEquipFavListLocked(s, df), s.Party, s.Inventory);
        }
    }

    public OverwritePickTraitData PickOverwriteTrait(PlayerAccount acc, long itemId) => new()
    {
        WTH_COSTS = new Dictionary<string, List<OverwriteWealthAmountData>>
        {
            ["1"] = [new OverwriteWealthAmountData { TYPE = 1, AMOUNT = 100 }]
        },
        ENABLED_TRT = [300102]
    };

    public (OverwriteExecuteData Data, WealthListData Wealth, InventoryListData Inv) ExecuteOverwrite(PlayerAccount acc, OverwriteExecuteRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var baseItem = req is not null ? FindItemById(s, req.BASE) : null;
            var matItem = req is not null ? FindItemById(s, req.MAT) : null;
            if (baseItem is not null && matItem is not null)
            {
                baseItem.TRT = matItem.TRT;
                s.Inventory.RCK?.RemoveAll(i => i.ID == matItem.ID);
                s.Inventory.CON?.RemoveAll(i => i.ID == matItem.ID);
                AddWealthLocked(s, df: 1, delta: -100);
                SaveLocked(acc.Id, s);
            }
            return (new OverwriteExecuteData { OVERWRITTEN = baseItem }, s.Wealth, s.Inventory);
        }
    }

    public (RespireResultData Result, WealthListData Wealth, InventoryListData Inventory) ExecuteForgeQualityEnforce(PlayerAccount acc, long targetId)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var tar = (targetId > 0 ? FindItemById(s, targetId) : null)
                ?? s.Inventory.EQU?.FirstOrDefault()
                ?? CreateInventoryItem(22, 20090001, 20, qty: 60, plc: 3, ec: 1);
            tar.STT ??= new InventoryStatusData { LV = 1, LVCAP = 25, LVBRK = 0, EXP = 0 };
            var bf = new RespireForgeResultExpData { LV = tar.STT.LV, EXP = tar.STT.EXP, LVCAP = Math.Max(25, tar.STT.LVCAP), LVBRK = tar.STT.LVBRK, QTEXP = tar.QTEXP, QTY = tar.QTY };
            tar.QTY = Math.Min(tar.QTYLM > 0 ? tar.QTYLM : 100, tar.QTY + 5);
            tar.QTEXP += 50;
            AddWealthLocked(s, df: 1, delta: -100);
            SaveLocked(acc.Id, s);
            var af = new RespireForgeResultExpData { LV = tar.STT.LV, EXP = tar.STT.EXP, LVCAP = tar.STT.LVCAP, LVBRK = tar.STT.LVBRK, QTEXP = tar.QTEXP, QTY = tar.QTY };
            return (new RespireResultData
            {
                GET = new RespireResultItemData { ID = tar.ID, DF = tar.DF, QTY = tar.QTY, TRT = tar.TRT },
                INFO = new RespireForgeResultData { SUC = 1, MN = 100, BF = bf, AF = af }
            }, s.Wealth, s.Inventory);
        }
    }

    private static void SyncEquipOwnershipLocked(PlayerGameState s)
    {
        s.Inventory.CON ??= [];
        s.Inventory.RCK ??= [];
        s.Inventory.EQU ??= [];
        s.Inventory.CD_EQU ??= [];

        var ownerByItemId = new Dictionary<long, int>();
        foreach (var mmb in s.Party.MMB ?? [])
        {
            if (mmb.EQU is not null)
            {
                if (mmb.EQU.HD > 0) ownerByItemId[mmb.EQU.HD] = mmb.DF;
                if (mmb.EQU.WR > 0) ownerByItemId[mmb.EQU.WR] = mmb.DF;
                if (mmb.EQU.WL > 0) ownerByItemId[mmb.EQU.WL] = mmb.DF;
                if (mmb.EQU.BD > 0) ownerByItemId[mmb.EQU.BD] = mmb.DF;
                foreach (var a in mmb.EQU.AC ?? [])
                {
                    if (a.ID > 0) ownerByItemId[a.ID] = mmb.DF;
                }
            }
            if (s.SubEquips.TryGetValue(mmb.DF, out var subs))
            {
                foreach (var sub in subs)
                {
                    if (sub.ID > 0 && !ownerByItemId.ContainsKey(sub.ID))
                    {
                        ownerByItemId[sub.ID] = mmb.DF;
                    }
                }
            }
        }

        // Promote equipped items from Container (CON) into EQU so client InventoryList.All includes them
        var promoted = new List<InventoryInfoData>();
        for (var i = s.Inventory.CON.Count - 1; i >= 0; i--)
        {
            var it = s.Inventory.CON[i];
            if (ownerByItemId.TryGetValue(it.ID, out var ec))
            {
                it.EC = ec;
                it.PLC = 3;
                s.Inventory.CON.RemoveAt(i);
                promoted.Add(it);
            }
            else
            {
                it.EC = 0;
            }
        }
        if (promoted.Count > 0)
        {
            promoted.Reverse();
            s.Inventory.EQU.AddRange(promoted);
        }

        foreach (var it in s.Inventory.EQU.Concat(s.Inventory.RCK))
        {
            it.EC = ownerByItemId.TryGetValue(it.ID, out var ec) ? ec : 0;
        }
        SyncInventoryCounts(s.Inventory);
    }

    private static EquipDataModel ConvertSlotToModel(EquipSlotData? slot) => new()
    {
        HD = slot?.HD ?? 0,
        WR = slot?.WR ?? 0,
        WL = slot?.WL ?? 0,
        BD = slot?.BD ?? 0,
        AC = slot?.AC?.Where(a => a.ID > 0).Select(a => new EquipAccessoryData { NO = a.NO, ID = a.ID }).ToList() ?? [],
        HD_V = slot?.HD_V ?? 0,
        SD_V = slot?.SD_V ?? 0
    };

    public (PartyInfoData Party, InventoryListData Inv) ChoosePartyEquip(PlayerAccount acc, PartyEquipChooseRequest? req)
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
                    var isVisual = req.CD_V is { Length: 9 };
                    var model = ConvertSlotToModel(req.EQU);
                    if (isVisual)
                    {
                        mmb.CD_EQU = model;
                        mmb.CD_V = [.. req.CD_V!];
                    }
                    else
                    {
                        mmb.EQU = model;
                        var mainIds = new HashSet<long> { model.HD, model.WR, model.WL, model.BD };
                        foreach (var a in model.AC ?? []) mainIds.Add(a.ID);
                        mainIds.Remove(0);
                        if (s.SubEquips.TryGetValue(charaDf, out var subs))
                        {
                            subs.RemoveAll(x => mainIds.Contains(x.ID));
                        }
                        SyncEquipOwnershipLocked(s);
                    }
                }
                if (req.TUTO is { DF: > 0 })
                {
                    _db.MarkTutorialFinished(acc.Id, req.TUTO.DF);
                }
                SaveLocked(acc.Id, s);
            }
            return (s.Party, s.Inventory);
        }
    }

    public (SubEquipInfoData Data, PartyInfoData Party, InventoryListData Inv) GetSubEquipInfo(PlayerAccount acc, int charaDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var df = charaDf > 0 ? charaDf : 1;
            var list = s.SubEquips.TryGetValue(df, out var subs)
                ? subs.Where(x => x.ID > 0).OrderBy(x => x.NO).ToArray()
                : [];
            return (new SubEquipInfoData { SUB = list }, s.Party, s.Inventory);
        }
    }

    public (PartyInfoData Party, InventoryListData Inv) ChooseSubEquip(PlayerAccount acc, PartyEquipSubChooseRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            if (req is not null)
            {
                var charaDf = req.DF > 0 ? req.DF : 1;
                var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == charaDf);
                var mainIds = new HashSet<long>();
                if (mmb?.EQU is not null)
                {
                    if (mmb.EQU.HD > 0) mainIds.Add(mmb.EQU.HD);
                    if (mmb.EQU.WR > 0) mainIds.Add(mmb.EQU.WR);
                    if (mmb.EQU.WL > 0) mainIds.Add(mmb.EQU.WL);
                    if (mmb.EQU.BD > 0) mainIds.Add(mmb.EQU.BD);
                    foreach (var a in mmb.EQU.AC ?? []) if (a.ID > 0) mainIds.Add(a.ID);
                }

                var validOwnIds = (s.Inventory.EQU ?? [])
                    .Concat(s.Inventory.RCK ?? [])
                    .Concat(s.Inventory.CON ?? [])
                    .Where(it => IsEquipCategory(it.CATEG) && (it.EC == 0 || it.EC == charaDf))
                    .Select(it => it.ID)
                    .ToHashSet();

                var limit = GetSubSlotLimit(mmb?.GRD ?? 2);
                var seenIds = new HashSet<long>();
                var seenNos = new HashSet<int>();
                var cleaned = new List<SubEquipData>();
                foreach (var entry in (req.SUB ?? []).OrderBy(x => x.NO))
                {
                    if (entry.ID <= 0 || entry.NO <= 0 || entry.NO > limit) continue;
                    if (mainIds.Contains(entry.ID) || !validOwnIds.Contains(entry.ID)) continue;
                    if (!seenIds.Add(entry.ID) || !seenNos.Add(entry.NO)) continue;
                    cleaned.Add(new SubEquipData { ID = entry.ID, NO = entry.NO });
                }

                s.SubEquips[charaDf] = cleaned;
                SyncEquipOwnershipLocked(s);
                SaveLocked(acc.Id, s);
            }
            return (s.Party, s.Inventory);
        }
    }

    private static CharaDetailExactData ToCharaDetailExact(PlayerGameState s, PartyMemberData mmb)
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
        var subs = s.SubEquips.TryGetValue(mmb.DF, out var list)
            ? list.Where(x => x.ID > 0).OrderBy(x => x.NO).Select(x => new SubEquipData { NO = x.NO, ID = x.ID }).ToList()
            : [];

        return new CharaDetailExactData
        {
            DF = mmb.DF,
            ICON = mmb.ICON,
            EQU = ToSlot(mmb.EQU),
            SUB = subs,
            ELM =
            [
                new ElementInfoData { DF = 1, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 2, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 3, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 4, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 5, ATK = 10, DEF = 10 },
                new ElementInfoData { DF = 6, ATK = 10, DEF = 10 }
            ],
            MK = mmb.MK ?? new AppearanceInfoData
            {
                NAME = string.IsNullOrEmpty(mmb.NA) ? "主人公" : mmb.NA,
                GEN = mmb.GEN > 0 ? mmb.GEN : 2,
                HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2
            },
            STT = new CharaStatusData { LV = mmb.LV, EXP = mmb.EXP, GRD = mmb.GRD, FDM = mmb.FDM, LVCAP = mmb.LVCAP, SEL = GetSubSlotLimit(mmb.GRD) },
            CD_EQU = ToSlot(mmb.CD_EQU),
            CD_V = cdv,
            BAL = mmb.BAL ?? []
        };
    }

    public (PartyMemberShowData Data, PartyInfoData Party, InventoryListData Inv) ShowPartyMember(PlayerAccount acc, int charaDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == (charaDf > 0 ? charaDf : 1)) ?? s.Party.MMB![0];
            return (new PartyMemberShowData { CH = ToCharaDetailExact(s, mmb) }, s.Party, s.Inventory);
        }
    }

    private static bool CanCharacterEquip(PartyMemberData mmb, InventoryInfoData invItem)
    {
        if (!IsEquipCategory(invItem.CATEG)) return false;
        if (!ItemMasterLookup.Value.ByDf.TryGetValue(invItem.DF, out var master)) return true;

        var charaGen = mmb.GEN > 0 ? mmb.GEN : 2;
        if (master.AllowedGenders.Count > 0 && invItem.DF != 30029999 && !master.AllowedGenders.Contains(charaGen))
        {
            return false;
        }
        if (invItem.CATEG == 20 && mmb.DF > 2 && CharaWeaponLookup.Value.TryGetValue(mmb.DF, out var cm))
        {
            if (cm.WeaponGens.Count > 0 && !cm.WeaponGens.Contains(0) && !cm.WeaponGens.Contains(master.Gen))
            {
                return false;
            }
        }
        return true;
    }

    private static double ScoreEquipItem(InventoryInfoData invItem, int statusPriority)
    {
        var qtyScale = 0.5 + Math.Clamp(invItem.QTY, 1, 120) / 100.0;
        var lv = Math.Max(1, invItem.STT?.LV ?? 1);
        if (!ItemMasterLookup.Value.ByDf.TryGetValue(invItem.DF, out var master))
        {
            return invItem.QTY * 2.0 + lv * 10.0;
        }

        double Stat(string k) => master.EquCurves.TryGetValue(k, out var c) ? c.Eval(lv) * qtyScale : 0.0;
        var satk = Stat("SATK");
        var matk = Stat("MATK");
        var sdef = Stat("SDEF");
        var mdef = Stat("MDEF");
        var spd = Stat("SPD");
        var baseScore = satk + matk + sdef + mdef + spd * 2.0 + master.Rar * 20.0 + invItem.QTY * 0.5;

        var priorityBoost = statusPriority switch
        {
            2 => (satk + matk) * 3.0,
            4 => sdef * 3.0,
            5 => mdef * 3.0,
            6 => spd * 4.0,
            21 => Math.Max(0, master.Fire) * 10.0,
            22 => Math.Max(0, master.Water) * 10.0,
            23 => Math.Max(0, master.Earth) * 10.0,
            24 => Math.Max(0, master.Wind) * 10.0,
            25 => Math.Max(0, master.Light) * 10.0,
            26 => Math.Max(0, master.Dark) * 10.0,
            _ => 0.0
        };
        return baseScore + priorityBoost;
    }

    public (PartyEquipRecommendData Data, PartyInfoData Party, InventoryListData Inv) RecommendPartyEquip(
        PlayerAccount acc, PartyEquipRecommendRequest? req)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var charaDf = req?.DF > 0 ? req.DF : 1;
            var equipFrame = req?.EQUIP_FRAME ?? 0; // 0 = Main, 1 = Sub
            var priority = req?.STATUS_PRIORITY ?? 0;
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == charaDf) ?? s.Party.MMB![0];

            var candidates = (s.Inventory.EQU ?? [])
                .Concat(s.Inventory.RCK ?? [])
                .Where(it => IsEquipCategory(it.CATEG) && (it.EC == 0 || it.EC == mmb.DF) && CanCharacterEquip(mmb, it))
                .OrderByDescending(it => ScoreEquipItem(it, priority))
                .ThenByDescending(it => it.QTY)
                .ThenBy(it => it.ID)
                .ToList();

            if (equipFrame == 1)
            {
                var mainIds = new HashSet<long>();
                if (mmb.EQU is not null)
                {
                    if (mmb.EQU.HD > 0) mainIds.Add(mmb.EQU.HD);
                    if (mmb.EQU.WR > 0) mainIds.Add(mmb.EQU.WR);
                    if (mmb.EQU.WL > 0) mainIds.Add(mmb.EQU.WL);
                    if (mmb.EQU.BD > 0) mainIds.Add(mmb.EQU.BD);
                    foreach (var a in mmb.EQU.AC ?? []) if (a.ID > 0) mainIds.Add(a.ID);
                }
                var sel = GetSubSlotLimit(mmb.GRD);
                var pickedSubs = candidates
                    .Where(it => !mainIds.Contains(it.ID))
                    .Take(sel)
                    .Select((it, idx) => new SubEquipData { NO = idx + 1, ID = it.ID })
                    .ToList();
                s.SubEquips[mmb.DF] = pickedSubs;
            }
            else
            {
                mmb.EQU ??= new EquipDataModel { AC = [] };
                var wr = candidates.FirstOrDefault(it => it.CATEG == 20)?.ID ?? mmb.EQU.WR;
                var wl = candidates.FirstOrDefault(it => it.CATEG == 21)?.ID ?? mmb.EQU.WL;
                var hd = candidates.FirstOrDefault(it => it.CATEG == 31)?.ID ?? mmb.EQU.HD;
                var bd = candidates.FirstOrDefault(it => it.CATEG == 32)?.ID ?? mmb.EQU.BD;
                var accs = candidates
                    .Where(it => it.CATEG == 40)
                    .Take(3)
                    .Select((it, idx) => new EquipAccessoryData { NO = idx + 1, ID = it.ID })
                    .ToList();
                mmb.EQU = new EquipDataModel
                {
                    WR = wr,
                    WL = wl,
                    HD = hd,
                    BD = bd,
                    AC = accs,
                    HD_V = mmb.EQU.HD_V,
                    SD_V = mmb.EQU.SD_V
                };
                var mainIds = new HashSet<long> { wr, wl, hd, bd };
                foreach (var a in accs) mainIds.Add(a.ID);
                mainIds.Remove(0);
                if (s.SubEquips.TryGetValue(mmb.DF, out var subs))
                {
                    subs.RemoveAll(x => mainIds.Contains(x.ID));
                }
            }

            SyncEquipOwnershipLocked(s);
            SaveLocked(acc.Id, s);
            return (new PartyEquipRecommendData { CH = ToCharaDetailExact(s, mmb) }, s.Party, s.Inventory);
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

    public (PartyInfoData Party, WealthListData Wealth) HealParty(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            return (s.Party, s.Wealth);
        }
    }

    private sealed record ShopCatalogEntry(
        int ShopDf,
        int CategNo,
        int ItemDf,
        int Icon,
        string Name,
        string Kana,
        string Desc,
        int Count,
        int PriceCole);

    private static readonly ShopCatalogEntry[] OgShopCatalog =
    [
        // NO=1: 装備
        new(101, 1, 20010002, 2001, "騎士の剣", "キシノケン", "扱いやすい万人向けの剣。", 1, 300),
        new(102, 1, 30010003, 3001, "アカデミーの魔法使い帽", "アカデミーノマホウツカイボウ", "魔法使いを目指すアカデミー生の制帽。", 1, 250),
        // NO=2: アイテム
        new(201, 2, 10490001, 1049, "ヒーリングサルブ", "ヒーリングサルブ", "別名『妖精の塗り薬』と呼ばれる家庭用の傷薬。", 1, 100),
        new(202, 2, 10200001, 1020, "うに", "ウニ", "森などで採取できるウニのような植物。", 1, 80),
        new(203, 2, 10500001, 1050, "戦士の秘薬", "センシノヒヤク", "一時的に物理攻撃力を高める秘薬。", 1, 150),
        // NO=3: 錬金材料
        new(301, 3, 10010002, 1001, "鉄鉱石", "テッコウセキ", "オルビュースの岩などから採掘できる鉄を多く含んだ石。", 1, 60),
        new(302, 3, 10010003, 1001, "黒曜石", "コクヨウセキ", "オルビュースの岩などから採掘できる漆黒に輝く火山岩。", 1, 90),
        new(303, 3, 10340001, 1034, "ジャム", "ジャム", "リンゴを煮詰めた甘くて美味しいジャム。", 1, 120),
        // NO=4: パック (default si_StartTab = 4)
        new(401, 4, 10490001, 1049, "ヒーリングサルブ", "ヒーリングサルブ", "冒険の助けになる傷薬のセット。", 3, 100),
        new(402, 4, 10440002, 1044, "妖精のピッケル", "ヨウセイノピッケル", "妖精の力が宿る採掘用ピッケル。", 1, 200),
    ];

    private static readonly (int No, string Name)[] OgShopCategories =
    [
        (1, "装備"),
        (2, "アイテム"),
        (3, "錬金材料"),
        (4, "パック"),
    ];

    private static ShopComItemInfoData ToShopItemData(ShopCatalogEntry e) => new()
    {
        DF = e.ShopDf,
        CATEG = e.CategNo,
        ICON = e.ItemDf,
        IMG = string.Empty,
        NAME = e.Name,
        KANA = e.Kana,
        DESC = e.Desc,
        BNR = new ShopBannerData { ATTRS = [] },
        BNR_L = new ShopBannerData { ATTRS = [] },
        MRK = new ShopEventInfoData(),
        PRD = new ShopProductionInfoData(),
        LMT = new ShopLimitInfoData(),
        PRC = [new ShopPriceInfoData { DF = 1, CNT = e.PriceCole }],
        SELL = [new ShopSellInfoData { SELLID = e.ShopDf, SELLGRPID = e.ShopDf, WTHDF = 1, PAYONLY = 0, WTHCNT = e.PriceCole, LMT = [new ShopLimitTypeInfoData { TYPE = 0, INFO = new ShopLimitInfoData() }] }]
    };

    private static ShopComDetailData ToShopDetailData(ShopCatalogEntry e) => new()
    {
        ITM = [new ShopComDetailItemData { DF = e.ItemDf, CNT = e.Count, QTY = 50, TRT = 0, LV = 1 }],
        WTH = []
    };

    public ShopComInfoListData GetShopComInfo() => new()
    {
        CTG = OgShopCategories.Select(c => new ShopComInfoData
        {
            NO = c.No,
            NAME = c.Name,
            LIST = OgShopCatalog.Where(x => x.CategNo == c.No).Select(ToShopItemData).ToArray()
        }).ToList()
    };

    public ShopComDetailData GetShopComDetail(int shopDf)
    {
        var entry = OgShopCatalog.FirstOrDefault(x => x.ShopDf == shopDf) ?? OgShopCatalog[0];
        return ToShopDetailData(entry);
    }

    public ShopComDetailInfoListData GetShopComSummary(List<int>? shopDfs)
    {
        var entries = shopDfs is { Count: > 0 }
            ? shopDfs.Select(df => OgShopCatalog.FirstOrDefault(x => x.ShopDf == df)).Where(x => x is not null).Cast<ShopCatalogEntry>()
            : OgShopCatalog;
        return new ShopComDetailInfoListData
        {
            SDIL = entries.Select(e => new ShopComDetailInfoEntryData { DF = e.ShopDf, SCD = ToShopDetailData(e) }).ToList()
        };
    }

    public (ShopBuyData Data, InventoryListData InvAdd, InventoryListData FullInv, WealthListData Wealth)
        BuyShopComItem(PlayerAccount acc, int shopDf, int sellId)
    {
        var entry = OgShopCatalog.FirstOrDefault(x => x.ShopDf == shopDf)
            ?? OgShopCatalog.FirstOrDefault(x => x.ShopDf == sellId)
            ?? OgShopCatalog[0];
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var cole = s.Wealth.LIST?.FirstOrDefault(w => w.DF == 1)?.CHG.GVN ?? 0;
            if (cole >= entry.PriceCole)
            {
                AddWealthLocked(s, df: 1, delta: -entry.PriceCole);
            }
            var added = new List<InventoryInfoData>();
            var getItems = new List<ShopBuyGetItemData>();
            for (var i = 0; i < Math.Max(1, entry.Count); i++)
            {
                var item = CreateInventoryItem(++s.NextItemId, entry.ItemDf, GetItemCategory(entry.ItemDf), qty: 50, plc: 2, qtExp: 13090);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(item);
                added.Add(item);
                getItems.Add(new ShopBuyGetItemData { ID = item.ID, DF = item.DF, QTY = item.QTY, TRT = item.TRT, CNT = 1 });
            }
            SyncInventoryCounts(s.Inventory);
            SaveLocked(acc.Id, s);
            return (new ShopBuyData { GET = [.. getItems] }, MakeInvAdd([.. added]), s.Inventory, s.Wealth);
        }
    }

    #endregion
}
