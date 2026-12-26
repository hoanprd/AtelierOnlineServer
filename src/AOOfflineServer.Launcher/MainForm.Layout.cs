using System.Diagnostics;
using AOOfflineServer.Core.Storage;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.Models;
using AOOfflineServer.Launcher.Services;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher;

public sealed partial class MainForm
{
    #region Drawer Tab Builders

    private Panel BuildGameDataTab()
    {
        var page = MakeScrollableTabPage();
        var stack = MakeDrawerStack();

        stack.Controls.Add(MakeSectionHeader("Bundle Data Pack"));
        _lblBundleSummary = MakeMutedLabel("Checking bundles...");
        _prgBundle = new ProgressBar { Size = new Size(S(380), S(12)), Minimum = 0, Maximum = 100, Visible = false, Margin = new Padding(0, S(2), 0, S(8)) };
        _btnImportBundle = MakeDrawerBtn("Import Bundle Pack (.zip)", AtelierButtonStyle.GoldHero, AtelierButtonIcon.Package, height: 38);
        _btnImportBundle.Click += async (_, _) => await RunExclusiveAsync(() => ImportBundlePackInteractiveAsync(null));
        stack.Controls.AddRange([_lblBundleSummary, _prgBundle, _btnImportBundle]);

        stack.Controls.Add(MakeSectionHeader("Client APK (Android 6–15)"));
        _btnInstallApk = MakeGridBtn("Install / Reinstall APK", AtelierButtonStyle.Blue, AtelierButtonIcon.Download);
        _btnClearPrefs = MakeGridBtn("Reset Client Prefs", AtelierButtonStyle.Glass, AtelierButtonIcon.Refresh);
        _btnInstallApk.Click += async (_, _) => await RunExclusiveAsync(InstallBundledApkAsync);
        _btnClearPrefs.Click += async (_, _) => await RunExclusiveAsync(ClearClientPrefsOnlyAsync);
        stack.Controls.Add(MakeUniformButtonGrid(2, _btnInstallApk, _btnClearPrefs));

        stack.Controls.Add(MakeSectionHeader("Database & Local Save"));
        _lblDbSummary = MakeMutedLabel("DB info...");
        _btnBackupDb = MakeGridBtn("Backup DB", AtelierButtonStyle.Emerald, AtelierButtonIcon.Shield);
        _btnRestoreDb = MakeGridBtn("Restore DB", AtelierButtonStyle.Amber, AtelierButtonIcon.Refresh);
        _btnBackupDb.Click += (_, _) => BackupDatabase();
        _btnRestoreDb.Click += async (_, _) => await RunExclusiveAsync(RestoreDatabaseAsync);
        stack.Controls.AddRange([_lblDbSummary, MakeUniformButtonGrid(2, _btnBackupDb, _btnRestoreDb)]);

        stack.Controls.Add(MakeSectionHeader("Quick Folders"));
        var btnData = MakeGridBtn("Data", AtelierButtonStyle.Subtle, AtelierButtonIcon.Folder);
        var btnCsv = MakeGridBtn("Config CSV", AtelierButtonStyle.Subtle, AtelierButtonIcon.Folder);
        var btnBundle = MakeGridBtn("Bundles", AtelierButtonStyle.Subtle, AtelierButtonIcon.Folder);
        btnData.Click += (_, _) => OpenPathInShell(Path.GetDirectoryName(_settings.ReadServerAppConfig(_appRoot).DatabaseFullPath) ?? _appRoot, createDir: true);
        btnCsv.Click += (_, _) => OpenPathInShell(_settings.GetConfigTableDir(_appRoot), createDir: true);
        btnBundle.Click += (_, _) => OpenPathInShell(_settings.ReadServerAppConfig(_appRoot).CustomBundlesFullPath, createDir: true);
        stack.Controls.Add(MakeUniformButtonGrid(3, btnData, btnCsv, btnBundle));

        page.Controls.Add(stack);
        return page;
    }

