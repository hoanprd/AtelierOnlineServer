using AOOfflineServer.Assets;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Game;
using AOOfflineServer.Game.Services;
using AOOfflineServer.Protocol;
using AOOfflineServer.Core.Storage;
using MessagePack;
using Microsoft.AspNetCore.StaticFiles;

namespace AOOfflineServer.Endpoints;

public sealed class AoEndpointContext
{
    public const string HttpItemPlayerId = "ao.playerId";
    public const string HttpItemPlayerName = "ao.playerName";
    public const string HttpItemIsCatchAll = "ao.isCatchAll";

    private int _catchAllCount;
    private readonly IHttpContextAccessor? _httpContextAccessor;

    public AoEndpointContext(
        PlayerDatabase db,
        PlayerStateService stateSvc,
        AoAssetStore assetStore,
        FileExtensionContentTypeProvider contentTypeProvider,
        int clientVersion,
        bool skipForceTutorial,
        GameConfigStore configStore,
        bool verboseLogging = true,
        LocalizationStore? localizationStore = null,
        GmPresenceService? gmPresence = null,
        GmIconPackService? gmIcons = null,
        CsvBackupService? csvBackups = null,
        GmToolService? gmTool = null,
        IHttpContextAccessor? httpContextAccessor = null)
    {
        Db = db;
        StateSvc = stateSvc;
        AssetStore = assetStore;
        ContentTypeProvider = contentTypeProvider;
        ClientVersion = clientVersion;
        SkipForceTutorial = skipForceTutorial;
        VerboseLogging = verboseLogging;
        ConfigStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        Localization = localizationStore ?? new LocalizationStore(AoPathResolver.ResolveRepoOrEnvPath(null, "AO_LOCALIZATION_DIR", "localization"), "jp");
        GmPresence = gmPresence ?? new GmPresenceService();
        GmIcons = gmIcons ?? new GmIconPackService(ConfigStore.ConfigDir, AoPathResolver.FindRepoRoot());
        CsvBackups = csvBackups ?? new CsvBackupService(ConfigStore);
        GmTool = gmTool ?? new GmToolService(Db, StateSvc.Store, StateSvc.Master, Localization, AssetStore, StateSvc.Event, StateSvc.AlchemyAndShop, GmPresence, GmIcons, CsvBackups, ClientVersion);
        _httpContextAccessor = httpContextAccessor;
    }

    public PlayerDatabase Db { get; }
    public PlayerStateService StateSvc { get; }
    public AoAssetStore AssetStore { get; }
    public FileExtensionContentTypeProvider ContentTypeProvider { get; }
    public GameConfigStore ConfigStore { get; }
    public LocalizationStore Localization { get; }
    public GmPresenceService GmPresence { get; }
    public GmIconPackService GmIcons { get; }
    public CsvBackupService CsvBackups { get; }
    public GmToolService GmTool { get; }
    public int ClientVersion { get; }
    public bool SkipForceTutorial { get; }
    public bool VerboseLogging { get; }
    public int CatchAllCount => Volatile.Read(ref _catchAllCount);

    public static bool IsLoopbackRequest(HttpContext httpCtx)
    {
        var remoteIp = httpCtx.Connection.RemoteIpAddress;
        // Allow null only in ASP.NET TestServer / in-memory unit harnesses; reject any real non-loopback IP.
        return remoteIp is null || System.Net.IPAddress.IsLoopback(remoteIp);
    }

    public static IResult LoopbackForbidden() =>
        Results.Json(
            new { ok = false, error = "Admin/GM endpoints are restricted to loopback (127.0.0.1 / ::1) only." },
            statusCode: StatusCodes.Status403Forbidden);

    public void IncrementCatchAll()
    {
        Interlocked.Increment(ref _catchAllCount);
        var hc = _httpContextAccessor?.HttpContext;
        if (hc is not null) hc.Items[HttpItemIsCatchAll] = true;
    }

    public void Log(string message)
    {
        if (VerboseLogging)
        {
            Console.WriteLine(message);
        }
    }

    public static string NowJst() => DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");

    public static string BaseOrigin(HttpRequest req) => $"{req.Scheme}://{req.Host}";

    public static IResult MsgPackResult<T>(T payload)
    {
        var bytes = MessagePackSerializer.Serialize(payload);
        return Results.Bytes(bytes, "application/octet-stream");
    }

