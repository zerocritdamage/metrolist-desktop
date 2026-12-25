using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

enum M3SnackbarTone
{
    Standard = 0,
    Accent = 1,
    Error = 2
}

// Material 3 Snackbar / Expressive Toast surface, countdown track, and action controls
// Specs: 48dp single-line / 68dp two-line container height, upstream 16dp extraSmall shape (or 4dp classic).
static class M3Snackbar
{
    public static int SingleLineHeightPx { get { return Dimensions.Dp(48f); } }
    public static int TwoLineHeightPx { get { return Dimensions.Dp(68f); } }
    public static float CornerRadiusPx { get { return Dimensions.DpF(16f); } }
    public static float ClassicCornerRadiusPx { get { return Dimensions.DpF(4f); } }

    public static void ApplyRoundedRegion(Control ctrl, float radiusPx)
    {
        if (ctrl == null || ctrl.Width <= 2 || ctrl.Height <= 2) return;
        Region prev = ctrl.Region;
        try
        {
            using (GraphicsPath gp = Gfx.RoundF(new RectangleF(0f, 0f, ctrl.Width, ctrl.Height), Math.Max(0f, radiusPx)))
                ctrl.Region = new Region(gp);
        }
        catch { }
        if (prev != null && prev != ctrl.Region)
        {
            try { prev.Dispose(); } catch { }
        }
    }

    public static void DrawContainer(Graphics g, RectangleF bounds, M3SnackbarTone tone, float cornerRadiusPx, bool drawBorder)
    {
        if (g == null || bounds.Width <= 2f || bounds.Height <= 2f) return;
        float rad = Math.Max(0f, cornerRadiusPx);
        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        using (SolidBrush bg = new SolidBrush(Theme.SurfaceContainerHigh))
            Gfx.FillRoundF(g, bounds, rad, bg);

        if (drawBorder)
        {
            Color borderCol = tone == M3SnackbarTone.Error
                ? Color.FromArgb(170, Theme.Error)
                : (tone == M3SnackbarTone.Accent ? Color.FromArgb(95, Theme.Accent) : Theme.OutlineVariant);
            RectangleF borderRect = new RectangleF(
                bounds.X + 0.75f, bounds.Y + 0.75f,
                Math.Max(4f, bounds.Width - 1.5f),
                Math.Max(4f, bounds.Height - 1.5f));
            using (GraphicsPath bp = Gfx.RoundF(borderRect, Math.Max(1f, rad - 0.75f)))
            using (Pen bd = new Pen(borderCol, 1.25f))
                g.DrawPath(bd, bp);
        }

        g.Restore(st);
    }

    public static void DrawCountdownBar(Graphics g, RectangleF bounds, float remainingFraction, M3SnackbarTone tone)
    {
        if (g == null || bounds.Width <= 24f) return;
        float frac = remainingFraction < 0f ? 0f : (remainingFraction > 1f ? 1f : remainingFraction);
        float barInset = Dimensions.DpF(16f);
        float barW = Math.Max(20f, bounds.Width - barInset * 2f);
        float barH = Dimensions.DpF(2f);
        float bottomPad = Dimensions.DpF(6f);
        float barY = bounds.Bottom - barH - bottomPad;
        Color activeCol = tone == M3SnackbarTone.Error ? Theme.Error : Theme.Accent;
        Color trackCol = Color.FromArgb(45, Theme.OutlineVariant);
        M3ProgressIndicators.DrawLinear(
            g,
            new RectangleF(bounds.X + barInset, barY, barW, barH),
            frac, frac, activeCol, trackCol, barH, false);
    }

    public static void DrawActionButton(
        Graphics g, RectangleF rect, string label, Font font,
        M3SnackbarTone tone, float hoverAmt, float pressAmt)
    {
        if (g == null || rect.Width <= 2f || rect.Height <= 2f) return;
        if (tone == M3SnackbarTone.Error)
        {
            M3Buttons.DrawButton(
                g, rect, label, font, null, false,
                Theme.ErrorContainer, Theme.OnErrorContainer, Color.Transparent,
                -1f, Dimensions.DpF(16f), hoverAmt, pressAmt, true, false);
        }
        else if (tone == M3SnackbarTone.Accent)
        {
            M3Buttons.DrawButton(g, rect, label, font, null, false, M3ButtonStyle.Filled, hoverAmt, pressAmt, true);
        }
        else
        {
            M3Buttons.DrawButton(g, rect, label, font, null, false, M3ButtonStyle.Tonal, hoverAmt, pressAmt, true);
        }
    }

