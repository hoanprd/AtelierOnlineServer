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
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length >= 1 && string.Equals(args[0], "--generate-checkpoints", StringComparison.OrdinalIgnoreCase))
        {
            var outDir = args.Length >= 2 ? args[1] : Path.Combine(AoPathResolver.FindRepoRoot(), "tests", "checkpoints");
            await GenerateCheckpointsAsync(outDir);
            return 0;
        }

        string? suiteFilter = null;
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--suite", StringComparison.OrdinalIgnoreCase))
                suiteFilter = args[i + 1].Trim();
        }

        var suites = new (string Tag, Func<Task> Run)[]
        {
            ("1", () => { RunUnitInvariantsSuite(); return Task.CompletedTask; }),
            ("2", RunInProcessHttpSuiteAsync),
            ("3", RunCsvConfigAndReloadSuiteAsync),
            ("4", RunLegacyMigrationAndGrowSuiteAsync),
            ("5", RunChapter3Area10DailyMissionAndTreasureSuiteAsync),
            ("6", RunStorageEquipQuestLevelAndArea10SuiteAsync),
            ("7", RunEquipmentEnhancementSuiteAsync),
            ("8", RunBattlePassivesAndAlchemySuiteAsync),
            ("9", RunPhase9EconomyTestsAsync),
            ("10", RunPhase2VillageDungeonCh45TestsAsync),
            ("10b", RunPhase2PostTestFixesTestsAsync),
            ("10c", RunQuestSmallPosSpawnTestsAsync),
            ("11", RunPhase3ACoreAndArea2TestsAsync),
            ("12", RunPhase3FullWorldAndMirrorTestsAsync),
            ("13", RunPhase3AcceptanceAuditSuiteAsync),
            ("14", RunPhase3BattleAndDropAuditSuiteAsync),
            ("15", RunPhase4EventAndRankingSuiteAsync),
            ("16", RunPhase5PackagingAndAccountSuiteAsync),
            ("17", RunPhase6LocalizationSuiteAsync),
            ("18", RunPhase7PrePublicCh0ToCh5EnPlaythroughSuiteAsync),
            ("19", () => { RunAssetOverlayVersionTagRegressionTest(); return Task.CompletedTask; }),
            ("20", RunArchitectureAndWalAuditSuiteAsync),
            ("21", RunCommunityWave4AuditSuiteAsync),
            ("22", RunGmToolStudioAuditSuiteAsync),
            ("23", RunDegreeTitleRewardsAuditSuiteAsync),
            ("24", RunDungeonQuestAreaFloorGateAuditSuiteAsync),
            ("25", RunGlobalInvariantAuditSuiteAsync),
        };

        var sw = Stopwatch.StartNew();
        Console.WriteLine("============================================================");
        Console.WriteLine("  AOOfflineServer Tier-1 Automated Smoke & Protocol Suite");
        if (!string.IsNullOrEmpty(suiteFilter))
            Console.WriteLine($"  Filter: --suite {suiteFilter}");
        Console.WriteLine("============================================================");

        var normalizedFilter = suiteFilter;
        if (!string.IsNullOrEmpty(normalizedFilter)
            && normalizedFilter.StartsWith("Suite", StringComparison.OrdinalIgnoreCase)
            && normalizedFilter.Length > 5)
        {
            normalizedFilter = normalizedFilter[5..];
        }

        var ran = 0;
        foreach (var (tag, run) in suites)
        {
            if (!string.IsNullOrEmpty(normalizedFilter)
                && !tag.Equals(normalizedFilter, StringComparison.OrdinalIgnoreCase)
                && !tag.StartsWith(normalizedFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            ran++;
            await run();
        }

        if (ran == 0)
        {
            Console.WriteLine($"[FAIL] No suite matched --suite '{suiteFilter}'");
            return 1;
        }

        sw.Stop();
        Console.WriteLine("------------------------------------------------------------");
        Console.WriteLine($"Summary: PASS={_passCount}, FAIL={_failCount} ({sw.Elapsed.TotalSeconds:F2}s)");
        return _failCount == 0 ? 0 : 1;
    }
}
