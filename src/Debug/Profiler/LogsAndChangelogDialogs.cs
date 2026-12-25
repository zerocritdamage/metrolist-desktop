using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

// 1:1 port of ui/settings/PlaybackEventLogSection.kt, ui/crash/CrashLogsScreen.kt & changelog dialog
class PlaybackLogDialog : M3DialogForm
{
    readonly M3TextField tb;
    readonly Label lblCount;

    PlaybackLogDialog() : base("Playback Event Log", Dimensions.Dp(480), Dimensions.Dp(500))
    {
        int dlgW = ClientSize.Width;
        int dlgH = ClientSize.Height;
        int pad = Dimensions.Dp(16);

        lblCount = AddSectionLabel("", pad, pad, dlgW - pad * 2, Dimensions.Dp(20), true);

        int botH = Dimensions.Dp(34);
        int botY = dlgH - botH - Dimensions.Dp(14);

        tb = AddTextField(pad, lblCount.Bottom + Dimensions.Dp(8), dlgW - pad * 2, botY - lblCount.Bottom - Dimensions.Dp(18));
        tb.Multiline = true;
        tb.ReadOnly = true;
        tb.ScrollBars = ScrollBars.Vertical;
        tb.Font = Theme.PxFont("Consolas", 8.8f);

        int gap = Dimensions.Dp(8);
        int btnW = (dlgW - pad * 2 - gap * 3) / 4;

        FlatBtn btnCopy = AddActionButton("Copy", M3ButtonStyle.Tonal, pad, botY, btnW, botH);
        btnCopy.Click += delegate { try { Clipboard.SetText(tb.Text ?? ""); } catch { } };

        FlatBtn btnSave = AddActionButton("Save .txt", M3ButtonStyle.Outlined, pad + btnW + gap, botY, btnW, botH);
        btnSave.Click += delegate
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "Text file (*.txt)|*.txt";
                sfd.FileName = "metrolist_playback_log.txt";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try { File.WriteAllText(sfd.FileName, tb.Text ?? "", Encoding.UTF8); } catch { }
                }
            }
        };

        FlatBtn btnClear = AddActionButton("Clear", Theme.ErrorContainer, Theme.OnErrorContainer, pad + (btnW + gap) * 2, botY, btnW, botH);
        btnClear.Click += delegate { DiagnosticsLogService.ClearPlaybackEvents(); Reload(); };

        FlatBtn btnClose = AddActionButton("Close", M3ButtonStyle.Filled, pad + (btnW + gap) * 3, botY, btnW, botH);
        btnClose.Click += delegate { Close(); };

        Reload();
    }

    void Reload()
    {
        int n = DiagnosticsLogService.PlaybackEventCount;
        lblCount.Text = n + (n == 1 ? " event recorded" : " events recorded");
        tb.Text = DiagnosticsLogService.FormatPlaybackLog();
        tb.SelectionStart = 0;
        tb.SelectionLength = 0;
    }

    public static new void Show(IWin32Window owner)
    {
        using (PlaybackLogDialog dlg = new PlaybackLogDialog())
            dlg.ShowDialog(owner);
    }
}

class CrashLogsDialog : M3DialogForm
{
    readonly M3DropdownButton ddFiles;
    readonly M3TextField tb;
    List<string> paths = new List<string>();
    int selectedIdx = 0;

    CrashLogsDialog() : base("Crash Logs", Dimensions.Dp(480), Dimensions.Dp(510))
    {
        int dlgW = ClientSize.Width;
        int dlgH = ClientSize.Height;
        int pad = Dimensions.Dp(16);

        ddFiles = AddDropdownButton("", pad, pad, dlgW - pad * 2, Dimensions.Dp(38));
        ddFiles.Click += delegate
        {
            if (paths.Count == 0) return;
            string[] names = new string[paths.Count];
            for (int i = 0; i < paths.Count; i++) names[i] = Path.GetFileName(paths[i]);
            int picked = Dialogs.Choose(this, "Crash Reports", names, selectedIdx);
            if (picked >= 0 && picked < paths.Count)
            {
                selectedIdx = picked;
                ddFiles.Text = names[picked];
                LoadSelected();
            }
        };

        int botH = Dimensions.Dp(34);
        int botY = dlgH - botH - Dimensions.Dp(14);

        tb = AddTextField(pad, ddFiles.Bottom + Dimensions.Dp(10), dlgW - pad * 2, botY - ddFiles.Bottom - Dimensions.Dp(20));
        tb.Multiline = true;
        tb.ReadOnly = true;
        tb.ScrollBars = ScrollBars.Vertical;
        tb.Font = Theme.PxFont("Consolas", 8.5f);

        int gap = Dimensions.Dp(8);
        int btnW = (dlgW - pad * 2 - gap * 2) / 3;

        FlatBtn btnCopy = AddActionButton("Copy log", M3ButtonStyle.Tonal, pad, botY, btnW, botH);
        btnCopy.Click += delegate { try { Clipboard.SetText(tb.Text ?? ""); } catch { } };

        FlatBtn btnClear = AddActionButton("Clear all", Theme.ErrorContainer, Theme.OnErrorContainer, pad + btnW + gap, botY, btnW, botH);
        btnClear.Click += delegate { DiagnosticsLogService.ClearCrashLogs(); ReloadList(); };

        FlatBtn btnClose = AddActionButton("Close", M3ButtonStyle.Filled, pad + (btnW + gap) * 2, botY, btnW, botH);
        btnClose.Click += delegate { Close(); };

        ReloadList();
    }

    void ReloadList()
    {
        paths = DiagnosticsLogService.ListCrashLogFiles();
        selectedIdx = 0;
        if (paths.Count == 0)
        {
            ddFiles.Text = "No crash logs recorded";
            tb.Text = "No unhandled crash reports have been recorded.";
            return;
        }
        ddFiles.Text = Path.GetFileName(paths[0]);
        LoadSelected();
    }

    void LoadSelected()
    {
        if (selectedIdx < 0 || selectedIdx >= paths.Count) return;
        tb.Text = DiagnosticsLogService.ReadCrashLog(paths[selectedIdx]);
        tb.SelectionStart = 0;
        tb.SelectionLength = 0;
    }

    public static new void Show(IWin32Window owner)
    {
        using (CrashLogsDialog dlg = new CrashLogsDialog())
            dlg.ShowDialog(owner);
    }
}
