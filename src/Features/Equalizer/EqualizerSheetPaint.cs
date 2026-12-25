using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

partial class EqualizerSheetOverlay
{
    protected override bool SupportsGpuSheet { get { return true; } }

    Rectangle ComputeEqSheetBounds(float anim)
    {
        int sw = Width < Dimensions.Dp(560) ? Width : Math.Min(Dimensions.Dp(460), Width - Dimensions.Dp(32));
        int sx = (Width - sw) / 2;
        int sh;
        if (tempoPitchMode && !tempoFromEq)
        {
            int presetBlock = tempoPresets.Count > 0 ? (Dimensions.Dp(34) + tempoPresets.Count * Dimensions.Dp(36)) : 0;
            int desiredTpH = Dimensions.Dp(376) + presetBlock;
            sh = Math.Min((int)(Height * 0.85f), Math.Max(Dimensions.Dp(360), desiredTpH));
        }
        else
        {
            sh = Math.Max(Dimensions.Dp(320), (int)(Height * 0.88f));
        }
        int hiddenOffset = (int)Math.Round((1f - anim) * sh);
        return new Rectangle(sx, Height - sh + hiddenOffset, sw, sh);
    }

    string BuildEqGpuSig(Rectangle settledBounds)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder(256);
        sb.Append(settledBounds.Width).Append('x').Append(settledBounds.Height)
          .Append('|').Append(Dimensions.ScaleVersion)
          .Append('|').Append(Theme.SheetBg().ToArgb())
          .Append('|').Append(Theme.SurfaceContainer.ToArgb())
          .Append('|').Append(Theme.SurfaceContainerHigh.ToArgb())
          .Append('|').Append(Theme.Accent.ToArgb())
          .Append('|').Append(Theme.Text.ToArgb())
          .Append('|').Append(Theme.LightMode ? '1' : '0')
          .Append('|').Append(tempoPitchMode ? "TP" : "EQ").Append(tempoFromEq ? '1' : '0')
          .Append('|').Append(scrollY).Append(',').Append(tempoScrollY)
          .Append(',').Append(bandsScrollX).Append(',').Append(presetScrollX)
          .Append('|').Append(hoverTag).Append(',').Append(selectedBand)
          .Append('|').Append(unsavedChanges ? '1' : '0')
          .Append('|').Append(MpvPlayer.EqEnabled ? '1' : '0')
          .Append('|').Append(MpvPlayer.EqPresetName ?? "")
          .Append('|').Append(MpvPlayer.EqPreampDb.ToString("0.00", CultureInfo.InvariantCulture))
          .Append('|').Append(MpvPlayer.PlaybackSpeed.ToString("0.00", CultureInfo.InvariantCulture))
          .Append('|').Append(MpvPlayer.PitchSemitones.ToString("0.00", CultureInfo.InvariantCulture))
          .Append('|').Append(savedProfiles.Count).Append(',').Append(tempoPresets.Count);
        if (MpvPlayer.MetroBands != null)
        {
            for (int i = 0; i < MpvPlayer.MetroBands.Count; i++)
            {
                MpvPlayer.MetroEqBand b = MpvPlayer.MetroBands[i];
                if (b == null) continue;
                sb.Append(';').Append(b.Enabled ? '1' : '0').Append(',')
                  .Append(b.Freq.ToString("0.##", CultureInfo.InvariantCulture)).Append(',')
                  .Append(b.Gain.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                  .Append(b.Q.ToString("0.00", CultureInfo.InvariantCulture));
            }
        }
        return sb.ToString();
    }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        if (popupMode != 0 || autoEqMode)
        {
            dimAlpha = 0;
            settledBounds = Rectangle.Empty;
            drawBounds = Rectangle.Empty;
            sheetOpacity = 1f;
            contentSig = "";
            return false;
        }
        EnsureValidBandSelection();
        dimAlpha = M3BottomSheets.ScrimAlpha(sheetAnim);
        settledBounds = ComputeEqSheetBounds(1f);
        drawBounds = ComputeEqSheetBounds(sheetAnim);
        sheetOpacity = 1f;
        contentSig = BuildEqGpuSig(settledBounds);
        return true;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintSheetBody(g, settledBounds);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        EnsureValidBandSelection();
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        PaintBackdrop(g, M3BottomSheets.ScrimAlpha(sheetAnim));
        PaintSheetBody(g, ComputeEqSheetBounds(sheetAnim));
    }

    void PaintSheetBody(Graphics g, Rectangle bounds)
    {
        sheetRect = bounds;
        int sx = bounds.X, sy = bounds.Y, sw = bounds.Width, sh = bounds.Height;

        int cardRad = Dimensions.Dp(18);
        Color sheetBg = Theme.SheetBg();
        Color cardBg = Theme.SurfaceContainer;
        Color cardHigh = Theme.SurfaceContainerHigh;
        Color accent = Theme.Accent;
        Color onAccent = Theme.OnAccent;
        Color secCont = Theme.SecondaryContainer;
        Color onSec = Theme.OnSecondaryContainer;

        M3BottomSheets.DrawSheet(g, sheetRect, true, true);

        int pad = Dimensions.Dp(16);
        int innerW = Math.Max(160, sw - pad * 2);

        // Sheet Header ("Equalizer" or "Tempo and pitch" + optional Back)
        int topH = Dimensions.Dp(58);
        handleZoneRect = new Rectangle(sx, sy, sw, topH);
        int titleH = Dimensions.Dp(34);

        int titleStartX = sx + pad;
        if (tempoPitchMode && tempoFromEq)
        {
            tpBackRect = new Rectangle(sx + Dimensions.Dp(8), sy + Dimensions.Dp(20), titleH, titleH);
            M3Buttons.DrawIconButton(
                g, tpBackRect, IK.Back, false, M3IconButtonStyle.Standard,
                false, hoverTag == 1001 ? 1f : 0f, 0f, true, Dimensions.DpF(18f));
            titleStartX = tpBackRect.Right + Dimensions.Dp(6);
        }
        else
        {
            tpBackRect = Rectangle.Empty;
        }
        string headerTitle = tempoPitchMode ? "Tempo and pitch" : "Equalizer";
        Txt.DrawExact(g, headerTitle, Theme.TitleLarge, Theme.Text, new RectangleF(titleStartX, sy + Dimensions.Dp(20), Math.Max(60, sx + sw - pad - titleStartX), titleH), 0);

        int bodyTop = sy + topH;
        int bodyBot;
        if (tempoPitchMode)
        {
            tempoFooterRect = Rectangle.Empty;
            bodyBot = sy + sh - Dimensions.Dp(12);
        }
        else
        {
            // Bottom Pinned "Tempo and pitch" Card
            int footPad = Dimensions.Dp(12);
            int footBtnH = Dimensions.Dp(46);
            tempoFooterRect = new Rectangle(sx + pad, sy + sh - footPad - footBtnH, innerW, footBtnH);
            using (GraphicsPath fp = Gfx.Round(tempoFooterRect, Dimensions.Dp(22)))
            using (SolidBrush fb = new SolidBrush(hoverTag == 2 ? Theme.SurfaceContainerHighest : cardHigh))
                g.FillPath(fb, fp);
            float eqIco = Dimensions.DpF(18f);
            Ico.Draw(g, IK.Equalizer, new RectangleF(tempoFooterRect.X + Dimensions.Dp(16), tempoFooterRect.Y + (footBtnH - eqIco) * 0.5f, eqIco, eqIco), Theme.Text);
            Txt.DrawExact(g, "Tempo and pitch", Theme.TitleSmall, Theme.Text, new RectangleF(tempoFooterRect.X + Dimensions.Dp(46), tempoFooterRect.Y, tempoFooterRect.Width - Dimensions.Dp(58), footBtnH), 0);
            bodyBot = tempoFooterRect.Top - Dimensions.Dp(8);
        }
        bodyClipRect = new Rectangle(sx, bodyTop, sw, Math.Max(40, bodyBot - bodyTop));

        GraphicsState bodySt = g.Save();
        g.SetClip(bodyClipRect, CombineMode.Intersect);
        if (tempoPitchMode)
            PaintTempoPitchPage(g, sx, sw, pad, innerW, bodyTop, bodyBot, cardBg, cardHigh, accent, onAccent);
        else if (autoEqMode)
            PaintAutoEqWizard(g, sx, sw, pad, innerW, bodyTop, bodyBot, cardRad, cardBg, cardHigh, accent, onAccent);
        else
            PaintMainEqualizer(g, sx, sw, pad, innerW, bodyTop, bodyBot, cardRad, cardBg, cardHigh, accent, onAccent, secCont, onSec, sheetBg);
        g.Restore(bodySt);

        if (popupMode != 0)
            PaintPopupMenu(g, sx, sw, pad, cardHigh, cardBg, accent, onAccent, secCont, onSec);
    }

    void PaintMainEqualizer(Graphics g, int sx, int sw, int pad, int innerW, int bodyTop, int bodyBot,
        int cardRad, Color cardBg, Color cardHigh, Color accent, Color onAccent, Color secCont, Color onSec, Color sheetBg)
    {
        if (tbAutoEqSearch != null && tbAutoEqSearch.Visible) tbAutoEqSearch.Visible = false;

        int y = bodyTop + Dimensions.Dp(4) - scrollY;
        int leftX = sx + pad;
        int sectionGap = Dimensions.Dp(10);

        // 1. Active Profile Header Card (Preset + optional Delete + M3 Switch)
        int profH = Dimensions.Dp(46);
        presetCardRect = new Rectangle(leftX, y, innerW, profH);
        using (GraphicsPath pp = Gfx.Round(presetCardRect, Dimensions.Dp(18)))
        using (SolidBrush pb = new SolidBrush(hoverTag == 5 ? cardHigh : cardBg))
            g.FillPath(pb, pp);

        int swW = Dimensions.Dp(44);
        int swH = Dimensions.Dp(26);
        eqSwitchRect = new Rectangle(presetCardRect.Right - Dimensions.Dp(12) - swW, y + (profH - swH) / 2, swW, swH);
        Gfx.DrawExpressiveSwitch(g, eqSwitchRect, MpvPlayer.EqEnabled, accent, onAccent);

        int textRight = eqSwitchRect.Left - Dimensions.Dp(8);
        if (IsCurrentSavedProfile() && MpvPlayer.EqEnabled)
        {
            int delSz = Dimensions.Dp(30);
            presetDeleteRect = new Rectangle(eqSwitchRect.Left - Dimensions.Dp(6) - delSz, y + (profH - delSz) / 2, delSz, delSz);
            float dIco = Dimensions.DpF(17f);
            Ico.Draw(g, IK.Delete, new RectangleF(presetDeleteRect.X + (delSz - dIco) * 0.5f, presetDeleteRect.Y + (delSz - dIco) * 0.5f, dIco, dIco), Theme.Error);
            textRight = presetDeleteRect.Left - Dimensions.Dp(4);
        }
        else
        {
            presetDeleteRect = Rectangle.Empty;
        }

        float chevSz = Dimensions.DpF(16f);
        int chevX = textRight - Dimensions.Dp(18);
        Ico.Draw(g, IK.ChevronRight, new RectangleF(chevX, y + (profH - chevSz) * 0.5f, chevSz, chevSz), Theme.Muted);
        Txt.DrawExact(g, CurrentDisplayName(), Theme.TitleSmall, Theme.Text, new RectangleF(leftX + Dimensions.Dp(14), y, Math.Max(40, chevX - (leftX + Dimensions.Dp(18))), profH), 0);
        y += profH + sectionGap;

        // 2. Horizontal Quick Preset Chips Carousel
        int chipRowH = Dimensions.Dp(32);
        presetStripRect = new Rectangle(leftX, y, innerW, chipRowH);
        List<string> chipList = GetAllProfileNames();
        presetChipNames.Clear();
        presetChipRects.Clear();

        int cx = leftX - presetScrollX;
        int totalChipsW = 0;
        GraphicsState chipClipState = g.Save();
        g.SetClip(presetStripRect, CombineMode.Intersect);
        string curPreset = MpvPlayer.EqEnabled ? (MpvPlayer.EqPresetName ?? "") : "";
        for (int i = 0; i < chipList.Count; i++)
        {
            string cname = chipList[i];
            int cw = Math.Max(Dimensions.Dp(44), (int)Math.Ceiling(Txt.MeasureExact(cname, Theme.SmallBold)) + Dimensions.Dp(22));
            Rectangle cr = new Rectangle(cx, y + Dimensions.Dp(2), cw, Dimensions.Dp(28));
            presetChipNames.Add(cname);
            presetChipRects.Add(cr);
            bool active = string.Equals(curPreset, cname, StringComparison.OrdinalIgnoreCase);
            Color cBg = active ? secCont : (hoverTag == 200 + i ? cardHigh : cardBg);
            Color cFg = active ? onSec : Theme.Text;
            using (GraphicsPath cp = Gfx.Round(cr, cr.Height / 2))
            using (SolidBrush cb = new SolidBrush(cBg))
                g.FillPath(cb, cp);
            Txt.Draw(g, cname, Theme.SmallBold, cFg, cr, 1);
            cx += cw + Dimensions.Dp(6);
            totalChipsW += cw + Dimensions.Dp(6);
        }
        g.Restore(chipClipState);
        maxPresetScrollX = Math.Max(0, totalChipsW - innerW);
        Anim.ClampScroll(this, "eqpresets", ref presetScrollX, ref presetScrollTargetX, maxPresetScrollX);
        y += chipRowH + sectionGap;

        // 3. Main EQ Card (Graph + Add/Remove/Reset + Slidable Fader Carousel + Gain/Freq Sliders + Band Picker + Q)
        List<MpvPlayer.MetroEqBand> bands = MpvPlayer.MetroBands;
        MpvPlayer.MetroEqBand sel = bands[selectedBand];
        int cardPad = Dimensions.Dp(12);
        int graphAreaH = Dimensions.Dp(176);
        int actRowH = Dimensions.Dp(30);
        int carouselH = Dimensions.Dp(176);
        int sliderRowH = Dimensions.Dp(34);
        int bandPickH = Dimensions.Dp(38);
        int qRowH = Dimensions.Dp(48);
        int mainCardH = cardPad + graphAreaH + Dimensions.Dp(6) + actRowH + Dimensions.Dp(6) + carouselH + Dimensions.Dp(10) + sliderRowH * 2 + Dimensions.Dp(4) + bandPickH + qRowH + cardPad;

        Rectangle mainCard = new Rectangle(leftX, y, innerW, mainCardH);
        using (GraphicsPath mp = Gfx.Round(mainCard, cardRad))
        using (SolidBrush mb = new SolidBrush(cardBg))
            g.FillPath(mb, mp);

        int innerCardX = mainCard.X + cardPad;
        int innerCardW = mainCard.Width - cardPad * 2;
        int cy = mainCard.Y + cardPad;

        // 3a. Parametric Response Curve Graph (±30 dB, 100 / 1000 / 10000 Hz)
        int yAxisW = Dimensions.Dp(46);
        graphRect = new Rectangle(innerCardX + yAxisW, cy + Dimensions.Dp(8), Math.Max(100, innerCardW - yAxisW - Dimensions.Dp(8)), graphAreaH - Dimensions.Dp(32));
        Color gridCol = Color.FromArgb(85, Theme.OutlineVariant);
        using (Pen gp = new Pen(gridCol, 1f))
        using (Pen zeroPen = new Pen(Color.FromArgb(140, Theme.OutlineVariant), 1.5f))
        {
            double[] dbMarks = { GraphRangeDb, 0.0, -GraphRangeDb };
            string[] dbLabels = { "30 dB", "0 dB", "-30 dB" };
            for (int m = 0; m < dbMarks.Length; m++)
            {
                float my = graphRect.Y + graphRect.Height * (float)((GraphRangeDb - dbMarks[m]) / (GraphRangeDb * 2.0));
                g.DrawLine(m == 1 ? zeroPen : gp, graphRect.X, my, graphRect.Right, my);
                Txt.Draw(g, dbLabels[m], AxisFont, Theme.Muted, new RectangleF(innerCardX - Dimensions.Dp(2), my - Dimensions.DpF(8f), yAxisW - Dimensions.Dp(4), Dimensions.Dp(16)), 2);
            }
            double[] fMarks = { 100.0, 1000.0, 10000.0 };
            string[] fLabels = { "100 Hz", "1000 Hz", "10000 Hz" };
            for (int m = 0; m < fMarks.Length; m++)
            {
                float fx = graphRect.X + (float)FreqToNorm(fMarks[m]) * graphRect.Width;
                g.DrawLine(gp, fx, graphRect.Y, fx, graphRect.Bottom);
                Txt.Draw(g, fLabels[m], AxisFont, Theme.Muted, new RectangleF(fx - Dimensions.Dp(32), graphRect.Bottom + Dimensions.Dp(4), Dimensions.Dp(64), Dimensions.Dp(16)), 1);
            }
        }

        int samples = 96;
        PointF[] curvePts = new PointF[samples];
        float zeroY = graphRect.Y + graphRect.Height / 2f;
        for (int s = 0; s < samples; s++)
        {
            double norm = s / (double)(samples - 1);
            double f = NormToFreq(norm);
            double gain = EvalCurveGainAt(f, bands);
            double normY = Math.Max(-1.0, Math.Min(1.0, gain / GraphRangeDb));
            curvePts[s] = new PointF(
                graphRect.X + (float)norm * graphRect.Width,
                zeroY - (float)normY * (graphRect.Height / 2f - 3f));
        }
        using (Pen curvePen = new Pen(MpvPlayer.EqEnabled ? accent : Theme.Muted, 2.0f))
            g.DrawCurve(curvePen, curvePts, 0.25f);

        for (int i = 0; i < bands.Count; i++)
        {
            MpvPlayer.MetroEqBand b = bands[i];
            float nx = graphRect.X + (float)FreqToNorm(b.Freq) * graphRect.Width;
            double gy = (MpvPlayer.EqEnabled && b.Enabled) ? Math.Max(-1.0, Math.Min(1.0, (b.Gain + MpvPlayer.EqPreampDb) / GraphRangeDb)) : 0.0;
            float ny = zeroY - (float)gy * (graphRect.Height / 2f - 3f);
            bool isSel = i == selectedBand;
            float nr = isSel ? Dimensions.DpF(6f) : Dimensions.DpF(4.2f);
            if (isSel)
            {
                float hr = Dimensions.DpF(10f);
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(48, accent)))
                    g.FillEllipse(halo, nx - hr, ny - hr, hr * 2f, hr * 2f);
            }
            using (SolidBrush fb = new SolidBrush(cardBg))
                g.FillEllipse(fb, nx - nr, ny - nr, nr * 2f, nr * 2f);
            Color dc = (b.Enabled && MpvPlayer.EqEnabled) ? (isSel ? accent : Color.FromArgb(190, accent)) : Theme.Muted;
            using (Pen dp = new Pen(dc, isSel ? 2.0f : 1.5f))
                g.DrawEllipse(dp, nx - nr, ny - nr, nr * 2f, nr * 2f);
        }
        cy += graphAreaH + Dimensions.Dp(6);

        // 3b. Add / Remove / Reset row
        int actW = Dimensions.Dp(72);
        addBandRect = new Rectangle(innerCardX, cy, actW, actRowH);
        removeBandRect = new Rectangle(mainCard.X + (mainCard.Width - actW) / 2, cy, actW, actRowH);
        resetBtnRect = new Rectangle(mainCard.Right - cardPad - actW, cy, actW, actRowH);
        bool selChanged = Math.Abs(sel.Gain) > 0.05 || Math.Abs(sel.Q - 1.42) > 0.02 || !sel.Enabled;
        Txt.Draw(g, "Add", Theme.SmallBold, hoverTag == 6 ? accent : (bands.Count < 16 ? Theme.Text : Theme.Muted), addBandRect, 0);
        Txt.Draw(g, "Remove", Theme.SmallBold, hoverTag == 7 ? accent : (bands.Count > 1 ? Theme.Text : Theme.Muted), removeBandRect, 1);
        Txt.Draw(g, "Reset", Theme.SmallBold, hoverTag == 8 ? accent : (selChanged ? Theme.Text : Theme.Muted), resetBtnRect, 2);
        cy += actRowH + Dimensions.Dp(6);

        // 3c. Horizontally Slidable Band Faders Carousel (~52dp columns, peeking right edge)
        bandsStripRect = new Rectangle(mainCard.X + Dimensions.Dp(4), cy, mainCard.Width - Dimensions.Dp(8), carouselH);
        bandDisplayIndices = GetSortedBandIndices();
        int colW = Dimensions.Dp(54);
        int totalBandsW = bandDisplayIndices.Count * colW + Dimensions.Dp(12);
        maxBandsScrollX = Math.Max(0, totalBandsW - bandsStripRect.Width);
        Anim.ClampScroll(this, "eqbands", ref bandsScrollX, ref bandsScrollTargetX, maxBandsScrollX);

        bandColRects.Clear();
        bandSliderRects.Clear();
        bandToggleRects.Clear();

        GraphicsState carouselClipState = g.Save();
        g.SetClip(bandsStripRect, CombineMode.Intersect);
        int topFreqH = Dimensions.Dp(16);
        int vSlH = Dimensions.Dp(96);
        int miniSwW = Dimensions.Dp(34);
        int miniSwH = Dimensions.Dp(20);
        int botDbH = Dimensions.Dp(16);
        int trackW = Math.Max(3, Dimensions.Dp(3));

        for (int di = 0; di < bandDisplayIndices.Count; di++)
        {
            int bIdx = bandDisplayIndices[di];
            MpvPlayer.MetroEqBand b = bands[bIdx];
            bool isSel = bIdx == selectedBand;
            int bx = bandsStripRect.X + Dimensions.Dp(6) + di * colW - bandsScrollX;
            Rectangle colR = new Rectangle(bx, cy, colW - Dimensions.Dp(2), carouselH - Dimensions.Dp(6));
            bandColRects.Add(colR);

            Txt.Draw(g, FormatFreqHz(b.Freq), AxisFont, Theme.Text, new RectangleF(colR.X, colR.Y, colR.Width, topFreqH), 1);

            Rectangle vsr = new Rectangle(colR.X + (colR.Width - Dimensions.Dp(20)) / 2, colR.Y + topFreqH + Dimensions.Dp(6), Dimensions.Dp(20), vSlH);
            bandSliderRects.Add(vsr);

            Rectangle trkR = new Rectangle(vsr.X + (vsr.Width - trackW) / 2, vsr.Y + Dimensions.Dp(4), trackW, vsr.Height - Dimensions.Dp(8));
            using (GraphicsPath tp = Gfx.Round(trkR, Math.Max(1, trackW / 2)))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(120, Theme.OutlineVariant)))
                g.FillPath(tb, tp);

            double gn = Math.Max(-1.0, Math.Min(1.0, b.Gain / MaxBandGainDb));
            int midY = trkR.Y + trkR.Height / 2;
            int knobY = midY - (int)Math.Round(gn * (trkR.Height / 2 - Dimensions.Dp(2)));
            float kr = isSel ? Dimensions.DpF(6f) : Dimensions.DpF(4.8f);
            float kcx = trkR.X + trackW * 0.5f;
            using (SolidBrush kfb = new SolidBrush(cardBg))
                g.FillEllipse(kfb, kcx - kr, knobY - kr, kr * 2f, kr * 2f);
            Color kCol = b.Enabled ? (isSel ? accent : Color.FromArgb(200, Theme.Muted)) : Theme.Muted;
            using (Pen kp = new Pen(kCol, isSel ? 2.0f : 1.5f))
                g.DrawEllipse(kp, kcx - kr, knobY - kr, kr * 2f, kr * 2f);

            Rectangle tR = new Rectangle(colR.X + (colR.Width - miniSwW) / 2, vsr.Bottom + Dimensions.Dp(6), miniSwW, miniSwH);
            bandToggleRects.Add(tR);
            Gfx.DrawExpressiveSwitch(g, tR, b.Enabled, accent, onAccent);

            Txt.Draw(g, FormatDb(b.Gain), AxisFont, Theme.Muted, new RectangleF(colR.X, tR.Bottom + Dimensions.Dp(4), colR.Width, botDbH), 1);
        }

        if (maxBandsScrollX > 0)
        {
            int barTrackW = Math.Max(60, bandsStripRect.Width - Dimensions.Dp(24));
            int barX = bandsStripRect.X + Dimensions.Dp(12);
            int barY = bandsStripRect.Bottom - Dimensions.Dp(4);
            int barH = Math.Max(2, Dimensions.Dp(2));
            float thumbFrac = Math.Min(1f, bandsStripRect.Width / (float)totalBandsW);
            int thumbW = Math.Max(Dimensions.Dp(24), (int)Math.Round(barTrackW * thumbFrac));
            int thumbX = barX + (int)Math.Round((barTrackW - thumbW) * (bandsScrollX / (double)maxBandsScrollX));
            using (SolidBrush barBg = new SolidBrush(Color.FromArgb(50, Theme.OutlineVariant)))
                Gfx.FillRoundF(g, new RectangleF(barX, barY, barTrackW, barH), barH * 0.5f, barBg);
            using (SolidBrush barFg = new SolidBrush(Color.FromArgb(140, Theme.Muted)))
                Gfx.FillRoundF(g, new RectangleF(thumbX, barY, thumbW, barH), barH * 0.5f, barFg);
        }
        g.Restore(carouselClipState);
        cy += carouselH + Dimensions.Dp(10);

        // 3d. Selected Band Gain & Frequency Thick M3 Sliders
        gainSliderRect = new Rectangle(innerCardX, cy, innerCardW, sliderRowH);
        double gainNorm = (Math.Max(MinBandGainDb, Math.Min(MaxBandGainDb, sel.Gain)) - MinBandGainDb) / (MaxBandGainDb - MinBandGainDb);
        M3Sliders.DrawThickSlider(g, gainSliderRect, gainNorm, accent, Theme.SurfaceContainerHighest, accent, false, Dimensions.DpF(12f), Dimensions.DpF(30f), dragMode == 3);
        cy += sliderRowH;

        freqSliderRect = new Rectangle(innerCardX, cy, innerCardW, sliderRowH);
        M3Sliders.DrawThickSlider(g, freqSliderRect, FreqToNorm(sel.Freq), accent, Theme.SurfaceContainerHighest, accent, false, Dimensions.DpF(12f), Dimensions.DpF(30f), dragMode == 4);
        cy += sliderRowH + Dimensions.Dp(4);

        // 3e. Selected Band Picker Row ("28 Hz · -1.0 dB   >")
        bandPickerRect = new Rectangle(innerCardX, cy, innerCardW, bandPickH);
        if (hoverTag == 9)
        {
            using (GraphicsPath bp = Gfx.Round(bandPickerRect, Dimensions.Dp(10)))
            using (SolidBrush bb = new SolidBrush(cardHigh))
                g.FillPath(bb, bp);
        }
        string bandText = FormatFreqHz(sel.Freq) + " \u00B7 " + FormatDb(sel.Gain);
        Txt.DrawExact(g, bandText, Theme.SmallBold, Theme.Text, new RectangleF(bandPickerRect.X + Dimensions.Dp(4), bandPickerRect.Y, bandPickerRect.Width - Dimensions.Dp(26), bandPickH), 0);
        Ico.Draw(g, IK.ChevronRight, new RectangleF(bandPickerRect.Right - Dimensions.Dp(20), bandPickerRect.Y + (bandPickH - chevSz) * 0.5f, chevSz, chevSz), Theme.Muted);
        cy += bandPickH;

        // 3f. Q Factor Button & Caption
        qBtnRect = new Rectangle(innerCardX, cy, Math.Min(innerCardW, Dimensions.Dp(90)), Dimensions.Dp(26));
        string qTxt = "Q: " + sel.Q.ToString("0.00", CultureInfo.InvariantCulture);
        Txt.DrawExact(g, qTxt, Theme.SmallBold, hoverTag == 10 ? accent : Theme.Text, new RectangleF(qBtnRect.X + Dimensions.Dp(4), qBtnRect.Y, qBtnRect.Width, qBtnRect.Height), 0);
        Txt.DrawExact(g, "Q controls the width or resonance of the selected filter", AxisFont, Theme.Muted,
            new RectangleF(innerCardX + Dimensions.Dp(4), qBtnRect.Bottom + Dimensions.Dp(2), innerCardW - Dimensions.Dp(4), Dimensions.Dp(16)), 0);

        y += mainCardH + sectionGap;

        // 4. Preamp Card (Dotted M3 Thick Slider)
        int preampCardH = Dimensions.Dp(82);
        Rectangle preampCard = new Rectangle(leftX, y, innerW, preampCardH);
        using (GraphicsPath prp = Gfx.Round(preampCard, cardRad))
        using (SolidBrush prb = new SolidBrush(cardBg))
            g.FillPath(prb, prp);
        int prPad = Dimensions.Dp(14);
        Txt.DrawExact(g, "Preamp", Theme.SmallBold, Theme.Text, new RectangleF(preampCard.X + prPad, preampCard.Y + Dimensions.Dp(10), Dimensions.Dp(100), Dimensions.Dp(20)), 0);
        Txt.DrawExact(g, FormatDb(MpvPlayer.EqPreampDb), Theme.SmallBold, Theme.Text, new RectangleF(preampCard.Right - prPad - Dimensions.Dp(90), preampCard.Y + Dimensions.Dp(10), Dimensions.Dp(90), Dimensions.Dp(20)), 2);
        preampSliderRect = new Rectangle(preampCard.X + prPad, preampCard.Y + Dimensions.Dp(34), preampCard.Width - prPad * 2, Dimensions.Dp(36));
        double preNorm = (Math.Max(-12.0, Math.Min(12.0, MpvPlayer.EqPreampDb)) + 12.0) / 24.0;
        M3Sliders.DrawThickSlider(g, preampSliderRect, preNorm, accent, Theme.SurfaceContainerHighest, Color.FromArgb(170, Theme.Muted), true, Dimensions.DpF(13f), Dimensions.DpF(32f), dragMode == 5);
        y += preampCardH + sectionGap;

        // 5. Save / Overflow Menu Card
        int saveCardH = Dimensions.Dp(48);
        Rectangle saveCard = new Rectangle(leftX, y, innerW, saveCardH);
        using (GraphicsPath svp = Gfx.Round(saveCard, cardRad))
        using (SolidBrush svb = new SolidBrush(cardBg))
            g.FillPath(svb, svp);

        int ovSz = Dimensions.Dp(32);
        overflowBtnRect = new Rectangle(saveCard.Right - Dimensions.Dp(8) - ovSz, saveCard.Y + (saveCardH - ovSz) / 2, ovSz, ovSz);
        if (hoverTag == 12)
        {
            using (SolidBrush ob = new SolidBrush(cardHigh))
                g.FillEllipse(ob, overflowBtnRect);
        }
        float ovIco = Dimensions.DpF(18f);
        Ico.Draw(g, IK.More, new RectangleF(overflowBtnRect.X + (ovSz - ovIco) * 0.5f, overflowBtnRect.Y + (ovSz - ovIco) * 0.5f, ovIco, ovIco), Theme.Text);

        int svBtnW = Dimensions.Dp(54);
        saveBtnRect = new Rectangle(overflowBtnRect.Left - Dimensions.Dp(4) - svBtnW, saveCard.Y + (saveCardH - ovSz) / 2, svBtnW, ovSz);
        Txt.Draw(g, "Save", Theme.SmallBold, unsavedChanges ? (hoverTag == 11 ? accent : Theme.Text) : Theme.Muted, saveBtnRect, 1);
        Txt.DrawExact(g, unsavedChanges ? "Unsaved changes" : "Saved", AxisFont, Theme.Muted,
            new RectangleF(saveCard.X + Dimensions.Dp(16), saveCard.Y, Math.Max(40, saveBtnRect.Left - saveCard.X - Dimensions.Dp(20)), saveCardH), 0);
        y += saveCardH + Dimensions.Dp(8);

        // 6. Disclaimer Footer
        int discH = Dimensions.Dp(34);
        using (StringFormat dsf = new StringFormat())
        using (SolidBrush dsb = new SolidBrush(Theme.Muted))
            g.DrawString("The Metrolist team assumes no responsibility for your use of MetroEQ.", AxisFont, dsb, new RectangleF(leftX + Dimensions.Dp(6), y, innerW - Dimensions.Dp(12), discH), dsf);
        y += discH + Dimensions.Dp(8);

        int totalH = (y + scrollY) - bodyTop;
        maxScrollY = Math.Max(0, totalH - Math.Max(1, bodyBot - bodyTop));
        Anim.ClampScroll(this, "eqscroll", ref scrollY, ref scrollTarget, maxScrollY);
    }


}
