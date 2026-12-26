using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AOOfflineServer;
using AOOfflineServer.Assets;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Crypto;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Endpoints;
using AOOfflineServer.Game;
using AOOfflineServer.Protocol;
using MessagePack;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;

namespace AOOfflineServer.SmokeTest;

internal static partial class Program
{
    private static async Task RunInProcessHttpSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 2: In-Process Live HTTP Multipart E2E Protocol Suite ---");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_smoketest_{Guid.NewGuid():N}.db");
        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb);

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

            // 2A. Health & Title
            var healthJson = await http.GetStringAsync($"{baseUrl}/health");
            Check("2A GET /health", healthJson.Contains("\"status\":\"ok\""));

            var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var svrInfo = await PostAoAsync<ServerInfoResponse>(http, baseUrl, "/aoserver/nat/api/title/server/Info", anonSes);
            Check("2A title/server/Info", svrInfo.ERR == 0 && svrInfo.API?.URL.API.EndsWith("/aoserver/nat/api/") == true);

            var svrStatus = await PostAoAsync<ServerStatusResponse>(http, baseUrl, "/aoserver/nat/api/title/server/Status", anonSes);
            Check("2A title/server/Status", svrStatus.ERR == 0 && svrStatus.API?.URL.ASS.EndsWith("/assets") == true);

            var guidMale = "smoke-male-guid-0001";
            var userCreate = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                new CreateUserRequest { GUID = guidMale, PLAT = 2, CV = 31503, NA = "", GEN = 0, OAUTH = 0 });
            Check("2A title/user/Create", userCreate.ERR == 0 && userCreate.USER?.URL == "" && userCreate.API?.USER.ID > 0);

            var userId = (int)userCreate.API!.USER.ID;
            var ses = new SessionData { ID = userId, CNT = userCreate.SES?.CNT ?? 2, CV = 31503 };

            var login = await PostAoAsync<ResponseDataCommon>(
                http, baseUrl, "/aoserver/nat/api/title/user/Login", ses,
                new UserLoginRequest { ID = userId, GUID = guidMale, CV = 31503 });
            Check("2A title/user/Login", login.ERR == 0 && login.USER?.URL == "" && login.USER.ID == userId);

            // 2B. Salon (Male & Female) + Home Enter
            var salonInfo = await PostAoAsync<SalonInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/salon/Info", ses);
            Check("2B home/salon/Info fresh GEN=0", salonInfo.ERR == 0 && salonInfo.API?.MAKE.GEN == 0);

            var salonMale = await PostAoAsync<SalonChooseResponse>(
                http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest
                {
                    DF = 1,
                    MAKE = new AppearanceInfoData { NAME = "スモーク男", GEN = 1, HAI = 2, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                });
            Check("2B home/salon/Choose Male GEN=1", salonMale.ERR == 0 && salonMale.API?.CH.MK?.GEN == 1);

            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/com/tuto/Summary", ses);
            var tutoFin = await PostAoAsync<TutorialFinishResponse>(
                http, baseUrl, "/aoserver/nat/api/com/tuto/Finish", ses,
                new TutorialFinishRequest { DF = 1 });
            Check("2B com/tuto/Finish DF=1", tutoFin.ERR == 0 && (tutoFin.TUTO?.LIST.Any(t => t.DF == 1) ?? false));

            var homeEnter = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            Check("2B home/Enter Male invariants",
                homeEnter.ERR == 0
                && homeEnter.QST is null
                && homeEnter.PTY?.MMB is { Count: 1 }
                && homeEnter.PTY.MMB[0].ROLE?.ROLETYPE == 1
                && homeEnter.PTY.MMB[0].CD_V is { Length: 9 }
                && homeEnter.INV?.EQU?.FirstOrDefault(e => e.ID == 23)?.DF == 30029999);

            var qstSum = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/quest2/Fill", ses);
            var hunt = await PostAoAsync<HuntStatusResponse>(http, baseUrl, "/aoserver/nat/api/com/hunt/Status", ses);
            var comm3003 = qstSum.API?.LIST.FirstOrDefault(q => q.DF == 300001003);
            Check("2B quest2/Summary & com/hunt/Status (TL empty, 300001003 Puni present)",
                qstSum.ERR == 0
                && (qstSum.API?.LIST.Length ?? 0) >= 4
                && qstSum.API!.LIST.All(q => string.IsNullOrEmpty(q.TL))
                && comm3003 is { CATEG: 3, STT: 2 } && string.IsNullOrEmpty(comm3003.TL)
                && hunt.API?.STS is not null,
                $"cnt={qstSum.API?.LIST.Length}, c3003_STT={comm3003?.STT}, nonEmptyTL={qstSum.API?.LIST.Count(q => !string.IsNullOrEmpty(q.TL))}");

            // Female account parity check
            var femCreate = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                new CreateUserRequest { GUID = "smoke-female-guid-0002", PLAT = 2, CV = 31503 });
            var femSes = new SessionData { ID = (int)femCreate.API!.USER.ID, CNT = 2, CV = 31503 };
            var femSalon = await PostAoAsync<SalonChooseResponse>(
                http, baseUrl, "/aoserver/nat/api/home/salon/Choose", femSes,
                new SalonChooseRequest
                {
                    DF = 1,
                    MAKE = new AppearanceInfoData { NAME = "アトリエ", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                });
            var femHome = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", femSes);
            Check("2B Female GEN=2 parity (salon + home/Enter)",
                femSalon.ERR == 0 && femHome.PTY?.MMB?[0].GEN == 2
                && femHome.PTY.MMB[0].ROLE?.ROLETYPE == 1
                && femHome.INV?.EQU?.FirstOrDefault(e => e.ID == 23)?.DF == 30029999);

            // 2C. Tutorial Area 99 Solo Battle
            var room99 = await PostAoAsync<ExploreRoomCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses,
                new ExploreRoomCreateRequest { PHO = "smoke99", DF = 99 });
            var field99 = await PostAoAsync<FieldEnterResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses,
                new ExploreFieldEnterRequest { DF = 99 });
            Check("2C Area 99 enter", room99.ERR == 0 && (field99.API?.ENS.Length ?? 0) > 0);

            var bt99Spot = field99.API!.ENS[0].NO;
            var bt99Start = await PostAoAsync<BattleStartResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses,
                new BattleStartRequest { BT = bt99Spot });
            Check("2C Area 99 battle/Start forced solo", bt99Start.ERR == 0 && bt99Start.API?.ENM.Length == 1);

            var bt99Fin = await PostAoAsync<BattleFinishResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                new BattleFinishRequest
                {
                    BT = bt99Spot,
                    KD = [new BattleKillEnemyRequest { NO = bt99Start.API!.ENM[0].NO }]
                });
            var pt99 = bt99Fin.API?.PT.FirstOrDefault();
            Check("2C Area 99 battle/Finish OG Lv1 EXP & THR (0..5)",
                bt99Fin.ERR == 0 && bt99Fin.API?.EXP == bt99Start.API.ENM[0].SPEC.EXP
                && pt99?.BF.LV == 1 && pt99.BF.EXP == 0 && pt99.BF.THR_L == 0 && pt99.BF.THR_H == 5
                && pt99.AF.LV == 1 && pt99.AF.EXP == bt99Fin.API.EXP && pt99.AF.THR_L == 0 && pt99.AF.THR_H == 5,
                $"EXP={bt99Fin.API?.EXP}, AF=Lv{pt99?.AF.LV}({pt99?.AF.EXP}/{pt99?.AF.THR_H})");

            // 2D. Alchemy, Shop, Gacha, Quests, Presents
            var alcInfo = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
            var expectedStarterRecipes = new HashSet<int> { 10350001, 10490001, 20090001 };
            var alcStarterOk = alcInfo.ERR == 0
                && alcInfo.API?.RCP.Count == 3
                && alcInfo.API.RCP.All(r => r.VL == 1 && expectedStarterRecipes.Contains(r.DF))
                && alcInfo.ALC?.ULRCP?.Count == 3
                && alcInfo.ALC.NRC == 3;
            var alcView = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Recipe", ses, new AlchemyRecipeRequest { DF = 10490001 });
            var alcConfirm = await PostAoAsync<AlchemyConfirmResponse>(
                http, baseUrl, "/aoserver/nat/api/home/alchemy/Confirm", ses,
                new AlchemyConfirmRequest { DF = 10490001 });
            var alcAlter = await PostAoAsync<AlchemyAlterResponse>(
                http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses,
                new AlchemyAlterRequest { DF = 10490001 });
            // Also synthesize 妖精の粉 (10510001) for 2F Fairy Powder live test!
            var alcPowder = await PostAoAsync<AlchemyAlterResponse>(
                http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses,
                new AlchemyAlterRequest { DF = 10510001 });
            var powderItemId = alcPowder.INV_ADD?.RCK?.FirstOrDefault()?.ID ?? 0;
            Check("2D Alchemy Info (3 OG starters 10350001/10490001/20090001 VL=1, NRC=3->2) / Confirm / Alter",
                alcStarterOk
                && alcView.ERR == 0 && alcView.ALC?.NRC == 2
                && alcConfirm.ERR == 0
                && alcAlter.INV_ADD?.RCK?.Count == 1
                && powderItemId > 0,
                $"rcpCount={alcInfo.API?.RCP.Count}, ulrcp={alcInfo.ALC?.ULRCP?.Count}, nrcAfterView={alcView.ALC?.NRC}");

            var shopInfo = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
            var shopBuy = await PostAoAsync<ShopBuyResponse>(
                http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                new ShopComBuyRequest { DF = 102, SELLID = 102 }); // Academy Wizard Hat 30010003
            var pickaxeBuy = await PostAoAsync<ShopBuyResponse>(
                http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                new ShopComBuyRequest { DF = 402, SELLID = 402 }); // Fairy Pickaxe 10440002 (QTY=50 => QUA=3 uses)
            var buyUni = await PostAoAsync<ShopBuyResponse>(
                http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                new ShopComBuyRequest { DF = 202, SELLID = 202 }); // うに 10200001
            var buyObs = await PostAoAsync<ShopBuyResponse>(
                http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                new ShopComBuyRequest { DF = 302, SELLID = 302 }); // 黒曜石 10010003 -> unlocks 10350010 クラフト
            var alcAfterUnlock = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
            var craftRecipe = alcAfterUnlock.API?.RCP.FirstOrDefault(r => r.DF == 10350010);
            var fairyPickaxeItem = pickaxeBuy.INV_ADD?.RCK?.FirstOrDefault(x => x.DF == 10440002);
            Check("2D Shop Info & Buy (102 + 402 QUA=3 + material buy 202/302 unlocks 10350010)",
                shopInfo.ERR == 0
                && shopBuy.API?.GET.Length == 1 && shopBuy.API.GET[0].DF == 30010003
                && fairyPickaxeItem is not null && fairyPickaxeItem.QUA == 3
                && buyUni.ALC is null
                && (buyObs.ALC?.ULRCP?.Contains(10350010) ?? false)
                && craftRecipe is { VL: 1, NEW: 1 },
                $"obsAlcUlrcp={buyObs.ALC?.ULRCP?.Count}, craftVL={craftRecipe?.VL}, craftNEW={craftRecipe?.NEW}");

            var gachaInfo = await PostAoAsync<GachaInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Info", ses);
            var gachaLot = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot", ses);
            var gachaItemId = gachaLot.INV_ADD?.RCK?.FirstOrDefault()?.ID ?? 0;
            Check("2D Gacha Info & Lot", gachaInfo.ERR == 0 && gachaLot.API?.LOT.Count == 1 && gachaItemId > 0);

            var preAreaQstSum = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            var tutoCommDfs = (preAreaQstSum.API?.LIST ?? []).Where(q => q.CATEG == 3).Select(q => q.DF).ToHashSet();
            var tutoNoLockedComm = !Enumerable.Range(300001004, 10).Concat(Enumerable.Range(300002001, 7))
                .Concat([900000001, 900000002]).Any(df => tutoCommDfs.Contains(df));
            var tutoNoSideOrChara = !(preAreaQstSum.API?.LIST ?? []).Any(q => q.CATEG is 2 or 5);
            Check("2D Tutorial Quest Summary (only 3 commissions 300001001..003; 0 Side/Chara/Special)",
                preAreaQstSum.ERR == 0
                && tutoCommDfs.Count == 3
                && tutoCommDfs.SetEquals([300001001, 300001002, 300001003])
                && tutoNoLockedComm
                && tutoNoSideOrChara,
                $"commCount={tutoCommDfs.Count}, total={preAreaQstSum.API?.LIST.Length}, noSideChara={tutoNoSideOrChara}");

            var qStart = await PostAoAsync<QuestStartResponse>(
                http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses,
                new QuestStartRequest { DF = 300001003 });
            var pntSum = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/present/Summary", ses);
            var firstPresentId = pntSum.PNT?.LIST?.FirstOrDefault()?.ID ?? 1001;
            var pntRecv = await PostAoAsync<PresentReceiveResponse>(
                http, baseUrl, "/aoserver/nat/api/home/present/Receive", ses,
                new PresentReceiveRequest { LIST = [new PresentIdRequest { ID = firstPresentId }] });
            Check("2D Quest Start & Present Summary/Receive", qStart.ERR == 0 && pntRecv.ERR == 0 && pntRecv.PNT?.CNT == 0);

            // 2E. Equipment (着がえ Full Flow)
            var partyInfo = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", ses);
            var memShow = await PostAoAsync<PartyMemberShowResponse>(
                http, baseUrl, "/aoserver/nat/api/home/party/member/Show", ses,
                new PartyMemberShowRequest { DF = 1 });
            var equipInfoAll = await PostAoAsync<ResponseDataCommon>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/Info", ses,
                new PartyEquipInfoRequest { DF = 1, CT = 0 });
            static IEnumerable<InventoryInfoData> AllInvItems(InventoryListData? inv) =>
                (inv?.CON ?? []).Concat(inv?.RCK ?? []).Concat(inv?.EQU ?? []).Concat(inv?.CD_EQU ?? []);

            var equipCatOk = true;
            foreach (var ct in new[] { 20, 21, 31, 32, 40 })
            {
                var tabInfo = await PostAoAsync<ResponseDataCommon>(
                    http, baseUrl, "/aoserver/nat/api/home/party/equip/Info", ses,
                    new PartyEquipInfoRequest { DF = 1, CT = ct });
                var items = AllInvItems(tabInfo.INV).ToList();
                if (items.Any(i => i.CATEG != ct)) equipCatOk = false;
            }
            Check("2E party/Info, member/Show, equip/Info (no materials, strict CT filtering)",
                partyInfo.PTY?.MMB?[0].ROLE?.ROLETYPE == 1
                && memShow.API?.CH.DF == 1
                && equipInfoAll.INV is not null
                && AllInvItems(equipInfoAll.INV).All(i => i.CATEG is >= 20 and <= 49)
                && !AllInvItems(equipInfoAll.INV).Any(i => i.CATEG == 11)
                && equipCatOk);

            // Reject raw material ID=24 (10710001 CATEG=11) if submitted to equip/Choose
            var rejectMatChoose = await PostAoAsync<ResponseDataCommon>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/Choose", ses,
                new PartyEquipChooseRequest
                {
                    DF = 1,
                    EQU = new EquipSlotData { HD = 24, WR = 24, WL = 0, BD = 24, AC = [new EquipAccessorySlotData { NO = 1, ID = 24 }] }
                });
            var heroAfterReject = rejectMatChoose.PTY?.MMB?[0];
            Check("2E equip/Choose rejects raw materials (preserves WR=22, BD=23, HD=0)",
                heroAfterReject?.EQU?.WR == 22 && heroAfterReject.EQU.BD == 23 && heroAfterReject.EQU.HD == 0
                && (heroAfterReject.EQU.AC?.Count ?? 0) == 0);

            var subInfo0 = await PostAoAsync<SubEquipInfoResponse>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/sub/Info", ses,
                new PartyEquipSubInfoRequest { DF = 1 });
            Check("2E equip/sub/Info returns equipment only (zero materials)",
                subInfo0.ERR == 0 && AllInvItems(subInfo0.INV).All(i => i.CATEG is >= 20 and <= 49));
            var subChoose = await PostAoAsync<ResponseDataCommon>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/sub/Choose", ses,
                new PartyEquipSubChooseRequest { DF = 1, SUB = [new SubEquipData { NO = 1, ID = 9 }] });
            var subInfo1 = await PostAoAsync<SubEquipInfoResponse>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/sub/Info", ses,
                new PartyEquipSubInfoRequest { DF = 1 });
            Check("2E equip/sub/Info & Choose (SUB=1 -> ID=9)",
                subInfo0.ERR == 0 && subChoose.PTY is not null && subChoose.INV is not null && subInfo1.API?.SUB.Any(s => s.ID == 9) == true);

            var recSub = await PostAoAsync<ResponseData<PartyEquipRecommendData>>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/Recommend", ses,
                new PartyEquipRecommendRequest { DF = 1, EQUIP_FRAME = 1, STATUS_PRIORITY = 2 });
            Check("2E equip/Recommend (FRAME=1, PRIO=2)", recSub.ERR == 0 && (recSub.API?.CH.SUB.Count ?? 0) >= 2);

            // Fav lowercase & PascalCase alias (KIND 0/1/2)
            var fav0 = await PostAoAsync<PartyEquipFavoListResponse>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/fav/Info", ses,
                new PartyEquipFavInfoRequest { DF = 1 });
            var favReg0 = await PostAoAsync<PartyEquipFavoListResponse>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/fav/Register", ses,
                new PartyEquipFavRegisterRequest
                {
                    DF = 1, NO = 1, KIND = 0, NAME = "Main1",
                    EQU = new EquipDataModel { WR = 22, BD = 23, AC = [] }
                });
            var favReg1 = await PostAoAsync<PartyEquipFavoListResponse>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/fav/Register", ses,
                new PartyEquipFavRegisterRequest
                {
                    DF = 1, NO = 1, KIND = 1, NAME = "Sub1",
                    SUB = [new SubEquipData { NO = 1, ID = 9 }]
                });
            var favReg2 = await PostAoAsync<PartyEquipFavoListResponse>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/fav/Register", ses,
                new PartyEquipFavRegisterRequest
                {
                    DF = 1, NO = 1, KIND = 2, NAME = "Coord1",
                    EQU = new EquipDataModel { WR = gachaItemId, BD = 23, AC = [] }
                });
            var favAlias = await PostAoAsync<PartyEquipFavoListResponse>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/FavInfo", ses,
                new PartyEquipFavInfoRequest { DF = 1 });
            var favErase = await PostAoAsync<PartyEquipFavoListResponse>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/fav/Erase", ses,
                new PartyEquipFavEraseRequest { DF = 1, NO = 1, KIND = 2 });
            Check("2E equip/fav/{Info,Register(0/1/2),Erase} + FavInfo alias",
                fav0.ERR == 0
                && favReg0.API?.FAV.Count == 1
                && favReg1.API?.SUB.Count == 1
                && favReg2.API?.CD.Count == 1
                && favAlias.API?.CD.Count == 1
                && favErase.API?.CD.Count == 0);

            // Visual CD_V split preserves EQU.WR=22, EQU.BD=23
            var visualChoose = await PostAoAsync<ResponseDataCommon>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/Choose", ses,
                new PartyEquipChooseRequest
                {
                    DF = 1,
                    EQU = new EquipSlotData { HD = 0, WR = gachaItemId, WL = 0, BD = 23, AC = [], HD_V = 0, SD_V = 0 },
                    CD_V = [1, 1, 1, 1, 1, 1, 1, 1, 1]
                });
            var heroAfterVisual = visualChoose.PTY?.MMB?[0];
            Check("2E equip/Choose Visual CD_V preserves main EQU",
                heroAfterVisual?.EQU?.WR == 22 && heroAfterVisual.EQU.BD == 23
                && heroAfterVisual.CD_EQU?.WR == gachaItemId
                && heroAfterVisual.CD_V is { Length: 9 } && heroAfterVisual.CD_V[0] == 1);

            // 2F. Albus Area 1: Ch1 Unlock, QuestArea GIM (Type 12), Gather RNG, Multi-Enemy Wave RNG & Chest Drops
            var room1 = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "smoke1", DF = 1 });
            var field1 = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter2", ses, new ExploreFieldEnter2Request { RID = room1.API!.RID, RNO = 1 });
            var qst1 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/quest2/Summary", ses);
            var ch1Quest = qst1.API?.LIST.FirstOrDefault(q => q.DF == 100001001);
            var ch2Quest = qst1.API?.LIST.FirstOrDefault(q => q.DF == 100002001);
            var ch3Quest = qst1.API?.LIST.FirstOrDefault(q => q.DF == 100003001);
            var sideUnlockedInitial = new[] { 200001001, 200001010, 200001021, 200001022, 200001023 }
                .All(df => qst1.API?.LIST.FirstOrDefault(q => q.DF == df)?.STT == 2);
            var sidePadlockedInitial = new[] { 200001005, 200001014, 200001017, 200001019 }
                .All(df => qst1.API?.LIST.All(q => q.DF != df) ?? true);
            var noPhantomQuestAreas = new[] { 15001, 15002, 15003, 15004, 15005, 15006 }
                .All(pos => field1.API?.GIM.All(g => g.NO != pos) ?? true)
                && (field1.API?.GIM.Any(g => g.NO == 13001) ?? false);
            var acadPtAfterCh1 = (field1.WTH?.LIST?.FirstOrDefault(w => w.DF == 9999)?.CHG?.GVN ?? 0)
                + (field1.WTH?.LIST?.FirstOrDefault(w => w.DF == 9999)?.CHG?.PRC ?? 0);
            var ch1CommAll13 = Enumerable.Range(300001001, 13).All(df => qst1.API?.LIST.Any(q => q.DF == df) ?? false);
            var sp9001Open = qst1.API?.LIST.Any(q => q.DF == 900000001) ?? false;
            var chara5001Open = qst1.API?.LIST.Any(q => q.DF == 500001001) ?? false;
            var ch2CommLocked = !Enumerable.Range(300002001, 7).Concat([900000002]).Any(df => qst1.API?.LIST.Any(q => q.DF != 0 && q.DF == df) ?? false);
            Check("2F Area 1 enter clears Ch1 (STT=4, +100 RNK_PT), omits inactive QuestArea GIM, omits Ch2/Ch3, pads Side",
                (field1.API?.SPT.Length ?? 0) > 10 && noPhantomQuestAreas && ch1Quest?.STT == 4 && ch2Quest is null && ch3Quest is null
                && sideUnlockedInitial && sidePadlockedInitial && acadPtAfterCh1 == 200
                && ch1CommAll13 && sp9001Open && chara5001Open && ch2CommLocked,
                $"ch1={ch1Quest?.STT}, noPhantomQA={noPhantomQuestAreas}, ch2Null={ch2Quest is null}, sideOpen={sideUnlockedInitial}, sideLock={sidePadlockedInitial}, pt={acadPtAfterCh1}, ch1Comm={ch1CommAll13}, sp1={sp9001Open}, c5001={chara5001Open}, ch2Locked={ch2CommLocked}");

            var spotsByKind = new Dictionary<int, int[]>
            {
                [1] = [11021],
                [2] = [11001, 11002, 11003, 11009],
                [4] = [11026, 11016],
                [5] = [11012, 11015, 11028],
                [8] = [11005, 11030, 11051],
                [9] = [11006, 11014, 11019],
                [10] = [11010, 11017, 11032],
                [12] = [11008],
                [13] = [11004],
                [14] = [11052],
                [15] = [11013, 11018, 11023],
                [16] = [11011, 11047, 11048],
                [17] = [11007, 11029, 11034]
            };
            var expectedPools = new Dictionary<int, HashSet<int>>
            {
                [1] = [10140001, 10140006],
                [2] = [10710001, 10900001, 10710006, 10730001, 10200001],
                [4] = [10090005, 10710001],
                [5] = [10180001, 10170002],
                [8] = [10920001, 10920002],
                [9] = [10220001, 10220002, 10050002, 10200001, 10270001],
                [10] = [10910001, 10130002],
                [12] = [10150001],
                [13] = [10310001],
                [14] = [10100001, 10910001, 10920001, 10150001],
                [15] = [10100001, 10730001, 10210002, 10270001, 10200001],
                [16] = [10090005],
                [17] = [10010002, 10010003]
            };
            static int ExpectedTraitFamily(int df) => df switch
            {
                10200001 or 10010002 or 10010003 => 1002,
                10710001 => 1003,
                10090005 => 1010,
                _ => 1001
            };

            var unbuffedQualities = new List<int>();
            var unbuffedTraitMismatches = new List<string>();
            var poolMismatches = new List<string>();
            var carriageOk = true;
            var unbuffedCountsValid = true;
            foreach (var (kind, spotNos) in spotsByKind)
            {
                foreach (var spNo in spotNos)
                {
                    var pick = await PostAoAsync<SpotPickResponse>(
                        http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", ses,
                        new SpotPickRequest { PP = spNo, US = 0 });
                    var items = pick.INV_ADD?.RCK ?? [];
                    if (kind == 14)
                    {
                        if (items.Count != 3 || items.Any(it => it.QTY != 70 || it.TRT != 100103))
                            carriageOk = false;
                    }
                    else
                    {
                        if (items.Count is < 1 or > 3) unbuffedCountsValid = false;
                    }
                    foreach (var it in items)
                    {
                        if (!expectedPools[kind].Contains(it.DF))
                            poolMismatches.Add($"kind={kind} sp={spNo} df={it.DF}");
                        if (kind != 14) unbuffedQualities.Add(it.QTY);
                        if (it.TRT > 0)
                        {
                            var fam = it.TRT / 100;
                            var lv = it.TRT % 100;
                            if (fam != ExpectedTraitFamily(it.DF) || lv is < 1 or > 3)
                                unbuffedTraitMismatches.Add($"sp={spNo} df={it.DF} trt={it.TRT}");
                        }
                    }
                }
            }
            Check("2F Area 1 ALL 13 spot kinds pool purity & per-item traits Lv1..3",
                poolMismatches.Count == 0 && unbuffedTraitMismatches.Count == 0 && carriageOk,
                $"poolErr=[{string.Join(";", poolMismatches)}], trtErr=[{string.Join(";", unbuffedTraitMismatches)}], carriageOk={carriageOk}");

            Check("2F Area 1 unbuffed SpotPick: 1..3 items, quality 10..64",
                unbuffedCountsValid && unbuffedQualities.Count >= 25 && unbuffedQualities.All(q => q is >= 10 and <= 64),
                $"picks={unbuffedQualities.Count}, minQ={unbuffedQualities.Min()}, maxQ={unbuffedQualities.Max()}");

            // Check Area 1 Gimmicks: Taru (13001), Tree (13004), IceBomb (13007)
            var gimBarrel = await PostAoAsync<GimmickActivateResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/gimmick/Activate", ses,
                new GimmickActivateRequest { GI = 13001, ITEM = 0 });
            var gimTree = await PostAoAsync<GimmickActivateResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/gimmick/Activate", ses,
                new GimmickActivateRequest { GI = 13004, ITEM = 0 });
            var gimIce = await PostAoAsync<GimmickActivateResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/gimmick/Activate", ses,
                new GimmickActivateRequest { GI = 13007, ITEM = 0 });
            var barrelPool = new HashSet<int> { 10900001, 10220001, 10050002, 10730001, 10010002 };
            var treeGimPool = new HashSet<int> { 10100001, 10730001, 10200001 };
            var iceGimPool = new HashSet<int> { 10010002, 10010003, 10920001 };
            Check("2F Area 1 GimmickActivate (Barrel 13001, Tree 13004, IceBomb 13007)",
                gimBarrel.API?.ACT == true && (gimBarrel.INV_ADD?.RCK?.Count ?? 0) is >= 1 and <= 2
                && (gimBarrel.INV_ADD?.RCK ?? []).All(x => barrelPool.Contains(x.DF))
                && gimTree.API?.ACT == true && (gimTree.INV_ADD?.RCK ?? []).All(x => treeGimPool.Contains(x.DF))
                && gimIce.API?.ACT == true && (gimIce.INV_ADD?.RCK ?? []).All(x => iceGimPool.Contains(x.DF)));

            // Fairy Tool durability (313502: 3 -> 2) & +2 drop count (313301: 3..5 items) & rare quality (35..74)
            var toolPick = await PostAoAsync<SpotPickResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", ses,
                new SpotPickRequest { PP = 11007, US = fairyPickaxeItem?.ID ?? 0 });
            var partyAfterTool = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", ses);
            var toolAfterPick = partyAfterTool.INV?.RCK?.FirstOrDefault(x => x.ID == fairyPickaxeItem?.ID);
            Check("2F Fairy Pickaxe (+2 items => 3..5, quality 35..74, uses 3 -> 2)",
                (toolPick.INV_ADD?.RCK?.Count ?? 0) is >= 3 and <= 5
                && (toolPick.INV_ADD?.RCK ?? []).All(it => it.QTY is >= 35 and <= 74 && expectedPools[17].Contains(it.DF))
                && toolAfterPick is not null && toolAfterPick.QUA == 2,
                $"cnt={toolPick.INV_ADD?.RCK?.Count}, toolQua={toolAfterPick?.QUA}");

            var sprinkle = await PostAoAsync<ItemSprinkleResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/item/Sprinkle", ses,
                new FieldItemUseRequest { USE = [new FieldItemUseEntry { ID = powderItemId }] });
            Check("2F item/Sprinkle Fairy Powder EXPR active", !string.IsNullOrEmpty(sprinkle.API?.EXPR));

            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "smoke1_buf", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });

            var buffedQualities = new List<int>();
            var buffedTraitMismatches = new List<string>();
            var buffedCarriageOk = true;
            foreach (var (kind, spotNos) in spotsByKind)
            {
                foreach (var spNo in spotNos)
                {
                    var pick = await PostAoAsync<SpotPickResponse>(
                        http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", ses,
                        new SpotPickRequest { PP = spNo, US = 0 });
                    foreach (var it in pick.INV_ADD?.RCK ?? [])
                    {
                        if (kind == 14)
                        {
                            if (it.QTY != 85 || it.TRT != 100103) buffedCarriageOk = false;
                        }
                        else
                        {
                            buffedQualities.Add(it.QTY);
                        }
                        if (it.TRT > 0)
                        {
                            var fam = it.TRT / 100;
                            var lv = it.TRT % 100;
                            if (fam != ExpectedTraitFamily(it.DF) || lv is < 1 or > 3)
                                buffedTraitMismatches.Add($"sp={spNo} df={it.DF} trt={it.TRT}");
                        }
                    }
                }
            }
            Check("2F Area 1 Fairy Powder buffed SpotPick: quality 25..79 (+15 OG), Carriage 85, per-item traits Lv1..3",
                buffedQualities.Count >= 25
                && buffedQualities.All(q => q is >= 25 and <= 79)
                && buffedCarriageOk
                && buffedTraitMismatches.Count == 0,
                $"picks={buffedQualities.Count}, minQ={buffedQualities.Min()}, maxQ={buffedQualities.Max()}, carriage85={buffedCarriageOk}");

            // Starter enemy spot BT=12001 -> forced solo 1 & exact Ghidra Formula__GetValue(1) specs
            var bt12001 = await PostAoAsync<BattleStartResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses,
                new BattleStartRequest { BT = 12001 });
            var bt12001Enm = bt12001.API?.ENM.FirstOrDefault();
            Check("2F Area 1 starter BT=12001 forced solo & exact OG SPEC (HP=74,SATK=172,EXP=1)",
                bt12001.ERR == 0 && bt12001.API?.ENM.Length == 1
                && bt12001Enm?.SPEC.HP == 74 && bt12001Enm.SPEC.SATK == 172
                && bt12001Enm.SPEC.SDEF == 161 && bt12001Enm.SPEC.SPD == 19 && bt12001Enm.SPEC.EXP == 1);

            // Multi-enemy normal Area 1 spot RNG across 15 starts (expect 1..3 enemies and at least one >= 2)
            var multiWaveSpot = field1.API!.ENS.FirstOrDefault(e => e.NO == 12002)?.NO
                ?? field1.API.ENS.FirstOrDefault(e => e.NO != 12001)?.NO ?? 12002;
            var waveSizes = new List<int>();
            var dropTiersValid = true;
            BattleStartResponse? lastStart = null;
            for (var i = 0; i < 15; i++)
            {
                var bt = await PostAoAsync<BattleStartResponse>(
                    http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses,
                    new BattleStartRequest { BT = multiWaveSpot });
                var enm = bt.API?.ENM ?? [];
                waveSizes.Add(enm.Length);
                if (enm.Any(e => e.DR is not (0 or 1 or 3))) dropTiersValid = false;
                lastStart = bt;
            }
            Check("2F Area 1 multi-enemy wave RNG (1..3, DR in {0,1,3})",
                waveSizes.All(w => w is >= 1 and <= 3) && waveSizes.Any(w => w >= 2) && dropTiersValid,
                $"sizes=[{string.Join(",", waveSizes)}]");

            for (var retry = 0; retry < 15 && (lastStart?.API?.ENM.Length ?? 0) < 2; retry++)
            {
                lastStart = await PostAoAsync<BattleStartResponse>(
                    http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses,
                    new BattleStartRequest { BT = multiWaveSpot });
            }
            var sampleMultiStart = (lastStart?.API?.ENM.Length ?? 0) >= 2 ? lastStart : null;

            if (sampleMultiStart is not null)
            {
                var expectedExp = sampleMultiStart.API!.ENM.Sum(e => e.SPEC.EXP);
                var kd = sampleMultiStart.API.ENM.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray();
                var fin = await PostAoAsync<BattleFinishResponse>(
                    http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest { BT = multiWaveSpot, KD = kd });
                var allowedEnemyTraitFamilies = new HashSet<int> { 1001, 1002, 1015, 1016, 1017, 1018, 1019, 1020, 1021 };
                var dropTraitsOk = (fin.INV_ADD?.RCK ?? [])
                    .Where(it => it.TRT > 0)
                    .All(it => allowedEnemyTraitFamilies.Contains(it.TRT / 100) && (it.TRT % 100) is >= 1 and <= 3);
                var heroRes = fin.API?.PT.FirstOrDefault();
                Check("2F Multi-enemy BattleFinish OG EXP/EXP_LV/DropTraits",
                    fin.ERR == 0 && fin.API?.EXP == expectedExp && fin.API.AET > 0
                    && fin.API.DR.Length == (fin.INV_ADD?.RCK?.Count ?? 0)
                    && dropTraitsOk
                    && heroRes is not null && heroRes.AF.THR_H > heroRes.AF.THR_L,
                    $"KD={kd.Length}, EXP={fin.API?.EXP}(exp={expectedExp}), Lv={heroRes?.BF.LV}->{heroRes?.AF.LV}({heroRes?.AF.EXP}/{heroRes?.AF.THR_H})");
            }
            else
            {
                Check("2F Multi-enemy BattleFinish OG EXP/EXP_LV/DropTraits", false, "No wave >= 2 rolled in 15 tries");
            }

            var alcAfterField = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/alchemy/Info", ses);
            Check("2F Area 1 gather & battle dynamically unlock additional OG recipes",
                (alcAfterField.API?.RCP.Count ?? 0) > (alcAfterUnlock.API?.RCP.Count ?? 4)
                && (alcAfterField.ALC?.ULRCP?.Count ?? 0) == alcAfterField.API?.RCP.Count,
                $"recipesBeforeAlbus={alcAfterUnlock.API?.RCP.Count}, recipesAfterAlbus={alcAfterField.API?.RCP.Count}");

            // 2G. Full OG Quest & Degree Suite (Ch.1 Side -> Companions/Chara -> Degree Gate -> Ch.2 Main/Side -> Solo Boss -> Commissions -> Special)
            var qCreate = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                new CreateUserRequest { GUID = "smoke-quest-e2e-guid", PLAT = 2, CV = 31503 });
            var qSes = new SessionData { ID = (int)qCreate.API!.USER.ID, CNT = 2, CV = 31503 };
            var salonChoose = await PostAoAsync<SalonChooseResponse>(
                http, baseUrl, "/aoserver/nat/api/home/salon/Choose", qSes,
                new SalonChooseRequest
                {
                    DF = 1,
                    MAKE = new AppearanceInfoData { NAME = "クエスト", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                });
            Check("2G Salon Choose returns full CharaDetailExactData + PTY",
                salonChoose.ERR == 0
                && (salonChoose.PTY?.MMB?.Count ?? 0) == 1
                && salonChoose.API?.CH?.EQU is not null
                && salonChoose.API.CH.SUB is not null
                && salonChoose.API.CH.ELM.Length == 6
                && salonChoose.API.CH.MK is not null
                && salonChoose.API.CH.STT is not null
                && salonChoose.API.CH.CD_EQU is not null
                && salonChoose.API.CH.CD_V.Length == 9
                && salonChoose.API.CH.BAL is not null);

            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", qSes, new ExploreRoomCreateRequest { PHO = "q1", DF = 1 });
            var qInitEnter = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", qSes, new ExploreFieldEnterRequest { DF = 1 });
            Check("2G Initial Area 1 GIM omits phantom QuestArea spots (15001/15002/15004)",
                qInitEnter.API?.GIM is not null
                && qInitEnter.API.GIM.All(g => g.NO != 15001 && g.NO != 15002 && g.NO != 15004));

            foreach (var gatedDid in new[] { 10001, 10002, 100001, 100002, 100003, 20001 })
            {
                var dInfo = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", qSes, new DungeonIdRequest { DF = gatedDid });
                var dCreate = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Create", qSes, new DungeonIdRequest { DF = gatedDid });
                var dFloorEnter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", qSes, new DungeonFloorRequest { DF = gatedDid, NO = 1 });
                var dFloorCreate = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", qSes, new DungeonFloorCreateRequest { DF = gatedDid, NO = 1 });
                Check($"2G Dungeon {gatedDid} blocked across Info/Create/FloorCreate/FloorEnter (Default-Deny)",
                    dInfo.ERR != 0 && (dInfo.POP?.Count ?? 0) > 0
                    && dCreate.ERR != 0 && (dCreate.POP?.Count ?? 0) > 0
                    && dFloorCreate.ERR != 0 && (dFloorCreate.POP?.Count ?? 0) > 0
                    && dFloorEnter.ERR != 0 && (dFloorEnter.POP?.Count ?? 0) > 0 && dFloorEnter.API is null,
                    $"info={dInfo.ERR}, create={dCreate.ERR}, fCreate={dFloorCreate.ERR}, fEnter={dFloorEnter.ERR}");
            }

            // Isolated config test verifying AoDungeonUnlockMode (None / QuestOrderedOrCleared / QuestCleared) & Default-Deny when Enabled=1
            var tempDunRoot = Path.Combine(Path.GetTempPath(), $"ao_dun_test_{Guid.NewGuid():N}");
            var tempDunCfgDir = Path.Combine(tempDunRoot, "config");
            var tempDunDbPath = Path.Combine(tempDunRoot, "test.db");
            try
            {
                CopyDirectoryRecursive(Path.Combine(AoPathResolver.FindRepoRoot(), "config"), tempDunCfgDir);
                var testDunCsv = Path.Combine(tempDunCfgDir, "table", "DungeonConfig.csv");
                File.WriteAllText(
                    testDunCsv,
                    string.Join("\r\n",
                        "//,DungeonID,Name,ReturnArea,MaxFloor,UnlockMode,UnlockQuestDF,EnemyPoolDFs,DifficultyNames,Enabled,LockedMessage",
                        "Gõ // để ẩn,Mã Dungeon,Tên,Area trả về,MaxFloor,UnlockMode,UnlockQuestDF,EnemyPoolDFs,DifficultyNames,Enabled,LockedMessage",
                        ",100001,煌めく小山,10,50,QuestOrderedOrCleared,100005003,501|204,初級|中級,1,Ch5 Ordering/Clear",
                        ",100002,黄金の果樹園,10,2,QuestCleared,100005005,3101|501,初級|中級,1,Ch5 Cleared only",
                        ",100003,キノコの大地,10,2,None,0,301|204,初級|中級,1,Always open") + "\r\n",
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

                using var dunHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                long dPlayerId;
                SessionData dSes;

                var (dunApp1, dunCtx1, dunUrl1, _) = await StartTestServerAsync(tempDunDbPath, configDirOverride: tempDunCfgDir, deleteExisting: true);
                DungeonInfoResponse d100001Locked;
                try
                {
                    var dCreateUser = await PostAoAsync<TitleUserCreateResponse>(
                        dunHttp, dunUrl1, "/aoserver/nat/api/title/user/Create", anonSes,
                        new CreateUserRequest { GUID = "dun-unlock-mode-guid", PLAT = 2, CV = 31503 });
                    dPlayerId = dCreateUser.API!.USER.ID;
                    dSes = new SessionData { ID = (int)dPlayerId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(dunHttp, dunUrl1, "/aoserver/nat/api/home/Enter", dSes);

                    var d100003Info = await PostAoAsync<DungeonInfoResponse>(dunHttp, dunUrl1, "/aoserver/nat/api/explore/dungeon/Info", dSes, new DungeonIdRequest { DF = 100003 });
                    var d100003Create = await PostAoAsync<ResponseDataCommon>(dunHttp, dunUrl1, "/aoserver/nat/api/explore/dungeon/Create", dSes, new DungeonIdRequest { DF = 100003 });
                    var d100003Floor = await PostAoAsync<DungeonFieldDataResponse>(dunHttp, dunUrl1, "/aoserver/nat/api/explore/dungeon/floor/Enter", dSes, new DungeonFloorRequest { DF = 100003, NO = 1 });
                    Check("2G Unlocked Dungeon 100003 (None) succeeds on Info/Create/FloorEnter",
                        d100003Info.ERR == 0 && (d100003Info.API?.DTY?.Length ?? 0) > 0 && (d100003Info.API?.WPT?.Length ?? 0) > 0
                        && d100003Create.ERR == 0
                        && d100003Floor.ERR == 0 && d100003Floor.API?.DGN is not null);

                    d100001Locked = await PostAoAsync<DungeonInfoResponse>(dunHttp, dunUrl1, "/aoserver/nat/api/explore/dungeon/Info", dSes, new DungeonIdRequest { DF = 100001 });
                }
                finally
                {
                    await dunApp1.StopAsync();
                    await dunApp1.DisposeAsync();
                }

                // Phase 2: Set 100005003 & 100005005 to Ordering (CLR=0) -> 100001 MUST open (no deadlock), 100002 MUST stay locked
                var dDb = new PlayerDatabase(tempDunDbPath);
                var dState = JsonSerializer.Deserialize<PlayerGameState>(dDb.GetStateJson(dPlayerId))!;
                dState.Quests.Add(new QuestDetailData { DF = 100005003, STT = (int)AoQuestState.Ordering, STP = (int)AoQuestStep.TryTarget, CLR = 0 });
                dState.Quests.Add(new QuestDetailData { DF = 100005005, STT = (int)AoQuestState.Ordering, STP = (int)AoQuestStep.TryTarget, CLR = 0 });
                dDb.SaveStateJson(dPlayerId, JsonSerializer.Serialize(dState));
                SqliteConnection.ClearAllPools();

                DungeonInfoResponse d100001Ordering;
                DungeonInfoResponse d100002Ordering;
                var (dunApp2, _, dunUrl2, _) = await StartTestServerAsync(tempDunDbPath, configDirOverride: tempDunCfgDir, deleteExisting: false);
                try
                {
                    d100001Ordering = await PostAoAsync<DungeonInfoResponse>(dunHttp, dunUrl2, "/aoserver/nat/api/explore/dungeon/Info", dSes, new DungeonIdRequest { DF = 100001 });
                    d100002Ordering = await PostAoAsync<DungeonInfoResponse>(dunHttp, dunUrl2, "/aoserver/nat/api/explore/dungeon/Info", dSes, new DungeonIdRequest { DF = 100002 });
                }
                finally
                {
                    await dunApp2.StopAsync();
                    await dunApp2.DisposeAsync();
                }

                // Phase 3: Clear 100005005 -> 100002 MUST open, unlisted 20001 MUST stay blocked (Default-Deny)
                dState.ClearedQuestDfs.Add(100005005);
                dDb.SaveStateJson(dPlayerId, JsonSerializer.Serialize(dState));
                SqliteConnection.ClearAllPools();

                var (dunApp3, _, dunUrl3, _) = await StartTestServerAsync(tempDunDbPath, configDirOverride: tempDunCfgDir, deleteExisting: false);
                try
                {
                    var d100002Cleared = await PostAoAsync<DungeonInfoResponse>(dunHttp, dunUrl3, "/aoserver/nat/api/explore/dungeon/Info", dSes, new DungeonIdRequest { DF = 100002 });
                    var d20001Unlisted = await PostAoAsync<DungeonInfoResponse>(dunHttp, dunUrl3, "/aoserver/nat/api/explore/dungeon/Info", dSes, new DungeonIdRequest { DF = 20001 });
                    Check("2G UnlockMode: QuestOrderedOrCleared avoids deadlock, QuestCleared blocks Ordering, Unlisted stays Default-Deny",
                        d100001Locked.ERR != 0
                        && d100001Ordering.ERR == 0
                        && d100002Ordering.ERR != 0
                        && d100002Cleared.ERR == 0
                        && d20001Unlisted.ERR != 0 && (d20001Unlisted.POP?.Count ?? 0) > 0,
                        $"100001_lock={d100001Locked.ERR}, 100001_ord={d100001Ordering.ERR}, 100002_ord={d100002Ordering.ERR}, 100002_clr={d100002Cleared.ERR}, 20001={d20001Unlisted.ERR}");
                }
                finally
                {
                    await dunApp3.StopAsync();
                    await dunApp3.DisposeAsync();
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { if (Directory.Exists(tempDunRoot)) Directory.Delete(tempDunRoot, recursive: true); } catch { }
            }

            var qShow = await PostAoAsync<QuestShowResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Show", qSes, new QuestShowRequest { DF = 200001004 });
            var qShowTalk = await PostAoAsync<QuestShowResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Show", qSes, new QuestShowRequest { DF = 200001001 });
            Check("2G QuestShow filters INV strictly to quest DLV items (NEW=0) and omits INV when no DLV",
                qShowTalk.INV is null
                && (qShow.INV?.RCK ?? []).Concat(qShow.INV?.CON ?? []).All(i => i.DF == 10490001 && i.NEW == 0));
            var qLockedStart = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = 100002001 });
            var qLockedSideStart = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = 200001005 });
            var qInitialSummary = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", qSes);
            var titlesInit = await PostAoAsync<MissionTitleResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Title", qSes);
            var flagsInit = await PostAoAsync<FlagInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/flag/Info", qSes, new FlagInfoRequest { DF = [100001001] });
            var t2002Init = titlesInit.API?.FirstOrDefault(d => d.DF == 2002);
            var t57Init = titlesInit.API?.FirstOrDefault(d => d.DF == 57);
            var t11Init = titlesInit.API?.FirstOrDefault(d => d.DF == 11);
            var t3001Init = titlesInit.API?.FirstOrDefault(d => d.DF == 3001);
            Check("2G QuestShow includes INV, locked Ch.2 & Side 200001005 rejected & omitted, Title Degree steps un-cleared initially",
                qShow.INV?.RCK is not null
                && qLockedStart.ERR != 0
                && qLockedSideStart.ERR != 0
                && qInitialSummary.API?.LIST.FirstOrDefault(q => q.DF == 100002001) is null
                && qInitialSummary.API?.LIST.FirstOrDefault(q => q.DF == 200001005) is null
                && qInitialSummary.API?.LIST.FirstOrDefault(q => q.DF == 200001001)?.STT == 2
                && t2002Init is { NOW: 0, NXT: 1, CNT: 0, BDR: 18, CMP: 0 }
                && t57Init is { NOW: 0, NXT: 1, CNT: 0, BDR: 1 }
                && t11Init is { NOW: 0, NXT: 1, CNT: 1, BDR: 5 }
                && t3001Init is { NOW: 0, NXT: 1, BDR: 5 }
                && flagsInit.API?.flags.FirstOrDefault(f => f.flag_df == 100001001)?.flag_vl == 1,
                $"t2002={t2002Init?.NOW}/{t2002Init?.NXT}/{t2002Init?.CNT}/{t2002Init?.BDR}, t57={t57Init?.NOW}/{t57Init?.NXT}, t11={t11Init?.NOW}/{t11Init?.NXT}/{t11Init?.CNT}/{t11Init?.BDR}");

            async Task<QuestTalkResponse> DoTalkQuestAsync(int qdf, bool viaHome = false)
            {
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = qdf });
                var talkRoute = viaHome ? "/aoserver/nat/api/home/npc/quest/Talk" : "/aoserver/nat/api/explore/field/npc/quest/Talk";
                return await PostAoAsync<QuestTalkResponse>(http, baseUrl, talkRoute, qSes, new NpcQuestTalkRequest { DF = qdf });
            }
            async Task DoAraQuestAsync(int qdf, int expectedGimPos = 0)
            {
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = qdf });
                if (expectedGimPos > 0)
                {
                    var rm = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", qSes, new ExploreRoomCreateRequest { PHO = $"qa{qdf}", DF = 1 });
                    var fld = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter2", qSes, new ExploreFieldEnter2Request { RID = rm.API!.RID, RNO = 1 });
                    Check($"2G Quest {qdf} field GIM exposes QuestArea spot {expectedGimPos}",
                        fld.API?.GIM.Any(g => g.NO == expectedGimPos && g.POS == expectedGimPos && g.KILL == 0) ?? false);
                }
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/quest2/Achieve", qSes, new QuestAchieveRequest { DF = qdf });
            }
            async Task<BattleFinishResponse> DoEnmQuestAsync(int qdf, int spotOrEnemyDf, Action<BattleStartResponse>? onStart = null)
            {
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = qdf });
                await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", qSes, new ExploreRoomCreateRequest { PHO = $"qe{qdf}", DF = 1 });
                var ent = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", qSes, new ExploreFieldEnterRequest { DF = 1 });
                var spot = ent.API!.ENS.First(e => e.DF == spotOrEnemyDf || e.NO == spotOrEnemyDf);
                var st = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", qSes, new BattleStartRequest { BT = spot.NO });
                onStart?.Invoke(st);
                return await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", qSes,
                    new BattleFinishRequest { BT = spot.NO, KD = [new BattleKillEnemyRequest { NO = st.API!.ENM[0].NO }] });
            }
            async Task<QuestDeliverResponse> DoDeliverQuestAsync(int qdf)
            {
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = qdf });
                return await PostAoAsync<QuestDeliverResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Deliver", qSes, new QuestDeliverRequest { DF = qdf, DLV = [] });
            }
            async Task GatherUntilOwnedAsync(int itemDf, int needCount, int[] spotNos)
            {
                for (var round = 0; round < 6; round++)
                {
                    var curParty = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", qSes);
                    var owned = (curParty.INV?.RCK ?? []).Count(i => i.DF == itemDf) + (curParty.INV?.CON ?? []).Count(i => i.DF == itemDf);
                    if (owned >= needCount) return;
                    await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", qSes, new ExploreRoomCreateRequest { PHO = $"g{itemDf}_{round}", DF = 1 });
                    await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", qSes, new ExploreFieldEnterRequest { DF = 1 });
                    foreach (var spNo in spotNos)
                    {
                        await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", qSes, new SpotPickRequest { PP = spNo, US = 0 });
                    }
                }
            }

            // Ch.1 Key Chain 1 (200001001..004 -> unlocks 200001005 + grants RNK_PT to Wealth 9999)
            var talk2001 = await DoTalkQuestAsync(200001001, viaHome: true);
            var ptAfter2001 = (talk2001.WTH?.LIST?.FirstOrDefault(w => w.DF == 9999)?.CHG?.GVN ?? 0)
                + (talk2001.WTH?.LIST?.FirstOrDefault(w => w.DF == 9999)?.CHG?.PRC ?? 0);
            await DoAraQuestAsync(200001002, expectedGimPos: 15001);
            var fin2003 = await DoEnmQuestAsync(200001003, 200001003);
            var fin2003DropIds = (fin2003.API?.DR ?? []).Select(d => d.ID).ToHashSet();
            var fin2003Drops = (fin2003.INV_ADD?.RCK ?? []).Where(i => fin2003DropIds.Contains(i.ID)).ToList();
            Check("2G Quest Wolf 200001003 drops Wolf pool only (never 10310002 stick; RWD_ITEM 50010001 synced via INV & INV_ADD==DR)",
                fin2003.ERR == 0
                && fin2003Drops.All(i => i.DF is 10190001 or 10250005 or 10190004)
                && (fin2003.INV?.RCK?.Any(i => i.DF == 50010001) ?? false)
                && (fin2003.INV_ADD?.RCK?.Count ?? 0) == (fin2003.API?.DR?.Length ?? -1)
                && (fin2003.API?.QST?.ACH?.Length ?? 0) > 0,
                $"drops=[{string.Join(",", fin2003Drops.Select(x => x.DF))}], invAdd={fin2003.INV_ADD?.RCK?.Count}, dr={fin2003.API?.DR?.Length}");
            await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", qSes, new AlchemyAlterRequest { DF = 10490001 });
            var dlv2004 = await DoDeliverQuestAsync(200001004);
            var sumAfter2004 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", qSes);
            var titlesMid = await PostAoAsync<MissionTitleResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Title", qSes);
            var t2002Mid = titlesMid.API?.FirstOrDefault(d => d.DF == 2002);
            var t57Mid = titlesMid.API?.FirstOrDefault(d => d.DF == 57);
            var t11Mid = titlesMid.API?.FirstOrDefault(d => d.DF == 11);
            Check("2G home/npc/quest/Talk grants RNK_PT, Chain 1 unlocks 200001005 (locks 014/017), & Degrees stay NOT cleared",
                talk2001.ERR == 0 && ptAfter2001 == 250
                && dlv2004.QST?.LIST.FirstOrDefault(q => q.DF == 200001005)?.STT == 2
                && sumAfter2004.API?.LIST.FirstOrDefault(q => q.DF == 200001005)?.STT == 2
                && sumAfter2004.API?.LIST.FirstOrDefault(q => q.DF == 200001014) is null
                && sumAfter2004.API?.LIST.FirstOrDefault(q => q.DF == 200001017) is null
                && t2002Mid is { NOW: 0, NXT: 1, CNT: 4, BDR: 18 }
                && t57Mid is { NOW: 1, NXT: 2, CNT: 1, BDR: 10 }
                && t11Mid is { NOW: 0, NXT: 1, BDR: 5 },
                $"t2002Mid={t2002Mid?.NOW}/{t2002Mid?.CNT}, t57Mid={t57Mid?.NOW}/{t57Mid?.CNT}, t11Mid={t11Mid?.NOW}/{t11Mid?.CNT}");

            // Ch.1 Key Chain 2 (200001005..009 -> Chain auto-start 200001006, Guaranteed 10330002 drop, Sorel DF=3 rookie & no-FRM + INV returned)
            var talk2005 = await DoTalkQuestAsync(200001005);
            var autoStarted2006 = talk2005.QST?.LIST.FirstOrDefault(q => q.DF == 200001006);
            Check("2G Chain quest auto-starts direct sub-part 200001006 (STT=3, STP=2) on 200001005 complete",
                autoStarted2006 is { STT: 3, STP: 2 });
            await GatherUntilOwnedAsync(10710001, 1, [11001, 11002, 11003, 11009]);
            await DoDeliverQuestAsync(200001006);
            await DoAraQuestAsync(200001007);
            var fin2008 = await DoEnmQuestAsync(200001008, 200001008);
            var has1033 = fin2008.INV_ADD?.RCK?.Any(x => x.DF == 10330002) ?? false;
            var dlvSorel = await DoDeliverQuestAsync(200001009);
            var sorelMmb = dlvSorel.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
            var sorelBody = dlvSorel.INV?.EQU?.FirstOrDefault(e => e.ID == (sorelMmb?.EQU?.BD ?? 0));
            Check("2G Sorel join returns INV+EQU, wears 30029999 with HD=0/AC=0/HD_V=0, & leaves FRM=1",
                sorelMmb is not null
                && sorelBody?.DF == 30029999
                && sorelMmb.EQU is { HD: 0, HD_V: 0 }
                && (sorelMmb.EQU.AC?.Count ?? 0) == 0
                && sorelMmb.BAL is not null
                && (dlvSorel.PTY?.FRM?.Count ?? 0) == 1
                && (dlvSorel.INV?.EQU?.Any(e => e.ID == sorelMmb.EQU.WR) ?? false),
                $"bd={sorelBody?.DF}, hd={sorelMmb?.EQU?.HD}, ac={sorelMmb?.EQU?.AC?.Count}, frm={dlvSorel.PTY?.FRM?.Count}, wrInInv={dlvSorel.INV?.EQU?.Any(e => e.ID == (sorelMmb?.EQU?.WR ?? -1))}");
            var qSumSorel = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", qSes);
            var flagsSorel = await PostAoAsync<FlagInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/flag/Info", qSes, new FlagInfoRequest { DF = [23003000] });
            Check("2G Quest 200001008 guaranteed 10330002 & 200001009 recruits Sorel (DF=3), unlocks 500003001 & 200001019",
                has1033
                && (dlvSorel.PTY?.MMB?.Any(m => m.DF == 3) ?? false)
                && flagsSorel.API?.flags.FirstOrDefault(f => f.flag_df == 23003000)?.flag_vl == 1
                && qSumSorel.API?.LIST.FirstOrDefault(q => q.DF == 500003001)?.STT == 2
                && qSumSorel.API?.LIST.FirstOrDefault(q => q.DF == 200001019)?.STT == 2
                && qSumSorel.API?.LIST.FirstOrDefault(q => q.DF == 200001014) is null,
                $"has1033={has1033}, dlvErr={dlvSorel.ERR}, hasSorel={dlvSorel.PTY?.MMB?.Any(m => m.DF == 3)}, stt5003={qSumSorel.API?.LIST.FirstOrDefault(q => q.DF == 500003001)?.STT}");

            // Ch.1 Key Chain 3..5 (200001010..018 -> 200001011 DLV filtering -> Anise DF=4 joins -> unlocks 200001017!)
            await DoTalkQuestAsync(200001010);
            await GatherUntilOwnedAsync(10010002, 2, [11007, 11029, 11034]);
            await GatherUntilOwnedAsync(10020001, 1, [11001]); // Ensure non-iron-ore items exist in bag before 200001011 Show
            var pBefore2011 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", qSes);
            var show2011 = await PostAoAsync<QuestShowResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Show", qSes, new QuestShowRequest { DF = 200001011 });
            Check("2G Quest 200001011 Show excludes Uni & non-10010002 items, stored INV has NEW=0 vs INV_ADD NEW=1",
                (pBefore2011.INV?.RCK ?? []).Concat(pBefore2011.INV?.CON ?? []).Any(i => i.DF != 10010002)
                && (pBefore2011.INV?.RCK ?? []).Concat(pBefore2011.INV?.CON ?? []).All(i => i.NEW == 0)
                && (show2011.INV?.RCK?.Count ?? 0) >= 2
                && (show2011.INV?.RCK ?? []).Concat(show2011.INV?.CON ?? []).All(i => i.DF == 10010002 && i.NEW == 0)
                && (fin2008.INV_ADD?.RCK?.All(i => i.NEW == 1) ?? false));
            await DoDeliverQuestAsync(200001011);
            await DoAraQuestAsync(200001012);
            await DoEnmQuestAsync(200001013, 200001013);
            var sumAfter2013 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", qSes);
            await DoTalkQuestAsync(200001014);
            await DoAraQuestAsync(200001015);
            var finAnise = await DoEnmQuestAsync(200001016, 200001016);
            var aniseMmb = finAnise.PTY?.MMB?.FirstOrDefault(m => m.DF == 4);
            var aniseBody = finAnise.INV?.EQU?.FirstOrDefault(e => e.ID == (aniseMmb?.EQU?.BD ?? 0));
            Check("2G Anise BattleFinish join returns INV+EQU, wears 30029999 with HD=0/AC=0/HD_V=0, & leaves FRM=1",
                aniseMmb is not null
                && aniseBody?.DF == 30029999
                && aniseMmb.EQU is { HD: 0, HD_V: 0 }
                && (aniseMmb.EQU.AC?.Count ?? 0) == 0
                && aniseMmb.BAL is not null
                && (finAnise.PTY?.FRM?.Count ?? 0) == 1
                && (finAnise.INV?.EQU?.Any(e => e.ID == aniseMmb.EQU.WR) ?? false),
                $"bd={aniseBody?.DF}, hd={aniseMmb?.EQU?.HD}, ac={aniseMmb?.EQU?.AC?.Count}, frm={finAnise.PTY?.FRM?.Count}, wrInInv={finAnise.INV?.EQU?.Any(e => e.ID == (aniseMmb?.EQU?.WR ?? -1))}");
            var sumAfter2016 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", qSes);
            Check("2G Chain 3 unlocks 200001014 (after Sorel+Anise4) & Chain 4 unlocks 200001017",
                sumAfter2013.API?.LIST.FirstOrDefault(q => q.DF == 200001014)?.STT == 2
                && sumAfter2013.API?.LIST.FirstOrDefault(q => q.DF == 200001017) is null
                && sumAfter2016.API?.LIST.FirstOrDefault(q => q.DF == 200001017)?.STT == 2);
            await DoTalkQuestAsync(200001017);
            await DoAraQuestAsync(200001018, expectedGimPos: 15004);

            // Practice GET quest via alchemy & Alchemy Lv 5
            await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = 200001021 });
            var alcPractice = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", qSes, new AlchemyAlterRequest { DF = 10840001 });
            var alcLvLoop = alcPractice;
            while ((alcLvLoop.ALC?.LV ?? 1) < 5)
            {
                alcLvLoop = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", qSes, new AlchemyAlterRequest { DF = 10490001 });
            }

            // Still < 10 Battle Wins (4 quest battles so far) -> Ch.2 must stay OMITTED so Ch.3 is never exposed!
            var preWin10 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", qSes);
            var ch2StillLocked = preWin10.API?.LIST.FirstOrDefault(q => q.DF == 100002001) is null
                && preWin10.API?.LIST.FirstOrDefault(q => q.DF == 100003001) is null;

            // Win 6 more battles to reach 10 -> Ch.2 unlocks STT=2!
            for (var b = 0; b < 6; b++)
            {
                await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", qSes, new ExploreRoomCreateRequest { PHO = $"w{b}", DF = 1 });
                await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", qSes, new ExploreFieldEnterRequest { DF = 1 });
                var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", qSes, new BattleStartRequest { BT = 12001 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", qSes,
                    new BattleFinishRequest { BT = 12001, KD = [new BattleKillEnemyRequest { NO = bs.API!.ENM[0].NO }] });
            }

            var postCh1Summary = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", qSes);
            var titlesAfterCh1 = await PostAoAsync<MissionTitleResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Title", qSes);
            var partyAfterCh1 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", qSes);
            var t2002Done = titlesAfterCh1.API?.FirstOrDefault(d => d.DF == 2002);
            var t57Done = titlesAfterCh1.API?.FirstOrDefault(d => d.DF == 57);
            var t11Done = titlesAfterCh1.API?.FirstOrDefault(d => d.DF == 11);
            Check("2G All 18 Key Side + ALC Lv5 + 10 Wins unlocks Ch.2 (omitted->2, Ch.3 hidden), Practice GET, & Anise (DF=4)",
                ch2StillLocked
                && (partyAfterCh1.PTY?.MMB?.Any(m => m.DF == 4) ?? false)
                && postCh1Summary.API?.LIST.FirstOrDefault(q => q.DF == 500004001)?.STT == 2
                && alcPractice.QST?.LIST.FirstOrDefault(q => q.DF == 200001021)?.STT == 4
                && t2002Done is { NOW: 1, NXT: 1, CNT: 18, BDR: 18, CMP: 100 }
                && t57Done is { NOW: 2, NXT: 3, CNT: 10, BDR: 20 }
                && t11Done is { NOW: >= 1 }
                && postCh1Summary.API?.LIST.FirstOrDefault(q => q.DF == 100002001)?.STT == 2
                && postCh1Summary.API?.LIST.FirstOrDefault(q => q.DF == 100003001) is null,
                $"ch2Pre={ch2StillLocked}, hasAnise={partyAfterCh1.PTY?.MMB?.Any(m => m.DF == 4)}, alc2021={alcPractice.QST?.LIST.FirstOrDefault(q => q.DF == 200001021)?.STT}, t2002={t2002Done?.NOW}/{t2002Done?.NXT}/{t2002Done?.CNT}, t57={t57Done?.NOW}/{t57Done?.NXT}/{t57Done?.CNT}, t11Now={t11Done?.NOW}, ch2Post={postCh1Summary.API?.LIST.FirstOrDefault(q => q.DF == 100002001)?.STT}");

            // Clear Main Ch.2 (100002001..100002007) -> unlocks Ch.2 Side & Cresson + Solo Boss 200002012
            await DoTalkQuestAsync(100002001);
            await DoAraQuestAsync(100002002);
            await DoEnmQuestAsync(100002003, 100002003);
            await DoAraQuestAsync(100002004);
            await DoAraQuestAsync(100002005);
            await DoEnmQuestAsync(100002006, 100002006);
            await DoTalkQuestAsync(100002007);

            await DoTalkQuestAsync(200002001);
            await DoAraQuestAsync(200002002);
            await DoEnmQuestAsync(200002003, 200002003);
            BattleStartResponse? startBoss2012 = null;
            var finBoss = await DoEnmQuestAsync(200002012, 200002012, st => startBoss2012 = st);

            var sumCh2Side = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", qSes);
            var partyCh2 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", qSes);
            Check("2G Ch.2 Main clear -> Ch.2 Side -> Cresson (DF=5), 500005001, & Solo Boss 200002012",
                (partyCh2.PTY?.MMB?.Any(m => m.DF == 5) ?? false)
                && sumCh2Side.API?.LIST.FirstOrDefault(q => q.DF == 500005001)?.STT == 2
                && sumCh2Side.API?.LIST.FirstOrDefault(q => q.DF == 200002012)?.STT == 4
                && (startBoss2012?.API?.ENM is { Length: > 0 } && startBoss2012.API.ENM.All(e => e.DR == 3))
                && (finBoss.INV?.RCK?.Any(x => x.DF == 20090017) ?? false)
                && (finBoss.INV_ADD?.RCK?.Count ?? 0) == (finBoss.API?.DR?.Length ?? -1)
                && (finBoss.API?.QST?.ACH?.Length ?? 0) > 0
                && sumCh2Side.API?.LIST.FirstOrDefault(q => q.DF == 200002013)?.STT == 2
                && sumCh2Side.API?.LIST.FirstOrDefault(q => q.DF == 200002014)?.STT == 2);

            // Commissions: 20 available + Specials 900000001..002 after Ch.2 unlocks, 5-active cap, Giveup, repeatable CC=2
            var allCommDfs = Enumerable.Range(300001001, 13).Concat(Enumerable.Range(300002001, 7)).ToArray();
            var allCommPresent = allCommDfs.All(df => sumCh2Side.API?.LIST.Any(q => q.DF == df) ?? false)
                && (sumCh2Side.API?.LIST.Any(q => q.DF == 900000001) ?? false)
                && (sumCh2Side.API?.LIST.Any(q => q.DF == 900000002) ?? false);
            foreach (var cDf in new[] { 300001001, 300001002, 300001004, 300001005, 300001006 })
            {
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = cDf });
            }
            var comm6 = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = 300001007 });
            await PostAoAsync<QuestGiveupResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Giveup", qSes, new QuestGiveupRequest { DF = 300001006 });

            for (var r = 0; r < 2; r++)
            {
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = 300001003 });
                await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", qSes, new ExploreRoomCreateRequest { PHO = $"cm{r}", DF = 1 });
                await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", qSes, new ExploreFieldEnterRequest { DF = 1 });
                var cbs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", qSes, new BattleStartRequest { BT = 12001 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", qSes,
                    new BattleFinishRequest { BT = 12001, KD = [new BattleKillEnemyRequest { NO = cbs.API!.ENM[0].NO }] });
            }

            var q3001 = (await DoDeliverQuestAsync(300001001)); // 10490001 still in inventory from Lv5 crafts
            var acadBeforeComm = (q3001.WTH?.LIST?.FirstOrDefault(w => w.DF == 9999)?.CHG?.GVN ?? 0)
                + (q3001.WTH?.LIST?.FirstOrDefault(w => w.DF == 9999)?.CHG?.PRC ?? 0);
            var ethBeforeSpecial = (q3001.WTH?.LIST?.FirstOrDefault(w => w.DF == 2)?.CHG?.GVN ?? 0) + (q3001.WTH?.LIST?.FirstOrDefault(w => w.DF == 2)?.CHG?.PRC ?? 0);
            var spStart = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", qSes, new QuestStartRequest { DF = 900000001 });
            var ethAfterStart = (spStart.WTH?.LIST?.FirstOrDefault(w => w.DF == 2)?.CHG?.GVN ?? 0) + (spStart.WTH?.LIST?.FirstOrDefault(w => w.DF == 2)?.CHG?.PRC ?? 0);
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", qSes, new ExploreRoomCreateRequest { PHO = "sp1", DF = 1 });
            var spField = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", qSes, new ExploreFieldEnterRequest { DF = 1 });
            var spSpot = spField.API!.ENS.First(e => e.DF == 900000001);
            var spBs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", qSes, new BattleStartRequest { BT = spSpot.NO });
            var spFin = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", qSes,
                new BattleFinishRequest { BT = spSpot.NO, KD = [new BattleKillEnemyRequest { NO = spBs.API!.ENM[0].NO }] });
            var acadAfterSpecial = (spFin.WTH?.LIST?.FirstOrDefault(w => w.DF == 9999)?.CHG?.GVN ?? 0)
                + (spFin.WTH?.LIST?.FirstOrDefault(w => w.DF == 9999)?.CHG?.PRC ?? 0);
            var exRes = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/quest2/Extra/Finish", qSes, new ExtraQuestFinishRequest { QUEST_DF = 850000001, KEY_CHARA_NUM = 1 });
            var finalQSum = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", qSes);
            var c1003 = finalQSum.API?.LIST.FirstOrDefault(q => q.DF == 300001003);
            var c1001 = finalQSum.API?.LIST.FirstOrDefault(q => q.DF == 300001001);
            var s9001 = finalQSum.API?.LIST.FirstOrDefault(q => q.DF == 900000001);
            Check("2G Commissions (20 open, 5-cap, repeatable CC=2) & Special 900000001 (-500 Ether, +RNK_PT) & Extra/Finish",
                allCommPresent
                && comm6.ERR != 0
                && c1003?.STT == 2 && c1003.CC == 2
                && c1001?.STT == 2 && c1001.CC == 1 && (q3001.INV_ADD?.RCK?.Any(i => i.DF == 10220001) ?? false)
                && spStart.ERR == 0 && ethAfterStart == ethBeforeSpecial - 500
                && acadAfterSpecial > acadBeforeComm
                && s9001?.STT == 2 && s9001.CC == 1
                && exRes.ERR == 0);

            // 2H. Zero Catch-All audit
            Check("2H Zero [CATCH-ALL] hits across entire SmokeTest", ctx.CatchAllCount == 0, $"CatchAllCount={ctx.CatchAllCount}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(tempDb)) File.Delete(tempDb);
        }
    }

    private static void CopyDirectoryRecursive(string srcDir, string dstDir)
    {
        Directory.CreateDirectory(dstDir);
        foreach (var file in Directory.EnumerateFiles(srcDir))
        {
            File.Copy(file, Path.Combine(dstDir, Path.GetFileName(file)), overwrite: true);
        }
        foreach (var sub in Directory.EnumerateDirectories(srcDir))
        {
            CopyDirectoryRecursive(sub, Path.Combine(dstDir, Path.GetFileName(sub)));
        }
    }

}
