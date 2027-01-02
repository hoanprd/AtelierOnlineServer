using AOOfflineServer.Core.Paths;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AOOfflineServer.Config;

/// <summary>
/// Thread-safe singleton configuration store backed by CSV tables under config/table/ and
/// master overrides under config/master_override/. Automatically compiles parsed config to
/// config/compiled/game_config.json (and can boot directly from that JSON if CSVs are absent).
/// Supports startup import, atomic hot-reload via FileSystemWatcher on file save (500ms debounce),
/// and manual /admin/reload-config.
/// </summary>
public sealed class GameConfigStore : IGameConfigProvider, IDisposable
{
    public static readonly JsonSerializerOptions CompiledJsonOptions = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _reloadLock = new();
    private volatile GameConfigSnapshot _current;
    private FileSystemWatcher? _watcher;
    private System.Threading.Timer? _debounceTimer;
    private int _reloadCount;
    private bool _disposed;

    public string ConfigDir { get; }
    public string TableDir => Path.Combine(ConfigDir, "table");
    public string MasterOverrideDir => Path.Combine(ConfigDir, "master_override");
    public string CompiledJsonPath => Path.Combine(ConfigDir, "compiled", "game_config.json");
    public bool AutoReloadEnabled { get; }
    public GameConfigSnapshot Current => _current;
    public DateTime LastLoadedUtc { get; private set; }
    public int ReloadCount => Volatile.Read(ref _reloadCount);
    public string? LastError { get; private set; }
    public IReadOnlyList<string> LastWarnings { get; private set; } = [];

    public event Action? OnReloaded;

    public static string ResolveConfigDir(string? configured) =>
        AoPathResolver.ResolveRepoOrEnvPath(configured, "AO_CONFIG_DIR", "config");

    public GameConfigStore(string configDir, bool autoReload = true)
    {
        ConfigDir = Path.GetFullPath(configDir);
        AutoReloadEnabled = autoReload;
        _current = LoadSnapshotStrict(out var warnings);
        LastWarnings = warnings;
        LastLoadedUtc = DateTime.UtcNow;
        _reloadCount = 1;

        if (autoReload && Directory.Exists(ConfigDir))
        {
            SetupWatcher();
        }
    }

    private void SetupWatcher()
    {
        _debounceTimer = new System.Threading.Timer(_ =>
        {
            if (_disposed) return;
            var res = Reload();
            if (res.Ok)
            {
                Console.WriteLine($"[CONFIG AUTO-RELOAD] #{res.ReloadCount} OK ({res.TableCount} tables, warnings={res.Warnings.Count})");
            }
            else
            {
                Console.WriteLine($"[CONFIG AUTO-RELOAD ERR] Keeping previous snapshot: {res.Error}");
            }
        }, null, Timeout.Infinite, Timeout.Infinite);

        _watcher = new FileSystemWatcher(ConfigDir, "*.csv")
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.Size,
            EnableRaisingEvents = true
        };

        var backupsDirWithSep = Path.GetFullPath(Path.Combine(ConfigDir, "backups"))
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        void Trigger(object sender, FileSystemEventArgs e)
        {
            if (_disposed) return;
            var full = Path.GetFullPath(e.FullPath);
            if (full.StartsWith(backupsDirWithSep, StringComparison.OrdinalIgnoreCase)) return;
            var name = Path.GetFileName(full);
            if (name.StartsWith("~$", StringComparison.Ordinal)
                || name.EndsWith(".gm.tmp", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith("Reference.csv", StringComparison.OrdinalIgnoreCase)) return;
            _debounceTimer?.Change(500, Timeout.Infinite);
        }

        _watcher.Changed += Trigger;
        _watcher.Created += Trigger;
        _watcher.Deleted += Trigger;
        _watcher.Renamed += (s, e) => Trigger(s, e);
    }

    public ConfigReloadResult Reload()
    {
        lock (_reloadLock)
        {
            Exception? lastEx = null;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    var next = LoadSnapshotStrict(out var warnings);
                    _current = next;
                    LastLoadedUtc = DateTime.UtcNow;
                    LastError = null;
                    LastWarnings = warnings;
                    var count = Interlocked.Increment(ref _reloadCount);
                    try
                    {
                        OnReloaded?.Invoke();
                    }
                    catch (Exception cbEx)
                    {
                        Console.WriteLine($"[CONFIG] Reload listener warning: {cbEx.Message}");
                    }
                    return new ConfigReloadResult(true, count, LastLoadedUtc, next.LoadedTableCount, warnings, null);
                }
                catch (IOException ioEx) when (attempt < 2)
                {
                    lastEx = ioEx;
                    Thread.Sleep(150);
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    break;
                }
            }

