using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

partial class EqualizerSheetOverlay
{
    void PaintTempoPitchPage(Graphics g, int sx, int sw, int pad, int innerW, int bodyTop, int bodyBot,
        Color cardBg, Color cardHigh, Color accent, Color onAccent)
    {
        if (tbAutoEqSearch != null && tbAutoEqSearch.Visible) tbAutoEqSearch.Visible = false;

        int leftX = sx + pad;
        int y = bodyTop + Dimensions.Dp(4) - tempoScrollY;
        double spd = Math.Max(0.5, Math.Min(2.0, MpvPlayer.PlaybackSpeed));
        double pit = Math.Max(-12.0, Math.Min(12.0, MpvPlayer.PitchSemitones));
        bool spdMod = Math.Abs(spd - 1.0) >= 0.005;
        bool pitMod = Math.Abs(pit) >= 0.005;

        int lblH = Dimensions.Dp(20);
        int subH = Dimensions.Dp(26);
        int slRowH = Dimensions.Dp(36);
        int stepSz = Dimensions.Dp(32);
        int stepGap = Dimensions.Dp(6);
        float stepIco = Dimensions.DpF(17f);
        int resetW = Dimensions.Dp(54);
        int valW = Dimensions.Dp(74);

        // 1. Playback speed (0.50x .. 2.00x)
        Txt.DrawExact(g, "Playback speed", Theme.Body, Theme.Text, new RectangleF(leftX, y, innerW, lblH), 0);
        y += lblH + Dimensions.Dp(4);

        tpSpeedValRect = new Rectangle(leftX, y, valW, subH);
        if (hoverTag == 1002)
        {
            using (SolidBrush hb = new SolidBrush(cardHigh))
                Gfx.FillRoundF(g, tpSpeedValRect, Dimensions.DpF(8f), hb);
        }
        Txt.DrawExact(g, spd.ToString("0.00", CultureInfo.InvariantCulture) + "\u00D7", Theme.SmallBold, hoverTag == 1002 ? accent : Theme.Text,
            new RectangleF(tpSpeedValRect.X + Dimensions.Dp(4), tpSpeedValRect.Y, tpSpeedValRect.Width - Dimensions.Dp(4), subH), 0);

        tpSpeedResetRect = new Rectangle(leftX + innerW - resetW, y, resetW, subH);
        if (spdMod && hoverTag == 1003)
        {
            using (SolidBrush hb = new SolidBrush(cardHigh))
                Gfx.FillRoundF(g, tpSpeedResetRect, Dimensions.DpF(8f), hb);
        }
        Txt.Draw(g, "Reset", Theme.SmallBold, spdMod ? (hoverTag == 1003 ? accent : Theme.Text) : Theme.Muted, tpSpeedResetRect, 2);
        y += subH + Dimensions.Dp(4);

        tpSpeedMinusRect = new Rectangle(leftX, y + (slRowH - stepSz) / 2, stepSz, stepSz);
        tpSpeedPlusRect = new Rectangle(leftX + innerW - stepSz, y + (slRowH - stepSz) / 2, stepSz, stepSz);
        tpSpeedSliderRect = new Rectangle(tpSpeedMinusRect.Right + stepGap, y, Math.Max(60, innerW - (stepSz + stepGap) * 2), slRowH);

        if (hoverTag == 1004 && spd > 0.501)
        {
            using (SolidBrush hb = new SolidBrush(cardHigh))
                g.FillEllipse(hb, tpSpeedMinusRect);
        }
        Ico.Draw(g, IK.Remove, new RectangleF(tpSpeedMinusRect.X + (stepSz - stepIco) * 0.5f, tpSpeedMinusRect.Y + (stepSz - stepIco) * 0.5f, stepIco, stepIco),
            spd > 0.501 ? Theme.Text : Theme.Muted);

        double spdNorm = (spd - 0.5) / 1.5;
        M3Sliders.DrawThickSlider(g, tpSpeedSliderRect, spdNorm, accent, Theme.SurfaceContainerHighest, Color.FromArgb(170, Theme.Muted), true, Dimensions.DpF(13f), Dimensions.DpF(32f), dragMode == 12);

        if (hoverTag == 1006 && spd < 1.999)
        {
            using (SolidBrush hb = new SolidBrush(cardHigh))
                g.FillEllipse(hb, tpSpeedPlusRect);
        }
        Ico.Draw(g, IK.Add, new RectangleF(tpSpeedPlusRect.X + (stepSz - stepIco) * 0.5f, tpSpeedPlusRect.Y + (stepSz - stepIco) * 0.5f, stepIco, stepIco),
            spd < 1.999 ? Theme.Text : Theme.Muted);
        y += slRowH + Dimensions.Dp(16);

        // 2. Pitch (semitones) (-12.00 .. +12.00)
        Txt.DrawExact(g, "Pitch (semitones)", Theme.Body, Theme.Text, new RectangleF(leftX, y, innerW, lblH), 0);
        y += lblH + Dimensions.Dp(4);

        tpPitchValRect = new Rectangle(leftX, y, valW, subH);
        if (hoverTag == 1007)
        {
            using (SolidBrush hb = new SolidBrush(cardHigh))
                Gfx.FillRoundF(g, tpPitchValRect, Dimensions.DpF(8f), hb);
        }
        string pitTxt = pit.ToString("0.00", CultureInfo.InvariantCulture);
        if (pit > 0.005) pitTxt = "+" + pitTxt;
        Txt.DrawExact(g, pitTxt, Theme.SmallBold, hoverTag == 1007 ? accent : Theme.Text,
            new RectangleF(tpPitchValRect.X + Dimensions.Dp(4), tpPitchValRect.Y, tpPitchValRect.Width - Dimensions.Dp(4), subH), 0);

        tpPitchResetRect = new Rectangle(leftX + innerW - resetW, y, resetW, subH);
        if (pitMod && hoverTag == 1008)
        {
            using (SolidBrush hb = new SolidBrush(cardHigh))
                Gfx.FillRoundF(g, tpPitchResetRect, Dimensions.DpF(8f), hb);
        }
        Txt.Draw(g, "Reset", Theme.SmallBold, pitMod ? (hoverTag == 1008 ? accent : Theme.Text) : Theme.Muted, tpPitchResetRect, 2);
        y += subH + Dimensions.Dp(4);

        tpPitchMinusRect = new Rectangle(leftX, y + (slRowH - stepSz) / 2, stepSz, stepSz);
        tpPitchPlusRect = new Rectangle(leftX + innerW - stepSz, y + (slRowH - stepSz) / 2, stepSz, stepSz);
        tpPitchSliderRect = new Rectangle(tpPitchMinusRect.Right + stepGap, y, Math.Max(60, innerW - (stepSz + stepGap) * 2), slRowH);

        if (hoverTag == 1009 && pit > -11.999)
        {
            using (SolidBrush hb = new SolidBrush(cardHigh))
                g.FillEllipse(hb, tpPitchMinusRect);
        }
        Ico.Draw(g, IK.Remove, new RectangleF(tpPitchMinusRect.X + (stepSz - stepIco) * 0.5f, tpPitchMinusRect.Y + (stepSz - stepIco) * 0.5f, stepIco, stepIco),
            pit > -11.999 ? Theme.Text : Theme.Muted);

        double pitNorm = (pit + 12.0) / 24.0;
        M3Sliders.DrawThickSlider(g, tpPitchSliderRect, pitNorm, accent, Theme.SurfaceContainerHighest, accent, false, Dimensions.DpF(13f), Dimensions.DpF(32f), dragMode == 13);

        if (hoverTag == 1011 && pit < 11.999)
        {
            using (SolidBrush hb = new SolidBrush(cardHigh))
                g.FillEllipse(hb, tpPitchPlusRect);
        }
        Ico.Draw(g, IK.Add, new RectangleF(tpPitchPlusRect.X + (stepSz - stepIco) * 0.5f, tpPitchPlusRect.Y + (stepSz - stepIco) * 0.5f, stepIco, stepIco),
            pit < 11.999 ? Theme.Text : Theme.Muted);
        y += slRowH + Dimensions.Dp(12);

        // 3. Save preset link + saved presets list
        int savePW = Dimensions.Dp(96);
        int savePH = Dimensions.Dp(28);
        tpSavePresetRect = new Rectangle(leftX, y, savePW, savePH);
        if (hoverTag == 1012)
        {
            using (SolidBrush hb = new SolidBrush(cardHigh))
                Gfx.FillRoundF(g, tpSavePresetRect, Dimensions.DpF(8f), hb);
        }
        Txt.DrawExact(g, "Save preset", Theme.SmallBold, hoverTag == 1012 ? accent : Theme.Text,
            new RectangleF(tpSavePresetRect.X + Dimensions.Dp(4), tpSavePresetRect.Y, tpSavePresetRect.Width - Dimensions.Dp(4), savePH), 0);
        y += savePH + Dimensions.Dp(8);

        tpPresetApplyRects.Clear();
        tpPresetDeleteRects.Clear();
        if (tempoPresets.Count > 0)
        {
            Txt.DrawExact(g, "Presets", AxisFont, Theme.Muted, new RectangleF(leftX + Dimensions.Dp(4), y, innerW, Dimensions.Dp(18)), 0);
            y += Dimensions.Dp(22);
            int pRowH = Dimensions.Dp(34);
            int delW = Dimensions.Dp(54);
            for (int i = 0; i < tempoPresets.Count; i++)
            {
                TempoPitchPreset p = tempoPresets[i];
                Rectangle applyR = new Rectangle(leftX, y, Math.Max(60, innerW - delW - Dimensions.Dp(6)), pRowH);
                Rectangle delR = new Rectangle(leftX + innerW - delW, y, delW, pRowH);
                tpPresetApplyRects.Add(applyR);
                tpPresetDeleteRects.Add(delR);
                if (hoverTag == 1200 + i)
                {
                    using (SolidBrush hb = new SolidBrush(cardHigh))
                        Gfx.FillRoundF(g, applyR, Dimensions.DpF(8f), hb);
                }
                if (hoverTag == 1100 + i)
                {
                    using (SolidBrush hb = new SolidBrush(cardHigh))
                        Gfx.FillRoundF(g, delR, Dimensions.DpF(8f), hb);
                }
                string label = p.Name + " (" + p.Speed.ToString("0.00", CultureInfo.InvariantCulture) + "\u00D7, " + p.PitchSemitones.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + ")";
                Txt.DrawExact(g, label, Theme.Small, Theme.Text, new RectangleF(applyR.X + Dimensions.Dp(4), applyR.Y, applyR.Width - Dimensions.Dp(8), pRowH), 0);
                Txt.Draw(g, "Delete", Theme.SmallBold, hoverTag == 1100 + i ? Theme.Error : Theme.Muted, delR, 2);
                y += pRowH + Dimensions.Dp(2);
            }
            y += Dimensions.Dp(6);
        }

        // 4. Right-aligned Reset + Done button row
        int botH = Dimensions.Dp(36);
        int doneW = Dimensions.Dp(74);
        int allRstW = Dimensions.Dp(64);
        tpDoneRect = new Rectangle(leftX + innerW - doneW, y + Dimensions.Dp(4), doneW, botH);
        tpResetAllRect = new Rectangle(tpDoneRect.Left - Dimensions.Dp(10) - allRstW, y + Dimensions.Dp(4), allRstW, botH);

        if (hoverTag == 1013)
        {
            using (SolidBrush hb = new SolidBrush(cardHigh))
                Gfx.FillRoundF(g, tpResetAllRect, botH * 0.5f, hb);
        }
        Txt.Draw(g, "Reset", Theme.SmallBold, (spdMod || pitMod) ? (hoverTag == 1013 ? accent : Theme.Text) : Theme.Muted, tpResetAllRect, 1);

        using (GraphicsPath dp = Gfx.Round(tpDoneRect, botH / 2))
        using (SolidBrush db = new SolidBrush(hoverTag == 1014 ? Theme.Hover(accent, onAccent, 0.12f) : accent))
            g.FillPath(db, dp);
        Txt.Draw(g, "Done", Theme.SmallBold, onAccent, tpDoneRect, 1);
        y += botH + Dimensions.Dp(16);

        int totalH = (y + tempoScrollY) - bodyTop;
        maxTempoScrollY = Math.Max(0, totalH - Math.Max(1, bodyBot - bodyTop));
        Anim.ClampScroll(this, "eqtempo", ref tempoScrollY, ref tempoScrollTarget, maxTempoScrollY);
    }

