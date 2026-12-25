using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

// Direct2D GPU morphing sheet compositor for MiniPlayer <-> Full Player transitions
sealed class PlayerSheetTransitionOverlay : Surface
{
    Direct2DPresenter gpu;
    Bitmap bgSnap;
    Bitmap miniSnap;
    Bitmap playerSnap;
    int bgGen;
    int miniGen;
    int playerGen;
    RectangleF collapsedRect;
    float collapsedRadius;
    Color miniPillBg = Color.Black;
    Color playerSolidBg = Color.Black;
    bool drawModernBorder;
    float progress;

    public PlayerSheetTransitionOverlay()
    {
        Visible = false;
        BackColor = Theme.Bg;
        GpuPaintHandler = TryPaintGpu;
    }

    public float Progress { get { return progress; } }
    public bool IsActive { get { return Visible && !IsDisposed; } }

    public static float ComputeCollapsedAlpha(float p)
    {
        return Util.SmoothStep(1f - p * 2f);
    }

    public static float ComputeExpandedAlpha(float p)
    {
        return Anim.Out(Util.Clamp01((p - 0.5f) * 2f));
    }

    public static RectangleF ComputeSheetRect(RectangleF collapsed, float w, float h, float p)
    {
        float t = Util.Clamp01(p);
        float left = collapsed.Left + (0f - collapsed.Left) * t;
        float top = collapsed.Top + (0f - collapsed.Top) * t;
        float right = collapsed.Right + (w - collapsed.Right) * t;
        float bottom = collapsed.Bottom + (h - collapsed.Bottom) * t;
        return new RectangleF(left, top, Math.Max(1f, right - left), Math.Max(1f, bottom - top));
    }

    void ReleaseSnapshots()
    {
        if (bgSnap != null) { bgSnap.Dispose(); bgSnap = null; }
        if (miniSnap != null) { miniSnap.Dispose(); miniSnap = null; }
        if (playerSnap != null) { playerSnap.Dispose(); playerSnap = null; }
    }

    public void BeginTransition(Rectangle bounds, RectangleF collapsedLocalRect, float collapsedRad,
        Color pillBg, Color playerBg, bool modernBorder,
        Bitmap hostBgSnap, Bitmap miniContentSnap, Bitmap playerFullSnap, float initialProgress)
    {
        ReleaseSnapshots();
        bgSnap = hostBgSnap;
        miniSnap = miniContentSnap;
        playerSnap = playerFullSnap;
        bgGen++;
        miniGen++;
        playerGen++;
        collapsedRect = collapsedLocalRect;
        collapsedRadius = Math.Max(0f, collapsedRad);
        miniPillBg = pillBg;
        playerSolidBg = playerBg;
        drawModernBorder = modernBorder;
        progress = Math.Max(-1f, Math.Min(1f, initialProgress));
        BackColor = Theme.Bg;
        Bounds = bounds;
        Visible = true;
        BringToFront();
        Invalidate();
    }

    public void UpdateHostBackdrop(Bitmap hostBgSnap)
    {
        if (ReferenceEquals(bgSnap, hostBgSnap)) return;
        if (bgSnap != null) bgSnap.Dispose();
        bgSnap = hostBgSnap;
        bgGen++;
        if (Visible) Invalidate();
    }

    public void SetProgress(float value)
    {
        float clamped = Math.Max(-1f, Math.Min(1f, value));
        if (Math.Abs(clamped - progress) <= 0.0005f) return;
        progress = clamped;
        if (Visible) Invalidate();
    }

    public void EndTransition()
    {
        Visible = false;
        ReleaseSnapshots();
        if (gpu != null) gpu.ReleaseTextures();
    }

