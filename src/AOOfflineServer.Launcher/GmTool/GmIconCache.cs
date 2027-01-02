using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO.Compression;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool;

/// <summary>
/// Thread-safe LRU icon and event-banner cache for Atelier GM Console.
/// Resolution order (D2 = I1):
///   1) &lt;appRoot&gt;/server/gm/gm_icons.zip (Release / Patched layout)
///   2) &lt;appRoot&gt;/config/gm/gm_icons.zip (Dev Repo layout)
///   3) HTTP loopback fallback /admin/gm/icons/{kind}/{id}.png
/// Keeps at most 256 decoded 32bppPArgb icon bitmaps in LRU memory and disposes every handle cleanly.
/// </summary>
public sealed class GmIconCache : IDisposable
{
    private const int MaxIconEntries = 256;
    private const int MaxBannerEntries = 24;

    private readonly string _appRoot;
    private readonly GmApiClient _api;
    private readonly object _zipLock = new();
    private readonly object _lruLock = new();
    private readonly object _bannerLock = new();
    private readonly object _pendingDisposeLock = new();

    private FileStream? _zipStream;
    private ZipArchive? _zip;
    private string? _zipPath;
    private bool _zipOpenedAttempted;
    private bool _disposed;

    private readonly Dictionary<string, LinkedListNode<(string Key, Bitmap Bmp)>> _lruMap = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<(string Key, Bitmap Bmp)> _lruList = new();
    private readonly HashSet<string> _missingKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _inFlight = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _cbLock = new();
    private readonly Dictionary<string, List<Action>> _callbacks = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _decodeGate = new(4, 4);

    private readonly Dictionary<string, LinkedListNode<(string Key, Bitmap Bmp)>> _bannerMap = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<(string Key, Bitmap Bmp)> _bannerList = new();

    private readonly Dictionary<string, Bitmap> _placeholders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Bitmap> _pendingDispose = [];

    public string? ActiveZipPath
    {
        get
        {
            EnsureZipOpen();
            return _zipPath;
        }
    }

    public bool HasLocalZip => ActiveZipPath is not null;

    public GmIconCache(string appRoot, GmApiClient api)
    {
        _appRoot = appRoot;
        _api = api;
        _placeholders["item"] = CreatePlaceholder("I", Color.FromArgb(62, 134, 152));
        _placeholders["wealth"] = CreatePlaceholder("W", Color.FromArgb(196, 150, 62));
        _placeholders["chara"] = CreatePlaceholder("C", Color.FromArgb(148, 96, 186));
        _placeholders["trait"] = CreatePlaceholder("T", Color.FromArgb(72, 154, 118));
    }

    public static string? ResolveZipPath(string appRoot)
    {
        var releaseZip = Path.Combine(appRoot, "server", "gm", "gm_icons.zip");
        if (File.Exists(releaseZip)) return releaseZip;
        var devZip = Path.Combine(appRoot, "config", "gm", "gm_icons.zip");
        if (File.Exists(devZip)) return devZip;
        return null;
    }

    public Bitmap GetPlaceholder(string kind)
    {
        var key = NormalizeKind(kind);
        return _placeholders.TryGetValue(key, out var bmp) ? bmp : _placeholders["item"];
    }

    public Bitmap? TryGetCached(string kind, int df)
    {
        var normKind = NormalizeKind(kind);
        if (normKind == "trait" || df <= 0) return GetPlaceholder(normKind);
        var key = $"{normKind}:{df}";
        lock (_lruLock)
        {
            if (_lruMap.TryGetValue(key, out var node))
            {
                _lruList.Remove(node);
                _lruList.AddFirst(node);
                return node.Value.Bmp;
            }
        }
        return null;
    }

    public Task WarmZipAsync(CancellationToken ct = default) =>
        Task.Run(EnsureZipOpen, ct);

    public async Task WaitForPendingIconsAsync(int timeoutMs = 1500)
    {
        var deadline = Environment.TickCount64 + Math.Max(0, timeoutMs);
        while (!_disposed && !_inFlight.IsEmpty && Environment.TickCount64 < deadline)
            await Task.Delay(15).ConfigureAwait(false);
    }

