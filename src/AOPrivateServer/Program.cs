using AOPrivateServer.Assets;
using AOPrivateServer.Game;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;
using MessagePack;
using Microsoft.AspNetCore.StaticFiles;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var builder = WebApplication.CreateBuilder(args);

var port = builder.Configuration.GetValue("AOServer:ListenPort", 18180);
var dbPath = builder.Configuration["AOServer:DatabasePath"] ?? "data/ao_private.db";
var assetCacheDir = builder.Configuration["AOServer:AssetCacheDir"]
    ?? @"E:\PostGitHub\LastestAtelierOnlineDataJP\jp.nhnpa.SJAO\files\Caches";
var customBundlesDir = builder.Configuration["AOServer:CustomBundlesDir"]
    ?? @"E:\PostGitHub\AOPrivateServer\CustomBundles";
var clientVersion = builder.Configuration.GetValue("AOServer:ClientVersion", 31503);
var skipForceTutorial = builder.Configuration.GetValue("AOServer:SkipForceTutorial", false);

if (!Path.IsPathRooted(dbPath))
{
    dbPath = Path.Combine(AppContext.BaseDirectory, dbPath);
}
if (!Path.IsPathRooted(customBundlesDir))
{
    customBundlesDir = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, customBundlesDir));
}

builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

var app = builder.Build();
var db = new PlayerDatabase(dbPath);
var stateSvc = new PlayerStateService(db);
var assetStore = new AoAssetStore(assetCacheDir, customBundlesDir);
var contentTypeProvider = new FileExtensionContentTypeProvider();

Console.WriteLine("============================================================");
Console.WriteLine($"  Atelier Online JP v3.15.3 Local Private Server");
Console.WriteLine($"  Listening  : http://0.0.0.0:{port}");
Console.WriteLine($"  SQLite DB  : {dbPath}");
Console.WriteLine($"  Assets Dir : {assetStore.CacheDir} (exists={assetStore.Exists}, files={assetStore.LocalCacheFileCount}, custom={assetStore.CustomBundleCount})");
Console.WriteLine($"  Manifest   : {assetStore.VersionListRelativePath ?? "n/a"} | lastupdate={assetStore.HeaderLastUpdate ?? "n/a"} | entries={assetStore.VersionListEntryCount}");
Console.WriteLine($"  Tutorial   : SkipForceTutorial={skipForceTutorial} (forceFlags={StarterStateBuilder.ForceTutorialDfs.Length})");
Console.WriteLine("============================================================");

static string NowJst() => DateTime.UtcNow.AddHours(9).ToString("yyyy-MM-dd HH:mm:ss");

static string BaseOrigin(HttpRequest req) => $"{req.Scheme}://{req.Host}";

static IResult MsgPackResult<T>(T payload)
{
    var bytes = MessagePackSerializer.Serialize(payload);
    return Results.Bytes(bytes, "application/octet-stream");
}

static SessionData? TryDeserializeSession(byte[]? sesBytes)
{
    if (sesBytes is null) return null;
    try { return MessagePackSerializer.Deserialize<SessionData>(sesBytes); }
    catch { return null; }
}

static T? TryDeserialize<T>(byte[]? reqBytes) where T : class
{
    if (reqBytes is null) return null;
    try { return MessagePackSerializer.Deserialize<T>(reqBytes); }
    catch { return null; }
}

static UserInfoData ToUserInfo(PlayerAccount acc) => new()
{
    ID = acc.Id,
    CD = acc.Code,
    NA = acc.Name,
    PASS = string.Empty,
    URL = string.Empty // MUST be "" (non-empty/null opens EOS Refund window in Menu_Title!)
};

static async Task<(byte[]? SessionBytes, byte[]? RequestBytes, Dictionary<string, byte[]> Parts)> ParseAoRequestAsync(HttpRequest req)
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

        foreach (var kv in form)
        {
            Console.WriteLine($"    [FormField] {kv.Key} = {kv.Value}");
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

    return (sessionBytes, requestBytes, parts);
}

PlayerAccount ResolveAccount(byte[]? sesBytes, long preferredUserId = 0, string? guid = null)
{
    if (preferredUserId > 0)
    {
        var byId = db.GetById(preferredUserId);
        if (byId is not null) return byId;
    }

    var ses = TryDeserializeSession(sesBytes);
    if (ses is not null && ses.ID > 0)
    {
        var bySes = db.GetById(ses.ID);
        if (bySes is not null) return bySes;
    }

    if (!string.IsNullOrWhiteSpace(guid))
    {
        return db.GetOrCreateByGuid(guid);
    }

    return db.GetByIdOrFirst(0) ?? db.GetOrCreateByGuid(null);
}

// Health & diagnostic endpoint
app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    server = "AOPrivateServer",
    jst = NowJst(),
    assetCacheExists = assetStore.Exists,
    localCacheFileCount = assetStore.LocalCacheFileCount,
    manifestLastUpdate = assetStore.HeaderLastUpdate,
    manifestEntryCount = assetStore.VersionListEntryCount
}));

// Webview placeholder (News / Terms / Gacha Info)
app.MapGet("/webview/{**path}", (string? path) =>
    Results.Content($"<html><body><h3>Atelier Online Local Server</h3><p>WebView: {path}</p></body></html>", "text/html"));

