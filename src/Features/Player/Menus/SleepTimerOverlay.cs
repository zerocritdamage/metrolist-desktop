using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

// Universal in-app Sleep Timer modal (opens directly over Player, Queue, or any screen).
sealed class SleepTimerOverlay : SheetOverlayBase
{
    public string SleepTimerLabel = "";
    public int SleepDefaultMinutes = 15;
    public bool SleepStopWhenTimerEndsDefault = false;
    public bool SleepFadeOutDefault = false;
    public Action<int, bool, bool, bool, bool> SleepTimerCommitted;

    int sleepHours = 0, sleepMinutes = 15;
    bool sleepAdvExpanded = true;
    bool sleepStopWhenTimerEnds = false;
    bool sleepFadeOut = false;
    bool sleepSetDefault = false;
    int sleepFocusedField = 0; // 0 = hour, 1 = minute
    int hoverModalBtn = -1;

    Rectangle modalCardRect;
    Rectangle sleepHourUpRect, sleepHourDownRect, sleepMinUpRect, sleepMinDownRect;
    Rectangle sleepEndSongBtnRect, sleepAdvHeaderRect, sleepChkStopEndRect, sleepChkFadeRect, sleepChkDefaultRect;
    Rectangle sleepResetBtnRect, sleepCancelBtnRect, sleepOkBtnRect;
    Rectangle sleepCancelTimerBtnRect, sleepActiveCloseBtnRect;

    static Font DialogTitleFont { get { return Theme.PxFont("Segoe UI Semibold", 17f, FontStyle.Bold); } }
    static Font ClockNumFont { get { return Theme.PxFont("Segoe UI Semibold", 24f, FontStyle.Bold); } }
    static Font SheetItemTitleFont { get { return Theme.PxFont("Segoe UI Semibold", 10.5f, FontStyle.Regular); } }
    static Font SheetItemSubFont { get { return Theme.PxFont("Segoe UI", 9.0f, FontStyle.Regular); } }

    public void ShowDialogOverlay(Control host)
    {
        if (Visible && !closing)
        {
            BringToFront();
            Focus();
            return;
        }
        CaptureHostBackdrop(host);
        int mins = SleepDefaultMinutes > 0 ? SleepDefaultMinutes : 15;
        sleepHours = Math.Min(23, mins / 60);
        sleepMinutes = mins % 60;
        sleepStopWhenTimerEnds = SleepStopWhenTimerEndsDefault;
        sleepFadeOut = SleepFadeOutDefault;
        sleepSetDefault = false;
        sleepFocusedField = 0;
        hoverModalBtn = -1;
        ComputeCardRect(0);
        AnimateSheetOpen("dlg", 0f, 180, null);
    }

