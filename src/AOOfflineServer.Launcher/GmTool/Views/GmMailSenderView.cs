using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.GmTool.Controls;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool.Views;

/// <summary>
/// Present Box Mail Sender & Audit History (D3 = P1: sole channel for granting items/wealth).
/// Enforces NGUI UI_Present_Root.prefab soft overflow warnings and TRT validation.
/// </summary>
public sealed class GmMailSenderView : UserControl
{
    private readonly Func<int, int> _scalePx;
    private readonly GmApiClient _api;
    private readonly GmIconCache _icons;
    private readonly Func<IReadOnlyList<GmCatalogItem>> _getCatalog;
    private readonly Action<string, bool> _setStatus;

    private readonly AtelierDropdown _cmbTargetMode;
    private readonly AtelierDropdown _cmbPlayer;
    private readonly AtelierTextBox _txtTitle;
    private readonly Label _lblTitleCount;
    private readonly AtelierTextBox _txtMessage;
    private readonly Label _lblMsgCount;
    private readonly AtelierNumericBox _numExpireDays;
    private readonly AtelierDataGridView _gridBasket;
    private readonly Action _repaintBasket;
    private readonly AtelierNumericBox _numCnt;
    private readonly AtelierNumericBox _numQty;
    private readonly List<AtelierButton> _qtyPresetBtns = [];
    private readonly AtelierButton _btnQty120;
    private readonly Label _lblTraitInfo;
    private readonly AtelierButton _btnPickTrait;
    private readonly AtelierButton _btnClearTrait;
    private readonly Label _lblMailWarning;

    private readonly AtelierDataGridView _gridHistory;
    private readonly AtelierDropdown _cmbHistFilter;

    private List<GmAccountListItem> _accounts = [];
    private readonly List<GmMailDraftAttachment> _basket = [];
    private List<GmMailHistoryEntry> _history = [];
    private bool _syncingEditor;

    private int S(int px) => _scalePx(px);

    public GmMailSenderView(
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

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(S(16), S(12), S(16), S(12)),
            SplitterWidth = S(10),
            FixedPanel = FixedPanel.Panel1,
            BackColor = AtelierPalette.DeepIndigo
        };

