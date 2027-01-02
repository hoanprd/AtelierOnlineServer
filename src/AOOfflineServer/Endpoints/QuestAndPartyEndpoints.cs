using AOOfflineServer.Game;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Endpoints;

public static class QuestAndPartyEndpoints
{
    public static void MapQuestAndPartyEndpoints(WebApplication app, AoEndpointContext ctx)
    {
        MapQuestQueryRoutes(app, ctx);
        MapQuestActionRoutes(app, ctx);
        MapPartyCoreRoutes(app, ctx);
        MapPartyEquipFavAndSubRoutes(app, ctx);
    }

    private static void MapQuestQueryRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;

        // 11b) quest2/Fill
        async Task<IResult> HandleQuestFill(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var qst = stateSvc.GetQuestSummary(account);
            var dms = stateSvc.BuildDailyMission(account);
            var resp = new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = null,
                DMS = dms
            };
            ctx.Log($"    [RESP] Quest2Fill -> ID={account.Id}, QST_STORED={qst.LIST.Length} (QST=null)");
            return AoEndpointContext.MsgPackResult(resp);
        }
        app.MapPost("/aoserver/nat/api/home/quest2/Fill", HandleQuestFill);
        app.MapPost("/aoserver/nat/api/explore/field/quest2/Fill", HandleQuestFill);
        app.MapPost("/aoserver/nat/api/explore/dungeon/quest2/Fill", HandleQuestFill);
        app.MapPost("/aoserver/nat/api/explore/village/quest2/Fill", HandleQuestFill);

        // 11c) quest2/Summary
        async Task<IResult> HandleQuestSummary(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var qst = stateSvc.GetQuestSummary(account);
            var dms = stateSvc.BuildDailyMission(account);
            var resp = new QuestSummaryResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = null,
                DMS = dms,
                API = qst
            };
            ctx.Log($"    [RESP] Quest2Summary -> ID={account.Id}, API.LIST={qst.LIST.Length}");
            return AoEndpointContext.MsgPackResult(resp);
        }
        app.MapPost("/aoserver/nat/api/home/quest2/Summary", HandleQuestSummary);
        app.MapPost("/aoserver/nat/api/explore/field/quest2/Summary", HandleQuestSummary);
        app.MapPost("/aoserver/nat/api/explore/dungeon/quest2/Summary", HandleQuestSummary);
        app.MapPost("/aoserver/nat/api/explore/village/quest2/Summary", HandleQuestSummary);

        // 11c-2) quest2/Show
        async Task<IResult> HandleQuestShow(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<QuestShowRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);

            var isHome = req.Path.StartsWithSegments("/aoserver/nat/api/home", StringComparison.OrdinalIgnoreCase);
            var match = stateSvc.GetQuest(account, parsed?.DF ?? 0);
            var deliverableInv = stateSvc.BuildDeliverableInventory(account, parsed?.DF ?? 0, includeContainer: isHome);
            var resp = new QuestShowResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                INV = deliverableInv,
                API = new QuestShowData { QST = match }
            };
            ctx.Log($"    [RESP] Quest2Show (req.DF={parsed?.DF}) -> DF={match.DF}, STT={match.STT}");
            return AoEndpointContext.MsgPackResult(resp);
        }
        app.MapPost("/aoserver/nat/api/home/quest2/Show", HandleQuestShow);
        app.MapPost("/aoserver/nat/api/explore/field/quest2/Show", HandleQuestShow);
        app.MapPost("/aoserver/nat/api/explore/dungeon/quest2/Show", HandleQuestShow);
        app.MapPost("/aoserver/nat/api/explore/village/quest2/Show", HandleQuestShow);

    }

    private static void MapQuestActionRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;

        // 19) Quests (Start, Achieve, Deliver, Giveup, Departure)
        async Task<IResult> HandleQuestStart(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<QuestStartRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (data, qst, wth, invAdd, err) = stateSvc.StartQuest(account, parsed?.DF ?? 0, parsed?.TUTO?.DF ?? 0);
            var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial, ctx.ConfigStore.Current);
            ctx.Log($"    [RESP] QuestStart (DF={parsed?.DF}, TUTO={parsed?.TUTO?.DF}, ERR={err})");
            return AoEndpointContext.MsgPackResult(new QuestStartResponse
            {
                ERR = err,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = qst,
                WTH = wth,
                INV_ADD = invAdd,
                TUTO = tuto,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/home/quest2/Start", HandleQuestStart);
        app.MapPost("/aoserver/nat/api/explore/field/quest2/Start", HandleQuestStart);
        app.MapPost("/aoserver/nat/api/explore/dungeon/quest2/Start", HandleQuestStart);
        app.MapPost("/aoserver/nat/api/explore/village/quest2/Start", HandleQuestStart);

        async Task<IResult> HandleQuestDeliver(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<QuestDeliverRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var isHome = req.Path.StartsWithSegments("/aoserver/nat/api/home", StringComparison.OrdinalIgnoreCase);
            var (data, qst, wth, inv, invAdd, pty, pnt, alc, err) = stateSvc.DeliverQuest(
                account,
                parsed?.DF ?? 0,
                parsed?.DLV?.Select(d => d.ID).ToArray() ?? [],
                allowContainer: isHome && ctx.ConfigStore.Current.Global.AllowDeliverFromContainerAtHome);
            var (dms, _, reg, gt) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] QuestDeliver (DF={parsed?.DF}, ERR={err})");
            return AoEndpointContext.MsgPackResult(new QuestDeliverResponse
            {
                ERR = err,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = qst,
                WTH = wth,
                GT = gt,
                REG = reg,
                INV = inv,
                INV_ADD = invAdd,
                PTY = pty,
                PNT = pnt,
                DMS = dms,
                ALC = alc,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/home/quest2/Deliver", HandleQuestDeliver);
        app.MapPost("/aoserver/nat/api/explore/field/quest2/Deliver", HandleQuestDeliver);
        app.MapPost("/aoserver/nat/api/explore/dungeon/quest2/Deliver", HandleQuestDeliver);
        app.MapPost("/aoserver/nat/api/explore/village/quest2/Deliver", HandleQuestDeliver);

        async Task<IResult> HandleQuestAchieve(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<QuestAchieveRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (qst, inv, invAdd, wth, pnt, pty, alc) = stateSvc.AchieveQuest(account, parsed?.DF ?? 0);
            var (dms, _, reg, gt) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] QuestAchieve (DF={parsed?.DF}) -> deltaQuests={string.Join(",", (qst?.LIST ?? []).Select(q => $"{q.DF}:{q.STT}"))}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = qst,
                WTH = wth,
                GT = gt,
                REG = reg,
                PNT = pnt,
                DMS = dms,
                PTY = pty,
                ALC = alc,
                INV = inv,
                INV_ADD = invAdd
            });
        }
        app.MapPost("/aoserver/nat/api/home/quest2/Achieve", HandleQuestAchieve);
        app.MapPost("/aoserver/nat/api/explore/field/quest2/Achieve", HandleQuestAchieve);
        app.MapPost("/aoserver/nat/api/explore/dungeon/quest2/Achieve", HandleQuestAchieve);
        app.MapPost("/aoserver/nat/api/explore/village/quest2/Achieve", HandleQuestAchieve);

        async Task<IResult> HandleQuestGiveup(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<QuestGiveupRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (data, qst) = stateSvc.GiveupQuest(account, parsed?.DF ?? 0);
            return AoEndpointContext.MsgPackResult(new QuestGiveupResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = qst,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/home/quest2/Giveup", HandleQuestGiveup);
        app.MapPost("/aoserver/nat/api/explore/field/quest2/Giveup", HandleQuestGiveup);
        app.MapPost("/aoserver/nat/api/explore/dungeon/quest2/Giveup", HandleQuestGiveup);
        app.MapPost("/aoserver/nat/api/explore/village/quest2/Giveup", HandleQuestGiveup);

        async Task<IResult> HandleExtraQuestFinish(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<ExtraQuestFinishRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (qst, inv, invAdd, wth, pty, alc) = stateSvc.CompleteExtraQuest(account, parsed?.QUEST_DF ?? 0, parsed?.KEY_CHARA_NUM ?? 0);
            var (dms, pnt, reg, gt) = stateSvc.GetCommonSyncState(account);
            ctx.Log($"    [RESP] ExtraQuestFinish (QUEST_DF={parsed?.QUEST_DF}, KEY_CHARA_NUM={parsed?.KEY_CHARA_NUM})");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                QST = qst,
                WTH = wth,
                GT = gt,
                REG = reg,
                PNT = pnt,
                DMS = dms,
                PTY = pty,
                ALC = alc,
                INV = inv,
                INV_ADD = invAdd
            });
        }
        app.MapPost("/aoserver/nat/api/explore/field/quest2/Extra/Finish", HandleExtraQuestFinish);
        app.MapPost("/aoserver/nat/api/explore/dungeon/quest2/Extra/Finish", HandleExtraQuestFinish);
        app.MapPost("/aoserver/nat/api/home/quest2/Extra/Finish", HandleExtraQuestFinish);

        app.MapPost("/aoserver/nat/api/home/quest2/Departure", async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<QuestDepartureRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            if (parsed?.TUTO is { DF: > 0 })
            {
                db.MarkTutorialFinished(account.Id, parsed.TUTO.DF);
            }
            var (_, scnt) = db.BumpSession(account.Id);
            var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial, ctx.ConfigStore.Current);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                TUTO = tuto
            });
        });

    }

    private static void MapPartyCoreRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;

        // 20) Party (Info, Item, Equip, Member)
        async Task<IResult> HandlePartyInfo(HttpRequest req)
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
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = stateSvc.GetParty(account),
                INV = stateSvc.GetInventory(account)
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/Info", HandlePartyInfo);
        app.MapPost("/aoserver/nat/api/explore/field/party/Info", HandlePartyInfo);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/Info", HandlePartyInfo);
        app.MapPost("/aoserver/nat/api/explore/village/party/Info", HandlePartyInfo);

        async Task<IResult> HandlePartyItemInfo(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, _) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (itm, pty, inv) = stateSvc.GetPartyItemInfo(account);
            ctx.Log($"    [RESP] PartyItemInfo -> MANU={itm.MANU?.LIST?.Count ?? 0}, AUTO={itm.AUTO?.Count ?? 0}, ENB={itm.ENB?.Count ?? 0}");
            return AoEndpointContext.MsgPackResult(new PartyItemChooseResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv,
                API = itm
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/item/Info", HandlePartyItemInfo);
        app.MapPost("/aoserver/nat/api/explore/field/party/item/Info", HandlePartyItemInfo);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/item/Info", HandlePartyItemInfo);
        app.MapPost("/aoserver/nat/api/explore/village/party/item/Info", HandlePartyItemInfo);
        async Task<IResult> HandlePartyEquipInfo(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyEquipInfoRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (pty, inv) = stateSvc.GetEquipInfo(account, parsed);
            ctx.Log($"    [RESP] PartyEquipInfo (DF={parsed?.DF ?? 1}, CT={parsed?.CT ?? 0}) -> EQU={inv.EQU?.Count ?? 0}, RCK={inv.RCK?.Count ?? 0}, CON={inv.CON?.Count ?? 0}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/equip/Info", HandlePartyEquipInfo);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/Info", HandlePartyEquipInfo);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/Info", HandlePartyEquipInfo);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/Info", HandlePartyEquipInfo);
        app.MapPost("/aoserver/nat/api/home/party/member/Info", HandlePartyInfo);
        app.MapPost("/aoserver/nat/api/explore/field/party/member/Info", HandlePartyInfo);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/member/Info", HandlePartyInfo);
        app.MapPost("/aoserver/nat/api/explore/village/party/member/Info", HandlePartyInfo);

        async Task<IResult> HandlePartyMemberChoose(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyMemberChooseRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (pty, inv, err) = stateSvc.ChoosePartyMembers(account, parsed?.PT);
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = err,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/member/Choose", HandlePartyMemberChoose);
        app.MapPost("/aoserver/nat/api/explore/field/party/member/Choose", HandlePartyMemberChoose);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/member/Choose", HandlePartyMemberChoose);
        app.MapPost("/aoserver/nat/api/explore/village/party/member/Choose", HandlePartyMemberChoose);

    }

    private static void MapPartyEquipFavAndSubRoutes(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;
        var clientVersion = ctx.ClientVersion;
        var skipForceTutorial = ctx.SkipForceTutorial;

        async Task<IResult> HandleEquipFavInfo(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyEquipFavInfoRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (favList, pty, inv) = stateSvc.GetEquipFavList(account, parsed?.DF ?? 1);
            return AoEndpointContext.MsgPackResult(new PartyEquipFavoListResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv,
                API = favList
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/equip/FavInfo", HandleEquipFavInfo);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/FavInfo", HandleEquipFavInfo);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/FavInfo", HandleEquipFavInfo);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/FavInfo", HandleEquipFavInfo);
        app.MapPost("/aoserver/nat/api/home/party/equip/fav/Info", HandleEquipFavInfo);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/fav/Info", HandleEquipFavInfo);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/fav/Info", HandleEquipFavInfo);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/fav/Info", HandleEquipFavInfo);

        async Task<IResult> HandleEquipFavRegister(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyEquipFavRegisterRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (favList, pty, inv) = stateSvc.RegisterEquipFav(account, parsed);
            return AoEndpointContext.MsgPackResult(new PartyEquipFavoListResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv,
                API = favList
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/equip/FavRegister", HandleEquipFavRegister);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/FavRegister", HandleEquipFavRegister);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/FavRegister", HandleEquipFavRegister);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/FavRegister", HandleEquipFavRegister);
        app.MapPost("/aoserver/nat/api/home/party/equip/fav/Register", HandleEquipFavRegister);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/fav/Register", HandleEquipFavRegister);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/fav/Register", HandleEquipFavRegister);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/fav/Register", HandleEquipFavRegister);

        async Task<IResult> HandleEquipFavErase(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyEquipFavEraseRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (favList, pty, inv) = stateSvc.EraseEquipFav(account, parsed);
            return AoEndpointContext.MsgPackResult(new PartyEquipFavoListResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv,
                API = favList
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/equip/FavErase", HandleEquipFavErase);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/FavErase", HandleEquipFavErase);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/FavErase", HandleEquipFavErase);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/FavErase", HandleEquipFavErase);
        app.MapPost("/aoserver/nat/api/home/party/equip/fav/Erase", HandleEquipFavErase);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/fav/Erase", HandleEquipFavErase);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/fav/Erase", HandleEquipFavErase);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/fav/Erase", HandleEquipFavErase);

        async Task<IResult> HandlePartyMemberShow(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyMemberShowRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (data, pty, inv) = stateSvc.ShowPartyMember(account, parsed?.DF ?? 1);
            ctx.Log($"    [RESP] PartyMemberShow (DF={data.CH.DF}) -> WR={data.CH.EQU.WR}, BD={data.CH.EQU.BD}, SUB={data.CH.SUB.Count}, INV.ALL={(inv.EQU?.Count ?? 0) + (inv.RCK?.Count ?? 0)}");
            return AoEndpointContext.MsgPackResult(new PartyMemberShowResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv,
                API = data
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/member/Show", HandlePartyMemberShow);
        app.MapPost("/aoserver/nat/api/explore/field/party/member/Show", HandlePartyMemberShow);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/member/Show", HandlePartyMemberShow);
        app.MapPost("/aoserver/nat/api/explore/village/party/member/Show", HandlePartyMemberShow);

        async Task<IResult> HandlePartyItemChoose(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyItemChooseRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (itm, pty) = stateSvc.ChoosePartyItems(account, parsed);
            var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial, ctx.ConfigStore.Current);
            ctx.Log($"    [RESP] PartyItemChoose -> MANU={itm.MANU?.LIST?.Count ?? 0}, TUTO={parsed?.TUTO?.DF ?? 0}");
            return AoEndpointContext.MsgPackResult(new PartyItemChooseResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = stateSvc.GetInventory(account),
                TUTO = tuto,
                API = itm
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/item/Choose", HandlePartyItemChoose);
        app.MapPost("/aoserver/nat/api/explore/field/party/item/Choose", HandlePartyItemChoose);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/item/Choose", HandlePartyItemChoose);
        app.MapPost("/aoserver/nat/api/explore/village/party/item/Choose", HandlePartyItemChoose);

        async Task<IResult> HandlePartyEquipChoose(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyEquipChooseRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (pty, inv) = stateSvc.ChoosePartyEquip(account, parsed);
            var tuto = StarterStateBuilder.BuildTutorialStatusList(db.GetCompletedTutorialDfs(account.Id), skipForceTutorial, ctx.ConfigStore.Current);
            ctx.Log($"    [RESP] PartyEquipChoose (DF={parsed?.DF}, Visual={parsed?.CD_V is { Length: 9 }}) -> WR={parsed?.EQU?.WR}, BD={parsed?.EQU?.BD}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv,
                TUTO = tuto
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/equip/Choose", HandlePartyEquipChoose);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/Choose", HandlePartyEquipChoose);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/Choose", HandlePartyEquipChoose);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/Choose", HandlePartyEquipChoose);

        async Task<IResult> HandlePartyEquipRecommend(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyEquipRecommendRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (recData, pty, inv) = stateSvc.RecommendPartyEquip(account, parsed);
            ctx.Log($"    [RESP] PartyEquipRecommend (DF={parsed?.DF}, FRAME={parsed?.EQUIP_FRAME}, PRIO={parsed?.STATUS_PRIORITY}) -> WR={recData.CH.EQU.WR}, BD={recData.CH.EQU.BD}, SUB={recData.CH.SUB.Count}");
            return AoEndpointContext.MsgPackResult(new ResponseData<PartyEquipRecommendData>
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv,
                API = recData
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/equip/Recommend", HandlePartyEquipRecommend);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/Recommend", HandlePartyEquipRecommend);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/Recommend", HandlePartyEquipRecommend);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/Recommend", HandlePartyEquipRecommend);

        async Task<IResult> HandlePartyEquipSubInfo(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyEquipSubInfoRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (subInfo, pty, inv) = stateSvc.GetSubEquipInfo(account, parsed?.DF ?? 1);
            ctx.Log($"    [RESP] PartyEquipSubInfo (DF={parsed?.DF}) -> SUB={subInfo.SUB.Length}");
            return AoEndpointContext.MsgPackResult(new SubEquipInfoResponse
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv,
                API = subInfo
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/equip/sub/Info", HandlePartyEquipSubInfo);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/sub/Info", HandlePartyEquipSubInfo);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/sub/Info", HandlePartyEquipSubInfo);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/sub/Info", HandlePartyEquipSubInfo);

        async Task<IResult> HandlePartyEquipSubChoose(HttpRequest req)
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, _) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<PartyEquipSubChooseRequest>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = db.BumpSession(account.Id);
            var (pty, inv) = stateSvc.ChooseSubEquip(account, parsed);
            ctx.Log($"    [RESP] PartyEquipSubChoose (DF={parsed?.DF}) -> SUB={parsed?.SUB?.Length ?? 0}");
            return AoEndpointContext.MsgPackResult(new ResponseDataCommon
            {
                ERR = 0,
                SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() },
                SES = new SessionData { ID = (int)account.Id, CNT = scnt, CV = clientVersion },
                USER = AoEndpointContext.ToUserInfo(account),
                PTY = pty,
                INV = inv
            });
        }
        app.MapPost("/aoserver/nat/api/home/party/equip/sub/Choose", HandlePartyEquipSubChoose);
        app.MapPost("/aoserver/nat/api/explore/field/party/equip/sub/Choose", HandlePartyEquipSubChoose);
        app.MapPost("/aoserver/nat/api/explore/dungeon/party/equip/sub/Choose", HandlePartyEquipSubChoose);
        app.MapPost("/aoserver/nat/api/explore/village/party/equip/sub/Choose", HandlePartyEquipSubChoose);
    }
}
