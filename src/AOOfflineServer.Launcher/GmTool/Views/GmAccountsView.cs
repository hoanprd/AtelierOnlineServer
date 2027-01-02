using System.Text.Json;
using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.GmTool.Controls;
using AOOfflineServer.Launcher.Models;
using AOOfflineServer.Launcher.Services;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool.Views;

/// <summary>
/// Strictly Read-Only Account Inspector (D3 = P1). Zero direct stat/currency edits — all grants go through Mail & Gifts.
/// </summary>
public sealed class GmAccountsView : UserControl
{
    private readonly Func<int, int> _scalePx;
    private readonly GmApiClient _api;
    private readonly GmIconCache _icons;
    private readonly GmHostContext _host;
    private readonly Action<string, bool> _setStatus;
    private readonly Action<long, string> _openMailForPlayer;

    private readonly AtelierTextBox _txtFilter;
    private readonly GmDebounce _accSearchDebounce;
    private readonly AtelierDataGridView _gridAccounts;
    private readonly Label _lblHeaderName;
    private readonly AtelierPillBadge _badgePresence;
    private readonly AtelierPillBadge _badgeReadOnly;
    private readonly Label _lblHeaderMeta;

    private readonly AtelierButton _btnSetActive;
    private readonly AtelierButton _btnRename;
    private readonly AtelierButton _btnExport;
    private readonly AtelierButton _btnReset;
    private readonly AtelierButton _btnSendGift;

    private readonly AtelierDarkTabControl _tabs;
    private readonly AtelierDataGridView _gridWealth;
    private readonly Action _repaintWealth;
    private readonly Label _lblSummaryStats;
    private readonly AtelierDataGridView _gridCharacters;
    private readonly Action _repaintCharacters;
    private readonly AtelierDataGridView _gridInventory;
    private readonly Action _repaintInventory;
    private readonly AtelierTextBox _txtInvSearch;
    private readonly GmDebounce _invSearchDebounce;
    private readonly AtelierButton[] _invFilterBtns = new AtelierButton[4];
    private readonly AtelierDataGridView _gridPresents;
    private readonly Action _repaintPresents;
    private readonly AtelierButton _btnWithdrawPresent;

    private List<GmAccountListItem> _allAccounts = [];
    private List<GmAccountListItem> _shownAccounts = [];
    private GmAccountDetailResponse? _detail;
    private List<GmInventoryItem> _shownInv = [];
    private int _invTabIndex; // 0 rck, 1 con, 2 equ, 3 cos
    private long _selectedPlayerId;

    private int S(int px) => _scalePx(px);

