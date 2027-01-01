using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using AOOfflineServer.Launcher.Theme;

namespace AOOfflineServer.Launcher.Controls;

public enum HeroHotspot
{
    None,
    MinButton,
    CloseButton,
    UpdatesLink,
    GmToolLink,
    LogsLink,
    VersionTag,
    AccountPill,
    NewAccountLink,
    StatusStrip,
    MenuButton,
    SettingsButton,
    ServerButton,
    PlayHeroButton
}

public sealed class HeroSceneState
{
    public string VersionText { get; set; } = "v1.0.0";
    public bool HasNewUpdate { get; set; }
    public string AccountInitial { get; set; } = "?";
    public string AccountLabel { get; set; } = "No Account";
    public string AccountSubtitle { get; set; } = "Click to create or import";
    public string StatusText { get; set; } = "Ready.";
    public Color StatusDotColor { get; set; } = AtelierPalette.EmeraldBright;
    public bool ServerRunning { get; set; }
    public bool GameRunning { get; set; }
    public bool BundlesReady { get; set; } = true;
    public bool IsReleaseMode { get; set; }
    public bool Busy { get; set; }
    public string BusyLabel { get; set; } = string.Empty;
    public int ProgressPercent { get; set; }
    public bool ShowProgress { get; set; }
    public bool OverlayDimActive { get; set; }
    public bool AnimationsPaused { get; set; }
    public bool LowCpuStaticMode { get; set; }
    public bool ForceActive { get; set; }
}

/// <summary>
/// Full-bleed single double-buffered 2.5D animated canvas for the frameless AOOfflineServer WinForms Launcher.
/// Uses pre-baked 32bppPArgb layers, integer DrawImageUnscaled blits, TileFlipXY gradients (zero GDI+ seam wrap),
/// cached fonts/brushes/formats, and a wall-clock Stopwatch ~30 FPS timer for low CPU & stutter-free motion.
/// </summary>
public sealed class AtelierHeroCanvas : Control
{
    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    private const int WmNclButtonDown = 0xA1;
    private const int HtCaption = 0x2;
    private const int BgOverscanX = 24;
    private const int BgOverscanY = 16;

    private struct DustMote
    {
        public float X, Y, SpeedY, Radius, Phase, SwayAmp, MaxAlpha;
        public int TintIndex;
    }

    private enum OverlayAnimMode
    {
        None,
        DrawerOpening,
        DrawerOpen,
        DrawerClosing,
        PopoverOpening,
        PopoverOpen,
        PopoverClosing
    }

    private static readonly Color[] MoteTints =
    [
        Color.FromArgb(255, 240, 190),
        Color.FromArgb(255, 255, 242),
        Color.FromArgb(182, 240, 255),
        Color.FromArgb(255, 214, 152)
    ];

    private readonly ThemeAssets _assets;
    private readonly System.Windows.Forms.Timer _animTimer;
    private readonly System.Windows.Forms.Timer _transitionTimer;
    private readonly Stopwatch _overlaySw = new();
    private readonly Stopwatch _frameSw = Stopwatch.StartNew();
    private readonly Random _rng = new(42);
    private readonly DustMote[] _motes = new DustMote[34];

    private OverlayAnimMode _overlayMode = OverlayAnimMode.None;
    private Bitmap? _frozenScene;
    private Bitmap? _overlaySnap;
    private Rectangle _overlayTargetRect;
    private float _overlayDurationMs;
    private Action? _onTransitionDone;
    private float _overlayProgress = 1f;
    private string _lastAnimLabel = "none";
    private readonly List<double> _lastAnimPaintMs = [];
    private readonly List<string> _animPerfHistory = [];
    private readonly List<double> _heroPaintMs = [];

    private float _elapsed;
    private float _targetPx, _targetPy;
    private float _curPx, _curPy;
    private float _gearAngle;
    private float _playHoverT;
    private HeroHotspot _hover = HeroHotspot.None;
    private HeroHotspot _pressed = HeroHotspot.None;

    private Size _cachedSize;
    private bool _cachedReleaseMode;
    private bool _cachedLowCpuMode;

    // Pre-baked & pre-scaled 32bppPArgb layers (zero runtime bilinear resampling!)
    private Bitmap? _bgBaked;
    private Bitmap? _staticChromeLayer;
    private Bitmap? _flaskGlowSprite;
    private Bitmap? _logoScaled;
    private Bitmap? _goddessScaled;
    private Bitmap? _roseScaled;
    private Bitmap? _maleScaled;
    private Bitmap? _femaleScaled;
    private Bitmap? _duoScaled;
    private Bitmap? _fairiesBackScaled;
    private Bitmap? _butterfliesScaled;
    private Bitmap? _fairiesFrontScaled;
    private Bitmap? _puniScaled;

    // Cached GDI+ resources (eliminates ~55+ per-frame allocations)
    private readonly Font _navFont;
    private readonly Font _verFontRegular;
    private readonly Font _verFontBold;
    private readonly Font _subFont;
    private readonly Font _footFont;
    private readonly Font _avFont;
    private readonly Font _microFont;
    private readonly Font _nameFont;
    private readonly Font _newFontRegular;
    private readonly Font _newFontBold;
    private readonly Font _stFontRegular;
    private readonly Font _stFontBold;
    private readonly Font _srvFont;
    private readonly Font _playFont;
    private readonly Font _playFontBundles;
    private readonly StringFormat _sfCenter;
    private readonly StringFormat _sfNear;
    private readonly StringFormat _sfNearEllipsis;
    private readonly StringFormat _sfFar;
    private readonly SolidBrush _reusableBrush = new(Color.White);
    private readonly SolidBrush _dimBrush = new(Color.FromArgb(115, 8, 10, 18));
    private readonly Pen _framePen = new(Color.FromArgb(90, 216, 168, 90), 1.2f);
    private readonly ColorMatrix _flaskCm = new();
    private readonly ImageAttributes _flaskIa = new();
    private readonly PointF[] _sheenBand = new PointF[4];
    private readonly PointF[] _chevPts = new PointF[3];

    // Logical hit rectangles (updated in LayoutRegions)
    private RectangleF _rcMin, _rcClose, _rcUpdates, _rcGmTool, _rcLogs, _rcVersion;
    private RectangleF _rcAccountPill, _rcNewAcc, _rcStatus;
    private RectangleF _rcMenuBtn, _rcSettingsBtn, _rcServerBtn, _rcPlayBtn;
    private float _dividerY;

    public HeroSceneState State { get; } = new();
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, int> ScalePx { get; set; } = v => v;

    public event Action<HeroHotspot>? HotspotClicked;
    public event Action? BackgroundClicked;

    public RectangleF AccountPillBounds => _rcAccountPill;

    public AtelierHeroCanvas(ThemeAssets assets)
    {
        _assets = assets;
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw,
            true);
        BackColor = AtelierPalette.DeepIndigo;
        DoubleBuffered = true;

        _navFont = new Font(AtelierPalette.UiFamily, 9.1f, FontStyle.Regular);
        _verFontRegular = new Font(AtelierPalette.UiFamily, 8.6f, FontStyle.Regular);
        _verFontBold = new Font(AtelierPalette.UiFamily, 8.6f, FontStyle.Bold);
        _subFont = new Font(AtelierPalette.UiFamily, 8.6f, FontStyle.Bold);
        _footFont = new Font(AtelierPalette.UiFamily, 7.8f, FontStyle.Regular);
        _avFont = new Font(AtelierPalette.SerifFamily, 12.5f, FontStyle.Bold);
        _microFont = new Font(AtelierPalette.UiFamily, 7.1f, FontStyle.Bold);
        _nameFont = new Font(AtelierPalette.UiFamily, 10.2f, FontStyle.Bold | FontStyle.Underline);
        _newFontRegular = new Font(AtelierPalette.UiFamily, 9.2f, FontStyle.Underline);
        _newFontBold = new Font(AtelierPalette.UiFamily, 9.2f, FontStyle.Bold | FontStyle.Underline);
        _stFontRegular = new Font(AtelierPalette.UiFamily, 8.2f, FontStyle.Regular);
        _stFontBold = new Font(AtelierPalette.UiFamily, 8.2f, FontStyle.Bold);
        _srvFont = new Font(AtelierPalette.UiFamily, 9.2f, FontStyle.Bold);
        _playFont = new Font(AtelierPalette.SerifFamily, 15f, FontStyle.Bold);
        _playFontBundles = new Font(AtelierPalette.SerifFamily, 12.2f, FontStyle.Bold);