    public Bitmap GetOrQueue(string kind, int df, Action onLoaded)
    {
        var normKind = NormalizeKind(kind);
        if (normKind == "trait" || df <= 0) return GetPlaceholder(normKind);
        var key = $"{normKind}:{df}";
        var cached = TryGetCached(normKind, df);
        if (cached is not null) return cached;

        bool alreadyMissing;
        lock (_lruLock) alreadyMissing = _missingKeys.Contains(key);
        if (alreadyMissing || _disposed) return GetPlaceholder(normKind);

        lock (_cbLock)
        {
            if (!_callbacks.TryGetValue(key, out var list))
            {
                list = [];
                _callbacks[key] = list;
            }
            list.Add(onLoaded);
        }

        // First requester schedules background ZIP/HTTP read & decode (never blocking the UI thread).
        if (_inFlight.TryAdd(key, 0))
        {
            _ = Task.Run(async () =>
            {
                bool acquired = false;
                bool loaded = false;
                try
                {
                    if (_disposed) return;
                    await _decodeGate.WaitAsync().ConfigureAwait(false);
                    acquired = true;
                    if (_disposed) return;

                    var bytes = TryReadFromZip(normKind, df);
                    if (bytes is null || bytes.Length == 0)
                        bytes = await _api.TryGetBytesAsync($"/admin/gm/icons/{normKind}/{df}.png").ConfigureAwait(false);
                    if (_disposed) return;

                    if (bytes is { Length: > 0 })
                    {
                        var bmp = DecodeToPArgb(bytes, 64, 64);
                        if (bmp is not null)
                        {
                            PutInLru(key, bmp);
                            loaded = true;
                            return;
                        }
                    }
                    lock (_lruLock) _missingKeys.Add(key);
                }
                catch (ObjectDisposedException)
                {
                    // Cache disposed while background icon decode raced shutdown.
                }
                catch
                {
                    lock (_lruLock) _missingKeys.Add(key);
                }
                finally
                {
                    if (acquired)
                    {
                        try { _decodeGate.Release(); } catch (ObjectDisposedException) { }
                    }
                    List<Action>? toNotify = null;
                    lock (_cbLock)
                    {
                        if (_callbacks.Remove(key, out var list) && loaded)
                            toNotify = list;
                    }
                    _inFlight.TryRemove(key, out _);
                    if (toNotify is not null && !_disposed)
                    {
                        foreach (var cb in toNotify)
                        {
                            try { cb(); } catch { /* ignore listener errors during teardown */ }
                        }
                    }
                }
            });
        }
        return GetPlaceholder(normKind);
    }

    public async Task<Bitmap?> GetIconAsync(string kind, int df, CancellationToken ct = default)
    {
        var normKind = NormalizeKind(kind);
        if (normKind == "trait" || df <= 0 || _disposed) return GetPlaceholder(normKind);
        var cached = TryGetCached(normKind, df);
        if (cached is not null) return cached;

        var key = $"{normKind}:{df}";
        var localBytes = await Task.Run(() => TryReadFromZip(normKind, df), ct).ConfigureAwait(false);
        if (localBytes is { Length: > 0 })
        {
            var bmp = DecodeToPArgb(localBytes, 64, 64);
            if (bmp is not null)
            {
                PutInLru(key, bmp);
                return bmp;
            }
        }

        var httpBytes = await _api.TryGetBytesAsync($"/admin/gm/icons/{normKind}/{df}.png", ct).ConfigureAwait(false);
        if (httpBytes is { Length: > 0 })
        {
            var bmp = DecodeToPArgb(httpBytes, 64, 64);
            if (bmp is not null)
            {
                PutInLru(key, bmp);
                return bmp;
            }
        }

        lock (_lruLock) _missingKeys.Add(key);
        return GetPlaceholder(normKind);
    }

