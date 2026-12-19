using AOPrivateServer.Protocol;

namespace AOPrivateServer.Endpoints;

public static class BattleEndpoints
{
    public static void MapBattleEndpoints(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;

        // 15) Explore Field & Dungeon Battle
        async Task<IResult> HandleBattleStart(HttpRequest req, bool isDungeon)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<BattleStartRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var data = stateSvc.StartBattle(account, parsed?.BT ?? 0, isDungeon);
            var pty = stateSvc.GetParty(account);
            var inv = stateSvc.GetInventory(account);
            var waveSummary = string.Join(", ", data.ENM.Select(e => $"{e.NO}:{e.DF}(Lv{e.LV}/DR{e.DR})"));
            ctx.Log($"    [RESP] BattleStart (BT={parsed?.BT}, dgn={isDungeon}) -> wave={data.ENM.Length} [{waveSummary}], PT={data.PT.Length}, INV.RCK={inv.RCK?.Count}");
            return AoEndpointContext.MsgPackResult(new BattleStartResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv, // REQUIRED: MultiPlay_CharaMemberData.UpdateBattleChara dereferences INV!
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/battle/Start", (HttpRequest req) => HandleBattleStart(req, false));
        app.MapPost("/aoserver/nat/api/explore/dungeon/battle/Start", (HttpRequest req) => HandleBattleStart(req, true));

        async Task<IResult> HandleBattleFinish(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<BattleFinishRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (data, invAdd, inv, pty, qst, wth, alc) = stateSvc.FinishBattle(account, parsed);
            var (dms, pnt, reg, gt) = stateSvc.GetCommonSyncState(account);
            var dropSummary = invAdd.RCK is { Count: > 0 }
                ? string.Join(", ", invAdd.RCK.Select(x => $"{x.DF}(Q{x.QTY}/T{x.TRT})"))
                : "none";
            ctx.Log($"    [RESP] BattleFinish (BT={parsed?.BT}, KD={parsed?.KD?.Length ?? 0}, USSKL={parsed?.USSKL?.Count ?? 0}) -> EXP={data.EXP}, AET={data.AET}, DR={data.DR.Length} [{dropSummary}], SKL={data.SKL.Count}, QST.ACH={data.QST.ACH.Length}");
            return AoEndpointContext.MsgPackResult(new BattleFinishResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                QST = qst,
                WTH = wth,
                GT = gt,
                REG = reg,
                PNT = pnt,
                DMS = dms,
                ALC = alc,
                INV = inv,
                INV_ADD = invAdd,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/battle/Finish", HandleBattleFinish);
        app.MapPost("/aoserver/nat/api/explore/dungeon/battle/Finish", HandleBattleFinish);

        async Task<IResult> HandleBattleEscape(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<BattleEscapeRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var inv = stateSvc.ConsumeBattleItems(account, parsed?.US);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/battle/Escape", HandleBattleEscape);
        app.MapPost("/aoserver/nat/api/explore/field/battle/Annihilated", HandleBattleEscape);
        app.MapPost("/aoserver/nat/api/explore/dungeon/battle/Escape", HandleBattleEscape);
        app.MapPost("/aoserver/nat/api/explore/dungeon/battle/Annihilated", HandleBattleEscape);

        async Task<IResult> HandleBattleRevive(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<BattleReviveRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, wth, inv) = stateSvc.ExecuteBattleRevive(account, parsed?.DF ?? 1);
            ctx.Log($"    [RESP] BattleRevive (DF={parsed?.DF ?? 1}) -> ERR={err}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/battle/Revive", HandleBattleRevive);
        app.MapPost("/aoserver/nat/api/explore/dungeon/battle/Revive", HandleBattleRevive);

        async Task<IResult> HandleBattleJoin(HttpRequest req, bool isDungeon)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            _ = AoEndpointContext.TryDeserialize<BattleJoinRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var joinData = stateSvc.BuildBattleJoin(account, 0);
            return AoEndpointContext.MsgPackResult(new BattleJoinResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = stateSvc.GetParty(account),
                INV = stateSvc.GetInventory(account),
                API = joinData
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/battle/Join", (HttpRequest req) => HandleBattleJoin(req, false));
        app.MapPost("/aoserver/nat/api/explore/dungeon/battle/Join", (HttpRequest req) => HandleBattleJoin(req, true));
    }
}
