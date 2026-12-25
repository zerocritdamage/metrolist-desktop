using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

// 1:1 port of ui/components/lyrics/LyricsShareDialog.kt & LyricsImageRenderer.kt
class LyricsShareDialog : M3DialogForm
{
    sealed class PreviewPanel : Control
    {
        public Track Track;
        public Bitmap Art;
        public List<string> Lines;
        public Color Accent;
        public int BgMode = 1; // 0 = Solid, 1 = Blurred artwork, 2 = Gradient
        public int BgColIdx = 0;
        public int TextColIdx = 0;
        public int SecColIdx = 0;
        public float TextSizeScale = 1.0f;

        readonly Rectangle[] modeRects = new Rectangle[3];
        Rectangle sizeMinusRect, sizeAutoRect, sizePlusRect;
        readonly Rectangle[] bgSwRects = new Rectangle[4];
        readonly Rectangle[] txtSwRects = new Rectangle[4];
        readonly Rectangle[] secSwRects = new Rectangle[4];

        static readonly string[] ModeLabels = { "Solid", "Blurred", "Gradient" };

        public Color[] BgSwatches()
        {
            return new Color[]
            {
                Color.FromArgb(20, 20, 28),
                Util.Lerp(Color.FromArgb(24, 24, 34), Accent, 0.35),
                Accent,
                Color.FromArgb(244, 244, 248)
            };
        }

        public Color[] TextSwatches()
        {
            return new Color[] { Color.White, Color.FromArgb(20, 20, 26), Color.FromArgb(255, 224, 130), Accent };
        }

        public Color[] SecSwatches()
        {
            return new Color[] { Accent, Color.FromArgb(190, 255, 255, 255), Color.FromArgb(180, 30, 30, 38), Color.FromArgb(100, 181, 246) };
        }

        public PreviewPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            for (int i = 0; i < modeRects.Length; i++)
            {
                if (modeRects[i].Contains(e.Location)) { BgMode = i; Invalidate(); return; }
            }
            if (sizeMinusRect.Contains(e.Location)) { TextSizeScale = Math.Max(0.75f, TextSizeScale - 0.1f); Invalidate(); return; }
            if (sizePlusRect.Contains(e.Location)) { TextSizeScale = Math.Min(1.35f, TextSizeScale + 0.1f); Invalidate(); return; }
            if (sizeAutoRect.Contains(e.Location)) { TextSizeScale = 1.0f; Invalidate(); return; }
            for (int i = 0; i < bgSwRects.Length; i++)
            {
                if (bgSwRects[i].Contains(e.Location)) { BgColIdx = i; Invalidate(); return; }
                if (txtSwRects[i].Contains(e.Location)) { TextColIdx = i; Invalidate(); return; }
                if (secSwRects[i].Contains(e.Location)) { SecColIdx = i; Invalidate(); return; }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : M3Dialogs.WindowBg);

            int ctrlH = Dimensions.Dp(126);
            float availH = Math.Max(140f, Height - ctrlH - Dimensions.DpF(10f));
            float cardSide = Math.Min(Width - Dimensions.DpF(16f), availH);
            RectangleF dst = new RectangleF((Width - cardSide) * 0.5f, Dimensions.DpF(4f), cardSide, cardSide);

            Color[] bgSw = BgSwatches();
            Color[] txtSw = TextSwatches();
            Color[] secSw = SecSwatches();
            RenderShareCard(g, dst, Track, Art, Lines, Accent, BgMode, bgSw[BgColIdx], txtSw[TextColIdx], secSw[SecColIdx], TextSizeScale, cardSide / 360f);

            int cy = (int)dst.Bottom + Dimensions.Dp(10);
            int pad = Dimensions.Dp(4);

