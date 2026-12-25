using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

// Modal bottom-sheet Equalizer drawer (port of MetroEqSheet.kt + MetroEqScreen.kt)
partial class EqualizerSheetOverlay : SheetOverlayBase
{
    public Action OnEqChanged;
    public Action OnTempoPitchRequested = null;
    public Action OnClosed = null;

    static readonly string[] BuiltinPresetNames = new string[]
    {
        "Flat", "Commute", "Bass boost", "Treble boost", "Vocals", "Rock", "V-shaped", "Pop", "Electronic", "Classical", "Jazz"
    };

    static readonly double[][] BuiltinPresetGains = new double[][]
    {
        new double[] {  0.0,  0.0,  0.0,  0.0,  0.0,  0.0,  0.0,  0.0,  0.0,  0.0 }, // Flat
        new double[] {  3.5,  2.5,  1.0,  0.5,  1.5,  2.5,  2.0,  1.0,  0.5,  0.0 }, // Commute
        new double[] {  6.5,  5.5,  4.0,  2.0,  0.5,  0.0,  0.0,  0.0,  0.0,  0.0 }, // Bass boost
        new double[] {  0.0,  0.0,  0.0,  0.0,  0.0,  1.0,  2.5,  4.5,  5.5,  6.0 }, // Treble boost
        new double[] { -2.0, -1.5,  0.0,  2.5,  4.0,  4.5,  3.5,  1.5,  0.0, -1.0 }, // Vocals
        new double[] {  4.5,  3.5,  1.5, -1.0, -1.5,  0.5,  2.5,  3.5,  4.5,  5.0 }, // Rock
        new double[] {  5.5,  4.0,  1.5, -2.0, -3.0, -2.0,  1.0,  3.0,  4.5,  5.5 }, // V-shaped
        new double[] { -1.0,  1.5,  3.0,  4.0,  3.0,  0.5, -1.0, -0.5,  1.5,  2.5 }, // Pop
        new double[] {  5.0,  4.0,  2.0,  0.0, -1.5,  1.0,  2.0,  3.5,  4.5,  5.0 }, // Electronic
        new double[] {  3.5,  2.5,  1.0,  0.0, -0.5,  0.0,  1.5,  2.5,  3.5,  4.0 }, // Classical
        new double[] {  3.0,  2.0,  1.0,  1.5, -1.0, -1.0,  0.5,  2.0,  3.0,  3.5 }  // Jazz
    };

    const double MaxBandGainDb = 15.0;
    const double MinBandGainDb = -15.0;
    const double GraphRangeDb = 30.0;

    List<SavedEqProfile> savedProfiles = new List<SavedEqProfile>();

    // Drawer / layout geometry
    Rectangle sheetRect, handleZoneRect, tempoFooterRect;
    Rectangle bodyClipRect;

    // Main EQ rects
    Rectangle presetCardRect, presetDeleteRect, eqSwitchRect;
    Rectangle presetStripRect;
    List<Rectangle> presetChipRects = new List<Rectangle>();
    List<string> presetChipNames = new List<string>();
    Rectangle graphRect, addBandRect, removeBandRect, resetBtnRect;
    Rectangle bandsStripRect;
    List<Rectangle> bandColRects = new List<Rectangle>();
    List<Rectangle> bandSliderRects = new List<Rectangle>();
    List<Rectangle> bandToggleRects = new List<Rectangle>();
    List<int> bandDisplayIndices = new List<int>();
    Rectangle gainSliderRect, freqSliderRect, bandPickerRect, qBtnRect;
    Rectangle preampSliderRect, saveBtnRect, overflowBtnRect;

    // Popups (0=none, 1=presetMenu, 2=bandPicker, 3=overflowMenu, 4=qDialog)
    int popupMode = 0;
    Rectangle popupRect, qPopupSliderRect, qPopupDoneRect;
    List<Rectangle> popupItemRects = new List<Rectangle>();
    List<int> popupBandIndices = new List<int>();

