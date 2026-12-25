using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Centered Material 3 confirmation modal for permanent profile data cleanup & uninstall.
sealed class UninstallConfirmOverlay : SheetOverlayBase
{
    public Action OnConfirmUninstall;
    public Action OnDismissed;

    string profileDir = "";
    string exeName = "Metrolist.exe";
    Rectangle cardRect, cancelRect, uninstallRect;
    int hoverBtn = -1;   // 0=Cancel, 1=Uninstall
    int pressedBtn = -1;

    protected override bool SupportsGpuSheet { get { return true; } }

    public void ShowUninstallModal(Control host, string profileDir, string exeName)
    {
        if (host == null || host.IsDisposed) return;
        this.profileDir = profileDir ?? "";
        this.exeName = string.IsNullOrEmpty(exeName) ? "Metrolist.exe" : exeName;
        hoverBtn = -1;
        pressedBtn = -1;
        CaptureHostBackdrop(host);
        ComputeRects(0);
        AnimateSheetOpen("uninstDlg", 0f, 180, null);
    }

    public override bool HandleEscape()
    {
        if (!Visible || closing) return false;
        CloseOverlay(false, delegate { if (OnDismissed != null) OnDismissed(); });
        return true;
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
        hoverBtn = -1;
        pressedBtn = -1;
        AnimateSheetClose("uninstDlg", 140, immediate, false, afterClose);
    }

    string Bullet1Text()
    {
        return profileDir + " (settings, playlists, downloads, caches, logs, cookies, data\\ & mpv-2.dll)";
    }

    string FooterNoteText()
    {
        return "Your external local music folders are untouched. Explorer will open selecting " + exeName + " after exit.";
    }

    void ComputeRects(int yOff)
    {
        int cardW = Math.Max(Dimensions.Dp(276), Math.Min(Math.Max(276, Width - Dimensions.Dp(36)), Dimensions.Dp(336)));
        int pad = Dimensions.Dp(22);
        int innerW = cardW - pad * 2;
        int hdrH = Dimensions.Dp(38);
        int bulletGap = Dimensions.Dp(6);
        int bulletIndent = Dimensions.Dp(12);
        int bulletW = Math.Max(60, innerW - bulletIndent);
        int btnH = Dimensions.Dp(36);

        string lead = "This permanently deletes all Metrolist data for this profile and exits:";
        int leadH = Txt.MeasureWrappedHeight(lead, Theme.Body, innerW, Dimensions.Dp(36));
        int b1H = Txt.MeasureWrappedHeight(Bullet1Text(), Theme.Small, bulletW, Dimensions.Dp(34));
        int b2H = Txt.MeasureWrappedHeight("Per-user URL protocol & startup keys in HKCU\\Software", Theme.Small, bulletW, Dimensions.Dp(20));
        int b3H = Txt.MeasureWrappedHeight("Temporary %TEMP%\\Metrolist_mpv_* folders", Theme.Small, bulletW, Dimensions.Dp(18));
        int noteH = Txt.MeasureWrappedHeight(FooterNoteText(), Theme.Small, innerW, Dimensions.Dp(32));

        int cardH = pad + hdrH + Dimensions.Dp(12) + leadH + Dimensions.Dp(10) +
                    b1H + bulletGap + b2H + bulletGap + b3H +
                    Dimensions.Dp(12) + noteH + Dimensions.Dp(18) + btnH + Dimensions.Dp(18);
        int x = (Width - cardW) / 2;
        int y = Math.Max(Dimensions.Dp(8), (Height - cardH) / 2 + yOff);
        cardRect = new Rectangle(x, y, cardW, cardH);

        int by = cardRect.Bottom - Dimensions.Dp(16) - btnH;
        int uniW = Math.Max(Dimensions.Dp(84), (int)Math.Ceiling(Txt.MeasureExact("Uninstall", Theme.BodyBold)) + Dimensions.Dp(28));
        int canW = Math.Max(Dimensions.Dp(68), (int)Math.Ceiling(Txt.MeasureExact("Cancel", Theme.BodyBold)) + Dimensions.Dp(22));
        uninstallRect = new Rectangle(cardRect.Right - pad - uniW, by, uniW, btnH);
        cancelRect = new Rectangle(uninstallRect.Left - Dimensions.Dp(8) - canW, by, canW, btnH);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects(0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        int next = cancelRect.Contains(e.Location) ? 0 : (uninstallRect.Contains(e.Location) ? 1 : -1);
        Cursor = (next >= 0 || !cardRect.Contains(e.Location)) ? AppCursors.Hand : AppCursors.Default;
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
        if (cancelRect.Contains(e.Location)) { pressedBtn = 0; Invalidate(); return; }
        if (uninstallRect.Contains(e.Location)) { pressedBtn = 1; Invalidate(); return; }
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
        if (prev == 0 && cancelRect.Contains(e.Location))
        {
            CloseOverlay(false, delegate { if (OnDismissed != null) OnDismissed(); });
            return;
        }
        if (prev == 1 && uninstallRect.Contains(e.Location))
        {
            Action cb = OnConfirmUninstall;
            CloseOverlay(true, delegate { if (cb != null) cb(); });
            return;
        }
        base.OnMouseUp(e);
    }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds,
        out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeRects(0);
        bool ok = DescribeScaleModalGpu(cardRect, 14, 0.94f, 148f, 112f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            settledBounds.Width, "x", settledBounds.Height, "|", Dimensions.ScaleVersion, "|",
            M3Dialogs.ModalBg.ToArgb(), "|", Theme.Error.ToArgb(), "|", Theme.ErrorContainer.ToArgb(), "|",
            Theme.Text.ToArgb(), "|", Theme.LightMode ? 1 : 0, "|",
            hoverBtn, "|", pressedBtn, "|", profileDir, "|", exeName);
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        ComputeRects(0);
        PaintCard(g);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        ComputeRects(0);
        PaintScaleModalFallback(g, cardRect, 0.94f, 148f, 112f, PaintCard);
    }

