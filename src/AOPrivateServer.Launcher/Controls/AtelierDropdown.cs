using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using AOPrivateServer.Launcher.Theme;

namespace AOPrivateServer.Launcher.Controls;

/// <summary>
/// String item collection for <see cref="AtelierDropdown"/> preserving familiar ComboBox.Items ergonomics.
/// </summary>
public sealed class AtelierDropdownItemCollection
{
    private readonly List<string> _items = [];
    private readonly Action _onChanged;

    internal AtelierDropdownItemCollection(Action onChanged) => _onChanged = onChanged;

    public int Count => _items.Count;
    public string this[int index] => _items[index];

    public void Add(string item)
    {
        _items.Add(item ?? string.Empty);
        _onChanged();
    }

    public void AddRange(IEnumerable<string> items)
    {
        foreach (var item in items)
            _items.Add(item ?? string.Empty);
        _onChanged();
    }

    public void Clear()
    {
        _items.Clear();
        _onChanged();
    }

    public int IndexOf(string? item)
    {
        if (item is null) return -1;
        return _items.FindIndex(x => string.Equals(x, item, StringComparison.Ordinal));
    }

    public IReadOnlyList<string> Snapshot() => _items;
}

/// <summary>
/// Rounded dark-indigo and champagne-gold dropdown replacing boxy Win32 ComboBox chrome.
/// Opens a custom rounded ToolStripDropDown menu with hover pill, gold selected accent bar,
/// mouse-wheel scrolling, and 180ms close-debounce to prevent click-reopen bounce.
/// </summary>
public sealed class AtelierDropdown : Control
{
    private readonly AtelierDropdownItemCollection _items;
    private ToolStripDropDown? _dropDown;
    private DropdownPopupList? _popupList;

