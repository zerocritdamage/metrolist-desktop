using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

// Direct2D Hardware HWND Tile & Chrome Presenter for QueueView
partial class QueueView
{
    Direct2DPresenter gpuPresenter;
    Bitmap gpuTileScratch;
    Bitmap gpuTopLayer;
    string gpuTopSig = "";
    int gpuTopGen = 0;
    Bitmap gpuBottomLayer;
    string gpuBottomSig = "";
    int gpuBottomGen = 0;
    int gpuDataVer = 0;

    void ReleaseGpuResources()
    {
        gpuTopSig = "";
        gpuBottomSig = "";
        if (gpuPresenter != null) gpuPresenter.ReleaseTextures();
        if (gpuTileScratch != null) { gpuTileScratch.Dispose(); gpuTileScratch = null; }
        if (gpuTopLayer != null) { gpuTopLayer.Dispose(); gpuTopLayer = null; }
        if (gpuBottomLayer != null) { gpuBottomLayer.Dispose(); gpuBottomLayer = null; }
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

    bool CanUseGpuQueue()
    {
        if (!Direct2DEngine.IsActive || Direct2DPresenter.IsInContentionBackoff ||
            IsDisposed || !IsHandleCreated || !Visible ||
            Width < 10 || Height < 10 || DesignMode ||
            DockedMode || dragFromVisIdx >= 0 || voteTabActive)
            return false;
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x000F && CanUseGpuQueue())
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

    void EnsureGpuTileScratch(int w, int h)
    {
        if (gpuTileScratch != null && gpuTileScratch.Width >= w && gpuTileScratch.Height >= h)
            return;
        int nw = Math.Max(w, gpuTileScratch != null ? gpuTileScratch.Width : 64);
        int nh = Math.Max(h, gpuTileScratch != null ? gpuTileScratch.Height : 64);
        if (gpuTileScratch != null) gpuTileScratch.Dispose();
        gpuTileScratch = new Bitmap(nw, nh, PixelFormat.Format32bppPArgb);
    }

    string BuildQueueTopSig(int maxW, int cx, int topY, int hdrH, int secY, bool inSelection)
    {
        int knobQ = autoplayKnob > 0.01f ? Math.Max(1, (int)Math.Round(autoplayKnob * 100f)) : 0;
        return string.Concat(
            gpuDataVer.ToString(), "|", Width.ToString(), "x", Height.ToString(), "|",
            maxW.ToString(), ",", cx.ToString(), ",", topY.ToString(), ",", hdrH.ToString(), ",", secY.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.SheetBg().ToArgb().ToString(), "|", Theme.SurfaceContainer.ToArgb().ToString(), "|",
            Theme.PrimaryContainer.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            QueueTitle ?? "", "|", allTracks.Count.ToString(), "|",
            inSelection ? "1" : "0", "|", selectedIndices.Count.ToString(), "|", visibleIndices.Count.ToString(), "|",
            Locked ? "1" : "0", "|", FilterMode.ToString(), "|", hoverTag.ToString(), "|",
            autoplayOn ? "1" : "0", ":", knobQ.ToString(), ":", AutoplayStartIndex.ToString());
    }

    string BuildQueueBottomSig(bool inSelection)
    {
        return string.Concat(
            rBottomBar.Width.ToString(), "x", rBottomBar.Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.SheetBg().ToArgb().ToString(), "|", Theme.SurfaceContainerHighest.ToArgb().ToString(), "|",
            Theme.TertiaryContainer.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            inSelection ? "1" : "0", "|", selectedIndices.Count.ToString(), "|",
            ShuffleOn ? "1" : "0", "|", RepeatMode.ToString(), "|",
            SleepTimerLabel ?? "", "|", hoverTag.ToString());
    }

    string BuildQueueRowTileKey(int vi, int qi, Track t, int rowW, int rowH, bool inSelection, bool canDrag, bool isCur, bool isSel, bool isHot, bool isHotMore)
    {
        Bitmap thumb = ArtLoader.GetThumb(t.Src);
        bool liked = IsLikedFn != null && IsLikedFn(t);
        int ds = DlStateFn != null ? DlStateFn(t) : -1;
        int dpQ = (!ArtLoader.DisableImages && ds == 1 && DlProgressFn != null) ? (int)Math.Round(DlProgressFn(t) * 20f) : 0;
        int hovQ = isHot ? (hoverRowAnim > 0.01f ? Math.Max(1, (int)Math.Round(hoverRowAnim * 20f)) : 0) : 0;
        int ripQ = (vi == rippleVisIdx && rippleT > 0.001f && rippleT < 0.999f) ? Math.Max(1, (int)Math.Round(rippleT * 30f)) : 0;
        int cookieQ = (!ArtLoader.DisableImages && isCur && Theme.UiEnhancements) ? ((int)Math.Round(ArtCookieAngle / 2f)) : 0;
        int swQ = (vi == swipeVisIdx) ? (int)Math.Round(swipeOffset) : 0;
        return string.Concat(
            gpuDataVer.ToString(), "|", rowW.ToString(), "x", rowH.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            vi.ToString(), ":", qi.ToString(), "|", t.Src ?? "", "|", t.Album ?? "", "|", t.Dur.ToString(), "|",
            isCur ? "1" : "0", isSel ? "1" : "0", hovQ.ToString(), isHotMore ? "1" : "0",
            inSelection ? "1" : "0", canDrag ? "1" : "0", liked ? "1" : "0", "|",
            ds.ToString(), ":", dpQ.ToString(), "|",
            ripQ.ToString(), ripQ > 0 ? (":" + ((int)rippleX).ToString() + "," + ((int)rippleY).ToString()) : "", "|",
            (isCur && Playing) ? "1" : "0", "|", cookieQ.ToString(), "|", swQ.ToString(), "|",
            thumb != null ? thumb.GetHashCode().ToString() : "0", "|",
            ArtLoader.DisableImages ? "1" : "0", "|",
            Theme.SheetBg().ToArgb().ToString(), "|", Theme.SurfaceContainer.ToArgb().ToString(), "|",
            Theme.PrimaryContainer.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0");
    }

    void DrawTopBackdropStrip(Color sheetBg, float sheetTopRad, int maskBotY)
    {
        gpuPresenter.FillSolidRect(new RectangleF(0f, 0f, Width, Math.Min(Height, (int)Math.Ceiling(sheetTopRad) + 4)), Theme.PlayerBgColor);
        gpuPresenter.FillRoundedSolid(new RectangleF(0f, 0f, Width, sheetTopRad * 2f), sheetTopRad, sheetBg);
        if (maskBotY > sheetTopRad)
            gpuPresenter.FillSolidRect(new RectangleF(0f, sheetTopRad, Width, maskBotY - sheetTopRad), sheetBg);
        float hW = Dimensions.DpF(32f), hH = Dimensions.DpF(4f);
        gpuPresenter.FillRoundedSolid(new RectangleF((Width - hW) * 0.5f, Dimensions.DpF(8f), hW, hH), hH * 0.5f, Color.FromArgb(140, Theme.OutlineVariant));
    }

    bool TryPaintGpu()
    {
        if (Width < 10 || Height < 10) return false;
        int padX, maxW, cx, topY, hdrH, secY;
        bool inSelection, showVoteToggle;
        List<ListenTogetherSuggestion> sugs;
        ComputeQueueChromeLayout(out padX, out maxW, out cx, out topY, out hdrH, out secY, out inSelection, out sugs, out showVoteToggle);
        if (voteTabActive) return false;

        float topRad = Dimensions.DpF(28f);
        if (rListArea.Top < (int)Math.Ceiling(topRad) + 8) return false;

        if (gpuPresenter == null) gpuPresenter = new Direct2DPresenter(40);
        if (!gpuPresenter.BeginFrame(Handle, Width, Height)) return false;

        try
        {
            Color sheetBg = Theme.SheetBg();
            gpuPresenter.Clear(sheetBg);

            voteHits.Clear();
            rowRects.Clear();
            rowCheckRects.Clear();
            rowMoreRects.Clear();
            rowDragRects.Clear();

            if (visibleIndices.Count == 0)
            {
                maxScrollY = 0;
                Anim.ResetScroll(this, "qscroll", ref scrollY, ref scrollTarget);
                Rectangle emptyBand = Rectangle.Intersect(new Rectangle(0, 0, Width, Height), rListArea);
                if (emptyBand.Width >= 2 && emptyBand.Height >= 2)
                {
                    EnsureGpuTileScratch(emptyBand.Width, emptyBand.Height);
                    gpuPresenter.PauseTiming();
                    try
                    {
                        using (Graphics eg = Graphics.FromImage(gpuTileScratch))
                        {
                            eg.Clear(sheetBg);
                            eg.SmoothingMode = SmoothingMode.AntiAlias;
                            eg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                            Txt.Draw(eg, "No tracks in this view.", RowTitleFont, Theme.Muted, new RectangleF(0f, 0f, emptyBand.Width, emptyBand.Height), 1);
                        }
                    }
                    finally { gpuPresenter.ResumeTiming(); }
                    string eKey = "empty|" + emptyBand.Width + "x" + emptyBand.Height + "|" + sheetBg.ToArgb() + "|" + Theme.Muted.ToArgb() + "|" + Dimensions.ScaleVersion;
                    gpuPresenter.UploadAndDrawTile(0, eKey, gpuTileScratch, emptyBand.Width, emptyBand.Height, emptyBand, emptyBand.Y);
                }
            }
            else
            {
                int rowH = QueueRowH();
                int stride = QueueRowStride();
                int divVisIdx = AutoplayDividerVisIndex(inSelection);
                int divH = AutoplayDividerHeight(inSelection);
                int totalH = visibleIndices.Count * stride + divH + QueueBottomScrollPad();
                maxScrollY = Math.Max(0, totalH - rListArea.Height);
                Anim.ClampScroll(this, "qscroll", ref scrollY, ref scrollTarget, maxScrollY);
                bool canDrag = !Locked && FilterMode == 0 && !inSelection;

                rAutoplayFilterBtn = Rectangle.Empty;
                rAutoplayRefreshBtn = Rectangle.Empty;

                for (int vi = 0; vi < visibleIndices.Count; vi++)
                {
                    int qi = visibleIndices[vi];
                    Track t = allTracks[qi];
                    int ry = QueueItemTopY(vi, stride, divVisIdx, divH);
                    Rectangle rr = new Rectangle(rListArea.X, ry, rListArea.Width, rowH);
                    rowRects.Add(rr);

                    if (ry + rowH < rListArea.Y || ry > rListArea.Bottom)
                    {
                        rowCheckRects.Add(Rectangle.Empty);
                        rowMoreRects.Add(Rectangle.Empty);
                        rowDragRects.Add(Rectangle.Empty);
                        continue;
                    }

                    Rectangle chkR, dragR, artR, moreR;
                    ComputeQueueRowHitRects(rr, inSelection, canDrag, out chkR, out dragR, out artR, out moreR);
                    rowCheckRects.Add(chkR);
                    rowDragRects.Add(dragR);
                    rowMoreRects.Add(moreR);

                    bool isCur = (qi == CurrentIndex) || (Current != null && t.Src == Current.Src && CurrentIndex < 0);
                    bool isSel = selectedIndices.Contains(qi);
                    bool isHot = vi == hoverRow;
                    bool isHotMore = vi == hoverMoreRow;

                    string rowKey = BuildQueueRowTileKey(vi, qi, t, rr.Width, rowH, inSelection, canDrag, isCur, isSel, isHot, isHotMore);
                    RectangleF dst = new RectangleF(rr.X, rr.Y, rr.Width, rowH);
                    int unusedY;
                    if (!gpuPresenter.TryDrawCachedTile(vi, rowKey, dst, out unusedY))
                    {
                        gpuPresenter.PauseTiming();
                        try
                        {
                            EnsureGpuTileScratch(rr.Width, rowH);
                            using (Graphics rg = Graphics.FromImage(gpuTileScratch))
                            {
                                rg.Clear(sheetBg);
                                rg.SmoothingMode = SmoothingMode.AntiAlias;
                                rg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                                rg.TranslateTransform(-rr.X, -rr.Y);
                                PaintQueueTrackRowAt(rg, vi, t, rr, inSelection, canDrag, isCur, isSel, isHot, isHotMore, chkR, dragR, artR, moreR);
                            }
                        }
                        finally { gpuPresenter.ResumeTiming(); }
                        if (!gpuPresenter.UploadAndDrawTile(vi, rowKey, gpuTileScratch, rr.Width, rowH, dst, ry))
                        {
                            gpuPresenter.EndFrame();
                            return false;
                        }
                    }
                }

                if (divVisIdx >= 0 && divH > 0)
                {
                    int dy = rListArea.Y + divVisIdx * stride - scrollY;
                    if (dy + divH >= rListArea.Y && dy <= rListArea.Bottom)
                    {
                        rAutoplayFilterBtn = ComputeAutoplayFilterBtnRect(rListArea.X, dy, rListArea.Width, divH);
                        rAutoplayRefreshBtn = ComputeAutoplayRefreshBtnRect(rListArea.X, dy, rListArea.Width, divH, rAutoplayFilterBtn);
                        string dKey = string.Concat(
                            "apdiv|", rListArea.Width.ToString(), "x", divH.ToString(), "|",
                            autoplayOn ? "1" : "0", AutoplayLoading ? "1" : "0", "|",
                            AutoplayChipIndex > 0 ? "1" : "0", "|",
                            SelectedAutoplayChipLabel(), "|", hoverTag == 26 ? "1" : "0", hoverTag == 27 ? "1" : "0", "|",
                            sheetBg.ToArgb().ToString(), "|", Theme.Muted.ToArgb().ToString(), "|",
                            Theme.Text.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
                            Theme.OnAccent.ToArgb().ToString(), "|", Theme.SurfaceContainerHigh.ToArgb().ToString(), "|",
                            Dimensions.ScaleVersion.ToString());
                        RectangleF dDst = new RectangleF(rListArea.X, dy, rListArea.Width, divH);
                        int dUnusedY;
                        if (!gpuPresenter.TryDrawCachedTile(visibleIndices.Count, dKey, dDst, out dUnusedY))
                        {
                            gpuPresenter.PauseTiming();
                            try
                            {
                                EnsureGpuTileScratch(rListArea.Width, divH);
                                using (Graphics fg = Graphics.FromImage(gpuTileScratch))
                                {
                                    fg.Clear(sheetBg);
                                    fg.SmoothingMode = SmoothingMode.AntiAlias;
                                    fg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                                    PaintAutoplayDivider(fg, 0, 0, rListArea.Width, divH);
                                }
                            }
                            finally { gpuPresenter.ResumeTiming(); }
                            gpuPresenter.UploadAndDrawTile(visibleIndices.Count, dKey, gpuTileScratch, rListArea.Width, divH, dDst, dy);
                        }
                    }
                }
            }

            // Mask scrolled rows cleanly under rounded top sheet chrome only so rows float behind bottom toolbar.
            DrawTopBackdropStrip(sheetBg, topRad, rListArea.Top);

            float scrimTop = Math.Max(rListArea.Y, rBottomBar.Y - Dimensions.Dp(52));
            float scrimH = Height - scrimTop;
            if (scrimH > 2f)
            {
                float midY = scrimTop + scrimH * 0.55f;
                gpuPresenter.FillVerticalGradient(new RectangleF(0f, scrimTop, Width, midY - scrimTop),
                    Color.FromArgb(0, sheetBg), Color.FromArgb(195, sheetBg));
                gpuPresenter.FillVerticalGradient(new RectangleF(0f, midY, Width, Height - midY),
                    Color.FromArgb(195, sheetBg), Color.FromArgb(255, sheetBg));
            }

            Rectangle topBand = new Rectangle(cx, topY, Math.Max(2, maxW), Math.Max(2, rListArea.Top - topY));
            string topSig = BuildQueueTopSig(maxW, cx, topY, hdrH, secY, inSelection);
            if (gpuTopLayer == null || gpuTopLayer.Width != topBand.Width || gpuTopLayer.Height != topBand.Height ||
                !string.Equals(gpuTopSig, topSig, StringComparison.Ordinal))
            {
                gpuPresenter.PauseTiming();
                try
                {
                    if (gpuTopLayer == null || gpuTopLayer.Width != topBand.Width || gpuTopLayer.Height != topBand.Height)
                    {
                        if (gpuTopLayer != null) gpuTopLayer.Dispose();
                        gpuTopLayer = new Bitmap(topBand.Width, topBand.Height, PixelFormat.Format32bppPArgb);
                    }
                    using (Graphics tg = Graphics.FromImage(gpuTopLayer))
                    {
                        tg.Clear(Color.Transparent);
                        tg.SmoothingMode = SmoothingMode.AntiAlias;
                        tg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                        tg.TranslateTransform(-topBand.X, -topBand.Y);
                        PaintQueueTopChrome(tg, maxW, cx, topY, hdrH, secY, inSelection, sugs, showVoteToggle);
                    }
                    gpuTopSig = topSig;
                    gpuTopGen++;
                }
                finally { gpuPresenter.ResumeTiming(); }
            }
            if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotTopBar, gpuTopLayer, gpuTopSig, gpuTopGen, false))
                gpuPresenter.DrawTexture(Direct2DPresenter.SlotTopBar, topBand, 1f);

            Rectangle botBand = Rectangle.Inflate(rBottomBar, 4, 4);
            botBand = Rectangle.Intersect(new Rectangle(0, 0, Width, Height), botBand);
            if (botBand.Width >= 2 && botBand.Height >= 2)
            {
                string botSig = BuildQueueBottomSig(inSelection);
                if (gpuBottomLayer == null || gpuBottomLayer.Width != botBand.Width || gpuBottomLayer.Height != botBand.Height ||
                    !string.Equals(gpuBottomSig, botSig, StringComparison.Ordinal))
                {
                    gpuPresenter.PauseTiming();
                    try
                    {
                        if (gpuBottomLayer == null || gpuBottomLayer.Width != botBand.Width || gpuBottomLayer.Height != botBand.Height)
                        {
                            if (gpuBottomLayer != null) gpuBottomLayer.Dispose();
                            gpuBottomLayer = new Bitmap(botBand.Width, botBand.Height, PixelFormat.Format32bppPArgb);
                        }
                        using (Graphics bgG = Graphics.FromImage(gpuBottomLayer))
                        {
                            bgG.Clear(Color.Transparent);
                            bgG.SmoothingMode = SmoothingMode.AntiAlias;
                            bgG.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                            bgG.TranslateTransform(-botBand.X, -botBand.Y);
                            PaintQueueBottomToolbar(bgG, inSelection);
                        }
                        gpuBottomSig = botSig;
                        gpuBottomGen++;
                    }
                    finally { gpuPresenter.ResumeTiming(); }
                }
                if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotBottomBar, gpuBottomLayer, gpuBottomSig, gpuBottomGen, false))
                    gpuPresenter.DrawTexture(Direct2DPresenter.SlotBottomBar, botBand, 1f);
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
