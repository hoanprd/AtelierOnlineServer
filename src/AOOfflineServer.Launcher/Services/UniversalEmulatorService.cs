using System.Diagnostics;
using AOOfflineServer.Core.Adb;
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
    bool ApkInstalled,
    string DeviceIdentity = "")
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

    private static readonly int[] PrimaryLocalPorts =
    [
        16384, 16416, 16448, 16480,
        5555,
        62001,
        21503,
        58526
    ];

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
        CancellationToken ct = default,
        string? protectedSerial = null)
    {
        if (!File.Exists(adbPath))
        {
            log?.Invoke($"[ADB ERR] adb.exe not found at: {adbPath}");
            return [];
        }

        var adbDir = Path.GetDirectoryName(adbPath);
        await ManagedProcess.RunOneShotAsync(adbPath, "start-server", adbDir, 10000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);

        // Collect candidate localhost ports from known emulators + BlueStacks config + MuMuManager
        var blueStacksPorts = new HashSet<int>(ReadBlueStacksAdbPorts());
        var candidatePorts = new HashSet<int>(KnownLocalPorts);
        foreach (var p in blueStacksPorts)
            candidatePorts.Add(p);

        var mumuReportedPorts = new HashSet<int>();
        var mumuCanonicalSerials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(muMuManagerPath) && File.Exists(muMuManagerPath))
        {
            var mumu = new MuMuAdbService();
            var vms = await mumu.QueryMuMuInstancesAsync(muMuManagerPath, ct).ConfigureAwait(false);
            foreach (var vm in vms.Where(v => v.IsStarted && v.AdbPort > 0))
            {
                candidatePorts.Add(vm.AdbPort);
                mumuReportedPorts.Add(vm.AdbPort);
                mumuCanonicalSerials.Add($"127.0.0.1:{vm.AdbPort}");
                if (!string.IsNullOrWhiteSpace(vm.AdbHostIp))
                    mumuCanonicalSerials.Add($"{vm.AdbHostIp}:{vm.AdbPort}");
            }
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

        // Inspect all online transports in parallel, then deduplicate VM aliases by kernel boot_id/android_id/ro.serialno
        var distinctSerials = onlineSerials.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var inspected = await Task.WhenAll(distinctSerials.Select(s => InspectDeviceAsync(adbPath, s, packageName, ct))).ConfigureAwait(false);
        var rawDevices = inspected.Where(d => d is not null).Cast<EmulatorDeviceInfo>().ToList();

        var (unique, discarded) = DeduplicateDevicesCore(rawDevices, mumuReportedPorts, mumuCanonicalSerials, blueStacksPorts, protectedSerial);
        foreach (var alias in discarded)
        {
            if (!string.IsNullOrWhiteSpace(protectedSerial) && string.Equals(alias, protectedSerial.Trim(), StringComparison.OrdinalIgnoreCase))
                continue;
            var aliasIdentity = rawDevices.FirstOrDefault(r => string.Equals(r.Serial, alias, StringComparison.OrdinalIgnoreCase))?.DeviceIdentity;
            var winner = unique.FirstOrDefault(u => string.Equals(u.DeviceIdentity, aliasIdentity, StringComparison.OrdinalIgnoreCase));
            if (alias.StartsWith("127.0.0.1:", StringComparison.OrdinalIgnoreCase)
                || alias.StartsWith("localhost:", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await ManagedProcess.RunOneShotAsync(adbPath, $"disconnect {alias}", adbDir, 2500, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
                    log?.Invoke($"[ADB] Deduplicated VM alias {alias} -> kept {winner?.Serial ?? "?"}");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[UniversalEmulatorService] disconnect alias: " + ex.Message);
                }
            }
            else
            {
                log?.Invoke($"[ADB] Deduplicated VM alias {alias} -> kept {winner?.Serial ?? "?"} (non-loopback transport kept connected)");
            }
        }

        return unique;
    }

    public static (List<EmulatorDeviceInfo> Unique, List<string> DiscardedSerials) DeduplicateDevices(
        IEnumerable<EmulatorDeviceInfo> raw,
        IReadOnlySet<int>? preferredPorts = null,
        string? protectedSerial = null) =>
        DeduplicateDevicesCore(raw, preferredPorts, preferredSerials: null, blueStacksPorts: null, protectedSerial: protectedSerial);

    private static (List<EmulatorDeviceInfo> Unique, List<string> DiscardedSerials) DeduplicateDevicesCore(
        IEnumerable<EmulatorDeviceInfo> raw,
        IReadOnlySet<int>? preferredPorts,
        IReadOnlySet<string>? preferredSerials,
        IReadOnlySet<int>? blueStacksPorts,
        string? protectedSerial = null)
    {
        var list = raw.Where(d => d is not null && !string.IsNullOrWhiteSpace(d.Serial)).ToList();
        if (list.Count == 0) return ([], []);
        var trimmedProtected = string.IsNullOrWhiteSpace(protectedSerial) ? null : protectedSerial.Trim();

        (int Priority, int Port, string Serial) Rank(EmulatorDeviceInfo d)
        {
            var s = d.Serial.Trim();
            var port = ParseEndpointPort(s);
            var isLoopback = s.StartsWith("127.0.0.1:", StringComparison.OrdinalIgnoreCase)
                || s.StartsWith("localhost:", StringComparison.OrdinalIgnoreCase);

            int priority;
            if (trimmedProtected is not null && string.Equals(s, trimmedProtected, StringComparison.OrdinalIgnoreCase))
            {
                priority = 0; // Active game serial always wins its VM group and is never disconnected
            }
            else if ((preferredSerials is not null && preferredSerials.Contains(s))
                || (isLoopback && port > 0 && preferredPorts is not null && preferredPorts.Contains(port)))
            {
                priority = 1; // MuMuManager reported running
            }
            else if (s.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase))
            {
                priority = 7; // Virtual emulator-* transport
            }
            else if (isLoopback)
            {
                if (port == 7555)
                    priority = 6; // Legacy MuMu bridge
                else if (port > 0 && (PrimaryLocalPorts.Contains(port) || (blueStacksPorts is not null && blueStacksPorts.Contains(port))))
                    priority = 4; // Primary emulator localhost port
                else
                    priority = 5; // Other localhost port
            }
            else if (Regex.IsMatch(s, @"^\d+\.\d+\.\d+\.\d+:\d+$"))
            {
                priority = 3; // LAN Wi-Fi device
            }
            else
            {
                priority = 2; // Physical USB serial
            }

            return (priority, port > 0 ? port : int.MaxValue, s);
        }

        var unique = new List<EmulatorDeviceInfo>();
        var discarded = new List<string>();

        foreach (var grp in list.GroupBy(
            d => string.IsNullOrWhiteSpace(d.DeviceIdentity) ? $"serial:{d.Serial.Trim().ToLowerInvariant()}" : d.DeviceIdentity.Trim(),
            StringComparer.OrdinalIgnoreCase))
        {
            var ordered = grp
                .Select(d => (Device: d, Key: Rank(d)))
                .OrderBy(x => x.Key.Priority)
                .ThenBy(x => x.Key.Port)
                .ThenBy(x => x.Key.Serial, StringComparer.OrdinalIgnoreCase)
                .ToList();

            unique.Add(ordered[0].Device);
            for (var i = 1; i < ordered.Count; i++)
            {
                discarded.Add(ordered[i].Device.Serial);
            }
        }

        unique = unique
            .Select(d => (Device: d, Key: Rank(d)))
            .OrderBy(x => x.Key.Priority)
            .ThenBy(x => x.Key.Port)
            .ThenBy(x => x.Key.Serial, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Device)
            .ToList();

        return (unique, discarded);
    }

    private static int ParseEndpointPort(string serial)
    {
        var colon = serial.LastIndexOf(':');
        if (colon > 0 && colon + 1 < serial.Length && int.TryParse(serial[(colon + 1)..], out var p) && p > 0)
            return p;
        if (serial.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(serial["emulator-".Length..], out var emuPort) && emuPort > 0)
            return emuPort;
        return -1;
    }

    public static string ComputeDeviceIdentity(string serial, string bootId, string androidId, string roSerialNo)
    {
        static bool IsUsable(string val, bool rejectDummyHex)
        {
            if (string.IsNullOrWhiteSpace(val)) return false;
            var trimmed = val.Trim();
            if (trimmed.Length < 4 || trimmed.Any(char.IsWhiteSpace)) return false;
            var low = trimmed.ToLowerInvariant();
            if (low is "null" or "unknown" or "none" or "emulator" or "localhost" or "error") return false;
            if (low.StartsWith("error", StringComparison.Ordinal)) return false;
            if (rejectDummyHex && (low is "0123456789abcdef" or "0000000000000000" or "1234567890abcdef" || low.All(c => c == '0')))
                return false;
            return true;
        }

        if (IsUsable(bootId, rejectDummyHex: false))
            return "boot:" + bootId.Trim().ToLowerInvariant();
        if (IsUsable(androidId, rejectDummyHex: true))
            return "aid:" + androidId.Trim().ToLowerInvariant();
        if (IsUsable(roSerialNo, rejectDummyHex: true))
            return "ro:" + roSerialNo.Trim().ToLowerInvariant();
        return "serial:" + serial.Trim().ToLowerInvariant();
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

        var cmd = $"-s {serial} shell \"getprop ro.product.model; echo __SEP__; getprop ro.product.manufacturer; echo __SEP__; getprop ro.build.version.release; echo __SEP__; getprop ro.build.version.sdk; echo __SEP__; getprop ro.product.cpu.abilist; echo __SEP__; pm path {packageName}; echo __SEP__; cat /proc/sys/kernel/random/boot_id 2>/dev/null; echo __SEP__; settings get secure android_id 2>/dev/null; echo __SEP__; getprop ro.serialno 2>/dev/null\"";
        var res = await ManagedProcess.RunOneShotAsync(adbPath, cmd, adbDir, 6000, ct, attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);
        var segs = res.StdOut.Split("__SEP__");
        string GetSeg(int i) => i < segs.Length ? segs[i].Trim() : string.Empty;

        var model = GetSeg(0);
        var mfg = GetSeg(1);
        var ver = GetSeg(2);
        int.TryParse(GetSeg(3), out var api);
        var abis = GetSeg(4);
        var pmPath = GetSeg(5);
        var bootId = GetSeg(6);
        var androidId = GetSeg(7);
        var roSerialNo = GetSeg(8);

        bool supportsArm = abis.Contains("arm64-v8a", StringComparison.OrdinalIgnoreCase)
            || abis.Contains("armeabi-v7a", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(abis); // Don't falsely warn if prop unavailable
        bool installed = pmPath.Contains("package:", StringComparison.OrdinalIgnoreCase);

        var guess = GuessEmulatorName(serial, model, mfg);
        var identity = ComputeDeviceIdentity(serial, bootId, androidId, roSerialNo);
        return new EmulatorDeviceInfo(serial, guess, model, ver, api, abis, supportsArm, installed, identity);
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
            File.WriteAllText(tmp, originUrl.Trim().TrimEnd('/') + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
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

    public static bool HasLiveActivityInDumpsys(string dumpsysOutput, string packageName) =>
        AdbActivityParser.HasLiveActivityInDumpsys(dumpsysOutput, packageName);

    public async Task<(bool Running, int Pid)> IsGameRunningAsync(
        string adbPath,
        string serial,
        string packageName,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(adbPath) || !File.Exists(adbPath) || string.IsNullOrWhiteSpace(serial))
            return (false, 0);

        var adbDir = Path.GetDirectoryName(adbPath);
        int foundPid = 0;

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
                {
                    foundPid = pid;
                    break;
                }
            }
        }

        // Fallback for older Android 6 images without pidof
        if (foundPid <= 0)
        {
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
                    {
                        foundPid = pid;
                        break;
                    }
                }
            }
        }

        if (foundPid <= 0)
            return (false, 0);

        // Distinguish live foreground/Recents Activity from headless BOOT_COMPLETED / cch-empty zombie processes
        var dumpRes = await ManagedProcess.RunOneShotAsync(
            adbPath,
            $"-s {serial} shell dumpsys activity activities",
            adbDir,
            4000,
            ct,
            attachToJob: IsBundledAdb(adbPath)).ConfigureAwait(false);

        if (dumpRes.ExitCode == 0 && AdbActivityParser.LooksLikeValidActivitiesDump(dumpRes.StdOut))
        {
            return AdbActivityParser.HasLiveActivityInDumpsys(dumpRes.StdOut, packageName)
                ? (true, foundPid)
                : (false, 0);
        }

        return (true, foundPid);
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
