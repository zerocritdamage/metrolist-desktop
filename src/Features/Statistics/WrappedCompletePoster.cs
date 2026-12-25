using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

static partial class WrappedCardRenderer
{
    public static void RenderCompletePoster(
        Graphics g, RectangleF dst, WrappedSnapshot snap,
        int themeIdx, float scale, bool fullBleed)
    {
        if (g == null || dst.Width < 24f || dst.Height < 24f) return;
        float s = Math.Max(0.25f, scale);

        SlidePalette lightPal = ResolvePalette(snap, 10, themeIdx);
        SlidePalette darkPal = ResolvePalette(snap, 0, themeIdx);
        Color outerBg = lightPal.BgTop;
        Color lightCardBg = Util.Lerp(lightPal.BgTop, Color.White, 0.28f);
        Color darkBoxBg = (themeIdx == 1)
            ? darkPal.BgBot
            : (themeIdx == 2 ? Color.FromArgb(30, 34, 42) : Color.FromArgb(54, 60, 65));
        Color darkInk = (themeIdx == 1) ? darkPal.Ink : Color.FromArgb(242, 246, 250);
        Color darkMuted = Color.FromArgb(182, darkInk.R, darkInk.G, darkInk.B);

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        float cornerR = fullBleed ? 0f : (16f * s);
        using (GraphicsPath clipPath = cornerR > 0.5f ? Gfx.RoundF(dst, cornerR) : null)
        {
            if (clipPath != null) g.SetClip(clipPath, CombineMode.Intersect);
            else g.SetClip(dst, CombineMode.Intersect);

            using (SolidBrush bgBr = new SolidBrush(outerBg))
                g.FillRectangle(bgBr, dst);

            if (snap != null)
            {
                float pad = 12f * s;
                float gap = 5f * s;
                float innerW = dst.Width - pad * 2f;
                float availH = dst.Height - pad * 2f;

                float hdrH = availH * 0.125f;
                float kpiH = availH * 0.125f;
                float footH = availH * 0.048f;
                float cardsH = Math.Max(60f * s, availH - hdrH - kpiH - footH - gap * 4f);
                float c1H = cardsH * 0.333f;
                float c2H = cardsH * 0.333f;
                float c3H = cardsH - c1H - c2H;

                float y = dst.Y + pad;
                RectangleF hdrR = new RectangleF(dst.X + pad, y, innerW, hdrH); y += hdrH + gap;
                RectangleF kpiR = new RectangleF(dst.X + pad, y, innerW, kpiH); y += kpiH + gap;
                RectangleF trkR = new RectangleF(dst.X + pad, y, innerW, c1H); y += c1H + gap;
                RectangleF albR = new RectangleF(dst.X + pad, y, innerW, c2H); y += c2H + gap;
                RectangleF artR = new RectangleF(dst.X + pad, y, innerW, c3H); y += c3H + gap;
                RectangleF footR = new RectangleF(dst.X + pad, y, innerW, Math.Max(10f * s, footH));

                using (Font fBrand = Px("Segoe UI Semibold", 10.5f * s, FontStyle.Bold))
                using (Font fTitle = Px("Segoe UI", 19.5f * s, FontStyle.Bold))
                using (Font fSpan = Px("Segoe UI", 7.6f * s, FontStyle.Regular))
                using (Font fKpi = Px("Segoe UI", 23f * s, FontStyle.Bold))
                using (Font fKpiSub = Px("Segoe UI Semibold", 8.0f * s, FontStyle.Bold))
                using (Font fSec = Px("Segoe UI Semibold", 11.5f * s, FontStyle.Bold))
                using (Font fRank = Px("Segoe UI Semibold", 12.5f * s, FontStyle.Bold))
                using (Font fRowT = Px("Segoe UI Semibold", 10.0f * s, FontStyle.Bold))
                using (Font fRowS = Px("Segoe UI", 8.0f * s, FontStyle.Regular))
                using (Font fFoot = Px("Segoe UI", 7.0f * s, FontStyle.Regular))
                {
                    // Header on pale outer canvas
                    float badgeD = 18f * s;
                    RectangleF badgeR = new RectangleF(hdrR.X, hdrR.Y + 1f * s, badgeD, badgeD);
                    using (SolidBrush bb = new SolidBrush(lightPal.Ink))
                        g.FillEllipse(bb, badgeR);
                    float icoSz = badgeD * 0.56f;
                    Ico.Draw(g, IK.Note, new RectangleF(badgeR.X + (badgeD - icoSz) * 0.5f, badgeR.Y + (badgeD - icoSz) * 0.5f, icoSz, icoSz), outerBg);
                    Txt.Draw(g, "Metrolist", fBrand, lightPal.Ink,
                        new RectangleF(badgeR.Right + 6f * s, hdrR.Y, innerW - badgeD - 6f * s, badgeD + 2f * s), 0);

                    string yr = string.IsNullOrEmpty(snap.DisplayYear) ? DateTime.Now.Year.ToString(CultureInfo.InvariantCulture) : snap.DisplayYear;
                    Txt.Draw(g, "Your " + yr + " Wrapped", fTitle, lightPal.Ink,
                        new RectangleF(hdrR.X, hdrR.Y + badgeD + 4f * s, innerW, 25f * s), 0);
                    string span = string.IsNullOrEmpty(snap.PeriodDateSpan) ? snap.Period : snap.PeriodDateSpan;
                    Txt.Draw(g, span, fSpan, lightPal.Muted,
                        new RectangleF(hdrR.X, hdrR.Y + badgeD + 29f * s, innerW, 13f * s), 0);

                    // Inset dark rounded KPI card
                    using (SolidBrush db = new SolidBrush(darkBoxBg))
                        Gfx.FillRoundF(g, kpiR, 10f * s, db);
                    float colW = (kpiR.Width - 24f * s) * 0.5f;
                    float kpiTop = kpiR.Y + (kpiR.Height - 40f * s) * 0.5f;
                    Txt.Draw(g, snap.TotalPlays.ToString(CultureInfo.InvariantCulture), fKpi, darkInk,
                        new RectangleF(kpiR.X + 12f * s, kpiTop, colW - 6f * s, 26f * s), 0);
                    Txt.Draw(g, "Plays", fKpiSub, darkMuted,
                        new RectangleF(kpiR.X + 12f * s, kpiTop + 26f * s, colW - 6f * s, 14f * s), 0);

                    Txt.Draw(g, WrappedCopyBuilder.FormatHoursMinutes(snap.TotalSeconds), fKpi, darkInk,
                        new RectangleF(kpiR.X + 12f * s + colW, kpiTop, colW, 26f * s), 0);
                    Txt.Draw(g, "Measured listening time", fKpiSub, darkMuted,
                        new RectangleF(kpiR.X + 12f * s + colW, kpiTop + 26f * s, colW, 14f * s), 0);

                    // 3 Inset ranked section cards: Light -> Dark -> Light
                    DrawPosterSectionCard(g, trkR, lightCardBg, "Top tracks", snap.TopTracks, false, lightPal.Ink, lightPal.Muted, s, fSec, fRank, fRowT, fRowS);

                    List<StatsShareEntry> albums = (snap.TopAlbums != null && snap.TopAlbums.Count > 0) ? snap.TopAlbums : snap.TopTracks;
                    DrawPosterSectionCard(g, albR, darkBoxBg, "Top albums", albums, false, darkInk, darkMuted, s, fSec, fRank, fRowT, fRowS);

                    DrawPosterSectionCard(g, artR, lightCardBg, "Top artists", snap.TopArtists, true, lightPal.Ink, lightPal.Muted, s, fSec, fRank, fRowT, fRowS);

                    // Subtle footnote
                    Txt.Draw(g, "Local history on Metrolist Desktop.", fFoot, lightPal.Muted, footR, 0);
                }
            }
        }
        g.Restore(st);

        if (!fullBleed && cornerR > 0.5f)
        {
            using (Pen rim = new Pen(Color.FromArgb(46, 255, 255, 255), Math.Max(1f, s * 0.8f)))
            using (GraphicsPath gp = Gfx.RoundF(dst, cornerR))
                g.DrawPath(rim, gp);
        }
    }