    private Panel BuildUpdatesTab()
    {
        var page = MakeScrollableTabPage();
        var stack = MakeDrawerStack();

        stack.Controls.Add(MakeSectionHeader("Version Status"));
        _lblUpdateCurrent = new Label
        {
            Text = "Installed: v1.0.0",
            AutoSize = true,
            ForeColor = AtelierPalette.GoldLight,
            Font = new Font(AtelierPalette.SerifFamily, 14f, FontStyle.Bold),
            Margin = new Padding(0, S(2), 0, S(4))
        };
        _lblUpdateFeed = MakeMutedLabel("Feed: GitHub Releases");
        stack.Controls.AddRange([_lblUpdateCurrent, _lblUpdateFeed]);

        stack.Controls.Add(MakeSectionHeader("Update Channels (Hybrid)"));
        _btnCheckUpdate = MakeDrawerBtn("Check Online Update (GitHub)", AtelierButtonStyle.GoldHero, AtelierButtonIcon.Refresh, height: 38);
        _btnCheckUpdate.Click += async (_, _) => await RunExclusiveAsync(CheckOnlineUpdateInteractiveAsync);
        _btnApplyPatch = MakeDrawerBtn("Apply Offline Patch (.zip from Discord)", AtelierButtonStyle.Glass, AtelierButtonIcon.Package, height: 38);
        _btnApplyPatch.Click += (_, _) => _ = RunExclusiveAsync(() => { ApplyOfflinePatchInteractive(); return Task.CompletedTask; });
        stack.Controls.AddRange([_btnCheckUpdate, _btnApplyPatch]);

        stack.Controls.Add(MakeSectionHeader("Notes"));
        stack.Controls.Add(MakeMutedLabel(
            "• Online Check Update downloads cumulative patches automatically, verifies SHA-256, backs up your SQLite save, and applies them in 1 click.\n\n" +
            "• Offline .zip Patch is a backup path for Discord beta patches or offline PCs.\n\n" +
            "• Client APK updates are shared separately on Discord. The Launcher will alert you automatically when a new APK is required."));

        page.Controls.Add(stack);
        return page;
    }

