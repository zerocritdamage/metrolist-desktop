using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

static partial class WrappedCardRenderer
{
    public const int SlideCount = 11;
    public const int CompletePosterTarget = SlideCount;

    public static readonly string[] ExportTargetLabels = new string[]
    {
        "Intro", "Minutes", "Peak Hour", "Top Song", "Streak",
        "Top Artist", "Artist Mix", "Biggest Day", "Top Album", "Listening Age",
        "Summary", "Summary Poster"
    };
    public static readonly string[] ExportTargetNames = new string[]
    {
        "intro", "minutes", "peak_hour", "top_song", "streak",
        "top_artist", "artist_mix", "biggest_day", "top_album", "listening_age",
        "summary", "complete_poster"
    };
    public static readonly string[] ThemeNames = new string[]
    {
        "Dynamic", "Vibrant", "Obsidian", "Light"
    };

    internal struct SlidePalette
    {
        public Color BgTop, BgBot, Ink, Muted, PillBg, PillFg;
        public Color PatternCol, PatternAlt, CardBg, CardBorder, Accent, BadgeBg, BadgeFg;
        public bool IsLight;
    }

    public static bool IsLightSlide(int slideIdx, int themeIdx)
    {
        if (themeIdx == 3) return true;
        return slideIdx == 4 || slideIdx == 10;
    }

    public static Color[] GetThemeSwatchColors(WrappedSnapshot snap)
    {
        Color dynSeed = (snap != null && snap.TrackSeedColor.A > 0) ? snap.TrackSeedColor : Theme.Accent;
        return new Color[]
        {
            Util.Lerp(Color.FromArgb(74, 90, 99), dynSeed, 0.25),
            Color.FromArgb(124, 62, 224),
            Color.FromArgb(27, 31, 39),
            Color.FromArgb(228, 238, 245)
        };
    }

    static Color Lighten(Color c, float amt)
    {
        return Util.Lerp(c, Color.White, amt);
    }

    static Color Darken(Color c, float amt)
    {
        return Util.Lerp(c, Color.Black, amt);
    }

