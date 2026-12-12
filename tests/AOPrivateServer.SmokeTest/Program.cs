using System.Diagnostics;
using AOPrivateServer;
using AOPrivateServer.Endpoints;
using AOPrivateServer.Game;
using AOPrivateServer.Protocol;
using AOPrivateServer.Storage;
using MessagePack;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;

namespace AOPrivateServer.SmokeTest;

internal static class Program
{
    private static readonly int[] Ch1TutorialDfs = [1, 5, 16, 17, 18, 19, 20, 24, 25, 26, 44];
    private static int _passCount;
    private static int _failCount;

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (args.Length >= 1 && string.Equals(args[0], "--generate-checkpoints", StringComparison.OrdinalIgnoreCase))
        {
            var outDir = args.Length >= 2 ? args[1] : @"E:\PostGitHub\AOPrivateServer\tests\checkpoints";
            await GenerateCheckpointsAsync(outDir);
            return 0;
        }

        var sw = Stopwatch.StartNew();
        Console.WriteLine("============================================================");
        Console.WriteLine("  AOPrivateServer Tier-1 Automated Smoke & Protocol Suite");
        Console.WriteLine("============================================================");

        RunUnitInvariantsSuite();
        await RunInProcessHttpSuiteAsync();

        sw.Stop();
        Console.WriteLine("------------------------------------------------------------");
        Console.WriteLine($"Summary: PASS={_passCount}, FAIL={_failCount} ({sw.Elapsed.TotalSeconds:F2}s)");
        return _failCount == 0 ? 0 : 1;
    }

    private static void Check(string name, bool condition, string? detail = null)
    {
        if (condition)
        {
            _passCount++;
            Console.WriteLine($"[PASS] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" :: {detail}"));
        }
        else
        {
            _failCount++;
            Console.WriteLine($"[FAIL] {name}" + (string.IsNullOrEmpty(detail) ? "" : $" :: {detail}"));
        }
    }

    private static void RunUnitInvariantsSuite()
    {
        Console.WriteLine("\n--- Suite 1: Starter State & MessagePack 0-Based Invariants ---");

        foreach (var gen in new[] { 1, 2 })
        {
            var acc = new PlayerAccount(
                Id: 1,
                Code: "AO000001",
                Guid: $"unit-guid-{gen}",
                Name: gen == 1 ? "ヒーロー" : "アトリエ",
                Gender: gen,
                SessionId: 1001,
                SessionCount: 1);

            var party = StarterStateBuilder.BuildParty(acc);
            var inv = StarterStateBuilder.BuildInventory(gen);

            Check($"Starter Party GEN={gen} single hero", party.MMB is { Count: 1 } && party.MMB[0].DF == 1 && party.MMB[0].GEN == gen);
            Check($"Starter Party GEN={gen} ROLE non-null", party.MMB![0].ROLE is not null && party.MMB[0].ROLE!.ROLETYPE == 1);
            Check($"Starter Party GEN={gen} CD_V length 9", party.MMB[0].CD_V is { Length: 9 });
            Check($"Starter Party GEN={gen} Manual Item tray LIM=2 empty", party.ITM?.MANU?.LIM == 2 && party.ITM.MANU.LIST.Count == 0);

            var starterBody = inv.EQU?.FirstOrDefault(e => e.ID == 23);
            Check($"Starter Inventory GEN={gen} Rookie Body 30029999", starterBody is not null && starterBody.DF == 30029999 && starterBody.EC == 1);
        }

        // MessagePack round-trip sanity on complex response wrappers
        var home = new HomeEnterResponse
        {
            ERR = 0,
            SVR = new ServerInfoData { MODE = 0, TIME = "2026-12-12 00:00:00" },
            SES = new SessionData { ID = 1, CNT = 2, CV = 31503 },
            USER = new UserInfoData { ID = 1, CD = "AO123", NA = "Test", URL = "" },
            PTY = StarterStateBuilder.BuildParty(new PlayerAccount(1, "AO123", "g", "Test", 1, 1001, 1)),
            INV = StarterStateBuilder.BuildInventory(1),
            API = new HomeEnterData { GB = new HomeGachaBadgeInfo { IS_UPDT = 0, GI = new() } }
        };
        var homeRt = MessagePackSerializer.Deserialize<HomeEnterResponse>(MessagePackSerializer.Serialize(home));
        Check("MsgPack RoundTrip HomeEnterResponse", homeRt.ERR == 0 && homeRt.USER?.URL == "" && homeRt.PTY?.MMB?[0].ROLE?.ROLETYPE == 1);

        var subResp = new SubEquipInfoResponse
        {
            ERR = 0,
            API = new SubEquipInfoData { SUB = [new SubEquipData { NO = 1, ID = 9 }] }
        };
        var subRt = MessagePackSerializer.Deserialize<SubEquipInfoResponse>(MessagePackSerializer.Serialize(subResp));
        Check("MsgPack RoundTrip SubEquipInfoResponse", subRt.API?.SUB.Length == 1 && subRt.API.SUB[0].ID == 9);

        var recResp = new ResponseData<PartyEquipRecommendData>
        {
            ERR = 0,
            API = new PartyEquipRecommendData
            {
                CH = new CharaDetailExactData
                {
                    DF = 1,
                    EQU = new EquipSlotData { WR = 22, BD = 23 },
                    SUB = [new SubEquipData { NO = 1, ID = 9 }],
                    CD_V = new int[9]
                }
            }
        };
        var recRt = MessagePackSerializer.Deserialize<ResponseData<PartyEquipRecommendData>>(MessagePackSerializer.Serialize(recResp));
        Check("MsgPack RoundTrip PartyEquipRecommendResponse", recRt.API?.CH.SUB.Count == 1 && recRt.API.CH.CD_V.Length == 9);
    }

    private static async Task<(WebApplication App, AoEndpointContext Ctx, string BaseUrl, string DbPath)> StartTestServerAsync(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(dbPath)) File.Delete(dbPath);

        var (app, ctx) = AoServerApp.Build(
            args: [],
            configOverrides: new Dictionary<string, string?>
            {
                ["AOServer:DatabasePath"] = dbPath,
                ["AOServer:VerboseLogging"] = "false",
                ["Logging:LogLevel:Default"] = "Error"
            },
            listenUrlOverride: "http://127.0.0.1:0",
            skipAssetStoreInit: true);

        await app.StartAsync();
        var baseUrl = app.Urls.First().TrimEnd('/');
        return (app, ctx, baseUrl, dbPath);
    }

    private static async Task<TResp> PostAoAsync<TResp>(HttpClient http, string baseUrl, string path, SessionData ses, object? reqPayload = null)
    {
        using var form = new MultipartFormDataContent();
        var sesBytes = MessagePackSerializer.Serialize(ses);
        form.Add(new ByteArrayContent(sesBytes), "ses", "ses.bin");
        if (reqPayload is not null)
        {
            var reqBytes = MessagePackSerializer.Serialize(reqPayload.GetType(), reqPayload);
            form.Add(new ByteArrayContent(reqBytes), "req", "req.bin");
        }
        else
        {
            form.Add(new ByteArrayContent([]), "req", "req.bin");
        }

        using var resp = await http.PostAsync($"{baseUrl}{path}", form);
        resp.EnsureSuccessStatusCode();
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        return MessagePackSerializer.Deserialize<TResp>(bytes);
    }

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
            Check("2B quest2/Summary & com/hunt/Status", qstSum.ERR == 0 && (qstSum.API?.LIST.Length ?? 0) >= 4 && hunt.API?.STS is not null);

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
            Check("2C Area 99 battle/Finish", bt99Fin.ERR == 0 && bt99Fin.API?.EXP > 0);

            // 2D. Alchemy, Shop, Gacha, Quests, Presents
            var alcInfo = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Recipe", ses, new AlchemyRecipeRequest { DF = 10490001 });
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
            Check("2D Alchemy Info/Confirm/Alter (incl. 10510001 Fairy Powder)",
                alcInfo.ERR == 0 && alcConfirm.ERR == 0 && alcAlter.INV_ADD?.RCK?.Count == 1 && powderItemId > 0);

            var shopInfo = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
            var shopBuy = await PostAoAsync<ShopBuyResponse>(
                http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                new ShopComBuyRequest { DF = 102, SELLID = 102 }); // Academy Wizard Hat 30010003
            Check("2D Shop Info & Buy (102)", shopInfo.ERR == 0 && shopBuy.API?.GET.Length == 1 && shopBuy.API.GET[0].DF == 30010003);

            var gachaInfo = await PostAoAsync<GachaInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Info", ses);
            var gachaLot = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot", ses);
            var gachaItemId = gachaLot.INV_ADD?.RCK?.FirstOrDefault()?.ID ?? 0;
            Check("2D Gacha Info & Lot", gachaInfo.ERR == 0 && gachaLot.API?.LOT.Count == 1 && gachaItemId > 0);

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
            var equipInfo = await PostAoAsync<ResponseDataCommon>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/Info", ses,
                new PartyEquipInfoRequest { DF = 1, CT = 0 });
            Check("2E party/Info, member/Show, equip/Info",
                partyInfo.PTY?.MMB?[0].ROLE?.ROLETYPE == 1 && memShow.API?.CH.DF == 1 && equipInfo.INV is not null);

            var subInfo0 = await PostAoAsync<SubEquipInfoResponse>(
                http, baseUrl, "/aoserver/nat/api/home/party/equip/sub/Info", ses,
                new PartyEquipSubInfoRequest { DF = 1 });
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

            // 2F. Albus Area 1: Ch1 Unlock, Gather RNG (Unbuffed vs Powder Buffed), Multi-Enemy Wave RNG & Chest Drops
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "smoke1", DF = 1 });
            var field1 = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var qst1 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/quest2/Summary", ses);
            var ch1Quest = qst1.API?.LIST.FirstOrDefault(q => q.DF == 100001001);
            var ch2Quest = qst1.API?.LIST.FirstOrDefault(q => q.DF == 100002001);
            Check("2F Area 1 enter clears Ch1 (STT=4) & unlocks Ch2 (STT=2)",
                (field1.API?.SPT.Length ?? 0) > 10 && ch1Quest?.STT == 4 && ch2Quest?.STT == 2);

            var unbuffedQualities = new List<int>();
            var unbuffedCountsValid = true;
            var sptList = field1.API!.SPT;
            for (var i = 0; i < Math.Min(8, sptList.Length); i++)
            {
                var pick = await PostAoAsync<SpotPickResponse>(
                    http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", ses,
                    new SpotPickRequest { PP = sptList[i].NO, US = 0 });
                var cnt = pick.INV_ADD?.RCK?.Count ?? 0;
                if (cnt < 1 || cnt > 3) unbuffedCountsValid = false;
                foreach (var it in pick.INV_ADD?.RCK ?? []) unbuffedQualities.Add(it.QTY);
            }
            Check("2F Area 1 unbuffed SpotPick (8 spots): 1..3 items, low quality 10..34",
                unbuffedCountsValid && unbuffedQualities.Count >= 8 && unbuffedQualities.All(q => q is >= 10 and <= 34),
                $"picks={unbuffedQualities.Count}, minQ={unbuffedQualities.Min()}, maxQ={unbuffedQualities.Max()}");

            var sprinkle = await PostAoAsync<ItemSprinkleResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/item/Sprinkle", ses,
                new FieldItemUseRequest { USE = [new FieldItemUseEntry { ID = powderItemId }] });
            Check("2F item/Sprinkle Fairy Powder EXPR active", !string.IsNullOrEmpty(sprinkle.API?.EXPR));

            var buffedQualities = new List<int>();
            for (var i = 8; i < Math.Min(14, sptList.Length); i++)
            {
                var pick = await PostAoAsync<SpotPickResponse>(
                    http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", ses,
                    new SpotPickRequest { PP = sptList[i].NO, US = 0 });
                foreach (var it in pick.INV_ADD?.RCK ?? []) buffedQualities.Add(it.QTY);
            }
            Check("2F Area 1 Fairy Powder buffed SpotPick (6 spots): quality 40..72",
                buffedQualities.Count >= 6 && buffedQualities.All(q => q is >= 40 and <= 72),
                $"picks={buffedQualities.Count}, minQ={buffedQualities.Min()}, maxQ={buffedQualities.Max()}");

            // Starter enemy spot BT=12001 -> forced solo 1
            var bt12001 = await PostAoAsync<BattleStartResponse>(
                http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses,
                new BattleStartRequest { BT = 12001 });
            Check("2F Area 1 starter BT=12001 forced solo", bt12001.ERR == 0 && bt12001.API?.ENM.Length == 1);

            // Multi-enemy normal Area 1 spot RNG across 15 starts (expect 1..3 enemies and at least one >= 2)
            var multiWaveSpot = field1.API.ENS.FirstOrDefault(e => e.NO == 12002)?.NO
                ?? field1.API.ENS.FirstOrDefault(e => e.NO != 12001)?.NO ?? 12002;
            var waveSizes = new List<int>();
            var dropTiersValid = true;
            BattleStartResponse? sampleMultiStart = null;
            for (var i = 0; i < 15; i++)
            {
                var bt = await PostAoAsync<BattleStartResponse>(
                    http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses,
                    new BattleStartRequest { BT = multiWaveSpot });
                var enm = bt.API?.ENM ?? [];
                waveSizes.Add(enm.Length);
                if (enm.Any(e => e.DR is not (0 or 1 or 3))) dropTiersValid = false;
                if (enm.Length >= 2) sampleMultiStart = bt;
            }
            Check("2F Area 1 multi-enemy wave RNG (1..3, DR in {0,1,3})",
                waveSizes.All(w => w is >= 1 and <= 3) && waveSizes.Any(w => w >= 2) && dropTiersValid,
                $"sizes=[{string.Join(",", waveSizes)}]");

            if (sampleMultiStart is not null)
            {
                var kd = sampleMultiStart.API!.ENM.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray();
                var fin = await PostAoAsync<BattleFinishResponse>(
                    http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest { BT = multiWaveSpot, KD = kd });
                Check("2F Multi-enemy BattleFinish rewards (EXP/AET/DR)",
                    fin.ERR == 0 && fin.API?.EXP > 0 && fin.API.AET > 0 && fin.API.DR.Length == (fin.INV_ADD?.RCK?.Count ?? 0),
                    $"KD={kd.Length}, EXP={fin.API?.EXP}, AET={fin.API?.AET}, DR={fin.API?.DR.Length}");
            }
            else
            {
                Check("2F Multi-enemy BattleFinish rewards (EXP/AET/DR)", false, "No wave >= 2 rolled in 15 tries");
            }

            // 2G. Zero Catch-All audit
            Check("2G Zero [CATCH-ALL] hits across entire SmokeTest", ctx.CatchAllCount == 0, $"CatchAllCount={ctx.CatchAllCount}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(tempDb)) File.Delete(tempDb);
        }
    }

    private static async Task GenerateCheckpointsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        Console.WriteLine($"Generating AO E2E Checkpoints into: {outDir}");

        // 0) 00_fresh_newgame.db: Empty initialized SQLite DB (0 players -> opens CharaCreate + 00_Field_Title)
        var p0 = Path.Combine(outDir, "00_fresh_newgame.db");
        if (File.Exists(p0)) File.Delete(p0);
        _ = new PlayerDatabase(p0);
        SqliteConnection.ClearAllPools();
        Console.WriteLine($"  [OK] 00_fresh_newgame.db ({new FileInfo(p0).Length:N0} B)");

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        // Helper to build player checkpoint #1, #2, #3 cleanly via real server HTTP APIs
        async Task BuildPlayerCheckpointAsync(string fileName, string name, int gen, bool postCh1)
        {
            var dest = Path.Combine(outDir, fileName);
            var (app, _, baseUrl, _) = await StartTestServerAsync(dest);
            try
            {
                var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var create = await PostAoAsync<TitleUserCreateResponse>(
                    http, baseUrl, "/aoserver/nat/api/title/user/Create", anon,
                    new CreateUserRequest { GUID = "0c64939c8d5f4ff29f6ff3e46500fc77", PLAT = 2, CV = 31503 });
                var ses = new SessionData { ID = (int)create.API!.USER.ID, CNT = 2, CV = 31503 };

                await PostAoAsync<SalonChooseResponse>(
                    http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = name, GEN = gen, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                    });

                if (!postCh1)
                {
                    await PostAoAsync<TutorialFinishResponse>(http, baseUrl, "/aoserver/nat/api/com/tuto/Finish", ses, new TutorialFinishRequest { DF = 1 });
                }
                else
                {
                    foreach (var df in Ch1TutorialDfs)
                    {
                        await PostAoAsync<TutorialFinishResponse>(http, baseUrl, "/aoserver/nat/api/com/tuto/Finish", ses, new TutorialFinishRequest { DF = df });
                    }
                    // Craft 1 Healing Salve & 2x 妖精の粉, buy Academy Wizard Hat, draw 1 Gacha, enter Area 1, stamp Gate 1
                    await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
                    await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10510001 });
                    await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10510001 });
                    await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 102, SELLID = 102 });
                    await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot", ses);
                    await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "chk1", DF = 1 });
                    await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/gate/Stamp", ses, new GateRequest { GT = 1 });
                    await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
                }
            }
            finally
            {
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
            }
            Console.WriteLine($"  [OK] {fileName} ({new FileInfo(dest).Length:N0} B)");
        }

        await BuildPlayerCheckpointAsync("01_field_tutorial_area99.db", "ムース", gen: 1, postCh1: false);
        await BuildPlayerCheckpointAsync("02_post_ch1_albus.db", "ムース", gen: 1, postCh1: true);
        await BuildPlayerCheckpointAsync("03_female_newgame.db", "アトリエ", gen: 2, postCh1: false);
    }
}
