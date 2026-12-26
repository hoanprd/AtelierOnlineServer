using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using AOPrivateServer.Launcher.Theme;

namespace AOPrivateServer.Launcher.Controls;

public enum HeroHotspot
{
    None,
    MinButton,
    CloseButton,
    UpdatesLink,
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
    public int ProgressPercent { get; set; }
    public bool ShowProgress { get; set; }
    public bool OverlayDimActive { get; set; }
    public bool AnimationsPaused { get; set; }
}

/// <summary>
/// Full-bleed single double-buffered 2.5D animated canvas for the frameless AOOfflineServer WinForms Launcher.
/// Reconstructs the official Season 2 Title screen in ultra-HD using layered embedded sprites with
/// mouse parallax, breathing zoom, glowing alchemy flask, floating butterflies, rising gold dust motes,
/// a bobbing Blue Puni mascot perched on the Account Pill, champagne-gold Hero PLAY shimmer, and zero flicker!
/// </summary>
public sealed class AtelierHeroCanvas : Control
{
    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    private const int WmNclButtonDown = 0xA1;
    private const int HtCaption = 0x2;

    private struct DustMote
    {
        public float X, Y, SpeedY, Radius, Phase, SwayAmp, MaxAlpha;
        public Color Tint;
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

    private readonly ThemeAssets _assets;
    private readonly System.Windows.Forms.Timer _animTimer;
    private readonly System.Windows.Forms.Timer _transitionTimer;
    private readonly Stopwatch _overlaySw = new();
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

    private float _elapsed;
    private float _targetPx, _targetPy;
    private float _curPx, _curPy;
    private float _gearAngle;
    private float _playHoverT;
    private HeroHotspot _hover = HeroHotspot.None;
    private HeroHotspot _pressed = HeroHotspot.None;
    private Size _cachedSize;

    // Cached pre-scaled layers so each 20ms frame blits in <3ms CPU
    private Bitmap? _bgScaled;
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

    // Logical hit rectangles (updated in LayoutRegions)
    private RectangleF _rcMin, _rcClose, _rcUpdates, _rcLogs, _rcVersion;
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

        InitMotes();

        _animTimer = new System.Windows.Forms.Timer { Interval = 25 }; // ~40 FPS silky smooth, <1% CPU
        _animTimer.Tick += OnAnimTick;
        _animTimer.Start();

        _transitionTimer = new System.Windows.Forms.Timer { Interval = 10 }; // ~60+ FPS pure-bitmap blit transitions
        _transitionTimer.Tick += OnTransitionTick;
    }

