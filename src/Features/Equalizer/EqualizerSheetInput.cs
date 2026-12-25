using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

partial class EqualizerSheetOverlay
{
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (popupMode != 0) return;
        if (tempoPitchMode)
        {
            if (maxTempoScrollY > 0)
            {
                Anim.SmoothScroll(this, "eqtempo", tempoScrollY, ref tempoScrollTarget, -e.Delta * 0.85f, maxTempoScrollY, 190,
                    delegate(int v) { tempoScrollY = v; Invalidate(); });
            }
            return;
        }
        if (autoEqMode)
        {
            if (maxAutoEqScrollY > 0)
            {
                Anim.SmoothScroll(this, "eqauto", autoEqScrollY, ref autoEqScrollTarget, -e.Delta * 0.85f, maxAutoEqScrollY, 190,
                    delegate(int v) { autoEqScrollY = v; Invalidate(); });
            }
            return;
        }
        bool shift = (ModifierKeys & Keys.Shift) == Keys.Shift;
        if (bandsStripRect.Contains(e.Location) && maxBandsScrollX > 0 && shift)
        {
            Anim.SmoothScroll(this, "eqbands", bandsScrollX, ref bandsScrollTargetX, -e.Delta * 0.85f, maxBandsScrollX, 180,
                delegate(int v) { bandsScrollX = v; Invalidate(); });
            return;
        }
        if (presetStripRect.Contains(e.Location) && maxPresetScrollX > 0 && shift)
        {
            Anim.SmoothScroll(this, "eqpresets", presetScrollX, ref presetScrollTargetX, -e.Delta * 0.85f, maxPresetScrollX, 180,
                delegate(int v) { presetScrollX = v; Invalidate(); });
            return;
        }
        if (maxScrollY > 0)
        {
            Anim.SmoothScroll(this, "eqscroll", scrollY, ref scrollTarget, -e.Delta * 0.85f, maxScrollY, 190,
                delegate(int v) { scrollY = v; Invalidate(); });
        }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (MoveSheetDrag(e, null, null)) return;

        EnsureValidBandSelection();
        List<MpvPlayer.MetroEqBand> bands = MpvPlayer.MetroBands;
        MpvPlayer.MetroEqBand sel = bands[selectedBand];

