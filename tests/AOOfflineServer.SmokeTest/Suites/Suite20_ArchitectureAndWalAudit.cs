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

            // 20N: QuestBossOverlapHideRadius (Wave 2 AC-01, AC-02, AC-03)
            var db20n = Path.Combine(tempRoot, "suite20n.db");
            var (app20n, ctx20n, url20n, _) = await StartTestServerAsync(db20n);
            try
            {
                using var http20n = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anon20n = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var c20n = await PostAoAsync<TitleUserCreateResponse>(http20n, url20n, "/aoserver/nat/api/title/user/Create", anon20n,
                    new CreateUserRequest { GUID = "suite20n-boss-overlap", PLAT = 2, CV = 31503 });
                var accId20n = c20n.API!.USER.ID;
                var ses20n = new SessionData { ID = (int)accId20n, CNT = 2, CV = 31503 };
                await PostAoAsync<SalonChooseResponse>(http20n, url20n, "/aoserver/nat/api/home/salon/Choose", ses20n,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = "重なり", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 }
                    });
                foreach (var tdf in ctx20n.ConfigStore.Current.Global.ForceTutorialDfs)
                    ctx20n.Db.MarkTutorialFinished(accId20n, tdf);

                var defRadius = ctx20n.ConfigStore.Current.Global.QuestBossOverlapHideRadius;
                var st20n = JsonSerializer.Deserialize<PlayerGameState>(ctx20n.Db.GetStateJson(accId20n))!;
                st20n.ClearedQuestDfs.Add(100001001);
                st20n.ClearedQuestDfs.Add(200006002); // unlock Area 2
                st20n.ClearedQuestDfs.Add(100011003); // unlock Area 3
                ctx20n.Db.SaveStateJson(accId20n, JsonSerializer.Serialize(st20n));
                ctx20n.StateSvc.EvictPlayerState(accId20n);

                // Baseline inactive: 12026 visible in Area 1, 20030 & 20023 visible in Area 3
                var rmA1Off = await PostAoAsync<ExploreRoomCreateResponse>(http20n, url20n, "/aoserver/nat/api/explore/room/Create", ses20n,
                    new ExploreRoomCreateRequest { DF = 1, PHO = "n_a1_off" });
                var fA1Off = await PostAoAsync<FieldEnterResponse>(http20n, url20n, "/aoserver/nat/api/explore/field/Enter2", ses20n,
                    new ExploreFieldEnter2Request { RID = rmA1Off.API!.RID, RNO = 1 });
                var rmA3Off = await PostAoAsync<ExploreRoomCreateResponse>(http20n, url20n, "/aoserver/nat/api/explore/room/Create", ses20n,
                    new ExploreRoomCreateRequest { DF = 3, PHO = "n_a3_off" });
                var fA3Off = await PostAoAsync<FieldEnterResponse>(http20n, url20n, "/aoserver/nat/api/explore/field/Enter2", ses20n,
                    new ExploreFieldEnter2Request { RID = rmA3Off.API!.RID, RNO = 1 });

                var offOk = (fA1Off.API?.ENS?.Any(e => e.POS == 12026) ?? false)
                    && !(fA1Off.API?.ENS?.Any(e => e.POS == 100003003) ?? false)
                    && (fA1Off.API?.ENS?.Any(e => e.POS == 12024 && e.DF == 3112) ?? false)
                    && (fA1Off.API?.ENS?.Any(e => e.POS == 12025 && e.DF == 3112) ?? false)
                    && (fA3Off.API?.ENS?.Any(e => e.POS == 20030) ?? false)
                    && (fA3Off.API?.ENS?.Any(e => e.POS == 20023) ?? false);

                // Activate Area 1 boss 100003003 + in-place 500005003 (POS=4..6), Area 2 in-place 200008002 (POS=1..5), Area 3 bosses 200013007 & 200016008
                var st20nAct = JsonSerializer.Deserialize<PlayerGameState>(ctx20n.Db.GetStateJson(accId20n))!;
                void AddOrderingEnm(int qdf, int enemyDf)
                {
                    st20nAct.Quests.RemoveAll(q => q.DF == qdf);
                    st20nAct.Quests.Add(new QuestDetailData
                    {
                        DF = qdf,
                        NAME = $"Q{qdf}",
                        STT = (int)AoQuestState.Ordering,
                        STP = (int)AoQuestStep.TryTarget,
                        ENM = [new QuestConditionsData { DF = enemyDf, NOW = 0, BDR = 1 }]
                    });
                }
                AddOrderingEnm(100003003, 100003003);
                AddOrderingEnm(500005003, 500005003);
                AddOrderingEnm(200008002, 200008002);
                AddOrderingEnm(200013007, 200013007);
                ctx20n.Db.SaveStateJson(accId20n, JsonSerializer.Serialize(st20nAct));
                ctx20n.StateSvc.EvictPlayerState(accId20n);

                var rmA1On = await PostAoAsync<ExploreRoomCreateResponse>(http20n, url20n, "/aoserver/nat/api/explore/room/Create", ses20n,
                    new ExploreRoomCreateRequest { DF = 1, PHO = "n_a1_on" });
                var fA1On = await PostAoAsync<FieldEnterResponse>(http20n, url20n, "/aoserver/nat/api/explore/field/Enter2", ses20n,
                    new ExploreFieldEnter2Request { RID = rmA1On.API!.RID, RNO = 1 });
                var a1OnEns = fA1On.API?.ENS ?? [];

                // Kill 100003003 -> KILL=1 -> reload Area 1 -> 12026 un-hides!
                _ = await PostAoAsync<BattleStartResponse>(http20n, url20n, "/aoserver/nat/api/explore/field/battle/Start", ses20n,
                    new BattleStartRequest { BT = 100003003 });
                _ = await PostAoAsync<BattleFinishResponse>(http20n, url20n, "/aoserver/nat/api/explore/field/battle/Finish", ses20n,
                    new BattleFinishRequest { BT = 100003003, KD = [new BattleKillEnemyRequest { NO = 1 }] });
                var fA1AfterKill = await PostAoAsync<FieldEnterResponse>(http20n, url20n, "/aoserver/nat/api/explore/field/Reload", ses20n,
                    new ExploreFieldReloadRequest { RID = rmA1On.API!.RID });

                var rmA2On = await PostAoAsync<ExploreRoomCreateResponse>(http20n, url20n, "/aoserver/nat/api/explore/room/Create", ses20n,
                    new ExploreRoomCreateRequest { DF = 2, PHO = "n_a2_on" });
                var fA2On = await PostAoAsync<FieldEnterResponse>(http20n, url20n, "/aoserver/nat/api/explore/field/Enter2", ses20n,
                    new ExploreFieldEnter2Request { RID = rmA2On.API!.RID, RNO = 1 });
                var a2OnEns = fA2On.API?.ENS ?? [];

                // Area 3: first only 200013007 active (hides 20030, keeps 20023)
                var rmA3One = await PostAoAsync<ExploreRoomCreateResponse>(http20n, url20n, "/aoserver/nat/api/explore/room/Create", ses20n,
                    new ExploreRoomCreateRequest { DF = 3, PHO = "n_a3_one" });
                var fA3One = await PostAoAsync<FieldEnterResponse>(http20n, url20n, "/aoserver/nat/api/explore/field/Enter2", ses20n,
                    new ExploreFieldEnter2Request { RID = rmA3One.API!.RID, RNO = 1 });
                var a3OneEns = fA3One.API?.ENS ?? [];

                // Now activate 200016008 too (hides both 20030 & 20023)
                var st20nAct2 = JsonSerializer.Deserialize<PlayerGameState>(ctx20n.Db.GetStateJson(accId20n))!;
                st20nAct2.Quests.Add(new QuestDetailData
                {
                    DF = 200016008,
                    NAME = "Q200016008",
                    STT = (int)AoQuestState.Ordering,
                    STP = (int)AoQuestStep.TryTarget,
                    ENM = [new QuestConditionsData { DF = 200016008, NOW = 0, BDR = 1 }]
                });
                ctx20n.Db.SaveStateJson(accId20n, JsonSerializer.Serialize(st20nAct2));
                ctx20n.StateSvc.EvictPlayerState(accId20n);
                var rmA3Both = await PostAoAsync<ExploreRoomCreateResponse>(http20n, url20n, "/aoserver/nat/api/explore/room/Create", ses20n,
                    new ExploreRoomCreateRequest { DF = 3, PHO = "n_a3_both" });
                var fA3Both = await PostAoAsync<FieldEnterResponse>(http20n, url20n, "/aoserver/nat/api/explore/field/Enter2", ses20n,
                    new ExploreFieldEnter2Request { RID = rmA3Both.API!.RID, RNO = 1 });
                var a3BothEns = fA3Both.API?.ENS ?? [];

                // Toggle QuestBossOverlapHideRadius = 0 in isolated temp config -> 12026 stays visible even while 100003003 is Ordering
                var cfg20nDir = Path.Combine(tempRoot, "cfg_20n_r0");
                CopyDirectoryRecursive(Path.Combine(srcCfgDir, "table"), Path.Combine(cfg20nDir, "table"));
                var gc20nPath = Path.Combine(cfg20nDir, "table", "GlobalConfig.csv");
                var gc20nLines = File.ReadAllLines(gc20nPath, Encoding.UTF8);
                for (var i = 2; i < gc20nLines.Length; i++)
                {
                    if (gc20nLines[i].StartsWith("Quest,QuestBossOverlapHideRadius,", StringComparison.Ordinal))
                        gc20nLines[i] = "Quest,QuestBossOverlapHideRadius,\"disabled test\",0";
                }
                File.WriteAllLines(gc20nPath, gc20nLines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                var db20nR0 = Path.Combine(tempRoot, "suite20n_r0.db");
                var (app20nr, ctx20nr) = AoServerApp.Build(
                    [],
                    configOverrides: new Dictionary<string, string?>
                    {
                        ["AOServer:DatabasePath"] = db20nR0,
                        ["AOServer:ConfigDir"] = cfg20nDir,
                        ["AOServer:AutoReloadConfig"] = "false",
                        ["AOServer:VerboseLogging"] = "false",
                        ["Logging:LogLevel:Default"] = "Error"
                    },
                    listenUrlOverride: "http://127.0.0.1:0",
                    skipAssetStoreInit: true);
                await app20nr.StartAsync();
                bool radiusZeroOk;
                try
                {
                    var url20nr = app20nr.Urls.First().TrimEnd('/');
                    var cR0 = await PostAoAsync<TitleUserCreateResponse>(http20n, url20nr, "/aoserver/nat/api/title/user/Create", anon20n,
                        new CreateUserRequest { GUID = "suite20n-r0", PLAT = 2, CV = 31503 });
                    var accR0 = cR0.API!.USER.ID;
                    var sesR0 = new SessionData { ID = (int)accR0, CNT = 2, CV = 31503 };
                    await PostAoAsync<SalonChooseResponse>(http20n, url20nr, "/aoserver/nat/api/home/salon/Choose", sesR0,
                        new SalonChooseRequest
                        {
                            DF = 1,
                            MAKE = new AppearanceInfoData { NAME = "重零", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 }
                        });
                    foreach (var tdf in ctx20nr.ConfigStore.Current.Global.ForceTutorialDfs)
                        ctx20nr.Db.MarkTutorialFinished(accR0, tdf);
                    var stR0 = JsonSerializer.Deserialize<PlayerGameState>(ctx20nr.Db.GetStateJson(accR0))!;
                    stR0.ClearedQuestDfs.Add(100001001);
                    stR0.Quests.Add(new QuestDetailData
                    {
                        DF = 100003003,
                        NAME = "Q100003003",
                        STT = (int)AoQuestState.Ordering,
                        STP = (int)AoQuestStep.TryTarget,
                        ENM = [new QuestConditionsData { DF = 100003003, NOW = 0, BDR = 1 }]
                    });
                    ctx20nr.Db.SaveStateJson(accR0, JsonSerializer.Serialize(stR0));
                    ctx20nr.StateSvc.EvictPlayerState(accR0);
                    var rmR0 = await PostAoAsync<ExploreRoomCreateResponse>(http20n, url20nr, "/aoserver/nat/api/explore/room/Create", sesR0,
                        new ExploreRoomCreateRequest { DF = 1, PHO = "n_r0" });
                    var fR0 = await PostAoAsync<FieldEnterResponse>(http20n, url20nr, "/aoserver/nat/api/explore/field/Enter2", sesR0,
                        new ExploreFieldEnter2Request { RID = rmR0.API!.RID, RNO = 1 });
                    var r0Ens = fR0.API?.ENS ?? [];
                    radiusZeroOk = ctx20nr.ConfigStore.Current.Global.QuestBossOverlapHideRadius == 0.0
                        && r0Ens.Any(e => e.POS == 100003003)
                        && r0Ens.Any(e => e.POS == 12026);
                }
                finally
                {
                    await app20nr.StopAsync();
                }

                var a1Ok = a1OnEns.Any(e => e.POS == 100003003)
                    && !a1OnEns.Any(e => e.POS == 12026)
                    && a1OnEns.Any(e => e.POS == 12024 && e.DF == 3112)
                    && a1OnEns.Any(e => e.POS == 12025 && e.DF == 3112)
                    && a1OnEns.Any(e => e.POS == 12001)
                    && new[] { 4, 5, 6 }.All(p => a1OnEns.Any(e => e.POS == p && e.DF == 500005003));
                var unhideOk = fA1AfterKill.API?.ENS?.Any(e => e.POS == 12026) ?? false;
                var a2ProtectedOk = new[] { 1, 2, 3, 4, 5 }.All(p => a2OnEns.Any(e => e.POS == p && e.DF == 200008002));
                var a3Ok = a3OneEns.Any(e => e.POS == 200013007)
                    && !a3OneEns.Any(e => e.POS == 20030)
                    && a3OneEns.Any(e => e.POS == 20023)
                    && a3BothEns.Any(e => e.POS == 200016008)
                    && !a3BothEns.Any(e => e.POS == 20030)
                    && !a3BothEns.Any(e => e.POS == 20023);

                Check("20N QuestBossOverlapHideRadius=5.0 (AC-01/02/03): Area 1 100003003/12026 & Area 3 200013007/20030 + 200016008/20023 hidden, KILL=1 un-hides, 0 disables, Silver Puni & in-place quests protected",
                    Math.Abs(defRadius - 5.0) < 0.001
                    && offOk && a1Ok && unhideOk && a2ProtectedOk && a3Ok && radiusZeroOk
                    && ctx20n.CatchAllCount == 0,
                    $"r={defRadius}, off={offOk}, a1={a1Ok}, unhide={unhideOk}, a2={a2ProtectedOk}, a3={a3Ok}, r0={radiusZeroOk}, catchAll={ctx20n.CatchAllCount}");
            }
            finally
            {
                await app20n.StopAsync();
            }

            // 20O: Treasure Hunt 5-Slot / Exact Sparse NO / OG Route + Sibling Gacha lot/P (Wave 2 AC-04..AC-07)
            var db20o = Path.Combine(tempRoot, "suite20o.db");
            var (app20o, ctx20o, url20o, _) = await StartTestServerAsync(db20o);
            try
            {
                using var http20o = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anon20o = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var c20o = await PostAoAsync<TitleUserCreateResponse>(http20o, url20o, "/aoserver/nat/api/title/user/Create", anon20o,
                    new CreateUserRequest { GUID = "suite20o-hunt5-lotp", PLAT = 2, CV = 31503 });
                var accId20o = c20o.API!.USER.ID;
                var ses20o = new SessionData { ID = (int)accId20o, CNT = 2, CV = 31503 };
                await PostAoAsync<SalonChooseResponse>(http20o, url20o, "/aoserver/nat/api/home/salon/Choose", ses20o,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = "トレジャ", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 }
                    });
                foreach (var tdf in ctx20o.ConfigStore.Current.Global.ForceTutorialDfs)
                    ctx20o.Db.MarkTutorialFinished(accId20o, tdf);

                var st20o = JsonSerializer.Deserialize<PlayerGameState>(ctx20o.Db.GetStateJson(accId20o))!;
                st20o.Party.MMB ??= [];
                var hero20o = st20o.Party.MMB.First(m => m.DF == 1);
                hero20o.LV = 10;
                hero20o.EXP = 950;
                foreach (var extraDf in new[] { 3, 4, 5, 6, 7 })
                {
                    if (st20o.Party.MMB.Any(m => m.DF == extraDf)) continue;
                    st20o.Party.MMB.Add(new PartyMemberData
                    {
                        DF = extraDf,
                        NA = $"Chara{extraDf}",
                        ICON = "./chara.png",
                        GEN = 2,
                        LV = 10,
                        EXP = 950,
                        LVCAP = 20,
                        GRD = 2,
                        ROLE = new MemberRoleData(),
                        CD_V = new int[9],
                        MK = new AppearanceInfoData { NAME = $"Chara{extraDf}", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 },
                        EQU = new EquipDataModel(),
                        CD_EQU = new EquipDataModel(),
                        BAL = []
                    });
                }
                st20o.Wealth.LIST ??= [];
                void SeedWealth(int wdf, int amt)
                {
                    var w = st20o.Wealth.LIST.FirstOrDefault(x => x.DF == wdf);
                    if (w is null)
                    {
                        w = new WealthInfoData { DF = wdf, CHG = new WealthCompensationData() };
                        st20o.Wealth.LIST.Add(w);
                    }
                    w.CHG ??= new WealthCompensationData();
                    w.CHG.GVN = Math.Max(w.CHG.GVN, amt);
                }
                SeedWealth((int)AoWealthType.Cole, 5000);
                SeedWealth((int)AoWealthType.Ether, 5000);
                SeedWealth((int)AoWealthType.InstantReturnTicket, 50);
                ctx20o.Db.SaveStateJson(accId20o, JsonSerializer.Serialize(st20o));
                ctx20o.StateSvc.EvictPlayerState(accId20o);

                // Sparse [1,3,5], remove slot 3, empty [] (valid idle companions DF=3..7; Hero DF=1 excluded per AC-01)
                var chHeroOnly = await PostAoAsync<HuntMemberChooseResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/member/Choose", ses20o,
                    new HuntMemberChooseRequest
                    {
                        HUNTID = 101,
                        HFM = new HuntFormData { FID = 1, FRM = [new FormationInfoData { NO = 1, DF = 1, IA = 1 }] }
                    });
                var chHeroAlias = await PostAoAsync<HuntMemberChooseResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/MemberChoose", ses20o,
                    new HuntMemberChooseRequest
                    {
                        HUNTID = 101,
                        HFM = new HuntFormData { FID = 1, FRM = [new FormationInfoData { NO = 1, DF = 1, IA = 1 }] }
                    });
                var heroRejectedOk = chHeroOnly.ERR == 0 && chHeroOnly.API?.HUNT?.HFM?.FRM is { Count: 0 }
                    && (chHeroOnly.API?.HUNT?.HRT.All(r => r.RATE == 0) ?? false)
                    && chHeroAlias.ERR == 0 && chHeroAlias.API?.HUNT?.HFM?.FRM is { Count: 0 };

                var chSparse = await PostAoAsync<HuntMemberChooseResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/member/Choose", ses20o,
                    new HuntMemberChooseRequest
                    {
                        HUNTID = 101,
                        HFM = new HuntFormData
                        {
                            FID = 1,
                            FRM =
                            [
                                new FormationInfoData { NO = 1, DF = 3, IA = 1 },
                                new FormationInfoData { NO = 3, DF = 4, IA = 2 },
                                new FormationInfoData { NO = 5, DF = 6, IA = 1 }
                            ]
                        }
                    });
                var sparseFrm = chSparse.API?.HUNT?.HFM?.FRM ?? [];
                var sparseOk = heroRejectedOk && chSparse.ERR == 0 && sparseFrm.Count == 3
                    && sparseFrm[0] is { NO: 1, DF: 3, IA: 1 }
                    && sparseFrm[1] is { NO: 3, DF: 4, IA: 2 }
                    && sparseFrm[2] is { NO: 5, DF: 6, IA: 1 };

                var chEmpty = await PostAoAsync<HuntMemberChooseResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/member/Choose", ses20o,
                    new HuntMemberChooseRequest { HUNTID = 101, HFM = new HuntFormData { FID = 1, FRM = [] } });
                var emptyOk = chEmpty.ERR == 0 && chEmpty.API?.HUNT?.HFM?.FRM is { Count: 0 }
                    && (chEmpty.API?.HUNT?.HRT.All(r => r.RATE == 0) ?? false);

                // Duplicate NO (preserves NO=2, puts overflow in slot 3), duplicate DF, out-of-range NO
                var chDupNo = await PostAoAsync<HuntMemberChooseResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/member/Choose", ses20o,
                    new HuntMemberChooseRequest
                    {
                        HUNTID = 101,
                        HFM = new HuntFormData
                        {
                            FID = 1,
                            FRM =
                            [
                                new FormationInfoData { NO = 1, DF = 5, IA = 1 },
                                new FormationInfoData { NO = 1, DF = 3, IA = 1 },
                                new FormationInfoData { NO = 2, DF = 4, IA = 1 }
                            ]
                        }
                    });
                var dupNoFrm = chDupNo.API?.HUNT?.HFM?.FRM ?? [];
                var dupNoOk = chDupNo.ERR == 0 && dupNoFrm.Count == 3
                    && dupNoFrm[0] is { NO: 1, DF: 5 }
                    && dupNoFrm[1] is { NO: 2, DF: 4 }
                    && dupNoFrm[2] is { NO: 3, DF: 3 };

                var chDupDf = await PostAoAsync<HuntMemberChooseResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/member/Choose", ses20o,
                    new HuntMemberChooseRequest
                    {
                        HUNTID = 101,
                        HFM = new HuntFormData
                        {
                            FID = 1,
                            FRM =
                            [
                                new FormationInfoData { NO = 1, DF = 5, IA = 1 },
                                new FormationInfoData { NO = 3, DF = 5, IA = 1 },
                                new FormationInfoData { NO = 4, DF = 4, IA = 1 }
                            ]
                        }
                    });
                var dupDfFrm = chDupDf.API?.HUNT?.HFM?.FRM ?? [];
                var dupDfOk = chDupDf.ERR == 0 && dupDfFrm.Count == 2
                    && dupDfFrm[0] is { NO: 1, DF: 5 }
                    && dupDfFrm[1] is { NO: 4, DF: 4 };

                var chOor = await PostAoAsync<HuntMemberChooseResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/member/Choose", ses20o,
                    new HuntMemberChooseRequest
                    {
                        HUNTID = 101,
                        HFM = new HuntFormData
                        {
                            FID = 1,
                            FRM =
                            [
                                new FormationInfoData { NO = 9, DF = 3, IA = 1 },
                                new FormationInfoData { NO = 2, DF = 4, IA = 1 }
                            ]
                        }
                    });
                var oorFrm = chOor.API?.HUNT?.HFM?.FRM ?? [];
                var oorOk = chOor.ERR == 0 && oorFrm.Count == 2
                    && oorFrm[0] is { NO: 1, DF: 3 }
                    && oorFrm[1] is { NO: 2, DF: 4 };

                // Legacy alias /com/hunt/MemberChoose preserves sparse [1,4]
                var chAlias = await PostAoAsync<HuntMemberChooseResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/MemberChoose", ses20o,
                    new HuntMemberChooseRequest
                    {
                        HUNTID = 101,
                        HFM = new HuntFormData
                        {
                            FID = 1,
                            FRM =
                            [
                                new FormationInfoData { NO = 1, DF = 3, IA = 1 },
                                new FormationInfoData { NO = 4, DF = 5, IA = 1 }
                            ]
                        }
                    });
                var aliasFrm = chAlias.API?.HUNT?.HFM?.FRM ?? [];
                var aliasOk = chAlias.ERR == 0 && aliasFrm.Count == 2
                    && aliasFrm[0] is { NO: 1, DF: 3 }
                    && aliasFrm[1] is { NO: 4, DF: 5 };

                // Sparse immediate Start+Result preserves NO=[1,3,5]
                _ = await PostAoAsync<HuntMemberChooseResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/member/Choose", ses20o,
                    new HuntMemberChooseRequest
                    {
                        HUNTID = 101,
                        HFM = new HuntFormData
                        {
                            FID = 1,
                            FRM =
                            [
                                new FormationInfoData { NO = 1, DF = 3, IA = 1 },
                                new FormationInfoData { NO = 3, DF = 4, IA = 1 },
                                new FormationInfoData { NO = 5, DF = 6, IA = 1 }
                            ]
                        }
                    });
                var spImm = await PostAoAsync<HuntStartResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/Start", ses20o,
                    new HuntStartRequest { HUNTID = 101, FID = 1, RTN = 1, WTHDF = 55 });
                var sparsePtOk = spImm.ERR == 0
                    && spImm.API?.HUNT?.HFM?.FID == 1
                    && (spImm.API?.HUNT?.HFM?.FRM.Select(f => f.NO).SequenceEqual([1, 3, 5]) ?? false)
                    && (spImm.API?.RSLT?.PT.Select(p => p.NO).SequenceEqual([1, 3, 5]) ?? false);

                // Recommend 5/5 -> Start (Wait) -> Result (Immediate ticket 55) grants EXP to all 5 matching NO=[1..5]
                var rec5 = await PostAoAsync<HuntRecommendResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/Recommend", ses20o,
                    new HuntRecommendRequest { HUNTID = 101, HFM = new HuntFormData { FID = 2 } });
                var rec5Nos = (rec5.API?.HUNT?.HFM?.FRM ?? []).Select(x => x.NO).ToArray();
                var st5 = await PostAoAsync<HuntStartResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/Start", ses20o,
                    new HuntStartRequest { HUNTID = 101, FID = 2, RTN = 0, WTHDF = 0 });
                var res5 = await PostAoAsync<HuntResultResponse>(http20o, url20o, "/aoserver/nat/api/com/hunt/Result", ses20o,
                    new HuntResultRequest { FID = 2, RTN = 1, WTHDF = 55 });
                var pt5 = res5.API?.RSLT?.PT ?? [];
                var fiveOk = rec5.ERR == 0 && rec5Nos.SequenceEqual([1, 2, 3, 4, 5])
                    && st5.ERR == 0 && st5.API?.HUNT?.HFM?.FRM.Count == 5
                    && res5.ERR == 0 && pt5.Count == 5
                    && pt5.Select(p => p.NO).SequenceEqual([1, 2, 3, 4, 5])
                    && pt5.All(p => p.AF.LV > p.BF.LV || p.AF.EXP > p.BF.EXP);

                // Sibling Gacha routes: /home/shop/gacha/lot/P & /home/shop/gacha/LotP
                var lotLower = await PostAoAsync<ShopGachaLotResponse>(http20o, url20o, "/aoserver/nat/api/home/shop/gacha/lot/P", ses20o,
                    new GachaLotSimpleRequest { DF = 20001 });
                var lotLegacy = await PostAoAsync<ShopGachaLotResponse>(http20o, url20o, "/aoserver/nat/api/home/shop/gacha/LotP", ses20o,
                    new GachaLotSimpleRequest { DF = 20001 });
                var lotPOk = lotLower.ERR == 0 && lotLower.API?.LOT.Count == 1
                    && lotLegacy.ERR == 0 && lotLegacy.API?.LOT.Count == 1;

                Check("20O Treasure Hunt 5-Slot / Exact Sparse NO / OG Route & Sibling Gacha lot/P (AC-04..AC-07)",
                    sparseOk && emptyOk && dupNoOk && dupDfOk && oorOk && aliasOk && sparsePtOk && fiveOk && lotPOk
                    && ctx20o.CatchAllCount == 0,
                    $"sparse={sparseOk}, empty={emptyOk}, dupNo={dupNoOk}, dupDf={dupDfOk}, oor={oorOk}, alias={aliasOk}, spPt={sparsePtOk}, five={fiveOk}(rec=[{string.Join(",", rec5Nos)}],pt={pt5.Count}), lotP={lotPOk}, catchAll={ctx20o.CatchAllCount}");
            }
            finally
            {
                await app20o.StopAsync();
            }

            // 20P: Field entry clears stale ActiveDungeon & Field battle never marks cached dungeon dspot.KILL = 1 (P1-5)
            var db20p = Path.Combine(tempRoot, "suite20p.db");
            var (app20p, ctx20p, url20p, _) = await StartTestServerAsync(db20p);
            try
            {
                using var http20p = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anon20p = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var c20p = await PostAoAsync<TitleUserCreateResponse>(http20p, url20p, "/aoserver/nat/api/title/user/Create", anon20p,
                    new CreateUserRequest { GUID = "suite20p-active-dgn-guard", PLAT = 2, CV = 31503 });
                var accId20p = c20p.API!.USER.ID;
                var ses20p = new SessionData { ID = (int)accId20p, CNT = 2, CV = 31503 };
                await PostAoAsync<SalonChooseResponse>(http20p, url20p, "/aoserver/nat/api/home/salon/Choose", ses20p,
                    new SalonChooseRequest
                    {
                        DF = 1,
                        MAKE = new AppearanceInfoData { NAME = "隔離", GEN = 1, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 }
                    });
                foreach (var tdf in ctx20p.ConfigStore.Current.Global.ForceTutorialDfs)
                    ctx20p.Db.MarkTutorialFinished(accId20p, tdf);
                var st20p = JsonSerializer.Deserialize<PlayerGameState>(ctx20p.Db.GetStateJson(accId20p))!;
                st20p.ClearedQuestDfs.Add(100001001);
                st20p.ClearedQuestDfs.Add(100004003);
                ctx20p.Db.SaveStateJson(accId20p, JsonSerializer.Serialize(st20p));
                ctx20p.StateSvc.EvictPlayerState(accId20p);

                // Seed ActiveDungeon (10001 1F) with cached enemy spot NO=1 (accessed via reflection since internal)
                var store20p = ctx20p.StateSvc.Store;
                var activeDgnProp = typeof(PlayerStateStore).GetProperty("ActiveDungeon", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!;
                var dgnCacheProp = typeof(PlayerStateStore).GetProperty("DungeonFloorCache", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!;
                var activeDgnDict = (System.Collections.Concurrent.ConcurrentDictionary<long, (int DungeonId, int FloorNo)>)activeDgnProp.GetValue(store20p)!;
                var dgnFloorDict = (System.Collections.Concurrent.ConcurrentDictionary<(long PlayerId, int DungeonId, int FloorNo), FieldDataPayload>)dgnCacheProp.GetValue(store20p)!;
                activeDgnDict[accId20p] = (10001, 1);
                dgnFloorDict[(accId20p, 10001, 1)] = new FieldDataPayload
                {
                    ENS = [new EnemySpotData { NO = 1, POS = 2001, DF = 201, LV = 6, RP = string.Empty, KILL = 0 }]
                };

                // 1) Field room/Create clears ActiveDungeon
                var rm20p = await PostAoAsync<ExploreRoomCreateResponse>(http20p, url20p, "/aoserver/nat/api/explore/room/Create", ses20p,
                    new ExploreRoomCreateRequest { DF = 1, PHO = "p20_room" });
                var clearedByCreate = !activeDgnDict.ContainsKey(accId20p);

                // 2) Re-seed stale ActiveDungeon, then field/Enter clears it too
                activeDgnDict[accId20p] = (10001, 1);
                _ = await PostAoAsync<FieldEnterResponse>(http20p, url20p, "/aoserver/nat/api/explore/field/Enter", ses20p,
                    new ExploreFieldEnterRequest { DF = 1 });
                var clearedByEnter = !activeDgnDict.ContainsKey(accId20p);

                // 3) Re-seed stale ActiveDungeon with NO=12024 matching field battle spotNo, then finish Field battle -> cached dspot.KILL must remain 0
                activeDgnDict[accId20p] = (10001, 1);
                var cachedFloor = new FieldDataPayload
                {
                    ENS = [new EnemySpotData { NO = 12024, POS = 2001, DF = 201, LV = 6, RP = string.Empty, KILL = 0 }]
                };
                dgnFloorDict[(accId20p, 10001, 1)] = cachedFloor;
                _ = await PostAoAsync<BattleStartResponse>(http20p, url20p, "/aoserver/nat/api/explore/field/battle/Start", ses20p,
                    new BattleStartRequest { BT = 12024 });
                var fin20p = await PostAoAsync<BattleFinishResponse>(http20p, url20p, "/aoserver/nat/api/explore/field/battle/Finish", ses20p,
                    new BattleFinishRequest { BT = 12024, KD = [new BattleKillEnemyRequest { NO = 1 }] });
                var dspotKillAfterFieldBattle = cachedFloor.ENS[0].KILL;

                Check("20P Field entry clears stale ActiveDungeon & Field battle never marks cached dungeon dspot.KILL=1 (P1-5)",
                    rm20p.ERR == 0 && clearedByCreate && clearedByEnter && fin20p.ERR == 0
                    && dspotKillAfterFieldBattle == 0 && ctx20p.CatchAllCount == 0,
                    $"clrCreate={clearedByCreate}, clrEnter={clearedByEnter}, dspotKill={dspotKillAfterFieldBattle}, catchAll={ctx20p.CatchAllCount}");
            }
            finally
            {
                await app20p.StopAsync();
            }

            // 20Q: Treasure Hunt v1.0.4 Deep Audit (AC-01..AC-06, AC-08 A1-all)
            var db20q = Path.Combine(tempRoot, "s20q_treasure_audit.db");
            var (app20q, ctx20q, url20q, _) = await StartTestServerAsync(db20q);
            try
            {
                using var http20q = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var anon20q = new SessionData { ID = 0, CNT = 1, CV = 31503 };
                var c20q = await PostAoAsync<TitleUserCreateResponse>(http20q, url20q, "/aoserver/nat/api/title/user/Create", anon20q,
                    new CreateUserRequest { GUID = "suite20q-treasure-v104", PLAT = 2, CV = 31503 });
                var accId20q = c20q.API!.USER.ID;
                var ses20q = new SessionData { ID = (int)accId20q, CNT = 2, CV = 31503 };
                await PostAoAsync<SalonChooseResponse>(http20q, url20q, "/aoserver/nat/api/home/salon/Choose", ses20q,
                    new SalonChooseRequest { DF = 1, MAKE = new AppearanceInfoData { NAME = "トレジャQ", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 } });
                foreach (var tdf in ctx20q.ConfigStore.Current.Global.ForceTutorialDfs)
                    ctx20q.Db.MarkTutorialFinished(accId20q, tdf);
                await PostAoAsync<HomeEnterResponse>(http20q, url20q, "/aoserver/nat/api/home/Enter", ses20q);

                // AC-02: Only Battle Party [1, 3] (zero idle companions) -> Recommend FRM=[], HRT=[0,0,0]; Start ERR=1 without spending Ether
                var st20q = JsonSerializer.Deserialize<PlayerGameState>(ctx20q.Db.GetStateJson(accId20q))!;
                st20q.Party.MMB ??= [];
                var expLv20q = st20q.Party.MMB[0].EXP_LV ?? [];
                static PartyMemberData MakeMmb(int df, int lv, int exp, List<ExpTableData> expLv) => new()
                {
                    DF = df, NA = $"C{df}", ICON = "./chara.png", GEN = 2, LV = lv, EXP = exp, LVCAP = 20, GRD = 2,
                    ROLE = new MemberRoleData(), CD_V = new int[9],
                    MK = new AppearanceInfoData { NAME = $"C{df}", GEN = 2, HAI = 1, HAI_C = 1, SKI = 1, FAC = 1, EYE = 1 },
                    EQU = new EquipDataModel { AC = [] }, CD_EQU = new EquipDataModel { AC = [] }, EXP_LV = expLv, BAL = []
                };
                st20q.Party.MMB[0].LV = 10;
                st20q.Party.MMB[0].EXP = 950;
                st20q.Party.MMB.Add(MakeMmb(3, 10, 950, expLv20q));
                st20q.Party.FRM = [new FormationInfoData { NO = 1, DF = 1, IA = 1 }, new FormationInfoData { NO = 2, DF = 3, IA = 1 }];
                st20q.Wealth.LIST ??= [];
                void SeedW(PlayerGameState st, int df, int amt)
                {
                    var wi = st.Wealth.LIST!.FirstOrDefault(w => w.DF == df);
                    if (wi is null) { wi = new WealthInfoData { DF = df, CHG = new WealthCompensationData() }; st.Wealth.LIST!.Add(wi); }
                    wi.CHG ??= new WealthCompensationData();
                    wi.CHG.GVN = Math.Max(wi.CHG.GVN, amt);
                }
                SeedW(st20q, 2, 5000);
                SeedW(st20q, 55, 10);
                ctx20q.Db.SaveStateJson(accId20q, JsonSerializer.Serialize(st20q));
                ctx20q.StateSvc.EvictPlayerState(accId20q);

                var recEmpty = await PostAoAsync<HuntRecommendResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/Recommend", ses20q,
                    new HuntRecommendRequest { HUNTID = 101, HFM = new HuntFormData { FID = 1 } });
                var chBattleBlocked = await PostAoAsync<HuntMemberChooseResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/member/Choose", ses20q,
                    new HuntMemberChooseRequest { HUNTID = 101, HFM = new HuntFormData { FID = 1, FRM = [new FormationInfoData { NO = 1, DF = 1, IA = 1 }, new FormationInfoData { NO = 2, DF = 3, IA = 1 }] } });
                var startNoIdle = await PostAoAsync<HuntStartResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/Start", ses20q,
                    new HuntStartRequest { HUNTID = 101, FID = 1, RTN = 0, WTHDF = 0 });
                var etherAfterFail = (startNoIdle.WTH?.LIST?.FirstOrDefault(w => w.DF == 2)?.CHG.GVN ?? 0) + (startNoIdle.WTH?.LIST?.FirstOrDefault(w => w.DF == 2)?.CHG.PRC ?? 0);
                var ac02Ok = recEmpty.ERR == 0 && recEmpty.API?.HUNT.HFM.FRM.Count == 0 && (recEmpty.API?.HUNT.HRT.All(r => r.RATE == 0) ?? false)
                    && chBattleBlocked.ERR == 0 && chBattleBlocked.API?.HUNT.HFM.FRM.Count == 0
                    && startNoIdle.ERR == 1 && etherAfterFail == 5000;

                // Seed 5 idle companions [4, 5, 6, 7, 3012] for AC-03, AC-04, AC-06
                st20q = JsonSerializer.Deserialize<PlayerGameState>(ctx20q.Db.GetStateJson(accId20q))!;
                foreach (var df in new[] { 4, 5, 6, 7, 3012 }) st20q.Party.MMB!.Add(MakeMmb(df, 10, 950, expLv20q));
                ctx20q.Db.SaveStateJson(accId20q, JsonSerializer.Serialize(st20q));
                ctx20q.StateSvc.EvictPlayerState(accId20q);

                // AC-06: HRT 0 -> 0 (1 member < ESS MinLv 10x2) -> 10000 (2 members) -> 0 (back down to 1)
                var hrt1 = await PostAoAsync<HuntMemberChooseResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/member/Choose", ses20q,
                    new HuntMemberChooseRequest { HUNTID = 101, HFM = new HuntFormData { FID = 1, FRM = [new FormationInfoData { NO = 1, DF = 4, IA = 1 }] } });
                var hrt2 = await PostAoAsync<HuntMemberChooseResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/member/Choose", ses20q,
                    new HuntMemberChooseRequest { HUNTID = 101, HFM = new HuntFormData { FID = 1, FRM = [new FormationInfoData { NO = 1, DF = 4, IA = 1 }, new FormationInfoData { NO = 2, DF = 5, IA = 1 }] } });
                var hrtBack0 = await PostAoAsync<HuntMemberChooseResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/member/Choose", ses20q,
                    new HuntMemberChooseRequest { HUNTID = 101, HFM = new HuntFormData { FID = 1, FRM = [new FormationInfoData { NO = 1, DF = 4, IA = 1 }] } });
                var ac06Ok = (hrt1.API?.HUNT.HRT.All(r => r.RATE == 0) ?? false)
                    && hrt2.API?.HUNT.HRT.Sum(r => r.RATE) == 10000
                    && (hrtBack0.API?.HUNT.HRT.All(r => r.RATE == 0) ?? false);

                // AC-03 & AC-04: Start(RTN=0) with [4, 5] -> all 4 party/member/Choose routes reject DF=4 with ERR=1 & synced PTY; Idle draft FID=2 loses member moved into Battle Party
                await PostAoAsync<HuntMemberChooseResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/member/Choose", ses20q,
                    new HuntMemberChooseRequest { HUNTID = 101, HFM = new HuntFormData { FID = 1, FRM = [new FormationInfoData { NO = 1, DF = 4, IA = 1 }, new FormationInfoData { NO = 2, DF = 5, IA = 1 }] } });
                var stRun = await PostAoAsync<HuntStartResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/Start", ses20q,
                    new HuntStartRequest { HUNTID = 101, FID = 1, RTN = 0, WTHDF = 0 });
                var startRoleOk = stRun.ERR == 0 && stRun.PTY?.MMB?.FirstOrDefault(m => m.DF == 4)?.ROLE is { ROLETYPE: 2, FID: 1 } r4 && !string.IsNullOrEmpty(r4.ROLETM);

                var fourRoutesOk = true;
                foreach (var pRoute in new[] { "home", "explore/field", "explore/dungeon", "explore/village" })
                {
                    var rejectRes = await PostAoAsync<ResponseDataCommon>(http20q, url20q, $"/aoserver/nat/api/{pRoute}/party/member/Choose", ses20q,
                        new PartyMemberChooseRequest { PT = [new FormationInfoData { NO = 1, DF = 1, IA = 1 }, new FormationInfoData { NO = 2, DF = 4, IA = 1 }] });
                    if (rejectRes.ERR != 1
                        || !(rejectRes.PTY?.FRM?.Select(f => f.DF).SequenceEqual([1, 3]) ?? false)
                        || rejectRes.PTY?.MMB?.FirstOrDefault(m => m.DF == 4)?.ROLE?.ROLETYPE != 2)
                    {
                        fourRoutesOk = false;
                    }
                }
                // Put DF=6 into Idle draft FID=2, then add DF=6 to Battle Party -> FID=2 draft must drop DF=6!
                await PostAoAsync<HuntMemberChooseResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/member/Choose", ses20q,
                    new HuntMemberChooseRequest { HUNTID = 101, HFM = new HuntFormData { FID = 2, FRM = [new FormationInfoData { NO = 1, DF = 6, IA = 1 }, new FormationInfoData { NO = 2, DF = 7, IA = 1 }] } });
                var pChooseOk = await PostAoAsync<ResponseDataCommon>(http20q, url20q, "/aoserver/nat/api/home/party/member/Choose", ses20q,
                    new PartyMemberChooseRequest { PT = [new FormationInfoData { NO = 1, DF = 1, IA = 1 }, new FormationInfoData { NO = 2, DF = 3, IA = 1 }, new FormationInfoData { NO = 3, DF = 6, IA = 1 }] });
                var statusAfterSwap = await PostAoAsync<HuntStatusResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/Status", ses20q);
                var fid2Draft = statusAfterSwap.API?.STS.FirstOrDefault(sl => sl.HFM.FID == 2)?.HFM.FRM ?? [];
                var draftCleanOk = pChooseOk.ERR == 0
                    && pChooseOk.PTY?.MMB?.FirstOrDefault(m => m.DF == 6)?.ROLE?.ROLETYPE == 1
                    && statusAfterSwap.PTY is not null
                    && fid2Draft.Select(f => f.DF).SequenceEqual([7]);
                var retRes = await PostAoAsync<HuntResultResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/Result", ses20q,
                    new HuntResultRequest { FID = 1, RTN = 2, WTHDF = 0 });
                var retireRoleOk = retRes.ERR == 0
                    && retRes.PTY?.MMB?.FirstOrDefault(m => m.DF == 4)?.ROLE is { ROLETYPE: 0, FID: 0, ROLETM: "" };

                // AC-05: Legacy save reconciliation (Idle draft cleaned; Running legacy Hunt preserved w/ BattleParty>Hunt priority; Result clears cleanly)
                var stLeg = JsonSerializer.Deserialize<PlayerGameState>(ctx20q.Db.GetStateJson(accId20q))!;
                stLeg.TreasureSlots =
                [
                    new TreasureSlotState { Fid = 1, HuntId = 101, Status = (int)AoHuntStatus.Idle, Members = [new FormationInfoData { NO = 1, DF = 1, IA = 1 }, new FormationInfoData { NO = 2, DF = 3, IA = 1 }, new FormationInfoData { NO = 3, DF = 7, IA = 1 }] },
                    new TreasureSlotState { Fid = 2, HuntId = 101, Status = (int)AoHuntStatus.Running, StartedAtUtc = DateTime.UtcNow.AddMinutes(-1), CompleteAtUtc = DateTime.UtcNow.AddMinutes(9), Members = [new FormationInfoData { NO = 1, DF = 1, IA = 1 }, new FormationInfoData { NO = 2, DF = 3, IA = 1 }, new FormationInfoData { NO = 3, DF = 3012, IA = 1 }] },
                    new TreasureSlotState { Fid = 3, HuntId = 0, Status = (int)AoHuntStatus.Idle, Members = [] }
                ];
                ctx20q.Db.SaveStateJson(accId20q, JsonSerializer.Serialize(stLeg));
                ctx20q.StateSvc.EvictPlayerState(accId20q);
                var legStatus = await PostAoAsync<HuntStatusResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/Status", ses20q);
                var legFid1 = legStatus.API?.STS.FirstOrDefault(sl => sl.HFM.FID == 1)?.HFM.FRM ?? [];
                var legFid2 = legStatus.API?.STS.FirstOrDefault(sl => sl.HFM.FID == 2)?.HFM.FRM ?? [];
                var legRoleOk = legStatus.PTY?.MMB?.FirstOrDefault(m => m.DF == 1)?.ROLE?.ROLETYPE == 1
                    && legStatus.PTY?.MMB?.FirstOrDefault(m => m.DF == 3)?.ROLE?.ROLETYPE == 1
                    && legStatus.PTY?.MMB?.FirstOrDefault(m => m.DF == 3012)?.ROLE is { ROLETYPE: 2, FID: 2 };
                var legFin = await PostAoAsync<HuntResultResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/Result", ses20q,
                    new HuntResultRequest { FID = 2, RTN = 1, WTHDF = 55 });
                var legPost = await PostAoAsync<HuntStatusResponse>(http20q, url20q, "/aoserver/nat/api/com/hunt/Status", ses20q);
                var ac05Ok = legFid1.Select(f => f.DF).SequenceEqual([7])
                    && legFid2.Select(f => f.DF).SequenceEqual([1, 3, 3012])
                    && legRoleOk
                    && legFin.ERR == 0 && (legFin.API?.RSLT?.PT.Count == 3)
                    && legPost.API?.STS.FirstOrDefault(sl => sl.HFM.FID == 2) is { STS: 0 } sl2Post && sl2Post.HFM.FRM.Count == 0
                    && legPost.PTY?.MMB?.FirstOrDefault(m => m.DF == 3012)?.ROLE is { ROLETYPE: 0, FID: 0, ROLETM: "" };

                // AC-08 (A1-all): Both AddHuntRewardItemLocked (40030089) AND QuestService.ReceivePresents put EC=0 equip into RCK (NOT EQU) & sync INFO.RCK.CNT
                var acc20q = ctx20q.Db.GetOrCreateByGuid("suite20q-treasure-v104", "Q", 2);
                var rckBefore = ctx20q.StateSvc.GetInventory(acc20q).RCK?.Count ?? 0;
                var equBefore = ctx20q.StateSvc.GetInventory(acc20q).EQU?.Count ?? 0;
                var addHuntMi = ctx20q.StateSvc.Treasure.GetType().GetMethod("AddHuntRewardItemLocked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!;
                ctx20q.StateSvc.Store.ExecuteLocked(acc20q, s =>
                {
                    var rwd = new List<PresentItemInfoData>();
                    var added = new List<InventoryInfoData>();
                    addHuntMi.Invoke(ctx20q.StateSvc.Treasure, [s, new TreasureHuntRewardItemSpec(40030089, 1, 70, 0), rwd, added]);
                    s.Presents.Add(new PresentInfoData
                    {
                        ID = 987654, TTL = "A1Test", MSG = "Equip", ICON = 0, EPR = "2099-12-31 23:59:59", SND = "2027-01-01 00:00:00",
                        ITEM = [new PresentItemInfoData { DF = 40030089, CNT = 1, QTY = 60, TRT = 0 }]
                    });
                    ctx20q.Db.SaveStateJson(accId20q, JsonSerializer.Serialize(s));
                });
                var recvEq = await PostAoAsync<PresentReceiveResponse>(http20q, url20q, "/aoserver/nat/api/home/present/Receive", ses20q,
                    new PresentReceiveRequest { LIST = [new PresentIdRequest { ID = 987654 }] });
                var invAfterA1 = ctx20q.StateSvc.GetInventory(acc20q);
                var ac08Ok = recvEq.ERR == 0
                    && (recvEq.INV_ADD?.RCK?.Any(x => x.DF == 40030089 && x.EC == 0) ?? false)
                    && (invAfterA1.RCK?.Count ?? 0) == rckBefore + 2
                    && invAfterA1.INFO?.RCK?.CNT == rckBefore + 2
                    && (invAfterA1.EQU?.Count ?? 0) == equBefore;

                Check("20Q Treasure Hunt v1.0.4 Audit (AC-02 0-idle, AC-03/04 4-route sync+draft clean, AC-05 legacy reconcile, AC-06 HRT transitions, AC-08 A1-all RCK)",
                    ac02Ok && ac06Ok && startRoleOk && fourRoutesOk && draftCleanOk && retireRoleOk && ac05Ok && ac08Ok && ctx20q.CatchAllCount == 0,
                    $"ac02={ac02Ok}, ac06={ac06Ok}, stRole={startRoleOk}, 4rt={fourRoutesOk}, draft={draftCleanOk}, ret={retireRoleOk}, ac05={ac05Ok}, ac08={ac08Ok}, catchAll={ctx20q.CatchAllCount}");
            }
            finally
            {
                await app20q.StopAsync();
                SqliteConnection.ClearAllPools();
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
