using AOPrivateServer.Assets;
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
        if (configOverrides is not null)
        {
            builder.Configuration.AddInMemoryCollection(configOverrides);
        }

        var port = builder.Configuration.GetValue("AOServer:ListenPort", 18180);
        var dbPath = builder.Configuration["AOServer:DatabasePath"] ?? "data/ao_private.db";
        var assetCacheDir = skipAssetStoreInit
            ? string.Empty
            : builder.Configuration["AOServer:AssetCacheDir"]
                ?? @"E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches";
        var customBundlesDir = skipAssetStoreInit
            ? null
            : builder.Configuration["AOServer:CustomBundlesDir"]
                ?? @"E:\PostGitHub\AOPrivateServer\CustomBundles";
        var clientVersion = builder.Configuration.GetValue("AOServer:ClientVersion", 31503);
        var skipForceTutorial = builder.Configuration.GetValue("AOServer:SkipForceTutorial", false);
        var verboseLogging = builder.Configuration.GetValue("AOServer:VerboseLogging", true);

        if (!Path.IsPathRooted(dbPath))
        {
            dbPath = Path.Combine(AppContext.BaseDirectory, dbPath);
        }
        if (!string.IsNullOrWhiteSpace(customBundlesDir) && !Path.IsPathRooted(customBundlesDir))
        {
            customBundlesDir = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, customBundlesDir));
        }

        builder.WebHost.UseUrls(listenUrlOverride ?? $"http://0.0.0.0:{port}");

        var app = builder.Build();
        var db = new PlayerDatabase(dbPath);
        var stateSvc = new PlayerStateService(db);
        var assetStore = new AoAssetStore(assetCacheDir, customBundlesDir);
        var contentTypeProvider = new FileExtensionContentTypeProvider();

        if (verboseLogging)
        {
            Console.WriteLine("============================================================");
            Console.WriteLine($"  Atelier Online JP v3.15.3 Local Private Server");
            Console.WriteLine($"  Listening  : {listenUrlOverride ?? $"http://0.0.0.0:{port}"}");
            Console.WriteLine($"  SQLite DB  : {dbPath}");
            Console.WriteLine($"  Assets Dir : {assetStore.CacheDir} (exists={assetStore.Exists}, files={assetStore.LocalCacheFileCount}, custom={assetStore.CustomBundleCount})");
            Console.WriteLine($"  Manifest   : {assetStore.VersionListRelativePath ?? "n/a"} | lastupdate={assetStore.HeaderLastUpdate ?? "n/a"} | entries={assetStore.VersionListEntryCount}");
            Console.WriteLine($"  Tutorial   : SkipForceTutorial={skipForceTutorial} (forceFlags={StarterStateBuilder.ForceTutorialDfs.Length})");
            Console.WriteLine("============================================================");
        }

        var ctx = new AoEndpointContext(
            db,
            stateSvc,
            assetStore,
            contentTypeProvider,
            clientVersion,
            skipForceTutorial,
            verboseLogging);

        AuthAndHomeEndpoints.MapAuthAndHomeEndpoints(app, ctx);
        FieldAndDungeonEndpoints.MapFieldAndDungeonEndpoints(app, ctx);
        BattleEndpoints.MapBattleEndpoints(app, ctx);
        AlchemyAndShopEndpoints.MapAlchemyAndShopEndpoints(app, ctx);
        QuestAndPartyEndpoints.MapQuestAndPartyEndpoints(app, ctx);
        AuthAndHomeEndpoints.MapCatchAllEndpoint(app, ctx);

        return (app, ctx);
    }
}
