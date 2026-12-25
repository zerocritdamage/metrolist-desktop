using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

// Matches Refrences/statistic.mp4 layout: Hero + direct 2x2 Overview + interactive Activity calendar + scrollable 24h Listening habits
partial class TrackList
{
    void DrawStatsHeroRow(Graphics g, Row r, int i, int y)
    {
        int bw = BarW();
        int availW = Math.Max(220, Width - bw - Dimensions.Dp(28));
        int sx0 = (Width - bw - availW) / 2;

        if (!string.IsNullOrEmpty(r.StatsHeroSub))
        {
            Txt.Draw(g, r.StatsHeroSub, Theme.Small, Theme.Muted,
                new RectangleF(sx0 + Dimensions.Dp(2), y + Dimensions.Dp(2), availW - Dimensions.Dp(4), Dimensions.Dp(20)), 0);
        }

        float btnH = Dimensions.DpF(46f);
        RectangleF btnR = new RectangleF(sx0, y + Dimensions.DpF(30f), availW, btnH);
        r.StatsShuffleBounds = Rectangle.Round(btnR);

        bool hot = r.StatsShuffleBounds.Contains(frameMouse);
        bool prs = (downIdx == i && downKind == 27);
        M3Buttons.DrawButton(g, btnR, "Shuffle", Theme.BodyBold, IK.Shuffle, false,
            M3ButtonStyle.Filled, hot ? 1f : 0f, prs ? 1f : 0f, true);

        float divY = btnR.Bottom + Dimensions.DpF(12f);
        using (Pen divP = new Pen(Color.FromArgb(28, Theme.OutlineVariant), 1f))
            g.DrawLine(divP, sx0, divY, sx0 + availW, divY);
    }

