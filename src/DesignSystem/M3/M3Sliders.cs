using System;
using System.Drawing;
using System.Drawing.Drawing2D;

enum M3SliderStyle
{
    Default = 0,
    Wavy = 1
}

static class M3Sliders
{
#if METROLIST_DEV
    public static float DefaultHandleWidthPx(bool dragging)
    {
        return Dimensions.DpF(dragging ? 2.8f : 4f);
    }
#endif

    public static float HandleGapPx(float trackH, float unitScale)
    {
        float s = Math.Max(0.25f, unitScale);
        return Math.Max(3.5f * s, Math.Min(6f * s, trackH * 0.375f));
    }

    public static float StopIndicatorDiameterPx(float trackH, float unitScale)
    {
        float s = Math.Max(0.25f, unitScale);
        return Math.Max(2.8f * s, Math.Min(4f * s, trackH * 0.34f));
    }

    public static float InnerCornerRadiusPx(float unitScale)
    {
        return 2.2f * Math.Max(0.25f, unitScale);
    }

#if METROLIST_DEV
    public static double ValueFromX(RectangleF bounds, float x, float handleWidth)
    {
        float hw = Math.Max(0f, handleWidth);
        float usable = Math.Max(1f, bounds.Width - hw);
        double f = (x - (bounds.X + hw * 0.5f)) / usable;
        return Math.Max(0.0, Math.Min(1.0, double.IsNaN(f) || double.IsInfinity(f) ? 0.0 : f));
    }
#endif

    public static void DrawPlaybackSlider(
        Graphics g, RectangleF rf, double val, double buf, M3SliderStyle style,
        bool playing, bool dragging, double phaseSec, Color activeCol, Color trackCol)
    {
        DrawPlaybackSlider(g, rf, val, buf, style, playing, dragging, phaseSec, activeCol, trackCol,
            Dimensions.UiScale, false, false);
    }

