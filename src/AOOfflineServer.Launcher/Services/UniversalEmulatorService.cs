using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace AOOfflineServer.Launcher.Services;

public sealed record EmulatorDeviceInfo(
    string Serial,
    string EmulatorGuess,
    string Model,
    string AndroidVersion,
    int ApiLevel,
    string AbiList,
    bool SupportsArm,
    bool ApkInstalled)
{
    public string DisplayName
    {
        get
        {
            var arm = SupportsArm ? "ARM OK" : "NO ARM!";
            var apk = ApkInstalled ? "APK OK" : Loc.T("LNC_DEV_NO_APK", "No APK");
            var ver = string.IsNullOrWhiteSpace(AndroidVersion) ? "?" : AndroidVersion;
            return $"{EmulatorGuess} ({Serial}) — Android {ver} | {arm} | {apk}";
        }
    }
}

/// <summary>
/// Universal zero-root ADB bridge supporting MuMu, LDPlayer, BlueStacks, Nox, MEmu,
/// Android Studio AVD, WSA, and USB/Wi-Fi physical devices across Android 6-15.
/// </summary>
public sealed class UniversalEmulatorService
{
    private const int ClientBakedPort = 18180;
    private readonly string? _appRoot;

    public const string ServerUrlFileName = "ao_server_url.txt";
    public const string ResetPrefsMarkerName = ".reset_prefs";

    public UniversalEmulatorService(string? appRoot = null)
    {
        _appRoot = appRoot;
    }

    private bool IsBundledAdb(string adbPath) => ChildProcessGuard.IsPathInsideDirectory(adbPath, _appRoot);

    public static List<int> FindBundledAdbProcessIds(string appRoot)
    {
        var pids = new List<int>();
        if (string.IsNullOrWhiteSpace(appRoot)) return pids;

        foreach (var proc in Process.GetProcessesByName("adb"))
        {
            try
            {
                var imgPath = ChildProcessGuard.TryGetProcessImagePath(proc);
                if (ChildProcessGuard.IsPathInsideDirectory(imgPath, appRoot))
                    pids.Add(proc.Id);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[UniversalEmulatorService] FindBundledAdbProcessIds: " + ex.Message);
            }
            finally
            {
                proc.Dispose();
            }
        }
        return pids;
    }

    public static bool HasRunningBundledAdb(string appRoot) => FindBundledAdbProcessIds(appRoot).Count > 0;

    public async Task<int> StopBundledAdbDaemonAsync(
        string appRoot,
        string? resolvedAdbPath,
        Action<string>? log = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(appRoot)) return 0;

        var matches = new List<(int Pid, string ImagePath)>();
        foreach (var proc in Process.GetProcessesByName("adb"))
        {
            try
            {
                var imgPath = ChildProcessGuard.TryGetProcessImagePath(proc);
                if (!string.IsNullOrWhiteSpace(imgPath) && ChildProcessGuard.IsPathInsideDirectory(imgPath, appRoot))
                    matches.Add((proc.Id, imgPath));
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[UniversalEmulatorService] StopBundledAdb scan: " + ex.Message);
            }
            finally
            {
                proc.Dispose();
            }
        }

        if (matches.Count == 0)
            return 0;

        string? bundledAdb = null;
        if (!string.IsNullOrWhiteSpace(resolvedAdbPath)
            && File.Exists(resolvedAdbPath)
            && ChildProcessGuard.IsPathInsideDirectory(resolvedAdbPath, appRoot))
        {
            bundledAdb = resolvedAdbPath;
        }
        else if (File.Exists(matches[0].ImagePath))
        {
            bundledAdb = matches[0].ImagePath;
        }

        if (!string.IsNullOrWhiteSpace(bundledAdb))
        {
            await ManagedProcess.RunOneShotAsync(
                bundledAdb,
                "kill-server",
                Path.GetDirectoryName(bundledAdb),
                timeoutMs: 4000,
                ct: ct,
                attachToJob: false).ConfigureAwait(false);
        }

        await Task.Delay(150, ct).ConfigureAwait(false);

        int killedFallback = 0;
        foreach (var proc in Process.GetProcessesByName("adb"))
        {
            try
            {
                var imgPath = ChildProcessGuard.TryGetProcessImagePath(proc);
                if (ChildProcessGuard.IsPathInsideDirectory(imgPath, appRoot))
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(2000);
                    killedFallback++;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[UniversalEmulatorService] StopBundledAdb kill: " + ex.Message);
            }
            finally
            {
                proc.Dispose();
            }
        }