// Local Asset / VersionHeader / VersionList / CustomBundles / Cache CDN endpoint
app.MapGet("/assets/{**assetPath}", (HttpRequest req, string assetPath) =>
{
    var hit = assetStore.Resolve(assetPath);
    if (hit is not null)
    {
        Console.WriteLine($"[ASSET HIT ] /assets/{assetPath}{req.QueryString} -> {hit.CacheName} ({hit.MatchMode})");
        if (hit.InMemoryBytes is not null)
            return Results.Bytes(hit.InMemoryBytes, "application/octet-stream");
        if (!contentTypeProvider.TryGetContentType(hit.FullPath, out var mime))
            mime = "application/octet-stream";
        return Results.File(hit.FullPath, mime);
    }

    Console.WriteLine($"[ASSET MISS] /assets/{assetPath}{req.QueryString}");
    return Results.NotFound();
});

// 1) POST /aoserver/nat/api/title/server/Info
app.MapPost("/aoserver/nat/api/title/server/Info", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path} from {req.HttpContext.Connection.RemoteIpAddress}");
    await ParseAoRequestAsync(req);

    var origin = BaseOrigin(req);
    var resp = new ServerInfoResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = 0, CNT = 1, CV = clientVersion },
        API = new TitleServerInfoData
        {
            URL = new TitleServerInfoUrl { API = $"{origin}/aoserver/nat/api/" },
            SFG = 0
        }
    };
    Console.WriteLine($"    [RESP] ServerInfo -> URL.API={resp.API.URL.API}, SFG={resp.API.SFG}");
    return MsgPackResult(resp);
});

// 2) POST /aoserver/nat/api/title/server/Status
app.MapPost("/aoserver/nat/api/title/server/Status", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    await ParseAoRequestAsync(req);

    var origin = BaseOrigin(req);
    // Note: GameDefine.get_AssetURL() appends "/Android/" to URL.ASS, so omit trailing slash on ASS!
    var resp = new ServerStatusResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = 0, CNT = 2, CV = clientVersion },
        API = new ServerStatusBody
        {
            URL = new ServerStatusUrlInfo
            {
                API = $"{origin}/aoserver/nat/api/",
                WEB = $"{origin}/webview/",
                ASS = $"{origin}/assets"
            }
        }
    };
    Console.WriteLine($"    [RESP] ServerStatus -> API={resp.API.URL.API}, ASS={resp.API.URL.ASS}");
    return MsgPackResult(resp);
});

// 3) POST /aoserver/nat/api/title/user/Create
app.MapPost("/aoserver/nat/api/title/user/Create", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (_, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<CreateUserRequest>(reqBytes);

    var account = db.GetOrCreateByGuid(parsed?.GUID, string.Empty, 0);
    var (_, scnt) = db.BumpSession(account.Id);

    var resp = new TitleUserCreateResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = new CreateUserBody
        {
            USER = new CreateUserInfo { ID = account.Id, CD = account.Code, GUID = account.Guid }
        }
    };
    Console.WriteLine($"    [RESP] UserCreate -> ID={account.Id}, CD={account.Code}, GUID={account.Guid}, NA={account.Name}");
    return MsgPackResult(resp);
});

// 4) POST /aoserver/nat/api/title/user/Exchange (reads APITitleUserExchange.Request { USER_ID } from req!)
app.MapPost("/aoserver/nat/api/title/user/Exchange", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<UserExchangeRequest>(reqBytes);

    var account = ResolveAccount(sesBytes, preferredUserId: parsed?.USER_ID ?? 0);
    var (_, scnt) = db.BumpSession(account.Id);

    var resp = new TitleUserCreateResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = new CreateUserBody
        {
            USER = new CreateUserInfo { ID = account.Id, CD = account.Code, GUID = account.Guid }
        }
    };
    Console.WriteLine($"    [RESP] UserExchange (req.USER_ID={parsed?.USER_ID}) -> ID={account.Id}, CD={account.Code}, GUID={account.Guid}");
    return MsgPackResult(resp);
});

// 5) POST /aoserver/nat/api/title/user/Research
app.MapPost("/aoserver/nat/api/title/user/Research", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<UserResearchRequest>(reqBytes);

    var account = ResolveAccount(sesBytes, preferredUserId: parsed?.USER_ID ?? 0, guid: parsed?.GUID);
    var (_, scnt) = db.BumpSession(account.Id);

    var resp = new TitleUserCreateResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = new CreateUserBody
        {
            USER = new CreateUserInfo { ID = account.Id, CD = account.Code, GUID = account.Guid }
        }
    };
    Console.WriteLine($"    [RESP] UserResearch -> ID={account.Id}, CD={account.Code}, GUID={account.Guid}");
    return MsgPackResult(resp);
});

// 6) POST /aoserver/nat/api/title/user/Oauth
// Verified against APITitleUserOauth.PostProcess & Menu_Title.<MenuUpdate>m__7:
//   - MUST return non-null USER with valid ID, CD, and URL="" (empty string!)
app.MapPost("/aoserver/nat/api/title/user/Oauth", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<UserOauthRequest>(reqBytes);

    var account = ResolveAccount(sesBytes, preferredUserId: parsed?.USER_ID ?? 0);
    var (_, scnt) = db.BumpSession(account.Id);

    var resp = new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account)
    };
    Console.WriteLine($"    [RESP] UserOauth (req.USER_ID={parsed?.USER_ID}, TYPE={parsed?.TYPE}) -> ID={account.Id}, CD={account.Code}, URL=\"\"");
    return MsgPackResult(resp);
});

// 7) POST /aoserver/nat/api/title/user/Login
app.MapPost("/aoserver/nat/api/title/user/Login", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<UserLoginRequest>(reqBytes);

    var account = ResolveAccount(sesBytes, preferredUserId: parsed?.ID ?? 0, guid: parsed?.GUID);
    var (_, scnt) = db.BumpSession(account.Id);

    var resp = new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account)
    };
    Console.WriteLine($"    [RESP] UserLogin -> ID={account.Id}, CD={account.Code}, NA={account.Name}, GEN={account.Gender}, SES=({resp.SES.ID},{scnt})");
    return MsgPackResult(resp);
});