    private void InitMotes()
    {
        Color[] tints = [
            Color.FromArgb(255, 240, 190),
            Color.FromArgb(255, 255, 242),
            Color.FromArgb(182, 240, 255),
            Color.FromArgb(255, 214, 152)
        ];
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
                Tint = tints[i % tints.Length]
            };
        }
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        if (IsDisposed || !Visible || _overlayMode != OverlayAnimMode.None) return;
        var form = FindForm();
        if (form is not null && form.WindowState == FormWindowState.Minimized) return;

        float dt = State.AnimationsPaused ? 0.008f : 0.025f;
        _elapsed += dt;

        // Smooth parallax lerp
        _curPx += (_targetPx - _curPx) * 0.09f;
        _curPy += (_targetPy - _curPy) * 0.09f;

        // Smooth gear hover spin
        float targetGear = _hover == HeroHotspot.SettingsButton ? 45f : 0f;
        _gearAngle += (targetGear - _gearAngle) * 0.16f;

        // Smooth play hover glow
        float targetPlay = _hover == HeroHotspot.PlayHeroButton ? 1f : 0f;
        _playHoverT += (targetPlay - _playHoverT) * 0.18f;

        if (!State.AnimationsPaused && !State.OverlayDimActive)
        {
            for (int i = 0; i < _motes.Length; i++)
            {
                _motes[i].Y -= _motes[i].SpeedY * dt;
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

    private void EnsureLayerCache()
    {
        if (_cachedSize == ClientSize && _bgScaled is not null) return;
        if (Width <= 10 || Height <= 10) return;
        DisposeLayerCache();
        _cachedSize = ClientSize;

        // Aspect-fill background with 6% overscan for breathing zoom & parallax
        int overscanW = (int)(Width * 1.06f);
        int overscanH = (int)(Height * 1.06f);
        float bgScale = Math.Max(overscanW / (float)_assets.TitleBg.Width, overscanH / (float)_assets.TitleBg.Height);
        _bgScaled = ThemeAssets.ScaleToPArgb(_assets.TitleBg, (int)(_assets.TitleBg.Width * bgScale), (int)(_assets.TitleBg.Height * bgScale));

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

        // Top-right controls: Version · Updates · Logs · ─ · ×
        _rcClose = new RectangleF(Width - S(42), topY, S(30), S(28));
        _rcMin = new RectangleF(_rcClose.Left - S(34), topY, S(30), S(28));
        _rcLogs = new RectangleF(_rcMin.Left - S(58), topY, S(48), S(28));
        _rcUpdates = new RectangleF(_rcLogs.Left - S(76), topY, S(68), S(28));
        _rcVersion = new RectangleF(_rcUpdates.Left - S(82), topY, S(74), S(28));

        // Bottom dock (inspired directly by A25 Atelier Launcher)
        _dividerY = Height - S(112);
        int dockCenterY = Height - S(62);

        // Bottom-left Account Pill + "+ New" + Status strip
        int pillH = S(52);
        int pillW = S(268);
        _rcAccountPill = new RectangleF(padX, dockCenterY - pillH / 2f, pillW, pillH);
        _rcNewAcc = new RectangleF(_rcAccountPill.Right + S(16), dockCenterY - S(14), S(68), S(28));
        _rcStatus = new RectangleF(padX, Height - S(27), S(460), S(20));

        // Bottom-right Action Dock (A2: Menu + Settings + Server + Hero PLAY)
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
        EnsureLayerCache();
        LayoutRegions();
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
        if (!IsDisposed && !_animTimer.Enabled)
            _animTimer.Start();
        Invalidate();
    }

    public string GetLastAnimPerfSummary() =>
        _animPerfHistory.Count == 0
            ? "No overlay transitions recorded."
            : string.Join(Environment.NewLine, _animPerfHistory);

    private void StartTransition(OverlayAnimMode mode, string label, Bitmap snap, Rectangle rect, float durationMs, Action? onComplete)
    {
        // Cancel any previous in-flight transition cleanly without invoking stale callbacks
        _transitionTimer.Stop();
        _onTransitionDone = null;
        _overlaySnap?.Dispose();

        EnsureLayerCache();
        LayoutRegions();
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
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            PaintHeroScene(g);
        }
        _frozenScene = bmp;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Width > 0 && Height > 0)
        {
            _targetPx = Math.Clamp((e.X / (float)Width - 0.5f) * 2f, -1f, 1f);
            _targetPy = Math.Clamp((e.Y / (float)Height - 0.5f) * 2f, -1f, 1f);
        }

        var next = State.OverlayDimActive ? HeroHotspot.None : HitTest(e.Location);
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

        if (State.OverlayDimActive)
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

        // Drag frameless window by clicking empty background/title bar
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
        if (_rcClose.Contains(pt)) return HeroHotspot.CloseButton;
        if (_rcMin.Contains(pt)) return HeroHotspot.MinButton;
        if (_rcLogs.Contains(pt)) return HeroHotspot.LogsLink;
        if (_rcUpdates.Contains(pt)) return HeroHotspot.UpdatesLink;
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
        EnsureLayerCache();
        LayoutRegions();
        if (_bgScaled is null) return;

        var g = e.Graphics;

        // Fast-path: pure bitmap blit during Drawer/Popover transitions and static open state!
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
                using var dim = new SolidBrush(Color.FromArgb(dimAlpha, 8, 10, 18));
                g.FillRectangle(dim, ClientRectangle);
            }

            if (_overlaySnap is not null)
            {
                if (_overlayMode is OverlayAnimMode.DrawerOpening or OverlayAnimMode.DrawerClosing)
                {
                    int x = _overlayMode == OverlayAnimMode.DrawerOpening
                        ? Width - (int)Math.Round(_overlayTargetRect.Width * ease)
                        : _overlayTargetRect.Left + (int)Math.Round(_overlayTargetRect.Width * ease);

                    // Soft edge shadow along the sliding drawer's left edge
                    int shW = S(18);
                    if (x > 0 && x < Width)
                    {
                        var shRect = new Rectangle(x - shW, 0, shW, Height);
                        using var shBr = new LinearGradientBrush(shRect, Color.FromArgb(0, 0, 0, 0), Color.FromArgb(135, 0, 0, 0), LinearGradientMode.Horizontal);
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
                    var cm = new ColorMatrix { Matrix33 = Math.Clamp(alpha, 0f, 1f) };
                    using var ia = new ImageAttributes();
                    ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                    g.DrawImage(_overlaySnap, dst, 0, 0, _overlaySnap.Width, _overlaySnap.Height, GraphicsUnit.Pixel, ia);
                }
            }

            using (var framePen = new Pen(Color.FromArgb(90, 216, 168, 90), 1.2f))
            {
                g.DrawRectangle(framePen, 0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            }

            if (_overlayMode is OverlayAnimMode.DrawerOpening or OverlayAnimMode.DrawerClosing or OverlayAnimMode.PopoverOpening or OverlayAnimMode.PopoverClosing)
            {
                double elapsedMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                _lastAnimPaintMs.Add(elapsedMs);
            }
            return;
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        PaintHeroScene(g);

        // 15. Optional dim overlay when Drawer or Account Popover is open (fallback)
        if (State.OverlayDimActive)
        {
            using var dim = new SolidBrush(Color.FromArgb(115, 8, 10, 18));
            g.FillRectangle(dim, ClientRectangle);
        }

        // Subtle outer champagne-gold frame border for crisp frameless window definition
        using (var framePen = new Pen(Color.FromArgb(90, 216, 168, 90), 1.2f))
        {
            g.DrawRectangle(framePen, 0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        }
    }

    private void PaintHeroScene(Graphics g)
    {
        if (_bgScaled is null) return;

        // 1. Background with gentle breathing zoom & slight parallax
        float breath = 1f + 0.011f * (float)Math.Sin(_elapsed * 0.35f);
        float drawBgW = _bgScaled.Width * breath;
        float drawBgH = _bgScaled.Height * breath;
        float bgX = (Width - drawBgW) / 2f - _curPx * 5f;
        float bgY = (Height - drawBgH) / 2f - _curPy * 3f;
        g.DrawImage(_bgScaled, bgX, bgY, drawBgW, drawBgH);

        // Soft warm daylight tint so right-side characters blend naturally
        using (var warmWash = new LinearGradientBrush(ClientRectangle, Color.FromArgb(24, 25, 18, 42), Color.FromArgb(14, 18, 22, 38), LinearGradientMode.Horizontal))
        {
            g.FillRectangle(warmWash, ClientRectangle);
        }

        // 2. Back fairy feathers & ambient drifting petals (kept behind protagonists' faces!)
        DrawCenteredLayer(g, _fairiesBackScaled, Width * 0.72f, Height * 0.44f, 0.25f, 4f, 0.65f, 0f);
        DrawCenteredLayer(g, _fairiesFrontScaled, Width * 0.60f, Height * 0.54f, 0.30f, 4.8f, 0.60f, 3.1f);

        // 3. Ethereal back heroines (Goddess left-back, Rose right-back)
        DrawCenteredLayer(g, _goddessScaled, Width * 0.56f, Height * 0.305f, 0.36f, 3.6f, 0.85f, 0.7f);
        DrawCenteredLayer(g, _roseScaled, Width * 0.875f, Height * 0.295f, 0.40f, 4.2f, 0.78f, 1.9f);

        // 4. Mid protagonists — clearly separated like S2_Title_Screen.png so ALL 5 faces shine unobstructed!
        float maleBob = (float)Math.Sin(_elapsed * 0.95f + 0.4f) * 3.5f;
        float maleCx = Width * 0.625f - _curPx * 8.0f;
        float maleCy = Height * 0.455f - _curPy * 4.8f + maleBob;
        DrawCenteredBitmap(g, _maleScaled, maleCx, maleCy);

        float femaleBob = (float)Math.Sin(_elapsed * 1.05f + 1.4f) * 3.2f;
        float femaleCx = Width * 0.788f - _curPx * 9.0f;
        float femaleCy = Height * 0.545f - _curPy * 5.0f + femaleBob;
        DrawCenteredBitmap(g, _femaleScaled, femaleCx, femaleCy);

        // Pulsing aqua-gold glow directly over the alchemy flask held between both protagonists
        float pulse = 0.55f + 0.45f * (float)Math.Sin(_elapsed * 2.1f);
        DrawSoftGlow(g, Width * 0.688f - _curPx * 8.5f, Height * 0.515f - _curPy * 5f + maleBob, Height * 0.135f,
            Color.FromArgb((int)(88 + 52 * pulse), 130, 232, 255));

        // 5. Floating butterflies between characters
        DrawCenteredLayer(g, _butterfliesScaled, Width * 0.72f, Height * 0.22f, 0.92f, 6.5f, 1.45f, 0.2f);

        // 6. Foreground Nelke & Sorel duo (matching S2_Title_Screen bottom-right placement)
        DrawCenteredLayer(g, _duoScaled, Width * 0.695f, Height * 0.755f, 0.86f, 4.0f, 0.90f, 2.5f);

        // 7. Rising alchemy gold/aqua dust motes
        DrawMotes(g);

        // 9. Atmospheric Top & Bottom Scrims (high contrast for UI, characters stay radiant!)
        using (var topScrim = new LinearGradientBrush(new RectangleF(0, 0, Width, S(86)), Color.FromArgb(148, 12, 16, 28), Color.FromArgb(0, 12, 16, 28), LinearGradientMode.Vertical))
        {
            g.FillRectangle(topScrim, 0, 0, Width, S(86));
        }
        int botH = S(205);
        using (var botScrim = new LinearGradientBrush(new RectangleF(0, Height - botH, Width, botH), Color.FromArgb(0, 14, 18, 30), Color.FromArgb(236, 12, 16, 28), LinearGradientMode.Vertical))
        {
            g.FillRectangle(botScrim, 0, Height - botH, Width, botH);
        }

        // Subtle left-side warm glow to cradle the official HD Logo
        DrawSoftGlow(g, Width * 0.23f, Height * 0.26f, Width * 0.28f, Color.FromArgb(62, 255, 248, 224));

        // 10. Official HD Atelier Online Season 2 Logo (top-left)
        if (_logoScaled is not null)
        {
            float logoX = S(34) - _curPx * 2.5f;
            float logoY = S(42) - _curPy * 1.5f;
            g.DrawImage(_logoScaled, logoX, logoY, _logoScaled.Width, _logoScaled.Height);
        }

        // Subtle frosted capsule subtitle tag beneath logo for crisp readability
        using (var subFont = new Font(AtelierPalette.UiFamily, 8.6f, FontStyle.Bold))
        using (var subBr = new SolidBrush(AtelierPalette.GoldLight))
        using (var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            var tag = State.IsReleaseMode ? "OFFLINE EDITION  •  ZERO ROOT" : "OFFLINE EDITION  •  DEV WORKSPACE";
            var sz = g.MeasureString(tag, subFont);
            var tagRect = new RectangleF(S(46), S(42) + (_logoScaled?.Height ?? S(190)) + S(4), sz.Width + S(24), S(24));
            using var tp = AtelierPalette.CreateRoundedRect(tagRect, tagRect.Height / 2f);
            using var tBg = new SolidBrush(Color.FromArgb(182, 18, 22, 36));
            using var tPen = new Pen(AtelierPalette.GoldBorder, 1f);
            g.FillPath(tBg, tp);
            g.DrawPath(tPen, tp);
            g.DrawString(tag, subFont, subBr, tagRect, sfC);
        }

        // 11. Top-Right minimal floating nav (Version · Updates · Logs · ─ · ×)
        DrawTopBar(g);

        // 12. A25 Champagne-Gold Hairline Divider (──── ◇ ────) + slim progress bar
        DrawDivider(g);

        // 13. Bottom-Left Account Pill + Blue Puni Mascot (M1) + "+ New" + single Status strip
        DrawAccountArea(g);

        // 14. Bottom-Right Dock (A2: ☰ · ⚙ · Server · Hero PLAY)
        DrawActionDock(g);

        // Bottom-right subtle credit line
        using (var footFont = new Font(AtelierPalette.UiFamily, 7.8f, FontStyle.Regular))
        using (var footBr = new SolidBrush(Color.FromArgb(150, 190, 200, 218)))
        using (var sfR = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
        {
            g.DrawString("AO Offline v3.15.3  •  Assets © KOEI TECMO / NHN", footFont, footBr, new RectangleF(Width - S(360), Height - S(27), S(330), S(20)), sfR);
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
        g.DrawImage(bmp, cx - bmp.Width / 2f, cy - bmp.Height / 2f, bmp.Width, bmp.Height);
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
            using var br = new SolidBrush(Color.FromArgb(alpha, m.Tint.R, m.Tint.G, m.Tint.B));
            g.FillEllipse(br, sx - m.Radius, sy - m.Radius, m.Radius * 2f, m.Radius * 2f);
        }
    }

    private void DrawTopBar(Graphics g)
    {
        using var navFont = new Font(AtelierPalette.UiFamily, 9.1f, FontStyle.Regular);
        using var verFont = new Font(AtelierPalette.UiFamily, 8.6f, State.HasNewUpdate ? FontStyle.Bold : FontStyle.Regular);
        using var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        // Version pill-less text (glows amber if newer version detected)
        var verCol = State.HasNewUpdate
            ? AtelierPalette.GoldLight
            : (_hover == HeroHotspot.VersionTag ? AtelierPalette.Parchment : Color.FromArgb(200, 222, 228, 240));
        using (var vb = new SolidBrush(verCol))
        {
            g.DrawString(State.HasNewUpdate ? $"● {State.VersionText}" : State.VersionText, verFont, vb, _rcVersion, sfC);
        }

        DrawTopLink(g, _rcUpdates, "Updates", HeroHotspot.UpdatesLink, navFont, sfC);
        DrawTopLink(g, _rcLogs, "Logs", HeroHotspot.LogsLink, navFont, sfC);

        // Minimize (─)
        if (_hover == HeroHotspot.MinButton)
        {
            using var hb = new SolidBrush(Color.FromArgb(65, 255, 255, 255));
            using var hp = AtelierPalette.CreateRoundedRect(_rcMin, 6f);
            g.FillPath(hb, hp);
        }
        using (var mp = new Pen(_hover == HeroHotspot.MinButton ? Color.White : Color.FromArgb(210, 240, 240, 245), 1.6f))
        {
            g.DrawLine(mp, _rcMin.X + S(9), _rcMin.Y + _rcMin.Height * 0.56f, _rcMin.Right - S(9), _rcMin.Y + _rcMin.Height * 0.56f);
        }

        // Close (×)
        if (_hover == HeroHotspot.CloseButton)
        {
            using var hb = new SolidBrush(Color.FromArgb(190, 200, 56, 62));
            using var hp = AtelierPalette.CreateRoundedRect(_rcClose, 6f);
            g.FillPath(hb, hp);
        }
        using (var xp = new Pen(_hover == HeroHotspot.CloseButton ? Color.White : Color.FromArgb(215, 240, 240, 245), 1.6f))
        {
            float pad = S(9);
            g.DrawLine(xp, _rcClose.X + pad, _rcClose.Y + pad - S(1), _rcClose.Right - pad, _rcClose.Bottom - pad + S(1));
            g.DrawLine(xp, _rcClose.Right - pad, _rcClose.Y + pad - S(1), _rcClose.X + pad, _rcClose.Bottom - pad + S(1));
        }
    }

    private void DrawTopLink(Graphics g, RectangleF rc, string label, HeroHotspot id, Font font, StringFormat sf)
    {
        bool hov = _hover == id;
        var col = hov ? AtelierPalette.GoldLight : Color.FromArgb(218, 240, 240, 246);
        using var br = new SolidBrush(col);
        g.DrawString(label, font, br, rc, sf);
        if (hov)
        {
            using var pen = new Pen(AtelierPalette.GoldBright, 1f);
            g.DrawLine(pen, rc.X + S(6), rc.Bottom - S(4), rc.Right - S(6), rc.Bottom - S(4));
        }
    }

    private void DrawDivider(Graphics g)
    {
        float left = S(30);
        float right = Width - S(30);
        float midX = Width / 2f;
        float d = S(5);

        using (var linePenL = new LinearGradientBrush(new PointF(left, _dividerY), new PointF(midX, _dividerY), Color.FromArgb(10, 234, 199, 123), Color.FromArgb(190, 234, 199, 123)))
        using (var penL = new Pen(linePenL, 1.1f))
        {
            g.DrawLine(penL, left, _dividerY, midX - d * 1.6f, _dividerY);
        }
        using (var linePenR = new LinearGradientBrush(new PointF(midX, _dividerY), new PointF(right, _dividerY), Color.FromArgb(190, 234, 199, 123), Color.FromArgb(10, 234, 199, 123)))
        using (var penR = new Pen(linePenR, 1.1f))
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

        // Slim animated champagne-gold progress bar riding directly over divider during imports/updates
        if (State.ShowProgress)
        {
            float barH = S(3);
            float trackW = right - left;
            float fillW = trackW * (Math.Clamp(State.ProgressPercent, 0, 100) / 100f);
            using var trackBr = new SolidBrush(Color.FromArgb(70, 255, 255, 255));
            g.FillRectangle(trackBr, left, _dividerY - barH / 2f, trackW, barH);
            if (fillW > 2f)
            {
                using var fillBr = new LinearGradientBrush(new RectangleF(left, _dividerY - barH, fillW, barH * 2), AtelierPalette.GoldDark, AtelierPalette.GoldLight, LinearGradientMode.Horizontal);
                g.FillRectangle(fillBr, left, _dividerY - barH / 2f, fillW, barH);
            }
        }
    }

    private void DrawAccountArea(Graphics g)
    {
        // Account Pill frosted dark-glass frame
        bool hovPill = _hover == HeroHotspot.AccountPill;
        using (var path = AtelierPalette.CreateRoundedRect(_rcAccountPill, S(12)))
        {
            using var bgBr = new SolidBrush(hovPill ? AtelierPalette.PillHoverBg : AtelierPalette.PillBg);
            g.FillPath(bgBr, path);
            using var bPen = new Pen(hovPill ? AtelierPalette.GoldBright : AtelierPalette.GoldBorder, hovPill ? 1.4f : 1.0f);
            g.DrawPath(bPen, path);
        }

        // Circular monogram avatar
        float avSize = S(36);
        var avRect = new RectangleF(_rcAccountPill.X + S(10), _rcAccountPill.Y + (_rcAccountPill.Height - avSize) / 2f, avSize, avSize);
        using (var avBr = new LinearGradientBrush(avRect, Color.FromArgb(235, 224, 236, 252), Color.FromArgb(235, 178, 200, 230), LinearGradientMode.Vertical))
        {
            g.FillEllipse(avBr, avRect);
        }
        using (var avPen = new Pen(Color.FromArgb(180, 234, 199, 123), 1.2f))
        {
            g.DrawEllipse(avPen, avRect);
        }
        using (var avFont = new Font(AtelierPalette.SerifFamily, 12.5f, FontStyle.Bold))
        using (var avFg = new SolidBrush(Color.FromArgb(30, 38, 56)))
        using (var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.DrawString(State.AccountInitial, avFont, avFg, avRect, sfC);
        }

        // "PLAYING AS" micro-label + bold underlined name + chevron
        float tx = avRect.Right + S(11);
        float tw = _rcAccountPill.Right - tx - S(26);
        using (var microFont = new Font(AtelierPalette.UiFamily, 7.1f, FontStyle.Bold))
        using (var microBr = new SolidBrush(Color.FromArgb(175, 210, 216, 232)))
        {
            g.DrawString("PLAYING AS", microFont, microBr, tx, _rcAccountPill.Y + S(9));
        }
        using (var nameFont = new Font(AtelierPalette.UiFamily, 10.2f, FontStyle.Bold | FontStyle.Underline))
        using (var nameBr = new SolidBrush(AtelierPalette.Parchment))
        using (var sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            g.DrawString(State.AccountLabel, nameFont, nameBr, new RectangleF(tx, _rcAccountPill.Y + S(21), tw, S(22)), sfL);
        }
        // Small dropdown triangle chevron
        float chevX = _rcAccountPill.Right - S(18);
        float chevY = _rcAccountPill.Y + _rcAccountPill.Height / 2f;
        using (var chBr = new SolidBrush(hovPill ? AtelierPalette.GoldLight : AtelierPalette.Mist))
        {
            g.FillPolygon(chBr, [new PointF(chevX - S(4), chevY - S(2)), new PointF(chevX + S(4), chevY - S(2)), new PointF(chevX, chevY + S(3))]);
        }

        // Cute Blue Puni Mascot (M1) perched gently on top-right edge of Account Pill!
        if (_puniScaled is not null)
        {
            float bob = (float)Math.Abs(Math.Sin(_elapsed * 2.15f)) * -S(5);
            float px = _rcAccountPill.Right - _puniScaled.Width - S(26);
            float py = _rcAccountPill.Top - _puniScaled.Height + S(12) + bob;
            // Tiny contact shadow on top rim of Account Pill
            using var shBr = new SolidBrush(Color.FromArgb((int)(85 + bob * 4), 0, 0, 0));
            g.FillEllipse(shBr, px + S(6), _rcAccountPill.Top - S(2), _puniScaled.Width - S(12), S(6));
            g.DrawImage(_puniScaled, px, py, _puniScaled.Width, _puniScaled.Height);
        }

        // "+ New" underlined action right beside pill (matching A25!)
        bool hovNew = _hover == HeroHotspot.NewAccountLink;
        using (var newFont = new Font(AtelierPalette.UiFamily, 9.2f, hovNew ? FontStyle.Bold | FontStyle.Underline : FontStyle.Underline))
        using (var newBr = new SolidBrush(hovNew ? AtelierPalette.GoldLight : AtelierPalette.Parchment))
        using (var sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
        {
            g.DrawString("+ New", newFont, newBr, _rcNewAcc, sfL);
        }

        // Single clean bottom-left status strip
        float dotD = S(7);
        float dotY = _rcStatus.Y + (_rcStatus.Height - dotD) / 2f;
        using (var dotBr = new SolidBrush(State.StatusDotColor))
        {
            g.FillEllipse(dotBr, _rcStatus.X, dotY, dotD, dotD);
        }
        using (var stFont = new Font(AtelierPalette.UiFamily, 8.2f, _hover == HeroHotspot.StatusStrip ? FontStyle.Bold : FontStyle.Regular))
        using (var stBr = new SolidBrush(_hover == HeroHotspot.StatusStrip ? AtelierPalette.GoldLight : Color.FromArgb(215, 224, 232, 245)))
        using (var sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            g.DrawString(State.StatusText, stFont, stBr, new RectangleF(_rcStatus.X + S(13), _rcStatus.Y, _rcStatus.Width - S(13), _rcStatus.Height), sfL);
        }
    }

    private void DrawActionDock(Graphics g)
    {
        // 1. Circular Hamburger Menu Button (☰)
        DrawGlassCircleButton(g, _rcMenuBtn, _hover == HeroHotspot.MenuButton, AtelierButtonIcon.Menu, 0f);

        // 2. Circular Settings Gear Button (⚙) with smooth hover spin
        DrawGlassCircleButton(g, _rcSettingsBtn, _hover == HeroHotspot.SettingsButton, AtelierButtonIcon.Settings, _gearAngle);

        // 3. Separate Server Toggle Pill (A2: Start/Stop Server cleanly)
        bool srvHov = _hover == HeroHotspot.ServerButton;
        bool srvPress = _pressed == HeroHotspot.ServerButton;
        var srvRect = srvPress ? new RectangleF(_rcServerBtn.X, _rcServerBtn.Y + 1.5f, _rcServerBtn.Width, _rcServerBtn.Height) : _rcServerBtn;
        using (var path = AtelierPalette.CreateRoundedRect(srvRect, srvRect.Height / 2f))
        {
            var top = State.ServerRunning ? AtelierPalette.CrimsonTop : AtelierPalette.EmeraldTop;
            var bot = State.ServerRunning ? AtelierPalette.CrimsonBot : AtelierPalette.EmeraldBot;
            if (srvHov)
            {
                top = Color.FromArgb(top.A, Math.Min(255, top.R + 22), Math.Min(255, top.G + 22), Math.Min(255, top.B + 22));
            }
            using var br = new LinearGradientBrush(srvRect, top, bot, LinearGradientMode.Vertical);
            g.FillPath(br, path);
            using var pen = new Pen(srvHov ? AtelierPalette.GoldLight : (State.ServerRunning ? Color.FromArgb(165, 250, 145, 155) : Color.FromArgb(155, 118, 224, 178)), srvHov ? 1.5f : 1.1f);
            g.DrawPath(pen, path);
        }
        float sIcon = S(13);
        var sIconRect = new RectangleF(srvRect.X + S(16), srvRect.Y + (srvRect.Height - sIcon) / 2f, sIcon, sIcon);
        AtelierButton.DrawVectorIcon(g, State.ServerRunning ? AtelierButtonIcon.Stop : AtelierButtonIcon.Play, sIconRect, AtelierPalette.Parchment);
        using (var srvFont = new Font(AtelierPalette.UiFamily, 9.2f, FontStyle.Bold))
        using (var srvBr = new SolidBrush(AtelierPalette.Parchment))
        using (var sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
        {
            g.DrawString(State.ServerRunning ? "Stop Srv" : "Server", srvFont, srvBr, new RectangleF(sIconRect.Right + S(6), srvRect.Y, srvRect.Right - sIconRect.Right - S(12), srvRect.Height), sfL);
        }

        // 4. Hero Champagne-Gold PLAY Button (A2: Launch Game / Import Bundles / Stop Game)
        bool playHov = _hover == HeroHotspot.PlayHeroButton;
        bool playPress = _pressed == HeroHotspot.PlayHeroButton;
        bool isMissingBundles = State.IsReleaseMode && !State.BundlesReady;
        bool isStopGame = State.GameRunning;

        var pRect = playPress ? new RectangleF(_rcPlayBtn.X, _rcPlayBtn.Y + 1.5f, _rcPlayBtn.Width, _rcPlayBtn.Height) : _rcPlayBtn;
        float lift = _playHoverT * 1.8f;
        pRect = new RectangleF(pRect.X - lift, pRect.Y - lift * 0.6f, pRect.Width + lift * 2f, pRect.Height + lift * 1.2f);

        // Outer golden glow
        if (_playHoverT > 0.02f || (!isStopGame && !isMissingBundles))
        {
            var glowColor = isStopGame ? Color.FromArgb((int)(45 + 65 * _playHoverT), 235, 92, 102) : Color.FromArgb((int)(45 + 85 * _playHoverT), 244, 210, 128);
            var glowRect = RectangleF.Inflate(pRect, S(6), S(5));
            using var gPath = AtelierPalette.CreateRoundedRect(glowRect, glowRect.Height / 2f);
            using var gBr = new SolidBrush(glowColor);
            g.FillPath(gBr, gPath);
        }

        using (var path = AtelierPalette.CreateRoundedRect(pRect, pRect.Height / 2f))
        {
            Color cTop = isStopGame ? Color.FromArgb(245, 198, 68, 74) : AtelierPalette.GoldLight;
            Color cBot = isStopGame ? Color.FromArgb(250, 134, 34, 42) : AtelierPalette.GoldDark;
            using (var br = new LinearGradientBrush(pRect, cTop, cBot, LinearGradientMode.Vertical))
            {
                g.FillPath(br, path);
            }

            // Diagonal shimmering light sweep across Gold PLAY button
            if (!isStopGame && !State.AnimationsPaused)
            {
                float cycle = _elapsed % 4.6f;
                if (cycle < 1.35f)
                {
                    float t = cycle / 1.35f;
                    float sheenX = pRect.X - pRect.Width * 0.35f + (pRect.Width * 1.7f) * t;
                    var oldClip = g.Clip;
                    g.SetClip(path, CombineMode.Intersect);
                    PointF[] band = [
                        new(sheenX, pRect.Top),
                        new(sheenX + S(40), pRect.Top),
                        new(sheenX + S(12), pRect.Bottom),
                        new(sheenX - S(28), pRect.Bottom)
                    ];
                    using (var sheenBr = new LinearGradientBrush(new PointF(sheenX - S(28), pRect.Top), new PointF(sheenX + S(40), pRect.Top), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(95, 255, 255, 255)))
                    {
                        g.FillPolygon(sheenBr, band);
                    }
                    g.Clip = oldClip;
                }
            }

            // Crisp inner highlight & border
            var inner = RectangleF.Inflate(pRect, -1.6f, -1.6f);
            using (var ip = AtelierPalette.CreateRoundedRect(inner, Math.Max(4f, inner.Height / 2f)))
            using (var iPen = new Pen(Color.FromArgb(145, 255, 250, 232), 1f))
            {
                g.DrawPath(iPen, ip);
            }
            using var pen = new Pen(isStopGame ? Color.FromArgb(220, 255, 190, 195) : Color.FromArgb(235, 255, 245, 212), playHov ? 1.8f : 1.3f);
            g.DrawPath(pen, path);
        }

        string label = isStopGame ? "■  STOP" : (isMissingBundles ? "✦  BUNDLES  ✦" : "✦  P L A Y  ✦");
        float fontSize = isMissingBundles ? 12.2f : 15f;
        using (var pf = new Font(AtelierPalette.SerifFamily, fontSize, FontStyle.Bold))
        using (var pBr = new SolidBrush(isStopGame ? AtelierPalette.Parchment : AtelierPalette.InkDark))
        using (var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.DrawString(label, pf, pBr, pRect, sfC);
        }
    }

    private void DrawGlassCircleButton(Graphics g, RectangleF rc, bool hovered, AtelierButtonIcon icon, float rotateDeg)
    {
        using (var bg = new SolidBrush(hovered ? AtelierPalette.PillHoverBg : AtelierPalette.PillBg))
        {
            g.FillEllipse(bg, rc);
        }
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
        _bgScaled?.Dispose(); _bgScaled = null;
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
        }
        base.Dispose(disposing);
    }
}
