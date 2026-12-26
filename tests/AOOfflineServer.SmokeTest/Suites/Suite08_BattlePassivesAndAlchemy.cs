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

        var expTable = StarterStateBuilder.BuildExpTable(100, ctx1.ConfigStore.Current);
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
            TRT = 103901, EC = 1, PLC = 3, QTEXP = PlayerStateService.ComputeQualityExp(50, ctx1.ConfigStore.Current)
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

        st.Inventory.RCK.Add(new InventoryInfoData { ID = noTrtMatId, DF = 10710001, CATEG = 11, QTY = 40, QTYLM = 100, QUA = 1, TRT = 0, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(40, ctx1.ConfigStore.Current) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = qtyUpMatId, DF = 10710001, CATEG = 11, QTY = 40, QTYLM = 100, QUA = 1, TRT = 100105, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(40, ctx1.ConfigStore.Current) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = atkMatAId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101602, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50, ctx1.ConfigStore.Current) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = atkMatBId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101602, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50, ctx1.ConfigStore.Current) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = defMatId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101802, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50, ctx1.ConfigStore.Current) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = skillFreeId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 102103, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50, ctx1.ConfigStore.Current) });
        st.Inventory.CON.Add(new InventoryInfoData { ID = conValidId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101501, STT = new InventoryStatusData(), PLC = 1, QTEXP = PlayerStateService.ComputeQualityExp(50, ctx1.ConfigStore.Current) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = heldMatId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 101501, HLD = 1, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50, ctx1.ConfigStore.Current) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = spareNoTrtId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 0, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50, ctx1.ConfigStore.Current) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = lowSpoonFreeId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 102103, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50, ctx1.ConfigStore.Current) });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = lowEtherNoTrtId, DF = 10710001, CATEG = 11, QTY = 50, QTYLM = 100, QUA = 1, TRT = 0, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(50, ctx1.ConfigStore.Current) });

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

}
