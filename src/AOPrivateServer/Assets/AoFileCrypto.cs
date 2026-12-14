using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AOPrivateServer.Assets;

/// <summary>
/// Exact port of Atelier Online JP v3.15.3 FileManager encryption/decryption.
/// Verified against FileManager..cctor, FileManager.GenerateKeyFromPassword,
/// FileManager.DecryptBytes, and FileManager.LoadFromBytes in libil2cpp.so & exportAOJP.c:
///   - PBKDF2-HMAC-SHA1 (Rfc2898DeriveBytes), 327 iterations (0x147)
///   - Salt: "jIH1XFsFaxbiIe1a" (UTF-8)
///   - Default Password: "EO87fRAJE7F2DVlv"
///   - AES-256-CBC (RijndaelManaged default KeySize=256, BlockSize=128, PKCS7)
///   - Inner payload: GZip-compressed UTF-8 JSON (Ionic.Zlib.GZipStream)
/// </summary>
public static class AoFileCrypto
{
    public const string DefaultSalt = "jIH1XFsFaxbiIe1a";
    public const string DefaultEncryptKey = "EO87fRAJE7F2DVlv";
    public const int Iterations = 327; // 0x147

    private static (byte[] Key, byte[] Iv) DeriveKeyAndIv(string? password = null)
    {
        var pw = string.IsNullOrEmpty(password) ? DefaultEncryptKey : password;
        var saltBytes = Encoding.UTF8.GetBytes(DefaultSalt);
#pragma warning disable SYSLIB0041 // Match OG .NET Rfc2898DeriveBytes SHA1 sequential GetBytes(32) + GetBytes(16)
        using var kdf = new Rfc2898DeriveBytes(pw, saltBytes, Iterations);
#pragma warning restore SYSLIB0041
        var key = kdf.GetBytes(32);
        var iv = kdf.GetBytes(16);
        return (key, iv);
    }

    public static byte[] DecryptToRawBytes(byte[] encryptedBytes, string? password = null)
    {
        var (key, iv) = DeriveKeyAndIv(password);
        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.BlockSize = 128;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = key;
        aes.IV = iv;

        using var dec = aes.CreateDecryptor();
        var gzBytes = dec.TransformFinalBlock(encryptedBytes, 0, encryptedBytes.Length);

        using var input = new MemoryStream(gzBytes);
        using var gz = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        gz.CopyTo(output);
        return output.ToArray();
    }

    public static string DecryptFileToString(string filePath, string? password = null)
    {
        var enc = File.ReadAllBytes(filePath);
        return Encoding.UTF8.GetString(DecryptToRawBytes(enc, password));
    }

    public static byte[] EncryptString(string content, string? password = null)
    {
        var utf8 = Encoding.UTF8.GetBytes(content);
        byte[] gzBytes;
        using (var ms = new MemoryStream())
        {
            using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            {
                gz.Write(utf8, 0, utf8.Length);
            }
            gzBytes = ms.ToArray();
        }

        var (key, iv) = DeriveKeyAndIv(password);
        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.BlockSize = 128;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = key;
        aes.IV = iv;

        using var enc = aes.CreateEncryptor();
        return enc.TransformFinalBlock(gzBytes, 0, gzBytes.Length);
    }

    public static string Md5Hex(string text) =>
        Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}

public sealed record AoAssetResolveResult(string FullPath, string MatchMode, string CacheName, byte[]? InMemoryBytes = null);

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
///   2) CustomBundles directory (E:\PostGitHub\AOPrivateServer\CustomBundles)
///   3) Original local Android cache directory (files/Caches)
/// </summary>
public sealed class AoAssetStore
{
    private readonly object _manifestLock = new();
    private volatile Dictionary<string, byte[]> _inMemoryByMd5 = new(StringComparer.OrdinalIgnoreCase);
    private volatile HashSet<string> _versionPaths = new(StringComparer.OrdinalIgnoreCase);

    public string CacheDir { get; }
    public string? CustomBundlesDir { get; }
    public bool Exists => Directory.Exists(CacheDir) || (!string.IsNullOrEmpty(CustomBundlesDir) && Directory.Exists(CustomBundlesDir));
    public string? HeaderLastUpdate { get; private set; }
    public string? VersionListRelativePath { get; private set; }
    public int VersionListEntryCount { get; private set; }
    public int LocalCacheFileCount { get; private set; }
    public int CustomBundleCount { get; private set; }

    public AoAssetStore(string cacheDir, string? customBundlesDir = null)
    {
        CacheDir = cacheDir;
        CustomBundlesDir = string.IsNullOrWhiteSpace(customBundlesDir) ? null : customBundlesDir;
        InspectAndBuildManifest();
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

            // Build deterministic lastupdate string distinct from stock cache whenever CustomBundles exist
            string effectiveLastUpdate = HeaderLastUpdate ?? "2/21/2022 3:35:36 PM";
            if (customManifest is not null && customByPath.Count > 0)
            {
                if (DateTime.TryParseExact(customManifest.versionTag, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsedDt))
                {
                    effectiveLastUpdate = parsedDt.ToString("M/d/yyyy h:mm:ss tt", CultureInfo.InvariantCulture);
                }
                else
                {
                    effectiveLastUpdate = "12/8/2026 10:00:00 PM";
                }
            }

            var filteredList = new JsonArray();
            var nextVersionPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int omittedMissingCount = 0;
            int overriddenCount = 0;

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

                // Omit missing timing==0 optional bundles (Sound/Vo/*, optional SFX/Music, etc.) so client
                // gets GetVersionInfo == null and skips cleanly instead of looping on HTTP 404!
                if (inCache || timing != 0 || required != 0)
                {
                    filteredList.Add(obj.DeepClone());
                    nextVersionPaths.Add(relPath.Replace('\\', '/'));
                }
                else
                {
                    omittedMissingCount++;
                }
            }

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

            if (customByPath.Count > 0 || omittedMissingCount > 0)
            {
                var updatedHeaderBytes = AoFileCrypto.EncryptString(headerNode!.ToJsonString());
                var updatedVlBytes = AoFileCrypto.EncryptString(vlNode.ToJsonString());
                nextInMemory[headerHash] = updatedHeaderBytes;
                nextInMemory[vlHash] = updatedVlBytes;
                nextInMemory[AoFileCrypto.Md5Hex(VersionListRelativePath.Replace('\\', '/'))] = updatedVlBytes;

                Console.WriteLine(
                    $"[ASSET OVERLAY] lastupdate=\"{effectiveLastUpdate}\" | entries={VersionListEntryCount} (custom={overriddenCount}, omittedMissing={omittedMissingCount})");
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

        if (!Directory.Exists(CacheDir)) return null;

        // 3) Direct filename match (e.g. cached banner .jpg files or direct hash requests)
        if (!string.IsNullOrEmpty(fileName))
        {
            var direct = Path.Combine(CacheDir, fileName);
            if (File.Exists(direct))
                return new AoAssetResolveResult(direct, "direct", fileName);
        }

        // 4) MD5 matches inside original files/Caches
        foreach (var (mode, hash) in candidateMd5s)
        {
            var cachePath = Path.Combine(CacheDir, hash);
            if (File.Exists(cachePath))
                return new AoAssetResolveResult(cachePath, mode, hash);
        }

        return null;
    }
}
