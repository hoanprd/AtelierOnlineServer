using AOPrivateServer.Launcher.Services;

namespace AOPrivateServer.Launcher;

/// <summary>
/// Mandatory first-launch onboarding modal when DB has zero accounts:
/// forces player to either create a new account or import an existing .ao-save.json / .db save.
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
    private readonly TextBox _txtNewLabel;
    private readonly TextBox _txtImportPath;
    private readonly Label _lblImportPreview;
    private readonly Button _btnConfirmImport;
    private List<LauncherSavePackage>? _loadedPackages;

    public LauncherAccountInfo? CreatedOrImportedAccount { get; private set; }
    public List<LauncherSavePackage>? PendingImportPackages => _loadedPackages;
    public bool IsImportMode { get; private set; }
    public string RequestedLabel => _txtNewLabel.Text.Trim();

    public AccountOnboardingDialog(DatabaseManagerService dbMgr, string dbPath, bool isMandatory)
    {
        _dbMgr = dbMgr;
        _dbPath = dbPath;

        Text = isMandatory
            ? "Chào mừng đến Atelier Online Offline — Tạo hoặc Import Tài khoản"
            : "Thêm Tài khoản / Import Save Data";
        AutoScaleMode = AutoScaleMode.Dpi;
        Size = new Size(580, 390);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = BgRoot;
        ForeColor = FgPrimary;
        Font = new Font("Segoe UI", 9.5f);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 1,
            RowCount = 3
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblHeader = new Label
        {
            Text = isMandatory
                ? "Chưa có tài khoản nào trong dữ liệu local.\nVui lòng tạo tài khoản mới hoặc Import file Save (.ao-save.json / .db) để bắt đầu!"
                : "Tạo thêm một tài khoản chơi riêng hoặc Import file Save từ máy khác:",
            AutoSize = true,
            ForeColor = Color.FromArgb(144, 205, 244),
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, 12)
        };

        var tabs = new TabControl { Dock = DockStyle.Fill };

        // Tab 1: Create new account
        var tabNew = new TabPage("1. Tạo Tài khoản Mới") { BackColor = BgCard, Padding = new Padding(16) };
        var pNew = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        pNew.Controls.Add(new Label
        {
            Text = "Tên gợi nhớ cho tài khoản (hiển thị trong Launcher):",
            AutoSize = true,
            ForeColor = FgMuted,
            Margin = new Padding(0, 4, 0, 6)
        }, 0, 0);
        _txtNewLabel = new TextBox
        {
            Dock = DockStyle.Top,
            Text = "Tài khoản 1",
            BackColor = BgInput,
            ForeColor = FgPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 10f)
        };
        pNew.Controls.Add(_txtNewLabel, 0, 1);
        pNew.Controls.Add(new Label
        {
            Text = "• Bạn có thể tạo nhiều tài khoản và đổi qua lại bất cứ lúc nào.\n• Khi vào game lần đầu, nhân vật sẽ bắt đầu từ màn Tạo nhân vật 3D chuẩn OG.",
            AutoSize = true,
            ForeColor = FgMuted,
            Margin = new Padding(0, 12, 0, 12)
        }, 0, 2);
        var btnCreate = MakeBtn("➕ Tạo Tài khoản & Tiếp tục", AccentGreen, 38);
        btnCreate.Click += (_, _) =>
        {
            IsImportMode = false;
            CreatedOrImportedAccount = null;
            DialogResult = DialogResult.OK;
        };
        pNew.Controls.Add(btnCreate, 0, 3);
        tabNew.Controls.Add(pNew);

        // Tab 2: Import save
        var tabImp = new TabPage("2. Import Save Data (.json / .db)") { BackColor = BgCard, Padding = new Padding(16) };
        var pImp = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        var rowFile = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true };
        rowFile.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rowFile.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _txtImportPath = new TextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = BgInput,
            ForeColor = FgPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 4, 8, 4)
        };
        var btnBrowse = MakeBtn("Chọn file...", AccentBlue, 30);
        btnBrowse.Click += (_, _) => BrowseSaveFile();
        rowFile.Controls.Add(_txtImportPath, 0, 0);
        rowFile.Controls.Add(btnBrowse, 1, 0);

        _lblImportPreview = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Chọn file *.ao-save.json (khuyên dùng) hoặc *.db từ máy khác để xem thông tin trước khi import.",
            ForeColor = FgMuted,
            Margin = new Padding(0, 10, 0, 10)
        };

        _btnConfirmImport = MakeBtn("📥 Import & Sử dụng Tài khoản", AccentGreen, 38);
        _btnConfirmImport.Enabled = false;
        _btnConfirmImport.Click += (_, _) =>
        {
            if (_loadedPackages is null || _loadedPackages.Count == 0) return;
            IsImportMode = true;
            DialogResult = DialogResult.OK;
        };

        pImp.Controls.Add(new Label
        {
            Text = "Định dạng hỗ trợ: AO Private Server JSON (*.ao-save.json / *.json) hoặc SQLite (*.db):",
            AutoSize = true,
            ForeColor = FgMuted
        }, 0, 0);
        pImp.Controls.Add(rowFile, 0, 1);
        pImp.Controls.Add(_lblImportPreview, 0, 2);
        pImp.Controls.Add(_btnConfirmImport, 0, 3);
        tabImp.Controls.Add(pImp);

        tabs.TabPages.Add(tabNew);
        tabs.TabPages.Add(tabImp);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Margin = new Padding(0, 10, 0, 0)
        };
        var btnCancel = MakeBtn(isMandatory ? "Thoát Launcher" : "Đóng", Color.FromArgb(55, 65, 81), 30);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.Add(btnCancel);

        root.Controls.Add(lblHeader, 0, 0);
        root.Controls.Add(tabs, 0, 1);
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
    }

    private void BrowseSaveFile()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Chọn file save AO Private Server",
            Filter = "AO Save (*.ao-save.json;*.json;*.db)|*.ao-save.json;*.json;*.db|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var pkgs = _dbMgr.LoadSavePackagesFromFile(dlg.FileName);
            _loadedPackages = pkgs;
            _txtImportPath.Text = dlg.FileName;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Hợp lệ! Tìm thấy {pkgs.Count} tài khoản trong file:");
            foreach (var p in pkgs.Take(5))
            {
                var rawState = p.State.HasValue ? p.State.Value.GetRawText() : string.Empty;
                var (lv, ch, qCnt) = DatabaseManagerService.ParseStatePreview(rawState);
                var name = string.IsNullOrWhiteSpace(p.Account.Name) ? "<Chưa đặt tên>" : p.Account.Name;
                sb.AppendLine($"  • {p.Label} | NV: {name} ({p.Account.Code}) | Lv.{lv} Ch.{ch} | Tuto:{p.CompletedTutorialDfs.Count} | Q:{qCnt}");
            }
            if (pkgs.Count > 5) sb.AppendLine($"  ... và {pkgs.Count - 5} tài khoản khác.");
            _lblImportPreview.Text = sb.ToString();
            _lblImportPreview.ForeColor = Color.LightGreen;
            _btnConfirmImport.Enabled = true;
        }
        catch (Exception ex)
        {
            _loadedPackages = null;
            _lblImportPreview.Text = $"Lỗi đọc file save: {ex.Message}";
            _lblImportPreview.ForeColor = Color.Salmon;
            _btnConfirmImport.Enabled = false;
        }
    }

    private static Button MakeBtn(string text, Color back, int height)
    {
        var btn = new Button
        {
            Text = text,
            UseMnemonic = false,
            BackColor = back,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            AutoSize = true,
            MinimumSize = new Size(110, height),
            Padding = new Padding(10, 4, 10, 4),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }
}