    private int _selectedIndex = -1;
    private bool _hovered;
    private bool _focused;
    private bool _isOpen;
    private DateTime _lastDropClosedUtc = DateTime.MinValue;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public AtelierDropdownItemCollection Items => _items;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = (value >= 0 && value < _items.Count) ? value : -1;
            if (_selectedIndex == next) return;
            _selectedIndex = next;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? SelectedItem
    {
        get => (_selectedIndex >= 0 && _selectedIndex < _items.Count) ? _items[_selectedIndex] : null;
        set => SelectedIndex = _items.IndexOf(value);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string PlaceholderText { get; set; } = string.Empty;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 9;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, int> ScalePx { get; set; } = v => v;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsDropDownOpen => _isOpen;

    public event EventHandler? SelectedIndexChanged;
    public event EventHandler? SelectionChangeCommitted;

    private int S(int px) => ScalePx(px);

    public AtelierDropdown()
    {
        _items = new AtelierDropdownItemCollection(OnItemsChanged);
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable,
            true);
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = AtelierPalette.DrawerSolidBg;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 9.2f);
        Size = new Size(220, 36);
    }

    private void OnItemsChanged()
    {
        if (_selectedIndex >= _items.Count)
            _selectedIndex = -1;
        Invalidate();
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
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        _focused = true;
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _focused = false;
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        if (!Enabled && _isOpen) CloseDropDown();
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled) return;
        Focus();
        if (_isOpen)
        {
            CloseDropDown();
            return;
        }
        // Debounce click immediately after popup auto-dismissed on trigger hit
        if ((DateTime.UtcNow - _lastDropClosedUtc).TotalMilliseconds < 180)
            return;
        OpenDropDown();
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Up or Keys.Down or Keys.Enter or Keys.Space or Keys.Escape || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!Enabled) return;
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            if (_isOpen) CloseDropDown(); else OpenDropDown();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Down)
        {
            if (!_isOpen) OpenDropDown();
            else _popupList?.MoveHover(1);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Up)
        {
            if (!_isOpen) OpenDropDown();
            else _popupList?.MoveHover(-1);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Escape && _isOpen)
        {
            CloseDropDown();
            e.Handled = true;
        }
    }

    public void OpenDropDown()
    {
        if (!Enabled || _isOpen || _items.Count == 0 || !IsHandleCreated) return;

        DisposeDropDown();
        int itemH = S(34);
        int visibleRows = Math.Min(7, _items.Count);
        int padV = S(5);
        int popW = Math.Max(Width, S(120));
        int popH = visibleRows * itemH + padV * 2;
        int rad = S(CornerRadius);

        _popupList = new DropdownPopupList(_items.Snapshot(), _selectedIndex, itemH, padV, rad, Font, ScalePx)
        {
            Size = new Size(popW, popH)
        };
        _popupList.ItemCommitted += idx =>
        {
            CloseDropDown();
            CommitUserSelection(idx);
        };
        _popupList.EscapePressed += CloseDropDown;

        var host = new ToolStripControlHost(_popupList)
        {
            AutoSize = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            Size = new Size(popW, popH)
        };

        _dropDown = new ToolStripDropDown
        {
            AutoSize = false,
            Padding = Padding.Empty,
            Margin = Padding.Empty,
            DropShadowEnabled = true,
            BackColor = Color.FromArgb(22, 27, 43),
            Size = new Size(popW, popH)
        };
        _dropDown.Items.Add(host);
        _dropDown.Closed += (_, _) =>
        {
            _isOpen = false;
            _lastDropClosedUtc = DateTime.UtcNow;
            Invalidate();
        };

        // Match rounded window region on the popup shell itself so corners have zero white/square halo
        using (var rPath = AtelierPalette.CreateRoundedRect(new RectangleF(0, 0, popW, popH), rad))
        {
            _dropDown.Region = new Region(rPath);
        }

        _isOpen = true;
        Invalidate();
        _dropDown.Show(this, new Point(0, Height + S(4)));
        _popupList.Focus();
    }

    public void CloseDropDown()
    {
        if (_dropDown is not null && _dropDown.Visible)
            _dropDown.Close(ToolStripDropDownCloseReason.AppFocusChange);
        _isOpen = false;
        Invalidate();
    }

    private void CommitUserSelection(int index)
    {
        if (index < 0 || index >= _items.Count) return;
        bool changed = _selectedIndex != index;
        _selectedIndex = index;
        Invalidate();
        if (changed)
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        SelectionChangeCommitted?.Invoke(this, EventArgs.Empty);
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

        var rect = new RectangleF(0.75f, 0.75f, Math.Max(2f, Width - 2f), Math.Max(2f, Height - 2f));
        float rad = Math.Min(S(CornerRadius), rect.Height / 2f);
        using var path = AtelierPalette.CreateRoundedRect(rect, rad);

        bool active = _isOpen || _focused;
        Color cTop = (_hovered || active) && Enabled ? Color.FromArgb(44, 54, 80) : Color.FromArgb(36, 44, 66);
        Color cBot = (_hovered || active) && Enabled ? Color.FromArgb(34, 42, 64) : Color.FromArgb(27, 33, 52);
        using (var br = new LinearGradientBrush(rect, cTop, cBot, LinearGradientMode.Vertical))
        {
            g.FillPath(br, path);
        }

        Color borderCol = !Enabled
            ? Color.FromArgb(65, 160, 150, 130)
            : active
                ? AtelierPalette.GoldBright
                : _hovered
                    ? Color.FromArgb(190, 224, 178, 102)
                    : Color.FromArgb(110, 216, 168, 90);
        using (var pen = new Pen(borderCol, active ? 1.45f : 1.05f))
        {
            g.DrawPath(pen, path);
        }

        // Display selected item or muted placeholder
        string display = SelectedItem ?? PlaceholderText;
        bool isPlaceholder = SelectedItem is null;
        Color fg = !Enabled
            ? Color.FromArgb(110, AtelierPalette.Mist.R, AtelierPalette.Mist.G, AtelierPalette.Mist.B)
            : isPlaceholder
                ? AtelierPalette.Mist
                : AtelierPalette.Parchment;

        float chevronZone = S(30);
        var textRect = new RectangleF(rect.X + S(12), rect.Y, Math.Max(4f, rect.Width - S(12) - chevronZone), rect.Height);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        using (var tb = new SolidBrush(fg))
        {
            g.DrawString(display, Font, tb, textRect, sf);
        }

        // Custom anti-aliased champagne-gold chevron (flips upward when open)
        float cx = rect.Right - S(16);
        float cy = rect.Y + rect.Height / 2f;
        float halfW = S(4);
        float halfH = S(2.5f > 0 ? 2 : 2);
        var chCol = Enabled ? (active || _hovered ? AtelierPalette.GoldLight : AtelierPalette.GoldMid) : Color.FromArgb(90, AtelierPalette.Mist.R, AtelierPalette.Mist.G, AtelierPalette.Mist.B);
        using var chPen = new Pen(chCol, Math.Max(1.4f, S(2) * 0.8f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        if (_isOpen)
            g.DrawLines(chPen, [new PointF(cx - halfW, cy + halfH), new PointF(cx, cy - halfH), new PointF(cx + halfW, cy + halfH)]);
        else
            g.DrawLines(chPen, [new PointF(cx - halfW, cy - halfH), new PointF(cx, cy + halfH), new PointF(cx + halfW, cy - halfH)]);
    }

    private void DisposeDropDown()
    {
        if (_dropDown is not null)
        {
            _dropDown.Dispose();
            _dropDown = null;
        }
        if (_popupList is not null)
        {
            _popupList.Dispose();
            _popupList = null;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeDropDown();
        base.Dispose(disposing);
    }

    private sealed class DropdownPopupList : Control
    {
        private readonly IReadOnlyList<string> _items;
        private readonly int _selectedIndex;
        private readonly int _itemHeight;
        private readonly int _padV;
        private readonly int _radius;
        private readonly Font _font;
        private readonly Func<int, int> _scalePx;
        private int _hoverIndex;
        private int _scrollOffset;

        public event Action<int>? ItemCommitted;
        public event Action? EscapePressed;

        public DropdownPopupList(IReadOnlyList<string> items, int selectedIndex, int itemHeight, int padV, int radius, Font font, Func<int, int> scalePx)
        {
            _items = items;
            _selectedIndex = selectedIndex;
            _hoverIndex = selectedIndex;
            _itemHeight = itemHeight;
            _padV = padV;
            _radius = radius;
            _font = font;
            _scalePx = scalePx;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.FromArgb(22, 27, 43);
            Cursor = Cursors.Hand;
        }

        private int VisibleCapacity => Math.Max(1, (Height - _padV * 2) / _itemHeight);
        private int MaxScroll => Math.Max(0, _items.Count - VisibleCapacity);

        public void MoveHover(int delta)
        {
            if (_items.Count == 0) return;
            _hoverIndex = Math.Clamp((_hoverIndex < 0 ? 0 : _hoverIndex) + delta, 0, _items.Count - 1);
            if (_hoverIndex < _scrollOffset) _scrollOffset = _hoverIndex;
            if (_hoverIndex >= _scrollOffset + VisibleCapacity) _scrollOffset = _hoverIndex - VisibleCapacity + 1;
            _scrollOffset = Math.Clamp(_scrollOffset, 0, MaxScroll);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = _scrollOffset + (e.Y - _padV) / _itemHeight;
            if (idx < 0 || idx >= _items.Count) idx = -1;
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = _scrollOffset + (e.Y - _padV) / _itemHeight;
            if (idx >= 0 && idx < _items.Count)
                ItemCommitted?.Invoke(idx);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (MaxScroll <= 0) return;
            _scrollOffset = Math.Clamp(_scrollOffset + (e.Delta < 0 ? 1 : -1), 0, MaxScroll);
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData is Keys.Up or Keys.Down or Keys.Enter or Keys.Escape || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Down) { MoveHover(1); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { MoveHover(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter && _hoverIndex >= 0 && _hoverIndex < _items.Count)
            {
                ItemCommitted?.Invoke(_hoverIndex);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                EscapePressed?.Invoke();
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var outer = new RectangleF(0.6f, 0.6f, Width - 1.5f, Height - 1.5f);
            using var outerPath = AtelierPalette.CreateRoundedRect(outer, _radius);
            using (var bg = new SolidBrush(Color.FromArgb(22, 27, 43)))
            {
                g.FillPath(bg, outerPath);
            }

            int padX = _scalePx(5);
            int scrollReserve = MaxScroll > 0 ? _scalePx(8) : 0;
            int vis = VisibleCapacity;
            using var sf = new StringFormat
            {
                Alignment = StringAlignment.Near,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap
            };

            for (int row = 0; row < vis; row++)
            {
                int idx = _scrollOffset + row;
                if (idx >= _items.Count) break;
                bool isSel = idx == _selectedIndex;
                bool isHov = idx == _hoverIndex;
                var rowRect = new RectangleF(padX, _padV + row * _itemHeight + _scalePx(1), Width - padX * 2 - scrollReserve, _itemHeight - _scalePx(2));

                if (isHov || isSel)
                {
                    using var rp = AtelierPalette.CreateRoundedRect(rowRect, _scalePx(6));
                    using var fill = new SolidBrush(isHov ? Color.FromArgb(62, 216, 168, 90) : Color.FromArgb(30, 216, 168, 90));
                    g.FillPath(fill, rp);
                }

                if (isSel)
                {
                    var bar = new RectangleF(rowRect.X + _scalePx(2), rowRect.Y + _scalePx(6), _scalePx(3), rowRect.Height - _scalePx(12));
                    using var barPath = AtelierPalette.CreateRoundedRect(bar, _scalePx(2));
                    using var barBr = new SolidBrush(AtelierPalette.GoldBright);
                    g.FillPath(barBr, barPath);
                }

                var txtRect = new RectangleF(rowRect.X + _scalePx(12), rowRect.Y, Math.Max(4f, rowRect.Width - _scalePx(16)), rowRect.Height);
                using var f = new Font(_font.FontFamily, _font.Size, isSel ? FontStyle.Bold : FontStyle.Regular);
                using var fg = new SolidBrush(isSel ? AtelierPalette.GoldLight : (isHov ? AtelierPalette.Parchment : Color.FromArgb(215, 224, 238)));
                g.DrawString(_items[idx], f, fg, txtRect, sf);
            }

            // Slim champagne-gold scrollbar thumb when scrollable
            if (MaxScroll > 0)
            {
                float trackH = Height - _padV * 2f;
                float thumbH = Math.Max(_scalePx(20), trackH * (vis / (float)_items.Count));
                float thumbY = _padV + (trackH - thumbH) * (_scrollOffset / (float)MaxScroll);
                var thumbRect = new RectangleF(Width - _scalePx(7), thumbY, _scalePx(3), thumbH);
                using var thumbPath = AtelierPalette.CreateRoundedRect(thumbRect, _scalePx(2));
                using var thumbBr = new SolidBrush(Color.FromArgb(145, 216, 168, 90));
                g.FillPath(thumbBr, thumbPath);
            }

            using var borderPen = new Pen(AtelierPalette.GoldBright, 1.2f);
            g.DrawPath(borderPen, outerPath);
        }
    }
}
