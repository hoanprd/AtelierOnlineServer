using System.Drawing.Imaging;
using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.GmTool.Controls;
using AOOfflineServer.Launcher.GmTool.Views;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool;

/// <summary>
/// Integrated modeless Atelier GM Console (D1=A1, D2=I1, D3=P1, D4=L1).
/// Original visual architecture: Top Horizontal Atelier Command Ribbon (6 tabs)
/// + Lazy Split Master-Detail Workbench (WM_SETREDRAW tab swaps) + Footer JST Status Strip.
/// </summary>
public sealed class GmToolForm : Form
{
    private readonly GmHostContext _host;
    private readonly GmApiClient _api;
    private readonly GmIconCache _icons;
    private readonly Bitmap? _puniThumb;
    private readonly CancellationTokenSource _cts = new();
    private readonly System.Windows.Forms.Timer _pollTimer;

    private readonly AtelierPillBadge _badgeServer;
    private readonly AtelierButton _btnServerAction;
    private readonly AtelierRibbonBar _ribbon;
    private readonly BufferedPanel _offlineBanner;
    private readonly BufferedPanel _workspaceHost;
    private readonly Label _lblFooterAction;
    private readonly Label _lblFooterClock;
    private readonly Label _lblFooterMeta;

    private readonly GmServerDashboardView _vServer;
    private GmAccountsView? _vAccounts;
    private GmMailSenderView? _vMail;
    private GmCatalogView? _vCatalog;
    private GmEventsView? _vEvents;
    private GmShopGachaView? _vShopGacha;

    private List<GmCatalogItem> _cachedCatalog = [];
    private Task? _catalogLoadTask;
    private readonly HashSet<string> _loadedTabs = new(StringComparer.OrdinalIgnoreCase);
    private string _activeTabKey = "server";
    private int _switchSeq;

    private bool _serverOnline;
    private bool _pollInFlight;
    private int _backupCount;
    private int _lastCatchAll;
    private int _lastOnlineCount;

    private int S(int px) => LogicalToDeviceUnits(px);

    public GmToolForm(GmHostContext host, Bitmap? puniMascot = null)
    {
        _host = host;
        _api = new GmApiClient(host.GetServerPort);
        _icons = new GmIconCache(host.AppRoot, _api);
        if (puniMascot is not null)
            _puniThumb = ThemeAssets.ScaleToPArgb(puniMascot, 34, 34);

        Text = "Atelier GM Console — AO Offline Server";
        AutoScaleMode = AutoScaleMode.None;
        Icon = AppIconHelper.GetAppIcon();
        BackColor = AtelierPalette.DeepIndigo;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 9.2f);
        KeyPreview = true;
        StartPosition = FormStartPosition.CenterScreen;

        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = new Size(Math.Min(S(1320), wa.Width - S(24)), Math.Min(S(820), wa.Height - S(24)));
        MinimumSize = new Size(Math.Min(S(1120), wa.Width - S(40)), Math.Min(S(700), wa.Height - S(40)));