    private Panel BuildSettingsTab()
    {
        var page = MakeScrollableTabPage();
        var stack = MakeDrawerStack();

        stack.Controls.Add(MakeSectionHeader("In-Game Language"));
        stack.Controls.Add(MakeMutedLabel("Launcher UI stays in English. Changing game language swaps the matching APK (keeps save/cache) and restarts."));
        _cmbLanguage = new AtelierDropdown
        {
            Size = new Size(S(380), S(35)),
            ScalePx = S,
            Font = new Font(AtelierPalette.UiFamily, 9.4f),
            Margin = new Padding(0, S(3), 0, S(2))
        };
        _cmbLanguage.Items.AddRange([
            Loc.T("LNC_LANG_OPT_EN", "English"),
            Loc.T("LNC_LANG_OPT_JP", "日本語 (Japanese)")
        ]);
        _cmbLanguage.SelectionChangeCommitted += async (_, _) => await RunSafeAsync(OnLanguageSelectionChangedAsync, "LanguageChange");
        stack.Controls.Add(_cmbLanguage);

        stack.Controls.Add(MakeSectionHeader("Emulator / Android Device"));
        _cmbDevices = new AtelierDropdown
        {
            Size = new Size(S(380), S(35)),
            ScalePx = S,
            PlaceholderText = "No emulator detected — click Scan",
            Font = new Font(AtelierPalette.UiFamily, 8.9f),
            Margin = new Padding(0, S(1), 0, S(4))
        };
        _cmbDevices.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressSettingEvents) return;
            if (_cmbDevices.SelectedIndex >= 0 && _cmbDevices.SelectedIndex < _devices.Count)
            {
                var chosenSerial = _devices[_cmbDevices.SelectedIndex].Serial;
                if (!string.IsNullOrWhiteSpace(_activeGameSerial)
                    && !string.Equals(chosenSerial, _activeGameSerial, StringComparison.OrdinalIgnoreCase))
                {
                    AppendLauncherLog($"[Guard] Active session on '{_activeGameSerial}'. Stop game before switching to '{chosenSerial}'.", Color.Gold);
                    _suppressSettingEvents = true;
                    try
                    {
                        var curIdx = _devices.FindIndex(d => string.Equals(d.Serial, _activeGameSerial, StringComparison.OrdinalIgnoreCase));
                        if (curIdx >= 0) _cmbDevices.SelectedIndex = curIdx;
                        _txtAdbSerial.Text = _activeGameSerial;
                    }
                    finally { _suppressSettingEvents = false; }
                    return;
                }
                _txtAdbSerial.Text = chosenSerial;
                SaveLauncherSettingsFromUi();
            }
        };

        _btnScanDevices = MakeGridBtn("Scan", AtelierButtonStyle.Emerald, AtelierButtonIcon.Refresh);
        _btnScanDevices.Click += async (_, _) => await RunSafeAsync(RunBackgroundScanAsync, "ScanDevices");
        _btnLanMode = MakeGridBtn("LAN / Phone", AtelierButtonStyle.Blue, AtelierButtonIcon.None);
        _btnLanMode.Click += async (_, _) => await RunExclusiveAsync(ConfigureLanModeDialogAsync);
        _btnEditPaths = MakeGridBtn("Paths & Feed", AtelierButtonStyle.Glass, AtelierButtonIcon.Settings);
        _btnEditPaths.Click += (_, _) => ShowPathsDialog();
        var devBtns = MakeUniformButtonGrid(3, _btnScanDevices, _btnLanMode, _btnEditPaths);

        var adbRow = MakeFixedRowTable(S(380), S(35));
        adbRow.ColumnCount = 3;
        adbRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        adbRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        adbRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(112)));
        adbRow.Margin = new Padding(0, S(2), 0, S(2));

        var lblAdb = MakeInlineLabel("ADB:");
        lblAdb.Dock = DockStyle.Fill;
        lblAdb.TextAlign = ContentAlignment.MiddleLeft;
        lblAdb.Margin = new Padding(0, 0, S(8), 0);

        _txtAdbSerial = new AtelierTextBox
        {
            Text = _settings.AdbSerial,
            PlaceholderText = "127.0.0.1:5555",
            Dock = DockStyle.Fill,
            ScalePx = S,
            Margin = new Padding(0, S(1), S(8), S(1))
        };
        _txtAdbSerial.Leave += (_, _) => SaveLauncherSettingsFromUi();

        _btnConnectManual = MakeGridBtn("Connect", AtelierButtonStyle.Glass, AtelierButtonIcon.None);
        _btnConnectManual.Margin = new Padding(0, S(1), 0, S(1));
        _btnConnectManual.Click += async (_, _) => await RunExclusiveAsync(ConnectManualSerialAsync);
        adbRow.Controls.Add(lblAdb, 0, 0);
        adbRow.Controls.Add(_txtAdbSerial, 1, 0);
        adbRow.Controls.Add(_btnConnectManual, 2, 0);
        stack.Controls.AddRange([_cmbDevices, devBtns, adbRow]);

        stack.Controls.Add(MakeSectionHeader("Offline Server Controls"));
        var portRow = MakeFixedRowTable(S(380), S(35));
        portRow.ColumnCount = 3;
        portRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        portRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(132)));
        portRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        portRow.Margin = new Padding(0, S(1), 0, S(2));

        var lblPort = MakeInlineLabel("Port:");
        lblPort.Dock = DockStyle.Fill;
        lblPort.TextAlign = ContentAlignment.MiddleLeft;
        lblPort.Margin = new Padding(0, 0, S(10), 0);

        _numServerPort = new AtelierNumericBox
        {
            Minimum = 1024,
            Maximum = 65535,
            Value = 18180,
            Dock = DockStyle.Fill,
            ScalePx = S,
            Margin = new Padding(0, S(1), 0, S(1))
        };
        _numServerPort.ValueChanged += (_, _) => SaveAppSettingsFromUi();
        portRow.Controls.Add(lblPort, 0, 0);
        portRow.Controls.Add(_numServerPort, 1, 0);

        _chkSkipTutorial = new AtelierCheckBox
        {
            Text = "SkipForceTutorial (skip opening)",
            Size = new Size(S(380), S(24)),
            ScalePx = S,
            ForeColor = AtelierPalette.Parchment,
            Margin = new Padding(0, S(2), 0, S(1))
        };
        _chkSkipTutorial.CheckedChanged += (_, _) => SaveAppSettingsFromUi();

        _chkLowCpuBg = new AtelierCheckBox
        {
            Text = "Low-CPU static background (best for low-end PCs)",
            Size = new Size(S(380), S(24)),
            ScalePx = S,
            ForeColor = AtelierPalette.Parchment,
            Margin = new Padding(0, 0, 0, S(5))
        };
        _chkLowCpuBg.CheckedChanged += (_, _) =>
        {
            if (_suppressSettingEvents) return;
            _settings.LowCpuStaticBackground = _chkLowCpuBg.Checked;
            _settings.Save(_appRoot);
            _hero.State.LowCpuStaticMode = _chkLowCpuBg.Checked;
            _hero.InvalidateLayerCache();
        };

        _btnRestartServer = MakeGridBtn("Restart Srv", AtelierButtonStyle.Amber, AtelierButtonIcon.Refresh);
        _btnReloadCsv = MakeGridBtn("Reload CSV", AtelierButtonStyle.Emerald, AtelierButtonIcon.Refresh);
        _btnCheckHealth = MakeGridBtn("Check /health", AtelierButtonStyle.Glass, AtelierButtonIcon.None);
        _btnForceStopGame = MakeGridBtn("Force Stop Game", AtelierButtonStyle.Crimson, AtelierButtonIcon.Stop);
        _btnRestartServer.Click += async (_, _) => await RunExclusiveAsync(async () =>
        {
            await StopServerCoreAsync();
            await StartServerCoreAsync((int)_numServerPort.Value);
        });
        _btnReloadCsv.Click += async (_, _) => await RunExclusiveAsync(ReloadServerConfigActionAsync);
        _btnCheckHealth.Click += async (_, _) => await RunSafeAsync(CheckHealthAsync, "CheckHealth");
        _btnForceStopGame.Click += async (_, _) => await RunExclusiveAsync(ForceStopGameAsync);
        var srvBtns = MakeUniformButtonGrid(2, _btnRestartServer, _btnReloadCsv, _btnCheckHealth, _btnForceStopGame);
        stack.Controls.AddRange([portRow, _chkSkipTutorial, _chkLowCpuBg, srvBtns]);

        page.Controls.Add(stack);
        return page;
    }

    private Panel BuildLogsTab()
    {
        var page = new Panel { Dock = DockStyle.Fill, BackColor = AtelierPalette.DrawerSolidBg };
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = S(38),
            ColumnCount = 3,
            RowCount = 1,
            BackColor = AtelierPalette.DrawerSolidBg,
            Padding = new Padding(0, 0, 0, S(6)),
            Margin = Padding.Empty
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(82)));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(76)));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _chkAutoScroll = new AtelierCheckBox
        {
            Text = "Auto-scroll",
            Checked = true,
            Dock = DockStyle.Fill,
            ScalePx = S,
            ForeColor = AtelierPalette.Mist,
            Margin = Padding.Empty
        };
        var btnClear = MakeGridBtn("Clear", AtelierButtonStyle.Subtle, AtelierButtonIcon.None);
        btnClear.Margin = new Padding(0, 0, S(6), 0);
        var btnCopy = MakeGridBtn("Copy", AtelierButtonStyle.Subtle, AtelierButtonIcon.None);
        btnCopy.Margin = Padding.Empty;
        btnClear.Click += (_, _) => GetActiveLogBox()?.Clear();
        btnCopy.Click += (_, _) =>
        {
            var box = GetActiveLogBox();
            if (box is not null && !string.IsNullOrEmpty(box.Text))
                Clipboard.SetText(box.Text);
        };
        bar.Controls.Add(_chkAutoScroll, 0, 0);
        bar.Controls.Add(btnClear, 1, 0);
        bar.Controls.Add(btnCopy, 2, 0);

        _tabLogs = new TabControl { Dock = DockStyle.Fill, Font = new Font(AtelierPalette.UiFamily, 8.6f) };
        _rtbServerLog = CreateLogBox();
        _rtbLauncherLog = CreateLogBox();
        _rtbFridaLog = CreateLogBox();

        _tabLogs.TabPages.Add(CreateLogTab("Server", _rtbServerLog));
        _tabLogs.TabPages.Add(CreateLogTab("Launcher / ADB", _rtbLauncherLog));
        if (!_isReleaseMode)
            _tabLogs.TabPages.Add(CreateLogTab("Frida", _rtbFridaLog));

        page.Controls.Add(_tabLogs);
        page.Controls.Add(bar);
        return page;
    }

    private Panel BuildDevToolsTab()
    {
        var page = MakeScrollableTabPage();
        var stack = MakeDrawerStack();

        stack.Controls.Add(MakeSectionHeader("Build & Master Tools"));
        var buildRow = MakeFixedRowTable(S(380), S(36));
        buildRow.ColumnCount = 2;
        buildRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buildRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        buildRow.Margin = new Padding(0, S(2), 0, S(8));

        var lblBuild = MakeInlineLabel("Build:");
        lblBuild.Dock = DockStyle.Fill;
        lblBuild.TextAlign = ContentAlignment.MiddleLeft;
        lblBuild.Margin = new Padding(0, 0, S(10), 0);

        _cmbBuildConfig = new AtelierDropdown
        {
            Dock = DockStyle.Fill,
            ScalePx = S,
            Font = new Font(AtelierPalette.UiFamily, 9.1f),
            Margin = Padding.Empty
        };
        _cmbBuildConfig.Items.AddRange(["Debug", "Release"]);
        _cmbBuildConfig.SelectedIndexChanged += (_, _) => SaveLauncherSettingsFromUi();
        buildRow.Controls.Add(lblBuild, 0, 0);
        buildRow.Controls.Add(_cmbBuildConfig, 1, 0);

        _btnRebuildServer = MakeGridBtn("Rebuild Server", AtelierButtonStyle.Blue, AtelierButtonIcon.Refresh);
        _btnSyncMaster = MakeGridBtn("Sync Master", AtelierButtonStyle.Amber, AtelierButtonIcon.Refresh);
        _btnBuildLoc = MakeGridBtn("Build Loc", AtelierButtonStyle.Emerald, AtelierButtonIcon.Refresh);
        var btnHandoff = MakeGridBtn("HANDOFF.md", AtelierButtonStyle.Subtle, AtelierButtonIcon.Folder);
        _btnRebuildServer.Click += async (_, _) => await RunExclusiveAsync(RebuildServerAsync);
        _btnSyncMaster.Click += async (_, _) => await RunExclusiveAsync(SyncMasterToClientAsync);
        _btnBuildLoc.Click += async (_, _) => await RunExclusiveAsync(BuildLocalizationAsync);
        btnHandoff.Click += (_, _) => OpenPathInShell(_settings.GetHandoffPath(_appRoot));
        var toolBtns = MakeUniformButtonGrid(2, _btnRebuildServer, _btnSyncMaster, _btnBuildLoc, btnHandoff);
        stack.Controls.AddRange([buildRow, toolBtns]);

        stack.Controls.Add(MakeSectionHeader("Legacy Frida Bridge (MuMu Root)"));
        _chkLegacyFrida = new AtelierCheckBox
        {
            Text = "Use Legacy Frida (MuMu Root)",
            Size = new Size(S(380), S(28)),
            ScalePx = S,
            ForeColor = AtelierPalette.GoldMid,
            Margin = new Padding(0, S(2), 0, S(6))
        };
        _chkLegacyFrida.CheckedChanged += (_, _) =>
        {
            if (_suppressSettingEvents) return;
            _settings.ConnectionMode = _chkLegacyFrida.Checked ? "LegacyFrida" : "PatchedApk";
            _settings.Save(_appRoot);
            if (_pnlLegacyFrida is not null) _pnlLegacyFrida.Visible = _chkLegacyFrida.Checked;
            UpdateUiState();
        };

        _pnlLegacyFrida = new Panel { Size = new Size(S(380), S(200)), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = AtelierPalette.DrawerSolidBg, Margin = Padding.Empty };
        var fHost = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = AtelierPalette.DrawerSolidBg,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        var inputGrid = new TableLayoutPanel
        {
            Size = new Size(S(380), S(60)),
            ColumnCount = 3,
            RowCount = 2,
            BackColor = AtelierPalette.DrawerSolidBg,
            Margin = new Padding(0, 0, 0, S(8)),
            Padding = Padding.Empty
        };
        for (int c = 0; c < 3; c++)
            inputGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333f));
        inputGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(22)));
        inputGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));

        inputGrid.Controls.Add(new Label { Text = "VM Index", ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8f), Dock = DockStyle.Fill, TextAlign = ContentAlignment.BottomLeft }, 0, 0);
        inputGrid.Controls.Add(new Label { Text = "Frida Port", ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8f), Dock = DockStyle.Fill, TextAlign = ContentAlignment.BottomLeft }, 1, 0);
        inputGrid.Controls.Add(new Label { Text = "Python Exe", ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8f), Dock = DockStyle.Fill, TextAlign = ContentAlignment.BottomLeft }, 2, 0);

        _numVmIndex = new AtelierNumericBox { Minimum = 0, Maximum = 15, Value = 1, Dock = DockStyle.Fill, ScalePx = S, Margin = new Padding(0, S(2), S(6), 0) };
        _numVmIndex.ValueChanged += (_, _) => SaveLauncherSettingsFromUi();
        _numFridaPort = new AtelierNumericBox { Minimum = 1024, Maximum = 65535, Value = 27042, Dock = DockStyle.Fill, ScalePx = S, Margin = new Padding(0, S(2), S(6), 0) };
        _numFridaPort.ValueChanged += (_, _) => SaveLauncherSettingsFromUi();
        _txtPythonExe = new AtelierTextBox { Text = "python", Dock = DockStyle.Fill, ScalePx = S, Margin = new Padding(0, S(2), 0, 0) };
        _txtPythonExe.Leave += (_, _) => SaveLauncherSettingsFromUi();
        inputGrid.Controls.Add(_numVmIndex, 0, 1);
        inputGrid.Controls.Add(_numFridaPort, 1, 1);
        inputGrid.Controls.Add(_txtPythonExe, 2, 1);

        _btnAutoDetectMuMu = MakeGridBtn("MuMu Info", AtelierButtonStyle.Glass, AtelierButtonIcon.None);
        _btnLaunchMuMu = MakeGridBtn("Open MuMu", AtelierButtonStyle.Glass, AtelierButtonIcon.Play);
        _btnSetupBridge = MakeGridBtn("Setup Frida", AtelierButtonStyle.Emerald, AtelierButtonIcon.Shield);
        _btnSpawnHook = MakeGridBtn("Spawn + Hook", AtelierButtonStyle.Blue, AtelierButtonIcon.Play);
        _btnAttachHook = MakeGridBtn("Attach", AtelierButtonStyle.Glass, AtelierButtonIcon.None);
        _btnStopHook = MakeGridBtn("Stop Hook", AtelierButtonStyle.Amber, AtelierButtonIcon.Stop);

        _btnAutoDetectMuMu.Click += async (_, _) => await RunExclusiveAsync(AutoDetectMuMuAsync);
        _btnLaunchMuMu.Click += async (_, _) => await RunExclusiveAsync(LaunchMuMuAsync);
        _btnSetupBridge.Click += async (_, _) => await RunExclusiveAsync(() => SetupFridaBridgeCoreAsync((int)_numServerPort.Value, (int)_numFridaPort.Value));
        _btnSpawnHook.Click += async (_, _) => await RunExclusiveAsync(() => StartFridaHookAsync(attach: false));
        _btnAttachHook.Click += async (_, _) => await RunExclusiveAsync(() => StartFridaHookAsync(attach: true));
        _btnStopHook.Click += async (_, _) => await RunExclusiveAsync(StopFridaCoreAsync);

        fHost.Controls.Add(inputGrid);
        fHost.Controls.Add(MakeUniformButtonGrid(2, _btnAutoDetectMuMu, _btnLaunchMuMu, _btnSetupBridge, _btnSpawnHook, _btnAttachHook, _btnStopHook));
        _pnlLegacyFrida.Controls.Add(fHost);
        stack.Controls.AddRange([_chkLegacyFrida, _pnlLegacyFrida]);

        page.Controls.Add(stack);
        return page;
    }

    private static Panel MakeScrollableTabPage() => new()
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        BackColor = AtelierPalette.DrawerSolidBg
    };

    private static FlowLayoutPanel MakeDrawerStack() => new()
    {
        Dock = DockStyle.Top,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(0, 0, 4, 12),
        BackColor = AtelierPalette.DrawerSolidBg
    };

    private Label MakeSectionHeader(string text)
    {
        var lbl = new Label
        {
            Text = text.ToUpperInvariant(),
            UseMnemonic = false,
            AutoSize = false,
            Width = S(380),
            Height = S(24),
            ForeColor = AtelierPalette.GoldMid,
            Font = new Font(AtelierPalette.UiFamily, 7.8f, FontStyle.Bold),
            Margin = new Padding(0, S(12), 0, S(5))
        };
        lbl.Paint += (_, pe) =>
        {
            using var p = new Pen(Color.FromArgb(55, 216, 168, 90), 1f);
            pe.Graphics.DrawLine(p, 0, lbl.Height - 2, lbl.Width, lbl.Height - 2);
        };
        return lbl;
    }

    private Label MakeMutedLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(S(380), 0),
        ForeColor = AtelierPalette.Mist,
        Font = new Font(AtelierPalette.UiFamily, 8.6f),
        Margin = new Padding(0, S(2), 0, S(6))
    };

    private Label MakeInlineLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = AtelierPalette.Mist,
        Font = new Font(AtelierPalette.UiFamily, 8.8f),
        Margin = new Padding(0, S(5), S(6), 0)
    };

    private static TableLayoutPanel MakeFixedRowTable(int width, int height)
    {
        var tbl = new TableLayoutPanel
        {
            Size = new Size(width, height),
            RowCount = 1,
            BackColor = AtelierPalette.DrawerSolidBg,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        tbl.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        return tbl;
    }

    private TableLayoutPanel MakeUniformButtonGrid(int cols, params AtelierButton[] buttons)
    {
        int rows = (buttons.Length + cols - 1) / cols;
        var grid = new TableLayoutPanel
        {
            Size = new Size(S(380), rows * S(39)),
            ColumnCount = cols,
            RowCount = rows,
            BackColor = AtelierPalette.DrawerSolidBg,
            Margin = new Padding(0, S(2), 0, S(6)),
            Padding = Padding.Empty
        };
        for (int c = 0; c < cols; c++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cols));
        for (int r = 0; r < rows; r++)
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(39)));

        for (int i = 0; i < buttons.Length; i++)
        {
            int c = i % cols;
            int r = i / cols;
            var btn = buttons[i];
            btn.Dock = DockStyle.Fill;
            btn.Margin = new Padding(0, 0, c < cols - 1 ? S(7) : 0, r < rows - 1 ? S(6) : S(2));
            grid.Controls.Add(btn, c, r);
        }
        return grid;
    }

    private AtelierButton MakeGridBtn(string text, AtelierButtonStyle style, AtelierButtonIcon icon) => new()
    {
        Text = text,
        Style = style,
        VectorIcon = icon,
        Dock = DockStyle.Fill,
        CornerRadius = S(8),
        BackColor = AtelierPalette.DrawerSolidBg,
        Font = new Font(AtelierPalette.UiFamily, 8.6f, FontStyle.Bold)
    };

    private AtelierButton MakeDrawerBtn(string text, AtelierButtonStyle style, AtelierButtonIcon icon, int height = 36) => new()
    {
        Text = text,
        Style = style,
        VectorIcon = icon,
        Size = new Size(S(380), S(height)),
        CornerRadius = S(9),
        BackColor = AtelierPalette.DrawerSolidBg,
        Font = new Font(AtelierPalette.UiFamily, 9.1f, FontStyle.Bold),
        Margin = new Padding(0, S(2), 0, S(7))
    };

    private static RichTextBox CreateLogBox() => new()
    {
        Dock = DockStyle.Fill,
        BackColor = Color.FromArgb(14, 17, 26),
        ForeColor = AtelierPalette.Parchment,
        Font = new Font("Consolas", 8.8f),
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        WordWrap = false,
        DetectUrls = false,
        HideSelection = false
    };

    private static TabPage CreateLogTab(string title, RichTextBox box)
    {
        var page = new TabPage(title) { BackColor = Color.FromArgb(14, 17, 26), Padding = new Padding(2) };
        page.Controls.Add(box);
        return page;
    }

    private RichTextBox? GetActiveLogBox() => _tabLogs?.SelectedTab?.Controls.OfType<RichTextBox>().FirstOrDefault();

    #endregion
}
