using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

// 1:1 port of ui/screens/ArtistScreen.kt (hero banner, action pill row, confetti, latest release, about card)
partial class TrackList
{
    public struct ArtistActionMetrics
    {
        public int SubscribeWidth;
        public int Separation;
        public int RadioWidth;
        public int ShuffleWidth;
        public int PlayWidth;
        public int Spacing;
        public bool LabelRadio;
        public bool ShowSubscribe;
    }

    public static ArtistActionMetrics ComputeArtistActionWidths(
        int availableWidth, int subscribeLabelWidth, int radioLabelWidth, bool showSubscribe, float scale)
    {
        ArtistActionMetrics m = new ArtistActionMetrics();
        m.ShowSubscribe = showSubscribe;
        scale = Math.Max(0.65f, Math.Min(1.25f, scale));
        float u = Dimensions.UiScale * scale;
        availableWidth = Math.Max(Dimensions.Dp(140f), availableWidth);
        int gapCount = showSubscribe ? 4 : 2;
        int baseGap = Math.Max(2, (int)Math.Round(3f * u));
        int spacing = Math.Min(baseGap, availableWidth / gapCount);
        int contentWidth = availableWidth - spacing * gapCount;
        int maxIconW = Math.Max(26, (int)Math.Round(43f * u));
        int iconWidth = Math.Min(maxIconW, contentWidth / (showSubscribe ? 4 : 3));
        int baseMinPlay = Math.Max(36, (int)Math.Round(56f * u));
        int minimumPlayWidth = Math.Min(baseMinPlay, contentWidth - iconWidth * (showSubscribe ? 3 : 2));
        int minimumPlaybackWidth = iconWidth * 2 + minimumPlayWidth;
        int minimumSeparation = showSubscribe ? Math.Max(8, (int)Math.Round(18f * u)) : 0;
        int subPad = Math.Max(12, (int)Math.Round(22f * u));
        int subscribeWidth = showSubscribe
            ? Math.Min(subscribeLabelWidth + subPad, Math.Max(iconWidth, contentWidth - minimumPlaybackWidth - minimumSeparation))
            : 0;
        int playbackWidth = contentWidth - subscribeWidth - Math.Min(minimumSeparation, contentWidth - subscribeWidth - minimumPlaybackWidth);
        int radIcoW = (int)Math.Ceiling(Dimensions.DpF(16.5f));
        int radGap = (int)Math.Ceiling(Dimensions.DpF(5f));
        int radPad = radIcoW + radGap + Math.Max(12, (int)Math.Ceiling(18f * u));
        int radMargin = Math.Max(6, (int)Math.Round(12f * u));
        int playCap = Math.Max(72, (int)Math.Round(132f * u));
        int labeledRadioWidth = radioLabelWidth + radPad;
        bool labelRadio = playbackWidth >= labeledRadioWidth * 2 + radMargin + iconWidth;
        int radioWidth = labelRadio ? labeledRadioWidth : iconWidth;
        int playWidth = Math.Min(playbackWidth - radioWidth - iconWidth, Math.Max(playCap, radioWidth + radMargin));
        int separation = showSubscribe ? Math.Max(0, contentWidth - subscribeWidth - radioWidth - iconWidth - playWidth) : 0;
        m.SubscribeWidth = subscribeWidth;
        m.Separation = separation;
        m.RadioWidth = radioWidth;
        m.ShuffleWidth = iconWidth;
        m.PlayWidth = playWidth;
        m.Spacing = spacing;
        m.LabelRadio = labelRadio;
        return m;
    }

    public static void ComputeArtistActionPressRects(
        ArtistActionMetrics m, float startX, float y, float h, float[] press, float scale,
        out RectangleF subRect, out RectangleF radioRect, out RectangleF shuffleRect, out RectangleF playRect)
    {
        scale = Math.Max(0.65f, Math.Min(1.25f, scale));
        float u = Dimensions.UiScale * scale;
        float maxExpand = 12f * u;
        float minBtn = Math.Max(20f, 28f * u);
        float p0 = (press != null && press.Length > 0) ? Math.Max(0f, press[0]) : 0f;
        float p1 = (press != null && press.Length > 1) ? Math.Max(0f, press[1]) : 0f;
        float p2 = (press != null && press.Length > 2) ? Math.Max(0f, press[2]) : 0f;
        float p3 = (press != null && press.Length > 3) ? Math.Max(0f, press[3]) : 0f;

        if (m.ShowSubscribe)
        {
            float subExp = Math.Min(maxExpand * p0, (float)m.Separation);
            subRect = new RectangleF(startX, y, m.SubscribeWidth + subExp, h);
        }
        else
        {
            subRect = RectangleF.Empty;
        }

        float playbackX = startX + (m.ShowSubscribe ? (m.SubscribeWidth + m.Spacing + m.Separation + m.Spacing) : 0f);
        float d1 = Math.Min(maxExpand * p1, Math.Max(0f, m.ShuffleWidth - minBtn));
        float d2 = Math.Min(maxExpand * p2, 2f * Math.Min(Math.Max(0f, m.RadioWidth - minBtn), Math.Max(0f, m.PlayWidth - minBtn)));
        float d3 = Math.Min(maxExpand * p3, Math.Max(0f, m.ShuffleWidth - minBtn));

        float wRad = m.RadioWidth + d1 - 0.5f * d2;
        float wShuf = m.ShuffleWidth - d1 + d2 - d3;
        float wPlay = m.PlayWidth - 0.5f * d2 + d3;

        radioRect = new RectangleF(playbackX, y, wRad, h);
        shuffleRect = new RectangleF(radioRect.Right + m.Spacing, y, wShuf, h);
        playRect = new RectangleF(shuffleRect.Right + m.Spacing, y, wPlay, h);
    }

    float GetArtistScale()
    {
        return Width < Dimensions.Dp(600) ? 0.84f : 1.0f;
    }

    int GetHeroTopBarHeight()
    {
        return Dimensions.TopAppBarHeight;
    }

    int GetHeroActionHeight()
    {
        return Dimensions.Dp(36);
    }

