using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class CustomTitleBar : Control, IUiComponent
{
    public static int BarHeight { get { return Dimensions.Dp(34); } }

    public Action BackRequested;
    public Action MinimizeRequested;
    public Action CloseRequested;

    const int WM_NCLBUTTONDOWN = 0x00A1;
    const int HTCAPTION = 0x0002;

    Image appLogo;
    string titleText = "Metrolist";
    bool backEnabled = false;
    bool suppressTitle = false;
    Rectangle backRect, minRect, closeRect;
    int hoverBtn = -1; // -1 none, 0 min, 1 close, 2 back
    int pressedBtn = -1;
    static readonly string[] HoverKeys = { "minH", "clsH", "bckH" };
    readonly float[] hoverAnim = new float[3];

    public Image AppLogo
    {
        get { return appLogo; }
        set { appLogo = value; Invalidate(); }
    }

    public string TitleText
    {
        get { return titleText; }
        set
        {
            string nv = string.IsNullOrEmpty(value) ? "Metrolist" : value;
            if (titleText != nv)
            {
                titleText = nv;
                Invalidate();
            }
        }
    }

    public bool SuppressTitle
    {
        get { return suppressTitle; }
        set
        {
            if (suppressTitle == value) return;
            suppressTitle = value;
            Invalidate();
        }
    }

    public bool BackEnabled
    {
        get { return backEnabled; }
        set
        {
            if (backEnabled == value) return;
            backEnabled = value;
            if (!backEnabled)
            {
                if (hoverBtn == 2)
                {
                    hoverBtn = -1;
                    Cursor = AppCursors.Default;
                }
                if (pressedBtn == 2) pressedBtn = -1;
                AnimateHover(2, 0f);
            }
            Invalidate();
        }
    }

    public CustomTitleBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
        BackColor = Theme.Bg;
        ComputeButtonRects();
    }

    void ComputeButtonRects()
    {
        int btnW = Dimensions.Dp(30);
        int btnH = Dimensions.Dp(22);
        int gap = Dimensions.Dp(4);
        int rightPad = Dimensions.Dp(8);
        int btnY = Math.Max(2, (Height - btnH) / 2);
        closeRect = new Rectangle(Math.Max(0, Width - rightPad - btnW), btnY, btnW, btnH);
        minRect = new Rectangle(Math.Max(0, closeRect.Left - gap - btnW), btnY, btnW, btnH);
        backRect = new Rectangle(Math.Max(0, minRect.Left - gap - btnW), btnY, btnW, btnH);
    }

    void AnimateHover(int idx, float target)
    {
        if (Math.Abs(hoverAnim[idx] - target) <= 0.001f) return;
        string key = Anim.K(this, HoverKeys[idx]);
        Anim.Cancel(key);
        Anim.Run(key, hoverAnim[idx], target, 110, Anim.OutQuart,
            delegate(float v) { if (!IsDisposed) { hoverAnim[idx] = v; Invalidate(); } },
            delegate { if (!IsDisposed) { hoverAnim[idx] = target; Invalidate(); } });
    }

    void SetHoverState(int next)
    {
        if (next == hoverBtn) return;
        hoverBtn = next;
        Cursor = hoverBtn >= 0 ? AppCursors.Hand : AppCursors.Default;

        AnimateHover(0, hoverBtn == 0 ? 1f : 0f);
        AnimateHover(1, hoverBtn == 1 ? 1f : 0f);
        AnimateHover(2, (backEnabled && hoverBtn == 2) ? 1f : 0f);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ComputeButtonRects();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int next = closeRect.Contains(e.Location) ? 1
                 : (minRect.Contains(e.Location) ? 0
                 : ((backEnabled && backRect.Contains(e.Location)) ? 2 : -1));
        SetHoverState(next);
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        SetHoverState(-1);
        if (pressedBtn != -1)
        {
            pressedBtn = -1;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (backRect.Contains(e.Location))
            {
                if (backEnabled)
                {
                    pressedBtn = 2;
                    Invalidate();
                }
                return;
            }
            if (minRect.Contains(e.Location))
            {
                pressedBtn = 0;
                Invalidate();
                return;
            }
            if (closeRect.Contains(e.Location))
            {
                pressedBtn = 1;
                Invalidate();
                return;
            }
            Form host = FindForm();
            if (host != null && !host.IsDisposed)
            {
                try
                {
                    Util.ReleaseCapture();
                    Util.SendMessage(host.Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                }
                catch { }
                return;
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && pressedBtn != -1)
        {
            int prev = pressedBtn;
            pressedBtn = -1;
            Invalidate();
            if (prev == 2 && backEnabled && backRect.Contains(e.Location))
            {
                if (BackRequested != null) BackRequested();
                return;
            }
            if (prev == 0 && minRect.Contains(e.Location))
            {
                if (MinimizeRequested != null) MinimizeRequested();
                return;
            }
            if (prev == 1 && closeRect.Contains(e.Location))
            {
                if (CloseRequested != null) CloseRequested();
                return;
            }
        }
        base.OnMouseUp(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            for (int i = 0; i < HoverKeys.Length; i++)
                Anim.Cancel(Anim.K(this, HoverKeys[i]));
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (IsDisposed || Disposing || Width <= 0 || Height <= 0) return;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (!Theme.DrawCustomBgForControl(g, this, Theme.Bg))
            g.Clear(Theme.Bg);

        // App icon + live window title on left (hidden while FPS HUD sits top-left)
        if (!suppressTitle)
        {
            int leftPad = Dimensions.Dp(12);
            int logoSz = Dimensions.Dp(14);
            int logoY = (Height - logoSz) / 2;
            bool drewLogo = false;
            if (appLogo != null)
            {
                GraphicsState st = g.Save();
                try
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(appLogo, new Rectangle(leftPad, logoY, logoSz, logoSz));
                    drewLogo = true;
                }
                catch
                {
                    appLogo = null;
                }
                finally
                {
                    g.Restore(st);
                }
            }
            if (!drewLogo)
            {
                using (SolidBrush ab = new SolidBrush(Theme.Accent))
                    g.FillEllipse(ab, leftPad + 2, logoY + 2, logoSz - 4, logoSz - 4);
            }

            int textLeft = leftPad + logoSz + Dimensions.Dp(8);
            int textW = Math.Max(40, backRect.Left - Dimensions.Dp(10) - textLeft);
            RectangleF titleRect = new RectangleF(textLeft, 0, textW, Height);
            Color titleCol = Color.FromArgb(Theme.LightMode ? 195 : 185, Theme.Text);
            Txt.Draw(g, titleText, Theme.SmallBold, titleCol, titleRect, 0);
        }

        float pillRad = minRect.Height * 0.5f;

        // Custom Back (<-) button beside Minimize
        float backAmt = backEnabled ? (pressedBtn == 2 ? 1f : hoverAnim[2]) : 0f;
        if (backEnabled)
        {
            int backAlpha = pressedBtn == 2 ? (Theme.LightMode ? 34 : 44) : (int)Math.Round((Theme.LightMode ? 18f : 26f) * backAmt);
            if (backAlpha > 0)
            {
                using (SolidBrush bb = new SolidBrush(Color.FromArgb(backAlpha, Theme.Text)))
                    Gfx.FillRoundF(g, new RectangleF(backRect.X, backRect.Y, backRect.Width, backRect.Height), pillRad, bb);
            }
        }

        Color backGlyphCol = backEnabled
            ? Util.Lerp(Theme.Muted, Theme.Text, Util.Clamp01(backAmt))
            : Color.FromArgb(Theme.LightMode ? 68 : 62, Theme.Muted);
        float backCx = backRect.X + backRect.Width * 0.5f;
        float backCy = backRect.Y + backRect.Height * 0.5f;
        float arrowHalf = Dimensions.DpF(4.3f);
        float arrowLeft = backCx - arrowHalf;
        float arrowRight = backCx + arrowHalf;
        float headX = arrowLeft + Dimensions.DpF(3.4f);
        float headDy = Dimensions.DpF(3.3f);
        using (Pen bkp = new Pen(backGlyphCol, Dimensions.DpF(1.5f)))
        {
            bkp.StartCap = LineCap.Round;
            bkp.EndCap = LineCap.Round;
            bkp.LineJoin = LineJoin.Round;
            g.DrawLine(bkp, arrowLeft, backCy, arrowRight, backCy);
            g.DrawLine(bkp, arrowLeft, backCy, headX, backCy - headDy);
            g.DrawLine(bkp, arrowLeft, backCy, headX, backCy + headDy);
        }

        // Custom Minimize button: pure alpha tint over Theme.Bg so it never flashes grey/white
        float minAmt = pressedBtn == 0 ? 1f : hoverAnim[0];
        int minAlpha = pressedBtn == 0 ? (Theme.LightMode ? 34 : 44) : (int)Math.Round((Theme.LightMode ? 18f : 26f) * minAmt);
        if (minAlpha > 0)
        {
            using (SolidBrush mb = new SolidBrush(Color.FromArgb(minAlpha, Theme.Text)))
                Gfx.FillRoundF(g, new RectangleF(minRect.X, minRect.Y, minRect.Width, minRect.Height), pillRad, mb);
        }

        Color minGlyphCol = Util.Lerp(Theme.Muted, Theme.Text, Util.Clamp01(minAmt));
        float minCx = minRect.X + minRect.Width * 0.5f;
        float minCy = minRect.Y + minRect.Height * 0.5f;
        float barHalf = Dimensions.DpF(4.4f);
        using (Pen gp = new Pen(minGlyphCol, Dimensions.DpF(1.5f)))
        {
            gp.StartCap = LineCap.Round;
            gp.EndCap = LineCap.Round;
            g.DrawLine(gp, minCx - barHalf, minCy, minCx + barHalf, minCy);
        }

        // Custom Close (X) button: pure crimson alpha ramp from 0 -> 225
        float clsAmt = pressedBtn == 1 ? 1f : hoverAnim[1];
        int clsAlpha = pressedBtn == 1 ? 255 : (int)Math.Round(225f * clsAmt);
        if (clsAlpha > 0)
        {
            Color clsFill = pressedBtn == 1
                ? Color.FromArgb(255, 198, 44, 58)
                : Color.FromArgb(clsAlpha, 224, 62, 74);
            using (SolidBrush cb = new SolidBrush(clsFill))
                Gfx.FillRoundF(g, new RectangleF(closeRect.X, closeRect.Y, closeRect.Width, closeRect.Height), pillRad, cb);
        }

        Color clsGlyphCol = Util.Lerp(Theme.Muted, Color.White, Util.Clamp01(clsAmt));
        float clsCx = closeRect.X + closeRect.Width * 0.5f;
        float clsCy = closeRect.Y + closeRect.Height * 0.5f;
        float arm = Dimensions.DpF(3.7f);
        using (Pen xPen = new Pen(clsGlyphCol, Dimensions.DpF(1.5f)))
        {
            xPen.StartCap = LineCap.Round;
            xPen.EndCap = LineCap.Round;
            g.DrawLine(xPen, clsCx - arm, clsCy - arm, clsCx + arm, clsCy + arm);
            g.DrawLine(xPen, clsCx + arm, clsCy - arm, clsCx - arm, clsCy + arm);
        }
    }

    public void OnThemeChanged()
    {
        if (BackColor != Theme.Bg) BackColor = Theme.Bg;
        Invalidate();
    }

    public void OnScaleChanged()
    {
        ComputeButtonRects();
        Invalidate();
    }
}
