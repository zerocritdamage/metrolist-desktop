using System;
using System.Drawing;
using System.Drawing.Drawing2D;

static class M3ProgressIndicators
{
#if METROLIST_DEV
    public static float DefaultLinearHeightPx()
    {
        return Dimensions.DpF(4f);
    }
#endif

    public static float StopIndicatorDiameterPx(float trackH)
    {
        return Math.Max(Dimensions.DpF(3f), Math.Min(Dimensions.DpF(4f), trackH * 0.72f));
    }

    public static float TrackGapPx(float trackH)
    {
        return Math.Max(Dimensions.DpF(3f), Math.Min(Dimensions.DpF(4f), trackH));
    }

    public static void DrawLinear(
        Graphics g, RectangleF bounds, double progress, double buffered,
        Color activeCol, Color trackCol, float thickness, bool showStopIndicator)
    {
        if (g == null || bounds.Width <= 2f || bounds.Height <= 1f || thickness <= 0.4f) return;
        double prog = Math.Max(0.0, Math.Min(1.0, double.IsNaN(progress) || double.IsInfinity(progress) ? 0.0 : progress));
        double buf = Math.Max(prog, Math.Min(1.0, double.IsNaN(buffered) || double.IsInfinity(buffered) ? prog : buffered));
        float th = Math.Max(Dimensions.DpF(2f), thickness);
        float cy = bounds.Y + bounds.Height * 0.5f;
        float ty = cy - th * 0.5f;
        float rad = th * 0.5f;

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        if (showStopIndicator)
        {
            float actW = prog > 0.002 ? Math.Max(th, (float)(bounds.Width * prog)) : 0f;
            if (actW > 0.5f)
            {
                using (SolidBrush ab = new SolidBrush(activeCol))
                    Gfx.FillRoundF(g, new RectangleF(bounds.X, ty, Math.Min(bounds.Width, actW), th), rad, ab);
            }

            float gap = actW > 0.5f ? TrackGapPx(th) : 0f;
            float rightX = bounds.X + actW + gap;
            float rightW = bounds.Right - rightX;
            if (rightW > 2f)
            {
                using (SolidBrush tb = new SolidBrush(trackCol))
                    Gfx.FillRoundF(g, new RectangleF(rightX, ty, rightW, th), rad, tb);
            }

            if (prog < 0.985 && rightW > StopIndicatorDiameterPx(th) + 2f)
            {
                float dotD = StopIndicatorDiameterPx(th);
                float dotCx = bounds.Right - Math.Max(dotD * 0.5f + 1f, rad);
                using (SolidBrush db = new SolidBrush(activeCol))
                    g.FillEllipse(db, dotCx - dotD * 0.5f, cy - dotD * 0.5f, dotD, dotD);
            }
        }
        else
        {
            using (SolidBrush tb = new SolidBrush(trackCol))
                Gfx.FillRoundF(g, new RectangleF(bounds.X, ty, bounds.Width, th), rad, tb);
            if (buf > prog + 0.005)
            {
                int bufA = Math.Max(1, Math.Min(255, (int)Math.Round(activeCol.A * 0.38)));
                using (SolidBrush bb = new SolidBrush(Color.FromArgb(bufA, activeCol.R, activeCol.G, activeCol.B)))
                    Gfx.FillRoundF(g, new RectangleF(bounds.X, ty, Math.Max(th, (float)(bounds.Width * buf)), th), rad, bb);
            }
            if (prog > 0.002)
            {
                using (SolidBrush ab = new SolidBrush(activeCol))
                    Gfx.FillRoundF(g, new RectangleF(bounds.X, ty, Math.Max(th, (float)(bounds.Width * prog)), th), rad, ab);
            }
        }

        g.Restore(st);
    }

