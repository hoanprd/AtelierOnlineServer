using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using AOPrivateServer.Launcher.Theme;

namespace AOPrivateServer.Launcher.Controls;

/// <summary>
/// Rounded dark-indigo text field hosting a borderless inner TextBox with subtle gold focus ring.
/// </summary>
public sealed class AtelierTextBox : Control
{
    private readonly TextBox _inner;
    private bool _focused;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public override string Text
    {
        get => _inner.Text;
        set => _inner.Text = value ?? string.Empty;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string PlaceholderText
    {
        get => _inner.PlaceholderText;
        set => _inner.PlaceholderText = value ?? string.Empty;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ReadOnly
    {
        get => _inner.ReadOnly;
        set
        {
            _inner.ReadOnly = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 8;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, int> ScalePx { get; set; } = v => v;

    public new event EventHandler? TextChanged;

    private int S(int px) => ScalePx(px);

    public AtelierTextBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = AtelierPalette.DrawerSolidBg;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 9.2f);
        Size = new Size(180, 34);
        Cursor = Cursors.IBeam;

        _inner = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = AtelierPalette.InputIndigo,
            ForeColor = AtelierPalette.Parchment,
            Font = Font
        };
        _inner.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        _inner.LostFocus += (_, e) => { _focused = false; Invalidate(); OnLeave(e); };
        _inner.TextChanged += (_, e) => TextChanged?.Invoke(this, e);
        Controls.Add(_inner);
        LayoutInner();
    }

    public void SelectAll() => _inner.SelectAll();

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        _inner.Focus();
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        _inner.Focus();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (_inner is not null) _inner.Font = Font;
        LayoutInner();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutInner();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (_inner is not null) _inner.Enabled = Enabled;
        Invalidate();
    }

    private void LayoutInner()
    {
        if (_inner is null) return;
        int padX = S(10);
        int textH = _inner.PreferredHeight;
        _inner.Location = new Point(padX, Math.Max(2, (Height - textH) / 2));
        _inner.Width = Math.Max(16, Width - padX * 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var clearBr = new SolidBrush(Parent?.BackColor ?? AtelierPalette.DrawerSolidBg))
        {
            g.FillRectangle(clearBr, ClientRectangle);
        }

        var rect = new RectangleF(0.75f, 0.75f, Math.Max(2f, Width - 2f), Math.Max(2f, Height - 2f));
        float rad = Math.Min(S(CornerRadius), rect.Height / 2f);
        using var path = AtelierPalette.CreateRoundedRect(rect, rad);
        using (var bg = new SolidBrush(AtelierPalette.InputIndigo))
        {
            g.FillPath(bg, path);
        }
        using var pen = new Pen(_focused ? AtelierPalette.GoldBright : Color.FromArgb(108, 216, 168, 90), _focused ? 1.45f : 1.05f);
        g.DrawPath(pen, path);
    }
}

