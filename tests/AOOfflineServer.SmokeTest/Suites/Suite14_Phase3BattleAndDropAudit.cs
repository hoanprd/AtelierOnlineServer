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
    private static async Task RunPhase3BattleAndDropAuditSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 14: Phase 3 Battle, Spawn, Day/Night, Gather & Gimmick Full Audit (14A-14D) ---");
        var repoRoot = AoPathResolver.FindRepoRoot();
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_p3_bd_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var tempDb = Path.Combine(tempRoot, "p3_bd.db");
        var cfgDir = Path.Combine(repoRoot, "config");

        try
        {
            long userId;
            SessionData ses;
            string masterDataDir;
            {
                var (app0, _, url0, _) = await StartTestServerAsync(tempDb, cfgDir);
                masterDataDir = AoPathResolver.ResolveRepoOrEnvPath(app0.Configuration["AOServer:MasterDataDir"], "AO_MASTER_DATA_DIR", Path.Combine("data", "master"), repoRoot);
                try
                {
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                    var cr = await PostAoAsync<TitleUserCreateResponse>(http, url0, "/aoserver/nat/api/title/user/Create",
                        new SessionData { ID = 0, CNT = 1, CV = 31503 },
                        new CreateUserRequest { GUID = "phase3-bd-audit-guid", PLAT = 2, CV = 31503 });
                    userId = cr.API!.USER.ID;
                    ses = new SessionData { ID = (int)userId, CNT = 2, CV = 31503 };
                    await PostAoAsync<HomeEnterResponse>(http, url0, "/aoserver/nat/api/home/Enter", ses);
                }
                finally
                {
                    await app0.StopAsync();
                    SqliteConnection.ClearAllPools();
                }
            }

            void MutateDb(Action<PlayerGameState> mutate)
            {
                var db = new PlayerDatabase(tempDb);
                var st = JsonSerializer.Deserialize<PlayerGameState>(db.GetStateJson(userId))!;
                mutate(st);
                db.SaveStateJson(userId, JsonSerializer.Serialize(st));
                SqliteConnection.ClearAllPools();
            }

            MutateDb(st =>
            {
                var mCatSeed = MasterQuestCatalog.Load(masterDataDir);
                foreach (var q in mCatSeed.AllQuests)
                {
                    if (q.Categ == (int)AoQuestCategory.Main && q.Chapter <= 52)
                        st.ClearedQuestDfs.Add(q.Df);
                }
                foreach (var qdf in new[]
                {
                    100004003, 100005003, 100005005, 100010001, 100011003, 100015002, 100020002, 100021002,
                    100033001, 100034002, 100038001, 100041002, 100042002,
                    200003003, 200004002, 200005012, 200006002, 200010008, 200016006, 200016013, 200020003,
                    200026004, 200027003, 200028004, 200029001, 200031001, 200036002, 200042001
                })
                    st.ClearedQuestDfs.Add(qdf);

                st.UnlockedFlags[57] = 1;
                st.UnlockedFlags[59] = 1;
                st.Areas ??= new UnlockAreaListData();
                var areaList = (st.Areas.LIST ?? []).ToList();
                foreach (var aid in new[] { 1, 2, 3, 5, 6, 7, 10, 99, 101, 102, 106, 107 })
                {
                    if (areaList.All(a => a.DF != aid)) areaList.Add(new UnlockAreaInfoData { DF = aid });
                }
                st.Areas.LIST = [.. areaList];
                st.Alchemy.LV = 60;
                st.Party.MMB![0].LV = 80;
                st.Party.MMB![0].LVCAP = 99;
                st.Party.MMB![0].EXP = 5000000;
                st.DungeonProgress ??= [];
                foreach (var did in new[] { 10001, 20001, 30001, 30002, 50001, 60002, 70002, 70003, 70004, 100001, 1060003, 1070004, 8020001 })
                    st.DungeonProgress[did] = new DungeonProgressState { ReachedFloorMax = 50, UnlockedWayPoints = [1], UnlockedDifficulties = [1, 2, 3, 4] };
            });

            var (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, cfgDir, deleteExisting: false);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var cfg = ctx.ConfigStore.Current;
                var mCat = MasterQuestCatalog.Load(masterDataDir, cfg.QuestOverrides);

                // Load enemy.json strName / strDesc / eKind / iCategory for strict OG checks
                var enemyInfo = new Dictionary<int, (string Desc, int Kind, int Cat, bool IsBoss, int Size)>();
                var enJsonPath = Path.Combine(masterDataDir, "enemy.json");
                if (File.Exists(enJsonPath))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(enJsonPath));
                    foreach (var el in doc.RootElement.GetProperty("m_vList").EnumerateArray())
                    {
                        var df = el.GetProperty("DF").GetInt32();
                        var desc = el.TryGetProperty("strDesc", out var dEl) ? (dEl.GetString() ?? "") : "";
                        var kind = el.TryGetProperty("eKind", out var kEl) ? kEl.GetInt32() : 0;
                        var cat = el.TryGetProperty("iCategory", out var cEl) ? cEl.GetInt32() : 0;
                        var isBoss = el.TryGetProperty("bBoss", out var bEl) && bEl.GetInt32() != 0;
                        var size = el.TryGetProperty("eSize", out var sEl) ? sEl.GetInt32() : 0;
                        enemyInfo[df] = (desc, kind, cat, isBoss, size);
                    }
                }
                var itemNameToDf = new Dictionary<string, int>();
                var itJsonPath = Path.Combine(masterDataDir, "item.json");
                if (File.Exists(itJsonPath))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(itJsonPath));
                    foreach (var el in doc.RootElement.GetProperty("m_vList").EnumerateArray())
                    {
                        if (el.TryGetProperty("NAME", out var nEl) && nEl.GetString() is { Length: > 0 } nm && el.TryGetProperty("DF", out var dEl))
                            itemNameToDf.TryAdd(nm, dEl.GetInt32());
                    }
                }

                HashSet<int> GetExpectedEnemyDrops(int enemyDf)
                {
                    var direct = cfg.EnemyDropPools.Where(r => r.EnemyDf == enemyDf).Select(r => r.ItemDf).ToHashSet();
                    if (direct.Count > 0) return direct;
                    if (enemyInfo.TryGetValue(enemyDf, out var info))
                    {
                        var baseDf = cfg.EnemyDropPools.Select(r => r.EnemyDf).Distinct()
                            .Where(b => enemyInfo.TryGetValue(b, out var bi) && bi.Kind == info.Kind && bi.Cat == info.Cat && !bi.IsBoss)
                            .OrderBy(b => b).FirstOrDefault();
                        if (baseDf > 0)
                        {
                            var bp = cfg.EnemyDropPools.Where(r => r.EnemyDf == baseDf).Select(r => r.ItemDf).ToHashSet();
                            if (bp.Count > 0) return bp;
                        }
                    }
                    return [];
                }

                // 14A: FieldEnter + BattleStart + BattleFinish across ALL 9 Phase 3 Field Areas + 3 Area 7 Side Quests
                var areaFails = new List<string>();
                var areaBattleCount = 0;
                var phase3Areas = new[] { 2, 3, 5, 6, 7, 101, 102, 106, 107 };
                var fieldDataByArea = new Dictionary<int, FieldDataPayload>();
                var allDropsChecked = 0;

                foreach (var aid in phase3Areas)
                {
                    var fe = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = aid });
                    if (fe.ERR != 0 || fe.API is null)
                    {
                        areaFails.Add($"A{aid}:enterErr={fe.ERR}");
                        continue;
                    }
                    fieldDataByArea[aid] = fe.API;
                    var ens = fe.API.ENS ?? [];
                    var dfSet = ens.Select(e => e.DF).ToHashSet();

                    bool IsDayOnly(EnemySpotData e) => e.OC_00 == 0 && e.OC_12 == 1;
                    bool IsNightOnly(EnemySpotData e) => e.OC_00 == 1 && e.OC_12 == 0;
                    bool Is24x7(EnemySpotData e) => e.OC_00 == 1 && e.OC_12 == 1;

                    if (aid == 3)
                    {
                        if (dfSet.Contains(1903)) areaFails.Add("A3:hasInvalid1903");
                        if (!ens.Where(e => e.DF == 405).All(IsDayOnly)) areaFails.Add("A3:405notDay");
                        if (!ens.Where(e => e.DF is 1901 or 301).All(IsNightOnly)) areaFails.Add("A3:1901/301notNight");
                        if (!ens.Where(e => e.POS is >= 20001 and <= 29999).All(e => e.LV == 22)) areaFails.Add("A3:st2Lv!=22");
                    }
                    else if (aid == 5)
                    {
                        if (!ens.Where(e => e.POS is >= 102001 and <= 199999).All(e => e.LV == 28)) areaFails.Add("A5:st1Lv!=28");
                        if (!ens.Where(e => e.POS is >= 202001 and <= 299999).All(e => e.LV == 33)) areaFails.Add("A5:st2Lv!=33");
                        if (!ens.Where(e => e.DF == 402).All(IsDayOnly)) areaFails.Add("A5:402notDay");
                        if (!ens.Where(e => e.DF == 102).All(IsNightOnly)) areaFails.Add("A5:102notNight");
                    }
                    else if (aid == 6)
                    {
                        if (!ens.Where(e => e.POS is >= 102001 and <= 199999).All(e => e.LV == 38)) areaFails.Add("A6:st1Lv!=38");
                        if (!ens.Where(e => e.POS is >= 202001 and <= 299999).All(e => e.LV == 44)) areaFails.Add("A6:st2Lv!=44");
                        if (!ens.Where(e => e.POS is >= 302001 and <= 399999).All(e => e.LV == 50)) areaFails.Add("A6:st3Lv!=50");
                        if (!ens.Where(e => e.DF == 401).All(IsDayOnly)) areaFails.Add("A6:401notDay");
                        if (!ens.Where(e => e.DF == 1901).All(IsNightOnly)) areaFails.Add("A6:1901notNight");
                    }
                    else if (aid == 7)
                    {
                        var exp7 = new HashSet<int> { 102, 1505, 1902, 3123 };
                        if (!dfSet.SetEquals(exp7)) areaFails.Add($"A7:dfs=[{string.Join(",", dfSet.OrderBy(x => x))}]");
                        if (!ens.Where(e => e.DF is 3123 or 1505 or 1902).All(Is24x7)) areaFails.Add("A7:3123/1505/1902not24x7");
                        if (!ens.Where(e => e.DF == 102).All(IsNightOnly)) areaFails.Add("A7:102notNight");
                        if (!ens.Where(e => e.POS is >= 102001 and <= 199999).All(e => e.LV == 52)) areaFails.Add("A7:st1Lv!=52");
                        if (!ens.Where(e => e.POS is >= 202001 and <= 299999).All(e => e.LV == 58)) areaFails.Add("A7:st2Lv!=58");
                        if (!ens.Where(e => e.POS is >= 302001 and <= 399999).All(e => e.LV == 64)) areaFails.Add("A7:st3Lv!=64");
                    }
                    else if (aid == 101)
                    {
                        var mp = ens.Where(e => e.DF == 1003112).OrderBy(e => e.POS).ToList();
                        if (!mp.Select(e => e.POS).SequenceEqual([12024, 12025, 12040])) areaFails.Add("A101:1003112pos");
                        if (!ens.Where(e => e.DF == 1000401).All(IsDayOnly)) areaFails.Add("A101:1000401notDay");
                        if (!ens.Where(e => e.DF == 1000301).All(IsNightOnly)) areaFails.Add("A101:1000301notNight");
                    }
                    else if (aid == 102)
                    {
                        var exp102 = new HashSet<int> { 1000301, 1000404, 1000801, 1003101, 1003102 };
                        if (!dfSet.SetEquals(exp102)) areaFails.Add($"A102:dfs=[{string.Join(",", dfSet.OrderBy(x => x))}]");
                        if (!ens.Where(e => e.DF == 1000404).All(IsDayOnly)) areaFails.Add("A102:1000404notDay");
                        if (!ens.Where(e => e.DF == 1000301).All(IsNightOnly)) areaFails.Add("A102:1000301notNight");
                    }
                    else if (aid == 106)
                    {
                        if (!ens.Where(e => e.POS is >= 102001 and <= 199999).All(e => e.LV == 68)) areaFails.Add("A106:st1Lv!=68");
                        if (!ens.Where(e => e.POS is >= 202001 and <= 299999).All(e => e.LV == 70)) areaFails.Add("A106:st2Lv!=70");
                        if (!ens.Where(e => e.POS is >= 302001 and <= 399999).All(e => e.LV == 72)) areaFails.Add("A106:st3Lv!=72");
                        if (!ens.Where(e => e.DF == 1000401).All(IsDayOnly)) areaFails.Add("A106:1000401notDay");
                        if (!ens.Where(e => e.DF == 1001901).All(IsNightOnly)) areaFails.Add("A106:1001901notNight");
                    }
                    else if (aid == 107)
                    {
                        var exp107 = new HashSet<int> { 1000102, 1001505, 1001902, 1003123 };
                        if (!dfSet.SetEquals(exp107)) areaFails.Add($"A107:dfs=[{string.Join(",", dfSet.OrderBy(x => x))}]");
                        if (!ens.Where(e => e.DF is 1003123 or 1001505 or 1001902).All(Is24x7)) areaFails.Add("A107:3123/1505/1902not24x7");
                        if (!ens.Where(e => e.DF == 1000102).All(IsNightOnly)) areaFails.Add("A107:1000102notNight");
                        if (!ens.Where(e => e.POS is >= 102001 and <= 199999).All(e => e.LV == 72)) areaFails.Add("A107:st1Lv!=72");
                        if (!ens.Where(e => e.POS is >= 202001 and <= 299999).All(e => e.LV == 74)) areaFails.Add("A107:st2Lv!=74");
                        if (!ens.Where(e => e.POS is >= 302001 and <= 399999).All(e => e.LV == 76)) areaFails.Add("A107:st3Lv!=76");
                    }

                    // Run 5 real battles per area (always hitting 1003112 on Area 101 + diverse enemy DFs)
                    var spotsToFight = ens.GroupBy(e => e.DF).Select(g => g.First()).Take(5).ToList();
                    while (spotsToFight.Count < 5 && ens.Length > 0)
                        spotsToFight.Add(ens[spotsToFight.Count % ens.Length]);

                    foreach (var leadSpot in spotsToFight)
                    {
                        var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = leadSpot.NO });
                        var wave = bs.API?.ENM ?? [];
                        if (bs.ERR != 0 || wave.Length == 0)
                        {
                            areaFails.Add($"A{aid}/S{leadSpot.NO}:bsErr={bs.ERR},w={wave.Length}");
                            continue;
                        }
                        if (wave.Any(e => (e.SPEC?.HP ?? 0) <= 0)) areaFails.Add($"A{aid}/S{leadSpot.NO}:zeroHP");
                        if (leadSpot.DF == 1003112 && (wave.Length != 1 || wave[0].DR != 3))
                            areaFails.Add($"A101/1003112:w={wave.Length},dr={wave[0].DR}");
                        if (leadSpot.DF != 1003112 && wave.Length is < 1 or > 3)
                            areaFails.Add($"A{aid}/S{leadSpot.NO}:badWave={wave.Length}");

                        // Verify 24/7 lead never pulls day-only/night-only companion
                        if (Is24x7(leadSpot))
                        {
                            foreach (var comp in wave.Skip(1))
                            {
                                var compRule = cfg.FieldEnemyZones.FirstOrDefault(z => z.AreaId == aid && !z.Disabled && z.EnemyDf == comp.DF && z.TimeMask12.Length >= 12);
                                if (compRule is not null && compRule.TimeMask12.Contains('0'))
                                    areaFails.Add($"A{aid}:24x7({leadSpot.DF})pulledTimed({comp.DF})");
                            }
                        }

                        var fin = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                            new BattleFinishRequest { BT = leadSpot.NO, KD = wave.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
                        if (fin.ERR != 0 || (fin.API?.EXP ?? 0) <= 0)
                            areaFails.Add($"A{aid}/S{leadSpot.NO}:finErr={fin.ERR},exp={fin.API?.EXP}");

                        var unionExpected = wave.SelectMany(e => GetExpectedEnemyDrops(e.DF)).ToHashSet();
                        foreach (var rckItem in fin.INV_ADD?.RCK ?? [])
                        {
                            if (unionExpected.Count > 0 && !unionExpected.Contains(rckItem.DF))
                                areaFails.Add($"A{aid}/S{leadSpot.NO}:unexpectedDrop={rckItem.DF}");
                            allDropsChecked++;
                        }
                        areaBattleCount++;
                    }
                }

                // Test 3 Area 7 Side Quests advance NOW > 0 from ground snow enemies (3123 / 1902 / 1505)
                var a7SideFail = new List<string>();
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
                MutateDb(st =>
                {
                    st.Quests.RemoveAll(q => q.DF is 200038005 or 200039004 or 200041005);
                    foreach (var qdf in new[] { 200038005, 200039004, 200041005 })
                    {
                        st.ClearedQuestDfs.Remove(qdf);
                        st.Quests.Add(MasterQuestCatalog.BuildQuestDetail(mCat.QuestsByDf[qdf], (int)AoQuestState.Ordering, (int)AoQuestStep.TryTarget));
                    }
                });
                (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, cfgDir, deleteExisting: false);
                var fe7q = await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = 7 });
                foreach (var (targetDf, qdf) in new[] { (3123, 200038005), (1902, 200039004), (1505, 200041005) })
                {
                    var sp7 = fe7q.API?.ENS.FirstOrDefault(e => e.DF == targetDf);
                    if (sp7 is null) { a7SideFail.Add($"noSpot:{targetDf}"); continue; }
                    var bs7 = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Start", ses, new BattleStartRequest { BT = sp7.NO });
                    var w7 = bs7.API?.ENM ?? [];
                    await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/battle/Finish", ses,
                        new BattleFinishRequest { BT = sp7.NO, KD = w7.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
                    var db7 = new PlayerDatabase(tempDb);
                    var st7 = JsonSerializer.Deserialize<PlayerGameState>(db7.GetStateJson(userId)!)!;
                    SqliteConnection.ClearAllPools();
                    var qObj = st7.Quests.FirstOrDefault(q => q.DF == qdf);
                    if ((qObj?.ENM?.FirstOrDefault()?.NOW ?? 0) <= 0) a7SideFail.Add($"q{qdf}:now={qObj?.ENM?.FirstOrDefault()?.NOW}");
                }

                Check("14A All 9 Phase 3 Field Areas (spawn sets, Day/Night, Lv, 1003112 solo+rare, 45+ battles & drops, Area 7 Side Quests)",
                    areaFails.Count == 0 && a7SideFail.Count == 0 && areaBattleCount >= 45,
                    $"battles={areaBattleCount}, dropsChecked={allDropsChecked}, areaFails=[{string.Join(";", areaFails.Take(8))}], a7Q=[{string.Join(",", a7SideFail)}]");

                // 14B: Phase 3 Dungeons BattleStart + BattleFinish (normal wave + boss solo)
                var dgnChecks = new (int Did, int Floor, bool TestBoss)[]
                {
                    (30001, 1, false), (30002, 10, true), (50001, 10, true), (60002, 10, true),
                    (70002, 10, true), (70003, 5, false), (70004, 1, false),
                    (1060003, 1, false), (1070004, 1, false), (8020001, 5, true)
                };
                await app.StopAsync();
                SqliteConnection.ClearAllPools();
                MutateDb(st =>
                {
                    st.ClearedQuestDfs.Remove(850001001);
                    st.Quests.RemoveAll(q => q.DF == 850001001);
                    st.Quests.Add(MasterQuestCatalog.BuildQuestDetail(mCat.QuestsByDf[850001001], (int)AoQuestState.Ordering, (int)AoQuestStep.TryTarget));
                });
                (app, ctx, baseUrl, _) = await StartTestServerAsync(tempDb, cfgDir, deleteExisting: false);
                var dgnFails = new List<string>();
                var dgnBattles = 0;
                foreach (var (did, flr, testBoss) in dgnChecks)
                {
                    var fc = await PostAoAsync<ResponseDataCommon>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Create", ses,
                        new DungeonFloorCreateRequest { DF = did, NO = flr, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2001, CNT = 2 }] } });
                    var feD = await PostAoAsync<DungeonFieldDataResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses, new DungeonFloorRequest { DF = did, NO = flr });
                    if (fc.ERR != 0 || feD.ERR != 0 || feD.API?.DGN is null)
                    {
                        dgnFails.Add($"D{did}/{flr}:enter={fc.ERR}/{feD.ERR}");
                        continue;
                    }
                    var dEns = feD.API.DGN.ENS ?? [];
                    var normSpot = dEns.FirstOrDefault(e =>
                        e.POS is not (2997 or 2998 or 2999 or 2006 or 402007 or 502007 or 850000000 or 850000001)
                        && (!enemyInfo.TryGetValue(e.DF, out var info) || (!info.IsBoss && info.Size < 2)));
                    if (normSpot is not null)
                    {
                        var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = normSpot.NO });
                        var w = bs.API?.ENM ?? [];
                        if (bs.ERR != 0 || w.Length is < 1 or > 3) dgnFails.Add($"D{did}/{flr}:normWave={w.Length}/err={bs.ERR}");
                        else
                        {
                            var fin = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                                new BattleFinishRequest { BT = normSpot.NO, KD = w.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
                            if (fin.ERR != 0 || (fin.API?.EXP ?? 0) <= 0) dgnFails.Add($"D{did}/{flr}:normFin={fin.ERR}/{fin.API?.EXP}");
                            dgnBattles++;
                        }
                    }
                    if (testBoss)
                    {
                        var bossSpot = dEns.FirstOrDefault(e => e.POS is >= 2997 and <= 2999 || e.POS is 2006 or 402007 or 502007 or 850000000 or 850000001 || (enemyInfo.TryGetValue(e.DF, out var bi) && bi.IsBoss));
                        if (bossSpot is null) dgnFails.Add($"D{did}/{flr}:noBossSpot");
                        else
                        {
                            var bs = await PostAoAsync<BattleStartResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Start", ses, new BattleStartRequest { BT = bossSpot.NO });
                            var w = bs.API?.ENM ?? [];
                            if (bs.ERR != 0 || w.Length != 1) dgnFails.Add($"D{did}/{flr}:bossWave={w.Length}/err={bs.ERR}");
                            else
                            {
                                var fin = await PostAoAsync<BattleFinishResponse>(http, baseUrl, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses,
                                    new BattleFinishRequest { BT = bossSpot.NO, KD = w.Select(e => new BattleKillEnemyRequest { NO = e.NO }).ToArray() });
                                if (fin.ERR != 0 || (fin.API?.EXP ?? 0) <= 0) dgnFails.Add($"D{did}/{flr}:bossFin={fin.ERR}/{fin.API?.EXP}");
                                dgnBattles++;
                            }
                        }
                    }
                }
                Check("14B All Phase 3 Dungeons (30001/30002/50001/60002/70002/70003/70004/1060003/1070004/8020001) normal & boss battles",
                    dgnFails.Count == 0 && dgnBattles >= 12,
                    $"battles={dgnBattles}, fails=[{string.Join(";", dgnFails)}]");

                // 14C: Gather SpotKind coverage + live spot/Pick (Egg/Grape) + live gimmick/Activate (break/Break_Rock/GrowthBomb/IceBomb/tree)
                var (_, _, unpackSpawnDir) = ResolveSmokeAssetDirs(repoRoot);
                var missingSpotKinds = new List<string>();
                var gatherKindSpots = new Dictionary<(int Area, int Kind), int>();
                var gimmickSpots = new List<(int Area, int Pos, string Keyword, HashSet<int> AllowedItems)>();
                var aliasMap = new Dictionary<int, int> { [3] = 17, [17] = 3, [2] = 16, [16] = 2, [1] = 15, [15] = 1, [5] = 20, [20] = 5 };

                if (Directory.Exists(unpackSpawnDir))
                {
                    var mapInfoPath = Path.Combine(masterDataDir, "mapInfo.json");
                    var groundStages = new List<(int Area, int Stage)>();
                    using (var doc = JsonDocument.Parse(File.ReadAllText(mapInfoPath)))
                    {
                        foreach (var el in doc.RootElement.GetProperty("List").EnumerateArray())
                        {
                            var a = el.GetProperty("iAreaID").GetInt32();
                            var d = el.GetProperty("iDungeonID").GetInt32();
                            var s = el.GetProperty("iStageID").GetInt32();
                            if (d == 0 && a is 1 or 2 or 3 or 5 or 6 or 7 or 10 or 101 or 102 or 106 or 107)
                                groundStages.Add((a, s));
                        }
                    }
                    foreach (var (a, s) in groundStages)
                    {
                        var spFile = Path.Combine(unpackSpawnDir, $"SpawnList_{a:00}_{s:000}.txt");
                        if (!File.Exists(spFile)) continue;
                        var areaKinds = cfg.GatherDropPools.Where(g => g.AreaId == a).Select(g => g.SpotKind).ToHashSet();
                        var areaGimRows = cfg.GimmickDropPools.Where(g => g.AreaId == a && !g.PrefabKeyword.Equals("Taru", StringComparison.OrdinalIgnoreCase)).ToList();
                        var seen = new HashSet<(int, int)>();
                        foreach (var raw in File.ReadAllText(spFile).Split('\n'))
                        {
                            var cols = raw.Trim().Split(',');
                            if (cols.Length < 10 || !int.TryParse(cols[0].Trim(), out var pos) || !int.TryParse(cols[1].Trim(), out var stype)) continue;
                            if (!seen.Add((stype, pos))) continue;
                            var meta = cols[9].Trim();
                            if (stype == 4)
                            {
                                var segs = meta.Split('/');
                                if (int.TryParse(segs[0], out var kind))
                                {
                                    gatherKindSpots.TryAdd((a, kind), pos);
                                    if (!areaKinds.Contains(kind) && !(aliasMap.TryGetValue(kind, out var ak) && areaKinds.Contains(ak)))
                                        missingSpotKinds.Add($"A{a}:kind={kind}");
                                }
                            }
                            else if (stype == 9)
                            {
                                var match = areaGimRows.FirstOrDefault(r => meta.Contains(r.PrefabKeyword, StringComparison.OrdinalIgnoreCase));
                                if (match is not null && gimmickSpots.All(x => x.Area != a || !x.Keyword.Equals(match.PrefabKeyword, StringComparison.OrdinalIgnoreCase)))
                                {
                                    var allowed = areaGimRows.Where(r => r.PrefabKeyword.Equals(match.PrefabKeyword, StringComparison.OrdinalIgnoreCase)).Select(r => r.ItemDf).ToHashSet();
                                    gimmickSpots.Add((a, pos, match.PrefabKeyword, allowed));
                                }
                            }
                        }
                    }
                }

                var pickGimFails = new List<string>();
                foreach (var (a, kind, allowed) in new (int, int, HashSet<int>)[]
                {
                    (3, 12, [10130001, 10150001]),
                    (101, 12, [10130001, 10150001]),
                    (102, 12, [10130001, 10150001]),
                    (102, 11, [10220004, 10220005]),
                })
                {
                    if (!gatherKindSpots.TryGetValue((a, kind), out var spPos)) { pickGimFails.Add($"noSpot:A{a}/K{kind}"); continue; }
                    await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = a });
                    var pk = await PostAoAsync<SpotPickResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/spot/Pick", ses, new SpotPickRequest { PP = spPos, US = 0 });
                    var got = (pk.INV_ADD?.RCK ?? []).Select(x => x.DF).ToList();
                    if (pk.ERR != 0 || got.Count == 0 || got.Any(id => !allowed.Contains(id)))
                        pickGimFails.Add($"pick:A{a}/K{kind}->{string.Join(",", got)}");
                }

                foreach (var (a, pos, kw, allowed) in gimmickSpots)
                {
                    await PostAoAsync<FieldEnterResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/Enter", ses, new ExploreFieldEnterRequest { DF = a });
                    var gm = await PostAoAsync<GimmickActivateResponse>(http, baseUrl, "/aoserver/nat/api/explore/field/gimmick/Activate", ses, new GimmickActivateRequest { GI = pos, ITEM = 0 });
                    var got = (gm.INV_ADD?.RCK ?? []).Select(x => x.DF).ToList();
                    if (gm.ERR != 0 || got.Count == 0 || got.Any(id => !allowed.Contains(id)))
                        pickGimFails.Add($"gim:A{a}/{kw}({pos})->{string.Join(",", got)}");
                }

                Check("14C Gather SpotKinds (0 missing incl Egg/Grape) & live SpotPick + GimmickActivate across Areas 3/6/7/101/102/106/107",
                    missingSpotKinds.Count == 0 && pickGimFails.Count == 0 && gimmickSpots.Count >= 10,
                    $"missingKinds=[{string.Join(",", missingSpotKinds)}], gimTested={gimmickSpots.Count}, fails=[{string.Join(";", pickGimFails)}]");

                // 14D: OG EnemyDropPool strDesc purity (3111 -> 10330003 only, 1003112 ForceRareChest=1), no invalid FieldEnemyZones EnemyDF
                var r3111 = cfg.EnemyDropPools.Where(r => r.EnemyDf == 3111).ToList();
                var r1003112 = cfg.EnemyDropPools.Where(r => r.EnemyDf == 1003112).ToList();
                var badZones = cfg.FieldEnemyZones
                    .Where(z => z.EnemyDf > 0 && !enemyInfo.ContainsKey(z.EnemyDf))
                    .Select(z => $"A{z.AreaId}:{z.EnemyDf}")
                    .ToList();
                var descMisses = new List<string>();
                foreach (var grp in cfg.EnemyDropPools.GroupBy(r => r.EnemyDf))
                {
                    if (!enemyInfo.TryGetValue(grp.Key, out var info) || string.IsNullOrEmpty(info.Desc)) continue;
                    var matches = System.Text.RegularExpressions.Regex.Matches(info.Desc, "「([^」]+)」");
                    var ogIds = matches.Select(m => m.Groups[1].Value).Where(itemNameToDf.ContainsKey).Select(nm => itemNameToDf[nm]).ToHashSet();
                    if (ogIds.Count == 0) continue;
                    var poolIds = grp.Select(r => r.ItemDf).ToHashSet();
                    if (ogIds.Any(id => !poolIds.Contains(id)))
                        descMisses.Add($"miss:{grp.Key}");
                }
                Check("14D Drop purity (3111={10330003} rare, 1003112 rare, 0 invalid FieldEnemyZone DF, 0 missing strDesc drops, CatchAll==0)",
                    r3111.Count == 1 && r3111[0].ItemDf == 10330003 && r3111[0].IsRare && r3111[0].ForceRareChest
                    && r1003112.Count == 1 && r1003112[0].IsRare && r1003112[0].ForceRareChest
                    && badZones.Count == 0 && descMisses.Count == 0 && ctx.CatchAllCount == 0,
                    $"3111=[{string.Join(",", r3111.Select(r => r.ItemDf))}], badZones=[{string.Join(",", badZones)}], descMiss=[{string.Join(",", descMisses)}], catchAll={ctx.CatchAllCount}");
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
