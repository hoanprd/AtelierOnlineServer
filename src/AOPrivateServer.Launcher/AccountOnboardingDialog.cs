using AOPrivateServer.Launcher.Services;

namespace AOPrivateServer.Launcher;

/// <summary>
/// Mandatory first-launch onboarding modal when DB has zero accounts:
/// forces player to either create a new account or import an existing .ao-save.json / .db save.
/// Uses AutoScaleMode.None + LogicalToDeviceUnits so layout matches DPI-scaled fonts cleanly on 100%-200% DPI.
/// </summary>
public sealed class AccountOnboardingDialog : Form
{
    private static readonly Color BgRoot = Color.FromArgb(24, 28, 36);
    private static readonly Color BgCard = Color.FromArgb(33, 39, 51);
    private static readonly Color BgInput = Color.FromArgb(42, 49, 64);
    private static readonly Color FgPrimary = Color.FromArgb(237, 242, 247);
    private static readonly Color FgMuted = Color.FromArgb(160, 174, 192);
    private static readonly Color AccentGreen = Color.FromArgb(47, 133, 90);
    private static readonly Color AccentBlue = Color.FromArgb(43, 108, 176);

    private readonly DatabaseManagerService _dbMgr;
    private readonly string _dbPath;
    private readonly TabControl _tabs;
    private readonly TabPage _tabNew;
    private readonly TabPage _tabImp;
    private readonly TextBox _txtNewLabel;
    private readonly TextBox _txtImportPath;
    private readonly Label _lblImportPreview;
    private readonly Button _btnPrimary;
    private List<LauncherSavePackage>? _loadedPackages;

    public LauncherAccountInfo? CreatedOrImportedAccount { get; private set; }
    public List<LauncherSavePackage>? PendingImportPackages => _loadedPackages;
    public bool IsImportMode { get; private set; }
    public string RequestedLabel => _txtNewLabel.Text.Trim();

    private int S(int px) => LogicalToDeviceUnits(px);

    public AccountOnboardingDialog(DatabaseManagerService dbMgr, string dbPath, bool isMandatory)
    {
        _dbMgr = dbMgr;
        _dbPath = dbPath;

        Text = isMandatory
            ? Loc.T("LNC_OB_TITLE_MANDATORY", "Chào mừng đến Atelier Online Offline — Tạo hoặc Import Tài khoản")
            : Loc.T("LNC_OB_TITLE_ADD", "Thêm Tài khoản / Import Save Data");
        AutoScaleMode = AutoScaleMode.None;
        Icon = AppIconHelper.GetAppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Padding = new Padding(0);
        BackColor = BgRoot;
        ForeColor = FgPrimary;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(S(640), S(430));
        MinimumSize = new Size(S(600), S(400));

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(S(16)),
            ColumnCount = 1,
            RowCount = 3,
            BackColor = BgRoot
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblHeader = new Label
        {
            Text = isMandatory
                ? Loc.T("LNC_OB_HDR_MANDATORY", "Chưa có tài khoản nào trong dữ liệu local.\nVui lòng tạo tài khoản mới hoặc Import file Save (.ao-save.json / .db) để bắt đầu!")
                : Loc.T("LNC_OB_HDR_ADD", "Tạo thêm một tài khoản chơi riêng hoặc Import file Save từ máy khác:"),
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = Color.FromArgb(144, 205, 244),
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, S(10))
        };

