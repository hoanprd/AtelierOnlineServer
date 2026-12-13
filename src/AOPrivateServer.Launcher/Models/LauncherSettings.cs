using System.Text.Json;
using System.Text.Json.Nodes;

namespace AOPrivateServer.Launcher.Models;

/// <summary>
/// Persisted settings for the WinForms launcher plus helpers to read/update AOPrivateServer appsettings.json.
/// </summary>
public sealed class LauncherSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string AdbExePath { get; set; } = AutoDetectMuMuFile(
        [@"Program Files\Netease\MuMuPlayer\nx_main\adb.exe", @"Program Files\Netease\MuMuPlayerGlobal-12.0\shell\adb.exe", @"Program Files\Netease\MuMu Player 12\shell\adb.exe"],
        "adb.exe");
    public string MuMuManagerPath { get; set; } = AutoDetectMuMuFile(
        [@"Program Files\Netease\MuMuPlayer\nx_main\MuMuManager.exe", @"Program Files\Netease\MuMuPlayerGlobal-12.0\shell\MuMuManager.exe", @"Program Files\Netease\MuMu Player 12\shell\MuMuManager.exe"],
        "MuMuManager.exe");
    public int MuMuVmIndex { get; set; } = 1;
    public string AdbSerial { get; set; } = "127.0.0.1:16416";
    public int FridaPort { get; set; } = 27042;
    public string PythonExe { get; set; } = "python";
    public string PackageName { get; set; } = "jp.nhnpa.SJAO";
    public string ServerBuildConfig { get; set; } = "Debug";

    private static string AutoDetectMuMuFile(string[] relativeCandidates, string exeFallback)
    {
        foreach (var drive in new[] { "E", "C", "D", "F" })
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
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "AOPrivateServer.sln")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
        }

        return Environment.CurrentDirectory;
    }

    public static string GetSettingsFilePath(string repoRoot) => Path.Combine(repoRoot, "launcher_settings.json");

    public static LauncherSettings Load(string repoRoot)
    {
        var path = GetSettingsFilePath(repoRoot);
        if (!File.Exists(path))
        {
            return new LauncherSettings();
        }

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<LauncherSettings>(json, JsonOptions) ?? new LauncherSettings();
        }
        catch
        {
            return new LauncherSettings();
        }
    }

    public void Save(string repoRoot)
    {
        var path = GetSettingsFilePath(repoRoot);
        var json = JsonSerializer.Serialize(this, JsonOptions);
        File.WriteAllText(path, json);
    }

    public string GetServerProjectDir(string repoRoot) =>
        Path.Combine(repoRoot, "src", "AOPrivateServer");

    public string GetServerProjectFile(string repoRoot) =>
        Path.Combine(GetServerProjectDir(repoRoot), "AOPrivateServer.csproj");

    public string GetServerOutputDir(string repoRoot)
    {
        var config = string.Equals(ServerBuildConfig, "Release", StringComparison.OrdinalIgnoreCase)
            ? "Release"
            : "Debug";
        return Path.Combine(GetServerProjectDir(repoRoot), "bin", config, "net9.0");
    }

    public string GetServerExePath(string repoRoot) =>
        Path.Combine(GetServerOutputDir(repoRoot), "AOPrivateServer.exe");

    public string GetServerAppsettingsPath(string repoRoot) =>
        Path.Combine(GetServerProjectDir(repoRoot), "appsettings.json");

    public string GetFridaRunnerScriptPath(string repoRoot) =>
        Path.Combine(repoRoot, "scripts", "run_frida_poc.py");

    public string GetFridaHookJsPath(string repoRoot) =>
        Path.Combine(repoRoot, "hooks", "ao_frida_hook.js");

    public string GetHandoffPath(string repoRoot) =>
        Path.Combine(repoRoot, "HANDOFF.md");

    public string GetConfigTableDir(string repoRoot) =>
        Path.Combine(repoRoot, "config", "table");

    public string GetSyncMasterScriptPath(string repoRoot) =>
        Path.Combine(repoRoot, "scripts", "sync_master_csv.py");

    public ServerAppConfig ReadServerAppConfig(string repoRoot)
    {
        var cfg = new ServerAppConfig();
        var path = GetServerAppsettingsPath(repoRoot);
        if (!File.Exists(path))
        {
            cfg.DatabaseFullPath = ResolveDatabasePath(repoRoot, cfg.DatabasePath);
            return cfg;
        }

        try
        {
            var root = JsonNode.Parse(File.ReadAllText(path))?.AsObject();
            var ao = root?["AOServer"]?.AsObject();
            if (ao is not null)
            {
                if (ao["ListenPort"]?.GetValue<int>() is int port and > 0)
                {
                    cfg.ListenPort = port;
                }

                if (ao["SkipForceTutorial"]?.GetValue<bool>() is bool skip)
                {
                    cfg.SkipForceTutorial = skip;
                }

                if (ao["DatabasePath"]?.GetValue<string>() is string dbPath && !string.IsNullOrWhiteSpace(dbPath))
                {
                    cfg.DatabasePath = dbPath;
                }

                if (ao["ClientVersion"]?.GetValue<int>() is int cv)
                {
                    cfg.ClientVersion = cv;
                }
            }
        }
        catch
        {
            // Keep defaults if appsettings.json cannot be parsed.
        }

        cfg.DatabaseFullPath = ResolveDatabasePath(repoRoot, cfg.DatabasePath);
        return cfg;
    }

    public void UpdateServerAppConfig(string repoRoot, int listenPort, bool skipForceTutorial)
    {
        var path = GetServerAppsettingsPath(repoRoot);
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

        File.WriteAllText(path, root.ToJsonString(JsonOptions));

        // Also mirror to built output appsettings.json if the server binary folder already exists.
        var builtSettingsPath = Path.Combine(GetServerOutputDir(repoRoot), "appsettings.json");
        if (Directory.Exists(GetServerOutputDir(repoRoot)))
        {
            File.WriteAllText(builtSettingsPath, root.ToJsonString(JsonOptions));
        }
    }

    private string ResolveDatabasePath(string repoRoot, string configuredPath)
    {
        if (Path.IsPathRooted(configuredPath))
        {
            return configuredPath;
        }

        return Path.GetFullPath(Path.Combine(GetServerOutputDir(repoRoot), configuredPath));
    }
}

public sealed class ServerAppConfig
{
    public int ListenPort { get; set; } = 18180;
    public bool SkipForceTutorial { get; set; }
    public string DatabasePath { get; set; } = "data/ao_private.db";
    public string DatabaseFullPath { get; set; } = string.Empty;
    public int ClientVersion { get; set; } = 31503;
}
