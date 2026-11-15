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
    //  UI tick
    // ===============================================================
    void OnUiTick(object sender, EventArgs e)
    {
        double pos = 0;
        if (EngOk && cur != null)
        {
            int st = 0;
            bool ok = true;
            try
            {
                st = (int)eng.playState;
                pos = Convert.ToDouble(eng.controls.currentPosition);
            }
            catch { ok = false; }

            if (ok)
            {
                if (st == 3)
                {
                    sawPlaying = true;
                    failCount = 0;
                    if (cacheAfterPlay != null) { Track ct = cacheAfterPlay; cacheAfterPlay = null; EnsureCached(ct, false, false); }
                }
                if (expectPlaying)
                {
                    if (sawPlaying && (st == 8 || st == 1)) { HandleEnded(); return; }
                    if (CheckStartFailure(st)) return;
                }
                try
                {
                    int d = (int)Math.Round(Convert.ToDouble(eng.currentMedia.duration));
                    if (d > 0 && (cur.Dur <= 0 || (sawPlaying && Math.Abs(d - cur.Dur) >= 2 && d >= pos - 2)))
                    {
                        cur.Dur = d;
                        timeTot = Util.Fmt(d);
                        if (playerView != null) playerView.DurationSec = d;
                        bar.Invalidate();
                    }
                }
                catch { }
                int dur = cur.Dur;
                bool userSeekingNow = seek.IsDragging || (playerView != null && (playerView.IsDraggingSeek || playerView.RecentSeekHold));
                if (!userSeekingNow)
                {
                    double v = dur > 0 ? Math.Min(1.0, pos / dur) : 0;
                    if (Math.Abs(v - seek.Value) > 0.0004)
                    {
                        seek.Value = v;
                        seek.Invalidate();
                        bar.Invalidate(new Rectangle(8, 6, 56, 56));
                    }
                    string a = Util.Fmt((int)pos);
                    if (a != timeCur) { timeCur = a; bar.Invalidate(); }
                }
                string b = Util.Fmt(dur);
                if (b != timeTot) { timeTot = b; bar.Invalidate(); }
            }
        }
        if (expectPlaying && pos > listenSec) listenSec = pos;
        if (playerView.Visible)
        {
            if (!playerView.IsDraggingSeek && !playerView.RecentSeekHold)
            {
                playerView.Progress = seek != null ? seek.Value : 0.0;
                playerView.TimeCur = timeCur ?? "0:00";
            }
            if (cur != null && cur.Dur > 0) playerView.DurationSec = cur.Dur;
            playerView.TimeTot = timeTot ?? "0:00";
            playerView.VolumePct = volume;
            playerView.Muted = muted;
            playerView.Tick(pos);
        }
        if (island != null && island.Visible)
        {
            island.Progress = seek != null ? seek.Value : 0.0;
            island.PositionSec = pos;
            island.TimeCur = timeCur ?? "0:00";
            island.TimeTot = timeTot ?? "0:00";
            island.IsPlaying = expectPlaying && cur != null;
            island.VolumePct = volume;
            island.Muted = muted;
            island.RepeatMode = repeat;
            island.AccentColor = Theme.Accent;
        }

        // Sleep Timer check
        if (sleepTimerUntil > DateTime.MinValue)
        {
            if (DateTime.Now >= sleepTimerUntil)
            {
                sleepTimerUntil = DateTime.MinValue;
                UpdateSleepTimerLabel();
                if (expectPlaying) TogglePlay();
            }
            else if (DateTime.Now.Second % 5 == 0)
            {
                UpdateSleepTimerLabel();
            }
        }

        // accent colour glide
        if (Util.ColorDist(Theme.Accent, targetAccent) > 2)
        {
            Theme.Accent = Util.Lerp(Theme.Accent, targetAccent, 0.18);
            Theme.OnAccent = Theme.OnOf(Theme.Accent);
            bar.Invalidate(true);
            list.Invalidate();
            search.Invalidate();
            if (playerView.Visible) playerView.Invalidate();
        }
        else if (Theme.Accent != targetAccent)
        {
            Theme.Accent = targetAccent;
            Theme.OnAccent = Theme.OnOf(Theme.Accent);
            bar.Invalidate(true);
            list.Invalidate();
        }
        UpdateStatusText(false);
        bool loading = IsLoadingNow();
        if (loading != lastLoading)
        {
            lastLoading = loading;
            list.LoadingCurrent = loading;
            bar.Invalidate();
        }
        if (sawPlaying && expectPlaying && prefetchGen != playGen && pos > 3.0) PrefetchNext();
    }
}