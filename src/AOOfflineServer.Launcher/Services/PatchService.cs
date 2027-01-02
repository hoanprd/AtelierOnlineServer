using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using AOOfflineServer.Launcher.Models;

namespace AOOfflineServer.Launcher.Services;

/// <summary>
/// Unified cumulative patch engine for AOOfflineServer (Hybrid Option 3):
///   1) Online feed via static GitHub Releases CDN URL (zero API rate limit)
///   2) Offline .zip patches distributed via Discord
/// Enforces strict whitelist/blacklist rules, Zip-Slip checks, full per-file SHA-256 verification,
/// automatic SQLite backup, transactional rollback on I/O failure, and safe Windows self-swap for Launcher updates.
/// </summary>
public sealed class PatchService
{
    public const string DefaultUpdateFeedUrl =
        "https://github.com/hoanprd/AOOfflineServer-Updates/releases/latest/download/latest.json";
    public const string VersionRelPath = "server/version.json";
    public const string PatchManifestName = "patch_manifest.json";
    public const string StagingDirName = "_patch_staging";
    public const string LauncherExeName = "AOOfflineServer.Launcher.exe";

    private static readonly JsonSerializerOptions JsonReadOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly JsonSerializerOptions JsonWriteOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly string[] HardBlacklistPrefixes =
    [
        "data/backups/",
        "data/caches/",
        "data/enobb/",
        "client/",
        "tools/",
        "config/compiled/",
        "config/backups/",
        "_patch_staging/"
    ];

    private static readonly string[] HardBlacklistExact =
    [
        "launcher_settings.json",
        "server/appsettings.json",
        "server/appsettings.local.json",
        "appsettings.json",
        "appsettings.local.json",
        "server/version.json",
        "bundle_pack_manifest.json"
    ];

    private static readonly string[] AllowedPrefixes =
    [
        "server/",
        "config/table/",
        "config/banners/",
        "config/master_override/",
        "config/gm/",
        "localization/compiled/bundles/en/",
        "localization/compiled/banners/en/",
        "custombundles/",
        "data/master/",
        "data/spawnlist/"
    ];

    private static readonly string[] AllowedExact =
    [
        "config/readme.md",
        "localization/localization.csv",
        "localization/readme.md",
        "localization/compiled/loc_table.bin",
        "readme_huong_dan.txt"
    ];

    public InstalledVersionInfo ReadInstalledVersion(string appRoot)
    {
        var path = Path.Combine(appRoot, VersionRelPath.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(path))
        {
            try
            {
                var info = JsonSerializer.Deserialize<InstalledVersionInfo>(File.ReadAllText(path, Encoding.UTF8), JsonReadOpts);
                if (info is not null && !string.IsNullOrWhiteSpace(info.Version))
                {
                    if (string.IsNullOrWhiteSpace(info.BaseVersion)) info.BaseVersion = "1.0.0";
                    if (string.IsNullOrWhiteSpace(info.ApkVersion)) info.ApkVersion = "1.0.0";
                    if (string.IsNullOrWhiteSpace(info.UpdateFeedUrl)) info.UpdateFeedUrl = DefaultUpdateFeedUrl;
                    return info;
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[PatchService] " + ex.Message); }
        }
        return new InstalledVersionInfo();
    }

    public void WriteInstalledVersion(string appRoot, InstalledVersionInfo info)
    {
        var destPath = Path.Combine(appRoot, VersionRelPath.Replace('/', Path.DirectorySeparatorChar));
        var dir = Path.GetDirectoryName(destPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmpPath = destPath + ".tmp";
        File.WriteAllText(tmpPath, JsonSerializer.Serialize(info, JsonWriteOpts), new UTF8Encoding(false));
        File.Move(tmpPath, destPath, overwrite: true);
    }

    public string ResolveEffectiveFeedUrl(string appRoot, LauncherSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.UpdateFeedUrl))
            return settings.UpdateFeedUrl.Trim();
        var installed = ReadInstalledVersion(appRoot);
        if (!string.IsNullOrWhiteSpace(installed.UpdateFeedUrl))
            return installed.UpdateFeedUrl.Trim();
        return DefaultUpdateFeedUrl;
    }

    public async Task<UpdateFeedManifest> CheckOnlineUpdateAsync(string feedUrl, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(feedUrl))
            throw new InvalidOperationException("Update feed URL is empty.");

        using var handler = new HttpClientHandler { AllowAutoRedirect = true };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AOOfflineServer-Launcher", "1.0"));
        http.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true };

