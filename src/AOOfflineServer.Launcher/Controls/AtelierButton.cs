using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.Controls;

public enum AtelierButtonStyle
{
    GoldHero,
    Emerald,
    Crimson,
    Glass,
    Subtle,
    Amber,
    Blue
}

public enum AtelierButtonIcon
{
    None,
    Play,
    Stop,
    Menu,
    Settings,
    Download,
    Refresh,
    Folder,
    Plus,
    Shield,
    Package
}

/// <summary>
/// Custom owner-drawn double-buffered rounded button with Atelier dark-indigo & champagne-gold styling.
/// Eliminates flat default WinForms button chrome across drawers and dialogs.
/// </summary>
public sealed class AtelierButton : Control, IButtonControl
{
    private bool _hovered;
    private bool _pressed;
    private bool _isDefault;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DialogResult DialogResult { get; set; } = DialogResult.None;

    public void NotifyDefault(bool value)
    {
        if (_isDefault != value)
        {
            _isDefault = value;
            Invalidate();
        }
    }

    public void PerformClick()
    {
        if (CanSelect && Enabled)
            OnClick(EventArgs.Empty);
    }

    private AtelierButtonStyle _style = AtelierButtonStyle.Glass;
    private AtelierButtonIcon _vectorIcon = AtelierButtonIcon.None;
    private int _cornerRadius = 8;
    private bool _useSerifFont;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AtelierButtonStyle Style
    {
        get => _style;
        set
        {
            if (_style == value) return;
            _style = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AtelierButtonIcon VectorIcon
    {
        get => _vectorIcon;
        set
        {
            if (_vectorIcon == value) return;
            _vectorIcon = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (_cornerRadius == value) return;
            _cornerRadius = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool UseSerifFont
    {
        get => _useSerifFont;
        set
        {
            if (_useSerifFont == value) return;
            _useSerifFont = value;
            Invalidate();
        }
    }

    public AtelierButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        ForeColor = AtelierPalette.Parchment;
        Cursor = Cursors.Hand;
        Font = new Font(AtelierPalette.UiFamily, 9f, FontStyle.Regular);
        Size = new Size(120, 34);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        // Avoid redundant parent erase chains when hosted on opaque drawer/popover surfaces
        if (BackColor != Color.Transparent)
        {
            using var clearBr = new SolidBrush(BackColor);
            g.FillRectangle(clearBr, ClientRectangle);
        }

        var rect = new RectangleF(0.75f, 0.75f, Math.Max(2f, Width - 2f), Math.Max(2f, Height - 2f));
        float rad = Math.Min(CornerRadius, rect.Height / 2f);
        using var path = AtelierPalette.CreateRoundedRect(rect, rad);

        var (cTop, cBot, border, fg) = ResolveColors();
        if (_pressed && Enabled)
        {
            cTop = Darken(cTop, 0.14f);
            cBot = Darken(cBot, 0.14f);
        }
        else if (_hovered && Enabled)
        {
            cTop = Lighten(cTop, 0.10f);
            cBot = Lighten(cBot, 0.08f);
        }

        using (var br = AtelierPalette.CreateVerticalGradient(rect, cTop, cBot))
        {
            g.FillPath(br, path);
        }

        if (Style == AtelierButtonStyle.GoldHero && Enabled)
        {
            var inner = RectangleF.Inflate(rect, -1.5f, -1.5f);
            using var ip = AtelierPalette.CreateRoundedRect(inner, Math.Max(2f, rad - 1.5f));
            using var innerPen = new Pen(Color.FromArgb(120, 255, 250, 232), 1f);
            g.DrawPath(innerPen, ip);
        }

        using (var pen = new Pen(border, _hovered && Enabled ? 1.4f : 1f))
        {
            g.DrawPath(pen, path);
        }

        var contentRect = new RectangleF(rect.X + 8f, rect.Y, Math.Max(1f, rect.Width - 16f), rect.Height);
        var textColor = Enabled ? fg : Color.FromArgb(110, fg.R, fg.G, fg.B);

        if (VectorIcon != AtelierButtonIcon.None)
        {
            float iconSize = Math.Min(15f, rect.Height * 0.46f);
            bool hasText = !string.IsNullOrWhiteSpace(Text);
            if (!hasText)
            {
                DrawVectorIcon(g, VectorIcon, new RectangleF(rect.X + (rect.Width - iconSize) / 2f, rect.Y + (rect.Height - iconSize) / 2f, iconSize, iconSize), textColor);
                return;
            }
            var measured = g.MeasureString(Text, Font);
            float gap = 6f;
            float totalW = iconSize + gap + measured.Width;
            float startX = Math.Max(rect.X + 8f, rect.X + (rect.Width - totalW) / 2f);
            DrawVectorIcon(g, VectorIcon, new RectangleF(startX, rect.Y + (rect.Height - iconSize) / 2f, iconSize, iconSize), textColor);
            contentRect = new RectangleF(startX + iconSize + gap, rect.Y, Math.Max(1f, rect.Right - (startX + iconSize + gap) - 6f), rect.Height);
            using var sfLeft = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using var tb = new SolidBrush(textColor);
            g.DrawString(Text, Font, tb, contentRect, sfLeft);
            return;
        }

        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using var tBrush = new SolidBrush(textColor);
        g.DrawString(Text, Font, tBrush, contentRect, sf);
    }

    private (Color Top, Color Bot, Color Border, Color Fg) ResolveColors() => Style switch
    {
        AtelierButtonStyle.GoldHero => (
            AtelierPalette.GoldLight,
            AtelierPalette.GoldDark,
            Color.FromArgb(220, 255, 244, 212),
            AtelierPalette.InkDark),
        AtelierButtonStyle.Emerald => (
            AtelierPalette.EmeraldTop,
            AtelierPalette.EmeraldBot,
            Color.FromArgb(145, 118, 224, 178),
            AtelierPalette.Parchment),
        AtelierButtonStyle.Crimson => (
            AtelierPalette.CrimsonTop,
            AtelierPalette.CrimsonBot,
            Color.FromArgb(155, 245, 140, 148),
            AtelierPalette.Parchment),
        AtelierButtonStyle.Amber => (
            Color.FromArgb(220, 176, 122, 42),
            Color.FromArgb(230, 134, 86, 24),
            Color.FromArgb(165, 245, 206, 128),
            AtelierPalette.Parchment),
        AtelierButtonStyle.Blue => (
            Color.FromArgb(220, 48, 108, 176),
            Color.FromArgb(230, 32, 74, 132),
            Color.FromArgb(150, 132, 188, 248),
            AtelierPalette.Parchment),
        AtelierButtonStyle.Subtle => (
            Color.FromArgb(60, 255, 255, 255),
            Color.FromArgb(30, 255, 255, 255),
            Color.FromArgb(55, 216, 168, 90),
            AtelierPalette.Mist),
        _ => (
            Color.FromArgb(205, 36, 44, 68),
            Color.FromArgb(215, 24, 30, 48),
            _hovered ? AtelierPalette.GoldBright : Color.FromArgb(115, 216, 168, 90),
            AtelierPalette.Parchment)
    };

    public static void DrawVectorIcon(Graphics g, AtelierButtonIcon icon, RectangleF r, Color color)
    {
        float cx = r.X + r.Width / 2f;
        float cy = r.Y + r.Height / 2f;
        float w = r.Width;
        float h = r.Height;
        using var pen = new Pen(color, Math.Max(1.35f, w * 0.11f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var br = new SolidBrush(color);

        switch (icon)
        {
            case AtelierButtonIcon.Play:
                g.FillPolygon(br, [new PointF(r.X + w * 0.24f, r.Y + h * 0.14f), new PointF(r.X + w * 0.86f, cy), new PointF(r.X + w * 0.24f, r.Bottom - h * 0.14f)]);
                break;
            case AtelierButtonIcon.Stop:
                g.FillRectangle(br, r.X + w * 0.2f, r.Y + h * 0.2f, w * 0.6f, h * 0.6f);
                break;
            case AtelierButtonIcon.Menu:
                g.DrawLine(pen, r.X + w * 0.12f, r.Y + h * 0.26f, r.Right - w * 0.12f, r.Y + h * 0.26f);
                g.DrawLine(pen, r.X + w * 0.12f, cy, r.Right - w * 0.12f, cy);
                g.DrawLine(pen, r.X + w * 0.12f, r.Bottom - h * 0.26f, r.Right - w * 0.12f, r.Bottom - h * 0.26f);
                break;
            case AtelierButtonIcon.Settings:
            {
                float outer = w * 0.44f;
                float inner = w * 0.21f;
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    g.DrawLine(pen, cx + (float)Math.Cos(a) * inner * 1.15f, cy + (float)Math.Sin(a) * inner * 1.15f, cx + (float)Math.Cos(a) * outer, cy + (float)Math.Sin(a) * outer);
                }
                g.DrawEllipse(pen, cx - inner * 1.25f, cy - inner * 1.25f, inner * 2.5f, inner * 2.5f);
                break;
            }
            case AtelierButtonIcon.Download:
                g.DrawLine(pen, cx, r.Y + h * 0.12f, cx, r.Bottom - h * 0.30f);
                g.DrawLines(pen, [new PointF(cx - w * 0.24f, r.Bottom - h * 0.46f), new PointF(cx, r.Bottom - h * 0.22f), new PointF(cx + w * 0.24f, r.Bottom - h * 0.46f)]);
                g.DrawLine(pen, r.X + w * 0.15f, r.Bottom - h * 0.10f, r.Right - w * 0.15f, r.Bottom - h * 0.10f);
                break;
            case AtelierButtonIcon.Refresh:
                g.DrawArc(pen, r.X + w * 0.14f, r.Y + h * 0.14f, w * 0.72f, h * 0.72f, 35, 290);
                g.DrawLines(pen, [new PointF(r.Right - w * 0.30f, r.Y + h * 0.12f), new PointF(r.Right - w * 0.16f, r.Y + h * 0.30f), new PointF(r.Right - w * 0.36f, r.Y + h * 0.34f)]);
                break;
            case AtelierButtonIcon.Folder:
                g.DrawLines(pen, [
                    new PointF(r.X + w * 0.10f, r.Y + h * 0.30f),
                    new PointF(r.X + w * 0.40f, r.Y + h * 0.30f),
                    new PointF(r.X + w * 0.48f, r.Y + h * 0.40f),
                    new PointF(r.Right - w * 0.10f, r.Y + h * 0.40f),
                    new PointF(r.Right - w * 0.10f, r.Bottom - h * 0.18f),
                    new PointF(r.X + w * 0.10f, r.Bottom - h * 0.18f),
                    new PointF(r.X + w * 0.10f, r.Y + h * 0.30f)
                ]);
                break;
            case AtelierButtonIcon.Plus:
                g.DrawLine(pen, cx, r.Y + h * 0.18f, cx, r.Bottom - h * 0.18f);
                g.DrawLine(pen, r.X + w * 0.18f, cy, r.Right - w * 0.18f, cy);
                break;
            case AtelierButtonIcon.Package:
                g.DrawRectangle(pen, r.X + w * 0.16f, r.Y + h * 0.24f, w * 0.68f, h * 0.58f);
                g.DrawLine(pen, r.X + w * 0.16f, r.Y + h * 0.42f, r.Right - w * 0.16f, r.Y + h * 0.42f);
                g.DrawLine(pen, cx, r.Y + h * 0.24f, cx, r.Y + h * 0.56f);
                break;
            case AtelierButtonIcon.Shield:
                g.DrawLines(pen, [
                    new PointF(cx, r.Y + h * 0.10f),
                    new PointF(r.Right - w * 0.14f, r.Y + h * 0.26f),
                    new PointF(r.Right - w * 0.20f, r.Y + h * 0.62f),
                    new PointF(cx, r.Bottom - h * 0.10f),
                    new PointF(r.X + w * 0.20f, r.Y + h * 0.62f),
                    new PointF(r.X + w * 0.14f, r.Y + h * 0.26f),
                    new PointF(cx, r.Y + h * 0.10f)
                ]);
                break;
        }
    }

    private static Color Lighten(Color c, float amt) =>
        Color.FromArgb(c.A, Math.Min(255, (int)(c.R + (255 - c.R) * amt)), Math.Min(255, (int)(c.G + (255 - c.G) * amt)), Math.Min(255, (int)(c.B + (255 - c.B) * amt)));

    private static Color Darken(Color c, float amt) =>
        Color.FromArgb(c.A, Math.Max(0, (int)(c.R * (1f - amt))), Math.Max(0, (int)(c.G * (1f - amt))), Math.Max(0, (int)(c.B * (1f - amt))));
}