    static void DrawPosterSectionCard(
        Graphics g, RectangleF card, Color cardBg, string heading,
        List<StatsShareEntry> entries, bool circle, Color ink, Color muted,
        float s, Font fSec, Font fRank, Font fRowT, Font fRowS)
    {
        using (SolidBrush cb = new SolidBrush(cardBg))
            Gfx.FillRoundF(g, card, 6f * s, cb);

        float padX = 11f * s;
        float innerW = card.Width - padX * 2f;
        Txt.Draw(g, heading, fSec, ink, new RectangleF(card.X + padX, card.Y + 6f * s, innerW, 17f * s), 0);

        float listTop = card.Y + 25f * s;
        float availH = Math.Max(20f * s, card.Bottom - 6f * s - listTop);
        int show = entries != null ? Math.Min(3, entries.Count) : 0;
        if (show <= 0)
        {
            Txt.Draw(g, "No data yet", fRowS, muted, new RectangleF(card.X + padX, listTop, innerW, 20f * s), 0);
            return;
        }
        float rowH = availH / 3f;
        float artSz = Math.Min(25f * s, rowH - 3f * s);
        Color phBg = Color.FromArgb(36, ink.R, ink.G, ink.B);
        for (int i = 0; i < show; i++)
        {
            StatsShareEntry item = entries[i];
            float ry = listTop + i * rowH;
            Txt.Draw(g, (i + 1).ToString(CultureInfo.InvariantCulture), fRank, ink, new RectangleF(card.X + padX, ry, 16f * s, rowH), 0);

            RectangleF artRf = new RectangleF(card.X + padX + 18f * s, ry + (rowH - artSz) * 0.5f, artSz, artSz);
            if (circle) DrawCircularArt(g, item.Art, artRf, phBg, ink);
            else DrawRoundedArt(g, item.Art, artRf, 4f * s, phBg, ink);

            float tx = artRf.Right + 8f * s;
            float tw = Math.Max(24f * s, card.Right - padX - tx);
            Txt.Draw(g, item.Title ?? "", fRowT, ink, new RectangleF(tx, ry + (rowH * 0.5f - 12f * s), tw, 14f * s), 0);
            string meta = item.Plays + (item.Plays == 1 ? " time" : " times") + " \u00B7 " + WrappedCopyBuilder.FormatClockDuration(item.Seconds);
            Txt.Draw(g, meta, fRowS, muted, new RectangleF(tx, ry + rowH * 0.5f + 1.5f * s, tw, 12f * s), 0);
        }
    }

    public static void RenderPreviewTarget(Graphics g, RectangleF dst, WrappedSnapshot snap, int targetIdx, int themeIdx)
    {
        float s = dst.Width / 360f;
        if (targetIdx == CompletePosterTarget)
            RenderCompletePoster(g, dst, snap, themeIdx, s, true);
        else
            RenderSlide(g, dst, snap, targetIdx, themeIdx, s, true, 0f, 0f);
    }

    public static Bitmap RenderExportBitmap(WrappedSnapshot snap, int targetIdx, int themeIdx)
    {
        bool complete = (targetIdx == CompletePosterTarget);
        int w = 1080;
        int h = complete ? 1620 : 1350;
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            if (complete)
                RenderCompletePoster(g, new RectangleF(0, 0, w, h), snap, themeIdx, w / 360f, true);
            else
                RenderSlide(g, new RectangleF(0, 0, w, h), snap, targetIdx, themeIdx, w / 360f, true, 0f, 0f);
        }
        return bmp;
    }
}
