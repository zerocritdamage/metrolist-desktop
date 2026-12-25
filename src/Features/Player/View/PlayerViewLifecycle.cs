using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;

partial class PlayerView
{
    void ClearCachedBackdrop()
    {
        Anim.Cancel(Anim.K(this, "bgfade"));
        bgFadeT = 1f;
        if (prevBg != null) { ArtLoader.EnqueueDispose(prevBg); prevBg = null; }
        if (prevBlurBg != null) { ArtLoader.EnqueueDispose(prevBlurBg); prevBlurBg = null; }
        CancelArtCrossfade();
        if (cachedBlurBg != null) { ArtLoader.EnqueueDispose(cachedBlurBg); cachedBlurBg = null; cachedBlurSrc = null; }
        if (bg != null) { ArtLoader.EnqueueDispose(bg); bg = null; bgKey = ""; }
        gpuDirectBgKey = "";
        if (bgWithScrim != null) { ArtLoader.EnqueueDispose(bgWithScrim); bgWithScrim = null; }
        FreeScrimHBitmaps();
        bgWithScrimKey = "";
        if (lyricLayer != null) { ArtLoader.EnqueueDispose(lyricLayer); lyricLayer = null; }
        if (intervalRingBmp != null) { ArtLoader.EnqueueDispose(intervalRingBmp); intervalRingBmp = null; intervalRingGen++; }
        Gfx.DeleteHBitmap(ref lyricLayerHbm);
        lyricLayerHbmDirty = true;
        lyricLayerValid = false;
        lyricLayerSig = "";
        lyricLayerGen++;
        gpuChromeSig = "";
        gpuChromeGen++;
        gpuSliderSig = "";
        gpuSliderGen++;
        gpuTopBarSig = "";
        gpuTopBarGen++;
        gpuInfoSig = "";
        gpuInfoGen++;
        gpuTransportSig = "";
        gpuTransportGen++;
        gpuBottomSig = "";
        gpuBottomGen++;
        gpuVinylSig = "";
        gpuVinylGen++;
        if (gpuChromeLayer != null) { gpuChromeLayer.Dispose(); gpuChromeLayer = null; }
        if (gpuSliderLayer != null) { gpuSliderLayer.Dispose(); gpuSliderLayer = null; }
        if (gpuTopBarLayer != null) { gpuTopBarLayer.Dispose(); gpuTopBarLayer = null; }
        if (gpuInfoLayer != null) { gpuInfoLayer.Dispose(); gpuInfoLayer = null; }
        if (gpuTransportLayer != null) { gpuTransportLayer.Dispose(); gpuTransportLayer = null; }
        if (gpuBottomLayer != null) { gpuBottomLayer.Dispose(); gpuBottomLayer = null; }
        if (gpuVinylLayer != null) { gpuVinylLayer.Dispose(); gpuVinylLayer = null; }
        if (gpuPresenter != null) gpuPresenter.ReleaseTextures();
    }

    public void TrimBackdropCaches(bool force)
    {
        if (force || !Visible)
        {
            ClearCachedBackdrop();
            lyricMaskBuf = null;
        }
    }