    public static void DrawLinearIndeterminate(
        Graphics g, RectangleF bounds, double elapsedSec,
        Color activeCol, Color trackCol, float thickness)
    {
        if (g == null || bounds.Width <= 4f || bounds.Height <= 1f || thickness <= 0.4f) return;
        float th = Math.Max(Dimensions.DpF(2f), thickness);
        float cy = bounds.Y + bounds.Height * 0.5f;
        float ty = cy - th * 0.5f;
        float rad = th * 0.5f;
        RectangleF trackRf = new RectangleF(bounds.X, ty, bounds.Width, th);

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        using (SolidBrush tb = new SolidBrush(trackCol))
            Gfx.FillRoundF(g, trackRf, rad, tb);

        double t = double.IsNaN(elapsedSec) || double.IsInfinity(elapsedSec) ? 0.0 : elapsedSec;
        float p = (float)((Math.Max(0.0, t) * 0.85) % 1.0);
        float eased = Anim.InOut(p);
        float segFrac = 0.26f + 0.18f * (float)Math.Sin(p * Math.PI);
        float segW = bounds.Width * segFrac;
        float segX = (bounds.X - segW) + (bounds.Width + segW) * eased;

        using (GraphicsPath clipPath = Gfx.RoundF(trackRf, rad))
        {
            g.SetClip(clipPath, CombineMode.Intersect);
            using (SolidBrush ib = new SolidBrush(activeCol))
                Gfx.FillRoundF(g, new RectangleF(segX, ty, segW, th), rad, ib);
        }

        g.Restore(st);
    }

