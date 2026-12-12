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
public sealed partial class PlayerStateService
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

    private static InventoryInfoData? FindItemById(PlayerGameState s, long id) =>
        s.Inventory.EQU?.FirstOrDefault(x => x.ID == id)
        ?? s.Inventory.RCK?.FirstOrDefault(x => x.ID == id)
        ?? s.Inventory.CON?.FirstOrDefault(x => x.ID == id);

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
}
