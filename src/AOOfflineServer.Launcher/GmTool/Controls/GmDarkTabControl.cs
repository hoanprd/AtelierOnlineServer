using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.GmTool.Controls;

/// <summary>
/// Dark-indigo & champagne-gold owner-drawn TabControl replacing default white Win32 tab chrome.
/// Eliminates the white native tab-strip background and 3D outer border via UserPaint + TCM_ADJUSTRECT.
/// </summary>
public sealed class AtelierDarkTabControl : TabControl
{
    private const int TcmAdjustRect = 0x1328;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    public AtelierDarkTabControl()
    {
        DrawMode = TabDrawMode.OwnerDrawFixed;
        SizeMode = TabSizeMode.Fixed;
        ItemSize = new Size(148, 32);
        Padding = new Point(12, 4);
        SetStyle(
            ControlStyles.UserPaint
            | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw,
            true);
        BackColor = AtelierPalette.DeepIndigo;
        ForeColor = AtelierPalette.Parchment;
        Font = new Font(AtelierPalette.UiFamily, 8.9f, FontStyle.Bold);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == TcmAdjustRect && !DesignMode && m.WParam == IntPtr.Zero && m.LParam != IntPtr.Zero)
        {
            // Expand TabPage DisplayRectangle to swallow the default white Win32 3D border frame
            var rect = Marshal.PtrToStructure<NativeRect>(m.LParam);
            rect.Left -= 4;
            rect.Top -= 1;
            rect.Right += 4;
            rect.Bottom += 4;
            Marshal.StructureToPtr(rect, m.LParam, false);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        using var bg = new SolidBrush(AtelierPalette.DeepIndigo);
        pevent.Graphics.FillRectangle(bg, ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using (var bg = new SolidBrush(AtelierPalette.DeepIndigo))
            g.FillRectangle(bg, ClientRectangle);

        float ruleY = ItemSize.Height + 3f;
        if (TabCount > 0)
        {
            var r0 = GetTabRect(0);
            ruleY = r0.Bottom + 0.5f;
        }

        using (var borderPen = new Pen(Color.FromArgb(95, 216, 168, 90), 1f))
            g.DrawLine(borderPen, 0, ruleY, Width, ruleY);

        for (int i = 0; i < TabCount; i++)
            DrawTabHeader(g, i);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index >= 0 && e.Index < TabCount)
            DrawTabHeader(e.Graphics, e.Index);
    }

    private void DrawTabHeader(Graphics g, int index)
    {
        var rc = GetTabRect(index);
        bool selected = index == SelectedIndex;
        var drawRc = new RectangleF(rc.X + 1, rc.Y + 2, Math.Max(4, rc.Width - 3), Math.Max(4, rc.Height - 2));

        using (var path = AtelierPalette.CreateRoundedRect(drawRc, 6f))
        {
            if (selected)
            {
                // Elevated dark-slate card with subtle champagne-gold sheen (matches AtelierRibbonBar)
                using var br = AtelierPalette.CreateVerticalGradient(
                    drawRc,
                    Color.FromArgb(52, 54, 72),
                    Color.FromArgb(30, 35, 52));
                g.FillPath(br, path);
                using var sheen = AtelierPalette.CreateVerticalGradient(
                    drawRc,
                    Color.FromArgb(46, 216, 168, 90),
                    Color.FromArgb(14, 216, 168, 90));
                g.FillPath(sheen, path);
                using var pen = new Pen(Color.FromArgb(205, 234, 199, 123), 1.15f);
                g.DrawPath(pen, path);
            }
            else
            {
                using var br = new SolidBrush(Color.FromArgb(22, 27, 43));
                g.FillPath(br, path);
                using var pen = new Pen(Color.FromArgb(62, 216, 168, 90), 1f);
                g.DrawPath(pen, path);
            }
        }

        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using var tb = new SolidBrush(selected ? AtelierPalette.GoldLight : AtelierPalette.Mist);
        using var f = new Font(Font.FontFamily, Font.Size, selected ? FontStyle.Bold : FontStyle.Regular);
        g.DrawString(TabPages[index].Text, f, tb, drawRc, sf);

        if (selected)
        {
            var barRc = new RectangleF(drawRc.X + 8, drawRc.Bottom - 2.5f, Math.Max(4, drawRc.Width - 16), 3f);
            using var bar = AtelierPalette.CreateHorizontalGradient(barRc, AtelierPalette.GoldDark, AtelierPalette.GoldLight);
            g.FillRectangle(bar, barRc.X, barRc.Y, barRc.Width, 2.5f);
        }
    }
}
