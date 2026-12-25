using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// ===============================================================
//  M3 Expressive Dynamic Island & Draggable Floating MiniPlayer
//  - Runs on the unified high-refresh Anim pacer (0% CPU when hidden)
//  - Uses a persistent 32-bpp top-down DIB section for zero-copy
//    UpdateLayeredWindow compositing (no per-frame GetHbitmap)
//  - Supports Top-Notch Dynamic Island <-> Draggable Floating MiniPlayer
// ===============================================================
sealed partial class DynamicIslandForm : Form, IUiComponent, IMemoryTrimmable
{
    const int CanvasW = 768;
    const int CanvasH = 304;
    static float IslandScale { get { return Math.Max(0.85f, Math.Min(2.2f, Dimensions.UiScale / Dimensions.BaseUiScale)); } }
    static int PhysW { get { return (int)Math.Round(CanvasW * IslandScale); } }
    static int PhysH { get { return (int)Math.Round(CanvasH * IslandScale); } }
    static Font IslandFont(string family, float ptAt96Dpi, FontStyle style)
    {
        return new Font(family, ptAt96Dpi * (96f / 72f) * Dimensions.BaseUiScale, style, GraphicsUnit.Pixel);
    }
    const float CompactW = 236f;
    const float CompactH = 36f;
    const float MiniCompactW = 268f;
    const float MiniCompactH = 54f;
    const float ExpandedPlayerW = 352f;
    const float LyricsPanelW = 356f;
    const float ExpandedH = 135f;
    const float LyricsExtraH = 28f;
    const float PadY = 12f;

    const int GWL_EXSTYLE = -20;
    const int WS_EX_LAYERED = 0x00080000;
    const int WS_EX_TRANSPARENT = 0x00000020;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const int WS_EX_TOOLWINDOW = 0x00000080;
    const int WS_EX_TOPMOST = 0x00000008;

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    public Action OnPlayPause;
    public Action OnNext;
    public Action OnPrev;
    public Action OnToggleLike;
    public Action OnCycleRepeat;
    public Action OnToggleLyrics;
    public Action<bool> OnToggleMouseLock;
    public Action<int> OnSetVolume;
    public Action OnToggleMute;
    public Action<double> OnSeekFraction;
    public Action<double> OnSeekSeconds;
    public Action OnRestoreApp;
    public Action OnDismiss;
    public Action<float, float> OnFloatingPositionSaved;

    // Live track, lyrics, volume, mode, and state pushed from AppWindow
    public string TrackTitle = "";
    public string TrackArtist = "";
    public Image AlbumArt = null;
    public Color AccentColor = Color.FromArgb(180, 148, 255);
    public bool IsPlaying = false;
    public bool IsLiked = false;
    public int RepeatMode = 0; // 0 = Off, 1 = All, 2 = One
    public bool ShowLyrics = false;
    public bool ShowRomanization = true;
    public int LyricsOffsetMs = 0;
    public bool MouseLocked = false;
    public bool FloatingMiniMode = false;
    public float FloatingXFrac = 0.5f;
    public float FloatingYFrac = 0.04f;
    public int VolumePct = 80;
    public bool Muted = false;
    public double Progress = 0.0;
    public double PositionSec = 0.0;
    public string TimeCur = "0:00";
    public string TimeTot = "0:00";
    public List<LyricLine> LyricsLines = null;
    public bool LyricsSynced = false;
    public string LyricsStatus = "";

    private readonly Func<float, bool> _animSub;
    private bool _animSubscribed = false;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _smoothPos = 0.0;
    private double _smoothPosLastClockSec = 0.0;
    private double _seekHoldFrac = 0.0;
    private DateTime _seekHoldUntilUtc = DateTime.MinValue;
    private double _waveSec = 0.0;
    private int _lastDormantPollTick = 0;

    // Persistent 32-bpp top-down DIB backing surface (zero per-frame GetHbitmap)
    private Bitmap _backBmp;
    private IntPtr _dibDc = IntPtr.Zero;
    private IntPtr _dibHBmp = IntPtr.Zero;
    private IntPtr _dibOldBmp = IntPtr.Zero;
    private IntPtr _dibBits = IntPtr.Zero;
    private int _dibW = 0;
    private int _dibH = 0;
    private bool _resourcesDisposed = false;

