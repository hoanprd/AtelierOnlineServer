using System.Text;
using System.Text.Json;
using AOOfflineServer.Config;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Game;
using AOOfflineServer.Protocol;
using Microsoft.Data.Sqlite;

namespace AOOfflineServer.SmokeTest;

internal static partial class Program
{
    private static async Task RunArchitectureAndWalAuditSuiteAsync()
    {
        Console.WriteLine("\n--- Suite 20: Architecture DAG, SQLite WAL/FK, DI Isolation, Concurrency & CSV Externalization ---");
        var tempRoot = Path.Combine(Path.GetTempPath(), $"ao_smoke_s20_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            // 20A: SQLite WAL mode, schema user_version >= 1, foreign_keys ON, ON DELETE CASCADE
            var walDbPath = Path.Combine(tempRoot, "wal_fk.db");
            using (var db = new PlayerDatabase(walDbPath))
            {
                var mode = db.GetJournalMode();
                var schemaVer = db.GetSchemaVersion();
                var acc = db.CreateAccount("WalFkTest", "TestHero", setActive: true);
                db.MarkTutorialFinished(acc.Id, 1);
                db.MarkTutorialFinished(acc.Id, 5);
                var tutosBefore = db.GetCompletedTutorialDfs(acc.Id);

                int fkPragma;
                using (var conn = new SqliteConnection($"Data Source={walDbPath};Default Timeout=5"))
                {
                    conn.Open();
                    using var fkCmd = conn.CreateCommand();
                    fkCmd.CommandText = "PRAGMA foreign_keys = ON; PRAGMA foreign_keys;";
                    fkPragma = Convert.ToInt32(fkCmd.ExecuteScalar());
                }

                var deleted = db.DeleteAccount(acc.Id);
                long orphanTutos;
                using (var conn = new SqliteConnection($"Data Source={walDbPath};Default Timeout=5"))
                {
                    conn.Open();
                    using var cntCmd = conn.CreateCommand();
                    cntCmd.CommandText = "SELECT COUNT(*) FROM player_tutorials WHERE player_id = $id";
                    cntCmd.Parameters.AddWithValue("$id", acc.Id);
                    orphanTutos = Convert.ToInt64(cntCmd.ExecuteScalar());
                }

                Check("20A SQLite WAL mode, schema user_version >= 1, foreign_keys ON & ON DELETE CASCADE",
                    mode.Equals("wal", StringComparison.OrdinalIgnoreCase)
                    && schemaVer >= 1
                    && fkPragma == 1
                    && tutosBefore.Count == 2
                    && deleted
                    && orphanTutos == 0,
                    $"journal={mode}, ver={schemaVer}, fk={fkPragma}, tutosBefore={tutosBefore.Count}, orphans={orphanTutos}");
            }

            // 20B: Dual-instance PlayerDatabase concurrency (Server + Launcher) + online BackupToFile
            var sharedDbPath = Path.Combine(tempRoot, "shared_dual.db");
            var backupDbPath = Path.Combine(tempRoot, "shared_backup.db");
            var importDbPath = Path.Combine(tempRoot, "shared_import.db");
            using (var dbServer = new PlayerDatabase(sharedDbPath))
            using (var dbLauncher = new PlayerDatabase(sharedDbPath))
            {
                var p1 = dbLauncher.CreateAccount("DualA", "Alice", setActive: true);
                var p2 = dbLauncher.CreateAccount("DualB", "Bob", setActive: false);
                dbServer.SaveStateJson(p1.Id, "{\"ProfileComment\":\"InitA\"}");
                dbServer.SaveStateJson(p2.Id, "{\"ProfileComment\":\"InitB\"}");

                var concurrencyErrs = new List<Exception>();
                var tasks = Enumerable.Range(0, 16).Select(i => Task.Run(() =>
                {
                    try
                    {
                        if (i % 3 == 0)
                        {
                            dbServer.BumpSession(p1.Id);
                            _ = dbServer.GetStateJson(p1.Id);
                            dbServer.SaveStateJson(p1.Id, $"{{\"ProfileComment\":\"Srv{i}\"}}");
                        }
                        else if (i % 3 == 1)
                        {
                            _ = dbLauncher.ListAccounts();
                            var pkg = dbLauncher.ExportAccountSave(p2.Id);
                            if (pkg is not null)
                                dbLauncher.RenameAccountLabel(p2.Id, $"DualB_{i}");
                        }
                        else
                        {
                            dbLauncher.BackupToFile(backupDbPath);
                        }
                    }
                    catch (Exception ex)
                    {
                        lock (concurrencyErrs) concurrencyErrs.Add(ex);
                    }
                })).ToArray();
                await Task.WhenAll(tasks);

                var pkgFinal = dbLauncher.ExportAccountSave(p1.Id);
                using var dbBackup = new PlayerDatabase(backupDbPath);
                using var dbImport = new PlayerDatabase(importDbPath);
                var imported = pkgFinal is not null ? dbImport.ImportAccountSave(pkgFinal, setActive: true) : null;

                Check("20B Dual-instance PlayerDatabase concurrent R/W/Export/Import + online BackupToFile (0 SQLITE_BUSY)",
                    concurrencyErrs.Count == 0
                    && dbBackup.ListAccounts().Count == 2
                    && imported is not null
                    && dbImport.ListAccounts().Count == 1,
                    $"errs={concurrencyErrs.Count}, bkpCount={dbBackup.ListAccounts().Count}, impOk={imported is not null}");
            }

            // 20C: DI isolation — two concurrent AoServerApp instances (jp vs en) with zero static singletons
            var dbJp = Path.Combine(tempRoot, "di_jp.db");
            var dbEn = Path.Combine(tempRoot, "di_en.db");
            var (appJp, ctxJp) = AoServerApp.Build(
                [],
                configOverrides: new Dictionary<string, string?>
                {
                    ["AOServer:DatabasePath"] = dbJp,
                    ["AOServer:Language"] = "jp",
                    ["AOServer:AutoReloadConfig"] = "false",
                    ["AOServer:VerboseLogging"] = "false",
                    ["Logging:LogLevel:Default"] = "Error"
                },
                listenUrlOverride: "http://127.0.0.1:0",
                skipAssetStoreInit: true);
            var (appEn, ctxEn) = AoServerApp.Build(
                [],
                configOverrides: new Dictionary<string, string?>
                {
                    ["AOServer:DatabasePath"] = dbEn,
                    ["AOServer:Language"] = "en",
                    ["AOServer:AutoReloadConfig"] = "false",
                    ["AOServer:VerboseLogging"] = "false",
                    ["Logging:LogLevel:Default"] = "Error"
                },
                listenUrlOverride: "http://127.0.0.1:0",
                skipAssetStoreInit: true);

            await appJp.StartAsync();
            await appEn.StartAsync();
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var urlJp = appJp.Urls.First().TrimEnd('/');
                var urlEn = appEn.Urls.First().TrimEnd('/');

                var anon = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var cJp = await PostAoAsync<TitleUserCreateResponse>(http, urlJp, "/aoserver/nat/api/title/user/Create", anon,
                    new CreateUserRequest { GUID = "di-iso-jp-0001", PLAT = 2, CV = 31503 });
                var cEn = await PostAoAsync<TitleUserCreateResponse>(http, urlEn, "/aoserver/nat/api/title/user/Create", anon,
                    new CreateUserRequest { GUID = "di-iso-en-0002", PLAT = 2, CV = 31503 });

                var sesJp = new SessionData { ID = (int)cJp.API!.USER.ID, CNT = 2, CV = 31503 };
                var sesEn = new SessionData { ID = (int)cEn.API!.USER.ID, CNT = 2, CV = 31503 };

                var shopJp = await PostAoAsync<ShopComInfoResponse>(http, urlJp, "/aoserver/nat/api/home/shop/com/Info", sesJp);
                var shopEn = await PostAoAsync<ShopComInfoResponse>(http, urlEn, "/aoserver/nat/api/home/shop/com/Info", sesEn);
                var tabJp = shopJp.API?.CTG?.FirstOrDefault()?.NAME ?? string.Empty;
                var tabEn = shopEn.API?.CTG?.FirstOrDefault()?.NAME ?? string.Empty;

                Check("20C DI Isolation: concurrent JP & EN AoServerApp instances share zero mutable singletons",
                    !ReferenceEquals(ctxJp.ConfigStore, ctxEn.ConfigStore)
                    && !ReferenceEquals(ctxJp.Localization, ctxEn.Localization)
                    && ctxJp.Localization.ActiveLanguage == "jp"
                    && ctxEn.Localization.ActiveLanguage == "en"
                    && tabJp != tabEn
                    && !string.IsNullOrEmpty(tabJp)
                    && !string.IsNullOrEmpty(tabEn),
                    $"tabJp='{tabJp}', tabEn='{tabEn}'");

                // 20D: Per-player lock concurrency (20 parallel tasks across Player A & Player B)
                var accA = ctxJp.Db.CreateAccount("LockA", "HeroA", setActive: true);
                var accB = ctxJp.Db.CreateAccount("LockB", "HeroB", setActive: false);
                var lockErrs = new List<Exception>();
                var lockTasks = Enumerable.Range(0, 20).Select(i => Task.Run(() =>
                {
                    try
                    {
                        var isA = i % 2 == 0;
                        var acc = isA ? accA : accB;
                        _ = ctxJp.StateSvc.EnterHome(acc);
                        _ = ctxJp.StateSvc.GetQuestSummary(acc);
                        _ = ctxJp.StateSvc.GetParty(acc);
                        _ = ctxJp.StateSvc.UpdateProfileComment(acc, isA ? $"A_{i}" : $"B_{i}");
                    }
                    catch (Exception ex)
                    {
                        lock (lockErrs) lockErrs.Add(ex);
                    }
                })).ToArray();
                await Task.WhenAll(lockTasks);

                var infoA = ctxJp.StateSvc.GetPlayerInfo(accA);
                var infoB = ctxJp.StateSvc.GetPlayerInfo(accB);
                Check("20D Per-player lock concurrency: 20 parallel tasks on Player A & B with zero deadlock/cross-talk",
                    lockErrs.Count == 0
                    && infoA.CMT.StartsWith("A_", StringComparison.Ordinal)
                    && infoB.CMT.StartsWith("B_", StringComparison.Ordinal),
                    $"errs={lockErrs.Count}, cmtA='{infoA.CMT}', cmtB='{infoB.CMT}'");

                // 20E: Externalized QuestBonusReward.csv (Ch.5 100005005 -> Flag 57 + Wealth 24x3 & 25x2, idempotent)
                var accBonus = ctxJp.Db.CreateAccount("BonusTest", "BonusHero", setActive: false);
                ctxJp.StateSvc.Store.ExecuteLocked(accBonus, s =>
                {
                    foreach (var d in new[] { 100001001, 100005001, 100005002, 100005003, 100005004 })
                        s.ClearedQuestDfs.Add(d);
                    s.Quests.RemoveAll(x => x.DF == 100005005);
                    s.Quests.Add(MasterQuestCatalog.BuildQuestDetail(
                        ctxJp.StateSvc.Master.GetMasterQuestCatalog().QuestsByDf[100005005],
                        (int)AoQuestState.Ordering,
                        (int)AoQuestStep.TryTarget));
                });
                var ach1 = ctxJp.StateSvc.AchieveQuest(accBonus, 100005005);
                var presentsAfter1 = ach1.Presents.LIST?.Count(p => p.TTL == "第5章クリア報酬") ?? 0;
                var hasFlag57 = ctxJp.StateSvc.Store.ExecuteLocked(accBonus, s => s.UnlockedFlags.ContainsKey(57));
                var hasTkt24 = ach1.Presents.LIST?.Any(p => p.WTH?.Any(w => w.DF == 24 && w.CNT == 3) == true) == true;
                var hasTkt25 = ach1.Presents.LIST?.Any(p => p.WTH?.Any(w => w.DF == 25 && w.CNT == 2) == true) == true;
                // Reconcile again — must not duplicate
                _ = ctxJp.StateSvc.AchieveQuest(accBonus, 100005005);
                var presentsAfter2 = ctxJp.StateSvc.GetPresentList(accBonus).LIST?.Count(p => p.TTL == "第5章クリア報酬") ?? 0;

                Check("20E Externalized QuestBonusReward.csv: 100005005 grants Flag 57 + Wealth 24x3 & 25x2 once (idempotent)",
                    hasFlag57 && hasTkt24 && hasTkt25 && presentsAfter1 == 2 && presentsAfter2 == 2,
                    $"flag57={hasFlag57}, t24={hasTkt24}, t25={hasTkt25}, cnt1={presentsAfter1}, cnt2={presentsAfter2}");

                // 20F: Externalized DungeonAnchorAlias.csv (10002 FloorQuestGate + 8020001 ExtraBossAnchor)
                var aliases = ctxJp.ConfigStore.Current.DungeonAnchorAliases;
                var fg1 = aliases.Any(a => a.DungeonId == 10002 && a.Kind == AoDungeonAnchorKind.FloorQuestGate && a.FloorNo == 1 && a.LogicalPos == 800014007 && a.PrefabAnchorPos == 800014000);
                var fg3 = aliases.Any(a => a.DungeonId == 10002 && a.Kind == AoDungeonAnchorKind.FloorQuestGate && a.FloorNo == 3 && a.LogicalPos == 800014009 && a.PrefabAnchorPos == 800014000);
                var fg5 = aliases.Any(a => a.DungeonId == 10002 && a.Kind == AoDungeonAnchorKind.FloorQuestGate && a.FloorNo == 5 && a.LogicalPos == 800014012 && a.PrefabAnchorPos == 800014000);
                var exAnchors = aliases.Where(a => a.DungeonId == 8020001 && a.Kind == AoDungeonAnchorKind.ExtraBossAnchor)
                    .Select(a => a.LogicalPos).OrderBy(x => x).ToArray();
                Check("20F Externalized DungeonAnchorAlias.csv: 10002 FloorQuestGate (1/3/5F) & 8020001 ExtraBossAnchor",
                    fg1 && fg3 && fg5 && exAnchors.SequenceEqual([1001, 1002, 850000000, 850000001]),
                    $"fg={fg1}/{fg3}/{fg5}, ex=[{string.Join(',', exAnchors)}]");

                // 20G: Externalized SideQuestPrerequisite.csv (EV=14 800014026->800014002 & 800014014->800014013 excluded from linear chain)
                var sidePrereqs = ctxJp.ConfigStore.Current.SideQuestPrerequisites;
                var catalog = ctxJp.StateSvc.Master.GetMasterQuestCatalog();
                var p026Ok = sidePrereqs.TryGetValue(800014026, out var r026) && r026.Contains(800014002)
                    && catalog.QuestsByDf.TryGetValue(800014026, out var q026) && q026.PrevQuestDf == 0;
                var p014Ok = sidePrereqs.TryGetValue(800014014, out var r014) && r014.Contains(800014013)
                    && catalog.QuestsByDf.TryGetValue(800014014, out var q014) && q014.PrevQuestDf == 0;
                Check("20G Externalized SideQuestPrerequisite.csv: EV=14 800014026->800014002 & 800014014->800014013 wired via CSV",
                    p026Ok && p014Ok,
                    $"p026={p026Ok}, p014={p014Ok}");
            }
            finally
            {
                await appJp.StopAsync();
                await appEn.StopAsync();
            }

            // 20H: Empty AdventSeason.csv produces empty ranking summary (zero fabricated 30001)
            var emptyCfgDir = Path.Combine(tempRoot, "cfg_empty_advent");
            var srcCfgDir = GameConfigStore.ResolveConfigDir(null);
            CopyDirectoryRecursive(Path.Combine(srcCfgDir, "table"), Path.Combine(emptyCfgDir, "table"));
            var adventCsvPath = Path.Combine(emptyCfgDir, "table", "AdventSeason.csv");
            var adventHeaderLines = File.ReadAllLines(adventCsvPath, Encoding.UTF8).Take(2).ToArray();
            File.WriteAllLines(adventCsvPath, adventHeaderLines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var dbEmptyAdv = Path.Combine(tempRoot, "empty_advent.db");
            var (appAdv, ctxAdv) = AoServerApp.Build(
                [],
                configOverrides: new Dictionary<string, string?>
                {
                    ["AOServer:DatabasePath"] = dbEmptyAdv,
                    ["AOServer:ConfigDir"] = emptyCfgDir,
                    ["AOServer:AutoReloadConfig"] = "false",
                    ["AOServer:VerboseLogging"] = "false",
                    ["Logging:LogLevel:Default"] = "Error"
                },
                listenUrlOverride: "http://127.0.0.1:0",
                skipAssetStoreInit: true);
            await appAdv.StartAsync();
            try
            {
                var accAdv = ctxAdv.Db.CreateAccount("AdvEmpty", "AdvHero", setActive: true);
                var activeRow = ctxAdv.StateSvc.TryGetActiveAdventSeasonRow();
                var summary = ctxAdv.StateSvc.BuildRankingSummary(accAdv);
                Check("20H Empty AdventSeason.csv returns null active season & empty ranking LIST (no fabricated 30001)",
                    ctxAdv.ConfigStore.Current.AdventSeasons.Count == 0
                    && activeRow is null
                    && summary.LIST.Count == 0,
                    $"rows={ctxAdv.ConfigStore.Current.AdventSeasons.Count}, activeNull={activeRow is null}, listCnt={summary.LIST.Count}");
            }
            finally
            {
                await appAdv.StopAsync();
            }

            // 20I: Graceful POST /admin/shutdown stops app cleanly and truncates SQLite WAL
            var shutdownDbPath = Path.Combine(tempRoot, "shutdown_test.db");
            var (appShutdown, ctxShutdown) = AoServerApp.Build(
                [],
                configOverrides: new Dictionary<string, string?>
                {
                    ["AOServer:DatabasePath"] = shutdownDbPath,
                    ["AOServer:AutoReloadConfig"] = "false",
                    ["AOServer:VerboseLogging"] = "false",
                    ["Logging:LogLevel:Default"] = "Error"
                },
                listenUrlOverride: "http://127.0.0.1:0",
                skipAssetStoreInit: true);
            var startedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var stoppedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var startedReg = appShutdown.Lifetime.ApplicationStarted.Register(() => startedTcs.TrySetResult());
            using var stoppedReg = appShutdown.Lifetime.ApplicationStopped.Register(() => stoppedTcs.TrySetResult());
            var runTask = appShutdown.RunAsync();
            using (var startCts = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            {
                await startedTcs.Task.WaitAsync(startCts.Token);
            }
            var shutdownUrl = appShutdown.Urls.First().TrimEnd('/');
            var shutAcc = ctxShutdown.Db.CreateAccount("ShutdownTest", "ShutHero", setActive: true);
            ctxShutdown.Db.SaveStateJson(shutAcc.Id, "{\"ProfileComment\":\"WalWritten\"}");

            using (var httpShut = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
            {
                using var content = new StringContent("{}", Encoding.UTF8, "application/json");
                using var resp = await httpShut.PostAsync($"{shutdownUrl}/admin/shutdown", content);
                var body = await resp.Content.ReadAsStringAsync();

                using var waitCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await runTask.WaitAsync(waitCts.Token);
                await stoppedTcs.Task.WaitAsync(waitCts.Token);

                var walFile = shutdownDbPath + "-wal";
                var walLen = File.Exists(walFile) ? new FileInfo(walFile).Length : 0;

                Check("20I Graceful POST /admin/shutdown stops host within 5s & truncates SQLite WAL",
                    resp.IsSuccessStatusCode
                    && body.Contains("\"ok\":true", StringComparison.OrdinalIgnoreCase)
                    && walLen == 0,
                    $"status={(int)resp.StatusCode}, body='{body}', walLen={walLen}");
            }

            // 20J: CharaStarterWeapon.csv W2 signature 1★ & W1 fallback via real Gacha recruitment + all 39 non-Hero playable charas sweep
            var cfg20jDir = Path.Combine(tempRoot, "cfg_20j");
            CopyDirectoryRecursive(Path.Combine(srcCfgDir, "table"), Path.Combine(cfg20jDir, "table"));
            var db20j = Path.Combine(tempRoot, "suite20j.db");
            var (app20j, ctx20j) = AoServerApp.Build(
                [],
                configOverrides: new Dictionary<string, string?>
                {
                    ["AOServer:DatabasePath"] = db20j,
                    ["AOServer:ConfigDir"] = cfg20jDir,
                    ["AOServer:AutoReloadConfig"] = "false",
                    ["AOServer:VerboseLogging"] = "false",
                    ["Logging:LogLevel:Default"] = "Error"
                },
                listenUrlOverride: "http://127.0.0.1:0",
                skipAssetStoreInit: true);
            await app20j.StartAsync();
            try
            {
                var snap20j = ctx20j.ConfigStore.Current;
                var acc20j = ctx20j.Db.CreateAccount("StarterWpnTest", "Hero20J", setActive: true);
                ctx20j.Db.MarkTutorialFinished(acc20j.Id, 44);
                var gachaPoolPath = Path.Combine(cfg20jDir, "table", "GachaPool.csv");
                var poolHeader = File.ReadAllLines(gachaPoolPath, Encoding.UTF8).Take(2).ToArray();
                var expectedPulls = new (int CharaDf, int WeaponDf)[]
                {
                    (5011, 20055011), // Wilbell (W2)
                    (5008, 20035008), // Mimi (W2)
                    (1003, 20051003), // Marjoram (W2)
                    (5015, 20055015), // Ryza (W2)
                    (1019, 20041019), // Catnip (W2)
                    (5016, 20030026), // Amaryllis (W1 Lance)
                    (5017, 20010023), // Verbena (W1 Sword)
                    (1002, 20090001), // Bergamot (W1 Mace)
                };
                var pullErrors = new List<string>();
                // Materialize initial state then seed ample Cole for 8 single pulls
                _ = ctx20j.StateSvc.GetWealth(acc20j);
                var st20j = JsonSerializer.Deserialize<PlayerGameState>(ctx20j.Db.GetStateJson(acc20j.Id))!;
                st20j.Wealth.LIST ??= [];
                var cole20j = st20j.Wealth.LIST.FirstOrDefault(w => w.DF == (int)AoWealthType.Cole);
                if (cole20j is null)
                {
                    cole20j = new WealthInfoData { DF = (int)AoWealthType.Cole, CHG = new WealthCompensationData() };
                    st20j.Wealth.LIST.Add(cole20j);
                }
                cole20j.CHG ??= new WealthCompensationData();
                cole20j.CHG.GVN += 10000;
                ctx20j.Db.SaveStateJson(acc20j.Id, JsonSerializer.Serialize(st20j));
                ctx20j.StateSvc.EvictPlayerState(acc20j.Id);

                foreach (var (charaDf, expWpn) in expectedPulls)
                {
                    var oneRow = poolHeader.Concat([$",20001,{charaDf},100,0,0,4,1,0,1,Chara"]).ToArray();
                    File.WriteAllLines(gachaPoolPath, oneRow, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                    var rld = ctx20j.ConfigStore.Reload();
                    if (!rld.Ok)
                    {
                        pullErrors.Add($"reload({charaDf}):{rld.Error}");
                        continue;
                    }
                    var (err, _, _, _, _, fullInv, party, _, _) = ctx20j.StateSvc.ExecuteGachaLot(acc20j, 20001, 200011, 1);
                    if (err != 0)
                    {
                        pullErrors.Add($"lot({charaDf}):err={err}");
                        continue;
                    }
                    var mmb = party?.MMB?.FirstOrDefault(m => m.DF == charaDf);
                    var wr = mmb?.EQU is null ? null : fullInv.EQU?.FirstOrDefault(e => e.ID == mmb.EQU.WR);
                    if (wr is null || wr.DF != expWpn || wr.QTY != 20)
                    {
                        pullErrors.Add($"chara={charaDf}:got={wr?.DF ?? -1}/qty={wr?.QTY ?? -1},exp={expWpn}/20");
                    }
                }

                // Sweep ALL 39 non-Hero playable characters from chara.json
                var charaMasters = ctx20j.StateSvc.Master.GetCharaMasterLookup().CharasByDf;
                var itemMasters = ctx20j.StateSvc.Master.GetItemMasterLookup().ByDf;
                var allPlayableNonHero = charaMasters.Values
                    .Where(c => c.Df > 2 && c.WeaponGens is { Length: > 0 } && !c.WeaponGens.Contains(0))
                    .OrderBy(c => c.Df)
                    .ToList();
                var sweepErrors = new List<string>();
                foreach (var cm in allPlayableNonHero)
                {
                    int resolvedWpn;
                    if (snap20j.CompanionJoins.TryGetValue(cm.Df, out var cj) && cj.WeaponDf > 0)
                    {
                        resolvedWpn = cj.WeaponDf;
                    }
                    else
                    {
                        var w2 = snap20j.CharaStarterWeapons.FirstOrDefault(r => r.CharaDf == cm.Df && r.WeaponDf > 0);
                        if (w2 is not null)
                        {
                            resolvedWpn = w2.WeaponDf;
                        }
                        else
                        {
                            var w1 = (cm.WeaponGens ?? [])
                                .Select(gen => snap20j.CharaStarterWeapons.FirstOrDefault(r => r.CharaDf == 0 && r.WeaponGen == gen && r.WeaponDf > 0))
                                .FirstOrDefault(x => x is not null);
                            resolvedWpn = w1?.WeaponDf ?? snap20j.Global.DefaultHeroWeaponDf;
                        }
                    }
                    if (resolvedWpn == 20050001 || !itemMasters.ContainsKey(resolvedWpn))
                    {
                        sweepErrors.Add($"chara={cm.Df}:badWpn={resolvedWpn}");
                    }
                }

                Check("20J CharaStarterWeapon.csv W2 signature 1★ & W1 fallback (8 real Gacha pulls + 39 non-Hero playables sweep, no 20050001)",
                    snap20j.CharaStarterWeapons.Count >= 31
                    && allPlayableNonHero.Count == 39
                    && pullErrors.Count == 0
                    && sweepErrors.Count == 0,
                    $"rows={snap20j.CharaStarterWeapons.Count}, playables={allPlayableNonHero.Count}, pullErr=[{string.Join(";", pullErrors)}], sweepErr=[{string.Join(";", sweepErrors)}]");
            }
            finally
            {
                await app20j.StopAsync();
            }

            // 20K: RetroactiveGetQuestCheck defaults to false (2A); pre-owned items do NOT auto-complete TYPE=5009 GET on Start; Shop Buy & Craft complete live
            var db20k = Path.Combine(tempRoot, "suite20k.db");
            var (app20k, ctx20k, url20k, _) = await StartTestServerAsync(db20k);
            try
            {
                var retroDefault = ctx20k.ConfigStore.Current.Global.RetroactiveGetQuestCheck;
                using var http20k = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anon20k = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var create20k = await PostAoAsync<TitleUserCreateResponse>(
                    http20k, url20k, "/aoserver/nat/api/title/user/Create", anon20k,
                    new CreateUserRequest { GUID = "suite20k-retro-get", PLAT = 2, CV = 31503 });
                var accId20k = create20k.API!.USER.ID;
                var ses20k = new SessionData { ID = (int)accId20k, CNT = 2, CV = 31503 };
                await PostAoAsync<SalonChooseResponse>(
                    http20k, url20k, "/aoserver/nat/api/home/salon/Choose", ses20k,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = "リナ", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 }
                    });
                foreach (var tdf in ctx20k.ConfigStore.Current.Global.ForceTutorialDfs)
                {
                    ctx20k.Db.MarkTutorialFinished(accId20k, tdf);
                }

                // Seed Ch.2 cleared state + pre-own 30010003 & 40030012 + Cole/Ether before accepting 200002013 & 200002014
                var st20k = JsonSerializer.Deserialize<PlayerGameState>(ctx20k.Db.GetStateJson(accId20k))!;
                foreach (var cleared in new[] { 100001001, 100002001, 100002002, 100002003, 100002004, 100002005, 100002006, 100002007 })
                {
                    st20k.ClearedQuestDfs.Add(cleared);
                }
                st20k.Wealth.LIST ??= [];
                foreach (var wdf in new[] { (int)AoWealthType.Cole, (int)AoWealthType.Ether })
                {
                    var we = st20k.Wealth.LIST.FirstOrDefault(w => w.DF == wdf);
                    if (we is null)
                    {
                        we = new WealthInfoData { DF = wdf, CHG = new WealthCompensationData() };
                        st20k.Wealth.LIST.Add(we);
                    }
                    we.CHG ??= new WealthCompensationData();
                    we.CHG.GVN += 5000;
                }
                st20k.Inventory.RCK ??= [];
                var im20k = ctx20k.StateSvc.Master.GetItemMasterLookup().ByDf;
                foreach (var preDf in new[] { 30010003, 40030012 })
                {
                    var categ = im20k.TryGetValue(preDf, out var im) ? im.Categ : 11;
                    st20k.Inventory.RCK.Add(new InventoryInfoData
                    {
                        ID = ++st20k.NextItemId,
                        DF = preDf,
                        CATEG = categ,
                        QTY = 30,
                        QTYLM = ctx20k.ConfigStore.Current.Global.DefaultQualityLimit,
                        PLC = 2,
                        NEW = 0,
                        STT = new InventoryStatusData { LV = 1, LVCAP = 20, EXP = 0 }
                    });
                }
                ctx20k.Db.SaveStateJson(accId20k, JsonSerializer.Serialize(st20k));
                ctx20k.StateSvc.EvictPlayerState(accId20k);

                // Trigger reconcile via quest2/Summary so 200002013 & 200002014 unlock organically as Orderable (STT=2)
                var sumPre20k = await PostAoAsync<QuestSummaryResponse>(http20k, url20k, "/aoserver/nat/api/home/quest2/Summary", ses20k);
                _ = sumPre20k;

                // 1) Start 200002013 while ALREADY owning 30010003 -> must remain Ordering 0/1
                var st2013 = await PostAoAsync<QuestStartResponse>(http20k, url20k, "/aoserver/nat/api/home/quest2/Start", ses20k, new QuestStartRequest { DF = 200002013 });
                var q2013AfterStart = st2013.QST?.LIST.FirstOrDefault(q => q.DF == 200002013);
                // 2) Buy 30010003 from Shop 102 -> ShopBuyResponse.QST delta must complete 200002013!
                var buy2013 = await PostAoAsync<ShopBuyResponse>(http20k, url20k, "/aoserver/nat/api/home/shop/com/Buy", ses20k, new ShopComBuyRequest { DF = 102, SELLID = 102 });
                var q2013AfterBuy = buy2013.QST?.LIST.FirstOrDefault(q => q.DF == 200002013);

                // 3) Start 200002014 while ALREADY owning 40030012 -> must remain Ordering 0/1
                var st2014 = await PostAoAsync<QuestStartResponse>(http20k, url20k, "/aoserver/nat/api/home/quest2/Start", ses20k, new QuestStartRequest { DF = 200002014 });
                var q2014AfterStart = st2014.QST?.LIST.FirstOrDefault(q => q.DF == 200002014);
                // 4) Craft 40030012 -> must complete 200002014!
                var craft2014 = await PostAoAsync<AlchemyAlterResponse>(http20k, url20k, "/aoserver/nat/api/home/alchemy/Alter", ses20k, new AlchemyAlterRequest { DF = 40030012 });
                var q2014AfterCraft = craft2014.QST?.LIST.FirstOrDefault(q => q.DF == 200002014);

                Check("20K RetroactiveGetQuestCheck=false (2A): pre-owned items don't auto-complete TYPE=5009 GET on Start; Shop Buy (with QST delta) & Craft complete live",
                    !retroDefault
                    && st2013.ERR == 0
                    && q2013AfterStart is { STT: 3, CLR: 0 } && (q2013AfterStart.GET?.FirstOrDefault()?.NOW ?? -1) == 0
                    && buy2013.ERR == 0
                    && q2013AfterBuy is { STT: 4, CLR: 1 }
                    && st2014.ERR == 0
                    && q2014AfterStart is { STT: 3, CLR: 0 } && (q2014AfterStart.GET?.FirstOrDefault()?.NOW ?? -1) == 0
                    && craft2014.ERR == 0
                    && q2014AfterCraft is { STT: 4, CLR: 1 },
                    $"retro={retroDefault}, 2013start={q2013AfterStart?.STT}/{q2013AfterStart?.CLR}/now={q2013AfterStart?.GET?.FirstOrDefault()?.NOW}, 2013buy={q2013AfterBuy?.STT}/{q2013AfterBuy?.CLR}, 2014start={q2014AfterStart?.STT}/{q2014AfterStart?.CLR}/now={q2014AfterStart?.GET?.FirstOrDefault()?.NOW}, 2014craft={q2014AfterCraft?.STT}/{q2014AfterCraft?.CLR}");
            }
            finally
            {
                await app20k.StopAsync();
            }

            // 20L: Silver/Gold Metal Puni Triad (AC-01, AC-02, AC-03, AC-04, AC-06, AC-09, AC-10)
            var db20l = Path.Combine(tempRoot, "suite20l.db");
            var (app20l, ctx20l, url20l, _) = await StartTestServerAsync(db20l);
            try
            {
                using var http20l = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anon20l = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var c20l = await PostAoAsync<TitleUserCreateResponse>(http20l, url20l, "/aoserver/nat/api/title/user/Create", anon20l,
                    new CreateUserRequest { GUID = "suite20l-metal-puni", PLAT = 2, CV = 31503 });
                var accId20l = c20l.API!.USER.ID;
                var ses20l = new SessionData { ID = (int)accId20l, CNT = 2, CV = 31503 };
                await PostAoAsync<SalonChooseResponse>(http20l, url20l, "/aoserver/nat/api/home/salon/Choose", ses20l,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = "銀ぷに", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 }
                    });
                foreach (var tdf in ctx20l.ConfigStore.Current.Global.ForceTutorialDfs)
                {
                    ctx20l.Db.MarkTutorialFinished(accId20l, tdf);
                }

                // Seed unlocks for Area 1/2 and Dungeons 10001 (1..35F), 20001 (1..35F), 20101 (GatherAreaId=2)
                var st20l = JsonSerializer.Deserialize<PlayerGameState>(ctx20l.Db.GetStateJson(accId20l))!;
                foreach (var qdf in new[] { 100001001, 100004003, 200004002, 200029001, 100010001, 200010008, 200028004, 200006002 })
                {
                    st20l.ClearedQuestDfs.Add(qdf);
                }
                ctx20l.Db.SaveStateJson(accId20l, JsonSerializer.Serialize(st20l));
                ctx20l.StateSvc.EvictPlayerState(accId20l);

                // AC-01: Area 1 field/Enter2 returns 3112 at POS=12024 & 12025 (LV=5, RP="")
                var roomA1 = await PostAoAsync<ExploreRoomCreateResponse>(http20l, url20l, "/aoserver/nat/api/explore/room/Create", ses20l,
                    new ExploreRoomCreateRequest { DF = 1, PHO = "r20l_a1" });
                var enterA1 = await PostAoAsync<FieldEnterResponse>(http20l, url20l, "/aoserver/nat/api/explore/field/Enter2", ses20l,
                    new ExploreFieldEnter2Request { RID = roomA1.API!.RID, RNO = 1 });
                var s12024 = enterA1.API?.ENS?.FirstOrDefault(e => e.POS == 12024);
                var s12025 = enterA1.API?.ENS?.FirstOrDefault(e => e.POS == 12025);
                var ac01Ok = s12024 is { DF: 3112, LV: 5, RP: "" } && s12025 is { DF: 3112, LV: 5, RP: "" };

                // AC-04 & AC-06 (Field 3112 battle/Start & Finish)
                var start3112 = await PostAoAsync<BattleStartResponse>(http20l, url20l, "/aoserver/nat/api/explore/field/battle/Start", ses20l,
                    new BattleStartRequest { BT = 12024 });
                var e3112 = start3112.API?.ENM?.FirstOrDefault();
                var fin3112 = await PostAoAsync<BattleFinishResponse>(http20l, url20l, "/aoserver/nat/api/explore/field/battle/Finish", ses20l,
                    new BattleFinishRequest { BT = 12024, KD = [new BattleKillEnemyRequest { NO = 1 }] });
                var fin3112Drops = fin3112.INV_ADD?.RCK ?? [];

                // AC-03 & AC-04 & AC-06: 10001 1F/11F/21F with POS=2000 (CNT=5) & POS=2001 (CNT=2) across 40 trials
                await PostAoAsync<ResponseDataCommon>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/Create", ses20l,
                    new DungeonIdRequest { DF = 10001 });
                var rareTriadOk = true;
                var rareHits = new Dictionary<int, int> { [1] = 0, [11] = 0, [21] = 0 };
                var verifiedDgnDrops = new HashSet<int>();
                var companionPolluted = false;
                var rareDetail = "";

                foreach (var (floorNo, expRareDf, expDropDf, expHp) in new[] { (1, 3112, 10330002, 4), (11, 3119, 10330002, 4), (21, 3111, 10330003, 20) })
                {
                    for (var t = 0; t < 40; t++)
                    {
                        await PostAoAsync<ResponseDataCommon>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Create", ses20l,
                            new DungeonFloorCreateRequest
                            {
                                DF = 10001,
                                NO = floorNo,
                                PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2000, CNT = 5 }, new DungeonPosCountData { POS = 2001, CNT = 2 }] }
                            });
                        var dEnter = await PostAoAsync<DungeonFieldDataResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses20l,
                            new DungeonFloorRequest { DF = 10001, NO = floorNo });
                        var ens = dEnter.API?.DGN?.ENS ?? [];
                        var dupNos = ens.Select(x => x.NO).Distinct().Count() != ens.Length;
                        var pos2000 = ens.Where(x => x.POS == 2000).ToList();
                        var pos2001 = ens.Where(x => x.POS == 2001).ToList();
                        if (dupNos || pos2000.Count > 1 || pos2000.Any(x => x.DF != expRareDf) || pos2001.Count != 2 || pos2001.Any(x => x.DF == expRareDf))
                        {
                            rareTriadOk = false;
                            rareDetail = $"flr={floorNo},t={t},dup={dupNos},p2000=[{string.Join(",", pos2000.Select(x => x.DF))}],p2001=[{string.Join(",", pos2001.Select(x => x.DF))}]";
                        }
                        if (pos2000.Count == 1)
                        {
                            rareHits[floorNo]++;
                            if (!verifiedDgnDrops.Contains(expRareDf))
                            {
                                var rSpot = pos2000[0];
                                var bStart = await PostAoAsync<BattleStartResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/battle/Start", ses20l,
                                    new BattleStartRequest { BT = rSpot.NO });
                                var bm = bStart.API?.ENM ?? [];
                                var bFin = await PostAoAsync<BattleFinishResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses20l,
                                    new BattleFinishRequest { BT = rSpot.NO, KD = [new BattleKillEnemyRequest { NO = 1 }] });
                                var bDrops = bFin.INV_ADD?.RCK ?? [];
                                if (bm.Length != 1 || bm[0].DF != expRareDf || bm[0].DR != 3 || bm[0].SPEC.HP != expHp
                                    || bm[0].SPEC.SDEF != 9999 || bm[0].SPEC.MDEF != 9999
                                    || (bFin.API?.DR?.Length ?? -1) != bDrops.Count
                                    || bDrops.Count != 1 || bDrops[0].DF != expDropDf)
                                {
                                    rareTriadOk = false;
                                    rareDetail = $"battle({expRareDf}):wave={bm.Length},hp={bm.FirstOrDefault()?.SPEC.HP},dr={bm.FirstOrDefault()?.DR},drops=[{string.Join(",", bDrops.Select(x => x.DF))}]";
                                }
                                verifiedDgnDrops.Add(expRareDf);
                            }
                        }
                        if (floorNo == 1 && pos2001.Count > 0)
                        {
                            var nStart = await PostAoAsync<BattleStartResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/battle/Start", ses20l,
                                new BattleStartRequest { BT = pos2001[0].NO });
                            if ((nStart.API?.ENM ?? []).Any(x => x.DF is 3112 or 3119 or 3111 or 1003112))
                            {
                                companionPolluted = true;
                            }
                        }
                    }
                }

                // Guardrail (b): 10001 1F WITHOUT POS=2000 must NEVER overwrite normal spots across 20 trials
                var noAnchorClean = true;
                for (var t = 0; t < 20; t++)
                {
                    await PostAoAsync<ResponseDataCommon>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Create", ses20l,
                        new DungeonFloorCreateRequest
                        {
                            DF = 10001,
                            NO = 1,
                            PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2001, CNT = 3 }] }
                        });
                    var dNoA = await PostAoAsync<DungeonFieldDataResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses20l,
                        new DungeonFloorRequest { DF = 10001, NO = 1 });
                    if ((dNoA.API?.DGN?.ENS ?? []).Any(x => x.DF is 3112 or 3119 or 3111)) noAnchorClean = false;
                }

                // AC-10: 10001 10F Floor Boss 10202 stays intact across 20 trials even with POS=2000 present
                var bossIntact = true;
                for (var t = 0; t < 20; t++)
                {
                    await PostAoAsync<ResponseDataCommon>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Create", ses20l,
                        new DungeonFloorCreateRequest
                        {
                            DF = 10001,
                            NO = 10,
                            PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2000, CNT = 3 }, new DungeonPosCountData { POS = 2001, CNT = 2 }, new DungeonPosCountData { POS = 2999, CNT = 1 }] }
                        });
                    var d10 = await PostAoAsync<DungeonFieldDataResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses20l,
                        new DungeonFloorRequest { DF = 10001, NO = 10 });
                    var bosses = (d10.API?.DGN?.ENS ?? []).Where(x => x.POS == 2999 && x.DF == 10202).ToList();
                    if (bosses.Count != 1) bossIntact = false;
                }

                // Fallback replacement for 20001 (no RareEnemyAnchor) across 40 trials
                await PostAoAsync<ResponseDataCommon>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/Create", ses20l,
                    new DungeonIdRequest { DF = 20001 });
                var fb20001Hits = 0;
                var fb20001Ok = true;
                for (var t = 0; t < 40; t++)
                {
                    await PostAoAsync<ResponseDataCommon>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Create", ses20l,
                        new DungeonFloorCreateRequest
                        {
                            DF = 20001,
                            NO = 1,
                            PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2000, CNT = 3 }] }
                        });
                    var d20k = await PostAoAsync<DungeonFieldDataResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses20l,
                        new DungeonFloorRequest { DF = 20001, NO = 1 });
                    var ens = d20k.API?.DGN?.ENS ?? [];
                    var rCnt = ens.Count(x => x.DF == 3112);
                    if (rCnt > 1 || ens.Select(x => x.NO).Distinct().Count() != ens.Length) fb20001Ok = false;
                    if (rCnt == 1) fb20001Hits++;
                }

                // AC-09: Kill dungeon spot NO=1 in 10001 & 20101 (GatherAreaId=2 collides with Area 2!) -> FieldSessions Area 1 & Area 2 must NOT have NO=1 marked KILL=1
                var roomA2 = await PostAoAsync<ExploreRoomCreateResponse>(http20l, url20l, "/aoserver/nat/api/explore/room/Create", ses20l,
                    new ExploreRoomCreateRequest { DF = 2, PHO = "r20l_a2" });
                _ = await PostAoAsync<FieldEnterResponse>(http20l, url20l, "/aoserver/nat/api/explore/field/Enter2", ses20l,
                    new ExploreFieldEnter2Request { RID = roomA2.API!.RID, RNO = 1 });
                await PostAoAsync<ResponseDataCommon>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/Create", ses20l,
                    new DungeonIdRequest { DF = 10001 });
                await PostAoAsync<ResponseDataCommon>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Create", ses20l,
                    new DungeonFloorCreateRequest { DF = 10001, NO = 1, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2001, CNT = 2 }] } });
                _ = await PostAoAsync<DungeonFieldDataResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses20l,
                    new DungeonFloorRequest { DF = 10001, NO = 1 });
                _ = await PostAoAsync<BattleStartResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/battle/Start", ses20l,
                    new BattleStartRequest { BT = 1 });
                _ = await PostAoAsync<BattleFinishResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses20l,
                    new BattleFinishRequest { BT = 1, KD = [new BattleKillEnemyRequest { NO = 1 }] });
                await PostAoAsync<ResponseDataCommon>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/Create", ses20l,
                    new DungeonIdRequest { DF = 20101 });
                await PostAoAsync<ResponseDataCommon>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Create", ses20l,
                    new DungeonFloorCreateRequest { DF = 20101, NO = 1 });
                _ = await PostAoAsync<DungeonFieldDataResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses20l,
                    new DungeonFloorRequest { DF = 20101, NO = 1 });
                _ = await PostAoAsync<BattleStartResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/battle/Start", ses20l,
                    new BattleStartRequest { BT = 1 });
                _ = await PostAoAsync<BattleFinishResponse>(http20l, url20l, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses20l,
                    new BattleFinishRequest { BT = 1, KD = [new BattleKillEnemyRequest { NO = 1 }] });
                var reloadA2 = await PostAoAsync<FieldEnterResponse>(http20l, url20l, "/aoserver/nat/api/explore/field/Reload", ses20l,
                    new ExploreFieldReloadRequest { RID = roomA2.API!.RID });
                var reloadA1 = await PostAoAsync<FieldEnterResponse>(http20l, url20l, "/aoserver/nat/api/explore/field/Reload", ses20l,
                    new ExploreFieldReloadRequest { RID = roomA1.API!.RID });
                var a2No1Killed = reloadA2.API?.ENS?.Any(e => e.NO == 1 && e.KILL == 1) ?? false;
                var a1No1Killed = reloadA1.API?.ENS?.Any(e => e.NO == 1 && e.KILL == 1) ?? false;

                // AC-02: Isolated temp config with SpawnChancePct=50 on Area 1 3112 -> Enter2 <-> StartBattle 100% consistent
                var cfg20lDir = Path.Combine(tempRoot, "cfg_20l_chance50");
                CopyDirectoryRecursive(Path.Combine(srcCfgDir, "table"), Path.Combine(cfg20lDir, "table"));
                var fzPath20l = Path.Combine(cfg20lDir, "table", "FieldEnemyZone.csv");
                var fzLines = File.ReadAllLines(fzPath20l, Encoding.UTF8);
                for (var i = 2; i < fzLines.Length; i++)
                {
                    if (fzLines[i].StartsWith(",1,12024,12025,3112,", StringComparison.Ordinal))
                    {
                        fzLines[i] = fzLines[i].Replace(",111111111111,0,100,", ",111111111111,0,50,", StringComparison.Ordinal);
                    }
                }
                File.WriteAllLines(fzPath20l, fzLines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                var db20lChance = Path.Combine(tempRoot, "suite20l_chance50.db");
                var (app20lc, ctx20lc) = AoServerApp.Build(
                    [],
                    configOverrides: new Dictionary<string, string?>
                    {
                        ["AOServer:DatabasePath"] = db20lChance,
                        ["AOServer:ConfigDir"] = cfg20lDir,
                        ["AOServer:AutoReloadConfig"] = "false",
                        ["AOServer:VerboseLogging"] = "false",
                        ["Logging:LogLevel:Default"] = "Error"
                    },
                    listenUrlOverride: "http://127.0.0.1:0",
                    skipAssetStoreInit: true);
                await app20lc.StartAsync();
                var chanceShown = 0;
                var chanceHidden = 0;
                var chanceDesync = 0;
                try
                {
                    var url20lc = app20lc.Urls.First().TrimEnd('/');
                    var c20lc = await PostAoAsync<TitleUserCreateResponse>(http20l, url20lc, "/aoserver/nat/api/title/user/Create", anon20l,
                        new CreateUserRequest { GUID = "suite20l-chance50", PLAT = 2, CV = 31503 });
                    var acc20lc = c20lc.API!.USER.ID;
                    var ses20lc = new SessionData { ID = (int)acc20lc, CNT = 2, CV = 31503 };
                    foreach (var tdf in ctx20lc.ConfigStore.Current.Global.ForceTutorialDfs)
                    {
                        ctx20lc.Db.MarkTutorialFinished(acc20lc, tdf);
                    }
                    for (var i = 0; i < 40; i++)
                    {
                        var rm = await PostAoAsync<ExploreRoomCreateResponse>(http20l, url20lc, "/aoserver/nat/api/explore/room/Create", ses20lc,
                            new ExploreRoomCreateRequest { DF = 1, PHO = $"r50_{i}" });
                        var en = await PostAoAsync<FieldEnterResponse>(http20l, url20lc, "/aoserver/nat/api/explore/field/Enter2", ses20lc,
                            new ExploreFieldEnter2Request { RID = rm.API!.RID, RNO = 1 });
                        foreach (var pos in new[] { 12024, 12025 })
                        {
                            var found = en.API?.ENS?.FirstOrDefault(e => e.POS == pos);
                            if (found is null)
                            {
                                chanceHidden++;
                            }
                            else
                            {
                                chanceShown++;
                                var bs = await PostAoAsync<BattleStartResponse>(http20l, url20lc, "/aoserver/nat/api/explore/field/battle/Start", ses20lc,
                                    new BattleStartRequest { BT = found.NO });
                                if (bs.API?.ENM?.FirstOrDefault()?.DF != 3112) chanceDesync++;
                            }
                        }
                    }
                }
                finally
                {
                    await app20lc.StopAsync();
                }

                Check("20L Metal Puni Triad (AC-01/02/03/04/06/09/10): Albus 3112@12024..25, 50% Enter<->Battle zero desync, 10001 1/11/21F anchors & 20001 fallback, solo HP=4/20 & drops, zero companion leak, zero FieldSessions leak",
                    ac01Ok
                    && (start3112.API?.ENM?.Length == 1) && e3112 is { DF: 3112, DR: 3 } && e3112.SPEC is { HP: 4, SDEF: 9999, MDEF: 9999 }
                    && (fin3112.API?.DR?.Length ?? -1) == fin3112Drops.Count && fin3112Drops.Count == 1 && fin3112Drops[0].DF == 10330002
                    && rareTriadOk && rareHits[1] > 0 && rareHits[11] > 0 && rareHits[21] > 0 && verifiedDgnDrops.Count == 3
                    && !companionPolluted && noAnchorClean && bossIntact
                    && fb20001Ok && fb20001Hits > 0
                    && !a1No1Killed && !a2No1Killed
                    && chanceShown > 0 && chanceHidden > 0 && chanceDesync == 0,
                    $"ac01={ac01Ok}, 3112hp={e3112?.SPEC.HP}, rareOk={rareTriadOk}({rareDetail}), hits={rareHits[1]}/{rareHits[11]}/{rareHits[21]}, verifiedDrops={verifiedDgnDrops.Count}, compPollute={companionPolluted}, noAnchorClean={noAnchorClean}, bossIntact={bossIntact}, fb20001={fb20001Ok}/{fb20001Hits}, a1Leak={a1No1Killed}, a2Leak={a2No1Killed}, c50={chanceShown}/{chanceHidden}/desync={chanceDesync}");
            }
            finally
            {
                await app20l.StopAsync();
            }

            // 20M: Escape Handling KD=[] (AC-07) & Full Chapter 6 Softlock Rescue (AC-08)
            var db20m = Path.Combine(tempRoot, "suite20m.db");
            var (app20m, ctx20m, url20m, _) = await StartTestServerAsync(db20m);
            try
            {
                using var http20m = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anon20m = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var c20m = await PostAoAsync<TitleUserCreateResponse>(http20m, url20m, "/aoserver/nat/api/title/user/Create", anon20m,
                    new CreateUserRequest { GUID = "suite20m-escape-ch6", PLAT = 2, CV = 31503 });
                var accId20m = c20m.API!.USER.ID;
                var ses20m = new SessionData { ID = (int)accId20m, CNT = 2, CV = 31503 };
                await PostAoAsync<SalonChooseResponse>(http20m, url20m, "/aoserver/nat/api/home/salon/Choose", ses20m,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = "六章", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 }
                    });
                foreach (var tdf in ctx20m.ConfigStore.Current.Global.ForceTutorialDfs)
                {
                    ctx20m.Db.MarkTutorialFinished(accId20m, tdf);
                }

                // Seed Ch.1..5 + 100006001 cleared, synthetic BTL quest to verify KD=[] never increments BTL, plus non-Puni mats & Ether for 10950004
                var st20m = JsonSerializer.Deserialize<PlayerGameState>(ctx20m.Db.GetStateJson(accId20m))!;
                foreach (var qdf in new[]
                {
                    100001001, 100002001, 100002002, 100002003, 100002004, 100002005, 100002006, 100002007,
                    100003001, 100003002, 100003003, 100003004, 100003005,
                    100004001, 100004002, 100004003, 100004004, 100004005,
                    100005001, 100005002, 100005003, 100005004, 100005005,
                    100006001
                })
                {
                    st20m.ClearedQuestDfs.Add(qdf);
                }
                st20m.Stats.BattleWinCount = 0;
                st20m.Stats.TotalKillCount = 0;
                st20m.DailyMission.ProgressByNo.Clear();
                st20m.Quests.Add(new QuestDetailData
                {
                    DF = 99990001,
                    NAME = "TestBtlQuest",
                    STT = (int)AoQuestState.Ordering,
                    STP = (int)AoQuestStep.TryTarget,
                    BTL = [new QuestConditionsData { DF = 0, NOW = 0, BDR = 2 }]
                });
                st20m.Wealth.LIST ??= [];
                var eth20m = st20m.Wealth.LIST.FirstOrDefault(w => w.DF == (int)AoWealthType.Ether);
                if (eth20m is null)
                {
                    eth20m = new WealthInfoData { DF = (int)AoWealthType.Ether, CHG = new WealthCompensationData() };
                    st20m.Wealth.LIST.Add(eth20m);
                }
                eth20m.CHG ??= new WealthCompensationData();
                eth20m.CHG.GVN = 5000;
                st20m.Inventory.RCK ??= [];
                foreach (var matDf in new[] { 10100001, 10710001, 10090005 })
                {
                    for (var c = 0; c < 2; c++)
                    {
                        st20m.Inventory.RCK.Add(new InventoryInfoData
                        {
                            ID = ++st20m.NextItemId,
                            DF = matDf,
                            CATEG = 11,
                            QTY = 40,
                            QTYLM = 100,
                            PLC = 2,
                            STT = new InventoryStatusData { LV = 1, LVCAP = 20, EXP = 0 }
                        });
                    }
                    st20m.ObtainedItemDfs.Add(matDf);
                }
                ctx20m.Db.SaveStateJson(accId20m, JsonSerializer.Serialize(st20m));
                ctx20m.StateSvc.EvictPlayerState(accId20m);

                var rmEsc = await PostAoAsync<ExploreRoomCreateResponse>(http20m, url20m, "/aoserver/nat/api/explore/room/Create", ses20m,
                    new ExploreRoomCreateRequest { DF = 1, PHO = "r20m_esc" });
                _ = await PostAoAsync<FieldEnterResponse>(http20m, url20m, "/aoserver/nat/api/explore/field/Enter2", ses20m,
                    new ExploreFieldEnter2Request { RID = rmEsc.API!.RID, RNO = 1 });
                var beforeEscState = JsonSerializer.Deserialize<PlayerGameState>(ctx20m.Db.GetStateJson(accId20m))!;
                var etherBeforeEsc = (beforeEscState.Wealth.LIST?.FirstOrDefault(w => w.DF == (int)AoWealthType.Ether)?.CHG?.GVN ?? 0)
                    + (beforeEscState.Wealth.LIST?.FirstOrDefault(w => w.DF == (int)AoWealthType.Ether)?.CHG?.PRC ?? 0);

                // AC-07 (Field KD=[] explicit empty array)
                _ = await PostAoAsync<BattleStartResponse>(http20m, url20m, "/aoserver/nat/api/explore/field/battle/Start", ses20m,
                    new BattleStartRequest { BT = 12024 });
                var escField = await PostAoAsync<BattleFinishResponse>(http20m, url20m, "/aoserver/nat/api/explore/field/battle/Finish", ses20m,
                    new BattleFinishRequest { BT = 12024, KD = [], SKL_ACT_CNT = 2, BA_USG_CNT = 1 });
                var afterEscField = JsonSerializer.Deserialize<PlayerGameState>(ctx20m.Db.GetStateJson(accId20m))!;
                var escFieldEth = (afterEscField.Wealth.LIST?.FirstOrDefault(w => w.DF == (int)AoWealthType.Ether)?.CHG?.GVN ?? 0)
                    + (afterEscField.Wealth.LIST?.FirstOrDefault(w => w.DF == (int)AoWealthType.Ether)?.CHG?.PRC ?? 0);
                var btlAfterFieldEsc = afterEscField.Quests.FirstOrDefault(q => q.DF == 99990001)?.BTL?.FirstOrDefault()?.NOW ?? -1;

                // AC-07 (Dungeon KD=[] explicit empty array)
                await PostAoAsync<ResponseDataCommon>(http20m, url20m, "/aoserver/nat/api/explore/dungeon/Create", ses20m,
                    new DungeonIdRequest { DF = 10001 });
                await PostAoAsync<ResponseDataCommon>(http20m, url20m, "/aoserver/nat/api/explore/dungeon/floor/Create", ses20m,
                    new DungeonFloorCreateRequest { DF = 10001, NO = 1, PI = new DungeonPosInfoData { ENS = [new DungeonPosCountData { POS = 2001, CNT = 1 }] } });
                _ = await PostAoAsync<DungeonFieldDataResponse>(http20m, url20m, "/aoserver/nat/api/explore/dungeon/floor/Enter", ses20m,
                    new DungeonFloorRequest { DF = 10001, NO = 1 });
                var beforeEscDgnState = JsonSerializer.Deserialize<PlayerGameState>(ctx20m.Db.GetStateJson(accId20m))!;
                var etherBeforeEscDgn = (beforeEscDgnState.Wealth.LIST?.FirstOrDefault(w => w.DF == (int)AoWealthType.Ether)?.CHG?.GVN ?? 0)
                    + (beforeEscDgnState.Wealth.LIST?.FirstOrDefault(w => w.DF == (int)AoWealthType.Ether)?.CHG?.PRC ?? 0);
                _ = await PostAoAsync<BattleStartResponse>(http20m, url20m, "/aoserver/nat/api/explore/dungeon/battle/Start", ses20m,
                    new BattleStartRequest { BT = 1 });
                var escDgn = await PostAoAsync<BattleFinishResponse>(http20m, url20m, "/aoserver/nat/api/explore/dungeon/battle/Finish", ses20m,
                    new BattleFinishRequest { BT = 1, KD = [], SKL_ACT_CNT = 1 });
                var afterEscDgn = JsonSerializer.Deserialize<PlayerGameState>(ctx20m.Db.GetStateJson(accId20m))!;
                var escDgnEth = (afterEscDgn.Wealth.LIST?.FirstOrDefault(w => w.DF == (int)AoWealthType.Ether)?.CHG?.GVN ?? 0)
                    + (afterEscDgn.Wealth.LIST?.FirstOrDefault(w => w.DF == (int)AoWealthType.Ether)?.CHG?.PRC ?? 0);
                var btlAfterDgnEsc = afterEscDgn.Quests.FirstOrDefault(q => q.DF == 99990001)?.BTL?.FirstOrDefault()?.NOW ?? -1;

                // AC-07 (Backward compatibility: KD == null kills normally; called directly because MessagePack SourceGen rejects serializing non-nullable KD=null client-side)
                _ = await PostAoAsync<BattleStartResponse>(http20m, url20m, "/aoserver/nat/api/explore/field/battle/Start", ses20m,
                    new BattleStartRequest { BT = 12025 });
                var (kdNullData, kdNullInvAdd, _, _, _, _, _) = ctx20m.StateSvc.FinishBattle(
                    ctx20m.Db.GetById(accId20m)!,
                    new BattleFinishRequest { BT = 12025, KD = null! });
                var afterNull = JsonSerializer.Deserialize<PlayerGameState>(ctx20m.Db.GetStateJson(accId20m))!;

                var ac07F = escField.API is { EXP: 0, AET: 0 }
                    && escField.API.DR.Length == 0
                    && (escField.INV_ADD?.RCK?.Count ?? 0) == 0
                    && escField.API.SKL.Count == 0
                    && escField.API.ENS_UP.Any(u => u.NO == 12024 && u.KILL == 1)
                    && escField.API.PT.All(p => p.BF.EXP == p.AF.EXP)
                    && afterEscField.Stats.BattleWinCount == 0 && afterEscField.Stats.TotalKillCount == 0
                    && escFieldEth == etherBeforeEsc
                    && btlAfterFieldEsc == 0
                    && afterEscField.DailyMission.ProgressByNo.Values.All(p => p.Now == 0);
                var ac07D = escDgn.API is { EXP: 0, AET: 0 }
                    && escDgn.API.DR.Length == 0
                    && (escDgn.INV_ADD?.RCK?.Count ?? 0) == 0
                    && escDgn.API.SKL.Count == 0
                    && escDgn.API.ENS_UP.Any(u => u.NO == 1 && u.KILL == 1)
                    && afterEscDgn.Stats.BattleWinCount == 0 && afterEscDgn.Stats.TotalKillCount == 0
                    && escDgnEth == etherBeforeEscDgn
                    && btlAfterDgnEsc == 0;
                var ac07Null = kdNullData is { EXP: > 0, AET: > 0 }
                    && (kdNullInvAdd.RCK?.Count ?? 0) == 1
                    && afterNull.Stats.BattleWinCount == 1 && afterNull.Stats.TotalKillCount == 1;
                var ac07Ok = ac07F && ac07D && ac07Null;

                // AC-08: Full Ch.6 flow — unlock & start 100006002, kill 3112 x2 (already got 1 from kdNullFin, get 1 more in new room), craft 10950004, deliver 100006002
                _ = await PostAoAsync<QuestSummaryResponse>(http20m, url20m, "/aoserver/nat/api/home/quest2/Summary", ses20m);
                var stQ6 = await PostAoAsync<QuestStartResponse>(http20m, url20m, "/aoserver/nat/api/home/quest2/Start", ses20m,
                    new QuestStartRequest { DF = 100006002 });
                var rmCh6 = await PostAoAsync<ExploreRoomCreateResponse>(http20m, url20m, "/aoserver/nat/api/explore/room/Create", ses20m,
                    new ExploreRoomCreateRequest { DF = 1, PHO = "r20m_ch6" });
                _ = await PostAoAsync<FieldEnterResponse>(http20m, url20m, "/aoserver/nat/api/explore/field/Enter2", ses20m,
                    new ExploreFieldEnter2Request { RID = rmCh6.API!.RID, RNO = 1 });
                _ = await PostAoAsync<BattleStartResponse>(http20m, url20m, "/aoserver/nat/api/explore/field/battle/Start", ses20m,
                    new BattleStartRequest { BT = 12024 });
                var kill2 = await PostAoAsync<BattleFinishResponse>(http20m, url20m, "/aoserver/nat/api/explore/field/battle/Finish", ses20m,
                    new BattleFinishRequest { BT = 12024, KD = [new BattleKillEnemyRequest { NO = 1 }] });
                var craftBook = await PostAoAsync<AlchemyAlterResponse>(http20m, url20m, "/aoserver/nat/api/home/alchemy/Alter", ses20m,
                    new AlchemyAlterRequest { DF = 10950004 });
                var bookItem = craftBook.INV_ADD?.RCK?.FirstOrDefault(i => i.DF == 10950004)
                    ?? craftBook.INV?.RCK?.FirstOrDefault(i => i.DF == 10950004);
                var dlvCh6 = await PostAoAsync<QuestDeliverResponse>(http20m, url20m, "/aoserver/nat/api/home/quest2/Deliver", ses20m,
                    new QuestDeliverRequest { DF = 100006002, DLV = bookItem is not null ? [new QuestDeliveryItemRequest { ID = bookItem.ID }] : [] });
                var q6After = dlvCh6.QST?.LIST?.FirstOrDefault(q => q.DF == 100006002);
                var st20mEnd = JsonSerializer.Deserialize<PlayerGameState>(ctx20m.Db.GetStateJson(accId20m))!;

                Check("20M Escape KD=[] Strict OG (AC-07, Field+Dungeon+KD=null compat) & Full Ch.6 Flow (AC-08: 100006002 -> kill 3112 x2 -> craft 10950004 -> Deliver STT=4)",
                    ac07Ok
                    && stQ6.ERR == 0
                    && (kill2.INV_ADD?.RCK?.Any(x => x.DF == 10330002) ?? false)
                    && craftBook.ERR == 0 && bookItem is not null
                    && dlvCh6.ERR == 0 && q6After is { STT: 4 }
                    && st20mEnd.ClearedQuestDfs.Contains(100006002),
                    $"ac07={ac07Ok}(F={ac07F}/D={ac07D}/N={ac07Null}/eth={escFieldEth}/fWin={afterEscField.Stats.BattleWinCount}/fKill={afterEscField.Stats.TotalKillCount}/dm=[{string.Join(",", afterEscField.DailyMission.ProgressByNo.Select(kv => $"{kv.Key}:{kv.Value.Now}"))}]/dWin={afterEscDgn.Stats.BattleWinCount}/nRck={kdNullInvAdd.RCK?.Count}/nWin={afterNull.Stats.BattleWinCount}/nKill={afterNull.Stats.TotalKillCount}/nDr={kdNullData.DR.Length}), stQ6={stQ6.ERR}, escF={escField.API?.EXP}/{escField.API?.AET}/btl={btlAfterFieldEsc}, escD={escDgn.API?.EXP}/{escDgn.API?.AET}/btl={btlAfterDgnEsc}, kdNull={kdNullData.EXP}/{kdNullData.AET}, craft={craftBook.ERR}/book={bookItem?.ID}, dlv={dlvCh6.ERR}/stt={q6After?.STT}");
            }
            finally
            {
                await app20m.StopAsync();
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[WARN] Suite 20 temp cleanup skipped: {ex.Message}");
            }
        }
    }
}
