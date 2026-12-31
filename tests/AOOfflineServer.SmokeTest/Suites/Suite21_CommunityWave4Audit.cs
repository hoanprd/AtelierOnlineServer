using System.Reflection;
using System.Text;
using System.Text.Json;
using AOOfflineServer;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Adb;
using AOOfflineServer.Core.Paths;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Game;
using AOOfflineServer.Protocol;
using Microsoft.Data.Sqlite;

namespace AOOfflineServer.SmokeTest;

internal static partial class Program
{
    private static async Task RunCommunityWave4AuditSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 21: Community Bugfix Wave 4 (No.8 ARA Area Scoping & Restart Persistence, No.9 Gacha LVCAP / 10* / Migration, No.10 AdbActivityParser) ---");

        var repoRoot = AoPathResolver.FindRepoRoot();
        var repoConfigDir = GameConfigStore.ResolveConfigDir(null);
        var repoSpawnDir = AoPathResolver.ResolveRepoOrEnvPath(null, "AO_SPAWN_LIST_DIR", Path.Combine("data", "SpawnList"), repoRoot);
        var cfgLocal = Path.Combine(repoRoot, "src", "AOOfflineServer", "appsettings.Local.json");
        if (File.Exists(cfgLocal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(cfgLocal));
            if (doc.RootElement.TryGetProperty("AOServer", out var ao) && ao.TryGetProperty("SpawnListDir", out var sd))
            {
                var raw = sd.GetString();
                if (!string.IsNullOrWhiteSpace(raw)) repoSpawnDir = raw;
            }
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_smoke_s21_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        try
        {
            // 21A (AC-01) & 21B (AC-02) & 21C (AC-03): ARA.DF Area Scoping (Field + FieldDungeon) + 2-instance Restart Persistence
            var wave4Db = Path.Combine(tempRoot, "wave4_no8.db");
            var tempSpawnDir = Path.Combine(tempRoot, "SpawnList");
            Directory.CreateDirectory(tempSpawnDir);
            CopyDirectoryRecursive(repoSpawnDir, tempSpawnDir);

            // Augment temp SpawnList_02_102_Dun.txt with overlapping 15003/15005 (keeping 15007) for deterministic AC-02 test
            var dun102Path = Path.Combine(tempSpawnDir, "SpawnList_02_102_Dun.txt");
            var origDun102 = File.Exists(dun102Path) ? await File.ReadAllTextAsync(dun102Path, Encoding.UTF8) : string.Empty;
            await File.WriteAllTextAsync(
                dun102Path,
                origDun102.TrimEnd() + "\n15003,12,0,0,0,0,0,0,0\\0,\n15005,12,0,0,0,0,0,0,0\\0,\n",
                Encoding.UTF8);

            // Augment temp SpawnList_10_001.txt with 4001 (type=12) so AC-01 tests 100005005 directly on Area 10 vs Area 1
            var sp10Path = Path.Combine(tempSpawnDir, "SpawnList_10_001.txt");
            var origSp10 = File.Exists(sp10Path) ? await File.ReadAllTextAsync(sp10Path, Encoding.UTF8) : string.Empty;
            await File.WriteAllTextAsync(
                sp10Path,
                origSp10.TrimEnd() + "\n4001,12,0,0,0,0,0,0,0\\0,\n",
                Encoding.UTF8);

            static QuestDetailData MakeOrderingAraQuest(int df, int araDf) => new()
            {
                DF = df,
                CATEG = 1,
                TYPE = (int)AoQuestType.Place,
                STT = (int)AoQuestState.Ordering,
                STP = 2,
                ARA = [new QuestConditionsData { DF = araDf, BDR = 1, NOW = 0 }]
            };

            long pNo8Id;
            SessionData sesNo8;
            long createdRoomId;
            HashSet<int> area2SpotNos;

            var ovr1 = new Dictionary<string, string?>
            {
                ["AOServer:DatabasePath"] = wave4Db,
                ["AOServer:ConfigDir"] = repoConfigDir,
                ["AOServer:SpawnListDir"] = tempSpawnDir,
                ["AOServer:AutoReloadConfig"] = "false",
                ["AOServer:VerboseLogging"] = "false",
                ["Logging:LogLevel:Default"] = "Error"
            };
            var (app1, ctx1) = AoServerApp.Build([], ovr1, "http://127.0.0.1:0", skipAssetStoreInit: true);
            await app1.StartAsync();
            try
            {
                var base1 = app1.Urls.First().TrimEnd('/');
                var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var cr = await PostAoAsync<TitleUserCreateResponse>(http, base1, "/aoserver/nat/api/title/user/Create", anon,
                    new CreateUserRequest { GUID = "wave4-no8-guid", PLAT = 2, CV = 31503 });
                pNo8Id = cr.API!.USER.ID;
                sesNo8 = new SessionData { ID = (int)pNo8Id, CNT = 2, CV = 31503 };
                await PostAoAsync<SalonChooseResponse>(http, base1, "/aoserver/nat/api/home/salon/Choose", sesNo8,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = "ウェーブ4", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 }
                    });

                var acc1 = ctx1.Db.GetOrCreateByGuid("wave4-no8-guid", "W4", 2);
                void MutateNo8(Action<PlayerGameState> mut)
                {
                    var st = JsonSerializer.Deserialize<PlayerGameState>(ctx1.Db.GetStateJson(acc1.Id))!;
                    mut(st);
                    ctx1.Db.SaveStateJson(acc1.Id, JsonSerializer.Serialize(st));
                    ctx1.StateSvc.EvictPlayerState(acc1.Id);
                }
                MutateNo8(s =>
                {
                    s.ClearedQuestDfs.Add(100001001);
                    s.ClearedQuestDfs.Add(200003003); // unlock Area 10
                    s.ClearedQuestDfs.Add(200006002); // unlock Area 2 & 20102
                    var al = (s.Areas.LIST ?? []).ToList();
                    foreach (var aid in new[] { 1, 2, 10 })
                        if (al.All(x => x.DF != aid)) al.Add(new UnlockAreaInfoData { DF = aid });
                    s.Areas.LIST = [.. al];
                    s.Quests.RemoveAll(q => q.DF is 100007001 or 100007002 or 100007004 or 100005005 or 100002002 or 100002004);
                    s.Quests.Add(MakeOrderingAraQuest(100007001, 15005)); // AREA=2
                    s.Quests.Add(MakeOrderingAraQuest(100007002, 15003)); // AREA=2
                    s.Quests.Add(MakeOrderingAraQuest(100007004, 15007)); // AREA=2
                    s.Quests.Add(MakeOrderingAraQuest(100005005, 4001));  // AREA=10
                });

                var fArea1 = await PostAoAsync<FieldEnterResponse>(http, base1, "/aoserver/nat/api/explore/field/Enter", sesNo8,
                    new ExploreFieldEnterRequest { DF = 1 });
                var fArea2 = await PostAoAsync<FieldEnterResponse>(http, base1, "/aoserver/nat/api/explore/field/Enter", sesNo8,
                    new ExploreFieldEnterRequest { DF = 2 });
                var fArea10 = await PostAoAsync<FieldEnterResponse>(http, base1, "/aoserver/nat/api/explore/field/Enter", sesNo8,
                    new ExploreFieldEnterRequest { DF = 10 });

                var a1Gim = (fArea1.API?.GIM ?? []).Select(g => g.POS).ToHashSet();
                var a2Gim = (fArea2.API?.GIM ?? []).Select(g => g.POS).ToHashSet();
                var a10Gim = (fArea10.API?.GIM ?? []).Select(g => g.POS).ToHashSet();
                var catalog = ctx1.StateSvc.Master.GetMasterQuestCatalog();
                var araMatchMi = typeof(MasterQuestCatalog).GetMethod("IsAraConditionMatchingArea", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
                bool AraMatches(int qDf, int idx, int araDf, int area) => (bool)araMatchMi.Invoke(null, [catalog, qDf, idx, araDf, area])!;
                var helperOk = AraMatches(100005005, 0, 4001, 10)
                    && !AraMatches(100005005, 0, 4001, 1)
                    && AraMatches(100007001, 0, 15005, 2)
                    && !AraMatches(100007001, 0, 15005, 1)
                    && AraMatches(999999999, 0, 15005, 1); // unknown quest passes

                Check("21A (AC-01) Field ARA.DF Area scoping blocks cross-area 15003/15005/4001 & keeps valid Area 2/10 markers",
                    fArea1.ERR == 0 && fArea2.ERR == 0 && fArea10.ERR == 0
                    && helperOk
                    && !a1Gim.Contains(15003) && !a1Gim.Contains(15005) && !a1Gim.Contains(4001)
                    && a2Gim.Contains(15003) && a2Gim.Contains(15005) && a2Gim.Contains(15007)
                    && a10Gim.Contains(4001)
                    && ctx1.CatchAllCount == 0,
                    $"a1=[{a1Gim.Contains(15003)},{a1Gim.Contains(15005)},{a1Gim.Contains(4001)}], a2=[{a2Gim.Contains(15003)},{a2Gim.Contains(15005)},{a2Gim.Contains(15007)}], a10_4001={a10Gim.Contains(4001)}");

                // 21B (AC-02): Sibling FieldDungeon 20102 (ReturnArea=2) must NOT leak Area 1 ARA 15003/15005, and MUST emit Area 2 ARA 15003/15005/15007
                MutateNo8(s =>
                {
                    s.Quests.RemoveAll(q => q.DF is 100007001 or 100007002 or 100007004 or 100002002 or 100002004);
                    s.Quests.Add(MakeOrderingAraQuest(100002002, 15003)); // AREA=1
                    s.Quests.Add(MakeOrderingAraQuest(100002004, 15005)); // AREA=1
                });
                var fdArea1Only = await PostAoAsync<DungeonFieldDataResponse>(http, base1, "/aoserver/nat/api/explore/dungeon/floor/Enter", sesNo8,
                    new DungeonFloorRequest { DF = 20102, NO = 1 });
                var fdGimNoLeak = (fdArea1Only.API?.DGN?.GIM ?? []).Select(g => g.POS).ToHashSet();

                MutateNo8(s =>
                {
                    s.Quests.RemoveAll(q => q.DF is 100002002 or 100002004);
                    s.Quests.Add(MakeOrderingAraQuest(100007001, 15005)); // AREA=2
                    s.Quests.Add(MakeOrderingAraQuest(100007002, 15003)); // AREA=2
                    s.Quests.Add(MakeOrderingAraQuest(100007004, 15007)); // AREA=2
                });
                var fdArea2 = await PostAoAsync<DungeonFieldDataResponse>(http, base1, "/aoserver/nat/api/explore/dungeon/floor/Enter", sesNo8,
                    new DungeonFloorRequest { DF = 20102, NO = 1 });
                var fdGimArea2 = (fdArea2.API?.DGN?.GIM ?? []).Select(g => g.POS).ToHashSet();

                Check("21B (AC-02) Sibling FieldDungeon 20102 (ReturnArea=2) blocks Area 1 ARA 15003/15005 & shows Area 2 15003/15005/15007",
                    fdArea1Only.ERR == 0 && fdArea2.ERR == 0
                    && !fdGimNoLeak.Contains(15003) && !fdGimNoLeak.Contains(15005) && !fdGimNoLeak.Contains(15007)
                    && fdGimArea2.Contains(15003) && fdGimArea2.Contains(15005) && fdGimArea2.Contains(15007)
                    && ctx1.CatchAllCount == 0,
                    $"noLeak=[{fdGimNoLeak.Contains(15003)},{fdGimNoLeak.Contains(15005)},{fdGimNoLeak.Contains(15007)}], a2=[{fdGimArea2.Contains(15003)},{fdGimArea2.Contains(15005)},{fdGimArea2.Contains(15007)}]");

                // Prepare Room on Area 2 with 100007004 Ordering, then stop server #1 completely for AC-03
                var room2 = await PostAoAsync<ExploreRoomCreateResponse>(http, base1, "/aoserver/nat/api/explore/room/Create", sesNo8,
                    new ExploreRoomCreateRequest { PHO = "w4_ch7", DF = 2 });
                createdRoomId = room2.API!.RID;
                var enter2Before = await PostAoAsync<FieldEnterResponse>(http, base1, "/aoserver/nat/api/explore/field/Enter", sesNo8,
                    new ExploreFieldEnterRequest { DF = 2 });
                area2SpotNos = (enter2Before.API?.SPT ?? []).Select(p => p.POS).ToHashSet();
            }
            finally
            {
                await app1.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // Server #2 boots fresh on same SQLite DB (empty RoomToArea RAM!)
            var (app2, ctx2) = AoServerApp.Build([], ovr1, "http://127.0.0.1:0", skipAssetStoreInit: true);
            await app2.StartAsync();
            try
            {
                var base2 = app2.Urls.First().TrimEnd('/');
                var reload2 = await PostAoAsync<FieldEnterResponse>(http, base2, "/aoserver/nat/api/explore/field/Reload", sesNo8,
                    new ExploreFieldReloadRequest { RID = createdRoomId });
                var enter2After = await PostAoAsync<FieldEnterResponse>(http, base2, "/aoserver/nat/api/explore/field/Enter2", sesNo8,
                    new ExploreFieldEnter2Request { RID = createdRoomId, RNO = 1 });
                var enterZeroRid = await PostAoAsync<FieldEnterResponse>(http, base2, "/aoserver/nat/api/explore/field/Enter2", sesNo8,
                    new ExploreFieldEnter2Request { RID = 0, RNO = 1 });

                var reloadSpots = (reload2.API?.SPT ?? []).Select(p => p.POS).ToHashSet();
                var enter2Spots = (enter2After.API?.SPT ?? []).Select(p => p.POS).ToHashSet();
                var zeroSpots = (enterZeroRid.API?.SPT ?? []).Select(p => p.POS).ToHashSet();
                var reloadHas15007 = reload2.API?.GIM.Any(g => g.POS == 15007) == true;
                var enter2Has15007 = enter2After.API?.GIM.Any(g => g.POS == 15007) == true;
                var zeroHas15007 = enterZeroRid.API?.GIM.Any(g => g.POS == 15007) == true;

                Check("21C (AC-03) Post-restart FieldReload & Enter2 restore Area 2 + POS=15007; RID=0 falls back to Area 1",
                    reload2.ERR == 0 && enter2After.ERR == 0 && enterZeroRid.ERR == 0
                    && reloadSpots.SetEquals(area2SpotNos) && enter2Spots.SetEquals(area2SpotNos)
                    && !zeroSpots.SetEquals(area2SpotNos)
                    && reloadHas15007 && enter2Has15007 && !zeroHas15007
                    && ctx2.CatchAllCount == 0,
                    $"rid={createdRoomId}, reload15007={reloadHas15007}, enter2_15007={enter2Has15007}, rid0_15007={zeroHas15007}, sptMatch={reloadSpots.SetEquals(area2SpotNos)}/{enter2Spots.SetEquals(area2SpotNos)}");
            }
            finally
            {
                await app2.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // 21D (AC-05) & 21E (AC-06) & 21H (AC-12): Gacha LVCAP=GRD*10 (normal + companion), Story Join 2*/20, Limit Break 10*/Lv100 & Starter Invariants
            var gachaCfgDir = Path.Combine(tempRoot, "cfg_no9");
            CopyDirectoryRecursive(repoConfigDir, gachaCfgDir);
            var gachaPoolPath = Path.Combine(gachaCfgDir, "table", "GachaPool.csv");
            var poolHeader = string.Join("\n", (await File.ReadAllLinesAsync(gachaPoolPath, Encoding.UTF8)).Take(2));
            await File.WriteAllTextAsync(
                gachaPoolPath,
                poolHeader
                + "\n,20001,1002,100,1,0,4,1,0,1,Chara" // non-companion 4*
                + "\n,20002,5001,100,1,0,5,1,0,1,Chara" // non-companion 5* (Rorona)
                + "\n,20003,3,100,1,0,3,1,0,1,Chara"    // companion Sorel 3*
                + "\n,20004,5,100,1,0,4,1,0,1,Chara\n", // companion Cresson 4*
                new UTF8Encoding(true));

            var no9Db = Path.Combine(tempRoot, "wave4_no9.db");
            var (app9, ctx9, base9, _) = await StartTestServerAsync(no9Db, gachaCfgDir);
            try
            {
                var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var crG = await PostAoAsync<TitleUserCreateResponse>(http, base9, "/aoserver/nat/api/title/user/Create", anon,
                    new CreateUserRequest { GUID = "wave4-no9-gacha-guid", PLAT = 2, CV = 31503 });
                var sesG = new SessionData { ID = (int)crG.API!.USER.ID, CNT = 2, CV = 31503 };
                var crStory = await PostAoAsync<TitleUserCreateResponse>(http, base9, "/aoserver/nat/api/title/user/Create", anon,
                    new CreateUserRequest { GUID = "wave4-no9-story-guid", PLAT = 2, CV = 31503 });
                var sesStory = new SessionData { ID = (int)crStory.API!.USER.ID, CNT = 2, CV = 31503 };

                // 21H (AC-12): New Game starter invariants + chara_lvcap_sync_v1 pre-marked
                var homeInit = await PostAoAsync<HomeEnterResponse>(http, base9, "/aoserver/nat/api/home/Enter", sesG);
                var recipesInit = await PostAoAsync<AlchemyInfoResponse>(http, base9, "/aoserver/nat/api/home/alchemy/Info", sesG);
                var qstSumInit = await PostAoAsync<QuestSummaryResponse>(http, base9, "/aoserver/nat/api/home/quest2/Summary", sesG);
                var heroInit = homeInit.PTY?.MMB?.FirstOrDefault(m => m.DF == 1);
                var heroBody = homeInit.INV?.EQU?.FirstOrDefault(e => e.ID == heroInit?.EQU?.BD);
                var rcpSet = (recipesInit.API?.RCP ?? []).Select(r => r.DF).ToHashSet();
                var commSet = (qstSumInit.API?.LIST ?? []).Where(q => q.DF is >= 300001001 and <= 300001003).Select(q => q.DF).ToHashSet();
                var accG = ctx9.Db.GetOrCreateByGuid("wave4-no9-gacha-guid", "W4G", 2);
                var hasMigToken = ctx9.StateSvc.Store.ExecuteLocked(accG, s => s.AppliedMigrations.Contains("chara_lvcap_sync_v1"));

                Check("21H (AC-12) New Game starter invariants (30029999, Hero 2*/20, 3 recipes, 3 commissions, chara_lvcap_sync_v1 pre-marked)",
                    homeInit.ERR == 0 && homeInit.API?.LV_LIMIT?.MAX_LV == 10
                    && heroInit is { GRD: 2, LVCAP: 20 } && heroBody?.DF == 30029999
                    && rcpSet.Count == 3 && new[] { 10350001, 10490001, 20090001 }.All(rcpSet.Contains)
                    && commSet.Count == 3
                    && hasMigToken,
                    $"lvLimit={homeInit.API?.LV_LIMIT?.MAX_LV}, hero=({heroInit?.GRD}/{heroInit?.LVCAP},bd={heroBody?.DF}), rcps={rcpSet.Count}, comms={commSet.Count}, mig={hasMigToken}");

                // Gacha pulls for AC-05
                var p1002 = await PostAoAsync<ShopGachaLotResponse>(http, base9, "/aoserver/nat/api/home/shop/gacha/Lot", sesG,
                    new GachaLotRequest { DF = 20001, SELLID = 200011 }); // 4*
                var p5001 = await PostAoAsync<ShopGachaLotResponse>(http, base9, "/aoserver/nat/api/home/shop/gacha/Lot", sesG,
                    new GachaLotRequest { DF = 20002, SELLID = 200022 }); // 5*
                var p3 = await PostAoAsync<ShopGachaLotResponse>(http, base9, "/aoserver/nat/api/home/shop/gacha/Lot", sesG,
                    new GachaLotRequest { DF = 20003, SELLID = 200032 }); // Sorel companion 3*
                var p5 = await PostAoAsync<ShopGachaLotResponse>(http, base9, "/aoserver/nat/api/home/shop/gacha/Lot", sesG,
                    new GachaLotRequest { DF = 20004, SELLID = 200041 }); // Cresson companion 4*

                var m1002 = p1002.PTY?.MMB?.FirstOrDefault(m => m.DF == 1002);
                var m5001 = p5001.PTY?.MMB?.FirstOrDefault(m => m.DF == 5001);
                var m3 = p3.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
                var m5 = p5.PTY?.MMB?.FirstOrDefault(m => m.DF == 5);
                var eqById = (p5.INV?.EQU ?? []).ToDictionary(e => e.ID);
                var m3Bd = m3?.EQU?.BD > 0 && eqById.TryGetValue(m3.EQU.BD, out var b3) ? b3.DF : 0;
                var m5Bd = m5?.EQU?.BD > 0 && eqById.TryGetValue(m5.EQU.BD, out var b5) ? b5.DF : 0;

                // Story Companion Join path (200001009 Sorel & 200002003 Cresson) MUST remain GRD=2, LVCAP=20
                await PostAoAsync<HomeEnterResponse>(http, base9, "/aoserver/nat/api/home/Enter", sesStory);
                var accStory = ctx9.Db.GetOrCreateByGuid("wave4-no9-story-guid", "W4S", 2);
                var stStory = JsonSerializer.Deserialize<PlayerGameState>(ctx9.Db.GetStateJson(accStory.Id))!;
                stStory.Quests.Add(new QuestDetailData { DF = 200001009, CATEG = 2, STT = (int)AoQuestState.Ordering, STP = 2 });
                stStory.Quests.Add(new QuestDetailData { DF = 200002003, CATEG = 2, STT = (int)AoQuestState.Ordering, STP = 2 });
                ctx9.Db.SaveStateJson(accStory.Id, JsonSerializer.Serialize(stStory));
                ctx9.StateSvc.EvictPlayerState(accStory.Id);
                var achSorel = await PostAoAsync<ResponseDataCommon>(http, base9, "/aoserver/nat/api/home/quest2/Achieve", sesStory,
                    new QuestAchieveRequest { DF = 200001009 });
                var achCresson = await PostAoAsync<ResponseDataCommon>(http, base9, "/aoserver/nat/api/home/quest2/Achieve", sesStory,
                    new QuestAchieveRequest { DF = 200002003 });
                var stSorel = achCresson.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
                var stCresson = achCresson.PTY?.MMB?.FirstOrDefault(m => m.DF == 5);

                Check("21D (AC-05) Gacha sets LVCAP=GRD*10 (normal 4*/5* + companion 3*/4* w/ 30029999); Story Join keeps 2*/20",
                    m1002 is { GRD: 4, LVCAP: 40 }
                    && m5001 is { GRD: 5, LVCAP: 50 }
                    && m3 is { GRD: 3, LVCAP: 30 } && m3Bd == 30029999
                    && m5 is { GRD: 4, LVCAP: 40 } && m5Bd == 30029999
                    && achSorel.ERR == 0 && achCresson.ERR == 0
                    && stSorel is { GRD: 2, LVCAP: 20 }
                    && stCresson is { GRD: 2, LVCAP: 20 }
                    && ctx9.CatchAllCount == 0,
                    $"gacha=({m1002?.GRD}/{m1002?.LVCAP},{m5001?.GRD}/{m5001?.LVCAP},{m3?.GRD}/{m3?.LVCAP}/bd{m3Bd},{m5?.GRD}/{m5?.LVCAP}/bd{m5Bd}), story=({stSorel?.GRD}/{stSorel?.LVCAP},{stCresson?.GRD}/{stCresson?.LVCAP})");

                // 21E (AC-06): 7 -> 8 -> 9 -> 10* (LVCAP 80/90/100, SEL 11/12/13, -10 candies each) & reject 10 -> 11*
                var show5001 = await PostAoAsync<GrowCharaShowResponse>(http, base9, "/aoserver/nat/api/home/grow/chara/Show", sesG,
                    new GrowCharaRequest { DF = 5001 });
                var excInfo5001 = await PostAoAsync<GrowExceedInfoResponse>(http, base9, "/aoserver/nat/api/home/grow/exceed/Info", sesG,
                    new GrowCharaRequest { DF = 5001 });
                var excDf5001 = show5001.API?.INFO.EXC.DF ?? 15;
                var stG = JsonSerializer.Deserialize<PlayerGameState>(ctx9.Db.GetStateJson(accG.Id))!;
                var roronaMut = stG.Party.MMB!.First(m => m.DF == 5001);
                roronaMut.GRD = 7;
                roronaMut.LVCAP = 70;
                stG.Wealth.LIST ??= [];
                var wExc = stG.Wealth.LIST.FirstOrDefault(w => w.DF == excDf5001);
                if (wExc is null)
                {
                    stG.Wealth.LIST.Add(new WealthInfoData { DF = excDf5001, CHG = new WealthCompensationData { GVN = 30, PRC = 0 } });
                }
                else
                {
                    wExc.CHG ??= new WealthCompensationData();
                    wExc.CHG.GVN += 30;
                }
                ctx9.Db.SaveStateJson(accG.Id, JsonSerializer.Serialize(stG));
                ctx9.StateSvc.EvictPlayerState(accG.Id);
                static int WthTotal(WealthListData? w, int df)
                {
                    var entry = w?.LIST?.FirstOrDefault(x => x.DF == df);
                    return entry?.CHG is { } c ? c.GVN + c.PRC : 0;
                }
                var lb8 = await PostAoAsync<GrowExceedResultResponse>(http, base9, "/aoserver/nat/api/home/grow/exceed/Apply", sesG, new GrowCharaRequest { DF = 5001 });
                var lb9 = await PostAoAsync<GrowExceedResultResponse>(http, base9, "/aoserver/nat/api/home/grow/exceed/Apply", sesG, new GrowCharaRequest { DF = 5001 });
                var lb10 = await PostAoAsync<GrowExceedResultResponse>(http, base9, "/aoserver/nat/api/home/grow/exceed/Apply", sesG, new GrowCharaRequest { DF = 5001 });
                var lb11 = await PostAoAsync<GrowExceedResultResponse>(http, base9, "/aoserver/nat/api/home/grow/exceed/Apply", sesG, new GrowCharaRequest { DF = 5001 });

                Check("21E (AC-06) Limit Break 7->8->9->10* (LVCAP=80/90/100, SEL=11/12/13, -10 candies each) & reject 10->11*",
                    show5001.API?.LV_LIMIT.MAX_LV == 10 && excInfo5001.API?.LV_LIMIT.MAX_LV == 10
                    && lb8.ERR == 0 && lb8.API is { SUC: 1, LV_LIMIT.MAX_LV: 10 } && lb8.API.CH.STT is { GRD: 8, LVCAP: 80, SEL: 11 } && WthTotal(lb8.WTH, excDf5001) == 20
                    && lb9.ERR == 0 && lb9.API is { SUC: 1, LV_LIMIT.MAX_LV: 10 } && lb9.API.CH.STT is { GRD: 9, LVCAP: 90, SEL: 12 } && WthTotal(lb9.WTH, excDf5001) == 10
                    && lb10.ERR == 0 && lb10.API is { SUC: 1, LV_LIMIT.MAX_LV: 10 } && lb10.API.CH.STT is { GRD: 10, LVCAP: 100, SEL: 13 } && WthTotal(lb10.WTH, excDf5001) == 0
                    && lb11.ERR == 1 && (lb11.POP?.Count ?? 0) > 0 && lb11.API is null
                    && ctx9.CatchAllCount == 0,
                    $"lb8=({lb8.API?.CH.STT.GRD}/{lb8.API?.CH.STT.LVCAP}/SEL{lb8.API?.CH.STT.SEL}/w{WthTotal(lb8.WTH, excDf5001)}), lb9=({lb9.API?.CH.STT.GRD}/{lb9.API?.CH.STT.LVCAP}/SEL{lb9.API?.CH.STT.SEL}/w{WthTotal(lb9.WTH, excDf5001)}), lb10=({lb10.API?.CH.STT.GRD}/{lb10.API?.CH.STT.LVCAP}/SEL{lb10.API?.CH.STT.SEL}/w{WthTotal(lb10.WTH, excDf5001)}), lb11Err={lb11.ERR}, pop='{lb11.POP?.FirstOrDefault()?.MSG}'");
            }
            finally
            {
                await app9.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // 21F (AC-07): Legacy save migration "chara_lvcap_sync_v1" (raise only, never lower, never touch LV/EXP, idempotent reload #2)
            var migDb = Path.Combine(tempRoot, "wave4_mig.db");
            long migPlayerId;
            SessionData sesMig;
            int minExp70;
            {
                var (appM0, ctxM0, baseM0, _) = await StartTestServerAsync(migDb);
                var cfgM0 = ctxM0.ConfigStore.Current;
                try
                {
                    var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                    var crM = await PostAoAsync<TitleUserCreateResponse>(http, baseM0, "/aoserver/nat/api/title/user/Create", anon,
                        new CreateUserRequest { GUID = "wave4-mig-guid", PLAT = 2, CV = 31503 });
                    migPlayerId = crM.API!.USER.ID;
                    sesMig = new SessionData { ID = (int)migPlayerId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(http, baseM0, "/aoserver/nat/api/home/Enter", sesMig);
                }
                finally
                {
                    await appM0.StopAsync();
                    SqliteConnection.ClearAllPools();
                }

                var dbM = new PlayerDatabase(migDb);
                var stM = JsonSerializer.Deserialize<PlayerGameState>(dbM.GetStateJson(migPlayerId))!;
                stM.AppliedMigrations.Remove("chara_lvcap_sync_v1");
                var expLv = stM.Party.MMB![0].EXP_LV;
                minExp70 = StarterStateBuilder.GetExpBounds(expLv, 70, cfgM0).Min;
                stM.Party.MMB.Add(new PartyMemberData { DF = 1002, GEN = 2, NA = "1002", ICON = "./chara.png", CTG = 2, LV = 1, EXP = 0, GRD = 4, LVCAP = 20, EQU = new() { AC = [] }, CD_EQU = new() { AC = [] }, CD_V = new int[9], EXP_LV = expLv, ROLE = new() });
                stM.Party.MMB.Add(new PartyMemberData { DF = 5001, GEN = 2, NA = "5001", ICON = "./chara.png", CTG = 2, LV = 1, EXP = 0, GRD = 5, LVCAP = 20, EQU = new() { AC = [] }, CD_EQU = new() { AC = [] }, CD_V = new int[9], EXP_LV = expLv, ROLE = new() });
                stM.Party.MMB.Add(new PartyMemberData { DF = 3, GEN = 2, NA = "3", ICON = "./chara.png", CTG = 2, LV = 1, EXP = 0, GRD = 2, LVCAP = 30, EQU = new() { AC = [] }, CD_EQU = new() { AC = [] }, CD_V = new int[9], EXP_LV = expLv, ROLE = new() });
                stM.Party.MMB.Add(new PartyMemberData { DF = 5012, GEN = 2, NA = "5012", ICON = "./chara.png", CTG = 2, LV = 70, EXP = minExp70, GRD = 7, LVCAP = 70, EQU = new() { AC = [] }, CD_EQU = new() { AC = [] }, CD_V = new int[9], EXP_LV = expLv, ROLE = new() });
                dbM.SaveStateJson(migPlayerId, JsonSerializer.Serialize(stM));
                SqliteConnection.ClearAllPools();
            }

            PartyMemberData? c1002R1 = null, c5001R1 = null, c3R1 = null, c5012R1 = null;
            bool migTokenR1 = false;
            var (appM1, ctxM1, baseM1, _) = await StartTestServerAsync(migDb, deleteExisting: false);
            try
            {
                var h1 = await PostAoAsync<HomeEnterResponse>(http, baseM1, "/aoserver/nat/api/home/Enter", sesMig);
                c1002R1 = h1.PTY?.MMB?.FirstOrDefault(m => m.DF == 1002);
                c5001R1 = h1.PTY?.MMB?.FirstOrDefault(m => m.DF == 5001);
                c3R1 = h1.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
                c5012R1 = h1.PTY?.MMB?.FirstOrDefault(m => m.DF == 5012);
                var accM1 = ctxM1.Db.GetOrCreateByGuid("wave4-mig-guid", "W4M", 2);
                migTokenR1 = ctxM1.StateSvc.Store.ExecuteLocked(accM1, s => s.AppliedMigrations.Contains("chara_lvcap_sync_v1"));
            }
            finally
            {
                await appM1.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            var (appM2, ctxM2, baseM2, _) = await StartTestServerAsync(migDb, deleteExisting: false);
            try
            {
                var h2 = await PostAoAsync<HomeEnterResponse>(http, baseM2, "/aoserver/nat/api/home/Enter", sesMig);
                var c1002R2 = h2.PTY?.MMB?.FirstOrDefault(m => m.DF == 1002);
                var c5001R2 = h2.PTY?.MMB?.FirstOrDefault(m => m.DF == 5001);
                var c3R2 = h2.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
                var c5012R2 = h2.PTY?.MMB?.FirstOrDefault(m => m.DF == 5012);
                var accM2 = ctxM2.Db.GetOrCreateByGuid("wave4-mig-guid", "W4M", 2);
                var migTokenR2 = ctxM2.StateSvc.Store.ExecuteLocked(accM2, s => s.AppliedMigrations.Contains("chara_lvcap_sync_v1"));
                Check("21F (AC-07) Legacy migration chara_lvcap_sync_v1 raises 4*/5* 20->40/50, keeps 2*/30 & Lv70/EXP=minExp(70)/70, idempotent reload #2",
                    migTokenR1 && migTokenR2
                    && c1002R1?.LVCAP == 40 && c1002R2?.LVCAP == 40
                    && c5001R1?.LVCAP == 50 && c5001R2?.LVCAP == 50
                    && c3R1?.LVCAP == 30 && c3R2?.LVCAP == 30
                    && c5012R1 is { GRD: 7, LV: 70, LVCAP: 70 } && c5012R1.EXP == minExp70
                    && c5012R2 is { GRD: 7, LV: 70, LVCAP: 70 } && c5012R2.EXP == minExp70,
                    $"tok=({migTokenR1},{migTokenR2}), 1002={c1002R1?.LVCAP}/{c1002R2?.LVCAP}, 5001={c5001R1?.LVCAP}/{c5001R2?.LVCAP}, 3={c3R1?.LVCAP}/{c3R2?.LVCAP}, 5012=({c5012R2?.LV},{c5012R2?.EXP}/{minExp70},{c5012R2?.LVCAP})");
            }
            finally
            {
                await appM2.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            // 21G (AC-09): AdbActivityParser unit edge-case matrix (Android 7-14)
            const string pkg = "jp.nhnpa.SJAO";
            var cases = new (string Name, string? Dump, bool ExpectLive)[]
            {
                ("null", null, false),
                ("empty", "", false),
                ("headless_cch_empty", "ACTIVITY MANAGER ACTIVITIES (dumpsys activity activities)\nDisplay #0 (activities from top to bottom):\n  * Task{123 #1 type=home}\n    * Hist  #0: ActivityRecord{aaa u0 com.android.launcher3/.Launcher t1}\n", false),
                ("android7_10_hist", "ACTIVITY MANAGER ACTIVITIES\n  Stack #1:\n    TaskRecord{abc #42}\n      * Hist #0: ActivityRecord{111 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t42}\n", true),
                ("android11_14_double_space_hist", "Display #0\n  * Task{def #99 type=standard}\n    * Hist  #0: ActivityRecord{222 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t99}\n      state=STOPPED\n", true),
                ("mResumedActivity_live", "  mResumedActivity: ActivityRecord{333 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12}\n", true),
                ("topResumedActivity_live", "  topResumedActivity=ActivityRecord{444 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12}\n", true),
                ("finishing_f_brace", "  * Hist  #0: ActivityRecord{555 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12 f}\n", false),
                ("finishing_f_double_brace", "  * Hist  #0: ActivityRecord{666 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12 f}}\n", false),
                ("hist_detail_finishing_true", "  * Hist  #0: ActivityRecord{777 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12}\n    finishing=true\n", false),
                ("hist_detail_state_destroyed", "  * Hist  #0: ActivityRecord{888 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12}\n    state=DESTROYED\n", false),
                ("sibling_hist_dead_target_alive", "  * Hist  #0: ActivityRecord{999 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12}\n    state=STOPPED\n  * Hist  #1: ActivityRecord{000 u0 com.other/.Act t13}\n    finishing=true\n", true),
                ("lastPaused_only", "  mLastPausedActivity: ActivityRecord{123 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12}\n", false),
                ("prefix_collision", "  * Hist  #0: ActivityRecord{123 u0 jp.nhnpa.SJAO2/com.unity3d.player.UnityPlayerActivity t12}\n", false),
                ("suffix_collision", "  * Hist  #0: ActivityRecord{123 u0 com.foo.jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12}\n", false),
                ("finishing_section_only", "  FinishingActivities:\n    ActivityRecord{123 u0 jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12}\n", false),
                ("brace_start_pkg", "  ResumedActivity: ActivityRecord{jp.nhnpa.SJAO/com.unity3d.player.UnityPlayerActivity t12}\n", true),
            };
            var failedCases = cases
                .Where(c => AdbActivityParser.HasLiveActivityInDumpsys(c.Dump, pkg) != c.ExpectLive)
                .Select(c => c.Name)
                .ToList();
            var validOk = AdbActivityParser.LooksLikeValidActivitiesDump("ACTIVITY MANAGER ACTIVITIES")
                && AdbActivityParser.LooksLikeValidActivitiesDump("  topResumedActivity=ActivityRecord{a}")
                && AdbActivityParser.LooksLikeValidActivitiesDump("Display #0")
                && !AdbActivityParser.LooksLikeValidActivitiesDump(null)
                && !AdbActivityParser.LooksLikeValidActivitiesDump("")
                && !AdbActivityParser.LooksLikeValidActivitiesDump("error: device offline");

            Check("21G (AC-09) AdbActivityParser Android 7-14 live/dead/boundary/validity matrix",
                failedCases.Count == 0 && validOk,
                $"cases={cases.Length}, failed=[{string.Join(",", failedCases)}], validOk={validOk}");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
            }
            catch (IOException) { }
        }
    }
}
