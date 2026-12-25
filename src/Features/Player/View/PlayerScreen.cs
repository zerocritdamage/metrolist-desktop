using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

// 1:1 port of ui/player/PlayerScreen.kt
partial class PlayerView
{
    void ComputeRects()
    {
        // Portrait column proportions matching upstream PlayerScreen.kt:
        // invariant lower controls dock across Artwork <-> Inline Lyrics so toggling lyrics causes ZERO layout shift.
        int colW = Math.Max(Dimensions.Dp(268), Math.Min(Dimensions.Dp(396), Width - Dimensions.Dp(48)));
        int padX = (Width - colW) / 2;
        int padBand = Dimensions.Dp(8);
        playerBandX = Math.Max(0, padX - padBand);
        playerBandW = Math.Max(2, Math.Min(Width - playerBandX, colW + padBand * 2));

        float lt = Math.Max(0f, Math.Min(1f, lyricsAnim));
        float fsT = Math.Max(0f, Math.Min(1f, fullscreenAnim));

        int botH = Dimensions.Dp(38);
        int trH = Math.Max(Dimensions.Dp(62), Math.Min(Dimensions.Dp(70), (int)(colW * 0.18f)));
        int botMargin = Math.Max(Dimensions.Dp(16), Math.Min(Dimensions.Dp(26), Height / 30));
        int gapBottom = Math.Max(Dimensions.Dp(12), Math.Min(Dimensions.Dp(20), Height / 44));
        int gapTrans = Math.Max(Dimensions.Dp(6), Math.Min(Dimensions.Dp(12), Height / 60));
        int gapSlider = Math.Max(Dimensions.Dp(6), Math.Min(Dimensions.Dp(12), Height / 68));
        int gapTitle = Math.Max(Dimensions.Dp(12), Math.Min(Dimensions.Dp(22), Height / 40));

        int normBotY = Height - botMargin - botH;
        int normTrY = normBotY - gapBottom - trH;
        int normTimeY = normTrY - gapTrans - Dimensions.Dp(15);
        int normSlY = normTimeY - Dimensions.Dp(26);
        int normInfoY = normSlY - gapSlider - Dimensions.Dp(44);

        int fsTrY = Height - Math.Max(Dimensions.Dp(14), botMargin) - trH;
        int fsTimeY = fsTrY - gapTrans - Dimensions.Dp(15);
        int fsSlY = fsTimeY - Dimensions.Dp(26);
        int fsInfoY = fsSlY - gapSlider - Dimensions.Dp(44);

        int trY = (int)Math.Round(normTrY + (fsTrY - normTrY) * fsT);
        int infoY = (int)Math.Round(normInfoY + (fsInfoY - normInfoY) * fsT);
        int slY = (int)Math.Round(normSlY + (fsSlY - normSlY) * fsT);

        int topMargin = Math.Max(Dimensions.Dp(12), Math.Min(Dimensions.Dp(18), Height / 46));
        int closeSz = Dimensions.Dp(36);
        closeRect = new Rectangle(padX, topMargin, closeSz, closeSz);
        if (!string.IsNullOrEmpty(SleepTimerLabel))
        {
            int badgeW = Dimensions.Dp(76);
            int badgeH = Dimensions.Dp(26);
            sleepBadgeRect = new Rectangle(padX + colW - badgeW, topMargin + (closeSz - badgeH) / 2, badgeW, badgeH);
        }
        else
            sleepBadgeRect = Rectangle.Empty;

        int upperBot = Math.Max(closeRect.Bottom + Dimensions.Dp(140), infoY - gapTitle);
        int availArtH = Math.Max(Dimensions.Dp(130), upperBot - closeRect.Bottom - Dimensions.Dp(20));
        int artSize = Math.Min(colW - Dimensions.Dp(6), availArtH);
        int artX = padX + (colW - artSize) / 2;
        int artY = closeRect.Bottom + Dimensions.Dp(10) + (availArtH - artSize) / 2;
        bigArtRect = new Rectangle(artX, artY, artSize, artSize);
        if (ArtLoader.DisableImages)
        {
            smallArtRect = Rectangle.Empty;
            artRect = lt < 0.99f ? bigArtRect : Rectangle.Empty;
        }
        else
        {
            int smallArtSz = Dimensions.Dp(42);
            smallArtRect = new Rectangle(padX, (infoY + Dimensions.Dp(22)) - smallArtSz / 2, smallArtSz, smallArtSz);
            artRect = new Rectangle(
                (int)Math.Round(bigArtRect.X + (smallArtRect.X - bigArtRect.X) * lt),
                (int)Math.Round(bigArtRect.Y + (smallArtRect.Y - bigArtRect.Y) * lt),
                (int)Math.Round(bigArtRect.Width + (smallArtRect.Width - bigArtRect.Width) * lt),
                (int)Math.Round(bigArtRect.Height + (smallArtRect.Height - bigArtRect.Height) * lt));
        }
        int infoMidY = infoY + Dimensions.Dp(22);

        lyricRect = (lt > 0.01f)
            ? new Rectangle(Math.Max(6, padX - 8), topMargin, Math.Min(Width - 12, colW + 16), Math.Max(120, upperBot - topMargin))
            : Rectangle.Empty;

        int baseSplitW = Dimensions.Dp(46), splitBtnH = Dimensions.Dp(38), splitGap = Math.Max(2, Dimensions.Dp(2));
        int splitTotalW = baseSplitW * 2 + splitGap;
        float splitGrowth = (splitLeftPressAnim - splitRightPressAnim) * Dimensions.DpF(10f);
        float minSplitHalf = Dimensions.DpF(24f);
        float sLeftWF = Math.Max(minSplitHalf, Math.Min(baseSplitW * 2f - minSplitHalf, baseSplitW + splitGrowth));
        float sRightWF = baseSplitW * 2f - sLeftWF;

        int sx = padX + colW - splitTotalW;
        float splitY = infoMidY - splitBtnH * 0.5f;
        splitLeftRectF = new RectangleF(sx, splitY, sLeftWF, splitBtnH);
        splitRightRectF = new RectangleF(sx + sLeftWF + splitGap, splitY, sRightWF, splitBtnH);
        splitLeftRect = Rectangle.Round(splitLeftRectF);
        splitRightRect = Rectangle.Round(splitRightRectF);

        int artSlidePx = ArtLoader.DisableImages ? 0 : (int)Math.Round(Dimensions.DpF(50f) * lt);
        int tx = padX + artSlidePx;
        int textW = Math.Max(60, sx - tx - Dimensions.Dp(10));
        int titleH = Dimensions.Dp(24);
        int artistH = Dimensions.Dp(20);
        int titleY = infoY - Dimensions.Dp(1);
        int artistY = infoY + Dimensions.Dp(22);
        titleRect = new Rectangle(tx, titleY, textW, titleH);
        artistRect = new Rectangle(tx, artistY, textW, artistH);
        bool ltMorphing = !IsWideLayout() && lt > 0.005f && lt < 0.995f;
        bool artistMetaMatch = cachedArtistScaleVer == Dimensions.ScaleVersion &&
                               string.Equals(cachedArtistStr, Artist, StringComparison.Ordinal) &&
                               object.ReferenceEquals(cachedArtistsRef, Artists) &&
                               string.Equals(cachedArtistChanId, ChannelId, StringComparison.Ordinal) &&
                               artistHits != null;
        if (artistMetaMatch && (ltMorphing || cachedArtistMaxW == textW || (cachedArtistUsedW + 1f <= textW && cachedArtistUsedW + 1f <= cachedArtistMaxW)))
        {
            if (cachedArtistX != artistRect.X || cachedArtistY != artistRect.Y)
            {
                float dx = artistRect.X - cachedArtistX;
                float dy = artistRect.Y - cachedArtistY;
                for (int i = 0; i < artistHits.Count; i++)
                {
                    ArtistHit h = artistHits[i];
                    h.Rect = new RectangleF(h.Rect.X + dx, h.Rect.Y + dy, h.Rect.Width, h.Rect.Height);
                    artistHits[i] = h;
                }
                cachedArtistX = artistRect.X;
                cachedArtistY = artistRect.Y;
            }
        }
        else
        {
            List<KeyValuePair<string, string>> splitA = Track.SplitArtists(Artist, Artists, ChannelId);
            float aEndX = 0f;
            artistHits = Txt.LayoutArtists(splitA, ArtistFont, artistRect.X, artistRect.Y, textW, artistRect.Height, false, out aEndX);
            cachedArtistStr = Artist;
            cachedArtistsRef = Artists;
            cachedArtistChanId = ChannelId;
            cachedArtistScaleVer = Dimensions.ScaleVersion;
            cachedArtistX = artistRect.X;
            cachedArtistY = artistRect.Y;
            cachedArtistMaxW = textW;
            cachedArtistUsedW = Math.Max(0f, aEndX - artistRect.X);
        }

        sliderRect = new Rectangle(padX, slY - Dimensions.Dp(4), colW, Dimensions.Dp(34));
        int timeW = Dimensions.Dp(68);
        int timeH = Dimensions.Dp(16);
        int timeTop = slY + Dimensions.Dp(27);
        timeCurRect = new Rectangle(padX, timeTop, timeW, timeH);
        timeTotRect = new Rectangle(padX + colW - timeW, timeTop, timeW, timeH);

        bool showBottomBar = !ShowInlineLyrics || !FullscreenLyrics || fsT < 0.96f;
        int centerGap = Dimensions.Dp(8);
        int availTrW = Math.Max(120, colW - centerGap * 2);
        float sumW = Math.Max(0.1f, wPrevAnim + wPlayAnim + wNextAnim);
        int minSideW = Dimensions.Dp(46);
        int prevW = Math.Max(minSideW, (int)Math.Round(availTrW * (wPrevAnim / sumW)));
        int nextW = Math.Max(minSideW, (int)Math.Round(availTrW * (wNextAnim / sumW)));
        int playW = Math.Max(Dimensions.Dp(82), availTrW - prevW - nextW);

        prevCircleRect = new Rectangle(padX, trY, prevW, trH);
        playPillRect = new Rectangle(prevCircleRect.Right + centerGap, trY, playW, trH);
        nextCircleRect = new Rectangle(playPillRect.Right + centerGap, trY, nextW, trH);

        if (showBottomBar)
        {
            // Bottom Row: 5 Connected M3 Expressive Buttons (zero-sum neighbor compression) + Circular [⋮]
            int botY = normBotY + (int)Math.Round(fsT * (botH + botMargin + Dimensions.Dp(12)));
            int btnH = botH, btnGap = 2;
            int moreSize = Dimensions.Dp(40);
            int segAvailW = colW - moreSize - Dimensions.Dp(10);
            int baseBtnW = Math.Max(Dimensions.Dp(36), Math.Min(Dimensions.Dp(42), (segAvailW - btnGap * 4) / 5));
            float maxExpand = Math.Min(Dimensions.DpF(12f), baseBtnW * 0.30f);

            M3Buttons.ComputeConnectedSegmentRects(padX, botY, baseBtnW, btnH, 5, btnGap, botPressAnim, maxExpand, botRectsF);
            queueOpenBtnRect = Rectangle.Round(botRectsF[0]);
            sleepBtnRect = Rectangle.Round(botRectsF[1]);
            shuffleBtnRect = Rectangle.Round(botRectsF[2]);
            lyricsBtnRect = Rectangle.Round(botRectsF[3]);
            repeatBtnRect = Rectangle.Round(botRectsF[4]);

            moreCircleRect = new Rectangle(padX + colW - moreSize, botY, moreSize, moreSize);
        }
        else
        {
            queueOpenBtnRect = Rectangle.Empty;
            sleepBtnRect = Rectangle.Empty;
            shuffleBtnRect = Rectangle.Empty;
            lyricsBtnRect = Rectangle.Empty;
            repeatBtnRect = Rectangle.Empty;
            for (int i = 0; i < 5; i++) botRectsF[i] = RectangleF.Empty;
            moreCircleRect = Rectangle.Empty;
        }
    }

