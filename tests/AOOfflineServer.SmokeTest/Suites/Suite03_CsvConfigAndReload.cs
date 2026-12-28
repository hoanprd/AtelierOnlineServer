using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AOOfflineServer;
using AOOfflineServer.Assets;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Crypto;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Endpoints;
using AOOfflineServer.Game;
using AOOfflineServer.Protocol;
using MessagePack;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;

namespace AOOfflineServer.SmokeTest;

internal static partial class Program
{
    private static async Task RunCsvConfigAndReloadSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 3: CSV Config, Comment-Row, Hot-Reload & Master Override Verification ---");

        var repoConfigDir = GameConfigStore.ResolveConfigDir(null);
        var enumTable = CsvTableReader.ReadTable(Path.Combine(repoConfigDir, "table", "EnumReference.csv"));
        var store = new GameConfigStore(repoConfigDir, autoReload: false);
        var snap = store.Current;
        Check("3A Repo CSV config tables & EnumReference loaded cleanly + compiled JSON emitted",
            enumTable.Rows.Count >= 100
            && snap.LoadedTableCount == 49
            && snap.CharaStarterWeapons.Count == 33
            && !snap.Global.RetroactiveGetQuestCheck
            && snap.DungeonAnchorAliases.Count == 17
            && snap.QuestBonusRewards.Count == 2
            && snap.QuestOverrides.Count == 6
            && snap.AreaUnlockRules.Count >= 12
            && snap.SpotWeatherRules.Count >= 3
            && snap.EquipQualityTiers.Count == 8
            && snap.EquipEnhanceFeeds.Count == 13
            && !snap.CharacterGrowth.UnlockFoodTutorialEarly
            && snap.Dungeons.TryGetValue(10001, out var d10001Cfg) && d10001Cfg.Enabled && d10001Cfg.UnlockQuestDf == 100004003
            && snap.Dungeons.TryGetValue(10002, out var d10002Cfg) && d10002Cfg.Enabled && d10002Cfg.UnlockQuestDf == 800014006
            && snap.Villages.Count == 8
            && snap.DungeonFloorRules.Count >= 10
            && snap.EnemyDropPools.Any(r => r.ForceRareChest)
            && snap.SideQuestPrerequisites.Count >= 32
            && snap.ExpTable.Count == 100
            && snap.ShopCategories.Count == 12
            && snap.ShopCatalog.Count >= 42
            && snap.GachaBanners.Count == 5
            && snap.GachaPools.Count >= 150
            && snap.LoginBonusCatalog.Count >= 7
            && snap.FairyPickConfigs.Count >= 2
            && snap.RestoreRules.Count >= 8
            && snap.QuestChapterPolicy.MaxImplementedMainChapter == 52
            && snap.QuestChapterPolicy.MaxImplementedSideChapter == 52
            && snap.QuestChapterPolicy.EnableOfficialExams
            && snap.QuestChapterPolicy.HardModeUnlockChapter == 31
            && snap.Global.TreasureMaxSlots == 3
            && snap.DailyMissionCatalog.Count == 42
            && snap.TreasureHuntCatalog.Count == 29
            && snap.TreasureHuntCatalog.Count(h => !h.IsEvent && h.Enabled) == 9
            && snap.TreasureHuntCatalog.Count(h => h.IsEvent && h.EventId > 0) == 20
            && snap.EventSchedules.Count == 89
            && snap.AdventSeasons.Count == 19
            && snap.RankingRewards.Count == 17
            && snap.Global.RecipeUnlockMode == AoRecipeUnlockMode.AllMaterials
            && snap.StarterRecipes.Count == 3
            && snap.DegreeMissionRules.Count >= 74
            && snap.CommissionPool.Count >= 22
            && snap.QuestEnemySpawns.Count >= 16
            && snap.EnemyOverrides.Count == 24
            && snap.EnemyOverrides.Values.All(v => v.OnlyOnline == 0)
            && snap.SourceMode == "CSV"
            && File.Exists(store.CompiledJsonPath)
            && store.LastError is null,
            $"enums={enumTable.Rows.Count}, tables={snap.LoadedTableCount}, compiled={File.Exists(store.CompiledJsonPath)}");

