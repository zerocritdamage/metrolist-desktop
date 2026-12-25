using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Draggable AssistiveTouch-style floating volume ball positioned inside AppWindow:
// - Rest state: subtle semi-transparent circular ball docked to the nearest inner left/right edge.
// - Click/wheel: expands seamlessly into the Material 3 liquid-fill volume capsule, collapsing on outside click or idle.
// - Drag: glides freely anywhere inside AppWindow bounds and snaps smoothly to the nearest left/right inner edge.
sealed partial class FloatingVolumeBallForm : Form
{
    public static bool DockOnLeft = false;
    public static float DockYFrac = 0.5f;

    static int EdgeInset { get { return Math.Max(6, Dimensions.Dp(8)); } }
    static int BallSize { get { return Math.Max(32, Dimensions.Dp(36)); } }
    static int VolPillWidth { get { return Math.Max(32, Dimensions.Dp(36)); } }
    static int VolPillHeight { get { return Math.Max(116, Dimensions.Dp(136)); } }
    static float TrackInset { get { return Dimensions.DpF(5f); } }
    static int Pad { get { return Math.Max(8, Dimensions.Dp(10)); } }
    static int SurfaceWidth { get { return Math.Max(BallSize, VolPillWidth) + Pad * 2; } }
    static int SurfaceHeight { get { return VolPillHeight + Pad * 2; } }

    const int WS_EX_LAYERED = 0x00080000;
    const int WS_EX_TOOLWINDOW = 0x00000080;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const int WM_MOUSEACTIVATE = 0x0021;
    const int MA_NOACTIVATE = 3;
    const int SW_SHOWNOACTIVATE = 4;
    const float IdleBallOpacity = 0.48f;
    const float InactiveBallOpacity = 0.36f;
    const double IdleDimDelayMs = 2400.0;
    const double CollapseIdleDelayMs = 2400.0;

    static FloatingVolumeBallForm activeInstance;

    readonly AppWindow host;
    readonly Func<float, bool> frameSub;
    Bitmap _bmp;
    int hoverPart = 0; // 0=none, 1=ball, 2=volume slider, 3=mute button
    int dragMode = 0;  // 0=none, 1=pending ball click/drag, 2=free-dragging ball, 3=dragging volume slider
    bool expanded = false;
    bool wantVisible = false;
    bool lastExternalResizing = false;
    bool snapping = false;
    float fadeAlpha = 0f;
    float expandT = 0f;
    float expandVel = 0f;
    float ballFocusAmt = IdleBallOpacity;
    float targetFocusAmt = IdleBallOpacity;
    float hoverAmt = 0f;
    float muteHoverAmt = 0f;
    float snapFromX = 0f;
    float snapFromY = 0f;
    float snapT = 1f;
    Point dragDownScreenPt = Point.Empty;

    DateTime lastBallInteractUtc = DateTime.UtcNow;
    DateTime lastExpandedActivityUtc = DateTime.UtcNow;
    DateTime lastTickUtc = DateTime.UtcNow;
    int lastObservedVol = -1;
    bool lastObservedMuted = false;
    string lastSig = "";
    int lastPassiveSyncTick = 0;
    Rectangle lastHostBounds = Rectangle.Empty;

    public void NotifyOnApp()
    {
        wantVisible = true;
        Anim.Wake();
    }

    public void CollapseIfExpanded()
    {
        if (expanded && dragMode == 0)
        {
            expanded = false;
            hoverPart = 0;
            UpdateToolCursor();
            Anim.Wake();
        }
    }

    public static void NotifyVolumeChanged()
    {
        FloatingVolumeBallForm inst = activeInstance;
        if (inst != null && !inst.IsDisposed)
            Anim.Wake();
    }

