using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Paint and rich changelog layout for AppUpdateOverlay.
partial class AppUpdateOverlay
{
    int ComputeFooterTop()
    {
        int ctaH = Dimensions.Dp(48);
        int padTop = Dimensions.Dp(12);
        int padBot = Dimensions.Dp(12);
        return Math.Max(Dimensions.Dp(120), Height - bottomContentPad - ctaH - padTop - padBot);
    }

    void ComputeShellRects(out int topBarH, out int footerTop)
    {
        int padX = Dimensions.Dp(20);
        topBarH = Dimensions.TopAppBarHeight;
        int bSz = Dimensions.Dp(40);
        backBtnRect = new Rectangle(Dimensions.Dp(12), (topBarH - bSz) / 2, bSz, bSz);

        int ctaH = Dimensions.Dp(48);
        footerTop = ComputeFooterTop();
        ctaBtnRect = new Rectangle(padX, footerTop + Dimensions.Dp(12), Math.Max(120, Width - padX * 2), ctaH);
    }

    static void DrawWrappedPlain(Graphics g, string text, Font font, Color col, RectangleF rf, bool center)
    {
        if (string.IsNullOrEmpty(text) || rf.Width <= 2f || rf.Height <= 2f) return;
        using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
        using (SolidBrush sb = new SolidBrush(col))
        {
            sf.FormatFlags = StringFormatFlags.LineLimit;
            sf.Trimming = StringTrimming.Word;
            sf.Alignment = center ? StringAlignment.Center : StringAlignment.Near;
            g.DrawString(text, font, sb, rf, sf);
        }
    }

