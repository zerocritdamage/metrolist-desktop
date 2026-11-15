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
{    // ===============================================================
    //  Window chrome & closing
    // ===============================================================
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Gfx.DarkTitleBar(Handle);
    }

    void OnClosing(object sender, FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && trayClose && !exiting)
        {
            e.Cancel = true;
            Hide();
            if (!trayHinted)
            {
                trayHinted = true;
                tray.ShowBalloonTip(2500, "Metrolist", "Still playing in the tray. Right-click the icon to exit.", ToolTipIcon.Info);
            }
            return;
        }
        SaveSettings();
        SavePlaylists();
        SaveCache();
        SaveOnline();
    }
}
