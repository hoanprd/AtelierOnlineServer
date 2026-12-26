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
            PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(80, ctx1.ConfigStore.Current)
        });

        // 7B respire Fairy Pickaxes (base QTY=50 QUA=3 + feedA QTY=55 + feedB QTY=50 -> QTEXP 106003 => QTY=61, QUA 3->5!)
        st.Inventory.RCK.Add(new InventoryInfoData { ID = pickaxeBaseId, DF = 10440002, CATEG = 12, QTY = 50, QTYLM = 100, QUA = 3, STT = new InventoryStatusData(), PLC = 2, QTEXP = 27631 });
        st.Inventory.RCK.Add(new InventoryInfoData { ID = pickaxeFeedA, DF = 10440002, CATEG = 12, QTY = 55, QTYLM = 100, QUA = 3, STT = new InventoryStatusData(), PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(55, ctx1.ConfigStore.Current) });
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
            STT = new InventoryStatusData { LV = 60, LVCAP = 60, LVBRK = 4, EXP = PlayerStateService.GetEquipLevelMinExp(60, ctx1.ConfigStore.Current) },
            PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(100, ctx1.ConfigStore.Current)
        });
        st.Inventory.EQU.Add(new InventoryInfoData
        {
            ID = floodBlockedEqId, DF = 20090001, CATEG = 20, QTY = 100, QTYLM = 100, QUA = 1,
            STT = new InventoryStatusData { LV = 60, LVCAP = 60, LVBRK = 4, EXP = PlayerStateService.GetEquipLevelMinExp(60, ctx1.ConfigStore.Current) },
            PLC = 3, EC = 1, QTEXP = PlayerStateService.ComputeQualityExp(100, ctx1.ConfigStore.Current)
        });
        st.SubEquips[1] = [new SubEquipData { NO = 1, ID = floodBlockedEqId }];
        st.Inventory.RCK.Add(new InventoryInfoData
        {
            ID = dupeMaceOver100, DF = 20090001, CATEG = 20, QTY = 90, QTYLM = 100, QUA = 1,
            STT = new InventoryStatusData { LV = 1, LVCAP = 60, LVBRK = 4, EXP = 0 },
            PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(90, ctx1.ConfigStore.Current)
        });
        st.Inventory.RCK.Add(new InventoryInfoData
        {
            ID = dupeMaceOver120, DF = 20090001, CATEG = 20, QTY = 95, QTYLM = 100, QUA = 1,
            STT = new InventoryStatusData { LV = 1, LVCAP = 60, LVBRK = 4, EXP = 0 },
            PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(95, ctx1.ConfigStore.Current)
        });
        st.Inventory.RCK.Add(new InventoryInfoData
        {
            ID = lowEtherFailId, DF = 20090001, CATEG = 20, QTY = 110, QTYLM = 120, QUA = 1,
            STT = new InventoryStatusData { LV = 70, LVCAP = 70, LVBRK = 5, EXP = PlayerStateService.GetEquipLevelMinExp(70, ctx1.ConfigStore.Current) },
            PLC = 2, QTEXP = PlayerStateService.ComputeQualityExp(110, ctx1.ConfigStore.Current)
        });
        // Add Lv50 companion (Rorona DF=5001) with exact ExpTable Lv50 MIN EXP so SyncLevelFromExp keeps LV=50
        st.Party.MMB ??= [];
        var roronaTable = StarterStateBuilder.BuildExpTable(100, ctx1.ConfigStore.Current);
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
            var qteA = PlayerStateService.ComputeQualityExp(55, ctx1.ConfigStore.Current);
            var expectedRespCost = ((qteA + 27631) / 16) + 100; // (50741 + 27631) / 16 + 100 = 4998
            var pickaxeAfter1 = respOk.INV?.RCK?.FirstOrDefault(x => x.ID == pickaxeBaseId);
            var expectedQtyAfter2 = PlayerStateService.ComputeQualityFromExp(27631 + qteA + 27631, 100, ctx1.ConfigStore.Current); // 61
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

}
