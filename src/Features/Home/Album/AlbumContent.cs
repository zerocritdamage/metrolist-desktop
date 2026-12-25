using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;

// 1:1 port of ui/screens/AlbumContent.kt + ui/components/CollectionHeader.kt
partial class TrackList
{
    int GetAlbumCoverSize()
    {
        if (ArtLoader.DisableImages) return 0;
        int pad = Dimensions.GridScreenPadding;
        int w = Math.Max(220, (Width > 100 ? Width : Dimensions.PhonePortraitWidth) - BarW());
        return Math.Max(Dimensions.Dp(180), w - pad * 2);
    }

    int GetAlbumTitleBoxHeight(Row r, int innerW)
    {
        string title = (r != null && !string.IsNullOrEmpty(r.Head)) ? r.Head : "Album";
        List<string> lines = WrapAlbumTextLines(title, AlbumTitleFont, Math.Max(80, innerW));
        return Math.Min(2, Math.Max(1, lines.Count)) * Dimensions.Dp(28);
    }

    static List<string> WrapAlbumTextLines(string text, Font font, int maxW)
    {
        List<string> lines = new List<string>();
        if (string.IsNullOrWhiteSpace(text) || maxW <= 20) return lines;
        string[] paras = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int p = 0; p < paras.Length; p++)
        {
            string para = paras[p].Trim();
            if (string.IsNullOrEmpty(para)) continue;
            string[] words = para.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder cur = new StringBuilder();
            for (int w = 0; w < words.Length; w++)
            {
                string word = words[w];
                string cand = cur.Length == 0 ? word : (cur.ToString() + " " + word);
                if (Txt.MeasureExact(cand, font) <= maxW)
                {
                    cur.Length = 0;
                    cur.Append(cand);
                }
                else
                {
                    if (cur.Length > 0)
                    {
                        lines.Add(cur.ToString());
                        cur.Length = 0;
                    }
                    if (Txt.MeasureExact(word, font) <= maxW)
                    {
                        cur.Append(word);
                    }
                    else
                    {
                        StringBuilder piece = new StringBuilder();
                        for (int c = 0; c < word.Length; c++)
                        {
                            piece.Append(word[c]);
                            if (Txt.MeasureExact(piece.ToString(), font) > maxW && piece.Length > 1)
                            {
                                char last = piece[piece.Length - 1];
                                piece.Length--;
                                lines.Add(piece.ToString());
                                piece.Length = 0;
                                piece.Append(last);
                            }
                        }
                        if (piece.Length > 0) cur.Append(piece.ToString());
                    }
                }
            }
            if (cur.Length > 0) lines.Add(cur.ToString());
        }
        return lines;
    }

    int GetAlbumInfoCardHeight(Row r)
    {
        int pad = Dimensions.GridScreenPadding;
        int w = Math.Max(220, (Width > 100 ? Width : Dimensions.PhonePortraitWidth) - BarW());
        int cardInnerW = Math.Max(80, w - pad * 4);
        int titleH = GetAlbumTitleBoxHeight(r, cardInnerW);
        int descExtraH = 0;
        if (r != null && !string.IsNullOrWhiteSpace(r.AlbumDescription))
        {
            List<string> descLines = WrapAlbumTextLines(r.AlbumDescription, Theme.Small, cardInnerW);
            if (descLines.Count > 0)
            {
                int shown = r.AlbumDescExpanded ? descLines.Count : Math.Min(2, descLines.Count);
                descExtraH = Dimensions.Dp(8) + shown * Dimensions.Dp(17) + (descLines.Count > 2 ? Dimensions.Dp(22) : 0);
            }
        }
        return Dimensions.Dp(12) + titleH + Dimensions.Dp(4) + Dimensions.Dp(18) + Dimensions.Dp(4) + Dimensions.Dp(16) + descExtraH + Dimensions.Dp(12);
    }

    int GetAlbumHeaderHeight(Row r)
    {
        if (r != null && r.AlbumCompactSearch)
            return Dimensions.Dp(44);
        int coverPart = ArtLoader.DisableImages ? 0 : (GetAlbumCoverSize() + Dimensions.Dp(14));
        return coverPart + Dimensions.Dp(8) + GetAlbumInfoCardHeight(r) + Dimensions.Dp(12) + Dimensions.Dp(32) + Dimensions.Dp(8);
    }

    // 1:1 port of CollectionHeader.kt + AlbumComponents.kt + PlaylistHeaderActions.kt
    void DrawAlbumHeader(Graphics g, Row r, int i, int y)
    {
        int bw = BarW();
        int w = Math.Max(240, Width - bw);
        int pad = Dimensions.GridScreenPadding;
        Point mouse = frameMouse;
        double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
        int cardW = w - pad * 2;
        int curY;

        r.AlbumDescToggleBounds = Rectangle.Empty;
        r.AlbumMoreBounds = Rectangle.Empty;

        if (r.AlbumCompactSearch)
        {
            r.AlbumArtistHits = null;
            r.AlbumArtistBounds = Rectangle.Empty;
            curY = y + Dimensions.Dp(6);
        }
        else
        {
            // 1. Square Album Cover (28dp corner radius)
            int coverS = GetAlbumCoverSize();
            if (coverS > 0)
            {
                int padX = (w - coverS) / 2;
                Rectangle coverRect = new Rectangle(padX, y + Dimensions.Dp(8), coverS, coverS);
                int coverRad = Theme.UiEnhancements ? Dimensions.Dp(28) : Dimensions.Dp(8);
                Bitmap bmp = !string.IsNullOrEmpty(r.ImgKey) ? ArtLoader.GetHero(r.ImgKey) : null;
                if (bmp != null)
                {
                    Gfx.DrawRoundImage(g, bmp, coverRect, coverRad);
                }
                else
                {
                    Shimmer(g, coverRect, coverRad, ph, 0);
                }
                curY = coverRect.Bottom + Dimensions.Dp(14);
            }
            else
            {
                curY = y + Dimensions.Dp(8);
            }

            // 2. CollectionInfoCard (20dp/8dp corner radius, surfaceContainerHigh, 16dp padding)
            int inW = Math.Max(80, cardW - pad * 2);
            int titleH = GetAlbumTitleBoxHeight(r, inW);
            int infoCardH = GetAlbumInfoCardHeight(r);
            Rectangle infoCard = new Rectangle(pad, curY, cardW, infoCardH);
            using (GraphicsPath icp = Gfx.Round(infoCard, Dimensions.Dp(Theme.UiEnhancements ? 20 : 8)))
            using (SolidBrush icb = new SolidBrush(Theme.SurfaceContainerHigh))
                g.FillPath(icb, icp);

            int inX = infoCard.X + pad;
            int inY = infoCard.Y + Dimensions.Dp(12);

            string titleText = !string.IsNullOrEmpty(r.Head) ? r.Head : "Album";
            List<string> titleLines = WrapAlbumTextLines(titleText, AlbumTitleFont, inW);
            if (titleLines.Count == 0) titleLines.Add(titleText);
            int titleLineH = Dimensions.Dp(28);
            int shownTitle = Math.Min(2, titleLines.Count);
            for (int ti = 0; ti < shownTitle; ti++)
            {
                string tl = titleLines[ti];
                if (titleLines.Count > 2 && ti == shownTitle - 1)
                {
                    while (tl.Length > 0 && Txt.MeasureExact(tl + "...", AlbumTitleFont) > inW)
                        tl = tl.Substring(0, tl.Length - 1).TrimEnd();
                    tl = tl + "...";
                }
                Txt.DrawExact(g, tl, AlbumTitleFont, Theme.Text, new RectangleF(inX, inY + ti * titleLineH, inW, titleLineH), 0);
            }
            inY += titleH + Dimensions.Dp(4);

            string artName = !string.IsNullOrEmpty(r.AlbumArtist) ? r.AlbumArtist : "Artist";
            List<KeyValuePair<string, string>> albArtists = Track.SplitArtists(artName, null, r.AlbumArtistChannelId);
            float albEndX;
            r.AlbumArtistHits = Txt.LayoutArtists(albArtists, Theme.BodyBold, inX, inY, inW, Dimensions.DpF(20f), false, out albEndX);
            float artW = Math.Min(inW, Txt.MeasureExact(artName, Theme.BodyBold) + Dimensions.DpF(8f));
            r.AlbumArtistBounds = new Rectangle(inX, inY, (int)artW, Dimensions.Dp(20));
            if (r.AlbumArtistHits != null && r.AlbumArtistHits.Count > 0)
            {
                ArtistHit tmpAlb;
                int hotAlbIdx = HitArtistHitList(r.AlbumArtistHits, mouse, out tmpAlb);
                Txt.DrawArtists(g, r.AlbumArtistHits, Theme.BodyBold, Theme.Accent, Theme.Text, hotAlbIdx, true);
            }
            else
            {
                bool hotArt = r.AlbumArtistBounds.Contains(mouse);
                Txt.DrawExact(g, artName, Theme.BodyBold, hotArt ? Theme.Text : Theme.Accent, new RectangleF(inX, inY, inW, Dimensions.Dp(20)), 0);
            }
            inY += Dimensions.Dp(22);

            List<string> metaParts = new List<string>();
            if (!string.IsNullOrEmpty(r.AlbumYear)) metaParts.Add(r.AlbumYear);
            if (!string.IsNullOrEmpty(r.AlbumMeta)) metaParts.Add(r.AlbumMeta);
            string metaLine = metaParts.Count > 0 ? string.Join(" \u2022 ", metaParts.ToArray()) : "Album";
            Txt.DrawExact(g, metaLine, Theme.Small, Theme.Muted, new RectangleF(inX, inY, inW, Dimensions.Dp(18)), 0);
            inY += Dimensions.Dp(18);

            if (!string.IsNullOrWhiteSpace(r.AlbumDescription))
            {
                List<string> descLines = WrapAlbumTextLines(r.AlbumDescription, Theme.Small, inW);
                if (descLines.Count > 0)
                {
                    inY += Dimensions.Dp(8);
                    int lineH = Dimensions.Dp(17);
                    int shown = r.AlbumDescExpanded ? descLines.Count : Math.Min(2, descLines.Count);
                    for (int li = 0; li < shown; li++)
                    {
                        string dl = descLines[li];
                        if (!r.AlbumDescExpanded && descLines.Count > 2 && li == shown - 1)
                        {
                            while (dl.Length > 0 && Txt.MeasureExact(dl + "...", Theme.Small) > inW)
                                dl = dl.Substring(0, dl.Length - 1).TrimEnd();
                            dl = dl + "...";
                        }
                        Txt.DrawExact(g, dl, Theme.Small, Theme.Muted, new RectangleF(inX, inY, inW, lineH), 0);
                        inY += lineH;
                    }
                    if (descLines.Count > 2)
                    {
                        string togTxt = r.AlbumDescExpanded ? "Show less" : "Show more";
                        int togY = inY + Dimensions.Dp(2);
                        float togTxtW = Txt.MeasureExact(togTxt, Theme.SmallBold);
                        int togW = Math.Min(inW, Math.Max(Dimensions.Dp(60), (int)Math.Ceiling(togTxtW) + Dimensions.Dp(4)));
                        int togH = Dimensions.Dp(18);
                        r.AlbumDescToggleBounds = new Rectangle(inX, togY, togW, togH);
                        bool hotTog = r.AlbumDescToggleBounds.Contains(mouse);
                        Txt.DrawExact(g, togTxt, Theme.SmallBold, Theme.Text, r.AlbumDescToggleBounds, 0);
                        if (hotTog)
                        {
                            using (Pen ul = new Pen(Theme.Text, 1f))
                                g.DrawLine(ul, inX, togY + togH - 2, inX + Math.Min(inW, togTxtW), togY + togH - 2);
                        }
                    }
                }
            }

            curY = infoCard.Bottom + Dimensions.Dp(12);
        }

        // 3. PlaylistHeaderActions (32dp height): [Shuffle | Play all] primary ButtonGroup on left + [Favorite (32x32)] on right
        int actH = Dimensions.Dp(32);
        int favBtnW = actH;
        int gap = Dimensions.Dp(8);
        r.AlbumBookmarkBounds = new Rectangle(pad + cardW - favBtnW, curY, favBtnW, actH);
        int groupW = Math.Max(120, r.AlbumBookmarkBounds.X - gap - pad);
        int splitGap = Dimensions.Dp(2);
        int halfW = (groupW - splitGap) / 2;
        r.AlbumShuffleBounds = new Rectangle(pad, curY, halfW, actH);
        r.AlbumPlayBounds = new Rectangle(pad + halfW + splitGap, curY, groupW - halfW - splitGap, actH);

        bool hotBook = r.AlbumBookmarkBounds.Contains(mouse);
        bool hotPlay = r.AlbumPlayBounds.Contains(mouse);
        bool hotShuf = r.AlbumShuffleBounds.Contains(mouse);

        RectangleF sRf = new RectangleF(r.AlbumShuffleBounds.X, r.AlbumShuffleBounds.Y, r.AlbumShuffleBounds.Width, r.AlbumShuffleBounds.Height);
        RectangleF pRf = new RectangleF(r.AlbumPlayBounds.X, r.AlbumPlayBounds.Y, r.AlbumPlayBounds.Width, r.AlbumPlayBounds.Height);

        float innerR = Dimensions.DpF(4f);
        float actIco = Dimensions.DpF(15.5f);
        M3Buttons.DrawConnectedSegment(g, sRf, M3SegmentPosition.Leading, actH * 0.5f, innerR,
            Theme.Accent, Theme.OnAccent, hotShuf ? 1f : 0f, 0f, true, IK.Shuffle, false, actIco, "Shuffle", Theme.SmallBold);
        M3Buttons.DrawConnectedSegment(g, pRf, M3SegmentPosition.Trailing, actH * 0.5f, innerR,
            Theme.Accent, Theme.OnAccent, hotPlay ? 1f : 0f, 0f, true, IK.Play, true, actIco, "Play all", Theme.SmallBold);

        Color bookBase = r.AlbumBookmarked ? Theme.Accent : Theme.SecondaryContainer;
        Color bookFg = r.AlbumBookmarked ? Theme.OnAccent : Theme.OnSecondaryContainer;
        float bookRad = r.AlbumBookmarked ? Dimensions.DpF(10f) : actH * 0.5f;
        M3Buttons.DrawIconButton(g, r.AlbumBookmarkBounds, r.AlbumBookmarked ? IK.HeartFill : IK.Heart, r.AlbumBookmarked,
            bookBase, bookFg, Color.Transparent, bookRad, hotBook ? 1f : 0f, 0f, true, Dimensions.DpF(16.5f));
    }

    int GetCollectionHeaderHeight(Row r)
    {
        if (r != null && r.CollectionCompactSearch)
            return r.CollectionShowActions ? Dimensions.Dp(44) : Dimensions.Dp(4);
        int coverPart = ArtLoader.DisableImages ? 0 : (GetAlbumCoverSize() + Dimensions.Dp(14));
        bool hasAuthor = r != null && !string.IsNullOrEmpty(r.CollectionAuthor);
        int infoCardH = Dimensions.Dp(hasAuthor ? 92 : 72);
        return coverPart + Dimensions.Dp(8) + infoCardH + (r != null && r.CollectionShowActions ? Dimensions.Dp(52) : Dimensions.Dp(10));
    }

    void DrawCollectionHeader(Graphics g, Row r, int i, int y)
    {
        int bw = BarW();
        int w = Math.Max(240, Width - bw);
        int pad = Dimensions.GridScreenPadding;
        Point mouse = frameMouse;
        int cardW = w - pad * 2;
        int curY;

        if (r.CollectionCompactSearch)
        {
            curY = y + Dimensions.Dp(6);
        }
        else
        {
            int coverS = GetAlbumCoverSize();
            if (coverS > 0)
            {
                int padX = (w - coverS) / 2;
                Rectangle coverRect = new Rectangle(padX, y + Dimensions.Dp(8), coverS, coverS);
                float coverRad = Dimensions.DpF(Theme.UiEnhancements ? 28f : 8f);
                AutoPlaylistArt.Draw(g, coverRect, coverRad, r.CollectionArtStyle, r.CollectionIcon, r.ImgKey, r.CollectionCollageKeys);
                curY = coverRect.Bottom + Dimensions.Dp(14);
            }
            else
            {
                curY = y + Dimensions.Dp(8);
            }
            bool hasAuthor = !string.IsNullOrEmpty(r.CollectionAuthor);
            int infoCardH = Dimensions.Dp(hasAuthor ? 92 : 72);
            Rectangle infoCard = new Rectangle(pad, curY, cardW, infoCardH);
            using (GraphicsPath icp = Gfx.Round(infoCard, Dimensions.Dp(Theme.UiEnhancements ? 20 : 8)))
            using (SolidBrush icb = new SolidBrush(Theme.SurfaceContainerHigh))
                g.FillPath(icb, icp);

            int inX = infoCard.X + Dimensions.Dp(18);
            int inW = Math.Max(60, cardW - Dimensions.Dp(36));
            int inY = infoCard.Y + Dimensions.Dp(14);
            Txt.DrawExact(g, r.Head ?? "Playlist", AlbumTitleFont, Theme.Text, new RectangleF(inX, inY, inW, Dimensions.Dp(26)), 0);
            if (hasAuthor)
            {
                Txt.DrawExact(g, r.CollectionAuthor, Theme.BodyBold, Theme.Accent, new RectangleF(inX, inY + Dimensions.Dp(28), inW, Dimensions.Dp(20)), 0);
                Txt.DrawExact(g, r.Sub ?? "", Theme.Small, Theme.Muted, new RectangleF(inX, inY + Dimensions.Dp(50), inW, Dimensions.Dp(18)), 0);
            }
            else
            {
                Txt.DrawExact(g, r.Sub ?? "", Theme.Small, Theme.Muted, new RectangleF(inX, inY + Dimensions.Dp(28), inW, Dimensions.Dp(18)), 0);
            }

            curY = infoCard.Bottom + Dimensions.Dp(12);
        }
        if (!r.CollectionShowActions)
        {
            r.ColShuffleBounds = Rectangle.Empty;
            r.ColPlayAllBounds = Rectangle.Empty;
            return;
        }

        int actH = Dimensions.Dp(32);
        int gap = Dimensions.Dp(2);
        int halfW = (cardW - gap) / 2;
        r.ColShuffleBounds = new Rectangle(pad, curY, halfW, actH);
        r.ColPlayAllBounds = new Rectangle(pad + halfW + gap, curY, cardW - halfW - gap, actH);

        bool hotShuf = r.ColShuffleBounds.Contains(mouse);
        bool hotPlay = r.ColPlayAllBounds.Contains(mouse);

        RectangleF sRf = new RectangleF(r.ColShuffleBounds.X, r.ColShuffleBounds.Y, r.ColShuffleBounds.Width, r.ColShuffleBounds.Height);
        RectangleF pRf = new RectangleF(r.ColPlayAllBounds.X, r.ColPlayAllBounds.Y, r.ColPlayAllBounds.Width, r.ColPlayAllBounds.Height);
        float outerR = actH * 0.5f;
        float innerR = Dimensions.DpF(4f);
        float actIco = Dimensions.DpF(15.5f);
        M3Buttons.DrawConnectedSegment(g, sRf, M3SegmentPosition.Leading, outerR, innerR,
            Theme.Accent, Theme.OnAccent, hotShuf ? 1f : 0f, 0f, true, IK.Shuffle, false, actIco, "Shuffle", Theme.SmallBold);
        M3Buttons.DrawConnectedSegment(g, pRf, M3SegmentPosition.Trailing, outerR, innerR,
            Theme.Accent, Theme.OnAccent, hotPlay ? 1f : 0f, 0f, true, IK.Play, true, actIco, "Play all", Theme.SmallBold);
    }
}