    public GmAccountsView(
        Func<int, int> scalePx,
        GmApiClient api,
        GmIconCache icons,
        GmHostContext host,
        Action<string, bool> setStatus,
        Action<long, string> openMailForPlayer)
    {
        _scalePx = scalePx;
        _api = api;
        _icons = icons;
        _host = host;
        _setStatus = setStatus;
        _openMailForPlayer = openMailForPlayer;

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

        // LEFT: Filterable account list
        var leftCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx, Title = "Accounts" };
        leftCard.UpdatePadding();
        var leftLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.CardIndigo };
        leftLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));
        leftLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _txtFilter = new AtelierTextBox { Dock = DockStyle.Fill, ScalePx = _scalePx, PlaceholderText = "Search name / label / code...", Margin = new Padding(0, 0, 0, S(6)), BackColor = AtelierPalette.CardIndigo };
        _accSearchDebounce = GmUiPerf.AttachDebounce(this, ApplyAccountFilter, 150);
        _txtFilter.TextChanged += (_, _) => _accSearchDebounce.Trigger();

        _gridAccounts = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(36) } };
        _gridAccounts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "●", Width = S(30) });
        _gridAccounts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Player / Label", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridAccounts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Alc", Width = S(48) });
        _gridAccounts.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mail", Width = S(54) });
        _gridAccounts.CellValueNeeded += OnAccountCellValueNeeded;
        _gridAccounts.CellFormatting += OnAccountCellFormatting;
        _gridAccounts.SelectionChanged += async (_, _) => await OnAccountSelectionChangedAsync();

        leftLay.Controls.Add(_txtFilter, 0, 0);
        leftLay.Controls.Add(_gridAccounts, 0, 1);
        leftCard.Controls.Add(leftLay);
        split.Panel1.Controls.Add(leftCard);

        // RIGHT: Inspector & Read-Only P1 Actions
        var rightCard = new AtelierSectionCard { Dock = DockStyle.Fill, ScalePx = _scalePx };
        rightCard.UpdatePadding();
        var rightLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = AtelierPalette.CardIndigo };
        rightLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(62)));
        rightLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(44)));
        rightLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Account header
        var hdr = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = AtelierPalette.CardIndigo };
        hdr.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        hdr.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _lblHeaderName = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.GoldLight, Font = new Font(AtelierPalette.SerifFamily, 14f, FontStyle.Bold), Text = "Select an account", TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
        var badgeFlow = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, S(4), 0, 0), BackColor = AtelierPalette.CardIndigo };
        _badgeReadOnly = new AtelierPillBadge { Text = "Read-Only (P1)", ShowDot = false, DotColor = AtelierPalette.GoldMid, ForeColor = AtelierPalette.GoldLight, Size = new Size(S(112), S(24)), ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo, Margin = new Padding(S(6), 0, 0, 0) };
        _badgePresence = new AtelierPillBadge { Text = "Offline", DotColor = AtelierPalette.Mist, Size = new Size(S(88), S(24)), ScalePx = _scalePx, BackColor = AtelierPalette.CardIndigo };
        badgeFlow.Controls.AddRange([_badgeReadOnly, _badgePresence]);
        _lblHeaderMeta = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Mist, Font = new Font(AtelierPalette.UiFamily, 8.5f), Text = "All item and currency grants go through Mail & Gifts (Present Box).", UseMnemonic = false };
        hdr.Controls.Add(_lblHeaderName, 0, 0);
        hdr.Controls.Add(badgeFlow, 1, 0);
        hdr.Controls.Add(_lblHeaderMeta, 0, 1);
        hdr.SetColumnSpan(_lblHeaderMeta, 2);

        // Action Bar (P1 safe management)
        var actBar = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Padding = new Padding(0, S(4), 0, S(4)), BackColor = AtelierPalette.CardIndigo };
        _btnSetActive = MakeBtn("Set Active", AtelierButtonStyle.Emerald, S(104), AtelierPalette.CardIndigo);
        _btnRename = MakeBtn("Rename", AtelierButtonStyle.Glass, S(86), AtelierPalette.CardIndigo);
        _btnExport = MakeBtn("Export JSON", AtelierButtonStyle.Glass, S(106), AtelierPalette.CardIndigo);
        _btnReset = MakeBtn("Reset...", AtelierButtonStyle.Crimson, S(84), AtelierPalette.CardIndigo);
        _btnSendGift = MakeBtn("Send Gift (Mail)", AtelierButtonStyle.GoldHero, S(138), AtelierPalette.CardIndigo);
        _btnSetActive.Click += async (_, _) => await SetActiveAsync();
        _btnRename.Click += async (_, _) => await RenameAsync();
        _btnExport.Click += (_, _) => ExportJson();
        _btnReset.Click += async (_, _) => await ResetAsync();
        _btnSendGift.Click += (_, _) =>
        {
            if (_detail?.Account is not null)
                _openMailForPlayer(_detail.Account.Id, string.IsNullOrWhiteSpace(_detail.Account.Name) ? _detail.Account.Label : _detail.Account.Name);
        };
        actBar.Controls.AddRange([_btnSetActive, _btnRename, _btnExport, _btnReset, _btnSendGift]);

        // 4 Read-Only Sub-Tabs
        _tabs = new AtelierDarkTabControl { Dock = DockStyle.Fill, ItemSize = new Size(S(156), S(32)) };

        // Tab 1: Overview & Wallet
        var tpOverview = new TabPage("Overview & Wallet") { BackColor = AtelierPalette.DeepIndigo, Padding = new Padding(S(8)) };
        var ovLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.DeepIndigo };
        ovLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(74)));
        ovLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _lblSummaryStats = new Label { Dock = DockStyle.Fill, ForeColor = AtelierPalette.Parchment, Font = new Font(AtelierPalette.UiFamily, 9.0f), BackColor = AtelierPalette.CardIndigo, Padding = new Padding(S(12), S(8), S(12), S(8)), Text = "—", UseMnemonic = false };
        _gridWealth = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(34) } };
        _repaintWealth = GmUiPerf.CreateCoalescedRepaint(_gridWealth);
        _gridWealth.Columns.Add(new DataGridViewImageColumn { HeaderText = "", Width = S(40), ImageLayout = DataGridViewImageCellLayout.Zoom });
        _gridWealth.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DF", Width = S(62) });
        _gridWealth.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Currency (EN / JP)", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridWealth.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Free", Width = S(96) });
        _gridWealth.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Paid", Width = S(84) });
        _gridWealth.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Total", Width = S(96) });
        _gridWealth.CellValueNeeded += OnWealthCellValueNeeded;
        ovLay.Controls.Add(_lblSummaryStats, 0, 0);
        ovLay.Controls.Add(_gridWealth, 0, 1);
        tpOverview.Controls.Add(ovLay);

        // Tab 2: Characters & Gear
        var tpChars = new TabPage("Characters & Gear") { BackColor = AtelierPalette.DeepIndigo, Padding = new Padding(S(8)) };
        _gridCharacters = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(38) } };
        _repaintCharacters = GmUiPerf.CreateCoalescedRepaint(_gridCharacters);
        _gridCharacters.Columns.Add(new DataGridViewImageColumn { HeaderText = "", Width = S(44), ImageLayout = DataGridViewImageCellLayout.Zoom });
        _gridCharacters.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DF", Width = S(58) });
        _gridCharacters.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Character (EN / JP)", Width = S(220) });
        _gridCharacters.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Lv / Cap", Width = S(78) });
        _gridCharacters.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Grd", Width = S(46) });
        _gridCharacters.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Role", Width = S(104) });
        _gridCharacters.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Equipped IDs (WR/WL/HD/BD/AC)", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridCharacters.CellValueNeeded += OnCharaCellValueNeeded;
        tpChars.Controls.Add(_gridCharacters);

        // Tab 3: Inventory & Container
        var tpInv = new TabPage("Inventory") { BackColor = AtelierPalette.DeepIndigo, Padding = new Padding(S(8)) };
        var invLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.DeepIndigo };
        invLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(40)));
        invLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        var invBar = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = AtelierPalette.DeepIndigo, Margin = Padding.Empty };
        invBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        invBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        invBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        var chipFlow = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, BackColor = AtelierPalette.DeepIndigo };
        string[] invNames = ["Rucksack", "Container", "Equipped", "Cosmetic"];
        for (int i = 0; i < 4; i++)
        {
            int ci = i;
            var b = MakeBtn(invNames[i], i == 0 ? AtelierButtonStyle.GoldHero : AtelierButtonStyle.Glass, S(92), AtelierPalette.DeepIndigo);
            b.Height = S(30);
            b.Click += (_, _) => SelectInventoryBucket(ci);
            _invFilterBtns[i] = b;
            chipFlow.Controls.Add(b);
        }
        _txtInvSearch = new AtelierTextBox { Dock = DockStyle.Fill, ScalePx = _scalePx, Height = S(30), PlaceholderText = "Search item EN/JP/DF/trait...", BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(S(8), 0, 0, S(6)) };
        _invSearchDebounce = GmUiPerf.AttachDebounce(this, ApplyInventoryFilter, 150);
        _txtInvSearch.TextChanged += (_, _) => _invSearchDebounce.Trigger();
        invBar.Controls.Add(chipFlow, 0, 0);
        invBar.Controls.Add(_txtInvSearch, 1, 0);

        _gridInventory = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(34) } };
        _repaintInventory = GmUiPerf.CreateCoalescedRepaint(_gridInventory);
        _gridInventory.Columns.Add(new DataGridViewImageColumn { HeaderText = "", Width = S(40), ImageLayout = DataGridViewImageCellLayout.Zoom });
        _gridInventory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DF", Width = S(78) });
        _gridInventory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Item (EN / JP)", Width = S(220) });
        _gridInventory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Qty", Width = S(48) });
        _gridInventory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Qua", Width = S(48) });
        _gridInventory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Lv", Width = S(42) });
        _gridInventory.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trait (EN / JP)", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridInventory.CellValueNeeded += OnInvCellValueNeeded;
        invLay.Controls.Add(invBar, 0, 0);
        invLay.Controls.Add(_gridInventory, 0, 1);
        tpInv.Controls.Add(invLay);

        // Tab 4: Mailbox
        var tpMail = new TabPage("Mailbox") { BackColor = AtelierPalette.DeepIndigo, Padding = new Padding(S(8)) };
        var mailLay = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = AtelierPalette.DeepIndigo };
        mailLay.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        mailLay.RowStyles.Add(new RowStyle(SizeType.Absolute, S(42)));
        _gridPresents = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(34) } };
        _repaintPresents = GmUiPerf.CreateCoalescedRepaint(_gridPresents);
        _gridPresents.Columns.Add(new DataGridViewImageColumn { HeaderText = "", Width = S(40), ImageLayout = DataGridViewImageCellLayout.Zoom });
        _gridPresents.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", Width = S(64) });
        _gridPresents.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Title", Width = S(170) });
        _gridPresents.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Attachment", Width = S(200) });
        _gridPresents.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Cnt/Qty", Width = S(76) });
        _gridPresents.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trait", Width = S(120) });
        _gridPresents.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Expires JST", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _gridPresents.CellValueNeeded += OnPresentCellValueNeeded;
        var mailFoot = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, S(6), 0, 0), BackColor = AtelierPalette.DeepIndigo };
        _btnWithdrawPresent = MakeBtn("Withdraw Unclaimed Mail", AtelierButtonStyle.Crimson, S(190), AtelierPalette.DeepIndigo);
        _btnWithdrawPresent.Height = S(32);
        _btnWithdrawPresent.Click += async (_, _) => await WithdrawSelectedPresentAsync();
        mailFoot.Controls.Add(_btnWithdrawPresent);
        mailLay.Controls.Add(_gridPresents, 0, 0);
        mailLay.Controls.Add(mailFoot, 0, 1);
        tpMail.Controls.Add(mailLay);

        _tabs.TabPages.AddRange([tpOverview, tpChars, tpInv, tpMail]);

        rightLay.Controls.Add(hdr, 0, 0);
        rightLay.Controls.Add(actBar, 0, 1);
        rightLay.Controls.Add(_tabs, 0, 2);
        rightCard.Controls.Add(rightLay);
        split.Panel2.Controls.Add(rightCard);

        Controls.Add(split);
        void EnsureSplit()
        {
            if (split.Width > S(600))
                split.SplitterDistance = S(310);
        }
        Resize += (_, _) => EnsureSplit();
        VisibleChanged += (_, _) => EnsureSplit();
        HandleCreated += (_, _) => EnsureSplit();
    }

    private AtelierButton MakeBtn(string text, AtelierButtonStyle style, int w, Color backColor) =>
        new() { Text = text, Style = style, Size = new Size(w, S(32)), CornerRadius = 16, Margin = new Padding(0, 0, S(6), 0), Font = new Font(AtelierPalette.UiFamily, 8.4f, FontStyle.Bold), BackColor = backColor };

    public void SelectSubTab(int idx)
    {
        if (idx >= 0 && idx < _tabs.TabCount) _tabs.SelectedIndex = idx;
    }

    public void TestClickInventoryBucket(int idx) => SelectInventoryBucket(idx);

    public IReadOnlyList<GmAccountListItem> GetCachedAccounts() => _allAccounts;

    public async Task RefreshAsync(long? selectPlayerId = null, CancellationToken ct = default)
    {
        try
        {
            var res = await _api.GetAccountsAsync(ct);
            _allAccounts = res.Accounts ?? [];
            if (selectPlayerId is > 0) _selectedPlayerId = selectPlayerId.Value;
            else if (_selectedPlayerId <= 0 && _allAccounts.Count > 0) _selectedPlayerId = _allAccounts[0].Id;
            _accSearchDebounce.Cancel();
            ApplyAccountFilter();
            await LoadSelectedDetailAsync(ct);
        }
        catch (GmApiException ex)
        {
            _setStatus(ex.Message, true);
        }
        catch (OperationCanceledException) { }
    }

    public async Task SelectAccountAsync(long playerId)
    {
        _accSearchDebounce.Cancel();
        _selectedPlayerId = playerId;
        ApplyAccountFilter();
        await LoadSelectedDetailAsync();
    }

    private void ApplyAccountFilter()
    {
        var q = _txtFilter.Text.Trim();
        _shownAccounts = string.IsNullOrEmpty(q)
            ? [.. _allAccounts]
            : _allAccounts.Where(a =>
                a.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Label.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Code.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Id.ToString() == q).ToList();

        _gridAccounts.RowCount = _shownAccounts.Count;
        int selIdx = _shownAccounts.FindIndex(a => a.Id == _selectedPlayerId);
        if (selIdx >= 0)
        {
            _gridAccounts.ClearSelection();
            _gridAccounts.Rows[selIdx].Selected = true;
            _gridAccounts.CurrentCell = _gridAccounts.Rows[selIdx].Cells[1];
        }
        _gridAccounts.Invalidate();
    }

    private async Task OnAccountSelectionChangedAsync()
    {
        if (_gridAccounts.CurrentRow is null) return;
        int idx = _gridAccounts.CurrentRow.Index;
        if (idx < 0 || idx >= _shownAccounts.Count) return;
        var acc = _shownAccounts[idx];
        if (acc.Id == _selectedPlayerId && _detail?.Account?.Id == acc.Id) return;
        _selectedPlayerId = acc.Id;
        await LoadSelectedDetailAsync();
    }

    private async Task LoadSelectedDetailAsync(CancellationToken ct = default)
    {
        if (_selectedPlayerId <= 0) return;
        try
        {
            _detail = await _api.GetAccountDetailAsync(_selectedPlayerId, ct);
            var h = _detail.Account;
            var sm = _detail.Summary;
            if (h is not null)
            {
                _lblHeaderName.Text = $"{(string.IsNullOrWhiteSpace(h.Name) ? h.Label : h.Name)}   [#{h.Id}{(h.IsActive ? " • ACTIVE" : string.Empty)}]";
                _badgePresence.Text = h.Presence;
                _badgePresence.DotColor = h.Presence switch
                {
                    "Online" => AtelierPalette.EmeraldBright,
                    "Idle" => AtelierPalette.Amber,
                    _ => AtelierPalette.Mist
                };
                _lblHeaderMeta.Text = $"Label: {h.Label}  •  Code: {h.Code}  •  Gender: {(h.Gender == 1 ? "Male" : "Female")}  •  Last Seen: {(string.IsNullOrEmpty(h.LastSeenJst) ? "Never" : h.LastSeenJst)} JST";
            }

            if (sm is not null)
            {
                var form = _detail.PartyFormation.Count > 0
                    ? string.Join(", ", _detail.PartyFormation.OrderBy(p => p.No).Select(p => $"{p.No}:{p.NameEn}"))
                    : "None";
                _lblSummaryStats.Text =
                    $"Alchemy Lv.{sm.AlchemyLv} (EXP {sm.AlchemyExp:N0})    •    Rucksack: {sm.RckCount}/{sm.RckMax}    •    Container: {sm.ConCount}/{sm.ConMax}\n" +
                    $"Quests: {sm.ClearedQuests} cleared / {sm.ActiveQuests} active    •    Recipes: {sm.UnlockedRecipes}    •    Battle Wins: {sm.BattleWins} ({sm.TotalKills} kills)    •    Party: {form}";
            }

            _gridWealth.RowCount = _detail.Wealth.Count;
            _gridWealth.Invalidate();
            _gridCharacters.RowCount = _detail.Characters.Count;
            _gridCharacters.Invalidate();
            _gridPresents.RowCount = _detail.Presents.Count;
            _gridPresents.Invalidate();
            ApplyInventoryFilter();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
        catch (OperationCanceledException) { }
    }

    private void SelectInventoryBucket(int idx)
    {
        _invSearchDebounce.Cancel();
        _invTabIndex = idx;
        for (int i = 0; i < 4; i++)
            _invFilterBtns[i].Style = i == idx ? AtelierButtonStyle.GoldHero : AtelierButtonStyle.Glass;
        ApplyInventoryFilter();
    }

    private void ApplyInventoryFilter()
    {
        var inv = _detail?.Inventory;
        List<GmInventoryItem> src = inv is null ? [] : _invTabIndex switch
        {
            1 => inv.Con,
            2 => inv.Equ,
            3 => inv.Cos,
            _ => inv.Rck
        };
        var q = _txtInvSearch.Text.Trim();
        _shownInv = string.IsNullOrEmpty(q)
            ? src
            : src.Where(it =>
                it.Df.ToString().Contains(q, StringComparison.OrdinalIgnoreCase)
                || it.NameEn.Contains(q, StringComparison.OrdinalIgnoreCase)
                || it.NameJp.Contains(q, StringComparison.OrdinalIgnoreCase)
                || it.TraitEn.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        _gridInventory.RowCount = _shownInv.Count;
        _gridInventory.Invalidate();
    }

    private async Task SetActiveAsync()
    {
        if (_detail?.Account is null) return;
        try
        {
            await _api.SelectAccountAsync(_detail.Account.Id);
            _host.RefreshLauncherAccounts();
            _setStatus($"Account #{_detail.Account.Id} set as active.", false);
            await RefreshAsync(_detail.Account.Id);
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private async Task RenameAsync()
    {
        if (_detail?.Account is null) return;
        var next = PromptInput("Rename Account", $"New display label for #{_detail.Account.Id}:", _detail.Account.Label);
        if (string.IsNullOrWhiteSpace(next)) return;
        try
        {
            await _api.RenameAccountAsync(_detail.Account.Id, next);
            _host.RefreshLauncherAccounts();
            _setStatus($"Renamed account #{_detail.Account.Id} to '{next}'.", false);
            await RefreshAsync(_detail.Account.Id);
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private void ExportJson()
    {
        if (_detail?.Account is null) return;
        var dbPath = LauncherSettings.Load(_host.AppRoot).ReadServerAppConfig(_host.AppRoot).DatabaseFullPath;
        using var dlg = new SaveFileDialog
        {
            Title = "Export Account Save JSON",
            Filter = "AO Save JSON (*.ao-save.json)|*.ao-save.json",
            FileName = $"{_detail.Account.Label}_{_detail.Account.Code}.ao-save.json"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            new DatabaseManagerService().ExportAccountToJson(dbPath, _detail.Account.Id, dlg.FileName);
            _setStatus($"Exported account #{_detail.Account.Id} to {dlg.FileName}", false);
        }
        catch (Exception ex) { _setStatus($"Export failed: {ex.Message}", true); }
    }

    private async Task ResetAsync()
    {
        if (_detail?.Account is null) return;
        var typed = PromptInput("Confirm Account Reset", $"Type RESET to reset account #{_detail.Account.Id} '{_detail.Account.Label}' back to character creation:", string.Empty);
        if (!string.Equals(typed?.Trim(), "RESET", StringComparison.Ordinal))
        {
            _setStatus("Account reset cancelled.", false);
            return;
        }
        try
        {
            await _api.ResetAccountAsync(_detail.Account.Id);
            _host.RefreshLauncherAccounts();
            _setStatus($"Reset account #{_detail.Account.Id} completed.", false);
            await RefreshAsync(_detail.Account.Id);
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private async Task WithdrawSelectedPresentAsync()
    {
        if (_detail?.Account is null || _gridPresents.CurrentRow is null) return;
        int idx = _gridPresents.CurrentRow.Index;
        if (idx < 0 || idx >= _detail.Presents.Count) return;
        var pr = _detail.Presents[idx];
        if (MessageBox.Show(this, $"Withdraw unclaimed mail #{pr.Id} '{pr.Ttl}' from #{_detail.Account.Id}?", "Withdraw Mail", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        try
        {
            var res = await _api.WithdrawMailAsync(new GmMailWithdrawRequest { PlayerId = _detail.Account.Id, PresentId = pr.Id });
            _setStatus($"Withdrew {res.RemovedCount} mail(s) (already claimed: {res.AlreadyClaimedCount}).", false);
            await LoadSelectedDetailAsync();
        }
        catch (GmApiException ex) { _setStatus(ex.Message, true); }
    }

    private string? PromptInput(string title, string message, string initial)
    {
        using var dlg = new Form
        {
            Text = title, AutoScaleMode = AutoScaleMode.None, Icon = AppIconHelper.GetAppIcon(),
            StartPosition = FormStartPosition.CenterParent, BackColor = AtelierPalette.DeepIndigo, ForeColor = AtelierPalette.Parchment,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ClientSize = new Size(S(460), S(180))
        };
        var panel = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(16)), ColumnCount = 1, RowCount = 3, BackColor = AtelierPalette.DeepIndigo };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var txt = new AtelierTextBox { Dock = DockStyle.Top, Text = initial, Height = S(34), ScalePx = _scalePx, BackColor = AtelierPalette.DeepIndigo, Margin = new Padding(0, S(8), 0, S(8)) };
        var btns = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, BackColor = AtelierPalette.DeepIndigo };
        var ok = new AtelierButton { Text = "Confirm", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(102), S(34)), CornerRadius = 17, Margin = new Padding(S(8), 0, 0, 0), BackColor = AtelierPalette.DeepIndigo };
        var cancel = new AtelierButton { Text = "Cancel", Style = AtelierButtonStyle.Glass, Size = new Size(S(88), S(34)), CornerRadius = 17, BackColor = AtelierPalette.DeepIndigo };
        ok.Click += (_, _) => dlg.DialogResult = DialogResult.OK;
        cancel.Click += (_, _) => dlg.DialogResult = DialogResult.Cancel;
        btns.Controls.AddRange([ok, cancel]);
        panel.Controls.Add(new Label { Text = message, AutoSize = true, MaximumSize = new Size(S(420), 0), ForeColor = AtelierPalette.Mist }, 0, 0);
        panel.Controls.Add(txt, 0, 1);
        panel.Controls.Add(btns, 0, 2);
        dlg.Controls.Add(panel);
        dlg.AcceptButton = ok;
        dlg.CancelButton = cancel;
        return dlg.ShowDialog(this) == DialogResult.OK ? txt.Text : null;
    }

    private void OnAccountCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _shownAccounts.Count) return;
        var a = _shownAccounts[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => "●",
            1 => $"{(string.IsNullOrWhiteSpace(a.Name) ? a.Label : a.Name)}{(a.IsActive ? " ★" : string.Empty)}",
            2 => a.AlchemyLv,
            3 => a.PresentCount,
            _ => string.Empty
        };
    }

    private void OnAccountCellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _shownAccounts.Count || e.ColumnIndex != 0 || e.CellStyle is null) return;
        e.CellStyle.ForeColor = _shownAccounts[e.RowIndex].Presence switch
        {
            "Online" => AtelierPalette.EmeraldBright,
            "Idle" => AtelierPalette.Amber,
            _ => AtelierPalette.Mist
        };
    }

    private void OnWealthCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (_detail is null || e.RowIndex < 0 || e.RowIndex >= _detail.Wealth.Count) return;
        var w = _detail.Wealth[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => _icons.GetOrQueue("wealth", w.Df, _repaintWealth),
            1 => w.Df,
            2 => $"{w.NameEn}  ({w.NameJp})",
            3 => w.Free.ToString("N0"),
            4 => w.Paid.ToString("N0"),
            5 => w.Total.ToString("N0"),
            _ => string.Empty
        };
    }

    private void OnCharaCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (_detail is null || e.RowIndex < 0 || e.RowIndex >= _detail.Characters.Count) return;
        var c = _detail.Characters[e.RowIndex];
        var eq = c.Equipped;
        var eqText = eq is null ? "—" : $"WR:{eq.Wr} WL:{eq.Wl} HD:{eq.Hd} BD:{eq.Bd} AC:[{string.Join(',', eq.Ac)}]";
        e.Value = e.ColumnIndex switch
        {
            0 => _icons.GetOrQueue("chara", c.Df, _repaintCharacters),
            1 => c.Df,
            2 => $"{c.NameEn}  ({c.NameJp})",
            3 => $"{c.Lv}/{c.LvCap}",
            4 => $"{c.Grd}★",
            5 => c.RoleType == 2 ? $"Hunt #{c.HuntFid}" : c.RoleLabel,
            6 => eqText,
            _ => string.Empty
        };
    }

    private void OnInvCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _shownInv.Count) return;
        var it = _shownInv[e.RowIndex];
        var trait = it.Trt <= 0 ? "—" : $"{it.TraitEn} ({it.TraitJp})";
        e.Value = e.ColumnIndex switch
        {
            0 => _icons.GetOrQueue("item", it.Df, _repaintInventory),
            1 => it.Df,
            2 => $"{it.NameEn}  ({it.NameJp})",
            3 => it.Qty,
            4 => it.Qua,
            5 => it.Lv,
            6 => trait,
            _ => string.Empty
        };
    }

    private void OnPresentCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (_detail is null || e.RowIndex < 0 || e.RowIndex >= _detail.Presents.Count) return;
        var p = _detail.Presents[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => _icons.GetOrQueue(p.Kind, p.Df, _repaintPresents),
            1 => p.Id,
            2 => p.Ttl,
            3 => $"{p.NameEn} ({p.NameJp})",
            4 => p.Kind == "item" ? $"×{p.Cnt} (Q{p.Qty})" : $"×{p.Cnt:N0}",
            5 => p.Trt > 0 ? p.TraitEn : "—",
            6 => p.Epr,
            _ => string.Empty
        };
    }
}
