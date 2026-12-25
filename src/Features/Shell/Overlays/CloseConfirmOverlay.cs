using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

class CloseConfirmOverlay : SheetOverlayBase
{
    public Action<bool> OnMinimizeToTray;
    public Action<bool> OnCloseApp;

    Rectangle cardRect, dismissBtnRect, trayBtnRect, closeBtnRect, rememberRowRect;
    int hoverBtn = -1; // 0 tray, 1 close, 2 remember, 3 header dismiss
    int pressedBtn = -1;
    bool rememberChoice = false;

    public CloseConfirmOverlay()
    {
    }

    public void ShowDialogOverlay(Control host)
    {
        if (Visible && !closing)
        {
            BringToFront();
            Focus();
            return;
        }
        CaptureHostBackdrop(host);
        hoverBtn = -1;
        pressedBtn = -1;
        rememberChoice = false;
        ComputeRects(0);
        AnimateSheetOpen("dlg", 0f, 180, null);
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false, null);
    }

    public void CloseOverlay(bool immediate)
    {
        CloseOverlay(immediate, null);
    }

    void CloseOverlay(bool immediate, Action afterClose)
    {
        AnimateSheetClose("dlg", 140, immediate, false, afterClose);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Anim.Cancel(Anim.K(this, "dlg"));
        base.Dispose(disposing);
    }

    void ComputeRects()
    {
        ComputeRects(0);
    }

    void ComputeRects(int yOff)
    {
        int cardW = Math.Max(Dimensions.Dp(256), Math.Min(Math.Max(256, Width - Dimensions.Dp(52)), Dimensions.Dp(304)));
        int cardH = Dimensions.Dp(220);
        int x = (Width - cardW) / 2;
        int y = (Height - cardH) / 2 + yOff;
        cardRect = new Rectangle(x, y, cardW, cardH);

        int pad = Dimensions.Dp(16);
        int btnW = cardW - pad * 2;
        int btnH = Dimensions.Dp(34);

        int xSz = Dimensions.Dp(20);
        dismissBtnRect = new Rectangle(x + cardW - pad - xSz + Dimensions.Dp(5), y + Dimensions.Dp(11), xSz, xSz);

        trayBtnRect = new Rectangle(x + pad, y + Dimensions.Dp(110), btnW, btnH);
        closeBtnRect = new Rectangle(x + pad, y + Dimensions.Dp(150), btnW, btnH);

        int remW = Math.Min(btnW, (int)Math.Ceiling(Txt.Measure("Remember my choice", Theme.Small)) + Dimensions.Dp(24));
        rememberRowRect = new Rectangle(x + pad, y + Dimensions.Dp(190), remW, Dimensions.Dp(22));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        int next = trayBtnRect.Contains(e.Location) ? 0
                 : (closeBtnRect.Contains(e.Location) ? 1
                 : (rememberRowRect.Contains(e.Location) ? 2
                 : (dismissBtnRect.Contains(e.Location) ? 3 : -1)));
        Cursor = next >= 0 ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverBtn) { hoverBtn = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Cursor = AppCursors.Default;
        if (hoverBtn != -1 || pressedBtn != -1)
        {
            hoverBtn = -1;
            pressedBtn = -1;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (trayBtnRect.Contains(e.Location)) { pressedBtn = 0; Invalidate(); return; }
        if (closeBtnRect.Contains(e.Location)) { pressedBtn = 1; Invalidate(); return; }
        if (rememberRowRect.Contains(e.Location)) { pressedBtn = 2; Invalidate(); return; }
        if (dismissBtnRect.Contains(e.Location)) { pressedBtn = 3; Invalidate(); return; }
        if (!cardRect.Contains(e.Location))
        {
            CloseOverlay(false, null);
            return;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        int prev = pressedBtn;
        pressedBtn = -1;
        Invalidate();
        if (prev == 0 && trayBtnRect.Contains(e.Location))
        {
            bool rem = rememberChoice;
            CloseOverlay(true, delegate { if (OnMinimizeToTray != null) OnMinimizeToTray(rem); });
            return;
        }
        if (prev == 1 && closeBtnRect.Contains(e.Location))
        {
            bool rem = rememberChoice;
            CloseOverlay(true, delegate { if (OnCloseApp != null) OnCloseApp(rem); });
            return;
        }
        if (prev == 2 && rememberRowRect.Contains(e.Location))
        {
            rememberChoice = !rememberChoice;
            Invalidate();
            return;
        }
        if (prev == 3 && dismissBtnRect.Contains(e.Location))
        {
            CloseOverlay(false, null);
            return;
        }
        base.OnMouseUp(e);
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeRects(0);
        bool ok = DescribeSlideModalGpu(cardRect, 12, 18, 152f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            settledBounds.Width.ToString(), "x", settledBounds.Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            M3Dialogs.ModalBg.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            hoverBtn.ToString(), "|", pressedBtn.ToString(), "|", rememberChoice ? "1" : "0");
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        ComputeRects(0);
        PaintCardContent(g, 1f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(152f * t));

        int yOff = (int)Math.Round((1f - t) * Dimensions.Dp(18));
        ComputeRects(yOff);
        PaintCardContent(g, t);
    }

    void PaintCardContent(Graphics g, float t)
    {
        RectangleF cardRf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        M3Dialogs.DrawModalSurface(g, cardRf, t, Dimensions.DpF(20f), true);

        int pad = Dimensions.Dp(16);
        int innerW = cardRect.Width - pad * 2;

        // Top header row: rounded music icon badge + Metrolist + dismiss X
        int badgeSz = Dimensions.Dp(22);
        RectangleF badgeRf = new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(10), badgeSz, badgeSz);
        float badgeRad = Dimensions.DpF(6f);
        using (SolidBrush bbg = new SolidBrush(Color.FromArgb(Theme.LightMode ? 24 : 28, Theme.Accent)))
            Gfx.FillRoundF(g, badgeRf, badgeRad, bbg);
        using (Pen bbp = new Pen(Color.FromArgb(Theme.LightMode ? 36 : 30, Theme.Accent), 1f))
            Gfx.DrawRoundBorderHalf(g, badgeRf, badgeRad, bbp);

        // Vector eighth-note glyph inside badge
        float nCx = badgeRf.X + badgeRf.Width * 0.5f;
        float nCy = badgeRf.Y + badgeRf.Height * 0.5f;
        using (Pen np = new Pen(Theme.Accent, Dimensions.DpF(1.35f)))
        using (SolidBrush nb = new SolidBrush(Theme.Accent))
        {
            np.StartCap = LineCap.Round;
            np.EndCap = LineCap.Round;
            np.LineJoin = LineJoin.Round;
            float headW = Dimensions.DpF(4.0f);
            float headH = Dimensions.DpF(3.0f);
            float headX = nCx - Dimensions.DpF(3.1f);
            float headY = nCy + Dimensions.DpF(1.3f);
            g.FillEllipse(nb, headX, headY, headW, headH);
            float stemX = headX + headW - Dimensions.DpF(0.5f);
            float topY = nCy - Dimensions.DpF(3.8f);
            g.DrawLine(np, stemX, headY + headH * 0.4f, stemX, topY);
            g.DrawLine(np, stemX, topY, stemX + Dimensions.DpF(3.5f), topY + Dimensions.DpF(1.8f));
        }

        int headerLeft = cardRect.X + pad + badgeSz + Dimensions.Dp(8);
        int headerW = Math.Max(40, dismissBtnRect.Left - Dimensions.Dp(8) - headerLeft);
        Txt.Draw(g, "Metrolist", Theme.TitleSmall, Theme.Text,
            new RectangleF(headerLeft, cardRect.Y + Dimensions.Dp(9), headerW, Dimensions.Dp(24)), 0);

        if (hoverBtn == 3 || pressedBtn == 3)
        {
            using (SolidBrush xb = new SolidBrush(Color.FromArgb(pressedBtn == 3 ? 30 : 18, Theme.Text)))
                Gfx.FillRoundF(g, new RectangleF(dismissBtnRect.X, dismissBtnRect.Y, dismissBtnRect.Width, dismissBtnRect.Height), Dimensions.DpF(6f), xb);
        }
        Color xCol = (hoverBtn == 3 || pressedBtn == 3) ? Theme.Text : Theme.Muted;
        float xCx = dismissBtnRect.X + dismissBtnRect.Width * 0.5f;
        float xCy = dismissBtnRect.Y + dismissBtnRect.Height * 0.5f;
        float xArm = Dimensions.DpF(3.4f);
        using (Pen xp = new Pen(xCol, Dimensions.DpF(1.35f)))
        {
            xp.StartCap = LineCap.Round;
            xp.EndCap = LineCap.Round;
            g.DrawLine(xp, xCx - xArm, xCy - xArm, xCx + xArm, xCy + xArm);
            g.DrawLine(xp, xCx + xArm, xCy - xArm, xCx - xArm, xCy + xArm);
        }

        // Subtle hairline divider below header
        float divY = cardRect.Y + Dimensions.DpF(41f);
        GraphicsState divSt = g.Save();
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using (Pen dp = new Pen(Color.FromArgb(Theme.LightMode ? 22 : 24, Theme.Text), 1f))
            g.DrawLine(dp, cardRect.X + pad, divY, cardRect.Right - pad, divY);
        g.Restore(divSt);

        // Left-aligned prompt heading and subtitle
        Txt.Draw(g, "Keep the app running?", Theme.HeadFont, Theme.Text,
            new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(50), innerW, Dimensions.Dp(22)), 0);

        using (SolidBrush mb = new SolidBrush(Theme.Muted))
        using (StringFormat sf = new StringFormat())
        {
            sf.Alignment = StringAlignment.Near;
            sf.Trimming = StringTrimming.Word;
            g.DrawString("You can minimize the player to the system tray and continue listening in the background.",
                Theme.Small, mb,
                new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(73), innerW, Dimensions.Dp(34)), sf);
        }

        float btnRad = Dimensions.DpF(8f);

        // Primary action: Minimize to tray
        RectangleF trayRf = new RectangleF(trayBtnRect.X, trayBtnRect.Y, trayBtnRect.Width, trayBtnRect.Height);
        using (SolidBrush tb = new SolidBrush(Theme.Accent))
            Gfx.FillRoundF(g, trayRf, btnRad, tb);
        if (pressedBtn == 0 || hoverBtn == 0)
        {
            using (SolidBrush ov = new SolidBrush(Color.FromArgb(pressedBtn == 0 ? 36 : 22, Theme.LightMode ? Color.Black : Color.White)))
                Gfx.FillRoundF(g, trayRf, btnRad, ov);
        }
        Txt.Draw(g, "Minimize to tray", Theme.BodyBold, Theme.OnAccent, trayRf, 1);

        // Secondary action: Exit application (subtle outlined surface button)
        RectangleF closeRf = new RectangleF(closeBtnRect.X, closeBtnRect.Y, closeBtnRect.Width, closeBtnRect.Height);
        Color secFill = Theme.LightMode ? Theme.SurfaceContainerLowest : Theme.SurfaceContainerHigh;
        using (SolidBrush sb = new SolidBrush(secFill))
            Gfx.FillRoundF(g, closeRf, btnRad, sb);
        if (pressedBtn == 1 || hoverBtn == 1)
        {
            using (SolidBrush ov = new SolidBrush(Color.FromArgb(pressedBtn == 1 ? 24 : 14, Theme.Text)))
                Gfx.FillRoundF(g, closeRf, btnRad, ov);
        }
        using (Pen sbp = new Pen(Color.FromArgb(Theme.LightMode ? 38 : 44, Theme.Text), 1f))
            Gfx.DrawRoundBorderHalf(g, closeRf, btnRad, sbp);
        Txt.Draw(g, "Exit application", Theme.BodyBold, Theme.Text, closeRf, 1);

        // Bottom-left Remember my choice checkbox
        RectangleF remRf = new RectangleF(rememberRowRect.X, rememberRowRect.Y, rememberRowRect.Width, rememberRowRect.Height);
        bool remHot = hoverBtn == 2 || pressedBtn == 2;
        string remText = "Remember my choice";
        float boxSz = Dimensions.DpF(13f);
        float boxGap = Dimensions.DpF(7f);
        float boxX = remRf.X;
        float boxY = remRf.Y + (remRf.Height - boxSz) * 0.5f;
        RectangleF boxRf = new RectangleF(boxX, boxY, boxSz, boxSz);
        float boxRad = Dimensions.DpF(3f);
        if (rememberChoice)
        {
            using (SolidBrush ab = new SolidBrush(Theme.Accent))
                Gfx.FillRoundF(g, boxRf, boxRad, ab);
            if (remHot)
            {
                using (SolidBrush ov = new SolidBrush(Color.FromArgb(pressedBtn == 2 ? 36 : 22, Theme.LightMode ? Color.Black : Color.White)))
                    Gfx.FillRoundF(g, boxRf, boxRad, ov);
            }
            using (Pen cp = new Pen(Theme.OnAccent, Dimensions.DpF(1.55f)))
            {
                cp.StartCap = LineCap.Round;
                cp.EndCap = LineCap.Round;
                cp.LineJoin = LineJoin.Round;
                g.DrawLines(cp, new PointF[]
                {
                    new PointF(boxRf.X + boxSz * 0.24f, boxRf.Y + boxSz * 0.52f),
                    new PointF(boxRf.X + boxSz * 0.44f, boxRf.Y + boxSz * 0.72f),
                    new PointF(boxRf.X + boxSz * 0.78f, boxRf.Y + boxSz * 0.30f)
                });
            }
        }
        else
        {
            Color boxBorderCol = remHot ? Theme.Text : Color.FromArgb(165, Theme.Muted);
            using (Pen op = new Pen(boxBorderCol, Dimensions.DpF(1.25f)))
                Gfx.DrawRoundBorderHalf(g, boxRf, boxRad, op);
        }
        float textX = boxX + boxSz + boxGap;
        float remTextW = Txt.Measure(remText, Theme.Small);
        Color remTextCol = (rememberChoice || remHot) ? Theme.Text : Theme.Muted;
        Txt.Draw(g, remText, Theme.Small, remTextCol,
            new RectangleF(textX, remRf.Y, Math.Max(remTextW + 8f, remRf.Right - textX), remRf.Height), 0);
    }
}
