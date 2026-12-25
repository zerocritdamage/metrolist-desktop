using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Text;

// 1:1 port of ui/screens/HomeContent.kt & ui/components/HomeComponents.kt & SpeedDialGrid.kt
partial class TrackList
{
    readonly List<M3CarouselItemLayout> shelfLayoutScratch = new List<M3CarouselItemLayout>(16);

    M3CarouselSpec GetCardShelfSpec(bool isWide, out int availW)
    {
        int pad = Dimensions.GridScreenPadding;
        availW = Math.Max(220, (Width > 100 ? Width : Dimensions.PhonePortraitWidth) - BarW() - pad * 2);
        return M3CarouselSpec.MusicShelf(isWide, availW);
    }

    void GetGridMetrics(bool isWide, out int availW, out int cols, out int gap, out int cardW, out int artH)
    {
        int pad = Dimensions.GridScreenPadding;
        availW = Math.Max(220, (Width > 100 ? Width : Dimensions.PhonePortraitWidth) - BarW() - pad * 2);
        gap = isWide ? Dimensions.Dp(12) : Dimensions.Dp(8);
        cols = isWide
            ? (availW >= 680 ? 3 : 2)
            : (availW >= 860 ? 5 : (availW >= 660 ? 4 : 3));
        cardW = Math.Min(isWide ? Dimensions.Dp(260) : Dimensions.Dp(210), (availW - gap * (cols - 1)) / cols);
        artH = isWide ? (int)Math.Round(cardW * 9.0 / 16.0) : cardW;
    }

    void GetSpeedDialMetrics(out int availW, out int gap, out int tileS, out int rowStride)
    {
        int pad = Dimensions.GridScreenPadding;
        availW = Math.Max(220, (Width > 100 ? Width : Dimensions.PhonePortraitWidth) - BarW() - pad * 2);
        gap = Dimensions.Dp(8);
        tileS = (availW - gap * 2) / 3;
        rowStride = tileS + gap;
    }

    void GetAutoPlaylistMetrics(out int availW, out int cols, out int gap, out int cardW, out int rowPitch)
    {
        int pad = Dimensions.GridScreenPadding;
        availW = Math.Max(200, (Width > 100 ? Width : Dimensions.PhonePortraitWidth) - BarW() - pad * 2);
        gap = Dimensions.Dp(10);
        cols = availW >= 540 ? 4 : 3;
        cardW = Math.Max(64, (availW - gap * (cols - 1)) / cols);
        rowPitch = cardW + Dimensions.Dp(42);
    }

    // Centered circular pagination dots (HomeScreen.kt)
    void DrawPaginationDots(Graphics g, Row r, int yDots, int pageCount, int activePage)
    {
        r.PageCount = Math.Max(1, pageCount);
        if (pageCount <= 1)
        {
            r.DotBounds = new Rectangle[0];
            return;
        }
        int dotSize = Dimensions.Dp(8);
        int dotGap = Dimensions.Dp(8);
        int totalW = pageCount * dotSize + (pageCount - 1) * dotGap;
        int startX = (Width - BarW() - totalW) / 2;
        r.DotBounds = new Rectangle[pageCount];

        for (int p = 0; p < pageCount; p++)
        {
            int dx = startX + p * (dotSize + dotGap);
            r.DotBounds[p] = new Rectangle(dx - 4, yDots - 4, dotSize + 8, dotSize + 8);
            Color c = (p == activePage) ? Theme.Accent : Color.FromArgb(95, Theme.Muted);
            using (SolidBrush b = new SolidBrush(c))
                g.FillEllipse(b, new RectangleF(dx, yDots, dotSize, dotSize));
        }
    }

