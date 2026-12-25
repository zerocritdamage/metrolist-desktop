using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

// Warm Material 3 Expressive boot splash overlay shown while initial Home session and feed load.
sealed class StartupSplashOverlay : Control
{
    Control hostControl;
    Bitmap bgSnap;
    Bitmap cachedBgBmp;
    int cachedBgW;
    int cachedBgH;
    Color cachedBgCol;
    Color cachedGlowCol;
    bool cachedBgLight;
    Stopwatch sw;
    Func<float, bool> frameSub;
    bool active;
    bool exiting;
    bool readySignaled;
    float exitStartMs;
    float exitProgress;
    string statusText = "Loading your music...";

    const float MinShowMs = 700f;
    const float MaxShowMs = 6500f;
    const float FadeOutMs = 360f;

    public Action OnBeforeFadeOut;
    public Action OnFadeComplete;
    public bool IsActive { get { return active; } }
    public bool IsOpaque { get { return active && !exiting; } }

    public StartupSplashOverlay()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        BackColor = Theme.Bg;
        Visible = false;
        frameSub = OnAnimTick;
    }

    public void Start(Control host, string initialStatus)
    {
        hostControl = host;
        statusText = string.IsNullOrEmpty(initialStatus) ? "Loading your music..." : initialStatus;
        BackColor = Theme.Bg;
        active = true;
        exiting = false;
        readySignaled = false;
        exitStartMs = 0f;
        exitProgress = 0f;
        sw = Stopwatch.StartNew();
        DisposeSnap();
        Visible = true;
        BringToFront();
        Anim.Subscribe(frameSub);
        Invalidate();
    }

    public void BeginClock()
    {
        if (!active || exiting) return;
        sw = Stopwatch.StartNew();
        Anim.Wake();
        Invalidate();
    }

    public void SetStatus(string status)
    {
        if (string.IsNullOrEmpty(status)) return;
        statusText = status;
        if (active && !exiting && !IsDisposed) Invalidate();
    }

    public void NotifyReady()
    {
        if (!active) return;
        readySignaled = true;
        statusText = "Ready";
        Anim.Wake();
        if (!exiting && sw != null && sw.Elapsed.TotalMilliseconds >= MinShowMs)
            BeginFadeOut();
        else if (!IsDisposed)
            Invalidate();
    }

    public void DismissImmediate()
    {
        Anim.Unsubscribe(frameSub);
        active = false;
        exiting = false;
        readySignaled = false;
        exitProgress = 0f;
        if (!IsDisposed) Visible = false;
        DisposeSnap();
        DisposeCachedBg();
    }

    void BeginFadeOut()
    {
        if (!active || exiting) return;
        exiting = true;
        Action beforeCb = OnBeforeFadeOut;
        if (beforeCb != null)
        {
            try { beforeCb(); } catch { }
        }
        DisposeSnap();
        bgSnap = CaptureCoveredHost(hostControl);
        exitStartMs = sw != null ? (float)sw.Elapsed.TotalMilliseconds : 0f;
        exitProgress = 0f;
        if (!IsDisposed) Invalidate();
    }

    Bitmap CaptureCoveredHost(Control host)
    {
        if (host == null || host.IsDisposed || Width <= 0 || Height <= 0) return null;
        return SheetOverlayBase.CaptureBackdropRegion(host, this, Bounds);
    }

    void EnsureCachedBg(int w, int h)
    {
        Color bgCol = Theme.Bg;
        Color glowCol = Theme.PrimaryContainer;
        bool light = Theme.LightMode;
        if (cachedBgBmp != null && cachedBgW == w && cachedBgH == h &&
            cachedBgCol == bgCol && cachedGlowCol == glowCol && cachedBgLight == light)
        {
            return;
        }
        DisposeCachedBg();
        if (w <= 0 || h <= 0) return;

        cachedBgW = w;
        cachedBgH = h;
        cachedBgCol = bgCol;
        cachedGlowCol = glowCol;
        cachedBgLight = light;

        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (Graphics gg = Graphics.FromImage(bmp))
        {
            gg.SmoothingMode = SmoothingMode.AntiAlias;
            gg.Clear(bgCol);

            float cx = w * 0.5f;
            float cy = h * 0.44f;
            float glowRad = Math.Max(Dimensions.DpF(90f), Math.Min(w, h) * 0.44f);
            RectangleF glowRf = new RectangleF(cx - glowRad, cy - glowRad, glowRad * 2f, glowRad * 2f);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(glowRf);
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterPoint = new PointF(cx, cy);
                    pgb.CenterColor = Color.FromArgb(light ? 38 : 52, glowCol);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, glowCol) };
                    gg.FillPath(pgb, gp);
                }
            }
        }
        cachedBgBmp = bmp;
    }

    void DisposeCachedBg()
    {
        if (cachedBgBmp != null)
        {
            Bitmap old = cachedBgBmp;
            cachedBgBmp = null;
            try { old.Dispose(); } catch { }
        }
        cachedBgW = 0;
        cachedBgH = 0;
    }

    void DisposeSnap()
    {
        if (bgSnap != null)
        {
            Bitmap old = bgSnap;
            bgSnap = null;
            try { old.Dispose(); } catch { }
        }
    }

    Rectangle ComputeEmblemDirtyRect(int w, int h)
    {
        float cx = w * 0.5f;
        float cy = h * 0.44f;
        float r = Dimensions.DpF(88f) * 0.74f + Dimensions.DpF(4f);
        int x0 = Math.Max(0, (int)Math.Floor(cx - r));
        int y0 = Math.Max(0, (int)Math.Floor(cy - r));
        int x1 = Math.Min(w, (int)Math.Ceiling(cx + r));
        int y1 = Math.Min(h, (int)Math.Ceiling(cy + r));
        return Rectangle.FromLTRB(x0, y0, Math.Max(x0, x1), Math.Max(y0, y1));
    }

    Rectangle ComputeProgressBarDirtyRect(int w, int h)
    {
        float cy = h * 0.44f;
        float baseSize = Dimensions.DpF(88f);
        float barW = Math.Min(w - Dimensions.DpF(64f), Dimensions.DpF(144f));
        float barH = Dimensions.DpF(4.5f);
        float barX = (w - barW) * 0.5f;
        float barY = cy + baseSize * 0.5f + Dimensions.DpF(18f) + Dimensions.DpF(32f) + Dimensions.DpF(2f) + Dimensions.DpF(20f) + Dimensions.DpF(16f);
        int x0 = Math.Max(0, (int)Math.Floor(barX) - 4);
        int y0 = Math.Max(0, (int)Math.Floor(barY) - 4);
        int x1 = Math.Min(w, (int)Math.Ceiling(barX + barW) + 4);
        int y1 = Math.Min(h, (int)Math.Ceiling(barY + barH) + 4);
        return Rectangle.FromLTRB(x0, y0, Math.Max(x0, x1), Math.Max(y0, y1));
    }

    bool OnAnimTick(float dt)
    {
        if (!active || IsDisposed)
        {
            Anim.Unsubscribe(frameSub);
            return false;
        }
        float elapsed = sw != null ? (float)sw.Elapsed.TotalMilliseconds : MaxShowMs;
        if (!exiting)
        {
            if ((readySignaled && elapsed >= MinShowMs) || elapsed >= MaxShowMs)
                BeginFadeOut();
        }
        else
        {
            exitProgress = Math.Max(0f, Math.Min(1f, (elapsed - exitStartMs) / FadeOutMs));
            if (exitProgress >= 1f)
            {
                active = false;
                exiting = false;
                Visible = false;
                if (hostControl != null && !hostControl.IsDisposed)
                    hostControl.Update();
                DisposeSnap();
                DisposeCachedBg();
                Anim.Unsubscribe(frameSub);
                Action doneCb = OnFadeComplete;
                if (doneCb != null)
                {
                    try { doneCb(); } catch { }
                }
                return false;
            }
        }
        if (!exiting && elapsed >= 450f && Width > 0 && Height > 0)
        {
            Invalidate(ComputeEmblemDirtyRect(Width, Height));
            Invalidate(ComputeProgressBarDirtyRect(Width, Height));
        }
        else
        {
            Invalidate();
        }
        return true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (active && !exiting && sw != null && sw.Elapsed.TotalMilliseconds >= 300.0)
            BeginFadeOut();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (active && !exiting && (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Space) &&
            sw != null && sw.Elapsed.TotalMilliseconds >= 300.0)
        {
            BeginFadeOut();
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (exiting) DisposeSnap();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Anim.Unsubscribe(frameSub);
            DisposeSnap();
            DisposeCachedBg();
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        int w = Math.Max(1, Width);
        int h = Math.Max(1, Height);
        float elapsedSec = sw != null ? (float)sw.Elapsed.TotalSeconds : 0.42f;
        float enterT = Math.Max(0f, Math.Min(1f, elapsedSec / 0.42f));
        float enterEase = Anim.OutQuart(enterT);
        float fade = exiting ? (1f - Anim.OutQuart(exitProgress)) : 1f;
        int bgAlpha = Math.Max(0, Math.Min(255, (int)Math.Round(255f * fade)));

        Rectangle clipRect = e.ClipRectangle;
        bool hasClip = clipRect.Width > 0 && clipRect.Height > 0;
        RectangleF clipF = new RectangleF(clipRect.X, clipRect.Y, clipRect.Width, clipRect.Height);

        if (!exiting)
        {
            EnsureCachedBg(w, h);
            if (cachedBgBmp != null)
            {
                CompositingMode prevComp = g.CompositingMode;
                g.CompositingMode = CompositingMode.SourceCopy;
                Rectangle bgClip = hasClip ? Rectangle.Intersect(clipRect, new Rectangle(0, 0, w, h)) : new Rectangle(0, 0, w, h);
                if (bgClip.Width > 0 && bgClip.Height > 0)
                    g.DrawImage(cachedBgBmp, bgClip, bgClip, GraphicsUnit.Pixel);
                g.CompositingMode = prevComp;
            }
            else
            {
                g.Clear(Theme.Bg);
            }
        }
        else if (bgSnap != null)
        {
            CompositingMode prevComp = g.CompositingMode;
            g.CompositingMode = CompositingMode.SourceCopy;
            try { g.DrawImageUnscaled(bgSnap, 0, 0); }
            catch { g.Clear(Theme.Bg); }
            g.CompositingMode = prevComp;
            if (bgAlpha > 0)
            {
                using (SolidBrush ov = new SolidBrush(Color.FromArgb(bgAlpha, Theme.Bg)))
                    g.FillRectangle(ov, 0, 0, w, h);
            }
        }
        else
        {
            g.Clear(Theme.Bg);
        }

        if (fade <= 0.005f) return;

        float cx = w * 0.5f;
        float cy = h * 0.44f;

        // Scalloped M3 Expressive emblem geometry
        float baseSize = Dimensions.DpF(88f);
        float scale = (0.82f + 0.18f * enterEase) * (exiting ? (1f + 0.06f * (1f - fade)) : 1f);
        float sz = baseSize * scale;
        float yShift = (1f - enterEase) * Dimensions.DpF(12f) - (exiting ? (1f - fade) * Dimensions.DpF(8f) : 0f);
        float angle = elapsedSec * 14f;
        RectangleF badgeRf = new RectangleF(cx - sz * 0.5f, cy - sz * 0.5f + yShift, sz, sz);
        RectangleF emblemBounds = RectangleF.FromLTRB(
            cx - baseSize * 0.74f - Dimensions.DpF(4f),
            cy - baseSize * 0.74f - Dimensions.DpF(4f) + yShift,
            cx + baseSize * 0.74f + Dimensions.DpF(4f),
            cy + baseSize * 0.74f + Dimensions.DpF(4f) + yShift);

        if (!hasClip || clipF.IntersectsWith(emblemBounds))
        {
            // Breathing concentric pulse ring
            float pulsePhase = (elapsedSec * 0.55f) % 1f;
            int ringAlpha = Math.Max(0, Math.Min(255, (int)Math.Round(70f * (1f - pulsePhase) * fade * enterEase)));
            if (ringAlpha > 0)
            {
                float ringSz = baseSize * (1.02f + 0.42f * pulsePhase);
                RectangleF ringRf = new RectangleF(cx - ringSz * 0.5f, cy - ringSz * 0.5f + yShift, ringSz, ringSz);
                using (Pen rp = new Pen(Color.FromArgb(ringAlpha, Theme.Accent), Math.Max(1.2f, Dimensions.DpF(1.5f))))
                    g.DrawEllipse(rp, ringRf);
            }

            if (badgeRf.Width >= 4f && badgeRf.Height >= 4f)
            {
                Color cTop = Color.FromArgb(bgAlpha, Theme.PrimaryContainer);
                Color cBot = Color.FromArgb(bgAlpha, Util.Lerp(Theme.PrimaryContainer, Theme.Accent, 0.24f));
                using (GraphicsPath poly = Gfx.BuildScallopedPolygon(badgeRf, 10, 0.065f, angle))
                {
                    using (LinearGradientBrush lgb = new LinearGradientBrush(badgeRf, cTop, cBot, LinearGradientMode.Vertical))
                    {
                        lgb.WrapMode = WrapMode.TileFlipXY;
                        g.FillPath(lgb, poly);
                    }
                    int strokeAlpha = Math.Max(0, Math.Min(255, (int)Math.Round(75f * fade)));
                    if (strokeAlpha > 0)
                    {
                        using (Pen bp = new Pen(Color.FromArgb(strokeAlpha, Theme.Accent), Math.Max(1.2f, Dimensions.DpF(1.3f))))
                            g.DrawPath(bp, poly);
                    }
                }
                float noteSz = sz * 0.43f;
                RectangleF noteRf = new RectangleF(badgeRf.X + (sz - noteSz) * 0.5f, badgeRf.Y + (sz - noteSz) * 0.5f, noteSz, noteSz);
                Ico.Draw(g, IK.Note, noteRf, Color.FromArgb(bgAlpha, Theme.OnPrimaryContainer));
            }
        }

        int contentAlpha = Math.Max(0, Math.Min(255, (int)Math.Round(255f * fade * enterEase)));
        float titleY = badgeRf.Bottom + Dimensions.DpF(18f);
        float titleH = Dimensions.DpF(32f);
        float textW = Math.Max(Dimensions.DpF(160f), w - Dimensions.DpF(48f));
        float textX = (w - textW) * 0.5f;
        RectangleF titleRect = new RectangleF(textX, titleY, textW, titleH);
        if (!hasClip || clipF.IntersectsWith(titleRect))
        {
            Txt.Draw(g, "Metrolist", Theme.HeadlineSmall, Color.FromArgb(contentAlpha, Theme.Text),
                titleRect, 1);
        }

        int statusAlpha = Math.Max(0, Math.Min(255, (int)Math.Round(215f * fade * enterEase)));
        float statusY = titleY + titleH + Dimensions.DpF(2f);
        float statusH = Dimensions.DpF(20f);
        RectangleF statusRect = new RectangleF(textX, statusY, textW, statusH);
        if (!hasClip || clipF.IntersectsWith(statusRect))
        {
            Txt.Draw(g, statusText ?? "Loading your music...", Theme.Small, Color.FromArgb(statusAlpha, Theme.Muted),
                statusRect, 1);
        }

        // Expressive indeterminate loading pill
        float barW = Math.Min(w - Dimensions.DpF(64f), Dimensions.DpF(144f));
        float barH = Dimensions.DpF(4.5f);
        if (barW > barH * 2f)
        {
            float barX = (w - barW) * 0.5f;
            float barY = statusY + statusH + Dimensions.DpF(16f);
            RectangleF trackRf = new RectangleF(barX, barY, barW, barH);
            RectangleF barClipRect = new RectangleF(barX - 4f, barY - 4f, barW + 8f, barH + 8f);
            if (!hasClip || clipF.IntersectsWith(barClipRect))
            {
                int trackAlpha = Math.Max(0, Math.Min(255, (int)Math.Round(170f * fade * enterEase)));
                int indAlpha = Math.Max(0, Math.Min(255, (int)Math.Round(245f * fade * enterEase)));
                M3ProgressIndicators.DrawLinearIndeterminate(g, trackRf, elapsedSec,
                    Color.FromArgb(indAlpha, Theme.Accent),
                    Color.FromArgb(trackAlpha, Theme.SurfaceContainerHighest),
                    barH);
            }
        }
    }
}