    internal static float DrawRichBlock(Graphics g, ChangelogBlock blk, float x, float y, float width, int clipTop, int clipBot,
        List<LinkHit> hits, bool allowHover, string activeHoverUrl)
    {
        Font f;
        Color col = Theme.Text;
        float indent = 0f;
        float spaceAfter = Dimensions.DpF(8f);
        if (blk.Kind == 1)
        {
            f = Theme.PxFont("Segoe UI Semibold", 15f, FontStyle.Bold);
            spaceAfter = Dimensions.DpF(4f);
        }
        else if (blk.Kind == 2)
        {
            f = Theme.PxFont("Segoe UI Semibold", 13.5f, FontStyle.Bold);
            spaceAfter = Dimensions.DpF(5f);
        }
        else if (blk.Kind == 3)
        {
            f = Theme.Body;
            col = Color.FromArgb(232, Theme.Text);
            indent = Dimensions.DpF(14f);
            spaceAfter = Dimensions.DpF(6f);
        }
        else
        {
            f = Theme.Body;
            col = Color.FromArgb(228, Theme.Text);
            spaceAfter = Dimensions.DpF(7f);
        }

        float lineH = Math.Max(Dimensions.DpF(17f), f.GetHeight(g) * 1.18f);
        float textX = x + indent;
        float availW = Math.Max(40f, width - indent);
        if (blk.Kind == 3)
        {
            Txt.Draw(g, "\u2022", f, Theme.Muted, new RectangleF(x, y, indent, lineH), 0);
        }

        string text = blk.Text ?? "";
        List<LinkSpan> links = blk.Links;
        if (links == null || links.Count == 0)
        {
            float bh = Txt.MeasureWrappedHeight(text, f, (int)Math.Ceiling(availW), (int)Math.Ceiling(f.GetHeight(g))) + Dimensions.DpF(2f);
            if (y + bh >= clipTop && y <= clipBot)
                DrawWrappedPlain(g, text, f, col, new RectangleF(textX, y, availW, bh), false);
            return y + bh + spaceAfter;
        }

        // Token-by-token layout so @mentions and URLs wrap cleanly with exact clickable hit rects.
        float cx = textX;
        float cy = y;
        int pos = 0;
        Font linkFont = f;
        float spW = Math.Max(Dimensions.DpF(3.5f), Txt.MeasureExact(" ", f));
        while (pos < text.Length)
        {
            while (pos < text.Length && text[pos] == ' ')
            {
                if (cx > textX) cx += spW;
                pos++;
            }
            if (pos >= text.Length) break;

            LinkSpan activeLink = null;
            for (int li = 0; li < links.Count; li++)
            {
                if (pos >= links[li].Start && pos < links[li].Start + links[li].Length)
                {
                    activeLink = links[li];
                    break;
                }
            }

            int end;
            string token;
            if (activeLink != null)
            {
                end = activeLink.Start + activeLink.Length;
                token = text.Substring(pos, end - pos);
            }
            else
            {
                end = pos;
                while (end < text.Length && text[end] != ' ')
                {
                    bool hitLink = false;
                    for (int li = 0; li < links.Count; li++)
                    {
                        if (end == links[li].Start) { hitLink = true; break; }
                    }
                    if (hitLink) break;
                    end++;
                }
                token = text.Substring(pos, end - pos);
            }
            pos = end;

            float tokW = (float)Math.Ceiling(Txt.MeasureExact(token, linkFont));
            if (cx > textX && cx + tokW > textX + availW + 1f)
            {
                cx = textX;
                cy += lineH;
            }

            if (activeLink != null && tokW > availW)
            {
                // Long URLs break into chunks across lines
                int chunkStart = 0;
                while (chunkStart < token.Length)
                {
                    int take = Math.Max(1, token.Length - chunkStart);
                    while (take > 1 && Txt.MeasureExact(token.Substring(chunkStart, take), linkFont) > availW)
                        take--;
                    string part = token.Substring(chunkStart, take);
                    float pw = (float)Math.Ceiling(Txt.MeasureExact(part, linkFont));
                    RectangleF pr = new RectangleF(cx, cy, pw, lineH);
                    if (cy + lineH >= clipTop && cy <= clipBot)
                    {
                        bool isHot = allowHover && string.Equals(activeHoverUrl, activeLink.Url, StringComparison.Ordinal);
                        Color lc = isHot ? Theme.Accent : Theme.Text;
                        Txt.DrawExact(g, part, linkFont, lc, pr, 0);
                        using (Pen ul = new Pen(lc, Math.Max(1f, Dimensions.DpF(1f))))
                            g.DrawLine(ul, pr.X, pr.Bottom - Dimensions.DpF(2f), pr.Right, pr.Bottom - Dimensions.DpF(2f));
                        if (hits != null) hits.Add(new LinkHit { Rect = pr, Url = activeLink.Url });
                    }
                    chunkStart += take;
                    if (chunkStart < token.Length) { cx = textX; cy += lineH; }
                    else cx += pw;
                }
                continue;
            }

            RectangleF rf = new RectangleF(cx, cy, tokW, lineH);
            if (cy + lineH >= clipTop && cy <= clipBot)
            {
                if (activeLink != null)
                {
                    bool isHot = allowHover && string.Equals(activeHoverUrl, activeLink.Url, StringComparison.Ordinal);
                    Color lc = isHot ? Theme.Accent : Theme.Text;
                    Txt.DrawExact(g, token, linkFont, lc, rf, 0);
                    using (Pen ul = new Pen(lc, Math.Max(1f, Dimensions.DpF(1f))))
                        g.DrawLine(ul, rf.X, rf.Bottom - Dimensions.DpF(2f), rf.Right, rf.Bottom - Dimensions.DpF(2f));
                    if (hits != null) hits.Add(new LinkHit { Rect = rf, Url = activeLink.Url });
                }
                else
                {
                    Txt.DrawExact(g, token, f, col, rf, 0);
                }
            }
            cx += tokW;
        }
        return cy + lineH + spaceAfter;
    }