        _tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5f)
        };

        // Tab 1: Create new account
        _tabNew = new TabPage(Loc.T("LNC_OB_TAB_NEW", "1. Tạo Tài khoản Mới"))
        {
            BackColor = BgCard,
            ForeColor = FgPrimary,
            Padding = new Padding(S(16))
        };
        var pNew = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = BgCard
        };
        pNew.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        pNew.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pNew.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pNew.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        pNew.Controls.Add(new Label
        {
            Text = Loc.T("LNC_OB_NEW_LBL", "Tên gợi nhớ cho tài khoản (hiển thị trong Launcher):"),
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = FgMuted,
            Margin = new Padding(0, S(4), 0, S(8))
        }, 0, 0);

        _txtNewLabel = new TextBox
        {
            Dock = DockStyle.Top,
            Text = Loc.T("LNC_OB_NEW_DEFAULT", "Tài khoản 1"),
            BackColor = BgInput,
            ForeColor = FgPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 10.5f),
            Margin = new Padding(0, 0, 0, S(4))
        };
        _txtNewLabel.TextChanged += (_, _) => UpdatePrimaryButton();
        pNew.Controls.Add(_txtNewLabel, 0, 1);

        pNew.Controls.Add(new Label
        {
            Text = Loc.T("LNC_OB_NEW_NOTE", "• Bạn có thể tạo nhiều tài khoản và đổi qua lại bất cứ lúc nào.\n• Khi vào game lần đầu, nhân vật sẽ bắt đầu từ màn Tạo nhân vật 3D chuẩn OG."),
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = FgMuted,
            Margin = new Padding(0, S(12), 0, 0)
        }, 0, 2);
        _tabNew.Controls.Add(pNew);

        // Tab 2: Import save
        _tabImp = new TabPage(Loc.T("LNC_OB_TAB_IMP", "2. Import Save Data (.json / .db)"))
        {
            BackColor = BgCard,
            ForeColor = FgPrimary,
            Padding = new Padding(S(16))
        };
        var pImp = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = BgCard
        };
        pImp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        pImp.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pImp.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pImp.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        pImp.Controls.Add(new Label
        {
            Text = Loc.T("LNC_OB_IMP_LBL", "Định dạng hỗ trợ: AO Offline Server JSON (*.ao-save.json / *.json) hoặc SQLite (*.db):"),
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = FgMuted,
            Margin = new Padding(0, S(4), 0, S(8))
        }, 0, 0);

        var rowFile = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        rowFile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rowFile.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rowFile.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtImportPath = new TextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = BgInput,
            ForeColor = FgPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9.5f),
            Margin = new Padding(0, S(3), S(8), S(3))
        };
        var btnBrowse = MakeBtn(Loc.T("LNC_OB_BTN_BROWSE", "Chọn file..."), AccentBlue, 32, minWidth: 112);
        btnBrowse.Margin = new Padding(0);
        btnBrowse.Click += (_, _) => BrowseSaveFile();
        rowFile.Controls.Add(_txtImportPath, 0, 0);
        rowFile.Controls.Add(btnBrowse, 1, 0);
        pImp.Controls.Add(rowFile, 0, 1);

        _lblImportPreview = new Label
        {
            Dock = DockStyle.Fill,
            Text = Loc.T("LNC_OB_IMP_HINT", "Chọn file *.ao-save.json (khuyên dùng) hoặc *.db từ máy khác để xem thông tin trước khi import."),
            ForeColor = FgMuted,
            Margin = new Padding(0, S(10), 0, 0)
        };
        pImp.Controls.Add(_lblImportPreview, 0, 2);
        _tabImp.Controls.Add(pImp);

        _tabs.TabPages.Add(_tabNew);
        _tabs.TabPages.Add(_tabImp);
        _tabs.SelectedIndexChanged += (_, _) => UpdatePrimaryButton();

        // Always-visible dialog footer (primary action far-right, cancel to its left)
        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, S(12), 0, 0)
        };

        _btnPrimary = MakeBtn(Loc.T("LNC_OB_BTN_CREATE", "✔ Tạo Tài khoản & Tiếp tục"), AccentGreen, 38, minWidth: 210);
        _btnPrimary.Margin = new Padding(S(8), 0, 0, 0);
        _btnPrimary.Click += (_, _) => OnPrimaryClicked();

        var btnCancel = MakeBtn(isMandatory ? Loc.T("LNC_BTN_EXIT", "Thoát Launcher") : Loc.T("LNC_BTN_CLOSE", "Đóng"), Color.FromArgb(55, 65, 81), 38, minWidth: 130);
        btnCancel.Margin = new Padding(0);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;

        footer.Controls.Add(_btnPrimary);
        footer.Controls.Add(btnCancel);

        root.Controls.Add(lblHeader, 0, 0);
        root.Controls.Add(_tabs, 0, 1);
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);

        AcceptButton = _btnPrimary;
        CancelButton = btnCancel;
        UpdatePrimaryButton();

        Shown += (_, _) =>
        {
            UpdatePrimaryButton();
            _txtNewLabel.Focus();
            _txtNewLabel.SelectAll();
        };
    }

    private bool IsCreateTabActive => _tabs.SelectedTab != _tabImp;

    private void UpdatePrimaryButton()
    {
        if (IsCreateTabActive)
        {
            bool enabled = !string.IsNullOrWhiteSpace(_txtNewLabel.Text);
            _btnPrimary.Text = Loc.T("LNC_OB_BTN_CREATE", "✔ Tạo Tài khoản & Tiếp tục");
            _btnPrimary.Enabled = enabled;
            _btnPrimary.BackColor = enabled ? AccentGreen : Color.FromArgb(62, 72, 88);
        }
        else
        {
            bool enabled = _loadedPackages is { Count: > 0 };
            _btnPrimary.Text = Loc.T("LNC_OB_BTN_IMPORT", "📥 Import & Sử dụng Tài khoản");
            _btnPrimary.Enabled = enabled;
            _btnPrimary.BackColor = enabled ? AccentGreen : Color.FromArgb(62, 72, 88);
        }
    }

    private void OnPrimaryClicked()
    {
        if (IsCreateTabActive)
        {
            if (string.IsNullOrWhiteSpace(_txtNewLabel.Text)) return;
            IsImportMode = false;
            CreatedOrImportedAccount = null;
            DialogResult = DialogResult.OK;
        }
        else
        {
            if (_loadedPackages is not { Count: > 0 }) return;
            IsImportMode = true;
            DialogResult = DialogResult.OK;
        }
    }

    private void BrowseSaveFile()
    {
        using var dlg = new OpenFileDialog
        {
            Title = Loc.T("LNC_IMP_DLG_TITLE", "Chọn file save AO Offline Server"),
            Filter = "AO Save (*.ao-save.json;*.json;*.db)|*.ao-save.json;*.json;*.db|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var pkgs = _dbMgr.LoadSavePackagesFromFile(dlg.FileName);
            _loadedPackages = pkgs;
            _txtImportPath.Text = dlg.FileName;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Loc.F("LNC_OB_IMP_VALID", "Hợp lệ! Tìm thấy {0} tài khoản trong file:", pkgs.Count));
            foreach (var p in pkgs.Take(5))
            {
                var rawState = p.State.HasValue ? p.State.Value.GetRawText() : string.Empty;
                var (lv, ch, qCnt) = DatabaseManagerService.ParseStatePreview(rawState);
                var name = string.IsNullOrWhiteSpace(p.Account.Name) ? Loc.T("LNC_CHARA_UNNAMED", "<Chưa đặt tên>") : p.Account.Name;
                sb.AppendLine($"  • {p.Label} | NV: {name} ({p.Account.Code}) | Lv.{lv} Ch.{ch} | Tuto:{p.CompletedTutorialDfs.Count} | Q:{qCnt}");
            }
            if (pkgs.Count > 5) sb.AppendLine(Loc.F("LNC_OB_IMP_MORE", "  ... và {0} tài khoản khác.", pkgs.Count - 5));
            _lblImportPreview.Text = sb.ToString();
            _lblImportPreview.ForeColor = Color.LightGreen;
        }
        catch (Exception ex)
        {
            _loadedPackages = null;
            _lblImportPreview.Text = Loc.F("LNC_OB_IMP_ERR", "Lỗi đọc file save: {0}", ex.Message);
            _lblImportPreview.ForeColor = Color.Salmon;
        }
        UpdatePrimaryButton();
    }

    private Button MakeBtn(string text, Color back, int height, int minWidth = 110)
    {
        var btn = new Button
        {
            Text = text,
            UseMnemonic = false,
            BackColor = back,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(S(minWidth), S(height)),
            Padding = new Padding(S(12), S(4), S(12), S(4)),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }
}
