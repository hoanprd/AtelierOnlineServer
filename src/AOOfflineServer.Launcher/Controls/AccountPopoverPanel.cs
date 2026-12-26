using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using AOOfflineServer.Launcher.Services;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.Controls;

/// <summary>
/// Compact rounded dark-indigo account switcher popover rising above the bottom-left Account Pill.
/// Features a uniform 3×2 button grid and snapshot fade-in/out orchestrated by <see cref="AtelierHeroCanvas"/>.
/// </summary>
public sealed class AccountPopoverPanel : Panel
{
    private readonly FlowLayoutPanel _listPanel;
    private readonly Label _lblTitle;
    private readonly Func<int, int> _scalePx;

    public bool IsOpen => Visible;

    public event Action<LauncherAccountInfo>? AccountSelected;
    public event Action? NewAccountRequested;
    public event Action? ImportSaveRequested;
    public event Action? ExportSaveRequested;
    public event Action? RenameRequested;
    public event Action? ResetRequested;
    public event Action? DeleteRequested;

    private int S(int px) => _scalePx(px);

    public AccountPopoverPanel(Func<int, int> scalePx)
    {
        _scalePx = scalePx;

        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = AtelierPalette.DrawerSolidBg;
        Padding = new Padding(S(14));
        Visible = false;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = AtelierPalette.DrawerSolidBg,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblTitle = new Label
        {
            Text = "Accounts & Save Data",
            UseMnemonic = false,
            AutoSize = true,
            ForeColor = AtelierPalette.GoldLight,
            Font = new Font(AtelierPalette.SerifFamily, 11.2f, FontStyle.Bold),
            Margin = new Padding(S(2), 0, S(2), S(10))
        };

        _listPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = Color.FromArgb(18, 22, 34),
            Padding = new Padding(S(6)),
            Margin = new Padding(0, 0, 0, S(10))
        };

