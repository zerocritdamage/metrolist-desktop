using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

partial class ExpressiveDrawerOverlay
{
    bool EnsureSheetCacheReady(int sx, int sy, int sw, int sh, int bodyViewTop, bool recordHitRects)
    {
        if (sw <= 0 || sh <= 0 || model == null) return false;
        if (sheetCacheBmp == null || sheetCacheDirty || sheetCacheW != sw || sheetCacheH != sh || (recordHitRects && !sheetCacheHasHits))
        {
            if (sheetCacheBmp == null || sheetCacheW != sw || sheetCacheH != sh)
            {
                if (sheetCacheBmp != null) sheetCacheBmp.Dispose();
                sheetCacheBmp = new Bitmap(sw, sh, PixelFormat.Format32bppPArgb);
                sheetCacheW = sw;
                sheetCacheH = sh;
            }
            using (Graphics cg = Graphics.FromImage(sheetCacheBmp))
            {
                cg.SmoothingMode = SmoothingMode.AntiAlias;
                cg.PixelOffsetMode = PixelOffsetMode.Half;
                cg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                cg.Clear(Color.Transparent);
                cg.TranslateTransform(-sx, -sy);
                PaintSheetContent(cg, sx, sy, sw, sh, bodyViewTop, bodyClipRect, recordHitRects);
            }
            sheetCacheDirty = false;
            sheetCacheHasHits = recordHitRects;
            sheetCacheGen++;
        }
        return sheetCacheBmp != null;
    }

    bool TryPresentDrawerGpu()
    {
        if (!Visible || Width < 10 || Height < 10 || DesignMode ||
            !Direct2DEngine.IsActive || Direct2DPresenter.IsInContentionBackoff)
            return false;
        if (model == null)
        {
            if (TryPaintSheetGpu(M3BottomSheets.ScrimAlpha(sheetAnim), null, Rectangle.Empty, "", 0))
            {
                ValidatePaintRect();
                return true;
            }
            return false;
        }
        int headerEndY, bodyViewTop, bodyViewBottom, totalBodyH;
        int sx = ComputeSheetGeometry(out headerEndY, out bodyViewTop, out bodyViewBottom, out totalBodyH);
        int sw = sheetRect.Width;
        int sy = sheetRect.Y;
        int sh = sheetRect.Height;
        int scrimA = M3BottomSheets.ScrimAlpha(sheetAnim);
        bool sliding = sheetAnim < 0.999f || sheetDrag.Active;
        if (EnsureSheetCacheReady(sx, sy, sw, sh, bodyViewTop, !sliding) &&
            TryPaintSheetGpu(scrimA, sheetCacheBmp, sheetRect, sw + "x" + sh, sheetCacheGen))
        {
            ValidatePaintRect();
            return true;
        }
        return false;
    }

    protected override void WarmupSheetBeforeOpen()
    {
        TryPresentDrawerGpu();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x000F && TryPresentDrawerGpu())
        {
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (model == null)
        {
            PaintBackdrop(g, M3BottomSheets.ScrimAlpha(sheetAnim));
            return;
        }

        int headerEndY, bodyViewTop, bodyViewBottom, totalBodyH;
        int sx = ComputeSheetGeometry(out headerEndY, out bodyViewTop, out bodyViewBottom, out totalBodyH);
        int sw = sheetRect.Width;
        int sy = sheetRect.Y;
        int sh = sheetRect.Height;
        int scrimA = M3BottomSheets.ScrimAlpha(sheetAnim);
        int sheetRadPx = (int)Math.Ceiling(M3BottomSheets.TopCornerRadiusPx);

        PaintBackdropExposed(g, scrimA, sheetRect, sheetRadPx);

        bool sliding = sheetAnim < 0.999f || sheetDrag.Active;
        if (sliding && sw > 0 && sh > 0)
        {
            if (sheetCacheBmp == null || sheetCacheDirty || sheetCacheW != sw || sheetCacheH != sh)
            {
                if (sheetCacheBmp == null || sheetCacheW != sw || sheetCacheH != sh)
                {
                    if (sheetCacheBmp != null) sheetCacheBmp.Dispose();
                    sheetCacheBmp = new Bitmap(sw, sh, PixelFormat.Format32bppPArgb);
                    sheetCacheW = sw;
                    sheetCacheH = sh;
                }
                int localBodyTop = bodyViewTop - sy;
                Rectangle localClip = new Rectangle(0, Math.Max(0, localBodyTop), sw, Math.Max(10, sh - localBodyTop));
                using (Graphics cg = Graphics.FromImage(sheetCacheBmp))
                {
                    cg.SmoothingMode = SmoothingMode.AntiAlias;
                    cg.PixelOffsetMode = PixelOffsetMode.Half;
                    cg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    cg.Clear(Color.Transparent);
                    PaintSheetContent(cg, 0, 0, sw, sh, localBodyTop, localClip, false);
                }
                sheetCacheDirty = false;
            }
            g.DrawImageUnscaled(sheetCacheBmp, sx, sy);
        }
        else
        {
            PaintSheetContent(g, sx, sy, sw, sh, bodyViewTop, bodyClipRect, true);
        }
    }

