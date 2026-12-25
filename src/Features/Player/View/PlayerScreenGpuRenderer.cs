using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

// Direct2D GPU backdrop, blur cache, lyrics composition & slider/chrome tile presentation for PlayerView
partial class PlayerView
{
    string BuildPlayerSliderSig(Rectangle sliderBand)
    {
        double curProg = draggingSeek ? dragSeekVal : Progress;
        int progQ = (int)Math.Round(curProg * 4000.0);
        bool waveAnim = IsPlaying && Theme.SliderStyle == 1;
        return string.Concat(
            sliderBand.Width.ToString(), "x", sliderBand.Height.ToString(), "|",
            (sliderRect.X - sliderBand.X).ToString(), ",", (sliderRect.Y - sliderBand.Y).ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.SliderStyle.ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            AccentCol().ToArgb().ToString(), "|", TextCol().ToArgb().ToString(), "|", MutedCol().ToArgb().ToString(), "|",
            IsPlaying ? "1" : "0", draggingSeek ? "1" : "0", "|", progQ.ToString(), "|",
            TimeCur ?? "", "|", TimeTot ?? "", "|",
            waveAnim ? (clock.ElapsedMilliseconds / (Anim.EcoMode ? 60 : 40)).ToString() : "0");
    }

    string BuildPlayerTopBarSig(Rectangle band)
    {
        return string.Concat(
            band.Width.ToString(), "x", band.Height.ToString(), "|", (closeRect.X - band.X).ToString(), ",", (closeRect.Y - band.Y).ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            BgCol().ToArgb().ToString(), "|", SecContCol().ToArgb().ToString(), "|",
            OnSecCol().ToArgb().ToString(), "|", AccentCol().ToArgb().ToString(), "|",
            SleepTimerLabel ?? "", "|", hoverBtn == 10 ? "1" : "0", (hoverBtn == 2 && hoverBotIdx != 1) ? "1" : "0");
    }

    string BuildPlayerVinylSig(Rectangle band)
    {
        float speedNorm = Util.Clamp01(vinylSpeed / 36f);
        int spdQ = (int)Math.Round(speedNorm * 20f);
        float angleNorm = vinylAngle % 360f;
        if (angleNorm < 0f) angleNorm += 360f;
        int angQ = (int)Math.Round(angleNorm * 2f);
        float pulseFrac = (vinylPulsePhase * 0.42f) % 1f;
        if (pulseFrac < 0f) pulseFrac += 1f;
        int pulseQ = spdQ > 0 ? (int)Math.Round(pulseFrac * 40f) : 0;
        return string.Concat(
            band.Width.ToString(), "x", band.Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            BgCol().ToArgb().ToString(), "|", SecContCol().ToArgb().ToString(), "|",
            OnSecCol().ToArgb().ToString(), "|", AccentCol().ToArgb().ToString(), "|",
            OnAccentCol().ToArgb().ToString(), "|", TextCol().ToArgb().ToString(), "|",
            angQ.ToString(), "|", spdQ.ToString(), "|", pulseQ.ToString());
    }

    string BuildPlayerInfoSig(Rectangle band, bool wide, float lt)
    {
        return string.Concat(
            band.Width.ToString(), "x", band.Height.ToString(), "|",
            (titleRect.X - band.X).ToString(), ",", (titleRect.Y - band.Y).ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|", wide ? "1" : "0",
            Theme.PlayerBgStyle.ToString(), Theme.LightMode ? "1" : "0", "|",
            BgCol().ToArgb().ToString(), "|", SecContCol().ToArgb().ToString(), "|", OnSecCol().ToArgb().ToString(), "|",
            AccentCol().ToArgb().ToString(), "|", OnAccentCol().ToArgb().ToString(), "|",
            TextCol().ToArgb().ToString(), "|", MutedCol().ToArgb().ToString(), "|",
            Title ?? "", "|", Artist ?? "", "|", ChannelId ?? "", "|",
            IsLiked ? "1" : "0", FullscreenLyrics ? "1" : "0", "|", hoverArtistIdx.ToString(), "|",
            ((int)Math.Round(lt * 60f)).ToString(), "|", ((int)Math.Round(likeActiveAnim * 40f)).ToString(), "|",
            ((int)Math.Round(splitLeftPressAnim * 40f)).ToString(), ",", ((int)Math.Round(splitRightPressAnim * 40f)).ToString(), "|",
            ((int)Math.Round(splitLeftCornerR * 8f)).ToString(), ",", ((int)Math.Round(splitRightCornerL * 8f)).ToString(), "|",
            ((int)Math.Round(splitHoverAnim[0] * 20f)).ToString(), ",", ((int)Math.Round(splitHoverAnim[1] * 20f)).ToString());
    }

