using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

// ===============================================================
//  Metrolist Audio DSP Dialogs:
//  1) 10-Band Equalizer + APO Profile Importer (EqScreen.kt port)
//  2) Playback Speed / Tempo & Pitch Dialog
//  3) Sleep Timer Dialog
// ===============================================================
static class AudioDialogs
{
    public static readonly Dictionary<string, double[]> EqPresets = new Dictionary<string, double[]>
    {
        { "Flat",         new double[] {  0,  0,  0,  0,  0,  0,  0,  0,  0,  0 } },
        { "Bass Boost",   new double[] {  6,  5,  4,  2,  0,  0,  0,  0,  0,  0 } },
        { "Treble Boost", new double[] {  0,  0,  0,  0,  0,  1,  3,  5,  6,  6 } },
        { "Vocal",        new double[] { -2, -2, -1,  2,  4,  4,  3,  1,  0, -1 } },
        { "Rock",         new double[] {  5,  4,  2, -1, -2, -1,  2,  4,  5,  5 } },
        { "Pop",          new double[] { -1,  2,  4,  5,  3,  0, -1, -1,  1,  2 } },
        { "Electronic",   new double[] {  5,  4,  1,  0, -2,  2,  1,  2,  5,  6 } },
        { "Classical",    new double[] {  4,  3,  2,  1, -1, -1,  0,  2,  3,  4 } },
        { "Jazz",         new double[] {  3,  2,  1,  2, -2, -2,  0,  1,  3,  4 } },
        { "Hip-Hop",      new double[] {  6,  5,  2,  2, -1, -1,  1, -1,  2,  3 } }
    };

