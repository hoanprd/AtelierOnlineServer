using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.GmTool.Controls;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool.Views;

/// <summary>
/// Event Schedule (89 events) & Advent Season (19 seasons) studio with 512x128 banner preview.
/// Supports both transient runtime toggles and atomic CSV save + hot-reload.
/// </summary>
public sealed class GmEventsView : UserControl
{
    private readonly Func<int, int> _scalePx;
    private readonly GmApiClient _api;
    private readonly GmIconCache _icons;
    private readonly Action<string, bool> _setStatus;

    private readonly AtelierDropdown _cmbAdvent;
    private readonly AtelierCheckBox _chkPersist;
    private readonly AtelierDropdown _cmbKindFilter;
    private readonly AtelierTextBox _txtSearch;
    private readonly GmDebounce _searchDebounce;
    private readonly AtelierDataGridView _grid;

    private readonly Label _lblEvHeader;
    private readonly AtelierPillBadge _badgeEvState;
    private readonly PictureBox _picBanner;
    private readonly AtelierCheckBox _chkEnabled;
    private readonly AtelierTextBox _txtStartJst;
    private readonly AtelierTextBox _txtEndJst;
    private readonly AtelierNumericBox _numPriority;
    private readonly AtelierCheckBox _chkHomeBanner;
    private readonly AtelierCheckBox _chkGateBanner;
    private readonly AtelierDropdown _cmbBannerFile;
    private readonly Label _lblEvMeta;

    private List<GmEventEntry> _allEvents = [];
    private List<GmEventEntry> _filtered = [];
    private List<GmAdventSeasonEntry> _adventSeasons = [];
    private List<string> _bannerFiles = [];
    private int _selectedEventId;
    private string? _unboundBannerFile;
    private bool _bindingEvent;

    private int S(int px) => _scalePx(px);

    public IReadOnlyList<GmEventEntry> CachedEvents => _allEvents;

