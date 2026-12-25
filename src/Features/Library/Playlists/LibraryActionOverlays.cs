using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Threading;
using System.Windows.Forms;

class SensitiveBackupOverlay : SheetOverlayBase
{
    public Action OnConfirmed;

    const string WarningBody =
        "Backups contain your API keys, account credentials, authentication cookies, " +
        "session tokens, and other sensitive information. Anyone with this file can " +
        "access your accounts. Store it securely. Never share it.";

    readonly System.Windows.Forms.Timer countdownTimer;
    Rectangle cardRect, cancelRect, confirmRect;
    int countdown = 5;
    int hoverBtn = -1;

    public SensitiveBackupOverlay()
    {
        countdownTimer = new System.Windows.Forms.Timer();
        countdownTimer.Interval = 1000;
        countdownTimer.Tick += delegate
        {
            if (countdown > 0)
            {
                countdown--;
                Invalidate();
            }
            if (countdown <= 0) countdownTimer.Stop();
        };
    }

    public void ShowDialogOverlay(Control host)
    {
        CaptureHostBackdrop(host);
        countdown = 5;
        hoverBtn = -1;
        ComputeRects(0);
        countdownTimer.Stop();
        countdownTimer.Start();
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
        countdownTimer.Stop();
        AnimateSheetClose("dlg", 160, immediate, false, afterClose);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            countdownTimer.Stop();
            countdownTimer.Dispose();
            Anim.Cancel(Anim.K(this, "dlg"));
        }
        base.Dispose(disposing);
    }

    void ComputeRects()
    {
        ComputeRects(0);
    }

    void ComputeRects(int yOff)
    {
        int cardW = Math.Max(Dimensions.Dp(268), Math.Min(Math.Max(268, Width - Dimensions.Dp(40)), Dimensions.Dp(328)));
        int cardH = Dimensions.Dp(258);
        int x = (Width - cardW) / 2;
        int y = (Height - cardH) / 2 + yOff;
        int pad = Dimensions.Dp(24);
        cardRect = new Rectangle(x, y, cardW, cardH);

        int btnH = Dimensions.Dp(36);
        int btnY = cardRect.Bottom - btnH - Dimensions.Dp(18);
        int okW = (int)Math.Ceiling(Txt.Measure("Back up (5)", Theme.BodyBold)) + Dimensions.Dp(24);
        int cancelW = (int)Math.Ceiling(Txt.Measure("Cancel", Theme.BodyBold)) + Dimensions.Dp(24);
        confirmRect = new Rectangle(cardRect.Right - pad - okW + Dimensions.Dp(8), btnY, okW, btnH);
        cancelRect = new Rectangle(confirmRect.Left - cancelW - Dimensions.Dp(6), btnY, cancelW, btnH);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        int next = cancelRect.Contains(e.Location) ? 0
                 : (countdown <= 0 && confirmRect.Contains(e.Location) ? 1 : -1);
        Cursor = next >= 0 ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverBtn) { hoverBtn = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (cancelRect.Contains(e.Location)) { CloseOverlay(false, null); return; }
        if (countdown <= 0 && confirmRect.Contains(e.Location))
        {
            CloseOverlay(false, OnConfirmed);
            return;
        }
        if (!cardRect.Contains(e.Location)) CloseOverlay(false, null);
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeRects(0);
        bool ok = DescribeSlideModalGpu(cardRect, 12, 18, 145f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            settledBounds.Width.ToString(), "x", settledBounds.Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.SurfaceContainerHigh.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            countdown.ToString(), "|", hoverBtn.ToString());
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        ComputeRects(0);
        PaintWarningCard(g, 1f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(145f * t));

        int yOff = (int)Math.Round((1f - t) * Dimensions.Dp(18));
        ComputeRects(yOff);
        PaintWarningCard(g, t);
    }

    void PaintWarningCard(Graphics g, float t)
    {
        RectangleF cardRf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        M3Dialogs.DrawModalSurface(g, cardRf, t, true);

        int pad = Dimensions.Dp(24);
        Txt.Draw(g, "Sensitive backup", Theme.PxFont("Segoe UI Semibold", 17f), Theme.Text,
            new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(22), cardRect.Width - pad * 2, Dimensions.Dp(32)), 0);

        using (SolidBrush eb = new SolidBrush(Theme.Error))
        using (StringFormat sf = new StringFormat())
        {
            sf.Trimming = StringTrimming.Word;
            g.DrawString(WarningBody, Theme.Body, eb,
                new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(62), cardRect.Width - pad * 2, Dimensions.Dp(132)), sf);
        }

        if (hoverBtn == 0)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, Theme.Text)))
                Gfx.FillRoundF(g, new RectangleF(cancelRect.X, cancelRect.Y, cancelRect.Width, cancelRect.Height), cancelRect.Height * 0.5f, hb);
        }
        Txt.Draw(g, "Cancel", Theme.BodyBold, Theme.Text, cancelRect, 1);

        string okLabel = countdown > 0 ? ("Back up (" + countdown + ")") : "Back up";
        if (countdown <= 0 && hoverBtn == 1)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, Theme.Accent)))
                Gfx.FillRoundF(g, new RectangleF(confirmRect.X, confirmRect.Y, confirmRect.Width, confirmRect.Height), confirmRect.Height * 0.5f, hb);
        }
        Color okCol = countdown <= 0 ? Theme.Accent : Color.FromArgb(115, Theme.Muted);
        Txt.Draw(g, okLabel, Theme.BodyBold, okCol, confirmRect, 1);
    }
}

