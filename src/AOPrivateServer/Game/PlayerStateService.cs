using System.Collections.Concurrent;
using System.Text.Json;
using AOPrivateServer.Config;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;

namespace AOPrivateServer.Game;

public sealed class PlayerQuestStats
{
    public int BattleWinCount { get; set; }
    public int TotalKillCount { get; set; }
    public int TotalGatherCount { get; set; }
    public int TotalAlchemyCount { get; set; }
    public Dictionary<int, int> KillsByEnemyKind { get; set; } = [];
    public Dictionary<int, int> KillsByEnemyDf { get; set; } = [];
}

public sealed class DailyMissionProgressState
{
    public int Now { get; set; }
    public bool Granted { get; set; }
}

public sealed class DailyMissionState
{
    public string ResetDayKey { get; set; } = string.Empty;
    public int DayOfWeekDf { get; set; } = 1;
    public Dictionary<int, DailyMissionProgressState> ProgressByNo { get; set; } = [];
}

public sealed class TreasureSlotState
{
    public int Fid { get; set; }
    public int HuntId { get; set; }
    public int Status { get; set; }
    public List<FormationInfoData> Members { get; set; } = [];
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompleteAtUtc { get; set; }
}

public sealed class ShopPurchaseCounter
{
    public int TotalUsed { get; set; }
    public string DailyKey { get; set; } = string.Empty;
    public int DailyUsed { get; set; }
    public string MonthlyKey { get; set; } = string.Empty;
    public int MonthlyUsed { get; set; }
}

public sealed class LoginBonusProgressState
{
    public string LastClaimedJstDate { get; set; } = string.Empty;
    public int CurrentSheetId { get; set; } = 1;
    public int CurrentDayCnt { get; set; }
}

public sealed class DungeonProgressState
{
    public int ReachedFloorMax { get; set; } = 1;
    public HashSet<int> UnlockedWayPoints { get; set; } = [1];
    public HashSet<int> UnlockedDifficulties { get; set; } = [1];
}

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
    public HashSet<int> ClearedQuestDfs { get; set; } = [];
    public Dictionary<int, int> QuestClearCounts { get; set; } = new();
    public Dictionary<int, string> QuestLastClearedJst { get; set; } = new();
    public Dictionary<int, int> UnlockedFlags { get; set; } = new();
    public HashSet<int> ObtainedItemDfs { get; set; } = [];
    public HashSet<string> AppliedMigrations { get; set; } = [];
    public int RuckExpandCount { get; set; }
    public int ContainerExpandCount { get; set; }
    public PlayerQuestStats Stats { get; set; } = new();
    public DailyMissionState DailyMission { get; set; } = new();
    public List<TreasureSlotState> TreasureSlots { get; set; } = [];
    public Dictionary<int, ShopPurchaseCounter> ShopPurchases { get; set; } = [];
    public LoginBonusProgressState LoginBonus { get; set; } = new();
    public string ProfileComment { get; set; } = string.Empty;
    public DegreeInfoData EquippedTitle { get; set; } = new() { DF = 1, STP = 1 };
    public Dictionary<int, DungeonProgressState> DungeonProgress { get; set; } = [];
    public Dictionary<int, string> ExamLastAttemptJst { get; set; } = [];
    public Dictionary<int, string> EventQuestLastClearedJst { get; set; } = [];
    public Dictionary<int, long> AdventBestScores { get; set; } = [];
    public HashSet<string> ClaimedRankingScoreMilestones { get; set; } = [];
    public Dictionary<int, int> MiniRankingScores { get; set; } = [];
}

/// <summary>
/// Manages persistent per-player gameplay progression (Party, Inventory, Wealth,
/// Recipes, Quests, Presents, Field spots, Battles, Alchemy, Forge, and Gacha)
/// for Atelier Online JP v3.15.3 driven by CSV config tables and OG MasterData JSONs.
/// </summary>
public sealed partial class PlayerStateService
{
    private sealed record FormulaCurve(double G, double M, double R, double B)
    {
        public int Eval(int lv)
        {
            if (R <= 0.0) return (int)Math.Floor(B);
            var t = Math.Max(0.0, lv / R);
            return (int)Math.Max(0, Math.Floor(B + Math.Pow(t, G) * (M - B)));
        }
    }

    private sealed record ItemMasterData(
        int Df,
        int Categ,
        int Gen,
        int WpnKind,
        int Rar,
        string Name,
        Dictionary<int, int> EquipGenderFlags,
        Dictionary<string, FormulaCurve> EquCurves,
        int Fire, int Water, int Wind, int Earth, int Light, int Dark,
        int AltCst, int AltLv, int AltExp,
        (int Df, int NeedCount)[] RecipeMaterials,
        (int Thr, int[] SkillDfs)[] SpcSkills,
        int RstMn = 0,
        int GroupDf = 0);

    private sealed record SkillMasterMeta(
        int Id,
        int Effect,
        double EffectValue,
        int SkillLv,
        int Rarity,
        int Category,
        int InventoryKind,
        int OverrideId,
        string Name);

    private sealed record ComboTraitRule(int ResultFamily, int[] RequiredComponentFamilies);

    private sealed record SkillMasterLookup(
        Dictionary<int, SkillMasterMeta> ById,
        Dictionary<(int Family, int Lv), int> ByFamilyLv,
        int[] EquipValidIds,
        List<ComboTraitRule> ComboRules);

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

    private sealed class FieldSessionState
    {
        public HashSet<int> PickedSpots { get; } = [];
        public HashSet<int> ActivatedGimmicks { get; } = [];
        public HashSet<int> KilledEnemies { get; } = [];
    }

    private readonly PlayerDatabase _db;
    private readonly GameConfigStore _configStore;
    private readonly LocalizationStore _loc;
    private readonly string _masterDataDir;
    private readonly string _spawnListDir;
    private readonly Func<string, bool>? _hasVersionAsset;
    private readonly object _lock = new();
    private readonly object _masterLock = new();

