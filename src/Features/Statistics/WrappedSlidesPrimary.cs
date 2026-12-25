using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

static partial class WrappedCardRenderer
{
    static void RenderIntroSlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        float stageH = Math.Min(inner.Height * 0.56f, full.Height * 0.54f);
        RectangleF stage = new RectangleF(full.X, inner.Y + 4f * s, full.Width, stageH);
        float fTop = full.Height > 1f ? Clamp01((stage.Top - full.Y) / full.Height) : 0f;
        float fBot = full.Height > 1f ? Clamp01((stage.Bottom - full.Y) / full.Height) : 0.5f;
        DrawSunburst(g, stage, stage.X + stage.Width * 0.5f, stage.Y + stage.Height * 0.48f, pal.PatternCol,
            Util.Lerp(pal.BgTop, pal.BgBot, fTop), Util.Lerp(pal.BgTop, pal.BgBot, fBot), 10, t * 10f);

        Bitmap aBmp = (snap.TopArtists != null && snap.TopArtists.Count > 0) ? snap.TopArtists[0].Art : null;
        Bitmap tBmp = (snap.TopTracks != null && snap.TopTracks.Count > 0) ? snap.TopTracks[0].Art : null;
        Bitmap albBmp = (snap.TopAlbums != null && snap.TopAlbums.Count > 0)
            ? snap.TopAlbums[0].Art
            : ((snap.TopTracks != null && snap.TopTracks.Count > 1) ? snap.TopTracks[1].Art : null);

        float szMain = Math.Min(stage.Width * 0.40f, stage.Height * 0.54f);
        float szSmall = szMain * 0.64f;
        RectangleF rLeft = new RectangleF(stage.X + pad - 2f * s, stage.Y + stage.Height * 0.14f, szSmall, szSmall);
        RectangleF rCenter = new RectangleF(stage.X + (stage.Width - szMain) * 0.5f, stage.Y + (stage.Height - szMain) * 0.52f, szMain, szMain);
        RectangleF rRight = new RectangleF(stage.Right - pad - szSmall + 2f * s, stage.Bottom - szSmall - 12f * s, szSmall, szSmall);

        DrawExpressiveArt(g, aBmp, rLeft, 1, Color.Transparent, 0f, pal.CardBg, IK.Person, pal.Ink, t * 14f, 1f);
        DrawExpressiveArt(g, albBmp, rRight, 3, Color.Transparent, 0f, pal.CardBg, IK.Disc, pal.Ink, t * 16f, 1f);
        DrawExpressiveArt(g, tBmp, rCenter, 2, Color.Transparent, 0f, pal.CardBg, IK.Note, pal.Ink, -t * 10f, 1f);

