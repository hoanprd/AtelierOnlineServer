using System.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.Models;
using AOOfflineServer.Launcher.Services;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher;

public sealed partial class MainForm
{
    #region Settings & UI State Sync

    private (string Path, DateTime DbWriteUtc, long DbLen, DateTime WalWriteUtc, long WalLen) _lastDbMeta;

    private void LoadSettingsIntoUi()
    {
        _suppressSettingEvents = true;
        try
        {
            var appCfg = _settings.ReadServerAppConfig(_appRoot);
            _numServerPort.Value = Math.Clamp(appCfg.ListenPort, (int)_numServerPort.Minimum, (int)_numServerPort.Maximum);
            _chkSkipTutorial.Checked = appCfg.SkipForceTutorial;
            _chkLowCpuBg.Checked = _settings.LowCpuStaticBackground;
            _hero.State.LowCpuStaticMode = _settings.LowCpuStaticBackground;
            if (_cmbBuildConfig is not null)
            {
                _cmbBuildConfig.SelectedItem = string.Equals(_settings.ServerBuildConfig, "Release", StringComparison.OrdinalIgnoreCase)
                    ? "Release" : "Debug";
            }

            var langIdx = Array.FindIndex(LanguageModes, m => string.Equals(m, Loc.CurrentMode, StringComparison.OrdinalIgnoreCase));
            _cmbLanguage.SelectedIndex = langIdx >= 0 ? langIdx : 0;

            _txtAdbSerial.Text = _settings.AdbSerial;
            if (_numVmIndex is not null)
                _numVmIndex.Value = Math.Clamp(_settings.MuMuVmIndex, (int)_numVmIndex.Minimum, (int)_numVmIndex.Maximum);
            if (_numFridaPort is not null)
                _numFridaPort.Value = Math.Clamp(_settings.FridaPort, (int)_numFridaPort.Minimum, (int)_numFridaPort.Maximum);
            if (_txtPythonExe is not null)
                _txtPythonExe.Text = _settings.PythonExe;
            if (_chkLegacyFrida is not null)
            {
                bool legacy = string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase);
                _chkLegacyFrida.Checked = legacy;
                if (_pnlLegacyFrida is not null) _pnlLegacyFrida.Visible = legacy;
            }
        }
        finally
        {
            _suppressSettingEvents = false;
        }
    }

    private void SaveLauncherSettingsFromUi()
    {
        if (_suppressSettingEvents) return;
        _settings.AdbSerial = _txtAdbSerial.Text.Trim();
        if (_numVmIndex is not null) _settings.MuMuVmIndex = (int)_numVmIndex.Value;
        if (_numFridaPort is not null) _settings.FridaPort = (int)_numFridaPort.Value;
        if (_txtPythonExe is not null)
            _settings.PythonExe = string.IsNullOrWhiteSpace(_txtPythonExe.Text) ? "python" : _txtPythonExe.Text.Trim();
        if (_cmbBuildConfig is not null)
            _settings.ServerBuildConfig = _cmbBuildConfig.SelectedItem?.ToString() ?? "Debug";
        _settings.Save(_appRoot);
        UpdateUiState();
    }

    private void SaveAppSettingsFromUi()
    {
        if (_suppressSettingEvents) return;
        var port = (int)_numServerPort.Value;
        var skip = _chkSkipTutorial.Checked;
        try
        {
            _settings.UpdateServerAppConfig(_appRoot, port, skip);
            AppendLauncherLog($"[Config] Saved appsettings.json: ListenPort={port}, SkipForceTutorial={skip}", AtelierPalette.EmeraldBright);
            if (_serverProcess?.IsRunning == true)
                AppendLauncherLog("[Config] Server is running — click 'Restart Srv' to apply.", Color.Gold);
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[Config ERR] Failed saving appsettings.json: {ex.Message}", AtelierPalette.CrimsonBright);
        }
    }

    private async Task RefreshBundleStatusAsync()
    {
        if (IsDisposed) return;
        var cfg = _settings.ReadServerAppConfig(_appRoot);
        var st = await Task.Run(() => _bundleSvc.Inspect(
            _appRoot,
            cfg.CacheFullPath,
            cfg.CustomBundlesFullPath,
            cfg.EnObbFullPath,
            cfg.MasterFullPath,
            cfg.SpawnListFullPath)).ConfigureAwait(false);
        SafeUi(() =>
        {
            if (IsDisposed) return;
            _lblBundleSummary.Text = st.Summary;
            _lblBundleSummary.ForeColor = st.IsReady ? AtelierPalette.EmeraldBright : AtelierPalette.GoldMid;
            _hero.State.BundlesReady = st.IsReady;
            UpdateUiState();
        });
    }

    private void RefreshVersionBadge(string? availableVersion = null)
    {
        if (IsDisposed) return;
        if (!string.IsNullOrWhiteSpace(availableVersion))
            _availableUpdateVersion = availableVersion;
        var inst = _patchSvc.ReadInstalledVersion(_appRoot);
        bool hasNew = !string.IsNullOrWhiteSpace(_availableUpdateVersion) && SemVerUtil.Compare(_availableUpdateVersion, inst.Version) > 0;
        _hero.State.VersionText = $"v{inst.Version}";
        _hero.State.HasNewUpdate = hasNew;
        if (_lblUpdateCurrent is not null)
        {
            _lblUpdateCurrent.Text = hasNew
                ? $"Installed: v{inst.Version}  →  New: v{_availableUpdateVersion}"
                : $"Installed: v{inst.Version}";
        }
        if (_lblUpdateFeed is not null)
        {
            _lblUpdateFeed.Text = $"Feed: {_patchSvc.ResolveEffectiveFeedUrl(_appRoot, _settings)}";
        }
        _hero.Invalidate();
    }

    private static (string Path, DateTime DbWriteUtc, long DbLen, DateTime WalWriteUtc, long WalLen) ReadDbMeta(string dbPath)
    {
        var dbWrite = DateTime.MinValue;
        long dbLen = -1;
        var walWrite = DateTime.MinValue;
        long walLen = -1;
        try
        {
            if (File.Exists(dbPath))
            {
                var fi = new FileInfo(dbPath);
                dbWrite = fi.LastWriteTimeUtc;
                dbLen = fi.Length;
            }
            var walPath = dbPath + "-wal";
            if (File.Exists(walPath))
            {
                var wi = new FileInfo(walPath);
                walWrite = wi.LastWriteTimeUtc;
                walLen = wi.Length;
            }
        }
        catch (Exception ex) { Debug.WriteLine("[MainForm.DbMeta] " + ex.Message); }
        return (dbPath, dbWrite, dbLen, walWrite, walLen);
    }

    private void RefreshAccountsUi(bool silent = false)
    {
        if (IsDisposed) return;
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        var curMeta = ReadDbMeta(dbPath);
        if (silent && _lastDbMeta == curMeta)
            return;
        _lastDbMeta = curMeta;

        var (activeId, accounts, info) = _dbMgr.InspectWithAccounts(dbPath);
        _accounts = accounts;
        _activeAccountId = activeId;

        if (accounts.Count == 0)
        {
            _hero.State.AccountInitial = "?";
            _hero.State.AccountLabel = "No Account";
            _lblDbSummary.Text = "No local account yet — click '+ New' or 'Import Save'.";
            _lblDbSummary.ForeColor = AtelierPalette.GoldMid;
        }
        else
        {
            var active = accounts.FirstOrDefault(a => a.Id == activeId) ?? accounts[0];
            var shown = string.IsNullOrWhiteSpace(active.Label)
                ? (string.IsNullOrWhiteSpace(active.Name) ? $"Acc #{active.Id}" : active.Name)
                : active.Label;
            _hero.State.AccountInitial = shown[0].ToString().ToUpperInvariant();
            _hero.State.AccountLabel = shown;

            var kb = Math.Max(1, info.FileSizeBytes / 1024);
            _lblDbSummary.Text = $"DB: {Path.GetFileName(dbPath)} ({kb} KB)\n{info.PlayerSummary}";
            _lblDbSummary.ForeColor = AtelierPalette.Mist;
        }
        if (!silent) UpdateUiState();
    }

    private void UpdateUiState()
    {
        if (IsDisposed) return;
        bool serverRunning = _serverProcess?.IsRunning == true;
        bool fridaRunning = _fridaProcess?.IsRunning == true;
        bool gameRunning = !string.IsNullOrWhiteSpace(_activeGameSerial);
        bool legacyMode = !_isReleaseMode && string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase);

        _hero.State.ServerRunning = serverRunning;
        _hero.State.GameRunning = gameRunning;
        _hero.State.AnimationsPaused = gameRunning;

        var langTag = Loc.GameLanguage.ToUpperInvariant();
        if (_isReleaseMode && !_hero.State.BundlesReady)
        {
            _hero.State.StatusDotColor = AtelierPalette.Amber;
            _hero.State.StatusText = "Bundles missing — click 'BUNDLES' to import AO_BundlePack.zip";
        }
        else if (gameRunning)
        {
            _hero.State.StatusDotColor = AtelierPalette.EmeraldBright;
            _hero.State.StatusText = $"Playing on {_activeGameSerial}  •  Server :{(int)_numServerPort.Value}  •  Game: {langTag}";
        }
        else if (serverRunning)
        {
            _hero.State.StatusDotColor = AtelierPalette.EmeraldBright;
            _hero.State.StatusText = $"Server running (:{(int)_numServerPort.Value})  •  {(_bridgeReady ? _bridgeInfo : "No emulator")}  •  Game: {langTag}";
        }
        else if (fridaRunning)
        {
            _hero.State.StatusDotColor = AtelierPalette.Blue;
            _hero.State.StatusText = $"Frida hook active  •  Game: {langTag}";
        }
        else if (_bridgeReady)
        {
            _hero.State.StatusDotColor = AtelierPalette.Teal;
            _hero.State.StatusText = $"Ready  •  {_bridgeInfo}  •  Game: {langTag}";
        }
        else
        {
            _hero.State.StatusDotColor = AtelierPalette.Mist;
            _hero.State.StatusText = $"Ready  •  No emulator detected  •  Game: {langTag}";
        }

        if (_opLock.CurrentCount > 0)
        {
            if (_btnSpawnHook is not null) _btnSpawnHook.Enabled = legacyMode && !fridaRunning;
            if (_btnAttachHook is not null) _btnAttachHook.Enabled = legacyMode && !fridaRunning;
            if (_btnStopHook is not null) _btnStopHook.Enabled = legacyMode && fridaRunning;
        }
        _hero.Invalidate();
    }

    private async Task PollActiveGameAliveAsync()
    {
        try
        {
            var serial = _activeGameSerial;
            if (string.IsNullOrWhiteSpace(serial) || IsDisposed || _closingCts.IsCancellationRequested) return;
            var adb = _settings.ResolveAdbExePath(_appRoot);
            if (!File.Exists(adb)) return;
            var pkg = _settings.PackageName;
            var (running, _) = await _emu.IsGameRunningAsync(adb, serial, pkg, _closingCts.Token).ConfigureAwait(false);
            if (!running && !IsDisposed && !_closingCts.IsCancellationRequested)
            {
                SafeUi(() =>
                {
                    if (string.Equals(_activeGameSerial, serial, StringComparison.OrdinalIgnoreCase))
                    {
                        _activeGameSerial = null;
                        AppendLauncherLog($"[Game] Game process on '{serial}' closed.", AtelierPalette.Mist);
                        UpdateUiState();
                    }
                });
            }
        }
        catch (OperationCanceledException)
        {
            // Launcher is closing; ignore cancelled ADB poll.
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[MainForm.PollGame] " + ex.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _gamePollInFlight, 0);
        }
    }

    private async Task RunExclusiveAsync(Func<Task> action, string? busyLabel = null)
    {
        if (!await _opLock.WaitAsync(0))
        {
            AppendLauncherLog("[Launcher] Another operation is running — please wait.", Color.Gold);
            _hero.State.StatusText = "Working — please wait...";
            _hero.State.StatusDotColor = AtelierPalette.Amber;
            _hero.Invalidate();
            return;
        }
        _hero.State.Busy = true;
        _hero.State.BusyLabel = string.IsNullOrWhiteSpace(busyLabel) ? "Working..." : busyLabel;
        SetActionButtonsEnabled(false);
        _hero.Invalidate();
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[ERROR] {ex.Message}", AtelierPalette.CrimsonBright);
        }
        finally
        {
            _hero.State.Busy = false;
            _hero.State.BusyLabel = string.Empty;
            _opLock.Release();
            if (!IsDisposed)
            {
                SetActionButtonsEnabled(true);
                RefreshAccountsUi(silent: true);
                UpdateUiState();
            }
        }
    }

    private void SetActionButtonsEnabled(bool enabled)
    {
        Control[] list = [
            _btnImportBundle, _btnInstallApk, _btnClearPrefs, _btnBackupDb, _btnRestoreDb,
            _btnCheckUpdate, _btnApplyPatch, _cmbLanguage, _btnScanDevices, _btnConnectManual,
            _btnLanMode, _btnEditPaths, _btnRestartServer, _btnReloadCsv, _btnCheckHealth, _btnForceStopGame
        ];
        foreach (var c in list)
            if (c is not null) c.Enabled = enabled;

        if (_btnRebuildServer is not null) _btnRebuildServer.Enabled = enabled;
        if (_btnSyncMaster is not null) _btnSyncMaster.Enabled = enabled;
        if (_btnBuildLoc is not null) _btnBuildLoc.Enabled = enabled;
        if (_btnAutoDetectMuMu is not null) _btnAutoDetectMuMu.Enabled = enabled;
        if (_btnLaunchMuMu is not null) _btnLaunchMuMu.Enabled = enabled;
        if (_btnSetupBridge is not null) _btnSetupBridge.Enabled = enabled;
        if (_btnSpawnHook is not null) _btnSpawnHook.Enabled = enabled;
        if (_btnAttachHook is not null) _btnAttachHook.Enabled = enabled;
        if (_btnStopHook is not null) _btnStopHook.Enabled = enabled;
        if (enabled) UpdateUiState();
    }

    #endregion
}
