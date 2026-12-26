using AOOfflineServer.Protocol;

namespace AOOfflineServer.Endpoints;

public static class RankingEndpoints
{
    public static void MapRankingEndpoints(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;

        async Task<IResult> HandleSummary(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var data = stateSvc.BuildRankingSummary(account);
            ctx.Log($"    [RESP] RankingSummary -> count={data.LIST.Count}");
            return AoEndpointContext.MsgPackResult(new RankingSummaryResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = data
            });
        }

        async Task<IResult> HandleTopShow(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<RankingShowRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var data = stateSvc.BuildTopRanking(account, parsed?.TYPE ?? 3, parsed?.CYC ?? 1);
            ctx.Log($"    [RESP] RankingTopShow -> list={data.LIST.Length}, selfRank={data.SELF.RANK}, selfScore={data.SELF.SCORE}");
            return AoEndpointContext.MsgPackResult(new RankingTopShowResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = data
            });
        }

        async Task<IResult> HandleFriendShow(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<RankingShowRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var data = stateSvc.BuildFriendRanking(account, parsed?.TYPE ?? 3, parsed?.CYC ?? 1);
            ctx.Log($"    [RESP] RankingFriendShow -> list={data.LIST.Length}");
            return AoEndpointContext.MsgPackResult(new RankingFriendShowResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = data
            });
        }

        async Task<IResult> HandleTopRewardShow(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<RankingShowRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var data = stateSvc.BuildRankingTopRewards(account, parsed?.TYPE ?? 3, parsed?.CYC ?? 1);
            ctx.Log($"    [RESP] RankingTopRewardShow -> tiers={data.REW.Length}");
            return AoEndpointContext.MsgPackResult(new RankingTopRewardShowResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = data
            });
        }

        async Task<IResult> HandleScoreRewardShow(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<RankingShowRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var data = stateSvc.BuildRankingScoreRewards(account, parsed?.TYPE ?? 3, parsed?.CYC ?? 1);
            ctx.Log($"    [RESP] RankingScoreRewardShow -> milestones={data.REW_SCORE.Length}");
            return AoEndpointContext.MsgPackResult(new RankingScoreRewardShowResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = data
            });
        }

        async Task<IResult> HandlePartyInfoShow(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<RankingPartyInfoRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var factorId = parsed?.FACTOR > 0
                ? parsed.FACTOR
                : (stateSvc.TryGetActiveAdventSeasonRow()?.FactorId ?? 0);
            var data = stateSvc.BuildRankingPartyInfo(account, parsed?.TARGET_ID ?? account.Id, factorId);
            ctx.Log($"    [RESP] RankingPartyInfoShow -> target={parsed?.TARGET_ID}, party={data.RANK_PARTY_INFO.Length}");
            return AoEndpointContext.MsgPackResult(new RankingPartyInfoShowResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = data
            });
        }

        // Canonical OG routes (lowercase except last token) + root aliases
        app.MapPost("/aoserver/nat/api/home/ranking/Summary", HandleSummary);
        app.MapPost("/aoserver/nat/api/ranking/Summary", HandleSummary);

        app.MapPost("/aoserver/nat/api/home/ranking/top/Show", HandleTopShow);
        app.MapPost("/aoserver/nat/api/ranking/top/Show", HandleTopShow);

        app.MapPost("/aoserver/nat/api/home/ranking/friend/Show", HandleFriendShow);
        app.MapPost("/aoserver/nat/api/ranking/friend/Show", HandleFriendShow);

        app.MapPost("/aoserver/nat/api/home/ranking/top/reward/Show", HandleTopRewardShow);
        app.MapPost("/aoserver/nat/api/ranking/top/reward/Show", HandleTopRewardShow);

        app.MapPost("/aoserver/nat/api/home/ranking/score/reward/Show", HandleScoreRewardShow);
        app.MapPost("/aoserver/nat/api/ranking/score/reward/Show", HandleScoreRewardShow);

        app.MapPost("/aoserver/nat/api/home/ranking/party/info/Show", HandlePartyInfoShow);
        app.MapPost("/aoserver/nat/api/ranking/party/info/Show", HandlePartyInfoShow);
    }
}
