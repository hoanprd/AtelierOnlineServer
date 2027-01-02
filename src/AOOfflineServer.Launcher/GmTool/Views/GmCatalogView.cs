using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.GmTool.Controls;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool.Views;

/// <summary>
/// Bilingual Encyclopedia (EN + JP) with 64x64 cached icons and cross-links to Mail / Shop / Gacha.
/// </summary>
public sealed class GmCatalogView : UserControl
{
    private readonly Func<int, int> _scalePx;
    private readonly GmApiClient _api;
    private readonly GmIconCache _icons;
    private readonly Action<string, bool> _setStatus;
    private readonly Action<GmCatalogItem> _sendViaMail;
    private readonly Action<GmCatalogItem> _addToShop;
    private readonly Action<GmCatalogItem> _addToGacha;

    private readonly AtelierButton[] _kindBtns = new AtelierButton[5];
    private readonly AtelierDropdown _cmbCateg;
    private readonly AtelierTextBox _txtSearch;
    private readonly Label _lblCount;
    private readonly AtelierDataGridView _grid;
    private readonly Action _repaintGrid;
    private readonly GmDebounce _searchDebounce;

    private readonly PictureBox _picIcon;
    private readonly Label _lblTitleEn;
    private readonly Label _lblTitleJp;
    private readonly Label _lblMeta;
    private readonly TextBox _txtDesc;
    private readonly AtelierButton _btnMail;
    private readonly AtelierButton _btnShop;
    private readonly AtelierButton _btnGacha;

    private List<GmCatalogItem> _all = [];
    private IReadOnlyList<GmCatalogItem>? _lastAppliedSource;
    private List<GmCatalogItem> _filtered = [];
    private int _kindIndex; // 0 all, 1 item, 2 wealth, 3 chara, 4 trait

    private int S(int px) => _scalePx(px);

    public IReadOnlyList<GmCatalogItem> CachedCatalog => _all;