        // 3E: Compiled JSON round-trip & JSON-only fallback when CSV table/ dir is absent
        var jsonOnlyRoot = Path.Combine(Path.GetTempPath(), $"ao_json_only_{Guid.NewGuid():N}");
        try
        {
            var compiledSub = Path.Combine(jsonOnlyRoot, "compiled");
            Directory.CreateDirectory(compiledSub);
            File.Copy(store.CompiledJsonPath, Path.Combine(compiledSub, "game_config.json"), overwrite: true);
            using var jsonStore = new GameConfigStore(jsonOnlyRoot, autoReload: false);
            var js = jsonStore.Current;
            Check("3E JSON-only fallback loads compiled game_config.json cleanly",
                js.SourceMode == "CompiledJSON"
                && js.ExpTable.Count == 100
                && js.ShopCatalog.Count == snap.ShopCatalog.Count
                && js.ShopCategories.Count == snap.ShopCategories.Count
                && js.LoginBonusCatalog.Count == snap.LoginBonusCatalog.Count
                && js.FairyPickConfigs.Count == snap.FairyPickConfigs.Count
                && js.RestoreRules.Count == snap.RestoreRules.Count
                && js.GatherDropPools.Count == snap.GatherDropPools.Count
                && js.EquipQualityTiers.Count == snap.EquipQualityTiers.Count
                && js.EquipEnhanceFeeds.Count == snap.EquipEnhanceFeeds.Count
                && js.Global.GatherDropCountWeights.Length == 3);
        }
        finally
        {
            if (Directory.Exists(jsonOnlyRoot)) Directory.Delete(jsonOnlyRoot, recursive: true);
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_csv_test_{Guid.NewGuid():N}");
        var tempCfgDir = Path.Combine(tempRoot, "config");
        var tempDb = Path.Combine(tempRoot, "test.db");
        CopyDirectoryRecursive(repoConfigDir, tempCfgDir);

        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, tempCfgDir, autoReloadConfig: true);
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                new CreateUserRequest { GUID = "csv-reload-test-guid", PLAT = 2, CV = 31503 });
            var ses = new SessionData { ID = (int)create.API!.USER.ID, CNT = 2, CV = 31503 };

            var shopCatalogPath = Path.Combine(tempCfgDir, "table", "ShopCatalog.csv");
            var origShopCsv = await File.ReadAllTextAsync(shopCatalogPath, Encoding.UTF8);

            // 3B: Edit price 101 (300 -> 777) & comment out 102 with '//' -> verify FileSystemWatcher auto-reload
            var initialCount = ctx.ConfigStore.ReloadCount;
            var editedShopCsv = origShopCsv
                .Replace(",101,1,20010002,", ",101,1,20010002,")
                .Replace(",1,300,Item,", ",1,777,Item,")
                .Replace("\n,102,", "\n//,102,");
            await File.WriteAllTextAsync(shopCatalogPath, editedShopCsv, new UTF8Encoding(true));

            var swWatch = Stopwatch.StartNew();
            while (ctx.ConfigStore.ReloadCount <= initialCount && swWatch.ElapsedMilliseconds < 4000)
            {
                await Task.Delay(50);
            }
            var shopAfterAuto = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
            var cat1Items = shopAfterAuto.API?.CTG.FirstOrDefault(c => c.NO == 1)?.LIST ?? [];
            var item101 = cat1Items.FirstOrDefault(x => x.DF == 101);
            var item102 = cat1Items.FirstOrDefault(x => x.DF == 102);
            Check("3B FileSystemWatcher auto-reload updates price (777) & hides '//' row (102)",
                ctx.ConfigStore.ReloadCount > initialCount
                && item101 is not null && item101.PRC[0].CNT == 777
                && item102 is null,
                $"reloads={initialCount}->{ctx.ConfigStore.ReloadCount}, p101={item101?.PRC[0].CNT}, has102={item102 is not null}");

            // 3C: Malformed CSV keeps old valid snapshot on POST /admin/reload-config
            await File.WriteAllTextAsync(
                shopCatalogPath,
                editedShopCsv.Replace(",777,Item,", ",BAD_NUMBER,Item,"),
                new UTF8Encoding(true));
            using var badReloadResp = await http.PostAsync($"{baseUrl}/admin/reload-config", new StringContent("{}", Encoding.UTF8, "application/json"));
            var badReloadJson = await badReloadResp.Content.ReadAsStringAsync();
            using var badDoc = JsonDocument.Parse(badReloadJson);
            var shopStillValid = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
            var still101 = shopStillValid.API?.CTG.FirstOrDefault(c => c.NO == 1)?.LIST.FirstOrDefault(x => x.DF == 101);
            Check("3C Invalid CSV on /admin/reload-config returns ok=false & preserves previous snapshot",
                badReloadResp.IsSuccessStatusCode
                && !badDoc.RootElement.GetProperty("ok").GetBoolean()
                && !string.IsNullOrEmpty(badDoc.RootElement.GetProperty("error").GetString())
                && still101?.PRC[0].CNT == 777);

            // 3F: Invalid Enum value in GatherDropPool.csv is rejected cleanly while preserving previous snapshot
            var gatherPath = Path.Combine(tempCfgDir, "table", "GatherDropPool.csv");
            var origGatherCsv = await File.ReadAllTextAsync(gatherPath, Encoding.UTF8);
            await File.WriteAllTextAsync(gatherPath, origGatherCsv.Replace(",Normal,", ",INVALID_ENUM,"), new UTF8Encoding(true));
            using var badEnumResp = await http.PostAsync($"{baseUrl}/admin/reload-config", new StringContent("{}", Encoding.UTF8, "application/json"));
            using var badEnumDoc = JsonDocument.Parse(await badEnumResp.Content.ReadAsStringAsync());
            await File.WriteAllTextAsync(gatherPath, origGatherCsv, new UTF8Encoding(true));
            Check("3F Invalid Enum string on /admin/reload-config returns ok=false & preserves snapshot",
                badEnumResp.IsSuccessStatusCode
                && !badEnumDoc.RootElement.GetProperty("ok").GetBoolean()
                && (badEnumDoc.RootElement.GetProperty("error").GetString()?.Contains("AoGatherPoolMode") ?? false));

            // 3D: Restore ShopCatalog.csv + activate MasterOverride_Enemy.csv (3101 HP=999) + /admin/reload-config -> battle uses overridden HP=999!
            await File.WriteAllTextAsync(shopCatalogPath, origShopCsv, new UTF8Encoding(true));
            var enemyOvrPath = Path.Combine(tempCfgDir, "master_override", "MasterOverride_Enemy.csv");
            var enemyOvrText = await File.ReadAllTextAsync(enemyOvrPath, Encoding.UTF8);
            var ovrLines = enemyOvrText.Split('\n');
            for (var i = 2; i < ovrLines.Length; i++)
            {
                if (ovrLines[i].StartsWith("//,3101,"))
                {
                    ovrLines[i] = ",3101,,,0,,999,999,,,,,,,,,,,,";
                }
            }
            await File.WriteAllTextAsync(enemyOvrPath, string.Join("\n", ovrLines), new UTF8Encoding(true));
            using var goodReloadResp = await http.PostAsync($"{baseUrl}/admin/reload-config", new StringContent("{}", Encoding.UTF8, "application/json"));
            using var goodDoc = JsonDocument.Parse(await goodReloadResp.Content.ReadAsStringAsync());

            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "ovr", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var btOvr = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12001 });
            var enmHp = btOvr.API?.ENM.FirstOrDefault()?.SPEC.HP ?? 0;
            Check("3D MasterOverride_Enemy.csv hot-reloaded via /admin/reload-config applies HP=999 to BattleStart",
                goodDoc.RootElement.GetProperty("ok").GetBoolean() && enmHp == 999 && ctx.CatchAllCount == 0,
                $"enmHP={enmHp}, catchAll={ctx.CatchAllCount}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
            }
            catch { }
        }
    }

}
