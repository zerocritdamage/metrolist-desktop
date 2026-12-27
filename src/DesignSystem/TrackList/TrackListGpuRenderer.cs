using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

// ===============================================================
//  Direct2D Hardware HWND Scroll Presenter for TrackList
//  Caches per-row VRAM tiles inside Direct2DPresenter so vertical
//  scrolling only composites cached GPU textures with zero CPU
//  redrawn rows or GDI GetDC locks.
// ===============================================================
partial class TrackList
{
    Direct2DPresenter gpuPresenter;
    Bitmap gpuTileScratch;
    Bitmap gpuFabScratch;
    string gpuFabSig = "";
    int gpuFabGen = 0;
    Bitmap gpuHeroTopScratch;
    string gpuHeroTopSig = "";
    int gpuHeroTopGen = 0;
    bool gpuSkipCookieDraw = false;
    Bitmap gpuCookieScratch;
    string gpuCookieSig = "";
    int gpuCookieGen = 0;
    int artLoadedGen = 0;

    public void NotifyArtLoaded()
    {
        artLoadedGen++;
        contentVersion++;
    }

    void ReleaseHeroGpuScratch()
    {
        if (gpuHeroTopScratch != null) { gpuHeroTopScratch.Dispose(); gpuHeroTopScratch = null; }
        gpuHeroTopSig = "";
        gpuHeroTopGen++;
    }

    void ReleaseGpuResources()
    {
        if (gpuPresenter != null) gpuPresenter.ReleaseTextures();
        if (gpuTileScratch != null) { gpuTileScratch.Dispose(); gpuTileScratch = null; }
        if (gpuFabScratch != null) { gpuFabScratch.Dispose(); gpuFabScratch = null; }
        if (gpuCookieScratch != null) { gpuCookieScratch.Dispose(); gpuCookieScratch = null; }
        gpuFabSig = "";
        gpuFabGen++;
        gpuCookieSig = "";
        gpuCookieGen++;
        ReleaseHeroGpuScratch();
    }

    public void ReleaseTransientGpuMemory()
    {
        ReleaseGpuResources();
    }

    public void TrimIdleScratch()
    {
        if (gpuTileScratch != null && (gpuTileScratch.Height > Dimensions.Dp(260) || !CanUseGpuScroll()))
        {
            gpuTileScratch.Dispose();
            gpuTileScratch = null;
        }
    }

