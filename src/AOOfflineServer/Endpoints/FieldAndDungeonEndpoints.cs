using AOOfflineServer.Config;
using AOOfflineServer.Protocol;
using AOOfflineServer.Core.Storage;

namespace AOOfflineServer.Endpoints;

public static class FieldAndDungeonEndpoints
{
    public static void MapFieldAndDungeonEndpoints(WebApplication app, AoEndpointContext ctx)
    {
        MapRoomRoutes(app, ctx);
        MapFieldRoutes(app, ctx);
        MapSpotGimmickAndItemRoutes(app, ctx);
        MapInventoryAndStorageRoutes(app, ctx);
        MapGateRoutes(app, ctx);
        MapDungeonAndVillageRoutes(app, ctx);
    }

    private static IResult BuildFieldEnterPayload(AoEndpointContext ctx, PlayerAccount account, int scnt, int areaId, string tag, string extra = "", bool isReload = false)
        {
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
            var access = stateSvc.TryCheckAreaAccess(account, areaId);
            if (!access.Allowed)
            {
                ctx.Log($"    [RESP] {tag}{extra} -> Area={areaId} BLOCKED ERR={access.Err} ({access.Reason})");
                return AoEndpointContext.MsgPackResult(new FieldEnterResponse
                {
                    ERR = access.Err,
                    POP = access.Pop,
                    SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                    SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                    USER = AoEndpointContext.ToUserInfo(account)
                });
            }
            var (field, qstDelta, reg) = stateSvc.OnEnterField(account, areaId, isReload);
            var (pty, inv, wth, gt, _, alc, pnt, _) = stateSvc.GetHomeSnapshot(account);
            ctx.Log($"    [RESP] {tag}{extra} -> Area={areaId}, SPT={field.SPT.Length}, ENS={field.ENS.Length}, GIM={field.GIM.Length}, NPC={field.NPC.Length}, EXPR='{field.EXPR}', QST_DELTA={qstDelta?.LIST?.Length ?? 0}");
            return AoEndpointContext.MsgPackResult(new FieldEnterResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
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


    private static void MapRoomRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        app.MapPost("/aoserver/nat/api/explore/room/Create", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ExploreRoomCreateRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var reqArea = parsed?.DF ?? 1;
            var access = stateSvc.TryCheckAreaAccess(account, reqArea);
            if (!access.Allowed)
            {
                ctx.Log($"    [RESP] RoomCreate (AreaDF={reqArea}) -> BLOCKED ERR={access.Err} ({access.Reason})");
                return AoEndpointContext.MsgPackResult(new ExploreRoomCreateResponse
                {
                    ERR = access.Err,
                    POP = access.Pop,
                    SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                    SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                    USER = AoEndpointContext.ToUserInfo(account)
                });
            }

            var room = stateSvc.CreateRoom(account, parsed?.PHO, reqArea);
            ctx.Log($"    [RESP] RoomCreate -> RID={room.RID}, AreaDF={parsed?.DF}");
            return AoEndpointContext.MsgPackResult(new ExploreRoomCreateResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = room
            });
        });

