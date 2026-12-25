using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

// Active-row cookie, FAB, and Artist Hero top-bar GPU overlays for TrackList
partial class TrackList
{
    void DrawGpuActiveCookie(int first, float enterOffY)
    {
        if (Current == null || QueueMode || !Theme.UiEnhancements || Rows.Count == 0) return;
        float pad = Math.Max(3f, Dimensions.DpF(3f));
        Bitmap artBmp = ArtLoader.GetThumb(Current.Src);
        Bitmap showBmp = artBmp ?? ArtLoader.Placeholder(Current.Title + Current.Artist);
        long spinStep = loadingCur ? (sw.ElapsedMilliseconds / 16) : 0L;
        int angleKey = (int)Math.Round(ArtCookieAngle * 10f);
        bool syncedSlot = false;

        for (int i = first; i < Rows.Count && tops[i] - scroll < Height; i++)
        {
            Row r = Rows[i];
            if (!RowUsesGpuCookieOverlay(r, i)) continue;
            int y = tops[i] - scroll;
            int rh = tops[i + 1] - tops[i];
            if (rh <= 0 || y + rh < 0 || y > Height) continue;

            RectangleF cookieRf = ComputeRowCookieRect(r, i, y);
            int boxW = Math.Max(2, (int)Math.Ceiling(cookieRf.Width + pad * 2f));
            int boxH = Math.Max(2, (int)Math.Ceiling(cookieRf.Height + pad * 2f));
            if (!syncedSlot)
            {
                string cSig = string.Concat(
                    boxW.ToString(), "x", boxH.ToString(), "|",
                    Current.Src ?? "", "|", angleKey.ToString(), "|", spinStep.ToString(), "|",
                    showBmp != null ? RuntimeHelpers.GetHashCode(showBmp).ToString() : "0", "|",
                    Theme.OnPrimaryContainer.ToArgb().ToString(), "|", Dimensions.ScaleVersion.ToString());
                if (gpuCookieScratch == null || gpuCookieScratch.Width != boxW || gpuCookieScratch.Height != boxH ||
                    !string.Equals(gpuCookieSig, cSig, StringComparison.Ordinal))
                {
                    gpuPresenter.PauseTiming();
                    try
                    {
                        if (gpuCookieScratch == null || gpuCookieScratch.Width != boxW || gpuCookieScratch.Height != boxH)
                        {
                            if (gpuCookieScratch != null) gpuCookieScratch.Dispose();
                            gpuCookieScratch = new Bitmap(boxW, boxH, PixelFormat.Format32bppPArgb);
                        }
                        using (Graphics cg = Graphics.FromImage(gpuCookieScratch))
                        {
                            cg.Clear(Color.Transparent);
                            cg.SmoothingMode = SmoothingMode.AntiAlias;
                            cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            RectangleF localRf = new RectangleF(pad, pad, cookieRf.Width, cookieRf.Height);
                            using (GraphicsPath poly = Gfx.BuildScallopedPolygon(localRf, 9, 0.075f, ArtCookieAngle))
                                Gfx.DrawPolygonImage(cg, showBmp, poly, localRf, 1f);
                            if (loadingCur)
                            {
                                RectangleF sr = new RectangleF(localRf.X + localRf.Width * 0.25f, localRf.Y + localRf.Height * 0.25f, localRf.Width * 0.5f, localRf.Height * 0.5f);
                                M3ProgressIndicators.DrawCircularIndeterminate(cg, sr, sw.ElapsedMilliseconds / 1000.0,
                                    Theme.OnPrimaryContainer, Color.FromArgb(70, Theme.OnPrimaryContainer), 2.0f);
                            }
                        }
                        gpuCookieSig = cSig;
                        gpuCookieGen++;
                    }
                    finally
                    {
                        gpuPresenter.ResumeTiming();
                    }
                }
                syncedSlot = gpuPresenter.SyncTexture(Direct2DPresenter.SlotArt, gpuCookieScratch, gpuCookieSig, gpuCookieGen, false);
            }
            if (syncedSlot)
                gpuPresenter.DrawTexture(Direct2DPresenter.SlotArt, new RectangleF(cookieRf.X - pad, cookieRf.Y - pad + enterOffY, boxW, boxH), 1f);
        }
    }

