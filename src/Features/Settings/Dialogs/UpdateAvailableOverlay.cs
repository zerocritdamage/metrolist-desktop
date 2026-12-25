using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Centered Material 3 "Update available" modal matching upstream prompt.
sealed class UpdateAvailableOverlay : SheetOverlayBase
{
    public Action<AppUpdateReleaseInfo> OnUpdateClicked;
    public Action OnDismissed;

    AppUpdateReleaseInfo releaseInfo;
    string titleText = "";
    string whatsNewText = "";
    Rectangle cardRect, notNowRect, updateRect;
    int hoverBtn = -1; // 0 Not now, 1 Update
    int pressedBtn = -1;

    protected override bool SupportsGpuSheet { get { return true; } }

    public void ShowUpdateModal(Control host, AppUpdateReleaseInfo info)
    {
        if (info == null || host == null || host.IsDisposed) return;
        releaseInfo = info;
        titleText = "Metrolist " + (string.IsNullOrEmpty(info.VersionDisplay) ? info.Tag : info.VersionDisplay) + " is available";
        whatsNewText = BuildPreviewSnippet(info.Body);
        hoverBtn = -1;
        pressedBtn = -1;
        CaptureHostBackdrop(host);
        ComputeRects(0);
        AnimateSheetOpen("updDlg", 0f, 180, null);
    }

