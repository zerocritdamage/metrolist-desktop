using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static partial class AboutArtistDialog
{
    sealed partial class AboutArtistOverlay
    {
        void DrawShimmerBox(Graphics g, Rectangle rect, int radius, double phase, int seed)
        {
            float pulse = 0.5f + 0.5f * (float)Math.Sin(phase + seed * 0.45);
            Color baseCol = Theme.SurfaceContainerHigh;
            Color hiCol = Theme.Hover(baseCol, Theme.Text, 0.08f);
            Color col = Util.Lerp(baseCol, hiCol, pulse);
            using (GraphicsPath gp = Gfx.Round(rect, Math.Max(2, radius)))
            using (SolidBrush sb = new SolidBrush(col))
                g.FillPath(sb, gp);
        }

        int DrawHeroPhoto(Graphics g, int areaX, int areaY, int areaW, int maxPhotoH, double shimmerPhase)
        {
            int cardW = Math.Min(Dimensions.Dp(400), areaW);
            int cardH = Math.Min(maxPhotoH, (int)Math.Round(cardW * 4.0 / 3.0));
            if (cardW <= 8 || cardH <= 8) return 0;

            Rectangle rect = new Rectangle(areaX + (areaW - cardW) / 2, areaY, cardW, cardH);
            int radius = Dimensions.Dp(24);
            bool isLoading;
            Bitmap bmp = GetHeroPhoto(out isLoading);

            using (GraphicsPath gp = Gfx.Round(rect, radius))
            {
                GraphicsState st = g.Save();
                g.SetClip(gp, CombineMode.Intersect);
                using (SolidBrush bg = new SolidBrush(Theme.SurfaceContainerHigh))
                    g.FillRectangle(bg, rect);

                if (bmp != null && bmp.Width > 0 && bmp.Height > 0)
                {
                    double dstA = (double)rect.Width / Math.Max(1, rect.Height);
                    double srcA = (double)bmp.Width / bmp.Height;
                    Rectangle src;
                    if (srcA > dstA)
                    {
                        int nw = Math.Max(1, (int)Math.Round(bmp.Height * dstA));
                        src = new Rectangle((bmp.Width - nw) / 2, 0, nw, bmp.Height);
                    }
                    else
                    {
                        int nh = Math.Max(1, (int)Math.Round(bmp.Width / dstA));
                        int ty = Math.Max(0, (int)Math.Round((bmp.Height - nh) * 0.22));
                        src = new Rectangle(0, ty, bmp.Width, nh);
                    }
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bmp, rect, src, GraphicsUnit.Pixel);
                }
                else if (isLoading)
                {
                    sawShimmer = true;
                    DrawShimmerBox(g, rect, radius, shimmerPhase, 0);
                }
                else
                {
                    float phIco = Dimensions.DpF(48f);
                    Ico.Draw(g, IK.Person, new RectangleF(rect.X + (rect.Width - phIco) * 0.5f, rect.Y + (rect.Height - phIco) * 0.5f, phIco, phIco), Theme.Muted);
                }
                g.Restore(st);
            }
            return cardH;
        }

        int PaintDetailsColumn(Graphics g, int padX, int y, int innerW, double shimmerPhase)
        {
            if (isLoadingLastFm && string.IsNullOrEmpty(lastfmListeners) && string.IsNullOrEmpty(lastfmBio) && tags.Count == 0 &&
                string.IsNullOrEmpty(audienceText) && string.IsNullOrEmpty(subsText) && string.IsNullOrEmpty(ytBioText))
            {
                sawShimmer = true;
                int halfW = Math.Max(80, (innerW - Dimensions.Dp(24)) / 2);
                for (int r = 0; r < 2; r++)
                {
                    for (int c = 0; c < 2; c++)
                    {
                        int sx = padX + c * (halfW + Dimensions.Dp(24));
                        int sy = y + r * Dimensions.Dp(62);
                        DrawShimmerBox(g, new Rectangle(sx, sy, (int)(halfW * 0.75f), Dimensions.Dp(28)), 6, shimmerPhase, r * 2 + c);
                        DrawShimmerBox(g, new Rectangle(sx, sy + Dimensions.Dp(34), (int)(halfW * 0.55f), Dimensions.Dp(16)), 5, shimmerPhase, r * 2 + c + 2);
                    }
                }
                y += Dimensions.Dp(136);
                DrawShimmerBox(g, new Rectangle(padX, y, Dimensions.Dp(96), Dimensions.Dp(24)), 6, shimmerPhase, 5);
                y += Dimensions.Dp(36);
                int chipW = Math.Max(60, (innerW - Dimensions.Dp(16)) / 3);
                for (int i = 0; i < 3; i++)
                    DrawShimmerBox(g, new Rectangle(padX + i * (chipW + Dimensions.Dp(8)), y, chipW, Dimensions.Dp(32)), Dimensions.Dp(16), shimmerPhase, 6 + i);
                y += Dimensions.Dp(54);
                DrawShimmerBox(g, new Rectangle(padX, y, (int)(innerW * 0.45f), Dimensions.Dp(24)), 6, shimmerPhase, 10);
                y += Dimensions.Dp(34);
                for (int l = 0; l < 5; l++)
                {
                    float lw = l == 4 ? 0.62f : 1f;
                    DrawShimmerBox(g, new Rectangle(padX, y + l * Dimensions.Dp(24), (int)(innerW * lw), Dimensions.Dp(15)), 5, shimmerPhase, 11 + l);
                }
                y += Dimensions.Dp(132);
                return y;
            }

            // 1. Stats 2-Column Open Grid
            List<KeyValuePair<string, string>> stats = new List<KeyValuePair<string, string>>();
            if (!string.IsNullOrEmpty(lastfmListeners))
                stats.Add(new KeyValuePair<string, string>(lastfmListeners, "Last.fm listeners"));
            if (!string.IsNullOrEmpty(lastfmPlaycount))
                stats.Add(new KeyValuePair<string, string>(lastfmPlaycount, "Last.fm scrobbles"));
            string audClean = CleanStatValue(audienceText, "monthly");
            if (!string.IsNullOrEmpty(audClean))
                stats.Add(new KeyValuePair<string, string>(audClean, "Monthly audience"));
            string subClean = CleanStatValue(subsText, "subscriber");
            if (!string.IsNullOrEmpty(subClean))
                stats.Add(new KeyValuePair<string, string>(subClean, "Subscribers"));

            if (stats.Count > 0)
            {
                int colGap = Dimensions.Dp(24);
                int colW = (innerW - colGap) / 2;
                int rowH = Dimensions.Dp(54);
                int rowGap = Dimensions.Dp(16);
                for (int i = 0; i < stats.Count; i++)
                {
                    int col = i % 2;
                    int row = i / 2;
                    int sx = padX + col * (colW + colGap);
                    int sy = y + row * (rowH + rowGap);
                    Txt.Draw(g, stats[i].Key, StatValueFont, Theme.Text, new RectangleF(sx, sy, colW, Dimensions.Dp(30)), 0);
                    Txt.Draw(g, stats[i].Value, StatLabelFont, Theme.Muted, new RectangleF(sx, sy + Dimensions.Dp(31), colW, Dimensions.Dp(20)), 0);
                }
                int rowCount = (stats.Count + 1) / 2;
                y += rowCount * (rowH + rowGap) + Dimensions.Dp(10);
            }

            // 2. Genres single-row horizontal scrollable pill chips
            if (tags.Count > 0)
            {
                Txt.Draw(g, "Genres", SectionFont, Theme.Text, new RectangleF(padX, y, innerW, Dimensions.Dp(26)), 0);
                y += Dimensions.Dp(34);
                int chipH = Dimensions.Dp(32);
                int chipGap = Dimensions.Dp(8);
                int chipRad = chipH / 2;
                genresRowRect = new Rectangle(padX, y, innerW, chipH);

                int totalChipsW = 0;
                int[] chipWidths = new int[tags.Count];
                for (int i = 0; i < tags.Count; i++)
                {
                    int textW = TextRenderer.MeasureText(tags[i], ChipFont, new Size(innerW, 100), TextFormatFlags.NoPadding).Width;
                    int cw = Math.Min(innerW, Math.Max(Dimensions.Dp(48), textW + Dimensions.Dp(28)));
                    chipWidths[i] = cw;
                    totalChipsW += cw + (i < tags.Count - 1 ? chipGap : 0);
                }
                genresMaxScrollX = Math.Max(0f, totalChipsW - innerW);
                Anim.ClampScrollF(this, "aagenres", ref genresScrollX, ref genresScrollTargetX, genresMaxScrollX);

                GraphicsState tagSt = g.Save();
                g.SetClip(genresRowRect, CombineMode.Intersect);
                int cx = padX - (int)Math.Round(genresScrollX);
                for (int i = 0; i < tags.Count; i++)
                {
                    int cw = chipWidths[i];
                    Rectangle cr = new Rectangle(cx, y, cw, chipH);
                    if (cr.Right >= genresRowRect.Left && cr.Left <= genresRowRect.Right)
                    {
                        using (GraphicsPath gp = Gfx.Round(cr, chipRad))
                        using (SolidBrush sb = new SolidBrush(Theme.SecondaryContainer))
                            g.FillPath(sb, gp);
                        Txt.Draw(g, tags[i], ChipFont, Theme.OnSecondaryContainer, cr, 1);
                    }
                    cx += cw + chipGap;
                }
                g.Restore(tagSt);
                y += chipH + Dimensions.Dp(22);
            }
            else
            {
                genresRowRect = Rectangle.Empty;
                genresMaxScrollX = 0f;
            }

            // 3. Last.fm biography
            if (!string.IsNullOrEmpty(lastfmBio))
            {
                Txt.Draw(g, "Last.fm biography", SectionFont, Theme.Text, new RectangleF(padX, y, innerW, Dimensions.Dp(26)), 0);
                y += Dimensions.Dp(32);
                Rectangle togR;
                lfmBioCardRect = DrawOpenExpandableBio(g, padX, y, innerW, lastfmBio, lfmBioExpanded, hoverKind == 2, out togR);
                lfmBioToggleRect = togR;
                y += lfmBioCardRect.Height + Dimensions.Dp(8);

                int rmTextW = TextRenderer.MeasureText("Read more on Last.fm", ToggleFont, new Size(innerW, 100), TextFormatFlags.NoPadding).Width;
                int rmW = Math.Min(innerW, rmTextW + Dimensions.Dp(16));
                lfmReadMoreRect = new Rectangle(padX, y, rmW, Dimensions.Dp(22));
                Color rmCol = hoverKind == 3 ? Theme.Hover(Theme.Accent, Color.White, 0.15f) : Theme.Accent;
                Txt.Draw(g, "Read more on Last.fm", ToggleFont, rmCol, new RectangleF(padX, y, innerW, Dimensions.Dp(22)), 0);
                y += Dimensions.Dp(38);
            }

            // 4. About (YouTube Music description)
            if (!string.IsNullOrEmpty(ytBioText) && !string.Equals(ytBioText, lastfmBio, StringComparison.OrdinalIgnoreCase))
            {
                Txt.Draw(g, "About", SectionFont, Theme.Text, new RectangleF(padX, y, innerW, Dimensions.Dp(26)), 0);
                y += Dimensions.Dp(32);
                Rectangle togR;
                bioCardRect = DrawOpenExpandableBio(g, padX, y, innerW, ytBioText, bioExpanded, hoverKind == 4, out togR);
                ytBioToggleRect = togR;
                y += bioCardRect.Height + Dimensions.Dp(24);
            }

            // 5. Similar artists (symmetric Material 3 TextButton links flush with padX)
            simDisplayNames.Clear();
            if (lastfmSimilar.Count > 0)
            {
                simDisplayNames.AddRange(lastfmSimilar);
            }
            else
            {
                for (int i = 0; i < ytSimilar.Count && simDisplayNames.Count < 6; i++)
                    if (!string.IsNullOrEmpty(ytSimilar[i].Key)) simDisplayNames.Add(ytSimilar[i].Key);
            }

            if (simDisplayNames.Count > 0)
            {
                string simHeader = lastfmSimilar.Count > 0 ? "Similar artists on Last.fm" : "Similar artists";
                Txt.Draw(g, simHeader, SectionFont, Theme.Text, new RectangleF(padX, y, innerW, Dimensions.Dp(26)), 0);
                y += Dimensions.Dp(32);
                int btnH = Dimensions.Dp(36);
                int rowStep = Dimensions.Dp(40);
                int btnPadX = Dimensions.Dp(12);
                for (int i = 0; i < simDisplayNames.Count; i++)
                {
                    string sName = simDisplayNames[i];
                    int textW = TextRenderer.MeasureText(sName, SimFont, new Size(innerW, 100), TextFormatFlags.NoPadding).Width;
                    int btnW = Math.Min(innerW, textW + btnPadX * 2);
                    Rectangle hitR = new Rectangle(padX, y, btnW, btnH);
                    simItemRects.Add(hitR);
                    bool hot = hoverKind == 5 && hoverIdx == i;
                    if (hot)
                    {
                        using (GraphicsPath gp = Gfx.Round(hitR, btnH / 2))
                        using (SolidBrush hb = new SolidBrush(Color.FromArgb(28, Theme.Accent)))
                            g.FillPath(hb, gp);
                    }
                    Color linkCol = hot ? Theme.Hover(Theme.Accent, Color.White, 0.14f) : Theme.Accent;
                    Txt.Draw(g, sName, SimFont, linkCol, hitR, 1);
                    y += rowStep;
                }
                y += Dimensions.Dp(16);
            }

            // 6. Total views
            string cleanViews = CleanStatValue(viewsText, "view");
            if (!string.IsNullOrEmpty(cleanViews))
            {
                Txt.Draw(g, "Total views", SectionFont, Theme.Text, new RectangleF(padX, y, innerW, Dimensions.Dp(26)), 0);
                y += Dimensions.Dp(30);
                Txt.Draw(g, cleanViews, Theme.Body, Theme.Muted, new RectangleF(padX, y, innerW, Dimensions.Dp(22)), 0);
                y += Dimensions.Dp(32);
            }

            // 7. No-bio fallback hint
            if (!isLoadingLastFm && string.IsNullOrEmpty(lastfmBio) && string.IsNullOrEmpty(ytBioText))
            {
                int hintH = Dimensions.Dp(52);
                lfmHintRect = new Rectangle(padX, y, innerW, hintH);
                using (GraphicsPath gp = Gfx.Round(lfmHintRect, Dimensions.Dp(18)))
                using (SolidBrush sb = new SolidBrush(hoverKind == 6 ? Theme.SurfaceContainerHigh : Theme.SurfaceContainer))
                    g.FillPath(sb, gp);
                float hintIco = Dimensions.DpF(18f);
                Ico.Draw(g, IK.Info, new RectangleF(lfmHintRect.X + Dimensions.Dp(14), lfmHintRect.Y + (hintH - hintIco) * 0.5f, hintIco, hintIco), Theme.Accent);
                Txt.Draw(g, "View artist on Last.fm", Theme.SmallBold, Theme.Text,
                    new RectangleF(lfmHintRect.X + Dimensions.Dp(42), lfmHintRect.Y, lfmHintRect.Width - Dimensions.Dp(76), hintH), 0);
                Ico.Draw(g, IK.OpenInNew, new RectangleF(lfmHintRect.Right - Dimensions.Dp(30), lfmHintRect.Y + (hintH - hintIco) * 0.5f, hintIco, hintIco), Theme.Muted);
                y += hintH + Dimensions.Dp(16);
            }

            return y;
        }

        Rectangle DrawOpenExpandableBio(Graphics g, int x, int y, int w, string text, bool expanded, bool hotToggle, out Rectangle toggleRect)
        {
            toggleRect = Rectangle.Empty;
            SizeF fullSz = g.MeasureString(text, BioFont, w);
            float lineH = Math.Max(14f, BioFont.GetHeight(g));
            float collapsedMaxH = lineH * 6f + 2f;
            bool canExpand = fullSz.Height > collapsedMaxH + 4f;
            int drawTextH = (!canExpand || expanded)
                ? (int)Math.Ceiling(fullSz.Height) + 2
                : (int)Math.Ceiling(collapsedMaxH);

            Color textCol = Color.FromArgb(228, Theme.Text);
            using (StringFormat sf = new StringFormat())
            using (SolidBrush tb = new SolidBrush(textCol))
            {
                sf.Trimming = StringTrimming.EllipsisWord;
                g.DrawString(text, BioFont, tb, new RectangleF(x, y, w, drawTextH), sf);
            }

            int totalH = drawTextH;
            if (canExpand)
            {
                int togY = y + drawTextH + Dimensions.Dp(4);
                string togLabel = expanded ? "Show less" : "Show more";
                int togTextW = TextRenderer.MeasureText(togLabel, ToggleFont, new Size(w, 100), TextFormatFlags.NoPadding).Width;
                int togW = Math.Min(w, togTextW + Dimensions.Dp(16));
                int togH = Dimensions.Dp(22);
                toggleRect = new Rectangle(x, togY, togW, togH);
                Color togCol = hotToggle ? Theme.Hover(Theme.Accent, Color.White, 0.15f) : Theme.Accent;
                Txt.Draw(g, togLabel, ToggleFont, togCol, new RectangleF(x, togY, w, togH), 0);
                totalH = (togY - y) + togH;
            }
            return new Rectangle(x, y, w, totalH);
        }

        void PaintAboutTopBar(Graphics g, int W, int topH)
        {
            using (SolidBrush tb = new SolidBrush(Theme.Bg))
                g.FillRectangle(tb, new Rectangle(0, 0, W, topH));
            int bSz = Dimensions.Dp(40);
            float bIco = Dimensions.DpF(22f);
            backBtnRect = new Rectangle(Dimensions.Dp(12), (topH - bSz) / 2, bSz, bSz);
            if (hoverKind == 1)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, Theme.Text)))
                    g.FillEllipse(hb, backBtnRect);
            }
            Ico.Draw(g, IK.Back, new RectangleF(backBtnRect.X + (bSz - bIco) * 0.5f, backBtnRect.Y + (bSz - bIco) * 0.5f, bIco, bIco), Theme.Text);
            int titleX = backBtnRect.Right + Dimensions.Dp(10);
            Txt.DrawTopBarTitle(g, displayName, Theme.BigTitle, Theme.Text, titleX, 0f, Math.Max(60, W - titleX - Dimensions.Dp(16)), topH);
        }

        int PaintAboutVerticalBody(Graphics g, int W, int topH, int scrollVal, int animYVal, double shimmerPhase)
        {
            int padX = Dimensions.Dp(16);
            int innerW = Math.Max(200, W - padX * 2);

            simItemRects.Clear();
            genresRowRect = Rectangle.Empty;
            lfmBioCardRect = Rectangle.Empty;
            lfmBioToggleRect = Rectangle.Empty;
            lfmReadMoreRect = Rectangle.Empty;
            bioCardRect = Rectangle.Empty;
            ytBioToggleRect = Rectangle.Empty;
            lfmHintRect = Rectangle.Empty;

            int y = topH + Dimensions.Dp(8) - scrollVal + animYVal;
            int maxPhotoH = Dimensions.Dp(410);
            int heroH = DrawHeroPhoto(g, padX, y, innerW, maxPhotoH, shimmerPhase);
            if (heroH > 0) y += heroH + Dimensions.Dp(24);
            return PaintDetailsColumn(g, padX, y, innerW, shimmerPhase);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Direct2DEngine.IsActive && gpuDoc.HasResources) ReleaseGpuResources();
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Bg);

            int W = Width, H = Height;
            int topH = Dimensions.TopAppBarHeight;
            int padX = Dimensions.Dp(16);
            int innerW = Math.Max(200, W - padX * 2);

            sawShimmer = false;
            double shimmerPhase = shimmerWatch.ElapsedMilliseconds / 1000.0 * 4.2;
            float tAnim = Math.Max(0f, Math.Min(1f, openAnim));
            int animY = (int)Math.Round((1f - tAnim) * Dimensions.Dp(18));

            GraphicsState bodySt = g.Save();
            g.SetClip(new Rectangle(0, topH, W, Math.Max(1, H - topH)));

            bool wideLayout = W >= Dimensions.Dp(920);
            int endY;
            if (wideLayout)
            {
                simItemRects.Clear();
                genresRowRect = Rectangle.Empty;
                lfmBioCardRect = Rectangle.Empty;
                lfmBioToggleRect = Rectangle.Empty;
                lfmReadMoreRect = Rectangle.Empty;
                bioCardRect = Rectangle.Empty;
                ytBioToggleRect = Rectangle.Empty;
                lfmHintRect = Rectangle.Empty;

                int contentW = Math.Min(W - padX * 2, Dimensions.Dp(1200));
                int startX = (W - contentW) / 2;
                int leftW = Math.Min(Dimensions.Dp(420), Math.Max(Dimensions.Dp(260), (int)(contentW * 0.40f)));
                int colGap = Dimensions.Dp(32);
                int rightX = startX + leftW + colGap;
                int rightW = Math.Max(200, startX + contentW - rightX);
                int maxPhotoH = Math.Max(Dimensions.Dp(240), H - topH - bottomContentPad - Dimensions.Dp(28));
                DrawHeroPhoto(g, startX, topH + Dimensions.Dp(12) + animY, leftW, maxPhotoH, shimmerPhase);

                int y = topH + Dimensions.Dp(12) - scrollY + animY;
                endY = PaintDetailsColumn(g, rightX, y, rightW, shimmerPhase);
            }
            else
            {
                endY = PaintAboutVerticalBody(g, W, topH, scrollY, animY, shimmerPhase);
            }

            int totalContent = (endY + scrollY) - (topH + animY) + bottomContentPad + Dimensions.Dp(28);
            maxScrollY = Math.Max(0, totalContent - (H - topH));
            Anim.ClampScroll(this, "aascroll", ref scrollY, ref scrollTarget, maxScrollY);
            g.Restore(bodySt);

            PaintAboutTopBar(g, W, topH);
            EnsureShimmerTimer(sawShimmer);
        }

        static string CleanStatValue(string raw, string removeWord)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            int idx = s.IndexOf(removeWord, StringComparison.OrdinalIgnoreCase);
            if (idx > 0) s = s.Substring(0, idx).Trim();
            return s;
        }
    }
}