        using (Font fTag = Px("Segoe UI Semibold", 13.5f * s, FontStyle.Bold))
        using (Font fYear = Px("Segoe UI", 68f * s, FontStyle.Bold))
        using (Font fChip = Px("Segoe UI Semibold", 11.5f * s, FontStyle.Bold))
        {
            float y = stage.Bottom + 10f * s;
            DrawTiltedTag(g, inner.X + pad, y, "You pressed play.", -2f, fTag, pal.PillBg, pal.PillFg, s);
            y += 32f * s;

            string hero = string.IsNullOrEmpty(snap.DisplayYear) ? DateTime.Now.Year.ToString(CultureInfo.InvariantCulture) : snap.DisplayYear;
            Txt.Draw(g, hero, fYear, pal.Ink, new RectangleF(inner.X + pad - 3f * s, y, inner.Width - pad * 2f + 6f * s, 76f * s), 0);
            y += 84f * s;

            string[] chips = new string[]
            {
                snap.TotalPlays + (snap.TotalPlays == 1 ? " play" : " plays"),
                snap.UniqueArtists + (snap.UniqueArtists == 1 ? " artist" : " artists"),
                snap.UniqueAlbums + (snap.UniqueAlbums == 1 ? " album" : " albums")
            };
            DrawChipWrapRow(g, inner.X + pad, y, inner.Width - pad * 2f, chips, fChip, pal.PillBg, pal.PillFg, s);
        }
    }

    static void RenderTimeSlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        float dialD = Math.Min(inner.Width - pad * 2.2f, Math.Min(215f * s, inner.Height * 0.48f));
        float cx = inner.X + inner.Width * 0.5f;
        float cy = inner.Y + 26f * s + dialD * 0.5f;
        float rOuter = dialD * 0.5f;
        float wavePos = (t * 13.5f) % 60f;
        using (Pen pMinor = new Pen(Color.FromArgb(160, pal.Ink.R, pal.Ink.G, pal.Ink.B), Math.Max(1.2f, 1.8f * s)))
        using (Pen pMajor = new Pen(pal.Ink, Math.Max(2f, 3.0f * s)))
        {
            pMinor.StartCap = LineCap.Round; pMinor.EndCap = LineCap.Round;
            pMajor.StartCap = LineCap.Round; pMajor.EndCap = LineCap.Round;
            for (int i = 0; i < 60; i++)
            {
                bool major = (i % 5 == 0);
                float boost = 0f;
                if (animSec >= 0f)
                {
                    float d = Math.Abs(i - wavePos);
                    if (d > 30f) d = 60f - d;
                    if (d < 6f) boost = (float)Math.Cos((d / 6f) * (Math.PI * 0.5));
                }
                double ang = (i * 6.0 - 90.0) * Math.PI / 180.0;
                float rIn = rOuter - ((major ? 14f : 7f) + boost * 3.5f) * s;
                float rOut = rOuter + boost * 4.0f * s;
                float c = (float)Math.Cos(ang);
                float sn = (float)Math.Sin(ang);
                if (boost > 0.02f)
                {
                    int baseA = major ? 255 : 160;
                    int a = (int)Math.Round(Math.Min(255f, baseA + boost * (255 - baseA)));
                    float thk = (major ? 3.0f : 1.8f) * s + boost * 0.9f * s;
                    using (Pen pb = new Pen(Color.FromArgb(a, pal.Ink.R, pal.Ink.G, pal.Ink.B), Math.Max(1.2f, thk)))
                    {
                        pb.StartCap = LineCap.Round; pb.EndCap = LineCap.Round;
                        g.DrawLine(pb, cx + c * rIn, cy + sn * rIn, cx + c * rOut, cy + sn * rOut);
                    }
                }
                else
                {
                    g.DrawLine(major ? pMajor : pMinor, cx + c * rIn, cy + sn * rIn, cx + c * rOut, cy + sn * rOut);
                }
            }
        }

        long totalMins = (long)Math.Round(snap.TotalSeconds / 60.0);
        long shownMins = animSec < 0f ? totalMins : (long)Math.Round(totalMins * (0.70f + 0.30f * EaseEntrance(animSec, 0.0f, 0.55f)));
        using (Font fNum = Px("Segoe UI", 48f * s, FontStyle.Bold))
        using (Font fSub = Px("Segoe UI Semibold", 15f * s, FontStyle.Bold))
        using (Font fTag = Px("Segoe UI Semibold", 13.5f * s, FontStyle.Bold))
        using (Font fChip = Px("Segoe UI Semibold", 11.5f * s, FontStyle.Bold))
        using (Font fFoot = Px("Segoe UI", 10f * s, FontStyle.Regular))
        {
            Txt.Draw(g, shownMins.ToString(CultureInfo.InvariantCulture), fNum, pal.Ink,
                new RectangleF(cx - rOuter * 0.8f, cy - 30f * s, rOuter * 1.6f, 60f * s), 1);

            float y = cy + rOuter + 14f * s;
            Txt.Draw(g, "minutes listened", fSub, pal.Ink, new RectangleF(inner.X + pad, y, inner.Width - pad * 2f, 24f * s), 1);
            y += 38f * s;

            DrawTiltedTag(g, inner.X + pad, y, "Time well spent", -1.5f, fTag, pal.PillBg, pal.PillFg, s);
            y += 36f * s;

            DrawChipWrapRow(g, inner.X + pad, y, inner.Width - pad * 2f,
                new string[] { WrappedCopyBuilder.FormatHoursMinutes(snap.TotalSeconds) },
                fChip, pal.PillBg, pal.PillFg, s);
            y += 40f * s;

            RectangleF waveR = new RectangleF(inner.X + pad, y, inner.Width - pad * 2f, 16f * s);
            float fillProg = animSec < 0f ? 1f : Anim.OutQuart(Clamp01((t - 0.10f) / 0.95f));
            float ampScale = animSec < 0f ? 0f : (1f - Clamp01((t - 1.05f) / 0.45f));
            DrawWavyFillBar(g, waveR, fillProg, ampScale, t, pal.Ink, Color.FromArgb(40, pal.Ink), Math.Max(2f, 3.2f * s));
            y += 24f * s;

            int rec = snap.RecordedPlays > 0 ? snap.RecordedPlays : (int)Math.Min(int.MaxValue, snap.TotalPlays);
            int comb = snap.CombinedPlays > 0 ? snap.CombinedPlays : rec;
            string foot = "Based on " + rec + " plays with recorded durations, out of " + comb + " combined plays.";
            DrawWrapped(g, foot, fFoot, pal.Muted, new RectangleF(inner.X + pad, y, inner.Width - pad * 2f, 34f * s), StringAlignment.Near);
        }
    }

    static void RenderPeakHourSlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        float stageH = Math.Min(inner.Height * 0.56f, full.Height * 0.52f);
        RectangleF stage = new RectangleF(full.X, inner.Y + 6f * s, full.Width, stageH);
        DrawWavyLines(g, stage, Color.FromArgb(145, pal.PatternCol.R, pal.PatternCol.G, pal.PatternCol.B), 9, 5.5f * s, 46f * s, 2.2f * s, t * 28f * s);

        float cardW = inner.Width - pad * 2f;
        float cardH = Math.Min(stage.Height * 0.72f, 198f * s);
        RectangleF cardR = new RectangleF(inner.X + pad, stage.Y + (stage.Height - cardH) * 0.5f, cardW, cardH);
        using (SolidBrush cb = new SolidBrush(pal.CardBg))
            Gfx.FillRoundF(g, cardR, 18f * s, cb);
        using (Pen cp = new Pen(pal.CardBorder, Math.Max(1.5f, 2.2f * s)))
        using (GraphicsPath gp = Gfx.RoundF(cardR, 18f * s))
            g.DrawPath(cp, gp);

        float plotL = cardR.X + 14f * s;
        float plotR = cardR.Right - 14f * s;
        float plotT = cardR.Y + 20f * s;
        float plotB = cardR.Bottom - 26f * s;
        float plotW = Math.Max(20f, plotR - plotL);
        float plotH = Math.Max(20f, plotB - plotT);

        using (Pen dash = new Pen(Color.FromArgb(115, pal.Ink.R, pal.Ink.G, pal.Ink.B), 1f))
        {
            dash.DashStyle = DashStyle.Dash;
            g.DrawLine(dash, plotL, plotT, plotR, plotT);
        }

        int maxVal = 1;
        if (snap.HourlyPlays != null)
        {
            for (int h = 0; h < Math.Min(24, snap.HourlyPlays.Length); h++)
                if (snap.HourlyPlays[h] > maxVal) maxVal = snap.HourlyPlays[h];
        }

        float slotW = plotW / 24f;
        float bw = Math.Max(2f * s, slotW - 3f * s);
        using (SolidBrush bNorm = new SolidBrush(Color.FromArgb(95, pal.Ink.R, pal.Ink.G, pal.Ink.B)))
        using (SolidBrush bPeak = new SolidBrush(pal.Ink))
        {
            for (int h = 0; h < 24; h++)
            {
                int v = (snap.HourlyPlays != null && h < snap.HourlyPlays.Length) ? snap.HourlyPlays[h] : 0;
                float barGrow = 0.35f + 0.65f * EaseEntrance(animSec, h * 0.01f, 0.38f);
                float bh = (v > 0 ? Math.Max(3f * s, plotH * (v / (float)maxVal)) : 2f * s) * barGrow;
                if (bh < 1f) continue;
                RectangleF br = new RectangleF(plotL + h * slotW + (slotW - bw) * 0.5f, plotB - bh, bw, bh);
                Gfx.FillRoundF(g, br, bw * 0.35f, (h == snap.PeakHour && v > 0) ? bPeak : bNorm);
            }
        }

        using (Font fAxis = Px("Segoe UI Semibold", 8.5f * s, FontStyle.Bold))
        using (Font fTag = Px("Segoe UI Semibold", 13.5f * s, FontStyle.Bold))
        using (Font fHour = Px("Segoe UI", 44f * s, FontStyle.Bold))
        using (Font fChip = Px("Segoe UI Semibold", 11.5f * s, FontStyle.Bold))
        {
            string[] axLbl = new string[] { "12:00 AM", "6:00 AM", "12:00 PM", "6:00 PM" };
            int[] axIdx = new int[] { 0, 6, 12, 18 };
            for (int i = 0; i < axLbl.Length; i++)
            {
                float ax = plotL + axIdx[i] * slotW;
                Txt.Draw(g, axLbl[i], fAxis, pal.Muted, new RectangleF(ax - 18f * s, plotB + 6f * s, 56f * s, 14f * s), i == 0 ? 0 : 1);
            }

            float y = stage.Bottom + 16f * s;
            DrawTiltedTag(g, inner.X + pad, y, "Your peak hour", -1.5f, fTag, pal.PillBg, pal.PillFg, s);
            y += 38f * s;

            string peakLbl = string.IsNullOrEmpty(snap.PeakHourFullLabel) ? snap.PeakHourLabel : snap.PeakHourFullLabel;
            Txt.Draw(g, peakLbl, fHour, pal.Ink, new RectangleF(inner.X + pad, y, inner.Width - pad * 2f, 54f * s), 0);
            y += 62f * s;

            int pkPlays = snap.PeakHourPlays > 0 ? snap.PeakHourPlays
                : (snap.PeakHour >= 0 && snap.HourlyPlays != null && snap.PeakHour < snap.HourlyPlays.Length ? snap.HourlyPlays[snap.PeakHour] : 0);
            DrawChipWrapRow(g, inner.X + pad, y, inner.Width - pad * 2f,
                new string[] { pkPlays + (pkPlays == 1 ? " play" : " plays") },
                fChip, pal.PillBg, pal.PillFg, s);
        }
    }

    static void RenderTopSongSlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        StatsShareEntry top = (snap.TopTracks != null && snap.TopTracks.Count > 0) ? snap.TopTracks[0] : null;
        float discD = Math.Min(inner.Width * 0.68f, Math.Min(204f * s, inner.Height * 0.43f));
        float cx = inner.X + inner.Width * 0.5f;
        float cy = inner.Y + 8f * s + discD * 0.5f;
        Color vinylCol = pal.IsLight ? Color.FromArgb(46, 56, 66) : Color.FromArgb(220, 232, 238);
        Color grooveCol = pal.IsLight ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(28, 30, 44, 54);
        Gfx.DrawVinylDisc(g, cx, cy, discD, vinylCol, grooveCol, t * 24f);

        float covSz = discD * 0.48f;
        RectangleF covR = new RectangleF(cx - covSz * 0.5f, cy - covSz * 0.5f, covSz, covSz);
        DrawExpressiveArt(g, top != null ? top.Art : null, covR, 1, Color.Transparent, 0f, pal.CardBg, IK.Note, pal.Ink, t * 14f, 1f);

        using (Font fBadge = Px("Segoe UI Semibold", 18f * s, FontStyle.Bold))
        using (Font fTag = Px("Segoe UI Semibold", 13f * s, FontStyle.Bold))
        using (Font fTitle = Px("Segoe UI", 28f * s, FontStyle.Bold))
        using (Font fChip = Px("Segoe UI Semibold", 11f * s, FontStyle.Bold))
        using (Font fRank = Px("Segoe UI Semibold", 15f * s, FontStyle.Bold))
        using (Font fRowT = Px("Segoe UI Semibold", 12.5f * s, FontStyle.Bold))
        using (Font fRowS = Px("Segoe UI", 10f * s, FontStyle.Regular))
        {
            DrawScallopedBadge(g, cx + discD * 0.44f, cy - discD * 0.36f, 44f * s, "1", fBadge, pal.BadgeBg, pal.BadgeFg, t * 18f, 1f);

            float y = cy + discD * 0.5f + 14f * s;
            DrawTiltedTag(g, inner.X + pad, y, "Your top song", -1.5f, fTag, pal.PillBg, pal.PillFg, s);
            y += 32f * s;

            string title = top != null ? (top.Title ?? "No songs yet") : "No songs yet";
            Txt.Draw(g, title, fTitle, pal.Ink, new RectangleF(inner.X + pad, y, inner.Width - pad * 2f, 36f * s), 0);
            y += 40f * s;

            List<string> chips = new List<string>();
            if (top != null)
            {
                if (!string.IsNullOrEmpty(top.Artist)) chips.Add(top.Artist);
                chips.Add(top.Plays + (top.Plays == 1 ? " time" : " times"));
                chips.Add(WrappedCopyBuilder.FormatHoursMinutes(top.Seconds));
            }
            float afterChips = DrawChipWrapRow(g, inner.X + pad, y, inner.Width - pad * 2f, chips.ToArray(), fChip, pal.PillBg, pal.PillFg, s);
            float listTop = afterChips + 12f * s;
            DrawRankedMiniList(g, new RectangleF(inner.X + pad, listTop, inner.Width - pad * 2f, Math.Max(0f, inner.Bottom - listTop)),
                snap.TopTracks, false, pal, s, fRank, fRowT, fRowS, -1f);
        }
    }

    static void RenderStreakSlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        float stageH = Math.Min(inner.Height * 0.46f, full.Height * 0.44f);
        RectangleF stage = new RectangleF(full.X, inner.Y + 4f * s, full.Width, stageH);
        DrawZigzagLines(g, stage, pal.PatternCol, 8, 5.5f * s, 26f * s, 2f * s, t * 22f * s);

        float eCard = EaseEntrance(animSec, 0.05f, 0.34f);
        float cardW = inner.Width - pad * 2f;
        float cardH = Math.Min(stage.Height * 0.86f, 200f * s);
        RectangleF cardR = new RectangleF(inner.X + pad, stage.Y + (stage.Height - cardH) * 0.5f + (1f - eCard) * 12f * s, cardW, cardH);
        using (SolidBrush cb = new SolidBrush(Fade(pal.CardBg, eCard)))
            Gfx.FillRoundF(g, cardR, 18f * s, cb);
        using (Pen cp = new Pen(Fade(pal.CardBorder, eCard), Math.Max(1.5f, 2.2f * s)))
        using (GraphicsPath gp = Gfx.RoundF(cardR, 18f * s))
            g.DrawPath(cp, gp);

        // 4x3 year dot calendar with progressive monthly reveal
        int yr = snap.CalendarYear >= 1970 ? snap.CalendarYear : DateTime.Now.Year;
        float mPad = 12f * s;
        float cellW = (cardR.Width - mPad * 2f) / 4f;
        float cellH = (cardR.Height - mPad * 2f) / 3f;
        using (Font fMo = Px("Segoe UI Semibold", 8f * s, FontStyle.Bold))
        using (SolidBrush bNone = new SolidBrush(Fade(Color.FromArgb(46, pal.Ink.R, pal.Ink.G, pal.Ink.B), eCard)))
        {
            for (int m = 0; m < 12; m++)
            {
                int col = m % 4;
                int row = m / 4;
                float mx = cardR.X + mPad + col * cellW;
                float my = cardR.Y + mPad + row * cellH;
                DateTime first = new DateTime(yr, m + 1, 1);
                Txt.Draw(g, first.ToString("MMM", CultureInfo.InvariantCulture), fMo, Fade(pal.Ink, eCard), new RectangleF(mx + 2f * s, my, cellW - 4f * s, 11f * s), 0);

                float eMo = EaseEntrance(animSec, 0.08f + m * 0.04f, 0.28f);
                int daysInMo = DateTime.DaysInMonth(yr, m + 1);
                int startDow = (int)first.DayOfWeek;
                float gridTop = my + 12f * s;
                float dotStepX = (cellW - 8f * s) / 7f;
                float dotStepY = Math.Min(dotStepX, (cellH - 15f * s) / 6f);
                float dotD = Math.Max(2.2f * s, Math.Min(dotStepX, dotStepY) * 0.72f);

                using (SolidBrush bPlay = new SolidBrush(Fade(Color.FromArgb(135, pal.Ink.R, pal.Ink.G, pal.Ink.B), eCard * eMo)))
                using (SolidBrush bStreak = new SolidBrush(Fade(pal.Ink, eCard * eMo)))
                {
                    for (int d = 1; d <= daysInMo; d++)
                    {
                        int slot = startDow + (d - 1);
                        int dc = slot % 7;
                        int dr = slot / 7;
                        int doy = first.AddDays(d - 1).DayOfYear - 1;
                        byte state = (snap.YearDayStates != null && doy >= 0 && doy < snap.YearDayStates.Length) ? snap.YearDayStates[doy] : (byte)0;
                        SolidBrush br = state == 2 ? bStreak : (state == 1 ? bPlay : bNone);
                        float dx = mx + 3f * s + dc * dotStepX;
                        float dy = gridTop + dr * dotStepY;
                        g.FillEllipse(br, dx, dy, dotD, dotD);
                    }
                }
            }
        }

        using (Font fTag = Px("Segoe UI Semibold", 13f * s, FontStyle.Bold))
        using (Font fBig = Px("Segoe UI", 42f * s, FontStyle.Bold))
        using (Font fChip = Px("Segoe UI Semibold", 11f * s, FontStyle.Bold))
        {
            float y = stage.Bottom + 12f * s;
            float eT1 = EaseEntrance(animSec, 0.14f, 0.30f);
            if (eT1 > 0.01f)
                DrawTiltedTag(g, inner.X + pad, y + (1f - eT1) * 10f * s, "Your longest streak", -1.5f, fTag, Fade(pal.PillBg, eT1), Fade(pal.PillFg, eT1), s);
            y += 32f * s;

            long streakNum = CountUp(snap.LongestStreak, animSec, 0.14f, 0.60f);
            Txt.Draw(g, streakNum + (snap.LongestStreak == 1 ? " day" : " days"), fBig, Fade(pal.Ink, eT1),
                new RectangleF(inner.X + pad, y, inner.Width - pad * 2f, 48f * s), 0);
            y += 50f * s;

            float eR = EaseEntrance(animSec, 0.28f, 0.32f);
            if (eR > 0.01f)
            {
                string rangeTxt = (snap.StreakStartDate != DateTime.MinValue && snap.StreakEndDate != DateTime.MinValue)
                    ? (snap.StreakStartDate.ToString("ddd, MMM d", CultureInfo.InvariantCulture) + " \u2013 " +
                       snap.StreakEndDate.ToString("ddd, MMM d, yyyy", CultureInfo.InvariantCulture))
                    : (snap.ActiveDays + (snap.ActiveDays == 1 ? " active day" : " active days"));
                DrawChipWrapRow(g, inner.X + pad, y + (1f - eR) * 8f * s, inner.Width - pad * 2f, new string[] { rangeTxt }, fChip, Fade(pal.PillBg, eR), Fade(pal.PillFg, eR), s);
            }
            y += 36f * s;

            float eT2 = EaseEntrance(animSec, 0.36f, 0.32f);
            if (eT2 > 0.01f)
                DrawTiltedTag(g, inner.X + pad, y + (1f - eT2) * 10f * s, "Your longest session", 1.2f, fTag, Fade(pal.PillBg, eT2), Fade(pal.PillFg, eT2), s);
            y += 32f * s;

            float eS = EaseEntrance(animSec, 0.44f, 0.32f);
            long sessSec = snap.LongestSessionSeconds > 0 ? snap.LongestSessionSeconds : Math.Min(snap.TotalSeconds, 1800L);
            Txt.Draw(g, WrappedCopyBuilder.FormatHoursMinutes(sessSec), fBig, Fade(pal.Ink, eS),
                new RectangleF(inner.X + pad, y + (1f - eS) * 10f * s, inner.Width - pad * 2f, 46f * s), 0);
            y += 48f * s;

            float eSC = EaseEntrance(animSec, 0.56f, 0.30f);
            if (eSC > 0.01f)
            {
                List<string> sChips = new List<string>();
                if (snap.LongestSessionPlays > 0)
                    sChips.Add(snap.LongestSessionPlays + (snap.LongestSessionPlays == 1 ? " play" : " plays"));
                if (snap.LongestSessionDate != DateTime.MinValue)
                    sChips.Add(snap.LongestSessionDate.ToString("ddd, MMM d, yyyy", CultureInfo.InvariantCulture));
                if (sChips.Count == 0)
                    sChips.Add(snap.TotalPlays + " total plays");
                DrawChipWrapRow(g, inner.X + pad, y + (1f - eSC) * 8f * s, inner.Width - pad * 2f, sChips.ToArray(), fChip, Fade(pal.PillBg, eSC), Fade(pal.PillFg, eSC), s);
            }
        }
    }

    static void RenderTopArtistSlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        StatsShareEntry top = (snap.TopArtists != null && snap.TopArtists.Count > 0) ? snap.TopArtists[0] : null;
        using (Font fBadge = Px("Segoe UI Semibold", 18f * s, FontStyle.Bold))
        using (Font fTag = Px("Segoe UI Semibold", 13f * s, FontStyle.Bold))
        using (Font fTitle = Px("Segoe UI", 34f * s, FontStyle.Bold))
        using (Font fChip = Px("Segoe UI Semibold", 11f * s, FontStyle.Bold))
        using (Font fRank = Px("Segoe UI Semibold", 15f * s, FontStyle.Bold))
        using (Font fRowT = Px("Segoe UI Semibold", 12.5f * s, FontStyle.Bold))
        using (Font fRowS = Px("Segoe UI", 10f * s, FontStyle.Regular))
        {
            float y = inner.Y + 4f * s;
            float eTag = EaseEntrance(animSec, 0.06f, 0.32f);
            if (eTag > 0.01f)
                DrawTiltedTag(g, inner.X + pad, y + (1f - eTag) * 10f * s, "Your top artist", -1.5f, fTag, Fade(pal.PillBg, eTag), Fade(pal.PillFg, eTag), s);
            y += 32f * s;

            float eTi = EaseEntrance(animSec, 0.14f, 0.34f);
            string name = top != null ? (top.Title ?? "No artists yet") : "No artists yet";
            Txt.Draw(g, name, fTitle, Fade(pal.Ink, eTi), new RectangleF(inner.X + pad, y + (1f - eTi) * 12f * s, inner.Width - pad * 2f, 42f * s), 0);
            y += 48f * s;

            float bandH = Math.Min(inner.Height * 0.42f, 195f * s);
            RectangleF band = new RectangleF(full.X, y, full.Width, bandH);
            float cx = band.X + band.Width * 0.5f;
            float cy = band.Y + band.Height * 0.5f;
            DrawConcentricRings(g, band, cx, cy, Color.FromArgb(145, pal.Ink.R, pal.Ink.G, pal.Ink.B), Color.FromArgb(42, pal.BgBot.R, pal.BgBot.G, pal.BgBot.B), 16f * s, t * 22f * s);

        float avSz = Math.Min(148f * s, bandH * 0.78f);
        RectangleF avR = new RectangleF(cx - avSz * 0.5f, cy - avSz * 0.5f, avSz, avSz);
        DrawExpressiveArt(g, top != null ? top.Art : null, avR, 0, pal.Ink, 3f * s, pal.CardBg, IK.Person, pal.Ink, 0f, 1f);
        DrawScallopedBadge(g, avR.Right - 6f * s, avR.Top + 12f * s, 44f * s, "1", fBadge, pal.BadgeBg, pal.BadgeFg, t * 18f, 1f);

        y = band.Bottom + 14f * s;
        List<string> chips = new List<string>();
        if (top != null)
        {
            chips.Add(top.Plays + (top.Plays == 1 ? " time" : " times"));
            chips.Add(WrappedCopyBuilder.FormatHoursMinutes(top.Seconds));
        }
        float afterChips = DrawChipWrapRow(g, inner.X + pad, y, inner.Width - pad * 2f, chips.ToArray(), fChip, pal.PillBg, pal.PillFg, s);
        float listTop = afterChips + 12f * s;
        DrawRankedMiniList(g, new RectangleF(inner.X + pad, listTop, inner.Width - pad * 2f, Math.Max(0f, inner.Bottom - listTop)),
            snap.TopArtists, true, pal, s, fRank, fRowT, fRowS, -1f);
        }
    }
}