            // Row 1: BgMode chips (Solid | Blurred | Gradient) + Text size (- Auto +)
            int chipH = Dimensions.Dp(26);
            int chipW = Dimensions.Dp(62);
            int cGap = Dimensions.Dp(4);
            for (int i = 0; i < 3; i++)
            {
                Rectangle mr = new Rectangle(pad + i * (chipW + cGap), cy, chipW, chipH);
                modeRects[i] = mr;
                bool act = BgMode == i;
                using (SolidBrush sb = new SolidBrush(act ? Theme.SecondaryContainer : Theme.SurfaceContainer))
                    Gfx.FillRoundF(g, mr, Dimensions.DpF(8f), sb);
                Txt.Draw(g, ModeLabels[i], Theme.SmallBold, act ? Theme.OnSecondaryContainer : Theme.Muted, mr, 1);
            }

            int btnSz = Dimensions.Dp(26);
            int autoW = Dimensions.Dp(44);
            sizePlusRect = new Rectangle(Width - pad - btnSz, cy, btnSz, chipH);
            sizeAutoRect = new Rectangle(sizePlusRect.X - cGap - autoW, cy, autoW, chipH);
            sizeMinusRect = new Rectangle(sizeAutoRect.X - cGap - btnSz, cy, btnSz, chipH);
            using (SolidBrush sb = new SolidBrush(Theme.SurfaceContainerHigh))
            {
                Gfx.FillRoundF(g, sizeMinusRect, Dimensions.DpF(8f), sb);
                Gfx.FillRoundF(g, sizeAutoRect, Dimensions.DpF(8f), sb);
                Gfx.FillRoundF(g, sizePlusRect, Dimensions.DpF(8f), sb);
            }
            Txt.Draw(g, "-", Theme.SmallBold, Theme.Text, sizeMinusRect, 1);
            Txt.Draw(g, "Auto", Theme.SmallBold, Math.Abs(TextSizeScale - 1.0f) < 0.02f ? Theme.Accent : Theme.Text, sizeAutoRect, 1);
            Txt.Draw(g, "+", Theme.SmallBold, Theme.Text, sizePlusRect, 1);

            // Row 2: 3 square-rounded (8dp) swatch groups (Bg | Text | Secondary)
            cy += chipH + Dimensions.Dp(10);
            int swGap = Dimensions.Dp(6);
            int colW = Width / 3;
            int swSz = Math.Min(Dimensions.Dp(24), Math.Max(Dimensions.Dp(16), (colW - Dimensions.Dp(8) - swGap * 3) / 4));
            DrawSwatchRow(g, pad, cy, "Card", bgSw, BgColIdx, bgSwRects, swSz, swGap);
            DrawSwatchRow(g, colW + pad, cy, "Text", txtSw, TextColIdx, txtSwRects, swSz, swGap);
            DrawSwatchRow(g, colW * 2 + pad, cy, "Accent", secSw, SecColIdx, secSwRects, swSz, swGap);
        }

