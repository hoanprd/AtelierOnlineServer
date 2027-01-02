using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Launcher.Controls;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool.Controls;

public sealed class BufferedPanel : Panel
{
    public BufferedPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
    }
}

public sealed class BufferedTableLayoutPanel : TableLayoutPanel
{
    public BufferedTableLayoutPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
    }
}

public sealed class BufferedFlowLayoutPanel : FlowLayoutPanel
{
    public BufferedFlowLayoutPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
    }
}

/// <summary>Lightweight WinForms UI smoothness helpers: redraw suspend, debounce, and coalesced async repaint.</summary>
internal static class GmUiPerf
{
    private const int WmSetRedraw = 0x000B;
    private const uint RdwInvalidate = 0x0001;
    private const uint RdwErase = 0x0004;
    private const uint RdwAllChildren = 0x0080;
    private const uint RdwFrame = 0x0400;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

    public static void BeginRedrawSuspend(Control c)
    {
        if (c.IsDisposed || !c.IsHandleCreated) return;
        SendMessage(c.Handle, WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
    }

    public static void EndRedrawResume(Control c)
    {
        if (c.IsDisposed || !c.IsHandleCreated) return;
        SendMessage(c.Handle, WmSetRedraw, new IntPtr(1), IntPtr.Zero);
        RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, RdwErase | RdwFrame | RdwInvalidate | RdwAllChildren);
    }

    public static GmDebounce AttachDebounce(Control owner, Action callback, int delayMs = 150) =>
        new(owner, callback, delayMs);

    public static Action CreateCoalescedRepaint(Control target, int intervalMs = 24)
    {
        var timer = new System.Windows.Forms.Timer { Interval = Math.Max(10, intervalMs) };
        int pending = 0;
        bool disposed = false;

        timer.Tick += (_, _) =>
        {
            timer.Stop();
            System.Threading.Interlocked.Exchange(ref pending, 0);
            if (!disposed && !target.IsDisposed && target.IsHandleCreated)
                target.Invalidate();
        };

        target.Disposed += (_, _) =>
        {
            disposed = true;
            try { timer.Stop(); timer.Dispose(); } catch { /* ignore */ }
        };

        return () =>
        {
            if (disposed || target.IsDisposed || !target.IsHandleCreated) return;
            if (System.Threading.Interlocked.Exchange(ref pending, 1) == 1) return;
            try
            {
                target.BeginInvoke(() =>
                {
                    if (disposed || target.IsDisposed) return;
                    try
                    {
                        if (!timer.Enabled) timer.Start();
                    }
                    catch (ObjectDisposedException) { }
                });
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        };
    }
}

internal sealed class GmDebounce : IDisposable
{
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Action _callback;
    private bool _disposed;

    public GmDebounce(Control owner, Action callback, int delayMs = 150)
    {
        _callback = callback;
        _timer = new System.Windows.Forms.Timer { Interval = Math.Max(16, delayMs) };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            if (!_disposed && !owner.IsDisposed)
                _callback();
        };
        owner.Disposed += (_, _) => Dispose();
    }

    public void Trigger()
    {
        if (_disposed) return;
        _timer.Stop();
        _timer.Start();
    }

    public void Cancel()
    {
        if (_disposed) return;
        _timer.Stop();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _timer.Stop(); _timer.Dispose(); } catch { /* ignore */ }
    }
}

public sealed record GmRibbonTab(string Key, string Label, GmRibbonIcon Icon);

public enum GmRibbonIcon
{
    Server,
    Accounts,
    Mail,
    Encyclopedia,
    Events,
    ShopGacha
}