    void DisposeGpuResources()
    {
        ReleaseGpuResources();
        if (gpuPresenter != null) { gpuPresenter.Dispose(); gpuPresenter = null; }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) ReleaseGpuResources();
    }

    bool CanUseGpuScroll()
    {
        if (!Direct2DEngine.IsActive || Direct2DPresenter.IsInContentionBackoff ||
            IsDisposed || !IsHandleCreated || !Visible ||
            Width < 10 || Height < 10 || DesignMode ||
            Rows.Count == 0 || skeleton || dragReorder)
            return false;

        int maxTileH = maxRowH;
        if (Rows[0].Banner && Rows[0].Hero)
        {
            if (confettiActive) return false;
            int detailsH = GetHeroDetailsHeight(Rows[0]);
            maxTileH = detailsH;
            for (int i = 1; i < Rows.Count; i++)
            {
                int rh = tops[i + 1] - tops[i];
                if (rh > maxTileH) maxTileH = rh;
            }
        }
        return maxTileH <= Math.Max(Height + Dimensions.Dp(120), 960);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x000F && CanUseGpuScroll())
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

    bool RowHasActiveRipple(int rowIdx)
    {
        for (int i = 0; i < ripples.Count; i++)
        {
            if (ripples[i].Idx == rowIdx) return true;
        }
        return false;
    }

    bool RowHasCurrentCookie(Row r)
    {
        if (Current == null || string.IsNullOrEmpty(Current.Src)) return false;
        if (r.IsQuickPicksGrid && r.QuickPickTracks != null)
        {
            for (int k = 0; k < r.QuickPickTracks.Count; k++)
            {
                Track qt = r.QuickPickTracks[k];
                if (qt != null && string.Equals(qt.Src, Current.Src, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        if (r.IsTopResult && r.TopSubTracks != null)
        {
            for (int k = 0; k < r.TopSubTracks.Count; k++)
            {
                Track st = r.TopSubTracks[k];
                if (st != null && string.Equals(st.Src, Current.Src, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    static int QuantizeNonZero(float v, float scale)
    {
        if (v <= 0.005f) return 0;
        int q = (int)Math.Round(v * scale);
        return q < 1 ? 1 : q;
    }

    string BuildRowTileKey(int i, int rh)
    {
        Row r = Rows[i];
        bool scrollingNow = IsScrolling;
        bool usesFade = RowUsesHoverFade(i);
        bool isHeaderHov = r.IsHeader && r.HeaderClicked != null && !scrollingNow && (hover == i);
        bool isHov = (usesFade && !scrollingNow && (hover == i)) || isHeaderHov;
        int hovQ = (usesFade && i < rowHover.Length) ? QuantizeRowHover(rowHover[i]) : 0;
        int subIt = (!scrollingNow && lastSubHoverRow == i) ? lastSubHoverItem : -1;
        int artSub = (isHov && hoverArtist) ? hoverArtistSubIdx : -1;
        int popQ = (popIdx == i) ? (int)Math.Round(popT * 100f) : 0;
        int swQ = (i == swipeRowIdx) ? (int)Math.Round(swipeRowOffset) : 0;

        string tKey = "";
        if (r.T != null)
        {
            bool isCur = Current != null && string.Equals(r.T.Src, Current.Src, StringComparison.OrdinalIgnoreCase);
            bool chk = SelectionMode && !string.IsNullOrEmpty(r.T.Src) && SelectedSrcs.Contains(r.T.Src);
            bool lk = IsLiked != null && IsLiked(r.T);
            int dl = DownloadState != null ? DownloadState(r.T) : -1;
            bool usesGpuCookie = RowUsesGpuCookieOverlay(r, i);
            string angleKey = (!ArtLoader.DisableImages && isCur && !usesGpuCookie) ? ((int)Math.Round(ArtCookieAngle * 4f)).ToString() : "0";
            string spinKey = (!ArtLoader.DisableImages && ((isCur && loadingCur && !usesGpuCookie) || dl == 1)) ? (sw.ElapsedMilliseconds / 16).ToString() : "0";
            tKey = string.Concat(
                isCur ? "1" : "0",
                (isCur && playing) ? "1" : "0",
                (isCur && loadingCur) ? "1" : "0",
                usesGpuCookie ? "1" : "0",
                angleKey, "|", spinKey, "|", swQ.ToString(),
                "|", chk ? "1" : "0", lk ? "1" : "0", dl.ToString(),
                "|", ((int)Math.Round(r.EpisodeProgress * 200f)).ToString());
        }
        else if (r.IsYTItem)
        {
            ShelfCard scTag = r.Tag as ShelfCard;
            Track ytTr = (r.YTItem != null && r.YTItem.Kind == 0 && scTag != null && !scTag.IsCircle && !scTag.IsAlbum && scTag.Tracks != null && scTag.Tracks.Count == 1) ? scTag.Tracks[0] : null;
            if (ytTr != null)
            {
                bool isCur = Current != null && string.Equals(ytTr.Src, Current.Src, StringComparison.OrdinalIgnoreCase);
                string angleKey = (!ArtLoader.DisableImages && isCur) ? ((int)Math.Round(ArtCookieAngle * 4f)).ToString() : "0";
                string spinKey = (!ArtLoader.DisableImages && isCur && loadingCur) ? (sw.ElapsedMilliseconds / 16).ToString() : "0";
                tKey = string.Concat("yt|", isCur ? "1" : "0", (isCur && playing) ? "1" : "0", (isCur && loadingCur) ? "1" : "0", "|", angleKey, "|", spinKey);
            }
        }
        else if (r.IsSpeedDial || r.IsQuickPicksGrid || r.IsCardShelf || r.IsCardGrid || r.IsTopResult || r.IsCollectionHeader)
        {
            string curSrc = Current != null ? (Current.Src ?? "") : "";
            string cookieAngleKey = RowHasCurrentCookie(r) ? ((int)Math.Round(ArtCookieAngle * 4f)).ToString() : "0";
            tKey = string.Concat(curSrc, "|", playing ? "1" : "0", loadingCur ? "1" : "0",
                "|", cookieAngleKey,
                "|", r.ScrollX != 0f ? ((int)Math.Round(r.ScrollX * 2f)).ToString() : "0",
                "|", r.PageIndex.ToString(), "|", ((int)Math.Round(r.AnimPagePos * 100f)).ToString(),
                "|", r.AlbumBookmarked ? "1" : "0", r.AlbumDescExpanded ? "1" : "0",
                r.CollectionShowActions ? "1" : "0");
        }
        else if (r.Banner && r.Hero)
        {
            bool compact = Width < Dimensions.Dp(600);
            tKey = string.Concat(
                "hero|", compact ? "1" : "0", r.IsHeroLoading ? "1" : "0", r.HeroSubscribed ? "1" : "0", r.HeroBlocked ? "1" : "0",
                "|", lastHeroExtraHot.ToString(), "|", ((int)Math.Round(heroSubColorAnim * 50f)).ToString(),
                "|", ((int)Math.Round(heroActionPress[0] * 100f)).ToString(), ",", ((int)Math.Round(heroActionPress[1] * 100f)).ToString(), ",",
                ((int)Math.Round(heroActionPress[2] * 100f)).ToString(), ",", ((int)Math.Round(heroActionPress[3] * 100f)).ToString(),
                "|", ((int)Math.Round(heroActionHover[0] * 50f)).ToString(), ",", ((int)Math.Round(heroActionHover[1] * 50f)).ToString(), ",",
                ((int)Math.Round(heroActionHover[2] * 50f)).ToString(), ",", ((int)Math.Round(heroActionHover[3] * 50f)).ToString(),
                "|", ((int)Math.Round(heroActionCornerL[0] * 20f)).ToString(), ",", ((int)Math.Round(heroActionCornerL[1] * 20f)).ToString(), ",",
                ((int)Math.Round(heroActionCornerL[2] * 20f)).ToString(), ",", ((int)Math.Round(heroActionCornerL[3] * 20f)).ToString(),
                "|", ((int)Math.Round(heroActionCornerR[0] * 20f)).ToString(), ",", ((int)Math.Round(heroActionCornerR[1] * 20f)).ToString(), ",",
                ((int)Math.Round(heroActionCornerR[2] * 20f)).ToString(), ",", ((int)Math.Round(heroActionCornerR[3] * 20f)).ToString());
        }
        else if (r.IsLatestRelease)
        {
            tKey = "lr|" + lastLatestHot.ToString();
        }
        else if (r.IsAboutRow)
        {
            tKey = string.Concat("ab|", lastAboutHot ? "1" : "0", "|", r.AboutImageKey ?? "");
        }
        else if (r.IsChipRow)
        {
            tKey = string.Concat("c", r.SelectedChip.ToString(), "|", ((int)Math.Round(r.ScrollX * 2f)).ToString());
        }
        else if (r.IsMoodGrid)
        {
            tKey = string.Concat("m", ((int)Math.Round(r.ScrollX * 2f)).ToString());
        }
        else if (r.IsLibraryToolbar)
        {
            tKey = string.Concat(r.LibTypeLabel ?? "", r.LibTypeActive ? "1" : "0",
                r.LibSortLabel ?? "", r.LibSortDesc ? "1" : "0", r.LibSearchActive ? "1" : "0",
                r.LibGridView ? "1" : "0", r.LibReorderMode ? "1" : "0", ReorderMode ? "1" : "0",
                "|a", ((int)Math.Round(libSortDirAnim * 36f)).ToString());
        }
        else if (r.IsLibrarySearchSpacer)
        {
            bool drawProxy = enterAnim < 0.999f || LibrarySearchExpand < 0.98f;
            tKey = drawProxy
                ? string.Concat("sp|", ((int)Math.Round(LibrarySearchExpand * 100f)).ToString(), "|", LibrarySearchText ?? "", "|", LibrarySearchHint ?? "")
                : "sp|live";
        }
        else if (r.IsStatsHero)
        {
            tKey = (downIdx == i && downKind == 27) ? "sh1" : "sh0";
        }
        else if (r.IsStatsPeriodBar)
        {
            tKey = string.Concat("spb|", r.StatsModeLabel ?? "", "|", r.SelectedChip.ToString(), "|",
                ((int)Math.Round(r.ScrollX * 2f)).ToString(), "|",
                (downIdx == i && downKind == 29 && statsPeriodPressedIdx < 0) ? "1" : "0", "|",
                ((int)Math.Round(statsPeriodPress[0] * 40f)).ToString(), ",", ((int)Math.Round(statsPeriodPress[1] * 40f)).ToString(), ",",
                ((int)Math.Round(statsPeriodPress[2] * 40f)).ToString(), ",", ((int)Math.Round(statsPeriodPress[3] * 40f)).ToString(), ",",
                ((int)Math.Round(statsPeriodPress[4] * 40f)).ToString(), ",", ((int)Math.Round(statsPeriodPress[5] * 40f)).ToString(), "|",
                ((int)Math.Round(statsPeriodAct[0] * 40f)).ToString(), ",", ((int)Math.Round(statsPeriodAct[1] * 40f)).ToString(), ",",
                ((int)Math.Round(statsPeriodAct[2] * 40f)).ToString(), ",", ((int)Math.Round(statsPeriodAct[3] * 40f)).ToString(), ",",
                ((int)Math.Round(statsPeriodAct[4] * 40f)).ToString(), ",", ((int)Math.Round(statsPeriodAct[5] * 40f)).ToString(), "|",
                QuantizeNonZero(statsPeriodHover[0], 20f).ToString(), ",", QuantizeNonZero(statsPeriodHover[1], 20f).ToString(), ",",
                QuantizeNonZero(statsPeriodHover[2], 20f).ToString(), ",", QuantizeNonZero(statsPeriodHover[3], 20f).ToString(), ",",
                QuantizeNonZero(statsPeriodHover[4], 20f).ToString(), ",", QuantizeNonZero(statsPeriodHover[5], 20f).ToString(), "|",
                ((int)Math.Round(statsPeriodCornerL[0] * 8f)).ToString(), ",", ((int)Math.Round(statsPeriodCornerL[1] * 8f)).ToString(), ",",
                ((int)Math.Round(statsPeriodCornerL[2] * 8f)).ToString(), ",", ((int)Math.Round(statsPeriodCornerL[3] * 8f)).ToString(), ",",
                ((int)Math.Round(statsPeriodCornerL[4] * 8f)).ToString(), ",", ((int)Math.Round(statsPeriodCornerL[5] * 8f)).ToString(), "|",
                ((int)Math.Round(statsPeriodCornerR[0] * 8f)).ToString(), ",", ((int)Math.Round(statsPeriodCornerR[1] * 8f)).ToString(), ",",
                ((int)Math.Round(statsPeriodCornerR[2] * 8f)).ToString(), ",", ((int)Math.Round(statsPeriodCornerR[3] * 8f)).ToString(), ",",
                ((int)Math.Round(statsPeriodCornerR[4] * 8f)).ToString(), ",", ((int)Math.Round(statsPeriodCornerR[5] * 8f)).ToString());
        }
        else if (r.IsStatsChart)
        {
            if (r.ChartMode == 1)
                tKey = "hm|" + r.SelectedDayIdx.ToString();
            else
                tKey = string.Concat("ch|", r.ChartScrollInitPending ? "i|" : "", r.SelectedHourIdx.ToString(), "|", ((int)Math.Round(r.ScrollX * 2f)).ToString());
        }

        string artVer = gpuPendingArtRows.Contains(i) ? artLoadedGen.ToString() : "0";
        return string.Concat(
            rowsVer.ToString(), "|", artVer, "|", Width.ToString(), "x", rh.ToString(), "|",
            Theme.Bg.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|", Theme.Text.ToArgb().ToString(), "|",
            Theme.Muted.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|", Theme.HasCustomBg ? "1" : "0", "|", ArtLoader.DisableImages ? "1" : "0", "|", Dimensions.ScaleVersion.ToString(), "|",
            isHov ? "1" : "0", (sel == i) ? "1" : "0", SelectionMode ? "1" : "0", ReorderMode ? "1" : "0", "|",
            hovQ.ToString(), "|", subIt.ToString(), "|", artSub.ToString(), "|", popQ.ToString(), "|", tKey);
    }

    void EnsureGpuTileScratch(int w, int h)
    {
        if (gpuTileScratch != null && gpuTileScratch.Width >= w && gpuTileScratch.Height >= h)
            return;
        int nw = Math.Max(w, gpuTileScratch != null ? gpuTileScratch.Width : 64);
        int nh = Math.Max(h, gpuTileScratch != null ? gpuTileScratch.Height : 64);
        if (gpuTileScratch != null) gpuTileScratch.Dispose();
        gpuTileScratch = new Bitmap(nw, nh, PixelFormat.Format32bppPArgb);
    }

    void RenderRowTileToScratch(int idx, int rowY, int tileH, int srcOffsetY, bool fastScroll)
    {
        EnsureGpuTileScratch(Width, tileH);
        bool prevFastQ = Gfx.FastScrollQuality;
        Gfx.FastScrollQuality = fastScroll;
        Rectangle prevActiveClip = activePaintClip;
        Point prevFm = frameMouse;
        activePaintClip = new Rectangle(0, srcOffsetY, Width, tileH);
        frameMouse = (prevFm.Y > -5000) ? new Point(prevFm.X, prevFm.Y - rowY) : prevFm;
        gpuSkipCookieDraw = true;
        try
        {
            using (Graphics tg = Graphics.FromImage(gpuTileScratch))
            {
                tg.SmoothingMode = SmoothingMode.AntiAlias;
                tg.TextRenderingHint = Theme.HasCustomBg ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.ClearTypeGridFit;
                tg.CompositingQuality = CompositingQuality.HighSpeed;
                tg.InterpolationMode = fastScroll ? InterpolationMode.Low : InterpolationMode.Bilinear;
                tg.SetClip(new Rectangle(0, 0, Width, tileH));
                tg.Clear(Theme.HasCustomBg ? Color.Transparent : Theme.Bg);
                if (srcOffsetY != 0) tg.TranslateTransform(0f, -srcOffsetY);
                DrawRow(tg, idx, 0);
            }
        }
        finally
        {
            gpuSkipCookieDraw = false;
            frameMouse = prevFm;
            activePaintClip = prevActiveClip;
            Gfx.FastScrollQuality = prevFastQ;
        }
    }

    bool TryPaintGpu()
    {
        if (!IsHandleCreated || Width < 10 || Height < 10 || Rows.Count == 0) return false;
        if (gpuPresenter == null) gpuPresenter = new Direct2DPresenter(40);
        if (!gpuPresenter.BeginFrame(Handle, Width, Height)) return false;

        bool prevFastQ = Gfx.FastScrollQuality;
        Gfx.BeginPaintFrame(IsScrolling, true);
        try
        {
            gpuPresenter.Clear(Theme.Bg);
            if (Theme.HasCustomBg) Theme.DrawCustomBgGpu(gpuPresenter, this);
            else gpuPresenter.ClearTextureSlot(Direct2DPresenter.SlotBottomBar);
            sawShimmer = false;
            Point fabMouse = (mouseIn && !IsScrolling) ? lastMouse : new Point(-9999, -9999);
            frameMouse = IsPointOverActiveFab(fabMouse) ? new Point(-9999, -9999) : fabMouse;
            float enterOffY = (enterAnim < 0.999f) ? ((1f - enterAnim) * 14f) : 0f;

            bool hasHero = Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero;
            bool squareHeader = Width < Dimensions.Dp(600);
            int imgH = hasHero ? GetHeroImageHeight() : 0;
            if (hasHero && imgH > 0)
            {
                if (ArtLoader.DisableImages)
                {
                    gpuPresenter.FillSolidRect(new RectangleF(0f, 0f, Width, imgH), Theme.Bg);
                }
                else
                {
                    float coverTop = Math.Max(0f, (float)imgH - scroll);
                    float sheetRadius = Math.Min(28f, coverTop);
                    if (coverTop > 0.5f)
                    {
                        Row r0 = Rows[0];
                        string artKey = squareHeader ? (r0.ImgKey ?? r0.BannerImgKey) : (r0.BannerImgKey ?? r0.ImgKey);
                        Bitmap heroImg = null;
                        if (!string.IsNullOrEmpty(artKey))
                        {
                            heroImg = squareHeader
                                ? (ArtLoader.GetHero(artKey) ?? ArtLoader.GetBanner(artKey))
                                : (ArtLoader.GetBanner(artKey) ?? ArtLoader.GetHero(r0.ImgKey ?? artKey));
                        }
                        bool loadingArt = r0.ImgPending || (!string.IsNullOrEmpty(artKey) && (squareHeader ? ArtLoader.IsHeroLoading(artKey) : ArtLoader.IsBannerLoading(artKey)));
                        if (heroImg != null)
                        {
                            Bitmap strip = null;
                            gpuPresenter.PauseTiming();
                            try { strip = GetOrBuildHeroStrip(heroImg, Math.Max(1, Width), Math.Max(1, imgH), squareHeader); }
                            finally { gpuPresenter.ResumeTiming(); }
                            if (strip != null && gpuPresenter.SyncTexture(Direct2DPresenter.SlotPrevBg, strip,
                                Width + "x" + imgH + "|" + Theme.Bg.ToArgb() + "|" + (squareHeader ? "1" : "0"),
                                heroImg.GetHashCode(), false))
                            {
                                gpuPresenter.DrawTexture(Direct2DPresenter.SlotPrevBg, new RectangleF(0f, 0f, Width, imgH), 1f);
                            }
                        }
                        else
                        {
                            gpuPresenter.FillSolidRect(new RectangleF(0f, 0f, Width, imgH), Theme.SurfaceHigh);
                            if (loadingArt) sawShimmer = true;
                        }
                    }
                    if (coverTop < Height)
                    {
                        if (sheetRadius >= 1f)
                            gpuPresenter.FillRoundedSolid(new RectangleF(0f, coverTop, Width, Height - coverTop + sheetRadius + 4f), sheetRadius, Theme.Bg);
                        else
                            gpuPresenter.FillSolidRect(new RectangleF(0f, coverTop, Width, Height - coverTop + 4f), Theme.Bg);
                    }
                }
            }

            int first = IndexAt(scroll);
            if (first < 0) first = 0;
            bool paintedLibSlot = false;
            int hqRowUpgradesLeft = IsScrolling ? 0 : 1;
            bool anyPendingFq = false;

            for (int i = first; i < Rows.Count && tops[i] - scroll < Height; i++)
            {
                int y = tops[i] - scroll;
                int rh = tops[i + 1] - tops[i];
                if (Rows[i].IsLibrarySearchSpacer)
                {
                    paintedLibSlot = true;
                    if (!paintingUnderlay && LibrarySearchSlotPainted != null)
                        LibrarySearchSlotPainted(y);
                }
                if (rh <= 0 || y + rh < 0 || y > Height) continue;

                int tileSrcOffY = 0;
                int tileH = rh;
                int tileTopY = y;
                if (i == 0 && hasHero)
                {
                    tileSrcOffY = imgH;
                    tileH = rh - imgH;
                    tileTopY = y + imgH;
                    if (tileH <= 0 || tileTopY + tileH < 0 || tileTopY > Height) continue;
                }

                bool hasRipple = RowHasActiveRipple(i);
                string rowKey = BuildRowTileKey(i, tileH);
                RectangleF dst = new RectangleF(0f, tileTopY + enterOffY, Width, tileH);
                int prevBoundsY;

                if (!hasRipple && gpuPresenter.TryDrawCachedTile(i, rowKey, dst, out prevBoundsY))
                {
                    if (prevBoundsY != y)
                    {
                        if (i == 0 && hasHero) ShiftHeroBoundsY(y - prevBoundsY, squareHeader);
                        else ShiftRowBoundsY(Rows[i], y - prevBoundsY);
                        gpuPresenter.SetTileBoundsY(i, y);
                    }
                }
                else if (!hasRipple && (IsScrolling || hqRowUpgradesLeft <= 0) && gpuPresenter.TryDrawCachedTile(i, rowKey + "|fq", dst, out prevBoundsY))
                {
                    if (prevBoundsY != y)
                    {
                        if (i == 0 && hasHero) ShiftHeroBoundsY(y - prevBoundsY, squareHeader);
                        else ShiftRowBoundsY(Rows[i], y - prevBoundsY);
                        gpuPresenter.SetTileBoundsY(i, y);
                    }
                    anyPendingFq = true;
                }
                else
                {
                    bool prevSaw = sawShimmer;
                    sawShimmer = false;
                    bool fastPass = IsScrolling;
                    int missBefore = ArtLoader.MissingArtCounter;
                    bool prevPendingHq = Gfx.PendingHqUpgrade;
                    Gfx.PendingHqUpgrade = false;
                    gpuPresenter.PauseTiming();
                    try
                    {
                        RenderRowTileToScratch(i, y, tileH, tileSrcOffY, fastPass);
                    }
                    finally
                    {
                        gpuPresenter.ResumeTiming();
                    }
                    bool rowNeedsMoreHq = Gfx.PendingHqUpgrade;
                    Gfx.PendingHqUpgrade = prevPendingHq || rowNeedsMoreHq;
                    bool storeAsFq = fastPass || rowNeedsMoreHq;
                    if (!fastPass) hqRowUpgradesLeft--;
                    bool rowHadShimmer = sawShimmer;
                    bool rowMissingArt = rowHadShimmer || (ArtLoader.MissingArtCounter != missBefore);
                    if (rowMissingArt) gpuPendingArtRows.Add(i);
                    else gpuPendingArtRows.Remove(i);

                    sawShimmer = prevSaw || rowHadShimmer;
                    if (i == 0 && hasHero) ShiftHeroBoundsY(y, squareHeader);
                    else ShiftRowBoundsY(Rows[i], y);
                    string cacheKey = (rowHadShimmer || hasRipple) ? (rowKey + "|dyn") : (storeAsFq ? (rowKey + "|fq") : rowKey);
                    if (!gpuPresenter.UploadAndDrawTile(i, cacheKey, gpuTileScratch, Width, tileH, dst, y))
                    {
                        gpuPresenter.EndFrame();
                        return false;
                    }
                    if (storeAsFq) anyPendingFq = true;
                }
            }

            if (!paintedLibSlot && !paintingUnderlay && LibrarySearchSlotPainted != null)
                LibrarySearchSlotPainted(-1000);

            DrawGpuActiveCookie(first, enterOffY);

            if (NearEnd != null && Rows.Count > 0 && nearEndFor != Rows.Count && scroll + Height >= contentH - 500)
            {
                nearEndFor = Rows.Count;
                BeginInvoke(NearEnd);
            }

            if (enterAnim < 0.999f)
            {
                int fadeA = Math.Max(0, Math.Min(255, (int)Math.Round(225f * (1f - enterAnim))));
                if (fadeA > 0)
                    gpuPresenter.FillSolidRect(new RectangleF(0f, 0f, Width, Height), Color.FromArgb(fadeA, Theme.Bg));
            }

            DrawGpuFabs(fabMouse);

            if (hasHero) DrawGpuHeroTopBar(frameMouse);
            else
            {
                heroBackRect = Rectangle.Empty;
                heroMoreRect = Rectangle.Empty;
                heroUnblockRect = Rectangle.Empty;
            }

            if (sawShimmer != paintedShimmer)
            {
                paintedShimmer = sawShimmer;
                UpdateTimer();
            }
            if (anyPendingFq)
            {
                needHqUpgradePass = true;
                if (!IsScrolling) UpdateTimer();
            }
            else if (!IsScrolling)
            {
                needHqUpgradePass = false;
            }

            return gpuPresenter.EndFrame();
        }
        catch
        {
            gpuPresenter.EndFrame();
            return false;
        }
        finally
        {
            Gfx.EndPaintFrame(prevFastQ);
        }
    }
}