    // 1:1 port of HomeContent.kt HorizontalMultiBrowseCarousel + VideoShelf (YTGridItem card chrome)
    void DrawCardShelf(Graphics g, Row r, int i, int y)
    {
        if (r.Cards == null || r.Cards.Count == 0) return;
        int bw = BarW();
        if (ArtLoader.DisableImages)
        {
            int sStartX = Dimensions.GridScreenPadding;
            int sAvailW = Math.Max(160, Width - bw - sStartX * 2);
            int sCardW = Dimensions.Dp(170);
            int sCardH = Dimensions.Dp(64);
            int sGap = Dimensions.Dp(8);
            int sStride = sCardW + sGap;
            r.MaxScrollX = Math.Max(0, r.Cards.Count * sCardW + Math.Max(0, r.Cards.Count - 1) * sGap - sAvailW);
            r.PageStride = sStride;
            if (r.ScrollX > r.MaxScrollX) r.ScrollX = r.MaxScrollX;
            if (r.ScrollX < 0) r.ScrollX = 0;
            r.DotBounds = new Rectangle[0];
            Point sm = frameMouse;
            GraphicsState sClip = g.Save();
            g.SetClip(new Rectangle(sStartX, y, sAvailW, sCardH + Dimensions.Dp(14)), CombineMode.Intersect);
            for (int k = 0; k < r.Cards.Count; k++)
            {
                ShelfCard sc = r.Cards[k];
                int cx = sStartX + k * sStride - (int)Math.Round(r.ScrollX);
                Rectangle cr = new Rectangle(cx, y + Dimensions.Dp(5), sCardW, sCardH);
                sc.Bounds = cr;
                sc.PlayBounds = Rectangle.Empty;
                if (cr.Right < sStartX || cr.Left > sStartX + sAvailW) continue;
                bool hov = cr.Contains(sm) && !dragHoriz;
                using (SolidBrush cb = new SolidBrush(hov ? Theme.SurfaceContainerHigh : Theme.SurfaceContainer))
                    Gfx.FillRoundF(g, new RectangleF(cr.X, cr.Y, cr.Width, cr.Height), Dimensions.DpF(14f), cb);
                RectangleF tRf, sRf;
                SongRowComponent.ComputeTextLayout(new RectangleF(cr.X, cr.Y, cr.Width, cr.Height), cr.X + Dimensions.Dp(12), cr.Right - Dimensions.Dp(12), out tRf, out sRf);
                Txt.DrawExact(g, sc.Title, Theme.BodyBold, Theme.Text, tRf, 0);
                if (!string.IsNullOrEmpty(sc.Sub))
                    Txt.DrawExact(g, sc.Sub, Theme.Small, Theme.Muted, sRf, 0);
            }
            g.Restore(sClip);
            return;
        }
        bool isWide = r.Cards[0].IsWidescreen;
        int availW;
        M3CarouselSpec spec = GetCardShelfSpec(isWide, out availW);

        int startX = Dimensions.GridScreenPadding;
        int originY = y + Dimensions.Dp(5);
        M3CarouselMetrics metrics = M3Carousel.ComputeLayout(availW, r.Cards.Count, r.ScrollX, spec, startX, originY, shelfLayoutScratch);
        r.MaxScrollX = metrics.MaxScroll;
        r.PageStride = metrics.ItemStep;
        if (r.ScrollX > r.MaxScrollX) r.ScrollX = r.MaxScrollX;
        if (r.ScrollX < 0) r.ScrollX = 0;
        r.DotBounds = new Rectangle[0];

        for (int k = 0; k < r.Cards.Count; k++)
        {
            r.Cards[k].Bounds = Rectangle.Empty;
            r.Cards[k].PlayBounds = Rectangle.Empty;
        }

        Point mouse = frameMouse;
        double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;

        GraphicsState clipState = g.Save();
        using (GraphicsPath containerClip = Gfx.RoundF(new RectangleF(startX, y - 2, availW, metrics.TotalHeight + Dimensions.Dp(18)), spec.CornerRadius))
            g.SetClip(containerClip, CombineMode.Intersect);

        for (int idx = 0; idx < shelfLayoutScratch.Count; idx++)
        {
            M3CarouselItemLayout item = shelfLayoutScratch[idx];
            int k = item.Index;
            if (k < 0 || k >= r.Cards.Count) continue;
            ShelfCard sc = r.Cards[k];

            sc.Bounds = item.CardBounds;
            sc.PlayBounds = Rectangle.Empty;
            if (paintingUnderlay && !g.IsVisible(item.CardBounds)) continue;

            bool hoverCard = item.CardBounds.Contains(mouse) && !dragHoriz;
            bool isArtistCircle = sc.IsCircle || (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase));

            Rectangle maskRect = item.MaskRect;
            Rectangle fullRect = item.FullRect;
            RectangleF maskRf = new RectangleF(maskRect.X, maskRect.Y, maskRect.Width, maskRect.Height);
            RectangleF fullRf = new RectangleF(fullRect.X, fullRect.Y, fullRect.Width, fullRect.Height);
            int radius = isArtistCircle ? Math.Min(Theme.RPill, item.CornerRadius) : item.CornerRadius;
            if (isArtistCircle && item.VisibleRatio >= 0.99f) radius = Theme.RPill;

            bool hasCollage = !isArtistCircle && sc.CollageImgKeys != null && sc.CollageImgKeys.Length >= 2;
            if (hasCollage)
            {
                if (maskRect.Width != fullRect.Width)
                {
                    GraphicsState itemClip = g.Save();
                    try
                    {
                        using (GraphicsPath mp = Gfx.RoundF(maskRf, item.CornerRadius))
                            g.SetClip(mp, CombineMode.Intersect);
                        AutoPlaylistArt.Draw(g, fullRect, item.CornerRadius, 5, IK.List, null, sc.CollageImgKeys);
                    }
                    finally
                    {
                        g.Restore(itemClip);
                    }
                }
                else
                {
                    AutoPlaylistArt.Draw(g, maskRect, item.CornerRadius, 5, IK.List, null, sc.CollageImgKeys);
                }
            }
            else
            {
                int artistSide = isArtistCircle ? Math.Max(4, Math.Min(maskRect.Width, maskRect.Height)) : 0;
                Rectangle artistRect = isArtistCircle
                    ? new Rectangle(maskRect.X + (maskRect.Width - artistSide) / 2, maskRect.Y + (maskRect.Height - artistSide) / 2, artistSide, artistSide)
                    : maskRect;
                RectangleF artistRf = new RectangleF(artistRect.X, artistRect.Y, artistRect.Width, artistRect.Height);

                Bitmap thumb = !string.IsNullOrEmpty(sc.ImgKey) ? ArtLoader.GetThumb(sc.ImgKey) : null;
                if (thumb != null)
                {
                    if (isArtistCircle)
                    {
                        if (Theme.UiEnhancements)
                            Gfx.DrawCachedArtistPolygonScaled(g, thumb, fullRf, artistRf, sc.Title);
                        else
                            Gfx.DrawRoundImage(g, thumb, artistRect, Theme.RPill);
                    }
                    else
                    {
                        M3Carousel.DrawMaskedImage(g, thumb, maskRect, fullRect, radius);
                    }
                }
                else if (isArtistCircle)
                {
                    bool loadingArt = sc.ImgPending || (!string.IsNullOrEmpty(sc.ImgKey) && ArtLoader.IsLoading(sc.ImgKey));
                    if (loadingArt)
                    {
                        sawShimmer = true;
                        Shimmer(g, artistRect, Theme.RPill, ph, k);
                    }
                    else if (Theme.UiEnhancements)
                    {
                        using (GraphicsPath poly = Gfx.BuildArtistPolygon(artistRf, sc.Title))
                        using (SolidBrush ab = new SolidBrush(Theme.SecondaryContainer))
                            g.FillPath(ab, poly);
                        if (artistSide >= Dimensions.Dp(26))
                        {
                            float pSz = Math.Min(Dimensions.DpF(34f), artistSide * 0.45f);
                            Ico.Draw(g, IK.Person, new RectangleF(artistRect.X + (artistSide - pSz) * 0.5f, artistRect.Y + (artistSide - pSz) * 0.5f, pSz, pSz), Theme.OnSecondaryContainer);
                        }
                    }
                    else
                    {
                        DrawArtistPlaceholderCircle(g, artistRect);
                    }
                }
                else
                {
                    bool loadingArt = sc.ImgPending || (!string.IsNullOrEmpty(sc.ImgKey) && ArtLoader.IsLoading(sc.ImgKey));
                    if (loadingArt)
                    {
                        sawShimmer = true;
                        Shimmer(g, maskRect, item.CornerRadius, ph, k);
                    }
                    else
                    {
                        M3Carousel.DrawMaskedImage(g, ArtLoader.Placeholder(sc.Title + sc.Artist), maskRect, fullRect, item.CornerRadius);
                    }
                }
            }

            if (hoverCard && !isArtistCircle)
                M3Carousel.DrawStateLayer(g, maskRect, item.CornerRadius, true, false);

            if (!isArtistCircle && !isWide && !hasCollage && !Theme.UiEnhancements && item.VisibleRatio >= 0.80f)
            {
                int playSz = Dimensions.Dp(28);
                Rectangle playCircle = new Rectangle(maskRect.Right - playSz - 8, maskRect.Bottom - playSz - 8, playSz, playSz);
                sc.PlayBounds = sc.Bounds.IsEmpty ? Rectangle.Empty : playCircle;
                bool hotPlay = playCircle.Contains(mouse) && !dragHoriz;
                using (SolidBrush pb = new SolidBrush(hotPlay ? Theme.Accent : Color.FromArgb(215, Theme.SurfaceHigh)))
                    g.FillEllipse(pb, playCircle);
                float pIco = Dimensions.DpF(15f);
                Ico.Draw(g, IK.Play, new RectangleF(playCircle.X + (playSz - pIco) * 0.5f, playCircle.Y + (playSz - pIco) * 0.5f, pIco, pIco),
                         hotPlay ? Theme.OnAccent : Theme.Text);
            }

            int align = isArtistCircle ? 1 : 0;
            M3Carousel.DrawCaption(g, item, sc.Title, sc.Sub, align, Theme.Text, Theme.Muted);
        }

