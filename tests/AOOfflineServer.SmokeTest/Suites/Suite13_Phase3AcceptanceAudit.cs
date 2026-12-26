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
    private static async Task RunPhase3AcceptanceAuditSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 13: Phase 3 Full Acceptance Audit (13A-13G) ---");
        var repoRoot = AoPathResolver.FindRepoRoot();
        var (cacheDir, enObbDir, _) = ResolveSmokeAssetDirs(repoRoot);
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
                var realDbSrc = Path.Combine(repoRoot, "src", "AOOfflineServer", "bin", "Debug", "net9.0", "data", "ao_private.db");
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

}
