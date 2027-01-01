using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AOOfflineServer.Core.Crypto;
using AOOfflineServer.Core.Diagnostics;

namespace AOOfflineServer.Assets;

public sealed class CustomManifestFile
{
    public string? generatedUtc { get; set; }
    public string? versionTag { get; set; }
    public int count { get; set; }
    public Dictionary<string, CustomManifestEntry> entries { get; set; } = new();
}

public sealed class CustomManifestEntry
{
    public string md5File { get; set; } = string.Empty;
    public string contentHash { get; set; } = string.Empty;
    public long size { get; set; }
    public int timing { get; set; }
    public int required { get; set; }
}

/// <summary>
/// Resolves HTTP requests under /assets/... against:
///   1) Dynamically generated encrypted assetHeader.dat & AssetVersion\version.dat overlay
///   2) CustomBundles directory (patched / synthesized overrides)
///   3) Original local Android cache directory (files/Caches, read-only)
///   4) Optional EN OBB assets directory (strict language-neutral whitelist fallback, read-only)
/// </summary>
public sealed class AoAssetStore : IAssetStore
{
    private const int EnObbWhitelistVersion = 2;

    private static readonly string[] EnObbWhitelistExceptions =
    [
        "ADV/ADV_Item_Texture/"
    ];

    private static readonly string[] EnObbBlacklistPrefixes =
    [
        "Master/",
        "ADV/",
        "Banner/",
        "Game/UI/MapArea/UI_Field_Title/",
        "Game/TownMap/townmap_map_"
    ];

    private static readonly string[] EnObbWhitelistPrefixes =
    [
        "Dungeon/",
        "Scene/MapArea/",
        "Game/Field/BattleArea/",
        "Game/Gimmick/",
        "Game/Animal/",
        "Effect/Particle/",
        "Game/TownMap/Data/",
        "Icon/Enemy/",
        "Sound/Vo/ADV/"
    ];

    private sealed class EnObbIndexCache
    {
        public string? RootDir { get; set; }
        public int WhitelistVersion { get; set; }
        public Dictionary<string, EnObbIndexEntry> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class EnObbIndexEntry
    {
        public string ContentHash { get; set; } = string.Empty;
        public long Size { get; set; }
        public long LastWriteTicks { get; set; }
    }

    private readonly object _manifestLock = new();
    private volatile Dictionary<string, byte[]> _inMemoryByMd5 = new(StringComparer.OrdinalIgnoreCase);
    private volatile Dictionary<string, string> _enObbPathByMd5 = new(StringComparer.OrdinalIgnoreCase);
    private volatile HashSet<string> _versionPaths = new(StringComparer.OrdinalIgnoreCase);

    public string CacheDir { get; }
    public string? CustomBundlesDir { get; }
    public string? EnObbAssetsDir { get; }
    public string? LocalizationBundlesRootDir { get; }
    public string ActiveLanguage { get; }
    private readonly string? _activeLocLangDir;
    private readonly string? _enObbIndexCachePath;

    public bool Exists =>
        Directory.Exists(CacheDir)
        || (!string.IsNullOrEmpty(CustomBundlesDir) && Directory.Exists(CustomBundlesDir))
        || (!string.IsNullOrEmpty(EnObbAssetsDir) && Directory.Exists(EnObbAssetsDir));
    public string? HeaderLastUpdate { get; private set; }
    public string? VersionListRelativePath { get; private set; }
    public int VersionListEntryCount { get; private set; }
    public int LocalCacheFileCount { get; private set; }
    public int CustomBundleCount { get; private set; }
    public int LocalizedBundleCount { get; private set; }
    public int EnObbWhitelistCount { get; private set; }

