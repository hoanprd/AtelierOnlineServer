using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.GmTool.Controls;
using AOOfflineServer.Launcher.GmTool.Views;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool;

/// <summary>
/// Integrated modeless Atelier GM Console (D1=A1, D2=I1, D3=P1, D4=L1).
/// Original visual architecture: Top Horizontal Atelier Command Ribbon (6 tabs)
/// + Split Master-Detail Workbench + Footer JST Status Strip. Zero Resleriana left sidebar!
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
    private readonly Panel _offlineBanner;
    private readonly Panel _workspaceHost;
    private readonly Label _lblFooterAction;
    private readonly Label _lblFooterClock;
    private readonly Label _lblFooterMeta;

    private readonly GmServerDashboardView _vServer;
    private readonly GmAccountsView _vAccounts;
    private readonly GmMailSenderView _vMail;
    private readonly GmCatalogView _vCatalog;
    private readonly GmEventsView _vEvents;
    private readonly GmShopGachaView _vShopGacha;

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

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = AtelierPalette.DeepIndigo };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(52))); // Header Bar
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46))); // Top Horizontal Ribbon (6 Tabs)
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // Offline Banner
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));   // Active Workspace View
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(28))); // Footer JST Strip

        // 1. Header Bar
        var header = new HeaderGradientPanel { Dock = DockStyle.Fill, Padding = new Padding(S(16), 0, S(16), 0) };
        var hLeft = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Padding = new Padding(0, S(8), 0, 0), BackColor = Color.Transparent };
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

        var hRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, S(9), 0, 0), BackColor = Color.Transparent };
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
        _offlineBanner = new Panel { Dock = DockStyle.Top, Height = S(38), BackColor = Color.FromArgb(92, 30, 38), Visible = false, Padding = new Padding(S(16), S(5), S(16), S(5)) };
        var offLbl = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.GoldLight, Font = new Font(AtelierPalette.UiFamily, 8.7f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Text = "AOOfflineServer is offline — Start the server from Launcher to inspect accounts or send mail. Local gm_icons.zip remains ready." };
        var btnOffStart = new AtelierButton { Text = "Start Server Now", Style = AtelierButtonStyle.GoldHero, Dock = DockStyle.Right, Width = S(142), CornerRadius = 14, Font = new Font(AtelierPalette.UiFamily, 8.3f, FontStyle.Bold) };
        btnOffStart.Click += async (_, _) => await HandleServerActionAsync();
        _offlineBanner.Controls.Add(offLbl);
        _offlineBanner.Controls.Add(btnOffStart);

        // 4. Views host
        _workspaceHost = new Panel { Dock = DockStyle.Fill, BackColor = AtelierPalette.DeepIndigo };
        _vServer = new GmServerDashboardView(S, _api, _host, SetStatus, () => { _ = RefreshAllAsync(); });
        _vAccounts = new GmAccountsView(S, _api, _icons, _host, SetStatus, OpenMailForPlayer);
        _vMail = new GmMailSenderView(S, _api, _icons, () => _vCatalog?.CachedCatalog ?? [], SetStatus);
        _vCatalog = new GmCatalogView(S, _api, _icons, SetStatus, OnCatalogSendMail, OnCatalogAddShop, OnCatalogAddGacha);
        _vEvents = new GmEventsView(S, _api, _icons, SetStatus);
        _vShopGacha = new GmShopGachaView(S, _api, _icons, () => _vCatalog?.CachedCatalog ?? [], SetStatus);

        foreach (var v in new Control[] { _vServer, _vAccounts, _vMail, _vCatalog, _vEvents, _vShopGacha })
        {
            v.Visible = false;
            _workspaceHost.Controls.Add(v);
        }
        _vServer.Visible = true;

        // 5. Footer JST Status Strip
        var footer = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(14, 18, 28), Padding = new Padding(S(16), 0, S(16), 0) };
        footer.Paint += (_, pe) =>
        {
            using var p = new Pen(Color.FromArgb(95, 216, 168, 90), 1f);
            pe.Graphics.DrawLine(p, 0, 0.5f, footer.Width, 0.5f);
        };
        _lblFooterAction = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.2f), TextAlign = ContentAlignment.MiddleLeft, Text = "Atelier GM Console ready." };
        _lblFooterMeta = new Label { Dock = DockStyle.Right, Width = S(260), ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.2f), TextAlign = ContentAlignment.MiddleRight, Text = "Online: 0  •  Catch-All: 0" };
        _lblFooterClock = new Label { Dock = DockStyle.Right, Width = S(178), ForeColor = AtelierPalette.GoldMid, Font = new Font(AtelierPalette.UiFamily, 8.2f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };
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
            await PollOverviewAsync(refreshCurrentFeed: _ribbon.SelectedKey == "server");
        };
        UpdateJstClock();
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _pollTimer.Start();
        await RefreshAllAsync();
    }

    public void NotifyHostStateChanged()
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke(async () =>
        {
            if (IsDisposed) return;
            await PollOverviewAsync(refreshCurrentFeed: _ribbon.SelectedKey == "server");
        });
    }

    private void UpdateJstClock()
    {
        var jst = DateTime.UtcNow.AddHours(9);
        _lblFooterClock.Text = $"JST  {jst:yyyy-MM-dd HH:mm:ss}";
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
            _lblFooterMeta.Text = $"Online: {_lastOnlineCount}  •  Backups: {_backupCount}  •  Catch-All: {_lastCatchAll}";
            _lblFooterMeta.ForeColor = _lastCatchAll > 0 ? AtelierPalette.CrimsonBright : AtelierPalette.Mist;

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
        await PollOverviewAsync(refreshCurrentFeed: true);
        if (!_serverOnline) return;
        await SwitchTabAsync(_ribbon.SelectedKey);
        try
        {
            var bkps = await _api.GetBackupsAsync(null, _cts.Token);
            _backupCount = bkps.Backups?.Count ?? 0;
            _lblFooterMeta.Text = $"Online: {_lastOnlineCount}  •  Backups: {_backupCount}  •  Catch-All: {_lastCatchAll}";
        }
        catch { /* non-fatal */ }
    }

    private async Task SwitchTabAsync(string key)
    {
        _vServer.Visible = key == "server";
        _vAccounts.Visible = key == "accounts";
        _vMail.Visible = key == "mail";
        _vCatalog.Visible = key == "catalog";
        _vEvents.Visible = key == "events";
        _vShopGacha.Visible = key == "shopgacha";

        if (!_serverOnline) return;
        switch (key)
        {
            case "server": await _vServer.RefreshAsync(_cts.Token); break;
            case "accounts": await _vAccounts.RefreshAsync(null, _cts.Token); break;
            case "mail":
                if (_vCatalog.CachedCatalog.Count == 0) await _vCatalog.RefreshAsync(_cts.Token);
                await _vMail.RefreshAsync(_cts.Token);
                break;
            case "catalog": await _vCatalog.RefreshAsync(_cts.Token); break;
            case "events": await _vEvents.RefreshAsync(_cts.Token); break;
            case "shopgacha":
                if (_vCatalog.CachedCatalog.Count == 0) await _vCatalog.RefreshAsync(_cts.Token);
                await _vShopGacha.RefreshAsync(_cts.Token);
                break;
        }
    }

    private async void OpenMailForPlayer(long playerId, string name)
    {
        _ribbon.SelectTabByKey("mail");
        await SwitchTabAsync("mail");
        _vMail.PreselectRecipient(playerId);
        SetStatus($"Opened Mail composer targeting #{playerId} {name}.", false);
    }

    private async void OnCatalogSendMail(GmCatalogItem item)
    {
        _ribbon.SelectTabByKey("mail");
        await SwitchTabAsync("mail");
        _vMail.AddDraftAttachment(item);
    }

    private async void OnCatalogAddShop(GmCatalogItem item)
    {
        _ribbon.SelectTabByKey("shopgacha");
        await SwitchTabAsync("shopgacha");
        _vShopGacha.PrefillShopFromCatalog(item);
    }

    private async void OnCatalogAddGacha(GmCatalogItem item)
    {
        _ribbon.SelectTabByKey("shopgacha");
        await SwitchTabAsync("shopgacha");
        _vShopGacha.AddPoolEntryFromCatalog(item);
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
        foreach (var a in _vAccounts.GetCachedAccounts())
            entries.Add(new("Account", $"#{a.Id} {(string.IsNullOrWhiteSpace(a.Name) ? a.Label : a.Name)}", $"{a.Presence} • Alc Lv.{a.AlchemyLv}", "accounts", TargetPlayerId: a.Id));
        foreach (var ev in _vEvents.CachedEvents)
            entries.Add(new("Event", $"EV-{ev.EventId} {ev.NameEn}", $"{ev.Kind} • {(ev.ActiveNow ? "Active" : "Inactive")}", "events", TargetId: ev.EventId));
        foreach (var sh in _vShopGacha.CachedShopItems.Take(200))
            entries.Add(new("Shop", $"ShopDF {sh.ShopDf} {sh.ResolvedNameEn}", $"Tab {sh.CategNo} • {sh.PriceAmount}", "shop", TargetId: sh.ShopDf));
        foreach (var b in _vShopGacha.CachedBanners)
            entries.Add(new("Gacha", $"GachaDF {b.GachaDf} {b.Name}", b.Enabled ? "Enabled" : "Disabled", "gacha", TargetId: b.GachaDf));
        foreach (var c in _vCatalog.CachedCatalog.Take(600))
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
                if (sel.TargetPlayerId.HasValue) await _vAccounts.SelectAccountAsync(sel.TargetPlayerId.Value);
                break;
            case "events":
                _ribbon.SelectTabByKey("events");
                await SwitchTabAsync("events");
                if (sel.TargetId.HasValue) _vEvents.FocusEvent(sel.TargetId.Value);
                break;
            case "shop":
                _ribbon.SelectTabByKey("shopgacha");
                await SwitchTabAsync("shopgacha");
                if (sel.TargetId.HasValue) _vShopGacha.FocusShopDf(sel.TargetId.Value);
                break;
            case "gacha":
                _ribbon.SelectTabByKey("shopgacha");
                await SwitchTabAsync("shopgacha");
                if (sel.TargetId.HasValue) _vShopGacha.FocusGachaDf(sel.TargetId.Value);
                break;
            case "catalog":
                _ribbon.SelectTabByKey("catalog");
                await SwitchTabAsync("catalog");
                if (sel.TargetId.HasValue) _vCatalog.FocusEntry(sel.TargetId.Value);
                break;
            default:
                _ribbon.SelectTabByKey(sel.TargetTab);
                await SwitchTabAsync(sel.TargetTab);
                break;
        }
    }

    /// <summary>Automated screenshot capture across all 6 GM views + Picker & QuickJump dialogs for visual QA.</summary>
    public async Task CaptureAllViewsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        void SaveShot(string name)
        {
            PerformLayout();
            Invalidate(true);
            Update();
            using var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(PointToScreen(Point.Empty), Point.Empty, ClientSize);
            bmp.Save(Path.Combine(outDir, name), ImageFormat.Png);
        }

        TopMost = true;
        Activate();
        BringToFront();

        await PollOverviewAsync(refreshCurrentFeed: true);
        await Task.Delay(350);
        SaveShot("gm_01_server.png");

        _ribbon.SelectTabByKey("accounts");
        await SwitchTabAsync("accounts");
        await Task.Delay(300);
        SaveShot("gm_02_accounts.png");

        _ribbon.SelectTabByKey("mail");
        await SwitchTabAsync("mail");
        await Task.Delay(300);
        SaveShot("gm_03_mail.png");

        _ribbon.SelectTabByKey("catalog");
        await SwitchTabAsync("catalog");
        await Task.Delay(350);
        SaveShot("gm_04_encyclopedia.png");

        _ribbon.SelectTabByKey("events");
        await SwitchTabAsync("events");
        await Task.Delay(350);
        SaveShot("gm_05_events.png");

        _ribbon.SelectTabByKey("shopgacha");
        await SwitchTabAsync("shopgacha");
        _vShopGacha.SelectSubTab(0);
        await Task.Delay(350);
        SaveShot("gm_06_shop.png");

        _vShopGacha.SelectSubTab(1);
        await Task.Delay(350);
        SaveShot("gm_07_gacha.png");

        // Capture AtelierItemPickerDialog cleanly via modal Shown timer
        using (var picker = new AtelierItemPickerDialog(S, _icons, _vCatalog.CachedCatalog, "item", true, "Pick Item / Wealth / Character / Trait"))
        {
            picker.TopMost = true;
            picker.StartPosition = FormStartPosition.CenterScreen;
            using var t = new System.Windows.Forms.Timer { Interval = 400 };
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
