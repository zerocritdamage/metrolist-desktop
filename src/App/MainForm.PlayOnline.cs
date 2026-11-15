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
{    // ---------------- playback of online tracks ----------------
    void StartSource(string src, bool isFile)
    {
        srcIsFile = isFile;
        sawPlaying = false;
        expectPlaying = true;
        loadStart = DateTime.Now;
        try
        {
            eng.URL = src;
            eng.controls.play();
        }
        catch { }
    }

    void PlayOnline(Track t)
    {
        Keep(t);
        AddHistory(t);

        string file = PlayablePath(t);
        if (file != null)
        {
            if (!dlMap.ContainsKey(t.VideoId)) { try { File.SetLastWriteTimeUtc(file, DateTime.UtcNow); } catch { } }
            StartSource(file, true);
            return;
        }

        if (mpvEngine == null)
        {
            ApplyEngine();
            if (mpvEngine == null)
            {
                MessageBox.Show(this, "Could not initialize mpv player engine (mpv-2.dll).", "Metrolist", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }

        srcIsFile = false;
        sawPlaying = false;
        expectPlaying = true;
        loadStart = DateTime.Now;
        UpdatePlayButton();
        UpdateStatusText(false);

        int gen = ++playGen;
        string vid = t.VideoId;
        Track targetTrack = t;

        // Resolve direct audio stream URL using YouTubeService (VISIONOS / ANDROID_VR client)
        ThreadPool.QueueUserWorkItem(delegate
        {
            string streamUrl = YouTubeService.ResolveAudioStreamUrl(vid);
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != playGen || cur != targetTrack) return;
                    if (!string.IsNullOrEmpty(streamUrl))
                    {
                        StartSource(streamUrl, false);
                        cacheAfterPlay = cacheEnabled ? targetTrack : null;
                    }
                    else
                    {
                        OnlineStreamFailed();
                    }
                }));
            }
            catch { }
        });
    }

    void TryUseCache()
    {
        string p = PlayablePath(cur);
        if (p == null) return;
        waitingForCache = false;
        StartSource(p, true);
    }

    // The direct stream did not start: fall back to saving the song and playing the file.
    void OnlineStreamFailed()
    {
        if (cur == null) return;
        if (srcIsFile) { HandleFailed(); return; }
        waitingForCache = true;
        loadStart = DateTime.Now;
        if (PlayablePath(cur) != null) TryUseCache();
        else EnsureCached(cur, false, true);
    }

    bool CheckStartFailure(int st)
    {
        if (sawPlaying || cur == null) return false;
        double el = (DateTime.Now - loadStart).TotalSeconds;
        if (cur.IsOnline && !srcIsFile)
        {
            if (waitingForCache)
            {
                if (el > 300) { waitingForCache = false; HandleFailed(); return true; }
                return false;
            }
            if (el > 60 || (el > 6 && (st == 1 || st == 10 || st == 0))) OnlineStreamFailed();
            return false;
        }
        if (el > 10) { HandleFailed(); return true; }
        return false;
    }

    // look up and save the next song while the current one plays, so the next one starts instantly too
    void PrefetchNext()
    {
        prefetchGen = playGen;
        if (queue.Count < 2 || repeat == 2) return;
        int n = qIndex + 1;
        if (n >= queue.Count)
        {
            if (repeat == 1) n = 0; else return;
        }
        Track t = queue[n];
        if (!t.IsOnline || PlayablePath(t) != null) return;
        if (cacheEnabled) EnsureCached(t, false, false);
    }
}
