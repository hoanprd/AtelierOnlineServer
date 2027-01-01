using AOOfflineServer.Assets;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Endpoints;
using AOOfflineServer.Game;
using AOOfflineServer.Game.Services;
using Microsoft.AspNetCore.StaticFiles;

namespace AOOfflineServer;

public static class AoServerApp
{
    public static (WebApplication App, AoEndpointContext Context) Build(
        string[] args,
        Dictionary<string, string?>? configOverrides = null,
        string? listenUrlOverride = null,
        bool skipAssetStoreInit = false)
    {
        var builder = WebApplication.CreateBuilder(args);
        var repoRoot = AoPathResolver.FindRepoRoot();

        foreach (var localCfgPath in AoPathResolver.GetLocalSettingsCandidates(builder.Environment.ContentRootPath, repoRoot))
        {
            builder.Configuration.AddJsonFile(localCfgPath, optional: true, reloadOnChange: false);
        }

        if (configOverrides is not null)
        {
            builder.Configuration.AddInMemoryCollection(configOverrides);
        }

        var listenHost = builder.Configuration["AOServer:ListenHost"];
        if (string.IsNullOrWhiteSpace(listenHost)) listenHost = "127.0.0.1";
        var port = builder.Configuration.GetValue("AOServer:ListenPort", 18180);
        var dbPath = builder.Configuration["AOServer:DatabasePath"] ?? Path.Combine("data", PlayerDatabase.CurrentDbFileName);
        var assetCacheDir = skipAssetStoreInit
            ? string.Empty
            : AoPathResolver.ResolveRepoOrEnvPath(builder.Configuration["AOServer:AssetCacheDir"], "AO_ASSET_CACHE_DIR", Path.Combine("data", "Caches"), repoRoot);
        var customBundlesDir = skipAssetStoreInit
            ? null
            : AoPathResolver.ResolveRepoOrEnvPath(builder.Configuration["AOServer:CustomBundlesDir"], "AO_CUSTOM_BUNDLES_DIR", "CustomBundles", repoRoot);
        var configDir = AoPathResolver.ResolveRepoOrEnvPath(builder.Configuration["AOServer:ConfigDir"], "AO_CONFIG_DIR", "config", repoRoot);
        var localizationDir = AoPathResolver.ResolveRepoOrEnvPath(builder.Configuration["AOServer:LocalizationDir"], "AO_LOCALIZATION_DIR", "localization", repoRoot);
        var language = LocalizationStore.NormalizeLanguage(builder.Configuration["AOServer:Language"] ?? Environment.GetEnvironmentVariable("AO_LANGUAGE") ?? "jp");
        var enObbAssetsDir = skipAssetStoreInit
            ? null
            : AoPathResolver.ResolveRepoOrEnvPath(builder.Configuration["AOServer:EnObbAssetsPath"], "AO_EN_OBB_ASSETS_PATH", string.Empty, repoRoot);
        var masterDataDir = AoPathResolver.ResolveRepoOrEnvPath(builder.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"), repoRoot);
        var spawnListDir = AoPathResolver.ResolveRepoOrEnvPath(builder.Configuration["AOServer:SpawnListDir"], "AO_SPAWN_LIST_DIR", Path.Combine("data", "SpawnList"), repoRoot);
        var bannerDir = AoPathResolver.ResolveRepoOrEnvPath(builder.Configuration["AOServer:BannerDir"], "AO_BANNER_DIR", Path.Combine("config", "banners"), repoRoot);
        var autoReloadConfig = builder.Configuration.GetValue("AOServer:AutoReloadConfig", true);
        var clientVersion = builder.Configuration.GetValue("AOServer:ClientVersion", 31503);
        var skipForceTutorial = builder.Configuration.GetValue("AOServer:SkipForceTutorial", false);
        var verboseLogging = builder.Configuration.GetValue("AOServer:VerboseLogging", true);

        if (!Path.IsPathRooted(dbPath))
        {
            dbPath = AoPathResolver.IsDevRepo(repoRoot)
                ? Path.Combine(AppContext.BaseDirectory, dbPath)
                : Path.GetFullPath(Path.Combine(repoRoot, dbPath));
        }

        // Preserve seamless compatibility with legacy ao_private.db saves (dev or older releases)
        if (!File.Exists(dbPath)
            && Path.GetFileName(dbPath).Equals(PlayerDatabase.CurrentDbFileName, StringComparison.OrdinalIgnoreCase))
        {
            var legacyDb = Path.Combine(Path.GetDirectoryName(dbPath) ?? string.Empty, PlayerDatabase.LegacyDbFileName);
            if (File.Exists(legacyDb))
            {
                dbPath = legacyDb;
            }
        }

        var listenUrl = listenUrlOverride ?? $"http://{listenHost}:{port}";
        builder.WebHost.UseUrls(listenUrl);

        // Register all server services via DI (zero static mutable singletons)
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton(_ => new GameConfigStore(configDir, autoReload: autoReloadConfig));
        builder.Services.AddSingleton<IGameConfigProvider>(sp => sp.GetRequiredService<GameConfigStore>());
        builder.Services.AddSingleton(sp => new CsvBackupService(sp.GetRequiredService<GameConfigStore>()));
        builder.Services.AddSingleton<GmPresenceService>();
        builder.Services.AddSingleton(_ => new GmIconPackService(configDir, repoRoot));
        builder.Services.AddSingleton(_ => new PlayerDatabase(dbPath));
        builder.Services.AddSingleton<IPlayerRepository>(sp => sp.GetRequiredService<PlayerDatabase>());
        builder.Services.AddSingleton(_ => new LocalizationStore(localizationDir, language));
        builder.Services.AddSingleton<ILocalizationProvider>(sp => sp.GetRequiredService<LocalizationStore>());
        builder.Services.AddSingleton(_ =>
        {
            var locBundlesDir = Path.Combine(localizationDir, "compiled", "bundles");
            var enObbIndexCachePath = Path.Combine(configDir, "compiled", "en_obb_index.json");
            return new AoAssetStore(assetCacheDir, customBundlesDir, enObbAssetsDir, enObbIndexCachePath, locBundlesDir, language);
        });
        builder.Services.AddSingleton<IAssetStore>(sp => sp.GetRequiredService<AoAssetStore>());
        builder.Services.AddSingleton<FileExtensionContentTypeProvider>();
        // Layer 0: MasterDataRepository & PlayerStateStore (per-player locks + post-load hooks)
        builder.Services.AddSingleton<IMasterDataRepository>(sp => new MasterDataRepository(
            sp.GetRequiredService<IGameConfigProvider>(),
            sp.GetRequiredService<ILocalizationProvider>(),
            masterDataDir,
            onInvalidateExtra: () => sp.GetService<PlayerStateStore>()?.ClearVolatileFieldCaches()));
        builder.Services.AddSingleton(sp =>
        {
            var assetStore = sp.GetRequiredService<AoAssetStore>();
            return new PlayerStateStore(
                sp.GetRequiredService<IPlayerRepository>(),
                sp.GetRequiredService<IGameConfigProvider>(),
                sp.GetRequiredService<ILocalizationProvider>(),
                sp.GetRequiredService<IMasterDataRepository>(),
                spawnListDir,
                hasVersionAsset: assetStore.VersionListEntryCount > 0 ? assetStore.HasVersionPath : null);
        });
        // Layer 1 (Leaf Domain Services)
        builder.Services.AddSingleton<EquipmentService>();
        builder.Services.AddSingleton<DailyMissionService>();
        builder.Services.AddSingleton<DegreeService>();
        builder.Services.AddSingleton<RecipeService>();
        builder.Services.AddSingleton<WorldRuleService>();
        builder.Services.AddSingleton<EnhanceService>();
        builder.Services.AddSingleton<GrowService>();
        builder.Services.AddSingleton<EventService>();
        // Layer 2 (Mid-Tier Domain Services)
        builder.Services.AddSingleton<RankingService>();
        builder.Services.AddSingleton<QuestService>();
        builder.Services.AddSingleton<TreasureService>();
        // Layer 3 (Orchestration Domain Services)
        builder.Services.AddSingleton<AlchemyAndShopService>();
        builder.Services.AddSingleton<FieldService>();
        builder.Services.AddSingleton<DungeonAndVillageService>();
        builder.Services.AddSingleton<BattleService>();
        builder.Services.AddSingleton<EconomyService>();
        // Layer 4 (Facade)
        builder.Services.AddSingleton(sp =>
        {
            var svc = ActivatorUtilities.CreateInstance<PlayerStateService>(sp);
            svc.Event.SetBannerDir(bannerDir, Path.Combine(localizationDir, "compiled", "banners", language));
            return svc;
        });
        builder.Services.AddSingleton(sp => new GmToolService(
            sp.GetRequiredService<PlayerDatabase>(),
            sp.GetRequiredService<PlayerStateStore>(),
            sp.GetRequiredService<IMasterDataRepository>(),
            sp.GetRequiredService<ILocalizationProvider>(),
            sp.GetRequiredService<AoAssetStore>(),
            sp.GetRequiredService<EventService>(),
            sp.GetRequiredService<AlchemyAndShopService>(),
            sp.GetRequiredService<GmPresenceService>(),
            sp.GetRequiredService<GmIconPackService>(),
            sp.GetRequiredService<CsvBackupService>(),
            clientVersion));
        builder.Services.AddSingleton(sp => new AoEndpointContext(
            sp.GetRequiredService<PlayerDatabase>(),
            sp.GetRequiredService<PlayerStateService>(),
            sp.GetRequiredService<AoAssetStore>(),
            sp.GetRequiredService<FileExtensionContentTypeProvider>(),
            clientVersion,
            skipForceTutorial,
            sp.GetRequiredService<GameConfigStore>(),
            verboseLogging,
            sp.GetRequiredService<LocalizationStore>(),
            sp.GetRequiredService<GmPresenceService>(),
            sp.GetRequiredService<GmIconPackService>(),
            sp.GetRequiredService<CsvBackupService>(),
            sp.GetRequiredService<GmToolService>(),
            sp.GetRequiredService<IHttpContextAccessor>()));

        var app = builder.Build();
        var configStore = app.Services.GetRequiredService<GameConfigStore>();
        var db = app.Services.GetRequiredService<PlayerDatabase>();
        var locStore = app.Services.GetRequiredService<LocalizationStore>();
        var assetStore = app.Services.GetRequiredService<AoAssetStore>();
        var gmIcons = app.Services.GetRequiredService<GmIconPackService>();
        var gmPresence = app.Services.GetRequiredService<GmPresenceService>();
        var ctx = app.Services.GetRequiredService<AoEndpointContext>();

        app.Lifetime.ApplicationStopping.Register(() =>
        {
            gmIcons.Dispose();
            configStore.Dispose();
            db.Dispose();
        });

        // Lightweight traffic & presence middleware (Presence Purity: ONLY /aoserver/nat/api/* updates LastSeenUtc).
        app.Use(async (httpCtx, next) =>
        {
            var path = httpCtx.Request.Path.Value ?? string.Empty;
            var isGameApi = path.StartsWith("/aoserver/nat/api/", StringComparison.OrdinalIgnoreCase);
            var isBanner = path.StartsWith("/banners/", StringComparison.OrdinalIgnoreCase);
            if (!isGameApi && !isBanner)
            {
                await next();
                return;
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await next();
            }
            finally
            {
                sw.Stop();
                var pid = httpCtx.Items.TryGetValue(AoEndpointContext.HttpItemPlayerId, out var pidObj) && pidObj is long l ? l : 0L;
                var pname = httpCtx.Items.TryGetValue(AoEndpointContext.HttpItemPlayerName, out var pnObj) && pnObj is string s ? s : string.Empty;
                var isCatchAll = httpCtx.Items.TryGetValue(AoEndpointContext.HttpItemIsCatchAll, out var caObj) && caObj is true;
                gmPresence.RecordRequest(
                    httpCtx.Request.Method,
                    path,
                    pid,
                    pname,
                    httpCtx.Response.StatusCode,
                    sw.ElapsedMilliseconds,
                    isCatchAll,
                    updatePlayerPresence: isGameApi);
            }
        });

        if (verboseLogging)
        {
            Console.WriteLine("============================================================");
            Console.WriteLine("  Atelier Online JP v3.15.3 Local Offline Server");
            Console.WriteLine($"  Listening  : {listenUrl}");
            Console.WriteLine($"  SQLite DB  : {dbPath}");
            Console.WriteLine($"  CSV Config : {configStore.ConfigDir} (mode={configStore.Current.SourceMode}, tables={configStore.Current.LoadedTableCount}, autoReload={autoReloadConfig})");
            Console.WriteLine($"  Language   : {locStore.ActiveLanguage} (locSource={locStore.SourceMode}, keys={locStore.EntryCount}, locBundles={assetStore.LocalizedBundleCount})");
            Console.WriteLine($"  Assets Dir : {assetStore.CacheDir} (exists={assetStore.Exists}, files={assetStore.LocalCacheFileCount}, custom={assetStore.CustomBundleCount}, enObb={assetStore.EnObbWhitelistCount})");
            Console.WriteLine($"  EN OBB Dir : {(string.IsNullOrEmpty(assetStore.EnObbAssetsDir) ? "(not configured)" : assetStore.EnObbAssetsDir)}");
            Console.WriteLine($"  Manifest   : {assetStore.VersionListRelativePath ?? "n/a"} | lastupdate={assetStore.HeaderLastUpdate ?? "n/a"} | entries={assetStore.VersionListEntryCount}");
            Console.WriteLine($"  Tutorial   : SkipForceTutorial={skipForceTutorial} (forceFlags={configStore.Current.Global.ForceTutorialDfs.Length})");
            Console.WriteLine("============================================================");
        }

        AuthAndHomeEndpoints.MapAuthAndHomeEndpoints(app, ctx);
        FieldAndDungeonEndpoints.MapFieldAndDungeonEndpoints(app, ctx);
        BattleEndpoints.MapBattleEndpoints(app, ctx);
        AlchemyAndShopEndpoints.MapAlchemyAndShopEndpoints(app, ctx);
        QuestAndPartyEndpoints.MapQuestAndPartyEndpoints(app, ctx);
        TreasureHuntEndpoints.MapTreasureHuntEndpoints(app, ctx);
        GrowEndpoints.MapGrowEndpoints(app, ctx);
        EconomyEndpoints.MapEconomyEndpoints(app, ctx);
        RankingEndpoints.MapRankingEndpoints(app, ctx);
        AdminAccountEndpoints.MapAdminAccountEndpoints(app, ctx);
        AdminGmEndpoints.MapAdminGmEndpoints(app, ctx, listenUrl);
        AuthAndHomeEndpoints.MapCatchAllEndpoint(app, ctx);

        return (app, ctx);
    }
}