    void DrawStatsPeriodRow(Graphics g, Row r, int i, int y)
    {
        if (r.Chips == null || r.Chips.Length == 0) return;
        int n = Math.Min(StatsPeriodMax, r.Chips.Length);
        if (r.ChipBounds == null || r.ChipBounds.Length != r.Chips.Length)
            r.ChipBounds = new Rectangle[r.Chips.Length];

        int bw = BarW();
        int availW = Math.Max(220, Width - bw - Dimensions.Dp(28));
        int sx0 = (Width - bw - availW) / 2;
        int rowH = Dimensions.Dp(56);
        float chipH = Dimensions.DpF(40f);
        float cy = y + (rowH - chipH) * 0.5f;

        string modeLbl = string.IsNullOrEmpty(r.StatsModeLabel) ? "Continuous" : r.StatsModeLabel;
        float padL = Dimensions.DpF(12f);
        float icoGap = Dimensions.DpF(3f);
        float icoSz = Dimensions.DpF(14f);
        float padR = Dimensions.DpF(10f);
        float groupGap = Dimensions.DpF(12f);
        float segGap = Math.Max(2f, Dimensions.DpF(2f));

        float maxSegTextW = 0f;
        for (int k = 0; k < n; k++)
        {
            float tw = (float)Math.Ceiling(Txt.MeasureExact(r.Chips[k], Theme.SmallBold));
            if (tw > maxSegTextW) maxSegTextW = tw;
        }
        float contTextW = (float)Math.Ceiling(Txt.MeasureExact("Continuous", Theme.SmallBold));
        float modeTextW = (float)Math.Ceiling(Txt.MeasureExact(modeLbl, Theme.SmallBold));
        float segNeededW = Math.Max(Dimensions.DpF(88f), maxSegTextW + Dimensions.DpF(24f));
        float contNeededW = padL + contTextW + icoGap + icoSz + padR;
        float capsuleW = Math.Max(segNeededW, contNeededW);
        float modeCurNeededW = padL + modeTextW + icoGap + icoSz + padR;
        float modeW = Math.Max(capsuleW, modeCurNeededW);

        float groupTotalW = n * capsuleW + Math.Max(0, n - 1) * segGap;
        float totalW = modeW + groupGap + groupTotalW;
        r.MaxScrollX = Math.Max(0, (int)Math.Ceiling(totalW - availW));
        if (r.ScrollX < 0f) r.ScrollX = 0f;
        if (r.ScrollX > r.MaxScrollX) r.ScrollX = r.MaxScrollX;

        Rectangle clipRect = new Rectangle(0, y, Math.Max(1, Width - bw), rowH);
        GraphicsState st = g.Save();
        g.SetClip(clipRect, CombineMode.Intersect);

        float cx = sx0 - r.ScrollX;
        RectangleF modeRf = new RectangleF(cx, cy, modeW, chipH);
        bool customActive = r.SelectedChip < 0;
        Color mContainer = customActive ? Theme.SecondaryContainer : Theme.SurfaceContainer;
        Color mContent = customActive ? Theme.OnSecondaryContainer : Theme.Text;
        bool mHot = modeRf.Contains(frameMouse) && !dragHoriz;
        bool mPrs = (downIdx == i && downKind == 29 && statsPeriodPressedIdx < 0 && modeRf.Contains(downPt));
        Color mFill = M3Buttons.ApplyStateLayer(mContainer, mContent, mHot ? 1f : 0f, mPrs ? 1f : 0f);
        using (SolidBrush mb = new SolidBrush(mFill))
            Gfx.FillRoundF(g, modeRf, chipH * 0.5f, mb);
        float modeContentW = Math.Min(modeRf.Width - Dimensions.DpF(12f), modeTextW + icoGap + icoSz);
        float modeContentX = modeRf.X + (modeRf.Width - modeContentW) * 0.5f;
        Txt.Draw(g, modeLbl, Theme.Small, mContent,
            new RectangleF(modeContentX, modeRf.Y, Math.Max(10f, modeTextW + 2f), modeRf.Height), 0);
        Ico.Draw(g, IK.Down,
            new RectangleF(modeContentX + modeContentW - icoSz, modeRf.Y + (modeRf.Height - icoSz) * 0.5f, icoSz, icoSz), mContent);
        RectangleF modeHit = RectangleF.Intersect(modeRf, clipRect);
        r.StatsModeBounds = (modeHit.Width > 2f && modeHit.Height > 2f) ? Rectangle.Round(modeHit) : Rectangle.Empty;

        float groupX = cx + modeW + groupGap;
        float maxExpand = Math.Min(Dimensions.DpF(12f), capsuleW * 0.16f);
        M3Buttons.ComputeConnectedSegmentRects(groupX, cy, capsuleW, chipH, n, segGap, statsPeriodPress, maxExpand, statsPeriodRectsF);

        float halfH = chipH * 0.5f;
        float innerRest = Dimensions.DpF(5f);
        for (int k = 0; k < n; k++)
        {
            RectangleF segRf = statsPeriodRectsF[k];
            if (segRf.Right < clipRect.Left - 2f || segRf.Left > clipRect.Right + 2f)
            {
                r.ChipBounds[k] = Rectangle.Empty;
                continue;
            }
            bool isSel = (k == r.SelectedChip);
            float actF = statsPeriodStateSynced ? Math.Max(0f, Math.Min(1f, statsPeriodAct[k])) : (isSel ? 1f : 0f);
            float hovF = statsPeriodStateSynced ? Math.Max(0f, Math.Min(1f, statsPeriodHover[k])) : ((segRf.Contains(frameMouse) && !dragHoriz) ? 1f : 0f);
            float prsF = statsPeriodStateSynced ? Math.Max(0f, Math.Min(1f, statsPeriodPress[k])) : 0f;
            float rL = statsPeriodStateSynced ? Math.Max(2f, Math.Min(halfH, statsPeriodCornerL[k])) : (isSel ? halfH : (k == 0 ? halfH : innerRest));
            float rR = statsPeriodStateSynced ? Math.Max(2f, Math.Min(halfH, statsPeriodCornerR[k])) : (isSel ? halfH : (k == n - 1 ? halfH : innerRest));
            Color cBg = Util.Lerp(Theme.SurfaceContainer, Theme.Accent, actF);
            Color cFg = Util.Lerp(Theme.Text, Theme.OnAccent, actF);
            M3Buttons.DrawConnectedSegment(g, segRf, rL, rR, cBg, cFg, hovF, prsF,
                true, null, false, 0f, r.Chips[k], actF > 0.5f ? Theme.SmallBold : Theme.Small);
            RectangleF segHit = RectangleF.Intersect(segRf, clipRect);
            r.ChipBounds[k] = (segHit.Width > 2f && segHit.Height > 2f) ? Rectangle.Round(segHit) : Rectangle.Empty;
        }
        for (int k = n; k < r.ChipBounds.Length; k++)
            r.ChipBounds[k] = Rectangle.Empty;

        g.Restore(st);
    }