/// <summary>
/// Original horizontal top Atelier Command Ribbon (6 champagne-gold tabs, zero vertical Resleriana sidebar!).
/// </summary>
public sealed class AtelierRibbonBar : Control
{
    private readonly List<GmRibbonTab> _tabs = [];
    private readonly Dictionary<string, string> _badges = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<RectangleF> _tabRects = [];
    private int _selectedIndex;
    private int _hoverIndex = -1;
    private bool _layoutDirty = true;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, int> ScalePx { get; set; } = v => v;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value < 0 || value >= _tabs.Count || value == _selectedIndex) return;
            _selectedIndex = value;
            Invalidate();
            TabSelected?.Invoke(_tabs[_selectedIndex].Key);
        }
    }

    public string SelectedKey => (_selectedIndex >= 0 && _selectedIndex < _tabs.Count) ? _tabs[_selectedIndex].Key : string.Empty;

    public event Action<string>? TabSelected;

    private int S(int px) => ScalePx(px);

    public AtelierRibbonBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = AtelierPalette.CardIndigo;
        Cursor = Cursors.Hand;
        Height = 46;
    }

    public void SetTabs(IEnumerable<GmRibbonTab> tabs)
    {
        _tabs.Clear();
        _tabs.AddRange(tabs);
        _layoutDirty = true;
        Invalidate();
    }

    public void SelectTabByKey(string key)
    {
        var idx = _tabs.FindIndex(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) SelectedIndex = idx;
    }

    public void SetBadge(string key, string? badgeText)
    {
        if (string.IsNullOrWhiteSpace(badgeText)) _badges.Remove(key);
        else _badges[key] = badgeText;
        _layoutDirty = true;
        Invalidate();
    }

    private void LayoutTabs(Graphics? g)
    {
        _tabRects.Clear();
        if (_tabs.Count == 0 || Width <= 10)
        {
            _layoutDirty = false;
            return;
        }
        int padX = S(18);
        int gap = S(8);
        float x = padX;
        float h = Height - S(8);
        float y = S(4);
        using var f = new Font(AtelierPalette.UiFamily, 9.3f, FontStyle.Bold);
        for (int i = 0; i < _tabs.Count; i++)
        {
            float labelW = g is not null
                ? g.MeasureString(_tabs[i].Label, f).Width
                : TextRenderer.MeasureText(_tabs[i].Label, f).Width;
            float badgeExtra = 0f;
            if (_badges.TryGetValue(_tabs[i].Key, out var b))
            {
                badgeExtra = (g is not null ? g.MeasureString(b, f).Width : TextRenderer.MeasureText(b, f).Width) + S(16);
            }
            float w = Math.Max(S(116), labelW + S(46) + badgeExtra);
            _tabRects.Add(new RectangleF(x, y, w, h));
            x += w + gap;
        }
        _layoutDirty = false;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _layoutDirty = true;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        _layoutDirty = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_layoutDirty) LayoutTabs(null);
        int hit = -1;
        for (int i = 0; i < _tabRects.Count; i++)
        {
            if (_tabRects[i].Contains(e.Location)) { hit = i; break; }
        }
        if (hit != _hoverIndex)
        {
            _hoverIndex = hit;
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverIndex = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (_layoutDirty) LayoutTabs(null);
        for (int i = 0; i < _tabRects.Count; i++)
        {
            if (_tabRects[i].Contains(e.Location))
            {
                SelectedIndex = i;
                break;
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (_layoutDirty) LayoutTabs(g);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using (var bg = AtelierPalette.CreateVerticalGradient(ClientRectangle, Color.FromArgb(24, 29, 46), Color.FromArgb(18, 22, 35)))
            g.FillRectangle(bg, ClientRectangle);

        using (var topLine = new Pen(Color.FromArgb(48, 216, 168, 90), 1f))
            g.DrawLine(topLine, 0, 0.5f, Width, 0.5f);
        using (var botLine = new Pen(Color.FromArgb(145, 216, 168, 90), 1.1f))
            g.DrawLine(botLine, 0, Height - 1f, Width, Height - 1f);

        using var fReg = new Font(AtelierPalette.UiFamily, 9.2f, FontStyle.Regular);
        using var fBold = new Font(AtelierPalette.UiFamily, 9.2f, FontStyle.Bold);
        using var fBadge = new Font(AtelierPalette.UiFamily, 7.6f, FontStyle.Bold);
        using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        using var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };

        for (int i = 0; i < _tabs.Count && i < _tabRects.Count; i++)
        {
            var tab = _tabs[i];
            var rc = _tabRects[i];
            bool active = i == _selectedIndex;
            bool hov = i == _hoverIndex;

            if (active || hov)
            {
                using var path = AtelierPalette.CreateRoundedRect(rc, S(8));
                var topCol = active ? Color.FromArgb(62, 216, 168, 90) : Color.FromArgb(30, 216, 168, 90);
                var botCol = active ? Color.FromArgb(28, 216, 168, 90) : Color.FromArgb(14, 216, 168, 90);
                using var fill = AtelierPalette.CreateVerticalGradient(rc, topCol, botCol);
                g.FillPath(fill, path);
                using var bPen = new Pen(active ? Color.FromArgb(190, 234, 199, 123) : Color.FromArgb(75, 216, 168, 90), active ? 1.15f : 0.9f);
                g.DrawPath(bPen, path);
            }

            Color fg = active ? AtelierPalette.GoldLight : (hov ? AtelierPalette.Parchment : AtelierPalette.Mist);
            var iconRc = new RectangleF(rc.X + S(12), rc.Y + (rc.Height - S(15)) / 2f, S(15), S(15));
            DrawRibbonIcon(g, tab.Icon, iconRc, active ? AtelierPalette.GoldMid : fg);

            var labelRc = new RectangleF(iconRc.Right + S(8), rc.Y, rc.Width - S(40), rc.Height);
            using var tb = new SolidBrush(fg);
            g.DrawString(tab.Label, active ? fBold : fReg, tb, labelRc, sf);

            if (_badges.TryGetValue(tab.Key, out var badge) && !string.IsNullOrWhiteSpace(badge))
            {
                var bSz = g.MeasureString(badge, fBadge);
                float bw = Math.Max(S(20), bSz.Width + S(10));
                float bh = S(17);
                var bRc = new RectangleF(rc.Right - bw - S(8), rc.Y + (rc.Height - bh) / 2f, bw, bh);
                using var bp = AtelierPalette.CreateRoundedRect(bRc, bh / 2f);
                using var bFill = new SolidBrush(active ? Color.FromArgb(230, 186, 138, 62) : Color.FromArgb(190, 48, 132, 102));
                g.FillPath(bFill, bp);
                using var bFg = new SolidBrush(active ? AtelierPalette.InkDark : AtelierPalette.Parchment);
                g.DrawString(badge, fBadge, bFg, bRc, sfCenter);
            }

            if (active)
            {
                float barY = Height - S(2);
                using var gBr = AtelierPalette.CreateHorizontalGradient(new RectangleF(rc.X + S(8), barY - S(2), rc.Width - S(16), S(4)), AtelierPalette.GoldDark, AtelierPalette.GoldLight);
                g.FillRectangle(gBr, rc.X + S(8), barY - S(1), rc.Width - S(16), S(3));

                float mx = rc.X + rc.Width / 2f;
                float d = S(3);
                using var dia = new SolidBrush(AtelierPalette.GoldLight);
                g.FillPolygon(dia, [new PointF(mx, barY - d * 1.4f), new PointF(mx + d, barY + 0.5f), new PointF(mx - d, barY + 0.5f)]);
            }
        }
    }

    private static void DrawRibbonIcon(Graphics g, GmRibbonIcon icon, RectangleF r, Color color)
    {
        float cx = r.X + r.Width / 2f;
        float cy = r.Y + r.Height / 2f;
        float w = r.Width;
        float h = r.Height;
        using var pen = new Pen(color, Math.Max(1.25f, w * 0.1f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (icon)
        {
            case GmRibbonIcon.Server:
                g.DrawRectangle(pen, r.X + 1, r.Y + 2, w - 2, h * 0.36f);
                g.DrawRectangle(pen, r.X + 1, r.Y + h * 0.56f, w - 2, h * 0.36f);
                g.DrawLine(pen, r.X + w * 0.25f, r.Y + h * 0.2f, r.X + w * 0.25f, r.Y + h * 0.2f + 0.5f);
                g.DrawLine(pen, r.X + w * 0.25f, r.Y + h * 0.74f, r.X + w * 0.25f, r.Y + h * 0.74f + 0.5f);
                break;
            case GmRibbonIcon.Accounts:
                g.DrawEllipse(pen, cx - w * 0.2f, r.Y + 1, w * 0.4f, h * 0.4f);
                g.DrawArc(pen, r.X + 1, r.Y + h * 0.5f, w - 2, h * 0.75f, 180, 180);
                break;
            case GmRibbonIcon.Mail:
                g.DrawRectangle(pen, r.X + 1, r.Y + 2.5f, w - 2, h - 5);
                g.DrawLines(pen, [new PointF(r.X + 1, r.Y + 3), new PointF(cx, cy + 1), new PointF(r.Right - 1, r.Y + 3)]);
                break;
            case GmRibbonIcon.Encyclopedia:
                g.DrawRectangle(pen, r.X + 1.5f, r.Y + 1.5f, w - 3, h - 3);
                g.DrawLine(pen, r.X + w * 0.32f, r.Y + 1.5f, r.X + w * 0.32f, r.Bottom - 1.5f);
                g.DrawLine(pen, r.X + w * 0.48f, r.Y + h * 0.36f, r.Right - w * 0.22f, r.Y + h * 0.36f);
                g.DrawLine(pen, r.X + w * 0.48f, r.Y + h * 0.6f, r.Right - w * 0.22f, r.Y + h * 0.6f);
                break;
            case GmRibbonIcon.Events:
                g.DrawPolygon(pen, [
                    new PointF(cx, r.Y + 1),
                    new PointF(cx + w * 0.17f, cy - h * 0.12f),
                    new PointF(r.Right - 1, cy - h * 0.08f),
                    new PointF(cx + w * 0.22f, cy + h * 0.14f),
                    new PointF(cx + w * 0.30f, r.Bottom - 1),
                    new PointF(cx, cy + h * 0.26f),
                    new PointF(cx - w * 0.30f, r.Bottom - 1),
                    new PointF(cx - w * 0.22f, cy + h * 0.14f),
                    new PointF(r.X + 1, cy - h * 0.08f),
                    new PointF(cx - w * 0.17f, cy - h * 0.12f)
                ]);
                break;
            case GmRibbonIcon.ShopGacha:
                g.DrawLines(pen, [
                    new PointF(r.X + 2, r.Y + h * 0.36f),
                    new PointF(r.X + w * 0.2f, r.Y + 1.5f),
                    new PointF(r.Right - w * 0.2f, r.Y + 1.5f),
                    new PointF(r.Right - 2, r.Y + h * 0.36f),
                    new PointF(r.Right - 2, r.Bottom - 1.5f),
                    new PointF(r.X + 2, r.Bottom - 1.5f),
                    new PointF(r.X + 2, r.Y + h * 0.36f)
                ]);
                g.DrawLine(pen, r.X + 2, r.Y + h * 0.36f, r.Right - 2, r.Y + h * 0.36f);
                break;
        }
    }
}

/// <summary>
/// Dark-indigo KPI card with vertical left champagne-gold accent bar (distinct Atelier aesthetic).
/// </summary>
public sealed class AtelierStatCard : Control
{
    private string _label = "METRIC";
    private string _value = "—";
    private string _subtitle = string.Empty;
    private Color _accent = AtelierPalette.GoldMid;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, int> ScalePx { get; set; } = v => v;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Label { get => _label; set { _label = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Value { get => _value; set { _value = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle { get => _subtitle; set { _subtitle = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color AccentColor { get => _accent; set { _accent = value; Invalidate(); } }

    private int S(int px) => ScalePx(px);

    public AtelierStatCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = AtelierPalette.DeepIndigo;
        Size = new Size(200, 88);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using (var clear = new SolidBrush(Parent?.BackColor ?? AtelierPalette.DeepIndigo))
            g.FillRectangle(clear, ClientRectangle);

        var rc = new RectangleF(0.75f, 0.75f, Width - 2f, Height - 2f);
        using var path = AtelierPalette.CreateRoundedRect(rc, S(10));
        using (var bg = AtelierPalette.CreateVerticalGradient(rc, Color.FromArgb(30, 37, 57), Color.FromArgb(22, 27, 43)))
            g.FillPath(bg, path);
        using (var border = new Pen(Color.FromArgb(95, 216, 168, 90), 1f))
            g.DrawPath(border, path);

        // Vertical gold accent bar
        var bar = new RectangleF(rc.X + S(1), rc.Y + S(10), S(3.5f > 0 ? 4 : 4), Math.Max(8, rc.Height - S(20)));
        using (var bPath = AtelierPalette.CreateRoundedRect(bar, S(2)))
        using (var bFill = AtelierPalette.CreateVerticalGradient(bar, AtelierPalette.GoldLight, _accent))
            g.FillPath(bFill, bPath);

        float lx = rc.X + S(15);
        float lw = Math.Max(10, rc.Width - S(24));
        using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using var fLbl = new Font(AtelierPalette.UiFamily, 7.6f, FontStyle.Bold);
        using var fVal = new Font(AtelierPalette.SerifFamily, 15.5f, FontStyle.Bold);
        using var fSub = new Font(AtelierPalette.UiFamily, 8.0f);
        using var brLbl = new SolidBrush(AtelierPalette.Mist);
        using var brVal = new SolidBrush(_accent == AtelierPalette.GoldMid ? AtelierPalette.GoldLight : _accent);
        using var brSub = new SolidBrush(Color.FromArgb(180, 186, 206));

        g.DrawString(_label.ToUpperInvariant(), fLbl, brLbl, new RectangleF(lx, S(10), lw, S(16)), sf);
        g.DrawString(_value, fVal, brVal, new RectangleF(lx, S(28), lw, S(30)), sf);
        if (!string.IsNullOrEmpty(_subtitle))
            g.DrawString(_subtitle, fSub, brSub, new RectangleF(lx, Height - S(25), lw, S(18)), sf);
    }
}

/// <summary>
/// Rounded dark-indigo Atelier surface panel with optional Georgia Serif title and hairline gold rule.
/// </summary>
public sealed class AtelierSectionCard : Panel
{
    private string _title = string.Empty;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, int> ScalePx { get; set; } = v => v;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get => _title; set { _title = value; UpdatePadding(); Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Control? HeaderRightControl { get; set; }

    private int S(int px) => ScalePx(px);

    public AtelierSectionCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = AtelierPalette.CardIndigo;
        Padding = new Padding(12);
    }

    public void UpdatePadding()
    {
        int top = string.IsNullOrEmpty(_title) ? S(10) : S(38);
        Padding = new Padding(S(12), top, S(12), S(10));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using (var clear = new SolidBrush(Parent?.BackColor ?? AtelierPalette.DeepIndigo))
            g.FillRectangle(clear, ClientRectangle);

        var rc = new RectangleF(0.6f, 0.6f, Width - 1.5f, Height - 1.5f);
        using var path = AtelierPalette.CreateRoundedRect(rc, S(10));
        using (var bg = AtelierPalette.CreateVerticalGradient(rc, Color.FromArgb(29, 35, 54), Color.FromArgb(23, 28, 44)))
            g.FillPath(bg, path);
        using (var border = new Pen(Color.FromArgb(100, 216, 168, 90), 1f))
            g.DrawPath(border, path);

        if (!string.IsNullOrEmpty(_title))
        {
            using var f = new Font(AtelierPalette.SerifFamily, 10.6f, FontStyle.Bold);
            using var br = new SolidBrush(AtelierPalette.GoldLight);
            using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString(_title, f, br, new RectangleF(S(14), S(6), Math.Max(40, Width - S(28)), S(26)), sf);

            using var ruleBr = AtelierPalette.CreateHorizontalGradient(
                new RectangleF(S(12), S(32), Math.Max(10, Width - S(24)), 2f),
                Color.FromArgb(165, 216, 168, 90),
                Color.FromArgb(18, 216, 168, 90));
            using var rulePen = new Pen(ruleBr, 1f);
            g.DrawLine(rulePen, S(12), S(33), Width - S(12), S(33));
        }
    }
}

/// <summary>
/// Double-buffered dark-indigo DataGridView with champagne-gold headers and zero ugly grey WinForms chrome.
/// </summary>
public sealed class AtelierDataGridView : DataGridView
{
    public AtelierDataGridView()
    {
        DoubleBuffered = true;
        BorderStyle = BorderStyle.None;
        BackgroundColor = Color.FromArgb(20, 24, 38);
        GridColor = Color.FromArgb(38, 47, 72);
        EnableHeadersVisualStyles = false;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        RowHeadersVisible = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        MultiSelect = false;
        ReadOnly = true;
        AutoGenerateColumns = false;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        ColumnHeadersHeight = 32;
        RowTemplate.Height = 30;

        ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(22, 27, 43),
            ForeColor = AtelierPalette.GoldMid,
            SelectionBackColor = Color.FromArgb(22, 27, 43),
            SelectionForeColor = AtelierPalette.GoldMid,
            Font = new Font(AtelierPalette.UiFamily, 8.6f, FontStyle.Bold),
            Padding = new Padding(6, 0, 4, 0),
            Alignment = DataGridViewContentAlignment.MiddleLeft
        };
        DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(25, 31, 48),
            ForeColor = AtelierPalette.Parchment,
            SelectionBackColor = Color.FromArgb(72, 58, 38),
            SelectionForeColor = AtelierPalette.GoldLight,
            Font = new Font(AtelierPalette.UiFamily, 8.8f),
            Padding = new Padding(6, 2, 4, 2)
        };
        AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(30, 37, 56),
            ForeColor = AtelierPalette.Parchment,
            SelectionBackColor = Color.FromArgb(72, 58, 38),
            SelectionForeColor = AtelierPalette.GoldLight
        };

        CellPainting += OnCustomCellPainting;
    }

    private void OnCustomCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex == -1 && e.ColumnIndex >= 0 && e.Graphics is not null)
        {
            e.PaintBackground(e.CellBounds, false);
            using (var bg = AtelierPalette.CreateVerticalGradient(e.CellBounds, Color.FromArgb(28, 34, 53), Color.FromArgb(20, 25, 39)))
                e.Graphics.FillRectangle(bg, e.CellBounds);
            using (var goldLine = new Pen(Color.FromArgb(145, 216, 168, 90), 1f))
                e.Graphics.DrawLine(goldLine, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
            e.PaintContent(e.CellBounds);
            e.Handled = true;
        }
    }
}

/// <summary>
/// Tiny rounded status pill badge (Online / Idle / Offline / Protected / Servable / Unserved / etc.).
/// </summary>
public sealed class AtelierPillBadge : Control
{
    private Color _dotColor = AtelierPalette.EmeraldBright;
    private bool _showDot = true;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, int> ScalePx { get; set; } = v => v;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color DotColor { get => _dotColor; set { _dotColor = value; Invalidate(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowDot { get => _showDot; set { _showDot = value; Invalidate(); } }

    private int S(int px) => ScalePx(px);

    public AtelierPillBadge()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = AtelierPalette.DeepIndigo;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 8.2f, FontStyle.Bold);
        Size = new Size(160, 26);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using (var clear = new SolidBrush(Parent?.BackColor ?? AtelierPalette.DeepIndigo))
            g.FillRectangle(clear, ClientRectangle);

        var rc = new RectangleF(0.6f, 0.6f, Width - 1.5f, Height - 1.5f);
        using var path = AtelierPalette.CreateRoundedRect(rc, rc.Height / 2f);
        using (var fill = new SolidBrush(Color.FromArgb(42, _dotColor.R, _dotColor.G, _dotColor.B)))
            g.FillPath(fill, path);
        using (var border = new Pen(Color.FromArgb(145, _dotColor.R, _dotColor.G, _dotColor.B), 1f))
            g.DrawPath(border, path);

        float textX = rc.X + S(10);
        if (_showDot)
        {
            float d = S(7);
            using var dot = new SolidBrush(_dotColor);
            g.FillEllipse(dot, rc.X + S(10), rc.Y + (rc.Height - d) / 2f, d, d);
            textX = rc.X + S(22);
        }
        using var tb = new SolidBrush(ForeColor);
        using var sf = new StringFormat { Alignment = _showDot ? StringAlignment.Near : StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString(Text, Font, tb, new RectangleF(textX, rc.Y, Math.Max(4, rc.Right - textX - S(8)), rc.Height), sf);
    }
}

/// <summary>
/// Real-time stacked horizontal rate bar visualizing Gacha drop distribution by rarity & Pickup.
/// </summary>
public sealed class AtelierRateBar : Control
{
    private double _s5, _s4, _s3, _other, _pickup;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, int> ScalePx { get; set; } = v => v;

    private int S(int px) => ScalePx(px);

    public AtelierRateBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = AtelierPalette.CardIndigo;
        Height = 44;
    }

    public void SetRates(IEnumerable<GmGachaPoolEntry> entries)
    {
        double total = 0, w5 = 0, w4 = 0, w3 = 0, wo = 0, wp = 0;
        foreach (var e in entries)
        {
            if (e.Weight <= 0) continue;
            total += e.Weight;
            if (e.IsPickup) wp += e.Weight;
            if (e.Grade >= 5) w5 += e.Weight;
            else if (e.Grade == 4) w4 += e.Weight;
            else if (e.Grade == 3) w3 += e.Weight;
            else wo += e.Weight;
        }
        if (total <= 0) { _s5 = _s4 = _s3 = _other = _pickup = 0; }
        else
        {
            _s5 = w5 * 100.0 / total;
            _s4 = w4 * 100.0 / total;
            _s3 = w3 * 100.0 / total;
            _other = wo * 100.0 / total;
            _pickup = wp * 100.0 / total;
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using (var clear = new SolidBrush(Parent?.BackColor ?? AtelierPalette.CardIndigo))
            g.FillRectangle(clear, ClientRectangle);

        var barRc = new RectangleF(1, S(3), Math.Max(10, Width - 2), S(14));
        using var track = AtelierPalette.CreateRoundedRect(barRc, S(7));
        using (var bg = new SolidBrush(AtelierPalette.InputIndigo))
            g.FillPath(bg, track);

        (double Pct, Color Col, string Name)[] segs =
        [
            (_s5, Color.FromArgb(242, 198, 92), "5★"),
            (_s4, Color.FromArgb(180, 132, 236), "4★"),
            (_s3, Color.FromArgb(94, 168, 240), "3★"),
            (_other, Color.FromArgb(66, 176, 160), "1-2★")
        ];

        var oldClip = g.Clip;
        g.SetClip(track, CombineMode.Intersect);
        float x = barRc.X;
        foreach (var (pct, col, _) in segs)
        {
            if (pct <= 0.01) continue;
            float sw = (float)(barRc.Width * (pct / 100.0));
            using var br = new SolidBrush(col);
            g.FillRectangle(br, x, barRc.Y, sw + 0.5f, barRc.Height);
            x += sw;
        }
        g.Clip = oldClip;

        using (var bPen = new Pen(Color.FromArgb(120, 216, 168, 90), 1f))
            g.DrawPath(bPen, track);

        using var f = new Font(AtelierPalette.UiFamily, 7.9f, FontStyle.Bold);
        using var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        float lx = S(2);
        float ly = S(21);
        foreach (var (pct, col, name) in segs)
        {
            using var dot = new SolidBrush(col);
            g.FillEllipse(dot, lx, ly + S(5), S(8), S(8));
            string txt = $"{name}: {pct:0.0}%";
            var sz = g.MeasureString(txt, f);
            using var tb = new SolidBrush(AtelierPalette.Parchment);
            g.DrawString(txt, f, tb, new RectangleF(lx + S(11), ly, sz.Width + S(4), S(18)), sf);
            lx += sz.Width + S(24);
        }
        string pTxt = $"Pickup: {_pickup:0.0}%";
        using var pBr = new SolidBrush(AtelierPalette.GoldLight);
        g.DrawString(pTxt, f, pBr, new RectangleF(lx + S(2), ly, Math.Max(40, Width - lx), S(18)), sf);
    }
}

/// <summary>
/// Searchable icon picker modal supporting Item / Wealth / Character / Trait selection.
/// </summary>
public sealed class AtelierItemPickerDialog : Form
{
    private readonly Func<int, int> _scalePx;
    private readonly GmIconCache _icons;
    private readonly List<GmCatalogItem> _allItems;
    private readonly AtelierTextBox _txtSearch;
    private readonly AtelierDropdown _cmbMode;
    private readonly AtelierDataGridView _grid;
    private readonly Action _repaintGrid;
    private readonly GmDebounce _searchDebounce;
    private readonly PictureBox _picPreview;
    private readonly Label _lblDetail;
    private List<GmCatalogItem> _filtered = [];

    public GmCatalogItem? SelectedItem { get; private set; }

    private int S(int px) => _scalePx(px);

    public AtelierItemPickerDialog(
        Func<int, int> scalePx,
        GmIconCache icons,
        IReadOnlyList<GmCatalogItem> catalog,
        string initialKind = "item",
        bool allowKindSwitch = true,
        string title = "Pick Item / Wealth / Character / Trait")
    {
        _scalePx = scalePx;
        _icons = icons;
        _allItems = [.. catalog];

        Text = title;
        AutoScaleMode = AutoScaleMode.None;
        Icon = AppIconHelper.GetAppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = AtelierPalette.DeepIndigo;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 9.2f);
        ClientSize = new Size(S(840), S(560));

        var root = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(14)), ColumnCount = 1, RowCount = 3, BackColor = AtelierPalette.DeepIndigo };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var topBar = new BufferedTableLayoutPanel { Dock = DockStyle.Top, Height = S(40), ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, S(10)) };
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(168)));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        topBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _cmbMode = new AtelierDropdown { Dock = DockStyle.Fill, ScalePx = _scalePx, Enabled = allowKindSwitch, Margin = new Padding(0, 0, S(10), 0), BackColor = AtelierPalette.DeepIndigo };
        _cmbMode.Items.AddRange(["All", "Items", "Wealth", "Characters", "Traits"]);
        _cmbMode.SelectedIndex = initialKind.ToLowerInvariant() switch
        {
            "item" => 1,
            "wealth" => 2,
            "chara" => 3,
            "trait" => 4,
            _ => 0
        };
        _cmbMode.SelectedIndexChanged += (_, _) => { _searchDebounce?.Cancel(); ApplyFilter(); };

        _txtSearch = new AtelierTextBox { Dock = DockStyle.Fill, ScalePx = _scalePx, PlaceholderText = "Search by ID (DF), English name, or Japanese name...", BackColor = AtelierPalette.DeepIndigo };
        _searchDebounce = GmUiPerf.AttachDebounce(this, ApplyFilter, 150);
        _txtSearch.TextChanged += (_, _) => _searchDebounce.Trigger();

        topBar.Controls.Add(_cmbMode, 0, 0);
        topBar.Controls.Add(_txtSearch, 1, 0);

        var body = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2, SplitterWidth = S(8), BackColor = AtelierPalette.DeepIndigo };
        body.Panel1.BackColor = AtelierPalette.CardIndigo;
        body.Panel2.BackColor = AtelierPalette.CardIndigo;
        body.Panel2.Padding = new Padding(S(12));

        _grid = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(36) } };
        _repaintGrid = GmUiPerf.CreateCoalescedRepaint(_grid);
        _grid.Columns.Add(new DataGridViewImageColumn { HeaderText = "", Width = S(42), ImageLayout = DataGridViewImageCellLayout.Zoom });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Type", Width = S(64) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "DF ID", Width = S(86) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Name (EN / JP)", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _grid.CellValueNeeded += OnGridCellValueNeeded;
        _grid.SelectionChanged += (_, _) => UpdatePreview();
        _grid.CellDoubleClick += (_, _) => CommitSelection();
        body.Panel1.Controls.Add(_grid);

        _picPreview = new PictureBox { Size = new Size(S(72), S(72)), Location = new Point(S(12), S(12)), SizeMode = PictureBoxSizeMode.Zoom, BackColor = AtelierPalette.InputIndigo };
        _lblDetail = new Label { Location = new Point(S(12), S(96)), Size = new Size(S(220), S(320)), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, ForeColor = AtelierPalette.Parchment, Font = new Font(AtelierPalette.UiFamily, 8.7f), UseMnemonic = false };
        body.Panel2.Controls.AddRange([_picPreview, _lblDetail]);

        bool pickerSplitReady = false;
        void EnsurePickerSplit()
        {
            if (pickerSplitReady || body.Width <= S(520)) return;
            body.Panel2MinSize = S(220);
            body.SplitterDistance = Math.Clamp(body.Width - S(260), S(340), body.Width - S(240));
            _lblDetail.Size = new Size(Math.Max(S(180), body.Panel2.ClientSize.Width - S(24)), Math.Max(S(180), body.Panel2.ClientSize.Height - S(108)));
            pickerSplitReady = true;
        }
        body.Resize += (_, _) => EnsurePickerSplit();
        Shown += (_, _) => EnsurePickerSplit();

        var footer = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0, S(10), 0, 0), BackColor = AtelierPalette.DeepIndigo };
        var btnOk = new AtelierButton { Text = "Select", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(116), S(36)), CornerRadius = 18, Margin = new Padding(S(8), 0, 0, 0), BackColor = AtelierPalette.DeepIndigo };
        var btnCancel = new AtelierButton { Text = "Cancel", Style = AtelierButtonStyle.Glass, Size = new Size(S(96), S(36)), CornerRadius = 18, BackColor = AtelierPalette.DeepIndigo };
        btnOk.Click += (_, _) => CommitSelection();
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnOk, btnCancel]);

        root.Controls.Add(topBar, 0, 0);
        root.Controls.Add(body, 0, 1);
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
        AcceptButton = btnOk;
        CancelButton = btnCancel;

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var mode = _cmbMode.SelectedIndex switch { 1 => "item", 2 => "wealth", 3 => "chara", 4 => "trait", _ => "all" };
        var q = _txtSearch.Text.Trim();
        _filtered = _allItems.Where(it =>
        {
            if (mode != "all" && !string.Equals(it.Kind, mode, StringComparison.OrdinalIgnoreCase))
                return false;
            if (string.IsNullOrEmpty(q)) return true;
            return it.Df.ToString().Contains(q, StringComparison.OrdinalIgnoreCase)
                || it.NameEn.Contains(q, StringComparison.OrdinalIgnoreCase)
                || it.NameJp.Contains(q, StringComparison.OrdinalIgnoreCase)
                || it.CategName.Contains(q, StringComparison.OrdinalIgnoreCase);
        }).ToList();

        _grid.RowCount = _filtered.Count;
        if (_filtered.Count > 0)
        {
            _grid.ClearSelection();
            _grid.Rows[0].Selected = true;
            _grid.CurrentCell = _grid.Rows[0].Cells[2];
        }
        _grid.Invalidate();
        UpdatePreview();
    }

    private void OnGridCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _filtered.Count) return;
        var it = _filtered[e.RowIndex];
        e.Value = e.ColumnIndex switch
        {
            0 => _icons.GetOrQueue(it.Kind, it.Df, _repaintGrid),
            1 => it.Kind.ToUpperInvariant(),
            2 => it.Df,
            3 => it.BilingualName,
            _ => string.Empty
        };
    }

    private void UpdatePreview()
    {
        var it = GetCurrentItem();
        if (it is null)
        {
            _picPreview.Image = null;
            _lblDetail.Text = "No matching entries.";
            return;
        }
        _picPreview.Image = _icons.GetOrQueue(it.Kind, it.Df, () => { if (!IsDisposed && IsHandleCreated) BeginInvoke(UpdatePreview); });
        var desc = !string.IsNullOrWhiteSpace(it.DescEn) ? it.DescEn : it.DescJp;
        _lblDetail.Text =
            $"{it.NameEn}\n{it.NameJp}\n\n" +
            $"Kind : {it.Kind.ToUpperInvariant()}\n" +
            $"DF   : {it.Df}\n" +
            $"Cat  : {it.Categ} ({it.CategName})\n" +
            (it.Extra is not null && it.Kind == "trait" ? $"EquipValid: {it.Extra.EquipValid}\n" : string.Empty) +
            (string.IsNullOrWhiteSpace(desc) ? string.Empty : $"\n{desc}");
    }

    private GmCatalogItem? GetCurrentItem()
    {
        if (_grid.CurrentRow is null) return null;
        int idx = _grid.CurrentRow.Index;
        return idx >= 0 && idx < _filtered.Count ? _filtered[idx] : null;
    }

    private void CommitSelection()
    {
        var it = GetCurrentItem();
        if (it is null) return;
        SelectedItem = it;
        DialogResult = DialogResult.OK;
    }
}

