using System.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.Models;
using AOOfflineServer.Launcher.Services;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher;

public sealed partial class MainForm
{
    #region Hero PLAY / Server / Bundle Actions

    private async Task OnPlayHeroClickedAsync()
    {
        // If game is actively running, Hero button stops the game cleanly!
        if (!string.IsNullOrWhiteSpace(_activeGameSerial))
        {
            await RunExclusiveAsync(ForceStopGameAsync);
            return;
        }

        // If Release bundles are missing, Hero CTA guides user straight to importing AO_BundlePack.zip!
        if (_isReleaseMode && !_hero.State.BundlesReady)
        {
            await RunExclusiveAsync(() => ImportBundlePackInteractiveAsync(_bundleSvc.FindNearbyPacks(_appRoot).FirstOrDefault()), "Importing...");
            return;
        }

        // Otherwise launch game (starting server automatically if not yet started, while Server button remains independently controllable per A2!)
        await RunExclusiveAsync(async () =>
        {
            SaveLauncherSettingsFromUi();
            if (_accounts.Count == 0 || _activeAccountId <= 0)
            {
                if (!await EnsureAtLeastOneAccountAsync(isMandatory: false)) return;
            }

            int serverPort = (int)_numServerPort.Value;
            bool legacyFrida = !_isReleaseMode && string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase);

            if (legacyFrida)
            {
                int fridaPort = _numFridaPort is not null ? (int)_numFridaPort.Value : 27042;
                if (!await SetupFridaBridgeCoreAsync(serverPort, fridaPort)) return;
                if (_serverProcess?.IsRunning != true && !await StartServerCoreAsync(serverPort)) return;
                await StartFridaHookCoreAsync(attach: false, fridaPort);
                return;
            }

            // Await any in-flight startup scan cleanly so pressing PLAY right after launch works in 1 click!
            if (_activeScanTask is { IsCompleted: false } pendingScan)
            {
                _hero.State.BusyLabel = "Scanning...";
                _hero.Invalidate();
                await pendingScan;
                _hero.State.BusyLabel = "Launching...";
                _hero.Invalidate();
            }

            if (_devices.Count == 0)
            {
                _hero.State.BusyLabel = "Scanning...";
                _hero.Invalidate();
                await RunBackgroundScanAsync();
                _hero.State.BusyLabel = "Launching...";
                _hero.Invalidate();
            }

            var serial = _txtAdbSerial.Text.Trim();
            if (string.IsNullOrWhiteSpace(serial))
            {
                MessageBox.Show(
                    this,
                    Loc.T("LNC_NO_EMU_MSG", "No Android emulator or device found!\n\nStart your emulator (MuMu / LDPlayer / BlueStacks / Nox / MEmu / AVD), enable ADB Debugging, then click 'Scan' in Settings."),
                    Loc.T("LNC_NO_EMU_TITLE", "No Emulator Connected"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            var adb = _settings.ResolveAdbExePath(_appRoot);
            var devInfo = await _emu.InspectDeviceAsync(adb, serial, _settings.PackageName);
            if (devInfo is null)
            {
                AppendLauncherLog($"[Play ERR] Device {serial} is offline via ADB.", AtelierPalette.CrimsonBright);
                return;
            }
            if (!devInfo.SupportsArm)
                AppendLauncherLog($"[WARN] {devInfo.DisplayName} lacks ARM ABI ({devInfo.AbiList})!", Color.Gold);

            var targetGameLang = Loc.GameLanguage;
            if (!devInfo.ApkInstalled)
            {
                var apkPath = _settings.GetBundledApkPath(_appRoot, targetGameLang);
                if (File.Exists(apkPath))
                {
                    var ask = MessageBox.Show(
                        this,
                        Loc.F("LNC_APK_ASK_INSTALL", "Device {0} (Android {1}) does not have the game installed.\nInstall {2} automatically now?", devInfo.EmulatorGuess, devInfo.AndroidVersion, Path.GetFileName(apkPath)),
                        Loc.T("LNC_LANG_APK_SYNC_TITLE", "Install Client APK"),
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (ask != DialogResult.Yes) return;
                    if (!await InstallApkCoreAsync(adb, serial, apkPath, targetGameLang)) return;
                }
            }
            else
            {
                var installedLang = await _emu.ReadInstalledApkLanguageAsync(adb, serial, _settings.PackageName);
                var targetApk = _settings.GetBundledApkPath(_appRoot, targetGameLang);
                var expectedName = targetGameLang == "en" ? "AO_EN_v3.15.3_Offline.apk" : "AO_JP_v3.15.3_Offline.apk";
                bool needsSync = (!string.IsNullOrEmpty(installedLang)
                        && !string.Equals(installedLang, targetGameLang, StringComparison.OrdinalIgnoreCase))
                    || string.Equals(_settings.PendingApkLangSync, targetGameLang, StringComparison.OrdinalIgnoreCase);
                if (needsSync
                    && File.Exists(targetApk)
                    && string.Equals(Path.GetFileName(targetApk), expectedName, StringComparison.OrdinalIgnoreCase))
                {
                    AppendLauncherLog($"[APK] Syncing APK lang {(string.IsNullOrEmpty(installedLang) ? "unknown" : installedLang)} -> {targetGameLang}...", Color.LightSkyBlue);
                    await _emu.ForceStopGameAsync(adb, serial, _settings.PackageName);
                    if (!await InstallApkCoreAsync(adb, serial, targetApk, targetGameLang)) return;
                    _settings.PendingApkLangSync = string.Empty;
                    _settings.Save(_appRoot);
                }
            }

            if (_serverProcess?.IsRunning != true && !await StartServerCoreAsync(serverPort)) return;

            var guard = await EnsureSingleEmulatorGameGuardAsync(adb, serial);
            if (!guard.Allowed)
            {
                MessageBox.Show(this, guard.BlockReason, Loc.T("LNC_GUARD_ACTIVE_TITLE", "Game Already Running"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                UpdateUiState();
                return;
            }

            var rev = await _emu.SetupReverseTunnelAsync(adb, serial, serverPort, msg => AppendLauncherLog(msg, AtelierPalette.Mist));
            if (!rev.Ok)
            {
                AppendLauncherLog($"[ADB ERR] {rev.Message}", AtelierPalette.CrimsonBright);
                return;
            }
            _bridgeReady = true;
            _bridgeInfo = $"{devInfo.EmulatorGuess} ({serial})";

            var launch = await _emu.LaunchGameAsync(adb, serial, _settings.PackageName);
            if (launch.Ok)
            {
                _activeGameSerial = serial;
                _gameLaunchedUtc = DateTime.UtcNow;
                AppendLauncherLog($"[Game] {launch.Message}", AtelierPalette.EmeraldBright);
            }
            else
            {
                AppendLauncherLog($"[Game ERR] {launch.Message}", AtelierPalette.CrimsonBright);
            }
            UpdateUiState();
        }, "Launching...");
    }

    private async Task StopAllProcessesAsync(bool stopGameOnAdb, bool stopBundledAdb = false)
    {
        await StopFridaCoreAsync();
        var adb = _settings.ResolveAdbExePath(_appRoot);
        var serial = _txtAdbSerial.Text.Trim();
        if (stopGameOnAdb && File.Exists(adb))
        {
            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(serial)) targets.Add(serial);
            if (!string.IsNullOrWhiteSpace(_activeGameSerial)) targets.Add(_activeGameSerial);
            foreach (var s in targets)
            {
                var fs = await _emu.ForceStopGameAsync(adb, s, _settings.PackageName);
                if (fs.Ok) AppendLauncherLog($"[ADB] {fs.Message} ({s})", AtelierPalette.Mist);
            }
        }
        _activeGameSerial = null;
        await StopServerCoreAsync();
        if (stopBundledAdb)
        {
            await _emu.StopBundledAdbDaemonAsync(_appRoot, adb, msg => AppendLauncherLog(msg, AtelierPalette.Mist));
        }
    }

    private async Task ImportBundlePackInteractiveAsync(string? suggestedPath)
    {
        string? packPath = suggestedPath;
        if (string.IsNullOrWhiteSpace(packPath) || !File.Exists(packPath))
        {
            using var dlg = new OpenFileDialog
            {
                Title = Loc.T("LNC_BUNDLE_DLG_TITLE", "Select AO_BundlePack.zip (or .zip.001 part)"),
                Filter = "AO Bundle Pack (*.zip;*.zip.001)|*.zip;*.zip.001|All files (*.*)|*.*",
                InitialDirectory = _appRoot
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            packPath = dlg.FileName;
        }

        if (_serverProcess?.IsRunning == true)
            await StopServerCoreAsync();

        _prgBundle.Value = 0;
        _prgBundle.Visible = true;
        _hero.State.ShowProgress = true;
        _hero.State.ProgressPercent = 0;
        AppendLauncherLog($"[Bundle] Importing: {packPath}", Color.LightSkyBlue);

        var progress = new Progress<BundleImportProgress>(p =>
        {
            SafeUi(() =>
            {
                int pct = p.TotalFiles > 0 ? Math.Clamp((int)(p.FilesDone * 100L / p.TotalFiles), 0, 100) : 0;
                _prgBundle.Value = pct;
                _hero.State.ProgressPercent = pct;
                _hero.State.StatusText = $"Importing bundles: {p.FilesDone:N0}/{p.TotalFiles:N0} ({pct}%)";
                _lblBundleSummary.Text = $"Importing: {p.FilesDone:N0}/{p.TotalFiles:N0} files ({pct}%)";
                _lblBundleSummary.ForeColor = Color.LightSkyBlue;
                _hero.Invalidate();
            });
        });

        try
        {
            var res = await _bundleSvc.ImportBundlePackAsync(packPath, _appRoot, progress);
            AppendLauncherLog($"[Bundle OK] Imported {res.FilesDone:N0} files ({res.BytesDone / (1024.0 * 1024.0):F1} MB).", AtelierPalette.EmeraldBright);
        }
        finally
        {
            _prgBundle.Visible = false;
            _hero.State.ShowProgress = false;
            await RefreshBundleStatusAsync();
        }
    }

    private async Task<bool> StartServerCoreAsync(int serverPort)
    {
        if (_serverProcess?.IsRunning == true) return true;

        var exePath = _settings.GetServerExePath(_appRoot);
        if (!File.Exists(exePath))
        {
            if (_isReleaseMode)
            {
                AppendLauncherLog($"[Server ERR] Missing {exePath}", AtelierPalette.CrimsonBright);
                return false;
            }
            if (!await BuildServerProjectAsync()) return false;
        }

        foreach (var procName in new[] { "AOOfflineServer", "AOPrivateServer" })
        {
            foreach (var existing in Process.GetProcessesByName(procName))
            {
                try { existing.Kill(entireProcessTree: true); existing.WaitForExit(3000); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[MainForm] " + ex.Message); }
                finally { existing.Dispose(); }
            }
        }

        var workDir = _settings.GetServerWorkDir(_appRoot);
        AppendLauncherLog($"[Server] Starting {exePath}...", Color.LightSkyBlue);
        _runningServerPort = serverPort;
        _serverProcess = ManagedProcess.Start(
            "AOOfflineServer",
            exePath,
            string.Empty,
            workDir,
            extraEnvironment: new Dictionary<string, string>
            {
                ["DOTNET_ENVIRONMENT"] = _isReleaseMode ? "Production" : "Development",
                ["AOServer__ListenHost"] = _settings.EnableLanBind ? "0.0.0.0" : "127.0.0.1",
                ["AOServer__Language"] = Loc.GameLanguage
            },
            onOutput: AppendServerLog,
            onExited: code => SafeUi(() =>
            {
                AppendLauncherLog($"[Server] Exited (code={code}).", code == 0 ? AtelierPalette.Mist : AtelierPalette.CrimsonBright);
                UpdateUiState();
            }));

        var deadline = DateTime.UtcNow.AddSeconds(25);
        while (DateTime.UtcNow < deadline)
        {
            if (_serverProcess is null || !_serverProcess.IsRunning)
            {
                AppendLauncherLog("[Server ERR] Server exited early. Check Logs -> Server.", AtelierPalette.CrimsonBright);
                return false;
            }
            var (ok, _) = await _mumuAdb.CheckServerHealthAsync(serverPort);
            if (ok)
            {
                AppendLauncherLog($"[Server] /health OK at http://127.0.0.1:{serverPort}/health", AtelierPalette.EmeraldBright);
                UpdateUiState();
                RefreshAccountsUi(silent: true);
                return true;
            }
            await Task.Delay(350);
        }
        AppendLauncherLog($"[Server ERR] Timeout waiting for /health on port {serverPort}.", AtelierPalette.CrimsonBright);
        return false;
    }

    private async Task StopServerCoreAsync()
    {
        if (_serverProcess is null) return;
        AppendLauncherLog("[Server] Stopping AOOfflineServer...", Color.Gold);
        var proc = _serverProcess;
        var port = _runningServerPort;
        _serverProcess = null;
        _runningServerPort = 0;

        if (proc.IsRunning && port > 0)
        {
            bool gracefulRequested = await _mumuAdb.RequestServerShutdownAsync(port);
            if (gracefulRequested)
            {
                bool exitedCleanly = await proc.WaitForExitAsync(2500);
                if (exitedCleanly)
                    AppendLauncherLog("[Server] Gracefully stopped (WAL checkpointed).", AtelierPalette.Mist);
            }
        }

        await proc.StopAsync();
        UpdateUiState();
    }

    private async Task<bool> BuildServerProjectAsync()
    {
        var csproj = _settings.GetServerProjectFile(_appRoot);
        var config = _settings.ServerBuildConfig;
        AppendLauncherLog($"[Build] dotnet build \"{csproj}\" -c {config}", Color.LightSkyBlue);
        var res = await ManagedProcess.RunOneShotAsync("dotnet", $"build \"{csproj}\" -c {config}", _appRoot, 120000);
        if (!string.IsNullOrWhiteSpace(res.StdOut))
            foreach (var line in res.StdOut.Split('\n')) AppendLauncherLog($"  {line.TrimEnd('\r')}", AtelierPalette.Mist);
        if (!string.IsNullOrWhiteSpace(res.StdErr))
            foreach (var line in res.StdErr.Split('\n')) AppendLauncherLog($"  [ERR] {line.TrimEnd('\r')}", AtelierPalette.CrimsonBright);
        return res.ExitCode == 0;
    }

    private async Task RebuildServerAsync()
    {
        if (_serverProcess?.IsRunning == true) await StopServerCoreAsync();
        if (await BuildServerProjectAsync())
            AppendLauncherLog("[Build] AOOfflineServer rebuilt successfully!", AtelierPalette.EmeraldBright);
    }

    private async Task CheckHealthAsync()
    {
        var (ok, detail) = await _mumuAdb.CheckServerHealthAsync((int)_numServerPort.Value);
        AppendLauncherLog(ok ? $"[/health OK] {detail}" : $"[/health FAIL] {detail}", ok ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
    }

    private async Task ReloadServerConfigActionAsync()
    {
        var (ok, detail) = await _mumuAdb.ReloadServerConfigAsync((int)_numServerPort.Value);
        AppendLauncherLog(ok ? $"[Reload CSV OK] {detail}" : $"[Reload CSV ERR] {detail}", ok ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
    }

    private async Task SyncMasterToClientAsync()
    {
        var scriptPath = _settings.GetSyncMasterScriptPath(_appRoot);
        if (!File.Exists(scriptPath)) { AppendLauncherLog($"[Sync ERR] Missing: {scriptPath}", AtelierPalette.CrimsonBright); return; }
        var port = (int)_numServerPort.Value;
        var args = _serverProcess?.IsRunning == true ? $"\"{scriptPath}\" --reload-url http://127.0.0.1:{port}/admin/reload-config" : $"\"{scriptPath}\"";
        var res = await ManagedProcess.RunOneShotAsync(_settings.PythonExe, args, _appRoot, 120000);
        AppendLauncherLog(res.ExitCode == 0 ? "[Sync Master] Complete!" : $"[Sync Master ERR] exit={res.ExitCode}", res.ExitCode == 0 ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
    }

    private async Task BuildLocalizationAsync()
    {
        var scriptPath = Path.Combine(_appRoot, "scripts", "build_localization.py");
        if (!File.Exists(scriptPath)) { AppendLauncherLog($"[Loc ERR] Missing: {scriptPath}", AtelierPalette.CrimsonBright); return; }
        AppendLauncherLog("[Loc] Running build_localization.py --compile --verify ...", Color.LightSkyBlue);
        var res = await ManagedProcess.RunOneShotAsync(_settings.PythonExe, $"\"{scriptPath}\" --compile --verify", _appRoot, 300000);
        AppendLauncherLog(res.ExitCode == 0 ? "[Loc OK] Localization compiled & verified!" : $"[Loc ERR] Exit code={res.ExitCode}", res.ExitCode == 0 ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
    }

    #endregion
    #region Universal Emulator & Legacy Frida

    private Task RunBackgroundScanAsync()
    {
        if (!_scanLock.Wait(0))
            return _activeScanTask ?? Task.CompletedTask;

        var task = ScanDevicesCoreAsync();
        _activeScanTask = task;
        return task;
    }

    private async Task ScanDevicesCoreAsync()
    {
        try
        {
            if (_closingCts.IsCancellationRequested || IsDisposed) return;
            var adb = _settings.ResolveAdbExePath(_appRoot);
            AppendLauncherLog($"[ADB] Scanning devices via {adb} ...", Color.LightSkyBlue);
            var found = await _emu.DiscoverDevicesAsync(
                adb,
                _settings.MuMuManagerPath,
                _settings.PackageName,
                m => AppendLauncherLog(m, AtelierPalette.Mist),
                _closingCts.Token,
                protectedSerial: _activeGameSerial);
            if (_closingCts.IsCancellationRequested || IsDisposed) return;
            _devices = found;

            _suppressSettingEvents = true;
            try
            {
                _cmbDevices.Items.Clear();
                foreach (var d in found) _cmbDevices.Items.Add(d.DisplayName);
                if (found.Count > 0)
                {
                    var prefIdx = found.FindIndex(d => string.Equals(d.Serial, _txtAdbSerial.Text.Trim(), StringComparison.OrdinalIgnoreCase));
                    int selIdx = prefIdx >= 0 ? prefIdx : 0;
                    _cmbDevices.SelectedIndex = selIdx;
                    _txtAdbSerial.Text = found[selIdx].Serial;
                    _bridgeReady = true;
                    _bridgeInfo = $"{found[selIdx].EmulatorGuess} ({found[selIdx].Serial})";
                    AppendLauncherLog($"[ADB] Found {found.Count} device(s): {found[selIdx].DisplayName}", AtelierPalette.EmeraldBright);
                }
                else
                {
                    _bridgeReady = false;
                    _bridgeInfo = "No emulator";
                    AppendLauncherLog("[ADB] No running emulator found (enable ADB Debugging).", Color.Gold);
                }
            }
            finally { _suppressSettingEvents = false; }

            _settings.AdbSerial = _txtAdbSerial.Text.Trim();
            _settings.Save(_appRoot);

            if (!string.IsNullOrWhiteSpace(_activeGameSerial))
            {
                var (stillRunning, _) = await _emu.IsGameRunningAsync(adb, _activeGameSerial, _settings.PackageName, _closingCts.Token);
                if (!stillRunning) _activeGameSerial = null;
            }
            if (!_closingCts.IsCancellationRequested && !IsDisposed)
                UpdateUiState();
        }
        catch (OperationCanceledException)
        {
            // Launcher is closing; abort scan cleanly.
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[ADB ERR] Scan failed: {ex.Message}", AtelierPalette.CrimsonBright);
        }
        finally
        {
            _scanLock.Release();
        }
    }

    private async Task<(bool Allowed, string? BlockReason)> EnsureSingleEmulatorGameGuardAsync(string adb, string targetSerial)
    {
        if (!string.IsNullOrWhiteSpace(_activeGameSerial))
        {
            var (running, pid) = await _emu.IsGameRunningAsync(adb, _activeGameSerial, _settings.PackageName);
            if (running)
            {
                return string.Equals(_activeGameSerial, targetSerial, StringComparison.OrdinalIgnoreCase)
                    ? (false, $"Game is already running on '{targetSerial}' (PID {pid}).")
                    : (false, $"Game is running on '{_activeGameSerial}' (PID {pid}). Stop it before switching to '{targetSerial}'.");
            }
            _activeGameSerial = null;
        }

        foreach (var dev in _devices)
        {
            if (string.Equals(dev.Serial, targetSerial, StringComparison.OrdinalIgnoreCase)) continue;
            var (otherRunning, otherPid) = await _emu.IsGameRunningAsync(adb, dev.Serial, _settings.PackageName);
            if (otherRunning)
            {
                _activeGameSerial = dev.Serial;
                return (false, $"Game is running on '{dev.Serial}' (PID {otherPid}). Only 1 emulator session is allowed at a time.");
            }
        }

        var (targetRunning, targetPid) = await _emu.IsGameRunningAsync(adb, targetSerial, _settings.PackageName);
        if (targetRunning)
        {
            _activeGameSerial = targetSerial;
            return (false, $"Game is already running on '{targetSerial}' (PID {targetPid}).");
        }
        return (true, null);
    }

    private async Task ConnectManualSerialAsync()
    {
        var serial = _txtAdbSerial.Text.Trim();
        if (string.IsNullOrWhiteSpace(serial)) return;
        var res = await _emu.ConnectManualSerialAsync(_settings.ResolveAdbExePath(_appRoot), serial);
        AppendLauncherLog($"[ADB] connect {serial}: {res.Message}", res.Ok ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
        if (res.Ok)
        {
            if (_activeScanTask is { IsCompleted: false } t) await t;
            await RunBackgroundScanAsync();
        }
    }

    private async Task InstallBundledApkAsync()
    {
        var serial = _txtAdbSerial.Text.Trim();
        if (string.IsNullOrWhiteSpace(serial)) { AppendLauncherLog("[APK ERR] No device selected.", AtelierPalette.CrimsonBright); return; }
        var gameLang = Loc.GameLanguage;
        var apkPath = _settings.GetBundledApkPath(_appRoot, gameLang);
        if (!File.Exists(apkPath))
        {
            using var dlg = new OpenFileDialog { Title = "Select Offline APK", Filter = "Android APK (*.apk)|*.apk" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            apkPath = dlg.FileName;
        }
        if (await InstallApkCoreAsync(_settings.ResolveAdbExePath(_appRoot), serial, apkPath, gameLang))
        {
            _settings.PendingApkLangSync = string.Empty;
            _settings.Save(_appRoot);
        }
        if (_activeScanTask is { IsCompleted: false } t) await t;
        await RunBackgroundScanAsync();
    }

    private async Task<bool> InstallApkCoreAsync(string adb, string serial, string apkPath, string? gameLang = null)
    {
        var res = await _emu.InstallApkAsync(adb, serial, apkPath, msg => AppendLauncherLog(msg, Color.LightSkyBlue));
        if (res.Ok)
        {
            AppendLauncherLog($"[APK OK] {res.Message}", AtelierPalette.EmeraldBright);
            var tagLang = gameLang ?? (Path.GetFileName(apkPath).Contains("_EN_", StringComparison.OrdinalIgnoreCase) ? "en" : "jp");
            await _emu.WriteInstalledApkLanguageAsync(adb, serial, _settings.PackageName, tagLang);
            return true;
        }
        if (res.SignatureConflict)
        {
            var ask = MessageBox.Show(this, "Signature conflict with an existing APK. Uninstall old APK and install Offline APK?", "APK Signature Conflict", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (ask == DialogResult.Yes)
            {
                await _emu.UninstallPackageAsync(adb, serial, _settings.PackageName);
                var retry = await _emu.InstallApkAsync(adb, serial, apkPath, msg => AppendLauncherLog(msg, Color.LightSkyBlue));
                if (retry.Ok)
                {
                    var tagLang = gameLang ?? (Path.GetFileName(apkPath).Contains("_EN_", StringComparison.OrdinalIgnoreCase) ? "en" : "jp");
                    await _emu.WriteInstalledApkLanguageAsync(adb, serial, _settings.PackageName, tagLang);
                }
                return retry.Ok;
            }
        }
        AppendLauncherLog($"[APK ERR] {res.Message}", AtelierPalette.CrimsonBright);
        return false;
    }

    private async Task ForceStopGameAsync()
    {
        await StopFridaCoreAsync();
        var adb = _settings.ResolveAdbExePath(_appRoot);
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(_txtAdbSerial.Text)) targets.Add(_txtAdbSerial.Text.Trim());
        if (!string.IsNullOrWhiteSpace(_activeGameSerial)) targets.Add(_activeGameSerial);
        foreach (var s in targets)
        {
            var res = await _emu.ForceStopGameAsync(adb, s, _settings.PackageName);
            AppendLauncherLog($"[ADB] {res.Message} ({s})", res.Ok ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
        }
        _activeGameSerial = null;
        UpdateUiState();
    }

    private async Task ClearClientPrefsOnlyAsync()
    {
        var ask = MessageBox.Show(this, "Clear emulator PlayerPrefs (keeps 100% of downloaded Caches/) so the game syncs with the active Launcher account?", "Reset Client PlayerPrefs", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (ask != DialogResult.Yes) return;
        await StopFridaCoreAsync();
        bool legacyFrida = !_isReleaseMode && string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase);
        var adb = _settings.ResolveAdbExePath(_appRoot);
        var serial = _txtAdbSerial.Text.Trim();
        var res = legacyFrida
            ? await _mumuAdb.ClearClientPlayerPrefsAsync(adb, serial, _settings.PackageName)
            : await _emu.ClearClientPrefsNoRootAsync(adb, serial, _settings.PackageName);
        _activeGameSerial = null;
        AppendLauncherLog(res.Ok ? $"[Client] {res.Message}" : $"[Client ERR] {res.Message}", res.Ok ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
        UpdateUiState();
    }

    private async Task AutoDetectMuMuAsync()
    {
        var list = await _mumuAdb.QueryMuMuInstancesAsync(_settings.MuMuManagerPath);
        foreach (var vm in list)
            AppendLauncherLog($"[MuMu] VM #{vm.Index} '{vm.Name}' | started={vm.IsStarted} | adb={vm.Serial ?? "n/a"}", AtelierPalette.Mist);
        var running = list.FirstOrDefault(x => x.IsStarted && !string.IsNullOrWhiteSpace(x.Serial));
        if (running?.Serial is not null)
        {
            _suppressSettingEvents = true;
            if (_numVmIndex is not null) _numVmIndex.Value = Math.Clamp(running.Index, 0, 15);
            _txtAdbSerial.Text = running.Serial;
            _suppressSettingEvents = false;
            SaveLauncherSettingsFromUi();
        }
    }

    private async Task LaunchMuMuAsync()
    {
        int vm = _numVmIndex is not null ? (int)_numVmIndex.Value : 1;
        var list = await _mumuAdb.QueryMuMuInstancesAsync(_settings.MuMuManagerPath);
        var other = list.FirstOrDefault(x => x.IsStarted && x.Index != vm);
        if (other is not null)
        {
            MessageBox.Show(this, $"MuMu VM #{other.Index} '{other.Name}' is already running. Close it before launching VM #{vm}.", "MuMu Active", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var res = await _mumuAdb.LaunchMuMuAsync(_settings.MuMuManagerPath, vm);
        AppendLauncherLog($"[MuMu] Launch VM #{vm}: {res.Message}", res.Ok ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
    }

    private async Task<bool> SetupFridaBridgeCoreAsync(int serverPort, int fridaPort)
    {
        var (ok, detail) = await _mumuAdb.PrepareBridgeAsync(_settings.ResolveAdbExePath(_appRoot), _txtAdbSerial.Text.Trim(), serverPort, fridaPort, msg => AppendLauncherLog(msg, AtelierPalette.Mist));
        _bridgeReady = ok;
        _bridgeInfo = ok ? $"Frida@{_txtAdbSerial.Text.Trim()}" : "Error";
        AppendLauncherLog($"[Bridge] {detail}", ok ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
        UpdateUiState();
        return ok;
    }

    private async Task StartFridaHookAsync(bool attach)
    {
        int fridaPort = _numFridaPort is not null ? (int)_numFridaPort.Value : 27042;
        if (!_bridgeReady && !await SetupFridaBridgeCoreAsync((int)_numServerPort.Value, fridaPort)) return;
        if (_serverProcess?.IsRunning != true && !await StartServerCoreAsync((int)_numServerPort.Value)) return;
        await StartFridaHookCoreAsync(attach, fridaPort);
    }

    private async Task StartFridaHookCoreAsync(bool attach, int fridaPort)
    {
        await StopFridaCoreAsync();
        var scriptPath = _settings.GetFridaRunnerScriptPath(_appRoot);
        var hookJsPath = _settings.GetFridaHookJsPath(_appRoot);
        if (!File.Exists(scriptPath) || !File.Exists(hookJsPath)) { AppendLauncherLog("[Frida ERR] Missing Frida script/hook.", AtelierPalette.CrimsonBright); return; }
        var args = $"-u \"{scriptPath}\" --host 127.0.0.1:{fridaPort} --pkg {_settings.PackageName} --script \"{hookJsPath}\" {(attach ? "--attach " : "")}--seconds 0";
        _fridaProcess = ManagedProcess.Start("FridaHook", _settings.PythonExe, args, _appRoot,
            new Dictionary<string, string> { ["PYTHONIOENCODING"] = "utf-8", ["PYTHONUTF8"] = "1" },
            AppendFridaLog,
            code => SafeUi(() => { AppendLauncherLog($"[Frida] Exited (code={code}).", AtelierPalette.Mist); UpdateUiState(); }));
        UpdateUiState();
    }

    private async Task StopFridaCoreAsync()
    {
        if (_fridaProcess is null) return;
        var proc = _fridaProcess;
        _fridaProcess = null;
        await proc.StopAsync();
        UpdateUiState();
    }

    #endregion
}
