namespace AOOfflineServer.Assets;

public sealed record AoAssetResolveResult(string FullPath, string MatchMode, string CacheName, byte[]? InMemoryBytes = null);

public interface IAssetStore
{
    string CacheDir { get; }
    string? CustomBundlesDir { get; }
    string? EnObbAssetsDir { get; }
    string? LocalizationBundlesRootDir { get; }
    string ActiveLanguage { get; }
    bool Exists { get; }
    string? HeaderLastUpdate { get; }
    string? VersionListRelativePath { get; }
    int VersionListEntryCount { get; }
    int LocalCacheFileCount { get; }
    int CustomBundleCount { get; }
    int LocalizedBundleCount { get; }
    int EnObbWhitelistCount { get; }
    void ReloadManifest();
    bool HasVersionPath(string relPath);
    AoAssetResolveResult? Resolve(string rawAssetPath);
}
