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
    private static async Task RunLegacyMigrationAndGrowSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 4: Legacy Migration (NEW=0 & companion_rookie_v1) + Character Growth (home/grow/*) ---");

        var migDb = Path.Combine(Path.GetTempPath(), $"ao_mig_grow_{Guid.NewGuid():N}.db");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        long playerId;
        SessionData ses;

        // Phase A: Create fresh save on temp DB and mutate DB row to simulate legacy pre-patch save + Grow test items
        {
            var (appA, ctxA, baseUrlA, _) = await StartTestServerAsync(migDb);
            try
            {
                var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var create = await PostAoAsync<TitleUserCreateResponse>(
                    http, baseUrlA, "/aoserver/nat/api/title/user/Create", anon,
                    new CreateUserRequest { GUID = "legacy-mig-grow-guid", PLAT = 2, CV = 31503 });
                playerId = create.API!.USER.ID;
                ses = new SessionData { ID = (int)playerId, CNT = 2, CV = 31503 };
                await PostAoAsync<SalonChooseResponse>(
                    http, baseUrlA, "/aoserver/nat/api/home/salon/Choose", ses,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = "グロー", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 2 }
                    });
            }
            finally
            {
                await appA.StopAsync();
                SqliteConnection.ClearAllPools();
            }

            var dbA = new PlayerDatabase(migDb);
            var json = dbA.GetStateJson(playerId);
            var st = JsonSerializer.Deserialize<PlayerGameState>(json)!;
            st.AppliedMigrations.Remove("companion_rookie_v1");

            // Mark all existing inventory items with legacy NEW=1
            foreach (var it in (st.Inventory.RCK ?? []).Concat(st.Inventory.CON ?? []).Concat(st.Inventory.EQU ?? []))
            {
                it.NEW = 1;
            }

            // Inject legacy Sorel (DF=3 wearing 30020003/30010003) & Anise (DF=4 wearing 30020004/40010016) + keep them in FRM [1,3,4]
            st.Inventory.EQU ??= [];
            var sWr = new InventoryInfoData { ID = 8101, DF = 20050017, CATEG = 20, QTY = 20, QUA = 1, PLC = 3, EC = 3, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            var sBd = new InventoryInfoData { ID = 8102, DF = 30020003, CATEG = 32, QTY = 20, QUA = 1, PLC = 3, EC = 3, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            var sHd = new InventoryInfoData { ID = 8103, DF = 30010003, CATEG = 31, QTY = 20, QUA = 1, PLC = 3, EC = 3, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            var aWr = new InventoryInfoData { ID = 8201, DF = 20050018, CATEG = 20, QTY = 20, QUA = 1, PLC = 3, EC = 4, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            var aBd = new InventoryInfoData { ID = 8202, DF = 30020004, CATEG = 32, QTY = 20, QUA = 1, PLC = 3, EC = 4, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            var aAc = new InventoryInfoData { ID = 8203, DF = 40010016, CATEG = 40, QTY = 20, QUA = 1, PLC = 3, EC = 4, NEW = 1, QTEXP = 81, STT = new() { LV = 1, LVCAP = 20 } };
            st.Inventory.EQU.AddRange([sWr, sBd, sHd, aWr, aBd, aAc]);

            var hero = st.Party.MMB![0];
            // Simulate buggy premature Hero BAL entries (Lv=1 < BA.LV=100, unshipped SkillCinema_600101/600201)
            hero.BAL =
            [
                new BlazeArtsStatusData { DF = 1, EXP = 0, LV = 1, LVCAP = 5, SKILLDF = 600101 },
                new BlazeArtsStatusData { DF = 2, EXP = 0, LV = 1, LVCAP = 5, SKILLDF = 600201 }
            ];
            var roronaMinExp = StarterStateBuilder.GetExpBounds(hero.EXP_LV, 70, ctxA.ConfigStore.Current).Min;
            st.Party.MMB.Add(new PartyMemberData
            {
                DF = 5001, GEN = 2, NA = "ロロナ", ICON = "./chara.png", CTG = 2, LV = 70, EXP = roronaMinExp, GRD = 7, LVCAP = 70,
                EQU = new EquipDataModel { AC = [] },
                CD_EQU = new EquipDataModel { AC = [] },
                CD_V = new int[9], EXP_LV = hero.EXP_LV, ROLE = new MemberRoleData { ROLETYPE = 1 }
            });
            st.Party.MMB.Add(new PartyMemberData
            {
                DF = 3, GEN = 2, NA = "ソレル", ICON = "./chara.png", CTG = 2, LV = 1, GRD = 2, LVCAP = 20,
                EQU = new EquipDataModel { HD = sHd.ID, WR = sWr.ID, BD = sBd.ID, AC = [], HD_V = 1 },
                CD_EQU = new EquipDataModel { HD = sHd.ID, WR = sWr.ID, BD = sBd.ID, AC = [], HD_V = 1 },
                CD_V = new int[9], EXP_LV = hero.EXP_LV, ROLE = new MemberRoleData { ROLETYPE = 1 }
            });
            st.Party.MMB.Add(new PartyMemberData
            {
                DF = 4, GEN = 2, NA = "アニスヒソップ", ICON = "./chara.png", CTG = 2, LV = 1, GRD = 2, LVCAP = 20,
                EQU = new EquipDataModel { WR = aWr.ID, BD = aBd.ID, AC = [new EquipAccessoryData { NO = 1, ID = aAc.ID }], HD_V = 0 },
                CD_EQU = new EquipDataModel { WR = aWr.ID, BD = aBd.ID, AC = [new EquipAccessoryData { NO = 1, ID = aAc.ID }], HD_V = 0 },
                CD_V = new int[9], EXP_LV = hero.EXP_LV, ROLE = new MemberRoleData { ROLETYPE = 1 }
            });
            st.Party.FRM =
            [
                new FormationInfoData { NO = 1, DF = 1, IA = 1 },
                new FormationInfoData { NO = 2, DF = 3, IA = 0 },
                new FormationInfoData { NO = 3, DF = 4, IA = 0 }
            ];

            // Inject Hero Growth test items & Wealth DF=6
            st.Inventory.RCK ??= [];
            st.Inventory.RCK.Add(new InventoryInfoData { ID = 9001, DF = 50010001, CATEG = 50, QTY = 1, QUA = 1, PLC = 1, NEW = 1, QTEXP = 81 });
            st.Inventory.RCK.Add(new InventoryInfoData { ID = 9002, DF = 56010001, CATEG = 56, QTY = 1, QUA = 1, PLC = 1, NEW = 1, QTEXP = 81 });
            st.Inventory.RCK.Add(new InventoryInfoData { ID = 9003, DF = 10840001, CATEG = 10, QTY = 20, QUA = 1, PLC = 1, NEW = 1, QTEXP = 81 });
            st.NextItemId = 9100;
            st.Wealth.LIST ??= [];
            st.Wealth.LIST.Add(new WealthInfoData { DF = 6, CHG = new WealthCompensationData { GVN = 20, PRC = 0 } });

            dbA.SaveStateJson(playerId, JsonSerializer.Serialize(st));
            SqliteConnection.ClearAllPools();
        }

        // Phase B: Restart server on mutated DB (preserving DB!) -> verify auto-migration + all 10 home/grow/* APIs
        var (appB, ctxB, baseUrlB, _) = await StartTestServerAsync(migDb, deleteExisting: false);
        try
        {
            var enter = await PostAoAsync<HomeEnterResponse>(http, baseUrlB, "/aoserver/nat/api/home/Enter", ses);
            var allZeroNew = (enter.INV?.RCK ?? []).Concat(enter.INV?.CON ?? []).Concat(enter.INV?.EQU ?? []).All(i => i.NEW == 0);
            var sorel = enter.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
            var anise = enter.PTY?.MMB?.FirstOrDefault(m => m.DF == 4);
            var equById = (enter.INV?.EQU ?? []).ToDictionary(e => e.ID);
            var sorelBdOk = sorel?.EQU?.BD > 0 && equById.TryGetValue(sorel.EQU.BD, out var sBdNow) && sBdNow.DF == 30029999;
            var aniseBdOk = anise?.EQU?.BD > 0 && equById.TryGetValue(anise.EQU.BD, out var aBdNow) && aBdNow.DF == 30029999;
            var frmPreserved = enter.PTY?.FRM is { Count: 3 } && enter.PTY.FRM[1].DF == 3 && enter.PTY.FRM[2].DF == 4;
            var flag52Absent = !(enter.TUTO?.LIST?.Any(t => t.DF == 52) ?? false);
            var heroAfterMig = enter.PTY?.MMB?.FirstOrDefault(m => m.DF == 1);
            var heroBalPruned = (heroAfterMig?.BAL?.Count ?? 0) == 0;
            var roronaAfterMig = enter.PTY?.MMB?.FirstOrDefault(m => m.DF == 5001);
            var roronaBalOk = roronaAfterMig?.BAL is { Count: 1 } && roronaAfterMig.BAL[0] is { DF: 5001, SKILLDF: 601201 };
            Check("4A Legacy migration clears NEW=1->0, outfits Sorel/Anise in 30029999 (HD=0/AC=0), keeps FRM, prunes invalid Hero BAL & unlocks Rorona BAL",
                allZeroNew && sorelBdOk && aniseBdOk && frmPreserved && flag52Absent
                && heroBalPruned && roronaBalOk
                && sorel?.EQU?.HD == 0 && sorel.EQU.HD_V == 0 && sorel.CD_EQU?.HD == 0
                && anise?.EQU?.HD == 0 && (anise.EQU.AC?.Count ?? 0) == 0 && (anise.CD_EQU?.AC?.Count ?? 0) == 0
                && !equById.ContainsKey(8102) && !equById.ContainsKey(8103) && !equById.ContainsKey(8202) && !equById.ContainsKey(8203));

            // 10 Character Growth APIs
            var growInfo = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/home/grow/Info", ses);
            var growShow = await PostAoAsync<GrowCharaShowResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/chara/Show", ses, new GrowCharaRequest { DF = 1 });
            var potInfo = await PostAoAsync<GrowPotionInfoResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/potion/Info", ses, new GrowCharaRequest { DF = 1 });
            var potApply = await PostAoAsync<GrowPotionResultResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/potion/Apply", ses,
                new GrowPotionApplyRequest { DF = 1, USE = [new GrowItemIdData { ID = 9001 }] });
            var foodInfo = await PostAoAsync<GrowFoodInfoResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/food/Info", ses, new GrowCharaRequest { DF = 1 });
            var foodApply = await PostAoAsync<GrowFoodResultResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/food/Apply", ses,
                new GrowFoodApplyRequest { DF = 1, FOOD = [new GrowItemIdData { ID = 9003 }] });
            var excInfo = await PostAoAsync<GrowExceedInfoResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/exceed/Info", ses, new GrowCharaRequest { DF = 1 });
            var excApply = await PostAoAsync<GrowExceedResultResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/exceed/Apply", ses, new GrowCharaRequest { DF = 1 });
            var blazeInfo = await PostAoAsync<GrowBlazeInfoResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/blazeartsmateria/Info", ses, new GrowCharaRequest { DF = 5001 });
            var blazeApply = await PostAoAsync<GrowBlazeResultResponse>(http, baseUrlB, "/aoserver/nat/api/home/grow/blazeartsmateria/Apply", ses,
                new GrowBlazeApplyRequest { DF = 5001, USE = [new GrowItemIdData { ID = 9002 }], BA = 5001 });

            var w6After = excApply.WTH?.LIST?.FirstOrDefault(w => w.DF == 6);
            var w6Total = (w6After?.CHG.GVN ?? 0) + (w6After?.CHG.PRC ?? 0);
            var potAll = (potInfo.INV?.RCK ?? []).Concat(potInfo.INV?.CON ?? []).ToList();
            var potApplyAll = (potApply.INV?.RCK ?? []).Concat(potApply.INV?.CON ?? []).ToList();
            var foodAll = (foodInfo.INV?.RCK ?? []).Concat(foodInfo.INV?.CON ?? []).ToList();
            var foodApplyAll = (foodApply.INV?.RCK ?? []).Concat(foodApply.INV?.CON ?? []).ToList();
            var foodApplyReqDfs = (foodApply.API?.FDM.RQ ?? []).Select(r => r.DF).ToHashSet();
            var blazeAll = (blazeInfo.INV?.RCK ?? []).Concat(blazeInfo.INV?.CON ?? []).ToList();
            var rckAfter = blazeApply.INV?.RCK ?? [];
            var blazeApplyAll = (blazeApply.INV?.RCK ?? []).Concat(blazeApply.INV?.CON ?? []).ToList();
            var partyAfterGrow = await PostAoAsync<ResponseDataCommon>(http, baseUrlB, "/aoserver/nat/api/home/party/Info", ses);
            var persistedInvAll = (partyAfterGrow.INV?.RCK ?? []).Concat(partyAfterGrow.INV?.CON ?? []).ToList();
            await PostAoAsync<ExploreRoomCreateResponse>(http, baseUrlB, "/aoserver/nat/api/explore/room/Create", ses, new ExploreRoomCreateRequest { PHO = "gbt", DF = 1 });
            await PostAoAsync<FieldEnterResponse>(http, baseUrlB, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 1 });
            var btAfterGrow = await PostAoAsync<BattleStartResponse>(http, baseUrlB, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = 12001 });
            var heroBtBalCount = btAfterGrow.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.BAL?.Count ?? -1;
            Check("4B All 10 home/grow/* APIs succeed (Potion +10 EXP, Food 0->1, Exceed 2->3 & Cap 20->30, Blaze +50 EXP on Rorona, Hero BAL stays empty on BattleStart)",
                growInfo.ERR == 0 && (growInfo.PTY?.MMB?.Count ?? 0) == 4
                && growShow.ERR == 0 && growShow.INV?.EQU is not null && growShow.PTY is not null && growShow.WTH is not null
                && growShow.API?.LV_LIMIT.MAX_LV == 10 && growShow.API.INFO.EXC.DF == 6
                && (growShow.API.CH.BAL?.Count ?? 0) == 0
                && potInfo.ERR == 0 && potInfo.API?.CH.LV.LV == 1
                && potAll.Any(i => i.ID == 9001) && potAll.All(i => i.CATEG == 50)
                && potApply.ERR == 0 && potApply.API?.INFO.EXP == 10 && potApply.API.INFO.AF.EXP == 10
                && potApplyAll.All(i => i.CATEG == 50)
                && foodInfo.ERR == 0 && foodInfo.API?.FDM.NO == 1 && (foodInfo.API.FDM.RQ.Any(r => r.DF == 10840001))
                && foodAll.Any(i => i.ID == 9003) && foodAll.All(i => i.DF == 10840001)
                && foodApply.ERR == 0 && foodApply.API?.INFO.SUC == 1 && foodApply.API.FDM.NO == 2 && foodApply.API.CH.STT.FDM == 1
                && foodApplyAll.All(i => foodApplyReqDfs.Contains(i.DF))
                && excInfo.ERR == 0 && excInfo.WTH is not null && excInfo.API?.LV_LIMIT.MAX_LV == 10
                && excApply.ERR == 0 && excApply.API?.SUC == 1 && excApply.API.CH.STT.GRD == 3 && excApply.API.CH.STT.LVCAP == 30 && w6Total == 10
                && blazeInfo.ERR == 0 && blazeInfo.API?.CH.BA.FirstOrDefault() is { DF: 5001, SKILLDF: 601201 }
                && blazeAll.Any(i => i.ID == 9002) && blazeAll.All(i => i.CATEG == 56)
                && blazeApply.ERR == 0 && (blazeApply.API?.CH.BA.FirstOrDefault(b => b.DF == 5001)?.EXP ?? 0) == 50
                && blazeApplyAll.All(i => i.CATEG == 56)
                && rckAfter.All(i => i.ID is not (9001 or 9002 or 9003))
                && partyAfterGrow.ERR == 0
                && persistedInvAll.All(i => i.ID is not (9001 or 9002 or 9003))
                && persistedInvAll.Any(i => i.DF == 10490001)
                && btAfterGrow.ERR == 0 && heroBtBalCount == 0
                && ctxB.CatchAllCount == 0,
                $"potExp={potApply.API?.INFO.AF.EXP}, potCnt={potAll.Count}, fdm={foodApply.API?.CH.STT.FDM}, foodCnt={foodAll.Count}, grd={excApply.API?.CH.STT.GRD}, cap={excApply.API?.CH.STT.LVCAP}, w6={w6Total}, baExp={blazeApply.API?.CH.BA.FirstOrDefault(b => b.DF == 5001)?.EXP}, blzCnt={blazeAll.Count}, heroBtBal={heroBtBalCount}, persistedCnt={persistedInvAll.Count}, catchAll={ctxB.CatchAllCount}");
        }
        finally
        {
            await appB.StopAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(migDb)) File.Delete(migDb);
        }
    }

}
