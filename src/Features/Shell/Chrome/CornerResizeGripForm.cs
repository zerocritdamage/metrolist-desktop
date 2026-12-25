using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed class CornerResizeGripForm : Form
{
    public static int GripSize { get { return Math.Max(20, Dimensions.Dp(22)); } }
    public static int OuterOffset { get { return Math.Max(5, Dimensions.Dp(6)); } }

    const int WS_EX_LAYERED = 0x00080000;
    const int WS_EX_TOOLWINDOW = 0x00000080;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const int SW_SHOWNOACTIVATE = 4;

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    const uint SWP_NOSIZE = 0x0001u;
    const uint SWP_NOZORDER = 0x0004u;
    const uint SWP_NOACTIVATE = 0x0010u;

    readonly AppWindow host;
    Bitmap _bmp;
    bool hovered = false;
    bool active = false;
    bool dragging = false;
    bool wantVisible = true;
    float fadeAlpha = 1f;
    DateTime lastOnAppUtc = DateTime.UtcNow;
    DateTime lastFadeTickUtc = DateTime.UtcNow;
    int anchorX = 0, anchorY = 0;
    Rectangle dragWa;
    string lastSig = "";

    public bool Active
    {
        get { return active; }
        set
        {
            if (active != value)
            {
                active = value;
                if (active) lastOnAppUtc = DateTime.UtcNow;
                RequestRedraw();
            }
        }
    }

    public CornerResizeGripForm(AppWindow host)
    {
        this.host = host;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Cursor = AppCursors.SizeNWSE;
        int sz = GripSize;
        Size = new Size(sz, sz);
        EnsureBitmap(sz);
        HandleCreated += delegate { AppWindow.ApplyCaptureProtectionTo(this); };
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    public void AttachOwner(Form ownerForm)
    {
        if (IsDisposed || ownerForm == null || ownerForm.IsDisposed || !ownerForm.IsHandleCreated) return;
        try
        {
            if (Owner != ownerForm) Owner = ownerForm;
        }
        catch { }
    }

    void EnsureBitmap(int sz)
    {
        if (_bmp != null && _bmp.Width == sz && _bmp.Height == sz) return;
        if (_bmp != null)
        {
            try { _bmp.Dispose(); } catch { }
            _bmp = null;
        }
        _bmp = new Bitmap(sz, sz, PixelFormat.Format32bppPArgb);
        if (Size.Width != sz || Size.Height != sz)
            Size = new Size(sz, sz);
        lastSig = "";
    }

    public void RequestRedraw()
    {
        lastSig = "";
        if (Visible && !IsDisposed) RenderLayered(true);
    }

    public void SyncPosition(Form hostForm)
    {
        if (IsDisposed || hostForm == null || hostForm.IsDisposed) return;
        int sz = GripSize;
        int off = OuterOffset;
        EnsureBitmap(sz);
        int x = hostForm.Right - sz + off;
        int y = hostForm.Bottom - sz + off;
        if (Left != x || Top != y)
        {
            if (IsHandleCreated)
                SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            else
                Location = new Point(x, y);
        }
        if (Visible && fadeAlpha > 0.01f)
            RenderLayered(false);
    }

    public void RefreshScaleAndPosition(Form hostForm)
    {
        lastSig = "";
        SyncPosition(hostForm);
        SyncVisibility(hostForm, active || dragging);
    }

    public void NotifyOnApp()
    {
        lastOnAppUtc = DateTime.UtcNow;
        wantVisible = true;
    }

    public void SyncVisibility(Form hostForm, bool externalDragging)
    {
        if (IsDisposed || hostForm == null || hostForm.IsDisposed || !hostForm.Visible || hostForm.WindowState != FormWindowState.Normal)
        {
            wantVisible = false;
            fadeAlpha = 0f;
            if (Visible) Hide();
            return;
        }

        DateTime now = DateTime.UtcNow;
        float dt = (float)(now - lastFadeTickUtc).TotalSeconds;
        lastFadeTickUtc = now;
        if (dt <= 0f || dt > 0.25f) dt = 0.033f;

        bool isDragging = dragging || active || externalDragging;
        bool onApp = isDragging || hovered;
        if (!onApp)
        {
            try
            {
                IntPtr fg = Util.GetForegroundWindow();
                if (fg == hostForm.Handle || (IsHandleCreated && fg == Handle) ||
                    Form.ActiveForm == hostForm || (IsHandleCreated && Form.ActiveForm == this))
                    onApp = true;
            }
            catch { }
        }
        if (!onApp)
        {
            try
            {
                Point cur = Cursor.Position;
                int off = OuterOffset + 4;
                Rectangle appArea = Rectangle.FromLTRB(hostForm.Left, hostForm.Top, hostForm.Right + off, hostForm.Bottom + off);
                if (appArea.Contains(cur) || (Visible && Bounds.Contains(cur)))
                    onApp = true;
            }
            catch { }
        }

        if (onApp)
        {
            lastOnAppUtc = now;
            wantVisible = true;
        }
        else if ((now - lastOnAppUtc).TotalMilliseconds >= 5000.0)
        {
            wantVisible = false;
        }

        float targetAlpha = wantVisible ? 1f : 0f;
        float rate = wantVisible ? 7.5f : 3.6f;
        if (Math.Abs(fadeAlpha - targetAlpha) > 0.005f)
        {
            float step = Math.Min(1f, dt * rate);
            fadeAlpha = fadeAlpha + (targetAlpha - fadeAlpha) * step;
            if (Math.Abs(fadeAlpha - targetAlpha) <= 0.015f)
                fadeAlpha = targetAlpha;
        }
        else
        {
            fadeAlpha = targetAlpha;
        }

        if (fadeAlpha <= 0.01f && !wantVisible)
        {
            if (Visible) Hide();
            return;
        }

        if (!IsHandleCreated) CreateHandle();
        AttachOwner(hostForm);
        SyncPosition(hostForm);
        RenderLayered(false);
        if (!Visible)
        {
            try { Util.ShowWindow(Handle, SW_SHOWNOACTIVATE); }
            catch { }
            RenderLayered(true);
        }
    }

    void RenderLayered(bool force)
    {
        if (IsDisposed || _bmp == null || !IsHandleCreated) return;
        int sz = _bmp.Width;
        float a = Math.Max(0f, Math.Min(1f, fadeAlpha));
        int alphaKey = (int)Math.Round(a * 255f);
        if (alphaKey <= 1) return;

        bool hot = active || dragging || hovered;
        string sig = sz + "|" + alphaKey + "|" + (hot ? 1 : 0) + "|" + Theme.Accent.ToArgb() + "|" + (Theme.LightMode ? 1 : 0);
        if (!force && sig == lastSig) return;
        lastSig = sig;

        using (Graphics g = Graphics.FromImage(_bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Near-invisible hit target over the outer corner so dragging grabs reliably without visible background
            if (hot || alphaKey > 8)
            {
                using (SolidBrush hitB = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
                    g.FillRectangle(hitB, sz * 0.20f, sz * 0.20f, sz * 0.80f, sz * 0.80f);
            }

            float pad = Math.Max(2.6f, Dimensions.DpF(3.0f));
            float tipX = sz - pad;
            float tipY = sz - pad;
            float arm = Math.Max(6.5f, sz * 0.42f);
            PointF[] pts = new PointF[]
            {
                new PointF(tipX - arm, tipY),
                new PointF(tipX, tipY),
                new PointF(tipX, tipY - arm)
            };

            float fgWidth = Math.Max(2.1f, Dimensions.DpF(hot ? 2.8f : 2.4f));
            using (Pen halo = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, (int)Math.Round(110f * a))), 0, 0, 0), fgWidth + 1.8f))
            {
                halo.StartCap = LineCap.Round;
                halo.EndCap = LineCap.Round;
                halo.LineJoin = LineJoin.Round;
                g.DrawLines(halo, pts);
            }

            Color baseBright = Theme.LightMode
                ? Util.Lerp(Theme.Accent, Color.White, 0.22)
                : Util.Lerp(Theme.Accent, Color.White, 0.65);
            Color hotBright = Theme.LightMode
                ? Util.Lerp(Theme.Accent, Color.Black, 0.15)
                : Color.White;
            Color col = Color.FromArgb(alphaKey, hot ? hotBright : baseBright);
            using (Pen fg = new Pen(col, fgWidth))
            {
                fg.StartCap = LineCap.Round;
                fg.EndCap = LineCap.Round;
                fg.LineJoin = LineJoin.Round;
                g.DrawLines(fg, pts);
            }
        }

        PushLayeredBitmap();
    }

    void PushLayeredBitmap()
    {
        if (IsDisposed || _bmp == null || !IsHandleCreated) return;
        Gfx.PushLayeredBitmap(Handle, _bmp, Left, Top, 255);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hovered = true;
        lastOnAppUtc = DateTime.UtcNow;
        wantVisible = true;
        RequestRedraw();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hovered = false;
        RequestRedraw();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && host != null && !host.IsDisposed && host.WindowState == FormWindowState.Normal)
        {
            dragging = true;
            lastOnAppUtc = DateTime.UtcNow;
            Rectangle b = host.Bounds;
            anchorX = b.Left;
            anchorY = b.Top;
            dragWa = Screen.FromRectangle(b).WorkingArea;
            Capture = true;
            host.BeginCornerResize();
            RequestRedraw();
            return;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging && host != null && !host.IsDisposed)
        {
            if ((Control.MouseButtons & MouseButtons.Left) == 0)
            {
                FinishDrag();
                return;
            }
            Point cur = Cursor.Position;
            float newUiScale;
            int newW, newH;
            AppWindow.ComputeAspectResizeTarget(cur.X - anchorX, cur.Y - anchorY, dragWa, host.MinimumSize, out newUiScale, out newW, out newH);
            if (newW != host.Width || newH != host.Height)
                host.UpdateCornerResizePreview(newUiScale, anchorX, anchorY, newW, newH);
            return;
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging)
        {
            FinishDrag();
            return;
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (dragging) FinishDrag();
        base.OnMouseCaptureChanged(e);
    }

    void FinishDrag()
    {
        if (!dragging) return;
        dragging = false;
        Capture = false;
        lastOnAppUtc = DateTime.UtcNow;
        if (host != null && !host.IsDisposed)
            host.EndCornerResize();
        RequestRedraw();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _bmp != null)
        {
            try { _bmp.Dispose(); } catch { }
            _bmp = null;
        }
        base.Dispose(disposing);
    }
}