    void PaintSheetContent(Graphics g, int sx, int sy, int sw, int sh, int bodyViewTop, Rectangle clipRect, bool recordHitRects)
    {
        int pad = Dimensions.Dp(16);
        int innerW = Math.Max(140, sw - pad * 2);
        float cardOuterRad = Dimensions.DpF(20f);
        float cardInnerRad = Dimensions.DpF(4f);
        Color sheetBg = Theme.SheetBg();

        M3BottomSheets.DrawSheet(g, new RectangleF(sx, sy, sw, sh), true, true);

        if (recordHitRects)
        {
            likeBtnRect = Rectangle.Empty;
            playBtnRect = Rectangle.Empty;
            bioRect = Rectangle.Empty;
            artistHits.Clear();
            volSliderRect = Rectangle.Empty;
            volMuteRect = Rectangle.Empty;
        }

        // Scrollable Body Clip (starts directly beneath the fixed drag handle pill)
        GraphicsState bodyState = g.Save();
        g.SetClip(clipRect, CombineMode.Intersect);

        int groupGap = Dimensions.Dp(8);
        int y = bodyViewTop + Dimensions.Dp(4) - scrollY;
        int hdrInset = Dimensions.Dp(16);

        if (model.Header != null)
        {
            DrawerHeader h = model.Header;
            int artSz = h.IsArtist ? Dimensions.SheetArtistArtworkSize : Dimensions.SheetHeaderArtworkSize;
            Rectangle artR = new Rectangle(sx + pad + hdrInset, y, artSz, artSz);

            Bitmap artBmp = !string.IsNullOrEmpty(h.ImgKey) ? ArtLoader.GetThumb(h.ImgKey) : null;
            if (artBmp != null)
            {
                if (h.IsArtist)
                {
                    using (GraphicsPath poly = Gfx.BuildArtistPolygon(artR, h.Title))
                        Gfx.DrawPolygonImage(g, artBmp, poly, artR, 1f);
                }
                else
                {
                    Gfx.DrawRoundImage(g, artBmp, artR, Dimensions.Dp(8));
                }
            }
            else
            {
                if (h.IsArtist)
                {
                    using (GraphicsPath poly = Gfx.BuildArtistPolygon(artR, h.Title))
                    using (SolidBrush fb = new SolidBrush(Theme.SecondaryContainer))
                        g.FillPath(fb, poly);
                    float isz = artSz * 0.44f;
                    Ico.Draw(g, h.FallbackIcon, new RectangleF(artR.X + (artSz - isz) * 0.5f, artR.Y + (artSz - isz) * 0.5f, isz, isz), Theme.OnSecondaryContainer);
                }
                else if (h.ArtStyle >= 0)
                {
                    AutoPlaylistArt.Draw(g, artR, Dimensions.DpF(12f), h.ArtStyle, h.FallbackIcon, null);
                }
                else
                {
                    using (SolidBrush fb = new SolidBrush(Theme.SecondaryContainer))
                        Gfx.FillRoundF(g, artR, Dimensions.DpF(14f), fb);
                    float isz = artSz * 0.44f;
                    Ico.Draw(g, h.FallbackIcon, new RectangleF(artR.X + (artSz - isz) * 0.5f, artR.Y + (artSz - isz) * 0.5f, isz, isz), Theme.OnSecondaryContainer);
                }
            }

            // Trailing Header Action Buttons
            int hdrBtnSz = Dimensions.Dp(40);
            int rightEdge = sx + sw - pad - Dimensions.Dp(8);
            if (h.ShowPlay && h.OnPlay != null)
            {
                Rectangle pRect = new Rectangle(rightEdge - hdrBtnSz, y + (artSz - hdrBtnSz) / 2, hdrBtnSz, hdrBtnSz);
                if (recordHitRects) playBtnRect = pRect;
                Color pBg = hoverKind == 2 ? Theme.Hover(Theme.Accent, Theme.OnAccent, 0.12f) : Theme.Accent;
                using (SolidBrush pb = new SolidBrush(pBg))
                    Gfx.FillRoundF(g, pRect, hdrBtnSz * 0.5f, pb);
                float pIco = Dimensions.DpF(20f);
                Ico.Draw(g, IK.Play, new RectangleF(pRect.X + (hdrBtnSz - pIco) * 0.5f, pRect.Y + (hdrBtnSz - pIco) * 0.5f, pIco, pIco), Theme.OnAccent);
                rightEdge = pRect.Left - Dimensions.Dp(6);
            }
            if (h.ShowLike && h.OnLike != null)
            {
                Rectangle lRect = new Rectangle(rightEdge - hdrBtnSz, y + (artSz - hdrBtnSz) / 2, hdrBtnSz, hdrBtnSz);
                if (recordHitRects) likeBtnRect = lRect;
                Color lBg = hoverKind == 1 ? Theme.SurfaceContainerHighest : Theme.CardFill(false);
                float rad = h.IsLiked ? Dimensions.DpF(12f) : (hdrBtnSz * 0.5f);
                using (SolidBrush lb = new SolidBrush(lBg))
                    Gfx.FillRoundF(g, lRect, rad, lb);
                float lIco = Dimensions.DpF(20f);
                Ico.Draw(g, h.IsLiked ? IK.HeartFill : IK.Heart,
                    new RectangleF(lRect.X + (hdrBtnSz - lIco) * 0.5f, lRect.Y + (hdrBtnSz - lIco) * 0.5f, lIco, lIco),
                    h.IsLiked ? Theme.Accent : Theme.OnSecondaryContainer, h.IsLiked);
                rightEdge = lRect.Left - Dimensions.Dp(8);
            }

            int txtX = artR.Right + Dimensions.Dp(14);
            int txtW = Math.Max(60, rightEdge - txtX);
            Font tFont = h.IsArtist ? Theme.TitleLarge : Theme.TitleMedium;
            int titleH = h.IsArtist ? Dimensions.Dp(24) : Dimensions.Dp(20);
            int subH = Dimensions.Dp(18);
            int titleTop = y + Math.Max(Dimensions.Dp(2), (artSz - (titleH + subH)) / 2);
            int expOff = h.Explicit ? Dimensions.Dp(20) : 0;
            Txt.DrawExact(g, h.Title ?? "", tFont, Theme.Text, new RectangleF(txtX, titleTop, Math.Max(30, txtW - expOff), titleH), 0);
            if (h.Explicit)
            {
                float tw = Math.Min(txtW - expOff, Txt.MeasureExact(h.Title ?? "", tFont));
                Gfx.DrawExplicitBadge(g, txtX + tw + 6f, titleTop + 5f, Dimensions.DpF(14f), Theme.Muted, sheetBg);
            }

            int subY = titleTop + titleH;
            if (h.Artists != null && h.Artists.Count > 0 && h.OnArtistLinkClicked != null)
            {
                float dummyEnd;
                List<ArtistHit> aHits = Txt.LayoutArtists(h.Artists, Theme.Body, txtX, subY, txtW, subH, false, out dummyEnd);
                if (recordHitRects) artistHits = aHits;
                int hotArtIdx = hoverKind == 6 ? hoverIdx : -1;
                Txt.DrawArtists(g, aHits, Theme.Body, Theme.Muted, Theme.Accent, hotArtIdx, true);
            }
            else if (!string.IsNullOrEmpty(h.Subtitle))
            {
                Txt.DrawExact(g, h.Subtitle, Theme.Body, Theme.Muted, new RectangleF(txtX, subY, txtW, subH), 0);
            }

            y += artSz + Dimensions.Dp(12);

            if (!string.IsNullOrEmpty(h.Bio))
            {
                bool bioOverflows;
                int bioTextW = Math.Max(80, innerW - hdrInset * 2);
                int bioH = MeasureBioHeight(h.Bio, bioTextW, out bioOverflows);
                Rectangle bRect = new Rectangle(sx + pad + hdrInset, y, bioTextW, bioH);
                if (recordHitRects) bioRect = bRect;
                int toggleH = bioOverflows ? Dimensions.Dp(22) : 0;
                Rectangle bioTextR = new Rectangle(bRect.X, bRect.Y, bRect.Width, Math.Max(12, bRect.Height - toggleH));
                using (StringFormat bf = new StringFormat())
                using (SolidBrush bb = new SolidBrush(Theme.Muted))
                {
                    bf.Trimming = StringTrimming.EllipsisWord;
                    g.DrawString(h.Bio, Theme.Small, bb, bioTextR, bf);
                }
                if (bioOverflows)
                {
                    Color togCol = hoverKind == 5 ? Theme.Hover(Theme.Accent, Color.White, 0.15f) : Theme.Accent;
                    Txt.Draw(g, bioExpanded ? "Show less" : "Show more", Theme.SmallBold, togCol,
                        new RectangleF(bRect.X, bioTextR.Bottom + Dimensions.Dp(2), bRect.Width, toggleH - Dimensions.Dp(2)), 0);
                }
                y += bioH + Dimensions.Dp(8);
            }
        }

        // Volume Slider Card
        if (model.ShowVolume)
        {
            int volH = Dimensions.SheetVolumeCardHeight;
            Rectangle volCard = new Rectangle(sx + pad, y, innerW, volH);
            using (SolidBrush vb = new SolidBrush(Theme.CardFill(false)))
                Gfx.FillRoundF(g, volCard, cardOuterRad, vb);

            int muteSz = Dimensions.Dp(26);
            float volIco = Dimensions.DpF(18f);
            Rectangle vmRect = new Rectangle(volCard.X + Dimensions.Dp(14), volCard.Y + Dimensions.Dp(10), muteSz, muteSz);
            if (recordHitRects) volMuteRect = vmRect;
            Ico.Draw(g, (model.Muted || model.Volume <= 0) ? IK.Mute : IK.Volume,
                new RectangleF(vmRect.X + (muteSz - volIco) * 0.5f, vmRect.Y + (muteSz - volIco) * 0.5f, volIco, volIco),
                hoverKind == 7 ? Theme.Accent : Theme.Text);
            Txt.Draw(g, "Volume", Theme.TitleSmall, Theme.Text,
                new RectangleF(vmRect.Right + Dimensions.Dp(6), volCard.Y + Dimensions.Dp(11), Dimensions.Dp(120), Dimensions.Dp(24)), 0);

            int sliderY = volCard.Y + Dimensions.Dp(38);
            int sliderH = Dimensions.Dp(36);
            int pctW = Dimensions.Dp(40);
            int pctGap = Dimensions.Dp(10);
            Rectangle vsRect = new Rectangle(volCard.X + Dimensions.Dp(16), sliderY,
                Math.Max(Dimensions.Dp(80), volCard.Width - Dimensions.Dp(32) - pctW - pctGap), sliderH);
            if (recordHitRects) volSliderRect = vsRect;
            Txt.Draw(g, (model.Muted ? 0 : model.Volume) + "%", Theme.SmallBold, Theme.Muted,
                new RectangleF(vsRect.Right + pctGap, sliderY, pctW, sliderH), 2);

            double vFrac = (model.Muted ? 0 : model.Volume) / 100.0;
            M3Sliders.DrawThickSlider(g, vsRect, vFrac, Theme.Accent, Color.FromArgb(75, Theme.Muted), Theme.Accent,
                false, Dimensions.DpF(13f), Dimensions.DpF(32f), dragVol);
            y += volH + groupGap;
        }

        // Quick-Action Tile Row (PlayerMenuPrimaryActions)
        int tileCount = model.PrimaryActions != null ? Math.Min(3, model.PrimaryActions.Count) : 0;
        if (recordHitRects) tileRects = new Rectangle[tileCount];
        if (tileCount > 0)
        {
            int gap = 2;
            int tileW = (innerW - gap * (tileCount - 1)) / tileCount;
            int tileH = Dimensions.SheetPrimaryActionHeight;
            float tileIco = Dimensions.DpF(21f);
            for (int i = 0; i < tileCount; i++)
            {
                DrawerPrimaryAction pa = model.PrimaryActions[i];
                int tx = sx + pad + i * (tileW + gap);
                int tw = (i == tileCount - 1) ? (sx + pad + innerW - tx) : tileW;
                Rectangle tr = new Rectangle(tx, y, tw, tileH);
                if (recordHitRects) tileRects[i] = tr;

                bool hot = hoverKind == 3 && hoverIdx == i && pa.Enabled;
                float tMorph = pa.Enabled ? tileMorph.ValueFor(i) : 0f;
                Color baseBg = hot ? Theme.Hover(Theme.SecondaryContainer, Theme.OnSecondaryContainer, 0.08f) : Theme.SecondaryContainer;
                Color prsBg = Theme.Hover(Theme.SecondaryContainer, Theme.Accent, 0.24f);
                Color bg = tMorph > 0.001f ? Util.Lerp(baseBg, prsBg, tMorph) : baseBg;
                if (!pa.Enabled) bg = Color.FromArgb(130, bg);

                float lRad = i == 0 ? cardOuterRad : (cardInnerRad + (cardOuterRad - cardInnerRad) * tMorph);
                float rRad = i == tileCount - 1 ? cardOuterRad : (cardInnerRad + (cardOuterRad - cardInnerRad) * tMorph);
                using (GraphicsPath gp = Gfx.AsymRoundF(tr, lRad, rRad))
                using (SolidBrush tb = new SolidBrush(bg))
                    g.FillPath(tb, gp);

                Color fg = pa.Enabled ? Theme.OnSecondaryContainer : Color.FromArgb(120, Theme.Muted);
                float contentH = tileIco + Dimensions.DpF(5f) + Dimensions.DpF(16f);
                float icoY = tr.Y + (tileH - contentH) * 0.5f;
                Ico.Draw(g, pa.Icon, new RectangleF(tr.X + (tr.Width - tileIco) * 0.5f, icoY, tileIco, tileIco), fg);
                Txt.Draw(g, pa.Label, Theme.SmallBold, fg, new RectangleF(tr.X + 4, icoY + tileIco + Dimensions.DpF(5f), tr.Width - 8, Dimensions.Dp(16)), 1);
            }
            y += tileH + groupGap;
        }

        // Grouped Action Cards (PlayerMenuActionGroup)
        if (recordHitRects)
        {
            itemRects.Clear();
            flatItems.Clear();
            itemGroupIdx.Clear();
            itemIsFirst.Clear();
            itemIsLast.Clear();
        }

        if (model.Groups != null)
        {
            float rowIco = Dimensions.DpF(20f);
            int curFlatIdx = 0;
            for (int gi = 0; gi < model.Groups.Count; gi++)
            {
                DrawerActionGroup grp = model.Groups[gi];
                if (grp == null || grp.Items == null || grp.Items.Count == 0) continue;

                for (int ii = 0; ii < grp.Items.Count; ii++)
                {
                    DrawerActionItem it = grp.Items[ii];
                    int flatIdx = curFlatIdx++;
                    bool first = ii == 0;
                    bool last = ii == grp.Items.Count - 1;
                    int rh = string.IsNullOrEmpty(it.Subtitle) ? Dimensions.SheetRowHeight : Dimensions.SheetRowWithSubHeight;
                    Rectangle rr = new Rectangle(sx + pad, y, innerW, rh);
                    if (recordHitRects)
                    {
                        flatItems.Add(it);
                        itemGroupIdx.Add(gi);
                        itemIsFirst.Add(first);
                        itemIsLast.Add(last);
                        itemRects.Add(rr);
                    }

                    if (rr.Bottom >= clipRect.Top && rr.Top <= clipRect.Bottom)
                    {
                        bool hot = hoverKind == 4 && hoverIdx == flatIdx && it.Enabled;
                        float iMorph = it.Enabled ? itemMorph.ValueFor(flatIdx) : 0f;
                        Color restBg = hot ? Theme.Hover(Theme.CardFill(false), Theme.Text, 0.06f) : Theme.CardFill(false);
                        Color bg = it.IsChecked
                            ? (iMorph > 0.01f ? M3Buttons.ApplyStateLayer(Theme.SecondaryContainer, Theme.OnSecondaryContainer, 0f, iMorph * 0.45f) : Theme.SecondaryContainer)
                            : (iMorph > 0.001f ? Util.Lerp(restBg, Theme.CardFill(true), iMorph) : restBg);
                        if (!it.Enabled) bg = Color.FromArgb(145, bg);

                        M3Cards.DrawSegmentedItem(g, rr, first, last, cardOuterRad, cardInnerRad, bg, iMorph);

                        Color iconCol = !it.Enabled ? Color.FromArgb(110, Theme.Muted)
                            : (it.Danger ? Theme.Error : (it.IsChecked ? Theme.Accent : Theme.Text));
                        Color titleCol = !it.Enabled ? Color.FromArgb(120, Theme.Muted)
                            : (it.Danger ? Theme.Error : (it.IsChecked ? Theme.OnSecondaryContainer : Theme.Text));
                        Color subCol = !it.Enabled ? Color.FromArgb(100, Theme.Muted) : Theme.Muted;

                        bool hasLeading = it.HasSwatch || it.Icon != IK.None;
                        if (hasLeading)
                        {
                            float icoX = rr.X + Dimensions.DpF(16f);
                            float icoY = rr.Y + (rh - rowIco) * 0.5f;
                            if (it.HasSwatch)
                            {
                                using (SolidBrush swb = new SolidBrush(it.SwatchColor))
                                    g.FillEllipse(swb, icoX, icoY, rowIco, rowIco);
                            }
                            else
                            {
                                Ico.Draw(g, it.Icon, new RectangleF(icoX, icoY, rowIco, rowIco), iconCol);
                            }
                        }

                        int rightReserve = it.IsChecked ? Dimensions.Dp(40) : Dimensions.Dp(16);
                        int tx = rr.X + (hasLeading ? Dimensions.Dp(48) : Dimensions.Dp(18));
                        int tw = Math.Max(40, rr.Right - rightReserve - tx);
                        if (string.IsNullOrEmpty(it.Subtitle))
                        {
                            Txt.DrawExact(g, it.Title, Theme.BodyBold, titleCol, new RectangleF(tx, rr.Y, tw, rh), 0);
                        }
                        else
                        {
                            int tH = Dimensions.Dp(18);
                            int subRowH = Dimensions.Dp(16);
                            int tTop = (rh - (tH + subRowH)) / 2;
                            Txt.DrawExact(g, it.Title, Theme.BodyBold, titleCol, new RectangleF(tx, rr.Y + tTop, tw, tH), 0);
                            Txt.DrawExact(g, it.Subtitle, Theme.Small, subCol, new RectangleF(tx, rr.Y + tTop + tH, tw, subRowH), 0);
                        }

                        if (it.IsChecked)
                            Ico.Draw(g, IK.Check, new RectangleF(rr.Right - Dimensions.DpF(34f), rr.Y + (rh - Dimensions.DpF(18f)) * 0.5f, Dimensions.DpF(18f), Dimensions.DpF(18f)), Theme.Accent);
                    }

                    y += rh;
                    if (!last) y += 2;
                }
                y += groupGap;
            }
        }

        if (!string.IsNullOrEmpty(model.FooterText))
        {
            Txt.Draw(g, model.FooterText, Theme.Small, Theme.Muted, new RectangleF(sx + pad, y, innerW, Dimensions.Dp(20)), 1);
        }

        g.Restore(bodyState);
    }
}
