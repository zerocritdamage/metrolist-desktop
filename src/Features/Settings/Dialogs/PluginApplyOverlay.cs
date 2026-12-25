using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

// Full-screen, icon-only M3 loading overlay with native-refresh Direct2D GPU compositing.
sealed class PluginApplyOverlay : SheetOverlayBase
{
    const float FadeInMs = 130f;
    const float FadeOutMs = 160f;

    Func<float, bool> animSub;
    bool busy;
    int fadeMode; // 0 steady, 1 opening, 2 closing
    float fadeElapsedMs;
    double iconSec;
    Control closeHost;
    Action closeCallback;
    Bitmap iconScratch;
    int iconGen;

    public bool IsBusy { get { return busy; } }

    public override bool HandleEscape()
    {
        if (busy) return true;
        return base.HandleEscape();
    }

    public void ShowApplying(Control host)
    {
        busy = true;
        closing = false;
        closeHost = null;
        closeCallback = null;
        fadeMode = 1;
        fadeElapsedMs = 0f;
        // Start just past the initial 12% dead-hold of the morph cycle so motion is immediate.
        iconSec = 0.10;
        CaptureHostBackdrop(host);
        sheetAnim = 0f;
        Visible = true;
        BringToFront();
        Update();
        if (animSub == null) animSub = OnAnimTick;
        Anim.Subscribe(animSub, Anim.RateTier.High);
    }

    public void EnsureOpaqueBeforeMutate()
    {
        if (IsDisposed || !Visible) return;
        fadeMode = 0;
        sheetAnim = 1f;
        Invalidate();
        Update();
    }

    public void FinishAndClose(Control host, Action onClosed)
    {
        busy = false;
        closing = true;
        closeHost = host;
        closeCallback = onClosed;
        // Skip PrintWindow (skip.Visible == true) so the hydrated host composites offscreen without a flash.
        CaptureHostBackdrop(host);
        fadeMode = 2;
        fadeElapsedMs = 0f;
        sheetAnim = 1f;
        if (animSub == null) animSub = OnAnimTick;
        Anim.Subscribe(animSub, Anim.RateTier.High);
    }

    void StopSpinner()
    {
        if (animSub != null) Anim.Unsubscribe(animSub);
    }

    void DisposeIconScratch()
    {
        if (iconScratch != null)
        {
            Bitmap old = iconScratch;
            iconScratch = null;
            try { old.Dispose(); } catch { }
        }
    }

    Rectangle GetIconDirtyRect()
    {
        int r = Dimensions.Dp(34);
        return new Rectangle(Width / 2 - r, Height / 2 - r, r * 2, r * 2);
    }

    bool OnAnimTick(float dt)
    {
        if (!Visible || IsDisposed) return false;
        // Clamp dt so a heavy UI-thread frame never makes the icon visibly jump forward.
        double stepSec = Math.Max(0.0, Math.Min(0.033, (double)dt));
        float stepMs = (float)(stepSec * 1000.0);
        iconSec += stepSec;

        if (fadeMode == 1)
        {
            fadeElapsedMs += stepMs;
            float p = Math.Max(0f, Math.Min(1f, fadeElapsedMs / FadeInMs));
            sheetAnim = Anim.OutQuart(p);
            if (p >= 1f)
            {
                sheetAnim = 1f;
                fadeMode = 0;
            }
            Invalidate();
        }
        else if (fadeMode == 2)
        {
            fadeElapsedMs += stepMs;
            float p = Math.Max(0f, Math.Min(1f, fadeElapsedMs / FadeOutMs));
            sheetAnim = 1f - Anim.OutQuart(p);
            if (p >= 1f)
            {
                sheetAnim = 0f;
                fadeMode = 0;
                closing = false;
                Control h = closeHost;
                Action cb = closeCallback;
                closeHost = null;
                closeCallback = null;
                StopSpinner();
                Visible = false;
                if (h != null && !h.IsDisposed) h.Update();
                DisposeSnap();
                if (cb != null) cb();
                return false;
            }
            Invalidate();
        }
        else
        {
            Invalidate(GetIconDirtyRect());
        }
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x000F &&
            Direct2DEngine.IsActive && !Direct2DPresenter.IsInContentionBackoff &&
            !IsDisposed && IsHandleCreated && Visible && Width >= 10 && Height >= 10 && !DesignMode)
        {
            float t = Math.Max(0f, Math.Min(1f, sheetAnim));
            int bgAlpha = Math.Max(0, Math.Min(255, (int)Math.Round(255f * t)));

            Bitmap centerBmp = null;
            Rectangle iconBounds = Rectangle.Empty;
            if (t > 0.01f)
            {
                int iconBox = Math.Max(16, Dimensions.Dp(64));
                if (iconScratch == null || iconScratch.Width != iconBox || iconScratch.Height != iconBox)
                {
                    DisposeIconScratch();
                    iconScratch = new Bitmap(iconBox, iconBox, PixelFormat.Format32bppPArgb);
                }
                using (Graphics ig = Graphics.FromImage(iconScratch))
                {
                    ig.Clear(Color.Transparent);
                    ig.SmoothingMode = SmoothingMode.AntiAlias;
                    M3ProgressIndicators.DrawLoadingIndicator(ig, iconBox * 0.5f, iconBox * 0.5f, Dimensions.DpF(24f), iconSec, Theme.Accent);
                }
                iconGen++;
                int drawSz = Math.Max(2, (int)Math.Round(iconBox * (0.86f + 0.14f * t)));
                iconBounds = new Rectangle((Width - drawSz) / 2, (Height - drawSz) / 2, drawSz, drawSz);
                centerBmp = iconScratch;
            }

            if (TryPaintFullscreenCoverGpu(Theme.Bg, bgAlpha, centerBmp, iconBounds, "picon", iconGen, t))
            {
                ValidatePaintRect();
                m.Result = IntPtr.Zero;
                return;
            }
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        // Swallow clicks while applying to prevent spam-toggling behind the overlay.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        if (t >= 0.999f)
        {
            g.Clear(Theme.Bg);
        }
        else
        {
            CompositingMode prevComp = g.CompositingMode;
            g.CompositingMode = CompositingMode.SourceCopy;
            if (bgSnap != null)
            {
                try
                {
                    if (bgSnap.Width == Width && bgSnap.Height == Height) g.DrawImageUnscaled(bgSnap, 0, 0);
                    else g.DrawImage(bgSnap, 0, 0, Width, Height);
                }
                catch { g.Clear(Theme.Bg); }
            }
            else
            {
                g.Clear(Theme.Bg);
            }
            g.CompositingMode = prevComp;

            int bgAlpha = Math.Max(0, Math.Min(255, (int)Math.Round(255f * t)));
            if (bgAlpha > 0)
            {
                using (SolidBrush ov = new SolidBrush(Color.FromArgb(bgAlpha, Theme.Bg)))
                    g.FillRectangle(ov, ClientRectangle);
            }
        }

        int iconAlpha = Math.Max(0, Math.Min(255, (int)Math.Round(255f * t)));
        if (iconAlpha > 2)
        {
            float cx = Width * 0.5f;
            float cy = Height * 0.5f;
            float rad = Dimensions.DpF(24f) * (0.86f + 0.14f * t);
            M3ProgressIndicators.DrawLoadingIndicator(g, cx, cy, rad, iconSec, Color.FromArgb(iconAlpha, Theme.Accent));
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) DisposeIconScratch();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopSpinner();
            closeHost = null;
            closeCallback = null;
            DisposeIconScratch();
        }
        base.Dispose(disposing);
    }
}