sealed class ResizeOverlay : Surface
{
    const int RevealDurationMs = 260;

    Direct2DPresenter gpu;
    Bitmap badgeBmp;
    string badgeSig = "";
    int badgeGen;
    Bitmap revealSnap;
    int revealSnapGen;
    bool revealing;
    float revealProgress;
    Action onRevealComplete;

    public bool IsRevealing { get { return revealing; } }

    public ResizeOverlay()
    {
        Visible = false;
        TabStop = false;
        BackColor = Theme.Bg;
        Cursor = AppCursors.SizeNWSE;
        GpuPaintHandler = TryPaintGpu;
    }

    void DisposeRevealSnap()
    {
        if (revealSnap != null)
        {
            try { revealSnap.Dispose(); } catch { }
            revealSnap = null;
        }
    }

    void FinishReveal()
    {
        Action cb = onRevealComplete;
        onRevealComplete = null;
        EndPreview();
        if (cb != null)
        {
            try { cb(); } catch { }
        }
    }

    public void BeginPreview()
    {
        Anim.Cancel(Anim.K(this, "resizeReveal"));
        revealing = false;
        revealProgress = 0f;
        onRevealComplete = null;
        DisposeRevealSnap();
        Cursor = AppCursors.SizeNWSE;
        badgeSig = "";
        BackColor = Theme.Bg;
        Visible = true;
        BringToFront();
        Invalidate();
    }

