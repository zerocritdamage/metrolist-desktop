using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Material 3 Dialog tokens, in-app modal surfaces, and WinForms modal base class
// Specs: 28dp container radius, 24dp padding, 8dp action spacing, SurfaceContainerHigh/Low roles.
static class M3Dialogs
{
    public static float CornerRadiusPx { get { return Dimensions.DpF(28f); } }
    public static int PaddingPx { get { return Dimensions.Dp(24f); } }
    public static int ActionSpacingPx { get { return Dimensions.Dp(8f); } }
    public static Color WindowBg { get { return Theme.SurfaceContainerLow; } }
    public static Color ModalBg { get { return Theme.SurfaceContainerHigh; } }

    public static void DrawModalSurface(Graphics g, RectangleF bounds, float animAlpha, bool drawBorder)
    {
        DrawModalSurface(g, bounds, animAlpha, CornerRadiusPx, drawBorder);
    }

    public static void DrawModalSurface(Graphics g, RectangleF bounds, float animAlpha, float cornerRadiusPx, bool drawBorder)
    {
        if (g == null || bounds.Width <= 2f || bounds.Height <= 2f) return;
        float alpha = animAlpha < 0f ? 0f : (animAlpha > 1f ? 1f : animAlpha);
        float rad = Math.Max(0f, cornerRadiusPx);

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        if (alpha > 0.01f)
        {
            int shAlpha = (int)Math.Round(56f * alpha);
            RectangleF shRect = new RectangleF(bounds.X, bounds.Y + Dimensions.DpF(5f), bounds.Width, bounds.Height);
            using (SolidBrush shb = new SolidBrush(Color.FromArgb(shAlpha, 0, 0, 0)))
                Gfx.FillRoundF(g, shRect, rad, shb);
        }

        using (SolidBrush cb = new SolidBrush(ModalBg))
            Gfx.FillRoundF(g, bounds, rad, cb);

        if (drawBorder)
        {
            Color borderCol = Color.FromArgb(Theme.LightMode ? 36 : 55, Theme.OutlineVariant);
            RectangleF strokeR = new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, Math.Max(1f, bounds.Width - 1f), Math.Max(1f, bounds.Height - 1f));
            using (GraphicsPath gp = Gfx.RoundF(strokeR, Math.Max(0f, rad - 0.5f)))
            using (Pen bp = new Pen(borderCol, 1f))
                g.DrawPath(bp, gp);
        }

        g.Restore(st);
    }

    public static FlatBtn CreateButton(string text, M3ButtonStyle style, Color backdrop, int x, int y, int w, int h)
    {
        M3ButtonColors c = M3ButtonColors.Resolve(style);
        FlatBtn b = new FlatBtn();
        b.Text = text ?? "";
        b.Style = style;
        b.Fill = c.Container;
        b.FillHover = M3Buttons.ApplyStateLayer(c.Container, c.Content, 1f, 0f);
        b.TextColor = c.Content;
        b.Backdrop = backdrop;
        b.SetBounds(x, y, w, h);
        return b;
    }

    public static FlatBtn CreateButton(string text, Color fill, Color textColor, Color backdrop, int x, int y, int w, int h)
    {
        FlatBtn b = new FlatBtn();
        b.Text = text ?? "";
        b.Style = null;
        b.Fill = fill;
        b.FillHover = Theme.Hover(fill, textColor, 0.12f);
        b.TextColor = textColor;
        b.Backdrop = backdrop;
        b.SetBounds(x, y, w, h);
        return b;
    }

    internal static AppWindow ResolveAppWindow(IWin32Window owner)
    {
        AppWindow aw = owner as AppWindow;
        if (aw != null)
            return (!aw.IsDisposed && aw.IsHandleCreated && aw.Visible) ? aw : null;

        Control c = owner as Control;
        if (c == null && owner != null && owner.Handle != IntPtr.Zero)
            c = Control.FromHandle(owner.Handle);

        while (c != null)
        {
            aw = c as AppWindow;
            if (aw != null)
                return (!aw.IsDisposed && aw.IsHandleCreated && aw.Visible) ? aw : null;
            Form f = c.FindForm();
            aw = f as AppWindow;
            if (aw != null)
                return (!aw.IsDisposed && aw.IsHandleCreated && aw.Visible) ? aw : null;
            c = c.Parent;
        }
        return null;
    }
}

