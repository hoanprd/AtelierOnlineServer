using AOOfflineServer.Core.Storage;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.Services;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher;

/// <summary>
/// Mandatory first-launch onboarding modal when DB has zero accounts, styled in the
/// Atelier dark-indigo & champagne-gold theme matching the main Launcher window.
/// </summary>
public sealed class AccountOnboardingDialog : Form
{
    private readonly DatabaseManagerService _dbMgr;
    private readonly string _dbPath;
    private readonly TabControl _tabs;
    private readonly TabPage _tabNew;
    private readonly TabPage _tabImp;
    private readonly AtelierTextBox _txtNewLabel;
    private readonly AtelierTextBox _txtImportPath;
    private readonly Label _lblImportPreview;
    private readonly AtelierButton _btnPrimary;
    private List<AoAccountSavePackage>? _loadedPackages;

    public LauncherAccountInfo? CreatedOrImportedAccount { get; private set; }
    public List<AoAccountSavePackage>? PendingImportPackages => _loadedPackages;
    public bool IsImportMode { get; private set; }
    public string RequestedLabel => _txtNewLabel.Text.Trim();

    private int S(int px) => LogicalToDeviceUnits(px);

    public AccountOnboardingDialog(DatabaseManagerService dbMgr, string dbPath, bool isMandatory)
    {
        _dbMgr = dbMgr;
        _dbPath = dbPath;

        Text = isMandatory
            ? Loc.T("LNC_OB_TITLE_MANDATORY", "Welcome to Atelier Online Offline — Create or Import Account")
            : Loc.T("LNC_OB_TITLE_ADD", "Add Account / Import Save Data");
        AutoScaleMode = AutoScaleMode.None;
        Icon = AppIconHelper.GetAppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Padding = new Padding(0);
        BackColor = AtelierPalette.DeepIndigo;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 9.5f);
        ClientSize = new Size(S(640), S(438));
        MinimumSize = new Size(S(600), S(400));

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(S(18)),
            ColumnCount = 1,
            RowCount = 3,
            BackColor = AtelierPalette.DeepIndigo
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblHeader = new Label
        {
            Text = isMandatory
                ? Loc.T("LNC_OB_HDR_MANDATORY", "No local account found yet.\nCreate a new account or import an existing save (.ao-save.json / .db) to begin.")
                : Loc.T("LNC_OB_HDR_ADD", "Create a separate player account or import save data from another PC:"),
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = AtelierPalette.GoldLight,
            Font = new Font(AtelierPalette.SerifFamily, 11.2f, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, S(12))
        };

