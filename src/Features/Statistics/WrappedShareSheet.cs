using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

sealed partial class WrappedStoryOverlay
{
    bool shareOpen = false;
    bool shareOnlyMode = false;
    float shareAnim = 0f;
    bool sharePausedStory = false;
    int shareTargetIdx = WrappedCardRenderer.CompletePosterTarget;
    int shareHoverZone = 0;
    int sharePressedZone = 0;

    Bitmap sharePreviewBmp;
    int sharePreviewTarget = -1;
    int sharePreviewTheme = -1;
    int sharePreviewW = 0;
    int sharePreviewH = 0;
    WrappedSnapshot sharePreviewSnap;

    RectangleF shareDialogRect, shareCloseRect, sharePreviewRect, shareCopyRect, shareSaveRect;
    readonly RectangleF[] shareSwatchRects = new RectangleF[4];

    public void ShowWrappedShareOnly(Control host, WrappedSnapshot snap, int topInsetY)
    {
        if (IsDisposed || snap == null) return;
        ShowWrapped(host, snap, topInsetY);
        shareOnlyMode = true;
        curSlide = WrappedCardRenderer.SlideCount - 1;
        userPaused = true;
        storyFinished = true;
        sharePausedStory = false;
        UnsubscribeAnim();
        OpenShareSheet(WrappedCardRenderer.CompletePosterTarget);
    }

    void OpenShareSheet(int initialTarget)
    {
        if (snapshot == null || shareOpen) return;
        shareTargetIdx = (initialTarget >= 0 && initialTarget <= WrappedCardRenderer.CompletePosterTarget)
            ? initialTarget
            : WrappedCardRenderer.CompletePosterTarget;
        shareHoverZone = 0;
        sharePressedZone = 0;
        if (!userPaused)
        {
            sharePausedStory = true;
            userPaused = true;
            NotifyPauseChanged(true);
        }
        shareOpen = true;
        ComputeShareLayout();
        EnsureSharePreview();
        Anim.Cancel(Anim.K(this, "wrappedShare"));
        Anim.Run(Anim.K(this, "wrappedShare"), shareAnim, 1f, 200, Anim.OutQuart,
            delegate(float v) { if (!IsDisposed) { shareAnim = v; Invalidate(); } },
            delegate { if (!IsDisposed) { shareAnim = 1f; Invalidate(); } });
    }

    void CloseShareSheet(bool immediate)
    {
        if (!shareOpen && shareAnim <= 0.001f) return;
        shareOpen = false;
        shareHoverZone = 0;
        sharePressedZone = 0;
        Anim.Cancel(Anim.K(this, "wrappedShare"));
        Action resumeIfNeeded = delegate
        {
            DisposeSharePreview();
            if (shareOnlyMode)
            {
                shareOnlyMode = false;
                sharePausedStory = false;
                CloseOverlay(false);
                return;
            }
            if (sharePausedStory && !closing && Visible && !IsDisposed)
            {
                sharePausedStory = false;
                userPaused = false;
                NotifyPauseChanged(false);
                if (!storyFinished) SubscribeAnim();
            }
            else
            {
                sharePausedStory = false;
            }
            Invalidate();
        };
        if (immediate)
        {
            shareAnim = 0f;
            resumeIfNeeded();
            return;
        }
        Anim.Run(Anim.K(this, "wrappedShare"), shareAnim, 0f, 160, Anim.OutQuart,
            delegate(float v) { if (!IsDisposed) { shareAnim = Math.Max(0f, v); Invalidate(); } },
            delegate { if (!IsDisposed) { shareAnim = 0f; resumeIfNeeded(); } });
    }

    void DisposeSharePreview()
    {
        if (sharePreviewBmp != null)
        {
            try { sharePreviewBmp.Dispose(); } catch { }
            sharePreviewBmp = null;
        }
        sharePreviewTarget = -1;
        sharePreviewTheme = -1;
        sharePreviewW = 0;
        sharePreviewH = 0;
        sharePreviewSnap = null;
    }

