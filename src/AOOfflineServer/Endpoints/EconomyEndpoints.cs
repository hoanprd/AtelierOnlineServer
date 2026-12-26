using AOOfflineServer.Protocol;

namespace AOOfflineServer.Endpoints;

public static class EconomyEndpoints
{
    public static void MapEconomyEndpoints(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;

        // Fairy Pick (妖精さんのお手伝い)
        app.MapPost("/aoserver/nat/api/com/fairy/Area", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var areas = stateSvc.GetFairyAreas(account);
            ctx.Log($"    [RESP] FairyArea -> ID={account.Id}, count={areas.Length}");
            return AoEndpointContext.MsgPackResult(new FairyAreaResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = areas
            });
        });

        app.MapPost("/aoserver/nat/api/com/fairy/Item", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<FairyItemRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var info = stateSvc.GetFairyItemArea(account, parsed?.DF ?? 0);
            ctx.Log($"    [RESP] FairyItem (DF={parsed?.DF}) -> FLD={info.FLD}, ABL={info.ABL}");
            return AoEndpointContext.MsgPackResult(new FairyItemResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = info
            });
        });

        app.MapPost("/aoserver/nat/api/com/fairy/Pick", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<FairyPickRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, results, invAdd, fullInv, wealth, alc, qst) = stateSvc.ExecuteFairyPick(account, parsed);
            var (dms, pnt, _, _) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] FairyPick (FLD={parsed?.FLD}, CNT={parsed?.CNT}) -> ERR={err}, results={results.Length}");
            return AoEndpointContext.MsgPackResult(new FairyPickResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wealth,
                INV = err == 0 ? fullInv : null,
                INV_ADD = err == 0 ? invAdd : null,
                ALC = alc,
                QST = qst,
                PNT = pnt,
                DMS = dms,
                API = err == 0 ? results : null
            });
        });

        // Inventory Restore (還元)
        async Task<IResult> HandleInventoryRestore(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<InventoryRestoreRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, data, invAdd, fullInv, wealth) = stateSvc.ExecuteInventoryRestore(account, parsed);
            ctx.Log($"    [RESP] InventoryRestore (count={parsed?.LIST?.Length ?? 0}) -> ERR={err}, GET={data.GET.Length}");
            return AoEndpointContext.MsgPackResult(new RestoreResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wealth,
                INV = err == 0 ? fullInv : null,
                INV_ADD = err == 0 ? invAdd : null,
                API = err == 0 ? data : null
            });
        }
        app.MapPost("/aoserver/nat/api/home/inventory/Restore", HandleInventoryRestore);
        app.MapPost("/aoserver/nat/api/explore/field/inventory/Restore", HandleInventoryRestore);
    }
}
