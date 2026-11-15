using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// ===============================================================
//  iPhone-style Dynamic Island overlay shown when Metrolist is minimized
//  - Compact capsule <-> spring-expanded control card with uniform buttons
//  - Pressing Lyrics expands horizontally to the right opening a scrollable
//    Metrolist Lyrics view matching PlayerView (click lines to seek)
//  - Pressing Lock activates OS-level WS_EX_TRANSPARENT click/hover-through
// ===============================================================
sealed class DynamicIslandForm : Form
{
    const int CanvasW = 660;
    const int CanvasH = 264;
    const float CompactW = 228f;
    const float CompactH = 34f;
    const float ExpandedPlayerW = 324f;
    const float LyricsPanelW = 276f;
    const float ExpandedH = 124f;
    const float PadY = 8f;

    const int GWL_EXSTYLE = -20;
    const int WS_EX_LAYERED = 0x00080000;
    const int WS_EX_TRANSPARENT = 0x00000020;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const int WS_EX_TOOLWINDOW = 0x00000080;
    const int WS_EX_TOPMOST = 0x00000008;

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int x, y; public POINT(int px, int py) { x = px; y = py; } }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int cx, cy; public SIZE(int w, int h) { cx = w; cy = h; } }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    static extern IntPtr CreateCompatibleDC(IntPtr hDC);

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
    static extern bool DeleteObject(IntPtr hObject);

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

    // Live track, lyrics, volume, and state pushed from MainForm
    public string TrackTitle = "";
    public string TrackArtist = "";
    public Image AlbumArt = null;
    public Color AccentColor = Color.FromArgb(180, 148, 255);
    public bool IsPlaying = false;
    public bool IsLiked = false;
    public int RepeatMode = 0; // 0 = Off, 1 = All, 2 = One
    public bool ShowLyrics = false;
    public bool MouseLocked = false;
    public int VolumePct = 80;
    public bool Muted = false;
    public double Progress = 0.0;
    public double PositionSec = 0.0;
    public string TimeCur = "0:00";
    public string TimeTot = "0:00";
    public List<LyricLine> LyricsLines = null;
    public bool LyricsSynced = false;
    public string LyricsStatus = "";

    private readonly System.Windows.Forms.Timer _animTimer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastTickSec = 0.0;
    private readonly Bitmap _backBmp;
    private readonly float[] _bars = new float[] { 0.25f, 0.55f, 0.85f, 0.45f, 0.65f };
    private readonly float[] _barTargets = new float[5];
    private double _waveClock = 0.0;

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
    private bool _dirty = true;
    private string _lastStateSig = "";

    // Scrollable right-side Lyrics view state (matches PlayerView behavior)
    private float _lyricScrollY = 0f;
    private float _lyricUserOffset = 0f;
    private DateTime _lyricManualUntil = DateTime.MinValue;
    private float[] _lyricTs = new float[0];
    private float[] _lyricHs = new float[0];
    private float[] _lyricTh = new float[0];
    private float[] _lyricRh = new float[0];
    private float _lyricTotalH = 0f;
    private int _lyricCurIdx = -1;
    private List<LyricLine> _layoutForLines = null;
    private int _layoutCount = -1;
    private int _layoutForCurIdx = -2;
    private float _layoutWidth = 0f;
    private readonly List<KeyValuePair<int, RectangleF>> _lyricHits = new List<KeyValuePair<int, RectangleF>>();
    private bool _draggingLyrics = false;
    private int _lyricDragStartY = 0;
    private float _lyricDragStartOff = 0f;
    private bool _lyricDragMoved = false;

    // Fonts (cached cleanly, never allocated per-frame)
    static readonly Font FCompactTitle = new Font("Segoe UI", 8.8f, FontStyle.Bold);
    static readonly Font FExpTitle = new Font("Segoe UI", 9.8f, FontStyle.Bold);
    static readonly Font FExpArtist = new Font("Segoe UI", 8.2f, FontStyle.Regular);
    static readonly Font FSmallMeta = new Font("Segoe UI", 7.3f, FontStyle.Regular);
    static readonly Font FLyricHeader = new Font("Segoe UI", 7.8f, FontStyle.Bold);
    static readonly Font FLyricActive = new Font("Segoe UI", 12.2f, FontStyle.Bold);
    static readonly Font FLyricNorm = new Font("Segoe UI", 8.0f, FontStyle.Regular);
    static readonly Font FLyricSub = new Font("Segoe UI", 7.2f, FontStyle.Regular);
    static readonly Font FLyricTrans = new Font("Segoe UI", 7.6f, FontStyle.Italic);

    // Hit-test rectangles in canvas coordinates
    private RectangleF _rcPill;
    private RectangleF _rcArt;
    private RectangleF _rcTitleArea;
    private RectangleF _rcLyricsPanel;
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
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(CanvasW, CanvasH);
        _backBmp = new Bitmap(CanvasW, CanvasH, PixelFormat.Format32bppPArgb);

        _animTimer = new System.Windows.Forms.Timer();
        _animTimer.Interval = 4; // Uncapped high-refresh pacer (~120-240+ FPS with timeBeginPeriod(1))
        _animTimer.Tick += OnAnimTick;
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

    public void RequestRedraw()
    {
        _dirty = true;
    }

    public void ApplyMouseLockStyle()
    {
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
        ApplyMouseLockStyle();
    }

    public void SetDesiredVisible(bool visible, Form owner)
    {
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
                _lastTickSec = _clock.Elapsed.TotalSeconds;
                Show();
            }
            ApplyMouseLockStyle();
            _dirty = true;
            if (!_animTimer.Enabled) _animTimer.Start();
            RenderFrame();
        }
        else
        {
            _expandedWanted = false;
            _hovered = false;
            _volWanted = false;
            _volHovered = false;
            _draggingSeek = false;
            _draggingVol = false;
            _dirty = true;
            if (!_animTimer.Enabled && Visible) _animTimer.Start();
        }
    }

    public void RefreshTheme()
    {
        _dirty = true;
        if (Visible && !IsDisposed) RenderFrame();
    }

    Color GetIslandBgColor()
    {
        if (Theme.PureBlack) return Color.Black;
        Color baseSurf = Theme.Surface;
        return Theme.DynamicTheme && TrackTitle.Length > 0
            ? Util.Lerp(baseSurf, AccentColor, 0.06)
            : baseSurf;
    }

    public void PositionTopCenter(Form owner)
    {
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
            int x = wa.Left + (wa.Width - CanvasW) / 2;
            int y = wa.Top + 4;
            if (Left != x || Top != y) Location = new Point(x, y);
        }
        catch { }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _animTimer.Stop();
        _animTimer.Dispose();
        _backBmp.Dispose();
        base.OnFormClosed(e);
    }

    void OnAnimTick(object sender, EventArgs e)
    {
        double nowSec = _clock.Elapsed.TotalSeconds;
        float dt = (float)(nowSec - _lastTickSec);
        _lastTickSec = nowSec;
        if (dt <= 0f) dt = 0.004f;
        if (dt > 0.05f) dt = 0.05f;

        bool moved = _dirty;
        _dirty = false;

        if (_wantVisible)
        {
            if (_showT < 1f)
            {
                _showT = Math.Min(1f, _showT + (1.22f - _showT) * Math.Min(1f, dt * 11f));
                moved = true;
            }
        }
        else
        {
            _showT = Math.Max(0f, _showT - dt * 10f);
            moved = true;
            if (_showT <= 0.01f)
            {
                _showT = 0f;
                _animTimer.Stop();
                Hide();
                return;
            }
        }

        // OS-level MouseLock forbids hover & click expansion completely
        DateTime nowUtc = DateTime.UtcNow;
        if (MouseLocked)
        {
            _expandedWanted = false;
            _hovered = false;
            _volWanted = false;
            _volHovered = false;
        }
        else if (_draggingSeek || _draggingVol || _volWanted)
        {
            _expandedWanted = true;
        }
        else if (_hovered)
        {
            if (!_expandedWanted && (nowUtc - _hoverEnterUtc).TotalMilliseconds >= 70.0)
                _expandedWanted = true;
        }
        else
        {
            if (_expandedWanted && (nowUtc - _hoverLeaveUtc).TotalMilliseconds >= 260.0)
                _expandedWanted = false;
        }

        // Hover-to-open vertical volume popup (same island spring behavior)
        if (MouseLocked || !_wantVisible || !_expandedWanted)
        {
            _volWanted = false;
            _volHovered = false;
        }
        else if (_draggingVol)
        {
            _volWanted = true;
        }
        else if (_volHovered)
        {
            if (!_volWanted && (nowUtc - _volHoverEnterUtc).TotalMilliseconds >= 50.0)
                _volWanted = true;
        }
        else
        {
            if (_volWanted && (nowUtc - _volHoverLeaveUtc).TotalMilliseconds >= 240.0)
                _volWanted = false;
        }

        // Underdamped spring physics for smooth organic island morphing
        float target = _expandedWanted ? 1f : 0f;
        float force = (target - _expandT) * 260f;
        _expandVel = (_expandVel + force * dt) * Math.Max(0f, 1f - 23f * dt);
        if (Math.Abs(target - _expandT) > 0.0015f || Math.Abs(_expandVel) > 0.005f)
        {
            _expandT += _expandVel * dt;
            moved = true;
        }
        else if (_expandT != target)
        {
            _expandT = target;
            _expandVel = 0f;
            moved = true;
        }

        // Underdamped spring physics for vertical Volume popup
        float volTarget = _volWanted ? 1f : 0f;
        float volForce = (volTarget - _volPopT) * 280f;
        _volPopVel = (_volPopVel + volForce * dt) * Math.Max(0f, 1f - 23f * dt);
        if (Math.Abs(volTarget - _volPopT) > 0.0015f || Math.Abs(_volPopVel) > 0.005f)
        {
            _volPopT += _volPopVel * dt;
            moved = true;
        }
        else if (_volPopT != volTarget)
        {
            _volPopT = volTarget;
            _volPopVel = 0f;
            moved = true;
        }

        // Horizontal spring morph for right-side Lyrics view
        float lyrTarget = (ShowLyrics && _expandedWanted) ? 1f : (ShowLyrics ? 1f : 0f);
        float lyrForce = (lyrTarget - _lyricsAnimT) * 240f;
        _lyricsVel = (_lyricsVel + lyrForce * dt) * Math.Max(0f, 1f - 22f * dt);
        if (Math.Abs(lyrTarget - _lyricsAnimT) > 0.0015f || Math.Abs(_lyricsVel) > 0.005f)
        {
            _lyricsAnimT += _lyricsVel * dt;
            moved = true;
        }
        else if (_lyricsAnimT != lyrTarget)
        {
            _lyricsAnimT = lyrTarget;
            _lyricsVel = 0f;
            moved = true;
        }

        // Track active synced lyric line and smooth scroll (freeze while dragging or in manual scroll hold)
        bool manualHold = _draggingLyrics || (DateTime.Now <= _lyricManualUntil && Math.Abs(_lyricUserOffset) > 0.5f);
        if (!manualHold)
        {
            int nc = -1;
            if (LyricsSynced && LyricsLines != null && LyricsLines.Count > 0)
            {
                for (int i = 0; i < LyricsLines.Count; i++)
                {
                    if (LyricsLines[i].T <= PositionSec + 0.3) nc = i;
                    else break;
                }
            }
            if (nc != _lyricCurIdx) { _lyricCurIdx = nc; moved = true; }
        }

        if (_expandT > 0.35f && _lyricsAnimT > 0.1f && LyricsSynced && _lyricTs.Length > 0 && !_draggingLyrics && DateTime.Now > _lyricManualUntil)
        {
            if (Math.Abs(_lyricUserOffset) > 0.05f)
            {
                _lyricUserOffset *= (float)Math.Exp(-dt * 9f);
                if (Math.Abs(_lyricUserOffset) < 0.4f) _lyricUserOffset = 0f;
                moved = true;
            }
            float lTarget = TargetLyricScrollY();
            float ld = lTarget - _lyricScrollY;
            if (Math.Abs(ld) > 0.25f)
            {
                _lyricScrollY += ld * (1f - (float)Math.Exp(-dt * 9f));
                moved = true;
            }
            else if (_lyricScrollY != lTarget)
            {
                _lyricScrollY = lTarget;
                moved = true;
            }
        }

        // Live equalizer waveform motion
        if (IsPlaying)
        {
            _waveClock += dt * 7.5;
            float wStep = Math.Min(1f, dt * 18f);
            for (int i = 0; i < _bars.Length; i++)
            {
                double b = 0.5 + 0.35 * Math.Sin(_waveClock * (1.1 + i * 0.27) + i * 1.35)
                               + 0.15 * Math.Cos(_waveClock * (1.9 - i * 0.18) + i * 0.7);
                _barTargets[i] = Math.Max(0.18f, Math.Min(1f, (float)b));
                _bars[i] += (_barTargets[i] - _bars[i]) * wStep;
            }
            if (_expandT < 0.98f) moved = true;
        }
        else
        {
            float idleStep = Math.Min(1f, dt * 12f);
            for (int i = 0; i < _bars.Length; i++)
            {
                if (Math.Abs(0.20f - _bars[i]) > 0.005f)
                {
                    _bars[i] += (0.20f - _bars[i]) * idleStep;
                    if (_expandT < 0.98f) moved = true;
                }
            }
        }

        bool lyricsLoading = ShowLyrics && _lyricsAnimT > 0.05f && (LyricsLines == null || LyricsLines.Count == 0) &&
                             ((LyricsStatus ?? "Looking").IndexOf("Looking", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              (LyricsStatus ?? "").IndexOf("Loading", StringComparison.OrdinalIgnoreCase) >= 0);
        if (lyricsLoading) moved = true;

        string sig = TrackTitle + "|" + IsLiked + "|" + RepeatMode + "|" + ShowLyrics + "|" + MouseLocked + "|" +
                     VolumePct + "|" + Muted + "|" + TimeCur + "|" + Progress.ToString("0.000") + "|" +
                     (LyricsLines != null ? LyricsLines.Count : -1) + "|" + LyricsStatus;
        if (sig != _lastStateSig) { _lastStateSig = sig; moved = true; }

        if (moved) RenderFrame();
    }

    static float Clamp01(float v) { return v < 0f ? 0f : (v > 1f ? 1f : v); }
    static float Lerp(float a, float b, float t) { return a + (b - a) * t; }

    void ComputeGeometry()
    {
        float et = Math.Max(0f, Math.Min(1.05f, _expandT));
        float lt = Math.Max(0f, Math.Min(1.05f, _lyricsAnimT));
        float st = _showT;
        float scale = 0.78f + 0.22f * st;

        float targetExpandedW = ExpandedPlayerW + LyricsPanelW * lt;
        float w = Lerp(CompactW, targetExpandedW, et) * scale;
        float h = Lerp(CompactH, ExpandedH, et) * scale;
        float cx = CanvasW / 2f;
        float topY = PadY - (1f - st) * 14f;
        _rcPill = new RectangleF(cx - w / 2f, topY, w, h);

        float x0 = _rcPill.X;
        float y0 = _rcPill.Y;
        float padX = 14f;
        float playerW = Math.Min(_rcPill.Width, ExpandedPlayerW * scale);
        float playerRight = x0 + playerW;

        _rcArt = new RectangleF(x0 + padX, y0 + 11f, 60f, 60f);
        float colX = x0 + 84f;
        _rcTitleArea = new RectangleF(colX, y0 + 10f, Math.Max(40f, (playerRight - 14f) - colX), 31f);
        _rcSeek = new RectangleF(colX, y0 + 59f, Math.Max(40f, (playerRight - 14f) - colX), 12f);

        // 8 uniform 28x28 action buttons cleanly spaced across left player section
        float btnSz = 28f;
        float btnY = y0 + 81f;
        float rowLeft = x0 + padX;
        float rowW = Math.Max(200f, playerW - padX * 2f);
        int btnCount = 8;
        float gap = (rowW - btnCount * btnSz) / (btnCount - 1);
        RectangleF[] btns = new RectangleF[btnCount];
        for (int i = 0; i < btnCount; i++)
            btns[i] = new RectangleF(rowLeft + i * (btnSz + gap), btnY, btnSz, btnSz);

        _rcLike = btns[0];
        _rcPrev = btns[1];
        _rcPlay = btns[2];
        _rcNext = btns[3];
        _rcRepeat = btns[4];
        _rcLyricsBtn = btns[5];
        _rcLockBtn = btns[6];
        _rcVolBtn = btns[7];

        // Hover-to-open vertical M3 Volume pill anchored beneath the Volume button
        float vt = Math.Max(0f, Math.Min(1.06f, _volPopT));
        float vpScale = 0.72f + 0.28f * vt;
        float vpW = 30f * vpScale;
        float vpH = Lerp(20f, 96f, vt);
        float vpCx = _rcVolBtn.X + _rcVolBtn.Width / 2f;
        float vpTop = _rcPill.Bottom + 4f * vt;
        _rcVolPopup = new RectangleF(vpCx - vpW / 2f, vpTop, vpW, vpH);
        _rcVolSlider = new RectangleF(_rcVolPopup.X, _rcVolPopup.Y + 11f, _rcVolPopup.Width, Math.Max(14f, _rcVolPopup.Height - 22f));

        // Right-side Metrolist Lyrics view panel (clean spacing from divider and outer edge)
        float panelLeft = playerRight + 12f;
        float rightPanelW = Math.Max(0f, _rcPill.Right - panelLeft - 12f);
        _rcLyricsPanel = new RectangleF(panelLeft, y0 + 10f, rightPanelW, Math.Max(10f, _rcPill.Height - 20f));
    }

    void RenderFrame()
    {
        if (!Visible || IsDisposed) return;
        ComputeGeometry();

        using (Graphics g = Graphics.FromImage(_backBmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            float et = Clamp01(_expandT);
            int globalAlpha = (int)Math.Round(Clamp01(_showT) * 255f);
            if (globalAlpha <= 2) { PushLayeredBitmap(); return; }

            float rad = Lerp(_rcPill.Height / 2f, 24f, et);

            for (int s = 3; s >= 1; s--)
            {
                RectangleF sh = new RectangleF(_rcPill.X - s * 1.4f, _rcPill.Y + s * 1.6f, _rcPill.Width + s * 2.8f, _rcPill.Height + s * 2.4f);
                int sa = (int)(globalAlpha * (0.14f / s));
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(sa, 0, 0, 0)))
                    Gfx.FillRoundF(g, sh, rad + s, sb);
            }

            Color surfCol = GetIslandBgColor();
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(globalAlpha * 0.96f), surfCol)))
                Gfx.FillRoundF(g, _rcPill, rad, bg);

            GraphicsState stClip = g.Save();
            using (GraphicsPath pillClip = Gfx.RoundF(_rcPill, rad))
            {
                g.SetClip(pillClip);
                if (et > 0.05f && TrackTitle.Length > 0)
                {
                    using (GraphicsPath gp = new GraphicsPath())
                    {
                        RectangleF glow = new RectangleF(_rcPill.X - 24f, _rcPill.Y - 24f, 160f, 120f);
                        gp.AddEllipse(glow);
                        using (PathGradientBrush pgb = new PathGradientBrush(gp))
                        {
                            pgb.CenterColor = Color.FromArgb((int)(globalAlpha * 0.20f * et), AccentColor);
                            pgb.SurroundColors = new Color[] { Color.Transparent };
                            g.FillEllipse(pgb, glow);
                        }
                    }
                }

                float compactAlpha = Clamp01(1f - _expandT * 2.2f) * _showT;
                if (compactAlpha > 0.02f)
                    DrawCompactContent(g, compactAlpha);

                float expandedAlpha = Clamp01((_expandT - 0.30f) / 0.65f) * _showT;
                if (expandedAlpha > 0.02f)
                    DrawExpandedContent(g, expandedAlpha);
            }
            g.Restore(stClip);

            int rimAlpha = (int)(globalAlpha * ((_hovered && !MouseLocked) ? 0.22f : 0.13f));
            using (Pen rim = new Pen(Color.FromArgb(rimAlpha, 255, 255, 255), 1f))
                Gfx.DrawRoundOutline(g, Rectangle.Round(_rcPill), rad, rim);

            float volAlpha = Clamp01(_volPopT) * Clamp01((_expandT - 0.35f) / 0.65f) * _showT;
            if (volAlpha > 0.02f && _rcVolPopup.Height > 18f)
                DrawVerticalVolumePopup(g, volAlpha);
        }

        PushLayeredBitmap();
    }

    void DrawCompactContent(Graphics g, float alpha)
    {
        int a = (int)(alpha * 255f);
        float artSz = Math.Max(14f, _rcPill.Height - 8f);
        Rectangle rcMiniArt = new Rectangle((int)Math.Round(_rcPill.X + 4f), (int)Math.Round(_rcPill.Y + (_rcPill.Height - artSz) / 2f), (int)Math.Round(artSz), (int)Math.Round(artSz));
        if (AlbumArt != null)
        {
            Gfx.DrawRoundImageAlpha(g, AlbumArt, rcMiniArt, rcMiniArt.Width, alpha);
        }
        else
        {
            using (SolidBrush ab = new SolidBrush(Color.FromArgb((int)(a * 0.25f), AccentColor)))
                g.FillEllipse(ab, rcMiniArt);
            RectangleF rcNote = new RectangleF(rcMiniArt.X + 5f, rcMiniArt.Y + 5f, rcMiniArt.Width - 10f, rcMiniArt.Height - 10f);
            Ico.Draw(g, IK.Note, rcNote, Color.FromArgb(a, 240, 240, 248));
        }

        float rightReserve = MouseLocked ? 48f : 34f;
        string txt = string.IsNullOrEmpty(TrackTitle) ? "Metrolist" : TrackTitle;
        float tx = rcMiniArt.Right + 8f;
        float tw = Math.Max(30f, _rcPill.Width - (tx - _rcPill.X) - rightReserve);
        RectangleF rcText = new RectangleF(tx, _rcPill.Y + 1f, tw, _rcPill.Height - 2f);
        using (SolidBrush tb = new SolidBrush(Color.FromArgb(a, 246, 247, 251)))
        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            g.DrawString(txt, FCompactTitle, tb, rcText, sf);
        }

        if (MouseLocked)
            Ico.Draw(g, IK.Lock, new RectangleF(_rcPill.Right - 46f, _rcPill.Y + (_rcPill.Height - 12f) / 2f, 12f, 12f), Color.FromArgb((int)(a * 0.85f), AccentColor));

        DrawWaveformBars(g, _rcPill.Right - 30f, _rcPill.Y + (_rcPill.Height - 12f) / 2f, 20f, 12f, a);
    }

    void DrawExpandedContent(Graphics g, float alpha)
    {
        int a = (int)(alpha * 255f);
        float playerRight = _rcPill.X + Math.Min(_rcPill.Width, ExpandedPlayerW);
        Rectangle rcArtI = Rectangle.Round(_rcArt);
        if (AlbumArt != null)
        {
            Gfx.DrawRoundImageAlpha(g, AlbumArt, rcArtI, 12, alpha);
        }
        else
        {
            using (SolidBrush ab = new SolidBrush(Color.FromArgb((int)(a * 0.25f), AccentColor)))
                Gfx.FillRoundF(g, _rcArt, 12f, ab);
            Ico.Draw(g, IK.Note, _rcArt, Color.FromArgb(a, 240, 240, 248));
        }
        if (_hoverPart == "art" || _hoverPart == "title")
        {
            using (Pen hp = new Pen(Color.FromArgb((int)(a * 0.42f), 255, 255, 255), 1.1f))
                Gfx.DrawRoundOutline(g, rcArtI, 12f, hp);
        }

        string title = string.IsNullOrEmpty(TrackTitle) ? "Metrolist" : TrackTitle;
        string artist = string.IsNullOrEmpty(TrackArtist) ? "Nothing playing" : TrackArtist;
        float y0 = _rcPill.Y;
        RectangleF rcT = new RectangleF(_rcTitleArea.X, y0 + 10f, _rcTitleArea.Width, 18f);
        RectangleF rcSub = new RectangleF(_rcTitleArea.X, y0 + 27f, _rcTitleArea.Width, 15f);
        using (SolidBrush bT = new SolidBrush(Color.FromArgb(a, 250, 250, 255)))
        using (SolidBrush bS = new SolidBrush(Color.FromArgb((int)(a * 0.65f), 220, 224, 234)))
        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            g.DrawString(title, FExpTitle, bT, rcT, sf);
            g.DrawString(artist, FExpArtist, bS, rcSub, sf);
        }

        string timerTxt = (TimeCur ?? "0:00") + " / " + (TimeTot ?? "0:00");
        using (SolidBrush bTime = new SolidBrush(Color.FromArgb((int)(a * 0.62f), 220, 224, 234)))
        using (StringFormat sfTime = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Far })
        {
            g.DrawString(timerTxt, FSmallMeta, bTime, new RectangleF(playerRight - 92f, y0 + 45f, 78f, 13f), sfTime);
        }

        // Material 3 "I" seekbar row directly under Artist & Timer
        bool seekHot = _hoverPart == "seek" || _draggingSeek;
        double frac = _draggingSeek ? _dragFrac : Math.Max(0.0, Math.Min(1.0, Progress));
        float skCy = _rcSeek.Y + _rcSeek.Height / 2f;
        float skH = seekHot ? 7f : 5.5f;
        float skPx = _rcSeek.X + (float)(_rcSeek.Width * frac);
        RectangleF skTrack = new RectangleF(_rcSeek.X, skCy - skH / 2f, Math.Max(6f, _rcSeek.Width), skH);
        using (GraphicsPath skPath = Gfx.RoundF(skTrack, skH / 2f))
        {
            using (SolidBrush brBg = new SolidBrush(Color.FromArgb((int)(a * 0.18f), 255, 255, 255)))
                g.FillPath(brBg, skPath);
            float fillW = skPx - _rcSeek.X;
            if (fillW > 0.5f)
            {
                GraphicsState skGs = g.Save();
                g.SetClip(skPath, CombineMode.Intersect);
                g.SetClip(new RectangleF(_rcSeek.X, skTrack.Y - 2f, fillW, skH + 4f), CombineMode.Intersect);
                using (SolidBrush brFill = new SolidBrush(Color.FromArgb(a, AccentColor)))
                    g.FillRectangle(brFill, _rcSeek.X, skTrack.Y - 2f, fillW, skH + 4f);
                g.Restore(skGs);
            }
        }
        if (_rcSeek.Right - skPx > 8f)
        {
            using (SolidBrush dotB = new SolidBrush(Color.FromArgb((int)(a * 0.65f), 255, 255, 255)))
                g.FillEllipse(dotB, _rcSeek.Right - 4.5f, skCy - 1.5f, 3f, 3f);
        }
        float thW = seekHot ? 3.8f : 3.0f;
        float thH = seekHot ? 15f : 13f;
        float padGapX = 2.4f, padGapY = 1.8f;
        using (SolidBrush cutB = new SolidBrush(Color.FromArgb(a, GetIslandBgColor())))
            Gfx.FillRoundF(g, new RectangleF(skPx - thW / 2f - padGapX, skCy - thH / 2f - padGapY, thW + padGapX * 2f, thH + padGapY * 2f), 3.5f, cutB);
        using (SolidBrush thB = new SolidBrush(Color.FromArgb(a, AccentColor)))
            Gfx.FillRoundF(g, new RectangleF(skPx - thW / 2f, skCy - thH / 2f, thW, thH), thW / 2f, thB);

        // Uniform 28x28 action buttons
        DrawUniformBtn(g, _rcLike, IsLiked ? IK.HeartFill : IK.Heart,
            IsLiked ? Color.FromArgb(a, 255, 92, 118) : Color.FromArgb((int)(a * 0.80f), 240, 240, 248),
            _hoverPart == "like", false, IsLiked, a, IsLiked, Color.FromArgb(255, 92, 118));
        DrawUniformBtn(g, _rcPrev, IK.Prev, Color.FromArgb(a, 246, 247, 251), _hoverPart == "prev", false, false, a, false, AccentColor);
        DrawUniformBtn(g, _rcPlay, IsPlaying ? IK.Pause : IK.Play, Color.FromArgb(a, 12, 12, 16), _hoverPart == "play", true, false, a, false, AccentColor);
        DrawUniformBtn(g, _rcNext, IK.Next, Color.FromArgb(a, 246, 247, 251), _hoverPart == "next", false, false, a, false, AccentColor);
        DrawUniformBtn(g, _rcRepeat, RepeatMode == 2 ? IK.RepeatOne : IK.Repeat,
            RepeatMode != 0 ? Color.FromArgb(a, AccentColor) : Color.FromArgb((int)(a * 0.72f), 225, 228, 238),
            _hoverPart == "repeat", false, RepeatMode != 0, a, false, AccentColor);
        DrawUniformBtn(g, _rcLyricsBtn, IK.Lyrics,
            ShowLyrics ? Color.FromArgb(a, AccentColor) : Color.FromArgb((int)(a * 0.72f), 225, 228, 238),
            _hoverPart == "lyrics", false, ShowLyrics, a, false, AccentColor);
        DrawUniformBtn(g, _rcLockBtn, MouseLocked ? IK.Lock : IK.LockOpen,
            MouseLocked ? Color.FromArgb(a, AccentColor) : Color.FromArgb((int)(a * 0.72f), 225, 228, 238),
            _hoverPart == "lock", false, MouseLocked, a, false, AccentColor);
        bool volHot = _hoverPart == "vol_btn" || _hoverPart == "vol_popup" || _hoverPart == "vol" || _draggingVol;
        bool isMuted = Muted || VolumePct <= 0;
        DrawUniformBtn(g, _rcVolBtn, isMuted ? IK.Mute : IK.Volume,
            isMuted ? Color.FromArgb(a, 255, 110, 128) : (volHot ? Color.FromArgb(a, AccentColor) : Color.FromArgb((int)(a * 0.78f), 225, 228, 238)),
            volHot, false, isMuted || _volWanted, a, false, isMuted ? Color.FromArgb(255, 110, 128) : AccentColor);

        // Right-side Lyrics Page (matching Metrolist PlayerView lyrics rendering)
        if (_lyricsAnimT > 0.08f && _rcLyricsPanel.Width > 32f)
            DrawSideLyricsPage(g, alpha * Clamp01((_lyricsAnimT - 0.15f) / 0.85f), playerRight);
    }

    void DrawVerticalVolumePopup(Graphics g, float alpha)
    {
        int a = (int)(alpha * 255f);
        if (a <= 3) return;
        float rad = Math.Min(18f, Math.Min(_rcVolPopup.Width, _rcVolPopup.Height) / 2f);

        for (int s = 2; s >= 1; s--)
        {
            RectangleF sh = new RectangleF(_rcVolPopup.X - s * 1.1f, _rcVolPopup.Y + s * 1.3f, _rcVolPopup.Width + s * 2.2f, _rcVolPopup.Height + s * 2.0f);
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(a * (0.14f / s)), 0, 0, 0)))
                Gfx.FillRoundF(g, sh, rad + s, sb);
        }

        Color surfCol = GetIslandBgColor();
        using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(a * 0.96f), surfCol)))
            Gfx.FillRoundF(g, _rcVolPopup, rad, bg);

        GraphicsState gs = g.Save();
        using (GraphicsPath clip = Gfx.RoundF(_rcVolPopup, rad))
        {
            g.SetClip(clip);
            bool volHot = _hoverPart == "vol" || _draggingVol;
            double vFrac = _draggingVol ? _dragVolFrac : Math.Max(0.0, Math.Min(1.0, (Muted ? 0 : VolumePct) / 100.0));
            float trackW = volHot ? 7f : 5.5f;
            float tcx = _rcVolSlider.X + _rcVolSlider.Width / 2f;
            float py = _rcVolSlider.Bottom - (float)(_rcVolSlider.Height * vFrac);
            RectangleF bgTrack = new RectangleF(tcx - trackW / 2f, _rcVolSlider.Y, trackW, _rcVolSlider.Height);
            using (GraphicsPath vtPath = Gfx.RoundF(bgTrack, trackW / 2f))
            {
                using (SolidBrush vBg = new SolidBrush(Color.FromArgb((int)(a * 0.18f), 255, 255, 255)))
                    g.FillPath(vBg, vtPath);

                float fillH = _rcVolSlider.Bottom - py;
                if (fillH > 0.5f)
                {
                    float fillY = py;
                    Color vCol = Muted ? Color.FromArgb(140, 145, 158) : AccentColor;
                    GraphicsState vGs = g.Save();
                    g.SetClip(vtPath, CombineMode.Intersect);
                    g.SetClip(new RectangleF(bgTrack.X - 2f, fillY, trackW + 4f, fillH + 2f), CombineMode.Intersect);
                    using (SolidBrush vFill = new SolidBrush(Color.FromArgb(a, vCol)))
                        g.FillRectangle(vFill, bgTrack.X - 2f, fillY, trackW + 4f, fillH + 2f);
                    g.Restore(vGs);
                }
            }

            if (py - _rcVolSlider.Y > 8f)
            {
                using (SolidBrush dotB = new SolidBrush(Color.FromArgb((int)(a * 0.65f), 255, 255, 255)))
                    g.FillEllipse(dotB, tcx - 1.5f, _rcVolSlider.Y + 2f, 3f, 3f);
            }

            float thW = volHot ? 15f : 13f;
            float thH = volHot ? 3.8f : 3.0f;
            float padGapX = 1.8f, padGapY = 2.4f;
            Color thumbCol = Muted ? Color.FromArgb(165, 170, 184) : AccentColor;
            using (SolidBrush cutB = new SolidBrush(Color.FromArgb(a, surfCol)))
                Gfx.FillRoundF(g, new RectangleF(tcx - thW / 2f - padGapX, py - thH / 2f - padGapY, thW + padGapX * 2f, thH + padGapY * 2f), 3.5f, cutB);
            using (SolidBrush thB = new SolidBrush(Color.FromArgb(a, thumbCol)))
                Gfx.FillRoundF(g, new RectangleF(tcx - thW / 2f, py - thH / 2f, thW, thH), thH / 2f, thB);
        }
        g.Restore(gs);

        int vRimA = (int)(a * ((_hoverPart == "vol" || _hoverPart == "vol_popup" || _draggingVol) ? 0.24f : 0.15f));
        using (Pen vRim = new Pen(Color.FromArgb(vRimA, 255, 255, 255), 1f))
            Gfx.DrawRoundOutline(g, Rectangle.Round(_rcVolPopup), rad, vRim);
    }

    float TargetLyricScrollY()
    {
        if (!LyricsSynced) return 0f;
        float boxH = Math.Max(60f, _rcLyricsPanel.Height - 24f);
        if (_lyricCurIdx < 0 || _lyricCurIdx >= _lyricTs.Length) return -(boxH * 0.22f);
        return _lyricTs[_lyricCurIdx] + _lyricHs[_lyricCurIdx] / 2f - boxH / 2f;
    }

    void EnsureLyricsLayout(Graphics g)
    {
        List<LyricLine> lines = LyricsLines;
        int cnt = lines != null ? lines.Count : 0;
        float w = Math.Max(60f, _rcLyricsPanel.Width - 18f);
        int focusIdx = LyricsSynced ? _lyricCurIdx : -2;
        if (_layoutForLines == lines && _layoutCount == cnt && _layoutForCurIdx == focusIdx && Math.Abs(_layoutWidth - w) < 1f) return;

        _layoutForLines = lines;
        _layoutCount = cnt;
        _layoutForCurIdx = focusIdx;
        _layoutWidth = w;
        if (cnt == 0)
        {
            _lyricTs = new float[0];
            _lyricHs = new float[0];
            _lyricTh = new float[0];
            _lyricRh = new float[0];
            _lyricTotalH = 0f;
            return;
        }

        _lyricTs = new float[cnt];
        _lyricHs = new float[cnt];
        _lyricTh = new float[cnt];
        _lyricRh = new float[cnt];

        float y = 0f;
        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
        {
            for (int i = 0; i < cnt; i++)
            {
                bool isFocus = LyricsSynced && i == _lyricCurIdx;
                Font fMain = isFocus ? FLyricActive : FLyricNorm;
                _lyricTs[i] = y;
                float th = g.MeasureString(lines[i].Text ?? "", fMain, new SizeF(w, 220f), sf).Height;
                float rh = !string.IsNullOrEmpty(lines[i].Rom)
                    ? g.MeasureString(lines[i].Rom, FLyricSub, new SizeF(w, 120f), sf).Height : 0f;
                float trH = !string.IsNullOrEmpty(lines[i].Trans)
                    ? g.MeasureString(lines[i].Trans, FLyricTrans, new SizeF(w, 120f), sf).Height : 0f;
                _lyricTh[i] = th;
                _lyricRh[i] = rh;
                _lyricHs[i] = th + rh + trH + (isFocus ? 9f : 5f);
                y += _lyricHs[i];
            }
        }
        _lyricTotalH = y;
    }

    void DrawSideLyricsPage(Graphics g, float alpha, float dividerX)
    {
        int a = (int)(alpha * 255f);
        if (a <= 3) return;

        using (Pen div = new Pen(Color.FromArgb((int)(a * 0.14f), 255, 255, 255), 1f))
            g.DrawLine(div, dividerX, _rcPill.Y + 14f, dividerX, _rcPill.Bottom - 14f);

        using (SolidBrush pBg = new SolidBrush(Color.FromArgb((int)(a * 0.05f), 255, 255, 255)))
            Gfx.FillRoundF(g, _rcLyricsPanel, 14f, pBg);

        // Header label inside right lyrics panel
        RectangleF rcHdr = new RectangleF(_rcLyricsPanel.X + 10f, _rcLyricsPanel.Y + 5f, _rcLyricsPanel.Width - 20f, 15f);
        using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)(a * 0.55f), AccentColor)))
        using (StringFormat hsf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString("LYRICS", FLyricHeader, hb, rcHdr, hsf);

        RectangleF box = new RectangleF(_rcLyricsPanel.X + 6f, _rcLyricsPanel.Y + 20f, _rcLyricsPanel.Width - 12f, Math.Max(12f, _rcLyricsPanel.Height - 24f));
        _lyricHits.Clear();

        List<LyricLine> lines = LyricsLines;
        if (lines == null || lines.Count == 0)
        {
            string st = LyricsStatus ?? "Looking for lyrics...";
            bool loading = st.IndexOf("Looking", StringComparison.OrdinalIgnoreCase) >= 0 || st.IndexOf("Loading", StringComparison.OrdinalIgnoreCase) >= 0;
            if (loading)
            {
                float mcx = box.X + box.Width / 2f;
                float mcy = box.Y + box.Height / 2f - 10f;
                Gfx.DrawM3LoadingIndicator(g, mcx, mcy, 12f, _clock.Elapsed.TotalSeconds, Color.FromArgb(a, 196, 198, 255));
                using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(a * 0.65f), 190, 196, 212)))
                using (StringFormat ssf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
                    g.DrawString("Looking for lyrics...", FLyricSub, sb, new RectangleF(box.X, mcy + 17f, box.Width, 18f), ssf);
            }
            else
            {
                using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(a * 0.50f), 180, 184, 198)))
                using (StringFormat ssf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(string.IsNullOrEmpty(st) ? "Lyrics not found" : st, FLyricSub, sb, box, ssf);
            }
            return;
        }

        EnsureLyricsLayout(g);
        GraphicsState gs = g.Save();
        g.SetClip(box, CombineMode.Intersect);
        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
        {
            for (int i = 0; i < lines.Count; i++)
            {
                float ly = LyricsSynced
                    ? (box.Y + 4f + _lyricTs[i] - _lyricScrollY - _lyricUserOffset)
                    : (box.Y + 6f + _lyricTs[i] - _lyricUserOffset);
                if (ly + _lyricHs[i] < box.Y || ly > box.Bottom) continue;

                bool isActive = LyricsSynced && i == _lyricCurIdx;
                int dist = LyricsSynced && _lyricCurIdx >= 0 ? Math.Abs(i - _lyricCurIdx) : 1;
                int inactAlpha = dist == 1 ? 115 : Math.Max(28, 86 - dist * 20);
                int lineAlpha = isActive ? a : (int)(alpha * (LyricsSynced ? inactAlpha : 190));
                Color lineCol = isActive ? Color.FromArgb(lineAlpha, 248, 250, 255) : Color.FromArgb(lineAlpha, 182, 188, 208);

                RectangleF lineRc = new RectangleF(box.X + 3f, ly, box.Width - 6f, _lyricHs[i]);
                _lyricHits.Add(new KeyValuePair<int, RectangleF>(i, lineRc));

                using (SolidBrush lb = new SolidBrush(lineCol))
                    g.DrawString(lines[i].Text ?? "", isActive ? FLyricActive : FLyricNorm, lb, new RectangleF(box.X + 3f, ly, box.Width - 6f, _lyricTh[i] + 4f), sf);

                float sy = ly + _lyricTh[i] + 1f;
                if (!string.IsNullOrEmpty(lines[i].Rom))
                {
                    using (SolidBrush rb = new SolidBrush(Color.FromArgb(isActive ? (int)(a * 0.78f) : (int)(lineAlpha * 0.8f), 175, 190, 218)))
                        g.DrawString(lines[i].Rom, FLyricSub, rb, new RectangleF(box.X + 3f, sy, box.Width - 6f, _lyricRh[i] + 3f), sf);
                    sy += _lyricRh[i];
                }
                if (!string.IsNullOrEmpty(lines[i].Trans))
                {
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(isActive ? a : lineAlpha, 232, 236, 248)))
                        g.DrawString(lines[i].Trans, FLyricTrans, tb, new RectangleF(box.X + 3f, sy, box.Width - 6f, Math.Max(14f, _lyricHs[i] - (sy - ly))), sf);
                }
            }
        }
        g.Restore(gs);
    }

    void DrawUniformBtn(Graphics g, RectangleF rc, IK icon, Color iconCol, bool hovered, bool primaryPill, bool activeTint, int alpha, bool filled, Color tintCol)
    {
        if (primaryPill)
        {
            int fillA = hovered ? alpha : (int)(alpha * 0.92f);
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(fillA, 255, 255, 255)))
                g.FillEllipse(pb, rc);
        }
        else if (hovered || activeTint)
        {
            int bgA = (int)(alpha * (hovered ? 0.20f : 0.16f));
            Color bgC = activeTint ? tintCol : Color.White;
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(bgA, bgC)))
                g.FillEllipse(hb, rc);
        }

        float pad = 7f;
        RectangleF ir = new RectangleF(rc.X + pad, rc.Y + pad, rc.Width - pad * 2f, rc.Height - pad * 2f);
        Ico.Draw(g, icon, ir, iconCol, filled);
    }

    void DrawWaveformBars(Graphics g, float x, float y, float w, float h, int alpha)
    {
        int count = _bars.Length;
        float barW = 2.4f;
        float gap = (w - count * barW) / Math.Max(1, count - 1);
        Color barCol = IsPlaying ? AccentColor : Color.FromArgb(165, 170, 182);
        using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, barCol)))
        {
            for (int i = 0; i < count; i++)
            {
                float bh = Math.Max(3f, h * _bars[i]);
                float bx = x + i * (barW + gap);
                float by = y + (h - bh) / 2f;
                Gfx.FillRoundF(g, new RectangleF(bx, by, barW, bh), barW / 2f, b);
            }
        }
    }

    void PushLayeredBitmap()
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBmp = IntPtr.Zero;
        IntPtr oldBmp = IntPtr.Zero;
        try
        {
            hBmp = _backBmp.GetHbitmap(Color.FromArgb(0));
            oldBmp = SelectObject(memDc, hBmp);
            POINT topPos = new POINT(Left, Top);
            SIZE sz = new SIZE(CanvasW, CanvasH);
            POINT srcPt = new POINT(0, 0);
            BLENDFUNCTION blend = new BLENDFUNCTION
            {
                BlendOp = 0,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = 1
            };
            UpdateLayeredWindow(Handle, screenDc, ref topPos, ref sz, memDc, ref srcPt, 0, ref blend, 2);
        }
        catch { }
        finally
        {
            if (oldBmp != IntPtr.Zero) SelectObject(memDc, oldBmp);
            if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
            if (memDc != IntPtr.Zero) DeleteDC(memDc);
            if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    double CalcVertVolFrac(int mouseY)
    {
        float h = Math.Max(1f, _rcVolSlider.Height);
        return Math.Max(0.0, Math.Min(1.0, (_rcVolSlider.Bottom - mouseY) / h));
    }

    string HitTestPart(Point p)
    {
        if (MouseLocked) return "";
        if (_expandT < 0.45f) return _rcPill.Contains(p) ? "pill" : "";
        if (_volPopT > 0.25f)
        {
            if (_rcVolSlider.Contains(p)) return "vol";
            if (_rcVolPopup.Contains(p)) return "vol_popup";
        }
        if (_rcSeek.Contains(p)) return "seek";
        if (_rcLike.Contains(p)) return "like";
        if (_rcPrev.Contains(p)) return "prev";
        if (_rcPlay.Contains(p)) return "play";
        if (_rcNext.Contains(p)) return "next";
        if (_rcRepeat.Contains(p)) return "repeat";
        if (_rcLyricsBtn.Contains(p)) return "lyrics";
        if (_rcLockBtn.Contains(p)) return "lock";
        if (_rcVolBtn.Contains(p)) return "vol_btn";
        if (_rcArt.Contains(p)) return "art";
        if (_rcTitleArea.Contains(p)) return "title";
        if (_lyricsAnimT > 0.3f && _rcLyricsPanel.Contains(p)) return "lyrics_panel";
        return _rcPill.Contains(p) ? "pill" : "";
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (MouseLocked) return;
        if (!_hovered)
        {
            _hovered = true;
            _hoverEnterUtc = DateTime.UtcNow;
            _dirty = true;
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_draggingSeek && !_draggingVol && !_draggingLyrics)
        {
            _hovered = false;
            _volHovered = false;
            _hoverPart = "";
            _hoverLeaveUtc = DateTime.UtcNow;
            _volHoverLeaveUtc = DateTime.UtcNow;
            _dirty = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (MouseLocked) return;
        if (!_hovered)
        {
            _hovered = true;
            _hoverEnterUtc = DateTime.UtcNow;
            _dirty = true;
        }
        if (_draggingSeek)
        {
            _dragFrac = Math.Max(0.0, Math.Min(1.0, (e.X - _rcSeek.X) / Math.Max(1f, _rcSeek.Width)));
            RenderFrame();
            return;
        }
        if (_draggingVol)
        {
            _dragVolFrac = CalcVertVolFrac(e.Y);
            if (OnSetVolume != null) OnSetVolume((int)Math.Round(_dragVolFrac * 100.0));
            RenderFrame();
            return;
        }
        if (_draggingLyrics)
        {
            int dy = e.Y - _lyricDragStartY;
            if (Math.Abs(dy) > 4) _lyricDragMoved = true;
            if (_lyricDragMoved)
            {
                _lyricUserOffset = _lyricDragStartOff - dy;
                if (!LyricsSynced)
                    _lyricUserOffset = Math.Max(0f, Math.Min(_lyricUserOffset, Math.Max(0f, _lyricTotalH - _rcLyricsPanel.Height + 36f)));
                _lyricManualUntil = DateTime.Now.AddSeconds(4);
                _dirty = true;
                RenderFrame();
            }
            return;
        }
        string part = HitTestPart(e.Location);
        bool inVol = part == "vol_btn" || part == "vol_popup" || part == "vol";
        if (inVol != _volHovered)
        {
            _volHovered = inVol;
            if (inVol) _volHoverEnterUtc = DateTime.UtcNow;
            else _volHoverLeaveUtc = DateTime.UtcNow;
            _dirty = true;
        }
        if (part != _hoverPart)
        {
            _hoverPart = part;
            _dirty = true;
            bool isClickable = part == "like" || part == "prev" || part == "play" || part == "next" ||
                               part == "repeat" || part == "lyrics" || part == "lock" || part == "vol_btn" ||
                               part == "art" || part == "title" || part == "seek" || part == "vol" ||
                               part == "lyrics_panel" ||
                               (part == "pill" && _expandT < 0.45f);
            Cursor = isClickable ? Cursors.Hand : Cursors.Default;
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (MouseLocked || _expandT < 0.45f) return;
        if (_lyricsAnimT > 0.3f && _rcLyricsPanel.Contains(e.Location))
        {
            _lyricUserOffset -= e.Delta * 0.45f;
            if (!LyricsSynced)
                _lyricUserOffset = Math.Max(0f, Math.Min(_lyricUserOffset, Math.Max(0f, _lyricTotalH - _rcLyricsPanel.Height + 36f)));
            _lyricManualUntil = DateTime.Now.AddSeconds(3);
            _dirty = true;
            return;
        }
        if (OnSetVolume != null)
        {
            int delta = e.Delta > 0 ? 5 : -5;
            OnSetVolume(Math.Max(0, Math.Min(100, (Muted ? 0 : VolumePct) + delta)));
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (MouseLocked || e.Button != MouseButtons.Left) return;

        string part = HitTestPart(e.Location);
        if (part == "seek")
        {
            _draggingSeek = true;
            _dragFrac = Math.Max(0.0, Math.Min(1.0, (e.X - _rcSeek.X) / Math.Max(1f, _rcSeek.Width)));
            Capture = true;
            RenderFrame();
            return;
        }
        if (part == "vol")
        {
            _draggingVol = true;
            _dragVolFrac = CalcVertVolFrac(e.Y);
            if (OnSetVolume != null) OnSetVolume((int)Math.Round(_dragVolFrac * 100.0));
            Capture = true;
            RenderFrame();
            return;
        }
        if (_expandT < 0.45f && part == "pill")
        {
            _expandedWanted = true;
            _dirty = true;
            return;
        }
        if (part == "lyrics_panel" && LyricsLines != null && LyricsLines.Count > 0)
        {
            _draggingLyrics = true;
            _lyricDragStartY = e.Y;
            _lyricDragStartOff = _lyricUserOffset;
            _lyricDragMoved = false;
            Capture = true;
            return;
        }
        if (part == "play") { if (OnPlayPause != null) OnPlayPause(); }
        else if (part == "next") { if (OnNext != null) OnNext(); }
        else if (part == "prev") { if (OnPrev != null) OnPrev(); }
        else if (part == "like") { if (OnToggleLike != null) OnToggleLike(); }
        else if (part == "repeat") { if (OnCycleRepeat != null) OnCycleRepeat(); }
        else if (part == "lyrics") { if (OnToggleLyrics != null) OnToggleLyrics(); }
        else if (part == "lock")
        {
            MouseLocked = !MouseLocked;
            ApplyMouseLockStyle();
            if (OnToggleMouseLock != null) OnToggleMouseLock(MouseLocked);
        }
        else if (part == "vol_btn") { if (OnToggleMute != null) OnToggleMute(); }
        else if (part == "art" || part == "title") { if (OnRestoreApp != null) OnRestoreApp(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_draggingSeek)
        {
            _draggingSeek = false;
            Capture = false;
            double f = Math.Max(0.0, Math.Min(1.0, (e.X - _rcSeek.X) / Math.Max(1f, _rcSeek.Width)));
            if (OnSeekFraction != null) OnSeekFraction(f);
        }
        if (_draggingVol)
        {
            _draggingVol = false;
            Capture = false;
            double vf = CalcVertVolFrac(e.Y);
            if (OnSetVolume != null) OnSetVolume((int)Math.Round(vf * 100.0));
        }
        if (_draggingLyrics)
        {
            _draggingLyrics = false;
            Capture = false;
            _lyricManualUntil = DateTime.Now.AddSeconds(4);
            if (!_lyricDragMoved && LyricsSynced && LyricsLines != null)
            {
                for (int i = 0; i < _lyricHits.Count; i++)
                {
                    if (_lyricHits[i].Value.Contains(e.Location))
                    {
                        int idx = _lyricHits[i].Key;
                        if (idx >= 0 && idx < LyricsLines.Count && LyricsLines[idx].T >= 0 && OnSeekSeconds != null)
                        {
                            _lyricUserOffset = 0f;
                            _lyricManualUntil = DateTime.MinValue;
                            OnSeekSeconds(LyricsLines[idx].T);
                        }
                        break;
                    }
                }
            }
            _dirty = true;
            RenderFrame();
        }
        bool insidePopup = _volPopT > 0.1f && _rcVolPopup.Contains(e.Location);
        if (!_draggingSeek && !_draggingVol && !_draggingLyrics && !_rcPill.Contains(e.Location) && !insidePopup)
        {
            _hovered = false;
            _volHovered = false;
            _hoverLeaveUtc = DateTime.UtcNow;
            _volHoverLeaveUtc = DateTime.UtcNow;
            _dirty = true;
        }
    }
}