    Bitmap EnsureSharePreview()
    {
        if (snapshot == null || sharePreviewRect.Width < 12f || sharePreviewRect.Height < 12f)
            return null;
        int pw = Math.Max(2, (int)Math.Round(sharePreviewRect.Width));
        int ph = Math.Max(2, (int)Math.Round(sharePreviewRect.Height));
        if (sharePreviewBmp != null &&
            sharePreviewSnap == snapshot &&
            sharePreviewTarget == shareTargetIdx &&
            sharePreviewTheme == themeIdx &&
            sharePreviewW == pw && sharePreviewH == ph)
            return sharePreviewBmp;

        DisposeSharePreview();

        // Render at full logical card size then bicubic-downsample so fonts never clamp at small preview sizes
        bool isComplete = (shareTargetIdx == WrappedCardRenderer.CompletePosterTarget);
        int srcW = 360;
        int srcH = isComplete ? 540 : 450;
        Bitmap bmp = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
        using (Bitmap full = new Bitmap(srcW, srcH, PixelFormat.Format32bppPArgb))
        {
            using (Graphics fg = Graphics.FromImage(full))
            {
                fg.Clear(Color.Transparent);
                WrappedCardRenderer.RenderPreviewTarget(fg, new RectangleF(0, 0, srcW, srcH), snapshot, shareTargetIdx, themeIdx);
            }
            using (Graphics pg = Graphics.FromImage(bmp))
            {
                pg.Clear(Color.Transparent);
                pg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                pg.SmoothingMode = SmoothingMode.HighQuality;
                pg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                pg.DrawImage(full, new Rectangle(0, 0, pw, ph), new Rectangle(0, 0, srcW, srcH), GraphicsUnit.Pixel);
            }
        }
        sharePreviewBmp = bmp;
        sharePreviewSnap = snapshot;
        sharePreviewTarget = shareTargetIdx;
        sharePreviewTheme = themeIdx;
        sharePreviewW = pw;
        sharePreviewH = ph;
        return sharePreviewBmp;
    }

    void ComputeShareLayout()
    {
        int W = Math.Max(220, Width);
        int H = Math.Max(340, Height);

        float dlgPadX = Dimensions.DpF(18f);
        float dlgPadTop = Dimensions.DpF(18f);
        float dlgPadBot = Dimensions.DpF(18f);
        float hdrH = Dimensions.DpF(32f);
        float hdrGap = Dimensions.DpF(12f);
        float actGapTop = Dimensions.DpF(18f);
        float actH = Dimensions.DpF(38f);

        float maxDlgW = Math.Min(W - Dimensions.DpF(28f), Dimensions.DpF(332f));
        float maxDlgH = Math.Max(300f, H - Dimensions.DpF(40f));
        float fixedV = dlgPadTop + hdrH + hdrGap + actGapTop + actH + dlgPadBot;
        float availPrevH = Math.Max(120f, maxDlgH - fixedV);
        float availPrevW = Math.Max(120f, maxDlgW - dlgPadX * 2f);

        float aspect = (shareTargetIdx == WrappedCardRenderer.CompletePosterTarget) ? (1080f / 1620f) : 0.80f;
        float pH = Math.Min(availPrevH, availPrevW / aspect);
        float pW = pH * aspect;
        if (pW > availPrevW) { pW = availPrevW; pH = pW / aspect; }

        float dlgW = maxDlgW;
        float dlgH = Math.Min(maxDlgH, fixedV + pH);
        shareDialogRect = new RectangleF((W - dlgW) * 0.5f, (H - dlgH) * 0.5f, dlgW, dlgH);
        float closeSz = Dimensions.DpF(32f);
        shareCloseRect = new RectangleF(shareDialogRect.Right - dlgPadX - closeSz, shareDialogRect.Y + dlgPadTop, closeSz, closeSz);
        sharePreviewRect = new RectangleF(shareDialogRect.X + (dlgW - pW) * 0.5f, shareDialogRect.Y + dlgPadTop + hdrH + hdrGap, pW, pH);

        float actY = shareDialogRect.Bottom - dlgPadBot - actH;
        float actCenterY = actY + actH * 0.5f;

        // 4 color theme dots on the LEFT of the bottom action row
        float dotSz = Dimensions.DpF(18f);
        float dotGap = Dimensions.DpF(8f);
        float swStartX = shareDialogRect.X + dlgPadX;
        float swY = actCenterY - dotSz * 0.5f;
        for (int i = 0; i < 4; i++)
            shareSwatchRects[i] = new RectangleF(swStartX + i * (dotSz + dotGap), swY, dotSz, dotSz);

        // Copy + Save pills on the RIGHT of the bottom action row
        float btnGap = Dimensions.DpF(8f);
        float saveW = Math.Max(Dimensions.DpF(78f), Txt.MeasureExact("Save", Theme.SmallBold) + Dimensions.DpF(40f));
        float copyW = Math.Max(Dimensions.DpF(78f), Txt.MeasureExact("Copy", Theme.SmallBold) + Dimensions.DpF(40f));
        shareSaveRect = new RectangleF(shareDialogRect.Right - dlgPadX - saveW, actY, saveW, actH);
        shareCopyRect = new RectangleF(shareSaveRect.Left - btnGap - copyW, actY, copyW, actH);
    }

