using System;
using System.Drawing;
using System.Drawing.Drawing2D;

#if METROLIST_DEV
enum M3CardStyle
{
    Filled,
    Elevated,
    Outlined
}
#endif

static class M3Cards
{
#if METROLIST_DEV
    public static float DefaultCornerRadiusPx()
    {
        return Dimensions.DpF(12f);
    }

    public static float GroupOuterRadiusPx()
    {
        return Dimensions.DpF(20f);
    }

    public static float GroupInnerRadiusPx()
    {
        return Dimensions.DpF(4f);
    }

    public static void DrawCard(
        Graphics g, RectangleF r, M3CardStyle style,
        float cornerRadius, float hoverAmt, float pressAmt)
    {
        Color fill;
        Color outline = Color.Transparent;
        bool elevated = false;
        if (style == M3CardStyle.Elevated)
        {
            fill = Theme.SurfaceContainerLow;
            elevated = true;
        }
        else if (style == M3CardStyle.Outlined)
        {
            fill = Theme.Surface;
            outline = Theme.OutlineVariant;
        }
        else
        {
            fill = Theme.SurfaceContainerHighest;
        }
        DrawCard(g, r, fill, outline, cornerRadius, hoverAmt, pressAmt, elevated);
    }

    public static void DrawCard(
        Graphics g, RectangleF r, Color fill, Color outline,
        float cornerRadius, float hoverAmt, float pressAmt, bool elevated)
    {
        if (g == null || r.Width <= 1f || r.Height <= 1f) return;
        float rad = cornerRadius >= 0f ? Math.Min(Math.Min(r.Width, r.Height) * 0.5f, cornerRadius) : DefaultCornerRadiusPx();
        Color finalFill = M3Buttons.ApplyStateLayer(fill, Theme.Text, hoverAmt, pressAmt);

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        if (elevated)
        {
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(Theme.LightMode ? 24 : 50, 0, 0, 0)))
                Gfx.FillRoundF(g, new RectangleF(r.X, r.Y + Dimensions.DpF(1.5f), r.Width, r.Height), rad, sh);
        }

        if (finalFill.A > 0)
        {
            using (GraphicsPath gp = Gfx.RoundF(r, rad))
            using (SolidBrush sb = new SolidBrush(finalFill))
                g.FillPath(sb, gp);
        }

        if (outline.A > 0)
        {
            RectangleF strokeR = RectangleF.Inflate(r, -0.5f, -0.5f);
            float strokeRad = Math.Max(0f, rad - 0.5f);
            using (GraphicsPath op = Gfx.RoundF(strokeR, strokeRad))
            using (Pen pen = new Pen(outline, 1f))
                g.DrawPath(pen, op);
        }

        g.Restore(st);
    }
#endif

    public static void DrawSegmentedItem(
        Graphics g, RectangleF rf, bool isFirst, bool isLast,
        float outerR, float innerR, Color fill, float pressMorph)
    {
        if (g == null || rf.Width <= 1f || rf.Height <= 1f) return;
        float morph = Math.Max(0f, Math.Min(1f, pressMorph));
        float topR = isFirst ? outerR : (innerR + (outerR - innerR) * morph);
        float botR = isLast ? outerR : (innerR + (outerR - innerR) * morph);

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using (GraphicsPath gp = Gfx.AsymRoundVertF(rf, topR, botR))
        using (SolidBrush sb = new SolidBrush(fill))
            g.FillPath(sb, gp);
        g.Restore(st);
    }

    public static void DrawSegmentedItem(
        Graphics g, RectangleF rf, bool isFirst, bool isLast,
        float outerR, float innerR, Color fill, Color contentCol,
        float hoverAmt, float pressAmt, float pressMorph)
    {
        Color finalFill = M3Buttons.ApplyStateLayer(fill, contentCol, hoverAmt, pressAmt);
        DrawSegmentedItem(g, rf, isFirst, isLast, outerR, innerR, finalFill, pressMorph);
    }
}
