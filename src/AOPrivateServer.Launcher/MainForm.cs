using System.Diagnostics;
using AOPrivateServer.Launcher.Models;
using AOPrivateServer.Launcher.Services;

namespace AOPrivateServer.Launcher;

/// <summary>
/// Dual-mode WinForms control center for AOPrivateServer (.NET 9):
/// - Release Player Mode: bundle pack importer, universal zero-root emulator bridge (Android 6-15),
///   multi-account manager with mandatory onboarding, and JSON/DB save export/import.
/// - Dev Repo Mode: adds build/rebuild, Sync Master, and optional Legacy Frida MuMu bridge.
/// </summary>
public sealed class MainForm : Form
{
    private const int MaxLogLines = 2500;
    private const int TrimToLogLines = 1800;

    // Palette
    private static readonly Color BgRoot = Color.FromArgb(24, 28, 36);
    private static readonly Color BgCard = Color.FromArgb(33, 39, 51);
    private static readonly Color BgInput = Color.FromArgb(42, 49, 64);
    private static readonly Color BgLog = Color.FromArgb(17, 21, 28);
    private static readonly Color FgPrimary = Color.FromArgb(237, 242, 247);
    private static readonly Color FgMuted = Color.FromArgb(160, 174, 192);
    private static readonly Color AccentGreen = Color.FromArgb(47, 133, 90);
    private static readonly Color AccentRed = Color.FromArgb(197, 48, 48);
    private static readonly Color AccentBlue = Color.FromArgb(43, 108, 176);
    private static readonly Color AccentTeal = Color.FromArgb(44, 122, 123);
    private static readonly Color AccentAmber = Color.FromArgb(183, 121, 31);
    private static readonly Color BtnNeutral = Color.FromArgb(55, 65, 81);

    private readonly string _appRoot;
    private readonly bool _isReleaseMode;
    private readonly LauncherSettings _settings;
    private readonly MuMuAdbService _mumuAdb = new();
    private readonly UniversalEmulatorService _emu = new();
    private readonly BundlePackService _bundleSvc = new();
    private readonly DatabaseManagerService _dbMgr = new();
    private readonly PatchService _patchSvc = new();
    private readonly string? _postUpdateVersion;
    private readonly SemaphoreSlim _opLock = new(1, 1);

    private ManagedProcess? _serverProcess;
    private ManagedProcess? _fridaProcess;
    private bool _bridgeReady;
    private string _bridgeInfo = Loc.T("LNC_BRIDGE_DISCONNECTED", "Chưa kết nối");
    private string? _activeGameSerial;
    private bool _suppressSettingEvents;
    private bool _suppressAccountEvents;
    private bool _isClosing;
    private bool _shutdownCompleted;
    private List<EmulatorDeviceInfo> _devices = [];
    private List<LauncherAccountInfo> _accounts = [];
    private long _activeAccountId;

    // Header badges & hero buttons
    private Label _lblServerBadge = null!;
    private Label _lblBridgeBadge = null!;
    private Label _lblBundleBadge = null!;
    private Label _lblAccountBadge = null!;
    private Label _lblVersionBadge = null!;
    private ComboBox _cmbLanguage = null!;
    private Button _btnStartAll = null!;
    private Button _btnStopAll = null!;

    private static readonly string[] LanguageModes = ["en", "jp"];

    // Card 1: Server & Bundle Pack
    private Label _lblBundleSummary = null!;
    private ProgressBar _prgBundle = null!;
    private Button _btnImportBundle = null!;
    private Button _btnCheckUpdate = null!;
    private Button _btnApplyPatch = null!;
    private NumericUpDown _numServerPort = null!;
    private ComboBox? _cmbBuildConfig;
    private CheckBox _chkSkipTutorial = null!;
    private Button _btnStartServer = null!;
    private Button _btnStopServer = null!;
    private Button _btnRestartServer = null!;
    private Button? _btnRebuildServer;
    private Button _btnCheckHealth = null!;
    private Button _btnReloadCsv = null!;
    private Button? _btnSyncMaster;
    private Button? _btnBuildLoc;

    // Card 2: Universal Emulator & Client
    private ComboBox _cmbDevices = null!;
    private Button _btnScanDevices = null!;
    private TextBox _txtAdbSerial = null!;
    private Button _btnConnectManual = null!;
    private Button _btnInstallApk = null!;
    private Button _btnLaunchGame = null!;
    private Button _btnLanMode = null!;
    private Button _btnForceStopGame = null!;
    private Button _btnClearClientPrefs = null!;
    private CheckBox? _chkLegacyFrida;
    private FlowLayoutPanel? _pnlLegacyFrida;
    private NumericUpDown? _numVmIndex;
    private NumericUpDown? _numFridaPort;
    private TextBox? _txtPythonExe;
    private Button? _btnAutoDetectMuMu;
    private Button? _btnLaunchMuMu;
    private Button? _btnSetupBridge;
    private Button? _btnSpawnHook;
    private Button? _btnAttachHook;
    private Button? _btnStopHook;

    // Card 3: Multi-Account & Save Data
    private ComboBox _cmbAccounts = null!;
    private Label _lblDbSummary = null!;
    private Button _btnNewAccount = null!;
    private Button _btnImportSave = null!;
    private Button _btnExportSave = null!;
    private Button _btnRenameAccount = null!;
    private Button _btnResetAccount = null!;
    private Button _btnDeleteAccount = null!;
    private Button _btnBackupDb = null!;
    private Button _btnRestoreDb = null!;

    // Logs
    private TabControl _tabLogs = null!;
    private RichTextBox _rtbServerLog = null!;
    private RichTextBox _rtbFridaLog = null!;
    private RichTextBox _rtbLauncherLog = null!;
    private CheckBox _chkAutoScroll = null!;

    private readonly System.Windows.Forms.Timer _uiTimer;

    private int S(int px) => LogicalToDeviceUnits(px);

    public MainForm(string? postUpdateVersion = null)
    {
        _postUpdateVersion = postUpdateVersion;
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
        var cfg = _settings.ReadServerAppConfig(_appRoot);
        var modeLabel = _isReleaseMode ? "Release Player Mode" : "Dev Repo Mode";
        AppendLauncherLog($"[Init] Mode      : {modeLabel}", Color.LightSkyBlue);
        AppendLauncherLog($"[Init] App Root  : {_appRoot}", FgMuted);
        AppendLauncherLog($"[Init] Server Exe: {_settings.GetServerExePath(_appRoot)}", FgMuted);
        AppendLauncherLog($"[Init] Save DB   : {cfg.DatabaseFullPath}", FgMuted);
        AppendLauncherLog($"[Init] ADB Tool  : {_settings.ResolveAdbExePath(_appRoot)}", FgMuted);

        if (!string.IsNullOrWhiteSpace(_postUpdateVersion))
        {
            _patchSvc.CleanupStaging(_appRoot);
            AppendLauncherLog(Loc.F("LNC_UPD_POST_OK_LOG", "[Update OK] Successfully updated to v{0}!", _postUpdateVersion), Color.LightGreen);
            RefreshVersionBadge();
            RefreshBundleStatus();
        }

        // Mandatory onboarding when no accounts exist yet!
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
                    ? Loc.F("LNC_BUNDLE_PROMPT_NEARBY", "\n\nĐã tìm thấy file gói Bundle cạnh Launcher:\n{0}", nearby[0])
                    : string.Empty;
                var ans = MessageBox.Show(
                    this,
                    Loc.F("LNC_BUNDLE_PROMPT_MSG", "Chưa phát hiện đầy đủ dữ liệu Bundle cho server local.{0}\n\nBạn có muốn chọn file AO_BundlePack.zip để bơm ngay không?", hint),
                    Loc.T("LNC_BUNDLE_PROMPT_TITLE", "Bơm gói Bundle dữ liệu"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (ans == DialogResult.Yes)
                {
                    await RunExclusiveAsync(() => ImportBundlePackInteractiveAsync(nearby.FirstOrDefault()));
                }
            }
        }

        // Trigger initial emulator scan silently so dropdown is populated right away
        _ = RunExclusiveAsync(ScanDevicesAsync);
    }

    private void InitializeLayout()
    {
        Text = _isReleaseMode
            ? Loc.T("LNC_APP_TITLE_RELEASE", "Atelier Online Offline — Launcher (v3.15.3)")
            : Loc.T("LNC_APP_TITLE_DEV", "AO Offline Server Launcher — Dev Mode (v3.15.3)");
        AutoScaleMode = AutoScaleMode.None;
        Icon = AppIconHelper.GetAppIcon();
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = new Size(Math.Min(S(1260), wa.Width - S(24)), Math.Min(S(780), wa.Height - S(24)));
        MinimumSize = new Size(Math.Min(S(980), wa.Width - S(40)), Math.Min(S(600), wa.Height - S(40)));
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgRoot;
        ForeColor = FgPrimary;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(S(12)),
            BackColor = BgRoot
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        root.Controls.Add(BuildHeaderPanel(), 0, 0);
        root.Controls.Add(BuildCardsGrid(), 0, 1);
        root.Controls.Add(BuildLogToolbar(), 0, 2);
        root.Controls.Add(BuildLogTabs(), 0, 3);

        Controls.Add(root);
    }