    void DrawStatsSummaryRow(Graphics g, Row r, int i, int y)
    {
        if (r.StatLabels == null || r.StatValues == null) return;
        int n = Math.Min(4, Math.Min(r.StatLabels.Length, r.StatValues.Length));
        if (n <= 0) return;
        int bw = BarW();
        int availW = Math.Max(220, Width - bw - Dimensions.Dp(28));
        int sx0 = (Width - bw - availW) / 2;

        Txt.Draw(g, "Overview", Theme.TitleLarge, Theme.Text,
            new RectangleF(sx0 + Dimensions.Dp(2), y + Dimensions.Dp(4), availW - Dimensions.Dp(4), Dimensions.Dp(26)), 0);

        int gridTop = y + Dimensions.Dp(36);
        int gap = Dimensions.Dp(10);
        int cols = 2;
        int cardW = (availW - gap) / cols;
        int cardH = Dimensions.Dp(68);
        for (int k = 0; k < n; k++)
        {
            int col = k % cols;
            int row = k / cols;
            RectangleF cr = new RectangleF(sx0 + col * (cardW + gap), gridTop + row * (cardH + gap), cardW, cardH);
            using (SolidBrush cb = new SolidBrush(Theme.CardFill(false)))
                Gfx.FillRoundF(g, cr, Dimensions.DpF(16f), cb);

            float tx = cr.X + Dimensions.DpF(14f);
            float tw = Math.Max(30f, cr.Width - Dimensions.DpF(28f));
            Txt.Draw(g, r.StatLabels[k], Theme.Small, Theme.Muted, new RectangleF(tx, cr.Y + Dimensions.DpF(11f), tw, Dimensions.DpF(16f)), 0);
            Txt.Draw(g, r.StatValues[k], Theme.HeadlineSmall, Theme.Text, new RectangleF(tx, cr.Y + Dimensions.DpF(30f), tw, Dimensions.DpF(28f)), 0);
        }
    }