        var root = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = AtelierPalette.DeepIndigo };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(52))); // Header Bar
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46))); // Top Horizontal Ribbon (6 Tabs)
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // Offline Banner
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));   // Active Workspace View
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(28))); // Footer JST Strip

        // 1. Header Bar (buttons remain Color.Transparent over the vertical header gradient)
        var header = new HeaderGradientPanel { Dock = DockStyle.Fill, Padding = new Padding(S(16), 0, S(16), 0) };
        var hLeft = new BufferedFlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Padding = new Padding(0, S(8), 0, 0), BackColor = Color.Transparent };
        if (_puniThumb is not null)
        {
            var picPuni = new PictureBox { Image = _puniThumb, Size = new Size(S(34), S(34)), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent, Margin = new Padding(0, 0, S(10), 0) };
            hLeft.Controls.Add(picPuni);
        }
        var lblTitle = new Label
        {
            Text = "Atelier GM Console",
            AutoSize = true,
            ForeColor = AtelierPalette.GoldLight,
            Font = new Font(AtelierPalette.SerifFamily, 14.5f, FontStyle.Bold),
            BackColor = Color.Transparent,
            Margin = new Padding(0, S(4), S(12), 0)
        };
        _badgeServer = new AtelierPillBadge { Text = "Checking server...", DotColor = AtelierPalette.Amber, Size = new Size(S(210), S(26)), ScalePx = S, BackColor = Color.FromArgb(24, 29, 46), Margin = new Padding(0, S(5), 0, 0) };
        hLeft.Controls.AddRange([lblTitle, _badgeServer]);

        var hRight = new BufferedFlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, S(9), 0, 0), BackColor = Color.Transparent };
        var btnRefresh = new AtelierButton { Text = "Refresh (F5)", Style = AtelierButtonStyle.Glass, VectorIcon = AtelierButtonIcon.Refresh, Size = new Size(S(116), S(32)), CornerRadius = 16, Margin = new Padding(S(8), 0, 0, 0), Font = new Font(AtelierPalette.UiFamily, 8.4f, FontStyle.Bold) };
        var btnJump = new AtelierButton { Text = "Quick Jump  Ctrl+K", Style = AtelierButtonStyle.Glass, Size = new Size(S(142), S(32)), CornerRadius = 16, Margin = new Padding(S(8), 0, 0, 0), Font = new Font(AtelierPalette.UiFamily, 8.4f, FontStyle.Bold) };
        _btnServerAction = new AtelierButton { Text = "Start Server", Style = AtelierButtonStyle.Emerald, VectorIcon = AtelierButtonIcon.Play, Size = new Size(S(124), S(32)), CornerRadius = 16, Margin = new Padding(0), Font = new Font(AtelierPalette.UiFamily, 8.4f, FontStyle.Bold) };
        btnRefresh.Click += async (_, _) => await RefreshAllAsync();
        btnJump.Click += (_, _) => OpenQuickJump();
        _btnServerAction.Click += async (_, _) => await HandleServerActionAsync();
        hRight.Controls.AddRange([btnRefresh, btnJump, _btnServerAction]);

        header.Controls.Add(hRight);
        header.Controls.Add(hLeft);

        // 2. Top Horizontal Atelier Command Ribbon (6 Tabs)
        _ribbon = new AtelierRibbonBar { Dock = DockStyle.Fill, ScalePx = S };
        _ribbon.SetTabs([
            new GmRibbonTab("server", "Server", GmRibbonIcon.Server),
            new GmRibbonTab("accounts", "Accounts", GmRibbonIcon.Accounts),
            new GmRibbonTab("mail", "Mail & Gifts", GmRibbonIcon.Mail),
            new GmRibbonTab("catalog", "Encyclopedia", GmRibbonIcon.Encyclopedia),
            new GmRibbonTab("events", "Events", GmRibbonIcon.Events),
            new GmRibbonTab("shopgacha", "Shop & Gacha", GmRibbonIcon.ShopGacha)
        ]);
        _ribbon.TabSelected += async key => await SwitchTabAsync(key);

        // 3. Offline Banner (hidden when server responds)
        var offBg = Color.FromArgb(92, 30, 38);
        _offlineBanner = new BufferedPanel { Dock = DockStyle.Top, Height = S(38), BackColor = offBg, Visible = false, Padding = new Padding(S(16), S(5), S(16), S(5)) };
        var offLbl = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.GoldLight, Font = new Font(AtelierPalette.UiFamily, 8.7f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Text = "AOOfflineServer is offline — Start the server from Launcher to inspect accounts or send mail. Local gm_icons.zip remains ready.", BackColor = offBg };
        var btnOffStart = new AtelierButton { Text = "Start Server Now", Style = AtelierButtonStyle.GoldHero, Dock = DockStyle.Right, Width = S(142), CornerRadius = 14, Font = new Font(AtelierPalette.UiFamily, 8.3f, FontStyle.Bold), BackColor = offBg };
        btnOffStart.Click += async (_, _) => await HandleServerActionAsync();
        _offlineBanner.Controls.Add(offLbl);
        _offlineBanner.Controls.Add(btnOffStart);

        // 4. Lazy views host (Server view eager; 5 secondary tabs instantiated lazily on first visit)
        _workspaceHost = new BufferedPanel { Dock = DockStyle.Fill, BackColor = AtelierPalette.DeepIndigo };
        _vServer = new GmServerDashboardView(
            S,
            _api,
            _host,
            SetStatus,
            () => { _ = RefreshAllAsync(); },
            count =>
            {
                _backupCount = count;
                UpdateFooterMeta();
            });
        _vServer.Dock = DockStyle.Fill;
        _vServer.Visible = true;
        _workspaceHost.Controls.Add(_vServer);

        // 5. Footer JST Status Strip
        var footerBg = Color.FromArgb(14, 18, 28);
        var footer = new BufferedPanel { Dock = DockStyle.Fill, BackColor = footerBg, Padding = new Padding(S(16), 0, S(16), 0) };
        footer.Paint += (_, pe) =>
        {
            using var p = new Pen(Color.FromArgb(95, 216, 168, 90), 1f);
            pe.Graphics.DrawLine(p, 0, 0.5f, footer.Width, 0.5f);
        };
        _lblFooterAction = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.2f), TextAlign = ContentAlignment.MiddleLeft, Text = "Atelier GM Console ready.", BackColor = footerBg };
        _lblFooterMeta = new Label { Dock = DockStyle.Right, Width = S(260), ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.2f), TextAlign = ContentAlignment.MiddleRight, Text = "Online: 0  •  Backups: 0  •  Catch-All: 0", BackColor = footerBg };
        _lblFooterClock = new Label { Dock = DockStyle.Right, Width = S(178), ForeColor = AtelierPalette.GoldMid, Font = new Font(AtelierPalette.UiFamily, 8.2f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight, BackColor = footerBg };
        footer.Controls.Add(_lblFooterAction);
        footer.Controls.Add(_lblFooterMeta);
        footer.Controls.Add(_lblFooterClock);

        root.Controls.Add(header, 0, 0);
        root.Controls.Add(_ribbon, 0, 1);
        root.Controls.Add(_offlineBanner, 0, 2);
        root.Controls.Add(_workspaceHost, 0, 3);
        root.Controls.Add(footer, 0, 4);
        Controls.Add(root);

        KeyDown += async (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.K) { OpenQuickJump(); e.Handled = true; }
            else if (e.KeyCode == Keys.F5) { await RefreshAllAsync(); e.Handled = true; }
        };

        _pollTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        _pollTimer.Tick += async (_, _) =>
        {
            UpdateJstClock();
            if (!Visible || _pollInFlight) return;
            await PollOverviewAsync(refreshCurrentFeed: _activeTabKey == "server");
        };
        UpdateJstClock();
    }

    private GmAccountsView EnsureAccountsView() =>
        _vAccounts ??= new GmAccountsView(S, _api, _icons, _host, SetStatus, OpenMailForPlayer);

    private GmMailSenderView EnsureMailView() =>
        _vMail ??= new GmMailSenderView(S, _api, _icons, () => _cachedCatalog, SetStatus);

    private GmCatalogView EnsureCatalogView() =>
        _vCatalog ??= new GmCatalogView(S, _api, _icons, SetStatus, OnCatalogSendMail, OnCatalogAddShop, OnCatalogAddGacha);

    private GmEventsView EnsureEventsView() =>
        _vEvents ??= new GmEventsView(S, _api, _icons, SetStatus);

    private GmShopGachaView EnsureShopGachaView() =>
        _vShopGacha ??= new GmShopGachaView(S, _api, _icons, () => _cachedCatalog, SetStatus);

    private Control GetOrCreateView(string key) => key switch
    {
        "accounts" => EnsureAccountsView(),
        "mail" => EnsureMailView(),
        "catalog" => EnsureCatalogView(),
        "events" => EnsureEventsView(),
        "shopgacha" => EnsureShopGachaView(),
        _ => _vServer
    };

    private Task EnsureCatalogLoadedAsync(bool forceRefresh = false, CancellationToken ct = default)
    {
        if (!forceRefresh && _cachedCatalog.Count > 0)
            return Task.CompletedTask;

        if (_catalogLoadTask is { IsCompleted: false } existing)
            return existing;

        _catalogLoadTask = LoadCatalogCoreAsync(ct);
        return _catalogLoadTask;
    }

    private async Task LoadCatalogCoreAsync(CancellationToken ct)
    {
        try
        {
            var res = await _api.GetCatalogAsync("all", null, null, 10000, 0, ct);
            _cachedCatalog = res.Items ?? [];
            _vCatalog?.ApplyCatalog(_cachedCatalog);
            SetStatus($"Encyclopedia loaded {_cachedCatalog.Count:N0} MasterData entries.", false);
        }
        catch (GmApiException ex) { SetStatus(ex.Message, true); }
        catch (OperationCanceledException) { }
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _pollTimer.Start();
        _ = _icons.WarmZipAsync(_cts.Token);
        await RefreshAllAsync();
        if (_serverOnline)
            _ = EnsureCatalogLoadedAsync(false, _cts.Token);
    }

    public void NotifyHostStateChanged()
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke(async () =>
        {
            if (IsDisposed) return;
            await PollOverviewAsync(refreshCurrentFeed: _activeTabKey == "server");
        });
    }

    private void UpdateJstClock()
    {
        var jst = DateTime.UtcNow.AddHours(9);
        _lblFooterClock.Text = $"JST  {jst:yyyy-MM-dd HH:mm:ss}";
    }

    private void UpdateFooterMeta()
    {
        if (IsDisposed || !IsHandleCreated) return;
        void Apply()
        {
            _lblFooterMeta.Text = $"Online: {_lastOnlineCount}  •  Backups: {_backupCount}  •  Catch-All: {_lastCatchAll}";
            _lblFooterMeta.ForeColor = _lastCatchAll > 0 ? AtelierPalette.CrimsonBright : AtelierPalette.Mist;
        }
        if (InvokeRequired) BeginInvoke(Apply);
        else Apply();
    }

    private void SetStatus(string msg, bool isError)
    {
        if (IsDisposed || !IsHandleCreated) return;
        void Apply()
        {
            _lblFooterAction.Text = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            _lblFooterAction.ForeColor = isError ? AtelierPalette.CrimsonBright : AtelierPalette.EmeraldBright;
        }
        if (InvokeRequired) BeginInvoke(Apply);
        else Apply();
    }

    private async Task HandleServerActionAsync()
    {
        _btnServerAction.Enabled = false;
        try
        {
            if (_serverOnline)
            {
                SetStatus("Restarting AOOfflineServer...", false);
                await _host.RestartServerAsync();
            }
            else
            {
                SetStatus("Starting AOOfflineServer...", false);
                await _host.StartServerAsync();
            }
            await Task.Delay(350);
            await RefreshAllAsync();
        }
        finally
        {
            if (!IsDisposed) _btnServerAction.Enabled = true;
        }
    }

    private async Task PollOverviewAsync(bool refreshCurrentFeed)
    {
        _pollInFlight = true;
        try
        {
            var ov = await _api.GetOverviewAsync(_cts.Token);
            _serverOnline = true;
            _lastCatchAll = ov.CatchAllCount;
            _lastOnlineCount = ov.AccountsOnline;
            _offlineBanner.Visible = false;
            _badgeServer.Text = $"Connected  127.0.0.1:{_host.GetServerPort()}";
            _badgeServer.DotColor = AtelierPalette.EmeraldBright;
            _btnServerAction.Text = "Restart Srv";
            _btnServerAction.Style = AtelierButtonStyle.Amber;
            _btnServerAction.VectorIcon = AtelierButtonIcon.Refresh;

            _ribbon.SetBadge("accounts", ov.AccountsOnline > 0 ? ov.AccountsOnline.ToString() : null);
            _ribbon.SetBadge("events", ov.ActiveEventsCount > 0 ? ov.ActiveEventsCount.ToString() : null);
            _vServer.ApplyOverview(ov);
            UpdateFooterMeta();

            if (refreshCurrentFeed)
                await _vServer.RefreshAsync(_cts.Token);
        }
        catch (GmApiException)
        {
            _serverOnline = false;
            _offlineBanner.Visible = true;
            _badgeServer.Text = "Server Offline";
            _badgeServer.DotColor = AtelierPalette.CrimsonBright;
            _btnServerAction.Text = "Start Server";
            _btnServerAction.Style = AtelierButtonStyle.Emerald;
            _btnServerAction.VectorIcon = AtelierButtonIcon.Play;
            _vServer.SetOffline();
        }
        catch (OperationCanceledException) { }
        finally { _pollInFlight = false; }
    }

    private async Task RefreshAllAsync()
    {
        await PollOverviewAsync(refreshCurrentFeed: false);
        if (!_serverOnline) return;
        await SwitchTabAsync(_activeTabKey, forceRefresh: true);
    }

    private async Task SwitchTabAsync(string key, bool forceRefresh = false)
    {
        int seq = ++_switchSeq;
        _activeTabKey = key;

        Control target = GetOrCreateView(key);
        try
        {
            GmUiPerf.BeginRedrawSuspend(_workspaceHost);
            _workspaceHost.SuspendLayout();
            if (!_workspaceHost.Controls.Contains(target))
            {
                target.Visible = false;
                target.Dock = DockStyle.Fill;
                target.Bounds = _workspaceHost.ClientRectangle;
                _workspaceHost.Controls.Add(target);
            }
            foreach (Control ctrl in _workspaceHost.Controls)
                ctrl.Visible = ReferenceEquals(ctrl, target);
            target.PerformLayout();
        }
        finally
        {
            _workspaceHost.ResumeLayout(true);
            GmUiPerf.EndRedrawResume(_workspaceHost);
        }

        if (!_serverOnline) return;
        bool needLoad = forceRefresh || !_loadedTabs.Contains(key);
        switch (key)
        {
            case "server":
                if (needLoad) await _vServer.RefreshAsync(_cts.Token);
                break;
            case "accounts":
                if (needLoad) await EnsureAccountsView().RefreshAsync(null, _cts.Token);
                break;
            case "mail":
                if (needLoad)
                    await Task.WhenAll(EnsureCatalogLoadedAsync(forceRefresh, _cts.Token), EnsureMailView().RefreshAsync(_cts.Token));
                break;
            case "catalog":
                if (forceRefresh || _cachedCatalog.Count == 0)
                    await EnsureCatalogLoadedAsync(forceRefresh, _cts.Token);
                EnsureCatalogView().ApplyCatalog(_cachedCatalog);
                break;
            case "events":
                if (needLoad) await EnsureEventsView().RefreshAsync(_cts.Token);
                break;
            case "shopgacha":
                if (needLoad)
                    await Task.WhenAll(EnsureCatalogLoadedAsync(forceRefresh, _cts.Token), EnsureShopGachaView().RefreshAsync(_cts.Token));
                break;
        }
        if (seq == _switchSeq && _serverOnline)
            _loadedTabs.Add(key);
    }

    private async void OpenMailForPlayer(long playerId, string name)
    {
        _ribbon.SelectTabByKey("mail");
        await SwitchTabAsync("mail");
        EnsureMailView().PreselectRecipient(playerId);
        SetStatus($"Opened Mail composer targeting #{playerId} {name}.", false);
    }

    private async void OnCatalogSendMail(GmCatalogItem item)
    {
        _ribbon.SelectTabByKey("mail");
        await SwitchTabAsync("mail");
        EnsureMailView().AddDraftAttachment(item);
    }

    private async void OnCatalogAddShop(GmCatalogItem item)
    {
        _ribbon.SelectTabByKey("shopgacha");
        await SwitchTabAsync("shopgacha");
        EnsureShopGachaView().PrefillShopFromCatalog(item);
    }

    private async void OnCatalogAddGacha(GmCatalogItem item)
    {
        _ribbon.SelectTabByKey("shopgacha");
        await SwitchTabAsync("shopgacha");
        EnsureShopGachaView().AddPoolEntryFromCatalog(item);
    }

    private List<GmQuickJumpEntry> BuildQuickJumpEntries()
    {
        var entries = new List<GmQuickJumpEntry>
        {
            new("Tab", "Server Dashboard", "Overview, live requests & CSV backups", "server"),
            new("Tab", "Accounts", "Read-only inspector & management", "accounts"),
            new("Tab", "Mail & Gifts", "Present Box sender & history", "mail"),
            new("Tab", "Encyclopedia", "Bilingual items, wealth, charas & traits", "catalog"),
            new("Tab", "Events", "89 events & 19 Advent seasons", "events"),
            new("Tab", "Shop & Gacha", "12-tab Shop & Gacha Studio", "shopgacha")
        };
        if (_vAccounts is not null)
        {
            foreach (var a in _vAccounts.GetCachedAccounts())
                entries.Add(new("Account", $"#{a.Id} {(string.IsNullOrWhiteSpace(a.Name) ? a.Label : a.Name)}", $"{a.Presence} • Alc Lv.{a.AlchemyLv}", "accounts", TargetPlayerId: a.Id));
        }
        if (_vEvents is not null)
        {
            foreach (var ev in _vEvents.CachedEvents)
                entries.Add(new("Event", $"EV-{ev.EventId} {ev.NameEn}", $"{ev.Kind} • {(ev.ActiveNow ? "Active" : "Inactive")}", "events", TargetId: ev.EventId));
        }
        if (_vShopGacha is not null)
        {
            foreach (var sh in _vShopGacha.CachedShopItems.Take(200))
                entries.Add(new("Shop", $"ShopDF {sh.ShopDf} {sh.ResolvedNameEn}", $"Tab {sh.CategNo} • {sh.PriceAmount}", "shop", TargetId: sh.ShopDf));
            foreach (var b in _vShopGacha.CachedBanners)
                entries.Add(new("Gacha", $"GachaDF {b.GachaDf} {b.Name}", b.Enabled ? "Enabled" : "Disabled", "gacha", TargetId: b.GachaDf));
        }
        foreach (var c in _cachedCatalog.Take(600))
            entries.Add(new("Catalog", $"{c.Df} {c.NameEn}", $"{c.Kind.ToUpperInvariant()} • {c.NameJp}", "catalog", TargetId: c.Df));
        return entries;
    }

    private async void OpenQuickJump()
    {
        var entries = BuildQuickJumpEntries();
        using var dlg = new AtelierQuickJumpDialog(S, entries);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.SelectedEntry is null) return;
        var sel = dlg.SelectedEntry;
        switch (sel.TargetTab)
        {
            case "accounts":
                _ribbon.SelectTabByKey("accounts");
                await SwitchTabAsync("accounts");
                if (sel.TargetPlayerId.HasValue) await EnsureAccountsView().SelectAccountAsync(sel.TargetPlayerId.Value);
                break;
            case "events":
                _ribbon.SelectTabByKey("events");
                await SwitchTabAsync("events");
                if (sel.TargetId.HasValue) EnsureEventsView().FocusEvent(sel.TargetId.Value);
                break;
            case "shop":
                _ribbon.SelectTabByKey("shopgacha");
                await SwitchTabAsync("shopgacha");
                if (sel.TargetId.HasValue) EnsureShopGachaView().FocusShopDf(sel.TargetId.Value);
                break;
            case "gacha":
                _ribbon.SelectTabByKey("shopgacha");
                await SwitchTabAsync("shopgacha");
                if (sel.TargetId.HasValue) EnsureShopGachaView().FocusGachaDf(sel.TargetId.Value);
                break;
            case "catalog":
                _ribbon.SelectTabByKey("catalog");
                await SwitchTabAsync("catalog");
                if (sel.TargetId.HasValue) EnsureCatalogView().FocusEntry(sel.TargetId.Value);
                break;
            default:
                _ribbon.SelectTabByKey(sel.TargetTab);
                await SwitchTabAsync(sel.TargetTab);
                break;
        }
    }

    /// <summary>Automated screenshot capture across all 6 GM views + Dialogs + Bug #2 filter click proofs.</summary>
    public async Task CaptureAllViewsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        void FlushPaint()
        {
            PerformLayout();
            Invalidate(true);
            Update();
        }
        void SaveShot(string name)
        {
            FlushPaint();
            using var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(PointToScreen(Point.Empty), Point.Empty, ClientSize);
            bmp.Save(Path.Combine(outDir, name), ImageFormat.Png);
        }

        TopMost = true;
        Activate();
        BringToFront();

        await _icons.WarmZipAsync(_cts.Token);
        await PollOverviewAsync(refreshCurrentFeed: false);
        await SwitchTabAsync("server", forceRefresh: true);
        FlushPaint();
        await _icons.WaitForPendingIconsAsync(2000);
        await Task.Delay(120);
        SaveShot("gm_01_server.png");

        _ribbon.SelectTabByKey("accounts");
        await SwitchTabAsync("accounts", forceRefresh: true);
        FlushPaint();
        await _icons.WaitForPendingIconsAsync(2000);
        await Task.Delay(120);
        SaveShot("gm_02_accounts.png");

        _ribbon.SelectTabByKey("mail");
        await SwitchTabAsync("mail", forceRefresh: true);
        FlushPaint();
        await _icons.WaitForPendingIconsAsync(2000);
        await Task.Delay(120);
        SaveShot("gm_03_mail.png");

        _ribbon.SelectTabByKey("catalog");
        await SwitchTabAsync("catalog", forceRefresh: true);
        FlushPaint();
        await _icons.WaitForPendingIconsAsync(2000);
        await Task.Delay(120);
        SaveShot("gm_04_encyclopedia.png");

        // Bug #2 deterministic click-without-hover proof on Catalog filter chips
        var catView = EnsureCatalogView();
        foreach (var chip in new[] { 0, 2, 3, 1 })
        {
            catView.TestClickKindChip(chip);
            await Task.Delay(60);
        }
        FlushPaint();
        await _icons.WaitForPendingIconsAsync(2000);
        await Task.Delay(120);
        SaveShot("gm_10_catalog_filter_click.png");

        _ribbon.SelectTabByKey("events");
        await SwitchTabAsync("events", forceRefresh: true);
        FlushPaint();
        await _icons.WaitForPendingIconsAsync(2000);
        await Task.Delay(120);
        SaveShot("gm_05_events.png");

        _ribbon.SelectTabByKey("shopgacha");
        await SwitchTabAsync("shopgacha", forceRefresh: true);
        var sgView = EnsureShopGachaView();
        sgView.SelectSubTab(0);
        FlushPaint();
        await _icons.WaitForPendingIconsAsync(2000);
        await Task.Delay(120);
        SaveShot("gm_06_shop.png");

        sgView.SelectSubTab(1);
        FlushPaint();
        await _icons.WaitForPendingIconsAsync(2000);
        await Task.Delay(120);
        SaveShot("gm_07_gacha.png");

        // Bug #2 deterministic click-without-hover proof on Accounts Inventory bucket chips
        _ribbon.SelectTabByKey("accounts");
        await SwitchTabAsync("accounts", forceRefresh: false);
        var accView = EnsureAccountsView();
        accView.SelectSubTab(2);
        await Task.Delay(80);
        foreach (var bkt in new[] { 1, 2, 0 })
        {
            accView.TestClickInventoryBucket(bkt);
            await Task.Delay(60);
        }
        FlushPaint();
        await _icons.WaitForPendingIconsAsync(2000);
        await Task.Delay(120);
        SaveShot("gm_11_accounts_inv_filter_click.png");

        // Capture AtelierItemPickerDialog cleanly via modal Shown timer
        using (var picker = new AtelierItemPickerDialog(S, _icons, _cachedCatalog, "item", true, "Pick Item / Wealth / Character / Trait"))
        {
            picker.TopMost = true;
            picker.StartPosition = FormStartPosition.CenterScreen;
            using var t = new System.Windows.Forms.Timer { Interval = 450 };
            picker.Shown += (_, _) => t.Start();
            t.Tick += (_, _) =>
            {
                t.Stop();
                picker.PerformLayout();
                picker.Invalidate(true);
                picker.Update();
                using var bmp = new Bitmap(picker.Width, picker.Height);
                using (var g = Graphics.FromImage(bmp))
                    g.CopyFromScreen(picker.Location, Point.Empty, picker.Size);
                bmp.Save(Path.Combine(outDir, "gm_08_picker_dialog.png"), ImageFormat.Png);
                picker.DialogResult = DialogResult.Cancel;
            };
            picker.ShowDialog(this);
        }

        // Capture AtelierQuickJumpDialog (Ctrl+K)
        var qjEntries = BuildQuickJumpEntries();
        using (var qj = new AtelierQuickJumpDialog(S, qjEntries))
        {
            qj.TopMost = true;
            qj.StartPosition = FormStartPosition.CenterScreen;
            using var t = new System.Windows.Forms.Timer { Interval = 400 };
            qj.Shown += (_, _) => t.Start();
            t.Tick += (_, _) =>
            {
                t.Stop();
                qj.PerformLayout();
                qj.Invalidate(true);
                qj.Update();
                using var bmp = new Bitmap(qj.Width, qj.Height);
                using (var g = Graphics.FromImage(bmp))
                    g.CopyFromScreen(qj.Location, Point.Empty, qj.Size);
                bmp.Save(Path.Combine(outDir, "gm_09_quickjump.png"), ImageFormat.Png);
                qj.DialogResult = DialogResult.Cancel;
            };
            qj.ShowDialog(this);
        }
        TopMost = false;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _pollTimer.Stop();
        _cts.Cancel();
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _pollTimer.Dispose();
        _icons.Dispose();
        _api.Dispose();
        _puniThumb?.Dispose();
        _cts.Dispose();
        base.OnFormClosed(e);
    }

    private sealed class HeaderGradientPanel : Panel
    {
        public HeaderGradientPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using var br = AtelierPalette.CreateVerticalGradient(ClientRectangle, Color.FromArgb(26, 32, 50), Color.FromArgb(20, 24, 38));
            e.Graphics.FillRectangle(br, ClientRectangle);
        }
    }
}