    static string BuildPreviewSnippet(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "Performance improvements, bug fixes, and updates.";
        string[] lines = body.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        int kept = 0;
        string acc = "";
        for (int i = 0; i < lines.Length && kept < 6; i++)
        {
            string l = (lines[i] ?? "").Trim().Replace("**", "").Replace("__", "");
            if (l.Length == 0 || l == "---" || l == "***") continue;
            if (acc.Length > 0) acc += "\n";
            acc += l;
            kept++;
        }
        return acc.Length > 0 ? acc : "Performance improvements, bug fixes, and updates.";
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false, null);
    }

    void CloseOverlay(bool immediate, Action afterClose)
    {
        AnimateSheetClose("updDlg", 140, immediate, false, afterClose);
    }

    void ComputeRects(int yOff)
    {
        int cardW = Math.Max(Dimensions.Dp(268), Math.Min(Math.Max(268, Width - Dimensions.Dp(44)), Dimensions.Dp(320)));
        int pad = Dimensions.Dp(22);
        int innerW = cardW - pad * 2;
        int btnH = Dimensions.Dp(36);

        int titleH = Txt.MeasureWrappedHeight(titleText, Theme.PxFont("Segoe UI Semibold", 17f, FontStyle.Bold), innerW, Dimensions.Dp(46));
        int subH = Txt.MeasureWrappedHeight("Click Update to download the update and restart Metrolist automatically.", Theme.Body, innerW, Dimensions.Dp(38));
        int wnHdrH = Dimensions.Dp(22);
        int wnBodyH = Math.Min(Dimensions.Dp(126), Txt.MeasureWrappedHeight(whatsNewText, Theme.Small, innerW, Dimensions.Dp(60)));

        int cardH = pad + titleH + Dimensions.Dp(10) + subH + Dimensions.Dp(14) + wnHdrH + Dimensions.Dp(4) + wnBodyH + Dimensions.Dp(18) + btnH + Dimensions.Dp(16);
        int x = (Width - cardW) / 2;
        int y = (Height - cardH) / 2 + yOff;
        cardRect = new Rectangle(x, y, cardW, cardH);

        int by = cardRect.Bottom - Dimensions.Dp(14) - btnH;
        int updW = Math.Max(Dimensions.Dp(68), (int)Math.Ceiling(Txt.Measure("Update", Theme.BodyBold)) + Dimensions.Dp(24));
        int notW = Math.Max(Dimensions.Dp(74), (int)Math.Ceiling(Txt.Measure("Not now", Theme.BodyBold)) + Dimensions.Dp(22));
        updateRect = new Rectangle(cardRect.Right - pad - updW, by, updW, btnH);
        notNowRect = new Rectangle(updateRect.Left - Dimensions.Dp(6) - notW, by, notW, btnH);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects(0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        int next = notNowRect.Contains(e.Location) ? 0 : (updateRect.Contains(e.Location) ? 1 : -1);
        Cursor = next >= 0 ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverBtn) { hoverBtn = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Cursor = AppCursors.Default;
        if (hoverBtn != -1 || pressedBtn != -1) { hoverBtn = -1; pressedBtn = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (notNowRect.Contains(e.Location)) { pressedBtn = 0; Invalidate(); return; }
        if (updateRect.Contains(e.Location)) { pressedBtn = 1; Invalidate(); return; }
        if (!cardRect.Contains(e.Location))
        {
            CloseOverlay(false, delegate { if (OnDismissed != null) OnDismissed(); });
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
        if (prev == 0 && notNowRect.Contains(e.Location))
        {
            CloseOverlay(false, delegate { if (OnDismissed != null) OnDismissed(); });
            return;
        }
        if (prev == 1 && updateRect.Contains(e.Location))
        {
            AppUpdateReleaseInfo cap = releaseInfo;
            CloseOverlay(true, delegate { if (OnUpdateClicked != null) OnUpdateClicked(cap); });
            return;
        }
        base.OnMouseUp(e);
    }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds,
        out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeRects(0);
        bool ok = DescribeSlideModalGpu(cardRect, 0, 18, 135f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            cardRect.Width, "|", cardRect.Height, "|",
            titleText, "|", whatsNewText, "|",
            hoverBtn, "|", pressedBtn, "|",
            Theme.Accent.ToArgb(), "|", Theme.SurfaceContainerHigh.ToArgb(), "|", Theme.Text.ToArgb(), "|", Theme.LightMode ? 1 : 0);
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        DrawCardContent(g, settledBounds);
    }

    void DrawCardContent(Graphics g, Rectangle cr)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float rad = Dimensions.DpF(28f);
        RectangleF cardRf = new RectangleF(cr.X, cr.Y, cr.Width, cr.Height);
        using (SolidBrush bg = new SolidBrush(M3Dialogs.ModalBg))
            Gfx.FillRoundF(g, cardRf, rad, bg);
        using (GraphicsPath p = Gfx.RoundF(new RectangleF(cardRf.X + 0.5f, cardRf.Y + 0.5f, cardRf.Width - 1f, cardRf.Height - 1f), rad))
        using (Pen border = new Pen(Color.FromArgb(45, Theme.OutlineVariant), 1f))
            g.DrawPath(border, p);

        int pad = Dimensions.Dp(22);
        int innerW = cr.Width - pad * 2;
        int y = cr.Y + pad;

        Font titleFont = Theme.PxFont("Segoe UI Semibold", 17f, FontStyle.Bold);
        int titleH = Txt.MeasureWrappedHeight(titleText, titleFont, innerW, Dimensions.Dp(46));
        Txt.DrawWrapped(g, titleText, titleFont, Theme.Text, new RectangleF(cr.X + pad, y, innerW, titleH));
        y += titleH + Dimensions.Dp(10);

        string subText = "Click Update to download the update and restart Metrolist automatically.";
        int subH = Txt.MeasureWrappedHeight(subText, Theme.Body, innerW, Dimensions.Dp(38));
        Txt.DrawWrapped(g, subText, Theme.Body, Color.FromArgb(220, Theme.Muted), new RectangleF(cr.X + pad, y, innerW, subH));
        y += subH + Dimensions.Dp(14);

        Txt.Draw(g, "What's new", Theme.BodyBold, Theme.Text, new RectangleF(cr.X + pad, y, innerW, Dimensions.DpF(22f)), 0);
        y += Dimensions.Dp(24);

        int maxBodyH = Math.Max(Dimensions.Dp(32), notNowRect.Top - Dimensions.Dp(14) - y);
        Txt.DrawWrapped(g, whatsNewText, Theme.Small, Color.FromArgb(215, Theme.Muted), new RectangleF(cr.X + pad, y, innerW, maxBodyH), StringTrimming.EllipsisWord);

        // Text action buttons (Not now / Update)
        if (hoverBtn == 0 || pressedBtn == 0)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(pressedBtn == 0 ? 34 : 18, Theme.Accent)))
                Gfx.FillRoundF(g, notNowRect, notNowRect.Height * 0.5f, hb);
        }
        Txt.Draw(g, "Not now", Theme.BodyBold, Theme.Accent, notNowRect, 1);

        if (hoverBtn == 1 || pressedBtn == 1)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(pressedBtn == 1 ? 38 : 22, Theme.Accent)))
                Gfx.FillRoundF(g, updateRect, updateRect.Height * 0.5f, hb);
        }
        Txt.Draw(g, "Update", Theme.BodyBold, Theme.Accent, updateRect, 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        float p = Math.Max(0f, Math.Min(1f, sheetAnim));
        int yOff = (int)Math.Round((1f - p) * Dimensions.DpF(18f));
        ComputeRects(yOff);
        PaintBackdrop(e.Graphics, (int)Math.Round(135f * p));
        DrawCardContent(e.Graphics, cardRect);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Anim.Cancel(Anim.K(this, "updDlg"));
        base.Dispose(disposing);
    }
}
