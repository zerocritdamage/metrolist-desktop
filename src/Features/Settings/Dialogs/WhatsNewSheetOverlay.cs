using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Post-update "What's new in Metrolist <ver>" Material 3 bottom sheet.
sealed class WhatsNewSheetOverlay : SheetOverlayBase
{
    public Action OnDismissed;

    string versionDisplay = "";
    List<AppUpdateOverlay.ChangelogBlock> blocks = new List<AppUpdateOverlay.ChangelogBlock>();
    Rectangle sheetRect;
    float scrollY;
    float scrollTargetY;
    float maxScrollY;
    readonly TouchScroller touchScroll = new TouchScroller();

    readonly List<AppUpdateOverlay.LinkHit> linkHits = new List<AppUpdateOverlay.LinkHit>();
    string hoverLinkUrl = "";
    string pressedLinkUrl = "";

    protected override bool SupportsGpuSheet { get { return true; } }

    public WhatsNewSheetOverlay()
    {
    }

    public void ShowWhatsNew(Control host, string version, string markdownBody)
    {
        if (host == null || host.IsDisposed) return;
        string cleanVer = UpdatesDialog.StripLeadingV(version);
        versionDisplay = string.IsNullOrEmpty(cleanVer) ? BuildInfo.AppVersion : cleanVer;
        blocks = AppUpdateOverlay.ParseChangelogMarkdown(markdownBody);
        if (blocks.Count == 0)
        {
            AppUpdateOverlay.ChangelogBlock fallback = new AppUpdateOverlay.ChangelogBlock();
            fallback.Kind = 0;
            fallback.Text = "Performance improvements, bug fixes, and updates.";
            blocks.Add(fallback);
        }

        scrollY = 0f;
        scrollTargetY = 0f;
        maxScrollY = 0f;
        hoverLinkUrl = "";
        pressedLinkUrl = "";
        touchScroll.Cancel();
        Anim.Cancel(Anim.K(this, "wnScroll"));

        CaptureHostBackdrop(host);
        ComputeSheetRect();
        AnimateSheetOpen("wnSheet", 0f, 220, null);
    }

    Rectangle ComputeSettledSheetRect()
    {
        int w = Math.Max(200, Width);
        int h = Math.Max(260, Height);
        int targetH = (int)Math.Round(h * 0.62f);
        targetH = Math.Max(Dimensions.Dp(260), Math.Min((int)(h * 0.78f), targetH));
        return new Rectangle(0, h - targetH, w, targetH);
    }

