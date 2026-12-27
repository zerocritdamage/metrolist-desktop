using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// 1:1 port of ui/menu/EditSongDialog.kt
class SongEditSheet : SheetOverlayBase
{
    public Action<Track, string, string> OnSave = null;
    public Action<Track> OnReset = null;
    public Action OnClosed = null;

    Track track;
    TextBox tbTitle, tbArtist;
    Rectangle cardRect, tBoxRect, aBoxRect, tbTitleBounds, tbArtistBounds, resetBtnRect, cancelBtnRect, saveBtnRect;
    int hoverBtn; // 0=none, 1=reset, 2=cancel, 3=save

    public SongEditSheet()
    {
        tbTitle = MakeInput();
        tbArtist = MakeInput();
        tbTitle.Visible = false;
        tbArtist.Visible = false;
        Controls.Add(tbTitle);
        Controls.Add(tbArtist);
    }

    TextBox MakeInput()
    {
        TextBox tb = new CueTextBox();
        tb.BorderStyle = BorderStyle.None;
        tb.Font = Theme.Body;
        tb.BackColor = Theme.SurfaceContainerHighest;
        tb.ForeColor = Theme.Text;
        tb.TextChanged += delegate { Invalidate(); };
        tb.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { e.Handled = true; CloseOverlay(false); }
            else if (e.KeyCode == Keys.Enter) { e.Handled = true; CommitSave(); }
        };
        return tb;
    }

    void ApplyInputTheme()
    {
        Color fieldBg = Theme.SurfaceContainerHighest;
        if (tbTitle.BackColor != fieldBg) tbTitle.BackColor = fieldBg;
        if (tbTitle.ForeColor != Theme.Text) tbTitle.ForeColor = Theme.Text;
        if (tbArtist.BackColor != fieldBg) tbArtist.BackColor = fieldBg;
        if (tbArtist.ForeColor != Theme.Text) tbArtist.ForeColor = Theme.Text;
    }

    public void ShowEditor(Control host, Track t)
    {
        if (t == null) return;
        track = t;
        hoverBtn = 0;

        CaptureHostBackdrop(host);

        ApplyInputTheme();
        tbTitle.Text = t.Title ?? "";
        tbArtist.Text = t.Artist ?? "";
        tbTitle.Visible = false;
        tbArtist.Visible = false;

        LayoutInputs(0);
        AnimateSheetOpen("songedit", 0f, 180, delegate
        {
            if (IsDisposed || closing) return;
            LayoutInputs(0);
            tbTitle.Visible = true;
            tbArtist.Visible = true;
            try
            {
                tbTitle.Focus();
                tbTitle.SelectAll();
            }
            catch { }
            Invalidate();
        });
    }

    void LayoutInputs(int yOff)
    {
        int cw = Math.Max(Dimensions.Dp(280), Math.Min(Dimensions.Dp(400), Width - Dimensions.Dp(32)));
        int ch = Dimensions.Dp(256);
        int cx = (Width - cw) / 2;
        int cy = Math.Max(Dimensions.Dp(20), (Height - ch) / 2) + yOff;
        cardRect = new Rectangle(cx, cy, cw, ch);
        int pad = Dimensions.Dp(20);
        int boxH = Dimensions.Dp(34);
        int boxW = cw - pad * 2;
        int inPadX = Dimensions.Dp(12);
        int inW = boxW - inPadX * 2;

        tBoxRect = new Rectangle(cx + pad, cy + Dimensions.Dp(68), boxW, boxH);
        aBoxRect = new Rectangle(cx + pad, cy + Dimensions.Dp(132), boxW, boxH);
        tbTitleBounds = new Rectangle(tBoxRect.X + inPadX, tBoxRect.Y + Math.Max(3, (boxH - tbTitle.PreferredHeight) / 2), inW, Math.Max(14, tbTitle.PreferredHeight));
        tbArtistBounds = new Rectangle(aBoxRect.X + inPadX, aBoxRect.Y + Math.Max(3, (boxH - tbArtist.PreferredHeight) / 2), inW, Math.Max(14, tbArtist.PreferredHeight));
        if (yOff == 0)
        {
            tbTitle.SetBounds(tbTitleBounds.X, tbTitleBounds.Y, tbTitleBounds.Width, tbTitleBounds.Height);
            tbArtist.SetBounds(tbArtistBounds.X, tbArtistBounds.Y, tbArtistBounds.Width, tbArtistBounds.Height);
        }

        int btnH = Dimensions.Dp(34);
        int btnY = cy + ch - btnH - Dimensions.Dp(18);
        int rstW = Dimensions.Dp(70);
        int saveW = Dimensions.Dp(84);
        int cancelW = Dimensions.Dp(78);
        resetBtnRect = new Rectangle(cx + pad, btnY, rstW, btnH);
        saveBtnRect = new Rectangle(cx + cw - pad - saveW, btnY, saveW, btnH);
        cancelBtnRect = new Rectangle(saveBtnRect.Left - cancelW - Dimensions.Dp(6), btnY, cancelW, btnH);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) LayoutInputs(0);
    }

    void CommitSave()
    {
        if (track == null) return;
        string nt = (tbTitle.Text ?? "").Trim();
        string na = (tbArtist.Text ?? "").Trim();
        if (nt.Length == 0 || na.Length == 0) return;
        Track cap = track;
        CloseOverlay(true);
        if (OnSave != null) OnSave(cap, nt, na);
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    public void CloseOverlay(bool immediate)
    {
        tbTitle.Visible = false;
        tbArtist.Visible = false;
        AnimateSheetClose("songedit", 160, immediate, true, OnClosed);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Anim.Cancel(Anim.K(this, "songedit"));
        base.Dispose(disposing);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        int hb = 0;
        if (resetBtnRect.Contains(e.Location)) hb = 1;
        else if (cancelBtnRect.Contains(e.Location)) hb = 2;
        else if (saveBtnRect.Contains(e.Location)) hb = 3;
        if (hb != hoverBtn)
        {
            hoverBtn = hb;
            Cursor = (hb != 0 || !cardRect.Contains(e.Location)) ? AppCursors.Hand : AppCursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (!cardRect.Contains(e.Location) || cancelBtnRect.Contains(e.Location))
        {
            CloseOverlay(false);
            return;
        }
        if (resetBtnRect.Contains(e.Location))
        {
            Track cap = track;
            CloseOverlay(false);
            if (cap != null && OnReset != null) OnReset(cap);
            return;
        }
        if (saveBtnRect.Contains(e.Location))
        {
            CommitSave();
        }
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        LayoutInputs(0);
        ApplyInputTheme();
        bool ok = DescribeSlideModalGpu(cardRect, 0, 18, 148f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            Width.ToString(), "x", Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.LightMode ? "1" : "0", "|", Theme.Accent.ToArgb().ToString(), "|", M3Dialogs.ModalBg.ToArgb().ToString(), "|",
            hoverBtn.ToString(), "|", tbTitle.Text ?? "", "|", tbArtist.Text ?? "");
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintModalCardContent(g, 1f);
    }

    void PaintModalCardContent(Graphics g, float alpha)
    {
        M3Dialogs.DrawModalSurface(g, cardRect, alpha, true);

        int pad = Dimensions.Dp(20);
        Txt.Draw(g, "Edit song", Theme.TitleLarge, Theme.Text, new RectangleF(cardRect.X + pad, cardRect.Y + Dimensions.Dp(16), cardRect.Width - pad * 2, Dimensions.Dp(28)), 0);

        float boxRad = Dimensions.DpF(12f);
        Txt.Draw(g, "Title", Theme.SmallBold, Theme.Accent, new RectangleF(cardRect.X + pad, tBoxRect.Y - Dimensions.Dp(20), Dimensions.Dp(120), Dimensions.Dp(18)), 0);
        using (SolidBrush ib = new SolidBrush(Theme.SurfaceContainerHighest))
            Gfx.FillRoundF(g, tBoxRect, boxRad, ib);
        using (Pen ip = new Pen(Theme.OutlineVariant, 1f))
            Gfx.DrawRoundOutline(g, tBoxRect, boxRad, ip);
        if (!tbTitle.Visible)
            Txt.Draw(g, tbTitle.Text ?? "", Theme.Body, Theme.Text, tbTitleBounds, 0);

        Txt.Draw(g, "Artist", Theme.SmallBold, Theme.Accent, new RectangleF(cardRect.X + pad, aBoxRect.Y - Dimensions.Dp(20), Dimensions.Dp(120), Dimensions.Dp(18)), 0);
        using (SolidBrush ib = new SolidBrush(Theme.SurfaceContainerHighest))
            Gfx.FillRoundF(g, aBoxRect, boxRad, ib);
        using (Pen ip = new Pen(Theme.OutlineVariant, 1f))
            Gfx.DrawRoundOutline(g, aBoxRect, boxRad, ip);
        if (!tbArtist.Visible)
            Txt.Draw(g, tbArtist.Text ?? "", Theme.Body, Theme.Text, tbArtistBounds, 0);

        M3Buttons.DrawButton(g, resetBtnRect, "Reset", Theme.SmallBold, null, false,
            Color.Transparent, Theme.Muted, Color.Transparent, -1f, 0f, hoverBtn == 1 ? 1f : 0f, 0f, true, false);
        M3Buttons.DrawButton(g, cancelBtnRect, "Cancel", Theme.SmallBold, null, false,
            Color.Transparent, Theme.Text, Color.Transparent, -1f, 0f, hoverBtn == 2 ? 1f : 0f, 0f, true, false);

        bool canSave = !string.IsNullOrWhiteSpace(tbTitle.Text) && !string.IsNullOrWhiteSpace(tbArtist.Text);
        M3Buttons.DrawButton(g, saveBtnRect, "Save", Theme.SmallBold, null, false,
            M3ButtonStyle.Text, canSave && hoverBtn == 3 ? 1f : 0f, 0f, canSave);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(148f * t));

        int yOff = (int)Math.Round((1f - t) * Dimensions.Dp(18));
        LayoutInputs(yOff);
        ApplyInputTheme();
        PaintModalCardContent(g, t);
    }
}
