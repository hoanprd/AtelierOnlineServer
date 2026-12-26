using System.Text.Json;
using System.Text.Json.Nodes;

namespace AOOfflineServer.Launcher.Models;

/// <summary>
/// Persisted settings for the WinForms launcher supporting both:
/// - Release Player Mode (standalone folder with server/AOOfflineServer.exe, no .sln)
/// - Dev Repo Mode (inside AOOfflineServer.sln workspace, supports Patched APK & Legacy Frida)
/// </summary>
public sealed class LauncherSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string AdbExePath { get; set; } = string.Empty;
    public string MuMuManagerPath { get; set; } = AutoDetectMuMuFile(
        [@"Program Files\Netease\MuMuPlayer\nx_main\MuMuManager.exe", @"Program Files\Netease\MuMuPlayerGlobal-12.0\shell\MuMuManager.exe", @"Program Files\Netease\MuMu Player 12\shell\MuMuManager.exe"],
        "MuMuManager.exe");
    public int MuMuVmIndex { get; set; } = 1;
    public string AdbSerial { get; set; } = string.Empty;
    public int FridaPort { get; set; } = 27042;
    public string PythonExe { get; set; } = "python";
    public string PackageName { get; set; } = "jp.nhnpa.SJAO";
    public string ServerBuildConfig { get; set; } = "Debug";
    public string ConnectionMode { get; set; } = "PatchedApk"; // "PatchedApk" | "LegacyFrida"
    public bool EnableLanBind { get; set; } = false; // false => 127.0.0.1 (no Firewall prompt); true => 0.0.0.0 (LAN / Phone)
    public string LanServerIp { get; set; } = string.Empty;
    public string Language { get; set; } = "jp"; // In-game language: "jp" | "en" (Launcher UI is always EN)
    public string PendingApkLangSync { get; set; } = string.Empty; // Deferred APK language swap when switched without an emulator attached
    public bool LowCpuStaticBackground { get; set; } = false; // Option P-A: optional static background for ultra-low-end PCs
    public string UpdateFeedUrl { get; set; } = string.Empty; // Optional override for online update feed JSON

    private static string AutoDetectMuMuFile(string[] relativeCandidates, string exeFallback)
    {
        foreach (var drive in new[] { "C", "D", "E", "F" })
        {
            foreach (var rel in relativeCandidates)
            {
                var p = $"{drive}:\\{rel}";
                if (File.Exists(p)) return p;
            }
        }
        return exeFallback;
    }

    public static string FindRepoRoot()
    {
        var baseDir = Path.GetFullPath(AppContext.BaseDirectory);
        if (File.Exists(Path.Combine(baseDir, "server", "AOOfflineServer.exe"))
            || File.Exists(Path.Combine(baseDir, "server", "AOPrivateServer.exe"))
            || ((File.Exists(Path.Combine(baseDir, "AOOfflineServer.exe")) || File.Exists(Path.Combine(baseDir, "AOPrivateServer.exe")))
                && !File.Exists(Path.Combine(baseDir, "AOOfflineServer.sln"))))
        {
            return baseDir;
        }

        foreach (var start in new[] { baseDir, Environment.CurrentDirectory })
        {
            if (string.IsNullOrWhiteSpace(start) || !Directory.Exists(start)) continue;
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "AOOfflineServer.sln")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }

        return baseDir;
    }

    public bool IsReleaseMode(string appRoot) =>
        !File.Exists(Path.Combine(appRoot, "AOOfflineServer.sln"));

    public static string GetSettingsFilePath(string appRoot) =>
        Path.Combine(appRoot, "launcher_settings.json");

    public static LauncherSettings Load(string appRoot)
    {
        var path = GetSettingsFilePath(appRoot);
        LauncherSettings s;
        if (!File.Exists(path))
        {
            s = new LauncherSettings();
        }
        else
        {
            try
            {
                var json = File.ReadAllText(path);
                s = JsonSerializer.Deserialize<LauncherSettings>(json, JsonOptions) ?? new LauncherSettings();
            }
            catch
            {
                s = new LauncherSettings();
            }
        }

        if (string.IsNullOrWhiteSpace(s.ConnectionMode))
            s.ConnectionMode = "PatchedApk";
        s.Language = Services.Loc.NormalizeMode(s.Language);
        if (s.IsReleaseMode(appRoot))
            s.ConnectionMode = "PatchedApk";
        return s;
    }

    public void Save(string appRoot)
    {
        var path = GetSettingsFilePath(appRoot);
        var json = JsonSerializer.Serialize(this, JsonOptions);
        File.WriteAllText(path, json);
    }

    public string ResolveAdbExePath(string appRoot)
    {
        if (!string.IsNullOrWhiteSpace(AdbExePath) && File.Exists(AdbExePath))
            return AdbExePath;

        string[] candidates =
        [
            Path.Combine(appRoot, "tools", "adb", "adb.exe"),
            Path.Combine(appRoot, "tools", "release_tools", "platform-tools", "adb.exe"),
            Path.Combine(AppContext.BaseDirectory, "tools", "adb", "adb.exe")
        ];
        foreach (var c in candidates)
        {
            if (File.Exists(c)) return c;
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var cand = Path.Combine(dir.Trim(), "adb.exe");
                if (File.Exists(cand)) return cand;
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[LauncherSettings] " + ex.Message); }
        }

        string[] emuRel =
        [
            @"Program Files\Netease\MuMuPlayer\nx_main\adb.exe",
            @"Program Files\Netease\MuMuPlayerGlobal-12.0\shell\adb.exe",
            @"Program Files\Netease\MuMu Player 12\shell\adb.exe",
            @"LDPlayer\LDPlayer9\adb.exe",
            @"LDPlayer\LDPlayer4.0\adb.exe",
            @"Program Files\BlueStacks_nxt\HD-Adb.exe",
            @"Program Files (x86)\Nox\bin\nox_adb.exe",
            @"Program Files\Microvirt\MEmu\adb.exe"
        ];
        foreach (var drive in new[] { "C", "D", "E", "F" })
        {
            foreach (var rel in emuRel)
            {
                var p = $"{drive}:\\{rel}";
                if (File.Exists(p)) return p;
            }
        }

        return "adb.exe";
    }

    public string GetBundledApkPath(string appRoot, string? gameLang = null)
    {
        var gl = string.IsNullOrWhiteSpace(gameLang) ? Services.Loc.ParseMode(Language).GameLang : gameLang.Trim().ToLowerInvariant();
        var fileName = gl == "en" ? "AO_EN_v3.15.3_Offline.apk" : "AO_JP_v3.15.3_Offline.apk";
        var releaseApk = Path.Combine(appRoot, "client", fileName);
        if (File.Exists(releaseApk)) return releaseApk;
        var distApk = Path.Combine(appRoot, "dist", "AOOfflineServer_Release", "client", fileName);
        if (File.Exists(distApk)) return distApk;
        if (gl == "en")
        {
            var jpFallback = Path.Combine(appRoot, "client", "AO_JP_v3.15.3_Offline.apk");
            if (File.Exists(jpFallback)) return jpFallback;
        }
        return releaseApk;
    }

    public void WriteServerLanguage(string appRoot, string gameLang)
    {
        var norm = string.Equals(gameLang?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? "en" : "jp";
        var path = GetServerAppsettingsPath(appRoot);
        if (!File.Exists(path)) return;
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(path))?.AsObject() ?? new JsonObject();
            var ao = root["AOServer"]?.AsObject() ?? new JsonObject();
            ao["Language"] = norm;
            root["AOServer"] = ao;
            File.WriteAllText(path, root.ToJsonString(JsonOptions));
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[LauncherSettings] " + ex.Message); }
    }

    public string GetServerProjectDir(string appRoot) =>
        IsReleaseMode(appRoot)
            ? (Directory.Exists(Path.Combine(appRoot, "server")) ? Path.Combine(appRoot, "server") : appRoot)
            : Path.Combine(appRoot, "src", "AOOfflineServer");

    public string GetServerProjectFile(string appRoot) =>
        Path.Combine(appRoot, "src", "AOOfflineServer", "AOOfflineServer.csproj");

    public string GetServerOutputDir(string appRoot)
    {
        if (IsReleaseMode(appRoot))
            return GetServerProjectDir(appRoot);

        var config = string.Equals(ServerBuildConfig, "Release", StringComparison.OrdinalIgnoreCase)
            ? "Release"
            : "Debug";
        return Path.Combine(GetServerProjectDir(appRoot), "bin", config, "net9.0");
    }

    public string GetServerExePath(string appRoot)
    {
        var dir = GetServerOutputDir(appRoot);
        var newExe = Path.Combine(dir, "AOOfflineServer.exe");
        if (File.Exists(newExe)) return newExe;
        var legacyExe = Path.Combine(dir, "AOPrivateServer.exe");
        return File.Exists(legacyExe) ? legacyExe : newExe;
    }

    public string GetServerWorkDir(string appRoot) =>
        IsReleaseMode(appRoot) ? GetServerOutputDir(appRoot) : GetServerProjectDir(appRoot);

    public string GetServerAppsettingsPath(string appRoot) =>
        Path.Combine(GetServerProjectDir(appRoot), "appsettings.json");

    public string GetFridaRunnerScriptPath(string appRoot) =>
        Path.Combine(appRoot, "scripts", "run_frida_poc.py");

    public string GetFridaHookJsPath(string appRoot) =>
        Path.Combine(appRoot, "hooks", "ao_frida_hook.js");

    public string GetHandoffPath(string appRoot) =>
        Path.Combine(appRoot, "HANDOFF.md");

    public string GetConfigTableDir(string appRoot) =>
        Path.Combine(appRoot, "config", "table");

    public string GetSyncMasterScriptPath(string appRoot) =>
        Path.Combine(appRoot, "scripts", "sync_master_csv.py");

    public ServerAppConfig ReadServerAppConfig(string appRoot)
    {
        var cfg = new ServerAppConfig();
        var path = GetServerAppsettingsPath(appRoot);
        if (File.Exists(path))
        {
            try
            {
                var root = JsonNode.Parse(File.ReadAllText(path))?.AsObject();
                var ao = root?["AOServer"]?.AsObject();
                if (ao is not null)
                {
                    if (ao["ListenPort"]?.GetValue<int>() is int port and > 0)
                        cfg.ListenPort = port;
                    if (ao["SkipForceTutorial"]?.GetValue<bool>() is bool skip)
                        cfg.SkipForceTutorial = skip;
                    if (ao["DatabasePath"]?.GetValue<string>() is string dbPath && !string.IsNullOrWhiteSpace(dbPath))
                        cfg.DatabasePath = dbPath;
                    if (ao["AssetCacheDir"]?.GetValue<string>() is string cDir && !string.IsNullOrWhiteSpace(cDir))
                        cfg.AssetCacheDir = cDir;
                    if (ao["CustomBundlesDir"]?.GetValue<string>() is string cbDir && !string.IsNullOrWhiteSpace(cbDir))
                        cfg.CustomBundlesDir = cbDir;
                    if (ao["EnObbAssetsPath"]?.GetValue<string>() is string enDir && !string.IsNullOrWhiteSpace(enDir))
                        cfg.EnObbAssetsPath = enDir;
                    if (ao["MasterDataDir"]?.GetValue<string>() is string mDir && !string.IsNullOrWhiteSpace(mDir))
                        cfg.MasterDataDir = mDir;
                    if (ao["SpawnListDir"]?.GetValue<string>() is string sDir && !string.IsNullOrWhiteSpace(sDir))
                        cfg.SpawnListDir = sDir;
                    if (ao["ClientVersion"]?.GetValue<int>() is int cv)
                        cfg.ClientVersion = cv;
                }
            }
            catch
            {
                // Keep defaults if appsettings.json cannot be parsed.
            }
        }

        // Also overlay appsettings.Local.json in Dev Mode so Launcher inspects the exact same folders as server.
        var localPath = Path.Combine(GetServerProjectDir(appRoot), "appsettings.Local.json");
        if (File.Exists(localPath))
        {
            try
            {
                var root = JsonNode.Parse(File.ReadAllText(localPath))?.AsObject();
                var ao = root?["AOServer"]?.AsObject();
                if (ao is not null)
                {
                    if (ao["AssetCacheDir"]?.GetValue<string>() is string cDir && !string.IsNullOrWhiteSpace(cDir))
                        cfg.AssetCacheDir = cDir;
                    if (ao["EnObbAssetsPath"]?.GetValue<string>() is string enDir && !string.IsNullOrWhiteSpace(enDir))
                        cfg.EnObbAssetsPath = enDir;
                    if (ao["MasterDataDir"]?.GetValue<string>() is string mDir && !string.IsNullOrWhiteSpace(mDir))
                        cfg.MasterDataDir = mDir;
                    if (ao["SpawnListDir"]?.GetValue<string>() is string sDir && !string.IsNullOrWhiteSpace(sDir))
                        cfg.SpawnListDir = sDir;
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[LauncherSettings] " + ex.Message); }
        }

        cfg.DatabaseFullPath = ResolveDatabasePath(appRoot, cfg.DatabasePath);
        cfg.CacheFullPath = ResolveAssetPath(appRoot, cfg.AssetCacheDir);
        cfg.CustomBundlesFullPath = ResolveAssetPath(appRoot, cfg.CustomBundlesDir);
        cfg.EnObbFullPath = ResolveAssetPath(appRoot, cfg.EnObbAssetsPath);
        cfg.MasterFullPath = ResolveAssetPath(appRoot, cfg.MasterDataDir);
        cfg.SpawnListFullPath = ResolveAssetPath(appRoot, cfg.SpawnListDir);
        return cfg;
    }

    public void UpdateServerAppConfig(string appRoot, int listenPort, bool skipForceTutorial)
    {
        var path = GetServerAppsettingsPath(appRoot);
        JsonObject root;
        if (File.Exists(path))
        {
            root = JsonNode.Parse(File.ReadAllText(path))?.AsObject() ?? new JsonObject();
        }
        else
        {
            root = new JsonObject();
        }

        if (root["AOServer"] is not JsonObject ao)
        {
            ao = new JsonObject();
            root["AOServer"] = ao;
        }

        ao["ListenPort"] = listenPort;
        ao["SkipForceTutorial"] = skipForceTutorial;

        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, root.ToJsonString(JsonOptions));

        if (!IsReleaseMode(appRoot))
        {
            var builtSettingsPath = Path.Combine(GetServerOutputDir(appRoot), "appsettings.json");
            if (Directory.Exists(GetServerOutputDir(appRoot)))
            {
                File.WriteAllText(builtSettingsPath, root.ToJsonString(JsonOptions));
            }
        }
    }

    private string ResolveDatabasePath(string appRoot, string configuredPath)
    {
        string resolved;
        if (Path.IsPathRooted(configuredPath))
            resolved = Path.GetFullPath(configuredPath);
        else
            resolved = IsReleaseMode(appRoot)
                ? Path.GetFullPath(Path.Combine(appRoot, configuredPath))
                : Path.GetFullPath(Path.Combine(GetServerOutputDir(appRoot), configuredPath));

        if (!File.Exists(resolved)
            && Path.GetFileName(resolved).Equals("ao_offline.db", StringComparison.OrdinalIgnoreCase))
        {
            var legacyDb = Path.Combine(Path.GetDirectoryName(resolved) ?? string.Empty, "ao_private.db");
            if (File.Exists(legacyDb))
                return legacyDb;
        }
        return resolved;
    }

    private static string ResolveAssetPath(string appRoot, string configuredPath)
    {
        if (string.IsNullOrWhiteSpace(configuredPath)) return string.Empty;
        return Path.IsPathRooted(configuredPath)
            ? Path.GetFullPath(configuredPath)
            : Path.GetFullPath(Path.Combine(appRoot, configuredPath));
    }
}

public sealed class ServerAppConfig
{
    public int ListenPort { get; set; } = 18180;
    public bool SkipForceTutorial { get; set; }
    public string DatabasePath { get; set; } = "data/ao_offline.db";
    public string DatabaseFullPath { get; set; } = string.Empty;
    public string AssetCacheDir { get; set; } = "data/Caches";
    public string CustomBundlesDir { get; set; } = "CustomBundles";
    public string EnObbAssetsPath { get; set; } = "data/EnObb";
    public string MasterDataDir { get; set; } = "data/master";
    public string SpawnListDir { get; set; } = "data/SpawnList";
    public string CacheFullPath { get; set; } = string.Empty;
    public string CustomBundlesFullPath { get; set; } = string.Empty;
    public string EnObbFullPath { get; set; } = string.Empty;
    public string MasterFullPath { get; set; } = string.Empty;
    public string SpawnListFullPath { get; set; } = string.Empty;
    public int ClientVersion { get; set; } = 31503;
}
