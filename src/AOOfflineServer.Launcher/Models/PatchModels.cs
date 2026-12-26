using System.Text.Json.Serialization;

namespace AOOfflineServer.Launcher.Models;

public sealed class InstalledVersionInfo
{
    public string Product { get; set; } = "AOOfflineServer";
    public string Version { get; set; } = "1.0.0";
    public string BaseVersion { get; set; } = "1.0.0";
    public string ApkVersion { get; set; } = "1.0.0";
    public string GameClientVersion { get; set; } = "3.15.3";
    public string BuiltUtc { get; set; } = string.Empty;
    public string UpdateFeedUrl { get; set; } = Services.PatchService.DefaultUpdateFeedUrl;
}

public sealed class UpdateFeedManifest
{
    public const string ExpectedFormat = "AOOfflineServer.UpdateFeed";
    public const int ExpectedSchemaVersion = 1;

    public string Format { get; set; } = ExpectedFormat;
    public int SchemaVersion { get; set; } = ExpectedSchemaVersion;
    public string Version { get; set; } = string.Empty;
    public string MinBaseVersion { get; set; } = "1.0.0";
    public string ReleasedUtc { get; set; } = string.Empty;
    public string PatchFileName { get; set; } = string.Empty;
    public string PatchUrl { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public bool IncludesLauncher { get; set; }
    public string MinApkVersion { get; set; } = "1.0.0";
    public string ApkNotice { get; set; } = string.Empty;
    public List<string> Changelog { get; set; } = [];
}

public sealed class PatchArchiveManifest
{
    public const string ExpectedFormat = "AOOfflineServer.Patch";
    public const int ExpectedSchemaVersion = 1;

    public string Format { get; set; } = ExpectedFormat;
    public int SchemaVersion { get; set; } = ExpectedSchemaVersion;
    public string Version { get; set; } = string.Empty;
    public string BaseVersion { get; set; } = "1.0.0";
    public string MinBaseVersion { get; set; } = "1.0.0";
    public string CreatedUtc { get; set; } = string.Empty;
    public bool IncludesLauncher { get; set; }
    public string MinApkVersion { get; set; } = "1.0.0";
    public string ApkNotice { get; set; } = string.Empty;
    public List<string> Changelog { get; set; } = [];
    public List<PatchFileEntry> Files { get; set; } = [];
    public List<string> DeleteFiles { get; set; } = [];
    public int BundleCountDelta { get; set; }
}

public sealed class PatchFileEntry
{
    public string Path { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public long Size { get; set; }
}

public sealed record PatchInspectionResult(
    string ZipPath,
    PatchArchiveManifest Manifest,
    long ArchiveSizeBytes,
    bool RequiresApkUpdate,
    bool IsUpgrade,
    bool IsSameVersion);

public sealed record PatchApplyProgress(
    string Stage,
    int Percent,
    string Detail);

public sealed class PatchApplyResult
{
    public bool Ok { get; set; }
    public string NewVersion { get; set; } = string.Empty;
    public int FilesApplied { get; set; }
    public int FilesDeleted { get; set; }
    public string BackupDbPath { get; set; } = string.Empty;
    public bool RequiresLauncherSelfSwap { get; set; }
    public string SwapScriptPath { get; set; } = string.Empty;
    public bool RequiresApkUpdate { get; set; }
    public string MinApkVersion { get; set; } = string.Empty;
    public string ApkNotice { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;

    [JsonIgnore]
    public bool ShouldCloseLauncherForSwap => Ok && RequiresLauncherSelfSwap && !string.IsNullOrEmpty(SwapScriptPath);
}

public static class SemVerUtil
{
    public static int Compare(string? a, string? b)
    {
        var pa = Parse(a);
        var pb = Parse(b);
        int c = pa.Major.CompareTo(pb.Major);
        if (c != 0) return c;
        c = pa.Minor.CompareTo(pb.Minor);
        if (c != 0) return c;
        return pa.Patch.CompareTo(pb.Patch);
    }

    public static (int Major, int Minor, int Patch) Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return (0, 0, 0);
        var s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        var dash = s.IndexOfAny(['-', '+']);
        if (dash >= 0) s = s[..dash];
        var parts = s.Split('.');
        int maj = parts.Length > 0 && int.TryParse(parts[0], out var m0) ? m0 : 0;
        int min = parts.Length > 1 && int.TryParse(parts[1], out var m1) ? m1 : 0;
        int pat = parts.Length > 2 && int.TryParse(parts[2], out var m2) ? m2 : 0;
        return (maj, min, pat);
    }
}