    public void BeginReveal(Bitmap snap, Action onComplete)
    {
        string key = Anim.K(this, "resizeReveal");
        Anim.Cancel(key);
        DisposeRevealSnap();
        if (snap == null || IsDisposed || Width < 8 || Height < 8)
        {
            if (snap != null) { try { snap.Dispose(); } catch { } }
            EndPreview();
            if (onComplete != null)
            {
                try { onComplete(); } catch { }
            }
            return;
        }
        revealSnap = snap;
        revealSnapGen++;
        revealing = true;
        revealProgress = 0f;
        onRevealComplete = onComplete;
        Cursor = AppCursors.Default;
        Visible = true;
        BringToFront();
        Invalidate();
        Anim.Run(key, 0f, 1f, RevealDurationMs, Anim.Linear, delegate(float p)
        {
            if (IsDisposed || !revealing)
            {
                Anim.Cancel(key);
                return;
            }
            revealProgress = Math.Max(0f, Math.Min(1f, p));
            Invalidate();
        }, delegate
        {
            FinishReveal();
        });
    }

    public void EndPreview()
    {
        Anim.Cancel(Anim.K(this, "resizeReveal"));
        revealing = false;
        revealProgress = 0f;
        onRevealComplete = null;
        Cursor = AppCursors.SizeNWSE;
        Visible = false;
        DisposeRevealSnap();
        if (badgeBmp != null) { badgeBmp.Dispose(); badgeBmp = null; }
        badgeSig = "";
        if (gpu != null) gpu.ReleaseTextures();
    }