    internal static SlidePalette ResolvePalette(WrappedSnapshot snap, int slideIdx, int themeIdx)
    {
        SlidePalette p = new SlidePalette();
        bool isLight = IsLightSlide(slideIdx, themeIdx);
        p.IsLight = isLight;

        Color seed = (snap != null)
            ? ((slideIdx == 5 || slideIdx == 6 || slideIdx == 9) ? snap.ArtistSeedColor : snap.TrackSeedColor)
            : Theme.Accent;
        if (seed.A == 0) seed = Theme.Accent;

        if (themeIdx == 1) // Vibrant expressive palette with light inversion on 4 & 10
        {
            Color[] baseCols = new Color[]
            {
                Color.FromArgb(88, 52, 168), Color.FromArgb(46, 98, 152),
                Color.FromArgb(136, 56, 112), Color.FromArgb(166, 68, 84),
                Color.FromArgb(232, 224, 248), Color.FromArgb(42, 112, 134),
                Color.FromArgb(148, 72, 54), Color.FromArgb(62, 92, 162),
                Color.FromArgb(112, 58, 128), Color.FromArgb(52, 116, 102),
                Color.FromArgb(236, 228, 248)
            };
            int bi = Math.Max(0, Math.Min(baseCols.Length - 1, slideIdx));
            Color bc = baseCols[bi];
            if (isLight)
            {
                Color deep = Color.FromArgb(32, 24, 62);
                p.BgTop = Lighten(bc, 0.08f);
                p.BgBot = Darken(bc, 0.08f);
                p.Ink = deep;
                p.Muted = Color.FromArgb(175, deep.R, deep.G, deep.B);
                p.PillBg = deep;
                p.PillFg = Color.FromArgb(244, 240, 255);
                p.PatternCol = Color.FromArgb(46, deep.R, deep.G, deep.B);
                p.PatternAlt = Color.FromArgb(28, deep.R, deep.G, deep.B);
                p.CardBg = Color.FromArgb(246, 244, 252);
                p.CardBorder = deep;
                p.Accent = deep;
                p.BadgeBg = deep;
                p.BadgeFg = Color.FromArgb(244, 240, 255);
            }
            else
            {
                Color cream = Color.FromArgb(238, 232, 252);
                p.BgTop = Lighten(bc, 0.07f);
                p.BgBot = Darken(bc, 0.24f);
                p.Ink = cream;
                p.Muted = Color.FromArgb(196, cream.R, cream.G, cream.B);
                p.PillBg = cream;
                p.PillFg = Darken(bc, 0.56f);
                p.PatternCol = Color.FromArgb(190, cream.R, cream.G, cream.B);
                p.PatternAlt = Color.FromArgb(80, cream.R, cream.G, cream.B);
                p.CardBg = Color.FromArgb(38, 34, 48);
                p.CardBorder = cream;
                p.Accent = cream;
                p.BadgeBg = cream;
                p.BadgeFg = Darken(bc, 0.56f);
            }
        }
        else if (themeIdx == 2) // Obsidian charcoal with pale mist inversion on 4 & 10
        {
            if (isLight)
            {
                Color lightBg = Color.FromArgb(230, 234, 242);
                Color deep = Color.FromArgb(24, 28, 36);
                p.BgTop = lightBg;
                p.BgBot = Color.FromArgb(214, 220, 232);
                p.Ink = deep;
                p.Muted = Color.FromArgb(172, deep.R, deep.G, deep.B);
                p.PillBg = deep;
                p.PillFg = lightBg;
                p.PatternCol = Color.FromArgb(46, deep.R, deep.G, deep.B);
                p.PatternAlt = Color.FromArgb(26, deep.R, deep.G, deep.B);
                p.CardBg = Color.FromArgb(242, 245, 250);
                p.CardBorder = deep;
                p.Accent = Util.Lerp(seed, deep, 0.35f);
                p.BadgeBg = deep;
                p.BadgeFg = lightBg;
            }
            else
            {
                Color pale = Color.FromArgb(228, 234, 244);
                p.BgTop = Color.FromArgb(32, 36, 46);
                p.BgBot = Color.FromArgb(16, 18, 24);
                p.Ink = pale;
                p.Muted = Color.FromArgb(182, pale.R, pale.G, pale.B);
                p.PillBg = pale;
                p.PillFg = Color.FromArgb(22, 26, 34);
                p.PatternCol = Color.FromArgb(165, pale.R, pale.G, pale.B);
                p.PatternAlt = Color.FromArgb(62, pale.R, pale.G, pale.B);
                p.CardBg = Color.FromArgb(40, 44, 52);
                p.CardBorder = pale;
                p.Accent = Util.Lerp(seed, pale, 0.45f);
                p.BadgeBg = pale;
                p.BadgeFg = Color.FromArgb(22, 26, 34);
            }
        }
        else if (themeIdx == 3) // Clean paper light across all slides
        {
            Color paper = Util.Lerp(Color.FromArgb(240, 245, 250), seed, 0.08f);
            Color deep = Util.Lerp(Color.FromArgb(26, 42, 54), seed, 0.14f);
            p.BgTop = Lighten(paper, 0.25f);
            p.BgBot = Darken(paper, 0.06f);
            p.Ink = deep;
            p.Muted = Color.FromArgb(168, deep.R, deep.G, deep.B);
            p.PillBg = deep;
            p.PillFg = paper;
            p.PatternCol = Color.FromArgb(48, deep.R, deep.G, deep.B);
            p.PatternAlt = Color.FromArgb(28, deep.R, deep.G, deep.B);
            p.CardBg = Color.FromArgb(250, 252, 255);
            p.CardBorder = deep;
            p.Accent = deep;
            p.BadgeBg = deep;
            p.BadgeFg = Color.White;
        }
        else // Dynamic: authentic Metrolist tonal slate + inverted ice-blue on 4 & 10
        {
            Color baseDark = Util.Lerp(Color.FromArgb(74, 90, 99), seed, 0.16f);
            Color baseLight = Util.Lerp(Color.FromArgb(224, 237, 243), seed, 0.10f);
            Color deepInk = Util.Lerp(Color.FromArgb(28, 46, 58), seed, 0.14f);
            if (isLight)
            {
                p.BgTop = baseLight;
                p.BgBot = Util.Lerp(baseLight, baseDark, 0.08f);
                p.Ink = deepInk;
                p.Muted = Color.FromArgb(175, deepInk.R, deepInk.G, deepInk.B);
                p.PillBg = deepInk;
                p.PillFg = baseLight;
                p.PatternCol = Color.FromArgb(52, deepInk.R, deepInk.G, deepInk.B);
                p.PatternAlt = Color.FromArgb(30, deepInk.R, deepInk.G, deepInk.B);
                p.CardBg = Util.Lerp(baseLight, Color.White, 0.35f);
                p.CardBorder = deepInk;
                p.Accent = deepInk;
                p.BadgeBg = deepInk;
                p.BadgeFg = baseLight;
            }
            else
            {
                p.BgTop = Lighten(baseDark, 0.06f);
                p.BgBot = Darken(baseDark, 0.10f);
                p.Ink = baseLight;
                p.Muted = Color.FromArgb(185, baseLight.R, baseLight.G, baseLight.B);
                p.PillBg = baseLight;
                p.PillFg = deepInk;
                p.PatternCol = Color.FromArgb(195, baseLight.R, baseLight.G, baseLight.B);
                p.PatternAlt = Color.FromArgb(84, baseLight.R, baseLight.G, baseLight.B);
                p.CardBg = Color.FromArgb(50, 56, 61);
                p.CardBorder = baseLight;
                p.Accent = baseLight;
                p.BadgeBg = baseLight;
                p.BadgeFg = deepInk;
            }
        }
        return p;
    }

