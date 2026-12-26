using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AOOfflineServer.Launcher.Services;

public sealed record BundlePackManifest(
    string GeneratedUtc,
    int TotalFiles,
    long TotalBytes,
    int CacheFiles,
    int CustomFiles,
    int EnObbFiles,
    int MasterFiles,
    int SpawnListFiles,
    int LocEnFiles = 0);

public sealed record BundleStatus(
    bool IsReady,
    int CacheFiles,
    int CustomFiles,
    int EnObbFiles,
    int MasterFiles,
    int SpawnListFiles,
    int ExpectedTotal,
    string Summary,
    int CurrentTotal = 0);

public sealed record BundleImportProgress(
    int FilesDone,
    int TotalFiles,
    long BytesDone,
    long TotalBytes,
    string CurrentEntry);

/// <summary>
/// Inspects local server bundle directories and extracts single (.zip) or multi-part
/// (.zip.001/.002/...) AO_BundlePack archives straight into the server folders with
/// zero external dependencies and full Zip-Slip protection.
/// </summary>
public sealed class BundlePackService
{
    public const string ManifestFileName = "bundle_pack_manifest.json";

    public BundleStatus Inspect(
        string appRoot,
        string cacheDir,
        string customBundlesDir,
        string enObbDir,
        string masterDir,
        string spawnListDir)
    {
        int cacheCount = CountFilesSafe(cacheDir);
        int customCount = CountFilesSafe(customBundlesDir);
        int enObbCount = CountFilesSafe(enObbDir);
        int masterCount = CountFilesSafe(masterDir);
        int spawnCount = CountFilesSafe(spawnListDir);

        var headerHash = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes("assetHeader.dat"))).ToLowerInvariant();
        var hasHeader = !string.IsNullOrEmpty(cacheDir) && File.Exists(Path.Combine(cacheDir, headerHash));
        var hasCustomManifest = !string.IsNullOrEmpty(customBundlesDir) && File.Exists(Path.Combine(customBundlesDir, "custom_manifest.json"));

        int expectedTotal = 0;
        var manPath = Path.Combine(appRoot, ManifestFileName);
        if (File.Exists(manPath))
        {
            try
            {
                var man = JsonSerializer.Deserialize<BundlePackManifest>(
                    File.ReadAllText(manPath, Encoding.UTF8),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (man is not null) expectedTotal = man.TotalFiles;
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[BundlePackService] " + ex.Message); }
        }

        int locEnBundles = CountFilesSafe(Path.Combine(appRoot, "localization", "compiled", "bundles", "en"));
        int locEnBanners = CountFilesSafe(Path.Combine(appRoot, "localization", "compiled", "banners", "en"));
        int locEnCount = locEnBundles + locEnBanners;

        int currentTotal = cacheCount + customCount + enObbCount + masterCount + spawnCount + locEnCount;
        bool ready = hasHeader && hasCustomManifest && masterCount >= 35 && spawnCount >= 70 && customCount >= 8000;
        if (expectedTotal > 0)
            ready = ready && currentTotal >= expectedTotal - 10;

        bool hasEnBundles = File.Exists(Path.Combine(appRoot, "localization", "compiled", "bundles", "en", "loc_manifest.json"));
        var enTag = hasEnBundles ? Loc.T("LNC_BUNDLE_EN_TAG", ", EN=OK") : string.Empty;

        string summary;
        if (ready)
        {
            summary = Loc.F("LNC_BUNDLE_READY_FMT", "Sẵn sàng ({0} files | Custom={1}, Cache={2}, EnObb={3}, Master={4}{5})",
                currentTotal.ToString("N0"), customCount.ToString("N0"), cacheCount.ToString("N0"), enObbCount.ToString("N0"), masterCount, enTag);
        }
        else if (currentTotal == 0 || !hasHeader)
        {
            summary = Loc.T("LNC_BUNDLE_MISSING_FMT", "Chưa bơm gói Bundle! Hãy bấm 'Bơm Gói Bundle (.zip)' để nạp dữ liệu cho server local.");
        }
        else
        {
            summary = Loc.F("LNC_BUNDLE_PARTIAL_FMT", "Thiếu dữ liệu (Hiện có {0} files | Header={1}, Custom={2}, Master={3})",
                currentTotal.ToString("N0"), hasHeader, customCount.ToString("N0"), masterCount);
        }

        return new BundleStatus(ready, cacheCount, customCount, enObbCount, masterCount, spawnCount, expectedTotal, summary, currentTotal);
    }

    public List<string> FindNearbyPacks(string appRoot)
    {
        var found = new List<string>();
        var dirs = new List<string> { appRoot, Path.Combine(appRoot, "packs") };
        var parent = Directory.GetParent(appRoot)?.FullName;
        if (!string.IsNullOrEmpty(parent)) dirs.Add(parent);

        foreach (var d in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(d)) continue;
            try
            {
                found.AddRange(Directory.GetFiles(d, "AO_BundlePack*.zip"));
                found.AddRange(Directory.GetFiles(d, "AO_BundlePack*.zip.001"));
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[BundlePackService] " + ex.Message); }
        }
        return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<BundleImportProgress> ImportBundlePackAsync(
        string packPath,
        string targetRoot,
        IProgress<BundleImportProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!File.Exists(packPath))
            throw new FileNotFoundException("Không tìm thấy file Bundle Pack.", packPath);

        var parts = ResolveArchiveParts(packPath);
        Directory.CreateDirectory(targetRoot);
        var targetFull = Path.GetFullPath(targetRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        return await Task.Run(() =>
        {
            using Stream archiveStream = parts.Count == 1
                ? new FileStream(parts[0], FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024)
                : new ConcatenatedFileStream(parts);

            using var zip = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: false);
            var validEntries = zip.Entries
                .Where(e => !string.IsNullOrEmpty(e.Name))
                .ToList();

            int totalFiles = validEntries.Count;
            long totalBytes = validEntries.Sum(e => e.Length);
            int filesDone = 0;
            long bytesDone = 0;
            var lastReport = DateTime.UtcNow;

            var buf = new byte[1024 * 1024];
            foreach (var entry in validEntries)
            {
                ct.ThrowIfCancellationRequested();

                var normName = entry.FullName.Replace('\\', '/').TrimStart('/');
                if (!normName.StartsWith("data/", StringComparison.OrdinalIgnoreCase)
                    && !normName.StartsWith("CustomBundles/", StringComparison.OrdinalIgnoreCase)
                    && !normName.StartsWith("localization/", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(normName, ManifestFileName, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Gói Bundle chứa đường dẫn không hợp lệ: '{entry.FullName}'");
                }

                var destPath = Path.GetFullPath(Path.Combine(targetRoot, normName.Replace('/', Path.DirectorySeparatorChar)));
                if (!destPath.StartsWith(targetFull, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Chặn Zip-Slip: '{entry.FullName}'");

                var destDir = Path.GetDirectoryName(destPath);
                if (!string.IsNullOrEmpty(destDir))
                    Directory.CreateDirectory(destDir);

                if (File.Exists(destPath) && new FileInfo(destPath).Length == entry.Length && !string.Equals(normName, ManifestFileName, StringComparison.OrdinalIgnoreCase))
                {
                    filesDone++;
                    bytesDone += entry.Length;
                }
                else
                {
                    using var src = entry.Open();
                    using var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024);
                    int read;
                    while ((read = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        dst.Write(buf, 0, read);
                        bytesDone += read;
                    }
                    filesDone++;
                }

                if (progress is not null && ((DateTime.UtcNow - lastReport).TotalMilliseconds >= 120 || filesDone == totalFiles))
                {
                    lastReport = DateTime.UtcNow;
                    progress.Report(new BundleImportProgress(filesDone, totalFiles, bytesDone, totalBytes, normName));
                }
            }

            // Force server AoAssetStore to rebuild path-specific EN OBB index on next load
            var staleIdx = Path.Combine(targetRoot, "config", "compiled", "en_obb_index.json");
            if (File.Exists(staleIdx))
            {
                try { File.Delete(staleIdx); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[BundlePackService] " + ex.Message); }
            }

            var finalProg = new BundleImportProgress(filesDone, totalFiles, bytesDone, totalBytes, "Hoàn tất!");
            progress?.Report(finalProg);
            return finalProg;
        }, ct).ConfigureAwait(false);
    }

    public static List<string> ResolveArchiveParts(string selectedPath)
    {
        if (selectedPath.EndsWith(".001", StringComparison.OrdinalIgnoreCase))
        {
            var basePrefix = selectedPath[..^3]; // keeps trailing '.'
            var parts = new List<string>();
            for (int i = 1; i <= 999; i++)
            {
                var p = $"{basePrefix}{i:D3}";
                if (!File.Exists(p)) break;
                parts.Add(p);
            }
            if (parts.Count == 0)
                throw new FileNotFoundException("Không tìm thấy mảnh .001 của gói Bundle.", selectedPath);
            return parts;
        }
        return [selectedPath];
    }

    private static int CountFilesSafe(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return 0;
        try { return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count(); }
        catch { return 0; }
    }

    /// <summary>
    /// Seekable read-only stream over split binary parts (.001, .002, ...) so ZipArchive
    /// reads multi-part archives directly with zero temporary concatenation copy.
    /// </summary>
    private sealed class ConcatenatedFileStream : Stream
    {
        private readonly FileStream[] _streams;
        private readonly long[] _offsets;
        private readonly long _totalLength;
        private long _position;

        public ConcatenatedFileStream(IReadOnlyList<string> partPaths)
        {
            _streams = new FileStream[partPaths.Count];
            _offsets = new long[partPaths.Count];
            long acc = 0;
            for (int i = 0; i < partPaths.Count; i++)
            {
                var fs = new FileStream(partPaths[i], FileMode.Open, FileAccess.Read, FileShare.Read, 256 * 1024);
                _streams[i] = fs;
                _offsets[i] = acc;
                acc += fs.Length;
            }
            _totalLength = acc;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _totalLength;

        public override long Position
        {
            get => _position;
            set => _position = Math.Clamp(value, 0, _totalLength);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_position >= _totalLength || count <= 0) return 0;
            int totalRead = 0;
            while (count > 0 && _position < _totalLength)
            {
                int idx = FindPartIndex(_position);
                var s = _streams[idx];
                long localPos = _position - _offsets[idx];
                s.Seek(localPos, SeekOrigin.Begin);
                int toRead = (int)Math.Min(count, s.Length - localPos);
                int r = s.Read(buffer, offset, toRead);
                if (r <= 0) break;
                offset += r;
                count -= r;
                totalRead += r;
                _position += r;
            }
            return totalRead;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long target = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _totalLength + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };
            _position = Math.Clamp(target, 0, _totalLength);
            return _position;
        }

        private int FindPartIndex(long pos)
        {
            for (int i = _offsets.Length - 1; i >= 0; i--)
            {
                if (pos >= _offsets[i]) return i;
            }
            return 0;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var s in _streams)
                {
                    try { s.Dispose(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[BundlePackService] " + ex.Message); }
                }
            }
            base.Dispose(disposing);
        }
    }
}