            LastError = lastEx?.Message ?? "Unknown config reload error";
            return new ConfigReloadResult(false, ReloadCount, LastLoadedUtc, _current.LoadedTableCount, LastWarnings, LastError);
        }
    }

    private string TablePath(string fileName) => Path.Combine(TableDir, fileName);
    private string OverridePath(string fileName) => Path.Combine(MasterOverrideDir, fileName);

    private GameConfigSnapshot LoadSnapshotStrict(out List<string> warnings)
    {
        warnings = [];
        var hasCsvTables = File.Exists(TablePath("GlobalConfig.csv"));

        if (!hasCsvTables)
        {
            if (!File.Exists(CompiledJsonPath))
            {
                throw new FileNotFoundException(
                    $"Neither CSV tables ({TablePath("GlobalConfig.csv")}) nor compiled JSON ({CompiledJsonPath}) exist.");
            }
            var jsonText = File.ReadAllText(CompiledJsonPath, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<GameConfigSnapshot>(jsonText, CompiledJsonOptions)
                ?? throw new FormatException($"Failed to deserialize {CompiledJsonPath}.");
            warnings.Add($"Loaded from compiled JSON ({Path.GetFileName(CompiledJsonPath)}); CSV table directory absent.");
            return parsed;
        }

        var tables = 0;
        var global = LoadGlobalConfig(TablePath("GlobalConfig.csv"), ref tables);
        var expTable = LoadExpTable(TablePath("ExpTable.csv"), ref tables);
        var gatherDrops = LoadGatherDropPools(TablePath("GatherDropPool.csv"), ref tables);
        var gatherTools = LoadGatherToolRules(TablePath("GatherToolRule.csv"), ref tables);
        var qualityRules = LoadDropQualityRules(TablePath("DropQualityRule.csv"), ref tables);
        var traitPools = LoadItemTraitPools(TablePath("ItemTraitPool.csv"), ref tables);
        var gimmickDrops = LoadGimmickDropPools(TablePath("GimmickDropPool.csv"), ref tables);
        var enemyDrops = LoadEnemyDropPools(TablePath("EnemyDropPool.csv"), ref tables);
        var enemyZones = LoadFieldEnemyZones(TablePath("FieldEnemyZone.csv"), ref tables);
        var starterInv = LoadStarterInventory(TablePath("StarterInventory.csv"), ref tables);
        var starterWealth = LoadStarterWealth(TablePath("StarterWealth.csv"), ref tables);
        var starterRecipes = LoadStarterRecipes(TablePath("StarterRecipe.csv"), ref tables);
        var companions = LoadCompanions(TablePath("CompanionJoin.csv"), ref tables);
        var charaStarterWeapons = LoadCharaStarterWeapons(TablePath("CharaStarterWeapon.csv"), ref tables);
        var quests = LoadQuests(TablePath("QuestConfig.csv"), ref tables);
        var presents = LoadPresents(TablePath("PresentTemplate.csv"), ref tables);
        var shopCats = LoadShopCategories(TablePath("ShopCategory.csv"), ref tables);
        var shopCatalog = LoadShopCatalog(TablePath("ShopCatalog.csv"), ref tables);
        var gachaBanners = LoadGachaBanners(TablePath("GachaBanner.csv"), ref tables);
        var gachaPools = LoadGachaPools(TablePath("GachaPool.csv"), ref tables);
        var dungeons = LoadDungeons(TablePath("DungeonConfig.csv"), ref tables);
        var questPolicy = LoadQuestChapterPolicy(TablePath("QuestChapterPolicy.csv"), ref tables);
        var degreeRules = LoadDegreeMissionRules(TablePath("DegreeMissionRules.csv"), ref tables);
        var commissionPool = LoadCommissionPool(TablePath("CommissionPool.csv"), ref tables);
        var questEnemySpawns = LoadQuestEnemySpawns(TablePath("QuestEnemySpawn.csv"), ref tables);
        var sideQuestPrereqs = LoadSideQuestPrerequisites(TablePath("SideQuestPrerequisite.csv"), ref tables);
        var charGrowth = LoadCharacterGrowthConfig(TablePath("CharacterGrowthConfig.csv"), ref tables);
        var dailyMissions = LoadDailyMissionCatalog(TablePath("DailyMissionCatalog.csv"), ref tables);
        var treasureHunts = LoadTreasureHuntCatalog(TablePath("TreasureHuntCatalog.csv"), ref tables);
        var equipQualityTiers = LoadEquipQualityTiers(TablePath("EquipQualityTier.csv"), ref tables);
        var equipEnhanceFeeds = LoadEquipEnhanceFeeds(TablePath("EquipEnhanceFeed.csv"), ref tables);
        var loginBonusCatalog = LoadLoginBonus(TablePath("LoginBonus.csv"), ref tables);
        var fairyPickConfigs = LoadFairyPickConfigs(TablePath("FairyPickConfig.csv"), ref tables);
        var restoreRules = LoadRestoreRules(TablePath("RestoreRule.csv"), ref tables);
        var villages = LoadVillages(TablePath("VillageConfig.csv"), ref tables);
        var dungeonFloorRules = LoadDungeonFloorRules(TablePath("DungeonFloorRule.csv"), ref tables);
        var dungeonAnchorAliases = LoadDungeonAnchorAliases(TablePath("DungeonAnchorAlias.csv"), ref tables);
        var questBonusRewards = LoadQuestBonusRewards(TablePath("QuestBonusReward.csv"), ref tables);
        var areaUnlockRules = LoadAreaUnlockRules(TablePath("AreaUnlockRule.csv"), ref tables);
        var spotWeatherRules = LoadSpotWeatherRules(TablePath("SpotWeatherRule.csv"), ref tables);
        var eventSchedules = LoadEventSchedules(TablePath("EventSchedule.csv"), ref tables);
        var adventSeasons = LoadAdventSeasons(TablePath("AdventSeason.csv"), ref tables);
        var rankingRewards = LoadRankingRewards(TablePath("RankingReward.csv"), ref tables);

        if (expTable.Count < 10)
        {
            throw new FormatException($"[ExpTable.csv] Expected at least 10 level rows, got {expTable.Count}.");
        }
        if (gatherDrops.Count == 0) warnings.Add("GatherDropPool.csv has 0 active rows.");
        if (shopCatalog.Count == 0) warnings.Add("ShopCatalog.csv has 0 active rows.");

        var enemyOv = LoadEnemyOverrides(OverridePath("MasterOverride_Enemy.csv"), ref tables);
        var itemOv = LoadItemOverrides(OverridePath("MasterOverride_Item.csv"), ref tables);
        var skillOv = LoadSkillOverrides(OverridePath("MasterOverride_Skill.csv"), ref tables);
        var questOv = LoadQuestOverrides(OverridePath("MasterOverride_Quest.csv"), ref tables);
        var areaOv = LoadAreaDetailOverrides(OverridePath("MasterOverride_AreaDetail.csv"), ref tables);
        var spawnOv = LoadSpawnListOverrides(OverridePath("MasterOverride_SpawnList.csv"), ref tables);

        var snapshot = new GameConfigSnapshot
        {
            Global = global,
            ExpTable = expTable,
            GatherDropPools = gatherDrops,
            GatherToolRules = gatherTools,
            DropQualityRules = qualityRules,
            ItemTraitPools = traitPools,
            GimmickDropPools = gimmickDrops,
            EnemyDropPools = enemyDrops,
            FieldEnemyZones = enemyZones,
            StarterInventory = starterInv,
            StarterWealth = starterWealth,
            StarterRecipes = starterRecipes,
            CompanionJoins = companions,
            CharaStarterWeapons = charaStarterWeapons,
            Quests = quests,
            Presents = presents,
            ShopCategories = shopCats,
            ShopCatalog = shopCatalog,
            GachaBanners = gachaBanners,
            GachaPools = gachaPools,
            Dungeons = dungeons,
            QuestChapterPolicy = questPolicy,
            CharacterGrowth = charGrowth,
            DegreeMissionRules = degreeRules,
            CommissionPool = commissionPool,
            QuestEnemySpawns = questEnemySpawns,
            SideQuestPrerequisites = sideQuestPrereqs,
            DailyMissionCatalog = dailyMissions,
            TreasureHuntCatalog = treasureHunts,
            EquipQualityTiers = equipQualityTiers,
            EquipEnhanceFeeds = equipEnhanceFeeds,
            LoginBonusCatalog = loginBonusCatalog,
            FairyPickConfigs = fairyPickConfigs,
            RestoreRules = restoreRules,
            Villages = villages,
            DungeonFloorRules = dungeonFloorRules,
            DungeonAnchorAliases = dungeonAnchorAliases,
            QuestBonusRewards = questBonusRewards,
            AreaUnlockRules = areaUnlockRules,
            SpotWeatherRules = spotWeatherRules,
            EventSchedules = eventSchedules,
            AdventSeasons = adventSeasons,
            RankingRewards = rankingRewards,
            EnemyOverrides = enemyOv,
            ItemOverrides = itemOv,
            SkillOverrides = skillOv,
            QuestOverrides = questOv,
            AreaDetailOverrides = areaOv,
            SpawnListOverrides = spawnOv,
            LoadedTableCount = tables,
            SourceMode = "CSV"
        };

        TryWriteCompiledJson(snapshot, warnings);
        return snapshot;
    }

    private void TryWriteCompiledJson(GameConfigSnapshot snapshot, List<string> warnings)
    {
        try
        {
            var dir = Path.GetDirectoryName(CompiledJsonPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var jsonSnap = new GameConfigSnapshot
            {
                Global = snapshot.Global,
                ExpTable = snapshot.ExpTable,
                GatherDropPools = snapshot.GatherDropPools,
                GatherToolRules = snapshot.GatherToolRules,
                DropQualityRules = snapshot.DropQualityRules,
                ItemTraitPools = snapshot.ItemTraitPools,
                GimmickDropPools = snapshot.GimmickDropPools,
                EnemyDropPools = snapshot.EnemyDropPools,
                FieldEnemyZones = snapshot.FieldEnemyZones,
                StarterInventory = snapshot.StarterInventory,
                StarterWealth = snapshot.StarterWealth,
                StarterRecipes = snapshot.StarterRecipes,
                CompanionJoins = snapshot.CompanionJoins,
                CharaStarterWeapons = snapshot.CharaStarterWeapons,
                Quests = snapshot.Quests,
                Presents = snapshot.Presents,
                ShopCategories = snapshot.ShopCategories,
                ShopCatalog = snapshot.ShopCatalog,
                GachaBanners = snapshot.GachaBanners,
                GachaPools = snapshot.GachaPools,
                Dungeons = snapshot.Dungeons,
                QuestChapterPolicy = snapshot.QuestChapterPolicy,
                CharacterGrowth = snapshot.CharacterGrowth,
                DegreeMissionRules = snapshot.DegreeMissionRules,
                CommissionPool = snapshot.CommissionPool,
                QuestEnemySpawns = snapshot.QuestEnemySpawns,
                SideQuestPrerequisites = snapshot.SideQuestPrerequisites,
                DailyMissionCatalog = snapshot.DailyMissionCatalog,
                TreasureHuntCatalog = snapshot.TreasureHuntCatalog,
                EquipQualityTiers = snapshot.EquipQualityTiers,
                EquipEnhanceFeeds = snapshot.EquipEnhanceFeeds,
                LoginBonusCatalog = snapshot.LoginBonusCatalog,
                FairyPickConfigs = snapshot.FairyPickConfigs,
                RestoreRules = snapshot.RestoreRules,
                Villages = snapshot.Villages,
                DungeonFloorRules = snapshot.DungeonFloorRules,
                DungeonAnchorAliases = snapshot.DungeonAnchorAliases,
                QuestBonusRewards = snapshot.QuestBonusRewards,
                AreaUnlockRules = snapshot.AreaUnlockRules,
                SpotWeatherRules = snapshot.SpotWeatherRules,
                EventSchedules = snapshot.EventSchedules,
                AdventSeasons = snapshot.AdventSeasons,
                RankingRewards = snapshot.RankingRewards,
                EnemyOverrides = snapshot.EnemyOverrides,
                ItemOverrides = snapshot.ItemOverrides,
                SkillOverrides = snapshot.SkillOverrides,
                QuestOverrides = snapshot.QuestOverrides,
                AreaDetailOverrides = snapshot.AreaDetailOverrides,
                SpawnListOverrides = snapshot.SpawnListOverrides,
                LoadedTableCount = snapshot.LoadedTableCount,
                SourceMode = "CompiledJSON"
            };
            var tmpPath = CompiledJsonPath + ".tmp";
            var json = JsonSerializer.Serialize(jsonSnap, CompiledJsonOptions);
            File.WriteAllText(tmpPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmpPath, CompiledJsonPath, overwrite: true);
        }
        catch (Exception ex)
        {
            warnings.Add($"Could not write {CompiledJsonPath}: {ex.Message}");
        }
    }

    private static GlobalConfigValues LoadGlobalConfig(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in tbl.Rows)
        {
            var key = row.GetString("Name");
            if (string.IsNullOrEmpty(key)) continue;
            map[key] = row.GetString("Value");
        }

        int Int(string k, int def) => map.TryGetValue(k, out var s) && !string.IsNullOrEmpty(s)
            ? int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : throw new FormatException($"[GlobalConfig.csv] '{k}': expected int, got '{s}'.")
            : def;
        double Dbl(string k, double def) => map.TryGetValue(k, out var s) && !string.IsNullOrEmpty(s)
            ? double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : throw new FormatException($"[GlobalConfig.csv] '{k}': expected double, got '{s}'.")
            : def;
        string Str(string k, string def) => map.TryGetValue(k, out var s) && !string.IsNullOrEmpty(s) ? s : def;
        bool Bool(string k, bool def)
        {
            if (!map.TryGetValue(k, out var s) || string.IsNullOrEmpty(s)) return def;
            if (s is "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase) || s.Equals("yes", StringComparison.OrdinalIgnoreCase)) return true;
            if (s is "0" || s.Equals("false", StringComparison.OrdinalIgnoreCase) || s.Equals("no", StringComparison.OrdinalIgnoreCase)) return false;
            throw new FormatException($"[GlobalConfig.csv] '{k}': expected bool (0/1/true/false), got '{s}'.");
        }
        TEnum EnumVal<TEnum>(string k, TEnum def) where TEnum : struct, Enum
        {
            if (!map.TryGetValue(k, out var s) || string.IsNullOrEmpty(s)) return def;
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var iv))
            {
                var obj = Enum.ToObject(typeof(TEnum), iv);
                if (Enum.IsDefined(typeof(TEnum), obj)) return (TEnum)obj;
            }
            if (Enum.TryParse<TEnum>(s, ignoreCase: true, out var parsed) && Enum.IsDefined(typeof(TEnum), parsed)) return parsed;
            throw new FormatException($"[GlobalConfig.csv] '{k}': invalid {typeof(TEnum).Name} '{s}'.");
        }
        int[] IntArr(string k, int[] def)
        {
            if (!map.TryGetValue(k, out var s) || string.IsNullOrEmpty(s)) return def;
            return s.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                    ? v
                    : throw new FormatException($"[GlobalConfig.csv] '{k}': bad int '{x}' in '{s}'."))
                .ToArray();
        }
        (int, int)[] Pairs(string k, (int, int)[] def)
        {
            if (!map.TryGetValue(k, out var s) || string.IsNullOrEmpty(s)) return def;
            return s.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(tok =>
                {
                    var p = tok.Split('=');
                    if (p.Length != 2
                        || !int.TryParse(p[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a)
                        || !int.TryParse(p[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var b))
                    {
                        throw new FormatException($"[GlobalConfig.csv] '{k}': bad pair '{tok}'.");
                    }
                    return (a, b);
                }).ToArray();
        }

        var d = new GlobalConfigValues();
        return new GlobalConfigValues
        {
            ForceTutorialDfs = IntArr("ForceTutorialDfs", d.ForceTutorialDfs),
            DefaultHeroName = Str("DefaultHeroName", d.DefaultHeroName),
            DefaultHeroIcon = Str("DefaultHeroIcon", d.DefaultHeroIcon),
            DefaultHeroDesc = Str("DefaultHeroDesc", d.DefaultHeroDesc),
            DefaultHeroLvCap = Int("DefaultHeroLvCap", d.DefaultHeroLvCap),
            DefaultHeroGrade = Int("DefaultHeroGrade", d.DefaultHeroGrade),
            DefaultHeroWeaponDf = Int("DefaultHeroWeaponDF", d.DefaultHeroWeaponDf),
            DefaultHeroBodyDf = Int("DefaultHeroBodyDF", d.DefaultHeroBodyDf),

            HomeLvLimitMin = Int("HomeLvLimitMin", d.HomeLvLimitMin),
            HomeLvLimitMax = Int("HomeLvLimitMax", d.HomeLvLimitMax),
            HomeExpCoefG = Dbl("HomeExpCoefG", d.HomeExpCoefG),
            HomeExpCoefM = Int("HomeExpCoefM", d.HomeExpCoefM),
            HomeExpCoefR = Int("HomeExpCoefR", d.HomeExpCoefR),
            HomeExpCoefB = Int("HomeExpCoefB", d.HomeExpCoefB),

            ContainerSize = Int("ContainerSize", d.ContainerSize),
            RucksackSize = Int("RucksackSize", d.RucksackSize),
            RuckExpandStep = Int("RuckExpandStep", d.RuckExpandStep),
            RuckExpandCostCole = Int("RuckExpandCostCole", d.RuckExpandCostCole),
            RuckExpandMaxCount = Int("RuckExpandMaxCount", d.RuckExpandMaxCount),
            ContainerExpandStep = Int("ContainerExpandStep", d.ContainerExpandStep),
            ContainerExpandCostCole = Int("ContainerExpandCostCole", d.ContainerExpandCostCole),
            ContainerExpandMaxCount = Int("ContainerExpandMaxCount", d.ContainerExpandMaxCount),
            ContainerAutoMoveMinChapter = Int("ContainerAutoMoveMinChapter", d.ContainerAutoMoveMinChapter),
            AllowDeliverFromContainerAtHome = Bool("AllowDeliverFromContainerAtHome", d.AllowDeliverFromContainerAtHome),
            RetroactiveGetQuestCheck = Bool("RetroactiveGetQuestCheck", d.RetroactiveGetQuestCheck),
            QuestBossOverlapHideRadius = Math.Max(0.0, Dbl("QuestBossOverlapHideRadius", d.QuestBossOverlapHideRadius)),
            ManualItemSlotLimit = Int("ManualItemSlotLimit", d.ManualItemSlotLimit),
            EquipFavMax = Int("EquipFavMax", d.EquipFavMax),
            SubEquipBaseSlots = Int("SubEquipBaseSlots", d.SubEquipBaseSlots),
            SubEquipBaseGrade = Int("SubEquipBaseGrade", d.SubEquipBaseGrade),
            DefaultQualityLimit = Int("DefaultQualityLimit", d.DefaultQualityLimit),
            DefaultEquipLvCap = Int("DefaultEquipLvCap", d.DefaultEquipLvCap),
            MaxFriends = Int("MaxFriends", d.MaxFriends),
            MaxIgnore = Int("MaxIgnore", d.MaxIgnore),
            MaxRecent = Int("MaxRecent", d.MaxRecent),
            DisposeColePerItem = Int("DisposeColePerItem", d.DisposeColePerItem),

            InitAlchemyLv = Int("InitAlchemyLv", d.InitAlchemyLv),
            InitAlchemyExn = Int("InitAlchemyExn", d.InitAlchemyExn),
            AlchemyExpPerCraft = Int("AlchemyExpPerCraft", d.AlchemyExpPerCraft),
            AlchemyNextExpMultiplier = Int("AlchemyNextExpMultiplier", d.AlchemyNextExpMultiplier),
            AlchemyDefaultQty = Int("AlchemyDefaultQty", d.AlchemyDefaultQty),
            AlchemyDefaultConfirmSkill = Int("AlchemyDefaultConfirmSkill", d.AlchemyDefaultConfirmSkill),
            RecipeUnlockMode = EnumVal("RecipeUnlockMode", d.RecipeUnlockMode),
            AlchemySpoonMultiplier = Int("AlchemySpoonMultiplier", d.AlchemySpoonMultiplier),
            AlchemyMaxQuality = Int("AlchemyMaxQuality", d.AlchemyMaxQuality),
            AlchemyUseMasterExp = Bool("AlchemyUseMasterExp", d.AlchemyUseMasterExp),
            AlchemyUseMasterEtherCost = Bool("AlchemyUseMasterEtherCost", d.AlchemyUseMasterEtherCost),
            AlchemyGreatSuccessRate = Int("AlchemyGreatSuccessRate", d.AlchemyGreatSuccessRate),
            AlchemyGreatSuccessBonusLe59 = Int("AlchemyGreatSuccessBonusLe59", d.AlchemyGreatSuccessBonusLe59),
            AlchemyGreatSuccessBonusLe79 = Int("AlchemyGreatSuccessBonusLe79", d.AlchemyGreatSuccessBonusLe79),
            AlchemyGreatSuccessBonusGe80 = Int("AlchemyGreatSuccessBonusGe80", d.AlchemyGreatSuccessBonusGe80),
            AlchemyEnableTraitRankUp = Bool("AlchemyEnableTraitRankUp", d.AlchemyEnableTraitRankUp),
            AlchemyRankUp3MatMinLv = Int("AlchemyRankUp3MatMinLv", d.AlchemyRankUp3MatMinLv),
            AlchemyEnableTraitCombo = Bool("AlchemyEnableTraitCombo", d.AlchemyEnableTraitCombo),

            ForgeMag = Dbl("ForgeMag", d.ForgeMag),
            ForgeExpPerMaterial = Int("ForgeExpPerMaterial", d.ForgeExpPerMaterial),
            ForgeDefaultLvCap = Int("ForgeDefaultLvCap", d.ForgeDefaultLvCap),
            ForgeMaxLv = Int("ForgeMaxLv", d.ForgeMaxLv),
            ForgeColeCost = Int("ForgeColeCost", d.ForgeColeCost),
            ForgeQualityStep = Int("ForgeQualityStep", d.ForgeQualityStep),
            ForgeQualityExpStep = Int("ForgeQualityExpStep", d.ForgeQualityExpStep),
            ForgeExpCoefG = Dbl("ForgeExpCoefG", d.ForgeExpCoefG),
            ForgeExpCoefM = Int("ForgeExpCoefM", d.ForgeExpCoefM),
            ForgeExpCoefR = Int("ForgeExpCoefR", d.ForgeExpCoefR),
            ForgeExpCoefB = Int("ForgeExpCoefB", d.ForgeExpCoefB),
            QualityExpCoefG = Dbl("QualityExpCoefG", d.QualityExpCoefG),
            QualityExpCoefM = Int("QualityExpCoefM", d.QualityExpCoefM),
            QualityExpCoefR = Int("QualityExpCoefR", d.QualityExpCoefR),
            QualityExpCoefB = Int("QualityExpCoefB", d.QualityExpCoefB),
            ForgeEtherPerFeedLv = Int("ForgeEtherPerFeedLv", d.ForgeEtherPerFeedLv),
            RespireEtherDivisor = Int("RespireEtherDivisor", d.RespireEtherDivisor),
            RespireEtherBase = Int("RespireEtherBase", d.RespireEtherBase),
            OverwriteColeCost = Int("OverwriteColeCost", d.OverwriteColeCost),
            OverwriteSpoonMultiplier = Int("OverwriteSpoonMultiplier", d.OverwriteSpoonMultiplier),
            OverwriteEtherBase = Int("OverwriteEtherBase", d.OverwriteEtherBase),
            OverwriteEtherPerPoint = Int("OverwriteEtherPerPoint", d.OverwriteEtherPerPoint),
            OverwriteEnabledTraits = IntArr("OverwriteEnabledTraits", d.OverwriteEnabledTraits),
            LimitFloodCost = Int("LimitFloodCost", d.LimitFloodCost),
            LimitFloodTargetQualityLimit = Int("LimitFloodTargetQualityLimit", d.LimitFloodTargetQualityLimit),
            LimitFloodMinQty = Int("LimitFloodMinQty", d.LimitFloodMinQty),
            LimitFloodMinLv = Int("LimitFloodMinLv", d.LimitFloodMinLv),
            LimitFloodMinEquipCharaLv = Int("LimitFloodMinEquipCharaLv", d.LimitFloodMinEquipCharaLv),

            FairyPowderBonusLe79 = Int("FairyPowderBonusLe79", d.FairyPowderBonusLe79),
            FairyPowderBonusLe89 = Int("FairyPowderBonusLe89", d.FairyPowderBonusLe89),
            FairyPowderBonusLe99 = Int("FairyPowderBonusLe99", d.FairyPowderBonusLe99),
            FairyToolExtraDropCount = Int("FairyToolExtraDropCount", d.FairyToolExtraDropCount),
            GatherDropCountWeights = Pairs("GatherDropCountWeights", d.GatherDropCountWeights),
            GatherTraitChanceNone = Int("GatherTraitChanceNone", d.GatherTraitChanceNone),
            GatherTraitChanceOneBuff = Int("GatherTraitChanceOneBuff", d.GatherTraitChanceOneBuff),
            GatherTraitChanceBothBuff = Int("GatherTraitChanceBothBuff", d.GatherTraitChanceBothBuff),
            CarriageDropCount = Int("CarriageDropCount", d.CarriageDropCount),
            CarriageBaseQuality = Int("CarriageBaseQuality", d.CarriageBaseQuality),
            CarriageFixedTraitLv = Int("CarriageFixedTraitLv", d.CarriageFixedTraitLv),

            ChestTierRareRate = Int("ChestTierRareRate", d.ChestTierRareRate),
            ChestTierWoodRate = Int("ChestTierWoodRate", d.ChestTierWoodRate),
            CompanionMixChance = Int("CompanionMixChance", d.CompanionMixChance),
            BattleEtherBase = Int("BattleEtherBase", d.BattleEtherBase),
            BattleEtherPerLv = Int("BattleEtherPerLv", d.BattleEtherPerLv),
            EnemyWoodChestTraitChance = Int("EnemyWoodChestTraitChance", d.EnemyWoodChestTraitChance),
            EnemyWoodChestTraitChancePowder = Int("EnemyWoodChestTraitChancePowder", d.EnemyWoodChestTraitChancePowder),
            EnemyGoldChestTraitChance = Int("EnemyGoldChestTraitChance", d.EnemyGoldChestTraitChance),
            EnemyGoldChestTraitChancePowder = Int("EnemyGoldChestTraitChancePowder", d.EnemyGoldChestTraitChancePowder),
            EnemyWoodChestPowderBonus = Int("EnemyWoodChestPowderBonus", d.EnemyWoodChestPowderBonus),
            EnemyGoldChestPowderBonus = Int("EnemyGoldChestPowderBonus", d.EnemyGoldChestPowderBonus),
            BattleExpUpMaxBonusRate = Dbl("BattleExpUpMaxBonusRate", d.BattleExpUpMaxBonusRate),
            BattleExpUpMinBonus = Int("BattleExpUpMinBonus", d.BattleExpUpMinBonus),
            StealEtherRate = Dbl("StealEtherRate", d.StealEtherRate),
            StealEtherMinAmount = Int("StealEtherMinAmount", d.StealEtherMinAmount),

            TreasureMaxSlots = Int("TreasureMaxSlots", d.TreasureMaxSlots),
            TreasureTimeScale = Dbl("TreasureTimeScale", d.TreasureTimeScale),

            GachaDuplicateCandyCount = Int("GachaDuplicateCandyCount", d.GachaDuplicateCandyCount),
            UnlockGachaEquipRecipeOnKeep = Bool("UnlockGachaEquipRecipeOnKeep", d.UnlockGachaEquipRecipeOnKeep),
            BattleReviveTicketCost = Int("BattleReviveTicketCost", d.BattleReviveTicketCost),
            BattleReviveColeCost = Int("BattleReviveColeCost", d.BattleReviveColeCost),
            FairyPickTicketCost = Int("FairyPickTicketCost", d.FairyPickTicketCost),
            RestoreEtherMultiplier = Dbl("RestoreEtherMultiplier", d.RestoreEtherMultiplier),
            ProfileCommentMaxLength = Int("ProfileCommentMaxLength", d.ProfileCommentMaxLength),
            EventDefaultTimeLimitJst = Str("EventDefaultTimeLimitJst", d.EventDefaultTimeLimitJst),
            EnableHomeEventBanners = Bool("EnableHomeEventBanners", d.EnableHomeEventBanners),
            EnableMiniRanking = Bool("EnableMiniRanking", d.EnableMiniRanking),
            TutorialCompleteQuestDf = Int("TutorialCompleteQuestDf", d.TutorialCompleteQuestDf),
            StarterPuniQuestDf = Int("StarterPuniQuestDf", d.StarterPuniQuestDf),
            ForceSoloEnemyDfs = IntArr("ForceSoloEnemyDfs", d.ForceSoloEnemyDfs),
            FairyPowderItemDf = Int("FairyPowderItemDf", d.FairyPowderItemDf),
            DefaultFallbackRecipeDf = Int("DefaultFallbackRecipeDf", d.DefaultFallbackRecipeDf),
            DefaultFallbackDungeonId = Int("DefaultFallbackDungeonId", d.DefaultFallbackDungeonId),
            DefaultFallbackGatherItemDf = Int("DefaultFallbackGatherItemDf", d.DefaultFallbackGatherItemDf),
            DefaultFallbackBattleDropPool = Pairs("DefaultFallbackBattleDropPool", d.DefaultFallbackBattleDropPool),
            DefaultFallbackGimmickDropPool = Pairs("DefaultFallbackGimmickDropPool", d.DefaultFallbackGimmickDropPool),
            AdventBossAnchorBasePos = Int("AdventBossAnchorBasePos", d.AdventBossAnchorBasePos),
            AdventAreaLegacyEnemyNos = IntArr("AdventAreaLegacyEnemyNos", d.AdventAreaLegacyEnemyNos)
        };
    }

    private static List<ExpTableRow> LoadExpTable(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new ExpTableRow(r.GetInt("LV"), r.GetInt("DeltaExp"), r.GetInt("MinExp"), r.GetInt("MaxExp")))
            .OrderBy(x => x.Lv)
            .ToList();
    }

    private static List<GatherDropRow> LoadGatherDropPools(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new GatherDropRow(
            r.GetInt("AreaID"),
            r.GetInt("SpotKind"),
            r.GetEnum("PoolMode", AoGatherPoolMode.Normal),
            r.GetInt("ItemDF"),
            r.GetInt("Weight", 10),
            r.GetInt("FixedCount", 0),
            r.GetInt("FixedQty", 0),
            r.GetInt("FixedTraitLv", 0))).ToList();
    }

    private static List<GatherToolRuleRow> LoadGatherToolRules(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new GatherToolRuleRow(
            r.GetEnum<AoGatherToolRuleType>("RuleType"),
            r.GetInt("AreaID"),
            r.GetInt("TargetKey"),
            r.GetInt("ToolItemDF"),
            r.GetInt("MinQty"),
            r.GetInt("MaxQty"),
            r.GetInt("Value"),
            r.GetInt("ExtraDropCount"))).ToList();
    }

    private static List<DropQualityRuleRow> LoadDropQualityRules(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new DropQualityRuleRow(
            r.GetString("RuleKey"),
            r.GetInt("TierOrder", 1),
            r.GetInt("Weight", 100),
            r.GetInt("MinQty", 10),
            r.GetInt("MaxQty", 29),
            r.GetInt("TraitChance", 0),
            r.GetInt("Lv1Weight", 0),
            r.GetInt("Lv2Weight", 0),
            r.GetInt("Lv3Weight", 0))).ToList();
    }

    private static List<ItemTraitPoolRow> LoadItemTraitPools(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new ItemTraitPoolRow(
            r.GetEnum("Scope", AoTraitScope.Gather),
            r.GetInt("AreaLvMin", 1),
            r.GetInt("AreaLvMax", 100),
            r.GetInt("ItemDF", 0),
            r.GetInt("TraitFamily", 1001),
            r.GetInt("Weight", 10))).ToList();
    }

    private static List<GimmickDropRow> LoadGimmickDropPools(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new GimmickDropRow(
            r.GetInt("AreaID"),
            r.GetString("PrefabKeyword"),
            r.GetInt("EffectiveSpotKind", 2),
            r.GetWeightedPairs("CountWeights"),
            r.GetInt("ItemDF"),
            r.GetInt("Weight", 10))).ToList();
    }

    private static List<EnemyDropRow> LoadEnemyDropPools(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new EnemyDropRow(
            r.GetInt("AreaID"),
            r.GetInt("EnemyDF"),
            r.GetInt("ItemDF"),
            r.GetInt("Weight", 10),
            r.GetBool("IsRare"),
            r.HasColumn("ForceRareChest") && r.GetBool("ForceRareChest", false))).ToList();
    }

    private static List<FieldEnemyZoneRow> LoadFieldEnemyZones(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new FieldEnemyZoneRow(
            r.GetInt("AreaID"),
            r.GetInt("SpotNoMin"),
            r.GetInt("SpotNoMax"),
            r.GetInt("EnemyDF"),
            r.GetInt("Level"),
            r.GetWeightedPairs("WaveWeights"),
            r.GetBool("ForceSolo"),
            r.GetIntArray("CompanionMixDFs"),
            r.GetString("TimeMask12"),
            r.GetBool("Disabled"),
            r.HasColumn("OverrideEnemyDF") ? r.GetInt("OverrideEnemyDF", 0) : 0,
            r.HasColumn("SpawnChancePct") ? Math.Clamp(r.GetInt("SpawnChancePct", 100), 0, 100) : 100)).ToList();
    }

    private static List<StarterInventoryRow> LoadStarterInventory(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new StarterInventoryRow(
            r.GetEnum("Place", AoInventoryPlace.Rucksack),
            r.GetLong("SlotID"),
            r.GetInt("ItemDF"),
            r.GetEnum("Categ", AoItemCategory.Material),
            r.GetInt("Qty", 50),
            r.GetInt("QtExp", -1),
            r.GetInt("EquipCharaDF", 0),
            r.GetEnum("GenderFilter", AoGender.UnsetOrAll))).ToList();
    }

    private static List<StarterWealthRow> LoadStarterWealth(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new StarterWealthRow(
            r.GetEnum("WealthDF", AoWealthType.Cole),
            r.GetInt("Amount"))).ToList();
    }

    private static List<StarterRecipeRow> LoadStarterRecipes(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new StarterRecipeRow(
            r.GetInt("RecipeDF"),
            r.GetInt("VisibilityLv", 1),
            r.GetBool("UnlockOnStart"))).ToList();
    }

    private static List<CharaStarterWeaponRow> LoadCharaStarterWeapons(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new CharaStarterWeaponRow(
                CharaDf: r.GetInt("CharaDF", 0),
                WeaponGen: r.GetInt("WeaponGen", 0),
                WeaponDf: r.GetInt("WeaponDF", 0),
                InitQty: Math.Max(1, r.GetInt("InitQty", 20)),
                Note: r.HasColumn("Note") ? r.GetString("Note") : string.Empty))
            .Where(x => x.WeaponDf > 0)
            .ToList();
    }

    private static Dictionary<int, CompanionJoinRow> LoadCompanions(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        var dict = new Dictionary<int, CompanionJoinRow>();
        foreach (var r in tbl.Rows)
        {
            var df = r.GetInt("CharaDF");
            dict[df] = new CompanionJoinRow(
                df,
                r.GetString("Name"),
                r.GetString("Icon", "./chara.png"),
                r.GetEnum("Gender", AoGender.Female),
                r.GetString("Desc"),
                r.GetInt("JoinQuestDF"),
                r.GetInt("HeadDF"),
                r.GetInt("WeaponDF"),
                r.GetInt("BodyDF"),
                r.GetInt("AccDF"),
                r.GetInt("HeadVisible"),
                r.GetInt("InitLv", 1),
                r.GetInt("LvCap", 20),
                r.GetInt("Grade", 2),
                r.GetInt("InitQty", 20));
        }
        return dict;
    }

    private static List<QuestConfigRow> LoadQuests(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new QuestConfigRow(
            r.GetInt("QuestDF"),
            r.GetString("Name"),
            r.GetString("Desc"),
            r.GetEnum("Categ", AoQuestCategory.Main),
            r.GetInt("Type", 5001),
            r.GetString("QuestNo", "0"),
            r.GetBool("IsStarter"),
            r.GetEnum("InitSTT", AoQuestState.CanOrder),
            r.GetEnum("InitSTP", AoQuestStep.BeforeOrder),
            r.GetEnum("CondKind", AoQuestCondKind.None),
            r.GetInt("CondTargetDF"),
            r.GetInt("CondBdr", 1),
            r.GetItemTuples("RewardItems"),
            r.GetWealthPairs("RewardWealth"),
            r.GetInt("UnlockQuestDF"),
            r.GetLong("GrantPresentID"),
            r.GetString("TriggerEvent"))).ToList();
    }

    private static List<PresentTemplateRow> LoadPresents(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new PresentTemplateRow(
            r.GetLong("PresentID"),
            r.GetEnum("TriggerKey", AoPresentTrigger.Manual),
            r.GetString("Title"),
            r.GetString("Message"),
            r.GetInt("Icon", 1),
            r.GetString("ExpireDate", "2099-12-31 23:59:59"),
            r.GetItemTuples("Items"),
            r.GetWealthPairs("Wealth"))).ToList();
    }

    private static List<ShopCategoryRow> LoadShopCategories(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new ShopCategoryRow(r.GetInt("No"), r.GetString("Name"))).ToList();
    }

    private static List<ShopCatalogRow> LoadShopCatalog(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r =>
        {
            var itemDf = r.GetInt("ItemDF");
            var rewardWealthDf = r.HasColumn("RewardWealthDF") ? r.GetInt("RewardWealthDF", 0) : 0;
            var rewardWealthCnt = r.HasColumn("RewardWealthCnt") ? r.GetInt("RewardWealthCnt", 0) : 0;
            var rawKind = r.HasColumn("RewardKind") ? r.GetString("RewardKind") : string.Empty;
            var rewardKind = !string.IsNullOrWhiteSpace(rawKind)
                ? r.GetEnum("RewardKind", AoShopRewardKind.Item)
                : (itemDf <= 0 && rewardWealthDf > 0
                    ? AoShopRewardKind.Wealth
                    : (itemDf > 0 && rewardWealthDf > 0 && rewardWealthCnt > 0
                        ? AoShopRewardKind.Pack
                        : AoShopRewardKind.Item));

            return new ShopCatalogRow(
                r.GetInt("ShopDF"),
                r.GetInt("CategNo"),
                itemDf,
                r.GetInt("Icon"),
                r.GetString("Name"),
                r.GetString("Kana"),
                r.GetString("Desc"),
                r.GetInt("Count", 1),
                r.GetInt("Qty", 50),
                r.GetInt("QtExp", -1),
                ParseFlexibleWealthType(r, "PriceWealthDF", AoWealthType.Cole),
                r.GetInt("PriceAmount", 100),
                rewardKind,
                rewardWealthDf,
                rewardWealthCnt,
                r.HasColumn("LimitKind") ? r.GetEnum("LimitKind", AoShopLimitKind.None) : AoShopLimitKind.None,
                r.HasColumn("LimitNum") ? r.GetInt("LimitNum", 0) : 0,
                !r.HasColumn("Enabled") || r.GetBool("Enabled", true),
                r.HasColumn("RequiredEventID") ? r.GetInt("RequiredEventID", 0) : 0);
        }).ToList();
    }

    private static AoWealthType ParseFlexibleWealthType(CsvRow row, string col, AoWealthType fallback)
    {
        var raw = row.GetString(col);
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var iv))
        {
            return (AoWealthType)iv;
        }
        if (Enum.TryParse<AoWealthType>(raw, ignoreCase: true, out var parsed))
        {
            return parsed;
        }
        throw row.FormatErr(col, $"Expected AoWealthType int or name, got '{raw}'.");
    }

    private static GachaSellOptionRow[]? ParseGachaSellOptions(CsvRow row, string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var tokens = raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = new List<GachaSellOptionRow>(tokens.Length);
        foreach (var tok in tokens)
        {
            var seg = tok.Split(':');
            if (seg.Length != 5
                || !int.TryParse(seg[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sellId)
                || !int.TryParse(seg[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var grpId)
                || !int.TryParse(seg[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var wthDf)
                || !int.TryParse(seg[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var wthCnt)
                || !int.TryParse(seg[4].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var lotCnt))
            {
                throw row.FormatErr("SellOptions", $"Expected 'sellId:grpId:wthDf:wthCnt:lotCnt', got '{tok}'.");
            }
            list.Add(new GachaSellOptionRow(sellId, grpId, wthDf, wthCnt, Math.Max(1, lotCnt)));
        }
        return list.Count > 0 ? [.. list] : null;
    }

    private static List<GachaBannerRow> LoadGachaBanners(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new GachaBannerRow(
            r.GetInt("CategoryNo", 1),
            r.GetString("CategoryName", "ノーマルガチャ"),
            r.GetInt("GachaDF", 10000),
            r.GetInt("Categ", 1),
            r.GetInt("Icon", 1),
            r.GetString("Img"),
            r.GetString("Name"),
            r.GetString("Desc"),
            r.GetString("BannerImg"),
            ParseFlexibleWealthType(r, "PriceWealthDF", AoWealthType.Cole),
            r.GetInt("Price1", 0),
            r.GetInt("Price10", 0),
            r.GetInt("PriceP", 10),
            r.GetInt("SellID", 1),
            r.GetInt("SellGrpID", 1),
            r.GetInt("LotCount", 1),
            r.GetString("DispOrder", "1"),
            r.HasColumn("SellOptions") ? ParseGachaSellOptions(r, r.GetString("SellOptions")) : null,
            r.HasColumn("TutorialOnly") && r.GetBool("TutorialOnly", false),
            !r.HasColumn("Enabled") || r.GetBool("Enabled", true),
            r.HasColumn("GuaranteedMinGrade") ? r.GetInt("GuaranteedMinGrade", 4) : 4)).ToList();
    }

    private static List<GachaPoolRow> LoadGachaPools(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new GachaPoolRow(
            r.GetInt("GachaDF", 10000),
            r.GetInt("ItemDF", 20090001),
            r.GetInt("Weight", 100),
            r.GetInt("Qty", 60),
            r.GetInt("QtExp", 90358),
            r.GetInt("Grade", 2),
            r.GetInt("Lv", 1),
            r.GetInt("TraitID", 0),
            r.GetBool("IsPickup"),
            r.HasColumn("EntryKind") ? r.GetEnum("EntryKind", AoGachaEntryKind.Item) : AoGachaEntryKind.Item)).ToList();
    }

    private static Dictionary<int, DungeonConfigRow> LoadDungeons(string path, ref int tableCount)
    {
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        var dict = new Dictionary<int, DungeonConfigRow>();
        foreach (var r in tbl.Rows)
        {
            var id = r.GetInt("DungeonID");
            dict[id] = new DungeonConfigRow(
                DungeonId: id,
                Name: r.GetString("Name"),
                ReturnArea: r.GetInt("ReturnArea", 1),
                MaxFloor: r.GetInt("MaxFloor", 5),
                UnlockQuestDf: r.GetInt("UnlockQuestDF"),
                EnemyPoolDfs: r.GetIntArray("EnemyPoolDFs"),
                DifficultyNames: r.GetStringArray("DifficultyNames"),
                Enabled: !r.HasColumn("Enabled") || r.GetBool("Enabled", true),
                LockedMessage: r.HasColumn("LockedMessage") ? r.GetString("LockedMessage") : string.Empty,
                UnlockMode: r.HasColumn("UnlockMode") ? r.GetEnum("UnlockMode", AoDungeonUnlockMode.QuestCleared) : AoDungeonUnlockMode.QuestCleared,
                Kind: r.HasColumn("Kind") ? r.GetEnum("Kind", AoDungeonKind.PartsProcedural) : AoDungeonKind.PartsProcedural,
                WayPointEtherCost: r.HasColumn("WayPointEtherCost") ? r.GetInt("WayPointEtherCost", 0) : 0,
                WayPointFloors: r.HasColumn("WayPointFloors") ? r.GetIntArray("WayPointFloors") : null,
                BossAnchorPos: r.HasColumn("BossAnchorPOS") ? r.GetInt("BossAnchorPOS", 0) : 0);
        }
        return dict;
    }

    private static Dictionary<int, VillageConfigRow> LoadVillages(string path, ref int tableCount)
    {
        var dict = new Dictionary<int, VillageConfigRow>();
        if (!File.Exists(path)) return dict;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        foreach (var r in tbl.Rows)
        {
            var id = r.GetInt("TownID");
            if (id <= 0) continue;
            dict[id] = new VillageConfigRow(
                TownId: id,
                Name: r.GetString("Name"),
                AreaId: r.GetInt("AreaID", 1),
                InnCostCole: r.GetInt("InnCostCole", 0),
                ShopCategMask: r.HasColumn("ShopCategMask") ? r.GetInt("ShopCategMask", 0) : 0,
                Enabled: !r.HasColumn("Enabled") || r.GetBool("Enabled", true));
        }
        return dict;
    }

    private static List<DungeonFloorRuleRow> LoadDungeonFloorRules(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows.Select(r => new DungeonFloorRuleRow(
            DungeonId: r.GetInt("DungeonID"),
            FloorMin: r.GetInt("FloorMin", 1),
            FloorMax: r.GetInt("FloorMax", 1),
            DifficultyNo: r.GetInt("DifficultyNo", 1),
            DifficultyName: r.GetString("DifficultyName"),
            UnlockQuestDf: r.GetInt("UnlockQuestDF", 0),
            TierUnlockMode: r.HasColumn("TierUnlockMode") ? r.GetEnum("TierUnlockMode", AoDungeonUnlockMode.QuestCleared) : AoDungeonUnlockMode.QuestCleared,
            EnemyLvMin: r.GetInt("EnemyLvMin", 1),
            EnemyLvMax: r.GetInt("EnemyLvMax", 1),
            NormalEnemyDfs: r.GetIntArray("NormalEnemyDFs"),
            BossEnemyDf: r.GetInt("BossEnemyDF", 0),
            BossLevel: r.GetInt("BossLevel", 1),
            GatherAreaId: r.GetInt("GatherAreaID", 1),
            GatherQualityBonusPerFloor: r.HasColumn("GatherQualityBonusPerFloor") ? r.GetInt("GatherQualityBonusPerFloor", 0) : 0,
            IsWayPointFloor: r.HasColumn("IsWayPointFloor") && r.GetBool("IsWayPointFloor", false),
            RareEnemyDf: r.HasColumn("RareEnemyDF") ? r.GetInt("RareEnemyDF", 0) : 0,
            RareSpawnChancePct: r.HasColumn("RareSpawnChancePct") ? Math.Clamp(r.GetInt("RareSpawnChancePct", 0), 0, 100) : 0,
            RareMaxPerFloor: r.HasColumn("RareMaxPerFloor") ? Math.Max(0, r.GetInt("RareMaxPerFloor", 0)) : 0)).ToList();
    }

    private static List<DungeonAnchorAliasRow> LoadDungeonAnchorAliases(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new DungeonAnchorAliasRow(
                DungeonId: r.GetInt("DungeonID"),
                LogicalPos: r.GetInt("LogicalPOS"),
                PrefabAnchorPos: r.GetInt("PrefabAnchorPOS"),
                Kind: r.GetEnum("Kind", AoDungeonAnchorKind.QuestArea),
                FloorNo: r.HasColumn("FloorNo") ? r.GetInt("FloorNo", 0) : 0))
            .Where(x => x.DungeonId > 0 && x.LogicalPos > 0 && x.PrefabAnchorPos > 0)
            .ToList();
    }

    private static List<QuestBonusRewardRow> LoadQuestBonusRewards(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new QuestBonusRewardRow(
                QuestDf: r.GetInt("QuestDF"),
                MigrationToken: r.GetString("MigrationToken"),
                UnlockFlagDf: r.GetInt("UnlockFlagDF", 0),
                RewardKind: r.GetEnum("RewardKind", AoRewardType.Wealth),
                RewardDf: r.GetInt("RewardDF", 0),
                Quantity: Math.Max(0, r.GetInt("Quantity", 0)),
                TitleLocKey: r.GetString("TitleLocKey"),
                TitleJp: r.GetString("TitleJp"),
                MsgLocKey: r.GetString("MsgLocKey"),
                MsgJp: r.GetString("MsgJp"),
                ExpireJst: r.GetString("ExpireJst", "2099-12-31 23:59:59")))
            .Where(x => x.QuestDf > 0)
            .ToList();
    }

    private static Dictionary<int, QuestMasterOverrideRow> LoadQuestOverrides(string path, ref int tableCount)
    {
        var dict = new Dictionary<int, QuestMasterOverrideRow>();
        if (!File.Exists(path)) return dict;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        foreach (var r in tbl.Rows)
        {
            var qdf = r.GetInt("QuestDF");
            if (qdf <= 0) continue;
            dict[qdf] = new QuestMasterOverrideRow(
                qdf,
                r.HasColumn("AraDF") ? r.GetNullableInt("AraDF") : null);
        }
        return dict;
    }

    private static Dictionary<int, EnemyMasterOverrideRow> LoadEnemyOverrides(string path, ref int tableCount)
    {
        var dict = new Dictionary<int, EnemyMasterOverrideRow>();
        if (!File.Exists(path)) return dict;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        foreach (var r in tbl.Rows)
        {
            var df = r.GetInt("EnemyDF");
            if (df <= 0) continue;
            var stats = new Dictionary<string, (double? B, double? M)>(StringComparer.Ordinal);
            foreach (var st in new[] { "HP", "SATK", "SDEF", "MATK", "MDEF", "SPD", "EXP" })
            {
                var b = r.GetNullableDouble($"{st}_B");
                var m = r.GetNullableDouble($"{st}_M");
                if (b.HasValue || m.HasValue) stats[st] = (b, m);
            }
            dict[df] = new EnemyMasterOverrideRow(
                df,
                r.TryGetNonEmptyString("Name", out var nm) ? nm : null,
                r.TryGetNonEmptyString("Desc", out var desc) ? desc : null,
                r.GetNullableInt("IsBoss"),
                r.HasColumn("OnlyOnline") ? r.GetNullableInt("OnlyOnline") : null,
                stats);
        }
        return dict;
    }

    private static Dictionary<int, ItemMasterOverrideRow> LoadItemOverrides(string path, ref int tableCount)
    {
        var dict = new Dictionary<int, ItemMasterOverrideRow>();
        if (!File.Exists(path)) return dict;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        foreach (var r in tbl.Rows)
        {
            var df = r.GetInt("ItemDF");
            if (df <= 0) continue;
            var stats = new Dictionary<string, (double? B, double? M)>(StringComparer.Ordinal);
            foreach (var st in new[] { "SATK", "MATK", "SDEF", "MDEF", "SPD" })
            {
                var b = r.GetNullableDouble($"{st}_B");
                var m = r.GetNullableDouble($"{st}_M");
                if (b.HasValue || m.HasValue) stats[st] = (b, m);
            }
            dict[df] = new ItemMasterOverrideRow(
                df,
                r.TryGetNonEmptyString("Name", out var nm) ? nm : null,
                r.TryGetNonEmptyString("Desc", out var desc) ? desc : null,
                r.GetNullableInt("Rar"),
                stats);
        }
        return dict;
    }

    private static Dictionary<int, SkillMasterOverrideRow> LoadSkillOverrides(string path, ref int tableCount)
    {
        var dict = new Dictionary<int, SkillMasterOverrideRow>();
        if (!File.Exists(path)) return dict;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        foreach (var r in tbl.Rows)
        {
            var id = r.GetInt("SkillID");
            if (id <= 0) continue;
            dict[id] = new SkillMasterOverrideRow(
                id,
                r.TryGetNonEmptyString("Name", out var nm) ? nm : null,
                r.TryGetNonEmptyString("Desc", out var desc) ? desc : null,
                r.TryGetNonEmptyString("IconPath", out var ip) ? ip : null);
        }
        return dict;
    }

    private static Dictionary<int, AreaDetailOverrideRow> LoadAreaDetailOverrides(string path, ref int tableCount)
    {
        var dict = new Dictionary<int, AreaDetailOverrideRow>();
        if (!File.Exists(path)) return dict;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        foreach (var r in tbl.Rows)
        {
            var areaId = r.GetInt("AreaID");
            if (areaId <= 0) continue;
            var lv = r.GetNullableInt("Level");
            var items = r.TryGetNonEmptyString("ItemIDList", out _) ? r.GetIntArray("ItemIDList") : null;
            var enemies = r.TryGetNonEmptyString("EnemyIDList", out _) ? r.GetIntArray("EnemyIDList") : null;
            dict[areaId] = new AreaDetailOverrideRow(areaId, lv, items, enemies);
        }
        return dict;
    }

    private static List<SpawnListOverrideRow> LoadSpawnListOverrides(string path, ref int tableCount)
    {
        var list = new List<SpawnListOverrideRow>();
        if (!File.Exists(path)) return list;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        foreach (var r in tbl.Rows)
        {
            var areaId = r.GetInt("AreaID");
            var posNo = r.GetInt("PosNo");
            if (areaId <= 0 || posNo <= 0) continue;
            list.Add(new SpawnListOverrideRow(
                areaId,
                posNo,
                r.GetEnum("Action", AoSpawnOverrideAction.Edit),
                r.GetInt("SpotType"),
                r.GetString("X"),
                r.GetString("Y"),
                r.GetString("Z"),
                r.GetString("Rx"),
                r.GetString("Ry"),
                r.GetString("Rz"),
                r.GetString("Flag"),
                r.GetString("Meta")));
        }
        return list;
    }

    private static QuestChapterPolicyValues LoadQuestChapterPolicy(string path, ref int tableCount)
    {
        var def = new QuestChapterPolicyValues();
        if (!File.Exists(path)) return def;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in tbl.Rows)
        {
            var key = r.GetString("Key");
            if (!string.IsNullOrEmpty(key)) map[key] = r.GetString("Value");
        }

        int Int(string k, int d) => map.TryGetValue(k, out var s) && !string.IsNullOrEmpty(s)
            ? int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? v
                : throw new FormatException($"[QuestChapterPolicy.csv] '{k}': expected int, got '{s}'.")
            : d;
        bool Bool(string k, bool d)
        {
            if (!map.TryGetValue(k, out var s) || string.IsNullOrEmpty(s)) return d;
            if (s is "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase) || s.Equals("yes", StringComparison.OrdinalIgnoreCase)) return true;
            if (s is "0" || s.Equals("false", StringComparison.OrdinalIgnoreCase) || s.Equals("no", StringComparison.OrdinalIgnoreCase)) return false;
            throw new FormatException($"[QuestChapterPolicy.csv] '{k}': expected bool, got '{s}'.");
        }

        return new QuestChapterPolicyValues
        {
            MaxImplementedMainChapter = Int("MaxImplementedMainChapter", def.MaxImplementedMainChapter),
            MaxImplementedSideChapter = Int("MaxImplementedSideChapter", def.MaxImplementedSideChapter),
            EnableCharaQuests = Bool("EnableCharaQuests", def.EnableCharaQuests),
            MaxActiveCommissions = Int("MaxActiveCommissions", def.MaxActiveCommissions),
            AllowSoloOnlineBoss = Bool("AllowSoloOnlineBoss", def.AllowSoloOnlineBoss),
            EnableOfficialExams = Bool("EnableOfficialExams", def.EnableOfficialExams),
            DailyResetHourJst = Int("DailyResetHourJst", def.DailyResetHourJst),
            HardModeUnlockChapter = Int("HardModeUnlockChapter", def.HardModeUnlockChapter)
        };
    }

    private static List<DegreeMissionRuleRow> LoadDegreeMissionRules(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new DegreeMissionRuleRow(
                r.GetInt("DegreeDF"),
                r.GetInt("Step"),
                r.GetEnum("MissionType", AoDegreeMissionType.Other),
                r.GetInt("Rarity", 1),
                r.GetEnum("MetricKind", AoDegreeMetricKind.None),
                r.GetInt("TargetParam"),
                r.GetInt("Border", 1),
                r.GetString("NameOverride"),
                r.GetString("DescOverride"),
                r.GetItemTuples("RewardItems"),
                r.GetWealthPairs("RewardWealth")))
            .Where(x => x.DegreeDf > 0)
            .ToList();
    }

    private static List<CommissionPoolRow> LoadCommissionPool(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new CommissionPoolRow(
                r.GetInt("QuestDF"),
                r.GetEnum("Group", AoQuestGroup.Normal),
                r.GetEnum("Cycle", AoCommissionCycle.Anytime),
                r.GetInt("UnlockMainChapter", 1),
                r.GetInt("UnlockQuestDF"),
                r.GetBool("Repeatable", true),
                r.GetInt("SortOrder"),
                r.GetBool("Enabled", true)))
            .Where(x => x.QuestDf > 0)
            .ToList();
    }

    private static List<QuestEnemySpawnRow> LoadQuestEnemySpawns(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new QuestEnemySpawnRow(
                r.GetInt("QuestDF"),
                r.GetInt("EnemyDF"),
                r.GetInt("AreaID", 1),
                r.GetInt("SpotPosID"),
                r.GetDouble("X"),
                r.GetDouble("Y"),
                r.GetDouble("Z"),
                r.GetDouble("RotY", 180.0),
                r.GetInt("GuaranteedDropItemDF"),
                r.GetInt("GuaranteedDropQty", 50),
                r.GetInt("GuaranteedDropCount"),
                r.GetBool("OnlyOnlineInOG"),
                r.HasColumn("Level") ? Math.Max(1, r.GetInt("Level", 1)) : 1,
                r.HasColumn("WaveCount") ? Math.Max(1, r.GetInt("WaveCount", 1)) : 1,
                r.HasColumn("DungeonID") ? r.GetInt("DungeonID", 0) : 0,
                r.HasColumn("DungeonFloor") ? r.GetInt("DungeonFloor", 0) : 0))
            .Where(x => x.QuestDf > 0 || x.EnemyDf > 0)
            .ToList();
    }

    private static Dictionary<int, AreaUnlockRuleRow> LoadAreaUnlockRules(string path, ref int tableCount)
    {
        var dict = new Dictionary<int, AreaUnlockRuleRow>();
        if (!File.Exists(path)) return dict;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        foreach (var r in tbl.Rows)
        {
            var areaId = r.GetInt("AreaID");
            if (areaId <= 0) continue;
            dict[areaId] = new AreaUnlockRuleRow(
                areaId,
                r.GetString("Name"),
                r.GetEnum("UnlockMode", AoAreaUnlockMode.None),
                r.GetInt("UnlockQuestDF", 0),
                r.GetBool("Enabled", false),
                r.GetString("LockedMessage"));
        }
        return dict;
    }

    private static List<SpotWeatherRuleRow> LoadSpotWeatherRules(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new SpotWeatherRuleRow(
                r.GetInt("AreaID", 0),
                r.GetInt("SpotKind", 0),
                r.GetBool("Sun", true),
                r.GetBool("Rain", true),
                r.GetBool("AfterRain", true),
                r.GetBool("Snow", true)))
            .Where(x => x.SpotKind > 0)
            .ToList();
    }

    private static Dictionary<int, int[]> LoadSideQuestPrerequisites(string path, ref int tableCount)
    {
        var dict = new Dictionary<int, int[]>();
        if (!File.Exists(path)) return dict;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        foreach (var r in tbl.Rows)
        {
            var df = r.GetInt("QuestDF");
            if (df <= 0) continue;
            var rawReqs = r.GetString("RequiredQuestDFs");
            if (string.IsNullOrEmpty(rawReqs))
            {
                dict[df] = [];
                continue;
            }
            var parts = rawReqs.Split(['|', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var reqs = new int[parts.Length];
            for (var i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out reqs[i]))
                {
                    throw r.FormatErr("RequiredQuestDFs", $"Expected QuestDF list separated by '|' or ';', bad token '{parts[i]}' in '{rawReqs}'.");
                }
            }
            dict[df] = reqs;
        }
        return dict;
    }

    private static CharacterGrowthConfigValues LoadCharacterGrowthConfig(string path, ref int tableCount)
    {
        var def = new CharacterGrowthConfigValues();
        if (!File.Exists(path)) return def;
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in tbl.Rows)
        {
            var key = r.GetString("Key");
            if (!string.IsNullOrEmpty(key)) map[key] = r.GetString("Value");
        }

        int Int(string k, int d) => map.TryGetValue(k, out var s) && !string.IsNullOrEmpty(s)
            ? int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
                ? v
                : throw new FormatException($"[CharacterGrowthConfig.csv] '{k}': expected int, got '{s}'.")
            : d;
        double Dbl(string k, double d) => map.TryGetValue(k, out var s) && !string.IsNullOrEmpty(s)
            ? double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                ? v
                : throw new FormatException($"[CharacterGrowthConfig.csv] '{k}': expected double, got '{s}'.")
            : d;
        bool Bool(string k, bool d)
        {
            if (!map.TryGetValue(k, out var s) || string.IsNullOrEmpty(s)) return d;
            if (s is "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase) || s.Equals("yes", StringComparison.OrdinalIgnoreCase)) return true;
            if (s is "0" || s.Equals("false", StringComparison.OrdinalIgnoreCase) || s.Equals("no", StringComparison.OrdinalIgnoreCase)) return false;
            throw new FormatException($"[CharacterGrowthConfig.csv] '{k}': expected bool, got '{s}'.");
        }

        return new CharacterGrowthConfigValues
        {
            UnlockFoodTutorialEarly = Bool("UnlockFoodTutorialEarly", def.UnlockFoodTutorialEarly),
            ExpPotionMultiplier = Dbl("ExpPotionMultiplier", def.ExpPotionMultiplier),
            BlazeMateriaMultiplier = Dbl("BlazeMateriaMultiplier", def.BlazeMateriaMultiplier),
            ExceedStoneCostMultiplier = Dbl("ExceedStoneCostMultiplier", def.ExceedStoneCostMultiplier),
            ExceedColeCost = Int("ExceedColeCost", def.ExceedColeCost),
            EnableMaxLvOverflow = Bool("EnableMaxLvOverflow", def.EnableMaxLvOverflow)
        };
    }

    private static List<DailyMissionRuleRow> LoadDailyMissionCatalog(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new DailyMissionRuleRow(
                r.GetInt("DayOfWeekDF"),
                r.GetInt("MissionNo"),
                r.GetEnum("MetricKind", AoDailyMissionMetricKind.None),
                r.GetInt("Border", 1),
                r.GetString("Name"),
                r.GetString("Desc"),
                r.GetItemTuples("RewardItems"),
                r.GetWealthPairs("RewardWealth"),
                r.GetBool("Enabled", true)))
            .Where(x => x.DayOfWeekDf is >= 1 and <= 7 && x.MissionNo >= 0)
            .OrderBy(x => x.DayOfWeekDf)
            .ThenBy(x => x.MissionNo)
            .ToList();
    }

    private static List<TreasureHuntCatalogRow> LoadTreasureHuntCatalog(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        var list = new List<TreasureHuntCatalogRow>();
        foreach (var r in tbl.Rows)
        {
            var huntId = r.GetInt("HuntID");
            if (huntId <= 0) continue;

            var conds = ParseHuntConditions(r, r.GetString("ConditionsSpec"));
            var trsPool = r.GetItemTuples("TreasurePool")
                .Select(t => new TreasureHuntRewardItemSpec(t.Df, t.Cnt, t.Qty, t.Trt))
                .ToArray();
            var itmPool = r.GetItemTuples("ItemPool")
                .Select(t => new TreasureHuntRewardItemSpec(t.Df, t.Cnt, t.Qty, t.Trt))
                .ToArray();

            list.Add(new TreasureHuntCatalogRow(
                huntId,
                r.GetInt("AreaDF"),
                r.GetInt("Difficulty", 1),
                r.GetString("Name"),
                r.GetString("Icon", "none"),
                Math.Max(1, r.GetInt("DurationSec", 600)),
                r.GetInt("DepWealthDF", (int)AoWealthType.Ether),
                r.GetInt("DepWealthCnt"),
                r.GetWealthPairs("InstantCosts"),
                r.GetString("Desc"),
                conds,
                r.GetInt("ExpReward"),
                r.GetWealthPairs("WealthRewards"),
                trsPool,
                itmPool,
                r.GetBool("IsEvent"),
                r.GetBool("Enabled", true),
                r.HasColumn("EventID") ? r.GetInt("EventID", 0) : 0));
        }
        return list;
    }

    private static List<EquipQualityTierRow> LoadEquipQualityTiers(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new EquipQualityTierRow(
                r.GetInt("Tier", 1),
                r.GetInt("MinQty", 1),
                r.GetInt("MaxQty", 29),
                r.GetInt("StarCount", 1),
                r.GetInt("EquipLvCap", 20),
                r.GetInt("LvBreakIndex", 0),
                r.GetBool("RequiresLimitFlood")))
            .OrderBy(x => x.MinQty)
            .ToList();
    }

    private static List<EquipEnhanceFeedRow> LoadEquipEnhanceFeeds(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new EquipEnhanceFeedRow(
                r.GetEnum("FeedKind", AoEnhanceFeedKind.Equip),
                r.GetEnum("ItemCateg", AoItemCategory.None),
                r.GetInt("SizeTier", 0),
                r.GetInt("BaseExp", 30),
                r.GetInt("ExpPerLv", 15),
                r.GetDouble("MatchBonusMultiplier", 1.0)))
            .ToList();
    }

    private static List<LoginBonusRow> LoadLoginBonus(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new LoginBonusRow(
                r.GetInt("BonusID", 1),
                r.GetEnum("BonusType", AoLoginBonusType.Normal),
                r.GetInt("SheetID", 1),
                r.GetInt("DayCnt", 1),
                r.GetBool("IsRepeat", true),
                r.GetString("OpenDate", "2020-01-01 00:00:00"),
                r.GetString("CloseDate", "2099-12-31 23:59:59"),
                r.GetInt("CharaDF", 3),
                r.GetString("Adv"),
                r.GetEnum("RewardType", AoRewardType.Wealth),
                r.GetInt("RewardDF"),
                r.GetInt("RewardCnt", 1),
                r.GetInt("RewardQty", 50),
                r.GetInt("RewardTrt", 0),
                r.GetString("Desc"),
                !r.HasColumn("Enabled") || r.GetBool("Enabled", true)))
            .Where(x => x.BonusId > 0 && x.DayCnt > 0)
            .OrderBy(x => x.BonusId)
            .ThenBy(x => x.SheetId)
            .ThenBy(x => x.DayCnt)
            .ToList();
    }

    private static List<FairyPickConfigRow> LoadFairyPickConfigs(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new FairyPickConfigRow(
                r.GetInt("AreaID"),
                r.GetInt("DungeonID", 0),
                Math.Max(1, r.GetInt("ItemsPerTicket", 5)),
                r.GetString("QualityRuleKey", "GatherUnbuffed"),
                r.GetInt("MinAreaUnlockChapter", 0),
                !r.HasColumn("Enabled") || r.GetBool("Enabled", true)))
            .Where(x => x.AreaId > 0 || x.DungeonId > 0)
            .ToList();
    }

    private static List<EventScheduleRow> LoadEventSchedules(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new EventScheduleRow(
                EventId: r.GetInt("EventID"),
                Name: r.GetString("Name"),
                Kind: r.GetEnum("Kind", AoEventKind.Featured),
                Enabled: r.GetBool("Enabled", false),
                Priority: r.GetInt("Priority", 100),
                StartJst: r.GetString("StartJst"),
                EndJst: r.GetString("EndJst"),
                ShowHomeBanner: r.HasColumn("ShowHomeBanner") && r.GetBool("ShowHomeBanner", false),
                ShowGateMapBanner: r.HasColumn("ShowGateMapBanner") && r.GetBool("ShowGateMapBanner", false),
                BannerFile: r.HasColumn("BannerFile") ? r.GetString("BannerFile") : string.Empty,
                ShopCategNo: r.HasColumn("ShopCategNo") ? r.GetInt("ShopCategNo", 0) : 0,
                MinMainChapter: r.HasColumn("MinMainChapter") ? r.GetInt("MinMainChapter", 1) : 1,
                LinkedDungeonId: r.HasColumn("LinkedDungeonID") ? r.GetInt("LinkedDungeonID", 0) : 0,
                LinkedAreaId: r.HasColumn("LinkedAreaID") ? r.GetInt("LinkedAreaID", 0) : 0,
                IsRerun: r.HasColumn("IsRerun") && r.GetBool("IsRerun", false),
                CanonicalEventId: r.HasColumn("CanonicalEventID") ? r.GetInt("CanonicalEventID", 0) : 0,
                Note: r.HasColumn("Note") ? r.GetString("Note") : string.Empty))
            .Where(x => x.EventId > 0)
            .OrderBy(x => x.Priority)
            .ThenBy(x => x.EventId)
            .ToList();
    }

    private static List<AdventSeasonRow> LoadAdventSeasons(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new AdventSeasonRow(
                EventId: r.GetInt("EventID"),
                SeasonNo: r.GetInt("SeasonNo", 1),
                FactorId: r.GetInt("FactorID", 30001),
                Name: r.GetString("Name"),
                Active: r.GetBool("Active", false),
                BossQuestDfs: r.GetIntArray("BossQuestDFs"),
                BossEnemyDfs: r.GetIntArray("BossEnemyDFs"),
                BossLevels: r.GetIntArray("BossLevels"),
                BonusCharaDfs: r.GetIntArray("BonusCharaDFs"),
                Note: r.HasColumn("Note") ? r.GetString("Note") : string.Empty))
            .Where(x => x.EventId > 0)
            .OrderBy(x => x.SeasonNo)
            .ToList();
    }

    private static List<RankingRewardRow> LoadRankingRewards(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new RankingRewardRow(
                FactorId: r.GetInt("FactorID", 0),
                RewardKind: r.GetString("RewardKind"),
                RankMin: r.GetInt("RankMin", 0),
                RankMax: r.GetInt("RankMax", 0),
                ScoreThreshold: r.GetLong("ScoreThreshold", 0),
                RewardType: r.GetEnum("RewardType", AoRewardType.None),
                RewardDf: r.GetInt("RewardDF", 0),
                RewardCnt: r.GetInt("RewardCnt", 0),
                RewardQty: r.GetInt("RewardQty", 50),
                NpcName: r.HasColumn("NpcName") ? r.GetString("NpcName") : string.Empty,
                NpcScore: r.HasColumn("NpcScore") ? r.GetLong("NpcScore", 0) : 0,
                NpcCharaDf: r.HasColumn("NpcCharaDF") ? r.GetInt("NpcCharaDF", 0) : 0,
                NpcTitleDf: r.HasColumn("NpcTitleDF") ? r.GetInt("NpcTitleDF", 1) : 1,
                Note: r.HasColumn("Note") ? r.GetString("Note") : string.Empty))
            .ToList();
    }

    private static List<RestoreRuleRow> LoadRestoreRules(string path, ref int tableCount)
    {
        if (!File.Exists(path)) return [];
        var tbl = CsvTableReader.ReadTable(path);
        tableCount++;
        return tbl.Rows
            .Select(r => new RestoreRuleRow(
                r.GetInt("ItemDF", 0),
                r.GetInt("ItemCateg", 0),
                r.GetInt("BonusEther", 0),
                r.GetInt("ReturnItemDF", 0),
                r.GetInt("ReturnItemCnt", 0),
                r.GetInt("ReturnItemQty", 50),
                !r.HasColumn("Enabled") || r.GetBool("Enabled", true)))
            .ToList();
    }

    private static TreasureHuntConditionSpec[] ParseHuntConditions(CsvRow row, string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        var tokens = raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = new TreasureHuntConditionSpec[tokens.Length];
        for (var i = 0; i < tokens.Length; i++)
        {
            var seg = tokens[i].Split(':');
            if (seg.Length != 5)
            {
                throw row.FormatErr("ConditionsSpec", $"Expected 'cndId:ess:rateBns:type:v1,v2', got '{tokens[i]}'.");
            }
            if (!int.TryParse(seg[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var cndId)
                || !int.TryParse(seg[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var essInt)
                || !int.TryParse(seg[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var rateBns))
            {
                throw row.FormatErr("ConditionsSpec", $"Invalid integer in condition '{tokens[i]}'.");
            }
            AoHuntConditionType cndType;
            var typeRaw = seg[3].Trim();
            if (int.TryParse(typeRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tv))
            {
                cndType = (AoHuntConditionType)tv;
            }
            else if (!Enum.TryParse(typeRaw, ignoreCase: true, out cndType))
            {
                throw row.FormatErr("ConditionsSpec", $"Invalid AoHuntConditionType '{typeRaw}' in '{tokens[i]}'.");
            }
            var vals = seg[4].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(v => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var iv)
                    ? iv
                    : throw row.FormatErr("ConditionsSpec", $"Invalid VAL '{v}' in '{tokens[i]}'."))
                .ToArray();
            list[i] = new TreasureHuntConditionSpec(cndId, essInt != 0, rateBns, cndType, vals);
        }
        return list;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _watcher?.Dispose();
        _debounceTimer?.Dispose();
    }
}