// 8) POST /aoserver/nat/api/home/salon/Info
app.MapPost("/aoserver/nat/api/home/salon/Info", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var resp = new SalonInfoResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = new SalonInfoData
        {
            MAKE = new AppearanceInfoData
            {
                NAME = account.Name,
                GEN = account.Gender, // 0 -> opens OG Character Creation; >0 -> skips directly to AssetCheck
                HAI = account.Hair,
                HAI_C = account.HairColor,
                SKI = account.Skin,
                FAC = account.Face,
                EYE = account.Eye
            },
            PARTS = new SalonAppearanceDatabase()
        }
    };
    Console.WriteLine($"    [RESP] SalonInfo -> ID={account.Id}, NA={account.Name}, GEN={account.Gender}");
    return MsgPackResult(resp);
});

// 9) POST /aoserver/nat/api/home/salon/Choose
app.MapPost("/aoserver/nat/api/home/salon/Choose", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<SalonChooseRequest>(reqBytes);

    var account = ResolveAccount(sesBytes);
    if (parsed?.MAKE is not null)
    {
        account = db.UpdateAppearance(
            account.Id,
            parsed.MAKE.NAME,
            parsed.MAKE.GEN > 0 ? parsed.MAKE.GEN : 2,
            parsed.MAKE.HAI,
            parsed.MAKE.HAI_C,
            parsed.MAKE.SKI,
            parsed.MAKE.FAC,
            parsed.MAKE.EYE);
        stateSvc.SyncAppearance(account);
    }
    var (_, scnt) = db.BumpSession(account.Id);

    var mk = new AppearanceInfoData
    {
        NAME = account.Name,
        GEN = account.Gender,
        HAI = account.Hair,
        HAI_C = account.HairColor,
        SKI = account.Skin,
        FAC = account.Face,
        EYE = account.Eye
    };

    var resp = new SalonChooseResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = new SalonChooseData
        {
            CH = new CharaDetailData
            {
                DF = parsed?.DF > 0 ? parsed.DF : 1,
                MK = mk
            }
        }
    };
    Console.WriteLine($"    [RESP] SalonChoose -> ID={account.Id}, NA={account.Name}, GEN={account.Gender}");
    return MsgPackResult(resp);
});

// 10) POST /aoserver/nat/api/com/tuto/Summary
app.MapPost("/aoserver/nat/api/com/tuto/Summary", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var savedDfs = db.GetCompletedTutorialDfs(account.Id);
    var tuto = StarterStateBuilder.BuildTutorialStatusList(savedDfs, skipForceTutorial);

    var resp = new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        TUTO = tuto
    };
    Console.WriteLine($"    [RESP] TutorialSummary -> ID={account.Id}, flags={tuto.LIST.Length} (skipForce={skipForceTutorial})");
    return MsgPackResult(resp);
});

// 10b) POST /aoserver/nat/api/com/tuto/Finish
app.MapPost("/aoserver/nat/api/com/tuto/Finish", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<TutorialFinishRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    if (parsed is not null && parsed.DF > 0)
    {
        db.MarkTutorialFinished(account.Id, parsed.DF);
    }
    var (_, scnt) = db.BumpSession(account.Id);
    var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial);

    var resp = new TutorialFinishResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        TUTO = tuto,
        API = new TutorialFinishData
        {
            RWD = new PresentDetailData { ITEM = [], WTH = [] }
        }
    };
    Console.WriteLine($"    [RESP] TutorialFinish -> ID={account.Id}, finishedDF={parsed?.DF}, totalFlags={tuto.LIST.Length}");
    return MsgPackResult(resp);
});

// 11) POST /aoserver/nat/api/home/Enter
// Populates persistent player state (PTY, INV, WTH, GT, REG, ALC, PNT, QST, TUTO, DMS) + HomeEnter fields
app.MapPost("/aoserver/nat/api/home/Enter", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var (pty, inv, wth, gt, reg, alc, pnt, qst) = stateSvc.GetHomeSnapshot(account);
    var dms = stateSvc.BuildDailyMission();
    var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial);

    var resp = new HomeEnterResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        PTY = pty,
        QST = null, // OG delta-only: full list comes via quest2/Summary API; avoids re-queuing QuestAcheiveManager
        WTH = wth,
        GT = gt,
        PNT = pnt,
        ALC = alc,
        TUTO = tuto,
        REG = reg,
        INV = inv,
        DMS = dms,
        API = new HomeEnterData
        {
            MIN = [],
            PNT = new HomePresentInfo { CNT = pnt.CNT },
            MVD = 0,
            EXP_COEF = new FormulaData { G = 1.0, M = 1, R = 1, B = 100 },
            LV_LIMIT = new HomeLevelLimit { MIN_LV = 1, MAX_LV = 100 },
            LOGIN_BONUS = new LoginBonusResponseData { loginBonusList = [] },
            BNRS = [],
            GB = new HomeGachaBadgeInfo { IS_UPDT = 0, GI = new Dictionary<string, List<object>>() },
            TTL = new DegreeInfoData()
        }
    };
    Console.WriteLine($"    [RESP] HomeEnter -> ID={account.Id}, NA={account.Name}, PTY.MMB={pty.MMB?.Count}, INV.RCK={inv.RCK?.Count}, PNT={pnt.CNT}, QST_STORED={qst.LIST.Length} (QST=null), TUTO={tuto.LIST.Length}");
    return MsgPackResult(resp);
});