    void EnsureBg()
    {
        Color solidBg = BgCol();
        ThemeColorSet target = Theme.TargetScheme;
        Color bgSolid = target.PlayerBg.A > 0 ? target.PlayerBg : solidBg;
        Color bgAccent = target.Accent.A > 0 ? target.Accent : Theme.Accent;
        bool gpuActive = Direct2DEngine.IsActive;
        int artHash = (Theme.PlayerBgStyle == 1 && Art != null) ? Art.GetHashCode() : 0;
        int bgStyle = Theme.PlayerBgStyle;
        string key;
        if (bgStyle == 1)
            key = Width + "x" + Height + "|1|" + bgSolid.ToArgb() + "|" + (Theme.LightMode ? 1 : 0) + "|" + (gpuActive ? 1 : 0) + "|" + artHash;
        else if (bgStyle == 2)
            key = Width + "x" + Height + "|2|" + bgSolid.ToArgb() + "|" + bgAccent.ToArgb() + "|" + (Theme.LightMode ? 1 : 0);
        else
            key = Width + "x" + Height + "|0|" + bgSolid.ToArgb();
        if (bg != null && key == bgKey) return;
        if (bgWithScrim != null) { ArtLoader.EnqueueDispose(bgWithScrim); bgWithScrim = null; }
        FreeScrimHBitmaps();
        bgWithScrimKey = "";
        bool startFade = Visible && bg != null && !string.IsNullOrEmpty(bgKey) && bg.Width == Width && bg.Height == Height;
        if (startFade)
        {
            if (prevBg != null) ArtLoader.EnqueueDispose(prevBg);
            prevBg = bg;
            bg = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppPArgb);
            bgFadeT = 0f;
        }
        else
        {
            Anim.Cancel(Anim.K(this, "bgfade"));
            if (prevBg != null) { ArtLoader.EnqueueDispose(prevBg); prevBg = null; }
            bgFadeT = 1f;
            if (bg == null || bg.Width != Width || bg.Height != Height)
            {
                if (bg != null) bg.Dispose();
                bg = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppPArgb);
            }
        }
        bgKey = key;
        using (Graphics g = Graphics.FromImage(bg))
        {
            g.Clear(bgSolid);
            if (bgStyle == 1 && Art != null)
            {
                if (!ReferenceEquals(cachedBlurSrc, Art) || cachedBlurBg == null || cachedBlurLight != Theme.LightMode || cachedBlurGpu != gpuActive)
                {
                    if (cachedBlurBg != null) { cachedBlurBg.Dispose(); cachedBlurBg = null; }
                    cachedBlurBg = Gfx.BlurBitmapFast(Art, gpuActive ? 224 : 140, 2);
                    cachedBlurSrc = Art;
                    cachedBlurLight = Theme.LightMode;
                    cachedBlurGpu = gpuActive;
                }
                if (cachedBlurBg != null)
                {
                    float scale = Math.Max((float)Width / cachedBlurBg.Width, (float)Height / cachedBlurBg.Height);
                    float dw = cachedBlurBg.Width * scale, dh = cachedBlurBg.Height * scale;
                    g.DrawImage(cachedBlurBg, (Width - dw) * 0.5f, (Height - dh) * 0.5f, dw, dh);
                    using (SolidBrush scrim = new SolidBrush(Color.FromArgb(148, 0, 0, 0)))
                        g.FillRectangle(scrim, 0, 0, Width, Height);
                }
            }
            else if (bgStyle == 2)
            {
                Color gradBase = Theme.LightMode ? Util.Lerp(Color.FromArgb(18, 18, 24), bgAccent, 0.20) : bgSolid;
                using (LinearGradientBrush lg = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                    Util.Lerp(gradBase, bgAccent, 0.22), gradBase, LinearGradientMode.Vertical))
                {
                    lg.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(lg, 0, 0, Width, Height);
                }
            }
        }
        if (startFade)
        {
            Anim.Run(Anim.K(this, "bgfade"), 0f, 1f, 360, Anim.Out,
                delegate(float v)
                {
                    if (!IsDisposed) { bgFadeT = v; Invalidate(); }
                },
                delegate
                {
                    if (IsDisposed) return;
                    bgFadeT = 1f;
                    if (prevBg != null) { ArtLoader.EnqueueDispose(prevBg); prevBg = null; }
                    Invalidate();
                });
        }
    }

    void EnsureScrimBg()
    {
        if (bg == null) return;
        bool darkBackdrop = UsesDarkPlayerBackdrop();
        string sKey = bgKey + "|" + (darkBackdrop ? "1" : "0") + "|" + (Theme.LightMode ? "1" : "0");
        if (bgWithScrim != null && bgWithScrimKey == sKey && bgWithScrim.Width == bg.Width && bgWithScrim.Height == bg.Height)
            return;
        Bitmap next = new Bitmap(bg.Width, bg.Height, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(next))
        {
            g.DrawImageUnscaled(bg, 0, 0);
            int topA = darkBackdrop ? 105 : (Theme.LightMode ? 36 : 95);
            int botA = darkBackdrop ? 160 : (Theme.LightMode ? 72 : 145);
            Color scrimBase = (!darkBackdrop && Theme.LightMode) ? Color.White : Color.Black;
            using (LinearGradientBrush sb = new LinearGradientBrush(
                new Rectangle(0, 0, Math.Max(1, next.Width), Math.Max(1, next.Height)),
                Color.FromArgb(topA, scrimBase), Color.FromArgb(botA, scrimBase), LinearGradientMode.Vertical))
            {
                sb.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(sb, 0, 0, next.Width, next.Height);
            }
        }
        if (bgWithScrim != null) ArtLoader.EnqueueDispose(bgWithScrim);
        bgWithScrim = next;
        bgWithScrimKey = sKey;
        FreeScrimHBitmaps();
        scrimSmW = Math.Max(64, bg.Width / 3);
        scrimSmH = Math.Max(64, bg.Height / 3);
        bgSmHbm = Gfx.CreateScaledPArgbHBitmap(bg, scrimSmW, scrimSmH);
        scrimSmHbm = Gfx.CreateScaledPArgbHBitmap(bgWithScrim, scrimSmW, scrimSmH);
        scrimWorkHbm = Gfx.CreateEmptyPArgbHBitmap(scrimSmW, scrimSmH);
    }

    void PaintPlayerTopBar(Graphics g, float topAlpha)
    {
        if (topAlpha <= 0.02f) return;
        Color inactSec = Theme.LightMode ? SecContCol() : Util.Lerp(BgCol(), SecContCol(), 0.50);
        Color onSec = OnSecCol();
        Color acc = AccentCol();
        float clsIco = Math.Max(Dimensions.DpF(18f), (float)Math.Round(closeRect.Width * 0.56f));
        M3Buttons.DrawIconButton(g, closeRect, IK.Down, false,
            Color.FromArgb((int)Math.Round(inactSec.A * topAlpha), inactSec),
            Color.FromArgb((int)Math.Round(onSec.A * topAlpha), onSec),
            Color.Transparent, -1f, hoverBtn == 10 ? 1f : 0f, 0f, true, clsIco);

        if (!sleepBadgeRect.IsEmpty && topAlpha > 0.1f)
        {
            M3Buttons.DrawButton(g, sleepBadgeRect, SleepTimerLabel, Theme.SmallBold, null, false,
                Color.FromArgb((int)Math.Round(inactSec.A * topAlpha), inactSec),
                Color.FromArgb((int)Math.Round(acc.A * topAlpha), acc),
                Color.Transparent, -1f, 0f, (hoverBtn == 2 && hoverBotIdx != 1) ? 1f : 0f, 0f, true, false);
        }
    }

    static Color ScaleAlpha(Color c, float factor)
    {
        int a = Math.Max(0, Math.Min(255, (int)Math.Round(c.A * Util.Clamp01(factor))));
        return Color.FromArgb(a, c.R, c.G, c.B);
    }

    void PaintPlayerVinylVisualizer(Graphics g, Rectangle bounds, float opacity)
    {
        float op = Util.Clamp01(opacity);
        if (bounds.Width < 12 || bounds.Height < 12 || op <= 0.01f) return;

        float cx = bounds.X + bounds.Width * 0.5f;
        float cy = bounds.Y + bounds.Height * 0.5f;
        float maxSide = Math.Min(bounds.Width, bounds.Height);
        float discD = maxSide * 0.86f;
        float discR = discD * 0.5f;
        float angle = vinylAngle % 360f;
        if (angle < 0f) angle += 360f;

        Color acc = AccentCol();
        Color onAcc = OnAccentCol();
        Color sec = SecContCol();
        Color onSec = OnSecCol();
        Color bgSolid = BgCol();
        Color txt = TextCol();

        float pulseAmt = Util.Clamp01(vinylSpeed / 36f) * op;
        if (pulseAmt > 0.02f)
        {
            float basePulse = vinylPulsePhase * 0.42f;
            float ringW = Math.Max(1.2f, discD * 0.009f);
            float rMin = discR * 0.96f;
            float rMax = maxSide * 0.495f;
            for (int k = 0; k < 2; k++)
            {
                float ph = (basePulse + k * 0.5f) % 1f;
                if (ph < 0f) ph += 1f;
                float rr = rMin + (rMax - rMin) * ph;
                float ra = (float)Math.Sin(Math.PI * ph) * (52f / 255f) * pulseAmt;
                Color ringCol = ScaleAlpha(acc, ra);
                if (ringCol.A <= 1) continue;
                using (Pen rp = new Pen(ringCol, ringW))
                    g.DrawEllipse(rp, cx - rr, cy - rr, rr * 2f, rr * 2f);
            }
        }

        Color vinylCol = Theme.LightMode ? Color.FromArgb(30, 34, 40) : Color.FromArgb(20, 22, 27);
        Color grooveCol = Color.FromArgb(Theme.LightMode ? 36 : 30, 255, 255, 255);
        Gfx.DrawVinylDisc(g, cx, cy, discD, ScaleAlpha(vinylCol, op), ScaleAlpha(grooveCol, op), angle);

        using (Pen rimPen = new Pen(ScaleAlpha(Color.FromArgb(Theme.LightMode ? 62 : 48, txt), op), Math.Max(1f, Dimensions.DpF(1.2f))))
            g.DrawEllipse(rimPen, cx - discR, cy - discR, discD, discD);

        float labelD = discD * 0.38f;
        float labelR = labelD * 0.5f;
        using (SolidBrush lb = new SolidBrush(ScaleAlpha(acc, op)))
            g.FillEllipse(lb, cx - labelR, cy - labelR, labelD, labelD);

        float medD = discD * 0.28f;
        float medR = medD * 0.5f;
        RectangleF medRf = new RectangleF(cx - medR, cy - medR, medD, medD);
        using (GraphicsPath medPath = Gfx.BuildScallopedPolygon(medRf, 12, 0.085f, angle))
        using (SolidBrush mb = new SolidBrush(ScaleAlpha(sec, op)))
            g.FillPath(mb, medPath);

        float arcD = labelD * 0.82f;
        float arcR = arcD * 0.5f;
        RectangleF arcRf = new RectangleF(cx - arcR, cy - arcR, arcD, arcD);
        using (Pen ap = new Pen(ScaleAlpha(Color.FromArgb(185, onAcc), op), Math.Max(1.4f, discD * 0.009f)))
        {
            ap.StartCap = LineCap.Round;
            ap.EndCap = LineCap.Round;
            g.DrawArc(ap, arcRf, angle, 40f);
            g.DrawArc(ap, arcRf, angle + 180f, 40f);
        }

        float holeD = discD * 0.085f;
        float holeR = holeD * 0.5f;
        using (SolidBrush hb = new SolidBrush(ScaleAlpha(bgSolid, op)))
            g.FillEllipse(hb, cx - holeR, cy - holeR, holeD, holeD);
        using (Pen hp = new Pen(ScaleAlpha(Color.FromArgb(120, onSec), op), Math.Max(1f, Dimensions.DpF(1f))))
            g.DrawEllipse(hp, cx - holeR, cy - holeR, holeD, holeD);
    }

    void PaintPlayerSeekBadge(Graphics g, float lt)
    {
        if (artRect.IsEmpty || lt >= 0.25f || seekOverlayDelta == 0 || DateTime.Now >= seekOverlayUntil) return;
        string dTxt = seekOverlayDelta > 0 ? ("+" + seekOverlayDelta + "s") : (seekOverlayDelta + "s");
        float badgeW = Dimensions.DpF(78f), badgeH = Dimensions.DpF(36f);
        RectangleF badge = new RectangleF(artRect.X + (artRect.Width - badgeW) * 0.5f, artRect.Y + (artRect.Height - badgeH) * 0.5f, badgeW, badgeH);
        using (SolidBrush ob = new SolidBrush(Color.FromArgb(185, 0, 0, 0)))
            Gfx.FillRoundF(g, badge, badgeH * 0.5f, ob);
        Txt.Draw(g, dTxt, TitleFont, Color.White, badge, 1);
    }

    void PaintPlayerInfoBand(Graphics g, bool wide, float lt)
    {
        Color solidBg = BgCol();
        Color sec = SecContCol();
        Color onSec = OnSecCol();
        Color acc = AccentCol();
        Color onAcc = OnAccentCol();
        Color txt = TextCol();
        Color muted = MutedCol();
        Color inactSec = Theme.LightMode ? sec : Util.Lerp(solidBg, sec, 0.50);

        float spOutRad = splitLeftRectF.Height * 0.5f;
        float spLIn = Math.Max(2f, Math.Min(spOutRad, splitLeftCornerR));
        float spRIn = Math.Max(2f, Math.Min(spOutRad, splitRightCornerL));

        Txt.DrawExact(g, Title, TitleFont, txt, titleRect, 0);
        if (artistHits.Count > 0)
        {
            GraphicsState aSt = g.Save();
            g.SetClip(artistRect, CombineMode.Intersect);
            Txt.DrawArtists(g, artistHits, ArtistFont, muted, acc, hoverArtistIdx, true);
            g.Restore(aSt);
        }
        else
        {
            Txt.DrawExact(g, Artist, ArtistFont, muted, new RectangleF(artistRect.X, artistRect.Y, titleRect.Width, artistRect.Height), 0);
        }

        float pillBgFade = Math.Max(0.36f, Math.Min(1f, 1f - lt * 0.64f));
        Color spLeftBg = Color.FromArgb((int)Math.Round(inactSec.A * pillBgFade), inactSec);
        if (spLeftBg.A > 2)
            M3Buttons.DrawConnectedSegmentBg(g, splitLeftRectF, spOutRad, spLIn, spLeftBg, onSec, splitHoverAnim[0], splitLeftPressAnim);
        else if (splitHoverAnim[0] > 0.02f)
            M3Buttons.DrawConnectedSegmentBg(g, splitLeftRectF, spOutRad, spLIn, Color.FromArgb((int)Math.Round(34f * splitHoverAnim[0]), txt), txt, 0f, splitLeftPressAnim);

        float lkF = Math.Max(0f, Math.Min(1f, likeActiveAnim)) * (1f - lt);
        Color lkBg = Util.Lerp(inactSec, acc, lkF);
        Color lkFg = Util.Lerp(onSec, onAcc, lkF);
        Color spRightBg = Color.FromArgb((int)Math.Round(lkBg.A * pillBgFade), lkBg);
        if (spRightBg.A > 2)
            M3Buttons.DrawConnectedSegmentBg(g, splitRightRectF, spRIn, spOutRad, spRightBg, lkFg, splitHoverAnim[1], splitRightPressAnim);
        else if (splitHoverAnim[1] > 0.02f)
            M3Buttons.DrawConnectedSegmentBg(g, splitRightRectF, spRIn, spOutRad, Color.FromArgb((int)Math.Round(34f * splitHoverAnim[1]), txt), txt, 0f, splitRightPressAnim);

        if (lt < 0.5f)
        {
            int ia = Math.Max(0, Math.Min(255, (int)Math.Round(255f * (1f - lt * 2f))));
            Color lFg = Color.FromArgb(ia, onSec);
            Color rFg = Color.FromArgb(ia, lkFg);
            float spIco = Dimensions.DpF(19f);
            Ico.Draw(g, IK.Share, new RectangleF(splitLeftRectF.X + (splitLeftRectF.Width - spIco) * 0.5f, splitLeftRectF.Y + (splitLeftRectF.Height - spIco) * 0.5f, spIco, spIco), lFg);
            bool ephemeralHeart = likeActiveAnim > 0.01f && likeActiveAnim < 0.99f;
            bool prevEph = MaterialIcons.EphemeralColorPass;
            if (ephemeralHeart) MaterialIcons.EphemeralColorPass = true;
            try
            {
                Ico.Draw(g, IsLiked ? IK.HeartFill : IK.Heart, new RectangleF(splitRightRectF.X + (splitRightRectF.Width - spIco) * 0.5f, splitRightRectF.Y + (splitRightRectF.Height - spIco) * 0.5f, spIco, spIco), rFg);
            }
            finally
            {
                if (ephemeralHeart) MaterialIcons.EphemeralColorPass = prevEph;
            }
        }
        else
        {
            int ia = Math.Max(0, Math.Min(255, (int)Math.Round(255f * ((lt - 0.5f) * 2f))));
            Color cFg = Color.FromArgb(ia, Util.Lerp(onSec, txt, lt));
            float spIco = Dimensions.DpF(18f);
            Ico.Draw(g, FullscreenLyrics ? IK.FullscreenExit : IK.Fullscreen, new RectangleF(splitLeftRectF.X + (splitLeftRectF.Width - spIco) * 0.5f, splitLeftRectF.Y + (splitLeftRectF.Height - spIco) * 0.5f, spIco, spIco), cFg);
            Ico.Draw(g, IK.MoreHoriz, new RectangleF(splitRightRectF.X + (splitRightRectF.Width - spIco) * 0.5f, splitRightRectF.Y + (splitRightRectF.Height - spIco) * 0.5f, spIco, spIco), cFg);
        }
    }

    void PaintPlayerTransportBand(Graphics g)
    {
        DrawTransportRow(g, AccentCol(), OnAccentCol());
    }

    void PaintPlayerBottomBand(Graphics g)
    {
        DrawBottomControlsRow(g, SecContCol(), OnSecCol());
    }

    void PaintPlayerModalOverlays(Graphics g)
    {
        PaintPlayerModalOverlays(g, false);
    }

    void PaintPlayerModalOverlays(Graphics g, bool gpuMode)
    {
        if (overlayMode != 7 || modalClosing) HideInAppSearchInputs();
        if (overlayMode == 5) DrawLyricsOptionsOverlay(g);
        else if (overlayMode == 7) DrawLyricsSearchOverlay(g);
        else if (overlayMode == 8) DrawLyricsProviderPickerOverlay(g, gpuMode);
    }

    void PaintPlayerForeground(Graphics g, Rectangle clipPad, bool wide, float lt, float fsT, bool skipGpuHandledLayers, bool skipSlider)
    {
        Color surf = SurfaceCol();

        // Top bar ([v] + sleep timer badge): smoothly fades out as lyrics enter
        float topAlpha = wide ? 1f : Math.Max(0f, 1f - lt * 1.4f);
        Rectangle topBand = !closeRect.IsEmpty
            ? (!sleepBadgeRect.IsEmpty ? Rectangle.Union(closeRect, sleepBadgeRect) : closeRect)
            : sleepBadgeRect;
        if (topAlpha > 0.02f && (topBand.IsEmpty || clipPad.IntersectsWith(Rectangle.Inflate(topBand, 4, 4))))
        {
            PaintPlayerTopBar(g, topAlpha);
        }

        // Upper Lyrics layer (delayed fade-in matching upstream fadeIn(400, delay 90ms))
        if (!wide && lt > 0.01f && !lyricRect.IsEmpty && clipPad.IntersectsWith(lyricRect))
        {
            float lyrAlpha = Math.Max(0f, Math.Min(1f, (lt - 0.12f) / 0.88f));
            if (lyrAlpha > 0.01f)
            {
                if (skipGpuHandledLayers)
                    DrawLyricsOverlays(g, lyrAlpha);
                else
                    DrawLyricsBox(g, lyrAlpha);
            }
        }

        // Shared-element Artwork Container: smoothly morphs from bigArtRect (20dp) <-> smallArtRect (8dp)
        if (!artRect.IsEmpty && clipPad.IntersectsWith(Rectangle.Inflate(artRect, 4, 4)))
        {
            if (ArtLoader.DisableImages)
            {
                float discAlpha = wide ? 1f : Math.Max(0f, 1f - lt * 1.4f);
                if (!skipGpuHandledLayers && discAlpha > 0.01f)
                    PaintPlayerVinylVisualizer(g, artRect, discAlpha);
            }
            else if (!skipGpuHandledLayers)
            {
                float artRadStart = Dimensions.DpF(12f);
                float artRadEnd = Dimensions.DpF(Theme.UiEnhancements ? 8f : 4f);
                int bigArtRad = Math.Max(4, (int)Math.Round(artRadStart));
                int artRad = Math.Max(4, (int)Math.Round(artRadStart + (artRadEnd - artRadStart) * lt));
                bool morphingArt = !wide && lt > 0.005f && lt < 0.995f && bigArtRect.Width > 1 && bigArtRect.Height > 1;
                if (!(morphingArt && Art != null && (prevArtSnap == null || artFadeT >= 0.999f)))
                {
                    using (GraphicsPath ap = Gfx.Round(artRect, artRad))
                    using (SolidBrush ab = new SolidBrush(surf))
                        g.FillPath(ab, ap);
                }

                int phSize = Math.Max(96, bigArtRect.Width > 0 ? bigArtRect.Width : artRect.Width);
                Bitmap show = Art ?? (phSize > 96
                    ? ArtLoader.PlaceholderLarge(Title + Artist, phSize)
                    : ArtLoader.Placeholder(Title + Artist));
                if (morphingArt)
                {
                    if (prevArtSnap != null && artFadeT < 0.999f)
                    {
                        Gfx.DrawScaledRoundImageAlpha(g, prevArtSnap, bigArtRect, bigArtRad, artRect, artRad, 1f);
                        if (artFadeT > 0.005f)
                            Gfx.DrawScaledRoundImageAlpha(g, show, bigArtRect, bigArtRad, artRect, artRad, artFadeT);
                    }
                    else
                    {
                        Gfx.DrawScaledRoundImageAlpha(g, show, bigArtRect, bigArtRad, artRect, artRad, 1f);
                    }
                }
                else if (prevArtSnap != null && artFadeT < 0.999f)
                {
                    Gfx.DrawRoundImage(g, prevArtSnap, artRect, artRad);
                    if (artFadeT > 0.005f)
                        Gfx.DrawRoundImageAlpha(g, show, artRect, artRad, artFadeT);
                }
                else
                {
                    Gfx.DrawRoundImage(g, show, artRect, artRad);
                }
            }

            PaintPlayerSeekBadge(g, lt);
        }

        // Unified Title & Artist Row + Split buttons
        Rectangle artBandRow = new Rectangle(artistRect.X, artistRect.Y, Math.Max(titleRect.Width, artistRect.Width), Math.Max(artistRect.Height, Dimensions.Dp(24)));
        Rectangle titleBand = !titleRect.IsEmpty ? Rectangle.Union(titleRect, artBandRow) : artBandRow;
        Rectangle splitBand = Rectangle.Inflate(Rectangle.Round(RectangleF.Union(splitLeftRectF, splitRightRectF)), 4, 4);
        Rectangle infoUnion = !titleBand.IsEmpty ? Rectangle.Union(Rectangle.Inflate(titleBand, 4, 4), splitBand) : splitBand;
        if (infoUnion.IsEmpty || clipPad.IntersectsWith(infoUnion))
            PaintPlayerInfoBand(g, wide, lt);

        if (wide && !lyricRect.IsEmpty && clipPad.IntersectsWith(lyricRect))
        {
            if (skipGpuHandledLayers)
                DrawLyricsOverlays(g, 1f);
            else
                DrawLyricsBox(g, 1f);
        }

        // Straight Material 3 Thick Slider + Timestamps (always visible!)
        Rectangle sliderBand = !sliderRect.IsEmpty
            ? Rectangle.Union(Rectangle.Inflate(sliderRect, 14, 18), Rectangle.Union(timeCurRect, timeTotRect))
            : Rectangle.Union(timeCurRect, timeTotRect);
        if (!skipSlider && (sliderBand.IsEmpty || clipPad.IntersectsWith(sliderBand)))
        {
            PaintPlayerSliderBand(g);
        }

        // Transport Row + Bottom Bar (slides out in FullscreenLyrics)
        if (playPillRect.IsEmpty || clipPad.IntersectsWith(new Rectangle(0, playPillRect.Y - 8, Width, playPillRect.Height + 16)))
            PaintPlayerTransportBand(g);
        if (!ShowInlineLyrics || !FullscreenLyrics || fsT < 0.96f || wide)
        {
            int botY = !queueOpenBtnRect.IsEmpty ? queueOpenBtnRect.Y : moreCircleRect.Y;
            int botH = Math.Max(queueOpenBtnRect.Height, moreCircleRect.Height);
            if (botH <= 0 || clipPad.IntersectsWith(new Rectangle(0, botY - 8, Width, botH + 16)))
                PaintPlayerBottomBand(g);
        }

        PaintPlayerModalOverlays(g);
    }

    void PaintPlayerSliderBand(Graphics g)
    {
        double curProg = draggingSeek ? dragSeekVal : Progress;
        Color acc = AccentCol();
        Color txt = TextCol();
        Color muted = MutedCol();
        Color slAct = acc;
        M3Sliders.DrawPlaybackSlider(g, sliderRect, curProg, 0.0, Theme.SliderStyle == 1 ? M3SliderStyle.Wavy : M3SliderStyle.Default,
            IsPlaying, draggingSeek, clock.Elapsed.TotalSeconds, slAct, Color.FromArgb(77, slAct));
        Txt.DrawExact(g, TimeCur, TimeFont, muted, timeCurRect, 0);
        Txt.DrawExact(g, TimeTot, TimeFont, muted, timeTotRect, 2);
        lastPaintedSliderProg = Progress;
        lastPaintedTimeCur = TimeCur;
        lastPaintedTimeTot = TimeTot;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        if (Width < 10 || Height < 10) return;
        if (!Direct2DEngine.IsActive && gpuPresenter != null) gpuPresenter.ReleaseTextures();
        ComputeRects();
        SyncChromeAnimStateIfNeeded();
        EnsureBg();
        bool wide = IsWideLayout();
        float lt = Math.Max(0f, Math.Min(1f, lyricsAnim));
        float fsT = Math.Max(0f, Math.Min(1f, fullscreenAnim));
        bool hasScrim = !wide && lt > 0.005f && (Theme.PlayerBgStyle == 1 || Theme.PlayerBgStyle == 2);
        if (prevBg != null && bgFadeT < 0.999f)
        {
            g.DrawImage(prevBg, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
            Gfx.DrawBitmapAlpha(g, bg, e.ClipRectangle, e.ClipRectangle, bgFadeT);
            if (hasScrim)
            {
                bool darkBackdrop = UsesDarkPlayerBackdrop();
                int topA = (int)Math.Round((darkBackdrop ? 105f : (Theme.LightMode ? 36f : 95f)) * lt);
                int botA = (int)Math.Round((darkBackdrop ? 160f : (Theme.LightMode ? 72f : 145f)) * lt);
                Color scrimBase = (!darkBackdrop && Theme.LightMode) ? Color.White : Color.Black;
                using (LinearGradientBrush sb = new LinearGradientBrush(
                    new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                    Color.FromArgb(topA, scrimBase), Color.FromArgb(botA, scrimBase), LinearGradientMode.Vertical))
                {
                    sb.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(sb, e.ClipRectangle);
                }
            }
        }
        else if (hasScrim)
        {
            EnsureScrimBg();
            if (lt >= 0.995f)
            {
                g.DrawImage(bgWithScrim, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
            }
            else
            {
                byte scrimA = (byte)Math.Max(1, Math.Min(255, (int)Math.Round(lt * 255f)));
                if (!Gfx.TryBlendStretchHBitmap(g, bgSmHbm, scrimSmHbm, scrimWorkHbm, scrimSmW, scrimSmH, new Rectangle(0, 0, Width, Height), scrimA))
                {
                    g.DrawImage(bg, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
                    bool darkBackdrop = UsesDarkPlayerBackdrop();
                    int topA = (int)Math.Round((darkBackdrop ? 105f : (Theme.LightMode ? 36f : 95f)) * lt);
                    int botA = (int)Math.Round((darkBackdrop ? 160f : (Theme.LightMode ? 72f : 145f)) * lt);
                    Color scrimBase = (!darkBackdrop && Theme.LightMode) ? Color.White : Color.Black;
                    using (LinearGradientBrush sb = new LinearGradientBrush(
                        new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height)),
                        Color.FromArgb(topA, scrimBase), Color.FromArgb(botA, scrimBase), LinearGradientMode.Vertical))
                    {
                        sb.WrapMode = WrapMode.TileFlipXY;
                        g.FillRectangle(sb, e.ClipRectangle);
                    }
                }
            }
        }
        else
        {
            g.DrawImage(bg, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        Rectangle clipPad = Rectangle.Inflate(e.ClipRectangle, 2, 2);
        PaintPlayerForeground(g, clipPad, wide, lt, fsT, false, false);
    }

    public Color GetMorphSurfaceColor()
    {
        Color bgSolid = BgCol();
        int bgStyle = Theme.PlayerBgStyle;
        if (bgStyle == 1)
            return Util.Lerp(bgSolid, Color.Black, Theme.LightMode ? 0.12 : 0.35);
        if (bgStyle == 2)
        {
            Color gradBase = Theme.LightMode ? Util.Lerp(Color.FromArgb(18, 18, 24), AccentCol(), 0.20) : bgSolid;
            return Util.Lerp(gradBase, AccentCol(), 0.11);
        }
        return bgSolid;
    }

    public Bitmap RenderMorphSnapshot(int w, int h)
    {
        if (w < 10 || h < 10) return null;
        if (Width != w || Height != h) Size = new Size(w, h);
        ComputeRects();
        if (!Visible) botStateSynced = false;
        SyncChromeAnimStateIfNeeded();
        EnsureBg();
        bool wide = IsWideLayout();
        float lt = Math.Max(0f, Math.Min(1f, lyricsAnim));
        float fsT = Math.Max(0f, Math.Min(1f, fullscreenAnim));
        bool hasScrim = !wide && lt > 0.005f && (Theme.PlayerBgStyle == 1 || Theme.PlayerBgStyle == 2);

        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            Rectangle full = new Rectangle(0, 0, w, h);
            if (hasScrim)
            {
                EnsureScrimBg();
                if (lt >= 0.995f && bgWithScrim != null)
                {
                    g.DrawImage(bgWithScrim, full, full, GraphicsUnit.Pixel);
                }
                else if (bg != null)
                {
                    g.DrawImage(bg, full, full, GraphicsUnit.Pixel);
                    bool darkBackdrop = UsesDarkPlayerBackdrop();
                    int topA = (int)Math.Round((darkBackdrop ? 105f : (Theme.LightMode ? 36f : 95f)) * lt);
                    int botA = (int)Math.Round((darkBackdrop ? 160f : (Theme.LightMode ? 72f : 145f)) * lt);
                    Color scrimBase = (!darkBackdrop && Theme.LightMode) ? Color.White : Color.Black;
                    using (LinearGradientBrush sb = new LinearGradientBrush(full, Color.FromArgb(topA, scrimBase), Color.FromArgb(botA, scrimBase), LinearGradientMode.Vertical))
                    {
                        sb.WrapMode = WrapMode.TileFlipXY;
                        g.FillRectangle(sb, full);
                    }
                }
            }
            else if (bg != null)
            {
                g.DrawImage(bg, full, full, GraphicsUnit.Pixel);
            }
            else
            {
                g.Clear(BgCol());
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            PaintPlayerForeground(g, full, wide, lt, fsT, false, false);
        }
        return bmp;
    }
}