    private float _showT = 0f;
    private bool _wantVisible = false;
    private float _expandT = 0f;
    private float _expandVel = 0f;
    private float _lyricsAnimT = 0f;
    private float _lyricsVel = 0f;
    private float _volPopT = 0f;
    private float _volPopVel = 0f;
    private bool _hovered = false;
    private DateTime _hoverEnterUtc = DateTime.MinValue;
    private DateTime _hoverLeaveUtc = DateTime.MinValue;
    private bool _expandedWanted = false;
    private bool _volHovered = false;
    private DateTime _volHoverEnterUtc = DateTime.MinValue;
    private DateTime _volHoverLeaveUtc = DateTime.MinValue;
    private bool _volWanted = false;
    private string _hoverPart = "";
    private bool _draggingSeek = false;
    private double _dragFrac = 0.0;
    private bool _draggingVol = false;
    private double _dragVolFrac = 0.8;
    private bool _draggingWindow = false;
    private bool _winDragMoved = false;
    private Point _winDragStartMouse = Point.Empty;
    private Point _winDragStartLoc = Point.Empty;
    private bool _lastMiniMode = false;
    private DateTime _compactVolFlashUntil = DateTime.MinValue;
    private bool _dirty = true;
    private string _lastStateSig = "";

    // Scrollable right-side Lyrics view state (matches PlayerView LyricsView + LyricsWordAnimation)
    sealed class IslandWordLayoutCache
    {
        public float BoxWidth;
        public Font FontRef;
        public Font RomFontRef;
        public bool ShowRuby;
        public float MainRowH;
        public float RomRowH;
        public float LineH;
        public List<string> RowTexts;
        public List<float> RowWidths;
        public List<List<int>> RowWordIndices;
        public int[] WordRow;
        public float[] WordStartX;
        public float[] WordEndX;
        public float[] WordTextWidth;
        public float[] WordRomWidth;
        public bool[] WordIsLastOnRow;
    }

    private float _lyricScrollY = 0f;
    private float _lyricScrollVel = 0f;
    private float _lyricUserOffset = 0f;
    private DateTime _lyricManualUntil = DateTime.MinValue;
    private float[] _lyricTs = new float[0];
    private float[] _lyricHs = new float[0];
    private float[] _lyricTh = new float[0];
    private float[] _lyricRh = new float[0];
    private float[] _lyricBh = new float[0];
    private float[] _lyricScaleAnim = new float[0];
    private float[] _lyricAlphaAnim = new float[0];
    private float[] _lyricStaggerY = new float[0];
    private float _lyricTotalH = 0f;
    private int _lyricCurIdx = -1;
    private int _lyricVer = 0;
    private int _exitWordLineIdx = -1;
    private double _exitWordStartAdj = 0.0;
    private DateTime _exitWordUntil = DateTime.MinValue;
    private int _gapAnimAfterIdx = -2;
    private float _gapAnimOpen = 0f;
    private bool _hasMultiSinger = false;
    private List<LyricLine> _layoutForLines = null;
    private List<LyricLine> _animForLines = null;
    private int _layoutCount = -1;
    private int _layoutVer = -1;
    private float _layoutWidth = 0f;
    private readonly Dictionary<LyricLine, IslandWordLayoutCache> _islandWordCache = new Dictionary<LyricLine, IslandWordLayoutCache>();
    private Bitmap _lyricLayer = null;
    private int[] _lyricMaskBuf = null;
    private string _lyricLayerSig = "";
    private bool _lyricLayerValid = false;
    private long _lastLyricBuildMs = 0L;
    private readonly List<KeyValuePair<int, RectangleF>> _lyricHits = new List<KeyValuePair<int, RectangleF>>();
    private bool _draggingLyrics = false;
    private int _lyricDragStartY = 0;
    private float _lyricDragStartOff = 0f;
    private bool _lyricDragMoved = false;

