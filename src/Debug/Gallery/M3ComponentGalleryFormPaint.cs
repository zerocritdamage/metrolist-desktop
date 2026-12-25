using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

partial class M3ComponentGalleryForm
{
    static string HexOf(Color c)
    {
        return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
    }

    void DrawSwatch(Graphics g, Rectangle r, string label, Color fill, Color fg)
    {
        using (SolidBrush b = new SolidBrush(fill))
            Gfx.FillRoundF(g, r, Dimensions.DpF(10f), b);
        using (Pen p = new Pen(Color.FromArgb(45, Theme.OutlineVariant), 1f))
        using (GraphicsPath gp = Gfx.RoundF(r, Dimensions.DpF(10f)))
            g.DrawPath(p, gp);
        int pad = Dimensions.Dp(7);
        Txt.Draw(g, label, Theme.SmallBold, fg, new RectangleF(r.X + pad, r.Y + Dimensions.Dp(5), r.Width - pad * 2, Dimensions.Dp(15)), 0);
        Txt.DrawExact(g, HexOf(fill), Theme.LabelSmall, fg, new RectangleF(r.X + pad, r.Y + Dimensions.Dp(20), r.Width - pad * 2, Dimensions.Dp(13)), 0);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        g.Clear(Theme.Bg);
        hitRects.Clear();

        int padX = Dimensions.Dp(12);
        int hdrH = Dimensions.Dp(34);
        headerRect = new Rectangle(0, 0, Width, hdrH);
        int contentW = Math.Max(120, Width - padX * 2);

        GraphicsState bodySt = g.Save();
        g.SetClip(new Rectangle(0, hdrH, Width, Math.Max(1, Height - hdrH)));

        int y0 = hdrH + Dimensions.Dp(10);
        int y = y0 - scrollY;
        int gap = Dimensions.Dp(6);

        // 1. Active M3 Color Tokens
        Txt.DrawExact(g, "Active M3 Color Tokens", Theme.LabelSmall, Theme.Accent, new RectangleF(padX, y, contentW, Dimensions.Dp(16)), 0);
        y += Dimensions.Dp(18);
        int swW = (contentW - gap) / 2;
        int swH = Dimensions.Dp(36);
        DrawSwatch(g, new Rectangle(padX, y, swW, swH), "Accent / Primary", Theme.Accent, Theme.OnAccent);
        DrawSwatch(g, new Rectangle(padX + swW + gap, y, swW, swH), "PrimaryContainer", Theme.PrimaryContainer, Theme.OnPrimaryContainer);
        y += swH + gap;
        DrawSwatch(g, new Rectangle(padX, y, swW, swH), "SecondaryContainer", Theme.SecondaryContainer, Theme.OnSecondaryContainer);
        DrawSwatch(g, new Rectangle(padX + swW + gap, y, swW, swH), "SurfaceContainerHigh", Theme.SurfaceContainerHigh, Theme.Text);
        y += swH + Dimensions.Dp(12);

        // 2. M3 Buttons, Split Button, Icon Buttons & FABs
        Txt.DrawExact(g, "M3 Buttons, Split, Icons & FABs (6B - Clicks: " + clickCount + ")", Theme.LabelSmall, Theme.Accent,
            new RectangleF(padX, y, contentW, Dimensions.Dp(16)), 0);
        y += Dimensions.Dp(18);

        int btn4W = (contentW - gap * 3) / 4;
        int btnH = Dimensions.Dp(34);
        string[] bLabels = new string[] { "Filled", "Tonal", "Outlined", "Text" };
        M3ButtonStyle[] bStyles = new M3ButtonStyle[] { M3ButtonStyle.Filled, M3ButtonStyle.Tonal, M3ButtonStyle.Outlined, M3ButtonStyle.Text };
        for (int bi = 0; bi < 4; bi++)
        {
            string k = "btn:" + bi;
            Rectangle br = new Rectangle(padX + bi * (btn4W + gap), y, bi == 3 ? (contentW - 3 * (btn4W + gap)) : btn4W, btnH);
            hitRects[k] = br;
            M3Buttons.DrawButton(g, br, bLabels[bi], Theme.SmallBold, null, false, bStyles[bi], HoverAmt(k), PressAmt(k), true);
        }
        y += btnH + Dimensions.Dp(8);

        // Split Button + 4 M3 Icon Buttons row
        int spGap = Math.Max(2, (int)Math.Round(M3Buttons.ConnectedGapPx()));
        int spH = Dimensions.Dp(36);
        int spLeadW = Dimensions.Dp(96);
        int spTrailW = Dimensions.Dp(34);
        Rectangle spLead = new Rectangle(padX, y, spLeadW, spH);
        Rectangle spTrail = new Rectangle(spLead.Right + spGap, y, spTrailW, spH);
        hitRects["split:lead"] = spLead;
        hitRects["split:trail"] = spTrail;
        M3Buttons.DrawSplitButton(g, spLead, spTrail, "Play", Theme.SmallBold, IK.Play, true, IK.Down, splitDeg,
            M3ButtonStyle.Filled, HoverAmt("split:lead"), PressAmt("split:lead"), HoverAmt("split:trail"), PressAmt("split:trail"), true);

        int icoSzBtn = Dimensions.Dp(36);
        int icoSpacing = Dimensions.Dp(6);
        int icoStartX = padX + contentW - (icoSzBtn * 4 + icoSpacing * 3);
        M3IconButtonStyle[] iStyles = new M3IconButtonStyle[] { M3IconButtonStyle.Filled, M3IconButtonStyle.Tonal, M3IconButtonStyle.Outlined, M3IconButtonStyle.Standard };
        IK[] iKinds = new IK[] { IK.HeartFill, IK.Shuffle, IK.Pin, IK.More };
        for (int ii = 0; ii < 4; ii++)
        {
            string k = "ico:" + ii;
            Rectangle ir = new Rectangle(icoStartX + ii * (icoSzBtn + icoSpacing), y, icoSzBtn, icoSzBtn);
            hitRects[k] = ir;
            M3Buttons.DrawIconButton(g, ir, iKinds[ii], ii == 0 && iconToggleState[0], iStyles[ii], iconToggleState[ii], HoverAmt(k), PressAmt(k), true, Dimensions.DpF(18f));
        }
        y += spH + Dimensions.Dp(8);

        // Connected Button Group row (4 segments with 2dp gap and neighbor press expansion)
        int connGap = (int)Math.Round(M3Buttons.ConnectedGapPx());
        int connBaseW = (contentW - connGap * 3) / 4;
        int connH = Dimensions.Dp(36);
        M3Buttons.ComputeConnectedSegmentRects(padX, y, connBaseW, connH, 4, connGap, connSegPress, Dimensions.DpF(10f), connRectsF);
        float cOuter = connH * 0.5f;
        float cInner = M3Buttons.ConnectedInnerRadiusPx(connH);
        for (int ci = 0; ci < 4; ci++)
        {
            string k = "conn:" + ci;
            hitRects[k] = Rectangle.Round(connRectsF[ci]);
            M3SegmentPosition pos = ci == 0 ? M3SegmentPosition.Leading : (ci == 3 ? M3SegmentPosition.Trailing : M3SegmentPosition.Middle);
            Color cBg = connSegActive[ci] ? Theme.Accent : Theme.SecondaryContainer;
            Color cFg = connSegActive[ci] ? Theme.OnAccent : Theme.OnSecondaryContainer;
            M3Buttons.DrawConnectedSegment(g, connRectsF[ci], pos, cOuter, cInner,
                cBg, cFg, HoverAmt(k), connSegPress[ci], true, ConnIcons[ci], false, Dimensions.DpF(16f), ConnLabels[ci], Theme.LabelSmall);
        }
        y += connH + Dimensions.Dp(8);

        // FABs row: Small (40dp / 12dp), Regular (56dp / 16dp), Extended (50dp / 16dp)
        int fabRowH = M3Buttons.FabDimensionPx(M3FabSize.Regular);
        int smSize = M3Buttons.FabDimensionPx(M3FabSize.Small);
        int rgSize = fabRowH;
        int exH = Dimensions.Dp(50);
        int fabY = y;
        Rectangle fabSm = new Rectangle(padX, fabY + (fabRowH - smSize) / 2, smSize, smSize);
        Rectangle fabRg = new Rectangle(fabSm.Right + Dimensions.Dp(10), fabY, rgSize, rgSize);
        int exX = fabRg.Right + Dimensions.Dp(10);
        Rectangle fabEx = new Rectangle(exX, fabY + (fabRowH - exH) / 2, Math.Max(Dimensions.Dp(120), padX + contentW - exX), exH);
        hitRects["fab:sm"] = fabSm;
        hitRects["fab:rg"] = fabRg;
        hitRects["fab:ex"] = fabEx;
        M3ButtonColors fabPri = M3ButtonColors.ResolveFab(false);
        M3ButtonColors fabSec = M3ButtonColors.ResolveFab(true);
        M3Buttons.DrawFab(g, fabSm, M3FabSize.Small, IK.Mic, null, fabPri.Container, fabPri.Content, HoverAmt("fab:sm"), PressAmt("fab:sm"), true);
        M3Buttons.DrawFab(g, fabRg, M3FabSize.Regular, IK.Shuffle, null, fabPri.Container, fabPri.Content, HoverAmt("fab:rg"), PressAmt("fab:rg"), true);
        M3Buttons.DrawFab(g, fabEx, M3FabSize.Extended, IK.Add, "New playlist", fabSec.Container, fabSec.Content, HoverAmt("fab:ex"), PressAmt("fab:ex"), true);
        y += fabRowH + Dimensions.Dp(12);

        // 3. M3 Sliders & Progress Indicators
        int animBtnW = Dimensions.Dp(92);
        int animBtnH = Dimensions.Dp(22);
        Txt.DrawExact(g, "M3 Sliders & Progress Indicators (6C)", Theme.LabelSmall, Theme.Accent,
            new RectangleF(padX, y + Dimensions.Dp(3), Math.Max(60, contentW - animBtnW - gap), Dimensions.Dp(16)), 0);
        Rectangle animBtnRect = new Rectangle(padX + contentW - animBtnW, y, animBtnW, animBtnH);
        hitRects["slAnim"] = animBtnRect;
        M3Buttons.DrawButton(g, animBtnRect, galleryAnimate ? "Animate: ON" : "Animate: OFF",
            Theme.LabelSmall, null, false,
            galleryAnimate ? Theme.Accent : Theme.SecondaryContainer,
            galleryAnimate ? Theme.OnAccent : Theme.OnSecondaryContainer,
            Color.Transparent, -1f, 0f, HoverAmt("slAnim"), PressAmt("slAnim"), true, false);
        y += animBtnH + Dimensions.Dp(6);

        Rectangle rowCard = new Rectangle(padX, y, contentW, Dimensions.Dp(154));
        animSectionRect = rowCard;
        using (SolidBrush rb = new SolidBrush(Theme.SurfaceContainer))
            Gfx.FillRoundF(g, rowCard, Dimensions.DpF(12f), rb);

        int cardPad = Dimensions.Dp(10);
        int cardInnerW = rowCard.Width - cardPad * 2;
        int slCount = SliderStyleNames.Length;
        int slTabGap = (int)Math.Round(M3Buttons.ConnectedGapPx());
        int slTabW = (cardInnerW - slTabGap * Math.Max(0, slCount - 1)) / Math.Max(1, slCount);
        int slTabH = Dimensions.Dp(26);
        int slTabY = rowCard.Y + Dimensions.Dp(8);
        float slOutR = slTabH * 0.5f;
        float slInR = M3Buttons.ConnectedInnerRadiusPx(slTabH);
        for (int si = 0; si < slCount; si++)
        {
            string sk = "slStyle:" + si;
            int wItem = si == slCount - 1 ? (cardInnerW - (slCount - 1) * (slTabW + slTabGap)) : slTabW;
            Rectangle sr = new Rectangle(rowCard.X + cardPad + si * (slTabW + slTabGap), slTabY, wItem, slTabH);
            hitRects[sk] = sr;
            M3SegmentPosition sPos = slCount == 1 ? M3SegmentPosition.Single : (si == 0 ? M3SegmentPosition.Leading : (si == slCount - 1 ? M3SegmentPosition.Trailing : M3SegmentPosition.Middle));
            bool act = gallerySliderStyle == si;
            M3Buttons.DrawConnectedSegment(g, sr, sPos, slOutR, slInR,
                act ? Theme.Accent : Theme.SurfaceContainerHigh,
                act ? Theme.OnAccent : Theme.Text,
                HoverAmt(sk), PressAmt(sk), true, null, false, 0f, SliderStyleNames[si], Theme.LabelSmall);
        }

        int pctW = Dimensions.Dp(38);
        sliderTrackRect = new Rectangle(rowCard.X + cardPad, slTabY + slTabH + Dimensions.Dp(8), cardInnerW - pctW - Dimensions.Dp(6), Dimensions.Dp(28));
        M3Sliders.DrawPlaybackSlider(g, sliderTrackRect, sliderValue, Math.Min(1.0, sliderValue + 0.18),
            gallerySliderStyle == 1 ? M3SliderStyle.Wavy : M3SliderStyle.Default, galleryAnimate || draggingSlider, draggingSlider, animPhaseSec,
            Theme.Accent, Color.FromArgb(77, Theme.Accent));
        Txt.DrawExact(g, ((int)Math.Round(sliderValue * 100f)) + "%", Theme.LabelSmall, Theme.Muted,
            new RectangleF(sliderTrackRect.Right + Dimensions.Dp(6), sliderTrackRect.Y, pctW, sliderTrackRect.Height), 2);

        // Progress Indicators strip: Linear determinate / wavy / indeterminate (left) + Circular determinate / wavy / loading (right)
        int progTop = sliderTrackRect.Bottom + Dimensions.Dp(8);
        int ringSz = Dimensions.Dp(34);
        int ringGap = Dimensions.Dp(8);
        int ringsTotalW = ringSz * 3 + ringGap * 2;
        int linW = Math.Max(Dimensions.Dp(90), cardInnerW - ringsTotalW - Dimensions.Dp(14));
        int linX = rowCard.X + cardPad;
        int linRowH = Dimensions.Dp(14);
        float linTh = M3ProgressIndicators.DefaultLinearHeightPx();
        Color linTrack = Theme.SurfaceContainerHighest;

        M3ProgressIndicators.DrawLinear(g, new RectangleF(linX, progTop, linW, linRowH), sliderValue, 0.0, Theme.Accent, linTrack, linTh, true);
        M3ProgressIndicators.DrawLinearWavy(g, new RectangleF(linX, progTop + Dimensions.Dp(17), linW, linRowH), sliderValue, animPhaseSec, Theme.Accent, linTrack, linTh, true);
        M3ProgressIndicators.DrawLinearIndeterminate(g, new RectangleF(linX, progTop + Dimensions.Dp(34), linW, linRowH), animPhaseSec, Theme.Accent, linTrack, linTh);

        int rx0 = rowCard.Right - cardPad - ringsTotalW;
        int ry = progTop + Dimensions.Dp(7);
        float cTh = Dimensions.DpF(3.4f);
        M3ProgressIndicators.DrawCircular(g, new RectangleF(rx0, ry, ringSz, ringSz), sliderValue, Theme.Accent, linTrack, cTh, true);
        M3ProgressIndicators.DrawCircularWavy(g, new RectangleF(rx0 + ringSz + ringGap, ry, ringSz, ringSz), sliderValue, animPhaseSec, Theme.Accent, linTrack, cTh, 6);
        M3ProgressIndicators.DrawLoadingIndicator(g, rx0 + (ringSz + ringGap) * 2 + ringSz * 0.5f, ry + ringSz * 0.5f, ringSz * 0.42f, animPhaseSec, Theme.Accent);
        Txt.DrawExact(g, "Lin · WavyLin · Indet", Theme.LabelSmall, Theme.Muted,
            new RectangleF(linX, rowCard.Bottom - Dimensions.Dp(17), linW + 10, Dimensions.Dp(14)), 0);
        Txt.DrawExact(g, "Circ · Wavy · Load", Theme.LabelSmall, Theme.Muted,
            new RectangleF(rx0 - 4, rowCard.Bottom - Dimensions.Dp(17), ringsTotalW + 8, Dimensions.Dp(14)), 2);

        y += rowCard.Height + Dimensions.Dp(12);

        // 4. M3 List Items, Cards & Navigation Bar
        int navModeW = Dimensions.Dp(118);
        int navModeH = Dimensions.Dp(22);
        Txt.DrawExact(g, "M3 Cards, List Items & NavBar (6D)", Theme.LabelSmall, Theme.Accent,
            new RectangleF(padX, y + Dimensions.Dp(3), Math.Max(60, contentW - navModeW - gap), Dimensions.Dp(16)), 0);
        Rectangle navModeBtnRect = new Rectangle(padX + contentW - navModeW, y, navModeW, navModeH);
        hitRects["navMode"] = navModeBtnRect;
        M3Buttons.DrawButton(g, navModeBtnRect, galleryNavFloating ? "Floating Pill" : "Classic 64x32",
            Theme.LabelSmall, null, false, M3ButtonStyle.Tonal, HoverAmt("navMode"), PressAmt("navMode"), true);
        y += navModeH + Dimensions.Dp(6);

        // Cards row: Filled / Elevated / Outlined
        int card3W = (contentW - gap * 2) / 3;
        int card3H = Dimensions.Dp(46);
        string[] cLabels = new string[] { "Filled 12dp", "Elevated", "Outlined" };
        M3CardStyle[] cStyles = new M3CardStyle[] { M3CardStyle.Filled, M3CardStyle.Elevated, M3CardStyle.Outlined };
        for (int ci = 0; ci < 3; ci++)
        {
            string ck = "card:" + ci;
            Rectangle cr = new Rectangle(padX + ci * (card3W + gap), y, ci == 2 ? (contentW - 2 * (card3W + gap)) : card3W, card3H);
            hitRects[ck] = cr;
            M3Cards.DrawCard(g, cr, cStyles[ci], M3Cards.DefaultCornerRadiusPx(), HoverAmt(ck), PressAmt(ck));
            Txt.Draw(g, cLabels[ci], Theme.LabelSmall, Theme.Text, cr, 1);
        }
        y += card3H + Dimensions.Dp(8);

        // Segmented List Items (OneLine + TwoLine)
        int listItemGap = Dimensions.Dp(2);
        int row1H = M3ListItems.HeightPx(M3ListDensity.Compact);
        int row2H = Dimensions.Dp(64);
        Rectangle lr0 = new Rectangle(padX, y, contentW, row1H);
        Rectangle lr1 = new Rectangle(padX, y + row1H + listItemGap, contentW, row2H);
        hitRects["list:0"] = lr0;
        hitRects["list:1"] = lr1;
        M3ListItems.DrawListItem(g, lr0, "One-line list item", null,
            IK.Disc, false, null, "48dp", IK.ChevronRight,
            gallerySelectedListRow == 0, true, true, false, HoverAmt("list:0"), PressAmt("list:0"));
        M3ListItems.DrawListItem(g, lr1, "Two-line segmented item", "Tap row to toggle selected container",
            IK.Queue, true, null, "72dp", IK.Check,
            gallerySelectedListRow == 1, true, false, true, HoverAmt("list:1"), PressAmt("list:1"));
        y += row1H + listItemGap + row2H + Dimensions.Dp(8);

        // Live M3 Navigation Bar (Classic 64x32dp indicator <-> Floating Pill)
        int navH = Dimensions.Dp(64);
        galleryNavRect = new Rectangle(padX, y, contentW, navH);
        int navHoverIdx = -1;
        int navDownIdx = -1;
        if (hoverKey.StartsWith("nav:", StringComparison.Ordinal))
            int.TryParse(hoverKey.Substring(4), out navHoverIdx);
        if (pressKey.StartsWith("nav:", StringComparison.Ordinal))
            int.TryParse(pressKey.Substring(4), out navDownIdx);
        if (galleryNavFloating)
            M3NavigationBar.DrawFloating(g, galleryNavRect, galleryNavTab, galleryNavPillAnim, navHoverIdx, navDownIdx);
        else
            M3NavigationBar.DrawClassic(g, galleryNavRect, NavDemoItems, galleryNavTab, navHoverIdx, navDownIdx);
        y += navH + Dimensions.Dp(12);

        // 5. Interactive M3 Carousel Playground
        int modeBtnW = Dimensions.Dp(142);
        int modeBtnH = Dimensions.Dp(24);
        Txt.DrawExact(g, "M3 Carousel (6A - Drag/Wheel)", Theme.LabelSmall, Theme.Accent,
            new RectangleF(padX, y + Dimensions.Dp(4), Math.Max(60, contentW - modeBtnW - gap), Dimensions.Dp(16)), 0);
        carouselModeBtnRect = new Rectangle(padX + contentW - modeBtnW, y, modeBtnW, modeBtnH);
        hitRects["carMode"] = carouselModeBtnRect;
        M3Buttons.DrawButton(g, carouselModeBtnRect, carouselUncontained ? "Uncontained 12dp" : "Multi-Browse 28dp",
            Theme.LabelSmall, null, false, M3ButtonStyle.Tonal, HoverAmt("carMode"), PressAmt("carMode"), true);
        y += modeBtnH + Dimensions.Dp(8);

        M3CarouselStrategy strat = carouselUncontained ? M3CarouselStrategy.Uncontained : M3CarouselStrategy.MultiBrowse;
        M3CarouselSpec carSpec = M3CarouselSpec.GalleryPreview(strat, contentW);
        int cardPadH = Math.Max(Dimensions.Dp(156), carSpec.ItemHeight + carSpec.CaptionHeight + Dimensions.Dp(26));
        Rectangle slotCard = new Rectangle(padX, y, contentW, cardPadH);
        using (SolidBrush scb = new SolidBrush(Theme.SurfaceContainer))
            Gfx.FillRoundF(g, slotCard, Dimensions.DpF(12f), scb);

        int innerPad = Dimensions.Dp(10);
        int carAvailW = Math.Max(140, slotCard.Width - innerPad * 2);
        carSpec = M3CarouselSpec.GalleryPreview(strat, carAvailW);
        int carX = slotCard.X + innerPad;
        int carY = slotCard.Y + Dimensions.Dp(8);
        lastCarouselMetrics = M3Carousel.ComputeLayout(
            carAvailW, GalleryCarouselTitles.Length, carouselScrollX, carSpec, carX, carY, galleryCarouselItems);
        carouselMaxScroll = lastCarouselMetrics.MaxScroll;
        if (carouselScrollX > carouselMaxScroll) carouselScrollX = carouselMaxScroll;
        carouselViewportRect = new Rectangle(carX, carY, carAvailW, lastCarouselMetrics.TotalHeight);

        Color[] cardFills = new Color[]
        {
            Theme.PrimaryContainer, Theme.SecondaryContainer, Theme.TertiaryContainer,
            Theme.SurfaceContainerHighest, Theme.PrimaryContainer, Theme.SecondaryContainer, Theme.TertiaryContainer
        };
        Color[] cardFgs = new Color[]
        {
            Theme.OnPrimaryContainer, Theme.OnSecondaryContainer, Theme.OnTertiaryContainer,
            Theme.Text, Theme.OnPrimaryContainer, Theme.OnSecondaryContainer, Theme.OnTertiaryContainer
        };

        GraphicsState carClip = g.Save();
        using (GraphicsPath vpPath = Gfx.RoundF(new RectangleF(carX, carY - 2, carAvailW, lastCarouselMetrics.TotalHeight + 4), carSpec.CornerRadius))
            g.SetClip(vpPath, CombineMode.Intersect);
        for (int ci = 0; ci < galleryCarouselItems.Count; ci++)
        {
            M3CarouselItemLayout item = galleryCarouselItems[ci];
            int idx = item.Index;
            using (SolidBrush cf = new SolidBrush(cardFills[idx % cardFills.Length]))
                Gfx.FillRoundF(g, item.MaskRect, item.CornerRadius, cf);
            if (item.VisibleRatio >= 0.45f)
            {
                float icoSz = Dimensions.DpF(24f);
                RectangleF icoRf = new RectangleF(
                    item.MaskRect.X + (item.MaskRect.Width - icoSz) * 0.5f,
                    item.MaskRect.Y + (item.MaskRect.Height - icoSz) * 0.5f, icoSz, icoSz);
                Ico.Draw(g, idx % 2 == 0 ? IK.Note : IK.Disc, icoRf, cardFgs[idx % cardFgs.Length]);
            }
            if (hoverCarouselIdx == idx)
                M3Carousel.DrawStateLayer(g, item.MaskRect, item.CornerRadius, true, draggingCarousel);
            M3Carousel.DrawCaption(g, item, GalleryCarouselTitles[idx], GalleryCarouselSubs[idx], 0, Theme.Text, Theme.Muted);
        }
        g.Restore(carClip);

        string specLine = lastCarouselMetrics.HasSmall
            ? string.Format(CultureInfo.InvariantCulture, "L:{0}px (x{1}) | M:{2}px | S:{3}px | Scroll {4}/{5}",
                lastCarouselMetrics.LargeWidth, lastCarouselMetrics.LargeCount,
                lastCarouselMetrics.HasMedium ? lastCarouselMetrics.MediumWidth : 0,
                lastCarouselMetrics.SmallWidth,
                (int)Math.Round(carouselScrollX), lastCarouselMetrics.MaxScroll)
            : string.Format(CultureInfo.InvariantCulture, "Uniform:{0}px | Scroll {1}/{2}",
                lastCarouselMetrics.LargeWidth, (int)Math.Round(carouselScrollX), lastCarouselMetrics.MaxScroll);
        Txt.DrawExact(g, specLine, Theme.LabelSmall, Theme.Muted,
            new RectangleF(carX, slotCard.Bottom - Dimensions.Dp(17), carAvailW, Dimensions.Dp(14)), 0);
        y += slotCard.Height + Dimensions.Dp(12);

        // 5. M3 Dialogs, Bottom Sheets & Snackbars
        int sbToneBtnW = Dimensions.Dp(108);
        int sbToneBtnH = Dimensions.Dp(22);
        Txt.DrawExact(g, "M3 Dialogs, Sheets & Snackbars (6E)", Theme.LabelSmall, Theme.Accent,
            new RectangleF(padX, y + Dimensions.Dp(3), Math.Max(60, contentW - sbToneBtnW - gap), Dimensions.Dp(16)), 0);
        Rectangle sbToneRect = new Rectangle(padX + contentW - sbToneBtnW, y, sbToneBtnW, sbToneBtnH);
        hitRects["sbTone"] = sbToneRect;
        string[] toneNames = new string[] { "Tone: Standard", "Tone: Accent", "Tone: Error" };
        M3Buttons.DrawButton(g, sbToneRect, toneNames[gallerySnackbarTone % 3], Theme.LabelSmall, null, false,
            M3ButtonStyle.Tonal, HoverAmt("sbTone"), PressAmt("sbTone"), true);
        y += sbToneBtnH + Dimensions.Dp(6);

        int previewPairH = Dimensions.Dp(96);
        int halfW = (contentW - gap) / 2;
        Rectangle dlgBoxR = new Rectangle(padX, y, halfW, previewPairH);
        Rectangle shBoxR = new Rectangle(padX + halfW + gap, y, contentW - halfW - gap, previewPairH);

        using (SolidBrush scrimBoxBr = new SolidBrush(Color.FromArgb(40, 0, 0, 0)))
        {
            Gfx.FillRoundF(g, dlgBoxR, Dimensions.DpF(12f), scrimBoxBr);
            Gfx.FillRoundF(g, shBoxR, Dimensions.DpF(12f), scrimBoxBr);
        }

        // Miniature Dialog 28dp preview
        RectangleF miniDlgR = new RectangleF(
            dlgBoxR.X + Dimensions.DpF(10f), dlgBoxR.Y + Dimensions.DpF(8f),
            dlgBoxR.Width - Dimensions.DpF(20f), dlgBoxR.Height - Dimensions.DpF(16f));
        M3Dialogs.DrawModalSurface(g, miniDlgR, 1f, Dimensions.DpF(16f), true);
        Txt.DrawExact(g, "Dialog 28dp", Theme.SmallBold, Theme.Text,
            new RectangleF(miniDlgR.X + Dimensions.DpF(10f), miniDlgR.Y + Dimensions.DpF(8f), miniDlgR.Width - Dimensions.DpF(20f), Dimensions.DpF(16f)), 0);
        Txt.DrawExact(g, "SurfaceHigh", Theme.LabelSmall, Theme.Muted,
            new RectangleF(miniDlgR.X + Dimensions.DpF(10f), miniDlgR.Y + Dimensions.DpF(25f), miniDlgR.Width - Dimensions.DpF(20f), Dimensions.DpF(14f)), 0);
        float mBtnW = Dimensions.DpF(46f);
        float mBtnH = Dimensions.DpF(22f);
        float mBtnY = miniDlgR.Bottom - mBtnH - Dimensions.DpF(7f);
        M3Buttons.DrawButton(g, new RectangleF(miniDlgR.Right - Dimensions.DpF(8f) - mBtnW, mBtnY, mBtnW, mBtnH),
            "OK", Theme.LabelSmall, null, false, M3ButtonStyle.Filled, 0f, 0f, true);
        M3Buttons.DrawButton(g, new RectangleF(miniDlgR.Right - Dimensions.DpF(12f) - mBtnW * 2f, mBtnY, mBtnW, mBtnH),
            "No", Theme.LabelSmall, null, false, M3ButtonStyle.Text, 0f, 0f, true);

        // Miniature Bottom Sheet 28dp top + 32x4 drag handle preview
        GraphicsState shClip = g.Save();
        using (GraphicsPath shMask = Gfx.RoundF(shBoxR, Dimensions.DpF(12f)))
            g.SetClip(shMask, CombineMode.Intersect);
        RectangleF miniShR = new RectangleF(shBoxR.X + Dimensions.DpF(8f), shBoxR.Y + Dimensions.DpF(14f), shBoxR.Width - Dimensions.DpF(16f), shBoxR.Height - Dimensions.DpF(14f));
        M3BottomSheets.DrawSheet(g, miniShR, true, true);
        Txt.DrawExact(g, "Sheet 28dp", Theme.SmallBold, Theme.Text,
            new RectangleF(miniShR.X + Dimensions.DpF(10f), miniShR.Y + Dimensions.DpF(20f), miniShR.Width - Dimensions.DpF(20f), Dimensions.DpF(16f)), 0);
        Txt.DrawExact(g, "Drag handle 32x4", Theme.LabelSmall, Theme.Muted,
            new RectangleF(miniShR.X + Dimensions.DpF(10f), miniShR.Y + Dimensions.DpF(38f), miniShR.Width - Dimensions.DpF(20f), Dimensions.DpF(14f)), 0);
        g.Restore(shClip);
        y += previewPairH + Dimensions.Dp(8);

        // Live M3 Snackbar strip
        int sbH = M3Snackbar.SingleLineHeightPx;
        Rectangle sbRect = new Rectangle(padX, y, contentW, sbH);
        M3SnackbarTone demoTone = (M3SnackbarTone)(gallerySnackbarTone % 3);
        string[] sbMsgs = new string[] { "Playlist updated", "Listening session active", "Stream error occurred" };
        string[] sbActs = new string[] { "Undo", "Open", "Retry" };
        RectangleF sbActRf;
        RectangleF sbClsRf;
        M3Snackbar.DrawCompactSnackbar(
            g, sbRect, sbMsgs[gallerySnackbarTone % 3], sbActs[gallerySnackbarTone % 3],
            Theme.Small, Theme.LabelSmall, demoTone, 0.68f,
            HoverAmt("sbAct"), HoverAmt("sbClose"), out sbActRf, out sbClsRf);
        if (!sbActRf.IsEmpty) hitRects["sbAct"] = Rectangle.Round(sbActRf);
        if (!sbClsRf.IsEmpty) hitRects["sbClose"] = Rectangle.Round(sbClsRf);
        y += sbH + Dimensions.Dp(8);

        // Live M3DialogForm launcher buttons
        int lBtnH = Dimensions.Dp(32);
        Rectangle dlgAlertRect = new Rectangle(padX, y, halfW, lBtnH);
        Rectangle dlgPromptRect = new Rectangle(padX + halfW + gap, y, contentW - halfW - gap, lBtnH);
        hitRects["dlgAlert"] = dlgAlertRect;
        hitRects["dlgPrompt"] = dlgPromptRect;
        M3Buttons.DrawButton(g, dlgAlertRect, "Live M3 Alert", Theme.SmallBold, IK.Info, false,
            M3ButtonStyle.Tonal, HoverAmt("dlgAlert"), PressAmt("dlgAlert"), true);
        M3Buttons.DrawButton(g, dlgPromptRect, "Live M3 Prompt", Theme.SmallBold, IK.Edit, false,
            M3ButtonStyle.Outlined, HoverAmt("dlgPrompt"), PressAmt("dlgPrompt"), true);
        y += lBtnH + Dimensions.Dp(12);

        // 6. Typography Scale
        Txt.DrawExact(g, "Typography Scale", Theme.LabelSmall, Theme.Accent, new RectangleF(padX, y, contentW, Dimensions.Dp(16)), 0);
        y += Dimensions.Dp(18);
        Rectangle typoCard = new Rectangle(padX, y, contentW, Dimensions.Dp(86));
        using (SolidBrush tb = new SolidBrush(Theme.SurfaceContainer))
            Gfx.FillRoundF(g, typoCard, Dimensions.DpF(12f), tb);
        int tx = typoCard.X + Dimensions.Dp(10);
        int tw = typoCard.Width - Dimensions.Dp(20);
        Txt.Draw(g, "Title / Headline Preview", Theme.TitleLarge, Theme.Text, new RectangleF(tx, typoCard.Y + Dimensions.Dp(6), tw, Dimensions.Dp(22)), 0);
        Txt.Draw(g, "BodyBold - Primary card title text", Theme.BodyBold, Theme.Text, new RectangleF(tx, typoCard.Y + Dimensions.Dp(28), tw, Dimensions.Dp(18)), 0);
        Txt.Draw(g, "Body - Standard list and description copy", Theme.Body, Theme.Muted, new RectangleF(tx, typoCard.Y + Dimensions.Dp(46), tw, Dimensions.Dp(18)), 0);
        Txt.Draw(g, "LabelSmall - Metadata & status chips", Theme.LabelSmall, Theme.Accent, new RectangleF(tx, typoCard.Y + Dimensions.Dp(64), tw, Dimensions.Dp(16)), 0);
        y += typoCard.Height + Dimensions.Dp(12);

        int totalContentH = (y + scrollY) - y0;
        int viewH = Math.Max(1, Height - hdrH - Dimensions.Dp(10));
        maxScrollY = Math.Max(0, totalContentH - viewH);
        if (scrollY > maxScrollY) scrollY = maxScrollY;

        g.Restore(bodySt);

        // Fixed header + border
        using (SolidBrush hb = new SolidBrush(Theme.SurfaceContainer))
            g.FillRectangle(hb, headerRect);

        int closeSz = Dimensions.Dp(26);
        closeBtnRect = new Rectangle(Width - Dimensions.Dp(8) - closeSz, (hdrH - closeSz) / 2, closeSz, closeSz);
        M3Buttons.DrawIconButton(g, closeBtnRect, IK.Close, false,
            M3IconButtonStyle.Standard, false, hoverClose ? 1f : 0f, 0f, true, Dimensions.DpF(15f));
        Txt.DrawExact(g, "M3 Component Gallery", Theme.BodyBold, Theme.Text,
            new RectangleF(padX, 0, Math.Max(40, closeBtnRect.Left - padX - 6), hdrH), 0);

        using (Pen bp = new Pen(Color.FromArgb(55, Theme.OutlineVariant), 1f))
            g.DrawRectangle(bp, 0, 0, Width - 1, Height - 1);
    }
}
