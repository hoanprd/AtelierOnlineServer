using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;

namespace AOOfflineServer.Launcher.Theme;

public static class AtelierPalette
{
    public static readonly Color DeepIndigo = Color.FromArgb(19, 23, 36);          // #131724
    public static readonly Color CardIndigo = Color.FromArgb(27, 33, 51);          // #1B2133
    public static readonly Color InputIndigo = Color.FromArgb(35, 42, 62);         // #232A3E
    public static readonly Color DrawerSolidBg = Color.FromArgb(24, 28, 44);       // Opaque drawer/popover surface
    public static readonly Color DrawerBg = Color.FromArgb(244, 18, 22, 34);       // Frosted dark indigo
    public static readonly Color PopoverBg = Color.FromArgb(246, 20, 25, 39);
    public static readonly Color PillBg = Color.FromArgb(204, 17, 21, 34);
    public static readonly Color PillHoverBg = Color.FromArgb(228, 28, 34, 52);

    public static readonly Color GoldLight = Color.FromArgb(255, 243, 206);        // #FFF3CE
    public static readonly Color GoldMid = Color.FromArgb(234, 199, 123);          // #EAC77B
    public static readonly Color GoldDark = Color.FromArgb(186, 138, 62);          // #BA8A3E
    public static readonly Color GoldBorder = Color.FromArgb(145, 216, 168, 90);   // Hairline gold
    public static readonly Color GoldBright = Color.FromArgb(216, 168, 90);

    public static readonly Color Parchment = Color.FromArgb(246, 240, 228);        // Warm off-white text
    public static readonly Color Mist = Color.FromArgb(176, 186, 206);             // Muted secondary text
    public static readonly Color InkDark = Color.FromArgb(36, 26, 14);             // Dark bronze text on gold button

    public static readonly Color EmeraldTop = Color.FromArgb(230, 48, 132, 102);
    public static readonly Color EmeraldBot = Color.FromArgb(235, 27, 90, 72);
    public static readonly Color EmeraldBright = Color.FromArgb(72, 199, 142);

    public static readonly Color CrimsonTop = Color.FromArgb(230, 176, 56, 66);
    public static readonly Color CrimsonBot = Color.FromArgb(238, 124, 34, 44);
    public static readonly Color CrimsonBright = Color.FromArgb(235, 92, 102);

    public static readonly Color Amber = Color.FromArgb(228, 168, 62);
    public static readonly Color Teal = Color.FromArgb(52, 138, 142);
    public static readonly Color Blue = Color.FromArgb(56, 118, 186);

    public static readonly FontFamily SerifFamily = PickFontFamily("Georgia", "Palatino Linotype", "Times New Roman");
    public static readonly FontFamily UiFamily = PickFontFamily("Segoe UI", "Arial");

    private static FontFamily PickFontFamily(params string[] candidates)
    {
        foreach (var name in candidates)
        {
            try
            {
                return new FontFamily(name);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[ThemeAssets] " + ex.Message); }
        }
        return FontFamily.GenericSansSerif;
    }

    public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float r = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2f);
        if (r <= 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }
        float d = r * 2f;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static LinearGradientBrush CreateVerticalGradient(RectangleF rect, Color top, Color bottom)
    {
        float y0 = rect.Top - 0.5f;
        float y1 = Math.Max(y0 + 1f, rect.Bottom + 0.5f);
        var br = new LinearGradientBrush(new PointF(rect.X, y0), new PointF(rect.X, y1), top, bottom)
        {
            WrapMode = WrapMode.TileFlipXY
        };
        return br;
    }

    public static LinearGradientBrush CreateHorizontalGradient(RectangleF rect, Color left, Color right)
    {
        float x0 = rect.Left - 0.5f;
        float x1 = Math.Max(x0 + 1f, rect.Right + 0.5f);
        var br = new LinearGradientBrush(new PointF(x0, rect.Y), new PointF(x1, rect.Y), left, right)
        {
            WrapMode = WrapMode.TileFlipXY
        };
        return br;
    }
}

/// <summary>
/// Loads embedded Season 2 Title HD layers & Blue Puni mascot once into pre-multiplied
/// 32bppPArgb bitmaps for ultra-fast GPU-light GDI+ compositing in WinForms.
/// Zero external disk paths required at runtime.
/// </summary>
public sealed class ThemeAssets : IDisposable
{
    public Bitmap TitleBg { get; }
    public Bitmap TitleLogo { get; }
    public Bitmap Chara01Duo { get; }
    public Bitmap Chara02Female { get; }
    public Bitmap Chara03Male { get; }
    public Bitmap Chara04Goddess { get; }
    public Bitmap Chara05Rose { get; }
    public Bitmap FxFairiesBack { get; }
    public Bitmap FxButterflies { get; }
    public Bitmap FxFairiesFront { get; }
    public Bitmap PuniMascot { get; }

    public ThemeAssets()
    {
        TitleBg = LoadPArgb("title_bg.jpg");
        TitleLogo = LoadPArgb("title_logo.png");
        Chara01Duo = LoadPArgb("chara_01_duo.png");
        Chara02Female = LoadPArgb("chara_02_female.png");
        Chara03Male = LoadPArgb("chara_03_male.png");
        Chara04Goddess = LoadPArgb("chara_04_goddess.png");
        Chara05Rose = LoadPArgb("chara_05_rose.png");
        FxFairiesBack = LoadPArgb("fx_fairies_back.png");
        FxButterflies = LoadPArgb("fx_butterflies.png");
        FxFairiesFront = LoadPArgb("fx_fairies_front.png");
        PuniMascot = LoadPArgb("puni_mascot.png");
    }

    private static Bitmap LoadPArgb(string fileName)
    {
        var asm = Assembly.GetExecutingAssembly();
        var suffix = $".Assets.Theme.{fileName}";
        var resName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            ?? throw new FileNotFoundException($"Missing embedded theme resource: {fileName}");

        using var stream = asm.GetManifestResourceStream(resName)!;
        using var raw = new Bitmap(stream);
        var fast = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(fast);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImage(raw, new Rectangle(0, 0, raw.Width, raw.Height));
        return fast;
    }

    public static Bitmap ScaleToPArgb(Bitmap src, int targetW, int targetH)
    {
        int w = Math.Max(1, targetW);
        int h = Math.Max(1, targetH);
        var dst = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(dst);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(src, new Rectangle(0, 0, w, h));
        return dst;
    }

    public void Dispose()
    {
        TitleBg.Dispose();
        TitleLogo.Dispose();
        Chara01Duo.Dispose();
        Chara02Female.Dispose();
        Chara03Male.Dispose();
        Chara04Goddess.Dispose();
        Chara05Rose.Dispose();
        FxFairiesBack.Dispose();
        FxButterflies.Dispose();
        FxFairiesFront.Dispose();
        PuniMascot.Dispose();
    }
}