    public FloatingVolumeBallForm(AppWindow host)
    {
        this.host = host;
        activeInstance = this;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Cursor = AppCursors.Default;

        int w = SurfaceWidth;
        int h = SurfaceHeight;
        Size = new Size(w, h);
        EnsureBitmap(w, h);
        HandleCreated += delegate { AppWindow.ApplyCaptureProtectionTo(this); };

        frameSub = OnAnimTick;
        Anim.Subscribe(frameSub, Anim.RateTier.Ambient);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEACTIVATE)
        {
            m.Result = (IntPtr)MA_NOACTIVATE;
            return;
        }
        base.WndProc(ref m);
    }

    void EnsureBitmap(int w, int h)
    {
        if (_bmp != null && _bmp.Width == w && _bmp.Height == h) return;
        if (_bmp != null)
        {
            try { _bmp.Dispose(); } catch { }
            _bmp = null;
        }
        _bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppPArgb);
        if (Size.Width != w || Size.Height != h)
            Size = new Size(w, h);
        lastSig = "";
    }

    static Rectangle GetHostClientScreenRect(Form hostForm)
    {
        if (hostForm != null && !hostForm.IsDisposed && hostForm.IsHandleCreated &&
            hostForm.ClientSize.Width > 0 && hostForm.ClientSize.Height > 0)
            return hostForm.RectangleToScreen(hostForm.ClientRectangle);
        return hostForm != null ? hostForm.Bounds : Rectangle.Empty;
    }

    static Point ComputeDockedLocation(Form hostForm, bool onLeft, float yFrac)
    {
        Rectangle cs = GetHostClientScreenRect(hostForm);
        int sideSafe = EdgeInset;
        int topSafe = CustomTitleBar.BarHeight + Dimensions.Dp(6);
        int botSafe = Dimensions.Dp(10);
        int w = SurfaceWidth;
        int h = SurfaceHeight;
        int leftX = cs.Left + sideSafe - Pad;
        int rightX = cs.Right - sideSafe - w + Pad;
        int targetX = onLeft ? leftX : rightX;
        if (rightX < leftX)
            targetX = cs.Left + (cs.Width - w) / 2;

        int minTop = cs.Top + topSafe - Pad;
        int maxTop = Math.Max(minTop, cs.Bottom - botSafe - h + Pad);
        float clampedFrac = Math.Max(0f, Math.Min(1f, yFrac));
        int availH = Math.Max(1, cs.Height - topSafe - botSafe);
        int centerY = cs.Top + topSafe + (int)Math.Round(availH * clampedFrac);
        int targetY = Math.Max(minTop, Math.Min(maxTop, centerY - h / 2));
        return new Point(targetX, targetY);
    }

    static Point ClampDraggedLocation(Form hostForm, Point screenPt)
    {
        Rectangle cs = GetHostClientScreenRect(hostForm);
        int halfBall = BallSize / 2;
        int sideSafe = EdgeInset;
        int topSafe = CustomTitleBar.BarHeight + Dimensions.Dp(6);
        int botSafe = Dimensions.Dp(10);
        int minCx = cs.Left + sideSafe + halfBall;
        int maxCx = Math.Max(minCx, cs.Right - sideSafe - halfBall);
        int minCy = cs.Top + topSafe + halfBall;
        int maxCy = Math.Max(minCy, cs.Bottom - botSafe - halfBall);
        int cx = Math.Max(minCx, Math.Min(maxCx, screenPt.X));
        int cy = Math.Max(minCy, Math.Min(maxCy, screenPt.Y));
        return new Point(cx - SurfaceWidth / 2, cy - SurfaceHeight / 2);
    }

    void GetToolRects(out RectangleF ballRect, out RectangleF morphPillRect, out RectangleF volPill,
        out RectangleF volSliderRect, out RectangleF muteBtnRect)
    {
        float cx = SurfaceWidth * 0.5f;
        float cy = SurfaceHeight * 0.5f;
        float lift = Math.Max(hoverAmt, dragMode == 2 ? 1f : 0f);
        float bSz = BallSize + Dimensions.DpF(1.5f) * lift;
        ballRect = new RectangleF(cx - bSz * 0.5f, cy - bSz * 0.5f, bSz, bSz);

        float vW = VolPillWidth;
        float vH = VolPillHeight;
        volPill = new RectangleF(cx - vW * 0.5f, cy - vH * 0.5f, vW, vH);

        float et = Math.Max(-0.05f, Math.Min(1.045f, expandT));
        float squashW = 0f;
        if (IsExpandMorphing())
        {
            float maxSquash = Dimensions.DpF(2.2f);
            squashW = Math.Max(-maxSquash, Math.Min(maxSquash, -expandVel * Dimensions.DpF(0.32f)));
        }
        float mW = Math.Max(Dimensions.DpF(28f), bSz + (vW - bSz) * Math.Max(0f, Math.Min(1f, et)) + squashW);
        float mH = Math.Max(BallSize * 0.86f, bSz + (vH - bSz) * et);
        morphPillRect = new RectangleF(cx - mW * 0.5f, cy - mH * 0.5f, mW, mH);

        volSliderRect = RectangleF.Inflate(volPill, -TrackInset, -TrackInset);

        float muteSz = Math.Min(volSliderRect.Width - Dimensions.DpF(2f), Dimensions.DpF(22f));
        muteBtnRect = new RectangleF(
            volSliderRect.X + (volSliderRect.Width - muteSz) * 0.5f,
            volSliderRect.Bottom - muteSz - Dimensions.DpF(2f),
            muteSz,
            muteSz);
    }

    int HitTestPart(Point pt)
    {
        RectangleF ballRect, morphPillRect, volPill, volSliderRect, muteBtnRect;
        GetToolRects(out ballRect, out morphPillRect, out volPill, out volSliderRect, out muteBtnRect);

        if (dragMode == 2)
        {
            float cx = ballRect.X + ballRect.Width * 0.5f;
            float cy = ballRect.Y + ballRect.Height * 0.5f;
            float r = ballRect.Width * 0.5f + Dimensions.DpF(4f);
            float dx = pt.X - cx;
            float dy = pt.Y - cy;
            return (dx * dx + dy * dy <= r * r) ? 1 : 0;
        }
        if (expanded || expandT >= 0.45f)
        {
            RectangleF muteHit = RectangleF.Inflate(muteBtnRect, Dimensions.DpF(1.5f), Dimensions.DpF(1.5f));
            if (muteHit.Contains(pt)) return 3;
            RectangleF volHit = RectangleF.Inflate(volPill, Dimensions.DpF(2f), Dimensions.DpF(2f));
            if (volHit.Contains(pt)) return 2;
            return 0;
        }

        float bcx = ballRect.X + ballRect.Width * 0.5f;
        float bcy = ballRect.Y + ballRect.Height * 0.5f;
        float br = ballRect.Width * 0.5f + Dimensions.DpF(2.5f);
        float bdx = pt.X - bcx;
        float bdy = pt.Y - bcy;
        return (bdx * bdx + bdy * bdy <= br * br) ? 1 : 0;
    }

    static int VolFromY(float y, RectangleF sliderRect)
    {
        double frac = (sliderRect.Bottom - y) / Math.Max(1f, sliderRect.Height);
        if (frac < 0.0) frac = 0.0;
        if (frac > 1.0) frac = 1.0;
        return Math.Max(0, Math.Min(100, (int)Math.Round(frac * 100.0)));
    }

    public void AttachOwner(Form ownerForm)
    {
        if (IsDisposed || ownerForm == null || ownerForm.IsDisposed || !ownerForm.IsHandleCreated) return;
        try
        {
            if (Owner != ownerForm) Owner = ownerForm;
        }
        catch { }
    }

    public void RequestRedraw()
    {
        lastSig = "";
        if (Visible && !IsDisposed && fadeAlpha > 0.01f)
            RenderLayered(true);
    }

    public void SyncPosition(Form hostForm)
    {
        SyncPositionCore(hostForm, true);
    }

    void SyncPositionCore(Form hostForm, bool allowRender)
    {
        if (IsDisposed || hostForm == null || hostForm.IsDisposed) return;
        int w = SurfaceWidth;
        int h = SurfaceHeight;
        bool sizeChanged = _bmp == null || _bmp.Width != w || _bmp.Height != h;
        Rectangle hb = hostForm.Bounds;

        if (dragMode == 2 || snapping)
        {
            if (sizeChanged) EnsureBitmap(w, h);
            if (allowRender && Visible && fadeAlpha > 0.01f)
                RenderLayered(false);
            return;
        }

        Point targetLoc = ComputeDockedLocation(hostForm, DockOnLeft, DockYFrac);
        if (!sizeChanged && hb == lastHostBounds && Location == targetLoc)
        {
            if (allowRender && Visible && fadeAlpha > 0.01f)
                RenderLayered(false);
            return;
        }
        lastHostBounds = hb;
        EnsureBitmap(w, h);

        bool moved = Location != targetLoc;
        if (moved) Location = targetLoc;
        if (allowRender && Visible && fadeAlpha > 0.01f)
            RenderLayered(moved);
    }

    public void RefreshScaleAndPosition(Form hostForm)
    {
        lastSig = "";
        lastHostBounds = Rectangle.Empty;
        SyncPosition(hostForm);
        SyncVisibility(hostForm, lastExternalResizing);
    }

    bool IsExpandMorphing()
    {
        float target = expanded ? 1f : 0f;
        return Math.Abs(expandT - target) > 0.002f || Math.Abs(expandVel) > 0.02f;
    }

    bool OnAnimTick(float dt)
    {
        if (IsDisposed || host == null || host.IsDisposed) return false;
        bool morphing = IsExpandMorphing() || snapping;
        bool hoverAnim = Math.Abs(hoverAmt - (hoverPart != 0 || dragMode != 0 ? 1f : 0f)) > 0.01f ||
                         Math.Abs(muteHoverAmt - (hoverPart == 3 ? 1f : 0f)) > 0.01f;
        bool focusAnim = Math.Abs(ballFocusAmt - targetFocusAmt) > 0.005f;
        float targetFade = wantVisible ? 1f : 0f;
        bool fading = Math.Abs(fadeAlpha - targetFade) > 0.005f;
        if (dragMode == 0 && !morphing && !hoverAnim && !fading && !focusAnim)
        {
            int nowTick = Environment.TickCount;
            int minMs = Anim.EcoMode ? 50 : 33;
            if (lastPassiveSyncTick != 0 && unchecked(nowTick - lastPassiveSyncTick) < minMs)
                return false;
            lastPassiveSyncTick = nowTick;
        }
        SyncVisibility(host, lastExternalResizing);
        morphing = IsExpandMorphing() || snapping;
        hoverAnim = Math.Abs(hoverAmt - (hoverPart != 0 || dragMode != 0 ? 1f : 0f)) > 0.01f ||
                    Math.Abs(muteHoverAmt - (hoverPart == 3 ? 1f : 0f)) > 0.01f;
        focusAnim = Math.Abs(ballFocusAmt - targetFocusAmt) > 0.005f;
        targetFade = wantVisible ? 1f : 0f;
        fading = Math.Abs(fadeAlpha - targetFade) > 0.005f;
        return fading || morphing || hoverAnim || focusAnim;
    }

    public void SyncVisibility(Form hostForm, bool externalResizing)
    {
        lastExternalResizing = externalResizing;
        bool canShow = host != null && host.CanShowSideControls && hostForm != null && !hostForm.IsDisposed && !externalResizing;
        if (!canShow)
        {
            if (dragMode != 0)
            {
                dragMode = 0;
                Capture = false;
            }
            HideImmediately();
            return;
        }

        DateTime now = DateTime.UtcNow;
        float dt = (float)(now - lastTickUtc).TotalSeconds;
        lastTickUtc = now;
        if (dt <= 0f || dt > 0.06f) dt = 0.016f;

        if (snapping)
        {
            snapT = Math.Min(1f, snapT + dt * 11f);
            float ease = Anim.OutQuart(snapT);
            Point target = ComputeDockedLocation(hostForm, DockOnLeft, DockYFrac);
            int nx = (int)Math.Round(snapFromX + (target.X - snapFromX) * ease);
            int ny = (int)Math.Round(snapFromY + (target.Y - snapFromY) * ease);
            if (Location.X != nx || Location.Y != ny) Location = new Point(nx, ny);
            if (snapT >= 0.999f)
            {
                snapping = false;
                snapT = 1f;
                Location = target;
            }
            Anim.RequestHighRate();
        }

        int curVol = host.CurrentVolume;
        bool curMuted = host.IsMuted || curVol <= 0;
        if (lastObservedVol >= 0 && (curVol != lastObservedVol || curMuted != lastObservedMuted))
            lastBallInteractUtc = now;
        lastObservedVol = curVol;
        lastObservedMuted = curMuted;

        bool prevWant = wantVisible;
        wantVisible = true;
        if (!prevWant) Anim.Wake();

        bool appFocused = dragMode != 0 || hoverPart != 0 || expanded || snapping;
        if (!appFocused)
        {
            try
            {
                IntPtr fg = Util.GetForegroundWindow();
                if (fg == hostForm.Handle || (IsHandleCreated && fg == Handle) ||
                    Form.ActiveForm == hostForm || (IsHandleCreated && Form.ActiveForm == this) ||
                    hostForm.Bounds.Contains(Cursor.Position))
                    appFocused = true;
            }
            catch { }
        }

        bool prevExpanded = expanded;
        if (expanded && (dragMode == 3 || hoverPart == 2 || hoverPart == 3))
            lastExpandedActivityUtc = now;
        else if (expanded && dragMode == 0 && hoverPart == 0 && (now - lastExpandedActivityUtc).TotalMilliseconds >= CollapseIdleDelayMs)
            expanded = false;
        if (prevExpanded && !expanded)
            Anim.Wake();

        bool ballActive = dragMode != 0 || hoverPart != 0 || expanded || snapping ||
                          (now - lastBallInteractUtc).TotalMilliseconds < IdleDimDelayMs;
        float prevTargetFocus = targetFocusAmt;
        targetFocusAmt = ballActive ? 1.0f : (appFocused ? IdleBallOpacity : InactiveBallOpacity);
        if (Math.Abs(prevTargetFocus - targetFocusAmt) > 0.01f)
            Anim.Wake();

        float targetFade = wantVisible ? 1f : 0f;
        float fadeRate = wantVisible ? 10.0f : 4.2f;
        if (Math.Abs(fadeAlpha - targetFade) > 0.005f)
        {
            fadeAlpha += (targetFade - fadeAlpha) * Math.Min(1f, dt * fadeRate);
            if (Math.Abs(fadeAlpha - targetFade) <= 0.015f)
                fadeAlpha = targetFade;
        }
        else
        {
            fadeAlpha = targetFade;
        }

        float targetExpand = expanded ? 1f : 0f;
        if (Math.Abs(targetExpand - expandT) > 0.002f || Math.Abs(expandVel) > 0.02f)
        {
            float stiffness = expanded ? 380f : 430f;
            float damping = expanded ? 26f : 28f;
            int steps = dt > 0.018f ? 2 : 1;
            float subDt = dt / steps;
            for (int si = 0; si < steps; si++)
            {
                float acc = (targetExpand - expandT) * stiffness - expandVel * damping;
                expandVel += acc * subDt;
                expandT += expandVel * subDt;
            }
            expandT = Math.Max(-0.08f, Math.Min(1.08f, expandT));
            Anim.RequestHighRate();
        }
        else
        {
            expandT = targetExpand;
            expandVel = 0f;
        }
        float focusRate = targetFocusAmt > ballFocusAmt ? 12f : 4.5f;
        ballFocusAmt = StepToward(ballFocusAmt, targetFocusAmt, dt * focusRate);
        hoverAmt = StepToward(hoverAmt, (hoverPart != 0 || dragMode != 0) ? 1f : 0f, dt * 14f);
        muteHoverAmt = StepToward(muteHoverAmt, hoverPart == 3 ? 1f : 0f, dt * 14f);

        if (fadeAlpha <= 0.01f && !wantVisible)
        {
            if (Visible) Hide();
            return;
        }

        if (!IsHandleCreated) CreateHandle();
        AttachOwner(hostForm);
        SyncPositionCore(hostForm, false);
        if (!Visible)
        {
            RenderLayered(false);
            try { Util.ShowWindow(Handle, SW_SHOWNOACTIVATE); }
            catch { }
            RenderLayered(true);
        }
        else
        {
            RenderLayered(false);
        }
    }

    static float StepToward(float cur, float target, float step)
    {
        if (Math.Abs(target - cur) <= 0.005f) return target;
        cur += (target - cur) * Math.Min(1f, step);
        if (Math.Abs(target - cur) <= 0.015f) return target;
        return cur;
    }

    void HideImmediately()
    {
        dragMode = 0;
        expanded = false;
        snapping = false;
        wantVisible = false;
        hoverPart = 0;
        fadeAlpha = 0f;
        expandT = 0f;
        expandVel = 0f;
        ballFocusAmt = IdleBallOpacity;
        targetFocusAmt = IdleBallOpacity;
        hoverAmt = 0f;
        muteHoverAmt = 0f;
        if (Visible) Hide();
    }

    void UpdateToolCursor()
    {
        if (dragMode == 2 || dragMode == 3)
        {
            Cursor = AppCursors.Grabbing;
            return;
        }
        if (hoverPart == 2)
        {
            Cursor = AppCursors.Grab;
            return;
        }
        Cursor = (hoverPart == 1 || hoverPart == 3) ? AppCursors.Hand : AppCursors.Default;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hoverPart = HitTestPart(PointToClient(Cursor.Position));
        UpdateToolCursor();
        lastBallInteractUtc = DateTime.UtcNow;
        if (expanded) lastExpandedActivityUtc = DateTime.UtcNow;
        NotifyVolumeChanged();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (dragMode == 0) hoverPart = 0;
        UpdateToolCursor();
        Anim.Wake();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int part = HitTestPart(e.Location);
        hoverPart = part;
        if (part != 0)
            lastBallInteractUtc = DateTime.UtcNow;

        if (part != 0 && e.Button == MouseButtons.Right && host != null)
        {
            host.ToggleMute();
            if (expanded) lastExpandedActivityUtc = DateTime.UtcNow;
            UpdateToolCursor();
            NotifyVolumeChanged();
            RenderLayered(false);
            return;
        }
        if (e.Button != MouseButtons.Left) return;

        RectangleF ballRect, morphPillRect, volPill, volSliderRect, muteBtnRect;
        GetToolRects(out ballRect, out morphPillRect, out volPill, out volSliderRect, out muteBtnRect);

        if (part == 1 && !expanded)
        {
            snapping = false;
            dragMode = 1;
            dragDownScreenPt = Cursor.Position;
            Capture = true;
            UpdateToolCursor();
            NotifyVolumeChanged();
            return;
        }
        if (part == 2 && expanded && host != null)
        {
            dragMode = 3;
            lastExpandedActivityUtc = DateTime.UtcNow;
            Capture = true;
            UpdateToolCursor();
            host.SetVolumeLive(VolFromY(e.Y, volSliderRect), false);
            NotifyVolumeChanged();
            RenderLayered(false);
            return;
        }
        if (part == 3 && expanded && host != null)
        {
            lastExpandedActivityUtc = DateTime.UtcNow;
            host.ToggleMute();
            UpdateToolCursor();
            NotifyVolumeChanged();
            RenderLayered(false);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragMode == 1)
        {
            lastBallInteractUtc = DateTime.UtcNow;
            Point curScr = Cursor.Position;
            int dx = curScr.X - dragDownScreenPt.X;
            int dy = curScr.Y - dragDownScreenPt.Y;
            int thresh = Dimensions.Dp(5);
            if (dx * dx + dy * dy >= thresh * thresh)
            {
                dragMode = 2;
                Location = ClampDraggedLocation(host, curScr);
                UpdateToolCursor();
                Anim.Wake();
                RenderLayered(false);
            }
            NotifyVolumeChanged();
            return;
        }
        if (dragMode == 2)
        {
            lastBallInteractUtc = DateTime.UtcNow;
            Location = ClampDraggedLocation(host, Cursor.Position);
            UpdateToolCursor();
            NotifyVolumeChanged();
            RenderLayered(false);
            return;
        }
        if (dragMode == 3 && host != null)
        {
            RectangleF ballRect, morphPillRect, volPill, volSliderRect, muteBtnRect;
            GetToolRects(out ballRect, out morphPillRect, out volPill, out volSliderRect, out muteBtnRect);
            lastBallInteractUtc = DateTime.UtcNow;
            lastExpandedActivityUtc = DateTime.UtcNow;
            UpdateToolCursor();
            host.SetVolumeLive(VolFromY(e.Y, volSliderRect), false);
            NotifyVolumeChanged();
            RenderLayered(false);
            return;
        }

        int nextHover = HitTestPart(e.Location);
        if (nextHover != 0)
            lastBallInteractUtc = DateTime.UtcNow;
        if (nextHover != hoverPart)
        {
            hoverPart = nextHover;
            UpdateToolCursor();
            if (expanded && nextHover != 0) lastExpandedActivityUtc = DateTime.UtcNow;
            NotifyVolumeChanged();
            RenderLayered(false);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (dragMode == 1)
        {
            dragMode = 0;
            Capture = false;
            expanded = true;
            lastBallInteractUtc = DateTime.UtcNow;
            lastExpandedActivityUtc = DateTime.UtcNow;
            hoverPart = HitTestPart(PointToClient(Cursor.Position));
            UpdateToolCursor();
            NotifyVolumeChanged();
            Anim.Wake();
            RenderLayered(false);
        }
        else if (dragMode == 2)
        {
            dragMode = 0;
            Capture = false;
            lastBallInteractUtc = DateTime.UtcNow;
            int dropCx = Left + SurfaceWidth / 2;
            int dropCy = Top + SurfaceHeight / 2;
            if (host != null && !host.IsDisposed)
            {
                Rectangle cs = GetHostClientScreenRect(host);
                int topSafe = CustomTitleBar.BarHeight + Dimensions.Dp(6);
                int botSafe = Dimensions.Dp(10);
                DockOnLeft = dropCx < (cs.Left + cs.Width / 2);
                float rawFrac = (dropCy - (cs.Top + topSafe)) / (float)Math.Max(1, cs.Height - topSafe - botSafe);
                DockYFrac = Math.Max(0f, Math.Min(1f, rawFrac));
                host.SaveVolumeDockPosition();
            }
            snapFromX = Left;
            snapFromY = Top;
            snapT = 0f;
            snapping = true;
            hoverPart = 0;
            UpdateToolCursor();
            NotifyVolumeChanged();
            Anim.Wake();
            RenderLayered(false);
        }
        else if (dragMode == 3)
        {
            dragMode = 0;
            Capture = false;
            lastBallInteractUtc = DateTime.UtcNow;
            lastExpandedActivityUtc = DateTime.UtcNow;
            if (host != null)
                host.SetVolumeLive(host.CurrentVolume, true);
            hoverPart = HitTestPart(e.Location);
            UpdateToolCursor();
            NotifyVolumeChanged();
            Anim.Wake();
            RenderLayered(false);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (host == null) return;
        int part = HitTestPart(e.Location);
        if (part != 0)
        {
            int step = e.Delta > 0 ? 5 : -5;
            host.SetVolumeLive(host.CurrentVolume + step, true);
            if (!expanded)
                expanded = true;
            lastBallInteractUtc = DateTime.UtcNow;
            lastExpandedActivityUtc = DateTime.UtcNow;
            NotifyVolumeChanged();
            Anim.Wake();
            RenderLayered(false);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            dragMode = 0;
            snapping = false;
            if (activeInstance == this) activeInstance = null;
            if (frameSub != null) Anim.Unsubscribe(frameSub);
            if (_bmp != null)
            {
                try { _bmp.Dispose(); } catch { }
                _bmp = null;
            }
        }
        base.Dispose(disposing);
    }
}