    string GetCtaLabel()
    {
        switch (state)
        {
            case UpdateScreenState.Checking: return "Checking...";
            case UpdateScreenState.UpToDate: return "Check for updates";
            case UpdateScreenState.Available:
                return (currentInfo != null && !string.IsNullOrEmpty(currentInfo.AssetUrl)) ? "Update" : "Open Releases";
            case UpdateScreenState.Downloading: return "Cancel";
            case UpdateScreenState.Installing: return "Install";
            case UpdateScreenState.FallbackSaved: return "Open Folder";
            case UpdateScreenState.Error: return "Try again";
            default: return "Check for updates";
        }
    }

    void DrawBottomCtaButton(Graphics g)
    {
        RectangleF rf = new RectangleF(ctaBtnRect.X, ctaBtnRect.Y, ctaBtnRect.Width, ctaBtnRect.Height);
        float rad = rf.Height * 0.5f;
        string label = GetCtaLabel();
        bool hov = hoverKind == 2;
        bool prs = pressedKind == 2;

        if (state == UpdateScreenState.Downloading)
        {
            Color fill = prs ? Color.FromArgb(30, Theme.Text) : (hov ? Color.FromArgb(16, Theme.Text) : Theme.Bg);
            using (SolidBrush sb = new SolidBrush(fill))
                Gfx.FillRoundF(g, rf, rad, sb);
            using (GraphicsPath p = Gfx.RoundF(new RectangleF(rf.X + 0.75f, rf.Y + 0.75f, rf.Width - 1.5f, rf.Height - 1.5f), rad))
            using (Pen pen = new Pen(Theme.OutlineVariant, Math.Max(1f, Dimensions.DpF(1.2f))))
                g.DrawPath(pen, p);
            Txt.Draw(g, label, Theme.BodyBold, Theme.Text, rf, 1);
            return;
        }

        if (state == UpdateScreenState.Checking || state == UpdateScreenState.Installing)
        {
            using (SolidBrush sb = new SolidBrush(Theme.SurfaceContainerHigh))
                Gfx.FillRoundF(g, rf, rad, sb);
            Txt.Draw(g, label, Theme.BodyBold, Color.FromArgb(115, Theme.Text), rf, 1);
            return;
        }

        Color baseCol = Theme.Accent;
        Color fillCol = M3Buttons.ApplyStateLayer(baseCol, Theme.OnAccent, hov ? 1f : 0f, prs ? 1f : 0f);
        using (SolidBrush sb = new SolidBrush(fillCol))
            Gfx.FillRoundF(g, rf, rad, sb);
        Txt.Draw(g, label, Theme.BodyBold, Theme.OnAccent, rf, 1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Bg);
        if (Width < 40 || Height < 80) return;

        int topBarH, footerTop;
        ComputeShellRects(out topBarH, out footerTop);
        int padX = Dimensions.Dp(20);
        float contentW = Math.Max(120f, Width - padX * 2);
        float slideY = (1f - Math.Max(0f, Math.Min(1f, openAnim))) * Dimensions.DpF(18f);

        linkHits.Clear();
        GraphicsState clipSt = g.Save();
        g.SetClip(new Rectangle(0, topBarH, Width, Math.Max(0, footerTop - topBarH)), CombineMode.Intersect);

        float y = topBarH + Dimensions.DpF(6f) + slideY - scrollY;

        string heading;
        if (state == UpdateScreenState.Downloading || state == UpdateScreenState.Installing) heading = "Installing the update";
        else if (state == UpdateScreenState.Available) heading = "Update available";
        else if (state == UpdateScreenState.FallbackSaved) heading = "Update downloaded";
        else heading = "App update";

        if (state == UpdateScreenState.UpToDate)
        {
            Font subFont = Theme.PxFont("Segoe UI Semibold", 15f, FontStyle.Bold);
            float subH = Math.Max(Dimensions.DpF(24f), subFont.GetHeight(g) * 1.15f);
            Txt.Draw(g, "Metrolist is up to date", subFont, Theme.Text, new RectangleF(padX, y, contentW, subH), 0);
            y += subH + Dimensions.DpF(14f);
        }
        else if (state == UpdateScreenState.Error)
        {
            Font subFont = Theme.PxFont("Segoe UI Semibold", 14f, FontStyle.Bold);
            float subH = Math.Max(Dimensions.DpF(22f), subFont.GetHeight(g) * 1.15f);
            Txt.Draw(g, "Could not check for updates", subFont, Theme.Error, new RectangleF(padX, y, contentW, subH), 0);
            y += subH + Dimensions.DpF(4f);
            if (!string.IsNullOrEmpty(errorMessage))
            {
                float eh = Txt.MeasureWrappedHeight(errorMessage, Theme.Small, (int)Math.Ceiling(contentW), (int)Math.Ceiling(Theme.Small.GetHeight(g))) + Dimensions.DpF(2f);
                DrawWrappedPlain(g, errorMessage, Theme.Small, Theme.Muted, new RectangleF(padX, y, contentW, eh), false);
                y += eh + Dimensions.DpF(12f);
            }
            else
            {
                y += Dimensions.DpF(10f);
            }
        }
        else if (state == UpdateScreenState.Checking || state == UpdateScreenState.Downloading || state == UpdateScreenState.Installing)
        {
            RectangleF barRf = new RectangleF(padX, y, contentW, Dimensions.DpF(14f));
            waveBarInvalidateRect = Rectangle.Inflate(Rectangle.Round(barRf), 4, 4);
            Color trackCol = Color.FromArgb(145, Theme.PrimaryContainer);
            float th = Dimensions.DpF(3.5f);
            if (state == UpdateScreenState.Downloading)
                M3ProgressIndicators.DrawLinearWavy(g, barRf, downloadProgress, waveElapsedSec, Theme.Accent, trackCol, th, true);
            else
                M3ProgressIndicators.DrawLinearWavyIndeterminate(g, barRf, waveElapsedSec, Theme.Accent, trackCol, th);
            y = barRf.Bottom + Dimensions.DpF(6f);

            if (!string.IsNullOrEmpty(statusCaption))
            {
                float capH = Txt.MeasureWrappedHeight(statusCaption, Theme.Small, (int)Math.Ceiling(contentW), (int)Math.Ceiling(Theme.Small.GetHeight(g))) + Dimensions.DpF(2f);
                DrawWrappedPlain(g, statusCaption, Theme.Small, Color.FromArgb(205, Theme.Text), new RectangleF(padX, y, contentW, capH), true);
                y += capH + Dimensions.DpF(12f);
            }
            else
            {
                y += Dimensions.DpF(10f);
            }
        }
        else if (state == UpdateScreenState.FallbackSaved && !string.IsNullOrEmpty(statusCaption))
        {
            float capH = Txt.MeasureWrappedHeight(statusCaption, Theme.Small, (int)Math.Ceiling(contentW), (int)Math.Ceiling(Theme.Small.GetHeight(g))) + Dimensions.DpF(2f);
            DrawWrappedPlain(g, statusCaption, Theme.Small, Theme.Muted, new RectangleF(padX, y, contentW, capH), false);
            y += capH + Dimensions.DpF(12f);
        }
        else if (state == UpdateScreenState.Available && !string.IsNullOrEmpty(statusCaption))
        {
            float capH = Txt.MeasureWrappedHeight(statusCaption, Theme.Small, (int)Math.Ceiling(contentW), (int)Math.Ceiling(Theme.Small.GetHeight(g))) + Dimensions.DpF(2f);
            DrawWrappedPlain(g, statusCaption, Theme.Small, Theme.Muted, new RectangleF(padX, y, contentW, capH), false);
            y += capH + Dimensions.DpF(12f);
        }

        // M3 Expressive Segmented Hero Card
        float outerR = Dimensions.DpF(20f);
        float innerR = Dimensions.DpF(4f);
        float cardGap = Dimensions.DpF(2.5f);
        float rowH = Dimensions.DpF(68f);
        float innerPadX = Dimensions.DpF(16f);
        float innerPadY = Dimensions.DpF(12f);
        Font lblFont = Theme.Small;
        Font valFont = Theme.PxFont("Segoe UI Semibold", 17f, FontStyle.Bold);

        bool showReleaseMeta = currentInfo != null &&
            (state == UpdateScreenState.Available || state == UpdateScreenState.Downloading ||
             state == UpdateScreenState.Installing || state == UpdateScreenState.FallbackSaved);

        string shownVer = showReleaseMeta && !string.IsNullOrEmpty(currentInfo.VersionDisplay)
            ? currentInfo.VersionDisplay : BuildInfo.AppVersion;

        RectangleF topCard = new RectangleF(padX, y, contentW, rowH);
        Gfx.FillRoundCornersF(g, topCard, outerR, outerR, innerR, innerR, Theme.Accent);
        Txt.Draw(g, "Metrolist version", lblFont, Color.FromArgb(210, Theme.OnAccent),
            new RectangleF(topCard.X + innerPadX, topCard.Y + innerPadY, topCard.Width - innerPadX * 2f, Dimensions.DpF(18f)), 0);
        Txt.Draw(g, shownVer, valFont, Theme.OnAccent,
            new RectangleF(topCard.X + innerPadX, topCard.Y + innerPadY + Dimensions.DpF(19f), topCard.Width - innerPadX * 2f, Dimensions.DpF(28f)), 0);
        y += rowH + cardGap;

        if (showReleaseMeta)
        {
            float halfW = (contentW - cardGap) * 0.5f;
            RectangleF leftCard = new RectangleF(padX, y, halfW, rowH);
            RectangleF rightCard = new RectangleF(padX + halfW + cardGap, y, contentW - halfW - cardGap, rowH);

            Gfx.FillRoundCornersF(g, leftCard, innerR, innerR, innerR, outerR, Theme.PrimaryContainer);
            Txt.Draw(g, "Update size", lblFont, Color.FromArgb(205, Theme.OnPrimaryContainer),
                new RectangleF(leftCard.X + innerPadX, leftCard.Y + innerPadY, leftCard.Width - innerPadX * 2f, Dimensions.DpF(18f)), 0);
            Txt.Draw(g, UpdatesDialog.FormatByteSize(currentInfo.AssetSizeBytes), valFont, Theme.OnPrimaryContainer,
                new RectangleF(leftCard.X + innerPadX, leftCard.Y + innerPadY + Dimensions.DpF(19f), leftCard.Width - innerPadX * 2f, Dimensions.DpF(28f)), 0);

            string dateStr = !string.IsNullOrEmpty(currentInfo.PublishedDate) ? currentInfo.PublishedDate : "\u2014";
            Gfx.FillRoundCornersF(g, rightCard, innerR, innerR, outerR, innerR, Theme.PrimaryContainer);
            Txt.Draw(g, "Date", lblFont, Color.FromArgb(205, Theme.OnPrimaryContainer),
                new RectangleF(rightCard.X + innerPadX, rightCard.Y + innerPadY, rightCard.Width - innerPadX * 2f, Dimensions.DpF(18f)), 0);
            Txt.Draw(g, dateStr, valFont, Theme.OnPrimaryContainer,
                new RectangleF(rightCard.X + innerPadX, rightCard.Y + innerPadY + Dimensions.DpF(19f), rightCard.Width - innerPadX * 2f, Dimensions.DpF(28f)), 0);
            y += rowH + Dimensions.DpF(20f);
        }
        else
        {
            RectangleF botCard = new RectangleF(padX, y, contentW, rowH);
            Gfx.FillRoundCornersF(g, botCard, innerR, innerR, outerR, outerR, Theme.PrimaryContainer);
            Txt.Draw(g, "Last successful update check", lblFont, Color.FromArgb(205, Theme.OnPrimaryContainer),
                new RectangleF(botCard.X + innerPadX, botCard.Y + innerPadY, botCard.Width - innerPadX * 2f, Dimensions.DpF(18f)), 0);
            Txt.Draw(g, UpdatesDialog.FormatCheckTime(lastCheckUtc), valFont, Theme.OnPrimaryContainer,
                new RectangleF(botCard.X + innerPadX, botCard.Y + innerPadY + Dimensions.DpF(19f), botCard.Width - innerPadX * 2f, Dimensions.DpF(28f)), 0);
            y += rowH + Dimensions.DpF(16f);
        }

        if (showReleaseMeta && changelogBlocks.Count > 0)
        {
            Font chTitleFont = Theme.PxFont("Segoe UI", 19f, FontStyle.Bold);
            float chH = Math.Max(Dimensions.DpF(28f), chTitleFont.GetHeight(g) * 1.15f);
            Txt.Draw(g, "Changelog", chTitleFont, Theme.Text, new RectangleF(padX, y, contentW, chH), 0);
            y += chH + Dimensions.DpF(8f);

            for (int i = 0; i < changelogBlocks.Count; i++)
                y = DrawRichBlock(g, changelogBlocks[i], padX, y, contentW, topBarH, footerTop, linkHits, hoverKind == 3, hoverLinkUrl);
            y += Dimensions.DpF(16f);
        }

        float totalContentH = (y + scrollY - slideY) - topBarH;
        float viewH = Math.Max(1f, footerTop - topBarH);
        maxScrollY = Math.Max(0f, totalContentH - viewH);
        if (scrollY > maxScrollY) { scrollY = maxScrollY; scrollTargetY = maxScrollY; }

        g.Restore(clipSt);

        // Pinned top bar
        using (SolidBrush bgb = new SolidBrush(Theme.Bg))
            g.FillRectangle(bgb, 0, 0, Width, topBarH);
        if (scrollY > 2f)
        {
            RectangleF topFade = new RectangleF(0f, topBarH, Width, Dimensions.DpF(10f));
            using (LinearGradientBrush lgb = new LinearGradientBrush(topFade, Theme.Bg, Color.FromArgb(0, Theme.Bg), LinearGradientMode.Vertical))
            {
                lgb.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(lgb, topFade);
            }
        }
        bool backEnabled = state != UpdateScreenState.Installing;
        RectangleF backFull = new RectangleF(backBtnRect.X + 0.5f, backBtnRect.Y + 0.5f, backBtnRect.Width - 1f, backBtnRect.Height - 1f);
        float backIcoSz = Math.Max(10f, backBtnRect.Width * (1f - 2f * 0.225f));
        M3Buttons.DrawIconButton(g, backFull, IK.Back, false, M3IconButtonStyle.Standard, false,
            (backEnabled && hoverKind == 1) ? 1f : 0f,
            (backEnabled && pressedKind == 1) ? 1f : 0f,
            backEnabled, backIcoSz);
        float titleX = backBtnRect.Right + Dimensions.DpF(10f);
        Txt.DrawTopBarTitle(g, heading, Theme.BigTitle, Theme.Text, titleX, 0f, Math.Max(80f, Width - titleX - Dimensions.DpF(16f)), topBarH);

        // Pinned bottom footer
        if (scrollY < maxScrollY - 2f)
        {
            RectangleF botFade = new RectangleF(0f, footerTop - Dimensions.DpF(12f), Width, Dimensions.DpF(12f));
            using (LinearGradientBrush lgb = new LinearGradientBrush(botFade, Color.FromArgb(0, Theme.Bg), Theme.Bg, LinearGradientMode.Vertical))
            {
                lgb.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(lgb, botFade);
            }
        }
        using (SolidBrush fbg = new SolidBrush(Theme.Bg))
            g.FillRectangle(fbg, 0, footerTop, Width, Math.Max(0, Height - footerTop));
        DrawBottomCtaButton(g);
    }
}