    string BuildPlayerTransportSig(Rectangle band)
    {
        int trHover = (hoverBtn == 16 || hoverBtn == 17 || hoverBtn == 18) ? hoverBtn : -1;
        return string.Concat(
            band.Width.ToString(), "x", band.Height.ToString(), "|",
            (playPillRect.X - band.X).ToString(), ",", (playPillRect.Y - band.Y).ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|", Theme.PlayerBgStyle.ToString(), Theme.LightMode ? "1" : "0", "|",
            BgCol().ToArgb().ToString(), "|", SecContCol().ToArgb().ToString(), "|", OnSecCol().ToArgb().ToString(), "|",
            AccentCol().ToArgb().ToString(), "|", OnAccentCol().ToArgb().ToString(), "|", TextCol().ToArgb().ToString(), "|",
            IsPlaying ? "1" : "0", "|",
            trHover.ToString(), "|",
            ((int)Math.Round(wPrevAnim * 100f)).ToString(), ",", ((int)Math.Round(wPlayAnim * 100f)).ToString(), ",", ((int)Math.Round(wNextAnim * 100f)).ToString(), "|",
            ((int)Math.Round(playCornerAnim * 8f)).ToString());
    }

    string BuildPlayerBottomSig(Rectangle band)
    {
        int voteCount = (ListenTogetherService.IsConnected && ListenTogetherService.EffectiveSongVotingEnabled)
            ? ListenTogetherService.GetPendingVoteCount()
            : 0;
        string botAnimSig = string.Concat(
            ((int)Math.Round(botActAnim[0] * 40f)).ToString(), ",", ((int)Math.Round(botActAnim[1] * 40f)).ToString(), ",",
            ((int)Math.Round(botActAnim[2] * 40f)).ToString(), ",", ((int)Math.Round(botActAnim[3] * 40f)).ToString(), ",",
            ((int)Math.Round(botActAnim[4] * 40f)).ToString(), "|",
            ((int)Math.Round(botHoverAnim[0] * 20f)).ToString(), ",", ((int)Math.Round(botHoverAnim[1] * 20f)).ToString(), ",",
            ((int)Math.Round(botHoverAnim[2] * 20f)).ToString(), ",", ((int)Math.Round(botHoverAnim[3] * 20f)).ToString(), ",",
            ((int)Math.Round(botHoverAnim[4] * 20f)).ToString(), "|",
            ((int)Math.Round(botPressAnim[0] * 40f)).ToString(), ",", ((int)Math.Round(botPressAnim[1] * 40f)).ToString(), ",",
            ((int)Math.Round(botPressAnim[2] * 40f)).ToString(), ",", ((int)Math.Round(botPressAnim[3] * 40f)).ToString(), ",",
            ((int)Math.Round(botPressAnim[4] * 40f)).ToString(), "|",
            ((int)Math.Round(botCornerL[0] * 8f)).ToString(), ",", ((int)Math.Round(botCornerL[1] * 8f)).ToString(), ",",
            ((int)Math.Round(botCornerL[2] * 8f)).ToString(), ",", ((int)Math.Round(botCornerL[3] * 8f)).ToString(), ",",
            ((int)Math.Round(botCornerL[4] * 8f)).ToString(), "|",
            ((int)Math.Round(botCornerR[0] * 8f)).ToString(), ",", ((int)Math.Round(botCornerR[1] * 8f)).ToString(), ",",
            ((int)Math.Round(botCornerR[2] * 8f)).ToString(), ",", ((int)Math.Round(botCornerR[3] * 8f)).ToString(), ",",
            ((int)Math.Round(botCornerR[4] * 8f)).ToString());
        return string.Concat(
            band.Width.ToString(), "x", band.Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|", Theme.PlayerBgStyle.ToString(), Theme.LightMode ? "1" : "0", "|",
            BgCol().ToArgb().ToString(), "|", SecContCol().ToArgb().ToString(), "|", OnSecCol().ToArgb().ToString(), "|",
            AccentCol().ToArgb().ToString(), "|", OnAccentCol().ToArgb().ToString(), "|", TextCol().ToArgb().ToString(), "|",
            ShowInlineLyrics ? "1" : "0", ShuffleOn ? "1" : "0", RepeatMode.ToString(), "|",
            SleepTimerLabel ?? "", "|", voteCount.ToString(), "|",
            (hoverBtn == 14 ? "1" : "0"), ",", hoverBotIdx.ToString(), "|", botAnimSig);
    }

