using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

static partial class WrappedCardRenderer
{
    static void RenderArtistMixSlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        float stageH = Math.Min(inner.Height * 0.60f, full.Height * 0.56f);
        RectangleF stage = new RectangleF(full.X, inner.Y + 4f * s, full.Width, stageH);
        DrawZigzagLines(g, stage, Color.FromArgb(145, pal.PatternCol.R, pal.PatternCol.G, pal.PatternCol.B), 10, 5.5f * s, 26f * s, 2f * s, t * 22f * s);

        List<Bitmap> arts = new List<Bitmap>();
        if (snap.MixArtworks != null)
        {
            for (int i = 0; i < snap.MixArtworks.Count; i++)
                if (snap.MixArtworks[i] != null) arts.Add(snap.MixArtworks[i]);
        }
        if (arts.Count == 0 && snap.TopArtists != null)
        {
            for (int i = 0; i < snap.TopArtists.Count; i++)
                if (snap.TopArtists[i].Art != null) arts.Add(snap.TopArtists[i].Art);
        }
        if (arts.Count == 0 && snap.TopTracks != null)
        {
            for (int i = 0; i < snap.TopTracks.Count; i++)
                if (snap.TopTracks[i].Art != null) arts.Add(snap.TopTracks[i].Art);
        }

        // Non-overlapping staggered 3x3 mosaic coordinates (normalized inside stage)
        float[] px = new float[] { 0.17f, 0.50f, 0.83f, 0.21f, 0.54f, 0.84f, 0.16f, 0.49f, 0.82f };
        float[] py = new float[] { 0.17f, 0.15f, 0.19f, 0.49f, 0.48f, 0.52f, 0.81f, 0.83f, 0.80f };
        float[] szF = new float[] { 0.22f, 0.23f, 0.21f, 0.23f, 0.22f, 0.21f, 0.21f, 0.23f, 0.21f };
        int[] shapes = new int[] { 1, 3, 2, 0, 4, 5, 1, 3, 2 };

        int count = arts.Count > 0 ? Math.Min(9, arts.Count) : 7;
        for (int i = 0; i < count; i++)
        {
            float d = Math.Min(stage.Width, stage.Height) * szF[i];
            float cx = stage.X + stage.Width * px[i];
            float cy = stage.Y + stage.Height * py[i];
            float rot = (i % 2 == 0 ? 1f : -1f) * t * 12f;
            RectangleF r = new RectangleF(cx - d * 0.5f, cy - d * 0.5f, d, d);
            Bitmap bmp = arts.Count > 0 ? arts[i % arts.Count] : null;
            DrawExpressiveArt(g, bmp, r, shapes[i], pal.Ink, 1.4f * s, pal.CardBg, IK.Person, pal.Ink, rot, 1f);
        }

