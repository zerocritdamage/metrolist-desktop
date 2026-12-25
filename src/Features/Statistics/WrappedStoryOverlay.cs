using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

sealed partial class WrappedStoryOverlay : SheetOverlayBase
{
    public Action OnDismissed;
    public Action<int> OnSlideChanged;
    public Action<bool> OnSoundtrackMuteToggled;
    public Action<bool> OnPlaybackPauseChanged;

    const float AutoSlideSeconds = 6.5f;

    readonly Func<float, bool> animSub;
    bool animSubscribed = false;

    WrappedSnapshot snapshot;
    int curSlide = 0;
    int prevSlide = -1;
    int slideDir = 1;
    float slideT = 1f;
    int themeIdx = 0;
    bool userPaused = false;
    bool storyFinished = false;
    float autoProgress = 0f;
    float slideElapsedSec = 0f;
    int lastAnimFrameStep = -1;

    bool hasSoundtrack = false;
    bool soundtrackMuted = false;
    bool soundtrackLoading = false;
    double loadingPhaseSec = 0.0;
    int lastDrawnLoadingStep = -1;
    int lastDrawnProgStep = -1;

    float flashAnim = 0f;
    bool flashIsPause = false;

    bool draggingCard = false;
    bool dragMoved = false;
    int dragStartX = 0;
    float dragOffsetX = 0f;

    string toastText = "";
    DateTime toastUntilUtc = DateTime.MinValue;
    int hoverZone = 0;
    int pressedZone = 0;

    readonly Bitmap[] slideCache = new Bitmap[WrappedCardRenderer.SlideCount];
    int slideCacheW = 0;
    int slideCacheH = 0;
    int slideCacheTheme = -1;
    WrappedSnapshot slideCacheSnap;

    RectangleF stageRect, cardRect, headerRect, muteRect, closeRect;
    RectangleF shareBtnRect;
    readonly RectangleF[] segRects = new RectangleF[WrappedCardRenderer.SlideCount];

    public WrappedSnapshot Snapshot { get { return snapshot; } }
    public bool IsShareOpen { get { return shareOpen; } }

    public WrappedStoryOverlay()
    {
        animSub = OnAnimFrame;
    }

    public void ShowWrapped(Control host, WrappedSnapshot snap, int topInsetY)
    {
        if (IsDisposed || snap == null) return;
        snapshot = snap;
        curSlide = 0;
        prevSlide = -1;
        slideDir = 1;
        slideT = 1f;
        userPaused = false;
        storyFinished = false;
        autoProgress = 0f;
        slideElapsedSec = 0f;
        lastAnimFrameStep = -1;
        lastDrawnProgStep = -1;
        flashAnim = 0f;
        draggingCard = false;
        dragMoved = false;
        dragOffsetX = 0f;
        toastUntilUtc = DateTime.MinValue;
        hoverZone = 0;
        pressedZone = 0;
        shareOpen = false;
        shareAnim = 0f;
        sharePausedStory = false;
        shareHoverZone = 0;
        sharePressedZone = 0;
        DisposeSharePreview();

        int top = Math.Max(0, topInsetY);
        int w = host != null ? Math.Max(200, host.ClientSize.Width) : Width;
        int h = host != null ? Math.Max(200, host.ClientSize.Height - top) : Height;
        SetBounds(0, top, w, h);
        DisposeSnap();
        if (host != null && w > 0 && h > 0)
            bgSnap = CaptureBackdropRegion(host, this, new Rectangle(0, top, w, h));

        Anim.Cancel(Anim.K(this, "wrappedDragSnap"));
        Anim.Cancel(Anim.K(this, "wrappedSlide"));
        Anim.Cancel(Anim.K(this, "wrappedFlash"));
        Anim.Cancel(Anim.K(this, "wrappedShare"));
        InvalidateSlideCache();
        ComputeLayout();
        EnsureSlideCached(0);
        SubscribeAnim();
        AnimateSheetOpen("wrapped", 0f, 220, delegate
        {
            if (!IsDisposed && Visible && !userPaused && !storyFinished && !shareOpen)
                SubscribeAnim();
        });
    }

    public void SetSoundtrackState(bool available, bool muted, bool loading)
    {
        bool changed = (hasSoundtrack != available) || (soundtrackMuted != muted) || (soundtrackLoading != loading);
        hasSoundtrack = available;
        soundtrackMuted = muted;
        soundtrackLoading = loading;
        if (soundtrackLoading && !soundtrackMuted && !userPaused && Visible && !IsDisposed)
            SubscribeAnim();
        if (changed && Visible && !IsDisposed)
        {
            ComputeLayout();
            Invalidate();
        }
    }

