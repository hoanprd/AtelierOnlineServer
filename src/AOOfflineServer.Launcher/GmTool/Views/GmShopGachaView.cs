using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.GmTool.Controls;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool.Views;

/// <summary>
/// Dual Studio: Shop Catalog (12 fixed OG tabs + Auto-Fill blank hint) and Gacha Banners & Pools
/// (protects Tutorial Banner 10000, warns on unserved BannerImg, live AtelierRateBar).
/// </summary>
public sealed class GmShopGachaView : UserControl
{
    private readonly Func<int, int> _scalePx;
    private readonly GmApiClient _api;
    private readonly GmIconCache _icons;
    private readonly Func<IReadOnlyList<GmCatalogItem>> _getCatalog;
    private readonly Action<string, bool> _setStatus;
    private readonly AtelierDarkTabControl _subTabs;

    // Shop controls
    private readonly AtelierDropdown _cmbShopTab;
    private readonly AtelierDataGridView _gridShop;
    private readonly Action _repaintShop;
    private readonly AtelierNumericBox _numShopDf;
    private readonly AtelierDropdown _cmbShopCateg;
    private readonly AtelierDropdown _cmbRewardKind;
    private readonly AtelierNumericBox _numShopItemDf;
    private readonly AtelierNumericBox _numShopWthDf;
    private readonly AtelierNumericBox _numShopWthCnt;
    private readonly AtelierNumericBox _numShopIcon;
    private readonly AtelierTextBox _txtShopName;
    private readonly AtelierTextBox _txtShopKana;
    private readonly AtelierTextBox _txtShopDesc;
    private readonly AtelierNumericBox _numShopCount;
    private readonly AtelierNumericBox _numShopQty;
    private readonly AtelierNumericBox _numShopQtExp;
    private readonly AtelierNumericBox _numPriceWthDf;
    private readonly AtelierNumericBox _numPriceAmt;
    private readonly AtelierDropdown _cmbLimitKind;
    private readonly AtelierNumericBox _numLimitNum;
    private readonly AtelierNumericBox _numReqEvent;
    private readonly AtelierCheckBox _chkShopEnabled;
    private readonly Label _lblShopWarn;
    private readonly PictureBox _picShopIcon;
    private bool _shopIsNew;
    private bool _syncingShopEditor;

    // Gacha controls
    private readonly AtelierDataGridView _gridBanners;
    private readonly AtelierButton _btnDeleteBanner;
    private readonly AtelierNumericBox _numGachaDf;
    private readonly AtelierTextBox _txtGachaName;
    private readonly AtelierTextBox _txtGachaDesc;
    private readonly AtelierTextBox _txtGachaCatName;
    private readonly AtelierNumericBox _numGachaCatNo;
    private readonly AtelierDropdown _cmbBannerImg;
    private readonly Label _lblBannerWarn;
    private readonly AtelierNumericBox _numPrice1;
    private readonly AtelierNumericBox _numPrice10;
    private readonly AtelierNumericBox _numPriceP;
    private readonly AtelierNumericBox _numPriceWthG;
    private readonly AtelierNumericBox _numDispOrder;
    private readonly AtelierNumericBox _numMinGrade;
    private readonly AtelierCheckBox _chkTutOnly;
    private readonly AtelierCheckBox _chkGachaEnabled;
    private readonly AtelierDataGridView _gridSellOpts;
    private readonly AtelierNumericBox _numSoWthDf;
    private readonly AtelierNumericBox _numSoCost;
    private readonly AtelierDropdown _cmbSoLots;
    private readonly AtelierRateBar _rateBar;
    private readonly AtelierDataGridView _gridPool;
    private readonly Action _repaintPool;
    private readonly AtelierNumericBox _numPoolWeight;
    private readonly AtelierNumericBox _numPoolGrade;
    private readonly AtelierNumericBox _numPoolLv;
    private readonly AtelierNumericBox _numPoolQty;
    private readonly AtelierNumericBox _numPoolTrait;
    private readonly AtelierButton _btnPoolPickTrait;
    private readonly AtelierButton _btnPoolClearTrait;
    private readonly AtelierCheckBox _chkPoolPickup;
    private readonly Label _lblPoolWarn;
    private bool _gachaIsNew;
    private bool _syncingPoolEditor;
    private bool _syncingSellEditor;
    private GmGachaBanner? _selectedBanner;
    private string? _unboundBannerImg;

    // Backing data
    private List<GmShopCategory> _shopCats = [];
    private List<GmShopItem> _allShop = [];
    private List<GmShopItem> _shownShop = [];
    private List<GmGachaBanner> _banners = [];
    private Dictionary<string, List<GmGachaPoolEntry>> _pools = new(StringComparer.Ordinal);
    private List<GmGachaAvailableBanner> _availBanners = [];
    private List<GmGachaSellOption> _editSellOpts = [];
    private List<GmGachaPoolEntry> _editPool = [];

    private int S(int px) => _scalePx(px);

    public IReadOnlyList<GmShopItem> CachedShopItems => _allShop;
    public IReadOnlyList<GmGachaBanner> CachedBanners => _banners;

    public GmShopGachaView(
        Func<int, int> scalePx,
        GmApiClient api,
        GmIconCache icons,
        Func<IReadOnlyList<GmCatalogItem>> getCatalog,
        Action<string, bool> setStatus)
    {
        _scalePx = scalePx;
        _api = api;
        _icons = icons;
        _getCatalog = getCatalog;
        _setStatus = setStatus;

        BackColor = AtelierPalette.DeepIndigo;
        Dock = DockStyle.Fill;

        _subTabs = new AtelierDarkTabControl { Dock = DockStyle.Fill, ItemSize = new Size(S(210), S(34)), Padding = new Point(S(14), S(4)) };

        // =================== SUB-TAB 1: SHOP CATALOG ===================
        var tpShop = new TabPage("Shop Catalog (12 Tabs)") { BackColor = AtelierPalette.DeepIndigo, Padding = new Padding(S(12)) };
        var shopSplit = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = S(10), FixedPanel = FixedPanel.Panel2, BackColor = AtelierPalette.DeepIndigo };

