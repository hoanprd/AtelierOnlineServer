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
            var probeStore = new AOOfflineServer.Assets.AoAssetStore(cacheDir: Path.Combine(Path.GetTempPath(), "ao_empty_cache"), customBundlesDir: customBundlesRoot);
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


}
