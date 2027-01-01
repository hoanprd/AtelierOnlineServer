using AOOfflineServer.Protocol;

namespace AOOfflineServer.Endpoints;

public static class TreasureHuntEndpoints
{
    public static void MapTreasureHuntEndpoints(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;

        app.MapPost("/aoserver/nat/api/com/hunt/Status", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (status, pty) = stateSvc.BuildHuntStatus(account);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] HuntStatus -> ID={account.Id}, slots={status.STS.Count}, active={status.STS.Count(x => x.STS != 0)}");
            return AoEndpointContext.MsgPackResult(new HuntStatusResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                PNT = pnt,
                DMS = dms,
                API = status
            });
        });

        app.MapPost("/aoserver/nat/api/com/hunt/Summary", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var summary = stateSvc.BuildHuntSummary(account);
            ctx.Log($"    [RESP] HuntSummary -> ID={account.Id}, routes={summary.SUMMARY.Count}");
            return AoEndpointContext.MsgPackResult(new HuntSummaryResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = summary
            });
        });

        async Task<IResult> HandleMemberChoose(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<HuntMemberChooseRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (data, err) = stateSvc.ChooseHuntMembers(account, parsed);
            ctx.Log($"    [RESP] HuntMemberChoose -> HUNTID={parsed?.HUNTID}, FID={parsed?.HFM?.FID}, members={parsed?.HFM?.FRM?.Count ?? 0}, ERR={err}");
            return AoEndpointContext.MsgPackResult(new HuntMemberChooseResponse
            {
                ERR = err,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/com/hunt/member/Choose", HandleMemberChoose);
        app.MapPost("/aoserver/nat/api/com/hunt/MemberChoose", HandleMemberChoose);

        app.MapPost("/aoserver/nat/api/com/hunt/Recommend", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<HuntRecommendRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (data, err) = stateSvc.RecommendHuntMembers(account, parsed);
            ctx.Log($"    [RESP] HuntRecommend -> HUNTID={parsed?.HUNTID}, FID={data?.HUNT.HFM.FID ?? 0}, members={data?.HUNT.HFM.FRM.Count ?? 0}, ERR={err}");
            return AoEndpointContext.MsgPackResult(new HuntRecommendResponse
            {
                ERR = err,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/com/hunt/Start", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<HuntStartRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (data, wth, pty, invAdd, err) = stateSvc.StartHunt(account, parsed);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] HuntStart -> HUNTID={parsed?.HUNTID}, FID={parsed?.FID}, RTN={parsed?.RTN}, immediate={data?.RSLT is not null}, ERR={err}");
            return AoEndpointContext.MsgPackResult(new HuntStartResponse
            {
                ERR = err,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                PTY = pty,
                INV_ADD = invAdd,
                PNT = pnt,
                DMS = dms,
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/com/hunt/Result", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<HuntResultRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (data, wth, pty, invAdd, err) = stateSvc.CompleteOrCancelHunt(account, parsed);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] HuntResult -> FID={parsed?.FID}, RTN={parsed?.RTN}, SCS={data?.RSLT?.SCS ?? 0}, ERR={err}");
            return AoEndpointContext.MsgPackResult(new HuntResultResponse
            {
                ERR = err,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                PTY = pty,
                INV_ADD = invAdd,
                PNT = pnt,
                DMS = dms,
                API = data
            });
        });
    }
}