/// <summary>
/// Rounded dark-indigo numeric stepper with custom gold - / + vector buttons (zero Win32 white arrows).
/// </summary>
public sealed class AtelierNumericBox : Control
{
    private readonly TextBox _inner;
    private decimal _min = 0;
    private decimal _max = 100;
    private decimal _value = 0;
    private bool _focused;
    private int _hoverBtn; // -1 minus, 0 none, +1 plus
    private RectangleF _rcMinus;
    private RectangleF _rcPlus;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Minimum
    {
        get => _min;
        set
        {
            _min = value;
            if (_max < _min) _max = _min;
            if (_value < _min) Value = _min;
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Maximum
    {
        get => _max;
        set
        {
            _max = value;
            if (_min > _max) _min = _max;
            if (_value > _max) Value = _max;
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Value
    {
        get => _value;
        set
        {
            decimal clamped = Math.Clamp(value, _min, _max);
            bool changed = clamped != _value;
            _value = clamped;
            var txt = ((long)_value).ToString();
            if (_inner.Text != txt) _inner.Text = txt;
            Invalidate();
            if (changed) ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 8;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, int> ScalePx { get; set; } = v => v;

    public event EventHandler? ValueChanged;

    private int S(int px) => ScalePx(px);

    public AtelierNumericBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = AtelierPalette.DrawerSolidBg;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 9.2f);
        Size = new Size(124, 34);

        _inner = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = AtelierPalette.InputIndigo,
            ForeColor = AtelierPalette.Parchment,
            TextAlign = HorizontalAlignment.Center,
            Font = Font,
            Text = "0"
        };
        _inner.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        _inner.LostFocus += (_, _) => { _focused = false; CommitInnerText(); Invalidate(); };
        _inner.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Up) { Value += 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { Value -= 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Enter) { CommitInnerText(); }
        };
        _inner.TextChanged += (_, _) =>
        {
            if (decimal.TryParse(_inner.Text.Trim(), out var parsed) && parsed >= _min && parsed <= _max && parsed != _value)
            {
                _value = parsed;
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        };
        Controls.Add(_inner);
        LayoutParts();
    }

    private void CommitInnerText()
    {
        if (decimal.TryParse(_inner.Text.Trim(), out var parsed))
            Value = parsed;
        else
            _inner.Text = ((long)_value).ToString();
    }

    private void LayoutParts()
    {
        int btnW = Math.Min(S(28), Math.Max(S(20), Width / 4));
        _rcMinus = new RectangleF(1, 1, btnW, Height - 2);
        _rcPlus = new RectangleF(Width - btnW - 1, 1, btnW, Height - 2);
        if (_inner is not null)
        {
            int textH = _inner.PreferredHeight;
            _inner.Location = new Point(btnW + S(2), Math.Max(2, (Height - textH) / 2));
            _inner.Width = Math.Max(14, Width - btnW * 2 - S(4));
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutParts();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (_inner is not null) _inner.Font = Font;
        LayoutParts();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int next = _rcMinus.Contains(e.Location) ? -1 : (_rcPlus.Contains(e.Location) ? 1 : 0);
        if (next != _hoverBtn)
        {
            _hoverBtn = next;
            Cursor = next != 0 ? Cursors.Hand : Cursors.IBeam;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverBtn = 0;
        Cursor = Cursors.Default;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        if (_rcMinus.Contains(e.Location)) Value -= 1;
        else if (_rcPlus.Contains(e.Location)) Value += 1;
        else _inner.Focus();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Enabled) return;
        Value += e.Delta > 0 ? 1 : -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var clearBr = new SolidBrush(Parent?.BackColor ?? AtelierPalette.DrawerSolidBg))
        {
            g.FillRectangle(clearBr, ClientRectangle);
        }

        var rect = new RectangleF(0.75f, 0.75f, Math.Max(2f, Width - 2f), Math.Max(2f, Height - 2f));
        float rad = Math.Min(S(CornerRadius), rect.Height / 2f);
        using var path = AtelierPalette.CreateRoundedRect(rect, rad);
        using (var bg = new SolidBrush(AtelierPalette.InputIndigo))
        {
            g.FillPath(bg, path);
        }

        // Hover wash inside left/right stepper buttons clipped to rounded shape
        if (_hoverBtn != 0 && Enabled)
        {
            var oldClip = g.Clip;
            g.SetClip(path, CombineMode.Intersect);
            using var hBr = new SolidBrush(Color.FromArgb(48, 216, 168, 90));
            g.FillRectangle(hBr, _hoverBtn < 0 ? _rcMinus : _rcPlus);
            g.Clip = oldClip;
        }

        using (var divPen = new Pen(Color.FromArgb(65, 216, 168, 90), 1f))
        {
            g.DrawLine(divPen, _rcMinus.Right, S(6), _rcMinus.Right, Height - S(6));
            g.DrawLine(divPen, _rcPlus.Left, S(6), _rcPlus.Left, Height - S(6));
        }

        // Crisp vector minus & plus glyphs
        float arm = S(4);
        using var glyphPen = new Pen(Enabled ? AtelierPalette.GoldLight : AtelierPalette.Mist, Math.Max(1.4f, S(2) * 0.75f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        float mCx = _rcMinus.X + _rcMinus.Width / 2f;
        float cy = Height / 2f;
        g.DrawLine(glyphPen, mCx - arm, cy, mCx + arm, cy);

        float pCx = _rcPlus.X + _rcPlus.Width / 2f;
        g.DrawLine(glyphPen, pCx - arm, cy, pCx + arm, cy);
        g.DrawLine(glyphPen, pCx, cy - arm, pCx, cy + arm);

        using var borderPen = new Pen(_focused ? AtelierPalette.GoldBright : Color.FromArgb(108, 216, 168, 90), _focused ? 1.45f : 1.05f);
        g.DrawPath(borderPen, path);
    }
}

/// <summary>
/// Rounded dark-indigo checkbox with champagne-gold checked fill and dark bronze checkmark.
/// </summary>
public sealed class AtelierCheckBox : Control
{
    private bool _checked;
    private bool _hovered;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, int> ScalePx { get; set; } = v => v;

    public event EventHandler? CheckedChanged;

    private int S(int px) => ScalePx(px);

    public AtelierCheckBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = AtelierPalette.DrawerSolidBg;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 8.9f);
        Size = new Size(220, 26);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        Focus();
        Checked = !Checked;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Space && Enabled)
        {
            Checked = !Checked;
            e.Handled = true;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using (var clearBr = new SolidBrush(Parent?.BackColor ?? AtelierPalette.DrawerSolidBg))
        {
            g.FillRectangle(clearBr, ClientRectangle);
        }

        float boxSz = S(18);
        var boxRect = new RectangleF(1f, (Height - boxSz) / 2f, boxSz, boxSz);
        using var boxPath = AtelierPalette.CreateRoundedRect(boxRect, S(5));

        if (_checked)
        {
            using var fill = new LinearGradientBrush(boxRect, AtelierPalette.GoldLight, AtelierPalette.GoldDark, LinearGradientMode.Vertical);
            g.FillPath(fill, boxPath);
            using var pen = new Pen(Color.FromArgb(230, 255, 245, 212), 1.0f);
            g.DrawPath(pen, boxPath);

            using var chkPen = new Pen(AtelierPalette.InkDark, Math.Max(1.8f, S(2) * 1.05f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            g.DrawLines(chkPen, [
                new PointF(boxRect.X + boxSz * 0.23f, boxRect.Y + boxSz * 0.52f),
                new PointF(boxRect.X + boxSz * 0.43f, boxRect.Y + boxSz * 0.72f),
                new PointF(boxRect.X + boxSz * 0.78f, boxRect.Y + boxSz * 0.30f)
            ]);
        }
        else
        {
            using var fill = new SolidBrush(AtelierPalette.InputIndigo);
            g.FillPath(fill, boxPath);
            using var pen = new Pen(_hovered ? AtelierPalette.GoldBright : Color.FromArgb(130, 216, 168, 90), _hovered ? 1.4f : 1.1f);
            g.DrawPath(pen, boxPath);
        }

        var txtRect = new RectangleF(boxRect.Right + S(9), 0, Math.Max(4f, Width - boxRect.Right - S(10)), Height);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        using var tb = new SolidBrush(Enabled ? ForeColor : AtelierPalette.Mist);
        g.DrawString(Text, Font, tb, txtRect, sf);
    }
}