    void SyncChromeAnimStateIfNeeded()
    {
        if (botStateSynced) return;
        bool[] botActStates = new bool[]
        {
            false,
            !string.IsNullOrEmpty(SleepTimerLabel),
            ShuffleOn,
            ShowInlineLyrics,
            RepeatMode != 0
        };
        float botHalfH = Dimensions.DpF(20f), botInnerRest = Dimensions.DpF(5f);
        for (int i = 0; i < 5; i++)
        {
            botActAnim[i] = botActStates[i] ? 1f : 0f;
            vBotActAnim[i] = 0f;
            botCornerL[i] = botActStates[i] ? botHalfH : (i == 0 ? botHalfH : botInnerRest);
            botCornerR[i] = botActStates[i] ? botHalfH : (i == 4 ? botHalfH : botInnerRest);
            vBotCornerL[i] = 0f;
            vBotCornerR[i] = 0f;
        }
        likeActiveAnim = IsLiked ? 1f : 0f;
        vLikeActiveAnim = 0f;
        float pausedCorner = playPillRect.Height > 0 ? playPillRect.Height / 2f : Dimensions.DpF(32f);
        float playingCorner = Dimensions.DpF(20f);
        playCornerAnim = IsPlaying ? playingCorner : pausedCorner;
        vPlayCornerAnim = 0f;
        lyricsAnim = ShowInlineLyrics ? 1f : 0f;
        vLyricsAnim = 0f;
        fullscreenAnim = (ShowInlineLyrics && FullscreenLyrics) ? 1f : 0f;
        vFullscreenAnim = 0f;
        botStateSynced = true;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
        {
            SyncChromeAnimStateIfNeeded();
            Anim.Wake();
        }
        if (!Visible)
        {
            HideInAppSearchInputs();
            lyrPickGen++;
            lyrPickSearching = false;
            lyrPickPreviewCache.Clear();
            overlaySearchPaintAccum = 0f;
            overlayMode = 0;
            pressedBotBtn = -1;
            botPressInside = false;
            pressedSplitBtn = 0;
            pressedTransportBtn = 0;
            botStateSynced = false;
            lyricsAnim = ShowInlineLyrics ? 1f : 0f;
            vLyricsAnim = 0f;
            fullscreenAnim = (ShowInlineLyrics && FullscreenLyrics) ? 1f : 0f;
            vFullscreenAnim = 0f;
            ClearCachedBackdrop();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lyrSheetDrag.Cancel(this);
            Anim.Cancel(Anim.K(this, "bgfade"));
            Anim.Cancel(Anim.K(this, "artfade"));
            lyrPickGen++;
            if (frameSub != null) Anim.Unsubscribe(frameSub);
            if (lyricHoldTimer != null) lyricHoldTimer.Dispose();
            if (tbLyrSearchTitle != null) { tbLyrSearchTitle.Dispose(); tbLyrSearchTitle = null; }
            if (tbLyrSearchArtist != null) { tbLyrSearchArtist.Dispose(); tbLyrSearchArtist = null; }
            if (cachedBlurBg != null) { cachedBlurBg.Dispose(); cachedBlurBg = null; }
            if (prevBlurBg != null) { prevBlurBg.Dispose(); prevBlurBg = null; }
            if (lyricLayer != null) { lyricLayer.Dispose(); lyricLayer = null; }
            if (intervalRingBmp != null) { intervalRingBmp.Dispose(); intervalRingBmp = null; }
            if (prevArtSnap != null) { prevArtSnap.Dispose(); prevArtSnap = null; }
            if (prevBg != null) { prevBg.Dispose(); prevBg = null; }
            if (bgWithScrim != null) { bgWithScrim.Dispose(); bgWithScrim = null; }
            if (bg != null) bg.Dispose();
            if (gpuChromeLayer != null) { gpuChromeLayer.Dispose(); gpuChromeLayer = null; }
            if (gpuSliderLayer != null) { gpuSliderLayer.Dispose(); gpuSliderLayer = null; }
            if (gpuTopBarLayer != null) { gpuTopBarLayer.Dispose(); gpuTopBarLayer = null; }
            if (gpuInfoLayer != null) { gpuInfoLayer.Dispose(); gpuInfoLayer = null; }
            if (gpuTransportLayer != null) { gpuTransportLayer.Dispose(); gpuTransportLayer = null; }
            if (gpuBottomLayer != null) { gpuBottomLayer.Dispose(); gpuBottomLayer = null; }
            if (gpuVinylLayer != null) { gpuVinylLayer.Dispose(); gpuVinylLayer = null; }
            if (gpuPresenter != null) { gpuPresenter.Dispose(); gpuPresenter = null; }
        }
        Gfx.DeleteHBitmap(ref lyricLayerHbm);
        FreeScrimHBitmaps();
        base.Dispose(disposing);
    }

