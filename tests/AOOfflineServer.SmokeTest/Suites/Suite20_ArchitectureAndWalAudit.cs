using System.Text;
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
