using AOOfflineServer.Assets;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Game;
using AOOfflineServer.Protocol;
using AOOfflineServer.Core.Storage;
using MessagePack;
using Microsoft.AspNetCore.StaticFiles;

namespace AOOfflineServer.Endpoints;

public sealed class AoEndpointContext
{
    private int _catchAllCount;

    public AoEndpointContext(
        PlayerDatabase db,
        PlayerStateService stateSvc,
        AoAssetStore assetStore,
        FileExtensionContentTypeProvider contentTypeProvider,
        int clientVersion,
        bool skipForceTutorial,
        GameConfigStore configStore,
        bool verboseLogging = true,
        LocalizationStore? localizationStore = null)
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
    }

    public PlayerDatabase Db { get; }
    public PlayerStateService StateSvc { get; }
    public AoAssetStore AssetStore { get; }
    public FileExtensionContentTypeProvider ContentTypeProvider { get; }
    public GameConfigStore ConfigStore { get; }
    public LocalizationStore Localization { get; }
    public int ClientVersion { get; }
    public bool SkipForceTutorial { get; }
    public bool VerboseLogging { get; }
    public int CatchAllCount => Volatile.Read(ref _catchAllCount);

    public void IncrementCatchAll() => Interlocked.Increment(ref _catchAllCount);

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
        if (preferredUserId > 0)
        {
            var byId = Db.GetById(preferredUserId);
            if (byId is not null) return byId;
        }

        var ses = TryDeserializeSession(sesBytes);
        if (ses is not null && ses.ID > 0)
        {
            var bySes = Db.GetById(ses.ID);
            if (bySes is not null) return bySes;
        }

        if (!string.IsNullOrWhiteSpace(guid))
        {
            return Db.GetOrCreateByGuid(guid);
        }

        return Db.GetByIdOrFirst(0) ?? Db.GetOrCreateByGuid(null);
    }

    public static void MapMultiPost(WebApplication app, IEnumerable<string> routes, Delegate handler)
    {
        foreach (var route in routes)
        {
            app.MapPost(route, handler);
        }
    }
}