    int ShareHitTest(Point pt)
    {
        if (shareCloseRect.Contains(pt)) return 1;
        if (shareCopyRect.Contains(pt)) return 2;
        if (shareSaveRect.Contains(pt)) return 3;
        for (int i = 0; i < 4; i++)
            if (RectangleF.Inflate(shareSwatchRects[i], 4f, 4f).Contains(pt)) return 10 + i;
        if (shareDialogRect.Contains(pt)) return 99;
        return 0;
    }

    void HandleShareMouseMove(Point pt)
    {
        int z = ShareHitTest(pt);
        int eff = (z == 99) ? 0 : z;
        Cursor = eff > 0 ? AppCursors.Hand : AppCursors.Default;
        if (eff != shareHoverZone)
        {
            shareHoverZone = eff;
            Invalidate();
        }
    }

    void HandleShareMouseDown(Point pt)
    {
        int z = ShareHitTest(pt);
        if (z == 0)
        {
            CloseShareSheet(false);
            return;
        }
        if (z != 99)
        {
            sharePressedZone = z;
            Invalidate();
        }
    }

    void HandleShareMouseUp(Point pt)
    {
        if (sharePressedZone == 0) return;
        int pz = sharePressedZone;
        sharePressedZone = 0;
        Invalidate();
        if (ShareHitTest(pt) != pz) return;

        if (pz == 1) { CloseShareSheet(false); return; }
        if (pz == 2) { CopyShareTarget(); return; }
        if (pz == 3) { SaveShareTarget(); return; }
        if (pz >= 10 && pz < 14)
        {
            int nextTheme = pz - 10;
            if (themeIdx != nextTheme)
            {
                themeIdx = nextTheme;
                InvalidateSlideCache();
                DisposeSharePreview();
                EnsureSharePreview();
                Invalidate();
            }
        }
    }

    void CopyShareTarget()
    {
        if (snapshot == null) return;
        try
        {
            using (Bitmap bmp = WrappedCardRenderer.RenderExportBitmap(snapshot, shareTargetIdx, themeIdx))
                Clipboard.SetImage(bmp);
            ShowToast("Copied to clipboard");
        }
        catch { ShowToast("Copy failed"); }
    }

