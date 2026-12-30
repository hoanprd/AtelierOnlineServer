using AOOfflineServer.Game;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Endpoints;

public static class AlchemyAndShopEndpoints
{
    public static void MapAlchemyAndShopEndpoints(WebApplication app, AoEndpointContext ctx)
    {
        MapShopComRoutes(app, ctx);
        MapAlchemyRoutes(app, ctx);
        MapForgeRoutes(app, ctx);
        MapEnhanceAndRespireRoutes(app, ctx);
        MapGachaRoutes(app, ctx);
    }

    private static void MapShopComRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;

        // 15c) Com/Village Shop
        async Task<IResult> HandleShopComInfo(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var info = stateSvc.GetShopComInfo(account);
            ctx.Log($"    [RESP] ShopComInfo -> ID={account.Id}, CTG={info.CTG.Count}");
            return AoEndpointContext.MsgPackResult(new ShopComInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = stateSvc.GetWealth(account),
                API = info
            });
        }

        async Task<IResult> HandleShopComShow(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ShopComShowRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var detail = stateSvc.GetShopComDetail(parsed?.DF ?? 401);
            ctx.Log($"    [RESP] ShopComShow -> ID={account.Id}, DF={parsed?.DF ?? 0}, ITM={detail.ITM.Length}");
            return AoEndpointContext.MsgPackResult(new ShopComShowResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = detail
            });
        }

        async Task<IResult> HandleShopComSummary(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ShopComSummaryRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var summary = stateSvc.GetShopComSummary(parsed?.SHPDF);
            ctx.Log($"    [RESP] ShopComSummary -> ID={account.Id}, SDIL={summary.SDIL.Count}");
            return AoEndpointContext.MsgPackResult(new ShopComSummaryResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = summary
            });
        }

        async Task<IResult> HandleShopComBuy(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ShopComBuyRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, buyData, invAdd, fullInv, wealth, alc, questDelta) = stateSvc.BuyShopComItem(account, parsed?.DF ?? 401, parsed?.SELLID ?? 401);
            ctx.Log($"    [RESP] ShopComBuy -> ID={account.Id}, DF={parsed?.DF ?? 0}, ERR={err}, GET={buyData.GET.Length}");
            return AoEndpointContext.MsgPackResult(new ShopBuyResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wealth,
                ALC = alc,
                QST = err == 0 ? questDelta : null,
                INV = err == 0 ? fullInv : null,
                INV_ADD = err == 0 ? invAdd : null,
                API = err == 0 ? buyData : null
            });
        }

        app.MapPost("/aoserver/nat/api/explore/village/shop/com/Info", HandleShopComInfo);
        app.MapPost("/aoserver/nat/api/explore/village/shop/com/Show", HandleShopComShow);
        app.MapPost("/aoserver/nat/api/explore/village/shop/com/Summary", HandleShopComSummary);
        app.MapPost("/aoserver/nat/api/explore/village/shop/com/Buy", HandleShopComBuy);
        app.MapPost("/aoserver/nat/api/home/shop/com/Info", HandleShopComInfo);
        app.MapPost("/aoserver/nat/api/home/shop/com/Show", HandleShopComShow);
        app.MapPost("/aoserver/nat/api/home/shop/com/Summary", HandleShopComSummary);
        app.MapPost("/aoserver/nat/api/home/shop/com/Buy", HandleShopComBuy);

    }

    private static void MapAlchemyRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;

        // 16) Alchemy
        async Task<IResult> HandleAlchemyInfo(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var recipes = stateSvc.GetRecipes(account);
            var (_, inv, _, _, _, alc, _, _) = stateSvc.GetHomeSnapshot(account);
            return AoEndpointContext.MsgPackResult(new AlchemyInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                ALC = alc,
                INV = inv,
                API = recipes
            });
        }
        app.MapPost("/aoserver/nat/api/home/alchemy/Info", HandleAlchemyInfo);
        app.MapPost("/aoserver/nat/api/explore/field/alchemy/Info", HandleAlchemyInfo);

        async Task<IResult> HandleAlchemyRecipe(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<AlchemyRecipeRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var alc = stateSvc.MarkRecipeViewed(account, parsed?.DF ?? 0);
            var inv = stateSvc.GetInventory(account);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                ALC = alc,
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/home/alchemy/Recipe", HandleAlchemyRecipe);
        app.MapPost("/aoserver/nat/api/explore/field/alchemy/Recipe", HandleAlchemyRecipe);

        async Task<IResult> HandleAlchemyConfirm(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<AlchemyConfirmRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            return AoEndpointContext.MsgPackResult(new AlchemyConfirmResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = stateSvc.ConfirmAlchemy(account, parsed)
            });
        }
        app.MapPost("/aoserver/nat/api/home/alchemy/Confirm", HandleAlchemyConfirm);
        app.MapPost("/aoserver/nat/api/explore/field/alchemy/Confirm", HandleAlchemyConfirm);

        async Task<IResult> HandleAlchemyAlter(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<AlchemyAlterRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (err, pop, data, alc, invAdd, fullInv, qst, wth) = stateSvc.ExecuteAlchemy(account, parsed);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial, ctx.ConfigStore.Current);
            var crafted = err == 0 ? invAdd.RCK?.FirstOrDefault() : null;
            ctx.Log($"    [RESP] AlchemyAlter (DF={parsed?.DF}, FREE={parsed?.FREE}, TUTO={parsed?.TUTO?.DF}) -> ERR={err}, GRT={data.GRT}, QTY={crafted?.QTY}, TRT={crafted?.TRT}, ALC=Lv{alc.LV}({alc.EXP}/{alc.EXN}), crafted={crafted?.DF}");
            return AoEndpointContext.MsgPackResult(new AlchemyAlterResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                ALC = alc,
                TUTO = tuto,
                QST = qst,
                WTH = wth,
                PNT = pnt,
                DMS = dms,
                INV = err == 0 ? fullInv : null,
                INV_ADD = err == 0 ? invAdd : null,
                API = err == 0 ? data : null
            });
        }
        app.MapPost("/aoserver/nat/api/home/alchemy/Alter", HandleAlchemyAlter);
        app.MapPost("/aoserver/nat/api/explore/field/alchemy/Alter", HandleAlchemyAlter);

        async Task<IResult> HandleAlchemyPickTrait(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (traitInv, wth) = stateSvc.PickAlchemyTrait(account);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = traitInv,
                WTH = wth
            });
        }
        app.MapPost("/aoserver/nat/api/home/alchemy/PickTrait", HandleAlchemyPickTrait);
        app.MapPost("/aoserver/nat/api/explore/field/alchemy/PickTrait", HandleAlchemyPickTrait);

    }

    private static void MapForgeRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;

        // 17) Forge / Composite (Main09_Composite + Equipment Enhancement)
        async Task<IResult> HandleForgeSummary(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (inv, wth) = stateSvc.GetForgeSummary(account);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv,
                WTH = wth
            });
        }
        app.MapPost("/aoserver/nat/api/home/forge/Summary", HandleForgeSummary);
        app.MapPost("/aoserver/nat/api/explore/field/forge/Summary", HandleForgeSummary);

        async Task<IResult> HandleForgeInfo(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ForgeInfoRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var info = stateSvc.GetForgeInfo(account, parsed?.ID ?? 0);
            return AoEndpointContext.MsgPackResult(new ForgeInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = info
            });
        }
        app.MapPost("/aoserver/nat/api/home/forge/Info", HandleForgeInfo);
        app.MapPost("/aoserver/nat/api/explore/field/forge/Info", HandleForgeInfo);

        async Task<IResult> HandleForgeEnforce(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ForgeEnforceRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, res, wth, inv) = stateSvc.ExecuteForgeEnforce(account, parsed);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial, ctx.ConfigStore.Current);
            ctx.Log($"    [RESP] ForgeEnforce (TAR={parsed?.TAR}, FEEDS={parsed?.EXP?.Length ?? 0}, ERR={err}) -> Lv={res?.INFO.AF.LV}, QTY={res?.INFO.AF.QTY}, Ether={res?.INFO.MN}");
            return AoEndpointContext.MsgPackResult(new ForgeResultResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                PNT = pnt,
                DMS = dms,
                INV = inv,
                TUTO = tuto,
                API = res
            });
        }
        app.MapPost("/aoserver/nat/api/home/forge/Enforce", HandleForgeEnforce);
        app.MapPost("/aoserver/nat/api/explore/field/forge/Enforce", HandleForgeEnforce);

    }

    private static void MapEnhanceAndRespireRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;

        // 17b) Quality Limit Break (/forge/quality/*), Trait Overwrite (/alchemy/overwrite/*), & Material Enhance (/respire/*)
        async Task<IResult> HandleForgeQualitySummary(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (inv, wth) = stateSvc.GetForgeQualitySummary(account);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv,
                WTH = wth
            });
        }
        app.MapPost("/aoserver/nat/api/home/forge/quality/Summary", HandleForgeQualitySummary);
        app.MapPost("/aoserver/nat/api/explore/field/forge/quality/Summary", HandleForgeQualitySummary);
        app.MapPost("/aoserver/nat/api/home/forge/QualitySummary", HandleForgeQualitySummary);
        app.MapPost("/aoserver/nat/api/explore/field/forge/QualitySummary", HandleForgeQualitySummary);

        async Task<IResult> HandleForgeQualityInfo(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<InventoryIdRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var info = stateSvc.GetForgeQualityInfo(account, parsed?.ID ?? 0);
            return AoEndpointContext.MsgPackResult(new ForgeInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = info
            });
        }
        app.MapPost("/aoserver/nat/api/home/forge/quality/Info", HandleForgeQualityInfo);
        app.MapPost("/aoserver/nat/api/explore/field/forge/quality/Info", HandleForgeQualityInfo);
        app.MapPost("/aoserver/nat/api/home/forge/QualityInfo", HandleForgeQualityInfo);
        app.MapPost("/aoserver/nat/api/explore/field/forge/QualityInfo", HandleForgeQualityInfo);

        async Task<IResult> HandleForgeQualityEnforce(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<InventoryIdRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, res, wth, inv) = stateSvc.ExecuteForgeQualityEnforce(account, parsed?.ID ?? 0);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            return AoEndpointContext.MsgPackResult(new ForgeResultResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                PNT = pnt,
                DMS = dms,
                INV = inv,
                API = res
            });
        }
        app.MapPost("/aoserver/nat/api/home/forge/quality/Enforce", HandleForgeQualityEnforce);
        app.MapPost("/aoserver/nat/api/explore/field/forge/quality/Enforce", HandleForgeQualityEnforce);
        app.MapPost("/aoserver/nat/api/home/forge/QualityEnforce", HandleForgeQualityEnforce);
        app.MapPost("/aoserver/nat/api/explore/field/forge/QualityEnforce", HandleForgeQualityEnforce);

        async Task<IResult> HandleOverwriteSummary(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (inv, wth) = stateSvc.GetOverwriteSummary(account);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv,
                WTH = wth
            });
        }
        app.MapPost("/aoserver/nat/api/home/alchemy/overwrite/Summary", HandleOverwriteSummary);
        app.MapPost("/aoserver/nat/api/explore/field/alchemy/overwrite/Summary", HandleOverwriteSummary);

        async Task<IResult> HandleOverwritePickTrait(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<InventoryIdRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (api, traitInv, wth) = stateSvc.PickOverwriteTrait(account, parsed?.ID ?? 0);
            ctx.Log($"    [RESP] OverwritePickTrait (ID={parsed?.ID}) -> traits={(traitInv.RCK?.Count ?? 0) + (traitInv.CON?.Count ?? 0)}, enabledTrt={api.ENABLED_TRT.Count}");
            return AoEndpointContext.MsgPackResult(new OverwritePickTraitResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = traitInv,
                WTH = wth,
                API = api
            });
        }
        app.MapPost("/aoserver/nat/api/home/alchemy/overwrite/PickTrait", HandleOverwritePickTrait);
        app.MapPost("/aoserver/nat/api/explore/field/alchemy/overwrite/PickTrait", HandleOverwritePickTrait);

        async Task<IResult> HandleOverwriteExecute(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<OverwriteExecuteRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, data, wth, inv) = stateSvc.ExecuteOverwrite(account, parsed);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            return AoEndpointContext.MsgPackResult(new OverwriteExecuteResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                PNT = pnt,
                DMS = dms,
                INV = inv,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/home/alchemy/overwrite/Execute", HandleOverwriteExecute);
        app.MapPost("/aoserver/nat/api/explore/field/alchemy/overwrite/Execute", HandleOverwriteExecute);

        async Task<IResult> HandleRespireSummary(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (inv, wth) = stateSvc.GetRespireSummary(account);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv,
                WTH = wth
            });
        }
        app.MapPost("/aoserver/nat/api/home/respire/Summary", HandleRespireSummary);
        app.MapPost("/aoserver/nat/api/explore/field/respire/Summary", HandleRespireSummary);

        async Task<IResult> HandleRespireInfo(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<InventoryIdRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var info = stateSvc.GetRespireInfo(account, parsed?.ID ?? 0);
            return AoEndpointContext.MsgPackResult(new ForgeInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = info
            });
        }
        app.MapPost("/aoserver/nat/api/home/respire/Info", HandleRespireInfo);
        app.MapPost("/aoserver/nat/api/explore/field/respire/Info", HandleRespireInfo);

        async Task<IResult> HandleRespireFusion(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<RespireFusionRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, res, wth, inv) = stateSvc.ExecuteRespireFusion(account, parsed);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] RespireFusion (BASE={parsed?.BASE}, FEEDS={parsed?.MAT?.Length ?? 0}, ERR={err}) -> QTY={res?.INFO.AF.QTY}, Ether={res?.INFO.MN}");
            return AoEndpointContext.MsgPackResult(new ForgeResultResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                PNT = pnt,
                DMS = dms,
                INV = inv,
                API = res
            });
        }
        app.MapPost("/aoserver/nat/api/home/respire/Fusion", HandleRespireFusion);
        app.MapPost("/aoserver/nat/api/explore/field/respire/Fusion", HandleRespireFusion);

    }

    private static void MapGachaRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;

        // 18) Shop Gacha (Poppy Tutorial Gacha & Normal Gacha)
        app.MapPost("/aoserver/nat/api/home/shop/gacha/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            return AoEndpointContext.MsgPackResult(new GachaInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = stateSvc.GetGachaInfo(account)
            });
        });

        app.MapPost("/aoserver/nat/api/home/shop/gacha/Show", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GachaShowRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            return AoEndpointContext.MsgPackResult(new ShopGachaShowResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = stateSvc.GetGachaShow(parsed?.DF ?? 10000)
            });
        });

        async Task<IResult> HandleGachaLot(HttpRequest req, int count, bool hasSellId)
        {
            ctx.Log($"\n[API] POST {req.Path} (count={count})");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            int gachaDf;
            int sellId;
            if (hasSellId)
            {
                var parsed = AoEndpointContext.TryDeserialize<GachaLotRequest>(reqBytes);
                gachaDf = parsed?.DF ?? 10000;
                sellId = parsed?.SELLID ?? 0;
            }
            else
            {
                var parsed = AoEndpointContext.TryDeserialize<GachaLotSimpleRequest>(reqBytes);
                gachaDf = parsed?.DF ?? 10000;
                sellId = 0;
            }
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, lot, invAdd, wth, fullInv, pty, alc, qst) = stateSvc.ExecuteGachaLot(account, gachaDf, sellId, count);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] GachaLot (DF={gachaDf}, SELLID={sellId}, count={count}) -> ERR={err}, LOT={lot.LOT.Count}");
            return AoEndpointContext.MsgPackResult(new ShopGachaLotResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                WTH = wth,
                ALC = alc,
                QST = qst,
                PNT = lot.BEN.Count > 0 ? pnt : null,
                DMS = dms,
                INV = err == 0 ? fullInv : null,
                INV_ADD = err == 0 ? invAdd : null,
                API = err == 0 ? lot : null
            });
        }
        app.MapPost("/aoserver/nat/api/home/shop/gacha/Lot", (HttpRequest req) => HandleGachaLot(req, 1, hasSellId: true));
        app.MapPost("/aoserver/nat/api/home/shop/gacha/Lot10", (HttpRequest req) => HandleGachaLot(req, 10, hasSellId: false));
        app.MapPost("/aoserver/nat/api/home/shop/gacha/lot/P", (HttpRequest req) => HandleGachaLot(req, 1, hasSellId: false));
        app.MapPost("/aoserver/nat/api/home/shop/gacha/LotP", (HttpRequest req) => HandleGachaLot(req, 1, hasSellId: false));

        app.MapPost("/aoserver/nat/api/home/shop/gacha/Disassemble", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GachaDisassembleRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (res, invAdd, fullInv, wth, alc) = stateSvc.ExecuteGachaDisassemble(account, parsed);
            ctx.Log($"    [RESP] GachaDisassemble -> count={res.Length}, alcUnlocked={alc is not null}");
            return AoEndpointContext.MsgPackResult(new ShopGachaDisassembleResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                ALC = alc,
                INV = fullInv,
                INV_ADD = invAdd,
                API = res
            });
        });
    }
}