// 11b) POST /aoserver/nat/api/home/quest2/Fill (APISimple -> ResponseDataCommon)
app.MapPost("/aoserver/nat/api/home/quest2/Fill", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var qst = stateSvc.GetQuestSummary(account);
    var dms = stateSvc.BuildDailyMission();
    var resp = new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        QST = null,
        DMS = dms
    };
    Console.WriteLine($"    [RESP] Quest2Fill -> ID={account.Id}, QST_STORED={qst.LIST.Length} (QST=null)");
    return MsgPackResult(resp);
});

// 11c) POST /aoserver/nat/api/{home,explore/field}/quest2/Summary
async Task<IResult> HandleQuestSummary(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var qst = stateSvc.GetQuestSummary(account);
    var dms = stateSvc.BuildDailyMission();
    var resp = new QuestSummaryResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        QST = null,
        DMS = dms,
        API = qst
    };
    Console.WriteLine($"    [RESP] Quest2Summary -> ID={account.Id}, API.LIST={qst.LIST.Length}");
    return MsgPackResult(resp);
}
app.MapPost("/aoserver/nat/api/home/quest2/Summary", HandleQuestSummary);
app.MapPost("/aoserver/nat/api/explore/field/quest2/Summary", HandleQuestSummary);

// 11c-2) POST /aoserver/nat/api/{home,explore/field}/quest2/Show
async Task<IResult> HandleQuestShow(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<QuestShowRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var match = stateSvc.GetQuest(account, parsed?.DF ?? 0);
    var resp = new QuestShowResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = new QuestShowData { QST = match }
    };
    Console.WriteLine($"    [RESP] Quest2Show (req.DF={parsed?.DF}) -> DF={match.DF}, STT={match.STT}");
    return MsgPackResult(resp);
}
app.MapPost("/aoserver/nat/api/home/quest2/Show", HandleQuestShow);
app.MapPost("/aoserver/nat/api/explore/field/quest2/Show", HandleQuestShow);

// 11d) POST /aoserver/nat/api/com/hunt/Status (APIComHuntStatus -> HuntStatusResponse)
app.MapPost("/aoserver/nat/api/com/hunt/Status", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var resp = new HuntStatusResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = new HuntStatusData { STS = [] }
    };
    Console.WriteLine($"    [RESP] HuntStatus -> ID={account.Id}, API.STS=0");
    return MsgPackResult(resp);
});

// 11e) POST /aoserver/nat/api/com/mission/Title (APIComMissionTitle -> MissionTitleResponse)
app.MapPost("/aoserver/nat/api/com/mission/Title", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var resp = new MissionTitleResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = []
    };
    Console.WriteLine($"    [RESP] MissionTitle -> ID={account.Id}, API=0");
    return MsgPackResult(resp);
});

// 12) Auth / HSP stub (ERR=0)
app.MapPost("/aoserver/nat/api/com/auth/Hsp", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path} (HSP Auth stub)");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account)
    });
});

// 13) Friend, Banner, Daily Mission
app.MapPost("/aoserver/nat/api/com/friend/Info", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new FriendInfoResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = stateSvc.BuildFriendList()
    });
});

app.MapPost("/aoserver/nat/api/com/banner/Info", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new BannerInfoResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = stateSvc.BuildBannerInfo()
    });
});

app.MapPost("/aoserver/nat/api/com/mission/Daily", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var dms = stateSvc.BuildDailyMission();
    return MsgPackResult(new MissionDailyResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        DMS = dms,
        API = dms
    });
});

// 14) Explore Room, Field, Spot, Gate
app.MapPost("/aoserver/nat/api/explore/room/Create", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<ExploreRoomCreateRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var room = stateSvc.CreateRoom(account, parsed?.PHO, parsed?.DF ?? 1);
    Console.WriteLine($"    [RESP] RoomCreate -> RID={room.RID}, AreaDF={parsed?.DF}");
    return MsgPackResult(new ExploreRoomCreateResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = room
    });
});

app.MapPost("/aoserver/nat/api/explore/room/Info", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<ExploreRoomInfoRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var df = parsed?.DF > 0 ? parsed.DF : 1;
    return MsgPackResult(new ExploreRoomInfoResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = new ExploreRoomInfoData { FD = [new ExploreRoomSlotInfoData { DF = df, CNT = 1 }] }
    });
});

app.MapPost("/aoserver/nat/api/explore/room/Leave", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account)
    });
});

// Helper removed because Request body was already read in each endpoint; keep shared responder cleanly:
IResult BuildFieldEnterPayload(PlayerAccount account, int scnt, int areaId, string tag, string extra = "", bool isReload = false)
{
    var (field, qstDelta, reg) = stateSvc.OnEnterField(account, areaId, isReload);
    var (pty, inv, wth, gt, _, alc, pnt, _) = stateSvc.GetHomeSnapshot(account);
    Console.WriteLine($"    [RESP] {tag}{extra} -> Area={areaId}, SPT={field.SPT.Length}, ENS={field.ENS.Length}, GIM={field.GIM.Length}, NPC={field.NPC.Length}, EXPR='{field.EXPR}', QST_DELTA={qstDelta?.LIST?.Length ?? 0}");
    return MsgPackResult(new FieldEnterResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        PTY = pty,
        QST = qstDelta,
        WTH = wth,
        GT = gt,
        PNT = pnt,
        ALC = alc,
        REG = reg,
        INV = inv,
        API = field
    });
}