        static void DrawSwatchRow(Graphics g, int x, int y, string lbl, Color[] cols, int selIdx, Rectangle[] rects, int swSz, int swGap)
        {
            Txt.Draw(g, lbl, Theme.LabelSmall, Theme.Muted, new RectangleF(x, y, Dimensions.Dp(110), Dimensions.Dp(16)), 0);
            int ry = y + Dimensions.Dp(18);
            float rad = Dimensions.DpF(8f);
            for (int i = 0; i < cols.Length; i++)
            {
                Rectangle r = new Rectangle(x + i * (swSz + swGap), ry, swSz, swSz);
                rects[i] = r;
                using (SolidBrush sb = new SolidBrush(cols[i]))
                    Gfx.FillRoundF(g, r, rad, sb);
                if (i == selIdx)
                {
                    using (GraphicsPath gp = Gfx.Round(r, (int)rad))
                    using (Pen p = new Pen(Theme.Accent, 2f))
                        g.DrawPath(p, gp);
                }
            }
        }
    }

    public static void RenderShareCard(Graphics g, RectangleF dst, Track track, Bitmap art, List<string> lines, Color accent,
        int bgMode, Color bgColor, Color textCol, Color secCol, float textSizeScale, float scale)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        float rad = 24f * scale;
        Bitmap useArt = art ?? (track != null ? ArtLoader.GetThumb(track.Src) : null);
        using (GraphicsPath gp = Gfx.RoundF(dst, rad))
        {
            if (bgMode == 1 && useArt != null)
            {
                GraphicsState st = g.Save();
                g.SetClip(gp);
                int blurW = Math.Max(24, (int)Math.Min(64, dst.Width / 12f));
                using (Bitmap tiny = new Bitmap(blurW, blurW))
                using (Graphics tg = Graphics.FromImage(tiny))
                {
                    tg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    tg.DrawImage(useArt, 0, 0, blurW, blurW);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(tiny, dst);
                }
                using (SolidBrush veil = new SolidBrush(Color.FromArgb(145, bgColor.R, bgColor.G, bgColor.B)))
                    g.FillRectangle(veil, dst);
                g.Restore(st);
            }
            else if (bgMode == 2)
            {
                Color cBot = Util.Lerp(bgColor, Color.Black, 0.38);
                using (LinearGradientBrush bgB = new LinearGradientBrush(dst, bgColor, cBot, LinearGradientMode.ForwardDiagonal))
                {
                    bgB.WrapMode = WrapMode.TileFlipXY;
                    g.FillPath(bgB, gp);
                }
            }
            else
            {
                using (SolidBrush sb = new SolidBrush(bgColor))
                    g.FillPath(sb, gp);
            }
        }

        Color mutedCol = Color.FromArgb(185, textCol.R, textCol.G, textCol.B);
        Color badgeBg = Color.FromArgb(44, secCol.R, secCol.G, secCol.B);

        float pad = 22f * scale;
        float artSz = (64f / 340f) * dst.Width;
        RectangleF artRf = new RectangleF(dst.X + pad, dst.Y + pad, artSz, artSz);
        if (useArt != null)
            Gfx.DrawRoundImage(g, useArt, Rectangle.Round(artRf), Math.Max(4, (int)Math.Round(12f * scale)));
        else
        {
            using (SolidBrush ab = new SolidBrush(badgeBg))
                Gfx.FillRoundF(g, artRf, 12f * scale, ab);
        }

        float tx = artRf.Right + 14f * scale;
        float tw = Math.Max(40f, dst.Right - pad - tx);
        string title = track != null ? (track.Title ?? "") : "";
        string artist = track != null ? track.ArtistShown : "";
        string joined = lines != null ? string.Join("\n", lines.ToArray()) : "";
        int lineCnt = lines != null ? Math.Max(1, lines.Count) : 1;
        float autoPt = lineCnt <= 2 ? 23f : (lineCnt <= 3 ? 20f : (lineCnt <= 4 ? 17.5f : 15.5f));
        float lyricsPx = Math.Max(10f, autoPt * textSizeScale * scale);

        using (Font tFont = new Font("Segoe UI Semibold", Math.Max(8f, 14f * scale), FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font aFont = new Font("Segoe UI", Math.Max(7f, 11.5f * scale), FontStyle.Regular, GraphicsUnit.Pixel))
        using (Font lFont = new Font("Segoe UI", lyricsPx, FontStyle.Bold, GraphicsUnit.Pixel))
        using (Font fFont = new Font("Segoe UI Semibold", Math.Max(7f, 11f * scale), FontStyle.Bold, GraphicsUnit.Pixel))
        {
            Txt.Draw(g, title, tFont, textCol, new RectangleF(tx, artRf.Y + artSz * 0.16f, tw, 22f * scale), 0);
            Txt.Draw(g, artist, aFont, mutedCol, new RectangleF(tx, artRf.Y + artSz * 0.50f, tw, 18f * scale), 0);

            float bodyTop = artRf.Bottom + 16f * scale;
            float footSz = 28f * scale;
            float bodyBot = dst.Bottom - pad - footSz - 12f * scale;
            RectangleF bodyR = new RectangleF(dst.X + pad, bodyTop, dst.Width - pad * 2f, Math.Max(40f, bodyBot - bodyTop));
            using (StringFormat sf = new StringFormat())
            using (SolidBrush lb = new SolidBrush(textCol))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisWord;
                g.DrawString(joined, lFont, lb, bodyR, sf);
            }

            RectangleF badgeR = new RectangleF(dst.X + pad, dst.Bottom - pad - footSz, footSz, footSz);
            using (SolidBrush bb = new SolidBrush(secCol))
                g.FillEllipse(bb, badgeR);
            float nIco = footSz * 0.54f;
            Ico.Draw(g, IK.Note, new RectangleF(badgeR.X + (footSz - nIco) * 0.5f, badgeR.Y + (footSz - nIco) * 0.5f, nIco, nIco), Theme.OnOf(secCol));
            Txt.Draw(g, "Metrolist", fFont, mutedCol, new RectangleF(badgeR.Right + 8f * scale, badgeR.Y, 120f * scale, footSz), 0);
        }
    }

    static Bitmap RenderExportBitmap(Track track, Bitmap art, List<string> lines, Color accent, PreviewPanel p)
    {
        int w = 2160;
        int h = 2160;
        Color[] bgSw = p.BgSwatches();
        Color[] txtSw = p.TextSwatches();
        Color[] secSw = p.SecSwatches();
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            RenderShareCard(g, new RectangleF(0, 0, w, h), track, art, lines, accent,
                p.BgMode, bgSw[p.BgColIdx], txtSw[p.TextColIdx], secSw[p.SecColIdx], p.TextSizeScale, w / 360f);
        }
        return bmp;
    }

    LyricsShareDialog(Track track, Bitmap art, List<string> lines, Color accent)
        : base("Share Lyrics", Dimensions.Dp(430), Dimensions.Dp(630))
    {
        int dlgW = ClientSize.Width;
        int dlgH = ClientSize.Height;

        int pad = Dimensions.Dp(16);
        int btnH = Dimensions.Dp(36);
        int botY = dlgH - btnH - Dimensions.Dp(14);
        int gap = Dimensions.Dp(8);
        int btnW = (dlgW - pad * 2 - gap * 2) / 3;

        PreviewPanel prev = new PreviewPanel();
        prev.Track = track;
        prev.Art = art;
        prev.Lines = lines ?? new List<string>();
        prev.Accent = accent;
        prev.SetBounds(pad, pad, dlgW - pad * 2, botY - pad - Dimensions.Dp(10));
        Controls.Add(prev);

        FlatBtn btnText = AddActionButton("Copy text", M3ButtonStyle.Outlined, pad, botY, btnW, btnH);
        btnText.Click += delegate
        {
            string body = string.Join(Environment.NewLine, prev.Lines.ToArray());
            if (track != null && !string.IsNullOrEmpty(track.Title))
                body += Environment.NewLine + "\u2014 " + track.Title + ", " + track.ArtistShown;
            try { Clipboard.SetText(body); } catch { }
            DialogResult = DialogResult.OK;
        };

        FlatBtn btnCopyImg = AddActionButton("Copy image", M3ButtonStyle.Tonal, pad + btnW + gap, botY, btnW, btnH);
        btnCopyImg.Click += delegate
        {
            using (Bitmap bmp = RenderExportBitmap(track, art, prev.Lines, accent, prev))
            {
                try { Clipboard.SetImage(bmp); } catch { }
            }
            DialogResult = DialogResult.OK;
        };

        FlatBtn btnSave = AddActionButton("Save PNG", M3ButtonStyle.Filled, pad + (btnW + gap) * 2, botY, btnW, btnH);
        btnSave.Click += delegate
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "Save Lyrics Card";
                sfd.Filter = "PNG Image (*.png)|*.png";
                sfd.FileName = (track != null && !string.IsNullOrEmpty(track.Title) ? track.Title : "lyrics") + "_card.png";
                if (sfd.ShowDialog(ModalOwner) == DialogResult.OK)
                {
                    using (Bitmap bmp = RenderExportBitmap(track, art, prev.Lines, accent, prev))
                    {
                        try { bmp.Save(sfd.FileName, ImageFormat.Png); } catch { }
                    }
                    DialogResult = DialogResult.OK;
                }
            }
        };
    }

    public static void Show(IWin32Window owner, Track track, Bitmap art, List<string> lines, Color accent)
    {
        if (lines == null || lines.Count == 0) return;
        using (LyricsShareDialog dlg = new LyricsShareDialog(track, art, lines, accent))
            dlg.ShowDialog(owner);
    }
}
