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
            var activeEvSet = new HashSet<int> { 14, 32, 63 };
            var mqCatalog = ctx.StateSvc.Master.GetMasterQuestCatalog();
            var onlyActiveEvQuests = evGroup4Dfs.Count >= 3
                && evGroup4Dfs.All(df => mqCatalog.QuestsByDf.TryGetValue(df, out var mq) && activeEvSet.Contains(mq.Event));
            var hasEv14Start = qList.Any(q => q.DF == 800014001 && q.STT == (int)AoQuestState.Orderable);
            var hasEv14Locked002 = qList.Any(q => q.DF == 800014002 && q.STT == (int)AoQuestState.Orderable);
            var hasEv32Start = qList.Any(q => q.DF == 800032001 && q.STT == (int)AoQuestState.Orderable);
            var hasEv32Locked002 = qList.Any(q => q.DF == 800032002 && q.STT == (int)AoQuestState.Orderable);
            var hasEv63Start = qList.Any(q => q.DF == 800063001 && q.STT == (int)AoQuestState.Orderable);
            var hasEv63Locked002 = qList.Any(q => q.DF == 800063002 && q.STT == (int)AoQuestState.Orderable);
            var expectedBannerSuffixes = new[] { "/banners/jp_banner_ev_14.png", "/banners/jp_banner_ev_32.png", "/banners/jp_banner_ev_63.png" };
            var expectedEventIds = new[] { 14, 32, 63 };
            var homeBnrOk = (postCh1Home.API?.BNRS?.Count ?? 0) == 3
                && Enumerable.Range(0, 3).All(i =>
                    postCh1Home.API!.BNRS![i].IMG.EndsWith(expectedBannerSuffixes[i])
                    && !postCh1Home.API!.BNRS![i].IMG.Contains('?'));
            var bnrCat3 = await PostAoAsync<BannerInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/banner/Info", ses, new BannerInfoRequest { category = (int)AoBannerCategory.EventList });
            var cat3List = bnrCat3.API?.bannerList ?? [];
            var hasActiveBanners = cat3List.Count == 3
                && Enumerable.Range(0, 3).All(i =>
                    cat3List[i].ATTRS is { Length: > 0 } attrs && attrs[0].TYPE == 1 && attrs[0].ID == expectedEventIds[i]
                    && cat3List[i].IMG.EndsWith(expectedBannerSuffixes[i])
                    && !cat3List[i].IMG.Contains('?'));
            var jpPrefixedResp = await http.GetAsync($"{baseUrl}/banners/jp_banner_ev_14.png");
            var jpPrefixedBytes = await jpPrefixedResp.Content.ReadAsByteArrayAsync();
            var jp32Resp = await http.GetAsync($"{baseUrl}/banners/jp_banner_ev_32.png");
            var jp32Bytes = await jp32Resp.Content.ReadAsByteArrayAsync();
            var jp63Resp = await http.GetAsync($"{baseUrl}/banners/jp_banner_ev_63.png");
            var jp63Bytes = await jp63Resp.Content.ReadAsByteArrayAsync();
            var pngResp = await http.GetAsync($"{baseUrl}/banners/banner_ev_14.png");
            var pngBytes = await pngResp.Content.ReadAsByteArrayAsync();
            var travResp = await http.GetAsync($"{baseUrl}/banners/..%2Fappsettings.json");
            Check("15A-2 Post-Ch.1 default-active keeps ONLY EV=14/32/63 (Home BNRS=3, cat=3=3, GROUP=4 starters 800014001/800032001/800063001, queryless JP PNGs + compat 200, traversal 404)",
                onlyActiveEvQuests
                && hasEv14Start && !hasEv14Locked002
                && hasEv32Start && !hasEv32Locked002
                && hasEv63Start && !hasEv63Locked002
                && homeBnrOk && hasActiveBanners
                && jpPrefixedResp.StatusCode == System.Net.HttpStatusCode.OK && jpPrefixedBytes.Length > 1000
                && jpPrefixedResp.Content.Headers.ContentType?.MediaType == "image/png"
                && jp32Resp.StatusCode == System.Net.HttpStatusCode.OK && jp32Bytes.Length > 1000
                && jp32Resp.Content.Headers.ContentType?.MediaType == "image/png"
                && jp63Resp.StatusCode == System.Net.HttpStatusCode.OK && jp63Bytes.Length > 1000
                && jp63Resp.Content.Headers.ContentType?.MediaType == "image/png"
                && pngResp.StatusCode == System.Net.HttpStatusCode.OK && pngBytes.Length > 1000
                && pngResp.Content.Headers.ContentType?.MediaType == "image/png"
                && travResp.StatusCode == System.Net.HttpStatusCode.NotFound,
                $"evQs=[{string.Join(",", evGroup4Dfs)}], ev14={hasEv14Start}/{!hasEv14Locked002}, ev32={hasEv32Start}/{!hasEv32Locked002}, ev63={hasEv63Start}/{!hasEv63Locked002}, bnrs={postCh1Home.API?.BNRS?.Count}, cat3={cat3List.Count}, jpPngs=({jpPrefixedBytes.Length}B,{jp32Bytes.Length}B,{jp63Bytes.Length}B), compat={pngBytes.Length}B, trav={travResp.StatusCode}");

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
                    var keptEv32 = legQList.Any(q => q.DF == 800032001 && q.STT == (int)AoQuestState.Orderable);
                    var keptEv63 = legQList.Any(q => q.DF == 800063001 && q.STT == (int)AoQuestState.Orderable);
                    Check("15A-2b Legacy save auto-prunes disabled Area 90 & inactive event quests while preserving EV=14/32/63",
                        prunedArea90 && prunedDisabledQs && keptEv14 && keptEv32 && keptEv63 && legCtx2.CatchAllCount == 0,
                        $"reg=[{string.Join(",", legRegDfs)}], pruned90={prunedArea90}, prunedQs={prunedDisabledQs}, kept14/32/63={keptEv14}/{keptEv32}/{keptEv63}, catchAll={legCtx2.CatchAllCount}");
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

            // --- 15C: Treasure Events (default 12 permanent routes incl. 401..403; toggle EV=68/48 ON restores 1001..1012; reset back to 12) ---
            var thDef = ctx.StateSvc.BuildHuntSummary(acc).SUMMARY;
            var hasOnlyPermDef = thDef.Count == 12 && thDef.Any(h => h.HUNTID == 101) && thDef.Any(h => h.HUNTID == 401) && thDef.Any(h => h.HUNTID == 403) && !thDef.Any(h => h.HUNTID == 1001) && !thDef.Any(h => h.HUNTID == 1011);
            await http.PostAsync($"{baseUrl}/admin/events/toggle", new StringContent("{\"eventId\":68,\"enabled\":true,\"persistCsv\":false}", Encoding.UTF8, "application/json"));
            var th68On = ctx.StateSvc.BuildHuntSummary(acc).SUMMARY;
            var hasHs1001 = th68On.Count == 22 && th68On.Any(h => h.HUNTID == 1001) && th68On.Any(h => h.HUNTID == 1010);
            await http.PostAsync($"{baseUrl}/admin/events/toggle", new StringContent("{\"eventId\":48,\"enabled\":true,\"persistCsv\":false}", Encoding.UTF8, "application/json"));
            var th48On = ctx.StateSvc.BuildHuntSummary(acc).SUMMARY;
            var hasEv48On = th48On.Any(h => h.HUNTID == 1011) && th48On.Any(h => h.HUNTID == 1012);
            await http.PostAsync($"{baseUrl}/admin/events/reset-overrides", new StringContent("{}", Encoding.UTF8, "application/json"));
            var thRestored = ctx.StateSvc.BuildHuntSummary(acc).SUMMARY;
            var restoredPermOnly = thRestored.Count == 12 && thRestored.Any(h => h.HUNTID == 101) && thRestored.Any(h => h.HUNTID == 401) && thRestored.Any(h => h.HUNTID == 403) && !thRestored.Any(h => h.HUNTID == 1001);
            Check("15C Treasure Events (default 12 permanent incl. 401..403; toggle EV=68/48 ON restores 1001..1012; reset returns to 12)",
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

}