    public static void DrawDismissButton(Graphics g, RectangleF rect, float hoverAmt, float pressAmt)
    {
        if (g == null || rect.Width <= 2f || rect.Height <= 2f) return;
        float icoSz = Math.Min(Dimensions.DpF(14f), Math.Max(Dimensions.DpF(10f), rect.Height * 0.5f));
        M3Buttons.DrawIconButton(
            g, rect, IK.Close, false, M3IconButtonStyle.Standard, false,
            hoverAmt, pressAmt, true, icoSz);
    }

#if METROLIST_DEV
    public static void DrawCompactSnackbar(
        Graphics g, RectangleF bounds, string message, string actionLabel,
        Font msgFont, Font actionFont, M3SnackbarTone tone, float remainingFraction,
        float actionHover, float closeHover,
        out RectangleF actionRect, out RectangleF closeRect)
    {
        actionRect = RectangleF.Empty;
        closeRect = RectangleF.Empty;
        if (g == null || bounds.Width <= 20f || bounds.Height <= 20f) return;

        DrawContainer(g, bounds, tone, CornerRadiusPx, true);
        if (remainingFraction >= 0f)
            DrawCountdownBar(g, bounds, remainingFraction, tone);

        float contentH = remainingFraction >= 0f ? Math.Max(Dimensions.DpF(24f), bounds.Height - Dimensions.DpF(8f)) : bounds.Height;
        float padX = Dimensions.DpF(12f);
        float closeSz = Dimensions.DpF(24f);
        closeRect = new RectangleF(
            bounds.Right - padX - closeSz,
            bounds.Y + (contentH - closeSz) * 0.5f,
            closeSz,
            closeSz);
        DrawDismissButton(g, closeRect, closeHover, 0f);

        float rightEdge = closeRect.X - Dimensions.DpF(6f);
        if (!string.IsNullOrEmpty(actionLabel))
        {
            float uw = Math.Max(Dimensions.DpF(52f), Txt.Measure(actionLabel, actionFont) + Dimensions.DpF(20f));
            float uh = Math.Min(Dimensions.DpF(28f), Math.Max(Dimensions.DpF(22f), contentH - Dimensions.DpF(12f)));
            actionRect = new RectangleF(rightEdge - uw, bounds.Y + (contentH - uh) * 0.5f, uw, uh);
            DrawActionButton(g, actionRect, actionLabel, actionFont, tone, actionHover, 0f);
            rightEdge = actionRect.X - Dimensions.DpF(8f);
        }

        float badgeSz = Dimensions.DpF(26f);
        RectangleF badgeRf = new RectangleF(bounds.X + padX, bounds.Y + (contentH - badgeSz) * 0.5f, badgeSz, badgeSz);
        Color badgeBg = tone == M3SnackbarTone.Error ? Theme.ErrorContainer : Theme.PrimaryContainer;
        Color badgeFg = tone == M3SnackbarTone.Error ? Theme.OnErrorContainer : Theme.OnPrimaryContainer;
        using (SolidBrush ib = new SolidBrush(badgeBg))
            g.FillEllipse(ib, badgeRf);
        float infoIco = Dimensions.DpF(14f);
        Ico.Draw(g, IK.Info,
            new RectangleF(badgeRf.X + (badgeSz - infoIco) * 0.5f, badgeRf.Y + (badgeSz - infoIco) * 0.5f, infoIco, infoIco),
            badgeFg);

        float textX = badgeRf.Right + Dimensions.DpF(10f);
        float textW = Math.Max(30f, rightEdge - textX);
        Txt.Draw(g, message ?? "", msgFont, Theme.Text, new RectangleF(textX, bounds.Y, textW, contentH), 0);
    }
#endif
}