    public void TriggerSubscribeConfetti()
    {
        if (heroSubRect.IsEmpty) return;
        float cx = heroSubRect.X + heroSubRect.Width * 0.5f;
        float cy = heroSubRect.Y + heroSubRect.Height * 0.45f;
        Color[] palette = new Color[]
        {
            Theme.Accent,
            Theme.SecondaryContainer,
            Theme.PrimaryContainer,
            Theme.OnSecondaryContainer
        };
        confetti.Clear();
        for (int idx = 0; idx < 32; idx++)
        {
            float vx = (float)(confettiRng.NextDouble() * 2.0 - 1.0);
            float vy = -0.5f - (float)confettiRng.NextDouble();
            HeroConfetti p = new HeroConfetti();
            p.X = cx + (float)(confettiRng.NextDouble() * Dimensions.DpF(18f) - Dimensions.DpF(9f));
            p.Y = cy + (float)(confettiRng.NextDouble() * Dimensions.DpF(8f) - Dimensions.DpF(4f));
            p.VX = vx * Dimensions.DpF(135f);
            p.VY = vy * Dimensions.DpF(165f);
            p.Size = Dimensions.DpF(5.5f + (float)confettiRng.NextDouble() * 3.0f);
            p.Rot = idx * 0.4f;
            p.VRot = 6.283f;
            p.Alpha = 1f;
            p.Col = palette[idx % palette.Length];
            confetti.Add(p);
        }
        confettiActive = true;
        UpdateTimer();
    }

    public int GetHeroImageHeight()
    {
        if (ArtLoader.DisableImages) return Dimensions.Dp(54);
        int w = Width > 0 ? Width : Dimensions.PhonePortraitWidth;
        int h = Height > 0 ? Height : Dimensions.Dp(520);
        if (w < 600)
            return Math.Max(Dimensions.Dp(220), Math.Min(w, (int)Math.Round(h * 0.58f)));
        if (w < 960)
            return Math.Max(Dimensions.Dp(180), Math.Min((int)(h * 0.42f), Dimensions.Dp(280)));
        return Math.Max(Dimensions.Dp(180), Math.Min((int)(h * 0.38f), Dimensions.Dp(220)));
    }

    int MeasureHeroTitleHeight(string title, int viewW)
    {
        int effectiveW = viewW > 0 ? viewW : Dimensions.PhonePortraitWidth;
        if (cachedHeroTitleLines != null && cachedHeroTitleW == effectiveW && string.Equals(cachedHeroTitle, title, StringComparison.Ordinal))
            return cachedHeroTitleH;
        bool wide = effectiveW >= Dimensions.Dp(960);
        bool med = effectiveW >= Dimensions.Dp(600) && !wide;
        Font f = wide ? HeroWideFont : (med ? HeroMedFont : HeroCompactFont);
        int padH = wide ? Dimensions.Dp(32) : Dimensions.Dp(20);
        int maxW = Math.Max(140, Math.Min(effectiveW, Dimensions.Dp(1400)) - padH * 2);
        int titleLineH = wide ? Dimensions.Dp(34) : (med ? Dimensions.Dp(28) : Dimensions.Dp(25));
        string text = string.IsNullOrEmpty(title) ? " " : title;
        List<string> lines = WrapAlbumTextLines(text, f, maxW);
        cachedHeroTitle = title;
        cachedHeroTitleLines = lines;
        cachedHeroTitleW = effectiveW;
        cachedHeroTitleH = Math.Min(2, Math.Max(1, lines.Count)) * titleLineH + Dimensions.Dp(2);
        return cachedHeroTitleH;
    }

    public int GetHeroDetailsHeight(Row r)
    {
        if (r == null) return Dimensions.Dp(140);
        int w = Width > 0 ? Width : Dimensions.PhonePortraitWidth;
        int padV = w >= 960 ? Dimensions.Dp(24) : Dimensions.Dp(16);
        int titleH = MeasureHeroTitleHeight(r.Head, w);
        int statLineH = w < 600 ? Dimensions.Dp(18) : Dimensions.Dp(20);
        int statsH = r.IsHeroLoading ? (statLineH * 2) : ((!string.IsNullOrEmpty(r.AboutSubs) ? statLineH : 0) + (!string.IsNullOrEmpty(r.AboutAudience) ? statLineH : 0));
        int spacer = w < 600 ? Dimensions.Dp(12) : Dimensions.Dp(16);
        int btnH = GetHeroActionHeight();
        int unblockH = (!r.IsHeroLoading && r.HeroBlocked) ? (btnH + Dimensions.Dp(8)) : 0;
        return padV + titleH + statsH + spacer + btnH + unblockH + padV;
    }

    public int GetHeroTotalHeight(Row r)
    {
        return GetHeroImageHeight() + GetHeroDetailsHeight(r);
    }

    int AboutCardHeight(Row r)
    {
        if (r == null) return Dimensions.Dp(180);
        bool hasImg = !ArtLoader.DisableImages && !string.IsNullOrEmpty(r.AboutImageKey);
        int cardH = hasImg ? Dimensions.Dp(420) : Dimensions.Dp(136);
        return Dimensions.Dp(40) + Dimensions.Dp(6) + cardH + Dimensions.Dp(16);
    }

