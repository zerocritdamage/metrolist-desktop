using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

partial class SettingsView
{
    void Bar(Graphics g, Rectangle rc, int rad)
    {
        double wave = 0.5 + 0.5 * Math.Sin(sw.ElapsedMilliseconds / 1000.0 * 4.2 - rc.X / 140.0);
        using (GraphicsPath p = Gfx.Round(rc, rad))
        using (SolidBrush b = new SolidBrush(Util.Lerp(Theme.SurfaceHigh, Theme.SurfaceTop, wave)))
            g.FillPath(b, p);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!Direct2DEngine.IsActive && gpuPresenter != null) ReleaseGpuResources();
        PaintSettingsContent(e.Graphics);
    }

    void PaintSearchBarPillAt(Graphics g, Rectangle sr)
    {
        RectangleF srf = new RectangleF(sr.X, sr.Y, sr.Width, sr.Height);
        float srRad = sr.Height * 0.5f;
        using (SolidBrush sbg = new SolidBrush(Theme.SurfaceContainerHighest))
            Gfx.FillRoundF(g, srf, srRad, sbg);
        float srIco = Dimensions.DpF(20f);
        float srIcoY = sr.Y + (sr.Height - srIco) * 0.5f;
        Ico.Draw(g, IK.Search, new RectangleF(sr.X + Dimensions.Dp(16), srIcoY, srIco, srIco), searchTb.Focused ? Theme.Accent : Theme.Muted);
        if (!searchTb.Visible && string.IsNullOrEmpty(searchTb.Text))
            Txt.Draw(g, "Search settings...", Theme.Body, Theme.Muted, new RectangleF(sr.X + Dimensions.Dp(48), sr.Y, sr.Width - Dimensions.Dp(72), sr.Height), 0);
        else if (!string.IsNullOrEmpty(searchTb.Text))
            Ico.Draw(g, IK.Close, new RectangleF(sr.Right - Dimensions.Dp(32), srIcoY, srIco, srIco), Theme.Muted);
    }

    void PaintSettingsItemAt(Graphics g, int i, int rowY)
    {
        int x0 = X0(), cw = ContentW();
        float outerRad = Dimensions.DpF(20f);
        float innerRad = Dimensions.DpF(5f);
        float wellIco = Dimensions.DpF(24f);
        float chevSz = Dimensions.DpF(16f);
        int chevOffX = Dimensions.Dp(30);
        SItem it = items[i];

        if (it.Kind == 0)
        {
            Txt.Draw(g, it.Title, SecFont, Theme.Accent, new RectangleF(x0 + Dimensions.Dp(8), rowY + Dimensions.Dp(10), cw - Dimensions.Dp(16), Dimensions.Dp(20)), 0);
            return;
        }

        Rectangle card = CardRectAt(i, rowY);
        if (it.Kind == 7)
        {
            DrawLyricsPreviewCard(g, card);
            return;
        }
        if (it.Kind == 8)
        {
            DrawStorageSummaryCard(g, card, it);
            return;
        }

        bool prevCard = i > 0 && items[i - 1].Kind != 0 && items[i - 1].Kind != 7 && items[i - 1].Kind != 8;
        bool nextCard = i + 1 < items.Count && items[i + 1].Kind != 0 && items[i + 1].Kind != 7 && items[i + 1].Kind != 8;
        bool clickable = IsClickable(it);
        bool cardBodyHover = clickable && hover == i && !(HasTwoTargetSwitch(it) && hoverSwitch == i);
        Color cardFill = Theme.CardFill(cardBodyHover);
        Color subCol = Util.Lerp(Theme.Muted, Theme.Text, 0.16);
        if (it.Disabled) subCol = Color.FromArgb(115, subCol);

        float pMorph = clickable ? pressMorph.ValueFor(i) : 0f;
        Color drawFill = pMorph > 0.01f ? M3Buttons.ApplyStateLayer(cardFill, Theme.Text, 0f, pMorph * 0.45f) : cardFill;
        M3Cards.DrawSegmentedItem(g, new RectangleF(card.X, card.Y, card.Width, card.Height), !prevCard, !nextCard, outerRad, innerRad, drawFill, pMorph);

        if (HasIcon(it))
        {
            Color icoCol = it.Danger ? Theme.Error : (cardBodyHover ? Theme.Accent : Theme.Muted);
            if (it.Disabled) icoCol = Color.FromArgb(110, icoCol);
            MaterialIcons.Draw(g, it.Icon, new RectangleF(card.X + Dimensions.Dp(16), card.Y + (card.Height - wellIco) * 0.5f, wellIco, wellIco), icoCol);
        }

        int textLeft = card.X + TextLeftPad(it);
        int textW = TextWidth(it);
        string sub = DisplaySub(it);
        int subH = i < subHts.Length ? subHts[i] : Dimensions.Dp(17);

        if (it.Kind == 6)
        {
            bool hasTrash = HasTrashAction(it);
            Rectangle tr = hasTrash ? TrashRectAt(i, rowY) : Rectangle.Empty;
            int barRight = hasTrash ? (tr.Left - Dimensions.Dp(12)) : (card.Right - Dimensions.Dp(16));
            int barW = Math.Max(60, barRight - textLeft);

            if (HasIcon(it))
                MaterialIcons.Draw(g, it.Icon, new RectangleF(card.X + Dimensions.Dp(16), card.Y + (card.Height - Dimensions.DpF(22f)) * 0.5f, Dimensions.DpF(22f), Dimensions.DpF(22f)), Color.FromArgb(220, Theme.Text));

            Txt.Draw(g, it.Title, TitleFont, Theme.Text, new RectangleF(textLeft, card.Y + Dimensions.Dp(12), barW, Dimensions.Dp(20)), 0);
            Txt.Draw(g, sub, SubFont, subCol, new RectangleF(textLeft, card.Y + Dimensions.Dp(34), barW, Dimensions.Dp(16)), 0);

            float trackH = Dimensions.DpF(4f);
            float frac = it.LimitBytes > 0 && it.UsedBytes > 0 ? Math.Max(0.02f, Math.Min(1f, (float)it.UsedBytes / it.LimitBytes)) : 0f;
            Color trackCol = Util.Lerp(Theme.SurfaceContainerHighest, Theme.Accent, Theme.LightMode ? 0.14 : 0.18);
            M3ProgressIndicators.DrawLinear(g, new RectangleF(textLeft, card.Y + Dimensions.DpF(58f), barW, trackH),
                frac, 0.0, Theme.Accent, trackCol, trackH, true);

            if (hasTrash)
            {
                bool hotTrash = hoverTrash == i || pressTrash == i;
                if (hotTrash)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(pressTrash == i ? 42 : 24, Theme.Error)))
                        g.FillEllipse(hb, tr);
                }
                Color delCol = hotTrash ? Theme.Error : ((it.UsedBytes <= 0 && !it.Loading) ? Color.FromArgb(100, Theme.Muted) : Color.FromArgb(215, Theme.Text));
                float delSz = Dimensions.DpF(20f);
                MaterialIcons.Draw(g, "delete", new RectangleF(tr.X + (tr.Width - delSz) * 0.5f, tr.Y + (tr.Height - delSz) * 0.5f, delSz, delSz), delCol);
            }
            return;
        }

        int titleH = (titleHts != null && i < titleHts.Length) ? titleHts[i] : Dimensions.Dp(18);
        Color titleCol = it.Danger ? Theme.Error : Theme.Text;
        if (it.Disabled) titleCol = Color.FromArgb(130, titleCol);
        if (string.IsNullOrEmpty(sub))
        {
            float titleY = card.Y + Math.Max(Dimensions.DpF(6f), (card.Height - titleH) * 0.5f);
            using (StringFormat tSf = new StringFormat(StringFormat.GenericTypographic))
            using (SolidBrush tBr = new SolidBrush(titleCol))
            {
                tSf.Trimming = StringTrimming.EllipsisWord;
                g.DrawString(it.Title ?? "", TitleFont, tBr, new RectangleF(textLeft, titleY, textW, titleH), tSf);
            }
        }
        else
        {
            int gap = Dimensions.Dp(3);
            int totalTextH = titleH + gap + subH;
            float textTop = card.Y + Math.Max(Dimensions.DpF(6f), (card.Height - totalTextH) * 0.5f);
            using (StringFormat tSf = new StringFormat(StringFormat.GenericTypographic))
            using (SolidBrush tBr = new SolidBrush(titleCol))
            {
                tSf.Trimming = StringTrimming.EllipsisWord;
                g.DrawString(it.Title ?? "", TitleFont, tBr, new RectangleF(textLeft, textTop, textW, titleH), tSf);
            }
            using (StringFormat subSf = new StringFormat(StringFormat.GenericTypographic))
            using (SolidBrush subBr = new SolidBrush(subCol))
            {
                subSf.Trimming = StringTrimming.EllipsisWord;
                g.DrawString(sub, SubFont, subBr, new RectangleF(textLeft, textTop + titleH + gap, Math.Max(60, textW), subH), subSf);
            }
        }

        if (it.Kind == 1)
        {
            Rectangle srSw = SwitchRectAt(i, rowY);
            if (HasTwoTargetSwitch(it))
            {
                int divX = SwitchDividerX(i, rowY);
                int divH = Dimensions.Dp(24);
                int divY = card.Y + (card.Height - divH) / 2;
                using (Pen divPen = new Pen(Color.FromArgb(60, Theme.OutlineVariant), 1f))
                    g.DrawLine(divPen, divX, divY, divX, divY + divH);

                if (hoverSwitch == i || pressSwitch == i)
                {
                    float pad = Dimensions.DpF(4f);
                    RectangleF halo = new RectangleF(srSw.X - pad, srSw.Y - pad, srSw.Width + pad * 2f, srSw.Height + pad * 2f);
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(pressSwitch == i ? 34 : 20, Theme.Text)))
                        Gfx.FillRoundF(g, halo, halo.Height * 0.5f, hb);
                }
            }
            Color swBorder = it.Disabled ? Color.FromArgb(85, Theme.OutlineVariant) : Theme.OutlineVariant;
            Color swThumbOff = it.Disabled ? Color.FromArgb(85, Theme.Muted) : Theme.Muted;
            Gfx.DrawExpressiveSwitch(g, new RectangleF(srSw.X, srSw.Y, srSw.Width, srSw.Height), it.Disabled ? 0f : it.Knob,
                Theme.Accent, Theme.SurfaceContainerHighest, Theme.OnAccent, swThumbOff, Theme.Accent, Theme.Muted, swBorder);
        }
        else if (it.Kind == 2)
        {
            if (!string.IsNullOrEmpty(it.Btn))
            {
                Rectangle br = BtnRectAt(i, rowY);
                bool hot = !it.Disabled && hover == i;
                Color fill = it.Disabled
                    ? Color.FromArgb(75, Theme.SurfaceContainerHighest)
                    : (it.Danger
                        ? (hot ? Theme.ErrorContainer : Color.FromArgb(46, Theme.Error))
                        : (hot ? Theme.Accent : Theme.SecondaryContainer));
                Color fg = it.Disabled
                    ? Color.FromArgb(120, Theme.Muted)
                    : (it.Danger
                        ? (hot ? Theme.OnErrorContainer : Theme.Error)
                        : (hot ? Theme.OnAccent : Theme.OnSecondaryContainer));
                using (SolidBrush b = new SolidBrush(fill))
                    Gfx.FillRoundF(g, new RectangleF(br.X, br.Y, br.Width, br.Height), Dimensions.DpF(14f), b);
                Txt.Draw(g, it.Btn, BadgeFont, fg, br, 1);
            }
            else
            {
                RectangleF ch = new RectangleF(card.Right - chevOffX, card.Y + (card.Height - chevSz) / 2f, chevSz, chevSz);
                MaterialIcons.Draw(g, "navigate_next", ch, it.Disabled ? Color.FromArgb(95, Theme.Muted) : Theme.Muted);
            }
        }
        else if (it.Kind == 3)
        {
            float dropIco = Dimensions.DpF(20f);
            RectangleF ch = new RectangleF(card.Right - Dimensions.Dp(32), card.Y + (card.Height - dropIco) / 2f, dropIco, dropIco);
            Ico.Draw(g, IK.Down, ch, it.Disabled ? Color.FromArgb(95, Theme.Muted) : (hover == i ? Theme.Text : Theme.Muted));
            string optLbl = (it.Opts != null && it.Sel >= 0 && it.Sel < it.Opts.Length) ? (it.Opts[it.Sel] ?? "") : "";
            if (!string.IsNullOrEmpty(optLbl))
            {
                int valMaxW = Math.Min(Dimensions.Dp(120), Math.Max(Dimensions.Dp(40), card.Width - textLeft - textW - Dimensions.Dp(42)));
                RectangleF valR = new RectangleF(ch.X - valMaxW - Dimensions.Dp(6), card.Y + (card.Height - Dimensions.Dp(20)) / 2f, valMaxW, Dimensions.Dp(20));
                Txt.Draw(g, optLbl, BadgeFont, it.Disabled ? Color.FromArgb(120, Theme.Muted) : Theme.Accent, valR, 2);
                if (it.Swatches != null && it.Sel >= 0 && it.Sel < it.Swatches.Length)
                {
                    float txtWMeas = Math.Min(valMaxW, Txt.Measure(optLbl, BadgeFont));
                    float swD = Dimensions.DpF(10f);
                    RectangleF swRc = new RectangleF(valR.Right - txtWMeas - swD - Dimensions.Dp(6), card.Y + (card.Height - swD) * 0.5f, swD, swD);
                    using (SolidBrush sb = new SolidBrush(it.Swatches[it.Sel]))
                        g.FillEllipse(sb, swRc);
                }
            }
        }
        else if (it.Kind == 5)
        {
            RectangleF ch = new RectangleF(card.Right - chevOffX, card.Y + (card.Height - chevSz) / 2f, chevSz, chevSz);
            MaterialIcons.Draw(g, "navigate_next", ch, it.Disabled ? Color.FromArgb(95, Theme.Muted) : (hover == i ? Theme.Text : Theme.Muted));
        }
        else if (it.Kind == 4)
        {
            int swW = Math.Max(Dimensions.Dp(80), StatWidth(it));
            Rectangle vr = new Rectangle(card.Right - swW - Dimensions.Dp(14), card.Y + (card.Height - Dimensions.Dp(20)) / 2, swW, Dimensions.Dp(20));
            if (it.Loading)
            {
                int loadW = Dimensions.Dp(96);
                int loadH = Dimensions.Dp(12);
                Bar(g, new Rectangle(vr.Right - loadW, vr.Y + (vr.Height - loadH) / 2, loadW, loadH), Dimensions.Dp(5));
            }
            else Txt.Draw(g, it.Value, BadgeFont, it.Danger ? Theme.Error : (it.On ? Theme.Accent : subCol), vr, 2);
        }
    }

    public void PaintUnderlay(Graphics g, Rectangle rectInView)
    {
        if (g == null || rectInView.Width <= 0 || rectInView.Height <= 0) return;
        GraphicsState st = g.Save();
        g.SetClip(new Rectangle(0, 0, rectInView.Width, rectInView.Height));
        Color viewBg = BackColor;
        Form hostF = Theme.HasCustomBg ? FindForm() : null;
        int hw = (hostF != null && hostF.ClientSize.Width > 0) ? hostF.ClientSize.Width : Width;
        int hh = (hostF != null && hostF.ClientSize.Height > 0) ? hostF.ClientSize.Height : Height;
        if (!Theme.DrawCustomBgGdi(g, hw, hh, Left + rectInView.X, Top + rectInView.Y, viewBg))
            g.Clear(viewBg);
        g.TranslateTransform(-rectInView.X, -rectInView.Y);

        if (ShowSearchBar)
        {
            Rectangle sr = SearchBarRect();
            if (sr.Bottom >= rectInView.Top && sr.Top <= rectInView.Bottom)
                PaintSearchBarPillAt(g, sr);
        }

        if (hasPinnedLyricsPreview && string.IsNullOrEmpty(searchQuery))
        {
            int prevY = (ShowSearchBar ? Dimensions.Dp(70) : Dimensions.Dp(8)) - scroll;
            int prevH = Dimensions.Dp(178);
            if (prevY + prevH >= rectInView.Top && prevY <= rectInView.Bottom)
                DrawLyricsPreviewCard(g, new Rectangle(X0(), prevY, ContentW(), prevH));
        }

        int topY = TopStartY();
        if (items != null)
        {
            for (int i = 0; i < items.Count; i++)
            {
                int y = topY + tops[i] - scroll;
                int h = hts[i];
                if (y + h < rectInView.Top || y > rectInView.Bottom) continue;
                PaintSettingsItemAt(g, i, y);
            }
        }
        g.Restore(st);
    }

    void PaintSettingsContent(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color viewBg = BackColor;
        if (!Theme.DrawCustomBgForControl(g, this, viewBg))
            g.Clear(viewBg);

        // Desktop Two-Pane Left Category Rail
        if (IsTwoPane)
        {
            int wellSz = Dimensions.Dp(32);
            float catIco = Dimensions.DpF(16f);
            Txt.Draw(g, "Categories", SecFont, Theme.Accent, new RectangleF(Dimensions.Dp(20), Dimensions.Dp(14), Dimensions.Dp(210), Dimensions.Dp(22)), 0);
            for (int c = 0; c < categories.Count; c++)
            {
                SItem cat = categories[c];
                Rectangle cr = CatItemRect(c);
                bool selCat = c == SelectedCategoryIndex && string.IsNullOrEmpty(searchQuery);
                bool hovCat = c == hoverCat;
                Color bg = selCat ? Theme.SecondaryContainer : (hovCat ? Theme.SurfaceContainerHighest : Color.Transparent);
                if (bg.A > 0)
                {
                    using (SolidBrush cb = new SolidBrush(bg))
                        Gfx.FillRoundF(g, new RectangleF(cr.X, cr.Y, cr.Width, cr.Height), cr.Height * 0.5f, cb);
                }
                Rectangle well = new Rectangle(cr.X + Dimensions.Dp(8), cr.Y + (cr.Height - wellSz) / 2, wellSz, wellSz);
                using (SolidBrush wb = new SolidBrush(selCat ? Theme.Accent : Theme.SurfaceContainerHigh))
                    g.FillEllipse(wb, well);
                MaterialIcons.Draw(g, cat.Icon, new RectangleF(well.X + (wellSz - catIco) * 0.5f, well.Y + (wellSz - catIco) * 0.5f, catIco, catIco), selCat ? Theme.OnAccent : Theme.Text);
                Txt.Draw(g, cat.Title, TitleFont, selCat ? Theme.OnSecondaryContainer : Theme.Text,
                    new RectangleF(well.Right + Dimensions.Dp(10), cr.Y, cr.Right - well.Right - Dimensions.Dp(14), cr.Height), 0);
            }
            using (Pen sp = new Pen(Color.FromArgb(65, Theme.OutlineVariant), 1f))
                g.DrawLine(sp, PaneLeft() - 2, 10, PaneLeft() - 2, Height - 10);
        }

        // Settings Home Search Pill (only shown on Settings Home)
        if (ShowSearchBar)
            PaintSearchBarPillAt(g, SearchBarRect());

        if (hasPinnedLyricsPreview && string.IsNullOrEmpty(searchQuery))
        {
            int prevY = (ShowSearchBar ? Dimensions.Dp(70) : Dimensions.Dp(8)) - scroll;
            DrawLyricsPreviewCard(g, new Rectangle(X0(), prevY, ContentW(), Dimensions.Dp(178)));
        }

        int x0 = X0(), cw = ContentW(), topY = TopStartY();
        GraphicsState clipSt = g.Save();
        g.SetClip(new Rectangle(PaneLeft(), 0, Math.Max(40, Width - PaneLeft()), Math.Max(40, Height)));
        if (enterAnim < 0.999f) g.TranslateTransform(0, (1f - enterAnim) * 12f);

        if (items.Count == 0 && !string.IsNullOrEmpty(searchQuery))
        {
            Txt.Draw(g, "No matching settings", Theme.Body, Theme.Muted, new RectangleF(x0, topY + Dimensions.Dp(28), cw, Dimensions.Dp(28)), 1);
        }

        for (int i = 0; i < items.Count; i++)
        {
            int y = topY + tops[i] - scroll, h = hts[i];
            if (y + h < 0 || y > Height) continue;
            PaintSettingsItemAt(g, i, y);
        }

        if (enterAnim < 0.999f)
        {
            g.ResetTransform();
            int fadeA = Math.Max(0, Math.Min(255, (int)((1f - enterAnim) * 120)));
            if (fadeA > 0)
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(fadeA, viewBg)))
                    g.FillRectangle(fb, PaneLeft(), 0, Width - PaneLeft(), Height);
        }
        g.Restore(clipSt);
    }

    void DrawStorageSummaryCard(Graphics g, Rectangle card, SItem it)
    {
        int padX = Dimensions.Dp(4);
        int rightReserve = Dimensions.Dp(120);
        if (it.Loading)
        {
            Txt.Draw(g, "Calculating...", Theme.TitleMedium, Theme.Text,
                new RectangleF(card.X + padX, card.Y + Dimensions.Dp(14), Math.Max(60, card.Width - padX * 2 - rightReserve), Dimensions.Dp(28)), 0);
        }
        else
        {
            Font heroFont = Theme.PxFont("Segoe UI", 28f, FontStyle.Regular);
            string heroNum = it.Title ?? "0";
            string heroUnit = it.Value ?? "";
            float numW = 0f;
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            using (SolidBrush nb = new SolidBrush(Theme.Text))
            {
                numW = g.MeasureString(heroNum, heroFont, 400, sf).Width;
                g.DrawString(heroNum, heroFont, nb, card.X + padX, card.Y + Dimensions.Dp(4), sf);
            }
            if (!string.IsNullOrEmpty(heroUnit))
            {
                float unitX = card.X + padX + numW + Dimensions.DpF(6f);
                Txt.Draw(g, heroUnit, SubFont, Theme.Muted,
                    new RectangleF(unitX, card.Y + Dimensions.Dp(24), Math.Max(40f, card.Right - rightReserve - unitX), Dimensions.Dp(20)), 0);
            }
        }
        if (!string.IsNullOrEmpty(it.Sub))
        {
            Txt.Draw(g, it.Sub, SubFont, Theme.Muted,
                new RectangleF(card.Right - padX - rightReserve, card.Y + Dimensions.Dp(24), rightReserve, Dimensions.Dp(20)), 2);
        }

        float barY = card.Y + Dimensions.DpF(56f);
        float barH = Dimensions.DpF(28f);
        float barRad = Dimensions.DpF(8f);
        float barW = Math.Max(40f, card.Width);
        RectangleF barR = new RectangleF(card.X, barY, barW, barH);
        Color trackCol = Util.Lerp(Theme.SurfaceContainerHigh, Theme.Accent, Theme.LightMode ? 0.14 : 0.20);
        float frac = it.LimitBytes > 0 && it.UsedBytes > 0 ? Math.Max(0f, Math.Min(1f, (float)it.UsedBytes / it.LimitBytes)) : 0f;
        float dotD = Dimensions.DpF(3.5f);
        float dotCx = barR.Right - Dimensions.DpF(9f);
        float dotCy = barR.Y + barH * 0.5f;

        if (frac <= 0.0005f)
        {
            using (SolidBrush trk = new SolidBrush(trackCol))
                Gfx.FillRoundF(g, barR, barRad, trk);
            using (SolidBrush db = new SolidBrush(Theme.Accent))
                g.FillEllipse(db, dotCx - dotD * 0.5f, dotCy - dotD * 0.5f, dotD, dotD);
        }
        else if (frac >= 0.985f)
        {
            using (SolidBrush ab = new SolidBrush(Theme.Accent))
                Gfx.FillRoundF(g, barR, barRad, ab);
        }
        else
        {
            float gap = Dimensions.DpF(4f);
            float actW = Math.Max(Dimensions.DpF(14f), Math.Min(barW - gap - Dimensions.DpF(14f), barW * frac));
            using (SolidBrush ab = new SolidBrush(Theme.Accent))
                Gfx.FillRoundF(g, new RectangleF(barR.X, barR.Y, actW, barH), barRad, ab);
            using (SolidBrush trk = new SolidBrush(trackCol))
                Gfx.FillRoundF(g, new RectangleF(barR.X + actW + gap, barR.Y, barW - actW - gap, barH), barRad, trk);
            using (SolidBrush db = new SolidBrush(Theme.Accent))
                g.FillEllipse(db, dotCx - dotD * 0.5f, dotCy - dotD * 0.5f, dotD, dotD);
        }
    }

}
