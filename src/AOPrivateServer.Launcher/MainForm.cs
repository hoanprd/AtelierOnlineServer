using System.Diagnostics;
using AOPrivateServer.Launcher.Controls;
using AOPrivateServer.Launcher.Models;
using AOPrivateServer.Launcher.Services;
using AOPrivateServer.Launcher.Theme;

namespace AOPrivateServer.Launcher;

/// <summary>
/// A25-inspired frameless WinForms control center for AOOfflineServer (.NET 9):
/// - Full-bleed 2.5D parallax Season 2 Title background (B1), official HD logo, dust motes & Blue Puni mascot (M1)
/// - Streamlined main dock: Account Pill (+ New / Popover), Status strip, ☰ Menu, ⚙ Settings, Server Toggle & Hero PLAY (A2)
/// - Right-side SlideDrawerPanel housing Game & Data, Updates, Settings, Logs, and Dev Tools (Dev Mode only)
/// </summary>
public sealed class MainForm : Form
{
    private const int MaxLogLines = 2500;
    private const int TrimToLogLines = 1800;

    private static readonly string[] LanguageModes = ["en", "jp"];

    private readonly string _appRoot;
    private readonly bool _isReleaseMode;
    private readonly LauncherSettings _settings;
    private readonly MuMuAdbService _mumuAdb = new();
    private readonly UniversalEmulatorService _emu = new();
    private readonly BundlePackService _bundleSvc = new();
    private readonly DatabaseManagerService _dbMgr = new();
    private readonly PatchService _patchSvc = new();
    private readonly ThemeAssets _theme = new();
    private readonly string? _postUpdateVersion;
    private readonly string? _captureUiDir;
    private readonly SemaphoreSlim _opLock = new(1, 1);

    private ManagedProcess? _serverProcess;
    private ManagedProcess? _fridaProcess;
    private bool _bridgeReady;
    private string _bridgeInfo = "Disconnected";
    private string? _activeGameSerial;
    private string? _availableUpdateVersion;
    private bool _suppressSettingEvents;
    private bool _isClosing;
    private bool _shutdownCompleted;
    private List<EmulatorDeviceInfo> _devices = [];
    private List<LauncherAccountInfo> _accounts = [];
    private long _activeAccountId;

    // Core Visual Layers
    private AtelierHeroCanvas _hero = null!;
    private SlideDrawerPanel _drawer = null!;
    private AccountPopoverPanel _popover = null!;

    // Drawer Controls: Game & Data
    private Label _lblBundleSummary = null!;
    private ProgressBar _prgBundle = null!;
    private AtelierButton _btnImportBundle = null!;
    private AtelierButton _btnInstallApk = null!;
    private AtelierButton _btnClearPrefs = null!;
    private AtelierButton _btnBackupDb = null!;
    private AtelierButton _btnRestoreDb = null!;
    private Label _lblDbSummary = null!;

    // Drawer Controls: Updates
    private Label _lblUpdateCurrent = null!;
    private Label _lblUpdateFeed = null!;
    private AtelierButton _btnCheckUpdate = null!;
    private AtelierButton _btnApplyPatch = null!;

    // Drawer Controls: Settings
    private AtelierDropdown _cmbLanguage = null!;
    private AtelierDropdown _cmbDevices = null!;
    private AtelierButton _btnScanDevices = null!;
    private AtelierTextBox _txtAdbSerial = null!;
    private AtelierButton _btnConnectManual = null!;
    private AtelierButton _btnLanMode = null!;
    private AtelierButton _btnEditPaths = null!;
    private AtelierNumericBox _numServerPort = null!;
    private AtelierCheckBox _chkSkipTutorial = null!;
    private AtelierButton _btnRestartServer = null!;
    private AtelierButton _btnReloadCsv = null!;
    private AtelierButton _btnCheckHealth = null!;
    private AtelierButton _btnForceStopGame = null!;

    // Drawer Controls: Logs
    private TabControl _tabLogs = null!;
    private RichTextBox _rtbServerLog = null!;
    private RichTextBox _rtbLauncherLog = null!;
    private RichTextBox _rtbFridaLog = null!;
    private AtelierCheckBox _chkAutoScroll = null!;

    // Drawer Controls: Dev Tools (only when !_isReleaseMode)
    private AtelierDropdown? _cmbBuildConfig;
    private AtelierButton? _btnRebuildServer;
    private AtelierButton? _btnSyncMaster;
    private AtelierButton? _btnBuildLoc;
    private AtelierCheckBox? _chkLegacyFrida;
    private Panel? _pnlLegacyFrida;
    private AtelierNumericBox? _numVmIndex;
    private AtelierNumericBox? _numFridaPort;
    private AtelierTextBox? _txtPythonExe;
    private AtelierButton? _btnAutoDetectMuMu;
    private AtelierButton? _btnLaunchMuMu;
    private AtelierButton? _btnSetupBridge;
    private AtelierButton? _btnSpawnHook;
    private AtelierButton? _btnAttachHook;
    private AtelierButton? _btnStopHook;