app.MapPost("/aoserver/nat/api/explore/field/Enter", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<ExploreFieldEnterRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return BuildFieldEnterPayload(account, scnt, parsed?.DF > 0 ? parsed.DF : 99, "FieldEnter");
});

app.MapPost("/aoserver/nat/api/explore/field/Enter2", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<ExploreFieldEnter2Request>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var areaId = stateSvc.ResolveRoomArea(parsed?.RID ?? 0);
    return BuildFieldEnterPayload(account, scnt, areaId, "FieldEnter2", $" (RID={parsed?.RID}, RNO={parsed?.RNO})");
});

app.MapPost("/aoserver/nat/api/explore/field/Reload", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<ExploreFieldReloadRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var areaId = stateSvc.ResolveRoomArea(parsed?.RID ?? 0);
    return BuildFieldEnterPayload(account, scnt, areaId, "FieldReload", $" (RID={parsed?.RID})", isReload: true);
});

app.MapPost("/aoserver/nat/api/explore/field/Join", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<ExploreFieldEnterRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return BuildFieldEnterPayload(account, scnt, parsed?.DF > 0 ? parsed.DF : 1, "FieldJoin");
});

app.MapPost("/aoserver/nat/api/explore/field/Destroy", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account)
    });
});

app.MapPost("/aoserver/nat/api/explore/field/spot/Pick", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<SpotPickRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var (data, invAdd, _) = stateSvc.PickSpot(account, parsed?.PP ?? 1, parsed?.US ?? 0);
    Console.WriteLine($"    [RESP] SpotPick (PP={parsed?.PP}, US={parsed?.US}) -> added DF={invAdd.RCK?.FirstOrDefault()?.DF}");
    return MsgPackResult(new SpotPickResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        INV_ADD = invAdd,
        API = data
    });
});

app.MapPost("/aoserver/nat/api/explore/field/gimmick/Activate", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<GimmickActivateRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var (data, invAdd) = stateSvc.ActivateGimmick(account, parsed?.GI ?? 0, parsed?.ITEM ?? 0);
    Console.WriteLine($"    [RESP] GimmickActivate (GI={parsed?.GI}, ITEM={parsed?.ITEM}) -> ACT={data.ACT}, added DF={invAdd.RCK?.FirstOrDefault()?.DF}");
    return MsgPackResult(new GimmickActivateResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        INV_ADD = invAdd,
        API = data
    });
});

app.MapPost("/aoserver/nat/api/explore/field/npc/quest/Talk", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<NpcQuestTalkRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var (data, qstDelta) = stateSvc.NpcQuestTalk(account, parsed?.DF ?? 0);
    Console.WriteLine($"    [RESP] NpcQuestTalk (DF={parsed?.DF}) -> QST={data.QST?.DF ?? 0}");
    return MsgPackResult(new QuestTalkResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        QST = qstDelta,
        API = data
    });
});

async Task<IResult> HandleFieldItemUse(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<FieldItemUseRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var ids = parsed?.USE?.Select(u => u.ID).ToArray() ?? [];
    var inv = stateSvc.UseFieldHealOrCure(account, ids);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        INV = inv
    });
}
app.MapPost("/aoserver/nat/api/explore/field/item/Heal", HandleFieldItemUse);
app.MapPost("/aoserver/nat/api/explore/field/item/Cure", HandleFieldItemUse);

app.MapPost("/aoserver/nat/api/explore/field/item/Sprinkle", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<FieldItemUseRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var ids = parsed?.USE?.Select(u => u.ID).ToArray() ?? [];
    var (data, inv) = stateSvc.UseFieldSprinkle(account, ids);
    return MsgPackResult(new ItemSprinkleResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        INV = inv,
        API = data
    });
});

async Task<IResult> HandleInventorySummary(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    _ = TryDeserialize<InventorySummaryRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        INV = stateSvc.GetInventory(account)
    });
}
app.MapPost("/aoserver/nat/api/explore/field/inventory/Summary", HandleInventorySummary);
app.MapPost("/aoserver/nat/api/home/inventory/Summary", HandleInventorySummary);

async Task<IResult> HandleInventoryDrop(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<InventoryDropRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var ids = parsed?.ITEM?.Select(i => i.ID).ToArray() ?? [];
    var inv = stateSvc.DropInventoryItems(account, ids);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        INV = inv
    });
}
app.MapPost("/aoserver/nat/api/explore/field/inventory/Drop", HandleInventoryDrop);
app.MapPost("/aoserver/nat/api/home/inventory/Drop", HandleInventoryDrop);

async Task<IResult> HandleGateInfo(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var info = stateSvc.GetGateInfo(account);
    return MsgPackResult(new GateInfoResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        GT = info.GT,
        API = info
    });
}
app.MapPost("/aoserver/nat/api/home/gate/Info", HandleGateInfo);
app.MapPost("/aoserver/nat/api/explore/field/gate/Info", HandleGateInfo);

async Task<IResult> HandleGateSimple(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var info = stateSvc.GetGateInfo(account);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        GT = info.GT
    });
}
app.MapPost("/aoserver/nat/api/explore/field/gate/Jump", HandleGateSimple);
app.MapPost("/aoserver/nat/api/explore/field/gate/Stamp", HandleGateSimple);

// 15) Explore Field Battle
app.MapPost("/aoserver/nat/api/explore/field/battle/Start", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<BattleStartRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var data = stateSvc.StartBattle(account, parsed?.BT ?? 0);
    Console.WriteLine($"    [RESP] BattleStart (BT={parsed?.BT}) -> ENM[0].DF={data.ENM.FirstOrDefault()?.DF}, PT={data.PT.Length}");
    return MsgPackResult(new BattleStartResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = data
    });
});