    void ComputeRevealParams(int w, int h, out RectangleF contentRect, out float contentAlpha,
        out float badgeAlpha, out float badgeScale, out float badgeLift)
    {
        float p = Math.Max(0f, Math.Min(1f, revealProgress));
        float ease = Anim.OutQuart(p);
        contentAlpha = Math.Min(1f, Anim.Out(Math.Min(1f, p / 0.78f)));
        float contentScale = 0.965f + 0.035f * ease;
        float drawW = w * contentScale;
        float drawH = h * contentScale;
        contentRect = new RectangleF((w - drawW) * 0.5f, (h - drawH) * 0.5f, drawW, drawH);
        float badgeEase = Anim.Out(Math.Min(1f, p / 0.62f));
        badgeAlpha = Math.Max(0f, 1f - badgeEase);
        badgeScale = 1f - 0.12f * badgeEase;
        badgeLift = Dimensions.DpF(8f) * badgeEase;
    }

    static void DrawBitmapAlpha(Graphics g, Bitmap bmp, RectangleF dst, float alpha)
    {
        if (bmp == null || dst.Width <= 0.5f || dst.Height <= 0.5f || alpha <= 0.005f) return;
        InterpolationMode prevInterp = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        try
        {
            Rectangle destRect = Rectangle.Round(dst);
            if (destRect.Width < 1 || destRect.Height < 1) return;
            Gfx.DrawBitmapAlpha(g, bmp, destRect, new Rectangle(0, 0, bmp.Width, bmp.Height), alpha);
        }
        finally
        {
            g.InterpolationMode = prevInterp;
        }
    }

