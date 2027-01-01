using AOOfflineServer.Game;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Endpoints;

public static class AuthAndHomeEndpoints
{
    private sealed record AdminEventToggleRequest(int EventId, bool Enabled, bool PersistCsv = false);
    private sealed record AdminAdventSwitchRequest(int EventId, bool PersistCsv = false);

    public static void MapAuthAndHomeEndpoints(WebApplication app, AoEndpointContext ctx)
    {
        MapStaticAndAssetRoutes(app, ctx);
        MapTitleAndAuthRoutes(app, ctx);
        MapSalonTutorialAndHomeRoutes(app, ctx);
        MapSocialAndPresentRoutes(app, ctx);
        MapProfileAndAdminRoutes(app, ctx);
    }

    private static void MapStaticAndAssetRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var assetStore = ctx.AssetStore;
        var contentTypeProvider = ctx.ContentTypeProvider;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;

        // Health & diagnostic endpoint
        app.MapGet("/health", () => Results.Ok(new
        {
            status = "ok",
            server = "AOOfflineServer",
            language = ctx.Localization.ActiveLanguage,
            locSource = ctx.Localization.SourceMode,
            localizedBundleCount = assetStore.LocalizedBundleCount,
            jst = AoEndpointContext.NowJst(),
            assetCacheExists = assetStore.Exists,
            localCacheFileCount = assetStore.LocalCacheFileCount,
            customBundleCount = assetStore.CustomBundleCount,
            enObbWhitelistCount = assetStore.EnObbWhitelistCount,
            manifestLastUpdate = assetStore.HeaderLastUpdate,
            manifestEntryCount = assetStore.VersionListEntryCount,
            activeAccountId = db.GetActivePlayerId(),
            accountCount = db.ListAccounts().Count,
            catchAllCount = ctx.CatchAllCount,
            configDir = ctx.ConfigStore.ConfigDir,
            configSource = ctx.ConfigStore.Current.SourceMode,
            configReloadCount = ctx.ConfigStore.ReloadCount,
            configLoadedUtc = ctx.ConfigStore.LastLoadedUtc,
            configTables = ctx.ConfigStore.Current.LoadedTableCount,
            configLastError = ctx.ConfigStore.LastError
        }));

        // Webview placeholder (News / Terms / Gacha Info)
        app.MapGet("/webview/{**path}", (string? path) =>
            Results.Content($"<html><body><h3>Atelier Online Local Server</h3><p>WebView: {path}</p></body></html>", "text/html"));
        app.MapGet("/favicon.ico", () => Results.NoContent());

        // Generated JP Event Banner endpoint (consumed by native UIBanner.Regist(http://...))
        app.MapGet("/banners/{fileName}", (string fileName) =>
        {
            var fullPath = stateSvc.ResolveBannerFilePath(fileName);
            if (fullPath is null) return Results.NotFound();
            return Results.File(fullPath, "image/png");
        });