    void DrawStatsChartRow(Graphics g, Row r, int i, int y)
    {
        if (r.ChartMode == 1 && r.HeatmapCounts != null && r.HeatmapCounts.Length > 0)
        {
            DrawStatsHeatmapRow(g, r, y);
            return;
        }
        if (r.ChartValues == null || r.ChartValues.Length == 0) return;

        int bw = BarW();
        int availW = Math.Max(220, Width - bw - Dimensions.Dp(28));
        int sx0 = (Width - bw - availW) / 2;

        Txt.Draw(g, string.IsNullOrEmpty(r.ChartTitle) ? "Listening habits" : r.ChartTitle, Theme.TitleLarge, Theme.Text,
            new RectangleF(sx0 + Dimensions.Dp(2), y + Dimensions.Dp(2), availW - Dimensions.Dp(4), Dimensions.Dp(26)), 0);

        float cardTop = y + Dimensions.DpF(34f);
        float cardH = Dimensions.DpF(220f);
        RectangleF cardRf = new RectangleF(sx0, cardTop, availW, cardH);
        using (SolidBrush cb = new SolidBrush(Theme.CardFill(false)))
            Gfx.FillRoundF(g, cardRf, Dimensions.DpF(20f), cb);

        int n = r.ChartValues.Length;
        float maxVal = 0f;
        int peakIdx = 0;
        for (int k = 0; k < n; k++)
        {
            if (r.ChartValues[k] > maxVal)
            {
                maxVal = r.ChartValues[k];
                peakIdx = k;
            }
        }
        if (maxVal <= 0.001f) maxVal = 1f;
        int selH = (r.SelectedHourIdx >= 0 && r.SelectedHourIdx < n) ? r.SelectedHourIdx : peakIdx;
        int selCount = (int)Math.Round(r.ChartValues[selH]);

        // Header strip: Selected hour | Count Listens
        float padX = Dimensions.DpF(16f);
        float hdrY = cardRf.Y + Dimensions.DpF(8f);
        float hdrH = Dimensions.DpF(28f);
        Txt.Draw(g, WrappedCopyBuilder.FormatHourClock(selH), Theme.Small, Theme.Text,
            new RectangleF(cardRf.X + padX, hdrY, availW * 0.50f, hdrH), 0);

        string listensLbl = "Listens";
        float lw = Txt.MeasureExact(listensLbl, Theme.LabelSmall) + Dimensions.DpF(4f);
        Txt.Draw(g, listensLbl, Theme.LabelSmall, Theme.Muted,
            new RectangleF(cardRf.Right - padX - lw, hdrY + Dimensions.DpF(2f), lw, hdrH), 2);
        Txt.Draw(g, selCount.ToString(CultureInfo.InvariantCulture), Theme.TitleLarge, Theme.Text,
            new RectangleF(cardRf.Right - padX - lw - Dimensions.DpF(68f), hdrY - Dimensions.DpF(1f), Dimensions.DpF(64f), hdrH), 2);

        float divY = hdrY + hdrH + Dimensions.DpF(4f);
        using (Pen divP = new Pen(Color.FromArgb(28, Theme.OutlineVariant), 1f))
            g.DrawLine(divP, cardRf.X + padX, divY, cardRf.Right - padX, divY);

        // Plot metrics & Y axis
        float subLblY = divY + Dimensions.DpF(5f);
        Txt.Draw(g, "Listens", Theme.LabelSmall, Theme.Muted,
            new RectangleF(cardRf.X + padX, subLblY, Dimensions.DpF(60f), Dimensions.DpF(14f)), 0);

        float yAxisW = Dimensions.DpF(22f);
        float plotLeft = cardRf.X + padX + yAxisW;
        float plotRight = cardRf.Right - padX;
        float plotW = Math.Max(40f, plotRight - plotLeft);
        float plotTop = subLblY + Dimensions.DpF(24f);
        float plotBot = cardRf.Bottom - Dimensions.DpF(46f);
        float plotH = Math.Max(40f, plotBot - plotTop);

        int maxTick = Math.Max(2, (int)Math.Ceiling(maxVal));
        if (maxTick % 2 != 0) maxTick++;
        int midTick = maxTick / 2;
        Txt.Draw(g, maxTick.ToString(CultureInfo.InvariantCulture), Theme.LabelSmall, Theme.Muted,
            new RectangleF(cardRf.X + Dimensions.DpF(6f), plotTop - Dimensions.DpF(7f), yAxisW, Dimensions.DpF(14f)), 2);
        Txt.Draw(g, midTick.ToString(CultureInfo.InvariantCulture), Theme.LabelSmall, Theme.Muted,
            new RectangleF(cardRf.X + Dimensions.DpF(6f), plotTop + plotH * 0.5f - Dimensions.DpF(7f), yAxisW, Dimensions.DpF(14f)), 2);
        Txt.Draw(g, "0", Theme.LabelSmall, Theme.Muted,
            new RectangleF(cardRf.X + Dimensions.DpF(6f), plotBot - Dimensions.DpF(7f), yAxisW, Dimensions.DpF(14f)), 2);

        using (Pen gridP = new Pen(Color.FromArgb(32, Theme.OutlineVariant), 1f))
        {
            for (int gIdx = 0; gIdx < 3; gIdx++)
            {
                float gy = plotTop + plotH * (gIdx / 2f);
                g.DrawLine(gridP, plotLeft, gy, plotRight, gy);
            }
        }

        // Scrollable 24-hour bars
        float slotW = Dimensions.DpF(42f);
        float barW = Dimensions.DpF(24f);
        float totalContentW = n * slotW;
        r.MaxScrollX = Math.Max(0, (int)Math.Ceiling(totalContentW - plotW));
        if (r.ChartScrollInitPending)
        {
            r.ScrollX = Math.Max(0f, Math.Min(r.MaxScrollX, (selH + 0.5f) * slotW - plotW * 0.5f));
            r.TargetScrollX = r.ScrollX;
            r.ChartScrollInitPending = false;
        }
        if (r.ScrollX < 0f) r.ScrollX = 0f;
        if (r.ScrollX > r.MaxScrollX) r.ScrollX = r.MaxScrollX;

        if (r.ChartBarBounds == null || r.ChartBarBounds.Length != n)
            r.ChartBarBounds = new Rectangle[n];

        RectangleF clipRf = new RectangleF(plotLeft, plotTop - Dimensions.DpF(4f), plotW, (plotBot - plotTop) + Dimensions.DpF(32f));
        Color normBarCol = Theme.LightMode ? Color.FromArgb(145, 72, 82, 92) : Color.FromArgb(150, 146, 152, 160);
        Color selBarCol = Theme.LightMode ? Theme.Accent : Color.FromArgb(228, 232, 236);
        Color pillBgCol = Theme.LightMode ? Color.FromArgb(52, Theme.Accent) : Color.FromArgb(64, 210, 222, 232);

        GraphicsState st = g.Save();
        g.SetClip(clipRf, CombineMode.Intersect);
        for (int k = 0; k < n; k++)
        {
            float sx = plotLeft + k * slotW - r.ScrollX;
            if (sx + slotW < plotLeft - 4f || sx > plotRight + 4f)
            {
                r.ChartBarBounds[k] = Rectangle.Empty;
                continue;
            }
            float cx = sx + slotW * 0.5f;
            float val = r.ChartValues[k];
            bool isSel = (k == selH);
            if (val > 0f)
            {
                float frac = Math.Max(0f, Math.Min(1f, val / maxTick));
                float bh = Math.Max(Dimensions.DpF(6f), plotH * frac);
                RectangleF br = new RectangleF(cx - barW * 0.5f, plotBot - bh, barW, bh);
                using (SolidBrush bb = new SolidBrush(isSel ? selBarCol : normBarCol))
                    Gfx.FillRoundF(g, br, Dimensions.DpF(5f), bb);
            }

            if (isSel || k % 3 == 0)
            {
                string hLbl = k.ToString(CultureInfo.InvariantCulture);
                RectangleF lblR = new RectangleF(cx - Dimensions.DpF(16f), plotBot + Dimensions.DpF(5f), Dimensions.DpF(32f), Dimensions.DpF(18f));
                if (isSel)
                {
                    using (SolidBrush pb = new SolidBrush(pillBgCol))
                        Gfx.FillRoundF(g, lblR, lblR.Height * 0.5f, pb);
                }
                Txt.Draw(g, hLbl, Theme.LabelSmall, isSel ? Theme.Text : Theme.Muted, lblR, 1);
            }

            RectangleF hitRf = RectangleF.Intersect(new RectangleF(sx, plotTop, slotW, (plotBot - plotTop) + Dimensions.DpF(24f)), clipRf);
            r.ChartBarBounds[k] = hitRf.Width > 2f && hitRf.Height > 2f ? Rectangle.Round(hitRf) : Rectangle.Empty;
        }
        g.Restore(st);

        // "Hour" caption + bottom horizontal scroll progress track
        float trackY = cardRf.Bottom - Dimensions.DpF(10f);
        Txt.Draw(g, "Hour", Theme.LabelSmall, Theme.Muted,
            new RectangleF(plotLeft, plotBot + Dimensions.DpF(24f), plotW, Dimensions.DpF(13f)), 1);

        float trkH = Dimensions.DpF(3f);
        RectangleF trkRf = new RectangleF(plotLeft, trackY, plotW, trkH);
        r.ChartTrackBounds = Rectangle.Round(new RectangleF(plotLeft, trackY - Dimensions.DpF(6f), plotW, trkH + Dimensions.DpF(12f)));
        using (SolidBrush tb = new SolidBrush(Color.FromArgb(46, Theme.OutlineVariant)))
            Gfx.FillRoundF(g, trkRf, trkH * 0.5f, tb);
        if (r.MaxScrollX > 0)
        {
            float visFrac = Math.Max(0.18f, Math.Min(1f, plotW / Math.Max(1f, totalContentW)));
            float thumbW = plotW * visFrac;
            float thumbX = plotLeft + (plotW - thumbW) * (r.ScrollX / r.MaxScrollX);
            using (SolidBrush th = new SolidBrush(Color.FromArgb(145, Theme.Muted)))
                Gfx.FillRoundF(g, new RectangleF(thumbX, trackY, thumbW, trkH), trkH * 0.5f, th);
        }
        else
        {
            using (SolidBrush th = new SolidBrush(Color.FromArgb(110, Theme.Muted)))
                Gfx.FillRoundF(g, trkRf, trkH * 0.5f, th);
        }
    }

