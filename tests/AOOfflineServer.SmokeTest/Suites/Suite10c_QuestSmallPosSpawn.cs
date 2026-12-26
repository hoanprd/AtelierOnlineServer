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


}