        app.MapPost("/aoserver/nat/api/explore/room/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ExploreRoomInfoRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var df = parsed?.DF > 0 ? parsed.DF : 1;
            return AoEndpointContext.MsgPackResult(new ExploreRoomInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = new ExploreRoomInfoData { FD = [new ExploreRoomSlotInfoData { DF = df, CNT = 1 }] }
            });
        });

        app.MapPost("/aoserver/nat/api/explore/room/Leave", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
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

    private static void MapFieldRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        app.MapPost("/aoserver/nat/api/explore/field/Enter", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ExploreFieldEnterRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            return BuildFieldEnterPayload(ctx, account, scnt, parsed?.DF > 0 ? parsed.DF : 99, "FieldEnter");
        });

        app.MapPost("/aoserver/nat/api/explore/field/Enter2", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ExploreFieldEnter2Request>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var areaId = stateSvc.ResolveRoomArea(parsed?.RID ?? 0, account);
            return BuildFieldEnterPayload(ctx, account, scnt, areaId, "FieldEnter2", $" (RID={parsed?.RID}, RNO={parsed?.RNO})");
        });

        app.MapPost("/aoserver/nat/api/explore/field/Reload", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ExploreFieldReloadRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var areaId = stateSvc.ResolveRoomArea(parsed?.RID ?? 0, account);
            return BuildFieldEnterPayload(ctx, account, scnt, areaId, "FieldReload", $" (RID={parsed?.RID})", isReload: true);
        });

        app.MapPost("/aoserver/nat/api/explore/field/Join", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ExploreFieldEnterRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            return BuildFieldEnterPayload(ctx, account, scnt, parsed?.DF > 0 ? parsed.DF : 1, "FieldJoin");
        });

        app.MapPost("/aoserver/nat/api/explore/field/Destroy", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<FieldDestroyRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var areaId = parsed?.DF > 0 ? parsed.DF : 1;
            return AoEndpointContext.MsgPackResult(new FieldDestroyResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = stateSvc.BuildFieldData(areaId, account.Id)
            });
        });

    }

    private static void MapSpotGimmickAndItemRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        async Task<IResult> HandleSpotPick(HttpRequest req, bool isDungeon)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<SpotPickRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (data, invAdd, _, qstDelta, alc, wth) = isDungeon
                ? stateSvc.PickDungeonSpot(account, parsed?.PP ?? 1, parsed?.US ?? 0)
                : stateSvc.PickSpot(account, parsed?.PP ?? 1, parsed?.US ?? 0);
            var (dms, pnt, reg, gt) = stateSvc.GetCommonSyncState(account);
            var droppedSummary = invAdd.RCK is { Count: > 0 }
                ? string.Join(", ", invAdd.RCK.Select(x => $"{x.DF}(Q{x.QTY}/T{x.TRT})"))
                : "none";
            ctx.Log($"    [RESP] SpotPick (PP={parsed?.PP}, US={parsed?.US}, dun={isDungeon}) -> count={invAdd.RCK?.Count ?? 0} [{droppedSummary}]");
            return AoEndpointContext.MsgPackResult(new SpotPickResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = qstDelta,
                WTH = wth,
                GT = gt,
                REG = reg,
                PNT = pnt,
                DMS = dms,
                ALC = alc,
                INV_ADD = invAdd,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/spot/Pick", (HttpRequest req) => HandleSpotPick(req, false));
        app.MapPost("/aoserver/nat/api/explore/dungeon/spot/Pick", (HttpRequest req) => HandleSpotPick(req, true));

        async Task<IResult> HandleGimmickActivate(HttpRequest req, bool isDungeon)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GimmickActivateRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (data, invAdd, qstDelta, alc, wth) = isDungeon
                ? stateSvc.ActivateDungeonGimmick(account, parsed?.GI ?? 0, parsed?.ITEM ?? 0)
                : stateSvc.ActivateGimmick(account, parsed?.GI ?? 0, parsed?.ITEM ?? 0);
            var droppedSummary = invAdd.RCK is { Count: > 0 }
                ? string.Join(", ", invAdd.RCK.Select(x => $"{x.DF}(Q{x.QTY}/T{x.TRT})"))
                : "none";
            ctx.Log($"    [RESP] GimmickActivate (GI={parsed?.GI}, ITEM={parsed?.ITEM}, dun={isDungeon}) -> ACT={data.ACT}, count={invAdd.RCK?.Count ?? 0} [{droppedSummary}]");
            return AoEndpointContext.MsgPackResult(new GimmickActivateResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = qstDelta,
                WTH = wth,
                ALC = alc,
                INV_ADD = invAdd,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/gimmick/Activate", (HttpRequest req) => HandleGimmickActivate(req, false));
        app.MapPost("/aoserver/nat/api/explore/dungeon/gimmick/Activate", (HttpRequest req) => HandleGimmickActivate(req, true));

        async Task<IResult> HandleNpcQuestTalk(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<NpcQuestTalkRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var (data, qstDelta, inv, invAdd, wth, pty, alc) = stateSvc.NpcQuestTalk(account, parsed?.DF ?? 0);
            var (dms, pnt, reg, gt) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] NpcQuestTalk (QuestDF={parsed?.DF}) -> QST={data.QST?.DF ?? 0}");
            return AoEndpointContext.MsgPackResult(new QuestTalkResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = qstDelta,
                WTH = wth,
                GT = gt,
                REG = reg,
                PNT = pnt,
                DMS = dms,
                PTY = pty,
                ALC = alc,
                INV = inv,
                INV_ADD = invAdd,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/home/npc/quest/Talk", HandleNpcQuestTalk);
        app.MapPost("/aoserver/nat/api/explore/field/npc/quest/Talk", HandleNpcQuestTalk);
        app.MapPost("/aoserver/nat/api/explore/dungeon/npc/quest/Talk", HandleNpcQuestTalk);
        app.MapPost("/aoserver/nat/api/explore/village/npc/quest/Talk", HandleNpcQuestTalk);

        async Task<IResult> HandleFieldItemUse(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<FieldItemUseRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var ids = parsed?.USE?.Select(u => u.ID).ToArray() ?? [];
            var inv = stateSvc.UseFieldHealOrCure(account, ids);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/item/Heal", HandleFieldItemUse);
        app.MapPost("/aoserver/nat/api/explore/field/item/Cure", HandleFieldItemUse);
        app.MapPost("/aoserver/nat/api/explore/dungeon/item/Heal", HandleFieldItemUse);
        app.MapPost("/aoserver/nat/api/explore/dungeon/item/Cure", HandleFieldItemUse);

        async Task<IResult> HandleFieldItemSprinkle(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<FieldItemUseRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var ids = parsed?.USE?.Select(u => u.ID).ToArray() ?? [];
            var (data, inv) = stateSvc.UseFieldSprinkle(account, ids);
            return AoEndpointContext.MsgPackResult(new ItemSprinkleResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/item/Sprinkle", HandleFieldItemSprinkle);
        app.MapPost("/aoserver/nat/api/explore/dungeon/item/Sprinkle", HandleFieldItemSprinkle);

    }

    private static void MapInventoryAndStorageRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        async Task<IResult> HandleInventorySummary(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            _ = AoEndpointContext.TryDeserialize<InventorySummaryRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = stateSvc.GetInventory(account)
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/inventory/Summary", HandleInventorySummary);
        app.MapPost("/aoserver/nat/api/explore/dungeon/inventory/Summary", HandleInventorySummary);
        app.MapPost("/aoserver/nat/api/explore/village/inventory/Summary", HandleInventorySummary);
        app.MapPost("/aoserver/nat/api/home/inventory/Summary", HandleInventorySummary);

        async Task<IResult> HandleInventoryDrop(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<InventoryDropRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var ids = parsed?.ITEM?.Select(i => i.ID).ToArray() ?? [];
            var inv = stateSvc.DropInventoryItems(account, ids);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/inventory/Drop", HandleInventoryDrop);
        app.MapPost("/aoserver/nat/api/explore/dungeon/inventory/Drop", HandleInventoryDrop);
        app.MapPost("/aoserver/nat/api/explore/village/inventory/Drop", HandleInventoryDrop);
        app.MapPost("/aoserver/nat/api/home/inventory/Drop", HandleInventoryDrop);

        async Task<IResult> HandleInventoryHold(HttpRequest req, bool hold)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<InventoryIdRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var inv = stateSvc.HoldInventoryItem(account, parsed?.ID ?? 0, hold);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/com/inventory/Hold", (HttpRequest req) => HandleInventoryHold(req, true));
        app.MapPost("/aoserver/nat/api/com/inventory/Unhold", (HttpRequest req) => HandleInventoryHold(req, false));
        app.MapPost("/aoserver/nat/api/com/inventory/Enlarge", HandleInventorySummary);

        async Task<IResult> HandleStorageShow(HttpRequest req, AoStorageKind kind)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var detail = stateSvc.GetStorageExpandStatus(account, kind);
            ctx.Log($"    [RESP] StorageShow ({kind}) -> CNT={detail.CNT}/{detail.MAX}, NOW={detail.NOW}, NEXT={detail.NEXT}, PRC={detail.PRC}");
            return AoEndpointContext.MsgPackResult(new StrageExpandResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = new StrageExpandInfoData { ENL = detail }
            });
        }
        app.MapPost("/aoserver/nat/api/com/ruck/Show", (HttpRequest req) => HandleStorageShow(req, AoStorageKind.Rucksack));
        app.MapPost("/aoserver/nat/api/com/container/Show", (HttpRequest req) => HandleStorageShow(req, AoStorageKind.Container));

        async Task<IResult> HandleStorageEnlarge(HttpRequest req, AoStorageKind kind)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, detail, wth, inv) = stateSvc.EnlargeStorage(account, kind);
            ctx.Log($"    [RESP] StorageEnlarge ({kind}) -> ERR={err}, CNT={detail.CNT}/{detail.MAX}, NOW={detail.NOW}");
            return AoEndpointContext.MsgPackResult(new StrageExpandResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                INV = inv,
                API = new StrageExpandInfoData { ENL = detail }
            });
        }
        app.MapPost("/aoserver/nat/api/com/ruck/Enlarge", (HttpRequest req) => HandleStorageEnlarge(req, AoStorageKind.Rucksack));
        app.MapPost("/aoserver/nat/api/com/container/Enlarge", (HttpRequest req) => HandleStorageEnlarge(req, AoStorageKind.Container));

        async Task<IResult> HandleInventoryMove(HttpRequest req, bool toRucksack)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<InventoryMoveListRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var ids = parsed?.LIST?.Select(x => x.ID).ToArray() ?? [];
            var inv = stateSvc.MoveInventoryItems(account, ids, toRucksack);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/home/inventory/Bring", (HttpRequest req) => HandleInventoryMove(req, true));
        app.MapPost("/aoserver/nat/api/home/inventory/Reposit", (HttpRequest req) => HandleInventoryMove(req, false));

        async Task<IResult> HandleInventoryDispose(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<InventoryDisposeRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var ids = parsed?.ITEM?.Select(x => x.ID).ToArray() ?? [];
            var (inv, wth) = stateSvc.DisposeInventoryItems(account, ids);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth,
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/home/inventory/Dispose", HandleInventoryDispose);
        app.MapPost("/aoserver/nat/api/explore/field/inventory/Dispose", HandleInventoryDispose);
        app.MapPost("/aoserver/nat/api/explore/dungeon/inventory/Dispose", HandleInventoryDispose);
        app.MapPost("/aoserver/nat/api/explore/village/inventory/Dispose", HandleInventoryDispose);

    }

    private static void MapGateRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        async Task<IResult> HandleGateInfo(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (info, inv) = stateSvc.GetGateInfoWithInventory(account);
            return AoEndpointContext.MsgPackResult(new GateInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                GT = info.GT,
                INV = inv,
                API = info
            });
        }
        app.MapPost("/aoserver/nat/api/home/gate/Info", HandleGateInfo);
        app.MapPost("/aoserver/nat/api/explore/field/gate/Info", HandleGateInfo);
        app.MapPost("/aoserver/nat/api/explore/dungeon/gate/Info", HandleGateInfo);
        app.MapPost("/aoserver/nat/api/explore/village/gate/Info", HandleGateInfo);

        app.MapPost("/aoserver/nat/api/explore/field/gate/Stamp", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GateRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var gt = stateSvc.StampGate(account, parsed?.GT ?? 0);
            ctx.Log($"    [RESP] GateStamp (GT={parsed?.GT}) -> unlocked gates={gt.LIST?.Length}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                GT = gt
            });
        });

        async Task<IResult> HandleGateJump(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<GateRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var info = stateSvc.GetGateInfo(account);
            ctx.Log($"    [RESP] GateJump (GT={parsed?.GT})");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                GT = info.GT
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/gate/Jump", HandleGateJump);
        app.MapPost("/aoserver/nat/api/explore/dungeon/gate/Jump", HandleGateJump);
        app.MapPost("/aoserver/nat/api/explore/village/gate/Jump", HandleGateJump);
        app.MapPost("/aoserver/nat/api/home/gate/Jump", HandleGateJump);

    }

    private static void MapDungeonAndVillageRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        // 15b) Explore Dungeon & Village
        app.MapPost("/aoserver/nat/api/explore/dungeon/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<DungeonIdRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var df = parsed?.DF ?? 0;
            var (data, err, pop, reason) = stateSvc.TryGetDungeonInfo(account, df);
            ctx.Log($"    [RESP] DungeonInfo (DF={df}) -> ERR={err} ({reason})");
            return AoEndpointContext.MsgPackResult(new DungeonInfoResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = data
            });
        });

        app.MapPost("/aoserver/nat/api/explore/dungeon/Create", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<DungeonIdRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var df = parsed?.DF ?? 0;
            var (err, pop, reason) = stateSvc.CreateDungeon(account, df);
            ctx.Log($"    [RESP] DungeonCreate (DF={df}) -> ERR={err} ({reason})");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account)
            });
        });

        app.MapPost("/aoserver/nat/api/explore/dungeon/Leave", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            stateSvc.LeaveDungeon(account);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account)
            });
        });

        app.MapPost("/aoserver/nat/api/explore/dungeon/floor/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<DungeonFloorRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var df = parsed?.DF ?? 0;
            return AoEndpointContext.MsgPackResult(new DungeonFloorInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                API = stateSvc.GetDungeonFloorInfo(account, df, parsed?.NO ?? 1)
            });
        });

        app.MapPost("/aoserver/nat/api/explore/dungeon/floor/Create", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<DungeonFloorCreateRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var df = parsed?.DF ?? 0;
            var (err, pop, reason) = stateSvc.CreateDungeonFloor(account, parsed);
            ctx.Log($"    [RESP] DungeonFloorCreate (DF={df}, NO={parsed?.NO ?? 1}) -> ERR={err} ({reason})");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account)
            });
        });

        async Task<IResult> HandleDungeonFloorEnter(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<DungeonFloorRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var df = parsed?.DF ?? 0;
            var flr = parsed?.NO ?? 1;
            var (data, qstDelta, invAdd, err, pop, reason) = stateSvc.EnterDungeonFloor(account, df, flr);
            ctx.Log($"    [RESP] DungeonFloorEnter (DF={df}, NO={flr}) -> ERR={err} ({reason}), QST_DELTA={qstDelta?.LIST?.Length ?? 0}");
            if (err != 0)
            {
                return AoEndpointContext.MsgPackResult(new DungeonFieldDataResponse
                {
                    ERR = err,
                    POP = pop,
                    SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                    SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                    USER = AoEndpointContext.ToUserInfo(account),
                    API = null
                });
            }

            var (pty, inv, wth, gt, reg, alc, pnt, _) = stateSvc.GetHomeSnapshot(account);
            return AoEndpointContext.MsgPackResult(new DungeonFieldDataResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                QST = qstDelta,
                WTH = wth,
                GT = gt,
                PNT = pnt,
                ALC = alc,
                REG = reg,
                INV = inv,
                INV_ADD = invAdd,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/explore/dungeon/floor/Enter", HandleDungeonFloorEnter);
        app.MapPost("/aoserver/nat/api/explore/dungeon/floor/Reload", HandleDungeonFloorEnter);

        app.MapPost("/aoserver/nat/api/explore/dungeon/floor/Leave", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<DungeonFloorRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            return AoEndpointContext.MsgPackResult(new FieldEnterResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = stateSvc.GetInventory(account),
                API = stateSvc.LeaveDungeonFloor(account, parsed?.DF ?? 0)
            });
        });

        app.MapPost("/aoserver/nat/api/explore/dungeon/floor/Stamp", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<DungeonFloorRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (err, pop, wth, info) = stateSvc.StampDungeonFloor(account, parsed?.DF ?? 0, parsed?.NO ?? 1);
            ctx.Log($"    [RESP] DungeonFloorStamp (DF={parsed?.DF}, NO={parsed?.NO}) -> ERR={err}, OPN={info.OPN}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                WTH = wth
            });
        });

        app.MapPost("/aoserver/nat/api/explore/village/Info", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<VillageIdRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var townId = parsed?.DF ?? 1;
            var (info, qstDelta, invAdd, wth, alc, pty) = stateSvc.OnEnterVillage(account, townId);
            var (dms, pnt, reg, gt) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] VillageInfo (DF={townId}) -> CNT={info.CNT}, QST_DELTA={qstDelta?.LIST?.Length ?? 0}");
            return AoEndpointContext.MsgPackResult(new VillageInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = qstDelta,
                INV_ADD = invAdd,
                WTH = wth,
                ALC = alc,
                PTY = pty,
                DMS = dms,
                PNT = pnt,
                REG = reg,
                GT = gt,
                API = info
            });
        });

        app.MapPost("/aoserver/nat/api/explore/village/Heal", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<VillageIdRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var townId = parsed?.DF ?? 1;
            var (err, pop, party, wealth, heal) = stateSvc.HealAtVillage(account, townId);
            ctx.Log($"    [RESP] VillageHeal (DF={townId}) -> ERR={err}, HEAL={heal.HEAL}");
            return AoEndpointContext.MsgPackResult(new VillageHealResponse
            {
                ERR = err,
                POP = pop,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = party,
                WTH = wealth,
                API = heal
            });
        });
    }
}
