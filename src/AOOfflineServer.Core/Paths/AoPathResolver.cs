namespace AOOfflineServer.Core.Paths;

/// <summary>
/// Resolves repository root, relative config/asset folders, and optional environment or
/// machine-local appsettings.Local.json overrides with zero hardcoded drive paths.
/// </summary>
public static class AoPathResolver
{
    public const string SolutionFileName = "AOOfflineServer.sln";
    public const string ServerProjectFolder = "AOOfflineServer";

    public static bool IsDevRepo(string root) =>
        !string.IsNullOrWhiteSpace(root) && File.Exists(Path.Combine(root, SolutionFileName));

    public static string FindRepoRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            if (string.IsNullOrWhiteSpace(start) || !Directory.Exists(start)) continue;
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, SolutionFileName))
                    || File.Exists(Path.Combine(dir.FullName, "config", "table", "GlobalConfig.csv")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }
        return Environment.CurrentDirectory;
    }

    public static string ResolveRepoOrEnvPath(
        string? configuredPath,
        string? envVarName,
        string repoRelativeFallback,
        string? baseRootOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(envVarName))
        {
            var envVal = Environment.GetEnvironmentVariable(envVarName);
            if (!string.IsNullOrWhiteSpace(envVal))
            {
                return Path.GetFullPath(envVal.Trim());
            }
        }

        var root = string.IsNullOrWhiteSpace(baseRootOverride) ? FindRepoRoot() : Path.GetFullPath(baseRootOverride);
        var target = string.IsNullOrWhiteSpace(configuredPath) ? repoRelativeFallback : configuredPath.Trim();
        return Path.IsPathRooted(target)
            ? Path.GetFullPath(target)
            : Path.GetFullPath(Path.Combine(root, target));
    }

    public static IEnumerable<string> GetLocalSettingsCandidates(string contentRootPath, string repoRoot)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string[] raw =
        [
            Path.Combine(repoRoot, "src", ServerProjectFolder, "appsettings.Local.json"),
            Path.Combine(contentRootPath, "appsettings.Local.json"),
            Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json")
        ];
        foreach (var p in raw)
        {
            var full = Path.GetFullPath(p);
            if (seen.Add(full)) yield return full;
        }
    }
}