        // LEFT: Compose Mail
        var composeCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Compose Present Box Mail (1:1 Split • OG Safe)" };
        composeCard.UpdatePadding();
        var comp = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 10, BackColor = AtelierPalette.CardIndigo };
        comp.RowStyles.Add(new RowStyle(SizeType.Absolute, S(38))); // Target
        comp.RowStyles.Add(new RowStyle(SizeType.Absolute, S(38))); // Title
        comp.RowStyles.Add(new RowStyle(SizeType.Absolute, S(20))); // Title count
        comp.RowStyles.Add(new RowStyle(SizeType.Absolute, S(38))); // Msg
        comp.RowStyles.Add(new RowStyle(SizeType.Absolute, S(20))); // Msg count
        comp.RowStyles.Add(new RowStyle(SizeType.Absolute, S(38))); // Presets + Expire
        comp.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));   // Basket
        comp.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44))); // Attachment editor
        comp.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // Amber warnings
        comp.RowStyles.Add(new RowStyle(SizeType.Absolute, S(46))); // Send bar

        var rTarget = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = AtelierPalette.CardIndigo, Margin = Padding.Empty };
        rTarget.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(138)));
        rTarget.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rTarget.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(148)));
        rTarget.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _cmbTargetMode = new AtelierDropdown { Dock = DockStyle.Fill, ScalePx = _scalePx, Margin = new Padding(0, 0, S(6), S(4)), BackColor = AtelierPalette.CardIndigo };
        _cmbTargetMode.Items.AddRange(["Single Player", "All Accounts"]);
        _cmbTargetMode.SelectedIndex = 0;
        _cmbTargetMode.SelectedIndexChanged += (_, _) => { if (_cmbPlayer is not null) _cmbPlayer.Enabled = _cmbTargetMode.SelectedIndex == 0; };
        _cmbPlayer = new AtelierDropdown { Dock = DockStyle.Fill, ScalePx = _scalePx, Margin = new Padding(0, 0, S(6), S(4)), BackColor = AtelierPalette.CardIndigo };
        _numExpireDays = new AtelierNumericBox { Dock = DockStyle.Fill, ScalePx = _scalePx, Minimum = 1, Maximum = 3650, Value = 30, Margin = new Padding(0, 0, 0, S(4)), BackColor = AtelierPalette.CardIndigo };
        rTarget.Controls.Add(_cmbTargetMode, 0, 0);
        rTarget.Controls.Add(_cmbPlayer, 1, 0);
        var expWrap = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AtelierPalette.CardIndigo, Margin = Padding.Empty };
        expWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(46)));
        expWrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        expWrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        expWrap.Controls.Add(new Label { Text = "TTL(d)", Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.2f), TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 0, S(4)) }, 0, 0);
        expWrap.Controls.Add(_numExpireDays, 1, 0);
        rTarget.Controls.Add(expWrap, 2, 0);

        _txtTitle = new AtelierTextBox { Dock = DockStyle.Fill, ScalePx = _scalePx, PlaceholderText = "Mail title (1..60 chars; keep <=36 with Trait to prevent NGUI overflow)", BackColor = AtelierPalette.CardIndigo };
        _txtTitle.TextChanged += (_, _) => UpdateCharCounters();
        _lblTitleCount = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 7.8f), TextAlign = ContentAlignment.MiddleRight };

        _txtMessage = new AtelierTextBox { Dock = DockStyle.Fill, ScalePx = _scalePx, PlaceholderText = "Mail body (0..160 chars; 2 lines fit cleanly up to ~100 EN chars)", BackColor = AtelierPalette.CardIndigo };
        _txtMessage.TextChanged += (_, _) => UpdateCharCounters();
        _lblMsgCount = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 7.8f), TextAlign = ContentAlignment.MiddleRight };

        var presetBar = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = AtelierPalette.CardIndigo };
        presetBar.Controls.Add(new Label { Text = "Presets:", AutoSize = true, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.2f), Margin = new Padding(0, S(8), S(6), 0) });
        presetBar.Controls.Add(MakePresetBtn("Comp (Cole+Tickets)", () => ApplyPreset("comp")));
        presetBar.Controls.Add(MakePresetBtn("10x Gacha Ticket", () => ApplyPreset("ticket10")));
        presetBar.Controls.Add(MakePresetBtn("Q80 Healing Salve", () => ApplyPreset("salve")));

        _gridBasket = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(36) } };
        _repaintBasket = GmUiPerf.CreateCoalescedRepaint(_gridBasket);
        _gridBasket.Columns.Add(new DataGridViewImageColumn { HeaderText = "", Width = S(40), ImageLayout = DataGridViewImageCellLayout.Zoom });
        _gridBasket.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kind", Width = S(58) });
        _gridBasket.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Attachment (EN / JP)", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridBasket.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Cnt", Width = S(52) });
        _gridBasket.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Qty", Width = S(46) });
        _gridBasket.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trait", Width = S(104) });
        _gridBasket.CellValueNeeded += OnBasketCellValueNeeded;
        _gridBasket.SelectionChanged += (_, _) => SyncAttachmentEditor();

        // Attachment inline editor (Cnt / Qty / Trait)
        var editBar = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, S(6), 0, 0), BackColor = AtelierPalette.CardIndigo };
        editBar.Controls.Add(new Label { Text = "Cnt:", AutoSize = true, ForeColor = AtelierPalette.Mist, Margin = new Padding(0, S(8), S(4), 0) });
        _numCnt = new AtelierNumericBox { Size = new Size(S(88), S(30)), ScalePx = _scalePx, Minimum = 1, Maximum = 999999999, Value = 1, BackColor = AtelierPalette.CardIndigo };
        _numCnt.ValueChanged += (_, _) => OnEditorChanged();
        editBar.Controls.Add(_numCnt);
        editBar.Controls.Add(new Label { Text = "Qty:", AutoSize = true, ForeColor = AtelierPalette.Mist, Margin = new Padding(S(8), S(8), S(4), 0) });
        _numQty = new AtelierNumericBox { Size = new Size(S(80), S(30)), ScalePx = _scalePx, Minimum = 1, Maximum = 100, Value = 50, BackColor = AtelierPalette.CardIndigo };
        _numQty.ValueChanged += (_, _) => OnEditorChanged();
        editBar.Controls.Add(_numQty);
        AtelierButton? btn120 = null;
        foreach (var q in new[] { 50, 80, 100, 120 })
        {
            int qv = q;
            var qp = new AtelierButton { Text = $"{qv}", Style = AtelierButtonStyle.Subtle, Size = new Size(S(46), S(28)), CornerRadius = 8, Margin = new Padding(S(3), S(2), 0, 0), Font = new Font(AtelierPalette.UiFamily, 7.8f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
            qp.Click += (_, _) => { if (_numQty.Enabled && qv <= _numQty.Maximum) SetNumSafe(_numQty, qv); };
            _qtyPresetBtns.Add(qp);
            if (qv == 120) btn120 = qp;
            editBar.Controls.Add(qp);
        }
        _btnQty120 = btn120!;
        _btnPickTrait = new AtelierButton { Text = "Trait...", Style = AtelierButtonStyle.Glass, Size = new Size(S(68), S(30)), CornerRadius = 15, Margin = new Padding(S(8), 0, 0, 0), Font = new Font(AtelierPalette.UiFamily, 8.2f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
        _btnPickTrait.Click += (_, _) => PickTraitForSelected();
        _btnClearTrait = new AtelierButton { Text = "Clear", Style = AtelierButtonStyle.Subtle, Size = new Size(S(52), S(30)), CornerRadius = 15, Margin = new Padding(S(4), 0, 0, 0), Font = new Font(AtelierPalette.UiFamily, 7.9f), BackColor = AtelierPalette.CardIndigo };
        _btnClearTrait.Click += (_, _) => ClearTraitForSelected();
        _lblTraitInfo = new Label { AutoSize = true, ForeColor = AtelierPalette.GoldMid, Font = new Font(AtelierPalette.UiFamily, 7.8f), Margin = new Padding(S(6), S(8), 0, 0), Text = "", UseMnemonic = false };
        editBar.Controls.AddRange([_btnPickTrait, _btnClearTrait, _lblTraitInfo]);

        _lblMailWarning = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            MaximumSize = new Size(S(640), 0),
            Padding = new Padding(0, S(2), 0, S(2)),
            ForeColor = AtelierPalette.Amber,
            Font = new Font(AtelierPalette.UiFamily, 8.0f, FontStyle.Bold),
            UseMnemonic = false,
            Visible = false
        };

        var footBar = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, S(6), 0, 0), Margin = Padding.Empty, BackColor = AtelierPalette.CardIndigo };
        footBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        footBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(182)));
        footBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        var leftBtns = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, BackColor = AtelierPalette.CardIndigo };
        var btnAdd = new AtelierButton { Text = "+ Pick Item / Wealth", Style = AtelierButtonStyle.Blue, Size = new Size(S(154), S(34)), CornerRadius = 17, Margin = new Padding(0, S(2), S(6), 0), Font = new Font(AtelierPalette.UiFamily, 8.5f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
        var btnRem = new AtelierButton { Text = "Remove", Style = AtelierButtonStyle.Glass, Size = new Size(S(76), S(34)), CornerRadius = 17, Margin = new Padding(0, S(2), S(6), 0), Font = new Font(AtelierPalette.UiFamily, 8.4f), BackColor = AtelierPalette.CardIndigo };
        var btnClr = new AtelierButton { Text = "Clear", Style = AtelierButtonStyle.Subtle, Size = new Size(S(62), S(34)), CornerRadius = 17, Margin = new Padding(0, S(2), 0, 0), Font = new Font(AtelierPalette.UiFamily, 8.4f), BackColor = AtelierPalette.CardIndigo };
        btnAdd.Click += (_, _) => PickAttachment();
        btnRem.Click += (_, _) => RemoveSelectedAttachment();
        btnClr.Click += (_, _) => { _basket.Clear(); RefreshBasketGrid(); };
        leftBtns.Controls.AddRange([btnAdd, btnRem, btnClr]);

        var btnSend = new AtelierButton { Text = "Send Present Mail", Style = AtelierButtonStyle.GoldHero, Dock = DockStyle.Fill, CornerRadius = 17, Margin = new Padding(S(6), S(2), 0, S(4)), Font = new Font(AtelierPalette.UiFamily, 9.2f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
        btnSend.Click += async (_, _) => await SendMailAsync();
        footBar.Controls.Add(leftBtns, 0, 0);
        footBar.Controls.Add(btnSend, 1, 0);

        comp.Controls.Add(rTarget, 0, 0);
        comp.Controls.Add(_txtTitle, 0, 1);
        comp.Controls.Add(_lblTitleCount, 0, 2);
        comp.Controls.Add(_txtMessage, 0, 3);
        comp.Controls.Add(_lblMsgCount, 0, 4);
        comp.Controls.Add(presetBar, 0, 5);
        comp.Controls.Add(_gridBasket, 0, 6);
        comp.Controls.Add(editBar, 0, 7);
        comp.Controls.Add(_lblMailWarning, 0, 8);
        comp.Controls.Add(footBar, 0, 9);
        composeCard.Controls.Add(comp);
        split.Panel1.Controls.Add(composeCard);

        // RIGHT: History & Withdraw
        var histCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Sent Mail History (gm_mail_log)" };
        histCard.UpdatePadding();
        var histLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = AtelierPalette.CardIndigo };
        histLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));
        histLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        histLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44)));

        var hTop = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AtelierPalette.CardIndigo, Margin = Padding.Empty };
        hTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        hTop.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(86)));
        hTop.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _cmbHistFilter = new AtelierDropdown { Dock = DockStyle.Fill, ScalePx = _scalePx, Margin = new Padding(0, 0, S(6), S(4)), BackColor = AtelierPalette.CardIndigo };
        _cmbHistFilter.Items.AddRange(["All Players", "Selected Player"]);
        _cmbHistFilter.SelectedIndex = 0;
        _cmbHistFilter.SelectedIndexChanged += async (_, _) => await RefreshHistoryOnlyAsync();
        var btnHRef = new AtelierButton { Text = "Refresh", Style = AtelierButtonStyle.Glass, Dock = DockStyle.Fill, CornerRadius = 15, Margin = new Padding(0, 0, 0, S(4)), Font = new Font(AtelierPalette.UiFamily, 8.4f), BackColor = AtelierPalette.CardIndigo };
        btnHRef.Click += async (_, _) => await RefreshHistoryOnlyAsync();
        hTop.Controls.Add(_cmbHistFilter, 0, 0);
        hTop.Controls.Add(btnHRef, 1, 0);

        _gridHistory = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(32) } };
        _gridHistory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Sent JST", Width = S(116) });
        _gridHistory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Player", Width = S(92) });
        _gridHistory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Title", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridHistory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Pend", Width = S(48) });
        _gridHistory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Status", Width = S(96) });
        _gridHistory.CellValueNeeded += OnHistoryCellValueNeeded;
        _gridHistory.CellFormatting += OnHistoryCellFormatting;

        var hFoot = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, S(6), 0, 0), BackColor = AtelierPalette.CardIndigo };
        var btnWithdrawBatch = new AtelierButton { Text = "Withdraw Selected Batch", Style = AtelierButtonStyle.Crimson, Size = new Size(S(184), S(32)), CornerRadius = 16, Font = new Font(AtelierPalette.UiFamily, 8.4f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
        btnWithdrawBatch.Click += async (_, _) => await WithdrawSelectedBatchAsync();
        hFoot.Controls.Add(btnWithdrawBatch);

        histLay.Controls.Add(hTop, 0, 0);
        histLay.Controls.Add(_gridHistory, 0, 1);
        histLay.Controls.Add(hFoot, 0, 2);
        histCard.Controls.Add(histLay);
        split.Panel2.Controls.Add(histCard);

        Controls.Add(split);
        void EnsureSplit()
        {
            if (split.Width > S(800))
                split.SplitterDistance = Math.Clamp((int)(split.Width * 0.56), S(540), split.Width - S(360));
        }
        Resize += (_, _) => EnsureSplit();
        VisibleChanged += (_, _) => EnsureSplit();
        HandleCreated += (_, _) => EnsureSplit();

        UpdateCharCounters();
        SyncAttachmentEditor();
    }

    private AtelierButton MakePresetBtn(string label, Action onClick)
    {
        var b = new AtelierButton { Text = label, Style = AtelierButtonStyle.Glass, Size = new Size(S(142), S(28)), CornerRadius = 14, Margin = new Padding(0, S(3), S(6), 0), Font = new Font(AtelierPalette.UiFamily, 7.9f, FontStyle.Bold), BackColor = AtelierPalette.CardIndigo };
        b.Click += (_, _) => onClick();
        return b;
    }

    public void PreselectRecipient(long playerId)
    {
        _cmbTargetMode.SelectedIndex = 0;
        var idx = _accounts.FindIndex(a => a.Id == playerId);
        if (idx >= 0) _cmbPlayer.SelectedIndex = idx;
    }

    public void AddDraftAttachment(GmCatalogItem cat)
    {
        if (string.Equals(cat.Kind, "chara", StringComparison.OrdinalIgnoreCase))
        {
            _setStatus("Characters cannot be sent via Present Box (P1 policy — only Items & Wealth).", true);
            return;
        }
        if (string.Equals(cat.Kind, "trait", StringComparison.OrdinalIgnoreCase))
        {
            var cur = GetSelectedAttachment();
            if (cur is not null && cur.Kind == "item")
            {
                bool isEquip = ResolveIsEquip(cur);
                int invKind = cat.Extra?.InventoryKind ?? -1;
                bool allowed = cur.Df == 10950010 ? invKind is 0 or 1 : invKind == (isEquip ? 0 : 1);
                if (!allowed)
                {
                    _setStatus($"Trait {cat.NameEn} (invKind={invKind}) cannot be applied to {(isEquip ? "Equipment (requires EquipTrait=0)" : "non-equipment Item (requires ItemTrait=1)")}.", true);
                    return;
                }
                cur.Trt = cat.Df;
                cur.TraitLabel = cat.BilingualName;
                RefreshBasketGrid();
                _setStatus($"Applied trait {cat.NameEn} ({cat.Df}) to selected mail item.", false);
            }
            else
            {
                _setStatus("Select an Item row in the Reward Basket before applying a Trait.", true);
            }
            return;
        }
        if (_basket.Count >= 20)
        {
            _setStatus("Maximum 20 attachments per mail batch.", true);
            return;
        }
        _basket.Add(new GmMailDraftAttachment
        {
            Kind = cat.Kind,
            Df = cat.Df,
            NameEn = cat.NameEn,
            NameJp = cat.NameJp,
            Cnt = cat.Kind == "wealth" ? 500 : 1,
            Qty = 50,
            Trt = 0,
            IsEquip = string.Equals(cat.Kind, "item", StringComparison.OrdinalIgnoreCase) && cat.Extra?.IsEquip == true
        });
        RefreshBasketGrid(selectLast: true);
        _setStatus($"Added {cat.NameEn} ({cat.Df}) to mail draft.", false);
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        try
        {
            var accTask = _api.GetAccountsAsync(ct);
            var histTask = _api.GetMailHistoryAsync(GetHistoryPlayerFilter(), 120, ct);
            await Task.WhenAll(accTask, histTask);

            var prevId = GetSelectedPlayerId();
            _accounts = accTask.Result.Accounts ?? [];
            _cmbPlayer.Items.Clear();
            foreach (var a in _accounts)
                _cmbPlayer.Items.Add($"#{a.Id} {(string.IsNullOrWhiteSpace(a.Name) ? a.Label : a.Name)} ({a.Presence})");
            if (_accounts.Count > 0)
            {
                var idx = _accounts.FindIndex(a => a.Id == prevId);
                _cmbPlayer.SelectedIndex = idx >= 0 ? idx : 0;
            }

            _history = histTask.Result.Entries ?? [];
            _gridHistory.RowCount = _history.Count;
            _gridHistory.Invalidate();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
        catch (OperationCanceledException) { }
    }

    private async Task RefreshHistoryOnlyAsync()
    {
        try
        {
            var res = await _api.GetMailHistoryAsync(GetHistoryPlayerFilter(), 120);
            _history = res.Entries ?? [];
            _gridHistory.RowCount = _history.Count;
            _gridHistory.Invalidate();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private long GetHistoryPlayerFilter() => _cmbHistFilter.SelectedIndex == 1 ? GetSelectedPlayerId() : 0;

    private long GetSelectedPlayerId()
    {
        int idx = _cmbPlayer.SelectedIndex;
        return idx >= 0 && idx < _accounts.Count ? _accounts[idx].Id : 0;
    }

    private GmMailDraftAttachment? GetSelectedAttachment()
    {
        if (_gridBasket.CurrentRow is null) return null;
        int idx = _gridBasket.CurrentRow.Index;
        return idx >= 0 && idx < _basket.Count ? _basket[idx] : null;
    }

    private void RefreshBasketGrid(bool selectLast = false)
    {
        _gridBasket.RowCount = _basket.Count;
        if (selectLast && _basket.Count > 0)
        {
            _gridBasket.ClearSelection();
            _gridBasket.Rows[^1].Selected = true;
            _gridBasket.CurrentCell = _gridBasket.Rows[^1].Cells[2];
        }
        _gridBasket.Invalidate();
        SyncAttachmentEditor();
        UpdateCharCounters();
    }

    private static void SetNumSafe(AtelierNumericBox box, decimal value) =>
        box.Value = Math.Clamp(value, box.Minimum, box.Maximum);

    private bool ResolveIsEquip(GmMailDraftAttachment att)
    {
        if (att.IsEquip) return true;
        var cat = _getCatalog().FirstOrDefault(c => string.Equals(c.Kind, "item", StringComparison.OrdinalIgnoreCase) && c.Df == att.Df);
        if (cat?.Extra?.IsEquip == true)
        {
            att.IsEquip = true;
            return true;
        }
        return false;
    }

    private void SyncAttachmentEditor()
    {
        var cur = GetSelectedAttachment();
        _syncingEditor = true;
        try
        {
            if (cur is null)
            {
                _numCnt.Enabled = _numQty.Enabled = _btnPickTrait.Enabled = _btnClearTrait.Enabled = _btnQty120.Enabled = false;
                foreach (var qb in _qtyPresetBtns) qb.Enabled = false;
                _lblTraitInfo.Text = string.Empty;
                UpdateMailWarnings();
                return;
            }
            _numCnt.Enabled = true;
            bool isItem = cur.Kind == "item";
            bool isEquip = isItem && ResolveIsEquip(cur);
            _numCnt.Maximum = isItem ? 99 : 999999999;
            SetNumSafe(_numCnt, cur.Cnt);
            _numQty.Enabled = isItem;
            _numQty.Maximum = isEquip ? 120 : 100;
            if (isItem && !isEquip && cur.Qty > 100) cur.Qty = 100;
            SetNumSafe(_numQty, cur.Qty);
            foreach (var qb in _qtyPresetBtns)
                qb.Enabled = qb == _btnQty120 ? isEquip : isItem;
            _btnPickTrait.Enabled = isItem;
            _btnClearTrait.Enabled = isItem && cur.Trt > 0;
            _lblTraitInfo.Text = cur.Trt > 0 ? $"TRT #{cur.Trt}" : string.Empty;
            UpdateMailWarnings();
        }
        finally { _syncingEditor = false; }
    }

    private void OnEditorChanged()
    {
        if (_syncingEditor) return;
        var cur = GetSelectedAttachment();
        if (cur is null) return;
        cur.Cnt = (int)_numCnt.Value;
        if (cur.Kind == "item")
        {
            int maxQ = ResolveIsEquip(cur) ? 120 : 100;
            cur.Qty = Math.Clamp((int)_numQty.Value, 1, maxQ);
        }
        UpdateMailWarnings();
        _gridBasket.Invalidate();
    }

    private void UpdateMailWarnings()
    {
        var msgs = new List<string>();
        if (_basket.Any(a => a.Kind == "item" && ResolveIsEquip(a) && a.Qty > 100))
            msgs.Add("⚠ Quality 101–120 (Limit Flood): Requires character Lv ≥ 50 to equip.");
        int totalItemCnt = _basket.Where(a => a.Kind == "item").Sum(a => a.Cnt);
        if (totalItemCnt > 50)
            msgs.Add($"⚠ Total item attachments ({totalItemCnt} > 50) may exceed free Rucksack slots.");
        _lblMailWarning.Text = string.Join("   |   ", msgs);
        _lblMailWarning.Visible = msgs.Count > 0;
    }

    private void UpdateCharCounters()
    {
        bool anyTrait = _basket.Any(a => a.Kind == "item" && a.Trt > 0);
        int softTitle = anyTrait ? 36 : 44;
        int tLen = _txtTitle.Text.Trim().Length;
        _lblTitleCount.Text = tLen > 60
            ? $"{tLen}/60  — Exceeds server limit!"
            : tLen > softTitle
                ? $"{tLen}/60  — Soft NGUI warning (>{softTitle} may touch ×Qty label)"
                : $"{tLen}/60  (NGUI safe <= {softTitle})";
        _lblTitleCount.ForeColor = tLen > 60 ? AtelierPalette.CrimsonBright : tLen > softTitle ? AtelierPalette.Amber : AtelierPalette.Mist;

        int mLen = _txtMessage.Text.Trim().Length;
        _lblMsgCount.Text = mLen > 160
            ? $"{mLen}/160  — Exceeds server limit!"
            : mLen > 100
                ? $"{mLen}/160  — Soft NGUI warning (ShrinkContent kicks in >100)"
                : $"{mLen}/160";
        _lblMsgCount.ForeColor = mLen > 160 ? AtelierPalette.CrimsonBright : mLen > 100 ? AtelierPalette.Amber : AtelierPalette.Mist;
    }

    private void ApplyPreset(string key)
    {
        _basket.Clear();
        switch (key)
        {
            case "comp":
                _txtTitle.Text = "Maintenance Compensation";
                _txtMessage.Text = "Thank you for playing Atelier Online Offline!";
                _basket.Add(new GmMailDraftAttachment { Kind = "wealth", Df = 1, NameEn = "Cole", NameJp = "コール", Cnt = 1000 });
                _basket.Add(new GmMailDraftAttachment { Kind = "wealth", Df = 19, NameEn = "Gacha Ticket", NameJp = "ガチャチケット", Cnt = 3 });
                break;
            case "ticket10":
                _txtTitle.Text = "GM Gift: 10x Gacha Ticket";
                _txtMessage.Text = "Enjoy a complimentary 10-pull ticket!";
                _basket.Add(new GmMailDraftAttachment { Kind = "wealth", Df = 20, NameEn = "10x Gacha Ticket", NameJp = "10連ガチャチケット", Cnt = 1 });
                break;
            case "salve":
                _txtTitle.Text = "GM Gift: Quality Salve";
                _txtMessage.Text = "High-quality Healing Salve with Quality Up Lv.4.";
                _basket.Add(new GmMailDraftAttachment { Kind = "item", Df = 10490001, NameEn = "Healing Salve", NameJp = "ヒーリングサルブ", Cnt = 3, Qty = 80, Trt = 100104, TraitLabel = "Quality Up Lv.4" });
                break;
        }
        RefreshBasketGrid(selectLast: true);
    }

    private void PickAttachment()
    {
        var eligible = _getCatalog().Where(c => c.Kind is "item" or "wealth").ToList();
        using var dlg = new AtelierItemPickerDialog(_scalePx, _icons, eligible, "item", allowKindSwitch: true, "Pick Item or Wealth Attachment");
        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedItem is not null)
            AddDraftAttachment(dlg.SelectedItem);
    }

    private void PickTraitForSelected()
    {
        var cur = GetSelectedAttachment();
        if (cur is null || cur.Kind != "item") return;
        bool isEquip = ResolveIsEquip(cur);
        var traits = _getCatalog()
            .Where(c => c.Kind == "trait" && (cur.Df == 10950010 ? c.Extra?.InventoryKind is 0 or 1 : c.Extra?.InventoryKind == (isEquip ? 0 : 1)))
            .ToList();
        var title = cur.Df == 10950010
            ? "Pick Valid Trait (Equip or Item — 10950010)"
            : isEquip ? "Pick Equip Trait (invKind=0)" : "Pick Item Trait (invKind=1)";
        using var dlg = new AtelierItemPickerDialog(_scalePx, _icons, traits, "trait", allowKindSwitch: false, title);
        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedItem is not null)
        {
            cur.Trt = dlg.SelectedItem.Df;
            cur.TraitLabel = dlg.SelectedItem.NameEn;
            RefreshBasketGrid();
        }
    }

    private void ClearTraitForSelected()
    {
        var cur = GetSelectedAttachment();
        if (cur is null || cur.Kind != "item") return;
        cur.Trt = 0;
        cur.TraitLabel = string.Empty;
        RefreshBasketGrid();
        _setStatus($"Cleared trait from {cur.NameEn} ({cur.Df}).", false);
    }

    private void RemoveSelectedAttachment()
    {
        if (_gridBasket.CurrentRow is null) return;
        int idx = _gridBasket.CurrentRow.Index;
        if (idx >= 0 && idx < _basket.Count)
        {
            _basket.RemoveAt(idx);
            RefreshBasketGrid();
        }
    }

    private async Task SendMailAsync()
    {
        var title = _txtTitle.Text.Trim();
        var msg = _txtMessage.Text.Trim();
        if (title.Length is < 1 or > 60)
        {
            MessageBox.Show(this, "Title must be 1 to 60 characters.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (msg.Length > 160)
        {
            MessageBox.Show(this, "Message must be 0 to 160 characters.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (_basket.Count == 0)
        {
            MessageBox.Show(this, "Add at least 1 Item or Wealth attachment before sending.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        bool isAll = _cmbTargetMode.SelectedIndex == 1;
        long targetPid = GetSelectedPlayerId();
        if (!isAll && targetPid <= 0)
        {
            MessageBox.Show(this, "Select a recipient player.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var req = new GmMailSendRequest
        {
            TargetMode = isAll ? "all" : "single",
            PlayerIds = isAll ? [] : [targetPid],
            Title = title,
            Message = msg,
            ExpireDays = (int)_numExpireDays.Value,
            Attachments = _basket.Select(b => new GmMailAttachmentRequest
            {
                Kind = b.Kind,
                Df = b.Df,
                Cnt = b.Cnt,
                Qty = b.Kind == "item" ? b.Qty : 0,
                Trt = b.Kind == "item" ? b.Trt : 0
            }).ToList()
        };

        try
        {
            var res = await _api.SendMailAsync(req);
            _setStatus($"Sent batch {res.BatchId}: {res.PresentsCreated} present(s) to {res.RecipientsCount} player(s).", false);
            await RefreshHistoryOnlyAsync();
        }
        catch (GmApiException ex)
        {
            _setStatus(ex.Message, true);
            MessageBox.Show(this, ex.Message, "Send Mail Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task WithdrawSelectedBatchAsync()
    {
        if (_gridHistory.CurrentRow is null) return;
        int idx = _gridHistory.CurrentRow.Index;
        if (idx < 0 || idx >= _history.Count) return;
        var entry = _history[idx];
        if (MessageBox.Show(this, $"Withdraw all unclaimed presents in batch '{entry.BatchId}'?\n(Already claimed items will NOT be removed.)", "Withdraw Batch", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        try
        {
            var res = await _api.WithdrawMailAsync(new GmMailWithdrawRequest { BatchId = entry.BatchId });
            _setStatus($"Withdrew {res.RemovedCount} unclaimed mail(s); {res.AlreadyClaimedCount} already claimed.", false);
            await RefreshHistoryOnlyAsync();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private void OnBasketCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _basket.Count) return;
        var a = _basket[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => _icons.GetOrQueue(a.Kind, a.Df, _repaintBasket),
            1 => a.Kind.ToUpperInvariant(),
            2 => $"{a.NameEn} ({a.NameJp})",
            3 => a.Cnt,
            4 => a.Kind == "item" ? a.Qty : "—",
            5 => a.Trt > 0 ? (string.IsNullOrEmpty(a.TraitLabel) ? $"#{a.Trt}" : a.TraitLabel) : "—",
            _ => string.Empty
        };
    }

    private void OnHistoryCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _history.Count) return;
        var h = _history[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => h.SentAtJst.Length >= 16 ? h.SentAtJst[5..16] : h.SentAtJst,
            1 => $"#{h.PlayerId} {h.PlayerName}",
            2 => h.Title,
            3 => $"{h.PendingCount}/{h.PresentIds.Count}",
            4 => h.Status,
            _ => string.Empty
        };
    }

    private void OnHistoryCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _history.Count || e.ColumnIndex != 4 || e.CellStyle is null) return;
        e.CellStyle.ForeColor = _history[e.RowIndex].Status switch
        {
            "Pending" => AtelierPalette.GoldLight,
            "Claimed" => AtelierPalette.EmeraldBright,
            "Withdrawn" => AtelierPalette.CrimsonBright,
            _ => AtelierPalette.Amber
        };
    }
}
