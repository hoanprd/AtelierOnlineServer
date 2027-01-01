using System.IO.Compression;
using System.Text.Json;
using AOOfflineServer.Core.Diagnostics;

namespace AOOfflineServer.Game.Services;

/// <summary>
/// Thread-safe read-only ZIP icon pack server for /admin/gm/icons/{kind}/{id}.png.
/// Resolution priority matches GDD D2=I1 v1.1:
///   1) server/gm/gm_icons.zip (Release / Patch layout)
///   2) config/gm/gm_icons.zip (Dev Repo / temp config fallback)
/// </summary>
public sealed class GmIconPackService : IDisposable
{
    private readonly object _lock = new();
    private readonly string[] _candidatePaths;
    private ZipArchive? _archive;
    private FileStream? _stream;
    private string? _resolvedPath;
    private int _iconCount;
    private bool _loaded;
    private bool _disposed;

    public GmIconPackService(string configDir, string repoRoot, string? explicitZipPath = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(explicitZipPath))
            candidates.Add(Path.GetFullPath(explicitZipPath));

        // 1) Release / Patch layout: server/gm/gm_icons.zip
        candidates.Add(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "gm", "gm_icons.zip")));
        if (!string.IsNullOrWhiteSpace(repoRoot))
            candidates.Add(Path.GetFullPath(Path.Combine(repoRoot, "server", "gm", "gm_icons.zip")));

        // 2) Dev Repo / Config fallback: config/gm/gm_icons.zip
        if (!string.IsNullOrWhiteSpace(configDir))
            candidates.Add(Path.GetFullPath(Path.Combine(configDir, "gm", "gm_icons.zip")));
        if (!string.IsNullOrWhiteSpace(repoRoot))
            candidates.Add(Path.GetFullPath(Path.Combine(repoRoot, "config", "gm", "gm_icons.zip")));

        _candidatePaths = candidates.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public bool IsReady
    {
        get
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                return _archive is not null;
            }
        }
    }

    public int IconCount
    {
        get
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                return _iconCount;
            }
        }
    }

    public string? ResolvedPath
    {
        get
        {
            lock (_lock)
            {
                EnsureLoadedLocked();
                return _resolvedPath;
            }
        }
    }

    public void Reload()
    {
        lock (_lock)
        {
            CloseLocked();
            _loaded = false;
            EnsureLoadedLocked();
        }
    }

    public bool TryGetIconPng(string kind, int id, out byte[] pngBytes)
    {
        pngBytes = [];
        if (id <= 0) return false;

        var entryName = kind.ToLowerInvariant() switch
        {
            "item" => $"items/{id}.png",
            "wealth" => $"wealth/{id}.png",
            "chara" => $"charas/{id}.png",
            _ => string.Empty
        };
        if (entryName.Length == 0) return false;

        lock (_lock)
        {
            if (_disposed) return false;
            EnsureLoadedLocked();
            if (_archive is null) return false;

            var entry = _archive.GetEntry(entryName);
            if (entry is null) return false;

            using var es = entry.Open();
            using var ms = new MemoryStream((int)Math.Min(entry.Length > 0 ? entry.Length : 4096, 2 * 1024 * 1024));
            es.CopyTo(ms);
            pngBytes = ms.ToArray();
            return pngBytes.Length > 0;
        }
    }

    private void EnsureLoadedLocked()
    {
        if (_loaded || _disposed) return;
        _loaded = true;

        foreach (var cand in _candidatePaths)
        {
            if (!File.Exists(cand)) continue;
            try
            {
                var fs = new FileStream(cand, FileMode.Open, FileAccess.Read, FileShare.Read);
                var zip = new ZipArchive(fs, ZipArchiveMode.Read, leaveOpen: false);
                var count = zip.Entries.Count(e => e.FullName.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

                // Validate manifest if present without failing hard if omitted in minimal test zips.
                var mfEntry = zip.GetEntry("manifest.json");
                if (mfEntry is not null)
                {
                    using var ms = mfEntry.Open();
                    using var doc = JsonDocument.Parse(ms);
                    _ = doc.RootElement.TryGetProperty("schemaVersion", out _);
                }

                _stream = fs;
                _archive = zip;
                _resolvedPath = cand;
                _iconCount = count;
                return;
            }
            catch (Exception ex)
            {
                AoDiag.Warn("GM-ICONS", $"Failed to open icon pack '{cand}'", ex);
            }
        }
    }

    private void CloseLocked()
    {
        try { _archive?.Dispose(); }
        catch (Exception ex) { AoDiag.Warn("GM-ICONS", "Error disposing ZipArchive", ex); }
        try { _stream?.Dispose(); }
        catch (Exception ex) { AoDiag.Warn("GM-ICONS", "Error disposing FileStream", ex); }
        _archive = null;
        _stream = null;
        _resolvedPath = null;
        _iconCount = 0;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            CloseLocked();
        }
    }
}