    public GmEventsView(Func<int, int> scalePx, GmApiClient api, GmIconCache icons, Action<string, bool> setStatus)
    {
        _scalePx = scalePx;
        _api = api;
        _icons = icons;
        _setStatus = setStatus;

        BackColor = AtelierPalette.DeepIndigo;
        Dock = DockStyle.Fill;

        var root = new BufferedTableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(S(16), S(12), S(16), S(12)),
            ColumnCount = 1,
            RowCount = 2,
            BackColor = AtelierPalette.DeepIndigo
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(54)));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Top Advent & Override Bar
        var topCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Margin = new Padding(0, 0, 0, S(8)) };
        topCard.UpdatePadding();
        var topFlow = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = AtelierPalette.CardIndigo };
        topFlow.Controls.Add(new Label { Text = "Active Advent Season:", AutoSize = true, ForeColor = AtelierPalette.GoldLight, Font = new Font(AtelierPalette.UiFamily, 8.8f, FontStyle.Bold), Margin = new Padding(0, S(7), S(8), 0) });
        _cmbAdvent = new AtelierDropdown { Size = new Size(S(280), S(30)), ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, S(1), S(8), 0) };
        _cmbAdvent.Items.Add("0 — Off (No Advent Active)");
        _cmbAdvent.SelectedIndex = 0;
        var btnAdvent = new AtelierButton { Text = "Apply Advent", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(116), S(30)), CornerRadius = 15, Margin = new Padding(0, S(1), S(10), 0), Font = new Font(AtelierPalette.UiFamily, 8.4f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
        btnAdvent.Click += async (_, _) => await ApplyAdventAsync();
        var btnResetOv = new AtelierButton { Text = "Reset Overrides", Style = AtelierButtonStyle.Amber, Size = new Size(S(130), S(30)), CornerRadius = 15, Margin = new Padding(0, S(1), S(16), 0), Font = new Font(AtelierPalette.UiFamily, 8.4f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
        btnResetOv.Click += async (_, _) => await ResetOverridesAsync();
        _chkPersist = new AtelierCheckBox { Text = "Persist changes to CSV (with backup)", Checked = true, Size = new Size(S(250), S(28)), ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, S(2), 0, 0) };
        topFlow.Controls.AddRange([_cmbAdvent, btnAdvent, btnResetOv, _chkPersist]);
        topCard.Controls.Add(topFlow);

        // Split: Event list (left) + Detail & banner preview (right)
        var split = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = S(10), FixedPanel = FixedPanel.Panel2, BackColor = AtelierPalette.DeepIndigo };

        var leftCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Event Schedule (89 Events)" };
        leftCard.UpdatePadding();
        var leftLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.CardIndigo };
        leftLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));
        leftLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        var filterRow = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AtelierPalette.CardIndigo, Margin = Padding.Empty };
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(156)));
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        filterRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _cmbKindFilter = new AtelierDropdown { Dock = DockStyle.Fill, ScalePx = _scalePx, Margin = new Padding(0, 0, S(6), S(4)), BackColor = AtelierPalette.CardIndigo };
        _cmbKindFilter.Items.AddRange(["All Events", "Active Now", "Permanent", "Featured", "Seasonal", "Collab", "Rerun", "Advent", "MirrorStory"]);
        _cmbKindFilter.SelectedIndex = 0;
        _cmbKindFilter.SelectedIndexChanged += (_, _) => { _searchDebounce?.Cancel(); ApplyFilter(); };
        _txtSearch = new AtelierTextBox { Dock = DockStyle.Fill, ScalePx = _scalePx, PlaceholderText = "Search EventID, EN or JP name...", Margin = new Padding(0, 0, 0, S(4)), BackColor = AtelierPalette.CardIndigo };
        _searchDebounce = GmUiPerf.AttachDebounce(this, ApplyFilter, 150);
        _txtSearch.TextChanged += (_, _) => _searchDebounce.Trigger();
        filterRow.Controls.Add(_cmbKindFilter, 0, 0);
        filterRow.Controls.Add(_txtSearch, 1, 0);

        _grid = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(32) } };
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "EV", Width = S(52) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kind", Width = S(86) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "State", Width = S(78) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Name (EN / JP)", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Prio", Width = S(48) });
        _grid.CellValueNeeded += OnCellValueNeeded;
        _grid.CellFormatting += OnCellFormatting;
        _grid.SelectionChanged += (_, _) => BindSelectedEvent();
        leftLay.Controls.Add(filterRow, 0, 0);
        leftLay.Controls.Add(_grid, 0, 1);
        leftCard.Controls.Add(leftLay);
        split.Panel1.Controls.Add(leftCard);

        // RIGHT: Banner Preview & Editor
        var rightCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Event Inspector & Editor" };
        rightCard.UpdatePadding();
        var rLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, BackColor = AtelierPalette.CardIndigo };
        rLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44)));  // Header
        rLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(116))); // 512x128 Banner preview
        rLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));    // Form fields
        rLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(48)));  // Meta
        rLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44)));  // Buttons

        var hRow = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AtelierPalette.CardIndigo, Margin = Padding.Empty };
        hRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        hRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        hRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _lblEvHeader = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.GoldLight, Font = new Font(AtelierPalette.SerifFamily, 10.2f, FontStyle.Bold), Text = "Select an event", TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false, Margin = new Padding(0, 0, S(8), 0) };
        _badgeEvState = new AtelierPillBadge { Text = "Inactive", DotColor = AtelierPalette.Mist, Size = new Size(S(92), S(24)), ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, S(10), 0, 0) };
        hRow.Controls.Add(_lblEvHeader, 0, 0);
        hRow.Controls.Add(_badgeEvState, 1, 0);

        _picBanner = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(14, 18, 28), Margin = new Padding(0, S(4), 0, S(8)) };

        var form = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6, BackColor = AtelierPalette.CardIndigo };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(118)));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 6; i++) form.RowStyles.Add(new RowStyle(SizeType.Absolute, S(36)));

        _chkEnabled = new AtelierCheckBox { Text = "Enabled", Dock = DockStyle.Fill, ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo };
        _txtStartJst = new AtelierTextBox { Dock = DockStyle.Fill, ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, S(2), 0, S(4)) };
        _txtEndJst = new AtelierTextBox { Dock = DockStyle.Fill, ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, S(2), 0, S(4)) };
        _numPriority = new AtelierNumericBox { Dock = DockStyle.Left, Width = S(132), ScalePx = _scalePx, Minimum = -999, Maximum = 9999, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, S(2), 0, S(4)) };
        var bnrFlags = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = AtelierPalette.CardIndigo };
        _chkHomeBanner = new AtelierCheckBox { Text = "Home Banner", Size = new Size(S(120), S(28)), ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo };
        _chkGateBanner = new AtelierCheckBox { Text = "Gate/Map Banner", Size = new Size(S(142), S(28)), ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo };
        bnrFlags.Controls.AddRange([_chkHomeBanner, _chkGateBanner]);
        _cmbBannerFile = new AtelierDropdown { Dock = DockStyle.Fill, ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, S(2), 0, S(4)) };
        _cmbBannerFile.SelectedIndexChanged += async (_, _) =>
        {
            if (_bindingEvent) return;
            if (_cmbBannerFile.SelectedIndex >= 0)
            {
                _unboundBannerFile = null;
                await UpdateBannerPreviewAsync(_cmbBannerFile.SelectedItem, null);
            }
        };

        form.Controls.Add(MakeLbl("Status:"), 0, 0); form.Controls.Add(_chkEnabled, 1, 0);
        form.Controls.Add(MakeLbl("Start JST:"), 0, 1); form.Controls.Add(_txtStartJst, 1, 1);
        form.Controls.Add(MakeLbl("End JST:"), 0, 2); form.Controls.Add(_txtEndJst, 1, 2);
        form.Controls.Add(MakeLbl("Priority:"), 0, 3); form.Controls.Add(_numPriority, 1, 3);
        form.Controls.Add(MakeLbl("Display:"), 0, 4); form.Controls.Add(bnrFlags, 1, 4);
        form.Controls.Add(MakeLbl("Banner File:"), 0, 5); form.Controls.Add(_cmbBannerFile, 1, 5);

        _lblEvMeta = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.1f), Text = "Select an event to view linked Dungeon / Area / Shop metadata." };

        var btnRow = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, S(4), 0, 0), BackColor = AtelierPalette.CardIndigo };
        var btnSave = new AtelierButton { Text = "Save CSV & Hot-Reload", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(172), S(34)), CornerRadius = 17, Margin = new Padding(S(6), 0, 0, 0), Font = new Font(AtelierPalette.UiFamily, 8.6f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
        var btnRuntime = new AtelierButton { Text = "Apply Runtime Only", Style = AtelierButtonStyle.Blue, Size = new Size(S(146), S(34)), CornerRadius = 17, Font = new Font(AtelierPalette.UiFamily, 8.5f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
        btnSave.Click += async (_, _) => await UpdateSelectedEventAsync(persistCsv: true);
        btnRuntime.Click += async (_, _) => await UpdateSelectedEventAsync(persistCsv: false);
        btnRow.Controls.AddRange([btnSave, btnRuntime]);

        rLay.Controls.Add(hRow, 0, 0);
        rLay.Controls.Add(_picBanner, 0, 1);
        rLay.Controls.Add(form, 0, 2);
        rLay.Controls.Add(_lblEvMeta, 0, 3);
        rLay.Controls.Add(btnRow, 0, 4);
        rightCard.Controls.Add(rLay);
        split.Panel2.Controls.Add(rightCard);

        root.Controls.Add(topCard, 0, 0);
        root.Controls.Add(split, 0, 1);
        Controls.Add(root);

        void EnsureSplit()
        {
            if (split.Width > S(600))
                split.SplitterDistance = Math.Clamp(split.Width - S(506), S(360), split.Width - S(340));
        }
        Resize += (_, _) => EnsureSplit();
        VisibleChanged += (_, _) => EnsureSplit();
        HandleCreated += (_, _) => EnsureSplit();
    }

    private Label MakeLbl(string txt) => new() { Text = txt, Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.7f), TextAlign = ContentAlignment.MiddleLeft };

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        try
        {
            var res = await _api.GetEventsAsync(ct);
            _allEvents = res.Events ?? [];
            _adventSeasons = res.AdventSeasons ?? [];
            _bannerFiles = res.AvailableBannerFiles ?? [];

            _cmbAdvent.Items.Clear();
            _cmbAdvent.Items.Add("0 — Off (No Advent Active)");
            int advSel = 0;
            for (int i = 0; i < _adventSeasons.Count; i++)
            {
                var a = _adventSeasons[i];
                _cmbAdvent.Items.Add($"EV-{a.EventId}  {a.NameEn} ({a.NameJp})");
                if (a.EventId == res.ActiveAdventEventId) advSel = i + 1;
            }
            _cmbAdvent.SelectedIndex = advSel;

            _cmbBannerFile.Items.Clear();
            _cmbBannerFile.Items.AddRange(_bannerFiles);

            _searchDebounce.Cancel();
            ApplyFilter();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
        catch (OperationCanceledException) { }
    }

    public void FocusEvent(int eventId)
    {
        _searchDebounce.Cancel();
        _selectedEventId = eventId;
        _cmbKindFilter.SelectedIndex = 0;
        _txtSearch.Text = eventId.ToString();
        _searchDebounce.Cancel();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var kindIdx = _cmbKindFilter.SelectedIndex;
        var q = _txtSearch.Text.Trim();
        _filtered = _allEvents.Where(ev =>
        {
            if (kindIdx == 1 && !ev.ActiveNow) return false;
            if (kindIdx >= 2)
            {
                var want = _cmbKindFilter.SelectedItem ?? string.Empty;
                if (!string.Equals(ev.Kind, want, StringComparison.OrdinalIgnoreCase)) return false;
            }
            if (string.IsNullOrEmpty(q)) return true;
            return ev.EventId.ToString().Contains(q, StringComparison.OrdinalIgnoreCase)
                || ev.NameEn.Contains(q, StringComparison.OrdinalIgnoreCase)
                || ev.NameJp.Contains(q, StringComparison.OrdinalIgnoreCase);
        }).ToList();

        _grid.RowCount = _filtered.Count;
        int sel = _filtered.FindIndex(e => e.EventId == _selectedEventId);
        if (sel < 0 && _filtered.Count > 0) sel = 0;
        if (sel >= 0)
        {
            _grid.ClearSelection();
            _grid.Rows[sel].Selected = true;
            _grid.CurrentCell = _grid.Rows[sel].Cells[0];
        }
        _grid.Invalidate();
        BindSelectedEvent();
    }

    private GmEventEntry? GetSelected()
    {
        if (_grid.CurrentRow is null) return null;
        int idx = _grid.CurrentRow.Index;
        return idx >= 0 && idx < _filtered.Count ? _filtered[idx] : null;
    }

    private void BindSelectedEvent()
    {
        var ev = GetSelected();
        if (ev is null) return;
        _selectedEventId = ev.EventId;
        _lblEvHeader.Text = $"EV-{ev.EventId}  {ev.NameEn}";
        _badgeEvState.Text = ev.ActiveNow ? "Active" : (ev.EffectiveEnabled ? "Scheduled" : "Disabled");
        _badgeEvState.DotColor = ev.ActiveNow ? AtelierPalette.EmeraldBright : (ev.EffectiveEnabled ? AtelierPalette.Amber : AtelierPalette.Mist);
        _chkEnabled.Checked = ev.EffectiveEnabled;
        _txtStartJst.Text = ev.StartJst;
        _txtEndJst.Text = ev.EndJst;
        _numPriority.Value = Math.Clamp(ev.Priority, (int)_numPriority.Minimum, (int)_numPriority.Maximum);
        _chkHomeBanner.Checked = ev.ShowHomeBanner;
        _chkGateBanner.Checked = ev.ShowGateMapBanner;
        var bIdx = _bannerFiles.FindIndex(f => string.Equals(f, ev.BannerFile, StringComparison.OrdinalIgnoreCase));
        _bindingEvent = true;
        try
        {
            if (bIdx >= 0)
            {
                _unboundBannerFile = null;
                _cmbBannerFile.SelectedIndex = bIdx;
            }
            else
            {
                _unboundBannerFile = ev.BannerFile;
                _cmbBannerFile.SelectedIndex = -1;
            }
        }
        finally
        {
            _bindingEvent = false;
        }
        _lblEvMeta.Text = $"JP: {ev.NameJp}   •   Kind: {ev.Kind}   •   Override: {(ev.RuntimeOverride.HasValue ? ev.RuntimeOverride.Value.ToString() : "None")}\n" +
                          $"ShopCateg: {ev.ShopCategNo}  •  MinChapter: {ev.MinMainChapter}  •  Dungeon: {ev.LinkedDungeonId}  •  Area: {ev.LinkedAreaId}  •  Rerun: {ev.IsRerun}";
        _ = UpdateBannerPreviewAsync(ev.BannerFile, ev.BannerPreviewUrl);
    }

    private async Task UpdateBannerPreviewAsync(string? fileName, string? previewUrl)
    {
        var bmp = await _icons.GetBannerAsync(fileName, previewUrl);
        if (!IsDisposed && IsHandleCreated)
            BeginInvoke(() => { if (!IsDisposed) _picBanner.Image = bmp; });
    }

    private async Task UpdateSelectedEventAsync(bool persistCsv)
    {
        var ev = GetSelected();
        if (ev is null) return;
        if (!_chkEnabled.Checked && ev.EventId == 28)
        {
            if (MessageBox.Show(
                    this,
                    "Disabling Event 28 (Mirror Story / Hard Mode) hides 131 Hard Mode story quests. Continue?",
                    "Confirm Disable Event 28",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
        }
        if (_chkEnabled.Checked)
        {
            if (ev.IsRerun && ev.CanonicalEventId > 0)
            {
                var canon = _allEvents.FirstOrDefault(x => x.EventId == ev.CanonicalEventId && x.EffectiveEnabled);
                if (canon is not null && MessageBox.Show(
                        this,
                        $"Enabling rerun EV-{ev.EventId} while canonical EV-{canon.EventId} ({canon.NameEn}) is already enabled will run both simultaneously. Continue?",
                        "Event Overlap Warning",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
            else
            {
                var activeRerun = _allEvents.FirstOrDefault(x => x.IsRerun && x.CanonicalEventId == ev.EventId && x.EffectiveEnabled);
                if (activeRerun is not null && MessageBox.Show(
                        this,
                        $"Enabling canonical EV-{ev.EventId} while rerun EV-{activeRerun.EventId} ({activeRerun.NameEn}) is already enabled will run both simultaneously. Continue?",
                        "Event Overlap Warning",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }
        }
        try
        {
            var req = new GmEventUpdateRequest
            {
                EventId = ev.EventId,
                Enabled = _chkEnabled.Checked,
                PersistCsv = persistCsv
            };
            if (persistCsv)
            {
                req.StartJst = _txtStartJst.Text.Trim();
                req.EndJst = _txtEndJst.Text.Trim();
                req.Priority = (int)_numPriority.Value;
                req.ShowHomeBanner = _chkHomeBanner.Checked;
                req.ShowGateMapBanner = _chkGateBanner.Checked;
                req.BannerFile = _cmbBannerFile.SelectedIndex >= 0
                    ? _cmbBannerFile.SelectedItem
                    : (_unboundBannerFile ?? ev.BannerFile);
            }
            var res = await _api.UpdateEventAsync(req);
            if (res.Warnings.Count > 0)
                _setStatus($"⚠ EV-{ev.EventId}: {string.Join(" | ", res.Warnings)}", true);
            else
                _setStatus(persistCsv
                    ? $"Saved EV-{ev.EventId} to EventSchedule.csv (Backup: {res.BackupFile}, Reload #{res.ReloadCount})."
                    : $"Runtime toggle applied for EV-{ev.EventId} -> {(_chkEnabled.Checked ? "ON" : "OFF")}.", false);
            await RefreshAsync();
        }
        catch (GmApiException ex)
        {
            _setStatus(ex.Message, true);
            MessageBox.Show(this, ex.Message, "Event Update Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task ApplyAdventAsync()
    {
        int idx = _cmbAdvent.SelectedIndex;
        int evId = idx <= 0 ? 0 : _adventSeasons[idx - 1].EventId;
        try
        {
            var res = await _api.SetAdventEventAsync(new GmEventAdventRequest { EventId = evId, PersistCsv = _chkPersist.Checked });
            _setStatus(evId == 0 ? "Advent season disabled." : $"Advent EV-{evId} activated ({(_chkPersist.Checked ? "CSV persisted" : "runtime only")}).", false);
            await RefreshAsync();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private async Task ResetOverridesAsync()
    {
        try
        {
            var res = await _api.ResetEventOverridesAsync();
            _setStatus(res.Message ?? "Runtime event overrides reset.", false);
            await RefreshAsync();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private void OnCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _filtered.Count) return;
        var ev = _filtered[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => ev.EventId,
            1 => ev.Kind,
            2 => ev.ActiveNow ? "Active" : (ev.EffectiveEnabled ? "Window" : "Off"),
            3 => $"{ev.NameEn} ({ev.NameJp})",
            4 => ev.Priority,
            _ => string.Empty
        };
    }

    private void OnCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _filtered.Count || e.ColumnIndex != 2 || e.CellStyle is null) return;
        var ev = _filtered[e.RowIndex];
        e.CellStyle.ForeColor = ev.ActiveNow ? AtelierPalette.EmeraldBright : (ev.EffectiveEnabled ? AtelierPalette.Amber : AtelierPalette.Mist);
    }
}