    Bitmap GetOrBuildHeroStrip(Bitmap src, int w, int h, bool square)
    {
        int bgArgb = Theme.Bg.ToArgb();
        if (cachedHeroStrip != null && ReferenceEquals(cachedHeroSrc, src) &&
            cachedHeroW == w && cachedHeroH == h && cachedHeroBg == bgArgb && cachedHeroSquare == square)
            return cachedHeroStrip;

        if (cachedHeroStrip != null) { cachedHeroStrip.Dispose(); cachedHeroStrip = null; }
        Bitmap bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppPArgb);
        using (Graphics cg = Graphics.FromImage(bmp))
        {
            cg.SmoothingMode = SmoothingMode.AntiAlias;
            cg.Clear(Theme.Bg);
            Rectangle heroArtRect = new Rectangle(0, 0, Math.Max(1, w), Math.Max(1, h));
            if (square)
            {
                DrawBiasedCoverImage(cg, src, heroArtRect, 0, 0f);
                cg.PixelOffsetMode = PixelOffsetMode.Half;
                int topH = Math.Max(20, (int)(h * 0.18f));
                using (LinearGradientBrush topScrim = new LinearGradientBrush(
                    new Point(0, -1), new Point(0, topH),
                    Color.FromArgb(64, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)))
                {
                    topScrim.WrapMode = WrapMode.TileFlipXY;
                    cg.FillRectangle(topScrim, new Rectangle(-1, 0, w + 2, topH));
                }
                int botStart = (int)(h * 0.78f);
                using (LinearGradientBrush botScrim = new LinearGradientBrush(
                    new Point(0, botStart), new Point(0, h + 1),
                    Color.FromArgb(0, Theme.Bg), Color.FromArgb(255, Theme.Bg)))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Positions = new float[] { 0f, 0.636f, 1f };
                    cb.Colors = new Color[]
                    {
                        Color.FromArgb(0, Theme.Bg),
                        Color.FromArgb(178, Theme.Bg),
                        Color.FromArgb(255, Theme.Bg)
                    };
                    botScrim.InterpolationColors = cb;
                    botScrim.WrapMode = WrapMode.TileFlipXY;
                    cg.FillRectangle(botScrim, new Rectangle(-1, botStart, w + 2, h - botStart + 2));
                }
            }
            else
            {
                DrawBiasedCoverImage(cg, src, heroArtRect, 0, -0.65f);
                using (SolidBrush veil = new SolidBrush(Color.FromArgb(165, Theme.Bg)))
                    cg.FillRectangle(veil, heroArtRect);
                int stripW = Math.Min(w, 1400);
                int stripX = (w - stripW) / 2;
                Rectangle stripRect = new Rectangle(stripX, 0, stripW, h);
                DrawBiasedCoverImage(cg, src, stripRect, 0, -0.65f);

                cg.PixelOffsetMode = PixelOffsetMode.Half;
                int edgeW = Math.Max(24, (int)(stripW * 0.15f));
                using (LinearGradientBrush leftFade = new LinearGradientBrush(
                    new Point(stripX - 1, 0), new Point(stripX + edgeW, 0),
                    Color.FromArgb(155, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)))
                {
                    leftFade.WrapMode = WrapMode.TileFlipXY;
                    cg.FillRectangle(leftFade, new Rectangle(stripX - 1, -1, edgeW + 2, h + 2));
                }
                using (LinearGradientBrush rightFade = new LinearGradientBrush(
                    new Point(stripX + stripW - edgeW, 0), new Point(stripX + stripW + 1, 0),
                    Color.FromArgb(0, 0, 0, 0), Color.FromArgb(155, 0, 0, 0)))
                {
                    rightFade.WrapMode = WrapMode.TileFlipXY;
                    cg.FillRectangle(rightFade, new Rectangle(stripX + stripW - edgeW, -1, edgeW + 2, h + 2));
                }
                int topH = Math.Max(24, (int)(h * 0.30f));
                using (LinearGradientBrush topScrim = new LinearGradientBrush(
                    new Point(0, -1), new Point(0, topH),
                    Color.FromArgb(72, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)))
                {
                    topScrim.WrapMode = WrapMode.TileFlipXY;
                    cg.FillRectangle(topScrim, new Rectangle(-1, 0, w + 2, topH));
                }
                int botStart = (int)(h * 0.56f);
                using (LinearGradientBrush botScrim = new LinearGradientBrush(
                    new Point(0, botStart), new Point(0, h + 1),
                    Color.FromArgb(0, Theme.Bg), Theme.Bg))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Positions = new float[] { 0f, 0.58f, 1f };
                    cb.Colors = new Color[] { Color.FromArgb(0, Theme.Bg), Color.FromArgb(190, Theme.Bg), Theme.Bg };
                    botScrim.InterpolationColors = cb;
                    botScrim.WrapMode = WrapMode.TileFlipXY;
                    cg.FillRectangle(botScrim, new Rectangle(-1, botStart, w + 2, h - botStart + 2));
                }
            }
        }
        cachedHeroStrip = bmp;
        cachedHeroSrc = src;
        cachedHeroW = w;
        cachedHeroH = h;
        cachedHeroBg = bgArgb;
        cachedHeroSquare = square;
        return bmp;
    }

    Bitmap GetOrBuildAboutPhoto(Bitmap src, int w, int h, int rad)
    {
        int bgArgb = Theme.Bg.ToArgb();
        if (cachedAboutStrip != null && ReferenceEquals(cachedAboutSrc, src) &&
            cachedAboutW == w && cachedAboutH == h && cachedAboutRad == rad && cachedAboutBg == bgArgb)
            return cachedAboutStrip;

        if (cachedAboutStrip != null) { ArtLoader.EnqueueDispose(cachedAboutStrip); cachedAboutStrip = null; }
        Bitmap bmp = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppPArgb);
        using (Graphics cg = Graphics.FromImage(bmp))
        {
            cg.SmoothingMode = SmoothingMode.AntiAlias;
            cg.Clear(Color.Transparent);
            Rectangle localRect = new Rectangle(0, 0, Math.Max(1, w), Math.Max(1, h));
            DrawBiasedCoverImage(cg, src, localRect, rad, -0.38f);
            using (GraphicsPath gp = Gfx.Round(localRect, rad))
            {
                cg.SetClip(gp, CombineMode.Intersect);
                cg.PixelOffsetMode = PixelOffsetMode.Half;
                Color scrimBase = Theme.Bg;
                int scrimTop = (int)(h * 0.34f);
                using (LinearGradientBrush scrim = new LinearGradientBrush(
                    new Point(0, scrimTop), new Point(0, h + 1),
                    Color.FromArgb(0, scrimBase), Color.FromArgb(245, scrimBase)))
                {
                    ColorBlend cb = new ColorBlend(3);
                    cb.Positions = new float[] { 0f, 0.45f, 1f };
                    cb.Colors = new Color[]
                    {
                        Color.FromArgb(0, scrimBase),
                        Color.FromArgb(196, scrimBase),
                        Color.FromArgb(245, scrimBase)
                    };
                    scrim.InterpolationColors = cb;
                    scrim.WrapMode = WrapMode.TileFlipXY;
                    cg.FillRectangle(scrim, new Rectangle(-1, scrimTop, w + 2, h - scrimTop + 2));
                }
            }
        }
        cachedAboutStrip = bmp;
        cachedAboutSrc = src;
        cachedAboutW = w;
        cachedAboutH = h;
        cachedAboutRad = rad;
        cachedAboutBg = bgArgb;
        return bmp;
    }

    // 1:1 port of Metrolist ArtistScreen.kt Header & Search Artist Card
    void DrawBanner(Graphics g, Row r, int i, int y)
    {
        float ha = i < rowHover.Length ? rowHover[i] : 0f;
        int bw = BarW();
        Bitmap img = r.ImgKey != null ? (r.Hero ? ArtLoader.GetHero(r.ImgKey) : ArtLoader.GetThumb(r.ImgKey)) : null;

        if (r.Hero)
        {
            if (r.HeroSubscribed != artistSubscribed)
            {
                artistSubscribed = r.HeroSubscribed;
                UpdateTimer();
            }
            float s = GetArtistScale();
            int btnH = GetHeroActionHeight();
            int imgH = GetHeroImageHeight();
            int detailsY = y + imgH;
            int colW = Math.Max(Dimensions.Dp(220), Math.Min(Width - bw, Dimensions.Dp(1400)));
            int colX = (Width - bw - colW) / 2;
            bool isWide = Width >= Dimensions.Dp(960);
            bool isMedium = Width >= Dimensions.Dp(600) && !isWide;
            bool compact = !isWide && !isMedium;
            int padH = isWide ? Dimensions.Dp(32) : Dimensions.Dp(20);
            int padV = isWide ? Dimensions.Dp(24) : Dimensions.Dp(16);
            int innerX = colX + padH;
            int innerW = Math.Max(140, colW - padH * 2);
            int curY = detailsY + padV;
            double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;

            Font titleFont = isWide ? HeroWideFont : (isMedium ? HeroMedFont : HeroCompactFont);
            int titleH = MeasureHeroTitleHeight(r.Head, Width);
            if (r.IsHeroLoading && string.IsNullOrEmpty(r.Head))
            {
                sawShimmer = true;
                Shimmer(g, new Rectangle(innerX, curY + (int)(titleH * 0.2f), (int)(innerW * 0.60f), Math.Max(14, (int)(titleH * 0.6f))), 6, ph, 0);
            }
            else
            {
                string titleText = r.Head ?? "";
                int titleLineH = isWide ? Dimensions.Dp(34) : (isMedium ? Dimensions.Dp(28) : Dimensions.Dp(25));
                List<string> titleLines = (cachedHeroTitleLines != null && cachedHeroTitleW == Width && string.Equals(cachedHeroTitle, r.Head, StringComparison.Ordinal))
                    ? cachedHeroTitleLines
                    : WrapAlbumTextLines(titleText, titleFont, innerW);
                if (titleLines.Count == 0 && titleText.Length > 0)
                {
                    titleLines = new List<string>();
                    titleLines.Add(titleText);
                }
                int shownTitle = Math.Min(2, titleLines.Count);
                for (int ti = 0; ti < shownTitle; ti++)
                {
                    string tl = titleLines[ti];
                    if (titleLines.Count > 2 && ti == shownTitle - 1)
                    {
                        while (tl.Length > 0 && Txt.MeasureExact(tl + "...", titleFont) > innerW)
                            tl = tl.Substring(0, tl.Length - 1).TrimEnd();
                        tl = tl + "...";
                    }
                    Txt.DrawExact(g, tl, titleFont, Theme.Text, new RectangleF(innerX, curY + ti * titleLineH, innerW, titleLineH), 0);
                }
            }
            curY += titleH;

            int statLineH = compact ? Dimensions.Dp(18) : Dimensions.Dp(20);
            Font statFont = compact ? Theme.Small : Theme.Body;
            if (r.IsHeroLoading)
            {
                sawShimmer = true;
                int sOff = Dimensions.Dp(3);
                int sH = Dimensions.Dp(11);
                int sRad = Dimensions.Dp(4);
                Shimmer(g, new Rectangle(innerX, curY + sOff, (int)(innerW * 0.40f), sH), sRad, ph, 1);
                Shimmer(g, new Rectangle(innerX, curY + statLineH + sOff, (int)(innerW * 0.55f), sH), sRad, ph, 2);
                curY += statLineH * 2;
            }
            else
            {
                if (!string.IsNullOrEmpty(r.AboutSubs))
                {
                    Txt.DrawExact(g, r.AboutSubs, statFont, Theme.Muted, new RectangleF(innerX, curY, innerW, statLineH), 0);
                    curY += statLineH;
                }
                if (!string.IsNullOrEmpty(r.AboutAudience))
                {
                    Txt.DrawExact(g, r.AboutAudience, statFont, Theme.Muted, new RectangleF(innerX, curY, innerW, statLineH), 0);
                    curY += statLineH;
                }
            }

            curY += compact ? Dimensions.Dp(12) : Dimensions.Dp(16);

            bool inlineMore = !compact && HeroMenuClicked != null;
            int groupAvailW = Math.Max(140, innerW - (inlineMore ? (btnH + 8) : 0));
            string subLabel = artistSubscribed ? "Subscribed" : "Subscribe";
            int subLabelW = (int)Math.Ceiling(Txt.Measure(subLabel, Theme.SmallBold));
            int radLabelW = (int)Math.Ceiling(Txt.Measure("Radio", Theme.SmallBold));
            ArtistActionMetrics m = ComputeArtistActionWidths(groupAvailW, subLabelW, radLabelW, true, s);

            if (r.IsHeroLoading)
            {
                sawShimmer = true;
                int sx = innerX;
                int connRad = Math.Max(6, (int)(8f * s));
                Shimmer(g, new Rectangle(sx, curY, m.SubscribeWidth, btnH), btnH / 2, ph, 3);
                sx += m.SubscribeWidth + m.Spacing + m.Separation + m.Spacing;
                Shimmer(g, new Rectangle(sx, curY, m.RadioWidth, btnH), connRad, ph, 4);
                sx += m.RadioWidth + m.Spacing;
                Shimmer(g, new Rectangle(sx, curY, m.ShuffleWidth, btnH), connRad, ph, 5);
                sx += m.ShuffleWidth + m.Spacing;
                Shimmer(g, new Rectangle(sx, curY, m.PlayWidth, btnH), connRad, ph, 6);
                if (inlineMore)
                {
                    Shimmer(g, new Rectangle(innerX + groupAvailW + 8, curY, btnH, btnH), btnH / 2, ph, 7);
                    heroMoreRect = Rectangle.Empty;
                }
                heroActionRectsF[0] = RectangleF.Empty;
                heroActionRectsF[1] = RectangleF.Empty;
                heroActionRectsF[2] = RectangleF.Empty;
                heroActionRectsF[3] = RectangleF.Empty;
                heroSubRect = Rectangle.Empty;
                heroRadioRect = Rectangle.Empty;
                heroShuffleRect = Rectangle.Empty;
                heroPlayRect = Rectangle.Empty;
                heroUnblockRect = Rectangle.Empty;
                return;
            }

            ComputeArtistActionPressRects(m, (float)innerX, (float)curY, (float)btnH, heroActionPress, s,
                out heroActionRectsF[0], out heroActionRectsF[1], out heroActionRectsF[2], out heroActionRectsF[3]);
            heroSubRect = Rectangle.Round(heroActionRectsF[0]);
            heroRadioRect = Rectangle.Round(heroActionRectsF[1]);
            heroShuffleRect = Rectangle.Round(heroActionRectsF[2]);
            heroPlayRect = Rectangle.Round(heroActionRectsF[3]);

            Color subFill = Util.Lerp(Theme.SecondaryContainer, Theme.Accent, heroSubColorAnim);
            Color subFg = Util.Lerp(Theme.OnSecondaryContainer, Theme.OnAccent, heroSubColorAnim);
            M3Buttons.DrawConnectedSegment(g, heroActionRectsF[0], heroActionCornerL[0], heroActionCornerR[0],
                subFill, subFg, heroActionHover[0], heroActionPress[0], true, null, false, 0f, subLabel, Theme.SmallBold);

            float radShufIco = Dimensions.DpF(16.5f);
            float playIco = Dimensions.DpF(20f);

            M3Buttons.DrawConnectedSegment(g, heroActionRectsF[1], heroActionCornerL[1], heroActionCornerR[1],
                Theme.SecondaryContainer, Theme.OnSecondaryContainer, heroActionHover[1], heroActionPress[1], true,
                IK.Radio, false, radShufIco, m.LabelRadio ? "Radio" : null, Theme.SmallBold);

            M3Buttons.DrawConnectedSegment(g, heroActionRectsF[2], heroActionCornerL[2], heroActionCornerR[2],
                Theme.SecondaryContainer, Theme.OnSecondaryContainer, heroActionHover[2], heroActionPress[2], true,
                IK.Shuffle, false, radShufIco, null, null);

            M3Buttons.DrawConnectedSegment(g, heroActionRectsF[3], heroActionCornerL[3], heroActionCornerR[3],
                Theme.Accent, Theme.OnAccent, heroActionHover[3], heroActionPress[3], true,
                IK.Play, false, playIco, null, null);

            Point mouse = frameMouse;
            if (inlineMore)
            {
                heroMoreRect = new Rectangle(innerX + groupAvailW + 8, curY, btnH, btnH);
                bool hotMore = heroMoreRect.Contains(mouse);
                M3Buttons.DrawIconButton(g, heroMoreRect, IK.More, false,
                    Theme.SecondaryContainer, Theme.OnSecondaryContainer, Color.Transparent, -1f, hotMore ? 1f : 0f, 0f, true, radShufIco);
            }
            else if (!compact)
            {
                heroMoreRect = Rectangle.Empty;
            }

            if (r.HeroBlocked)
            {
                curY += btnH + 8;
                int ubPad = isWide ? 18 : 12;
                int ubW = (int)Math.Ceiling(Txt.Measure("Unblock", Theme.SmallBold)) + ubPad * 2 + 22;
                heroUnblockRect = new Rectangle(innerX, curY, ubW, btnH);
                bool hotUb = heroUnblockRect.Contains(mouse);
                M3Buttons.DrawButton(g, heroUnblockRect, "Unblock", Theme.SmallBold, IK.Block, false,
                    Theme.Container, Theme.OnContainer, Color.Transparent, btnH * 0.5f, 16f, hotUb ? 1f : 0f, 0f, true, false);
            }
            else
            {
                heroUnblockRect = Rectangle.Empty;
            }
            return;
        }

        // Search Artist Card
        Rectangle rc = new Rectangle(12, y + 4, Math.Max(100, Width - 24 - bw), BannerH - 8);
        if (ha > 0.01f)
        {
            using (GraphicsPath gp = Gfx.Round(rc, 12))
            using (SolidBrush hb = new SolidBrush(Util.Lerp(Theme.Bg, Theme.SurfaceHigh, ha * 0.65f)))
                g.FillPath(hb, gp);
        }
        float tx;
        if (ArtLoader.DisableImages)
        {
            tx = rc.X + 20;
        }
        else
        {
            int avs = Dimensions.Dp(108);
            Rectangle av = new Rectangle(rc.X + 16, rc.Y + (rc.Height - avs) / 2, avs, avs);
            if (img != null)
            {
                Gfx.DrawRoundImage(g, img, av, Theme.RPill);
            }
            else if (r.ImgPending || (!string.IsNullOrEmpty(r.ImgKey) && ArtLoader.IsLoading(r.ImgKey)))
            {
                sawShimmer = true;
                double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                Shimmer(g, av, Theme.RPill, ph, i);
            }
            else
            {
                DrawArtistPlaceholderCircle(g, av);
            }
            if (ha > 0.05f)
            {
                using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(28 * ha), 255, 255, 255)))
                    Gfx.FillRoundF(g, new RectangleF(av.X - 0.35f, av.Y - 0.35f, av.Width + 0.7f, av.Height + 0.7f), Theme.RPill, sb);
            }
            tx = av.Right + 22;
        }
        float tw = Math.Max(40, rc.Right - tx - 20);
        float ty = rc.Y + (rc.Height - Dimensions.Dp(74)) / 2f;

        float nW = Txt.Measure(r.Head ?? "", BannerFont);
        Txt.Draw(g, r.Head, BannerFont, Theme.Text, new RectangleF(tx, ty, Math.Min(tw, nW + 8), Dimensions.Dp(36)), 0);

        if (r.Verified)
        {
            float bx = tx + Math.Min(tw - 28, nW + 10);
            float by = ty + Dimensions.Dp(8);
            RectangleF badgeBg = new RectangleF(bx, by, 18, 18);
            using (SolidBrush bgb = new SolidBrush(Color.FromArgb(45, Theme.Text)))
                g.FillEllipse(bgb, badgeBg);
            Ico.Draw(g, IK.Note, new RectangleF(bx + 2, by + 2, 14, 14), Theme.Text);
        }

        string sText = r.Sub ?? "";
        if (r.Verified && !sText.StartsWith("Official Artist", StringComparison.OrdinalIgnoreCase))
        {
            string cleanSub = sText.StartsWith("Artist", StringComparison.OrdinalIgnoreCase) ? sText.Substring(6).TrimStart(' ', '\u00B7', '\u2022') : sText;
            cleanSub = cleanSub.Trim(' ', '\u00B7', '\u2022');
            sText = string.IsNullOrEmpty(cleanSub) ? "Official Artist Channel" : "Official Artist  \u00B7  " + cleanSub;
        }
        Txt.Draw(g, sText, Theme.Body, Theme.Muted, new RectangleF(tx, ty + Dimensions.Dp(38), tw, Dimensions.Dp(22)), 0);

        if (r.Link)
        {
            Txt.Draw(g, "View artist  \u203A", Theme.BodyBold, Util.Lerp(Theme.Muted, Theme.Text, ha), new RectangleF(tx, ty + Dimensions.Dp(60), tw, Dimensions.Dp(22)), 0);
        }
    }

    void DrawArtistLoadingSkeleton(Graphics g, Row r, int i, int y)
    {
        sawShimmer = true;
        double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
        int bw = BarW();
        int colW = Math.Max(Dimensions.Dp(220), Math.Min(Width - bw, Dimensions.Dp(1400)));
        int colX = (Width - bw - colW) / 2;
        bool isWide = Width >= Dimensions.Dp(960);
        bool isSpacious = Width >= Dimensions.Dp(600);
        int padH = isWide ? Dimensions.Dp(24) : Dimensions.Dp(16);
        int innerX = colX + padH;
        int innerW = Math.Max(140, colW - padH * 2);
        int imageSize = isSpacious ? Dimensions.Dp(180) : Dimensions.Dp(135);
        int cardPad = Dimensions.Dp(16);
        int cardRad = Dimensions.Dp(28);
        int artRad = Dimensions.Dp(isSpacious ? 12 : 6);
        int playH = Dimensions.Dp(32);
        int playW = isSpacious ? Dimensions.Dp(84) : Dimensions.Dp(76);

        int curY = y + Dimensions.Dp(10);
        Txt.Draw(g, "Latest release", NavTitleFont, Theme.Accent, new RectangleF(innerX, curY, innerW, Dimensions.Dp(24)), 0);
        curY += Dimensions.Dp(30);

        Rectangle cardRect = new Rectangle(innerX, curY, innerW, imageSize + cardPad * 2);
        using (GraphicsPath gp = Gfx.Round(cardRect, cardRad))
        using (SolidBrush sb = new SolidBrush(Theme.SurfaceContainer))
            g.FillPath(sb, gp);

        Rectangle artRect = new Rectangle(cardRect.X + cardPad, cardRect.Y + cardPad, imageSize, imageSize);
        Shimmer(g, artRect, artRad, ph, 0);

        int infoX = artRect.Right + cardPad;
        int infoW = Math.Max(Dimensions.Dp(60), cardRect.Right - cardPad - infoX);
        int barRad = Dimensions.Dp(4);
        Shimmer(g, new Rectangle(infoX, artRect.Y + Dimensions.Dp(4), (int)(infoW * 0.72f), Dimensions.Dp(14)), barRad, ph, 1);
        Shimmer(g, new Rectangle(infoX, artRect.Y + Dimensions.Dp(26), (int)(infoW * 0.48f), Dimensions.Dp(11)), barRad, ph, 2);
        int playX = isWide ? infoX : Math.Max(infoX, cardRect.Right - cardPad - playW);
        Shimmer(g, new Rectangle(playX, artRect.Bottom - playH, Math.Min(infoW, playW), playH), playH / 2, ph, 3);

        curY = cardRect.Bottom + Dimensions.Dp(16);
        Txt.Draw(g, "Top tracks", NavTitleFont, Theme.Accent, new RectangleF(innerX, curY, innerW, Dimensions.Dp(24)), 0);
        curY += Dimensions.Dp(30);

        int rowH = SongRowComponent.RowHeight;
        int marginX = SongRowComponent.RowMarginX(false);
        int artPad = SongRowComponent.ArtPaddingX(false);
        int artSz = SongRowComponent.ArtSize;
        int sArtRad = SongRowComponent.ArtCornerRadius;
        int titleBarH = Dimensions.Dp(13);
        int subBarH = Dimensions.Dp(10);
        int dotSz = Dimensions.Dp(18);
        for (int k = 0; k < 5; k++)
        {
            int ry = curY + k * rowH;
            RectangleF rowRf = SongRowComponent.ComputeRowBounds(marginX, ry, Width, bw, rowH);
            Rectangle rowArt = new Rectangle(
                (int)Math.Round(rowRf.X) + artPad,
                (int)Math.Round(rowRf.Y + (rowRf.Height - artSz) * 0.5f),
                artSz, artSz);
            Rectangle moreR = SongRowComponent.ComputeMoreRect(rowRf, false);
            int tx = rowArt.Right + SongRowComponent.ArtToTextGap;
            RectangleF titleRf, subRf;
            SongRowComponent.ComputeTextLayout(rowRf, tx, moreR.Left - Dimensions.Dp(6), out titleRf, out subRf);
            int tBarW = Math.Max(Dimensions.Dp(60), (int)(titleRf.Width * 0.68f));
            int sBarW = Math.Max(Dimensions.Dp(44), (int)(subRf.Width * 0.45f));
            int tBarY = (int)Math.Round(titleRf.Y + (titleRf.Height - titleBarH) * 0.5f);
            int sBarY = (int)Math.Round(subRf.Y + (subRf.Height - subBarH) * 0.5f);
            Shimmer(g, rowArt, sArtRad, ph, k + 4);
            Shimmer(g, new Rectangle(tx, tBarY, tBarW, titleBarH), barRad, ph, k + 5);
            Shimmer(g, new Rectangle(tx, sBarY, sBarW, subBarH), barRad, ph, k + 6);
            Shimmer(g, new Rectangle(moreR.X + (moreR.Width - dotSz) / 2, moreR.Y + (moreR.Height - dotSz) / 2, dotSz, dotSz), dotSz / 2, ph, k + 7);
        }
    }

    void DrawLatestReleaseRow(Graphics g, Row r, int i, int y)
    {
        ShelfCard c = r.LatestCard;
        if (c == null) return;
        int bw = BarW();
        int colW = Math.Max(Dimensions.Dp(220), Math.Min(Width - bw, Dimensions.Dp(1400)));
        int colX = (Width - bw - colW) / 2;
        bool isWide = Width >= Dimensions.Dp(960);
        bool isSpacious = Width >= Dimensions.Dp(600);
        int padH = isWide ? Dimensions.Dp(24) : Dimensions.Dp(16);
        int innerX = colX + padH;
        int innerW = Math.Max(140, colW - padH * 2);
        int cardW = isWide ? innerW : Math.Min(innerW, 720);
        int imageSize = isSpacious ? Dimensions.Dp(180) : Dimensions.Dp(135);
        int cardPad = Dimensions.Dp(16);
        int cardRad = Dimensions.Dp(28);
        int artRad = Dimensions.Dp(isSpacious ? 12 : 6);
        int playH = Dimensions.Dp(32);
        int playW = Math.Min(Math.Max(60, cardW - (ArtLoader.DisableImages ? 0 : imageSize) - cardPad * 3), isSpacious ? Dimensions.Dp(84) : Dimensions.Dp(76));
        int playIco = Dimensions.Dp(16);

        int cardH = ArtLoader.DisableImages ? Dimensions.Dp(96) : (imageSize + cardPad * 2);
        Rectangle cardRect = new Rectangle(innerX, y + 4, cardW, cardH);
        r.LatestCardBounds = cardRect;
        Point mouse = frameMouse;
        bool hoverCard = cardRect.Contains(mouse);

        using (GraphicsPath gp = Gfx.Round(cardRect, cardRad))
        using (SolidBrush sb = new SolidBrush(hoverCard ? Theme.SurfaceContainerHigh : Theme.SurfaceContainer))
            g.FillPath(sb, gp);

        int infoX = cardRect.X + cardPad;
        int infoTop = cardRect.Y + cardPad;
        int infoBot = cardRect.Bottom - cardPad;
        if (!ArtLoader.DisableImages)
        {
            Rectangle artRect = new Rectangle(cardRect.X + cardPad, cardRect.Y + cardPad, imageSize, imageSize);
            Bitmap img = !string.IsNullOrEmpty(c.ImgKey) ? ArtLoader.GetThumb(c.ImgKey) : null;
            if (img != null)
            {
                Gfx.DrawRoundImage(g, img, artRect, artRad);
            }
            else if (c.ImgPending || (!string.IsNullOrEmpty(c.ImgKey) && ArtLoader.IsLoading(c.ImgKey)))
            {
                sawShimmer = true;
                double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                Shimmer(g, artRect, artRad, ph, i);
            }
            else
            {
                using (GraphicsPath gp = Gfx.Round(artRect, artRad))
                using (SolidBrush sb = new SolidBrush(Theme.SurfaceTop))
                    g.FillPath(sb, gp);
                float discSz = isSpacious ? 34f : 26f;
                Ico.Draw(g, IK.Disc, new RectangleF(artRect.X + (imageSize - discSz) * 0.5f, artRect.Y + (imageSize - discSz) * 0.5f, discSz, discSz), Theme.Muted);
            }
            infoX = artRect.Right + cardPad;
            infoTop = artRect.Y + 1;
            infoBot = artRect.Bottom;
        }

        int infoW = Math.Max(60, cardRect.Right - cardPad - infoX - (ArtLoader.DisableImages ? (playW + Dimensions.Dp(12)) : 0));
        Font tf = isSpacious ? LatestTitleWideFont : LatestTitleCompactFont;
        string titleText = c.Title ?? "";
        int titleLineH = isSpacious ? Dimensions.Dp(24) : Dimensions.Dp(21);
        List<string> titleLines = WrapAlbumTextLines(titleText, tf, infoW);
        if (titleLines.Count == 0 && titleText.Length > 0) titleLines.Add(titleText);
        int shownTitle = Math.Min(2, titleLines.Count);
        int titleY = infoTop;
        for (int ti = 0; ti < shownTitle; ti++)
        {
            string tl = titleLines[ti];
            if (titleLines.Count > 2 && ti == shownTitle - 1)
            {
                while (tl.Length > 0 && Txt.MeasureExact(tl + "...", tf) > infoW)
                    tl = tl.Substring(0, tl.Length - 1).TrimEnd();
                tl = tl + "...";
            }
            Txt.DrawExact(g, tl, tf, Theme.Text, new RectangleF(infoX, titleY + ti * titleLineH, infoW, titleLineH), 0);
        }
        int subY = titleY + Math.Max(1, shownTitle) * titleLineH + Dimensions.Dp(4);
        if (!string.IsNullOrEmpty(c.Sub))
            Txt.DrawExact(g, c.Sub, Theme.Body, Theme.Muted, new RectangleF(infoX, subY, infoW, Dimensions.Dp(20)), 0);

        int playX = (!ArtLoader.DisableImages && isWide) ? infoX : (cardRect.Right - cardPad - playW);
        int playY = ArtLoader.DisableImages ? (cardRect.Y + (cardRect.Height - playH) / 2) : (infoBot - playH);
        Rectangle playRect = new Rectangle(playX, playY, playW, playH);
        r.LatestPlayBounds = playRect;
        bool hotPlay = playRect.Contains(mouse);
        using (GraphicsPath gp = Gfx.Round(playRect, playH / 2))
        using (SolidBrush sb = new SolidBrush(hotPlay ? Theme.Hover(Theme.Accent, Theme.OnAccent, 0.14f) : Theme.Accent))
            g.FillPath(sb, gp);
        Ico.Draw(g, IK.Play, new RectangleF(playRect.X + Dimensions.Dp(12), playRect.Y + (playH - playIco) * 0.5f, playIco, playIco), Theme.OnAccent);
        Txt.Draw(g, "Play", Theme.SmallBold, Theme.OnAccent, new RectangleF(playRect.X + Dimensions.Dp(12) + playIco + Dimensions.Dp(4), playRect.Y, Math.Max(Dimensions.Dp(20), playRect.Width - (Dimensions.Dp(16) + playIco)), playH), 0);
    }

    // 1:1 port of ArtistScreen.kt ArtistAboutCard & ArtistAboutCardText
    void DrawAboutRow(Graphics g, Row r, int i, int y)
    {
        int bw = BarW();
        int innerX = Dimensions.Dp(16);
        int innerW = Math.Max(140, Width - bw - innerX * 2);

        Txt.Draw(g, "About", NavTitleFont, Theme.Text, new RectangleF(innerX, y + Dimensions.Dp(10), innerW, Dimensions.Dp(24)), 0);

        int cardW = innerW;
        bool hasPhoto = !ArtLoader.DisableImages && !string.IsNullOrEmpty(r.AboutImageKey);
        int cardH = hasPhoto ? Dimensions.Dp(420) : Dimensions.Dp(136);
        int cardRad = Dimensions.Dp(28);
        int padH = Dimensions.Dp(28);
        int padV = Dimensions.Dp(24);
        int arrowSz = Dimensions.Dp(28);
        Rectangle cardRect = new Rectangle(innerX, y + Dimensions.Dp(46), cardW, cardH);
        r.AboutCardBounds = cardRect;

        Point mouse = frameMouse;
        bool hotCard = cardRect.Contains(mouse);

        Bitmap photo = hasPhoto ? (ArtLoader.GetBanner(r.AboutImageKey) ?? ArtLoader.GetHero(r.AboutImageKey)) : null;
        bool onPhoto = photo != null;
        if (onPhoto)
        {
            Bitmap cachedPhoto = GetOrBuildAboutPhoto(photo, cardW, cardH, cardRad);
            g.DrawImageUnscaled(cachedPhoto, cardRect.X, cardRect.Y);
            if (hotCard)
            {
                using (GraphicsPath gp = Gfx.Round(cardRect, cardRad))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(20, Theme.Text)))
                    g.FillPath(hb, gp);
            }
        }
        else
        {
            using (GraphicsPath gp = Gfx.Round(cardRect, cardRad))
            using (SolidBrush sb = new SolidBrush(hotCard ? Theme.SurfaceContainerHigh : Theme.SurfaceContainer))
                g.FillPath(sb, gp);
        }

        Color fgMain = Theme.Text;
        Color fgSub = Color.FromArgb(235, Theme.Text);
        Color fgBio = Theme.Muted;

        int textW = Math.Max(100, cardRect.Width - padH * 2 - arrowSz - 16);
        int textX = cardRect.X + padH;

        string artistTitle = r.Head ?? "";
        string statLine = !string.IsNullOrEmpty(r.AboutAudience) ? r.AboutAudience
                        : (!string.IsNullOrEmpty(r.AboutSubs) ? r.AboutSubs : (r.AboutViewCount ?? ""));
        string bio = (r.AboutBio ?? "").Trim();

        Font nameFont = AboutNameFont;
        int titleH = 0;
        if (!string.IsNullOrEmpty(artistTitle))
        {
            titleH = Math.Min(nameFont.Height * 2 + 4, Math.Max(nameFont.Height, (int)Math.Ceiling(g.MeasureString(artistTitle, nameFont, textW).Height)));
        }
        int statH = !string.IsNullOrEmpty(statLine) ? Dimensions.Dp(20) : 0;
        int bioH = 0;
        if (bio.Length > 0)
        {
            int maxLines = 4;
            int bioLineH = Dimensions.Dp(18);
            bioH = Math.Min(maxLines * bioLineH, Math.Max(bioLineH, (int)Math.Ceiling(g.MeasureString(bio, Theme.Small, textW).Height)));
        }

        int totalStackH = titleH + (statH > 0 ? (titleH > 0 ? 4 : 0) + statH : 0) + (bioH > 0 ? ((titleH > 0 || statH > 0) ? 6 : 0) + bioH : 0);
        int curY = cardRect.Bottom - padV - totalStackH;

        if (titleH > 0)
        {
            using (StringFormat sf = new StringFormat())
            using (SolidBrush tb = new SolidBrush(fgMain))
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(artistTitle, nameFont, tb, new RectangleF(textX, curY, textW, titleH + 4), sf);
            }
            curY += titleH + 4;
        }
        if (statH > 0)
        {
            Txt.Draw(g, statLine, Theme.SmallBold, fgSub, new RectangleF(textX, curY, textW, statH), 0);
            curY += statH + 6;
        }
        if (bioH > 0)
        {
            RectangleF bioRect = new RectangleF(textX, curY, textW, bioH + 2);
            using (StringFormat sf = new StringFormat())
            using (SolidBrush bb = new SolidBrush(fgBio))
            {
                sf.Trimming = StringTrimming.EllipsisWord;
                g.DrawString(bio, Theme.Small, bb, bioRect, sf);
            }
        }

        Ico.Draw(g, IK.ArrowRight, new RectangleF(cardRect.Right - padH - arrowSz, cardRect.Bottom - padV - arrowSz, arrowSz, arrowSz), fgMain);
    }
}