    Rectangle ComputeLibraryFabRect(int fabBottomEdge, out string label, out IK fabIcon, out float expandT)
    {
        label = string.IsNullOrEmpty(LibraryFabLabel) ? "New playlist" : LibraryFabLabel;
        fabIcon = LibraryFabIcon != IK.None ? LibraryFabIcon : IK.Add;
        expandT = LibraryFabCompactOnScroll ? Math.Max(0f, Math.Min(1f, libFabExpandAnim)) : 1f;
        int fabH = Dimensions.Dp(52);
        float compactW = fabH;
        float expandedW = string.Equals(label, "Share", StringComparison.OrdinalIgnoreCase)
            ? Dimensions.DpF(108f)
            : (string.Equals(label, "Add a song", StringComparison.OrdinalIgnoreCase) ? Dimensions.DpF(140f) : Dimensions.DpF(148f));
        int curW = Math.Max(fabH, (int)Math.Round(compactW + (expandedW - compactW) * expandT));
        int fabX = Math.Max(12, Width - curW - Dimensions.GridScreenPadding);
        int fabY = Math.Max(8, fabBottomEdge - fabH - Dimensions.Dp(12));
        return new Rectangle(fabX, fabY, curW, fabH);
    }

    void DrawAnimatedLibraryFab(Graphics g, RectangleF rf, IK fabIcon, string label, float expandT, bool hot, bool pressed)
    {
        M3ButtonColors libColors = M3ButtonColors.ResolveFab(true);
        float rad = Math.Min(rf.Height * 0.5f, M3Buttons.FabCornerRadiusPx(M3FabSize.Regular));
        Color fill = M3Buttons.ApplyStateLayer(libColors.Container, libColors.Content, hot ? 1f : 0f, pressed ? 1f : 0f);
        using (SolidBrush sb = new SolidBrush(fill))
            Gfx.FillRoundF(g, rf, rad, sb);

        GraphicsState st = g.Save();
        g.SetClip(rf, CombineMode.Intersect);
        float icoSz = Dimensions.DpF(20f);
        float compactIcoX = rf.X + (rf.Width - icoSz) * 0.5f;
        float expandedIcoX = rf.X + Dimensions.DpF(16f);
        float icoX = compactIcoX + (expandedIcoX - compactIcoX) * expandT;
        float icoY = rf.Y + (rf.Height - icoSz) * 0.5f;
        Ico.Draw(g, fabIcon, new RectangleF(icoX, icoY, icoSz, icoSz), libColors.Content);

        float txtAlpha = Math.Max(0f, Math.Min(1f, (expandT - 0.28f) / 0.72f));
        if (txtAlpha > 0.02f && !string.IsNullOrEmpty(label))
        {
            float tx = icoX + icoSz + Dimensions.DpF(8f);
            Color txtCol = Color.FromArgb(Math.Max(1, Math.Min(255, (int)Math.Round(255f * txtAlpha))), libColors.Content);
            Txt.Draw(g, label, Theme.BodyBold, txtCol, new RectangleF(tx, rf.Y, Math.Max(10f, rf.Right - tx - Dimensions.DpF(12f)), rf.Height), 0);
        }
        g.Restore(st);
    }

