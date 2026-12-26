using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.Controls;

/// <summary>
/// Sleek right-side dark-indigo glass Drawer containing all secondary Launcher controls.
/// Snapshot-animated by <see cref="AtelierHeroCanvas"/> at 60+ FPS with zero Win32 child-HWND lag!
/// </summary>
public sealed class SlideDrawerPanel : Panel
{
    private readonly List<(string Key, string Label, Panel Page)> _tabs = [];
    private readonly Panel _tabHeader;
    private readonly Panel _contentHost;
    private readonly Label _lblTitle;
    private readonly AtelierButton _btnClose;
    private readonly Func<int, int> _scalePx;
    private readonly int _targetWidth;

    private string _activeKey = string.Empty;

    public bool IsOpen { get; private set; }
    public string ActiveTabKey => _activeKey;

    public event Action? CloseRequested;

    private int S(int px) => _scalePx(px);

    public SlideDrawerPanel(Func<int, int> scalePx, int logicalWidth = 440)
    {
        _scalePx = scalePx;
        _targetWidth = logicalWidth;

        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = AtelierPalette.DrawerSolidBg;
        Visible = false;

        var headerBg = Color.FromArgb(20, 24, 38);

        // Properly DPI-scaled top bar so serif title never clips at 125%/150% scaling
        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = S(56),
            BackColor = headerBg,
            Padding = new Padding(S(18), S(10), S(14), S(8))
        };
        _lblTitle = new Label
        {
            Text = "Menu",
            UseMnemonic = false,
            AutoSize = false,
            Dock = DockStyle.Fill,
            ForeColor = AtelierPalette.GoldLight,
            Font = new Font(AtelierPalette.SerifFamily, 13.2f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var closeHost = new Panel
        {
            Dock = DockStyle.Right,
            Width = S(36),
            BackColor = headerBg,
            Padding = new Padding(0, S(2), 0, S(2))
        };
        _btnClose = new AtelierButton
        {
            Text = "×",
            Size = new Size(S(34), S(34)),
            Location = new Point(S(1), S(2)),
            CornerRadius = S(17),
            Style = AtelierButtonStyle.Subtle,
            BackColor = headerBg,
            Font = new Font(AtelierPalette.UiFamily, 11.5f, FontStyle.Bold)
        };
        _btnClose.Click += (_, _) => CloseRequested?.Invoke();
        closeHost.Controls.Add(_btnClose);
        topBar.Controls.Add(_lblTitle);
        topBar.Controls.Add(closeHost);

        // Custom-painted slim tab strip with champagne-gold underline indicator
        _tabHeader = new Panel { Dock = DockStyle.Top, Height = S(40), BackColor = headerBg };
        _tabHeader.Paint += PaintTabHeader;
        _tabHeader.MouseClick += OnTabHeaderClick;
        _tabHeader.Cursor = Cursors.Hand;

        _contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = AtelierPalette.DrawerSolidBg,
            Padding = new Padding(S(16), S(10), S(16), S(12))
        };

        Controls.Add(_contentHost);
        Controls.Add(_tabHeader);
        Controls.Add(topBar);
    }

    public void AddTab(string key, string label, Panel contentPage)
    {
        contentPage.Dock = DockStyle.Fill;
        contentPage.BackColor = AtelierPalette.DrawerSolidBg;
        contentPage.Visible = false;
        _tabs.Add((key, label, contentPage));
        _contentHost.Controls.Add(contentPage);
        if (_tabs.Count == 1)
            SelectTab(key);
        _tabHeader.Invalidate();
    }

    public void SelectTab(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        _activeKey = key;
        foreach (var t in _tabs)
        {
            bool match = string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase);
            t.Page.Visible = match;
            if (match) _lblTitle.Text = t.Label;
        }
        _tabHeader.Invalidate();
    }

    public Rectangle ComputeTargetBounds(Size parentClientSize)
    {
        int w = Math.Min(S(_targetWidth), Math.Max(S(320), parentClientSize.Width - S(40)));
        return new Rectangle(parentClientSize.Width - w, 0, w, parentClientSize.Height);
    }

    public Bitmap PrepareAndCaptureSnapshotPArgb(string tabKey, Rectangle targetBounds)
    {
        SelectTab(tabKey);
        int offX = (Parent?.ClientSize.Width ?? targetBounds.Right) + S(24);
        Bounds = new Rectangle(offX, 0, targetBounds.Width, targetBounds.Height);
        Visible = true;
        PerformLayout();
        Update();
        var snap = CaptureToPArgb();
        Visible = false;
        return snap;
    }

    public Bitmap CaptureVisibleSnapshotPArgb()
    {
        PerformLayout();
        Update();
        return CaptureToPArgb();
    }

    private Bitmap CaptureToPArgb()
    {
        int w = Math.Max(2, Width);
        int h = Math.Max(2, Height);
        using var raw = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        DrawToBitmap(raw, new Rectangle(0, 0, w, h));

        var fast = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(fast);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImageUnscaled(raw, 0, 0);
        // Ensure crisp left-edge champagne-gold seam is baked into the sliding bitmap
        using var border = new Pen(Color.FromArgb(145, 216, 168, 90), 1.4f);
        g.CompositingMode = CompositingMode.SourceOver;
        g.DrawLine(border, 0.5f, 0, 0.5f, h);
        return fast;
    }

    public void ShowImmediate(Rectangle targetBounds)
    {
        IsOpen = true;
        Bounds = targetBounds;
        Visible = true;
        BringToFront();
        Invalidate();
    }

    public void HideImmediate()
    {
        IsOpen = false;
        Visible = false;
    }

    public void RepositionForParentResize()
    {
        if (Parent is null || !IsOpen) return;
        Bounds = ComputeTargetBounds(Parent.ClientSize);
    }

    private void PaintTabHeader(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using var botPen = new Pen(Color.FromArgb(65, 216, 168, 90), 1f);
        g.DrawLine(botPen, 0, _tabHeader.Height - 1, _tabHeader.Width, _tabHeader.Height - 1);

        if (_tabs.Count == 0) return;
        float tabW = _tabHeader.Width / (float)_tabs.Count;
        using var sfC = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap,
            Trimming = StringTrimming.EllipsisCharacter
        };

        for (int i = 0; i < _tabs.Count; i++)
        {
            var t = _tabs[i];
            bool active = string.Equals(t.Key, _activeKey, StringComparison.OrdinalIgnoreCase);
            var rc = new RectangleF(i * tabW, 0, tabW, _tabHeader.Height - S(2));
            using var f = new Font(AtelierPalette.UiFamily, 8.6f, active ? FontStyle.Bold : FontStyle.Regular);
            using var br = new SolidBrush(active ? AtelierPalette.GoldLight : AtelierPalette.Mist);
            g.DrawString(t.Label, f, br, rc, sfC);

            if (active)
            {
                using var indPen = new Pen(AtelierPalette.GoldBright, 2.5f);
                g.DrawLine(indPen, rc.X + S(8), _tabHeader.Height - S(2), rc.Right - S(8), _tabHeader.Height - S(2));
            }
        }
    }

    private void OnTabHeaderClick(object? sender, MouseEventArgs e)
    {
        if (_tabs.Count == 0) return;
        float tabW = _tabHeader.Width / (float)_tabs.Count;
        int idx = Math.Clamp((int)(e.X / tabW), 0, _tabs.Count - 1);
        SelectTab(_tabs[idx].Key);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var border = new Pen(Color.FromArgb(145, 216, 168, 90), 1.4f);
        e.Graphics.DrawLine(border, 0.5f, 0, 0.5f, Height);
    }
}
