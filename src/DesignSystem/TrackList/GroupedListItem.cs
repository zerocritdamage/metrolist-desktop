using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

// 1:1 port of ui/components/GroupedListItem.kt & SongListItem
partial class TrackList
{
    internal bool RowUsesGpuCookieOverlay(Row r, int i)
    {
        return !ArtLoader.DisableImages && r != null && r.T != null && Current != null && !QueueMode && Theme.UiEnhancements &&
               string.Equals(r.T.Src, Current.Src, StringComparison.OrdinalIgnoreCase);
    }

    internal RectangleF ComputeRowCookieRect(Row r, int i, int y)
    {
        int bw = BarW();
        int th = CurrentTrackH;
        int rowMarginX = GetRowMarginX(i);
        RectangleF rowRf = SongRowComponent.ComputeRowBounds(rowMarginX, y, Width, bw, th);
        int leadShift = (SelectionMode && !QueueMode)
            ? Dimensions.Dp(26)
            : ((ReorderMode && !QueueMode) ? Dimensions.Dp(28) : 0);
        if (r != null && r.AlbumTrackNo > 0 && !QueueMode)
        {
            int slotX = rowMarginX + Dimensions.Dp(10) + leadShift;
            int slotW = Dimensions.Dp(36);
            Rectangle slotFallback = new Rectangle(slotX, y + (th - slotW) / 2, slotW, slotW);
            return SongRowComponent.ComputeCookieRect(rowRf, slotFallback, leadShift == 0);
        }
        int artSize = GetRowArtSize();
        int artX = GetRowArtX(i);
        Rectangle art = new Rectangle(artX, y + (th - artSize) / 2, artSize, artSize);
        return SongRowComponent.ComputeCookieRect(rowRf, art, leadShift == 0);
    }

    void DrawRowRipples(Graphics g, int rowIdx, int rowY, RectangleF rowRf, float topRad, float botRad)
    {
        for (int k = 0; k < ripples.Count; k++)
        {
            Ripple rp = ripples[k];
            if (rp.Idx != rowIdx) continue;
            GraphicsState st = g.Save();
            try
            {
                using (GraphicsPath p = Math.Abs(topRad - botRad) < 0.1f ? Gfx.RoundF(rowRf, topRad) : Gfx.AsymRoundVertF(rowRf, topRad, botRad))
                    g.SetClip(p, CombineMode.Intersect);
                float rad = 30f + rp.T * rowRf.Width * 0.55f;
                using (SolidBrush rb = new SolidBrush(Color.FromArgb(Math.Max(0, (int)(52 * (1f - rp.T))), Theme.Text)))
                    g.FillEllipse(rb, rp.X - rad, rowY + rp.Y - rad, rad * 2f, rad * 2f);
            }
            finally
            {
                g.Restore(st);
            }
        }
    }