        // Uniform 3×2 TableLayoutPanel grid — every button identical width, aligned flush!
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 2,
            BackColor = AtelierPalette.DrawerSolidBg,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        for (int c = 0; c < 3; c++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333f));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(38)));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, S(32)));

        AtelierButton[] buttons =
        [
            MakeGridBtn("+ New", AtelierButtonStyle.Emerald, 0, 0, () => NewAccountRequested?.Invoke()),
            MakeGridBtn("Import Save", AtelierButtonStyle.Blue, 1, 0, () => ImportSaveRequested?.Invoke()),
            MakeGridBtn("Export JSON", AtelierButtonStyle.Glass, 2, 0, () => ExportSaveRequested?.Invoke()),
            MakeGridBtn("Rename", AtelierButtonStyle.Glass, 0, 1, () => RenameRequested?.Invoke()),
            MakeGridBtn("Reset", AtelierButtonStyle.Amber, 1, 1, () => ResetRequested?.Invoke()),
            MakeGridBtn("Delete", AtelierButtonStyle.Crimson, 2, 1, () => DeleteRequested?.Invoke())
        ];
        for (int i = 0; i < buttons.Length; i++)
            grid.Controls.Add(buttons[i], i % 3, i / 3);

        layout.Controls.Add(_lblTitle, 0, 0);
        layout.Controls.Add(_listPanel, 0, 1);
        layout.Controls.Add(grid, 0, 2);
        Controls.Add(layout);
    }

    private AtelierButton MakeGridBtn(string text, AtelierButtonStyle style, int col, int row, Action onClick)
    {
        var b = new AtelierButton
        {
            Text = text,
            Style = style,
            Dock = DockStyle.Fill,
            BackColor = AtelierPalette.DrawerSolidBg,
            CornerRadius = S(7),
            Font = new Font(AtelierPalette.UiFamily, 8.4f, FontStyle.Bold),
            Margin = new Padding(0, 0, col < 2 ? S(6) : 0, row == 0 ? S(6) : 0)
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    public void BindAccounts(IReadOnlyList<LauncherAccountInfo> accounts, long activeId)
    {
        _listPanel.SuspendLayout();
        try
        {
            _listPanel.Controls.Clear();
            int listW = Math.Max(S(240), S(392) - S(28) - S(26));
            if (accounts.Count == 0)
            {
                _listPanel.Controls.Add(new Label
                {
                    Text = "No accounts yet — click '+ New' or 'Import Save'.",
                    AutoSize = true,
                    ForeColor = AtelierPalette.Mist,
                    Padding = new Padding(S(6))
                });
            }
            else
            {
                foreach (var acc in accounts)
                {
                    bool active = acc.Id == activeId;
                    var item = new AtelierButton
                    {
                        Text = acc.DisplayName,
                        Width = listW,
                        Height = S(36),
                        CornerRadius = S(8),
                        BackColor = Color.FromArgb(18, 22, 34),
                        Style = active ? AtelierButtonStyle.GoldHero : AtelierButtonStyle.Subtle,
                        Font = new Font(AtelierPalette.UiFamily, 8.9f, active ? FontStyle.Bold : FontStyle.Regular),
                        Margin = new Padding(0, 0, 0, S(5))
                    };
                    var captured = acc;
                    item.Click += (_, _) => AccountSelected?.Invoke(captured);
                    _listPanel.Controls.Add(item);
                }
            }
        }
        finally
        {
            _listPanel.ResumeLayout();
        }
    }

    public Rectangle ComputeTargetBounds(RectangleF anchorRect)
    {
        int w = S(392);
        int h = S(320);
        int x = Math.Max(S(18), (int)anchorRect.Left);
        int y = Math.Max(S(18), (int)anchorRect.Top - h - S(12));
        return new Rectangle(x, y, w, h);
    }

    public Bitmap PrepareAndCaptureSnapshotPArgb(Rectangle targetBounds)
    {
        int offX = (Parent?.ClientSize.Width ?? targetBounds.Right) + S(24);
        Bounds = new Rectangle(offX, targetBounds.Y, targetBounds.Width, targetBounds.Height);
        ApplyRoundedRegion();
        Visible = true;
        PerformLayout();
        Update();
        var snap = CaptureRoundedPArgb();
        Visible = false;
        return snap;
    }

    public Bitmap CaptureVisibleSnapshotPArgb()
    {
        PerformLayout();
        Update();
        return CaptureRoundedPArgb();
    }

    private Bitmap CaptureRoundedPArgb()
    {
        int w = Math.Max(2, Width);
        int h = Math.Max(2, Height);
        using var raw = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        DrawToBitmap(raw, new Rectangle(0, 0, w, h));

        var fast = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(fast);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        using var path = AtelierPalette.CreateRoundedRect(new RectangleF(0.6f, 0.6f, w - 1.5f, h - 1.5f), S(10));
        g.SetClip(path);
        g.DrawImageUnscaled(raw, 0, 0);
        g.ResetClip();
        using var borderPen = new Pen(AtelierPalette.GoldBright, 1.3f);
        g.DrawPath(borderPen, path);
        return fast;
    }

    public void ShowImmediate(Rectangle targetBounds)
    {
        Bounds = targetBounds;
        ApplyRoundedRegion();
        Visible = true;
        BringToFront();
        Invalidate();
    }

    public void HideImmediate()
    {
        Visible = false;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ApplyRoundedRegion();
    }

    private void ApplyRoundedRegion()
    {
        if (Width <= 10 || Height <= 10) return;
        using var path = AtelierPalette.CreateRoundedRect(new RectangleF(0, 0, Width, Height), S(10));
        Region?.Dispose();
        Region = new Region(path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = AtelierPalette.CreateRoundedRect(new RectangleF(0.6f, 0.6f, Width - 1.5f, Height - 1.5f), S(10));
        using var pen = new Pen(AtelierPalette.GoldBright, 1.3f);
        g.DrawPath(pen, path);
    }
}