    private (HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind, Dictionary<int, EnemyMasterData> ByDf)? _enemyLookupCache;
    private Dictionary<int, (int Level, int[] Items)>? _areaDetailLookupCache;
    private (Dictionary<int, ItemMasterData> ByDf, Dictionary<string, int> NameToDf)? _itemMasterLookupCache;
    private Dictionary<int, (int Gen, HashSet<int> WeaponGens)>? _charaWeaponLookupCache;
    private Dictionary<int, (int SkillDf, int UnlockLv)[]>? _charaSkillLookupCache;
    private SkillMasterLookup? _skillMasterLookupCache;
    private (Dictionary<int, (int SkillLv, int Rarity, int Category, bool IsEquipValid)> ById, int[] EquipValidIds)? _traitMetaCache;
    private Dictionary<int, string>? _gateNameLookupCache;
    private Dictionary<int, string>? _wealthNameLookupCache;
    private HashSet<int>? _knownWealthDfsCache;
    private Dictionary<int, (int ReturnArea, int MaxFloor)>? _dungeonMasterLookupCache;
    private (Dictionary<int, List<int>> GroundStagesByArea, Dictionary<(int DungeonId, int FloorNo), (int AreaId, int StageId)> FieldDungeonStageMap)? _mapInfoLookupCache;
    private MasterQuestCatalog? _masterQuestCatalog;
    private MasterRecipeCatalog? _masterRecipeCatalog;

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

    public PlayerStateService(
        PlayerDatabase db,
        GameConfigStore? configStore = null,
        string? masterDataDir = null,
        string? spawnListDir = null,
        Func<string, bool>? hasVersionAsset = null,
        LocalizationStore? localizationStore = null)
    {
        _db = db;
        _configStore = configStore ?? GameConfigStore.Default;
        _loc = localizationStore ?? LocalizationStore.Default;
        _masterDataDir = AoPathResolver.ResolveRepoOrEnvPath(masterDataDir, "AO_MASTER_DATA_DIR", Path.Combine("data", "master"));
        _spawnListDir = AoPathResolver.ResolveRepoOrEnvPath(spawnListDir, "AO_SPAWN_LIST_DIR", Path.Combine("data", "SpawnList"));
        _hasVersionAsset = hasVersionAsset;
        _configStore.OnReloaded += InvalidateMasterCaches;
    }

    private string L(string idText, string fallbackJp) => _loc.T(idText, fallbackJp);
    private string LF(string idText, string fallbackJp, params object[] args) => _loc.Format(idText, fallbackJp, args);

    private GameConfigSnapshot Config => _configStore.Current;

    public void EvictPlayerState(long playerId)
    {
        lock (_lock)
        {
            _states.Remove(playerId);
        }
        _playerCurrentArea.TryRemove(playerId, out _);
        _activeDungeon.TryRemove(playerId, out _);
        _fairyPowderExpiryUtc.TryRemove(playerId, out _);
        _activeBattleSessions.TryRemove(playerId, out _);
        foreach (var k in _fieldSessions.Keys.Where(x => x.PlayerId == playerId).ToList())
            _fieldSessions.TryRemove(k, out _);
        foreach (var k in _dungeonFloorCache.Keys.Where(x => x.PlayerId == playerId).ToList())
            _dungeonFloorCache.TryRemove(k, out _);
        foreach (var k in _dungeonSpotMeta.Keys.Where(x => x.PlayerId == playerId).ToList())
            _dungeonSpotMeta.TryRemove(k, out _);
        foreach (var k in _dungeonGimmickPos.Keys.Where(x => x.PlayerId == playerId).ToList())
            _dungeonGimmickPos.TryRemove(k, out _);
    }

    private string MasterFile(string name) => Path.Combine(_masterDataDir, name);

    private void InvalidateMasterCaches()
    {
        lock (_masterLock)
        {
            _enemyLookupCache = null;
            _areaDetailLookupCache = null;
            _itemMasterLookupCache = null;
            _gateNameLookupCache = null;
            _wealthNameLookupCache = null;
            _knownWealthDfsCache = null;
            _dungeonMasterLookupCache = null;
            _mapInfoLookupCache = null;
            _masterQuestCatalog = null;
            _masterRecipeCatalog = null;
            _charaMasterLookup = null;
            _charaSkillLookupCache = null;
            _skillMasterLookupCache = null;
            _traitMetaCache = null;
        }
        _spawnTemplateCache.Clear();
        _questEnemyTemplateCache.Clear();
        _questAreaTemplateCache.Clear();
        _spotKinds.Clear();
        _gimmickPrefabs.Clear();
    }

    private MasterQuestCatalog GetMasterQuestCatalog()
    {
        lock (_masterLock)
        {
            return _masterQuestCatalog ??= MasterQuestCatalog.Load(_masterDataDir, Config.QuestOverrides);
        }
    }

    private MasterRecipeCatalog GetMasterRecipeCatalog()
    {
        lock (_masterLock)
        {
            return _masterRecipeCatalog ??= MasterRecipeCatalog.Load(_masterDataDir);
        }
    }

    private static string NowJstString() => DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");
    private static string ToJstString(DateTime utc) => utc.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");

    private int GetItemCategory(int df) =>
        GetItemMasterLookup().ByDf.TryGetValue(df, out var item)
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

    private Dictionary<int, (int Level, int[] Items)> GetAreaDetailLookup()
    {
        lock (_masterLock)
        {
            return _areaDetailLookupCache ??= LoadAreaDetailLookup();
        }
    }