        var shopLeft = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Shop Items" };
        shopLeft.UpdatePadding();
        var sLeftLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.CardIndigo };
        sLeftLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));
        sLeftLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _cmbShopTab = new AtelierDropdown { Dock = DockStyle.Fill, ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, 0, 0, S(6)) };
        _cmbShopTab.Items.Add("All Tabs (1..12)");
        _cmbShopTab.SelectedIndex = 0;
        _cmbShopTab.SelectedIndexChanged += (_, _) => ApplyShopFilter();
        _gridShop = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(36) } };
        _repaintShop = GmUiPerf.CreateCoalescedRepaint(_gridShop);
        _gridShop.Columns.Add(new DataGridViewImageColumn { HeaderText = "", Width = S(40), ImageLayout = DataGridViewImageCellLayout.Zoom });
        _gridShop.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DF", Width = S(54) });
        _gridShop.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tab", Width = S(42) });
        _gridShop.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Item (EN / JP)", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridShop.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Price", Width = S(68) });
        _gridShop.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "On", Width = S(46), SortMode = DataGridViewColumnSortMode.NotSortable });
        _gridShop.CellValueNeeded += OnShopCellValueNeeded;
        _gridShop.SelectionChanged += (_, _) => BindSelectedShopItem();
        sLeftLay.Controls.Add(_cmbShopTab, 0, 0);
        sLeftLay.Controls.Add(_gridShop, 0, 1);
        shopLeft.Controls.Add(sLeftLay);
        shopSplit.Panel1.Controls.Add(shopLeft);

        var shopRight = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Shop Entry Editor (Blank = Auto-Fill from MasterData)" };
        shopRight.UpdatePadding();
        var sRightLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.CardIndigo };
        sRightLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        sRightLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46)));

        var sScroll = new BufferedPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = AtelierPalette.CardIndigo };
        var sf = new BufferedTableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, RowCount = 10, Padding = new Padding(0, 0, S(6), 0), BackColor = AtelierPalette.CardIndigo };
        sf.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(94)));
        sf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        sf.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(94)));
        sf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        for (int r = 0; r < 9; r++) sf.RowStyles.Add(new RowStyle(SizeType.Absolute, S(36)));
        sf.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _picShopIcon = new PictureBox { Size = new Size(S(32), S(32)), SizeMode = PictureBoxSizeMode.Zoom, BackColor = AtelierPalette.InputIndigo };
        _numShopDf = MakeNum(1, 999999, 101);
        _cmbShopCateg = MakeDrop(Enumerable.Range(1, 12).Select(i => $"Tab {i}").ToArray());
        _cmbRewardKind = MakeDrop(["Item", "Wealth", "Pack"]);
        _cmbRewardKind.SelectedIndexChanged += (_, _) => { if (!_syncingShopEditor) { ApplyShopRewardKindConstraints(clearOther: true); UpdateShopPreviewIcon(); } };
        _numShopItemDf = MakeNum(0, 99999999, 0);
        _numShopItemDf.ValueChanged += (_, _) => { UpdateShopPreviewIcon(); if (!_syncingShopEditor) ApplyShopRewardKindConstraints(clearOther: false); };
        _numShopWthDf = MakeNum(0, 999999, 0);
        _numShopWthDf.ValueChanged += (_, _) => { if (string.Equals(_cmbRewardKind.SelectedItem, "Wealth", StringComparison.OrdinalIgnoreCase)) UpdateShopPreviewIcon(); };
        _numShopWthCnt = MakeNum(0, 99999999, 0);
        _numShopIcon = MakeNum(0, 99999999, 0);
        _txtShopName = MakeTxt("(Auto-fill when blank)");
        _txtShopKana = MakeTxt("(Auto-fill JP Kana when blank)");
        _txtShopDesc = MakeTxt("(Auto-fill description when blank)");
        _numShopCount = MakeNum(0, 99, 1);
        _numShopQty = MakeNum(1, 100, 50);
        _numShopQty.ValueChanged += (_, _) => { if (!_syncingShopEditor) UpdateShopQtyWarning(); };
        _numShopQtExp = MakeNum(-1, 5_000_000, -1);
        _numPriceWthDf = MakeNum(1, 999999, 1);
        _numPriceAmt = MakeNum(0, 99999999, 100);
        _cmbLimitKind = MakeDrop(["None", "Once", "Daily", "Monthly"]);
        _cmbLimitKind.SelectedIndexChanged += (_, _) => { if (!_syncingShopEditor) ApplyShopLimitConstraints(); };
        _numLimitNum = MakeNum(0, 9999, 0);
        _numReqEvent = MakeNum(0, 99999, 0);
        _chkShopEnabled = new AtelierCheckBox { Text = "Enabled", Checked = true, Dock = DockStyle.Fill, ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo };
        _lblShopWarn = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            MaximumSize = new Size(S(500), 0),
            Padding = new Padding(0, S(4), 0, S(2)),
            ForeColor = AtelierPalette.Amber,
            Font = new Font(AtelierPalette.UiFamily, 7.9f, FontStyle.Bold),
            UseMnemonic = false,
            Visible = false
        };

        var btnPickShopItem = new AtelierButton { Text = "Pick Item/Wth", Style = AtelierButtonStyle.Blue, Dock = DockStyle.Fill, CornerRadius = 14, Margin = new Padding(S(2), S(3), 0, S(3)), Font = new Font(AtelierPalette.UiFamily, 8.0f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
        btnPickShopItem.Click += (_, _) => PickShopCatalogItem();

        sf.Controls.Add(Lbl("ShopDF:"), 0, 0); sf.Controls.Add(_numShopDf, 1, 0);
        sf.Controls.Add(Lbl("Tab (1..12):"), 2, 0); sf.Controls.Add(_cmbShopCateg, 3, 0);
        sf.Controls.Add(Lbl("RewardKind:"), 0, 1); sf.Controls.Add(_cmbRewardKind, 1, 1);
        sf.Controls.Add(_picShopIcon, 2, 1); sf.Controls.Add(btnPickShopItem, 3, 1);
        sf.Controls.Add(Lbl("ItemDF:"), 0, 2); sf.Controls.Add(_numShopItemDf, 1, 2);
        sf.Controls.Add(Lbl("Icon (0=auto):"), 2, 2); sf.Controls.Add(_numShopIcon, 3, 2);
        sf.Controls.Add(Lbl("WealthDF:"), 0, 3); sf.Controls.Add(_numShopWthDf, 1, 3);
        sf.Controls.Add(Lbl("WealthCnt:"), 2, 3); sf.Controls.Add(_numShopWthCnt, 3, 3);
        sf.Controls.Add(Lbl("Name:"), 0, 4); sf.Controls.Add(_txtShopName, 1, 4); sf.SetColumnSpan(_txtShopName, 3);
        sf.Controls.Add(Lbl("Kana / Desc:"), 0, 5); sf.Controls.Add(_txtShopKana, 1, 5); sf.Controls.Add(_txtShopDesc, 2, 5); sf.SetColumnSpan(_txtShopDesc, 2);
        sf.Controls.Add(Lbl("Count / Qty:"), 0, 6);
        var cq = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, BackColor = AtelierPalette.CardIndigo }; cq.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f)); cq.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f)); cq.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); cq.Controls.Add(_numShopCount, 0, 0); cq.Controls.Add(_numShopQty, 1, 0);
        sf.Controls.Add(cq, 1, 6);
        sf.Controls.Add(Lbl("QtExp(-1=auto):"), 2, 6); sf.Controls.Add(_numShopQtExp, 3, 6);
        sf.Controls.Add(Lbl("Price WthDF:"), 0, 7); sf.Controls.Add(_numPriceWthDf, 1, 7);
        sf.Controls.Add(Lbl("Price Amt:"), 2, 7); sf.Controls.Add(_numPriceAmt, 3, 7);
        sf.Controls.Add(Lbl("Limit:"), 0, 8);
        var lm = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, BackColor = AtelierPalette.CardIndigo }; lm.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64f)); lm.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36f)); lm.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); lm.Controls.Add(_cmbLimitKind, 0, 0); lm.Controls.Add(_numLimitNum, 1, 0);
        sf.Controls.Add(lm, 1, 8);
        sf.Controls.Add(Lbl("ReqEventID:"), 2, 8);
        var evEn = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, BackColor = AtelierPalette.CardIndigo }; evEn.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f)); evEn.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f)); evEn.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); evEn.Controls.Add(_numReqEvent, 0, 0); evEn.Controls.Add(_chkShopEnabled, 1, 0);
        sf.Controls.Add(evEn, 3, 8);
        sf.Controls.Add(_lblShopWarn, 0, 9); sf.SetColumnSpan(_lblShopWarn, 4);

        sScroll.Controls.Add(sf);

        var sBtns = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, S(6), 0, 0), BackColor = AtelierPalette.CardIndigo };
        var btnShopSave = MakeBtn("Save & Hot-Reload", AtelierButtonStyle.GoldHero, S(148));
        var btnShopNew = MakeBtn("Suggest New", AtelierButtonStyle.Blue, S(112));
        var btnShopDup = MakeBtn("Duplicate", AtelierButtonStyle.Glass, S(88));
        var btnShopDel = MakeBtn("Delete", AtelierButtonStyle.Crimson, S(78));
        btnShopSave.Click += async (_, _) => await SaveShopItemAsync();
        btnShopNew.Click += (_, _) => PrepareNewShopItem();
        btnShopDup.Click += (_, _) => DuplicateShopItem();
        btnShopDel.Click += async (_, _) => await DeleteShopItemAsync();
        sBtns.Controls.AddRange([btnShopSave, btnShopDel, btnShopDup, btnShopNew]);

        sRightLay.Controls.Add(sScroll, 0, 0);
        sRightLay.Controls.Add(sBtns, 0, 1);
        shopRight.Controls.Add(sRightLay);
        shopSplit.Panel2.Controls.Add(shopRight);
        tpShop.Controls.Add(shopSplit);

        // =================== SUB-TAB 2: GACHA STUDIO ===================
        var tpGacha = new TabPage("Gacha Banners & Pools") { BackColor = AtelierPalette.DeepIndigo, Padding = new Padding(S(12)) };
        var gachaSplit = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = S(10), FixedPanel = FixedPanel.Panel1, BackColor = AtelierPalette.DeepIndigo };

        var gLeftCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Gacha Banners" };
        gLeftCard.UpdatePadding();
        var gLeftLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.CardIndigo };
        gLeftLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        gLeftLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(42)));
        _gridBanners = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(36) } };
        _gridBanners.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DF", Width = S(58) });
        _gridBanners.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Banner Name", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridBanners.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "On", Width = S(46), SortMode = DataGridViewColumnSortMode.NotSortable });
        _gridBanners.CellValueNeeded += OnBannerCellValueNeeded;
        _gridBanners.SelectionChanged += (_, _) => BindSelectedBanner();
        var gLeftBtns = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(0, S(6), 0, 0), BackColor = AtelierPalette.CardIndigo };
        var btnNewBanner = MakeBtn("+ New Banner", AtelierButtonStyle.Blue, S(118));
        _btnDeleteBanner = MakeBtn("Delete", AtelierButtonStyle.Crimson, S(80));
        btnNewBanner.Click += (_, _) => PrepareNewBanner();
        _btnDeleteBanner.Click += async (_, _) => await DeleteBannerAsync();
        gLeftBtns.Controls.AddRange([btnNewBanner, _btnDeleteBanner]);
        gLeftLay.Controls.Add(_gridBanners, 0, 0);
        gLeftLay.Controls.Add(gLeftBtns, 0, 1);
        gLeftCard.Controls.Add(gLeftLay);
        gachaSplit.Panel1.Controls.Add(gLeftCard);

        var gRightLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.DeepIndigo };
        gRightLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(296)));
        gRightLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Banner Settings Card
        var bCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Banner Settings & Sell Options", Margin = new Padding(0, 0, 0, S(8)) };
        bCard.UpdatePadding();
        var bSplit = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AtelierPalette.CardIndigo, Margin = Padding.Empty };
        bSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
        bSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
        bSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var bf = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 7, BackColor = AtelierPalette.CardIndigo };
        bf.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(78)));
        bf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        bf.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(78)));
        bf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        for (int r = 0; r < 7; r++) bf.RowStyles.Add(new RowStyle(SizeType.Absolute, S(33)));

        _numGachaDf = MakeNum(1, 999999, 20001);
        _numDispOrder = MakeNum(0, 9999, 10);
        _txtGachaName = MakeTxt("Banner name");
        _txtGachaDesc = MakeTxt("Description");
        _numGachaCatNo = MakeNum(1, 99, 1);
        _txtGachaCatName = MakeTxt("Category");
        _cmbBannerImg = MakeDrop([]);
        _cmbBannerImg.SelectedIndexChanged += (_, _) =>
        {
            if (!_syncingSellEditor && _cmbBannerImg.SelectedIndex >= 0)
                _unboundBannerImg = null;
            UpdateBannerWarning();
        };
        _lblBannerWarn = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Amber, Font = new Font(AtelierPalette.UiFamily, 7.8f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
        _numPriceWthG = MakeNum(1, 99999, 1);
        _numPrice1 = MakeNum(0, 999999, 300);
        _numPrice10 = MakeNum(0, 999999, 3000);
        _numPriceP = MakeNum(0, 999999, 1);
        _numPrice1.ValueChanged += (_, _) => SyncSellOptionCostFromPrice(1, (int)_numPrice1.Value);
        _numPrice10.ValueChanged += (_, _) => SyncSellOptionCostFromPrice(10, (int)_numPrice10.Value);
        _numMinGrade = MakeNum(1, 5, 4);
        _chkTutOnly = new AtelierCheckBox { Text = "TutorialOnly", ScalePx = _scalePx, Size = new Size(S(102), S(24)), BackColor = AtelierPalette.CardIndigo };
        _chkGachaEnabled = new AtelierCheckBox { Text = "Enabled", Checked = true, ScalePx = _scalePx, Size = new Size(S(82), S(24)), BackColor = AtelierPalette.CardIndigo };

        bf.Controls.Add(Lbl("GachaDF:"), 0, 0); bf.Controls.Add(_numGachaDf, 1, 0);
        bf.Controls.Add(Lbl("Order:"), 2, 0); bf.Controls.Add(_numDispOrder, 3, 0);
        bf.Controls.Add(Lbl("Name:"), 0, 1); bf.Controls.Add(_txtGachaName, 1, 1); bf.SetColumnSpan(_txtGachaName, 3);
        bf.Controls.Add(Lbl("BannerImg:"), 0, 2); bf.Controls.Add(_cmbBannerImg, 1, 2); bf.SetColumnSpan(_cmbBannerImg, 2); bf.Controls.Add(_lblBannerWarn, 3, 2);
        bf.Controls.Add(Lbl("CatNo/Name:"), 0, 3); bf.Controls.Add(_numGachaCatNo, 1, 3); bf.Controls.Add(_txtGachaCatName, 2, 3); bf.SetColumnSpan(_txtGachaCatName, 2);
        bf.Controls.Add(Lbl("P1/P10/PP:"), 0, 4);
        var pRow = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty, BackColor = AtelierPalette.CardIndigo };
        for (int c = 0; c < 3; c++) pRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
        pRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        pRow.Controls.Add(_numPrice1, 0, 0); pRow.Controls.Add(_numPrice10, 1, 0); pRow.Controls.Add(_numPriceP, 2, 0);
        bf.Controls.Add(pRow, 1, 4); bf.SetColumnSpan(pRow, 3);
        bf.Controls.Add(Lbl("PriceWthDF:"), 0, 5); bf.Controls.Add(_numPriceWthG, 1, 5);
        bf.Controls.Add(Lbl("MinGrd:"), 2, 5); bf.Controls.Add(_numMinGrade, 3, 5);
        var fRow = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = AtelierPalette.CardIndigo };
        fRow.Controls.AddRange([_chkTutOnly, _chkGachaEnabled]);
        bf.Controls.Add(Lbl("Flags:"), 0, 6); bf.Controls.Add(fRow, 1, 6); bf.SetColumnSpan(fRow, 2);
        var btnSaveBanner = MakeBtn("Save Banner", AtelierButtonStyle.GoldHero, S(116));
        btnSaveBanner.Dock = DockStyle.Fill;
        btnSaveBanner.Click += async (_, _) => await SaveBannerAsync();
        bf.Controls.Add(btnSaveBanner, 3, 6);

        // SellOptions mini-grid + inline bi-directional editor
        var soLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(S(8), 0, 0, 0), BackColor = AtelierPalette.CardIndigo };
        soLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        soLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));
        soLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(34)));
        _gridSellOpts = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(26) } };
        _gridSellOpts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SellID", Width = S(64) });
        _gridSellOpts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "WthDF", Width = S(66) });
        _gridSellOpts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Cost", Width = S(58) });
        _gridSellOpts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Lots", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridSellOpts.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _editSellOpts.Count) return;
            var s = _editSellOpts[e.RowIndex];
            e.Value = e.ColumnIndex switch { 0 => s.SellId, 1 => s.WealthDf, 2 => s.WealthCnt, 3 => s.LotCount, _ => string.Empty };
        };
        _gridSellOpts.SelectionChanged += (_, _) => SyncSellOptionEditor();

        var soEditRow = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1, Margin = new Padding(0, S(3), 0, 0), BackColor = AtelierPalette.CardIndigo };
        soEditRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(22)));
        soEditRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
        soEditRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(20)));
        soEditRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));
        soEditRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(18)));
        soEditRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26f));
        soEditRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _numSoWthDf = MakeNum(1, 99999, 1);
        _numSoCost = MakeNum(0, 999999, 300);
        _cmbSoLots = MakeDrop(["1", "10"]);
        soEditRow.Controls.Add(TinyLbl("W:"), 0, 0); soEditRow.Controls.Add(_numSoWthDf, 1, 0);
        soEditRow.Controls.Add(TinyLbl("C:"), 2, 0); soEditRow.Controls.Add(_numSoCost, 3, 0);
        soEditRow.Controls.Add(TinyLbl("L:"), 4, 0); soEditRow.Controls.Add(_cmbSoLots, 5, 0);

        var soBtns = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, S(4), 0, 0), BackColor = AtelierPalette.CardIndigo };
        var btnSoApply = MakeBtn("Apply", AtelierButtonStyle.GoldHero, S(68)); btnSoApply.Height = S(26);
        var btnSoAdd = MakeBtn("+ Opt", AtelierButtonStyle.Glass, S(66)); btnSoAdd.Height = S(26);
        var btnSoDel = MakeBtn("Del", AtelierButtonStyle.Subtle, S(54)); btnSoDel.Height = S(26);
        btnSoApply.Click += (_, _) => ApplySellOptionEditor();
        btnSoAdd.Click += (_, _) => AddSellOptionRow();
        btnSoDel.Click += (_, _) =>
        {
            if (_gridSellOpts.CurrentRow is { } r && r.Index >= 0 && r.Index < _editSellOpts.Count)
            {
                _editSellOpts.RemoveAt(r.Index);
                _gridSellOpts.RowCount = _editSellOpts.Count;
                _gridSellOpts.Invalidate();
                SyncSellOptionEditor();
            }
        };
        soBtns.Controls.AddRange([btnSoApply, btnSoAdd, btnSoDel]);
        soLay.Controls.Add(_gridSellOpts, 0, 0);
        soLay.Controls.Add(soEditRow, 0, 1);
        soLay.Controls.Add(soBtns, 0, 2);

        bSplit.Controls.Add(bf, 0, 0);
        bSplit.Controls.Add(soLay, 1, 0);
        bCard.Controls.Add(bSplit);

        // Pool Editor Card
        var pCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Gacha Pool Editor (Live Drop Rates)" };
        pCard.UpdatePadding();
        var pLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = AtelierPalette.CardIndigo };
        pLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44)));
        pLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        pLay.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pLay.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _rateBar = new AtelierRateBar { Dock = DockStyle.Fill, ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo };

        _gridPool = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(34) } };
        _repaintPool = GmUiPerf.CreateCoalescedRepaint(_gridPool);
        _gridPool.Columns.Add(new DataGridViewImageColumn { HeaderText = "", Width = S(38), ImageLayout = DataGridViewImageCellLayout.Zoom });
        _gridPool.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kind", Width = S(54) });
        _gridPool.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DF", Width = S(76) });
        _gridPool.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Name (EN / JP)", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridPool.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Wt", Width = S(46) });
        _gridPool.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Rate %", Width = S(62) });
        _gridPool.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Grd", Width = S(42) });
        _gridPool.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "PU", Width = S(36) });
        _gridPool.CellValueNeeded += OnPoolCellValueNeeded;
        _gridPool.SelectionChanged += (_, _) => SyncPoolEditor();

        var pEdit = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Padding = new Padding(0, S(6), 0, 0), BackColor = AtelierPalette.CardIndigo };
        _numPoolWeight = new AtelierNumericBox { Size = new Size(S(68), S(30)), ScalePx = _scalePx, Minimum = 1, Maximum = 99999, Value = 10, BackColor = AtelierPalette.CardIndigo };
        _numPoolGrade = new AtelierNumericBox { Size = new Size(S(56), S(30)), ScalePx = _scalePx, Minimum = 1, Maximum = 5, Value = 4, BackColor = AtelierPalette.CardIndigo };
        _numPoolLv = new AtelierNumericBox { Size = new Size(S(56), S(30)), ScalePx = _scalePx, Minimum = 1, Maximum = 99, Value = 1, BackColor = AtelierPalette.CardIndigo };
        _numPoolQty = new AtelierNumericBox { Size = new Size(S(60), S(30)), ScalePx = _scalePx, Minimum = 0, Maximum = 120, Value = 50, BackColor = AtelierPalette.CardIndigo };
        _numPoolTrait = new AtelierNumericBox { Size = new Size(S(80), S(30)), ScalePx = _scalePx, Minimum = 0, Maximum = 999999, Value = 0, BackColor = AtelierPalette.CardIndigo };
        _btnPoolPickTrait = MakeBtn("Trt...", AtelierButtonStyle.Glass, S(50)); _btnPoolPickTrait.Height = S(30);
        _btnPoolClearTrait = MakeBtn("Clr", AtelierButtonStyle.Subtle, S(40)); _btnPoolClearTrait.Height = S(30);
        _chkPoolPickup = new AtelierCheckBox { Text = "Pickup", Size = new Size(S(78), S(28)), ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo };
        _numPoolWeight.ValueChanged += (_, _) => ApplyPoolEditor();
        _numPoolGrade.ValueChanged += (_, _) => ApplyPoolEditor();
        _numPoolLv.ValueChanged += (_, _) => ApplyPoolEditor();
        _numPoolQty.ValueChanged += (_, _) => ApplyPoolEditor();
        _numPoolTrait.ValueChanged += (_, _) => ApplyPoolEditor();
        _chkPoolPickup.CheckedChanged += (_, _) => ApplyPoolEditor();
        _btnPoolPickTrait.Click += (_, _) => PickPoolTrait();
        _btnPoolClearTrait.Click += (_, _) => ClearPoolTrait();

        var btnAddChara = MakeBtn("+Chara", AtelierButtonStyle.Blue, S(64)); btnAddChara.Height = S(30);
        var btnAddItem = MakeBtn("+Item", AtelierButtonStyle.Blue, S(60)); btnAddItem.Height = S(30);
        var btnRemPool = MakeBtn("Del", AtelierButtonStyle.Glass, S(44)); btnRemPool.Height = S(30);
        var btnSavePool = MakeBtn("Save Pool", AtelierButtonStyle.GoldHero, S(90)); btnSavePool.Height = S(30);
        btnAddChara.Click += (_, _) => PickPoolEntry("chara");
        btnAddItem.Click += (_, _) => PickPoolEntry("item");
        btnRemPool.Click += (_, _) => RemoveSelectedPoolEntry();
        btnSavePool.Click += async (_, _) => await SavePoolAsync();

        pEdit.Controls.AddRange([
            TinyLbl("W:"), _numPoolWeight,
            TinyLbl("★:"), _numPoolGrade,
            TinyLbl("Lv:"), _numPoolLv,
            TinyLbl("Q:"), _numPoolQty,
            TinyLbl("TRT:"), _numPoolTrait,
            _btnPoolPickTrait, _btnPoolClearTrait,
            _chkPoolPickup,
            btnAddChara, btnAddItem, btnRemPool, btnSavePool
        ]);

        _lblPoolWarn = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            MaximumSize = new Size(S(880), 0),
            Padding = new Padding(0, S(2), 0, S(2)),
            ForeColor = AtelierPalette.Amber,
            Font = new Font(AtelierPalette.UiFamily, 7.9f, FontStyle.Bold),
            UseMnemonic = false,
            Visible = false
        };

        pLay.Controls.Add(_rateBar, 0, 0);
        pLay.Controls.Add(_gridPool, 0, 1);
        pLay.Controls.Add(pEdit, 0, 2);
        pLay.Controls.Add(_lblPoolWarn, 0, 3);
        pCard.Controls.Add(pLay);

        gRightLay.Controls.Add(bCard, 0, 0);
        gRightLay.Controls.Add(pCard, 0, 1);
        gachaSplit.Panel2.Controls.Add(gRightLay);
        tpGacha.Controls.Add(gachaSplit);

        _subTabs.TabPages.AddRange([tpShop, tpGacha]);
        Controls.Add(_subTabs);

        bool shopSplitReady = false;
        bool gachaSplitReady = false;
        void EnsureSplitters()
        {
            if (shopSplit.Width > S(700) && (!shopSplitReady || shopSplit.Width - shopSplit.SplitterDistance < S(420)))
            {
                shopSplit.Panel2MinSize = S(420);
                shopSplit.SplitterDistance = Math.Clamp(shopSplit.Width - S(568), S(360), shopSplit.Width - S(420));
                shopSplitReady = true;
            }
            if (tpGacha.Visible && gachaSplit.Width > S(700) && (!gachaSplitReady || gachaSplit.SplitterDistance < S(250)))
            {
                gachaSplit.Panel1MinSize = S(250);
                gachaSplit.SplitterDistance = Math.Clamp(S(292), S(250), gachaSplit.Width - S(500));
                gachaSplitReady = true;
            }
        }
        Resize += (_, _) => EnsureSplitters();
        VisibleChanged += (_, _) => EnsureSplitters();
        HandleCreated += (_, _) => EnsureSplitters();
        shopSplit.Resize += (_, _) => EnsureSplitters();
        gachaSplit.Resize += (_, _) => EnsureSplitters();
        tpGacha.VisibleChanged += (_, _) => BeginInvoke(EnsureSplitters);
        _subTabs.SelectedIndexChanged += (_, _) => BeginInvoke(EnsureSplitters);
        ApplyShopRewardKindConstraints(clearOther: false);
        ApplyShopLimitConstraints();
    }

    private Label Lbl(string t) => new() { Text = t, Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.2f), TextAlign = ContentAlignment.MiddleLeft };
    private Label TinyLbl(string t) => new() { Text = t, AutoSize = true, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 7.8f), Margin = new Padding(S(2), S(7), S(2), 0) };
    private AtelierNumericBox MakeNum(decimal min, decimal max, decimal val) => new() { Dock = DockStyle.Fill, ScalePx = _scalePx, Minimum = min, Maximum = max, Value = val, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, S(2), S(6), S(4)) };
    private AtelierTextBox MakeTxt(string ph) => new() { Dock = DockStyle.Fill, ScalePx = _scalePx, PlaceholderText = ph, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, S(2), S(6), S(4)) };
    private AtelierDropdown MakeDrop(string[] items) { var d = new AtelierDropdown { Dock = DockStyle.Fill, ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(0, S(2), S(6), S(4)) }; if (items.Length > 0) { d.Items.AddRange(items); d.SelectedIndex = 0; } return d; }
    private AtelierButton MakeBtn(string text, AtelierButtonStyle style, int w) => new() { Text = text, Style = style, Size = new Size(w, S(32)), CornerRadius = 15, Margin = new Padding(S(4), 0, 0, 0), Font = new Font(AtelierPalette.UiFamily, 8.2f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };

    public void SelectSubTab(int index)
    {
        if (index >= 0 && index < _subTabs.TabCount) _subTabs.SelectedIndex = index;
    }

    private static void SetNumSafe(AtelierNumericBox box, decimal value) =>
        box.Value = Math.Clamp(value, box.Minimum, box.Maximum);

    private bool IsEquipCatalogItem(int itemDf)
    {
        if (itemDf <= 0) return false;
        var cat = _getCatalog().FirstOrDefault(x => string.Equals(x.Kind, "item", StringComparison.OrdinalIgnoreCase) && x.Df == itemDf);
        return cat?.Extra?.IsEquip == true;
    }

    private void ApplyShopRewardKindConstraints(bool clearOther)
    {
        string kind = _cmbRewardKind.SelectedItem ?? "Item";
        bool isWealth = string.Equals(kind, "Wealth", StringComparison.OrdinalIgnoreCase);
        bool isItem = string.Equals(kind, "Item", StringComparison.OrdinalIgnoreCase);
        bool prevSync = _syncingShopEditor;
        _syncingShopEditor = true;
        try
        {
            if (isWealth)
            {
                if (clearOther)
                {
                    SetNumSafe(_numShopItemDf, 0);
                    SetNumSafe(_numShopCount, 0);
                    SetNumSafe(_numShopQty, 50);
                    SetNumSafe(_numShopQtExp, 0);
                }
                _numShopItemDf.Enabled = _numShopCount.Enabled = _numShopQty.Enabled = _numShopQtExp.Enabled = false;
                _numShopWthDf.Enabled = _numShopWthCnt.Enabled = true;
            }
            else if (isItem)
            {
                if (clearOther)
                {
                    SetNumSafe(_numShopWthDf, 0);
                    SetNumSafe(_numShopWthCnt, 0);
                    if (_numShopCount.Value < 1) SetNumSafe(_numShopCount, 1);
                }
                _numShopItemDf.Enabled = _numShopCount.Enabled = _numShopQty.Enabled = _numShopQtExp.Enabled = true;
                _numShopWthDf.Enabled = _numShopWthCnt.Enabled = false;
            }
            else
            {
                _numShopItemDf.Enabled = _numShopCount.Enabled = _numShopQty.Enabled = _numShopQtExp.Enabled = true;
                _numShopWthDf.Enabled = _numShopWthCnt.Enabled = true;
            }

            bool isEquip = !isWealth && IsEquipCatalogItem((int)_numShopItemDf.Value);
            _numShopQty.Maximum = isEquip ? 120 : 100;
            if (!isEquip && _numShopQty.Value > 100) SetNumSafe(_numShopQty, 100);
            UpdateShopQtyWarning();
        }
        finally { _syncingShopEditor = prevSync; }
    }

    private void UpdateShopQtyWarning()
    {
        bool isWealth = string.Equals(_cmbRewardKind.SelectedItem ?? "Item", "Wealth", StringComparison.OrdinalIgnoreCase);
        bool show = !isWealth && IsEquipCatalogItem((int)_numShopItemDf.Value) && _numShopQty.Value > 100;
        _lblShopWarn.Text = "⚠ Quality 101–120 (Limit Flood): Requires character Lv ≥ 50 to equip.";
        _lblShopWarn.Visible = show;
    }

    private void ApplyShopLimitConstraints()
    {
        bool isNone = string.Equals(_cmbLimitKind.SelectedItem ?? "None", "None", StringComparison.OrdinalIgnoreCase);
        bool prevSync = _syncingShopEditor;
        _syncingShopEditor = true;
        try
        {
            if (isNone)
            {
                _numLimitNum.Minimum = 0;
                SetNumSafe(_numLimitNum, 0);
                _numLimitNum.Enabled = false;
            }
            else
            {
                _numLimitNum.Enabled = true;
                _numLimitNum.Minimum = 1;
                if (_numLimitNum.Value < 1) SetNumSafe(_numLimitNum, 1);
            }
        }
        finally { _syncingShopEditor = prevSync; }
    }

    public void PrefillShopFromCatalog(GmCatalogItem cat)
    {
        SelectSubTab(0);
        PrepareNewShopItem();
        _syncingShopEditor = true;
        try
        {
            if (cat.Kind == "wealth")
            {
                _cmbRewardKind.SelectedItem = "Wealth";
                SetNumSafe(_numShopItemDf, 0);
                SetNumSafe(_numShopCount, 0);
                SetNumSafe(_numShopQty, 50);
                SetNumSafe(_numShopWthDf, cat.Df);
                SetNumSafe(_numShopWthCnt, 1);
            }
            else
            {
                _cmbRewardKind.SelectedItem = "Item";
                SetNumSafe(_numShopItemDf, cat.Df);
                SetNumSafe(_numShopCount, 1);
                SetNumSafe(_numShopWthDf, 0);
                SetNumSafe(_numShopWthCnt, 0);
            }
            SetNumSafe(_numShopIcon, 0);
            _txtShopName.Text = string.Empty;
            _txtShopKana.Text = string.Empty;
            _txtShopDesc.Text = string.Empty;
            SetNumSafe(_numShopQtExp, -1);
        }
        finally { _syncingShopEditor = false; }
        ApplyShopRewardKindConstraints(clearOther: false);
        ApplyShopLimitConstraints();
        UpdateShopPreviewIcon();
        _setStatus($"Drafted new Shop entry for {cat.NameEn} ({cat.Df}) with Auto-Fill enabled.", false);
    }

    public void AddPoolEntryFromCatalog(GmCatalogItem cat)
    {
        SelectSubTab(1);
        if (string.Equals(cat.Kind, "chara", StringComparison.OrdinalIgnoreCase))
        {
            if (cat.Extra?.GachaRecruitable != true)
            {
                _setStatus($"Character {cat.NameEn} ({cat.Df}) is not Gacha-recruitable (Hero/Story excluded).", true);
                return;
            }
            _editPool.Add(new GmGachaPoolEntry
            {
                EntryKind = "Chara",
                ItemDf = cat.Df,
                NameEn = cat.NameEn,
                NameJp = cat.NameJp,
                Weight = 10,
                Grade = Math.Clamp(cat.Extra?.Rarity > 0 ? cat.Extra.Rarity : 3, 2, 5),
                Lv = 1,
                Qty = 0,
                QtExp = 0,
                TraitId = 0
            });
        }
        else if (string.Equals(cat.Kind, "item", StringComparison.OrdinalIgnoreCase))
        {
            if (cat.Extra?.IsEquip != true)
            {
                _setStatus($"Item {cat.NameEn} ({cat.Df}) is not Equipment (CATEG 20..49) — rejected to prevent client NRE.", true);
                return;
            }
            _editPool.Add(new GmGachaPoolEntry
            {
                EntryKind = "Item",
                ItemDf = cat.Df,
                NameEn = cat.NameEn,
                NameJp = cat.NameJp,
                Weight = 10,
                Grade = Math.Clamp(cat.Extra?.Rarity > 0 ? cat.Extra.Rarity : 3, 1, 5),
                Lv = 1,
                Qty = 50,
                QtExp = 0,
                TraitId = 0
            });
        }
        else
        {
            _setStatus("Only Gacha-recruitable Characters and Equipment Items can be added to Gacha pools.", true);
            return;
        }
        RefreshPoolGrid();
        _setStatus($"Added {cat.NameEn} ({cat.Df}) to Gacha draft pool — click 'Save Pool' to persist.", false);
    }

    public void FocusShopDf(int shopDf)
    {
        SelectSubTab(0);
        _cmbShopTab.SelectedIndex = 0;
        ApplyShopFilter();
        int idx = _shownShop.FindIndex(x => x.ShopDf == shopDf);
        if (idx >= 0)
        {
            _gridShop.ClearSelection();
            _gridShop.Rows[idx].Selected = true;
            _gridShop.CurrentCell = _gridShop.Rows[idx].Cells[1];
            BindSelectedShopItem();
        }
    }

    public void FocusGachaDf(int gachaDf)
    {
        SelectSubTab(1);
        int idx = _banners.FindIndex(b => b.GachaDf == gachaDf);
        if (idx >= 0)
        {
            _gridBanners.ClearSelection();
            _gridBanners.Rows[idx].Selected = true;
            _gridBanners.CurrentCell = _gridBanners.Rows[idx].Cells[0];
            BindSelectedBanner();
        }
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        try
        {
            var shopTask = _api.GetShopAsync(ct);
            var gachaTask = _api.GetGachaAsync(ct);
            await Task.WhenAll(shopTask, gachaTask);

            _shopCats = shopTask.Result.Categories ?? [];
            _allShop = shopTask.Result.Items ?? [];
            var prevTab = _cmbShopTab.SelectedIndex;
            _cmbShopTab.Items.Clear();
            _cmbShopTab.Items.Add("All Tabs (1..12)");
            foreach (var c in _shopCats)
                _cmbShopTab.Items.Add($"{c.No}. {c.NameEn} ({c.NameJp}) [{c.ItemCount}]");
            _cmbShopTab.SelectedIndex = Math.Clamp(prevTab, 0, Math.Max(0, _cmbShopTab.Items.Count - 1));
            ApplyShopFilter();

            _banners = gachaTask.Result.Banners ?? [];
            _pools = gachaTask.Result.PoolsByGachaDf ?? new(StringComparer.Ordinal);
            _availBanners = gachaTask.Result.AvailableBanners ?? [];

            _cmbBannerImg.Items.Clear();
            foreach (var ab in _availBanners)
                _cmbBannerImg.Items.Add($"{(ab.Servable ? "✓ " : "⚠ ")}{ab.Name}");

            _gridBanners.RowCount = _banners.Count;
            if (_banners.Count > 0 && _gridBanners.CurrentRow is null)
            {
                _gridBanners.Rows[0].Selected = true;
                _gridBanners.CurrentCell = _gridBanners.Rows[0].Cells[0];
            }
            _gridBanners.Invalidate();
            BindSelectedBanner();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
        catch (OperationCanceledException) { }
    }

    private void ApplyShopFilter()
    {
        int tabIdx = _cmbShopTab.SelectedIndex;
        int categNo = tabIdx > 0 && tabIdx <= _shopCats.Count ? _shopCats[tabIdx - 1].No : 0;
        _shownShop = categNo == 0 ? [.. _allShop] : _allShop.Where(x => x.CategNo == categNo).ToList();
        _gridShop.RowCount = _shownShop.Count;
        if (_shownShop.Count > 0)
        {
            _gridShop.ClearSelection();
            _gridShop.Rows[0].Selected = true;
            _gridShop.CurrentCell = _gridShop.Rows[0].Cells[1];
        }
        _gridShop.Invalidate();
        BindSelectedShopItem();
    }

    private void BindSelectedShopItem()
    {
        if (_gridShop.CurrentRow is null) return;
        int idx = _gridShop.CurrentRow.Index;
        if (idx < 0 || idx >= _shownShop.Count) return;
        var it = _shownShop[idx];
        _shopIsNew = false;
        _syncingShopEditor = true;
        try
        {
            SetNumSafe(_numShopDf, it.ShopDf);
            _cmbShopCateg.SelectedIndex = Math.Clamp(it.CategNo - 1, 0, 11);
            _cmbRewardKind.SelectedItem = it.RewardKind;
            SetNumSafe(_numShopItemDf, it.ItemDf);
            SetNumSafe(_numShopWthDf, it.RewardWealthDf);
            SetNumSafe(_numShopWthCnt, it.RewardWealthCnt);
            SetNumSafe(_numShopIcon, it.Icon);
            _txtShopName.Text = it.Name;
            _txtShopKana.Text = it.Kana;
            _txtShopDesc.Text = it.Desc;
            SetNumSafe(_numShopCount, it.Count);
            _numShopQty.Maximum = IsEquipCatalogItem(it.ItemDf) ? 120 : 100;
            SetNumSafe(_numShopQty, it.Qty);
            SetNumSafe(_numShopQtExp, it.QtExp);
            SetNumSafe(_numPriceWthDf, it.PriceWealthDf);
            SetNumSafe(_numPriceAmt, it.PriceAmount);
            _cmbLimitKind.SelectedItem = it.LimitKind;
            _numLimitNum.Minimum = 0;
            SetNumSafe(_numLimitNum, it.LimitNum);
            SetNumSafe(_numReqEvent, it.RequiredEventId);
            _chkShopEnabled.Checked = it.Enabled;
        }
        finally { _syncingShopEditor = false; }
        ApplyShopRewardKindConstraints(clearOther: false);
        ApplyShopLimitConstraints();
        UpdateShopPreviewIcon();
    }

    private void UpdateShopPreviewIcon()
    {
        string kind = _cmbRewardKind.SelectedItem == "Wealth" ? "wealth" : "item";
        int df = kind == "wealth" ? (int)_numShopWthDf.Value : (int)_numShopItemDf.Value;
        _picShopIcon.Image = _icons.GetOrQueue(kind, df, () => { if (!IsDisposed && IsHandleCreated) try { BeginInvoke(() => { if (!IsDisposed) _picShopIcon.Image = _icons.TryGetCached(kind, df) ?? _icons.GetPlaceholder(kind); }); } catch { } });
    }

    private void PrepareNewShopItem()
    {
        _shopIsNew = true;
        int categ = Math.Clamp(_cmbShopTab.SelectedIndex > 0 ? _shopCats[_cmbShopTab.SelectedIndex - 1].No : 2, 1, 12);
        var inCat = _allShop.Where(x => x.CategNo == categ).Select(x => x.ShopDf).ToList();
        int suggest = inCat.Count > 0 ? inCat.Max() + 1 : categ * 100 + 1;
        while (_allShop.Any(x => x.ShopDf == suggest)) suggest++;
        _syncingShopEditor = true;
        try
        {
            SetNumSafe(_numShopDf, suggest);
            _cmbShopCateg.SelectedIndex = categ - 1;
            SetNumSafe(_numShopIcon, 0);
            _txtShopName.Text = string.Empty;
            _txtShopKana.Text = string.Empty;
            _txtShopDesc.Text = string.Empty;
            SetNumSafe(_numShopQtExp, -1);
        }
        finally { _syncingShopEditor = false; }
        ApplyShopRewardKindConstraints(clearOther: false);
        ApplyShopLimitConstraints();
        _setStatus($"Prepared new ShopDF {suggest} (leave Name/Desc/Icon=0/QtExp=-1 for Auto-Fill).", false);
    }

    private void DuplicateShopItem()
    {
        PrepareNewShopItem();
        _setStatus($"Duplicated current entry as new ShopDF {(int)_numShopDf.Value}.", false);
    }

    private void PickShopCatalogItem()
    {
        var eligible = _getCatalog().Where(x => x.Kind is "item" or "wealth").ToList();
        using var dlg = new AtelierItemPickerDialog(_scalePx, _icons, eligible, "item", true, "Pick Shop Item or Wealth");
        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedItem is not null)
        {
            var sel = dlg.SelectedItem;
            _syncingShopEditor = true;
            try
            {
                if (sel.Kind == "wealth")
                {
                    _cmbRewardKind.SelectedItem = "Wealth";
                    SetNumSafe(_numShopWthDf, sel.Df);
                    SetNumSafe(_numShopWthCnt, Math.Max(1, _numShopWthCnt.Value));
                }
                else
                {
                    _cmbRewardKind.SelectedItem = "Item";
                    SetNumSafe(_numShopItemDf, sel.Df);
                }
            }
            finally { _syncingShopEditor = false; }
            ApplyShopRewardKindConstraints(clearOther: true);
            UpdateShopPreviewIcon();
        }
    }

    private async Task SaveShopItemAsync()
    {
        var req = new GmShopSaveRequest
        {
            IsNew = _shopIsNew,
            ShopDf = (int)_numShopDf.Value,
            CategNo = _cmbShopCateg.SelectedIndex + 1,
            RewardKind = _cmbRewardKind.SelectedItem ?? "Item",
            ItemDf = (int)_numShopItemDf.Value,
            RewardWealthDf = (int)_numShopWthDf.Value,
            RewardWealthCnt = (int)_numShopWthCnt.Value,
            Icon = (int)_numShopIcon.Value,
            Name = _txtShopName.Text.Trim(),
            Kana = _txtShopKana.Text.Trim(),
            Desc = _txtShopDesc.Text.Trim(),
            Count = (int)_numShopCount.Value,
            Qty = (int)_numShopQty.Value,
            QtExp = (int)_numShopQtExp.Value,
            PriceWealthDf = (int)_numPriceWthDf.Value,
            PriceAmount = (int)_numPriceAmt.Value,
            LimitKind = _cmbLimitKind.SelectedItem ?? "None",
            LimitNum = (int)_numLimitNum.Value,
            RequiredEventId = (int)_numReqEvent.Value,
            Enabled = _chkShopEnabled.Checked
        };
        try
        {
            var res = await _api.SaveShopItemAsync(req);
            _setStatus($"Saved ShopDF {res.ShopDf} — Backup: {res.BackupFile} — Reload #{res.ReloadCount} OK.", false);
            await RefreshAsync();
        }
        catch (GmApiException ex)
        {
            _setStatus(ex.Message, true);
            MessageBox.Show(this, ex.Message, "Save Shop Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task DeleteShopItemAsync()
    {
        int df = (int)_numShopDf.Value;
        if (MessageBox.Show(this, $"Delete ShopDF {df} from ShopCatalog.csv?", "Delete Shop Item", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try
        {
            var res = await _api.DeleteShopItemAsync(df);
            _setStatus($"Deleted ShopDF {df} — Reload #{res.ReloadCount} OK.", false);
            await RefreshAsync();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private void BindSelectedBanner()
    {
        if (_gridBanners.CurrentRow is null) return;
        int idx = _gridBanners.CurrentRow.Index;
        if (idx < 0 || idx >= _banners.Count) return;
        var b = _banners[idx];
        _selectedBanner = b;
        _gachaIsNew = false;
        bool isProtected = b.GachaDf == 10000;
        _btnDeleteBanner.Enabled = !isProtected;
        _syncingSellEditor = true;
        try
        {
            SetNumSafe(_numGachaDf, b.GachaDf);
            SetNumSafe(_numDispOrder, int.TryParse(b.DispOrder, out var dispOrd) ? dispOrd : 1);
            _txtGachaName.Text = b.Name;
            _txtGachaDesc.Text = b.Desc;
            SetNumSafe(_numGachaCatNo, b.CategoryNo);
            _txtGachaCatName.Text = b.CategoryName;
            SetNumSafe(_numPriceWthG, b.PriceWealthDf);
            SetNumSafe(_numPrice1, b.Price1);
            SetNumSafe(_numPrice10, b.Price10);
            SetNumSafe(_numPriceP, b.PriceP);
            SetNumSafe(_numMinGrade, b.GuaranteedMinGrade);
            _chkTutOnly.Checked = b.TutorialOnly;
            _chkTutOnly.Enabled = !isProtected;
            _chkGachaEnabled.Checked = b.Enabled;
            _chkGachaEnabled.Enabled = !isProtected;

            int bIdx = _availBanners.FindIndex(x => string.Equals(x.Name, b.BannerImg, StringComparison.OrdinalIgnoreCase));
            if (bIdx >= 0)
            {
                _unboundBannerImg = null;
                _cmbBannerImg.SelectedIndex = bIdx;
            }
            else
            {
                _unboundBannerImg = b.BannerImg;
                _cmbBannerImg.SelectedIndex = -1;
            }
        }
        finally { _syncingSellEditor = false; }

        UpdateBannerWarning();

        _editSellOpts = b.SellOptions.Select(s => new GmGachaSellOption { SellId = s.SellId, SellGrpId = s.SellGrpId, WealthDf = s.WealthDf, WealthCnt = s.WealthCnt, LotCount = s.LotCount }).ToList();
        _gridSellOpts.RowCount = _editSellOpts.Count;
        if (_editSellOpts.Count > 0)
        {
            _gridSellOpts.ClearSelection();
            _gridSellOpts.Rows[0].Selected = true;
            _gridSellOpts.CurrentCell = _gridSellOpts.Rows[0].Cells[0];
        }
        _gridSellOpts.Invalidate();
        SyncSellOptionEditor();

        var key = b.GachaDf.ToString();
        _editPool = _pools.TryGetValue(key, out var list)
            ? list.Select(p => new GmGachaPoolEntry { ItemDf = p.ItemDf, Weight = p.Weight, Qty = p.Qty, QtExp = p.QtExp, Grade = p.Grade, Lv = p.Lv, TraitId = p.TraitId, IsPickup = p.IsPickup, EntryKind = p.EntryKind, NameEn = p.NameEn, NameJp = p.NameJp }).ToList()
            : [];
        RefreshPoolGrid();
    }

    private void SyncSellOptionEditor()
    {
        if (_syncingSellEditor) return;
        _syncingSellEditor = true;
        try
        {
            int idx = _gridSellOpts.CurrentRow?.Index ?? -1;
            if (idx < 0 || idx >= _editSellOpts.Count)
            {
                _numSoWthDf.Enabled = _numSoCost.Enabled = _cmbSoLots.Enabled = false;
                return;
            }
            var s = _editSellOpts[idx];
            _numSoWthDf.Enabled = _numSoCost.Enabled = _cmbSoLots.Enabled = true;
            SetNumSafe(_numSoWthDf, s.WealthDf);
            SetNumSafe(_numSoCost, s.WealthCnt);
            _cmbSoLots.SelectedItem = s.LotCount == 10 ? "10" : "1";
        }
        finally { _syncingSellEditor = false; }
    }

    private void ApplySellOptionEditor()
    {
        int idx = _gridSellOpts.CurrentRow?.Index ?? -1;
        if (idx < 0 || idx >= _editSellOpts.Count) return;
        var s = _editSellOpts[idx];
        s.WealthDf = (int)_numSoWthDf.Value;
        s.WealthCnt = (int)_numSoCost.Value;
        s.LotCount = _cmbSoLots.SelectedItem == "10" ? 10 : 1;
        _gridSellOpts.InvalidateRow(idx);
        SyncPricesFromSellOptions();
    }

    private void AddSellOptionRow()
    {
        int lot = _editSellOpts.Any(x => x.LotCount == 1) && !_editSellOpts.Any(x => x.LotCount == 10) ? 10 : 1;
        var baseId = (int)_numGachaDf.Value * 10 + _editSellOpts.Count + 1;
        _editSellOpts.Add(new GmGachaSellOption
        {
            SellId = baseId,
            SellGrpId = baseId,
            WealthDf = (int)_numPriceWthG.Value,
            WealthCnt = lot == 10 ? (int)_numPrice10.Value : (int)_numPrice1.Value,
            LotCount = lot
        });
        _gridSellOpts.RowCount = _editSellOpts.Count;
        _gridSellOpts.ClearSelection();
        _gridSellOpts.Rows[^1].Selected = true;
        _gridSellOpts.CurrentCell = _gridSellOpts.Rows[^1].Cells[0];
        _gridSellOpts.Invalidate();
        SyncSellOptionEditor();
    }

    private void SyncPricesFromSellOptions()
    {
        bool prev = _syncingSellEditor;
        _syncingSellEditor = true;
        try
        {
            int priceWth = (int)_numPriceWthG.Value;
            var s1 = _editSellOpts.FirstOrDefault(x => x.LotCount == 1 && x.WealthDf == priceWth);
            if (s1 is not null) SetNumSafe(_numPrice1, s1.WealthCnt);
            var s10 = _editSellOpts.FirstOrDefault(x => x.LotCount == 10 && x.WealthDf == priceWth);
            if (s10 is not null) SetNumSafe(_numPrice10, s10.WealthCnt);
        }
        finally { _syncingSellEditor = prev; }
    }

    private void SyncSellOptionCostFromPrice(int lotCount, int cost)
    {
        if (_syncingSellEditor) return;
        int priceWth = (int)_numPriceWthG.Value;
        int idx = _editSellOpts.FindIndex(x => x.LotCount == lotCount && x.WealthDf == priceWth);
        if (idx < 0) return;
        _editSellOpts[idx].WealthCnt = cost;
        _gridSellOpts.InvalidateRow(idx);
        if (_gridSellOpts.CurrentRow?.Index == idx)
        {
            _syncingSellEditor = true;
            try { SetNumSafe(_numSoCost, cost); }
            finally { _syncingSellEditor = false; }
        }
    }

    private void UpdateBannerWarning()
    {
        int idx = _cmbBannerImg.SelectedIndex;
        if (idx >= 0 && idx < _availBanners.Count)
        {
            var ab = _availBanners[idx];
            _lblBannerWarn.Text = ab.Servable ? "✓ Servable" : "⚠ Unserved bundle";
            _lblBannerWarn.ForeColor = ab.Servable ? AtelierPalette.EmeraldBright : AtelierPalette.Amber;
        }
        else if (!string.IsNullOrWhiteSpace(_unboundBannerImg))
        {
            _lblBannerWarn.Text = "⚠ Custom/unlisted";
            _lblBannerWarn.ForeColor = AtelierPalette.Amber;
        }
        else
        {
            _lblBannerWarn.Text = string.Empty;
        }
    }

    private void PrepareNewBanner()
    {
        _selectedBanner = null;
        _unboundBannerImg = null;
        _gachaIsNew = true;
        int nextDf = _banners.Count > 0 ? Math.Max(20001, _banners.Max(b => b.GachaDf) + 1) : 20001;
        SetNumSafe(_numGachaDf, nextDf);
        _txtGachaName.Text = $"Custom Banner {nextDf}";
        _txtGachaDesc.Text = "Custom banner created in Atelier GM Console.";
        _chkTutOnly.Enabled = _chkGachaEnabled.Enabled = _btnDeleteBanner.Enabled = true;
        _chkTutOnly.Checked = false;
        _chkGachaEnabled.Checked = true;
        int defIdx = _availBanners.FindIndex(x => string.Equals(x.Name, "banner_gacha_event_tutorial", StringComparison.OrdinalIgnoreCase));
        _cmbBannerImg.SelectedIndex = defIdx >= 0 ? defIdx : (_availBanners.Count > 0 ? 0 : -1);
        UpdateBannerWarning();
        _editSellOpts = [new GmGachaSellOption { SellId = nextDf * 10 + 1, SellGrpId = nextDf * 10 + 1, WealthDf = (int)_numPriceWthG.Value, WealthCnt = 300, LotCount = 1 }];
        _gridSellOpts.RowCount = _editSellOpts.Count;
        _gridSellOpts.ClearSelection();
        _gridSellOpts.Rows[0].Selected = true;
        _gridSellOpts.CurrentCell = _gridSellOpts.Rows[0].Cells[0];
        _gridSellOpts.Invalidate();
        SyncSellOptionEditor();
        _editPool = [];
        RefreshPoolGrid();
        _setStatus($"Prepared new Gacha banner {nextDf}.", false);
    }

    private async Task SaveBannerAsync()
    {
        var existing = !_gachaIsNew && _selectedBanner is not null && _selectedBanner.GachaDf == (int)_numGachaDf.Value
            ? _selectedBanner
            : null;
        int bIdx = _cmbBannerImg.SelectedIndex;
        string bannerImg = bIdx >= 0 && bIdx < _availBanners.Count
            ? _availBanners[bIdx].Name
            : (!string.IsNullOrWhiteSpace(_unboundBannerImg) ? _unboundBannerImg : "banner_gacha_event_tutorial");
        var firstSell = _editSellOpts.FirstOrDefault() ?? new GmGachaSellOption { SellId = (int)_numGachaDf.Value * 10 + 1, SellGrpId = (int)_numGachaDf.Value, WealthDf = 1, WealthCnt = 300, LotCount = 1 };
        var req = new GmGachaBannerSaveRequest
        {
            IsNew = _gachaIsNew,
            GachaDf = (int)_numGachaDf.Value,
            CategoryNo = (int)_numGachaCatNo.Value,
            CategoryName = _txtGachaCatName.Text.Trim(),
            Categ = existing?.Categ ?? 1,
            Icon = existing?.Icon ?? 1,
            Name = _txtGachaName.Text.Trim(),
            Desc = _txtGachaDesc.Text.Trim(),
            BannerImg = bannerImg,
            Img = !string.IsNullOrWhiteSpace(existing?.Img) ? existing.Img : "banner_shop_event_S_00004",
            PriceWealthDf = (int)_numPriceWthG.Value,
            Price1 = (int)_numPrice1.Value,
            Price10 = (int)_numPrice10.Value,
            PriceP = (int)_numPriceP.Value,
            SellId = existing is not null && existing.SellId > 0 ? existing.SellId : firstSell.SellId,
            SellGrpId = existing is not null && existing.SellGrpId > 0 ? existing.SellGrpId : (int)_numGachaDf.Value,
            LotCount = existing is not null && existing.LotCount > 0 ? existing.LotCount : firstSell.LotCount,
            DispOrder = ((int)_numDispOrder.Value).ToString(System.Globalization.CultureInfo.InvariantCulture),
            SellOptions = _editSellOpts,
            TutorialOnly = _chkTutOnly.Checked,
            Enabled = _chkGachaEnabled.Checked,
            GuaranteedMinGrade = (int)_numMinGrade.Value
        };
        try
        {
            var res = await _api.SaveGachaBannerAsync(req);
            var warn = res.Warnings.Count > 0 ? $" [WARN: {string.Join(" | ", res.Warnings)}]" : string.Empty;
            _setStatus($"Saved Gacha banner {res.GachaDf} — Reload #{res.ReloadCount} OK.{warn}", res.Warnings.Count > 0);
            await RefreshAsync();
        }
        catch (GmApiException ex)
        {
            _setStatus(ex.Message, true);
            MessageBox.Show(this, ex.Message, "Save Banner Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task DeleteBannerAsync()
    {
        int df = (int)_numGachaDf.Value;
        if (df == 10000) { _setStatus("Tutorial banner 10000 is protected.", true); return; }
        if (MessageBox.Show(this, $"Delete Gacha banner {df} and its pool rows?", "Delete Banner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try
        {
            var res = await _api.DeleteGachaBannerAsync(df, deletePool: true);
            _setStatus($"Deleted Gacha banner {df} — Reload #{res.ReloadCount} OK.", false);
            await RefreshAsync();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private void PickPoolEntry(string kind)
    {
        var eligible = string.Equals(kind, "chara", StringComparison.OrdinalIgnoreCase)
            ? _getCatalog().Where(x => string.Equals(x.Kind, "chara", StringComparison.OrdinalIgnoreCase) && x.Extra?.GachaRecruitable == true).ToList()
            : _getCatalog().Where(x => string.Equals(x.Kind, "item", StringComparison.OrdinalIgnoreCase) && x.Extra?.IsEquip == true).ToList();
        var title = kind == "chara"
            ? "Add Gacha-Recruitable Character (37 OG)"
            : "Add Equipment Item to Pool (CATEG 20..49)";
        using var dlg = new AtelierItemPickerDialog(_scalePx, _icons, eligible, kind, false, title);
        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedItem is not null)
            AddPoolEntryFromCatalog(dlg.SelectedItem);
    }

    private void PickPoolTrait()
    {
        if (_gridPool.CurrentRow is null) return;
        int idx = _gridPool.CurrentRow.Index;
        if (idx < 0 || idx >= _editPool.Count) return;
        var p = _editPool[idx];
        if (string.Equals(p.EntryKind, "Chara", StringComparison.OrdinalIgnoreCase)) return;
        var traits = _getCatalog()
            .Where(x => string.Equals(x.Kind, "trait", StringComparison.OrdinalIgnoreCase) && x.Extra?.InventoryKind == 0)
            .ToList();
        using var dlg = new AtelierItemPickerDialog(_scalePx, _icons, traits, "trait", false, "Pick Equip Trait (invKind=0)");
        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedItem is not null)
        {
            p.TraitId = dlg.SelectedItem.Df;
            SetNumSafe(_numPoolTrait, p.TraitId);
            ApplyPoolEditor();
        }
    }

    private void ClearPoolTrait()
    {
        if (_gridPool.CurrentRow is null) return;
        int idx = _gridPool.CurrentRow.Index;
        if (idx < 0 || idx >= _editPool.Count) return;
        var p = _editPool[idx];
        if (string.Equals(p.EntryKind, "Chara", StringComparison.OrdinalIgnoreCase)) return;
        p.TraitId = 0;
        SetNumSafe(_numPoolTrait, 0);
        ApplyPoolEditor();
    }

    private void RemoveSelectedPoolEntry()
    {
        if (_gridPool.CurrentRow is null) return;
        int idx = _gridPool.CurrentRow.Index;
        if (idx >= 0 && idx < _editPool.Count)
        {
            _editPool.RemoveAt(idx);
            RefreshPoolGrid();
        }
    }

    private void RefreshPoolGrid()
    {
        double totalW = _editPool.Sum(x => Math.Max(0, x.Weight));
        foreach (var e in _editPool)
            e.RatePct = totalW > 0 ? e.Weight * 100.0 / totalW : 0;
        _rateBar.SetRates(_editPool);
        _gridPool.RowCount = _editPool.Count;
        _gridPool.Invalidate();
        SyncPoolEditor();
    }

    private void SyncPoolEditor()
    {
        _syncingPoolEditor = true;
        try
        {
            if (_gridPool.CurrentRow is null || _gridPool.CurrentRow.Index < 0 || _gridPool.CurrentRow.Index >= _editPool.Count)
            {
                _numPoolWeight.Enabled = _numPoolGrade.Enabled = _numPoolLv.Enabled = _numPoolQty.Enabled = _numPoolTrait.Enabled = false;
                _btnPoolPickTrait.Enabled = _btnPoolClearTrait.Enabled = _chkPoolPickup.Enabled = false;
                _lblPoolWarn.Visible = false;
                return;
            }
            var p = _editPool[_gridPool.CurrentRow.Index];
            bool isChara = string.Equals(p.EntryKind, "Chara", StringComparison.OrdinalIgnoreCase);
            _numPoolWeight.Enabled = _numPoolGrade.Enabled = _numPoolLv.Enabled = _chkPoolPickup.Enabled = true;
            SetNumSafe(_numPoolWeight, p.Weight);
            _numPoolGrade.Minimum = isChara ? 2 : 1;
            _numPoolGrade.Maximum = 5;
            SetNumSafe(_numPoolGrade, p.Grade);
            SetNumSafe(_numPoolLv, p.Lv);
            if (isChara)
            {
                _numPoolQty.Enabled = _numPoolTrait.Enabled = _btnPoolPickTrait.Enabled = _btnPoolClearTrait.Enabled = false;
                _numPoolQty.Minimum = 0;
                SetNumSafe(_numPoolQty, 0);
                SetNumSafe(_numPoolTrait, 0);
            }
            else
            {
                _numPoolQty.Enabled = _numPoolTrait.Enabled = _btnPoolPickTrait.Enabled = true;
                _numPoolQty.Minimum = 1;
                _numPoolQty.Maximum = 120;
                SetNumSafe(_numPoolQty, p.Qty <= 0 ? 50 : p.Qty);
                SetNumSafe(_numPoolTrait, p.TraitId);
                _btnPoolClearTrait.Enabled = p.TraitId > 0;
            }
            _chkPoolPickup.Checked = p.IsPickup;
            UpdatePoolQtyWarning();
        }
        finally { _syncingPoolEditor = false; }
    }

    private void ApplyPoolEditor()
    {
        if (_syncingPoolEditor || _gridPool.CurrentRow is null) return;
        int idx = _gridPool.CurrentRow.Index;
        if (idx < 0 || idx >= _editPool.Count) return;
        var p = _editPool[idx];
        bool isChara = string.Equals(p.EntryKind, "Chara", StringComparison.OrdinalIgnoreCase);
        int prevQty = p.Qty;
        p.Weight = (int)_numPoolWeight.Value;
        p.Grade = (int)_numPoolGrade.Value;
        p.Lv = (int)_numPoolLv.Value;
        if (isChara)
        {
            p.Qty = 0;
            p.TraitId = 0;
            p.QtExp = 0;
        }
        else
        {
            p.Qty = (int)_numPoolQty.Value;
            if (p.Qty != prevQty) p.QtExp = 0; // Server auto-computes QtExp for changed Qty
            p.TraitId = (int)_numPoolTrait.Value;
            _btnPoolClearTrait.Enabled = p.TraitId > 0;
        }
        p.IsPickup = _chkPoolPickup.Checked;
        UpdatePoolQtyWarning();
        RefreshPoolGrid();
    }

    private void UpdatePoolQtyWarning()
    {
        bool show = _editPool.Any(e => !string.Equals(e.EntryKind, "Chara", StringComparison.OrdinalIgnoreCase) && e.Qty > 100);
        _lblPoolWarn.Text = "⚠ Quality 101–120 (Limit Flood): Requires character Lv ≥ 50 to equip.";
        _lblPoolWarn.Visible = show;
    }

    private async Task SavePoolAsync()
    {
        int df = (int)_numGachaDf.Value;
        var req = new GmGachaPoolSaveRequest
        {
            GachaDf = df,
            Entries = _editPool.Select(p => new GmGachaPoolEntryDto
            {
                ItemDf = p.ItemDf,
                Weight = p.Weight,
                Qty = p.Qty,
                QtExp = p.QtExp,
                Grade = p.Grade,
                Lv = p.Lv,
                TraitId = p.TraitId,
                IsPickup = p.IsPickup,
                EntryKind = p.EntryKind
            }).ToList()
        };
        try
        {
            var res = await _api.SaveGachaPoolAsync(req);
            _setStatus($"Saved Gacha {df} pool ({res.EntryCount} entries, total wt={res.TotalWeight}) — Reload #{res.ReloadCount} OK.", false);
            await RefreshAsync();
        }
        catch (GmApiException ex)
        {
            _setStatus(ex.Message, true);
            MessageBox.Show(this, ex.Message, "Save Pool Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnShopCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _shownShop.Count) return;
        var it = _shownShop[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => _icons.GetOrQueue(it.ResolvedIconKind, it.ResolvedIconDf, _repaintShop),
            1 => it.ShopDf,
            2 => it.CategNo,
            3 => string.IsNullOrWhiteSpace(it.ResolvedNameEn) ? it.ResolvedNameJp : $"{it.ResolvedNameEn} ({it.ResolvedNameJp})",
            4 => it.PriceAmount,
            5 => it.Enabled ? "✓" : "—",
            _ => string.Empty
        };
    }

    private void OnBannerCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _banners.Count) return;
        var b = _banners[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => b.GachaDf,
            1 => b.GachaDf == 10000 ? $"🔒 {b.Name}" : b.Name,
            2 => b.Enabled ? "✓" : "—",
            _ => string.Empty
        };
    }

    private void OnPoolCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _editPool.Count) return;
        var p = _editPool[e.RowIndex];
        var iconKind = string.Equals(p.EntryKind, "Chara", StringComparison.OrdinalIgnoreCase) ? "chara" : "item";
        e.Value = e.ColumnIndex switch
        {
            0 => _icons.GetOrQueue(iconKind, p.ItemDf, _repaintPool),
            1 => p.EntryKind,
            2 => p.ItemDf,
            3 => string.IsNullOrWhiteSpace(p.NameEn) ? p.NameJp : $"{p.NameEn} ({p.NameJp})",
            4 => p.Weight,
            5 => $"{p.RatePct:0.00}%",
            6 => $"{p.Grade}★",
            7 => p.IsPickup ? "★" : "",
            _ => string.Empty
        };
    }
}
