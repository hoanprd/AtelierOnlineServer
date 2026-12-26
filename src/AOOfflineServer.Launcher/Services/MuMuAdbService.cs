using System.Text.Json;

namespace AOOfflineServer.Launcher.Services;

public sealed record MuMuInstanceInfo(
    int Index,
    string Name,
    bool IsStarted,
    string? AdbHostIp,
    int AdbPort)
{
    public string? Serial => !string.IsNullOrWhiteSpace(AdbHostIp) && AdbPort > 0
        ? $"{AdbHostIp}:{AdbPort}"
        : null;
}

/// <summary>
/// Handles MuMu Player 12 discovery/launch, ADB port forwarding, frida-server startup, and server /health checks.
/// </summary>
public sealed class MuMuAdbService
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };

    public async Task<IReadOnlyList<MuMuInstanceInfo>> QueryMuMuInstancesAsync(string muMuManagerPath, CancellationToken ct = default)
    {
        if (!File.Exists(muMuManagerPath))
        {
            return [];
        }

        var (code, stdout, _) = await ManagedProcess.RunOneShotAsync(
            muMuManagerPath,
            "info -v all",
            Path.GetDirectoryName(muMuManagerPath),
            timeoutMs: 10000,
            ct: ct).ConfigureAwait(false);

        if (code != 0 || string.IsNullOrWhiteSpace(stdout))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(stdout);
            var list = new List<MuMuInstanceInfo>();
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return list;
            }

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                var el = prop.Value;
                if (el.ValueKind != JsonValueKind.Object) continue;

                int idx = 0;
                if (el.TryGetProperty("index", out var idxEl))
                {
                    if (idxEl.ValueKind == JsonValueKind.Number) idxEl.TryGetInt32(out idx);
                    else if (idxEl.ValueKind == JsonValueKind.String) int.TryParse(idxEl.GetString(), out idx);
                }
                else
                {
                    int.TryParse(prop.Name, out idx);
                }

                var name = el.TryGetProperty("name", out var nameEl) ? nameEl.GetString() ?? $"VM {idx}" : $"VM {idx}";
                var started = el.TryGetProperty("is_android_started", out var stEl) && stEl.ValueKind == JsonValueKind.True;
                var hostIp = el.TryGetProperty("adb_host_ip", out var ipEl) ? ipEl.GetString() : null;
                var port = el.TryGetProperty("adb_port", out var pEl) && pEl.ValueKind == JsonValueKind.Number ? pEl.GetInt32() : 0;

                list.Add(new MuMuInstanceInfo(idx, name, started, hostIp, port));
            }

            return list.OrderBy(x => x.Index).ToList();
        }
        catch
        {
            return [];
        }
    }

    public async Task<(bool Ok, string Message)> LaunchMuMuAsync(string muMuManagerPath, int vmIndex, CancellationToken ct = default)
    {
        if (!File.Exists(muMuManagerPath))
        {
            return (false, $"Không tìm thấy MuMuManager.exe tại: {muMuManagerPath}");
        }

        var (code, stdout, stderr) = await ManagedProcess.RunOneShotAsync(
            muMuManagerPath,
            $"control -v {vmIndex} launch",
            Path.GetDirectoryName(muMuManagerPath),
            timeoutMs: 15000,
            ct: ct).ConfigureAwait(false);

        var msg = string.Join(" | ", new[] { stdout, stderr }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return (code == 0, string.IsNullOrWhiteSpace(msg) ? $"MuMu control exit={code}" : msg);
    }

    public async Task<(bool Ok, string Detail)> PrepareBridgeAsync(
        string adbPath,
        string serial,
        int serverPort,
        int fridaPort,
        Action<string> log,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath))
        {
            return (false, $"Không tìm thấy adb.exe tại: {adbPath}");
        }

        var adbDir = Path.GetDirectoryName(adbPath);

        // 1. Connect ADB
        log($"[ADB] connect {serial}");
        var conn = await ManagedProcess.RunOneShotAsync(adbPath, $"connect {serial}", adbDir, 10000, ct).ConfigureAwait(false);
        LogCommandResult("connect", conn, log);

        // Verify device online
        var state = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} get-state", adbDir, 8000, ct).ConfigureAwait(false);
        if (state.ExitCode != 0 || !state.StdOut.Contains("device", StringComparison.OrdinalIgnoreCase))
        {
            var err = string.IsNullOrWhiteSpace(state.StdErr) ? state.StdOut : state.StdErr;
            return (false, $"MuMu ({serial}) chưa sẵn sàng: {err}");
        }

        // 2. Reverse server port (MuMu -> PC Private Server)
        log($"[ADB] reverse tcp:{serverPort} tcp:{serverPort}");
        var rev = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} reverse tcp:{serverPort} tcp:{serverPort}", adbDir, 8000, ct).ConfigureAwait(false);
        LogCommandResult("reverse", rev, log);
        if (rev.ExitCode != 0)
        {
            return (false, $"adb reverse thất bại: {rev.StdErr}");
        }

        // 3. Forward Frida port (PC -> MuMu frida-server)
        log($"[ADB] forward tcp:{fridaPort} tcp:{fridaPort}");
        var fwd = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} forward tcp:{fridaPort} tcp:{fridaPort}", adbDir, 8000, ct).ConfigureAwait(false);
        LogCommandResult("forward", fwd, log);
        if (fwd.ExitCode != 0)
        {
            return (false, $"adb forward thất bại: {fwd.StdErr}");
        }

        // 4. Start frida-server inside MuMu if not already running
        log("[ADB] Kiểm tra / khởi chạy frida-server trong MuMu...");
        var startCmd = $"-s {serial} shell \"su -c 'pidof frida-server || nohup /data/local/tmp/frida-server -D >/dev/null 2>&1 &'\"";
        var startRes = await ManagedProcess.RunOneShotAsync(adbPath, startCmd, adbDir, 8000, ct).ConfigureAwait(false);
        LogCommandResult("frida-server", startRes, log);

        // 5. Verify frida-server PID
        var pidRes = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} shell \"su -c 'pidof frida-server'\"", adbDir, 6000, ct).ConfigureAwait(false);
        var pid = pidRes.StdOut.Trim();
        if (pidRes.ExitCode != 0 || string.IsNullOrWhiteSpace(pid))
        {
            return (false, "frida-server chưa chạy được (hãy kiểm tra Root trong MuMu Settings -> Other và file /data/local/tmp/frida-server).");
        }

        return (true, $"ADB OK ({serial}) | reverse:{serverPort} | forward:{fridaPort} | frida PID={pid}");
    }

    public async Task<(bool AdbOnline, string? FridaPid)> ProbeBridgeStatusAsync(
        string adbPath,
        string serial,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath))
        {
            return (false, null);
        }

        var adbDir = Path.GetDirectoryName(adbPath);
        var state = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} get-state", adbDir, 4000, ct).ConfigureAwait(false);
        if (state.ExitCode != 0 || !state.StdOut.Contains("device", StringComparison.OrdinalIgnoreCase))
        {
            return (false, null);
        }

        var pidRes = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} shell \"su -c 'pidof frida-server'\"", adbDir, 4000, ct).ConfigureAwait(false);
        var pid = pidRes.ExitCode == 0 && !string.IsNullOrWhiteSpace(pidRes.StdOut) ? pidRes.StdOut.Trim() : null;
        return (true, pid);
    }

    public async Task<(bool Ok, string Message)> ForceStopGameAsync(
        string adbPath,
        string serial,
        string packageName,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath))
        {
            return (false, $"Không tìm thấy adb.exe: {adbPath}");
        }

        var adbDir = Path.GetDirectoryName(adbPath);
        var res = await ManagedProcess.RunOneShotAsync(
            adbPath,
            $"-s {serial} shell am force-stop {packageName}",
            adbDir,
            8000,
            ct).ConfigureAwait(false);

        return (res.ExitCode == 0, res.ExitCode == 0 ? $"Đã force-stop {packageName}" : $"{res.StdOut} {res.StdErr}".Trim());
    }

    /// <summary>
    /// Force-stops the APK and deletes only Unity's PlayerPrefs XML (clears FIRST_GEN_CHOOSED, USERID, UUID)
    /// without touching /sdcard/Android/data/&lt;pkg&gt;/files/Caches.
    /// </summary>
    public async Task<(bool Ok, string Message)> ClearClientPlayerPrefsAsync(
        string adbPath,
        string serial,
        string packageName,
        CancellationToken ct = default)
    {
        if (!File.Exists(adbPath))
        {
            return (false, $"Không tìm thấy adb.exe: {adbPath}");
        }

        if (string.IsNullOrWhiteSpace(serial) || string.IsNullOrWhiteSpace(packageName))
        {
            return (false, "Thiếu ADB Serial hoặc PackageName.");
        }

        var adbDir = Path.GetDirectoryName(adbPath);
        await ManagedProcess.RunOneShotAsync(adbPath, $"connect {serial}", adbDir, 8000, ct).ConfigureAwait(false);

        var state = await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} get-state", adbDir, 6000, ct).ConfigureAwait(false);
        if (state.ExitCode != 0 || !state.StdOut.Contains("device", StringComparison.OrdinalIgnoreCase))
        {
            var err = string.IsNullOrWhiteSpace(state.StdErr) ? state.StdOut : state.StdErr;
            return (false, $"MuMu ({serial}) chưa kết nối ADB: {err}");
        }

        await ManagedProcess.RunOneShotAsync(adbPath, $"-s {serial} shell am force-stop {packageName}", adbDir, 8000, ct).ConfigureAwait(false);

        var prefsPath = $"/data/data/{packageName}/shared_prefs/{packageName}.v2.playerprefs.xml";
        var rm = await ManagedProcess.RunOneShotAsync(
            adbPath,
            $"-s {serial} shell \"su -c 'rm -f {prefsPath}'\"",
            adbDir,
            8000,
            ct).ConfigureAwait(false);

        if (rm.ExitCode != 0)
        {
            return (false, $"Không xóa được PlayerPrefs ({prefsPath}): {rm.StdOut} {rm.StdErr}".Trim());
        }

        var verify = await ManagedProcess.RunOneShotAsync(
            adbPath,
            $"-s {serial} shell \"su -c 'test -f {prefsPath} && echo EXISTS || echo REMOVED'\"",
            adbDir,
            6000,
            ct).ConfigureAwait(false);

        if (!verify.StdOut.Contains("REMOVED", StringComparison.OrdinalIgnoreCase))
        {
            return (false, $"Xóa PlayerPrefs chưa xác nhận được ({verify.StdOut} {verify.StdErr}).");
        }

        return (true, $"Đã xóa {packageName}.v2.playerprefs.xml (reset FIRST_GEN_CHOOSED & USERID/UUID, giữ nguyên Caches).");
    }

    public async Task<(bool Ok, string Detail)> CheckServerHealthAsync(int port, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"http://127.0.0.1:{port}/health", ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return (resp.IsSuccessStatusCode, body);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Ok, string Detail)> ReloadServerConfigAsync(int port, CancellationToken ct = default)
    {
        try
        {
            using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
            using var resp = await _http.PostAsync($"http://127.0.0.1:{port}/admin/reload-config", content, ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return (resp.IsSuccessStatusCode, body);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static void LogCommandResult(string tag, (int ExitCode, string StdOut, string StdErr) res, Action<string> log)
    {
        if (!string.IsNullOrWhiteSpace(res.StdOut))
        {
            log($"[{tag}] {res.StdOut}");
        }
        if (!string.IsNullOrWhiteSpace(res.StdErr))
        {
            log($"[{tag} ERR] {res.StdErr}");
        }
    }
}
