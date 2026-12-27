using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

// Centered Material 3 floating dropzone card shown while dragging folders or audio files over Metrolist.
sealed class FileDropOverlay : SheetOverlayBase
{
    IK hintIcon = IK.CloudUpload;
    string hintTitle = "Drop folder to create playlist";
    string hintSub = "Folders become named playlists \u2022 Or drop audio files";

    public FileDropOverlay()
    {
        AllowDrop = true;
        Visible = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Anim.Cancel(Anim.K(this, "dropAnim"));
        base.Dispose(disposing);
    }

    public void ShowDropHint(Control host, IK icon, string title, string subtitle)
    {
        hintIcon = icon;
        hintTitle = title ?? "";
        hintSub = subtitle ?? "";
        closing = false;
        if (!Visible)
        {
            CaptureHostBackdrop(host);
            sheetAnim = 0f;
            Visible = true;
            BringToFront();
            WarmupSheetBeforeOpen();
        }
        RunSheetTween(this, "dropAnim", sheetAnim, 1f, 155, Anim.OutQuart,
            delegate(float v) { sheetAnim = v; }, null);
    }

    public void HideDropHint(bool immediate)
    {
        AnimateSheetClose("dropAnim", 120, immediate, false, null);
    }

    public override void CloseOverlay()
    {
        HideDropHint(false);
    }

    public override bool HandleEscape()
    {
        if (!Visible) return false;
        HideDropHint(true);
        return true;
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    Rectangle ComputeCardRect()
    {
        int cardW = Math.Max(Dimensions.Dp(220), Math.Min(Width - Dimensions.Dp(48), Dimensions.Dp(304)));
        int innerPadX = Dimensions.Dp(26);
        int innerPadY = Dimensions.Dp(26);
        int textW = Math.Max(120, cardW - innerPadX * 2);
        int titleH = Txt.MeasureWrappedHeight(hintTitle, Theme.TitleMedium, textW, Dimensions.Dp(26));
        int subH = string.IsNullOrEmpty(hintSub) ? 0 : Txt.MeasureWrappedHeight(hintSub, Theme.Small, textW, Dimensions.Dp(20));
        int badgeSz = Dimensions.Dp(56);
        int gap1 = Dimensions.Dp(14);
        int gap2 = subH > 0 ? Dimensions.Dp(6) : 0;
        int cardH = innerPadY + badgeSz + gap1 + titleH + gap2 + subH + innerPadY;

        int x = (Width - cardW) / 2;
        int y = (Height - cardH) / 2;
        return new Rectangle(x, y, cardW, cardH);
    }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        Rectangle cardRect = ComputeCardRect();
        bool ok = DescribeScaleModalGpu(cardRect, 10, 0.86f, 150f, 150f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            settledBounds.Width.ToString(), "x", settledBounds.Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.LightMode ? "1" : "0", "|",
            Theme.Accent.ToArgb().ToString(), "|",
            Theme.PrimaryContainer.ToArgb().ToString(), "|",
            Theme.OnPrimaryContainer.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|",
            Theme.Muted.ToArgb().ToString(), "|",
            M3Dialogs.ModalBg.ToArgb().ToString(), "|",
            ((int)hintIcon).ToString(), "|",
            hintTitle, "|", hintSub);
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintDropCard(g, ComputeCardRect());
    }

    void PaintDropCard(Graphics g, Rectangle cardRect)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        int innerPadX = Dimensions.Dp(26);
        int innerPadY = Dimensions.Dp(26);
        int textW = Math.Max(120, cardRect.Width - innerPadX * 2);
        int titleH = Txt.MeasureWrappedHeight(hintTitle, Theme.TitleMedium, textW, Dimensions.Dp(26));
        int subH = string.IsNullOrEmpty(hintSub) ? 0 : Txt.MeasureWrappedHeight(hintSub, Theme.Small, textW, Dimensions.Dp(20));
        int badgeSz = Dimensions.Dp(56);
        int gap1 = Dimensions.Dp(14);
        int gap2 = subH > 0 ? Dimensions.Dp(6) : 0;

        float cx = cardRect.X + cardRect.Width * 0.5f;
        RectangleF cardRf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);

        M3Dialogs.DrawModalSurface(g, cardRf, 1f, true);

        RectangleF innerRf = RectangleF.Inflate(cardRf, -Dimensions.DpF(10f), -Dimensions.DpF(10f));
        using (GraphicsPath dashPath = Gfx.RoundF(innerRf, Dimensions.DpF(19f)))
        using (Pen dp = new Pen(Color.FromArgb(135, Theme.Accent), Math.Max(1.2f, Dimensions.DpF(1.5f))))
        {
            dp.DashStyle = DashStyle.Dash;
            dp.DashPattern = new float[] { 5f, 4f };
            g.DrawPath(dp, dashPath);
        }

        RectangleF badgeRf = new RectangleF(cx - badgeSz * 0.5f, cardRf.Y + innerPadY, badgeSz, badgeSz);
        using (SolidBrush bb = new SolidBrush(Theme.PrimaryContainer))
            g.FillEllipse(bb, badgeRf);
        float icoSz = Dimensions.DpF(26f);
        Ico.Draw(g, hintIcon,
            new RectangleF(badgeRf.X + (badgeSz - icoSz) * 0.5f, badgeRf.Y + (badgeSz - icoSz) * 0.5f, icoSz, icoSz),
            Theme.OnPrimaryContainer);

        float ty = badgeRf.Bottom + gap1;
        using (StringFormat sf = new StringFormat())
        {
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            sf.Trimming = StringTrimming.EllipsisWord;
            using (SolidBrush tb = new SolidBrush(Theme.Text))
                g.DrawString(hintTitle, Theme.TitleMedium, tb, new RectangleF(cardRf.X + innerPadX, ty, textW, titleH), sf);
            if (subH > 0)
            {
                using (SolidBrush sb = new SolidBrush(Theme.Muted))
                    g.DrawString(hintSub, Theme.Small, sb, new RectangleF(cardRf.X + innerPadX, ty + titleH + gap2, textW, subH), sf);
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        float t = Util.Clamp01(sheetAnim);
        PaintBackdrop(g, (int)Math.Round(150f * t));
        if (t <= 0.01f) return;

        Rectangle cardRect = ComputeCardRect();
        int pad = Dimensions.Dp(10);
        Rectangle settled = Rectangle.Inflate(cardRect, pad, pad);
        if (settled.Width < 2 || settled.Height < 2) return;

        using (Bitmap off = new Bitmap(settled.Width, settled.Height, PixelFormat.Format32bppPArgb))
        {
            using (Graphics og = Graphics.FromImage(off))
            {
                og.Clear(Color.Transparent);
                og.TranslateTransform(-settled.X, -settled.Y);
                PaintDropCard(og, cardRect);
            }

            float sc = 0.86f + 0.14f * t;
            int dw = Math.Max(2, (int)Math.Round(settled.Width * sc));
            int dh = Math.Max(2, (int)Math.Round(settled.Height * sc));
            Rectangle dst = new Rectangle(
                settled.X + (settled.Width - dw) / 2,
                settled.Y + (settled.Height - dh) / 2,
                dw, dh);

            InterpolationMode oldInterp = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            try
            {
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ColorMatrix cm = new ColorMatrix();
                    cm.Matrix33 = t;
                    ia.SetColorMatrix(cm);
                    g.DrawImage(off, dst, 0, 0, off.Width, off.Height, GraphicsUnit.Pixel, ia);
                }
            }
            finally
            {
                g.InterpolationMode = oldInterp;
            }
        }
    }
}
