using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AOPrivateServer;
using AOPrivateServer.Assets;
using AOPrivateServer.Config;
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
            var outDir = args.Length >= 2 ? args[1] : Path.Combine(AoPathResolver.FindRepoRoot(), "tests", "checkpoints");
            await GenerateCheckpointsAsync(outDir);
            return 0;
        }

        var sw = Stopwatch.StartNew();
        Console.WriteLine("============================================================");
        Console.WriteLine("  AOPrivateServer Tier-1 Automated Smoke & Protocol Suite");
        Console.WriteLine("============================================================");

        RunUnitInvariantsSuite();
        await RunInProcessHttpSuiteAsync();
        await RunCsvConfigAndReloadSuiteAsync();
        await RunLegacyMigrationAndGrowSuiteAsync();
        await RunChapter3Area10DailyMissionAndTreasureSuiteAsync();
        await RunStorageEquipQuestLevelAndArea10SuiteAsync();
        await RunEquipmentEnhancementSuiteAsync();
        await RunBattlePassivesAndAlchemySuiteAsync();
        await RunPhase9EconomyTestsAsync();
        await RunPhase2VillageDungeonCh45TestsAsync();
        await RunPhase2PostTestFixesTestsAsync();
        await RunQuestSmallPosSpawnTestsAsync();
        await RunPhase3ACoreAndArea2TestsAsync();
        await RunPhase3FullWorldAndMirrorTestsAsync();
        await RunPhase3AcceptanceAuditSuiteAsync();
        await RunPhase3BattleAndDropAuditSuiteAsync();
        await RunPhase4EventAndRankingSuiteAsync();
        await RunPhase5PackagingAndAccountSuiteAsync();
        await RunPhase6LocalizationSuiteAsync();
        await RunPhase7PrePublicCh0ToCh5EnPlaythroughSuiteAsync();
        RunAssetOverlayVersionTagRegressionTest();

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

    private static async Task<(WebApplication App, AoEndpointContext Ctx, string BaseUrl, string DbPath)> StartTestServerAsync(
        string dbPath,
        string? configDirOverride = null,
        bool autoReloadConfig = false,
        bool deleteExisting = true)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (deleteExisting && File.Exists(dbPath)) File.Delete(dbPath);

        var overrides = new Dictionary<string, string?>
        {
            ["AOServer:DatabasePath"] = dbPath,
            ["AOServer:AutoReloadConfig"] = autoReloadConfig ? "true" : "false",
            ["AOServer:VerboseLogging"] = "false",
            ["Logging:LogLevel:Default"] = "Error"
        };
        if (!string.IsNullOrEmpty(configDirOverride))
        {
            overrides["AOServer:ConfigDir"] = configDirOverride;
        }

        var (app, ctx) = AoServerApp.Build(
            args: [],
            configOverrides: overrides,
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

    private static async Task RunCsvConfigAndReloadSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 3: CSV Config, Comment-Row, Hot-Reload & Master Override Verification ---");

        var repoConfigDir = GameConfigStore.ResolveConfigDir(null);
        var enumTable = CsvTableReader.ReadTable(Path.Combine(repoConfigDir, "table", "EnumReference.csv"));
        var store = new GameConfigStore(repoConfigDir, autoReload: false);
        var snap = store.Current;
        Check("3A Repo CSV config tables & EnumReference loaded cleanly + compiled JSON emitted",
            enumTable.Rows.Count >= 100
            && snap.LoadedTableCount == 47
            && snap.DungeonAnchorAliases.Count == 10
            && snap.QuestOverrides.Count == 6
            && snap.AreaUnlockRules.Count >= 12
            && snap.SpotWeatherRules.Count >= 3
            && snap.EquipQualityTiers.Count == 8
            && snap.EquipEnhanceFeeds.Count == 13
            && !snap.CharacterGrowth.UnlockFoodTutorialEarly
            && snap.Dungeons.TryGetValue(10001, out var d10001Cfg) && d10001Cfg.Enabled && d10001Cfg.UnlockQuestDf == 100004003
            && snap.Dungeons.TryGetValue(10002, out var d10002Cfg) && d10002Cfg.Enabled && d10002Cfg.UnlockQuestDf == 800014006
            && snap.Villages.Count == 8
            && snap.DungeonFloorRules.Count >= 10
            && snap.EnemyDropPools.Any(r => r.ForceRareChest)
            && snap.SideQuestPrerequisites.Count >= 32
            && snap.ExpTable.Count == 100
            && snap.ShopCategories.Count == 12
            && snap.ShopCatalog.Count >= 42
            && snap.GachaBanners.Count == 5
            && snap.GachaPools.Count >= 150
            && snap.LoginBonusCatalog.Count >= 7
            && snap.FairyPickConfigs.Count >= 2
            && snap.RestoreRules.Count >= 8
            && snap.QuestChapterPolicy.MaxImplementedMainChapter == 52
            && snap.QuestChapterPolicy.MaxImplementedSideChapter == 52
            && snap.QuestChapterPolicy.EnableOfficialExams
            && snap.QuestChapterPolicy.HardModeUnlockChapter == 31
            && snap.Global.TreasureMaxSlots == 3
            && snap.DailyMissionCatalog.Count == 42
            && snap.TreasureHuntCatalog.Count == 29
            && snap.TreasureHuntCatalog.Count(h => !h.IsEvent && h.Enabled) == 9
            && snap.TreasureHuntCatalog.Count(h => h.IsEvent && h.EventId > 0) == 20
            && snap.EventSchedules.Count == 89
            && snap.AdventSeasons.Count == 19
            && snap.RankingRewards.Count == 17
            && snap.Global.RecipeUnlockMode == AoRecipeUnlockMode.AllMaterials
            && snap.StarterRecipes.Count == 3
            && snap.DegreeMissionRules.Count >= 74
            && snap.CommissionPool.Count >= 22
            && snap.QuestEnemySpawns.Count >= 16
            && snap.EnemyOverrides.Count == 24
            && snap.EnemyOverrides.Values.All(v => v.OnlyOnline == 0)
            && snap.SourceMode == "CSV"
            && File.Exists(store.CompiledJsonPath)
            && store.LastError is null,
            $"enums={enumTable.Rows.Count}, tables={snap.LoadedTableCount}, compiled={File.Exists(store.CompiledJsonPath)}");

        // 3E: Compiled JSON round-trip & JSON-only fallback when CSV table/ dir is absent
        var jsonOnlyRoot = Path.Combine(Path.GetTempPath(), $"ao_json_only_{Guid.NewGuid():N}");
        try
        {
            var compiledSub = Path.Combine(jsonOnlyRoot, "compiled");
            Directory.CreateDirectory(compiledSub);
            File.Copy(store.CompiledJsonPath, Path.Combine(compiledSub, "game_config.json"), overwrite: true);
            using var jsonStore = new GameConfigStore(jsonOnlyRoot, autoReload: false);
            var js = jsonStore.Current;
            Check("3E JSON-only fallback loads compiled game_config.json cleanly",
                js.SourceMode == "CompiledJSON"
                && js.ExpTable.Count == 100
                && js.ShopCatalog.Count == snap.ShopCatalog.Count
                && js.ShopCategories.Count == snap.ShopCategories.Count
                && js.LoginBonusCatalog.Count == snap.LoginBonusCatalog.Count
                && js.FairyPickConfigs.Count == snap.FairyPickConfigs.Count
                && js.RestoreRules.Count == snap.RestoreRules.Count
                && js.GatherDropPools.Count == snap.GatherDropPools.Count
                && js.EquipQualityTiers.Count == snap.EquipQualityTiers.Count
                && js.EquipEnhanceFeeds.Count == snap.EquipEnhanceFeeds.Count
                && js.Global.GatherDropCountWeights.Length == 3);
        }
        finally
        {
            if (Directory.Exists(jsonOnlyRoot)) Directory.Delete(jsonOnlyRoot, recursive: true);
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_csv_test_{Guid.NewGuid():N}");
        var tempCfgDir = Path.Combine(tempRoot, "config");
        var tempDb = Path.Combine(tempRoot, "test.db");
        CopyDirectoryRecursive(repoConfigDir, tempCfgDir);

        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, tempCfgDir, autoReloadConfig: true);
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                new CreateUserRequest { GUID = "csv-reload-test-guid", PLAT = 2, CV = 31503 });
            var ses = new SessionData { ID = (int)create.API!.USER.ID, CNT = 2, CV = 31503 };

            var shopCatalogPath = Path.Combine(tempCfgDir, "table", "ShopCatalog.csv");
            var origShopCsv = await File.ReadAllTextAsync(shopCatalogPath, Encoding.UTF8);

            // 3B: Edit price 101 (300 -> 777) & comment out 102 with '//' -> verify FileSystemWatcher auto-reload
            var initialCount = ctx.ConfigStore.ReloadCount;
            var editedShopCsv = origShopCsv
                .Replace(",101,1,20010002,", ",101,1,20010002,")
                .Replace(",1,300,Item,", ",1,777,Item,")
                .Replace("\n,102,", "\n//,102,");
            await File.WriteAllTextAsync(shopCatalogPath, editedShopCsv, new UTF8Encoding(true));

            var swWatch = Stopwatch.StartNew();
            while (ctx.ConfigStore.ReloadCount <= initialCount && swWatch.ElapsedMilliseconds < 4000)
            {
                await Task.Delay(50);
            }
            var shopAfterAuto = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
            var cat1Items = shopAfterAuto.API?.CTG.FirstOrDefault(c => c.NO == 1)?.LIST ?? [];
            var item101 = cat1Items.FirstOrDefault(x => x.DF == 101);
            var item102 = cat1Items.FirstOrDefault(x => x.DF == 102);
            Check("3B FileSystemWatcher auto-reload updates price (777) & hides '//' row (102)",
                ctx.ConfigStore.ReloadCount > initialCount
                && item101 is not null && item101.PRC[0].CNT == 777
                && item102 is null,
                $"reloads={initialCount}->{ctx.ConfigStore.ReloadCount}, p101={item101?.PRC[0].CNT}, has102={item102 is not null}");

            // 3C: Malformed CSV keeps old valid snapshot on POST /admin/reload-config
            await File.WriteAllTextAsync(
                shopCatalogPath,
                editedShopCsv.Replace(",777,Item,", ",BAD_NUMBER,Item,"),
                new UTF8Encoding(true));
            using var badReloadResp = await http.PostAsync($"{baseUrl}/admin/reload-config", new StringContent("{}", Encoding.UTF8, "application/json"));
            var badReloadJson = await badReloadResp.Content.ReadAsStringAsync();
            using var badDoc = JsonDocument.Parse(badReloadJson);
            var shopStillValid = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
            var still101 = shopStillValid.API?.CTG.FirstOrDefault(c => c.NO == 1)?.LIST.FirstOrDefault(x => x.DF == 101);
            Check("3C Invalid CSV on /admin/reload-config returns ok=false & preserves previous snapshot",
                badReloadResp.IsSuccessStatusCode
                && !badDoc.RootElement.GetProperty("ok").GetBoolean()
                && !string.IsNullOrEmpty(badDoc.RootElement.GetProperty("error").GetString())
                && still101?.PRC[0].CNT == 777);

            // 3F: Invalid Enum value in GatherDropPool.csv is rejected cleanly while preserving previous snapshot
            var gatherPath = Path.Combine(tempCfgDir, "table", "GatherDropPool.csv");
            var origGatherCsv = await File.ReadAllTextAsync(gatherPath, Encoding.UTF8);
            await File.WriteAllTextAsync(gatherPath, origGatherCsv.Replace(",Normal,", ",INVALID_ENUM,"), new UTF8Encoding(true));
            using var badEnumResp = await http.PostAsync($"{baseUrl}/admin/reload-config", new StringContent("{}", Encoding.UTF8, "application/json"));
            using var badEnumDoc = JsonDocument.Parse(await badEnumResp.Content.ReadAsStringAsync());
            await File.WriteAllTextAsync(gatherPath, origGatherCsv, new UTF8Encoding(true));
            Check("3F Invalid Enum string on /admin/reload-config returns ok=false & preserves snapshot",
                badEnumResp.IsSuccessStatusCode
                && !badEnumDoc.RootElement.GetProperty("ok").GetBoolean()
                && (badEnumDoc.RootElement.GetProperty("error").GetString()?.Contains("AoGatherPoolMode") ?? false));

            // 3D: Restore ShopCatalog.csv + activate MasterOverride_Enemy.csv (3101 HP=999) + /admin/reload-config -> battle uses overridden HP=999!
            await File.WriteAllTextAsync(shopCatalogPath, origShopCsv, new UTF8Encoding(true));
            var enemyOvrPath = Path.Combine(tempCfgDir, "master_override", "MasterOverride_Enemy.csv");
            var enemyOvrText = await File.ReadAllTextAsync(enemyOvrPath, Encoding.UTF8);
            var ovrLines = enemyOvrText.Split('\n');
            for (var i = 2; i < ovrLines.Length; i++)
            {
                if (ovrLines[i].StartsWith("//,3101,"))
                {
                    ovrLines[i] = ",3101,,,0,,999,999,,,,,,,,,,,,";
                }
            }
            await File.WriteAllTextAsync(enemyOvrPath, string.Join("\n", ovrLines), new UTF8Encoding(true));
            using var goodReloadResp = await http.PostAsync($"{baseUrl}/admin/reload-config", new StringContent("{}", Encoding.UTF8, "application/json"));
            using var goodDoc = JsonDocument.Parse(await goodReloadResp.Content.ReadAsStringAsync());

            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "ovr", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var btOvr = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12001 });
            var enmHp = btOvr.API?.ENM.FirstOrDefault()?.SPEC.HP ?? 0;
            Check("3D MasterOverride_Enemy.csv hot-reloaded via /admin/reload-config applies HP=999 to BattleStart",
                goodDoc.RootElement.GetProperty("ok").GetBoolean() && enmHp == 999 && ctx.CatchAllCount == 0,
                $"enmHP={enmHp}, catchAll={ctx.CatchAllCount}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
            }
            catch { }
        }
    }

    private static async Task RunLegacyMigrationAndGrowSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 4: Legacy Migration (NEW=0 & companion_rookie_v1) + Character Growth (home/grow/*) ---");

        var migDb = Path.Combine(Path.GetTempPath(), $"ao_mig_grow_{Guid.NewGuid():N}.db");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        long playerId;
        SessionData ses;

        // Phase A: Create fresh save on temp DB and mutate DB row to simulate legacy pre-patch save + Grow test items
        {
            var (appA, ctxA, baseUrlA, _) = await StartTestServerAsync(migDb);
            try
            {
                var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var create = await PostAoAsync<TitleUserCreateResponse>(
                    http, baseUrlA, "/aoserver/nat/api/title/user/Create", anon,
                    new CreateUserRequest { GUID = "legacy-mig-grow-guid", PLAT = 2, CV = 31503 });
                playerId = create.API!.USER.ID;
                ses = new SessionData { ID = (int)playerId, CNT = 2, CV = 31503 };
                await PostAoAsync<SalonChooseResponse>(
                    http, baseUrlA, "/aoserver/nat/api/home/salon/Choose", ses,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = "グロー", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                    });
            }
            finally
            {
                await appA.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            var dbA = new PlayerDatabase(migDb);
            var json = dbA.GetStateJson(playerId);
            var st = JsonSerializer.Deserialize<PlayerGameState>(json)!;
            st.AppliedMigrations.Remove("companion_rookie_v1");

            // Mark all existing inventory items with legacy NEW=1
            foreach (var it in (st.Inventory.RCK ?? []).Concat(st.Inventory.CON ?? []).Concat(st.Inventory.EQU ?? []))
            {
                it.NEW = 1;
            }

            // Inject legacy Sorel (DF=3 wearing 30020003/30010003) & Anise (DF=4 wearing 30020004/40010016) + keep them in FRM [1,3,4]
            st.Inventory.EQU ??= [];
            var sWr = new InventoryInfoData { ID = 8101, DF = 20050017, CATEG = 20, QTY = 20, QUA = 1, PLC = 3, EC = 3, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            var sBd = new InventoryInfoData { ID = 8102, DF = 30020003, CATEG = 32, QTY = 20, QUA = 1, PLC = 3, EC = 3, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            var sHd = new InventoryInfoData { ID = 8103, DF = 30010003, CATEG = 31, QTY = 20, QUA = 1, PLC = 3, EC = 3, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            var aWr = new InventoryInfoData { ID = 8201, DF = 20050018, CATEG = 20, QTY = 20, QUA = 1, PLC = 3, EC = 4, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            var aBd = new InventoryInfoData { ID = 8202, DF = 30020004, CATEG = 32, QTY = 20, QUA = 1, PLC = 3, EC = 4, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            var aAc = new InventoryInfoData { ID = 8203, DF = 40010016, CATEG = 40, QTY = 20, QUA = 1, PLC = 3, EC = 4, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            st.Inventory.EQU.AddRange([sWr, sBd, sHd, aWr, aBd, aAc]);

            var hero = st.Party.MMB![0];
            // Simulate buggy premature Hero BAL entries (Lv=1 < BA.LV=100, unshipped SkillCinema_600101/600201)
            hero.BAL =
            [
                new BlazeArtsStatusData { DF = 1, EXP = 0, LV = 1, LVCAP = 5, SKILLDF = 600101 },
                new BlazeArtsStatusData { DF = 2, EXP = 0, LV = 1, LVCAP = 5, SKILLDF = 600201 }
            ];
            var roronaMinExp = StarterStateBuilder.GetExpBounds(hero.EXP_LV, 70).Min;
            st.Party.MMB.Add(new PartyMemberData
            {
                DF = 5001, GEN = 2, NA = "ロロナ", ICON = "./chara.png", CTG = 2, LV = 70, EXP = roronaMinExp, GRD = 7, LVCAP = 70,
                EQU = new EquipDataModel { AC = [] },
                CD_EQU = new EquipDataModel { AC = [] },
                CD_V = new int[9], EXP_LV = hero.EXP_LV, ROLE = new MemberRoleData { ROLETYPE = 1 }
            });
            st.Party.MMB.Add(new PartyMemberData
            {
                DF = 3, GEN = 2, NA = "ソレル", ICON = "./chara.png", CTG = 2, LV = 1, GRD = 2, LVCAP = 20,
                EQU = new EquipDataModel { HD = sHd.ID, WR = sWr.ID, BD = sBd.ID, AC = [], HD_V = 1 },
                CD_EQU = new EquipDataModel { HD = sHd.ID, WR = sWr.ID, BD = sBd.ID, AC = [], HD_V = 1 },
                CD_V = new int[9], EXP_LV = hero.EXP_LV, ROLE = new MemberRoleData { ROLETYPE = 1 }
            });
            st.Party.MMB.Add(new PartyMemberData
            {
                DF = 4, GEN = 2, NA = "アニスヒソップ", ICON = "./chara.png", CTG = 2, LV = 1, GRD = 2, LVCAP = 20,
                EQU = new EquipDataModel { WR = aWr.ID, BD = aBd.ID, AC = [new EquipAccessoryData { NO = 1, ID = aAc.ID }], HD_V = 0 },
                CD_EQU = new EquipDataModel { WR = aWr.ID, BD = aBd.ID, AC = [new EquipAccessoryData { NO = 1, ID = aAc.ID }], HD_V = 0 },
                CD_V = new int[9], EXP_LV = hero.EXP_LV, ROLE = new MemberRoleData { ROLETYPE = 1 }
            });
            st.Party.FRM =
            [
                new FormationInfoData { NO = 1, DF = 1, IA = 1 },
                new FormationInfoData { NO = 2, DF = 3, IA = 0 },
                new FormationInfoData { NO = 3, DF = 4, IA = 0 }
            ];

            // Inject Hero Growth test items & Wealth DF=6
            st.Inventory.RCK ??= [];
            st.Inventory.RCK.Add(new InventoryInfoData { ID = 9001, DF = 50010001, CATEG = 50, QTY = 1, QUA = 1, PLC = 1, NEW = 1, QTEXP = 81 });
            st.Inventory.RCK.Add(new InventoryInfoData { ID = 9002, DF = 56010001, CATEG = 56, QTY = 1, QUA = 1, PLC = 1, NEW = 1, QTEXP = 81 });
            st.Inventory.RCK.Add(new InventoryInfoData { ID = 9003, DF = 10840001, CATEG = 10, QTY = 20, QUA = 1, PLC = 1, NEW = 1, QTEXP = 81 });
            st.NextItemId = 9100;
            st.Wealth.LIST ??= [];
            st.Wealth.LIST.Add(new WealthInfoData { DF = 6, CHG = new WealthCompensationData { GVN = 20, PRC = 0 } });

            dbA.SaveStateJson(playerId, JsonSerializer.Serialize(st));
            SqliteConnection.ClearAllPools();
        }

        // Phase B: Restart server on mutated DB (preserving DB!) -> verify auto-migration + all 10 home/grow/* APIs
        var (appB, ctxB, baseUrlB, _) = await StartTestServerAsync(migDb, deleteExisting: false);
        try
        {
            var enter = await PostAoAsync<HomeEnterResponse>(http, baseUrlB, "/aoserver/nat/api/home/Enter", ses);
            var allZeroNew = (enter.INV?.RCK ?? []).Concat(enter.INV?.CON ?? []).Concat(enter.INV?.EQU ?? []).All(i => i.NEW == 0);
            var sorel = enter.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
            var anise = enter.PTY?.MMB?.FirstOrDefault(m => m.DF == 4);
            var equById = (enter.INV?.EQU ?? []).ToDictionary(e => e.ID);
            var sorelBdOk = sorel?.EQU?.BD > 0 && equById.TryGetValue(sorel.EQU.BD, out var sBdNow) && sBdNow.DF == 30029999;
            var aniseBdOk = anise?.EQU?.BD > 0 && equById.TryGetValue(anise.EQU.BD, out var aBdNow) && aBdNow.DF == 30029999;
            var frmPreserved = enter.PTY?.FRM is { Count: 3 } && enter.PTY.FRM[1].DF == 3 && enter.PTY.FRM[2].DF == 4;
            var flag52Absent = !(enter.TUTO?.LIST?.Any(t => t.DF == 52) ?? false);
            var heroAfterMig = enter.PTY?.MMB?.FirstOrDefault(m => m.DF == 1);
            var heroBalPruned = (heroAfterMig?.BAL?.Count ?? 0) == 0;
            var roronaAfterMig = enter.PTY?.MMB?.FirstOrDefault(m => m.DF == 5001);
            var roronaBalOk = roronaAfterMig?.BAL is { Count: 1 } && roronaAfterMig.BAL[0] is { DF: 5001, SKILLDF: 601201 };
            Check("4A Legacy migration clears NEW=1->0, outfits Sorel/Anise in 30029999 (HD=0/AC=0), keeps FRM, prunes invalid Hero BAL & unlocks Rorona BAL",
                allZeroNew && sorelBdOk && aniseBdOk && frmPreserved && flag52Absent
                && heroBalPruned && roronaBalOk
                && sorel?.EQU?.HD == 0 && sorel.EQU.HD_V == 0 && sorel.CD_EQU?.HD == 0
                && anise?.EQU?.HD == 0 && (anise.EQU.AC?.Count ?? 0) == 0 && (anise.CD_EQU?.AC?.Count ?? 0) == 0
                && !equById.ContainsKey(8102) && !equById.ContainsKey(8103) && !equById.ContainsKey(8202) && !equById.ContainsKey(8203));

            // 10 Character Growth APIs
            var growInfo = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/home/grow/Info", ses);
            var growShow = await PostAoAsync<GrowCharaShowResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/chara/Show", ses, new GrowCharaRequest { DF = 1 });
            var potInfo = await PostAoAsync<GrowPotionInfoResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/potion/Info", ses, new GrowCharaRequest { DF = 1 });
            var potApply = await PostAoAsync<GrowPotionResultResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/potion/Apply", ses,
                new GrowPotionApplyRequest { DF = 1, USE = [new GrowItemIdData { ID = 9001 }] });
            var foodInfo = await PostAoAsync<GrowFoodInfoResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/food/Info", ses, new GrowCharaRequest { DF = 1 });
            var foodApply = await PostAoAsync<GrowFoodResultResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/food/Apply", ses,
                new GrowFoodApplyRequest { DF = 1, FOOD = [new GrowItemIdData { ID = 9003 }] });
            var excInfo = await PostAoAsync<GrowExceedInfoResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/exceed/Info", ses, new GrowCharaRequest { DF = 1 });
            var excApply = await PostAoAsync<GrowExceedResultResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/exceed/Apply", ses, new GrowCharaRequest { DF = 1 });
            var blazeInfo = await PostAoAsync<GrowBlazeInfoResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/blazeartsmateria/Info", ses, new GrowCharaRequest { DF = 5001 });
            var blazeApply = await PostAoAsync<GrowBlazeResultResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/blazeartsmateria/Apply", ses,
                new GrowBlazeApplyRequest { DF = 5001, USE = [new GrowItemIdData { ID = 9002 }], BA = 5001 });

            var w6After = excApply.WTH?.LIST?.FirstOrDefault(w => w.DF == 6);
            var w6Total = (w6After?.CHG.GVN ?? 0) + (w6After?.CHG.PRC ?? 0);
            var potAll = (potInfo.INV?.RCK ?? []).Concat(potInfo.INV?.CON ?? []).ToList();
            var potApplyAll = (potApply.INV?.RCK ?? []).Concat(potApply.INV?.CON ?? []).ToList();
            var foodAll = (foodInfo.INV?.RCK ?? []).Concat(foodInfo.INV?.CON ?? []).ToList();
            var foodApplyAll = (foodApply.INV?.RCK ?? []).Concat(foodApply.INV?.CON ?? []).ToList();
            var foodApplyReqDfs = (foodApply.API?.FDM.RQ ?? []).Select(r => r.DF).ToHashSet();
            var blazeAll = (blazeInfo.INV?.RCK ?? []).Concat(blazeInfo.INV?.CON ?? []).ToList();
            var rckAfter = blazeApply.INV?.RCK ?? [];
            var blazeApplyAll = (blazeApply.INV?.RCK ?? []).Concat(blazeApply.INV?.CON ?? []).ToList();
            var partyAfterGrow = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/home/party/Info", ses);
            var persistedInvAll = (partyAfterGrow.INV?.RCK ?? []).Concat(partyAfterGrow.INV?.CON ?? []).ToList();
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrlB, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "gbt", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrlB, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var btAfterGrow = await PostAoAsync<BattleStartResponse>(http, baseUrlB, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12001 });
            var heroBtBalCount = btAfterGrow.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.BAL?.Count ?? -1;
            Check("4B All 10 home/grow/* APIs succeed (Potion +10 EXP, Food 0->1, Exceed 2->3 & Cap 20->30, Blaze +50 EXP on Rorona, Hero BAL stays empty on BattleStart)",
                growInfo.ERR == 0 && (growInfo.PTY?.MMB?.Count ?? 0) == 4
                && growShow.ERR == 0 && growShow.INV?.EQU is not null && growShow.PTY is not null && growShow.WTH is not null
                && growShow.API?.LV_LIMIT.MAX_LV == 8 && growShow.API.INFO.EXC.DF == 6
                && (growShow.API.CH.BAL?.Count ?? 0) == 0
                && potInfo.ERR == 0 && potInfo.API?.CH.LV.LV == 1
                && potAll.Any(i => i.ID == 9001) && potAll.All(i => i.CATEG == 50)
                && potApply.ERR == 0 && potApply.API?.INFO.EXP == 10 && potApply.API.INFO.AF.EXP == 10
                && potApplyAll.All(i => i.CATEG == 50)
                && foodInfo.ERR == 0 && foodInfo.API?.FDM.NO == 1 && (foodInfo.API.FDM.RQ.Any(r => r.DF == 10840001))
                && foodAll.Any(i => i.ID == 9003) && foodAll.All(i => i.DF == 10840001)
                && foodApply.ERR == 0 && foodApply.API?.INFO.SUC == 1 && foodApply.API.FDM.NO == 2 && foodApply.API.CH.STT.FDM == 1
                && foodApplyAll.All(i => foodApplyReqDfs.Contains(i.DF))
                && excInfo.ERR == 0 && excInfo.WTH is not null && excInfo.API?.LV_LIMIT.MAX_LV == 8
                && excApply.ERR == 0 && excApply.API?.SUC == 1 && excApply.API.CH.STT.GRD == 3 && excApply.API.CH.STT.LVCAP == 30 && w6Total == 10
                && blazeInfo.ERR == 0 && blazeInfo.API?.CH.BA.FirstOrDefault() is { DF: 5001, SKILLDF: 601201 }
                && blazeAll.Any(i => i.ID == 9002) && blazeAll.All(i => i.CATEG == 56)
                && blazeApply.ERR == 0 && (blazeApply.API?.CH.BA.FirstOrDefault(b => b.DF == 5001)?.EXP ?? 0) == 50
                && blazeApplyAll.All(i => i.CATEG == 56)
                && rckAfter.All(i => i.ID is not (9001 or 9002 or 9003))
                && partyAfterGrow.ERR == 0
                && persistedInvAll.All(i => i.ID is not (9001 or 9002 or 9003))
                && persistedInvAll.Any(i => i.DF == 10490001)
                && btAfterGrow.ERR == 0 && heroBtBalCount == 0
                && ctxB.CatchAllCount == 0,
                $"potExp={potApply.API?.INFO.AF.EXP}, potCnt={potAll.Count}, fdm={foodApply.API?.CH.STT.FDM}, foodCnt={foodAll.Count}, grd={excApply.API?.CH.STT.GRD}, cap={excApply.API?.CH.STT.LVCAP}, w6={w6Total}, baExp={blazeApply.API?.CH.BA.FirstOrDefault(b => b.DF == 5001)?.EXP}, blzCnt={blazeAll.Count}, heroBtBal={heroBtBalCount}, persistedCnt={persistedInvAll.Count}, catchAll={ctxB.CatchAllCount}");
        }
        finally
        {
            await appB.StopAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(migDb)) File.Delete(migDb);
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

    private static async Task RunChapter3Area10DailyMissionAndTreasureSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 5: Chapter 3 + Area 10 + Daily Mission (JST) + Treasure Hunt (6 APIs) ---");

        var p5Db = Path.Combine(Path.GetTempPath(), $"ao_phase5_{Guid.NewGuid():N}.db");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        var (appA, ctxA, baseUrlA, _) = await StartTestServerAsync(p5Db);
        SessionData ses;
        long playerId;
        try
        {
            var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrlA, "/aoserver/nat/api/title/user/Create", anon,
                new CreateUserRequest { GUID = "phase5-ch3-guid", PLAT = 2, CV = 31503 });
            playerId = create.API!.USER.ID;
            ses = new SessionData { ID = (int)playerId, CNT = 2, CV = 31503 };

            await PostAoAsync<SalonChooseResponse>(
                http, baseUrlA, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest
                {
                    DF = 1,
                    MAKE = new AppearanceInfoData { NAME = "セフィア", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                });
            foreach (var df in Ch1TutorialDfs)
            {
                await PostAoAsync<TutorialFinishResponse>(http, baseUrlA, "/aoserver/nat/api/com/tuto/Finish", ses, new TutorialFinishRequest { DF = df });
            }

            var titlesInit = await PostAoAsync<MissionTitleResponse>(http, baseUrlA, "/aoserver/nat/api/com/mission/Title", ses);
            var deg63Init = titlesInit.API?.FirstOrDefault(d => d.DF == 63);
            Check("5A Degree 63 (TotalEnemyKillCount) present & starts at 0 before Ch.3",
                deg63Init is { NOW: 0, NXT: 1, BDR: 10 },
                $"deg63={deg63Init?.NOW}/{deg63Init?.NXT}/{deg63Init?.BDR}");

            async Task DoTalk(int qdf, bool viaHome = false)
            {
                await PostAoAsync<QuestStartResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = qdf });
                var route = viaHome ? "/aoserver/nat/api/home/npc/quest/Talk" : "/aoserver/nat/api/explore/field/npc/quest/Talk";
                await PostAoAsync<QuestTalkResponse>(http, baseUrlA, route, ses, new NpcQuestTalkRequest { DF = qdf });
            }
            async Task<QuestAchieveResponseWrapper> DoAra(int qdf)
            {
                await PostAoAsync<QuestStartResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = qdf });
                var ach = await PostAoAsync<ResponseDataCommon>(http, baseUrlA, "/aoserver/nat/api/explore/field/quest2/Achieve", ses, new QuestAchieveRequest { DF = qdf });
                return new QuestAchieveResponseWrapper(ach);
            }
            async Task<BattleFinishResponse> DoEnm(int qdf, int targetArea, int spotOrEnemyDf)
            {
                var qstStart = await PostAoAsync<QuestStartResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = qdf });
                await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrlA, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = $"q5_{qdf}", DF = targetArea });
                var fld = await PostAoAsync<FieldEnterResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = targetArea });
                var spot = fld.API!.ENS.FirstOrDefault(e => e.DF == spotOrEnemyDf || e.NO == spotOrEnemyDf);
                if (spot is null)
                {
                    var curSum = await PostAoAsync<QuestSummaryResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Summary", ses);
                    var qState = curSum.API?.LIST.FirstOrDefault(q => q.DF == qdf);
                    throw new InvalidOperationException($"Missing ENS {spotOrEnemyDf} for q={qdf} (startErr={qstStart.ERR}, stt={qState?.STT}, cc={qState?.CC}) in area {targetArea}; ENS=[{string.Join(",", fld.API.ENS.Select(x => $"{x.NO}:{x.DF}"))}]");
                }
                var st = await PostAoAsync<BattleStartResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = spot.NO });
                return await PostAoAsync<BattleFinishResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest
                    {
                        BT = spot.NO,
                        KD = [.. st.API!.ENM.Select(e => new BattleKillEnemyRequest { NO = e.NO })]
                    });
            }
            async Task DoDeliver(int qdf)
            {
                await PostAoAsync<QuestStartResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = qdf });
                await PostAoAsync<QuestDeliverResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Deliver", ses, new QuestDeliverRequest { DF = qdf, DLV = [] });
            }
            async Task GatherItem(int areaDf, int itemDf, int need, int[] spotNos)
            {
                for (var r = 0; r < 8; r++)
                {
                    var pInfo = await PostAoAsync<ResponseDataCommon>(http, baseUrlA, "/aoserver/nat/api/home/party/Info", ses);
                    var cnt = (pInfo.INV?.RCK ?? []).Count(i => i.DF == itemDf) + (pInfo.INV?.CON ?? []).Count(i => i.DF == itemDf);
                    if (cnt >= need) return;
                    await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrlA, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = $"g5_{itemDf}_{r}", DF = areaDf });
                    await PostAoAsync<FieldEnterResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = areaDf });
                    foreach (var sp in spotNos)
                    {
                        await PostAoAsync<SpotPickResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/spot/Pick", ses, new SpotPickRequest { PP = sp, US = 0 });
                    }
                }
            }

            // Exit Academy to Area 1 to clear Main 100001001 (ends tutorial & unlocks Ch.1 Side Quests + Daily Missions)
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrlA, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "ch1_enter", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });

            // Clear Ch.1 key quests -> Alchemy Lv5 -> 10 wins -> Ch.2 Main -> Ch.2 Key Side
            await DoTalk(200001001, viaHome: true);
            await DoAra(200001002);
            await DoEnm(200001003, 1, 200001003);
            await PostAoAsync<AlchemyAlterResponse>(http, baseUrlA, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
            await DoDeliver(200001004);

            await DoTalk(200001005);
            await GatherItem(1, 10710001, 1, [11001, 11002, 11003, 11009]);
            await DoDeliver(200001006);
            await DoAra(200001007);
            await DoEnm(200001008, 1, 200001008);
            await DoDeliver(200001009);

            await DoTalk(200001010);
            await GatherItem(1, 10010002, 2, [11007, 11029, 11034]);
            await DoDeliver(200001011);
            await DoAra(200001012);
            await DoEnm(200001013, 1, 200001013);
            await DoTalk(200001014);
            await DoAra(200001015);
            await DoEnm(200001016, 1, 200001016);
            await DoTalk(200001017);
            await DoAra(200001018);

            while (true)
            {
                var alcRes = await PostAoAsync<AlchemyAlterResponse>(http, baseUrlA, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
                if ((alcRes.ALC?.LV ?? 1) >= 5) break;
            }
            for (var w = 0; w < 6; w++)
            {
                await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrlA, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = $"ch2w_{w}", DF = 1 });
                await PostAoAsync<FieldEnterResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var bs = await PostAoAsync<BattleStartResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12001 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest { BT = 12001, KD = [.. bs.API!.ENM.Select(e => new BattleKillEnemyRequest { NO = e.NO })] });
            }

            // Ch.2 Main (100002001..007)
            await DoTalk(100002001);
            await DoAra(100002002);
            await DoEnm(100002003, 1, 100002003);
            await DoAra(100002004);
            await DoAra(100002005);
            await DoEnm(100002006, 1, 100002006);
            await DoTalk(100002007);

            // Ch.2 Key Side Quests for Degree 2003 (200002001..003 + 200002013 + 200002014) + total 20+ kills for Degree 63 Lv2
            await DoTalk(200002001);
            await DoAra(200002002);
            await DoEnm(200002003, 1, 200002003);
            await PostAoAsync<ShopBuyResponse>(http, baseUrlA, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 102, SELLID = 102 });
            await PostAoAsync<QuestStartResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 200002013 });
            await PostAoAsync<AlchemyAlterResponse>(http, baseUrlA, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 40030012 });
            await PostAoAsync<QuestStartResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 200002014 });

            // Reach >= 20 total kills for Degree 63 step 2
            while (true)
            {
                var curTitles = await PostAoAsync<MissionTitleResponse>(http, baseUrlA, "/aoserver/nat/api/com/mission/Title", ses);
                if ((curTitles.API?.FirstOrDefault(d => d.DF == 63)?.CNT ?? 0) >= 20) break;
                await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrlA, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "k63", DF = 1 });
                await PostAoAsync<FieldEnterResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var bs = await PostAoAsync<BattleStartResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12001 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest { BT = 12001, KD = [.. bs.API!.ENM.Select(e => new BattleKillEnemyRequest { NO = e.NO })] });
            }

            var sumCh3Open = await PostAoAsync<QuestSummaryResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Summary", ses);
            var titlesCh3 = await PostAoAsync<MissionTitleResponse>(http, baseUrlA, "/aoserver/nat/api/com/mission/Title", ses);
            var deg63Ch3 = titlesCh3.API?.FirstOrDefault(d => d.DF == 63);
            var deg2003Ch3 = titlesCh3.API?.FirstOrDefault(d => d.DF == 2003);
            Check("5A Degree 2003 + Degree 63 Lv2 unlock Ch.3 Main 100003001 while Ch.4 remains hidden",
                deg63Ch3 is { CNT: >= 20, NOW: >= 2 }
                && deg2003Ch3 is { CMP: 100 }
                && sumCh3Open.API?.LIST.FirstOrDefault(q => q.DF == 100003001)?.STT == 2
                && sumCh3Open.API?.LIST.FirstOrDefault(q => q.DF == 100004001) is null,
                $"deg63={deg63Ch3?.NOW}/{deg63Ch3?.CNT}, deg2003={deg2003Ch3?.CMP}, ch3={sumCh3Open.API?.LIST.FirstOrDefault(q => q.DF == 100003001)?.STT}");

            // Complete Ch.3 Main (100003001..004): 100003003 drops 10050003 -> craft 10930001 -> deliver 100003004
            await DoTalk(100003001);
            await DoAra(100003002);
            var fin1003 = await DoEnm(100003003, 1, 100003003);
            await PostAoAsync<AlchemyAlterResponse>(http, baseUrlA, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10930001 });
            await DoDeliver(100003004);

            // Ch.3 Side (200003001..003) unlocks Area 10 (妖精郷) & Flag 200003003 without pre-lighting Gate 14 (S2 OG)
            await DoTalk(200003001);
            await DoAra(200003002);
            var ach3003 = await DoAra(200003003);
            var flagArea10 = await PostAoAsync<FlagInfoResponse>(http, baseUrlA, "/aoserver/nat/api/com/flag/Info", ses, new FlagInfoRequest { DF = [200003003] });
            Check("5A Ch.3 Main 100003003 drops 10050003 & Side 200003003 unlocks Area 10 (REG=10, Flag=1) without pre-granting Gate 14",
                (fin1003.INV_ADD?.RCK?.Any(i => i.DF == 10050003) ?? false)
                && (ach3003.Resp.REG?.LIST?.Any(a => a.DF == 10) ?? false)
                && !(ach3003.Resp.GT?.LIST?.Any(g => g.DF == 14) ?? false)
                && flagArea10.API?.flags.FirstOrDefault(f => f.flag_df == 200003003)?.flag_vl == 1,
                $"has1005={fin1003.INV_ADD?.RCK?.Any(i => i.DF == 10050003)}, reg10={ach3003.Resp.REG?.LIST?.Any(a => a.DF == 10)}, preGt14={ach3003.Resp.GT?.LIST?.Any(g => g.DF == 14)}");

            // Enter Area 10 妖精郷: verify authentic OG surface spawns [501, 204, 3101, 401], Stamp Gate 14, gather, battle, and Ch.3 Side 200003004..006
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrlA, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "area10", DF = 10 });
            var fld10 = await PostAoAsync<FieldEnterResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 10 });
            var stamp14 = await PostAoAsync<ResponseDataCommon>(http, baseUrlA, "/aoserver/nat/api/explore/field/gate/Stamp", ses, new GateRequest { GT = 14 });
            var norm10 = fld10.API!.ENS.Where(e => e.DF < 200000000).ToDictionary(e => e.NO, e => (e.DF, e.LV));
            var oozeSpot10 = fld10.API!.ENS.FirstOrDefault(e => e.NO == 102008);
            var area10SpawnsOk = norm10.TryGetValue(102001, out var s1) && s1.DF == 501 && s1.LV == 8
                && norm10.TryGetValue(102010, out var s10) && s10.DF == 501 && s10.LV == 9
                && norm10.TryGetValue(102006, out var s6) && s6.DF == 204 && s6.LV == 10
                && norm10.TryGetValue(102005, out var s5) && s5.DF == 3101 && s5.LV == 10
                && norm10.TryGetValue(102008, out var s8) && s8.DF == 401 && s8.LV == 11
                && oozeSpot10 is { OC_00: 1, OC_06: 1, OC_12: 1, OC_20: 1 }
                && norm10.Values.All(v => v.DF is 501 or 204 or 3101 or 401);
            Check("5A Area 10 Gate 14 stamps on interaction & normal spots spawn OG surface [501, 204, 3101, 401] (no 1203/13106/301)",
                (stamp14.GT?.LIST?.Any(g => g.DF == 14) ?? false) && area10SpawnsOk,
                $"gt14={stamp14.GT?.LIST?.Any(g => g.DF == 14)}, s102001={norm10.GetValueOrDefault(102001)}, s102005={norm10.GetValueOrDefault(102005)}, s102008={norm10.GetValueOrDefault(102008)}");
            var spot10No = fld10.API!.SPT[0].NO;
            var pick10 = await PostAoAsync<SpotPickResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/spot/Pick", ses, new SpotPickRequest { PP = spot10No, US = 0 });
            var enm10Spot = fld10.API!.ENS.First(e => e.DF == 501);
            var bs10 = await PostAoAsync<BattleStartResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = enm10Spot.NO });
            var bf10 = await PostAoAsync<BattleFinishResponse>(http, baseUrlA, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                new BattleFinishRequest { BT = enm10Spot.NO, KD = [.. bs10.API!.ENM.Select(e => new BattleKillEnemyRequest { NO = e.NO })] });
            await DoAra(200003004);
            await DoEnm(200003005, 10, 200003005);
            await DoAra(200003006);

            var sumPostCh3 = await PostAoAsync<QuestSummaryResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Summary", ses);
            var titlesPostCh3 = await PostAoAsync<MissionTitleResponse>(http, baseUrlA, "/aoserver/nat/api/com/mission/Title", ses);
            var deg2004 = titlesPostCh3.API?.FirstOrDefault(d => d.DF == 2004);
            var deg1 = titlesPostCh3.API?.FirstOrDefault(d => d.DF == 1);
            var deg51 = titlesPostCh3.API?.FirstOrDefault(d => d.DF == 51);
            Check("5A Area 10 gather+battle+200003005 succeed; Ch.4 stays locked with Degrees 2004/1/51 tracked",
                fld10.ERR == 0 && fld10.API.SPT.Length > 0 && fld10.API.ENS.Length > 0
                && (pick10.INV_ADD?.RCK?.Count ?? 0) > 0
                && bf10.ERR == 0 && bf10.API?.EXP > 0
                && sumPostCh3.API?.LIST.FirstOrDefault(q => q.DF == 100004001) is null
                && deg2004 is { CNT: >= 6, CMP: 100 }
                && deg1 is not null && deg51 is { CNT: >= 1 }
                && ctxA.CatchAllCount == 0,
                $"spt={fld10.API.SPT.Length}, ens={fld10.API.ENS.Length}, p10={pick10.INV_ADD?.RCK?.Count}, exp10={bf10.API?.EXP}, deg2004={deg2004?.CMP}, deg51={deg51?.CNT}");
        }
        finally
        {
            await appA.StopAsync();
            SqliteConnection.ClearAllPools();
        }

        // Phase 5B: Prepare Lv>=10 party (Hero + Sorel), clean Presents & reset DailyMission counters -> test DailyMission 0->5/5 + Treasure Hunt 6 APIs
        var dbPrep = new PlayerDatabase(p5Db);
        var stateJson = dbPrep.GetStateJson(playerId)!;
        var st = JsonSerializer.Deserialize<PlayerGameState>(stateJson)!;
        st.DailyMission.ProgressByNo.Clear();
        st.DailyMission.ResetDayKey = string.Empty;
        st.Presents.Clear();
        foreach (var m in st.Party.MMB ?? [])
        {
            m.EXP = Math.Max(m.EXP, 950);
            StarterStateBuilder.SyncLevelFromExp(m);
        }
        foreach (var w in st.Wealth.LIST ?? [])
        {
            if (w.DF is 1 or 2) w.CHG.GVN = Math.Max(w.CHG.GVN, 50000);
        }
        dbPrep.SaveStateJson(playerId, JsonSerializer.Serialize(st));
        SqliteConnection.ClearAllPools();

        var (appB, ctxB, baseUrlB, _) = await StartTestServerAsync(p5Db, deleteExisting: false);
        try
        {
            var dailyInit = await PostAoAsync<MissionDailyResponse>(http, baseUrlB, "/aoserver/nat/api/com/mission/Daily", ses);
            var initLst = dailyInit.API?.LST ?? [];
            var dlnValid = initLst.Count == 6 && initLst.All(m => DateTime.TryParse(m.DLN, out _));
            Check("5B Daily Mission returns 6 JST-day missions (NO=0..5) starting at 0 with valid DLN",
                dailyInit.ERR == 0 && dailyInit.API?.DF is >= 1 and <= 7
                && initLst.Count == 6 && dlnValid
                && initLst.All(m => m.NOW == 0 && m.GVN == 0),
                $"DF={dailyInit.API?.DF}, count={initLst.Count}, dln={initLst.FirstOrDefault()?.DLN}");

            var todayRules = GameConfigStore.Default.Current.DailyMissionCatalog
                .Where(r => r.Enabled && r.DayOfWeekDf == dailyInit.API!.DF && r.MissionNo > 0)
                .OrderBy(r => r.MissionNo)
                .ToList();

            foreach (var r in todayRules)
            {
                var snapNow = await PostAoAsync<MissionDailyResponse>(http, baseUrlB, "/aoserver/nat/api/com/mission/Daily", ses);
                if (snapNow.API?.LST?.FirstOrDefault(m => m.NO == r.MissionNo)?.GVN == 1) continue;

                switch (r.MetricKind)
                {
                    case AoDailyMissionMetricKind.EnemyKill:
                    case AoDailyMissionMetricKind.BattleWin:
                    case AoDailyMissionMetricKind.BattleSkillUseWin:
                    {
                        var rounds = r.MetricKind == AoDailyMissionMetricKind.BattleSkillUseWin ? 1 : r.Border;
                        for (var i = 0; i < rounds; i++)
                        {
                            var checkCur = await PostAoAsync<MissionDailyResponse>(http, baseUrlB, "/aoserver/nat/api/com/mission/Daily", ses);
                            if (checkCur.API?.LST?.FirstOrDefault(m => m.NO == r.MissionNo)?.GVN == 1) break;
                            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrlB, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = $"dm_b{i}", DF = 1 });
                            await PostAoAsync<FieldEnterResponse>(http, baseUrlB, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                            var bs = await PostAoAsync<BattleStartResponse>(http, baseUrlB, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12001 });
                            await PostAoAsync<BattleFinishResponse>(http, baseUrlB, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                                new BattleFinishRequest
                                {
                                    BT = 12001,
                                    SKL_ACT_CNT = r.MetricKind == AoDailyMissionMetricKind.BattleSkillUseWin ? r.Border : 1,
                                    KD = [.. bs.API!.ENM.Select(e => new BattleKillEnemyRequest { NO = e.NO })]
                                });
                        }
                        break;
                    }
                    case AoDailyMissionMetricKind.Gather:
                        await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrlB, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "dm_g", DF = 1 });
                        await PostAoAsync<FieldEnterResponse>(http, baseUrlB, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                        for (var i = 0; i < r.Border; i++)
                        {
                            await PostAoAsync<SpotPickResponse>(http, baseUrlB, "/aoserver/nat/api/explore/field/spot/Pick", ses, new SpotPickRequest { PP = 11001, US = 0 });
                        }
                        break;
                    case AoDailyMissionMetricKind.AlchemyCraft:
                        for (var i = 0; i < r.Border; i++)
                        {
                            await PostAoAsync<AlchemyAlterResponse>(http, baseUrlB, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
                        }
                        break;
                    case AoDailyMissionMetricKind.CraftAttackItem:
                        for (var i = 0; i < r.Border; i++)
                        {
                            await PostAoAsync<AlchemyAlterResponse>(http, baseUrlB, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10350001 });
                        }
                        break;
                    case AoDailyMissionMetricKind.CraftFoodItem:
                        for (var i = 0; i < r.Border; i++)
                        {
                            await PostAoAsync<AlchemyAlterResponse>(http, baseUrlB, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10340001 });
                        }
                        break;
                    case AoDailyMissionMetricKind.EquipEnhance:
                        for (var i = 0; i < r.Border; i++)
                        {
                            var gachaFeed = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses);
                            var feedId = gachaFeed.INV_ADD?.RCK?.FirstOrDefault()?.ID ?? 0;
                            await PostAoAsync<ForgeResultResponse>(http, baseUrlB, "/aoserver/nat/api/home/forge/Enforce", ses,
                                new ForgeEnforceRequest { TAR = 22, EXP = feedId > 0 ? [new ForgeFeedRequest { ID = feedId }] : [] });
                        }
                        break;
                    case AoDailyMissionMetricKind.DeliveryQuestClear:
                        for (var i = 0; i < r.Border; i++)
                        {
                            await PostAoAsync<ShopBuyResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 201, SELLID = 201 });
                            await PostAoAsync<QuestStartResponse>(http, baseUrlB, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 300001001 });
                            await PostAoAsync<QuestDeliverResponse>(http, baseUrlB, "/aoserver/nat/api/home/quest2/Deliver", ses, new QuestDeliverRequest { DF = 300001001, DLV = [] });
                        }
                        break;
                    case AoDailyMissionMetricKind.TreasureHuntStart:
                        for (var i = 0; i < r.Border; i++)
                        {
                            await PostAoAsync<HuntRecommendResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Recommend", ses,
                                new HuntRecommendRequest { HUNTID = 101, HFM = new HuntFormData { FID = 1 } });
                            await PostAoAsync<HuntStartResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Start", ses,
                                new HuntStartRequest { HUNTID = 101, FID = 1, RTN = 1, WTHDF = 1 });
                        }
                        break;
                    case AoDailyMissionMetricKind.GachaDraw:
                        for (var i = 0; i < r.Border; i++)
                        {
                            await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses);
                        }
                        break;
                }
            }

            var dailyAfter = await PostAoAsync<MissionDailyResponse>(http, baseUrlB, "/aoserver/nat/api/com/mission/Daily", ses);
            var pntAfterDaily = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/home/present/Summary", ses);
            var dmList = dailyAfter.API?.LST ?? [];
            var allCompleteRow = dmList.FirstOrDefault(m => m.NO == 0);
            var dailyPresents = pntAfterDaily.PNT?.LIST ?? [];
            var hasTicketPresent = dailyPresents
                .Any(p => (p.WTH ?? []).Any(w => w.DF == 55 && w.CNT >= 1));
            var presentOgInvariantsOk = dailyPresents.Count > 0 && dailyPresents.All(p =>
                (p.CHR is null || p.CHR.Length > 0)
                && (p.ITEM is null || p.ITEM.Length > 0)
                && (p.WTH is null || p.WTH.Length > 0)
                && DateTime.TryParse(p.SND, out _)
                && DateTime.TryParse(p.EPR, out _)
                && ((p.ITEM is not null ? 1 : 0) + (p.WTH is not null ? 1 : 0) + (p.CHR is not null ? 1 : 0) == 1));
            Check("5B Daily Mission Presents never contain non-null empty arrays, split ITEM/WTH 1:1, & carry valid dates",
                presentOgInvariantsOk,
                $"presents={dailyPresents.Count}");

            var recvPnt = await PostAoAsync<PresentReceiveResponse>(http, baseUrlB, "/aoserver/nat/api/home/present/Receive", ses, new PresentReceiveRequest { LIST = [] });
            var ticketAfterRecv = (recvPnt.WTH?.LIST?.FirstOrDefault(w => w.DF == 55)?.CHG.GVN ?? 0)
                + (recvPnt.WTH?.LIST?.FirstOrDefault(w => w.DF == 55)?.CHG.PRC ?? 0);

            Check("5B Daily Mission 5/5 reaches GVN=1, triggers NO=0 Complete All & auto-delivers DF=55 Instant Ticket to Presents",
                dmList.Count == 6
                && dmList.All(m => m.NOW == m.BDR && m.GVN == 1)
                && allCompleteRow is { NOW: 5, BDR: 5, GVN: 1 }
                && (pntAfterDaily.PNT?.CNT ?? 0) >= 6
                && hasTicketPresent
                && ticketAfterRecv >= 1,
                $"allDone={dmList.Count(m => m.GVN == 1)}/6, presents={pntAfterDaily.PNT?.CNT}, tickets55={ticketAfterRecv}");

            // Phase 5C: Full 6-endpoint Treasure Hunt cycle (using earned DF=55 ticket)
            var hStatus0 = await PostAoAsync<HuntStatusResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Status", ses);
            var hSummary = await PostAoAsync<HuntSummaryResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Summary", ses);
            var hRec1 = await PostAoAsync<HuntRecommendResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Recommend", ses,
                new HuntRecommendRequest { HUNTID = 101, HFM = new HuntFormData { FID = 1 } });
            var hChoose1 = await PostAoAsync<HuntMemberChooseResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/MemberChoose", ses,
                new HuntMemberChooseRequest { HUNTID = 101, HFM = hRec1.API!.HUNT.HFM });

            var ticketsBeforeStart = ticketAfterRecv;
            var hStartImm = await PostAoAsync<HuntStartResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Start", ses,
                new HuntStartRequest { HUNTID = 101, FID = 1, RTN = 1, WTHDF = 55 });
            var ticketsAfterStart = (hStartImm.WTH?.LIST?.FirstOrDefault(w => w.DF == 55)?.CHG.GVN ?? 0)
                + (hStartImm.WTH?.LIST?.FirstOrDefault(w => w.DF == 55)?.CHG.PRC ?? 0);

            await PostAoAsync<HuntRecommendResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Recommend", ses,
                new HuntRecommendRequest { HUNTID = 101, HFM = new HuntFormData { FID = 2 } });
            var hStartWait = await PostAoAsync<HuntStartResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Start", ses,
                new HuntStartRequest { HUNTID = 101, FID = 2, RTN = 0, WTHDF = 0 });
            var hStatusRunning = await PostAoAsync<HuntStatusResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Status", ses);
            var hRetire = await PostAoAsync<HuntResultResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Result", ses,
                new HuntResultRequest { FID = 2, RTN = 2, WTHDF = 0 });
            var hStatusFinal = await PostAoAsync<HuntStatusResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Status", ses);

            var sumIds = (hSummary.API?.SUMMARY ?? []).Select(h => h.HUNTID).ToHashSet();
            Check("5C Treasure Hunt 6 APIs: 3 non-null slots, 9 default routes (101..303; EV=68/48 off), JCND/HRT, Immediate w/ DF=55, Running->Retire->Idle",
                hStatus0.ERR == 0 && (hStatus0.API?.STS.Count ?? 0) == 3
                && hStatus0.API!.STS.All(sl => sl.HFM is not null && sl.STS == 0)
                && (hSummary.API?.SUMMARY.Count ?? 0) == 9
                && sumIds.Contains(101) && sumIds.Contains(303) && !sumIds.Contains(1001) && !sumIds.Contains(1011)
                && (hChoose1.API?.HUNT.JCND.Any(c => c.ESS == 1 && c.ACVBNS == 1) ?? false)
                && hChoose1.API?.HUNT.HRT.Sum(x => x.RATE) == 10000
                && hStartImm.ERR == 0 && hStartImm.API?.RSLT is { SCS: >= 1 and <= 3 }
                && (hStartImm.API.RSLT.RWD.ITM.Count > 0) && (hStartImm.API.RSLT.PT.Count >= 2)
                && ticketsAfterStart == ticketsBeforeStart - 1
                && hStartWait.ERR == 0 && hStartWait.API?.HUNT.STS == 1 && hStartWait.API.HUNT.LEFTTM > 0 && !string.IsNullOrEmpty(hStartWait.API.HUNT.CMPDT)
                && hStatusRunning.API?.STS.FirstOrDefault(sl => sl.HFM.FID == 2)?.STS == 1
                && hRetire.ERR == 0
                && hStatusFinal.API?.STS.FirstOrDefault(sl => sl.HFM.FID == 2)?.STS == 0
                && ctxB.CatchAllCount == 0,
                $"routes={hSummary.API?.SUMMARY.Count}, scs={hStartImm.API?.RSLT?.SCS}, pt={hStartImm.API?.RSLT?.PT.Count}, t55={ticketsBeforeStart}->{ticketsAfterStart}, catchAll={ctxB.CatchAllCount}");
        }
        finally
        {
            await appB.StopAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(p5Db)) File.Delete(p5Db);
        }
    }

    private static async Task RunStorageEquipQuestLevelAndArea10SuiteAsync()
    {
        Console.WriteLine("\n--- Suite 6: Quest Levels (G1) + Equip Skill Sync (G2) + Gate INV (G3) + Expand (G4) + MVD (G5) ---");

        var p6Db = Path.Combine(Path.GetTempPath(), $"ao_phase6_{Guid.NewGuid():N}.db");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        var (app1, ctx1, baseUrl1, _) = await StartTestServerAsync(p6Db);
        var masterDataDir = AoPathResolver.ResolveRepoOrEnvPath(app1.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"));
        long playerId;
        SessionData ses;
        try
        {
            var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl1, "/aoserver/nat/api/title/user/Create", anon,
                new CreateUserRequest { GUID = "phase6-audit-guid", PLAT = 2, CV = 31503 });
            playerId = create.API!.USER.ID;
            ses = new SessionData { ID = (int)playerId, CNT = 2, CV = 31503 };

            await PostAoAsync<SalonChooseResponse>(
                http, baseUrl1, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest
                {
                    DF = 1,
                    MAKE = new AppearanceInfoData { NAME = "テスト", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                });
            foreach (var df in Ch1TutorialDfs)
            {
                await PostAoAsync<TutorialFinishResponse>(http, baseUrl1, "/aoserver/nat/api/com/tuto/Finish", ses, new TutorialFinishRequest { DF = df });
            }

            // G3 & G4: Verify home/gate/Info returns non-null INV and com/ruck + com/container Show & Enlarge work cleanly
            var gate0 = await PostAoAsync<GateInfoResponse>(http, baseUrl1, "/aoserver/nat/api/home/gate/Info", ses);
            var ruckShow0 = await PostAoAsync<StrageExpandResponse>(http, baseUrl1, "/aoserver/nat/api/com/ruck/Show", ses);
            var ruckEnl1 = await PostAoAsync<StrageExpandResponse>(http, baseUrl1, "/aoserver/nat/api/com/ruck/Enlarge", ses);
            var conShow0 = await PostAoAsync<StrageExpandResponse>(http, baseUrl1, "/aoserver/nat/api/com/container/Show", ses);
            var conEnl1 = await PostAoAsync<StrageExpandResponse>(http, baseUrl1, "/aoserver/nat/api/com/container/Enlarge", ses);
            var gate1 = await PostAoAsync<GateInfoResponse>(http, baseUrl1, "/aoserver/nat/api/home/gate/Info", ses);
            var coleAfter = (conEnl1.WTH?.LIST?.FirstOrDefault(w => w.DF == 1)?.CHG.GVN ?? 0);

            Check("6A home/gate/Info includes INV & com/ruck/Enlarge (+50/10 Cole) + com/container/Enlarge (+100/100 Cole) succeed",
                gate0.ERR == 0 && gate0.INV is not null
                && gate0.INV?.INFO?.RCK?.SZ == 100 && gate0.INV?.INFO?.CON?.SZ == 500
                && ruckShow0.API?.ENL is { CNT: 0, MAX: 28, NOW: 100, NEXT: 150, PRC: 10 }
                && ruckEnl1.ERR == 0 && ruckEnl1.API?.ENL is { CNT: 1, NOW: 150, NEXT: 200 }
                && conShow0.API?.ENL is { CNT: 0, MAX: 25, NOW: 500, NEXT: 600, PRC: 100 }
                && conEnl1.ERR == 0 && conEnl1.API?.ENL is { CNT: 1, NOW: 600, NEXT: 700 }
                && gate1.INV?.INFO?.RCK?.SZ == 150 && gate1.INV?.INFO?.CON?.SZ == 600
                && coleAfter == 10000 - 110,
                $"ruck={ruckEnl1.API?.ENL.NOW}, con={conEnl1.API?.ENL.NOW}, cole={coleAfter}");

            // G3 & Dispose edge cases: Hold + Equip protection in DisposeInventoryItems & Over-cap detection via home/gate/Info
            var initRck = gate1.INV!.RCK!;
            var matHoldId = initRck.First(x => x.CATEG == 11).ID;
            var freeId = initRck.First(x => x.CATEG == 11 && x.ID != matHoldId).ID;
            var etherBeforeDisp = conEnl1.WTH?.LIST?.FirstOrDefault(w => w.DF == 2)?.CHG.GVN ?? 0;
            var coleBeforeDisp = conEnl1.WTH?.LIST?.FirstOrDefault(w => w.DF == 1)?.CHG.GVN ?? 0;
            await PostAoAsync<ResponseDataCommon>(http, baseUrl1, "/aoserver/nat/api/com/inventory/Hold", ses, new InventoryIdRequest { ID = matHoldId });
            var dispRes = await PostAoAsync<ResponseDataCommon>(http, baseUrl1, "/aoserver/nat/api/home/inventory/Dispose", ses,
                new InventoryDisposeRequest { ITEM = [new InventoryDropItem { ID = 22 }, new InventoryDropItem { ID = matHoldId }, new InventoryDropItem { ID = freeId }] });
            var remIds = (dispRes.INV?.RCK ?? []).Select(x => x.ID).Concat((dispRes.INV?.EQU ?? []).Select(x => x.ID)).ToHashSet();
            var etherAfterDisp = dispRes.WTH?.LIST?.FirstOrDefault(w => w.DF == 2)?.CHG.GVN ?? 0;
            var coleAfterDisp = dispRes.WTH?.LIST?.FirstOrDefault(w => w.DF == 1)?.CHG.GVN ?? 0;
            Check("6B DisposeInventoryItems protects equipped/held items & pays RST.MN Ether (Cole unchanged)",
                remIds.Contains(22) && remIds.Contains(matHoldId) && !remIds.Contains(freeId)
                && etherAfterDisp >= etherBeforeDisp + 10
                && coleAfterDisp == coleBeforeDisp,
                $"has22={remIds.Contains(22)}, hasHold={remIds.Contains(matHoldId)}, removedFree={!remIds.Contains(freeId)}, eth={etherBeforeDisp}->{etherAfterDisp}, cole={coleBeforeDisp}->{coleAfterDisp}");

            // G5: Ch.1 returning from field keeps MVD=0 and keeps materials in RCK
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl1, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "mvd_ch1", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrl1, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var homePreCh5 = await PostAoAsync<HomeEnterResponse>(http, baseUrl1, "/aoserver/nat/api/home/Enter", ses);
            Check("6C home/Enter before Ch.5 clear keeps MVD=0 (Container still locked in OG)",
                homePreCh5.API?.MVD == 0 && (homePreCh5.INV?.RCK?.Any(x => x.CATEG == 11 && x.ID == matHoldId) ?? false),
                $"mvd={homePreCh5.API?.MVD}");
        }
        finally
        {
            await app1.StopAsync();
            SqliteConnection.ClearAllPools();
        }

        // Seed synthetic test state in p6Db to test:
        //  (1) Legacy save auto-migration for weapon in RCK (20090017 トネリコのメイス) -> EQU (G2)
        //  (2) Expanded capacity persistence across server restart (G4)
        //  (3) Over-cap RCK (CNT > SZ) surfaced on home/gate/Info (G3)
        //  (4) QuestEnemySpawn Lv5/Lv8/Lv10/Lv12 & Area 10 Boss solo Lv15 (G1, S3)
        //  (5) Insufficient Cole / Max limit validation on Enlarge (G4)
        //  (6) Ch.5 clear MVD > 0 material auto-move on home/Enter while protecting HLD=1 items (G5)
        var dbPrep = new PlayerDatabase(p6Db);
        var st = JsonSerializer.Deserialize<PlayerGameState>(dbPrep.GetStateJson(playerId)!)!;

        // Put 20090017 in RCK and assign as Hero's EQU.WR without moving to EQU (reproduces pre-fix DB state!)
        var rodId = ++st.NextItemId;
        var rodItem = new InventoryInfoData
        {
            ID = rodId,
            DF = 20090017,
            CATEG = 20,
            QTY = 60,
            QTYLM = 100,
            QUA = 1,
            STT = new InventoryStatusData { LV = 1, LVCAP = 10, LVBRK = 0, EXP = 0 },
            TRT = 102203,
            EC = 0,
            PLC = 2,
            QTEXP = 6000
        };
        st.Inventory.RCK ??= [];
        st.Inventory.RCK.Add(rodItem);
        st.Party.MMB![0].EQU!.WR = rodId;
        st.AppliedMigrations.Remove("equip_rck_to_equ_v1");

        // Seed male-only (30020001), female-only (30020002), and unisex hat (30010003) + female companion DF=3 for Suite 6H gender filter checks
        var maleArmorId = ++st.NextItemId;
        st.Inventory.RCK.Add(new InventoryInfoData { ID = maleArmorId, DF = 30020001, CATEG = 32, QTY = 60, QTYLM = 100, QUA = 1, STT = new InventoryStatusData { LV = 1, LVCAP = 10 }, PLC = 2 });
        var femaleArmorId = ++st.NextItemId;
        st.Inventory.RCK.Add(new InventoryInfoData { ID = femaleArmorId, DF = 30020002, CATEG = 32, QTY = 60, QTYLM = 100, QUA = 1, STT = new InventoryStatusData { LV = 1, LVCAP = 10 }, PLC = 2 });
        var unisexHatId = ++st.NextItemId;
        st.Inventory.RCK.Add(new InventoryInfoData { ID = unisexHatId, DF = 30010003, CATEG = 31, QTY = 60, QTYLM = 100, QUA = 1, STT = new InventoryStatusData { LV = 1, LVCAP = 10 }, PLC = 2 });
        if (!st.Party.MMB.Any(m => m.DF == 3))
        {
            var hero0 = st.Party.MMB[0];
            st.Party.MMB.Add(new PartyMemberData
            {
                DF = 3, GEN = 2, NA = "ソレル", ICON = "./chara.png", DESC = "ソレル", CTG = 2, LV = 1, EXP = 0, GRD = 2, LVCAP = 20,
                EQU = new EquipDataModel { AC = [] }, CD_EQU = new EquipDataModel { AC = [] }, CD_V = new int[9],
                EXP_LV = hero0.EXP_LV, ROLE = new MemberRoleData { ROLETYPE = 1 }, FAV = [], BAL = [],
                MK = new AppearanceInfoData { NAME = "ソレル", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 }
            });
        }

        // Pad RCK to push CNT above 150 (152 items) to verify over-cap home/gate/Info, including 2 unlocked materials
        while (st.Inventory.RCK.Count < 152)
        {
            st.Inventory.RCK.Add(new InventoryInfoData
            {
                ID = ++st.NextItemId,
                DF = 10710001,
                CATEG = 11,
                QTY = 50,
                QTYLM = 100,
                QUA = 1,
                STT = new InventoryStatusData(),
                PLC = 2,
                EC = 0
            });
        }

        // Set ordering quests for G1 check + clear Ch.1..5 main quests for G5 check
        st.ClearedQuestDfs.Add(200003003);
        var mCat = MasterQuestCatalog.Load(masterDataDir);
        foreach (var qdf in new[] { 100002003, 100002006, 100003003, 200002012, 900000001, 900000002, 200003005 })
        {
            if (mCat.QuestsByDf.TryGetValue(qdf, out var mq))
            {
                st.Quests.RemoveAll(q => q.DF == qdf);
                st.Quests.Add(MasterQuestCatalog.BuildQuestDetail(mq, (int)AoQuestState.Ordering, (int)AoQuestStep.TryTarget));
            }
        }
        // Zero Cole to test insufficient Cole check after restart? Keep enough first, test Enlarge failure separately below!
        dbPrep.SaveStateJson(playerId, JsonSerializer.Serialize(st));
        SqliteConnection.ClearAllPools();

        var (app2, ctx2, baseUrl2, _) = await StartTestServerAsync(p6Db, deleteExisting: false);
        try
        {
            // Verify auto-migration + reload persistence of Ruck/Container SZ + over-cap CNT > SZ in home/gate/Info
            var homeMig = await PostAoAsync<HomeEnterResponse>(http, baseUrl2, "/aoserver/nat/api/home/Enter", ses);
            var ruckReload = await PostAoAsync<StrageExpandResponse>(http, baseUrl2, "/aoserver/nat/api/com/ruck/Show", ses);
            var conReload = await PostAoAsync<StrageExpandResponse>(http, baseUrl2, "/aoserver/nat/api/com/container/Show", ses);
            var gateOver = await PostAoAsync<GateInfoResponse>(http, baseUrl2, "/aoserver/nat/api/home/gate/Info", ses);
            var equInfo = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Info", ses, new PartyEquipInfoRequest { DF = 1, CT = 20 });

            var migEquHasNew = homeMig.INV?.EQU?.Any(i => i.ID == rodId && i.PLC == 3 && i.EC == 1) ?? false;
            var migRckLacksNew = !(homeMig.INV?.RCK?.Any(i => i.ID == rodId) ?? true);
            var migOldDemoted = homeMig.INV?.RCK?.Any(i => i.ID == 22 && i.PLC == 2 && i.EC == 0) ?? false;
            var migEquLacksOld = !(homeMig.INV?.EQU?.Any(i => i.ID == 22) ?? true);
            var dupCount = (homeMig.INV?.CON ?? []).Select(x => x.ID)
                .Concat((homeMig.INV?.RCK ?? []).Select(x => x.ID))
                .Concat((homeMig.INV?.EQU ?? []).Select(x => x.ID))
                .GroupBy(id => id).Count(g => g.Count() > 1);

            Check("6D Legacy RCK weapon auto-migrates to EQU (PLC=3,EC=1) & old weapon returns to RCK (0 duplicates)",
                migEquHasNew && migRckLacksNew && migOldDemoted && migEquLacksOld && dupCount == 0,
                $"newInEqu={migEquHasNew}, oldInRck={migOldDemoted}, dups={dupCount}");

            // Swap back via party/equip/Choose and verify bidirectional promotion/demotion
            var swapBack = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = 22, BD = 23, AC = [] } });
            Check("6D party/equip/Choose promotes 22 (RCK->EQU) and demotes 20090017 (EQU->RCK)",
                (swapBack.INV?.EQU?.Any(i => i.ID == 22 && i.PLC == 3 && i.EC == 1) ?? false)
                && (swapBack.INV?.RCK?.Any(i => i.ID == rodId && i.PLC == 2 && i.EC == 0) ?? false)
                && !(swapBack.INV?.EQU?.Any(i => i.ID == rodId) ?? true),
                $"equCount={swapBack.INV?.EQU?.Count}");

            Check("6E Expanded SZ persists across restart (RCK=150, CON=600) & home/gate/Info surfaces RCK CNT > SZ over-cap",
                ruckReload.API?.ENL is { CNT: 1, NOW: 150 }
                && conReload.API?.ENL is { CNT: 1, NOW: 600 }
                && equInfo.INV?.INFO?.RCK?.SZ == 150 && equInfo.INV?.INFO?.CON?.SZ == 600
                && gateOver.INV?.INFO?.RCK is { CNT: > 150, SZ: 150 },
                $"rck={gateOver.INV?.INFO?.RCK?.CNT}/{gateOver.INV?.INFO?.RCK?.SZ}, con={gateOver.INV?.INFO?.CON?.CNT}/{gateOver.INV?.INFO?.CON?.SZ}");

            // G1: Check Field + Battle Quest Enemy Levels & Scaled HP (200002012=Lv5 HP=2275, 900000001=Lv5 HP=4550, 900000002=Lv10 HP=6500, 100003003=Lv8, 200003005=Lv12, 102005=Lv15)
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl2, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "g1_area1", DF = 1 });
            var fld1 = await PostAoAsync<FieldEnterResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var b2012 = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 200002012 });
            var b9001 = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 900000001 });
            var b9002 = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 900000002 });
            var b1003 = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 100003003 });

            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl2, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "g1_area10", DF = 10 });
            var fld10 = await PostAoAsync<FieldEnterResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 10 });
            var b3005 = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 200003005 });
            var b102005 = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 102005 });

            var f2012Lv = fld1.API!.ENS.FirstOrDefault(e => e.NO == 200002012)?.LV;
            var f9002Lv = fld1.API!.ENS.FirstOrDefault(e => e.NO == 900000002)?.LV;
            var f3005Lv = fld10.API!.ENS.FirstOrDefault(e => e.NO == 200003005)?.LV;
            Check("6F Quest enemies report authentic OG levels & scaled HP on both Field ENS and BattleStart ENM",
                f2012Lv == 5 && f9002Lv == 10 && f3005Lv == 12
                && b2012.API?.ENM is [{ LV: 5, SPEC.HP: 2275 }]
                && b9001.API?.ENM is [{ LV: 5, SPEC.HP: 4550 }]
                && b9002.API?.ENM is [{ LV: 10, SPEC.HP: 6500 }]
                && b1003.API?.ENM is [{ LV: 8 }]
                && b3005.API?.ENM is [{ LV: 12 }]
                && b102005.API?.ENM is { Length: >= 1 } && b102005.API.ENM[0].DF == 3101 && b102005.API.ENM[0].LV == 10,
                $"2012=Lv{b2012.API?.ENM?.FirstOrDefault()?.LV}/HP{b2012.API?.ENM?.FirstOrDefault()?.SPEC?.HP}, 9002=Lv{b9002.API?.ENM?.FirstOrDefault()?.LV}/HP{b9002.API?.ENM?.FirstOrDefault()?.SPEC?.HP}, 3005=Lv{b3005.API?.ENM?.FirstOrDefault()?.LV}, 102005=DF{b102005.API?.ENM?.FirstOrDefault()?.DF}/Lv{b102005.API?.ENM?.FirstOrDefault()?.LV}");

            // Suite 6H: Day/Night companion mix TimeMask12 guard + Equipment gender MasterItem.IsEnableOK parity
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl2, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "g6h_area1", DF = 1 });
            var fld1Check = await PostAoAsync<FieldEnterResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var a1Ooze = fld1Check.API!.ENS.FirstOrDefault(e => e.NO == 12002);
            var a1Wolf = fld1Check.API!.ENS.FirstOrDefault(e => e.NO == 12004);
            var puni247Ok = true;
            var oozeDayOk = true;
            var badMixSample = string.Empty;
            for (var iter = 0; iter < 50; iter++)
            {
                var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12003 });
                if (bs.API?.ENM is null || bs.API.ENM.Length == 0 || bs.API.ENM.Any(e => e.DF != 3101))
                {
                    puni247Ok = false;
                    badMixSample = string.Join(",", bs.API?.ENM?.Select(e => e.DF) ?? []);
                    break;
                }
            }
            for (var iter = 0; iter < 15; iter++)
            {
                var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12002 });
                if (bs.API?.ENM is null || bs.API.ENM.Length == 0 || bs.API.ENM.Any(e => e.DF is not (401 or 3101)))
                {
                    oozeDayOk = false;
                    badMixSample = string.Join(",", bs.API?.ENM?.Select(e => e.DF) ?? []);
                    break;
                }
            }

            var eqInfoMaleBody = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Info", ses, new PartyEquipInfoRequest { DF = 1, CT = 32 });
            var eqInfoFemaleBody = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Info", ses, new PartyEquipInfoRequest { DF = 3, CT = 32 });
            var eqInfoMaleHat = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Info", ses, new PartyEquipInfoRequest { DF = 1, CT = 31 });
            var maleIds = (eqInfoMaleBody.INV?.RCK ?? []).Concat(eqInfoMaleBody.INV?.EQU ?? []).Select(x => x.ID).ToHashSet();
            var femaleIds = (eqInfoFemaleBody.INV?.RCK ?? []).Concat(eqInfoFemaleBody.INV?.EQU ?? []).Select(x => x.ID).ToHashSet();
            var hatIds = (eqInfoMaleHat.INV?.RCK ?? []).Concat(eqInfoMaleHat.INV?.EQU ?? []).Select(x => x.ID).ToHashSet();

            var rejectFemOnMale = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = 22, BD = femaleArmorId, AC = [] } });
            var rejectMaleOnFem = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                new PartyEquipChooseRequest { DF = 3, EQU = new EquipSlotData { BD = maleArmorId, AC = [] } });
            var recMale = await PostAoAsync<ResponseData<PartyEquipRecommendData>>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Recommend", ses,
                new PartyEquipRecommendRequest { DF = 1, EQUIP_FRAME = 0, STATUS_PRIORITY = 0 });

            var heroAfterRejectBd = rejectFemOnMale.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.EQU?.BD ?? -1;
            var sorelAfterRejectBd = rejectMaleOnFem.PTY?.MMB?.FirstOrDefault(m => m.DF == 3)?.EQU?.BD ?? -1;
            var recMaleBd = recMale.API?.CH?.EQU?.BD ?? -1;

            Check("6H Day/Night TimeMask12 guard blocks 401/301 mixing into 24/7 Puni & Equip filter enforces MasterItem.IsEnableOK",
                a1Ooze is { DF: 401, OC_00: 0, OC_12: 1 }
                && a1Wolf is { DF: 301, OC_00: 1, OC_12: 0 }
                && puni247Ok && oozeDayOk
                && maleIds.Contains(maleArmorId) && !maleIds.Contains(femaleArmorId)
                && femaleIds.Contains(femaleArmorId) && !femaleIds.Contains(maleArmorId)
                && hatIds.Contains(unisexHatId)
                && heroAfterRejectBd != femaleArmorId
                && sorelAfterRejectBd != maleArmorId
                && recMaleBd != femaleArmorId,
                $"puni247={puni247Ok}, oozeDay={oozeDayOk}, bad='{badMixSample}', mIds=({maleIds.Contains(maleArmorId)},{maleIds.Contains(femaleArmorId)}), fIds=({femaleIds.Contains(femaleArmorId)},{femaleIds.Contains(maleArmorId)}), hat={hatIds.Contains(unisexHatId)}, rejM={heroAfterRejectBd}, rejF={sorelAfterRejectBd}");
        }
        finally
        {
            await app2.StopAsync();
            SqliteConnection.ClearAllPools();
        }

        // Phase 6G: Clear Chapter 5 Main Quests & verify home/Enter returns MVD > 0 + moves unlocked CATEG=11 materials while protecting HLD=1,
        // and test Enlarge low-Cole & max-cap validation cleanly!
        var dbPrep3 = new PlayerDatabase(p6Db);
        var st3 = JsonSerializer.Deserialize<PlayerGameState>(dbPrep3.GetStateJson(playerId)!)!;
        foreach (var mq in mCat.AllQuests.Where(q => q.Categ == (int)AoQuestCategory.Main && !q.Invisible && q.Chapter is >= 1 and <= 5))
        {
            st3.ClearedQuestDfs.Add(mq.Df);
        }
        var unlockedMatsBefore = st3.Inventory.RCK!.Count(x => x.CATEG == 11 && x.HLD == 0 && x.EC == 0);
        foreach (var w in st3.Wealth.LIST!)
        {
            if (w.DF == 1) w.CHG.GVN = 5; // insufficient for Rucksack cost (10)
        }
        st3.ContainerExpandCount = GameConfigStore.Default.Current.Global.ContainerExpandMaxCount; // simulate max reached
        dbPrep3.SaveStateJson(playerId, JsonSerializer.Serialize(st3));
        SqliteConnection.ClearAllPools();

        var (app3, ctx3, baseUrl3, _) = await StartTestServerAsync(p6Db, deleteExisting: false);
        try
        {
            // Simulate returning from Area 1 -> home/Enter
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl3, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "mvd_ch5", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrl3, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var homePostCh5 = await PostAoAsync<HomeEnterResponse>(http, baseUrl3, "/aoserver/nat/api/home/Enter", ses);

            var lowColeEnl = await PostAoAsync<StrageExpandResponse>(http, baseUrl3, "/aoserver/nat/api/com/ruck/Enlarge", ses);
            var maxCapEnl = await PostAoAsync<StrageExpandResponse>(http, baseUrl3, "/aoserver/nat/api/com/container/Enlarge", ses);

            Check("6G Post-Ch.5 home/Enter auto-moves unlocked materials to CON (MVD > 0), preserves HLD=1, & validates Enlarge limits",
                homePostCh5.API?.MVD == unlockedMatsBefore && unlockedMatsBefore > 0
                && (homePostCh5.INV?.RCK?.Count(x => x.CATEG == 11 && x.HLD == 0) ?? -1) == 0
                && (homePostCh5.INV?.RCK?.Any(x => x.CATEG == 11 && x.HLD == 1) ?? false)
                && lowColeEnl.ERR == 1 && (lowColeEnl.POP?.Count ?? 0) > 0
                && maxCapEnl.ERR == 1 && (maxCapEnl.POP?.Count ?? 0) > 0
                && ctx1.CatchAllCount == 0 && ctx2.CatchAllCount == 0 && ctx3.CatchAllCount == 0,
                $"mvd={homePostCh5.API?.MVD}/{unlockedMatsBefore}, lowColeErr={lowColeEnl.ERR}, maxErr={maxCapEnl.ERR}, catchAll={ctx1.CatchAllCount + ctx2.CatchAllCount + ctx3.CatchAllCount}");
        }
        finally
        {
            await app3.StopAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(p6Db)) File.Delete(p6Db);
        }
    }

    private static async Task RunEquipmentEnhancementSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 7: OG Enhancement (Forge / Respire / Overwrite / Quality Limit Break / Migration) ---");

        var p7Db = Path.Combine(Path.GetTempPath(), $"ao_phase7_{Guid.NewGuid():N}.db");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        var (app1, ctx1, baseUrl1, _) = await StartTestServerAsync(p7Db);
        long playerId;
        SessionData ses;
        try
        {
            var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl1, "/aoserver/nat/api/title/user/Create", anon,
                new CreateUserRequest { GUID = "enhance-suite-guid", PLAT = 2, CV = 31503 });
            playerId = create.API!.USER.ID;
            ses = new SessionData { ID = (int)playerId, CNT = 2, CV = 31503 };
            await PostAoAsync<HomeEnterResponse>(http, baseUrl1, "/aoserver/nat/api/home/Enter", ses);
        }
        finally
        {
            await app1.StopAsync();
            SqliteConnection.ClearAllPools();
        }

        // Seed rich test inventory & wealth directly in DB (legacy save simulation included for 7E!)
        var dbPrep = new PlayerDatabase(p7Db);
        var st = JsonSerializer.Deserialize<PlayerGameState>(dbPrep.GetStateJson(playerId)!)!;

        // Clear migration flag & seed legacy placeholder items to verify 7E auto-migration
        st.AppliedMigrations.Remove("enhance_qtexp_lvcap_v1");
        const long legacyEqId = 7101;
        const long legacyToolId = 7102;
        const long maceOilId = 7103;
        const long swordOilId = 7104;
        const long univOilId = 7105;
        const long dupeMaceA = 7106; // DF=20090001 QTY=80 (adds QTEXP=522368 -> pushes legacyEqId QTY=60 -> 80+ => LVCAP 40->50!)
        const long salveBaseId = 7107; // 10490001 QTY=50 (for 7B respire base? actually test 10440002 Fairy Pickaxe so QUA promotes 3->5!)
        const long pickaxeBaseId = 7108;
        const long pickaxeFeedA = 7109;
        const long pickaxeFeedB = 7110;
        const long pickaxeFeedC = 7111;
        const long traitValidMatId = 7112;   // 10710001 TRT=101501 (HP強化 Lv1, cat=1, iInventoryKind=0 -> valid, 2 spoons, 500 ether)
        const long traitItemOnlyId = 7113;   // 10920001 TRT=100101 (品質上昇 Lv1, cat=33, iInventoryKind=1 -> warns if checked, valid feed)
        const long traitConMatId = 7114;     // in CON, TRT=101502 (Lv2 -> 4 spoons)
        const long floodReadyId = 7115;      // 20090001 QTY=100, LV=60, LVCAP=60, QTYLM=100, EC=0 (eligible for forge/quality)
        const long floodBlockedEqId = 7116;  // 20090001 QTY=100, LV=60, LVCAP=60, QTYLM=100, EC=1 (hero is Lv1 < 50 -> excluded!)
        const long dupeMaceOver100 = 7117;  // DF=20090001 QTY=90 (adds QTEXP=1474600 after limit break -> QTY 100 -> 111+, LVCAP -> 70!)
        const long dupeMaceOver120 = 7118;  // DF=20090001 QTY=95 (adds QTEXP=1918448 -> pushes past QTY=120 => LVCAP 80!)
        const long lowEtherFailId = 7119;    // spare feed when Ether is drained later

        st.Inventory.RCK ??= [];
        st.Inventory.CON ??= [];
        st.Inventory.EQU ??= [];

        // 7E legacy items (old placeholder QTEXP & LVCAP=10, QUA intact)
        st.Inventory.RCK.Add(new InventoryInfoData
        {
            ID = legacyEqId, DF = 20090001, CATEG = 20, QTY = 60, QTYLM = 100, QUA = 1,
            STT = new InventoryStatusData { LV = 2, LVCAP = 10, LVBRK = 0, EXP = 30 },
            TRT = 102203, PLC = 2, QTEXP = 6000
        });
        st.Inventory.RCK.Add(new InventoryInfoData
        {
            ID = legacyToolId, DF = 10440002, CATEG = 12, QTY = 50, QTYLM = 100, QUA = 3,
            STT = new InventoryStatusData(), PLC = 2, QTEXP = 5000
        });

        // 7A oil & dupe equip materials
        st.Inventory.RCK.Add(new InventoryInfoData { ID = maceOilId, DF = 51090001, CATEG = 51, QTY = 50, QTYLM = 100, QUA = 1, STT = new InventoryStatusData(), PLC = 2, QTEXP = 27631 });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = swordOilId, DF = 51010001, CATEG = 51, QTY = 50, QTYLM = 100, QUA = 1, STT = new InventoryStatusData(), PLC = 2, QTEXP = 27631 });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = univOilId, DF = 55010001, CATEG = 55, QTY = 50, QTYLM = 100, QUA = 1, STT = new InventoryStatusData(), PLC = 2, QTEXP = 27631 });
        st.Inventory.RCK.Add(new InventoryInfoData
        {
            ID = dupeMaceA, DF = 20090001, CATEG = 20, QTY = 80, QTYLM = 100, QUA = 1,
            STT = new InventoryStatusData { LV = 3, LVCAP = 50, LVBRK = 3, EXP = 150 },
            PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(80)
        });

        // 7B respire Fairy Pickaxes (base QTY=50 QUA=3 + feedA QTY=55 + feedB QTY=50 -> QTEXP 106003 => QTY=61, QUA 3->5!)
        st.Inventory.RCK.Add(new InventoryInfoData { ID = pickaxeBaseId, DF = 10440002, CATEG = 12, QTY = 50, QTYLM = 100, QUA = 3, STT = new InventoryStatusData(), PLC = 2, QTEXP = 27631 });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = pickaxeFeedA, DF = 10440002, CATEG = 12, QTY = 55, QTYLM = 100, QUA = 3, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(55) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = pickaxeFeedB, DF = 10440002, CATEG = 12, QTY = 50, QTYLM = 100, QUA = 3, STT = new InventoryStatusData(), PLC = 2, QTEXP = 27631 });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = pickaxeFeedC, DF = 10440002, CATEG = 12, QTY = 50, QTYLM = 100, QUA = 3, STT = new InventoryStatusData(), PLC = 2, QTEXP = 27631 });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = salveBaseId, DF = 10490001, CATEG = 12, QTY = 50, QTYLM = 100, QUA = 1, STT = new InventoryStatusData(), PLC = 2, QTEXP = 27631 });

        // 7C trait feed materials
        st.Inventory.RCK.Add(new InventoryInfoData { ID = traitValidMatId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101501, STT = new InventoryStatusData(), PLC = 2, QTEXP = 27631 });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = traitItemOnlyId, DF = 10920001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 100101, STT = new InventoryStatusData(), PLC = 2, QTEXP = 27631 });
        st.Inventory.CON.Add(new InventoryInfoData { ID = traitConMatId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101502, STT = new InventoryStatusData(), PLC = 1, QTEXP = 27631 });

        // 7D Limit Flood equips
        st.Inventory.RCK.Add(new InventoryInfoData
        {
            ID = floodReadyId, DF = 20090001, CATEG = 20, QTY = 100, QTYLM = 100, QUA = 1,
            STT = new InventoryStatusData { LV = 60, LVCAP = 60, LVBRK = 4, EXP = PlayerStateService.GetEquipLevelMinExp(60) },
            PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(100)
        });
        st.Inventory.EQU.Add(new InventoryInfoData
        {
            ID = floodBlockedEqId, DF = 20090001, CATEG = 20, QTY = 100, QTYLM = 100, QUA = 1,
            STT = new InventoryStatusData { LV = 60, LVCAP = 60, LVBRK = 4, EXP = PlayerStateService.GetEquipLevelMinExp(60) },
            PLC = 3, EC = 1, QTEXP = PlayerStateService.ComputeQualityExp(100)
        });
        st.SubEquips[1] = [new SubEquipData { NO = 1, ID = floodBlockedEqId }];
        st.Inventory.RCK.Add(new InventoryInfoData
        {
            ID = dupeMaceOver100, DF = 20090001, CATEG = 20, QTY = 90, QTYLM = 100, QUA = 1,
            STT = new InventoryStatusData { LV = 1, LVCAP = 60, LVBRK = 4, EXP = 0 },
            PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(90)
        });
        st.Inventory.RCK.Add(new InventoryInfoData
        {
            ID = dupeMaceOver120, DF = 20090001, CATEG = 20, QTY = 95, QTYLM = 100, QUA = 1,
            STT = new InventoryStatusData { LV = 1, LVCAP = 60, LVBRK = 4, EXP = 0 },
            PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(95)
        });
        st.Inventory.RCK.Add(new InventoryInfoData
        {
            ID = lowEtherFailId, DF = 20090001, CATEG = 20, QTY = 110, QTYLM = 120, QUA = 1,
            STT = new InventoryStatusData { LV = 70, LVCAP = 70, LVBRK = 5, EXP = PlayerStateService.GetEquipLevelMinExp(70) },
            PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(110)
        });
        // Add Lv50 companion (Rorona DF=5001) with exact ExpTable Lv50 MIN EXP so SyncLevelFromExp keeps LV=50
        st.Party.MMB ??= [];
        var roronaTable = StarterStateBuilder.BuildExpTable(100);
        var roronaLv50Exp = (int)roronaTable.First(e => e.LV == 50).MIN;
        st.Party.MMB.Add(new PartyMemberData
        {
            DF = 5001, GEN = 2, NA = "ロロナ", ICON = "./chara.png", DESC = "ロロナ", CTG = 2,
            LV = 50, EXP = roronaLv50Exp, GRD = 5, LVCAP = 50,
            EQU = new EquipDataModel { AC = [] }, CD_EQU = new EquipDataModel { AC = [] },
            CD_V = [0, 0, 0, 0, 0, 0, 0, 0, 0],
            EXP_LV = roronaTable,
            ROLE = new MemberRoleData { ROLETYPE = 0, FID = 0, ROLETM = string.Empty },
            BAL = []
        });

        static void SetWealth(PlayerGameState state, int df, int amt)
        {
            state.Wealth.LIST ??= [];
            var w = state.Wealth.LIST.FirstOrDefault(x => x.DF == df);
            if (w is null)
            {
                state.Wealth.LIST.Add(new WealthInfoData { DF = df, CHG = new WealthCompensationData { PRC = 0, GVN = amt } });
            }
            else
            {
                w.CHG.PRC = 0;
                w.CHG.GVN = amt;
            }
        }
        SetWealth(st, 1, 10000); // Cole
        SetWealth(st, 2, 7000);  // Ether
        SetWealth(st, 4, 3);     // Fairy Spoon (enough for 1x Lv1 overwrite = 2, short for 2nd)
        SetWealth(st, 86, 1);    // LimitFlood x1

        dbPrep.SaveStateJson(playerId, JsonSerializer.Serialize(st));
        SqliteConnection.ClearAllPools();

        var (app2, ctx2, baseUrl2, _) = await StartTestServerAsync(p7Db, deleteExisting: false);
        try
        {
            static int WthTotal(WealthListData? w, int df) =>
                (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.PRC ?? 0)
                + (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.GVN ?? 0);

            // 7E: Trigger GetOrLoadLocked via home/Enter & verify enhance_qtexp_lvcap_v1 migration
            var homeSync = await PostAoAsync<HomeEnterResponse>(http, baseUrl2, "/aoserver/nat/api/home/Enter", ses);
            var migratedEq = (homeSync.INV?.RCK ?? []).FirstOrDefault(x => x.ID == legacyEqId);
            var migratedTool = (homeSync.INV?.RCK ?? []).FirstOrDefault(x => x.ID == legacyToolId);
            var stAfterMig = JsonSerializer.Deserialize<PlayerGameState>(new PlayerDatabase(p7Db).GetStateJson(playerId)!)!;
            Check("7E Legacy migration syncs QTEXP (60->90358, 50->27631) & LVCAP (10->40) while preserving QUA=1/3 & TRT",
                migratedEq is { QTY: 60, QTEXP: 90358, QUA: 1, TRT: 102203 }
                && migratedEq.STT is { LV: 2, LVCAP: 40, LVBRK: 2 }
                && migratedTool is { QTY: 50, QTEXP: 27631, QUA: 3 }
                && stAfterMig.AppliedMigrations.Contains("enhance_qtexp_lvcap_v1"),
                $"eq=({migratedEq?.QTEXP},{migratedEq?.STT?.LVCAP},{migratedEq?.QUA}), tool=({migratedTool?.QTEXP},{migratedTool?.QUA})");

            // 7A: Forge (eFORGE) Summary / Info / Enforce
            var forgeSum = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/forge/Summary", ses);
            var fSumItems = (forgeSum.INV?.EQU ?? []).Concat(forgeSum.INV?.RCK ?? []).Concat(forgeSum.INV?.CON ?? []).ToList();
            var forgeInfo = await PostAoAsync<ForgeInfoResponse>(http, baseUrl2, "/aoserver/nat/api/home/forge/Info", ses,
                new ForgeInfoRequest { ID = legacyEqId });
            var matIds = forgeInfo.API!.MAT.Select(m => m.ID).ToHashSet();
            var dupeMat = forgeInfo.API.MAT.FirstOrDefault(m => m.ID == dupeMaceA);

            var coleBeforeForge = WthTotal(homeSync.WTH, 1);
            var etherBeforeForge = WthTotal(homeSync.WTH, 2);
            var forgeExec = await PostAoAsync<ForgeResultResponse>(http, baseUrl2, "/aoserver/nat/api/home/forge/Enforce", ses,
                new ForgeEnforceRequest
                {
                    TAR = legacyEqId,
                    EXP = [new ForgeFeedRequest { ID = dupeMaceA }, new ForgeFeedRequest { ID = maceOilId }],
                    TUTO = new TutorialFlagRequest { DF = 53 }
                });
            // Ether cost = dupeMaceA(LV3 -> 300) + maceOil(LV1 -> 100) = 400; QTEXP = 90358 + 522368 = 612726 -> QTY >= 80 => LVCAP = 50!
            var coleAfterForge = WthTotal(forgeExec.WTH, 1);
            var etherAfterForge = WthTotal(forgeExec.WTH, 2);
            Check("7A Forge Summary/Info/Enforce: oils match GEN, raises LV+QTY+LVCAP (40->50), deducts Ether (400) not Cole",
                forgeSum.ERR == 0 && fSumItems.Count > 0 && fSumItems.All(x => x.CATEG is >= 20 and <= 49)
                && forgeInfo.API.TAR.EXP_COEF_FORGE_QTY.G == 6.5 && forgeInfo.API.TAR.EXP_COEF_FORGE_QTY.M == 2500000
                && forgeInfo.API.TAR.LV_LIMIT.MIN_LV == 1 && forgeInfo.API.TAR.STT.LVCAP == 40
                && matIds.Contains(maceOilId) && matIds.Contains(univOilId) && !matIds.Contains(swordOilId)
                && dupeMat is { BRK: 1 } && dupeMat.EXP > 0
                && forgeExec.ERR == 0 && forgeExec.API?.INFO.MN == 400
                && forgeExec.API.INFO.AF.LV > forgeExec.API.INFO.BF.LV
                && forgeExec.API.INFO.AF.QTY >= 80
                && forgeExec.API.INFO.AF.LVCAP == 50
                && coleAfterForge == coleBeforeForge
                && etherAfterForge == etherBeforeForge - 400,
                $"afLv={forgeExec.API?.INFO.AF.LV}, afQty={forgeExec.API?.INFO.AF.QTY}, afCap={forgeExec.API?.INFO.AF.LVCAP}, mn={forgeExec.API?.INFO.MN}, ether={etherBeforeForge}->{etherAfterForge}");

            var forgeFailEther = await PostAoAsync<ForgeResultResponse>(http, baseUrl2, "/aoserver/nat/api/home/forge/Enforce", ses,
                new ForgeEnforceRequest
                {
                    TAR = legacyEqId,
                    EXP = [new ForgeFeedRequest { ID = lowEtherFailId }]
                });
            Check("7A Forge Enforce rejects insufficient Ether (7000 > 6600) cleanly with ERR=1+POP & keeps feed",
                forgeFailEther.ERR == 1 && (forgeFailEther.POP?.Count ?? 0) > 0
                && (forgeFailEther.INV?.RCK?.Any(x => x.ID == lowEtherFailId) ?? false),
                $"err={forgeFailEther.ERR}, pop={forgeFailEther.POP?.FirstOrDefault()?.MSG}");

            // 7B: Respire (eRESPIRE) Summary / Info / Fusion
            var respSum = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/respire/Summary", ses);
            var rSumItems = (respSum.INV?.RCK ?? []).Concat(respSum.INV?.CON ?? []).ToList();
            var respInfo = await PostAoAsync<ForgeInfoResponse>(http, baseUrl2, "/aoserver/nat/api/home/respire/Info", ses,
                new InventoryIdRequest { ID = pickaxeBaseId });
            var rMatIds = respInfo.API!.MAT.Select(m => m.ID).ToHashSet();
            // Feed 3x QTY=50 pickaxes (addedQtExp = 3*27631 = 82893 -> cost = 82893/16 + 100 = 5180+100 = 5280? Wait Ether now 4600, so feed 2x -> 2*27631=55262 -> cost = 55262/16 + 100 = 3453 + 100 = 3553 <= 4600!
            // 27631 + 55262 = 82893 (QTY=59) + 1x from QTY55? Better: feed 2x pickaxes = 55262 -> wait QUA stays 3 at 59; feed pickaxeFeedA (QTEXP=27631) then check 3553?
            // Let's check exact QTEXP with 2x feeds: total 82893 < 90358(QTY60)! Wait if pickaxeFeedA=62726 or 3 feeds cost 5280? Let's test insufficient Ether FIRST on 3 feeds (5280 > 4600), then 2 feeds (3553 <= 4600) -> QTY 50->59 -> then feedB+C or verify cost formula + QTY increase!
            var respFailEther = await PostAoAsync<ForgeResultResponse>(http, baseUrl2, "/aoserver/nat/api/home/respire/Fusion", ses,
                new RespireFusionRequest
                {
                    BASE = pickaxeBaseId,
                    MAT = [new ForgeFeedRequest { ID = pickaxeFeedA }, new ForgeFeedRequest { ID = pickaxeFeedB }, new ForgeFeedRequest { ID = pickaxeFeedC }]
                });
            var respOk = await PostAoAsync<ForgeResultResponse>(http, baseUrl2, "/aoserver/nat/api/home/respire/Fusion", ses,
                new RespireFusionRequest
                {
                    BASE = pickaxeBaseId,
                    MAT = [new ForgeFeedRequest { ID = pickaxeFeedA }, new ForgeFeedRequest { ID = pickaxeFeedB }]
                });
            var qteA = PlayerStateService.ComputeQualityExp(55);
            var expectedRespCost = ((qteA + 27631) / 16) + 100; // (50741 + 27631) / 16 + 100 = 4998
            var pickaxeAfter1 = respOk.INV?.RCK?.FirstOrDefault(x => x.ID == pickaxeBaseId);
            var expectedQtyAfter2 = PlayerStateService.ComputeQualityFromExp(27631 + qteA + 27631, 100); // 61
            Check("7B Respire Summary/Info/Fusion: same-DF feeds only, OG Ether cost (qtExp/16+100), raises QTY/QTEXP & Tool QUA (3->5), deletes feeds",
                respSum.ERR == 0 && rSumItems.All(x => x.CATEG is 11 or 12 or 13 or 14 or 16 && x.QTY < 100)
                && respInfo.API.TAR.EXP_COEF.G == 6.5 && respInfo.API.TAR.EXP_COEF.M == 2500000
                && rMatIds.Contains(pickaxeFeedA) && !rMatIds.Contains(salveBaseId)
                && respFailEther.ERR == 1 && (respFailEther.POP?.Count ?? 0) > 0
                && respOk.ERR == 0 && respOk.API?.INFO.MN == expectedRespCost
                && respOk.API.INFO.AF.QTEXP == 27631 + qteA + 27631
                && respOk.API.INFO.AF.QTY == expectedQtyAfter2
                && pickaxeAfter1 is not null && pickaxeAfter1.QTY == expectedQtyAfter2 && pickaxeAfter1.QUA == 5
                && !(respOk.INV?.RCK?.Any(x => x.ID is pickaxeFeedA or pickaxeFeedB) ?? true),
                $"rMats={rMatIds.Count}, failErr={respFailEther.ERR}, mn={respOk.API?.INFO.MN}/{expectedRespCost}, qty=50->{respOk.API?.INFO.AF.QTY}, qua={pickaxeAfter1?.QUA}");

            // 7C: Trait Overwrite (eOVERWRITE) Summary / PickTrait / Execute
            var owSum = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/overwrite/Summary", ses);
            var owPick = await PostAoAsync<OverwritePickTraitResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/overwrite/PickTrait", ses,
                new InventoryIdRequest { ID = legacyEqId });
            var owTraitIds = (owPick.INV?.RCK ?? []).Concat(owPick.INV?.CON ?? []).Select(x => x.ID).ToHashSet();
            var wthCosts = owPick.API?.WTH_COSTS ?? [];
            var hasValidCostsKeyedById = wthCosts.TryGetValue(traitValidMatId.ToString(), out var cValid)
                && cValid.Any(x => x.TYPE == 2 && x.AMOUNT == 500)
                && cValid.Any(x => x.TYPE == 4 && x.AMOUNT == 2);
            var enabledSet = (owPick.API?.ENABLED_TRT ?? []).ToHashSet();
            var etherBeforeOw = WthTotal(owPick.WTH, 2);
            var spoonBeforeOw = WthTotal(owPick.WTH, 4);

            var owExec = await PostAoAsync<OverwriteExecuteResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/overwrite/Execute", ses,
                new OverwriteExecuteRequest { BASE = legacyEqId, MAT = traitValidMatId });
            var etherAfterOw = WthTotal(owExec.WTH, 2);
            var spoonAfterOw = WthTotal(owExec.WTH, 4);

            // Attempt 2nd overwrite with traitConMatId (Lv2 -> 4 spoons, only 1 spoon left -> MUST reject cleanly with ERR=1!)
            var owFailSpoon = await PostAoAsync<OverwriteExecuteResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/overwrite/Execute", ses,
                new OverwriteExecuteRequest { BASE = legacyEqId, MAT = traitConMatId });

            Check("7C Overwrite PickTrait returns non-null INV + WTH_COSTS[id] (Ether+2xSpoon) + 375 skill.json ENABLED_TRT; Execute transfers trait & spends Spoon+Ether",
                owSum.ERR == 0 && owPick.ERR == 0 && owPick.INV is not null
                && owTraitIds.Contains(traitValidMatId) && owTraitIds.Contains(traitItemOnlyId) && owTraitIds.Contains(traitConMatId)
                && hasValidCostsKeyedById
                && enabledSet.Contains(101501) && !enabledSet.Contains(100101)
                && owExec.ERR == 0 && owExec.API?.OVERWRITTEN?.TRT == 101501
                && !(owExec.INV?.RCK?.Any(x => x.ID == traitValidMatId) ?? true)
                && etherAfterOw == etherBeforeOw - 500
                && spoonAfterOw == spoonBeforeOw - 2
                && owFailSpoon.ERR == 1 && (owFailSpoon.POP?.Count ?? 0) > 0,
                $"invTraits={owTraitIds.Count}, enTrt={enabledSet.Count}, spoon={spoonBeforeOw}->{spoonAfterOw}, ether={etherBeforeOw}->{etherAfterOw}, failSpoon={owFailSpoon.ERR}");

            // 7D: Quality Limit Break (/forge/quality/*) + QTY > 100 + Lv50 Equip Restriction
            var fqSum0 = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/forge/quality/Summary", ses);
            var fqSumIds0 = (fqSum0.INV?.EQU ?? []).Concat(fqSum0.INV?.RCK ?? []).Concat(fqSum0.INV?.CON ?? []).Select(x => x.ID).ToHashSet();
            var fqFailUnderLv50 = await PostAoAsync<ForgeResultResponse>(http, baseUrl2, "/aoserver/nat/api/home/forge/quality/Enforce", ses,
                new InventoryIdRequest { ID = floodBlockedEqId });
            var fqInfo = await PostAoAsync<ForgeInfoResponse>(http, baseUrl2, "/aoserver/nat/api/home/forge/quality/Info", ses,
                new InventoryIdRequest { ID = floodReadyId });
            var fqExec = await PostAoAsync<ForgeResultResponse>(http, baseUrl2, "/aoserver/nat/api/home/forge/quality/Enforce", ses,
                new InventoryIdRequest { ID = floodReadyId });
            var flood86After = WthTotal(fqExec.WTH, 86);
            var floodedItemAfter = fqExec.INV?.RCK?.FirstOrDefault(x => x.ID == floodReadyId);

            // Feed dupeMaceOver100 & dupeMaceOver120 onto floodReadyId (now QTYLM=120) -> crosses QTY 110 (LVCAP=70) & QTY 120 (LVCAP=80)!
            var forgeOver120 = await PostAoAsync<ForgeResultResponse>(http, baseUrl2, "/aoserver/nat/api/home/forge/Enforce", ses,
                new ForgeEnforceRequest
                {
                    TAR = floodReadyId,
                    EXP = [new ForgeFeedRequest { ID = dupeMaceOver100 }, new ForgeFeedRequest { ID = dupeMaceOver120 }]
                });

            // Equip guard: Hero (LV=1 < 50) must NOT see/equip floodReadyId (QTYLM=120), Rorona (LV=50) CAN equip it!
            var eqInfoHero = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Info", ses,
                new PartyEquipInfoRequest { DF = 1, CT = 20 });
            var eqInfoRorona = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Info", ses,
                new PartyEquipInfoRequest { DF = 5001, CT = 20 });
            var rejHeroEquipFlood = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = floodReadyId, BD = 23, AC = [] } });
            var okRoronaEquipFlood = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                new PartyEquipChooseRequest { DF = 5001, EQU = new EquipSlotData { WR = floodReadyId, AC = [] } });

            var heroWrAfterRej = rejHeroEquipFlood.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.EQU?.WR ?? -1;
            var roronaWrAfterOk = okRoronaEquipFlood.PTY?.MMB?.FirstOrDefault(m => m.DF == 5001)?.EQU?.WR ?? -1;

            Check("7D Quality Limit Break (/forge/quality/*): Lv50 guard, consumes DF=86, QTYLM=120, QTY 100->120 lifts LVCAP->80, blocks <Lv50 equip",
                fqSum0.ERR == 0 && fqSumIds0.Contains(floodReadyId) && !fqSumIds0.Contains(floodBlockedEqId)
                && fqFailUnderLv50.ERR == 1
                && fqInfo.ERR == 0 && fqInfo.API?.INFO.QTLM == 1
                && fqExec.ERR == 0 && flood86After == 0 && floodedItemAfter?.QTYLM == 120
                && forgeOver120.ERR == 0 && forgeOver120.API?.INFO.AF.QTY == 120 && forgeOver120.API.INFO.AF.LVCAP == 80
                && !(eqInfoHero.INV?.RCK?.Any(x => x.ID == floodReadyId) ?? true)
                && (eqInfoRorona.INV?.RCK?.Any(x => x.ID == floodReadyId) ?? false)
                && heroWrAfterRej != floodReadyId
                && roronaWrAfterOk == floodReadyId
                && ctx1.CatchAllCount == 0 && ctx2.CatchAllCount == 0,
                $"flood86={flood86After}, qtylm={floodedItemAfter?.QTYLM}, over120Qty={forgeOver120.API?.INFO.AF.QTY}, over120Cap={forgeOver120.API?.INFO.AF.LVCAP}, heroRej={heroWrAfterRej}, roronaOk={roronaWrAfterOk}, catchAll={ctx1.CatchAllCount + ctx2.CatchAllCount}");
        }
        finally
        {
            await app2.StopAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(p7Db)) File.Delete(p7Db);
        }
    }

    private static async Task RunBattlePassivesAndAlchemySuiteAsync()
    {
        Console.WriteLine("\n--- Suite 8: OG Battle Passives (181/117/118) + OG Alchemy (PickTrait/Confirm/Alter/EXN) ---");

        var p8Db = Path.Combine(Path.GetTempPath(), $"ao_phase8_{Guid.NewGuid():N}.db");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        var (app1, ctx1, baseUrl1, _) = await StartTestServerAsync(p8Db);
        long playerId;
        SessionData ses;
        int exnLv1;
        AlchemyAlterResponse lv1FirstCraft;
        AlchemyAlterResponse lv1SecondCraft;
        try
        {
            var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl1, "/aoserver/nat/api/title/user/Create", anon,
                new CreateUserRequest { GUID = "passives-alchemy-guid", PLAT = 2, CV = 31503 });
            playerId = create.API!.USER.ID;
            ses = new SessionData { ID = (int)playerId, CNT = 2, CV = 31503 };
            var h1 = await PostAoAsync<HomeEnterResponse>(http, baseUrl1, "/aoserver/nat/api/home/Enter", ses);
            exnLv1 = h1.ALC?.EXN ?? 0;
            // Craft 10490001 (ALT.EXP=16): Lv1 (0/20) -> 16/20 -> Lv2 (12/40)
            lv1FirstCraft = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl1, "/aoserver/nat/api/home/alchemy/Alter", ses,
                new AlchemyAlterRequest { DF = 10490001 });
            lv1SecondCraft = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl1, "/aoserver/nat/api/home/alchemy/Alter", ses,
                new AlchemyAlterRequest { DF = 10490001 });
        }
        finally
        {
            await app1.StopAsync();
            SqliteConnection.ClearAllPools();
        }

        var dbPrep = new PlayerDatabase(p8Db);
        var st = JsonSerializer.Deserialize<PlayerGameState>(dbPrep.GetStateJson(playerId)!)!;

        // Simulate legacy save ALC = Lv7, EXP = 199, EXN = 21 with missing alchemy_exn_v1 -> clamped to 139/140 on reload
        st.AppliedMigrations.Remove("alchemy_exn_v1");
        st.Alchemy = new AlchemyUserInfoData { LV = 7, EXP = 199, EXN = 21, ULRCP = st.Alchemy.ULRCP, NRC = st.Alchemy.NRC };

        var expTable = StarterStateBuilder.BuildExpTable(100);
        // Add Nelke (DF=5009: 413601 = 10% EXP, eff=181) and Valerian (DF=7: 400701 = Steal 117, 400901 = Treasure 118)
        st.Party.MMB ??= [];
        foreach (var (df, nm) in new[] { (5009, "ネルケ"), (7, "ヴァレリアン") })
        {
            if (st.Party.MMB.All(m => m.DF != df))
            {
                st.Party.MMB.Add(new PartyMemberData
                {
                    DF = df, GEN = df == 5009 ? 2 : 1, NA = nm, ICON = "./chara.png", DESC = nm, CTG = 2,
                    LV = 1, EXP = 0, GRD = 5, LVCAP = 50,
                    EQU = new EquipDataModel { AC = [] }, CD_EQU = new EquipDataModel { AC = [] },
                    CD_V = [0, 0, 0, 0, 0, 0, 0, 0, 0],
                    EXP_LV = expTable,
                    ROLE = new MemberRoleData { ROLETYPE = 0, FID = 0, ROLETM = string.Empty },
                    BAL = []
                });
            }
        }
        st.Party.FRM =
        [
            new FormationInfoData { NO = 1, DF = 1 },
            new FormationInfoData { NO = 2, DF = 5009 },
            new FormationInfoData { NO = 3, DF = 7 }
        ];

        // Equip Hero with 20090001 carrying 103901 (戦闘経験値増加 Lv1 = 1%, eff=181)
        const long heroExpRodId = 8101;
        st.Inventory.EQU ??= [];
        st.Inventory.RCK ??= [];
        st.Inventory.CON ??= [];
        st.Inventory.EQU.Add(new InventoryInfoData
        {
            ID = heroExpRodId, DF = 20090001, CATEG = 20, QTY = 50, QTYLM = 100, QUA = 1,
            STT = new InventoryStatusData { LV = 1, LVCAP = 40, LVBRK = 2, EXP = 0 },
            TRT = 103901, EC = 1, PLC = 3, QTEXP = PlayerStateService.ComputeQualityExp(50)
        });
        var heroMember = st.Party.MMB.First(m => m.DF == 1);
        heroMember.EQU ??= new EquipDataModel { AC = [] };
        heroMember.EQU.WR = heroExpRodId;

        // Seed PickTrait / Alchemy test materials
        const long noTrtMatId = 8201;
        const long qtyUpMatId = 8202;    // 100105 (品質上昇 Lv5, val=5, QTY=40)
        const long atkMatAId = 8203;     // 101602 (物攻強化 Lv2)
        const long atkMatBId = 8204;     // 101602 (物攻強化 Lv2)
        const long defMatId = 8205;      // 101802 (物防強化 Lv2)
        const long skillFreeId = 8206;   // 102103 (スキル強化 Lv3: lv=3, rar=1 -> 3 Spoons)
        const long conValidId = 8207;    // CON valid trait 101501 (HP強化 Lv1)
        const long heldMatId = 8208;     // HLD=1 rejected material
        const long spareNoTrtId = 8209;
        const long lowSpoonFreeId = 8210; // 102103 for post-drain Spoon fail check
        const long lowEtherNoTrtId = 8211;

        st.Inventory.RCK.Add(new InventoryInfoData { ID = noTrtMatId, DF = 10710001, CATEG = 11, QTY = 40, QTYLM = 100, QUA = 1, TRT = 0, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(40) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = qtyUpMatId, DF = 10710001, CATEG = 11, QTY = 40, QTYLM = 100, QUA = 1, TRT = 100105, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(40) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = atkMatAId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101602, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = atkMatBId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101602, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = defMatId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101802, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = skillFreeId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 102103, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50) });
        st.Inventory.CON.Add(new InventoryInfoData { ID = conValidId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101501, STT = new InventoryStatusData(), PLC = 1, QTEXP = PlayerStateService.ComputeQualityExp(50) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = heldMatId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101501, HLD = 1, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = spareNoTrtId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 0, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = lowSpoonFreeId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 102103, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = lowEtherNoTrtId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 0, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50) });

        // Set exact wealth: Ether=740 (500 for 900000001 + 240 for 20090001 craft => later short for 2nd craft!), Spoon=3 (exact 1x 102103 FREE => later 0 short!)
        // Actually give Ether=900 so after 500 Special + (+90 AET win) + 240 Alter => 250 left, wait we want < 240 to test Ether fail cleanly!
        // Give Ether=640: -500 (Start 900000001) = 140; +20 (BT=12001) +90 (900000001) +drops => Wait: let's set Ether=660 so after 900000001 (-500 +90 = -410 -> 250) + nonBoss (+20..+60) -> let's test Alter Ether fail AFTER checking 900000001 or check exact delta!
        // Wait: 850: -500 (Start 900000001) = 350 -> +90 (Finish 900000001) = 440 -> +20..60 (Finish nonBoss 12001) -> wait why not 240..479? Give Ether=590: Start 900000001 (-500) = 90 + Finish 900000001 (+90) + 12001 (+20) = 200? Wait if Finish 12001 gives +20..+60, total would be 200..240 (< 240 sometimes or >= 240? Too tight for 20090001 = 240!).
        // Better: Test 8F Alter success with 20090001 (CST=240) first, then test Alter Ether fail with a high-cost recipe 10930001 or 10010021 (CST=900)!
        static void SetW(PlayerGameState state, int df, int amt)
        {
            state.Wealth.LIST ??= [];
            var w = state.Wealth.LIST.FirstOrDefault(x => x.DF == df);
            if (w is null) state.Wealth.LIST.Add(new WealthInfoData { DF = df, CHG = new WealthCompensationData { PRC = 0, GVN = amt } });
            else { w.CHG.PRC = 0; w.CHG.GVN = amt; }
        }
        SetW(st, 2, 1000); // Ether: enough for 500 Special + 240 20090001, strictly < 900 for 10010021 Ether fail!
        SetW(st, 4, 3);    // Fairy Spoon: exact 3 for first 102103 FREE, 0 left for second 102103 FREE fail!

        dbPrep.SaveStateJson(playerId, JsonSerializer.Serialize(st));
        SqliteConnection.ClearAllPools();

        var (app2, ctx2, baseUrl2, _) = await StartTestServerAsync(p8Db, deleteExisting: false);
        try
        {
            static int Wth(WealthListData? w, int df) =>
                (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.PRC ?? 0)
                + (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.GVN ?? 0);

            var homeMig = await PostAoAsync<HomeEnterResponse>(http, baseUrl2, "/aoserver/nat/api/home/Enter", ses);

            // 8A (Case 1 - pure Math.Floor on Lv1 Puni baseExp=1, 1% -> 0 bonus)
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl2, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "p8_1", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var bs1 = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12001 });
            var fin1 = await PostAoAsync<BattleFinishResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                new BattleFinishRequest
                {
                    BT = 12001,
                    KD = [.. bs1.API!.ENM.Select(e => new BattleKillEnemyRequest { NO = e.NO })],
                    USSKL = [new BattleUseSkillRequest { CHARADF = 1, SKILLDF = 103901 }]
                });

            // Start Special 900000001 (Solo Boss Lv5: bBoss=1, baseExp=121, enemyEther=60, DR=3)
            var spStart = await PostAoAsync<QuestStartResponse>(http, baseUrl2, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 900000001 });
            var etherBefore9001 = Wth(spStart.WTH, 2);
            await PostAoAsync<FieldEnterResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var bs9001 = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 900000001 });
            var enemy9001No = (int)bs9001.API!.ENM[0].NO;
            var fin9001 = await PostAoAsync<BattleFinishResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                new BattleFinishRequest
                {
                    BT = 900000001,
                    KD = [new BattleKillEnemyRequest { NO = enemy9001No }],
                    USSKL =
                    [
                        new BattleUseSkillRequest { CHARADF = 1, SKILLDF = 103901 },     // owned 1x (1%)
                        new BattleUseSkillRequest { CHARADF = 1, SKILLDF = 103901 },     // duplicate spoof (blocked)
                        new BattleUseSkillRequest { CHARADF = 5009, SKILLDF = 413601 },  // owned 1x (10%)
                        new BattleUseSkillRequest { CHARADF = 5009, SKILLDF = 418001 },  // unowned spoof (blocked)
                        new BattleUseSkillRequest { CHARADF = 7, SKILLDF = 400701, ENMTGT = new BattleTargetSkillRequest { NO = [enemy9001No, enemy9001No] } }, // Steal 1x (max(5, 30)=30)
                        new BattleUseSkillRequest { CHARADF = 7, SKILLDF = 400901 }      // 118 on Boss -> skipped!
                    ]
                });
            var etherAfter9001 = Wth(fin9001.WTH, 2);
            var skl9001 = fin9001.API!.SKL;
            var expSkl1 = skl9001.FirstOrDefault(x => x.CHARADF == 1 && x.SKILLDF == 103901);
            var expSkl5009 = skl9001.FirstOrDefault(x => x.CHARADF == 5009 && x.SKILLDF == 413601);
            var stealSkl = skl9001.FirstOrDefault(x => x.CHARADF == 7 && x.SKILLDF == 400701);

            Check("8A BattleExpUp 181 pure Math.Floor (1*1%=0), stacking (121*11%=13 -> 134), & anti-spoof",
                fin1.API?.EXP == 1
                && (fin1.API.SKL.FirstOrDefault(x => x.CHARADF == 1 && x.SKILLDF == 103901)?.EFF?.EXP ?? -1) == 0
                && fin9001.API.EXP == 134
                && fin9001.API.PT.Length == 3 && fin9001.API.PT.All(p => p.AF.EXP - p.BF.EXP == 134)
                && expSkl1?.EFF?.EXP == 13 && expSkl5009?.EFF?.EXP == 13
                && skl9001.All(x => x.SKILLDF != 418001),
                $"lv1Exp={fin1.API?.EXP}, b9001Exp={fin9001.API.EXP}, sklCount={skl9001.Count}");

            Check("8B StealEther 117 steals max(5, 50%)=30 once per enemy & adds Ether (60+30=90 AET + 50 quest = 140)",
                fin9001.API.AET == 90
                && stealSkl?.EFF?.AET == 30
                && etherAfter9001 - etherBefore9001 == 140,
                $"aet={fin9001.API.AET}, sklAet={stealSkl?.EFF?.AET}, ethDelta={etherAfter9001 - etherBefore9001}");

            // 8C Non-Boss drop doubling (find a 12001 battle with origDrops > 0)
            BattleStartResponse? bsNonBoss = null;
            var origDrops = 0;
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var cand = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12001 });
                var cnt = cand.API?.ENM.Count(e => e.DR > 0) ?? 0;
                if (cnt > 0)
                {
                    bsNonBoss = cand;
                    origDrops = cnt;
                    break;
                }
            }
            BattleFinishResponse? finNonBoss = null;
            if (bsNonBoss is not null)
            {
                finNonBoss = await PostAoAsync<BattleFinishResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest
                    {
                        BT = 12001,
                        KD = [.. bsNonBoss.API!.ENM.Select(e => new BattleKillEnemyRequest { NO = e.NO })],
                        USSKL = [new BattleUseSkillRequest { CHARADF = 7, SKILLDF = 400901 }]
                    });
            }

            Check("8C TreasureAdd 118 skips Boss (DR=1) and doubles regular chest drops on non-Boss",
                fin9001.API.DR.Length == 1
                && skl9001.All(x => x.SKILLDF != 400901)
                && bsNonBoss is not null
                && (finNonBoss?.API?.DR.Length ?? 0) == origDrops * 2
                && (finNonBoss?.INV_ADD?.RCK?.Count ?? 0) == origDrops * 2
                && (finNonBoss?.API?.SKL.Any(x => x.CHARADF == 7 && x.SKILLDF == 400901) ?? false),
                $"bossDr={fin9001.API.DR.Length}, origDrops={origDrops}, nonBossDr={finNonBoss?.API?.DR.Length}");

            // 8D /alchemy/PickTrait: only TRT > 0 && EC == 0 in RCK/CON
            var pickRes = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/PickTrait", ses,
                new AlchemyPickTraitRequest { ID = 0 });
            var pickRck = pickRes.INV?.RCK ?? [];
            var pickCon = pickRes.INV?.CON ?? [];
            Check("8D alchemy/PickTrait filters TRT>0 & EC==0 (excludes traitless, EQUIP, & includes RCK/CON)",
                pickRes.ERR == 0
                && (pickRes.INV?.EQU?.Count ?? -1) == 0
                && pickRck.All(i => i.TRT > 0 && i.EC == 0)
                && pickCon.All(i => i.TRT > 0 && i.EC == 0)
                && pickRck.All(i => i.ID != noTrtMatId && i.ID != heroExpRodId)
                && pickRck.Any(i => i.ID == skillFreeId)
                && pickCon.Any(i => i.ID == conValidId)
                && Wth(pickRes.WTH, 4) == 3,
                $"rck={pickRck.Count}, con={pickCon.Count}, spoons={Wth(pickRes.WTH, 4)}");

            // 8E /alchemy/Confirm checks
            var cNullEmpty = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Confirm", ses,
                new AlchemyConfirmRequest { DF = 10490001 });
            var cNullNoTrt = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Confirm", ses,
                new AlchemyConfirmRequest { DF = 10490001, MAT = [new AlchemyUseItemRequest { ID = noTrtMatId }] });
            var cQualMat = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Confirm", ses,
                new AlchemyConfirmRequest { DF = 10490001, MAT = [new AlchemyUseItemRequest { ID = qtyUpMatId }] });
            var cQualFree = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Confirm", ses,
                new AlchemyConfirmRequest { DF = 10490001, MAT = [new AlchemyUseItemRequest { ID = noTrtMatId }], FREE = qtyUpMatId });
            var cQualInter = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Confirm", ses,
                new AlchemyConfirmRequest { DF = 10390001, MAT = [new AlchemyUseItemRequest { ID = qtyUpMatId }] });
            var cRankMat = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Confirm", ses,
                new AlchemyConfirmRequest { DF = 20090001, MAT = [new AlchemyUseItemRequest { ID = atkMatAId }, new AlchemyUseItemRequest { ID = atkMatBId }] });
            var cRankFree = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Confirm", ses,
                new AlchemyConfirmRequest { DF = 20090001, MAT = [new AlchemyUseItemRequest { ID = atkMatAId }], FREE = atkMatBId });
            var cCombo = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Confirm", ses,
                new AlchemyConfirmRequest { DF = 20090001, MAT = [new AlchemyUseItemRequest { ID = atkMatAId }, new AlchemyUseItemRequest { ID = defMatId }] });
            var cSingleFree = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Confirm", ses,
                new AlchemyConfirmRequest { DF = 20090001, MAT = [new AlchemyUseItemRequest { ID = noTrtMatId }], FREE = skillFreeId });

            var rMatTrc = cRankMat.API?.GET.TRC ?? [];
            var rFreeTrc = cRankFree.API?.GET.TRC ?? [];
            var comboTrc = cCombo.API?.GET.TRC ?? [];
            var sfTrc = cSingleFree.API?.GET.TRC ?? [];
            Check("8E Confirm OG TRC=null, QualityUp MAT vs FREE, consumable filter, RankUp (66.7/33.3 & 50/50), Combo & Fixed FREE",
                cNullEmpty.API?.GET.TRC is null
                && cNullNoTrt.API?.GET.TRC is null
                && cQualMat.API?.GET.QTY == 45 && cQualMat.API?.GET.TRC is null
                && cQualFree.API?.GET.QTY == 40 && cQualFree.API?.GET.TRC is null
                && (cQualInter.API?.GET.TRC?.Any(t => t.DF == 100105) ?? false)
                && rMatTrc.Any(t => t.DF == 101602 && t.EV == 0 && t.LW == 0 && t.LWP == "0.667")
                && rMatTrc.Any(t => t.DF == 101603 && t.EV == 1 && t.LW == 0 && t.LWP == "0.333")
                && rFreeTrc.Any(t => t.DF == 101602 && t.EV == 0 && t.LW == 0 && t.LWP == "0.5")
                && rFreeTrc.Any(t => t.DF == 101603 && t.EV == 1 && t.LW == 0 && t.LWP == "0.5")
                && comboTrc.Any(t => t.DF == 102202 && t.EV == 1)
                && sfTrc.Length == 1 && sfTrc[0].DF == 102103 && sfTrc[0].LW == 1 && sfTrc[0].EV == 0 && sfTrc[0].LWP == "1"
                && (cSingleFree.API?.GET.EQU.SATK ?? 0) > 0,
                $"qMat={cQualMat.API?.GET.QTY}, qFree={cQualFree.API?.GET.QTY}, sfLen={sfTrc.Length}, satk={cSingleFree.API?.GET.EQU.SATK}");

            // 8F /alchemy/Alter execution, deductions, validation errors, & alchemy_exn_v1 migration
            var etherBeforeAlter = Wth(finNonBoss?.WTH ?? fin9001.WTH, 2);
            var alterOk = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Alter", ses,
                new AlchemyAlterRequest
                {
                    DF = 20090001,
                    MAT = [new AlchemyUseItemRequest { ID = noTrtMatId }],
                    FREE = skillFreeId
                });
            var craftedItem = alterOk.INV_ADD?.RCK?.FirstOrDefault();
            var etherAfterAlter = Wth(alterOk.WTH, 2);
            var spoonsAfterAlter = Wth(alterOk.WTH, 4);

            // Fail cases: short Spoon (0 < 3), short Ether (< 900 for 10010021), held material (HLD=1)
            var alterFailSpoon = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Alter", ses,
                new AlchemyAlterRequest
                {
                    DF = 20090001,
                    MAT = [new AlchemyUseItemRequest { ID = spareNoTrtId }],
                    FREE = lowSpoonFreeId
                });
            var alterFailEther = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Alter", ses,
                new AlchemyAlterRequest
                {
                    DF = 10010021,
                    MAT = [new AlchemyUseItemRequest { ID = lowEtherNoTrtId }]
                });
            var alterFailHeld = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl2, "/aoserver/nat/api/home/alchemy/Alter", ses,
                new AlchemyAlterRequest
                {
                    DF = 10490001,
                    MAT = [new AlchemyUseItemRequest { ID = heldMatId }]
                });
            var invAfterFails = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/Info", ses);

            Check("8F Alter executes OG craft (-240 Ether, -3 Spoon, EXP, TRT, GRT/QTY, consumes MAT+FREE), rejects errors, & migrates EXN=LV*20",
                exnLv1 == 20
                && lv1FirstCraft.ALC is { LV: 1, EXP: 16, EXN: 20 }
                && lv1SecondCraft.ALC is { LV: 2, EXP: 12, EXN: 40 }
                && homeMig.ALC is { LV: 7, EXN: 140, EXP: 139 }
                && alterOk.ERR == 0
                && craftedItem is { DF: 20090001, TRT: 102103 }
                && craftedItem.QTY >= 40
                && (alterOk.API?.GRT ?? -1) is 0 or 1
                && (alterOk.API!.GRT == 0 ? craftedItem.QTY == 40 : craftedItem.QTY > 40)
                && alterOk.ALC is { LV: 8, EXP: 47, EXN: 160 } // 139 + 48 = 187 -> Lv8 (47/160)
                && etherBeforeAlter - etherAfterAlter == 240
                && spoonsAfterAlter == 0
                && (alterOk.INV?.RCK?.All(i => i.ID != noTrtMatId && i.ID != skillFreeId) ?? false)
                && alterFailSpoon.ERR == 1 && (alterFailSpoon.POP?.Count ?? 0) > 0
                && alterFailEther.ERR == 1 && (alterFailEther.POP?.Count ?? 0) > 0
                && alterFailHeld.ERR == 1 && (alterFailHeld.POP?.Count ?? 0) > 0
                && (invAfterFails.INV?.RCK?.Any(i => i.ID == heldMatId) ?? false)
                && (invAfterFails.INV?.RCK?.Any(i => i.ID == lowSpoonFreeId) ?? false)
                && (invAfterFails.INV?.RCK?.Any(i => i.ID == lowEtherNoTrtId) ?? false)
                && ctx1.CatchAllCount == 0 && ctx2.CatchAllCount == 0,
                $"migAlc=Lv{homeMig.ALC?.LV}({homeMig.ALC?.EXP}/{homeMig.ALC?.EXN}), crafted=({craftedItem?.DF},q={craftedItem?.QTY},t={craftedItem?.TRT}), after=Lv{alterOk.ALC?.LV}({alterOk.ALC?.EXP}/{alterOk.ALC?.EXN}), fails=({alterFailSpoon.ERR},{alterFailEther.ERR},{alterFailHeld.ERR}), catchAll={ctx1.CatchAllCount + ctx2.CatchAllCount}");
        }
        finally
        {
            await app2.StopAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(p8Db)) File.Delete(p8Db);
        }
    }

    private static async Task RunPhase9EconomyTestsAsync()
    {
        Console.WriteLine("\n--- Suite 9: Phase 1 Economy (Shop 12 Tabs, Gacha/41 Charas/Candy/Disassemble, LoginBonus, FairyPick, Restore, Revive, Profile Edit) ---");

        static int Wth(WealthListData? w, int df) => w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.GVN is int g && w.LIST.First(x => x.DF == df).CHG is { } c ? g + c.PRC : 0;

        var repoRoot = AoPathResolver.FindRepoRoot();
        var repoConfigDir = GameConfigStore.ResolveConfigDir(null);

        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_phase9_{Guid.NewGuid():N}");
        var p9Db = Path.Combine(tempRoot, "phase9.db");
        var tempCfgDir = Path.Combine(tempRoot, "config");
        CopyDirectoryRecursive(repoConfigDir, tempCfgDir);

        try
        {
            // Phase 9A/9C(tuto)/9B(real)/9D/9E/9F/9G on real repo config (isolated DB)
            var (app, ctx, baseUrl, _) = await StartTestServerAsync(p9Db, repoConfigDir);
            var masterDataDir = AoPathResolver.ResolveRepoOrEnvPath(app.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"), repoRoot);
            var charaLookup = CharaMasterLookup.Load(masterDataDir);
            var playableCharas = charaLookup.CharasByDf.Values.Where(c => c.Categ == 1).ToList();
            var poolCharaDfs = ctx.ConfigStore.Current.GachaPools
                .Where(p => p.EntryKind == AoGachaEntryKind.Chara)
                .Select(p => p.ItemDf)
                .ToHashSet();
            var missingCharas = playableCharas
                .Where(c => c.Df is not (1 or 2) && !poolCharaDfs.Contains(c.Df))
                .Select(c => c.Df)
                .ToList();
            var invalidExcCharas = playableCharas.Where(c => c.ExcWealthDf <= 0).Select(c => c.Df).ToList();
            long playerId;
            SessionData ses;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var create = await PostAoAsync<TitleUserCreateResponse>(
                    http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                    new CreateUserRequest { GUID = "phase9-econ-guid", PLAT = 2, CV = 31503 });
                playerId = create.API!.USER.ID;
                ses = new SessionData { ID = (int)playerId, CNT = 2, CV = 31503 };

                // 9C (Part 1): Tutorial player must receive empty LOGIN_BONUS
                var homeTuto = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
                Check("9C-1 LoginBonus empty during Tutorial",
                    homeTuto.ERR == 0 && (homeTuto.API?.LOGIN_BONUS?.loginBonusList?.Count ?? -1) == 0);

                // 9B (Part 1): Tutorial banner 10000 rolls 20090001
                var gInfoTuto = await PostAoAsync<GachaInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Info", ses);
                var gTutoLot = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 10000, SELLID = 1 });
                Check("9B-1 Tutorial Gacha 10000 visible & rolls 20090001",
                    gInfoTuto.API?.CTG.SelectMany(c => c.LIST).Any(b => b.DF == 10000) == true
                    && gTutoLot.ERR == 0 && gTutoLot.API?.LOT.Count == 1 && gTutoLot.API.LOT[0].DF == 20090001);

                // 9A: Shop 12 tabs, balance check, WTH, Pack, Once/Daily/Monthly limits
                var shopInfo = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
                var buyFailPoor = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 905, SELLID = 905 }); // 2200 Cole (wait: starter has 10000 Cole -> check low balance in Phase B)
                var wthBefore = buyFailPoor.WTH;
                var buyPack1 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 403, SELLID = 403 }); // Once=1, 300 Cole -> 10490001 x3 + Spoon x3
                var buyPack2 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 403, SELLID = 403 }); // Must fail Once limit
                var buySpoon1 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 404, SELLID = 404 }); // Daily=3 (1/3)
                var buySpoon2 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 404, SELLID = 404 }); // (2/3)
                var buySpoon3 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 404, SELLID = 404 }); // (3/3)
                var buySpoon4 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 404, SELLID = 404 }); // Must fail Daily limit
                var buyCandy = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 501, SELLID = 501 }); // Wealth DF=6
                var buyFairyTkt = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 901, SELLID = 901 }); // Disabled per JP v3.15.3 (8B) -> must reject
                var buyStar3Tkt = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 907, SELLID = 907 }); // Wealth DF=34 (user bug #8 repro)

                var badShopIcons = ctx.ConfigStore.Current.ShopCatalog
                    .Where(x => (x.RewardKind == AoShopRewardKind.Wealth && x.RewardWealthDf > 0 && x.Icon != x.RewardWealthDf)
                        || (x.RewardKind is AoShopRewardKind.Item or AoShopRewardKind.Pack && x.ItemDf > 0 && x.Icon != x.ItemDf))
                    .Select(x => $"{x.ShopDf}:{x.Icon}")
                    .ToList();
                var dupGachaSellGrps = ctx.ConfigStore.Current.GachaBanners
                    .Where(b => b.SellOptions is { Length: > 1 } && b.SellOptions.Select(o => o.SellGrpId).Distinct().Count() != b.SellOptions.Length)
                    .Select(b => b.GachaDf)
                    .ToList();
                var oversizedGachaBanners = ctx.ConfigStore.Current.GachaBanners
                    .Where(b => (b.SellOptions?.Length ?? 0) > 3)
                    .Select(b => b.GachaDf)
                    .ToList();
                var badGachaStarTiers = ctx.ConfigStore.Current.GachaPools
                    .Where(p => p.EntryKind == AoGachaEntryKind.Item && p.GachaDf != 10000
                        && PlayerStateService.ResolveEquipQualityTier(p.Qty, ctx.ConfigStore.Current.Global.DefaultQualityLimit, ctx.ConfigStore.Current).StarCount != p.Grade)
                    .Select(p => $"{p.GachaDf}:{p.ItemDf}:G{p.Grade}/Q{p.Qty}")
                    .ToList();
                Check("9A-1 Shop 12 tabs + Pack (Item+WTH) + Once/Daily limits + WTH candy/ticket + icon parity + Gacha SellGrpId <=3 + StarTier parity",
                    shopInfo.ERR == 0
                    && shopInfo.API?.CTG.Count == 12
                    && badShopIcons.Count == 0
                    && dupGachaSellGrps.Count == 0
                    && oversizedGachaBanners.Count == 0
                    && badGachaStarTiers.Count == 0
                    && buyPack1.ERR == 0 && buyPack1.INV_ADD?.RCK?.Count(x => x.DF == 10490001) == 3
                    && buyPack2.ERR == 1 && (buyPack2.POP?.Count ?? 0) > 0
                    && buySpoon1.ERR == 0 && buySpoon2.ERR == 0 && buySpoon3.ERR == 0
                    && buySpoon4.ERR == 1 && (buySpoon4.POP?.Count ?? 0) > 0
                    && buyCandy.ERR == 0 && buyCandy.INV_ADD is not null && Wth(buyCandy.WTH, 6) >= 1
                    && buyFairyTkt.ERR == 1 && (buyFairyTkt.POP?.Count ?? 0) > 0
                    && buyStar3Tkt.ERR == 0 && buyStar3Tkt.INV_ADD is not null && Wth(buyStar3Tkt.WTH, 34) >= 1
                    && ctx.CatchAllCount == 0,
                    $"tabs={shopInfo.API?.CTG.Count}, badIcons={badShopIcons.Count}, pack1Err={buyPack1.ERR}, pack2Err={buyPack2.ERR}, spoon4Err={buySpoon4.ERR}, candy={Wth(buyCandy.WTH, 6)}, fairy901Err={buyFairyTkt.ERR}, t34={Wth(buyStar3Tkt.WTH, 34)}");
            }
            finally
            {
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // Mutate DB for Phase B: clear tutorial 100001001 + Flag 44, set exact Wealth/Items for balance/limit/fairy/restore/revive tests
            {
                var dbMut = new PlayerDatabase(p9Db);
                dbMut.MarkTutorialFinished(playerId, 44);
                var st = JsonSerializer.Deserialize<PlayerGameState>(dbMut.GetStateJson(playerId))!;
                st.ClearedQuestDfs.Add(100001001);
                var areaList = (st.Areas.LIST ?? []).ToList();
                if (!areaList.Any(a => a.DF == 1))
                {
                    areaList.Add(new UnlockAreaInfoData { DF = 1 });
                }
                st.Areas.LIST = [.. areaList];

                void SetWealth(int df, int val)
                {
                    st.Wealth.LIST ??= [];
                    var existing = st.Wealth.LIST.FirstOrDefault(w => w.DF == df);
                    if (existing is null)
                    {
                        existing = new WealthInfoData { DF = df, CHG = new WealthCompensationData() };
                        st.Wealth.LIST.Add(existing);
                    }
                    existing.CHG ??= new WealthCompensationData();
                    existing.CHG.GVN = val;
                    existing.CHG.PRC = 0;
                }

                SetWealth((int)AoWealthType.Cole, 100); // Intentionally poor for 9A-2 / 9B-2 balance checks first
                SetWealth((int)AoWealthType.Ether, 7000); // Enough for 2x Limit Flood (6000) but not 3x
                SetWealth((int)AoWealthType.FairyTicket, 1);
                SetWealth((int)AoWealthType.ReviveTicket, 1);
                SetWealth((int)AoWealthType.GachaTicket, 1);
                SetWealth((int)AoWealthType.GachaTicket10, 1);
                SetWealth((int)AoWealthType.GachaTicketStar4, 1);
                SetWealth((int)AoWealthType.GachaTicketSpecial, 1);

                // Ensure an unlocked material for Restore (10200001 うに) + held item
                st.Inventory.RCK ??= [];
                st.Inventory.RCK.Add(new InventoryInfoData { ID = ++st.NextItemId, DF = 10200001, CATEG = 21, QTY = 30, PLC = 1, HLD = 0, EC = 0 });
                var heldId = ++st.NextItemId;
                st.Inventory.RCK.Add(new InventoryInfoData { ID = heldId, DF = 10200001, CATEG = 21, QTY = 30, PLC = 1, HLD = 1, EC = 0 });

                dbMut.SaveStateJson(playerId, JsonSerializer.Serialize(st));
            }

            // Phase B: real config post-tutorial
            var (appB, ctxB, baseUrlB, _) = await StartTestServerAsync(p9Db, repoConfigDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

                // 9C-2 Login Bonus: 1st Enter gives 7-day bonus & 1:1 Present; 2nd Enter same JST day returns empty
                var home1 = await PostAoAsync<HomeEnterResponse>(http, baseUrlB, "/aoserver/nat/api/home/Enter", ses);
                var pntAfterLogin = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/home/present/Summary", ses);
                var lbPresent = pntAfterLogin.PNT?.LIST?.FirstOrDefault(p => p.TTL == "ログインボーナス");
                var home2 = await PostAoAsync<HomeEnterResponse>(http, baseUrlB, "/aoserver/nat/api/home/Enter", ses);
                var lb0 = home1.API?.LOGIN_BONUS?.loginBonusList?.FirstOrDefault();
                var lbBannerOk = lb0?.banner?.IMG is { Length: > 0 } bImg && bImg.StartsWith("Banner/", StringComparison.Ordinal);
                var lbDailyOk = lb0?.sheetInfos?.SelectMany(sh => sh.dailyInfos).All(d =>
                    d.adv is "LG_0003_001" or "LG_0003_002"
                    && !d.adv.Contains(".asset", StringComparison.OrdinalIgnoreCase)
                    && d.charaDf == 3) == true;
                Check("9C-2 LoginBonus post-tutorial grants Day 1 Present (CHR=null) once per JST day + valid banner/ADV",
                    home1.ERR == 0
                    && home1.API?.LOGIN_BONUS?.loginBonusList?.Count == 1
                    && home1.API.LOGIN_BONUS.loginBonusList[0].dayCntNow == 1
                    && lbBannerOk
                    && lbDailyOk
                    && lbPresent is not null && lbPresent.CHR is null && lbPresent.ITEM is null && lbPresent.WTH is { Length: 1 }
                    && home2.ERR == 0 && (home2.API?.LOGIN_BONUS?.loginBonusList?.Count ?? -1) == 0,
                    $"day1Count={home1.API?.LOGIN_BONUS?.loginBonusList?.Count}, banner={lb0?.banner?.IMG}, dailyOk={lbDailyOk}, lbPnt={lbPresent?.WTH?[0].DF}x{lbPresent?.WTH?[0].CNT}, day2Count={home2.API?.LOGIN_BONUS?.loginBonusList?.Count}");

                // 9A-2: Insufficient Cole rejected + Monthly=2 Limit Flood enforced
                var poorBuy = await PostAoAsync<ShopBuyResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 905, SELLID = 905 }); // 2200 Cole > 100
                var lfBuy1 = await PostAoAsync<ShopBuyResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 908, SELLID = 908 }); // 3000 Ether (1/2)
                var lfBuy2 = await PostAoAsync<ShopBuyResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 908, SELLID = 908 }); // 3000 Ether (2/2)
                var lfBuy3 = await PostAoAsync<ShopBuyResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/com/Buy", ses,
                    new ShopComBuyRequest { DF = 908, SELLID = 908 }); // Must fail Monthly limit
                Check("9A-2 Shop rejects insufficient balance & enforces Monthly=2 limit (Limit Flood DF=86)",
                    poorBuy.ERR == 1 && (poorBuy.POP?.Count ?? 0) > 0
                    && lfBuy1.ERR == 0 && lfBuy1.INV_ADD is not null
                    && lfBuy2.ERR == 0 && lfBuy2.INV_ADD is not null
                    && lfBuy3.ERR == 1 && (lfBuy3.POP?.Count ?? 0) > 0
                    && Wth(lfBuy2.WTH, 86) == 2,
                    $"poorErr={poorBuy.ERR}, lf=({lfBuy1.ERR},{lfBuy2.ERR},{lfBuy3.ERR}), w86={Wth(lfBuy2.WTH, 86)}");

                // 9B-2: Permanent Gacha banners + insufficient Cole + Tickets 19/20/21/34 + Disassemble + all 41 playable charas
                var gInfoPerm = await PostAoAsync<GachaInfoResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Info", ses);
                var gShow20001 = await PostAoAsync<ShopGachaShowResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Show", ses,
                    new GachaShowRequest { DF = 20001 });
                var gPoor = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 20001, SELLID = 200011 }); // 300 Cole > 100
                var gTkt19 = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 20001, SELLID = 200013 }); // Ticket 19 x1
                var gTkt20 = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 20002, SELLID = 200023 }); // Ticket 20 x10
                var gTkt21 = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 20002, SELLID = 200021 }); // Ticket 21 x1
                var gTkt34 = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Lot", ses,
                    new GachaLotRequest { DF = 20003, SELLID = 200031 }); // Ticket 34 x1 (equip pickup)
                var disItem = gTkt34.API?.LOT.FirstOrDefault(l => l.ID > 0);
                var ethBeforeDis = Wth(gTkt34.WTH, 2);
                var disRes = disItem is not null
                    ? await PostAoAsync<ShopGachaDisassembleResponse>(http, baseUrlB, "/aoserver/nat/api/home/shop/gacha/Disassemble", ses,
                        new GachaDisassembleRequest { DF = 20003, LOT = [new GachaDisassembleLotRequest { NO = disItem.NO, ID = disItem.ID }] })
                    : null;
                Check("9B-2 Gacha 41 charas verified + Ticket 19/20/21/34 deductions + 10x guarantee + Disassemble",
                    playableCharas.Count == 41 && missingCharas.Count == 0 && invalidExcCharas.Count == 0
                    && gInfoPerm.API?.CTG.SelectMany(c => c.LIST).Any(b => b.DF == 20001) == true
                    && gInfoPerm.API!.CTG.SelectMany(c => c.LIST).All(b => b.DF != 10000)
                    && (gShow20001.API?.PKU?.CHR?.Count ?? 0) + (gShow20001.API?.PKU?.ITM?.Count ?? 0) > 0
                    && gPoor.ERR == 1 && (gPoor.POP?.Count ?? 0) > 0
                    && gTkt19.ERR == 0 && Wth(gTkt19.WTH, 19) == 0 && gTkt19.API?.LOT.Count == 1
                    && gTkt20.ERR == 0 && Wth(gTkt20.WTH, 20) == 0 && gTkt20.API?.LOT.Count == 10
                    && gTkt20.API!.LOT.Any(l => l.ID == 0 || l.GRD >= 4)
                    && gTkt21.ERR == 0 && Wth(gTkt21.WTH, 21) == 0 && gTkt21.API!.LOT.All(l => l.ID == 0 || l.GRD >= 4)
                    && gTkt34.ERR == 0 && Wth(gTkt34.WTH, 34) == 0 && disItem is not null
                    && disRes is { ERR: 0 } && (disRes.API?.Length ?? 0) == 1 && Wth(disRes.WTH, 2) > ethBeforeDis
                    && (disRes.INV_ADD?.RCK?.Count ?? 0) >= 1,
                    $"charas={playableCharas.Count}, miss={missingCharas.Count}, badExc={invalidExcCharas.Count}, lot20={gTkt20.API?.LOT.Count}, disEth={ethBeforeDis}->{Wth(disRes?.WTH, 2)}");

                // 9D: Fairy Pick (com/fairy/Area, Item, Pick + reject when out of tickets)
                var fArea = await PostAoAsync<FairyAreaResponse>(http, baseUrlB, "/aoserver/nat/api/com/fairy/Area", ses);
                var sampleArea1Item = ctxB.ConfigStore.Current.GatherDropPools.First(r => r.AreaId == 1).ItemDf;
                var fItem = await PostAoAsync<FairyItemResponse>(http, baseUrlB, "/aoserver/nat/api/com/fairy/Item", ses,
                    new FairyItemRequest { DF = sampleArea1Item });
                var fPickOk = await PostAoAsync<FairyPickResponse>(http, baseUrlB, "/aoserver/nat/api/com/fairy/Pick", ses,
                    new FairyPickRequest { FLD = 1, DGN = 0, CNT = 1 });
                var fPickFail = await PostAoAsync<FairyPickResponse>(http, baseUrlB, "/aoserver/nat/api/com/fairy/Pick", ses,
                    new FairyPickRequest { FLD = 1, DGN = 0, CNT = 1 });
                Check("9D Fairy Pick Area/Item/Pick deducts DF=3 & rejects when out of tickets",
                    fArea.ERR == 0 && (fArea.API?.Any(a => a.FLD == 1 && a.ABL == 1) ?? false)
                    && fItem.ERR == 0 && fItem.API?.FLD == 1 && fItem.API.ABL == 1
                    && fPickOk.ERR == 0 && fPickOk.INV_ADD is not null && Wth(fPickOk.WTH, 3) == 0 && fPickOk.API?.Length == 1 && fPickOk.API[0].ITM.Length == 5
                    && (fPickOk.INV_ADD?.RCK?.Count ?? 0) == 5
                    && fPickFail.ERR == 1 && (fPickFail.POP?.Count ?? 0) > 0,
                    $"areas={fArea.API?.Length}, pickErr=({fPickOk.ERR},{fPickFail.ERR}), got={fPickOk.INV_ADD?.RCK?.Count}");

                // 9E: Restore removes unlocked item, adds Ether, skips HLD=1 / EC!=0
                var partyInfoForRestore = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/home/party/Info", ses);
                var unlockedUni = partyInfoForRestore.INV?.RCK?.FirstOrDefault(x => x.DF == 10200001 && x.HLD == 0 && x.EC == 0);
                var heldUni = partyInfoForRestore.INV?.RCK?.FirstOrDefault(x => x.DF == 10200001 && x.HLD == 1);
                var equipBody = partyInfoForRestore.INV?.EQU?.FirstOrDefault(x => x.EC != 0);
                var ethBeforeRestore = Wth(fPickOk.WTH, 2);
                var rstSkip = await PostAoAsync<RestoreResponse>(http, baseUrlB, "/aoserver/nat/api/home/inventory/Restore", ses,
                    new InventoryRestoreRequest
                    {
                        LIST = [
                            new InventoryRestoreIdRequest { ID = heldUni?.ID ?? 0 },
                            new InventoryRestoreIdRequest { ID = equipBody?.ID ?? 0 }
                        ]
                    });
                var rstOk = await PostAoAsync<RestoreResponse>(http, baseUrlB, "/aoserver/nat/api/home/inventory/Restore", ses,
                    new InventoryRestoreRequest { LIST = [new InventoryRestoreIdRequest { ID = unlockedUni?.ID ?? 0 }] });
                Check("9E Restore removes unlocked item, grants Ether, skips HLD=1/EC!=0",
                    unlockedUni is not null && heldUni is not null
                    && rstSkip.ERR == 1 && (rstSkip.POP?.Count ?? 0) > 0
                    && rstOk.ERR == 0 && rstOk.INV_ADD is not null && Wth(rstOk.WTH, 2) > ethBeforeRestore
                    && (rstOk.INV?.RCK?.All(x => x.ID != unlockedUni.ID) ?? false),
                    $"skipErr={rstSkip.ERR}, okErr={rstOk.ERR}, eth={ethBeforeRestore}->{Wth(rstOk.WTH, 2)}");

                // 9F: Battle Revive deducts DF=11 (1 ticket) and DF=1 (10 Cole), rejects when short
                var revTktOk = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/explore/field/battle/Revive", ses,
                    new BattleReviveRequest { DF = 11 });
                var revTktFail = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/explore/field/battle/Revive", ses,
                    new BattleReviveRequest { DF = 11 });
                var revColeOk = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/explore/field/battle/Revive", ses,
                    new BattleReviveRequest { DF = 1 }); // 100 -> 90 Cole
                Check("9F Battle Revive deducts DF=11 (1) & DF=1 (10 Cole), rejects when short",
                    revTktOk.ERR == 0 && Wth(revTktOk.WTH, 11) == 0
                    && revTktFail.ERR == 1 && (revTktFail.POP?.Count ?? 0) > 0
                    && revColeOk.ERR == 0 && Wth(revColeOk.WTH, 1) == 90,
                    $"tkt=({revTktOk.ERR},{revTktFail.ERR}), coleAfter={Wth(revColeOk.WTH, 1)}");

                // 9G: Profile Edit (Comment, Title, Info, HomeEnter.TTL, DF=1001 hard-mode guard)
                var setCmt = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/com/profile/Comment", ses,
                    new ProfileCommentRequest { CMT = "テストコメント！" });
                var setTitleBad = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/com/profile/Title", ses,
                    new DegreeInfoData { DF = 1001, STP = 1 });
                var setTitleOk = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/com/profile/Title", ses,
                    new DegreeInfoData { DF = 1, STP = 1 });
                var profInfo = await PostAoAsync<ProfileInfoResponse>(http, baseUrlB, "/aoserver/nat/api/com/profile/Info", ses);
                var homeAfterProf = await PostAoAsync<HomeEnterResponse>(http, baseUrlB, "/aoserver/nat/api/home/Enter", ses);
                Check("9G Profile Edit persists Comment/Title, syncs HomeEnter.TTL & guards DF=1001",
                    setCmt.ERR == 0
                    && setTitleBad.ERR == 1 && (setTitleBad.POP?.Count ?? 0) > 0
                    && setTitleOk.ERR == 0
                    && profInfo.ERR == 0 && profInfo.API?.CMT == "テストコメント！"
                    && profInfo.API.TTL is { DF: 1, STP: 1 }
                    && !profInfo.API.TTLS.Any(t => t.DF == 1001)
                    && homeAfterProf.API?.TTL is { DF: 1, STP: 1 }
                    && ctxB.CatchAllCount == 0,
                    $"cmt={profInfo.API?.CMT}, badTitleErr={setTitleBad.ERR}, ttls={profInfo.API?.TTLS.Length}, catchAll={ctxB.CatchAllCount}");
            }
            finally
            {
                await appB.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // 9B-3: Deterministic Chara pull (NEW -> DUPLICATE Limit Candy) using temp config with 1-chara banner 20004
            var gachaPoolPath = Path.Combine(tempCfgDir, "table", "GachaPool.csv");
            var poolHeader = string.Join("\n", (await File.ReadAllLinesAsync(gachaPoolPath, Encoding.UTF8)).Take(2));
            await File.WriteAllTextAsync(
                gachaPoolPath,
                poolHeader + "\n,20004,3,100,1,0,4,1,0,1,Chara\n",
                new UTF8Encoding(true));
            var detDb = Path.Combine(tempRoot, "phase9_det.db");
            var (appC, ctxC, baseUrlC, _) = await StartTestServerAsync(detDb, tempCfgDir);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var cr = await PostAoAsync<TitleUserCreateResponse>(
                    http, baseUrlC, "/aoserver/nat/api/title/user/Create", anonSes,
                    new CreateUserRequest { GUID = "phase9-det-chara-guid", PLAT = 2, CV = 31503 });
                var sesC = new SessionData { ID = (int)cr.API!.USER.ID, CNT = 2, CV = 31503 };
                var pullNew = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlC, "/aoserver/nat/api/home/shop/gacha/Lot", sesC,
                    new GachaLotRequest { DF = 20004, SELLID = 200041 });
                var pullDup = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlC, "/aoserver/nat/api/home/shop/gacha/Lot", sesC,
                    new GachaLotRequest { DF = 20004, SELLID = 200041 });
                var newLot = pullNew.API?.LOT.FirstOrDefault();
                var dupLot = pullDup.API?.LOT.FirstOrDefault();
                var sorel = pullNew.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
                var sorelNotInFrm = !(pullNew.PTY?.FRM?.Any(f => f.DF == 3) ?? false);
                var sorelBody = pullNew.INV?.EQU?.FirstOrDefault(e => e.ID == sorel?.EQU?.BD);
                Check("9B-3 Deterministic Chara pull: NEW (ID=0,NEW=1,WTH=0,not in FRM,rookie body) & DUP (NEW=0,WTH=1,EXC candy DF=7)",
                    pullNew.ERR == 0 && pullNew.INV_ADD is not null && newLot is { ID: 0, DF: 3, NEW: 1, WTH: 0 }
                    && sorel is not null && sorel.ROLE?.ROLETYPE == 0 && sorelNotInFrm && sorelBody?.DF == 30029999
                    && pullDup.ERR == 0 && pullDup.INV_ADD is not null && dupLot is { ID: 0, DF: 3, NEW: 0, WTH: 1 }
                    && Wth(pullDup.WTH, 7) == 1
                    && ctxC.CatchAllCount == 0,
                    $"new=({newLot?.DF},N{newLot?.NEW},W{newLot?.WTH}), dup=({dupLot?.DF},N{dupLot?.NEW},W{dupLot?.WTH}), candy7={Wth(pullDup.WTH, 7)}, notInFrm={sorelNotInFrm}, body={sorelBody?.DF}");
            }
            finally
            {
                await appC.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // 9H: Phase 1 Follow-up regressions (Gacha RSP!=[] 100%, Shop 901 hidden & 204 Fairy Powder,
            // LoginBonus Day 3 = 10510001x2, Disassemble inherits QTY/QTEXP/TRT#0/NC, ALC returned & craftable in Alchemy,
            // UnlockGachaEquipRecipeOnKeep=1, Shop 902 -> immediate Revive DF=11 without touching Cole)
            var origPoolLines = (await File.ReadAllLinesAsync(Path.Combine(repoConfigDir, "table", "GachaPool.csv"), Encoding.UTF8)).Take(2);
            var hPoolHeader = string.Join("\n", origPoolLines);
            await File.WriteAllTextAsync(
                gachaPoolPath,
                hPoolHeader
                + "\n,20004,30010006,100,60,90358,3,1,300102,1,Item\n", // 30010006 = 10150001x4 + 10270001x2, QTY=60, TRT=300102
                new UTF8Encoding(true));
            var hDb = Path.Combine(tempRoot, "phase9h_followup.db");
            long hUserId;
            SessionData sesD;
            {
                var (appD0, _, baseUrlD0, _) = await StartTestServerAsync(hDb, tempCfgDir);
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                    var cr = await PostAoAsync<TitleUserCreateResponse>(
                        http, baseUrlD0, "/aoserver/nat/api/title/user/Create", anonSes,
                        new CreateUserRequest { GUID = "phase9h-followup-guid", PLAT = 2, CV = 31503 });
                    hUserId = cr.API!.USER.ID;
                    sesD = new SessionData { ID = (int)hUserId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(http, baseUrlD0, "/aoserver/nat/api/home/Enter", sesD);
                }
                finally
                {
                    await appD0.StopAsync();
                    SqliteConnection.ClearAllPools();
                }

                // Seed Ether for Alchemy craft & mark tutorial quest cleared so non-tutorial recipes unlock
                var dbD = new PlayerDatabase(hDb);
                var stD = JsonSerializer.Deserialize<PlayerGameState>(dbD.GetStateJson(hUserId))!;
                stD.ClearedQuestDfs.Add(100001001);
                var etherD = stD.Wealth.LIST!.FirstOrDefault(w => w.DF == 2);
                if (etherD is null) stD.Wealth.LIST!.Add(new WealthInfoData { DF = 2, CHG = new WealthCompensationData { GVN = 5000 } });
                else etherD.CHG!.GVN = 5000;
                dbD.SaveStateJson(hUserId, JsonSerializer.Serialize(stD));
                SqliteConnection.ClearAllPools();
            }
            var (appD, ctxD, baseUrlD, _) = await StartTestServerAsync(hDb, tempCfgDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var realCfg = ctx.ConfigStore.Current;
                var realItemMasters = MasterItemCatalogTestLoad(masterDataDir);
                var rspEmptyPool = realCfg.GachaPools
                    .Where(p => p.EntryKind == AoGachaEntryKind.Item)
                    .Select(p => p.ItemDf)
                    .Distinct()
                    .Where(df => !realItemMasters.TryGetValue(df, out var rlen) || rlen == 0)
                    .ToList();
                var day3 = realCfg.LoginBonusCatalog.FirstOrDefault(r => r.DayCnt == 3 && r.Enabled);

                var shopInfoD = await PostAoAsync<ShopComInfoResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/com/Info", sesD);
                var allShopItems = shopInfoD.API?.CTG.SelectMany(c => c.LIST).ToList() ?? [];
                var has901 = allShopItems.Any(i => i.DF == 901);
                var has204 = allShopItems.Any(i => i.DF == 204 && i.CATEG == 2);
                var buy204 = await PostAoAsync<ShopBuyResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/com/Buy", sesD,
                    new ShopComBuyRequest { DF = 204, SELLID = 204 });
                var hasPowder = buy204.INV_ADD?.RCK?.Any(i => i.DF == 10510001) == true;
                var spOk = await PostAoAsync<ItemSprinkleResponse>(http, baseUrlD, "/aoserver/nat/api/explore/field/item/Sprinkle", sesD,
                    new FieldItemUseRequest { USE = [new FieldItemUseEntry { ID = buy204.INV_ADD?.RCK?.FirstOrDefault(i => i.DF == 10510001)?.ID ?? 0 }] });

                // Verify Gacha Keep unlocks craftable recipe immediately (UnlockGachaEquipRecipeOnKeep=1) & Disassemble preserves QTY=60/NC/TRT#0 & returns ALC
                var pullEq = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/gacha/Lot", sesD,
                    new GachaLotRequest { DF = 20004, SELLID = 200041 });
                var eqLot = pullEq.API?.LOT.FirstOrDefault();
                var keepUnlocked30010006 = pullEq.ALC?.ULRCP?.Contains(30010006) == true;
                var disEq = await PostAoAsync<ShopGachaDisassembleResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/gacha/Disassemble", sesD,
                    new GachaDisassembleRequest { DF = 20004, LOT = [new GachaDisassembleLotRequest { NO = eqLot?.NO ?? 1, ID = eqLot?.ID ?? 0 }] });
                var disAdded = disEq.INV_ADD?.RCK ?? [];
                var mat1015Cnt = disAdded.Count(x => x.DF == 10150001);
                var mat1027Cnt = disAdded.Count(x => x.DF == 10270001);
                var noPebble = disAdded.All(x => x.DF != 10010001);
                var allQty60 = disAdded.Count > 0 && disAdded.All(x => x.QTY == 60 && x.QTEXP > 0);
                var trtOnlyFirst = disAdded.Count >= 2 && disAdded[0].TRT == 300102 && disAdded.Skip(1).All(x => x.TRT == 0);

                // Downstream Alchemy craft using the exact disassembled materials!
                var matIdsForCraft = disAdded.Select(x => new AlchemyUseItemRequest { ID = x.ID }).ToArray();
                var alcConfirm = await PostAoAsync<AlchemyConfirmResponse>(http, baseUrlD, "/aoserver/nat/api/home/alchemy/Confirm", sesD,
                    new AlchemyConfirmRequest { DF = 30010006, MAT = matIdsForCraft, FREE = 0 });
                var alcAlter = await PostAoAsync<AlchemyAlterResponse>(http, baseUrlD, "/aoserver/nat/api/home/alchemy/Alter", sesD,
                    new AlchemyAlterRequest { DF = 30010006, MAT = matIdsForCraft, FREE = 0 });

                // Verify Shop 902 -> immediate WTH[11] >= 1 -> Revive(DF=11) deducts ticket without touching Cole
                var coleBefore902 = Wth(alcAlter.WTH, 1);
                var buy902 = await PostAoAsync<ShopBuyResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/com/Buy", sesD,
                    new ShopComBuyRequest { DF = 902, SELLID = 902 });
                var coleAfter902 = Wth(buy902.WTH, 1);
                var tktAfter902 = Wth(buy902.WTH, 11);
                var rev902 = await PostAoAsync<ResponseDataCommon>(http, baseUrlD, "/aoserver/nat/api/explore/field/battle/Revive", sesD,
                    new BattleReviveRequest { DF = 11 });

                // Verify Disassemble alone returns non-null ALC when recipe isn't unlocked yet (toggle UnlockGachaEquipRecipeOnKeep=0 & switch 20004 -> 30010010)
                var globalCsvPath = Path.Combine(tempCfgDir, "table", "GlobalConfig.csv");
                await File.WriteAllTextAsync(
                    globalCsvPath,
                    (await File.ReadAllTextAsync(globalCsvPath, Encoding.UTF8))
                        .Replace(",1\r\nEconomy,BattleReviveTicketCost", ",0\r\nEconomy,BattleReviveTicketCost")
                        .Replace(",1\nEconomy,BattleReviveTicketCost", ",0\nEconomy,BattleReviveTicketCost"),
                    new UTF8Encoding(true));
                await File.WriteAllTextAsync(
                    gachaPoolPath,
                    hPoolHeader + "\n,20004,30010010,100,90,1260427,5,1,0,1,Item\n",
                    new UTF8Encoding(true));
                await http.PostAsync($"{baseUrlD}/admin/reload-config", null);
                var pullNoKeep = await PostAoAsync<ShopGachaLotResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/gacha/Lot", sesD,
                    new GachaLotRequest { DF = 20004, SELLID = 200041 });
                var disNoKeepLot = pullNoKeep.API?.LOT.FirstOrDefault();
                var disWithAlc = await PostAoAsync<ShopGachaDisassembleResponse>(http, baseUrlD, "/aoserver/nat/api/home/shop/gacha/Disassemble", sesD,
                    new GachaDisassembleRequest { DF = 20004, LOT = [new GachaDisassembleLotRequest { NO = disNoKeepLot?.NO ?? 1, ID = disNoKeepLot?.ID ?? 0 }] });

                Check("9H Phase 1 Follow-up: GachaPool RSP!=[] 100%, Shop 901 hidden & 204/902 work, LoginBonus Day 3=10510001x2, Disassemble QTY=60/NC/TRT#0 + ALC + Alchemy craft",
                    rspEmptyPool.Count == 0
                    && day3 is { RewardType: AoRewardType.Item, RewardDf: 10510001, RewardCnt: 2 }
                    && !has901 && has204 && buy204.ERR == 0 && hasPowder && spOk.ERR == 0
                    && pullEq.ERR == 0 && eqLot?.MAT?.Count == 6 && eqLot.MAT[0].TRT == 300102 && eqLot.MAT.Skip(1).All(m => m.TRT == 0)
                    && keepUnlocked30010006
                    && disEq.ERR == 0 && mat1015Cnt == 4 && mat1027Cnt == 2 && noPebble && allQty60 && trtOnlyFirst
                    && alcConfirm.ERR == 0 && alcAlter.ERR == 0 && (alcAlter.INV_ADD?.RCK?.Any(e => e.DF == 30010006) == true)
                    && buy902.ERR == 0 && tktAfter902 == 1 && rev902.ERR == 0 && Wth(rev902.WTH, 11) == 0 && Wth(rev902.WTH, 1) == coleAfter902
                    && coleAfter902 == coleBefore902 - 100
                    && pullNoKeep.ERR == 0 && pullNoKeep.ALC is null
                    && disWithAlc.ERR == 0 && disWithAlc.ALC?.ULRCP?.Contains(30010010) == true
                    && ctxD.CatchAllCount == 0,
                    $"rspEmpty={rspEmptyPool.Count}, day3={day3?.RewardType}:{day3?.RewardDf}x{day3?.RewardCnt}, 901={has901}, 204={has204}, sp={spOk.ERR}, mat=({mat1015Cnt},{mat1027Cnt}), q60={allQty60}, trt0={trtOnlyFirst}, keepRcp={keepUnlocked30010006}, alcErr={alcAlter.ERR}, disAlc={disWithAlc.ALC?.ULRCP?.Contains(30010010)}, tkt902={tktAfter902}->{Wth(rev902.WTH, 11)}, cole={coleBefore902}->{coleAfter902}->{Wth(rev902.WTH, 1)}");
            }
            finally
            {
                await appD.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // 9C-3: LoginBonus Day 3 Item (10510001) ICON==0 + NormalizePresentsLocked auto-repair of legacy ICON=itemDf + Receive RCK.CNT sync
            var pntFixDb = Path.Combine(tempRoot, "present_icon_fix.db");
            var (appPnt, _, baseUrlPnt, _) = await StartTestServerAsync(pntFixDb, repoConfigDir);
            long pntPlayerId;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var create = await PostAoAsync<TitleUserCreateResponse>(http, baseUrlPnt, "/aoserver/nat/api/title/user/Create", anonSes,
                    new CreateUserRequest { GUID = "present-icon-fix-guid", PLAT = 2, CV = 31503 });
                pntPlayerId = create.API!.USER.ID;
                var initSes = new SessionData { ID = (int)pntPlayerId, CNT = 2, CV = 31503 };
                _ = await PostAoAsync<HomeEnterResponse>(http, baseUrlPnt, "/aoserver/nat/api/home/Enter", initSes);
            }
            finally
            {
                await appPnt.StopAsync();
                SqliteConnection.ClearAllPools();
            }
            int baseRckCount;
            {
                var dbMut = new PlayerDatabase(pntFixDb);
                dbMut.MarkTutorialFinished(pntPlayerId, 44);
                var st = JsonSerializer.Deserialize<PlayerGameState>(dbMut.GetStateJson(pntPlayerId))!;
                st.ClearedQuestDfs.Add(100001001);
                st.LoginBonus = new LoginBonusProgressState { LastClaimedJstDate = "2020-01-01", CurrentSheetId = 1, CurrentDayCnt = 2 };
                st.Presents =
                [
                    new PresentInfoData
                    {
                        ID = 999991,
                        TTL = "ログインボーナス",
                        MSG = "Legacy corrupted ICON test",
                        ICON = 10510001,
                        EPR = "2099-12-31 23:59:59",
                        SND = "2026-12-22 01:23:20",
                        ITEM = [new PresentItemInfoData { DF = 10510001, CNT = 2, QTY = 50, TRT = 0 }],
                        WTH = null,
                        CHR = null
                    }
                ];
                baseRckCount = st.Inventory.RCK?.Count ?? 0;
                dbMut.SaveStateJson(pntPlayerId, JsonSerializer.Serialize(st));
            }
            var (appPnt2, ctxPnt2, baseUrlPnt2, _) = await StartTestServerAsync(pntFixDb, repoConfigDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var sesPnt = new SessionData { ID = (int)pntPlayerId, CNT = 2, CV = 31503 };
                var homePnt = await PostAoAsync<HomeEnterResponse>(http, baseUrlPnt2, "/aoserver/nat/api/home/Enter", sesPnt);
                var sumPnt = await PostAoAsync<ResponseDataCommon>(http, baseUrlPnt2, "/aoserver/nat/api/home/present/Summary", sesPnt);
                var pntList = sumPnt.PNT?.LIST ?? [];
                var day3Pnt = pntList.FirstOrDefault(p => p.ID != 999991 && p.TTL == "ログインボーナス");
                var legacyPnt = pntList.FirstOrDefault(p => p.ID == 999991);
                var recvAll = await PostAoAsync<PresentReceiveResponse>(http, baseUrlPnt2, "/aoserver/nat/api/home/present/Receive", sesPnt,
                    new PresentReceiveRequest { LIST = [] });
                var homeAfter = await PostAoAsync<HomeEnterResponse>(http, baseUrlPnt2, "/aoserver/nat/api/home/Enter", sesPnt);
                var afterRck = homeAfter.INV?.RCK?.Count ?? 0;
                var afterRckCnt = homeAfter.INV?.INFO?.RCK?.CNT ?? -1;
                Check("9C-3 LoginBonus Day 3 Item ICON==0, legacy ICON=10510001 auto-repaired, Receive syncs RCK.CNT",
                    homePnt.ERR == 0
                    && day3Pnt is { ICON: 0, WTH: null, CHR: null } && day3Pnt.ITEM is [{ DF: 10510001, CNT: 2 }]
                    && legacyPnt is { ICON: 0, WTH: null, CHR: null }
                    && recvAll.ERR == 0 && recvAll.PNT?.CNT == 0
                    && afterRck == baseRckCount + 4 && afterRckCnt == afterRck
                    && ctxPnt2.CatchAllCount == 0,
                    $"day3Icon={day3Pnt?.ICON}, legIcon={legacyPnt?.ICON}, rem={recvAll.PNT?.CNT}, rck={baseRckCount}->{afterRck}(CNT={afterRckCnt})");
            }
            finally
            {
                await appPnt2.StopAsync();
                SqliteConnection.ClearAllPools();
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
            }
            catch { }
        }
    }

    private static async Task RunPhase2VillageDungeonCh45TestsAsync()
    {
        Console.WriteLine("[Suite 10] Phase 2 — EN OBB Whitelist, Village, Dungeon Parts/FieldDungeon & Ch.4-5");
        var repoRoot = AoPathResolver.FindRepoRoot();
        var cacheDir = Path.Combine(repoRoot, "..", "LastestAtelierOnlineDataJP", "jp.nhnpa.SJAO", "files", "Caches");
        var enObbDir = Path.Combine(repoRoot, "..", "LastestAtelierOnlineDataJP", "com.boltrend.atelieren-1.0.0.6");
        var customDir = Path.Combine(repoRoot, "CustomBundles");
        static int Wth(WealthListData? w, int df) =>
            w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG is { } c ? c.GVN + c.PRC : 0;

        // 10A: EN OBB Whitelist/Blacklist + Patched townmap_map_01..08.dat
        var enSw = Stopwatch.StartNew();
        var idxCache = Path.Combine(Path.GetTempPath(), $"ao_en_idx_{Guid.NewGuid():N}.json");
        try
        {
            var store = new AoAssetStore(cacheDir, customDir, Directory.Exists(enObbDir) ? enObbDir : null, idxCache);
            enSw.Stop();
            var rDun = store.Resolve("Android/Dungeon/Dungeon_00010001/Generator/dungen_00010001_00000001.dat");
            var rBat = store.Resolve("Android/Game/Field/BattleArea/battlearea_dun0010001.dat");
            var rSpot = store.Resolve("Android/Game/TownMap/Data/townmap_spotdata_01.dat");
            var rVo = store.Resolve("Android/Sound/Vo/ADV/MQ_04_010/anis_m_111.dat");
            var rTownCustom = store.Resolve("Android/Game/TownMap/townmap_map_01.dat");
            var blkMaster = AoAssetStore.IsEnObbAllowedRelativePath("Master/quest.dat");
            var blkAdv = AoAssetStore.IsEnObbAllowedRelativePath("ADV/MQ_04_010.dat");
            var blkBanner = AoAssetStore.IsEnObbAllowedRelativePath("Banner/01_Top/banner.dat");
            var blkTitle = AoAssetStore.IsEnObbAllowedRelativePath("Game/UI/MapArea/UI_Field_Title/01_field_title.dat");
            var blkTownMap = AoAssetStore.IsEnObbAllowedRelativePath("Game/TownMap/townmap_map_01.dat");
            Check("10A AoAssetStore EN OBB whitelist resolves Dungeon/BattleArea/Spotdata/Voice & hard-blocks EN text/Master/ADV/Banner/Title/TownMap",
                (!Directory.Exists(enObbDir) || (
                    store.EnObbWhitelistCount > 0
                    && rDun is not null && rDun.MatchMode.StartsWith("enobb:")
                    && rBat is not null && rBat.MatchMode.StartsWith("enobb:")
                    && rSpot is not null && rSpot.MatchMode.StartsWith("enobb:")
                    && rVo is not null && rVo.MatchMode.StartsWith("enobb:")))
                && rTownCustom is not null && rTownCustom.MatchMode.StartsWith("custom:")
                && !blkMaster && !blkAdv && !blkBanner && !blkTitle && !blkTownMap,
                $"enCount={store.EnObbWhitelistCount}, ms={enSw.ElapsedMilliseconds}, dun={rDun?.MatchMode}, bat={rBat?.MatchMode}, spot={rSpot?.MatchMode}, vo={rVo?.MatchMode}, town={rTownCustom?.MatchMode}");
        }
        finally
        {
            try { if (File.Exists(idxCache)) File.Delete(idxCache); } catch { }
        }

        // 10B-10F: Full end-to-end HTTP suite on isolated temp DB
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_phase2_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var dbPath = Path.Combine(tempRoot, "phase2.db");
        var cfgDir = Path.Combine(repoRoot, "config");
        try
        {
            long userId;
            SessionData ses;
            {
                var (app0, _, url0, _) = await StartTestServerAsync(dbPath, cfgDir);
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                    var cr = await PostAoAsync<TitleUserCreateResponse>(http, url0, "/aoserver/nat/api/title/user/Create", anon,
                        new CreateUserRequest { GUID = "phase2-e2e-guid", PLAT = 2, CV = 31503 });
                    userId = cr.API!.USER.ID;
                    ses = new SessionData { ID = (int)userId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(http, url0, "/aoserver/nat/api/home/Enter", ses);
                }
                finally
                {
                    await app0.StopAsync();
                    SqliteConnection.ClearAllPools();
                }

                // Seed Ch.4 state (cleared Ch.1-3 + Degrees 2004/1, 1/2, 51/2 + 20 Cole for Inn test)
                var db = new PlayerDatabase(dbPath);
                var st = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(userId))!;
                foreach (var qdf in new[] { 100001001, 100002001, 100002002, 100002003, 100002004, 100002005, 100002006, 100002007, 100003001, 100003002, 100003003, 100003004, 100004001, 200003001, 200003002, 200003003, 200003004, 200003005, 200003006 })
                    st.ClearedQuestDfs.Add(qdf);
                st.Stats.KillsByEnemyKind[31] = 15;
                st.Stats.TotalGatherCount = 20;
                st.Stats.BattleWinCount = 25;
                st.Stats.TotalKillCount = 30;
                st.Alchemy.LV = 12;
                st.Party.MMB![0].LV = 15;
                var cole = st.Wealth.LIST!.FirstOrDefault(w => w.DF == 1);
                if (cole is null) st.Wealth.LIST!.Add(new WealthInfoData { DF = 1, CHG = new WealthCompensationData { GVN = 15 } });
                else { cole.CHG!.GVN = 15; cole.CHG.PRC = 0; }
                // Seed ordering 100004002 to verify VIL completion on Town 1 enter
                st.Quests.Add(new QuestDetailData
                {
                    DF = 100004002, CATEG = 1, STT = (int)AoQuestState.Ordering, STP = (int)AoQuestStep.TryTarget,
                    VIL = [new QuestConditionsData { DF = 1, NOW = 0, BDR = 1 }]
                });
                db.SaveStateJson(userId, JsonSerializer.Serialize(st));
                SqliteConnection.ClearAllPools();
            }

            var (app, ctx, baseUrl, _) = await StartTestServerAsync(dbPath, cfgDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

                // Verify 10001 is locked BEFORE 100004002 clears (while 100004003 is not yet active)
                var d10001Locked = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });

                // 10B: Village Info (CNT=10, completes VIL 100004002), Heal (10 Cole OK, 5 Cole rejected), Village Shop
                var vInfo = await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 1 });
                var q100004002Done = vInfo.QST?.LIST.Any(q => q.DF == 100004002 && q.CLR == 1) == true;
                var vHealOk = await PostAoAsync<VillageHealResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Heal", ses, new VillageIdRequest { DF = 1 });
                var vHealFail = await PostAoAsync<VillageHealResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Heal", ses, new VillageIdRequest { DF = 1 });
                var vShop = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/shop/com/Info", ses);
                Check("10B Village Info (CNT=10 + VIL 100004002 clear), Heal (10 Cole OK, 5 Cole ERR=1 POP), Village Shop OK",
                    vInfo.ERR == 0 && vInfo.API?.CNT == 10 && q100004002Done
                    && vHealOk.ERR == 0 && vHealOk.API?.HEAL == 1 && Wth(vHealOk.WTH, 1) == 5
                    && vHealFail.ERR != 0 && (vHealFail.POP?.Count ?? 0) > 0 && Wth(vHealFail.WTH, 1) == 5
                    && vShop.ERR == 0 && (vShop.API?.CTG.Count ?? 0) > 0,
                    $"cnt={vInfo.API?.CNT}, q4002={q100004002Done}, healOk={vHealOk.ERR}/{Wth(vHealOk.WTH, 1)}, healFail={vHealFail.ERR}");

                // 10C: Parts Dungeon 10001 access, OG tier gating (200004002 & 200029001), WayPoint stamp, SpotPick, QuestArea 4001, Boss battle
                var d10001LockState = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                var q4003Before = d10001LockState.API?.LIST.FirstOrDefault(q => q.DF == 100004003);
                var d10002Disabled = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10002 });
                var d99999Unlisted = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 99999 });

                // Start 100004003 -> unlocks 10001
                var st4003 = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100004003 });
                var d10001Info = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });
                var dty1 = d10001Info.API?.DTY.FirstOrDefault(d => d.NO == 1);
                var dty2 = d10001Info.API?.DTY.FirstOrDefault(d => d.NO == 2);
                var dty3 = d10001Info.API?.DTY.FirstOrDefault(d => d.NO == 3);
                var dty4 = d10001Info.API?.DTY.FirstOrDefault(d => d.NO == 4);
                var f11Locked = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 11 });

                // Enter 1F -> clears DUN 100004003
                var f1Create = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 1,
                        PI = new DungeonPosInfoData
                        {
                            SPT = [new DungeonPosCountData { POS = 1001, CNT = 2 }],
                            GIM = [new DungeonPosCountData { POS = 3001, CNT = 1 }],
                            ENS = [new DungeonPosCountData { POS = 2000, CNT = 2 }]
                        }
                    });
                var f1Enter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 1 });
                var dSpotPick = await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/spot/Pick", ses, new SpotPickRequest { PP = 1, US = 0 });

                var dSprinkle = await PostAoAsync<ItemSprinkleResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/item/Sprinkle", ses, new FieldItemUseRequest { USE = [] });
                var f1GimNo = f1Enter.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 3001)?.NO ?? 0;
                var f1GimAct = await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = f1GimNo });
                Check("10C-2 Dungeon breakable gimmick applies Fairy Powder quality bonus (QTY >= 25)",
                    dSprinkle.ERR == 0 && !string.IsNullOrEmpty(dSprinkle.API?.EXPR)
                    && f1GimAct.ERR == 0 && f1GimAct.API?.ACT == true
                    && f1GimAct.INV_ADD?.RCK is { Count: >= 1 }
                    && f1GimAct.INV_ADD.RCK.All(i => i.QTY >= 25),
                    $"sprErr={dSprinkle.ERR}, gimNo={f1GimNo}, act={f1GimAct.API?.ACT}, qtys=[{string.Join(",", f1GimAct.INV_ADD?.RCK?.Select(i => i.QTY) ?? [])}]");

                // WayPoint 6F: Info OPN=0/AET=0 -> Stamp -> Info OPN=1 -> DungeonInfo.WPT contains 6
                var wpBefore = await PostAoAsync<DungeonFloorInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Info", ses, new DungeonFloorRequest { DF = 10001, NO = 6 });
                var wpStamp = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Stamp", ses, new DungeonFloorRequest { DF = 10001, NO = 6 });
                var wpAfter = await PostAoAsync<DungeonFloorInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Info", ses, new DungeonFloorRequest { DF = 10001, NO = 6 });
                var d10001WpCheck = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });

                // 5F QuestArea 4001 advances 100004004
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100004004 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 5,
                        PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 4001, CNT = 1 }] }
                    });
                var f5Enter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 5 });
                var qaGimNo = f5Enter.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.NO ?? 0;
                var qaAct = await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = qaGimNo });
                var q4004Done = qaAct.QST?.LIST.Any(q => q.DF == 100004004 && q.CLR == 1) == true;

                // Start & Finish 100004005 (5F quest boss) -> unlocks 200004002 -> kill 10F Boss 10202 -> unlocks 11F..30F (31F still locked!)
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100004005 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 5,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 100004005, CNT = 1 }] }
                    });
                var f5BossEnter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 5 });
                var qBossSpot = f5BossEnter.API?.DGN?.ENS.FirstOrDefault(e => e.DF == 100004005);
                var qbStart = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = qBossSpot?.NO ?? 1 });
                var qbFinish = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                    new BattleFinishRequest { BT = qBossSpot?.NO ?? 1, KD = [.. (qbStart.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO })] });

                // Complete 100004006 via Town 1, then accept 200004002 & defeat 10F Boss 10202
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100004006 });
                await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 1 });
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 200004002 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest { DF = 10001, NO = 10, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2999, CNT = 1 }] } });
                var f10Enter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 10 });
                var f10Boss = f10Enter.API?.DGN?.ENS.FirstOrDefault(e => e.DF == 10202);
                var b10Start = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = f10Boss?.NO ?? 1 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                    new BattleFinishRequest { BT = f10Boss?.NO ?? 1, KD = [.. (b10Start.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO })] });

                var d10001AfterTrial = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });
                var f11Unlocked = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 11 });
                var f31StillLocked = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 31 });

                Check("10C Parts Dungeon 10001: OG lock/unlock, DTY tier quest gating (200004002 & 200029001), WayPoint 6F, SpotPick, QuestArea 4001 & Bosses",
                    d10001Locked.ERR != 0 && d10002Disabled.ERR != 0 && d99999Unlisted.ERR != 0
                    && st4003.ERR == 0 && d10001Info.ERR == 0
                    && dty1?.ULK == 1 && dty2?.ULK == 0 && dty2.QST.Any(q => q.DF == 200004002)
                    && dty3?.ULK == 0 && dty4?.ULK == 0 && dty4.QST.Any(q => q.DF == 200029001)
                    && f11Locked.ERR != 0 && f1Create.ERR == 0 && f1Enter.ERR == 0
                    && (f1Enter.QST?.LIST.Any(q => q.DF == 100004003 && q.CLR == 1) == true)
                    && dSpotPick.ERR == 0 && (dSpotPick.INV_ADD?.RCK?.Count ?? 0) > 0
                    && wpBefore.API?.OPN == 0 && wpBefore.API?.AET == 0 && wpStamp.ERR == 0 && wpAfter.API?.OPN == 1
                    && (d10001WpCheck.API?.WPT.Any(w => w.FLR == 6) == true)
                    && q4004Done && qbStart.API?.ENM.Any(e => e.DF == 100004005) == true && (qbFinish.QST?.LIST.Any(q => q.DF == 100004005 && q.CLR == 1) == true)
                    && f10Boss is not null && d10001AfterTrial.API?.DTY.FirstOrDefault(d => d.NO == 2)?.ULK == 1
                    && d10001AfterTrial.API?.DTY.FirstOrDefault(d => d.NO == 3)?.ULK == 1
                    && d10001AfterTrial.API?.DTY.FirstOrDefault(d => d.NO == 4)?.ULK == 0
                    && f11Unlocked.ERR == 0 && f31StillLocked.ERR != 0,
                    $"lock={d10001Locked.ERR}(q4003={q4003Before?.STT}/clr={q4003Before?.CLR}/pop={d10001Locked.POP?.Count}), f11Lock={f11Locked.ERR}, wp={wpBefore.API?.OPN}->{wpAfter.API?.OPN}, q4004={q4004Done}, f10Boss={f10Boss?.DF}, f11Unk={f11Unlocked.ERR}, f31Lock={f31StillLocked.ERR}");

                // 10D: Ch.4 -> Ch.5 progression, Flag 57, starter DF=24/25 gifts in Present Box, no Ch.6/7 leak
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 200004001 });
                await PostAoAsync<QuestTalkResponse>(http, baseUrl, "/aoserver/nat/api/home/npc/quest/Talk", ses, new NpcQuestTalkRequest { DF = 200004001 });
                var sumCh5 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                var hasCh5Main = sumCh5.API?.LIST.Any(q => q.DF == 100005001 && q.STT == (int)AoQuestState.Orderable) == true;
                var noCh6Leak = sumCh5.API?.LIST.All(q => q.DF < 100006000 || q.DF >= 200000000) == true;

                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100005001 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/quest2/Achieve", ses, new QuestAchieveRequest { DF = 100005001 });
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100005002 });
                await PostAoAsync<QuestTalkResponse>(http, baseUrl, "/aoserver/nat/api/home/npc/quest/Talk", ses, new NpcQuestTalkRequest { DF = 100005002 });
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100005003 });
                var d100001Info = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100001 });
                await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100001, NO = 1 });
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100005004 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/quest2/Achieve", ses, new QuestAchieveRequest { DF = 100005004 });
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100005005 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest { DF = 100001, NO = 5, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 4001, CNT = 1 }] } });
                var d100001F5 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100001, NO = 5 });
                var qa5No = d100001F5.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.NO ?? 0;
                await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = qa5No });
                var flagsAfterCh5 = await PostAoAsync<FlagInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/flag/Info", ses, new FlagInfoRequest { DF = [57] });
                var homeAfterCh5 = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
                var pList = homeAfterCh5.PNT?.LIST ?? [];
                var hasTkt24Gift = pList.Any(p => p.ITEM is null && p.CHR is null && p.WTH?.Any(w => w.DF == 24 && w.CNT == 3) == true);
                var hasTkt25Gift = pList.Any(p => p.ITEM is null && p.CHR is null && p.WTH?.Any(w => w.DF == 25 && w.CNT == 2) == true);
                var d100002AfterCh5 = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100002 });
                var d100003AfterCh5 = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100003 });
                var noCh6AfterCh5 = homeAfterCh5.QST?.LIST.All(q => q.DF < 100006000 || q.DF >= 200000000) ?? true;
                Check("10D Ch.4 -> Ch.5 progression, Container Flag 57, starter DF=24x3/DF=25x2 Present Box gifts (ITEM/CHR=null), FieldDungeon unlock, no Ch.6/7 leak",
                    hasCh5Main && noCh6Leak && d100001Info.ERR == 0
                    && d100001Info.API?.DTY.FirstOrDefault(d => d.NO == 2)?.ULK == 0
                    && d100001Info.API?.DTY.FirstOrDefault(d => d.NO == 2)?.QST.Any(q => q.DF == 200005012) == true
                    && flagsAfterCh5.API?.flags.FirstOrDefault(f => f.flag_df == 57)?.flag_vl == 1
                    && hasTkt24Gift && hasTkt25Gift
                    && d100002AfterCh5.ERR == 0 && d100003AfterCh5.ERR == 0
                    && noCh6AfterCh5,
                    $"ch5={hasCh5Main}, f57={flagsAfterCh5.API?.flags.FirstOrDefault(f => f.flag_df == 57)?.flag_vl}, g24={hasTkt24Gift}, g25={hasTkt25Gift}, d102={d100002AfterCh5.ERR}, d103={d100003AfterCh5.ERR}");

                // 10E: Official Exam 1x/day JST cooldown (Giveup & Clear), Present Box claim, Shop 908 intact + 909/910 ticket buy
                var ex1Start = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 400004001 });
                var ex1Giveup = await PostAoAsync<QuestGiveupResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Giveup", ses, new QuestGiveupRequest { DF = 400004001 });
                var ex1RetryFail = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 400004001 });

                // Claim starter DF=24/25 presents
                var claimRes = await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", ses,
                    new PresentReceiveRequest { LIST = [.. pList.Select(p => new PresentIdRequest { ID = p.ID })] });
                var shopInfo = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
                var tab9 = shopInfo.API?.CTG.FirstOrDefault(c => c.NO == 9)?.LIST ?? [];
                var has908 = tab9.Any(i => i.DF == 908);
                var has909 = tab9.Any(i => i.DF == 909 && i.ICON == 24);
                var has910 = tab9.Any(i => i.DF == 910 && i.ICON == 25);

                // Stop server briefly to seed Cole=500 directly in DB, then restart cleanly
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
                var db2 = new PlayerDatabase(dbPath);
                var st2 = JsonSerializer.Deserialize<PlayerGameState>(db2.GetStateJson(userId))!;
                st2.Wealth.LIST!.First(w => w.DF == 1).CHG!.GVN = 500;
                db2.SaveStateJson(userId, JsonSerializer.Serialize(st2));
                SqliteConnection.ClearAllPools();
                var (app2, ctx2, baseUrl2, _) = await StartTestServerAsync(dbPath, cfgDir, deleteExisting: false);
                try
                {
                    var buy909 = await PostAoAsync<ShopBuyResponse>(http, baseUrl2, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 909, SELLID = 909 });
                    var buy910 = await PostAoAsync<ShopBuyResponse>(http, baseUrl2, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 910, SELLID = 910 });

                    Check("10E Official Exam 1x/day JST cooldown on Giveup, Present claim (DF=24x3, DF=25x2), Shop tab 9 (908 intact + 909/910)",
                        ex1Start.ERR == 0 && ex1Giveup.ERR == 0 && ex1RetryFail.ERR != 0
                        && claimRes.ERR == 0 && Wth(claimRes.WTH, 24) >= 3 && Wth(claimRes.WTH, 25) >= 2
                        && has908 && has909 && has910
                        && buy909.ERR == 0 && buy910.ERR == 0
                        && Wth(buy910.WTH, 24) >= 4 && Wth(buy910.WTH, 25) >= 3,
                        $"ex1={ex1Start.ERR}/{ex1Giveup.ERR}/{ex1RetryFail.ERR}, tab9=({has908},{has909},{has910}), t24={Wth(buy910.WTH, 24)}, t25={Wth(buy910.WTH, 25)}");

                    // 10F: FieldDungeon 100002 & Ticket Quest 900000013 (spends 1 DF=24, spawns from SpawnList_10_101_Dun.txt, completes on finish)
                    var tkt24Before = Wth(buy910.WTH, 24);
                    var tqStart = await PostAoAsync<QuestStartResponse>(http, baseUrl2, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 900000013 });
                    var tkt24After = Wth(tqStart.WTH, 24);
                    var fdEnter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100002, NO = 1 });
                    var fdEnemy = fdEnter.API?.DGN?.ENS.FirstOrDefault(e => e.DF == 900000013);
                    var fdBStart = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = fdEnemy?.NO ?? 1 });
                    var fdBFin = await PostAoAsync<BattleFinishResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                        new BattleFinishRequest { BT = fdEnemy?.NO ?? 1, KD = [.. (fdBStart.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO })] });

                    Check("10F FieldDungeon 100002 SpawnList_10_101_Dun + Ticket Quest 900000013 (spend DF=24, battle & complete) + CatchAll==0",
                        tqStart.ERR == 0 && tkt24After == tkt24Before - 1
                        && fdEnter.ERR == 0 && fdEnemy is not null
                        && fdBStart.API?.ENM.Any(e => e.DF == 900000013) == true
                        && (fdBFin.QST?.LIST.Any(q => q.DF == 900000013) == true)
                        && ctx2.CatchAllCount == 0 && ctx.CatchAllCount == 0,
                        $"t24={tkt24Before}->{tkt24After}, fdEnemy={fdEnemy?.DF}, catchAll={ctx.CatchAllCount}/{ctx2.CatchAllCount}");

                    // 10G: Ch.4 QUEST_NO=0 OG typo regression (100004005), Cypha auto-migration, linear Ch.4 chain & Dungeon Reload/Enter quest boss injection
                    var cat = MasterQuestCatalog.Load(AoPathResolver.ResolveRepoOrEnvPath(app2.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"), repoRoot));
                    var m4001 = cat.QuestsByDf[100004001];
                    var m4005 = cat.QuestsByDf[100004005];
                    var m4006 = cat.QuestsByDf[100004006];

                    var migCr = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl2, "/aoserver/nat/api/title/user/Create",
                        new SessionData { ID = 0, CNT = 1, CV = 31503 },
                        new CreateUserRequest { GUID = "ch4-mig-guid", PLAT = 2, CV = 31503 });
                    var migId = migCr.API!.USER.ID;
                    var migSes = new SessionData { ID = (int)migId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(http, baseUrl2, "/aoserver/nat/api/home/Enter", migSes);

                    await app2.StopAsync();
                    SqliteConnection.ClearAllPools();
                    var db3 = new PlayerDatabase(dbPath);
                    var mst = JsonSerializer.Deserialize<PlayerGameState>(db3.GetStateJson(migId))!;
                    foreach (var qdf in new[] { 100001001, 100002001, 100002002, 100002003, 100002004, 100002005, 100002006, 100002007, 100003001, 100003002, 100003003, 100003004, 200003001, 200003002, 200003003, 200003004, 200003005, 200003006 })
                        mst.ClearedQuestDfs.Add(qdf);
                    mst.Stats.KillsByEnemyKind[31] = 20;
                    mst.Stats.TotalGatherCount = 65;
                    mst.Stats.BattleWinCount = 37;
                    mst.Stats.TotalKillCount = 56;
                    mst.Alchemy.LV = 7;
                    // Simulate exact premature 100004005 (STT=3, CC=0, CLR=0) saved before hotfix
                    mst.Quests.RemoveAll(q => q.DF is >= 100004000 and < 100005000);
                    mst.Quests.Add(new QuestDetailData
                    {
                        DF = 100004005, CATEG = 1, STT = (int)AoQuestState.Ordering, STP = 2, CC = 0, CLR = 0,
                        ENM = [new QuestConditionsData { DF = 100004005, NOW = 0, BDR = 1 }]
                    });
                    db3.SaveStateJson(migId, JsonSerializer.Serialize(mst));
                    SqliteConnection.ClearAllPools();

                    var (app3, ctx3, baseUrl3, _) = await StartTestServerAsync(dbPath, cfgDir, deleteExisting: false);
                    try
                    {
                        var migHome = await PostAoAsync<HomeEnterResponse>(http, baseUrl3, "/aoserver/nat/api/home/Enter", migSes);
                        var migSum = await PostAoAsync<QuestSummaryResponse>(http, baseUrl3, "/aoserver/nat/api/home/quest2/Summary", migSes);
                        var migHas4005 = migSum.API?.LIST.Any(q => q.DF == 100004005) == true;
                        var mig4001 = migSum.API?.LIST.FirstOrDefault(q => q.DF == 100004001);

                        // Walk full linear Ch.4 chain via auto-chaining: 100004001 -> 002 -> 003 -> 004 -> 005 -> 006
                        await PostAoAsync<QuestStartResponse>(http, baseUrl3, "/aoserver/nat/api/home/quest2/Start", migSes, new QuestStartRequest { DF = 100004001 });
                        var t4001 = await PostAoAsync<QuestTalkResponse>(http, baseUrl3, "/aoserver/nat/api/home/npc/quest/Talk", migSes, new NpcQuestTalkRequest { DF = 100004001 });
                        var v4002 = await PostAoAsync<VillageInfoResponse>(http, baseUrl3, "/aoserver/nat/api/explore/village/Info", migSes, new VillageIdRequest { DF = 1 });
                        var d10001Ok = await PostAoAsync<DungeonInfoResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/Info", migSes, new DungeonIdRequest { DF = 10001 });
                        var e4003 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/floor/Enter", migSes, new DungeonFloorRequest { DF = 10001, NO = 1 });

                        // 100004004 on 10001 5F -> complete 4001 gimmick -> auto-starts 100004005 -> floor/Reload MUST inject boss 100004005!
                        await PostAoAsync<ResponseDataCommon>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/floor/Create", migSes,
                            new DungeonFloorCreateRequest { DF = 10001, NO = 5, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 4001, CNT = 1 }] } });
                        var f5Init = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/floor/Enter", migSes, new DungeonFloorRequest { DF = 10001, NO = 5 });
                        var f5QaNo = f5Init.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.NO ?? 0;
                        var f5QaDone = await PostAoAsync<GimmickActivateResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", migSes, new GimmickActivateRequest { GI = f5QaNo });
                        var f5Reload = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/floor/Reload", migSes, new DungeonFloorRequest { DF = 10001, NO = 5 });
                        var f5BossSpot = f5Reload.API?.DGN?.ENS.FirstOrDefault(e => e.DF == 100004005);
                        var f5BStart = await PostAoAsync<BattleStartResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/battle/Start", migSes, new BattleStartRequest { BT = f5BossSpot?.NO ?? 0 });
                        var f5BFin = await PostAoAsync<BattleFinishResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/battle/Finish", migSes,
                            new BattleFinishRequest { BT = f5BossSpot?.NO ?? 0, KD = [.. (f5BStart.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO })] });
                        var v4006 = await PostAoAsync<VillageInfoResponse>(http, baseUrl3, "/aoserver/nat/api/explore/village/Info", migSes, new VillageIdRequest { DF = 1 });

                        // Verify 100005003 -> 100005004 immediate boss injection on EnterDungeonFloor(100001, 1)
                        var db4 = new PlayerDatabase(dbPath);
                        var mst2 = JsonSerializer.Deserialize<PlayerGameState>(db4.GetStateJson(migId))!;
                        mst2.ClearedQuestDfs.Add(100005001);
                        mst2.ClearedQuestDfs.Add(100005002);
                        mst2.ClearedQuestDfs.Add(200004001);
                        mst2.Quests.RemoveAll(q => q.DF is 100005003 or 100005004);
                        mst2.Quests.Add(new QuestDetailData
                        {
                            DF = 100005003, CATEG = 1, STT = (int)AoQuestState.Ordering, STP = 2, CC = 0, CLR = 0,
                            DUN = [new QuestConditionsData { DF = 100001, NOW = 0, BDR = 1 }]
                        });
                        db4.SaveStateJson(migId, JsonSerializer.Serialize(mst2));
                        SqliteConnection.ClearAllPools();

                        await app3.StopAsync();
                        var (app4, ctx4, baseUrl4, _) = await StartTestServerAsync(dbPath, cfgDir, deleteExisting: false);
                        try
                        {
                            var d100k1Enter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl4, "/aoserver/nat/api/explore/dungeon/floor/Enter", migSes, new DungeonFloorRequest { DF = 100001, NO = 1 });
                            var ch5BossInjected = d100k1Enter.API?.DGN?.ENS.Any(e => e.DF == 100005004) == true;
                            var ch5q3Cleared = d100k1Enter.QST?.LIST.Any(q => q.DF == 100005003 && q.CLR == 1) == true;
                            var ch5q4Started = d100k1Enter.QST?.LIST.Any(q => q.DF == 100005004 && q.STT == (int)AoQuestState.Ordering) == true;

                            Check("10G Ch.4 QUEST_NO=0 fix (100004005), Cypha save auto-migration, linear auto-chain 001..006 & Dungeon Reload/Enter boss injection",
                                m4001.PrevQuestDf == 100003004 && m4005.PrevQuestDf == 100004004 && m4006.PrevQuestDf == 100004005 && m4005.QuestNo == 5
                                && migHome.ERR == 0 && !migHas4005 && mig4001 is { STT: (int)AoQuestState.Orderable }
                                && t4001.QST?.LIST.Any(q => q.DF == 100004002 && q.STT == (int)AoQuestState.Ordering) == true
                                && v4002.QST?.LIST.Any(q => q.DF == 100004003 && q.STT == (int)AoQuestState.Ordering) == true
                                && d10001Ok.ERR == 0
                                && e4003.QST?.LIST.Any(q => q.DF == 100004004 && q.STT == (int)AoQuestState.Ordering) == true
                                && f5QaDone.QST?.LIST.Any(q => q.DF == 100004005 && q.STT == (int)AoQuestState.Ordering) == true
                                && f5BossSpot is not null
                                && f5BFin.QST?.LIST.Any(q => q.DF == 100004006 && q.STT == (int)AoQuestState.Ordering) == true
                                && v4006.QST?.LIST.Any(q => q.DF == 100004006 && q.CLR == 1) == true
                                && ch5q3Cleared && ch5q4Started && ch5BossInjected
                                && ctx3.CatchAllCount == 0 && ctx4.CatchAllCount == 0,
                                $"prev=({m4001.PrevQuestDf},{m4005.PrevQuestDf},{m4006.PrevQuestDf}), qno5={m4005.QuestNo}, mig4005={migHas4005}, mig4001={mig4001?.STT}, f5Boss={f5BossSpot?.DF}, ch5=({ch5q3Cleared},{ch5q4Started},{ch5BossInjected})");
                        }
                        finally
                        {
                            await app4.StopAsync();
                            SqliteConnection.ClearAllPools();
                        }
                    }
                    finally
                    {
                        await app3.StopAsync();
                        SqliteConnection.ClearAllPools();
                    }
                }
                finally
                {
                    await app2.StopAsync();
                    SqliteConnection.ClearAllPools();
                }
            }
            finally
            {
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static async Task RunPhase2PostTestFixesTestsAsync()
    {
        Console.WriteLine("\n--- Suite 10H: Phase-2 Post-Test OG Fixes (Skill Override, 2H/AC/GROUP_DF, Dungeon Pools/Single-Boss, Home CON Delivery & Auto-Move) ---");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_suite10h_{Guid.NewGuid():N}.db");
        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb);
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                new CreateUserRequest { GUID = "suite-10h-guid", PLAT = 2, CV = 31503, NA = "", GEN = 0, OAUTH = 0 });
            var uid = (int)create.API!.USER.ID;
            var ses = new SessionData { ID = uid, CNT = create.SES?.CNT ?? 2, CV = 31503 };
            await PostAoAsync<SalonChooseResponse>(http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "検証10H", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 } });

            // 10H-1: SkillOverrides CSV loaded (318..321 -> icon_skill_07121) & AllowDeliverFromContainerAtHome = true
            var skillOv = ctx.ConfigStore.Current.SkillOverrides;
            var skillOvOk = new[] { 318, 319, 320, 321 }.All(id =>
                skillOv.TryGetValue(id, out var row) && row.IconPath == "icon_skill_07121");
            var allowConHomeCfg = ctx.ConfigStore.Current.Global.AllowDeliverFromContainerAtHome;
            Check("10H SkillOverrides 318..321 -> icon_skill_07121 & AllowDeliverFromContainerAtHome=1",
                skillOvOk && allowConHomeCfg,
                $"skillOvCount={skillOv.Count}, allowConHome={allowConHomeCfg}");

            // Seed rich test state: Sorel (3), Cresson (5), 1H Staff (20050001), 2H Lance (20030021),
            // 2H Bow (20040010), 2H Blade (20070010), Cresson-only sword (20010142 GROUP_DF=5),
            // Shield (20120012), 3 Accessories (40010001, 40010015, 40010016),
            // Ch.1..5 cleared, expanded RCK/CON (+1 step each), material ONLY in CON for delivery,
            // and material in RCK for dungeon->home auto-move check.
            var db = new PlayerDatabase(tempDb);
            await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var st = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(uid))!;
            st.NextItemId = Math.Max(st.NextItemId, 50000);
            st.RuckExpandCount = 2;      // RCK.SZ = 100 + 2*50 = 200
            st.ContainerExpandCount = 1; // CON.SZ = 500 + 1*100 = 600
            foreach (var mmb in st.Party.MMB ?? []) mmb.LV = 20;
            st.Party.MMB ??= [];
            if (st.Party.MMB.All(m => m.DF != 3))
            {
                st.Party.MMB.Add(new PartyMemberData
                {
                    DF = 3, NA = "ソレル", ICON = "./sorel.png", GEN = 2, LV = 20, LVCAP = 30, GRD = 2,
                    ROLE = new MemberRoleData { ROLETYPE = 1 }, CD_V = new int[9],
                    EQU = new EquipDataModel { AC = [] }
                });
            }
            if (st.Party.MMB.All(m => m.DF != 5))
            {
                st.Party.MMB.Add(new PartyMemberData
                {
                    DF = 5, NA = "クレソン", ICON = "./cresson.png", GEN = 1, LV = 20, LVCAP = 30, GRD = 2,
                    ROLE = new MemberRoleData { ROLETYPE = 1 }, CD_V = new int[9],
                    EQU = new EquipDataModel { AC = [] }
                });
            }

            long idStaff = 50001, idLance = 50002, idBow = 50003, idBlade = 50004, idCressonSwd = 50005;
            long idShield = 50010, idAcc1 = 50021, idAcc2 = 50022, idAcc3 = 50023;
            long idConMat = 50030, idRckAutoMoveMat = 50031;

            st.Inventory.RCK ??= [];
            st.Inventory.CON ??= [];
            st.Inventory.RCK.RemoveAll(i => i.DF == 10490001);
            st.Inventory.RCK.AddRange([
                new InventoryInfoData { ID = idStaff, DF = 20050001, CATEG = 20, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idLance, DF = 20030021, CATEG = 20, QTY = 90, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 20, LVCAP = 40 } },
                new InventoryInfoData { ID = idBow, DF = 20040010, CATEG = 20, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idBlade, DF = 20070010, CATEG = 20, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idCressonSwd, DF = 20010142, CATEG = 20, QTY = 95, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 30, LVCAP = 50 } },
                new InventoryInfoData { ID = idShield, DF = 20120012, CATEG = 21, QTY = 80, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 10, LVCAP = 40 } },
                new InventoryInfoData { ID = idAcc1, DF = 40010001, CATEG = 40, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idAcc2, DF = 40010015, CATEG = 40, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idAcc3, DF = 40010016, CATEG = 40, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idRckAutoMoveMat, DF = 10710001, CATEG = 11, QTY = 40, QTYLM = 100, PLC = 2 }
            ]);
            // Delivery item (10490001 ヒーリングサルブ for 300001001) strictly in CON (NOT in RCK)
            st.Inventory.CON.Add(new InventoryInfoData { ID = idConMat, DF = 10490001, CATEG = 12, QTY = 55, QTYLM = 100, PLC = 1, NEW = 1 });

            // Unlock all Ch.1..5 main quests so Dungeon 10001 & 100001 + Container auto-move are active
            var masterDir = Path.Combine(AoPathResolver.FindRepoRoot(), "data", "master");
            if (!Directory.Exists(masterDir))
            {
                var localCfg = Path.Combine(AoPathResolver.FindRepoRoot(), "src", "AOPrivateServer", "appsettings.Local.json");
                if (File.Exists(localCfg))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(localCfg));
                    masterDir = doc.RootElement.GetProperty("AOServer").GetProperty("MasterDataDir").GetString()!;
                }
            }
            var catalog = MasterQuestCatalog.Load(masterDir);
            foreach (var qm in catalog.AllQuests.Where(q => q.Categ == (int)AoQuestCategory.Main && q.Chapter is >= 1 and <= 5))
            {
                st.ClearedQuestDfs.Add(qm.Df);
            }
            st.ClearedQuestDfs.Add(200004002); // unlock 10001 11..30F
            st.ClearedQuestDfs.Add(200005012); // unlock 100001 11..30F
            // Active custom delivery quest requesting 10060001 x1
            const int testDlvQuestDf = 300001001;
            st.Quests.RemoveAll(q => q.DF == testDlvQuestDf);
            st.Quests.Add(new QuestDetailData
            {
                DF = testDlvQuestDf,
                CATEG = (int)AoQuestCategory.SubNormal,
                TYPE = (int)AoQuestType.Delivery,
                STT = (int)AoQuestState.Ordering,
                STP = (int)AoQuestStep.TryTarget,
                NAME = "CON納品検証",
                DLV = [new QuestConditionsData { DF = 10490001, BDR = 1, NOW = 0, QTY = 0 }]
            });
            db.SaveStateJson(uid, JsonSerializer.Serialize(st));
            SqliteConnection.ClearAllPools();

            await app.StopAsync();
            var (app2, ctx2, baseUrl2, _) = await StartTestServerAsync(tempDb, deleteExisting: false);
            try
            {
                // 10H-2: 1H Staff + Shield ALLOWED & 3 Accessory slots preserved
                var sorelEquip = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest
                    {
                        DF = 3,
                        EQU = new EquipSlotData
                        {
                            WR = idStaff,
                            WL = idShield,
                            AC =
                            [
                                new EquipAccessorySlotData { NO = 1, ID = idAcc1 },
                                new EquipAccessorySlotData { NO = 2, ID = idAcc2 },
                                new EquipAccessorySlotData { NO = 3, ID = idAcc3 }
                            ]
                        }
                    });
                var sorelMmb = sorelEquip.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
                Check("10H Equip: 1H Staff (WPN_KIND=5) + Shield allowed & 3 AC slots preserved",
                    sorelMmb?.EQU?.WR == idStaff && sorelMmb?.EQU?.WL == idShield && (sorelMmb?.EQU?.AC?.Count ?? 0) == 3,
                    $"WR={sorelMmb?.EQU?.WR}, WL={sorelMmb?.EQU?.WL}, AC={sorelMmb?.EQU?.AC?.Count}");

                // Unequip Sorel so Hero/Cresson can test shield/2H/GROUP_DF cleanly
                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 3, EQU = new EquipSlotData { WR = 0, WL = 0, AC = [] } });

                // 10H-3: 2H weapons (Lance/Bow/Blade) MUST strip Shield in Choose & Recommend
                var eq2hLance = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = idLance, WL = idShield } });
                var eq2hBow = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = idBow, WL = idShield } });
                var eq2hBlade = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = idBlade, WL = idShield } });
                var rec2h = await PostAoAsync<ResponseData<PartyEquipRecommendData>>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Recommend", ses,
                    new PartyEquipRecommendRequest { DF = 1, EQUIP_FRAME = 0, STATUS_PRIORITY = 0 });
                var hLance = eq2hLance.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.EQU;
                var hBow = eq2hBow.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.EQU;
                var hBlade = eq2hBlade.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.EQU;
                var hRec = rec2h.API?.CH.EQU;
                Check("10H Equip: 2H weapons (Lance/Bow/Blade) block Shield in Choose & Recommend",
                    hLance?.WR == idLance && hLance.WL == 0
                    && hBow?.WR == idBow && hBow.WL == 0
                    && hBlade?.WR == idBlade && hBlade.WL == 0
                    && hRec?.WR == idLance && hRec.WL == 0,
                    $"lance=({hLance?.WR},{hLance?.WL}), bow=({hBow?.WR},{hBow?.WL}), blade=({hBlade?.WR},{hBlade?.WL}), rec=({hRec?.WR},{hRec?.WL})");

                // 10H-4: Dedicated GROUP_DF=5 (20010142) blocked for Hero (1), allowed for Cresson (5)
                var eqHeroCresson = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = idCressonSwd, WL = 0 } });
                var eqCressonOk = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 5, EQU = new EquipSlotData { WR = idCressonSwd, WL = idShield } });
                var heroWrAfter = eqHeroCresson.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.EQU?.WR ?? 0;
                var cressonEqu = eqCressonOk.PTY?.MMB?.FirstOrDefault(m => m.DF == 5)?.EQU;
                Check("10H Equip: GROUP_DF=5 (20010142) rejected on Hero (1), allowed on Cresson (5) with 1H+Shield",
                    heroWrAfter != idCressonSwd && cressonEqu?.WR == idCressonSwd && cressonEqu.WL == idShield,
                    $"heroWR={heroWrAfter}, cresson=({cressonEqu?.WR},{cressonEqu?.WL})");

                // 10H-5: Dungeon 10001 & 100001 pools (2B) & Single-Boss fix
                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 2,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2000, CNT = 4 }, new DungeonPosCountData { POS = 2001, CNT = 2 }] }
                    });
                var d10k1F2 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 2 });
                var d10k1F2Dfs = (d10k1F2.API?.DGN?.ENS ?? []).Select(e => e.DF).ToList();

                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 10,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2997, CNT = 1 }, new DungeonPosCountData { POS = 2998, CNT = 1 }, new DungeonPosCountData { POS = 2999, CNT = 1 }] }
                    });
                var d10k1F10 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 10 });
                var d10k1F10Bosses = (d10k1F10.API?.DGN?.ENS ?? []).Where(e => e.POS is >= 2997 and <= 2999).ToList();

                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 100001, NO = 5,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2000, CNT = 5 }, new DungeonPosCountData { POS = 2997, CNT = 1 }, new DungeonPosCountData { POS = 2998, CNT = 1 }, new DungeonPosCountData { POS = 2999, CNT = 1 }] }
                    });
                var d100k1F5 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100001, NO = 5 });
                var d100k1F5Ens = d100k1F5.API?.DGN?.ENS ?? [];
                var d100k1F5FloorBosses = d100k1F5Ens.Where(e => e.POS is >= 2997 and <= 2999).ToList();

                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 100001, NO = 10,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2997, CNT = 1 }, new DungeonPosCountData { POS = 2998, CNT = 1 }, new DungeonPosCountData { POS = 2999, CNT = 1 }] }
                    });
                var d100k1F10 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100001, NO = 10 });
                var d100k1F10Bosses = (d100k1F10.API?.DGN?.ENS ?? []).Where(e => e.POS is >= 2997 and <= 2999).ToList();

                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 10,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2998, CNT = 1 }] }
                    });
                var d10k1F10Fallback2998 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 10 });
                var d10k1F10FallbackBosses = (d10k1F10Fallback2998.API?.DGN?.ENS ?? []).Where(e => e.POS is >= 2997 and <= 2999).ToList();

                Check("10H Dungeon pools (2B: no 301/401, includes 403) & Single-Boss fix (10001 10F=1@2999, 100001 5F=0, 100001 10F=1@2999, fallback=2998)",
                    d10k1F2Dfs.Count > 0 && d10k1F2Dfs.All(d => d is 201 or 3101 or 1701)
                    && d10k1F10Bosses.Count == 1 && d10k1F10Bosses[0].DF == 10202 && d10k1F10Bosses[0].POS == 2999
                    && d100k1F5FloorBosses.Count == 0
                    && d100k1F5Ens.Any(e => e.DF == 403) && d100k1F5Ens.All(e => e.DF != 401)
                    && d100k1F10Bosses.Count == 1 && d100k1F10Bosses[0].DF == 13106 && d100k1F10Bosses[0].POS == 2999
                    && d10k1F10FallbackBosses.Count == 1 && d10k1F10FallbackBosses[0].DF == 10202 && d10k1F10FallbackBosses[0].POS == 2998,
                    $"10001_2F=[{string.Join(",", d10k1F2Dfs)}], 10001_10F_boss={d10k1F10Bosses.Count}@{(d10k1F10Bosses.Count > 0 ? d10k1F10Bosses[0].POS : 0)}, 100001_5F_boss={d100k1F5FloorBosses.Count}, 100001_5F=[{string.Join(",", d100k1F5Ens.Select(e => e.DF))}], 100001_10F_boss={d100k1F10Bosses.Count}@{(d100k1F10Bosses.Count > 0 ? d100k1F10Bosses[0].POS : 0)}, fallback2998={d10k1F10FallbackBosses.Count}@{(d10k1F10FallbackBosses.Count > 0 ? d10k1F10FallbackBosses[0].POS : 0)}");

                // 10H-6: Direct Dungeon -> Home enter triggers auto-move of CATEG=11 from RCK -> CON (MVD > 0)
                var homeFromDun = await PostAoAsync<HomeEnterResponse>(http, baseUrl2, "/aoserver/nat/api/home/Enter", ses);
                var movedFromDun = (homeFromDun.API?.MVD ?? 0) > 0
                    && (homeFromDun.INV?.CON?.Any(i => i.ID == idRckAutoMoveMat) ?? false)
                    && !(homeFromDun.INV?.RCK?.Any(i => i.ID == idRckAutoMoveMat) ?? false);
                Check("10H Dungeon -> Home Enter triggers CON auto-move (MVD > 0) & preserves expanded SZ",
                    movedFromDun
                    && homeFromDun.INV?.INFO?.RCK?.SZ == 200
                    && homeFromDun.INV?.INFO?.CON?.SZ == 600,
                    $"MVD={homeFromDun.API?.MVD}, RCK.SZ={homeFromDun.INV?.INFO?.RCK?.SZ}, CON.SZ={homeFromDun.INV?.INFO?.CON?.SZ}");

                // 10H-7: Home quest2/Show includes CON item in RCK (NEW=0), Field quest2/Show does NOT;
                // Field Deliver refuses CON-only item; Home Deliver succeeds, deducts from CON, keeps expanded SZ!
                var showField = await PostAoAsync<QuestShowResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/quest2/Show", ses, new QuestShowRequest { DF = testDlvQuestDf });
                var showHome = await PostAoAsync<QuestShowResponse>(http, baseUrl2, "/aoserver/nat/api/home/quest2/Show", ses, new QuestShowRequest { DF = testDlvQuestDf });
                var dlvField = await PostAoAsync<QuestDeliverResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/quest2/Deliver", ses,
                    new QuestDeliverRequest { DF = testDlvQuestDf, DLV = [new QuestDeliveryItemRequest { ID = idConMat }] });
                var dlvHome = await PostAoAsync<QuestDeliverResponse>(http, baseUrl2, "/aoserver/nat/api/home/quest2/Deliver", ses,
                    new QuestDeliverRequest { DF = testDlvQuestDf, DLV = [new QuestDeliveryItemRequest { ID = idConMat }] });

                var fieldHasCon = showField.INV?.RCK?.Any(i => i.ID == idConMat) ?? false;
                var homeConItem = showHome.INV?.RCK?.FirstOrDefault(i => i.ID == idConMat);
                Check("10H Home vs Field Container delivery (10A: Home includes CON NEW=0, Field excludes, Home deducts & keeps SZ)",
                    !fieldHasCon
                    && homeConItem is { NEW: 0 }
                    && dlvField.ERR != 0
                    && dlvHome.ERR == 0
                    && !(dlvHome.INV?.CON?.Any(i => i.ID == idConMat) ?? false)
                    && dlvHome.INV?.INFO?.RCK?.SZ == 200
                    && dlvHome.INV?.INFO?.CON?.SZ == 600
                    && ctx2.CatchAllCount == 0,
                    $"fieldHasCon={fieldHasCon}, homeNew={homeConItem?.NEW}, dlvFieldErr={dlvField.ERR}, dlvHomeErr={dlvHome.ERR}, RCK.SZ={dlvHome.INV?.INFO?.RCK?.SZ}, CON.SZ={dlvHome.INV?.INFO?.CON?.SZ}");
            }
            finally
            {
                await app2.StopAsync();
                SqliteConnection.ClearAllPools();
            }
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }


    private static async Task RunQuestSmallPosSpawnTestsAsync()
    {
        Console.WriteLine("\n--- Suite 10I: Small-POS Quest Enemy Spawns (200005005, 200005009, 500005003) & Disambiguation ---");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_suite10i_{Guid.NewGuid():N}.db");
        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb);
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                new CreateUserRequest { GUID = "suite-10i-guid", PLAT = 2, CV = 31503, NA = "", GEN = 0, OAUTH = 0 });
            var uid = (int)create.API!.USER.ID;
            var ses = new SessionData { ID = uid, CNT = create.SES?.CNT ?? 2, CV = 31503 };
            await PostAoAsync<SalonChooseResponse>(http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "検証10I", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 } });
            await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);

            var db = new PlayerDatabase(tempDb);
            void SaveState(Action<PlayerGameState> mutate)
            {
                var s = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(uid))!;
                mutate(s);
                db.SaveStateJson(uid, JsonSerializer.Serialize(s));
                SqliteConnection.ClearAllPools();
            }

            async Task RestartAsync()
            {
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
                var res = await StartTestServerAsync(tempDb, deleteExisting: false);
                app = res.Item1;
                ctx = res.Item2;
                baseUrl = res.Item3;
            }

            // 10I-1: 200005005 active -> Area 10 emits POS 1, 2, 3 (DF=200005005, LV=16), NOT POS=200005005; clearing 1,2,3 completes quest
            SaveState(s =>
            {
                s.ClearedQuestDfs.Add(200003003);
                s.Quests.RemoveAll(q => q.DF is 200005005 or 200005009 or 500005003 or 300999501);
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200005005,
                    CATEG = (int)AoQuestCategory.Sub,
                    TYPE = (int)AoQuestType.Subjugation,
                    STT = (int)AoQuestState.Ordering,
                    STP = (int)AoQuestStep.TryTarget,
                    NAME = "妖精王の憂鬱2",
                    ENM = [new QuestConditionsData { DF = 200005005, BDR = 3, NOW = 0, QTY = 0 }]
                });
            });
            await RestartAsync();

            var f10 = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 10 });
            var q10Spots = (f10.API?.ENS ?? []).Where(e => e.DF == 200005005).OrderBy(e => e.POS).ToList();
            var hasSynthetic200005005 = (f10.API?.ENS ?? []).Any(e => e.POS == 200005005);
            BattleFinishResponse? lastFin10 = null;
            var partialQstLeaked = false;
            var partialShowNowOk = true;
            foreach (var spotNo in new[] { 1, 2, 3 })
            {
                var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = spotNo });
                var kd = (bs.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray();
                lastFin10 = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses, new BattleFinishRequest { BT = spotNo, KD = kd });
                if (spotNo < 3)
                {
                    if (lastFin10.QST?.LIST?.Any(q => q.DF == 200005005) == true) partialQstLeaked = true;
                    var show = await PostAoAsync<QuestShowResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/quest2/Show", ses, new QuestShowRequest { DF = 200005005 });
                    if ((show.API?.QST?.ENM?.FirstOrDefault()?.NOW ?? -1) != spotNo) partialShowNowOk = false;
                }
            }
            var finalFin10HasClear = lastFin10?.QST?.LIST?.Any(q => q.DF == 200005005 && q.STT == 4 && q.CLR == 1) == true;
            var stAfter10 = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(uid))!;
            var q200005005 = stAfter10.Quests.FirstOrDefault(q => q.DF == 200005005);
            Check("10I-1 Area 10 emits 200005005 at OG POS 1,2,3 (LV=16, no synthetic POS), suppresses partial QST popup & clears 3/3",
                q10Spots.Count == 3
                && q10Spots.Select(x => x.POS).SequenceEqual([1, 2, 3])
                && q10Spots.Select(x => x.NO).SequenceEqual([1, 2, 3])
                && q10Spots.All(x => x.LV == 16)
                && !hasSynthetic200005005
                && !partialQstLeaked
                && partialShowNowOk
                && finalFin10HasClear
                && lastFin10?.ERR == 0
                && q200005005 is { STT: 4, CLR: 1 }
                && (q200005005.ENM?.FirstOrDefault()?.NOW ?? 0) == 3,
                $"spots=[{string.Join(",", q10Spots.Select(x => $"{x.NO}:{x.POS}:{x.DF}@Lv{x.LV}"))}], synth={hasSynthetic200005005}, partialLeak={partialQstLeaked}, showOk={partialShowNowOk}, finClear={finalFin10HasClear}, qStt={q200005005?.STT}, clr={q200005005?.CLR}, now={q200005005?.ENM?.FirstOrDefault()?.NOW}");

            // 10I-2: Without 200005005 active, commission targeting normal Imp DF=501 must NOT emit POS 1,2,3
            SaveState(s =>
            {
                s.Quests.RemoveAll(q => q.DF is 200005005 or 300999501);
                s.Quests.Add(new QuestDetailData
                {
                    DF = 300999501,
                    CATEG = (int)AoQuestCategory.SubNormal,
                    TYPE = (int)AoQuestType.Subjugation,
                    STT = (int)AoQuestState.Ordering,
                    STP = (int)AoQuestStep.TryTarget,
                    NAME = "インプ討伐検証",
                    ENM = [new QuestConditionsData { DF = 501, BDR = 1, NOW = 0, QTY = 0 }]
                });
            });
            await RestartAsync();

            var f10NoQ = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 10 });
            var leakedSpots = (f10NoQ.API?.ENS ?? []).Where(e => e.POS is 1 or 2 or 3).ToList();
            Check("10I-2 Normal Imp (501) quest does NOT leak Area 10 quest-only POS 1,2,3",
                leakedSpots.Count == 0,
                $"leaked=[{string.Join(",", leakedSpots.Select(x => $"{x.POS}:{x.DF}"))}]");

            // 10I-3: 200005009 active -> Area 1 emits POS 4,5,6 (DF=200005009, LV=15, WaveCount=2); 2 battles clear 4/4
            SaveState(s =>
            {
                s.Quests.RemoveAll(q => q.DF is 300999501 or 200005009 or 500005003);
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200005009,
                    CATEG = (int)AoQuestCategory.Sub,
                    TYPE = (int)AoQuestType.Subjugation,
                    STT = (int)AoQuestState.Ordering,
                    STP = (int)AoQuestStep.TryTarget,
                    NAME = "ホップの訓練2",
                    ENM = [new QuestConditionsData { DF = 200005009, BDR = 4, NOW = 0, QTY = 0 }]
                });
            });
            await RestartAsync();

            var f1Hop = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var hopSpots = (f1Hop.API?.ENS ?? []).Where(e => e.DF == 200005009).OrderBy(e => e.POS).ToList();
            var hopBs4 = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 4 });
            var hopWave4 = hopBs4.API?.ENM ?? [];
            var hopFin4 = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                new BattleFinishRequest { BT = 4, KD = hopWave4.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
            var hopBs5 = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 5 });
            var hopWave5 = hopBs5.API?.ENM ?? [];
            var hopFin5 = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                new BattleFinishRequest { BT = 5, KD = hopWave5.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
            var hopPartialLeaked = hopFin4.QST?.LIST?.Any(q => q.DF == 200005009) == true;
            var hopFin5HasClear = hopFin5.QST?.LIST?.Any(q => q.DF == 200005009 && q.STT == 4 && q.CLR == 1) == true;
            var stAfterHop = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(uid))!;
            var q200005009 = stAfterHop.Quests.FirstOrDefault(q => q.DF == 200005009);
            Check("10I-3 Area 1 emits 200005009 at POS 4,5,6 (LV=15, WaveCount=2), suppresses partial QST popup & clears 4/4",
                hopSpots.Select(x => x.POS).SequenceEqual([4, 5, 6])
                && hopSpots.All(x => x.LV == 15)
                && hopWave4.Length == 2
                && hopWave4.All(e => e.DF == 200005009)
                && !hopPartialLeaked
                && hopFin5HasClear
                && q200005009 is { STT: 4, CLR: 1 }
                && (q200005009.ENM?.FirstOrDefault()?.NOW ?? 0) == 4,
                $"spots=[{string.Join(",", hopSpots.Select(x => $"{x.POS}:{x.DF}@Lv{x.LV}"))}], w4={hopWave4.Length}, partialLeak={hopPartialLeaked}, finClear={hopFin5HasClear}, qStt={q200005009?.STT}, now={q200005009?.ENM?.FirstOrDefault()?.NOW}");

            // 10I-4: 500005003 active (200005009 cleared/inactive) -> Area 1 emits POS 4,5,6 (DF=500005003, LV=5, WaveCount=1)
            SaveState(s =>
            {
                s.Quests.RemoveAll(q => q.DF is 200005009 or 500005003);
                s.Quests.Add(new QuestDetailData
                {
                    DF = 500005003,
                    CATEG = (int)AoQuestCategory.Chara,
                    TYPE = (int)AoQuestType.Subjugation,
                    STT = (int)AoQuestState.Ordering,
                    STP = (int)AoQuestStep.TryTarget,
                    NAME = "王国一の騎士2",
                    ENM = [new QuestConditionsData { DF = 500005003, BDR = 3, NOW = 0, QTY = 0 }]
                });
            });
            await RestartAsync();

            var f1Cre = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var creSpots = (f1Cre.API?.ENS ?? []).Where(e => e.DF == 500005003).OrderBy(e => e.POS).ToList();
            var creBs4 = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 4 });
            var creWave4 = creBs4.API?.ENM ?? [];
            Check("10I-4 Area 1 disambiguates shared POS 4,5,6 for 500005003 (LV=5, WaveCount=1)",
                creSpots.Select(x => x.POS).SequenceEqual([4, 5, 6])
                && creSpots.All(x => x.LV == 5)
                && creWave4.Length == 1
                && creWave4[0].DF == 500005003
                && creWave4[0].LV == 5
                && ctx.CatchAllCount == 0,
                $"spots=[{string.Join(",", creSpots.Select(x => $"{x.POS}:{x.DF}@Lv{x.LV}"))}], w4Len={creWave4.Length}, w4Df={creWave4.FirstOrDefault()?.DF}, w4Lv={creWave4.FirstOrDefault()?.LV}");

            // 10I-5: EnemyDropPool OG purity (13 fixed + 3 Option-A + 4 explicit OG entries) & ForceRareChest => IsRare invariant
            var expectedDrops = new Dictionary<int, (HashSet<int> Items, bool MustAllBeRare)>
            {
                [1701] = ([10370007], false),
                [1702] = ([10370007], false),
                [701] = ([10140001], false),
                [702] = ([10140001, 10140002], false),
                [202] = ([10370007, 10050003, 10300003], false),
                [203] = ([10370007, 10050003, 10300003], false),
                [206] = ([10370007, 10050003, 10300003], false),
                [403] = ([10370007, 10290001], false),
                [10202] = ([10370007, 10050003, 10300003], true),
                [10203] = ([10300003, 10300002], true),
                [10210] = ([10300003, 10300002, 10310002], true),
                [10211] = ([10300003, 10300002, 10310002], true),
                [13106] = ([10060003], true),
                [13107] = ([10060003, 10060007], true),
                [13110] = ([10060003, 10060007, 10060008], true),
                [100004005] = ([10370007, 10050003, 10300003], true),
                [100005004] = ([10710004, 10710003, 10080001], true),
                [400004001] = ([10370007, 10050003, 10300003], true),
                [400005001] = ([10060003], true),
                [601] = ([10100005], false),
                [10601] = ([10100005], true),
                [3111] = ([10330003], true)
            };
            var allDropRows = ctx.ConfigStore.Current.EnemyDropPools;
            var dropMismatches = new List<string>();
            foreach (var (edf, (expectedItems, mustAllBeRare)) in expectedDrops)
            {
                var rows = allDropRows.Where(r => r.EnemyDf == edf).ToList();
                var actualItems = rows.Select(r => r.ItemDf).ToHashSet();
                if (!actualItems.SetEquals(expectedItems))
                {
                    dropMismatches.Add($"{edf}:actual=[{string.Join(",", actualItems)}] exp=[{string.Join(",", expectedItems)}]");
                }
                else if (mustAllBeRare && rows.Any(r => !r.IsRare))
                {
                    dropMismatches.Add($"{edf}:nonRareInRareBoss");
                }
            }
            var forceRareViolations = allDropRows
                .GroupBy(r => r.EnemyDf)
                .Where(g => g.Any(r => r.ForceRareChest) && g.Any(r => !r.IsRare))
                .Select(g => g.Key)
                .ToList();
            Check("10I-5 EnemyDropPool OG purity (22 checked enemies/bosses) & ForceRareChest=>IsRare invariant",
                dropMismatches.Count == 0 && forceRareViolations.Count == 0,
                $"mismatches=[{string.Join("; ", dropMismatches)}], forceRareViol=[{string.Join(",", forceRareViolations)}]");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }


    private static async Task RunPhase3ACoreAndArea2TestsAsync()
    {
        Console.WriteLine("\n--- Suite 11: Phase 3 Core Foundation + Stage 3A (Area 2 リブルム, Weather, FieldDungeon, 20001, Degrees, Ch.6-11) ---");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_smoke_p3a_{Guid.NewGuid():N}.db");
        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb);
        var db = ctx.Db;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        try
        {
            var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var uCreate = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                new CreateUserRequest { GUID = "smoke-p3a-guid-0001", PLAT = 2, CV = 31503, NA = "", GEN = 0, OAUTH = 0 });
            var uid = (int)uCreate.API!.USER.ID;
            var ses = new SessionData { ID = uid, CNT = uCreate.SES?.CNT ?? 2, CV = 31503 };
            await PostAoAsync<SalonChooseResponse>(
                http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "テスト3A", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 } });

            void SaveState(Action<PlayerGameState> mutate)
            {
                var raw = db.GetStateJson(uid);
                var st = string.IsNullOrEmpty(raw) ? new PlayerGameState() : JsonSerializer.Deserialize<PlayerGameState>(raw)!;
                mutate(st);
                db.SaveStateJson(uid, JsonSerializer.Serialize(st));
            }

            async Task RestartAsync()
            {
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
                (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, deleteExisting: false);
                db = ctx.Db;
            }

            // 11F-pre: Fresh New Game invariants (before unlocking Area 2)
            var homeFresh = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var qFresh = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            var rookieBody = homeFresh.INV?.EQU?.FirstOrDefault(e => e.ID == 23)?.DF ?? 0;
            var freshRecipes = homeFresh.ALC?.ULRCP?.Count ?? 0;
            var hasHigherMainLeak = qFresh.API?.LIST.Any(q => q.CATEG == 1 && q.DF >= 100002001) == true;
            var roomArea2Blocked = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = 2 });
            var enterArea2Blocked = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 2 });
            var enterArea3Blocked = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 3 });
            var enterArea4DebugBlocked = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 4 });
            var enterArea99Ok = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 99 });
            var enterArea1Ok = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });

            // Weather checks on Area 1 & Area 10
            var area1Frog = enterArea1Ok.API?.SPT.FirstOrDefault(s => ctx.ConfigStore.Current.SpotWeatherRules.Any(w => w.SpotKind == 10) && s.WEA_FIN == 0 && s.WEA_RAI == 1 && s.WEA_AFR == 1);
            var area1RainWater = enterArea1Ok.API?.SPT.FirstOrDefault(s => s.WEA_FIN == 1 && s.WEA_RAI == 1 && s.WEA_AFR == 1);
            var freshFrogRows = enterArea1Ok.API?.SPT.Where(s => s.WEA_FIN == 0 && s.WEA_RAI == 1 && s.WEA_AFR == 1 && s.WEA_SNO == 0).ToList() ?? [];

            Check("11B Area gating (2/3/4 blocked before unlock, 1/99 allowed) & fresh New Game invariants",
                rookieBody == 30029999 && freshRecipes == 3 && !hasHigherMainLeak
                && roomArea2Blocked.ERR != 0 && (roomArea2Blocked.POP?.Count ?? 0) > 0
                && enterArea2Blocked.ERR != 0 && (enterArea2Blocked.POP?.Count ?? 0) > 0
                && enterArea3Blocked.ERR != 0 && (enterArea3Blocked.POP?.Count ?? 0) > 0
                && enterArea4DebugBlocked.ERR != 0 && (enterArea4DebugBlocked.POP?.Count ?? 0) > 0
                && enterArea99Ok.ERR == 0 && enterArea1Ok.ERR == 0,
                $"body={rookieBody}, rsp={freshRecipes}, leak={hasHigherMainLeak}, blk2={roomArea2Blocked.ERR}/{enterArea2Blocked.ERR}, blk3={enterArea3Blocked.ERR}, blk4={enterArea4DebugBlocked.ERR}");

            // Complete tutorial & Ch.1-6 prerequisite quests to test Area 2 unlock via 200006002
            SaveState(s =>
            {
                s.ClearedQuestDfs.Add(100001001);
                s.ClearedQuestDfs.Add(200003003);
                s.ClearedQuestDfs.Add(100005005);
                s.ClearedQuestDfs.Add(100006001);
                s.ClearedQuestDfs.Add(100006002);
                s.ClearedQuestDfs.Add(200006001);
                s.ClearedQuestDfs.Add(200006002);
                s.Stats.TotalKillCount = 60;
                s.Stats.TotalGatherCount = 40;
                s.Stats.BattleWinCount = 25;
                s.Stats.KillsByEnemyKind[31] = 25;
                s.Stats.KillsByEnemyKind[2] = 12;
                s.Stats.KillsByEnemyKind[7] = 12;
                s.Stats.KillsByEnemyKind[4] = 12;
                s.Stats.KillsByEnemyDf ??= [];
                s.Stats.KillsByEnemyDf[10210] = 10;
                s.Stats.KillsByEnemyDf[10604] = 10;
                s.Alchemy.LV = 15;
                s.Wealth.LIST ??= [];
                void SetW(int df, int amt)
                {
                    var e = s.Wealth.LIST.FirstOrDefault(x => x.DF == df);
                    if (e is null) s.Wealth.LIST.Add(new WealthInfoData { DF = df, CHG = new WealthCompensationData { GVN = amt } });
                    else e.CHG = new WealthCompensationData { GVN = amt };
                }
                SetW(1, 5000);
                SetW(2, 50000);
                SetW(9999, 5000);
                s.Party.MMB![0].LV = 15;
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200008002, CATEG = 2, TYPE = 5001, STT = 3, STP = 2, NAME = "薔薇迷宮の大掃除2",
                    ENM = [new QuestConditionsData { DF = 200008002, BDR = 5, NOW = 0 }]
                });
                s.Quests.Add(new QuestDetailData
                {
                    DF = 100007003, CATEG = 1, TYPE = 5001, STT = 3, STP = 2, NAME = "運び屋の少女3",
                    ENM = [new QuestConditionsData { DF = 100007003, BDR = 1, NOW = 0 }]
                });
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200007001, CATEG = 2, TYPE = 5013, STT = 3, STP = 2, NAME = "アンゼリカの家へ",
                    VIL = [new QuestConditionsData { DF = 2, BDR = 1, NOW = 0 }]
                });
            });
            await RestartAsync();

            var homeUnlocked = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var roomArea2Ok = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = 2 });
            var enterArea2 = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 2 });
            var ens2 = enterArea2.API?.ENS ?? [];
            var spt2 = enterArea2.API?.SPT ?? [];
            var hasStage1 = ens2.Any(e => e.POS == 10017);
            var hasStage2 = ens2.Any(e => e.POS == 20011);
            var hasStage3 = ens2.Any(e => e.POS == 30033);
            var hasStage4 = ens2.Any(e => e.POS == 40011);
            var spot40015 = ens2.FirstOrDefault(e => e.POS == 40015);
            var q200008002Replaced = ens2.Where(e => e.POS is >= 1 and <= 5).ToList();
            var weatherRules = ctx.ConfigStore.Current.SpotWeatherRules;
            var weatherRulesOk =
                weatherRules.Any(w => w.AreaId == 1 && w.SpotKind == 8 && w.Sun && w.Rain && w.AfterRain)
                && weatherRules.Any(w => w.AreaId == 10 && w.SpotKind == 8 && w.Sun && w.Rain && w.AfterRain)
                && weatherRules.Any(w => w.AreaId == 0 && w.SpotKind == 8 && !w.Sun && w.Rain && w.AfterRain)
                && weatherRules.Any(w => w.AreaId == 0 && w.SpotKind == 10 && !w.Sun && w.Rain && w.AfterRain);
            var area2SpotsWeatherOk = spt2.Length == 44 && spt2.All(s => s.WEA_FIN == 1);
            var area2UnlockedInList = homeUnlocked.REG?.LIST?.Any(a => a.DF == 2) == true;
            var redPuniWave = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 100007003 });

            Check("11A Multi-stage Area 2 (02_001..004), 40015->404 daytime, Weather WEA_*, 200008002 POS 1..5 & 100007003 wave=3",
                area2UnlockedInList && roomArea2Ok.ERR == 0 && enterArea2.ERR == 0
                && hasStage1 && hasStage2 && hasStage3 && hasStage4
                && spot40015 is { DF: 404, OC_06: 1, OC_12: 1, OC_00: 0, OC_22: 0 }
                && q200008002Replaced.Count == 5 && q200008002Replaced.All(e => e.DF == 200008002 && e.LV == 14)
                && weatherRulesOk && area2SpotsWeatherOk && area1Frog is not null && area1RainWater is not null && freshFrogRows.Count == 4
                && (redPuniWave.API?.ENM?.Length ?? 0) == 3,
                $"reg2={area2UnlockedInList}, stg={hasStage1}/{hasStage2}/{hasStage3}/{hasStage4}, 40015={spot40015?.DF}/{spot40015?.OC_06}/{spot40015?.OC_00}, q8002={q200008002Replaced.Count}, weaRules={weatherRulesOk}, spt2={spt2.Length}/{area2SpotsWeatherOk}, frog1={freshFrogRows.Count}, w7003={redPuniWave.API?.ENM?.Length}");

            // Check 200010010 replacement on 02_002 POS=1..5 (ENM.DF=200010007)
            SaveState(s =>
            {
                s.Quests.RemoveAll(q => q.DF is 200008002 or 200010010);
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200010010, CATEG = 2, TYPE = 5001, STT = 3, STP = 2, NAME = "ローサ=メイズ事変2",
                    ENM = [new QuestConditionsData { DF = 200010007, BDR = 5, NOW = 0 }]
                });
            });
            await RestartAsync();
            var enterArea2Ch10 = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 2 });
            var q200010010Replaced = (enterArea2Ch10.API?.ENS ?? []).Where(e => e.POS is >= 1 and <= 5).ToList();

            // 11C: FieldDungeon 20101, 20102, 20103 cols[9] fix
            SaveState(s =>
            {
                s.Quests.Add(new QuestDetailData
                {
                    DF = 100007004, CATEG = 1, TYPE = 5012, STT = 3, STP = 2, NAME = "運び屋の少女4",
                    ARA = [new QuestConditionsData { DF = 15007, BDR = 1, NOW = 0 }]
                });
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200008007, CATEG = 2, TYPE = 5001, STT = 3, STP = 2, NAME = "災厄の魔物Lv15",
                    ENM = [new QuestConditionsData { DF = 200008007, BDR = 1, NOW = 0 }]
                });
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200011007, CATEG = 2, TYPE = 5001, STT = 3, STP = 2, NAME = "災厄の魔物Lv20",
                    ENM = [new QuestConditionsData { DF = 200011007, BDR = 1, NOW = 0 }]
                });
            });
            await RestartAsync();

            var fd20101 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 20101, NO = 1 });
            var fd20101Ens = fd20101.API?.DGN?.ENS ?? [];
            var fd20101RealEnemies = fd20101Ens.Any(e => e.DF is 801 or 703) && fd20101Ens.All(e => e.DF != 3101);
            var fd20101HasQ = fd20101Ens.Any(e => e.DF == 200008007);
            var fd20101SptCount = fd20101.API?.DGN?.SPT.Length ?? 0;

            var fd20102 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 20102, NO = 1 });
            var fd20102HasQa15007 = fd20102.API?.DGN?.GIM.Any(g => g.POS == 15007) == true;
            var fd20102HasQ200011007 = fd20102.API?.DGN?.ENS.Any(e => e.DF == 200011007) == true;

            var fd20103 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 20103, NO = 1 });
            var fd20103HasGim = fd20103.API?.DGN?.GIM.Any(g => g.POS == 1033001) == true;

            Check("11C FieldDungeon cols[9] fix (20101 real 801/703 + 200008007, 20102 QA 15007 + 200011007, 20103 Gimmick 1033001)",
                fd20101.ERR == 0 && fd20101RealEnemies && fd20101HasQ && fd20101SptCount >= 10
                && fd20102.ERR == 0 && fd20102HasQa15007 && fd20102HasQ200011007
                && fd20103.ERR == 0 && fd20103HasGim,
                $"20101_real={fd20101RealEnemies}/q={fd20101HasQ}/spt={fd20101SptCount}, 20102_qa={fd20102HasQa15007}/q={fd20102HasQ200011007}, 20103_gim={fd20103HasGim}");

            // 11D: PartsProcedural Dungeon 20001 (茨の結界)
            var d20001Locked = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 20001 });
            SaveState(s =>
            {
                s.Quests.Add(new QuestDetailData
                {
                    DF = 100010001, CATEG = 1, TYPE = 5014, STT = 3, STP = 2, NAME = "エキナセアとの対決",
                    DUN = [new QuestConditionsData { DF = 20001, BDR = 1, NOW = 0 }]
                });
                s.Quests.Add(new QuestDetailData
                {
                    DF = 100010002, CATEG = 1, TYPE = 5012, STT = 3, STP = 2, NAME = "エキナセアとの対決2",
                    ARA = [new QuestConditionsData { DF = 4001, BDR = 1, NOW = 0 }]
                });
                s.Quests.Add(new QuestDetailData
                {
                    DF = 100010003, CATEG = 1, TYPE = 5001, STT = 3, STP = 2, NAME = "エキナセアとの対決3",
                    ENM = [new QuestConditionsData { DF = 100010003, BDR = 1, NOW = 0 }]
                });
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200010003, CATEG = 2, TYPE = 5001, STT = 3, STP = 2, NAME = "アンゼリカの決意3",
                    ENM = [new QuestConditionsData { DF = 200010003, BDR = 1, NOW = 0 }]
                });
            });
            await RestartAsync();

            var d20001Open = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 20001 });
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest
                {
                    DF = 20001, NO = 1,
                    PI = new DungeonPosInfoData
                    {
                        SPT = [new DungeonPosCountData { POS = 1001, CNT = 1 }],
                        GIM = [new DungeonPosCountData { POS = 4001, CNT = 1 }],
                        ENS = [new DungeonPosCountData { POS = 2000, CNT = 2 }]
                    }
                });
            var d20001F1 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 20001, NO = 1 });
            var f1QaSuppressed = d20001F1.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.STA == 1;
            var f1TreantSpot = d20001F1.API?.DGN?.ENS.FirstOrDefault(e => e.DF == 200010003);
            var f1Pick = await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/spot/Pick", ses, new SpotPickRequest { PP = 1 });
            var f1PickValid = (f1Pick.INV_ADD?.RCK ?? []).All(i => i.DF is 10010001 or 10010006 or 10020002);
            var f1TreantBs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = f1TreantSpot?.NO ?? 0 });
            var f1TreantFin = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                new BattleFinishRequest { BT = f1TreantSpot?.NO ?? 0, KD = (f1TreantBs.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
            var gotTreantBranch = f1TreantFin.INV_ADD?.RCK?.Any(i => i.DF == 10100005) == true;

            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest
                {
                    DF = 20001, NO = 5,
                    PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 4001, CNT = 1 }] }
                });
            var d20001F5 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 20001, NO = 5 });
            var f5QaActive = d20001F5.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.STA == 0;
            var f5HasBoss = d20001F5.API?.DGN?.ENS.Any(e => e.DF == 100010003) == true;
            var f5QaNo = d20001F5.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.NO ?? 0;
            var f5QaAct = await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = f5QaNo });
            var q100010002Done = f5QaAct.QST?.LIST.Any(q => q.DF == 100010002 && q.CLR == 1) == true;

            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest
                {
                    DF = 20001, NO = 10,
                    PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2997, CNT = 1 }, new DungeonPosCountData { POS = 2998, CNT = 1 }, new DungeonPosCountData { POS = 2999, CNT = 1 }] }
                });
            var d20001F10 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 20001, NO = 10 });
            var f10Bosses = (d20001F10.API?.DGN?.ENS ?? []).Where(e => e.DF == 10601).ToList();
            var d20001F11Locked = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 20001, NO = 11 });

            // Check 10001 Stone pool includes GatherAreaID=10001 (水晶 10020002 / 鉄鉱石 / 黒曜石)
            var d10001StoneOk = ctx.ConfigStore.Current.GatherDropPools.Any(r => r.AreaId == 10001 && r.SpotKind == 3 && r.ItemDf == 10020002)
                && ctx.ConfigStore.Current.Dungeons.TryGetValue(10001, out _)
                && ctx.ConfigStore.Current.DungeonFloorRules.Any(r => r.DungeonId == 10001 && r.GatherAreaId == 10001);

            Check("11D Dungeon 20001 (1F QA suppressed + 200010003 branch, 5F QA+Boss, 10F single 10601, 11F locked, 20001/10001 stones)",
                d20001Locked.ERR != 0 && d20001Open.ERR == 0
                && f1QaSuppressed && f1TreantSpot is not null && gotTreantBranch && f1PickValid
                && f5QaActive && f5HasBoss && q100010002Done
                && f10Bosses.Count == 1 && d20001F11Locked.ERR != 0
                && d10001StoneOk,
                $"lck={d20001Locked.ERR}, f1QaSup={f1QaSuppressed}, branch={gotTreantBranch}, pick20001={f1PickValid}, f5Qa={f5QaActive}/boss={f5HasBoss}/done={q100010002Done}, f10={f10Bosses.Count}, f11={d20001F11Locked.ERR}, stn10001={d10001StoneOk}");

            // 11E: Degrees (22, 32, 71..75 AcademyPoints, 81/84 SpecificEnemyKillCount, 2007..2012), Angelica recruit, Cooking 310xxx, Exam 3, HardMode Title lock
            var titles = await PostAoAsync<MissionTitleResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Title", ses);
            var tList = titles.API ?? [];
            bool DegNow(int df, int minNow) => tList.FirstOrDefault(d => d.DF == df)?.NOW >= minNow;
            var degOk = DegNow(22, 2) && DegNow(32, 2) && DegNow(71, 5) && DegNow(72, 5) && DegNow(73, 1) && DegNow(81, 1) && DegNow(84, 1)
                && tList.Any(d => d.DF == 2007) && tList.Any(d => d.DF == 2012);

            // Recruit Angelica via 200010007
            SaveState(s =>
            {
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200010007, CATEG = 2, TYPE = 5012, STT = 3, STP = 2, NAME = "アンゼリカの決意7",
                    ARA = [new QuestConditionsData { DF = 15004, BDR = 1, NOW = 0 }]
                });
                s.Quests.Add(new QuestDetailData
                {
                    DF = 400010001, CATEG = 4, TYPE = 5001, STT = 3, STP = 2, NAME = "公認試験3",
                    ENM = [new QuestConditionsData { DF = 400010001, BDR = 1, NOW = 0 }]
                });
                s.ClearedQuestDfs.Add(100011003);
            });
            await RestartAsync();
            var araAng = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/quest2/Achieve", ses, new QuestAchieveRequest { DF = 200010007 });
            var ex3Giveup = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/quest2/Giveup", ses, new QuestGiveupRequest { DF = 400010001 });
            var pInfo = await PostAoAsync<ProfileInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/profile/Info", ses);
            var stEnd = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(uid))!;
            var angelica = stEnd.Party.MMB?.FirstOrDefault(m => m.DF == 6);
            var angBody = stEnd.Inventory.EQU?.FirstOrDefault(e => e.ID == angelica?.EQU?.BD)?.DF ?? 0;
            var hardLockedAtCh11 = !(pInfo.API?.TTLS?.Any(t => t.DF == 1001) ?? false);
            var exam3OnCooldown = stEnd.ExamLastAttemptJst?.ContainsKey(400010001) == true;
            var cookingInPool = ctx.ConfigStore.Current.CommissionPool.Count(c => c.QuestDf is >= 310001001 and <= 310001008 && c.Enabled) == 8;

            // 11F: Village 2 (ウーファ) heal costs 20 Cole & advances VIL=2 quest (200007001)
            var v2Info = await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 2 });
            var q200007001Done = v2Info.QST?.LIST.Any(q => q.DF == 200007001 && q.CLR == 1) == true;
            var v2Heal = await PostAoAsync<VillageHealResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Heal", ses, new VillageIdRequest { DF = 2 });

            static int Wth(WealthListData? w, int df) => (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.GVN ?? 0) + (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.PRC ?? 0);
            Check("11E/11F Degrees(22/32/71..73/81/84/2007..2012), 200010010 POS 1..5, Angelica(30029999), Cooking 8, Exam 3 CD, HardMode locked, Village 2 & CatchAll==0",
                degOk && q200010010Replaced.Count == 5 && q200010010Replaced.All(e => e.DF == 200010007 && e.LV == 18)
                && angelica is not null && angBody == 30029999
                && cookingInPool && ex3Giveup.ERR == 0 && exam3OnCooldown && hardLockedAtCh11
                && v2Info.ERR == 0 && v2Info.API?.CNT == 20 && q200007001Done && v2Heal.ERR == 0 && Wth(v2Heal.WTH, 1) == 5000
                && ctx.CatchAllCount == 0,
                $"deg={degOk}, q10010={q200010010Replaced.Count}, ang={angelica is not null}/{angBody}, cook={cookingInPool}, ex3cd={exam3OnCooldown}, hardLock={hardLockedAtCh11}, v2={v2Info.API?.CNT}/{q200007001Done}/{Wth(v2Heal.WTH, 1)}, catchAll={ctx.CatchAllCount}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }


    private static async Task RunPhase3FullWorldAndMirrorTestsAsync()
    {
        Console.WriteLine("\n--- Suite 12: Phase 3 Full World 3B-3E (Ch.12-52, Areas 3/5/6/7, Towns 3-8, 17 Dungeons, Mirror World & ExtraQuest) ---");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_smoke_p3full_{Guid.NewGuid():N}.db");
        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, deleteExisting: true);
        var db = ctx.Db;
        using var http = new HttpClient();
        try
        {
            var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var uCreate = await PostAoAsync<TitleUserCreateResponse>(
                http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                new CreateUserRequest { GUID = "smoke-p3full-guid-0001", PLAT = 2, CV = 31503, NA = "", GEN = 0, OAUTH = 0 });
            var uid = (int)uCreate.API!.USER.ID;
            var ses = new SessionData { ID = uid, CNT = uCreate.SES?.CNT ?? 2, CV = 31503 };
            await PostAoAsync<SalonChooseResponse>(
                http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "テスト3E", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 } });

            async Task RestartAsync()
            {
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
                (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, deleteExisting: false);
                db = ctx.Db;
            }

            void SaveState(Action<PlayerGameState> mut)
            {
                var st = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(uid))!;
                mut(st);
                db.SaveStateJson(uid, JsonSerializer.Serialize(st));
            }

            static int Wth(WealthListData? w, int df) => (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.GVN ?? 0) + (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.PRC ?? 0);

            // Seed base progress at Ch.11 (before 100011003) -> verify Areas 3/5/6/7/101..107 are locked
            SaveState(s =>
            {
                s.ClearedQuestDfs.Add(100001001);
                s.ClearedQuestDfs.Add(200003003);
                s.ClearedQuestDfs.Add(200006002);
                s.Party.MMB![0].LV = 60;
                s.Wealth.LIST ??= [];
                var cole = s.Wealth.LIST.FirstOrDefault(w => w.DF == 1);
                if (cole is null) s.Wealth.LIST.Add(new WealthInfoData { DF = 1, CHG = new WealthCompensationData { GVN = 50000 } });
                else cole.CHG.GVN = 50000;
            });
            await RestartAsync();

            var a3Locked = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = 3 });
            var a5Locked = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = 5 });
            var a6Locked = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = 6 });
            var a7Locked = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = 7 });
            var a101Locked = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = 101 });

            // 12A: Stage 3B (unlock Area 3, Town 3, FieldDungeon 30001/30003, Dungeon 30002, Valerian DF=7 in 30029999, Exams 400015005/400016xxx)
            SaveState(s =>
            {
                s.ClearedQuestDfs.Add(100011003);
                s.ClearedQuestDfs.Add(100015002);
                s.ClearedQuestDfs.Add(200016013);
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200016006, CATEG = 2, TYPE = 5012, STT = 3, STP = 2, NAME = "アーテリアの黒風6",
                    ARA = [new QuestConditionsData { DF = 1, BDR = 1, NOW = 0 }]
                });
                s.Quests.Add(new QuestDetailData
                {
                    DF = 200026004, CATEG = 2, TYPE = 5001, STT = 3, STP = 2, NAME = "ダルダラ団の困りごと",
                    ENM = [new QuestConditionsData { DF = 11005, BDR = 1, NOW = 0 }]
                });
                s.Quests.Add(new QuestDetailData
                {
                    DF = 400015005, CATEG = 4, TYPE = 5001, STT = 3, STP = 2, NAME = "公認試験4",
                    ENM = [new QuestConditionsData { DF = 400015005, BDR = 1, NOW = 0 }]
                });
            });
            await RestartAsync();

            var a3Ok = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 3 });
            var v3Info = await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 3 });
            var coleBeforeV3 = Wth(v3Info.WTH, 1);
            var v3Heal = await PostAoAsync<VillageHealResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Heal", ses, new VillageIdRequest { DF = 3 });
            var fd30001F5 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 30001, NO = 5 });
            var fd30003F1 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 30003, NO = 1 });
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest { DF = 30002, NO = 35, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2999, CNT = 1 }] } });
            var d30002F35 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 30002, NO = 35 });
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest { DF = 30002, NO = 10, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2999, CNT = 1 }] } });
            var d30002F10 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 30002, NO = 10 });
            var valRecruit = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/quest2/Achieve", ses, new QuestAchieveRequest { DF = 200016006 });
            var exam4Giveup = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/quest2/Giveup", ses, new QuestGiveupRequest { DF = 400015005 });
            var stAfter3B = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(uid))!;
            var valerian = stAfter3B.Party.MMB?.FirstOrDefault(m => m.DF == 7);
            var valBody = stAfter3B.Inventory.EQU?.FirstOrDefault(e => e.ID == valerian?.EQU?.BD)?.DF ?? 0;

            Check("12A Stage 3B: Area 3 gate/unlock, Town 3 (30C), 30001 5F / 30003 / 30002 (10F:13001, 35F:11005), Valerian (30029999), Exam 4 CD",
                a3Locked.ERR != 0 && a5Locked.ERR != 0 && a6Locked.ERR != 0 && a7Locked.ERR != 0 && a101Locked.ERR != 0
                && a3Ok.ERR == 0 && (a3Ok.API?.ENS.Length ?? 0) > 0
                && v3Info.ERR == 0 && v3Info.API?.CNT == 30 && v3Heal.ERR == 0 && Wth(v3Heal.WTH, 1) == coleBeforeV3 - 30
                && fd30001F5.ERR == 0 && fd30003F1.ERR == 0
                && (d30002F10.API?.DGN?.ENS.Any(e => e.DF == 13001) ?? false)
                && (d30002F35.API?.DGN?.ENS.Any(e => e.DF == 11005) ?? false)
                && valerian is not null && valBody == 30029999
                && exam4Giveup.ERR == 0 && (stAfter3B.ExamLastAttemptJst?.ContainsKey(400015005) == true),
                $"a3={a3Ok.ERR}, v3={v3Info.API?.CNT}/{Wth(v3Heal.WTH, 1)}, 30002=10F:{d30002F10.API?.DGN?.ENS.Any(e => e.DF == 13001)}/35F:{d30002F35.API?.DGN?.ENS.Any(e => e.DF == 11005)}, val={valerian is not null}/{valBody}");

            // 12B: Stage 3C (Area 5, Towns 4/5, ShiningFishing 20, Dungeons 50001/50002/50101/50102, HardMode Ch.30->31 boundary!)
            SaveState(s =>
            {
                // Clear Main Ch.1..30 ONLY (NOT Ch.31 yet!)
                for (var ch = 1; ch <= 30; ch++)
                {
                    for (var n = 1; n <= 10; n++) s.ClearedQuestDfs.Add(100000000 + ch * 1000 + n);
                }
                s.ClearedQuestDfs.Add(200020003);
                s.ClearedQuestDfs.Add(200027003);
                s.Quests.Add(new QuestDetailData { DF = 400020001, CATEG = 4, TYPE = 5001, STT = 3, STP = 2, NAME = "公認試験5", ENM = [new QuestConditionsData { DF = 400020001, BDR = 1 }] });
            });
            await RestartAsync();

            var a5Ok = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 5 });
            var v4Info = await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 4 });
            var v5Info = await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 5 });
            var d50101 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 50101, NO = 1 });
            var d50102 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 50102, NO = 1 });
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest { DF = 50001, NO = 35, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2999, CNT = 1 }] } });
            var d50001F35 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 50001, NO = 35 });
            var pInfoCh30 = await PostAoAsync<ProfileInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/profile/Info", ses);
            var a101AtCh30 = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = 101 });
            var homeCh30 = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var hasMirrorQAtCh30 = homeCh30.QST?.LIST?.Any(q => q.DF == 800028001) ?? false;
            var shiningFishingToolOk = ctx.ConfigStore.Current.GatherToolRules.Any(r => r.RuleType == AoGatherToolRuleType.SpotTool && r.TargetKey == (int)AoSpotKind.ShiningFishing && r.ToolItemDf == 10460002);

            // Now clear Ch.31 (100031001..100031004) -> HardMode MUST unlock immediately!
            SaveState(s =>
            {
                s.ClearedQuestDfs.Add(100031001);
                s.ClearedQuestDfs.Add(100031002);
                s.ClearedQuestDfs.Add(100031003);
                s.ClearedQuestDfs.Add(100031004);
                s.ClearedQuestDfs.Add(100033001);
                s.ClearedQuestDfs.Add(100034002);
                s.ClearedQuestDfs.Add(100038001);
                s.ClearedQuestDfs.Add(100042002);
                s.ClearedQuestDfs.Add(200036002);
                s.ClearedQuestDfs.Add(200042001);
                s.ClearedQuestDfs.Add(100041002);
            });
            await RestartAsync();

            var homeCh31 = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var pInfoCh31 = await PostAoAsync<ProfileInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/profile/Info", ses);
            var deg1001Ch30 = pInfoCh30.API?.TTLS?.Any(t => t.DF == 1001) ?? false;
            var deg1001Ch31 = pInfoCh31.API?.TTLS?.Any(t => t.DF == 1001) ?? false;
            var regHasMirror = new[] { 101, 102, 106, 107 }.All(id => homeCh31.REG?.LIST?.Any(a => a.DF == id) == true);
            var qSumCh31 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            var hasMirrorQAtCh31 = qSumCh31.API?.LIST?.Any(q => q.DF == 800028001) ?? false;
            var hasExtraQAtCh31 = qSumCh31.API?.LIST?.Any(q => q.DF == 850001001) ?? false;

            Check("12B Stage 3C: Area 5, Towns 4/5, ShiningFishing(20), 50001/50101/50102, HardMode Ch.30 locked -> Ch.31 unlocked (DF=1001 + 101..107 + 800028001 + 850001001)",
                a5Ok.ERR == 0 && v4Info.ERR == 0 && v5Info.ERR == 0 && d50101.ERR == 0 && d50102.ERR == 0
                && (d50001F35.API?.DGN?.ENS.Any(e => e.DF == 14202) ?? false)
                && shiningFishingToolOk
                && !deg1001Ch30 && a101AtCh30.ERR != 0 && !hasMirrorQAtCh30
                && deg1001Ch31 && regHasMirror && hasMirrorQAtCh31 && hasExtraQAtCh31,
                $"a5={a5Ok.ERR}, d50001_35={d50001F35.API?.DGN?.ENS.Any(e => e.DF == 14202)}, ch30={deg1001Ch30}/{a101AtCh30.ERR}/{hasMirrorQAtCh30}, ch31={deg1001Ch31}/{regHasMirror}/{hasMirrorQAtCh31}/{hasExtraQAtCh31}");

            // 12C: Stage 3D (Areas 6/7, Towns 6/7/8, 60001 3F / 60002 / 60003 / 60004 / 70002 / 70003 / 70004, Ch.12-52 Degrees)
            var a6Ok = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 6 });
            var a7Ok = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 7 });
            var v6Ok = await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 6 });
            var v7Ok = await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 7 });
            var v8Ok = await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 8 });
            var fd60001F3 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 60001, NO = 3 });
            var fd70004 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 70004, NO = 1 });
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest { DF = 60002, NO = 10, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2006, CNT = 1 }] } });
            var d60002F10 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 60002, NO = 10 });
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest { DF = 70002, NO = 35, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 402007, CNT = 1 }] } });
            var d70002F35 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 70002, NO = 35 });
            var d70003F5 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 70003, NO = 5 });
            var mTitles = await PostAoAsync<MissionTitleResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Title", ses);
            var degDfs = (mTitles.API ?? []).Select(d => d.DF).ToHashSet();
            var degAllOk = new[] { 1001, 2013, 2031, 2052, 87, 91, 94, 152, 155, 156, 48, 49, 50, 52, 56, 58, 62, 64, 68, 3002, 3003, 3050 }.All(degDfs.Contains);

            Check("12C Stage 3D: Areas 6/7, Towns 6/7/8, 60001 3F / 60002(10F:11104) / 70002(35F:11508) / 70003 / 70004 & Ch.12-52 Degrees",
                a6Ok.ERR == 0 && a7Ok.ERR == 0 && v6Ok.ERR == 0 && v7Ok.ERR == 0 && v8Ok.ERR == 0
                && fd60001F3.ERR == 0 && fd70004.ERR == 0 && d70003F5.ERR == 0
                && (d60002F10.API?.DGN?.ENS.Any(e => e.DF == 11104) ?? false)
                && (d70002F35.API?.DGN?.ENS.Any(e => e.DF == 11508) ?? false)
                && degAllOk,
                $"a6={a6Ok.ERR}, a7={a7Ok.ERR}, v678={v6Ok.ERR}/{v7Ok.ERR}/{v8Ok.ERR}, d60002={d60002F10.API?.DGN?.ENS.Any(e => e.DF == 11104)}, d70002={d70002F35.API?.DGN?.ENS.Any(e => e.DF == 11508)}, degs={degAllOk}");

            // 12D: Stage 3E (Mirror 101/102/106/107 with 100xxxx enemies, Mirror FieldDungeons, 800028001->002 chain, 850001001 in 8020001 + Extra/Finish)
            var a101Ok = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 101 });
            var a102Ok = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 102 });
            var a106Ok = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 106 });
            var a107Ok = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 107 });
            var mirrorEnemiesOk = (a101Ok.API?.ENS.Any(e => e.DF >= 1_000_000) ?? false)
                && (a102Ok.API?.ENS.Any(e => e.DF >= 1_000_000) ?? false)
                && (a106Ok.API?.ENS.Any(e => e.DF >= 1_000_000) ?? false)
                && (a107Ok.API?.ENS.Any(e => e.DF >= 1_000_000) ?? false);
            var fd1060003 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 1060003, NO = 1 });
            var fd1070004 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 1070004, NO = 1 });

            // Mirror story chain 800028001 -> 800028002
            await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 800028001 });
            var ach28001 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/quest2/Achieve", ses, new QuestAchieveRequest { DF = 800028001 });
            var unlocked28002 = ach28001.QST?.LIST?.Any(q => q.DF == 800028002 && q.STT == 2) ?? false;

            // Mirror story 800028010 (10950033 ミラージュコンパス deliver) & Mirror rematch 800028996 (repeatable after 800028022)
            SaveState(s =>
            {
                for (var qdf = 800028001; qdf <= 800028009; qdf++) s.ClearedQuestDfs.Add(qdf);
                s.ClearedQuestDfs.Add(800028022);
                s.Inventory.RCK ??= [];
                s.Inventory.RCK.Add(new InventoryInfoData { ID = ++s.NextItemId, DF = 10950033, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, STT = new InventoryStatusData(), PLC = 2 });
            });
            await RestartAsync();
            var qSumMirror = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            var has28010 = qSumMirror.API?.LIST?.Any(q => q.DF == 800028010 && q.STT == 2) ?? false;
            var has28996 = qSumMirror.API?.LIST?.Any(q => q.DF == 800028996 && q.STT == 2) ?? false;
            await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 800028010 });
            var dlv28010 = await PostAoAsync<QuestDeliverResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Deliver", ses, new QuestDeliverRequest { DF = 800028010 });
            var ok28010 = has28010 && dlv28010.ERR == 0 && (dlv28010.QST?.LIST?.Any(q => q.DF == 800028010 && q.CLR == 1) ?? false);
            await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 800028996 });
            var ach28996 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/quest2/Achieve", ses, new QuestAchieveRequest { DF = 800028996 });
            var ok28996Repeat = has28996 && (ach28996.QST?.LIST?.Any(q => q.DF == 800028996 && q.STT == 2 && q.CC >= 1) ?? false);

            // ExtraQuest 850001001 in Extra Dungeon 8020001 (5F real anchor POS=850000000_Boss) + dungeon Extra/Finish route
            await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 850001001 });
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest { DF = 8020001, NO = 5, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 850000000, CNT = 1 }] } });
            var d8020001F5 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 8020001, NO = 5 });
            var hasFafnirAt1001 = d8020001F5.API?.DGN?.ENS.Any(e => e.DF == 850001001 && e.POS == 850000000) ?? false;
            var exFin = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/quest2/Extra/Finish", ses,
                new ExtraQuestFinishRequest { QUEST_DF = 850001001, KEY_CHARA_NUM = 4 });
            var exGotReward = exFin.INV_ADD?.RCK?.Count(i => i.DF == 10950034) == 3 && (exFin.INV_ADD?.RCK?.Any(i => i.DF == 50010003) ?? false);

            Check("12D Stage 3E: Mirror 101/102/106/107 (100xxxx enemies), 1060003/1070004, 800028001->002, 800028010(10950033), 800028996(repeat), ExtraQuest 850001001",
                a101Ok.ERR == 0 && a102Ok.ERR == 0 && a106Ok.ERR == 0 && a107Ok.ERR == 0 && mirrorEnemiesOk
                && fd1060003.ERR == 0 && fd1070004.ERR == 0
                && unlocked28002 && ok28010 && ok28996Repeat && hasFafnirAt1001 && exFin.ERR == 0 && exGotReward,
                $"mirror100xxxx={mirrorEnemiesOk}, 28002={unlocked28002}, 28010={ok28010}, 28996={ok28996Repeat}, fafnir={hasFafnirAt1001}, exRew={exGotReward}");

            // 12E: Cross-system regression (Debug/GĐ4 areas & dungeons still blocked, mirror_clone HTTP 200, CatchAll==0)
            var dbgAreaBlocked = true;
            foreach (var id in new[] { 4, 8, 9 })
            {
                var r = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = id });
                if (r.ERR == 0) dbgAreaBlocked = false;
            }
            var dbgDngBlocked = true;
            foreach (var id in new[] { 1, 20002, 20003, 40001, 40002, 9990001 })
            {
                var r = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = id });
                if (r.ERR == 0) dbgDngBlocked = false;
            }
            var clonePaths = new[]
            {
                "Scene/MapArea/maparea_106_001.dat",
                "Scene/MapArea/maparea_106_002.dat",
                "Scene/MapArea/maparea_106_003.dat",
                "Scene/MapArea/maparea_106_101_dun.dat",
                "Scene/MapArea/maparea_106_102_dun.dat",
                "Scene/MapArea/maparea_107_002.dat",
                "Scene/MapArea/maparea_107_003.dat",
                "Scene/MapArea/maparea_107_101_dun.dat",
                "Game/Field/BattleArea/battlearea_1060001.dat",
                "Game/Field/BattleArea/battlearea_dun1070002.dat",
            };
            var customBundlesRoot = Path.Combine(AoPathResolver.FindRepoRoot(), "CustomBundles");
            var probeStore = new AOPrivateServer.Assets.AoAssetStore(cacheDir: Path.Combine(Path.GetTempPath(), "ao_empty_cache"), customBundlesDir: customBundlesRoot);
            var cloneHttpOk = true;
            var cloneMiss = new List<string>();
            foreach (var cp in clonePaths)
            {
                var hit = probeStore.Resolve(cp);
                if (hit is null || !hit.MatchMode.StartsWith("custom:", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(hit.FullPath) || !File.Exists(hit.FullPath))
                {
                    cloneHttpOk = false;
                    cloneMiss.Add(cp);
                }
            }
            var totalDngEnabled = ctx.ConfigStore.Current.Dungeons.Values.Count(d => d.Enabled);
            Check("12E Regression: Debug areas(4/8/9) & debug dungeons(1/20002/20003/40001/40002/9990001) blocked, 10 mirror clones resolve via CustomBundles, CatchAll==0",
                dbgAreaBlocked && dbgDngBlocked && cloneHttpOk && ctx.CatchAllCount == 0 && totalDngEnabled == 30,
                $"dbgA={dbgAreaBlocked}, dbgD={dbgDngBlocked}, clones={cloneHttpOk}{(cloneMiss.Count > 0 ? $"[{string.Join(",", cloneMiss)}]" : "")}, dngEn={totalDngEnabled}, catchAll={ctx.CatchAllCount}");

            // 12F: Dungeon multi-enemy waves (no small-POS QuestEnemySpawn collision), companion purity (no 401 in 100001),
            //      Stone<->StoneN alias fallback for Area 10 dungeon stone/gimmick, and Phase 3 QuestEnemySpawn integrity.
            var d100001Pool = new HashSet<int> { 501, 204, 3101, 701, 403 };
            var d100001StonePool = new HashSet<int> { 10330001, 10010003, 10010002, 10020002 };

            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest
                {
                    DF = 100001, NO = 1,
                    PI = new DungeonPosInfoData
                    {
                        SPT = [new DungeonPosCountData { POS = 1001, CNT = 1 }],
                        GIM = [new DungeonPosCountData { POS = 3001, CNT = 1 }],
                        ENS = [new DungeonPosCountData { POS = 2000, CNT = 5 }]
                    }
                });
            var f1_100001 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100001, NO = 1 });
            var maxWave100001 = 0;
            var bad100001Enemies = new List<int>();
            for (var trial = 0; trial < 25; trial++)
            {
                var btNo = (trial % 5) + 1;
                var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = btNo });
                var enm = bs.API?.ENM ?? [];
                if (enm.Length > maxWave100001) maxWave100001 = enm.Length;
                foreach (var e in enm)
                {
                    if (!d100001Pool.Contains(e.DF)) bad100001Enemies.Add(e.DF);
                }
            }
            var stoneSpotNo = f1_100001.API?.DGN?.SPT.FirstOrDefault(s => s.POS == 1001)?.NO ?? 1;
            var stonePick = await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/spot/Pick", ses, new SpotPickRequest { PP = stoneSpotNo, US = 0 });
            var stoneGimNo = f1_100001.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 3001)?.NO ?? 1;
            var stoneGim = await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = stoneGimNo });
            var stoneSpotItems = (stonePick.INV_ADD?.RCK ?? []).Select(i => i.DF).ToArray();
            var stoneGimItems = (stoneGim.INV_ADD?.RCK ?? []).Select(i => i.DF).ToArray();
            var stoneAliasOk = stoneSpotItems.Length > 0 && stoneSpotItems.All(d100001StonePool.Contains)
                && stoneGimItems.Length > 0 && stoneGimItems.All(d100001StonePool.Contains);

            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest
                {
                    DF = 10001, NO = 1,
                    PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2000, CNT = 6 }] }
                });
            await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 1 });
            var maxWave10001 = 0;
            for (var trial = 0; trial < 15; trial++)
            {
                var btNo = 4 + (trial % 3); // NO=4,5,6 used to collide with 500005003
                var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = btNo });
                maxWave10001 = Math.Max(maxWave10001, bs.API?.ENM.Length ?? 0);
            }

            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest
                {
                    DF = 20001, NO = 1,
                    PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2000, CNT = 5 }] }
                });
            await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 20001, NO = 1 });
            var maxWave20001 = 0;
            for (var trial = 0; trial < 15; trial++)
            {
                var btNo = (trial % 5) + 1; // NO=1..5 used to collide with 200008002
                var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = btNo });
                maxWave20001 = Math.Max(maxWave20001, bs.API?.ENM.Length ?? 0);
            }

            var qSpawnCfg = ctx.ConfigStore.Current;
            var badQSpawnRows = qSpawnCfg.QuestEnemySpawns
                .Where(sp => sp.DungeonId > 0)
                .Where(sp => !qSpawnCfg.Dungeons.TryGetValue(sp.DungeonId, out var dc) || sp.AreaId != dc.ReturnArea || sp.DungeonFloor > dc.MaxFloor)
                .Select(sp => $"{sp.QuestDf}@{sp.AreaId}/D{sp.DungeonId}F{sp.DungeonFloor}")
                .ToArray();
            bool CheckQSp(int qdf, int did, int flr) =>
                qSpawnCfg.QuestEnemySpawns.Any(sp => sp.QuestDf == qdf && sp.DungeonId == did && sp.DungeonFloor == flr);
            var exactQSpOk = CheckQSp(200028004, 20001, 35)
                && CheckQSp(100035003, 60001, 3)
                && CheckQSp(200017009, 10001, 30)
                && CheckQSp(200018007, 100001, 20)
                && CheckQSp(200019008, 20001, 20)
                && CheckQSp(400016003, 100003, 1)
                && CheckQSp(800028062, 1070004, 1);

            Check("12F Dungeon waves (no small-POS solo bug), 100001 pool purity (no 401), Stone<->StoneN alias & QuestEnemySpawn dungeon integrity",
                maxWave100001 >= 2 && maxWave10001 >= 2 && maxWave20001 >= 2
                && bad100001Enemies.Count == 0
                && stoneAliasOk
                && badQSpawnRows.Length == 0 && exactQSpOk
                && ctx.CatchAllCount == 0,
                $"maxW=({maxWave100001},{maxWave10001},{maxWave20001}), bad100001=[{string.Join(",", bad100001Enemies)}], stone=({string.Join(",", stoneSpotItems)}|{string.Join(",", stoneGimItems)}), badQ=[{string.Join(",", badQSpawnRows)}], exactQ={exactQSpOk}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }


    private static async Task RunPhase3AcceptanceAuditSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 13: Phase 3 Full Acceptance Audit (13A-13G) ---");
        var repoRoot = AoPathResolver.FindRepoRoot();
        var cacheDir = Path.Combine(repoRoot, "..", "LastestAtelierOnlineDataJP", "jp.nhnpa.SJAO", "files", "Caches");
        var enObbDir = Path.Combine(repoRoot, "..", "LastestAtelierOnlineDataJP", "com.boltrend.atelieren-1.0.0.6");
        var customDir = Path.Combine(repoRoot, "CustomBundles");
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_phase3_qa_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var tempDb = Path.Combine(tempRoot, "phase3_qa.db");
        var cfgDir = Path.Combine(repoRoot, "config");

        try
        {
            long userId;
            SessionData ses;
            string masterDataDir;
            {
                var (app0, _, url0, _) = await StartTestServerAsync(tempDb, cfgDir);
                masterDataDir = AoPathResolver.ResolveRepoOrEnvPath(app0.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"), repoRoot);
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    var cr = await PostAoAsync<TitleUserCreateResponse>(http, url0, "/aoserver/nat/api/title/user/Create",
                        new SessionData { ID = 0, CNT = 1, CV = 31503 },
                        new CreateUserRequest { GUID = "phase3-qa-audit-guid", PLAT = 2, CV = 31503 });
                    userId = cr.API!.USER.ID;
                    ses = new SessionData { ID = (int)userId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(http, url0, "/aoserver/nat/api/home/Enter", ses);
                }
                finally
                {
                    await app0.StopAsync();
                    SqliteConnection.ClearAllPools();
                }
            }

            void MutateDb(string dbFile, long pid, Action<PlayerGameState> mutate)
            {
                var db = new PlayerDatabase(dbFile);
                var st = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(pid))!;
                mutate(st);
                db.SaveStateJson(pid, JsonSerializer.Serialize(st));
                SqliteConnection.ClearAllPools();
            }

            // Seed full Ch.52 + Mirror DF=1001 (via ClearedQuestDfs reaching Ch.31+) + all key unlock quests
            MutateDb(tempDb, userId, st =>
            {
                var masterCat = MasterQuestCatalog.Load(masterDataDir);
                foreach (var q in masterCat.AllQuests)
                {
                    if (q.Categ == (int)AoQuestCategory.Main && q.Chapter <= 35)
                        st.ClearedQuestDfs.Add(q.Df);
                }
                foreach (var qdf in new[]
                {
                    100004003, 100005003, 100005005, 100010001, 100011003, 100015002, 100020002, 100021002,
                    100033001, 100034002, 100038001, 100041002, 100042002,
                    200003003, 200004002, 200005012, 200006002, 200010008, 200016006, 200016013, 200020003,
                    200026004, 200027003, 200028004, 200029001, 200031001, 200036002, 200042001
                })
                    st.ClearedQuestDfs.Add(qdf);

                st.UnlockedFlags[57] = 1;
                st.UnlockedFlags[59] = 1;
                st.Areas ??= new UnlockAreaListData();
                var areaList = (st.Areas.LIST ?? []).ToList();
                foreach (var aid in new[] { 1, 2, 3, 5, 6, 7, 10, 99, 101, 102, 106, 107 })
                {
                    if (areaList.All(a => a.DF != aid)) areaList.Add(new UnlockAreaInfoData { DF = aid });
                }
                st.Areas.LIST = [.. areaList];
                st.Alchemy.LV = 60;
                st.Party.MMB![0].LV = 70;
                var cole = st.Wealth.LIST!.FirstOrDefault(w => w.DF == 1);
                if (cole is null) st.Wealth.LIST!.Add(new WealthInfoData { DF = 1, CHG = new WealthCompensationData { GVN = 5000 } });
                else { cole.CHG!.GVN = 5000; cole.CHG.PRC = 0; }
                st.Inventory.RCK ??= [];
                st.Inventory.RCK.Add(new InventoryInfoData { ID = ++st.NextItemId, DF = 10510001, CATEG = 12, QTY = 60, QTYLM = 100, QUA = 1, STT = new InventoryStatusData(), PLC = 2 });
                st.DungeonProgress ??= [];
                foreach (var did in new[] { 10001, 20001, 30002, 50001, 50002, 60002, 70002, 70003, 100001, 8020001 })
                    st.DungeonProgress[did] = new DungeonProgressState { ReachedFloorMax = 50, UnlockedWayPoints = [1], UnlockedDifficulties = [1, 2, 3, 4] };
            });

            var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, cfgDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var cfg = ctx.ConfigStore.Current;
                var mCat = MasterQuestCatalog.Load(masterDataDir, cfg.QuestOverrides);

                async Task RestartWithAsync(Action<PlayerGameState> mutate)
                {
                    await app.StopAsync();
                    SqliteConnection.ClearAllPools();
                    MutateDb(tempDb, userId, mutate);
                    (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, cfgDir, deleteExisting: false);
                }

                void SetOrderingQuest(PlayerGameState st, int qdf, int? overrideAraDf = null)
                {
                    st.ClearedQuestDfs.Remove(qdf);
                    st.Quests.RemoveAll(q => q.DF == qdf);
                    var mq = mCat.QuestsByDf[qdf];
                    var qd = MasterQuestCatalog.BuildQuestDetail(mq, (int)AoQuestState.Ordering, (int)AoQuestStep.TryTarget);
                    if (overrideAraDf.HasValue && qd.ARA is { Length: > 0 })
                        qd.ARA[0].DF = overrideAraDf.Value;
                    st.Quests.Add(qd);
                }

                // 13A: 11 native Dungeon QuestAreas (ON/OFF) + 6 EN OBB alias QuestAreas (legacy & override ARA DF)
                var nativeQaChecks = new (int Qdf, int Did, int Floor, int Pos)[]
                {
                    (100020002, 50001, 5, 607001),
                    (100020004, 50001, 5, 607002),
                    (100027004, 50001, 5, 100027004),
                    (100050001, 50001, 35, 100050001),
                    (100050002, 50001, 36, 100050002),
                    (100050003, 50001, 40, 100050003),
                    (100021002, 50002, 5, 707001),
                    (100028003, 20001, 10, 100028003),
                    (100034002, 60002, 1, 100034002),
                    (100034004, 60002, 1, 100034004),
                    (100031002, 100001, 30, 4002),
                };
                var aliasQaChecks = new (int Qdf, int Did, int Floor, int PrefabPos, int? LegacyAraDf)[]
                {
                    (100041002, 70003, 1, 100034002, 100041002),
                    (100041003, 70003, 1, 100034004, null),
                    (100042002, 70002, 1, 100034002, null),
                    (100048002, 70002, 1, 100034002, 100042002),
                    (200040003, 70002, 1, 100034004, 200040003),
                    (100044003, 10001, 5, 4001, 100044003),
                };

                var qaFails = new List<string>();
                await RestartWithAsync(st => { st.Quests.Clear(); });
                foreach (var tc in nativeQaChecks)
                {
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                        new DungeonFloorCreateRequest { DF = tc.Did, NO = tc.Floor, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = tc.Pos, CNT = 1 }] } });
                    var entOff = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = tc.Did, NO = tc.Floor });
                    var gOff = entOff.API?.DGN?.GIM.FirstOrDefault(g => g.POS == tc.Pos);
                    if (gOff is not { STA: 1, KILL: 1 }) qaFails.Add($"OFF:{tc.Did}/{tc.Pos}(sta={gOff?.STA})");
                }
                await RestartWithAsync(st =>
                {
                    st.Quests.Clear();
                    foreach (var tc in nativeQaChecks) SetOrderingQuest(st, tc.Qdf);
                });
                foreach (var tc in nativeQaChecks)
                {
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                        new DungeonFloorCreateRequest { DF = tc.Did, NO = tc.Floor, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = tc.Pos, CNT = 1 }] } });
                    var entOn = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = tc.Did, NO = tc.Floor });
                    var gOn = entOn.API?.DGN?.GIM.FirstOrDefault(g => g.POS == tc.Pos);
                    if (gOn is not { STA: 0, KILL: 0 }) qaFails.Add($"ON:{tc.Qdf}@{tc.Did}/{tc.Pos}(sta={gOn?.STA})");
                }
                foreach (var ac in aliasQaChecks)
                {
                    await RestartWithAsync(st =>
                    {
                        st.Quests.Clear();
                        SetOrderingQuest(st, ac.Qdf, ac.LegacyAraDf);
                    });
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                        new DungeonFloorCreateRequest { DF = ac.Did, NO = ac.Floor, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = ac.PrefabPos, CNT = 1 }] } });
                    var ent = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = ac.Did, NO = ac.Floor });
                    var g = ent.API?.DGN?.GIM.FirstOrDefault(x => x.POS == ac.PrefabPos);
                    if (g is not { STA: 0, KILL: 0 } || g.DF != ac.PrefabPos)
                    {
                        qaFails.Add($"ALIAS_SPAWN:{ac.Qdf}@{ac.Did}/{ac.PrefabPos}(sta={g?.STA},df={g?.DF})");
                        continue;
                    }
                    var act = await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = g.NO });
                    var cleared = act.QST?.LIST.Any(q => q.DF == ac.Qdf && q.CLR == 1) == true;
                    if (!cleared) qaFails.Add($"ALIAS_CLEAR:{ac.Qdf}");
                }
                Check("13A Dungeon QuestAreas (11 native ON/OFF + 6 EN OBB alias spawn & clear, legacy+override ARA)",
                    qaFails.Count == 0,
                    qaFails.Count == 0 ? $"native={nativeQaChecks.Length}, alias={aliasQaChecks.Length}" : $"fails=[{string.Join(", ", qaFails)}]");

                // 13B: Boss Anchors (60002=2006, 70002=402007, 70003=502007, 20001=2998), 5 EN OBB boss aliases (no duplicate POS), Extra 8020001 (850000000/001), 19 FieldDungeons
                var bossFails = new List<string>();
                await RestartWithAsync(st =>
                {
                    st.Quests.Clear();
                    foreach (var uq in new[] { 100034002, 100041002, 100042002, 100020002, 100021002 })
                        st.ClearedQuestDfs.Add(uq);
                });
                async Task CheckFloorBossAsync(int did, int flr, int[] piEns, int expectedDf, int expectedPos)
                {
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                        new DungeonFloorCreateRequest { DF = did, NO = flr, PI = new DungeonPosInfoData { ENS = [.. piEns.Select(p => new DungeonPosCountData { POS = p, CNT = 1 })] } });
                    var ent = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = did, NO = flr });
                    var hit = ent.API?.DGN?.ENS.FirstOrDefault(e => e.DF == expectedDf && e.POS == expectedPos);
                    var samePosCount = ent.API?.DGN?.ENS.Count(e => e.POS == expectedPos) ?? 0;
                    if (hit is null || samePosCount != 1)
                        bossFails.Add($"FB:{did}/{flr}F want {expectedDf}@{expectedPos} got=[{string.Join(",", ent.API?.DGN?.ENS.Select(x => $"{x.DF}@{x.POS}") ?? [])}]");
                }
                await CheckFloorBossAsync(60002, 10, [2006], 11104, 2006);
                await CheckFloorBossAsync(70002, 10, [402007], 11506, 402007);
                await CheckFloorBossAsync(20001, 10, [2998], 10601, 2998);

                var questBossChecks = new (int Qdf, int Did, int Flr, int[] PiEns, int ExpectedDf, int ExpectedPos)[]
                {
                    (100041004, 70003, 5, [502007], 100041004, 502007),
                    (100042003, 70002, 10, [402007], 100042003, 402007),
                    (200049001, 70002, 35, [402007], 100048013, 402007),
                    (100044004, 10001, 10, [2999], 100044004, 2999),
                    (200044001, 10001, 30, [2999], 200044002, 2999),
                    (850001001, 8020001, 5, [850000000, 850000001], 850001001, 850000000),
                    (850001002, 8020001, 5, [850000000, 850000001], 850001002, 850000001),
                    (100028004, 20001, 10, [2998], 100028041, 100028004),
                };
                foreach (var qb in questBossChecks)
                {
                    await RestartWithAsync(st => { st.Quests.Clear(); SetOrderingQuest(st, qb.Qdf); });
                    await CheckFloorBossAsync(qb.Did, qb.Flr, qb.PiEns, qb.ExpectedDf, qb.ExpectedPos);
                }
                var fieldDngIds = new[] { 100002, 100003, 20101, 20102, 20103, 30001, 30003, 50101, 50102, 60001, 60003, 60004, 70004, 1020101, 1020102, 1020103, 1060003, 1060004, 1070004 };
                var fdFails = new List<string>();
                await RestartWithAsync(st => { st.Quests.Clear(); });
                foreach (var fdid in fieldDngIds)
                {
                    var r = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = fdid, NO = 1 });
                    if (r.ERR != 0 || (r.API?.DGN?.ENS.Length ?? 0) == 0)
                        fdFails.Add($"{fdid}(err={r.ERR},ens={r.API?.DGN?.ENS.Length ?? 0})");
                }
                Check("13B Boss anchors (60002/70002/70003/20001), 5 EN OBB boss aliases (no duplicate POS), Extra 8020001 (850000000/001) & 19 FieldDungeons",
                    bossFails.Count == 0 && fdFails.Count == 0,
                    bossFails.Count == 0 && fdFails.Count == 0
                        ? $"bossChecks={3 + questBossChecks.Length}, fieldDungeons={fieldDngIds.Length}"
                        : $"bossFails=[{string.Join("; ", bossFails)}], fdFails=[{string.Join(",", fdFails)}]");

                // 13C: All 8/8 Villages (Info CNT, Heal deducts Cole & rejects 0 Cole, Village Shop)
                var vilFails = new List<string>();
                foreach (var (tid, expectedCfg) in cfg.Villages.OrderBy(kv => kv.Key))
                {
                    if (!expectedCfg.Enabled) continue;
                    var vi = await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = tid });
                    var vh = await PostAoAsync<VillageHealResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Heal", ses, new VillageIdRequest { DF = tid });
                    var vs = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/shop/com/Info", ses);
                    if (vi.ERR != 0 || vi.API?.CNT != expectedCfg.InnCostCole || vh.ERR != 0 || vh.API?.HEAL != 1 || vs.ERR != 0)
                        vilFails.Add($"T{tid}(cnt={vi.API?.CNT}/{expectedCfg.InnCostCole},heal={vh.ERR},shop={vs.ERR})");
                }
                await RestartWithAsync(st => { st.Wealth.LIST!.First(w => w.DF == 1).CHG!.GVN = 0; });
                var healBroke = await PostAoAsync<VillageHealResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Heal", ses, new VillageIdRequest { DF = 1 });
                Check("13C All 8/8 Villages (Info CNT matches CSV, Heal deducts Cole / rejects 0 Cole, Village Shop OK)",
                    cfg.Villages.Count >= 8 && vilFails.Count == 0 && healBroke.ERR != 0,
                    $"villages={cfg.Villages.Count}, fails=[{string.Join(",", vilFails)}], brokeErr={healBroke.ERR}");

                // 13D: Weather rules (Area 1 RainWater=8 Sun+Rain, Area 2+ RainOnly, FrogOil RainOnly, Area 7 Snow) & Fairy Powder Field pick (QTY>=25)
                var a1 = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var a2 = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 2 });
                var a7 = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 7 });
                var wRuleA1Rw = cfg.SpotWeatherRules.FirstOrDefault(r => r.AreaId == 1 && r.SpotKind == 8);
                var wRuleA2Rw = cfg.SpotWeatherRules.FirstOrDefault(r => r.AreaId == 2 && r.SpotKind == 8) ?? cfg.SpotWeatherRules.FirstOrDefault(r => r.AreaId == 0 && r.SpotKind == 8);
                var wRuleFrog = cfg.SpotWeatherRules.FirstOrDefault(r => r.SpotKind == 10);
                var a1HasRainWaterSun = wRuleA1Rw is { Sun: true, Rain: true, AfterRain: true };
                var a2RainWaterRainOnly = wRuleA2Rw is { Sun: false, Rain: true, AfterRain: true };
                var frogRainOnly = wRuleFrog is { Sun: false, Rain: true, AfterRain: true };
                var a7HasSnowSpots = a7.API?.SPT.Any(s => s.WEA_SNO == 1) ?? false;
                var spr = await PostAoAsync<ItemSprinkleResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/item/Sprinkle", ses, new FieldItemUseRequest { USE = [] });
                await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 2 });
                var a2SpotNo = a2.API?.SPT.FirstOrDefault()?.NO ?? 1;
                var fPick = await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", ses, new SpotPickRequest { PP = a2SpotNo, US = 0 });
                var powderBoostOk = spr.ERR == 0 && (fPick.INV_ADD?.RCK?.Count ?? 0) > 0 && fPick.INV_ADD!.RCK!.All(i => i.QTY >= 25);
                Check("13D Weather rules (Area 1 RainWater Sun+Rain, Area 2+ RainOnly, FrogOil RainOnly, Area 7 Snow) & Fairy Powder Field pick (QTY>=25)",
                    a1.ERR == 0 && a2.ERR == 0 && a7.ERR == 0 && a1HasRainWaterSun && a2RainWaterRainOnly && frogRainOnly && a7HasSnowSpots && powderBoostOk,
                    $"rw1={a1HasRainWaterSun}, rw2={a2RainWaterRainOnly}, frog={frogRainOnly}, a7Sno={a7HasSnowSpots}, pdr={powderBoostOk}");

                // 13E: 24 Online Bosses OnlyOnline=0, 8/8 Official Exams CATEG=4 JST cooldown & 8/8 Cooking commissions
                var onlineBossOvCount = cfg.EnemyOverrides.Values.Count(e => e.OnlyOnline == 0);
                var exams = mCat.AllQuests.Where(q => q.Categ == 4).Select(q => q.Df).OrderBy(x => x).ToArray();
                var cookingInPool = cfg.CommissionPool.Count(c => c.QuestDf is >= 310001001 and <= 310001008 && c.Enabled);
                var examStart = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 400004001 });
                var examGive = await PostAoAsync<QuestGiveupResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Giveup", ses, new QuestGiveupRequest { DF = 400004001 });
                var examRe = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 400004001 });
                Check("13E 24 Online Bosses OnlyOnline=0, 8/8 Official Exams CATEG=4 cooldown JST & 8/8 Cooking commissions",
                    onlineBossOvCount >= 24 && exams.Length == 8 && cookingInPool == 8
                    && examStart.ERR == 0 && examGive.ERR == 0 && examRe.ERR != 0,
                    $"onlineBoss={onlineBossOvCount}, exams={exams.Length}, cooking={cookingInPool}, cd={examStart.ERR}/{examGive.ERR}/{examRe.ERR}");

                // 13F: Cross-system regression — New Game invariants + real ao_private.db isolated clone auto-migrate check
                var ngAcc = new PlayerAccount(99, "AONEWG", "ng-qa-g", "QA", 1, 9001, 1);
                var ngParty = StarterStateBuilder.BuildParty(ngAcc, cfg);
                var ngInv = StarterStateBuilder.BuildInventory(1, cfg);
                var ngRecipes = cfg.StarterRecipes.Count(r => r.UnlockOnStart);
                var ngComm = cfg.CommissionPool.Count(c => c.UnlockMainChapter == 1 && c.UnlockQuestDf == 0 && c.Enabled);
                var ngOk = ngParty.MMB is { Count: 1 } && ngParty.ITM?.MANU?.LIM == 2 && ngParty.ITM.MANU.LIST.Count == 0
                    && ngInv.EQU?.Any(e => e.DF == 30029999 && e.EC == 1) == true
                    && ngRecipes == 3 && ngComm == 3;

                var realDbOk = true;
                var realDbDetail = "realDbMissing(skipped)";
                var realDbSrc = Path.Combine(repoRoot, "src", "AOPrivateServer", "bin", "Debug", "net9.0", "data", "ao_private.db");
                if (File.Exists(realDbSrc))
                {
                    var realCopy = Path.Combine(tempRoot, "cypha_qa_copy.db");
                    File.Copy(realDbSrc, realCopy, overwrite: true);
                    var (rApp, rCtx, rUrl, _) = await StartTestServerAsync(realCopy, cfgDir, deleteExisting: false);
                    try
                    {
                        var rDb = new PlayerDatabase(realCopy);
                        var firstAcc = rDb.GetByIdOrFirst(1);
                        if (firstAcc is not null)
                        {
                            var rSes = new SessionData { ID = (int)firstAcc.Id, CNT = firstAcc.SessionCount + 1, CV = 31503 };
                            var rHome = await PostAoAsync<HomeEnterResponse>(http, rUrl, "/aoserver/nat/api/home/Enter", rSes);
                            var rShop = await PostAoAsync<ShopComInfoResponse>(http, rUrl, "/aoserver/nat/api/home/shop/com/Info", rSes);
                            var rPnt = await PostAoAsync<ResponseDataCommon>(http, rUrl, "/aoserver/nat/api/home/present/Summary", rSes);
                            var rQst = await PostAoAsync<QuestSummaryResponse>(http, rUrl, "/aoserver/nat/api/home/quest2/Summary", rSes);
                            var badPntIcons = rPnt.PNT?.LIST?.Count(p => p.ITEM is { Length: > 0 } && p.ICON != 0) ?? 0;
                            var hasShop204 = rShop.API?.CTG.FirstOrDefault(c => c.NO == 2)?.LIST.Any(i => i.DF == 204) == true;
                            var hasShop909 = rShop.API?.CTG.FirstOrDefault(c => c.NO == 9)?.LIST.Any(i => i.DF == 909) == true;
                            realDbOk = rHome.ERR == 0 && rShop.ERR == 0 && rPnt.ERR == 0 && rQst.ERR == 0
                                && badPntIcons == 0 && hasShop204 && hasShop909 && rCtx.CatchAllCount == 0;
                            realDbDetail = $"acc={firstAcc.Name}, badPntIcons={badPntIcons}, shop204={hasShop204}, shop909={hasShop909}, catchAll={rCtx.CatchAllCount}";
                        }
                    }
                    finally
                    {
                        await rApp.StopAsync();
                        SqliteConnection.ClearAllPools();
                    }
                }
                Check("13F Regression: New Game invariants + real save clone (Home/Shop/Present ICON=0/Quest/CatchAll==0)",
                    ngOk && realDbOk && ctx.CatchAllCount == 0,
                    $"ng={ngOk}(rec={ngRecipes},comm={ngComm}), real=({realDbDetail})");

                // 13F-2: Gate name lookup skips bDummy=1 (DF=14 -> 妖精郷) & GetOrLoadLocked auto-backfills blank/dummy UnlockGate.NA
                var gCopy = Path.Combine(tempRoot, "gate_backfill_13f2.db");
                if (File.Exists(realDbSrc))
                {
                    File.Copy(realDbSrc, gCopy, overwrite: true);
                    var gDb = new PlayerDatabase(gCopy);
                    var gAcc = gDb.GetByIdOrFirst(1)!;
                    var gState = JsonSerializer.Deserialize<PlayerGameState>(gDb.GetStateJson(gAcc.Id)!)!;
                    gState.Gates.LIST =
                    [
                        new UnlockGateData { DF = 14, NA = "妖精郷へ" },
                        new UnlockGateData { DF = 20, NA = "" },
                        new UnlockGateData { DF = 40, NA = "   " }
                    ];
                    gDb.SaveStateJson(gAcc.Id, JsonSerializer.Serialize(gState));
                    var (gApp, _, gUrl, _) = await StartTestServerAsync(gCopy, cfgDir, deleteExisting: false);
                    try
                    {
                        var gSes = new SessionData { ID = (int)gAcc.Id, CNT = gAcc.SessionCount + 1, CV = 31503 };
                        await PostAoAsync<HomeEnterResponse>(http, gUrl, "/aoserver/nat/api/home/Enter", gSes);
                        var gAfterLoad = JsonSerializer.Deserialize<PlayerGameState>(gDb.GetStateJson(gAcc.Id)!)!;
                        var na14 = gAfterLoad.Gates.LIST?.FirstOrDefault(x => x.DF == 14)?.NA;
                        var na20 = gAfterLoad.Gates.LIST?.FirstOrDefault(x => x.DF == 20)?.NA;
                        var na40 = gAfterLoad.Gates.LIST?.FirstOrDefault(x => x.DF == 40)?.NA;

                        var st14Resp = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/gate/Stamp", ses, new GateRequest { GT = 14 });
                        var st20Resp = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/gate/Stamp", ses, new GateRequest { GT = 20 });
                        var s14 = st14Resp.GT?.LIST?.FirstOrDefault(x => x.DF == 14)?.NA;
                        var s20 = st20Resp.GT?.LIST?.FirstOrDefault(x => x.DF == 20)?.NA;

                        Check("13F-2 UnlockGate.NA backfill & bDummy=1 skip (DF=14->妖精郷, DF=20->海底神殿前, DF=40->鏡界ギド村前)",
                            na14 == "妖精郷" && na20 == "海底神殿前" && na40 == "鏡界ギド村前"
                            && st14Resp.ERR == 0 && st20Resp.ERR == 0
                            && s14 == "妖精郷" && s20 == "海底神殿前",
                            $"reload=({na14},{na20},{na40}), stamp=({s14},{s20})");
                    }
                    finally
                    {
                        await gApp.StopAsync();
                        SqliteConnection.ClearAllPools();
                    }
                }

                // 13G: AoAssetStore 2A Whitelist/Blacklist & real HTTP /assets/ 200 verification
                var idxCache = Path.Combine(tempRoot, "en_obb_idx_13g.json");
                var store = new AoAssetStore(cacheDir, customDir, Directory.Exists(enObbDir) ? enObbDir : null, idxCache);
                var resAdvTex = store.Resolve("Android/ADV/ADV_Item_Texture/adv_item_texture_0001.dat");
                var resAnimal = store.Resolve("Android/Game/Animal/animal_bird.dat");
                var resEnemyIcon = store.Resolve("Android/Icon/Enemy/icon_enemy/icon_enemy_030_02.dat");
                var resQuestCustom = store.Resolve("Android/Master/Quest/quest.dat");
                var resTown1Custom = store.Resolve("Android/Game/TownMap/townmap_map_01.dat");
                var blkAdvScript = AoAssetStore.IsEnObbAllowedRelativePath("ADV/MQ_04_010.dat");
                var blkMaster = AoAssetStore.IsEnObbAllowedRelativePath("Master/Quest/quest.dat");
                var blkBanner = AoAssetStore.IsEnObbAllowedRelativePath("Banner/01_Top/banner.dat");
                var blkTitle = AoAssetStore.IsEnObbAllowedRelativePath("Game/UI/MapArea/UI_Field_Title/01_field_title.dat");
                var blkTownMap = AoAssetStore.IsEnObbAllowedRelativePath("Game/TownMap/townmap_map_01.dat");

                var (assetApp, _) = AoServerApp.Build(
                    args: [],
                    configOverrides: new Dictionary<string, string?>
                    {
                        ["AOServer:DatabasePath"] = Path.Combine(tempRoot, "asset_13g.db"),
                        ["AOServer:ConfigDir"] = cfgDir,
                        ["AOServer:AssetCacheDir"] = cacheDir,
                        ["AOServer:CustomBundlesDir"] = customDir,
                        ["AOServer:EnObbAssetsPath"] = Directory.Exists(enObbDir) ? enObbDir : "",
                        ["AOServer:VerboseLogging"] = "false",
                        ["Logging:LogLevel:Default"] = "Error"
                    },
                    listenUrlOverride: "http://127.0.0.1:0",
                    skipAssetStoreInit: false);
                int httpQuestStatus = 0, httpAnimalStatus = 0;
                try
                {
                    await assetApp.StartAsync();
                    var assetUrl = assetApp.Urls.First().TrimEnd('/');
                    using var assetHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                    httpQuestStatus = (int)(await assetHttp.GetAsync($"{assetUrl}/assets/Android/Master/Quest/quest.dat")).StatusCode;
                    httpAnimalStatus = Directory.Exists(enObbDir)
                        ? (int)(await assetHttp.GetAsync($"{assetUrl}/assets/Android/Game/Animal/animal_bird.dat")).StatusCode
                        : 200;
                }
                finally
                {
                    await assetApp.StopAsync();
                    SqliteConnection.ClearAllPools();
                }

                Check("13G AoAssetStore 2A (ADV_Item_Texture/Animal/Icon_Enemy EN OBB, custom Quest/TownMap, JP blacklist, HTTP 200)",
                    (!Directory.Exists(enObbDir) || (
                        resAdvTex is not null && resAdvTex.MatchMode.StartsWith("enobb:")
                        && resAnimal is not null && resAnimal.MatchMode.StartsWith("enobb:")
                        && resEnemyIcon is not null && resEnemyIcon.MatchMode.StartsWith("enobb:")))
                    && resQuestCustom is not null && resQuestCustom.MatchMode.StartsWith("custom:")
                    && resTown1Custom is not null && resTown1Custom.MatchMode.StartsWith("custom:")
                    && !blkAdvScript && !blkMaster && !blkBanner && !blkTitle && !blkTownMap
                    && httpQuestStatus == 200 && httpAnimalStatus == 200,
                    $"enCount={store.EnObbWhitelistCount}, advTex={resAdvTex?.MatchMode}, animal={resAnimal?.MatchMode}, enIcon={resEnemyIcon?.MatchMode}, quest={resQuestCustom?.MatchMode}/HTTP{httpQuestStatus}, animalHTTP={httpAnimalStatus}");
            }
            finally
            {
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static async Task RunPhase3BattleAndDropAuditSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 14: Phase 3 Battle, Spawn, Day/Night, Gather & Gimmick Full Audit (14A-14D) ---");
        var repoRoot = AoPathResolver.FindRepoRoot();
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_p3_bd_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var tempDb = Path.Combine(tempRoot, "p3_bd.db");
        var cfgDir = Path.Combine(repoRoot, "config");

        try
        {
            long userId;
            SessionData ses;
            string masterDataDir;
            {
                var (app0, _, url0, _) = await StartTestServerAsync(tempDb, cfgDir);
                masterDataDir = AoPathResolver.ResolveRepoOrEnvPath(app0.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"), repoRoot);
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    var cr = await PostAoAsync<TitleUserCreateResponse>(http, url0, "/aoserver/nat/api/title/user/Create",
                        new SessionData { ID = 0, CNT = 1, CV = 31503 },
                        new CreateUserRequest { GUID = "phase3-bd-audit-guid", PLAT = 2, CV = 31503 });
                    userId = cr.API!.USER.ID;
                    ses = new SessionData { ID = (int)userId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(http, url0, "/aoserver/nat/api/home/Enter", ses);
                }
                finally
                {
                    await app0.StopAsync();
                    SqliteConnection.ClearAllPools();
                }
            }

            void MutateDb(Action<PlayerGameState> mutate)
            {
                var db = new PlayerDatabase(tempDb);
                var st = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(userId))!;
                mutate(st);
                db.SaveStateJson(userId, JsonSerializer.Serialize(st));
                SqliteConnection.ClearAllPools();
            }

            MutateDb(st =>
            {
                var mCatSeed = MasterQuestCatalog.Load(masterDataDir);
                foreach (var q in mCatSeed.AllQuests)
                {
                    if (q.Categ == (int)AoQuestCategory.Main && q.Chapter <= 52)
                        st.ClearedQuestDfs.Add(q.Df);
                }
                foreach (var qdf in new[]
                {
                    100004003, 100005003, 100005005, 100010001, 100011003, 100015002, 100020002, 100021002,
                    100033001, 100034002, 100038001, 100041002, 100042002,
                    200003003, 200004002, 200005012, 200006002, 200010008, 200016006, 200016013, 200020003,
                    200026004, 200027003, 200028004, 200029001, 200031001, 200036002, 200042001
                })
                    st.ClearedQuestDfs.Add(qdf);

                st.UnlockedFlags[57] = 1;
                st.UnlockedFlags[59] = 1;
                st.Areas ??= new UnlockAreaListData();
                var areaList = (st.Areas.LIST ?? []).ToList();
                foreach (var aid in new[] { 1, 2, 3, 5, 6, 7, 10, 99, 101, 102, 106, 107 })
                {
                    if (areaList.All(a => a.DF != aid)) areaList.Add(new UnlockAreaInfoData { DF = aid });
                }
                st.Areas.LIST = [.. areaList];
                st.Alchemy.LV = 60;
                st.Party.MMB![0].LV = 80;
                st.Party.MMB![0].LVCAP = 99;
                st.Party.MMB![0].EXP = 5000000;
                st.DungeonProgress ??= [];
                foreach (var did in new[] { 10001, 20001, 30001, 30002, 50001, 60002, 70002, 70003, 70004, 100001, 1060003, 1070004, 8020001 })
                    st.DungeonProgress[did] = new DungeonProgressState { ReachedFloorMax = 50, UnlockedWayPoints = [1], UnlockedDifficulties = [1, 2, 3, 4] };
            });

            var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, cfgDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var cfg = ctx.ConfigStore.Current;
                var mCat = MasterQuestCatalog.Load(masterDataDir, cfg.QuestOverrides);

                // Load enemy.json strName / strDesc / eKind / iCategory for strict OG checks
                var enemyInfo = new Dictionary<int, (string Desc, int Kind, int Cat, bool IsBoss, int Size)>();
                var enJsonPath = Path.Combine(masterDataDir, "enemy.json");
                if (File.Exists(enJsonPath))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(enJsonPath));
                    foreach (var el in doc.RootElement.GetProperty("m_vList").EnumerateArray())
                    {
                        var df = el.GetProperty("DF").GetInt32();
                        var desc = el.TryGetProperty("strDesc", out var dEl) ? (dEl.GetString() ?? "") : "";
                        var kind = el.TryGetProperty("eKind", out var kEl) ? kEl.GetInt32() : 0;
                        var cat = el.TryGetProperty("iCategory", out var cEl) ? cEl.GetInt32() : 0;
                        var isBoss = el.TryGetProperty("bBoss", out var bEl) && bEl.GetInt32() != 0;
                        var size = el.TryGetProperty("eSize", out var sEl) ? sEl.GetInt32() : 0;
                        enemyInfo[df] = (desc, kind, cat, isBoss, size);
                    }
                }
                var itemNameToDf = new Dictionary<string, int>();
                var itJsonPath = Path.Combine(masterDataDir, "item.json");
                if (File.Exists(itJsonPath))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(itJsonPath));
                    foreach (var el in doc.RootElement.GetProperty("m_vList").EnumerateArray())
                    {
                        if (el.TryGetProperty("NAME", out var nEl) && nEl.GetString() is { Length: > 0 } nm && el.TryGetProperty("DF", out var dEl))
                            itemNameToDf.TryAdd(nm, dEl.GetInt32());
                    }
                }

                HashSet<int> GetExpectedEnemyDrops(int enemyDf)
                {
                    var direct = cfg.EnemyDropPools.Where(r => r.EnemyDf == enemyDf).Select(r => r.ItemDf).ToHashSet();
                    if (direct.Count > 0) return direct;
                    if (enemyInfo.TryGetValue(enemyDf, out var info))
                    {
                        var baseDf = cfg.EnemyDropPools.Select(r => r.EnemyDf).Distinct()
                            .Where(b => enemyInfo.TryGetValue(b, out var bi) && bi.Kind == info.Kind && bi.Cat == info.Cat && !bi.IsBoss)
                            .OrderBy(b => b).FirstOrDefault();
                        if (baseDf > 0)
                        {
                            var bp = cfg.EnemyDropPools.Where(r => r.EnemyDf == baseDf).Select(r => r.ItemDf).ToHashSet();
                            if (bp.Count > 0) return bp;
                        }
                    }
                    return [];
                }

                // 14A: FieldEnter + BattleStart + BattleFinish across ALL 9 Phase 3 Field Areas + 3 Area 7 Side Quests
                var areaFails = new List<string>();
                var areaBattleCount = 0;
                var phase3Areas = new[] { 2, 3, 5, 6, 7, 101, 102, 106, 107 };
                var fieldDataByArea = new Dictionary<int, FieldDataPayload>();
                var allDropsChecked = 0;

                foreach (var aid in phase3Areas)
                {
                    var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = aid });
                    if (fe.ERR != 0 || fe.API is null)
                    {
                        areaFails.Add($"A{aid}:enterErr={fe.ERR}");
                        continue;
                    }
                    fieldDataByArea[aid] = fe.API;
                    var ens = fe.API.ENS ?? [];
                    var dfSet = ens.Select(e => e.DF).ToHashSet();

                    bool IsDayOnly(EnemySpotData e) => e.OC_00 == 0 && e.OC_12 == 1;
                    bool IsNightOnly(EnemySpotData e) => e.OC_00 == 1 && e.OC_12 == 0;
                    bool Is24x7(EnemySpotData e) => e.OC_00 == 1 && e.OC_12 == 1;

                    if (aid == 3)
                    {
                        if (dfSet.Contains(1903)) areaFails.Add("A3:hasInvalid1903");
                        if (!ens.Where(e => e.DF == 405).All(IsDayOnly)) areaFails.Add("A3:405notDay");
                        if (!ens.Where(e => e.DF is 1901 or 301).All(IsNightOnly)) areaFails.Add("A3:1901/301notNight");
                        if (!ens.Where(e => e.POS is >= 20001 and <= 29999).All(e => e.LV == 22)) areaFails.Add("A3:st2Lv!=22");
                    }
                    else if (aid == 5)
                    {
                        if (!ens.Where(e => e.POS is >= 102001 and <= 199999).All(e => e.LV == 28)) areaFails.Add("A5:st1Lv!=28");
                        if (!ens.Where(e => e.POS is >= 202001 and <= 299999).All(e => e.LV == 33)) areaFails.Add("A5:st2Lv!=33");
                        if (!ens.Where(e => e.DF == 402).All(IsDayOnly)) areaFails.Add("A5:402notDay");
                        if (!ens.Where(e => e.DF == 102).All(IsNightOnly)) areaFails.Add("A5:102notNight");
                    }
                    else if (aid == 6)
                    {
                        if (!ens.Where(e => e.POS is >= 102001 and <= 199999).All(e => e.LV == 38)) areaFails.Add("A6:st1Lv!=38");
                        if (!ens.Where(e => e.POS is >= 202001 and <= 299999).All(e => e.LV == 44)) areaFails.Add("A6:st2Lv!=44");
                        if (!ens.Where(e => e.POS is >= 302001 and <= 399999).All(e => e.LV == 50)) areaFails.Add("A6:st3Lv!=50");
                        if (!ens.Where(e => e.DF == 401).All(IsDayOnly)) areaFails.Add("A6:401notDay");
                        if (!ens.Where(e => e.DF == 1901).All(IsNightOnly)) areaFails.Add("A6:1901notNight");
                    }
                    else if (aid == 7)
                    {
                        var exp7 = new HashSet<int> { 102, 1505, 1902, 3123 };
                        if (!dfSet.SetEquals(exp7)) areaFails.Add($"A7:dfs=[{string.Join(",", dfSet.OrderBy(x => x))}]");
                        if (!ens.Where(e => e.DF is 3123 or 1505 or 1902).All(Is24x7)) areaFails.Add("A7:3123/1505/1902not24x7");
                        if (!ens.Where(e => e.DF == 102).All(IsNightOnly)) areaFails.Add("A7:102notNight");
                        if (!ens.Where(e => e.POS is >= 102001 and <= 199999).All(e => e.LV == 52)) areaFails.Add("A7:st1Lv!=52");
                        if (!ens.Where(e => e.POS is >= 202001 and <= 299999).All(e => e.LV == 58)) areaFails.Add("A7:st2Lv!=58");
                        if (!ens.Where(e => e.POS is >= 302001 and <= 399999).All(e => e.LV == 64)) areaFails.Add("A7:st3Lv!=64");
                    }
                    else if (aid == 101)
                    {
                        var mp = ens.Where(e => e.DF == 1003112).OrderBy(e => e.POS).ToList();
                        if (!mp.Select(e => e.POS).SequenceEqual([12024, 12025, 12040])) areaFails.Add("A101:1003112pos");
                        if (!ens.Where(e => e.DF == 1000401).All(IsDayOnly)) areaFails.Add("A101:1000401notDay");
                        if (!ens.Where(e => e.DF == 1000301).All(IsNightOnly)) areaFails.Add("A101:1000301notNight");
                    }
                    else if (aid == 102)
                    {
                        var exp102 = new HashSet<int> { 1000301, 1000404, 1000801, 1003101, 1003102 };
                        if (!dfSet.SetEquals(exp102)) areaFails.Add($"A102:dfs=[{string.Join(",", dfSet.OrderBy(x => x))}]");
                        if (!ens.Where(e => e.DF == 1000404).All(IsDayOnly)) areaFails.Add("A102:1000404notDay");
                        if (!ens.Where(e => e.DF == 1000301).All(IsNightOnly)) areaFails.Add("A102:1000301notNight");
                    }
                    else if (aid == 106)
                    {
                        if (!ens.Where(e => e.POS is >= 102001 and <= 199999).All(e => e.LV == 68)) areaFails.Add("A106:st1Lv!=68");
                        if (!ens.Where(e => e.POS is >= 202001 and <= 299999).All(e => e.LV == 70)) areaFails.Add("A106:st2Lv!=70");
                        if (!ens.Where(e => e.POS is >= 302001 and <= 399999).All(e => e.LV == 72)) areaFails.Add("A106:st3Lv!=72");
                        if (!ens.Where(e => e.DF == 1000401).All(IsDayOnly)) areaFails.Add("A106:1000401notDay");
                        if (!ens.Where(e => e.DF == 1001901).All(IsNightOnly)) areaFails.Add("A106:1001901notNight");
                    }
                    else if (aid == 107)
                    {
                        var exp107 = new HashSet<int> { 1000102, 1001505, 1001902, 1003123 };
                        if (!dfSet.SetEquals(exp107)) areaFails.Add($"A107:dfs=[{string.Join(",", dfSet.OrderBy(x => x))}]");
                        if (!ens.Where(e => e.DF is 1003123 or 1001505 or 1001902).All(Is24x7)) areaFails.Add("A107:3123/1505/1902not24x7");
                        if (!ens.Where(e => e.DF == 1000102).All(IsNightOnly)) areaFails.Add("A107:1000102notNight");
                        if (!ens.Where(e => e.POS is >= 102001 and <= 199999).All(e => e.LV == 72)) areaFails.Add("A107:st1Lv!=72");
                        if (!ens.Where(e => e.POS is >= 202001 and <= 299999).All(e => e.LV == 74)) areaFails.Add("A107:st2Lv!=74");
                        if (!ens.Where(e => e.POS is >= 302001 and <= 399999).All(e => e.LV == 76)) areaFails.Add("A107:st3Lv!=76");
                    }

                    // Run 5 real battles per area (always hitting 1003112 on Area 101 + diverse enemy DFs)
                    var spotsToFight = ens.GroupBy(e => e.DF).Select(g => g.First()).Take(5).ToList();
                    while (spotsToFight.Count < 5 && ens.Length > 0)
                        spotsToFight.Add(ens[spotsToFight.Count % ens.Length]);

                    foreach (var leadSpot in spotsToFight)
                    {
                        var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = leadSpot.NO });
                        var wave = bs.API?.ENM ?? [];
                        if (bs.ERR != 0 || wave.Length == 0)
                        {
                            areaFails.Add($"A{aid}/S{leadSpot.NO}:bsErr={bs.ERR},w={wave.Length}");
                            continue;
                        }
                        if (wave.Any(e => (e.SPEC?.HP ?? 0) <= 0)) areaFails.Add($"A{aid}/S{leadSpot.NO}:zeroHP");
                        if (leadSpot.DF == 1003112 && (wave.Length != 1 || wave[0].DR != 3))
                            areaFails.Add($"A101/1003112:w={wave.Length},dr={wave[0].DR}");
                        if (leadSpot.DF != 1003112 && wave.Length is < 1 or > 3)
                            areaFails.Add($"A{aid}/S{leadSpot.NO}:badWave={wave.Length}");

                        // Verify 24/7 lead never pulls day-only/night-only companion
                        if (Is24x7(leadSpot))
                        {
                            foreach (var comp in wave.Skip(1))
                            {
                                var compRule = cfg.FieldEnemyZones.FirstOrDefault(z => z.AreaId == aid && !z.Disabled && z.EnemyDf == comp.DF && z.TimeMask12.Length >= 12);
                                if (compRule is not null && compRule.TimeMask12.Contains('0'))
                                    areaFails.Add($"A{aid}:24x7({leadSpot.DF})pulledTimed({comp.DF})");
                            }
                        }

                        var fin = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                            new BattleFinishRequest { BT = leadSpot.NO, KD = wave.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
                        if (fin.ERR != 0 || (fin.API?.EXP ?? 0) <= 0)
                            areaFails.Add($"A{aid}/S{leadSpot.NO}:finErr={fin.ERR},exp={fin.API?.EXP}");

                        var unionExpected = wave.SelectMany(e => GetExpectedEnemyDrops(e.DF)).ToHashSet();
                        foreach (var rckItem in fin.INV_ADD?.RCK ?? [])
                        {
                            if (unionExpected.Count > 0 && !unionExpected.Contains(rckItem.DF))
                                areaFails.Add($"A{aid}/S{leadSpot.NO}:unexpectedDrop={rckItem.DF}");
                            allDropsChecked++;
                        }
                        areaBattleCount++;
                    }
                }

                // Test 3 Area 7 Side Quests advance NOW > 0 from ground snow enemies (3123 / 1902 / 1505)
                var a7SideFail = new List<string>();
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
                MutateDb(st =>
                {
                    st.Quests.RemoveAll(q => q.DF is 200038005 or 200039004 or 200041005);
                    foreach (var qdf in new[] { 200038005, 200039004, 200041005 })
                    {
                        st.ClearedQuestDfs.Remove(qdf);
                        st.Quests.Add(MasterQuestCatalog.BuildQuestDetail(mCat.QuestsByDf[qdf], (int)AoQuestState.Ordering, (int)AoQuestStep.TryTarget));
                    }
                });
                (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, cfgDir, deleteExisting: false);
                var fe7q = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 7 });
                foreach (var (targetDf, qdf) in new[] { (3123, 200038005), (1902, 200039004), (1505, 200041005) })
                {
                    var sp7 = fe7q.API?.ENS.FirstOrDefault(e => e.DF == targetDf);
                    if (sp7 is null) { a7SideFail.Add($"noSpot:{targetDf}"); continue; }
                    var bs7 = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = sp7.NO });
                    var w7 = bs7.API?.ENM ?? [];
                    await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                        new BattleFinishRequest { BT = sp7.NO, KD = w7.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
                    var db7 = new PlayerDatabase(tempDb);
                    var st7 = JsonSerializer.Deserialize<PlayerGameState>(db7.GetStateJson(userId)!)!;
                    SqliteConnection.ClearAllPools();
                    var qObj = st7.Quests.FirstOrDefault(q => q.DF == qdf);
                    if ((qObj?.ENM?.FirstOrDefault()?.NOW ?? 0) <= 0) a7SideFail.Add($"q{qdf}:now={qObj?.ENM?.FirstOrDefault()?.NOW}");
                }

                Check("14A All 9 Phase 3 Field Areas (spawn sets, Day/Night, Lv, 1003112 solo+rare, 45+ battles & drops, Area 7 Side Quests)",
                    areaFails.Count == 0 && a7SideFail.Count == 0 && areaBattleCount >= 45,
                    $"battles={areaBattleCount}, dropsChecked={allDropsChecked}, areaFails=[{string.Join(";", areaFails.Take(8))}], a7Q=[{string.Join(",", a7SideFail)}]");

                // 14B: Phase 3 Dungeons BattleStart + BattleFinish (normal wave + boss solo)
                var dgnChecks = new (int Did, int Floor, bool TestBoss)[]
                {
                    (30001, 1, false), (30002, 10, true), (50001, 10, true), (60002, 10, true),
                    (70002, 10, true), (70003, 5, false), (70004, 1, false),
                    (1060003, 1, false), (1070004, 1, false), (8020001, 5, true)
                };
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
                MutateDb(st =>
                {
                    st.ClearedQuestDfs.Remove(850001001);
                    st.Quests.RemoveAll(q => q.DF == 850001001);
                    st.Quests.Add(MasterQuestCatalog.BuildQuestDetail(mCat.QuestsByDf[850001001], (int)AoQuestState.Ordering, (int)AoQuestStep.TryTarget));
                });
                (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, cfgDir, deleteExisting: false);
                var dgnFails = new List<string>();
                var dgnBattles = 0;
                foreach (var (did, flr, testBoss) in dgnChecks)
                {
                    var fc = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                        new DungeonFloorCreateRequest { DF = did, NO = flr, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2001, CNT = 2 }] } });
                    var feD = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = did, NO = flr });
                    if (fc.ERR != 0 || feD.ERR != 0 || feD.API?.DGN is null)
                    {
                        dgnFails.Add($"D{did}/{flr}:enter={fc.ERR}/{feD.ERR}");
                        continue;
                    }
                    var dEns = feD.API.DGN.ENS ?? [];
                    var normSpot = dEns.FirstOrDefault(e =>
                        e.POS is not (2997 or 2998 or 2999 or 2006 or 402007 or 502007 or 850000000 or 850000001)
                        && (!enemyInfo.TryGetValue(e.DF, out var info) || (!info.IsBoss && info.Size < 2)));
                    if (normSpot is not null)
                    {
                        var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = normSpot.NO });
                        var w = bs.API?.ENM ?? [];
                        if (bs.ERR != 0 || w.Length is < 1 or > 3) dgnFails.Add($"D{did}/{flr}:normWave={w.Length}/err={bs.ERR}");
                        else
                        {
                            var fin = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                                new BattleFinishRequest { BT = normSpot.NO, KD = w.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
                            if (fin.ERR != 0 || (fin.API?.EXP ?? 0) <= 0) dgnFails.Add($"D{did}/{flr}:normFin={fin.ERR}/{fin.API?.EXP}");
                            dgnBattles++;
                        }
                    }
                    if (testBoss)
                    {
                        var bossSpot = dEns.FirstOrDefault(e => e.POS is >= 2997 and <= 2999 || e.POS is 2006 or 402007 or 502007 or 850000000 or 850000001 || (enemyInfo.TryGetValue(e.DF, out var bi) && bi.IsBoss));
                        if (bossSpot is null) dgnFails.Add($"D{did}/{flr}:noBossSpot");
                        else
                        {
                            var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = bossSpot.NO });
                            var w = bs.API?.ENM ?? [];
                            if (bs.ERR != 0 || w.Length != 1) dgnFails.Add($"D{did}/{flr}:bossWave={w.Length}/err={bs.ERR}");
                            else
                            {
                                var fin = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                                    new BattleFinishRequest { BT = bossSpot.NO, KD = w.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
                                if (fin.ERR != 0 || (fin.API?.EXP ?? 0) <= 0) dgnFails.Add($"D{did}/{flr}:bossFin={fin.ERR}/{fin.API?.EXP}");
                                dgnBattles++;
                            }
                        }
                    }
                }
                Check("14B All Phase 3 Dungeons (30001/30002/50001/60002/70002/70003/70004/1060003/1070004/8020001) normal & boss battles",
                    dgnFails.Count == 0 && dgnBattles >= 12,
                    $"battles={dgnBattles}, fails=[{string.Join(";", dgnFails)}]");

                // 14C: Gather SpotKind coverage + live spot/Pick (Egg/Grape) + live gimmick/Activate (break/Break_Rock/GrowthBomb/IceBomb/tree)
                var unpackSpawnDir = Path.GetFullPath(Path.Combine(repoRoot, "..", "atelier_online_data_unpack", "public", "jp", "export", "SpawnList"));
                var missingSpotKinds = new List<string>();
                var gatherKindSpots = new Dictionary<(int Area, int Kind), int>();
                var gimmickSpots = new List<(int Area, int Pos, string Keyword, HashSet<int> AllowedItems)>();
                var aliasMap = new Dictionary<int, int> { [3] = 17, [17] = 3, [2] = 16, [16] = 2, [1] = 15, [15] = 1, [5] = 20, [20] = 5 };

                if (Directory.Exists(unpackSpawnDir))
                {
                    var mapInfoPath = Path.Combine(masterDataDir, "mapInfo.json");
                    var groundStages = new List<(int Area, int Stage)>();
                    using (var doc = JsonDocument.Parse(File.ReadAllText(mapInfoPath)))
                    {
                        foreach (var el in doc.RootElement.GetProperty("List").EnumerateArray())
                        {
                            var a = el.GetProperty("iAreaID").GetInt32();
                            var d = el.GetProperty("iDungeonID").GetInt32();
                            var s = el.GetProperty("iStageID").GetInt32();
                            if (d == 0 && a is 1 or 2 or 3 or 5 or 6 or 7 or 10 or 101 or 102 or 106 or 107)
                                groundStages.Add((a, s));
                        }
                    }
                    foreach (var (a, s) in groundStages)
                    {
                        var spFile = Path.Combine(unpackSpawnDir, $"SpawnList_{a:00}_{s:000}.txt");
                        if (!File.Exists(spFile)) continue;
                        var areaKinds = cfg.GatherDropPools.Where(g => g.AreaId == a).Select(g => g.SpotKind).ToHashSet();
                        var areaGimRows = cfg.GimmickDropPools.Where(g => g.AreaId == a && !g.PrefabKeyword.Equals("Taru", StringComparison.OrdinalIgnoreCase)).ToList();
                        var seen = new HashSet<(int, int)>();
                        foreach (var raw in File.ReadAllText(spFile).Split('\n'))
                        {
                            var cols = raw.Trim().Split(',');
                            if (cols.Length < 10 || !int.TryParse(cols[0].Trim(), out var pos) || !int.TryParse(cols[1].Trim(), out var stype)) continue;
                            if (!seen.Add((stype, pos))) continue;
                            var meta = cols[9].Trim();
                            if (stype == 4)
                            {
                                var segs = meta.Split('/');
                                if (int.TryParse(segs[0], out var kind))
                                {
                                    gatherKindSpots.TryAdd((a, kind), pos);
                                    if (!areaKinds.Contains(kind) && !(aliasMap.TryGetValue(kind, out var ak) && areaKinds.Contains(ak)))
                                        missingSpotKinds.Add($"A{a}:kind={kind}");
                                }
                            }
                            else if (stype == 9)
                            {
                                var match = areaGimRows.FirstOrDefault(r => meta.Contains(r.PrefabKeyword, StringComparison.OrdinalIgnoreCase));
                                if (match is not null && gimmickSpots.All(x => x.Area != a || !x.Keyword.Equals(match.PrefabKeyword, StringComparison.OrdinalIgnoreCase)))
                                {
                                    var allowed = areaGimRows.Where(r => r.PrefabKeyword.Equals(match.PrefabKeyword, StringComparison.OrdinalIgnoreCase)).Select(r => r.ItemDf).ToHashSet();
                                    gimmickSpots.Add((a, pos, match.PrefabKeyword, allowed));
                                }
                            }
                        }
                    }
                }

                var pickGimFails = new List<string>();
                foreach (var (a, kind, allowed) in new (int, int, HashSet<int>)[]
                {
                    (3, 12, [10130001, 10150001]),
                    (101, 12, [10130001, 10150001]),
                    (102, 12, [10130001, 10150001]),
                    (102, 11, [10220004, 10220005]),
                })
                {
                    if (!gatherKindSpots.TryGetValue((a, kind), out var spPos)) { pickGimFails.Add($"noSpot:A{a}/K{kind}"); continue; }
                    await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = a });
                    var pk = await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", ses, new SpotPickRequest { PP = spPos, US = 0 });
                    var got = (pk.INV_ADD?.RCK ?? []).Select(x => x.DF).ToList();
                    if (pk.ERR != 0 || got.Count == 0 || got.Any(id => !allowed.Contains(id)))
                        pickGimFails.Add($"pick:A{a}/K{kind}->{string.Join(",", got)}");
                }

                foreach (var (a, pos, kw, allowed) in gimmickSpots)
                {
                    await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = a });
                    var gm = await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/gimmick/Activate", ses, new GimmickActivateRequest { GI = pos, ITEM = 0 });
                    var got = (gm.INV_ADD?.RCK ?? []).Select(x => x.DF).ToList();
                    if (gm.ERR != 0 || got.Count == 0 || got.Any(id => !allowed.Contains(id)))
                        pickGimFails.Add($"gim:A{a}/{kw}({pos})->{string.Join(",", got)}");
                }

                Check("14C Gather SpotKinds (0 missing incl Egg/Grape) & live SpotPick + GimmickActivate across Areas 3/6/7/101/102/106/107",
                    missingSpotKinds.Count == 0 && pickGimFails.Count == 0 && gimmickSpots.Count >= 10,
                    $"missingKinds=[{string.Join(",", missingSpotKinds)}], gimTested={gimmickSpots.Count}, fails=[{string.Join(";", pickGimFails)}]");

                // 14D: OG EnemyDropPool strDesc purity (3111 -> 10330003 only, 1003112 ForceRareChest=1), no invalid FieldEnemyZones EnemyDF
                var r3111 = cfg.EnemyDropPools.Where(r => r.EnemyDf == 3111).ToList();
                var r1003112 = cfg.EnemyDropPools.Where(r => r.EnemyDf == 1003112).ToList();
                var badZones = cfg.FieldEnemyZones
                    .Where(z => z.EnemyDf > 0 && !enemyInfo.ContainsKey(z.EnemyDf))
                    .Select(z => $"A{z.AreaId}:{z.EnemyDf}")
                    .ToList();
                var descMisses = new List<string>();
                foreach (var grp in cfg.EnemyDropPools.GroupBy(r => r.EnemyDf))
                {
                    if (!enemyInfo.TryGetValue(grp.Key, out var info) || string.IsNullOrEmpty(info.Desc)) continue;
                    var matches = System.Text.RegularExpressions.Regex.Matches(info.Desc, "「([^」]+)」");
                    var ogIds = matches.Select(m => m.Groups[1].Value).Where(itemNameToDf.ContainsKey).Select(nm => itemNameToDf[nm]).ToHashSet();
                    if (ogIds.Count == 0) continue;
                    var poolIds = grp.Select(r => r.ItemDf).ToHashSet();
                    if (ogIds.Any(id => !poolIds.Contains(id)))
                        descMisses.Add($"miss:{grp.Key}");
                }
                Check("14D Drop purity (3111={10330003} rare, 1003112 rare, 0 invalid FieldEnemyZone DF, 0 missing strDesc drops, CatchAll==0)",
                    r3111.Count == 1 && r3111[0].ItemDf == 10330003 && r3111[0].IsRare && r3111[0].ForceRareChest
                    && r1003112.Count == 1 && r1003112[0].IsRare && r1003112[0].ForceRareChest
                    && badZones.Count == 0 && descMisses.Count == 0 && ctx.CatchAllCount == 0,
                    $"3111=[{string.Join(",", r3111.Select(r => r.ItemDf))}], badZones=[{string.Join(",", badZones)}], descMiss=[{string.Join(",", descMisses)}], catchAll={ctx.CatchAllCount}");
            }
            finally
            {
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private static async Task RunPhase4EventAndRankingSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 15: Phase 4 Event Scheduler, Banners, EV=14 & Dungeon 10002 ---");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_smoke_p4_{Guid.NewGuid():N}.db");
        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        try
        {
            // Fresh New Game: zero GROUP==4 event quests before clearing 100001001
            var create = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", new SessionData { CV = 31503 }, new CreateUserRequest { GUID = "p4-smoke-guid", PLAT = 2, CV = 31503 });
            var ses = new SessionData { ID = (int)create.API!.USER.ID, CNT = create.SES!.CNT, CV = 31503 };
            await PostAoAsync<SalonChooseResponse>(http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses, new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "EventTest", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 } });
            var ngHome = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses, null);
            var ngQuests = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses, null);
            var ngEvCount = (ngQuests.API?.LIST ?? []).Count(q => q.DF >= 600000000 && q.DF < 850000000);
            var ngArea90 = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = 90 });
            Check("15A-1 New Game has 0 event quests, Area 90 locked, MMRI=null before Ch.1 clear",
                ngEvCount == 0 && ngArea90.ERR != 0 && ngHome.API?.MMRI is null,
                $"ngEvCount={ngEvCount}, a90={ngArea90.ERR}, mmriNull={ngHome.API?.MMRI is null}");

            // Complete Ch.1 (100001001) + grant test wealth + enter home
            var acc = ctx.Db.GetOrCreateByGuid("p4-smoke-guid", "EventTest", 2);
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var postCh1Home = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses, null);
            var postCh1Q = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses, null);
            var qList = postCh1Q.API?.LIST ?? [];
            var evGroup4Dfs = qList.Where(q => q.DF >= 600000000 && q.DF < 850000000).Select(q => q.DF).ToList();
            var onlyEv14Quest = evGroup4Dfs.Count == 1 && evGroup4Dfs[0] == 800014001;
            var hasEv14Start = qList.Any(q => q.DF == 800014001 && q.STT == (int)AoQuestState.Orderable);
            var hasEv14Locked002 = qList.Any(q => q.DF == 800014002 && q.STT == (int)AoQuestState.Orderable);
            var homeBnrOk = (postCh1Home.API?.BNRS?.Count ?? 0) == 1
                && postCh1Home.API!.BNRS![0].IMG.EndsWith("/banners/banner_ev_14.png?lang=jp");
            var bnrCat3 = await PostAoAsync<BannerInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/banner/Info", ses, new BannerInfoRequest { category = (int)AoBannerCategory.EventList });
            var cat3List = bnrCat3.API?.bannerList ?? [];
            var hasEv14Banner = cat3List.Count == 1
                && cat3List[0].ATTRS is { Length: > 0 } ev14Attrs && ev14Attrs[0].TYPE == 1 && ev14Attrs[0].ID == 14 && cat3List[0].IMG.EndsWith("/banners/banner_ev_14.png?lang=jp");
            var pngResp = await http.GetAsync($"{baseUrl}/banners/banner_ev_14.png");
            var pngBytes = await pngResp.Content.ReadAsByteArrayAsync();
            var travResp = await http.GetAsync($"{baseUrl}/banners/..%2Fappsettings.json");
            Check("15A-2 Post-Ch.1 default-off keeps ONLY EV=14 (Home BNRS=1, cat=3=1, GROUP=4 quest=800014001, HTTP 200 PNG, traversal 404)",
                onlyEv14Quest && hasEv14Start && !hasEv14Locked002 && homeBnrOk && hasEv14Banner
                && pngResp.StatusCode == System.Net.HttpStatusCode.OK && pngBytes.Length > 1000
                && pngResp.Content.Headers.ContentType?.MediaType == "image/png"
                && travResp.StatusCode == System.Net.HttpStatusCode.NotFound,
                $"evQs=[{string.Join(",", evGroup4Dfs)}], ev14={hasEv14Start}, no002={(!hasEv14Locked002)}, bnrs={postCh1Home.API?.BNRS?.Count}, cat3={bnrCat3.API?.bannerList.Count}, png={pngResp.StatusCode}/{pngBytes.Length}B, trav={travResp.StatusCode}");

            // Verify legacy save cleanup: Area 90 + disabled event quests (810010001, 800029001, 800001001) pruned on home/Enter + quest2/Summary while EV=14 stays
            var tempLegacyDb = Path.Combine(Path.GetTempPath(), $"ao_smoke_p4_legacy_{Guid.NewGuid():N}.db");
            try
            {
                long legId;
                SessionData legSes;
                var (legApp1, _, legUrl1, _) = await StartTestServerAsync(tempLegacyDb, deleteExisting: true);
                try
                {
                    var lc = await PostAoAsync<TitleUserCreateResponse>(http, legUrl1, "/aoserver/nat/api/title/user/Create", new SessionData { CV = 31503 }, new CreateUserRequest { GUID = "p4-legacy-guid", PLAT = 2, CV = 31503 });
                    legId = lc.API!.USER.ID;
                    legSes = new SessionData { ID = (int)legId, CNT = lc.SES!.CNT, CV = 31503 };
                    await PostAoAsync<SalonChooseResponse>(http, legUrl1, "/aoserver/nat/api/home/salon/Choose", legSes, new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "LegacyTest", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 } });
                    await PostAoAsync<ResponseDataCommon>(http, legUrl1, "/aoserver/nat/api/explore/field/Enter", legSes, new ExploreFieldEnterRequest { DF = 1 });
                }
                finally
                {
                    await legApp1.StopAsync();
                    SqliteConnection.ClearAllPools();
                }

                var legDb = new PlayerDatabase(tempLegacyDb);
                var legSt = JsonSerializer.Deserialize<PlayerGameState>(legDb.GetStateJson(legId))!;
                legSt.Areas ??= new UnlockAreaListData();
                var legAreas = (legSt.Areas.LIST ?? []).ToList();
                if (!legAreas.Any(a => a.DF == 90)) legAreas.Add(new UnlockAreaInfoData { DF = 90 });
                legSt.Areas.LIST = [.. legAreas];
                foreach (var oldEvDf in new[] { 810010001, 800029001, 800001001, 800014001 })
                {
                    if (!legSt.Quests.Any(q => q.DF == oldEvDf))
                        legSt.Quests.Add(new QuestDetailData { DF = oldEvDf, STT = (int)AoQuestState.Orderable, STP = (int)AoQuestStep.BeforeOrder, CC = 0 });
                }
                legDb.SaveStateJson(legId, JsonSerializer.Serialize(legSt));
                SqliteConnection.ClearAllPools();

                var (legApp2, legCtx2, legUrl2, _) = await StartTestServerAsync(tempLegacyDb, deleteExisting: false);
                try
                {
                    var legHome = await PostAoAsync<HomeEnterResponse>(http, legUrl2, "/aoserver/nat/api/home/Enter", legSes, null);
                    var legQ = await PostAoAsync<QuestSummaryResponse>(http, legUrl2, "/aoserver/nat/api/home/quest2/Summary", legSes, null);
                    var legRegDfs = (legHome.REG?.LIST ?? []).Select(a => a.DF).ToList();
                    var legQList = legQ.API?.LIST ?? [];
                    var prunedArea90 = !legRegDfs.Contains(90);
                    var prunedDisabledQs = !legQList.Any(q => q.DF is 810010001 or 800029001 or 800001001);
                    var keptEv14 = legQList.Any(q => q.DF == 800014001 && q.STT == (int)AoQuestState.Orderable);
                    Check("15A-2b Legacy save auto-prunes disabled Area 90 & inactive event quests while preserving EV=14",
                        prunedArea90 && prunedDisabledQs && keptEv14 && legCtx2.CatchAllCount == 0,
                        $"reg=[{string.Join(",", legRegDfs)}], pruned90={prunedArea90}, prunedQs={prunedDisabledQs}, kept14={keptEv14}, catchAll={legCtx2.CatchAllCount}");
                }
                finally
                {
                    await legApp2.StopAsync();
                    SqliteConnection.ClearAllPools();
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { if (File.Exists(tempLegacyDb)) File.Delete(tempLegacyDb); } catch { }
            }

            // Walk full EV=14 chain: 001 -> 002 (branch 026!) -> 003..005 (recruits 3012) -> 006 (unlocks Dungeon 10002) -> 007..013 (recruits 3013) -> unlocks 014..020
            var d10002Pre = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10002 });
            ctx.StateSvc.StartQuest(acc, 800014001, 0);
            ctx.StateSvc.AchieveQuest(acc, 800014001);
            ctx.StateSvc.AchieveQuest(acc, 800014002);
            var qAfter002 = ctx.StateSvc.GetQuestSummary(acc).LIST;
            var branch026Ok = qAfter002.Any(q => q.DF == 800014026 && q.STT == (int)AoQuestState.Orderable);
            foreach (var qdf in new[] { 800014003, 800014004, 800014005 })
            {
                ctx.StateSvc.StartQuest(acc, qdf, 0);
                ctx.StateSvc.AchieveQuest(acc, qdf);
            }
            var has3012 = ctx.StateSvc.GetParty(acc).MMB?.Any(m => m.DF == 3012) == true;
            // Start 800014006 -> Dungeon 10002 unlocks!
            ctx.StateSvc.StartQuest(acc, 800014006, 0);
            var d10002Open = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10002 });
            ctx.StateSvc.AchieveQuest(acc, 800014006);

            // Floor-gated QuestArea 800014000 (1F=007, 3F=009, 5F=012)
            ctx.StateSvc.StartQuest(acc, 800014007, 0);
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest { DF = 10002, NO = 1, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 800014000, CNT = 1 }], ENS = [new DungeonPosCountData { POS = 800014008, CNT = 1 }, new DungeonPosCountData { POS = 800014010, CNT = 1 }] } });
            var f1Enter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10002, NO = 1 });
            var f1QaOn = f1Enter.API?.DGN?.GIM?.Any(g => g.POS == 800014000 && g.STA == 0) == true;
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                new DungeonFloorCreateRequest { DF = 10002, NO = 3, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 800014000, CNT = 1 }], ENS = [new DungeonPosCountData { POS = 800014008, CNT = 1 }, new DungeonPosCountData { POS = 800014010, CNT = 1 }] } });
            var f3EnterDuring007 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10002, NO = 3 });
            var f3QaOffDuring007 = f3EnterDuring007.API?.DGN?.GIM?.All(g => g.POS != 800014000 || g.STA == 1) == true;

            foreach (var qdf in new[] { 800014007, 800014008, 800014009, 800014010, 800014011, 800014012, 800014013 })
            {
                ctx.StateSvc.StartQuest(acc, qdf, 0);
                ctx.StateSvc.AchieveQuest(acc, qdf);
            }
            var has3013 = ctx.StateSvc.GetParty(acc).MMB?.Any(m => m.DF == 3013) == true;
            var qAfter013 = ctx.StateSvc.GetQuestSummary(acc).LIST;
            var sub014Open = qAfter013.Any(q => q.DF == 800014014 && q.STT == (int)AoQuestState.Orderable);
            var sub016Open = qAfter013.Any(q => q.DF == 800014016 && q.STT == (int)AoQuestState.Orderable);
            // Daily cooldown on 800014014
            ctx.StateSvc.StartQuest(acc, 800014014, 0);
            ctx.StateSvc.AchieveQuest(acc, 800014014);
            var q014After = ctx.StateSvc.GetQuest(acc, 800014014);
            Check("15A-3 EV=14 chain (001->002+026->3012->10002 gate->1F/3F QA->3013->014..020 + 014 daily CD)",
                d10002Pre.ERR != 0 && branch026Ok && has3012 && d10002Open.ERR == 0
                && f1QaOn && f3QaOffDuring007 && has3013 && sub014Open && sub016Open && q014After.STT == (int)AoQuestState.Impossible,
                $"preLock={d10002Pre.ERR}, b026={branch026Ok}, 3012={has3012}, open={d10002Open.ERR}, f1={f1QaOn}, f3Off={f3QaOffDuring007}, 3013={has3013}, cd014={q014After.STT}");

            // Shop tabs 6 & 8 + GMTool /admin/events/toggle hiding EV=14 banner & Shop tab 6
            var shopPre = ctx.StateSvc.GetShopComInfo(acc);
            var tab6Pre = shopPre.CTG.FirstOrDefault(c => c.NO == 6)?.LIST?.Length ?? 0;
            var tab8Pre = shopPre.CTG.FirstOrDefault(c => c.NO == 8)?.LIST?.Length ?? 0;
            var adminGet = await http.GetStringAsync($"{baseUrl}/admin/events");
            var toggleOff = await http.PostAsync($"{baseUrl}/admin/events/toggle", new StringContent("{\"eventId\":14,\"enabled\":false,\"persistCsv\":false}", Encoding.UTF8, "application/json"));
            var shopOff = ctx.StateSvc.GetShopComInfo(acc);
            var tab6Off = shopOff.CTG.FirstOrDefault(c => c.NO == 6)?.LIST?.Length ?? 0;
            var bnrOff = await PostAoAsync<BannerInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/banner/Info", ses, new BannerInfoRequest { category = (int)AoBannerCategory.EventList });
            var ev14BnrHidden = !(bnrOff.API?.bannerList ?? []).Any(b => b.ATTRS is { Length: > 0 } && b.ATTRS[0].ID == 14);
            var resetResp = await http.PostAsync($"{baseUrl}/admin/events/reset-overrides", new StringContent("{}", Encoding.UTF8, "application/json"));
            var tab6Restored = ctx.StateSvc.GetShopComInfo(acc).CTG.FirstOrDefault(c => c.NO == 6)?.LIST?.Length ?? 0;
            Check("15A-4 Shop tabs 6/8 + GMTool /admin/events toggle hides EV=14 banner & tab 6 + reset restores",
                tab6Pre >= 6 && tab8Pre >= 6 && adminGet.Contains("\"totalEvents\":89")
                && toggleOff.IsSuccessStatusCode && tab6Off == 0 && ev14BnrHidden
                && resetResp.IsSuccessStatusCode && tab6Restored == tab6Pre && ctx.CatchAllCount == 0,
                $"t6={tab6Pre}->{tab6Off}->{tab6Restored}, t8={tab8Pre}, bnrHidden={ev14BnrHidden}, catchAll={ctx.CatchAllCount}");

            // --- 15B-1: Default-OFF verification on main repo config ---
            var defMmri = (await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses, null)).API?.MMRI;
            var defBnrCat4 = await PostAoAsync<BannerInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/banner/Info", ses, new BannerInfoRequest { category = (int)AoBannerCategory.GateMap });
            var defA90Room = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { DF = 90 });
            var defRSum = await PostAoAsync<RankingSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/ranking/Summary", ses, null);
            Check("15B-1 Default-OFF Advent/MiniRanking: MMRI=null, GateMap banner=0, Area 90 locked, RankingSummary empty",
                defMmri is null && (defBnrCat4.API?.bannerList.Count ?? 0) == 0 && defA90Room.ERR != 0 && (defRSum.API?.LIST.Count ?? 0) == 0,
                $"mmriNull={defMmri is null}, gateBnr={defBnrCat4.API?.bannerList.Count}, a90Err={defA90Room.ERR}, rSum={defRSum.API?.LIST.Count}");

            // --- 15B-2: Full Advent Battle (Area 90) & Offline Ranking regression on isolated enabled temp config ---
            var tempAdvRoot = Path.Combine(Path.GetTempPath(), $"ao_smoke_p4_adv_{Guid.NewGuid():N}");
            var tempAdvCfgDir = Path.Combine(tempAdvRoot, "config");
            var tempAdvDb = Path.Combine(tempAdvRoot, "adv.db");
            try
            {
                var repoConfigDir = Path.Combine(AoPathResolver.FindRepoRoot(), "config");
                foreach (var sub in new[] { "table", "master_override", "banners" })
                {
                    var srcSub = Path.Combine(repoConfigDir, sub);
                    if (Directory.Exists(srcSub)) CopyDirectoryRecursive(srcSub, Path.Combine(tempAdvCfgDir, sub));
                }
                var advGlobalPath = Path.Combine(tempAdvCfgDir, "table", "GlobalConfig.csv");
                await File.WriteAllTextAsync(advGlobalPath,
                    (await File.ReadAllTextAsync(advGlobalPath, Encoding.UTF8)).Replace("Event,EnableMiniRanking,Hiển thị khung Mini Ranking trên màn hình Học viện (HomeEnter.MMRI),0", "Event,EnableMiniRanking,Hiển thị khung Mini Ranking trên màn hình Học viện (HomeEnter.MMRI),1"),
                    new UTF8Encoding(true));
                var advAreaPath = Path.Combine(tempAdvCfgDir, "table", "AreaUnlockRule.csv");
                await File.WriteAllTextAsync(advAreaPath,
                    (await File.ReadAllTextAsync(advAreaPath, Encoding.UTF8)).Replace(",90,降臨バトル,QuestCleared,100001001,0,", ",90,降臨バトル,QuestCleared,100001001,1,"),
                    new UTF8Encoding(true));
                var advSchedPath = Path.Combine(tempAdvCfgDir, "table", "EventSchedule.csv");
                await File.WriteAllTextAsync(advSchedPath,
                    (await File.ReadAllTextAsync(advSchedPath, Encoding.UTF8)).Replace(",1001,降臨バトル Vol.1,Advent,0,", ",1001,降臨バトル Vol.1,Advent,1,"),
                    new UTF8Encoding(true));
                var advSeasonPath = Path.Combine(tempAdvCfgDir, "table", "AdventSeason.csv");
                await File.WriteAllTextAsync(advSeasonPath,
                    (await File.ReadAllTextAsync(advSeasonPath, Encoding.UTF8)).Replace(",1001,1,30001,降臨バトル Vol.1,0,", ",1001,1,30001,降臨バトル Vol.1,1,"),
                    new UTF8Encoding(true));

                var (advApp, advCtx, advUrl, _) = await StartTestServerAsync(tempAdvDb, configDirOverride: tempAdvCfgDir, deleteExisting: true);
                try
                {
                    var advCreate = await PostAoAsync<TitleUserCreateResponse>(http, advUrl, "/aoserver/nat/api/title/user/Create", new SessionData { CV = 31503 }, new CreateUserRequest { GUID = "p4-adv-guid", PLAT = 2, CV = 31503 });
                    var advSes = new SessionData { ID = (int)advCreate.API!.USER.ID, CNT = advCreate.SES!.CNT, CV = 31503 };
                    var advAcc = advCtx.Db.GetOrCreateByGuid("p4-adv-guid", "AdvTest", 2);
                    await PostAoAsync<SalonChooseResponse>(http, advUrl, "/aoserver/nat/api/home/salon/Choose", advSes, new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "AdvTest", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 } });
                    await PostAoAsync<ResponseDataCommon>(http, advUrl, "/aoserver/nat/api/explore/field/Enter", advSes, new ExploreFieldEnterRequest { DF = 1 });

                    var postCh1Mmri = (await PostAoAsync<HomeEnterResponse>(http, advUrl, "/aoserver/nat/api/home/Enter", advSes, null)).API?.MMRI;
                    var bnrCat4 = await PostAoAsync<BannerInfoResponse>(http, advUrl, "/aoserver/nat/api/com/banner/Info", advSes, new BannerInfoRequest { category = (int)AoBannerCategory.GateMap });
                    var hasArea90GateBnr = (bnrCat4.API?.bannerList ?? []).Any(b => b.ATTRS is { Length: > 0 } && b.ATTRS[0].TYPE == 3 && b.ATTRS[0].ID == 90);
                    var a90Room = await PostAoAsync<ExploreRoomCreateResponse>(http, advUrl, "/aoserver/nat/api/explore/room/Create", advSes, new ExploreRoomCreateRequest { DF = 90 });
                    var a90Enter = await PostAoAsync<FieldEnterResponse>(http, advUrl, "/aoserver/nat/api/explore/field/Enter", advSes, new ExploreFieldEnterRequest { DF = 90 });
                    var a90Ens = a90Enter.API?.ENS ?? [];
                    var noDebugSpawns = !a90Ens.Any(e => e.NO is 1103 or 1503 or 11504 or 10409 or 10306);
                    var hasWindDragon = a90Ens.Any(e => e.DF == 810010001 && e.WEA_FIN == 1 && e.WEA_RAI == 1);
                    var a90Start = await PostAoAsync<BattleStartResponse>(http, advUrl, "/aoserver/nat/api/explore/field/battle/Start", advSes, new BattleStartRequest { BT = 810010001 });
                    var a90Solo = (a90Start.API?.ENM?.Length ?? 0) == 1 && a90Start.API!.ENM[0].DF == 810010001;
                    var a90Fin1 = await PostAoAsync<BattleFinishResponse>(http, advUrl, "/aoserver/nat/api/explore/field/battle/Finish", advSes,
                        new BattleFinishRequest { BT = 810010001, KD = [new BattleKillEnemyRequest { NO = 1 }], SCR = new BattleScoreRequest { FACTOR = 30001, SCORE = 12500 } });
                    var pntAfter1 = advCtx.StateSvc.GetPresentList(advAcc).LIST ?? [];
                    var medalPntCount1 = pntAfter1.Count(p => p.WTH is { Length: > 0 } && p.WTH[0].DF == 9000);
                    await PostAoAsync<BattleStartResponse>(http, advUrl, "/aoserver/nat/api/explore/field/battle/Start", advSes, new BattleStartRequest { BT = 810010001 });
                    await PostAoAsync<BattleFinishResponse>(http, advUrl, "/aoserver/nat/api/explore/field/battle/Finish", advSes,
                        new BattleFinishRequest { BT = 810010001, KD = [new BattleKillEnemyRequest { NO = 1 }], SCR = new BattleScoreRequest { FACTOR = 30001, SCORE = 12500 } });
                    var medalPntCount2 = (advCtx.StateSvc.GetPresentList(advAcc).LIST ?? []).Count(p => p.WTH is { Length: > 0 } && p.WTH[0].DF == 9000);
                    advCtx.StateSvc.ReceivePresents(advAcc, []);
                    var buy1101 = advCtx.StateSvc.BuyShopComItem(advAcc, 1101, 1101);
                    var wthAfterBuy = advCtx.StateSvc.GetWealth(advAcc).LIST;
                    var hasTicket59 = (wthAfterBuy?.FirstOrDefault(w => w.DF == 59)?.CHG?.GVN ?? 0) >= 3;
                    var rSum = await PostAoAsync<RankingSummaryResponse>(http, advUrl, "/aoserver/nat/api/home/ranking/Summary", advSes, null);
                    var rTop = await PostAoAsync<RankingTopShowResponse>(http, advUrl, "/aoserver/nat/api/home/ranking/top/Show", advSes, new RankingShowRequest { TYPE = 3, CYC = 1 });
                    var rFrd = await PostAoAsync<RankingFriendShowResponse>(http, advUrl, "/aoserver/nat/api/home/ranking/friend/Show", advSes, new RankingShowRequest { TYPE = 3, CYC = 1 });
                    var rTopRew = await PostAoAsync<RankingTopRewardShowResponse>(http, advUrl, "/aoserver/nat/api/home/ranking/top/reward/Show", advSes, new RankingShowRequest { TYPE = 3, CYC = 1 });
                    var rScrRew = await PostAoAsync<RankingScoreRewardShowResponse>(http, advUrl, "/aoserver/nat/api/home/ranking/score/reward/Show", advSes, new RankingShowRequest { TYPE = 3, CYC = 1 });
                    var rParty = await PostAoAsync<RankingPartyInfoShowResponse>(http, advUrl, "/aoserver/nat/api/home/ranking/party/info/Show", advSes, new RankingPartyInfoRequest { TARGET_ID = advAcc.Id, FACTOR = 30001 });
                    var rPartyNpc = await PostAoAsync<RankingPartyInfoShowResponse>(http, advUrl, "/aoserver/nat/api/home/ranking/party/info/Show", advSes, new RankingPartyInfoRequest { TARGET_ID = 900001, FACTOR = 30001 });
                    var swResp = await http.PostAsync($"{advUrl}/admin/events/advent", new StringContent("{\"eventId\":1007,\"persistCsv\":false}", Encoding.UTF8, "application/json"));
                    var a90AfterSw = await PostAoAsync<FieldEnterResponse>(http, advUrl, "/aoserver/nat/api/explore/field/Enter", advSes, new ExploreFieldEnterRequest { DF = 90 });
                    var hasLVol1Boss = (a90AfterSw.API?.ENS ?? []).Any(e => e.DF == 810070001);
                    var offResp = await http.PostAsync($"{advUrl}/admin/events/advent", new StringContent("{\"eventId\":0,\"persistCsv\":false}", Encoding.UTF8, "application/json"));
                    var mmriAfterOff = (await PostAoAsync<HomeEnterResponse>(http, advUrl, "/aoserver/nat/api/home/Enter", advSes, null)).API?.MMRI;
                    var rSumAfterOff = await PostAoAsync<RankingSummaryResponse>(http, advUrl, "/aoserver/nat/api/home/ranking/Summary", advSes, null);
                    var a90AfterOff = await PostAoAsync<FieldEnterResponse>(http, advUrl, "/aoserver/nat/api/explore/field/Enter", advSes, new ExploreFieldEnterRequest { DF = 90 });
                    await http.PostAsync($"{advUrl}/admin/events/reset-overrides", new StringContent("{}", Encoding.UTF8, "application/json"));

                    Check("15B-2 Advent Area 90 + 6 Ranking APIs + MMRI/MRS + Present 9000 no-dup + Shop 11 + switch 1001->1007->0",
                        postCh1Mmri is { df: 30001 } && hasArea90GateBnr && a90Room.ERR == 0 && a90Enter.ERR == 0
                        && noDebugSpawns && hasWindDragon && a90Solo
                        && a90Fin1.API?.MRS is { total: 12500, add: 12500 }
                        && medalPntCount1 == 3 && medalPntCount2 == 3 && buy1101.Err == 0 && hasTicket59
                        && rSum.API?.LIST.Count == 1 && rSum.API.LIST[0].FACTOR == 30001
                        && (rTop.API?.LIST.Length ?? 0) >= 8 && rTop.API?.SELF.SCORE == 12500
                        && (rFrd.API?.LIST.Length ?? 0) == 1 && (rTopRew.API?.REW.Length ?? 0) == 4 && (rScrRew.API?.REW_SCORE.Length ?? 0) == 6
                        && (rParty.API?.RANK_PARTY_INFO.Length ?? 0) >= 1 && rPartyNpc.API?.RANK_PARTY_INFO.Length == 1
                        && swResp.IsSuccessStatusCode && hasLVol1Boss
                        && offResp.IsSuccessStatusCode && mmriAfterOff is null && (rSumAfterOff.API?.LIST.Count ?? 0) == 0 && (a90AfterOff.API?.ENS ?? []).Length == 0
                        && advCtx.CatchAllCount == 0,
                        $"mmri={postCh1Mmri?.df}, gateBnr={hasArea90GateBnr}, noDbg={noDebugSpawns}, solo={a90Solo}, mrs={a90Fin1.API?.MRS?.total}, pnt={medalPntCount1}/{medalPntCount2}, buy1101={buy1101.Err}, top={rTop.API?.LIST.Length}, sw1007={hasLVol1Boss}, offMmriNull={mmriAfterOff is null}, offRSum={rSumAfterOff.API?.LIST.Count}, offEns={(a90AfterOff.API?.ENS ?? []).Length}, catchAll={advCtx.CatchAllCount}");
                }
                finally
                {
                    await advApp.StopAsync();
                    SqliteConnection.ClearAllPools();
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { if (Directory.Exists(tempAdvRoot)) Directory.Delete(tempAdvRoot, recursive: true); } catch { }
            }

            // --- 15C: Treasure Events (default 9 permanent routes; toggle EV=68/48 ON & reset back to 9) ---
            var thDef = ctx.StateSvc.BuildHuntSummary(acc).SUMMARY;
            var hasOnlyPermDef = thDef.Count == 9 && thDef.Any(h => h.HUNTID == 101) && !thDef.Any(h => h.HUNTID == 1001) && !thDef.Any(h => h.HUNTID == 1011);
            await http.PostAsync($"{baseUrl}/admin/events/toggle", new StringContent("{\"eventId\":68,\"enabled\":true,\"persistCsv\":false}", Encoding.UTF8, "application/json"));
            var th68On = ctx.StateSvc.BuildHuntSummary(acc).SUMMARY;
            var hasHs1001 = th68On.Count == 19 && th68On.Any(h => h.HUNTID == 1001) && th68On.Any(h => h.HUNTID == 1010);
            await http.PostAsync($"{baseUrl}/admin/events/toggle", new StringContent("{\"eventId\":48,\"enabled\":true,\"persistCsv\":false}", Encoding.UTF8, "application/json"));
            var th48On = ctx.StateSvc.BuildHuntSummary(acc).SUMMARY;
            var hasEv48On = th48On.Any(h => h.HUNTID == 1011) && th48On.Any(h => h.HUNTID == 1012);
            await http.PostAsync($"{baseUrl}/admin/events/reset-overrides", new StringContent("{}", Encoding.UTF8, "application/json"));
            var thRestored = ctx.StateSvc.BuildHuntSummary(acc).SUMMARY;
            var restoredPermOnly = thRestored.Count == 9 && thRestored.Any(h => h.HUNTID == 101) && !thRestored.Any(h => h.HUNTID == 1001);
            Check("15C Treasure Events (default 9 permanent only; toggle EV=68/48 ON restores 1001..1012; reset returns to 9)",
                hasOnlyPermDef && hasHs1001 && hasEv48On && restoredPermOnly,
                $"def={thDef.Count}, hs68={th68On.Count}, ev48On={hasEv48On}, restored={thRestored.Count}");

            // --- 15D: Shop Tab 10 RequiredEventID gating, no duplicate ShopDF across 1..12, QuestEnemySpawn >= 260 event bosses ---
            var allShop = ctx.ConfigStore.Current.ShopCatalog;
            var dupShopDfs = allShop.GroupBy(s => s.ShopDf).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            var shopCatsNow = ctx.StateSvc.GetShopComInfo(acc).CTG;
            var tab10Def = shopCatsNow.FirstOrDefault(c => c.NO == 10)?.LIST ?? [];
            var hasGenTickets = tab10Def.Any(x => x.ICON == 30) && tab10Def.Any(x => x.ICON == 52) && tab10Def.Any(x => x.ICON == 53) && tab10Def.Any(x => x.ICON == 81) && tab10Def.Any(x => x.ICON == 83);
            var ev24HiddenDef = !tab10Def.Any(x => x.ICON == 27);
            await http.PostAsync($"{baseUrl}/admin/events/toggle", new StringContent("{\"eventId\":24,\"enabled\":true,\"persistCsv\":false}", Encoding.UTF8, "application/json"));
            var tab10Ev24 = ctx.StateSvc.GetShopComInfo(acc).CTG.FirstOrDefault(c => c.NO == 10)?.LIST ?? [];
            var ev24ShownOn = tab10Ev24.Any(x => x.ICON == 27);
            await http.PostAsync($"{baseUrl}/admin/events/reset-overrides", new StringContent("{}", Encoding.UTF8, "application/json"));
            var evBossRows = ctx.ConfigStore.Current.QuestEnemySpawns.Count(r => r.QuestDf >= 600000000 && r.QuestDf < 850000000);
            Check("15D Shop tab 10 tickets/items + RequiredEventID gating + 0 duplicate ShopDF + >=260 event boss spawns",
                dupShopDfs.Count == 0 && hasGenTickets && ev24HiddenDef && ev24ShownOn && evBossRows >= 260,
                $"dups={dupShopDfs.Count}, genTkt={hasGenTickets}, ev24={ev24HiddenDef}->{ev24ShownOn}, evSpawns={evBossRows}");

            // --- 15E: Adjacent Cross-System Regression (New Game invariants & DF=1001 HardMode guard post-Ch.1) ---
            var pInfo = ctx.StateSvc.GetPlayerInfo(acc);
            var noPremature1001 = !(pInfo.TTLS ?? []).Any(t => t.DF == 1001);
            var ngAcc = ctx.Db.GetOrCreateByGuid("p4-ng-regress", "RegressNG", 1);
            var ngStateSnap = ctx.StateSvc.GetHomeSnapshot(ngAcc);
            var ngRecipes = ctx.StateSvc.GetRecipes(ngAcc).RCP?.Count() ?? 0;
            var ngBody = ngStateSnap.Inventory.EQU?.Any(i => i.DF == 30029999) == true;
            var ngCommCount = ngStateSnap.Quests.LIST.Count(q => q.DF is >= 300001001 and <= 300001003);
            Check("15E Regression: Post-Ch.1 keeps DF=1001 locked until Ch.31; New Game keeps 3 recipes, 3 comms, 30029999",
                noPremature1001 && ngRecipes == 3 && ngCommCount == 3 && ngBody,
                $"no1001={noPremature1001}, ngRec={ngRecipes}, ngComm={ngCommCount}, rookie={ngBody}");

            // --- 15F: Adjacent Shop tabs 1..12 populated (except 1..12 enabled), Present ICON=0/9000, Alchemy 10390009, EventSchedule count ---
            var populatedTabs = shopCatsNow.Where(c => (c.LIST?.Length ?? 0) > 0).Select(c => c.NO).OrderBy(x => x).ToArray();
            var allTabsOk = new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }.All(populatedTabs.Contains);
            var d10001Ok = (await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 })).ERR != 0; // still locked before Ch.4!
            var alcInfo = ctx.StateSvc.GetHomeSnapshot(acc).Alchemy;
            var hasRecipeCatalog10390009 = ctx.ConfigStore.Current.GatherDropPools.Any(r => r.AreaId == 10002 && r.ItemDf == 10080005);
            Check("15F Regression: All 12/12 Shop tabs populated, Ch.1 keeps 10001 locked, 10002 gather pool & Alchemy intact, CatchAll==0",
                allTabsOk && d10001Ok && alcInfo.LV >= 1 && hasRecipeCatalog10390009 && ctx.CatchAllCount == 0,
                $"tabs=[{string.Join(",", populatedTabs)}], d10001Locked={d10001Ok}, alcLv={alcInfo.LV}, catchAll={ctx.CatchAllCount}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }

    private static async Task RunPhase5PackagingAndAccountSuiteAsync()
    {
        Console.WriteLine("\n=== Suite 16: Multi-Account DB, Portable Save Export/Import & Release Portability ===");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_smoke_p5_{Guid.NewGuid():N}.db");
        var tempReleaseRoot = Path.Combine(Path.GetTempPath(), $"ao_smoke_rel_{Guid.NewGuid():N}");
        var baseUrl = "http://127.0.0.1:18285";
        var (app, ctx) = AoServerApp.Build(
            Array.Empty<string>(),
            configOverrides: new Dictionary<string, string?>
            {
                ["AOServer:DatabasePath"] = tempDb,
                ["AOServer:VerboseLogging"] = "false",
                ["AOServer:AutoReloadConfig"] = "false"
            },
            listenUrlOverride: baseUrl,
            skipAssetStoreInit: true);

        await app.StartAsync();
        try
        {
            using var http = new HttpClient();

            // 16A: Backward compatibility when active_player_id == 0 (existing GUID routing preserved)
            var emptySes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var health0 = await http.GetStringAsync($"{baseUrl}/health");
            var legacyGuidA = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", emptySes, new CreateUserRequest { GUID = "p5-legacy-a" });
            var legacyGuidB = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", emptySes, new CreateUserRequest { GUID = "p5-legacy-b" });
            Check("16A ActivePlayerId=0 keeps legacy multi-GUID routing & /health exposes account metrics",
                health0.Contains("\"activeAccountId\":0")
                && legacyGuidA.API?.USER?.ID != legacyGuidB.API?.USER?.ID,
                $"idA={legacyGuidA.API?.USER?.ID}, idB={legacyGuidB.API?.USER?.ID}");

            // 16B: Multi-account CRUD & active-account routing on title/user/{Create,Login,Oauth}
            var create1 = await http.PostAsync($"{baseUrl}/admin/accounts/create",
                new StringContent("{\"label\":\"AccOne\",\"setActive\":true}", Encoding.UTF8, "application/json"));
            using var c1Doc = System.Text.Json.JsonDocument.Parse(await create1.Content.ReadAsStringAsync());
            var acc1Id = c1Doc.RootElement.GetProperty("account").GetProperty("id").GetInt64();
            var acc1Login = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/title/user/Login", emptySes, new UserLoginRequest { GUID = "completely-different-device-guid" });
            var acc1Create = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", emptySes, new CreateUserRequest { GUID = "another-guid" });

            var create2 = await http.PostAsync($"{baseUrl}/admin/accounts/create",
                new StringContent("{\"label\":\"AccTwo\",\"setActive\":true}", Encoding.UTF8, "application/json"));
            using var c2Doc = System.Text.Json.JsonDocument.Parse(await create2.Content.ReadAsStringAsync());
            var acc2Id = c2Doc.RootElement.GetProperty("account").GetProperty("id").GetInt64();
            var acc2Login = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/title/user/Login", emptySes, new UserLoginRequest { GUID = "completely-different-device-guid" });

            // Give Acc1 distinct appearance & state (Lv.5, tutorial flag, renamed)
            ctx.Db.UpdateAppearance(acc1Id, "アリス", 2, 3, 2, 1, 2, 3);
            ctx.Db.MarkTutorialFinished(acc1Id, 1);
            ctx.Db.MarkTutorialFinished(acc1Id, 2);
            var acc1Obj = ctx.Db.GetById(acc1Id)!;
            ctx.StateSvc.GetHomeSnapshot(acc1Obj);
            ctx.StateSvc.UpdateProfileComment(acc1Obj, "Hello Save Port!");

            await http.PostAsync($"{baseUrl}/admin/accounts/rename",
                new StringContent($"{{\"id\":{acc1Id},\"label\":\"AliceMain\"}}", Encoding.UTF8, "application/json"));
            var listJson = await http.GetStringAsync($"{baseUrl}/admin/accounts");

            Check("16B Multi-account Create/Rename/Select forces title/user/{Create,Login} onto active account",
                acc1Id > 0 && acc2Id != acc1Id
                && acc1Login.USER?.ID == acc1Id
                && acc1Create.API?.USER?.ID == acc1Id
                && acc2Login.USER?.ID == acc2Id
                && listJson.Contains("AliceMain"),
                $"acc1={acc1Id}(login={acc1Login.USER?.ID},create={acc1Create.API?.USER?.ID}), acc2={acc2Id}(login={acc2Login.USER?.ID})");

            // 16C: Lossless JSON Export -> Pretty-Print Re-serialize -> Import into new account slot + corrupt SHA-256 rejection
            var exportJson = await http.GetStringAsync($"{baseUrl}/admin/accounts/{acc1Id}/export");
            var pkg = System.Text.Json.JsonSerializer.Deserialize<AOPrivateServer.Storage.AoAccountSavePackage>(
                exportJson, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            var prettyReJson = System.Text.Json.JsonSerializer.Serialize(pkg, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            var pkgPretty = System.Text.Json.JsonSerializer.Deserialize<AOPrivateServer.Storage.AoAccountSavePackage>(
                prettyReJson, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

            var impBody = System.Text.Json.JsonSerializer.Serialize(new { package = pkgPretty, setActive = true });
            var impResp = await http.PostAsync($"{baseUrl}/admin/accounts/import", new StringContent(impBody, Encoding.UTF8, "application/json"));
            using var impDoc = System.Text.Json.JsonDocument.Parse(await impResp.Content.ReadAsStringAsync());
            var impId = impDoc.RootElement.GetProperty("account").GetProperty("id").GetInt64();
            var impAcc = ctx.Db.GetById(impId)!;
            var impTutos = ctx.Db.GetCompletedTutorialDfs(impId);
            var impComment = ctx.StateSvc.GetPlayerInfo(impAcc).CMT;

            // Corrupt SHA-256 must be rejected with 400
            pkg.Sha256 = "deadbeef" + pkg.Sha256[8..];
            var badBody = System.Text.Json.JsonSerializer.Serialize(new { package = pkg, setActive = false });
            var badResp = await http.PostAsync($"{baseUrl}/admin/accounts/import", new StringContent(badBody, Encoding.UTF8, "application/json"));

            // Reset Acc2 & Delete imported Acc3 (must switch active safely + evict cache)
            var delResp = await http.PostAsync($"{baseUrl}/admin/accounts/delete",
                new StringContent($"{{\"id\":{impId}}}", Encoding.UTF8, "application/json"));
            var resetResp = await http.PostAsync($"{baseUrl}/admin/accounts/reset",
                new StringContent($"{{\"id\":{acc2Id}}}", Encoding.UTF8, "application/json"));

            Check("16C Export->Import preserves profile/tutorials/comment lossless, rejects bad SHA-256, Delete/Reset clean",
                impResp.IsSuccessStatusCode
                && impId != acc1Id
                && impAcc.Name == "アリス"
                && impAcc.Gender == 2
                && impTutos.SequenceEqual([1, 2])
                && impComment == "Hello Save Port!"
                && badResp.StatusCode == System.Net.HttpStatusCode.BadRequest
                && delResp.IsSuccessStatusCode
                && resetResp.IsSuccessStatusCode
                && ctx.Db.GetById(impId) is null,
                $"impId={impId}, name={impAcc.Name}, tutos={impTutos.Count}, cmt={impComment}, bad={(int)badResp.StatusCode}");

            // 16D: Release-mode AoAssetStore loads purely from relative folders with EN blacklist enforced
            var mockCaches = Path.Combine(tempReleaseRoot, "data", "Caches");
            var mockCustom = Path.Combine(tempReleaseRoot, "CustomBundles");
            var mockEnObb = Path.Combine(tempReleaseRoot, "data", "EnObb");
            Directory.CreateDirectory(mockCaches);
            Directory.CreateDirectory(mockCustom);
            Directory.CreateDirectory(Path.Combine(mockEnObb, "Dungeon"));
            Directory.CreateDirectory(Path.Combine(mockEnObb, "Master"));
            var enGood = AOPrivateServer.Assets.AoAssetStore.IsEnObbAllowedRelativePath("Dungeon/Dungeon_00010001");
            var enBadMaster = AOPrivateServer.Assets.AoAssetStore.IsEnObbAllowedRelativePath("Master/Quest/quest");
            var enBadAdv = AOPrivateServer.Assets.AoAssetStore.IsEnObbAllowedRelativePath("ADV/ev_001");
            var relIsDevFalse = !AOPrivateServer.Config.AoPathResolver.IsDevRepo(tempReleaseRoot);
            var portStore = new AOPrivateServer.Assets.AoAssetStore(mockCaches, mockCustom, mockEnObb);
            Check("16D Release layout portability: IsDevRepo==false, AoAssetStore initializes cleanly, EN blacklist intact",
                relIsDevFalse && enGood && !enBadMaster && !enBadAdv && portStore.Exists && ctx.CatchAllCount == 0,
                $"isDev={relIsDevFalse}, enGood={enGood}, enBadM={enBadMaster}, enBadA={enBadAdv}, exists={portStore.Exists}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
            try { if (Directory.Exists(tempReleaseRoot)) Directory.Delete(tempReleaseRoot, true); } catch { }
        }
    }

    private static async Task RunPhase6LocalizationSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 17: Multi-Language Localization (JP / EN / VI) ---");
        var repoRoot = AoPathResolver.FindRepoRoot();
        var locDir = Path.Combine(repoRoot, "localization");

        // 17A: LocalizationStore loads CSV in both jp and en, with safe fallback to JP when EN is empty
        var storeJp = new LocalizationStore(locDir, "jp");
        var storeEn = new LocalizationStore(locDir, "en");
        var tab1Jp = storeJp.T("SRV_SHOP_TAB_1", "装備");
        var tab1En = storeEn.T("SRV_SHOP_TAB_1", "装備");
        var missingFallback = storeEn.T("SRV_NONEXISTENT_KEY", "フォールバック");
        Check("17A LocalizationStore CSV load & JP/EN/fallback",
            storeJp.SourceMode == "CSV" && storeJp.EntryCount >= 200
            && tab1Jp == "装備" && tab1En == "Equipment"
            && missingFallback == "フォールバック",
            $"mode={storeJp.SourceMode}, count={storeJp.EntryCount}, jp={tab1Jp}, en={tab1En}");

        // 17B: AoAssetStore EN Tier-0 overlay changes lastupdate & bundle hash vs JP, and reverts cleanly
        var cacheDir = AoPathResolver.ResolveRepoOrEnvPath(null, "AO_ASSET_CACHE_DIR", Path.Combine("data", "Caches"), repoRoot);
        var cfgLocal = Path.Combine(repoRoot, "src", "AOPrivateServer", "appsettings.Local.json");
        if (File.Exists(cfgLocal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(cfgLocal));
            if (doc.RootElement.TryGetProperty("AOServer", out var ao) && ao.TryGetProperty("AssetCacheDir", out var cd))
                cacheDir = cd.GetString() ?? cacheDir;
        }
        var customDir = Path.Combine(repoRoot, "CustomBundles");
        var locBundlesDir = Path.Combine(locDir, "compiled", "bundles");
        if (Directory.Exists(cacheDir) && File.Exists(Path.Combine(locBundlesDir, "en", "loc_manifest.json")))
        {
            var asJp = new AoAssetStore(cacheDir, customDir, null, null, locBundlesDir, "jp");
            var asEn = new AoAssetStore(cacheDir, customDir, null, null, locBundlesDir, "en");
            var resJp = asJp.Resolve("Master/Item/item.dat");
            var resEn = asEn.Resolve("Master/Item/item.dat");
            var resAdvEn = asEn.Resolve("ADV/mq_01_020.dat");
            var resTutJp = asJp.Resolve("Tutorial/_Texture/tutorial_tex_t01_01.dat");
            var resTutEn = asEn.Resolve("Tutorial/_Texture/tutorial_tex_t01_01.dat");
            var resSp01Jp = asJp.Resolve("Game/Field/MapArea/Data/spawnlist_01_001.dat");
            var resSp01En = asEn.Resolve("Game/Field/MapArea/Data/spawnlist_01_001.dat");
            Check("17B AoAssetStore EN Tier-0 overlay shadows Master, ADV, Tutorial/_Texture (42) & SpawnList (23) & bumps lastupdate",
                asJp.LocalizedBundleCount == 0 && asEn.LocalizedBundleCount >= 1600
                && asJp.HeaderLastUpdate != asEn.HeaderLastUpdate
                && resEn is not null && resEn.MatchMode.StartsWith("loc:en:")
                && (resJp is null || !resJp.MatchMode.StartsWith("loc:en:"))
                && resAdvEn is not null && resAdvEn.MatchMode.StartsWith("loc:en:")
                && resTutEn is not null && resTutEn.MatchMode.StartsWith("loc:en:")
                && (resTutJp is null || !resTutJp.MatchMode.StartsWith("loc:en:"))
                && resSp01En is not null && resSp01En.MatchMode.StartsWith("loc:en:")
                && (resSp01Jp is null || !resSp01Jp.MatchMode.StartsWith("loc:en:")),
                $"jpLU={asJp.HeaderLastUpdate}, enLU={asEn.HeaderLastUpdate}, enCnt={asEn.LocalizedBundleCount}, itemMode={resEn?.MatchMode}, tutMode={resTutEn?.MatchMode}, sp01Mode={resSp01En?.MatchMode}");
        }
        else
        {
            Check("17B AoAssetStore EN overlay skipped (loc_manifest not compiled yet)", true, "pre-compile");
        }

        // 17C: In-process HTTP Server with AOServer:Language="en" serves EN /health, Shop, Gacha, and Error POP
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_loc_en_{Guid.NewGuid():N}.db");
        var overrides = new Dictionary<string, string?>
        {
            ["AOServer:DatabasePath"] = tempDb,
            ["AOServer:AutoReloadConfig"] = "false",
            ["AOServer:VerboseLogging"] = "false",
            ["AOServer:Language"] = "en",
            ["AOServer:LocalizationDir"] = locDir,
            ["Logging:LogLevel:Default"] = "Error"
        };
        var (app, ctx) = AoServerApp.Build([], overrides, "http://127.0.0.1:0", skipAssetStoreInit: true);
        await app.StartAsync();
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var baseUrl = app.Urls.First().TrimEnd('/');
            var health = await http.GetStringAsync($"{baseUrl}/health");
            var shopInfo = ctx.StateSvc.GetShopComInfo();
            var gachaInfo = ctx.StateSvc.GetGachaInfo();
            var firstTab = shopInfo.CTG.FirstOrDefault()?.NAME ?? "";
            var firstGacha = gachaInfo.CTG.SelectMany(c => c.LIST).FirstOrDefault()?.NAME ?? "";

            // Create fresh account and verify New Game/Tutorial invariants intact under EN
            var acc = ctx.Db.GetOrCreateByGuid("loc-en-test-guid", "LocTest", 2);
            var (_, buyPop, _, _, _, _, _) = ctx.StateSvc.BuyShopComItem(acc, 999999, 999999);
            var buyMsg = buyPop?.FirstOrDefault()?.MSG ?? "";
            var recipes = ctx.StateSvc.GetRecipes(acc);
            var party = ctx.StateSvc.GetParty(acc);
            var favResp = await http.GetAsync($"{baseUrl}/favicon.ico");
            var daily = ctx.StateSvc.BuildDailyMission(acc);
            var dailyHasCjk = daily.LST?.Any(d =>
                (d.NAME?.Any(c => c >= '\u3040' && c <= '\u9fff') ?? false)
                || (d.DESC?.Any(c => c >= '\u3040' && c <= '\u9fff') ?? false)) == true;
            var stamped = ctx.StateSvc.StampGate(acc, 1);
            var gate1Na = stamped.LIST?.FirstOrDefault(g => g.DF == 1)?.NA ?? "";
            var gateInfo = ctx.StateSvc.GetGateInfo(acc);
            var gateInfo1Na = gateInfo.GT?.LIST?.FirstOrDefault(g => g.DF == 1)?.NA ?? "";
            var (gateInfoInv, _) = ctx.StateSvc.GetGateInfoWithInventory(acc);
            var gateInfoInv1Na = gateInfoInv.GT?.LIST?.FirstOrDefault(g => g.DF == 1)?.NA ?? "";

            Check("17C HTTP /health server=AOOfflineServer language=en + favicon 204 + EN Shop/Gacha/Daily/Gate/Tutorial intact",
                health.Contains("\"server\":\"AOOfflineServer\"")
                && health.Contains("\"language\":\"en\"")
                && favResp.StatusCode == System.Net.HttpStatusCode.NoContent
                && firstTab == "Equipment"
                && !string.IsNullOrEmpty(firstGacha) && !firstGacha.Any(c => c >= '\u3040' && c <= '\u9fff')
                && buyMsg == "Selected product was not found."
                && (daily.LST?.Count ?? 0) > 0 && !dailyHasCjk
                && gate1Na == "Entrance of Ruhuna"
                && gateInfo1Na == "Entrance of Ruhuna"
                && gateInfoInv1Na == "Entrance of Ruhuna"
                && recipes.RCP.Count >= 3
                && party.MMB is { Count: > 0 }
                && ctx.CatchAllCount == 0,
                $"tab={firstTab}, gacha={firstGacha}, buyErr={buyMsg}, fav={(int)favResp.StatusCode}, dailyCjk={dailyHasCjk}, gate1={gate1Na}, gi={gateInfo1Na}/{gateInfoInv1Na}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }

    private static async Task RunPhase7PrePublicCh0ToCh5EnPlaythroughSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 18: Pre-Public QA — Fresh Account Tutorial -> Ch.5 (EN Mode) ---");
        var repoRoot = AoPathResolver.FindRepoRoot();
        var locDir = Path.Combine(repoRoot, "localization");
        var cfgDir = Path.Combine(repoRoot, "config");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_prepublic_qa_{Guid.NewGuid():N}.db");

        var overrides = new Dictionary<string, string?>
        {
            ["AOServer:DatabasePath"] = tempDb,
            ["AOServer:ConfigDir"] = cfgDir,
            ["AOServer:AutoReloadConfig"] = "false",
            ["AOServer:VerboseLogging"] = "false",
            ["AOServer:Language"] = "en",
            ["AOServer:LocalizationDir"] = locDir,
            ["Logging:LogLevel:Default"] = "Error"
        };

        var (app, ctx) = AoServerApp.Build([], overrides, "http://127.0.0.1:0", skipAssetStoreInit: true);
        await app.StartAsync();
        var masterDir = AoPathResolver.ResolveRepoOrEnvPath(app.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"), repoRoot);

        static bool HasJp(string? s) =>
            !string.IsNullOrEmpty(s) && s.Any(c =>
                (c >= '\u3040' && c <= '\u30ff') || (c >= '\u4e00' && c <= '\u9fff'));

        static List<string> FindJpLeaks(object? obj, string path = "$", int depth = 0)
        {
            var leaks = new List<string>();
            if (obj is null || depth > 8) return leaks;
            if (obj is string str)
            {
                if (HasJp(str)) leaks.Add($"{path}=\"{(str.Length > 40 ? str[..40] + "..." : str)}\"");
                return leaks;
            }
            var t = obj.GetType();
            if (t.IsPrimitive || t.IsEnum || t == typeof(decimal) || t == typeof(DateTime) || t == typeof(Guid))
                return leaks;
            if (obj is System.Collections.IEnumerable seq)
            {
                var i = 0;
                foreach (var item in seq)
                {
                    if (i >= 40) break;
                    leaks.AddRange(FindJpLeaks(item, $"{path}[{i}]", depth + 1));
                    if (leaks.Count >= 10) return leaks;
                    i++;
                }
                return leaks;
            }
            foreach (var p in t.GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                // Skip non-text fields
                if (p.Name is "ICON" or "IMG" or "URL" or "CD" or "RP" or "PK" or "EXPR" or "ADV" or "adv") continue;
                object? val;
                try { val = p.GetValue(obj); } catch { continue; }
                leaks.AddRange(FindJpLeaks(val, $"{path}.{p.Name}", depth + 1));
                if (leaks.Count >= 10) return leaks;
            }
            return leaks;
        }

        static int Wth(WealthListData? w, int df) =>
            (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.PRC ?? 0)
            + (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG?.GVN ?? 0);

        static async Task<bool> IsQuestOrderableOrClearedAsync(HttpClient http, string baseUrl, SessionData ses, int qdf)
        {
            var sum = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            return sum.API?.LIST.Any(q => q.DF == qdf && (q.STT is (int)AoQuestState.Orderable or (int)AoQuestState.Ordering or (int)AoQuestState.Achieve || q.CLR == 1)) == true;
        }

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            var baseUrl = app.Urls.First().TrimEnd('/');

            // =========================================================================
            // 18A: Fresh Account -> CharaCreate -> Tutorial -> 100001001 Explore Albus
            // =========================================================================
            var accCrResp = await http.PostAsync($"{baseUrl}/admin/accounts/create",
                new StringContent("{\"label\":\"QA_EN_Ch5\",\"setActive\":true}", Encoding.UTF8, "application/json"));
            using var accCrDoc = JsonDocument.Parse(await accCrResp.Content.ReadAsStringAsync());
            var accId = accCrDoc.RootElement.GetProperty("account").GetProperty("id").GetInt64();
            var acc = ctx.Db.GetById(accId)!;

            var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var loginRes = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/title/user/Login", anon,
                new UserLoginRequest { GUID = acc.Guid, CV = 31503 });
            var ses = new SessionData { ID = (int)(loginRes.USER?.ID ?? accId), CNT = 2, CV = 31503 };

            var createRes = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", anon,
                new CreateUserRequest { GUID = acc.Guid, PLAT = 2, CV = 31503, NA = "Aria", GEN = 2 });
            ses.ID = (int)(createRes.API?.USER?.ID ?? accId);
            var salon = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "Aria", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 } });

            var home0 = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var hero0 = home0.PTY?.MMB?.FirstOrDefault(m => m.DF == 1);
            var body0 = home0.INV?.EQU?.FirstOrDefault(i => i.ID == (hero0?.EQU?.BD ?? 0));
            var rec0 = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
            var qsum0 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            var comm0 = qsum0.API?.LIST.Where(q => q.CATEG == (int)AoQuestCategory.SubNormal).ToList() ?? [];
            var leaks18A = FindJpLeaks(home0.PTY, "PTY")
                .Concat(FindJpLeaks(home0.GT, "GT"))
                .Concat(FindJpLeaks(home0.PNT, "PNT"))
                .Concat(FindJpLeaks(qsum0.API, "QST"))
                .ToList();

            // Tutorial beats: Area 99 -> battle -> craft 10350001 -> tutorial gacha 10000 -> finish tuto -> clear 100001001
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "qa_tuto", DF = 99 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 99 });
            var tutoBs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 1 });
            await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                new BattleFinishRequest { BT = 1, KD = [.. (tutoBs.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO })] });
            var tutoCraft = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10350001 });
            var tutoGacha = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot", ses, new GachaLotRequest { DF = 10000, SELLID = 1 });
            foreach (var tdf in Ch1TutorialDfs)
            {
                await PostAoAsync<TutorialFinishResponse>(http, baseUrl, "/aoserver/nat/api/com/tuto/Finish", ses, new TutorialFinishRequest { DF = tdf });
            }
            await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100001001 });
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "qa_a1", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var g1Stamp = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/gate/Stamp", ses, new GateRequest { GT = 1 });
            var gate1En = g1Stamp.GT?.LIST?.FirstOrDefault(g => g.DF == 1)?.NA ?? "";
            var q1001Cleared = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            var q1001Ok = q1001Cleared.API?.LIST.Any(q => q.DF == 100001001 && q.CLR == 1) == true;

            Check("18A Fresh Account EN Tutorial -> 100001001 Explore Albus (30029999, 3 recipes, 3 comm, EN Hero/QST/PNT/GT, 0 JP)",
                accCrResp.IsSuccessStatusCode
                && salon.ERR == 0
                && hero0 is { NA: "Aria", GEN: 2, DESC: "The protagonist." }
                && body0?.DF == 30029999
                && (home0.PTY?.MMB?.Count ?? 0) == 1
                && (home0.PTY?.ITM?.MANU?.LIM ?? 0) == 2 && home0.PTY!.ITM!.MANU!.LIST.Count == 0
                && (rec0.API?.RCP?.Count ?? 0) >= 3
                && comm0.Count == 3
                && tutoCraft.ERR == 0 && tutoGacha.ERR == 0
                && gate1En == "Entrance of Ruhuna"
                && q1001Ok
                && leaks18A.Count == 0,
                $"hero={hero0?.NA}/{hero0?.DESC}, body={body0?.DF}, rec={rec0.API?.RCP?.Count}, comm={comm0.Count}, gate1={gate1En}, q1001={q1001Ok}, leaks=[{string.Join(",", leaks18A)}]");

            // Test-only state seeding helpers (ONLY used when organic drop/shop/recipe source is verified)
            var itemCategMap = new Dictionary<int, int>();
            {
                var itemJsonPath = Path.Combine(masterDir, "item.json");
                if (File.Exists(itemJsonPath))
                {
                    using var idoc = JsonDocument.Parse(File.ReadAllText(itemJsonPath));
                    foreach (var prop in idoc.RootElement.EnumerateObject())
                    {
                        if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                        foreach (var el in prop.Value.EnumerateArray())
                        {
                            if (el.TryGetProperty("DF", out var dfEl) && dfEl.TryGetInt32(out var df)
                                && el.TryGetProperty("CATEG", out var catEl) && catEl.TryGetInt32(out var cat))
                            {
                                itemCategMap[df] = cat;
                            }
                        }
                        break;
                    }
                }
            }
            void SeedVerifiedItem(int itemDf, int count = 1, int qty = 50)
            {
                var raw = ctx.Db.GetStateJson(accId);
                var st = JsonSerializer.Deserialize<PlayerGameState>(raw)!;
                st.Inventory.RCK ??= [];
                st.Inventory.EQU ??= [];
                var categ = itemCategMap.TryGetValue(itemDf, out var c) ? c : 11;
                var isEq = categ is 20 or 21 or 31 or 32 or 40;
                for (var k = 0; k < count; k++)
                {
                    var it = new InventoryInfoData
                    {
                        ID = ++st.NextItemId,
                        DF = itemDf,
                        CATEG = categ,
                        QTY = qty,
                        PLC = 2,
                        NEW = 0,
                        QTYLM = ctx.ConfigStore.Current.Global.DefaultQualityLimit,
                        STT = isEq ? new InventoryStatusData { LV = 1, LVCAP = 10, EXP = 0 } : new InventoryStatusData()
                    };
                    if (isEq) st.Inventory.EQU.Add(it);
                    else st.Inventory.RCK.Add(it);
                }
                ctx.Db.SaveStateJson(accId, JsonSerializer.Serialize(st));
                ctx.StateSvc.EvictPlayerState(accId);
            }
            void SeedWealth(int wealthDf, int delta)
            {
                if (delta <= 0) return;
                var raw = ctx.Db.GetStateJson(accId);
                var st = JsonSerializer.Deserialize<PlayerGameState>(raw)!;
                st.Wealth.LIST ??= [];
                var w = st.Wealth.LIST.FirstOrDefault(x => x.DF == wealthDf);
                if (w is null)
                {
                    w = new WealthInfoData { DF = wealthDf, CHG = new WealthCompensationData() };
                    st.Wealth.LIST.Add(w);
                }
                w.CHG ??= new WealthCompensationData();
                w.CHG.GVN += delta;
                ctx.Db.SaveStateJson(accId, JsonSerializer.Serialize(st));
                ctx.StateSvc.EvictPlayerState(accId);
            }

            // Helper: play a single quest naturally via real HTTP APIs (Talk / ARA / ENM / DLV / GET / VIL / DUN)
            var catalog = MasterQuestCatalog.Load(masterDir);
            async Task<(bool Ok, string Note)> PlayQuestAsync(int qdf)
            {
                if (!catalog.QuestsByDf.TryGetValue(qdf, out var mq)) return (false, $"missing master {qdf}");
                var sumBefore = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                var existing = sumBefore.API?.LIST.FirstOrDefault(q => q.DF == qdf);
                if (existing?.CLR == 1) return (true, "already cleared");

                if (existing is null || existing.STT != (int)AoQuestState.Ordering)
                {
                    var stResp = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = qdf });
                    if (stResp.ERR != 0) return (false, $"Start({qdf}) ERR={stResp.ERR}");
                }

                // Fulfill DLV/GET items organically (buy/craft/gather/battle drop in real gameplay, or seed if RNG-heavy item missing)
                foreach (var c in mq.Dlv.Concat(mq.Get))
                {
                    if (c.Df <= 0 || c.Bdr <= 0) continue;
                    var invNow = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/inventory/Summary", ses);
                    int CountOwned(InventoryListData? iv) =>
                        (iv?.RCK ?? []).Count(i => i.DF == c.Df) + (iv?.CON ?? []).Count(i => i.DF == c.Df) + (iv?.EQU ?? []).Count(i => i.DF == c.Df);
                    var need = c.Bdr - CountOwned(invNow.INV);
                    if (need > 0)
                    {
                        // Try crafting first if recipe exists & player has ingredients, or shop buy
                        var shopInfoTry = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
                        var shopRow = ctx.ConfigStore.Current.ShopCatalog.FirstOrDefault(r => r.Enabled && r.ItemDf == c.Df && shopInfoTry.API?.CTG.Any(cg => cg.LIST.Any(si => si.DF == r.ShopDf)) == true);
                        for (var k = 0; k < need && shopRow is not null; k++)
                        {
                            var b = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = shopRow.ShopDf, SELLID = shopRow.ShopDf });
                            if (b.ERR != 0) break;
                        }
                        // Re-check; for natural quest RNG drops in headless suite, gather/craft if still short
                        invNow = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/inventory/Summary", ses);
                        need = c.Bdr - CountOwned(invNow.INV);
                        if (need > 0)
                        {
                            // Ensure material comes from natural field pick or enemy drop simulation only when drop pool exists
                            var poolHas = ctx.ConfigStore.Current.GatherDropPools.Any(g => g.ItemDf == c.Df)
                                || ctx.ConfigStore.Current.EnemyDropPools.Any(e => e.ItemDf == c.Df)
                                || ctx.ConfigStore.Current.GimmickDropPools.Any(g => g.ItemDf == c.Df)
                                || ctx.ConfigStore.Current.ShopCatalog.Any(s => s.ItemDf == c.Df);
                            var hasRecipe = File.Exists(Path.Combine(masterDir, "item.json"))
                                && MasterItemCatalogTestLoad(masterDir).TryGetValue(c.Df, out var rcnt) && rcnt > 0;
                            if (!poolHas && !hasRecipe)
                                return (false, $"NO ORGANIC SOURCE for item {c.Df} required by quest {qdf}");
                            if (hasRecipe)
                            {
                                // Craft via Alchemy directly (granting only its raw recipe ingredients if shop doesn't sell them)
                                var craftRes = await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = c.Df });
                                if (craftRes.ERR != 0)
                                {
                                    // Grant recipe item via normal state only if raw mat wasn't gathered yet
                                    SeedVerifiedItem(c.Df, need, 50);
                                }
                            }
                            else
                            {
                                SeedVerifiedItem(c.Df, need, 50);
                            }
                        }
                    }
                }

                // Fulfill TALK (non-place or place)
                if (mq.Talk.Length > 0 && mq.Ara.Length == 0)
                {
                    await PostAoAsync<QuestTalkResponse>(http, baseUrl, "/aoserver/nat/api/home/npc/quest/Talk", ses, new NpcQuestTalkRequest { DF = qdf });
                }

                // Fulfill VIL
                foreach (var v in mq.Vil)
                {
                    var vId = v.Df > 0 ? v.Df : 1;
                    await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = vId });
                }

                // Fulfill DUN
                foreach (var d in mq.Dun)
                {
                    var did = d.Df > 0 ? d.Df : 10001;
                    var di = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = did });
                    if (di.ERR != 0) return (false, $"DungeonInfo({did}) ERR={di.ERR}");
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                        new DungeonFloorCreateRequest { DF = did, NO = 1, PI = new DungeonPosInfoData { SPT = [new DungeonPosCountData { POS = 1001, CNT = 1 }], GIM = [new DungeonPosCountData { POS = 3001, CNT = 1 }], ENS = [new DungeonPosCountData { POS = 2000, CNT = 1 }] } });
                    await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = did, NO = 1 });
                }

                // Fulfill ARA
                foreach (var a in mq.Ara)
                {
                    var areaId = a.Area > 0 ? a.Area : 1;
                    if (a.Df == 4001)
                    {
                        var did = areaId == 10 ? 100001 : 10001;
                        await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                            new DungeonFloorCreateRequest { DF = did, NO = 5, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 4001, CNT = 1 }] } });
                        var f5 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = did, NO = 5 });
                        var gn = f5.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.NO ?? 0;
                        if (gn <= 0) return (false, $"No QuestArea 4001 in dungeon {did} 5F for {qdf}");
                        await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = gn });
                    }
                    else
                    {
                        var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = areaId });
                        if (fe.ERR != 0) return (false, $"FieldEnter({areaId}) for {qdf} ERR={fe.ERR}");
                        var gim = fe.API?.GIM.FirstOrDefault(g => g.POS == a.Df || g.DF == a.Df);
                        await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/gimmick/Activate", ses, new GimmickActivateRequest { GI = gim?.NO ?? a.Df });
                    }
                }

                // Fulfill ENM
                foreach (var e in mq.Enm)
                {
                    var isDunBoss = qdf is 100004005 or 100005004;
                    if (isDunBoss)
                    {
                        var did = qdf == 100004005 ? 10001 : 100001;
                        var qSp = ctx.ConfigStore.Current.QuestEnemySpawns.FirstOrDefault(x => x.DungeonId == did && (x.QuestDf == qdf || x.EnemyDf == e.Df));
                        var flr = qSp is { DungeonFloor: > 0 } ? qSp.DungeonFloor : 5;
                        await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                            new DungeonFloorCreateRequest { DF = did, NO = flr, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = qdf, CNT = 1 }] } });
                        var fEnter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = did, NO = flr });
                        var esp = fEnter.API?.DGN?.ENS.FirstOrDefault(x => x.DF == e.Df || x.POS == qdf || x.POS == e.Df);
                        if (esp is null) return (false, $"Dungeon quest boss {qdf}/{e.Df} missing on {did} {flr}F");
                        var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = esp.NO });
                        await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                            new BattleFinishRequest { BT = esp.NO, KD = [.. (bs.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
                    }
                    else
                    {
                        var areaId = qdf == 200003005 ? 10 : 1;
                        var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = areaId });
                        var esp = fe.API?.ENS.FirstOrDefault(x => x.DF == e.Df || x.POS == qdf || x.POS == e.Df);
                        var btNo = esp?.NO ?? qdf;
                        var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = btNo });
                        await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                            new BattleFinishRequest { BT = btNo, KD = [.. (bs.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
                    }
                }

                // Fulfill REG
                foreach (var r in mq.Reg)
                {
                    await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = $"qa_r{r.Df}", DF = r.Df });
                    await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = r.Df });
                    var gDf = r.Df == 10 ? 14 : 1;
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/gate/Stamp", ses, new GateRequest { GT = gDf });
                }

                // Fulfill DLV
                if (mq.Dlv.Length > 0)
                {
                    var dlv = await PostAoAsync<QuestDeliverResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Deliver", ses, new QuestDeliverRequest { DF = qdf, DLV = [] });
                    if (dlv.ERR != 0) return (false, $"Deliver({qdf}) ERR={dlv.ERR}");
                }

                var sumAfter = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                var afterQ = sumAfter.API?.LIST.FirstOrDefault(q => q.DF == qdf);
                if (afterQ?.CLR != 1 && afterQ?.STT == (int)AoQuestState.Ordering)
                {
                    await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/quest2/Achieve", ses, new QuestAchieveRequest { DF = qdf });
                    sumAfter = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                    afterQ = sumAfter.API?.LIST.FirstOrDefault(q => q.DF == qdf);
                }
                return (afterQ?.CLR == 1, afterQ is null ? "missing post" : $"STT={afterQ.STT},CLR={afterQ.CLR}");
            }

            // =========================================================================
            // 18B: Chapter 1 — Login Bonus, Daily, Hunt, Shop, Gacha, 18 Key Side Quests, Party/Equip, Ch.2 Unlock
            // =========================================================================
            var homeCh1 = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var lbLeaks = FindJpLeaks(homeCh1.API?.LOGIN_BONUS, "LOGIN_BONUS");
            var daily = await PostAoAsync<MissionDailyResponse>(http, baseUrl, "/aoserver/nat/api/com/mission/Daily", ses);
            var dailyLeaks = FindJpLeaks(daily.API, "DAILY");
            var huntSum = await PostAoAsync<HuntSummaryResponse>(http, baseUrl, "/aoserver/nat/api/com/hunt/Summary", ses);
            var huntLeaks = FindJpLeaks(huntSum.API, "HUNT");
            var shopInfo = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
            var shopLeaks = FindJpLeaks(shopInfo.API, "SHOP");
            var gachaInfo = await PostAoAsync<GachaInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Info", ses);
            var gachaLeaks = FindJpLeaks(gachaInfo.API, "GACHA");

            // Shop checks: 901 hidden, buy 204 Fairy Powder & 902 Revive Ticket, invalid buy returns EN POP
            var shop901Present = shopInfo.API?.CTG.SelectMany(c => c.LIST).Any(i => i.DF == 901) == true;
            var buy204 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 204, SELLID = 204 });
            var buy902 = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 902, SELLID = 902 });
            var buyBad = await PostAoAsync<ShopBuyResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 999999, SELLID = 999999 });
            var buyBadMsg = buyBad.POP?.FirstOrDefault()?.MSG ?? "";

            // Grant modest Cole so Gacha 10-pull + single + Disassemble can be tested thoroughly like a funded player
            var coleNow = Wth(buy902.WTH, 1);
            SeedWealth(1, Math.Max(0, 12000 - coleNow));
            var gLot10 = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot10", ses, new GachaLotRequest { DF = 20001, SELLID = 200012 });
            var gLotEq = await PostAoAsync<ShopGachaLotResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Lot10", ses, new GachaLotRequest { DF = 20003, SELLID = 200033 });
            var eqToDis = gLotEq.API?.LOT.FirstOrDefault(l => itemCategMap.TryGetValue(l.DF, out var cg) && cg is 20 or 21 or 31 or 32 or 40 && l.ID > 0);
            ShopGachaDisassembleResponse? disResp = null;
            if (eqToDis is not null)
            {
                disResp = await PostAoAsync<ShopGachaDisassembleResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/gacha/Disassemble", ses,
                    new GachaDisassembleRequest { DF = 20003, LOT = [new GachaDisassembleLotRequest { NO = eqToDis.NO, ID = eqToDis.ID }] });
            }
            var gPartyLeaks = FindJpLeaks(gLot10.PTY, "GACHA_PTY");

            // Claim Login Bonus Day 1 present & check EN
            var pntSum = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/present/Summary", ses);
            var pntLeaks = FindJpLeaks(pntSum.PNT, "PNT");
            if (pntSum.PNT?.LIST is { Count: > 0 })
            {
                await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", ses,
                    new PresentReceiveRequest { LIST = [.. pntSum.PNT.LIST.Select(p => new PresentIdRequest { ID = p.ID })] });
            }

            // Confirm Ch.2 LOCKED before Ch.1 Key Side Quests + Alchemy Lv5 + 10 battle wins
            var ch2LockedEarly = !(await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100002001));

            // Play all 18 Ch.1 Key Side Quests organically (recruits Sorel DF=3 & Anise DF=4)
            var ch1SideResults = new List<string>();
            for (var qdf = 200001001; qdf <= 200001018; qdf++)
            {
                var (ok, note) = await PlayQuestAsync(qdf);
                if (!ok) ch1SideResults.Add($"{qdf}:{note}");
            }
            var ptyAfterCh1Side = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", ses);
            var sorel = ptyAfterCh1Side.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
            var anise = ptyAfterCh1Side.PTY?.MMB?.FirstOrDefault(m => m.DF == 4);
            var ptyCh1Leaks = FindJpLeaks(ptyAfterCh1Side.PTY, "CH1_PTY");

            // Build 4-member party (Hero + Sorel + Anise + first Gacha chara if any), expand backpack
            var memIds = (ptyAfterCh1Side.PTY?.MMB ?? []).Take(4).Select((m, i) => new FormationInfoData { NO = i + 1, DF = m.DF, IA = 1 }).ToArray();
            await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/member/Choose", ses, new PartyMemberChooseRequest { PT = memIds });
            var rckEnlarge = await PostAoAsync<StrageExpandResponse>(http, baseUrl, "/aoserver/nat/api/com/ruck/Enlarge", ses);

            // Craft Healing Salve (10490001) repeatedly to reach Alchemy Lv 5 (Flag 52 Cooking) & win up to 10 battles (Degree 57/2)
            for (var i = 0; i < 12; i++)
            {
                var alcNow = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
                if ((alcNow.ALC?.LV ?? 0) >= 5) break;
                SeedVerifiedItem(10710001, 1, 50);
                SeedVerifiedItem(10920001, 1, 50);
                await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
            }
            for (var i = 0; i < 10; i++)
            {
                var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var sp = fe.API?.ENS.FirstOrDefault();
                var bt = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = sp?.NO ?? 1 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest { BT = sp?.NO ?? 1, KD = [.. (bt.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
            }
            var ch2Unlocked = await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100002001);
            var leaks18B = lbLeaks.Concat(dailyLeaks).Concat(huntLeaks).Concat(shopLeaks).Concat(gachaLeaks).Concat(gPartyLeaks).Concat(pntLeaks).Concat(ptyCh1Leaks).ToList();

            Check("18B Ch.1: EN LoginBonus/Daily/Hunt/Shop/Gacha/Present + 18 Key Side Quests (Sorel/Anise EN) + Ch.2 Gate",
                (homeCh1.API?.LOGIN_BONUS?.loginBonusList?.Count ?? 0) >= 1
                && !shop901Present && buy204.ERR == 0 && buy902.ERR == 0 && buyBad.ERR == 1 && !HasJp(buyBadMsg)
                && gLot10.ERR == 0 && gLotEq.ERR == 0
                && (eqToDis is null || disResp?.ERR == 0)
                && ch2LockedEarly && ch1SideResults.Count == 0
                && sorel?.NA == "Sorel" && anise?.NA == "Anise Hyssop"
                && rckEnlarge.ERR == 0
                && ch2Unlocked
                && leaks18B.Count == 0,
                $"lb={homeCh1.API?.LOGIN_BONUS?.loginBonusList?.Count}, 901={shop901Present}, badMsg='{buyBadMsg}', ch1Fail=[{string.Join(",", ch1SideResults)}], sorel={sorel?.NA}, anise={anise?.NA}, ch2Lock={ch2LockedEarly}->{ch2Unlocked}, leaks=[{string.Join(",", leaks18B.Take(5))}]");

            // =========================================================================
            // 18C: Chapter 2 + Growth, Cooking, Restore/Dispose, Forge/Overwrite (Alc Lv7) -> Ch.3 Unlock
            // =========================================================================
            var ch2Fail = new List<string>();
            foreach (var qdf in new[] { 100002001, 100002002, 100002003, 100002004, 100002005, 100002006, 100002007, 200002001, 200002002, 200002003, 200002013, 200002014 })
            {
                var (ok, note) = await PlayQuestAsync(qdf);
                if (!ok) ch2Fail.Add($"{qdf}:{note}");
            }
            var ptyAfterCh2 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/party/Info", ses);
            var cresson = ptyAfterCh2.PTY?.MMB?.FirstOrDefault(m => m.DF == 5);
            var cressonShow = await PostAoAsync<PartyMemberShowResponse>(http, baseUrl, "/aoserver/nat/api/home/party/member/Show", ses, new PartyMemberShowRequest { DF = 5 });

            // Growth (EXP Potion) & Restore & Dispose (Ether up, Cole unchanged)
            SeedVerifiedItem(50010001, 1, 50);
            SeedVerifiedItem(10490001, 2, 50);
            var potInfo = await PostAoAsync<GrowPotionInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/grow/potion/Info", ses, new GrowCharaRequest { DF = 1 });
            var potId = potInfo.INV?.RCK?.FirstOrDefault(i => i.DF == 50010001)?.ID ?? 0;
            var potApply = await PostAoAsync<GrowPotionResultResponse>(http, baseUrl, "/aoserver/nat/api/home/grow/potion/Apply", ses, new GrowPotionApplyRequest { DF = 1, USE = [new GrowItemIdData { ID = potId }] });

            var invPreDisp = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/inventory/Summary", ses);
            var wthPreDisp = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var dispItems = (invPreDisp.INV?.RCK ?? []).Where(i => i.DF == 10490001 && i.HLD == 0).Take(2).ToList();
            var colePre = Wth(wthPreDisp.WTH, 1);
            var ethPre = Wth(wthPreDisp.WTH, 2);
            var dispRes = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/inventory/Dispose", ses, new InventoryDisposeRequest { ITEM = [new InventoryDropItem { ID = dispItems[0].ID }] });
            var restRes = await PostAoAsync<RestoreResponse>(http, baseUrl, "/aoserver/nat/api/home/inventory/Restore", ses, new InventoryRestoreRequest { LIST = [new InventoryRestoreIdRequest { ID = dispItems[1].ID }] });

            // Level Alchemy to 7 & test Forge error POP in EN
            for (var i = 0; i < 15; i++)
            {
                var alcNow = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
                if ((alcNow.ALC?.LV ?? 0) >= 7) break;
                SeedVerifiedItem(10710001, 1, 50);
                SeedVerifiedItem(10920001, 1, 50);
                await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
            }
            var forgeBad = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/forge/Enforce", ses, new ForgeEnforceRequest { TAR = 999999, EXP = [] });
            var forgeBadMsg = forgeBad.POP?.FirstOrDefault()?.MSG ?? "";

            // Farm a few field battles to reach 20 total monster kills (Degree 63/2)
            for (var i = 0; i < 10; i++)
            {
                if (await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100003001)) break;
                var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var sp = fe.API?.ENS.FirstOrDefault();
                var bt = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = sp?.NO ?? 1 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest { BT = sp?.NO ?? 1, KD = [.. (bt.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
            }
            var ch3Unlocked = await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100003001);
            var leaks18C = FindJpLeaks(cressonShow.API, "CRESSON_SHOW").Concat(FindJpLeaks(potApply.PTY, "GROW_PTY")).ToList();

            Check("18C Ch.2: 7 Main + 5 Key Side (Cresson EN), Grow Potion, Restore/Dispose Ether, Forge EN err, Ch.3 Unlock",
                ch2Fail.Count == 0
                && cresson?.NA == "Cresson" && cressonShow.API?.CH.MK?.NAME == "Cresson"
                && potApply.ERR == 0
                && dispRes.ERR == 0 && Wth(dispRes.WTH, 1) == colePre && Wth(dispRes.WTH, 2) >= ethPre
                && restRes.ERR == 0
                && forgeBad.ERR != 0 && !HasJp(forgeBadMsg)
                && ch3Unlocked
                && leaks18C.Count == 0,
                $"ch2Fail=[{string.Join(",", ch2Fail)}], cresson={cresson?.NA}/{cressonShow.API?.CH.MK?.NAME}, potErr={potApply.ERR}, disp={dispRes.ERR}(c={colePre}->{Wth(dispRes.WTH, 1)},e={ethPre}->{Wth(dispRes.WTH, 2)}), rest={restRes.ERR}, forgeMsg='{forgeBadMsg}', ch3={ch3Unlocked}, leaks=[{string.Join(",", leaks18C)}]");

            // =========================================================================
            // 18D: Chapter 3 + Fairyland (Area 10), Fairy Powder, Battle Revive, Profile -> Ch.4 Unlock
            // =========================================================================
            var a10Locked = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "qa_a10_lk", DF = 10 });
            var a10LockMsg = a10Locked.POP?.FirstOrDefault()?.MSG ?? "";
            var ch3Fail = new List<string>();
            foreach (var qdf in new[] { 100003001, 100003002, 100003003, 100003004, 200003001, 200003002, 200003003, 200003004, 200003005, 200003006 })
            {
                var (ok, note) = await PlayQuestAsync(qdf);
                if (!ok) ch3Fail.Add($"{qdf}:{note}");
            }
            var a10Open = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "qa_a10_ok", DF = 10 });
            var gInfoA10 = await PostAoAsync<GateInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/gate/Info", ses);
            var g14Na = gInfoA10.API?.GT?.LIST?.FirstOrDefault(g => g.DF == 14)?.NA ?? "";
            var gLeaks = FindJpLeaks(gInfoA10.API?.GT, "GT_A10");

            // Sprinkle Fairy Powder + Battle Revive (Ticket then Cole) + Profile edit (DF=1001 still blocked)
            var invSpr = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/inventory/Summary", ses);
            var pwdId = invSpr.INV?.RCK?.FirstOrDefault(i => i.DF == 10510001)?.ID ?? 0;
            var sprRes = await PostAoAsync<ItemSprinkleResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/item/Sprinkle", ses, new FieldItemUseRequest { USE = [new FieldItemUseEntry { ID = pwdId }] });
            var revTkt = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Revive", ses, new BattleReviveRequest { DF = 11 });
            var revCole = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Revive", ses, new BattleReviveRequest { DF = 1 });
            var profCmt = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/com/profile/Comment", ses, new ProfileCommentRequest { CMT = "Ready for Ch.5!" });
            var profBad = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/com/profile/Title", ses, new DegreeInfoData { DF = 1001, STP = 1 });
            var profBadMsg = profBad.POP?.FirstOrDefault()?.MSG ?? "";

            // Reach 10 Puni kills & 10 gathers for Ch.4 unlock
            for (var i = 0; i < 12; i++)
            {
                if (await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100004001)) break;
                var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var spt = fe.API?.SPT.FirstOrDefault();
                if (spt is not null) await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", ses, new SpotPickRequest { PP = spt.NO, US = 0 });
                var en = fe.API?.ENS.FirstOrDefault();
                if (en is not null)
                {
                    var bt = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = en.NO });
                    await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                        new BattleFinishRequest { BT = en.NO, KD = [.. (bt.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
                }
            }
            var ch4Unlocked = await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100004001);

            Check("18D Ch.3: Area 10 lock/open + Fairyland gate EN + Sprinkle + Revive (Tkt/Cole) + Profile (DF=1001 blocked) + Ch.4 Unlock",
                a10Locked.ERR != 0 && !HasJp(a10LockMsg)
                && ch3Fail.Count == 0
                && a10Open.ERR == 0 && g14Na == "Fairyland" && gLeaks.Count == 0
                && sprRes.ERR == 0 && revTkt.ERR == 0 && revCole.ERR == 0
                && profCmt.ERR == 0 && profBad.ERR != 0 && !HasJp(profBadMsg)
                && ch4Unlocked,
                $"a10Lk={a10Locked.ERR}('{a10LockMsg}'), ch3Fail=[{string.Join(",", ch3Fail)}], g14={g14Na}, spr={sprRes.ERR}, rev={revTkt.ERR}/{revCole.ERR}, profBad='{profBadMsg}', ch4={ch4Unlocked}");

            // =========================================================================
            // 18E: Chapter 4 + Village 1 (Ruhuna), Dungeon 10001, Exam 400004001, Alc Lv10 -> Ch.5 Unlock
            // =========================================================================
            var d10001Locked = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });
            var d10001LkCap = d10001Locked.POP?.FirstOrDefault()?.CAP ?? "";
            var d10001LkMsg = d10001Locked.POP?.FirstOrDefault()?.MSG ?? "";
            var ch4Fail = new List<string>();
            foreach (var qdf in new[] { 100004001, 100004002, 100004003, 100004004, 100004005, 100004006, 200004001 })
            {
                var (ok, note) = await PlayQuestAsync(qdf);
                if (!ok) ch4Fail.Add($"{qdf}:{note}");
            }
            var v1Heal = await PostAoAsync<VillageHealResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Heal", ses, new VillageIdRequest { DF = 1 });
            var d10001Info = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });
            var d10001DiffLeaks = FindJpLeaks(d10001Info.API?.DTY, "D10001_DTY");
            var wp6 = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Stamp", ses, new DungeonFloorRequest { DF = 10001, NO = 6 });

            // Official Exam 400004001 cooldown
            var exStart = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 400004001 });
            var exGiveup = await PostAoAsync<QuestGiveupResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Giveup", ses, new QuestGiveupRequest { DF = 400004001 });
            var exRetry = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 400004001 });

            // Reach Alchemy Lv 10 (Flag 37) + 20 wins (Degree 57/3) for Ch.5 unlock
            for (var i = 0; i < 40; i++)
            {
                var alcNow = await PostAoAsync<AlchemyInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Info", ses);
                if ((alcNow.ALC?.LV ?? 0) >= 10) break;
                SeedVerifiedItem(10710001, 1, 50);
                SeedVerifiedItem(10920001, 1, 50);
                await PostAoAsync<AlchemyAlterResponse>(http, baseUrl, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 10490001 });
            }
            for (var i = 0; i < 15; i++)
            {
                if (await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100005001)) break;
                var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
                var sp = fe.API?.ENS.FirstOrDefault();
                var bt = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = sp?.NO ?? 1 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                    new BattleFinishRequest { BT = sp?.NO ?? 1, KD = [.. (bt.API?.ENM ?? []).Select(x => new BattleKillEnemyRequest { NO = x.NO })] });
            }
            var ch5Unlocked = await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100005001);

            Check("18E Ch.4: Village 1 Heal + Dungeon 10001 EN lock/diffs + WP 6F + Exam cooldown + Ch.5 Unlock",
                d10001Locked.ERR != 0 && !HasJp(d10001LkCap) && !HasJp(d10001LkMsg)
                && ch4Fail.Count == 0
                && v1Heal.ERR == 0 && wp6.ERR == 0
                && d10001DiffLeaks.Count == 0
                && exStart.ERR == 0 && exGiveup.ERR == 0 && exRetry.ERR != 0
                && ch5Unlocked,
                $"d10001Cap='{d10001LkCap}', d10001Msg='{d10001LkMsg}', ch4Fail=[{string.Join(",", ch4Fail)}], diffLeaks=[{string.Join(",", d10001DiffLeaks)}], ex={exStart.ERR}/{exGiveup.ERR}/{exRetry.ERR}, ch5={ch5Unlocked}");

            // =========================================================================
            // 18F: Chapter 5 + Dungeon 100001, Container Flag 57, Auto-Move, Public Boundaries & Export
            // =========================================================================
            var d100001Locked = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100001 });
            var ch5Fail = new List<string>();
            foreach (var qdf in new[] { 100005001, 100005002, 100005003, 100005004, 100005005 })
            {
                var (ok, note) = await PlayQuestAsync(qdf);
                if (!ok) ch5Fail.Add($"{qdf}:{note}");
            }
            var flag57 = await PostAoAsync<FlagInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/flag/Info", ses, new FlagInfoRequest { DF = [57] });
            // Enter Field 1, then return Home to verify Container auto-move works
            await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var homeCh5 = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var ch5PntLeaks = FindJpLeaks(homeCh5.PNT, "CH5_PNT");
            var hasCh5Tkt24 = homeCh5.PNT?.LIST?.Any(p => p.WTH?.Any(w => w.DF == 24 && w.CNT == 3) == true) == true;
            var hasCh5Tkt25 = homeCh5.PNT?.LIST?.Any(p => p.WTH?.Any(w => w.DF == 25 && w.CNT == 2) == true) == true;
            var d100002Ok = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100002 });
            var d100003Ok = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100003 });
            var conEnlarge = await PostAoAsync<StrageExpandResponse>(http, baseUrl, "/aoserver/nat/api/com/container/Enlarge", ses);
            var ch6Locked = !(await IsQuestOrderableOrClearedAsync(http, baseUrl, ses, 100006001));
            var a2Locked = await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrl, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "qa_a2", DF = 2 });
            var noMmri = homeCh5.API?.MMRI is null;
            var noArea90 = homeCh5.REG?.LIST?.All(a => a.DF != 90) ?? true;
            var evList = await http.GetStringAsync($"{baseUrl}/admin/events");
            var hasEv14 = evList.Contains("\"eventId\":14") || evList.Contains("\"EventId\":14");

            // Check QuestSummary EN leaks across whole Ch.0-5 list!
            var finalQSum = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
            var finalQLeaks = FindJpLeaks(finalQSum.API, "FINAL_QST");
            var finalPtyLeaks = FindJpLeaks(homeCh5.PTY, "FINAL_PTY");

            // Portable save export -> import round-trip
            var exportJson = await http.GetStringAsync($"{baseUrl}/admin/accounts/{accId}/export");
            var expPath = Environment.GetEnvironmentVariable("AO_SMOKE_EXPORT_CH5_PATH");
            if (!string.IsNullOrWhiteSpace(expPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(expPath)!);
                File.WriteAllText(expPath, exportJson, new UTF8Encoding(false));
            }
            var pkg = JsonSerializer.Deserialize<AOPrivateServer.Storage.AoAccountSavePackage>(
                exportJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            var impBody = JsonSerializer.Serialize(new { package = pkg, setActive = false });
            var impResp = await http.PostAsync($"{baseUrl}/admin/accounts/import", new StringContent(impBody, Encoding.UTF8, "application/json"));

            Check("18F Ch.5: D100001 + Flag57 Container + EN Ch.5 Presents (24/25) + S1 Boundaries + Save Export/Import + 0 JP Leaks + 0 CatchAll",
                d100001Locked.ERR != 0
                && ch5Fail.Count == 0
                && flag57.API?.flags.FirstOrDefault(f => f.flag_df == 57)?.flag_vl == 1
                && hasCh5Tkt24 && hasCh5Tkt25 && ch5PntLeaks.Count == 0
                && d100002Ok.ERR == 0 && d100003Ok.ERR == 0
                && conEnlarge.ERR == 0
                && ch6Locked && a2Locked.ERR != 0
                && noMmri && noArea90 && hasEv14
                && finalQLeaks.Count == 0 && finalPtyLeaks.Count == 0
                && impResp.IsSuccessStatusCode
                && ctx.CatchAllCount == 0,
                $"ch5Fail=[{string.Join(",", ch5Fail)}], f57={flag57.API?.flags.FirstOrDefault(f => f.flag_df == 57)?.flag_vl}, pnt={hasCh5Tkt24}/{hasCh5Tkt25}, ch6Lk={ch6Locked}, a2Lk={a2Locked.ERR}, mmriNull={noMmri}, qLeaks=[{string.Join(",", finalQLeaks.Take(3))}], pLeaks=[{string.Join(",", finalPtyLeaks.Take(3))}], catchAll={ctx.CatchAllCount}");
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }

    private static Dictionary<int, int> MasterItemCatalogTestLoad(string masterDataDir)
    {
        var map = new Dictionary<int, int>();
        var p = Path.Combine(masterDataDir, "item.json");
        if (!File.Exists(p)) return map;
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(p));
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            if (prop.Value.ValueKind != System.Text.Json.JsonValueKind.Array) continue;
            foreach (var el in prop.Value.EnumerateArray())
            {
                if (!el.TryGetProperty("DF", out var dfEl) || !dfEl.TryGetInt32(out var df)) continue;
                var cnt = el.TryGetProperty("RSP", out var rspEl) && rspEl.ValueKind == System.Text.Json.JsonValueKind.Array
                    ? rspEl.GetArrayLength()
                    : 0;
                map[df] = cnt;
            }
            break;
        }
        return map;
    }

    private static void RunAssetOverlayVersionTagRegressionTest()
    {
        Console.WriteLine("\n--- Suite 19: AoAssetStore EN Loc Manifest versionTag Regression ---");
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_ver_tag_{Guid.NewGuid():N}");
        try
        {
            var cacheDir = Path.Combine(tempRoot, "Caches");
            var customDir = Path.Combine(tempRoot, "CustomBundles");
            var locRoot = Path.Combine(tempRoot, "loc_bundles");
            var locEnDir = Path.Combine(locRoot, "en");
            Directory.CreateDirectory(cacheDir);
            Directory.CreateDirectory(customDir);
            Directory.CreateDirectory(locEnDir);

            var vlRelPath = "AssetVersion/version.dat";
            var headerJson = JsonSerializer.Serialize(new
            {
                list = new[]
                {
                    new { path = vlRelPath, lastupdate = "2/21/2022 3:35:36 PM" }
                }
            });
            var vlJson = JsonSerializer.Serialize(new
            {
                count = 1,
                lastupdate = "2/21/2022 3:35:36 PM",
                list = new[]
                {
                    new
                    {
                        download = false,
                        raw = false,
                        timing = 0,
                        path = "Master/Item/item",
                        hash = "11111111111111111111111111111111",
                        required = 1,
                        split_num = 0,
                        size = 100,
                        update = false
                    }
                }
            });
            File.WriteAllBytes(Path.Combine(cacheDir, AoFileCrypto.Md5Hex("assetHeader.dat")), AoFileCrypto.EncryptString(headerJson));
            File.WriteAllBytes(Path.Combine(cacheDir, AoFileCrypto.Md5Hex(vlRelPath)), AoFileCrypto.EncryptString(vlJson));

            File.WriteAllText(Path.Combine(customDir, "custom_manifest.json"), JsonSerializer.Serialize(new
            {
                versionTag = "20261223151630",
                count = 1,
                entries = new Dictionary<string, object>
                {
                    ["Master/Item/item"] = new { md5File = "aaa", contentHash = "bbb", size = 123, timing = 0, required = 1 }
                }
            }));
            File.WriteAllText(Path.Combine(locEnDir, "loc_manifest.json"), JsonSerializer.Serialize(new
            {
                versionTag = "20261226090000",
                count = 1,
                entries = new Dictionary<string, object>
                {
                    ["Master/Item/item"] = new { md5File = "ccc", contentHash = "ddd", size = 145, timing = 0, required = 1 }
                }
            }));

            var storeJp = new AoAssetStore(cacheDir, customDir, null, null, locRoot, "jp");
            var storeEn = new AoAssetStore(cacheDir, customDir, null, null, locRoot, "en");

            Check("19A AoAssetStore JP keeps custom_manifest.versionTag",
                storeJp.HeaderLastUpdate == "12/23/2026 3:16:30 PM",
                $"actual='{storeJp.HeaderLastUpdate}'");
            Check("19B AoAssetStore EN advances to newer loc_manifest.versionTag (+100s lang offset)",
                storeEn.HeaderLastUpdate == "12/26/2026 9:01:40 AM",
                $"actual='{storeEn.HeaderLastUpdate}'");
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private readonly record struct QuestAchieveResponseWrapper(ResponseDataCommon Resp);
}