    private Control BuildHeaderPanel()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = BgCard,
            Padding = new Padding(14, 10, 14, 10),
            Margin = new Padding(0, 0, 0, 10)
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = BgCard
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var titleStack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink
        };
        titleStack.Controls.Add(new Label
        {
            Text = _isReleaseMode
                ? Loc.T("LNC_HEADER_TITLE_RELEASE", "Atelier Online Offline (v3.15.3) — Control Center")
                : Loc.T("LNC_HEADER_TITLE_DEV", "Atelier Online Offline Server — Dev Control Center"),
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            ForeColor = FgPrimary,
            AutoSize = true
        });
        titleStack.Controls.Add(new Label
        {
            Text = Loc.T("LNC_HEADER_SUBTITLE", "Đa giả lập (Android 6–15 • Zero Root • Zero Frida) • Bơm Bundle Local • Đa Tài khoản & Save JSON"),
            UseMnemonic = false,
            Font = new Font("Segoe UI", 8.8f),
            ForeColor = FgMuted,
            AutoSize = true
        });

        var heroButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(8, 2, 0, 0)
        };
        var lblLang = new Label
        {
            Text = Loc.T("LNC_LANG_LABEL", "Game Lang:"),
            AutoSize = true,
            ForeColor = FgMuted,
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
            Margin = new Padding(0, S(10), S(4), 0)
        };
        _cmbLanguage = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = S(168),
            BackColor = BgInput,
            ForeColor = FgPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9f),
            Margin = new Padding(0, S(6), S(10), 0)
        };
        _cmbLanguage.Items.AddRange([
            Loc.T("LNC_LANG_OPT_EN", "English"),
            Loc.T("LNC_LANG_OPT_JP", "日本語 (Japanese)")
        ]);
        _cmbLanguage.SelectionChangeCommitted += async (_, _) => await OnLanguageSelectionChangedAsync();

        _btnStartAll = CreateButton(Loc.T("LNC_HERO_START_ALL", "▶ Start All & Play"), AccentGreen, 38, FontStyle.Bold, minWidth: 155);
        _btnStopAll = CreateButton(Loc.T("LNC_HERO_STOP_ALL", "■ Stop All"), AccentRed, 38, FontStyle.Bold, minWidth: 105);
        _btnStartAll.Click += async (_, _) => await StartAllAndPlayAsync();
        _btnStopAll.Click += async (_, _) => await StopAllUserActionAsync();
        heroButtons.Controls.AddRange([lblLang, _cmbLanguage, _btnStartAll, _btnStopAll]);

        var badgePanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 6, 0, 0)
        };
        _lblServerBadge = CreateStatusBadge(Loc.T("LNC_BADGE_SRV_OFF", "Server: Đang tắt"), AccentRed);
        _lblBundleBadge = CreateStatusBadge(Loc.T("LNC_BADGE_BUNDLE_CHECKING", "Bundle: Đang kiểm tra..."), BtnNeutral);
        _lblBridgeBadge = CreateStatusBadge(Loc.T("LNC_BADGE_DEV_NONE", "Thiết bị: Chưa kết nối"), BtnNeutral);
        _lblAccountBadge = CreateStatusBadge(Loc.T("LNC_BADGE_ACC_NONE", "Tài khoản: Chưa có"), AccentAmber);
        _lblVersionBadge = CreateStatusBadge("Ver: v1.0.0", BtnNeutral);
        badgePanel.Controls.AddRange([_lblServerBadge, _lblBundleBadge, _lblBridgeBadge, _lblAccountBadge, _lblVersionBadge]);

        grid.Controls.Add(titleStack, 0, 0);
        grid.Controls.Add(heroButtons, 1, 0);
        grid.Controls.Add(badgePanel, 0, 1);
        grid.SetColumnSpan(badgePanel, 2);
        panel.Controls.Add(grid);
        return panel;
    }

    private Control BuildCardsGrid()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8),
            BackColor = BgRoot
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));

        grid.Controls.Add(BuildServerAndBundleCard(), 0, 0);
        grid.Controls.Add(BuildEmulatorCard(), 1, 0);
        grid.Controls.Add(BuildAccountAndSaveCard(), 2, 0);
        return grid;
    }

    private Control BuildServerAndBundleCard()
    {
        var box = CreateCardGroup(Loc.T("LNC_CARD1_TITLE", "1. Offline Server && Gói Bundle"));
        var layout = CreateCardBodyLayout(5);

        _lblBundleSummary = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ForeColor = Color.FromArgb(203, 213, 224),
            Font = new Font("Segoe UI", 8.5f),
            Margin = new Padding(2, 0, 2, 4)
        };

        _prgBundle = new ProgressBar
        {
            Dock = DockStyle.Top,
            Height = S(14),
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Visible = false,
            Margin = new Padding(S(2), 0, S(2), S(4))
        };

        var cfgRow = CreateCardFlowRow(marginBottom: 2);
        cfgRow.Controls.Add(CreateInlineLabel(Loc.T("LNC_LBL_PORT", "Port:")));
        _numServerPort = CreateNumeric(1024, 65535, 18180, 72);
        _numServerPort.ValueChanged += (_, _) => SaveAppSettingsFromUi();
        cfgRow.Controls.Add(_numServerPort);

        if (!_isReleaseMode)
        {
            cfgRow.Controls.Add(CreateInlineLabel(Loc.T("LNC_LBL_BUILD", "Build:")));
            _cmbBuildConfig = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = S(82),
                BackColor = BgInput,
                ForeColor = FgPrimary,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f),
                Margin = new Padding(S(2), S(2), S(8), S(2))
            };
            _cmbBuildConfig.Items.AddRange(["Debug", "Release"]);
            _cmbBuildConfig.SelectedIndexChanged += (_, _) => SaveLauncherSettingsFromUi();
            cfgRow.Controls.Add(_cmbBuildConfig);
        }

        _chkSkipTutorial = new CheckBox
        {
            Text = Loc.T("LNC_CHK_SKIP_TUTO", "SkipForceTutorial (bỏ qua mở đầu)"),
            AutoSize = true,
            ForeColor = FgPrimary,
            Font = new Font("Segoe UI", 8.8f),
            Margin = new Padding(2, 2, 0, 4)
        };
        _chkSkipTutorial.CheckedChanged += (_, _) => SaveAppSettingsFromUi();

        var btns = CreateCardFlowRow(marginTop: 2);
        _btnImportBundle = CreateButton(Loc.T("LNC_BTN_IMPORT_BUNDLE", "📦 Bơm Gói Bundle (.zip)"), AccentBlue, 30, FontStyle.Bold);
        _btnCheckUpdate = CreateButton(Loc.T("LNC_UPD_BTN_CHECK", "🔄 Check Update"), AccentTeal, 30);
        _btnApplyPatch = CreateButton(Loc.T("LNC_UPD_BTN_APPLY_ZIP", "🧩 Apply Patch (.zip)"), BtnNeutral, 30);
        _btnStartServer = CreateButton(Loc.T("LNC_BTN_START_SRV", "Start Server"), AccentGreen, 30);
        _btnStopServer = CreateButton(Loc.T("LNC_BTN_STOP", "Stop"), AccentRed, 30);
        _btnRestartServer = CreateButton(Loc.T("LNC_BTN_RESTART", "Restart"), AccentAmber, 30);
        _btnCheckHealth = CreateButton(Loc.T("LNC_BTN_HEALTH", "/health"), BtnNeutral, 30);
        _btnReloadCsv = CreateButton(Loc.T("LNC_BTN_RELOAD_CSV", "🔄 Reload CSV"), AccentTeal, 30);

        _btnImportBundle.Click += async (_, _) => await RunExclusiveAsync(() => ImportBundlePackInteractiveAsync(null));
        _btnCheckUpdate.Click += async (_, _) => await RunExclusiveAsync(CheckOnlineUpdateInteractiveAsync);
        _btnApplyPatch.Click += (_, _) => _ = RunExclusiveAsync(() => { ApplyOfflinePatchInteractive(); return Task.CompletedTask; });
        _btnStartServer.Click += async (_, _) => await RunExclusiveAsync(() => StartServerCoreAsync((int)_numServerPort.Value));
        _btnStopServer.Click += async (_, _) => await RunExclusiveAsync(StopServerCoreAsync);
        _btnRestartServer.Click += async (_, _) => await RunExclusiveAsync(async () =>
        {
            await StopServerCoreAsync();
            await StartServerCoreAsync((int)_numServerPort.Value);
        });
        _btnCheckHealth.Click += async (_, _) => await CheckHealthAsync();
        _btnReloadCsv.Click += async (_, _) => await RunExclusiveAsync(ReloadServerConfigActionAsync);

        btns.Controls.AddRange([_btnImportBundle, _btnCheckUpdate, _btnApplyPatch, _btnStartServer, _btnStopServer, _btnRestartServer, _btnCheckHealth, _btnReloadCsv]);

        if (!_isReleaseMode)
        {
            _btnRebuildServer = CreateButton(Loc.T("LNC_BTN_REBUILD", "Rebuild"), AccentBlue, 30);
            _btnSyncMaster = CreateButton(Loc.T("LNC_BTN_SYNC_MASTER", "Sync Master"), AccentAmber, 30);
            _btnBuildLoc = CreateButton(Loc.T("LNC_BTN_BUILD_LOC", "🌐 Build Loc"), AccentTeal, 30);
            _btnRebuildServer.Click += async (_, _) => await RunExclusiveAsync(RebuildServerAsync);
            _btnSyncMaster.Click += async (_, _) => await RunExclusiveAsync(SyncMasterToClientAsync);
            _btnBuildLoc.Click += async (_, _) => await RunExclusiveAsync(BuildLocalizationAsync);
            btns.Controls.AddRange([_btnRebuildServer, _btnSyncMaster, _btnBuildLoc]);
        }

        layout.Controls.Add(_lblBundleSummary, 0, 0);
        layout.Controls.Add(_prgBundle, 0, 1);
        layout.Controls.Add(cfgRow, 0, 2);
        layout.Controls.Add(_chkSkipTutorial, 0, 3);
        layout.Controls.Add(btns, 0, 4);
        box.Controls.Add(layout);
        return box;
    }

    private Control BuildEmulatorCard()
    {
        var box = CreateCardGroup(Loc.T("LNC_CARD2_TITLE", "2. Giả lập / Thiết bị Android (Đa giả lập)"));
        box.Margin = new Padding(8, 0, 8, 0);
        var layout = CreateCardBodyLayout(5);

        var rowDev = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Margin = new Padding(0, 0, 0, 4)
        };
        rowDev.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rowDev.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _cmbDevices = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.8f),
            Margin = new Padding(0, 2, 6, 2)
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
                    AppendLauncherLog($"[Guard] Đang chơi trên '{_activeGameSerial}'. Hãy bấm 'Dừng Game' hoặc 'Stop All' (hoặc '🔍 Quét' nếu đã tắt game) trước khi chuyển sang giả lập '{chosenSerial}'.", Color.Gold);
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
        _btnScanDevices = CreateButton(Loc.T("LNC_BTN_SCAN", "🔍 Quét"), AccentTeal, 28);
        _btnScanDevices.Click += async (_, _) => await RunExclusiveAsync(ScanDevicesAsync);
        rowDev.Controls.Add(_cmbDevices, 0, 0);
        rowDev.Controls.Add(_btnScanDevices, 1, 0);

        var rowSerial = CreateCardFlowRow(marginBottom: 4);
        rowSerial.Controls.Add(CreateInlineLabel("ADB:"));
        _txtAdbSerial = CreateTextBox("127.0.0.1:16416", 132);
        _txtAdbSerial.Leave += (_, _) => SaveLauncherSettingsFromUi();
        _btnConnectManual = CreateButton(Loc.T("LNC_BTN_CONNECT", "Kết nối tay"), BtnNeutral, 26);
        _btnConnectManual.Click += async (_, _) => await RunExclusiveAsync(ConnectManualSerialAsync);
        var btnEditPaths = CreateButton(Loc.T("LNC_BTN_PATHS", "Đường dẫn..."), BtnNeutral, 26);
        btnEditPaths.Click += (_, _) => ShowPathsDialog();
        rowSerial.Controls.AddRange([_txtAdbSerial, _btnConnectManual, btnEditPaths]);

        var btns = CreateCardFlowRow(marginTop: 2);
        _btnInstallApk = CreateButton(Loc.T("LNC_BTN_INSTALL_APK", "📲 Cài APK"), AccentBlue, 30, FontStyle.Bold);
        _btnLaunchGame = CreateButton(Loc.T("LNC_BTN_LAUNCH_GAME", "▶ Mở Game"), AccentGreen, 30, FontStyle.Bold);
        _btnLanMode = CreateButton(Loc.T("LNC_BTN_LAN_MODE", "🌐 LAN / ĐT"), AccentTeal, 30);
        _btnForceStopGame = CreateButton(Loc.T("LNC_BTN_STOP_GAME", "Dừng Game"), AccentRed, 30);
        _btnClearClientPrefs = CreateButton(Loc.T("LNC_BTN_RESET_PREFS", "Xóa Prefs"), BtnNeutral, 30);

        _btnInstallApk.Click += async (_, _) => await RunExclusiveAsync(InstallBundledApkAsync);
        _btnLaunchGame.Click += async (_, _) => await RunExclusiveAsync(ConnectReverseAndLaunchAsync);
        _btnLanMode.Click += async (_, _) => await RunExclusiveAsync(ConfigureLanModeDialogAsync);
        _btnForceStopGame.Click += async (_, _) => await RunExclusiveAsync(ForceStopGameAsync);
        _btnClearClientPrefs.Click += async (_, _) => await RunExclusiveAsync(ClearClientPrefsOnlyAsync);

        btns.Controls.AddRange([_btnInstallApk, _btnLaunchGame, _btnLanMode, _btnForceStopGame, _btnClearClientPrefs]);

        layout.Controls.Add(rowDev, 0, 0);
        layout.Controls.Add(rowSerial, 0, 1);
        layout.Controls.Add(btns, 0, 2);

        if (!_isReleaseMode)
        {
            _chkLegacyFrida = new CheckBox
            {
                Text = Loc.T("LNC_CHK_LEGACY_FRIDA", "Dev: Dùng Legacy Frida (MuMu Root)"),
                AutoSize = true,
                ForeColor = Color.Gold,
                Font = new Font("Segoe UI", 8.4f),
                Margin = new Padding(2, 2, 0, 2)
            };
            _chkLegacyFrida.CheckedChanged += (_, _) =>
            {
                if (_suppressSettingEvents) return;
                _settings.ConnectionMode = _chkLegacyFrida.Checked ? "LegacyFrida" : "PatchedApk";
                _settings.Save(_appRoot);
                if (_pnlLegacyFrida is not null) _pnlLegacyFrida.Visible = _chkLegacyFrida.Checked;
                UpdateUiState();
            };

            _pnlLegacyFrida = CreateCardFlowRow(marginTop: 2);
            _pnlLegacyFrida.Controls.Add(CreateInlineLabel("VM:"));
            _numVmIndex = CreateNumeric(0, 15, 1, 42);
            _numVmIndex.ValueChanged += (_, _) => SaveLauncherSettingsFromUi();
            _pnlLegacyFrida.Controls.Add(_numVmIndex);
            _pnlLegacyFrida.Controls.Add(CreateInlineLabel("Frida:"));
            _numFridaPort = CreateNumeric(1024, 65535, 27042, 62);
            _numFridaPort.ValueChanged += (_, _) => SaveLauncherSettingsFromUi();
            _pnlLegacyFrida.Controls.Add(_numFridaPort);
            _pnlLegacyFrida.Controls.Add(CreateInlineLabel("Py:"));
            _txtPythonExe = CreateTextBox("python", 64);
            _txtPythonExe.Leave += (_, _) => SaveLauncherSettingsFromUi();
            _pnlLegacyFrida.Controls.Add(_txtPythonExe);

            _btnAutoDetectMuMu = CreateButton("MuMu Info", BtnNeutral, 26);
            _btnLaunchMuMu = CreateButton(Loc.T("LNC_BTN_OPEN_MUMU", "Mở MuMu"), BtnNeutral, 26);
            _btnSetupBridge = CreateButton("Setup Frida", AccentTeal, 26);
            _btnSpawnHook = CreateButton("Spawn+Hook", AccentBlue, 26);
            _btnAttachHook = CreateButton("Attach", BtnNeutral, 26);
            _btnStopHook = CreateButton(Loc.T("LNC_BTN_STOP_HOOK", "Dừng Hook"), AccentAmber, 26);

            _btnAutoDetectMuMu.Click += async (_, _) => await RunExclusiveAsync(AutoDetectMuMuAsync);
            _btnLaunchMuMu.Click += async (_, _) => await RunExclusiveAsync(LaunchMuMuAsync);
            _btnSetupBridge.Click += async (_, _) => await RunExclusiveAsync(() => SetupFridaBridgeCoreAsync((int)_numServerPort.Value, (int)_numFridaPort.Value));
            _btnSpawnHook.Click += async (_, _) => await RunExclusiveAsync(() => StartFridaHookAsync(attach: false));
            _btnAttachHook.Click += async (_, _) => await RunExclusiveAsync(() => StartFridaHookAsync(attach: true));
            _btnStopHook.Click += async (_, _) => await RunExclusiveAsync(StopFridaCoreAsync);

            _pnlLegacyFrida.Controls.AddRange([_btnAutoDetectMuMu, _btnLaunchMuMu, _btnSetupBridge, _btnSpawnHook, _btnAttachHook, _btnStopHook]);

            layout.Controls.Add(_chkLegacyFrida, 0, 3);
            layout.Controls.Add(_pnlLegacyFrida, 0, 4);
        }

        box.Controls.Add(layout);
        return box;
    }

    private Control BuildAccountAndSaveCard()
    {
        var box = CreateCardGroup(Loc.T("LNC_CARD3_TITLE", "3. Tài khoản && Save Data (Đa Acc / JSON)"));
        var layout = CreateCardBodyLayout(4);

        var rowAcc = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Margin = new Padding(0, 0, 0, 4)
        };
        rowAcc.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rowAcc.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _cmbAccounts = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInput,
            ForeColor = FgPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.8f),
            Margin = new Padding(0, 2, 6, 2)
        };
        _cmbAccounts.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressAccountEvents) return;
            if (_cmbAccounts.SelectedIndex >= 0 && _cmbAccounts.SelectedIndex < _accounts.Count)
            {
                var chosen = _accounts[_cmbAccounts.SelectedIndex];
                if (chosen.Id != _activeAccountId)
                    await RunExclusiveAsync(() => SwitchActiveAccountAsync(chosen));
            }
        };
        _btnNewAccount = CreateButton(Loc.T("LNC_BTN_NEW_ACC", "➕ Tạo mới"), AccentGreen, 28, FontStyle.Bold);
        _btnNewAccount.Click += async (_, _) => await RunExclusiveAsync(() => EnsureAtLeastOneAccountAsync(isMandatory: false));
        rowAcc.Controls.Add(_cmbAccounts, 0, 0);
        rowAcc.Controls.Add(_btnNewAccount, 1, 0);

        _lblDbSummary = new Label
        {
            Dock = DockStyle.Fill,
            MinimumSize = new Size(0, S(38)),
            AutoSize = true,
            ForeColor = Color.FromArgb(203, 213, 224),
            Font = new Font("Segoe UI", 8.5f),
            Margin = new Padding(S(2), S(2), S(2), S(4))
        };

        var row1 = CreateCardFlowRow(marginBottom: 2);
        _btnImportSave = CreateButton(Loc.T("LNC_BTN_IMP_SAVE", "📥 Import Save"), AccentBlue, 29);
        _btnExportSave = CreateButton(Loc.T("LNC_BTN_EXP_SAVE", "📤 Export JSON"), AccentTeal, 29);
        _btnRenameAccount = CreateButton(Loc.T("LNC_BTN_RENAME", "Đổi tên"), BtnNeutral, 29);
        _btnResetAccount = CreateButton(Loc.T("LNC_BTN_RESET_ACC", "Reset Acc"), AccentAmber, 29);
        _btnDeleteAccount = CreateButton(Loc.T("LNC_BTN_DELETE_ACC", "Xóa Acc"), AccentRed, 29);

        _btnImportSave.Click += async (_, _) => await RunExclusiveAsync(ImportSaveFileDialogAsync);
        _btnExportSave.Click += (_, _) => ExportActiveAccountJson();
        _btnRenameAccount.Click += async (_, _) => await RunExclusiveAsync(RenameActiveAccountAsync);
        _btnResetAccount.Click += async (_, _) => await RunExclusiveAsync(ResetActiveAccountAsync);
        _btnDeleteAccount.Click += async (_, _) => await RunExclusiveAsync(DeleteActiveAccountAsync);
        row1.Controls.AddRange([_btnImportSave, _btnExportSave, _btnRenameAccount, _btnResetAccount, _btnDeleteAccount]);

        var row2 = CreateCardFlowRow(marginTop: 2);
        _btnBackupDb = CreateButton(Loc.T("LNC_BTN_BACKUP_DB", "Backup DB"), BtnNeutral, 27);
        _btnRestoreDb = CreateButton(Loc.T("LNC_BTN_RESTORE_DB", "Khôi phục DB"), BtnNeutral, 27);
        var btnOpenData = CreateButton("📂 Data", BtnNeutral, 27);
        var btnOpenCsv = CreateButton("📂 CSV", BtnNeutral, 27);
        var btnOpenBundle = CreateButton("📂 Bundle", BtnNeutral, 27);

        _btnBackupDb.Click += (_, _) => BackupDatabase();
        _btnRestoreDb.Click += async (_, _) => await RunExclusiveAsync(RestoreDatabaseAsync);
        btnOpenData.Click += (_, _) => OpenPathInShell(Path.GetDirectoryName(_settings.ReadServerAppConfig(_appRoot).DatabaseFullPath) ?? _appRoot, createDir: true);
        btnOpenCsv.Click += (_, _) => OpenPathInShell(_settings.GetConfigTableDir(_appRoot), createDir: true);
        btnOpenBundle.Click += (_, _) => OpenPathInShell(_settings.ReadServerAppConfig(_appRoot).CustomBundlesFullPath, createDir: true);
        row2.Controls.AddRange([_btnBackupDb, _btnRestoreDb, btnOpenData, btnOpenCsv, btnOpenBundle]);

        if (!_isReleaseMode)
        {
            var btnOpenHandoff = CreateButton("HANDOFF.md", BtnNeutral, 27);
            btnOpenHandoff.Click += (_, _) => OpenPathInShell(_settings.GetHandoffPath(_appRoot));
            row2.Controls.Add(btnOpenHandoff);
        }

        layout.Controls.Add(rowAcc, 0, 0);
        layout.Controls.Add(_lblDbSummary, 0, 1);
        layout.Controls.Add(row1, 0, 2);
        layout.Controls.Add(row2, 0, 3);
        box.Controls.Add(layout);
        return box;
    }

    private Control BuildLogToolbar()
    {
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0, 0, 0, 4)
        };

        bar.Controls.Add(new Label
        {
            Text = Loc.T("LNC_LOGS_LABEL", "Logs thời gian thực:"),
            ForeColor = FgMuted,
            AutoSize = true,
            Margin = new Padding(2, 6, 12, 0)
        });

        _chkAutoScroll = new CheckBox
        {
            Text = Loc.T("LNC_CHK_AUTOSCROLL", "Tự cuộn xuống cuối"),
            Checked = true,
            AutoSize = true,
            ForeColor = FgPrimary,
            Margin = new Padding(0, 4, 12, 0)
        };

        var btnClear = CreateButton(Loc.T("LNC_BTN_CLEAR_LOG", "Xóa log tab hiện tại"), BtnNeutral, 26);
        btnClear.Click += (_, _) => GetActiveLogBox()?.Clear();

        var btnCopy = CreateButton(Loc.T("LNC_BTN_COPY_LOG", "Copy log tab hiện tại"), BtnNeutral, 26);
        btnCopy.Click += (_, _) =>
        {
            var box = GetActiveLogBox();
            if (box is not null && !string.IsNullOrEmpty(box.Text))
                Clipboard.SetText(box.Text);
        };

        bar.Controls.AddRange([_chkAutoScroll, btnClear, btnCopy]);
        return bar;
    }

    private Control BuildLogTabs()
    {
        _tabLogs = new TabControl { Dock = DockStyle.Fill, Margin = new Padding(0) };
        _rtbServerLog = CreateLogBox();
        _rtbFridaLog = CreateLogBox();
        _rtbLauncherLog = CreateLogBox();

        _tabLogs.TabPages.Add(CreateLogTab(Loc.T("LNC_TAB_SERVER_LOG", "Server Log (AOOfflineServer)"), _rtbServerLog));
        _tabLogs.TabPages.Add(CreateLogTab(Loc.T("LNC_TAB_LAUNCHER_LOG", "Launcher Log / ADB"), _rtbLauncherLog));
        if (!_isReleaseMode)
            _tabLogs.TabPages.Add(CreateLogTab(Loc.T("LNC_TAB_FRIDA_LOG", "Frida Log (Dev Legacy)"), _rtbFridaLog));
        return _tabLogs;
    }

    #region Layout Helpers

    private static TableLayoutPanel CreateCardBodyLayout(int rows)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = rows,
            Font = new Font("Segoe UI", 9f, FontStyle.Regular)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < rows; i++)
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        return layout;
    }

    private FlowLayoutPanel CreateCardFlowRow(int marginTop = 0, int marginBottom = 0) => new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = true,
        Margin = new Padding(0, S(marginTop), 0, S(marginBottom))
    };

    private GroupBox CreateCardGroup(string title) => new()
    {
        Text = title,
        Dock = DockStyle.Fill,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        BackColor = BgCard,
        ForeColor = Color.FromArgb(144, 205, 244),
        Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
        Padding = new Padding(S(10), S(8), S(10), S(8)),
        Margin = new Padding(0)
    };

    private Label CreateStatusBadge(string text, Color backColor) => new()
    {
        Text = text,
        AutoSize = true,
        BackColor = backColor,
        ForeColor = Color.White,
        Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
        Padding = new Padding(S(9), S(4), S(9), S(4)),
        Margin = new Padding(0, 0, S(8), S(2))
    };

    private Label CreateInlineLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = FgMuted,
        Font = new Font("Segoe UI", 9f),
        Margin = new Padding(S(2), S(6), S(3), S(2))
    };

    private NumericUpDown CreateNumeric(int min, int max, int val, int width) => new()
    {
        Minimum = min,
        Maximum = max,
        Value = val,
        Width = S(width),
        BackColor = BgInput,
        ForeColor = FgPrimary,
        BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Segoe UI", 9f),
        Margin = new Padding(S(2), S(2), S(8), S(2))
    };

    private TextBox CreateTextBox(string text, int width) => new()
    {
        Text = text,
        Width = S(width),
        BackColor = BgInput,
        ForeColor = FgPrimary,
        BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Segoe UI", 9f),
        Margin = new Padding(S(2), S(2), S(6), S(2))
    };

    private Button CreateButton(
        string text,
        Color backColor,
        int height,
        FontStyle style = FontStyle.Regular,
        int minWidth = 0)
    {
        var btn = new Button
        {
            Text = text,
            UseMnemonic = false,
            BackColor = backColor,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(S(minWidth), S(height)),
            Padding = new Padding(S(9), S(3), S(9), S(3)),
            Font = new Font("Segoe UI", 8.8f, style),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, S(5), S(5))
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }

    private static RichTextBox CreateLogBox() => new()
    {
        Dock = DockStyle.Fill,
        BackColor = BgLog,
        ForeColor = FgPrimary,
        Font = new Font("Consolas", 9.5f),
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        WordWrap = false,
        DetectUrls = false,
        HideSelection = false
    };

    private static TabPage CreateLogTab(string title, RichTextBox box)
    {
        var page = new TabPage(title) { BackColor = BgLog, Padding = new Padding(4) };
        page.Controls.Add(box);
        return page;
    }

    private RichTextBox? GetActiveLogBox() => _tabLogs.SelectedTab?.Controls.OfType<RichTextBox>().FirstOrDefault();

    #endregion

    #region Settings & UI Sync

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
            AppendLauncherLog($"[Config] Đã lưu appsettings.json: ListenPort={port}, SkipForceTutorial={skip}", Color.LightGreen);
            if (_serverProcess?.IsRunning == true)
                AppendLauncherLog("[Config] Lưu ý: Server đang chạy — bấm 'Restart' để áp dụng cấu hình mới.", Color.Gold);
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[Config ERR] Không lưu được appsettings.json: {ex.Message}", Color.Salmon);
        }
    }

    private void RefreshBundleStatus()
    {
        if (IsDisposed) return;
        var cfg = _settings.ReadServerAppConfig(_appRoot);
        var st = _bundleSvc.Inspect(_appRoot, cfg.CacheFullPath, cfg.CustomBundlesFullPath, cfg.EnObbFullPath, cfg.MasterFullPath, cfg.SpawnListFullPath);
        _lblBundleSummary.Text = st.Summary;
        _lblBundleSummary.ForeColor = st.IsReady ? Color.LightGreen : Color.Gold;
        _lblBundleBadge.Text = st.IsReady
            ? Loc.F("LNC_BADGE_BUNDLE_OK", "Bundle: Ready ({0})", st.CurrentTotal.ToString("N0"))
            : Loc.T("LNC_BADGE_BUNDLE_MISS", "Bundle: Missing");
        _lblBundleBadge.BackColor = st.IsReady ? AccentGreen : AccentAmber;
    }

    private void RefreshVersionBadge(string? availableVersion = null)
    {
        if (IsDisposed || _lblVersionBadge is null) return;
        var inst = _patchSvc.ReadInstalledVersion(_appRoot);
        if (!string.IsNullOrWhiteSpace(availableVersion) && SemVerUtil.Compare(availableVersion, inst.Version) > 0)
        {
            _lblVersionBadge.Text = Loc.F("LNC_UPD_BADGE_NEW_FMT", "Ver: v{0} (New: v{1})", inst.Version, availableVersion);
            _lblVersionBadge.BackColor = AccentAmber;
        }
        else
        {
            _lblVersionBadge.Text = Loc.F("LNC_UPD_BADGE_FMT", "Ver: v{0}", inst.Version);
            _lblVersionBadge.BackColor = BtnNeutral;
        }
    }

    private void RefreshAccountsUi(bool silent = false)
    {
        if (IsDisposed) return;
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        var (activeId, accounts) = _dbMgr.ListAccounts(dbPath);
        _accounts = accounts;
        _activeAccountId = activeId;

        _suppressAccountEvents = true;
        try
        {
            var prevSignature = string.Join("|", _cmbAccounts.Items.Cast<string>());
            var nextItems = accounts.Select(a => a.DisplayName).ToList();
            var nextSignature = string.Join("|", nextItems);
            if (!string.Equals(prevSignature, nextSignature, StringComparison.Ordinal))
            {
                _cmbAccounts.Items.Clear();
                foreach (var item in nextItems) _cmbAccounts.Items.Add(item);
            }
            var idx = accounts.FindIndex(a => a.Id == activeId);
            if (idx >= 0 && _cmbAccounts.SelectedIndex != idx)
                _cmbAccounts.SelectedIndex = idx;
            else if (idx < 0 && accounts.Count > 0 && _cmbAccounts.SelectedIndex != 0)
                _cmbAccounts.SelectedIndex = 0;
        }
        finally
        {
            _suppressAccountEvents = false;
        }

        var info = _dbMgr.Inspect(dbPath);
        if (!info.Exists || accounts.Count == 0)
        {
            _lblDbSummary.Text = Loc.T("LNC_DB_EMPTY_FMT", "Chưa có tài khoản! Bấm '➕ Tạo mới' hoặc '📥 Import Save'.");
            _lblDbSummary.ForeColor = Color.Gold;
            _lblAccountBadge.Text = Loc.T("LNC_BADGE_ACC_NONE", "Tài khoản: Chưa có");
            _lblAccountBadge.BackColor = AccentAmber;
        }
        else
        {
            var kb = Math.Max(1, info.FileSizeBytes / 1024);
            _lblDbSummary.Text = Loc.F("LNC_DB_SUMMARY_WITH_FILE", "DB: {0} ({1} KB)\n{2}", Path.GetFileName(dbPath), kb, info.PlayerSummary);
            _lblDbSummary.ForeColor = Color.FromArgb(203, 213, 224);
            var active = accounts.FirstOrDefault(a => a.Id == activeId) ?? accounts[0];
            _lblAccountBadge.Text = Loc.F("LNC_ACC_BADGE_FMT", "Acc: {0} (#{1})", active.Label, active.Id);
            _lblAccountBadge.BackColor = AccentBlue;
        }
        if (!silent) UpdateUiState();
    }

    private void UpdateUiState()
    {
        if (IsDisposed) return;
        bool serverRunning = _serverProcess?.IsRunning == true;
        bool fridaRunning = _fridaProcess?.IsRunning == true;
        bool legacyMode = !_isReleaseMode && string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase);

        _lblServerBadge.Text = serverRunning
            ? Loc.F("LNC_BADGE_SRV_ON", "Server: Running (:{0})", (int)_numServerPort.Value)
            : Loc.T("LNC_BADGE_SRV_OFF", "Server: Đang tắt");
        _lblServerBadge.BackColor = serverRunning ? AccentGreen : AccentRed;

        _lblBridgeBadge.Text = !string.IsNullOrWhiteSpace(_activeGameSerial)
            ? Loc.F("LNC_BADGE_DEV_OK", "Thiết bị: {0}", _activeGameSerial)
            : (_bridgeReady ? Loc.F("LNC_BADGE_DEV_OK", "Thiết bị: {0}", _bridgeInfo) : (fridaRunning ? "Frida Hook: Active" : Loc.T("LNC_BADGE_DEV_NONE", "Thiết bị: Chưa kết nối")));
        _lblBridgeBadge.BackColor = !string.IsNullOrWhiteSpace(_activeGameSerial)
            ? AccentGreen
            : (_bridgeReady ? AccentTeal : (fridaRunning ? AccentBlue : BtnNeutral));

        if (_opLock.CurrentCount > 0)
        {
            _btnStartServer.Enabled = !serverRunning;
            _btnStopServer.Enabled = serverRunning;
            _btnRestartServer.Enabled = serverRunning;
            bool hasAcc = _accounts.Count > 0;
            _btnExportSave.Enabled = hasAcc;
            _btnRenameAccount.Enabled = hasAcc;
            _btnResetAccount.Enabled = hasAcc;
            _btnDeleteAccount.Enabled = hasAcc;
            if (_btnSpawnHook is not null) _btnSpawnHook.Enabled = legacyMode && !fridaRunning;
            if (_btnAttachHook is not null) _btnAttachHook.Enabled = legacyMode && !fridaRunning;
            if (_btnStopHook is not null) _btnStopHook.Enabled = legacyMode && fridaRunning;
        }
    }

    private async Task RunExclusiveAsync(Func<Task> action)
    {
        if (!await _opLock.WaitAsync(0))
        {
            AppendLauncherLog("[Launcher] Đang có tác vụ khác chạy, vui lòng đợi xong.", Color.Gold);
            return;
        }
        SetActionButtonsEnabled(false);
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[ERROR] {ex.Message}", Color.Salmon);
        }
        finally
        {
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
        var btns = new List<Button>
        {
            _btnStartAll, _btnStopAll, _btnImportBundle, _btnCheckUpdate, _btnApplyPatch,
            _btnStartServer, _btnStopServer, _btnRestartServer, _btnCheckHealth, _btnReloadCsv,
            _btnScanDevices, _btnConnectManual, _btnInstallApk, _btnLaunchGame, _btnLanMode, _btnForceStopGame, _btnClearClientPrefs,
            _btnNewAccount, _btnImportSave, _btnExportSave, _btnRenameAccount, _btnResetAccount, _btnDeleteAccount,
            _btnBackupDb, _btnRestoreDb
        };
        if (_btnRebuildServer is not null) btns.Add(_btnRebuildServer);
        if (_btnSyncMaster is not null) btns.Add(_btnSyncMaster);
        if (_btnBuildLoc is not null) btns.Add(_btnBuildLoc);
        _cmbLanguage.Enabled = enabled;
        if (_btnAutoDetectMuMu is not null) btns.Add(_btnAutoDetectMuMu);
        if (_btnLaunchMuMu is not null) btns.Add(_btnLaunchMuMu);
        if (_btnSetupBridge is not null) btns.Add(_btnSetupBridge);
        if (_btnSpawnHook is not null) btns.Add(_btnSpawnHook);
        if (_btnAttachHook is not null) btns.Add(_btnAttachHook);
        if (_btnStopHook is not null) btns.Add(_btnStopHook);

        foreach (var b in btns) b.Enabled = enabled;
        if (enabled) UpdateUiState();
    }

    #endregion

    #region Start All / Server / Bundle Actions

    private async Task StartAllAndPlayAsync()
    {
        await RunExclusiveAsync(async () =>
        {
            SaveLauncherSettingsFromUi();

            // 1. Mandatory account gate
            if (_accounts.Count == 0 || _activeAccountId <= 0)
            {
                if (!await EnsureAtLeastOneAccountAsync(isMandatory: false))
                {
                    AppendLauncherLog("[Start All] Hủy vì chưa có tài khoản nào.", Color.Gold);
                    return;
                }
            }

            // 2. Bundle check in Release Mode
            var cfg = _settings.ReadServerAppConfig(_appRoot);
            if (_isReleaseMode)
            {
                var st = _bundleSvc.Inspect(_appRoot, cfg.CacheFullPath, cfg.CustomBundlesFullPath, cfg.EnObbFullPath, cfg.MasterFullPath, cfg.SpawnListFullPath);
                if (!st.IsReady)
                {
                    var ask = MessageBox.Show(
                        this,
                        Loc.T("LNC_MISSING_BUNDLE_MSG", "Server chưa có đủ dữ liệu Bundle! Hãy bơm AO_BundlePack.zip trước khi chơi.\n\nMở hộp thoại chọn gói Bundle ngay?"),
                        Loc.T("LNC_MISSING_BUNDLE_TITLE", "Thiếu gói Bundle"),
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning);
                    if (ask == DialogResult.Yes)
                        await ImportBundlePackInteractiveAsync(_bundleSvc.FindNearbyPacks(_appRoot).FirstOrDefault());
                    return;
                }
            }

            int serverPort = (int)_numServerPort.Value;
            bool legacyFrida = !_isReleaseMode && string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase);

            AppendLauncherLog("=== [Start All & Play] Khởi chạy toàn hệ thống ===", Color.LightSkyBlue);

            if (legacyFrida)
            {
                int fridaPort = _numFridaPort is not null ? (int)_numFridaPort.Value : 27042;
                if (!await SetupFridaBridgeCoreAsync(serverPort, fridaPort)) return;
                if (!await StartServerCoreAsync(serverPort)) return;
                await StartFridaHookCoreAsync(attach: false, fridaPort);
                _tabLogs.SelectedIndex = 0;
                AppendLauncherLog("=== [Start All & Play — Legacy Frida] Sẵn sàng! ===", Color.LightGreen);
                return;
            }

            // Universal Zero-Root Patched APK Flow!
            if (_devices.Count == 0)
                await ScanDevicesAsync();

            var serial = _txtAdbSerial.Text.Trim();
            if (string.IsNullOrWhiteSpace(serial))
            {
                AppendLauncherLog("[Start All] Chưa thấy giả lập / thiết bị Android nào bật ADB Debugging!", Color.Gold);
                MessageBox.Show(
                    this,
                    Loc.T("LNC_NO_EMU_MSG", "Chưa tìm thấy giả lập hoặc thiết bị Android nào!\n\nHãy mở giả lập (MuMu / LDPlayer / BlueStacks / Nox / MEmu / AVD), bật 'ADB Debugging', rồi bấm '🔍 Quét'."),
                    Loc.T("LNC_NO_EMU_TITLE", "Chưa kết nối giả lập"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            var adb = _settings.ResolveAdbExePath(_appRoot);
            var devInfo = await _emu.InspectDeviceAsync(adb, serial, _settings.PackageName);
            if (devInfo is null)
            {
                AppendLauncherLog($"[Start All ERR] Thiết bị {serial} chưa online qua ADB.", Color.Salmon);
                return;
            }
            if (!devInfo.SupportsArm)
            {
                AppendLauncherLog($"[WARN] {devInfo.DisplayName} thiếu ARM ABI ({devInfo.AbiList}) — game có thể không chạy được!", Color.Gold);
            }
            var targetGameLang = Loc.GameLanguage;
            if (!devInfo.ApkInstalled)
            {
                var apkPath = _settings.GetBundledApkPath(_appRoot, targetGameLang);
                if (File.Exists(apkPath))
                {
                    var askInstall = MessageBox.Show(
                        this,
                        Loc.F("LNC_APK_ASK_INSTALL", "Thiết bị {0} (Android {1}) chưa cài game.\nBạn có muốn tự động cài đặt {2} ngay không?", devInfo.EmulatorGuess, devInfo.AndroidVersion, Path.GetFileName(apkPath)),
                        Loc.T("LNC_LANG_APK_SYNC_TITLE", "Cài đặt Client APK"),
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (askInstall == DialogResult.Yes)
                    {
                        if (!await InstallApkCoreAsync(adb, serial, apkPath, targetGameLang)) return;
                    }
                    else
                    {
                        return;
                    }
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
                    AppendLauncherLog(Loc.F("LNC_LANG_APK_SYNC_LOG", "[APK] Installed APK lang ({0}) != target ({1}). Installing {2}...", installedLang, targetGameLang, expectedName), Color.LightSkyBlue);
                    await _emu.ForceStopGameAsync(adb, serial, _settings.PackageName);
                    if (!await InstallApkCoreAsync(adb, serial, targetApk, targetGameLang)) return;
                }
            }

            if (!await StartServerCoreAsync(serverPort)) return;

            var guard = await EnsureSingleEmulatorGameGuardAsync(adb, serial);
            if (!guard.Allowed)
            {
                AppendLauncherLog($"[Guard] {guard.BlockReason}", Color.Gold);
                MessageBox.Show(this, guard.BlockReason, Loc.T("LNC_GUARD_ACTIVE_TITLE", "Đang có phiên game hoạt động"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                UpdateUiState();
                return;
            }

            var rev = await _emu.SetupReverseTunnelAsync(adb, serial, serverPort, msg => AppendLauncherLog(msg, FgMuted));
            if (!rev.Ok)
            {
                AppendLauncherLog($"[ADB ERR] {rev.Message}", Color.Salmon);
                return;
            }
            _bridgeReady = true;
            _bridgeInfo = $"{devInfo.EmulatorGuess} ({serial})";

            var launch = await _emu.LaunchGameAsync(adb, serial, _settings.PackageName);
            if (launch.Ok)
            {
                _activeGameSerial = serial;
                AppendLauncherLog($"[Game] {launch.Message}", Color.LightGreen);
            }
            else
            {
                AppendLauncherLog($"[Game ERR] {launch.Message}", Color.Salmon);
            }
            _tabLogs.SelectedIndex = 0;
            UpdateUiState();
            AppendLauncherLog("=== [Start All & Play] Sẵn sàng! Chơi trực tiếp trên giả lập (0 Root / 0 Frida) ===", Color.LightGreen);
        });
    }

    private async Task StopAllUserActionAsync()
    {
        await RunExclusiveAsync(async () =>
        {
            AppendLauncherLog("=== [Stop All] Đang dừng Game, Hook & Offline Server ===", Color.Gold);
            await StopAllProcessesAsync(stopGameOnAdb: !string.IsNullOrWhiteSpace(_txtAdbSerial.Text));
            AppendLauncherLog("=== [Stop All] Hoàn tất ===", Color.LightGreen);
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
                if (fs.Ok) AppendLauncherLog($"[ADB] {fs.Message} ({s})", FgMuted);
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
                Title = Loc.T("LNC_BUNDLE_DLG_TITLE", "Chọn file AO_BundlePack.zip (hoặc mảnh .zip.001)"),
                Filter = "AO Bundle Pack (*.zip;*.zip.001)|*.zip;*.zip.001|All files (*.*)|*.*",
                InitialDirectory = _appRoot
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            packPath = dlg.FileName;
        }

        if (_serverProcess?.IsRunning == true)
        {
            AppendLauncherLog("[Bundle] Dừng server tạm thời trước khi bơm Bundle...", Color.Gold);
            await StopServerCoreAsync();
        }

        _prgBundle.Value = 0;
        _prgBundle.Visible = true;
        AppendLauncherLog($"[Bundle] Đang bơm gói dữ liệu từ: {packPath} -> {_appRoot}", Color.LightSkyBlue);

        var progress = new Progress<BundleImportProgress>(p =>
        {
            SafeUi(() =>
            {
                int pct = p.TotalFiles > 0 ? Math.Clamp((int)(p.FilesDone * 100L / p.TotalFiles), 0, 100) : 0;
                _prgBundle.Value = pct;
                double mbDone = p.BytesDone / (1024.0 * 1024.0);
                double mbTot = p.TotalBytes / (1024.0 * 1024.0);
                _lblBundleSummary.Text = Loc.F("LNC_BUNDLE_PROGRESS_FMT", "Đang bơm: {0}/{1} files ({2}%)", p.FilesDone.ToString("N0"), p.TotalFiles.ToString("N0"), pct);
                _lblBundleSummary.ForeColor = Color.LightSkyBlue;
            });
        });

        try
        {
            var res = await _bundleSvc.ImportBundlePackAsync(packPath, _appRoot, progress);
            AppendLauncherLog(
                $"[Bundle OK] Đã bơm {res.FilesDone:N0} files ({res.BytesDone / (1024.0 * 1024.0):F1} MB) vào server local!",
                Color.LightGreen);
        }
        finally
        {
            _prgBundle.Visible = false;
            RefreshBundleStatus();
        }
    }

    private async Task<bool> StartServerCoreAsync(int serverPort)
    {
        if (_serverProcess?.IsRunning == true)
        {
            AppendLauncherLog($"[Server] Server đang chạy (PID {_serverProcess.ProcessId}).", Color.LightGreen);
            return true;
        }

        var exePath = _settings.GetServerExePath(_appRoot);
        if (!File.Exists(exePath))
        {
            if (_isReleaseMode)
            {
                AppendLauncherLog($"[Server ERR] Không tìm thấy {exePath}!", Color.Salmon);
                return false;
            }
            AppendLauncherLog("[Server] Chưa thấy AOOfflineServer.exe, tự động build...", Color.Gold);
            if (!await BuildServerProjectAsync()) return false;
        }

        foreach (var procName in new[] { "AOOfflineServer", "AOPrivateServer" })
        {
            foreach (var existing in Process.GetProcessesByName(procName))
            {
                AppendLauncherLog($"[Server] Đóng tiến trình {procName} cũ (PID {existing.Id})...", Color.Gold);
                try { existing.Kill(entireProcessTree: true); existing.WaitForExit(3000); }
                catch { }
                finally { existing.Dispose(); }
            }
        }

        var workDir = _settings.GetServerWorkDir(_appRoot);
        AppendLauncherLog($"[Server] Starting {exePath} (cwd={workDir})...", Color.LightSkyBlue);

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
                AppendLauncherLog($"[Server] Process exited (code={code}).", code == 0 ? FgMuted : Color.Salmon);
                UpdateUiState();
            }));

        var deadline = DateTime.UtcNow.AddSeconds(25);
        while (DateTime.UtcNow < deadline)
        {
            if (_serverProcess is null || !_serverProcess.IsRunning)
            {
                AppendLauncherLog("[Server ERR] Server thoát sớm khi khởi động. Xem tab Server Log.", Color.Salmon);
                return false;
            }
            var (ok, _) = await _mumuAdb.CheckServerHealthAsync(serverPort);
            if (ok)
            {
                AppendLauncherLog($"[Server] /health OK tại http://127.0.0.1:{serverPort}/health", Color.LightGreen);
                UpdateUiState();
                RefreshAccountsUi(silent: true);
                return true;
            }
            await Task.Delay(350);
        }

        AppendLauncherLog($"[Server ERR] Timeout chờ /health trên port {serverPort}.", Color.Salmon);
        return false;
    }

    private async Task StopServerCoreAsync()
    {
        if (_serverProcess is null) return;
        AppendLauncherLog("[Server] Đang tắt AOOfflineServer...", Color.Gold);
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
            foreach (var line in res.StdOut.Split('\n')) AppendLauncherLog($"  {line.TrimEnd('\r')}", FgMuted);
        if (!string.IsNullOrWhiteSpace(res.StdErr))
            foreach (var line in res.StdErr.Split('\n')) AppendLauncherLog($"  [ERR] {line.TrimEnd('\r')}", Color.Salmon);
        return res.ExitCode == 0;
    }

    private async Task RebuildServerAsync()
    {
        if (_serverProcess?.IsRunning == true) await StopServerCoreAsync();
        if (await BuildServerProjectAsync())
            AppendLauncherLog("[Build] Rebuild AOOfflineServer thành công!", Color.LightGreen);
    }

    private async Task CheckHealthAsync()
    {
        var (ok, detail) = await _mumuAdb.CheckServerHealthAsync((int)_numServerPort.Value);
        AppendLauncherLog(ok ? $"[/health OK] {detail}" : $"[/health FAIL] {detail}", ok ? Color.LightGreen : Color.Salmon);
    }

    private async Task ReloadServerConfigActionAsync()
    {
        var (ok, detail) = await _mumuAdb.ReloadServerConfigAsync((int)_numServerPort.Value);
        AppendLauncherLog(ok ? $"[Reload CSV OK] {detail}" : $"[Reload CSV ERR] {detail}", ok ? Color.LightGreen : Color.Salmon);
    }

    private async Task SyncMasterToClientAsync()
    {
        var scriptPath = _settings.GetSyncMasterScriptPath(_appRoot);
        if (!File.Exists(scriptPath))
        {
            AppendLauncherLog($"[Sync ERR] Không tìm thấy: {scriptPath}", Color.Salmon);
            return;
        }
        var port = (int)_numServerPort.Value;
        var args = _serverProcess?.IsRunning == true
            ? $"\"{scriptPath}\" --reload-url http://127.0.0.1:{port}/admin/reload-config"
            : $"\"{scriptPath}\"";
        var res = await ManagedProcess.RunOneShotAsync(_settings.PythonExe, args, _appRoot, 120000);
        AppendLauncherLog(res.ExitCode == 0 ? "[Sync Master] Hoàn tất!" : $"[Sync Master ERR] exit={res.ExitCode}", res.ExitCode == 0 ? Color.LightGreen : Color.Salmon);
    }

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
            AppendLauncherLog(Loc.F("LNC_UPD_CHECK_ERR_LOG", "[Update ERR] Failed to check update: {0}", ex.Message), Color.Salmon);
            MessageBox.Show(
                this,
                Loc.F("LNC_UPD_CHECK_ERR_MSG", "Could not check for updates:\n{0}\n\nYou can also download a .zip patch from Discord and use 'Apply Patch (.zip)'.", ex.Message),
                Loc.T("LNC_UPD_TITLE", "Check Update"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        int cmp = SemVerUtil.Compare(feed.Version, installed.Version);
        if (cmp <= 0)
        {
            RefreshVersionBadge();
            AppendLauncherLog(Loc.F("LNC_UPD_UPTODATE_LOG", "[Update] Up to date (v{0}).", installed.Version), Color.LightGreen);
            MessageBox.Show(
                this,
                Loc.F("LNC_UPD_UPTODATE_MSG", "You are already on the latest version (v{0}).", installed.Version),
                Loc.T("LNC_UPD_TITLE", "Check Update"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        RefreshVersionBadge(feed.Version);
        if (string.IsNullOrWhiteSpace(feed.PatchUrl))
        {
            MessageBox.Show(
                this,
                Loc.F("LNC_UPD_NO_URL_MSG", "Version v{0} was announced without a direct download link. Please check Discord for the patch.", feed.Version),
                Loc.T("LNC_UPD_TITLE", "Update Available"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        bool requiresApk = SemVerUtil.Compare(feed.MinApkVersion, installed.ApkVersion) > 0
            || !string.IsNullOrWhiteSpace(feed.ApkNotice);
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;

        using var dlg = new UpdateConfirmDialog(
            isOnline: true,
            installed,
            feed.Version,
            feed.SizeBytes,
            fileCount: 0,
            feed.IncludesLauncher,
            requiresApk,
            feed.MinApkVersion,
            feed.ApkNotice,
            feed.Changelog,
            readOnlyPreview: !_isReleaseMode,
            async (prog, ct) =>
            {
                await StopAllProcessesAsync(stopGameOnAdb: !string.IsNullOrWhiteSpace(_activeGameSerial));
                var tempZip = Path.Combine(Path.GetTempPath(), $"AO_Patch_v{feed.Version}_{Guid.NewGuid():N}.zip");
                try
                {
                    await _patchSvc.DownloadPatchAsync(feed, tempZip, prog, ct);
                    return await _patchSvc.ApplyPatchZipAsync(tempZip, _appRoot, _dbMgr, dbPath, _isReleaseMode, prog, ct);
                }
                finally
                {
                    try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
                }
            });

        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result is not null)
        {
            HandlePostPatchResult(dlg.Result);
        }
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
            AppendLauncherLog(Loc.F("LNC_UPD_INVALID_ZIP_LOG", "[Update ERR] Invalid patch: {0}", ex.Message), Color.Salmon);
            MessageBox.Show(
                this,
                Loc.F("LNC_UPD_INVALID_ZIP_MSG", "This patch file was rejected:\n{0}", ex.Message),
                Loc.T("LNC_UPD_TITLE_OFFLINE", "Apply Patch"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        var m = inspection.Manifest;
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        using var dlg = new UpdateConfirmDialog(
            isOnline: false,
            installed,
            m.Version,
            inspection.ArchiveSizeBytes,
            m.Files.Count,
            m.IncludesLauncher,
            inspection.RequiresApkUpdate,
            m.MinApkVersion,
            m.ApkNotice,
            m.Changelog,
            readOnlyPreview: !_isReleaseMode,
            async (prog, ct) =>
            {
                await StopAllProcessesAsync(stopGameOnAdb: !string.IsNullOrWhiteSpace(_activeGameSerial));
                return await _patchSvc.ApplyPatchZipAsync(pick.FileName, _appRoot, _dbMgr, dbPath, _isReleaseMode, prog, ct);
            });

        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result is not null)
        {
            HandlePostPatchResult(dlg.Result);
        }
    }

    private void HandlePostPatchResult(PatchApplyResult res)
    {
        AppendLauncherLog($"[Update OK] {res.Message}", Color.LightGreen);
        if (!string.IsNullOrWhiteSpace(res.BackupDbPath))
            AppendLauncherLog($"[Update] DB backup saved: {res.BackupDbPath}", FgMuted);

        RefreshVersionBadge();
        RefreshBundleStatus();

        if (res.RequiresApkUpdate)
        {
            var msg = string.IsNullOrWhiteSpace(res.ApkNotice)
                ? Loc.F("LNC_UPD_APK_WARN_DEFAULT", "This update requires Client APK v{0}. Download the new APK from Discord, put it in client\\ (or drag into your emulator), then click 'Install APK'.", res.MinApkVersion)
                : res.ApkNotice;
            MessageBox.Show(this, msg, Loc.T("LNC_UPD_APK_TITLE", "New Client APK Required"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        if (res.ShouldCloseLauncherForSwap)
        {
            MessageBox.Show(
                this,
                Loc.F("LNC_UPD_RESTART_POPUP", "Server updated to v{0}. The Launcher will now restart to finish updating itself.", res.NewVersion),
                Loc.T("LNC_UPD_TITLE", "Update Complete"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            _shutdownCompleted = true;
            Program.RequestExternalSwapOnExit(res.SwapScriptPath);
            SafeUi(Close);
        }
        else if (!res.RequiresApkUpdate)
        {
            MessageBox.Show(this, res.Message, Loc.T("LNC_UPD_TITLE", "Update Complete"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private async Task BuildLocalizationAsync()
    {
        var scriptPath = Path.Combine(_appRoot, "scripts", "build_localization.py");
        if (!File.Exists(scriptPath))
        {
            AppendLauncherLog($"[Loc ERR] Missing: {scriptPath}", Color.Salmon);
            return;
        }
        AppendLauncherLog(Loc.T("LNC_LOC_BUILD_START", "[Loc] Running build_localization.py --compile --verify ..."), Color.LightSkyBlue);
        var res = await ManagedProcess.RunOneShotAsync(_settings.PythonExe, $"\"{scriptPath}\" --compile --verify", _appRoot, 300000);
        AppendLauncherLog(res.ExitCode == 0
            ? Loc.T("LNC_LOC_BUILD_OK", "[Loc OK] Localization compiled & verified!")
            : Loc.F("LNC_LOC_BUILD_ERR", "[Loc ERR] Exit code={0}", res.ExitCode),
            res.ExitCode == 0 ? Color.LightGreen : Color.Salmon);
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
            AppendLauncherLog(Loc.F("LNC_LANG_ALREADY_MSG", "Đã ở sẵn ngôn ngữ [{0}], bỏ qua thay đổi.", modeLabel), Color.Gold);
            MessageBox.Show(
                this,
                Loc.F("LNC_LANG_ALREADY_MSG", "Bạn đang ở sẵn ngôn ngữ đã chọn [{0}]. Bỏ qua thay đổi.", modeLabel),
                Loc.T("LNC_LANG_ALREADY_TITLE", "Ngôn ngữ hiện tại"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var (_, oldGameLang) = Loc.ParseMode(currentMode);
        var (_, newGameLang) = Loc.ParseMode(selectedMode);
        bool apkNeedsSwap = !string.Equals(oldGameLang, newGameLang, StringComparison.OrdinalIgnoreCase)
            && (_isReleaseMode || !string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase));
        var expectedApkName = newGameLang == "en" ? "AO_EN_v3.15.3_Offline.apk" : "AO_JP_v3.15.3_Offline.apk";
        var apkLine = apkNeedsSwap
            ? Loc.F("LNC_LANG_CONFIRM_APK_LINE", "• Tự động cài đè APK tương ứng ({0}) lên giả lập (giữ nguyên save)\n", expectedApkName)
            : string.Empty;

        var ask = MessageBox.Show(
            this,
            Loc.F("LNC_LANG_CONFIRM_MSG", "Bạn có muốn chuyển sang ngôn ngữ [{0}]?\n\n• Buộc tắt Game Client đang chạy\n• Dừng Server local\n{1}• Tự khởi động lại Launcher", modeLabel, apkLine),
            Loc.T("LNC_LANG_CONFIRM_TITLE", "Xác nhận đổi ngôn ngữ & khởi động lại"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);

        if (ask != DialogResult.Yes)
        {
            RestoreLanguageComboSelection(currentMode);
            return;
        }

        await RunExclusiveAsync(async () =>
        {
            AppendLauncherLog(Loc.F("LNC_LANG_SWITCHING_LOG", "[Lang] Switching {0} -> {1}...", currentMode, selectedMode), Color.LightSkyBlue);

            // 1. Force-stop game client on active & detected devices, and stop server + Frida
            await StopFridaCoreAsync();
            var adb = _settings.ResolveAdbExePath(_appRoot);
            var stopTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(_activeGameSerial)) stopTargets.Add(_activeGameSerial);
            if (!string.IsNullOrWhiteSpace(_txtAdbSerial.Text)) stopTargets.Add(_txtAdbSerial.Text.Trim());
            foreach (var d in _devices)
                if (!string.IsNullOrWhiteSpace(d.Serial)) stopTargets.Add(d.Serial);

            if (File.Exists(adb))
            {
                foreach (var s in stopTargets)
                {
                    var fs = await _emu.ForceStopGameAsync(adb, s, _settings.PackageName);
                    if (fs.Ok) AppendLauncherLog($"[ADB] {fs.Message} ({s})", FgMuted);
                }
            }
            _activeGameSerial = null;
            await StopServerCoreAsync();

            // 2. If game language changed, auto-install matching APK in-place on connected device
            if (apkNeedsSwap)
            {
                var targetApk = _settings.GetBundledApkPath(_appRoot, newGameLang);
                var targetSerial = _txtAdbSerial.Text.Trim();
                if (!File.Exists(targetApk) || !string.Equals(Path.GetFileName(targetApk), expectedApkName, StringComparison.OrdinalIgnoreCase))
                {
                    AppendLauncherLog(Loc.F("LNC_LANG_APK_MISSING", "[Lang WARN] APK not found: {0}", expectedApkName), Color.Gold);
                }
                else if (string.IsNullOrWhiteSpace(targetSerial) || !File.Exists(adb) || _devices.Count == 0)
                {
                    AppendLauncherLog(Loc.F("LNC_LANG_APK_REMIND", "[Lang] No device connected; {0} will be synced on next launch.", expectedApkName), Color.Gold);
                }
                else
                {
                    await InstallApkCoreAsync(adb, targetSerial, targetApk, newGameLang);
                }
            }

            // 3. Persist language for both Launcher & Server, then request safe self-restart!
            _settings.Language = selectedMode;
            _settings.Save(_appRoot);
            _settings.WriteServerLanguage(_appRoot, newGameLang);

            _shutdownCompleted = true;
            Program.RequestRestartOnExit();
            SafeUi(Close);
        });
    }

    private void RestoreLanguageComboSelection(string mode)
    {
        _suppressSettingEvents = true;
        try
        {
            var prevIdx = Array.FindIndex(LanguageModes, m => string.Equals(m, mode, StringComparison.OrdinalIgnoreCase));
            _cmbLanguage.SelectedIndex = prevIdx >= 0 ? prevIdx : 0;
        }
        finally
        {
            _suppressSettingEvents = false;
        }
    }

    #endregion

    #region Universal Emulator Actions

    private async Task ScanDevicesAsync()
    {
        var adb = _settings.ResolveAdbExePath(_appRoot);
        AppendLauncherLog($"[ADB] Quét thiết bị / giả lập qua {adb} ...", Color.LightSkyBlue);
        var found = await _emu.DiscoverDevicesAsync(adb, _settings.MuMuManagerPath, _settings.PackageName, m => AppendLauncherLog(m, FgMuted));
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
                AppendLauncherLog($"[ADB] Tìm thấy {found.Count} thiết bị: {found[selIdx].DisplayName}", Color.LightGreen);
                if (!found[selIdx].SupportsArm)
                    AppendLauncherLog($"[WARN] Giả lập này không hỗ trợ ARM ({found[selIdx].AbiList})!", Color.Gold);
            }
            else
            {
                _bridgeReady = false;
                _bridgeInfo = Loc.T("LNC_BRIDGE_NOT_FOUND", "Chưa thấy");
                AppendLauncherLog("[ADB] Không tìm thấy giả lập nào đang mở (hãy bật ADB Debugging trên giả lập).", Color.Gold);
            }
        }
        finally
        {
            _suppressSettingEvents = false;
        }
        _settings.AdbSerial = _txtAdbSerial.Text.Trim();
        _settings.Save(_appRoot);

        // Live-check active game session so switching unlocks automatically if user manually closed the game/emulator.
        if (!string.IsNullOrWhiteSpace(_activeGameSerial))
        {
            var (stillRunning, _) = await _emu.IsGameRunningAsync(adb, _activeGameSerial, _settings.PackageName);
            if (!stillRunning)
            {
                AppendLauncherLog($"[Guard] Phiên game trên '{_activeGameSerial}' đã đóng — mở khóa chọn giả lập.", FgMuted);
                _activeGameSerial = null;
            }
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
                if (!string.Equals(_activeGameSerial, targetSerial, StringComparison.OrdinalIgnoreCase))
                {
                    return (false, Loc.F("LNC_GUARD_OTHER_EMU", "Game hiện đang chạy trên giả lập '{0}' (PID {1}). Chỉ cho phép chạy 1 giả lập tại một thời điểm!\n\nHãy bấm 'Dừng Game' hoặc 'Stop All' trước khi đổi sang '{2}'.", _activeGameSerial, pid, targetSerial));
                }
                return (false, Loc.F("LNC_GUARD_SAME_EMU", "Game đã đang chạy trên giả lập '{0}' (PID {1}) — không mở chồng thêm phiên mới!\n\nHãy bấm 'Dừng Game' trước nếu muốn khởi động lại.", targetSerial, pid));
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
                return (false, Loc.F("LNC_GUARD_OTHER_EMU", "Game hiện đang chạy trên giả lập '{0}' (PID {1}). Chỉ cho phép chạy 1 giả lập tại một thời điểm!\n\nHãy bấm 'Dừng Game' hoặc 'Stop All' trước khi đổi sang '{2}'.", dev.Serial, otherPid, targetSerial));
            }
        }

        var (targetRunning, targetPid) = await _emu.IsGameRunningAsync(adb, targetSerial, _settings.PackageName);
        if (targetRunning)
        {
            _activeGameSerial = targetSerial;
            return (false, Loc.F("LNC_GUARD_SAME_EMU", "Game đang chạy sẵn trên '{0}' (PID {1}) — không mở chồng thêm lần nữa!\n\nHãy bấm 'Dừng Game' nếu bạn muốn khởi động lại.", targetSerial, targetPid));
        }

        return (true, null);
    }

    private async Task ConnectManualSerialAsync()
    {
        var serial = _txtAdbSerial.Text.Trim();
        if (string.IsNullOrWhiteSpace(serial)) return;
        var adb = _settings.ResolveAdbExePath(_appRoot);
        var res = await _emu.ConnectManualSerialAsync(adb, serial);
        AppendLauncherLog($"[ADB] connect {serial}: {res.Message}", res.Ok ? Color.LightGreen : Color.Salmon);
        if (res.Ok) await ScanDevicesAsync();
    }

    private async Task InstallBundledApkAsync()
    {
        var serial = _txtAdbSerial.Text.Trim();
        if (string.IsNullOrWhiteSpace(serial))
        {
            AppendLauncherLog("[APK ERR] Chưa chọn giả lập / thiết bị.", Color.Salmon);
            return;
        }
        var gameLang = Loc.GameLanguage;
        var apkPath = _settings.GetBundledApkPath(_appRoot, gameLang);
        if (!File.Exists(apkPath))
        {
            using var dlg = new OpenFileDialog
            {
                Title = Loc.T("LNC_APK_CHOOSE_TITLE", "Chọn file APK Offline"),
                Filter = "Android APK (*.apk)|*.apk"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            apkPath = dlg.FileName;
        }
        var adb = _settings.ResolveAdbExePath(_appRoot);
        await InstallApkCoreAsync(adb, serial, apkPath, gameLang);
        await ScanDevicesAsync();
    }

    private async Task<bool> InstallApkCoreAsync(string adb, string serial, string apkPath, string? gameLang = null)
    {
        var res = await _emu.InstallApkAsync(adb, serial, apkPath, msg => AppendLauncherLog(msg, Color.LightSkyBlue));
        if (res.Ok)
        {
            AppendLauncherLog($"[APK OK] {res.Message}", Color.LightGreen);
            var tagLang = gameLang ?? (Path.GetFileName(apkPath).Contains("_EN_", StringComparison.OrdinalIgnoreCase) ? "en" : "jp");
            await _emu.WriteInstalledApkLanguageAsync(adb, serial, _settings.PackageName, tagLang);
            return true;
        }

        if (res.SignatureConflict)
        {
            var ask = MessageBox.Show(
                this,
                Loc.T("LNC_APK_SIG_MSG", "Trên giả lập đang có bản APK gốc (chữ ký khác bản Offline nên Android không cho cài đè).\n\nBạn có muốn GỠ bản cũ rồi cài lại APK Offline không?"),
                Loc.T("LNC_APK_SIG_TITLE", "Xung đột chữ ký APK"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (ask == DialogResult.Yes)
            {
                var un = await _emu.UninstallPackageAsync(adb, serial, _settings.PackageName);
                AppendLauncherLog($"[APK] Uninstall: {un.Message}", FgMuted);
                var retry = await _emu.InstallApkAsync(adb, serial, apkPath, msg => AppendLauncherLog(msg, Color.LightSkyBlue));
                AppendLauncherLog(retry.Ok ? $"[APK OK] {retry.Message}" : $"[APK ERR] {retry.Message}", retry.Ok ? Color.LightGreen : Color.Salmon);
                if (retry.Ok)
                {
                    var tagLang = gameLang ?? (Path.GetFileName(apkPath).Contains("_EN_", StringComparison.OrdinalIgnoreCase) ? "en" : "jp");
                    await _emu.WriteInstalledApkLanguageAsync(adb, serial, _settings.PackageName, tagLang);
                }
                return retry.Ok;
            }
        }

        AppendLauncherLog($"[APK ERR] {res.Message}", Color.Salmon);
        return false;
    }

    private async Task ConnectReverseAndLaunchAsync()
    {
        if (_accounts.Count == 0 && !await EnsureAtLeastOneAccountAsync(isMandatory: false))
            return;

        var serial = _txtAdbSerial.Text.Trim();
        if (string.IsNullOrWhiteSpace(serial))
        {
            AppendLauncherLog("[Game ERR] Chưa chọn giả lập / thiết bị.", Color.Salmon);
            return;
        }
        var adb = _settings.ResolveAdbExePath(_appRoot);
        var guard = await EnsureSingleEmulatorGameGuardAsync(adb, serial);
        if (!guard.Allowed)
        {
            AppendLauncherLog($"[Guard] {guard.BlockReason}", Color.Gold);
            MessageBox.Show(this, guard.BlockReason, Loc.T("LNC_GUARD_ACTIVE_TITLE", "Đang có phiên game hoạt động"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            UpdateUiState();
            return;
        }

        var rev = await _emu.SetupReverseTunnelAsync(adb, serial, (int)_numServerPort.Value, msg => AppendLauncherLog(msg, FgMuted));
        AppendLauncherLog(rev.Message, rev.Ok ? Color.LightGreen : Color.Salmon);
        if (!rev.Ok) return;
        _bridgeReady = true;
        _bridgeInfo = serial;

        var launch = await _emu.LaunchGameAsync(adb, serial, _settings.PackageName);
        if (launch.Ok)
            _activeGameSerial = serial;
        AppendLauncherLog(launch.Message, launch.Ok ? Color.LightGreen : Color.Salmon);
        UpdateUiState();
    }

    private async Task ConfigureLanModeDialogAsync()
    {
        var ips = UniversalEmulatorService.GetLocalLanIpv4Addresses();
        int port = (int)_numServerPort.Value;
        var suggestedIp = !string.IsNullOrWhiteSpace(_settings.LanServerIp)
            ? _settings.LanServerIp
            : (ips.FirstOrDefault() ?? "192.168.1.10");

        using var dlg = new Form
        {
            Text = Loc.T("LNC_LAN_DLG_TITLE", "Chế độ LAN / Điện thoại thật (Không cần ADB Reverse)"),
            AutoScaleMode = AutoScaleMode.None,
            Icon = AppIconHelper.GetAppIcon(),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = BgCard,
            ForeColor = FgPrimary,
            Font = new Font("Segoe UI", 9.5f),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ClientSize = new Size(S(580), S(295))
        };

        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(14)), ColumnCount = 1, RowCount = 4 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        panel.Controls.Add(new Label
        {
            Text = Loc.F("LNC_LAN_DLG_INFO", "IP LAN phát hiện trên PC: {0}\nĐảm bảo Windows Firewall cho phép TCP Port {1}.", ips.Count > 0 ? string.Join(", ", ips) : Loc.T("LNC_LBL_UNKNOWN", "(không rõ)"), port),
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = FgMuted
        }, 0, 0);

        var txtUrl = new TextBox
        {
            Dock = DockStyle.Top,
            Text = $"http://{suggestedIp}:{port}",
            BackColor = BgInput,
            ForeColor = FgPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, S(8), 0, S(8))
        };
        panel.Controls.Add(txtUrl, 0, 1);

        panel.Controls.Add(new Label
        {
            Text = Loc.T("LNC_LAN_DLG_HINT", "Hoặc tự chép file 'ao_server_url.txt' chứa URL trên vào:\n/sdcard/Android/data/jp.nhnpa.SJAO/files/ao_server_url.txt"),
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = Color.LightSkyBlue,
            Font = new Font("Segoe UI", 8.8f)
        }, 0, 2);

        var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = true, Margin = new Padding(0, S(10), 0, 0) };
        var btnPush = CreateButton(Loc.T("LNC_LAN_BTN_PUSH", "Ghi URL lên thiết bị"), AccentGreen, 32);
        var btnReset = CreateButton(Loc.T("LNC_LAN_BTN_RESET", "Quay về ADB Reverse"), AccentAmber, 32);
        var btnClose = CreateButton(Loc.T("LNC_BTN_CLOSE", "Đóng"), BtnNeutral, 32, minWidth: 80);

        btnPush.Click += (_, _) => { dlg.Tag = "PUSH:" + txtUrl.Text.Trim(); dlg.DialogResult = DialogResult.OK; };
        btnReset.Click += (_, _) => { dlg.Tag = "RESET"; dlg.DialogResult = DialogResult.OK; };
        btnClose.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btns.Controls.AddRange([btnPush, btnReset, btnClose]);
        panel.Controls.Add(btns, 0, 3);
        dlg.Controls.Add(panel);
        dlg.AcceptButton = btnPush;
        dlg.CancelButton = btnClose;

        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var adb = _settings.ResolveAdbExePath(_appRoot);
        var serial = _txtAdbSerial.Text.Trim();
        var action = dlg.Tag as string ?? string.Empty;
        if (action == "RESET")
        {
            var r = await _emu.WriteLanServerUrlAsync(adb, serial, _settings.PackageName, null);
            AppendLauncherLog($"[LAN] {r.Message}", r.Ok ? Color.LightGreen : Color.Salmon);
        }
        else if (action.StartsWith("PUSH:"))
        {
            var url = action["PUSH:".Length..];
            if (Uri.TryCreate(url, UriKind.Absolute, out var u))
            {
                _settings.LanServerIp = u.Host;
                _settings.Save(_appRoot);
            }
            var r = await _emu.WriteLanServerUrlAsync(adb, serial, _settings.PackageName, url);
            AppendLauncherLog($"[LAN] {r.Message}", r.Ok ? Color.LightGreen : Color.Salmon);
        }
    }

    private async Task ForceStopGameAsync()
    {
        await StopFridaCoreAsync();
        var adb = _settings.ResolveAdbExePath(_appRoot);
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var curSerial = _txtAdbSerial.Text.Trim();
        if (!string.IsNullOrWhiteSpace(curSerial)) targets.Add(curSerial);
        if (!string.IsNullOrWhiteSpace(_activeGameSerial)) targets.Add(_activeGameSerial);
        foreach (var s in targets)
        {
            var res = await _emu.ForceStopGameAsync(adb, s, _settings.PackageName);
            AppendLauncherLog($"[ADB] {res.Message} ({s})", res.Ok ? Color.LightGreen : Color.Salmon);
        }
        _activeGameSerial = null;
        UpdateUiState();
    }

    private async Task ClearClientPrefsOnlyAsync()
    {
        var ask = MessageBox.Show(
            this,
            Loc.T("LNC_CLEAR_PREFS_MSG", "Launcher sẽ xóa PlayerPrefs trên giả lập (giữ nguyên 100% thư mục Caches/ đã tải) để game đồng bộ lại đúng tài khoản đang chọn ở Launcher.\n\nTiếp tục?"),
            Loc.T("LNC_CLEAR_PREFS_TITLE", "Xóa Client PlayerPrefs"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (ask != DialogResult.Yes) return;

        await StopFridaCoreAsync();
        bool legacyFrida = !_isReleaseMode && string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase);
        var adb = _settings.ResolveAdbExePath(_appRoot);
        var serial = _txtAdbSerial.Text.Trim();
        if (!string.IsNullOrWhiteSpace(_activeGameSerial) && !string.Equals(_activeGameSerial, serial, StringComparison.OrdinalIgnoreCase))
        {
            await _emu.ForceStopGameAsync(adb, _activeGameSerial, _settings.PackageName);
        }
        var res = legacyFrida
            ? await _mumuAdb.ClearClientPlayerPrefsAsync(adb, serial, _settings.PackageName)
            : await _emu.ClearClientPrefsNoRootAsync(adb, serial, _settings.PackageName);
        _activeGameSerial = null;
        AppendLauncherLog(res.Ok ? $"[Client] {res.Message}" : $"[Client ERR] {res.Message}", res.Ok ? Color.LightGreen : Color.Salmon);
        UpdateUiState();
    }

    #endregion

    #region Legacy Dev Frida Helpers

    private async Task AutoDetectMuMuAsync()
    {
        var list = await _mumuAdb.QueryMuMuInstancesAsync(_settings.MuMuManagerPath);
        if (list.Count == 0)
        {
            AppendLauncherLog("[MuMu] Không lấy được danh sách VM.", Color.Gold);
            return;
        }
        foreach (var vm in list)
            AppendLauncherLog($"[MuMu] VM #{vm.Index} '{vm.Name}' | started={vm.IsStarted} | adb={vm.Serial ?? "n/a"}", FgMuted);
        var running = list.FirstOrDefault(x => x.IsStarted && !string.IsNullOrWhiteSpace(x.Serial));
        if (running is not null && !string.IsNullOrWhiteSpace(running.Serial))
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
        var runningOther = list.FirstOrDefault(x => x.IsStarted && x.Index != vm);
        if (runningOther is not null)
        {
            var msg = Loc.F("LNC_GUARD_MUMU_OTHER", "MuMu VM #{0} '{1}' đang chạy! Chỉ nên mở 1 giả lập cùng lúc — hãy tắt VM #{0} trước khi mở VM #{2}.", runningOther.Index, runningOther.Name, vm);
            AppendLauncherLog($"[Guard] {msg}", Color.Gold);
            MessageBox.Show(this, msg, Loc.T("LNC_GUARD_MUMU_TITLE", "Đang có giả lập MuMu chạy"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var alreadySame = list.FirstOrDefault(x => x.IsStarted && x.Index == vm);
        if (alreadySame is not null)
        {
            AppendLauncherLog($"[MuMu] VM #{vm} '{alreadySame.Name}' đã đang mở sẵn (adb={alreadySame.Serial ?? "n/a"}).", Color.Gold);
            return;
        }
        var res = await _mumuAdb.LaunchMuMuAsync(_settings.MuMuManagerPath, vm);
        AppendLauncherLog($"[MuMu] Launch VM #{vm}: {res.Message}", res.Ok ? Color.LightGreen : Color.Salmon);
    }

    private async Task<bool> SetupFridaBridgeCoreAsync(int serverPort, int fridaPort)
    {
        var adb = _settings.ResolveAdbExePath(_appRoot);
        var serial = _txtAdbSerial.Text.Trim();
        var (ok, detail) = await _mumuAdb.PrepareBridgeAsync(adb, serial, serverPort, fridaPort, msg => AppendLauncherLog(msg, FgMuted));
        _bridgeReady = ok;
        _bridgeInfo = ok ? $"Frida@{serial}" : Loc.T("LNC_BRIDGE_ERROR", "Lỗi");
        AppendLauncherLog($"[Bridge] {detail}", ok ? Color.LightGreen : Color.Salmon);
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
        if (!File.Exists(scriptPath) || !File.Exists(hookJsPath))
        {
            AppendLauncherLog($"[Frida ERR] Thiếu script {scriptPath} hoặc {hookJsPath}", Color.Salmon);
            return;
        }
        var attachFlag = attach ? "--attach " : string.Empty;
        var args = $"-u \"{scriptPath}\" --host 127.0.0.1:{fridaPort} --pkg {_settings.PackageName} --script \"{hookJsPath}\" {attachFlag}--seconds 0";
        _fridaProcess = ManagedProcess.Start(
            "FridaHook",
            _settings.PythonExe,
            args,
            _appRoot,
            new Dictionary<string, string> { ["PYTHONIOENCODING"] = "utf-8", ["PYTHONUTF8"] = "1" },
            AppendFridaLog,
            code => SafeUi(() => { AppendLauncherLog($"[Frida] Exited (code={code}).", FgMuted); UpdateUiState(); }));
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

    #region Multi-Account & Save Import/Export

    private async Task<bool> EnsureAtLeastOneAccountAsync(bool isMandatory)
    {
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        using var dlg = new AccountOnboardingDialog(_dbMgr, dbPath, isMandatory);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return false;

        int port = (int)_numServerPort.Value;
        bool serverUp = _serverProcess?.IsRunning == true;

        if (dlg.IsImportMode && dlg.PendingImportPackages is { Count: > 0 } pkgs)
        {
            await ImportPackagesCoreAsync(pkgs, dbPath, serverUp, port);
        }
        else
        {
            var label = string.IsNullOrWhiteSpace(dlg.RequestedLabel) ? $"{Loc.T("LNC_OB_NEW_DEFAULT", "Tài khoản 1")} ({_accounts.Count + 1})" : dlg.RequestedLabel;
            if (serverUp && await _dbMgr.TryPostServerAccountAsync(port, "/admin/accounts/create", new { label, setActive = true }))
            {
                AppendLauncherLog($"[Account] Đã tạo tài khoản mới '{label}' (đồng bộ trực tiếp server).", Color.LightGreen);
            }
            else
            {
                var created = _dbMgr.CreateAccount(dbPath, label, setActive: true);
                AppendLauncherLog($"[Account] Đã tạo tài khoản mới ID={created.Id} '{created.Label}' ({created.Code}).", Color.LightGreen);
            }
            await SignalDeviceResetPrefsIfConnectedAsync();
        }

        RefreshAccountsUi();
        return _accounts.Count > 0;
    }

    private async Task SwitchActiveAccountAsync(LauncherAccountInfo chosen)
    {
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        int port = (int)_numServerPort.Value;
        if (_serverProcess?.IsRunning == true)
            await _dbMgr.TryPostServerAccountAsync(port, "/admin/accounts/select", new { id = chosen.Id });
        else
            _dbMgr.SetActiveAccount(dbPath, chosen.Id);

        _activeAccountId = chosen.Id;
        AppendLauncherLog($"[Account] Đã chuyển sang tài khoản #{chosen.Id} '{chosen.Label}' ({chosen.Code}).", Color.LightSkyBlue);
        await SignalDeviceResetPrefsIfConnectedAsync();
        RefreshAccountsUi();
    }

    private async Task ImportSaveFileDialogAsync()
    {
        using var dlg = new OpenFileDialog
        {
            Title = Loc.T("LNC_IMP_DLG_TITLE", "Import Save Data (.ao-save.json hoặc .db)"),
            Filter = "AO Save (*.ao-save.json;*.json;*.db)|*.ao-save.json;*.json;*.db|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        var pkgs = _dbMgr.LoadSavePackagesFromFile(dlg.FileName);
        await ImportPackagesCoreAsync(pkgs, dbPath, _serverProcess?.IsRunning == true, (int)_numServerPort.Value);
        RefreshAccountsUi();
    }

    private async Task ImportPackagesCoreAsync(List<LauncherSavePackage> pkgs, string dbPath, bool serverUp, int port)
    {
        int imported = 0;
        for (int i = 0; i < pkgs.Count; i++)
        {
            var pkg = pkgs[i];
            bool setAct = i == pkgs.Count - 1;
            bool viaApi = serverUp && await _dbMgr.TryPostServerAccountAsync(port, "/admin/accounts/import", new { package = pkg, setActive = setAct });
            if (!viaApi)
                _dbMgr.ImportPackageIntoDb(dbPath, pkg, setActive: setAct);
            imported++;
        }
        AppendLauncherLog($"[Save Import OK] Đã import {imported} tài khoản vào DB local & đặt làm tài khoản đang chọn!", Color.LightGreen);
        await SignalDeviceResetPrefsIfConnectedAsync();
    }

    private void ExportActiveAccountJson()
    {
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        var acc = _accounts.FirstOrDefault(a => a.Id == _activeAccountId);
        if (acc is null) return;

        var safeName = string.Join("_", (acc.Label + "_" + acc.Code).Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        using var dlg = new SaveFileDialog
        {
            Title = Loc.T("LNC_EXP_DLG_TITLE", "Export tài khoản ra file JSON di động"),
            Filter = "AO Save JSON (*.ao-save.json)|*.ao-save.json|JSON (*.json)|*.json",
            FileName = $"{safeName}.ao-save.json"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        _dbMgr.ExportAccountToJson(dbPath, acc.Id, dlg.FileName);
        AppendLauncherLog($"[Save Export OK] Đã xuất #{acc.Id} '{acc.Label}' -> {dlg.FileName}", Color.LightGreen);
    }

    private async Task RenameActiveAccountAsync()
    {
        var acc = _accounts.FirstOrDefault(a => a.Id == _activeAccountId);
        if (acc is null) return;

        var input = PromptTextDialog(Loc.T("LNC_ACC_RENAME_TITLE", "Đổi tên gợi nhớ tài khoản"), Loc.T("LNC_ACC_RENAME_PROMPT", "Tên mới:"), acc.Label);
        if (string.IsNullOrWhiteSpace(input)) return;

        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        int port = (int)_numServerPort.Value;
        if (_serverProcess?.IsRunning == true && await _dbMgr.TryPostServerAccountAsync(port, "/admin/accounts/rename", new { id = acc.Id, label = input }))
        {
            // synced via API
        }
        else
        {
            _dbMgr.RenameAccount(dbPath, acc.Id, input);
        }
        AppendLauncherLog($"[Account] Đổi tên #{acc.Id} -> '{input}'.", Color.LightGreen);
        RefreshAccountsUi();
    }

    private async Task ResetActiveAccountAsync()
    {
        var acc = _accounts.FirstOrDefault(a => a.Id == _activeAccountId);
        if (acc is null) return;

        var ask = MessageBox.Show(
            this,
            Loc.F("LNC_RESET_ACC_CONFIRM", "Reset riêng tài khoản #{0} '{1}' về bước Tạo nhân vật mới (không ảnh hưởng các tài khoản khác)?\n\n• Yes: Export backup JSON trước rồi Reset\n• No: Reset thẳng không backup\n• Cancel: Hủy", acc.Id, acc.Label),
            Loc.T("LNC_ACC_RESET_TITLE", "Reset Tài khoản"),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Warning);
        if (ask == DialogResult.Cancel) return;

        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        if (ask == DialogResult.Yes)
        {
            var bakDir = _dbMgr.GetBackupDir(dbPath);
            Directory.CreateDirectory(bakDir);
            var bakPath = Path.Combine(bakDir, $"account_{acc.Id}_{DateTime.Now:yyyyMMdd_HHmmss}_pre_reset.ao-save.json");
            _dbMgr.ExportAccountToJson(dbPath, acc.Id, bakPath);
            AppendLauncherLog($"[Save] Đã backup JSON: {bakPath}", Color.LightSkyBlue);
        }

        int port = (int)_numServerPort.Value;
        if (_serverProcess?.IsRunning == true && await _dbMgr.TryPostServerAccountAsync(port, "/admin/accounts/reset", new { id = acc.Id }))
        {
            // reset + cache evicted by server
        }
        else
        {
            _dbMgr.ResetAccount(dbPath, acc.Id, backupJsonFirst: false);
        }

        AppendLauncherLog($"[Account] Đã reset tài khoản #{acc.Id} '{acc.Label}'!", Color.LightGreen);
        await SignalDeviceResetPrefsIfConnectedAsync();
        RefreshAccountsUi();
    }

    private async Task DeleteActiveAccountAsync()
    {
        var acc = _accounts.FirstOrDefault(a => a.Id == _activeAccountId);
        if (acc is null) return;

        var ask = MessageBox.Show(
            this,
            Loc.F("LNC_ACC_DEL_MSG", "Xóa vĩnh viễn tài khoản '{0}'?", acc.Label),
            Loc.T("LNC_ACC_DEL_TITLE", "Xác nhận xóa tài khoản"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (ask != DialogResult.Yes) return;

        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        int port = (int)_numServerPort.Value;
        if (_serverProcess?.IsRunning == true && await _dbMgr.TryPostServerAccountAsync(port, "/admin/accounts/delete", new { id = acc.Id }))
        {
            // deleted + cache evicted by server
        }
        else
        {
            _dbMgr.DeleteAccount(dbPath, acc.Id);
        }
        AppendLauncherLog($"[Account] Đã xóa tài khoản #{acc.Id} '{acc.Label}'.", Color.Gold);
        await SignalDeviceResetPrefsIfConnectedAsync();
        RefreshAccountsUi();

        if (_accounts.Count == 0)
            await EnsureAtLeastOneAccountAsync(isMandatory: false);
    }

    private async Task SignalDeviceResetPrefsIfConnectedAsync()
    {
        var serial = _txtAdbSerial.Text.Trim();
        var adb = _settings.ResolveAdbExePath(_appRoot);
        if (string.IsNullOrWhiteSpace(serial) || !File.Exists(adb)) return;
        bool legacyFrida = !_isReleaseMode && string.Equals(_settings.ConnectionMode, "LegacyFrida", StringComparison.OrdinalIgnoreCase);
        if (legacyFrida)
        {
            await _mumuAdb.ClearClientPlayerPrefsAsync(adb, serial, _settings.PackageName);
        }
        else if (_bridgeReady)
        {
            var r = await _emu.ClearClientPrefsNoRootAsync(adb, serial, _settings.PackageName);
            if (r.Ok) AppendLauncherLog($"[Client] Đã đặt cờ chuyển tài khoản (không cần Root, giữ nguyên Caches).", FgMuted);
        }
    }

    private void BackupDatabase()
    {
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        try
        {
            var dest = _dbMgr.Backup(dbPath);
            AppendLauncherLog($"[DB] Đã backup tại: {dest}", Color.LightGreen);
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[DB ERR] Backup thất bại: {ex.Message}", Color.Salmon);
        }
    }

    private async Task RestoreDatabaseAsync()
    {
        var dbPath = _settings.ReadServerAppConfig(_appRoot).DatabaseFullPath;
        var backupDir = _dbMgr.GetBackupDir(dbPath);
        Directory.CreateDirectory(backupDir);

        using var dlg = new OpenFileDialog
        {
            InitialDirectory = backupDir,
            Filter = "SQLite DB (*.db)|*.db|All files (*.*)|*.*",
            Title = Loc.T("LNC_RESTORE_DLG_TITLE", "Chọn file backup DB (*.db) để khôi phục")
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        if (_serverProcess?.IsRunning == true)
        {
            var ask = MessageBox.Show(this, Loc.T("LNC_RESTORE_STOP_MSG", "Cần dừng Server và Game trước khi khôi phục toàn bộ DB. Tiếp tục?"), Loc.T("LNC_RESTORE_TITLE", "Khôi phục DB"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (ask != DialogResult.Yes) return;
            await StopAllProcessesAsync(stopGameOnAdb: true);
        }

        _dbMgr.Restore(dlg.FileName, dbPath);
        AppendLauncherLog($"[DB] Đã khôi phục DB từ: {dlg.FileName}", Color.LightGreen);
        RefreshAccountsUi();
    }

    #endregion

    #region Dialogs & Logging

    private string? PromptTextDialog(string title, string prompt, string defaultValue)
    {
        using var dlg = new Form
        {
            Text = title,
            AutoScaleMode = AutoScaleMode.None,
            Icon = AppIconHelper.GetAppIcon(),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = BgCard,
            ForeColor = FgPrimary,
            Font = new Font("Segoe UI", 9.5f),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ClientSize = new Size(S(460), S(175))
        };
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(14)), ColumnCount = 1, RowCount = 3 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var txt = new TextBox
        {
            Dock = DockStyle.Top,
            Text = defaultValue,
            BackColor = BgInput,
            ForeColor = FgPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, S(8), 0, S(8))
        };
        var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0, S(8), 0, 0) };
        var ok = CreateButton(Loc.T("LNC_BTN_SAVE", "Lưu"), AccentGreen, 32, minWidth: 90);
        var cancel = CreateButton(Loc.T("LNC_BTN_CANCEL", "Hủy"), BtnNeutral, 32, minWidth: 90);
        ok.Margin = new Padding(S(6), 0, 0, 0);
        cancel.Margin = new Padding(0);
        ok.Click += (_, _) => dlg.DialogResult = DialogResult.OK;
        cancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btns.Controls.AddRange([ok, cancel]);
        panel.Controls.Add(new Label { Text = prompt, Dock = DockStyle.Fill, AutoSize = true, ForeColor = FgMuted }, 0, 0);
        panel.Controls.Add(txt, 0, 1);
        panel.Controls.Add(btns, 0, 2);
        dlg.Controls.Add(panel);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;
        return dlg.ShowDialog(this) == DialogResult.OK ? txt.Text.Trim() : null;
    }

    private void ShowPathsDialog()
    {
        using var dlg = new Form
        {
            Text = Loc.T("LNC_PATHS_DLG_TITLE", "Cấu hình đường dẫn ADB & APK"),
            AutoScaleMode = AutoScaleMode.None,
            Icon = AppIconHelper.GetAppIcon(),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = BgCard,
            ForeColor = FgPrimary,
            Font = new Font("Segoe UI", 9.5f),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ClientSize = new Size(S(680), S(310))
        };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(14)), ColumnCount = 2, RowCount = 5 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var txtAdb = new TextBox { Dock = DockStyle.Top, Text = _settings.AdbExePath, BackColor = BgInput, ForeColor = FgPrimary, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(S(6), S(4), 0, S(6)), PlaceholderText = Loc.T("LNC_PATHS_ADB_PLACEHOLDER", "(Tự dùng tools/adb/adb.exe nếu để trống)") };
        var txtMuMu = new TextBox { Dock = DockStyle.Top, Text = _settings.MuMuManagerPath, BackColor = BgInput, ForeColor = FgPrimary, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(S(6), S(4), 0, S(6)) };
        var txtPkg = new TextBox { Dock = DockStyle.Top, Text = _settings.PackageName, BackColor = BgInput, ForeColor = FgPrimary, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(S(6), S(4), 0, S(6)) };
        var txtFeed = new TextBox { Dock = DockStyle.Top, Text = _settings.UpdateFeedUrl, BackColor = BgInput, ForeColor = FgPrimary, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(S(6), S(4), 0, S(6)), PlaceholderText = PatchService.DefaultUpdateFeedUrl };

        grid.Controls.Add(CreateInlineLabel(Loc.T("LNC_PATHS_LBL_ADB", "adb.exe (tuỳ chọn):")), 0, 0);
        grid.Controls.Add(txtAdb, 1, 0);
        grid.Controls.Add(CreateInlineLabel(Loc.T("LNC_PATHS_LBL_MUMU", "MuMuManager.exe:")), 0, 1);
        grid.Controls.Add(txtMuMu, 1, 1);
        grid.Controls.Add(CreateInlineLabel(Loc.T("LNC_PATHS_LBL_PKG", "Package Name:")), 0, 2);
        grid.Controls.Add(txtPkg, 1, 2);
        grid.Controls.Add(CreateInlineLabel(Loc.T("LNC_UPD_LBL_FEED_URL", "Update Feed URL:")), 0, 3);
        grid.Controls.Add(txtFeed, 1, 3);

        var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0, S(10), 0, 0) };
        var btnSave = CreateButton(Loc.T("LNC_BTN_SAVE", "Lưu"), AccentGreen, 32, minWidth: 95);
        var btnCancel = CreateButton(Loc.T("LNC_BTN_CANCEL", "Hủy"), BtnNeutral, 32, minWidth: 90);
        btnSave.Margin = new Padding(S(6), 0, 0, 0);
        btnCancel.Margin = new Padding(0);
        btnSave.Click += (_, _) =>
        {
            _settings.AdbExePath = txtAdb.Text.Trim();
            _settings.MuMuManagerPath = txtMuMu.Text.Trim();
            _settings.PackageName = txtPkg.Text.Trim();
            _settings.UpdateFeedUrl = txtFeed.Text.Trim();
            _settings.Save(_appRoot);
            AppendLauncherLog("[Config] Đã lưu đường dẫn ADB & Update Feed URL.", Color.LightGreen);
            dlg.DialogResult = DialogResult.OK;
        };
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnPanel.Controls.AddRange([btnSave, btnCancel]);
        grid.Controls.Add(btnPanel, 0, 4);
        grid.SetColumnSpan(btnPanel, 2);
        dlg.Controls.Add(grid);
        dlg.AcceptButton = btnSave;
        dlg.CancelButton = btnCancel;
        dlg.ShowDialog(this);
    }

    private void OpenPathInShell(string path, bool createDir = false)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (createDir && !Directory.Exists(path)) Directory.CreateDirectory(path);
            if (!File.Exists(path) && !Directory.Exists(path))
            {
                AppendLauncherLog($"[Open ERR] Không tìm thấy: {path}", Color.Salmon);
                return;
            }
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[Open ERR] {ex.Message}", Color.Salmon);
        }
    }

    private void AppendServerLog(string line, bool isErr)
    {
        var color = FgPrimary;
        if (isErr || line.Contains("[CATCH-ALL]", StringComparison.OrdinalIgnoreCase)
                  || line.Contains("[ASSET MISS]", StringComparison.OrdinalIgnoreCase)
                  || line.Contains("Exception", StringComparison.OrdinalIgnoreCase)
                  || line.Contains("fail:", StringComparison.OrdinalIgnoreCase))
            color = Color.Salmon;
        else if (line.StartsWith("[API]", StringComparison.OrdinalIgnoreCase))
            color = Color.LightSkyBlue;
        else if (line.Contains("[RESP]", StringComparison.OrdinalIgnoreCase) || line.Contains("[ASSET HIT", StringComparison.OrdinalIgnoreCase))
            color = Color.LightGreen;
        else if (line.Contains("[Part:", StringComparison.OrdinalIgnoreCase))
            color = FgMuted;
        AppendLogLine(_rtbServerLog, line, color);
    }

    private void AppendFridaLog(string line, bool isErr)
    {
        var color = isErr || line.Contains("err", StringComparison.OrdinalIgnoreCase) ? Color.Salmon
            : line.Contains("[PY]", StringComparison.OrdinalIgnoreCase) ? Color.LightSkyBlue
            : line.Contains("redirect", StringComparison.OrdinalIgnoreCase) ? Color.LightGreen : FgPrimary;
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
        try
        {
            if (InvokeRequired) BeginInvoke(action);
            else action();
        }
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
        base.OnFormClosed(e);
    }

    #endregion
}