        _tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Font = new Font(AtelierPalette.UiFamily, 9.4f)
        };

        // Tab 1: Create new account
        _tabNew = new TabPage(Loc.T("LNC_OB_TAB_NEW", "1. Create New Account"))
        {
            BackColor = AtelierPalette.CardIndigo,
            ForeColor = AtelierPalette.Parchment,
            Padding = new Padding(S(16))
        };
        var pNew = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = AtelierPalette.CardIndigo
        };
        pNew.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        pNew.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pNew.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pNew.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        pNew.Controls.Add(new Label
        {
            Text = Loc.T("LNC_OB_NEW_LBL", "Display label for this account (shown inside Launcher):"),
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = AtelierPalette.Mist,
            Margin = new Padding(0, S(4), 0, S(8))
        }, 0, 0);

        _txtNewLabel = new AtelierTextBox
        {
            Dock = DockStyle.Top,
            Text = Loc.T("LNC_OB_NEW_DEFAULT", "Account 1"),
            Height = S(36),
            ScalePx = S,
            Font = new Font(AtelierPalette.UiFamily, 10.2f),
            BackColor = AtelierPalette.CardIndigo,
            Margin = new Padding(0, 0, 0, S(4))
        };
        _txtNewLabel.TextChanged += (_, _) => UpdatePrimaryButton();
        pNew.Controls.Add(_txtNewLabel, 0, 1);

        pNew.Controls.Add(new Label
        {
            Text = Loc.T("LNC_OB_NEW_NOTE", "• You can create multiple accounts and switch between them anytime.\n• On first launch, the game starts at the original 3D character creator."),
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = AtelierPalette.Mist,
            Margin = new Padding(0, S(12), 0, 0)
        }, 0, 2);
        _tabNew.Controls.Add(pNew);

        // Tab 2: Import save
        _tabImp = new TabPage(Loc.T("LNC_OB_TAB_IMP", "2. Import Save Data (.json / .db)"))
        {
            BackColor = AtelierPalette.CardIndigo,
            ForeColor = AtelierPalette.Parchment,
            Padding = new Padding(S(16))
        };
        var pImp = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = AtelierPalette.CardIndigo
        };
        pImp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        pImp.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pImp.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pImp.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        pImp.Controls.Add(new Label
        {
            Text = Loc.T("LNC_OB_IMP_LBL", "Supported formats: AO Offline Server JSON (*.ao-save.json / *.json) or SQLite (*.db):"),
            Dock = DockStyle.Fill,
            AutoSize = true,
            ForeColor = AtelierPalette.Mist,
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

        _txtImportPath = new AtelierTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            Height = S(34),
            ScalePx = S,
            BackColor = AtelierPalette.CardIndigo,
            Font = new Font(AtelierPalette.UiFamily, 9.4f),
            Margin = new Padding(0, 0, S(8), 0)
        };
        var btnBrowse = new AtelierButton
        {
            Text = Loc.T("LNC_OB_BTN_BROWSE", "Browse..."),
            Style = AtelierButtonStyle.Blue,
            Size = new Size(S(112), S(34)),
            CornerRadius = 8,
            BackColor = AtelierPalette.CardIndigo,
            Font = new Font(AtelierPalette.UiFamily, 9f, FontStyle.Bold),
            Margin = new Padding(0)
        };
        btnBrowse.Click += (_, _) => BrowseSaveFile();
        rowFile.Controls.Add(_txtImportPath, 0, 0);
        rowFile.Controls.Add(btnBrowse, 1, 0);
        pImp.Controls.Add(rowFile, 0, 1);

        _lblImportPreview = new Label
        {
            Dock = DockStyle.Fill,
            Text = Loc.T("LNC_OB_IMP_HINT", "Pick an *.ao-save.json (recommended) or *.db file to preview before importing."),
            ForeColor = AtelierPalette.Mist,
            Margin = new Padding(0, S(10), 0, 0)
        };
        pImp.Controls.Add(_lblImportPreview, 0, 2);
        _tabImp.Controls.Add(pImp);

        _tabs.TabPages.Add(_tabNew);
        _tabs.TabPages.Add(_tabImp);
        _tabs.SelectedIndexChanged += (_, _) => UpdatePrimaryButton();

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, S(12), 0, 0)
        };

        _btnPrimary = new AtelierButton
        {
            Text = Loc.T("LNC_OB_BTN_CREATE", "Create & Continue"),
            Style = AtelierButtonStyle.GoldHero,
            Size = new Size(S(218), S(40)),
            CornerRadius = 20,
            Font = new Font(AtelierPalette.UiFamily, 9.4f, FontStyle.Bold),
            Margin = new Padding(S(8), 0, 0, 0)
        };
        _btnPrimary.Click += (_, _) => OnPrimaryClicked();

        var btnCancel = new AtelierButton
        {
            Text = isMandatory ? Loc.T("LNC_BTN_EXIT", "Exit Launcher") : Loc.T("LNC_BTN_CLOSE", "Close"),
            Style = AtelierButtonStyle.Glass,
            Size = new Size(S(130), S(40)),
            CornerRadius = 20,
            Font = new Font(AtelierPalette.UiFamily, 9.2f),
            Margin = new Padding(0)
        };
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
            _btnPrimary.Text = Loc.T("LNC_OB_BTN_CREATE", "Create & Continue");
            _btnPrimary.Enabled = enabled;
            _btnPrimary.Style = enabled ? AtelierButtonStyle.GoldHero : AtelierButtonStyle.Glass;
        }
        else
        {
            bool enabled = _loadedPackages is { Count: > 0 };
            _btnPrimary.Text = Loc.T("LNC_OB_BTN_IMPORT", "Import & Use Account");
            _btnPrimary.Enabled = enabled;
            _btnPrimary.Style = enabled ? AtelierButtonStyle.GoldHero : AtelierButtonStyle.Glass;
        }
        _btnPrimary.Invalidate();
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
            Title = Loc.T("LNC_IMP_DLG_TITLE", "Select AO Offline Server Save File"),
            Filter = "AO Save (*.ao-save.json;*.json;*.db)|*.ao-save.json;*.json;*.db|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var pkgs = _dbMgr.LoadSavePackagesFromFile(dlg.FileName);
            _loadedPackages = pkgs;
            _txtImportPath.Text = dlg.FileName;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Loc.F("LNC_OB_IMP_VALID", "Valid! Found {0} account(s):", pkgs.Count));
            foreach (var p in pkgs.Take(5))
            {
                var rawState = p.State.HasValue ? p.State.Value.GetRawText() : string.Empty;
                var (lv, ch, qCnt) = DatabaseManagerService.ParseStatePreview(rawState);
                var name = string.IsNullOrWhiteSpace(p.Account.Name) ? Loc.T("LNC_CHARA_UNNAMED", "<Unnamed>") : p.Account.Name;
                sb.AppendLine($"  • {p.Label} | Chara: {name} ({p.Account.Code}) | Lv.{lv} Ch.{ch} | Tuto:{p.CompletedTutorialDfs.Count} | Q:{qCnt}");
            }
            if (pkgs.Count > 5) sb.AppendLine(Loc.F("LNC_OB_IMP_MORE", "  ... and {0} more.", pkgs.Count - 5));
            _lblImportPreview.Text = sb.ToString();
            _lblImportPreview.ForeColor = AtelierPalette.EmeraldBright;
        }
        catch (Exception ex)
        {
            _loadedPackages = null;
            _lblImportPreview.Text = Loc.F("LNC_OB_IMP_ERR", "Failed to read save file: {0}", ex.Message);
            _lblImportPreview.ForeColor = AtelierPalette.CrimsonBright;
        }
        UpdatePrimaryButton();
    }
}
