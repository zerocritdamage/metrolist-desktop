using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Native in-app M3 modal card for editing a single plugin text/secret setting field
sealed class PluginFieldEditOverlay : SheetOverlayBase
{
    readonly CueTextBox tbInput;
    string fieldLabel = "";
    string fieldDesc = "";
    string defaultVal = "";
    bool isSecret;
    bool secretRevealed;
    Action<string> onSaved;
    Rectangle cardRect, inputRect, tbInputBounds, auxLeftRect, cancelRect, saveRect;
    int hoverBtn = -1; // 0=auxLeft, 1=cancel, 2=save

    static Font TitleFont { get { return Theme.PxFont("Segoe UI Semibold", 17.5f); } }

    public PluginFieldEditOverlay()
    {
        tbInput = new CueTextBox();
        tbInput.BorderStyle = BorderStyle.None;
        tbInput.Font = Theme.Body;
        tbInput.Placeholder = "";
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

    public void ShowFieldOverlay(Control host, string title, string description, string currentValue, string defaultValue, bool secret, Action<string> onSave)
    {
        fieldLabel = string.IsNullOrEmpty(title) ? "Value" : title;
        fieldDesc = description ?? "";
        defaultVal = defaultValue ?? "";
        isSecret = secret;
        secretRevealed = false;
        onSaved = onSave;
        CaptureHostBackdrop(host);
        tbInput.UseSystemPasswordChar = secret;
        tbInput.Placeholder = fieldLabel;
        tbInput.Text = currentValue ?? "";
        tbInput.Visible = false;
        ComputeRects();
        ApplyInputTheme();
        hoverBtn = -1;
        AnimateSheetOpen("pfld", 0f, 180, delegate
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
        AnimateSheetClose("pfld", 160, immediate, false, null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Anim.Cancel(Anim.K(this, "pfld"));
        base.Dispose(disposing);
    }

    void ApplyInputTheme()
    {
        Color fieldBg = Theme.SurfaceContainerHigh;
        if (tbInput.BackColor != fieldBg) tbInput.BackColor = fieldBg;
        if (tbInput.ForeColor != Theme.Text) tbInput.ForeColor = Theme.Text;
        tbInput.PlaceholderColor = Theme.Muted;
    }

    string AuxLeftLabel()
    {
        if (isSecret) return secretRevealed ? "Hide" : "Show";
        if (!string.IsNullOrEmpty(defaultVal)) return "Reset default";
        return "";
    }

    void ComputeRects()
    {
        ComputeRects(0);
    }

    void ComputeRects(int yOff)
    {
        int cardW = Math.Max(Dimensions.Dp(280), Math.Min(Math.Max(280, Width - Dimensions.Dp(40)), Dimensions.Dp(360)));
        int pad = Dimensions.Dp(24);
        int descH = string.IsNullOrEmpty(fieldDesc) ? 0 : (Txt.MeasureWrappedHeight(fieldDesc, Theme.Small, Math.Max(80, cardW - pad * 2), Dimensions.Dp(18)) + Dimensions.Dp(6));
        int cardH = Dimensions.Dp(192) + descH;
        int x = (Width - cardW) / 2;
        int y = (Height - cardH) / 2 + yOff;
        cardRect = new Rectangle(x, y, cardW, cardH);

        int inYTop = y + Dimensions.Dp(66) + descH;
        inputRect = new Rectangle(x + pad, inYTop, cardW - pad * 2, Dimensions.Dp(48));
        int inH = Math.Max(14, tbInput.PreferredHeight);
        int inY = inputRect.Y + (inputRect.Height - inH) / 2 + Dimensions.Dp(1);
        int inX = inputRect.X + Dimensions.Dp(14);
        int inW = Math.Max(60, inputRect.Width - Dimensions.Dp(28));
        tbInputBounds = new Rectangle(inX, inY, inW, inH);
        tbInput.SetBounds(inX, inY, inW, inH);

        int btnH = Dimensions.Dp(36);
        int btnY = cardRect.Bottom - btnH - Dimensions.Dp(18);
        string leftLbl = AuxLeftLabel();
        if (!string.IsNullOrEmpty(leftLbl))
        {
            int lw = (int)Math.Ceiling(Txt.Measure(leftLbl, Theme.BodyBold)) + Dimensions.Dp(18);
            auxLeftRect = new Rectangle(x + pad - Dimensions.Dp(8), btnY, lw, btnH);
        }
        else
        {
            auxLeftRect = Rectangle.Empty;
        }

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
        bool hasAux = !auxLeftRect.IsEmpty;
        int next = (hasAux && auxLeftRect.Contains(e.Location)) ? 0
                 : (cancelRect.Contains(e.Location) ? 1
                 : (saveRect.Contains(e.Location) ? 2 : -1));
        Cursor = (next >= 0 || inputRect.Contains(e.Location)) ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverBtn) { hoverBtn = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (inputRect.Contains(e.Location)) { tbInput.Focus(); return; }
        if (!auxLeftRect.IsEmpty && auxLeftRect.Contains(e.Location))
        {
            if (isSecret)
            {
                secretRevealed = !secretRevealed;
                tbInput.UseSystemPasswordChar = !secretRevealed;
                ComputeRects(0);
                Invalidate();
            }
            else
            {
                tbInput.Text = defaultVal;
                tbInput.SelectionStart = tbInput.Text.Length;
                Invalidate();
            }
            return;
        }
        if (cancelRect.Contains(e.Location)) { CloseOverlay(false); return; }
        if (saveRect.Contains(e.Location)) { TrySave(); return; }
        if (!cardRect.Contains(e.Location)) CloseOverlay(false);
    }

    void TrySave()
    {
        string val = (tbInput.Text ?? "").Trim();
        Action<string> cb = onSaved;
        CloseOverlay(true);
        if (cb != null) cb(val);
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
            hoverBtn.ToString(), "|", tbInput.Focused ? "1" : "0", "|",
            secretRevealed ? "1" : "0", "|", fieldLabel, "|", tbInput.Text ?? "");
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
        Txt.Draw(g, fieldLabel, TitleFont, Theme.Text,
            new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(20), cardRect.Width - pad * 2, Dimensions.Dp(32)), 0);

        if (!string.IsNullOrEmpty(fieldDesc))
        {
            Txt.DrawWrapped(g, fieldDesc, Theme.Small, Theme.Muted,
                new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(54), cardRect.Width - pad * 2, Dimensions.Dp(48)));
        }

        float inRad = Dimensions.DpF(10f);
        using (Pen ip = new Pen(tbInput.Focused ? Theme.Accent : Theme.OutlineVariant, tbInput.Focused ? 1.5f : 1f))
        using (GraphicsPath igp = Gfx.RoundF(new RectangleF(inputRect.X, inputRect.Y, inputRect.Width, inputRect.Height), inRad))
            g.DrawPath(ip, igp);

        if (!tbInput.Visible)
        {
            string shown = tbInput.Text ?? "";
            if (isSecret && !secretRevealed && shown.Length > 0)
                shown = new string('\u2022', Math.Min(32, shown.Length));
            Txt.Draw(g,
                string.IsNullOrEmpty(shown) ? fieldLabel : shown,
                Theme.Body,
                string.IsNullOrEmpty(shown) ? Theme.Muted : Theme.Text,
                new RectangleF(tbInputBounds.X, tbInputBounds.Y, Math.Max(1, tbInputBounds.Width), tbInputBounds.Height),
                0);
        }

        string leftLbl = AuxLeftLabel();
        if (!string.IsNullOrEmpty(leftLbl) && !auxLeftRect.IsEmpty)
        {
            M3Buttons.DrawButton(g, auxLeftRect, leftLbl, Theme.BodyBold, null, false,
                M3ButtonStyle.Text, hoverBtn == 0 ? 1f : 0f, 0f, true);
        }

        M3Buttons.DrawButton(g, cancelRect, "Cancel", Theme.BodyBold, null, false,
            M3ButtonStyle.Text, hoverBtn == 1 ? 1f : 0f, 0f, true);
        M3Buttons.DrawButton(g, saveRect, "Save", Theme.BodyBold, null, false,
            M3ButtonStyle.Text, hoverBtn == 2 ? 1f : 0f, 0f, true);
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
