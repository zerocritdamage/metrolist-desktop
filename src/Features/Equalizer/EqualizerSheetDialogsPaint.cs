using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

// AutoEQ wizard, popup menu, and numeric prompt paint helpers for EqualizerSheetOverlay
partial class EqualizerSheetOverlay
{
    void PaintAutoEqWizard(Graphics g, int sx, int sw, int pad, int innerW, int bodyTop, int bodyBot,
        int cardRad, Color cardBg, Color cardHigh, Color accent, Color onAccent)
    {
        int leftX = sx + pad;
        int y = bodyTop + Dimensions.Dp(4);

        // Wizard Sub-Header
        int hdrH = Dimensions.Dp(42);
        int btnSz = Dimensions.Dp(32);
        float icoSz = Dimensions.DpF(18f);
        autoEqBackRect = new Rectangle(leftX, y + (hdrH - btnSz) / 2, btnSz, btnSz);
        if (hoverTag == 701) { using (SolidBrush hb = new SolidBrush(cardHigh)) g.FillEllipse(hb, autoEqBackRect); }
        Ico.Draw(g, IK.Back, new RectangleF(autoEqBackRect.X + (btnSz - icoSz) * 0.5f, autoEqBackRect.Y + (btnSz - icoSz) * 0.5f, icoSz, icoSz), Theme.Text);

        string wTitle = selectedAutoEqModel != null ? selectedAutoEqModel.Name : "AutoEQ wizard";
        int totalEntries = 0;
        if (selectedAutoEqModel != null) totalEntries = selectedAutoEqModel.Entries.Count;
        else if (autoEqModels != null)
        {
            for (int i = 0; i < autoEqModels.Count; i++) totalEntries += autoEqModels[i].Entries.Count;
        }
        string wSub = totalEntries > 0 ? (totalEntries + (totalEntries == 1 ? " profile" : " profiles")) : "Loading profiles...";
        int txtX = autoEqBackRect.Right + Dimensions.Dp(10);
        int txtW = Math.Max(60, leftX + innerW - txtX);
        Txt.DrawExact(g, wTitle, Theme.TitleMedium, Theme.Text, new RectangleF(txtX, y + Dimensions.Dp(2), txtW, Dimensions.Dp(20)), 0);
        Txt.DrawExact(g, wSub, AxisFont, Theme.Muted, new RectangleF(txtX, y + Dimensions.Dp(22), txtW, Dimensions.Dp(16)), 0);
        y += hdrH + Dimensions.Dp(8);

        // Search Pill (only on model list)
        if (selectedAutoEqModel == null)
        {
            int pillH = Dimensions.Dp(40);
            autoEqSearchPillRect = new Rectangle(leftX, y, innerW, pillH);
            using (GraphicsPath sp = Gfx.Round(autoEqSearchPillRect, pillH / 2))
            using (SolidBrush sb = new SolidBrush(Theme.SurfaceContainerHighest))
                g.FillPath(sb, sp);
            float sIco = Dimensions.DpF(17f);
            Ico.Draw(g, IK.Search, new RectangleF(autoEqSearchPillRect.X + Dimensions.Dp(14), autoEqSearchPillRect.Y + (pillH - sIco) * 0.5f, sIco, sIco), Theme.Muted);

            bool hasQuery = tbAutoEqSearch != null && tbAutoEqSearch.Text.Length > 0;
            if (hasQuery)
            {
                autoEqClearSearchRect = new Rectangle(autoEqSearchPillRect.Right - Dimensions.Dp(6) - btnSz, autoEqSearchPillRect.Y + (pillH - btnSz) / 2, btnSz, btnSz);
                Ico.Draw(g, IK.Close, new RectangleF(autoEqClearSearchRect.X + (btnSz - sIco) * 0.5f, autoEqClearSearchRect.Y + (btnSz - sIco) * 0.5f, sIco, sIco), hoverTag == 703 ? Theme.Text : Theme.Muted);
            }
            else
            {
                autoEqClearSearchRect = Rectangle.Empty;
            }
            if (tbAutoEqSearch != null)
            {
                int tbX = autoEqSearchPillRect.X + Dimensions.Dp(38);
                int tbW = Math.Max(40, (hasQuery ? autoEqClearSearchRect.Left : autoEqSearchPillRect.Right - Dimensions.Dp(14)) - tbX);
                int tbH = tbAutoEqSearch.PreferredHeight;
                Rectangle tbR = new Rectangle(tbX, autoEqSearchPillRect.Y + (pillH - tbH) / 2, tbW, tbH);
                if (tbAutoEqSearch.Bounds != tbR) tbAutoEqSearch.Bounds = tbR;
                if (tbAutoEqSearch.BackColor != Theme.SurfaceContainerHighest) tbAutoEqSearch.BackColor = Theme.SurfaceContainerHighest;
                if (tbAutoEqSearch.ForeColor != Theme.Text) tbAutoEqSearch.ForeColor = Theme.Text;
                if (!tbAutoEqSearch.Visible) tbAutoEqSearch.Visible = true;
                if (!hasQuery && !tbAutoEqSearch.Focused)
                    Txt.DrawExact(g, "Search", Theme.Body, Theme.Muted, new RectangleF(tbX, autoEqSearchPillRect.Y, tbW, pillH), 0);
            }
            y += pillH + Dimensions.Dp(8);
        }
        else
        {
            autoEqSearchPillRect = Rectangle.Empty;
            autoEqClearSearchRect = Rectangle.Empty;
            if (tbAutoEqSearch != null && tbAutoEqSearch.Visible) tbAutoEqSearch.Visible = false;
        }

        // Scrollable Results Area
        Rectangle listArea = new Rectangle(sx, y, sw, Math.Max(40, bodyBot - y));
        g.SetClip(listArea, CombineMode.Intersect);
        autoEqRowRects.Clear();
        autoEqRetryRect = Rectangle.Empty;

        int ry = y - autoEqScrollY;
        if (autoEqLoading && autoEqModels == null)
        {
            for (int i = 0; i < 6; i++)
            {
                using (SolidBrush sb = new SolidBrush(Theme.SurfaceContainerHighest))
                {
                    Gfx.FillRoundF(g, new RectangleF(leftX, ry + Dimensions.Dp(8), innerW * (0.45f + (i % 3) * 0.14f), Dimensions.Dp(14)), 4f, sb);
                    Gfx.FillRoundF(g, new RectangleF(leftX, ry + Dimensions.Dp(26), innerW * 0.30f, Dimensions.Dp(10)), 4f, sb);
                }
                ry += Dimensions.Dp(52);
            }
            maxAutoEqScrollY = 0;
            return;
        }

        if (!string.IsNullOrEmpty(autoEqError) && (autoEqModels == null || selectedAutoEqModel != null))
        {
            Txt.Draw(g, autoEqError, Theme.Body, Theme.Muted, new RectangleF(leftX, ry + Dimensions.Dp(24), innerW, Dimensions.Dp(24)), 1);
            int rw = Dimensions.Dp(88);
            int rh = Dimensions.Dp(34);
            autoEqRetryRect = new Rectangle(leftX + (innerW - rw) / 2, ry + Dimensions.Dp(56), rw, rh);
            using (GraphicsPath rp = Gfx.Round(autoEqRetryRect, rh / 2))
            using (SolidBrush rb = new SolidBrush(hoverTag == 704 ? Theme.Hover(Theme.SecondaryContainer, Theme.OnSecondaryContainer, 0.12f) : Theme.SecondaryContainer))
                g.FillPath(rb, rp);
            Txt.Draw(g, "Retry", Theme.SmallBold, Theme.OnSecondaryContainer, autoEqRetryRect, 1);
            maxAutoEqScrollY = 0;
            return;
        }

        int rowH = Dimensions.Dp(50);
        int count = selectedAutoEqModel != null ? selectedAutoEqModel.Entries.Count : (autoEqFiltered != null ? autoEqFiltered.Count : 0);
        if (count == 0)
        {
            Txt.Draw(g, "No matching headphone profiles", Theme.Body, Theme.Muted, new RectangleF(leftX, y + Dimensions.Dp(32), innerW, Dimensions.Dp(24)), 1);
            maxAutoEqScrollY = 0;
            return;
        }

        int renderLimit = Math.Min(count, 250);
        for (int i = 0; i < renderLimit; i++)
        {
            Rectangle rr = new Rectangle(leftX, ry, innerW, rowH);
            autoEqRowRects.Add(rr);
            if (rr.Bottom >= listArea.Top && rr.Top <= listArea.Bottom)
            {
                if (hoverTag == 800 + i)
                {
                    using (GraphicsPath rp = Gfx.Round(rr, Dimensions.Dp(12)))
                    using (SolidBrush rb = new SolidBrush(cardHigh))
                        g.FillPath(rb, rp);
                }
                string t1, t2;
                bool showChev = false;
                bool loadingRow = false;
                if (selectedAutoEqModel != null)
                {
                    AutoEqEntry en = selectedAutoEqModel.Entries[i];
                    t1 = en.Source;
                    string v = en.Name.Replace(selectedAutoEqModel.Name, "").Trim().Trim('(', ')').Trim();
                    t2 = (!string.IsNullOrEmpty(v) && !string.IsNullOrEmpty(en.Rig)) ? (v + " \u00B7 " + en.Rig) : (!string.IsNullOrEmpty(v) ? v : en.Rig);
                    loadingRow = ReferenceEquals(loadingAutoEqEntry, en);
                }
                else
                {
                    AutoEqModel mod = autoEqFiltered[i];
                    t1 = mod.Name;
                    if (mod.Entries.Count == 1)
                    {
                        AutoEqEntry en = mod.Entries[0];
                        t2 = !string.IsNullOrEmpty(en.Rig) ? (en.Source + " \u00B7 " + en.Rig) : en.Source;
                        loadingRow = ReferenceEquals(loadingAutoEqEntry, en);
                    }
                    else
                    {
                        t2 = "Multiple variants available";
                        showChev = true;
                    }
                }
                int rPad = Dimensions.Dp(8);
                int rReserve = (showChev || loadingRow) ? Dimensions.Dp(28) : rPad;
                if (!string.IsNullOrEmpty(t2))
                {
                    Txt.DrawExact(g, t1, Theme.BodyBold, Theme.Text, new RectangleF(rr.X + rPad, rr.Y + Dimensions.Dp(6), rr.Width - rPad - rReserve, Dimensions.Dp(20)), 0);
                    Txt.DrawExact(g, t2, AxisFont, Theme.Muted, new RectangleF(rr.X + rPad, rr.Y + Dimensions.Dp(26), rr.Width - rPad - rReserve, Dimensions.Dp(16)), 0);
                }
                else
                {
                    Txt.DrawExact(g, t1, Theme.BodyBold, Theme.Text, new RectangleF(rr.X + rPad, rr.Y, rr.Width - rPad - rReserve, rowH), 0);
                }
                if (showChev)
                {
                    float cs = Dimensions.DpF(16f);
                    Ico.Draw(g, IK.ChevronRight, new RectangleF(rr.Right - Dimensions.Dp(20), rr.Y + (rowH - cs) * 0.5f, cs, cs), Theme.Muted);
                }
                else if (loadingRow)
                {
                    Txt.Draw(g, "...", Theme.BodyBold, accent, new RectangleF(rr.Right - Dimensions.Dp(28), rr.Y, Dimensions.Dp(24), rowH), 1);
                }
            }
            ry += rowH;
        }
        int totalListH = count * rowH;
        maxAutoEqScrollY = Math.Max(0, totalListH - listArea.Height);
        Anim.ClampScroll(this, "eqauto", ref autoEqScrollY, ref autoEqScrollTarget, maxAutoEqScrollY);
    }