    void PaintCard(Graphics g)
    {
        RectangleF cardRf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        M3Dialogs.DrawModalSurface(g, cardRf, 1f, Dimensions.DpF(24f), true);

        int pad = Dimensions.Dp(22);
        int innerW = cardRect.Width - pad * 2;
        int x = cardRect.X + pad;
        int y = cardRect.Y + pad;

        // Top row: destructive icon badge + title
        int badgeSz = Dimensions.Dp(36);
        RectangleF badgeRf = new RectangleF(x, y, badgeSz, badgeSz);
        using (SolidBrush bb = new SolidBrush(Theme.ErrorContainer))
            Gfx.FillRoundF(g, badgeRf, Dimensions.DpF(12f), bb);
        float icoSz = Dimensions.DpF(20f);
        MaterialIcons.Draw(g, "delete",
            new RectangleF(badgeRf.X + (badgeSz - icoSz) * 0.5f, badgeRf.Y + (badgeSz - icoSz) * 0.5f, icoSz, icoSz),
            Theme.OnErrorContainer);

        Txt.Draw(g, "Uninstall & clean data?", Theme.TitleLarge, Theme.Text,
            new RectangleF(x + badgeSz + Dimensions.Dp(12), y, Math.Max(60, innerW - badgeSz - Dimensions.Dp(12)), badgeSz), 0);
        y += badgeSz + Dimensions.Dp(14);

        string lead = "This permanently deletes all Metrolist data for this profile and exits:";
        int leadH = Txt.MeasureWrappedHeight(lead, Theme.Body, innerW, Dimensions.Dp(36));
        Txt.DrawWrapped(g, lead, Theme.Body, Color.FromArgb(228, Theme.Text), new RectangleF(x, y, innerW, leadH));
        y += leadH + Dimensions.Dp(10);

        int bulletGap = Dimensions.Dp(6);
        int bulletIndent = Dimensions.Dp(12);
        int bulletW = Math.Max(60, innerW - bulletIndent);
        string[] bullets = new string[]
        {
            Bullet1Text(),
            "Per-user URL protocol & startup keys in HKCU\\Software",
            "Temporary %TEMP%\\Metrolist_mpv_* folders"
        };
        for (int i = 0; i < bullets.Length; i++)
        {
            int bh = Txt.MeasureWrappedHeight(bullets[i], Theme.Small, bulletW, Dimensions.Dp(20));
            Txt.Draw(g, "\u2022", Theme.Small, Theme.Muted, new RectangleF(x, y, bulletIndent, Dimensions.Dp(16)), 0);
            Txt.DrawWrapped(g, bullets[i], Theme.Small, Theme.Muted, new RectangleF(x + bulletIndent, y, bulletW, bh));
            y += bh + bulletGap;
        }
        y += Dimensions.Dp(6);

        string note = FooterNoteText();
        int noteH = Txt.MeasureWrappedHeight(note, Theme.Small, innerW, Dimensions.Dp(32));
        Txt.DrawWrapped(g, note, Theme.Small, Color.FromArgb(190, Theme.Muted), new RectangleF(x, y, innerW, noteH));

        // Cancel pill
        float cRad = cancelRect.Height * 0.5f;
        if (hoverBtn == 0 || pressedBtn == 0)
        {
            Color cBg = M3Buttons.ApplyStateLayer(Color.Transparent, Theme.Text, hoverBtn == 0 ? 1f : 0f, pressedBtn == 0 ? 1f : 0f);
            using (SolidBrush cb = new SolidBrush(cBg))
                Gfx.FillRoundF(g, cancelRect, cRad, cb);
        }
        Txt.Draw(g, "Cancel", Theme.BodyBold, Theme.Text, cancelRect, 1);

        // Destructive Uninstall pill
        Color uBase = Theme.LightMode ? Theme.Error : Theme.ErrorContainer;
        Color uFg = Theme.LightMode ? Color.White : Theme.OnErrorContainer;
        Color uBg = M3Buttons.ApplyStateLayer(uBase, uFg, hoverBtn == 1 ? 1f : 0f, pressedBtn == 1 ? 1f : 0f);
        using (SolidBrush ub = new SolidBrush(uBg))
            Gfx.FillRoundF(g, uninstallRect, uninstallRect.Height * 0.5f, ub);
        Txt.Draw(g, "Uninstall", Theme.BodyBold, uFg, uninstallRect, 1);
    }
}