    public static void DrawLinearWavy(
        Graphics g, RectangleF bounds, double progress, double phaseSec,
        Color activeCol, Color trackCol, float thickness, bool showStopIndicator)
    {
        if (g == null || bounds.Width <= 4f || bounds.Height <= 2f || thickness <= 0.4f) return;
        double prog = Math.Max(0.0, Math.Min(1.0, double.IsNaN(progress) || double.IsInfinity(progress) ? 0.0 : progress));
        float th = Math.Max(Dimensions.DpF(2f), thickness);
        float cy = bounds.Y + bounds.Height * 0.5f;
        float ty = cy - th * 0.5f;
        float rad = th * 0.5f;

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        float actLen = prog > 0.002 ? Math.Max(th, (float)(bounds.Width * prog)) : 0f;
        float actEnd = Math.Min(bounds.Right, bounds.X + actLen);
        float gap = actLen > 0.5f ? TrackGapPx(th) : 0f;
        float rightX = actEnd + gap;
        float rightW = bounds.Right - rightX;

        if (rightW > 2f)
        {
            using (SolidBrush tb = new SolidBrush(trackCol))
                Gfx.FillRoundF(g, new RectangleF(rightX, ty, rightW, th), rad, tb);
        }

        if (showStopIndicator && prog < 0.985 && rightW > StopIndicatorDiameterPx(th) + 2f)
        {
            float dotD = StopIndicatorDiameterPx(th);
            float dotCx = bounds.Right - Math.Max(dotD * 0.5f + 1f, rad);
            using (SolidBrush db = new SolidBrush(activeCol))
                g.FillEllipse(db, dotCx - dotD * 0.5f, cy - dotD * 0.5f, dotD, dotD);
        }

        float waveLen = actEnd - bounds.X;
        if (waveLen > 2f)
        {
            float amp = Math.Min(Dimensions.DpF(3f), Math.Max(Dimensions.DpF(1.8f), th * 0.65f));
            float wavelength = Dimensions.DpF(24f);
            double speed = phaseSec * Math.PI * 2.0;
            int segs = Math.Max(16, (int)(waveLen / Math.Max(1f, Dimensions.DpF(2.5f))));
            PointF[] pts = new PointF[segs + 1];
            float fadeSpan = Dimensions.DpF(8f);
            for (int i = 0; i <= segs; i++)
            {
                float x = bounds.X + waveLen * (i / (float)segs);
                float edgeFade = Math.Min(1f, Math.Min((x - bounds.X) / fadeSpan, (actEnd - x) / fadeSpan));
                double theta = ((x - bounds.X) / wavelength) * Math.PI * 2.0 - speed;
                pts[i] = new PointF(x, cy + (float)(Math.Sin(theta) * amp * edgeFade));
            }
            using (Pen p = new Pen(activeCol, th))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, pts);
            }
        }

        g.Restore(st);
    }

    public static void DrawLinearWavyIndeterminate(
        Graphics g, RectangleF bounds, double elapsedSec,
        Color activeCol, Color trackCol, float thickness)
    {
        if (g == null || bounds.Width <= 4f || bounds.Height <= 2f || thickness <= 0.4f) return;
        float th = Math.Max(Dimensions.DpF(2f), thickness);
        float cy = bounds.Y + bounds.Height * 0.5f;
        float ty = cy - th * 0.5f;
        float rad = th * 0.5f;
        double t = double.IsNaN(elapsedSec) || double.IsInfinity(elapsedSec) ? 0.0 : Math.Max(0.0, elapsedSec);

        float p = (float)((t * 0.72) % 1.0);
        float eased = Anim.InOut(p);
        float segFrac = 0.34f + 0.22f * (float)Math.Sin(p * Math.PI);
        float segW = bounds.Width * segFrac;
        float rawStart = (bounds.X - segW) + (bounds.Width + segW) * eased;
        float segStart = Math.Max(bounds.X, rawStart);
        float segEnd = Math.Min(bounds.Right, rawStart + segW);
        float gap = TrackGapPx(th);

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        using (SolidBrush tb = new SolidBrush(trackCol))
        {
            float leftW = (segStart - gap) - bounds.X;
            if (leftW > 2f)
                Gfx.FillRoundF(g, new RectangleF(bounds.X, ty, leftW, th), rad, tb);
            float rightX = segEnd + gap;
            float rightW = bounds.Right - rightX;
            if (rightW > 2f)
                Gfx.FillRoundF(g, new RectangleF(rightX, ty, rightW, th), rad, tb);
        }

        float waveLen = segEnd - segStart;
        if (waveLen > 2f)
        {
            float amp = Math.Min(Dimensions.DpF(3f), Math.Max(Dimensions.DpF(2f), th * 0.7f));
            float wavelength = Dimensions.DpF(22f);
            double phase = t * Math.PI * 2.2;
            int segs = Math.Max(14, (int)(waveLen / Math.Max(1f, Dimensions.DpF(2.5f))));
            PointF[] pts = new PointF[segs + 1];
            float fadeSpan = Dimensions.DpF(6f);
            for (int i = 0; i <= segs; i++)
            {
                float x = segStart + waveLen * (i / (float)segs);
                float edgeFade = Math.Min(1f, Math.Min((x - segStart) / fadeSpan, (segEnd - x) / fadeSpan));
                double theta = ((x - bounds.X) / wavelength) * Math.PI * 2.0 - phase;
                pts[i] = new PointF(x, cy + (float)(Math.Sin(theta) * amp * edgeFade));
            }
            using (Pen pen = new Pen(activeCol, th))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, pts);
            }
        }

        g.Restore(st);
    }

    public static void DrawCircular(
        Graphics g, RectangleF bounds, double progress,
        Color activeCol, Color trackCol, float thickness, bool gapEnabled)
    {
        if (g == null || bounds.Width <= 4f || bounds.Height <= 4f || thickness <= 0.4f) return;
        double prog = Math.Max(0.0, Math.Min(1.0, double.IsNaN(progress) || double.IsInfinity(progress) ? 0.0 : progress));
        float r = (Math.Min(bounds.Width, bounds.Height) - thickness) * 0.5f;
        if (r <= 1.5f) return;
        float cx = bounds.X + bounds.Width * 0.5f;
        float cy = bounds.Y + bounds.Height * 0.5f;
        RectangleF arcRect = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        using (Pen tr = new Pen(trackCol, thickness))
        {
            tr.StartCap = LineCap.Round;
            tr.EndCap = LineCap.Round;
            if (!gapEnabled || prog <= 0.002)
            {
                g.DrawEllipse(tr, arcRect);
            }
            else if (prog < 0.995)
            {
                double gapDeg = ((thickness + Dimensions.DpF(4f)) / Math.Max(4f, r)) * (180.0 / Math.PI);
                float startDeg = (float)(-90.0 + prog * 360.0 + gapDeg);
                float sweepDeg = (float)(360.0 - prog * 360.0 - gapDeg * 2.0);
                if (sweepDeg > 2f)
                    g.DrawArc(tr, arcRect, startDeg, sweepDeg);
            }
        }

        if (prog > 0.002)
        {
            using (Pen act = new Pen(activeCol, thickness))
            {
                act.StartCap = LineCap.Round;
                act.EndCap = LineCap.Round;
                g.DrawArc(act, arcRect, -90f, (float)(360.0 * prog));
            }
        }

        g.Restore(st);
    }

    public static void DrawCircularIndeterminate(
        Graphics g, RectangleF bounds, double elapsedSec,
        Color activeCol, Color trackCol, float thickness)
    {
        if (g == null || bounds.Width <= 4f || bounds.Height <= 4f || thickness <= 0.4f) return;
        double t = double.IsNaN(elapsedSec) || double.IsInfinity(elapsedSec) ? 0.0 : elapsedSec;
        float ang = (float)((Math.Max(0.0, t) * 300.0) % 360.0);

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        if (trackCol.A > 0)
        {
            using (Pen tr = new Pen(trackCol, thickness))
                g.DrawEllipse(tr, bounds);
        }
        using (Pen p = new Pen(activeCol, thickness))
        {
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            g.DrawArc(p, bounds, ang, 100f);
        }

        g.Restore(st);
    }

    public static void DrawCircularWavy(
        Graphics g, RectangleF bounds, double progress, double phaseSec,
        Color activeCol, Color trackCol, float thickness, int waves)
    {
        if (g == null || bounds.Width <= 4f || bounds.Height <= 4f || thickness <= 0.4f) return;
        double prog = Math.Max(0.0, Math.Min(1.0, progress));
        float cx = bounds.X + bounds.Width * 0.5f;
        float cy = bounds.Y + bounds.Height * 0.5f;
        float ampMax = Math.Min(Dimensions.DpF(1.75f), thickness * 0.44f);
        float baseR = (Math.Min(bounds.Width, bounds.Height) - thickness) * 0.5f - ampMax;
        if (baseR <= 1.5f) return;

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        double rotDeg = (phaseSec * 24.0) % 360.0;
        double baseStartDeg = -90.0 + rotDeg;
        double gapDeg = ((thickness + Dimensions.DpF(4.0f)) / Math.Max(4f, baseR)) * (180.0 / Math.PI);
        RectangleF trackRect = new RectangleF(cx - baseR, cy - baseR, baseR * 2f, baseR * 2f);

        using (Pen trackPen = new Pen(trackCol, thickness))
        {
            trackPen.StartCap = LineCap.Round;
            trackPen.EndCap = LineCap.Round;
            if (prog <= 0.002)
            {
                g.DrawArc(trackPen, trackRect, 0f, 360f);
            }
            else if (prog < 0.995)
            {
                float trackStartDeg = (float)(baseStartDeg + prog * 360.0 + gapDeg);
                float trackSweepDeg = (float)(360.0 - prog * 360.0 - gapDeg * 2.0);
                if (trackSweepDeg > 2f)
                    g.DrawArc(trackPen, trackRect, trackStartDeg, trackSweepDeg);
            }
        }

        if (prog > 0.002)
        {
            int waveCount = Math.Max(5, waves);
            float amp = ampMax;
            if (prog < 0.08) amp *= (float)(prog / 0.08);
            else if (prog > 0.94) amp *= (float)Math.Max(0.0, (1.0 - prog) / 0.06);

            double wavePhase = phaseSec * Math.PI * 1.7;
            int segs = Math.Max(24, (int)Math.Ceiling(prog * 120.0));
            PointF[] pts = new PointF[segs + 1];
            double startRad = baseStartDeg * Math.PI / 180.0;
            double maxAng = prog * Math.PI * 2.0;
            for (int s = 0; s <= segs; s++)
            {
                double frac = (double)s / segs;
                double theta = startRad + frac * maxAng;
                double edge = Math.Min(1.0, Math.Min(frac, 1.0 - frac) * 7.0);
                double endTaper = (s == 0 || s == segs) ? 0.0 : Math.Sin(edge * Math.PI * 0.5);
                float r = baseR + (float)(amp * endTaper * Math.Sin(waveCount * (frac * maxAng) - wavePhase));
                pts[s] = new PointF(cx + r * (float)Math.Cos(theta), cy + r * (float)Math.Sin(theta));
            }
            using (Pen actPen = new Pen(activeCol, thickness))
            {
                actPen.StartCap = LineCap.Round;
                actPen.EndCap = LineCap.Round;
                actPen.LineJoin = LineJoin.Round;
                g.DrawLines(actPen, pts);
            }
        }

        g.Restore(st);
    }

    static double M3ShapeRadius(int shapeIdx, double th)
    {
        switch (shapeIdx % 7)
        {
            case 0:
                return 0.78 + 0.22 * Math.Cos(10.0 * th);
            case 1:
                return 0.85 + 0.15 * Math.Cos(9.0 * th);
            case 2:
            {
                double step = 2.0 * Math.PI / 5.0;
                double a = ((th % step) + step) % step - step * 0.5;
                double cosA = Math.Max(0.35, Math.Cos(a));
                double invR = cosA / Math.Cos(step * 0.5);
                return 0.94 / Math.Pow(Math.Pow(invR, 4.0) + 0.22, 0.25);
            }
            case 3:
            {
                double cx = Math.Abs(Math.Cos(th)) / 1.04;
                double sy = Math.Abs(Math.Sin(th)) / 0.56;
                return 0.96 / Math.Pow(Math.Pow(cx, 3.8) + Math.Pow(sy, 3.8), 1.0 / 3.8);
            }
            case 4:
                return 0.80 + 0.20 * Math.Cos(8.0 * th);
            case 5:
                return 0.75 + 0.25 * Math.Cos(4.0 * th);
            default:
            {
                double cx = Math.Abs(Math.Cos(th)) / 0.94;
                double sy = Math.Abs(Math.Sin(th)) / 0.76;
                return 0.96 / Math.Pow(Math.Pow(cx, 3.2) + Math.Pow(sy, 3.2), 1.0 / 3.2);
            }
        }
    }

    public static void DrawLoadingIndicator(Graphics g, float cx, float cy, float radius, double sec, Color color)
    {
        if (g == null || radius <= 2f) return;
        double phase = Math.Max(0.0, sec) / 0.65;
        long stepIdx = (long)Math.Floor(phase);
        int idx0 = (int)(stepIdx % 7);
        int idx1 = (idx0 + 1) % 7;
        double f = phase - stepIdx;

        double moveF = Math.Max(0.0, Math.Min(1.0, (f - 0.12) / 0.76));
        double ease = moveF < 0.5
            ? 4.0 * moveF * moveF * moveF
            : 1.0 - Math.Pow(-2.0 * moveF + 2.0, 3.0) / 2.0;
        double spring = ease + Math.Sin(moveF * Math.PI) * 0.055 * (1.0 - moveF);

        double rot = phase * (Math.PI / 3.2) + (stepIdx + ease) * (Math.PI / 5.0);
        const int N = 72;
        PointF[] pts = new PointF[N];
        for (int i = 0; i < N; i++)
        {
            double th = i * (2.0 * Math.PI / N);
            double r0 = M3ShapeRadius(idx0, th);
            double r1 = M3ShapeRadius(idx1, th);
            double rr = radius * (r0 + (r1 - r0) * spring);
            double a = th + rot;
            pts[i] = new PointF(cx + (float)(rr * Math.Cos(a)), cy + (float)(rr * Math.Sin(a)));
        }

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath gp = new GraphicsPath())
        using (SolidBrush sb = new SolidBrush(color))
        {
            gp.AddClosedCurve(pts, 0.35f);
            g.FillPath(sb, gp);
        }
        g.Restore(st);
    }
}