    bool TryPaintGpu(IntPtr hwnd, int w, int h)
    {
        if (w < 10 || h < 10 || Direct2DPresenter.IsInContentionBackoff) return false;
        if (gpu == null) gpu = new Direct2DPresenter();
        if (!gpu.BeginFrame(hwnd, w, h)) return false;

        try
        {
            RectangleF fullRect = new RectangleF(0f, 0f, w, h);
            if (bgSnap != null && gpu.SyncTexture(Direct2DPresenter.SlotBg, bgSnap, "bg", bgGen, false))
                gpu.DrawTexture(Direct2DPresenter.SlotBg, fullRect, 1f);
            else
                gpu.Clear(Theme.Bg);

            if (progress < 0f)
            {
                float dismissT = Math.Min(1f, -progress);
                RectangleF clipBand = new RectangleF(0f, 0f, w, Math.Max(1f, Math.Min(h, collapsedRect.Bottom)));
                bool clipped = gpu.PushClip(clipBand);
                try
                {
                    float travel = collapsedRect.Height + Dimensions.DpF(12f);
                    RectangleF pillR = new RectangleF(collapsedRect.X, collapsedRect.Y + dismissT * travel, collapsedRect.Width, collapsedRect.Height);
                    float alpha = Math.Max(0f, 1f - dismissT * 0.25f);
                    int shA = Math.Max(0, Math.Min(255, (int)Math.Round((Theme.LightMode ? 24f : 58f) * alpha)));
                    if (shA > 0)
                    {
                        RectangleF shR = new RectangleF(pillR.X, pillR.Y + 1.5f, pillR.Width, pillR.Height);
                        if (collapsedRadius >= 0.5f) gpu.FillRoundedSolid(shR, collapsedRadius, Color.FromArgb(shA, 0, 0, 0));
                        else gpu.FillSolidRect(shR, Color.FromArgb(shA, 0, 0, 0));
                    }
                    Color pFill = Color.FromArgb(Math.Max(0, Math.Min(255, (int)Math.Round(255f * alpha))), miniPillBg);
                    if (collapsedRadius >= 0.5f) gpu.FillRoundedSolid(pillR, collapsedRadius, pFill);
                    else gpu.FillSolidRect(pillR, pFill);
                    if (miniSnap != null && gpu.SyncTexture(Direct2DPresenter.SlotChrome, miniSnap, "mini", miniGen, true))
                        gpu.DrawRoundedTextureCropped(Direct2DPresenter.SlotChrome, pillR, collapsedRadius, pillR, alpha);
                }
                finally
                {
                    if (clipped) gpu.PopClip();
                }
                return gpu.EndFrame();
            }

            float p = Util.Clamp01(progress);
            int dimA = Math.Max(0, Math.Min(255, (int)Math.Round(135f * p)));
            if (dimA > 0)
                gpu.FillSolidRect(fullRect, Color.FromArgb(dimA, 0, 0, 0));

            RectangleF sheetRect = ComputeSheetRect(collapsedRect, w, h, p);
            float sheetRad = collapsedRadius * (1f - p);

            if (p < 0.98f)
            {
                int shA = Math.Max(0, Math.Min(255, (int)Math.Round((Theme.LightMode ? 24f : 58f) * (1f - p))));
                if (shA > 0)
                {
                    RectangleF shRect = new RectangleF(sheetRect.X, sheetRect.Y + 1.5f, sheetRect.Width, sheetRect.Height);
                    if (sheetRad >= 0.5f) gpu.FillRoundedSolid(shRect, sheetRad, Color.FromArgb(shA, 0, 0, 0));
                    else gpu.FillSolidRect(shRect, Color.FromArgb(shA, 0, 0, 0));
                }
            }

            Color sheetColor = Util.Lerp(miniPillBg, playerSolidBg, p);
            if (sheetRad >= 0.5f) gpu.FillRoundedSolid(sheetRect, sheetRad, sheetColor);
            else gpu.FillSolidRect(sheetRect, sheetColor);

            float ca = ComputeCollapsedAlpha(p);
            if (ca > 0.005f && miniSnap != null && gpu.SyncTexture(Direct2DPresenter.SlotChrome, miniSnap, "mini", miniGen, true))
            {
                RectangleF miniDst = new RectangleF(sheetRect.X + (sheetRect.Width - collapsedRect.Width) * 0.5f, sheetRect.Y, collapsedRect.Width, collapsedRect.Height);
                RectangleF miniClip = RectangleF.Intersect(sheetRect, miniDst);
                if (miniClip.Width > 1f && miniClip.Height > 1f)
                {
                    bool clipped = gpu.PushClip(miniClip);
                    try { gpu.DrawRoundedTextureCropped(Direct2DPresenter.SlotChrome, sheetRect, sheetRad, miniDst, ca); }
                    finally { if (clipped) gpu.PopClip(); }
                }
            }

            float ea = ComputeExpandedAlpha(p);
            if (ea > 0.005f && playerSnap != null && gpu.SyncTexture(Direct2DPresenter.SlotArt, playerSnap, "player", playerGen, true))
            {
                RectangleF playerDst = new RectangleF(0f, sheetRect.Y, w, h);
                gpu.DrawRoundedTextureCropped(Direct2DPresenter.SlotArt, sheetRect, sheetRad, playerDst, ea);
            }

            return gpu.EndFrame();
        }
        catch
        {
            gpu.EndFrame();
            return false;
        }
    }