sealed class M3ModalHostOverlay : SheetOverlayBase
{
    static readonly List<M3ModalHostOverlay> activeModals = new List<M3ModalHostOverlay>();

    readonly AppWindow ownerHost;
    readonly M3DialogForm content;
    readonly bool showHeaderClose;
    Bitmap contentSnap;
    Rectangle cardRect, closeRect;
    bool hoverClose;
    bool pressClose, pressOutside;
    bool finished;
    bool dismissing;
    int dismissStartTick;
    DialogResult result = DialogResult.Cancel;

    static Font HeaderFont { get { return Theme.PxFont("Segoe UI Semibold", 15.5f, FontStyle.Bold); } }
    int HeaderH { get { return Dimensions.Dp(48); } }
    int SidePad { get { return Dimensions.Dp(6); } }
    int BottomPad { get { return Dimensions.Dp(12); } }

    public bool Finished { get { return finished; } }
    public bool IsDismissing { get { return dismissing && !finished; } }
    public DialogResult Result { get { return result; } }

    internal static void LayoutActiveInHost(AppWindow host, int w, int h)
    {
        if (host == null || activeModals.Count == 0) return;
        for (int i = 0; i < activeModals.Count; i++)
        {
            M3ModalHostOverlay m = activeModals[i];
            if (m != null && !m.IsDisposed && m.ownerHost == host && m.Visible)
            {
                m.SetBounds(0, 0, w, h);
                m.BringToFront();
            }
        }
    }

    internal void DetachFromActiveModals()
    {
        activeModals.Remove(this);
    }