app.MapPost("/aoserver/nat/api/explore/field/battle/Finish", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<BattleFinishRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var (data, invAdd, pty, qst, wth) = stateSvc.FinishBattle(account, parsed);
    Console.WriteLine($"    [RESP] BattleFinish (BT={parsed?.BT}) -> EXP={data.EXP}, DR={data.DR.Length}, QST.ACH={data.QST.ACH.Length}");
    return MsgPackResult(new BattleFinishResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        PTY = pty,
        QST = qst,
        WTH = wth,
        INV_ADD = invAdd,
        API = data
    });
});

async Task<IResult> HandleBattleSimple(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account)
    });
}
app.MapPost("/aoserver/nat/api/explore/field/battle/Escape", HandleBattleSimple);
app.MapPost("/aoserver/nat/api/explore/field/battle/Annihilated", HandleBattleSimple);
app.MapPost("/aoserver/nat/api/explore/field/battle/Revive", HandleBattleSimple);
app.MapPost("/aoserver/nat/api/explore/field/battle/Join", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    _ = TryDeserialize<BattleJoinRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var joinData = stateSvc.BuildBattleJoin(account, 0);
    return MsgPackResult(new BattleJoinResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = joinData
    });
});

// 16) Alchemy
async Task<IResult> HandleAlchemyInfo(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var recipes = stateSvc.GetRecipes(account);
    var (_, inv, _, _, _, alc, _, _) = stateSvc.GetHomeSnapshot(account);
    return MsgPackResult(new AlchemyInfoResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        ALC = alc,
        INV = inv,
        API = recipes
    });
}
app.MapPost("/aoserver/nat/api/home/alchemy/Info", HandleAlchemyInfo);
app.MapPost("/aoserver/nat/api/explore/field/alchemy/Info", HandleAlchemyInfo);

async Task<IResult> HandleAlchemyRecipe(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var (_, inv, _, _, _, alc, _, _) = stateSvc.GetHomeSnapshot(account);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        ALC = alc,
        INV = inv
    });
}
app.MapPost("/aoserver/nat/api/home/alchemy/Recipe", HandleAlchemyRecipe);
app.MapPost("/aoserver/nat/api/explore/field/alchemy/Recipe", HandleAlchemyRecipe);

async Task<IResult> HandleAlchemyConfirm(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<AlchemyConfirmRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new AlchemyConfirmResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = stateSvc.ConfirmAlchemy(parsed)
    });
}
app.MapPost("/aoserver/nat/api/home/alchemy/Confirm", HandleAlchemyConfirm);
app.MapPost("/aoserver/nat/api/explore/field/alchemy/Confirm", HandleAlchemyConfirm);

async Task<IResult> HandleAlchemyAlter(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<AlchemyAlterRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    var (data, alc, invAdd, _) = stateSvc.ExecuteAlchemy(account, parsed);
    var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial);
    Console.WriteLine($"    [RESP] AlchemyAlter (DF={parsed?.DF}, TUTO={parsed?.TUTO?.DF}) -> ALC=Lv{alc.LV}({alc.EXP}/{alc.EXN}), crafted={invAdd.RCK?.FirstOrDefault()?.DF}");
    return MsgPackResult(new AlchemyAlterResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        ALC = alc,
        TUTO = tuto,
        INV_ADD = invAdd,
        API = data
    });
}
app.MapPost("/aoserver/nat/api/home/alchemy/Alter", HandleAlchemyAlter);
app.MapPost("/aoserver/nat/api/explore/field/alchemy/Alter", HandleAlchemyAlter);

async Task<IResult> HandleAlchemyPickTrait(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account)
    });
}
app.MapPost("/aoserver/nat/api/home/alchemy/PickTrait", HandleAlchemyPickTrait);
app.MapPost("/aoserver/nat/api/explore/field/alchemy/PickTrait", HandleAlchemyPickTrait);

// 17) Forge / Composite (Main09_Composite)
async Task<IResult> HandleForgeSummary(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        INV = stateSvc.GetInventory(account),
        WTH = stateSvc.GetWealth(account)
    });
}
app.MapPost("/aoserver/nat/api/home/forge/Summary", HandleForgeSummary);
app.MapPost("/aoserver/nat/api/explore/field/forge/Summary", HandleForgeSummary);

async Task<IResult> HandleForgeInfo(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<ForgeInfoRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var info = stateSvc.GetForgeInfo(account, parsed?.ID ?? 0);
    return MsgPackResult(new ForgeInfoResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = info
    });
}
app.MapPost("/aoserver/nat/api/home/forge/Info", HandleForgeInfo);
app.MapPost("/aoserver/nat/api/explore/field/forge/Info", HandleForgeInfo);

async Task<IResult> HandleForgeEnforce(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<ForgeEnforceRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var (res, wth, inv) = stateSvc.ExecuteForgeEnforce(account, parsed);
    var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial);
    Console.WriteLine($"    [RESP] ForgeEnforce (TAR={parsed?.TAR}, TUTO={parsed?.TUTO?.DF}) -> NewLv={res.INFO.AF.LV}");
    return MsgPackResult(new ForgeResultResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        WTH = wth,
        INV = inv,
        TUTO = tuto,
        API = res
    });
}
app.MapPost("/aoserver/nat/api/home/forge/Enforce", HandleForgeEnforce);
app.MapPost("/aoserver/nat/api/explore/field/forge/Enforce", HandleForgeEnforce);

