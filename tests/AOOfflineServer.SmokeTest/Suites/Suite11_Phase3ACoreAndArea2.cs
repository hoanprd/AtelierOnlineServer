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


}
