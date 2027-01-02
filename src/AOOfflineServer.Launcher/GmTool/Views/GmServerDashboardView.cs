using System.Diagnostics;
using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.GmTool.Controls;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool.Views;

public sealed class GmServerDashboardView : UserControl
{
    private readonly Func<int, int> _scalePx;
    private readonly GmApiClient _api;
    private readonly GmHostContext _host;
    private readonly Action<string, bool> _setStatus;
    private readonly Action _refreshAllRequested;
    private readonly Action<int>? _onBackupCountUpdated;

    private readonly AtelierStatCard _cardServer;
    private readonly AtelierStatCard _cardDb;
    private readonly AtelierStatCard _cardConfig;
    private readonly AtelierStatCard _cardAssets;
    private readonly AtelierStatCard _cardPlayers;
    private readonly AtelierStatCard _cardEvents;

    private readonly AtelierDataGridView _gridFeed;
    private readonly AtelierDataGridView _gridBackups;
    private readonly AtelierDropdown _cmbBackupFilter;
    private readonly Label _lblFeedSummary;
    private readonly Label _lblBackupStatus;

    private List<GmRequestLogEntry> _feedItems = [];
    private List<GmBackupEntry> _allBackups = [];
    private List<GmBackupEntry> _shownBackups = [];

    private int S(int px) => _scalePx(px);

