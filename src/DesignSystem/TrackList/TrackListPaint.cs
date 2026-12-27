using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

partial class TrackList
{
    Point frameMouse;

    public void PaintUnderlay(Graphics g, Rectangle rectInList)
    {
        if (g == null || rectInList.Width <= 0 || rectInList.Height <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.CompositingQuality = CompositingQuality.HighSpeed;
        g.InterpolationMode = InterpolationMode.Bilinear;

        GraphicsState st = g.Save();
        Point prevFm = frameMouse;
        bool prevFastQ = Gfx.FastScrollQuality;
        Gfx.BeginPaintFrame(IsScrolling, false);
        Rectangle prevActiveClip = activePaintClip;
        frameMouse = new Point(-9999, -9999);
        paintingUnderlay = true;
        activePaintClip = rectInList;
        try
        {
            Rectangle dstClip = new Rectangle(0, 0, Math.Max(1, rectInList.Width), Math.Max(1, rectInList.Height));
            g.SetClip(dstClip, CombineMode.Intersect);
            Form hostF = Theme.HasCustomBg ? FindForm() : null;
            int hw = (hostF != null && hostF.ClientSize.Width > 0) ? hostF.ClientSize.Width : Width;
            int hh = (hostF != null && hostF.ClientSize.Height > 0) ? hostF.ClientSize.Height : Height;
            if (!Theme.DrawCustomBgGdi(g, hw, hh, Left + rectInList.X, Top + rectInList.Y, Theme.Bg))
            {
                using (SolidBrush bg = new SolidBrush(Theme.Bg))
                    g.FillRectangle(bg, dstClip);
            }

            if (Rows.Count == 0) return;

            g.TranslateTransform(-rectInList.X, -rectInList.Y);
            bool hasHero = Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero;
            int imgH = hasHero ? GetHeroImageHeight() : 0;
            if (hasHero) DrawHeroBackdropStrip(g, Rows[0], imgH, rectInList, false);

            GraphicsState rowClipGs = null;
            if (hasHero && heroAppBarProgress >= 0.99f)
            {
                int topBarH = GetHeroTopBarHeight();
                rowClipGs = g.Save();
                g.SetClip(new Rectangle(0, topBarH, Width, Math.Max(0, Height - topBarH)), CombineMode.Intersect);
            }
            int first = IndexAt(scroll + rectInList.Top);
            if (first < 0) first = 0;
            for (int i = first; i < Rows.Count && tops[i] - scroll < rectInList.Bottom; i++)
            {
                int y = tops[i] - scroll;
                int rh = tops[i + 1] - tops[i];
                if (y + rh < rectInList.Top || y > rectInList.Bottom) continue;
                DrawRow(g, i, y);
            }
            if (rowClipGs != null) g.Restore(rowClipGs);
        }
        finally
        {
            activePaintClip = prevActiveClip;
            paintingUnderlay = false;
            frameMouse = prevFm;
            Gfx.EndPaintFrame(prevFastQ);
            g.Restore(st);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        if (!Direct2DEngine.IsActive && gpuPresenter != null) ReleaseGpuResources();
        else if (gpuPresenter != null) gpuPresenter.ClearTiles();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.CompositingQuality = CompositingQuality.HighSpeed;
        g.InterpolationMode = InterpolationMode.Bilinear;
        if (!Theme.DrawCustomBgForControl(g, this, Theme.Bg))
            g.Clear(Theme.Bg);
        sawShimmer = false;
        Point fabMouse = (mouseIn && !IsScrolling) ? lastMouse : new Point(-9999, -9999);
        frameMouse = IsPointOverActiveFab(fabMouse) ? new Point(-9999, -9999) : fabMouse;

        if (Rows.Count == 0)
        {
            if (skeleton) DrawSkeleton(g, 0);
            else Txt.Draw(g, EmptyText, Theme.HeadFont, Theme.Muted, new RectangleF(20, 0, Width - 40, Math.Min(Height, 300)), 1);
            if (paintedShimmer) { paintedShimmer = false; UpdateTimer(); }
            return;
        }

        Rectangle clip = e.ClipRectangle;
        if (clip.IsEmpty) clip = ClientRectangle;
        bool fullFramePaint = clip.Width >= Width - 8 && clip.Height >= Height - 8;
        bool prevFastQ = Gfx.FastScrollQuality;
        Gfx.BeginPaintFrame(IsScrolling, true);
        Rectangle prevActiveClip = activePaintClip;
        activePaintClip = clip;
        try
        {
        bool hasHero = Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero;
        int imgH = hasHero ? GetHeroImageHeight() : 0;
        if (hasHero) DrawHeroBackdropStrip(g, Rows[0], imgH, clip, true);

        GraphicsState enterGs = null;
        if (enterAnim < 0.999f)
        {
            enterGs = g.Save();
            if (!hasHero) g.TranslateTransform(0f, (1f - enterAnim) * 14f);
        }

        GraphicsState rowClipGs = null;
        if (hasHero && heroAppBarProgress >= 0.99f)
        {
            int topBarH = GetHeroTopBarHeight();
            rowClipGs = g.Save();
            g.SetClip(new Rectangle(0, topBarH, Width, Math.Max(0, Height - topBarH)), CombineMode.Intersect);
        }
        int first = IndexAt(scroll);
        if (first < 0) first = 0;
        bool paintedLibSlot = false;
        for (int i = first; i < Rows.Count && tops[i] - scroll < Height; i++)
        {
            int y = tops[i] - scroll;
            int rh = tops[i + 1] - tops[i];
            if (Rows[i].IsLibrarySearchSpacer) paintedLibSlot = true;
            if (y + rh < clip.Top || y > clip.Bottom) continue;
            if (dragReorder && i == dragReorderRow)
            {
                int rowMarginX = GetRowMarginX(i);
                RectangleF slotRf = new RectangleF(rowMarginX, y + 1.5f, Width - rowMarginX * 2 - BarW(), CurrentTrackH - 3f);
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(20, Theme.Text)))
                    Gfx.FillRoundF(g, slotRf, Dimensions.DpF(16f), sb);
                using (Pen sp = new Pen(Color.FromArgb(65, Theme.OutlineVariant), 1f))
                using (GraphicsPath gp = Gfx.RoundF(slotRf, Dimensions.DpF(16f)))
                    g.DrawPath(sp, gp);
                continue;
            }
            DrawRow(g, i, y);
        }
        if (fullFramePaint && !paintedLibSlot && !paintingUnderlay && LibrarySearchSlotPainted != null)
            LibrarySearchSlotPainted(-1000);
        if (rowClipGs != null) g.Restore(rowClipGs);

        if (dragReorder && dragReorderRow >= 0 && dragReorderRow < Rows.Count)
        {
            int floatY = Math.Max(0, Math.Min(Math.Max(0, Height - bottomContentPad - CurrentTrackH), dragReorderMouseY - dragReorderGrabOffY));
            int rowMarginX = GetRowMarginX(dragReorderRow);
            RectangleF fRf = new RectangleF(rowMarginX, floatY + 1.5f, Width - rowMarginX * 2 - BarW(), CurrentTrackH - 3f);
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(64, 0, 0, 0)))
                Gfx.FillRoundF(g, new RectangleF(fRf.X, fRf.Y + 3f, fRf.Width, fRf.Height), Dimensions.DpF(16f), sh);
            DrawRow(g, dragReorderRow, floatY);
        }

