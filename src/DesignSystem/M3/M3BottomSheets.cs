using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Material 3 Bottom Sheet container & drag handle primitive
// Specs: 28dp top corners, 32dp x 4dp pill drag handle (onSurfaceVariant @ 40%), modal scrim.
static class M3BottomSheets
{
    public const int DefaultScrimMaxAlpha = 138;

    public static float TopCornerRadiusPx { get { return Dimensions.DpF(28f); } }
    public static float DragHandleWidthPx { get { return Dimensions.DpF(32f); } }
    public static float DragHandleHeightPx { get { return Dimensions.DpF(4f); } }
    public static float DragHandleTopOffsetPx { get { return Dimensions.DpF(10f); } }

    public static int ScrimAlpha(float sheetAnim)
    {
        float clamped = sheetAnim < 0f ? 0f : (sheetAnim > 1f ? 1f : sheetAnim);
        return Math.Max(0, Math.Min(155, (int)Math.Round(DefaultScrimMaxAlpha * clamped)));
    }

    public static void DrawSheetContainer(Graphics g, RectangleF sheetRect, bool drawBorder)
    {
        if (g == null || sheetRect.Width <= 2f || sheetRect.Height <= 2f) return;
        float topRad = TopCornerRadiusPx;

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        RectangleF fillRf = new RectangleF(sheetRect.X, sheetRect.Y, sheetRect.Width, sheetRect.Height + 36f);
        using (GraphicsPath sp = Gfx.AsymRoundVertF(fillRf, topRad, 0f))
        using (SolidBrush sb = new SolidBrush(Theme.SheetBg()))
            g.FillPath(sb, sp);

        if (drawBorder)
        {
            RectangleF borderRf = new RectangleF(sheetRect.X + 0.5f, sheetRect.Y + 0.5f, Math.Max(1f, sheetRect.Width - 1f), sheetRect.Height + 36f);
            using (GraphicsPath sp = Gfx.AsymRoundVertF(borderRf, topRad, 0f))
            using (Pen bp = new Pen(Color.FromArgb(55, Theme.OutlineVariant), 1f))
                g.DrawPath(bp, sp);
        }

        g.Restore(st);
    }

    public static void DrawDragHandle(Graphics g, RectangleF sheetRect)
    {
        DrawDragHandle(g, sheetRect, DragHandleTopOffsetPx);
    }

    public static void DrawDragHandle(Graphics g, RectangleF sheetRect, float topOffsetPx)
    {
        if (g == null || sheetRect.Width <= 10f) return;
        float handleW = DragHandleWidthPx;
        float handleH = DragHandleHeightPx;
        RectangleF handleRf = new RectangleF(
            sheetRect.X + (sheetRect.Width - handleW) * 0.5f,
            sheetRect.Y + topOffsetPx,
            handleW,
            handleH);
        using (SolidBrush hb = new SolidBrush(Color.FromArgb(102, Theme.Muted)))
            Gfx.FillRoundF(g, handleRf, handleH * 0.5f, hb);
    }

    public static void DrawSheet(Graphics g, RectangleF sheetRect, bool drawBorder, bool drawDragHandle)
    {
        DrawSheetContainer(g, sheetRect, drawBorder);
        if (drawDragHandle) DrawDragHandle(g, sheetRect);
    }
}
