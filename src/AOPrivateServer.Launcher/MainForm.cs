using System.Diagnostics;
using AOPrivateServer.Launcher.Models;
using AOPrivateServer.Launcher.Services;

namespace AOPrivateServer.Launcher;

/// <summary>
/// Main WinForms control center for managing AOPrivateServer (.NET 9), MuMu Player 12 ADB/Frida bridge,
/// client hook launch, live logs, and SQLite player data resets/backups.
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

    private readonly string _repoRoot;
    private readonly LauncherSettings _settings;
    private readonly MuMuAdbService _mumuAdb = new();
    private readonly DatabaseManagerService _dbMgr = new();
    private readonly SemaphoreSlim _opLock = new(1, 1);

    private ManagedProcess? _serverProcess;
    private ManagedProcess? _fridaProcess;
    private bool _bridgeReady;
    private string _bridgeInfo = "Chưa kiểm tra";
    private bool _suppressSettingEvents;
    private bool _isClosing;
    private bool _shutdownCompleted;

    // Status badges & hero buttons
    private Label _lblServerBadge = null!;
    private Label _lblBridgeBadge = null!;
    private Label _lblHookBadge = null!;
    private Button _btnStartAll = null!;
    private Button _btnStopAll = null!;

    // Server card controls
    private NumericUpDown _numServerPort = null!;
    private ComboBox _cmbBuildConfig = null!;
    private CheckBox _chkSkipTutorial = null!;
    private Button _btnStartServer = null!;
    private Button _btnStopServer = null!;
    private Button _btnRestartServer = null!;
    private Button _btnRebuildServer = null!;
    private Button _btnCheckHealth = null!;
    private Button _btnReloadCsv = null!;
    private Button _btnSyncMaster = null!;

    // MuMu & Client card controls
    private NumericUpDown _numVmIndex = null!;
    private TextBox _txtAdbSerial = null!;
    private NumericUpDown _numFridaPort = null!;
    private TextBox _txtPythonExe = null!;
    private Button _btnAutoDetectMuMu = null!;
    private Button _btnLaunchMuMu = null!;
    private Button _btnSetupBridge = null!;
    private Button _btnSpawnHook = null!;
    private Button _btnAttachHook = null!;
    private Button _btnStopHook = null!;
    private Button _btnForceStopGame = null!;
    private Button _btnClearClientPrefs = null!;

    // Save Data & Tools card controls
    private Label _lblDbSummary = null!;
    private Button _btnRefreshDb = null!;
    private Button _btnBackupDb = null!;
    private Button _btnRestoreDb = null!;
    private Button _btnResetDb = null!;

    // Logs
    private TabControl _tabLogs = null!;
    private RichTextBox _rtbServerLog = null!;
    private RichTextBox _rtbFridaLog = null!;
    private RichTextBox _rtbLauncherLog = null!;
    private CheckBox _chkAutoScroll = null!;

    private readonly System.Windows.Forms.Timer _uiTimer;

    public MainForm()
    {
        _repoRoot = LauncherSettings.FindRepoRoot();
        _settings = LauncherSettings.Load(_repoRoot);

        InitializeLayout();
        LoadSettingsIntoUi();
        RefreshDbSummary();
        UpdateUiState();

        _uiTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        _uiTimer.Tick += (_, _) =>
        {
            UpdateUiState();
            RefreshDbSummary();
        };
        _uiTimer.Start();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        AppendLauncherLog($"[Init] Repo Root : {_repoRoot}", Color.LightSkyBlue);
        AppendLauncherLog($"[Init] Server Exe: {_settings.GetServerExePath(_repoRoot)}", FgMuted);
        AppendLauncherLog($"[Init] Save DB   : {_settings.ReadServerAppConfig(_repoRoot).DatabaseFullPath}", FgMuted);
    }

    private void InitializeLayout()
    {
        Text = "AO Private Server Launcher (JP v3.15.3)";
        AutoScaleMode = AutoScaleMode.Dpi;
        Size = new Size(1260, 820);
        MinimumSize = new Size(1020, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgRoot;
        ForeColor = FgPrimary;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(12),
            BackColor = BgRoot
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // Top header bar
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // 3 control cards
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // Log toolbar
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));   // Log tabs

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
        var lblTitle = new Label
        {
            Text = "Atelier Online Private Server — Control Center",
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            ForeColor = FgPrimary,
            AutoSize = true
        };
        var lblSub = new Label
        {
            Text = "JP v3.15.3 • .NET 9 Private Server • MuMu Player 12 ADB Bridge • Frida Hook",
            Font = new Font("Segoe UI", 8.8f),
            ForeColor = FgMuted,
            AutoSize = true
        };
        titleStack.Controls.Add(lblTitle);
        titleStack.Controls.Add(lblSub);

        var heroButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Margin = new Padding(8, 2, 0, 0)
        };
        _btnStartAll = CreateButton("▶ Start All & Play", AccentGreen, 36, FontStyle.Bold, minWidth: 145);
        _btnStopAll = CreateButton("■ Stop All", AccentRed, 36, FontStyle.Bold, minWidth: 100);
        _btnStartAll.Click += async (_, _) => await StartAllAndPlayAsync();
        _btnStopAll.Click += async (_, _) => await StopAllUserActionAsync();
        heroButtons.Controls.AddRange([_btnStartAll, _btnStopAll]);

        var badgePanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Margin = new Padding(0, 6, 0, 0)
        };
        _lblServerBadge = CreateStatusBadge("Server: Đang tắt", AccentRed);
        _lblBridgeBadge = CreateStatusBadge("ADB/Frida: Chưa kết nối", BtnNeutral);
        _lblHookBadge = CreateStatusBadge("Client Hook: Đang tắt", BtnNeutral);
        badgePanel.Controls.AddRange([_lblServerBadge, _lblBridgeBadge, _lblHookBadge]);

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
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));

        grid.Controls.Add(BuildServerCard(), 0, 0);
        grid.Controls.Add(BuildMuMuCard(), 1, 0);
        grid.Controls.Add(BuildDatabaseCard(), 2, 0);
        return grid;
    }

    private Control BuildServerCard()
    {
        var box = CreateCardGroup("1. Private Server (.NET 9)");
        var layout = CreateCardBodyLayout(3);

        var cfgRow = CreateCardFlowRow(marginBottom: 4);
        cfgRow.Controls.Add(CreateInlineLabel("Port:"));
        _numServerPort = CreateNumeric(1024, 65535, 18180, 74);
        _numServerPort.ValueChanged += (_, _) => SaveAppSettingsFromUi();
        cfgRow.Controls.Add(_numServerPort);

        cfgRow.Controls.Add(CreateInlineLabel("Build:"));
        _cmbBuildConfig = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 84,
            BackColor = BgInput,
            ForeColor = FgPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9f),
            Margin = new Padding(2, 2, 8, 2)
        };
        _cmbBuildConfig.Items.AddRange(["Debug", "Release"]);
        _cmbBuildConfig.SelectedIndexChanged += (_, _) => SaveLauncherSettingsFromUi();
        cfgRow.Controls.Add(_cmbBuildConfig);

        _chkSkipTutorial = new CheckBox
        {
            Text = "SkipForceTutorial (bỏ qua mở đầu)",
            AutoSize = true,
            ForeColor = FgPrimary,
            Font = new Font("Segoe UI", 9f),
            Margin = new Padding(2, 4, 0, 4)
        };
        _chkSkipTutorial.CheckedChanged += (_, _) => SaveAppSettingsFromUi();

        var btns = CreateCardFlowRow(marginTop: 4);
        _btnStartServer = CreateButton("Start Server", AccentGreen, 30);
        _btnStopServer = CreateButton("Stop Server", AccentRed, 30);
        _btnRestartServer = CreateButton("Restart", AccentAmber, 30);
        _btnRebuildServer = CreateButton("Rebuild", AccentBlue, 30);
        _btnCheckHealth = CreateButton("Check /health", BtnNeutral, 30);
        _btnReloadCsv = CreateButton("🔄 Reload CSV", AccentTeal, 30);
        _btnSyncMaster = CreateButton("📦 Sync Master -> Client", AccentAmber, 30);

        _btnStartServer.Click += async (_, _) => await RunExclusiveAsync(StartServerOnlyAsync);
        _btnStopServer.Click += async (_, _) => await RunExclusiveAsync(StopServerOnlyAsync);
        _btnRestartServer.Click += async (_, _) => await RunExclusiveAsync(RestartServerAsync);
        _btnRebuildServer.Click += async (_, _) => await RunExclusiveAsync(RebuildServerAsync);
        _btnCheckHealth.Click += async (_, _) => await CheckHealthAsync();
        _btnReloadCsv.Click += async (_, _) => await RunExclusiveAsync(ReloadServerConfigActionAsync);
        _btnSyncMaster.Click += async (_, _) => await RunExclusiveAsync(SyncMasterToClientAsync);

        btns.Controls.AddRange([_btnStartServer, _btnStopServer, _btnRestartServer, _btnRebuildServer, _btnCheckHealth, _btnReloadCsv, _btnSyncMaster]);

        layout.Controls.Add(cfgRow, 0, 0);
        layout.Controls.Add(_chkSkipTutorial, 0, 1);
        layout.Controls.Add(btns, 0, 2);
        box.Controls.Add(layout);
        return box;
    }

    private Control BuildMuMuCard()
    {
        var box = CreateCardGroup("2. MuMu Player 12 && Frida Client");
        box.Margin = new Padding(8, 0, 8, 0);
        var layout = CreateCardBodyLayout(3);

        var row1 = CreateCardFlowRow(marginBottom: 4);
        row1.Controls.Add(CreateInlineLabel("VM:"));
        _numVmIndex = CreateNumeric(0, 15, 1, 46);
        _numVmIndex.ValueChanged += (_, _) => SaveLauncherSettingsFromUi();
        row1.Controls.Add(_numVmIndex);

        row1.Controls.Add(CreateInlineLabel("ADB:"));
        _txtAdbSerial = CreateTextBox("127.0.0.1:16416", 125);
        _txtAdbSerial.Leave += (_, _) => SaveLauncherSettingsFromUi();
        row1.Controls.Add(_txtAdbSerial);

        _btnAutoDetectMuMu = CreateButton("Auto-Detect", BtnNeutral, 26);
        _btnAutoDetectMuMu.Click += async (_, _) => await RunExclusiveAsync(AutoDetectMuMuAsync);
        row1.Controls.Add(_btnAutoDetectMuMu);

        var row2 = CreateCardFlowRow(marginBottom: 4);
        row2.Controls.Add(CreateInlineLabel("Frida:"));
        _numFridaPort = CreateNumeric(1024, 65535, 27042, 68);
        _numFridaPort.ValueChanged += (_, _) => SaveLauncherSettingsFromUi();
        row2.Controls.Add(_numFridaPort);

        row2.Controls.Add(CreateInlineLabel("Py:"));
        _txtPythonExe = CreateTextBox("python", 74);
        _txtPythonExe.Leave += (_, _) => SaveLauncherSettingsFromUi();
        row2.Controls.Add(_txtPythonExe);

        var btnEditPaths = CreateButton("Đường dẫn...", BtnNeutral, 26);
        btnEditPaths.Click += (_, _) => ShowPathsDialog();
        row2.Controls.Add(btnEditPaths);

        var btns = CreateCardFlowRow(marginTop: 2);
        _btnLaunchMuMu = CreateButton("Mở MuMu", BtnNeutral, 30);
        _btnSetupBridge = CreateButton("Setup ADB & Frida", AccentTeal, 30);
        _btnSpawnHook = CreateButton("Spawn Game + Hook", AccentBlue, 30);
        _btnAttachHook = CreateButton("Attach Hook", BtnNeutral, 30);
        _btnStopHook = CreateButton("Dừng Hook", AccentAmber, 30);
        _btnForceStopGame = CreateButton("Force-Stop Game", AccentRed, 30);
        _btnClearClientPrefs = CreateButton("Xóa Client Prefs", BtnNeutral, 30);

        _btnLaunchMuMu.Click += async (_, _) => await RunExclusiveAsync(LaunchMuMuAsync);
        _btnSetupBridge.Click += async (_, _) => await RunExclusiveAsync(SetupBridgeOnlyAsync);
        _btnSpawnHook.Click += async (_, _) => await RunExclusiveAsync(() => StartFridaHookAsync(attach: false));
        _btnAttachHook.Click += async (_, _) => await RunExclusiveAsync(() => StartFridaHookAsync(attach: true));
        _btnStopHook.Click += async (_, _) => await RunExclusiveAsync(StopFridaOnlyAsync);
        _btnForceStopGame.Click += async (_, _) => await RunExclusiveAsync(ForceStopGameAsync);
        _btnClearClientPrefs.Click += async (_, _) => await RunExclusiveAsync(ClearClientPrefsOnlyAsync);

        btns.Controls.AddRange([_btnLaunchMuMu, _btnSetupBridge, _btnSpawnHook, _btnAttachHook, _btnStopHook, _btnForceStopGame, _btnClearClientPrefs]);

        layout.Controls.Add(row1, 0, 0);
        layout.Controls.Add(row2, 0, 1);
        layout.Controls.Add(btns, 0, 2);
        box.Controls.Add(layout);
        return box;
    }

    private Control BuildDatabaseCard()
    {
        var box = CreateCardGroup("3. Save Data (SQLite) && Công cụ");
        var layout = CreateCardBodyLayout(3);

        _lblDbSummary = new Label
        {
            Dock = DockStyle.Fill,
            MinimumSize = new Size(0, 42),
            AutoSize = true,
            ForeColor = Color.FromArgb(203, 213, 224),
            Font = new Font("Segoe UI", 8.8f),
            Margin = new Padding(2, 2, 2, 6)
        };

        var row1 = CreateCardFlowRow(marginBottom: 2);
        _btnRefreshDb = CreateButton("Làm mới", BtnNeutral, 30);
        _btnBackupDb = CreateButton("Backup DB", AccentTeal, 30);
        _btnRestoreDb = CreateButton("Khôi phục...", BtnNeutral, 30);
        _btnResetDb = CreateButton("Reset Data (Tạo lại NV)", AccentRed, 30, FontStyle.Bold);

        _btnRefreshDb.Click += (_, _) => RefreshDbSummary();
        _btnBackupDb.Click += (_, _) => BackupDatabase();
        _btnRestoreDb.Click += async (_, _) => await RunExclusiveAsync(RestoreDatabaseAsync);
        _btnResetDb.Click += async (_, _) => await RunExclusiveAsync(ResetDatabaseAsync);
        row1.Controls.AddRange([_btnRefreshDb, _btnBackupDb, _btnRestoreDb, _btnResetDb]);

        var row2 = CreateCardFlowRow(marginTop: 2);
        var btnOpenData = CreateButton("Thư mục Data", BtnNeutral, 28);
        var btnOpenCsv = CreateButton("📂 Thư mục CSV", BtnNeutral, 28);
        var btnOpenSettings = CreateButton("appsettings.json", BtnNeutral, 28);
        var btnOpenHandoff = CreateButton("HANDOFF.md", BtnNeutral, 28);

        btnOpenData.Click += (_, _) => OpenPathInShell(Path.GetDirectoryName(_settings.ReadServerAppConfig(_repoRoot).DatabaseFullPath) ?? _repoRoot, createDir: true);
        btnOpenCsv.Click += (_, _) => OpenPathInShell(_settings.GetConfigTableDir(_repoRoot), createDir: true);
        btnOpenSettings.Click += (_, _) => OpenPathInShell(_settings.GetServerAppsettingsPath(_repoRoot));
        btnOpenHandoff.Click += (_, _) => OpenPathInShell(_settings.GetHandoffPath(_repoRoot));
        row2.Controls.AddRange([btnOpenData, btnOpenCsv, btnOpenSettings, btnOpenHandoff]);

        layout.Controls.Add(_lblDbSummary, 0, 0);
        layout.Controls.Add(row1, 0, 1);
        layout.Controls.Add(row2, 0, 2);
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

        var lbl = new Label
        {
            Text = "Logs thời gian thực:",
            ForeColor = FgMuted,
            AutoSize = true,
            Margin = new Padding(2, 6, 12, 0)
        };

        _chkAutoScroll = new CheckBox
        {
            Text = "Tự cuộn xuống cuối",
            Checked = true,
            AutoSize = true,
            ForeColor = FgPrimary,
            Margin = new Padding(0, 4, 12, 0)
        };

        var btnClear = CreateButton("Xóa log tab hiện tại", BtnNeutral, 26);
        btnClear.Click += (_, _) => GetActiveLogBox()?.Clear();

        var btnCopy = CreateButton("Copy log tab hiện tại", BtnNeutral, 26);
        btnCopy.Click += (_, _) =>
        {
            var box = GetActiveLogBox();
            if (box is not null && !string.IsNullOrEmpty(box.Text))
            {
                Clipboard.SetText(box.Text);
            }
        };

        bar.Controls.AddRange([lbl, _chkAutoScroll, btnClear, btnCopy]);
        return bar;
    }

    private Control BuildLogTabs()
    {
        _tabLogs = new TabControl
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };

        _rtbServerLog = CreateLogBox();
        _rtbFridaLog = CreateLogBox();
        _rtbLauncherLog = CreateLogBox();

        _tabLogs.TabPages.Add(CreateLogTab("Server Log", _rtbServerLog));
        _tabLogs.TabPages.Add(CreateLogTab("Frida / Client Log", _rtbFridaLog));
        _tabLogs.TabPages.Add(CreateLogTab("Launcher / ADB Log", _rtbLauncherLog));

        return _tabLogs;
    }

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
        return layout;
    }

    private static FlowLayoutPanel CreateCardFlowRow(int marginTop = 0, int marginBottom = 0) => new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = true,
        Margin = new Padding(0, marginTop, 0, marginBottom)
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
        Padding = new Padding(10, 8, 10, 8),
        Margin = new Padding(0)
    };

    private static Label CreateStatusBadge(string text, Color backColor) => new()
    {
        Text = text,
        AutoSize = true,
        BackColor = backColor,
        ForeColor = Color.White,
        Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
        Padding = new Padding(9, 4, 9, 4),
        Margin = new Padding(0, 0, 8, 2)
    };

    private Label CreateInlineLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = FgMuted,
        Font = new Font("Segoe UI", 9f),
        Margin = new Padding(2, 6, 3, 2)
    };

    private NumericUpDown CreateNumeric(int min, int max, int val, int width) => new()
    {
        Minimum = min,
        Maximum = max,
        Value = val,
        Width = width,
        BackColor = BgInput,
        ForeColor = FgPrimary,
        BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Segoe UI", 9f),
        Margin = new Padding(2, 2, 8, 2)
    };

    private TextBox CreateTextBox(string text, int width) => new()
    {
        Text = text,
        Width = width,
        BackColor = BgInput,
        ForeColor = FgPrimary,
        BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Segoe UI", 9f),
        Margin = new Padding(2, 2, 6, 2)
    };

    private static Button CreateButton(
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
            MinimumSize = new Size(minWidth, height),
            Padding = new Padding(10, 3, 10, 3),
            Font = new Font("Segoe UI", 9f, style),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 6, 6)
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

    private void LoadSettingsIntoUi()
    {
        _suppressSettingEvents = true;
        try
        {
            var appCfg = _settings.ReadServerAppConfig(_repoRoot);
            _numServerPort.Value = Math.Clamp(appCfg.ListenPort, (int)_numServerPort.Minimum, (int)_numServerPort.Maximum);
            _chkSkipTutorial.Checked = appCfg.SkipForceTutorial;
            _cmbBuildConfig.SelectedItem = string.Equals(_settings.ServerBuildConfig, "Release", StringComparison.OrdinalIgnoreCase)
                ? "Release"
                : "Debug";

            _numVmIndex.Value = Math.Clamp(_settings.MuMuVmIndex, (int)_numVmIndex.Minimum, (int)_numVmIndex.Maximum);
            _txtAdbSerial.Text = _settings.AdbSerial;
            _numFridaPort.Value = Math.Clamp(_settings.FridaPort, (int)_numFridaPort.Minimum, (int)_numFridaPort.Maximum);
            _txtPythonExe.Text = _settings.PythonExe;
        }
        finally
        {
            _suppressSettingEvents = false;
        }
    }

    private void SaveLauncherSettingsFromUi()
    {
        if (_suppressSettingEvents) return;

        _settings.MuMuVmIndex = (int)_numVmIndex.Value;
        _settings.AdbSerial = _txtAdbSerial.Text.Trim();
        _settings.FridaPort = (int)_numFridaPort.Value;
        _settings.PythonExe = string.IsNullOrWhiteSpace(_txtPythonExe.Text) ? "python" : _txtPythonExe.Text.Trim();
        _settings.ServerBuildConfig = _cmbBuildConfig.SelectedItem?.ToString() ?? "Debug";
        _settings.Save(_repoRoot);
        RefreshDbSummary();
        UpdateUiState();
    }

    private void SaveAppSettingsFromUi()
    {
        if (_suppressSettingEvents) return;

        var port = (int)_numServerPort.Value;
        var skip = _chkSkipTutorial.Checked;
        try
        {
            _settings.UpdateServerAppConfig(_repoRoot, port, skip);
            AppendLauncherLog($"[Config] Đã lưu appsettings.json: ListenPort={port}, SkipForceTutorial={skip}", Color.LightGreen);
            if (_serverProcess?.IsRunning == true)
            {
                AppendLauncherLog("[Config] Lưu ý: Server đang chạy — bấm 'Restart' để áp dụng cấu hình mới.", Color.Gold);
            }
        }
        catch (Exception ex)
        {
            AppendLauncherLog($"[Config ERR] Không lưu được appsettings.json: {ex.Message}", Color.Salmon);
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
                UpdateUiState();
                RefreshDbSummary();
            }
        }
    }

    private void SetActionButtonsEnabled(bool enabled)
    {
        foreach (var btn in new[]
        {
            _btnStartAll, _btnStopAll,
            _btnStartServer, _btnStopServer, _btnRestartServer, _btnRebuildServer, _btnCheckHealth, _btnReloadCsv, _btnSyncMaster,
            _btnAutoDetectMuMu, _btnLaunchMuMu, _btnSetupBridge, _btnSpawnHook, _btnAttachHook, _btnStopHook, _btnForceStopGame, _btnClearClientPrefs,
            _btnBackupDb, _btnRestoreDb, _btnResetDb
        })
        {
            btn.Enabled = enabled;
        }

        if (enabled)
        {
            UpdateUiState();
        }
    }

    private void UpdateUiState()
    {
        if (IsDisposed) return;

        bool serverRunning = _serverProcess?.IsRunning == true;
        bool fridaRunning = _fridaProcess?.IsRunning == true;

        _lblServerBadge.Text = serverRunning
            ? $"Server: Running (PID {_serverProcess!.ProcessId})"
            : "Server: Đang tắt";
        _lblServerBadge.BackColor = serverRunning ? AccentGreen : AccentRed;

        _lblBridgeBadge.Text = _bridgeReady
            ? $"ADB/Frida: {_bridgeInfo}"
            : "ADB/Frida: Chưa setup";
        _lblBridgeBadge.BackColor = _bridgeReady ? AccentTeal : BtnNeutral;

        _lblHookBadge.Text = fridaRunning
            ? $"Client Hook: Active (PID {_fridaProcess!.ProcessId})"
            : "Client Hook: Đang tắt";
        _lblHookBadge.BackColor = fridaRunning ? AccentBlue : BtnNeutral;

        if (_opLock.CurrentCount > 0)
        {
            _btnStartServer.Enabled = !serverRunning;
            _btnStopServer.Enabled = serverRunning;
            _btnRestartServer.Enabled = serverRunning;
            _btnSpawnHook.Enabled = !fridaRunning;
            _btnAttachHook.Enabled = !fridaRunning;
            _btnStopHook.Enabled = fridaRunning;
        }
    }

    private async Task StartAllAndPlayAsync()
    {
        await RunExclusiveAsync(async () =>
        {
            SaveLauncherSettingsFromUi();
            var serverPort = (int)_numServerPort.Value;
            var fridaPort = (int)_numFridaPort.Value;

            AppendLauncherLog("=== [Start All & Play] Bắt đầu khởi chạy toàn hệ thống ===", Color.LightSkyBlue);

            // 1. Auto-detect MuMu instance if running; optionally launch if none running
            var instances = await _mumuAdb.QueryMuMuInstancesAsync(_settings.MuMuManagerPath);
            var running = instances.FirstOrDefault(i => i.IsStarted && !string.IsNullOrWhiteSpace(i.Serial));
            if (running is not null && !string.IsNullOrWhiteSpace(running.Serial))
            {
                if (!string.Equals(_txtAdbSerial.Text.Trim(), running.Serial, StringComparison.OrdinalIgnoreCase))
                {
                    _txtAdbSerial.Text = running.Serial;
                    _numVmIndex.Value = Math.Clamp(running.Index, (int)_numVmIndex.Minimum, (int)_numVmIndex.Maximum);
                    SaveLauncherSettingsFromUi();
                }
                AppendLauncherLog($"[MuMu] Đang chạy VM #{running.Index} ({running.Name}) @ {running.Serial}", Color.LightGreen);
            }
            else if (File.Exists(_settings.MuMuManagerPath))
            {
                var ask = MessageBox.Show(
                    this,
                    $"Chưa thấy MuMu Player 12 đang chạy. Bạn có muốn tự mở VM #{_settings.MuMuVmIndex} và đợi khởi động không?",
                    "Mở MuMu Player 12",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (ask != DialogResult.Yes)
                {
                    AppendLauncherLog("[Start All] Hủy bởi người dùng vì MuMu chưa chạy.", Color.Gold);
                    return;
                }

                var launch = await _mumuAdb.LaunchMuMuAsync(_settings.MuMuManagerPath, _settings.MuMuVmIndex);
                AppendLauncherLog($"[MuMu] Launch VM #{_settings.MuMuVmIndex}: {launch.Message}", launch.Ok ? Color.LightGreen : Color.Salmon);
                if (!launch.Ok) return;

                AppendLauncherLog("[MuMu] Đang đợi Android khởi động (tối đa 60s)...", Color.LightSkyBlue);
                var deadline = DateTime.UtcNow.AddSeconds(60);
                while (DateTime.UtcNow < deadline)
                {
                    await Task.Delay(2000);
                    var probe = await _mumuAdb.QueryMuMuInstancesAsync(_settings.MuMuManagerPath);
                    var started = probe.FirstOrDefault(i => i.Index == _settings.MuMuVmIndex && i.IsStarted && !string.IsNullOrWhiteSpace(i.Serial))
                                  ?? probe.FirstOrDefault(i => i.IsStarted && !string.IsNullOrWhiteSpace(i.Serial));
                    if (started is not null && !string.IsNullOrWhiteSpace(started.Serial))
                    {
                        _txtAdbSerial.Text = started.Serial;
                        SaveLauncherSettingsFromUi();
                        // Give Android adbd 2s to finish initializing
                        await Task.Delay(2000);
                        break;
                    }
                }
            }

            // 2. Setup ADB & frida-server bridge
            if (!await SetupBridgeCoreAsync(serverPort, fridaPort))
            {
                return;
            }

            // 3. Start Server & wait /health
            if (!await StartServerCoreAsync(serverPort))
            {
                return;
            }

            // 4. Start Frida Hook (spawn game cleanly)
            await StartFridaHookCoreAsync(attach: false, fridaPort);
            _tabLogs.SelectedIndex = 0; // Focus Server Log when playing
            AppendLauncherLog("=== [Start All & Play] Sẵn sàng! Hãy chơi trên cửa sổ MuMu Player 12 ===", Color.LightGreen);
        });
    }

    private async Task StopAllUserActionAsync()
    {
        await RunExclusiveAsync(async () =>
        {
            AppendLauncherLog("=== [Stop All] Đang dừng Hook, Game & Private Server ===", Color.Gold);
            await StopAllProcessesAsync(stopGameOnAdb: _bridgeReady);
            AppendLauncherLog("=== [Stop All] Đã dừng toàn bộ tiến trình ===", Color.LightGreen);
        });
    }

    private async Task StopAllProcessesAsync(bool stopGameOnAdb)
    {
        await StopFridaCoreAsync();

        if (stopGameOnAdb && File.Exists(_settings.AdbExePath) && !string.IsNullOrWhiteSpace(_settings.AdbSerial))
        {
            var fs = await _mumuAdb.ForceStopGameAsync(_settings.AdbExePath, _settings.AdbSerial, _settings.PackageName);
            AppendLauncherLog($"[ADB] {fs.Message}", fs.Ok ? FgMuted : Color.Gold);
        }

        await StopServerCoreAsync();
    }

    private async Task StartServerOnlyAsync()
    {
        var serverPort = (int)_numServerPort.Value;
        await StartServerCoreAsync(serverPort);
    }

    private async Task StopServerOnlyAsync() => await StopServerCoreAsync();

    private async Task RestartServerAsync()
    {
        await StopServerCoreAsync();
        await StartServerCoreAsync((int)_numServerPort.Value);
    }

    private async Task RebuildServerAsync()
    {
        if (_serverProcess?.IsRunning == true)
        {
            AppendLauncherLog("[Build] Dừng Server đang chạy trước khi build...", Color.Gold);
            await StopServerCoreAsync();
        }

        var ok = await BuildServerProjectAsync();
        if (ok)
        {
            AppendLauncherLog("[Build] Rebuild AOPrivateServer thành công!", Color.LightGreen);
        }
    }

    private async Task<bool> BuildServerProjectAsync()
    {
        var csproj = _settings.GetServerProjectFile(_repoRoot);
        var config = _settings.ServerBuildConfig;
        AppendLauncherLog($"[Build] dotnet build \"{csproj}\" -c {config}", Color.LightSkyBlue);
        var res = await ManagedProcess.RunOneShotAsync(
            "dotnet",
            $"build \"{csproj}\" -c {config}",
            _repoRoot,
            timeoutMs: 120000);

        if (!string.IsNullOrWhiteSpace(res.StdOut))
        {
            foreach (var line in res.StdOut.Split('\n'))
            {
                AppendLauncherLog($"  {line.TrimEnd('\r')}", FgMuted);
            }
        }
        if (!string.IsNullOrWhiteSpace(res.StdErr))
        {
            foreach (var line in res.StdErr.Split('\n'))
            {
                AppendLauncherLog($"  [ERR] {line.TrimEnd('\r')}", Color.Salmon);
            }
        }

        if (res.ExitCode != 0)
        {
            AppendLauncherLog($"[Build ERR] Build thất bại (exit={res.ExitCode}).", Color.Salmon);
            return false;
        }
        return true;
    }

    private async Task<bool> StartServerCoreAsync(int serverPort)
    {
        if (_serverProcess?.IsRunning == true)
        {
            AppendLauncherLog($"[Server] Server đang chạy (PID {_serverProcess.ProcessId}).", Color.LightGreen);
            return true;
        }

        var exePath = _settings.GetServerExePath(_repoRoot);
        if (!File.Exists(exePath))
        {
            AppendLauncherLog("[Server] Chưa thấy AOPrivateServer.exe, tự động build...", Color.Gold);
            if (!await BuildServerProjectAsync())
            {
                return false;
            }
        }

        // Clean up any stray external AOPrivateServer process on same machine before binding port
        foreach (var existing in Process.GetProcessesByName("AOPrivateServer"))
        {
            AppendLauncherLog($"[Server] Đóng tiến trình AOPrivateServer cũ (PID {existing.Id})...", Color.Gold);
            try { existing.Kill(entireProcessTree: true); existing.WaitForExit(3000); }
            catch { }
            finally { existing.Dispose(); }
        }

        var workDir = _settings.GetServerProjectDir(_repoRoot);
        AppendLauncherLog($"[Server] Starting {exePath} (cwd={workDir})...", Color.LightSkyBlue);

        _serverProcess = ManagedProcess.Start(
            "AOPrivateServer",
            exePath,
            string.Empty,
            workDir,
            extraEnvironment: new Dictionary<string, string>
            {
                ["DOTNET_ENVIRONMENT"] = "Development"
            },
            onOutput: (line, isErr) => AppendServerLog(line, isErr),
            onExited: code =>
            {
                SafeUi(() =>
                {
                    AppendLauncherLog($"[Server] Process exited (code={code}).", code == 0 ? FgMuted : Color.Salmon);
                    UpdateUiState();
                });
            });

        // Poll /health up to 20s
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            if (_serverProcess is null || !_serverProcess.IsRunning)
            {
                AppendLauncherLog("[Server ERR] Server thoát sớm khi khởi động. Kiểm tra tab Server Log.", Color.Salmon);
                return false;
            }

            var (ok, _) = await _mumuAdb.CheckServerHealthAsync(serverPort);
            if (ok)
            {
                AppendLauncherLog($"[Server] /health OK tại http://127.0.0.1:{serverPort}/health", Color.LightGreen);
                UpdateUiState();
                RefreshDbSummary();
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
        AppendLauncherLog("[Server] Đang tắt AOPrivateServer...", Color.Gold);
        var proc = _serverProcess;
        _serverProcess = null;
        await proc.StopAsync();
        UpdateUiState();
        RefreshDbSummary();
    }

    private async Task CheckHealthAsync()
    {
        var port = (int)_numServerPort.Value;
        var (ok, detail) = await _mumuAdb.CheckServerHealthAsync(port);
        AppendLauncherLog(
            ok ? $"[/health OK] {detail}" : $"[/health FAIL] {detail}",
            ok ? Color.LightGreen : Color.Salmon);
    }

    private async Task ReloadServerConfigActionAsync()
    {
        var port = (int)_numServerPort.Value;
        var (ok, detail) = await _mumuAdb.ReloadServerConfigAsync(port);
        AppendLauncherLog(
            ok ? $"[Reload CSV OK] {detail}" : $"[Reload CSV ERR] {detail}",
            ok ? Color.LightGreen : Color.Salmon);
    }

    private async Task SyncMasterToClientAsync()
    {
        var scriptPath = _settings.GetSyncMasterScriptPath(_repoRoot);
        if (!File.Exists(scriptPath))
        {
            AppendLauncherLog($"[Sync ERR] Không tìm thấy script: {scriptPath}", Color.Salmon);
            return;
        }

        var port = (int)_numServerPort.Value;
        var args = _serverProcess?.IsRunning == true
            ? $"\"{scriptPath}\" --reload-url http://127.0.0.1:{port}/admin/reload-config"
            : $"\"{scriptPath}\"";

        AppendLauncherLog($"[Sync Master] {_settings.PythonExe} {args}", Color.LightSkyBlue);
        var res = await ManagedProcess.RunOneShotAsync(
            _settings.PythonExe,
            args,
            _repoRoot,
            timeoutMs: 120000);

        if (!string.IsNullOrWhiteSpace(res.StdOut))
        {
            foreach (var line in res.StdOut.Split('\n'))
            {
                AppendLauncherLog($"  {line.TrimEnd('\r')}", FgMuted);
            }
        }
        if (!string.IsNullOrWhiteSpace(res.StdErr))
        {
            foreach (var line in res.StdErr.Split('\n'))
            {
                AppendLauncherLog($"  [ERR] {line.TrimEnd('\r')}", Color.Salmon);
            }
        }
        AppendLauncherLog(
            res.ExitCode == 0 ? "[Sync Master] Hoàn tất đồng bộ MasterOverride -> CustomBundles!" : $"[Sync Master ERR] Thất bại (exit={res.ExitCode}).",
            res.ExitCode == 0 ? Color.LightGreen : Color.Salmon);
    }

    private async Task AutoDetectMuMuAsync()
    {
        var list = await _mumuAdb.QueryMuMuInstancesAsync(_settings.MuMuManagerPath);
        if (list.Count == 0)
        {
            AppendLauncherLog("[MuMu] Không lấy được danh sách VM từ MuMuManager.exe.", Color.Gold);
            return;
        }

        foreach (var vm in list)
        {
            AppendLauncherLog($"[MuMu] VM #{vm.Index} '{vm.Name}' | started={vm.IsStarted} | adb={vm.Serial ?? "n/a"}", FgMuted);
        }

        var running = list.FirstOrDefault(x => x.IsStarted && !string.IsNullOrWhiteSpace(x.Serial));
        if (running is not null && !string.IsNullOrWhiteSpace(running.Serial))
        {
            _suppressSettingEvents = true;
            _numVmIndex.Value = Math.Clamp(running.Index, (int)_numVmIndex.Minimum, (int)_numVmIndex.Maximum);
            _txtAdbSerial.Text = running.Serial;
            _suppressSettingEvents = false;
            SaveLauncherSettingsFromUi();
            AppendLauncherLog($"[MuMu] Đã chọn VM #{running.Index} ({running.Serial}).", Color.LightGreen);
        }
    }

    private async Task LaunchMuMuAsync()
    {
        var vm = (int)_numVmIndex.Value;
        var res = await _mumuAdb.LaunchMuMuAsync(_settings.MuMuManagerPath, vm);
        AppendLauncherLog($"[MuMu] Launch VM #{vm}: {res.Message}", res.Ok ? Color.LightGreen : Color.Salmon);
    }

    private async Task SetupBridgeOnlyAsync()
    {
        await SetupBridgeCoreAsync((int)_numServerPort.Value, (int)_numFridaPort.Value);
    }

    private async Task<bool> SetupBridgeCoreAsync(int serverPort, int fridaPort)
    {
        var serial = _txtAdbSerial.Text.Trim();
        var (ok, detail) = await _mumuAdb.PrepareBridgeAsync(
            _settings.AdbExePath,
            serial,
            serverPort,
            fridaPort,
            msg => AppendLauncherLog(msg, FgMuted));

        _bridgeReady = ok;
        _bridgeInfo = ok ? serial : "Lỗi";
        AppendLauncherLog($"[Bridge] {detail}", ok ? Color.LightGreen : Color.Salmon);
        UpdateUiState();
        return ok;
    }

    private async Task StartFridaHookAsync(bool attach)
    {
        if (!_bridgeReady)
        {
            var ok = await SetupBridgeCoreAsync((int)_numServerPort.Value, (int)_numFridaPort.Value);
            if (!ok) return;
        }

        if (_serverProcess?.IsRunning != true)
        {
            var ans = MessageBox.Show(
                this,
                "AOPrivateServer chưa chạy. Bạn có muốn Launcher tự khởi động Server trước không?",
                "Server chưa chạy",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (ans == DialogResult.Yes)
            {
                if (!await StartServerCoreAsync((int)_numServerPort.Value)) return;
            }
        }

        await StartFridaHookCoreAsync(attach, (int)_numFridaPort.Value);
    }

    private async Task StartFridaHookCoreAsync(bool attach, int fridaPort)
    {
        await StopFridaCoreAsync();

        var scriptPath = _settings.GetFridaRunnerScriptPath(_repoRoot);
        var hookJsPath = _settings.GetFridaHookJsPath(_repoRoot);
        if (!File.Exists(scriptPath) || !File.Exists(hookJsPath))
        {
            AppendLauncherLog($"[Frida ERR] Thiếu script {scriptPath} hoặc {hookJsPath}", Color.Salmon);
            return;
        }

        var attachFlag = attach ? "--attach " : string.Empty;
        var args = $"-u \"{scriptPath}\" --host 127.0.0.1:{fridaPort} --pkg {_settings.PackageName} --script \"{hookJsPath}\" {attachFlag}--seconds 0";
        AppendLauncherLog($"[Frida] Running: {_settings.PythonExe} {args}", Color.LightSkyBlue);

        _fridaProcess = ManagedProcess.Start(
            "FridaHook",
            _settings.PythonExe,
            args,
            _repoRoot,
            extraEnvironment: new Dictionary<string, string>
            {
                ["PYTHONIOENCODING"] = "utf-8",
                ["PYTHONUTF8"] = "1"
            },
            onOutput: (line, isErr) => AppendFridaLog(line, isErr),
            onExited: code =>
            {
                SafeUi(() =>
                {
                    AppendLauncherLog($"[Frida] Hook process exited (code={code}).", code == 0 ? FgMuted : Color.Gold);
                    UpdateUiState();
                });
            });

        UpdateUiState();
    }

    private async Task StopFridaOnlyAsync() => await StopFridaCoreAsync();

    private async Task StopFridaCoreAsync()
    {
        if (_fridaProcess is null) return;
        AppendLauncherLog("[Frida] Đang dừng client hook...", Color.Gold);
        var proc = _fridaProcess;
        _fridaProcess = null;
        await proc.StopAsync();
        UpdateUiState();
    }

    private async Task ForceStopGameAsync()
    {
        await StopFridaCoreAsync();
        var serial = _txtAdbSerial.Text.Trim();
        var res = await _mumuAdb.ForceStopGameAsync(_settings.AdbExePath, serial, _settings.PackageName);
        AppendLauncherLog($"[ADB] {res.Message}", res.Ok ? Color.LightGreen : Color.Salmon);
    }

    private async Task ClearClientPrefsOnlyAsync()
    {
        var ask = MessageBox.Show(
            this,
            $"Launcher sẽ force-stop {_settings.PackageName} và xóa file PlayerPrefs trên MuMu (reset FIRST_GEN_CHOOSED & USERID/UUID để tạo lại nhân vật).\nThư mục Caches vẫn được giữ nguyên 100%.\n\nTiếp tục?",
            "Xóa Client PlayerPrefs",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (ask != DialogResult.Yes) return;

        await StopFridaCoreAsync();
        var serial = _txtAdbSerial.Text.Trim();
        var res = await _mumuAdb.ClearClientPlayerPrefsAsync(_settings.AdbExePath, serial, _settings.PackageName);
        AppendLauncherLog(
            res.Ok ? $"[Client] {res.Message}" : $"[Client ERR] {res.Message}",
            res.Ok ? Color.LightGreen : Color.Salmon);
    }

    private void RefreshDbSummary()
    {
        if (IsDisposed) return;

        var dbPath = _settings.ReadServerAppConfig(_repoRoot).DatabaseFullPath;
        var info = _dbMgr.Inspect(dbPath);
        if (!info.Exists)
        {
            _lblDbSummary.Text = $"DB: Chưa tồn tại ({Path.GetFileName(dbPath)})\nTrạng thái: Sẵn sàng Tạo nhân vật mới (SkipForceTutorial={_chkSkipTutorial.Checked}).";
            _lblDbSummary.ForeColor = Color.LightSkyBlue;
        }
        else
        {
            var kb = Math.Max(1, info.FileSizeBytes / 1024);
            _lblDbSummary.Text = $"DB: {Path.GetFileName(dbPath)} ({kb} KB | {info.LastModified:MM-dd HH:mm:ss})\n{info.PlayerSummary}";
            _lblDbSummary.ForeColor = Color.FromArgb(203, 213, 224);
        }
    }

    private void BackupDatabase()
    {
        var dbPath = _settings.ReadServerAppConfig(_repoRoot).DatabaseFullPath;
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
        var dbPath = _settings.ReadServerAppConfig(_repoRoot).DatabaseFullPath;
        var backupDir = _dbMgr.GetBackupDir(dbPath);
        Directory.CreateDirectory(backupDir);

        using var dlg = new OpenFileDialog
        {
            InitialDirectory = backupDir,
            Filter = "SQLite DB (*.db)|*.db|All files (*.*)|*.*",
            Title = "Chọn file backup ao_private.db để khôi phục"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        if (_serverProcess?.IsRunning == true)
        {
            var ask = MessageBox.Show(
                this,
                "Server đang chạy. Cần dừng Server và Game trước khi khôi phục DB. Tiếp tục?",
                "Khôi phục DB",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (ask != DialogResult.Yes) return;
            await StopAllProcessesAsync(stopGameOnAdb: _bridgeReady);
        }

        _dbMgr.Restore(dlg.FileName, dbPath);
        AppendLauncherLog($"[DB] Đã khôi phục DB từ: {dlg.FileName}", Color.LightGreen);
        RefreshDbSummary();
    }

    private async Task ResetDatabaseAsync()
    {
        var dbPath = _settings.ReadServerAppConfig(_repoRoot).DatabaseFullPath;
        bool hasDb = File.Exists(dbPath);
        bool serverBusy = _serverProcess?.IsRunning == true || Process.GetProcessesByName("AOPrivateServer").Length > 0;

        if (serverBusy)
        {
            var confirmStop = MessageBox.Show(
                this,
                "Server đang chạy và giữ file DB. Launcher sẽ dừng Server + Game trước khi xóa DB về bước tạo nhân vật. Tiếp tục?",
                "Reset Data về Tạo nhân vật",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirmStop != DialogResult.Yes) return;

            await StopAllProcessesAsync(stopGameOnAdb: _bridgeReady);
            foreach (var p in Process.GetProcessesByName("AOPrivateServer"))
            {
                try { p.Kill(entireProcessTree: true); p.WaitForExit(3000); }
                catch { }
                finally { p.Dispose(); }
            }
        }

        bool makeBackup = false;
        if (hasDb)
        {
            var backupAsk = MessageBox.Show(
                this,
                "Bạn có muốn Backup file DB hiện tại trước khi xóa về trạng thái Tạo nhân vật mới không?\n\n• Yes: Backup rồi xóa DB\n• No: Xóa thẳng không backup\n• Cancel: Hủy thao tác",
                "Xác nhận Reset Data",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (backupAsk == DialogResult.Cancel) return;
            makeBackup = backupAsk == DialogResult.Yes;
        }

        var backupPath = _dbMgr.ResetDatabase(dbPath, makeBackup);
        if (backupPath is not null)
        {
            AppendLauncherLog($"[DB] Đã backup bản cũ: {backupPath}", Color.LightSkyBlue);
        }

        AppendLauncherLog("[DB] Đã xóa sạch ao_private.db!", Color.LightGreen);

        // Also clear Unity's client-side PlayerPrefs (FIRST_GEN_CHOOSED / USERID / UUID) so MuMu opens 3D Character Creation.
        var serial = _txtAdbSerial.Text.Trim();
        var clientReset = await _mumuAdb.ClearClientPlayerPrefsAsync(_settings.AdbExePath, serial, _settings.PackageName);
        if (clientReset.Ok)
        {
            AppendLauncherLog($"[Client] {clientReset.Message}", Color.LightGreen);
        }
        else
        {
            AppendLauncherLog($"[Client WARN] Chưa xóa được PlayerPrefs trên MuMu ({clientReset.Message}). Khi mở MuMu hãy bấm 'Xóa Client Prefs' hoặc bấm 'Reset Data' lại.", Color.Gold);
        }

        RefreshDbSummary();
    }

    private void ShowPathsDialog()
    {
        using var dlg = new Form
        {
            Text = "Cấu hình đường dẫn MuMu & APK",
            AutoScaleMode = AutoScaleMode.Dpi,
            Size = new Size(660, 260),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = BgCard,
            ForeColor = FgPrimary,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 4 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var txtAdb = new TextBox { Dock = DockStyle.Fill, Text = _settings.AdbExePath, BackColor = BgInput, ForeColor = FgPrimary };
        var txtMuMu = new TextBox { Dock = DockStyle.Fill, Text = _settings.MuMuManagerPath, BackColor = BgInput, ForeColor = FgPrimary };
        var txtPkg = new TextBox { Dock = DockStyle.Fill, Text = _settings.PackageName, BackColor = BgInput, ForeColor = FgPrimary };

        grid.Controls.Add(CreateInlineLabel("adb.exe:"), 0, 0);
        grid.Controls.Add(txtAdb, 1, 0);
        grid.Controls.Add(CreateInlineLabel("MuMuManager.exe:"), 0, 1);
        grid.Controls.Add(txtMuMu, 1, 1);
        grid.Controls.Add(CreateInlineLabel("Package Name:"), 0, 2);
        grid.Controls.Add(txtPkg, 1, 2);

        var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var btnSave = CreateButton("Lưu", AccentGreen, 30, minWidth: 85);
        var btnCancel = CreateButton("Hủy", BtnNeutral, 30, minWidth: 85);
        btnSave.Click += (_, _) =>
        {
            _settings.AdbExePath = txtAdb.Text.Trim();
            _settings.MuMuManagerPath = txtMuMu.Text.Trim();
            _settings.PackageName = txtPkg.Text.Trim();
            _settings.Save(_repoRoot);
            AppendLauncherLog("[Config] Đã lưu đường dẫn ADB/MuMu vào launcher_settings.json.", Color.LightGreen);
            dlg.DialogResult = DialogResult.OK;
        };
        btnCancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btnPanel.Controls.AddRange([btnSave, btnCancel]);

        grid.Controls.Add(btnPanel, 1, 3);
        dlg.Controls.Add(grid);
        dlg.ShowDialog(this);
    }

    private void OpenPathInShell(string path, bool createDir = false)
    {
        try
        {
            if (createDir && !Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }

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
        {
            color = Color.Salmon;
        }
        else if (line.StartsWith("[API]", StringComparison.OrdinalIgnoreCase))
        {
            color = Color.LightSkyBlue;
        }
        else if (line.Contains("[RESP]", StringComparison.OrdinalIgnoreCase))
        {
            color = Color.LightGreen;
        }
        else if (line.Contains("[Part:", StringComparison.OrdinalIgnoreCase))
        {
            color = FgMuted;
        }

        AppendLogLine(_rtbServerLog, line, color);
    }

    private void AppendFridaLog(string line, bool isErr)
    {
        var color = FgPrimary;
        if (isErr || line.Contains("err", StringComparison.OrdinalIgnoreCase)
                  || line.Contains("exception", StringComparison.OrdinalIgnoreCase))
        {
            color = Color.Salmon;
        }
        else if (line.Contains("[PY]", StringComparison.OrdinalIgnoreCase))
        {
            color = Color.LightSkyBlue;
        }
        else if (line.Contains("redirect", StringComparison.OrdinalIgnoreCase) || line.Contains("hook", StringComparison.OrdinalIgnoreCase))
        {
            color = Color.LightGreen;
        }

        AppendLogLine(_rtbFridaLog, line, color);
    }

    private void AppendLauncherLog(string line, Color color)
    {
        var stamped = $"[{DateTime.Now:HH:mm:ss}] {line}";
        AppendLogLine(_rtbLauncherLog, stamped, color);
    }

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
            if (InvokeRequired)
            {
                BeginInvoke(action);
            }
            else
            {
                action();
            }
        }
        catch
        {
            // Ignore race if form is disposing.
        }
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

            try
            {
                await StopAllProcessesAsync(stopGameOnAdb: false);
            }
            finally
            {
                _shutdownCompleted = true;
                if (!IsDisposed)
                {
                    BeginInvoke(Close);
                }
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
}