        if (skeleton) DrawSkeleton(g, tops[Rows.Count] - scroll);
        if (NearEnd != null && Rows.Count > 0 && nearEndFor != Rows.Count && scroll + Height >= contentH - 500)
        {
            nearEndFor = Rows.Count;
            BeginInvoke(NearEnd);
        }

        if (enterGs != null)
        {
            g.Restore(enterGs);
            int fadeA = Math.Max(0, Math.Min(255, (int)Math.Round(225f * (1f - enterAnim))));
            if (fadeA > 0)
            {
                using (SolidBrush fadeB = new SolidBrush(Color.FromArgb(fadeA, Theme.Bg)))
                    g.FillRectangle(fadeB, ClientRectangle);
            }
        }

        if (hasHero && confetti.Count > 0)
        {
            for (int cIdx = 0; cIdx < confetti.Count; cIdx++)
            {
                HeroConfetti p = confetti[cIdx];
                int ca = Math.Max(0, Math.Min(255, (int)(255f * p.Alpha)));
                if (ca <= 0) continue;
                GraphicsState pgs = g.Save();
                g.TranslateTransform(p.X, p.Y);
                g.RotateTransform(p.Rot * 57.2958f);
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(ca, p.Col)))
                    g.FillRectangle(cb, -p.Size * 0.5f, -p.Size * 0.35f, p.Size, p.Size * 0.7f);
                g.Restore(pgs);
            }
        }

        // Floating Shuffle FAB + Recognition SmallFAB on Home only (HomeScreen.kt: FAB 56dp + SmallFAB 40dp)
        Point mouse = fabMouse;
        int fabBottomEdge = Math.Max(12, Height - bottomContentPad);
        M3ButtonColors fabColors = M3ButtonColors.ResolveFab(false);
        if (ShowShuffleFab)
        {
            int rightMargin = Dimensions.Dp(16);
            int botMargin = Dimensions.Dp(16);
            int shufSize = M3Buttons.FabDimensionPx(M3FabSize.Regular);
            fabShuffleRect = new Rectangle(Width - rightMargin - shufSize, fabBottomEdge - shufSize - botMargin, shufSize, shufSize);

            if (clip.IntersectsWith(fabShuffleRect))
            {
                bool hotShuf = fabShuffleRect.Contains(mouse);
                M3Buttons.DrawFab(g, fabShuffleRect, M3FabSize.Regular, IK.Shuffle, null,
                    fabColors.Container, fabColors.Content, hotShuf ? 1f : 0f, 0f, false);
            }

            if (ShowRecognitionFab)
            {
                int recSize = M3Buttons.FabDimensionPx(M3FabSize.Small);
                int recGap = Dimensions.Dp(12);
                fabRecognitionRect = new Rectangle(fabShuffleRect.X + (shufSize - recSize) / 2, fabShuffleRect.Y - recGap - recSize, recSize, recSize);
                if (clip.IntersectsWith(fabRecognitionRect))
                {
                    bool hotRec = fabRecognitionRect.Contains(mouse);
                    M3Buttons.DrawFab(g, fabRecognitionRect, M3FabSize.Small, IK.Mic, null,
                        fabColors.Container, fabColors.Content, hotRec ? 1f : 0f, 0f, false);
                }
            }
            else
            {
                fabRecognitionRect = Rectangle.Empty;
            }
        }
        else if (ShowRecognitionFab)
        {
            fabShuffleRect = Rectangle.Empty;
            int rightMargin = Dimensions.Dp(16);
            int botMargin = Dimensions.Dp(16);
            int recSize = M3Buttons.FabDimensionPx(M3FabSize.Regular);
            fabRecognitionRect = new Rectangle(Width - rightMargin - recSize, fabBottomEdge - recSize - botMargin, recSize, recSize);
            if (clip.IntersectsWith(fabRecognitionRect))
            {
                bool hotRec = fabRecognitionRect.Contains(mouse);
                M3Buttons.DrawFab(g, fabRecognitionRect, M3FabSize.Regular, IK.Mic, null,
                    fabColors.Container, fabColors.Content, hotRec ? 1f : 0f, 0f, false);
            }
        }
        else
        {
            fabShuffleRect = Rectangle.Empty;
            fabRecognitionRect = Rectangle.Empty;
        }

        if (ShowLibraryFab)
        {
            string label;
            IK fabIcon;
            float expandT;
            fabLibraryRect = ComputeLibraryFabRect(fabBottomEdge, out label, out fabIcon, out expandT);
            if (clip.IntersectsWith(fabLibraryRect))
            {
                RectangleF rf = new RectangleF(fabLibraryRect.X + 0.5f, fabLibraryRect.Y + 0.5f, fabLibraryRect.Width - 1f, fabLibraryRect.Height - 1f);
                bool hotLib = fabLibraryHover || fabLibraryRect.Contains(mouse);
                DrawAnimatedLibraryFab(g, rf, fabIcon, label, expandT, hotLib, fabLibraryPressed);
            }
        }
        else
        {
            fabLibraryRect = Rectangle.Empty;
        }

        // Collapsible TopAppBar overlay on Artist Hero page (ArtistScreen.kt:586-639)
        if (hasHero)
        {
            int topH = GetHeroTopBarHeight();
            int btnSz = Dimensions.Dp(40);
            int btnY = (topH - btnSz) / 2;
            float icoSz = Dimensions.DpF(22f);
            float icoOff = (btnSz - icoSz) * 0.5f;
            bool compactBar = Width < Dimensions.Dp(600);

            heroBackRect = new Rectangle(Dimensions.Dp(12), btnY, btnSz, btnSz);
            if (compactBar)
            {
                heroMoreRect = (HeroMenuClicked != null) ? new Rectangle(Width - Dimensions.Dp(10) - btnSz, btnY, btnSz, btnSz) : Rectangle.Empty;
            }
            else
            {
                if (first > 0) heroMoreRect = Rectangle.Empty;
            }

            if (clip.Top < topH + 2)
            {
                float prog = Math.Max(0f, Math.Min(1f, heroAppBarProgress));
                int topAlpha = (int)Math.Round(255f * prog);
                if (topAlpha > 2)
                {
                    SmoothingMode prevSm = g.SmoothingMode;
                    g.SmoothingMode = SmoothingMode.None;
                    using (SolidBrush topBarBrush = new SolidBrush(Color.FromArgb(topAlpha, Theme.Bg)))
                        g.FillRectangle(topBarBrush, new Rectangle(-1, -1, Width + 2, topH + 2));
                    g.SmoothingMode = prevSm;
                }
                Color iconCol = Util.Lerp(Color.White, Theme.Text, prog);
                int scrimAlpha = Math.Max(0, (int)Math.Round(102f * (1f - prog)));

                bool hotBack = heroBackRect.Contains(mouse);
                if (scrimAlpha > 2)
                {
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(scrimAlpha, 0, 0, 0)))
                        g.FillEllipse(sb, heroBackRect);
                }
                if (hotBack)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(42, 255, 255, 255)))
                        g.FillEllipse(hb, heroBackRect);
                }
                Ico.Draw(g, IK.Back, new RectangleF(heroBackRect.X + icoOff, heroBackRect.Y + icoOff, icoSz, icoSz), iconCol);

                if (compactBar && !heroMoreRect.IsEmpty)
                {
                    bool hotMore = heroMoreRect.Contains(mouse);
                    if (scrimAlpha > 2)
                    {
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(scrimAlpha, 0, 0, 0)))
                            g.FillEllipse(sb, heroMoreRect);
                    }
                    if (hotMore)
                    {
                        using (SolidBrush hb = new SolidBrush(Color.FromArgb(42, 255, 255, 255)))
                            g.FillEllipse(hb, heroMoreRect);
                    }
                    Ico.Draw(g, IK.More, new RectangleF(heroMoreRect.X + icoOff, heroMoreRect.Y + icoOff, icoSz, icoSz), iconCol);
                }

                if (topAlpha > 4)
                {
                    int titleX = heroBackRect.Right + Dimensions.Dp(10);
                    int titleRight = (!heroMoreRect.IsEmpty && compactBar) ? heroMoreRect.Left - Dimensions.Dp(8) : Width - Dimensions.Dp(16);
                    Txt.DrawTopBarTitle(g, Rows[0].Head ?? "", Theme.BigTitle, Color.FromArgb(topAlpha, Theme.Text), titleX, 0f, Math.Max(40, titleRight - titleX), topH);
                }
            }
        }
        else
        {
            heroBackRect = Rectangle.Empty;
            heroMoreRect = Rectangle.Empty;
            heroUnblockRect = Rectangle.Empty;
        }

        if (fullFramePaint && sawShimmer != paintedShimmer)
        {
            paintedShimmer = sawShimmer;
            UpdateTimer();
        }
        if (!IsScrolling && Gfx.PendingHqUpgrade)
        {
            needHqUpgradePass = true;
            Anim.Wake();
        }
        else if (!Gfx.PendingHqUpgrade)
        {
            needHqUpgradePass = false;
        }
        }
        finally
        {
            activePaintClip = prevActiveClip;
            Gfx.EndPaintFrame(prevFastQ);
        }
    }

    void DrawHeroBackdropStrip(Graphics g, Row r0, int imgH, Rectangle clip, bool allowShimmer)
    {
        if (ArtLoader.DisableImages || r0 == null || imgH <= 0) return;
        bool squareHeader = Width < Dimensions.Dp(600);
        float coverTop = Math.Max(0f, (float)imgH - scroll);
        float sheetRadius = Math.Min(28f, coverTop);

        if (coverTop > 0.5f && clip.Top < (int)Math.Ceiling(coverTop + sheetRadius) + 2)
        {
            string artKey = squareHeader ? (r0.ImgKey ?? r0.BannerImgKey) : (r0.BannerImgKey ?? r0.ImgKey);
            Bitmap heroImg = null;
            if (!string.IsNullOrEmpty(artKey))
            {
                heroImg = squareHeader
                    ? (ArtLoader.GetHero(artKey) ?? ArtLoader.GetBanner(artKey))
                    : (ArtLoader.GetBanner(artKey) ?? ArtLoader.GetHero(r0.ImgKey ?? artKey));
            }
            bool loadingArt = allowShimmer && (r0.ImgPending || (!string.IsNullOrEmpty(artKey) && (squareHeader ? ArtLoader.IsHeroLoading(artKey) : ArtLoader.IsBannerLoading(artKey))));
            int visH = Math.Min(imgH, (int)Math.Ceiling(coverTop + sheetRadius) + 2);
            if (heroImg != null)
            {
                Bitmap strip = GetOrBuildHeroStrip(heroImg, Math.Max(1, Width), Math.Max(1, imgH), squareHeader);
                g.DrawImage(strip, new Rectangle(0, 0, Width, visH), new Rectangle(0, 0, Width, visH), GraphicsUnit.Pixel);
            }
            else if (loadingArt)
            {
                sawShimmer = true;
                double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                Shimmer(g, new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, imgH)), 0, ph, 0);
            }
            else
            {
                using (SolidBrush sb = new SolidBrush(Theme.SurfaceHigh))
                    g.FillRectangle(sb, new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, imgH)));
                if (allowShimmer)
                {
                    float icoSz = squareHeader ? 54f : 64f;
                    Ico.Draw(g, IK.Person, new RectangleF(Width / 2f - icoSz * 0.5f, imgH / 2f - icoSz * 0.5f, icoSz, icoSz), Theme.Muted);
                }
            }
        }

        if (coverTop < Height && clip.Bottom > coverTop - 1f && clip.Top < (int)Math.Ceiling(coverTop + sheetRadius) + 2)
        {
            using (SolidBrush sheetBrush = new SolidBrush(Theme.Bg))
            {
                if (sheetRadius >= 1f)
                    Gfx.FillRoundF(g, new RectangleF(0f, coverTop, Width, Height - coverTop + sheetRadius + 4f), sheetRadius, sheetBrush);
                else
                    g.FillRectangle(sheetBrush, -1f, coverTop, Width + 2f, Height - coverTop + 4f);
            }
        }
    }

    // Shimmer loading placeholders (list & grid rows)
    void DrawSkeleton(Graphics g, int y0)
    {
        sawShimmer = true;
        double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
        int barRad = Dimensions.Dp(4);
        if (SkeletonHome)
        {
            int pad = Dimensions.GridScreenPadding;
            int hdrY = y0 + Dimensions.Dp(12);
            Shimmer(g, new Rectangle(pad, hdrY, Dimensions.Dp(124), Dimensions.Dp(18)), Dimensions.Dp(6), ph, 0);

            int sdAvailW, sdGap, tileS, rowStride;
            GetSpeedDialMetrics(out sdAvailW, out sdGap, out tileS, out rowStride);
            int tileRad = Dimensions.Dp(12);
            int sdY = hdrY + Dimensions.Dp(28);
            for (int r = 0; r < 3; r++)
            {
                int ty = sdY + r * rowStride;
                if (ty > Height) break;
                for (int c = 0; c < 3; c++)
                {
                    int tx = pad + c * (tileS + sdGap);
                    Shimmer(g, new Rectangle(tx, ty, tileS, tileS), tileRad, ph, r * 3 + c);
                }
            }

            int dotsY = sdY + 3 * rowStride + Dimensions.Dp(4);
            if (dotsY < Height)
            {
                int dotD = Dimensions.Dp(7);
                int dotGap = Dimensions.Dp(7);
                int pillW = Dimensions.Dp(18);
                int totalDotW = pillW + dotGap * 2 + dotD * 2;
                int dotX = (Width - BarW() - totalDotW) / 2;
                Shimmer(g, new Rectangle(dotX, dotsY, pillW, dotD), dotD / 2, ph, 10);
                Shimmer(g, new Rectangle(dotX + pillW + dotGap, dotsY, dotD, dotD), dotD / 2, ph, 11);
                Shimmer(g, new Rectangle(dotX + pillW + dotGap * 2 + dotD, dotsY, dotD, dotD), dotD / 2, ph, 12);
            }

            int shelfHdrY = dotsY + Dimensions.Dp(24);
            if (shelfHdrY < Height)
            {
                Shimmer(g, new Rectangle(pad, shelfHdrY, Dimensions.Dp(156), Dimensions.Dp(18)), Dimensions.Dp(6), ph, 13);
                int sAvailW;
                M3CarouselSpec shSpec = GetCardShelfSpec(false, out sAvailW);
                int cardY = shelfHdrY + Dimensions.Dp(28);
                if (cardY < Height)
                {
                    int tH = Dimensions.Dp(13);
                    int sH = Dimensions.Dp(11);
                    M3Carousel.ComputeLayout(sAvailW, 6, 0f, shSpec, pad, cardY, shelfLayoutScratch);
                    for (int c = 0; c < shelfLayoutScratch.Count; c++)
                    {
                        M3CarouselItemLayout it = shelfLayoutScratch[c];
                        Shimmer(g, it.MaskRect, it.CornerRadius, ph, 14 + c);
                        if (it.CaptionAlpha > 0.3f)
                        {
                            int cw = Math.Max(16, it.MaskRect.Width);
                            Shimmer(g, new Rectangle(it.MaskRect.X, it.MaskRect.Bottom + Dimensions.Dp(6), (int)(cw * 0.78f), tH), barRad, ph, 14 + c);
                            Shimmer(g, new Rectangle(it.MaskRect.X, it.MaskRect.Bottom + Dimensions.Dp(23), (int)(cw * 0.48f), sH), barRad, ph, 14 + c);
                        }
                    }
                }
            }
            return;
        }
        if (SkeletonGrid)
        {
            int availW, cols, gap, cardW, artH;
            GetGridMetrics(false, out availW, out cols, out gap, out cardW, out artH);
            int startX = Dimensions.GridScreenPadding;
            int rowStride = cardW + Dimensions.Dp(54);
            int gridRad = Dimensions.Dp(10);
            int gTitleH = Dimensions.Dp(14);
            int gSubH = Dimensions.Dp(12);
            for (int r = 0; r < 3; r++)
            {
                int cy = y0 + Dimensions.Dp(8) + r * rowStride;
                if (cy > Height) break;
                for (int c = 0; c < cols; c++)
                {
                    int cx = startX + c * (cardW + gap);
                    Shimmer(g, new Rectangle(cx, cy, cardW, cardW), gridRad, ph, r * cols + c);
                    Shimmer(g, new Rectangle(cx, cy + cardW + Dimensions.Dp(10), (int)(cardW * 0.78), gTitleH), barRad, ph, r * cols + c);
                    Shimmer(g, new Rectangle(cx, cy + cardW + Dimensions.Dp(28), (int)(cardW * 0.48), gSubH), barRad, ph, r * cols + c);
                }
            }
            return;
        }
        int bw = BarW();
        int rowH = SongRowComponent.RowHeight;
        int marginX = SongRowComponent.RowMarginX(false);
        int artPad = SongRowComponent.ArtPaddingX(false);
        int artSz = SongRowComponent.ArtSize;
        int artRad = SongRowComponent.ArtCornerRadius;
        int titleBarH = Dimensions.Dp(13);
        int subBarH = Dimensions.Dp(10);
        int rows = Math.Max(3, Math.Min(12, (Height - y0) / rowH + 1));
        for (int r = 0; r < rows; r++)
        {
            int y = y0 + r * rowH;
            if (y > Height) break;
            RectangleF rowRf = SongRowComponent.ComputeRowBounds(marginX, y, Width, bw, rowH);
            Rectangle artRect = new Rectangle(
                (int)Math.Round(rowRf.X) + artPad,
                (int)Math.Round(rowRf.Y + (rowRf.Height - artSz) * 0.5f),
                artSz, artSz);
            Rectangle moreR = SongRowComponent.ComputeMoreRect(rowRf, false);
            int tx = artRect.Right + SongRowComponent.ArtToTextGap;
            RectangleF titleRf, subRf;
            SongRowComponent.ComputeTextLayout(rowRf, tx, moreR.Left - Dimensions.Dp(6), out titleRf, out subRf);
            int tBarW = Math.Max(Dimensions.Dp(80), (int)(titleRf.Width * (0.64f + (r % 3) * 0.08f)));
            int sBarW = Math.Max(Dimensions.Dp(56), (int)(subRf.Width * (0.42f + (r % 2) * 0.10f)));
            int tBarY = (int)Math.Round(titleRf.Y + (titleRf.Height - titleBarH) * 0.5f);
            int sBarY = (int)Math.Round(subRf.Y + (subRf.Height - subBarH) * 0.5f);
            Shimmer(g, artRect, artRad, ph, r);
            Shimmer(g, new Rectangle(tx, tBarY, tBarW, titleBarH), barRad, ph, r);
            Shimmer(g, new Rectangle(tx, sBarY, sBarW, subBarH), barRad, ph, r);
        }
    }

    void Shimmer(Graphics g, Rectangle rc, int rad, double ph, int row)
    {
        double wave = 0.5 + 0.5 * Math.Sin(ph - rc.X / 140.0 - row * 0.45);
        Color c = Util.Lerp(Theme.SurfaceHigh, Theme.SurfaceTop, wave);
        using (GraphicsPath p = Gfx.Round(rc, rad))
        using (SolidBrush b = new SolidBrush(c))
            g.FillPath(b, p);
    }

    void DrawEqColor(Graphics g, Rectangle art, Color col)
    {
        float sz = Math.Min(20f, Math.Min(art.Width, art.Height) * 0.50f);
        float bx = art.X + (art.Width - sz) * 0.5f;
        float by = art.Y + (art.Height - sz) * 0.5f;
        Gfx.DrawNowPlayingBars(g, new RectangleF(bx, by, sz, sz), col, playing, sw.ElapsedMilliseconds / 1000.0);
    }

    static Font BannerFont { get { return Theme.PxFont("Segoe UI", 17f, FontStyle.Regular); } }
    static Font HeroWideFont { get { return Theme.PxFont("Segoe UI", 22f, FontStyle.Bold); } }
    static Font HeroMedFont { get { return Theme.PxFont("Segoe UI", 17.5f, FontStyle.Bold); } }
    static Font HeroCompactFont { get { return Theme.PxFont("Segoe UI", 15f, FontStyle.Bold); } }
    static Font AboutNameFont { get { return Theme.PxFont("Segoe UI", 18.5f, FontStyle.Bold); } }
    static Font LatestTitleWideFont { get { return Theme.PxFont("Segoe UI", 13.5f, FontStyle.Bold); } }
    static Font LatestTitleCompactFont { get { return Theme.PxFont("Segoe UI", 11.5f, FontStyle.Bold); } }
    static Font NavTitleFont { get { return Theme.PxFont("Segoe UI", 14.5f, FontStyle.Bold); } }
    static Font AlbumTitleFont { get { return Theme.PxFont("Segoe UI", 16.5f, FontStyle.Bold); } }

    void DrawArtistPlaceholderCircle(Graphics g, Rectangle rc)
    {
        using (SolidBrush sb = new SolidBrush(Theme.SurfaceHigh))
            g.FillEllipse(sb, rc);
        int icoSz = Math.Max(18, Math.Min(44, (int)Math.Round(rc.Width * 0.42)));
        Ico.Draw(g, IK.Person, new RectangleF(rc.X + (rc.Width - icoSz) / 2f, rc.Y + (rc.Height - icoSz) / 2f, icoSz, icoSz), Theme.Muted);
    }

    void DrawBiasedCoverImage(Graphics g, Bitmap img, Rectangle dest, int radius, float verticalBias)
    {
        if (img == null || dest.Width <= 1 || dest.Height <= 1) return;
        double srcAspect = (double)img.Width / Math.Max(1, img.Height);
        double dstAspect = (double)dest.Width / Math.Max(1, dest.Height);
        Rectangle src;
        if (srcAspect > dstAspect)
        {
            int newW = Math.Max(1, (int)Math.Round(img.Height * dstAspect));
            int sx = Math.Max(0, (img.Width - newW) / 2);
            src = new Rectangle(sx, 0, Math.Min(img.Width - sx, newW), img.Height);
        }
        else
        {
            float tY = Math.Max(0f, Math.Min(1f, (verticalBias + 1f) * 0.5f));
            int newH = Math.Max(1, (int)Math.Round(img.Width / dstAspect));
            int sy = Math.Max(0, (int)Math.Round((img.Height - newH) * tY));
            src = new Rectangle(0, sy, img.Width, Math.Min(img.Height - sy, newH));
        }
        src = Rectangle.Intersect(src, new Rectangle(0, 0, img.Width, img.Height));
        if (src.Width <= 0 || src.Height <= 0) return;

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using (ImageAttributes ia = new ImageAttributes())
        {
            ia.SetWrapMode(WrapMode.TileFlipXY);
            if (radius <= 0)
            {
                g.SetClip(dest, CombineMode.Intersect);
                g.DrawImage(img, dest, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            else
            {
                using (TextureBrush tb = new TextureBrush(img, src, ia))
                {
                    tb.TranslateTransform(dest.X, dest.Y);
                    tb.ScaleTransform(dest.Width / (float)src.Width, dest.Height / (float)src.Height);
                    using (GraphicsPath gp = Gfx.Round(dest, radius))
                        g.FillPath(tb, gp);
                }
            }
        }
        g.Restore(st);
    }
}