    public static void DrawPlaybackSlider(
        Graphics g, RectangleF rf, double val, double buf, M3SliderStyle style,
        bool playing, bool dragging, double phaseSec, Color activeCol, Color trackCol,
        float unitScale, bool compact, bool hovered)
    {
        if (g == null || rf.Width < 12f || rf.Height < 4f) return;
        float s = Math.Max(0.25f, unitScale);
        float clampedVal = (float)Math.Max(0.0, Math.Min(1.0, double.IsNaN(val) || double.IsInfinity(val) ? 0.0 : val));
        float clampedBuf = (float)Math.Max(clampedVal, Math.Min(1.0, double.IsNaN(buf) || double.IsInfinity(buf) ? clampedVal : buf));

        if (style == M3SliderStyle.Default)
        {
            DrawThickSlider(g, rf, clampedVal, activeCol, trackCol, activeCol, false,
                (compact ? 6.5f : 14f) * s, (compact ? 15f : 32f) * s, dragging, s);
            return;
        }

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        float cy = rf.Y + rf.Height * 0.5f;

        float trackH = (compact ? 3.0f : 4f) * s;
        float thumbR = (compact ? (dragging ? 5.2f : 4.6f) : 7.5f) * s;
        float usableW = Math.Max(1f, rf.Width - thumbR * 2f);
        float px = rf.X + thumbR + clampedVal * usableW;
        float gap = (compact ? 3.5f : 5f) * s;

        float rightStart = px + thumbR + gap;
        float rightW = rf.Right - rightStart;
        if (rightW > 1.5f * s)
        {
            using (SolidBrush ib = new SolidBrush(trackCol))
                Gfx.FillRoundF(g, new RectangleF(rightStart, cy - trackH * 0.5f, rightW, trackH), trackH * 0.5f, ib);
            if (rightW > (compact ? 7f : 8f) * s)
            {
                float dotD = compact ? (2.4f * s) : StopIndicatorDiameterPx(trackH, s);
                float dotX = compact
                    ? (rf.Right - Math.Max(dotD + 1.5f * s, trackH * 0.5f + 0.5f * s))
                    : (rf.Right - 4f * s + dotD * 0.5f);
                using (SolidBrush db = new SolidBrush(activeCol))
                    g.FillEllipse(db, dotX - dotD * 0.5f, cy - dotD * 0.5f, dotD, dotD);
            }
        }

        float waveEnd = px - thumbR - gap;
        float waveLen = waveEnd - rf.X;
        if (waveLen > 1.5f * s)
        {
            bool animateWave = playing && !dragging;
            float amp = animateWave ? (compact ? 1.9f : 2.6f) * s : 0f;
            float wavelength = (compact ? 20f : 26f) * s;
            double speed = phaseSec * Math.PI * 2.0;
            if (amp < 0.2f)
            {
                using (Pen p = new Pen(activeCol, trackH))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawLine(p, rf.X, cy, waveEnd, cy);
                }
            }
            else
            {
                float step = Math.Max(1f, (compact ? 2.2f : 2.5f) * s);
                int segs = Math.Max(compact ? 14 : 16, (int)(waveLen / step));
                PointF[] pts = new PointF[segs + 1];
                float fadeSpan = (compact ? 6f : 8f) * s;
                for (int i = 0; i <= segs; i++)
                {
                    float x = rf.X + waveLen * (i / (float)segs);
                    float edgeFade = Math.Min(1f, Math.Min((x - rf.X) / fadeSpan, (waveEnd - x) / fadeSpan));
                    double theta = ((x - rf.X) / wavelength) * Math.PI * 2.0 - speed;
                    float y = cy + (float)(Math.Sin(theta) * amp * edgeFade);
                    pts[i] = new PointF(x, y);
                }
                using (Pen p = new Pen(activeCol, trackH))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, pts);
                }
            }
        }

        using (SolidBrush tb = new SolidBrush(activeCol))
        {
            g.FillEllipse(tb, px - thumbR, cy - thumbR, thumbR * 2f, thumbR * 2f);
        }

        g.Restore(st);
    }

    public static void DrawThickSlider(
        Graphics g, RectangleF r, double val, Color actCol, Color inactCol,
        Color dotCol, bool showTicks, float trackH, float thumbH, bool dragging)
    {
        DrawThickSlider(g, r, val, actCol, inactCol, dotCol, showTicks, trackH, thumbH, dragging, Dimensions.UiScale);
    }

    public static void DrawThickSlider(
        Graphics g, RectangleF r, double val, Color actCol, Color inactCol,
        Color dotCol, bool showTicks, float trackH, float thumbH, bool dragging, float unitScale)
    {
        if (g == null || r.Width < 12f || r.Height < 4f) return;
        float s = Math.Max(0.25f, unitScale);
        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        float clampedVal = (float)Math.Max(0.0, Math.Min(1.0, double.IsNaN(val) || double.IsInfinity(val) ? 0.0 : val));
        float thumbW = dragging ? Math.Max(2.4f * s, trackH * 0.24f) : Math.Max(3.0f * s, trackH * 0.30f);
        float gap = HandleGapPx(trackH, s);
        float usableW = Math.Max(1f, r.Width - thumbW);
        float px = r.X + thumbW / 2f + clampedVal * usableW;
        float cy = r.Y + r.Height / 2f;
        float ty = cy - trackH / 2f;
        float outerRad = trackH / 2f;
        float innerRad = InnerCornerRadiusPx(s);

        float leftEnd = px - thumbW / 2f - gap;
        float leftW = leftEnd - r.X;
        if (leftW > 2f * s)
        {
            RectangleF lr = new RectangleF(r.X, ty, leftW, trackH);
            using (GraphicsPath lp = Gfx.AsymRoundF(lr, outerRad, Math.Min(innerRad, leftW / 2f)))
            using (SolidBrush ab = new SolidBrush(actCol))
                g.FillPath(ab, lp);
        }

        float rightStart = px + thumbW / 2f + gap;
        float rightW = r.Right - rightStart;
        if (rightW > 2f * s)
        {
            RectangleF rr = new RectangleF(rightStart, ty, rightW, trackH);
            using (GraphicsPath rp = Gfx.AsymRoundF(rr, Math.Min(innerRad, rightW / 2f), outerRad))
            using (SolidBrush ib = new SolidBrush(inactCol))
                g.FillPath(ib, rp);
        }

        if (showTicks)
        {
            using (SolidBrush tb = new SolidBrush(dotCol))
            {
                int steps = 16;
                for (int i = 0; i <= steps; i++)
                {
                    float tx = r.X + 6f * s + (r.Width - 12f * s) * (i / (float)steps);
                    if (Math.Abs(tx - px) > thumbW / 2f + gap + 1.5f * s)
                        g.FillEllipse(tb, tx - 1.5f * s, cy - 1.5f * s, 3f * s, 3f * s);
                }
            }
        }
        else if (rightW > 9f * s)
        {
            float dotD = StopIndicatorDiameterPx(trackH, s);
            float dotX = r.Right - Math.Max(dotD + 2f * s, outerRad + 0.5f * s);
            using (SolidBrush db = new SolidBrush(dotCol))
                g.FillEllipse(db, new RectangleF(dotX - dotD / 2f, cy - dotD / 2f, dotD, dotD));
        }

        RectangleF thumbRect = new RectangleF(px - thumbW / 2f, cy - thumbH / 2f, thumbW, thumbH);
        using (SolidBrush thB = new SolidBrush(actCol))
            Gfx.FillRoundF(g, thumbRect, thumbW / 2f, thB);

        g.Restore(st);
    }
}