public sealed record GmQuickJumpEntry(string Category, string Label, string Subtitle, string TargetTab, int? TargetId = null, long? TargetPlayerId = null);

/// <summary>
/// Ctrl+K command palette to jump instantly to any GM tab, Account, Event, ShopDF, GachaDF, or Encyclopedia item.
/// </summary>
public sealed class AtelierQuickJumpDialog : Form
{
    private readonly Func<int, int> _scalePx;
    private readonly List<GmQuickJumpEntry> _entries;
    private readonly AtelierTextBox _txtQuery;
    private readonly AtelierDataGridView _grid;
    private List<GmQuickJumpEntry> _filtered = [];

    public GmQuickJumpEntry? SelectedEntry { get; private set; }

    private int S(int px) => _scalePx(px);

    public AtelierQuickJumpDialog(Func<int, int> scalePx, IReadOnlyList<GmQuickJumpEntry> entries)
    {
        _scalePx = scalePx;
        _entries = [.. entries];

        Text = "Quick Jump (Ctrl+K)";
        AutoScaleMode = AutoScaleMode.None;
        Icon = AppIconHelper.GetAppIcon();
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = AtelierPalette.DeepIndigo;
        ForeColor = AtelierPalette.Parchment;
        ClientSize = new Size(S(600), S(430));

        var root = new BufferedTableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(S(14)), ColumnCount = 1, RowCount = 3, BackColor = AtelierPalette.DeepIndigo };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtQuery = new AtelierTextBox { Dock = DockStyle.Top, Height = S(36), ScalePx = _scalePx, PlaceholderText = "Type tab name, EventID, ShopDF, GachaDF, ItemDF, or player name...", Margin = new Padding(0, 0, 0, S(10)), BackColor = AtelierPalette.DeepIndigo };
        var queryDebounce = GmUiPerf.AttachDebounce(this, ApplyFilter, 150);
        _txtQuery.TextChanged += (_, _) => queryDebounce.Trigger();