        log?.Invoke($"[ADB] Stopped bundled adb.exe daemon ({matches.Count} detected, {killedFallback} force-terminated).");
        return matches.Count;
    }

    private static readonly int[] KnownLocalPorts =
    [
        // MuMu Player 12 / 6
        16384, 16416, 16448, 16480, 7555,
        // LDPlayer 4/5/9 & BlueStacks fallback
        5555, 5557, 5559, 5561, 5565, 5575, 5585,
        // NoxPlayer
        62001, 62025, 62026, 62027,
        // MEmu Play
        21503, 21513, 21523,
        // Windows Subsystem for Android
        58526
    ];

    public async Task<List<EmulatorDeviceInfo>> DiscoverDevicesAsync(
        string adbPath,
        string? muMuManagerPath,
        string packageName,
        Action<string>? log = null,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath))
        {
            log?.Invoke($"[ADB ERR] adb.exe not found at: {adbPath}");
            return [];
        }

        var adbDir = Path.GetDirectoryName(adbPath);
        await ManagedProcess.RunOneShotAsync(adbPath, "start-server", adbDir, 10000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);

        // Collect candidate localhost ports from known emulators + BlueStacks config + MuMuManager
        var candidatePorts = new HashSet<int>(KnownLocalPorts);
        foreach (var p in ReadBlueStacksAdbPorts())
            candidatePorts.Add(p);

        if (!string.IsNullOrWhiteSpace(muMuManagerPath) && File.Exists(muMuManagerPath))
        {
            var mumu = new MuMuAdbService();
            var vms = await mumu.QueryMuMuInstancesAsync(muMuManagerPath, ct).ConfigureAwait(false);
            foreach (var vm in vms.Where(v => v.IsStarted && v.AdbPort > 0))
                candidatePorts.Add(vm.AdbPort);
        }

        // Fast parallel TCP probe so closed ports never stall discovery
        var openPorts = await ProbeOpenLocalPortsAsync(candidatePorts, timeoutMs: 250, ct).ConfigureAwait(false);
        foreach (var port in openPorts)
        {
            var serial = $"127.0.0.1:{port}";
            await ManagedProcess.RunOneShotAsync(adbPath, $"connect {serial}", adbDir, 4000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        }

        // Query all connected devices
        var devRes = await ManagedProcess.RunOneShotAsync(adbPath, "devices -l", adbDir, 6000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        var onlineSerials = new List<string>();
        foreach (var raw in devRes.StdOut.Split('\n'))
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase))
                continue;
            var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && string.Equals(parts[1], "device", StringComparison.OrdinalIgnoreCase))
            {
                onlineSerials.Add(parts[0]);
            }
        }

        // Deduplicate alias pairs (e.g., emulator-5554 and 127.0.0.1:5555) only when different serials remain readable
        var results = new List<EmulatorDeviceInfo>();
        foreach (var serial in onlineSerials.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var info = await InspectDeviceAsync(adbPath, serial, packageName, ct).ConfigureAwait(false);
            if (info is not null)
                results.Add(info);
        }

        return results;
    }

    private static async Task<List<int>> ProbeOpenLocalPortsAsync(IEnumerable<int> ports, int timeoutMs, CancellationToken ct)
    {
        var tasks = ports.Select(async port =>
        {
            try
            {
                using var client = new TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(timeoutMs);
                await client.ConnectAsync(IPAddress.Loopback, port, cts.Token).ConfigureAwait(false);
                return port;
            }
            catch
            {
                return -1;
            }
        });

        var done = await Task.WhenAll(tasks).ConfigureAwait(false);
        return done.Where(p => p > 0).Distinct().OrderBy(p => p).ToList();
    }

    private static IEnumerable<int> ReadBlueStacksAdbPorts()
    {
        var ports = new List<int>();
        var commonAppData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string[] confPaths =
        [
            Path.Combine(commonAppData, "BlueStacks_nxt", "bluestacks.conf"),
            Path.Combine(commonAppData, "BlueStacks", "bluestacks.conf")
        ];
        foreach (var path in confPaths)
        {
            if (!File.Exists(path)) continue;
            try
            {
                var txt = File.ReadAllText(path);
                foreach (Match m in Regex.Matches(txt, @"adb_port=""?(\d{2,5})""?"))
                {
                    if (int.TryParse(m.Groups[1].Value, out var p) && p > 0 && p < 65536)
                        ports.Add(p);
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[UniversalEmulatorService] " + ex.Message); }
        }
        return ports;
    }

    public async Task<EmulatorDeviceInfo?> InspectDeviceAsync(
        string adbPath,
        string serial,
        string packageName,
        CancellationToken ct = default)
    {
        var adbDir = Path.GetDirectoryName(adbPath);
        var state = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} get-state", adbDir, 4000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        if (state.ExitCode != 0 || !state.StdOut.Contains("device", StringComparison.OrdinalIgnoreCase))
            return null;

        var cmd = $"-s {serial} shell \"getprop ro.product.model; echo __SEP__; getprop ro.product.manufacturer; echo __SEP__; getprop ro.build.version.release; echo __SEP__; getprop ro.build.version.sdk; echo __SEP__; getprop ro.product.cpu.abilist; echo __SEP__; pm path {packageName}\"";
        var res = await ManagedProcess.RunOneShotAsync(adbPath, cmd, adbDir, 6000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        var segs = res.StdOut.Split("__SEP__");
        string GetSeg(int i) => i < segs.Length ? segs[i].Trim() : string.Empty;

        var model = GetSeg(0);
        var mfg = GetSeg(1);
        var ver = GetSeg(2);
        int.TryParse(GetSeg(3), out var api);
        var abis = GetSeg(4);
        var pmPath = GetSeg(5);

        bool supportsArm = abis.Contains("arm64-v8a", StringComparison.OrdinalIgnoreCase)
            || abis.Contains("armeabi-v7a", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(abis); // Don't falsely warn if prop unavailable
        bool installed = pmPath.Contains("package:", StringComparison.OrdinalIgnoreCase);

        var guess = GuessEmulatorName(serial, model, mfg);
        return new EmulatorDeviceInfo(serial, guess, model, ver, api, abis, supportsArm, installed);
    }

    private static string GuessEmulatorName(string serial, string model, string mfg)
    {
        var hay = $"{serial} {model} {mfg}".ToLowerInvariant();
        if (hay.Contains("mumu") || serial.EndsWith(":16384") || serial.EndsWith(":16416") || serial.EndsWith(":16448") || serial.EndsWith(":7555"))
            return "MuMu Player";
        if (hay.Contains("nox") || serial.EndsWith(":62001") || serial.EndsWith(":62025"))
            return "NoxPlayer";
        if (hay.Contains("memu") || hay.Contains("microvirt") || serial.EndsWith(":21503") || serial.EndsWith(":21513"))
            return "MEmu Play";
        if (hay.Contains("ldplayer") || hay.Contains("changzhi") || hay.Contains("leidian"))
            return "LDPlayer";
        if (hay.Contains("bluestacks") || hay.Contains("bs5"))
            return "BlueStacks";
        if (hay.Contains("subsystem for android") || serial.EndsWith(":58526"))
            return "WSA";
        if (serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase))
            return "Android Emulator/AVD";
        if (Regex.IsMatch(serial, @"^\d+\.\d+\.\d+\.\d+:\d+$") && !serial.StartsWith("127.0.0.1:"))
            return string.IsNullOrWhiteSpace(model) ? "Wi-Fi Android" : model;
        return string.IsNullOrWhiteSpace(model) ? "Android Device" : model;
    }

    public async Task<(bool Ok, string Message)> ConnectManualSerialAsync(
        string adbPath,
        string serial,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath))
            return (false, $"adb.exe not found: {adbPath}");
        var adbDir = Path.GetDirectoryName(adbPath);
        var res = await ManagedProcess.RunOneShotAsync(adbPath, $"connect {serial.Trim()}", adbDir, 8000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        var msg = $"{res.StdOut} {res.StdErr}".Trim();
        var ok = res.ExitCode == 0 && (msg.Contains("connected", StringComparison.OrdinalIgnoreCase) || msg.Contains("already", StringComparison.OrdinalIgnoreCase));
        return (ok, msg);
    }

    public async Task<(bool Ok, bool SignatureConflict, string Message)> InstallApkAsync(
        string adbPath,
        string serial,
        string apkPath,
        Action<string>? log = null,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath))
            return (false, false, $"adb.exe not found: {adbPath}");
        if (!File.Exists(apkPath))
            return (false, false, $"APK file not found: {apkPath}");

        var adbDir = Path.GetDirectoryName(adbPath);
        log?.Invoke($"[APK] adb -s {serial} install -r \"{apkPath}\"");
        var res = await ManagedProcess.RunOneShotAsync(
            adbPath,
            $"-s {serial} install -r \"{apkPath}\"",
            adbDir,
            timeoutMs: 180000,
            ct: ct,
            attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);

        var combined = $"{res.StdOut}\n{res.StdErr}".Trim();
        if (res.ExitCode == 0 && combined.Contains("Success", StringComparison.OrdinalIgnoreCase))
            return (true, false, "APK installed successfully!");

        bool sigConflict = combined.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE", StringComparison.OrdinalIgnoreCase)
            || combined.Contains("INSTALL_FAILED_SIGNATURE_MISMATCH", StringComparison.OrdinalIgnoreCase);
        return (false, sigConflict, combined);
    }

    public async Task<(bool Ok, string Message)> UninstallPackageAsync(
        string adbPath,
        string serial,
        string packageName,
        CancellationToken ct = default)
    {
        var adbDir = Path.GetDirectoryName(adbPath);
        var res = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} uninstall {packageName}", adbDir, 20000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        var msg = $"{res.StdOut} {res.StdErr}".Trim();
        return (res.ExitCode == 0, msg);
    }

    public async Task<(bool Ok, string Message)> SetupReverseTunnelAsync(
        string adbPath,
        string serial,
        int serverPort,
        Action<string>? log = null,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath))
            return (false, $"adb.exe not found: {adbPath}");

        var adbDir = Path.GetDirectoryName(adbPath);
        log?.Invoke($"[ADB] reverse tcp:{ClientBakedPort} tcp:{serverPort}");
        var rev = await ManagedProcess.RunOneShotAsync(
            adbPath,
            $"-s {serial} reverse tcp:{ClientBakedPort} tcp:{serverPort}",
            adbDir,
            8000,
            ct,
            attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);

        if (rev.ExitCode != 0)
            return (false, $"adb reverse failed: {rev.StdOut} {rev.StdErr}".Trim());

        if (serverPort != ClientBakedPort)
        {
            await ManagedProcess.RunOneShotAsync(
                adbPath,
                $"-s {serial} reverse tcp:{serverPort} tcp:{serverPort}",
                adbDir,
                6000,
                ct,
                attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        }

        return (true, $"Reverse OK ({serial}): device:{ClientBakedPort} -> PC:{serverPort}");
    }

    public async Task<(bool Ok, string Message)> WriteLanServerUrlAsync(
        string adbPath,
        string serial,
        string packageName,
        string? originUrl,
        CancellationToken ct = default)
    {
        var adbDir = Path.GetDirectoryName(adbPath);
        var extDir = $"/sdcard/Android/data/{packageName}/files";
        var remoteFile = $"{extDir}/{ServerUrlFileName}";

        if (string.IsNullOrWhiteSpace(originUrl))
        {
            var rm = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} shell rm -f \"{remoteFile}\"", adbDir, 8000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
            return (rm.ExitCode == 0, rm.ExitCode == 0 ? "Reset to default USB/ADB Reverse (127.0.0.1:18180)." : $"{rm.StdOut} {rm.StdErr}".Trim());
        }

        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmp, originUrl.Trim().TrimEnd('/') + "\n", Encoding.UTF8);
            await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} shell mkdir -p \"{extDir}\"", adbDir, 8000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
            var push = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} push \"{tmp}\" \"{remoteFile}\"", adbDir, 8000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
            return (push.ExitCode == 0, push.ExitCode == 0 ? $"Configured LAN URL: {originUrl}" : $"{push.StdOut} {push.StdErr}".Trim());
        }
        finally
        {
            try { File.Delete(tmp); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[UniversalEmulatorService] " + ex.Message); }
        }
    }

    public async Task<(bool Ok, string Message)> LaunchGameAsync(
        string adbPath,
        string serial,
        string packageName,
        CancellationToken ct = default)
    {
        var adbDir = Path.GetDirectoryName(adbPath);
        var res = await ManagedProcess.RunOneShotAsync(
            adbPath,
            $"-s {serial} shell monkey -p {packageName} -c android.intent.category.LAUNCHER 1",
            adbDir,
            10000,
            ct,
            attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        return (res.ExitCode == 0, res.ExitCode == 0 ? $"Launched {packageName}!" : $"{res.StdOut} {res.StdErr}".Trim());
    }

    public async Task<(bool Ok, string Message)> ForceStopGameAsync(
        string adbPath,
        string serial,
        string packageName,
        CancellationToken ct = default)
    {
        var adbDir = Path.GetDirectoryName(adbPath);
        var res = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} shell am force-stop {packageName}", adbDir, 8000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        return (res.ExitCode == 0, res.ExitCode == 0 ? $"Stopped {packageName}" : $"{res.StdOut} {res.StdErr}".Trim());
    }

    public async Task<(bool Running, int Pid)> IsGameRunningAsync(
        string adbPath,
        string serial,
        string packageName,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(adbPath) || !File.Exists(adbPath) || string.IsNullOrWhiteSpace(serial))
            return (false, 0);

        var adbDir = Path.GetDirectoryName(adbPath);
        var pidofRes = await ManagedProcess.RunOneShotAsync(
            adbPath,
            $"-s {serial} shell pidof {packageName}",
            adbDir,
            4000,
            ct,
            attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);

        if (pidofRes.ExitCode == 0 && !string.IsNullOrWhiteSpace(pidofRes.StdOut))
        {
            foreach (var tok in pidofRes.StdOut.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (int.TryParse(tok, out int pid) && pid > 0)
                    return (true, pid);
            }
        }

        // Fallback for older Android 6 images without pidof
        var psRes = await ManagedProcess.RunOneShotAsync(
            adbPath,
            $"-s {serial} shell ps",
            adbDir,
            4000,
            ct,
            attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);

        if (psRes.ExitCode == 0 && !string.IsNullOrWhiteSpace(psRes.StdOut))
        {
            foreach (var rawLine in psRes.StdOut.Split('\n'))
            {
                var line = rawLine.Trim();
                if (!line.EndsWith(packageName, StringComparison.Ordinal)) continue;
                var cols = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (cols.Length >= 2 && int.TryParse(cols[1], out int pid) && pid > 0)
                    return (true, pid);
            }
        }

        return (false, 0);
    }

    public async Task<string?> ReadInstalledApkLanguageAsync(
        string adbPath,
        string serial,
        string packageName,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath) || string.IsNullOrWhiteSpace(serial)) return null;
        var adbDir = Path.GetDirectoryName(adbPath);
        var remoteFile = $"/sdcard/Android/data/{packageName}/files/ao_apk_lang.txt";
        var res = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} shell cat \"{remoteFile}\"", adbDir, 5000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        if (res.ExitCode != 0 || string.IsNullOrWhiteSpace(res.StdOut)) return null;
        var v = res.StdOut.Trim().ToLowerInvariant();
        return v is "jp" or "en" ? v : null;
    }

    public async Task WriteInstalledApkLanguageAsync(
        string adbPath,
        string serial,
        string packageName,
        string gameLang,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath) || string.IsNullOrWhiteSpace(serial)) return;
        var adbDir = Path.GetDirectoryName(adbPath);
        var extDir = $"/sdcard/Android/data/{packageName}/files";
        var remoteFile = $"{extDir}/ao_apk_lang.txt";
        var norm = string.Equals(gameLang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "jp";
        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmp, norm + "\n", Encoding.ASCII);
            await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} shell mkdir -p \"{extDir}\"", adbDir, 5000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
            await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} push \"{tmp}\" \"{remoteFile}\"", adbDir, 5000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[UniversalEmulatorService] " + ex.Message); }
        finally
        {
            try { File.Delete(tmp); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[UniversalEmulatorService] " + ex.Message); }
        }
    }

    /// <summary>
    /// Drops a zero-root .reset_prefs marker into app external files dir so Patched APK wipes
    /// PlayerPrefs on next launch while keeping 100% of downloaded Caches/.
    /// </summary>
    public async Task<(bool Ok, string Message)> ClearClientPrefsNoRootAsync(
        string adbPath,
        string serial,
        string packageName,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath) || string.IsNullOrWhiteSpace(serial))
            return (false, "No device selected or adb.exe not found.");

        var adbDir = Path.GetDirectoryName(adbPath);
        await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} shell am force-stop {packageName}", adbDir, 8000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);

        var extDir = $"/sdcard/Android/data/{packageName}/files";
        var markerPath = $"{extDir}/{ResetPrefsMarkerName}";
        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmp, "reset\n", Encoding.ASCII);
            await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} shell mkdir -p \"{extDir}\"", adbDir, 8000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
            var push = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} push \"{tmp}\" \"{markerPath}\"", adbDir, 8000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
            if (push.ExitCode != 0)
                return (false, $"Failed writing {ResetPrefsMarkerName} marker: {push.StdOut} {push.StdErr}".Trim());
            return (true, $"Placed no-root PlayerPrefs reset marker ({markerPath}). Next game launch will switch account while keeping Caches intact.");
        }
        finally
        {
            try { File.Delete(tmp); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[UniversalEmulatorService] " + ex.Message); }
        }
    }

    public static List<string> GetLocalLanIpv4Addresses()
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ip = ua.Address.ToString();
                    if (!ip.StartsWith("169.254."))
                        list.Add(ip);
                }
            }
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[UniversalEmulatorService] " + ex.Message); }
        return list.Distinct().ToList();
    }
}
