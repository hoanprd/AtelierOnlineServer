using AOOfflineServer.Core.Storage;
using System.Diagnostics;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.GmTool;
using AOOfflineServer.Launcher.Models;
using AOOfflineServer.Launcher.Services;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher;

/// <summary>
/// A25-inspired frameless WinForms control center for AOOfflineServer (.NET 9):
/// - Full-bleed 2.5D parallax Season 2 Title background (B1), official HD logo, dust motes & Blue Puni mascot (M1)
/// - Streamlined main dock: Account Pill (+ New / Popover), Status strip, ☰ Menu, ⚙ Settings, Server Toggle & Hero PLAY (A2)
/// - Right-side SlideDrawerPanel housing Game & Data, Updates, Settings, Logs, and Dev Tools (Dev Mode only)
/// </summary>
public sealed partial class MainForm : Form
{
    private const int MaxLogLines = 2500;
    private const int TrimToLogLines = 1800;

    private static readonly string[] LanguageModes = ["en", "jp"];

    private readonly string _appRoot;
    private readonly bool _isReleaseMode;
    private readonly LauncherSettings _settings;
    private readonly MuMuAdbService _mumuAdb = new();
    private readonly UniversalEmulatorService _emu;
    private readonly BundlePackService _bundleSvc = new();
    private readonly DatabaseManagerService _dbMgr = new();
    private readonly PatchService _patchSvc = new();
    private readonly ThemeAssets _theme = new();
    private readonly string? _postUpdateVersion;
    private readonly string? _captureUiDir;
    private readonly bool _openGmToolOnStart;
    private readonly string? _captureGmUiDir;
    private readonly int? _gmPortOverride;
    private GmToolForm? _gmToolForm;
    private readonly SemaphoreSlim _opLock = new(1, 1);
    private readonly SemaphoreSlim _scanLock = new(1, 1);
    private readonly CancellationTokenSource _closingCts = new();
    private Task? _activeScanTask;

    private ManagedProcess? _serverProcess;
    private int _runningServerPort;
    private ManagedProcess? _fridaProcess;
    private bool _bridgeReady;
    private string _bridgeInfo = "Disconnected";
    private string? _activeGameSerial;
    private DateTime _gameLaunchedUtc = DateTime.MinValue;
    private int _gamePollInFlight;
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
    private AtelierCheckBox _chkLowCpuBg = null!;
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

