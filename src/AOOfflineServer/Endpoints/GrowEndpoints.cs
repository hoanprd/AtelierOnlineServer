using AOOfflineServer.Protocol;

namespace AOOfflineServer.Endpoints;

public static class GrowEndpoints
{
    public static void MapGrowEndpoints(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;

        app.MapPost("/aoserver/nat/api/home/grow/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (pty, wth, inv) = stateSvc.GetGrowInfo(account);
            ctx.Log($"    [RESP] GrowInfo -> ID={account.Id}, MMB={pty.MMB?.Count ?? 0}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                WTH = wth,
                INV = inv
            });
        });

        app.MapPost("/aoserver/nat/api/home/grow/chara/Show", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GrowCharaRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (data, pty, wth, inv) = stateSvc.ShowGrowChara(account, parsed?.DF ?? 1);
            ctx.Log($"    [RESP] GrowCharaShow (DF={parsed?.DF}) -> LV={data.CH.STT.LV}, GRD={data.CH.STT.GRD}, EXC={data.INFO.EXC.DF}");
            return AoEndpointContext.MsgPackResult(new GrowCharaShowResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                WTH = wth,
                INV = inv,
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/home/grow/potion/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GrowCharaRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (data, inv) = stateSvc.GetGrowPotionInfo(account, parsed?.DF ?? 1);
            ctx.Log($"    [RESP] GrowPotionInfo (DF={parsed?.DF}) -> LV={data.CH.LV.LV}, EXP={data.CH.LV.EXP}");
            return AoEndpointContext.MsgPackResult(new GrowPotionInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv,
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/home/grow/potion/Apply", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GrowPotionApplyRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var ids = parsed?.USE?.Select(u => u.ID).ToArray() ?? [];
            var (data, pty, inv, err) = stateSvc.ApplyGrowPotion(account, parsed?.DF ?? 1, ids);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] GrowPotionApply (DF={parsed?.DF}, USE={ids.Length}) -> ERR={err}, EXP={data?.INFO.EXP ?? 0}, AF_LV={data?.INFO.AF.LV ?? 0}");
            return AoEndpointContext.MsgPackResult(new GrowPotionResultResponse
            {
                ERR = err,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv,
                PNT = pnt,
                DMS = dms,
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/home/grow/food/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GrowCharaRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (data, inv) = stateSvc.GetGrowFoodInfo(account, parsed?.DF ?? 1);
            ctx.Log($"    [RESP] GrowFoodInfo (DF={parsed?.DF}) -> FDM.NO={data.FDM.NO}, RQ={data.FDM.RQ.Count}");
            return AoEndpointContext.MsgPackResult(new GrowFoodInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv,
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/home/grow/food/Apply", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GrowFoodApplyRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var ids = parsed?.FOOD?.Select(f => f.ID).ToArray() ?? [];
            var (data, pty, inv, err) = stateSvc.ApplyGrowFood(account, parsed?.DF ?? 1, ids);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] GrowFoodApply (DF={parsed?.DF}, FOOD={ids.Length}) -> ERR={err}, SUC={data?.INFO.SUC ?? 0}, FDM.NO={data?.FDM.NO ?? 0}");
            return AoEndpointContext.MsgPackResult(new GrowFoodResultResponse
            {
                ERR = err,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv,
                PNT = pnt,
                DMS = dms,
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/home/grow/exceed/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GrowCharaRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (data, wth) = stateSvc.GetGrowExceedInfo(account, parsed?.DF ?? 1);
            ctx.Log($"    [RESP] GrowExceedInfo (DF={parsed?.DF}) -> MAX_LV={data.LV_LIMIT.MAX_LV}");
            return AoEndpointContext.MsgPackResult(new GrowExceedInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/home/grow/exceed/Apply", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GrowCharaRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (data, pty, wth, pop, err) = stateSvc.ApplyGrowExceed(account, parsed?.DF ?? 1);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] GrowExceedApply (DF={parsed?.DF}) -> ERR={err}, SUC={data?.SUC ?? 0}, GRD={data?.CH.STT.GRD ?? 0}");
            return AoEndpointContext.MsgPackResult(new GrowExceedResultResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                WTH = wth,
                PNT = pnt,
                DMS = dms,
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/home/grow/blazeartsmateria/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GrowCharaRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (data, inv) = stateSvc.GetGrowBlazeInfo(account, parsed?.DF ?? 1);
            ctx.Log($"    [RESP] GrowBlazeInfo (DF={parsed?.DF}) -> BA={data.CH.BA.Count}");
            return AoEndpointContext.MsgPackResult(new GrowBlazeInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv,
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/home/grow/blazeartsmateria/Apply", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GrowBlazeApplyRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var ids = parsed?.USE?.Select(u => u.ID).ToArray() ?? [];
            var (data, pty, wth, inv, err) = stateSvc.ApplyGrowBlaze(account, parsed?.DF ?? 1, ids, parsed?.BA ?? 0);
            ctx.Log($"    [RESP] GrowBlazeApply (DF={parsed?.DF}, BA={parsed?.BA}, USE={ids.Length}) -> ERR={err}");
            return AoEndpointContext.MsgPackResult(new GrowBlazeResultResponse
            {
                ERR = err,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                WTH = wth,
                INV = inv,
                API = data
            });
        });
    }
}