class SelectionMenuOverlay : Form
{
    const int WS_EX_LAYERED = 0x00080000;
    const int WS_EX_TOOLWINDOW = 0x00000080;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const int WM_MOUSEACTIVATE = 0x0021;
    const int MA_NOACTIVATE = 3;

    sealed class DismissFilter : IMessageFilter
    {
        readonly SelectionMenuOverlay menu;
        public DismissFilter(SelectionMenuOverlay m) { menu = m; }

        public bool PreFilterMessage(ref Message m)
        {
            if (menu == null || menu.IsDisposed || !menu.Visible || menu.closing) return false;
            if (m.Msg == 0x0100 && ((Keys)(int)m.WParam & Keys.KeyCode) == Keys.Escape)
            {
                menu.CloseOverlay(false);
                return true;
            }
            if (m.Msg == 0x020A)
            {
                Point scr = Control.MousePosition;
                if (menu.Bounds.Contains(scr))
                {
                    int delta = (short)((((long)m.WParam) >> 16) & 0xFFFF);
                    menu.HandleWheel(delta);
                    return true;
                }
                menu.CloseOverlay(false);
                return false;
            }
            if (m.Msg == 0x0201 || m.Msg == 0x0204 || m.Msg == 0x0207 || m.Msg == 0x00A1)
            {
                Point scr = Control.MousePosition;
                if (!menu.Bounds.Contains(scr))
                {
                    Rectangle anchorCopy = menu.anchorScreenRect;
                    bool consumeToggle = (m.Msg == 0x0201 && anchorCopy.Contains(scr));
                    menu.CloseOverlay(consumeToggle);
                    return consumeToggle;
                }
            }
            return false;
        }
    }

    Rectangle cardRect, anchorScreenRect;
    int settledScreenX, settledScreenY, surfaceW, surfaceH;
    bool openedAbove;
    string[] options = new string[0];
    int selectedIdx = 0;
    int hoverIdx = -1;
    int downIdx = -1;
    int scrollY = 0, scrollTarget = 0, maxScrollY = 0;
    readonly TouchScroller touchScroll = new TouchScroller();
    Action<int> onSelected;
    Rectangle[] rowRects = new Rectangle[0];
    Bitmap surfaceBmp;
    bool surfaceDirty = true;
    float menuAnim = 0f;
    bool closing = false;
    Form attachedOwner;
    DismissFilter dismissFilter;
    bool filterInstalled = false;