    void ComputeSheetRect()
    {
        Rectangle settled = ComputeSettledSheetRect();
        int slideY = (int)Math.Round((1f - Math.Max(0f, Math.Min(1f, sheetAnim))) * settled.Height);
        sheetRect = new Rectangle(settled.X, settled.Y + slideY, settled.Width, settled.Height);
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    void CloseOverlay(bool immediate)
    {
        touchScroll.Cancel();
        Anim.Cancel(Anim.K(this, "wnScroll"));
        AnimateSheetClose("wnSheet", 160, immediate, false, delegate
        {
            if (OnDismissed != null) OnDismissed();
        });
    }

    string HitTestLink(Point pt)
    {
        for (int i = 0; i < linkHits.Count; i++)
        {
            if (linkHits[i].Rect.Contains(pt.X, pt.Y))
                return linkHits[i].Url;
        }
        return null;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeSheetRect();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (closing || maxScrollY <= 0.5f) return;
        float delta = -(e.Delta / 120f) * Dimensions.DpF(56f);
        Anim.SmoothScrollF(this, "wnScroll", scrollY, ref scrollTargetY, delta, maxScrollY, 180, delegate(float v)
        {
            scrollY = v;
            Invalidate();
        });
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        if (MoveSheetDrag(e, delegate { pressedLinkUrl = ""; }, null)) return;
        if (touchScroll.MoveF(this, "wnScroll", e, ref scrollY, ref scrollTargetY, maxScrollY, 4, null, Invalidate,
            delegate(float raw, int dy) { if (raw < 0f && dy > 0 && touchScroll.StartScroll <= 0.5f) { BeginSheetDrag("wnSheet", e.Y, ComputeSettledSheetRect().Height, null); return true; } return false; }))
            return;

        string hitUrl = HitTestLink(e.Location);
        bool overHeader = sheetRect.Contains(e.Location) && e.Y <= sheetRect.Top + Dimensions.Dp(64);
        Cursor nextCur = !string.IsNullOrEmpty(hitUrl) ? AppCursors.Hand
            : (overHeader ? AppCursors.Grab : AppCursors.Default);
        if (Cursor != nextCur) Cursor = nextCur;
        string nextHover = hitUrl ?? "";
        if (!string.Equals(nextHover, hoverLinkUrl, StringComparison.Ordinal))
        {
            hoverLinkUrl = nextHover;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Cursor = AppCursors.Default;
        if (!string.IsNullOrEmpty(hoverLinkUrl))
        {
            hoverLinkUrl = "";
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        ComputeSheetRect();
        if (e.Y < sheetRect.Top)
        {
            CloseOverlay(false);
            return;
        }

        string hitUrl = HitTestLink(e.Location);
        if (!string.IsNullOrEmpty(hitUrl))
        {
            pressedLinkUrl = hitUrl;
            return;
        }

        int headerBottom = sheetRect.Top + Dimensions.Dp(64);
        touchScroll.Cancel();
        Anim.Cancel(Anim.K(this, "wnScroll"));

        if (e.Y <= headerBottom)
        {
            BeginSheetDrag("wnSheet", e.Y, ComputeSettledSheetRect().Height, null);
        }
        else if (maxScrollY > 0.5f)
        {
            touchScroll.Begin(this, "wnScroll", e.Location, scrollY, maxScrollY);
        }
        else
        {
            BeginPendingSheetDrag("wnSheet", e.Y, ComputeSettledSheetRect().Height, null);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (EndSheetDrag()) return;
        if (touchScroll.EndF(this, "wnScroll", ref scrollY, ref scrollTargetY, maxScrollY, delegate(float v) { scrollY = v; Invalidate(); }))
            return;
        if (!string.IsNullOrEmpty(pressedLinkUrl))
        {
            string url = pressedLinkUrl;
            pressedLinkUrl = "";
            if (string.Equals(HitTestLink(e.Location), url, StringComparison.Ordinal))
                AppUpdateOverlay.OpenSafeExternalUrl(url);
            return;
        }
        base.OnMouseUp(e);
    }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds,
        out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        Rectangle settled = ComputeSettledSheetRect();
        ComputeSheetRect();
        dimAlpha = M3BottomSheets.ScrimAlpha(sheetAnim);
        settledBounds = settled;
        drawBounds = sheetRect;
        sheetOpacity = 1f;
        contentSig = string.Concat(
            settled.Width, "|", settled.Height, "|",
            versionDisplay, "|", blocks.Count, "|",
            (int)Math.Round(scrollY), "|", hoverLinkUrl, "|",
            Theme.SheetBg().ToArgb(), "|", Theme.Accent.ToArgb(), "|",
            Theme.Text.ToArgb(), "|", Theme.LightMode ? 1 : 0);
        return true;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintSheetContents(g, settledBounds);
    }

    void PaintSheetContents(Graphics g, Rectangle sr)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        RectangleF sheetRf = new RectangleF(sr.X, sr.Y, sr.Width, sr.Height);
        M3BottomSheets.DrawSheetContainer(g, sheetRf, true);

        float handleW = M3BottomSheets.DragHandleWidthPx;
        float handleH = M3BottomSheets.DragHandleHeightPx;
        RectangleF handleRf = new RectangleF(
            sheetRf.X + (sheetRf.Width - handleW) * 0.5f,
            sheetRf.Y + Dimensions.DpF(12f),
            handleW, handleH);
        using (SolidBrush hb = new SolidBrush(Color.FromArgb(165, Theme.Accent)))
            Gfx.FillRoundF(g, handleRf, handleH * 0.5f, hb);

        int padX = Dimensions.Dp(20);
        float innerW = Math.Max(100f, sr.Width - padX * 2);
        string title = "What's new in Metrolist " + versionDisplay;
        Font titleFont = Theme.PxFont("Segoe UI Semibold", 16.5f, FontStyle.Bold);
        float titleY = handleRf.Bottom + Dimensions.DpF(14f);
        float titleH = Math.Max(Dimensions.DpF(26f), titleFont.GetHeight(g) * 1.15f);
        Txt.Draw(g, title, titleFont, Theme.Text, new RectangleF(sr.X + padX, titleY, innerW, titleH), 0);

        int bodyTop = (int)Math.Ceiling(titleY + titleH + Dimensions.DpF(10f));
        int bodyBot = Math.Max(bodyTop + 1, sr.Bottom);

        linkHits.Clear();
        GraphicsState clipSt = g.Save();
        g.SetClip(new Rectangle(sr.X, bodyTop, sr.Width, bodyBot - bodyTop), CombineMode.Intersect);
        float y = bodyTop - scrollY;
        for (int i = 0; i < blocks.Count; i++)
            y = AppUpdateOverlay.DrawRichBlock(g, blocks[i], sr.X + padX, y, innerW, bodyTop, bodyBot, linkHits, true, hoverLinkUrl);
        y += Dimensions.DpF(22f);
        maxScrollY = Math.Max(0f, (y + scrollY) - bodyBot);
        if (scrollY > maxScrollY) { scrollY = maxScrollY; scrollTargetY = maxScrollY; }
        g.Restore(clipSt);

        if (scrollY > 2f)
        {
            RectangleF topFade = new RectangleF(sr.X, bodyTop, sr.Width, Dimensions.DpF(12f));
            using (LinearGradientBrush lgb = new LinearGradientBrush(topFade, Theme.SheetBg(), Color.FromArgb(0, Theme.SheetBg()), LinearGradientMode.Vertical))
            {
                lgb.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(lgb, topFade);
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        ComputeSheetRect();
        PaintBackdrop(e.Graphics, M3BottomSheets.ScrimAlpha(sheetAnim));
        PaintSheetContents(e.Graphics, sheetRect);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            touchScroll.Cancel();
            Anim.Cancel(Anim.K(this, "wnSheet"));
            Anim.Cancel(Anim.K(this, "wnScroll"));
        }
        base.Dispose(disposing);
    }
}