    static readonly Font FCompactTitle = IslandFont("Segoe UI", 8.9f, FontStyle.Bold);
    static readonly Font FCompactSub = IslandFont("Segoe UI", 8.0f, FontStyle.Regular);
    static readonly Font FExpTitle = IslandFont("Segoe UI", 12.2f, FontStyle.Bold);
    static readonly Font FExpArtist = IslandFont("Segoe UI", 9.8f, FontStyle.Regular);
    static readonly Font FSmallMeta = IslandFont("Segoe UI", 8.6f, FontStyle.Regular);
    static readonly Font FLyricMain = IslandFont("Segoe UI", 15.0f, FontStyle.Bold);
    static readonly Font FLyricRom = IslandFont("Segoe UI", 10.2f, FontStyle.Bold);
    static readonly Font FLyricBg = IslandFont("Segoe UI", 10.5f, FontStyle.Regular);
    static readonly Font FLyricSub = IslandFont("Segoe UI", 10.0f, FontStyle.Regular);
    static readonly Font FLyricTrans = IslandFont("Segoe UI", 10.0f, FontStyle.Italic);

    // Hit-test rectangles in canvas coordinates
    const double IdleToDropletSeconds = 15.0;
    private float _cookieAngle = 0f;
    private bool _wasMouseLocked = false;
    private bool _islandAwake = false;
    private float _awakeT = 0f, _awakeVel = 0f;
    private bool _dropletWanted = false;
    private float _dropletT = 0f, _dropletVel = 0f;
    private DateTime _lastInteractionUtc = DateTime.UtcNow;
    private DateTime _dropletLeaveUtc = DateTime.MinValue;
    private bool _lastFrameBlank = false;
    private RectangleF _rcDroplet;

    private RectangleF _rcPill;
    private RectangleF _rcArt;
    private RectangleF _rcTitleArea;
    private RectangleF _rcLyricsPanel;
    private RectangleF _rcCompactPlay;
    private RectangleF _rcCompactNext;
    private RectangleF _rcSeek;
    private RectangleF _rcLike;
    private RectangleF _rcPrev;
    private RectangleF _rcPlay;
    private RectangleF _rcNext;
    private RectangleF _rcRepeat;
    private RectangleF _rcLyricsBtn;
    private RectangleF _rcLockBtn;
    private RectangleF _rcVolBtn;
    private RectangleF _rcVolPopup;
    private RectangleF _rcVolSlider;

    public DynamicIslandForm()
    {
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(PhysW, PhysH);

        _animSub = OnAnimTick;
    }

    void EnsureAnimSubscribed()
    {
        if (_resourcesDisposed || _animSubscribed) return;
        _animSubscribed = true;
        Anim.Subscribe(_animSub, Anim.RateTier.Ambient);
        Anim.Wake();
    }

