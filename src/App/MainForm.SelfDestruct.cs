using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
{    // ---------------- self-destruct ----------------
    // Removes %AppData%\Metrolist (settings, taste profile, caches, lyrics, and optionally the songs
    // downloaded by Metrolist) and Metrolist.exe. Your own music files and folders are never touched.
    void SelfDestruct()
    {
        string appData = AppDir();
        string exe = Application.ExecutablePath;
        string exeDir = Path.GetDirectoryName(exe);
        string downloads = DownloadsDir();
        int dlFiles = 0;
        try { dlFiles = Directory.GetFiles(downloads).Length; } catch { }

        if (MessageBox.Show(this,
            "This permanently deletes Metrolist data:\n\n" +
            "  - settings, playlists, liked songs and your taste profile\n" +
            "  - saved search results, lyrics, covers and the song cache\n" +
            "  - Metrolist.exe\n\n" +
            "This cannot be undone. Continue?",
            "Reset App Data", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        bool keepDownloads = false;
        if (dlFiles > 0)
        {
            DialogResult r = MessageBox.Show(this,
                "You have " + dlFiles + " song(s) that you downloaded with Metrolist:\n" + downloads + "\n\n" +
                "Delete them too?\n\nYes = delete them    No = keep them (they are moved next to your Music folder first)    Cancel = stop",
                "Reset App Data", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return;
            keepDownloads = r == DialogResult.No;
        }

        try
        {
            if (keepDownloads)
            {
                string safe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "Metrolist downloads");
                try { Directory.CreateDirectory(safe); } catch { }
                foreach (string f in Directory.GetFiles(downloads))
                    try { File.Move(f, Path.Combine(safe, Path.GetFileName(f))); } catch { }
            }

            // release everything that keeps files open
            try { tray.Visible = false; tray.Dispose(); } catch { }
            try { if (mpvEngine != null) mpvEngine.Dispose(); } catch { }
            try { if (wmpOk) Marshal.ReleaseComObject((object)wmp); } catch { }

            string bat = Path.Combine(Path.GetTempPath(), "metrolist_remove_" + Guid.NewGuid().ToString("N") + ".cmd");
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("set tries=0");
            sb.AppendLine("ping 127.0.0.1 -n 3 >nul");
            sb.AppendLine(":again");
            sb.AppendLine("rmdir /s /q \"" + appData + "\" 2>nul");
            sb.AppendLine("rmdir /s /q \"" + Path.Combine(exeDir, "data") + "\" 2>nul");
            sb.AppendLine("del /f /q \"" + exe + "\" 2>nul");
            sb.AppendLine("if exist \"" + exe + "\" (");
            sb.AppendLine("  set /a tries+=1");
            sb.AppendLine("  if %tries% lss 20 (ping 127.0.0.1 -n 2 >nul & goto again)");
            sb.AppendLine(")");
            sb.AppendLine("rmdir \"" + exeDir + "\" 2>nul");       // only succeeds when the folder is empty now
            sb.AppendLine("(goto) 2>nul & del \"%~f0\"");
            File.WriteAllText(bat, sb.ToString(), Encoding.Default);

            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + bat + "\"");
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not start the removal: " + ex.Message, "Self-destruct", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Environment.Exit(0);            // exit at once: nothing may write into the folder again
    }
}
