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
            await PostAoAsync<QuestStartResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 200002013 });
            await PostAoAsync<ShopBuyResponse>(http, baseUrlA, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 102, SELLID = 102 });
            await PostAoAsync<QuestStartResponse>(http, baseUrlA, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 200002014 });
            await PostAoAsync<AlchemyAlterResponse>(http, baseUrlA, "/aoserver/nat/api/home/alchemy/Alter", ses, new AlchemyAlterRequest { DF = 40030012 });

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
            StarterStateBuilder.SyncLevelFromExp(m, ctxA.ConfigStore.Current);
        }
        // Seed 5 idle companions outside Battle Party (FRM = [1, 3]) for Treasure Hunt AC-01..AC-02
        st.Party.MMB ??= [];
        var heroExpLv5b = st.Party.MMB.First(m => m.DF == 1).EXP_LV;
        foreach (var extraDf in new[] { 4, 5, 6, 7, 3012 })
        {
            if (st.Party.MMB.Any(m => m.DF == extraDf)) continue;
            var cm = new PartyMemberData
            {
                DF = extraDf,
                NA = $"Idle{extraDf}",
                ICON = "./chara.png",
                GEN = 2,
                LV = 1,
                EXP = 950,
                LVCAP = 20,
                GRD = 2,
                ROLE = new MemberRoleData(),
                CD_V = new int[9],
                MK = new AppearanceInfoData { NAME = $"Idle{extraDf}", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 },
                EQU = new EquipDataModel { AC = [] },
                CD_EQU = new EquipDataModel { AC = [] },
                EXP_LV = heroExpLv5b,
                BAL = []
            };
            StarterStateBuilder.SyncLevelFromExp(cm, ctxA.ConfigStore.Current);
            st.Party.MMB.Add(cm);
        }
        st.Party.FRM ??= [];
        if (st.Party.MMB.Any(m => m.DF == 3) && !st.Party.FRM.Any(f => f.DF == 3))
        {
            var nextNo = st.Party.FRM.Count > 0 ? st.Party.FRM.Max(f => f.NO) + 1 : 2;
            st.Party.FRM.Add(new FormationInfoData { NO = nextNo, DF = 3, IA = 1 });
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

            var todayRules = ctxB.ConfigStore.Current.DailyMissionCatalog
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
            var hChoose1 = await PostAoAsync<HuntMemberChooseResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/member/Choose", ses,
                new HuntMemberChooseRequest { HUNTID = 101, HFM = hRec1.API!.HUNT.HFM });

            var ticketsBeforeStart = ticketAfterRecv;
            var hStartImm = await PostAoAsync<HuntStartResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Start", ses,
                new HuntStartRequest { HUNTID = 101, FID = 1, RTN = 1, WTHDF = 55 });
            var ticketsAfterStart = (hStartImm.WTH?.LIST?.FirstOrDefault(w => w.DF == 55)?.CHG.GVN ?? 0)
                + (hStartImm.WTH?.LIST?.FirstOrDefault(w => w.DF == 55)?.CHG.PRC ?? 0);

            var coleBeforeSkip = (hStartImm.WTH?.LIST?.FirstOrDefault(w => w.DF == 1)?.CHG.GVN ?? 0)
                + (hStartImm.WTH?.LIST?.FirstOrDefault(w => w.DF == 1)?.CHG.PRC ?? 0);
            var hRecCole = await PostAoAsync<HuntRecommendResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Recommend", ses,
                new HuntRecommendRequest { HUNTID = 101, HFM = new HuntFormData { FID = 1 } });
            var expectedColeSkipCost = (int)Math.Ceiling(hRecCole.API!.HUNT.LEFTTM / 600.0);
            var hStartCole = await PostAoAsync<HuntStartResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Start", ses,
                new HuntStartRequest { HUNTID = 101, FID = 1, RTN = 1, WTHDF = 1 });
            var coleAfterSkip = (hStartCole.WTH?.LIST?.FirstOrDefault(w => w.DF == 1)?.CHG.GVN ?? 0)
                + (hStartCole.WTH?.LIST?.FirstOrDefault(w => w.DF == 1)?.CHG.PRC ?? 0);

            static bool SameFormationPairs(IReadOnlyList<FormationInfoData>? a, IReadOnlyList<FormationInfoData>? b) =>
                a is not null && b is not null
                && a.Select(f => (f.NO, f.DF)).SequenceEqual(b.Select(f => (f.NO, f.DF)));

            static int WealthTotal(WealthListData? w, int df) =>
                (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG.GVN ?? 0)
                + (w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG.PRC ?? 0);

            var hImmFrmOk = hStartImm.API?.HUNT?.HFM?.FID == 1
                && SameFormationPairs(hStartImm.API.HUNT.HFM.FRM, hRec1.API!.HUNT.HFM.FRM)
                && hStartImm.API.HUNT.HFM.FRM.Select(f => f.NO).SequenceEqual(hStartImm.API.RSLT!.PT.Select(p => p.NO));
            var hColeFrmOk = hStartCole.API?.HUNT?.HFM?.FID == 1
                && SameFormationPairs(hStartCole.API.HUNT.HFM.FRM, hRecCole.API.HUNT.HFM.FRM)
                && hStartCole.API.HUNT.HFM.FRM.Select(f => f.NO).SequenceEqual(hStartCole.API.RSLT!.PT.Select(p => p.NO));

            // Repeat-Instant 2-loop simulation (client TreasureResult.RetryStart uses previous API.HUNT.HFM)
            _ = await PostAoAsync<HuntSummaryResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Summary", ses);
            _ = await PostAoAsync<HuntMemberChooseResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/member/Choose", ses,
                new HuntMemberChooseRequest { HUNTID = 101, HFM = hStartCole.API!.HUNT.HFM });
            var hRepeatStart1 = await PostAoAsync<HuntStartResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Start", ses,
                new HuntStartRequest { HUNTID = 101, FID = 1, RTN = 1, WTHDF = 1 });
            var coleAfterRepeat1 = WealthTotal(hRepeatStart1.WTH, 1);

            _ = await PostAoAsync<HuntSummaryResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Summary", ses);
            _ = await PostAoAsync<HuntMemberChooseResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/member/Choose", ses,
                new HuntMemberChooseRequest { HUNTID = 101, HFM = hRepeatStart1.API!.HUNT.HFM });
            var hRepeatStart2 = await PostAoAsync<HuntStartResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Start", ses,
                new HuntStartRequest { HUNTID = 101, FID = 1, RTN = 1, WTHDF = 1 });
            var coleAfterRepeat2 = WealthTotal(hRepeatStart2.WTH, 1);

            var hStatusAfterRepeat = await PostAoAsync<HuntStatusResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Status", ses);
            var slot1AfterRepeat = hStatusAfterRepeat.API?.STS.FirstOrDefault(sl => sl.HFM.FID == 1);

            // Repeat-Normal after Repeat-Instant
            _ = await PostAoAsync<HuntSummaryResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Summary", ses);
            _ = await PostAoAsync<HuntMemberChooseResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/member/Choose", ses,
                new HuntMemberChooseRequest { HUNTID = 101, HFM = hRepeatStart2.API!.HUNT.HFM });
            var hRepeatNormalStart = await PostAoAsync<HuntStartResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Start", ses,
                new HuntStartRequest { HUNTID = 101, FID = 1, RTN = 0, WTHDF = 0 });
            var hRepeatNormalRetire = await PostAoAsync<HuntResultResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Result", ses,
                new HuntResultRequest { FID = 1, RTN = 2, WTHDF = 0 });
            var hStatusAfterRepeatNormal = await PostAoAsync<HuntStatusResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Status", ses);
            var slot1AfterNormal = hStatusAfterRepeatNormal.API?.STS.FirstOrDefault(sl => sl.HFM.FID == 1);

            await PostAoAsync<HuntRecommendResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Recommend", ses,
                new HuntRecommendRequest { HUNTID = 101, HFM = new HuntFormData { FID = 2 } });
            var hStartWait = await PostAoAsync<HuntStartResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Start", ses,
                new HuntStartRequest { HUNTID = 101, FID = 2, RTN = 0, WTHDF = 0 });
            var hStatusRunning = await PostAoAsync<HuntStatusResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Status", ses);
            var hRetire = await PostAoAsync<HuntResultResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Result", ses,
                new HuntResultRequest { FID = 2, RTN = 2, WTHDF = 0 });
            var hStatusFinal = await PostAoAsync<HuntStatusResponse>(http, baseUrlB, "/aoserver/nat/api/com/hunt/Status", ses);

            var sumList = hSummary.API?.SUMMARY ?? [];
            var sumIds = sumList.Select(h => h.HUNTID).ToHashSet();
            var catalogEnabledOk = ctxB.ConfigStore.Current.TreasureHuntCatalog
                .Where(r => r.Enabled)
                .All(r => r.DurationSec < 86400 && r.TreasurePool.Length >= 1);
            var sumLeftTmOk = sumList.Count == 12
                && catalogEnabledOk
                && sumList.All(h => h.STS == 0 && h.TM > 0 && h.LEFTTM == h.TM && h.HRT.All(rt => rt.RATE == 0))
                && sumList.FirstOrDefault(h => h.HUNTID == 101) is { TM: 600, LEFTTM: 600 }
                && sumList.FirstOrDefault(h => h.HUNTID == 201) is { TM: 1800, LEFTTM: 1800 }
                && sumList.FirstOrDefault(h => h.HUNTID == 301) is { TM: 18000, LEFTTM: 18000 }
                && new[] { 401, 402, 403 }.All(id =>
                    sumList.FirstOrDefault(h => h.HUNTID == id) is { TM: 28800, LEFTTM: 28800 } r4
                    && r4.DEPWTH is { DF: 2, CNT: 1800 }
                    && r4.INSWTH.Any(x => x.DF == 1 && x.CNT == 600)
                    && r4.INSWTH.Any(x => x.DF == 55 && x.CNT == 28800)
                    && (int)Math.Ceiling(r4.LEFTTM / 600.0) == 48);
            var r203 = sumList.FirstOrDefault(h => h.HUNTID == 203);
            var r301 = sumList.FirstOrDefault(h => h.HUNTID == 301);
            var r401 = sumList.FirstOrDefault(h => h.HUNTID == 401);
            var trsTraitPreviewOk = (r203?.RWD.TRS.Count(x => x.DF == 10950010) ?? 0) == 5
                && (r301?.RWD.TRS.Count(x => x.DF == 10950010) ?? 0) == 5
                && (r401?.RWD.TRS.Count(x => x.DF == 10950010) ?? 0) == 4;
            var battleDfs = (hStatus0.PTY?.FRM ?? []).Where(f => f.DF > 0).Select(f => f.DF).ToHashSet();
            var rec1ExcludesHeroAndBattle = battleDfs.Contains(1)
                && battleDfs.Contains(3)
                && (hRec1.API?.HUNT.HFM.FRM ?? []).All(f => f.DF != 1 && !battleDfs.Contains(f.DF));
            var fid2Members = hStartWait.API?.HUNT.HFM.FRM.Select(f => f.DF).ToHashSet() ?? [];
            var roleSyncOk = hStatus0.PTY is not null
                && battleDfs.All(df => (hStatus0.PTY.MMB ?? []).FirstOrDefault(m => m.DF == df)?.ROLE is { ROLETYPE: 1, FID: 0, ROLETM: "" })
                && hStartImm.PTY is not null
                && (hStartImm.PTY.MMB ?? []).Where(m => !battleDfs.Contains(m.DF)).All(m => m.ROLE is { ROLETYPE: 0, FID: 0, ROLETM: "" })
                && hStartWait.PTY is not null
                && battleDfs.All(df => (hStartWait.PTY.MMB ?? []).FirstOrDefault(m => m.DF == df)?.ROLE is { ROLETYPE: 1, FID: 0, ROLETM: "" })
                && fid2Members.Count > 0
                && fid2Members.All(df => (hStartWait.PTY.MMB ?? []).FirstOrDefault(m => m.DF == df)?.ROLE is { ROLETYPE: 2, FID: 2 } rl && !string.IsNullOrEmpty(rl.ROLETM))
                && hRetire.PTY is not null
                && fid2Members.All(df => (hRetire.PTY.MMB ?? []).FirstOrDefault(m => m.DF == df)?.ROLE is { ROLETYPE: 0, FID: 0, ROLETM: "" });
            var coleSkipOk = hRecCole.ERR == 0
                && hRecCole.API.HUNT is { TM: 600, LEFTTM: 600 }
                && expectedColeSkipCost == 1
                && hStartCole.ERR == 0
                && hStartCole.API?.HUNT is { STS: 0, TM: 600, LEFTTM: 600 }
                && hColeFrmOk
                && coleBeforeSkip - coleAfterSkip == expectedColeSkipCost;
            var repeatLoopOk = hRepeatStart1.ERR == 0
                && hRepeatStart1.API?.HUNT is { STS: 0, TM: 600, LEFTTM: 600 }
                && hRepeatStart1.API.HUNT.HFM.FID == 1
                && hRepeatStart1.API.HUNT.HFM.FRM.Count > 0
                && SameFormationPairs(hRepeatStart1.API.HUNT.HFM.FRM, hRecCole.API.HUNT.HFM.FRM)
                && hRepeatStart1.API.HUNT.HFM.FRM.Select(f => f.NO).SequenceEqual(hRepeatStart1.API.RSLT!.PT.Select(p => p.NO))
                && hRepeatStart1.API.RSLT.RWD.ITM.Count > 0
                && coleAfterSkip - coleAfterRepeat1 == expectedColeSkipCost
                && hRepeatStart2.ERR == 0
                && hRepeatStart2.API?.HUNT is { STS: 0, TM: 600, LEFTTM: 600 }
                && hRepeatStart2.API.HUNT.HFM.FID == 1
                && hRepeatStart2.API.HUNT.HFM.FRM.Count > 0
                && SameFormationPairs(hRepeatStart2.API.HUNT.HFM.FRM, hRecCole.API.HUNT.HFM.FRM)
                && hRepeatStart2.API.HUNT.HFM.FRM.Select(f => f.NO).SequenceEqual(hRepeatStart2.API.RSLT!.PT.Select(p => p.NO))
                && hRepeatStart2.API.RSLT.RWD.ITM.Count > 0
                && coleAfterRepeat1 - coleAfterRepeat2 == expectedColeSkipCost
                && slot1AfterRepeat is { STS: 0 } && slot1AfterRepeat.HFM.FRM.Count == 0
                && hRepeatNormalStart.ERR == 0
                && hRepeatNormalStart.API?.HUNT is { STS: 1 } && hRepeatNormalStart.API.RSLT is null
                && SameFormationPairs(hRepeatNormalStart.API.HUNT.HFM.FRM, hRecCole.API.HUNT.HFM.FRM)
                && hRepeatNormalRetire.ERR == 0
                && slot1AfterNormal is { STS: 0 } && slot1AfterNormal.HFM.FRM.Count == 0;
            Check("5C Treasure Hunt 6 APIs (12 routes 101..303+401..403, Idle HRT=0, A2 Trait Preview, Exclude Hero/Battle, PTY Role Sync, Cole-skip, Repeat-Instant/Normal)",
                hStatus0.ERR == 0 && (hStatus0.API?.STS.Count ?? 0) == 3
                && hStatus0.API!.STS.All(sl => sl.HFM is not null && sl.STS == 0 && sl.TM == 0 && sl.LEFTTM == 0 && sl.HRT.All(rt => rt.RATE == 0))
                && sumLeftTmOk
                && trsTraitPreviewOk
                && rec1ExcludesHeroAndBattle
                && roleSyncOk
                && sumIds.Contains(101) && sumIds.Contains(303) && sumIds.Contains(401) && sumIds.Contains(403) && !sumIds.Contains(1001) && !sumIds.Contains(1011)
                && (hRec1.API?.HUNT.HFM.FRM.Count ?? 0) is >= 2 and <= 5
                && hRec1.API!.HUNT is { TM: 600, LEFTTM: 600 }
                && (hChoose1.API?.HUNT.JCND.Any(c => c.ESS == 1 && c.ACVBNS == 1) ?? false)
                && hChoose1.API?.HUNT is { TM: 600, LEFTTM: 600 }
                && hChoose1.API?.HUNT.HRT.Sum(x => x.RATE) == 10000
                && hStartImm.ERR == 0 && hStartImm.API?.RSLT is { SCS: >= 1 and <= 3 }
                && hStartImm.API?.HUNT is { STS: 0, TM: 600, LEFTTM: 600 }
                && hImmFrmOk
                && (hStartImm.API.RSLT.RWD.ITM.Count > 0) && (hStartImm.API.RSLT.PT.Count == hRec1.API!.HUNT.HFM.FRM.Count)
                && ticketsAfterStart == ticketsBeforeStart - 1
                && coleSkipOk
                && repeatLoopOk
                && hStartWait.ERR == 0 && hStartWait.API?.HUNT.STS == 1 && hStartWait.API.HUNT.LEFTTM > 0 && !string.IsNullOrEmpty(hStartWait.API.HUNT.CMPDT)
                && hStatusRunning.API?.STS.FirstOrDefault(sl => sl.HFM.FID == 2)?.STS == 1
                && hRetire.ERR == 0
                && hStatusFinal.API?.STS.FirstOrDefault(sl => sl.HFM.FID == 2)?.STS == 0
                && ctxB.CatchAllCount == 0,
                $"routes={sumList.Count}, sumLeftTmOk={sumLeftTmOk}, trsPrev={trsTraitPreviewOk}, frm=[{string.Join(",", battleDfs.OrderBy(x => x))}], exclOk={rec1ExcludesHeroAndBattle}, roleSync={roleSyncOk}, rec={hRec1.API?.HUNT.HFM.FRM.Count}, scs={hStartImm.API?.RSLT?.SCS}, pt={hStartImm.API?.RSLT?.PT.Count}, immFrmOk={hImmFrmOk}, t55={ticketsBeforeStart}->{ticketsAfterStart}, cole={coleBeforeSkip}->{coleAfterSkip}->{coleAfterRepeat1}->{coleAfterRepeat2}(exp-{expectedColeSkipCost}), repeatOk={repeatLoopOk}, slot1Clr={slot1AfterRepeat?.HFM.FRM.Count}/{slot1AfterNormal?.HFM.FRM.Count}, catchAll={ctxB.CatchAllCount}");
        }
        finally
        {
            await appB.StopAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(p5Db)) File.Delete(p5Db);
        }
    }

}