    public GmServerDashboardView(
        Func<int, int> scalePx,
        GmApiClient api,
        GmHostContext host,
        Action<string, bool> setStatus,
        Action refreshAllRequested,
        Action<int>? onBackupCountUpdated = null)
    {
        _scalePx = scalePx;
        _api = api;
        _host = host;
        _setStatus = setStatus;
        _refreshAllRequested = refreshAllRequested;
        _onBackupCountUpdated = onBackupCountUpdated;

        BackColor = AtelierPalette.DeepIndigo;
        Dock = DockStyle.Fill;

        var root = new BufferedTableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(S(16), S(12), S(16), S(12)),
            ColumnCount = 1,
            RowCount = 3,
            BackColor = AtelierPalette.DeepIndigo
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(100)));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(48)));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // 1. 6 KPI Cards Row
        var kpiRow = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1, Margin = new Padding(0, 0, 0, S(8)), BackColor = AtelierPalette.DeepIndigo };
        for (int i = 0; i < 6; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16.666f));

        _cardServer = MakeCard("Server", "Offline", "Click Start Server", AtelierPalette.CrimsonBright);
        _cardDb = MakeCard("Database", "—", "SQLite WAL", AtelierPalette.GoldMid);
        _cardConfig = MakeCard("Config", "—", "CSV / Hot-Reload", AtelierPalette.GoldMid);
        _cardAssets = MakeCard("Assets & Icons", "—", "gm_icons.zip", AtelierPalette.Teal);
        _cardPlayers = MakeCard("Players", "—", "Online / Idle / Total", AtelierPalette.EmeraldBright);
        _cardEvents = MakeCard("Events & Audit", "—", "Catch-All: —", AtelierPalette.Blue);

        kpiRow.Controls.Add(_cardServer, 0, 0);
        kpiRow.Controls.Add(_cardDb, 1, 0);
        kpiRow.Controls.Add(_cardConfig, 2, 0);
        kpiRow.Controls.Add(_cardAssets, 3, 0);
        kpiRow.Controls.Add(_cardPlayers, 4, 0);
        kpiRow.Controls.Add(_cardEvents, 5, 0);

        // 2. Quick Actions Bar
        var actionsBar = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, S(4), 0, S(4)), BackColor = AtelierPalette.DeepIndigo };
        var btnReload = MakeBtn("Reload CSV Config", AtelierButtonStyle.Emerald, AtelierButtonIcon.Refresh, S(156), AtelierPalette.DeepIndigo);
        var btnBackupDb = MakeBtn("Backup Save DB", AtelierButtonStyle.GoldHero, AtelierButtonIcon.Shield, S(142), AtelierPalette.DeepIndigo);
        var btnRestart = MakeBtn("Restart Server", AtelierButtonStyle.Amber, AtelierButtonIcon.Refresh, S(136), AtelierPalette.DeepIndigo);
        var btnOpenCfg = MakeBtn("Open config/", AtelierButtonStyle.Glass, AtelierButtonIcon.Folder, S(124), AtelierPalette.DeepIndigo);
        var btnRefresh = MakeBtn("Refresh Feed", AtelierButtonStyle.Glass, AtelierButtonIcon.Refresh, S(124), AtelierPalette.DeepIndigo);

        btnReload.Click += async (_, _) =>
        {
            var (ok, detail) = await _host.ReloadConfigAsync();
            _setStatus(ok ? $"Config reloaded: {detail}" : $"Reload failed: {detail}", !ok);
            await RefreshAsync();
        };
        btnBackupDb.Click += (_, _) =>
        {
            _host.BackupDb();
            _setStatus("Database backup requested from Launcher.", false);
        };
        btnRestart.Click += async (_, _) =>
        {
            _setStatus("Restarting AOOfflineServer...", false);
            var ok = await _host.RestartServerAsync();
            _setStatus(ok ? "Server restarted cleanly." : "Server restart failed — check Launcher Logs.", !ok);
            _refreshAllRequested();
        };
        btnOpenCfg.Click += (_, _) => OpenConfigFolder();
        btnRefresh.Click += async (_, _) => await RefreshAsync();

        actionsBar.Controls.AddRange([btnReload, btnBackupDb, btnRestart, btnOpenCfg, btnRefresh]);

        // 3. Split Workbench: Live Request Feed (left) + CSV Backups & Restore (right)
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            SplitterWidth = S(10),
            BackColor = AtelierPalette.DeepIndigo,
            FixedPanel = FixedPanel.Panel2
        };

        var feedCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Live Game Request Feed (Ring Buffer • Last 200)" };
        feedCard.UpdatePadding();
        var feedLayout = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.CardIndigo };
        feedLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        feedLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(24)));

        _gridFeed = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true };
        _gridFeed.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "#", Width = S(50) });
        _gridFeed.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "JST Time", Width = S(84) });
        _gridFeed.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Method", Width = S(76) });
        _gridFeed.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Endpoint Path", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridFeed.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Player", Width = S(104) });
        _gridFeed.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "HTTP", Width = S(52) });
        _gridFeed.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ms", Width = S(46) });
        _gridFeed.CellValueNeeded += OnFeedCellValueNeeded;
        _gridFeed.CellFormatting += OnFeedCellFormatting;

        _lblFeedSummary = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.2f), TextAlign = ContentAlignment.MiddleLeft, Text = "Waiting for server connection..." };
        feedLayout.Controls.Add(_gridFeed, 0, 0);
        feedLayout.Controls.Add(_lblFeedSummary, 0, 1);
        feedCard.Controls.Add(feedLayout);
        split.Panel1.Controls.Add(feedCard);

        var bkpCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "CSV Backups & 1-Click Restore" };
        bkpCard.UpdatePadding();
        var bkpLayout = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = AtelierPalette.CardIndigo };
        bkpLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));
        bkpLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        bkpLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46)));

        var bkpTop = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AtelierPalette.CardIndigo, Margin = Padding.Empty };
        bkpTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bkpTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(86)));
        bkpTop.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _cmbBackupFilter = new AtelierDropdown { Dock = DockStyle.Fill, ScalePx = _scalePx, Margin = new Padding(0, S(2), S(6), S(4)), BackColor = AtelierPalette.CardIndigo };
        _cmbBackupFilter.Items.AddRange(["All Tables", "EventSchedule", "AdventSeason", "ShopCatalog", "GachaBanner", "GachaPool"]);
        _cmbBackupFilter.SelectedIndex = 0;
        _cmbBackupFilter.SelectedIndexChanged += (_, _) => ApplyBackupFilter();
        var btnBkpRefresh = MakeBtn("Refresh", AtelierButtonStyle.Glass, AtelierButtonIcon.None, S(80), AtelierPalette.CardIndigo);
        btnBkpRefresh.Height = S(30);
        btnBkpRefresh.Margin = new Padding(0, S(2), 0, S(4));
        btnBkpRefresh.Click += async (_, _) => await RefreshBackupsOnlyAsync();
        bkpTop.Controls.Add(_cmbBackupFilter, 0, 0);
        bkpTop.Controls.Add(btnBkpRefresh, 1, 0);

        _gridBackups = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true };
        _gridBackups.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Table", Width = S(112) });
        _gridBackups.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Backup Snapshot", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridBackups.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "KB", Width = S(48) });
        _gridBackups.CellValueNeeded += OnBackupCellValueNeeded;

        var bkpFoot = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AtelierPalette.CardIndigo, Padding = new Padding(0, S(6), 0, 0), Margin = Padding.Empty };
        bkpFoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bkpFoot.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(138)));
        bkpFoot.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _lblBackupStatus = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.0f), TextAlign = ContentAlignment.MiddleLeft, Text = "Max 20 snapshots / table." };
        var btnRestore = MakeBtn("Restore Selected", AtelierButtonStyle.Amber, AtelierButtonIcon.Refresh, S(134), AtelierPalette.CardIndigo);
        btnRestore.Height = S(32);
        btnRestore.Click += async (_, _) => await RestoreSelectedBackupAsync();
        bkpFoot.Controls.Add(_lblBackupStatus, 0, 0);
        bkpFoot.Controls.Add(btnRestore, 1, 0);

        bkpLayout.Controls.Add(bkpTop, 0, 0);
        bkpLayout.Controls.Add(_gridBackups, 0, 1);
        bkpLayout.Controls.Add(bkpFoot, 0, 2);
        bkpCard.Controls.Add(bkpLayout);
        split.Panel2.Controls.Add(bkpCard);

        root.Controls.Add(kpiRow, 0, 0);
        root.Controls.Add(actionsBar, 0, 1);
        root.Controls.Add(split, 0, 2);
        Controls.Add(root);

        void EnsureSplit()
        {
            if (split.Width > S(520))
                split.SplitterDistance = Math.Clamp(split.Width - S(420), S(360), split.Width - S(300));
        }
        Resize += (_, _) => EnsureSplit();
        VisibleChanged += (_, _) => EnsureSplit();
        HandleCreated += (_, _) => EnsureSplit();
    }

    private AtelierStatCard MakeCard(string label, string val, string sub, Color accent) =>
        new() { Dock = DockStyle.Fill, ScalePx = _scalePx, Label = label, Value = val, Subtitle = sub, AccentColor = accent, Margin = new Padding(0, 0, S(8), 0) };

    private AtelierButton MakeBtn(string text, AtelierButtonStyle style, AtelierButtonIcon icon, int w, Color backColor) =>
        new() { Text = text, Style = style, VectorIcon = icon, Size = new Size(w, S(34)), CornerRadius = 17, Margin = new Padding(0, 0, S(8), 0), Font = new Font(AtelierPalette.UiFamily, 8.7f, FontStyle.Bold), BackColor = backColor };

    public void ApplyOverview(GmOverviewResponse ov)
    {
        var up = TimeSpan.FromSeconds(Math.Max(0, ov.UptimeSeconds));
        _cardServer.Value = ov.UptimeSeconds >= 3600 ? $"{(int)up.TotalHours}h {up.Minutes:00}m" : $"{up.Minutes}m {up.Seconds:00}s";
        _cardServer.Subtitle = $"{ov.ListenUrl} • {ov.Language.ToUpperInvariant()}";
        _cardServer.AccentColor = AtelierPalette.EmeraldBright;

        _cardDb.Value = $"v{ov.SchemaVersion} {ov.JournalMode.ToUpperInvariant()}";
        _cardDb.Subtitle = Path.GetFileName(ov.DbPath);
        _cardDb.AccentColor = AtelierPalette.GoldMid;

        _cardConfig.Value = $"{ov.LoadedTables} Tables";
        _cardConfig.Subtitle = string.IsNullOrEmpty(ov.ConfigLastError)
            ? $"{ov.ConfigMode} • Reload #{ov.ConfigReloadCount}"
            : "ERR — check logs!";
        _cardConfig.AccentColor = string.IsNullOrEmpty(ov.ConfigLastError) ? AtelierPalette.GoldMid : AtelierPalette.CrimsonBright;

        _cardAssets.Value = ov.GmIconsPackReady ? $"{ov.GmIconsCount:N0} Icons" : "Icons Missing";
        _cardAssets.Subtitle = $"Cache {ov.AssetCacheFiles:N0} • Custom {ov.CustomBundles:N0}";
        _cardAssets.AccentColor = ov.GmIconsPackReady ? AtelierPalette.Teal : AtelierPalette.Amber;

        _cardPlayers.Value = $"{ov.AccountsOnline} Online";
        _cardPlayers.Subtitle = $"{ov.AccountsIdle} Idle • {ov.AccountsTotal} Total";
        _cardPlayers.AccentColor = ov.AccountsOnline > 0 ? AtelierPalette.EmeraldBright : AtelierPalette.Mist;

        _cardEvents.Value = $"{ov.ActiveEventsCount} Active";
        _cardEvents.Subtitle = ov.ActiveAdventEventId > 0
            ? $"Advent EV-{ov.ActiveAdventEventId} • CA={ov.CatchAllCount}"
            : $"Advent Off • Catch-All={ov.CatchAllCount}";
        _cardEvents.AccentColor = ov.CatchAllCount > 0 ? AtelierPalette.CrimsonBright : AtelierPalette.Blue;
    }

    public void SetOffline()
    {
        _cardServer.Value = "Offline";
        _cardServer.Subtitle = _api.BaseUrl;
        _cardServer.AccentColor = AtelierPalette.CrimsonBright;
        _lblFeedSummary.Text = "Server offline — start AOOfflineServer to stream live API requests.";
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        try
        {
            var feedTask = _api.GetRequestsAsync(150, ct);
            var bkpTask = _api.GetBackupsAsync(null, ct);
            await Task.WhenAll(feedTask, bkpTask);

            _feedItems = feedTask.Result.Items ?? [];
            _gridFeed.RowCount = _feedItems.Count;
            _gridFeed.Invalidate();
            int catchAlls = _feedItems.Count(x => x.IsCatchAll);
            _lblFeedSummary.Text = $"Showing {_feedItems.Count} recent game request(s) • Catch-All in view: {catchAlls} • Admin calls excluded.";
            _lblFeedSummary.ForeColor = catchAlls > 0 ? AtelierPalette.CrimsonBright : AtelierPalette.Mist;

            _allBackups = bkpTask.Result.Backups ?? [];
            _onBackupCountUpdated?.Invoke(_allBackups.Count);
            ApplyBackupFilter();
        }
        catch (GmApiException ex)
        {
            if (ex.IsOffline) SetOffline();
            _setStatus(ex.Message, true);
        }
        catch (OperationCanceledException) { }
    }

    private async Task RefreshBackupsOnlyAsync()
    {
        try
        {
            var res = await _api.GetBackupsAsync();
            _allBackups = res.Backups ?? [];
            _onBackupCountUpdated?.Invoke(_allBackups.Count);
            ApplyBackupFilter();
            _setStatus($"Loaded {_allBackups.Count} CSV backup snapshot(s).", false);
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private void ApplyBackupFilter()
    {
        var filter = _cmbBackupFilter.SelectedIndex <= 0 ? string.Empty : (_cmbBackupFilter.SelectedItem ?? string.Empty);
        _shownBackups = string.IsNullOrEmpty(filter)
            ? [.. _allBackups]
            : _allBackups.Where(b => b.TableName.StartsWith(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        _gridBackups.RowCount = _shownBackups.Count;
        _gridBackups.Invalidate();
        _lblBackupStatus.Text = $"{_shownBackups.Count} snapshot(s) (max 20/table).";
    }

    private async Task RestoreSelectedBackupAsync()
    {
        if (_gridBackups.CurrentRow is null) return;
        int idx = _gridBackups.CurrentRow.Index;
        if (idx < 0 || idx >= _shownBackups.Count) return;
        var entry = _shownBackups[idx];
        var ask = MessageBox.Show(this, $"Restore '{entry.TableName}' from snapshot?\n\n{entry.FileName}\n\nA pre-restore backup will be created automatically before overwriting.", "Confirm CSV Restore", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (ask != DialogResult.Yes) return;
        try
        {
            var res = await _api.RestoreBackupAsync(entry.FileName);
            _setStatus($"Restored {res.TableName} from {res.RestoredFrom} — Reload #{res.ReloadCount} OK.", false);
            await RefreshAsync();
        }
        catch (GmApiException ex)
        {
            _setStatus(ex.Message, true);
            MessageBox.Show(this, ex.Message, "Restore Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnFeedCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _feedItems.Count) return;
        var item = _feedItems[e.RowIndex];
        var t = item.TimestampJst.Length >= 19 ? item.TimestampJst[11..19] : item.TimestampJst;
        e.Value = e.ColumnIndex switch
        {
            0 => item.Seq,
            1 => t,
            2 => item.Method,
            3 => item.IsCatchAll ? $"[CATCH-ALL] {item.Path}" : item.Path,
            4 => item.PlayerId > 0 ? $"#{item.PlayerId} {item.PlayerName}" : "—",
            5 => item.StatusCode,
            6 => item.ElapsedMs,
            _ => string.Empty
        };
    }

    private void OnFeedCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _feedItems.Count || e.CellStyle is null) return;
        var item = _feedItems[e.RowIndex];
        if (item.IsCatchAll || item.StatusCode >= 400)
        {
            e.CellStyle.ForeColor = AtelierPalette.CrimsonBright;
            e.CellStyle.BackColor = Color.FromArgb(46, 26, 34);
        }
        else if (e.ColumnIndex == 5 && item.StatusCode == 200)
        {
            e.CellStyle.ForeColor = AtelierPalette.EmeraldBright;
        }
    }

    private void OnBackupCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _shownBackups.Count) return;
        var b = _shownBackups[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => b.TableName.Replace(".csv", string.Empty, StringComparison.OrdinalIgnoreCase),
            1 => b.FileName,
            2 => Math.Max(1, b.SizeBytes / 1024),
            _ => string.Empty
        };
    }

    private void OpenConfigFolder()
    {
        var dir = Path.Combine(_host.AppRoot, "config", "table");
        if (!Directory.Exists(dir)) dir = Path.Combine(_host.AppRoot, "config");
        if (Directory.Exists(dir))
            Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
    }
}
