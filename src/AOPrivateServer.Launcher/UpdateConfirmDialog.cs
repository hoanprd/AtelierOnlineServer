using AOPrivateServer.Launcher.Controls;
using AOPrivateServer.Launcher.Models;
using AOPrivateServer.Launcher.Services;
using AOPrivateServer.Launcher.Theme;

namespace AOPrivateServer.Launcher;

/// <summary>
/// Atelier-styled dark-indigo & champagne-gold dialog for confirming and tracking
/// both Online (GitHub Releases) and Offline (Discord .zip) patch updates.
/// </summary>
public sealed class UpdateConfirmDialog : Form
{
    private readonly Func<IProgress<PatchApplyProgress>, CancellationToken, Task<PatchApplyResult>>? _applyFunc;
    private readonly AtelierButton _btnApply;
    private readonly AtelierButton _btnCancel;
    private readonly ProgressBar _prg;
    private readonly Label _lblStatus;
    private CancellationTokenSource? _cts;
    private bool _running;

    public PatchApplyResult? Result { get; private set; }

    private int S(int px) => LogicalToDeviceUnits(px);

    public UpdateConfirmDialog(
        bool isOnline,
        InstalledVersionInfo installed,
        string targetVersion,
        long sizeBytes,
        int fileCount,
        bool includesLauncher,
        bool requiresApkUpdate,
        string minApkVersion,
        string apkNotice,
        IReadOnlyList<string> changelog,
        bool readOnlyPreview,
        Func<IProgress<PatchApplyProgress>, CancellationToken, Task<PatchApplyResult>>? applyFunc)
    {
        _applyFunc = applyFunc;

        Text = isOnline
            ? Loc.F("LNC_UPD_DLG_TITLE_ONLINE", "Update Available — v{0}", targetVersion)
            : Loc.F("LNC_UPD_DLG_TITLE_OFFLINE", "Apply Patch — v{0}", targetVersion);
        AutoScaleMode = AutoScaleMode.None;
        Icon = AppIconHelper.GetAppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = AtelierPalette.DeepIndigo;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 9.5f);
        ClientSize = new Size(S(600), requiresApkUpdate ? S(476) : S(412));

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(S(18)),
            ColumnCount = 1,
            RowCount = 6,
            BackColor = AtelierPalette.DeepIndigo
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblHeader = new Label
        {
            Text = $"v{installed.Version}  →  v{targetVersion}",
            AutoSize = true,
            ForeColor = AtelierPalette.GoldLight,
            Font = new Font(AtelierPalette.SerifFamily, 15.5f, FontStyle.Bold),
            Margin = new Padding(0, 0, 0, S(4))
        };

        var sizeMb = sizeBytes > 0 ? $"{sizeBytes / (1024.0 * 1024.0):F2} MB" : "—";
        var metaParts = new List<string>
        {
            isOnline ? Loc.T("LNC_UPD_SRC_ONLINE", "Source: GitHub Releases") : Loc.T("LNC_UPD_SRC_OFFLINE", "Source: Local .zip Patch"),
            Loc.F("LNC_UPD_SIZE_FMT", "Size: {0}", sizeMb)
        };
        if (fileCount > 0) metaParts.Add(Loc.F("LNC_UPD_FILES_FMT", "Files: {0}", fileCount));
        if (includesLauncher) metaParts.Add(Loc.T("LNC_UPD_RESTART_NOTE", "Includes Launcher update (auto-restart)"));

        var lblMeta = new Label
        {
            Text = string.Join("  •  ", metaParts),
            AutoSize = true,
            ForeColor = AtelierPalette.Mist,
            Font = new Font(AtelierPalette.UiFamily, 8.8f),
            Margin = new Padding(0, 0, 0, S(12))
        };

