using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// ===============================================================
//  Shared base class for modal & bottom-sheet overlays
// ===============================================================
abstract class SheetOverlayBase : Control, IOverlayComponent
{
    const uint PW_RENDERFULLCONTENT = 0x00000002u;

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

    protected Bitmap bgSnap;
    protected float sheetAnim = 0f;
    protected bool closing = false;
    protected readonly SheetDragDismiss sheetDrag = new SheetDragDismiss();
    string sheetDragAnim = "";
    Action sheetDragSnapBack;
    Direct2DPresenter sheetGpu;
    int bgSnapGen = 0;
    AppWindow morphHost;

    void ReleaseMorphHost()
    {
        AppWindow app = morphHost;
        morphHost = null;
        if (app != null && !app.IsDisposed) app.ReleaseSettingsMorphForSheet();
    }

    protected SheetOverlayBase()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Visible = false;
    }

    public static Bitmap CaptureBackdrop(Control host, Control skip)
    {
        if (host == null || host.ClientSize.Width <= 0 || host.ClientSize.Height <= 0) return null;
        return CaptureBackdropRegion(host, skip, new Rectangle(0, 0, host.ClientSize.Width, host.ClientSize.Height));
    }

    public static Bitmap CaptureBackdropRegion(Control host, Control skip, Rectangle region)
    {
        if (host == null || region.Width <= 0 || region.Height <= 0) return null;
        Form hostForm = host as Form;
        if (!AppWindow.IsCaptureBlocked && hostForm != null && hostForm.IsHandleCreated && hostForm.Visible &&
            hostForm.WindowState != FormWindowState.Minimized && (skip == null || !skip.Visible))
        {
            Rectangle wb = hostForm.Bounds;
            if (wb.Width > 0 && wb.Height > 0)
            {
                try
                {
                    using (Bitmap winBmp = new Bitmap(wb.Width, wb.Height, PixelFormat.Format32bppPArgb))
                    {
                        bool captured = false;
                        using (Graphics wg = Graphics.FromImage(winBmp))
                        {
                            IntPtr hdc = wg.GetHdc();
                            try { captured = PrintWindow(hostForm.Handle, hdc, PW_RENDERFULLCONTENT); }
                            finally { wg.ReleaseHdc(hdc); }
                        }
                        if (captured)
                        {
                            Point clientOrigin = hostForm.PointToScreen(Point.Empty);
                            int offX = clientOrigin.X - wb.X;
                            int offY = clientOrigin.Y - wb.Y;
                            Rectangle srcRect = new Rectangle(offX + region.X, offY + region.Y, region.Width, region.Height);
                            Bitmap bmpFast = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppPArgb);
                            using (Graphics bg = Graphics.FromImage(bmpFast))
                                bg.DrawImage(winBmp, new Rectangle(0, 0, region.Width, region.Height), srcRect, GraphicsUnit.Pixel);
                            return bmpFast;
                        }
                    }
                }
                catch { }
            }
        }
        try
        {
            Bitmap bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                AppWindow mf = host as AppWindow;
                if (mf != null)
                {
                    if (region.X != 0 || region.Y != 0) g.TranslateTransform(-region.X, -region.Y);
                    mf.PaintHostBackground(g);
                    if (region.X != 0 || region.Y != 0) g.ResetTransform();
                }
                else
                {
                    g.Clear(Theme.Bg);
                }

                for (int i = host.Controls.Count - 1; i >= 0; i--)
                {
                    Control c = host.Controls[i];
                    if (c == skip || !c.Visible || c.Width <= 0 || c.Height <= 0) continue;
                    if (!c.Bounds.IntersectsWith(region)) continue;
                    try
                    {
                        using (Bitmap cb = new Bitmap(c.Width, c.Height))
                        {
                            c.DrawToBitmap(cb, new Rectangle(0, 0, c.Width, c.Height));
                            g.DrawImageUnscaled(cb, c.Left - region.X, c.Top - region.Y);
                        }
                    }
                    catch { }
                }
            }
            return bmp;
        }
        catch { return null; }
    }

    protected void CaptureHostBackdrop(Control host)
    {
        AppWindow app = host as AppWindow;
        if (app != null)
        {
            morphHost = app;
            app.HoldSettingsMorphForSheet();
        }
        DisposeSnap();
        if (host != null && host.ClientSize.Width > 0 && host.ClientSize.Height > 0)
        {
            SetBounds(0, 0, host.ClientSize.Width, host.ClientSize.Height);
            bgSnap = CaptureBackdrop(host, this);
            bgSnapGen++;
        }
    }

    protected void DisposeSnap()
    {
        if (bgSnap != null) { bgSnap.Dispose(); bgSnap = null; }
        bgSnapGen++;
    }

    Bitmap gpuSheetBmp;
    string gpuSheetSig = "";
    int gpuSheetGen = 0;

    protected virtual bool SupportsGpuSheet { get { return false; } }

    protected virtual bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        dimAlpha = 0;
        settledBounds = Rectangle.Empty;
        drawBounds = Rectangle.Empty;
        sheetOpacity = 1f;
        contentSig = "";
        return false;
    }

    protected virtual void PaintGpuSheetContent(Graphics g, Rectangle settledBounds) { }

    bool HasVisibleChildControl()
    {
        if (Controls == null || Controls.Count == 0) return false;
        for (int i = 0; i < Controls.Count; i++)
        {
            Control c = Controls[i];
            if (c != null && c.Visible) return true;
        }
        return false;
    }

    bool TryRenderAndPresentGpuSheet()
    {
        if (!SupportsGpuSheet || HasVisibleChildControl() ||
            !Direct2DEngine.IsActive || Direct2DPresenter.IsInContentionBackoff ||
            IsDisposed || !IsHandleCreated || !Visible || Width < 10 || Height < 10 || DesignMode)
            return false;
        int dimAlpha;
        Rectangle settledBounds;
        Rectangle drawBounds;
        float sheetOpacity;
        string contentSig;
        if (!TryDescribeGpuSheet(out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity, out contentSig) ||
            settledBounds.Width < 2 || settledBounds.Height < 2 || drawBounds.Width < 2 || drawBounds.Height < 2)
            return false;
        if (gpuSheetBmp == null || gpuSheetBmp.Width != settledBounds.Width || gpuSheetBmp.Height != settledBounds.Height ||
            !string.Equals(gpuSheetSig, contentSig ?? "", StringComparison.Ordinal))
        {
            if (gpuSheetBmp == null || gpuSheetBmp.Width != settledBounds.Width || gpuSheetBmp.Height != settledBounds.Height)
            {
                if (gpuSheetBmp != null) { gpuSheetBmp.Dispose(); gpuSheetBmp = null; }
                gpuSheetBmp = new Bitmap(settledBounds.Width, settledBounds.Height, PixelFormat.Format32bppPArgb);
            }
            using (Graphics sg = Graphics.FromImage(gpuSheetBmp))
            {
                sg.Clear(Color.Transparent);
                sg.SmoothingMode = SmoothingMode.AntiAlias;
                sg.PixelOffsetMode = PixelOffsetMode.Half;
                sg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                sg.TranslateTransform(-settledBounds.X, -settledBounds.Y);
                PaintGpuSheetContent(sg, settledBounds);
            }
            gpuSheetSig = contentSig ?? "";
            gpuSheetGen++;
        }
        if (TryPaintSheetGpu(dimAlpha, gpuSheetBmp, drawBounds, gpuSheetSig, gpuSheetGen, sheetOpacity))
        {
            ValidatePaintRect();
            return true;
        }
        return false;
    }

    protected virtual void WarmupSheetBeforeOpen()
    {
        TryRenderAndPresentGpuSheet();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x000F && TryRenderAndPresentGpuSheet())
        {
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }

    protected bool TryPaintSheetGpu(int dimAlpha, Bitmap sheetBmp, Rectangle sheetBounds, string sheetKey, int sheetGen)
    {
        return TryPaintSheetGpu(dimAlpha, sheetBmp, sheetBounds, sheetKey, sheetGen, 1f);
    }

    protected bool TryPaintSheetGpu(int dimAlpha, Bitmap sheetBmp, Rectangle sheetBounds, string sheetKey, int sheetGen, float sheetOpacity)
    {
        if (!Direct2DEngine.IsActive || Direct2DPresenter.IsInContentionBackoff ||
            IsDisposed || !IsHandleCreated || !Visible || Width < 10 || Height < 10 || DesignMode)
            return false;
        if (sheetGpu == null) sheetGpu = new Direct2DPresenter();
        if (!sheetGpu.BeginFrame(Handle, Width, Height)) return false;

        try
        {
            RectangleF fullRect = new RectangleF(0f, 0f, Width, Height);
            if (bgSnap != null && sheetGpu.SyncTexture(Direct2DPresenter.SlotBg, bgSnap, Width + "x" + Height, bgSnapGen, false))
                sheetGpu.DrawTexture(Direct2DPresenter.SlotBg, fullRect, 1f);
            else
                sheetGpu.Clear(Theme.Bg);

            if (dimAlpha > 0)
            {
                int a = Math.Max(0, Math.Min(255, dimAlpha));
                sheetGpu.FillSolidRect(fullRect, Color.FromArgb(a, 0, 0, 0));
            }

            if (sheetBmp != null && sheetBounds.Width > 0 && sheetBounds.Height > 0 && sheetOpacity > 0.005f &&
                sheetGpu.SyncTexture(Direct2DPresenter.SlotChrome, sheetBmp, sheetKey ?? "", sheetGen, false))
            {
                sheetGpu.DrawTexture(Direct2DPresenter.SlotChrome, sheetBounds, Math.Max(0f, Math.Min(1f, sheetOpacity)));
            }

            return sheetGpu.EndFrame();
        }
        catch
        {
            sheetGpu.EndFrame();
            return false;
        }
    }

    protected bool TryPaintFullscreenCoverGpu(Color coverColor, int coverAlpha, Bitmap centerBmp, Rectangle centerBounds, string centerKey, int centerGen, float centerOpacity)
    {
        if (!Direct2DEngine.IsActive || Direct2DPresenter.IsInContentionBackoff ||
            IsDisposed || !IsHandleCreated || !Visible || Width < 10 || Height < 10 || DesignMode)
            return false;
        if (sheetGpu == null) sheetGpu = new Direct2DPresenter();
        if (!sheetGpu.BeginFrame(Handle, Width, Height)) return false;

        try
        {
            int a = Math.Max(0, Math.Min(255, coverAlpha));
            if (a >= 255)
            {
                sheetGpu.Clear(coverColor);
            }
            else
            {
                RectangleF fullRect = new RectangleF(0f, 0f, Width, Height);
                if (bgSnap != null && sheetGpu.SyncTexture(Direct2DPresenter.SlotBg, bgSnap, Width + "x" + Height, bgSnapGen, false))
                    sheetGpu.DrawTexture(Direct2DPresenter.SlotBg, fullRect, 1f);
                else
                    sheetGpu.Clear(coverColor);

                if (a > 0)
                    sheetGpu.FillSolidRect(fullRect, Color.FromArgb(a, coverColor));
            }

            if (centerBmp != null && centerBounds.Width > 0 && centerBounds.Height > 0 && centerOpacity > 0.005f &&
                sheetGpu.SyncTexture(Direct2DPresenter.SlotChrome, centerBmp, centerKey ?? "", centerGen, false))
            {
                sheetGpu.DrawTexture(Direct2DPresenter.SlotChrome, centerBounds, Math.Max(0f, Math.Min(1f, centerOpacity)));
            }

            return sheetGpu.EndFrame();
        }
        catch
        {
            sheetGpu.EndFrame();
            return false;
        }
    }

    protected bool DescribeSlideModalGpu(Rectangle cardRect, int shadowPadDp, int slideDp, float maxDim,
        out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity)
    {
        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        int pad = shadowPadDp > 0 ? Dimensions.Dp(shadowPadDp) : 0;
        settledBounds = pad > 0 ? Rectangle.Inflate(cardRect, pad, pad) : cardRect;
        int yOff = (int)Math.Round((1f - t) * Dimensions.DpF(slideDp));
        drawBounds = new Rectangle(settledBounds.X, settledBounds.Y + yOff, settledBounds.Width, settledBounds.Height);
        dimAlpha = (int)Math.Round(maxDim * t);
        sheetOpacity = t;
        return settledBounds.Width > 1 && settledBounds.Height > 1;
    }

    protected bool DescribeScaleModalGpu(Rectangle cardRect, int shadowPadDp, float minScale, float snapDim, float fallbackDim,
        out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity)
    {
        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        int pad = shadowPadDp > 0 ? Dimensions.Dp(shadowPadDp) : 0;
        settledBounds = pad > 0 ? Rectangle.Inflate(cardRect, pad, pad) : cardRect;
        float sc = minScale + (1f - minScale) * t;
        int dw = Math.Max(2, (int)Math.Round(settledBounds.Width * sc));
        int dh = Math.Max(2, (int)Math.Round(settledBounds.Height * sc));
        drawBounds = new Rectangle(
            settledBounds.X + (settledBounds.Width - dw) / 2,
            settledBounds.Y + (settledBounds.Height - dh) / 2,
            dw, dh);
        dimAlpha = (int)Math.Round((bgSnap != null ? snapDim : fallbackDim) * t);
        sheetOpacity = t;
        return settledBounds.Width > 1 && settledBounds.Height > 1;
    }

    protected void PaintScaleModalFallback(Graphics g, Rectangle cardRect, float minScale, float snapDim, float fallbackDim, Action<Graphics> paintCard)
    {
        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round((bgSnap != null ? snapDim : fallbackDim) * t));
        if (t <= 0.01f) return;
        float sc = minScale + (1f - minScale) * t;
        float cx = cardRect.X + cardRect.Width * 0.5f;
        float cy = cardRect.Y + cardRect.Height * 0.5f;
        GraphicsState st = g.Save();
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(sc, sc);
        g.TranslateTransform(-cx, -cy);
        paintCard(g);
        g.Restore(st);
    }

    protected void ValidatePaintRect()
    {
        if (IsHandleCreated) Direct2DPresenter.ValidateWindow(Handle);
    }

    protected void PaintBackdrop(Graphics g, int dimAlpha)
    {
        if (bgSnap != null)
        {
            if (bgSnap.Width == Width && bgSnap.Height == Height) g.DrawImageUnscaled(bgSnap, 0, 0);
            else g.DrawImage(bgSnap, 0, 0, Width, Height);
        }
        else
        {
            g.Clear(Theme.Bg);
        }
        if (dimAlpha > 0)
            using (SolidBrush dimB = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, dimAlpha)), 0, 0, 0)))
                g.FillRectangle(dimB, ClientRectangle);
    }

    protected void PaintBackdropExposed(Graphics g, int dimAlpha, Rectangle sheetBounds, int topCornerRad)
    {
        int opaqueTop = Math.Max(0, Math.Min(Height, sheetBounds.Y + Math.Max(0, topCornerRad) + 1));
        if (opaqueTop >= Height)
        {
            PaintBackdrop(g, dimAlpha);
            return;
        }
        bool fullWidth = sheetBounds.X <= 0 && sheetBounds.Right >= Width;
        if (fullWidth && opaqueTop <= 0) return;

        GraphicsState clipState = g.Save();
        if (fullWidth)
        {
            Rectangle topStrip = new Rectangle(0, 0, Width, opaqueTop);
            g.SetClip(topStrip, CombineMode.Intersect);
            g.CompositingMode = CompositingMode.SourceCopy;
            if (bgSnap != null)
            {
                if (bgSnap.Width == Width && bgSnap.Height == Height) g.DrawImageUnscaled(bgSnap, 0, 0);
                else g.DrawImage(bgSnap, 0, 0, Width, Height);
            }
            else
            {
                g.Clear(Theme.Bg);
            }
            g.CompositingMode = CompositingMode.SourceOver;
            if (dimAlpha > 0)
                using (SolidBrush dimB = new SolidBrush(Color.FromArgb(Math.Max(0, Math.Min(255, dimAlpha)), 0, 0, 0)))
                    g.FillRectangle(dimB, topStrip);
        }
        else
        {
            using (Region exposed = new Region(ClientRectangle))
            {
                exposed.Exclude(new Rectangle(sheetBounds.X, opaqueTop, sheetBounds.Width, Math.Max(0, Height - opaqueTop)));
                g.SetClip(exposed, CombineMode.Intersect);
                PaintBackdrop(g, dimAlpha);
            }
        }
        g.Restore(clipState);
    }

    protected void BeginSheetDrag(string animName, int pointerY, int sheetH, Action onSnappedBack)
    {
        sheetDragAnim = animName ?? "sheet";
        sheetDragSnapBack = onSnappedBack;
        sheetDrag.Start(this, sheetDragAnim, pointerY, sheetAnim, sheetH, true);
    }

    protected void BeginPendingSheetDrag(string animName, int pointerY, int sheetH, Action onSnappedBack)
    {
        sheetDragAnim = animName ?? "sheet";
        sheetDragSnapBack = onSnappedBack;
        sheetDrag.Start(this, sheetDragAnim, pointerY, sheetAnim, sheetH, false);
    }

    protected void BeginSheetBodyGesture(TouchScroller scroller, string scrollAnim, Point pt, int scroll, int maxScroll, string dragAnim, int sheetH, Action onSnapBack)
    {
        if (maxScroll > 0) scroller.Begin(this, scrollAnim, pt, scroll, maxScroll);
        else BeginPendingSheetDrag(dragAnim, pt.Y, sheetH, onSnapBack);
    }

    protected bool MoveSheetScroll(TouchScroller scroller, string scrollAnim, MouseEventArgs e,
        ref int scroll, ref int scrollTarget, int maxScroll, string dragAnim, int sheetH,
        Action onDragStart, Action onScrolled, Action onSnapBack)
    {
        return scroller.Move(this, scrollAnim, e, ref scroll, ref scrollTarget, maxScroll, onDragStart, onScrolled,
            delegate(int raw, int dy)
            {
                if (raw < 0 && dy > 0 && scroller.StartScroll <= 0.5f)
                {
                    BeginSheetDrag(dragAnim, e.Y, sheetH, onSnapBack);
                    return true;
                }
                return false;
            });
    }

    protected bool MoveSheetDrag(MouseEventArgs e, Action onDragStart, Action onMoved)
    {
        return sheetDrag.Move(this, sheetDragAnim, e, ref sheetAnim, onDragStart, onMoved);
    }

    protected bool EndSheetDrag()
    {
        return sheetDrag.End(this, sheetDragAnim, ref sheetAnim, delegate(float v) { sheetAnim = v; }, CloseOverlay, sheetDragSnapBack);
    }

    internal static void RunSheetTween(Control owner, string animName, float from, float to, int ms,
        Func<float, float> ease, Action<float> onStep, Action onDone)
    {
        string key = owner != null ? Anim.K(owner, animName ?? "sheet") : "";
        Anim.Cancel(key);
        Anim.Run(key, from, to, ms, ease,
            delegate(float v)
            {
                if (owner != null && !owner.IsDisposed)
                {
                    if (onStep != null) onStep(v);
                    owner.Invalidate();
                }
            },
            delegate
            {
                if (owner != null && !owner.IsDisposed)
                {
                    if (onStep != null) onStep(to);
                    owner.Invalidate();
                }
                if (onDone != null) onDone();
            });
    }

    protected void AnimateSheetOpen(string animName, float from, int ms, Action onDone)
    {
        sheetDrag.Cancel(this);
        closing = false;
        sheetAnim = from;
        Visible = true;
        BringToFront();
        Focus();
        WarmupSheetBeforeOpen();
        RunSheetTween(this, animName, from, 1f, ms, Anim.OutQuart, delegate(float v) { sheetAnim = v; }, onDone);
    }

    protected void AnimateSheetClose(string animName, int ms, bool trimWorkingSet, Action onClosed)
    {
        AnimateSheetClose(animName, ms, false, trimWorkingSet, onClosed);
    }

    protected void AnimateSheetClose(string animName, int ms, bool immediate, bool trimWorkingSet, Action onClosed)
    {
        sheetDrag.Cancel(this);
        string key = Anim.K(this, animName);
        if (!Visible)
        {
            if (onClosed != null) onClosed();
            return;
        }
        if (immediate)
        {
            Anim.Cancel(key);
            closing = false;
            Visible = false;
            DisposeSnap();
            ReleaseMorphHost();
            if (trimWorkingSet) AppWindow.TrimWorkingSet();
            if (onClosed != null) onClosed();
            return;
        }
        if (closing) return;
        closing = true;
        RunSheetTween(this, animName, sheetAnim, 0f, ms, Anim.InOut, delegate(float v) { sheetAnim = v; },
            delegate
            {
                closing = false;
                if (!IsDisposed) Visible = false;
                DisposeSnap();
                ReleaseMorphHost();
                if (trimWorkingSet) AppWindow.TrimWorkingSet();
                if (onClosed != null) onClosed();
            });
    }

    public virtual bool IsOpen { get { return !IsDisposed && Visible && !closing; } }

    public virtual bool HandleEscape()
    {
        if (!IsOpen) return false;
        CloseOverlay();
        return true;
    }

    public virtual void Dismiss()
    {
        if (IsOpen) CloseOverlay();
    }

    public virtual void OnThemeChanged()
    {
        if (Visible) Invalidate();
    }

    public virtual void OnScaleChanged()
    {
        if (Visible) Invalidate();
    }

    public virtual void CloseOverlay() { }

    protected override bool IsInputKey(Keys keyData)
    {
        if (keyData == Keys.Escape) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            CloseOverlay();
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible)
        {
            gpuSheetSig = "";
            if (sheetGpu != null) sheetGpu.ReleaseTextures();
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (sheetDrag.Active && !Capture)
            EndSheetDrag();
        base.OnMouseCaptureChanged(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            sheetDrag.Cancel(this);
            ReleaseMorphHost();
            DisposeSnap();
            if (gpuSheetBmp != null) { gpuSheetBmp.Dispose(); gpuSheetBmp = null; }
            gpuSheetSig = "";
            if (sheetGpu != null) { sheetGpu.Dispose(); sheetGpu = null; }
        }
        base.Dispose(disposing);
    }
}