    public MainForm(string? postUpdateVersion = null, string? captureUiDir = null, bool openGmToolOnStart = false, string? captureGmUiDir = null, int? gmPortOverride = null)
    {
        _postUpdateVersion = postUpdateVersion;
        _captureUiDir = captureUiDir;
        _openGmToolOnStart = openGmToolOnStart;
        _captureGmUiDir = captureGmUiDir;
        _gmPortOverride = gmPortOverride;
        _appRoot = LauncherSettings.FindRepoRoot();
        _emu = new UniversalEmulatorService(_appRoot);
        _settings = LauncherSettings.Load(_appRoot);
        _isReleaseMode = _settings.IsReleaseMode(_appRoot);

        InitializeLayout();
        LoadSettingsIntoUi();
        _hero.State.BundlesReady = !_isReleaseMode;
        RefreshVersionBadge();
        RefreshAccountsUi();
        UpdateUiState();

        _uiTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        _uiTimer.Tick += (_, _) =>
        {
            UpdateUiState();
            RefreshAccountsUi(silent: true);
            if (!string.IsNullOrWhiteSpace(_activeGameSerial)
                && _opLock.CurrentCount > 0
                && (DateTime.UtcNow - _gameLaunchedUtc).TotalSeconds >= 6
                && Interlocked.CompareExchange(ref _gamePollInFlight, 1, 0) == 0)
            {
                _ = PollActiveGameAliveAsync();
            }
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
        else if (m.Msg == (int)Program.WmOpenGmTool)
        {
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            OpenGmToolForm();
        }
        base.WndProc(ref m);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
        ApplyRoundedWindowRegion();

        var cfg = _settings.ReadServerAppConfig(_appRoot);
        AppendLauncherLog($"[Init] Mode      : {(_isReleaseMode ? "Release Player Mode" : "Dev Repo Mode")}", Color.LightSkyBlue);
        AppendLauncherLog($"[Init] App Root  : {_appRoot}", AtelierPalette.Mist);
        AppendLauncherLog($"[Init] Server Exe: {_settings.GetServerExePath(_appRoot)}", AtelierPalette.Mist);
        AppendLauncherLog($"[Init] Save DB   : {cfg.DatabaseFullPath}", AtelierPalette.Mist);
        AppendLauncherLog($"[Init] ADB Tool  : {_settings.ResolveAdbExePath(_appRoot)}", AtelierPalette.Mist);

        if (!string.IsNullOrWhiteSpace(_postUpdateVersion))
        {
            try
            {
                if (Directory.Exists(_appRoot))
                    Environment.CurrentDirectory = _appRoot;
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[MainForm] " + ex.Message); }
            _patchSvc.CleanupStaging(_appRoot);
            AppendLauncherLog(Loc.F("LNC_UPD_POST_OK_LOG", "[Update OK] Successfully updated to v{0}!", _postUpdateVersion), AtelierPalette.EmeraldBright);
            RefreshVersionBadge();
        }

        await RefreshBundleStatusAsync();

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
                catch (Exception innerEx) { System.Diagnostics.Debug.WriteLine("[MainForm] " + innerEx.Message); }
            }
            _shutdownCompleted = true;
            Close();
            return;
        }

        // Automated GM Console capture mode (captures Launcher header + all 6 GM views + Picker dialog)
        if (!string.IsNullOrWhiteSpace(_captureGmUiDir))
        {
            try
            {
                await Task.Delay(500);
                await RunCaptureGmUiShowcaseAsync(_captureGmUiDir, _gmPortOverride);
            }
            catch (Exception ex)
            {
                try
                {
                    Directory.CreateDirectory(_captureGmUiDir);
                    File.WriteAllText(Path.Combine(_captureGmUiDir, "_capture_gm_error.txt"), ex.ToString());
                }
                catch (Exception innerEx) { System.Diagnostics.Debug.WriteLine("[MainForm] " + innerEx.Message); }
            }
            _shutdownCompleted = true;
            Close();
            return;
        }

        if (_openGmToolOnStart)
        {
            OpenGmToolForm();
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
            if (!_hero.State.BundlesReady)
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
                    await RunExclusiveAsync(() => ImportBundlePackInteractiveAsync(nearby.FirstOrDefault()), "Importing...");
                }
            }
        }

        // Silent background emulator scan on its own _scanLock so Server / BUNDLES respond on click #1!
        _activeScanTask = RunBackgroundScanAsync();
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[UI Error:OnShown] {ex.Message}", AtelierPalette.CrimsonBright);
        }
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
        _popover.AccountSelected += async acc => await RunSafeAsync(async () =>
        {
            CloseOverlays();
            if (acc.Id != _activeAccountId)
                await RunExclusiveAsync(() => SwitchActiveAccountAsync(acc));
        }, "Popover.AccountSelected");
        _popover.NewAccountRequested += async () => await RunSafeAsync(async () =>
        {
            CloseOverlays();
            await RunExclusiveAsync(() => EnsureAtLeastOneAccountAsync(isMandatory: false));
        }, "Popover.NewAccount");
        _popover.ImportSaveRequested += async () => await RunSafeAsync(async () =>
        {
            CloseOverlays();
            await RunExclusiveAsync(ImportSaveFileDialogAsync);
        }, "Popover.ImportSave");
        _popover.ExportSaveRequested += () =>
        {
            CloseOverlays();
            ExportActiveAccountJson();
        };
        _popover.RenameRequested += async () => await RunSafeAsync(async () =>
        {
            CloseOverlays();
            await RunExclusiveAsync(RenameActiveAccountAsync);
        }, "Popover.Rename");
        _popover.ResetRequested += async () => await RunSafeAsync(async () =>
        {
            CloseOverlays();
            await RunExclusiveAsync(ResetActiveAccountAsync);
        }, "Popover.Reset");
        _popover.DeleteRequested += async () => await RunSafeAsync(async () =>
        {
            CloseOverlays();
            await RunExclusiveAsync(DeleteActiveAccountAsync);
        }, "Popover.Delete");

        Controls.Add(_popover);
        Controls.Add(_drawer);
        Controls.Add(_hero);
        _hero.SendToBack();

        Activated += (_, _) => _hero?.Invalidate();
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

    private async Task RunSafeAsync(Func<Task> action, string context)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[UI Error:{context}] {ex.Message}", AtelierPalette.CrimsonBright);
        }
    }

    private async void OnHeroHotspotClicked(HeroHotspot spot)
    {
        try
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
            case HeroHotspot.GmToolLink:
                OpenGmToolForm();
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
                bool stoppingSrv = _serverProcess?.IsRunning == true;
                await RunExclusiveAsync(async () =>
                {
                    if (_serverProcess?.IsRunning == true)
                        await StopServerCoreAsync();
                    else
                        await StartServerCoreAsync((int)_numServerPort.Value);
                }, stoppingSrv ? "Stopping..." : "Starting...");
                break;
            case HeroHotspot.PlayHeroButton:
                await OnPlayHeroClickedAsync();
                break;
        }
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[UI Error:Hotspot.{spot}] {ex.Message}", AtelierPalette.CrimsonBright);
        }
    }


    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_closingCts.IsCancellationRequested)
            _closingCts.Cancel();
        _uiTimer.Stop();

        if (_gmToolForm is not null && !_gmToolForm.IsDisposed)
        {
            try { _gmToolForm.Close(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[MainForm.CloseGm] " + ex.Message); }
        }

        bool needsAsyncCleanup = !_shutdownCompleted
            && (_serverProcess?.IsRunning == true
                || _fridaProcess?.IsRunning == true
                || (_activeScanTask is { IsCompleted: false })
                || UniversalEmulatorService.HasRunningBundledAdb(_appRoot));

        if (needsAsyncCleanup)
        {
            e.Cancel = true;
            if (_isClosing) return;
            _isClosing = true;
            Enabled = false;
            UseWaitCursor = true;
            try
            {
                if (_activeScanTask is { IsCompleted: false } scanTask)
                    await Task.WhenAny(scanTask, Task.Delay(1500));
                await StopAllProcessesAsync(stopGameOnAdb: false, stopBundledAdb: true);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[MainForm.Closing] " + ex.Message); }
            finally
            {
                _shutdownCompleted = true;
                if (!IsDisposed) BeginInvoke(Close);
            }
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (_gmToolForm is not null)
        {
            try { _gmToolForm.Dispose(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[MainForm.DisposeGm] " + ex.Message); }
            _gmToolForm = null;
        }
        _closingCts.Dispose();
        _uiTimer.Dispose();
        _theme.Dispose();
        base.OnFormClosed(e);
    }
}