    public static void ShowEqualizer(Form owner, Action onChanged)
    {
        Form f = new Form();
        f.Text = "Metrolist Equalizer & Audio DSP";
        f.ClientSize = new Size(640, 420);
        f.FormBorderStyle = FormBorderStyle.FixedDialog;
        f.StartPosition = FormStartPosition.CenterParent;
        f.MaximizeBox = false;
        f.MinimizeBox = false;
        f.BackColor = Theme.Bg;
        f.ForeColor = Theme.Text;
        f.Font = Theme.Body;
        Gfx.DarkTitleBar(f.Handle);

        CheckBox chkEnable = new CheckBox();
        chkEnable.Text = "Enable 10-Band Parametric Equalizer";
        chkEnable.Checked = MpvPlayer.EqEnabled;
        chkEnable.Font = Theme.BodyBold;
        chkEnable.ForeColor = Theme.Text;
        chkEnable.SetBounds(24, 18, 280, 26);
        f.Controls.Add(chkEnable);

        CheckBox chkNorm = new CheckBox();
        chkNorm.Text = "Normalize Audio";
        chkNorm.Checked = MpvPlayer.NormalizeAudio;
        chkNorm.ForeColor = Theme.Text;
        chkNorm.SetBounds(320, 18, 140, 26);
        f.Controls.Add(chkNorm);

        CheckBox chkSilence = new CheckBox();
        chkSilence.Text = "Skip Silence";
        chkSilence.Checked = MpvPlayer.SkipSilence;
        chkSilence.ForeColor = Theme.Text;
        chkSilence.SetBounds(475, 18, 130, 26);
        f.Controls.Add(chkSilence);

        // Preset selector row
        Label lblPre = new Label();
        lblPre.Text = "Preset:";
        lblPre.ForeColor = Theme.Muted;
        lblPre.SetBounds(24, 56, 55, 24);
        f.Controls.Add(lblPre);

        ComboBox cmbPresets = new ComboBox();
        cmbPresets.DropDownStyle = ComboBoxStyle.DropDownList;
        cmbPresets.BackColor = Theme.SurfaceHigh;
        cmbPresets.ForeColor = Theme.Text;
        cmbPresets.SetBounds(84, 53, 180, 28);
        foreach (string k in EqPresets.Keys) cmbPresets.Items.Add(k);
        cmbPresets.Items.Add("Custom");
        cmbPresets.SelectedItem = cmbPresets.Items.Contains(MpvPlayer.EqPresetName) ? MpvPlayer.EqPresetName : "Custom";
        f.Controls.Add(cmbPresets);

        FlatBtn btnImportApo = new FlatBtn();
        btnImportApo.Text = "Import APO (.txt)";
        btnImportApo.Backdrop = Theme.Bg;
        btnImportApo.SetBounds(280, 51, 145, 30);
        f.Controls.Add(btnImportApo);

        FlatBtn btnReset = new FlatBtn();
        btnReset.Text = "Reset Flat";
        btnReset.Backdrop = Theme.Bg;
        btnReset.SetBounds(435, 51, 100, 30);
        f.Controls.Add(btnReset);

        TrackBar[] sliders = new TrackBar[10];
        Label[] valLabels = new Label[10];
        string[] freqLabels = new string[] { "31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };
        bool suppress = false;

        Action applyNow = delegate
        {
            if (onChanged != null) onChanged();
        };

        for (int i = 0; i < 10; i++)
        {
            int idx = i;
            int x = 22 + i * 60;

            Label vLbl = new Label();
            vLbl.TextAlign = ContentAlignment.MiddleCenter;
            vLbl.Font = Theme.Small;
            vLbl.ForeColor = Theme.Accent;
            vLbl.SetBounds(x, 96, 52, 20);
            vLbl.Text = MpvPlayer.EqBands[i].ToString("+0.0;-0.0;0") + "dB";
            f.Controls.Add(vLbl);
            valLabels[i] = vLbl;

            TrackBar tb = new TrackBar();
            tb.Orientation = Orientation.Vertical;
            tb.Minimum = -120;
            tb.Maximum = 120;
            tb.TickFrequency = 30;
            tb.Value = Math.Max(-120, Math.Min(120, (int)Math.Round(MpvPlayer.EqBands[i] * 10)));
            tb.BackColor = Theme.Bg;
            tb.SetBounds(x + 4, 120, 45, 205);
            tb.ValueChanged += delegate
            {
                if (suppress) return;
                MpvPlayer.EqBands[idx] = tb.Value / 10.0;
                valLabels[idx].Text = MpvPlayer.EqBands[idx].ToString("+0.0;-0.0;0") + "dB";
                MpvPlayer.EqPresetName = "Custom";
                cmbPresets.SelectedItem = "Custom";
                applyNow();
            };
            f.Controls.Add(tb);
            sliders[i] = tb;

            Label fLbl = new Label();
            fLbl.TextAlign = ContentAlignment.MiddleCenter;
            fLbl.Font = Theme.Small;
            fLbl.ForeColor = Theme.Muted;
            fLbl.SetBounds(x, 330, 52, 20);
            fLbl.Text = freqLabels[i];
            f.Controls.Add(fLbl);
        }

        chkEnable.CheckedChanged += delegate { MpvPlayer.EqEnabled = chkEnable.Checked; applyNow(); };
        chkNorm.CheckedChanged += delegate { MpvPlayer.NormalizeAudio = chkNorm.Checked; applyNow(); };
        chkSilence.CheckedChanged += delegate { MpvPlayer.SkipSilence = chkSilence.Checked; applyNow(); };

        cmbPresets.SelectedIndexChanged += delegate
        {
            string sel = cmbPresets.SelectedItem as string;
            double[] vals;
            if (sel != null && EqPresets.TryGetValue(sel, out vals))
            {
                suppress = true;
                MpvPlayer.EqPresetName = sel;
                for (int i = 0; i < 10; i++)
                {
                    MpvPlayer.EqBands[i] = vals[i];
                    sliders[i].Value = (int)(vals[i] * 10);
                    valLabels[i].Text = vals[i].ToString("+0.0;-0.0;0") + "dB";
                }
                suppress = false;
                if (!MpvPlayer.EqEnabled) { chkEnable.Checked = true; MpvPlayer.EqEnabled = true; }
                applyNow();
            }
        };

        btnReset.Click += delegate
        {
            cmbPresets.SelectedItem = "Flat";
        };

        btnImportApo.Click += delegate
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "Import Equalizer APO / AutoEQ Profile (.txt)";
                ofd.Filter = "APO Equalizer Profile (*.txt)|*.txt|All files (*.*)|*.*";
                if (ofd.ShowDialog(f) == DialogResult.OK)
                {
                    try
                    {
                        suppress = true;
                        for (int i = 0; i < 10; i++) MpvPlayer.EqBands[i] = 0;
                        foreach (string line in File.ReadAllLines(ofd.FileName, Encoding.UTF8))
                        {
                            // Match "Filter N: ON PK Fc 105 Hz Gain 4.2 dB"
                            if (line.IndexOf("Fc", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                line.IndexOf("Gain", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                var mFc = System.Text.RegularExpressions.Regex.Match(line, @"Fc\s+([\d.]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                                var mGain = System.Text.RegularExpressions.Regex.Match(line, @"Gain\s+([+-]?[\d.]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                                double fc, gain;
                                if (mFc.Success && mGain.Success &&
                                    double.TryParse(mFc.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out fc) &&
                                    double.TryParse(mGain.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out gain))
                                {
                                    int bestIdx = 0;
                                    double bestDist = double.MaxValue;
                                    for (int b = 0; b < 10; b++)
                                    {
                                        double d = Math.Abs(Math.Log(fc) - Math.Log(MpvPlayer.EqFreqs[b]));
                                        if (d < bestDist) { bestDist = d; bestIdx = b; }
                                    }
                                    MpvPlayer.EqBands[bestIdx] = Math.Max(-12.0, Math.Min(12.0, gain));
                                }
                            }
                        }
                        for (int i = 0; i < 10; i++)
                        {
                            sliders[i].Value = (int)Math.Round(MpvPlayer.EqBands[i] * 10);
                            valLabels[i].Text = MpvPlayer.EqBands[i].ToString("+0.0;-0.0;0") + "dB";
                        }
                        MpvPlayer.EqPresetName = "Custom";
                        cmbPresets.SelectedItem = "Custom";
                        chkEnable.Checked = true;
                        MpvPlayer.EqEnabled = true;
                        suppress = false;
                        applyNow();
                    }
                    catch { suppress = false; }
                }
            }
        };

        FlatBtn btnClose = new FlatBtn();
        btnClose.Text = "Done";
        btnClose.Fill = Theme.Accent;
        btnClose.FillHover = Theme.Accent;
        btnClose.TextColor = Theme.OnAccent;
        btnClose.Backdrop = Theme.Bg;
        btnClose.SetBounds(520, 368, 96, 34);
        btnClose.Click += delegate { f.Close(); };
        f.Controls.Add(btnClose);

        f.ShowDialog(owner);
    }

    public static void ShowTempoPitch(Form owner, Action onChanged)
    {
        Form f = new Form();
        f.Text = "Tempo & Pitch";
        f.ClientSize = new Size(420, 250);
        f.FormBorderStyle = FormBorderStyle.FixedDialog;
        f.StartPosition = FormStartPosition.CenterParent;
        f.MaximizeBox = false;
        f.MinimizeBox = false;
        f.BackColor = Theme.Bg;
        f.ForeColor = Theme.Text;
        f.Font = Theme.Body;
        Gfx.DarkTitleBar(f.Handle);

        Label lblSpd = new Label();
        lblSpd.Font = Theme.BodyBold;
        lblSpd.SetBounds(24, 20, 370, 24);
        lblSpd.Text = "Tempo / Speed: " + MpvPlayer.PlaybackSpeed.ToString("0.00") + "x";
        f.Controls.Add(lblSpd);

        TrackBar tbSpd = new TrackBar();
        tbSpd.Minimum = 25;
        tbSpd.Maximum = 200;
        tbSpd.TickFrequency = 25;
        tbSpd.Value = Math.Max(25, Math.Min(200, (int)Math.Round(MpvPlayer.PlaybackSpeed * 100)));
        tbSpd.BackColor = Theme.Bg;
        tbSpd.SetBounds(20, 46, 380, 45);
        f.Controls.Add(tbSpd);

        Label lblPitch = new Label();
        lblPitch.Font = Theme.BodyBold;
        lblPitch.SetBounds(24, 102, 370, 24);
        lblPitch.Text = "Pitch Shift: " + (MpvPlayer.PitchSemitones > 0 ? "+" : "") + MpvPlayer.PitchSemitones + " semitones";
        f.Controls.Add(lblPitch);

        TrackBar tbPitch = new TrackBar();
        tbPitch.Minimum = -12;
        tbPitch.Maximum = 12;
        tbPitch.TickFrequency = 2;
        tbPitch.Value = Math.Max(-12, Math.Min(12, MpvPlayer.PitchSemitones));
        tbPitch.BackColor = Theme.Bg;
        tbPitch.SetBounds(20, 128, 380, 45);
        f.Controls.Add(tbPitch);

        tbSpd.ValueChanged += delegate
        {
            MpvPlayer.PlaybackSpeed = tbSpd.Value / 100.0;
            lblSpd.Text = "Tempo / Speed: " + MpvPlayer.PlaybackSpeed.ToString("0.00") + "x";
            if (onChanged != null) onChanged();
        };

        tbPitch.ValueChanged += delegate
        {
            MpvPlayer.PitchSemitones = tbPitch.Value;
            lblPitch.Text = "Pitch Shift: " + (MpvPlayer.PitchSemitones > 0 ? "+" : "") + MpvPlayer.PitchSemitones + " semitones";
            if (onChanged != null) onChanged();
        };

        FlatBtn btnReset = new FlatBtn();
        btnReset.Text = "Reset (1.0x / 0)";
        btnReset.Backdrop = Theme.Bg;
        btnReset.SetBounds(24, 192, 130, 34);
        btnReset.Click += delegate
        {
            tbSpd.Value = 100;
            tbPitch.Value = 0;
        };
        f.Controls.Add(btnReset);

        FlatBtn btnDone = new FlatBtn();
        btnDone.Text = "Done";
        btnDone.Fill = Theme.Accent;
        btnDone.FillHover = Theme.Accent;
        btnDone.TextColor = Theme.OnAccent;
        btnDone.Backdrop = Theme.Bg;
        btnDone.SetBounds(300, 192, 96, 34);
        btnDone.Click += delegate { f.Close(); };
        f.Controls.Add(btnDone);

        f.ShowDialog(owner);
    }

    public static void ShowSleepTimer(Form owner, Action<int, bool> onSetTimer)
    {
        Form f = new Form();
        f.Text = "Sleep Timer";
        f.ClientSize = new Size(360, 260);
        f.FormBorderStyle = FormBorderStyle.FixedDialog;
        f.StartPosition = FormStartPosition.CenterParent;
        f.MaximizeBox = false;
        f.MinimizeBox = false;
        f.BackColor = Theme.Bg;
        f.ForeColor = Theme.Text;
        f.Font = Theme.Body;
        Gfx.DarkTitleBar(f.Handle);

        Label lbl = new Label();
        lbl.Text = "Stop playback automatically after:";
        lbl.Font = Theme.BodyBold;
        lbl.SetBounds(24, 18, 310, 24);
        f.Controls.Add(lbl);

        int[] mins = new int[] { 0, 5, 15, 30, 45, 60, -1 };
        string[] names = new string[] { "Off", "5 minutes", "15 minutes", "30 minutes", "45 minutes", "60 minutes", "End of current song" };

        for (int i = 0; i < mins.Length; i++)
        {
            int m = mins[i];
            FlatBtn b = new FlatBtn();
            b.Text = names[i];
            b.Backdrop = Theme.Bg;
            int col = i % 2;
            int row = i / 2;
            b.SetBounds(24 + col * 160, 52 + row * 44, 150, 34);
            b.Click += delegate
            {
                if (onSetTimer != null) onSetTimer(m > 0 ? m : 0, m == -1);
                f.Close();
            };
            f.Controls.Add(b);
        }

        f.ShowDialog(owner);
    }
}