    string BuildPlayerOverlaySig(float lyrAlpha, int seekBadge, bool drawLyricsOverlay)
    {
        DateTime nowUtc = DateTime.Now;
        bool autoScrollVisible = Synced && Lines.Count > 0 && (!autoScrollEnabled || Math.Abs(userOffset) > 4f);
        bool loadingLyricsAnim = drawLyricsOverlay && Lines.Count == 0 && IsLyricsLoading();
        bool dynamicTick = loadingLyricsAnim || (overlayMode == 8 && lyrPickSearching && lyrPickGroups.Count == 0);

        string overlaySig = "0";
        if (overlayMode != 0)
        {
            if (overlayMode == 5)
            {
                overlaySig = string.Concat(
                    "5|", ((int)Math.Round(sheetAnim * 200f)).ToString(), "|", hoverModalBtn.ToString(), "|",
                    lyricsSourcesOpen ? "1" : "0", showOffsetEditor ? "1" : "0", "|",
                    (nowUtc < copiedFeedbackUntil) ? (copiedFeedback ?? "") : "");
            }
            else
            {
                overlaySig = string.Concat(
                    overlayMode.ToString(), "|", ((int)Math.Round(modalAnim * 40f)).ToString(), "|",
                    lyrPickSearching ? "1" : "0", "|", lyrPickLayoutVer.ToString(), "|",
                    lyrPickGroups.Count.ToString(), "|", lyrPickScrollY.ToString(), "|",
                    hoverModalBtn.ToString(), "|", ActiveLyricsProvider ?? "", "|",
                    lyrPickHoverKind.ToString(), ",", lyrPickHoverGroup.ToString(), ",", lyrPickHoverRow.ToString());
            }
        }

        string paletteSig = string.Concat(
            BgCol().ToArgb().ToString(), "|", SurfaceCol().ToArgb().ToString(), "|", SurfaceHighCol().ToArgb().ToString(), "|",
            SecContCol().ToArgb().ToString(), "|", OnSecCol().ToArgb().ToString(), "|",
            AccentCol().ToArgb().ToString(), "|", OnAccentCol().ToArgb().ToString(), "|",
            TextCol().ToArgb().ToString(), "|", MutedCol().ToArgb().ToString(), "|",
            Theme.SurfaceContainerHigh.ToArgb().ToString(), "|", Theme.SecondaryContainer.ToArgb().ToString(), "|", Theme.OnSecondaryContainer.ToArgb().ToString());

        return string.Concat(
            Width.ToString(), "x", Height.ToString(), "|", Dimensions.ScaleVersion.ToString(), "|",
            Theme.LightMode ? "1" : "0", Theme.PlayerBgStyle.ToString(), "|", paletteSig, "|",
            seekBadge.ToString(), "|",
            drawLyricsOverlay ? ((int)Math.Round(lyrAlpha * 100f)).ToString() : "0", "|",
            drawLyricsOverlay ? (lyricRect.X + "," + lyricRect.Y + "," + lyricRect.Width + "x" + lyricRect.Height) : "0", "|",
            Lines.Count.ToString(), "|", Status ?? "", "|",
            autoScrollVisible ? "1" : "0", hoverResync ? "1" : "0", showOffsetEditor ? "1" : "0", "|",
            LyricsOffsetMs.ToString(), "|", selectedLyricLines.Count.ToString(), "|",
            (nowUtc < lyricLimitMsgUntil) ? "1" : "0", "|",
            dynamicTick ? (clock.ElapsedMilliseconds / 33).ToString() : "0", "|", overlaySig);
    }

    void RenderGpuBandLayer(int slotIdx, Rectangle band, float opacity, string sig,
        ref Bitmap layer, ref string cachedSig, ref int gen, Action<Graphics> paintAction)
    {
        if (band.Width < 2 || band.Height < 2 || opacity <= 0.005f) return;
        if (layer == null || layer.Width != band.Width || layer.Height != band.Height ||
            !string.Equals(cachedSig, sig, StringComparison.Ordinal))
        {
            gpuPresenter.PauseTiming();
            try
            {
                if (layer == null || layer.Width != band.Width || layer.Height != band.Height)
                {
                    if (layer != null) layer.Dispose();
                    layer = new Bitmap(band.Width, band.Height, PixelFormat.Format32bppPArgb);
                }
                using (Graphics bgG = Graphics.FromImage(layer))
                {
                    bgG.Clear(Color.Transparent);
                    bgG.SmoothingMode = SmoothingMode.AntiAlias;
                    bgG.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    bgG.TranslateTransform(-band.X, -band.Y);
                    paintAction(bgG);
                }
                cachedSig = sig;
                gen++;
            }
            finally
            {
                gpuPresenter.ResumeTiming();
            }
        }
        if (gpuPresenter.SyncTexture(slotIdx, layer, cachedSig, gen, false))
            gpuPresenter.DrawTexture(slotIdx, band, opacity);
    }