        _sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        _sfNear = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
        _sfNearEllipsis = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };
        _sfFar = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };

        InitMotes();

        // 32ms aligns cleanly with 2x Windows 15.625ms WM_TIMER resolution (~31 FPS steady, zero cadence stutter)
        _animTimer = new System.Windows.Forms.Timer { Interval = 32 };
        _animTimer.Tick += OnAnimTick;
        _animTimer.Start();

        _transitionTimer = new System.Windows.Forms.Timer { Interval = 10 };
        _transitionTimer.Tick += OnTransitionTick;
    }

    private void InitMotes()
    {
        for (int i = 0; i < _motes.Length; i++)
        {
            _motes[i] = new DustMote
            {
                X = (float)_rng.NextDouble(),
                Y = (float)_rng.NextDouble(),
                SpeedY = 0.014f + (float)_rng.NextDouble() * 0.026f,
                Radius = 1.2f + (float)_rng.NextDouble() * 3.0f,
                Phase = (float)(_rng.NextDouble() * Math.PI * 2),
                SwayAmp = 0.008f + (float)_rng.NextDouble() * 0.016f,
                MaxAlpha = 0.25f + (float)_rng.NextDouble() * 0.55f,
                TintIndex = i % MoteTints.Length
            };
        }
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        if (IsDisposed || !Visible || _overlayMode != OverlayAnimMode.None)
        {
            _frameSw.Restart();
            return;
        }

        var form = FindForm();
        if (form is null || form.WindowState == FormWindowState.Minimized)
        {
            _frameSw.Restart();
            return;
        }

        if (!form.ContainsFocus && !State.ForceActive && _hover == HeroHotspot.None && !State.ShowProgress && !State.Busy)
        {
            _frameSw.Restart();
            return;
        }

        float dt = Math.Clamp((float)_frameSw.Elapsed.TotalSeconds, 0.001f, 0.08f);
        _frameSw.Restart();

        float effectiveDt = State.AnimationsPaused ? dt * 0.25f : dt;
        _elapsed += effectiveDt;

        // Frame-rate-independent exponential smoothing
        float pFactor = 1f - MathF.Exp(-5.5f * dt);
        _curPx += (_targetPx - _curPx) * pFactor;
        _curPy += (_targetPy - _curPy) * pFactor;

        float targetGear = _hover == HeroHotspot.SettingsButton ? 45f : 0f;
        _gearAngle += (targetGear - _gearAngle) * (1f - MathF.Exp(-10f * dt));

        float targetPlay = _hover == HeroHotspot.PlayHeroButton && !State.Busy ? 1f : 0f;
        _playHoverT += (targetPlay - _playHoverT) * (1f - MathF.Exp(-14f * dt));

        if (!State.LowCpuStaticMode && !State.AnimationsPaused && !State.OverlayDimActive)
        {
            for (int i = 0; i < _motes.Length; i++)
            {
                _motes[i].Y -= _motes[i].SpeedY * effectiveDt;
                if (_motes[i].Y < -0.05f)
                {
                    _motes[i].Y = 1.04f;
                    _motes[i].X = (float)_rng.NextDouble();
                }
            }
        }

        Invalidate();
    }

    private int S(int px) => ScalePx(px);

    public void InvalidateLayerCache()
    {
        DisposeLayerCache();
        _frozenScene?.Dispose();
        _frozenScene = null;
        _frameSw.Restart();
        Invalidate();
    }

    private void EnsureLayerCache()
    {
        if (_cachedSize == ClientSize
            && _cachedReleaseMode == State.IsReleaseMode
            && _cachedLowCpuMode == State.LowCpuStaticMode
            && _bgBaked is not null)
        {
            return;
        }
        if (Width <= 10 || Height <= 10) return;

        LayoutRegions();
        DisposeLayerCache();
        _cachedSize = ClientSize;
        _cachedReleaseMode = State.IsReleaseMode;
        _cachedLowCpuMode = State.LowCpuStaticMode;

        float hUnit = Height / 660f;
        _logoScaled = ScaleByHeight(_assets.TitleLogo, (int)(205 * hUnit));
        _goddessScaled = ScaleByHeight(_assets.Chara04Goddess, (int)(445 * hUnit));
        _roseScaled = ScaleByHeight(_assets.Chara05Rose, (int)(450 * hUnit));
        _maleScaled = ScaleByHeight(_assets.Chara03Male, (int)(325 * hUnit));
        _femaleScaled = ScaleByHeight(_assets.Chara02Female, (int)(295 * hUnit));
        _duoScaled = ScaleByHeight(_assets.Chara01Duo, (int)(260 * hUnit));
        _fairiesBackScaled = ScaleByHeight(_assets.FxFairiesBack, (int)(365 * hUnit));
        _butterfliesScaled = ScaleByHeight(_assets.FxButterflies, (int)(135 * hUnit));
        _fairiesFrontScaled = ScaleByHeight(_assets.FxFairiesFront, (int)(440 * hUnit));
        _puniScaled = ScaleByHeight(_assets.PuniMascot, S(42));

        // Pre-render flask glow radial sprite once (eliminates per-frame PathGradientBrush CPU rasterization)
        int glowDiam = Math.Max(24, (int)Math.Round(Height * 0.27f));
        _flaskGlowSprite = new Bitmap(glowDiam, glowDiam, PixelFormat.Format32bppPArgb);
        using (var gg = Graphics.FromImage(_flaskGlowSprite))
        {
            gg.Clear(Color.Transparent);
            DrawSoftGlow(gg, glowDiam * 0.5f, glowDiam * 0.5f, glowDiam * 0.5f, Color.FromArgb(145, 130, 232, 255));
        }

        // Pre-bake static chrome overlay (topScrim, botScrim with TileFlipXY, logo soft glow, capsule, divider, credit, outer border)
        _staticChromeLayer = BuildStaticChromeLayer();

        if (State.LowCpuStaticMode)
        {
            // Bake entire background + characters + logo + static chrome into ONE opaque 32bppPArgb bitmap!
            var baked = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(baked))
            {
                g.CompositingQuality = CompositingQuality.HighSpeed;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                using (var bgFull = BuildOverscanBackground(Width, Height))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImageUnscaled(bgFull, 0, 0);
                }
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                DrawCenteredBitmap(g, _fairiesBackScaled, Width * 0.72f, Height * 0.44f);
                DrawCenteredBitmap(g, _fairiesFrontScaled, Width * 0.60f, Height * 0.54f);
                DrawCenteredBitmap(g, _goddessScaled, Width * 0.56f, Height * 0.305f);
                DrawCenteredBitmap(g, _roseScaled, Width * 0.875f, Height * 0.295f);
                DrawCenteredBitmap(g, _maleScaled, Width * 0.625f, Height * 0.455f);
                DrawCenteredBitmap(g, _femaleScaled, Width * 0.788f, Height * 0.545f);
                if (_flaskGlowSprite is not null)
                {
                    SetFlaskAlpha(0.75f);
                    int fx = (int)Math.Round(Width * 0.688f - _flaskGlowSprite.Width * 0.5f);
                    int fy = (int)Math.Round(Height * 0.515f - _flaskGlowSprite.Height * 0.5f);
                    g.DrawImage(_flaskGlowSprite, new Rectangle(fx, fy, _flaskGlowSprite.Width, _flaskGlowSprite.Height),
                        0, 0, _flaskGlowSprite.Width, _flaskGlowSprite.Height, GraphicsUnit.Pixel, _flaskIa);
                }
                DrawCenteredBitmap(g, _butterfliesScaled, Width * 0.72f, Height * 0.22f);
                DrawCenteredBitmap(g, _duoScaled, Width * 0.695f, Height * 0.755f);
                g.DrawImageUnscaled(_staticChromeLayer, 0, 0);
                if (_logoScaled is not null)
                    g.DrawImageUnscaled(_logoScaled, S(34), S(42));
            }
            _bgBaked = baked;
        }
        else
        {
            _bgBaked = BuildOverscanBackground(Width + BgOverscanX, Height + BgOverscanY);
        }
    }

    private Bitmap BuildOverscanBackground(int targetW, int targetH)
    {
        float bgScale = Math.Max(targetW / (float)_assets.TitleBg.Width, targetH / (float)_assets.TitleBg.Height);
        int scaledW = Math.Max(targetW, (int)Math.Ceiling(_assets.TitleBg.Width * bgScale));
        int scaledH = Math.Max(targetH, (int)Math.Ceiling(_assets.TitleBg.Height * bgScale));
        int srcX = (targetW - scaledW) / 2;
        int srcY = (targetH - scaledH) / 2;

        var baked = new Bitmap(targetW, targetH, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(baked);
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(_assets.TitleBg, srcX, srcY, scaledW, scaledH);

        g.CompositingMode = CompositingMode.SourceOver;
        using var warmWash = AtelierPalette.CreateHorizontalGradient(
            new RectangleF(0, 0, targetW, targetH),
            Color.FromArgb(24, 25, 18, 42),
            Color.FromArgb(14, 18, 22, 38));
        g.FillRectangle(warmWash, 0, 0, targetW, targetH);
        return baked;
    }

    private Bitmap BuildStaticChromeLayer()
    {
        var layer = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(layer);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        // Top & bottom scrims using WrapMode.TileFlipXY + 1px extended span to permanently eliminate GDI+ black seam lines
        int topH = S(86);
        using (var topScrim = AtelierPalette.CreateVerticalGradient(
            new RectangleF(0, 0, Width, topH),
            Color.FromArgb(148, 12, 16, 28),
            Color.FromArgb(0, 12, 16, 28)))
        {
            g.FillRectangle(topScrim, 0, 0, Width, topH);
        }

        int botH = S(205);
        int botY = Height - botH;
        using (var botScrim = AtelierPalette.CreateVerticalGradient(
            new RectangleF(0, botY, Width, botH),
            Color.FromArgb(0, 14, 18, 30),
            Color.FromArgb(236, 12, 16, 28)))
        {
            g.FillRectangle(botScrim, 0, botY, Width, botH);
        }

        // Static left-side warm glow behind the official Season 2 HD logo (rasterized once!)
        DrawSoftGlow(g, Width * 0.23f, Height * 0.26f, Width * 0.28f, Color.FromArgb(62, 255, 248, 224));

        // Frosted capsule subtitle tag beneath logo
        var tag = State.IsReleaseMode ? "OFFLINE EDITION  •  ZERO ROOT" : "OFFLINE EDITION  •  DEV WORKSPACE";
        var sz = g.MeasureString(tag, _subFont);
        var tagRect = new RectangleF(S(46), S(42) + (_logoScaled?.Height ?? S(190)) + S(4), sz.Width + S(24), S(24));
        using (var tp = AtelierPalette.CreateRoundedRect(tagRect, tagRect.Height / 2f))
        using (var tBg = new SolidBrush(Color.FromArgb(182, 18, 22, 36)))
        using (var tPen = new Pen(AtelierPalette.GoldBorder, 1f))
        {
            g.FillPath(tBg, tp);
            g.DrawPath(tPen, tp);
        }
        _reusableBrush.Color = AtelierPalette.GoldLight;
        g.DrawString(tag, _subFont, _reusableBrush, tagRect, _sfCenter);

        // Champagne-gold hairline divider (──── ◇ ────)
        float left = S(30);
        float right = Width - S(30);
        float midX = Width / 2f;
        float d = S(5);
        using (var lineBrL = AtelierPalette.CreateHorizontalGradient(
            new RectangleF(left, _dividerY - 2f, Math.Max(4f, midX - left), 4f),
            Color.FromArgb(10, 234, 199, 123),
            Color.FromArgb(190, 234, 199, 123)))
        using (var penL = new Pen(lineBrL, 1.1f))
        {
            g.DrawLine(penL, left, _dividerY, midX - d * 1.6f, _dividerY);
        }
        using (var lineBrR = AtelierPalette.CreateHorizontalGradient(
            new RectangleF(midX, _dividerY - 2f, Math.Max(4f, right - midX), 4f),
            Color.FromArgb(190, 234, 199, 123),
            Color.FromArgb(10, 234, 199, 123)))
        using (var penR = new Pen(lineBrR, 1.1f))
        {
            g.DrawLine(penR, midX + d * 1.6f, _dividerY, right, _dividerY);
        }
        using (var diaPen = new Pen(AtelierPalette.GoldLight, 1.3f))
        using (var diaFill = new SolidBrush(Color.FromArgb(220, 20, 24, 38)))
        {
            PointF[] pts = [new(midX, _dividerY - d), new(midX + d, _dividerY), new(midX, _dividerY + d), new(midX - d, _dividerY)];
            g.FillPolygon(diaFill, pts);
            g.DrawPolygon(diaPen, pts);
        }

        // Bottom-right subtle credit line
        _reusableBrush.Color = Color.FromArgb(150, 190, 200, 218);
        g.DrawString("AO Offline v3.15.3  •  Assets © KOEI TECMO / NHN", _footFont, _reusableBrush,
            new RectangleF(Width - S(360), Height - S(27), S(330), S(20)), _sfFar);

        // Outer champagne-gold frame border
        g.DrawRectangle(_framePen, 0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        return layer;
    }

    private void SetFlaskAlpha(float alpha)
    {
        _flaskCm.Matrix33 = Math.Clamp(alpha, 0f, 1f);
        _flaskIa.SetColorMatrix(_flaskCm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
    }

    private static Bitmap ScaleByHeight(Bitmap src, int targetH)
    {
        int h = Math.Max(16, targetH);
        int w = Math.Max(16, (int)Math.Round(src.Width * (h / (float)src.Height)));
        return ThemeAssets.ScaleToPArgb(src, w, h);
    }

    private void LayoutRegions()
    {
        int padX = S(30);
        int topY = S(12);

        _rcClose = new RectangleF(Width - S(42), topY, S(30), S(28));
        _rcMin = new RectangleF(_rcClose.Left - S(34), topY, S(30), S(28));
        _rcLogs = new RectangleF(_rcMin.Left - S(58), topY, S(48), S(28));
        _rcUpdates = new RectangleF(_rcLogs.Left - S(76), topY, S(68), S(28));
        _rcGmTool = new RectangleF(_rcUpdates.Left - S(82), topY, S(74), S(28));
        _rcVersion = new RectangleF(_rcGmTool.Left - S(84), topY, S(74), S(28));

        _dividerY = Height - S(112);
        int dockCenterY = Height - S(62);

        int pillH = S(52);
        int pillW = S(268);
        _rcAccountPill = new RectangleF(padX, dockCenterY - pillH / 2f, pillW, pillH);
        _rcNewAcc = new RectangleF(_rcAccountPill.Right + S(16), dockCenterY - S(14), S(68), S(28));
        _rcStatus = new RectangleF(padX, Height - S(27), S(460), S(20));

        int playW = S(214);
        int playH = S(54);
        _rcPlayBtn = new RectangleF(Width - padX - playW, dockCenterY - playH / 2f, playW, playH);

        int srvW = S(122);
        int srvH = S(46);
        _rcServerBtn = new RectangleF(_rcPlayBtn.Left - S(12) - srvW, dockCenterY - srvH / 2f, srvW, srvH);

        int circ = S(46);
        _rcSettingsBtn = new RectangleF(_rcServerBtn.Left - S(10) - circ, dockCenterY - circ / 2f, circ, circ);
        _rcMenuBtn = new RectangleF(_rcSettingsBtn.Left - S(10) - circ, dockCenterY - circ / 2f, circ, circ);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutRegions();
        EnsureLayerCache();
        InvalidateFrozenBackdrop();
    }

    public void InvalidateFrozenBackdrop()
    {
        if (_overlayMode is OverlayAnimMode.DrawerOpen or OverlayAnimMode.PopoverOpen)
        {
            CaptureFrozenScene();
            Invalidate();
        }
        else if (_overlayMode == OverlayAnimMode.None)
        {
            _frozenScene?.Dispose();
            _frozenScene = null;
        }
    }

    public void BeginDrawerOpenTransition(Bitmap drawerSnap, Rectangle targetRect, Action onComplete)
    {
        StartTransition(OverlayAnimMode.DrawerOpening, "drawer-open", drawerSnap, targetRect, 170f, onComplete);
    }

    public void BeginDrawerCloseTransition(Bitmap drawerSnap, Rectangle fromRect)
    {
        StartTransition(OverlayAnimMode.DrawerClosing, "drawer-close", drawerSnap, fromRect, 145f, null);
    }

    public void BeginPopoverOpenTransition(Bitmap popoverSnap, Rectangle targetRect, Action onComplete)
    {
        StartTransition(OverlayAnimMode.PopoverOpening, "popover-open", popoverSnap, targetRect, 135f, onComplete);
    }

    public void BeginPopoverCloseTransition(Bitmap popoverSnap, Rectangle fromRect)
    {
        StartTransition(OverlayAnimMode.PopoverClosing, "popover-close", popoverSnap, fromRect, 115f, null);
    }

    public void CancelOverlayImmediately()
    {
        _transitionTimer.Stop();
        _overlaySw.Stop();
        _onTransitionDone = null;
        _overlaySnap?.Dispose();
        _overlaySnap = null;
        _frozenScene?.Dispose();
        _frozenScene = null;
        _overlayMode = OverlayAnimMode.None;
        _overlayProgress = 1f;
        State.OverlayDimActive = false;
        _frameSw.Restart();
        if (!IsDisposed && !_animTimer.Enabled)
            _animTimer.Start();
        Invalidate();
    }

    public string GetLastAnimPerfSummary() =>
        _animPerfHistory.Count == 0
            ? "No overlay transitions recorded."
            : string.Join(Environment.NewLine, _animPerfHistory);

    public string GetHeroFramePerfSummary()
    {
        if (_heroPaintMs.Count == 0)
            return "hero-idle: frames=0";
        return $"hero-idle: frames={_heroPaintMs.Count}, avgPaintMs={_heroPaintMs.Average():F2}, maxPaintMs={_heroPaintMs.Max():F2}";
    }

    private void StartTransition(OverlayAnimMode mode, string label, Bitmap snap, Rectangle rect, float durationMs, Action? onComplete)
    {
        _transitionTimer.Stop();
        _onTransitionDone = null;
        _overlaySnap?.Dispose();

        LayoutRegions();
        EnsureLayerCache();
        if (_frozenScene is null || _frozenScene.Size != ClientSize)
            CaptureFrozenScene();

        _animTimer.Stop();
        _overlayMode = mode;
        _lastAnimLabel = label;
        _lastAnimPaintMs.Clear();
        _overlaySnap = snap;
        _overlayTargetRect = rect;
        _overlayDurationMs = Math.Max(40f, durationMs);
        _onTransitionDone = onComplete;
        _overlayProgress = 0f;
        State.OverlayDimActive = true;
        _overlaySw.Restart();
        _transitionTimer.Start();
        Invalidate();
    }

    private void OnTransitionTick(object? sender, EventArgs e)
    {
        if (IsDisposed) { _transitionTimer.Stop(); return; }
        float t = Math.Clamp((float)_overlaySw.Elapsed.TotalMilliseconds / _overlayDurationMs, 0f, 1f);
        _overlayProgress = t;
        Invalidate();
        Update();

        if (t >= 1f)
        {
            _transitionTimer.Stop();
            _overlaySw.Stop();
            RecordAnimPerf();

            var finishedMode = _overlayMode;
            var cb = _onTransitionDone;
            _onTransitionDone = null;
            _overlaySnap?.Dispose();
            _overlaySnap = null;

            if (finishedMode is OverlayAnimMode.DrawerOpening or OverlayAnimMode.PopoverOpening)
            {
                _overlayMode = finishedMode == OverlayAnimMode.DrawerOpening ? OverlayAnimMode.DrawerOpen : OverlayAnimMode.PopoverOpen;
                cb?.Invoke();
                Invalidate();
            }
            else
            {
                _frozenScene?.Dispose();
                _frozenScene = null;
                _overlayMode = OverlayAnimMode.None;
                State.OverlayDimActive = false;
                _frameSw.Restart();
                if (!_animTimer.Enabled) _animTimer.Start();
                Invalidate();
            }
        }
    }

    private void RecordAnimPerf()
    {
        if (_lastAnimPaintMs.Count == 0) return;
        double avg = _lastAnimPaintMs.Average();
        double max = _lastAnimPaintMs.Max();
        _animPerfHistory.Add($"{_lastAnimLabel}: frames={_lastAnimPaintMs.Count}, avgPaintMs={avg:F2}, maxPaintMs={max:F2}, durationMs={_overlaySw.Elapsed.TotalMilliseconds:F1}");
    }

    private void CaptureFrozenScene()
    {
        if (Width <= 10 || Height <= 10) return;
        _frozenScene?.Dispose();
        var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            PaintHeroScene(g, recordPerf: false);
        }
        _frozenScene = bmp;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _frameSw.Restart();
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Width > 0 && Height > 0)
        {
            _targetPx = Math.Clamp((e.X / (float)Width - 0.5f) * 2f, -1f, 1f);
            _targetPy = Math.Clamp((e.Y / (float)Height - 0.5f) * 2f, -1f, 1f);
        }

        var next = State.OverlayDimActive && _overlayMode is not (OverlayAnimMode.DrawerClosing or OverlayAnimMode.PopoverClosing)
            ? HeroHotspot.None
            : HitTest(e.Location);
        if (next != _hover)
        {
            _hover = next;
            Cursor = _hover != HeroHotspot.None ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = HeroHotspot.None;
        _pressed = HeroHotspot.None;
        _targetPx = 0f;
        _targetPy = 0f;
        Cursor = Cursors.Default;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;

        // Never swallow clicks during a closing overlay animation!
        if (_overlayMode is OverlayAnimMode.DrawerClosing or OverlayAnimMode.PopoverClosing)
        {
            CancelOverlayImmediately();
        }
        else if (State.OverlayDimActive)
        {
            BackgroundClicked?.Invoke();
            return;
        }

        var hit = HitTest(e.Location);
        if (hit != HeroHotspot.None)
        {
            _pressed = hit;
            Invalidate();
            return;
        }

        var form = FindForm();
        if (form is not null)
        {
            ReleaseCapture();
            SendMessage(form.Handle, WmNclButtonDown, HtCaption, 0);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        var hit = State.OverlayDimActive ? HeroHotspot.None : HitTest(e.Location);
        var wasPressed = _pressed;
        _pressed = HeroHotspot.None;
        Invalidate();
        if (hit != HeroHotspot.None && hit == wasPressed)
        {
            HotspotClicked?.Invoke(hit);
        }
    }

    private HeroHotspot HitTest(Point pt)
    {
        if (_rcPlayBtn.Width <= 0) LayoutRegions();
        if (_rcClose.Contains(pt)) return HeroHotspot.CloseButton;
        if (_rcMin.Contains(pt)) return HeroHotspot.MinButton;
        if (_rcLogs.Contains(pt)) return HeroHotspot.LogsLink;
        if (_rcUpdates.Contains(pt)) return HeroHotspot.UpdatesLink;
        if (_rcGmTool.Contains(pt)) return HeroHotspot.GmToolLink;
        if (_rcVersion.Contains(pt)) return HeroHotspot.VersionTag;
        if (_rcPlayBtn.Contains(pt)) return HeroHotspot.PlayHeroButton;
        if (_rcServerBtn.Contains(pt)) return HeroHotspot.ServerButton;
        if (_rcSettingsBtn.Contains(pt)) return HeroHotspot.SettingsButton;
        if (_rcMenuBtn.Contains(pt)) return HeroHotspot.MenuButton;
        if (_rcAccountPill.Contains(pt)) return HeroHotspot.AccountPill;
        if (_rcNewAcc.Contains(pt)) return HeroHotspot.NewAccountLink;
        if (_rcStatus.Contains(pt)) return HeroHotspot.StatusStrip;
        return HeroHotspot.None;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        LayoutRegions();
        EnsureLayerCache();
        if (_bgBaked is null) return;

        var g = e.Graphics;

        // Fast-path: pure bitmap blit during Drawer/Popover transitions and static open state
        if (_overlayMode != OverlayAnimMode.None && _frozenScene is not null && _frozenScene.Size == ClientSize)
        {
            long t0 = Stopwatch.GetTimestamp();
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(_frozenScene, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;

            float ease = 1f - (float)Math.Pow(1f - _overlayProgress, 3);
            int dimAlpha = _overlayMode switch
            {
                OverlayAnimMode.DrawerOpening or OverlayAnimMode.PopoverOpening => (int)Math.Round(115f * ease),
                OverlayAnimMode.DrawerClosing or OverlayAnimMode.PopoverClosing => (int)Math.Round(115f * (1f - ease)),
                _ => 115
            };
            if (dimAlpha > 0)
            {
                _reusableBrush.Color = Color.FromArgb(dimAlpha, 8, 10, 18);
                g.FillRectangle(_reusableBrush, ClientRectangle);
            }

            if (_overlaySnap is not null)
            {
                if (_overlayMode is OverlayAnimMode.DrawerOpening or OverlayAnimMode.DrawerClosing)
                {
                    int x = _overlayMode == OverlayAnimMode.DrawerOpening
                        ? Width - (int)Math.Round(_overlayTargetRect.Width * ease)
                        : _overlayTargetRect.Left + (int)Math.Round(_overlayTargetRect.Width * ease);

                    int shW = S(18);
                    if (x > 0 && x < Width)
                    {
                        var shRect = new Rectangle(x - shW, 0, shW, Height);
                        using var shBr = AtelierPalette.CreateHorizontalGradient(
                            shRect,
                            Color.FromArgb(0, 0, 0, 0),
                            Color.FromArgb(135, 0, 0, 0));
                        g.FillRectangle(shBr, shRect);
                    }
                    g.DrawImageUnscaled(_overlaySnap, x, 0);
                }
                else if (_overlayMode is OverlayAnimMode.PopoverOpening or OverlayAnimMode.PopoverClosing)
                {
                    float alpha = _overlayMode == OverlayAnimMode.PopoverOpening
                        ? 0.15f + 0.85f * ease
                        : Math.Max(0f, 1f - ease);
                    int offsetY = _overlayMode == OverlayAnimMode.PopoverOpening
                        ? (int)Math.Round(S(14) * (1f - ease))
                        : (int)Math.Round(S(10) * ease);

                    var dst = new Rectangle(_overlayTargetRect.Left, _overlayTargetRect.Top + offsetY, _overlaySnap.Width, _overlaySnap.Height);
                    SetFlaskAlpha(alpha);
                    g.DrawImage(_overlaySnap, dst, 0, 0, _overlaySnap.Width, _overlaySnap.Height, GraphicsUnit.Pixel, _flaskIa);
                }
            }

            g.DrawRectangle(_framePen, 0.5f, 0.5f, Width - 1.5f, Height - 1.5f);

            if (_overlayMode is OverlayAnimMode.DrawerOpening or OverlayAnimMode.DrawerClosing or OverlayAnimMode.PopoverOpening or OverlayAnimMode.PopoverClosing)
            {
                double elapsedMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                _lastAnimPaintMs.Add(elapsedMs);
            }
            return;
        }

        PaintHeroScene(g, recordPerf: true);

        if (State.OverlayDimActive)
        {
            g.FillRectangle(_dimBrush, ClientRectangle);
            g.DrawRectangle(_framePen, 0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        }
    }

    private void PaintHeroScene(Graphics g, bool recordPerf)
    {
        if (_bgBaked is null || _staticChromeLayer is null) return;
        long t0 = recordPerf ? Stopwatch.GetTimestamp() : 0;

        // Fast integer-aligned opaque background blit (zero CPU resampling!)
        g.CompositingQuality = CompositingQuality.HighSpeed;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.SmoothingMode = SmoothingMode.None;
        g.CompositingMode = CompositingMode.SourceCopy;

        if (State.LowCpuStaticMode)
        {
            g.DrawImageUnscaled(_bgBaked, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;
        }
        else
        {
            int maxShiftX = Math.Max(0, (_bgBaked.Width - Width) / 2);
            int maxShiftY = Math.Max(0, (_bgBaked.Height - Height) / 2);
            int bgX = Math.Clamp(-maxShiftX - (int)Math.Round(_curPx * 5f), Width - _bgBaked.Width, 0);
            int bgY = Math.Clamp(-maxShiftY - (int)Math.Round(_curPy * 3f), Height - _bgBaked.Height, 0);
            g.DrawImageUnscaled(_bgBaked, bgX, bgY);

            g.CompositingMode = CompositingMode.SourceOver;

            // 2. Back fairy feathers
            DrawCenteredLayer(g, _fairiesBackScaled, Width * 0.72f, Height * 0.44f, 0.25f, 4f, 0.65f, 0f);
            DrawCenteredLayer(g, _fairiesFrontScaled, Width * 0.60f, Height * 0.54f, 0.30f, 4.8f, 0.60f, 3.1f);

            // 3. Ethereal back heroines
            DrawCenteredLayer(g, _goddessScaled, Width * 0.56f, Height * 0.305f, 0.36f, 3.6f, 0.85f, 0.7f);
            DrawCenteredLayer(g, _roseScaled, Width * 0.875f, Height * 0.295f, 0.40f, 4.2f, 0.78f, 1.9f);

            // 4. Mid protagonists
            float maleBob = (float)Math.Sin(_elapsed * 0.95f + 0.4f) * 3.5f;
            float maleCx = Width * 0.625f - _curPx * 8.0f;
            float maleCy = Height * 0.455f - _curPy * 4.8f + maleBob;
            DrawCenteredBitmap(g, _maleScaled, maleCx, maleCy);

            float femaleBob = (float)Math.Sin(_elapsed * 1.05f + 1.4f) * 3.2f;
            float femaleCx = Width * 0.788f - _curPx * 9.0f;
            float femaleCy = Height * 0.545f - _curPy * 5.0f + femaleBob;
            DrawCenteredBitmap(g, _femaleScaled, femaleCx, femaleCy);

            // Pulsing alchemy flask glow using pre-baked radial sprite + reused ImageAttributes
            if (_flaskGlowSprite is not null)
            {
                float pulse = 0.58f + 0.42f * (float)Math.Sin(_elapsed * 2.1f);
                SetFlaskAlpha(pulse);
                int fx = (int)Math.Round(Width * 0.688f - _curPx * 8.5f - _flaskGlowSprite.Width * 0.5f);
                int fy = (int)Math.Round(Height * 0.515f - _curPy * 5f + maleBob - _flaskGlowSprite.Height * 0.5f);
                g.DrawImage(_flaskGlowSprite, new Rectangle(fx, fy, _flaskGlowSprite.Width, _flaskGlowSprite.Height),
                    0, 0, _flaskGlowSprite.Width, _flaskGlowSprite.Height, GraphicsUnit.Pixel, _flaskIa);
            }

            // 5. Floating butterflies & foreground duo
            DrawCenteredLayer(g, _butterfliesScaled, Width * 0.72f, Height * 0.22f, 0.92f, 6.5f, 1.45f, 0.2f);
            DrawCenteredLayer(g, _duoScaled, Width * 0.695f, Height * 0.755f, 0.86f, 4.0f, 0.90f, 2.5f);

            // 6. Rising gold/aqua dust motes
            DrawMotes(g);

            // 7. Single pre-baked static chrome layer (scrims, logo glow, subtitle pill, divider, credit, outer border)
            g.DrawImageUnscaled(_staticChromeLayer, 0, 0);

            // 8. Official HD Season 2 Logo
            if (_logoScaled is not null)
            {
                int lx = (int)Math.Round(S(34) - _curPx * 2.5f);
                int ly = (int)Math.Round(S(42) - _curPy * 1.5f);
                g.DrawImageUnscaled(_logoScaled, lx, ly);
            }
        }

        // Enable AA only for crisp vector UI chrome
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (State.ShowProgress)
            DrawDividerProgress(g);

        DrawTopBar(g);
        DrawAccountArea(g);
        DrawActionDock(g);

        if (recordPerf)
        {
            double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            _heroPaintMs.Add(ms);
            if (_heroPaintMs.Count > 120)
                _heroPaintMs.RemoveAt(0);
        }
    }

    private void DrawCenteredLayer(Graphics g, Bitmap? bmp, float normX, float normY, float depth, float bobAmp, float bobSpeed, float phase)
    {
        if (bmp is null) return;
        float bob = (float)Math.Sin(_elapsed * bobSpeed + phase) * bobAmp;
        float cx = normX - _curPx * (depth * 14f);
        float cy = normY - _curPy * (depth * 7.5f) + bob;
        DrawCenteredBitmap(g, bmp, cx, cy);
    }

    private static void DrawCenteredBitmap(Graphics g, Bitmap? bmp, float cx, float cy)
    {
        if (bmp is null) return;
        g.DrawImageUnscaled(bmp, (int)Math.Round(cx - bmp.Width * 0.5f), (int)Math.Round(cy - bmp.Height * 0.5f));
    }

    private static void DrawSoftGlow(Graphics g, float cx, float cy, float radius, Color centerColor)
    {
        if (radius <= 2f) return;
        using var path = new GraphicsPath();
        path.AddEllipse(cx - radius, cy - radius, radius * 2f, radius * 2f);
        using var pgb = new PathGradientBrush(path)
        {
            CenterColor = centerColor,
            SurroundColors = [Color.FromArgb(0, centerColor.R, centerColor.G, centerColor.B)]
        };
        g.FillPath(pgb, path);
    }

    private void DrawMotes(Graphics g)
    {
        for (int i = 0; i < _motes.Length; i++)
        {
            ref readonly var m = ref _motes[i];
            float sx = (m.X + (float)Math.Sin(_elapsed * 0.7f + m.Phase) * m.SwayAmp) * Width;
            float sy = m.Y * Height;
            float fadeEdge = Math.Min(1f, Math.Min(m.Y * 4f, (1f - m.Y) * 4f));
            float twinkle = 0.55f + 0.45f * (float)Math.Sin(_elapsed * 2.2f + m.Phase * 2f);
            int alpha = Math.Clamp((int)(m.MaxAlpha * fadeEdge * twinkle * 255f), 0, 220);
            if (alpha <= 4) continue;
            var tint = MoteTints[m.TintIndex];
            _reusableBrush.Color = Color.FromArgb(alpha, tint.R, tint.G, tint.B);
            g.FillEllipse(_reusableBrush, sx - m.Radius, sy - m.Radius, m.Radius * 2f, m.Radius * 2f);
        }
    }

    private void DrawTopBar(Graphics g)
    {
        _reusableBrush.Color = State.HasNewUpdate
            ? AtelierPalette.GoldLight
            : (_hover == HeroHotspot.VersionTag ? AtelierPalette.Parchment : Color.FromArgb(200, 222, 228, 240));
        g.DrawString(State.HasNewUpdate ? $"● {State.VersionText}" : State.VersionText,
            State.HasNewUpdate ? _verFontBold : _verFontRegular, _reusableBrush, _rcVersion, _sfCenter);

        DrawTopLink(g, _rcGmTool, "GM Tool", HeroHotspot.GmToolLink);
        DrawTopLink(g, _rcUpdates, "Updates", HeroHotspot.UpdatesLink);
        DrawTopLink(g, _rcLogs, "Logs", HeroHotspot.LogsLink);

        if (_hover == HeroHotspot.MinButton)
        {
            _reusableBrush.Color = Color.FromArgb(65, 255, 255, 255);
            using var hp = AtelierPalette.CreateRoundedRect(_rcMin, 6f);
            g.FillPath(_reusableBrush, hp);
        }
        using (var mp = new Pen(_hover == HeroHotspot.MinButton ? Color.White : Color.FromArgb(210, 240, 240, 245), 1.6f))
        {
            g.DrawLine(mp, _rcMin.X + S(9), _rcMin.Y + _rcMin.Height * 0.56f, _rcMin.Right - S(9), _rcMin.Y + _rcMin.Height * 0.56f);
        }

        if (_hover == HeroHotspot.CloseButton)
        {
            _reusableBrush.Color = Color.FromArgb(190, 200, 56, 62);
            using var hp = AtelierPalette.CreateRoundedRect(_rcClose, 6f);
            g.FillPath(_reusableBrush, hp);
        }
        using (var xp = new Pen(_hover == HeroHotspot.CloseButton ? Color.White : Color.FromArgb(215, 240, 240, 245), 1.6f))
        {
            float pad = S(9);
            g.DrawLine(xp, _rcClose.X + pad, _rcClose.Y + pad - S(1), _rcClose.Right - pad, _rcClose.Bottom - pad + S(1));
            g.DrawLine(xp, _rcClose.Right - pad, _rcClose.Y + pad - S(1), _rcClose.X + pad, _rcClose.Bottom - pad + S(1));
        }
    }

    private void DrawTopLink(Graphics g, RectangleF rc, string label, HeroHotspot id)
    {
        bool hov = _hover == id;
        _reusableBrush.Color = hov ? AtelierPalette.GoldLight : Color.FromArgb(218, 240, 240, 246);
        g.DrawString(label, _navFont, _reusableBrush, rc, _sfCenter);
        if (hov)
        {
            using var pen = new Pen(AtelierPalette.GoldBright, 1f);
            g.DrawLine(pen, rc.X + S(6), rc.Bottom - S(4), rc.Right - S(6), rc.Bottom - S(4));
        }
    }

    private void DrawDividerProgress(Graphics g)
    {
        float left = S(30);
        float right = Width - S(30);
        float barH = S(3);
        float trackW = right - left;
        float fillW = trackW * (Math.Clamp(State.ProgressPercent, 0, 100) / 100f);
        _reusableBrush.Color = Color.FromArgb(70, 255, 255, 255);
        g.FillRectangle(_reusableBrush, left, _dividerY - barH / 2f, trackW, barH);
        if (fillW > 2f)
        {
            using var fillBr = AtelierPalette.CreateHorizontalGradient(
                new RectangleF(left, _dividerY - barH, fillW, barH * 2),
                AtelierPalette.GoldDark,
                AtelierPalette.GoldLight);
            g.FillRectangle(fillBr, left, _dividerY - barH / 2f, fillW, barH);
        }
    }

    private void DrawAccountArea(Graphics g)
    {
        bool hovPill = _hover == HeroHotspot.AccountPill;
        using (var path = AtelierPalette.CreateRoundedRect(_rcAccountPill, S(12)))
        {
            _reusableBrush.Color = hovPill ? AtelierPalette.PillHoverBg : AtelierPalette.PillBg;
            g.FillPath(_reusableBrush, path);
            using var bPen = new Pen(hovPill ? AtelierPalette.GoldBright : AtelierPalette.GoldBorder, hovPill ? 1.4f : 1.0f);
            g.DrawPath(bPen, path);
        }

        float avSize = S(36);
        var avRect = new RectangleF(_rcAccountPill.X + S(10), _rcAccountPill.Y + (_rcAccountPill.Height - avSize) / 2f, avSize, avSize);
        using (var avBr = AtelierPalette.CreateVerticalGradient(
            avRect,
            Color.FromArgb(235, 224, 236, 252),
            Color.FromArgb(235, 178, 200, 230)))
        {
            g.FillEllipse(avBr, avRect);
        }
        using (var avPen = new Pen(Color.FromArgb(180, 234, 199, 123), 1.2f))
        {
            g.DrawEllipse(avPen, avRect);
        }
        _reusableBrush.Color = Color.FromArgb(30, 38, 56);
        g.DrawString(State.AccountInitial, _avFont, _reusableBrush, avRect, _sfCenter);

        float tx = avRect.Right + S(11);
        float tw = _rcAccountPill.Right - tx - S(26);
        _reusableBrush.Color = Color.FromArgb(175, 210, 216, 232);
        g.DrawString("PLAYING AS", _microFont, _reusableBrush, tx, _rcAccountPill.Y + S(9));
        _reusableBrush.Color = AtelierPalette.Parchment;
        g.DrawString(State.AccountLabel, _nameFont, _reusableBrush, new RectangleF(tx, _rcAccountPill.Y + S(21), tw, S(22)), _sfNearEllipsis);

        float chevX = _rcAccountPill.Right - S(18);
        float chevY = _rcAccountPill.Y + _rcAccountPill.Height / 2f;
        _chevPts[0] = new PointF(chevX - S(4), chevY - S(2));
        _chevPts[1] = new PointF(chevX + S(4), chevY - S(2));
        _chevPts[2] = new PointF(chevX, chevY + S(3));
        _reusableBrush.Color = hovPill ? AtelierPalette.GoldLight : AtelierPalette.Mist;
        g.FillPolygon(_reusableBrush, _chevPts);

        // Cute Blue Puni Mascot perched gently on Account Pill
        if (_puniScaled is not null)
        {
            float bob = State.LowCpuStaticMode ? 0f : (float)Math.Abs(Math.Sin(_elapsed * 2.15f)) * -S(5);
            int px = (int)Math.Round(_rcAccountPill.Right - _puniScaled.Width - S(26));
            int py = (int)Math.Round(_rcAccountPill.Top - _puniScaled.Height + S(12) + bob);
            _reusableBrush.Color = Color.FromArgb((int)(85 + bob * 4), 0, 0, 0);
            g.FillEllipse(_reusableBrush, px + S(6), _rcAccountPill.Top - S(2), _puniScaled.Width - S(12), S(6));
            g.DrawImageUnscaled(_puniScaled, px, py);
        }

        bool hovNew = _hover == HeroHotspot.NewAccountLink;
        _reusableBrush.Color = hovNew ? AtelierPalette.GoldLight : AtelierPalette.Parchment;
        g.DrawString("+ New", hovNew ? _newFontBold : _newFontRegular, _reusableBrush, _rcNewAcc, _sfNear);

        float dotD = S(7);
        float dotY = _rcStatus.Y + (_rcStatus.Height - dotD) / 2f;
        _reusableBrush.Color = State.Busy ? AtelierPalette.Amber : State.StatusDotColor;
        g.FillEllipse(_reusableBrush, _rcStatus.X, dotY, dotD, dotD);
        _reusableBrush.Color = _hover == HeroHotspot.StatusStrip ? AtelierPalette.GoldLight : Color.FromArgb(215, 224, 232, 245);
        g.DrawString(State.StatusText, _hover == HeroHotspot.StatusStrip ? _stFontBold : _stFontRegular, _reusableBrush,
            new RectangleF(_rcStatus.X + S(13), _rcStatus.Y, _rcStatus.Width - S(13), _rcStatus.Height), _sfNearEllipsis);
    }

    private void DrawActionDock(Graphics g)
    {
        DrawGlassCircleButton(g, _rcMenuBtn, _hover == HeroHotspot.MenuButton, AtelierButtonIcon.Menu, 0f);
        DrawGlassCircleButton(g, _rcSettingsBtn, _hover == HeroHotspot.SettingsButton, AtelierButtonIcon.Settings, _gearAngle);

        bool busy = State.Busy;

        // Server Toggle Pill
        bool srvHov = !busy && _hover == HeroHotspot.ServerButton;
        bool srvPress = !busy && _pressed == HeroHotspot.ServerButton;
        var srvRect = srvPress ? new RectangleF(_rcServerBtn.X, _rcServerBtn.Y + 1.5f, _rcServerBtn.Width, _rcServerBtn.Height) : _rcServerBtn;
        using (var path = AtelierPalette.CreateRoundedRect(srvRect, srvRect.Height / 2f))
        {
            var top = State.ServerRunning ? AtelierPalette.CrimsonTop : AtelierPalette.EmeraldTop;
            var bot = State.ServerRunning ? AtelierPalette.CrimsonBot : AtelierPalette.EmeraldBot;
            if (busy)
            {
                top = Color.FromArgb(145, top.R, top.G, top.B);
                bot = Color.FromArgb(155, bot.R, bot.G, bot.B);
            }
            else if (srvHov)
            {
                top = Color.FromArgb(top.A, Math.Min(255, top.R + 22), Math.Min(255, top.G + 22), Math.Min(255, top.B + 22));
            }
            using var br = AtelierPalette.CreateVerticalGradient(srvRect, top, bot);
            g.FillPath(br, path);
            using var pen = new Pen(srvHov ? AtelierPalette.GoldLight : (State.ServerRunning ? Color.FromArgb(165, 250, 145, 155) : Color.FromArgb(155, 118, 224, 178)), srvHov ? 1.5f : 1.1f);
            g.DrawPath(pen, path);
        }
        float sIcon = S(13);
        var sIconRect = new RectangleF(srvRect.X + S(16), srvRect.Y + (srvRect.Height - sIcon) / 2f, sIcon, sIcon);
        var srvFg = busy ? Color.FromArgb(170, AtelierPalette.Parchment.R, AtelierPalette.Parchment.G, AtelierPalette.Parchment.B) : AtelierPalette.Parchment;
        AtelierButton.DrawVectorIcon(g, State.ServerRunning ? AtelierButtonIcon.Stop : AtelierButtonIcon.Play, sIconRect, srvFg);
        _reusableBrush.Color = srvFg;
        g.DrawString(State.ServerRunning ? "Stop Srv" : "Server", _srvFont, _reusableBrush,
            new RectangleF(sIconRect.Right + S(6), srvRect.Y, srvRect.Right - sIconRect.Right - S(12), srvRect.Height), _sfNear);

        // Hero Champagne-Gold PLAY / BUNDLES / STOP / Busy Button
        bool playHov = !busy && _hover == HeroHotspot.PlayHeroButton;
        bool playPress = !busy && _pressed == HeroHotspot.PlayHeroButton;
        bool isMissingBundles = State.IsReleaseMode && !State.BundlesReady;
        bool isStopGame = State.GameRunning;

        var pRect = playPress ? new RectangleF(_rcPlayBtn.X, _rcPlayBtn.Y + 1.5f, _rcPlayBtn.Width, _rcPlayBtn.Height) : _rcPlayBtn;
        float lift = busy ? 0f : _playHoverT * 1.8f;
        pRect = new RectangleF(pRect.X - lift, pRect.Y - lift * 0.6f, pRect.Width + lift * 2f, pRect.Height + lift * 1.2f);

        if (!busy && (_playHoverT > 0.02f || (!isStopGame && !isMissingBundles)))
        {
            var glowColor = isStopGame ? Color.FromArgb((int)(45 + 65 * _playHoverT), 235, 92, 102) : Color.FromArgb((int)(45 + 85 * _playHoverT), 244, 210, 128);
            var glowRect = RectangleF.Inflate(pRect, S(6), S(5));
            using var gPath = AtelierPalette.CreateRoundedRect(glowRect, glowRect.Height / 2f);
            _reusableBrush.Color = glowColor;
            g.FillPath(_reusableBrush, gPath);
        }

        using (var path = AtelierPalette.CreateRoundedRect(pRect, pRect.Height / 2f))
        {
            Color cTop = busy
                ? Color.FromArgb(190, 168, 152, 118)
                : (isStopGame ? Color.FromArgb(245, 198, 68, 74) : AtelierPalette.GoldLight);
            Color cBot = busy
                ? Color.FromArgb(205, 118, 96, 60)
                : (isStopGame ? Color.FromArgb(250, 134, 34, 42) : AtelierPalette.GoldDark);
            using (var br = AtelierPalette.CreateVerticalGradient(pRect, cTop, cBot))
            {
                g.FillPath(br, path);
            }

            if (!busy && !isStopGame && !State.AnimationsPaused)
            {
                float cycle = _elapsed % 4.6f;
                if (cycle < 1.35f)
                {
                    float t = cycle / 1.35f;
                    float sheenX = pRect.X - pRect.Width * 0.35f + (pRect.Width * 1.7f) * t;
                    var oldClip = g.Clip;
                    g.SetClip(path, CombineMode.Intersect);
                    _sheenBand[0] = new PointF(sheenX, pRect.Top);
                    _sheenBand[1] = new PointF(sheenX + S(40), pRect.Top);
                    _sheenBand[2] = new PointF(sheenX + S(12), pRect.Bottom);
                    _sheenBand[3] = new PointF(sheenX - S(28), pRect.Bottom);
                    using (var sheenBr = AtelierPalette.CreateHorizontalGradient(
                        new RectangleF(sheenX - S(28), pRect.Top, S(68), pRect.Height),
                        Color.FromArgb(0, 255, 255, 255),
                        Color.FromArgb(95, 255, 255, 255)))
                    {
                        g.FillPolygon(sheenBr, _sheenBand);
                    }
                    g.Clip = oldClip;
                }
            }

            var inner = RectangleF.Inflate(pRect, -1.6f, -1.6f);
            using (var ip = AtelierPalette.CreateRoundedRect(inner, Math.Max(4f, inner.Height / 2f)))
            using (var iPen = new Pen(Color.FromArgb(busy ? 85 : 145, 255, 250, 232), 1f))
            {
                g.DrawPath(iPen, ip);
            }
            using var pen = new Pen(isStopGame && !busy ? Color.FromArgb(220, 255, 190, 195) : Color.FromArgb(busy ? 150 : 235, 255, 245, 212), playHov ? 1.8f : 1.3f);
            g.DrawPath(pen, path);
        }

        string label = busy
            ? (!string.IsNullOrWhiteSpace(State.BusyLabel) ? State.BusyLabel : "Working...")
            : (isStopGame ? "■  STOP" : (isMissingBundles ? "✦  BUNDLES  ✦" : "✦  P L A Y  ✦"));
        _reusableBrush.Color = (!busy && isStopGame) ? AtelierPalette.Parchment : AtelierPalette.InkDark;
        g.DrawString(label, (busy || isMissingBundles) ? _playFontBundles : _playFont, _reusableBrush, pRect, _sfCenter);
    }

    private void DrawGlassCircleButton(Graphics g, RectangleF rc, bool hovered, AtelierButtonIcon icon, float rotateDeg)
    {
        _reusableBrush.Color = hovered ? AtelierPalette.PillHoverBg : AtelierPalette.PillBg;
        g.FillEllipse(_reusableBrush, rc);
        using (var pen = new Pen(hovered ? AtelierPalette.GoldLight : AtelierPalette.GoldBorder, hovered ? 1.5f : 1.1f))
        {
            g.DrawEllipse(pen, rc);
        }

        float iconSize = S(18);
        var state = g.Save();
        if (Math.Abs(rotateDeg) > 0.1f)
        {
            g.TranslateTransform(rc.X + rc.Width / 2f, rc.Y + rc.Height / 2f);
            g.RotateTransform(rotateDeg);
            g.TranslateTransform(-(rc.X + rc.Width / 2f), -(rc.Y + rc.Height / 2f));
        }
        AtelierButton.DrawVectorIcon(
            g,
            icon,
            new RectangleF(rc.X + (rc.Width - iconSize) / 2f, rc.Y + (rc.Height - iconSize) / 2f, iconSize, iconSize),
            hovered ? AtelierPalette.GoldLight : AtelierPalette.Parchment);
        g.Restore(state);
    }

    private void DisposeLayerCache()
    {
        _bgBaked?.Dispose(); _bgBaked = null;
        _staticChromeLayer?.Dispose(); _staticChromeLayer = null;
        _flaskGlowSprite?.Dispose(); _flaskGlowSprite = null;
        _logoScaled?.Dispose(); _logoScaled = null;
        _goddessScaled?.Dispose(); _goddessScaled = null;
        _roseScaled?.Dispose(); _roseScaled = null;
        _maleScaled?.Dispose(); _maleScaled = null;
        _femaleScaled?.Dispose(); _femaleScaled = null;
        _duoScaled?.Dispose(); _duoScaled = null;
        _fairiesBackScaled?.Dispose(); _fairiesBackScaled = null;
        _butterfliesScaled?.Dispose(); _butterfliesScaled = null;
        _fairiesFrontScaled?.Dispose(); _fairiesFrontScaled = null;
        _puniScaled?.Dispose(); _puniScaled = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer.Stop();
            _animTimer.Dispose();
            _transitionTimer.Stop();
            _transitionTimer.Dispose();
            _overlaySnap?.Dispose();
            _frozenScene?.Dispose();
            DisposeLayerCache();

            _navFont.Dispose();
            _verFontRegular.Dispose();
            _verFontBold.Dispose();
            _subFont.Dispose();
            _footFont.Dispose();
            _avFont.Dispose();
            _microFont.Dispose();
            _nameFont.Dispose();
            _newFontRegular.Dispose();
            _newFontBold.Dispose();
            _stFontRegular.Dispose();
            _stFontBold.Dispose();
            _srvFont.Dispose();
            _playFont.Dispose();
            _playFontBundles.Dispose();
            _sfCenter.Dispose();
            _sfNear.Dispose();
            _sfNearEllipsis.Dispose();
            _sfFar.Dispose();
            _reusableBrush.Dispose();
            _dimBrush.Dispose();
            _framePen.Dispose();
            _flaskIa.Dispose();
        }
        base.Dispose(disposing);
    }
}