// 18) Shop Gacha (Poppy Tutorial Gacha & Normal Gacha)
app.MapPost("/aoserver/nat/api/home/shop/gacha/Info", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new GachaInfoResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = stateSvc.GetGachaInfo()
    });
});

app.MapPost("/aoserver/nat/api/home/shop/gacha/Show", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ShopGachaShowResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = stateSvc.GetGachaShow()
    });
});

async Task<IResult> HandleGachaLot(HttpRequest req, int count)
{
    Console.WriteLine($"\n[API] POST {req.Path} (count={count})");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var (lot, invAdd, wth, _) = stateSvc.ExecuteGachaLot(account, count);
    return MsgPackResult(new ShopGachaLotResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        WTH = wth,
        INV_ADD = invAdd,
        API = lot
    });
}
app.MapPost("/aoserver/nat/api/home/shop/gacha/Lot", (HttpRequest req) => HandleGachaLot(req, 1));
app.MapPost("/aoserver/nat/api/home/shop/gacha/Lot10", (HttpRequest req) => HandleGachaLot(req, 10));
app.MapPost("/aoserver/nat/api/home/shop/gacha/LotP", (HttpRequest req) => HandleGachaLot(req, 1));

app.MapPost("/aoserver/nat/api/home/shop/gacha/Disassemble", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ShopGachaDisassembleResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = []
    });
});

// 19) Quests (Start, Achieve, Deliver, Giveup, Departure)
async Task<IResult> HandleQuestStart(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<QuestStartRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var (data, qst) = stateSvc.StartQuest(account, parsed?.DF ?? 0, parsed?.TUTO?.DF ?? 0);
    var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial);
    Console.WriteLine($"    [RESP] QuestStart (DF={parsed?.DF}, TUTO={parsed?.TUTO?.DF})");
    return MsgPackResult(new QuestStartResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        QST = qst,
        TUTO = tuto,
        API = data
    });
}
app.MapPost("/aoserver/nat/api/home/quest2/Start", HandleQuestStart);
app.MapPost("/aoserver/nat/api/explore/field/quest2/Start", HandleQuestStart);

async Task<IResult> HandleQuestDeliver(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<QuestDeliverRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var (data, qst, wth, inv) = stateSvc.DeliverQuest(
        account,
        parsed?.DF ?? 0,
        parsed?.DLV?.Select(d => d.ID).ToArray() ?? []);
    return MsgPackResult(new QuestDeliverResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        QST = qst,
        WTH = wth,
        INV = inv,
        API = data
    });
}
app.MapPost("/aoserver/nat/api/home/quest2/Deliver", HandleQuestDeliver);
app.MapPost("/aoserver/nat/api/explore/field/quest2/Deliver", HandleQuestDeliver);

async Task<IResult> HandleQuestAchieve(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<QuestAchieveRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var (qst, invAdd, wth, pnt) = stateSvc.AchieveQuest(account, parsed?.DF ?? 0);
    Console.WriteLine($"    [RESP] QuestAchieve (DF={parsed?.DF}) -> deltaQuests={string.Join(",", (qst?.LIST ?? []).Select(q => $"{q.DF}:{q.STT}"))}");
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        QST = qst,
        WTH = wth,
        PNT = pnt,
        INV_ADD = invAdd
    });
}
app.MapPost("/aoserver/nat/api/home/quest2/Achieve", HandleQuestAchieve);
app.MapPost("/aoserver/nat/api/explore/field/quest2/Achieve", HandleQuestAchieve);

async Task<IResult> HandleQuestGiveup(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<QuestGiveupRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var (data, qst) = stateSvc.GiveupQuest(account, parsed?.DF ?? 0);
    return MsgPackResult(new QuestGiveupResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        QST = qst,
        API = data
    });
}
app.MapPost("/aoserver/nat/api/home/quest2/Giveup", HandleQuestGiveup);
app.MapPost("/aoserver/nat/api/explore/field/quest2/Giveup", HandleQuestGiveup);

app.MapPost("/aoserver/nat/api/home/quest2/Departure", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<QuestDepartureRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    if (parsed?.TUTO is { DF: > 0 })
    {
        db.MarkTutorialFinished(account.Id, parsed.TUTO.DF);
    }
    var (_, scnt) = db.BumpSession(account.Id);
    var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        TUTO = tuto
    });
});

// 20) Party (Info, Item, Equip, Member)
async Task<IResult> HandlePartyInfo(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        PTY = stateSvc.GetParty(account),
        INV = stateSvc.GetInventory(account)
    });
}
app.MapPost("/aoserver/nat/api/home/party/Info", HandlePartyInfo);
app.MapPost("/aoserver/nat/api/explore/field/party/Info", HandlePartyInfo);

async Task<IResult> HandlePartyItemInfo(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var (itm, pty, inv) = stateSvc.GetPartyItemInfo(account);
    Console.WriteLine($"    [RESP] PartyItemInfo -> MANU={itm.MANU?.LIST?.Count ?? 0}, AUTO={itm.AUTO?.Count ?? 0}, ENB={itm.ENB?.Count ?? 0}");
    return MsgPackResult(new PartyItemChooseResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        PTY = pty,
        INV = inv,
        API = itm
    });
}
app.MapPost("/aoserver/nat/api/home/party/item/Info", HandlePartyItemInfo);
app.MapPost("/aoserver/nat/api/explore/field/party/item/Info", HandlePartyItemInfo);
app.MapPost("/aoserver/nat/api/home/party/equip/Info", HandlePartyInfo);
app.MapPost("/aoserver/nat/api/explore/field/party/equip/Info", HandlePartyInfo);
app.MapPost("/aoserver/nat/api/home/party/member/Info", HandlePartyInfo);
app.MapPost("/aoserver/nat/api/explore/field/party/member/Info", HandlePartyInfo);
app.MapPost("/aoserver/nat/api/home/party/member/Choose", HandlePartyInfo);
app.MapPost("/aoserver/nat/api/explore/field/party/member/Choose", HandlePartyInfo);

