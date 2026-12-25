using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

class FpsHudControl : Control
{
    const int WM_NCHITTEST = 0x0084;
    const int HTTRANSPARENT = -1;

    readonly Func<float, bool> frameSub;
    public Action Clicked;
    bool active = false;
    bool trackingAcquired = false;
    bool hover = false;
    float paintAccum = 0f;

    public FpsHudControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        Visible = false;
        frameSub = OnFrameTick;
    }

    static Font HudFont()
    {
        return Theme.PxFont("Consolas", 8.0f, FontStyle.Bold);
    }

    public Size PreferredPillSize()
    {
        string sample = Anim.EcoMode ? "240 FPS \u00b7 16.7ms \u00b7 GPU \u00b7 ECO" : "240 FPS \u00b7 16.7ms \u00b7 GPU";
        int textW = (int)Math.Ceiling(Txt.MeasureExact(sample, HudFont()));
        int w = Math.Max(Dimensions.Dp(Anim.EcoMode ? 186 : 156), textW + Dimensions.Dp(28));
        return new Size(w, Dimensions.Dp(20));
    }

    public void SetActive(bool enabled)
    {
        active = enabled;
        Visible = enabled;
        if (enabled && !trackingAcquired)
        {
            trackingAcquired = true;
            Anim.AcquireFpsTracking();
        }
        else if (!enabled && trackingAcquired)
        {
            trackingAcquired = false;
            Anim.ReleaseFpsTracking();
        }
        paintAccum = 0f;
        if (enabled)
        {
            Anim.OnLoopBecameIdle += OnAnimLoopIdle;
            Anim.Subscribe(frameSub, Anim.RateTier.Observer);
        }
        else
        {
            Anim.OnLoopBecameIdle -= OnAnimLoopIdle;
            Anim.Unsubscribe(frameSub);
        }
        if (enabled) BringToFront();
        Invalidate();
    }

    void OnAnimLoopIdle()
    {
        if (active && !IsDisposed && IsHandleCreated && Visible)
            Invalidate();
    }

    bool OnFrameTick(float dt)
    {
        if (!active || IsDisposed || !IsHandleCreated || !Visible) return false;
        Form owner = FindForm();
        if (owner != null && (!owner.Visible || owner.WindowState == FormWindowState.Minimized))
            return false;

        paintAccum += dt;
        if (paintAccum >= 0.20f)
        {
            paintAccum = 0f;
            Invalidate();
            Update();
        }
        return false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST && Clicked == null)
        {
            m.Result = (IntPtr)HTTRANSPARENT;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (Clicked != null)
        {
            hover = true;
            Cursor = AppCursors.Hand;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover || Cursor != AppCursors.Default)
        {
            hover = false;
            Cursor = AppCursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && Clicked != null)
            Clicked();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!Visible && !active) return;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        g.Clear(Theme.Bg);

        double fps = Anim.MeasuredFps;
        double frameMs = Anim.MeasuredFrameMs;
        bool hasSample = fps > 0.5 && frameMs > 0.05;
        int shownFps = (int)Math.Round(fps);

        Color statusCol = StatusColorForFps(fps, hasSample);

        RectangleF pill = new RectangleF(0.5f, 0.5f, Math.Max(4f, Width - 1f), Math.Max(4f, Height - 1f));
        float rad = pill.Height * 0.5f;

        using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 18, 20, 24)))
            Gfx.FillRoundF(g, pill, rad, bg);
        using (GraphicsPath bp = Gfx.RoundF(pill, rad))
        using (Pen pen = new Pen(Color.FromArgb(hover ? 210 : 135, statusCol), 1f))
            g.DrawPath(pen, bp);

        float dotSz = Dimensions.DpF(6f);
        float dotX = Dimensions.DpF(8f);
        float dotY = (Height - dotSz) * 0.5f;
        using (SolidBrush db = new SolidBrush(statusCol))
            g.FillEllipse(db, dotX, dotY, dotSz, dotSz);

        string label = hasSample
            ? string.Format("{0} FPS \u00b7 {1:0.0}ms \u00b7 {2}{3}", shownFps, frameMs, Direct2DEngine.IsActive ? "GPU" : "CPU", Anim.EcoMode ? " \u00b7 ECO" : "")
            : (!Anim.IsLoopActive
                ? string.Format("Idle \u00b7 {0}{1}", Direct2DEngine.IsActive ? "GPU" : "CPU", Anim.EcoMode ? " \u00b7 ECO" : "")
                : (Anim.EcoMode ? "-- FPS \u00b7 ECO" : "-- FPS"));
        Font hudFont = HudFont();
        float tx = dotX + dotSz + Dimensions.DpF(5f);
        RectangleF textR = new RectangleF(tx, 0f, Math.Max(20f, Width - tx - Dimensions.DpF(6f)), Height);
        Txt.DrawExact(g, label, hudFont, Color.FromArgb(242, 244, 248), textR, 0);
    }

    public static Color StatusColorForFps(double fps, bool hasSample)
    {
        if (!hasSample) return Theme.Muted;
        int shownFps = (int)Math.Round(fps);
        int activeHz = Anim.ActiveTargetHz > 0 ? Anim.ActiveTargetHz : Anim.TargetHz;
        int greenFloor = activeHz >= 60 ? 55 : Math.Max(12, (int)Math.Round(activeHz * 0.85));
        int amberFloor = activeHz >= 60 ? 30 : Math.Max(10, (int)Math.Round(activeHz * 0.60));
        if (shownFps >= greenFloor) return Color.FromArgb(0x4A, 0xDE, 0x80);
        if (shownFps >= amberFloor) return Color.FromArgb(0xFB, 0xBF, 0x24);
        return Color.FromArgb(0xF8, 0x71, 0x71);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Anim.OnLoopBecameIdle -= OnAnimLoopIdle;
            Anim.Unsubscribe(frameSub);
            active = false;
            if (trackingAcquired)
            {
                trackingAcquired = false;
                Anim.ReleaseFpsTracking();
            }
        }
        base.Dispose(disposing);
    }
}