    void SaveShareTarget()
    {
        if (snapshot == null) return;
        try
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "Save Wrapped Image";
                sfd.Filter = "PNG Image (*.png)|*.png";
                string suffix = (shareTargetIdx >= 0 && shareTargetIdx < WrappedCardRenderer.ExportTargetNames.Length)
                    ? WrappedCardRenderer.ExportTargetNames[shareTargetIdx] : "card";
                sfd.FileName = "metrolist_wrapped_" + suffix + ".png";
                if (sfd.ShowDialog(FindForm()) == DialogResult.OK)
                {
                    using (Bitmap bmp = WrappedCardRenderer.RenderExportBitmap(snapshot, shareTargetIdx, themeIdx))
                        bmp.Save(sfd.FileName, ImageFormat.Png);
                    ShowToast("Saved PNG");
                }
            }
        }
        catch { ShowToast("Save failed"); }
    }

    void PaintShareSheet(Graphics g, int outerAlpha)
    {
        float st = Math.Max(0f, Math.Min(1f, shareAnim));
        using (SolidBrush veil = new SolidBrush(Color.FromArgb((int)(outerAlpha * 0.66f * st), 0, 0, 0)))
            g.FillRectangle(veil, 0, 0, Width, Height);

        float sc = 0.92f + 0.08f * st;
        float cx = shareDialogRect.X + shareDialogRect.Width * 0.5f;
        float cy = shareDialogRect.Y + shareDialogRect.Height * 0.5f;

        GraphicsState gs = g.Save();
        if (Math.Abs(sc - 1f) > 0.001f)
        {
            g.TranslateTransform(cx, cy);
            g.ScaleTransform(sc, sc);
            g.TranslateTransform(-cx, -cy);
        }

        // Flat clean centered M3 dialog card (no fake offset shadow lip)
        float dlgRad = Dimensions.DpF(26f);
        using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(255f * st), Theme.SurfaceContainerHigh.R, Theme.SurfaceContainerHigh.G, Theme.SurfaceContainerHigh.B)))
            Gfx.FillRoundF(g, shareDialogRect, dlgRad, bg);
        using (Pen rim = new Pen(Color.FromArgb((int)(34f * st), Theme.Text.R, Theme.Text.G, Theme.Text.B), 1f))
        using (GraphicsPath gp = Gfx.RoundF(shareDialogRect, dlgRad))
            g.DrawPath(rim, gp);

        // Header: title + top-right Close icon button
        float dlgPadX = Dimensions.DpF(18f);
        float titleW = Math.Max(80f, shareCloseRect.Left - (shareDialogRect.X + dlgPadX) - Dimensions.DpF(8f));
        Txt.Draw(g, "Share listening statistics", Theme.TitleLarge, Color.FromArgb((int)(255f * st), Theme.Text.R, Theme.Text.G, Theme.Text.B),
            new RectangleF(shareDialogRect.X + dlgPadX, shareCloseRect.Y, titleW, shareCloseRect.Height), 0);
        M3Buttons.DrawIconButton(g, shareCloseRect, IK.Close, false,
            M3IconButtonStyle.Standard, false,
            shareHoverZone == 1 ? 1f : 0f, sharePressedZone == 1 ? 1f : 0f, true, Dimensions.DpF(18f));

        // Crisp bicubic-downsampled live preview card (no fake offset shadow lip)
        float pRad = Dimensions.DpF(10f);
        Bitmap pBmp = EnsureSharePreview();
        if (pBmp != null)
        {
            GraphicsState ps = g.Save();
            using (GraphicsPath pc = Gfx.RoundF(sharePreviewRect, pRad))
            {
                g.SetClip(pc, CombineMode.Intersect);
                g.DrawImageUnscaled(pBmp, (int)Math.Round(sharePreviewRect.X), (int)Math.Round(sharePreviewRect.Y));
            }
            g.Restore(ps);
            using (Pen prim = new Pen(Color.FromArgb((int)(40f * st), 255, 255, 255), 1f))
            using (GraphicsPath pc = Gfx.RoundF(sharePreviewRect, pRad))
                g.DrawPath(prim, pc);
        }

        // Bottom row: 4 color dots (left) + Copy / Save pills (right)
        Color[] swCols = WrappedCardRenderer.GetThemeSwatchColors(snapshot);
        for (int i = 0; i < 4; i++)
        {
            RectangleF sw = shareSwatchRects[i];
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(255f * st), swCols[i].R, swCols[i].G, swCols[i].B)))
                g.FillEllipse(sb, sw);
            if (i == themeIdx)
            {
                using (Pen rp = new Pen(Color.FromArgb((int)(255f * st), Theme.Accent.R, Theme.Accent.G, Theme.Accent.B), Dimensions.DpF(2f)))
                    g.DrawEllipse(rp, sw.X - 2.6f, sw.Y - 2.6f, sw.Width + 5.2f, sw.Height + 5.2f);
            }
            else if (shareHoverZone == 10 + i)
            {
                using (Pen hp = new Pen(Color.FromArgb((int)(128f * st), Theme.Text.R, Theme.Text.G, Theme.Text.B), 1.2f))
                    g.DrawEllipse(hp, sw.X - 2f, sw.Y - 2f, sw.Width + 4f, sw.Height + 4f);
            }
        }

        M3Buttons.DrawButton(g, shareCopyRect, "Copy", Theme.SmallBold, IK.Copy, false,
            M3ButtonStyle.Tonal, shareHoverZone == 2 ? 1f : 0f, sharePressedZone == 2 ? 1f : 0f, true);
        M3Buttons.DrawButton(g, shareSaveRect, "Save", Theme.SmallBold, IK.Download, false,
            M3ButtonStyle.Filled, shareHoverZone == 3 ? 1f : 0f, sharePressedZone == 3 ? 1f : 0f, true);

        g.Restore(gs);
    }
}