sealed class SheetDragDismiss
{
    bool active;
    bool pending;
    int startY, lastY, lastTick, lastPaintTick, sheetHeight;
    float baseAnim, velY;

    public bool Active { get { return active; } }

    public static bool IsInHandleZone(Rectangle sheetRect, Point pt)
    {
        return sheetRect.Width > 0 && sheetRect.Height > 0 &&
               pt.X >= sheetRect.X && pt.X < sheetRect.Right &&
               pt.Y >= sheetRect.Y && pt.Y < sheetRect.Y + Dimensions.Dp(28);
    }

    public void Start(Control owner, string animName, int pointerY, float currentSheetAnim, int sheetH, bool immediate)
    {
        active = immediate;
        pending = !immediate;
        startY = lastY = pointerY;
        lastTick = Environment.TickCount;
        lastPaintTick = unchecked(lastTick - 32);
        baseAnim = Math.Max(0.05f, Math.Min(1f, currentSheetAnim));
        velY = 0f;
        sheetHeight = Math.Max(120, sheetH);
        if (immediate && owner != null && !owner.IsDisposed)
        {
            if (!string.IsNullOrEmpty(animName)) Anim.Cancel(Anim.K(owner, animName));
            owner.Capture = true;
            owner.Cursor = AppCursors.Grabbing;
        }
    }