    public override void CloseOverlay()
    {
        AnimateSheetClose("dlg", 140, false, false, null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Anim.Cancel(Anim.K(this, "dlg"));
        base.Dispose(disposing);
    }

    void ComputeCardRect(int yOff)
    {
        int cardW = Math.Min(Dimensions.Dp(336), Math.Max(220, Width - Dimensions.Dp(32)));
        bool hasActiveTimer = !string.IsNullOrEmpty(SleepTimerLabel);
        int cardH = hasActiveTimer ? Dimensions.Dp(230) : Dimensions.Dp(sleepAdvExpanded ? 416 : 318);
        modalCardRect = new Rectangle((Width - cardW) / 2, Math.Max(Dimensions.Dp(12), (Height - cardH) / 2 + yOff), cardW, cardH);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeCardRect(0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        int hm = -1;
        if (!string.IsNullOrEmpty(SleepTimerLabel))
        {
            if (sleepCancelTimerBtnRect.Contains(e.Location)) hm = 13;
            else if (sleepActiveCloseBtnRect.Contains(e.Location)) hm = 14;
        }
        else
        {
            if (sleepHourUpRect.Contains(e.Location)) hm = 1;
            else if (sleepHourDownRect.Contains(e.Location)) hm = 2;
            else if (sleepMinUpRect.Contains(e.Location)) hm = 3;
            else if (sleepMinDownRect.Contains(e.Location)) hm = 4;
            else if (sleepEndSongBtnRect.Contains(e.Location)) hm = 5;
            else if (sleepAdvHeaderRect.Contains(e.Location)) hm = 6;
            else if (sleepAdvExpanded && sleepChkStopEndRect.Contains(e.Location)) hm = 7;
            else if (sleepAdvExpanded && sleepChkFadeRect.Contains(e.Location)) hm = 8;
            else if (sleepChkDefaultRect.Contains(e.Location)) hm = 9;
            else if (sleepResetBtnRect.Contains(e.Location)) hm = 10;
            else if (sleepCancelBtnRect.Contains(e.Location)) hm = 11;
            else if (sleepOkBtnRect.Contains(e.Location)) hm = 12;
        }
        if (hm != hoverModalBtn) { hoverModalBtn = hm; Invalidate(); }
        Cursor = hm > 0 ? AppCursors.Hand : AppCursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Cursor = AppCursors.Default;
        if (hoverModalBtn != -1) { hoverModalBtn = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    void EmitCommit(int mins, bool endOfTrack)
    {
        if (SleepTimerCommitted != null)
            SleepTimerCommitted(mins, endOfTrack, sleepStopWhenTimerEnds, sleepFadeOut, sleepSetDefault);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (!modalCardRect.Contains(e.Location)) { CloseOverlay(); return; }
        if (!string.IsNullOrEmpty(SleepTimerLabel))
        {
            if (sleepCancelTimerBtnRect.Contains(e.Location))
            {
                EmitCommit(0, false);
                CloseOverlay();
                return;
            }
            if (sleepActiveCloseBtnRect.Contains(e.Location)) { CloseOverlay(); return; }
            return;
        }
        if (sleepHourUpRect.Contains(e.Location)) { sleepFocusedField = 0; sleepHours = (sleepHours + 1) % 24; Invalidate(); return; }
        if (sleepHourDownRect.Contains(e.Location)) { sleepFocusedField = 0; sleepHours = (sleepHours + 23) % 24; Invalidate(); return; }
        if (sleepMinUpRect.Contains(e.Location))
        {
            sleepFocusedField = 1;
            sleepMinutes += 5;
            if (sleepMinutes >= 60) { sleepMinutes -= 60; sleepHours = (sleepHours + 1) % 24; }
            Invalidate();
            return;
        }
        if (sleepMinDownRect.Contains(e.Location))
        {
            sleepFocusedField = 1;
            sleepMinutes -= 5;
            if (sleepMinutes < 0) { sleepMinutes += 60; sleepHours = (sleepHours + 23) % 24; }
            Invalidate();
            return;
        }
        if (sleepEndSongBtnRect.Contains(e.Location))
        {
            EmitCommit(0, true);
            CloseOverlay();
            return;
        }
        if (sleepAdvHeaderRect.Contains(e.Location)) { sleepAdvExpanded = !sleepAdvExpanded; ComputeCardRect(0); Invalidate(); return; }
        if (sleepAdvExpanded && sleepChkStopEndRect.Contains(e.Location)) { sleepStopWhenTimerEnds = !sleepStopWhenTimerEnds; Invalidate(); return; }
        if (sleepAdvExpanded && sleepChkFadeRect.Contains(e.Location)) { sleepFadeOut = !sleepFadeOut; Invalidate(); return; }
        if (sleepChkDefaultRect.Contains(e.Location)) { sleepSetDefault = !sleepSetDefault; Invalidate(); return; }
        if (sleepResetBtnRect.Contains(e.Location))
        {
            sleepHours = 0;
            sleepMinutes = 0;
            EmitCommit(0, false);
            CloseOverlay();
            return;
        }
        if (sleepCancelBtnRect.Contains(e.Location)) { CloseOverlay(); return; }
        if (sleepOkBtnRect.Contains(e.Location))
        {
            int totalM = Math.Max(0, sleepHours * 60 + sleepMinutes);
            if (sleepSetDefault) SleepDefaultMinutes = Math.Max(1, totalM);
            EmitCommit(totalM, false);
            CloseOverlay();
            return;
        }
        base.OnMouseDown(e);
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeCardRect(0);
        bool ok = DescribeSlideModalGpu(modalCardRect, 8, 18, 170f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            settledBounds.Width.ToString(), "x", settledBounds.Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            M3Dialogs.ModalBg.ToArgb().ToString(), "|", Theme.SurfaceContainerHighest.ToArgb().ToString(), "|",
            Theme.Accent.ToArgb().ToString(), "|", Theme.PrimaryContainer.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            SleepTimerLabel ?? "", "|", hoverModalBtn.ToString(), "|",
            sleepHours.ToString(), ":", sleepMinutes.ToString(), "|",
            sleepAdvExpanded ? "1" : "0", sleepStopWhenTimerEnds ? "1" : "0",
            sleepFadeOut ? "1" : "0", sleepSetDefault ? "1" : "0", sleepFocusedField.ToString());
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        ComputeCardRect(0);
        PaintModalContent(g);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(170f * t));

        int yOff = (int)Math.Round((1f - t) * Dimensions.Dp(18));
        ComputeCardRect(yOff);
        PaintModalContent(g);
    }

    void PaintModalContent(Graphics g)
    {
        Color cardBg = M3Dialogs.ModalBg;
        Color cardHi = Theme.SurfaceContainerHighest;
        Color sec = Theme.SecondaryContainer;
        Color onSec = Theme.OnSecondaryContainer;
        Color acc = Theme.Accent;
        Color onAcc = Theme.OnAccent;
        Color txt = Theme.Text;
        Color muted = Theme.Muted;
        Color outline = Theme.Border;

        int cardW = modalCardRect.Width;
        bool hasActiveTimer = !string.IsNullOrEmpty(SleepTimerLabel);

        using (GraphicsPath cp = Gfx.Round(modalCardRect, Dimensions.Dp(28)))
        using (SolidBrush cb = new SolidBrush(cardBg))
            g.FillPath(cb, cp);

        int y = modalCardRect.Y + Dimensions.Dp(20);
        int icoTop = Dimensions.Dp(22);
        Ico.Draw(g, IK.Bedtime, new RectangleF(modalCardRect.X + (cardW - icoTop) / 2f, y, icoTop, icoTop), muted);
        y += Dimensions.Dp(26);
        Txt.Draw(g, "Sleep timer", DialogTitleFont, txt, new RectangleF(modalCardRect.X, y, cardW, Dimensions.Dp(26)), 1);

        if (hasActiveTimer)
        {
            sleepHourUpRect = sleepHourDownRect = sleepMinUpRect = sleepMinDownRect = Rectangle.Empty;
            sleepEndSongBtnRect = sleepAdvHeaderRect = sleepChkStopEndRect = sleepChkFadeRect = sleepChkDefaultRect = Rectangle.Empty;
            sleepResetBtnRect = sleepCancelBtnRect = sleepOkBtnRect = Rectangle.Empty;

            y += Dimensions.Dp(36);
            Txt.Draw(g, SleepTimerLabel, ClockNumFont, acc, new RectangleF(modalCardRect.X + Dimensions.Dp(20), y, cardW - Dimensions.Dp(40), Dimensions.Dp(44)), 1);
            int actW = cardW - Dimensions.Dp(44);
            int actH = Dimensions.Dp(42);
            sleepCancelTimerBtnRect = new Rectangle(modalCardRect.X + Dimensions.Dp(22), y + Dimensions.Dp(54), actW, actH);
            M3Buttons.DrawButton(g, sleepCancelTimerBtnRect, "Cancel timer", Theme.SmallBold, null, false,
                sec, onSec, Color.Transparent, -1f, 0f, hoverModalBtn == 13 ? 1f : 0f, 0f, true, false);

            int clsH = Dimensions.Dp(32);
            sleepActiveCloseBtnRect = new Rectangle(modalCardRect.X + (cardW - Dimensions.Dp(90)) / 2, modalCardRect.Bottom - clsH - Dimensions.Dp(14), Dimensions.Dp(90), clsH);
            M3Buttons.DrawButton(g, sleepActiveCloseBtnRect, "Close", Theme.SmallBold, null, false,
                Color.Transparent, acc, outline, -1f, 0f, hoverModalBtn == 14 ? 1f : 0f, 0f, true, false);
            return;
        }

        sleepCancelTimerBtnRect = Rectangle.Empty;
        sleepActiveCloseBtnRect = Rectangle.Empty;
        y += Dimensions.Dp(32);

        int boxW = Dimensions.Dp(74), boxH = Dimensions.Dp(56), colonW = Dimensions.Dp(20);
        int clockTotalW = boxW * 2 + colonW;
        int clockX = modalCardRect.X + (cardW - clockTotalW) / 2;
        Rectangle hourBox = new Rectangle(clockX, y, boxW, boxH);
        Rectangle minBox = new Rectangle(clockX + boxW + colonW, y, boxW, boxH);
        int boxRad = Dimensions.Dp(20);
        bool hFoc = sleepFocusedField == 0;
        bool mFoc = sleepFocusedField == 1;

        using (GraphicsPath hp = Gfx.Round(hourBox, boxRad))
        using (SolidBrush hb = new SolidBrush(hFoc ? Theme.PrimaryContainer : cardHi))
        {
            g.FillPath(hb, hp);
            if (hFoc)
            {
                using (Pen fp = new Pen(acc, 1.5f)) g.DrawPath(fp, hp);
            }
        }
        using (GraphicsPath mp = Gfx.Round(minBox, boxRad))
        using (SolidBrush mb = new SolidBrush(mFoc ? Theme.PrimaryContainer : cardHi))
        {
            g.FillPath(mb, mp);
            if (mFoc)
            {
                using (Pen fp = new Pen(acc, 1.5f)) g.DrawPath(fp, mp);
            }
        }

        Txt.Draw(g, sleepHours.ToString("00", CultureInfo.InvariantCulture), ClockNumFont,
                 hFoc ? Theme.OnPrimaryContainer : txt, hourBox, 1);
        Txt.Draw(g, ":", ClockNumFont, txt, new RectangleF(clockX + boxW, y - 2, colonW, boxH), 1);
        Txt.Draw(g, sleepMinutes.ToString("00", CultureInfo.InvariantCulture), ClockNumFont,
                 mFoc ? Theme.OnPrimaryContainer : txt, minBox, 1);

        sleepHourUpRect = new Rectangle(hourBox.X, hourBox.Y, hourBox.Width, boxH / 2);
        sleepHourDownRect = new Rectangle(hourBox.X, hourBox.Y + boxH / 2, hourBox.Width, boxH / 2);
        sleepMinUpRect = new Rectangle(minBox.X, minBox.Y, minBox.Width, boxH / 2);
        sleepMinDownRect = new Rectangle(minBox.X, minBox.Y + boxH / 2, minBox.Width, boxH / 2);

        y += boxH + Dimensions.Dp(4);
        Txt.Draw(g, "Hour", SheetItemSubFont, muted, new RectangleF(hourBox.X, y, boxW, Dimensions.Dp(16)), 0);
        Txt.Draw(g, "Minute", SheetItemSubFont, muted, new RectangleF(minBox.X, y, boxW, Dimensions.Dp(16)), 2);
        y += Dimensions.Dp(22);

        int eosW = cardW - Dimensions.Dp(40), eosH = Dimensions.Dp(40);
        sleepEndSongBtnRect = new Rectangle(modalCardRect.X + Dimensions.Dp(20), y, eosW, eosH);
        M3Buttons.DrawButton(g, sleepEndSongBtnRect, "End of song", Theme.SmallBold, null, false,
            sec, onSec, Color.Transparent, -1f, 0f, hoverModalBtn == 5 ? 1f : 0f, 0f, true, false);
        y += eosH + Dimensions.Dp(10);

        int advMargin = Dimensions.Dp(20);
        int advW = cardW - advMargin * 2;
        int advHdrH = Dimensions.Dp(38);
        int segRowH = Dimensions.Dp(30);
        int advH = sleepAdvExpanded ? (advHdrH + segRowH * 2 + Dimensions.Dp(10)) : advHdrH;
        Rectangle advCard = new Rectangle(modalCardRect.X + advMargin, y, advW, advH);
        using (GraphicsPath ap = Gfx.Round(advCard, Dimensions.Dp(16)))
        using (SolidBrush ab = new SolidBrush(cardHi))
            g.FillPath(ab, ap);

        sleepAdvHeaderRect = new Rectangle(advCard.X, advCard.Y, advCard.Width, advHdrH);
        Txt.Draw(g, "Advanced options", SheetItemTitleFont, txt, new RectangleF(advCard.X + Dimensions.Dp(14), advCard.Y + Dimensions.Dp(7), advCard.Width - Dimensions.Dp(48), Dimensions.Dp(24)), 0);
        int chvBtnSz = Dimensions.Dp(28);
        Rectangle chvR = new Rectangle(advCard.Right - chvBtnSz - Dimensions.Dp(8), advCard.Y + (advHdrH - chvBtnSz) / 2, chvBtnSz, chvBtnSz);
        using (SolidBrush cb2 = new SolidBrush(sec))
            g.FillEllipse(cb2, chvR);
        float chevSz = Dimensions.DpF(16f);
        Ico.Draw(g, sleepAdvExpanded ? IK.ChevronUp : IK.Down, new RectangleF(chvR.X + (chvBtnSz - chevSz) * 0.5f, chvR.Y + (chvBtnSz - chevSz) * 0.5f, chevSz, chevSz), onSec);

        if (sleepAdvExpanded)
        {
            Color rowFill = Theme.SurfaceContainerLowest;
            int ry = advCard.Y + advHdrH + Dimensions.Dp(2);
            sleepChkStopEndRect = new Rectangle(advCard.X + Dimensions.Dp(8), ry, advW - Dimensions.Dp(16), segRowH);
            M3Cards.DrawSegmentedItem(g, sleepChkStopEndRect, true, false, Dimensions.DpF(20f), Dimensions.DpF(5f), rowFill, 0f);
            DrawCheckboxRow(g, sleepChkStopEndRect, "Stop timer at end of song", sleepStopWhenTimerEnds, acc, onAcc, txt, muted);
            ry += segRowH + 2;
            sleepChkFadeRect = new Rectangle(advCard.X + Dimensions.Dp(8), ry, advW - Dimensions.Dp(16), segRowH);
            M3Cards.DrawSegmentedItem(g, sleepChkFadeRect, false, true, Dimensions.DpF(20f), Dimensions.DpF(5f), rowFill, 0f);
            DrawCheckboxRow(g, sleepChkFadeRect, "Fade out in final minute", sleepFadeOut, acc, onAcc, txt, muted);
        }
        else
        {
            sleepChkStopEndRect = Rectangle.Empty;
            sleepChkFadeRect = Rectangle.Empty;
        }
        y += advH + Dimensions.Dp(8);

        int defH = Dimensions.Dp(36);
        sleepChkDefaultRect = new Rectangle(modalCardRect.X + advMargin, y, advW, defH);
        using (GraphicsPath dp = Gfx.Round(sleepChkDefaultRect, Dimensions.Dp(18)))
        using (SolidBrush db = new SolidBrush(sleepSetDefault ? Theme.PrimaryContainer : (hoverModalBtn == 9 ? Theme.Hover(cardHi, txt, 0.08f) : cardHi)))
            g.FillPath(db, dp);
        DrawCheckboxRow(g, sleepChkDefaultRect, "Set as default", sleepSetDefault, acc, onAcc, sleepSetDefault ? Theme.OnPrimaryContainer : txt, muted);

        int botY = modalCardRect.Bottom - Dimensions.Dp(46);
        int btnH = Dimensions.Dp(32);
        sleepResetBtnRect = new Rectangle(modalCardRect.X + Dimensions.Dp(18), botY, Dimensions.Dp(62), btnH);
        sleepCancelBtnRect = new Rectangle(modalCardRect.Right - Dimensions.Dp(148), botY, Dimensions.Dp(66), btnH);
        sleepOkBtnRect = new Rectangle(modalCardRect.Right - Dimensions.Dp(74), botY, Dimensions.Dp(56), btnH);

        M3Buttons.DrawButton(g, sleepResetBtnRect, "Reset", Theme.SmallBold, null, false,
            Color.Transparent, acc, outline, -1f, 0f, hoverModalBtn == 10 ? 1f : 0f, 0f, true, false);
        M3Buttons.DrawButton(g, sleepCancelBtnRect, "Cancel", Theme.SmallBold, null, false,
            Color.Transparent, acc, outline, -1f, 0f, hoverModalBtn == 11 ? 1f : 0f, 0f, true, false);
        M3Buttons.DrawButton(g, sleepOkBtnRect, "OK", Theme.SmallBold, null, false,
            acc, onAcc, Color.Transparent, -1f, 0f, hoverModalBtn == 12 ? 1f : 0f, 0f, true, false);
    }

    static void DrawCheckboxRow(Graphics g, Rectangle r, string label, bool checkedVal, Color acc, Color onAcc, Color txt, Color muted)
    {
        int sz = Dimensions.Dp(16);
        Rectangle chk = new Rectangle(r.X + Dimensions.Dp(4), r.Y + (r.Height - sz) / 2, sz, sz);
        using (GraphicsPath cp = Gfx.Round(chk, Dimensions.Dp(4)))
        {
            if (checkedVal)
            {
                using (SolidBrush b = new SolidBrush(acc)) g.FillPath(b, cp);
                Ico.Draw(g, IK.Check, new RectangleF(chk.X + 2, chk.Y + 2, Math.Max(6, sz - 4), Math.Max(6, sz - 4)), onAcc);
            }
            else
            {
                using (Pen p = new Pen(muted, 1.3f)) g.DrawPath(p, cp);
            }
        }
        Txt.Draw(g, label, SheetItemSubFont, txt, new RectangleF(chk.Right + Dimensions.Dp(8), r.Y + Dimensions.Dp(3), r.Width - sz - Dimensions.Dp(14), r.Height - Dimensions.Dp(4)), 0);
    }
}