    static void DrawBitmapWithOpacity(Graphics g, Bitmap bmp, RectangleF dst, float opacity)
    {
        if (bmp == null || opacity <= 0.005f || dst.Width <= 0.5f || dst.Height <= 0.5f) return;
        if (opacity >= 0.995f)
        {
            g.DrawImage(bmp, dst);
            return;
        }
        ColorMatrix cm = new ColorMatrix();
        cm.Matrix33 = Util.Clamp01(opacity);
        using (ImageAttributes ia = new ImageAttributes())
        {
            ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
            Rectangle idst = Rectangle.Round(dst);
            if (idst.Width > 0 && idst.Height > 0)
                g.DrawImage(bmp, idst, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        int w = Width;
        int h = Height;
        if (w < 4 || h < 4) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.Bilinear;

        if (bgSnap != null)
            g.DrawImage(bgSnap, new Rectangle(0, 0, w, h));
        else
            g.Clear(Theme.Bg);

        if (progress < 0f)
        {
            float dismissT = Math.Min(1f, -progress);
            RectangleF clipBand = new RectangleF(0f, 0f, w, Math.Max(1f, Math.Min(h, collapsedRect.Bottom)));
            GraphicsState st = g.Save();
            try
            {
                g.SetClip(clipBand, CombineMode.Intersect);
                float travel = collapsedRect.Height + Dimensions.DpF(12f);
                RectangleF pillR = new RectangleF(collapsedRect.X, collapsedRect.Y + dismissT * travel, collapsedRect.Width, collapsedRect.Height);
                float alpha = Math.Max(0f, 1f - dismissT * 0.25f);
                int shA = Math.Max(0, Math.Min(255, (int)Math.Round((Theme.LightMode ? 24f : 58f) * alpha)));
                if (shA > 0)
                {
                    using (SolidBrush shb = new SolidBrush(Color.FromArgb(shA, 0, 0, 0)))
                        Gfx.FillRoundF(g, new RectangleF(pillR.X, pillR.Y + 1.5f, pillR.Width, pillR.Height), collapsedRadius, shb);
                }
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, (int)Math.Round(255f * alpha))), miniPillBg)))
                    Gfx.FillRoundF(g, pillR, collapsedRadius, pb);
                if (miniSnap != null)
                    DrawBitmapWithOpacity(g, miniSnap, pillR, alpha);
            }
            finally
            {
                g.Restore(st);
            }
            return;
        }

        float p = Util.Clamp01(progress);
        int dimA = Math.Max(0, Math.Min(255, (int)Math.Round(135f * p)));
        if (dimA > 0)
        {
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(dimA, 0, 0, 0)))
                g.FillRectangle(dim, 0, 0, w, h);
        }

        RectangleF sheetRect = ComputeSheetRect(collapsedRect, w, h, p);
        float sheetRad = collapsedRadius * (1f - p);

        if (p < 0.98f)
        {
            int shA = Math.Max(0, Math.Min(255, (int)Math.Round((Theme.LightMode ? 24f : 58f) * (1f - p))));
            if (shA > 0)
            {
                using (SolidBrush shb = new SolidBrush(Color.FromArgb(shA, 0, 0, 0)))
                {
                    RectangleF shRect = new RectangleF(sheetRect.X, sheetRect.Y + 1.5f, sheetRect.Width, sheetRect.Height);
                    if (sheetRad >= 0.5f) Gfx.FillRoundF(g, shRect, sheetRad, shb);
                    else g.FillRectangle(shb, shRect);
                }
            }
        }

        Color sheetColor = Util.Lerp(miniPillBg, playerSolidBg, p);
        GraphicsState sheetSt = g.Save();
        try
        {
            if (sheetRad >= 0.5f)
            {
                using (GraphicsPath path = Gfx.RoundF(sheetRect, sheetRad))
                {
                    using (SolidBrush sb = new SolidBrush(sheetColor))
                        g.FillPath(sb, path);
                    g.SetClip(path, CombineMode.Intersect);
                }
            }
            else
            {
                using (SolidBrush sb = new SolidBrush(sheetColor))
                    g.FillRectangle(sb, sheetRect);
                g.SetClip(sheetRect, CombineMode.Intersect);
            }

            float ca = ComputeCollapsedAlpha(p);
            if (ca > 0.005f && miniSnap != null)
            {
                RectangleF miniDst = new RectangleF(sheetRect.X + (sheetRect.Width - collapsedRect.Width) * 0.5f, sheetRect.Y, collapsedRect.Width, collapsedRect.Height);
                DrawBitmapWithOpacity(g, miniSnap, miniDst, ca);
            }

            float ea = ComputeExpandedAlpha(p);
            if (ea > 0.005f && playerSnap != null)
            {
                RectangleF playerDst = new RectangleF(0f, sheetRect.Y, w, h);
                DrawBitmapWithOpacity(g, playerSnap, playerDst, ea);
            }
        }
        finally
        {
            g.Restore(sheetSt);
        }

        if (drawModernBorder && p < 0.99f && sheetRad >= 0.5f)
        {
            int bA = Math.Max(0, Math.Min(255, (int)Math.Round(64f * (1f - p))));
            if (bA > 0)
            {
                using (GraphicsPath borderPath = Gfx.RoundF(sheetRect, sheetRad))
                using (Pen borderPen = new Pen(Color.FromArgb(bA, Theme.OutlineVariant), 1f))
                    g.DrawPath(borderPen, borderPath);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseSnapshots();
            if (gpu != null) { gpu.Dispose(); gpu = null; }
        }
        base.Dispose(disposing);
    }
}