    public GmCatalogView(
        Func<int, int> scalePx,
        GmApiClient api,
        GmIconCache icons,
        Action<string, bool> setStatus,
        Action<GmCatalogItem> sendViaMail,
        Action<GmCatalogItem> addToShop,
        Action<GmCatalogItem> addToGacha)
    {
        _scalePx = scalePx;
        _api = api;
        _icons = icons;
        _setStatus = setStatus;
        _sendViaMail = sendViaMail;
        _addToShop = addToShop;
        _addToGacha = addToGacha;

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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46)));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Filter bar
        var bar = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, BackColor = AtelierPalette.DeepIndigo };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(166)));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(112)));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var chips = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, BackColor = AtelierPalette.DeepIndigo };
        string[] labels = ["All", "Items", "Wealth", "Characters", "Traits"];
        for (int i = 0; i < 5; i++)
        {
            int ci = i;
            var b = new AtelierButton
            {
                Text = labels[i],
                Style = i == 1 ? AtelierButtonStyle.GoldHero : AtelierButtonStyle.Glass,
                Size = new Size(S(i == 3 ? 98 : 76), S(32)),
                CornerRadius = 16,
                Margin = new Padding(0, S(2), S(6), 0),
                Font = new Font(AtelierPalette.UiFamily, 8.4f, FontStyle.Bold),
                BackColor = AtelierPalette.DeepIndigo
            };
            b.Click += (_, _) => SelectKind(ci);
            _kindBtns[i] = b;
            chips.Controls.Add(b);
        }
        _kindIndex = 1;

        _cmbCateg = new AtelierDropdown { Dock = DockStyle.Fill, ScalePx = _scalePx, Margin = new Padding(S(6), S(2), S(8), S(8)), BackColor = AtelierPalette.DeepIndigo };
        _cmbCateg.Items.Add("All Categories");
        _cmbCateg.SelectedIndex = 0;
        _cmbCateg.SelectedIndexChanged += (_, _) => ApplyFilter();

        _txtSearch = new AtelierTextBox { Dock = DockStyle.Fill, ScalePx = _scalePx, Height = S(32), PlaceholderText = "Search DF ID, English name, or Japanese name...", Margin = new Padding(0, S(2), S(8), S(8)), BackColor = AtelierPalette.DeepIndigo };
        _searchDebounce = GmUiPerf.AttachDebounce(this, ApplyFilter, 150);
        _txtSearch.TextChanged += (_, _) => _searchDebounce.Trigger();

        _lblCount = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.3f), TextAlign = ContentAlignment.MiddleRight, Text = "0 entries" };

        bar.Controls.Add(chips, 0, 0);
        bar.Controls.Add(_cmbCateg, 1, 0);
        bar.Controls.Add(_txtSearch, 2, 0);
        bar.Controls.Add(_lblCount, 3, 0);

        // Split: Virtual list + Detail panel
        var split = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = S(10), FixedPanel = FixedPanel.Panel2, BackColor = AtelierPalette.DeepIndigo };

        var listCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "MasterData Encyclopedia (EN + JP)" };
        listCard.UpdatePadding();
        _grid = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(44) } };
        _repaintGrid = GmUiPerf.CreateCoalescedRepaint(_grid);
        _grid.Columns.Add(new DataGridViewImageColumn { HeaderText = "Icon", Width = S(50), ImageLayout = DataGridViewImageCellLayout.Zoom });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Type", Width = S(68) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DF ID", Width = S(86) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Category", Width = S(116) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "English Name", Width = S(220) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Japanese Name", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _grid.CellValueNeeded += OnCellValueNeeded;
        _grid.SelectionChanged += (_, _) => UpdateDetail();
        listCard.Controls.Add(_grid);
        split.Panel1.Controls.Add(listCard);

        var detailCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Entry Details & Cross-Links" };
        detailCard.UpdatePadding();
        var dLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = AtelierPalette.CardIndigo };
        dLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(96)));
        dLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(92)));
        dLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        dLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(128)));

        var headRow = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AtelierPalette.CardIndigo };
        headRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(86)));
        headRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        headRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _picIcon = new PictureBox { Size = new Size(S(76), S(76)), SizeMode = PictureBoxSizeMode.Zoom, BackColor = AtelierPalette.InputIndigo, Margin = new Padding(0, S(6), S(8), 0) };
        var titleStack = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.CardIndigo };
        titleStack.RowStyles.Add(new RowStyle(SizeType.Percent, 55f));
        titleStack.RowStyles.Add(new RowStyle(SizeType.Percent, 45f));
        _lblTitleEn = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.GoldLight, Font = new Font(AtelierPalette.SerifFamily, 12f, FontStyle.Bold), Text = "Select an entry", TextAlign = ContentAlignment.BottomLeft };
        _lblTitleJp = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 9.5f), Text = "", TextAlign = ContentAlignment.TopLeft };
        titleStack.Controls.Add(_lblTitleEn, 0, 0);
        titleStack.Controls.Add(_lblTitleJp, 0, 1);
        headRow.Controls.Add(_picIcon, 0, 0);
        headRow.Controls.Add(titleStack, 1, 0);

        _lblMeta = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Parchment, Font = new Font(AtelierPalette.UiFamily, 8.8f), Padding = new Padding(S(2), S(6), S(2), S(4)) };
        _txtDesc = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = AtelierPalette.InputIndigo, ForeColor = AtelierPalette.Parchment, BorderStyle = BorderStyle.FixedSingle, Font = new Font(AtelierPalette.UiFamily, 8.8f) };

        var btnGrid = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Padding = new Padding(0, S(8), 0, 0), BackColor = AtelierPalette.CardIndigo };
        btnGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        btnGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        btnGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        btnGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

        var btnCopy = MakeActionBtn("Copy DF ID", AtelierButtonStyle.Glass);
        _btnMail = MakeActionBtn("Send via Mail", AtelierButtonStyle.GoldHero);
        _btnShop = MakeActionBtn("Add to Shop", AtelierButtonStyle.Blue);
        _btnGacha = MakeActionBtn("Add to Gacha", AtelierButtonStyle.Emerald);

        btnCopy.Click += (_, _) =>
        {
            var cur = GetCurrent();
            if (cur is null) return;
            Clipboard.SetText(cur.Df.ToString());
            _setStatus($"Copied ID {cur.Df} to clipboard.", false);
        };
        _btnMail.Click += (_, _) => { var cur = GetCurrent(); if (cur is not null) _sendViaMail(cur); };
        _btnShop.Click += (_, _) => { var cur = GetCurrent(); if (cur is not null) _addToShop(cur); };
        _btnGacha.Click += (_, _) => { var cur = GetCurrent(); if (cur is not null) _addToGacha(cur); };

        btnGrid.Controls.Add(btnCopy, 0, 0);
        btnGrid.Controls.Add(_btnMail, 1, 0);
        btnGrid.Controls.Add(_btnShop, 0, 1);
        btnGrid.Controls.Add(_btnGacha, 1, 1);

        dLay.Controls.Add(headRow, 0, 0);
        dLay.Controls.Add(_lblMeta, 0, 1);
        dLay.Controls.Add(_txtDesc, 0, 2);
        dLay.Controls.Add(btnGrid, 0, 3);
        detailCard.Controls.Add(dLay);
        split.Panel2.Controls.Add(detailCard);

        root.Controls.Add(bar, 0, 0);
        root.Controls.Add(split, 0, 1);
        Controls.Add(root);

        void EnsureSplit()
        {
            if (split.Width > S(600))
                split.SplitterDistance = Math.Clamp(split.Width - S(360), S(400), split.Width - S(300));
        }
        Resize += (_, _) => EnsureSplit();
        VisibleChanged += (_, _) => EnsureSplit();
        HandleCreated += (_, _) => EnsureSplit();
    }

    private AtelierButton MakeActionBtn(string text, AtelierButtonStyle style) =>
        new() { Text = text, Style = style, Dock = DockStyle.Fill, Margin = new Padding(S(3)), CornerRadius = 15, Font = new Font(AtelierPalette.UiFamily, 8.6f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };

    public void ApplyCatalog(IReadOnlyList<GmCatalogItem> items)
    {
        if (ReferenceEquals(_lastAppliedSource, items) && _all.Count == items.Count) return;
        _searchDebounce.Cancel();
        _lastAppliedSource = items;
        _all = [.. items];
        RebuildCategoryOptions();
        ApplyFilter();
    }

    public void TestClickKindChip(int idx) => SelectKind(idx);

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        try
        {
            var res = await _api.GetCatalogAsync("all", null, null, 10000, 0, ct);
            var list = res.Items ?? [];
            _searchDebounce.Cancel();
            _lastAppliedSource = null;
            _all = list;
            RebuildCategoryOptions();
            ApplyFilter();
            _setStatus($"Encyclopedia loaded {_all.Count:N0} MasterData entries.", false);
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
        catch (OperationCanceledException) { }
    }

    public void FocusEntry(int df)
    {
        var found = _all.FirstOrDefault(x => x.Df == df);
        if (found is null) return;
        _searchDebounce.Cancel();
        SelectKind(found.Kind switch { "item" => 1, "wealth" => 2, "chara" => 3, "trait" => 4, _ => 0 });
        _txtSearch.Text = df.ToString();
        _searchDebounce.Cancel();
        ApplyFilter();
    }

    private void SelectKind(int idx)
    {
        _searchDebounce.Cancel();
        _kindIndex = idx;
        for (int i = 0; i < 5; i++)
            _kindBtns[i].Style = i == idx ? AtelierButtonStyle.GoldHero : AtelierButtonStyle.Glass;
        RebuildCategoryOptions();
        ApplyFilter();
    }

    private void RebuildCategoryOptions()
    {
        var kind = CurrentKindFilter();
        var cats = _all
            .Where(x => kind == "all" || string.Equals(x.Kind, kind, StringComparison.OrdinalIgnoreCase))
            .Select(x => string.IsNullOrWhiteSpace(x.CategName) ? $"Cat {x.Categ}" : x.CategName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x)
            .ToList();

        _cmbCateg.Items.Clear();
        _cmbCateg.Items.Add("All Categories");
        _cmbCateg.Items.AddRange(cats);
        _cmbCateg.SelectedIndex = 0;
    }

    private string CurrentKindFilter() => _kindIndex switch { 1 => "item", 2 => "wealth", 3 => "chara", 4 => "trait", _ => "all" };

    private void ApplyFilter()
    {
        var kind = CurrentKindFilter();
        var cat = _cmbCateg.SelectedIndex > 0 ? (_cmbCateg.SelectedItem ?? string.Empty) : string.Empty;
        var q = _txtSearch.Text.Trim();

        _filtered = _all.Where(x =>
        {
            if (kind != "all" && !string.Equals(x.Kind, kind, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrEmpty(cat) && !string.Equals(x.CategName, cat, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.IsNullOrEmpty(q)) return true;
            return x.Df.ToString().Contains(q, StringComparison.OrdinalIgnoreCase)
                || x.NameEn.Contains(q, StringComparison.OrdinalIgnoreCase)
                || x.NameJp.Contains(q, StringComparison.OrdinalIgnoreCase)
                || x.CategName.Contains(q, StringComparison.OrdinalIgnoreCase);
        }).ToList();

        _grid.RowCount = _filtered.Count;
        if (_filtered.Count > 0)
        {
            _grid.ClearSelection();
            _grid.Rows[0].Selected = true;
            _grid.CurrentCell = _grid.Rows[0].Cells[2];
        }
        _grid.Invalidate();
        _lblCount.Text = $"{_filtered.Count:N0} entries";
        UpdateDetail();
    }

    private GmCatalogItem? GetCurrent()
    {
        if (_grid.CurrentRow is null) return null;
        int idx = _grid.CurrentRow.Index;
        return idx >= 0 && idx < _filtered.Count ? _filtered[idx] : null;
    }

    private void UpdateDetail()
    {
        var cur = GetCurrent();
        if (cur is null)
        {
            _picIcon.Image = null;
            _lblTitleEn.Text = "No selection";
            _lblTitleJp.Text = string.Empty;
            _lblMeta.Text = string.Empty;
            _txtDesc.Text = string.Empty;
            _btnMail.Enabled = _btnShop.Enabled = _btnGacha.Enabled = false;
            return;
        }
        _picIcon.Image = _icons.GetOrQueue(cur.Kind, cur.Df, () => { if (!IsDisposed && IsHandleCreated) try { BeginInvoke(() => { if (!IsDisposed && ReferenceEquals(GetCurrent(), cur)) _picIcon.Image = _icons.TryGetCached(cur.Kind, cur.Df) ?? _icons.GetPlaceholder(cur.Kind); }); } catch { } });
        _lblTitleEn.Text = string.IsNullOrWhiteSpace(cur.NameEn) ? cur.NameJp : cur.NameEn;
        _lblTitleJp.Text = cur.NameJp;
        var ex = cur.Extra;
        var extraLine = ex is null ? string.Empty : cur.Kind switch
        {
            "item" => $"Craftable: {(ex.Craftable ? "Yes" : "No")}   •   Rarity: {ex.Rarity}★   •   MaxQty: {(ex.IsEquip ? "120 (Lv 50+)" : "100")}",
            "chara" => $"Limit Candy Wealth DF: {ex.ExcWealthDf}   •   GachaEligible: {(ex.GachaRecruitable ? "Yes" : "No (Hero/Story)")}",
            "trait" => $"{(ex.InventoryKind == 0 ? "EquipTrait (invKind=0)" : ex.InventoryKind == 1 ? "ItemTrait (invKind=1)" : $"Other (invKind={ex.InventoryKind})")}   •   Skill Lv: {ex.SkillLv}",
            _ => string.Empty
        };
        _lblMeta.Text = $"Kind: {cur.Kind.ToUpperInvariant()}   •   DF ID: {cur.Df}\nCategory: {cur.Categ} ({cur.CategName})\n{extraLine}";
        _txtDesc.Text = string.IsNullOrWhiteSpace(cur.DescEn)
            ? cur.DescJp
            : (string.IsNullOrWhiteSpace(cur.DescJp) ? cur.DescEn : $"{cur.DescEn}\r\n\r\n[JP]\r\n{cur.DescJp}");

        _btnMail.Enabled = cur.Kind is "item" or "wealth" or "trait";
        _btnShop.Enabled = cur.Kind is "item" or "wealth";
        _btnGacha.Enabled =
            (cur.Kind == "chara" && cur.Extra?.GachaRecruitable == true)
            || (cur.Kind == "item" && cur.Extra?.IsEquip == true);
    }

    private void OnCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _filtered.Count) return;
        var it = _filtered[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => _icons.GetOrQueue(it.Kind, it.Df, _repaintGrid),
            1 => it.Kind.ToUpperInvariant(),
            2 => it.Df,
            3 => it.CategName,
            4 => it.NameEn,
            5 => it.NameJp,
            _ => string.Empty
        };
    }
}