    internal static float Clamp01(float v) { return Util.Clamp01(v); }

    internal static float EaseEntrance(float animSec, float delay, float dur)
    {
        if (animSec < 0f) return 1f;
        return Anim.OutQuart(Clamp01((animSec - delay) / Math.Max(0.01f, dur)));
    }

    internal static float SpringPop(float animSec, float delay, float dur)
    {
        if (animSec < 0f) return 1f;
        float u = Clamp01((animSec - delay) / Math.Max(0.01f, dur));
        float b = Anim.OutQuart(u);
        return b + (float)(Math.Sin(u * Math.PI) * 0.075 * (1.0 - u));
    }

    internal static Color Fade(Color c, float alpha)
    {
        int a = Math.Max(0, Math.Min(255, (int)Math.Round(c.A * Clamp01(alpha))));
        return Color.FromArgb(a, c.R, c.G, c.B);
    }

    internal static long CountUp(long target, float animSec, float delay, float dur)
    {
        if (animSec < 0f) return target;
        return (long)Math.Round(target * EaseEntrance(animSec, delay, dur));
    }

    internal static Font Px(string family, float px, FontStyle style)
    {
        return new Font(family, Math.Max(6f, px), style, GraphicsUnit.Pixel);
    }

    internal static GraphicsPath BuildExpressivePath(RectangleF r, int shapeKind, float rotDeg)
    {
        switch (shapeKind % 7)
        {
            case 0:
            {
                GraphicsPath c = new GraphicsPath();
                c.AddEllipse(r);
                return c;
            }
            case 1: return Gfx.BuildScallopedPolygon(r, 12, 0.085f, rotDeg);
            case 2: return Gfx.BuildScallopedPolygon(r, 6, 0.115f, 15f + rotDeg);
            case 3: return Gfx.BuildScallopedPolygon(r, 4, 0.11f, 45f + rotDeg);
            case 4: return Gfx.BuildScallopedPolygon(r, 5, 0.095f, -18f + rotDeg);
            case 5: return Gfx.BuildScallopedPolygon(r, 8, 0.12f, 22.5f + rotDeg);
            default: return Gfx.RoundF(r, Math.Min(r.Width, r.Height) * 0.28f);
        }
    }

