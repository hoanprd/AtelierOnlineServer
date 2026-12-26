using System.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.Models;
using AOOfflineServer.Launcher.Services;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher;

public sealed partial class MainForm
{
    #region Hybrid Updater & Language Switching

    private async Task CheckOnlineUpdateInteractiveAsync()
    {
        var installed = _patchSvc.ReadInstalledVersion(_appRoot);
        var feedUrl = _patchSvc.ResolveEffectiveFeedUrl(_appRoot, _settings);
        AppendLauncherLog(Loc.F("LNC_UPD_CHECKING_LOG", "[Update] Checking {0} ...", feedUrl), Color.LightSkyBlue);

        UpdateFeedManifest feed;
        try
        {
            feed = await _patchSvc.CheckOnlineUpdateAsync(feedUrl);
        }
        catch (Exception ex)
        {
            AppendLauncherLog(Loc.F("LNC_UPD_CHECK_ERR_LOG", "[Update ERR] Failed to check update: {0}", ex.Message), AtelierPalette.CrimsonBright);
            MessageBox.Show(this, Loc.F("LNC_UPD_CHECK_ERR_MSG", "Could not check for updates:\n{0}\n\nYou can also use 'Apply Offline Patch (.zip)'.", ex.Message), Loc.T("LNC_UPD_TITLE", "Check Update"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (SemVerUtil.Compare(feed.Version, installed.Version) <= 0)
        {
            RefreshVersionBadge();
            MessageBox.Show(this, Loc.F("LNC_UPD_UPTODATE_MSG", "You are already on the latest version (v{0}).", installed.Version), Loc.T("LNC_UPD_TITLE", "Check Update"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        RefreshVersionBadge(feed.Version);
        if (string.IsNullOrWhiteSpace(feed.PatchUrl))
        {
            MessageBox.Show(this, Loc.F("LNC_UPD_NO_URL_MSG", "Version v{0} was announced without a direct download link. Please check Discord.", feed.Version), Loc.T("LNC_UPD_TITLE", "Update Available"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        bool requiresApk = SemVerUtil.Compare(feed.MinApkVersion, installed.ApkVersion) > 0 || !string.IsNullOrWhiteSpace(feed.ApkNotice);
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        using var dlg = new UpdateConfirmDialog(
            isOnline: true, installed, feed.Version, feed.SizeBytes, 0, feed.IncludesLauncher,
            requiresApk, feed.MinApkVersion, feed.ApkNotice, feed.Changelog, readOnlyPreview: !_isReleaseMode,
            async (prog, ct) =>
            {
                await StopAllProcessesAsync(stopGameOnAdb: !string.IsNullOrWhiteSpace(_activeGameSerial));
                var tempZip = Path.Combine(Path.GetTempPath(), $"AO_Patch_v{feed.Version}_{Guid.NewGuid():N}.zip");
                try
                {
                    await _patchSvc.DownloadPatchAsync(feed, tempZip, prog, ct);
                    return await _patchSvc.ApplyPatchZipAsync(tempZip, _appRoot, _dbMgr, dbPath, _isReleaseMode, prog, ct);
                }
                finally { try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[MainForm] " + ex.Message); } }
            });

        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result is not null)
            HandlePostPatchResult(dlg.Result);
    }

    private void ApplyOfflinePatchInteractive()
    {
        using var pick = new OpenFileDialog
        {
            Title = Loc.T("LNC_UPD_PICK_ZIP_TITLE", "Select AO_Patch_*.zip downloaded from Discord"),
            Filter = "AO Patch (*.zip)|*.zip|All files (*.*)|*.*",
            InitialDirectory = _appRoot
        };
        if (pick.ShowDialog(this) != DialogResult.OK) return;

        var installed = _patchSvc.ReadInstalledVersion(_appRoot);
        PatchInspectionResult inspection;
        try
        {
            inspection = _patchSvc.InspectPatchZip(pick.FileName, installed);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.F("LNC_UPD_INVALID_ZIP_MSG", "This patch file was rejected:\n{0}", ex.Message), Loc.T("LNC_UPD_TITLE_OFFLINE", "Apply Patch"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var m = inspection.Manifest;
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        using var dlg = new UpdateConfirmDialog(
            isOnline: false, installed, m.Version, inspection.ArchiveSizeBytes, m.Files.Count, m.IncludesLauncher,
            inspection.RequiresApkUpdate, m.MinApkVersion, m.ApkNotice, m.Changelog, readOnlyPreview: !_isReleaseMode,
            async (prog, ct) =>
            {
                await StopAllProcessesAsync(stopGameOnAdb: !string.IsNullOrWhiteSpace(_activeGameSerial));
                return await _patchSvc.ApplyPatchZipAsync(pick.FileName, _appRoot, _dbMgr, dbPath, _isReleaseMode, prog, ct);
            });

        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result is not null)
            HandlePostPatchResult(dlg.Result);
    }

    private void HandlePostPatchResult(PatchApplyResult res)
    {
        AppendLauncherLog($"[Update OK] {res.Message}", AtelierPalette.EmeraldBright);
        if (!string.IsNullOrWhiteSpace(res.BackupDbPath))
            AppendLauncherLog($"[Update] DB backup saved: {res.BackupDbPath}", AtelierPalette.Mist);

        _availableUpdateVersion = null;
        RefreshVersionBadge();
        _ = RefreshBundleStatusAsync();

        if (res.RequiresApkUpdate)
        {
            var msg = string.IsNullOrWhiteSpace(res.ApkNotice)
                ? Loc.F("LNC_UPD_APK_WARN_DEFAULT", "This update requires Client APK v{0}. Download it from Discord and click 'Install APK'.", res.MinApkVersion)
                : res.ApkNotice;
            MessageBox.Show(this, msg, Loc.T("LNC_UPD_APK_TITLE", "New Client APK Required"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        if (res.ShouldCloseLauncherForSwap)
        {
            MessageBox.Show(this, Loc.F("LNC_UPD_RESTART_POPUP", "Server updated to v{0}. Launcher will now restart to complete self-update.", res.NewVersion), Loc.T("LNC_UPD_TITLE", "Update Complete"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            _shutdownCompleted = true;
            Program.RequestExternalSwapOnExit(res.SwapScriptPath);
            SafeUi(Close);
        }
        else if (!res.RequiresApkUpdate)
        {
            MessageBox.Show(this, res.Message, Loc.T("LNC_UPD_TITLE", "Update Complete"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private async Task OnLanguageSelectionChangedAsync()
    {
        if (_suppressSettingEvents) return;
        int idx = _cmbLanguage.SelectedIndex;
        if (idx < 0 || idx >= LanguageModes.Length) return;

        var selectedMode = LanguageModes[idx];
        var currentMode = Loc.NormalizeMode(_settings.Language);
        var modeLabel = Loc.ModeDisplayName(selectedMode);

        if (string.Equals(selectedMode, currentMode, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, Loc.F("LNC_LANG_ALREADY_MSG", "Already set to [{0}]. No change needed.", modeLabel), Loc.T("LNC_LANG_ALREADY_TITLE", "Current Language"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var (_, oldGameLang) = Loc.ParseMode(currentMode);
        var (_, newGameLang) = Loc.ParseMode(selectedMode);
        bool apkNeedsSwap = !string.Equals(oldGameLang, newGameLang, StringComparison.OrdinalIgnoreCase)
            && (_isReleaseMode || !string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase));
        var expectedApkName = newGameLang == "en" ? "AO_EN_v3.15.3_Offline.apk" : "AO_JP_v3.15.3_Offline.apk";
        var apkLine = apkNeedsSwap ? $"• Auto-install matching APK ({expectedApkName}) keeping saves\n" : string.Empty;

        var ask = MessageBox.Show(
            this,
            $"Switch game language to [{modeLabel}]?\n\n• Close running Game Client\n• Stop local Server\n{apkLine}• Restart Launcher",
            Loc.T("LNC_LANG_CONFIRM_TITLE", "Confirm Language Switch"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (ask != DialogResult.Yes)
        {
            _suppressSettingEvents = true;
            try
            {
                var prevIdx = Array.FindIndex(LanguageModes, m => string.Equals(m, currentMode, StringComparison.OrdinalIgnoreCase));
                _cmbLanguage.SelectedIndex = prevIdx >= 0 ? prevIdx : 0;
            }
            finally { _suppressSettingEvents = false; }
            return;
        }

        await RunExclusiveAsync(async () =>
        {
            await StopAllProcessesAsync(stopGameOnAdb: true);
            bool apkSynced = false;
            if (apkNeedsSwap)
            {
                var adb = _settings.ResolveAdbExePath(_appRoot);
                var targetApk = _settings.GetBundledApkPath(_appRoot, newGameLang);
                var targetSerial = _txtAdbSerial.Text.Trim();
                if (File.Exists(targetApk)
                    && string.Equals(Path.GetFileName(targetApk), expectedApkName, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(targetSerial) && File.Exists(adb) && _devices.Count > 0)
                {
                    apkSynced = await InstallApkCoreAsync(adb, targetSerial, targetApk, newGameLang);
                }
            }
            _settings.Language = selectedMode;
            _settings.PendingApkLangSync = (apkNeedsSwap && !apkSynced) ? newGameLang : string.Empty;
            _settings.Save(_appRoot);
            _settings.WriteServerLanguage(_appRoot, newGameLang);
            _shutdownCompleted = true;
            Program.RequestRestartOnExit();
            SafeUi(Close);
        });
    }

    #endregion
    #region Multi-Account & Save Data

    private async Task<bool> EnsureAtLeastOneAccountAsync(bool isMandatory)
    {
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        using var dlg = new AccountOnboardingDialog(_dbMgr, dbPath, isMandatory);
        if (dlg.ShowDialog(this) != DialogResult.OK) return false;
        int port = (int)_numServerPort.Value;
        bool serverUp = _serverProcess?.IsRunning == true;

        if (dlg.IsImportMode && dlg.PendingImportPackages is { Count: > 0 } pkgs)
        {
            await ImportPackagesCoreAsync(pkgs, dbPath, serverUp, port);
        }
        else
        {
            var label = string.IsNullOrWhiteSpace(dlg.RequestedLabel) ? $"Account {_accounts.Count + 1}" : dlg.RequestedLabel;
            if (!serverUp || !await _dbMgr.TryPostServerAccountAsync(port, "/admin/accounts/create", new { label, setActive = true }))
                _dbMgr.CreateAccount(dbPath, label, setActive: true);
            AppendLauncherLog($"[Account] Created '{label}'.", AtelierPalette.EmeraldBright);
            await SignalDeviceResetPrefsIfConnectedAsync();
        }
        RefreshAccountsUi();
        return _accounts.Count > 0;
    }

    private async Task SwitchActiveAccountAsync(LauncherAccountInfo chosen)
    {
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        int port = (int)_numServerPort.Value;
        if (_serverProcess?.IsRunning != true || !await _dbMgr.TryPostServerAccountAsync(port, "/admin/accounts/select", new { id = chosen.Id }))
            _dbMgr.SetActiveAccount(dbPath, chosen.Id);
        _activeAccountId = chosen.Id;
        AppendLauncherLog($"[Account] Switched to #{chosen.Id} '{chosen.Label}'.", Color.LightSkyBlue);
        await SignalDeviceResetPrefsIfConnectedAsync();
        RefreshAccountsUi();
    }

    private async Task ImportSaveFileDialogAsync()
    {
        using var dlg = new OpenFileDialog { Title = "Import Save Data", Filter = "AO Save (*.ao-save.json;*.json;*.db)|*.ao-save.json;*.json;*.db|All files (*.*)|*.*" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var pkgs = _dbMgr.LoadSavePackagesFromFile(dlg.FileName);
        await ImportPackagesCoreAsync(pkgs, _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath, _serverProcess?.IsRunning == true, (int)_numServerPort.Value);
        RefreshAccountsUi();
    }

    private async Task ImportPackagesCoreAsync(List<AoAccountSavePackage> pkgs, string dbPath, bool serverUp, int port)
    {
        for (int i = 0; i < pkgs.Count; i++)
        {
            bool setAct = i == pkgs.Count - 1;
            if (!serverUp || !await _dbMgr.TryPostServerAccountAsync(port, "/admin/accounts/import", new { package = pkgs[i], setActive = setAct }))
                _dbMgr.ImportPackageIntoDb(dbPath, pkgs[i], setActive: setAct);
        }
        AppendLauncherLog($"[Save Import OK] Imported {pkgs.Count} account(s).", AtelierPalette.EmeraldBright);
        await SignalDeviceResetPrefsIfConnectedAsync();
    }

    private void ExportActiveAccountJson()
    {
        var acc = _accounts.FirstOrDefault(a => a.Id == _activeAccountId);
        if (acc is null) return;
        var safe = string.Join("_", (acc.Label + "_" + acc.Code).Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        using var dlg = new SaveFileDialog { Title = "Export Account JSON", Filter = "AO Save JSON (*.ao-save.json)|*.ao-save.json", FileName = $"{safe}.ao-save.json" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _dbMgr.ExportAccountToJson(_settings.ReadServerAppConfig(_appRoot).DatabaseFullPath, acc.Id, dlg.FileName);
        AppendLauncherLog($"[Save Export OK] {dlg.FileName}", AtelierPalette.EmeraldBright);
    }

    private async Task RenameActiveAccountAsync()
    {
        var acc = _accounts.FirstOrDefault(a => a.Id == _activeAccountId);
        if (acc is null) return;
        var input = PromptTextDialog("Rename Account", "New display label:", acc.Label);
        if (string.IsNullOrWhiteSpace(input)) return;
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        if (_serverProcess?.IsRunning != true || !await _dbMgr.TryPostServerAccountAsync((int)_numServerPort.Value, "/admin/accounts/rename", new { id = acc.Id, label = input }))
            _dbMgr.RenameAccount(dbPath, acc.Id, input);
        RefreshAccountsUi();
    }

    private async Task ResetActiveAccountAsync()
    {
        var acc = _accounts.FirstOrDefault(a => a.Id == _activeAccountId);
        if (acc is null) return;
        var ask = MessageBox.Show(this, $"Reset account #{acc.Id} '{acc.Label}' back to character creation?\n\n• Yes: Backup JSON first, then reset\n• No: Reset immediately\n• Cancel: Abort", "Reset Account", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
        if (ask == DialogResult.Cancel) return;
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        if (ask == DialogResult.Yes)
        {
            var bakDir = _dbMgr.GetBackupDir(dbPath);
            Directory.CreateDirectory(bakDir);
            _dbMgr.ExportAccountToJson(dbPath, acc.Id, Path.Combine(bakDir, $"account_{acc.Id}_{DateTime.Now:yyyyMMdd_HHmmss}_pre_reset.ao-save.json"));
        }
        if (_serverProcess?.IsRunning != true || !await _dbMgr.TryPostServerAccountAsync((int)_numServerPort.Value, "/admin/accounts/reset", new { id = acc.Id }))
            _dbMgr.ResetAccount(dbPath, acc.Id, backupJsonFirst: false);
        await SignalDeviceResetPrefsIfConnectedAsync();
        RefreshAccountsUi();
    }

    private async Task DeleteActiveAccountAsync()
    {
        var acc = _accounts.FirstOrDefault(a => a.Id == _activeAccountId);
        if (acc is null) return;
        if (MessageBox.Show(this, $"Permanently delete account '{acc.Label}'?", "Delete Account", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        if (_serverProcess?.IsRunning != true || !await _dbMgr.TryPostServerAccountAsync((int)_numServerPort.Value, "/admin/accounts/delete", new { id = acc.Id }))
            _dbMgr.DeleteAccount(dbPath, acc.Id);
        await SignalDeviceResetPrefsIfConnectedAsync();
        RefreshAccountsUi();
        if (_accounts.Count == 0) await EnsureAtLeastOneAccountAsync(isMandatory: false);
    }

    private async Task SignalDeviceResetPrefsIfConnectedAsync()
    {
        var serial = _txtAdbSerial.Text.Trim();
        var adb = _settings.ResolveAdbExePath(_appRoot);
        if (string.IsNullOrWhiteSpace(serial) || !File.Exists(adb)) return;
        if (!_isReleaseMode && string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase))
        {
            await _mumuAdb.ClearClientPlayerPrefsAsync(adb, serial, _settings.PackageName);
            _activeGameSerial = null;
            UpdateUiState();
        }
        else if (_bridgeReady)
        {
            await _emu.ClearClientPrefsNoRootAsync(adb, serial, _settings.PackageName);
            _activeGameSerial = null;
            UpdateUiState();
        }
    }

    private void BackupDatabase()
    {
        try
        {
            var dest = _dbMgr.Backup(_settings.ReadServerAppConfig(_appRoot).DatabaseFullPath);
            AppendLauncherLog($"[DB] Backup saved: {dest}", AtelierPalette.EmeraldBright);
        }
        catch (Exception ex) { AppendLauncherLog($"[DB ERR] {ex.Message}", AtelierPalette.CrimsonBright); }
    }

    private async Task RestoreDatabaseAsync()
    {
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        var bakDir = _dbMgr.GetBackupDir(dbPath);
        Directory.CreateDirectory(bakDir);
        using var dlg = new OpenFileDialog { InitialDirectory = bakDir, Filter = "SQLite DB (*.db)|*.db", Title = "Restore Database Backup" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (_serverProcess?.IsRunning == true)
        {
            if (MessageBox.Show(this, "Stop Server and Game before restoring database?", "Restore DB", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            await StopAllProcessesAsync(stopGameOnAdb: true);
        }
        _dbMgr.Restore(dlg.FileName, dbPath);
        AppendLauncherLog($"[DB] Restored from {dlg.FileName}", AtelierPalette.EmeraldBright);
        RefreshAccountsUi();
    }

    #endregion
}