    bool CanUseGpuPresent()
    {
        return Direct2DEngine.IsActive && !Direct2DPresenter.IsInContentionBackoff &&
               !IsDisposed && IsHandleCreated && Visible &&
               Width >= 10 && Height >= 10 && overlayMode != 7 && !DesignMode;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x000F && CanUseGpuPresent())
        {
            if (TryPaintGpu())
            {
                Direct2DPresenter.ValidateWindow(Handle);
                m.Result = IntPtr.Zero;
                return;
            }
        }
        base.WndProc(ref m);
    }

    public void SetLyrics(List<LyricLine> lines, bool synced, string status)
    {
        Lines = lines ?? new List<LyricLine>();
        bool realSync = synced && LyricsService.HasRealSyncTimestamps(Lines);
        Synced = realSync;
        Status = status ?? "";
        wordLayoutCache.Clear();
        ver++;
        cur = -1;
        exitWordLineIdx = -1;
        exitWordUntil = DateTime.MinValue;
        gapAnimAfterIdx = -2;
        gapAnimOpen = 0f;
        scrollY = 0f;
        vScrollY = 0f;
        userOffset = 0f;
        autoScrollEnabled = realSync;
        showOffsetEditor = false;
        draggingOffsetSlider = false;
        draggingLyrics = false;
        lyricDragMoved = false;
        hoverResync = false;
        selectedLyricLines.Clear();
        resyncBtnRect = Rectangle.Empty;
        lyricLayerSig = "";
        lyricLayerValid = false;
        lastLyricLayerBuildMs = 0;
        lyrTransPaintAccum = 0f;
        lyrTransPendingFinal = false;
        lyricAnimPaintAccum = 0f;
        lyricAnimPendingFinal = false;

        int n = Lines.Count;
        lineScaleAnim = new float[n];
        lineAlphaAnim = new float[n];
        lineStaggerY = new float[n];
        lineLiftAnim = new float[n];

        if (realSync && n > 0)
        {
            double adj = pos + 0.12 + (LyricsOffsetMs / 1000.0);
            int nc = -1;
            for (int i = 0; i < n; i++)
            {
                if (Lines[i].T <= adj) nc = i; else break;
            }
            cur = nc;
        }

        for (int i = 0; i < n; i++)
        {
            bool isAct = realSync && i == cur;
            lineScaleAnim[i] = isAct ? 1.0f : (realSync ? 0.93f : 1.0f);
            lineAlphaAnim[i] = isAct ? 1.0f : (realSync ? 0.35f : 1.0f);
            lineStaggerY[i] = 0f;
            lineLiftAnim[i] = isAct ? 1.0f : 0f;
        }

        hasMultiSinger = false;
        string firstAgent = null;
        for (int i = 0; i < Lines.Count; i++)
        {
            string ag = Lines[i].Agent;
            if (!string.IsNullOrEmpty(ag))
            {
                if (string.Equals(ag, "v2", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ag, "v1000", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ag, "v3", StringComparison.OrdinalIgnoreCase))
                {
                    hasMultiSinger = true;
                    break;
                }
                if (firstAgent == null) firstAgent = ag;
                else if (!string.Equals(firstAgent, ag, StringComparison.OrdinalIgnoreCase))
                {
                    hasMultiSinger = true;
                    break;
                }
            }
        }
        PremeasureLyrics();
        Anim.Wake();
        Invalidate();
    }

    public void RomUpdated()
    {
        wordLayoutCache.Clear();
        ver++;
        lyricLayerSig = "";
        lyricLayerValid = false;
        PremeasureLyrics();
        Invalidate();
    }

    public void ForceBgRefresh()
    {
        bgKey = "";
        gpuDirectBgKey = "";
        cachedBlurSrc = null;
        lastLyricLayerBuildMs = 0;
        if (art == null && prevArtSnap != null && artFadeT < 0.01f)
            StartArtCrossfade();
        Invalidate();
    }

    public void Tick(double position)
    {
        double curEst = SmoothPos();
        if (!IsPlaying || Math.Abs(position - curEst) > 0.35 || position < curEst - 0.15)
            smoothPos = position;
        else
            smoothPos = curEst + (position - curEst) * 0.25;
        smoothPosLastClockSec = clock.Elapsed.TotalSeconds;
        pos = position;
        if (!Visible || Occluded) return;
        bool sliderWaveActive = IsPlaying && Theme.SliderStyle == 1 && !sliderRect.IsEmpty && overlayMode == 0;
        bool vinylSpinWake = ArtLoader.DisableImages && IsPlaying && !artRect.IsEmpty && overlayMode == 0;
        if (sliderWaveActive || vinylSpinWake || IsLyricsVisible() || IsLyricsLoading()) Anim.Wake();
        bool timeChanged = TimeCur != lastPaintedTimeCur || TimeTot != lastPaintedTimeTot;
        double pxThresh = sliderRect.Width > 16 ? (1.0 / sliderRect.Width) : 0.002;
        bool sliderDirty = timeChanged || (!sliderWaveActive && Math.Abs(Progress - lastPaintedSliderProg) >= pxThresh);
        if (overlayMode == 0 && !sliderRect.IsEmpty && sliderDirty)
        {
            Rectangle dirty = Rectangle.Union(
                new Rectangle(sliderRect.X - 8, sliderRect.Y - 12, sliderRect.Width + 16, 64),
                Rectangle.Union(timeCurRect, timeTotRect));
            Invalidate(dirty);
        }
        if (!Synced) return;
        double adj = pos + 0.12 + (LyricsOffsetMs / 1000.0);
        int nc = -1;
        for (int i = 0; i < Lines.Count; i++)
        {
            if (Lines[i].T <= adj) nc = i; else break;
        }
        if (!draggingLyrics && nc != cur)
        {
            int prevCur = cur;
            if (prevCur >= 0 && prevCur < Lines.Count && Lines[prevCur].Words != null && Lines[prevCur].Words.Count > 0)
            {
                exitWordLineIdx = prevCur;
                exitWordStartAdj = pos + (LyricsOffsetMs / 1000.0);
                exitWordUntil = DateTime.Now.AddMilliseconds(250);
            }
            cur = nc;
            if (!draggingSeek && Math.Abs(nc - prevCur) <= 3 && nc >= 0 && prevCur >= 0 && lineStaggerY.Length == Lines.Count && autoScrollEnabled)
            {
                // Upstream LyricsScrollAnimation.kt wave cascade: active line moves first, surrounding lines follow with staggered spring lag
                float jumpPx = Math.Abs(nc < ts.Length && prevCur < ts.Length ? (ts[nc] - ts[prevCur]) : 48f);
                float baseStep = Math.Max(6f, Math.Min(18f, jumpPx * 0.24f));
                int dir = nc > prevCur ? 1 : -1;
                for (int i = 0; i < Lines.Count; i++)
                {
                    int d = i - nc;
                    if (dir > 0 && d > 0 && d <= 8)
                    {
                        float staggerPx = Math.Min(54f, d * baseStep);
                        lineStaggerY[i] = Math.Max(-54f, Math.Min(54f, lineStaggerY[i] + staggerPx));
                    }
                    else if (dir < 0 && d < 0 && d >= -8)
                    {
                        float staggerPx = Math.Max(-54f, d * baseStep);
                        lineStaggerY[i] = Math.Max(-54f, Math.Min(54f, lineStaggerY[i] + staggerPx));
                    }
                }
            }
            if (overlayMode == 0 && IsLyricsVisible()) Invalidate(lyricRect);
        }
    }

    bool StepFrame(float dt)
    {
        if (IsDisposed || !IsHandleCreated || !Visible || Occluded) return false;
        if (dt <= 0f) dt = 0.016f;
        if (dt > 0.032f) dt = 0.032f;

        const float springDamp = 0.60f;
        const float springOmega = 22.3607f;
        const float fastSpatialDamp = 0.60f;
        const float fastSpatialOmega = 28.2843f;
        const float cornerSpatialDamp = 0.65f;
        const float effectsDamp = 1.0f;
        const float effectsOmega = 24.4949f;
        const float hoverOmega = 35.0f;

        // Horizontal transport spring weights matching upstream PlayerControls.kt
        SyncChromeAnimStateIfNeeded();
        int activePress = pressedTransportBtn;
        if (activePress == 0 && DateTime.Now < transportPressHoldUntil)
            activePress = lastPressedTransportBtn;
        float targetPrev = activePress == 1 ? 0.90f : (activePress == 2 ? 0.40f : (activePress == 3 ? 0.50f : 0.60f));
        float targetPlay = activePress == 2 ? 2.20f : (activePress == 1 || activePress == 3 ? 1.30f : 1.90f);
        float targetNext = activePress == 3 ? 0.90f : (activePress == 2 ? 0.40f : (activePress == 1 ? 0.50f : 0.60f));

        bool trChanged = false;
        trChanged |= Anim.SpringStep(ref wPrevAnim, ref vPrevAnim, targetPrev, springDamp, springOmega, dt, 0.002f);
        trChanged |= Anim.SpringStep(ref wPlayAnim, ref vPlayAnim, targetPlay, springDamp, springOmega, dt, 0.002f);
        trChanged |= Anim.SpringStep(ref wNextAnim, ref vNextAnim, targetNext, springDamp, springOmega, dt, 0.002f);
        float pausedCorner = playPillRect.Height > 0 ? playPillRect.Height / 2f : Dimensions.DpF(32f);
        float playingCorner = Dimensions.DpF(20f);
        trChanged |= Anim.SpringStep(ref playCornerAnim, ref vPlayCornerAnim, IsPlaying ? playingCorner : pausedCorner, 0.68f, springOmega, dt, 0.05f);

        // Split [ Share | Heart ] / [ Fullscreen | ... ] connected M3 Expressive press, corner morph & color fade
        bool leftHeld = pressedSplitBtn == 1 || (pressedSplitBtn == 0 && lastSplitPressed == 1 && DateTime.Now < splitPressHoldUntil);
        bool rightHeld = pressedSplitBtn == 2 || (pressedSplitBtn == 0 && lastSplitPressed == 2 && DateTime.Now < splitPressHoldUntil);
        bool splitChanged = false;
        splitChanged |= Anim.SpringStep(ref splitLeftPressAnim, ref vSplitLeftPressAnim, leftHeld ? 1f : 0f, fastSpatialDamp, fastSpatialOmega, dt, 0.002f);
        splitChanged |= Anim.SpringStep(ref splitRightPressAnim, ref vSplitRightPressAnim, rightHeld ? 1f : 0f, fastSpatialDamp, fastSpatialOmega, dt, 0.002f);
        splitChanged |= Anim.SpringStep(ref splitLeftCornerR, ref vSplitLeftCornerR, leftHeld ? Dimensions.DpF(2.5f) : Dimensions.DpF(5f), cornerSpatialDamp, fastSpatialOmega, dt, 0.04f);
        splitChanged |= Anim.SpringStep(ref splitRightCornerL, ref vSplitRightCornerL, rightHeld ? Dimensions.DpF(2.5f) : Dimensions.DpF(5f), cornerSpatialDamp, fastSpatialOmega, dt, 0.04f);
        splitChanged |= Anim.SpringStep(ref likeActiveAnim, ref vLikeActiveAnim, IsLiked ? 1f : 0f, effectsDamp, effectsOmega, dt, 0.003f);
        splitChanged |= Anim.SpringStep(ref splitHoverAnim[0], ref vSplitHoverAnim[0], (overlayMode == 0 && (hoverBtn == 13 || hoverBtn == 23)) ? 1f : 0f, effectsDamp, hoverOmega, dt, 0.005f);
        splitChanged |= Anim.SpringStep(ref splitHoverAnim[1], ref vSplitHoverAnim[1], (overlayMode == 0 && (hoverBtn == 15 || hoverBtn == 28)) ? 1f : 0f, effectsDamp, hoverOmega, dt, 0.005f);

        // Bottom 5 connected buttons: zero-sum neighbor compression, corner morphing & active pill fade
        bool[] botActStates = new bool[]
        {
            false,
            !string.IsNullOrEmpty(SleepTimerLabel),
            ShuffleOn,
            ShowInlineLyrics,
            RepeatMode != 0
        };
        float botHalfH = Dimensions.DpF(20f), botInnerRest = Dimensions.DpF(5f), botInnerPress = Dimensions.DpF(3f);
        bool botChanged = false;
        for (int i = 0; i < 5; i++)
        {
            bool held = (pressedBotBtn == i && botPressInside) ||
                        (pressedBotBtn < 0 && lastPressedBotBtn == i && DateTime.Now < botPressHoldUntil);
            botChanged |= Anim.SpringStep(ref botPressAnim[i], ref vBotPressAnim[i], held ? 1f : 0f, fastSpatialDamp, fastSpatialOmega, dt, 0.002f);
            float targetL = held ? (i == 0 ? botHalfH : botInnerPress) : (botActStates[i] ? botHalfH : (i == 0 ? botHalfH : botInnerRest));
            float targetR = held ? (i == 4 ? botHalfH : botInnerPress) : (botActStates[i] ? botHalfH : (i == 4 ? botHalfH : botInnerRest));
            botChanged |= Anim.SpringStep(ref botCornerL[i], ref vBotCornerL[i], targetL, cornerSpatialDamp, fastSpatialOmega, dt, 0.04f);
            botChanged |= Anim.SpringStep(ref botCornerR[i], ref vBotCornerR[i], targetR, cornerSpatialDamp, fastSpatialOmega, dt, 0.04f);
            botChanged |= Anim.SpringStep(ref botActAnim[i], ref vBotActAnim[i], botActStates[i] ? 1f : 0f, effectsDamp, effectsOmega, dt, 0.003f);
            botChanged |= Anim.SpringStep(ref botHoverAnim[i], ref vBotHoverAnim[i], (overlayMode == 0 && hoverBotIdx == i) ? 1f : 0f, effectsDamp, hoverOmega, dt, 0.005f);
        }

        bool seekOverlayActive = seekOverlayDelta != 0;
        if (seekOverlayActive && DateTime.Now >= seekOverlayUntil)
        {
            seekOverlayDelta = 0;
            seekOverlayActive = false;
            Invalidate(artRect);
        }
        bool sliderWaveActive = IsPlaying && Theme.SliderStyle == 1 && !sliderRect.IsEmpty && overlayMode == 0;
        if (sliderWaveActive)
        {
            sliderWaveAccum += dt;
            float sStep = Anim.EcoMode ? 0.060f : 0.040f;
            if (sliderWaveAccum >= sStep)
            {
                sliderWaveAccum = 0f;
                Invalidate(new Rectangle(sliderRect.X - 6, sliderRect.Y - 8, sliderRect.Width + 12, sliderRect.Height + 16));
            }
        }
        else
        {
            sliderWaveAccum = 0f;
        }

        bool lyrTransChanged = false;
        lyrTransChanged |= Anim.SpringStep(ref lyricsAnim, ref vLyricsAnim, ShowInlineLyrics ? 1f : 0f, 0.94f, 14.5f, dt, 0.002f);
        lyrTransChanged |= Anim.SpringStep(ref fullscreenAnim, ref vFullscreenAnim, (ShowInlineLyrics && FullscreenLyrics) ? 1f : 0f, 0.94f, 14.5f, dt, 0.002f);
        bool chromeChanged = trChanged || splitChanged || botChanged || lyrTransChanged;
        if (chromeChanged)
        {
            lyrTransPendingFinal = true;
            lyrTransPaintAccum += dt;
            float ltStep = Anim.EcoMode ? 0.033f : 0.016f;
            if (lyrTransPaintAccum >= ltStep)
            {
                lyrTransPaintAccum = 0f;
                lyrTransPendingFinal = false;
                if (lyrTransChanged)
                {
                    Invalidate();
                }
                else
                {
                    Rectangle dirtyChrome = Rectangle.Empty;
                    if (trChanged && !playPillRect.IsEmpty)
                        dirtyChrome = new Rectangle(0, playPillRect.Y - 8, Width, playPillRect.Height + 16);
                    if (splitChanged && !splitRightRect.IsEmpty)
                    {
                        Rectangle sr = new Rectangle(0, splitRightRect.Y - 8, Width, splitRightRect.Height + 16);
                        dirtyChrome = dirtyChrome.IsEmpty ? sr : Rectangle.Union(dirtyChrome, sr);
                    }
                    if (botChanged && !queueOpenBtnRect.IsEmpty)
                    {
                        Rectangle br = new Rectangle(0, queueOpenBtnRect.Y - 8, Width, queueOpenBtnRect.Height + 16);
                        dirtyChrome = dirtyChrome.IsEmpty ? br : Rectangle.Union(dirtyChrome, br);
                    }
                    if (!dirtyChrome.IsEmpty) Invalidate(dirtyChrome);
                    else Invalidate();
                }
            }
        }
        else if (lyrTransPendingFinal)
        {
            lyrTransPendingFinal = false;
            lyrTransPaintAccum = 0f;
            Invalidate();
        }

        bool wordExitActive = exitWordLineIdx >= 0 && DateTime.Now < exitWordUntil;
        if (!wordExitActive && exitWordLineIdx >= 0) exitWordLineIdx = -1;
        bool wordLyricActive = false;
        if (IsLyricsVisible() && (IsLyricsLoading() || Lines.Count > 0) && !lyricRect.IsEmpty && overlayMode == 0)
        {
            if (IsLyricsLoading() || wordExitActive || (Synced && IsPlaying && (HasActiveWordSyncedLine() || HasActiveIntervalRing())))
            {
                wordLyricActive = true;
                wordLyricAccum += dt;
                float wStep = Anim.EcoMode ? 0.033f : 0.016f;
                if (wordLyricAccum >= wStep)
                {
                    wordLyricAccum = 0f;
                    Invalidate(lyricRect);
                }
            }
            else
            {
                wordLyricAccum = 0f;
            }
        }
        else
        {
            wordLyricAccum = 0f;
        }

        bool changed = false;
        if (overlayMode == 0 && IsLyricsVisible() && Lines.Count > 0 && ts.Length == Lines.Count)
        {
            int nLines = Lines.Count;
            int gAfter;
            double gStart, gEnd, gNext;
            double nowAdjStep = SmoothPos() + (LyricsOffsetMs / 1000.0);
            bool inGap = TryGetActiveIntervalGap(nowAdjStep, out gAfter, out gStart, out gEnd, out gNext);
            float targetGapOpen = (inGap && nowAdjStep < gNext - 0.12) ? 1f : 0f;
            if (inGap) gapAnimAfterIdx = gAfter;
            float gapRate = 1f - (float)Math.Exp(-dt * 9.5f);
            if (Math.Abs(gapAnimOpen - targetGapOpen) > 0.003f)
            {
                gapAnimOpen += (targetGapOpen - gapAnimOpen) * gapRate;
                changed = true;
            }
            else
            {
                gapAnimOpen = targetGapOpen;
            }
            if (gapAnimOpen <= 0.003f && !inGap)
            {
                gapAnimOpen = 0f;
                gapAnimAfterIdx = -2;
            }

            if (lineScaleAnim.Length != nLines || lineLiftAnim.Length != nLines)
            {
                lineScaleAnim = new float[nLines];
                lineAlphaAnim = new float[nLines];
                lineStaggerY = new float[nLines];
                lineLiftAnim = new float[nLines];
                for (int i = 0; i < nLines; i++)
                {
                    bool initAct = Synced && !inGap && i == cur;
                    lineScaleAnim[i] = Synced ? (initAct ? 1.0f : 0.93f) : 1.0f;
                    lineAlphaAnim[i] = Synced ? (initAct ? 1.0f : 0.42f) : 1.0f;
                    lineLiftAnim[i] = initAct ? 1.0f : 0.0f;
                }
            }
            float lerpRate = 1f - (float)Math.Exp(-dt * 11.5f);
            float alphaInRate = 1f - (float)Math.Exp(-dt * 12.0f);
            float alphaOutRate = 1f - (float)Math.Exp(-dt * 5.2f);
            float liftRate = 1f - (float)Math.Exp(-dt * 7.5f);
            int activeMin = (Synced && cur >= 0) ? Math.Max(0, cur - 14) : 0;
            int activeMax = (Synced && cur >= 0) ? Math.Min(nLines - 1, cur + 14) : (nLines - 1);
            for (int i = 0; i < nLines; i++)
            {
                bool act = Synced && !inGap && i == cur;
                int dist = (Synced && cur >= 0) ? Math.Abs(i - cur) : 0;
                float tScale = (!Synced || !autoScrollEnabled || selectedLyricLines.Count > 0) ? 1.0f
                    : (act ? 1.0f : (dist <= 1 ? 0.97f : (dist <= 3 ? 0.93f : (dist == 4 ? 0.90f : 0.85f))));
                float tAlpha = !Synced ? 1.0f : (act ? 1.0f : 0.42f);
                float tLift = act ? 1.0f : 0.0f;

                if (i < activeMin || i > activeMax)
                {
                    lineScaleAnim[i] = tScale;
                    lineAlphaAnim[i] = tAlpha;
                    lineLiftAnim[i] = tLift;
                    lineStaggerY[i] = 0f;
                    continue;
                }

                if (Math.Abs(lineScaleAnim[i] - tScale) > 0.002f)
                {
                    lineScaleAnim[i] += (tScale - lineScaleAnim[i]) * lerpRate;
                    changed = true;
                }
                else lineScaleAnim[i] = tScale;

                if (Math.Abs(lineAlphaAnim[i] - tAlpha) > 0.004f)
                {
                    float aRate = tAlpha < lineAlphaAnim[i] ? alphaOutRate : alphaInRate;
                    lineAlphaAnim[i] += (tAlpha - lineAlphaAnim[i]) * aRate;
                    changed = true;
                }
                else lineAlphaAnim[i] = tAlpha;

                if (Math.Abs(lineLiftAnim[i] - tLift) > 0.004f)
                {
                    lineLiftAnim[i] += (tLift - lineLiftAnim[i]) * liftRate;
                    changed = true;
                }
                else lineLiftAnim[i] = tLift;

                if (Math.Abs(lineStaggerY[i]) > 0.2f)
                {
                    float stRate = 1f - (float)Math.Exp(-dt * Math.Max(4.2f, 12.0f - Math.Min(8, dist) * 0.9f));
                    lineStaggerY[i] -= lineStaggerY[i] * stRate;
                    if (Math.Abs(lineStaggerY[i]) <= 0.2f) lineStaggerY[i] = 0f;
                    changed = true;
                }
                else lineStaggerY[i] = 0f;
            }

            if (Synced && !draggingLyrics && autoScrollEnabled)
            {
                if (userOffset != 0f)
                {
                    userOffset *= (float)Math.Exp(-dt * 11f);
                    if (Math.Abs(userOffset) < 0.5f) userOffset = 0f;
                    changed = true;
                }
                changed |= Anim.SpringStep(ref scrollY, ref vScrollY, Target(), 0.78f, 11.5f, dt, 0.25f);
            }
            if (changed)
            {
                lyricAnimPaintAccum += dt;
                float lStep = Anim.EcoMode ? 0.033f : 0.016f;
                if (lyricAnimPaintAccum >= lStep)
                {
                    lyricAnimPaintAccum = 0f;
                    lyricAnimPendingFinal = false;
                    lyricLayerValid = false;
                    Invalidate(lyricRect);
                }
                else
                {
                    lyricAnimPendingFinal = true;
                }
            }
            else if (lyricAnimPendingFinal)
            {
                lyricAnimPendingFinal = false;
                lyricAnimPaintAccum = 0f;
                lyricLayerValid = false;
                Invalidate(lyricRect);
            }
            else
            {
                lyricAnimPaintAccum = 0f;
            }
        }

        bool overlaySearchBusy = (overlayMode == 8 && lyrPickSearching) ||
                                 ((overlayMode == 7 || overlayMode == 8) && modalAnim < 0.999f);
        if (overlayMode == 8 && lyrPickSearching)
        {
            overlaySearchPaintAccum += dt;
            float ovStep = lyrPickGroups.Count == 0
                ? (Anim.EcoMode ? 0.050f : 0.033f)
                : (Anim.EcoMode ? 0.033f : 0.016f);
            if (overlaySearchPaintAccum >= ovStep)
            {
                overlaySearchPaintAccum = 0f;
                if (!modalCardRect.IsEmpty) Invalidate(modalCardRect);
                else Invalidate();
            }
        }
        else
        {
            overlaySearchPaintAccum = 0f;
            if (overlaySearchBusy)
            {
                if (!modalCardRect.IsEmpty) Invalidate(modalCardRect);
                else Invalidate();
            }
        }

        bool vinylActive = false;
        if (ArtLoader.DisableImages && !artRect.IsEmpty && overlayMode == 0)
        {
            float targetSpd = IsPlaying ? 36f : 0f;
            float prevSpd = vinylSpeed;
            float spdLerp = 1f - (float)Math.Exp(-dt * 5.5f);
            vinylSpeed += (targetSpd - vinylSpeed) * spdLerp;
            if (!IsPlaying && vinylSpeed < 0.15f)
            {
                vinylSpeed = 0f;
                if (prevSpd >= 0.15f)
                    Invalidate(Rectangle.Inflate(artRect, 4, 4));
            }
            if (vinylSpeed > 0.15f)
            {
                vinylActive = true;
                vinylAngle = (vinylAngle + vinylSpeed * dt) % 360f;
                vinylPulsePhase += dt * (vinylSpeed / 36f);
                vinylPaintAccum += dt;
                float vStep = Anim.EcoMode ? 0.040f : 0.024f;
                if (vinylPaintAccum >= vStep)
                {
                    vinylPaintAccum = 0f;
                    Invalidate(Rectangle.Inflate(artRect, 4, 4));
                }
            }
            else
            {
                vinylPaintAccum = 0f;
            }
        }
        else
        {
            vinylSpeed = 0f;
            vinylPaintAccum = 0f;
        }

        bool holdPending = pressedTransportBtn != 0 || DateTime.Now < transportPressHoldUntil ||
                           pressedSplitBtn != 0 || DateTime.Now < splitPressHoldUntil ||
                           pressedBotBtn >= 0 || DateTime.Now < botPressHoldUntil;
        bool needAnim = chromeChanged || changed || wordLyricActive || sliderWaveActive ||
                        vinylActive || seekOverlayActive || overlaySearchBusy || holdPending;
        if (needAnim)
            Anim.RequestMediumRate();
        return needAnim;
    }
}
