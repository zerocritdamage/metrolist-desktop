using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{    // ---------------- playback of online tracks ----------------
    void StartSource(string src, bool isFile)
    {
        awaitingStreamResolve = false;
        srcIsFile = isFile;
        sawPlaying = false;
        expectPlaying = true;
        loadStart = DateTime.Now;
        try
        {
            mpvEngine.URL = src;
            mpvEngine.Play();
        }
        catch { }
    }

    readonly object streamResolveLock = new object();
    int pendingResolveGen = 0;
    Track pendingResolveTrack = null;
    bool streamResolveRunning = false;

    void ApplyBackfilledTrackMeta(Track targetTrack, string rawAuthor, string channelId, int durSec)
    {
        if (targetTrack == null) return;
        bool changed = false;
        string cleaned = Track.CleanArtist(rawAuthor);
        if (string.IsNullOrEmpty(targetTrack.Artist) && !string.IsNullOrEmpty(cleaned))
        {
            targetTrack.Artist = cleaned;
            targetTrack.Artists = null;
            changed = true;
        }
        if (string.IsNullOrEmpty(targetTrack.ChannelId) && !string.IsNullOrEmpty(channelId))
        {
            targetTrack.ChannelId = channelId;
            changed = true;
        }
        if (targetTrack.Dur <= 0 && durSec > 0)
        {
            targetTrack.Dur = durSec;
            changed = true;
        }
        if (!changed) return;

        SaveOnline();
        if (cur == targetTrack)
        {
            if (playerView != null) playerView.Artist = targetTrack.ArtistShown;
            SyncPlayerViewState();
            SyncWindowsMediaControls(false);
            SyncDiscordPresence();
            if (bar != null && bar.Visible) bar.Invalidate();
            if (list != null && list.Visible) list.Invalidate();
            if (queueSidebar != null && queueSidebar.Visible) queueSidebar.Invalidate();
            if (lyricsFor == targetTrack && (curLyrics == null || curLyrics.Lines == null || curLyrics.Lines.Count == 0))
            {
                lyricsFor = null;
                LoadLyricsIfNeeded();
            }
        }
    }

    void DrainStreamResolveQueue(object state)
    {
        while (true)
        {
            int gen;
            Track targetTrack;
            lock (streamResolveLock)
            {
                if (pendingResolveTrack == null)
                {
                    streamResolveRunning = false;
                    return;
                }
                gen = pendingResolveGen;
                targetTrack = pendingResolveTrack;
                pendingResolveTrack = null;
            }
            if (IsDisposed || gen != Interlocked.CompareExchange(ref playGen, 0, 0) || targetTrack == null)
                continue;

            string vid = targetTrack.VideoId;
            StreamFormatInfo streamInfo = YouTubeService.ResolveAudioStream(vid, delegate
            {
                return IsDisposed || gen != Interlocked.CompareExchange(ref playGen, 0, 0);
            });
            if (IsDisposed || gen != Interlocked.CompareExchange(ref playGen, 0, 0))
                continue;

            string streamUrl = streamInfo != null ? streamInfo.Url : null;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || gen != playGen || cur != targetTrack) return;
                    if (!string.IsNullOrEmpty(streamUrl))
                    {
                        curStreamInfo = streamInfo;
                        ApplyBackfilledTrackMeta(targetTrack, streamInfo.Author, streamInfo.ChannelId, streamInfo.DurationSec);
                        StartSource(streamUrl, false);
                        cacheAfterPlay = cacheEnabled ? targetTrack : null;
                    }
                    else
                    {
                        OnlineStreamFailed(gen);
                    }
                }));
            }
            catch { }
        }
    }

    void PlayOnline(Track t)
    {
        Keep(t);
        AddHistory(t);

        string file = PlayablePath(t);
        if (file != null)
        {
            curStreamInfo = null;
            string cachePath;
            if (cacheMap.TryGetValue(t.VideoId, out cachePath) && string.Equals(cachePath, file, StringComparison.OrdinalIgnoreCase))
            {
                try { File.SetLastWriteTimeUtc(file, DateTime.UtcNow); } catch { }
            }
            StartSource(file, true);
            if (string.IsNullOrEmpty(t.Artist) && !string.IsNullOrEmpty(t.VideoId))
            {
                Track metaTarget = t;
                MetrolistBrowse.FetchTrackInfo(metaTarget.VideoId, delegate(string ti, string a, int d, string ch)
                {
                    if (IsDisposed) return;
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (!IsDisposed) ApplyBackfilledTrackMeta(metaTarget, a, ch, d);
                        }));
                    }
                    catch { }
                });
            }
            return;
        }

        if (mpvEngine == null)
        {
            ApplyEngine();
            if (mpvEngine == null)
            {
                M3DialogForm.ShowAlert(this, "Metrolist", "Could not initialize mpv player engine (mpv-2.dll).");
                return;
            }
        }

        curStreamInfo = null;
        srcIsFile = false;
        sawPlaying = false;
        expectPlaying = true;
        awaitingStreamResolve = true;
        try { if (EngOk) mpvEngine.Stop(); } catch { }
        loadStart = DateTime.Now;
        UpdatePlayButton();
        UpdateStatusText(false);

        int gen = Interlocked.Increment(ref playGen);
        lock (streamResolveLock)
        {
            pendingResolveGen = gen;
            pendingResolveTrack = t;
            if (!streamResolveRunning)
            {
                streamResolveRunning = true;
                ThreadPool.QueueUserWorkItem(DrainStreamResolveQueue);
            }
        }
    }

    void TryUseCache(int expectedGen)
    {
        if (expectedGen != playGen) return;
        string p = PlayablePath(cur);
        if (p == null) return;
        waitingForCache = false;
        StartSource(p, true);
    }

    // The direct stream did not start: fall back to saving the song and playing the file.
    void OnlineStreamFailed()
    {
        OnlineStreamFailed(playGen);
    }

    void OnlineStreamFailed(int expectedGen)
    {
        if (cur == null || expectedGen != playGen) return;
        awaitingStreamResolve = false;
        if (srcIsFile) { HandleFailed(); return; }
        waitingForCache = true;
        loadStart = DateTime.Now;
        if (PlayablePath(cur) != null) TryUseCache(expectedGen);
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