        if (dragMode == 10)
        {
            int dx = e.X - dragStartPt.X;
            int dy = e.Y - dragStartPt.Y;
            if (Math.Abs(dx) >= 6 && Math.Abs(dx) > Math.Abs(dy) && maxBandsScrollX > 0)
            {
                dragMode = 6;
            }
            else if (Math.Abs(dy) >= 5 && Math.Abs(dy) >= Math.Abs(dx) && pendingBandFaderIdx >= 0)
            {
                dragMode = 2;
                dragBandIdx = pendingBandFaderIdx;
                selectedBand = dragBandIdx;
            }
            else return;
        }
        if (dragMode == 11)
        {
            int dx = e.X - dragStartPt.X;
            if (Math.Abs(dx) >= 6 && maxPresetScrollX > 0)
                dragMode = 7;
            else
                return;
        }
        if (dragMode == 6)
        {
            int dx = e.X - dragStartPt.X;
            Anim.SetScrollDirect(this, "eqbands", ref bandsScrollX, ref bandsScrollTargetX, dragBaseScrollX - dx, maxBandsScrollX);
            Invalidate();
            return;
        }
        if (dragMode == 7)
        {
            int dx = e.X - dragStartPt.X;
            Anim.SetScrollDirect(this, "eqpresets", ref presetScrollX, ref presetScrollTargetX, dragBaseScrollX - dx, maxPresetScrollX);
            Invalidate();
            return;
        }
        if (dragMode == 1 && dragBandIdx >= 0 && dragBandIdx < bands.Count && graphRect.Width > 20 && graphRect.Height > 20)
        {
            double nx = Math.Max(0.0, Math.Min(1.0, (e.X - graphRect.X) / (double)graphRect.Width));
            double ny = Math.Max(0.0, Math.Min(1.0, (graphRect.Bottom - e.Y) / (double)graphRect.Height));
            double db = Math.Max(MinBandGainDb, Math.Min(MaxBandGainDb, (ny - 0.5) * (GraphRangeDb * 2.0)));
            bands[dragBandIdx].Freq = NormToFreq(nx);
            bands[dragBandIdx].Gain = Math.Round(db * 2.0) / 2.0;
            bands[dragBandIdx].Enabled = true;
            NotifyBandModified();
            return;
        }
        if (dragMode == 2 && dragBandIdx >= 0 && dragBandIdx < bands.Count)
        {
            int disp = bandDisplayIndices.IndexOf(dragBandIdx);
            if (disp >= 0 && disp < bandSliderRects.Count)
            {
                Rectangle sr = bandSliderRects[disp];
                if (sr.Height > 10)
                {
                    double ny = Math.Max(0.0, Math.Min(1.0, (sr.Bottom - e.Y) / (double)sr.Height));
                    double db = MinBandGainDb + ny * (MaxBandGainDb - MinBandGainDb);
                    bands[dragBandIdx].Gain = Math.Round(db * 2.0) / 2.0;
                    bands[dragBandIdx].Enabled = true;
                    NotifyBandModified();
                }
            }
            return;
        }
        if (dragMode == 3 && gainSliderRect.Width > 20)
        {
            double nx = Math.Max(0.0, Math.Min(1.0, (e.X - gainSliderRect.X) / (double)gainSliderRect.Width));
            double db = MinBandGainDb + nx * (MaxBandGainDb - MinBandGainDb);
            sel.Gain = Math.Round(db * 2.0) / 2.0;
            sel.Enabled = true;
            NotifyBandModified();
            return;
        }
        if (dragMode == 4 && freqSliderRect.Width > 20)
        {
            double nx = Math.Max(0.0, Math.Min(1.0, (e.X - freqSliderRect.X) / (double)freqSliderRect.Width));
            sel.Freq = NormToFreq(nx);
            NotifyBandModified();
            return;
        }
        if (dragMode == 5 && preampSliderRect.Width > 20)
        {
            double nx = Math.Max(0.0, Math.Min(1.0, (e.X - preampSliderRect.X) / (double)preampSliderRect.Width));
            MpvPlayer.EqPreampDb = Math.Round(((nx - 0.5) * 24.0) * 2.0) / 2.0;
            unsavedChanges = true;
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (dragMode == 9 && qPopupSliderRect.Width > 20)
        {
            double nx = Math.Max(0.0, Math.Min(1.0, (e.X - qPopupSliderRect.X) / (double)qPopupSliderRect.Width));
            double q = 0.1 * Math.Pow(200.0, nx);
            sel.Q = Math.Round(Math.Max(0.1, Math.Min(20.0, q)) * 100.0) / 100.0;
            NotifyBandModified();
            return;
        }
        if (dragMode == 12 && tpSpeedSliderRect.Width > 20)
        {
            double nx = Math.Max(0.0, Math.Min(1.0, (e.X - tpSpeedSliderRect.X) / (double)tpSpeedSliderRect.Width));
            double raw = 0.5 + nx * 1.5;
            MpvPlayer.PlaybackSpeed = Math.Max(0.5, Math.Min(2.0, Math.Round(raw * 20.0) / 20.0));
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (dragMode == 13 && tpPitchSliderRect.Width > 20)
        {
            double nx = Math.Max(0.0, Math.Min(1.0, (e.X - tpPitchSliderRect.X) / (double)tpPitchSliderRect.Width));
            double raw = -12.0 + nx * 24.0;
            MpvPlayer.PitchSemitones = Math.Max(-12.0, Math.Min(12.0, Math.Round(raw * 20.0) / 20.0));
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }

        int hi = HitTestHover(e.Location);
        bool overHandle = popupMode == 0 && handleZoneRect.Contains(e.Location) &&
            !(tempoPitchMode && !tpBackRect.IsEmpty && tpBackRect.Contains(e.Location));
        Cursor nextCur = (hi >= 0 || !sheetRect.Contains(e.Location)) ? AppCursors.Hand
            : (overHandle ? AppCursors.Grab : AppCursors.Default);
        if (Cursor != nextCur) Cursor = nextCur;
        if (hi != hoverTag)
        {
            hoverTag = hi;
            Invalidate();
        }
    }

    int HitTestHover(Point pt)
    {
        if (popupMode != 0)
        {
            if (popupMode == 4)
            {
                if (qPopupDoneRect.Contains(pt) || qPopupSliderRect.Contains(pt)) return 901;
                return -1;
            }
            for (int i = 0; i < popupItemRects.Count; i++)
                if (popupItemRects[i].Contains(pt)) return 600 + i;
            return -1;
        }
        if (tempoPitchMode)
        {
            if (!tpBackRect.IsEmpty && tpBackRect.Contains(pt)) return 1001;
            if (tpSpeedValRect.Contains(pt)) return 1002;
            if (tpSpeedResetRect.Contains(pt)) return 1003;
            if (tpSpeedMinusRect.Contains(pt)) return 1004;
            if (tpSpeedSliderRect.Contains(pt)) return 1005;
            if (tpSpeedPlusRect.Contains(pt)) return 1006;
            if (tpPitchValRect.Contains(pt)) return 1007;
            if (tpPitchResetRect.Contains(pt)) return 1008;
            if (tpPitchMinusRect.Contains(pt)) return 1009;
            if (tpPitchSliderRect.Contains(pt)) return 1010;
            if (tpPitchPlusRect.Contains(pt)) return 1011;
            if (tpSavePresetRect.Contains(pt)) return 1012;
            if (tpResetAllRect.Contains(pt)) return 1013;
            if (tpDoneRect.Contains(pt)) return 1014;
            for (int i = 0; i < tpPresetDeleteRects.Count; i++)
                if (tpPresetDeleteRects[i].Contains(pt)) return 1100 + i;
            for (int i = 0; i < tpPresetApplyRects.Count; i++)
                if (tpPresetApplyRects[i].Contains(pt)) return 1200 + i;
            return -1;
        }
        if (tempoFooterRect.Contains(pt)) return 2;
        if (autoEqMode)
        {
            if (autoEqBackRect.Contains(pt)) return 701;
            if (autoEqClearSearchRect.Contains(pt)) return 703;
            if (autoEqRetryRect.Contains(pt)) return 704;
            for (int i = 0; i < autoEqRowRects.Count; i++)
                if (autoEqRowRects[i].Contains(pt)) return 800 + i;
            return -1;
        }
        if (!bodyClipRect.Contains(pt)) return -1;
        if (eqSwitchRect.Contains(pt)) return 3;
        if (presetDeleteRect.Contains(pt)) return 4;
        if (presetCardRect.Contains(pt)) return 5;
        if (addBandRect.Contains(pt)) return 6;
        if (removeBandRect.Contains(pt)) return 7;
        if (resetBtnRect.Contains(pt)) return 8;
        if (bandPickerRect.Contains(pt)) return 9;
        if (qBtnRect.Contains(pt)) return 10;
        if (saveBtnRect.Contains(pt)) return 11;
        if (overflowBtnRect.Contains(pt)) return 12;
        if (graphRect.Contains(pt) || gainSliderRect.Contains(pt) || freqSliderRect.Contains(pt) || preampSliderRect.Contains(pt)) return 13;
        for (int i = 0; i < presetChipRects.Count; i++)
            if (presetChipRects[i].Contains(pt)) return 200 + i;
        if (bandsStripRect.Contains(pt)) return 14;
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left)
        {
            if (e.Button == MouseButtons.Right && !sheetRect.Contains(e.Location)) CloseOverlay();
            return;
        }
        if (!sheetRect.Contains(e.Location))
        {
            CloseOverlay();
            return;
        }

        if (popupMode != 0)
        {
            HandlePopupMouseDown(e.Location);
            return;
        }

        if (handleZoneRect.Contains(e.Location) && !(tempoPitchMode && !tpBackRect.IsEmpty && tpBackRect.Contains(e.Location)))
        {
            BeginSheetDrag("eqsheet", e.Y, sheetRect.Height, null);
            return;
        }
        if (tempoPitchMode)
        {
            HandleTempoPitchMouseDown(e.Location);
            return;
        }
        if (tempoFooterRect.Contains(e.Location))
        {
            tempoPitchMode = true;
            tempoFromEq = true;
            autoEqMode = false;
            popupMode = 0;
            Anim.ResetScroll(this, "eqtempo", ref tempoScrollY, ref tempoScrollTarget);
            tempoPresets = AutoEqService.LoadTempoPresets();
            if (tbAutoEqSearch != null) tbAutoEqSearch.Visible = false;
            Invalidate();
            return;
        }

        if (autoEqMode)
        {
            HandleAutoEqMouseDown(e.Location);
            return;
        }

        if (!bodyClipRect.Contains(e.Location)) return;
        EnsureValidBandSelection();
        List<MpvPlayer.MetroEqBand> bands = MpvPlayer.MetroBands;

        if (eqSwitchRect.Contains(e.Location))
        {
            MpvPlayer.EqEnabled = !MpvPlayer.EqEnabled;
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (!presetDeleteRect.IsEmpty && presetDeleteRect.Contains(e.Location))
        {
            if (AutoEqService.DeleteProfile(MpvPlayer.EqPresetName))
            {
                savedProfiles = AutoEqService.LoadSavedProfiles();
                ApplyPreset("Flat");
            }
            return;
        }
        if (presetCardRect.Contains(e.Location))
        {
            popupMode = 1;
            Invalidate();
            return;
        }
        if (presetStripRect.Contains(e.Location))
        {
            pendingPresetChipIdx = -1;
            for (int i = 0; i < presetChipRects.Count; i++)
                if (presetChipRects[i].Contains(e.Location)) { pendingPresetChipIdx = i; break; }
            dragMode = 11;
            dragStartPt = e.Location;
            dragBaseScrollX = presetScrollX;
            Capture = true;
            return;
        }
        if (graphRect.Contains(e.Location) && graphRect.Width > 20)
        {
            int best = 0;
            double bestDist = double.MaxValue;
            for (int i = 0; i < bands.Count; i++)
            {
                float px = graphRect.X + (float)FreqToNorm(bands[i].Freq) * graphRect.Width;
                double d = Math.Abs(e.X - px);
                if (d < bestDist) { bestDist = d; best = i; }
            }
            selectedBand = best;
            dragBandIdx = best;
            dragMode = 1;
            Capture = true;
            OnMouseMove(e);
            return;
        }
        if (addBandRect.Contains(e.Location))
        {
            if (bands.Count < 16)
            {
                double nf = 1000.0;
                if (selectedBand >= 0 && selectedBand < bands.Count)
                    nf = Math.Min(18000.0, Math.Round(bands[selectedBand].Freq * 1.25));
                bands.Add(new MpvPlayer.MetroEqBand(nf, 0.0, 1.42, true));
                selectedBand = bands.Count - 1;
                ScrollBandIntoView(selectedBand);
                NotifyBandModified();
            }
            return;
        }
        if (removeBandRect.Contains(e.Location))
        {
            if (bands.Count > 1 && selectedBand >= 0 && selectedBand < bands.Count)
            {
                bands.RemoveAt(selectedBand);
                if (selectedBand >= bands.Count) selectedBand = bands.Count - 1;
                NotifyBandModified();
            }
            return;
        }
        if (resetBtnRect.Contains(e.Location))
        {
            MpvPlayer.MetroEqBand selB = bands[selectedBand];
            selB.Gain = 0.0;
            selB.Q = 1.42;
            selB.Enabled = true;
            NotifyBandModified();
            return;
        }
        if (bandsStripRect.Contains(e.Location))
        {
            pendingBandFaderIdx = -1;
            pendingBandToggleIdx = -1;
            pendingBandColIdx = -1;
            for (int di = 0; di < bandDisplayIndices.Count; di++)
            {
                int bIdx = bandDisplayIndices[di];
                if (di < bandToggleRects.Count && bandToggleRects[di].Contains(e.Location))
                {
                    pendingBandToggleIdx = bIdx;
                    pendingBandColIdx = bIdx;
                    break;
                }
                if (di < bandSliderRects.Count && Rectangle.Inflate(bandSliderRects[di], Dimensions.Dp(6), Dimensions.Dp(4)).Contains(e.Location))
                {
                    pendingBandFaderIdx = bIdx;
                    pendingBandColIdx = bIdx;
                    break;
                }
                if (di < bandColRects.Count && bandColRects[di].Contains(e.Location))
                {
                    pendingBandColIdx = bIdx;
                }
            }
            dragMode = 10;
            dragStartPt = e.Location;
            dragBaseScrollX = bandsScrollX;
            Capture = true;
            return;
        }
        if (gainSliderRect.Contains(e.Location)) { dragMode = 3; Capture = true; OnMouseMove(e); return; }
        if (freqSliderRect.Contains(e.Location)) { dragMode = 4; Capture = true; OnMouseMove(e); return; }
        if (bandPickerRect.Contains(e.Location)) { popupMode = 2; Invalidate(); return; }
        if (qBtnRect.Contains(e.Location)) { popupMode = 4; Invalidate(); return; }
        if (preampSliderRect.Contains(e.Location)) { dragMode = 5; Capture = true; OnMouseMove(e); return; }
        if (saveBtnRect.Contains(e.Location))
        {
            if (unsavedChanges) SaveCurrentProfileFlow(false);
            return;
        }
        if (overflowBtnRect.Contains(e.Location)) { popupMode = 3; Invalidate(); return; }
    }

    void HandlePopupMouseDown(Point pt)
    {
        if (popupMode == 4)
        {
            if (qPopupDoneRect.Contains(pt) || !popupRect.Contains(pt))
            {
                popupMode = 0;
                Invalidate();
                return;
            }
            if (qPopupSliderRect.Contains(pt))
            {
                dragMode = 9;
                Capture = true;
                OnMouseMove(new MouseEventArgs(MouseButtons.Left, 1, pt.X, pt.Y, 0));
                return;
            }
            return;
        }
        if (!popupRect.Contains(pt))
        {
            popupMode = 0;
            Invalidate();
            return;
        }
        for (int i = 0; i < popupItemRects.Count; i++)
        {
            if (!popupItemRects[i].Contains(pt)) continue;
            int mode = popupMode;
            popupMode = 0;
            if (mode == 1)
            {
                if (i == 0) ApplyPreset("Disabled");
                else
                {
                    List<string> all = GetAllProfileNames();
                    int idx = i - 1;
                    if (idx >= 0 && idx < all.Count) ApplyPreset(all[idx]);
                }
            }
            else if (mode == 2 && i < popupBandIndices.Count)
            {
                selectedBand = popupBandIndices[i];
                ScrollBandIntoView(selectedBand);
                Invalidate();
            }
            else if (mode == 3)
            {
                ExecuteOverflowAction(i);
            }
            return;
        }
    }

    void ExecuteOverflowAction(int idx)
    {
        bool savedActive = IsCurrentSavedProfile();
        if (idx == 0) { SaveCurrentProfileFlow(true); return; }
        if (idx == 1)
        {
            string name = ShowProfileNamePrompt("Create custom EQ", "Custom");
            if (!string.IsNullOrEmpty(name))
            {
                MpvPlayer.ResetMetroBands();
                MpvPlayer.EqPresetName = name;
                MpvPlayer.EqEnabled = true;
                SavedEqProfile p = new SavedEqProfile();
                p.Name = name;
                p.PreampDb = MpvPlayer.EqPreampDb;
                for (int b = 0; b < MpvPlayer.MetroBands.Count; b++)
                    p.Bands.Add(MpvPlayer.MetroBands[b].Clone());
                AutoEqService.SaveProfile(p);
                savedProfiles = AutoEqService.LoadSavedProfiles();
                unsavedChanges = false;
                if (OnEqChanged != null) OnEqChanged();
                Invalidate();
            }
            return;
        }
        if (idx == 2)
        {
            MpvPlayer.ResetMetroBands();
            unsavedChanges = IsCurrentSavedProfile();
            if (!unsavedChanges) MpvPlayer.EqPresetName = "Flat";
            selectedBand = 0;
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (idx == 3)
        {
            autoEqMode = true;
            selectedAutoEqModel = null;
            Anim.ResetScroll(this, "eqauto", ref autoEqScrollY, ref autoEqScrollTarget);
            StartAutoEqFetch(false);
            Invalidate();
            if (tbAutoEqSearch != null && tbAutoEqSearch.Visible) tbAutoEqSearch.Focus();
            return;
        }
        if (idx == 4) { ImportProfileInteractive(); return; }
        if (savedActive && idx == 5)
        {
            string cur = MpvPlayer.EqPresetName;
            string renamed = ShowProfileNamePrompt("Rename profile", cur);
            if (!string.IsNullOrEmpty(renamed) && AutoEqService.RenameProfile(cur, renamed))
            {
                savedProfiles = AutoEqService.LoadSavedProfiles();
                MpvPlayer.EqPresetName = renamed;
                if (OnEqChanged != null) OnEqChanged();
                Invalidate();
            }
            return;
        }
        if (savedActive && idx == 6)
        {
            if (AutoEqService.DeleteProfile(MpvPlayer.EqPresetName))
            {
                savedProfiles = AutoEqService.LoadSavedProfiles();
                ApplyPreset("Flat");
            }
        }
    }

    void HandleAutoEqMouseDown(Point pt)
    {
        if (autoEqBackRect.Contains(pt))
        {
            HandleBackOrClose();
            return;
        }
        if (!autoEqClearSearchRect.IsEmpty && autoEqClearSearchRect.Contains(pt))
        {
            if (tbAutoEqSearch != null) tbAutoEqSearch.Text = "";
            Invalidate();
            return;
        }
        if (!autoEqRetryRect.IsEmpty && autoEqRetryRect.Contains(pt))
        {
            StartAutoEqFetch(true);
            return;
        }
        for (int i = 0; i < autoEqRowRects.Count; i++)
        {
            if (!autoEqRowRects[i].Contains(pt)) continue;
            if (selectedAutoEqModel != null)
            {
                if (i < selectedAutoEqModel.Entries.Count)
                    SelectAutoEqEntry(selectedAutoEqModel.Entries[i]);
            }
            else if (autoEqFiltered != null && i < autoEqFiltered.Count)
            {
                AutoEqModel item = autoEqFiltered[i];
                if (item.Entries.Count == 1)
                    SelectAutoEqEntry(item.Entries[0]);
                else if (item.Entries.Count > 1)
                {
                    selectedAutoEqModel = item;
                    Anim.ResetScroll(this, "eqauto", ref autoEqScrollY, ref autoEqScrollTarget);
                    if (tbAutoEqSearch != null) tbAutoEqSearch.Visible = false;
                    Invalidate();
                }
            }
            return;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (EndSheetDrag())
        {
            base.OnMouseUp(e);
            return;
        }
        if (dragMode == 10)
        {
            dragMode = 0;
            Capture = false;
            EnsureValidBandSelection();
            List<MpvPlayer.MetroEqBand> bands = MpvPlayer.MetroBands;
            if (pendingBandToggleIdx >= 0 && pendingBandToggleIdx < bands.Count)
            {
                selectedBand = pendingBandToggleIdx;
                bands[pendingBandToggleIdx].Enabled = !bands[pendingBandToggleIdx].Enabled;
                MpvPlayer.SyncMetroToLegacyBands();
                unsavedChanges = true;
                if (OnEqChanged != null) OnEqChanged();
                Invalidate();
            }
            else if (pendingBandFaderIdx >= 0 && pendingBandFaderIdx < bands.Count)
            {
                selectedBand = pendingBandFaderIdx;
                int disp = bandDisplayIndices.IndexOf(pendingBandFaderIdx);
                if (disp >= 0 && disp < bandSliderRects.Count)
                {
                    Rectangle sr = bandSliderRects[disp];
                    double ny = Math.Max(0.0, Math.Min(1.0, (sr.Bottom - e.Y) / (double)Math.Max(1, sr.Height)));
                    double db = MinBandGainDb + ny * (MaxBandGainDb - MinBandGainDb);
                    bands[pendingBandFaderIdx].Gain = Math.Round(db * 2.0) / 2.0;
                    bands[pendingBandFaderIdx].Enabled = true;
                    NotifyBandModified();
                }
            }
            else if (pendingBandColIdx >= 0 && pendingBandColIdx < bands.Count)
            {
                selectedBand = pendingBandColIdx;
                Invalidate();
            }
            base.OnMouseUp(e);
            return;
        }
        if (dragMode == 11)
        {
            dragMode = 0;
            Capture = false;
            if (pendingPresetChipIdx >= 0 && pendingPresetChipIdx < presetChipNames.Count)
                ApplyPreset(presetChipNames[pendingPresetChipIdx]);
            base.OnMouseUp(e);
            return;
        }
        if (dragMode != 0)
        {
            dragMode = 0;
            dragBandIdx = -1;
            Capture = false;
            Invalidate();
        }
        base.OnMouseUp(e);
    }

}