        g.Restore(clipState);
    }

    // 1:1 port of Metrolist ArtistItemsScreen.kt LazyVerticalGrid
    void DrawCardGrid(Graphics g, Row r, int i, int y)
    {
        if (r.Cards == null || r.Cards.Count == 0) return;
        if (ArtLoader.DisableImages)
        {
            int rowPitch = SongRowComponent.RowHeight;
            int marginX = SongRowComponent.RowMarginX(false);
            Point gm = frameMouse;
            for (int k = 0; k < r.Cards.Count; k++)
            {
                ShelfCard sc = r.Cards[k];
                int cy = y + Dimensions.Dp(4) + k * rowPitch;
                RectangleF rowRf = SongRowComponent.ComputeRowBounds(marginX, cy, Width, BarW(), rowPitch);
                sc.Bounds = Rectangle.Round(rowRf);
                sc.PlayBounds = Rectangle.Empty;
                bool hov = sc.Bounds.Contains(gm);
                SongRowComponent.DrawRowBackground(g, rowRf, false, false, hov ? 1f : 0f);
                RectangleF tRf, sRf;
                SongRowComponent.ComputeTextLayout(rowRf, (int)Math.Round(rowRf.X) + Dimensions.Dp(14), (int)Math.Round(rowRf.Right) - Dimensions.Dp(14), out tRf, out sRf);
                Txt.DrawExact(g, sc.Title, Theme.BodyBold, Theme.Text, tRf, 0);
                if (!string.IsNullOrEmpty(sc.Sub))
                    Txt.DrawExact(g, sc.Sub, Theme.Small, Theme.Muted, sRf, 0);
            }
            return;
        }
        bool isWide = r.Cards[0].IsWidescreen;
        int availW, cols, gap, cardW, artH;
        GetGridMetrics(isWide, out availW, out cols, out gap, out cardW, out artH);
        int rowStride = artH + Dimensions.Dp(52);
        int startX = Dimensions.GridScreenPadding;
        Point mouse = frameMouse;
        double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;

        int clipTop = activePaintClip.IsEmpty ? 0 : activePaintClip.Top;
        int clipBot = activePaintClip.IsEmpty ? Height : activePaintClip.Bottom;
        for (int k = 0; k < r.Cards.Count; k++)
        {
            ShelfCard sc = r.Cards[k];
            int col = k % cols;
            int row = k / cols;
            int cx = startX + col * (cardW + gap);
            int cy = y + 4 + row * rowStride;
            Rectangle cardRect = new Rectangle(cx, cy, cardW, artH + Dimensions.Dp(44));
            sc.Bounds = cardRect;
            sc.PlayBounds = Rectangle.Empty;
            if (cardRect.Bottom < clipTop || cardRect.Top > clipBot) continue;
            if (paintingUnderlay && !g.IsVisible(cardRect)) continue;

            bool hoverCard = cardRect.Contains(mouse);
            bool isArtistCircle = sc.IsCircle || (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase));

            Rectangle artRect = new Rectangle(cardRect.X, cy, cardW, artH);
            RectangleF artRf = new RectangleF(artRect.X, artRect.Y, artRect.Width, artRect.Height);
            Bitmap thumb = !string.IsNullOrEmpty(sc.ImgKey) ? ArtLoader.GetThumb(sc.ImgKey) : null;
            int radius = isArtistCircle ? Theme.RPill : (Theme.UiEnhancements ? Dimensions.Dp(12) : Dimensions.Dp(6));
            if (thumb != null)
            {
                if (isArtistCircle && Theme.UiEnhancements)
                    Gfx.DrawCachedArtistPolygon(g, thumb, artRf, sc.Title);
                else
                    Gfx.DrawRoundImage(g, thumb, artRect, radius);
            }
            else if (isArtistCircle)
            {
                bool loadingArt = sc.ImgPending || (!string.IsNullOrEmpty(sc.ImgKey) && ArtLoader.IsLoading(sc.ImgKey));
                if (loadingArt)
                {
                    sawShimmer = true;
                    Shimmer(g, artRect, radius, ph, k);
                }
                else if (Theme.UiEnhancements)
                {
                    using (GraphicsPath poly = Gfx.BuildArtistPolygon(artRf, sc.Title))
                    using (SolidBrush ab = new SolidBrush(Theme.SecondaryContainer))
                        g.FillPath(ab, poly);
                    float pSz = Dimensions.DpF(34f);
                    Ico.Draw(g, IK.Person, new RectangleF(artRect.X + (cardW - pSz) / 2f, artRect.Y + (artH - pSz) / 2f, pSz, pSz), Theme.OnSecondaryContainer);
                }
                else
                {
                    DrawArtistPlaceholderCircle(g, artRect);
                }
            }
            else
            {
                bool loadingArt = sc.ImgPending || (!string.IsNullOrEmpty(sc.ImgKey) && ArtLoader.IsLoading(sc.ImgKey));
                if (loadingArt)
                {
                    sawShimmer = true;
                    Shimmer(g, artRect, radius, ph, k);
                }
                else
                {
                    Gfx.DrawRoundImage(g, ArtLoader.Placeholder(sc.Title + sc.Artist), artRect, radius);
                }
            }

            if (hoverCard && !isArtistCircle)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, Theme.Text)))
                    Gfx.FillRoundF(g, artRf, radius, hb);
            }
            if (!isArtistCircle && !isWide && !Theme.UiEnhancements)
            {
                int playSz = Dimensions.Dp(28);
                Rectangle playCircle = new Rectangle(artRect.Right - playSz - 8, artRect.Bottom - playSz - 8, playSz, playSz);
                sc.PlayBounds = playCircle;
                bool hotPlay = playCircle.Contains(mouse);
                using (SolidBrush pb = new SolidBrush(hotPlay ? Theme.Accent : Color.FromArgb(215, Theme.SurfaceHigh)))
                    g.FillEllipse(pb, playCircle);
                float pIco = Dimensions.DpF(15f);
                Ico.Draw(g, IK.Play, new RectangleF(playCircle.X + (playSz - pIco) * 0.5f, playCircle.Y + (playSz - pIco) * 0.5f, pIco, pIco),
                         hotPlay ? Theme.OnAccent : Theme.Text);
            }

            int align = isArtistCircle ? 1 : 0;
            Rectangle titleRect = new Rectangle(cardRect.X, artRect.Bottom + Dimensions.Dp(5), cardW, Dimensions.Dp(18));
            Txt.Draw(g, sc.Title, Theme.BodyBold, Theme.Text, titleRect, align);

            Rectangle subRect = new Rectangle(cardRect.X, titleRect.Bottom + 1, cardW, Dimensions.Dp(16));
            Txt.Draw(g, sc.Sub, Theme.Small, Theme.Muted, subRect, align);
        }
    }

    // 1:1 port of SpeedDialGrid.kt (3x3 square tiles + 5-pip Dice tile)
    void DrawSpeedDial(Graphics g, Row r, int i, int y)
    {
        if (r.SpeedDialTracks == null && (r.SpeedDialArtists == null || r.SpeedDialArtists.Count == 0)) return;
        int bw = BarW();
        int availW, gap, tileS, rowStride;
        GetSpeedDialMetrics(out availW, out gap, out tileS, out rowStride);
        int artCount = r.SpeedDialArtists != null ? r.SpeedDialArtists.Count : 0;
        int trkCount = r.SpeedDialTracks != null ? r.SpeedDialTracks.Count : 0;
        int totalItems = artCount + trkCount;

        int pageCount = totalItems <= 8 ? 1 : (1 + (totalItems - 8 + 8) / 9);
        r.PageCount = pageCount;
        r.PageIndex = Math.Max(0, Math.Min(pageCount - 1, r.PageIndex));
        r.SpeedDialArtistBounds = new Rectangle[artCount];
        r.SpeedDialBounds = new Rectangle[trkCount];
        r.RandomizeBounds = Rectangle.Empty;

        Point mouse = frameMouse;
        int gridW = 3 * tileS + 2 * gap;
        int startX = (Width - bw - gridW) / 2;
        int pageStride = gridW + gap * 2;
        r.PageStride = pageStride;
        int scrollPx = (int)Math.Round(r.AnimPagePos * pageStride);

        int rowsUsed = Math.Max(1, Math.Min(3, ((totalItems + 1) + 2) / 3));
        GraphicsState clipState = g.Save();
        g.SetClip(new Rectangle(startX - 6, y - 6, gridW + 12, rowsUsed * rowStride + 12), CombineMode.Intersect);
        float tileRad = Dimensions.DpF(Theme.UiEnhancements ? 12f : 6f);
        LinearGradientBrush[] rowGrads = new LinearGradientBrush[rowsUsed];
        try
        {
            for (int p = 0; p < pageCount; p++)
            {
                int pageOffsetX = startX + p * pageStride - scrollPx;
                if (pageOffsetX + gridW < startX || pageOffsetX > startX + gridW) continue;

                int startIdx = p == 0 ? 0 : (8 + (p - 1) * 9);
                int maxOnPage = p == 0 ? Math.Min(8, totalItems) : Math.Min(9, totalItems - startIdx);
                int totalSlotsOnPage = p == 0 ? (maxOnPage + 1) : maxOnPage;

                for (int slot = 0; slot < totalSlotsOnPage; slot++)
                {
                    int col = slot % 3;
                    int row = slot / 3;
                    int tx = pageOffsetX + col * (tileS + gap);
                    int ty = y + 4 + row * rowStride;
                    Rectangle tr = new Rectangle(tx, ty, tileS, tileS);
                    RectangleF trF = new RectangleF(tr.X, tr.Y, tr.Width, tr.Height);
                    bool visibleOnPage = (tr.Right > startX + 8 && tr.Left < startX + gridW - 8);

                    if (p == 0 && slot == maxOnPage)
                    {
                        if (visibleOnPage) r.RandomizeBounds = tr;
                        bool hotRand = visibleOnPage && tr.Contains(mouse) && !dragHoriz;
                        Color diceFill = hotRand ? Theme.Hover(Theme.SecondaryContainer, Theme.OnSecondaryContainer, 0.14f) : Theme.SecondaryContainer;
                        Color diceFg = Theme.OnSecondaryContainer;
                        using (SolidBrush sb = new SolidBrush(diceFill))
                            Gfx.FillRoundF(g, trF, tileRad, sb);

                        float dotR = Math.Max(3.0f, tileS * 0.048f);
                        float off = tileS * 0.25f;
                        float cx = tr.X + tileS * 0.5f;
                        float cy = tr.Y + tileS * 0.5f;
                        using (SolidBrush db = new SolidBrush(diceFg))
                        {
                            g.FillEllipse(db, cx - off - dotR, cy - off - dotR, dotR * 2f, dotR * 2f);
                            g.FillEllipse(db, cx + off - dotR, cy - off - dotR, dotR * 2f, dotR * 2f);
                            g.FillEllipse(db, cx - dotR, cy - dotR, dotR * 2f, dotR * 2f);
                            g.FillEllipse(db, cx - off - dotR, cy + off - dotR, dotR * 2f, dotR * 2f);
                            g.FillEllipse(db, cx + off - dotR, cy + off - dotR, dotR * 2f, dotR * 2f);
                        }
                    }
                    else
                    {
                        int itemIdx = startIdx + slot;
                        if (itemIdx >= totalItems) continue;

                        bool isArtistTile = itemIdx < artCount;
                        ShelfCard ac = isArtistTile ? r.SpeedDialArtists[itemIdx] : null;
                        bool isCircular = isArtistTile && ac != null && ac.IsCircle;
                        string title = "";
                        Bitmap bmp = null;
                        bool loadingTile = false;
                        bool isCur = false;
                        bool isPinned = false;
                        bool useAutoArt = false;

                        if (isArtistTile && ac != null)
                        {
                            if (visibleOnPage) r.SpeedDialArtistBounds[itemIdx] = tr;
                            title = ac.Title ?? "Artist";
                            isPinned = !string.IsNullOrEmpty(ac.PinKey) && IsPinnedSpeedDial != null && IsPinnedSpeedDial(ac.PinKey);
                            useAutoArt = !isCircular && (ac.ArtStyle >= 0 || (ac.CollageImgKeys != null && ac.CollageImgKeys.Length >= 2));
                            if (!useAutoArt)
                            {
                                bmp = !string.IsNullOrEmpty(ac.ImgKey) ? ArtLoader.GetThumb(ac.ImgKey) : null;
                                loadingTile = bmp == null && (ac.ImgPending || (!string.IsNullOrEmpty(ac.ImgKey) && ArtLoader.IsLoading(ac.ImgKey)));
                            }
                        }
                        else
                        {
                            int trackIdx = itemIdx - artCount;
                            if (trackIdx >= trkCount) continue;
                            Track st = r.SpeedDialTracks[trackIdx];
                            if (visibleOnPage) r.SpeedDialBounds[trackIdx] = tr;
                            title = st.Title ?? "";
                            bmp = ArtLoader.GetThumb(st.Src);
                            isCur = Current != null && st.Src == Current.Src;
                            isPinned = IsPinnedSpeedDial != null && !string.IsNullOrEmpty(st.Src) && IsPinnedSpeedDial(st.Src);
                        }

                        bool hot = visibleOnPage && tr.Contains(mouse) && !dragHoriz;
                        if (useAutoArt && ac != null)
                        {
                            AutoPlaylistArt.Draw(g, tr, tileRad, ac.ArtStyle >= 0 ? ac.ArtStyle : 5, ac.FallbackIcon, ac.ImgKey, ac.CollageImgKeys);
                        }
                        else if (loadingTile)
                        {
                            sawShimmer = true;
                            double sdPh = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                            Shimmer(g, tr, (int)tileRad, sdPh, itemIdx);
                        }
                        else
                        {
                            Bitmap drawBmp = bmp ?? ArtLoader.Placeholder(title);
                            if (isCircular && Theme.UiEnhancements)
                                Gfx.DrawCachedArtistPolygon(g, drawBmp, trF, title);
                            else
                                Gfx.DrawRoundImage(g, drawBmp, tr, isCircular ? Theme.RPill : (int)tileRad);
                        }

                        RectangleF rfEdge = new RectangleF(tr.X - 0.35f, tr.Y - 0.35f, tr.Width + 0.7f, tr.Height + 0.7f);
                        float sdOverlayRad = (isCircular && !Theme.UiEnhancements) ? tr.Width * 0.5f : (tileRad + 0.2f);
                        LinearGradientBrush lgb = (row >= 0 && row < rowGrads.Length) ? rowGrads[row] : null;
                        if (lgb == null)
                        {
                            lgb = new LinearGradientBrush(
                                new PointF(0f, tr.Y), new PointF(0f, tr.Bottom + 0.5f),
                                Color.FromArgb(0, 0, 0, 0), Color.FromArgb(204, 0, 0, 0));
                            ColorBlend cb = new ColorBlend(3);
                            cb.Colors = new Color[] { Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(204, 0, 0, 0) };
                            cb.Positions = new float[] { 0f, 0.45f, 1f };
                            lgb.InterpolationColors = cb;
                            lgb.WrapMode = WrapMode.TileFlipXY;
                            if (row >= 0 && row < rowGrads.Length) rowGrads[row] = lgb;
                        }
                        if (isCircular && Theme.UiEnhancements)
                        {
                            if (Gfx.FastScrollQuality)
                            {
                                Gfx.FillRoundF(g, rfEdge, tr.Width * 0.5f, lgb);
                            }
                            else
                            {
                                GraphicsState polySt = g.Save();
                                g.SmoothingMode = SmoothingMode.AntiAlias;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                using (GraphicsPath poly = Gfx.BuildArtistPolygon(trF, title))
                                    g.FillPath(lgb, poly);
                                g.Restore(polySt);
                            }
                        }
                        else
                        {
                            Gfx.FillRoundF(g, rfEdge, sdOverlayRad, lgb);
                        }
                        if (isCur && !Theme.UiEnhancements)
                        {
                            using (SolidBrush hb = new SolidBrush(Color.FromArgb(153, 0, 0, 0)))
                                Gfx.FillRoundF(g, rfEdge, sdOverlayRad, hb);
                            if (playing) DrawEqColor(g, tr, Color.White);
                            else Ico.Draw(g, IK.Play, new RectangleF(tr.X + (tileS - 20) / 2f, tr.Y + (tileS - 20) / 2f, 20, 20), Color.White);
                        }
                        else if (hot)
                        {
                            using (SolidBrush hl = new SolidBrush(Color.FromArgb(24, Theme.Text)))
                            {
                                if (isCircular && Theme.UiEnhancements)
                                {
                                    GraphicsState hlSt = g.Save();
                                    g.SmoothingMode = SmoothingMode.AntiAlias;
                                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                    using (GraphicsPath poly = Gfx.BuildArtistPolygon(trF, title))
                                        g.FillPath(hl, poly);
                                    g.Restore(hlSt);
                                }
                                else
                                {
                                    Gfx.FillRoundF(g, trF, sdOverlayRad, hl);
                                }
                            }
                        }

                        int textMaxW = tileS - 12 - (isCircular ? 14 : 0);
                        Txt.Draw(g, title, Theme.SmallBold, Color.White, new RectangleF(tr.X + 6, tr.Bottom - Dimensions.Dp(22), Math.Max(20, textMaxW), Dimensions.Dp(17)), 0);
                        if (isCircular)
                        {
                            Ico.Draw(g, IK.ChevronRight, new RectangleF(tr.Right - 19, tr.Bottom - Dimensions.Dp(21), 14, 14), Color.White);
                        }
                        if (isPinned)
                        {
                            float badgeSz = Dimensions.DpF(22f);
                            RectangleF badgeR = new RectangleF(tr.Right - badgeSz - Dimensions.DpF(5f), tr.Y + Dimensions.DpF(5f), badgeSz, badgeSz);
                            GraphicsState pinSt = g.Save();
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            using (SolidBrush pinBg = new SolidBrush(Color.FromArgb(190, 18, 16, 20)))
                                g.FillEllipse(pinBg, badgeR);
                            g.Restore(pinSt);
                            float pinIco = Dimensions.DpF(12f);
                            Ico.Draw(g, IK.Pin, new RectangleF(badgeR.X + (badgeSz - pinIco) * 0.5f, badgeR.Y + (badgeSz - pinIco) * 0.5f, pinIco, pinIco), Color.FromArgb(245, 255, 255, 255));
                        }
                    }
                }
            }
        }
        finally
        {
            for (int ri = 0; ri < rowGrads.Length; ri++)
                if (rowGrads[ri] != null) rowGrads[ri].Dispose();
            g.Restore(clipState);
        }

        int dotsY = y + Dimensions.Dp(4) + rowsUsed * rowStride + Dimensions.Dp(4);
        DrawPaginationDots(g, r, dotsY, pageCount, r.PageIndex);
    }

    void DrawMoodGrid(Graphics g, Row r, int i, int y)
    {
        if (r.MoodItems == null || r.MoodItems.Count == 0) return;
        int rowsCount = Math.Min(4, r.MoodItems.Count);
        int colsCount = Math.Max(1, (r.MoodItems.Count + rowsCount - 1) / rowsCount);
        int pillW = Dimensions.Dp(185);
        int pillH = Dimensions.Dp(52);
        int colGap = Dimensions.Dp(5);
        int rowGap = Dimensions.Dp(5);
        int startX = Dimensions.GridScreenPadding;
        int availW = Math.Max(180, Width - BarW() - startX * 2);
        int totalW = colsCount * pillW + Math.Max(0, colsCount - 1) * colGap;
        r.MaxScrollX = Math.Max(0, totalW - availW);
        if (r.ScrollX > r.MaxScrollX) r.ScrollX = r.MaxScrollX;
        if (r.ScrollX < 0) r.ScrollX = 0;

        int scrollPx = (int)Math.Round(r.ScrollX);
        Point mouse = frameMouse;
        r.MoodBounds = new Rectangle[r.MoodItems.Count];
        GraphicsState clipState = g.Save();
        g.SetClip(new Rectangle(0, y, Width - BarW(), rowsCount * pillH + Math.Max(0, rowsCount - 1) * rowGap + 12), CombineMode.Intersect);

        float outerRad = Dimensions.DpF(12f);
        float innerRad = Dimensions.DpF(5f);
        for (int k = 0; k < r.MoodItems.Count; k++)
        {
            int col = k / rowsCount;
            int row = k % rowsCount;
            int px = startX + col * (pillW + colGap) - scrollPx;
            int py = y + 4 + row * (pillH + rowGap);
            Rectangle pr = new Rectangle(px, py, pillW, pillH);
            if (pr.Right < 0 || pr.Left > Width - BarW())
            {
                r.MoodBounds[k] = Rectangle.Empty;
                continue;
            }
            r.MoodBounds[k] = pr;
            MoodAndGenreItem item = r.MoodItems[k];
            bool hot = pr.Contains(mouse) && !dragHoriz;

            bool isFirstCol = col == 0;
            bool isLastCol = col == colsCount - 1 || (k + rowsCount >= r.MoodItems.Count);
            bool isTop = row == 0;
            bool isBot = row == rowsCount - 1 || k == r.MoodItems.Count - 1;
            float tl = (isFirstCol && isTop) ? outerRad : innerRad;
            float bl = (isFirstCol && isBot) ? outerRad : innerRad;
            float tr = (isLastCol && isTop) ? outerRad : innerRad;
            float br = (isLastCol && isBot) ? outerRad : innerRad;

            Color fill = hot ? Theme.Hover(Theme.SecondaryContainer, Theme.OnSecondaryContainer, 0.12f) : Theme.SecondaryContainer;
            Gfx.FillRoundCornersF(g, new RectangleF(pr.X, pr.Y, pr.Width, pr.Height), tl, tr, br, bl, fill);

            Txt.Draw(g, item.Title, Theme.BodyBold, Theme.OnSecondaryContainer, new RectangleF(pr.X + Dimensions.Dp(13), pr.Y, pr.Width - Dimensions.Dp(22), pr.Height), 0);
        }
        g.Restore(clipState);
    }

    void DrawAutoPlaylistArtwork(Graphics g, Rectangle rect, float radius, AutoPlaylistCard apc)
    {
        if (apc == null) return;
        AutoPlaylistArt.Draw(g, rect, radius, apc.ArtStyle, apc.Icon, apc.ImgKey, apc.CollageImgKeys);
    }

    // 1:1 port of LibraryMixScreen.kt Auto-Playlist grid & list items
    void DrawAutoPlaylistRow(Graphics g, Row r, int i, int y)
    {
        if (r.AutoPlaylists == null || r.AutoPlaylists.Count == 0) return;
        int count = r.AutoPlaylists.Count;
        Point mouse = frameMouse;
        int startX = Dimensions.GridScreenPadding;
        int bw = BarW();

        if (r.AutoPlaylistListMode || ArtLoader.DisableImages)
        {
            int rowPitch = SongRowComponent.RowHeight;
            int marginX = SongRowComponent.RowMarginX(false);
            int artSz = Dimensions.Dp(46);
            int artPad = SongRowComponent.ArtPaddingX(false);
            for (int k = 0; k < count; k++)
            {
                AutoPlaylistCard apc = r.AutoPlaylists[k];
                int cy = y + Dimensions.Dp(4) + k * rowPitch;
                RectangleF rowRf = SongRowComponent.ComputeRowBounds(marginX, cy, Width, bw, rowPitch);
                apc.Bounds = Rectangle.Round(rowRf);
                apc.MoreBounds = SongRowComponent.ComputeMoreRect(rowRf, false);

                bool hotMore = apc.MoreBounds.Contains(mouse);
                bool hotRow = apc.Bounds.Contains(mouse);
                SongRowComponent.DrawRowBackground(g, rowRf, false, false, hotRow ? 1f : 0f);

                int tx;
                if (ArtLoader.DisableImages)
                {
                    tx = (int)Math.Round(rowRf.X) + Dimensions.Dp(14);
                }
                else
                {
                    Rectangle artRect = new Rectangle((int)Math.Round(rowRf.X) + artPad, (int)Math.Round(rowRf.Y + (rowRf.Height - artSz) * 0.5f), artSz, artSz);
                    DrawAutoPlaylistArtwork(g, artRect, Dimensions.DpF(10f), apc);
                    tx = artRect.Right + Dimensions.Dp(12);
                }
                RectangleF titleRf, subRf;
                SongRowComponent.ComputeTextLayout(rowRf, tx, apc.MoreBounds.Left - Dimensions.Dp(6), out titleRf, out subRf);
                Txt.Draw(g, apc.Title, Theme.BodyBold, Theme.Text, titleRf, 0);
                if (!string.IsNullOrEmpty(apc.Subtitle))
                    Txt.Draw(g, apc.Subtitle, Theme.Small, Theme.Muted, subRf, 0);

                SongRowComponent.DrawMoreButton(g, apc.MoreBounds, false, hotMore, Theme.Text, Theme.Muted);
            }
            return;
        }

        int availW, cols, gap, cardW, gridPitch;
        GetAutoPlaylistMetrics(out availW, out cols, out gap, out cardW, out gridPitch);

        for (int k = 0; k < count; k++)
        {
            int col = k % cols;
            int row = k / cols;
            AutoPlaylistCard apc = r.AutoPlaylists[k];
            int cx = startX + col * (cardW + gap);
            int cy = y + 6 + row * gridPitch;
            Rectangle sqRect = new Rectangle(cx, cy, cardW, cardW);
            apc.Bounds = new Rectangle(cx, cy, cardW, cardW + Dimensions.Dp(38));
            apc.MoreBounds = Rectangle.Empty;
            bool hot = apc.Bounds.Contains(mouse);

            DrawAutoPlaylistArtwork(g, sqRect, Dimensions.DpF(12f), apc);
            if (hot)
                M3Carousel.DrawStateLayer(g, sqRect, Dimensions.Dp(12), true, false);

            Txt.Draw(g, apc.Title, Theme.BodyBold, Theme.Text, new RectangleF(cx + 2, sqRect.Bottom + Dimensions.Dp(5), cardW - 4, Dimensions.Dp(18)), 0);
            if (!string.IsNullOrEmpty(apc.Subtitle))
                Txt.Draw(g, apc.Subtitle, Theme.Small, Theme.Muted, new RectangleF(cx + 2, sqRect.Bottom + Dimensions.Dp(22), cardW - 4, Dimensions.Dp(16)), 0);
        }
    }

    // 1:1 port of HomeListShelf (HomeComponents.kt:233-286)
    void DrawQuickPicksGrid(Graphics g, Row r, int i, int y)
    {
        if (r.QuickPickTracks == null || r.QuickPickTracks.Count == 0) return;
        int bw = BarW();
        int clipW = Math.Max(0, Width - bw);
        int availW = Math.Max(Dimensions.Dp(240), clipW);
        bool compactCell = true;
        int artPad = SongRowComponent.ArtPaddingX(compactCell);
        int startX = Math.Max(Dimensions.Dp(4), Dimensions.GridScreenPadding - artPad);
        int gap = Dimensions.Dp(8);

        int count = r.QuickPickTracks.Count;
        int totalCols = Math.Max(1, (count + 3) / 4);
        int colW;
        if (totalCols == 1)
            colW = Math.Max(Dimensions.Dp(220), availW - startX * 2);
        else if (availW < Dimensions.Dp(540))
            colW = Math.Max(Dimensions.Dp(220), availW - startX - Dimensions.Dp(62));
        else
            colW = Dimensions.Dp(320);

        int stride = colW + gap;
        int maxScroll = Math.Max(0, (startX + totalCols * colW + (totalCols - 1) * gap) - (availW - startX));
        int pageCount;
        if (maxScroll == 0)
            pageCount = 1;
        else if (availW < Dimensions.Dp(540))
            pageCount = totalCols;
        else
            pageCount = Math.Max(2, (int)Math.Ceiling((double)maxScroll / stride) + 1);

        int effStep = pageCount > 1 ? Math.Max(1, (int)Math.Ceiling((double)maxScroll / (pageCount - 1))) : stride;
        r.PageStride = effStep;
        r.PageCount = pageCount;
        r.MaxScrollX = maxScroll;
        r.PageIndex = Math.Max(0, Math.Min(pageCount - 1, r.PageIndex));
        int scrollPx = (maxScroll > 0 && pageCount > 1)
            ? (int)Math.Round(Math.Max(0f, Math.Min(pageCount - 1f, r.AnimPagePos)) * maxScroll / (pageCount - 1))
            : 0;

        int rowH = SongRowComponent.RowHeight;
        int artSz = SongRowComponent.ArtSize;
        int artRad = SongRowComponent.ArtCornerRadius;
        bool partialClip = !paintingUnderlay && !activePaintClip.IsEmpty && activePaintClip.Width < Width - 8;
        bool rebuildBounds = !partialClip || r.QuickPickBounds == null || r.QuickPickBounds.Length != count || r.QuickPickMoreBounds == null || r.QuickPickMoreBounds.Length != count;
        if (rebuildBounds)
        {
            r.QuickPickBounds = new Rectangle[count];
            r.QuickPickMoreBounds = new Rectangle[count];
        }
        Point mouse = frameMouse;

        Rectangle vpRect = new Rectangle(0, y + 2, clipW, 4 * rowH + 4);
        GraphicsState clipState = g.Save();
        g.SetClip(vpRect, CombineMode.Intersect);

        for (int k = 0; k < count; k++)
        {
            int col = k / 4;
            int row = k % 4;
            int cx = startX + col * stride - scrollPx;
            int cy = y + 2 + row * rowH;
            Rectangle cellRect = new Rectangle(cx, cy, colW, rowH - 3);
            if (partialClip && !cellRect.IntersectsWith(activePaintClip)) continue;

            Rectangle hitCell = Rectangle.Intersect(cellRect, vpRect);
            bool visible = !hitCell.IsEmpty && hitCell.Width >= 8;
            if (rebuildBounds) r.QuickPickBounds[k] = visible ? hitCell : Rectangle.Empty;

            RectangleF cellRf = new RectangleF(cellRect.X, cellRect.Y, cellRect.Width, cellRect.Height);
            Rectangle moreR = SongRowComponent.ComputeMoreRect(cellRf, compactCell);
            if (rebuildBounds)
            {
                Rectangle hitMore = Rectangle.Intersect(moreR, vpRect);
                r.QuickPickMoreBounds[k] = (visible && !hitMore.IsEmpty && hitMore.Width >= 8) ? hitMore : Rectangle.Empty;
            }

            if (cellRect.Right < 0 || cellRect.Left > clipW) continue;
            if (paintingUnderlay && !g.IsVisible(cellRect)) continue;

            Track qt = r.QuickPickTracks[k];
            bool isCur = Current != null && qt.Src == Current.Src;
            bool hotCell = visible && hitCell.Contains(mouse) && !dragHoriz;
            bool hotMore = !r.QuickPickMoreBounds[k].IsEmpty && r.QuickPickMoreBounds[k].Contains(mouse) && !dragHoriz;

            SongRowComponent.DrawRowBackground(g, cellRf, isCur, false, hotCell ? 1f : 0f);

            int tx;
            if (ArtLoader.DisableImages)
            {
                tx = cellRect.X + Dimensions.Dp(14);
            }
            else
            {
                Rectangle artRect = new Rectangle(cellRect.X + artPad, cellRect.Y + (cellRect.Height - artSz) / 2, artSz, artSz);
                Bitmap bmp = ArtLoader.GetThumb(qt.Src);
                SongRowComponent.DrawThumbnail(g, cellRf, artRect, bmp, qt.Title + qt.Artist,
                    isCur, playing, ArtCookieAngle, true, true, artRad, false, null,
                    delegate(Rectangle er) { DrawEqColor(g, er, Color.White); });
                if (partialClip && !rebuildBounds && activePaintClip.Right <= artRect.Right + Dimensions.Dp(4))
                    continue;
                tx = artRect.Right + SongRowComponent.ArtToTextGap;
            }
            Color titleCol = isCur ? Theme.OnPrimaryContainer : Theme.Text;
            Color subCol = isCur ? SongRowComponent.ActiveSubtitleColor(Theme.OnPrimaryContainer) : Theme.Muted;
            RectangleF titleRf, subRf;
            SongRowComponent.ComputeTextLayout(cellRf, tx, moreR.Left - Dimensions.Dp(6), out titleRf, out subRf);
            Txt.DrawExact(g, qt.Title, isCur ? Theme.BodyBold : Theme.BodyMed, titleCol, titleRf, 0);

            string sub = qt.ArtistShown;
            if (qt.Dur > 0) sub += " \u2022 " + Util.Fmt(qt.Dur);
            int badgeX = tx;
            if (!ArtLoader.DisableImages)
            {
                float badgeSz = SongRowComponent.BadgeIconSize;
                float badgeY = subRf.Y + (subRf.Height - badgeSz) * 0.5f;
                if (IsLiked != null && IsLiked(qt))
                {
                    Ico.Draw(g, IK.HeartFill, new RectangleF(badgeX, badgeY, badgeSz, badgeSz), Theme.Accent);
                    badgeX += SongRowComponent.BadgeStep;
                }
                if (DownloadState != null && DownloadState(qt) == 2)
                {
                    Ico.Draw(g, IK.DownloadDone, new RectangleF(badgeX, badgeY, badgeSz, badgeSz), subCol);
                    badgeX += SongRowComponent.BadgeStep;
                }
            }
            Txt.DrawExact(g, sub, Theme.Small, subCol,
                new RectangleF(badgeX, subRf.Y, Math.Max(20f, moreR.Left - badgeX - Dimensions.Dp(4)), subRf.Height), 0);

            SongRowComponent.DrawMoreButton(g, moreR, isCur, hotMore, Theme.OnPrimaryContainer, subCol);
        }

        g.Restore(clipState);
    }
}