    bool CanUseDirectGpuBg()
    {
        return true;
    }

    void EnsureDirectGpuBg()
    {
        Color solidBg = BgCol();
        ThemeColorSet target = Theme.TargetScheme;
        Color bgSolid = target.PlayerBg.A > 0 ? target.PlayerBg : solidBg;
        Color bgAccent = target.Accent.A > 0 ? target.Accent : Theme.Accent;
        int bgStyle = Theme.PlayerBgStyle;

        Color topCol = bgSolid;
        Color botCol = bgSolid;
        string key;
        if (bgStyle == 1)
        {
            int artHash = Art != null ? Art.GetHashCode() : 0;
            key = "1|" + bgSolid.ToArgb() + "|" + (Theme.LightMode ? 1 : 0) + "|" + artHash;
        }
        else if (bgStyle == 2)
        {
            Color gradBase = Theme.LightMode ? Util.Lerp(Color.FromArgb(18, 18, 24), bgAccent, 0.20) : bgSolid;
            topCol = Util.Lerp(gradBase, bgAccent, 0.22);
            botCol = gradBase;
            key = "2|" + topCol.ToArgb() + "|" + botCol.ToArgb();
        }
        else
        {
            key = "0|" + topCol.ToArgb();
        }

        if (bg != null) { ArtLoader.EnqueueDispose(bg); bg = null; bgKey = ""; }
        if (prevBg != null) { ArtLoader.EnqueueDispose(prevBg); prevBg = null; }
        if (bgWithScrim != null) { ArtLoader.EnqueueDispose(bgWithScrim); bgWithScrim = null; bgWithScrimKey = ""; }
        FreeScrimHBitmaps();

        if (string.Equals(key, gpuDirectBgKey, StringComparison.Ordinal)) return;

        Bitmap nextBlur = cachedBlurBg;
        if (bgStyle == 1 && Art != null)
        {
            if (!ReferenceEquals(cachedBlurSrc, Art) || cachedBlurBg == null || cachedBlurLight != Theme.LightMode || !cachedBlurGpu)
            {
                nextBlur = Gfx.BlurBitmapFast(Art, 224, 2);
                cachedBlurSrc = Art;
                cachedBlurLight = Theme.LightMode;
                cachedBlurGpu = true;
            }
        }

        bool startFade = Visible && !string.IsNullOrEmpty(gpuDirectBgKey);
        gpuDirectBgKey = key;
        if (startFade)
        {
            gpuBgPrevTop = gpuBgCurTop.IsEmpty ? topCol : gpuBgCurTop;
            gpuBgPrevBot = gpuBgCurBot.IsEmpty ? botCol : gpuBgCurBot;
            gpuBgCurTop = topCol;
            gpuBgCurBot = botCol;
            if (!ReferenceEquals(nextBlur, cachedBlurBg))
            {
                if (prevBlurBg != null) ArtLoader.EnqueueDispose(prevBlurBg);
                prevBlurBg = cachedBlurBg;
                gpuPrevBlurGen = gpuBlurGen;
                cachedBlurBg = nextBlur;
                gpuBlurGen++;
            }
            bgFadeT = 0f;
            Anim.Run(Anim.K(this, "bgfade"), 0f, 1f, 360, Anim.Out,
                delegate(float v)
                {
                    if (!IsDisposed) { bgFadeT = v; Invalidate(); }
                },
                delegate
                {
                    if (IsDisposed) return;
                    bgFadeT = 1f;
                    if (prevBlurBg != null) { ArtLoader.EnqueueDispose(prevBlurBg); prevBlurBg = null; }
                    Invalidate();
                });
        }
        else
        {
            Anim.Cancel(Anim.K(this, "bgfade"));
            if (prevBlurBg != null) { ArtLoader.EnqueueDispose(prevBlurBg); prevBlurBg = null; }
            if (!ReferenceEquals(nextBlur, cachedBlurBg))
            {
                if (cachedBlurBg != null) ArtLoader.EnqueueDispose(cachedBlurBg);
                cachedBlurBg = nextBlur;
                gpuBlurGen++;
            }
            gpuBgCurTop = topCol;
            gpuBgCurBot = botCol;
            gpuBgPrevTop = topCol;
            gpuBgPrevBot = botCol;
            bgFadeT = 1f;
        }
    }