    static bool HasCancelOrCloseButton(Control root)
    {
        if (root == null) return false;
        for (int i = 0; i < root.Controls.Count; i++)
        {
            Control ch = root.Controls[i];
            if (ch == null) continue;
            FlatBtn fb = ch as FlatBtn;
            if (fb != null)
            {
                string txt = (fb.Text ?? "").Trim();
                if (string.Equals(txt, "Cancel", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(txt, "Close", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            if (ch.Controls.Count > 0 && HasCancelOrCloseButton(ch))
                return true;
        }
        return false;
    }

    public M3ModalHostOverlay(AppWindow host, M3DialogForm dlg)
    {
        ownerHost = host;
        content = dlg;
        Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        if (content != null)
        {
            Color oldBg = M3Dialogs.WindowBg;
            Color newBg = M3Dialogs.ModalBg;
            content.TopLevel = false;
            content.FormBorderStyle = FormBorderStyle.None;
            content.BackColor = newBg;
            for (int i = 0; i < content.Controls.Count; i++)
            {
                Control ch = content.Controls[i];
                if (ch == null) continue;
                if (ch.BackColor == oldBg) ch.BackColor = newBg;
                FlatBtn fb = ch as FlatBtn;
                if (fb != null && fb.Backdrop == oldBg) fb.Backdrop = newBg;
            }
            content.Visible = false;
            Controls.Add(content);
        }
        bool? closeOv = content != null ? content.ShowHeaderCloseOverride : null;
        showHeaderClose = closeOv.HasValue ? closeOv.Value : (content == null || !HasCancelOrCloseButton(content));
    }

    void ComputeRects(int yOff)
    {
        int innerW = content != null ? Math.Max(140, content.ClientSize.Width) : Dimensions.Dp(320);
        int innerH = content != null ? Math.Max(60, content.ClientSize.Height) : Dimensions.Dp(140);
        int sp = SidePad;
        int hh = HeaderH;
        int bp = BottomPad;
        int cardW = Math.Max(Dimensions.Dp(160), Math.Min(Width - Dimensions.Dp(16), innerW + sp * 2));
        int cardH = Math.Max(Dimensions.Dp(100), Math.Min(Height - Dimensions.Dp(20), hh + innerH + bp));
        int cx = (Width - cardW) / 2;
        int cy = Math.Max(Dimensions.Dp(10), (Height - cardH) / 2) + yOff;
        cardRect = new Rectangle(cx, cy, cardW, cardH);

        int cSz = Dimensions.Dp(32);
        closeRect = showHeaderClose
            ? new Rectangle(cardRect.Right - Dimensions.Dp(12) - cSz, cardRect.Y + (hh - cSz) / 2, cSz, cSz)
            : Rectangle.Empty;
        if (content != null && !content.IsDisposed)
        {
            Rectangle target = new Rectangle(cardRect.X + sp, cardRect.Y + hh, Math.Max(120, cardW - sp * 2), Math.Max(60, cardH - hh - bp));
            if (content.Bounds != target) content.Bounds = target;
        }
    }

    void DisposeContentSnap()
    {
        if (contentSnap != null)
        {
            contentSnap.Dispose();
            contentSnap = null;
        }
    }

    static void EnsureHandlesRecursive(Control c)
    {
        if (c == null || c.IsDisposed) return;
        if (!c.IsHandleCreated)
        {
            IntPtr h = c.Handle;
            if (h == IntPtr.Zero) return;
        }
        for (int i = 0; i < c.Controls.Count; i++)
            EnsureHandlesRecursive(c.Controls[i]);
    }

    void CaptureContentSnapshot()
    {
        DisposeContentSnap();
        if (content == null || content.IsDisposed || content.Width <= 0 || content.Height <= 0) return;
        bool wasVis = content.Visible;
        try
        {
            if (!wasVis) content.Visible = true;
            content.PerformLayout();
            EnsureHandlesRecursive(content);
            Bitmap snap = new Bitmap(content.Width, content.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            content.DrawToBitmap(snap, new Rectangle(0, 0, snap.Width, snap.Height));
            contentSnap = snap;
        }
        catch
        {
            DisposeContentSnap();
        }
        finally
        {
            if (!wasVis && content != null && !content.IsDisposed)
                content.Visible = false;
        }
    }

    public void OpenModal(AppWindow host)
    {
        if (!activeModals.Contains(this)) activeModals.Add(this);
        CaptureHostBackdrop(host);
        ComputeRects(0);
        CaptureContentSnapshot();
        AnimateSheetOpen("m3dlg", 0f, 170, delegate
        {
            if (IsDisposed || closing || finished || dismissing) return;
            ComputeRects(0);
            if (content != null && !content.IsDisposed)
            {
                content.Visible = true;
                content.RaiseInAppShown();
            }
            DisposeContentSnap();
            Invalidate();
        });
    }

    public void Dismiss(DialogResult r, bool immediate)
    {
        if (finished) return;
        if (dismissing && !immediate) return;
        dismissing = true;
        result = r;
        dismissStartTick = Environment.TickCount;
        bool willAnimate = !immediate && Visible && sheetAnim > 0.01f;
        if (willAnimate) CaptureContentSnapshot();
        if (content != null && !content.IsDisposed) content.Visible = false;
        if (!willAnimate) immediate = true;
        AnimateSheetClose("m3dlg", 140, immediate, false, delegate
        {
            DisposeContentSnap();
            finished = true;
        });
    }

    public void CheckDismissTimeout()
    {
        if (dismissing && !finished && unchecked(Environment.TickCount - dismissStartTick) > 350)
            Dismiss(result, true);
    }

    public override void CloseOverlay()
    {
        if (content != null && content.AllowEscapeClose)
            Dismiss(DialogResult.Cancel, false);
    }

    public override bool HandleEscape()
    {
        if (!Visible || closing || dismissing || content == null || !content.AllowEscapeClose) return false;
        Dismiss(DialogResult.Cancel, false);
        return true;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible && !dismissing) ComputeRects(0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing || dismissing) return;
        bool nextClose = !closeRect.IsEmpty && closeRect.Contains(e.Location);
        bool outside = !cardRect.Contains(e.Location) && content != null && content.AllowEscapeClose;
        Cursor = (nextClose || outside) ? AppCursors.Hand : AppCursors.Default;
        if (nextClose != hoverClose) { hoverClose = nextClose; Invalidate(closeRect); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Cursor = AppCursors.Default;
        pressClose = false;
        pressOutside = false;
        if (hoverClose) { hoverClose = false; if (!closeRect.IsEmpty) Invalidate(closeRect); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing || dismissing) return;
        pressClose = !closeRect.IsEmpty && closeRect.Contains(e.Location);
        pressOutside = !pressClose && !cardRect.Contains(e.Location) && content != null && content.AllowEscapeClose;
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool wasClose = pressClose;
        bool wasOut = pressOutside;
        pressClose = false;
        pressOutside = false;
        if (e.Button == MouseButtons.Left && !closing && !dismissing)
        {
            if (wasClose && !closeRect.IsEmpty && closeRect.Contains(e.Location))
            {
                Dismiss(DialogResult.Cancel, false);
                return;
            }
            if (wasOut && !cardRect.Contains(e.Location) && content != null && content.AllowEscapeClose)
            {
                Dismiss(DialogResult.Cancel, false);
                return;
            }
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        // Swallow wheel events so underlying scrollable views do not move behind the modal.
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DisposeContentSnap();
            activeModals.Remove(this);
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(145f * t));
        if (t <= 0.01f) return;

        int yOff = (int)Math.Round((1f - t) * Dimensions.DpF(18f));
        RectangleF cr = new RectangleF(cardRect.X, cardRect.Y + yOff, cardRect.Width, cardRect.Height);
        M3Dialogs.DrawModalSurface(g, cr, t, true);

        int padX = Dimensions.Dp(20);
        bool showClose = !closeRect.IsEmpty && showHeaderClose;
        float hdrW = Math.Max(40f, cr.Width - padX - (showClose ? Dimensions.Dp(48) : padX));
        RectangleF hdrRc = new RectangleF(cr.X + padX, cr.Y, hdrW, HeaderH);
        string title = content != null ? (content.Text ?? "") : "";
        Txt.Draw(g, title, HeaderFont, Theme.Text, hdrRc, 0);

        if (showClose)
        {
            Rectangle crIcon = new Rectangle(closeRect.X, closeRect.Y + yOff, closeRect.Width, closeRect.Height);
            if (hoverClose)
                using (SolidBrush hb = new SolidBrush(Theme.Hover(M3Dialogs.ModalBg, Theme.Text, 0.10f)))
                    g.FillEllipse(hb, crIcon);
            float icoSz = Dimensions.DpF(18f);
            MaterialIcons.Draw(g, "close",
                new RectangleF(crIcon.X + (crIcon.Width - icoSz) * 0.5f, crIcon.Y + (crIcon.Height - icoSz) * 0.5f, icoSz, icoSz),
                hoverClose ? Theme.Text : Theme.Muted);
        }

        if (contentSnap != null && (content == null || !content.Visible))
        {
            GraphicsState snapSt = g.Save();
            try
            {
                using (GraphicsPath clipPath = Gfx.RoundF(cr, M3Dialogs.CornerRadiusPx))
                {
                    g.SetClip(clipPath, CombineMode.Intersect);
                    g.DrawImageUnscaled(contentSnap, cardRect.X + SidePad, cardRect.Y + HeaderH + yOff);
                }
            }
            finally
            {
                g.Restore(snapSt);
            }
        }
    }
}

class M3DialogForm : Form
{
    bool inAppModal;
    M3ModalHostOverlay activeHostOverlay;
    DialogResult modalResult = DialogResult.None;

    protected virtual bool CloseOnEscape { get { return true; } }
    internal bool AllowEscapeClose { get { return CloseOnEscape; } }
    internal bool? ShowHeaderCloseOverride = null;
    protected IWin32Window ModalOwner { get { return FindForm() ?? (IWin32Window)this; } }

    public M3DialogForm(string title, int widthPx, int heightPx)
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = title ?? "";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        int w = Math.Max(160, widthPx);
        int h = Math.Max(100, heightPx);
        AppWindow host = AppWindow.ActiveHost;
        if (host != null && !host.IsDisposed && host.Visible && host.ClientSize.Width > 0 && host.ClientSize.Height > 0)
        {
            int maxW = Math.Max(Dimensions.Dp(260), host.ClientSize.Width - Dimensions.Dp(28));
            int maxH = Math.Max(Dimensions.Dp(120), host.ClientSize.Height - Dimensions.Dp(80));
            if (w > maxW) w = maxW;
            if (h > maxH) h = maxH;
        }
        ClientSize = new Size(w, h);
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = M3Dialogs.WindowBg;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        Cursor = AppCursors.Default;
        HandleCreated += delegate { Gfx.DarkTitleBar(Handle); AppWindow.ApplyCaptureProtectionTo(this); AppCursors.ApplyToTree(this); };
        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (CloseOnEscape && e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                DialogResult = DialogResult.Cancel;
                Close();
            }
        };
    }

    public new DialogResult DialogResult
    {
        get { return inAppModal ? modalResult : base.DialogResult; }
        set
        {
            if (inAppModal)
            {
                modalResult = value;
                if (value != DialogResult.None && activeHostOverlay != null)
                    activeHostOverlay.Dismiss(value, false);
            }
            else
            {
                base.DialogResult = value;
            }
        }
    }

    public new void Close()
    {
        if (inAppModal)
        {
            if (activeHostOverlay != null)
                activeHostOverlay.Dismiss(modalResult != DialogResult.None ? modalResult : DialogResult.Cancel, false);
        }
        else
        {
            base.Close();
        }
    }

    internal void RaiseInAppShown()
    {
        try { OnShown(EventArgs.Empty); } catch { }
    }

    public new DialogResult ShowDialog(IWin32Window owner)
    {
        AppWindow host = M3Dialogs.ResolveAppWindow(owner);
        if (host == null) return base.ShowDialog(owner);

        inAppModal = true;
        modalResult = DialogResult.None;
        M3ModalHostOverlay overlay = new M3ModalHostOverlay(host, this);
        activeHostOverlay = overlay;
        FormClosingEventHandler onHostClosing = delegate { overlay.Dismiss(DialogResult.Cancel, true); };
        host.FormClosing += onHostClosing;
        try
        {
            try { Util.ReleaseCapture(); } catch { }
            host.Controls.Add(overlay);
            overlay.BringToFront();
            overlay.OpenModal(host);
            while (!overlay.Finished && !host.IsDisposed && host.IsHandleCreated)
            {
                Application.DoEvents();
                Anim.PumpIfDue();
                overlay.CheckDismissTimeout();
                if (!overlay.Finished && !host.IsDisposed && host.IsHandleCreated)
                    Util.WaitForInputOrTimeout((Anim.IsLoopActive || overlay.IsDismissing) ? 8u : 50u);
            }
            return overlay.Result;
        }
        finally
        {
            try { host.FormClosing -= onHostClosing; } catch { }
            try
            {
                if (!overlay.IsDisposed && overlay.Controls.Contains(this))
                    overlay.Controls.Remove(this);
            }
            catch { }
            try
            {
                if (!host.IsDisposed && host.Controls.Contains(overlay))
                    host.Controls.Remove(overlay);
            }
            catch { }
            overlay.DetachFromActiveModals();
            try { overlay.Dispose(); } catch { }
            activeHostOverlay = null;
            inAppModal = false;
        }
    }

    public FlatBtn AddActionButton(string text, M3ButtonStyle style, int x, int y, int w, int h)
    {
        FlatBtn b = M3Dialogs.CreateButton(text, style, BackColor, x, y, w, h);
        Controls.Add(b);
        return b;
    }

    public FlatBtn AddActionButton(string text, Color fill, Color fg, int x, int y, int w, int h)
    {
        FlatBtn b = M3Dialogs.CreateButton(text, fill, fg, BackColor, x, y, w, h);
        Controls.Add(b);
        return b;
    }

    public Label AddSectionLabel(string text, int x, int y, int w, int h, bool accent)
    {
        Label l = new Label();
        l.Text = text ?? "";
        l.ForeColor = accent ? Theme.Accent : Theme.Muted;
        l.Font = Theme.SmallBold;
        l.AutoSize = false;
        l.SetBounds(x, y, w, h);
        Controls.Add(l);
        return l;
    }

    public M3TextField AddTextField(int x, int y, int w, int h)
    {
        M3TextField tb = new M3TextField();
        tb.BackColor = BackColor;
        tb.SetBounds(x, y, w, h);
        Controls.Add(tb);
        return tb;
    }

    public M3TextField AddLabeledTextField(string label, string initialValue, int pad, ref int y, int dlgW, bool secret)
    {
        AddSectionLabel(label, pad, y, dlgW - pad * 2, Dimensions.Dp(18), false);
        y += Dimensions.Dp(20);

        M3TextField tb = AddTextField(pad, y, dlgW - pad * 2, Dimensions.Dp(32));
        tb.UseSystemPasswordChar = secret;
        tb.Text = initialValue ?? "";
        y += Dimensions.Dp(38);
        return tb;
    }

    public M3CheckRow AddCheckRow(string text, string subtitle, bool isChecked, int x, int y, int w, int h)
    {
        M3CheckRow row = new M3CheckRow();
        row.BackColor = BackColor;
        row.Text = text ?? "";
        row.Subtitle = subtitle ?? "";
        row.Checked = isChecked;
        row.SetBounds(x, y, w, h);
        Controls.Add(row);
        return row;
    }

    public M3DropdownButton AddDropdownButton(string text, int x, int y, int w, int h)
    {
        M3DropdownButton btn = new M3DropdownButton();
        btn.BackColor = BackColor;
        btn.Text = text ?? "";
        btn.SetBounds(x, y, w, h);
        Controls.Add(btn);
        return btn;
    }

    public static DialogResult ShowAlert(
        IWin32Window owner, string title, string message,
        string confirmLabel = "OK", string cancelLabel = null, bool destructive = false,
        string secondaryLabel = null)
    {
        bool inApp = M3Dialogs.ResolveAppWindow(owner) != null;
        int dlgW = Dimensions.Dp(348);
        int pad = Dimensions.Dp(20);
        int innerW = dlgW - pad * 2;
        string hdrText = string.IsNullOrEmpty(title) ? "Notice" : title;
        string bodyText = message ?? "";
        int topY = inApp ? Dimensions.Dp(8) : pad;
        if (!inApp) topY += Dimensions.Dp(28) + Dimensions.Dp(8);
        int bodyH = Math.Max(Dimensions.Dp(36), Math.Min(Dimensions.Dp(300),
            TextRenderer.MeasureText(bodyText, Theme.Body, new Size(innerW, 10000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + Dimensions.Dp(6)));
        int btnH = Dimensions.Dp(36);
        int botPad = Dimensions.Dp(16);
        int dlgH = topY + bodyH + Dimensions.Dp(16) + btnH + botPad;

        using (M3DialogForm f = new M3DialogForm(hdrText, dlgW, dlgH))
        {
            int curW = f.ClientSize.Width;
            int curInnerW = curW - pad * 2;
            if (curInnerW < innerW && curInnerW > 40)
            {
                int reBodyH = Math.Max(Dimensions.Dp(36), Math.Min(Dimensions.Dp(300),
                    TextRenderer.MeasureText(bodyText, Theme.Body, new Size(curInnerW, 10000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height + Dimensions.Dp(6)));
                if (reBodyH > bodyH)
                {
                    bodyH = reBodyH;
                    int wantH = topY + bodyH + Dimensions.Dp(16) + btnH + botPad;
                    AppWindow host = M3Dialogs.ResolveAppWindow(owner);
                    int maxH = (host != null && !host.IsDisposed && host.ClientSize.Height > 0)
                        ? Math.Max(Dimensions.Dp(120), host.ClientSize.Height - Dimensions.Dp(80))
                        : wantH;
                    if (wantH > maxH)
                    {
                        wantH = maxH;
                        bodyH = Math.Max(Dimensions.Dp(36), wantH - topY - Dimensions.Dp(16) - btnH - botPad);
                    }
                    f.ClientSize = new Size(curW, wantH);
                }
            }
            if (!inApp)
            {
                Label lblTitle = new Label();
                lblTitle.Text = hdrText;
                lblTitle.Font = Theme.TitleMedium;
                lblTitle.ForeColor = Theme.Text;
                lblTitle.AutoSize = false;
                lblTitle.SetBounds(pad, pad, curInnerW, Dimensions.Dp(28));
                f.Controls.Add(lblTitle);
            }

            Label lblBody = new Label();
            lblBody.Text = bodyText;
            lblBody.Font = Theme.Body;
            lblBody.ForeColor = Theme.Muted;
            lblBody.AutoSize = false;
            lblBody.SetBounds(pad, topY, curInnerW, bodyH);
            f.Controls.Add(lblBody);

            int botY = f.ClientSize.Height - btnH - botPad;
            string okText = string.IsNullOrEmpty(confirmLabel) ? "OK" : confirmLabel;
            int okW = Math.Max(Dimensions.Dp(74), (int)Math.Ceiling(Txt.Measure(okText, Theme.BodyBold)) + Dimensions.Dp(24));
            DialogResult okRes = secondaryLabel != null ? DialogResult.Yes : DialogResult.OK;
            FlatBtn btnOk = destructive
                ? f.AddActionButton(okText, Theme.ErrorContainer, Theme.OnErrorContainer, curW - pad - okW, botY, okW, btnH)
                : f.AddActionButton(okText, M3ButtonStyle.Filled, curW - pad - okW, botY, okW, btnH);
            btnOk.Click += delegate { f.DialogResult = okRes; };

            int rightX = btnOk.Left;
            if (!string.IsNullOrEmpty(secondaryLabel))
            {
                int secW = Math.Max(Dimensions.Dp(74), (int)Math.Ceiling(Txt.Measure(secondaryLabel, Theme.BodyBold)) + Dimensions.Dp(24));
                rightX -= secW + M3Dialogs.ActionSpacingPx;
                FlatBtn btnSec = f.AddActionButton(secondaryLabel, M3ButtonStyle.Tonal, rightX, botY, secW, btnH);
                btnSec.Click += delegate { f.DialogResult = DialogResult.No; };
            }

            if (!string.IsNullOrEmpty(cancelLabel))
            {
                int canW = Math.Max(Dimensions.Dp(74), (int)Math.Ceiling(Txt.Measure(cancelLabel, Theme.BodyBold)) + Dimensions.Dp(24));
                rightX -= canW + M3Dialogs.ActionSpacingPx;
                FlatBtn btnCancel = f.AddActionButton(cancelLabel, M3ButtonStyle.Text, rightX, botY, canW, btnH);
                btnCancel.Click += delegate { f.DialogResult = DialogResult.Cancel; };
            }

            return f.ShowDialog(owner);
        }
    }
}