        // Local Asset / VersionHeader / VersionList / CustomBundles / Cache CDN endpoint
        app.MapGet("/assets/{**assetPath}", (HttpRequest req, string assetPath) =>
        {
            var hit = assetStore.Resolve(assetPath);
            if (hit is not null)
            {
                ctx.Log($"[ASSET HIT ] /assets/{assetPath}{req.QueryString} -> {hit.CacheName} ({hit.MatchMode})");
                if (hit.InMemoryBytes is not null)
                    return Results.Bytes(hit.InMemoryBytes, "application/octet-stream");
                if (!contentTypeProvider.TryGetContentType(hit.FullPath, out var mime))
                    mime = "application/octet-stream";
                return Results.File(hit.FullPath, mime);
            }

            ctx.Log($"[ASSET MISS] /assets/{assetPath}{req.QueryString}");
            return Results.NotFound();
        });

    }

    private static void MapTitleAndAuthRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var assetStore = ctx.AssetStore;
        var contentTypeProvider = ctx.ContentTypeProvider;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;
        // 1) POST /aoserver/nat/api/title/server/Info
        app.MapPost("/aoserver/nat/api/title/server/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path} from {req.HttpContext.Connection.RemoteIpAddress}");
            await ctx.ParseAoRequestAsync(req);

            var origin = AoEndpointContext.BaseOrigin(req);
            var resp = new ServerInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = 0, CNT = 1, CV = clientVersion },
                API = new TitleServerInfoData
                {
                    URL = new TitleServerInfoUrl { API = $"{origin}/aoserver/nat/api/" },
                    SFG = 0
                }
            };
            ctx.Log($"    [RESP] ServerInfo -> URL.API={resp.API.URL.API}, SFG={resp.API.SFG}");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 2) POST /aoserver/nat/api/title/server/Status
        app.MapPost("/aoserver/nat/api/title/server/Status", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            await ctx.ParseAoRequestAsync(req);

            var origin = AoEndpointContext.BaseOrigin(req);
            // Note: GameDefine.get_AssetURL() appends "/Android/" to URL.ASS, so omit trailing slash on ASS!
            var resp = new ServerStatusResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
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
            ctx.Log($"    [RESP] ServerStatus -> API={resp.API.URL.API}, ASS={resp.API.URL.ASS}");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 3) POST /aoserver/nat/api/title/user/Create
        app.MapPost("/aoserver/nat/api/title/user/Create", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (_, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<CreateUserRequest>(reqBytes);

            var account = ctx.TryGetActiveAccount() ?? db.GetOrCreateByGuid(parsed?.GUID, string.Empty, 0);
            var (_, scnt) = db.BumpSession(account.Id);

            var resp = new TitleUserCreateResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = new CreateUserBody
                {
                    USER = new CreateUserInfo { ID = account.Id, CD = account.Code, GUID = account.Guid }
                }
            };
            ctx.Log($"    [RESP] UserCreate -> ID={account.Id}, CD={account.Code}, GUID={account.Guid}, NA={account.Name}");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 4) POST /aoserver/nat/api/title/user/Exchange (reads APITitleUserExchange.Request { USER_ID } from req!)
        app.MapPost("/aoserver/nat/api/title/user/Exchange", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<UserExchangeRequest>(reqBytes);

            var account = ctx.TryGetActiveAccount() ?? ctx.ResolveAccount(sesBytes, preferredUserId: parsed?.USER_ID ?? 0);
            var (_, scnt) = db.BumpSession(account.Id);

            var resp = new TitleUserCreateResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = new CreateUserBody
                {
                    USER = new CreateUserInfo { ID = account.Id, CD = account.Code, GUID = account.Guid }
                }
            };
            ctx.Log($"    [RESP] UserExchange (req.USER_ID={parsed?.USER_ID}) -> ID={account.Id}, CD={account.Code}, GUID={account.Guid}");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 5) POST /aoserver/nat/api/title/user/Research
        app.MapPost("/aoserver/nat/api/title/user/Research", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<UserResearchRequest>(reqBytes);

            var account = ctx.TryGetActiveAccount() ?? ctx.ResolveAccount(sesBytes, preferredUserId: parsed?.USER_ID ?? 0, guid: parsed?.GUID);
            var (_, scnt) = db.BumpSession(account.Id);

            var resp = new TitleUserCreateResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = new CreateUserBody
                {
                    USER = new CreateUserInfo { ID = account.Id, CD = account.Code, GUID = account.Guid }
                }
            };
            ctx.Log($"    [RESP] UserResearch -> ID={account.Id}, CD={account.Code}, GUID={account.Guid}");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 6) POST /aoserver/nat/api/title/user/Oauth
        app.MapPost("/aoserver/nat/api/title/user/Oauth", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<UserOauthRequest>(reqBytes);

            var account = ctx.TryGetActiveAccount() ?? ctx.ResolveAccount(sesBytes, preferredUserId: parsed?.USER_ID ?? 0);
            var (_, scnt) = db.BumpSession(account.Id);

            var resp = new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account)
            };
            ctx.Log($"    [RESP] UserOauth (req.USER_ID={parsed?.USER_ID}, TYPE={parsed?.TYPE}) -> ID={account.Id}, CD={account.Code}, URL=\"\"");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 7) POST /aoserver/nat/api/title/user/Login
        app.MapPost("/aoserver/nat/api/title/user/Login", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<UserLoginRequest>(reqBytes);

            var account = ctx.TryGetActiveAccount() ?? ctx.ResolveAccount(sesBytes, preferredUserId: parsed?.ID ?? 0, guid: parsed?.GUID);
            var (_, scnt) = db.BumpSession(account.Id);

            var resp = new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account)
            };
            ctx.Log($"    [RESP] UserLogin -> ID={account.Id}, CD={account.Code}, NA={account.Name}, GEN={account.Gender}, SES=({resp.SES.ID},{scnt})");
            return AoEndpointContext.MsgPackResult(resp);
        });

    }

    private static void MapSalonTutorialAndHomeRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var assetStore = ctx.AssetStore;
        var contentTypeProvider = ctx.ContentTypeProvider;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;
        // 8) POST /aoserver/nat/api/home/salon/Info
        app.MapPost("/aoserver/nat/api/home/salon/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var resp = new SalonInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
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
            ctx.Log($"    [RESP] SalonInfo -> ID={account.Id}, NA={account.Name}, GEN={account.Gender}");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 9) POST /aoserver/nat/api/home/salon/Choose
        app.MapPost("/aoserver/nat/api/home/salon/Choose", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<SalonChooseRequest>(reqBytes);

            var account = ctx.ResolveAccount(sesBytes);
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
            var targetDf = parsed?.DF > 0 ? parsed.DF : 1;
            var ch = stateSvc.GetCharaDetail(account, targetDf);
            var pty = stateSvc.GetParty(account);

            var resp = new SalonChooseResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                API = new SalonChooseData
                {
                    CH = ch
                }
            };
            ctx.Log($"    [RESP] SalonChoose -> ID={account.Id}, NA={account.Name}, GEN={account.Gender}");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 10) POST /aoserver/nat/api/com/tuto/Summary
        app.MapPost("/aoserver/nat/api/com/tuto/Summary", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var savedDfs = db.GetCompletedTutorialDfs(account.Id);
            var tuto = StarterStateBuilder.BuildTutorialStatusList(savedDfs, skipForceTutorial, ctx.ConfigStore.Current);

            var resp = new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                TUTO = tuto
            };
            ctx.Log($"    [RESP] TutorialSummary -> ID={account.Id}, flags={tuto.LIST.Length} (skipForce={skipForceTutorial})");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 10b) POST /aoserver/nat/api/com/tuto/Finish
        app.MapPost("/aoserver/nat/api/com/tuto/Finish", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<TutorialFinishRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            if (parsed is not null && parsed.DF > 0)
            {
                db.MarkTutorialFinished(account.Id, parsed.DF);
            }
            var (_, scnt) = db.BumpSession(account.Id);
            var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial, ctx.ConfigStore.Current);

            var resp = new TutorialFinishResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                TUTO = tuto,
                API = new TutorialFinishData
                {
                    RWD = new PresentDetailData { ITEM = [], WTH = [] }
                }
            };
            ctx.Log($"    [RESP] TutorialFinish -> ID={account.Id}, finishedDF={parsed?.DF}, totalFlags={tuto.LIST.Length}");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 11) POST /aoserver/nat/api/home/Enter
        app.MapPost("/aoserver/nat/api/home/Enter", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (pty, inv, wth, gt, reg, alc, pnt, qst, mvd, loginBonus, equippedTitle) = stateSvc.EnterHome(account);
            var dms = stateSvc.BuildDailyMission(account);
            var cfg = ctx.ConfigStore.Current;
            var g = cfg.Global;
            var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial, cfg);

            var resp = new HomeEnterResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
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
                    MVD = mvd,
                    EXP_COEF = new FormulaData { G = g.HomeExpCoefG, M = g.HomeExpCoefM, R = g.HomeExpCoefR, B = g.HomeExpCoefB },
                    LV_LIMIT = new HomeLevelLimit { MIN_LV = g.HomeLvLimitMin, MAX_LV = g.HomeLvLimitMax },
                    LOGIN_BONUS = loginBonus,
                    BNRS = stateSvc.BuildHomeBanners(AoEndpointContext.BaseOrigin(req)),
                    GB = new HomeGachaBadgeInfo { IS_UPDT = 0, GI = new Dictionary<string, List<object>>() },
                    MMRI = stateSvc.BuildMiniRankingInfo(account),
                    TTL = equippedTitle
                }
            };
            ctx.Log($"    [RESP] HomeEnter -> ID={account.Id}, NA={account.Name}, PTY.MMB={pty.MMB?.Count}, INV.RCK={inv.RCK?.Count}, PNT={pnt.CNT}, QST_STORED={qst.LIST.Length} (QST=null), TUTO={tuto.LIST.Length}");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 11e) POST /aoserver/nat/api/com/mission/Title
        app.MapPost("/aoserver/nat/api/com/mission/Title", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var titles = stateSvc.BuildTitleMissions(account);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);

            var resp = new MissionTitleResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PNT = pnt,
                DMS = dms,
                API = titles
            };
            ctx.Log($"    [RESP] MissionTitle -> ID={account.Id}, count={titles.Length}");
            return AoEndpointContext.MsgPackResult(resp);
        });

        // 11f) POST /aoserver/nat/api/com/flag/Info
        app.MapPost("/aoserver/nat/api/com/flag/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<FlagInfoRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var flags = stateSvc.GetFlags(account, parsed?.DF);

            var resp = new FlagInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = flags
            };
            ctx.Log($"    [RESP] FlagInfo -> ID={account.Id}, flags={flags.flags.Count}");
            return AoEndpointContext.MsgPackResult(resp);
        });

    }

    private static void MapSocialAndPresentRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var assetStore = ctx.AssetStore;
        var contentTypeProvider = ctx.ContentTypeProvider;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;
        // 12) Auth / HSP stub (ERR=0)
        app.MapPost("/aoserver/nat/api/com/auth/Hsp", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path} (HSP Auth stub)");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account)
            });
        });

        // 13) Friend, Banner, Daily Mission
        app.MapPost("/aoserver/nat/api/com/friend/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            return AoEndpointContext.MsgPackResult(new FriendInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = stateSvc.BuildFriendList()
            });
        });

        app.MapPost("/aoserver/nat/api/com/banner/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<BannerInfoRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var category = parsed?.category ?? 0;
            var banners = stateSvc.BuildBannerInfo(category, AoEndpointContext.BaseOrigin(req));
            ctx.Log($"    [RESP] BannerInfo (cat={category}) -> count={banners.bannerList.Count}");
            return AoEndpointContext.MsgPackResult(new BannerInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = banners
            });
        });

        app.MapPost("/aoserver/nat/api/com/mission/Daily", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var dms = stateSvc.BuildDailyMission(account);
            return AoEndpointContext.MsgPackResult(new MissionDailyResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PNT = stateSvc.GetPresentList(account),
                DMS = dms,
                API = dms
            });
        });

        // 21) Present Box (Main14_Present)
        app.MapPost("/aoserver/nat/api/home/present/Summary", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var pnt = stateSvc.GetPresentList(account);
            ctx.Log($"    [RESP] PresentSummary -> CNT={pnt.CNT}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PNT = pnt
            });
        });

        app.MapPost("/aoserver/nat/api/home/present/Receive", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PresentReceiveRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var ids = parsed?.LIST?.Select(x => x.ID).ToArray() ?? [];
            var (res, pnt, invAdd, wth, _, alc) = stateSvc.ReceivePresents(account, ids);
            ctx.Log($"    [RESP] PresentReceive -> failed={res.PRD.Count}, remaining={pnt.CNT}");
            return AoEndpointContext.MsgPackResult(new PresentReceiveResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                PNT = pnt,
                ALC = alc,
                INV_ADD = invAdd,
                API = res
            });
        });

    }

    private static void MapProfileAndAdminRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var assetStore = ctx.AssetStore;
        var contentTypeProvider = ctx.ContentTypeProvider;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;
        // 22) Player Profile Info
        app.MapPost("/aoserver/nat/api/com/profile/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var info = stateSvc.GetPlayerInfo(account);
            ctx.Log($"    [RESP] ComProfileInfo -> ID={account.Id}, TTLS={info.TTLS.Length}");
            return AoEndpointContext.MsgPackResult(new ProfileInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = info
            });
        });

        app.MapPost("/aoserver/nat/api/com/profile/Comment", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ProfileCommentRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop) = stateSvc.UpdateProfileComment(account, parsed?.CMT);
            ctx.Log($"    [RESP] ComProfileComment -> ID={account.Id}, ERR={err}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account)
            });
        });

        app.MapPost("/aoserver/nat/api/com/profile/Title", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<DegreeInfoData>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop) = stateSvc.UpdateProfileTitle(account, parsed);
            ctx.Log($"    [RESP] ComProfileTitle (DF={parsed?.DF}, STP={parsed?.STP}) -> ID={account.Id}, ERR={err}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account)
            });
        });

        // 23) Local Dev Reset & Config Reload Endpoints
        app.MapPost("/admin/reset", () =>
        {
            stateSvc.ResetAll();
            ctx.Log("\n[ADMIN] Reset all players (fresh GEN=0 tutorial/Ch1 state)");
            return Results.Json(new { ok = true });
        });

        app.MapPost("/admin/reload-config", () =>
        {
            var cfgRes = ctx.ConfigStore.Reload();
            ctx.Localization.Reload();
            assetStore.ReloadManifest();
            ctx.Log($"\n[ADMIN] Reload config -> ok={cfgRes.Ok}, lang={ctx.Localization.ActiveLanguage}, count={cfgRes.ReloadCount}, tables={cfgRes.TableCount}, manifest={assetStore.HeaderLastUpdate ?? "n/a"}, err={cfgRes.Error ?? "none"}");
            return Results.Json(new
            {
                ok = cfgRes.Ok,
                language = ctx.Localization.ActiveLanguage,
                reloadCount = cfgRes.ReloadCount,
                loadedUtc = cfgRes.LoadedUtc,
                tableCount = cfgRes.TableCount,
                sourceMode = ctx.ConfigStore.Current.SourceMode,
                warnings = cfgRes.Warnings,
                error = cfgRes.Error,
                manifestLastUpdate = assetStore.HeaderLastUpdate,
                customBundleCount = assetStore.CustomBundleCount,
                localizedBundleCount = assetStore.LocalizedBundleCount
            });
        });

        // 24) GMTool Event Scheduler Runtime Controls
        app.MapGet("/admin/events", () => Results.Json(stateSvc.GetEventStatusSnapshot()));

        app.MapPost("/admin/events/toggle", async (HttpRequest req) =>
        {
            var body = await req.ReadFromJsonAsync<AdminEventToggleRequest>();
            if (body is null || body.EventId <= 0)
                return Results.BadRequest(new { ok = false, message = "eventId (>0) is required." });
            var (ok, msg) = stateSvc.SetEventEnabled(body.EventId, body.Enabled, body.PersistCsv);
            ctx.Log($"\n[ADMIN] EventToggle ({body.EventId}={body.Enabled}, persist={body.PersistCsv}) -> {msg}");
            return ok ? Results.Json(new { ok, message = msg }) : Results.BadRequest(new { ok, message = msg });
        });

        app.MapPost("/admin/events/advent", async (HttpRequest req) =>
        {
            var body = await req.ReadFromJsonAsync<AdminAdventSwitchRequest>();
            if (body is null || body.EventId < 0)
                return Results.BadRequest(new { ok = false, message = "eventId (0 to disable, or 1001..1019) is required." });
            var (ok, msg) = stateSvc.SetActiveAdventSeason(body.EventId, body.PersistCsv);
            ctx.Log($"\n[ADMIN] AdventSwitch ({body.EventId}, persist={body.PersistCsv}) -> {msg}");
            return ok ? Results.Json(new { ok, message = msg }) : Results.BadRequest(new { ok, message = msg });
        });

        app.MapPost("/admin/events/reset-overrides", () =>
        {
            stateSvc.ResetEventOverrides();
            ctx.Log("\n[ADMIN] Event runtime overrides cleared.");
            return Results.Json(new { ok = true, message = "Event runtime overrides cleared." });
        });
    }

    public static void MapCatchAllEndpoint(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var clientVersion = ctx.ClientVersion;

        app.Map("/{**catchAll}", async (HttpRequest req, string? catchAll) =>
        {
            ctx.IncrementCatchAll();
            Console.WriteLine($"\n[CATCH-ALL] {req.Method} /{catchAll} (ContentType={req.ContentType}, Len={req.ContentLength})");
            foreach (var h in req.Headers)
            {
                if (h.Key is "Cookie" or "User-Agent" or "X-Unity-Version" or "Host")
                    Console.WriteLine($"    [Header] {h.Key}: {h.Value}");
            }
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account)
            });
        });
    }
}