    void PaintPopupMenu(Graphics g, int sx, int sw, int pad, Color cardHigh, Color cardBg, Color accent, Color onAccent, Color secCont, Color onSec)
    {
        popupItemRects.Clear();
        popupBandIndices.Clear();
        qPopupSliderRect = Rectangle.Empty;
        qPopupDoneRect = Rectangle.Empty;

        Color popBg = Theme.SurfaceContainerHighest;
        int rad = Dimensions.Dp(14);

        if (popupMode == 4)
        {
            MpvPlayer.MetroEqBand sel = MpvPlayer.MetroBands[selectedBand];
            int pw = Math.Min(sw - pad * 2, Dimensions.Dp(280));
            int ph = Dimensions.Dp(126);
            int px = Math.Max(sx + pad, Math.Min(sx + sw - pad - pw, qBtnRect.X));
            int py = Math.Max(sheetRect.Y + Dimensions.Dp(40), qBtnRect.Top - ph - Dimensions.Dp(6));
            popupRect = new Rectangle(px, py, pw, ph);
            DrawPopupSurface(g, popupRect, rad, popBg);

            Txt.DrawExact(g, "Q: " + sel.Q.ToString("0.00", CultureInfo.InvariantCulture), Theme.TitleSmall, Theme.Text,
                new RectangleF(px + Dimensions.Dp(16), py + Dimensions.Dp(12), pw - Dimensions.Dp(32), Dimensions.Dp(22)), 0);
            qPopupSliderRect = new Rectangle(px + Dimensions.Dp(16), py + Dimensions.Dp(42), pw - Dimensions.Dp(32), Dimensions.Dp(34));
            double qNorm = Math.Log(Math.Max(0.1, Math.Min(20.0, sel.Q)) / 0.1) / Math.Log(200.0);
            M3Sliders.DrawThickSlider(g, qPopupSliderRect, qNorm, accent, cardBg, accent, false, Dimensions.DpF(12f), Dimensions.DpF(28f), dragMode == 9);

            qPopupDoneRect = new Rectangle(px + pw - Dimensions.Dp(76), py + ph - Dimensions.Dp(38), Dimensions.Dp(62), Dimensions.Dp(28));
            using (GraphicsPath dp = Gfx.Round(qPopupDoneRect, qPopupDoneRect.Height / 2))
            using (SolidBrush db = new SolidBrush(secCont))
                g.FillPath(db, dp);
            Txt.Draw(g, "Done", Theme.SmallBold, onSec, qPopupDoneRect, 1);
            return;
        }

        List<string> labels = new List<string>();
        int activeItem = -1;
        int pwList = Dimensions.Dp(200);
        int ax = sx + pad;
        int ay = sheetRect.Y + Dimensions.Dp(80);

        if (popupMode == 1)
        {
            labels.Add("Disabled");
            List<string> all = GetAllProfileNames();
            labels.AddRange(all);
            string cur = CurrentDisplayName();
            for (int i = 0; i < labels.Count; i++)
                if (string.Equals(labels[i], cur, StringComparison.OrdinalIgnoreCase)) { activeItem = i; break; }
            pwList = Math.Min(sw - pad * 2, Dimensions.Dp(240));
            ax = presetCardRect.X;
            ay = presetCardRect.Bottom + Dimensions.Dp(4);
        }
        else if (popupMode == 2)
        {
            List<int> sorted = GetSortedBandIndices();
            for (int i = 0; i < sorted.Count; i++)
            {
                int bi = sorted[i];
                MpvPlayer.MetroEqBand b = MpvPlayer.MetroBands[bi];
                labels.Add(FormatFreqHz(b.Freq) + " \u00B7 " + FormatDb(b.Gain));
                popupBandIndices.Add(bi);
                if (bi == selectedBand) activeItem = i;
            }
            pwList = Dimensions.Dp(170);
            ax = bandPickerRect.X;
            ay = bandPickerRect.Top - Dimensions.Dp(160);
        }
        else if (popupMode == 3)
        {
            labels.Add("Save as");
            labels.Add("Create custom EQ");
            labels.Add("Reset");
            labels.Add("AutoEQ wizard");
            labels.Add("Import from file");
            if (IsCurrentSavedProfile())
            {
                labels.Add("Rename");
                labels.Add("Delete");
            }
            pwList = Dimensions.Dp(176);
            ax = overflowBtnRect.Right - pwList;
            ay = overflowBtnRect.Top - labels.Count * Dimensions.Dp(36) - Dimensions.Dp(10);
        }

        int itemH = Dimensions.Dp(36);
        int maxH = Math.Min(Dimensions.Dp(340), Math.Max(itemH * 2, sheetRect.Height - Dimensions.Dp(100)));
        int phList = Math.Min(maxH, labels.Count * itemH + Dimensions.Dp(10));
        ax = Math.Max(sx + Dimensions.Dp(10), Math.Min(sx + sw - Dimensions.Dp(10) - pwList, ax));
        ay = Math.Max(sheetRect.Y + Dimensions.Dp(36), Math.Min(sheetRect.Bottom - phList - Dimensions.Dp(12), ay));
        popupRect = new Rectangle(ax, ay, pwList, phList);
        DrawPopupSurface(g, popupRect, rad, popBg);

        int maxVisible = Math.Max(1, (phList - Dimensions.Dp(10)) / itemH);
        for (int i = 0; i < labels.Count && i < maxVisible; i++)
        {
            Rectangle ir = new Rectangle(ax + Dimensions.Dp(6), ay + Dimensions.Dp(5) + i * itemH, pwList - Dimensions.Dp(12), itemH - Dimensions.Dp(2));
            popupItemRects.Add(ir);
            bool act = i == activeItem;
            if (act || hoverTag == 600 + i)
            {
                using (GraphicsPath ip = Gfx.Round(ir, Dimensions.Dp(8)))
                using (SolidBrush ib = new SolidBrush(act ? secCont : cardHigh))
                    g.FillPath(ib, ip);
            }
            Color fg = act ? onSec : Theme.Text;
            Txt.DrawExact(g, labels[i], act ? Theme.SmallBold : Theme.Small, fg, new RectangleF(ir.X + Dimensions.Dp(10), ir.Y, ir.Width - Dimensions.Dp(20), ir.Height), 0);
        }
    }