    public AoAssetStore(
        string cacheDir,
        string? customBundlesDir = null,
        string? enObbAssetsDir = null,
        string? enObbIndexCachePath = null,
        string? localizationBundlesDir = null,
        string language = "jp")
    {
        CacheDir = cacheDir;
        CustomBundlesDir = string.IsNullOrWhiteSpace(customBundlesDir) ? null : customBundlesDir;
        EnObbAssetsDir = ResolveEnObbAssetsRoot(enObbAssetsDir);
        _enObbIndexCachePath = string.IsNullOrWhiteSpace(enObbIndexCachePath) ? null : enObbIndexCachePath;
        LocalizationBundlesRootDir = string.IsNullOrWhiteSpace(localizationBundlesDir) ? null : localizationBundlesDir;
        ActiveLanguage = string.Equals(language?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "jp";
        _activeLocLangDir = (!string.IsNullOrEmpty(LocalizationBundlesRootDir) && ActiveLanguage != "jp")
            ? Path.Combine(LocalizationBundlesRootDir, ActiveLanguage)
            : null;
        InspectAndBuildManifest();
    }

    private static string? ResolveEnObbAssetsRoot(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (!Directory.Exists(raw)) return null;
        if (Directory.Exists(Path.Combine(raw, "Dungeon")) || Directory.Exists(Path.Combine(raw, "Scene")))
            return raw;
        var nested = Path.Combine(
            raw, "sdcard", "Android", "obb", "com.boltrend.atelieren",
            "main.6.com.boltrend.atelieren", "assets");
        if (Directory.Exists(nested))
            return nested;
        return null;
    }

    public static bool IsEnObbAllowedRelativePath(string rawRelPath)
    {
        if (string.IsNullOrWhiteSpace(rawRelPath)) return false;
        var norm = rawRelPath.Replace('\\', '/').TrimStart('/');
        if (norm.StartsWith("Android/", StringComparison.OrdinalIgnoreCase))
            norm = norm["Android/".Length..];
        else if (norm.StartsWith("Common/", StringComparison.OrdinalIgnoreCase))
            norm = norm["Common/".Length..];
        if (norm.Contains("..", StringComparison.Ordinal)) return false;

        foreach (var ex in EnObbWhitelistExceptions)
        {
            if (norm.StartsWith(ex, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        foreach (var bad in EnObbBlacklistPrefixes)
        {
            if (norm.StartsWith(bad, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        foreach (var good in EnObbWhitelistPrefixes)
        {
            if (norm.StartsWith(good, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private string? TryFindEnObbFile(string relPath)
    {
        if (string.IsNullOrEmpty(EnObbAssetsDir) || !IsEnObbAllowedRelativePath(relPath))
            return null;
        var norm = relPath.Replace('\\', '/').TrimStart('/');
        var nativeRel = norm.Replace('/', Path.DirectorySeparatorChar);
        var withDat = nativeRel.EndsWith(".dat", StringComparison.OrdinalIgnoreCase) ? nativeRel : nativeRel + ".dat";
        var p1 = Path.Combine(EnObbAssetsDir, withDat);
        if (File.Exists(p1)) return p1;
        var p2 = Path.Combine(EnObbAssetsDir, nativeRel);
        if (File.Exists(p2)) return p2;
        return null;
    }

    private EnObbIndexCache LoadEnObbIndexCache()
    {
        if (string.IsNullOrEmpty(_enObbIndexCachePath) || !File.Exists(_enObbIndexCachePath))
            return new EnObbIndexCache { RootDir = EnObbAssetsDir, WhitelistVersion = EnObbWhitelistVersion };
        try
        {
            var cached = JsonSerializer.Deserialize<EnObbIndexCache>(File.ReadAllText(_enObbIndexCachePath, Encoding.UTF8));
            if (cached is not null
                && string.Equals(cached.RootDir, EnObbAssetsDir, StringComparison.OrdinalIgnoreCase)
                && cached.WhitelistVersion == EnObbWhitelistVersion)
                return cached;
        }
        catch (Exception ex) { AoDiag.Warn("AssetStore", "Failed loading en_obb_index cache", ex); }
        return new EnObbIndexCache { RootDir = EnObbAssetsDir, WhitelistVersion = EnObbWhitelistVersion };
    }

    private void SaveEnObbIndexCache(EnObbIndexCache cache)
    {
        if (string.IsNullOrEmpty(_enObbIndexCachePath)) return;
        try
        {
            var dir = Path.GetDirectoryName(_enObbIndexCachePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(_enObbIndexCachePath, JsonSerializer.Serialize(cache), Encoding.UTF8);
        }
        catch (Exception ex) { AoDiag.Warn("AssetStore", "Failed saving en_obb_index cache", ex); }
    }

    private static string ComputeFileMd5Hex(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(MD5.HashData(fs)).ToLowerInvariant();
    }

    public void ReloadManifest()
    {
        lock (_manifestLock)
        {
            InspectAndBuildManifest();
        }
    }

    private void InspectAndBuildManifest()
    {
        var nextInMemory = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(CacheDir))
        {
            LocalCacheFileCount = Directory.EnumerateFiles(CacheDir).Count();
        }

        // Load custom_manifest.json if available
        CustomManifestFile? customManifest = null;
        if (!string.IsNullOrEmpty(CustomBundlesDir) && Directory.Exists(CustomBundlesDir))
        {
            var customManifestPath = Path.Combine(CustomBundlesDir, "custom_manifest.json");
            if (File.Exists(customManifestPath))
            {
                try
                {
                    customManifest = JsonSerializer.Deserialize<CustomManifestFile>(File.ReadAllText(customManifestPath, Encoding.UTF8));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ASSET INIT] Warning reading custom_manifest.json: {ex.Message}");
                }
            }
            CustomBundleCount = customManifest?.entries.Count ?? Directory.EnumerateFiles(CustomBundlesDir).Count();
        }

        // Load Tier-0 localization bundle overlay manifest when ActiveLanguage != "jp"
        CustomManifestFile? locManifest = null;
        if (!string.IsNullOrEmpty(_activeLocLangDir) && Directory.Exists(_activeLocLangDir))
        {
            var locManifestPath = Path.Combine(_activeLocLangDir, "loc_manifest.json");
            if (File.Exists(locManifestPath))
            {
                try
                {
                    locManifest = JsonSerializer.Deserialize<CustomManifestFile>(File.ReadAllText(locManifestPath, Encoding.UTF8));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ASSET INIT] Warning reading loc_manifest.json: {ex.Message}");
                }
            }
        }
        LocalizedBundleCount = locManifest?.entries.Count ?? 0;

        if (!Directory.Exists(CacheDir))
        {
            _inMemoryByMd5 = nextInMemory;
            return;
        }

        var headerHash = AoFileCrypto.Md5Hex("assetHeader.dat");
        var headerPath = Path.Combine(CacheDir, headerHash);
        if (!File.Exists(headerPath))
        {
            _inMemoryByMd5 = nextInMemory;
            return;
        }

        try
        {
            var headerJson = AoFileCrypto.DecryptFileToString(headerPath);
            var headerNode = JsonNode.Parse(headerJson)?.AsObject();
            var headerList = headerNode?["list"]?.AsArray();
            if (headerList is null || headerList.Count == 0)
            {
                _inMemoryByMd5 = nextInMemory;
                return;
            }

            var firstHeader = headerList[0]!.AsObject();
            HeaderLastUpdate = firstHeader["lastupdate"]?.GetValue<string>();
            VersionListRelativePath = firstHeader["path"]?.GetValue<string>();

            if (string.IsNullOrEmpty(VersionListRelativePath))
            {
                _inMemoryByMd5 = nextInMemory;
                return;
            }

            var vlHash = AoFileCrypto.Md5Hex(VersionListRelativePath);
            var vlPath = Path.Combine(CacheDir, vlHash);
            if (!File.Exists(vlPath))
            {
                _inMemoryByMd5 = nextInMemory;
                return;
            }

            var vlJson = AoFileCrypto.DecryptFileToString(vlPath);
            var vlNode = JsonNode.Parse(vlJson)?.AsObject();
            var origEntries = vlNode?["list"]?.AsArray();
            if (vlNode is null || origEntries is null)
            {
                _inMemoryByMd5 = nextInMemory;
                return;
            }

            var customByPath = new Dictionary<string, CustomManifestEntry>(StringComparer.OrdinalIgnoreCase);
            if (customManifest?.entries is not null)
            {
                foreach (var kv in customManifest.entries)
                {
                    customByPath[kv.Key] = kv.Value;
                }
            }

            // Tier-0 localization overlay wins over CustomBundles, PC Caches, and EN OBB!
            int locOverriddenCount = 0;
            if (locManifest?.entries is not null)
            {
                foreach (var kv in locManifest.entries)
                {
                    customByPath[kv.Key] = kv.Value;
                    locOverriddenCount++;
                }
            }

            // Build deterministic lastupdate string distinct from stock cache whenever CustomBundles or loc bundles exist.
            // Pick the newer timestamp between customManifest.versionTag and locManifest.versionTag so EN-only bundle
            // patches still advance assetHeader.dat lastupdate and trigger Android client auto-download.
            string effectiveLastUpdate = HeaderLastUpdate ?? "2/21/2022 3:35:36 PM";
            if (customByPath.Count > 0)
            {
                DateTime? bestTagDt = null;
                foreach (var tag in new[] { customManifest?.versionTag, locManifest?.versionTag })
                {
                    if (!string.IsNullOrEmpty(tag)
                        && DateTime.TryParseExact(tag, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsedDt))
                    {
                        if (bestTagDt is null || parsedDt > bestTagDt.Value)
                            bestTagDt = parsedDt;
                    }
                }
                effectiveLastUpdate = bestTagDt.HasValue
                    ? bestTagDt.Value.ToString("M/d/yyyy h:mm:ss tt", CultureInfo.InvariantCulture)
                    : "12/8/2026 10:00:00 PM";
            }

            var filteredList = new JsonArray();
            var nextVersionPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nextEnObbByMd5 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var enObbCache = LoadEnObbIndexCache();
            bool enObbCacheDirty = false;
            int enObbAddedCount = 0;
            int omittedMissingCount = 0;
            int overriddenCount = 0;

            var missingEnPaths = new List<(string KeyNorm, string FullPath, long Size, long Ticks)>();
            foreach (var itemNode in origEntries)
            {
                if (itemNode is not JsonObject obj) continue;
                var relPath = obj["path"]?.GetValue<string>();
                if (string.IsNullOrEmpty(relPath)) continue;
                seenPaths.Add(relPath);

                int timing = obj["timing"]?.GetValue<int>() ?? 0;
                int required = obj["required"]?.GetValue<int>() ?? 0;

                if (customByPath.TryGetValue(relPath, out var customEntry))
                {
                    var cloned = obj.DeepClone().AsObject();
                    cloned["hash"] = customEntry.contentHash;
                    cloned["size"] = customEntry.size;
                    cloned["update"] = false;
                    cloned["download"] = false;
                    filteredList.Add(cloned);
                    nextVersionPaths.Add(relPath.Replace('\\', '/'));
                    overriddenCount++;
                    continue;
                }

                var md5Dat = AoFileCrypto.Md5Hex(relPath + ".dat");
                bool inCache = File.Exists(Path.Combine(CacheDir, md5Dat))
                    || File.Exists(Path.Combine(CacheDir, AoFileCrypto.Md5Hex(relPath)))
                    || File.Exists(Path.Combine(CacheDir, Path.GetFileName(relPath)));

                if (inCache)
                {
                    filteredList.Add(obj.DeepClone());
                    nextVersionPaths.Add(relPath.Replace('\\', '/'));
                    continue;
                }

                var enPath = TryFindEnObbFile(relPath);
                if (enPath is not null)
                {
                    var fi = new FileInfo(enPath);
                    var keyNorm = relPath.Replace('\\', '/');
                    if (!enObbCache.Entries.TryGetValue(keyNorm, out var idxEntry)
                        || idxEntry.Size != fi.Length
                        || idxEntry.LastWriteTicks != fi.LastWriteTimeUtc.Ticks
                        || string.IsNullOrEmpty(idxEntry.ContentHash))
                    {
                        missingEnPaths.Add((keyNorm, enPath, fi.Length, fi.LastWriteTimeUtc.Ticks));
                    }

                    // Placeholder cloned object updated after parallel MD5 pass (or immediately if cached)
                    var cloned = obj.DeepClone().AsObject();
                    if (enObbCache.Entries.TryGetValue(keyNorm, out var curIdx)
                        && curIdx.Size == fi.Length
                        && curIdx.LastWriteTicks == fi.LastWriteTimeUtc.Ticks
                        && !string.IsNullOrEmpty(curIdx.ContentHash))
                    {
                        cloned["hash"] = curIdx.ContentHash;
                        cloned["size"] = curIdx.Size;
                    }
                    cloned["update"] = false;
                    cloned["download"] = false;
                    filteredList.Add(cloned);
                    nextVersionPaths.Add(keyNorm);

                    nextEnObbByMd5[md5Dat] = enPath;
                    nextEnObbByMd5[AoFileCrypto.Md5Hex(keyNorm + ".dat")] = enPath;
                    nextEnObbByMd5[AoFileCrypto.Md5Hex(keyNorm)] = enPath;
                    nextEnObbByMd5[AoFileCrypto.Md5Hex(keyNorm.Replace('/', '\\'))] = enPath;
                    nextEnObbByMd5[AoFileCrypto.Md5Hex(keyNorm.Replace('/', '\\') + ".dat")] = enPath;
                    enObbAddedCount++;
                    continue;
                }

                // Omit missing timing==0 optional bundles (Sound/Vo/*, optional SFX/Music, etc.) so client
                // gets GetVersionInfo == null and skips cleanly instead of looping on HTTP 404!
                if (timing != 0 || required != 0)
                {
                    filteredList.Add(obj.DeepClone());
                    nextVersionPaths.Add(relPath.Replace('\\', '/'));
                }
                else
                {
                    omittedMissingCount++;
                }
            }

            if (missingEnPaths.Count > 0)
            {
                var computed = new EnObbIndexEntry[missingEnPaths.Count];
                Parallel.For(0, missingEnPaths.Count, i =>
                {
                    var item = missingEnPaths[i];
                    computed[i] = new EnObbIndexEntry
                    {
                        ContentHash = ComputeFileMd5Hex(item.FullPath),
                        Size = item.Size,
                        LastWriteTicks = item.Ticks
                    };
                });
                for (var i = 0; i < missingEnPaths.Count; i++)
                {
                    enObbCache.Entries[missingEnPaths[i].KeyNorm] = computed[i];
                }
                enObbCacheDirty = true;

                foreach (var n in filteredList)
                {
                    if (n is not JsonObject fo) continue;
                    var pKey = fo["path"]?.GetValue<string>()?.Replace('\\', '/');
                    if (pKey is not null && enObbCache.Entries.TryGetValue(pKey, out var entry) && !string.IsNullOrEmpty(entry.ContentHash))
                    {
                        fo["hash"] = entry.ContentHash;
                        fo["size"] = entry.Size;
                    }
                }
            }

            if (enObbCacheDirty)
            {
                SaveEnObbIndexCache(enObbCache);
            }
            EnObbWhitelistCount = enObbAddedCount;
            _enObbPathByMd5 = nextEnObbByMd5;

            // Append any custom bundle path not present in original manifest
            foreach (var kv in customByPath)
            {
                if (seenPaths.Contains(kv.Key)) continue;
                var e = kv.Value;
                var newEntry = new JsonObject
                {
                    ["download"] = false,
                    ["raw"] = false,
                    ["timing"] = e.timing,
                    ["path"] = kv.Key,
                    ["hash"] = e.contentHash,
                    ["required"] = e.required,
                    ["split_num"] = 0,
                    ["size"] = e.size,
                    ["update"] = false
                };
                filteredList.Add(newEntry);
                nextVersionPaths.Add(kv.Key.Replace('\\', '/'));
                overriddenCount++;
            }

            vlNode["list"] = filteredList;
            vlNode["count"] = filteredList.Count;
            vlNode["lastupdate"] = effectiveLastUpdate;
            firstHeader["lastupdate"] = effectiveLastUpdate;
            HeaderLastUpdate = effectiveLastUpdate;
            VersionListEntryCount = filteredList.Count;

            if (customByPath.Count > 0 || enObbAddedCount > 0 || omittedMissingCount > 0)
            {
                // Bump deterministic lastupdate by +WhitelistVersion s (+100s for EN) so client fetches updated version.dat cleanly
                int langOffsetSec = ActiveLanguage == "en" ? 100 : 0;
                int totalBump = (enObbAddedCount > 0 ? EnObbWhitelistVersion : 0) + langOffsetSec;
                if (totalBump > 0
                    && DateTime.TryParseExact(effectiveLastUpdate, "M/d/yyyy h:mm:ss tt", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var bumpDt))
                {
                    effectiveLastUpdate = bumpDt.AddSeconds(totalBump).ToString("M/d/yyyy h:mm:ss tt", CultureInfo.InvariantCulture);
                }
                vlNode["lastupdate"] = effectiveLastUpdate;
                firstHeader["lastupdate"] = effectiveLastUpdate;
                HeaderLastUpdate = effectiveLastUpdate;

                var updatedHeaderBytes = AoFileCrypto.EncryptString(headerNode!.ToJsonString());
                var updatedVlBytes = AoFileCrypto.EncryptString(vlNode.ToJsonString());
                nextInMemory[headerHash] = updatedHeaderBytes;
                nextInMemory[vlHash] = updatedVlBytes;
                nextInMemory[AoFileCrypto.Md5Hex(VersionListRelativePath.Replace('\\', '/'))] = updatedVlBytes;

                Console.WriteLine(
                    $"[ASSET OVERLAY] lang={ActiveLanguage} lastupdate=\"{effectiveLastUpdate}\" | entries={VersionListEntryCount} (custom={overriddenCount}, loc={locOverriddenCount}, enObb={enObbAddedCount}, omittedMissing={omittedMissingCount})");
            }
            else
            {
                VersionListEntryCount = origEntries.Count;
            }
            _inMemoryByMd5 = nextInMemory;
            _versionPaths = nextVersionPaths;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ASSET INIT] Warning reading/building encrypted manifest: {ex.Message}");
        }
    }

    public bool HasVersionPath(string relPath) =>
        !string.IsNullOrEmpty(relPath) && _versionPaths.Contains(relPath.Replace('\\', '/'));

    public bool HasServableGachaBanner(string bannerName)
    {
        if (string.IsNullOrWhiteSpace(bannerName)) return false;
        var clean = bannerName.Trim();
        var rel = clean.StartsWith("Banner/02_Gacha/", StringComparison.OrdinalIgnoreCase)
            ? clean
            : $"Banner/02_Gacha/{clean}";
        var res = Resolve(rel);
        return res is not null;
    }

    public List<(string Name, string Source, bool Servable)> GetGachaBannerCatalog()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<(string Name, string Source, bool Servable)>();

        foreach (var vp in _versionPaths)
        {
            const string prefix = "Banner/02_Gacha/";
            if (!vp.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var name = vp[prefix.Length..].Trim();
            if (name.EndsWith(".dat", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
            if (string.IsNullOrEmpty(name) || !seen.Add(name)) continue;

            var resolved = Resolve($"Banner/02_Gacha/{name}");
            if (resolved is not null)
            {
                var src = resolved.MatchMode.StartsWith("custom", StringComparison.OrdinalIgnoreCase)
                    ? "CustomBundles"
                    : (resolved.MatchMode.StartsWith("loc", StringComparison.OrdinalIgnoreCase) ? "LocBundles" : "Caches");
                list.Add((name, src, true));
            }
            else
            {
                list.Add((name, "VersionListOnly", false));
            }
        }

        // Also inspect custom_manifest.json directly in case asset store skipped version overlay during tests.
        if (!string.IsNullOrEmpty(CustomBundlesDir) && Directory.Exists(CustomBundlesDir))
        {
            var customManifestPath = Path.Combine(CustomBundlesDir, "custom_manifest.json");
            if (File.Exists(customManifestPath))
            {
                try
                {
                    var doc = JsonSerializer.Deserialize<CustomManifestFile>(File.ReadAllText(customManifestPath));
                    if (doc?.entries is not null)
                    {
                        foreach (var k in doc.entries.Keys)
                        {
                            const string prefix = "Banner/02_Gacha/";
                            if (!k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                            var name = k[prefix.Length..].Trim();
                            if (name.EndsWith(".dat", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                            if (string.IsNullOrEmpty(name) || !seen.Add(name)) continue;
                            list.Add((name, "CustomBundles", true));
                        }
                    }
                }
                catch (Exception ex)
                {
                    AoDiag.Warn("ASSETS", "Failed scanning custom_manifest.json for gacha banners", ex);
                }
            }
        }

        // Always surface the 13 canonical OG gacha banner slots (marking unserved ones clearly).
        var ogNames = new List<string> { "banner_gacha_event_tutorial" };
        for (var i = 1; i <= 12; i++) ogNames.Add($"banner_gacha_event_{i:00000}");
        foreach (var name in ogNames)
        {
            if (!seen.Add(name)) continue;
            var servable = HasServableGachaBanner(name);
            list.Add((name, servable ? "CustomBundles" : "VersionListOnly", servable));
        }

        return list.OrderByDescending(x => x.Servable).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public AoAssetResolveResult? Resolve(string rawAssetPath)
    {
        if (!Exists) return null;

        // Normalize leading slashes and platform folder prefix (/Android/, /Common/)
        var normalized = rawAssetPath.Replace('\\', '/').TrimStart('/');
        var rel = normalized;
        if (rel.StartsWith("Android/", StringComparison.OrdinalIgnoreCase))
            rel = rel["Android/".Length..];
        else if (rel.StartsWith("Common/", StringComparison.OrdinalIgnoreCase))
            rel = rel["Common/".Length..];

        var fileName = Path.GetFileName(rel);

        var candidateMd5s = new List<(string Mode, string Hash)>
        {
            ("md5(rel)", AoFileCrypto.Md5Hex(rel)),
            ("md5(rel\\)", AoFileCrypto.Md5Hex(rel.Replace('/', '\\')))
        };
        if (!rel.EndsWith(".dat", StringComparison.OrdinalIgnoreCase))
            candidateMd5s.Add(("md5(rel+.dat)", AoFileCrypto.Md5Hex(rel + ".dat")));
        candidateMd5s.Add(("md5(full)", AoFileCrypto.Md5Hex(normalized)));
        if (!string.IsNullOrEmpty(fileName))
            candidateMd5s.Add(("md5(file)", AoFileCrypto.Md5Hex(fileName)));

        // 1) In-memory overlay manifests (assetHeader.dat & AssetVersion\version.dat)
        foreach (var (mode, hash) in candidateMd5s)
        {
            if (_inMemoryByMd5.TryGetValue(hash, out var memBytes))
                return new AoAssetResolveResult(rel, $"memory:{mode}", hash, memBytes);
        }

        // 1.5) Tier-0 localization bundle overlay (active when Language != "jp", shadows CustomBundles & Caches)
        if (!string.IsNullOrEmpty(_activeLocLangDir) && Directory.Exists(_activeLocLangDir))
        {
            foreach (var (mode, hash) in candidateMd5s)
            {
                var locPath = Path.Combine(_activeLocLangDir, hash);
                if (File.Exists(locPath))
                    return new AoAssetResolveResult(locPath, $"loc:{ActiveLanguage}:{mode}", hash);
            }
        }

        // 2) CustomBundles priority directory (before stock files/Caches!)
        if (!string.IsNullOrEmpty(CustomBundlesDir) && Directory.Exists(CustomBundlesDir))
        {
            foreach (var (mode, hash) in candidateMd5s)
            {
                var customPath = Path.Combine(CustomBundlesDir, hash);
                if (File.Exists(customPath))
                    return new AoAssetResolveResult(customPath, $"custom:{mode}", hash);
            }
        }

        // 3) Direct filename match (e.g. cached banner .jpg files or direct hash requests)
        if (Directory.Exists(CacheDir) && !string.IsNullOrEmpty(fileName))
        {
            var direct = Path.Combine(CacheDir, fileName);
            if (File.Exists(direct))
                return new AoAssetResolveResult(direct, "direct", fileName);
        }

        // 4) MD5 matches inside original files/Caches
        if (Directory.Exists(CacheDir))
        {
            foreach (var (mode, hash) in candidateMd5s)
            {
                var cachePath = Path.Combine(CacheDir, hash);
                if (File.Exists(cachePath))
                    return new AoAssetResolveResult(cachePath, mode, hash);
            }
        }

        // 5) Read-only EN OBB whitelist fallback (never serves blacklisted Master/, ADV/, Banner/, UI_Field_Title/, townmap_map_*)
        if (!string.IsNullOrEmpty(EnObbAssetsDir) && IsEnObbAllowedRelativePath(rel))
        {
            foreach (var (mode, hash) in candidateMd5s)
            {
                if (_enObbPathByMd5.TryGetValue(hash, out var enMapped) && File.Exists(enMapped))
                    return new AoAssetResolveResult(enMapped, $"enobb:{mode}", hash);
            }
            var enDirect = TryFindEnObbFile(rel);
            if (enDirect is not null)
                return new AoAssetResolveResult(enDirect, "enobb:direct", AoFileCrypto.Md5Hex(rel));
        }

        return null;
    }
}