    void DrawStatsHeatmapRow(Graphics g, Row r, int y)
    {
        int bw = BarW();
        int availW = Math.Max(220, Width - bw - Dimensions.Dp(28));
        int sx0 = (Width - bw - availW) / 2;

        Txt.Draw(g, string.IsNullOrEmpty(r.ChartTitle) ? "Activity" : r.ChartTitle, Theme.TitleLarge, Theme.Text,
            new RectangleF(sx0 + Dimensions.Dp(2), y + Dimensions.Dp(2), availW - Dimensions.Dp(4), Dimensions.Dp(26)), 0);

        float cardTop = y + Dimensions.DpF(34f);
        float cardH = Dimensions.DpF(252f);
        RectangleF cardRf = new RectangleF(sx0, cardTop, availW, cardH);
        using (SolidBrush cb = new SolidBrush(Theme.CardFill(false)))
            Gfx.FillRoundF(g, cardRf, Dimensions.DpF(20f), cb);

        int[] counts = r.HeatmapCounts;
        int totalDays = counts.Length;
        DateTime startDt = r.HeatmapStartDate != DateTime.MinValue ? r.HeatmapStartDate.Date : DateTime.Today.AddDays(-(totalDays - 1));
        if (r.HeatmapCellBounds == null || r.HeatmapCellBounds.Length != totalDays)
            r.HeatmapCellBounds = new Rectangle[totalDays];

        int lastValid = totalDays - 1;
        while (lastValid > 0 && counts[lastValid] < 0) lastValid--;
        int sel = (r.SelectedDayIdx >= 0 && r.SelectedDayIdx < totalDays && counts[r.SelectedDayIdx] >= 0) ? r.SelectedDayIdx : lastValid;
        int selCount = (sel >= 0 && sel < totalDays && counts[sel] >= 0) ? counts[sel] : 0;

        // Top selected-day bar
        float padX = Dimensions.DpF(16f);
        float hdrY = cardRf.Y + Dimensions.DpF(8f);
        float hdrH = Dimensions.DpF(28f);
        string dateTxt = startDt.AddDays(Math.Max(0, sel)).ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
        Txt.Draw(g, dateTxt, Theme.Small, Theme.Text,
            new RectangleF(cardRf.X + padX, hdrY, availW * 0.65f, hdrH), 0);

        string listensLbl = "Listens";
        float lw = Txt.MeasureExact(listensLbl, Theme.LabelSmall) + Dimensions.DpF(4f);
        Txt.Draw(g, listensLbl, Theme.LabelSmall, Theme.Muted,
            new RectangleF(cardRf.Right - padX - lw, hdrY + Dimensions.DpF(2f), lw, hdrH), 2);
        Txt.Draw(g, selCount.ToString(CultureInfo.InvariantCulture), Theme.TitleLarge, Theme.Text,
            new RectangleF(cardRf.Right - padX - lw - Dimensions.DpF(62f), hdrY - Dimensions.DpF(1f), Dimensions.DpF(58f), hdrH), 2);

        float divY = hdrY + hdrH + Dimensions.DpF(4f);
        using (Pen divP = new Pen(Color.FromArgb(28, Theme.OutlineVariant), 1f))
            g.DrawLine(divP, cardRf.X + padX, divY, cardRf.Right - padX, divY);

        int rows = 7;
        int cols = Math.Max(1, (totalDays + rows - 1) / rows);
        int maxCnt = 1;
        for (int k = 0; k < totalDays; k++)
            if (counts[k] > maxCnt) maxCnt = counts[k];

        Color[] ramp = Theme.LightMode
            ? new Color[]
            {
                Color.FromArgb(215, 222, 228),
                Color.FromArgb(92, Theme.Accent),
                Color.FromArgb(148, Theme.Accent),
                Color.FromArgb(204, Theme.Accent),
                Theme.Accent
            }
            : new Color[]
            {
                Color.FromArgb(46, 52, 58),
                Color.FromArgb(96, 118, 128),
                Color.FromArgb(144, 166, 176),
                Color.FromArgb(186, 204, 212),
                Color.FromArgb(228, 236, 240)
            };

        float dowW = Dimensions.DpF(28f);
        float gap = Dimensions.DpF(4f);
        float monthY = divY + Dimensions.DpF(6f);
        float gridTop = monthY + Dimensions.DpF(16f);
        float legTop = cardRf.Bottom - Dimensions.DpF(40f);
        float availGridH = Math.Max(70f, legTop - Dimensions.DpF(10f) - gridTop);
        float availGridW = Math.Max(40f, cardRf.Width - padX * 2f - dowW - Dimensions.DpF(8f));
        float cell = Math.Max(Dimensions.DpF(8f), Math.Min(Dimensions.DpF(16f), Math.Min((availGridH - gap * 6f) / 7f, (availGridW - gap * Math.Max(0, cols - 1)) / cols)));
        float totalGridW = cols * cell + (cols - 1) * gap;
        float startX = cardRf.X + padX + dowW + Math.Max(0f, (availGridW - totalGridW) * 0.5f);

        // Day-of-week labels (Mon..Sun)
        string[] dows = new string[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        for (int row = 0; row < 7; row++)
        {
            float ry = gridTop + row * (cell + gap);
            Txt.Draw(g, dows[row], Theme.LabelSmall, Theme.Muted,
                new RectangleF(startX - dowW - Dimensions.DpF(6f), ry, dowW, cell), 2);
        }

        // Month labels
        int lastMonth = -1;
        for (int c = 0; c < cols; c++)
        {
            DateTime colDt = startDt.AddDays(c * 7);
            if (colDt.Month != lastMonth)
            {
                lastMonth = colDt.Month;
                float mx = startX + c * (cell + gap);
                Txt.Draw(g, colDt.ToString("MMM", CultureInfo.InvariantCulture), Theme.LabelSmall, Theme.Muted,
                    new RectangleF(mx - Dimensions.DpF(4f), monthY, Dimensions.DpF(32f), Dimensions.DpF(14f)), 0);
            }
        }

        // Calendar cells (skip negative future days)
        for (int c = 0; c < cols; c++)
        {
            for (int row = 0; row < rows; row++)
            {
                int idx = c * rows + row;
                if (idx >= totalDays) continue;
                int v = counts[idx];
                if (v < 0)
                {
                    r.HeatmapCellBounds[idx] = Rectangle.Empty;
                    continue;
                }
                int lvl = 0;
                if (v > 0)
                {
                    float ratio = v / (float)maxCnt;
                    lvl = ratio > 0.75f ? 4 : (ratio > 0.50f ? 3 : (ratio > 0.25f ? 2 : 1));
                }
                RectangleF cr = new RectangleF(startX + c * (cell + gap), gridTop + row * (cell + gap), cell, cell);
                using (SolidBrush sb = new SolidBrush(ramp[lvl]))
                    Gfx.FillRoundF(g, cr, Dimensions.DpF(3.5f), sb);
                if (idx == sel)
                {
                    using (Pen ringP = new Pen(Theme.Text, Math.Max(1.4f, Dimensions.DpF(1.7f))))
                        g.DrawEllipse(ringP, cr.X - 2.6f, cr.Y - 2.6f, cr.Width + 5.2f, cr.Height + 5.2f);
                }
                r.HeatmapCellBounds[idx] = Rectangle.Round(RectangleF.Inflate(cr, gap * 0.5f, gap * 0.5f));
            }
        }

        // Bottom legend: Less / More above 5 [swatch] value items
        Txt.Draw(g, "Less", Theme.LabelSmall, Theme.Text,
            new RectangleF(cardRf.X + padX, legTop, Dimensions.DpF(40f), Dimensions.DpF(14f)), 0);
        Txt.Draw(g, "More", Theme.LabelSmall, Theme.Text,
            new RectangleF(cardRf.Right - padX - Dimensions.DpF(40f), legTop, Dimensions.DpF(40f), Dimensions.DpF(14f)), 2);

        float legRowY = legTop + Dimensions.DpF(16f);
        float legSq = Dimensions.DpF(9f);
        float slotStep = (cardRf.Width - padX * 2f) / 5f;
        int[] thresholds = new int[]
        {
            0,
            Math.Max(1, (int)Math.Round(maxCnt * 0.25f)),
            Math.Max(1, (int)Math.Round(maxCnt * 0.50f)),
            Math.Max(1, (int)Math.Round(maxCnt * 0.75f)),
            maxCnt
        };
        for (int s = 0; s < 5; s++)
        {
            float lx = cardRf.X + padX + s * slotStep;
            RectangleF lr = new RectangleF(lx, legRowY + Dimensions.DpF(2f), legSq, legSq);
            using (SolidBrush sb = new SolidBrush(ramp[s]))
                Gfx.FillRoundF(g, lr, Dimensions.DpF(2f), sb);
            Txt.Draw(g, thresholds[s].ToString(CultureInfo.InvariantCulture), Theme.LabelSmall, Theme.Muted,
                new RectangleF(lr.Right + Dimensions.DpF(4f), legRowY, Math.Max(16f, slotStep - legSq - Dimensions.DpF(8f)), Dimensions.DpF(14f)), 0);
        }
    }
}