    Bitmap EnsureBadgeBitmap()
    {
        if (revealing && badgeBmp != null) return badgeBmp;
        string sig = Theme.PrimaryContainer.ToArgb() + "|" + Theme.OnPrimaryContainer.ToArgb() + "|" +
                     Theme.Accent.ToArgb() + "|" + Theme.Text.ToArgb() + "|" + Theme.Muted.ToArgb() + "|" +
                     (Theme.LightMode ? 1 : 0) + "|" + (int)Math.Round(Dimensions.UiScale * 100f);
        if (badgeBmp != null && sig == badgeSig) return badgeBmp;
        if (badgeBmp != null) { badgeBmp.Dispose(); badgeBmp = null; }
        badgeSig = sig;
        badgeGen++;

        const string titleText = "Resizing";
        const string subText = "Release to apply";
        Font titleFont = Theme.TitleMedium;
        Font subFont = Theme.Small;
        Size titleSz = TextRenderer.MeasureText(titleText, titleFont, new Size(400, 60), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        Size subSz = TextRenderer.MeasureText(subText, subFont, new Size(400, 60), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        int iconBoxSz = Math.Max(48, Dimensions.Dp(54));
        int gap1 = Math.Max(10, Dimensions.Dp(12));
        int gap2 = Math.Max(2, Dimensions.Dp(3));
        int titleH = Math.Max(titleSz.Height + 4, Dimensions.Dp(22));
        int subH = Math.Max(subSz.Height + 4, Dimensions.Dp(18));
        int padY = Math.Max(6, Dimensions.Dp(8));
        int bw = Math.Max(iconBoxSz + Dimensions.Dp(24), Math.Max(titleSz.Width, subSz.Width) + Dimensions.Dp(28));
        int bh = padY + iconBoxSz + gap1 + titleH + gap2 + subH + padY;

        Bitmap bmp = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            float iconX = (bw - iconBoxSz) * 0.5f;
            float iconY = padY;
            RectangleF iconRf = new RectangleF(iconX, iconY, iconBoxSz, iconBoxSz);
            float iconRad = Math.Max(14f, Dimensions.DpF(18f));
            Color cBot = Util.Lerp(Theme.PrimaryContainer, Theme.Accent, 0.16f);
            using (GraphicsPath path = Gfx.RoundF(iconRf, iconRad))
            using (LinearGradientBrush lgb = new LinearGradientBrush(iconRf, Theme.PrimaryContainer, cBot, LinearGradientMode.Vertical))
            {
                lgb.WrapMode = WrapMode.TileFlipXY;
                g.FillPath(lgb, path);
            }

            float icoSz = iconBoxSz * 0.50f;
            RectangleF icoRf = new RectangleF(iconRf.X + (iconBoxSz - icoSz) * 0.5f, iconRf.Y + (iconBoxSz - icoSz) * 0.5f, icoSz, icoSz);
            Ico.Draw(g, IK.Fullscreen, icoRf, Theme.OnPrimaryContainer);

            float titleY = iconY + iconBoxSz + gap1;
            Txt.Draw(g, titleText, titleFont, Theme.Text, new RectangleF(0f, titleY, bw, titleH), 1);

            float subY = titleY + titleH + gap2;
            Txt.Draw(g, subText, subFont, Color.FromArgb(205, Theme.Muted), new RectangleF(0f, subY, bw, subH), 1);
        }
        badgeBmp = bmp;
        return badgeBmp;
    }

    bool TryPaintGpu(IntPtr hwnd, int w, int h)
    {
        if (w < 8 || h < 8 || Direct2DPresenter.IsInContentionBackoff) return false;
        if (gpu == null) gpu = new Direct2DPresenter();
        if (!gpu.BeginFrame(hwnd, w, h)) return false;

        try
        {
            gpu.Clear(Theme.Bg);

            if (revealing)
            {
                RectangleF contentRect;
                float contentAlpha, badgeAlpha, badgeScale, badgeLift;
                ComputeRevealParams(w, h, out contentRect, out contentAlpha, out badgeAlpha, out badgeScale, out badgeLift);

                if (revealSnap != null && contentAlpha > 0.005f &&
                    gpu.SyncTexture(Direct2DPresenter.SlotBg, revealSnap, "rsnap", revealSnapGen, false))
                {
                    gpu.DrawTexture(Direct2DPresenter.SlotBg, contentRect, contentAlpha);
                }

                if (badgeAlpha > 0.01f)
                {
                    Bitmap badge = EnsureBadgeBitmap();
                    if (badge != null && gpu.SyncTexture(Direct2DPresenter.SlotChrome, badge, "rbadge", badgeGen, false))
                    {
                        float bw = badge.Width * badgeScale;
                        float bh = badge.Height * badgeScale;
                        float bx = (w - bw) * 0.5f;
                        float by = (h - bh) * 0.5f - badgeLift;
                        gpu.DrawTexture(Direct2DPresenter.SlotChrome, new RectangleF(bx, by, bw, bh), badgeAlpha);
                    }
                }
            }
            else
            {
                Bitmap badge = EnsureBadgeBitmap();
                if (badge != null && gpu.SyncTexture(Direct2DPresenter.SlotChrome, badge, "rbadge", badgeGen, false))
                {
                    float bx = (w - badge.Width) * 0.5f;
                    float by = (h - badge.Height) * 0.5f;
                    gpu.DrawTexture(Direct2DPresenter.SlotChrome, new RectangleF(bx, by, badge.Width, badge.Height), 1f);
                }
            }

            return gpu.EndFrame();
        }
        catch
        {
            gpu.EndFrame();
            return false;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (revealing)
        {
            FinishReveal();
            return;
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        int w = Width;
        int h = Height;
        if (w < 4 || h < 4) return;

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Bg);

        if (revealing)
        {
            RectangleF contentRect;
            float contentAlpha, badgeAlpha, badgeScale, badgeLift;
            ComputeRevealParams(w, h, out contentRect, out contentAlpha, out badgeAlpha, out badgeScale, out badgeLift);

            if (revealSnap != null && contentAlpha > 0.005f)
                DrawBitmapAlpha(g, revealSnap, contentRect, contentAlpha);

            if (badgeAlpha > 0.01f)
            {
                Bitmap badge = EnsureBadgeBitmap();
                if (badge != null)
                {
                    float bw = badge.Width * badgeScale;
                    float bh = badge.Height * badgeScale;
                    float bx = (w - bw) * 0.5f;
                    float by = (h - bh) * 0.5f - badgeLift;
                    DrawBitmapAlpha(g, badge, new RectangleF(bx, by, bw, bh), badgeAlpha);
                }
            }
            return;
        }

        Bitmap badgeFull = EnsureBadgeBitmap();
        if (badgeFull != null)
        {
            int bx = (w - badgeFull.Width) / 2;
            int by = (h - badgeFull.Height) / 2;
            g.DrawImageUnscaled(badgeFull, bx, by);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Anim.Cancel(Anim.K(this, "resizeReveal"));
            DisposeRevealSnap();
            if (badgeBmp != null) { badgeBmp.Dispose(); badgeBmp = null; }
            if (gpu != null) { gpu.Dispose(); gpu = null; }
        }
        base.Dispose(disposing);
    }
}