    static void DrawPopupSurface(Graphics g, Rectangle r, int rad, Color bg)
    {
        using (GraphicsPath sp = Gfx.Round(new Rectangle(r.X, r.Y + 3, r.Width, r.Height), rad))
        using (SolidBrush shb = new SolidBrush(Color.FromArgb(95, 0, 0, 0)))
            g.FillPath(shb, sp);
        using (GraphicsPath pp = Gfx.Round(r, rad))
        {
            using (SolidBrush pb = new SolidBrush(bg))
                g.FillPath(pb, pp);
            using (Pen bp = new Pen(Color.FromArgb(95, Theme.OutlineVariant), 1f))
                g.DrawPath(bp, pp);
        }
    }

    bool ShowNumericPrompt(string title, string rangeHint, double currentVal, double minVal, double maxVal, out double result)
    {
        result = currentVal;
        string raw = Dialogs.Prompt(FindForm(), title, rangeHint, currentVal.ToString("0.00", CultureInfo.InvariantCulture), "Done");
        double parsed;
        if (!string.IsNullOrEmpty(raw) &&
            double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out parsed) &&
            parsed >= minVal && parsed <= maxVal)
        {
            result = Math.Round(parsed * 100.0) / 100.0;
            return true;
        }
        return false;
    }
}