        using var resp = await http.GetAsync(feedUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var feed = JsonSerializer.Deserialize<UpdateFeedManifest>(json, JsonReadOpts)
            ?? throw new InvalidDataException("Update feed JSON is empty or invalid.");

        if (!string.Equals(feed.Format, UpdateFeedManifest.ExpectedFormat, StringComparison.Ordinal))
            throw new InvalidDataException($"Unexpected update feed format: '{feed.Format}'.");
        if (feed.SchemaVersion != UpdateFeedManifest.ExpectedSchemaVersion)
            throw new InvalidDataException($"Unsupported update feed schemaVersion: {feed.SchemaVersion}.");
        if (string.IsNullOrWhiteSpace(feed.Version))
            throw new InvalidDataException("Update feed is missing 'version'.");

        return feed;
    }

    public async Task DownloadPatchAsync(
        UpdateFeedManifest feed,
        string destZipPath,
        IProgress<PatchApplyProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(feed.PatchUrl))
            throw new InvalidDataException("Update feed does not contain a downloadable patchUrl.");
        if (string.IsNullOrWhiteSpace(feed.Sha256))
            throw new InvalidDataException("Update feed is missing SHA-256 checksum.");

        var destDir = Path.GetDirectoryName(destZipPath);
        if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);
        if (File.Exists(destZipPath)) File.Delete(destZipPath);

        using var handler = new HttpClientHandler { AllowAutoRedirect = true };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AOOfflineServer-Launcher", "1.0"));

        try
        {
            using var resp = await http.GetAsync(feed.PatchUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            var totalBytes = resp.Content.Headers.ContentLength ?? feed.SizeBytes;

            await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = new FileStream(destZipPath, FileMode.Create, FileAccess.Write, FileShare.None, 256 * 1024, useAsync: true);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            var buf = new byte[128 * 1024];
            long received = 0;
            var sw = Stopwatch.StartNew();
            var lastReport = TimeSpan.Zero;
            int read;
            while ((read = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, read), ct).ConfigureAwait(false);
                sha.AppendData(buf, 0, read);
                received += read;

                if (progress is not null && (sw.Elapsed - lastReport).TotalMilliseconds >= 120)
                {
                    lastReport = sw.Elapsed;
                    int pct = totalBytes > 0 ? Math.Clamp((int)(received * 100L / totalBytes), 0, 100) : 0;
                    double speedMb = sw.Elapsed.TotalSeconds > 0.1 ? (received / (1024.0 * 1024.0)) / sw.Elapsed.TotalSeconds : 0;
                    progress.Report(new PatchApplyProgress(
                        "Downloading",
                        pct,
                        $"{received / (1024.0 * 1024.0):F1} / {Math.Max(totalBytes, received) / (1024.0 * 1024.0):F1} MB ({speedMb:F1} MB/s)"));
                }
            }
            await dst.FlushAsync(ct).ConfigureAwait(false);

            var actualHash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
            var expectedHash = feed.Sha256.Trim().ToLowerInvariant();
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"SHA-256 mismatch! Expected {expectedHash}, got {actualHash}.");
            }
            progress?.Report(new PatchApplyProgress("Verified", 100, "Download SHA-256 verified."));
        }
        catch
        {
            try { if (File.Exists(destZipPath)) File.Delete(destZipPath); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[PatchService] " + ex.Message); }
            throw;
        }
    }

    public static string NormalizeAndValidatePatchPath(string rawRel, bool allowLauncherExe, bool forDelete)
    {
        if (string.IsNullOrWhiteSpace(rawRel))
            throw new InvalidDataException("Empty path in patch.");
        if (rawRel.Any(ch => ch < 32))
            throw new InvalidDataException($"Control character in patch path: '{rawRel}'.");

        var norm = rawRel.Replace('\\', '/');
        if (norm.StartsWith('/') || norm.Contains(':'))
            throw new InvalidDataException($"Absolute or drive path rejected: '{rawRel}'.");

        var segments = norm.Split('/');
        if (segments.Any(s => string.IsNullOrEmpty(s) || s == "." || s == ".."))
            throw new InvalidDataException($"Path traversal or invalid segment rejected: '{rawRel}'.");

        var low = norm.ToLowerInvariant();

        // Hard Blacklist — ALWAYS blocked for both overwrite and delete
        if (low.EndsWith(".db") || low.EndsWith(".db-wal") || low.EndsWith(".db-shm"))
            throw new InvalidDataException($"Protected database file blocked: '{norm}'.");

        foreach (var exact in HardBlacklistExact)
        {
            if (low == exact)
                throw new InvalidDataException($"Protected config/data file blocked: '{norm}'.");
        }
        foreach (var prefix in HardBlacklistPrefixes)
        {
            if (low.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException($"Protected directory blocked: '{norm}'.");
        }

        // Special Launcher exe rule
        if (string.Equals(low, LauncherExeName.ToLowerInvariant(), StringComparison.Ordinal))
        {
            if (!allowLauncherExe || forDelete)
                throw new InvalidDataException($"Launcher executable update not permitted here: '{norm}'.");
            return LauncherExeName;
        }

        // Hard Whitelist
        foreach (var exact in AllowedExact)
        {
            if (low == exact)
                return norm;
        }
        foreach (var prefix in AllowedPrefixes)
        {
            if (low.StartsWith(prefix, StringComparison.Ordinal))
                return norm;
        }

        throw new InvalidDataException($"Path outside patch whitelist rejected: '{norm}'.");
    }

    public PatchInspectionResult InspectPatchZip(string zipPath, InstalledVersionInfo installed)
    {
        if (!File.Exists(zipPath))
            throw new FileNotFoundException("Patch archive not found.", zipPath);

        long archiveSize = new FileInfo(zipPath).Length;
        using var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);

        var manifestEntry = zip.Entries.FirstOrDefault(e =>
            string.Equals(e.FullName.Replace('\\', '/').TrimStart('/'), PatchManifestName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Patch archive is missing '{PatchManifestName}'.");

        PatchArchiveManifest manifest;
        using (var ms = manifestEntry.Open())
        {
            manifest = JsonSerializer.Deserialize<PatchArchiveManifest>(ms, JsonReadOpts)
                ?? throw new InvalidDataException("patch_manifest.json is empty or invalid.");
        }

        if (!string.Equals(manifest.Format, PatchArchiveManifest.ExpectedFormat, StringComparison.Ordinal))
            throw new InvalidDataException($"Invalid patch format: '{manifest.Format}'.");
        if (manifest.SchemaVersion != PatchArchiveManifest.ExpectedSchemaVersion)
            throw new InvalidDataException($"Unsupported patch schemaVersion: {manifest.SchemaVersion}.");
        if (string.IsNullOrWhiteSpace(manifest.Version))
            throw new InvalidDataException("Patch manifest is missing 'version'.");

        if (SemVerUtil.Compare(installed.BaseVersion, manifest.MinBaseVersion) < 0)
        {
            throw new InvalidDataException(
                $"This patch requires base version >= {manifest.MinBaseVersion}, but installed base is {installed.BaseVersion}.");
        }

        // Validate every declared file and deleteFile against strict whitelist/blacklist
        var declared = new Dictionary<string, PatchFileEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in manifest.Files)
        {
            var safe = NormalizeAndValidatePatchPath(f.Path, manifest.IncludesLauncher, forDelete: false);
            if (string.IsNullOrWhiteSpace(f.Sha256))
                throw new InvalidDataException($"Missing SHA-256 for patch file '{safe}'.");
            if (declared.ContainsKey(safe))
                throw new InvalidDataException($"Duplicate file entry in patch manifest: '{safe}'.");
            f.Path = safe;
            declared[safe] = f;
        }

        var normalizedDeletes = new List<string>();
        foreach (var d in manifest.DeleteFiles)
        {
            var safe = NormalizeAndValidatePatchPath(d, allowLauncherExe: false, forDelete: true);
            normalizedDeletes.Add(safe);
        }
        manifest.DeleteFiles = normalizedDeletes;

        // Validate every zip entry against Zip-Slip + whitelist + 1:1 match with manifest.Files
        var actualEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue; // skip directory entries
            var rawName = entry.FullName.Replace('\\', '/');
            if (string.Equals(rawName, PatchManifestName, StringComparison.OrdinalIgnoreCase)) continue;
            var safe = NormalizeAndValidatePatchPath(rawName, manifest.IncludesLauncher, forDelete: false);
            if (!declared.ContainsKey(safe))
                throw new InvalidDataException($"Archive contains undeclared file not in manifest: '{safe}'.");
            if (!actualEntries.Add(safe))
                throw new InvalidDataException($"Duplicate archive entry: '{safe}'.");
        }

        foreach (var reqPath in declared.Keys)
        {
            if (!actualEntries.Contains(reqPath))
                throw new InvalidDataException($"Manifest declares missing file in archive: '{reqPath}'.");
        }

        bool hasLauncherFile = declared.ContainsKey(LauncherExeName);
        if (manifest.IncludesLauncher && !hasLauncherFile)
            throw new InvalidDataException("Manifest sets includesLauncher=true but Launcher executable is missing.");

        int cmp = SemVerUtil.Compare(manifest.Version, installed.Version);
        bool requiresApk = SemVerUtil.Compare(manifest.MinApkVersion, installed.ApkVersion) > 0
            || !string.IsNullOrWhiteSpace(manifest.ApkNotice);

        return new PatchInspectionResult(
            zipPath,
            manifest,
            archiveSize,
            requiresApk,
            IsUpgrade: cmp > 0,
            IsSameVersion: cmp == 0);
    }

    public async Task<PatchApplyResult> ApplyPatchZipAsync(
        string zipPath,
        string appRoot,
        DatabaseManagerService dbMgr,
        string dbPath,
        bool isReleaseMode,
        IProgress<PatchApplyProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!isReleaseMode)
        {
            return new PatchApplyResult
            {
                Ok = false,
                Message = "Blocked in Dev Repo Mode: patches can only be applied to a standalone Release installation."
            };
        }

        var installed = ReadInstalledVersion(appRoot);
        var inspection = InspectPatchZip(zipPath, installed);
        var manifest = inspection.Manifest;
        var rootFull = Path.GetFullPath(appRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        var stagingBase = Path.Combine(appRoot, StagingDirName);
        var runId = $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}";
        var runDir = Path.Combine(stagingBase, runId);
        var stageFilesDir = Path.Combine(runDir, "files");
        var rollbackDir = Path.Combine(runDir, "rollback");
        Directory.CreateDirectory(stageFilesDir);
        Directory.CreateDirectory(rollbackDir);

        string backupDbPath = string.Empty;
        var appliedCopies = new List<(string DestPath, bool ExistedBefore, string BackupPath)>();
        var deletedFiles = new List<(string DestPath, string BackupPath)>();
        bool touchedBundleData = false;
        bool stagedLauncher = false;

        try
        {
            // 1. Extract & verify SHA-256 of EVERY file into staging BEFORE touching live installation
            progress?.Report(new PatchApplyProgress("Verifying", 5, "Extracting and verifying file checksums..."));
            await Task.Run(() =>
            {
                var declared = manifest.Files.ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
                using var fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);

                var fileEntries = zip.Entries
                    .Where(e => !string.IsNullOrEmpty(e.Name) && !string.Equals(e.FullName.Replace('\\', '/'), PatchManifestName, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                int done = 0;
                var buf = new byte[128 * 1024];
                foreach (var entry in fileEntries)
                {
                    ct.ThrowIfCancellationRequested();
                    var safe = NormalizeAndValidatePatchPath(entry.FullName, manifest.IncludesLauncher, forDelete: false);
                    var meta = declared[safe];
                    var stagePath = Path.GetFullPath(Path.Combine(stageFilesDir, safe.Replace('/', Path.DirectorySeparatorChar)));
                    var stageRoot = Path.GetFullPath(stageFilesDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (!stagePath.StartsWith(stageRoot, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"Staging Zip-Slip rejected: '{safe}'.");

                    var parent = Path.GetDirectoryName(stagePath);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                    long bytesWritten = 0;
                    using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    using (var src = entry.Open())
                    using (var dst = new FileStream(stagePath, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024))
                    {
                        int r;
                        while ((r = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, r);
                            sha.AppendData(buf, 0, r);
                            bytesWritten += r;
                        }
                    }

                    var actualHash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
                    if (bytesWritten != meta.Size)
                        throw new InvalidDataException($"Size mismatch for '{safe}': expected {meta.Size}, got {bytesWritten}.");
                    if (!string.Equals(actualHash, meta.Sha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"SHA-256 mismatch for '{safe}': expected {meta.Sha256}, got {actualHash}.");

                    done++;
                    int pct = 5 + (int)(done * 45L / Math.Max(1, fileEntries.Count));
                    progress?.Report(new PatchApplyProgress("Verifying", pct, $"Verified {done}/{fileEntries.Count}: {safe}"));
                }
            }, ct).ConfigureAwait(false);

            // 2. Auto-backup SQLite save DB before modifying any live file
            if (!string.IsNullOrWhiteSpace(dbPath) && File.Exists(dbPath))
            {
                progress?.Report(new PatchApplyProgress("Backup", 55, "Backing up player database..."));
                backupDbPath = dbMgr.Backup(dbPath);
            }

            // 3. Apply non-Launcher files with full rollback journal
            progress?.Report(new PatchApplyProgress("Applying", 60, "Applying updated files..."));
            int appliedCount = 0;
            int totalOps = Math.Max(1, manifest.Files.Count + manifest.DeleteFiles.Count);
            int opIdx = 0;

            foreach (var f in manifest.Files)
            {
                ct.ThrowIfCancellationRequested();
                var safe = f.Path;
                if (string.Equals(safe, LauncherExeName, StringComparison.OrdinalIgnoreCase))
                {
                    stagedLauncher = true;
                    opIdx++;
                    continue;
                }

                var stagePath = Path.Combine(stageFilesDir, safe.Replace('/', Path.DirectorySeparatorChar));
                var destPath = Path.GetFullPath(Path.Combine(appRoot, safe.Replace('/', Path.DirectorySeparatorChar)));
                if (!destPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Destination Zip-Slip rejected: '{safe}'.");

                var backupPath = Path.Combine(rollbackDir, safe.Replace('/', Path.DirectorySeparatorChar));
                bool existed = File.Exists(destPath);
                if (existed)
                {
                    var bDir = Path.GetDirectoryName(backupPath);
                    if (!string.IsNullOrEmpty(bDir)) Directory.CreateDirectory(bDir);
                    File.Copy(destPath, backupPath, overwrite: true);
                }
                appliedCopies.Add((destPath, existed, backupPath));

                var dDir = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(dDir)) Directory.CreateDirectory(dDir);
                File.Copy(stagePath, destPath, overwrite: true);
                appliedCount++;
                opIdx++;

                if (IsBundleDataPath(safe)) touchedBundleData = true;
                progress?.Report(new PatchApplyProgress("Applying", 60 + (int)(opIdx * 30L / totalOps), safe));
            }

            // 4. Process safe deleteFiles (never blacklisted)
            int deletedCount = 0;
            foreach (var delRel in manifest.DeleteFiles)
            {
                ct.ThrowIfCancellationRequested();
                var destPath = Path.GetFullPath(Path.Combine(appRoot, delRel.Replace('/', Path.DirectorySeparatorChar)));
                if (!destPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Delete Zip-Slip rejected: '{delRel}'.");
                if (File.Exists(destPath))
                {
                    var backupPath = Path.Combine(rollbackDir, delRel.Replace('/', Path.DirectorySeparatorChar));
                    var bDir = Path.GetDirectoryName(backupPath);
                    if (!string.IsNullOrEmpty(bDir)) Directory.CreateDirectory(bDir);
                    File.Copy(destPath, backupPath, overwrite: true);
                    deletedFiles.Add((destPath, backupPath));
                    File.Delete(destPath);
                    deletedCount++;
                    if (IsBundleDataPath(delRel)) touchedBundleData = true;
                }
                opIdx++;
            }

            // 5. Invalidate compiled caches so server recompiles CSV & EN OBB index cleanly on next start
            progress?.Report(new PatchApplyProgress("Finalizing", 93, "Refreshing compiled caches & version metadata..."));
            DeleteIfExists(Path.Combine(appRoot, "config", "compiled", "game_config.json"));
            DeleteIfExists(Path.Combine(appRoot, "config", "compiled", "en_obb_index.json"));

            // 6. Keep bundle_pack_manifest.json aligned if bundles were added/removed so Launcher badge stays accurate
            if (touchedBundleData)
                RefreshBundlePackManifestCounts(appRoot);

            // 7. Stage Launcher self-swap script BEFORE updating server/version.json (P1-2)
            string swapScriptPath = string.Empty;
            string stagedNewExePath = string.Empty;
            if (manifest.IncludesLauncher && stagedLauncher)
            {
                var stagedExe = Path.Combine(stageFilesDir, LauncherExeName);
                stagedNewExePath = Path.Combine(stagingBase, LauncherExeName + ".new");
                File.Copy(stagedExe, stagedNewExePath, overwrite: true);
                swapScriptPath = WriteLauncherSwapScript(appRoot, stagingBase, stagedNewExePath, manifest.Version);
                appliedCount++;
            }
            appliedCopies.AddRange(new[] { (stagedNewExePath, false, string.Empty), (swapScriptPath, false, string.Empty) }
                .Where(x => !string.IsNullOrEmpty(x.Item1)));

            // 8. Back up & update server/version.json atomically (preserve ApkVersion & UpdateFeedUrl)
            var versionDestPath = Path.Combine(appRoot, VersionRelPath.Replace('/', Path.DirectorySeparatorChar));
            var versionBackupPath = Path.Combine(rollbackDir, VersionRelPath.Replace('/', Path.DirectorySeparatorChar));
            bool versionExisted = File.Exists(versionDestPath);
            if (versionExisted)
            {
                var vDir = Path.GetDirectoryName(versionBackupPath);
                if (!string.IsNullOrEmpty(vDir)) Directory.CreateDirectory(vDir);
                File.Copy(versionDestPath, versionBackupPath, overwrite: true);
            }
            appliedCopies.Add((versionDestPath, versionExisted, versionBackupPath));

            var nextInstalled = new InstalledVersionInfo
            {
                Product = installed.Product,
                Version = manifest.Version,
                BaseVersion = installed.BaseVersion,
                ApkVersion = installed.ApkVersion,
                GameClientVersion = installed.GameClientVersion,
                BuiltUtc = manifest.CreatedUtc,
                UpdateFeedUrl = installed.UpdateFeedUrl
            };
            WriteInstalledVersion(appRoot, nextInstalled);

            // Only clean staging immediately when no external Launcher swap script needs it
            if (!manifest.IncludesLauncher || string.IsNullOrEmpty(swapScriptPath))
            {
                CleanupStaging(appRoot);
            }

            progress?.Report(new PatchApplyProgress("Complete", 100, $"Updated to v{manifest.Version}."));
            return new PatchApplyResult
            {
                Ok = true,
                NewVersion = manifest.Version,
                FilesApplied = appliedCount,
                FilesDeleted = deletedCount,
                BackupDbPath = backupDbPath,
                RequiresLauncherSelfSwap = !string.IsNullOrEmpty(swapScriptPath),
                SwapScriptPath = swapScriptPath,
                RequiresApkUpdate = inspection.RequiresApkUpdate,
                MinApkVersion = manifest.MinApkVersion,
                ApkNotice = manifest.ApkNotice,
                Message = $"Updated to v{manifest.Version} ({appliedCount} file(s) applied, {deletedCount} removed)."
            };
        }
        catch (Exception ex)
        {
            // Rollback every touched file in reverse order
            for (int i = appliedCopies.Count - 1; i >= 0; i--)
            {
                var (dest, existed, bak) = appliedCopies[i];
                try
                {
                    if (existed && File.Exists(bak)) File.Copy(bak, dest, overwrite: true);
                    else if (!existed && File.Exists(dest)) File.Delete(dest);
                }
                catch (Exception innerEx) { System.Diagnostics.Debug.WriteLine("[PatchService] " + innerEx.Message); }
            }
            foreach (var (dest, bak) in deletedFiles)
            {
                try
                {
                    if (File.Exists(bak)) File.Copy(bak, dest, overwrite: true);
                }
                catch (Exception innerEx) { System.Diagnostics.Debug.WriteLine("[PatchService] " + innerEx.Message); }
            }
            try { if (Directory.Exists(runDir)) Directory.Delete(runDir, recursive: true); } catch (Exception innerEx) { System.Diagnostics.Debug.WriteLine("[PatchService] " + innerEx.Message); }
            return new PatchApplyResult
            {
                Ok = false,
                BackupDbPath = backupDbPath,
                Message = $"Patch failed and was rolled back: {ex.Message}"
            };
        }
    }

    public void CleanupStaging(string appRoot)
    {
        var staging = Path.Combine(appRoot, StagingDirName);
        if (!Directory.Exists(staging)) return;
        try
        {
            if (ChildProcessGuard.IsPathInsideDirectory(Environment.CurrentDirectory, staging)
                || string.Equals(Path.GetFullPath(Environment.CurrentDirectory).TrimEnd(Path.DirectorySeparatorChar),
                    Path.GetFullPath(staging).TrimEnd(Path.DirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase))
            {
                Environment.CurrentDirectory = appRoot;
            }
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[PatchService] CWD reset: " + ex.Message); }

        for (int attempt = 1; attempt <= 5; attempt++)
        {
            try
            {
                Directory.Delete(staging, recursive: true);
                return;
            }
            catch (Exception ex) when (attempt < 5 && (ex is IOException or UnauthorizedAccessException))
            {
                System.Diagnostics.Debug.WriteLine($"[PatchService] CleanupStaging retry {attempt}/5: {ex.Message}");
                Thread.Sleep(250);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[PatchService] " + ex.Message);
                return;
            }
        }
    }

    private static bool IsBundleDataPath(string normPath)
    {
        var low = normPath.ToLowerInvariant();
        return low.StartsWith("custombundles/", StringComparison.Ordinal)
            || low.StartsWith("data/master/", StringComparison.Ordinal)
            || low.StartsWith("data/spawnlist/", StringComparison.Ordinal)
            || low.StartsWith("localization/compiled/bundles/en/", StringComparison.Ordinal)
            || low.StartsWith("localization/compiled/banners/en/", StringComparison.Ordinal);
    }

    private static void RefreshBundlePackManifestCounts(string appRoot)
    {
        var manPath = Path.Combine(appRoot, BundlePackService.ManifestFileName);
        if (!File.Exists(manPath)) return;
        try
        {
            int cache = CountFiles(Path.Combine(appRoot, "data", "Caches"));
            int custom = CountFiles(Path.Combine(appRoot, "CustomBundles"));
            int enObb = CountFiles(Path.Combine(appRoot, "data", "EnObb"));
            int master = CountFiles(Path.Combine(appRoot, "data", "master"));
            int spawn = CountFiles(Path.Combine(appRoot, "data", "SpawnList"));
            int locEn = CountFiles(Path.Combine(appRoot, "localization", "compiled", "bundles", "en"))
                + CountFiles(Path.Combine(appRoot, "localization", "compiled", "banners", "en"));
            int total = cache + custom + enObb + master + spawn + locEn;
            var prev = JsonSerializer.Deserialize<BundlePackManifest>(File.ReadAllText(manPath, Encoding.UTF8), JsonReadOpts);
            var updated = new BundlePackManifest(
                DateTime.UtcNow.ToString("O"),
                total,
                prev?.TotalBytes ?? 0,
                cache,
                custom,
                enObb,
                master,
                spawn,
                locEn);
            File.WriteAllText(manPath, JsonSerializer.Serialize(updated, JsonWriteOpts), new UTF8Encoding(false));
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[PatchService] " + ex.Message); }
    }

    private static string WriteLauncherSwapScript(string appRoot, string stagingBase, string newExePath, string newVersion)
    {
        var pid = Environment.ProcessId;
        var targetExe = Path.Combine(appRoot, LauncherExeName);
        var backupExe = targetExe + ".bak";
        var scriptPath = Path.Combine(stagingBase, "apply_launcher_update.cmd");
        var skipRelaunch = string.Equals(Environment.GetEnvironmentVariable("AO_SKIP_POST_SWAP_RELAUNCH"), "1", StringComparison.Ordinal);

        var relaunchLine = skipRelaunch
            ? "echo [SWAP] Headless skip relaunch requested."
            : $"start \"\" /D \"{appRoot}\" \"{targetExe}\" --wait-restart --post-update {newVersion}";

        var script = $"""
            @echo off
            setlocal enableextensions
            set "PID={pid}"
            set "SRC={newExePath}"
            set "DST={targetExe}"
            set "BAK={backupExe}"
            set "LOG={Path.Combine(stagingBase, "swap.log")}"
            echo [SWAP] Waiting for PID %PID% to exit... > "%LOG%"
            set /a WAIT=0
            :wait_loop
            tasklist /FI "PID eq %PID%" /FO CSV /NH 2>NUL | findstr /C:",\"%PID%\"," >NUL
            if not errorlevel 1 (
                set /a WAIT+=1
                if %WAIT% GEQ 40 goto do_swap
                ping -n 2 127.0.0.1 >NUL
                goto wait_loop
            )
            :do_swap
            set /a TRY=0
            :retry_loop
            set /a TRY+=1
            if exist "%BAK%" del /f /q "%BAK%" >NUL 2>&1
            if exist "%DST%" move /y "%DST%" "%BAK%" >> "%LOG%" 2>&1
            move /y "%SRC%" "%DST%" >> "%LOG%" 2>&1
            if errorlevel 1 (
                echo [SWAP] Retry %TRY%/8 failed... >> "%LOG%"
                if exist "%BAK%" if not exist "%DST%" move /y "%BAK%" "%DST%" >> "%LOG%" 2>&1
                if %TRY% GEQ 8 (
                    echo [SWAP] ABORTED - restored backup if present. >> "%LOG%"
                    exit /b 1
                )
                ping -n 2 127.0.0.1 >NUL
                goto retry_loop
            )
            if exist "%BAK%" del /f /q "%BAK%" >NUL 2>&1
            echo [SWAP] SUCCESS - Launcher updated to v{newVersion} >> "%LOG%"
            {relaunchLine}
            exit /b 0
            """;

        File.WriteAllText(scriptPath, script.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(false));
        return scriptPath;
    }

    private static void DeleteIfExists(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[PatchService] " + ex.Message); }
    }

    private static int CountFiles(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        try { return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count(); }
        catch { return 0; }
    }
}