        Control apkBanner = new Panel { Height = 0, Visible = false, Margin = new Padding(0) };
        if (requiresApkUpdate)
        {
            var noticeText = string.IsNullOrWhiteSpace(apkNotice)
                ? Loc.F("LNC_UPD_APK_WARN_DEFAULT", "This update requires Client APK v{0} (installed: v{1}). Download the new APK from Discord, put it in client\\ (or drag into your emulator), then click 'Install APK'.", minApkVersion, installed.ApkVersion)
                : apkNotice;
            var pnl = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Color.FromArgb(62, 42, 18),
                Padding = new Padding(S(12), S(9), S(12), S(9)),
                Margin = new Padding(0, 0, 0, S(10))
            };
            pnl.Paint += (_, pe) =>
            {
                using var p = new Pen(AtelierPalette.GoldBright, 1f);
                pe.Graphics.DrawRectangle(p, 0, 0, pnl.Width - 1, pnl.Height - 1);
            };
            pnl.Controls.Add(new Label
            {
                Text = "⚠ " + noticeText,
                Dock = DockStyle.Fill,
                AutoSize = true,
                MaximumSize = new Size(S(540), 0),
                ForeColor = AtelierPalette.GoldLight,
                Font = new Font(AtelierPalette.UiFamily, 8.9f, FontStyle.Bold)
            });
            apkBanner = pnl;
        }

        var rtbChangelog = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = AtelierPalette.CardIndigo,
            ForeColor = AtelierPalette.Parchment,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font(AtelierPalette.UiFamily, 9.2f),
            Text = changelog.Count > 0
                ? string.Join(Environment.NewLine, changelog.Select(c => c.StartsWith("•") || c.StartsWith("-") ? c : "• " + c))
                : Loc.T("LNC_UPD_NO_CHANGELOG", "(No changelog notes provided.)"),
            Margin = new Padding(0, 0, 0, S(10))
        };

        var progPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0, 0, 0, S(10))
        };
        progPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        progPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        progPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblStatus = new Label
        {
            Text = readOnlyPreview
                ? Loc.T("LNC_UPD_DEV_READONLY", "Dev Repo Mode: preview only (installing patches onto the dev workspace is disabled).")
                : Loc.T("LNC_UPD_SAFETY_NOTE", "Your player database (ao_offline.db) will be automatically backed up before applying."),
            AutoSize = true,
            ForeColor = readOnlyPreview ? AtelierPalette.GoldMid : AtelierPalette.Mist,
            Font = new Font(AtelierPalette.UiFamily, 8.6f),
            Margin = new Padding(0, 0, 0, S(4))
        };
        _prg = new ProgressBar
        {
            Dock = DockStyle.Top,
            Height = S(14),
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Visible = false
        };
        progPanel.Controls.Add(_lblStatus, 0, 0);
        progPanel.Controls.Add(_prg, 0, 1);

        var btns = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = new Padding(0)
        };
        _btnApply = new AtelierButton
        {
            Text = isOnline
                ? Loc.T("LNC_UPD_BTN_DL_INSTALL", "Download & Install")
                : Loc.T("LNC_UPD_BTN_INSTALL", "Install Patch"),
            Style = readOnlyPreview ? AtelierButtonStyle.Glass : AtelierButtonStyle.GoldHero,
            Size = new Size(S(168), S(38)),
            CornerRadius = 19,
            Font = new Font(AtelierPalette.UiFamily, 9.2f, FontStyle.Bold),
            Enabled = !readOnlyPreview && applyFunc is not null,
            Margin = new Padding(S(8), 0, 0, 0)
        };
        _btnApply.Click += async (_, _) => await StartApplyAsync();

        _btnCancel = new AtelierButton
        {
            Text = Loc.T("LNC_BTN_CANCEL", "Cancel"),
            Style = AtelierButtonStyle.Glass,
            Size = new Size(S(98), S(38)),
            CornerRadius = 19,
            Margin = new Padding(0)
        };
        _btnCancel.Click += (_, _) =>
        {
            if (_running) _cts?.Cancel();
            else DialogResult = DialogResult.Cancel;
        };
        btns.Controls.AddRange([_btnApply, _btnCancel]);

        root.Controls.Add(lblHeader, 0, 0);
        root.Controls.Add(lblMeta, 0, 1);
        root.Controls.Add(apkBanner, 0, 2);
        root.Controls.Add(rtbChangelog, 0, 3);
        root.Controls.Add(progPanel, 0, 4);
        root.Controls.Add(btns, 0, 5);
        Controls.Add(root);
        CancelButton = _btnCancel;
    }

    private async Task StartApplyAsync()
    {
        if (_running || _applyFunc is null) return;
        _running = true;
        _btnApply.Enabled = false;
        _prg.Visible = true;
        _prg.Value = 0;
        _cts = new CancellationTokenSource();

        var prog = new Progress<PatchApplyProgress>(p =>
        {
            if (IsDisposed) return;
            _prg.Value = Math.Clamp(p.Percent, 0, 100);
            _lblStatus.Text = $"[{p.Stage}] {p.Detail}";
            _lblStatus.ForeColor = AtelierPalette.GoldLight;
        });

        try
        {
            var res = await _applyFunc(prog, _cts.Token);
            Result = res;
            if (res.Ok)
            {
                _prg.Value = 100;
                _lblStatus.Text = res.Message;
                _lblStatus.ForeColor = AtelierPalette.EmeraldBright;
                DialogResult = DialogResult.OK;
            }
            else
            {
                _lblStatus.Text = res.Message;
                _lblStatus.ForeColor = AtelierPalette.CrimsonBright;
                _btnApply.Enabled = true;
            }
        }
        catch (OperationCanceledException)
        {
            _lblStatus.Text = Loc.T("LNC_UPD_CANCELLED", "Update cancelled.");
            _lblStatus.ForeColor = AtelierPalette.GoldMid;
            _btnApply.Enabled = true;
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Error: {ex.Message}";
            _lblStatus.ForeColor = AtelierPalette.CrimsonBright;
            _btnApply.Enabled = true;
        }
        finally
        {
            _running = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_running)
        {
            e.Cancel = true;
            _cts?.Cancel();
            return;
        }
        base.OnFormClosing(e);
    }
}