    private readonly System.Windows.Forms.Timer _uiTimer;

    private int S(int px) => LogicalToDeviceUnits(px);

    public MainForm(string? postUpdateVersion = null, string? captureUiDir = null)
    {
        _postUpdateVersion = postUpdateVersion;
        _captureUiDir = captureUiDir;
        _appRoot = LauncherSettings.FindRepoRoot();
        _settings = LauncherSettings.Load(_appRoot);
        _isReleaseMode = _settings.IsReleaseMode(_appRoot);

        InitializeLayout();
        LoadSettingsIntoUi();
        RefreshBundleStatus();
        RefreshVersionBadge();
        RefreshAccountsUi();
        UpdateUiState();

        _uiTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        _uiTimer.Tick += (_, _) =>
        {
            UpdateUiState();
            RefreshAccountsUi(silent: true);
        };
        _uiTimer.Start();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Allow taskbar minimize/restore on frameless window
            cp.Style |= 0x20000; // WS_MINIMIZEBOX
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == (int)Program.WmShowMe)
        {
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Show();
            BringToFront();
            Activate();
        }
        base.WndProc(ref m);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyRoundedWindowRegion();

        var cfg = _settings.ReadServerAppConfig(_appRoot);
        AppendLauncherLog($"[Init] Mode      : {(_isReleaseMode ? "Release Player Mode" : "Dev Repo Mode")}", Color.LightSkyBlue);
        AppendLauncherLog($"[Init] App Root  : {_appRoot}", AtelierPalette.Mist);
        AppendLauncherLog($"[Init] Server Exe: {_settings.GetServerExePath(_appRoot)}", AtelierPalette.Mist);
        AppendLauncherLog($"[Init] Save DB   : {cfg.DatabaseFullPath}", AtelierPalette.Mist);
        AppendLauncherLog($"[Init] ADB Tool  : {_settings.ResolveAdbExePath(_appRoot)}", AtelierPalette.Mist);

        if (!string.IsNullOrWhiteSpace(_postUpdateVersion))
        {
            _patchSvc.CleanupStaging(_appRoot);
            AppendLauncherLog(Loc.F("LNC_UPD_POST_OK_LOG", "[Update OK] Successfully updated to v{0}!", _postUpdateVersion), AtelierPalette.EmeraldBright);
            RefreshVersionBadge();
            RefreshBundleStatus();
        }

        // Automated UI capture mode for verification scripts (skips blocking dialogs)
        if (!string.IsNullOrWhiteSpace(_captureUiDir))
        {
            try
            {
                await Task.Delay(600);
                await RunCaptureUiShowcaseAsync(_captureUiDir);
            }
            catch (Exception ex)
            {
                try
                {
                    Directory.CreateDirectory(_captureUiDir);
                    File.WriteAllText(Path.Combine(_captureUiDir, "_capture_error.txt"), ex.ToString());
                }
                catch { }
            }
            _shutdownCompleted = true;
            Close();
            return;
        }

        // Mandatory onboarding when no accounts exist yet
        if (_accounts.Count == 0)
        {
            var ok = await EnsureAtLeastOneAccountAsync(isMandatory: true);
            if (!ok)
            {
                _shutdownCompleted = true;
                Close();
                return;
            }
        }

