using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

// 1:1 port of ui/components/YTItemCards.kt (SongListItem, YTListItem), SearchScreen.kt & GroupedListItem.kt
partial class TrackList
{
    void DrawSearchSuggestionRow(Graphics g, Row r, int i, int y)
    {
        int bw = BarW();
        int rowH = r.SuggestionGrouped ? Dimensions.Dp(54) : Dimensions.Dp(50);
        float ha = i < rowHover.Length ? rowHover[i] : 0f;
        int marginX = SongRowComponent.RowMarginX(r.SuggestionGrouped);
        Point mouse = frameMouse;

        int btnSz = Dimensions.Dp(32);
        float actIco = Dimensions.DpF(16f);
        int rightX;
        int txtX;

        if (r.SuggestionGrouped)
        {
            bool prevSug = i > 0 && Rows[i - 1].IsSearchSuggestion && Rows[i - 1].SuggestionGrouped;
            bool nextSug = i + 1 < Rows.Count && Rows[i + 1].IsSearchSuggestion && Rows[i + 1].SuggestionGrouped;
            RectangleF rowRf = new RectangleF(marginX, y + 1.5f, Math.Max(40f, Width - marginX * 2 - bw), rowH - 3f);
            Color rowFill = ha > 0.01f ? Util.Lerp(Theme.SurfaceContainer, Theme.SurfaceContainerHighest, ha) : Theme.SurfaceContainer;
            M3Cards.DrawSegmentedItem(g, rowRf, !prevSug, !nextSug, Dimensions.DpF(16f), Dimensions.DpF(4f), rowFill, 0f);

            int badgeSz = Dimensions.Dp(34);
            Rectangle badgeR = new Rectangle((int)rowRf.X + Dimensions.Dp(10), y + (rowH - badgeSz) / 2, badgeSz, badgeSz);
            using (SolidBrush bb = new SolidBrush(Theme.SurfaceContainerHighest))
                g.FillEllipse(bb, badgeR);
            float bIco = Dimensions.DpF(16f);
            Ico.Draw(g, r.IsHistorySuggestion ? IK.History : IK.Search,
                new RectangleF(badgeR.X + (badgeSz - bIco) * 0.5f, badgeR.Y + (badgeSz - bIco) * 0.5f, bIco, bIco), Theme.Muted);

            rightX = (int)rowRf.Right - Dimensions.Dp(10);
            txtX = badgeR.Right + Dimensions.Dp(12);
        }
        else
        {
            int padX = Dimensions.GridScreenPadding;
            if (ha > 0.01f)
            {
                RectangleF hoverRf = new RectangleF(marginX, y + Dimensions.DpF(2f), Math.Max(40f, Width - marginX * 2 - bw), rowH - Dimensions.DpF(4f));
                using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)(24 * ha), Theme.Text)))
                    Gfx.FillRoundF(g, hoverRf, Dimensions.DpF(12f), hb);
            }
            float hIco = Dimensions.DpF(20f);
            Ico.Draw(g, IK.History, new RectangleF(padX + Dimensions.DpF(8f), y + (rowH - hIco) * 0.5f, hIco, hIco), Theme.Muted);
            rightX = Width - bw - padX - Dimensions.Dp(4);
            txtX = padX + Dimensions.Dp(44);
        }

        r.SuggestionFillBounds = new Rectangle(rightX - btnSz, y + (rowH - btnSz) / 2, btnSz, btnSz);
        bool hotFill = r.SuggestionFillBounds.Contains(mouse);
        if (hotFill)
        {
            using (SolidBrush fb = new SolidBrush(Color.FromArgb(36, Theme.Text)))
                g.FillEllipse(fb, r.SuggestionFillBounds);
        }
        Ico.Draw(g, IK.ArrowTopLeft, new RectangleF(r.SuggestionFillBounds.X + (btnSz - actIco) * 0.5f, r.SuggestionFillBounds.Y + (btnSz - actIco) * 0.5f, actIco, actIco), hotFill ? Theme.Text : Theme.Muted);

        Txt.Draw(g, r.SuggestionText, Theme.BodyBold, Theme.Text, new RectangleF(txtX, y + (rowH - Dimensions.Dp(22)) / 2f, Math.Max(40, r.SuggestionFillBounds.Left - txtX - 8), Dimensions.Dp(22)), 0);
    }

    // 1:1 port of YTListItem (YTItemCards.kt:752-960)
    void DrawYTItemRow(Graphics g, Row r, int i, int y)
    {
        if (r.YTItem == null) return;
        SearchYTItem yt = r.YTItem;
        int bw = BarW();
        float ha = i < rowHover.Length ? rowHover[i] : 0f;
        int marginX = SongRowComponent.RowMarginX(r.CardGroupStyle > 0);
        RectangleF rowRf = SongRowComponent.ComputeRowBounds(marginX, y, Width, bw, TrackH);
        ShelfCard scTag = r.Tag as ShelfCard;
        Track curTrack = (yt.Kind == 0 && scTag != null && !scTag.IsCircle && !scTag.IsAlbum && scTag.Tracks != null && scTag.Tracks.Count == 1) ? scTag.Tracks[0] : null;
        bool isCur = curTrack != null && Current != null && string.Equals(curTrack.Src, Current.Src, StringComparison.OrdinalIgnoreCase);
        bool prevItem = r.CardGroupStyle > 0 && IsGroupedCardNeighbor(i - 1, r.CardGroupStyle, false);
        bool nextItem = r.CardGroupStyle > 0 && IsGroupedCardNeighbor(i + 1, r.CardGroupStyle, false);
        float rowTopRad, rowBotRad;
        SongRowComponent.DrawCardOrRowBackground(g, rowRf, r.CardGroupStyle, prevItem, nextItem, isCur, false, ha, out rowTopRad, out rowBotRad);
        DrawRowRipples(g, i, y, rowRf, rowTopRad, rowBotRad);

        int tx;
        if (ArtLoader.DisableImages)
        {
            tx = (int)Math.Round(rowRf.X) + Dimensions.Dp(14);
        }
        else
        {
            int artSize = SongRowComponent.ArtSize;
            int artPad = SongRowComponent.ArtPaddingX(false);
            int artRad = SongRowComponent.ArtCornerRadius;
            Rectangle art = new Rectangle((int)Math.Round(rowRf.X) + artPad, (int)Math.Round(rowRf.Y + (rowRf.Height - artSize) * 0.5f), artSize, artSize);
            RectangleF artRf = new RectangleF(art.X, art.Y, art.Width, art.Height);
            bool isArtist = yt.Kind == 3;
            bool usePoly = isArtist && Theme.UiEnhancements;
            string imgKey = !string.IsNullOrEmpty(yt.ThumbUrl)
                ? ((yt.ThumbUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || yt.ThumbUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    ? ("url:" + yt.ThumbUrl)
                    : yt.ThumbUrl)
                : null;
            Bitmap bmp = imgKey != null ? ArtLoader.GetThumb(imgKey) : null;
            if (isCur && curTrack != null)
            {
                SongRowComponent.DrawThumbnail(g, rowRf, art, bmp, curTrack.Title + curTrack.Artist,
                    true, playing, ArtCookieAngle, true, !QueueMode, artRad, loadingCur,
                    delegate(RectangleF sr) { M3ProgressIndicators.DrawCircularIndeterminate(g, sr, sw.ElapsedMilliseconds / 1000.0, Theme.OnPrimaryContainer, Color.FromArgb(70, Theme.OnPrimaryContainer), 2.0f); },
                    delegate(Rectangle er) { DrawEqColor(g, er, Color.White); });
            }
            else if (bmp != null)
            {
                if (usePoly)
                    Gfx.DrawCachedArtistPolygon(g, bmp, artRf, yt.Title);
                else
                    Gfx.DrawRoundImage(g, bmp, art, isArtist ? Theme.RPill : artRad);
            }
            else if (imgKey != null && ArtLoader.IsLoading(imgKey))
            {
                sawShimmer = true;
                double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                Shimmer(g, art, isArtist ? Theme.RPill : artRad, ph, i);
            }
            else
            {
                float phIco = Dimensions.DpF(22f);
                if (usePoly)
                {
                    using (GraphicsPath poly = Gfx.BuildArtistPolygon(artRf, yt.Title))
                    using (SolidBrush sb = new SolidBrush(Theme.SecondaryContainer))
                        g.FillPath(sb, poly);
                    Ico.Draw(g, IK.Person, new RectangleF(art.X + (artSize - phIco) * 0.5f, art.Y + (artSize - phIco) * 0.5f, phIco, phIco), Theme.OnSecondaryContainer);
                }
                else
                {
                    using (GraphicsPath gp = Gfx.Round(art, isArtist ? Theme.RPill : artRad))
                    using (SolidBrush sb = new SolidBrush(Theme.SurfaceHigh))
                        g.FillPath(sb, gp);
                    Ico.Draw(g, isArtist ? IK.Person : IK.Disc, new RectangleF(art.X + (artSize - phIco) * 0.5f, art.Y + (artSize - phIco) * 0.5f, phIco, phIco), Theme.Muted);
                }
            }
            tx = art.Right + SongRowComponent.ArtToTextGap;
        }

        Rectangle moreR = SongRowComponent.ComputeMoreRect(rowRf, false);
        Point mouse = frameMouse;
        bool hotMore = moreR.Contains(mouse);
        RectangleF titleRf, subRf;
        SongRowComponent.ComputeTextLayout(rowRf, tx, moreR.Left - Dimensions.Dp(6), out titleRf, out subRf);
        Color titleCol = isCur ? Theme.OnPrimaryContainer : Theme.Text;
        Color subCol = isCur ? SongRowComponent.ActiveSubtitleColor(Theme.OnPrimaryContainer) : Theme.Muted;
        Txt.DrawExact(g, yt.Title, isCur ? Theme.BodyBold : Theme.BodyMed, titleCol, titleRf, 0);

        string sub = !string.IsNullOrEmpty(yt.Subtitle) ? yt.Subtitle :
                     (yt.Kind == 3 ? "Artist" : (yt.Kind == 2 ? ("Album" + (!string.IsNullOrEmpty(yt.Artist) ? " \u2022 " + yt.Artist : "")) : "Playlist"));
        Txt.DrawExact(g, sub, Theme.Small, subCol, subRf, 0);

        SongRowComponent.DrawMoreButton(g, moreR, isCur, hotMore, Theme.OnPrimaryContainer, Theme.Muted);
    }

    void DrawTopResultRow(Graphics g, Row r, int i, int y)
    {
        r.TopHeaderBounds = Rectangle.Empty;
        r.TopMoreBounds = Rectangle.Empty;
        r.TopPlayBounds = Rectangle.Empty;
        r.TopSaveBounds = Rectangle.Empty;
        r.TopSubBounds = null;
        r.TopSubMoreBounds = null;

        int bw = BarW();
        int padX = SongRowComponent.RowMarginX(false);
        int totalH = GetTopResultHeight(r);
        int cardH = Math.Max(Dimensions.Dp(60), totalH - Dimensions.Dp(10));
        RectangleF cardRf = new RectangleF(padX, y + Dimensions.DpF(4f), Math.Max(Dimensions.DpF(200f), Width - padX * 2 - bw), cardH);
        if (cardRf.Width < 4f || cardRf.Height < 4f) return;

        Point mouse = frameMouse;
        float cardRad = Dimensions.DpF(18f);
        Color cardTopCol = Util.Lerp(Theme.SurfaceContainerHigh, Theme.PrimaryContainer, Theme.LightMode ? 0.16f : 0.24f);
        Color cardBotCol = Theme.SurfaceContainer;
        using (GraphicsPath cardPath = Gfx.RoundF(cardRf, cardRad))
        {
            using (LinearGradientBrush lgb = new LinearGradientBrush(cardRf, cardTopCol, cardBotCol, LinearGradientMode.Vertical))
            {
                lgb.WrapMode = WrapMode.TileFlipXY;
                g.FillPath(lgb, cardPath);
            }
            using (Pen bp = new Pen(Color.FromArgb(44, Theme.OutlineVariant), 1f))
                g.DrawPath(bp, cardPath);
        }

        int innerInset = Dimensions.Dp(8);
        int artPad = SongRowComponent.ArtPaddingX(false);
        int rowArtSz = SongRowComponent.ArtSize;

        bool isArtist = r.TopItem != null && r.TopItem.Kind == 3;
        if (isArtist)
        {
            SearchYTItem yt = r.TopItem;
            int hdrH = Dimensions.Dp(76);
            RectangleF hdrRowRf = new RectangleF(cardRf.X + innerInset, cardRf.Y + Dimensions.DpF(8f), cardRf.Width - innerInset * 2, Dimensions.DpF(62f));
            r.TopHeaderBounds = Rectangle.Round(hdrRowRf);

            Rectangle moreR = SongRowComponent.ComputeMoreRect(hdrRowRf, false);
            r.TopMoreBounds = moreR;
            bool hotMore = moreR.Contains(mouse);
            bool hotHdr = hdrRowRf.Contains(mouse.X, mouse.Y);
            SongRowComponent.DrawRowBackground(g, hdrRowRf, false, false, hotHdr ? 1f : 0f);

            int tx;
            if (ArtLoader.DisableImages)
            {
                tx = (int)Math.Round(hdrRowRf.X) + Dimensions.Dp(14);
            }
            else
            {
                int artSz = rowArtSz;
                Rectangle art = new Rectangle((int)Math.Round(hdrRowRf.X) + artPad, (int)Math.Round(hdrRowRf.Y + (hdrRowRf.Height - artSz) * 0.5f), artSz, artSz);
                RectangleF artRf = new RectangleF(art.X, art.Y, art.Width, art.Height);
                string imgKey = !string.IsNullOrEmpty(yt.ThumbUrl) ? ("url:" + yt.ThumbUrl) : null;
                Bitmap bmp = imgKey != null ? ArtLoader.GetThumb(imgKey) : null;
                if (bmp != null)
                {
                    if (Theme.UiEnhancements) Gfx.DrawCachedArtistPolygon(g, bmp, artRf, yt.Title);
                    else Gfx.DrawRoundImage(g, bmp, art, Theme.RPill);
                }
                else if (imgKey != null && ArtLoader.IsLoading(imgKey))
                {
                    sawShimmer = true;
                    double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                    Shimmer(g, art, Theme.RPill, ph, i);
                }
                else
                {
                    float phIco = Dimensions.DpF(22f);
                    if (Theme.UiEnhancements)
                    {
                        using (GraphicsPath poly = Gfx.BuildArtistPolygon(artRf, yt.Title))
                        using (SolidBrush ab = new SolidBrush(Theme.SecondaryContainer))
                            g.FillPath(ab, poly);
                        Ico.Draw(g, IK.Person, new RectangleF(art.X + (artSz - phIco) * 0.5f, art.Y + (artSz - phIco) * 0.5f, phIco, phIco), Theme.OnSecondaryContainer);
                    }
                    else
                    {
                        using (GraphicsPath gp = Gfx.Round(art, Theme.RPill))
                        using (SolidBrush sb = new SolidBrush(Theme.SurfaceHigh))
                            g.FillPath(sb, gp);
                        Ico.Draw(g, IK.Person, new RectangleF(art.X + (artSz - phIco) * 0.5f, art.Y + (artSz - phIco) * 0.5f, phIco, phIco), Theme.Muted);
                    }
                }
                tx = art.Right + SongRowComponent.ArtToTextGap;
            }
            int tw = Math.Max(40, moreR.Left - Dimensions.Dp(6) - tx);
            float tH = Dimensions.DpF(24f);
            float sH = Dimensions.DpF(18f);
            float tTop = hdrRowRf.Y + (hdrRowRf.Height - (tH + sH)) * 0.5f;
            Txt.Draw(g, yt.Title ?? "", Theme.TitleMedium, Theme.Text, new RectangleF(tx, tTop, tw, tH), 0);
            string artSub = !string.IsNullOrEmpty(yt.Subtitle) ? yt.Subtitle : "Artist";
            Txt.Draw(g, artSub, Theme.Small, Theme.Muted, new RectangleF(tx, tTop + tH, tw, sH), 0);

            SongRowComponent.DrawMoreButton(g, moreR, false, hotMore, Theme.Text, Theme.Muted);

            int subCount = r.TopSubTracks != null ? Math.Min(3, r.TopSubTracks.Count) : 0;
            if (subCount > 0)
            {
                float divY = (float)Math.Round(cardRf.Y + hdrH);
                using (Pen dp = new Pen(Color.FromArgb(Theme.LightMode ? 32 : 36, Theme.Text), Math.Max(1f, Dimensions.DpF(1f))))
                    g.DrawLine(dp, cardRf.X + innerInset + artPad, divY, cardRf.Right - innerInset - artPad, divY);

                r.TopSubBounds = new Rectangle[subCount];
                r.TopSubMoreBounds = new Rectangle[subCount];
                int subStartY = (int)Math.Round(cardRf.Y + hdrH + Dimensions.Dp(6));
                int subRowH = SongRowComponent.RowHeight;
                int subArtSz = rowArtSz;
                int subArtPad = artPad;
                int subArtRad = SongRowComponent.ArtCornerRadius;
                for (int k = 0; k < subCount; k++)
                {
                    Track st = r.TopSubTracks[k];
                    if (st == null) continue;
                    RectangleF subRf = new RectangleF(cardRf.X + innerInset, subStartY + k * subRowH + 1.5f, cardRf.Width - innerInset * 2, subRowH - 3f);
                    r.TopSubBounds[k] = Rectangle.Round(subRf);
                    Rectangle subMoreR = SongRowComponent.ComputeMoreRect(subRf, false);
                    r.TopSubMoreBounds[k] = subMoreR;

                    bool isCur = Current != null && st.Src == Current.Src;
                    bool hotSubMore = subMoreR.Contains(mouse);
                    bool hotSub = r.TopSubBounds[k].Contains(mouse);
                    SongRowComponent.DrawRowBackground(g, subRf, isCur, false, hotSub ? 1f : 0f);

                    int stx;
                    if (ArtLoader.DisableImages)
                    {
                        stx = (int)Math.Round(subRf.X) + Dimensions.Dp(14);
                    }
                    else
                    {
                        Rectangle subArt = new Rectangle((int)Math.Round(subRf.X) + subArtPad, (int)Math.Round(subRf.Y + (subRf.Height - subArtSz) * 0.5f), subArtSz, subArtSz);
                        Bitmap sbmp = ArtLoader.GetThumb(st.Src);
                        if (!isCur && sbmp == null && (st.IsOnline || ArtLoader.IsLoading(st.Src)))
                        {
                            sawShimmer = true;
                            double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                            Shimmer(g, subArt, subArtRad, ph, i + k + 1);
                        }
                        else
                        {
                            SongRowComponent.DrawThumbnail(g, subRf, subArt, sbmp, st.Title + st.Artist,
                                isCur, playing, ArtCookieAngle, true, true, subArtRad, loadingCur,
                                delegate(RectangleF sr) { M3ProgressIndicators.DrawCircularIndeterminate(g, sr, sw.ElapsedMilliseconds / 1000.0, Theme.OnPrimaryContainer, Color.FromArgb(70, Theme.OnPrimaryContainer), 2.0f); },
                                delegate(Rectangle er) { DrawEqColor(g, er, Color.White); });
                        }
                        stx = subArt.Right + SongRowComponent.ArtToTextGap;
                    }
                    RectangleF subTitleRf, subSubRf;
                    SongRowComponent.ComputeTextLayout(subRf, stx, subMoreR.Left - Dimensions.Dp(6), out subTitleRf, out subSubRf);
                    Color tCol = isCur ? Theme.OnPrimaryContainer : Theme.Text;
                    Color sCol = isCur ? SongRowComponent.ActiveSubtitleColor(Theme.OnPrimaryContainer) : Theme.Muted;
                    Txt.Draw(g, st.Title ?? "", isCur ? Theme.BodyBold : Theme.BodyMed, tCol, subTitleRf, 0);

                    string subLine = (r.TopSubSubtitles != null && k < r.TopSubSubtitles.Count && !string.IsNullOrEmpty(r.TopSubSubtitles[k]))
                        ? r.TopSubSubtitles[k]
                        : (st.Dur > 0 ? Util.Fmt(st.Dur) : st.ArtistShown);
                    Txt.Draw(g, subLine, Theme.Small, sCol, subSubRf, 0);

                    SongRowComponent.DrawMoreButton(g, subMoreR, isCur, hotSubMore, Theme.OnPrimaryContainer, Theme.Muted);
                }
            }
            return;
        }

        // Song / Non-Artist Top Result Card (thumbnail + title/sub + more + Play/Save full-pill buttons)
        string title = r.TopTrack != null ? r.TopTrack.Title : (r.TopItem != null ? r.TopItem.Title : r.Head);
        string sub = (r.TopItem != null && !string.IsNullOrEmpty(r.TopItem.Subtitle))
            ? r.TopItem.Subtitle
            : (r.TopTrack != null ? ("Song \u2022 " + r.TopTrack.ArtistShown + (r.TopTrack.Dur > 0 ? " \u2022 " + Util.Fmt(r.TopTrack.Dur) : "")) : (r.TopItem != null ? r.TopItem.Artist : r.Sub));
        string imgKey2 = r.TopTrack != null ? r.TopTrack.Src : (!string.IsNullOrEmpty(r.TopItem != null ? r.TopItem.ThumbUrl : null) ? ("url:" + r.TopItem.ThumbUrl) : null);
        Bitmap bmp2 = !string.IsNullOrEmpty(imgKey2) ? ArtLoader.GetThumb(imgKey2) : null;

        int p = innerInset + artPad;
        int heroArtSz = Dimensions.Dp(64);
        int heroArtRad = Dimensions.Dp(10);
        Rectangle heroArt = new Rectangle((int)Math.Round(cardRf.X) + p, (int)Math.Round(cardRf.Y) + p, heroArtSz, heroArtSz);
        r.TopHeaderBounds = new Rectangle((int)Math.Round(cardRf.X), (int)Math.Round(cardRf.Y), (int)Math.Round(cardRf.Width), p + heroArtSz + p / 2);

        int hmSz = SongRowComponent.MoreButtonSize();
        Rectangle heroMoreR = new Rectangle(
            (int)Math.Round(cardRf.Right) - innerInset - SongRowComponent.MorePaddingX(false) - hmSz,
            heroArt.Y + (heroArtSz - hmSz) / 2,
            hmSz, hmSz);
        r.TopMoreBounds = heroMoreR;
        bool hotHeroMore = heroMoreR.Contains(mouse);

        int htx;
        if (ArtLoader.DisableImages)
        {
            htx = (int)Math.Round(cardRf.X) + p;
        }
        else
        {
            if (bmp2 != null)
            {
                Gfx.DrawRoundImage(g, bmp2, heroArt, heroArtRad);
            }
            else if (!string.IsNullOrEmpty(imgKey2) && ArtLoader.IsLoading(imgKey2))
            {
                sawShimmer = true;
                double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                Shimmer(g, heroArt, heroArtRad, ph, i);
            }
            else
            {
                using (GraphicsPath gp = Gfx.Round(heroArt, heroArtRad))
                using (SolidBrush ab = new SolidBrush(Theme.SurfaceHigh))
                    g.FillPath(ab, gp);
                float nSz = Dimensions.DpF(24f);
                Ico.Draw(g, IK.Note, new RectangleF(heroArt.X + (heroArtSz - nSz) * 0.5f, heroArt.Y + (heroArtSz - nSz) * 0.5f, nSz, nSz), Theme.Muted);
            }
            htx = heroArt.Right + Dimensions.Dp(12);
        }
        int htw = Math.Max(40, heroMoreR.Left - Dimensions.Dp(6) - htx);
        float htH = Dimensions.DpF(24f);
        float hsH = Dimensions.DpF(18f);
        float hTop = heroArt.Y + (heroArtSz - (htH + Dimensions.DpF(2f) + hsH)) * 0.5f;
        Txt.Draw(g, title ?? "", Theme.TitleMedium, Theme.Text, new RectangleF(htx, hTop, htw, htH), 0);
        Txt.Draw(g, sub ?? "", Theme.Small, Theme.Muted, new RectangleF(htx, hTop + htH + Dimensions.DpF(2f), htw, hsH), 0);

        SongRowComponent.DrawMoreButton(g, heroMoreR, false, hotHeroMore, Theme.Text, Theme.Muted);

        int btnY = heroArt.Bottom + p;
        int btnH = Dimensions.Dp(38);
        int btnGap = Dimensions.Dp(10);
        int btnW = Math.Max(Dimensions.Dp(60), ((int)Math.Round(cardRf.Width) - p * 2 - btnGap) / 2);
        Rectangle playR = new Rectangle((int)Math.Round(cardRf.X) + p, btnY, btnW, btnH);
        Rectangle saveR = new Rectangle(playR.Right + btnGap, btnY, Math.Max(Dimensions.Dp(60), (int)Math.Round(cardRf.Right) - p - (playR.Right + btnGap)), btnH);
        r.TopPlayBounds = playR;
        r.TopSaveBounds = saveR;

        bool hotPlay = playR.Contains(mouse);
        bool hotSave = saveR.Contains(mouse);
        float actIco = Dimensions.DpF(16f);
        M3Buttons.DrawButton(g, playR, "Play", Theme.SmallBold, IK.Play, false,
            Theme.Accent, Theme.OnAccent, Color.Transparent, -1f, actIco, hotPlay ? 1f : 0f, 0f, true, false);
        M3Buttons.DrawButton(g, saveR, "Save", Theme.SmallBold, IK.PlaylistAdd, false,
            Theme.SurfaceContainerHigh, Theme.Text, Color.Transparent, -1f, actIco, hotSave ? 1f : 0f, 0f, true, false);
    }

    void DrawRow(Graphics g, int i, int y)
    {
        Row r = Rows[i];
        int bw = BarW();

        if (r.IsTopResult) { DrawTopResultRow(g, r, i, y); return; }
        if (r.IsStatsHero) { DrawStatsHeroRow(g, r, i, y); return; }
        if (r.IsStatsPeriodBar) { DrawStatsPeriodRow(g, r, i, y); return; }
        if (r.IsStatsSummary) { DrawStatsSummaryRow(g, r, i, y); return; }
        if (r.IsStatsChart) { DrawStatsChartRow(g, r, i, y); return; }
        if (r.IsCollectionHeader) { DrawCollectionHeader(g, r, i, y); return; }
        if (r.IsAlbumHeader) { DrawAlbumHeader(g, r, i, y); return; }
        if (r.IsSectionActions) { DrawSectionActionsRow(g, r, i, y); return; }
        if (r.IsLibraryToolbar) { DrawLibraryToolbarRow(g, r, i, y); return; }
        if (r.IsLibrarySearchSpacer)
        {
            if (!paintingUnderlay && !gpuSkipCookieDraw && LibrarySearchSlotPainted != null) LibrarySearchSlotPainted(y);
            if (paintingUnderlay || enterAnim < 0.999f || LibrarySearchExpand < 0.98f)
            {
                float exp = Math.Max(0f, Math.Min(1f, LibrarySearchExpand));
                int pad = Dimensions.GridScreenPadding;
                int fullW = Math.Max(140, Width - pad * 2);
                int fullH = Dimensions.Dp(42);
                int boxY = y + (int)Math.Round(Dimensions.Dp(6) * exp);
                int boxH = (exp >= 0.99f) ? fullH : Math.Max(0, (int)Math.Round(fullH * exp));
                if (boxH >= 6)
                {
                    Rectangle pr = new Rectangle(pad, boxY, fullW - 1, boxH - 1);
                    int aFill = Math.Max(0, Math.Min(255, (int)Math.Round(255f * exp)));
                    using (GraphicsPath p = Gfx.Round(pr, boxH / 2))
                    {
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(aFill, Theme.SurfaceContainerHigh)))
                            g.FillPath(sb, p);
                        int aBd = Math.Max(0, Math.Min(255, (int)Math.Round(60f * exp)));
                        using (Pen pen = new Pen(Color.FromArgb(aBd, Theme.OutlineVariant), 1f))
                            g.DrawPath(pen, p);
                    }
                    if (exp >= 0.45f)
                    {
                        float ca = Math.Max(0f, Math.Min(1f, (exp - 0.45f) / 0.55f));
                        int aTxt = Math.Max(0, Math.Min(255, (int)Math.Round(255f * ca)));
                        if (aTxt > 2)
                        {
                            float sIcoSz = Dimensions.DpF(20f);
                            Ico.Draw(g, IK.Search, new RectangleF(pad + Dimensions.DpF(16f), boxY + (boxH - sIcoSz) / 2f, sIcoSz, sIcoSz), Color.FromArgb(aTxt, Theme.Muted));
                            string shown = !string.IsNullOrEmpty(LibrarySearchText) ? LibrarySearchText : (LibrarySearchHint ?? "");
                            Color tc = !string.IsNullOrEmpty(LibrarySearchText) ? Theme.Text : Theme.Muted;
                            int tbH = LibrarySearchProxyFont.Height;
                            int leftOff = Dimensions.Dp(46);
                            int rightOff = Dimensions.Dp(44);
                            Rectangle tr = new Rectangle(pad + leftOff, boxY + (boxH - tbH) / 2, Math.Max(10, fullW - leftOff - rightOff), tbH);
                            CueTextBox.DrawNativeText(g, shown, LibrarySearchProxyFont, tc, Theme.SurfaceContainerHigh, tr, ca);
                            using (Pen xPen = new Pen(Color.FromArgb(aTxt, Theme.Muted), Math.Max(1.4f, Dimensions.DpF(1.8f))))
                            {
                                float cx = pad + fullW - Dimensions.DpF(22f);
                                float cy = boxY + boxH / 2f;
                                float half = Dimensions.DpF(5f);
                                g.DrawLine(xPen, cx - half, cy - half, cx + half, cy + half);
                                g.DrawLine(xPen, cx - half, cy + half, cx + half, cy - half);
                            }
                        }
                    }
                }
            }
            return;
        }
        if (r.Banner) { DrawBanner(g, r, i, y); return; }
        if (r.IsArtistLoadingSkeleton) { DrawArtistLoadingSkeleton(g, r, i, y); return; }
        if (r.IsLatestRelease) { DrawLatestReleaseRow(g, r, i, y); return; }
        if (r.IsAboutRow) { DrawAboutRow(g, r, i, y); return; }

        if (r.IsCardGrid) { DrawCardGrid(g, r, i, y); return; }
        if (r.IsCardShelf) { DrawCardShelf(g, r, i, y); return; }
        if (r.IsSpeedDial) { DrawSpeedDial(g, r, i, y); return; }
        if (r.IsQuickPicksGrid) { DrawQuickPicksGrid(g, r, i, y); return; }
        if (r.IsMoodGrid) { DrawMoodGrid(g, r, i, y); return; }
        if (r.IsAutoPlaylistRow) { DrawAutoPlaylistRow(g, r, i, y); return; }
        if (r.IsSearchSuggestion) { DrawSearchSuggestionRow(g, r, i, y); return; }
        if (r.IsYTItem) { DrawYTItemRow(g, r, i, y); return; }

        if (r.IsChipRow && r.Chips != null && r.Chips.Length > 0)
        {
            if (r.ChipBounds == null || r.ChipBounds.Length != r.Chips.Length)
                r.ChipBounds = new Rectangle[r.Chips.Length];
            int totalChipW = 0;
            int[] chipWidths = new int[r.Chips.Length];
            int chipPad = Dimensions.Dp(26);
            int chipGap = Dimensions.Dp(8);
            int chipH = Dimensions.Dp(32);
            for (int k = 0; k < r.Chips.Length; k++)
            {
                chipWidths[k] = Math.Max(Dimensions.Dp(52), (int)Txt.Measure(r.Chips[k], Theme.SmallBold) + chipPad);
                totalChipW += chipWidths[k] + (k > 0 ? chipGap : 0);
            }
            int startX = Dimensions.Dp(18);
            int availChipW = Math.Max(180, Width - bw - startX * 2);
            r.MaxScrollX = Math.Max(0, totalChipW - availChipW);
            if (r.ScrollX > r.MaxScrollX) r.ScrollX = r.MaxScrollX;

            int cx = startX - (int)r.ScrollX;
            int cy = y + Dimensions.Dp(8);
            Point mouse = frameMouse;
            GraphicsState chipClip = g.Save();
            g.SetClip(new Rectangle(Dimensions.Dp(12), y, Width - bw - Dimensions.Dp(24), Dimensions.Dp(48)));
            for (int k = 0; k < r.Chips.Length; k++)
            {
                int cw = chipWidths[k];
                Rectangle cr = new Rectangle(cx, cy, cw, chipH);
                r.ChipBounds[k] = cr;
                cx += cw + chipGap;
                if (cr.Right < 0 || cr.Left > Width) continue;

                bool selChip = k == r.SelectedChip;
                bool hotChip = cr.Contains(mouse) && !dragHoriz;
                Color fill = selChip
                    ? (hotChip ? Theme.Hover(Theme.PrimaryContainer, Theme.OnPrimaryContainer, 0.10f) : Theme.PrimaryContainer)
                    : (hotChip ? Theme.SurfaceContainerHigh : Theme.SurfaceContainer);
                Color fg = selChip ? Theme.OnPrimaryContainer : Theme.Text;
                RectangleF crF = new RectangleF(cr.X, cr.Y, cr.Width, cr.Height);
                float chipRad = selChip ? Dimensions.DpF(8f) : chipH * 0.5f;
                using (SolidBrush sb = new SolidBrush(fill))
                    Gfx.FillRoundF(g, crF, chipRad, sb);
                if (Theme.LightMode && !selChip)
                {
                    using (Pen bp = new Pen(Color.FromArgb(65, Theme.OutlineVariant), 1f))
                        Gfx.DrawRoundOutline(g, cr, chipRad, bp);
                }
                Txt.Draw(g, r.Chips[k], selChip ? Theme.SmallBold : Theme.Small, fg, cr, 1);
            }
            g.Restore(chipClip);
            return;
        }

        if (r.IsButton)
        {
            float ha = i < rowHover.Length ? rowHover[i] : 0f;
            int btnW = Math.Max(Dimensions.Dp(120), (int)Txt.Measure(r.Head ?? "", Theme.BodyBold) + Dimensions.Dp(34));
            int btnH = Dimensions.Dp(34);
            int thB = RowH(r);
            Rectangle btnRect = new Rectangle(Dimensions.GridScreenPadding, y + (thB - btnH) / 2, btnW, btnH);
            Color bg = Util.Lerp(Theme.SurfaceHigh, Theme.SurfaceTop, ha);
            if (i == sel) bg = Util.Lerp(bg, Theme.Accent, 0.15);

            using (GraphicsPath gp = Gfx.Round(btnRect, btnH / 2))
            using (SolidBrush sb = new SolidBrush(bg))
            using (Pen p = new Pen(Color.FromArgb(40, Theme.Text), 1f))
            {
                g.FillPath(sb, gp);
                g.DrawPath(p, gp);
            }
            Txt.Draw(g, r.Head, Theme.BodyBold, Theme.Text, btnRect, 1);
            return;
        }

        if (r.IsHeader)
        {
            int hdrH = RowH(r);
            Color hdrCol = r.HeaderNeutralColor ? Theme.Text : Theme.Accent;
            bool hasSub = !string.IsNullOrEmpty(r.Sub);
            int txtX = Dimensions.GridScreenPadding;
            if (!string.IsNullOrEmpty(r.HeaderImgKey) || r.ImgPending)
            {
                int avSz = Dimensions.ListThumbnailSize;
                Rectangle avRect = new Rectangle(txtX, y + (hdrH - avSz) / 2, avSz, avSz);
                RectangleF avRf = new RectangleF(avRect.X, avRect.Y, avRect.Width, avRect.Height);
                Bitmap hThumb = !string.IsNullOrEmpty(r.HeaderImgKey) ? ArtLoader.GetThumb(r.HeaderImgKey) : null;
                if (hThumb != null)
                {
                    if (Theme.UiEnhancements)
                        Gfx.DrawCachedArtistPolygon(g, hThumb, avRf, r.Head);
                    else
                        Gfx.DrawRoundImage(g, hThumb, avRect, Theme.RPill);
                    txtX += avSz + Dimensions.Dp(10);
                }
                else if (r.ImgPending || (!string.IsNullOrEmpty(r.HeaderImgKey) && ArtLoader.IsLoading(r.HeaderImgKey)))
                {
                    sawShimmer = true;
                    double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                    Shimmer(g, avRect, Theme.RPill, ph, i);
                    txtX += avSz + Dimensions.Dp(10);
                }
                else if (r.HeaderClicked != null)
                {
                    if (Theme.UiEnhancements)
                    {
                        using (GraphicsPath poly = Gfx.BuildArtistPolygon(avRf, r.Head))
                        using (SolidBrush ab = new SolidBrush(Theme.SecondaryContainer))
                            g.FillPath(ab, poly);
                        float pSz = Dimensions.DpF(22f);
                        Ico.Draw(g, IK.Person, new RectangleF(avRect.X + (avSz - pSz) * 0.5f, avRect.Y + (avSz - pSz) * 0.5f, pSz, pSz), Theme.OnSecondaryContainer);
                    }
                    else DrawArtistPlaceholderCircle(g, avRect);
                    txtX += avSz + Dimensions.Dp(10);
                }
            }
            bool hasActionBtn = r.PlayAllClicked != null || r.UseArrowIcon || r.HeaderClicked != null;
            bool hasClearBtn = !hasActionBtn && r.HeaderClearClicked != null;
            int rightReserve = (hasActionBtn || hasClearBtn) ? Dimensions.Dp(60) : Dimensions.GridScreenPadding;
            int txtW = Math.Max(80, Width - txtX - rightReserve - bw);
            Font hdrFont = NavTitleFont;
            if (!string.IsNullOrEmpty(r.Head) && Txt.Measure(r.Head, hdrFont) > txtW)
                hdrFont = Theme.HeadFont;
            if (hasSub && r.SubAbove)
            {
                Txt.Draw(g, r.Sub, Theme.Body, Theme.Text, new RectangleF(txtX, y + Dimensions.Dp(6), txtW, Dimensions.Dp(17)), 0);
                Txt.Draw(g, r.Head, hdrFont, hdrCol, new RectangleF(txtX, y + Dimensions.Dp(23), txtW, Dimensions.Dp(26)), 0);
            }
            else if (hasSub)
            {
                Txt.Draw(g, r.Head, hdrFont, hdrCol, new RectangleF(txtX, y + Dimensions.Dp(5), txtW, Dimensions.Dp(22)), 0);
                Txt.Draw(g, r.Sub, Theme.Small, Theme.Muted, new RectangleF(txtX, y + Dimensions.Dp(27), Math.Max(80, Width - txtX - 24 - bw), Dimensions.Dp(16)), 0);
            }
            else
            {
                Txt.Draw(g, r.Head, hdrFont, hdrCol, new RectangleF(txtX, y, txtW, hdrH), 0);
            }

            if (hasActionBtn)
            {
                r.HeaderClearBounds = Rectangle.Empty;
                int paW = Dimensions.Dp(40);
                int paH = Dimensions.Dp(32);
                Rectangle paRect = new Rectangle(Width - bw - Dimensions.GridScreenPadding - paW, y + (hdrH - paH) / 2, paW, paH);
                bool showPlayAction = r.PlayAllClicked != null && !r.UseArrowIcon;
                r.PlayAllBounds = showPlayAction ? paRect : Rectangle.Empty;
                Point mouse = frameMouse;
                bool hotPa = (paRect.Contains(mouse) || (r.HeaderClicked != null && i == hover));
                IK actionIcon = showPlayAction ? IK.Play : IK.ChevronRight;
                float aIco = Dimensions.DpF(20f);
                M3Buttons.DrawIconButton(g, paRect, actionIcon, actionIcon == IK.Play,
                    Theme.Accent, Theme.OnAccent, Color.Transparent, paH * 0.5f, hotPa ? 1f : 0f, 0f, true, aIco);
            }
            else if (hasClearBtn)
            {
                r.PlayAllBounds = Rectangle.Empty;
                int cSz = Dimensions.Dp(32);
                r.HeaderClearBounds = new Rectangle(Width - bw - Dimensions.GridScreenPadding - cSz, y + (hdrH - cSz) / 2, cSz, cSz);
                bool hotClear = r.HeaderClearBounds.Contains(frameMouse);
                float cIco = Dimensions.DpF(16f);
                M3Buttons.DrawIconButton(g, r.HeaderClearBounds, IK.Close, false,
                    Color.Transparent, hotClear ? Theme.Text : Theme.Muted, Color.Transparent, -1f, hotClear ? 1f : 0f, 0f, true, cIco);
            }
            else
            {
                r.PlayAllBounds = Rectangle.Empty;
                r.HeaderClearBounds = Rectangle.Empty;
            }
            return;
        }

        DrawSongRow(g, r, i, y);
    }

    void DrawSectionActionsRow(Graphics g, Row r, int i, int y)
    {
        int bw = BarW();
        int pad = Dimensions.GridScreenPadding;
        int gap = Math.Max(2, Dimensions.Dp(3));
        int pillH = Dimensions.Dp(38);
        int py = y + Dimensions.Dp(5);
        int totalW = Math.Max(Dimensions.Dp(200), Width - bw - pad * 2);
        int halfW = (totalW - gap) / 2;

        r.SectionPlayBounds = new Rectangle(pad, py, halfW, pillH);
        r.SectionShuffleBounds = new Rectangle(pad + halfW + gap, py, totalW - halfW - gap, pillH);

        Point mouse = frameMouse;
        bool hotPlay = r.SectionPlayBounds.Contains(mouse);
        bool hotShuf = r.SectionShuffleBounds.Contains(mouse);
        float outerR = pillH * 0.5f;
        float innerR = Dimensions.DpF(6f);

        M3ButtonColors playCol = M3ButtonColors.Resolve(M3ButtonStyle.Filled);
        M3ButtonColors shufCol = M3ButtonColors.Resolve(M3ButtonStyle.Tonal);
        M3Buttons.DrawConnectedSegment(g, r.SectionPlayBounds, outerR, innerR, playCol.Container, playCol.Content,
            hotPlay ? 1f : 0f, 0f, true, IK.Play, true, Dimensions.DpF(17f), "Play", Theme.SmallBold);
        M3Buttons.DrawConnectedSegment(g, r.SectionShuffleBounds, innerR, outerR, shufCol.Container, shufCol.Content,
            hotShuf ? 1f : 0f, 0f, true, IK.Shuffle, false, Dimensions.DpF(17f), "Shuffle", Theme.SmallBold);
    }

    void DrawLibraryToolbarRow(Graphics g, Row r, int i, int y)
    {
        SyncLibraryToolbarAnim(r);
        int bw = BarW();
        int pad = Dimensions.GridScreenPadding;
        int btnH = Dimensions.Dp(32);
        int by = y + Dimensions.Dp(5);
        int innerGap = Dimensions.Dp(2);
        Point mouse = frameMouse;

        string sortText = string.IsNullOrEmpty(r.LibSortLabel) ? "Date added" : r.LibSortLabel;
        int sortW = Math.Max(Dimensions.Dp(76), (int)Math.Ceiling(Txt.Measure(sortText, Theme.SmallBold)) + Dimensions.Dp(22));
        int dirW = Dimensions.Dp(34);
        int listW = Dimensions.Dp(34);
        int gridW = Dimensions.Dp(34);
        int rightEdge = Width - bw - pad;

        bool hasType = !string.IsNullOrEmpty(r.LibTypeLabel);
        int searchGap = Dimensions.Dp(8);
        int chevSz = Dimensions.Dp(13);
        int typeW = hasType
            ? Math.Max(Dimensions.Dp(54), (int)Math.Ceiling(Txt.MeasureExact(r.LibTypeLabel, Theme.SmallBold)) + chevSz + Dimensions.Dp(26))
            : 0;
        int maxLeftW;

        if (r.LibHideViewToggle)
        {
            r.LibListToggleBounds = Rectangle.Empty;
            r.LibGridToggleBounds = Rectangle.Empty;
            if (r.LibShowReorder && r.LibReorderMode)
            {
                r.LibSearchBounds = Rectangle.Empty;
                int lockW = Math.Max(Dimensions.Dp(64), (int)Math.Ceiling(Txt.Measure("Lock", Theme.SmallBold)) + Dimensions.Dp(22));
                r.LibReorderBounds = new Rectangle(rightEdge - lockW, by, lockW, btnH);
                maxLeftW = Math.Max(Dimensions.Dp(100), r.LibReorderBounds.Left - pad - Dimensions.Dp(10));
            }
            else if (r.LibShowReorder)
            {
                r.LibSearchBounds = new Rectangle(rightEdge - btnH, by, btnH, btnH);
                int reorderW = Math.Max(Dimensions.Dp(74), (int)Math.Ceiling(Txt.Measure("Reorder", Theme.SmallBold)) + Dimensions.Dp(22));
                r.LibReorderBounds = new Rectangle(r.LibSearchBounds.Left - Dimensions.Dp(8) - reorderW, by, reorderW, btnH);
                maxLeftW = Math.Max(Dimensions.Dp(100), r.LibReorderBounds.Left - pad - Dimensions.Dp(10));
            }
            else
            {
                r.LibReorderBounds = Rectangle.Empty;
                r.LibSearchBounds = new Rectangle(rightEdge - btnH, by, btnH, btnH);
                maxLeftW = Math.Max(Dimensions.Dp(120), r.LibSearchBounds.Left - pad - Dimensions.Dp(10));
            }
        }
        else
        {
            r.LibReorderBounds = Rectangle.Empty;
            r.LibGridToggleBounds = new Rectangle(rightEdge - gridW, by, gridW, btnH);
            r.LibListToggleBounds = new Rectangle(r.LibGridToggleBounds.Left - innerGap - listW, by, listW, btnH);
            maxLeftW = Math.Max(Dimensions.Dp(120), r.LibListToggleBounds.Left - pad - Dimensions.Dp(8)) - searchGap - btnH;
        }

        int neededW = (hasType ? (typeW + innerGap) : 0) + sortW + innerGap + dirW;
        if (neededW > maxLeftW)
        {
            int overflow = neededW - maxLeftW;
            int sortShrink = Math.Min(overflow, Math.Max(0, sortW - Dimensions.Dp(58)));
            sortW -= sortShrink;
            overflow -= sortShrink;
            if (hasType && overflow > 0)
                typeW = Math.Max(Dimensions.Dp(48), typeW - overflow);
        }

        int sortStartX = pad;
        if (hasType)
        {
            r.LibTypeBounds = new Rectangle(pad, by, typeW, btnH);
            sortStartX = r.LibTypeBounds.Right + innerGap;
        }
        else
        {
            r.LibTypeBounds = Rectangle.Empty;
        }

        r.LibSortLabelBounds = new Rectangle(sortStartX, by, sortW, btnH);
        r.LibSortDirBounds = new Rectangle(r.LibSortLabelBounds.Right + innerGap, by, dirW, btnH);
        if (!r.LibHideViewToggle)
            r.LibSearchBounds = new Rectangle(r.LibSortDirBounds.Right + searchGap, by, btnH, btnH);

        float outerR = btnH * 0.5f;
        float innerR = Dimensions.DpF(4f);
        float icoSz = Dimensions.DpF(16f);

        bool hotType = !r.LibTypeBounds.IsEmpty && r.LibTypeBounds.Contains(mouse);
        bool hotSort = !r.LibReorderMode && r.LibSortLabelBounds.Contains(mouse);
        bool hotDir = !r.LibReorderMode && r.LibSortDirBounds.Contains(mouse);
        bool hotReorder = !r.LibReorderBounds.IsEmpty && r.LibReorderBounds.Contains(mouse);
        bool hotSearch = !r.LibSearchBounds.IsEmpty && r.LibSearchBounds.Contains(mouse);
        bool hotList = !r.LibHideViewToggle && r.LibListToggleBounds.Contains(mouse);
        bool hotGrid = !r.LibHideViewToggle && r.LibGridToggleBounds.Contains(mouse);

        Color pillBase = Theme.SurfaceContainerHigh;
        bool sortEnabled = !r.LibReorderMode;
        Color sortFill = sortEnabled ? pillBase : Color.FromArgb(135, pillBase);
        Color sortFg = sortEnabled ? Theme.Text : Theme.Muted;
        float dirDeg = (1f - Math.Max(0f, Math.Min(1f, libSortDirAnim))) * 180f;
        if (!r.LibTypeBounds.IsEmpty)
        {
            Color typeBg = r.LibTypeActive ? Theme.Accent : pillBase;
            Color typeFg = r.LibTypeActive ? Theme.OnAccent : Theme.Text;
            M3Buttons.DrawDropdownPill(g, r.LibTypeBounds, outerR, innerR,
                r.LibTypeLabel ?? "", Theme.SmallBold, typeBg, typeFg, hotType ? 1f : 0f, 0f);

            M3Buttons.DrawConnectedSegment(g, r.LibSortLabelBounds, M3SegmentPosition.Middle, outerR, innerR,
                sortFill, sortFg, hotSort ? 1f : 0f, 0f, sortEnabled, null, false, 0f, sortText, Theme.SmallBold);
            M3Buttons.DrawSplitButton(g, RectangleF.Empty, r.LibSortDirBounds,
                null, Theme.SmallBold, null, false, IK.Down, dirDeg,
                sortFill, sortFg, 0f, 0f, hotDir ? 1f : 0f, 0f, sortEnabled);
        }
        else
        {
            M3Buttons.DrawSplitButton(g, r.LibSortLabelBounds, r.LibSortDirBounds,
                sortText, Theme.SmallBold, null, false, IK.Down, dirDeg,
                sortFill, sortFg, hotSort ? 1f : 0f, 0f, hotDir ? 1f : 0f, 0f, sortEnabled);
        }

        if (!r.LibReorderBounds.IsEmpty)
        {
            Color reBase = r.LibReorderMode ? Theme.Accent : Theme.SecondaryContainer;
            Color reFg = r.LibReorderMode ? Theme.OnAccent : Theme.OnSecondaryContainer;
            M3Buttons.DrawButton(g, r.LibReorderBounds, r.LibReorderMode ? "Lock" : "Reorder", Theme.SmallBold,
                null, false, reBase, reFg, Color.Transparent, outerR, 0f, hotReorder ? 1f : 0f, 0f, true, false);
        }

        if (!r.LibSearchBounds.IsEmpty)
        {
            Color searchBase = r.LibSearchActive ? Theme.PrimaryContainer : pillBase;
            Color searchFg = r.LibSearchActive ? Theme.OnPrimaryContainer : Theme.Text;
            M3Buttons.DrawIconButton(g, r.LibSearchBounds, r.LibSearchActive ? IK.Close : IK.Search, false,
                searchBase, searchFg, Color.Transparent, outerR, hotSearch ? 1f : 0f, 0f, true, icoSz);
        }

        if (r.LibHideViewToggle) return;

        bool listActive = !r.LibGridView;
        Color listBase = listActive ? Theme.Accent : pillBase;
        Color listFg = listActive ? Theme.OnAccent : Theme.Muted;
        M3Buttons.DrawConnectedSegment(g, r.LibListToggleBounds, M3SegmentPosition.Leading, outerR, innerR,
            listBase, listFg, hotList ? 1f : 0f, 0f, true, IK.ListView, false, icoSz, null, null);

        bool gridActive = r.LibGridView;
        Color gridBase = gridActive ? Theme.Accent : pillBase;
        Color gridFg = gridActive ? Theme.OnAccent : Theme.Muted;
        M3Buttons.DrawConnectedSegment(g, r.LibGridToggleBounds, M3SegmentPosition.Trailing, outerR, innerR,
            gridBase, gridFg, hotGrid ? 1f : 0f, 0f, true, IK.GridView, false, icoSz, null, null);
    }
}
