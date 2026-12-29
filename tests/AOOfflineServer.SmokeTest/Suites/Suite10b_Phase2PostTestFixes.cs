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
    private static async Task RunPhase2PostTestFixesTestsAsync()
    {
        Console.WriteLine("\n--- Suite 10H: Phase-2 Post-Test OG Fixes (Skill Override, 2H/AC/GROUP_DF, Dungeon Pools/Single-Boss, Home CON Delivery & Auto-Move) ---");
        var tempDb = Path.Combine(Path.GetTempPath(), $"ao_suite10h_{Guid.NewGuid():N}.db");
        var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb);
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var anonSes = new SessionData { ID = 0, CNT = 1, CV = 31503 };
            var create = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl, "/aoserver/nat/api/title/user/Create", anonSes,
                new CreateUserRequest { GUID = "suite-10h-guid", PLAT = 2, CV = 31503, NA = "", GEN = 0, OAUTH = 0 });
            var uid = (int)create.API!.USER.ID;
            var ses = new SessionData { ID = uid, CNT = create.SES?.CNT ?? 2, CV = 31503 };
            await PostAoAsync<SalonChooseResponse>(http, baseUrl, "/aoserver/nat/api/home/salon/Choose", ses,
                new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "検証10H", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 } });

            // 10H-1: SkillOverrides CSV loaded (318..321 -> icon_skill_07121) & AllowDeliverFromContainerAtHome = true
            var skillOv = ctx.ConfigStore.Current.SkillOverrides;
            var skillOvOk = new[] { 318, 319, 320, 321 }.All(id =>
                skillOv.TryGetValue(id, out var row) && row.IconPath == "icon_skill_07121");
            var allowConHomeCfg = ctx.ConfigStore.Current.Global.AllowDeliverFromContainerAtHome;
            Check("10H SkillOverrides 318..321 -> icon_skill_07121 & AllowDeliverFromContainerAtHome=1",
                skillOvOk && allowConHomeCfg,
                $"skillOvCount={skillOv.Count}, allowConHome={allowConHomeCfg}");

            // Seed rich test state: Sorel (3), Cresson (5), 1H Staff (20050001), 2H Lance (20030021),
            // 2H Bow (20040010), 2H Blade (20070010), Cresson-only sword (20010142 GROUP_DF=5),
            // Shield (20120012), 3 Accessories (40010001, 40010015, 40010016),
            // Ch.1..5 cleared, expanded RCK/CON (+1 step each), material ONLY in CON for delivery,
            // and material in RCK for dungeon->home auto-move check.
            var db = new PlayerDatabase(tempDb);
            await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
            var st = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(uid))!;
            st.NextItemId = Math.Max(st.NextItemId, 50000);
            st.RuckExpandCount = 2;      // RCK.SZ = 100 + 2*50 = 200
            st.ContainerExpandCount = 1; // CON.SZ = 500 + 1*100 = 600
            foreach (var mmb in st.Party.MMB ?? []) mmb.LV = 20;
            st.Party.MMB ??= [];
            if (st.Party.MMB.All(m => m.DF != 3))
            {
                st.Party.MMB.Add(new PartyMemberData
                {
                    DF = 3, NA = "ソレル", ICON = "./sorel.png", GEN = 2, LV = 20, LVCAP = 30, GRD = 2,
                    ROLE = new MemberRoleData { ROLETYPE = 1 }, CD_V = new int[9],
                    EQU = new EquipDataModel { AC = [] }
                });
            }
            if (st.Party.MMB.All(m => m.DF != 5))
            {
                st.Party.MMB.Add(new PartyMemberData
                {
                    DF = 5, NA = "クレソン", ICON = "./cresson.png", GEN = 1, LV = 20, LVCAP = 30, GRD = 2,
                    ROLE = new MemberRoleData { ROLETYPE = 1 }, CD_V = new int[9],
                    EQU = new EquipDataModel { AC = [] }
                });
            }

            long idStaff = 50001, idLance = 50002, idBow = 50003, idBlade = 50004, idCressonSwd = 50005;
            long idShield = 50010, idAcc1 = 50021, idAcc2 = 50022, idAcc3 = 50023;
            long idConMat = 50030, idRckAutoMoveMat = 50031;

            st.Inventory.RCK ??= [];
            st.Inventory.CON ??= [];
            st.Inventory.RCK.RemoveAll(i => i.DF == 10490001);
            st.Inventory.RCK.AddRange([
                new InventoryInfoData { ID = idStaff, DF = 20050001, CATEG = 20, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idLance, DF = 20030021, CATEG = 20, QTY = 90, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 20, LVCAP = 40 } },
                new InventoryInfoData { ID = idBow, DF = 20040010, CATEG = 20, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idBlade, DF = 20070010, CATEG = 20, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idCressonSwd, DF = 20010142, CATEG = 20, QTY = 95, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 30, LVCAP = 50 } },
                new InventoryInfoData { ID = idShield, DF = 20120012, CATEG = 21, QTY = 80, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 10, LVCAP = 40 } },
                new InventoryInfoData { ID = idAcc1, DF = 40010001, CATEG = 40, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idAcc2, DF = 40010015, CATEG = 40, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idAcc3, DF = 40010016, CATEG = 40, QTY = 50, QTYLM = 100, PLC = 2, STT = new InventoryStatusData { LV = 1, LVCAP = 30 } },
                new InventoryInfoData { ID = idRckAutoMoveMat, DF = 10710001, CATEG = 11, QTY = 40, QTYLM = 100, PLC = 2 }
            ]);
            // Delivery item (10490001 ヒーリングサルブ for 300001001) strictly in CON (NOT in RCK)
            st.Inventory.CON.Add(new InventoryInfoData { ID = idConMat, DF = 10490001, CATEG = 12, QTY = 55, QTYLM = 100, PLC = 1, NEW = 1 });

            // Unlock all Ch.1..5 main quests so Dungeon 10001 & 100001 + Container auto-move are active
            var masterDir = Path.Combine(AoPathResolver.FindRepoRoot(), "data", "master");
            if (!Directory.Exists(masterDir))
            {
                var localCfg = Path.Combine(AoPathResolver.FindRepoRoot(), "src", "AOOfflineServer", "appsettings.Local.json");
                if (File.Exists(localCfg))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(localCfg));
                    masterDir = doc.RootElement.GetProperty("AOServer").GetProperty("MasterDataDir").GetString()!;
                }
            }
            var catalog = MasterQuestCatalog.Load(masterDir);
            foreach (var qm in catalog.AllQuests.Where(q => q.Categ == (int)AoQuestCategory.Main && q.Chapter is >= 1 and <= 5))
            {
                st.ClearedQuestDfs.Add(qm.Df);
            }
            st.ClearedQuestDfs.Add(200004002); // unlock 10001 11..30F
            st.ClearedQuestDfs.Add(200005012); // unlock 100001 11..30F
            // Active custom delivery quest requesting 10060001 x1
            const int testDlvQuestDf = 300001001;
            st.Quests.RemoveAll(q => q.DF == testDlvQuestDf);
            st.Quests.Add(new QuestDetailData
            {
                DF = testDlvQuestDf,
                CATEG = (int)AoQuestCategory.SubNormal,
                TYPE = (int)AoQuestType.Delivery,
                STT = (int)AoQuestState.Ordering,
                STP = (int)AoQuestStep.TryTarget,
                NAME = "CON納品検証",
                DLV = [new QuestConditionsData { DF = 10490001, BDR = 1, NOW = 0, QTY = 0 }]
            });
            db.SaveStateJson(uid, JsonSerializer.Serialize(st));
            SqliteConnection.ClearAllPools();

            await app.StopAsync();
            var (app2, ctx2, baseUrl2, _) = await StartTestServerAsync(tempDb, deleteExisting: false);
            try
            {
                // 10H-2: 1H Staff + Shield ALLOWED & 3 Accessory slots preserved
                var sorelEquip = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest
                    {
                        DF = 3,
                        EQU = new EquipSlotData
                        {
                            WR = idStaff,
                            WL = idShield,
                            AC =
                            [
                                new EquipAccessorySlotData { NO = 1, ID = idAcc1 },
                                new EquipAccessorySlotData { NO = 2, ID = idAcc2 },
                                new EquipAccessorySlotData { NO = 3, ID = idAcc3 }
                            ]
                        }
                    });
                var sorelMmb = sorelEquip.PTY?.MMB?.FirstOrDefault(m => m.DF == 3);
                Check("10H Equip: 1H Staff (WPN_KIND=5) + Shield allowed & 3 AC slots preserved",
                    sorelMmb?.EQU?.WR == idStaff && sorelMmb?.EQU?.WL == idShield && (sorelMmb?.EQU?.AC?.Count ?? 0) == 3,
                    $"WR={sorelMmb?.EQU?.WR}, WL={sorelMmb?.EQU?.WL}, AC={sorelMmb?.EQU?.AC?.Count}");

                // Unequip Sorel so Hero/Cresson can test shield/2H/GROUP_DF cleanly
                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 3, EQU = new EquipSlotData { WR = 0, WL = 0, AC = [] } });

                // 10H-3: 2H weapons (Lance/Bow/Blade) MUST strip Shield in Choose & Recommend
                var eq2hLance = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = idLance, WL = idShield } });
                var eq2hBow = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = idBow, WL = idShield } });
                var eq2hBlade = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = idBlade, WL = idShield } });
                var rec2h = await PostAoAsync<ResponseData<PartyEquipRecommendData>>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Recommend", ses,
                    new PartyEquipRecommendRequest { DF = 1, EQUIP_FRAME = 0, STATUS_PRIORITY = 0 });
                var hLance = eq2hLance.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.EQU;
                var hBow = eq2hBow.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.EQU;
                var hBlade = eq2hBlade.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.EQU;
                var hRec = rec2h.API?.CH.EQU;
                Check("10H Equip: 2H weapons (Lance/Bow/Blade) block Shield in Choose & Recommend",
                    hLance?.WR == idLance && hLance.WL == 0
                    && hBow?.WR == idBow && hBow.WL == 0
                    && hBlade?.WR == idBlade && hBlade.WL == 0
                    && hRec?.WR == idLance && hRec.WL == 0,
                    $"lance=({hLance?.WR},{hLance?.WL}), bow=({hBow?.WR},{hBow?.WL}), blade=({hBlade?.WR},{hBlade?.WL}), rec=({hRec?.WR},{hRec?.WL})");

                // 10H-4: Dedicated GROUP_DF=5 (20010142) blocked for Hero (1), allowed for Cresson (5)
                var eqHeroCresson = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 1, EQU = new EquipSlotData { WR = idCressonSwd, WL = 0 } });
                var eqCressonOk = await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/home/party/equip/Choose", ses,
                    new PartyEquipChooseRequest { DF = 5, EQU = new EquipSlotData { WR = idCressonSwd, WL = idShield } });
                var heroWrAfter = eqHeroCresson.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.EQU?.WR ?? 0;
                var cressonEqu = eqCressonOk.PTY?.MMB?.FirstOrDefault(m => m.DF == 5)?.EQU;
                Check("10H Equip: GROUP_DF=5 (20010142) rejected on Hero (1), allowed on Cresson (5) with 1H+Shield",
                    heroWrAfter != idCressonSwd && cressonEqu?.WR == idCressonSwd && cressonEqu.WL == idShield,
                    $"heroWR={heroWrAfter}, cresson=({cressonEqu?.WR},{cressonEqu?.WL})");

                // 10H-5: Dungeon 10001 & 100001 pools (2B) & Single-Boss fix
                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 2,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2000, CNT = 4 }, new DungeonPosCountData { POS = 2001, CNT = 2 }] }
                    });
                var d10k1F2 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 2 });
                var d10k1F2Ens = d10k1F2.API?.DGN?.ENS ?? [];
                var d10k1F2Dfs = d10k1F2Ens.Select(e => e.DF).ToList();
                var d10k1F2NormalDfs = d10k1F2Ens.Where(e => e.POS != 2000).Select(e => e.DF).ToList();
                var d10k1F2RareSpots = d10k1F2Ens.Where(e => e.POS == 2000).ToList();

                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 10,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2997, CNT = 1 }, new DungeonPosCountData { POS = 2998, CNT = 1 }, new DungeonPosCountData { POS = 2999, CNT = 1 }] }
                    });
                var d10k1F10 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 10 });
                var d10k1F10Bosses = (d10k1F10.API?.DGN?.ENS ?? []).Where(e => e.POS is >= 2997 and <= 2999).ToList();

                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 100001, NO = 5,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2000, CNT = 5 }, new DungeonPosCountData { POS = 2997, CNT = 1 }, new DungeonPosCountData { POS = 2998, CNT = 1 }, new DungeonPosCountData { POS = 2999, CNT = 1 }] }
                    });
                var d100k1F5 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100001, NO = 5 });
                var d100k1F5Ens = d100k1F5.API?.DGN?.ENS ?? [];
                var d100k1F5FloorBosses = d100k1F5Ens.Where(e => e.POS is >= 2997 and <= 2999).ToList();

                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 100001, NO = 10,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2997, CNT = 1 }, new DungeonPosCountData { POS = 2998, CNT = 1 }, new DungeonPosCountData { POS = 2999, CNT = 1 }] }
                    });
                var d100k1F10 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100001, NO = 10 });
                var d100k1F10Bosses = (d100k1F10.API?.DGN?.ENS ?? []).Where(e => e.POS is >= 2997 and <= 2999).ToList();

                await PostAoAsync<ResponseDataCommon>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 10,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2998, CNT = 1 }] }
                    });
                var d10k1F10Fallback2998 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 10 });
                var d10k1F10FallbackBosses = (d10k1F10Fallback2998.API?.DGN?.ENS ?? []).Where(e => e.POS is >= 2997 and <= 2999).ToList();

                Check("10H Dungeon pools (2B: no 301/401, includes 403; POS=2000 rare anchor <=1 & 3112 only) & Single-Boss fix (10001 10F=1@2999, 100001 5F=0, 100001 10F=1@2999, fallback=2998)",
                    d10k1F2NormalDfs.Count > 0 && d10k1F2NormalDfs.All(d => d is 201 or 3101 or 1701)
                    && d10k1F2RareSpots.Count <= 1 && d10k1F2RareSpots.All(e => e.DF == 3112)
                    && d10k1F10Bosses.Count == 1 && d10k1F10Bosses[0].DF == 10202 && d10k1F10Bosses[0].POS == 2999
                    && d100k1F5FloorBosses.Count == 0
                    && d100k1F5Ens.Any(e => e.DF == 403) && d100k1F5Ens.All(e => e.DF != 401)
                    && d100k1F10Bosses.Count == 1 && d100k1F10Bosses[0].DF == 13106 && d100k1F10Bosses[0].POS == 2999
                    && d10k1F10FallbackBosses.Count == 1 && d10k1F10FallbackBosses[0].DF == 10202 && d10k1F10FallbackBosses[0].POS == 2998,
                    $"10001_2F=[{string.Join(",", d10k1F2Dfs)}], rare2000={d10k1F2RareSpots.Count}, 10001_10F_boss={d10k1F10Bosses.Count}@{(d10k1F10Bosses.Count > 0 ? d10k1F10Bosses[0].POS : 0)}, 100001_5F_boss={d100k1F5FloorBosses.Count}, 100001_5F=[{string.Join(",", d100k1F5Ens.Select(e => e.DF))}], 100001_10F_boss={d100k1F10Bosses.Count}@{(d100k1F10Bosses.Count > 0 ? d100k1F10Bosses[0].POS : 0)}, fallback2998={d10k1F10FallbackBosses.Count}@{(d10k1F10FallbackBosses.Count > 0 ? d10k1F10FallbackBosses[0].POS : 0)}");

                // 10H-6: Direct Dungeon -> Home enter triggers auto-move of CATEG=11 from RCK -> CON (MVD > 0)
                var homeFromDun = await PostAoAsync<HomeEnterResponse>(http, baseUrl2, "/aoserver/nat/api/home/Enter", ses);
                var movedFromDun = (homeFromDun.API?.MVD ?? 0) > 0
                    && (homeFromDun.INV?.CON?.Any(i => i.ID == idRckAutoMoveMat) ?? false)
                    && !(homeFromDun.INV?.RCK?.Any(i => i.ID == idRckAutoMoveMat) ?? false);
                Check("10H Dungeon -> Home Enter triggers CON auto-move (MVD > 0) & preserves expanded SZ",
                    movedFromDun
                    && homeFromDun.INV?.INFO?.RCK?.SZ == 200
                    && homeFromDun.INV?.INFO?.CON?.SZ == 600,
                    $"MVD={homeFromDun.API?.MVD}, RCK.SZ={homeFromDun.INV?.INFO?.RCK?.SZ}, CON.SZ={homeFromDun.INV?.INFO?.CON?.SZ}");

                // 10H-7: Home quest2/Show includes CON item in RCK (NEW=0), Field quest2/Show does NOT;
                // Field Deliver refuses CON-only item; Home Deliver succeeds, deducts from CON, keeps expanded SZ!
                var showField = await PostAoAsync<QuestShowResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/quest2/Show", ses, new QuestShowRequest { DF = testDlvQuestDf });
                var showHome = await PostAoAsync<QuestShowResponse>(http, baseUrl2, "/aoserver/nat/api/home/quest2/Show", ses, new QuestShowRequest { DF = testDlvQuestDf });
                var dlvField = await PostAoAsync<QuestDeliverResponse>(http, baseUrl2, "/aoserver/nat/api/explore/field/quest2/Deliver", ses,
                    new QuestDeliverRequest { DF = testDlvQuestDf, DLV = [new QuestDeliveryItemRequest { ID = idConMat }] });
                var dlvHome = await PostAoAsync<QuestDeliverResponse>(http, baseUrl2, "/aoserver/nat/api/home/quest2/Deliver", ses,
                    new QuestDeliverRequest { DF = testDlvQuestDf, DLV = [new QuestDeliveryItemRequest { ID = idConMat }] });

                var fieldHasCon = showField.INV?.RCK?.Any(i => i.ID == idConMat) ?? false;
                var homeConItem = showHome.INV?.RCK?.FirstOrDefault(i => i.ID == idConMat);
                Check("10H Home vs Field Container delivery (10A: Home includes CON NEW=0, Field excludes, Home deducts & keeps SZ)",
                    !fieldHasCon
                    && homeConItem is { NEW: 0 }
                    && dlvField.ERR != 0
                    && dlvHome.ERR == 0
                    && !(dlvHome.INV?.CON?.Any(i => i.ID == idConMat) ?? false)
                    && dlvHome.INV?.INFO?.RCK?.SZ == 200
                    && dlvHome.INV?.INFO?.CON?.SZ == 600
                    && ctx2.CatchAllCount == 0,
                    $"fieldHasCon={fieldHasCon}, homeNew={homeConItem?.NEW}, dlvFieldErr={dlvField.ERR}, dlvHomeErr={dlvHome.ERR}, RCK.SZ={dlvHome.INV?.INFO?.RCK?.SZ}, CON.SZ={dlvHome.INV?.INFO?.CON?.SZ}");
            }
            finally
            {
                await app2.StopAsync();
                SqliteConnection.ClearAllPools();
            }
        }
        finally
        {
            await app.StopAsync();
            SqliteConnection.ClearAllPools();
            try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
        }
    }


}