    public void ToggleSoundtrackMute()
    {
        if (!hasSoundtrack) return;
        bool next = !soundtrackMuted;
        soundtrackMuted = next;
        Invalidate();
        if (OnSoundtrackMuteToggled != null) OnSoundtrackMuteToggled(next);
    }

    void NotifyPauseChanged(bool paused)
    {
        if (OnPlaybackPauseChanged != null)
            OnPlaybackPauseChanged(paused);
    }

    public override bool HandleEscape()
    {
        if (!IsOpen) return false;
        if (shareOpen)
        {
            CloseShareSheet(false);
            return true;
        }
        CloseOverlay(false);
        return true;
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    public void CloseOverlay(bool immediate)
    {
        UnsubscribeAnim();
        Anim.Cancel(Anim.K(this, "wrappedSlide"));
        Anim.Cancel(Anim.K(this, "wrappedDragSnap"));
        Anim.Cancel(Anim.K(this, "wrappedFlash"));
        Anim.Cancel(Anim.K(this, "wrappedShare"));
        shareOpen = false;
        shareAnim = 0f;
        sharePausedStory = false;
        DisposeSharePreview();
        draggingCard = false;
        dragOffsetX = 0f;
        hoverZone = 0;
        pressedZone = 0;
        AnimateSheetClose("wrapped", 170, immediate, false, delegate
        {
            InvalidateSlideCache();
            if (OnDismissed != null) OnDismissed();
        });
        if (immediate)
        {
            InvalidateSlideCache();
            if (OnDismissed != null) OnDismissed();
        }
    }

    void InvalidateSlideCache()
    {
        for (int i = 0; i < slideCache.Length; i++)
        {
            if (slideCache[i] != null)
            {
                try { slideCache[i].Dispose(); } catch { }
                slideCache[i] = null;
            }
        }
        slideCacheW = 0;
        slideCacheH = 0;
        slideCacheTheme = -1;
        slideCacheSnap = null;
    }

    Bitmap EnsureSlideCached(int slideIdx)
    {
        if (snapshot == null || slideIdx < 0 || slideIdx >= slideCache.Length) return null;
        int cw = Math.Max(2, (int)Math.Round(cardRect.Width));
        int ch = Math.Max(2, (int)Math.Round(cardRect.Height));
        if (slideCacheSnap != snapshot || slideCacheTheme != themeIdx || slideCacheW != cw || slideCacheH != ch)
        {
            InvalidateSlideCache();
            slideCacheSnap = snapshot;
            slideCacheTheme = themeIdx;
            slideCacheW = cw;
            slideCacheH = ch;
        }
        if (slideCache[slideIdx] == null)
        {
            Bitmap bmp = new Bitmap(cw, ch, PixelFormat.Format32bppPArgb);
            using (Graphics sg = Graphics.FromImage(bmp))
            {
                sg.Clear(Color.Transparent);
                float topIns = Dimensions.DpF(54f);
                float botIns = (slideIdx == WrappedCardRenderer.SlideCount - 1) ? Dimensions.DpF(72f) : Dimensions.DpF(58f);
                WrappedCardRenderer.RenderSlide(sg, new RectangleF(0, 0, cw, ch), snapshot, slideIdx, themeIdx, cw / 340f, true, topIns, botIns);
            }
            slideCache[slideIdx] = bmp;
        }
        return slideCache[slideIdx];
    }

    void SubscribeAnim()
    {
        if (IsDisposed) return;
        if (!animSubscribed)
        {
            animSubscribed = true;
            Anim.Subscribe(animSub, Anim.RateTier.Ambient);
        }
        Anim.Wake();
    }

    void UnsubscribeAnim()
    {
        if (animSubscribed)
        {
            animSubscribed = false;
            Anim.Unsubscribe(animSub);
        }
    }

    int QuantizedProgressStep()
    {
        float segW = segRects.Length > 0 ? segRects[0].Width : 40f;
        return (int)Math.Floor(autoProgress * Math.Max(40f, segW * 2f));
    }

    bool OnAnimFrame(float dt)
    {
        if (IsDisposed || !Visible)
        {
            animSubscribed = false;
            return false;
        }
        bool needPaint = false;
        float clampedDt = Math.Max(0f, dt);

        if (!closing && prevSlide < 0 && snapshot != null && !userPaused && !draggingCard && !shareOpen)
        {
            slideElapsedSec += clampedDt;
            int aStep = (int)Math.Floor(slideElapsedSec * 24.0);
            if (aStep != lastAnimFrameStep)
            {
                lastAnimFrameStep = aStep;
                needPaint = true;
            }
        }
        if (!closing && sheetAnim >= 0.99f && snapshot != null && !userPaused && !storyFinished && !draggingCard && !shareOpen)
        {
            autoProgress += clampedDt / AutoSlideSeconds;
            if (autoProgress >= 1f)
            {
                if (curSlide < WrappedCardRenderer.SlideCount - 1)
                {
                    autoProgress = 0f;
                    lastDrawnProgStep = -1;
                    StepSlide(1);
                }
                else
                {
                    autoProgress = 1f;
                    storyFinished = true;
                    lastDrawnProgStep = QuantizedProgressStep();
                }
                needPaint = true;
            }
            else
            {
                int ps = QuantizedProgressStep();
                if (ps != lastDrawnProgStep)
                {
                    lastDrawnProgStep = ps;
                    needPaint = true;
                }
            }
        }
        if (toastUntilUtc > DateTime.MinValue && DateTime.UtcNow >= toastUntilUtc)
        {
            toastUntilUtc = DateTime.MinValue;
            needPaint = true;
        }
        bool showLoader = hasSoundtrack && soundtrackLoading && !soundtrackMuted && !userPaused;
        if (showLoader)
        {
            loadingPhaseSec += clampedDt;
            int ls = (int)Math.Floor(loadingPhaseSec * 20.0);
            if (ls != lastDrawnLoadingStep)
            {
                lastDrawnLoadingStep = ls;
                needPaint = true;
            }
        }
        if (needPaint) Invalidate();

        bool keepAlive = (!userPaused && !shareOpen) || showLoader || toastUntilUtc > DateTime.MinValue;
        if (!keepAlive) animSubscribed = false;
        return keepAlive;
    }

    void TriggerPauseFlash(bool isPause)
    {
        flashIsPause = isPause;
        flashAnim = 0.01f;
        Anim.Cancel(Anim.K(this, "wrappedFlash"));
        Anim.Run(Anim.K(this, "wrappedFlash"), 0f, 1f, 380, delegate(float t) { return t; },
            delegate(float v) { if (!IsDisposed) { flashAnim = v; Invalidate(); } },
            delegate { if (!IsDisposed) { flashAnim = 0f; Invalidate(); } });
    }

    public void StepSlide(int delta)
    {
        if (snapshot == null || delta == 0 || shareOpen) return;
        int next = curSlide + delta;
        if (next < 0) next = WrappedCardRenderer.SlideCount - 1;
        else if (next >= WrappedCardRenderer.SlideCount) next = 0;
        GoToSlide(next, delta > 0 ? 1 : -1, 0f);
    }

    void GoToSlide(int target, int dirHint, float startT)
    {
        if (snapshot == null) return;
        int clamped = Math.Max(0, Math.Min(WrappedCardRenderer.SlideCount - 1, target));
        storyFinished = false;
        autoProgress = 0f;
        slideElapsedSec = 0f;
        lastAnimFrameStep = -1;
        lastDrawnProgStep = -1;
        if (clamped == curSlide)
        {
            if (!userPaused && Visible) SubscribeAnim();
            Invalidate();
            return;
        }
        prevSlide = curSlide;
        slideDir = dirHint != 0 ? dirHint : (clamped > curSlide ? 1 : -1);
        curSlide = clamped;
        float clampedStart = Math.Max(0f, Math.Min(0.95f, startT));
        slideT = clampedStart;
        EnsureSlideCached(prevSlide);
        EnsureSlideCached(curSlide);
        if (OnSlideChanged != null) OnSlideChanged(curSlide);
        if (!userPaused && Visible) SubscribeAnim();
        Anim.Cancel(Anim.K(this, "wrappedSlide"));
        int durMs = Math.Max(120, (int)Math.Round(250f * (1f - clampedStart)));
        Anim.Run(Anim.K(this, "wrappedSlide"), clampedStart, 1f, durMs, Anim.OutQuart,
            delegate(float v) { if (!IsDisposed) { slideT = v; Invalidate(); } },
            delegate { if (!IsDisposed) { slideT = 1f; prevSlide = -1; Invalidate(); } });
    }

    public void ToggleAutoPlay()
    {
        if (shareOpen) return;
        userPaused = !userPaused;
        NotifyPauseChanged(userPaused);
        TriggerPauseFlash(userPaused);
        if (!userPaused && !storyFinished && Visible) SubscribeAnim();
        Invalidate();
    }

    void ShowToast(string msg)
    {
        toastText = msg ?? "";
        toastUntilUtc = DateTime.UtcNow.AddMilliseconds(2200);
        SubscribeAnim();
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) { InvalidateSlideCache(); DisposeSharePreview(); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            UnsubscribeAnim();
            Anim.Cancel(Anim.K(this, "wrappedSlide"));
            Anim.Cancel(Anim.K(this, "wrappedDragSnap"));
            Anim.Cancel(Anim.K(this, "wrappedFlash"));
            Anim.Cancel(Anim.K(this, "wrappedShare"));
            InvalidateSlideCache();
            DisposeSharePreview();
        }
        base.Dispose(disposing);
    }