    public static SessionData? TryDeserializeSession(byte[]? sesBytes)
    {
        if (sesBytes is null) return null;
        try { return MessagePackSerializer.Deserialize<SessionData>(sesBytes); }
        catch { return null; }
    }

    public static T? TryDeserialize<T>(byte[]? reqBytes) where T : class
    {
        if (reqBytes is null) return null;
        try { return MessagePackSerializer.Deserialize<T>(reqBytes); }
        catch { return null; }
    }

    public static UserInfoData ToUserInfo(PlayerAccount acc) => new()
    {
        ID = acc.Id,
        CD = acc.Code,
        NA = acc.Name,
        PASS = string.Empty,
        URL = string.Empty // MUST be "" (non-empty/null opens EOS Refund window in Menu_Title!)
    };

    public async Task<(byte[]? SessionBytes, byte[]? RequestBytes, Dictionary<string, byte[]> Parts)> ParseAoRequestAsync(HttpRequest req)
    {
        var parts = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        byte[]? sessionBytes = null;
        byte[]? requestBytes = null;

        if (req.HasFormContentType)
        {
            var form = await req.ReadFormAsync();
            foreach (var file in form.Files)
            {
                using var ms = new MemoryStream();
                await file.CopyToAsync(ms);
                var data = ms.ToArray();
                parts[file.Name] = data;
                if (file.Name.Contains("ses", StringComparison.OrdinalIgnoreCase)) sessionBytes = data;
                else if (file.Name.Contains("req", StringComparison.OrdinalIgnoreCase) || file.Name.Contains("api", StringComparison.OrdinalIgnoreCase)) requestBytes = data;
            }

            if (sessionBytes is null && requestBytes is null && form.Files.Count >= 1)
            {
                sessionBytes = parts.Values.ElementAtOrDefault(0);
                requestBytes = parts.Values.ElementAtOrDefault(1);
            }

            if (VerboseLogging)
            {
                foreach (var kv in form)
                {
                    Console.WriteLine($"    [FormField] {kv.Key} = {kv.Value}");
                }
            }
        }
        else
        {
            using var ms = new MemoryStream();
            await req.Body.CopyToAsync(ms);
            if (ms.Length > 0)
            {
                requestBytes = ms.ToArray();
                parts["raw"] = requestBytes;
            }
        }

        if (VerboseLogging)
        {
            foreach (var (name, bytes) in parts)
            {
                string decoded;
                try
                {
                    decoded = MessagePackSerializer.ConvertToJson(bytes);
                }
                catch
                {
                    decoded = $"<raw {bytes.Length}B hex={Convert.ToHexString(bytes.AsSpan(0, Math.Min(bytes.Length, 32)))}>";
                }
                Console.WriteLine($"    [Part:{name}] ({bytes.Length}B) {decoded}");
            }
        }

        return (sessionBytes, requestBytes, parts);
    }

    public PlayerAccount? TryGetActiveAccount()
    {
        var activeId = Db.GetActivePlayerId();
        return activeId > 0 ? Db.GetById(activeId) : null;
    }

    public PlayerAccount ResolveAccount(byte[]? sesBytes, long preferredUserId = 0, string? guid = null)
    {
        PlayerAccount acc;
        if (preferredUserId > 0)
        {
            var byId = Db.GetById(preferredUserId);
            if (byId is not null) { acc = byId; goto Stamp; }
        }

        var ses = TryDeserializeSession(sesBytes);
        if (ses is not null && ses.ID > 0)
        {
            var bySes = Db.GetById(ses.ID);
            if (bySes is not null) { acc = bySes; goto Stamp; }
        }

        if (!string.IsNullOrWhiteSpace(guid))
        {
            acc = Db.GetOrCreateByGuid(guid);
            goto Stamp;
        }

        acc = Db.GetByIdOrFirst(0) ?? Db.GetOrCreateByGuid(null);

    Stamp:
        var hc = _httpContextAccessor?.HttpContext;
        if (hc is not null)
        {
            hc.Items[HttpItemPlayerId] = acc.Id;
            hc.Items[HttpItemPlayerName] = acc.Name;
        }
        return acc;
    }

    public static void MapMultiPost(WebApplication app, IEnumerable<string> routes, Delegate handler)
    {
        foreach (var route in routes)
        {
            app.MapPost(route, handler);
        }
    }
}