    void DrawGpuFabs(Point mouse)
    {
        int fabBottomEdge = Math.Max(12, Height - bottomContentPad);
        M3ButtonColors fabColors = M3ButtonColors.ResolveFab(false);
        bool hotShuf = false;
        bool hotRec = false;
        bool hotLib = false;
        Rectangle union = Rectangle.Empty;

        if (ShowShuffleFab)
        {
            int rightMargin = Dimensions.Dp(16);
            int botMargin = Dimensions.Dp(16);
            int shufSize = M3Buttons.FabDimensionPx(M3FabSize.Regular);
            fabShuffleRect = new Rectangle(Width - rightMargin - shufSize, fabBottomEdge - shufSize - botMargin, shufSize, shufSize);
            hotShuf = fabShuffleRect.Contains(mouse);
            union = fabShuffleRect;

            if (ShowRecognitionFab)
            {
                int recSize = M3Buttons.FabDimensionPx(M3FabSize.Small);
                int recGap = Dimensions.Dp(12);
                fabRecognitionRect = new Rectangle(fabShuffleRect.X + (shufSize - recSize) / 2, fabShuffleRect.Y - recGap - recSize, recSize, recSize);
                hotRec = fabRecognitionRect.Contains(mouse);
                union = Rectangle.Union(union, fabRecognitionRect);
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
            hotRec = fabRecognitionRect.Contains(mouse);
            union = fabRecognitionRect;
        }
        else
        {
            fabShuffleRect = Rectangle.Empty;
            fabRecognitionRect = Rectangle.Empty;
        }

        string libLbl = "";
        IK fabIcon = IK.Add;
        float libExpandT = 1f;
        if (ShowLibraryFab)
        {
            fabLibraryRect = ComputeLibraryFabRect(fabBottomEdge, out libLbl, out fabIcon, out libExpandT);
            hotLib = fabLibraryHover || fabLibraryRect.Contains(mouse);
            union = union.IsEmpty ? fabLibraryRect : Rectangle.Union(union, fabLibraryRect);
        }
        else
        {
            fabLibraryRect = Rectangle.Empty;
        }

        if (union.IsEmpty) return;

        int pad = Dimensions.Dp(8);
        Rectangle drawBox = Rectangle.Intersect(new Rectangle(0, 0, Width, Height), Rectangle.Inflate(union, pad, pad));
        if (drawBox.Width < 4 || drawBox.Height < 4) return;

        int libExpandQ = (int)Math.Round(libExpandT * 60f);
        string sig = string.Concat(
            drawBox.X.ToString(), ",", drawBox.Y.ToString(), ",", drawBox.Width.ToString(), "x", drawBox.Height.ToString(), "|",
            ShowShuffleFab ? "1" : "0", ShowRecognitionFab ? "1" : "0", ShowLibraryFab ? "1" : "0", "|",
            libLbl, "|", libExpandQ.ToString(), "|", ((int)fabIcon).ToString(), "|",
            hotShuf ? "1" : "0", hotRec ? "1" : "0", hotLib ? "1" : "0",
            fabLibraryPressed ? "1" : "0", "|", Theme.Accent.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0",
            "|", Dimensions.ScaleVersion.ToString());

        if (gpuFabScratch == null || gpuFabScratch.Width != drawBox.Width || gpuFabScratch.Height != drawBox.Height ||
            !string.Equals(gpuFabSig, sig, StringComparison.Ordinal))
        {
            gpuPresenter.PauseTiming();
            try
            {
                if (gpuFabScratch == null || gpuFabScratch.Width != drawBox.Width || gpuFabScratch.Height != drawBox.Height)
                {
                    if (gpuFabScratch != null) gpuFabScratch.Dispose();
                    gpuFabScratch = new Bitmap(drawBox.Width, drawBox.Height, PixelFormat.Format32bppPArgb);
                }
                using (Graphics fg = Graphics.FromImage(gpuFabScratch))
                {
                    fg.SmoothingMode = SmoothingMode.AntiAlias;
                    fg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    fg.Clear(Color.Transparent);
                    fg.TranslateTransform(-drawBox.X, -drawBox.Y);

                    if (ShowShuffleFab && !fabShuffleRect.IsEmpty)
                    {
                        M3Buttons.DrawFab(fg, fabShuffleRect, M3FabSize.Regular, IK.Shuffle, null,
                            fabColors.Container, fabColors.Content, hotShuf ? 1f : 0f, 0f, false);
                    }
                    if (ShowRecognitionFab && !fabRecognitionRect.IsEmpty)
                    {
                        M3FabSize recMode = ShowShuffleFab ? M3FabSize.Small : M3FabSize.Regular;
                        M3Buttons.DrawFab(fg, fabRecognitionRect, recMode, IK.Mic, null,
                            fabColors.Container, fabColors.Content, hotRec ? 1f : 0f, 0f, false);
                    }
                    if (ShowLibraryFab && !fabLibraryRect.IsEmpty)
                    {
                        RectangleF rf = new RectangleF(fabLibraryRect.X + 0.5f, fabLibraryRect.Y + 0.5f, fabLibraryRect.Width - 1f, fabLibraryRect.Height - 1f);
                        DrawAnimatedLibraryFab(fg, rf, fabIcon, libLbl, libExpandT, hotLib, fabLibraryPressed);
                    }
                }
                gpuFabSig = sig;
                gpuFabGen++;
            }
            finally
            {
                gpuPresenter.ResumeTiming();
            }
        }

        if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotBg, gpuFabScratch, gpuFabSig, gpuFabGen, false))
            gpuPresenter.DrawTexture(Direct2DPresenter.SlotBg, drawBox, 1f);
    }

    void DrawGpuHeroTopBar(Point mouse)
    {
        int topH = GetHeroTopBarHeight();
        int btnSz = Dimensions.Dp(40);
        int btnY = (topH - btnSz) / 2;
        float icoSz = Dimensions.DpF(22f);
        float icoOff = (btnSz - icoSz) * 0.5f;
        bool compactBar = Width < Dimensions.Dp(600);

        heroBackRect = new Rectangle(Dimensions.Dp(12), btnY, btnSz, btnSz);
        if (compactBar)
            heroMoreRect = (HeroMenuClicked != null) ? new Rectangle(Width - Dimensions.Dp(10) - btnSz, btnY, btnSz, btnSz) : Rectangle.Empty;

        int barH = Math.Min(Height, topH + 2);
        if (barH < 4 || Width < 4) return;

        float prog = Math.Max(0f, Math.Min(1f, heroAppBarProgress));
        bool hotBack = heroBackRect.Contains(mouse);
        bool hotMore = compactBar && !heroMoreRect.IsEmpty && heroMoreRect.Contains(mouse);
        int progQ = (int)Math.Round(prog * 200f);
        string title = (Rows.Count > 0 && Rows[0] != null) ? (Rows[0].Head ?? "") : "";
        string sig = string.Concat(
            Width.ToString(), "x", barH.ToString(), "|", progQ.ToString(), "|",
            hotBack ? "1" : "0", hotMore ? "1" : "0", compactBar ? "1" : "0",
            (!heroMoreRect.IsEmpty) ? "1" : "0", "|", title, "|",
            Theme.Bg.ToArgb().ToString(), "|", Theme.Text.ToArgb().ToString(), "|",
            Dimensions.ScaleVersion.ToString());

        if (gpuHeroTopScratch == null || gpuHeroTopScratch.Width != Width || gpuHeroTopScratch.Height != barH ||
            !string.Equals(gpuHeroTopSig, sig, StringComparison.Ordinal))
        {
            gpuPresenter.PauseTiming();
            try
            {
                if (gpuHeroTopScratch == null || gpuHeroTopScratch.Width != Width || gpuHeroTopScratch.Height != barH)
                {
                    if (gpuHeroTopScratch != null) gpuHeroTopScratch.Dispose();
                    gpuHeroTopScratch = new Bitmap(Width, barH, PixelFormat.Format32bppPArgb);
                }
                using (Graphics hg = Graphics.FromImage(gpuHeroTopScratch))
                {
                    hg.Clear(Color.Transparent);
                    hg.SmoothingMode = SmoothingMode.AntiAlias;
                    hg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    int topAlpha = (int)Math.Round(255f * prog);
                    if (topAlpha > 2)
                    {
                        SmoothingMode prevSm = hg.SmoothingMode;
                        hg.SmoothingMode = SmoothingMode.None;
                        using (SolidBrush topBarBrush = new SolidBrush(Color.FromArgb(topAlpha, Theme.Bg)))
                            hg.FillRectangle(topBarBrush, new Rectangle(0, 0, Width, topH + 1));
                        hg.SmoothingMode = prevSm;
                    }
                    Color iconCol = Util.Lerp(Color.White, Theme.Text, prog);
                    int scrimAlpha = Math.Max(0, (int)Math.Round(102f * (1f - prog)));
                    if (scrimAlpha > 2)
                    {
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(scrimAlpha, 0, 0, 0)))
                            hg.FillEllipse(sb, heroBackRect);
                    }
                    if (hotBack)
                    {
                        using (SolidBrush hb = new SolidBrush(Color.FromArgb(42, 255, 255, 255)))
                            hg.FillEllipse(hb, heroBackRect);
                    }
                    Ico.Draw(hg, IK.Back, new RectangleF(heroBackRect.X + icoOff, heroBackRect.Y + icoOff, icoSz, icoSz), iconCol);

                    if (compactBar && !heroMoreRect.IsEmpty)
                    {
                        if (scrimAlpha > 2)
                        {
                            using (SolidBrush sb = new SolidBrush(Color.FromArgb(scrimAlpha, 0, 0, 0)))
                                hg.FillEllipse(sb, heroMoreRect);
                        }
                        if (hotMore)
                        {
                            using (SolidBrush hb = new SolidBrush(Color.FromArgb(42, 255, 255, 255)))
                                hg.FillEllipse(hb, heroMoreRect);
                        }
                        Ico.Draw(hg, IK.More, new RectangleF(heroMoreRect.X + icoOff, heroMoreRect.Y + icoOff, icoSz, icoSz), iconCol);
                    }

                    if (topAlpha > 4)
                    {
                        int titleX = heroBackRect.Right + Dimensions.Dp(10);
                        int titleRight = (!heroMoreRect.IsEmpty && compactBar) ? heroMoreRect.Left - Dimensions.Dp(8) : Width - Dimensions.Dp(16);
                        Txt.DrawTopBarTitle(hg, title, Theme.BigTitle, Color.FromArgb(topAlpha, Theme.Text), titleX, 0f, Math.Max(40, titleRight - titleX), topH);
                    }
                }
                gpuHeroTopSig = sig;
                gpuHeroTopGen++;
            }
            finally
            {
                gpuPresenter.ResumeTiming();
            }
        }

        if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotChrome, gpuHeroTopScratch, gpuHeroTopSig, gpuHeroTopGen, false))
            gpuPresenter.DrawTexture(Direct2DPresenter.SlotChrome, new RectangleF(0f, 0f, Width, barH), 1f);
    }

    void ShiftHeroBoundsY(int dy, bool compactBar)
    {
        if (dy == 0) return;
        for (int k = 0; k < 4; k++)
        {
            if (!heroActionRectsF[k].IsEmpty)
                heroActionRectsF[k] = new RectangleF(heroActionRectsF[k].X, heroActionRectsF[k].Y + dy, heroActionRectsF[k].Width, heroActionRectsF[k].Height);
        }
        heroSubRect = ShiftRectY(heroSubRect, dy);
        heroRadioRect = ShiftRectY(heroRadioRect, dy);
        heroShuffleRect = ShiftRectY(heroShuffleRect, dy);
        heroPlayRect = ShiftRectY(heroPlayRect, dy);
        heroUnblockRect = ShiftRectY(heroUnblockRect, dy);
        if (!compactBar) heroMoreRect = ShiftRectY(heroMoreRect, dy);
    }

    static Rectangle ShiftRectY(Rectangle r, int dy)
    {
        return r.IsEmpty ? r : new Rectangle(r.X, r.Y + dy, r.Width, r.Height);
    }

    static void ShiftRectArrayY(Rectangle[] arr, int dy)
    {
        if (arr == null) return;
        for (int i = 0; i < arr.Length; i++)
        {
            if (!arr[i].IsEmpty) arr[i] = new Rectangle(arr[i].X, arr[i].Y + dy, arr[i].Width, arr[i].Height);
        }
    }

    static void ShiftRowBoundsY(Row r, int dy)
    {
        if (r == null || dy == 0) return;

        if (r.Cards != null)
        {
            for (int k = 0; k < r.Cards.Count; k++)
            {
                ShelfCard c = r.Cards[k];
                if (c != null)
                {
                    c.Bounds = ShiftRectY(c.Bounds, dy);
                    c.PlayBounds = ShiftRectY(c.PlayBounds, dy);
                }
            }
        }

        ShiftRectArrayY(r.ChipBounds, dy);
        ShiftRectArrayY(r.SpeedDialArtistBounds, dy);
        ShiftRectArrayY(r.SpeedDialBounds, dy);
        r.RandomizeBounds = ShiftRectY(r.RandomizeBounds, dy);
        r.LatestCardBounds = ShiftRectY(r.LatestCardBounds, dy);
        r.LatestPlayBounds = ShiftRectY(r.LatestPlayBounds, dy);
        r.AboutCardBounds = ShiftRectY(r.AboutCardBounds, dy);
        ShiftRectArrayY(r.MoodBounds, dy);

        if (r.AutoPlaylists != null)
        {
            for (int k = 0; k < r.AutoPlaylists.Count; k++)
            {
                AutoPlaylistCard ap = r.AutoPlaylists[k];
                if (ap != null)
                {
                    ap.Bounds = ShiftRectY(ap.Bounds, dy);
                    ap.MoreBounds = ShiftRectY(ap.MoreBounds, dy);
                }
            }
        }

        r.LibTypeBounds = ShiftRectY(r.LibTypeBounds, dy);
        r.LibSortLabelBounds = ShiftRectY(r.LibSortLabelBounds, dy);
        r.LibSortDirBounds = ShiftRectY(r.LibSortDirBounds, dy);
        r.LibReorderBounds = ShiftRectY(r.LibReorderBounds, dy);
        r.LibSearchBounds = ShiftRectY(r.LibSearchBounds, dy);
        r.LibListToggleBounds = ShiftRectY(r.LibListToggleBounds, dy);
        r.LibGridToggleBounds = ShiftRectY(r.LibGridToggleBounds, dy);
        r.ColShuffleBounds = ShiftRectY(r.ColShuffleBounds, dy);
        r.ColPlayAllBounds = ShiftRectY(r.ColPlayAllBounds, dy);

        ShiftRectArrayY(r.QuickPickBounds, dy);
        ShiftRectArrayY(r.QuickPickMoreBounds, dy);
        r.PlayAllBounds = ShiftRectY(r.PlayAllBounds, dy);
        r.HeaderClearBounds = ShiftRectY(r.HeaderClearBounds, dy);
        r.SuggestionFillBounds = ShiftRectY(r.SuggestionFillBounds, dy);

        r.AlbumArtistBounds = ShiftRectY(r.AlbumArtistBounds, dy);
        if (r.AlbumArtistHits != null)
        {
            for (int k = 0; k < r.AlbumArtistHits.Count; k++)
            {
                ArtistHit h = r.AlbumArtistHits[k];
                if (!h.Rect.IsEmpty)
                {
                    h.Rect = new RectangleF(h.Rect.X, h.Rect.Y + dy, h.Rect.Width, h.Rect.Height);
                    r.AlbumArtistHits[k] = h;
                }
            }
        }
        r.AlbumBookmarkBounds = ShiftRectY(r.AlbumBookmarkBounds, dy);
        r.AlbumPlayBounds = ShiftRectY(r.AlbumPlayBounds, dy);
        r.AlbumShuffleBounds = ShiftRectY(r.AlbumShuffleBounds, dy);
        r.AlbumMoreBounds = ShiftRectY(r.AlbumMoreBounds, dy);
        r.AlbumDescToggleBounds = ShiftRectY(r.AlbumDescToggleBounds, dy);

        r.SectionPlayBounds = ShiftRectY(r.SectionPlayBounds, dy);
        r.SectionShuffleBounds = ShiftRectY(r.SectionShuffleBounds, dy);

        r.TopHeaderBounds = ShiftRectY(r.TopHeaderBounds, dy);
        r.TopMoreBounds = ShiftRectY(r.TopMoreBounds, dy);
        r.TopPlayBounds = ShiftRectY(r.TopPlayBounds, dy);
        r.TopSaveBounds = ShiftRectY(r.TopSaveBounds, dy);
        ShiftRectArrayY(r.TopSubBounds, dy);
        ShiftRectArrayY(r.TopSubMoreBounds, dy);
        ShiftRectArrayY(r.DotBounds, dy);
        r.StatsShuffleBounds = ShiftRectY(r.StatsShuffleBounds, dy);
        r.StatsModeBounds = ShiftRectY(r.StatsModeBounds, dy);
        ShiftRectArrayY(r.HeatmapCellBounds, dy);
        ShiftRectArrayY(r.ChartBarBounds, dy);
        r.ChartTrackBounds = ShiftRectY(r.ChartTrackBounds, dy);
    }

}
