using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// 1:1 native in-app port of ui/menu/ArtistNameAliasDialog.kt
class EditArtistAliasOverlay : SheetOverlayBase
{
    public Action OnChanged;

    readonly CueTextBox tbInput;
    string origName = "";
    string chId = "";
    Rectangle cardRect, inputRect, tbInputBounds, clearRect, cancelRect, saveRect;
    int hoverBtn = -1; // 0=clear, 1=cancel, 2=save

    static Font TitleFont { get { return Theme.PxFont("Segoe UI Semibold", 17.5f); } }

    public EditArtistAliasOverlay()
    {
        tbInput = new CueTextBox();
        tbInput.BorderStyle = BorderStyle.None;
        tbInput.Font = Theme.Body;
        tbInput.Placeholder = "Artist name";
        tbInput.PlaceholderColor = Theme.Muted;
        tbInput.Visible = false;
        tbInput.GotFocus += delegate { Invalidate(); };
        tbInput.LostFocus += delegate { Invalidate(); };
        tbInput.TextChanged += delegate { Invalidate(); };
        tbInput.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; TrySave(); }
            else if (e.KeyCode == Keys.Escape) { e.Handled = true; e.SuppressKeyPress = true; CloseOverlay(false); }
        };
        Controls.Add(tbInput);
    }

    public void ShowDialogOverlay(Control host, string originalName, string channelId)
    {
        origName = originalName ?? "";
        chId = channelId ?? "";
        CaptureHostBackdrop(host);
        tbInput.Text = ArtistAliasService.GetDisplay(origName, chId) ?? origName;
        tbInput.Visible = false;
        ComputeRects();
        ApplyInputTheme();
        hoverBtn = -1;
        AnimateSheetOpen("dlg", 0f, 180, delegate
        {
            if (IsDisposed || closing) return;
            ComputeRects(0);
            tbInput.Visible = true;
            try
            {
                tbInput.Focus();
                tbInput.SelectionStart = tbInput.Text.Length;
                tbInput.SelectionLength = 0;
            }
            catch { }
            Invalidate();
        });
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    public void CloseOverlay(bool immediate)
    {
        tbInput.Visible = false;
        AnimateSheetClose("dlg", 160, immediate, false, null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Anim.Cancel(Anim.K(this, "dlg"));
        base.Dispose(disposing);
    }

    void ApplyInputTheme()
    {
        Color fieldBg = Theme.SurfaceContainerHigh;
        if (tbInput.BackColor != fieldBg) tbInput.BackColor = fieldBg;
        if (tbInput.ForeColor != Theme.Text) tbInput.ForeColor = Theme.Text;
        tbInput.PlaceholderColor = Theme.Muted;
    }

    void ComputeRects()
    {
        ComputeRects(0);
    }

    void ComputeRects(int yOff)
    {
        int cardW = Math.Max(Dimensions.Dp(270), Math.Min(Math.Max(270, Width - Dimensions.Dp(40)), Dimensions.Dp(320)));
        int cardH = Dimensions.Dp(232);
        int x = (Width - cardW) / 2;
        int y = (Height - cardH) / 2 + yOff;
        int pad = Dimensions.Dp(24);
        cardRect = new Rectangle(x, y, cardW, cardH);

        inputRect = new Rectangle(x + pad, y + Dimensions.Dp(74), cardW - pad * 2, Dimensions.Dp(50));
        int inH = Math.Max(14, tbInput.PreferredHeight);
        int inY = inputRect.Y + (inputRect.Height - inH) / 2 + Dimensions.Dp(1);
        int inX = inputRect.X + Dimensions.Dp(14);
        int inW = Math.Max(60, inputRect.Width - Dimensions.Dp(28));
        tbInputBounds = new Rectangle(inX, inY, inW, inH);
        tbInput.SetBounds(inX, inY, inW, inH);

        int clearW = (int)Math.Ceiling(Txt.Measure("Clear artist alias", Theme.BodyBold)) + Dimensions.Dp(16);
        int clearH = Dimensions.Dp(32);
        clearRect = new Rectangle(x + pad - Dimensions.Dp(8), inputRect.Bottom + Dimensions.Dp(10), clearW, clearH);

        int btnH = Dimensions.Dp(36);
        int btnY = cardRect.Bottom - btnH - Dimensions.Dp(18);
        int saveW = (int)Math.Ceiling(Txt.Measure("Save", Theme.BodyBold)) + Dimensions.Dp(24);
        int cancelW = (int)Math.Ceiling(Txt.Measure("Cancel", Theme.BodyBold)) + Dimensions.Dp(24);
        saveRect = new Rectangle(cardRect.Right - pad - saveW + Dimensions.Dp(8), btnY, saveW, btnH);
        cancelRect = new Rectangle(saveRect.Left - cancelW - Dimensions.Dp(6), btnY, cancelW, btnH);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        bool canSave = !string.IsNullOrWhiteSpace(tbInput.Text);
        int next = clearRect.Contains(e.Location) ? 0
                 : (cancelRect.Contains(e.Location) ? 1
                 : (canSave && saveRect.Contains(e.Location) ? 2 : -1));
        Cursor = (next >= 0 || inputRect.Contains(e.Location)) ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverBtn) { hoverBtn = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (inputRect.Contains(e.Location)) { tbInput.Focus(); return; }
        if (clearRect.Contains(e.Location)) { TryClear(); return; }
        if (cancelRect.Contains(e.Location)) { CloseOverlay(false); return; }
        if (saveRect.Contains(e.Location)) { TrySave(); return; }
        if (!cardRect.Contains(e.Location)) CloseOverlay(false);
    }

    void TryClear()
    {
        ArtistAliasService.ClearAlias(origName, chId);
        CloseOverlay(true);
        if (OnChanged != null) OnChanged();
    }

    void TrySave()
    {
        string val = (tbInput.Text ?? "").Trim();
        if (string.IsNullOrEmpty(val)) return;
        ArtistAliasService.SetAlias(origName, chId, val);
        CloseOverlay(true);
        if (OnChanged != null) OnChanged();
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeRects(0);
        ApplyInputTheme();
        bool ok = DescribeSlideModalGpu(cardRect, 0, 16, 150f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            Width.ToString(), "x", Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.LightMode ? "1" : "0", "|", Theme.Accent.ToArgb().ToString(), "|", M3Dialogs.ModalBg.ToArgb().ToString(), "|",
            hoverBtn.ToString(), "|", tbInput.Focused ? "1" : "0", "|", tbInput.Text ?? "");
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintModalCardContent(g, 1f);
    }

    void PaintModalCardContent(Graphics g, float alpha)
    {
        RectangleF cardRf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        M3Dialogs.DrawModalSurface(g, cardRf, alpha, true);

        int pad = Dimensions.Dp(24);
        Txt.Draw(g, "Edit artist", TitleFont, Theme.Text,
            new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(22), cardRect.Width - pad * 2, Dimensions.Dp(34)), 0);

        float inRad = Dimensions.DpF(10f);
        using (Pen ip = new Pen(tbInput.Focused ? Theme.Accent : Theme.OutlineVariant, tbInput.Focused ? 1.5f : 1f))
        using (GraphicsPath igp = Gfx.RoundF(new RectangleF(inputRect.X, inputRect.Y, inputRect.Width, inputRect.Height), inRad))
            g.DrawPath(ip, igp);

        string lblText = "Artist name";
        float lblW = Txt.Measure(lblText, Theme.Small);
        float lblH = Dimensions.DpF(16f);
        RectangleF notchRf = new RectangleF(inputRect.X + Dimensions.DpF(10f), inputRect.Y - lblH * 0.5f, lblW + Dimensions.DpF(8f), lblH);
        using (SolidBrush nb = new SolidBrush(M3Dialogs.ModalBg))
            g.FillRectangle(nb, notchRf);
        Txt.Draw(g, lblText, Theme.Small, tbInput.Focused ? Theme.Accent : Theme.Muted, notchRf, 1);

        if (!tbInput.Visible)
        {
            Txt.Draw(g,
                string.IsNullOrEmpty(tbInput.Text) ? "Artist name" : tbInput.Text,
                Theme.Body,
                string.IsNullOrEmpty(tbInput.Text) ? Theme.Muted : Theme.Text,
                new RectangleF(tbInputBounds.X, tbInputBounds.Y, Math.Max(1, tbInputBounds.Width), tbInputBounds.Height),
                0);
        }

        if (hoverBtn == 0)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, Theme.Accent)))
                Gfx.FillRoundF(g, new RectangleF(clearRect.X, clearRect.Y, clearRect.Width, clearRect.Height), clearRect.Height * 0.5f, hb);
        }
        Txt.Draw(g, "Clear artist alias", Theme.BodyBold, Theme.Accent,
            new RectangleF(clearRect.X + Dimensions.DpF(8f), clearRect.Y, clearRect.Width - Dimensions.DpF(8f), clearRect.Height), 0);

        bool canSave = !string.IsNullOrWhiteSpace(tbInput.Text);
        M3Buttons.DrawButton(g, cancelRect, "Cancel", Theme.BodyBold, null, false,
            M3ButtonStyle.Text, hoverBtn == 1 ? 1f : 0f, 0f, true);
        M3Buttons.DrawButton(g, saveRect, "Save", Theme.BodyBold, null, false,
            M3ButtonStyle.Text, canSave && hoverBtn == 2 ? 1f : 0f, 0f, canSave);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(150f * t));

        int yOff = (int)Math.Round((1f - t) * Dimensions.Dp(16));
        ComputeRects(yOff);
        ApplyInputTheme();
        PaintModalCardContent(g, t);
    }
}
