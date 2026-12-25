using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// 1:1 port of ui/components/lyrics/LyricsEditorScreen.kt & LyricsRetiming.kt
class LyricsEditorDialog : M3DialogForm
{
    readonly M3TextField tb;
    string resultText;

    static string FmtLrcTime(double sec)
    {
        double clamped = Math.Max(0.0, sec);
        int mm = (int)(clamped / 60.0);
        double ss = clamped - mm * 60.0;
        return string.Format(CultureInfo.InvariantCulture, "[{0:00}:{1:00.00}]", mm, ss);
    }

    LyricsEditorDialog(Track track, LyricsResult existing, Func<double> getPositionSec)
        : base("Edit Lyrics" + (track != null && !string.IsNullOrEmpty(track.Title) ? (" - " + track.Title) : ""), Dimensions.Dp(540), Dimensions.Dp(500))
    {
        int dlgW = ClientSize.Width;
        int dlgH = ClientSize.Height;
        int pad = Dimensions.Dp(16);

        int toolH = Dimensions.Dp(32);
        int gap = Dimensions.Dp(6);
        int avail = Math.Max(160, dlgW - pad * 2 - gap * 3);
        int stampW = (int)(avail * 0.28f);
        int shiftW = (int)(avail * 0.22f);
        int stripW = Math.Max(40, avail - stampW - shiftW * 2);

        FlatBtn btnStamp = AddActionButton("Stamp", M3ButtonStyle.Tonal, pad, pad, stampW, toolH);
        FlatBtn btnMinus = AddActionButton("-100ms", M3ButtonStyle.Outlined, btnStamp.Right + gap, pad, shiftW, toolH);
        FlatBtn btnPlus = AddActionButton("+100ms", M3ButtonStyle.Outlined, btnMinus.Right + gap, pad, shiftW, toolH);
        FlatBtn btnStrip = AddActionButton("Strip", Theme.SurfaceHigh, Theme.Muted, btnPlus.Right + gap, pad, stripW, toolH);

        int tbTop = pad + toolH + Dimensions.Dp(10);
        int botH = Dimensions.Dp(36);
        int botY = dlgH - botH - Dimensions.Dp(14);

        tb = AddTextField(pad, tbTop, dlgW - pad * 2, botY - tbTop - Dimensions.Dp(12));
        tb.Multiline = true;
        tb.ScrollBars = ScrollBars.Vertical;
        tb.InnerTextBox.AcceptsReturn = true;
        tb.Font = Theme.PxFont("Consolas", 9.5f);
        if (existing != null && existing.Lines != null && existing.Lines.Count > 0)
        {
            List<string> lines = new List<string>();
            for (int i = 0; i < existing.Lines.Count; i++)
            {
                LyricLine ln = existing.Lines[i];
                if (existing.Synced)
                    lines.Add(FmtLrcTime(ln.T) + (ln.Text ?? ""));
                else
                    lines.Add(ln.Text ?? "");
            }
            tb.Text = string.Join("\r\n", lines.ToArray());
        }

        btnStamp.Click += delegate
        {
            double posSec = getPositionSec != null ? getPositionSec() : 0.0;
            StampCurrentLine(posSec);
        };
        btnMinus.Click += delegate { ShiftAllTimestamps(-0.10); };
        btnPlus.Click += delegate { ShiftAllTimestamps(0.10); };
        btnStrip.Click += delegate
        {
            tb.Text = Regex.Replace(tb.Text, @"(?m)^\[(\d{1,3}):(\d{1,2}(?:\.\d{1,3})?)\]\s*", "");
            tb.InnerTextBox.Focus();
        };

        int saveW = Dimensions.Dp(96);
        int cancelW = Dimensions.Dp(88);
        FlatBtn btnSave = AddActionButton("Save", M3ButtonStyle.Filled, dlgW - pad - saveW, botY, saveW, botH);
        btnSave.Click += delegate { resultText = tb.Text; DialogResult = DialogResult.OK; };

        FlatBtn btnCancel = AddActionButton("Cancel", M3ButtonStyle.Outlined, btnSave.Left - cancelW - gap, botY, cancelW, botH);
        btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; };
    }

    void StampCurrentLine(double posSec)
    {
        string text = tb.Text ?? "";
        string[] raw = text.Replace("\r\n", "\n").Split('\n');
        int charPos = tb.SelectionStart;
        int lineIdx = tb.InnerTextBox.GetLineFromCharIndex(Math.Max(0, Math.Min(text.Length, charPos)));
        if (lineIdx < 0 || lineIdx >= raw.Length) return;

        string clean = Regex.Replace(raw[lineIdx], @"^\[\d{1,3}:\d{1,2}(?:\.\d{1,3})?\]\s*", "");
        raw[lineIdx] = FmtLrcTime(posSec) + clean;
        tb.Text = string.Join("\r\n", raw);

        int nextLine = Math.Min(raw.Length - 1, lineIdx + 1);
        int nextPos = 0;
        for (int i = 0; i < nextLine; i++)
            nextPos += raw[i].Length + 2;
        tb.SelectionStart = Math.Min(tb.Text.Length, nextPos);
        tb.SelectionLength = 0;
        tb.InnerTextBox.ScrollToCaret();
        tb.InnerTextBox.Focus();
    }

    void ShiftAllTimestamps(double deltaSec)
    {
        string text = tb.Text ?? "";
        int oldSel = tb.SelectionStart;
        tb.Text = Regex.Replace(text, @"\[(\d{1,3}):(\d{1,2}(?:\.\d{1,3})?)\]", delegate(Match m)
        {
            int mm;
            double ss;
            if (int.TryParse(m.Groups[1].Value, out mm) &&
                double.TryParse(m.Groups[2].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out ss))
            {
                double total = Math.Max(0.0, mm * 60.0 + ss + deltaSec);
                return FmtLrcTime(total);
            }
            return m.Value;
        });
        tb.SelectionStart = Math.Min(tb.Text.Length, oldSel);
        tb.InnerTextBox.Focus();
    }

    public static string Show(IWin32Window owner, Track track, LyricsResult existing, Func<double> getPositionSec)
    {
        using (LyricsEditorDialog dlg = new LyricsEditorDialog(track, existing, getPositionSec))
            return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.resultText : null;
    }
}