    public SelectionMenuOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        dismissFilter = new DismissFilter(this);
        HandleCreated += delegate { AppWindow.ApplyCaptureProtectionTo(this); };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEACTIVATE)
        {
            m.Result = (IntPtr)MA_NOACTIVATE;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    void OnOwnerStateChange(object sender, EventArgs e)
    {
        CloseOverlay(true);
    }

    void AttachHooks(Form ownerForm)
    {
        DetachHooks();
        if (ownerForm != null && !ownerForm.IsDisposed)
        {
            attachedOwner = ownerForm;
            attachedOwner.Move += OnOwnerStateChange;
            attachedOwner.Resize += OnOwnerStateChange;
            attachedOwner.Deactivate += OnOwnerStateChange;
        }
        if (!filterInstalled)
        {
            Application.AddMessageFilter(dismissFilter);
            filterInstalled = true;
        }
    }

    void DetachHooks()
    {
        if (filterInstalled)
        {
            try { Application.RemoveMessageFilter(dismissFilter); } catch { }
            filterInstalled = false;
        }
        if (attachedOwner != null)
        {
            try
            {
                attachedOwner.Move -= OnOwnerStateChange;
                attachedOwner.Resize -= OnOwnerStateChange;
                attachedOwner.Deactivate -= OnOwnerStateChange;
            }
            catch { }
            attachedOwner = null;
        }
    }

    void DisposeSurface()
    {
        if (surfaceBmp != null)
        {
            try { surfaceBmp.Dispose(); } catch { }
            surfaceBmp = null;
        }
        surfaceDirty = true;
    }

    public void ShowMenu(Control host, Rectangle anchorInHost, string[] opts, int selectedIndex, Action<int> callback)
    {
        if (IsDisposed || host == null || host.IsDisposed || !host.IsHandleCreated) return;
        DetachHooks();
        Anim.Cancel(Anim.K(this, "selmenu"));
        Anim.Cancel(Anim.K(this, "selscroll"));
        touchScroll.Cancel();
        closing = false;
        downIdx = -1;

        options = opts ?? new string[0];
        selectedIdx = Math.Max(0, Math.Min(options.Length - 1, selectedIndex));
        onSelected = callback;
        hoverIdx = -1;

        Form ownerForm = host.FindForm();
        Rectangle hostClientScr = new Rectangle(host.PointToScreen(Point.Empty), host.ClientSize);
        Rectangle anchorScr = new Rectangle(host.PointToScreen(anchorInHost.Location), anchorInHost.Size);
        anchorScreenRect = anchorScr;

        ComputeLayout(hostClientScr, anchorScr);
        Size = new Size(surfaceW, surfaceH);
        Location = new Point(settledScreenX, settledScreenY);

        if (ownerForm != null && !ownerForm.IsDisposed && Owner != ownerForm)
        {
            try { Owner = ownerForm; } catch { }
        }

        surfaceDirty = true;
        menuAnim = 0f;
        if (!Visible)
        {
            if (ownerForm != null && !ownerForm.IsDisposed && ownerForm.IsHandleCreated)
                Show(ownerForm);
            else
                Show();
        }
        RenderLayered(0f);
        AttachHooks(ownerForm);

        Anim.Run(Anim.K(this, "selmenu"), 0f, 1f, 150, Anim.OutQuart,
            delegate(float v)
            {
                if (IsDisposed) return;
                menuAnim = v;
                RenderLayered(v);
            },
            delegate
            {
                if (IsDisposed) return;
                menuAnim = 1f;
                RenderLayered(1f);
            });
    }

    public void CloseOverlay(bool immediate)
    {
        DetachHooks();
        Anim.Cancel(Anim.K(this, "selmenu"));
        Anim.Cancel(Anim.K(this, "selscroll"));
        touchScroll.Cancel();
        downIdx = -1;
        if (IsDisposed) return;
        if (immediate || !Visible)
        {
            closing = false;
            menuAnim = 0f;
            try { Hide(); } catch { }
            DisposeSurface();
            return;
        }
        closing = true;
        float start = Math.Max(0f, Math.Min(1f, menuAnim));
        Anim.Run(Anim.K(this, "selmenu"), start, 0f, 110, Anim.InOut,
            delegate(float v)
            {
                if (IsDisposed) return;
                menuAnim = v;
                RenderLayered(v);
            },
            delegate
            {
                if (IsDisposed) return;
                closing = false;
                menuAnim = 0f;
                try { Hide(); } catch { }
                DisposeSurface();
            });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Anim.Cancel(Anim.K(this, "selmenu"));
            Anim.Cancel(Anim.K(this, "selscroll"));
            touchScroll.Cancel();
            DetachHooks();
            DisposeSurface();
        }
        base.Dispose(disposing);
    }

    void ComputeLayout(Rectangle hostScr, Rectangle anchorScr)
    {
        int count = options != null ? options.Length : 0;
        if (rowRects == null || rowRects.Length != count) rowRects = new Rectangle[count];
        int maxW = 0;
        for (int i = 0; i < count; i++)
        {
            int w = (int)Math.Ceiling(Txt.Measure(options[i] ?? "", Theme.BodyBold));
            if (w > maxW) maxW = w;
        }
        int pad = Dimensions.Dp(8);
        int rowH = Dimensions.Dp(34);
        int rowGap = Dimensions.Dp(8);
        int shadowPad = Dimensions.Dp(12);
        int anchorGap = Dimensions.Dp(10);
        int margin = Dimensions.Dp(12);

        int maxAvailW = Math.Max(Dimensions.Dp(136), hostScr.Width - margin * 2);
        int cardW = Math.Min(maxAvailW, Math.Max(Dimensions.Dp(136), maxW + Dimensions.Dp(36)));
        int fullCardH = pad * 2 + Math.Max(1, count) * rowH + Math.Max(0, count - 1) * rowGap;

        int x;
        if (anchorScr.Width > 0)
        {
            bool alignRight = (anchorScr.Left + anchorScr.Right) > (hostScr.Left + hostScr.Right);
            x = alignRight ? (anchorScr.Right - cardW) : anchorScr.Left;
        }
        else
        {
            x = hostScr.Left + margin;
        }
        x = Math.Max(hostScr.Left + margin, Math.Min(Math.Max(hostScr.Left + margin, hostScr.Right - cardW - margin), x));

        Rectangle wa = Screen.FromRectangle(hostScr).WorkingArea;
        int bottomLimit = Math.Min(hostScr.Bottom - margin, wa.Bottom - margin);
        int topLimit = Math.Max(hostScr.Top + margin, wa.Top + margin);
        int minCardH = Math.Min(fullCardH, Dimensions.Dp(110));
        int capH = Math.Min(Dimensions.Dp(276), Math.Max(minCardH, bottomLimit - topLimit));
        int desiredH = Math.Min(fullCardH, capH);

        int cardH;
        int y;
        if (anchorScr.Height > 0)
        {
            int availBelow = Math.Max(0, bottomLimit - (anchorScr.Bottom + anchorGap));
            int availAbove = Math.Max(0, (anchorScr.Top - anchorGap) - topLimit);
            if (desiredH <= availBelow)
            {
                openedAbove = false;
                cardH = desiredH;
                y = anchorScr.Bottom + anchorGap;
            }
            else if (desiredH <= availAbove)
            {
                openedAbove = true;
                cardH = desiredH;
                y = anchorScr.Top - cardH - anchorGap;
            }
            else if (availAbove > availBelow)
            {
                openedAbove = true;
                cardH = Math.Max(minCardH, Math.Min(desiredH, availAbove));
                y = Math.Max(topLimit, anchorScr.Top - cardH - anchorGap);
            }
            else
            {
                openedAbove = false;
                cardH = Math.Max(minCardH, Math.Min(desiredH, availBelow));
                y = Math.Min(Math.Max(topLimit, bottomLimit - cardH), anchorScr.Bottom + anchorGap);
            }
        }
        else
        {
            cardH = desiredH;
            y = Math.Max(topLimit, hostScr.Top + (hostScr.Height - cardH) / 2);
            openedAbove = false;
        }

        maxScrollY = Math.Max(0, fullCardH - cardH);
        if (maxScrollY > 0 && selectedIdx >= 0 && selectedIdx < count)
        {
            int selMid = pad + selectedIdx * (rowH + rowGap) + rowH / 2;
            scrollY = Math.Max(0, Math.Min(maxScrollY, selMid - cardH / 2));
        }
        else
        {
            scrollY = 0;
        }
        scrollTarget = scrollY;

        settledScreenX = x - shadowPad;
        settledScreenY = y - shadowPad;
        surfaceW = cardW + shadowPad * 2;
        surfaceH = cardH + shadowPad * 2;
        cardRect = new Rectangle(shadowPad, shadowPad, cardW, cardH);
        for (int i = 0; i < count; i++)
            rowRects[i] = new Rectangle(cardRect.X + pad, cardRect.Y + pad + i * (rowH + rowGap), cardW - pad * 2, rowH);
    }

    int HitRow(Point pt)
    {
        if (!cardRect.Contains(pt)) return -1;
        Point cp = new Point(pt.X, pt.Y + scrollY);
        for (int i = 0; i < rowRects.Length; i++)
        {
            if (rowRects[i].Contains(cp)) return i;
        }
        return -1;
    }

    internal void HandleWheel(int delta)
    {
        if (IsDisposed || closing || maxScrollY <= 0) return;
        float step = -(delta / 120f) * Dimensions.DpF(56f);
        Anim.SmoothScroll(this, "selscroll", scrollY, ref scrollTarget, step, maxScrollY, 180, ApplyScrollY);
    }

    void ApplyScrollY(int v)
    {
        if (IsDisposed) return;
        scrollY = Math.Max(0, Math.Min(maxScrollY, v));
        hoverIdx = HitRow(PointToClient(Control.MousePosition));
        surfaceDirty = true;
        RenderLayered(menuAnim);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (closing) return;
        if (maxScrollY > 0 && touchScroll.Move(this, "selscroll", e, ref scrollY, ref scrollTarget, maxScrollY,
            delegate { downIdx = -1; hoverIdx = -1; },
            delegate { surfaceDirty = true; RenderLayered(menuAnim); }))
            return;
        int next = HitRow(e.Location);
        Cursor = next >= 0 ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverIdx)
        {
            hoverIdx = next;
            surfaceDirty = true;
            RenderLayered(menuAnim);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverIdx != -1)
        {
            hoverIdx = -1;
            surfaceDirty = true;
            RenderLayered(menuAnim);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || closing) return;
        downIdx = HitRow(e.Location);
        if (maxScrollY > 0)
        {
            touchScroll.Begin(this, "selscroll", e.Location, scrollY, maxScrollY);
            return;
        }
        if (downIdx >= 0)
        {
            int picked = downIdx;
            Action<int> cb = onSelected;
            CloseOverlay(true);
            if (cb != null) cb(picked);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (touchScroll.End(this, "selscroll", ref scrollY, ref scrollTarget, maxScrollY, ApplyScrollY))
        {
            downIdx = -1;
            return;
        }
        if (e.Button == MouseButtons.Left && !closing && maxScrollY > 0 && downIdx >= 0 && HitRow(e.Location) == downIdx)
        {
            int picked = downIdx;
            downIdx = -1;
            Action<int> cb = onSelected;
            CloseOverlay(true);
            if (cb != null) cb(picked);
            return;
        }
        downIdx = -1;
    }

    void RenderLayered(float t)
    {
        if (IsDisposed || !IsHandleCreated || surfaceW <= 0 || surfaceH <= 0) return;
        if (surfaceBmp == null || surfaceBmp.Width != surfaceW || surfaceBmp.Height != surfaceH || surfaceDirty)
        {
            if (surfaceBmp == null || surfaceBmp.Width != surfaceW || surfaceBmp.Height != surfaceH)
            {
                if (surfaceBmp != null) surfaceBmp.Dispose();
                surfaceBmp = new Bitmap(surfaceW, surfaceH, PixelFormat.Format32bppPArgb);
            }
            using (Graphics g = Graphics.FromImage(surfaceBmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                PaintSelectionCard(g);
            }
            surfaceDirty = false;
        }

        float clampedT = Math.Max(0f, Math.Min(1f, t));
        int yOff = (int)Math.Round((1f - clampedT) * (openedAbove ? Dimensions.Dp(8) : -Dimensions.Dp(8)));
        byte alpha = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(255f * clampedT)));
        Gfx.PushLayeredBitmap(Handle, surfaceBmp, settledScreenX, settledScreenY + yOff, alpha);
    }

    void PaintSelectionCard(Graphics g)
    {
        float rad = Dimensions.DpF(18f);
        float itemRad = Dimensions.DpF(10f);
        RectangleF rf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        for (int s = 2; s >= 1; s--)
        {
            float spread = s * 1.5f;
            float dy = s * 2.2f;
            int sa = s == 1 ? 46 : 24;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(sa, 0, 0, 0)))
                Gfx.FillRoundF(g, new RectangleF(rf.X - spread * 0.5f, rf.Y + dy, rf.Width + spread, rf.Height + spread * 0.4f), rad + spread * 0.5f, sh);
        }
        using (SolidBrush bg = new SolidBrush(Theme.SurfaceContainerHigh))
            Gfx.FillRoundF(g, rf, rad, bg);

        GraphicsState clipSt = g.Save();
        using (GraphicsPath clipGp = Gfx.RoundF(rf, rad))
            g.SetClip(clipGp, CombineMode.Intersect);

        int textLeftPad = Dimensions.Dp(12);
        for (int i = 0; i < options.Length && i < rowRects.Length; i++)
        {
            Rectangle rr = new Rectangle(rowRects[i].X, rowRects[i].Y - scrollY, rowRects[i].Width, rowRects[i].Height);
            if (rr.Bottom < cardRect.Top - rr.Height || rr.Top > cardRect.Bottom + rr.Height) continue;
            RectangleF rrf = new RectangleF(rr.X, rr.Y, rr.Width, rr.Height);
            bool sel = i == selectedIdx;
            bool hot = i == hoverIdx;
            if (sel)
            {
                Color pillFill = hot ? Theme.Hover(Theme.Accent, Theme.OnAccent, 0.10f) : Theme.Accent;
                using (SolidBrush sb = new SolidBrush(pillFill))
                    Gfx.FillRoundF(g, rrf, itemRad, sb);
                Txt.Draw(g, options[i] ?? "", Theme.BodyBold, Theme.OnAccent,
                    new RectangleF(rr.X + textLeftPad, rr.Y, Math.Max(20f, rr.Width - textLeftPad - Dimensions.Dp(10)), rr.Height), 0);
            }
            else
            {
                if (hot)
                {
                    Color hCol = M3Buttons.ApplyStateLayer(Color.Transparent, Theme.Text, 1f, 0f);
                    if (hCol.A > 0)
                    {
                        using (SolidBrush hb = new SolidBrush(hCol))
                            Gfx.FillRoundF(g, rrf, itemRad, hb);
                    }
                }
                Txt.Draw(g, options[i] ?? "", Theme.BodyMed, Theme.Text,
                    new RectangleF(rr.X + textLeftPad, rr.Y, Math.Max(20f, rr.Width - textLeftPad - Dimensions.Dp(10)), rr.Height), 0);
            }
        }

        if (maxScrollY > 0)
        {
            float fadeH = Dimensions.DpF(14f);
            Color cardBg = Theme.SurfaceContainerHigh;
            Color cardFade0 = Color.FromArgb(0, cardBg);
            if (scrollY > 1)
            {
                RectangleF topFade = new RectangleF(rf.X, rf.Y, rf.Width, fadeH);
                using (LinearGradientBrush lg = new LinearGradientBrush(topFade, cardBg, cardFade0, LinearGradientMode.Vertical))
                {
                    lg.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(lg, topFade);
                }
            }
            if (scrollY < maxScrollY - 1)
            {
                RectangleF botFade = new RectangleF(rf.X, rf.Bottom - fadeH, rf.Width, fadeH);
                using (LinearGradientBrush lg = new LinearGradientBrush(botFade, cardFade0, cardBg, LinearGradientMode.Vertical))
                {
                    lg.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(lg, botFade);
                }
            }

            float trackPad = Dimensions.DpF(8f);
            float trackH = Math.Max(16f, rf.Height - trackPad * 2f);
            float contentH = trackH + maxScrollY;
            float thumbH = Math.Max(Dimensions.DpF(24f), trackH * (trackH / contentH));
            float thumbY = rf.Y + trackPad + (maxScrollY > 0 ? ((trackH - thumbH) * (scrollY / (float)maxScrollY)) : 0f);
            float thumbW = Dimensions.DpF(3f);
            RectangleF thumbR = new RectangleF(rf.Right - Dimensions.DpF(5f), thumbY, thumbW, thumbH);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(88, Theme.Muted)))
                Gfx.FillRoundF(g, thumbR, thumbW * 0.5f, tb);
        }

        g.Restore(clipSt);

        using (Pen bd = new Pen(Color.FromArgb(68, Theme.OutlineVariant), 1f))
        using (GraphicsPath gp = Gfx.RoundF(rf, rad))
            g.DrawPath(bd, gp);
    }
}