    void ComputeLayout()
    {
        int W = Math.Max(200, Width);
        int H = Math.Max(240, Height);

        cardRect = new RectangleF(0f, 0f, W, H);
        stageRect = cardRect;

        float padX = Dimensions.DpF(14f);
        float topPad = Dimensions.DpF(12f);
        float topChromeH = Dimensions.DpF(36f);
        headerRect = new RectangleF(padX, topPad, Math.Max(80f, W - padX * 2f), topChromeH);

        float ctrlSz = Dimensions.DpF(34f);
        float ctrlY = topPad + (topChromeH - ctrlSz) * 0.5f;
        closeRect = new RectangleF(W - padX - ctrlSz, ctrlY, ctrlSz, ctrlSz);
        muteRect = hasSoundtrack
            ? new RectangleF(closeRect.Left - Dimensions.DpF(8f) - ctrlSz, ctrlY, ctrlSz, ctrlSz)
            : RectangleF.Empty;

        float segRight = (hasSoundtrack ? muteRect.Left : closeRect.Left) - Dimensions.DpF(10f);
        float segGap = Dimensions.DpF(4f);
        float segAreaW = Math.Max(48f, segRight - padX);
        float segW = (segAreaW - segGap * (WrappedCardRenderer.SlideCount - 1)) / WrappedCardRenderer.SlideCount;
        float segH = Dimensions.DpF(4f);
        float segY = topPad + (topChromeH - segH) * 0.5f;
        for (int i = 0; i < WrappedCardRenderer.SlideCount; i++)
            segRects[i] = new RectangleF(padX + i * (segW + segGap), segY, segW, segH);

        // Bottom Share CTA: full-width pill on Summary slide (10), compact bottom-right pill on Slides 0..9
        if (curSlide == WrappedCardRenderer.SlideCount - 1)
        {
            float sBtnH = Dimensions.DpF(44f);
            float botPad = Dimensions.DpF(18f);
            shareBtnRect = new RectangleF(padX, H - botPad - sBtnH, Math.Max(120f, W - padX * 2f), sBtnH);
        }
        else
        {
            float sBtnH = Dimensions.DpF(36f);
            float botPad = Dimensions.DpF(14f);
            float sBtnW = Math.Max(Dimensions.DpF(92f), Txt.MeasureExact("Share", Theme.SmallBold) + Dimensions.DpF(44f));
            shareBtnRect = new RectangleF(W - padX - sBtnW, H - botPad - sBtnH, sBtnW, sBtnH);
        }

        if (shareOpen || shareAnim > 0.01f)
            ComputeShareLayout();
    }