        using (Font fTag = Px("Segoe UI Semibold", 13.5f * s, FontStyle.Bold))
        using (Font fBig = Px("Segoe UI", 48f * s, FontStyle.Bold))
        using (Font fChip = Px("Segoe UI Semibold", 11.5f * s, FontStyle.Bold))
        {
            float y = stage.Bottom + 14f * s;
            DrawTiltedTag(g, inner.X + pad, y, "Your artist mix", -1.5f, fTag, pal.PillBg, pal.PillFg, s);
            y += 36f * s;

            Txt.Draw(g, snap.UniqueArtists + (snap.UniqueArtists == 1 ? " artist" : " artists"), fBig, pal.Ink,
                new RectangleF(inner.X + pad, y, inner.Width - pad * 2f, 56f * s), 0);
            y += 64f * s;

            DrawChipWrapRow(g, inner.X + pad, y, inner.Width - pad * 2f,
                new string[]
                {
                    snap.UniqueSongs + (snap.UniqueSongs == 1 ? " song" : " songs"),
                    snap.UniqueAlbums + (snap.UniqueAlbums == 1 ? " album" : " albums")
                },
                fChip, pal.PillBg, pal.PillFg, s);
        }
    }

    static void RenderBiggestDaySlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        float stageH = Math.Min(inner.Height * 0.52f, full.Height * 0.50f);
        RectangleF stage = new RectangleF(full.X, inner.Y + 4f * s, full.Width, stageH);
        float cx = stage.X + stage.Width * 0.5f;
        float cy = stage.Y + stage.Height * 0.50f;
        float fTop = full.Height > 1f ? Clamp01((stage.Top - full.Y) / full.Height) : 0f;
        float fBot = full.Height > 1f ? Clamp01((stage.Bottom - full.Y) / full.Height) : 0.5f;
        DrawSunburst(g, stage, cx, cy, pal.PatternCol,
            Util.Lerp(pal.BgTop, pal.BgBot, fTop), Util.Lerp(pal.BgTop, pal.BgBot, fBot), 10, t * 10f);

        DateTime day = snap.BiggestDayDate != DateTime.MinValue ? snap.BiggestDayDate : DateTime.Today;
        float pop = SpringPop(animSec, 0.08f, 0.40f);
        float eTile = EaseEntrance(animSec, 0.08f, 0.30f);
        float tileSz = Math.Min(122f * s, Math.Min(stage.Width, stage.Height) * 0.50f) * (0.60f + 0.40f * pop);
        float rockDeg = animSec < 0f ? -6f : (-6f + (float)Math.Sin(t * 1.5) * 1.6f);
        using (Font fMo = Px("Segoe UI Semibold", 18f * s, FontStyle.Bold))
        using (Font fDay = Px("Segoe UI", 54f * s, FontStyle.Bold))
        {
            GraphicsState ts = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(rockDeg);
            RectangleF tr = new RectangleF(-tileSz * 0.5f, -tileSz * 0.5f, tileSz, tileSz);
            using (SolidBrush sh = new SolidBrush(Fade(Color.FromArgb(64, 0, 0, 0), eTile)))
                Gfx.FillRoundF(g, new RectangleF(tr.X + 4f * s, tr.Y + 8f * s, tr.Width, tr.Height), 20f * s, sh);
            using (SolidBrush tb = new SolidBrush(Fade(pal.CardBg, eTile)))
                Gfx.FillRoundF(g, tr, 20f * s, tb);
            using (Pen tp = new Pen(Fade(pal.CardBorder, eTile), Math.Max(2f, 2.8f * s)))
            using (GraphicsPath gp = Gfx.RoundF(tr, 20f * s))
                g.DrawPath(tp, gp);
            Txt.Draw(g, day.ToString("MMM", CultureInfo.InvariantCulture), fMo, Fade(pal.Muted, eTile),
                new RectangleF(tr.X, tr.Y + 12f * s, tr.Width, 24f * s), 1);
            Txt.Draw(g, day.Day.ToString(CultureInfo.InvariantCulture), fDay, Fade(pal.Ink, eTile),
                new RectangleF(tr.X, tr.Y + 34f * s, tr.Width, tr.Height - 40f * s), 1);
            g.Restore(ts);
        }

        using (Font fTag = Px("Segoe UI Semibold", 13.5f * s, FontStyle.Bold))
        using (Font fDate = Px("Segoe UI", 26f * s, FontStyle.Bold))
        using (Font fChip = Px("Segoe UI Semibold", 11.5f * s, FontStyle.Bold))
        {
            float y = stage.Bottom + 14f * s;
            float eTag = EaseEntrance(animSec, 0.16f, 0.32f);
            if (eTag > 0.01f)
                DrawTiltedTag(g, inner.X + pad, y + (1f - eTag) * 12f * s, "Your biggest day", -1.5f, fTag, Fade(pal.PillBg, eTag), Fade(pal.PillFg, eTag), s);
            y += 36f * s;

            float eDt = EaseEntrance(animSec, 0.26f, 0.34f);
            string fullDate = day.ToString("dddd,\nMMMM d, yyyy", CultureInfo.InvariantCulture);
            DrawWrapped(g, fullDate, fDate, Fade(pal.Ink, eDt), new RectangleF(inner.X + pad, y + (1f - eDt) * 12f * s, inner.Width - pad * 2f, 84f * s), StringAlignment.Near);
            y += 92f * s;

            float eCh = EaseEntrance(animSec, 0.40f, 0.32f);
            if (eCh > 0.01f)
            {
                int plays = snap.BiggestDayPlays > 0 ? snap.BiggestDayPlays : (int)Math.Min(int.MaxValue, snap.TotalPlays);
                DrawChipWrapRow(g, inner.X + pad, y + (1f - eCh) * 10f * s, inner.Width - pad * 2f,
                    new string[]
                    {
                        plays + (plays == 1 ? " play" : " plays"),
                        day.ToString("ddd", CultureInfo.InvariantCulture)
                    },
                    fChip, Fade(pal.PillBg, eCh), Fade(pal.PillFg, eCh), s);
            }
        }
    }

    static void RenderTopAlbumSlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        List<StatsShareEntry> albums = (snap.TopAlbums != null && snap.TopAlbums.Count > 0) ? snap.TopAlbums : snap.TopTracks;
        StatsShareEntry top = (albums != null && albums.Count > 0) ? albums[0] : null;

        float stageH = Math.Min(inner.Height * 0.42f, full.Height * 0.40f);
        RectangleF stage = new RectangleF(full.X, inner.Y + 4f * s, full.Width, stageH);
        DrawDiagonalStripes(g, stage, Color.FromArgb(46, pal.Ink.R, pal.Ink.G, pal.Ink.B), 24f * s, t * 24f * s);

        float covSz = Math.Min(156f * s, stageH * 0.80f);
        float groupW = covSz * 1.35f;
        float gx = stage.X + (stage.Width - groupW) * 0.5f;
        float gy = stage.Y + (stage.Height - covSz) * 0.5f;

        // Dark vinyl disc slides smoothly out from behind the square album cover and spins
        float discD = covSz * 0.92f;
        float peekEase = EaseEntrance(animSec, 0.10f, 0.55f);
        float vcxRest = gx + covSz * 0.5f;
        float vcxOut = gx + groupW - discD * 0.5f;
        float vcx = vcxRest + (vcxOut - vcxRest) * peekEase;
        float vcy = gy + covSz * 0.5f;
        Gfx.DrawVinylDisc(g, vcx, vcy, discD, Color.FromArgb(26, 30, 36), Color.FromArgb(44, 255, 255, 255), t * 24f);
        using (SolidBrush lbl = new SolidBrush(pal.Ink))
            g.FillEllipse(lbl, vcx - discD * 0.14f, vcy - discD * 0.14f, discD * 0.28f, discD * 0.28f);
        using (SolidBrush hole = new SolidBrush(Color.FromArgb(26, 30, 36)))
            g.FillEllipse(hole, vcx - discD * 0.04f, vcy - discD * 0.04f, discD * 0.08f, discD * 0.08f);

        RectangleF covR = new RectangleF(gx, gy, covSz, covSz);
        using (SolidBrush sh = new SolidBrush(Color.FromArgb(80, 0, 0, 0)))
            Gfx.FillRoundF(g, new RectangleF(covR.X + 4f * s, covR.Y + 6f * s, covR.Width, covR.Height), 12f * s, sh);
        DrawRoundedArt(g, top != null ? top.Art : null, covR, 12f * s, pal.CardBg, pal.Ink);

        using (Font fBadge = Px("Segoe UI Semibold", 18f * s, FontStyle.Bold))
        using (Font fTag = Px("Segoe UI Semibold", 13f * s, FontStyle.Bold))
        using (Font fTitle = Px("Segoe UI", 28f * s, FontStyle.Bold))
        using (Font fChip = Px("Segoe UI Semibold", 11f * s, FontStyle.Bold))
        using (Font fRank = Px("Segoe UI Semibold", 15f * s, FontStyle.Bold))
        using (Font fRowT = Px("Segoe UI Semibold", 12.5f * s, FontStyle.Bold))
        using (Font fRowS = Px("Segoe UI", 10f * s, FontStyle.Regular))
        {
            DrawScallopedBadge(g, gx + groupW - 6f * s, gy + 10f * s, 44f * s * (0.6f + 0.4f * SpringPop(animSec, 0.14f, 0.34f)),
                "1", fBadge, pal.BadgeBg, pal.BadgeFg, t * 18f, EaseEntrance(animSec, 0.14f, 0.30f));

            float y = stage.Bottom + 14f * s;
            float eTag = EaseEntrance(animSec, 0.14f, 0.32f);
            if (eTag > 0.01f)
                DrawTiltedTag(g, inner.X + pad, y + (1f - eTag) * 12f * s, "Your top album", -1.5f, fTag, Fade(pal.PillBg, eTag), Fade(pal.PillFg, eTag), s);
            y += 32f * s;

            float eT = EaseEntrance(animSec, 0.22f, 0.32f);
            string title = top != null ? (top.Title ?? "No albums yet") : "No albums yet";
            Txt.Draw(g, title, fTitle, Fade(pal.Ink, eT), new RectangleF(inner.X + pad, y + (1f - eT) * 12f * s, inner.Width - pad * 2f, 36f * s), 0);
            y += 40f * s;

            List<string> chips = new List<string>();
            if (top != null)
            {
                if (!string.IsNullOrEmpty(top.Artist)) chips.Add(top.Artist);
                chips.Add(top.Plays + (top.Plays == 1 ? " time" : " times"));
                chips.Add(WrappedCopyBuilder.FormatHoursMinutes(top.Seconds));
            }
            float eCh = EaseEntrance(animSec, 0.30f, 0.32f);
            float afterChips = DrawChipWrapRow(g, inner.X + pad, y + (1f - eCh) * 10f * s, inner.Width - pad * 2f, chips.ToArray(), fChip, Fade(pal.PillBg, eCh), Fade(pal.PillFg, eCh), s);
            float listTop = afterChips + 12f * s;
            DrawRankedMiniList(g, new RectangleF(inner.X + pad, listTop, inner.Width - pad * 2f, Math.Max(0f, inner.Bottom - listTop)),
                albums, false, pal, s, fRank, fRowT, fRowS, animSec);
        }
    }

    static void RenderListeningAgeSlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        using (Font fTag = Px("Segoe UI Semibold", 13.5f * s, FontStyle.Bold))
        using (Font fAge = Px("Segoe UI", 48f * s, FontStyle.Bold))
        using (Font fHead = Px("Segoe UI", 34f * s, FontStyle.Bold))
        using (Font fCap = Px("Segoe UI", 13f * s, FontStyle.Regular))
        {
            float y = inner.Y + 8f * s;
            float eTag = EaseEntrance(animSec, 0.06f, 0.32f);
            if (eTag > 0.01f)
                DrawTiltedTag(g, inner.X + pad, y + (1f - eTag) * 10f * s, "Your listening age", -1.5f, fTag, Fade(pal.PillBg, eTag), Fade(pal.PillFg, eTag), s);
            y += 46f * s;

            float bandH = Math.Min(inner.Height * 0.50f, 268f * s);
            RectangleF stage = new RectangleF(full.X, y, full.Width, bandH);
            float cx = stage.X + stage.Width * 0.5f;
            float cy = stage.Y + stage.Height * 0.5f;
            DrawConcentricRings(g, stage, cx, cy, Color.FromArgb(145, pal.Ink.R, pal.Ink.G, pal.Ink.B), Color.FromArgb(35, pal.BgBot.R, pal.BgBot.G, pal.BgBot.B), 16f * s, t * 22f * s);

            int age = snap.ListeningAge > 0 ? snap.ListeningAge : 21;
            int shownAge = animSec < 0f ? age : (12 + (int)Math.Round((age - 12) * EaseEntrance(animSec, 0.08f, 0.64f)));
            float pop = SpringPop(animSec, 0.08f, 0.40f);
            float cSz = Math.Min(108f * s, bandH * 0.44f) * (0.60f + 0.40f * pop);
            RectangleF cR = new RectangleF(cx - cSz * 0.5f, cy - cSz * 0.5f, cSz, cSz);
            using (SolidBrush cb = new SolidBrush(Fade(pal.PillBg, EaseEntrance(animSec, 0.08f, 0.30f))))
                g.FillEllipse(cb, cR);
            Txt.Draw(g, shownAge.ToString(CultureInfo.InvariantCulture), fAge, pal.PillFg, cR, 1);

            y = stage.Bottom + 24f * s;
            float eH = EaseEntrance(animSec, 0.24f, 0.34f);
            DrawWrapped(g, "You listen like\nyou're " + age, fHead, Fade(pal.Ink, eH),
                new RectangleF(inner.X + pad, y + (1f - eH) * 14f * s, inner.Width - pad * 2f, 84f * s), StringAlignment.Near);
            y += 92f * s;

            float eC = EaseEntrance(animSec, 0.40f, 0.32f);
            DrawWrapped(g, snap.ListeningAgeCaption, fCap, Fade(pal.Muted, eC),
                new RectangleF(inner.X + pad, y + (1f - eC) * 10f * s, inner.Width - pad * 2f, 44f * s), StringAlignment.Near);
        }
    }

    static void RenderSummarySlide(Graphics g, RectangleF full, RectangleF inner, float pad, float s, WrappedSnapshot snap, SlidePalette pal, bool drawFooterBrand, float animSec)
    {
        float t = animSec >= 0f ? animSec : 0f;
        float stageH = Math.Min(inner.Height * 0.44f, full.Height * 0.41f);
        RectangleF stage = new RectangleF(full.X, inner.Y + 4f * s, full.Width, stageH);
        DrawWavyLines(g, stage, pal.PatternCol, 8, 5.5f * s, 44f * s, 2f * s, t * 24f * s);

        Bitmap aBmp = (snap.TopArtists != null && snap.TopArtists.Count > 0) ? snap.TopArtists[0].Art : null;
        Bitmap tBmp = (snap.TopTracks != null && snap.TopTracks.Count > 0) ? snap.TopTracks[0].Art : null;
        Bitmap albBmp = (snap.TopAlbums != null && snap.TopAlbums.Count > 0)
            ? snap.TopAlbums[0].Art
            : ((snap.TopTracks != null && snap.TopTracks.Count > 1) ? snap.TopTracks[1].Art : null);

        float sz = Math.Min((stage.Width - pad * 2f - 12f * s) / 3f, stage.Height * 0.64f);
        float totalW = sz * 3f + 12f * s;
        float sx = stage.X + (stage.Width - totalW) * 0.5f;
        float sy = stage.Y + (stage.Height - sz) * 0.5f;

        DrawExpressiveArt(g, aBmp, new RectangleF(sx, sy, sz, sz), 1, pal.Ink, 2f * s, pal.CardBg, IK.Person, pal.Ink, -t * 14f, 1f);
        DrawExpressiveArt(g, tBmp, new RectangleF(sx + sz + 6f * s, sy + 6f * s, sz, sz), 4, pal.Ink, 2f * s, pal.CardBg, IK.Note, pal.Ink, t * 16f, 1f);
        DrawExpressiveArt(g, albBmp, new RectangleF(sx + (sz + 6f * s) * 2f, sy - 4f * s, sz, sz), 4, pal.Ink, 2f * s, pal.CardBg, IK.Disc, pal.Ink, -t * 14f, 1f);

        using (Font fTag = Px("Segoe UI Semibold", 13f * s, FontStyle.Bold))
        using (Font fHead = Px("Segoe UI", 30f * s, FontStyle.Bold))
        using (Font fNum = Px("Segoe UI", 56f * s, FontStyle.Bold))
        using (Font fSub = Px("Segoe UI Semibold", 15f * s, FontStyle.Bold))
        using (Font fChip = Px("Segoe UI Semibold", 11f * s, FontStyle.Bold))
        using (Font fFoot = Px("Segoe UI Semibold", 11f * s, FontStyle.Bold))
        {
            float y = stage.Bottom + 14f * s;
            DrawTiltedTag(g, inner.X + pad, y, "Your year in music", -1.5f, fTag, pal.PillBg, pal.PillFg, s);
            y += 34f * s;

            string yr = string.IsNullOrEmpty(snap.DisplayYear) ? DateTime.Now.Year.ToString(CultureInfo.InvariantCulture) : snap.DisplayYear;
            Txt.Draw(g, "Your " + yr + " Wrapped", fHead, pal.Ink, new RectangleF(inner.X + pad, y, inner.Width - pad * 2f, 38f * s), 0);
            y += 40f * s;

            Txt.Draw(g, snap.TotalPlays.ToString(CultureInfo.InvariantCulture), fNum, pal.Ink, new RectangleF(inner.X + pad - 2f * s, y, inner.Width - pad * 2f, 60f * s), 0);
            y += 58f * s;
            Txt.Draw(g, "Plays", fSub, pal.Muted, new RectangleF(inner.X + pad, y, inner.Width - pad * 2f, 22f * s), 0);
            y += 30f * s;

            List<string> chips = new List<string>();
            chips.Add(WrappedCopyBuilder.FormatHoursMinutes(snap.TotalSeconds));
            if (snap.TopArtists != null && snap.TopArtists.Count > 0 && !string.IsNullOrEmpty(snap.TopArtists[0].Title))
                chips.Add(snap.TopArtists[0].Title);
            if (snap.TopTracks != null && snap.TopTracks.Count > 0 && !string.IsNullOrEmpty(snap.TopTracks[0].Title))
                chips.Add(snap.TopTracks[0].Title);
            if (snap.TopAlbums != null && snap.TopAlbums.Count > 0 && !string.IsNullOrEmpty(snap.TopAlbums[0].Title))
                chips.Add(snap.TopAlbums[0].Title);
            DrawChipWrapRow(g, inner.X + pad, y, inner.Width - pad * 2f, chips.ToArray(), fChip, pal.PillBg, pal.PillFg, s);

            if (drawFooterBrand)
                Txt.Draw(g, "Metrolist Desktop", fFoot, pal.Muted, new RectangleF(inner.X + pad, full.Bottom - 28f * s, inner.Width - pad * 2f, 20f * s), 1);
        }
    }
}