    // AutoEQ wizard state
    bool autoEqMode = false;
    AutoEqModel selectedAutoEqModel = null;
    AutoEqEntry loadingAutoEqEntry = null;
    List<AutoEqModel> autoEqModels = null;
    List<AutoEqModel> autoEqFiltered = null;
    string autoEqError = null;
    bool autoEqLoading = false;
    TextBox tbAutoEqSearch;
    Rectangle autoEqBackRect, autoEqSearchPillRect, autoEqClearSearchRect, autoEqRetryRect;
    List<Rectangle> autoEqRowRects = new List<Rectangle>();
    int autoEqScrollY = 0, autoEqScrollTarget = 0, maxAutoEqScrollY = 0;

    // Tempo & pitch state
    bool tempoPitchMode = false;
    bool tempoFromEq = false;
    List<TempoPitchPreset> tempoPresets = new List<TempoPitchPreset>();
    int tempoScrollY = 0, tempoScrollTarget = 0, maxTempoScrollY = 0;
    Rectangle tpBackRect;
    Rectangle tpSpeedValRect, tpSpeedResetRect, tpSpeedMinusRect, tpSpeedSliderRect, tpSpeedPlusRect;
    Rectangle tpPitchValRect, tpPitchResetRect, tpPitchMinusRect, tpPitchSliderRect, tpPitchPlusRect;
    Rectangle tpSavePresetRect, tpResetAllRect, tpDoneRect;
    List<Rectangle> tpPresetApplyRects = new List<Rectangle>();
    List<Rectangle> tpPresetDeleteRects = new List<Rectangle>();

    // Selection & interaction state
    int selectedBand = 0;
    bool unsavedChanges = false;
    int hoverTag = -1;
    int scrollY = 0, scrollTarget = 0, maxScrollY = 0;
    int bandsScrollX = 0, bandsScrollTargetX = 0, maxBandsScrollX = 0;
    int presetScrollX = 0, presetScrollTargetX = 0, maxPresetScrollX = 0;

    // Drag states
    // 0=none, 1=graphNode, 2=bandFader, 3=gainSlider, 4=freqSlider, 5=preampSlider,
    // 6=bandsCarouselDrag, 7=presetCarouselDrag, 9=qPopupSlider, 10=pendingBandStrip, 11=pendingPresetStrip,
    // 12=tpSpeedSlider, 13=tpPitchSlider
    int dragMode = 0;
    int dragBandIdx = -1;
    Point dragStartPt;
    int dragBaseScrollX;
    int pendingBandFaderIdx = -1;
    int pendingBandToggleIdx = -1;
    int pendingBandColIdx = -1;
    int pendingPresetChipIdx = -1;

    static Font AxisFont { get { return Theme.PxFont("Segoe UI", 8f, FontStyle.Regular); } }