    void StopAnimSubscription()
    {
        if (!_animSubscribed) return;
        _animSubscribed = false;
        Anim.Unsubscribe(_animSub);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
            if (MouseLocked) cp.ExStyle |= WS_EX_TRANSPARENT;
            return cp;
        }
    }

    void DisposeDibSurface()
    {
        if (_backBmp != null)
        {
            try { _backBmp.Dispose(); } catch { }
            _backBmp = null;
        }
        Gfx.DisposeDibSurface(ref _dibDc, ref _dibHBmp, ref _dibOldBmp);
        _dibBits = IntPtr.Zero;
        _dibW = 0;
        _dibH = 0;
    }

    void EnsureBackBmp()
    {
        if (IsDisposed) return;
        int pw = PhysW;
        int ph = PhysH;
        if (_backBmp != null && _dibDc != IntPtr.Zero && _dibW == pw && _dibH == ph) return;

        DisposeDibSurface();
        IntPtr bits;
        if (!Gfx.CreateDibSurface(pw, ph, out _dibDc, out _dibHBmp, out _dibOldBmp, out bits))
        {
            DisposeDibSurface();
            return;
        }
        try
        {
            _dibBits = bits;
            _dibW = pw;
            _dibH = ph;
            _backBmp = new Bitmap(pw, ph, pw * 4, PixelFormat.Format32bppPArgb, _dibBits);
            if (Size.Width != pw || Size.Height != ph)
                Size = new Size(pw, ph);
        }
        catch
        {
            DisposeDibSurface();
        }
    }

    void ReleaseTransientBitmaps()
    {
        DisposeDibSurface();
        if (_lyricLayer != null)
        {
            try { _lyricLayer.Dispose(); } catch { }
            _lyricLayer = null;
        }
        _lyricMaskBuf = null;
        _lyricLayerSig = "";
        _lyricLayerValid = false;
        _lastLyricBuildMs = 0L;
    }

    public void RefreshScale(Form owner)
    {
        if (IsDisposed) return;
        int pw = PhysW;
        int ph = PhysH;
        Size = new Size(pw, ph);
        if (_dibW != pw || _dibH != ph)
            DisposeDibSurface();
        if (_lyricLayer != null)
        {
            try { _lyricLayer.Dispose(); } catch { }
            _lyricLayer = null;
        }
        PositionTopCenter(owner);
        _dirty = true;
        if (Visible && !_lastFrameBlank) RenderFrame();
    }

    public void RequestRedraw()
    {
        _dirty = true;
        if (Visible) EnsureAnimSubscribed();
    }

    public void SyncProgress(double progress)
    {
        if (_draggingSeek) return;
        double clamped = Math.Max(0.0, Math.Min(1.0, progress));
        if (DateTime.UtcNow < _seekHoldUntilUtc)
        {
            if (Math.Abs(clamped - _seekHoldFrac) <= 0.025)
            {
                _seekHoldUntilUtc = DateTime.MinValue;
                Progress = clamped;
            }
            return;
        }
        Progress = clamped;
    }

    double EffectiveProgress()
    {
        if (_draggingSeek) return _dragFrac;
        if (DateTime.UtcNow < _seekHoldUntilUtc) return _seekHoldFrac;
        return Math.Max(0.0, Math.Min(1.0, Progress));
    }

    public void SyncPosition(double position)
    {
        double curEst = SmoothLyricPos();
        if (!IsPlaying || Math.Abs(position - curEst) > 0.35 || position < curEst - 0.15)
            _smoothPos = position;
        else
            _smoothPos = curEst + (position - curEst) * 0.25;
        _smoothPosLastClockSec = _clock.Elapsed.TotalSeconds;
        PositionSec = position;
    }

    public void NotifyLyricsUpdated()
    {
        _islandWordCache.Clear();
        _lyricVer++;
        _layoutForLines = null;
        _dirty = true;
        if (Visible) EnsureAnimSubscribed();
    }

    public void ApplyMouseLockStyle()
    {
        bool lockChanged = MouseLocked != _wasMouseLocked;
        if (lockChanged)
        {
            _wasMouseLocked = MouseLocked;
            _lastInteractionUtc = DateTime.UtcNow;
            if (!MouseLocked && !_islandAwake)
            {
                _islandAwake = true;
                _dropletWanted = false;
                _dropletLeaveUtc = DateTime.MinValue;
            }
            if (Visible) EnsureAnimSubscribed();
        }
        if (MouseLocked)
        {
            _hovered = false;
            _hoverPart = "";
            _expandedWanted = false;
            _volWanted = false;
            _volHovered = false;
            _volPopT = 0f;
            _volPopVel = 0f;
            _draggingSeek = false;
            _draggingVol = false;
            _draggingWindow = false;
            Capture = false;
        }
        _dirty = true;
        if (!IsHandleCreated) return;
        try
        {
            long ex = IntPtr.Size == 8 ? GetWindowLongPtr64(Handle, GWL_EXSTYLE).ToInt64() : GetWindowLong32(Handle, GWL_EXSTYLE);
            long target = MouseLocked ? (ex | WS_EX_TRANSPARENT) : (ex & ~(long)WS_EX_TRANSPARENT);
            if (target != ex)
            {
                if (IntPtr.Size == 8) SetWindowLongPtr64(Handle, GWL_EXSTYLE, new IntPtr(target));
                else SetWindowLong32(Handle, GWL_EXSTYLE, (int)target);
            }
        }
        catch { }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        AppWindow.ApplyCaptureProtectionTo(this);
        ApplyMouseLockStyle();
    }

    public void SetDesiredVisible(bool visible, Form owner)
    {
        if (FloatingMiniMode != _lastMiniMode)
        {
            _lastMiniMode = FloatingMiniMode;
            _expandedWanted = false;
            _hovered = false;
            if (FloatingMiniMode)
            {
                _islandAwake = true;
                _awakeT = 1f;
                _dropletWanted = false;
                _dropletT = 0f;
            }
            PositionTopCenter(owner);
            _dirty = true;
        }
        if (visible == _wantVisible && (visible == Visible))
        {
            ApplyMouseLockStyle();
            return;
        }
        _wantVisible = visible;
        if (visible)
        {
            PositionTopCenter(owner);
            if (!Visible)
            {
                _showT = 0.05f;
                _islandAwake = true;
                _awakeT = 1f;
                _awakeVel = 0f;
                _dropletWanted = false;
                _dropletT = 0f;
                _dropletVel = 0f;
                _dropletLeaveUtc = DateTime.MinValue;
                _lastInteractionUtc = DateTime.UtcNow;
                _lastFrameBlank = false;
                _expandT = 0f;
                _expandVel = 0f;
                _lyricsAnimT = ShowLyrics ? 1f : 0f;
                _lyricsVel = 0f;
                _expandedWanted = false;
                _hovered = false;
                _volWanted = false;
                _volHovered = false;
                _volPopT = 0f;
                _volPopVel = 0f;
                _draggingWindow = false;
                Show();
            }
            ApplyMouseLockStyle();
            _dirty = true;
            EnsureAnimSubscribed();
            RenderFrame();
        }
        else
        {
            _expandedWanted = false;
            _hovered = false;
            _volWanted = false;
            _volHovered = false;
            _dropletWanted = false;
            _draggingSeek = false;
            _draggingVol = false;
            _draggingWindow = false;
            _dirty = true;
            if (Visible) EnsureAnimSubscribed();
        }
    }

    public void RefreshTheme()
    {
        _dirty = true;
        if (Visible && !IsDisposed && (!_lastFrameBlank || _islandAwake))
        {
            EnsureAnimSubscribed();
            RenderFrame();
        }
    }

    Color GetIslandBgColor()
    {
        return Theme.IslandBgColor;
    }

    public void PositionTopCenter(Form owner)
    {
        if (_draggingWindow) return;
        try
        {
            Screen scr = Screen.PrimaryScreen;
            if (owner != null)
            {
                Rectangle bounds = owner.WindowState == FormWindowState.Normal ? owner.Bounds : owner.RestoreBounds;
                if (bounds.Width > 0 && bounds.Height > 0) scr = Screen.FromRectangle(bounds);
                else scr = Screen.FromControl(owner);
            }
            Rectangle wa = scr.WorkingArea;
            int x;
            int y;
            if (FloatingMiniMode)
            {
                int availW = Math.Max(1, wa.Width - PhysW);
                int availH = Math.Max(1, wa.Height - PhysH);
                float fx = Math.Max(0f, Math.Min(1f, FloatingXFrac));
                float fy = Math.Max(0f, Math.Min(1f, FloatingYFrac));
                x = wa.Left + (int)Math.Round(availW * fx);
                y = wa.Top + (int)Math.Round(availH * fy);
            }
            else
            {
                x = wa.Left + (wa.Width - PhysW) / 2;
                y = wa.Top;
            }
            if (Left != x || Top != y) Location = new Point(x, y);
        }
        catch { }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        StopAnimSubscription();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_resourcesDisposed)
        {
            _resourcesDisposed = true;
            StopAnimSubscription();
            ReleaseTransientBitmaps();
        }
        base.Dispose(disposing);
    }

    public void OnThemeChanged()
    {
        AccentColor = Theme.Accent;
        RefreshTheme();
    }

    public void OnScaleChanged()
    {
        if (Visible && !_lastFrameBlank) { _dirty = true; EnsureAnimSubscribed(); }
    }

    public void TrimMemory(bool aggressive)
    {
        if (!Visible || _lastFrameBlank || (aggressive && !_islandAwake))
            ReleaseTransientBitmaps();
    }
}
