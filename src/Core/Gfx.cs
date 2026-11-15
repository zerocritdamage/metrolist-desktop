using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Gfx
{
    public static GraphicsPath Round(Rectangle r, int radius)
    {
        return RoundF(new RectangleF(r.X, r.Y, r.Width, r.Height), radius);
    }

    public static GraphicsPath RoundF(RectangleF r, float radius)
    {
        GraphicsPath p = new GraphicsPath();
        if (radius <= 0f || r.Width <= 1f || r.Height <= 1f) { p.AddRectangle(r); return p; }
        float half = Math.Max(0.5f, Math.Min(r.Width, r.Height) / 2f);
        float rad = radius >= half ? half : radius;
        float d = Math.Max(1f, rad * 2f);
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRoundF(Graphics g, RectangleF rf, float radius, Brush brush)
    {
        if (rf.Width <= 1f || rf.Height <= 1f || brush == null) return;
        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        bool isCircle = Math.Abs(rf.Width - rf.Height) <= 1.5f && radius >= Math.Min(rf.Width, rf.Height) / 2f - 0.5f;
        if (isCircle)
            g.FillEllipse(brush, rf);
        else
            using (GraphicsPath p = RoundF(rf, radius))
                g.FillPath(brush, p);
        g.Restore(st);
    }

    public static void DrawRoundOutline(Graphics g, Rectangle r, float radius, Pen pen)
    {
        if (r.Width <= 1 || r.Height <= 1 || pen == null) return;
        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
        bool isCircle = Math.Abs(rf.Width - rf.Height) <= 1.5f && radius >= Math.Min(rf.Width, rf.Height) / 2f - 0.5f;
        if (isCircle)
            g.DrawEllipse(pen, rf);
        else
            using (GraphicsPath p = RoundF(rf, radius))
                g.DrawPath(pen, p);
        g.Restore(st);
    }

    private static Rectangle CropSrcRect(Image img, Rectangle dest)
    {
        if (img == null || img.Width <= 0 || img.Height <= 0 || dest.Width <= 0 || dest.Height <= 0)
            return new Rectangle(0, 0, img != null ? img.Width : 1, img != null ? img.Height : 1);
        float srcAspect = (float)img.Width / img.Height;
        float dstAspect = (float)dest.Width / dest.Height;
        if (Math.Abs(srcAspect - dstAspect) < 0.02f)
            return new Rectangle(0, 0, img.Width, img.Height);
        if (srcAspect > dstAspect)
        {
            int newW = Math.Max(1, (int)Math.Round(img.Height * dstAspect));
            int x = (img.Width - newW) / 2;
            return new Rectangle(x, 0, newW, img.Height);
        }
        else
        {
            int newH = Math.Max(1, (int)Math.Round(img.Width / dstAspect));
            int y = (img.Height - newH) / 2;
            return new Rectangle(0, y, img.Width, newH);
        }
    }

    public static void DrawRoundImage(Graphics g, Image img, Rectangle r, int rad)
    {
        DrawRoundImageAlpha(g, img, r, rad, 1f);
    }

    public static void DrawRoundImageAlpha(Graphics g, Image img, Rectangle r, int rad, float alpha)
    {
        if (img == null || alpha <= 0.003f || r.Width <= 1 || r.Height <= 1) return;
        Rectangle src = Rectangle.Intersect(CropSrcRect(img, r), new Rectangle(0, 0, img.Width, img.Height));
        if (src.Width <= 0 || src.Height <= 0) return;

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        using (ImageAttributes ia = new ImageAttributes())
        {
            ia.SetWrapMode(WrapMode.TileFlipXY);
            if (alpha < 0.999f)
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = Math.Min(1f, alpha);
                ia.SetColorMatrix(cm);
            }

            if (rad <= 0)
            {
                g.SetClip(r, CombineMode.Intersect);
                g.DrawImage(img, r, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            else
            {
                using (TextureBrush tb = new TextureBrush(img, src, ia))
                {
                    tb.TranslateTransform(r.X, r.Y);
                    tb.ScaleTransform(r.Width / (float)src.Width, r.Height / (float)src.Height);
                    RectangleF rf = new RectangleF(r.X, r.Y, r.Width, r.Height);
                    bool isCircle = Math.Abs(rf.Width - rf.Height) <= 1.5f && rad >= Math.Min(rf.Width, rf.Height) / 2f - 0.5f;
                    if (isCircle)
                        g.FillEllipse(tb, rf);
                    else
                        using (GraphicsPath p = RoundF(rf, rad))
                            g.FillPath(tb, p);
                }
            }
        }
        g.Restore(st);
    }

    // Material 3 Expressive Loading Indicator #1 (Uncontained morphing polygon sequence)
    static double M3ShapeRadius(int shapeIdx, double th)
    {
        switch (shapeIdx % 7)
        {
            case 0: // SoftBurst (10-petal soft star)
                return 0.78 + 0.22 * Math.Cos(10.0 * th);
            case 1: // Cookie9 (9-sided scalloped cookie)
                return 0.85 + 0.15 * Math.Cos(9.0 * th);
            case 2: // Rounded Pentagon
            {
                double step = 2.0 * Math.PI / 5.0;
                double a = ((th % step) + step) % step - step * 0.5;
                double cosA = Math.Max(0.35, Math.Cos(a));
                double invR = cosA / Math.Cos(step * 0.5);
                return 0.94 / Math.Pow(Math.Pow(invR, 4.0) + 0.22, 0.25);
            }
            case 3: // Pill (capsule squircle)
            {
                double cx = Math.Abs(Math.Cos(th)) / 1.04;
                double sy = Math.Abs(Math.Sin(th)) / 0.56;
                return 0.96 / Math.Pow(Math.Pow(cx, 3.8) + Math.Pow(sy, 3.8), 1.0 / 3.8);
            }
            case 4: // Sunny (8-pointed rounded sun)
                return 0.80 + 0.20 * Math.Cos(8.0 * th);
            case 5: // Cookie4 (4-leaf clover/cookie)
                return 0.75 + 0.25 * Math.Cos(4.0 * th);
            default: // Rounded Oval / Squircle
            {
                double cx = Math.Abs(Math.Cos(th)) / 0.94;
                double sy = Math.Abs(Math.Sin(th)) / 0.76;
                return 0.96 / Math.Pow(Math.Pow(cx, 3.2) + Math.Pow(sy, 3.2), 1.0 / 3.2);
            }
        }
    }

    public static void DrawM3LoadingIndicator(Graphics g, float cx, float cy, float radius, double sec, Color color)
    {
        if (radius <= 2f) return;
        double phase = Math.Max(0.0, sec) / 0.65;
        long stepIdx = (long)Math.Floor(phase);
        int idx0 = (int)(stepIdx % 7);
        int idx1 = (idx0 + 1) % 7;
        double f = phase - stepIdx;

        // Hold briefly on each shape then morph smoothly with subtle M3 expressive spring
        double moveF = Math.Max(0.0, Math.Min(1.0, (f - 0.12) / 0.76));
        double ease = moveF < 0.5
            ? 4.0 * moveF * moveF * moveF
            : 1.0 - Math.Pow(-2.0 * moveF + 2.0, 3.0) / 2.0;
        double spring = ease + Math.Sin(moveF * Math.PI) * 0.055 * (1.0 - moveF);

        // Accumulate step rotation continuously so angle never snaps backward across shape transitions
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

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

    public static void DarkTitleBar(IntPtr handle)
    {
        try
        {
            int v = 1;
            DwmSetWindowAttribute(handle, 20, ref v, 4);
            DwmSetWindowAttribute(handle, 19, ref v, 4);
        }
        catch { }
    }
}