        // Friendly reminder in Release mode if bundle pack has not been imported yet
        if (_isReleaseMode)
        {
            var status = _bundleSvc.Inspect(_appRoot, cfg.CacheFullPath, cfg.CustomBundlesFullPath, cfg.EnObbFullPath, cfg.MasterFullPath, cfg.SpawnListFullPath);
            if (!status.IsReady)
            {
                var nearby = _bundleSvc.FindNearbyPacks(_appRoot);
                var hint = nearby.Count > 0
                    ? Loc.F("LNC_BUNDLE_PROMPT_NEARBY", "\n\nFound bundle pack next to Launcher:\n{0}", nearby[0])
                    : string.Empty;
                var ans = MessageBox.Show(
                    this,
                    Loc.F("LNC_BUNDLE_PROMPT_MSG", "Server bundle data is not imported yet.{0}\n\nSelect AO_BundlePack.zip to import now?", hint),
                    Loc.T("LNC_BUNDLE_PROMPT_TITLE", "Import Bundle Data"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (ans == DialogResult.Yes)
                {
                    await RunExclusiveAsync(() => ImportBundlePackInteractiveAsync(nearby.FirstOrDefault()));
                }
            }
        }

        // Silent background emulator scan so status strip & device list are ready immediately
        _ = RunExclusiveAsync(ScanDevicesAsync);
    }

    private void InitializeLayout()
    {
        Text = _isReleaseMode
            ? Loc.T("LNC_APP_TITLE_RELEASE", "Atelier Online Offline — Launcher (v3.15.3)")
            : Loc.T("LNC_APP_TITLE_DEV", "AO Offline Server Launcher — Dev Mode (v3.15.3)");
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        Icon = AppIconHelper.GetAppIcon();
        BackColor = AtelierPalette.DeepIndigo;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 9.2f);
        DoubleBuffered = true;
        KeyPreview = true;

        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = new Size(Math.Min(S(1160), wa.Width - S(32)), Math.Min(S(660), wa.Height - S(32)));
        MinimumSize = new Size(Math.Min(S(960), wa.Width - S(40)), Math.Min(S(560), wa.Height - S(40)));
        StartPosition = FormStartPosition.CenterScreen;

        _hero = new AtelierHeroCanvas(_theme)
        {
            Dock = DockStyle.Fill,
            ScalePx = S
        };
        _hero.State.IsReleaseMode = _isReleaseMode;
        _hero.HotspotClicked += OnHeroHotspotClicked;
        _hero.BackgroundClicked += CloseOverlays;

        _drawer = new SlideDrawerPanel(S, logicalWidth: 440);
        _drawer.CloseRequested += CloseOverlays;
        _drawer.AddTab("game", "Game & Data", BuildGameDataTab());
        _drawer.AddTab("updates", "Updates", BuildUpdatesTab());
        _drawer.AddTab("settings", "Settings", BuildSettingsTab());
        _drawer.AddTab("logs", "Logs", BuildLogsTab());
        if (!_isReleaseMode)
            _drawer.AddTab("dev", "Dev Tools", BuildDevToolsTab());

        _popover = new AccountPopoverPanel(S);
        _popover.AccountSelected += async acc =>
        {
            CloseOverlays();
            if (acc.Id != _activeAccountId)
                await RunExclusiveAsync(() => SwitchActiveAccountAsync(acc));
        };
        _popover.NewAccountRequested += async () =>
        {
            CloseOverlays();
            await RunExclusiveAsync(() => EnsureAtLeastOneAccountAsync(isMandatory: false));
        };
        _popover.ImportSaveRequested += async () =>
        {
            CloseOverlays();
            await RunExclusiveAsync(ImportSaveFileDialogAsync);
        };
        _popover.ExportSaveRequested += () =>
        {
            CloseOverlays();
            ExportActiveAccountJson();
        };
        _popover.RenameRequested += async () =>
        {
            CloseOverlays();
            await RunExclusiveAsync(RenameActiveAccountAsync);
        };
        _popover.ResetRequested += async () =>
        {
            CloseOverlays();
            await RunExclusiveAsync(ResetActiveAccountAsync);
        };
        _popover.DeleteRequested += async () =>
        {
            CloseOverlays();
            await RunExclusiveAsync(DeleteActiveAccountAsync);
        };

        Controls.Add(_popover);
        Controls.Add(_drawer);
        Controls.Add(_hero);
        _hero.SendToBack();

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
                CloseOverlays();
        };
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ApplyRoundedWindowRegion();
        _drawer?.RepositionForParentResize();
        if (_popover is not null && _popover.Visible && _hero is not null)
            _popover.ShowImmediate(_popover.ComputeTargetBounds(_hero.AccountPillBounds));
        _hero?.InvalidateFrozenBackdrop();
    }

    private void ApplyRoundedWindowRegion()
    {
        if (Width <= 10 || Height <= 10) return;
        using var path = AtelierPalette.CreateRoundedRect(new RectangleF(0, 0, Width, Height), S(14));
        Region?.Dispose();
        Region = new Region(path);
    }

    private void CloseOverlays()
    {
        _cmbLanguage?.CloseDropDown();
        _cmbDevices?.CloseDropDown();
        _cmbBuildConfig?.CloseDropDown();

        if (_drawer.IsOpen && _drawer.Visible)
        {
            var snap = _drawer.CaptureVisibleSnapshotPArgb();
            var rect = _drawer.Bounds;
            _drawer.HideImmediate();
            _hero.BeginDrawerCloseTransition(snap, rect);
            return;
        }
        if (_popover.Visible)
        {
            var snap = _popover.CaptureVisibleSnapshotPArgb();
            var rect = _popover.Bounds;
            _popover.HideImmediate();
            _hero.BeginPopoverCloseTransition(snap, rect);
            return;
        }
        _hero.CancelOverlayImmediately();
    }

    private void OpenDrawerTab(string key)
    {
        _cmbLanguage?.CloseDropDown();
        _cmbDevices?.CloseDropDown();
        _cmbBuildConfig?.CloseDropDown();

        if (_drawer.IsOpen && _drawer.Visible)
        {
            _drawer.SelectTab(key);
            return;
        }
        if (_popover.Visible)
            _popover.HideImmediate();

        var targetRect = _drawer.ComputeTargetBounds(ClientSize);
        var snap = _drawer.PrepareAndCaptureSnapshotPArgb(key, targetRect);
        _hero.BeginDrawerOpenTransition(snap, targetRect, () =>
        {
            if (!IsDisposed) _drawer.ShowImmediate(targetRect);
        });
    }

    private void ToggleAccountPopover()
    {
        if (_popover.Visible)
        {
            CloseOverlays();
            return;
        }
        if (_drawer.IsOpen)
            _drawer.HideImmediate();

        _popover.BindAccounts(_accounts, _activeAccountId);
        var targetRect = _popover.ComputeTargetBounds(_hero.AccountPillBounds);
        var snap = _popover.PrepareAndCaptureSnapshotPArgb(targetRect);
        _hero.BeginPopoverOpenTransition(snap, targetRect, () =>
        {
            if (!IsDisposed) _popover.ShowImmediate(targetRect);
        });
    }

    private async void OnHeroHotspotClicked(HeroHotspot spot)
    {
        switch (spot)
        {
            case HeroHotspot.MinButton:
                WindowState = FormWindowState.Minimized;
                break;
            case HeroHotspot.CloseButton:
                Close();
                break;
            case HeroHotspot.UpdatesLink:
            case HeroHotspot.VersionTag:
                OpenDrawerTab("updates");
                break;
            case HeroHotspot.LogsLink:
                OpenDrawerTab("logs");
                break;
            case HeroHotspot.MenuButton:
                OpenDrawerTab("game");
                break;
            case HeroHotspot.SettingsButton:
                OpenDrawerTab("settings");
                break;
            case HeroHotspot.AccountPill:
                ToggleAccountPopover();
                break;
            case HeroHotspot.NewAccountLink:
                await RunExclusiveAsync(() => EnsureAtLeastOneAccountAsync(isMandatory: false));
                break;
            case HeroHotspot.StatusStrip:
                if (_isReleaseMode && !_hero.State.BundlesReady)
                    OpenDrawerTab("game");
                else
                    OpenDrawerTab("settings");
                break;
            case HeroHotspot.ServerButton:
                // A2: Separate Server start/stop button right on main dock!
                await RunExclusiveAsync(async () =>
                {
                    if (_serverProcess?.IsRunning == true)
                        await StopServerCoreAsync();
                    else
                        await StartServerCoreAsync((int)_numServerPort.Value);
                });
                break;
            case HeroHotspot.PlayHeroButton:
                await OnPlayHeroClickedAsync();
                break;
        }
    }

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
            Size = new Size(S(380), S(36)),
            ScalePx = S,
            Font = new Font(AtelierPalette.UiFamily, 9.4f),
            Margin = new Padding(0, S(4), 0, S(8))
        };
        _cmbLanguage.Items.AddRange([
            Loc.T("LNC_LANG_OPT_EN", "English"),
            Loc.T("LNC_LANG_OPT_JP", "日本語 (Japanese)")
        ]);
        _cmbLanguage.SelectionChangeCommitted += async (_, _) => await OnLanguageSelectionChangedAsync();
        stack.Controls.Add(_cmbLanguage);

        stack.Controls.Add(MakeSectionHeader("Emulator / Android Device"));
        _cmbDevices = new AtelierDropdown
        {
            Size = new Size(S(380), S(36)),
            ScalePx = S,
            PlaceholderText = "No emulator detected — click Scan",
            Font = new Font(AtelierPalette.UiFamily, 8.9f),
            Margin = new Padding(0, S(2), 0, S(8))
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
        _btnScanDevices.Click += async (_, _) => await RunExclusiveAsync(ScanDevicesAsync);
        _btnLanMode = MakeGridBtn("LAN / Phone", AtelierButtonStyle.Blue, AtelierButtonIcon.None);
        _btnLanMode.Click += async (_, _) => await RunExclusiveAsync(ConfigureLanModeDialogAsync);
        _btnEditPaths = MakeGridBtn("Paths & Feed", AtelierButtonStyle.Glass, AtelierButtonIcon.Settings);
        _btnEditPaths.Click += (_, _) => ShowPathsDialog();
        var devBtns = MakeUniformButtonGrid(3, _btnScanDevices, _btnLanMode, _btnEditPaths);

        var adbRow = MakeFixedRowTable(S(380), S(36));
        adbRow.ColumnCount = 3;
        adbRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        adbRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        adbRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(112)));
        adbRow.Margin = new Padding(0, S(4), 0, S(6));

        var lblAdb = MakeInlineLabel("ADB:");
        lblAdb.Dock = DockStyle.Fill;
        lblAdb.TextAlign = ContentAlignment.MiddleLeft;
        lblAdb.Margin = new Padding(0, 0, S(8), 0);

        _txtAdbSerial = new AtelierTextBox
        {
            Text = "127.0.0.1:16416",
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
        var portRow = MakeFixedRowTable(S(380), S(36));
        portRow.ColumnCount = 3;
        portRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        portRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(132)));
        portRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        portRow.Margin = new Padding(0, S(2), 0, S(6));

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
            Size = new Size(S(380), S(28)),
            ScalePx = S,
            ForeColor = AtelierPalette.Parchment,
            Margin = new Padding(0, S(4), 0, S(8))
        };
        _chkSkipTutorial.CheckedChanged += (_, _) => SaveAppSettingsFromUi();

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
        _btnCheckHealth.Click += async (_, _) => await CheckHealthAsync();
        _btnForceStopGame.Click += async (_, _) => await RunExclusiveAsync(ForceStopGameAsync);
        var srvBtns = MakeUniformButtonGrid(2, _btnRestartServer, _btnReloadCsv, _btnCheckHealth, _btnForceStopGame);
        stack.Controls.AddRange([portRow, _chkSkipTutorial, srvBtns]);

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

    #region Settings & UI State Sync

    private void LoadSettingsIntoUi()
    {
        _suppressSettingEvents = true;
        try
        {
            var appCfg = _settings.ReadServerAppConfig(_appRoot);
            _numServerPort.Value = Math.Clamp(appCfg.ListenPort, (int)_numServerPort.Minimum, (int)_numServerPort.Maximum);
            _chkSkipTutorial.Checked = appCfg.SkipForceTutorial;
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

    private void RefreshBundleStatus()
    {
        if (IsDisposed) return;
        var cfg = _settings.ReadServerAppConfig(_appRoot);
        var st = _bundleSvc.Inspect(_appRoot, cfg.CacheFullPath, cfg.CustomBundlesFullPath, cfg.EnObbFullPath, cfg.MasterFullPath, cfg.SpawnListFullPath);
        _lblBundleSummary.Text = st.Summary;
        _lblBundleSummary.ForeColor = st.IsReady ? AtelierPalette.EmeraldBright : AtelierPalette.GoldMid;
        _hero.State.BundlesReady = st.IsReady;
        UpdateUiState();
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

    private void RefreshAccountsUi(bool silent = false)
    {
        if (IsDisposed) return;
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        var (activeId, accounts) = _dbMgr.ListAccounts(dbPath);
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

            var info = _dbMgr.Inspect(dbPath);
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

    private async Task RunExclusiveAsync(Func<Task> action)
    {
        if (!await _opLock.WaitAsync(0))
        {
            AppendLauncherLog("[Launcher] Another operation is running — please wait.", Color.Gold);
            return;
        }
        _hero.State.Busy = true;
        SetActionButtonsEnabled(false);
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
            _opLock.Release();
            if (!IsDisposed)
            {
                SetActionButtonsEnabled(true);
                RefreshBundleStatus();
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
            await RunExclusiveAsync(() => ImportBundlePackInteractiveAsync(_bundleSvc.FindNearbyPacks(_appRoot).FirstOrDefault()));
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

            if (_devices.Count == 0)
                await ScanDevicesAsync();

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
                if (!string.IsNullOrEmpty(installedLang)
                    && !string.Equals(installedLang, targetGameLang, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(targetApk)
                    && string.Equals(Path.GetFileName(targetApk), expectedName, StringComparison.OrdinalIgnoreCase))
                {
                    AppendLauncherLog($"[APK] Syncing APK lang {installedLang} -> {targetGameLang}...", Color.LightSkyBlue);
                    await _emu.ForceStopGameAsync(adb, serial, _settings.PackageName);
                    if (!await InstallApkCoreAsync(adb, serial, targetApk, targetGameLang)) return;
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
                AppendLauncherLog($"[Game] {launch.Message}", AtelierPalette.EmeraldBright);
            }
            else
            {
                AppendLauncherLog($"[Game ERR] {launch.Message}", AtelierPalette.CrimsonBright);
            }
            UpdateUiState();
        });
    }

    private async Task StopAllProcessesAsync(bool stopGameOnAdb)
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
            RefreshBundleStatus();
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
                catch { }
                finally { existing.Dispose(); }
            }
        }

        var workDir = _settings.GetServerWorkDir(_appRoot);
        AppendLauncherLog($"[Server] Starting {exePath}...", Color.LightSkyBlue);
        _serverProcess = ManagedProcess.Start(
            "AOOfflineServer",
            exePath,
            string.Empty,
            workDir,
            extraEnvironment: new Dictionary<string, string>
            {
                ["DOTNET_ENVIRONMENT"] = _isReleaseMode ? "Production" : "Development",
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
        _serverProcess = null;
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
                finally { try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { } }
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
        RefreshBundleStatus();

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
            if (apkNeedsSwap)
            {
                var adb = _settings.ResolveAdbExePath(_appRoot);
                var targetApk = _settings.GetBundledApkPath(_appRoot, newGameLang);
                var targetSerial = _txtAdbSerial.Text.Trim();
                if (File.Exists(targetApk)
                    && string.Equals(Path.GetFileName(targetApk), expectedApkName, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(targetSerial) && File.Exists(adb) && _devices.Count > 0)
                {
                    await InstallApkCoreAsync(adb, targetSerial, targetApk, newGameLang);
                }
            }
            _settings.Language = selectedMode;
            _settings.Save(_appRoot);
            _settings.WriteServerLanguage(_appRoot, newGameLang);
            _shutdownCompleted = true;
            Program.RequestRestartOnExit();
            SafeUi(Close);
        });
    }

    #endregion

    #region Universal Emulator & Legacy Frida

    private async Task ScanDevicesAsync()
    {
        var adb = _settings.ResolveAdbExePath(_appRoot);
        AppendLauncherLog($"[ADB] Scanning devices via {adb} ...", Color.LightSkyBlue);
        var found = await _emu.DiscoverDevicesAsync(adb, _settings.MuMuManagerPath, _settings.PackageName, m => AppendLauncherLog(m, AtelierPalette.Mist));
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
            var (stillRunning, _) = await _emu.IsGameRunningAsync(adb, _activeGameSerial, _settings.PackageName);
            if (!stillRunning) _activeGameSerial = null;
        }
        UpdateUiState();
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
        if (res.Ok) await ScanDevicesAsync();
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
        await InstallApkCoreAsync(_settings.ResolveAdbExePath(_appRoot), serial, apkPath, gameLang);
        await ScanDevicesAsync();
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

    private async Task ImportPackagesCoreAsync(List<LauncherSavePackage> pkgs, string dbPath, bool serverUp, int port)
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
            await _mumuAdb.ClearClientPlayerPrefsAsync(adb, serial, _settings.PackageName);
        else if (_bridgeReady)
            await _emu.ClearClientPrefsNoRootAsync(adb, serial, _settings.PackageName);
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

    #region Dialogs, Logging & Visual Showcase Capture

    private string? PromptTextDialog(string title, string prompt, string defaultValue)
    {
        using var dlg = new Form
        {
            Text = title, AutoScaleMode = AutoScaleMode.None, Icon = AppIconHelper.GetAppIcon(),
            StartPosition = FormStartPosition.CenterParent, BackColor = AtelierPalette.DeepIndigo,
            ForeColor = AtelierPalette.Parchment, Font = new Font(AtelierPalette.UiFamily, 9.5f),
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ClientSize = new Size(S(460), S(178))
        };
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(16)), ColumnCount = 1, RowCount = 3 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var txt = new AtelierTextBox { Dock = DockStyle.Top, Text = defaultValue, Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(0, S(8), 0, S(8)) };
        var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var ok = new AtelierButton { Text = "Save", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(96), S(34)), CornerRadius = 17, Margin = new Padding(S(6), 0, 0, 0) };
        var cancel = new AtelierButton { Text = "Cancel", Style = AtelierButtonStyle.Glass, Size = new Size(S(92), S(34)), CornerRadius = 17 };
        ok.Click += (_, _) => dlg.DialogResult = DialogResult.OK;
        cancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btns.Controls.AddRange([ok, cancel]);
        panel.Controls.Add(new Label { Text = prompt, AutoSize = true, ForeColor = AtelierPalette.Mist }, 0, 0);
        panel.Controls.Add(txt, 0, 1);
        panel.Controls.Add(btns, 0, 2);
        dlg.Controls.Add(panel);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;
        return dlg.ShowDialog(this) == DialogResult.OK ? txt.Text.Trim() : null;
    }

    private async Task ConfigureLanModeDialogAsync()
    {
        var ips = UniversalEmulatorService.GetLocalLanIpv4Addresses();
        int port = (int)_numServerPort.Value;
        var suggestedIp = !string.IsNullOrWhiteSpace(_settings.LanServerIp) ? _settings.LanServerIp : (ips.FirstOrDefault() ?? "192.168.1.10");

        using var dlg = new Form
        {
            Text = "LAN / Real Android Phone Mode", AutoScaleMode = AutoScaleMode.None, Icon = AppIconHelper.GetAppIcon(),
            StartPosition = FormStartPosition.CenterParent, BackColor = AtelierPalette.DeepIndigo,
            ForeColor = AtelierPalette.Parchment, Font = new Font(AtelierPalette.UiFamily, 9.5f),
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ClientSize = new Size(S(560), S(286))
        };
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(16)), ColumnCount = 1, RowCount = 4 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.Controls.Add(new Label { Text = $"Detected PC LAN IP(s): {(ips.Count > 0 ? string.Join(", ", ips) : "(unknown)")}\nEnsure Windows Firewall allows TCP Port {port}.", AutoSize = true, ForeColor = AtelierPalette.Mist }, 0, 0);
        var txtUrl = new AtelierTextBox { Dock = DockStyle.Top, Text = $"http://{suggestedIp}:{port}", Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(0, S(10), 0, S(10)) };
        panel.Controls.Add(txtUrl, 0, 1);
        panel.Controls.Add(new Label { Text = "Or place 'ao_server_url.txt' manually inside:\n/sdcard/Android/data/jp.nhnpa.SJAO/files/ao_server_url.txt", AutoSize = true, ForeColor = AtelierPalette.GoldLight, Font = new Font(AtelierPalette.UiFamily, 8.8f) }, 0, 2);
        var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = true };
        var btnPush = new AtelierButton { Text = "Push URL to Device", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(154), S(34)), CornerRadius = 17, Margin = new Padding(S(6), 0, 0, 0) };
        var btnReset = new AtelierButton { Text = "Reset ADB Reverse", Style = AtelierButtonStyle.Amber, Size = new Size(S(142), S(34)), CornerRadius = 17, Margin = new Padding(S(6), 0, 0, 0) };
        var btnClose = new AtelierButton { Text = "Close", Style = AtelierButtonStyle.Glass, Size = new Size(S(84), S(34)), CornerRadius = 17 };
        btnPush.Click += (_, _) => { dlg.Tag = "PUSH:" + txtUrl.Text.Trim(); dlg.DialogResult = DialogResult.OK; };
        btnReset.Click += (_, _) => { dlg.Tag = "RESET"; dlg.DialogResult = DialogResult.OK; };
        btnClose.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btns.Controls.AddRange([btnPush, btnReset, btnClose]);
        panel.Controls.Add(btns, 0, 3);
        dlg.Controls.Add(panel);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var adb = _settings.ResolveAdbExePath(_appRoot);
        var serial = _txtAdbSerial.Text.Trim();
        var action = dlg.Tag as string ?? string.Empty;
        if (action == "RESET")
            await _emu.WriteLanServerUrlAsync(adb, serial, _settings.PackageName, null);
        else if (action.StartsWith("PUSH:"))
        {
            var url = action["PUSH:".Length..];
            if (Uri.TryCreate(url, UriKind.Absolute, out var u)) { _settings.LanServerIp = u.Host; _settings.Save(_appRoot); }
            var r = await _emu.WriteLanServerUrlAsync(adb, serial, _settings.PackageName, url);
            AppendLauncherLog($"[LAN] {r.Message}", r.Ok ? AtelierPalette.EmeraldBright : AtelierPalette.CrimsonBright);
        }
    }

    private void ShowPathsDialog()
    {
        using var dlg = new Form
        {
            Text = "ADB Paths & Update Feed URL", AutoScaleMode = AutoScaleMode.None, Icon = AppIconHelper.GetAppIcon(),
            StartPosition = FormStartPosition.CenterParent, BackColor = AtelierPalette.DeepIndigo,
            ForeColor = AtelierPalette.Parchment, Font = new Font(AtelierPalette.UiFamily, 9.4f),
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ClientSize = new Size(S(660), S(300))
        };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(16)), ColumnCount = 2, RowCount = 5 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 3; i++) grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var txtAdb = new AtelierTextBox { Dock = DockStyle.Top, Text = _settings.AdbExePath, Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(S(8), S(4), 0, S(8)), PlaceholderText = "(Auto-uses tools/adb/adb.exe)" };
        var txtMuMu = new AtelierTextBox { Dock = DockStyle.Top, Text = _settings.MuMuManagerPath, Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(S(8), S(4), 0, S(8)) };
        var txtPkg = new AtelierTextBox { Dock = DockStyle.Top, Text = _settings.PackageName, Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(S(8), S(4), 0, S(8)) };
        var txtFeed = new AtelierTextBox { Dock = DockStyle.Top, Text = _settings.UpdateFeedUrl, Height = S(34), ScalePx = S, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(S(8), S(4), 0, S(8)), PlaceholderText = PatchService.DefaultUpdateFeedUrl };

        grid.Controls.Add(MakeInlineLabel("adb.exe (optional):"), 0, 0); grid.Controls.Add(txtAdb, 1, 0);
        grid.Controls.Add(MakeInlineLabel("MuMuManager.exe:"), 0, 1); grid.Controls.Add(txtMuMu, 1, 1);
        grid.Controls.Add(MakeInlineLabel("Package Name:"), 0, 2); grid.Controls.Add(txtPkg, 1, 2);
        grid.Controls.Add(MakeInlineLabel("Update Feed URL:"), 0, 3); grid.Controls.Add(txtFeed, 1, 3);

        var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var ok = new AtelierButton { Text = "Save", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(98), S(34)), CornerRadius = 17, Margin = new Padding(S(6), 0, 0, 0) };
        var cancel = new AtelierButton { Text = "Cancel", Style = AtelierButtonStyle.Glass, Size = new Size(S(90), S(34)), CornerRadius = 17 };
        ok.Click += (_, _) =>
        {
            _settings.AdbExePath = txtAdb.Text.Trim();
            _settings.MuMuManagerPath = txtMuMu.Text.Trim();
            _settings.PackageName = txtPkg.Text.Trim();
            _settings.UpdateFeedUrl = txtFeed.Text.Trim();
            _settings.Save(_appRoot);
            RefreshVersionBadge();
            dlg.DialogResult = DialogResult.OK;
        };
        cancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btns.Controls.AddRange([ok, cancel]);
        grid.Controls.Add(btns, 0, 4);
        grid.SetColumnSpan(btns, 2);
        dlg.Controls.Add(grid);
        dlg.ShowDialog(this);
    }

    private async Task RunCaptureUiShowcaseAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        void SaveShot(string name)
        {
            Invalidate(true);
            Update();
            using var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(PointToScreen(Point.Empty), Point.Empty, ClientSize);
            }
            bmp.Save(Path.Combine(outDir, name), System.Drawing.Imaging.ImageFormat.Png);
        }

        // Bring to front cleanly before screen capture
        TopMost = true;
        Activate();
        BringToFront();

        // 1. Main clean hero view
        _hero.State.BundlesReady = true;
        _hero.State.StatusText = "Ready  •  MuMu Player 12 (127.0.0.1:16416)  •  Game: EN";
        _hero.State.StatusDotColor = AtelierPalette.EmeraldBright;
        _hero.Invalidate();
        await Task.Delay(350);
        SaveShot("ui_new_01_main.png");

        // 2. Account popover open (wait for 135ms fade-in snapshot animation)
        ToggleAccountPopover();
        await Task.Delay(280);
        SaveShot("ui_new_02_popover.png");

        // Close popover cleanly to measure close perf too
        CloseOverlays();
        await Task.Delay(250);

        // 3. Slide-out Drawer: Game & Data (wait for 170ms slide-in snapshot animation)
        OpenDrawerTab("game");
        await Task.Delay(320);
        SaveShot("ui_new_03_drawer_game.png");

        // 4. Slide-out Drawer: Settings
        OpenDrawerTab("settings");
        await Task.Delay(180);
        SaveShot("ui_new_04_drawer_settings.png");

        // 5. Rounded AtelierDropdown popup open on Settings tab
        _cmbLanguage.OpenDropDown();
        await Task.Delay(160);
        SaveShot("ui_new_05_drawer_settings_dropdown.png");
        _cmbLanguage.CloseDropDown();
        await Task.Delay(120);

        // 6. Dev Tools tab (Dev Mode only)
        if (!_isReleaseMode)
        {
            OpenDrawerTab("dev");
            await Task.Delay(180);
            SaveShot("ui_new_06_drawer_dev.png");
        }

        // Measure drawer close animation perf
        CloseOverlays();
        await Task.Delay(260);

        File.WriteAllText(Path.Combine(outDir, "_anim_perf.txt"), _hero.GetLastAnimPerfSummary());
        TopMost = false;
    }

    private void OpenPathInShell(string path, bool createDir = false)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (createDir && !Directory.Exists(path)) Directory.CreateDirectory(path);
            if (!File.Exists(path) && !Directory.Exists(path)) return;
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex) { AppendLauncherLog($"[Open ERR] {ex.Message}", AtelierPalette.CrimsonBright); }
    }

    private void AppendServerLog(string line, bool isErr)
    {
        var color = isErr || line.Contains("[CATCH-ALL]", StringComparison.OrdinalIgnoreCase)
            || line.Contains("[ASSET MISS]", StringComparison.OrdinalIgnoreCase)
            || line.Contains("Exception", StringComparison.OrdinalIgnoreCase) ? AtelierPalette.CrimsonBright
            : line.StartsWith("[API]", StringComparison.OrdinalIgnoreCase) ? Color.LightSkyBlue
            : line.Contains("[RESP]", StringComparison.OrdinalIgnoreCase) ? AtelierPalette.EmeraldBright
            : AtelierPalette.Parchment;
        AppendLogLine(_rtbServerLog, line, color);
    }

    private void AppendFridaLog(string line, bool isErr)
    {
        var color = isErr || line.Contains("err", StringComparison.OrdinalIgnoreCase) ? AtelierPalette.CrimsonBright
            : line.Contains("[PY]", StringComparison.OrdinalIgnoreCase) ? Color.LightSkyBlue
            : AtelierPalette.EmeraldBright;
        AppendLogLine(_rtbFridaLog, line, color);
    }

    private void AppendLauncherLog(string line, Color color) =>
        AppendLogLine(_rtbLauncherLog, $"[{DateTime.Now:HH:mm:ss}] {line}", color);

    private void AppendLogLine(RichTextBox box, string line, Color color)
    {
        SafeUi(() =>
        {
            if (box.IsDisposed) return;
            if (box.Lines.Length > MaxLogLines)
            {
                var lines = box.Lines;
                box.Text = string.Join(Environment.NewLine, lines.Skip(lines.Length - TrimToLogLines)) + Environment.NewLine;
            }
            box.SelectionStart = box.TextLength;
            box.SelectionLength = 0;
            box.SelectionColor = color;
            box.AppendText(line + Environment.NewLine);
            box.SelectionColor = box.ForeColor;
            if (_chkAutoScroll.Checked)
            {
                box.SelectionStart = box.TextLength;
                box.ScrollToCaret();
            }
        });
    }

    private void SafeUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { if (InvokeRequired) BeginInvoke(action); else action(); }
        catch { }
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_shutdownCompleted && (_serverProcess?.IsRunning == true || _fridaProcess?.IsRunning == true))
        {
            e.Cancel = true;
            if (_isClosing) return;
            _isClosing = true;
            Enabled = false;
            UseWaitCursor = true;
            _uiTimer.Stop();
            try { await StopAllProcessesAsync(stopGameOnAdb: false); }
            finally
            {
                _shutdownCompleted = true;
                if (!IsDisposed) BeginInvoke(Close);
            }
            return;
        }
        _uiTimer.Stop();
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _uiTimer.Dispose();
        _theme.Dispose();
        base.OnFormClosed(e);
    }

    #endregion
}