    internal static void DrawExpressiveArt(
        Graphics g, Bitmap bmp, RectangleF r, int shapeKind,
        Color borderCol, float borderW, Color phBg, IK phIcon, Color phFg,
        float rotDeg, float alpha)
    {
        if (alpha <= 0.01f || r.Width <= 1f || r.Height <= 1f) return;
        float a = Clamp01(alpha);
        using (GraphicsPath gp = BuildExpressivePath(r, shapeKind, rotDeg))
        {
            if (bmp != null)
            {
                Gfx.DrawPolygonImage(g, bmp, gp, r, a);
            }
            else
            {
                using (SolidBrush br = new SolidBrush(Fade(phBg, a)))
                    g.FillPath(br, gp);
                float isz = Math.Min(r.Width, r.Height) * 0.38f;
                Ico.Draw(g, phIcon, new RectangleF(r.X + (r.Width - isz) * 0.5f, r.Y + (r.Height - isz) * 0.5f, isz, isz), Fade(phFg, a));
            }
            if (borderW > 0.2f && borderCol.A > 0)
            {
                using (Pen pen = new Pen(Fade(borderCol, a), borderW))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, gp);
                }
            }
        }
    }

    internal static void DrawRoundedArt(Graphics g, Bitmap bmp, RectangleF dst, float rad, Color phCol, Color iconCol)
    {
        if (bmp != null)
        {
            Gfx.DrawRoundImage(g, bmp, Rectangle.Round(dst), Math.Max(2, (int)Math.Round(rad)));
            return;
        }
        using (SolidBrush ph = new SolidBrush(phCol))
            Gfx.FillRoundF(g, dst, rad, ph);
        float isz = dst.Width * 0.44f;
        Ico.Draw(g, IK.Note, new RectangleF(dst.X + (dst.Width - isz) * 0.5f, dst.Y + (dst.Height - isz) * 0.5f, isz, isz), iconCol);
    }

    internal static void DrawCircularArt(Graphics g, Bitmap bmp, RectangleF dst, Color phCol, Color iconCol)
    {
        if (bmp != null)
        {
            GraphicsState st = g.Save();
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(dst);
                g.SetClip(gp, CombineMode.Intersect);
                g.DrawImage(bmp, dst);
            }
            g.Restore(st);
            return;
        }
        using (SolidBrush ph = new SolidBrush(phCol))
            g.FillEllipse(ph, dst);
        float isz = dst.Width * 0.46f;
        Ico.Draw(g, IK.Person, new RectangleF(dst.X + (dst.Width - isz) * 0.5f, dst.Y + (dst.Height - isz) * 0.5f, isz, isz), iconCol);
    }

    internal static void DrawTiltedTag(Graphics g, float x, float y, string text, float angleDeg, Font f, Color bg, Color fg, float s)
    {
        if (string.IsNullOrEmpty(text)) return;
        float tw = Txt.MeasureExact(text, f) + 22f * s;
        float th = 26f * s;
        GraphicsState st = g.Save();
        g.TranslateTransform(x + tw * 0.5f, y + th * 0.5f);
        if (Math.Abs(angleDeg) > 0.05f) g.RotateTransform(angleDeg);
        RectangleF r = new RectangleF(-tw * 0.5f, -th * 0.5f, tw, th);
        using (SolidBrush br = new SolidBrush(bg))
            Gfx.FillRoundF(g, r, 8f * s, br);
        Txt.Draw(g, text, f, fg, r, 1);
        g.Restore(st);
    }

    internal static float DrawChipWrapRow(Graphics g, float x, float y, float maxW, string[] chips, Font f, Color bg, Color fg, float s)
    {
        if (chips == null || chips.Length == 0) return y;
        float cx = x;
        float cy = y;
        float gapX = 6f * s;
        float gapY = 6f * s;
        float ch = 26f * s;
        using (SolidBrush br = new SolidBrush(bg))
        {
            for (int i = 0; i < chips.Length; i++)
            {
                string txt = chips[i];
                if (string.IsNullOrEmpty(txt)) continue;
                float cw = Math.Min(maxW, Math.Max(46f * s, Txt.MeasureExact(txt, f) + 22f * s));
                if (cx > x + 1f && cx + cw > x + maxW)
                {
                    cx = x;
                    cy += ch + gapY;
                }
                RectangleF cr = new RectangleF(cx, cy, cw, ch);
                Gfx.FillRoundF(g, cr, ch * 0.5f, br);
                Txt.Draw(g, txt, f, fg, new RectangleF(cr.X + 8f * s, cr.Y, cr.Width - 16f * s, cr.Height), 1);
                cx += cw + gapX;
            }
        }
        return cy + ch;
    }

    internal static void DrawScallopedBadge(Graphics g, float cx, float cy, float size, string text, Font f, Color bg, Color fg, float rotDeg, float alpha)
    {
        if (alpha <= 0.01f || size <= 1f) return;
        float a = Clamp01(alpha);
        RectangleF r = new RectangleF(cx - size * 0.5f, cy - size * 0.5f, size, size);
        using (GraphicsPath gp = Gfx.BuildScallopedPolygon(r, 12, 0.085f, rotDeg))
        using (SolidBrush br = new SolidBrush(Fade(bg, a)))
            g.FillPath(br, gp);
        Txt.Draw(g, text ?? "", f, Fade(fg, a), r, 1);
    }

    internal static void DrawSunburst(Graphics g, RectangleF area, float cx, float cy, Color rayCol, Color fadeTop, Color fadeBot, int rayCount, float rotDeg)
    {
        GraphicsState st = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        float maxR = (float)Math.Sqrt(area.Width * area.Width + area.Height * area.Height) * 0.95f;
        int n = Math.Max(6, rayCount);
        double step = (Math.PI * 2.0) / n;
        double wedge = step * 0.5;
        double rotRad = rotDeg * Math.PI / 180.0;
        using (SolidBrush rb = new SolidBrush(rayCol))
        {
            for (int i = 0; i < n; i++)
            {
                double a0 = i * step - Math.PI * 0.5 + rotRad;
                double a1 = a0 + wedge;
                PointF[] tri = new PointF[]
                {
                    new PointF(cx, cy),
                    new PointF(cx + (float)(Math.Cos(a0) * maxR), cy + (float)(Math.Sin(a0) * maxR)),
                    new PointF(cx + (float)(Math.Cos(a1) * maxR), cy + (float)(Math.Sin(a1) * maxR))
                };
                g.FillPolygon(rb, tri);
            }
        }
        float fadeH = Math.Min(area.Height * 0.28f, 64f);
        if (fadeH > 4f)
        {
            using (LinearGradientBrush tf = new LinearGradientBrush(
                new RectangleF(area.X, area.Y - 2f, area.Width, fadeH + 2f),
                fadeTop, Color.FromArgb(0, fadeTop), LinearGradientMode.Vertical))
            {
                tf.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(tf, area.X, area.Y - 1f, area.Width, fadeH + 1f);
            }
            using (LinearGradientBrush bf = new LinearGradientBrush(
                new RectangleF(area.X, area.Bottom - fadeH, area.Width, fadeH + 2f),
                Color.FromArgb(0, fadeBot), fadeBot, LinearGradientMode.Vertical))
            {
                bf.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(bf, area.X, area.Bottom - fadeH, area.Width, fadeH + 1f);
            }
        }
        g.Restore(st);
    }

    internal static void DrawWavyLines(Graphics g, RectangleF area, Color col, int rows, float amp, float waveLen, float strokeW, float phasePx)
    {
        GraphicsState st = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        float rowGap = area.Height / Math.Max(1, rows);
        int segs = Math.Max(16, (int)(area.Width / 10f));
        PointF[] pts = new PointF[segs + 1];
        using (Pen pen = new Pen(col, Math.Max(1f, strokeW)))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            for (int r = 0; r < rows; r++)
            {
                float y0 = area.Y + (r + 0.5f) * rowGap;
                float phase = (r % 2 == 0) ? 0f : 1.1f;
                for (int i = 0; i <= segs; i++)
                {
                    float x = area.X + area.Width * (i / (float)segs);
                    double th = ((x - area.X - phasePx) / Math.Max(8f, waveLen)) * Math.PI * 2.0 + phase;
                    pts[i] = new PointF(x, y0 + (float)(Math.Sin(th) * amp));
                }
                g.DrawLines(pen, pts);
            }
        }
        g.Restore(st);
    }

    internal static void DrawZigzagLines(Graphics g, RectangleF area, Color col, int rows, float amp, float step, float strokeW, float phasePx)
    {
        GraphicsState st = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        float rowGap = area.Height / Math.Max(1, rows);
        float stp = Math.Max(8f, step);
        float halfStep = stp * 0.5f;
        float wrap = phasePx % stp;
        if (wrap < 0f) wrap += stp;
        float baseOff = wrap - stp;
        int count = (int)Math.Ceiling((area.Width + stp * 2f) / halfStep) + 2;
        PointF[] pts = new PointF[count];
        using (Pen pen = new Pen(col, Math.Max(1f, strokeW)))
        {
            pen.LineJoin = LineJoin.Round;
            for (int r = 0; r < rows; r++)
            {
                float y0 = area.Y + (r + 0.5f) * rowGap;
                float shift = baseOff + ((r % 2 == 0) ? 0f : -halfStep * 0.5f);
                for (int i = 0; i < count; i++)
                    pts[i] = new PointF(area.X + shift + i * halfStep, y0 + ((i % 2 == 0) ? -amp : amp));
                g.DrawLines(pen, pts);
            }
        }
        g.Restore(st);
    }

    internal static void DrawDiagonalStripes(Graphics g, RectangleF area, Color col, float stripeW, float phasePx)
    {
        GraphicsState st = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        float w = Math.Max(6f, stripeW);
        float period = w * 2f;
        float wrap = phasePx % period;
        if (wrap < 0f) wrap += period;
        float diag = area.Height * 0.85f;
        using (SolidBrush br = new SolidBrush(col))
        {
            for (float x = area.X - diag - period + wrap; x < area.Right + diag + period; x += period)
            {
                PointF[] poly = new PointF[]
                {
                    new PointF(x, area.Y),
                    new PointF(x + w, area.Y),
                    new PointF(x + w - diag, area.Bottom),
                    new PointF(x - diag, area.Bottom)
                };
                g.FillPolygon(br, poly);
            }
        }
        g.Restore(st);
    }

    internal static void DrawConcentricRings(Graphics g, RectangleF area, float cx, float cy, Color ringCol, Color altCol, float step, float phasePx)
    {
        GraphicsState st = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        if (altCol.A > 0)
        {
            using (SolidBrush ab = new SolidBrush(altCol))
                g.FillRectangle(ab, area);
        }
        float maxR = (float)Math.Sqrt(area.Width * area.Width + area.Height * area.Height) * 0.72f;
        float stp = Math.Max(6f, step);
        float cycle = stp * 2f;
        float wrap = phasePx % cycle;
        if (wrap < 0f) wrap += cycle;
        if (ringCol.A > 0)
        {
            using (Pen rp = new Pen(ringCol, stp))
            {
                for (float rad = stp * 0.5f + wrap; rad <= maxR + cycle; rad += cycle)
                    g.DrawEllipse(rp, cx - rad, cy - rad, rad * 2f, rad * 2f);
            }
            if (wrap > stp)
            {
                float cr = wrap - stp;
                using (SolidBrush cb = new SolidBrush(ringCol))
                    g.FillEllipse(cb, cx - cr, cy - cr, cr * 2f, cr * 2f);
            }
        }
        g.Restore(st);
    }

    internal static void DrawWavyFillBar(
        Graphics g, RectangleF r, float progress, float ampScale,
        float phaseSec, Color activeCol, Color trackCol, float thick)
    {
        if (r.Width <= 4f || r.Height <= 2f) return;
        float prog = Clamp01(progress);
        float th = Math.Max(2f, thick);
        float cy = r.Y + r.Height * 0.5f;
        float ty = cy - th * 0.5f;
        float rad = th * 0.5f;
        using (SolidBrush tb = new SolidBrush(trackCol))
            Gfx.FillRoundF(g, new RectangleF(r.X, ty, r.Width, th), rad, tb);

        float actW = r.Width * prog;
        if (actW <= 2f) return;
        float amp = Math.Min(r.Height * 0.42f, Math.Max(2f, th * 0.95f)) * Clamp01(ampScale);
        if (amp <= 0.15f)
        {
            using (SolidBrush ab = new SolidBrush(activeCol))
                Gfx.FillRoundF(g, new RectangleF(r.X, ty, Math.Max(th, actW), th), rad, ab);
            return;
        }
        float waveLen = Math.Max(14f, th * 7.2f);
        double speed = phaseSec * Math.PI * 2.2;
        int segs = Math.Max(14, (int)(actW / 2.5f));
        PointF[] pts = new PointF[segs + 1];
        float fadeSpan = Math.Min(10f, actW * 0.25f);
        for (int i = 0; i <= segs; i++)
        {
            float x = r.X + actW * (i / (float)segs);
            float edgeFade = fadeSpan > 0.5f ? Math.Min(1f, Math.Min((x - r.X) / fadeSpan, (r.X + actW - x) / fadeSpan)) : 1f;
            double tht = ((x - r.X) / waveLen) * Math.PI * 2.0 - speed;
            pts[i] = new PointF(x, cy + (float)(Math.Sin(tht) * amp * edgeFade));
        }
        using (Pen p = new Pen(activeCol, th))
        {
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            g.DrawLines(p, pts);
        }
    }

    internal static void DrawRankedMiniList(
        Graphics g, RectangleF area, List<StatsShareEntry> list,
        bool isCircle, SlidePalette pal, float s, Font fRank, Font fTitle, Font fSub, float animSec)
    {
        if (list == null || list.Count <= 1 || area.Height < 28f * s) return;
        int show = Math.Min(4, list.Count - 1);
        float rowH = Math.Min(44f * s, area.Height / Math.Max(1, show));
        float artSz = Math.Min(32f * s, rowH - 8f * s);
        for (int i = 0; i < show; i++)
        {
            float ent = EaseEntrance(animSec, 0.36f + i * 0.075f, 0.34f);
            if (ent <= 0.01f) continue;
            StatsShareEntry item = list[i + 1];
            float ry = area.Y + i * rowH + (1f - ent) * 10f * s;
            Color inkC = Fade(pal.Ink, ent);
            Color mutC = Fade(pal.Muted, ent);
            Txt.Draw(g, (i + 2).ToString(), fRank, inkC, new RectangleF(area.X, ry, 20f * s, rowH), 1);
            RectangleF artRf = new RectangleF(area.X + 24f * s, ry + (rowH - artSz) * 0.5f, artSz, artSz);
            if (isCircle) DrawCircularArt(g, item.Art, artRf, Fade(Color.FromArgb(40, pal.Ink), ent), inkC);
            else DrawRoundedArt(g, item.Art, artRf, 5f * s, Fade(Color.FromArgb(40, pal.Ink), ent), inkC);

            float tx = artRf.Right + 10f * s;
            float tw = Math.Max(40f * s, area.Right - tx);
            Txt.Draw(g, item.Title ?? "", fTitle, inkC, new RectangleF(tx, ry + (rowH * 0.5f - 15f * s), tw, 16f * s), 0);
            string meta = item.Plays + (item.Plays == 1 ? " time" : " times") + " \u00B7 " + WrappedCopyBuilder.FormatClockDuration(item.Seconds);
            Txt.Draw(g, meta, fSub, mutC, new RectangleF(tx, ry + rowH * 0.5f + 1f * s, tw, 13f * s), 0);

            if (i < show - 1)
            {
                using (Pen divPen = new Pen(Fade(Color.FromArgb(pal.IsLight ? 28 : 40, pal.Ink.R, pal.Ink.G, pal.Ink.B), ent), 1f))
                    g.DrawLine(divPen, area.X + 24f * s, ry + rowH - 0.5f, area.Right, ry + rowH - 0.5f);
            }
        }
    }

    internal static void DrawWrapped(Graphics g, string text, Font f, Color col, RectangleF rect, StringAlignment align)
    {
        if (string.IsNullOrEmpty(text) || rect.Width <= 4f || rect.Height <= 4f) return;
        using (SolidBrush br = new SolidBrush(col))
        using (StringFormat sf = new StringFormat())
        {
            sf.Alignment = align;
            sf.LineAlignment = StringAlignment.Center;
            sf.Trimming = StringTrimming.EllipsisWord;
            g.DrawString(text, f, br, rect, sf);
        }
    }

    public static void RenderSlide(
        Graphics g, RectangleF dst, WrappedSnapshot snap,
        int slideIdx, int themeIdx, float scale, bool fullBleed)
    {
        RenderSlide(g, dst, snap, slideIdx, themeIdx, scale, fullBleed, 0f, 0f, -1f);
    }

    public static void RenderSlide(
        Graphics g, RectangleF dst, WrappedSnapshot snap,
        int slideIdx, int themeIdx, float scale, bool fullBleed,
        float topInset, float bottomInset)
    {
        RenderSlide(g, dst, snap, slideIdx, themeIdx, scale, fullBleed, topInset, bottomInset, -1f);
    }

    public static void RenderSlide(
        Graphics g, RectangleF dst, WrappedSnapshot snap,
        int slideIdx, int themeIdx, float scale, bool fullBleed,
        float topInset, float bottomInset, float animSec)
    {
        if (g == null || dst.Width < 20f || dst.Height < 20f) return;
        float s = Math.Max(0.35f, scale);
        int idx = Math.Max(0, Math.Min(SlideCount - 1, slideIdx));
        SlidePalette pal = ResolvePalette(snap, idx, themeIdx);

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        float cornerR = fullBleed ? 0f : (24f * s);
        using (GraphicsPath clipPath = cornerR > 0.5f ? Gfx.RoundF(dst, cornerR) : null)
        {
            if (clipPath != null) g.SetClip(clipPath, CombineMode.Intersect);
            else g.SetClip(dst, CombineMode.Intersect);

            using (LinearGradientBrush bgB = new LinearGradientBrush(dst, pal.BgTop, pal.BgBot, LinearGradientMode.Vertical))
            {
                bgB.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(bgB, dst);
            }

            RectangleF inner = new RectangleF(
                dst.X, dst.Y + Math.Max(0f, topInset),
                dst.Width, Math.Max(140f, dst.Height - Math.Max(0f, topInset) - Math.Max(0f, bottomInset)));
            float pad = 20f * s;

            if (snap != null)
            {
                switch (idx)
                {
                    case 0: RenderIntroSlide(g, dst, inner, pad, s, snap, pal, animSec); break;
                    case 1: RenderTimeSlide(g, dst, inner, pad, s, snap, pal, animSec); break;
                    case 2: RenderPeakHourSlide(g, dst, inner, pad, s, snap, pal, animSec); break;
                    case 3: RenderTopSongSlide(g, dst, inner, pad, s, snap, pal, animSec); break;
                    case 4: RenderStreakSlide(g, dst, inner, pad, s, snap, pal, animSec); break;
                    case 5: RenderTopArtistSlide(g, dst, inner, pad, s, snap, pal, animSec); break;
                    case 6: RenderArtistMixSlide(g, dst, inner, pad, s, snap, pal, animSec); break;
                    case 7: RenderBiggestDaySlide(g, dst, inner, pad, s, snap, pal, animSec); break;
                    case 8: RenderTopAlbumSlide(g, dst, inner, pad, s, snap, pal, animSec); break;
                    case 9: RenderListeningAgeSlide(g, dst, inner, pad, s, snap, pal, animSec); break;
                    default: RenderSummarySlide(g, dst, inner, pad, s, snap, pal, bottomInset <= 1f, animSec); break;
                }
            }
        }
        g.Restore(st);

        if (!fullBleed && cornerR > 0.5f)
        {
            using (Pen rim = new Pen(Color.FromArgb(46, 255, 255, 255), Math.Max(1f, s * 0.9f)))
            using (GraphicsPath gp = Gfx.RoundF(dst, cornerR))
                g.DrawPath(rim, gp);
        }
    }
}
