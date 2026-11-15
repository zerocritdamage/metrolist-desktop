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
    //  Playback
    // ===============================================================
    void StartQueue(List<Track> tracks, int start, bool shuffleNow)
    {
        if (tracks == null || tracks.Count == 0) return;
        baseQueue = new List<Track>(tracks);
        queue = new List<Track>(tracks);
        qIndex = shuffleNow ? rnd.Next(queue.Count) : Math.Max(0, Math.Min(start, queue.Count - 1));
        if (shuffleNow && !shuffle) { shuffle = true; UpdateModeButtons(); }
        if (shuffle) ShuffleKeepCurrent();
        PlayIndex(qIndex);
    }

    void ShuffleKeepCurrent()
    {
        Track c = queue[qIndex];
        List<Track> rest = new List<Track>(baseQueue);
        rest.Remove(c);
        for (int i = rest.Count - 1; i > 0; i--)
        {
            int j = rnd.Next(i + 1);
            Track tmp = rest[i]; rest[i] = rest[j]; rest[j] = tmp;
        }
        queue = new List<Track>();
        queue.Add(c);
        queue.AddRange(rest);
        qIndex = 0;
    }

    void ToggleShuffle()
    {
        shuffle = !shuffle;
        if (queue.Count > 0 && cur != null)
        {
            if (shuffle)
            {
                qIndex = Math.Max(0, queue.IndexOf(cur));
                ShuffleKeepCurrent();
            }
            else
            {
                queue = new List<Track>(baseQueue);
                qIndex = Math.Max(0, queue.IndexOf(cur));
            }
        }
        UpdateModeButtons();
        SaveSettings();
        RefreshQueueSidebar();
    }

    void PlayIndex(int i)
    {
        if (i < 0 || i >= queue.Count) return;
        RecordListen();
        qIndex = i;
        cur = queue[i];
        playGen++;
        waitingForCache = false;
        cacheAfterPlay = null;
        srcIsFile = true;
        sawPlaying = false;
        expectPlaying = true;
        loadStart = DateTime.Now;
        if (!EngOk) { AskInstallMpv(); return; }
        {
            if (cur.IsOnline) PlayOnline(cur);
            else StartSource(cur.Src, true);
        }
        seek.Value = 0;
        seek.Invalidate();
        timeCur = "0:00";
        timeTot = Util.Fmt(cur.Dur);
        if (bar != null && !bar.Visible && !playerWanted) LayoutAll();
        OnTrackChanged();
    }

    void Advance(bool auto)
    {
        if (queue.Count == 0) return;
        if (auto && repeat == 2) { PlayIndex(qIndex); return; }
        int n = qIndex + 1;
        if (n >= queue.Count)
        {
            if (repeat == 1 || !auto) n = 0;
            else { StopAtEnd(); return; }
        }
        PlayIndex(n);
    }

    void Prev()
    {
        if (queue.Count == 0) return;
        double pos = 0;
        try { if (EngOk) pos = Convert.ToDouble(eng.controls.currentPosition); } catch { }
        if (pos > 3) { SeekTo(0); return; }
        int n = qIndex - 1;
        if (n < 0) n = repeat == 1 ? queue.Count - 1 : 0;
        PlayIndex(n);
    }

    void StopAtEnd()
    {
        RecordListen();
        expectPlaying = false;
        try { if (EngOk) eng.controls.stop(); } catch { }
        seek.Value = 0;
        seek.Invalidate();
        timeCur = "0:00";
        UpdatePlayButton();
        RefreshPlayingFlag();
    }

    void TogglePlay()
    {
        if (cur == null)
        {
            if (list.Rows.Count > 0)
            {
                int first = -1;
                for (int i = 0; i < list.Rows.Count; i++) if (!list.Rows[i].IsHeader) { first = i; break; }
                if (first >= 0) OnActivated(first);
            }
            return;
        }
        if (!EngOk) { AskInstallMpv(); return; }
        try
        {
            if (expectPlaying)
            {
                expectPlaying = false;
                eng.controls.pause();
            }
            else
            {
                int st = (int)eng.playState;
                if (st == 1 || st == 8 || st == 0) { PlayIndex(qIndex); return; }
                expectPlaying = true;
                eng.controls.play();
            }
        }
        catch { }
        UpdatePlayButton();
        RefreshPlayingFlag();
        double curPos = 0;
        try { if (EngOk) curPos = Convert.ToDouble(eng.controls.currentPosition); } catch { }
        IntegrationsService.UpdateDiscordPresence(cur, expectPlaying, curPos);
        if (ListenTogetherService.IsConnected && ListenTogetherService.IsHost)
            ListenTogetherService.BroadcastPlayback(expectPlaying ? "play" : "pause", cur, curPos, expectPlaying);
    }

    void SeekTo(double sec)
    {
        if (!EngOk) return;
        int dur = DurationNow();
        if (dur > 0)
        {
            double frac = Math.Max(0.0, Math.Min(1.0, sec / dur));
            if (seek != null) { seek.Value = frac; seek.Invalidate(); }
            if (playerView != null)
            {
                playerView.Progress = frac;
                playerView.TimeCur = Util.Fmt((int)Math.Round(sec));
                playerView.Invalidate();
            }
            timeCur = Util.Fmt((int)Math.Round(sec));
            bar.Invalidate();
        }
        try { eng.controls.currentPosition = sec; } catch { }
        IntegrationsService.UpdateDiscordPresence(cur, expectPlaying, sec);
        if (ListenTogetherService.IsConnected && ListenTogetherService.IsHost)
            ListenTogetherService.BroadcastPlayback("seek", cur, sec, expectPlaying);
    }

    int DurationNow()
    {
        if (EngOk)
        {
            try
            {
                int d = (int)Math.Round(Convert.ToDouble(eng.currentMedia.duration));
                if (d > 0 && cur != null && (cur.Dur <= 0 || (sawPlaying && Math.Abs(d - cur.Dur) >= 2)))
                {
                    cur.Dur = d;
                    return d;
                }
                if (cur == null && d > 0) return d;
            }
            catch { }
        }
        if (cur != null && cur.Dur > 0) return cur.Dur;
        return 0;
    }

    void SetVolume(int v)
    {
        volume = Math.Max(0, Math.Min(100, v));
        muted = false;
        if (EngOk)
        {
            try { eng.settings.volume = volume; eng.settings.mute = false; } catch { }
        }
        SaveSettings();
    }

    void ToggleMute()
    {
        muted = !muted;
        try { if (EngOk) eng.settings.mute = muted; } catch { }
    }

    void EnqueueInit(Track t)
    {
        if (queue.Count == 0)
        {
            baseQueue = new List<Track>(new Track[] { t });
            queue = new List<Track>(new Track[] { t });
            PlayIndex(0);
        }
    }

    void Enqueue(Track t)
    {
        if (queue.Count == 0) { EnqueueInit(t); return; }
        queue.Add(t);
        baseQueue.Add(t);
        RefreshQueueSidebar();
    }

    void PlayNext(Track t)
    {
        if (queue.Count == 0) { EnqueueInit(t); return; }
        queue.Insert(qIndex + 1, t);
        int bi = cur != null ? baseQueue.IndexOf(cur) : baseQueue.Count - 1;
        baseQueue.Insert(Math.Max(0, bi) + 1, t);
        RefreshQueueSidebar();
    }

    void RemoveFromQueue(int i)
    {
        if (i < 0 || i >= queue.Count) return;
        Track t = queue[i];
        queue.RemoveAt(i);
        baseQueue.Remove(t);
        if (i < qIndex) qIndex--;
        else if (i == qIndex)
        {
            if (queue.Count == 0) { qIndex = -1; StopAtEnd(); }
            else { qIndex = Math.Min(qIndex, queue.Count - 1); PlayIndex(qIndex); }
        }
        RefreshList(true);
    }

    void HandleEnded()
    {
        sawPlaying = false;
        if (sleepStopAtTrackEnd)
        {
            sleepStopAtTrackEnd = false;
            UpdateSleepTimerLabel();
            StopAtEnd();
            return;
        }
        Advance(true);
    }

    void HandleFailed()
    {
        failCount++;
        if (failCount >= Math.Min(Math.Max(1, queue.Count), 5)) { failCount = 0; StopAtEnd(); }
        else Advance(true);
    }
}