    public void Cancel(Control owner)
    {
        bool was = active || pending;
        active = false;
        pending = false;
        velY = 0f;
        if (was && owner != null && !owner.IsDisposed && owner.Capture)
            owner.Capture = false;
    }

    public bool Move(Control owner, string animName, MouseEventArgs e, ref float sheetAnim, Action onDragStart, Action onMoved)
    {
        if ((!active && !pending) || e.Button != MouseButtons.Left) return false;
        if (pending)
        {
            if (e.Y - startY < Math.Max(6, Dimensions.Dp(6))) return false;
            Start(owner, animName, e.Y, sheetAnim, sheetHeight, true);
            if (onDragStart != null) onDragStart();
        }

        int now = Environment.TickCount;
        int dtMs = unchecked(now - lastTick);
        if (dtMs >= 6 && dtMs <= 160)
        {
            velY = velY * 0.45f + ((e.Y - lastY) * (1000f / dtMs)) * 0.55f;
            lastY = e.Y;
            lastTick = now;
        }
        else if (dtMs > 160)
        {
            velY = 0f;
            lastY = e.Y;
            lastTick = now;
        }

        sheetAnim = Math.Max(0.05f, Math.Min(1f, baseAnim - (float)(e.Y - startY) / sheetHeight));
        if (owner != null && !owner.IsDisposed) owner.Cursor = AppCursors.Grabbing;
        Anim.Boost(450);

        int minStep = Math.Max(2, (int)(Anim.FrameIntervalMs * 0.85));
        if (unchecked(now - lastPaintTick) >= minStep)
        {
            lastPaintTick = now;
            if (onMoved != null) onMoved();
            else if (owner != null && !owner.IsDisposed) owner.Invalidate();
        }
        Anim.PumpIfDue();
        return true;
    }

