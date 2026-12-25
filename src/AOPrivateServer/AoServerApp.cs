using AOPrivateServer.Assets;
using AOPrivateServer.Config;
using AOPrivateServer.Endpoints;
using AOPrivateServer.Game;
using AOPrivateServer.Storage;
using Microsoft.AspNetCore.StaticFiles;

namespace AOPrivateServer;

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

        var port = builder.Configuration.GetValue("AOServer:ListenPort", 18180);
        var dbPath = builder.Configuration["AOServer:DatabasePath"] ?? "data/ao_offline.db";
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
            && Path.GetFileName(dbPath).Equals("ao_offline.db", StringComparison.OrdinalIgnoreCase))
        {
            var legacyDb = Path.Combine(Path.GetDirectoryName(dbPath) ?? string.Empty, "ao_private.db");
            if (File.Exists(legacyDb))
            {
                dbPath = legacyDb;
            }
        }

        builder.WebHost.UseUrls(listenUrlOverride ?? $"http://0.0.0.0:{port}");

        var app = builder.Build();
        var configStore = new GameConfigStore(configDir, autoReload: autoReloadConfig);
        if (configOverrides is null || !configOverrides.ContainsKey("AOServer:ConfigDir"))
        {
            GameConfigStore.SetDefault(configStore);
        }

        var db = new PlayerDatabase(dbPath);
        var locStore = new LocalizationStore(localizationDir, language);
        if (configOverrides is null || (!configOverrides.ContainsKey("AOServer:LocalizationDir") && !configOverrides.ContainsKey("AOServer:Language")))
        {
            LocalizationStore.SetDefault(locStore);
        }
        var locBundlesDir = Path.Combine(localizationDir, "compiled", "bundles");
        var localizedBannerDir = Path.Combine(localizationDir, "compiled", "banners", language);
        var enObbIndexCachePath = Path.Combine(configDir, "compiled", "en_obb_index.json");
        var assetStore = new AoAssetStore(assetCacheDir, customBundlesDir, enObbAssetsDir, enObbIndexCachePath, locBundlesDir, language);
        var stateSvc = new PlayerStateService(
            db,
            configStore,
            masterDataDir,
            spawnListDir,
            hasVersionAsset: assetStore.VersionListEntryCount > 0 ? assetStore.HasVersionPath : null,
            localizationStore: locStore);
        stateSvc.SetBannerDir(bannerDir, localizedBannerDir);
        var contentTypeProvider = new FileExtensionContentTypeProvider();

        app.Lifetime.ApplicationStopping.Register(() => configStore.Dispose());

        if (verboseLogging)
        {
            Console.WriteLine("============================================================");
            Console.WriteLine($"  Atelier Online JP v3.15.3 Local Offline Server");
            Console.WriteLine($"  Listening  : {listenUrlOverride ?? $"http://0.0.0.0:{port}"}");
            Console.WriteLine($"  SQLite DB  : {dbPath}");
            Console.WriteLine($"  CSV Config : {configStore.ConfigDir} (mode={configStore.Current.SourceMode}, tables={configStore.Current.LoadedTableCount}, autoReload={autoReloadConfig})");
            Console.WriteLine($"  Language   : {locStore.ActiveLanguage} (locSource={locStore.SourceMode}, keys={locStore.EntryCount}, locBundles={assetStore.LocalizedBundleCount})");
            Console.WriteLine($"  Assets Dir : {assetStore.CacheDir} (exists={assetStore.Exists}, files={assetStore.LocalCacheFileCount}, custom={assetStore.CustomBundleCount}, enObb={assetStore.EnObbWhitelistCount})");
            Console.WriteLine($"  EN OBB Dir : {(string.IsNullOrEmpty(assetStore.EnObbAssetsDir) ? "(not configured)" : assetStore.EnObbAssetsDir)}");
            Console.WriteLine($"  Manifest   : {assetStore.VersionListRelativePath ?? "n/a"} | lastupdate={assetStore.HeaderLastUpdate ?? "n/a"} | entries={assetStore.VersionListEntryCount}");
            Console.WriteLine($"  Tutorial   : SkipForceTutorial={skipForceTutorial} (forceFlags={configStore.Current.Global.ForceTutorialDfs.Length})");
            Console.WriteLine("============================================================");
        }

        var ctx = new AoEndpointContext(
            db,
            stateSvc,
            assetStore,
            contentTypeProvider,
            clientVersion,
            skipForceTutorial,
            verboseLogging,
            configStore,
            locStore);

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
        AuthAndHomeEndpoints.MapCatchAllEndpoint(app, ctx);

        return (app, ctx);
    }
}