    public EqualizerSheetOverlay()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Visible = false;
        InitSearchBox();
    }

    void InitSearchBox()
    {
        tbAutoEqSearch = new CueTextBox();
        tbAutoEqSearch.BorderStyle = BorderStyle.None;
        tbAutoEqSearch.Visible = false;
        tbAutoEqSearch.Font = Theme.Body;
        tbAutoEqSearch.TextChanged += delegate
        {
            RefreshAutoEqFilter();
            Invalidate();
        };
        tbAutoEqSearch.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                HandleBackOrClose();
            }
        };
        Controls.Add(tbAutoEqSearch);
    }

    public void ShowDrawer(Control host, bool startAutoEqWizard)
    {
        savedProfiles = AutoEqService.LoadSavedProfiles();
        tempoPresets = AutoEqService.LoadTempoPresets();
        EnsureValidBandSelection();
        closing = false;
        popupMode = 0;
        dragMode = 0;
        hoverTag = -1;
        Anim.ResetScroll(this, "eqscroll", ref scrollY, ref scrollTarget);
        Anim.ResetScroll(this, "eqtempo", ref tempoScrollY, ref tempoScrollTarget);
        tempoPitchMode = false;
        tempoFromEq = false;
        Anim.ResetScroll(this, "eqauto", ref autoEqScrollY, ref autoEqScrollTarget);
        autoEqMode = startAutoEqWizard;
        selectedAutoEqModel = null;
        if (!startAutoEqWizard && tbAutoEqSearch != null)
            tbAutoEqSearch.Visible = false;

        CaptureHostBackdrop(host);

        if (startAutoEqWizard)
            StartAutoEqFetch(false);

        AnimateSheetOpen("eqsheet", 0.02f, 230, delegate
        {
            if (autoEqMode && selectedAutoEqModel == null && tbAutoEqSearch != null && tbAutoEqSearch.Visible)
                tbAutoEqSearch.Focus();
        });
    }

    public void ShowTempoPitch(Control host)
    {
        savedProfiles = AutoEqService.LoadSavedProfiles();
        tempoPresets = AutoEqService.LoadTempoPresets();
        EnsureValidBandSelection();
        closing = false;
        popupMode = 0;
        dragMode = 0;
        hoverTag = -1;
        Anim.ResetScroll(this, "eqtempo", ref tempoScrollY, ref tempoScrollTarget);
        autoEqMode = false;
        selectedAutoEqModel = null;
        tempoPitchMode = true;
        tempoFromEq = false;
        if (tbAutoEqSearch != null) tbAutoEqSearch.Visible = false;

        CaptureHostBackdrop(host);
        AnimateSheetOpen("eqsheet", 0.02f, 230, null);
    }

    public override void CloseOverlay()
    {
        if (!Visible || closing) return;
        popupMode = 0;
        dragMode = 0;
        if (tbAutoEqSearch != null) tbAutoEqSearch.Visible = false;
        AnimateSheetClose("eqsheet", 170, true, delegate
        {
            autoEqMode = false;
            tempoPitchMode = false;
            tempoFromEq = false;
            selectedAutoEqModel = null;
            if (OnClosed != null) OnClosed();
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Anim.Cancel(Anim.K(this, "eqsheet"));
            Anim.Cancel(Anim.K(this, "eqscroll"));
            Anim.Cancel(Anim.K(this, "eqpresets"));
            Anim.Cancel(Anim.K(this, "eqbands"));
            Anim.Cancel(Anim.K(this, "eqautoeq"));
            Anim.Cancel(Anim.K(this, "eqtempo"));
        }
        base.Dispose(disposing);
    }

    public override bool HandleEscape()
    {
        if (!IsOpen) return false;
        HandleBackOrClose();
        return true;
    }

    public void HandleBackOrClose()
    {
        if (popupMode != 0)
        {
            popupMode = 0;
            Invalidate();
            return;
        }
        if (tempoPitchMode)
        {
            if (tempoFromEq)
            {
                tempoPitchMode = false;
                tempoFromEq = false;
                Invalidate();
                return;
            }
            CloseOverlay();
            return;
        }
        if (autoEqMode)
        {
            if (selectedAutoEqModel != null)
            {
                selectedAutoEqModel = null;
                Anim.ResetScroll(this, "eqauto", ref autoEqScrollY, ref autoEqScrollTarget);
                Invalidate();
                return;
            }
            ExitAutoEqWizard();
            return;
        }
        CloseOverlay();
    }

    void ExitAutoEqWizard()
    {
        autoEqMode = false;
        selectedAutoEqModel = null;
        Anim.ResetScroll(this, "eqauto", ref autoEqScrollY, ref autoEqScrollTarget);
        if (tbAutoEqSearch != null) tbAutoEqSearch.Visible = false;
        Invalidate();
    }

    void StartAutoEqFetch(bool forceRetry)
    {
        if (autoEqLoading) return;
        if (!forceRetry && autoEqModels != null && autoEqModels.Count > 0)
        {
            RefreshAutoEqFilter();
            return;
        }
        autoEqLoading = true;
        autoEqError = null;
        Invalidate();
        AutoEqService.FetchModelsAsync(delegate(List<AutoEqModel> models, string err)
        {
            Action apply = delegate
            {
                autoEqLoading = false;
                if (models != null && models.Count > 0)
                {
                    autoEqModels = models;
                    autoEqError = null;
                    RefreshAutoEqFilter();
                }
                else
                {
                    autoEqError = !string.IsNullOrEmpty(err) ? err : "Could not load AutoEQ profiles";
                }
                Invalidate();
            };
            if (!IsDisposed && IsHandleCreated)
                try { BeginInvoke(apply); } catch { }
            else
                apply();
        });
    }

    void RefreshAutoEqFilter()
    {
        if (autoEqModels == null)
        {
            autoEqFiltered = null;
            return;
        }
        string q = tbAutoEqSearch != null ? tbAutoEqSearch.Text : "";
        autoEqFiltered = AutoEqService.SearchAutoEqModels(autoEqModels, q);
        Anim.ResetScroll(this, "eqauto", ref autoEqScrollY, ref autoEqScrollTarget);
    }

    void SelectAutoEqEntry(AutoEqEntry entry)
    {
        if (entry == null || loadingAutoEqEntry != null) return;
        loadingAutoEqEntry = entry;
        autoEqError = null;
        Invalidate();
        AutoEqService.FetchProfileAsync(entry, delegate(SavedEqProfile profile, string err)
        {
            Action apply = delegate
            {
                loadingAutoEqEntry = null;
                if (profile != null)
                {
                    string finalName = profile.Name;
                    for (int i = 0; i < savedProfiles.Count; i++)
                    {
                        if (string.Equals(savedProfiles[i].Name, finalName, StringComparison.OrdinalIgnoreCase))
                        {
                            finalName = profile.Name + " (" + entry.Source + ")";
                            break;
                        }
                    }
                    profile.Name = finalName;
                    AutoEqService.SaveProfile(profile);
                    savedProfiles = AutoEqService.LoadSavedProfiles();
                    ApplySavedProfile(profile);
                    ExitAutoEqWizard();
                }
                else
                {
                    autoEqError = !string.IsNullOrEmpty(err) ? err : "Failed to load AutoEQ profile";
                    Invalidate();
                }
            };
            if (!IsDisposed && IsHandleCreated)
                try { BeginInvoke(apply); } catch { }
            else
                apply();
        });
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            HandleBackOrClose();
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_MOUSEHWHEEL = 0x020E;
        if (m.Msg == WM_MOUSEHWHEEL && Visible && !autoEqMode && popupMode == 0)
        {
            int delta = (short)((long)m.WParam >> 16);
            Point pt = PointToClient(Cursor.Position);
            if (bandsStripRect.Contains(pt) && maxBandsScrollX > 0)
            {
                Anim.SmoothScroll(this, "eqbands", bandsScrollX, ref bandsScrollTargetX, delta * 0.85f, maxBandsScrollX, 180,
                    delegate(int v) { bandsScrollX = v; Invalidate(); });
                return;
            }
            if (presetStripRect.Contains(pt) && maxPresetScrollX > 0)
            {
                Anim.SmoothScroll(this, "eqpresets", presetScrollX, ref presetScrollTargetX, delta * 0.85f, maxPresetScrollX, 180,
                    delegate(int v) { presetScrollX = v; Invalidate(); });
                return;
            }
        }
        base.WndProc(ref m);
    }

    public void ImportProfileInteractive()
    {
        Form owner = FindForm();
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "Import Equalizer APO / AutoEQ Profile (.txt)";
            ofd.Filter = "Equalizer Profile (*.txt)|*.txt|All files (*.*)|*.*";
            if (ofd.ShowDialog(owner) == DialogResult.OK)
            {
                try
                {
                    string content = System.IO.File.ReadAllText(ofd.FileName, System.Text.Encoding.UTF8);
                    double preamp;
                    List<MpvPlayer.MetroEqBand> imported;
                    if (!AutoEqService.ParseParametricEqText(content, out preamp, out imported)) return;

                    SavedEqProfile p = new SavedEqProfile();
                    p.Name = System.IO.Path.GetFileNameWithoutExtension(ofd.FileName);
                    p.PreampDb = preamp;
                    p.Bands = imported;
                    AutoEqService.SaveProfile(p);
                    savedProfiles = AutoEqService.LoadSavedProfiles();
                    ApplySavedProfile(p);
                }
                catch { }
            }
        }
    }

    void ApplySavedProfile(SavedEqProfile p)
    {
        if (p == null || p.Bands == null || p.Bands.Count == 0) return;
        List<MpvPlayer.MetroEqBand> copy = new List<MpvPlayer.MetroEqBand>(p.Bands.Count);
        for (int i = 0; i < p.Bands.Count; i++)
            copy.Add(p.Bands[i].Clone());
        MpvPlayer.MetroBands = copy;
        MpvPlayer.EqPreampDb = p.PreampDb;
        MpvPlayer.SyncMetroToLegacyBands();
        MpvPlayer.EqPresetName = p.Name;
        MpvPlayer.EqEnabled = true;
        selectedBand = 0;
        unsavedChanges = false;
        if (OnEqChanged != null) OnEqChanged();
        Invalidate();
    }

    void ApplyPreset(string name)
    {
        if (string.Equals(name, "Disabled", StringComparison.OrdinalIgnoreCase))
        {
            MpvPlayer.EqEnabled = false;
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        int bi = Array.IndexOf(BuiltinPresetNames, name);
        if (bi >= 0)
        {
            MpvPlayer.MetroBands = MpvPlayer.CreateDefaultMetroBands();
            double[] g = BuiltinPresetGains[bi];
            for (int i = 0; i < MpvPlayer.MetroBands.Count && i < g.Length; i++)
            {
                MpvPlayer.MetroBands[i].Gain = g[i];
                MpvPlayer.EqBands[i] = g[i];
            }
            MpvPlayer.EqPreampDb = 0.0;
            MpvPlayer.EqPresetName = name;
            MpvPlayer.EqEnabled = true;
            unsavedChanges = false;
            selectedBand = Math.Max(0, Math.Min(MpvPlayer.MetroBands.Count - 1, selectedBand));
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        SavedEqProfile sp = FindSavedProfile(name);
        if (sp != null) ApplySavedProfile(sp);
    }

    SavedEqProfile FindSavedProfile(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        for (int i = 0; i < savedProfiles.Count; i++)
            if (string.Equals(savedProfiles[i].Name, name, StringComparison.OrdinalIgnoreCase))
                return savedProfiles[i];
        return null;
    }

    bool IsCurrentSavedProfile()
    {
        return FindSavedProfile(MpvPlayer.EqPresetName) != null;
    }

    string CurrentDisplayName()
    {
        if (!MpvPlayer.EqEnabled) return "Disabled";
        return string.IsNullOrEmpty(MpvPlayer.EqPresetName) ? "Custom" : MpvPlayer.EqPresetName;
    }

    List<string> GetAllProfileNames()
    {
        List<string> list = new List<string>(BuiltinPresetNames);
        for (int i = 0; i < savedProfiles.Count; i++)
        {
            if (!list.Contains(savedProfiles[i].Name))
                list.Add(savedProfiles[i].Name);
        }
        return list;
    }

    void EnsureValidBandSelection()
    {
        if (MpvPlayer.MetroBands == null || MpvPlayer.MetroBands.Count == 0)
            MpvPlayer.MetroBands = MpvPlayer.CreateDefaultMetroBands();
        if (selectedBand < 0) selectedBand = 0;
        if (selectedBand >= MpvPlayer.MetroBands.Count) selectedBand = MpvPlayer.MetroBands.Count - 1;
    }

    List<int> GetSortedBandIndices()
    {
        EnsureValidBandSelection();
        List<int> idx = new List<int>(MpvPlayer.MetroBands.Count);
        for (int i = 0; i < MpvPlayer.MetroBands.Count; i++) idx.Add(i);
        idx.Sort(delegate(int a, int b)
        {
            int cmp = MpvPlayer.MetroBands[a].Freq.CompareTo(MpvPlayer.MetroBands[b].Freq);
            return cmp != 0 ? cmp : a.CompareTo(b);
        });
        return idx;
    }

    void ScrollBandIntoView(int bandIdx)
    {
        if (bandsStripRect.Width <= 20) return;
        List<int> sorted = GetSortedBandIndices();
        int pos = sorted.IndexOf(bandIdx);
        if (pos < 0) return;
        int colW = Dimensions.Dp(52);
        int leftEdge = pos * colW;
        int rightEdge = leftEdge + colW + Dimensions.Dp(12);
        if (leftEdge < bandsScrollX)
            Anim.SetScrollDirect(this, "eqbands", ref bandsScrollX, ref bandsScrollTargetX, leftEdge, maxBandsScrollX);
        else if (rightEdge > bandsScrollX + bandsStripRect.Width)
            Anim.SetScrollDirect(this, "eqbands", ref bandsScrollX, ref bandsScrollTargetX, rightEdge - bandsStripRect.Width, maxBandsScrollX);
    }

    void NotifyBandModified()
    {
        MpvPlayer.SyncMetroToLegacyBands();
        MpvPlayer.EqEnabled = true;
        if (!IsCurrentSavedProfile())
            MpvPlayer.EqPresetName = "Custom";
        unsavedChanges = true;
        if (OnEqChanged != null) OnEqChanged();
        Invalidate();
    }

    string ShowProfileNamePrompt(string title, string initialText)
    {
        string val = Dialogs.Prompt(FindForm(), title, "Profile name", initialText, "Save");
        return string.IsNullOrEmpty(val) ? null : val;
    }

    void SaveCurrentProfileFlow(bool saveAs)
    {
        EnsureValidBandSelection();
        string targetName = MpvPlayer.EqPresetName;
        if (saveAs || !IsCurrentSavedProfile() || string.IsNullOrEmpty(targetName))
        {
            string seed = string.IsNullOrEmpty(targetName) || string.Equals(targetName, "Flat", StringComparison.OrdinalIgnoreCase)
                ? "Custom" : targetName;
            targetName = ShowProfileNamePrompt(saveAs ? "Save as" : "Save profile", seed);
            if (string.IsNullOrEmpty(targetName)) return;
        }
        SavedEqProfile p = new SavedEqProfile();
        p.Name = targetName;
        p.PreampDb = MpvPlayer.EqPreampDb;
        for (int i = 0; i < MpvPlayer.MetroBands.Count; i++)
            p.Bands.Add(MpvPlayer.MetroBands[i].Clone());
        AutoEqService.SaveProfile(p);
        savedProfiles = AutoEqService.LoadSavedProfiles();
        MpvPlayer.EqPresetName = p.Name;
        unsavedChanges = false;
        if (OnEqChanged != null) OnEqChanged();
        Invalidate();
    }

    static double FreqToNorm(double freq)
    {
        double f = Math.Max(20.0, Math.Min(20000.0, freq));
        return Math.Log(f / 20.0) / Math.Log(1000.0);
    }

    static double NormToFreq(double norm)
    {
        double t = Math.Max(0.0, Math.Min(1.0, norm));
        return Math.Round(20.0 * Math.Pow(1000.0, t));
    }

    static string FormatFreqHz(double freq)
    {
        return ((int)Math.Round(freq)).ToString(CultureInfo.InvariantCulture) + " Hz";
    }

    static string FormatDb(double db)
    {
        if (Math.Abs(db) < 0.05) return "0.0 dB";
        return db.ToString("0.0", CultureInfo.InvariantCulture) + " dB";
    }

    static double EvalCurveGainAt(double freq, List<MpvPlayer.MetroEqBand> bands)
    {
        if (!MpvPlayer.EqEnabled) return 0.0;
        double sum = MpvPlayer.EqPreampDb;
        if (bands == null) return sum;
        double logF = Math.Log(Math.Max(20.0, freq));
        for (int i = 0; i < bands.Count; i++)
        {
            MpvPlayer.MetroEqBand b = bands[i];
            if (b == null || !b.Enabled || Math.Abs(b.Gain) < 0.01) continue;
            double d = logF - Math.Log(Math.Max(20.0, b.Freq));
            double sigma = Math.Max(0.18, 0.72 / Math.Max(0.25, b.Q));
            sum += b.Gain * Math.Exp(-(d * d) / (2.0 * sigma * sigma));
        }
        return sum;
    }

}
