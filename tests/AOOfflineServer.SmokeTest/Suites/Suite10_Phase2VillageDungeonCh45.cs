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
    private static async Task RunPhase2VillageDungeonCh45TestsAsync()
    {
        Console.WriteLine("[Suite 10] Phase 2 — EN OBB Whitelist, Village, Dungeon Parts/FieldDungeon & Ch.4-5");
        var repoRoot = AoPathResolver.FindRepoRoot();
        var (cacheDir, enObbDir, _) = ResolveSmokeAssetDirs(repoRoot);
        var customDir = Path.Combine(repoRoot, "CustomBundles");
        static int Wth(WealthListData? w, int df) =>
            w?.LIST?.FirstOrDefault(x => x.DF == df)?.CHG is { } c ? c.GVN + c.PRC : 0;

        // 10A: EN OBB Whitelist/Blacklist + Patched townmap_map_01..08.dat
        var enSw = Stopwatch.StartNew();
        var idxCache = Path.Combine(Path.GetTempPath(), $"ao_en_idx_{Guid.NewGuid():N}.json");
        try
        {
            var store = new AoAssetStore(cacheDir, customDir, Directory.Exists(enObbDir) ? enObbDir : null, idxCache);
            enSw.Stop();
            var rDun = store.Resolve("Android/Dungeon/Dungeon_00010001/Generator/dungen_00010001_00000001.dat");
            var rBat = store.Resolve("Android/Game/Field/BattleArea/battlearea_dun0010001.dat");
            var rSpot = store.Resolve("Android/Game/TownMap/Data/townmap_spotdata_01.dat");
            var rVo = store.Resolve("Android/Sound/Vo/ADV/MQ_04_010/anis_m_111.dat");
            var rTownCustom = store.Resolve("Android/Game/TownMap/townmap_map_01.dat");
            var blkMaster = AoAssetStore.IsEnObbAllowedRelativePath("Master/quest.dat");
            var blkAdv = AoAssetStore.IsEnObbAllowedRelativePath("ADV/MQ_04_010.dat");
            var blkBanner = AoAssetStore.IsEnObbAllowedRelativePath("Banner/01_Top/banner.dat");
            var blkTitle = AoAssetStore.IsEnObbAllowedRelativePath("Game/UI/MapArea/UI_Field_Title/01_field_title.dat");
            var blkTownMap = AoAssetStore.IsEnObbAllowedRelativePath("Game/TownMap/townmap_map_01.dat");
            Check("10A AoAssetStore EN OBB whitelist resolves Dungeon/BattleArea/Spotdata/Voice & hard-blocks EN text/Master/ADV/Banner/Title/TownMap",
                (!Directory.Exists(enObbDir) || (
                    store.EnObbWhitelistCount > 0
                    && rDun is not null && rDun.MatchMode.StartsWith("enobb:")
                    && rBat is not null && rBat.MatchMode.StartsWith("enobb:")
                    && rSpot is not null && rSpot.MatchMode.StartsWith("enobb:")
                    && rVo is not null && rVo.MatchMode.StartsWith("enobb:")))
                && rTownCustom is not null && rTownCustom.MatchMode.StartsWith("custom:")
                && !blkMaster && !blkAdv && !blkBanner && !blkTitle && !blkTownMap,
                $"enCount={store.EnObbWhitelistCount}, ms={enSw.ElapsedMilliseconds}, dun={rDun?.MatchMode}, bat={rBat?.MatchMode}, spot={rSpot?.MatchMode}, vo={rVo?.MatchMode}, town={rTownCustom?.MatchMode}");
        }
        finally
        {
            try { if (File.Exists(idxCache)) File.Delete(idxCache); } catch { }
        }

        // 10B-10F: Full end-to-end HTTP suite on isolated temp DB
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_phase2_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var dbPath = Path.Combine(tempRoot, "phase2.db");
        var cfgDir = Path.Combine(repoRoot, "config");
        try
        {
            long userId;
            SessionData ses;
            {
                var (app0, _, url0, _) = await StartTestServerAsync(dbPath, cfgDir);
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                    var cr = await PostAoAsync<TitleUserCreateResponse>(http, url0, "/aoserver/nat/api/title/user/Create", anon,
                        new CreateUserRequest { GUID = "phase2-e2e-guid", PLAT = 2, CV = 31503 });
                    userId = cr.API!.USER.ID;
                    ses = new SessionData { ID = (int)userId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(http, url0, "/aoserver/nat/api/home/Enter", ses);
                }
                finally
                {
                    await app0.StopAsync();
                    SqliteConnection.ClearAllPools();
                }

                // Seed Ch.4 state (cleared Ch.1-3 + Degrees 2004/1, 1/2, 51/2 + 20 Cole for Inn test)
                var db = new PlayerDatabase(dbPath);
                var st = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(userId))!;
                foreach (var qdf in new[] { 100001001, 100002001, 100002002, 100002003, 100002004, 100002005, 100002006, 100002007, 100003001, 100003002, 100003003, 100003004, 100004001, 200003001, 200003002, 200003003, 200003004, 200003005, 200003006 })
                    st.ClearedQuestDfs.Add(qdf);
                st.Stats.KillsByEnemyKind[31] = 15;
                st.Stats.TotalGatherCount = 20;
                st.Stats.BattleWinCount = 25;
                st.Stats.TotalKillCount = 30;
                st.Alchemy.LV = 12;
                st.Party.MMB![0].LV = 15;
                var cole = st.Wealth.LIST!.FirstOrDefault(w => w.DF == 1);
                if (cole is null) st.Wealth.LIST!.Add(new WealthInfoData { DF = 1, CHG = new WealthCompensationData { GVN = 15 } });
                else { cole.CHG!.GVN = 15; cole.CHG.PRC = 0; }
                // Seed ordering 100004002 to verify VIL completion on Town 1 enter
                st.Quests.Add(new QuestDetailData
                {
                    DF = 100004002, CATEG = 1, STT = (int)AoQuestState.Ordering, STP = (int)AoQuestStep.TryTarget,
                    VIL = [new QuestConditionsData { DF = 1, NOW = 0, BDR = 1 }]
                });
                db.SaveStateJson(userId, JsonSerializer.Serialize(st));
                SqliteConnection.ClearAllPools();
            }

            var (app, ctx, baseUrl, _) = await StartTestServerAsync(dbPath, cfgDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

                // Verify 10001 is locked BEFORE 100004002 clears (while 100004003 is not yet active)
                var d10001Locked = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });

                // 10B: Village Info (CNT=10, completes VIL 100004002), Heal (10 Cole OK, 5 Cole rejected), Village Shop
                var vInfo = await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 1 });
                var q100004002Done = vInfo.QST?.LIST.Any(q => q.DF == 100004002 && q.CLR == 1) == true;
                var vHealOk = await PostAoAsync<VillageHealResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Heal", ses, new VillageIdRequest { DF = 1 });
                var vHealFail = await PostAoAsync<VillageHealResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Heal", ses, new VillageIdRequest { DF = 1 });
                var vShop = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/shop/com/Info", ses);
                Check("10B Village Info (CNT=10 + VIL 100004002 clear), Heal (10 Cole OK, 5 Cole ERR=1 POP), Village Shop OK",
                    vInfo.ERR == 0 && vInfo.API?.CNT == 10 && q100004002Done
                    && vHealOk.ERR == 0 && vHealOk.API?.HEAL == 1 && Wth(vHealOk.WTH, 1) == 5
                    && vHealFail.ERR != 0 && (vHealFail.POP?.Count ?? 0) > 0 && Wth(vHealFail.WTH, 1) == 5
                    && vShop.ERR == 0 && (vShop.API?.CTG.Count ?? 0) > 0,
                    $"cnt={vInfo.API?.CNT}, q4002={q100004002Done}, healOk={vHealOk.ERR}/{Wth(vHealOk.WTH, 1)}, healFail={vHealFail.ERR}");

                // 10C: Parts Dungeon 10001 access, OG tier gating (200004002 & 200029001), WayPoint stamp, SpotPick, QuestArea 4001, Boss battle
                var d10001LockState = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                var q4003Before = d10001LockState.API?.LIST.FirstOrDefault(q => q.DF == 100004003);
                var d10002Disabled = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10002 });
                var d99999Unlisted = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 99999 });

                // Start 100004003 -> unlocks 10001
                var st4003 = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100004003 });
                var d10001Info = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });
                var dty1 = d10001Info.API?.DTY.FirstOrDefault(d => d.NO == 1);
                var dty2 = d10001Info.API?.DTY.FirstOrDefault(d => d.NO == 2);
                var dty3 = d10001Info.API?.DTY.FirstOrDefault(d => d.NO == 3);
                var dty4 = d10001Info.API?.DTY.FirstOrDefault(d => d.NO == 4);
                var f11Locked = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 11 });

                // Enter 1F -> clears DUN 100004003
                var f1Create = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 1,
                        PI = new DungeonPosInfoData
                        {
                            SPT = [new DungeonPosCountData { POS = 1001, CNT = 2 }],
                            GIM = [new DungeonPosCountData { POS = 3001, CNT = 1 }],
                            ENS = [new DungeonPosCountData { POS = 2000, CNT = 2 }]
                        }
                    });
                var f1Enter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 1 });
                var dSpotPick = await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/spot/Pick", ses, new SpotPickRequest { PP = 1, US = 0 });

                var dSprinkle = await PostAoAsync<ItemSprinkleResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/item/Sprinkle", ses, new FieldItemUseRequest { USE = [] });
                var f1GimNo = f1Enter.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 3001)?.NO ?? 0;
                var f1GimAct = await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = f1GimNo });
                Check("10C-2 Dungeon breakable gimmick applies Fairy Powder quality bonus (QTY >= 25)",
                    dSprinkle.ERR == 0 && !string.IsNullOrEmpty(dSprinkle.API?.EXPR)
                    && f1GimAct.ERR == 0 && f1GimAct.API?.ACT == true
                    && f1GimAct.INV_ADD?.RCK is { Count: >= 1 }
                    && f1GimAct.INV_ADD.RCK.All(i => i.QTY >= 25),
                    $"sprErr={dSprinkle.ERR}, gimNo={f1GimNo}, act={f1GimAct.API?.ACT}, qtys=[{string.Join(",", f1GimAct.INV_ADD?.RCK?.Select(i => i.QTY) ?? [])}]");

                // WayPoint 6F: Info OPN=0/AET=0 -> Stamp -> Info OPN=1 -> DungeonInfo.WPT contains 6
                var wpBefore = await PostAoAsync<DungeonFloorInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Info", ses, new DungeonFloorRequest { DF = 10001, NO = 6 });
                var wpStamp = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Stamp", ses, new DungeonFloorRequest { DF = 10001, NO = 6 });
                var wpAfter = await PostAoAsync<DungeonFloorInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Info", ses, new DungeonFloorRequest { DF = 10001, NO = 6 });
                var d10001WpCheck = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });

                // 5F QuestArea 4001 advances 100004004
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100004004 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 5,
                        PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 4001, CNT = 1 }] }
                    });
                var f5Enter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 5 });
                var qaGimNo = f5Enter.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.NO ?? 0;
                var qaAct = await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = qaGimNo });
                var q4004Done = qaAct.QST?.LIST.Any(q => q.DF == 100004004 && q.CLR == 1) == true;

                // Start & Finish 100004005 (5F quest boss) -> unlocks 200004002 -> kill 10F Boss 10202 -> unlocks 11F..30F (31F still locked!)
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100004005 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest
                    {
                        DF = 10001, NO = 5,
                        PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 100004005, CNT = 1 }] }
                    });
                var f5BossEnter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 5 });
                var qBossSpot = f5BossEnter.API?.DGN?.ENS.FirstOrDefault(e => e.DF == 100004005);
                var qbStart = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = qBossSpot?.NO ?? 1 });
                var qbFinish = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                    new BattleFinishRequest { BT = qBossSpot?.NO ?? 1, KD = [.. (qbStart.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO })] });

                // Complete 100004006 via Town 1, then accept 200004002 & defeat 10F Boss 10202
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100004006 });
                await PostAoAsync<VillageInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/village/Info", ses, new VillageIdRequest { DF = 1 });
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 200004002 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest { DF = 10001, NO = 10, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2999, CNT = 1 }] } });
                var f10Enter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 10 });
                var f10Boss = f10Enter.API?.DGN?.ENS.FirstOrDefault(e => e.DF == 10202);
                var b10Start = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = f10Boss?.NO ?? 1 });
                await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                    new BattleFinishRequest { BT = f10Boss?.NO ?? 1, KD = [.. (b10Start.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO })] });

                var d10001AfterTrial = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 10001 });
                var f11Unlocked = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 11 });
                var f31StillLocked = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 10001, NO = 31 });

                Check("10C Parts Dungeon 10001: OG lock/unlock, DTY tier quest gating (200004002 & 200029001), WayPoint 6F, SpotPick, QuestArea 4001 & Bosses",
                    d10001Locked.ERR != 0 && d10002Disabled.ERR != 0 && d99999Unlisted.ERR != 0
                    && st4003.ERR == 0 && d10001Info.ERR == 0
                    && dty1?.ULK == 1 && dty2?.ULK == 0 && dty2.QST.Any(q => q.DF == 200004002)
                    && dty3?.ULK == 0 && dty4?.ULK == 0 && dty4.QST.Any(q => q.DF == 200029001)
                    && f11Locked.ERR != 0 && f1Create.ERR == 0 && f1Enter.ERR == 0
                    && (f1Enter.QST?.LIST.Any(q => q.DF == 100004003 && q.CLR == 1) == true)
                    && dSpotPick.ERR == 0 && (dSpotPick.INV_ADD?.RCK?.Count ?? 0) > 0
                    && wpBefore.API?.OPN == 0 && wpBefore.API?.AET == 0 && wpStamp.ERR == 0 && wpAfter.API?.OPN == 1
                    && (d10001WpCheck.API?.WPT.Any(w => w.FLR == 6) == true)
                    && q4004Done && qbStart.API?.ENM.Any(e => e.DF == 100004005) == true && (qbFinish.QST?.LIST.Any(q => q.DF == 100004005 && q.CLR == 1) == true)
                    && f10Boss is not null && d10001AfterTrial.API?.DTY.FirstOrDefault(d => d.NO == 2)?.ULK == 1
                    && d10001AfterTrial.API?.DTY.FirstOrDefault(d => d.NO == 3)?.ULK == 1
                    && d10001AfterTrial.API?.DTY.FirstOrDefault(d => d.NO == 4)?.ULK == 0
                    && f11Unlocked.ERR == 0 && f31StillLocked.ERR != 0,
                    $"lock={d10001Locked.ERR}(q4003={q4003Before?.STT}/clr={q4003Before?.CLR}/pop={d10001Locked.POP?.Count}), f11Lock={f11Locked.ERR}, wp={wpBefore.API?.OPN}->{wpAfter.API?.OPN}, q4004={q4004Done}, f10Boss={f10Boss?.DF}, f11Unk={f11Unlocked.ERR}, f31Lock={f31StillLocked.ERR}");

                // 10D: Ch.4 -> Ch.5 progression, Flag 57, starter DF=24/25 gifts in Present Box, no Ch.6/7 leak
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 200004001 });
                await PostAoAsync<QuestTalkResponse>(http, baseUrl, "/aoserver/nat/api/home/npc/quest/Talk", ses, new NpcQuestTalkRequest { DF = 200004001 });
                var sumCh5 = await PostAoAsync<QuestSummaryResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Summary", ses);
                var hasCh5Main = sumCh5.API?.LIST.Any(q => q.DF == 100005001 && q.STT == (int)AoQuestState.Orderable) == true;
                var noCh6Leak = sumCh5.API?.LIST.All(q => q.DF < 100006000 || q.DF >= 200000000) == true;

                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100005001 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/quest2/Achieve", ses, new QuestAchieveRequest { DF = 100005001 });
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100005002 });
                await PostAoAsync<QuestTalkResponse>(http, baseUrl, "/aoserver/nat/api/home/npc/quest/Talk", ses, new NpcQuestTalkRequest { DF = 100005002 });
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100005003 });
                var d100001Info = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100001 });
                await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100001, NO = 1 });
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100005004 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/home/quest2/Achieve", ses, new QuestAchieveRequest { DF = 100005004 });
                await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 100005005 });
                await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                    new DungeonFloorCreateRequest { DF = 100001, NO = 5, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 4001, CNT = 1 }] } });
                var d100001F5 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100001, NO = 5 });
                var qa5No = d100001F5.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.NO ?? 0;
                await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", ses, new GimmickActivateRequest { GI = qa5No });
                var flagsAfterCh5 = await PostAoAsync<FlagInfoResponse>(http, baseUrl, "/aoserver/nat/api/com/flag/Info", ses, new FlagInfoRequest { DF = [57] });
                var homeAfterCh5 = await PostAoAsync<HomeEnterResponse>(http, baseUrl, "/aoserver/nat/api/home/Enter", ses);
                var pList = homeAfterCh5.PNT?.LIST ?? [];
                var hasTkt24Gift = pList.Any(p => p.ITEM is null && p.CHR is null && p.WTH?.Any(w => w.DF == 24 && w.CNT == 3) == true);
                var hasTkt25Gift = pList.Any(p => p.ITEM is null && p.CHR is null && p.WTH?.Any(w => w.DF == 25 && w.CNT == 2) == true);
                var d100002AfterCh5 = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100002 });
                var d100003AfterCh5 = await PostAoAsync<DungeonInfoResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/Info", ses, new DungeonIdRequest { DF = 100003 });
                var noCh6AfterCh5 = homeAfterCh5.QST?.LIST.All(q => q.DF < 100006000 || q.DF >= 200000000) ?? true;
                Check("10D Ch.4 -> Ch.5 progression, Container Flag 57, starter DF=24x3/DF=25x2 Present Box gifts (ITEM/CHR=null), FieldDungeon unlock, no Ch.6/7 leak",
                    hasCh5Main && noCh6Leak && d100001Info.ERR == 0
                    && d100001Info.API?.DTY.FirstOrDefault(d => d.NO == 2)?.ULK == 0
                    && d100001Info.API?.DTY.FirstOrDefault(d => d.NO == 2)?.QST.Any(q => q.DF == 200005012) == true
                    && flagsAfterCh5.API?.flags.FirstOrDefault(f => f.flag_df == 57)?.flag_vl == 1
                    && hasTkt24Gift && hasTkt25Gift
                    && d100002AfterCh5.ERR == 0 && d100003AfterCh5.ERR == 0
                    && noCh6AfterCh5,
                    $"ch5={hasCh5Main}, f57={flagsAfterCh5.API?.flags.FirstOrDefault(f => f.flag_df == 57)?.flag_vl}, g24={hasTkt24Gift}, g25={hasTkt25Gift}, d102={d100002AfterCh5.ERR}, d103={d100003AfterCh5.ERR}");

                // 10E: Official Exam 1x/day JST cooldown (Giveup & Clear), Present Box claim, Shop 908 intact + 909/910 ticket buy
                var ex1Start = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 400004001 });
                var ex1Giveup = await PostAoAsync<QuestGiveupResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Giveup", ses, new QuestGiveupRequest { DF = 400004001 });
                var ex1RetryFail = await PostAoAsync<QuestStartResponse>(http, baseUrl, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 400004001 });

                // Claim starter DF=24/25 presents
                var claimRes = await PostAoAsync<PresentReceiveResponse>(http, baseUrl, "/aoserver/nat/api/home/present/Receive", ses,
                    new PresentReceiveRequest { LIST = [.. pList.Select(p => new PresentIdRequest { ID = p.ID })] });
                var shopInfo = await PostAoAsync<ShopComInfoResponse>(http, baseUrl, "/aoserver/nat/api/home/shop/com/Info", ses);
                var tab9 = shopInfo.API?.CTG.FirstOrDefault(c => c.NO == 9)?.LIST ?? [];
                var has908 = tab9.Any(i => i.DF == 908);
                var has909 = tab9.Any(i => i.DF == 909 && i.ICON == 24);
                var has910 = tab9.Any(i => i.DF == 910 && i.ICON == 25);

                // Stop server briefly to seed Cole=500 directly in DB, then restart cleanly
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
                var db2 = new PlayerDatabase(dbPath);
                var st2 = JsonSerializer.Deserialize<PlayerGameState>(db2.GetStateJson(userId))!;
                st2.Wealth.LIST!.First(w => w.DF == 1).CHG!.GVN = 500;
                db2.SaveStateJson(userId, JsonSerializer.Serialize(st2));
                SqliteConnection.ClearAllPools();
                var (app2, ctx2, baseUrl2, _) = await StartTestServerAsync(dbPath, cfgDir, deleteExisting: false);
                try
                {
                    var buy909 = await PostAoAsync<ShopBuyResponse>(http, baseUrl2, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 909, SELLID = 909 });
                    var buy910 = await PostAoAsync<ShopBuyResponse>(http, baseUrl2, "/aoserver/nat/api/home/shop/com/Buy", ses, new ShopComBuyRequest { DF = 910, SELLID = 910 });

                    Check("10E Official Exam 1x/day JST cooldown on Giveup, Present claim (DF=24x3, DF=25x2), Shop tab 9 (908 intact + 909/910)",
                        ex1Start.ERR == 0 && ex1Giveup.ERR == 0 && ex1RetryFail.ERR != 0
                        && claimRes.ERR == 0 && Wth(claimRes.WTH, 24) >= 3 && Wth(claimRes.WTH, 25) >= 2
                        && has908 && has909 && has910
                        && buy909.ERR == 0 && buy910.ERR == 0
                        && Wth(buy910.WTH, 24) >= 4 && Wth(buy910.WTH, 25) >= 3,
                        $"ex1={ex1Start.ERR}/{ex1Giveup.ERR}/{ex1RetryFail.ERR}, tab9=({has908},{has909},{has910}), t24={Wth(buy910.WTH, 24)}, t25={Wth(buy910.WTH, 25)}");

                    // 10F: FieldDungeon 100002 & Ticket Quest 900000013 (spends 1 DF=24, spawns from SpawnList_10_101_Dun.txt, completes on finish)
                    var tkt24Before = Wth(buy910.WTH, 24);
                    var tqStart = await PostAoAsync<QuestStartResponse>(http, baseUrl2, "/aoserver/nat/api/home/quest2/Start", ses, new QuestStartRequest { DF = 900000013 });
                    var tkt24After = Wth(tqStart.WTH, 24);
                    var fdEnter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = 100002, NO = 1 });
                    var fdEnemy = fdEnter.API?.DGN?.ENS.FirstOrDefault(e => e.DF == 900000013);
                    var fdBStart = await PostAoAsync<BattleStartResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = fdEnemy?.NO ?? 1 });
                    var fdBFin = await PostAoAsync<BattleFinishResponse>(http, baseUrl2, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                        new BattleFinishRequest { BT = fdEnemy?.NO ?? 1, KD = [.. (fdBStart.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO })] });

                    Check("10F FieldDungeon 100002 SpawnList_10_101_Dun + Ticket Quest 900000013 (spend DF=24, battle & complete) + CatchAll==0",
                        tqStart.ERR == 0 && tkt24After == tkt24Before - 1
                        && fdEnter.ERR == 0 && fdEnemy is not null
                        && fdBStart.API?.ENM.Any(e => e.DF == 900000013) == true
                        && (fdBFin.QST?.LIST.Any(q => q.DF == 900000013) == true)
                        && ctx2.CatchAllCount == 0 && ctx.CatchAllCount == 0,
                        $"t24={tkt24Before}->{tkt24After}, fdEnemy={fdEnemy?.DF}, catchAll={ctx.CatchAllCount}/{ctx2.CatchAllCount}");

                    // 10G: Ch.4 QUEST_NO=0 OG typo regression (100004005), Cypha auto-migration, linear Ch.4 chain & Dungeon Reload/Enter quest boss injection
                    var cat = MasterQuestCatalog.Load(AoPathResolver.ResolveRepoOrEnvPath(app2.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"), repoRoot));
                    var m4001 = cat.QuestsByDf[100004001];
                    var m4005 = cat.QuestsByDf[100004005];
                    var m4006 = cat.QuestsByDf[100004006];

                    var migCr = await PostAoAsync<TitleUserCreateResponse>(http, baseUrl2, "/aoserver/nat/api/title/user/Create",
                        new SessionData { ID = 0, CNT = 1, CV = 31503 },
                        new CreateUserRequest { GUID = "ch4-mig-guid", PLAT = 2, CV = 31503 });
                    var migId = migCr.API!.USER.ID;
                    var migSes = new SessionData { ID = (int)migId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(http, baseUrl2, "/aoserver/nat/api/home/Enter", migSes);

                    await app2.StopAsync();
                    SqliteConnection.ClearAllPools();
                    var db3 = new PlayerDatabase(dbPath);
                    var mst = JsonSerializer.Deserialize<PlayerGameState>(db3.GetStateJson(migId))!;
                    foreach (var qdf in new[] { 100001001, 100002001, 100002002, 100002003, 100002004, 100002005, 100002006, 100002007, 100003001, 100003002, 100003003, 100003004, 200003001, 200003002, 200003003, 200003004, 200003005, 200003006 })
                        mst.ClearedQuestDfs.Add(qdf);
                    mst.Stats.KillsByEnemyKind[31] = 20;
                    mst.Stats.TotalGatherCount = 65;
                    mst.Stats.BattleWinCount = 37;
                    mst.Stats.TotalKillCount = 56;
                    mst.Alchemy.LV = 7;
                    // Simulate exact premature 100004005 (STT=3, CC=0, CLR=0) saved before hotfix
                    mst.Quests.RemoveAll(q => q.DF is >= 100004000 and < 100005000);
                    mst.Quests.Add(new QuestDetailData
                    {
                        DF = 100004005, CATEG = 1, STT = (int)AoQuestState.Ordering, STP = 2, CC = 0, CLR = 0,
                        ENM = [new QuestConditionsData { DF = 100004005, NOW = 0, BDR = 1 }]
                    });
                    db3.SaveStateJson(migId, JsonSerializer.Serialize(mst));
                    SqliteConnection.ClearAllPools();

                    var (app3, ctx3, baseUrl3, _) = await StartTestServerAsync(dbPath, cfgDir, deleteExisting: false);
                    try
                    {
                        var migHome = await PostAoAsync<HomeEnterResponse>(http, baseUrl3, "/aoserver/nat/api/home/Enter", migSes);
                        var migSum = await PostAoAsync<QuestSummaryResponse>(http, baseUrl3, "/aoserver/nat/api/home/quest2/Summary", migSes);
                        var migHas4005 = migSum.API?.LIST.Any(q => q.DF == 100004005) == true;
                        var mig4001 = migSum.API?.LIST.FirstOrDefault(q => q.DF == 100004001);

                        // Walk full linear Ch.4 chain via auto-chaining: 100004001 -> 002 -> 003 -> 004 -> 005 -> 006
                        await PostAoAsync<QuestStartResponse>(http, baseUrl3, "/aoserver/nat/api/home/quest2/Start", migSes, new QuestStartRequest { DF = 100004001 });
                        var t4001 = await PostAoAsync<QuestTalkResponse>(http, baseUrl3, "/aoserver/nat/api/home/npc/quest/Talk", migSes, new NpcQuestTalkRequest { DF = 100004001 });
                        var v4002 = await PostAoAsync<VillageInfoResponse>(http, baseUrl3, "/aoserver/nat/api/explore/village/Info", migSes, new VillageIdRequest { DF = 1 });
                        var d10001Ok = await PostAoAsync<DungeonInfoResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/Info", migSes, new DungeonIdRequest { DF = 10001 });
                        var e4003 = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/floor/Enter", migSes, new DungeonFloorRequest { DF = 10001, NO = 1 });

                        // 100004004 on 10001 5F -> complete 4001 gimmick -> auto-starts 100004005 -> floor/Reload MUST inject boss 100004005!
                        await PostAoAsync<ResponseDataCommon>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/floor/Create", migSes,
                            new DungeonFloorCreateRequest { DF = 10001, NO = 5, PI = new DungeonPosInfoData { GIM = [new DungeonPosCountData { POS = 4001, CNT = 1 }] } });
                        var f5Init = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/floor/Enter", migSes, new DungeonFloorRequest { DF = 10001, NO = 5 });
                        var f5QaNo = f5Init.API?.DGN?.GIM.FirstOrDefault(g => g.POS == 4001)?.NO ?? 0;
                        var f5QaDone = await PostAoAsync<GimmickActivateResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/gimmick/Activate", migSes, new GimmickActivateRequest { GI = f5QaNo });
                        var f5Reload = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/floor/Reload", migSes, new DungeonFloorRequest { DF = 10001, NO = 5 });
                        var f5BossSpot = f5Reload.API?.DGN?.ENS.FirstOrDefault(e => e.DF == 100004005);
                        var f5BStart = await PostAoAsync<BattleStartResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/battle/Start", migSes, new BattleStartRequest { BT = f5BossSpot?.NO ?? 0 });
                        var f5BFin = await PostAoAsync<BattleFinishResponse>(http, baseUrl3, "/aoserver/nat/api/explore/dungeon/battle/Finish", migSes,
                            new BattleFinishRequest { BT = f5BossSpot?.NO ?? 0, KD = [.. (f5BStart.API?.ENM ?? []).Select(e => new BattleKillEnemyRequest { NO = e.NO })] });
                        var v4006 = await PostAoAsync<VillageInfoResponse>(http, baseUrl3, "/aoserver/nat/api/explore/village/Info", migSes, new VillageIdRequest { DF = 1 });

                        // Verify 100005003 -> 100005004 immediate boss injection on EnterDungeonFloor(100001, 1)
                        var db4 = new PlayerDatabase(dbPath);
                        var mst2 = JsonSerializer.Deserialize<PlayerGameState>(db4.GetStateJson(migId))!;
                        mst2.ClearedQuestDfs.Add(100005001);
                        mst2.ClearedQuestDfs.Add(100005002);
                        mst2.ClearedQuestDfs.Add(200004001);
                        mst2.Quests.RemoveAll(q => q.DF is 100005003 or 100005004);
                        mst2.Quests.Add(new QuestDetailData
                        {
                            DF = 100005003, CATEG = 1, STT = (int)AoQuestState.Ordering, STP = 2, CC = 0, CLR = 0,
                            DUN = [new QuestConditionsData { DF = 100001, NOW = 0, BDR = 1 }]
                        });
                        db4.SaveStateJson(migId, JsonSerializer.Serialize(mst2));
                        SqliteConnection.ClearAllPools();

                        await app3.StopAsync();
                        var (app4, ctx4, baseUrl4, _) = await StartTestServerAsync(dbPath, cfgDir, deleteExisting: false);
                        try
                        {
                            var d100k1Enter = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl4, "/aoserver/nat/api/explore/dungeon/floor/Enter", migSes, new DungeonFloorRequest { DF = 100001, NO = 1 });
                            var ch5BossInjected = d100k1Enter.API?.DGN?.ENS.Any(e => e.DF == 100005004) == true;
                            var ch5q3Cleared = d100k1Enter.QST?.LIST.Any(q => q.DF == 100005003 && q.CLR == 1) == true;
                            var ch5q4Started = d100k1Enter.QST?.LIST.Any(q => q.DF == 100005004 && q.STT == (int)AoQuestState.Ordering) == true;

                            Check("10G Ch.4 QUEST_NO=0 fix (100004005), Cypha save auto-migration, linear auto-chain 001..006 & Dungeon Reload/Enter boss injection",
                                m4001.PrevQuestDf == 100003004 && m4005.PrevQuestDf == 100004004 && m4006.PrevQuestDf == 100004005 && m4005.QuestNo == 5
                                && migHome.ERR == 0 && !migHas4005 && mig4001 is { STT: (int)AoQuestState.Orderable }
                                && t4001.QST?.LIST.Any(q => q.DF == 100004002 && q.STT == (int)AoQuestState.Ordering) == true
                                && v4002.QST?.LIST.Any(q => q.DF == 100004003 && q.STT == (int)AoQuestState.Ordering) == true
                                && d10001Ok.ERR == 0
                                && e4003.QST?.LIST.Any(q => q.DF == 100004004 && q.STT == (int)AoQuestState.Ordering) == true
                                && f5QaDone.QST?.LIST.Any(q => q.DF == 100004005 && q.STT == (int)AoQuestState.Ordering) == true
                                && f5BossSpot is not null
                                && f5BFin.QST?.LIST.Any(q => q.DF == 100004006 && q.STT == (int)AoQuestState.Ordering) == true
                                && v4006.QST?.LIST.Any(q => q.DF == 100004006 && q.CLR == 1) == true
                                && ch5q3Cleared && ch5q4Started && ch5BossInjected
                                && ctx3.CatchAllCount == 0 && ctx4.CatchAllCount == 0,
                                $"prev=({m4001.PrevQuestDf},{m4005.PrevQuestDf},{m4006.PrevQuestDf}), qno5={m4005.QuestNo}, mig4005={migHas4005}, mig4001={mig4001?.STT}, f5Boss={f5BossSpot?.DF}, ch5=({ch5q3Cleared},{ch5q4Started},{ch5BossInjected})");
                        }
                        finally
                        {
                            await app4.StopAsync();
                            SqliteConnection.ClearAllPools();
                        }
                    }
                    finally
                    {
                        await app3.StopAsync();
                        SqliteConnection.ClearAllPools();
                    }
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
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

}