    int HitTest(Point pt)
    {
        if (closeRect.Contains(pt)) return 1;
        if (hasSoundtrack && muteRect.Contains(pt)) return 7;
        if (shareBtnRect.Contains(pt)) return 9;
        for (int i = 0; i < segRects.Length; i++)
            if (RectangleF.Inflate(segRects[i], 1f, Dimensions.DpF(10f)).Contains(pt)) return 20 + i;
        return 0;
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); if (Visible) ComputeLayout(); }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverZone != 0 || pressedZone != 0 || shareHoverZone != 0 || sharePressedZone != 0)
        { hoverZone = 0; pressedZone = 0; shareHoverZone = 0; sharePressedZone = 0; Invalidate(); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (closing) return;
        if (shareOpen || shareAnim > 0.01f)
        {
            HandleShareMouseMove(e.Location);
            return;
        }
        if (draggingCard)
        {
            float dx = e.X - dragStartX;
            if (!dragMoved && Math.Abs(dx) > Dimensions.DpF(6f)) dragMoved = true;
            if (dragMoved)
            {
                float maxOff = Math.Max(1f, cardRect.Width);
                dragOffsetX = Math.Max(-maxOff, Math.Min(maxOff, dx));
                Cursor = AppCursors.Grabbing;
                Invalidate();
            }
            return;
        }
        int z = HitTest(e.Location);
        Cursor = (z > 0) ? AppCursors.Hand : AppCursors.Default;
        if (z != hoverZone) { hoverZone = z; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || closing) return;
        if (shareOpen || shareAnim > 0.01f)
        {
            HandleShareMouseDown(e.Location);
            return;
        }
        int z = HitTest(e.Location);
        if (z > 0)
        {
            pressedZone = z;
            Invalidate();
            return;
        }
        if (prevSlide >= 0)
        {
            Anim.Cancel(Anim.K(this, "wrappedSlide"));
            slideT = 1f;
            prevSlide = -1;
        }
        Anim.Cancel(Anim.K(this, "wrappedDragSnap"));
        draggingCard = true;
        dragMoved = false;
        dragStartX = e.X;
        dragOffsetX = 0f;
        Capture = true;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (draggingCard)
        {
            draggingCard = false;
            dragMoved = false;
            dragOffsetX = 0f;
            Cursor = AppCursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (shareOpen || shareAnim > 0.01f)
        {
            HandleShareMouseUp(e.Location);
            return;
        }
        if (pressedZone != 0)
        {
            int pz = pressedZone;
            pressedZone = 0;
            Invalidate();
            int hit = HitTest(e.Location);
            if (hit == pz)
            {
                if (pz == 1) { CloseOverlay(false); return; }
                if (pz == 7) { ToggleSoundtrackMute(); return; }
                if (pz == 9) { OpenShareSheet(curSlide == WrappedCardRenderer.SlideCount - 1 ? WrappedCardRenderer.CompletePosterTarget : curSlide); return; }
                if (pz >= 20 && pz < 20 + WrappedCardRenderer.SlideCount)
                {
                    GoToSlide(pz - 20, 0, 0f);
                    return;
                }
            }
            return;
        }
        if (!draggingCard) return;
        draggingCard = false;
        Capture = false;
        Cursor = AppCursors.Default;
        Anim.Cancel(Anim.K(this, "wrappedDragSnap"));
        float thresh = Dimensions.DpF(48f);
        if (dragMoved && Math.Abs(dragOffsetX) >= thresh)
        {
            int dir = dragOffsetX < 0 ? 1 : -1;
            float startT = Math.Max(0f, Math.Min(0.95f, Math.Abs(dragOffsetX) / Math.Max(1f, cardRect.Width)));
            dragOffsetX = 0f;
            int next = (curSlide + dir + WrappedCardRenderer.SlideCount) % WrappedCardRenderer.SlideCount;
            GoToSlide(next, dir, startT);
            return;
        }
        if (dragMoved && Math.Abs(dragOffsetX) > 0.5f)
        {
            float fromOff = dragOffsetX;
            Anim.Run(Anim.K(this, "wrappedDragSnap"), fromOff, 0f, 180, Anim.OutQuart,
                delegate(float v) { if (!IsDisposed) { dragOffsetX = v; Invalidate(); } },
                delegate { if (!IsDisposed) { dragOffsetX = 0f; Invalidate(); } });
            return;
        }
        if (!dragMoved && cardRect.Contains(e.Location))
        {
            float rel = (e.X - cardRect.X) / Math.Max(1f, cardRect.Width);
            if (rel <= 0.24f) StepSlide(-1);
            else if (rel >= 0.76f) StepSlide(1);
            else ToggleAutoPlay();
        }
        dragOffsetX = 0f;
        Invalidate();
    }

    static void DrawAdaptiveIconBtn(Graphics g, RectangleF r, IK icon, bool hovered, bool pressed, float iconSz, int alpha, bool lightChrome, bool showSpinner, double phaseSec)
    {
        Color bgBase = lightChrome ? Color.FromArgb(alpha, 28, 46, 58) : Color.FromArgb(alpha, 224, 237, 243);
        Color fg = lightChrome ? Color.FromArgb(alpha, 228, 240, 246) : Color.FromArgb(alpha, 28, 46, 58);
        Color bg = M3Buttons.ApplyStateLayer(bgBase, fg, hovered ? 1f : 0f, pressed ? 1f : 0f);
        using (SolidBrush br = new SolidBrush(bg)) g.FillEllipse(br, r);
        if (showSpinner) M3ProgressIndicators.DrawLoadingIndicator(g, r.X + r.Width * 0.5f, r.Y + r.Height * 0.5f, Math.Min(r.Width, r.Height) * 0.25f, phaseSec, fg);
        else Ico.Draw(g, icon, new RectangleF(r.X + (r.Width - iconSz) * 0.5f, r.Y + (r.Height - iconSz) * 0.5f, iconSz, iconSz), fg);
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(
        out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds,
        out float sheetOpacity, out string contentSig)
    {
        ComputeLayout();
        if (snapshot == null || stageRect.Width < 10f || stageRect.Height < 10f)
        {
            dimAlpha = 0;
            settledBounds = Rectangle.Empty;
            drawBounds = Rectangle.Empty;
            sheetOpacity = 0f;
            contentSig = "";
            return false;
        }
        float rawT = Math.Max(0f, Math.Min(1f, sheetAnim));
        float sc = 0.96f + 0.04f * rawT;
        settledBounds = new Rectangle(0, 0, Width, Height);
        int dw = Math.Max(2, (int)Math.Round(settledBounds.Width * sc));
        int dh = Math.Max(2, (int)Math.Round(settledBounds.Height * sc));
        int dx = (settledBounds.Width - dw) / 2;
        int dy = (settledBounds.Height - dh) / 2;
        drawBounds = new Rectangle(dx, dy, dw, dh);
        dimAlpha = (int)Math.Round(235f * rawT);
        sheetOpacity = rawT;

        int progStep = QuantizedProgressStep();
        int slideStep = (int)Math.Round(slideT * 200f);
        int dragStep = (int)Math.Round(dragOffsetX);
        int flashStep = (int)Math.Round(flashAnim * 40f);
        int shareStep = (int)Math.Round(shareAnim * 60f);
        string toastActive = (toastUntilUtc > DateTime.UtcNow) ? toastText : "";

        int loadStep = (hasSoundtrack && soundtrackLoading && !soundtrackMuted && !userPaused) ? lastDrawnLoadingStep : -1;
        bool settledLive = (prevSlide < 0 && Math.Abs(dragOffsetX) < 0.5f && !shareOpen && !closing);
        int animStep = settledLive ? lastAnimFrameStep : -1;
        contentSig = curSlide + "|" + prevSlide + "|" + slideDir + "|" + slideStep + "|" + dragStep + "|" +
                     themeIdx + "|" + (userPaused ? 1 : 0) + "|" + (storyFinished ? 1 : 0) + "|" + progStep + "|" + animStep + "|" +
                     hoverZone + "|" + pressedZone + "|" +
                     (hasSoundtrack ? 1 : 0) + "|" + (soundtrackMuted ? 1 : 0) + "|" + loadStep + "|" +
                     flashStep + "|" + (flashIsPause ? 1 : 0) + "|" +
                     (shareOpen ? 1 : 0) + "|" + shareStep + "|" + shareTargetIdx + "|" + shareHoverZone + "|" + sharePressedZone + "|" +
                     toastActive + "|" + Width + "x" + Height;
        return true;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        PaintStage(g, 1f);
    }

    void RenderLiveSlide(Graphics g, int idx, int offsetX, float animSec)
    {
        float topIns = Dimensions.DpF(54f);
        float botIns = (idx == WrappedCardRenderer.SlideCount - 1) ? Dimensions.DpF(72f) : Dimensions.DpF(58f);
        WrappedCardRenderer.RenderSlide(g, new RectangleF(offsetX, 0, Width, Height), snapshot, idx, themeIdx, Width / 340f, true, topIns, botIns, animSec);
    }

    void PaintStage(Graphics g, float stageT)
    {
        int alpha = (int)Math.Round(255f * stageT);
        int baseX = 0;
        int baseY = 0;

        // Fast cached blits during transitions & drag (zero CPU spike); live motion when settled
        if (prevSlide >= 0 && slideT < 0.999f)
        {
            Bitmap outBmp = EnsureSlideCached(prevSlide);
            Bitmap inBmp = EnsureSlideCached(curSlide);
            int wPx = outBmp != null ? outBmp.Width : Math.Max(2, Width);
            int shift = (int)Math.Round(wPx * slideT) * slideDir;
            if (outBmp != null) g.DrawImageUnscaled(outBmp, baseX - shift, baseY);
            if (inBmp != null) g.DrawImageUnscaled(inBmp, baseX - shift + wPx * slideDir, baseY);
        }
        else if (Math.Abs(dragOffsetX) >= 0.5f)
        {
            Bitmap activeBmp = EnsureSlideCached(curSlide);
            int wPx = activeBmp != null ? activeBmp.Width : Math.Max(2, Width);
            int dx = (int)Math.Round(dragOffsetX);
            if (activeBmp != null) g.DrawImageUnscaled(activeBmp, baseX + dx, baseY);
            int peekIdx = dx > 0
                ? (curSlide - 1 + WrappedCardRenderer.SlideCount) % WrappedCardRenderer.SlideCount
                : (curSlide + 1) % WrappedCardRenderer.SlideCount;
            Bitmap peekBmp = EnsureSlideCached(peekIdx);
            if (peekBmp != null) g.DrawImageUnscaled(peekBmp, baseX + dx + (dx > 0 ? -wPx : wPx), baseY);
        }
        else if (shareOpen || closing)
        {
            Bitmap activeBmp = EnsureSlideCached(curSlide);
            if (activeBmp != null) g.DrawImageUnscaled(activeBmp, baseX, baseY);
        }
        else
        {
            RenderLiveSlide(g, curSlide, baseX, slideElapsedSec);
        }

        bool lightChrome = WrappedCardRenderer.IsLightSlide(curSlide, themeIdx);

        // Subtle top scrim so progress bars, Mute & Close stay legible on light/vibrant themes
        float scrimH = Dimensions.DpF(64f);
        Color scrimCol = lightChrome
            ? Color.FromArgb((int)(alpha * 0.14f), 255, 255, 255)
            : Color.FromArgb((int)(alpha * 0.28f), 0, 0, 0);
        using (LinearGradientBrush topScrim = new LinearGradientBrush(
            new RectangleF(0f, -1f, Width, scrimH + 2f),
            scrimCol,
            Color.FromArgb(0, scrimCol),
            LinearGradientMode.Vertical))
        {
            topScrim.WrapMode = WrapMode.TileFlipXY;
            g.FillRectangle(topScrim, 0f, 0f, Width, scrimH);
        }

        // Top progress bars (11 segments, adaptive contrast)
        Color segBgCol = lightChrome
            ? Color.FromArgb((int)(alpha * 0.24f), 28, 46, 58)
            : Color.FromArgb((int)(alpha * 0.34f), 255, 255, 255);
        Color segFgCol = lightChrome
            ? Color.FromArgb(alpha, 28, 46, 58)
            : Color.FromArgb(alpha, 255, 255, 255);
        using (SolidBrush segBg = new SolidBrush(segBgCol))
        using (SolidBrush segFg = new SolidBrush(segFgCol))
        {
            for (int i = 0; i < segRects.Length; i++)
            {
                RectangleF sr = segRects[i];
                Gfx.FillRoundF(g, sr, sr.Height * 0.5f, segBg);
                float fill = i < curSlide ? 1f : (i == curSlide ? Math.Max(0f, Math.Min(1f, autoProgress)) : 0f);
                if (fill > 0.01f)
                    Gfx.FillRoundF(g, new RectangleF(sr.X, sr.Y, Math.Max(sr.Height, sr.Width * fill), sr.Height), sr.Height * 0.5f, segFg);
            }
        }

        // Top-right high-contrast adaptive Mute (with buffering indicator) & Close buttons (no hover scaling)
        if (hasSoundtrack)
        {
            bool showLoader = soundtrackLoading && !soundtrackMuted && !userPaused;
            DrawAdaptiveIconBtn(g, muteRect, soundtrackMuted ? IK.Mute : IK.Volume, hoverZone == 7, pressedZone == 7,
                Dimensions.DpF(17f), alpha, lightChrome, showLoader, loadingPhaseSec);
        }
        DrawAdaptiveIconBtn(g, closeRect, IK.Close, hoverZone == 1, pressedZone == 1,
            Dimensions.DpF(18f), alpha, lightChrome, false, 0.0);

        // Adaptive bottom Share button (full-width on Summary slide, compact pill on others)
        WrappedCardRenderer.SlidePalette curPal = WrappedCardRenderer.ResolvePalette(snapshot, curSlide, themeIdx);
        bool isSum = (curSlide == WrappedCardRenderer.SlideCount - 1);
        RectangleF sBtnR = shareBtnRect;
        Color sBg = M3Buttons.ApplyStateLayer(
            Color.FromArgb(alpha, curPal.PillBg.R, curPal.PillBg.G, curPal.PillBg.B),
            curPal.PillFg, hoverZone == 9 ? 1f : 0f, pressedZone == 9 ? 1f : 0f);
        Color sFg = Color.FromArgb(alpha, curPal.PillFg.R, curPal.PillFg.G, curPal.PillFg.B);
        using (SolidBrush sb = new SolidBrush(sBg))
            Gfx.FillRoundF(g, sBtnR, sBtnR.Height * 0.5f, sb);
        string sLbl = isSum ? "Share your summary" : "Share";
        float sIco = Dimensions.DpF(16f);
        float sGap = Dimensions.DpF(7f);
        float sTw = Txt.MeasureExact(sLbl, Theme.SmallBold);
        float sStartX = sBtnR.X + (sBtnR.Width - (sIco + sGap + sTw)) * 0.5f;
        Ico.Draw(g, IK.Share, new RectangleF(sStartX, sBtnR.Y + (sBtnR.Height - sIco) * 0.5f, sIco, sIco), sFg);
        Txt.Draw(g, sLbl, Theme.SmallBold, sFg, new RectangleF(sStartX + sIco + sGap, sBtnR.Y, sTw + 4f, sBtnR.Height), 0);

        // Center tap Pause / Play indicator flash (fade-in/fade-out, subtle)
        if (flashAnim > 0.005f && flashAnim < 0.999f)
        {
            float fa = flashAnim < 0.35f ? (flashAnim / 0.35f) : Math.Max(0f, 1f - (flashAnim - 0.35f) / 0.65f);
            float fSz = Dimensions.DpF(64f);
            RectangleF fRect = new RectangleF((Width - fSz) * 0.5f, (Height - fSz) * 0.5f, fSz, fSz);
            using (SolidBrush fb = new SolidBrush(Color.FromArgb((int)(fa * 145f), 12, 14, 20)))
                g.FillEllipse(fb, fRect);
            float fiSz = Dimensions.DpF(28f);
            Ico.Draw(g, flashIsPause ? IK.Pause : IK.Play,
                new RectangleF(fRect.X + (fRect.Width - fiSz) * 0.5f, fRect.Y + (fRect.Height - fiSz) * 0.5f, fiSz, fiSz),
                Color.FromArgb((int)(fa * 255f), 255, 255, 255));
        }

        // In-app Share bottom sheet
        if (shareOpen || shareAnim > 0.01f)
            PaintShareSheet(g, alpha);

        // Inline confirmation toast
        if (toastUntilUtc > DateTime.UtcNow && !string.IsNullOrEmpty(toastText))
        {
            float tw = Math.Max(Dimensions.DpF(120f), Txt.MeasureExact(toastText, Theme.SmallBold) + Dimensions.DpF(30f));
            float th = Dimensions.DpF(32f);
            float ty = (shareOpen && shareAnim > 0.2f)
                ? Math.Max(Dimensions.DpF(58f), shareDialogRect.Top - th - Dimensions.DpF(12f))
                : (Height - th - Dimensions.DpF(70f));
            RectangleF tr = new RectangleF((Width - tw) * 0.5f, ty, tw, th);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(235, 18, 20, 26)))
                Gfx.FillRoundF(g, tr, th * 0.5f, tb);
            Txt.Draw(g, toastText, Theme.SmallBold, Color.White, tr, 1);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        float rawT = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(235f * rawT));
        if (snapshot == null) return;

        ComputeLayout();
        float sc = 0.96f + 0.04f * rawT;
        float px = Width * 0.5f;
        float py = Height * 0.5f;

        GraphicsState st = g.Save();
        if (Math.Abs(sc - 1f) > 0.001f)
        {
            g.TranslateTransform(px, py);
            g.ScaleTransform(sc, sc);
            g.TranslateTransform(-px, -py);
        }
        PaintStage(g, rawT);
        g.Restore(st);
    }
}