    void HandleTempoPitchMouseDown(Point pt)
    {
        if (!tpBackRect.IsEmpty && tpBackRect.Contains(pt))
        {
            tempoPitchMode = false;
            tempoFromEq = false;
            Invalidate();
            return;
        }
        if (tpSpeedValRect.Contains(pt))
        {
            double val;
            if (ShowNumericPrompt("Playback speed", "Enter value from 0.50 to 2.00", MpvPlayer.PlaybackSpeed, 0.5, 2.0, out val))
            {
                MpvPlayer.PlaybackSpeed = val;
                if (OnEqChanged != null) OnEqChanged();
                Invalidate();
            }
            return;
        }
        if (tpSpeedResetRect.Contains(pt))
        {
            MpvPlayer.PlaybackSpeed = 1.0;
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (tpSpeedMinusRect.Contains(pt))
        {
            MpvPlayer.PlaybackSpeed = Math.Max(0.5, Math.Round((MpvPlayer.PlaybackSpeed - 0.05) * 20.0) / 20.0);
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (tpSpeedPlusRect.Contains(pt))
        {
            MpvPlayer.PlaybackSpeed = Math.Min(2.0, Math.Round((MpvPlayer.PlaybackSpeed + 0.05) * 20.0) / 20.0);
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (tpSpeedSliderRect.Contains(pt))
        {
            dragMode = 12;
            Capture = true;
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 1, pt.X, pt.Y, 0));
            return;
        }
        if (tpPitchValRect.Contains(pt))
        {
            double val;
            if (ShowNumericPrompt("Pitch (semitones)", "Enter value from -12.00 to 12.00", MpvPlayer.PitchSemitones, -12.0, 12.0, out val))
            {
                MpvPlayer.PitchSemitones = val;
                if (OnEqChanged != null) OnEqChanged();
                Invalidate();
            }
            return;
        }
        if (tpPitchResetRect.Contains(pt))
        {
            MpvPlayer.PitchSemitones = 0.0;
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (tpPitchMinusRect.Contains(pt))
        {
            MpvPlayer.PitchSemitones = Math.Max(-12.0, Math.Round((MpvPlayer.PitchSemitones - 0.05) * 20.0) / 20.0);
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (tpPitchPlusRect.Contains(pt))
        {
            MpvPlayer.PitchSemitones = Math.Min(12.0, Math.Round((MpvPlayer.PitchSemitones + 0.05) * 20.0) / 20.0);
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (tpPitchSliderRect.Contains(pt))
        {
            dragMode = 13;
            Capture = true;
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 1, pt.X, pt.Y, 0));
            return;
        }
        if (tpSavePresetRect.Contains(pt))
        {
            string name = ShowProfileNamePrompt("Save preset", "");
            if (!string.IsNullOrEmpty(name))
            {
                AutoEqService.SaveTempoPreset(name, MpvPlayer.PlaybackSpeed, MpvPlayer.PitchSemitones);
                tempoPresets = AutoEqService.LoadTempoPresets();
                Invalidate();
            }
            return;
        }
        for (int i = 0; i < tpPresetDeleteRects.Count && i < tempoPresets.Count; i++)
        {
            if (tpPresetDeleteRects[i].Contains(pt))
            {
                if (AutoEqService.DeleteTempoPreset(tempoPresets[i].Name))
                {
                    tempoPresets = AutoEqService.LoadTempoPresets();
                    Invalidate();
                }
                return;
            }
        }
        for (int i = 0; i < tpPresetApplyRects.Count && i < tempoPresets.Count; i++)
        {
            if (tpPresetApplyRects[i].Contains(pt))
            {
                MpvPlayer.PlaybackSpeed = tempoPresets[i].Speed;
                MpvPlayer.PitchSemitones = tempoPresets[i].PitchSemitones;
                if (OnEqChanged != null) OnEqChanged();
                Invalidate();
                return;
            }
        }
        if (tpResetAllRect.Contains(pt))
        {
            MpvPlayer.PlaybackSpeed = 1.0;
            MpvPlayer.PitchSemitones = 0.0;
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (tpDoneRect.Contains(pt))
        {
            if (tempoFromEq)
            {
                tempoPitchMode = false;
                tempoFromEq = false;
                Invalidate();
            }
            else
            {
                CloseOverlay();
            }
        }
    }
}