    void DrawSongRow(Graphics g, Row r, int i, int y)
    {
        Track t = r.T;
        if (t == null) return;
        int bw = BarW();
        bool isCur = Current != null && t.Src == Current.Src;
        bool isAlbumGrouped = r.AlbumTrackNo > 0 && !QueueMode;
        int grpStyle = QueueMode ? 0 : (isAlbumGrouped ? 1 : r.CardGroupStyle);
        bool prevSong = IsGroupedCardNeighbor(i - 1, grpStyle, isAlbumGrouped);
        bool nextSong = IsGroupedCardNeighbor(i + 1, grpStyle, isAlbumGrouped);
        bool isRowSelected = SelectionMode && !QueueMode && SelectedSrcs.Contains(t.Src);
        float haRow = i < rowHover.Length ? rowHover[i] : 0f;
        int th = CurrentTrackH;
        int rowMarginX = GetRowMarginX(i);
        RectangleF rowRf = SongRowComponent.ComputeRowBounds(rowMarginX, y, Width, bw, th);
        Rectangle rowRect = Rectangle.Round(rowRf);

        bool rowSwiped = i == swipeRowIdx && Math.Abs(swipeRowOffset) > 0.5f;
        GraphicsState swipeSt = null;
        if (rowSwiped)
        {
            bool swipeRight = swipeRowOffset > 0f;
            float pillPad = Dimensions.DpF(4f);
            float pillW = Math.Max(Dimensions.DpF(40f), Math.Abs(swipeRowOffset) - pillPad);
            RectangleF actionRf = swipeRight
                ? new RectangleF(rowRf.X, rowRf.Y + Dimensions.DpF(2f), pillW, rowRf.Height - Dimensions.DpF(4f))
                : new RectangleF(rowRf.Right - pillW, rowRf.Y + Dimensions.DpF(2f), pillW, rowRf.Height - Dimensions.DpF(4f));
            bool swLiked = IsLiked != null && IsLiked(t);
            Color actBg = swipeRight ? Theme.PrimaryContainer : (swLiked ? Theme.ErrorContainer : Theme.TertiaryContainer);
            Color actFg = swipeRight ? Theme.OnPrimaryContainer : (swLiked ? Theme.OnErrorContainer : Theme.OnTertiaryContainer);
            using (SolidBrush ab = new SolidBrush(actBg))
                Gfx.FillRoundF(g, actionRf, actionRf.Height * 0.5f, ab);
            float icoS = Dimensions.DpF(20f);
            float icx = actionRf.X + actionRf.Width * 0.5f;
            float icy = actionRf.Y + actionRf.Height * 0.5f;
            Ico.Draw(g, swipeRight ? IK.Queue : (swLiked ? IK.HeartFill : IK.Heart),
                new RectangleF(icx - icoS * 0.5f, icy - icoS * 0.5f, icoS, icoS), actFg, !swipeRight && swLiked);
            swipeSt = g.Save();
            g.TranslateTransform(swipeRowOffset, 0f);
        }
        try
        {
        float rowTopRad, rowBotRad;
        SongRowComponent.DrawCardOrRowBackground(g, rowRf, grpStyle, prevSong, nextSong, isCur, isRowSelected, haRow, out rowTopRad, out rowBotRad);
        DrawRowRipples(g, i, y, rowRf, rowTopRad, rowBotRad);

        int leadShift = (SelectionMode && !QueueMode)
            ? Dimensions.Dp(26)
            : ((ReorderMode && !QueueMode) ? Dimensions.Dp(28) : 0);
        if (SelectionMode && !QueueMode)
        {
            float chkS = Dimensions.DpF(18f);
            Ico.Draw(g, isRowSelected ? IK.CheckBoxOn : IK.CheckBoxOff,
                new RectangleF(rowRect.X + Dimensions.Dp(8), y + (th - chkS) / 2f, chkS, chkS),
                isRowSelected ? Theme.Accent : Theme.Muted);
        }
        else if (ReorderMode && !QueueMode)
        {
            Color dotCol = isCur ? Theme.OnPrimaryContainer : Theme.Muted;
            float dotD = Dimensions.DpF(2.5f);
            float colGap = Dimensions.DpF(5.2f);
            float rowGap = Dimensions.DpF(5.2f);
            float cx = rowRect.X + Dimensions.DpF(17f);
            float cy = y + th * 0.5f;
            using (SolidBrush db = new SolidBrush(dotCol))
            {
                for (int c = 0; c < 2; c++)
                {
                    float dx = cx + (c == 0 ? -colGap * 0.5f : colGap * 0.5f) - dotD * 0.5f;
                    for (int rr = -1; rr <= 1; rr++)
                    {
                        float dy = cy + rr * rowGap - dotD * 0.5f;
                        g.FillEllipse(db, dx, dy, dotD, dotD);
                    }
                }
            }
        }

        int artSize = GetRowArtSize();
        int artX = GetRowArtX(i);
        Rectangle art = new Rectangle(artX, y + (th - artSize) / 2, artSize, artSize);
        int tx = GetRowTextX(i);
        if (isAlbumGrouped)
        {
            int slotX = rowMarginX + Dimensions.Dp(10) + leadShift;
            int slotW = Dimensions.Dp(36);
            int numH = Dimensions.Dp(22);
            Rectangle numRect = new Rectangle(slotX, y + (th - numH) / 2, slotW, numH);
            if (isCur)
            {
                if (ArtLoader.DisableImages)
                {
                    Txt.Draw(g, r.AlbumTrackNo.ToString(), Theme.BodyBold, Theme.OnPrimaryContainer, numRect, 1);
                }
                else if (!gpuSkipCookieDraw || !RowUsesGpuCookieOverlay(r, i))
                {
                    Bitmap curBmp = ArtLoader.GetThumb(t.Src);
                    if (curBmp != null || Theme.UiEnhancements)
                    {
                        Rectangle slotFallback = new Rectangle(slotX, y + (th - slotW) / 2, slotW, slotW);
                        RectangleF cookieBox = SongRowComponent.ComputeCookieRect(rowRf, slotFallback, leadShift == 0);
                        SongRowComponent.DrawThumbnail(g, rowRf, Rectangle.Round(cookieBox), curBmp, t.Title + t.Artist,
                            true, playing, ArtCookieAngle, leadShift == 0, Theme.UiEnhancements, SongRowComponent.ArtCornerRadius, loadingCur,
                            delegate(RectangleF sr) { M3ProgressIndicators.DrawCircularIndeterminate(g, sr, sw.ElapsedMilliseconds / 1000.0, Theme.OnPrimaryContainer, Color.FromArgb(70, Theme.OnPrimaryContainer), 2.0f); },
                            delegate(Rectangle er) { DrawEqColor(g, er, Theme.OnPrimaryContainer); });
                    }
                    else
                    {
                        float icoS = Dimensions.DpF(18f);
                        int eqS = Dimensions.Dp(22);
                        if (loadingCur) M3ProgressIndicators.DrawCircularIndeterminate(g, new RectangleF(slotX + (slotW - icoS) * 0.5f, y + (th - icoS) * 0.5f, icoS, icoS), sw.ElapsedMilliseconds / 1000.0, Theme.OnPrimaryContainer, Color.FromArgb(70, Theme.OnPrimaryContainer), 2f);
                        else if (playing) DrawEqColor(g, new Rectangle(slotX + (slotW - eqS) / 2, y + (th - eqS) / 2, eqS, eqS), Theme.OnPrimaryContainer);
                        else Ico.Draw(g, IK.Play, new RectangleF(slotX + (slotW - icoS) * 0.5f, y + (th - icoS) * 0.5f, icoS, icoS), Theme.OnPrimaryContainer);
                    }
                }
            }
            else
            {
                Txt.Draw(g, r.AlbumTrackNo.ToString(), Theme.Body, Theme.Muted, numRect, 1);
            }
        }
        else if (ArtLoader.DisableImages)
        {
        }
        else
        {
            Bitmap bmp = ArtLoader.GetThumb(t.Src);
            int artRad = SongRowComponent.ArtCornerRadius;
            if (!isCur && bmp == null && ArtLoader.IsLoading(t.Src))
            {
                sawShimmer = true;
                double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                Shimmer(g, art, artRad, ph, i);
            }
            else if (!gpuSkipCookieDraw || !RowUsesGpuCookieOverlay(r, i))
            {
                SongRowComponent.DrawThumbnail(g, rowRf, art, bmp, t.Title + t.Artist,
                    isCur, playing, ArtCookieAngle, leadShift == 0, !QueueMode, artRad, loadingCur,
                    delegate(RectangleF sr) { M3ProgressIndicators.DrawCircularIndeterminate(g, sr, sw.ElapsedMilliseconds / 1000.0, Theme.OnPrimaryContainer, Color.FromArgb(70, Theme.OnPrimaryContainer), 2.0f); },
                    delegate(Rectangle er) { DrawEqColor(g, er, Color.White); });
            }
        }
        if (!paintingUnderlay && !activePaintClip.IsEmpty && activePaintClip.Right <= tx - 2)
            return;
        bool showTrailingHeart = ShowInlineArtistHeart();
        int rightIconsX = showTrailingHeart ? HeartX() - Dimensions.Dp(8) : GetRowMoreX(i) - Dimensions.Dp(6);

        RectangleF titleRf, subRf;
        SongRowComponent.ComputeTextLayout(rowRf, tx, rightIconsX, out titleRf, out subRf);
        Color titleCol = (isCur || isRowSelected) ? Theme.OnPrimaryContainer : Theme.Text;
        Color subCol = (isCur || isRowSelected) ? SongRowComponent.ActiveSubtitleColor(Theme.OnPrimaryContainer) : Theme.Muted;
        Txt.DrawExact(g, t.Title, isCur ? Theme.BodyBold : Theme.BodyMed, titleCol, titleRf, 0);

        bool liked = IsLiked != null && IsLiked(t);
        int ds = DownloadState != null ? DownloadState(t) : -1;
        float epProg = r.EpisodeProgress >= 0f ? r.EpisodeProgress : EpisodeProgressService.GetFraction(t.Src, t.Dur);
        int subX = tx;
        float badgeSz = SongRowComponent.BadgeIconSize;
        int badgeStep = SongRowComponent.BadgeStep;
        float badgeY = subRf.Y + (subRf.Height - badgeSz) * 0.5f;
        if (!ArtLoader.DisableImages)
        {
            if (liked && !showTrailingHeart)
            {
                Ico.Draw(g, IK.HeartFill, new RectangleF(subX, badgeY, badgeSz, badgeSz), Theme.Accent);
                subX += badgeStep;
            }
            if (ds == 2)
            {
                Ico.Draw(g, IK.DownloadDone, new RectangleF(subX, badgeY, badgeSz, badgeSz), subCol);
                subX += badgeStep;
            }
            else if (ds == 1)
            {
                float dlProg = DownloadProgress != null ? DownloadProgress(t) : -1f;
                RectangleF prf = new RectangleF(subX, badgeY, badgeSz, badgeSz);
                if (dlProg >= 0f)
                    M3ProgressIndicators.DrawCircular(g, prf, dlProg, Theme.Accent, Color.FromArgb(55, Theme.Accent), 1.6f, false);
                else
                    M3ProgressIndicators.DrawCircularIndeterminate(g, prf, sw.ElapsedMilliseconds / 1000.0, Theme.Accent, Color.FromArgb(55, Theme.Accent), 1.6f);
                subX += badgeStep;
            }
            if (epProg >= 1f)
            {
                Ico.Draw(g, IK.Check, new RectangleF(subX, badgeY, badgeSz, badgeSz), Theme.Accent);
                subX += badgeStep;
            }
        }

        string tailLine = "";
        if (!QueueMode && !isAlbumGrouped && !string.IsNullOrEmpty(t.Album))
            tailLine += " \u2022 " + t.Album;
        if (t.Dur > 0)
            tailLine += " \u2022 " + Util.Fmt(t.Dur);
        if (epProg >= 1f)
            tailLine += " \u2022 Played";
        if (!string.IsNullOrEmpty(r.RowSubTail))
            tailLine += " \u2022 " + r.RowSubTail;

        float dummyEnd;
        List<ArtistHit> rowArtists = ArtistHitsForRowAt(i, y, out dummyEnd);
        int rowHotArtIdx = (i == hover && hoverArtist) ? hoverArtistSubIdx : -1;
        if (rowArtists.Count > 0)
        {
            float afterArtistsX = Txt.DrawArtists(g, rowArtists, Theme.Small, subCol, isCur ? Theme.OnPrimaryContainer : Theme.Text, rowHotArtIdx, true);
            if (!string.IsNullOrEmpty(tailLine) && rightIconsX - afterArtistsX > 16f)
                Txt.DrawExact(g, tailLine, Theme.Small, subCol,
                         new RectangleF(afterArtistsX, subRf.Y, Math.Max(10, rightIconsX - afterArtistsX), subRf.Height), 0);
        }
        else
        {
            string fallbackLine = t.ArtistShown + tailLine;
            Txt.DrawExact(g, fallbackLine, Theme.Small, subCol,
                     new RectangleF(subX, subRf.Y, Math.Max(40, rightIconsX - subX), subRf.Height), 0);
        }

        if (epProg > 0f && epProg < 1f && !QueueMode)
        {
            float barW = Math.Max(40f, rightIconsX - tx);
            float barH = Dimensions.DpF(3f);
            float barY = y + th - barH - Dimensions.DpF(4f);
            RectangleF trackRf = new RectangleF(tx, barY, barW, barH);
            M3ProgressIndicators.DrawLinear(g, trackRf, epProg, 0.0, Theme.Accent, Theme.SurfaceContainerHighest, barH, false);
        }

        Point rowMouse = frameMouse;
        if (showTrailingHeart)
        {
            Rectangle hr = HeartRectAt(i, y);
            bool hotHeart = hr.Contains(rowMouse);
            if (hotHeart)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(36, Theme.Text)))
                    g.FillEllipse(hb, hr);
            }
            float sc = i == popIdx ? 1f + 0.4f * (float)Math.Sin(Math.PI * popT) : 1f;
            float hs = Dimensions.DpF(19f) * sc, cx = hr.X + hr.Width * 0.5f, cy = hr.Y + hr.Height * 0.5f;
            Color baseIconCol = isCur ? Theme.OnPrimaryContainer : Theme.Muted;
            Color hc = liked ? Theme.Accent : (hotHeart ? Theme.Text : baseIconCol);
            Ico.Draw(g, liked ? IK.HeartFill : IK.Heart, new RectangleF(cx - hs / 2, cy - hs / 2, hs, hs), hc, liked);
        }

        Rectangle mr = MoreRectAt(i, y);
        bool hotMoreBtn = mr.Contains(rowMouse);
        SongRowComponent.DrawMoreButton(g, mr, isCur, hotMoreBtn, Theme.OnPrimaryContainer, Theme.Muted);
        }
        finally
        {
            if (swipeSt != null) g.Restore(swipeSt);
        }
    }
}
