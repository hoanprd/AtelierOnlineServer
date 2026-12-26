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
        st3.ContainerExpandCount = ctx2.ConfigStore.Current.Global.ContainerExpandMaxCount; // simulate max reached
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

}