    bool TryPaintGpu()
    {
        if (!IsHandleCreated || Width < 10 || Height < 10) return false;
        ComputeRects();
        SyncChromeAnimStateIfNeeded();
        bool directBg = CanUseDirectGpuBg();
        if (directBg) EnsureDirectGpuBg();
        else EnsureBg();

        bool wide = IsWideLayout();
        float lt = Math.Max(0f, Math.Min(1f, lyricsAnim));
        float fsT = Math.Max(0f, Math.Min(1f, fullscreenAnim));
        bool hasScrim = !wide && lt > 0.005f && (Theme.PlayerBgStyle == 1 || Theme.PlayerBgStyle == 2);

        bool fsMorphing = !wide && fsT > 0.005f && fsT < 0.995f;
        bool ltMorphing = !wide && lt > 0.005f && lt < 0.995f;
        bool drawLyricsBox = !wide && lt > 0.01f && !lyricRect.IsEmpty;
        float lyrAlpha = wide ? 1f : Math.Max(0f, Math.Min(1f, (lt - 0.12f) / 0.88f));
        bool hasGpuLyrics = (drawLyricsBox || (wide && !lyricRect.IsEmpty)) && lyrAlpha > 0.01f && Lines.Count > 0;
        bool useDirectWriteLyrics = hasGpuLyrics && Direct2DTextRenderer.IsAvailable;
        if (hasGpuLyrics && !useDirectWriteLyrics)
        {
            bool canReuseExisting = (fsMorphing || ltMorphing) &&
                lyricLayer != null &&
                lyricLayer.Width == lyricRect.Width &&
                (fsMorphing || lyricLayer.Height == lyricRect.Height) &&
                !string.IsNullOrEmpty(lyricLayerSig) &&
                laidVer == ver &&
                !laidWithDirectWrite;
            if (!canReuseExisting)
                hasGpuLyrics = EnsureLyricsLayerReady(null, false);
        }

        if (gpuPresenter == null) gpuPresenter = new Direct2DPresenter();
        if (!gpuPresenter.BeginFrame(Handle, Width, Height)) return false;

        try
        {
            Rectangle fullPixelRect = new Rectangle(0, 0, Width, Height);
            RectangleF fullRect = new RectangleF(0f, 0f, Width, Height);
            if (directBg)
            {
                Color topDraw = bgFadeT < 0.999f ? Util.Lerp(gpuBgPrevTop, gpuBgCurTop, bgFadeT) : gpuBgCurTop;
                Color botDraw = bgFadeT < 0.999f ? Util.Lerp(gpuBgPrevBot, gpuBgCurBot, bgFadeT) : gpuBgCurBot;
                if (Theme.PlayerBgStyle == 2)
                    gpuPresenter.FillVerticalGradient(fullRect, topDraw, botDraw);
                else
                    gpuPresenter.Clear(topDraw);

                if (Theme.PlayerBgStyle == 1 && Art != null)
                {
                    if (prevBlurBg != null && bgFadeT < 0.999f)
                    {
                        float sp = Math.Max((float)Width / Math.Max(1, prevBlurBg.Width), (float)Height / Math.Max(1, prevBlurBg.Height));
                        float pw = prevBlurBg.Width * sp, ph = prevBlurBg.Height * sp;
                        RectangleF pDst = new RectangleF((Width - pw) * 0.5f, (Height - ph) * 0.5f, pw, ph);
                        if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotPrevBg, prevBlurBg, "blur|prev", gpuPrevBlurGen, false))
                            gpuPresenter.DrawTexture(Direct2DPresenter.SlotPrevBg, pDst, 1f);
                    }
                    if (cachedBlurBg != null)
                    {
                        float sc = Math.Max((float)Width / Math.Max(1, cachedBlurBg.Width), (float)Height / Math.Max(1, cachedBlurBg.Height));
                        float cw = cachedBlurBg.Width * sc, ch = cachedBlurBg.Height * sc;
                        RectangleF cDst = new RectangleF((Width - cw) * 0.5f, (Height - ch) * 0.5f, cw, ch);
                        if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotBg, cachedBlurBg, "blur|cur", gpuBlurGen, false))
                            gpuPresenter.DrawTexture(Direct2DPresenter.SlotBg, cDst, bgFadeT);
                    }
                    gpuPresenter.FillSolidRect(fullRect, Color.FromArgb(148, 0, 0, 0));
                }
            }
            else if (prevBg != null && bgFadeT < 0.999f)
            {
                if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotPrevBg, prevBg, bgKey + "|prev", 0, false))
                    gpuPresenter.DrawTexture(Direct2DPresenter.SlotPrevBg, fullRect, 1f);
                if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotBg, bg, bgKey, 0, false))
                    gpuPresenter.DrawTexture(Direct2DPresenter.SlotBg, fullRect, bgFadeT);
            }
            else if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotBg, bg, bgKey, 0, false))
            {
                gpuPresenter.DrawTexture(Direct2DPresenter.SlotBg, fullRect, 1f);
            }

            if (hasScrim)
            {
                bool darkBackdrop = UsesDarkPlayerBackdrop();
                int topA = (int)Math.Round((darkBackdrop ? 105f : (Theme.LightMode ? 36f : 95f)) * lt);
                int botA = (int)Math.Round((darkBackdrop ? 160f : (Theme.LightMode ? 72f : 145f)) * lt);
                Color scrimBase = (!darkBackdrop && Theme.LightMode) ? Color.White : Color.Black;
                gpuPresenter.FillVerticalGradient(fullRect, Color.FromArgb(topA, scrimBase), Color.FromArgb(botA, scrimBase));
            }

            float topAlpha = wide ? 1f : Math.Max(0f, 1f - lt * 1.4f);
            if (topAlpha > 0.02f)
            {
                Rectangle topVert = !closeRect.IsEmpty
                    ? (!sleepBadgeRect.IsEmpty ? Rectangle.Union(closeRect, sleepBadgeRect) : closeRect)
                    : sleepBadgeRect;
                if (!topVert.IsEmpty)
                {
                    Rectangle topBand = Rectangle.Intersect(fullPixelRect, new Rectangle(playerBandX, topVert.Y - 6, playerBandW, topVert.Height + 12));
                    RenderGpuBandLayer(Direct2DPresenter.SlotTopBar, topBand, topAlpha, BuildPlayerTopBarSig(topBand),
                        ref gpuTopBarLayer, ref gpuTopBarSig, ref gpuTopBarGen,
                        delegate(Graphics bgG) { PaintPlayerTopBar(bgG, 1f); });
                }
            }

            if (hasGpuLyrics)
            {
                bool renderedDirect2D = useDirectWriteLyrics && TryDrawLyricsDirect2D(gpuPresenter, lyrAlpha);
                if (renderedDirect2D)
                {
                    if (lyricLayer != null)
                    {
                        ArtLoader.EnqueueDispose(lyricLayer);
                        lyricLayer = null;
                        Gfx.DeleteHBitmap(ref lyricLayerHbm);
                        lyricLayerSig = "";
                    }
                }
                else
                {
                    if (useDirectWriteLyrics)
                        hasGpuLyrics = EnsureLyricsLayerReady(null, false);
                    if (hasGpuLyrics && lyricLayer != null &&
                        gpuPresenter.SyncTexture(Direct2DPresenter.SlotLyrics, lyricLayer, lyricLayerSig, lyricLayerGen, false))
                    {
                        RectangleF lyrDst = fsMorphing
                            ? new RectangleF(lyricRect.X, lyricRect.Y, lyricLayer.Width, lyricLayer.Height)
                            : (RectangleF)lyricRect;
                        float topFadeH = lyricHasTopFade ? Math.Max(Dimensions.DpF(20f), Math.Min(Dimensions.DpF(88f), lyricRect.Height / 5f)) : 0f;
                        float botFadeH = lyricHasBotFade ? Math.Max(Dimensions.DpF(20f), Math.Min(Dimensions.DpF(64f), lyricRect.Height / 7f)) : 0f;
                        gpuPresenter.DrawTextureWithVerticalAlphaFade(Direct2DPresenter.SlotLyrics, lyrDst, lyrAlpha, topFadeH, botFadeH);
                    }
                }
            }

            if (!artRect.IsEmpty)
            {
                if (ArtLoader.DisableImages)
                {
                    float discAlpha = wide ? 1f : Math.Max(0f, 1f - lt * 1.4f);
                    if (discAlpha > 0.01f)
                    {
                        RenderGpuBandLayer(Direct2DPresenter.SlotArt, artRect, discAlpha, BuildPlayerVinylSig(artRect),
                            ref gpuVinylLayer, ref gpuVinylSig, ref gpuVinylGen,
                            delegate(Graphics bgG) { PaintPlayerVinylVisualizer(bgG, artRect, 1f); });
                    }
                }
                else
                {
                    float artRadStart = Dimensions.DpF(12f);
                    float artRadEnd = Dimensions.DpF(Theme.UiEnhancements ? 8f : 4f);
                    float artRad = Math.Max(4f, artRadStart + (artRadEnd - artRadStart) * lt);
                    bool morphingArt = !wide && lt > 0.005f && lt < 0.995f && bigArtRect.Width > 1 && bigArtRect.Height > 1;
                    if (!(morphingArt && Art != null && (prevArtSnap == null || artFadeT >= 0.999f)))
                        gpuPresenter.FillRoundedSolid(artRect, artRad, SurfaceCol());

                    int phSize = Math.Max(96, bigArtRect.Width > 0 ? bigArtRect.Width : artRect.Width);
                    Bitmap show = Art ?? (phSize > 96
                        ? ArtLoader.PlaceholderLarge(Title + Artist, phSize)
                        : ArtLoader.Placeholder(Title + Artist));
                    string showKey = Art != null ? "art" : (Title + "|" + Artist + "|" + phSize);

                    if (prevArtSnap != null && artFadeT < 0.999f &&
                        gpuPresenter.SyncTexture(Direct2DPresenter.SlotPrevArt, prevArtSnap, "prev", 0, true))
                    {
                        gpuPresenter.DrawRoundedTexture(Direct2DPresenter.SlotPrevArt, artRect, artRad, 1f);
                        if (artFadeT > 0.005f && gpuPresenter.SyncTexture(Direct2DPresenter.SlotArt, show, showKey, 0, true))
                            gpuPresenter.DrawRoundedTexture(Direct2DPresenter.SlotArt, artRect, artRad, artFadeT);
                    }
                    else if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotArt, show, showKey, 0, true))
                    {
                        gpuPresenter.DrawRoundedTexture(Direct2DPresenter.SlotArt, artRect, artRad, 1f);
                    }
                }
            }

            Rectangle artBandRow = new Rectangle(artistRect.X, artistRect.Y, Math.Max(titleRect.Width, artistRect.Width), Math.Max(artistRect.Height, Dimensions.Dp(24)));
            Rectangle infoVert = !titleRect.IsEmpty ? Rectangle.Union(titleRect, artBandRow) : artBandRow;
            Rectangle splitBounds = Rectangle.Round(RectangleF.Union(splitLeftRectF, splitRightRectF));
            if (!splitBounds.IsEmpty)
                infoVert = infoVert.IsEmpty ? splitBounds : Rectangle.Union(infoVert, splitBounds);
            if (!infoVert.IsEmpty)
            {
                Rectangle infoBand = Rectangle.Intersect(fullPixelRect, new Rectangle(playerBandX, infoVert.Y - 6, playerBandW, infoVert.Height + 12));
                RenderGpuBandLayer(Direct2DPresenter.SlotInfo, infoBand, 1f, BuildPlayerInfoSig(infoBand, wide, lt),
                    ref gpuInfoLayer, ref gpuInfoSig, ref gpuInfoGen,
                    delegate(Graphics bgG) { PaintPlayerInfoBand(bgG, wide, lt); });
            }

            Rectangle sliderBand = !sliderRect.IsEmpty
                ? Rectangle.Union(Rectangle.Inflate(sliderRect, 14, 18), Rectangle.Union(timeCurRect, timeTotRect))
                : Rectangle.Union(timeCurRect, timeTotRect);
            sliderBand = Rectangle.Intersect(fullPixelRect, sliderBand);
            RenderGpuBandLayer(Direct2DPresenter.SlotSlider, sliderBand, 1f, BuildPlayerSliderSig(sliderBand),
                ref gpuSliderLayer, ref gpuSliderSig, ref gpuSliderGen,
                delegate(Graphics bgG) { PaintPlayerSliderBand(bgG); });

            Rectangle trVert = Rectangle.Union(prevCircleRect, Rectangle.Union(playPillRect, nextCircleRect));
            if (!trVert.IsEmpty)
            {
                Rectangle transportBand = Rectangle.Intersect(fullPixelRect, new Rectangle(playerBandX, trVert.Y - 8, playerBandW, trVert.Height + 16));
                RenderGpuBandLayer(Direct2DPresenter.SlotTransport, transportBand, 1f, BuildPlayerTransportSig(transportBand),
                    ref gpuTransportLayer, ref gpuTransportSig, ref gpuTransportGen,
                    delegate(Graphics bgG) { PaintPlayerTransportBand(bgG); });
            }

            bool showBot = !ShowInlineLyrics || !FullscreenLyrics || fsT < 0.96f || wide;
            if (showBot)
            {
                Rectangle botVert = moreCircleRect;
                for (int i = 0; i < 5; i++)
                {
                    if (botRectsF[i].Width > 0.5f && botRectsF[i].Height > 0.5f)
                    {
                        Rectangle br = Rectangle.Ceiling(botRectsF[i]);
                        botVert = botVert.IsEmpty ? br : Rectangle.Union(botVert, br);
                    }
                }
                if (!botVert.IsEmpty)
                {
                    Rectangle bottomBand = Rectangle.Intersect(fullPixelRect, new Rectangle(playerBandX, botVert.Y - 8, playerBandW, botVert.Height + 16));
                    RenderGpuBandLayer(Direct2DPresenter.SlotBottomBar, bottomBand, 1f, BuildPlayerBottomSig(bottomBand),
                        ref gpuBottomLayer, ref gpuBottomSig, ref gpuBottomGen,
                        delegate(Graphics bgG) { PaintPlayerBottomBand(bgG); });
                }
            }

            if (overlayMode != 7 || modalClosing) HideInAppSearchInputs();

            DateTime nowUtc = DateTime.Now;
            int seekBadge = (!artRect.IsEmpty && lt < 0.25f && seekOverlayDelta != 0 && nowUtc < seekOverlayUntil) ? seekOverlayDelta : 0;
            bool lyricsAreaVisible = (drawLyricsBox || (wide && !lyricRect.IsEmpty)) && lyrAlpha > 0.01f;
            bool drawLyricsOverlay = lyricsAreaVisible &&
                (Lines.Count == 0 || (lyrAlpha > 0.5f && (selectedLyricLines.Count > 0 || (Synced && (!autoScrollEnabled || Math.Abs(userOffset) > 4f)) || showOffsetEditor)));
            bool needsOverlayLayer = overlayMode != 0 || seekBadge != 0 || drawLyricsOverlay;
            if (needsOverlayLayer)
            {
                string ovSig = BuildPlayerOverlaySig(lyrAlpha, seekBadge, drawLyricsOverlay);
                if (gpuChromeLayer == null || gpuChromeLayer.Width != Width || gpuChromeLayer.Height != Height ||
                    !string.Equals(gpuChromeSig, ovSig, StringComparison.Ordinal))
                {
                    gpuPresenter.PauseTiming();
                    try
                    {
                        if (gpuChromeLayer == null || gpuChromeLayer.Width != Width || gpuChromeLayer.Height != Height)
                        {
                            if (gpuChromeLayer != null) gpuChromeLayer.Dispose();
                            gpuChromeLayer = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                        }
                        using (Graphics cg = Graphics.FromImage(gpuChromeLayer))
                        {
                            cg.Clear(Color.Transparent);
                            cg.SmoothingMode = SmoothingMode.AntiAlias;
                            cg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                            PaintPlayerSeekBadge(cg, lt);
                            if (drawLyricsOverlay) DrawLyricsOverlays(cg, lyrAlpha);
                            else
                            {
                                resyncBtnRect = Rectangle.Empty;
                                lyrCopyBarCopyRect = Rectangle.Empty;
                                lyrCopyBarClearRect = Rectangle.Empty;
                            }
                            PaintPlayerModalOverlays(cg, true);
                        }
                        gpuChromeSig = ovSig;
                        gpuChromeGen++;
                    }
                    finally
                    {
                        gpuPresenter.ResumeTiming();
                    }
                }
                if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotChrome, gpuChromeLayer, gpuChromeSig, gpuChromeGen, false))
                    gpuPresenter.DrawTexture(Direct2DPresenter.SlotChrome, fullRect, 1f);
                DrawLyricsProviderGpuLoadingBar(gpuPresenter);
            }
            else
            {
                resyncBtnRect = Rectangle.Empty;
                lyrCopyBarCopyRect = Rectangle.Empty;
                lyrCopyBarClearRect = Rectangle.Empty;
            }

            return gpuPresenter.EndFrame();
        }
        catch
        {
            gpuPresenter.EndFrame();
            return false;
        }
    }
}