    private Dictionary<int, (int Level, int[] Items)> LoadAreaDetailLookup()
    {
        var map = new Dictionary<int, (int Level, int[] Items)>();
        var path = MasterFile("areaDetail.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                    foreach (var el in prop.Value.EnumerateArray())
                    {
                        if (!el.TryGetProperty("iAreaID", out var idEl) || !idEl.TryGetInt32(out var areaId)) continue;
                        var level = el.TryGetProperty("iLevel", out var lvEl) && lvEl.TryGetInt32(out var lvv) ? Math.Max(1, lvv) : 1;
                        var list = el.TryGetProperty("iItemIDList", out var arrEl) && arrEl.ValueKind == JsonValueKind.Array
                            ? arrEl.EnumerateArray().Select(x => x.TryGetInt32(out var v) ? v : 0).Where(v => v > 0).ToArray()
                            : [];
                        map[areaId] = (level, list);
                    }
                    break;
                }
            }
            catch { }
        }

        foreach (var ov in Config.AreaDetailOverrides.Values)
        {
            map.TryGetValue(ov.AreaId, out var prev);
            var lv = ov.Level ?? (prev.Level > 0 ? prev.Level : 1);
            var items = ov.ItemIds ?? prev.Items ?? [];
            map[ov.AreaId] = (Math.Max(1, lv), items);
        }
        return map;
    }

    private int GetAreaLevel(int areaId) =>
        GetAreaDetailLookup().TryGetValue(areaId, out var d) && d.Level > 0 ? d.Level : 1;

    private int[] GetAreaDrops(int areaId) =>
        GetAreaDetailLookup().TryGetValue(areaId, out var d) ? d.Items : [];

    private Dictionary<int, string> GetGateNameLookup()
    {
        lock (_masterLock)
        {
            return _gateNameLookupCache ??= LoadGateNameLookup();
        }
    }

    private Dictionary<int, string> LoadGateNameLookup()
    {
        var map = new Dictionary<int, string>();
        var path = MasterFile("gateInfo.json");
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var el in prop.Value.EnumerateArray())
                {
                    if (el.TryGetProperty("iUnlockGateId", out var idEl) && idEl.TryGetInt32(out var id))
                    {
                        var isDummy = el.TryGetProperty("bDummy", out var dumEl) && dumEl.TryGetInt32(out var dum) && dum != 0;
                        if (isDummy && map.ContainsKey(id)) continue;
                        var name = el.TryGetProperty("strName", out var nmEl) ? (nmEl.GetString() ?? string.Empty) : string.Empty;
                        if (!string.IsNullOrEmpty(name) || !map.ContainsKey(id))
                        {
                            map[id] = name;
                        }
                    }
                }
                break;
            }
        }
        catch { }
        return map;
    }

    private (Dictionary<int, string> Names, HashSet<int> KnownWealthDfs) GetWealthNameLookup()
    {
        lock (_masterLock)
        {
            if (_wealthNameLookupCache is null || _knownWealthDfsCache is null)
            {
                var (names, knownDfs) = LoadWealthNameLookup();
                _wealthNameLookupCache = names;
                _knownWealthDfsCache = knownDfs;
            }
            return (_wealthNameLookupCache, _knownWealthDfsCache);
        }
    }

    private (Dictionary<int, string> Names, HashSet<int> KnownWealthDfs) LoadWealthNameLookup()
    {
        var names = new Dictionary<int, string>
        {
            [1] = L("SRV_WTH_COLE", "コール"),
            [2] = L("SRV_WTH_ETHER", "エーテル"),
            [3] = L("SRV_WTH_FAIRY_TKT", "妖精チケット"),
            [55] = L("SRV_WTH_RETURN_TKT", "即帰還チケット")
        };
        var knownDfs = new HashSet<int>();
        var path = MasterFile("wealth.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                    foreach (var el in prop.Value.EnumerateArray())
                    {
                        if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                        knownDfs.Add(df);
                        var name = el.TryGetProperty("NAME", out var nmEl) ? nmEl.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            names[df] = name;
                        }
                    }
                    break;
                }
            }
            catch { }
        }
        return (names, knownDfs);
    }

    private Dictionary<int, (int ReturnArea, int MaxFloor)> GetDungeonMasterLookup()
    {
        lock (_masterLock)
        {
            return _dungeonMasterLookupCache ??= LoadDungeonMasterLookup();
        }
    }

    private Dictionary<int, (int ReturnArea, int MaxFloor)> LoadDungeonMasterLookup()
    {
        var map = new Dictionary<int, (int ReturnArea, int MaxFloor)>();
        var path = MasterFile("dungeonInfo.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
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
        }
        foreach (var d in Config.Dungeons.Values)
        {
            map[d.DungeonId] = (d.ReturnArea, d.MaxFloor);
        }
        return map;
    }

    private (Dictionary<int, List<int>> GroundStagesByArea, Dictionary<(int DungeonId, int FloorNo), (int AreaId, int StageId)> FieldDungeonStageMap) GetMapInfoLookup()
    {
        lock (_masterLock)
        {
            return _mapInfoLookupCache ??= LoadMapInfoLookup();
        }
    }

    private (Dictionary<int, List<int>> GroundStagesByArea, Dictionary<(int DungeonId, int FloorNo), (int AreaId, int StageId)> FieldDungeonStageMap) LoadMapInfoLookup()
    {
        var groundStages = new Dictionary<int, List<int>>();
        var dunStages = new Dictionary<(int DungeonId, int FloorNo), (int AreaId, int StageId)>();
        var path = MasterFile("mapInfo.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                    foreach (var el in prop.Value.EnumerateArray())
                    {
                        var areaId = el.TryGetProperty("iAreaID", out var aEl) && aEl.TryGetInt32(out var av) ? av : 0;
                        var stageId = el.TryGetProperty("iStageID", out var sEl) && sEl.TryGetInt32(out var sv) ? sv : 0;
                        var dunId = el.TryGetProperty("iDungeonID", out var dEl) && dEl.TryGetInt32(out var dv) ? dv : 0;
                        var dunFlr = el.TryGetProperty("iDungeonFloor", out var fEl) && fEl.TryGetInt32(out var fv) ? fv : 0;
                        if (areaId <= 0 || stageId <= 0) continue;

                        if (dunId == 0)
                        {
                            if (!groundStages.TryGetValue(areaId, out var list))
                            {
                                list = [];
                                groundStages[areaId] = list;
                            }
                            if (!list.Contains(stageId)) list.Add(stageId);
                        }
                        else if (dunId > 0)
                        {
                            var flrKey = dunFlr > 0 ? dunFlr : 1;
                            dunStages.TryAdd((dunId, flrKey), (areaId, stageId));
                        }
                    }
                    break;
                }
            }
            catch { }
        }
        foreach (var list in groundStages.Values)
        {
            list.Sort();
        }
        return (groundStages, dunStages);
    }

    private (Dictionary<int, ItemMasterData> ByDf, Dictionary<string, int> NameToDf) GetItemMasterLookup()
    {
        lock (_masterLock)
        {
            return _itemMasterLookupCache ??= LoadItemMasterLookup();
        }
    }

    private (Dictionary<int, ItemMasterData> ByDf, Dictionary<string, int> NameToDf) LoadItemMasterLookup()
    {
        var byDf = new Dictionary<int, ItemMasterData>();
        var nameToDf = new Dictionary<string, int>(StringComparer.Ordinal);
        var path = MasterFile("item.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                    foreach (var el in prop.Value.EnumerateArray())
                    {
                        if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                        var categ = el.TryGetProperty("CATEG", out var catEl) && catEl.TryGetInt32(out var cv) ? cv : 11;
                        var gen = el.TryGetProperty("GEN", out var genEl) && genEl.TryGetInt32(out var gv) ? gv : 0;
                        var wpnKind = el.TryGetProperty("WPN_KIND", out var wkEl) && wkEl.TryGetInt32(out var wkv) ? wkv : 0;
                        var groupDf = el.TryGetProperty("GROUP_DF", out var grpEl) && grpEl.TryGetInt32(out var grpv) ? grpv : 0;
                        var rar = el.TryGetProperty("RAR", out var rarEl) && rarEl.TryGetInt32(out var rv) ? rv : 1;
                        var name = el.TryGetProperty("NAME", out var nmEl) ? (nmEl.GetString() ?? string.Empty) : string.Empty;

                        var equipGenderFlags = new Dictionary<int, int>();
                        if (el.TryGetProperty("EQU_GND", out var gndArr) && gndArr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var ge in gndArr.EnumerateArray())
                            {
                                var g = ge.TryGetProperty("GEN", out var geG) && geG.TryGetInt32(out var ggv) ? ggv : 0;
                                var enb = ge.TryGetProperty("ENB", out var geE) && geE.TryGetInt32(out var ev) ? ev : 0;
                                if (g > 0) equipGenderFlags[g] = enb;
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

                        int altCst = 0, altLv = 0, altExp = 0;
                        if (el.TryGetProperty("ALT", out var altEl) && altEl.ValueKind == JsonValueKind.Object)
                        {
                            if (altEl.TryGetProperty("CST", out var cEl) && cEl.TryGetInt32(out var cVal)) altCst = cVal;
                            if (altEl.TryGetProperty("LV", out var lEl) && lEl.TryGetInt32(out var lVal)) altLv = lVal;
                            if (altEl.TryGetProperty("EXP", out var eEl) && eEl.TryGetInt32(out var eVal)) altExp = eVal;
                        }

                        var rspMats = new List<(int Df, int NeedCount)>();
                        if (el.TryGetProperty("RSP", out var rspEl) && rspEl.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var re in rspEl.EnumerateArray())
                            {
                                var rDf = re.TryGetProperty("DF", out var rdfEl) && rdfEl.TryGetInt32(out var rdfVal) ? rdfVal : 0;
                                var rNc = re.TryGetProperty("NC", out var rncEl) && rncEl.TryGetInt32(out var rncVal) ? Math.Max(1, rncVal) : 1;
                                if (rDf > 0) rspMats.Add((rDf, rNc));
                            }
                        }

                        var spcList = new List<(int Thr, int[] SkillDfs)>();
                        if (el.TryGetProperty("SPC", out var spcEl) && spcEl.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var se in spcEl.EnumerateArray())
                            {
                                var thr = se.TryGetProperty("THR", out var thrEl) && thrEl.TryGetInt32(out var thrVal) ? thrVal : 0;
                                var sDfs = new List<int>();
                                if (se.TryGetProperty("SKILL", out var skArr) && skArr.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (var sk in skArr.EnumerateArray())
                                    {
                                        if (sk.TryGetProperty("DF", out var sdEl) && sdEl.TryGetInt32(out var sdVal) && sdVal > 0)
                                        {
                                            sDfs.Add(sdVal);
                                        }
                                    }
                                }
                                if (sDfs.Count > 0) spcList.Add((thr, [.. sDfs]));
                            }
                        }

                        int rstMn = 0;
                        if (el.TryGetProperty("RST", out var rstEl) && rstEl.ValueKind == JsonValueKind.Object)
                        {
                            if (rstEl.TryGetProperty("MN", out var mnEl) && mnEl.TryGetInt32(out var mnVal)) rstMn = mnVal;
                        }

                        byDf[df] = new ItemMasterData(
                            df, categ, gen, wpnKind, rar, name, equipGenderFlags, equCurves,
                            fire, water, wind, earth, light, dark,
                            altCst, altLv, altExp, [.. rspMats], [.. spcList], rstMn, groupDf);
                        if (!string.IsNullOrEmpty(name) && !nameToDf.ContainsKey(name))
                        {
                            nameToDf[name] = df;
                        }
                    }
                    break;
                }
            }
            catch { }
        }

        foreach (var ov in Config.ItemOverrides.Values)
        {
            if (!byDf.TryGetValue(ov.ItemDf, out var item)) continue;
            var newCurves = new Dictionary<string, FormulaCurve>(item.EquCurves, StringComparer.Ordinal);
            foreach (var (stat, (bVal, mVal)) in ov.EquOverrides)
            {
                var prev = newCurves.TryGetValue(stat, out var existing) ? existing : new FormulaCurve(1.0, 0.0, 60.0, 0.0);
                newCurves[stat] = prev with { B = bVal ?? prev.B, M = mVal ?? prev.M };
            }
            var newName = ov.Name ?? item.Name;
            byDf[ov.ItemDf] = item with { Name = newName, Rar = ov.Rar ?? item.Rar, EquCurves = newCurves };
            if (!string.IsNullOrEmpty(newName)) nameToDf[newName] = ov.ItemDf;
        }

        return (byDf, nameToDf);
    }

    private Dictionary<int, (int Gen, HashSet<int> WeaponGens)> GetCharaWeaponLookup()
    {
        lock (_masterLock)
        {
            return _charaWeaponLookupCache ??= LoadCharaWeaponLookup();
        }
    }

    private Dictionary<int, (int Gen, HashSet<int> WeaponGens)> LoadCharaWeaponLookup()
    {
        var map = new Dictionary<int, (int Gen, HashSet<int> WeaponGens)>();
        var path = MasterFile("chara.json");
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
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

    private Dictionary<int, (int SkillDf, int UnlockLv)[]> GetCharaSkillLookup()
    {
        lock (_masterLock)
        {
            return _charaSkillLookupCache ??= LoadCharaSkillLookup();
        }
    }

    private Dictionary<int, (int SkillDf, int UnlockLv)[]> LoadCharaSkillLookup()
    {
        var map = new Dictionary<int, (int SkillDf, int UnlockLv)[]>();
        var path = MasterFile("chara.json");
        if (!File.Exists(path)) return map;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("m_vList", out var list)) return map;
            foreach (var el in list.EnumerateArray())
            {
                if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df) || df <= 0) continue;
                var skills = new List<(int SkillDf, int UnlockLv)>();
                if (el.TryGetProperty("SKILL", out var skArr) && skArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in skArr.EnumerateArray())
                    {
                        var sDf = s.TryGetProperty("DF", out var sdfEl) && sdfEl.TryGetInt32(out var sdfv) ? sdfv : 0;
                        var lv = s.TryGetProperty("LV", out var lvEl) && lvEl.TryGetInt32(out var lvv) ? lvv : 0;
                        if (sDf > 0) skills.Add((sDf, lv));
                    }
                }
                map[df] = [.. skills];
            }
        }
        catch { }
        return map;
    }

    private SkillMasterLookup GetSkillMasterLookup()
    {
        lock (_masterLock)
        {
            return _skillMasterLookupCache ??= LoadSkillMasterLookup();
        }
    }

    private SkillMasterLookup LoadSkillMasterLookup()
    {
        var byId = new Dictionary<int, SkillMasterMeta>();
        var byFamilyLv = new Dictionary<(int Family, int Lv), int>();
        var equipValidIds = new List<int>();
        var comboRules = new List<ComboTraitRule>();
        var seenComboFamilies = new HashSet<int>();
        var path = MasterFile("skill.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var catKind = new Dictionary<int, int>();
                if (doc.RootElement.TryGetProperty("CategoryList", out var catList) && catList.ValueKind == JsonValueKind.Array)
                {
                    foreach (var ce in catList.EnumerateArray())
                    {
                        var cid = ce.TryGetProperty("iID", out var idEl) && idEl.TryGetInt32(out var iv) ? iv : 0;
                        var kind = ce.TryGetProperty("iInventoryKind", out var kEl) && kEl.TryGetInt32(out var kv) ? kv : -1;
                        if (cid > 0) catKind[cid] = kind;
                    }
                }

                if (doc.RootElement.TryGetProperty("m_vList", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in list.EnumerateArray())
                    {
                        if (!el.TryGetProperty("id", out var idEl) || !idEl.TryGetInt32(out var id) || id <= 0) continue;
                        var effect = el.TryGetProperty("effect", out var effEl) && effEl.TryGetInt32(out var effv) ? effv : 0;
                        var effectVal = el.TryGetProperty("effectValue", out var evEl) && evEl.TryGetDouble(out var evv) ? evv : 0.0;
                        var skillLv = el.TryGetProperty("skillLV", out var lvEl) && lvEl.TryGetInt32(out var lvv) ? lvv : 0;
                        var rarity = el.TryGetProperty("rarity", out var rEl) && rEl.TryGetInt32(out var rv) ? Math.Max(1, rv) : 1;
                        var category = el.TryGetProperty("category", out var cEl) && cEl.TryGetInt32(out var cv) ? cv : 0;
                        var overrideId = el.TryGetProperty("overrideID", out var ovEl) && ovEl.TryGetInt32(out var ovv) ? ovv : 0;
                        var name = el.TryGetProperty("name", out var nmEl) ? (nmEl.GetString() ?? string.Empty) : string.Empty;
                        var invKind = category > 0 && catKind.TryGetValue(category, out var kVal) ? kVal : -1;

                        byId[id] = new SkillMasterMeta(id, effect, effectVal, skillLv, rarity, category, invKind, overrideId, name);
                        if (invKind == 0 && skillLv > 0) equipValidIds.Add(id);
                        if (id is >= 100000 and < 120000 && skillLv >= 1)
                        {
                            byFamilyLv[(id / 100, skillLv)] = id;
                        }

                        if (category == 7 && skillLv == 1
                            && el.TryGetProperty("combSkillList", out var combArr) && combArr.ValueKind == JsonValueKind.Array)
                        {
                            var compFamilies = new List<int>();
                            foreach (var ce in combArr.EnumerateArray())
                            {
                                var compId = ce.TryGetProperty("id", out var cidEl) && cidEl.TryGetInt32(out var cidv) ? cidv : 0;
                                if (compId >= 100000)
                                {
                                    var fam = compId / 100;
                                    if (!compFamilies.Contains(fam)) compFamilies.Add(fam);
                                }
                            }
                            if (compFamilies.Count >= 2 && seenComboFamilies.Add(id / 100))
                            {
                                comboRules.Add(new ComboTraitRule(id / 100, [.. compFamilies]));
                            }
                        }
                    }
                }
            }
            catch { }
        }

        if (equipValidIds.Count == 0)
        {
            equipValidIds.AddRange(Config.Global.OverwriteEnabledTraits);
        }
        equipValidIds.Sort();
        return new SkillMasterLookup(byId, byFamilyLv, [.. equipValidIds], comboRules);
    }

    private int ResolveTraitId(int family, int lv) =>
        GetSkillMasterLookup().ByFamilyLv.TryGetValue((family, Math.Clamp(lv, 1, 15)), out var id) ? id : 0;

    private static int PickWeightedId((int Id, int Weight)[] pool, int fallback = 0)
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

    private static bool IsEquipCategory(int categ) => categ is >= 20 and <= 49;

    private int GetSubSlotLimit(int grade)
    {
        var g = Config.Global;
        return Math.Max(g.SubEquipBaseSlots, g.SubEquipBaseSlots + Math.Max(0, grade - g.SubEquipBaseGrade));
    }

    /// <summary>
    /// OG skill.json (313501..313505) durability uses loaded from GatherToolRule.csv (RuleType=ToolDurability).
    /// </summary>
    internal static int ResolveFairyToolMaxUses(int itemDf, int qty, GameConfigSnapshot? cfg = null)
    {
        var snap = cfg ?? GameConfigStore.Default.Current;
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

    private InventoryInfoData CreateInventoryItem(long id, int df, int categ, int qty = 50, int plc = 2, int ec = 0, int qtExp = -1, int trt = 0)
    {
        var snap = Config;
        var g = snap.Global;
        var qtyLimit = g.DefaultQualityLimit;
        var tier = ResolveEquipQualityTier(qty, qtyLimit, snap);
        return new()
        {
            ID = id,
            DF = df,
            CATEG = categ,
            QTY = qty,
            QTYLM = qtyLimit,
            QUA = ResolveFairyToolMaxUses(df, qty, snap),
            STT = IsEquipCategory(categ)
                ? new InventoryStatusData { LV = 1, LVCAP = tier.LvCap, LVBRK = tier.LvBrk, EXP = 0 }
                : new InventoryStatusData { LV = 0, LVCAP = 0, LVBRK = 0, EXP = 0 },
            TRT = trt,
            HLD = 0,
            EC = ec,
            PLC = plc,
            NEW = 0,
            QTEXP = qtExp >= 0 ? qtExp : ComputeQualityExp(qty, snap)
        };
    }

    private static InventoryInfoData CloneWithNewFlag(InventoryInfoData item, int newFlag = 1) => new()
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

    private int GetEffectiveContainerSize(PlayerGameState s) =>
        Config.Global.ContainerSize + Math.Max(0, s.ContainerExpandCount) * Math.Max(0, Config.Global.ContainerExpandStep);

    private int GetEffectiveRucksackSize(PlayerGameState s) =>
        Config.Global.RucksackSize + Math.Max(0, s.RuckExpandCount) * Math.Max(0, Config.Global.RuckExpandStep);

    private void SyncInventoryCounts(InventoryListData inv, PlayerGameState? state = null)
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

    private InventoryListData MakeInvAdd(params InventoryInfoData[] addedRck)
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

    private PlayerGameState CreateInitialState(PlayerAccount acc)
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
        RecordObtainedItemsFromInventoryLocked(starter);
        EnsureAllMembersBlazeArtsLocked(starter);
        SyncAlchemyRecipesLocked(starter);
        ReconcileQuestsAndDegreesLocked(starter);
        starter.AppliedMigrations.Add("companion_rookie_v1");
        starter.AppliedMigrations.Add("enhance_qtexp_lvcap_v1");
        starter.AppliedMigrations.Add("alchemy_exn_v1");
        return starter;
    }

    private PresentInfoData ToPresentInfoData(PresentTemplateRow p) => new()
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

    private bool NormalizePresentsLocked(PlayerGameState s)
    {
        s.Presents ??= [];
        if (s.Presents.Count == 0) return false;
        var (_, knownWealthDfs) = GetWealthNameLookup();
        var changed = false;
        foreach (var p in s.Presents)
        {
            if (p.ICON != 0 && !knownWealthDfs.Contains(p.ICON))
            {
                p.ICON = 0;
                changed = true;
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

    private bool NormalizeGatesLocked(PlayerGameState s)
    {
        s.Gates ??= new();
        if (s.Gates.LIST is not { Length: > 0 } list) return false;
        var lookup = GetGateNameLookup();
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

    private UnlockGateListData BuildLocalizedGates(UnlockGateListData src)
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

    private AppearanceInfoData? BuildLocalizedAppearance(int charaDf, AppearanceInfoData? mk)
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

    private PartyInfoData BuildLocalizedParty(PartyInfoData src)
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

    private QuestDetailData BuildLocalizedQuest(QuestDetailData q)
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

    private QuestSummaryData BuildLocalizedQuestSummary(IEnumerable<QuestDetailData> quests) =>
        new() { LIST = quests.Select(BuildLocalizedQuest).ToArray() };

    private PlayerGameState GetOrLoadLocked(PlayerAccount acc)
    {
        if (_states.TryGetValue(acc.Id, out var cached))
        {
            SyncInventoryCounts(cached.Inventory, cached);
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

                    var invNewPatched = false;
                    foreach (var it in (loaded.Inventory.CON ?? [])
                        .Concat(loaded.Inventory.RCK ?? [])
                        .Concat(loaded.Inventory.EQU ?? [])
                        .Concat(loaded.Inventory.CD_EQU ?? []))
                    {
                        if (it.NEW != 0)
                        {
                            it.NEW = 0;
                            invNewPatched = true;
                        }
                    }

                    var snap = Config;
                    var questBackfilled = BackfillQuestProgressLocked(loaded, snap);
                    var missingRole = loaded.Party.MMB.Any(m => m.ROLE is null);
                    var equipOrExpPatched = invNewPatched;
                    var byId = BuildItemLookupLocked(loaded);
                    foreach (var mmb in loaded.Party.MMB)
                    {
                        var cleanEqu = SanitizeEquipModelLocked(loaded, mmb, mmb.EQU, null, isVisual: false);
                        if (!EquipModelsEqual(mmb.EQU, cleanEqu))
                        {
                            mmb.EQU = cleanEqu;
                            equipOrExpPatched = true;
                        }
                        var cleanCd = SanitizeEquipModelLocked(loaded, mmb, mmb.CD_EQU, null, isVisual: true);
                        if (!EquipModelsEqual(mmb.CD_EQU, cleanCd))
                        {
                            mmb.CD_EQU = cleanCd;
                            equipOrExpPatched = true;
                        }
                        if (loaded.SubEquips.TryGetValue(mmb.DF, out var subs) && subs.Count > 0)
                        {
                            var origCount = subs.Count;
                            subs.RemoveAll(sub => sub.ID <= 0 || !byId.TryGetValue(sub.ID, out var it)
                                || !IsEquipCategory(it.CATEG)
                                || (it.EC != 0 && it.EC != mmb.DF)
                                || !CanCharacterEquip(mmb, it));
                            if (subs.Count != origCount) equipOrExpPatched = true;
                        }
                        if (StarterStateBuilder.SyncLevelFromExp(mmb, snap))
                        {
                            equipOrExpPatched = true;
                        }
                    }
                    if (!loaded.AppliedMigrations.Contains("companion_rookie_v1"))
                    {
                        loaded.Inventory.EQU ??= [];
                        var legacyBodyDfs = new HashSet<int> { 30020003, 30020004 };
                        foreach (var mmb in loaded.Party.MMB)
                        {
                            if (mmb.DF is not (3 or 4)) continue;
                            mmb.EQU ??= new EquipDataModel { AC = [] };
                            var equById = loaded.Inventory.EQU.ToDictionary(x => x.ID);
                            var hasOldBody = mmb.EQU.BD > 0 && equById.TryGetValue(mmb.EQU.BD, out var oldBd) && legacyBodyDfs.Contains(oldBd.DF);
                            var hasOldHead = mmb.EQU.HD > 0 && equById.TryGetValue(mmb.EQU.HD, out var oldHd) && oldHd.DF == 30010003;
                            var hasOldAcc = (mmb.EQU.AC ?? []).Any(a => a.ID > 0 && equById.TryGetValue(a.ID, out var oldAc) && oldAc.DF == 40010016);
                            if (hasOldBody || hasOldHead || hasOldAcc)
                            {
                                var obsoleteIds = new HashSet<long>();
                                if (hasOldHead) obsoleteIds.Add(mmb.EQU.HD);
                                if (hasOldBody) obsoleteIds.Add(mmb.EQU.BD);
                                foreach (var a in mmb.EQU.AC ?? [])
                                {
                                    if (a.ID > 0 && equById.TryGetValue(a.ID, out var oldAc) && oldAc.DF == 40010016)
                                    {
                                        obsoleteIds.Add(a.ID);
                                    }
                                }
                                if (hasOldHead) mmb.EQU.HD = 0;
                                if (hasOldAcc) mmb.EQU.AC = (mmb.EQU.AC ?? []).Where(a => !obsoleteIds.Contains(a.ID)).ToList();
                                mmb.EQU.HD_V = 0;
                                if (hasOldBody || mmb.EQU.BD == 0)
                                {
                                    var rookieBody = CreateInventoryItem(++loaded.NextItemId, 30029999, 32, qty: 20, plc: 3, ec: mmb.DF, qtExp: 81);
                                    loaded.Inventory.EQU.Add(rookieBody);
                                    mmb.EQU.BD = rookieBody.ID;
                                }
                                if (obsoleteIds.Count > 0)
                                {
                                    loaded.Inventory.EQU.RemoveAll(it => obsoleteIds.Contains(it.ID));
                                    if (mmb.CD_EQU is not null)
                                    {
                                        if (obsoleteIds.Contains(mmb.CD_EQU.HD)) mmb.CD_EQU.HD = 0;
                                        if (obsoleteIds.Contains(mmb.CD_EQU.BD)) mmb.CD_EQU.BD = 0;
                                        mmb.CD_EQU.AC = (mmb.CD_EQU.AC ?? []).Where(a => !obsoleteIds.Contains(a.ID)).ToList();
                                    }
                                }
                            }
                        }
                        loaded.AppliedMigrations.Add("companion_rookie_v1");
                        equipOrExpPatched = true;
                    }
                    if (!loaded.AppliedMigrations.Contains("enhance_qtexp_lvcap_v1"))
                    {
                        foreach (var it in (loaded.Inventory.CON ?? [])
                            .Concat(loaded.Inventory.RCK ?? [])
                            .Concat(loaded.Inventory.EQU ?? [])
                            .Concat(loaded.Inventory.CD_EQU ?? []))
                        {
                            if (it.QTYLM <= 0) it.QTYLM = snap.Global.DefaultQualityLimit;
                            var minQtExp = ComputeQualityExp(it.QTY, snap);
                            var nextQtExp = it.QTY < it.QTYLM ? ComputeQualityExp(it.QTY + 1, snap) : minQtExp;
                            if (it.QTEXP < minQtExp
                                || (it.QTY < it.QTYLM && it.QTEXP >= nextQtExp)
                                || (it.QTY > 0 && it.QTEXP == it.QTY * 100 && it.QTEXP != minQtExp))
                            {
                                it.QTEXP = minQtExp;
                            }
                            if (IsEquipCategory(it.CATEG))
                            {
                                it.STT ??= new InventoryStatusData { LV = 1 };
                                it.STT.LV = Math.Max(1, it.STT.LV);
                                var (lvCap, lvBrk, _) = ResolveEquipQualityTier(it.QTY, it.QTYLM, snap);
                                it.STT.LVCAP = Math.Max(lvCap, it.STT.LV);
                                it.STT.LVBRK = Math.Max(it.STT.LVBRK, lvBrk);
                                it.STT.EXP = Math.Max(it.STT.EXP, GetEquipLevelMinExp(it.STT.LV, snap));
                            }
                        }
                        loaded.AppliedMigrations.Add("enhance_qtexp_lvcap_v1");
                        equipOrExpPatched = true;
                    }
                    if (!loaded.AppliedMigrations.Contains("alchemy_exn_v1"))
                    {
                        loaded.Alchemy ??= StarterStateBuilder.BuildAlchemy(snap);
                        loaded.Alchemy.LV = Math.Max(1, loaded.Alchemy.LV);
                        var expectedExn = Math.Max(1, loaded.Alchemy.LV * Math.Max(1, snap.Global.AlchemyNextExpMultiplier));
                        loaded.Alchemy.EXN = expectedExn;
                        loaded.Alchemy.EXB = 0;
                        loaded.Alchemy.EXP = Math.Clamp(loaded.Alchemy.EXP, 0, Math.Max(0, expectedExn - 1));
                        loaded.AppliedMigrations.Add("alchemy_exn_v1");
                        equipOrExpPatched = true;
                    }
                    if (EnsureAllMembersBlazeArtsLocked(loaded))
                    {
                        equipOrExpPatched = true;
                    }
                    if (!loaded.AppliedMigrations.Contains("equip_rck_to_equ_v1") || HasEquipInventoryMismatchLocked(loaded))
                    {
                        loaded.AppliedMigrations.Add("equip_rck_to_equ_v1");
                        equipOrExpPatched = true;
                    }
                    if (equipOrExpPatched)
                    {
                        SyncEquipOwnershipLocked(loaded);
                    }
                    SyncMemberRolesLocked(loaded);
                    var questCountBefore = loaded.Quests.Count;
                    if (ReconcileQuestsAndDegreesLocked(loaded).Count > 0 || loaded.Quests.Count != questCountBefore)
                    {
                        questBackfilled = true;
                    }
                    if (loaded.Stats.TotalKillCount < loaded.Stats.BattleWinCount)
                    {
                        loaded.Stats.TotalKillCount = loaded.Stats.BattleWinCount;
                        questBackfilled = true;
                    }
                    if (EnsureTreasureSlotsLocked(loaded))
                    {
                        questBackfilled = true;
                    }
                    if (EnsureDailyMissionCurrentLocked(loaded))
                    {
                        questBackfilled = true;
                    }
                    if (presentPatched || gatePatched || missingRole || equipOrExpPatched || questBackfilled)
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
        SyncInventoryCounts(state.Inventory, state);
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

    public (PartyInfoData Party, InventoryListData Inventory, WealthListData Wealth, UnlockGateListData Gates, UnlockAreaListData Areas, AlchemyUserInfoData Alchemy, PresentListData Presents, QuestSummaryData Quests)
        GetHomeSnapshot(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var countBefore = s.Quests.Count;
            var presentFixed = NormalizePresentsLocked(s);
            if (ReconcileQuestsAndDegreesLocked(s).Count > 0 || s.Quests.Count != countBefore || presentFixed) SaveLocked(acc.Id, s);
            return (
                BuildLocalizedParty(s.Party),
                s.Inventory,
                s.Wealth,
                BuildLocalizedGates(s.Gates),
                s.Areas,
                s.Alchemy,
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                BuildLocalizedQuestSummary(s.Quests)
            );
        }
    }

    private int GetHighestClearedMainChapterLocked(PlayerGameState s)
    {
        var catalog = GetMasterQuestCatalog();
        return catalog.AllQuests
            .Where(q => q.Categ == (int)AoQuestCategory.Main && !q.Invisible && q.Chapter > 0)
            .GroupBy(q => q.Chapter)
            .Where(grp => grp.All(q => s.ClearedQuestDfs.Contains(q.Df)))
            .Select(grp => grp.Key)
            .DefaultIfEmpty(0)
            .Max();
    }

    public (PartyInfoData Party, InventoryListData Inventory, WealthListData Wealth, UnlockGateListData Gates, UnlockAreaListData Areas, AlchemyUserInfoData Alchemy, PresentListData Presents, QuestSummaryData Quests, int MovedMaterialCount, LoginBonusResponseData LoginBonus, DegreeInfoData EquippedTitle)
        EnterHome(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var countBefore = s.Quests.Count;
            var presentFixed = NormalizePresentsLocked(s);
            var changed = ReconcileQuestsAndDegreesLocked(s).Count > 0 || s.Quests.Count != countBefore || presentFixed;

            var (loginBonus, lbAwarded) = EvaluateLoginBonusLocked(acc, s);
            if (lbAwarded) changed = true;

            var movedCount = 0;
            var returningFromField = _playerCurrentArea.TryRemove(acc.Id, out var prevArea) && prevArea > 0 && prevArea != 99;
            var returningFromDungeon = _activeDungeon.TryRemove(acc.Id, out _);
            var minCh = Config.Global.ContainerAutoMoveMinChapter;
            if ((returningFromField || returningFromDungeon) && minCh >= 0 && GetHighestClearedMainChapterLocked(s) >= minCh)
            {
                s.Inventory.RCK ??= [];
                s.Inventory.CON ??= [];
                var conCap = GetEffectiveContainerSize(s);
                for (var i = 0; i < s.Inventory.RCK.Count && s.Inventory.CON.Count < conCap;)
                {
                    var it = s.Inventory.RCK[i];
                    if (it.CATEG == (int)AoItemCategory.Material && it.HLD == 0 && it.EC == 0)
                    {
                        s.Inventory.RCK.RemoveAt(i);
                        it.PLC = (int)AoInventoryPlace.Container;
                        it.NEW = 0;
                        s.Inventory.CON.Add(it);
                        movedCount++;
                        continue;
                    }
                    i++;
                }
                if (movedCount > 0)
                {
                    SyncInventoryCounts(s.Inventory, s);
                    changed = true;
                }
            }

            if (changed) SaveLocked(acc.Id, s);
            return (
                BuildLocalizedParty(s.Party),
                s.Inventory,
                s.Wealth,
                BuildLocalizedGates(s.Gates),
                s.Areas,
                s.Alchemy,
                new PresentListData { CNT = s.Presents.Count, LIST = s.Presents },
                BuildLocalizedQuestSummary(s.Quests),
                movedCount,
                loginBonus,
                s.EquippedTitle ?? new DegreeInfoData { DF = 1, STP = 1 }
            );
        }
    }

    public PartyInfoData GetParty(PlayerAccount acc)
    {
        lock (_lock) return BuildLocalizedParty(GetOrLoadLocked(acc).Party);
    }

    public CharaDetailExactData GetCharaDetail(PlayerAccount acc, int charaDf)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var targetDf = charaDf > 0 ? charaDf : 1;
            var mmb = s.Party.MMB?.FirstOrDefault(m => m.DF == targetDf) ?? s.Party.MMB![0];
            return ToCharaDetailExact(s, mmb);
        }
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
            if (NormalizePresentsLocked(s)) SaveLocked(acc.Id, s);
            return new PresentListData { CNT = s.Presents.Count, LIST = s.Presents };
        }
    }

    public QuestSummaryData GetQuestSummary(PlayerAccount acc)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var countBefore = s.Quests.Count;
            if (ReconcileQuestsAndDegreesLocked(s).Count > 0 || s.Quests.Count != countBefore) SaveLocked(acc.Id, s);
            return BuildLocalizedQuestSummary(s.Quests);
        }
    }

    public QuestDetailData GetQuest(PlayerAccount acc, int df)
    {
        lock (_lock)
        {
            var s = GetOrLoadLocked(acc);
            var existing = s.Quests.FirstOrDefault(q => q.DF == df);
            if (existing is not null) return BuildLocalizedQuest(existing);
            var catalog = GetMasterQuestCatalog();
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

    private (HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind, Dictionary<int, EnemyMasterData> ByDf)
        GetEnemyLookup()
    {
        lock (_masterLock)
        {
            return _enemyLookupCache ??= LoadEnemyLookup();
        }
    }

    private (HashSet<int> ValidDfs, Dictionary<(int Kind, int Category), int> ByKindCat, Dictionary<int, int> ByKind, Dictionary<int, EnemyMasterData> ByDf)
        LoadEnemyLookup()
    {
        var valid = new HashSet<int>();
        var byKc = new Dictionary<(int Kind, int Category), int>();
        var byKind = new Dictionary<int, int>();
        var byDf = new Dictionary<int, EnemyMasterData>();
        var path = MasterFile("enemy.json");

        if (File.Exists(path))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.TryGetProperty("m_vList", out var list))
            {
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
            }
        }

        foreach (var ov in Config.EnemyOverrides.Values)
        {
            if (!byDf.TryGetValue(ov.EnemyDf, out var em)) continue;
            var newSpec = new Dictionary<string, FormulaCurve>(em.Spec, StringComparer.Ordinal);
            foreach (var (stat, (bVal, mVal)) in ov.StatOverrides)
            {
                var prev = newSpec.TryGetValue(stat, out var existing) ? existing : new FormulaCurve(1.0, 0.0, 60.0, 0.0);
                newSpec[stat] = prev with { B = bVal ?? prev.B, M = mVal ?? prev.M };
            }
            byDf[ov.EnemyDf] = em with
            {
                IsBoss = ov.IsBoss.HasValue ? ov.IsBoss.Value != 0 : em.IsBoss,
                Desc = ov.Desc ?? em.Desc,
                Spec = newSpec
            };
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