async Task<IResult> HandlePartyMemberShow(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<PartyMemberShowRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var data = stateSvc.ShowPartyMember(account, parsed?.DF ?? 1);
    return MsgPackResult(new PartyMemberShowResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = data
    });
}
app.MapPost("/aoserver/nat/api/home/party/member/Show", HandlePartyMemberShow);
app.MapPost("/aoserver/nat/api/explore/field/party/member/Show", HandlePartyMemberShow);

async Task<IResult> HandlePartyItemChoose(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<PartyItemChooseRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var (itm, pty) = stateSvc.ChoosePartyItems(account, parsed);
    var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial);
    Console.WriteLine($"    [RESP] PartyItemChoose -> MANU={itm.MANU?.LIST?.Count ?? 0}, TUTO={parsed?.TUTO?.DF ?? 0}");
    return MsgPackResult(new PartyItemChooseResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        PTY = pty,
        INV = stateSvc.GetInventory(account),
        TUTO = tuto,
        API = itm
    });
}
app.MapPost("/aoserver/nat/api/home/party/item/Choose", HandlePartyItemChoose);
app.MapPost("/aoserver/nat/api/explore/field/party/item/Choose", HandlePartyItemChoose);

async Task<IResult> HandlePartyEquipChoose(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<PartyEquipChooseRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var pty = stateSvc.ChoosePartyEquip(account, parsed);
    var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial);
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        PTY = pty,
        INV = stateSvc.GetInventory(account),
        TUTO = tuto
    });
}
app.MapPost("/aoserver/nat/api/home/party/equip/Choose", HandlePartyEquipChoose);
app.MapPost("/aoserver/nat/api/explore/field/party/equip/Choose", HandlePartyEquipChoose);

async Task<IResult> HandlePartyEquipRecommend(HttpRequest req)
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<PartyEquipRecommendRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    return MsgPackResult(new ResponseData<PartyEquipRecommendData>
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = stateSvc.RecommendPartyEquip(account, parsed?.DF ?? 1)
    });
}
app.MapPost("/aoserver/nat/api/home/party/equip/Recommend", HandlePartyEquipRecommend);
app.MapPost("/aoserver/nat/api/explore/field/party/equip/Recommend", HandlePartyEquipRecommend);

// 21) Present Box (Main14_Present)
app.MapPost("/aoserver/nat/api/home/present/Summary", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var pnt = stateSvc.GetPresentList(account);
    Console.WriteLine($"    [RESP] PresentSummary -> CNT={pnt.CNT}");
    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        PNT = pnt
    });
});

app.MapPost("/aoserver/nat/api/home/present/Receive", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, reqBytes, _) = await ParseAoRequestAsync(req);
    var parsed = TryDeserialize<PresentReceiveRequest>(reqBytes);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var ids = parsed?.LIST?.Select(x => x.ID).ToArray() ?? [];
    var (res, pnt, invAdd, wth, _) = stateSvc.ReceivePresents(account, ids);
    Console.WriteLine($"    [RESP] PresentReceive -> received={res.PRD.Count}, remaining={pnt.CNT}");
    return MsgPackResult(new PresentReceiveResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        WTH = wth,
        PNT = pnt,
        INV_ADD = invAdd,
        API = res
    });
});

// 22) Player Profile Info (used by Game_UI_GateMap.CheckDegreeOFHardMode when opening GateMap)
app.MapPost("/aoserver/nat/api/com/profile/Info", async (HttpRequest req) =>
{
    Console.WriteLine($"\n[API] POST {req.Path}");
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);
    var info = stateSvc.GetPlayerInfo(account);
    Console.WriteLine($"    [RESP] ComProfileInfo -> ID={account.Id}, TTLS={info.TTLS.Length}");
    return MsgPackResult(new ProfileInfoResponse
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account),
        API = info
    });
});

// 23) Local Dev Reset Endpoint
app.MapPost("/admin/reset", () =>
{
    stateSvc.ResetAll();
    Console.WriteLine("\n[ADMIN] Reset all players (fresh GEN=0 tutorial/Ch1 state)");
    return Results.Json(new { ok = true });
});

// Catch-All Request-Driven Logger for EVERY other route (so we immediately see what the client calls next!)
app.Map("/{**catchAll}", async (HttpRequest req, string? catchAll) =>
{
    Console.WriteLine($"\n[CATCH-ALL] {req.Method} /{catchAll} (ContentType={req.ContentType}, Len={req.ContentLength})");
    foreach (var h in req.Headers)
    {
        if (h.Key is "Cookie" or "User-Agent" or "X-Unity-Version" or "Host")
            Console.WriteLine($"    [Header] {h.Key}: {h.Value}");
    }
    var (sesBytes, _, _) = await ParseAoRequestAsync(req);
    var account = ResolveAccount(sesBytes);
    var (_, scnt) = db.BumpSession(account.Id);

    return MsgPackResult(new ResponseDataCommon
    {
        ERR = 0,
        SVR = new ServerInfoData { MODE = 0, TIME = NowJst() },
        SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
        USER = ToUserInfo(account)
    });
});

app.Run();