    public async Task<Bitmap?> GetBannerAsync(string? fileName, string? previewUrl, CancellationToken ct = default)
    {
        if (_disposed) return null;
        var cacheKey = !string.IsNullOrWhiteSpace(previewUrl) ? previewUrl.Trim() : (fileName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cacheKey)) return null;

        lock (_bannerLock)
        {
            if (_bannerMap.TryGetValue(cacheKey, out var node))
            {
                _bannerList.Remove(node);
                _bannerList.AddFirst(node);
                return node.Value.Bmp;
            }
        }

        byte[]? bytes = null;
        if (!string.IsNullOrWhiteSpace(fileName))
        {
            var safeName = Path.GetFileName(fileName);
            string[] candidates =
            [
                Path.Combine(_appRoot, "config", "banners", safeName),
                Path.Combine(_appRoot, "localization", "compiled", "banners", "en", safeName),
                Path.Combine(_appRoot, "server", "banners", safeName)
            ];
            foreach (var p in candidates)
            {
                if (File.Exists(p))
                {
                    try
                    {
                        bytes = await File.ReadAllBytesAsync(p, ct).ConfigureAwait(false);
                        if (bytes.Length > 0) break;
                    }
                    catch { bytes = null; }
                }
            }
        }

        if ((bytes is null || bytes.Length == 0) && !string.IsNullOrWhiteSpace(previewUrl))
        {
            bytes = await _api.TryGetBytesAsync(previewUrl, ct).ConfigureAwait(false);
        }

        if (bytes is null || bytes.Length == 0 || _disposed) return null;
        var bmp = DecodeToPArgb(bytes, 0, 0);
        if (bmp is null) return null;