    public bool End(Control owner, string animName, ref float sheetAnim, Action<float> setSheetAnim, Action onDismiss, Action onSnappedBack)
    {
        bool wasActive = active;
        active = false;
        pending = false;
        if (owner != null && !owner.IsDisposed && wasActive && owner.Capture)
            owner.Capture = false;
        if (!wasActive) { velY = 0f; return false; }
        if (owner != null && !owner.IsDisposed) owner.Cursor = AppCursors.Default;

        float effVel = unchecked(Environment.TickCount - lastTick) > 110 ? 0f : velY;
        velY = 0f;
        float draggedPx = (1f - sheetAnim) * sheetHeight;
        if (sheetAnim < 0.72f || draggedPx > Dimensions.DpF(120f) || (effVel > 650f && draggedPx > Dimensions.DpF(18f)))
        {
            if (onDismiss != null) onDismiss();
            return true;
        }
        if (sheetAnim >= 0.999f)
        {
            sheetAnim = 1f;
            if (setSheetAnim != null) setSheetAnim(1f);
            if (onSnappedBack != null) onSnappedBack();
            else if (owner != null && !owner.IsDisposed) owner.Invalidate();
            return true;
        }
        SheetOverlayBase.RunSheetTween(owner, animName ?? "sheet", sheetAnim, 1f, 180, Anim.OutQuart, setSheetAnim, onSnappedBack);
        return true;
    }
}