        _grid = new AtelierDataGridView { Dock = DockStyle.Fill, VirtualMode = true, RowTemplate = { Height = S(32) } };
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Scope", Width = S(92) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Target", Width = S(220) });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Detail", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
        _grid.CellValueNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _filtered.Count) return;
            var en = _filtered[e.RowIndex];
            e.Value = e.ColumnIndex switch { 0 => en.Category, 1 => en.Label, 2 => en.Subtitle, _ => string.Empty };
        };
        _grid.CellDoubleClick += (_, _) => Commit();

        var footer = new BufferedFlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, S(10), 0, 0), BackColor = AtelierPalette.DeepIndigo };
        var btnGo = new AtelierButton { Text = "Jump", Style = AtelierButtonStyle.GoldHero, Size = new Size(S(96), S(34)), CornerRadius = 17, Margin = new Padding(S(8), 0, 0, 0), BackColor = AtelierPalette.DeepIndigo };
        var btnCancel = new AtelierButton { Text = "Close", Style = AtelierButtonStyle.Glass, Size = new Size(S(86), S(34)), CornerRadius = 17, BackColor = AtelierPalette.DeepIndigo };
        btnGo.Click += (_, _) => Commit();
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnGo, btnCancel]);

        root.Controls.Add(_txtQuery, 0, 0);
        root.Controls.Add(_grid, 0, 1);
        root.Controls.Add(footer, 0, 2);
        Controls.Add(root);
        AcceptButton = btnGo;
        CancelButton = btnCancel;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = _txtQuery.Text.Trim();
        _filtered = (string.IsNullOrEmpty(q)
            ? _entries.Take(120)
            : _entries.Where(x =>
                x.Category.Contains(q, StringComparison.OrdinalIgnoreCase)
                || x.Label.Contains(q, StringComparison.OrdinalIgnoreCase)
                || x.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(120)).ToList();
        _grid.RowCount = _filtered.Count;
        if (_filtered.Count > 0)
        {
            _grid.ClearSelection();
            _grid.Rows[0].Selected = true;
            _grid.CurrentCell = _grid.Rows[0].Cells[1];
        }
        _grid.Invalidate();
    }

    private void Commit()
    {
        if (_grid.CurrentRow is null) return;
        int idx = _grid.CurrentRow.Index;
        if (idx < 0 || idx >= _filtered.Count) return;
        SelectedEntry = _filtered[idx];
        DialogResult = DialogResult.OK;
    }
}