        lock (_bannerLock)
        {
            if (_disposed) { bmp.Dispose(); return null; }
            if (_bannerMap.TryGetValue(cacheKey, out var existing))
            {
                bmp.Dispose();
                return existing.Value.Bmp;
            }
            var node = _bannerList.AddFirst((cacheKey, bmp));
            _bannerMap[cacheKey] = node;
            while (_bannerList.Count > MaxBannerEntries)
            {
                var tail = _bannerList.Last!;
                _bannerList.RemoveLast();
                _bannerMap.Remove(tail.Value.Key);
                EnqueuePendingDispose(tail.Value.Bmp);
            }
        }
        DrainPendingDispose(32);
        return bmp;
    }

    public void RefreshZipSource()
    {
        lock (_zipLock)
        {
            _zip?.Dispose();
            _zip = null;
            _zipStream?.Dispose();
            _zipStream = null;
            _zipPath = null;
            _zipOpenedAttempted = false;
        }
        lock (_lruLock) _missingKeys.Clear();
    }

    private void EnsureZipOpen()
    {
        lock (_zipLock)
        {
            if (_disposed || _zipOpenedAttempted) return;
            _zipOpenedAttempted = true;
            var resolved = ResolveZipPath(_appRoot);
            if (resolved is null) return;
            try
            {
                _zipStream = new FileStream(resolved, FileMode.Open, FileAccess.Read, FileShare.Read);
                _zip = new ZipArchive(_zipStream, ZipArchiveMode.Read, leaveOpen: false);
                _zipPath = resolved;
            }
            catch
            {
                _zip?.Dispose();
                _zip = null;
                _zipStream?.Dispose();
                _zipStream = null;
                _zipPath = null;
            }
        }
    }

    private byte[]? TryReadFromZip(string normKind, int df)
    {
        EnsureZipOpen();
        string folder = normKind switch
        {
            "wealth" => "wealth",
            "chara" => "charas",
            _ => "items"
        };
        var entryPath = $"{folder}/{df}.png";
        lock (_zipLock)
        {
            if (_disposed || _zip is null) return null;
            var entry = _zip.GetEntry(entryPath);
            if (entry is null) return null;
            try
            {
                using var s = entry.Open();
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                return ms.ToArray();
            }
            catch
            {
                return null;
            }
        }
    }

    private void PutInLru(string key, Bitmap bmp)
    {
        lock (_lruLock)
        {
            if (_disposed) { bmp.Dispose(); return; }
            if (_lruMap.TryGetValue(key, out var existing))
            {
                _lruList.Remove(existing);
                EnqueuePendingDispose(existing.Value.Bmp);
                existing.Value = (key, bmp);
                _lruList.AddFirst(existing);
            }
            else
            {
                var node = _lruList.AddFirst((key, bmp));
                _lruMap[key] = node;
            }
            while (_lruList.Count > MaxIconEntries)
            {
                var tail = _lruList.Last!;
                _lruList.RemoveLast();
                _lruMap.Remove(tail.Value.Key);
                EnqueuePendingDispose(tail.Value.Bmp);
            }
        }
        DrainPendingDispose(32);
    }

    private void EnqueuePendingDispose(Bitmap bmp)
    {
        lock (_pendingDisposeLock)
            _pendingDispose.Add(bmp);
    }

    private void DrainPendingDispose(int maxKeep)
    {
        // Delay disposal briefly so a concurrent UI Paint finishing on the same tick never hits disposed memory.
        List<Bitmap>? toDispose = null;
        lock (_pendingDisposeLock)
        {
            int removeCount = _pendingDispose.Count - maxKeep;
            if (removeCount <= 0) return;
            toDispose = _pendingDispose.GetRange(0, removeCount);
            _pendingDispose.RemoveRange(0, removeCount);
        }
        foreach (var b in toDispose)
            try { b.Dispose(); } catch { /* ignore */ }
    }

    private static string NormalizeKind(string kind) => kind.Trim().ToLowerInvariant() switch
    {
        "wealth" or "wth" => "wealth",
        "chara" or "character" or "chr" => "chara",
        "trait" or "skill" or "trt" => "trait",
        _ => "item"
    };

    private static Bitmap? DecodeToPArgb(byte[] bytes, int targetW, int targetH)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            using var raw = new Bitmap(ms);
            int w = targetW > 0 ? targetW : raw.Width;
            int h = targetH > 0 ? targetH : raw.Height;
            var dst = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(dst);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(raw, new Rectangle(0, 0, w, h));
            return dst;
        }
        catch
        {
            return null;
        }
    }

    private static Bitmap CreatePlaceholder(string letter, Color accent)
    {
        var bmp = new Bitmap(64, 64, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        var rc = new RectangleF(4, 4, 56, 56);
        using var path = AtelierPalette.CreateRoundedRect(rc, 12);
        using (var br = AtelierPalette.CreateVerticalGradient(rc, Color.FromArgb(220, accent.R / 2 + 12, accent.G / 2 + 14, accent.B / 2 + 24), Color.FromArgb(240, 22, 26, 40)))
            g.FillPath(br, path);
        using (var pen = new Pen(Color.FromArgb(180, accent.R, accent.G, accent.B), 1.6f))
            g.DrawPath(pen, path);
        using var font = new Font(AtelierPalette.SerifFamily, 22f, FontStyle.Bold);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var tb = new SolidBrush(AtelierPalette.GoldLight);
        g.DrawString(letter, font, tb, rc, sf);
        return bmp;
    }

    public void Dispose()
    {
        lock (_zipLock)
        {
            _disposed = true;
            _zip?.Dispose();
            _zip = null;
            _zipStream?.Dispose();
            _zipStream = null;
        }
        lock (_cbLock) _callbacks.Clear();
        lock (_lruLock)
        {
            foreach (var entry in _lruList)
                try { entry.Bmp.Dispose(); } catch { /* ignore */ }
            _lruList.Clear();
            _lruMap.Clear();
            _missingKeys.Clear();
        }
        lock (_bannerLock)
        {
            foreach (var entry in _bannerList)
                try { entry.Bmp.Dispose(); } catch { /* ignore */ }
            _bannerList.Clear();
            _bannerMap.Clear();
        }
        DrainPendingDispose(0);
        foreach (var p in _placeholders.Values)
            try { p.Dispose(); } catch { /* ignore */ }
        _placeholders.Clear();
    }
}
