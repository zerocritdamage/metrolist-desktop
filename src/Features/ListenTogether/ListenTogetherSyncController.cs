using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    string pendingRemoteSyncVideoId;
    double pendingRemoteSeekSec;
    DateTime pendingRemoteSyncAtUtc;
    bool pendingRemotePlay = true;
    long uiRemotePlaybackSeq = 0;
    long lastAppliedUiRemoteRev = 0;
    long pendingRemoteSyncRev = 0;

    void DrainPendingHostFreestyleRequest()
    {
        HostFreestyleRequest req;
        while ((req = ListenTogetherService.TakePendingHostFreestyleRequest()) != null)
        {
            if (IsDisposed || !ListenTogetherService.IsConnected || !ListenTogetherService.IsHost || ListenTogetherService.SongVotingEnabled)
                return;
            if (req.SessionId != ListenTogetherService.SessionId || req.ModeEpoch != ListenTogetherService.ModeEpoch)
                continue;
            bool changed = false;
            if (req.HasTrack && req.TrackSuggestion != null && !string.IsNullOrEmpty(req.TrackSuggestion.TrackId))
            {
                ListenTogetherSuggestion sug = req.TrackSuggestion;
                Track onlineT = GetOnline(sug.TrackId, string.IsNullOrEmpty(sug.Title) ? sug.TrackId : sug.Title,
                    string.IsNullOrEmpty(sug.Artist) ? "Unknown Artist" : sug.Artist, sug.DurationSec, "");
                StartQueue(new List<Track> { onlineT }, 0, false);
                if (undoSnackbar != null)
                    undoSnackbar.ShowTrackNotification((sug.SuggestedBy ?? "Guest") + " changed song", onlineT, null, 3600, null);
                changed = true;
            }
            else if (req.SkipDelta != 0 && queue.Count > 0)
            {
                int baseIdx = qIndex >= 0 ? qIndex : 0;
                int targetIdx = ((baseIdx + req.SkipDelta) % queue.Count + queue.Count) % queue.Count;
                PlayIndex(targetIdx);
                changed = true;
            }
            if (req.HasSeek)
            {
                SeekTo(Math.Max(0.0, req.SeekPosSec));
                changed = true;
            }
            if (req.HasPlayPause)
            {
                if (req.WantPlay && !expectPlaying) { TogglePlay(); changed = true; }
                else if (!req.WantPlay && expectPlaying) { TogglePlay(); changed = true; }
            }
            if (changed)
            {
                if (list != null && list.Visible) list.Invalidate();
                if (queueSidebar != null && queueSidebar.Visible) queueSidebar.Invalidate();
                if (playerView != null && playerView.Visible) playerView.Invalidate();
                if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
            }
        }
    }

    void OnRemoteListenTogetherPlayback(string act, string videoId, string title, string artist, int durSec, double posSec, bool isPlaying, long rev)
    {
        long seq = Interlocked.Increment(ref uiRemotePlaybackSeq);
        try
        {
            BeginInvoke(new Action(delegate
            {
                if (IsDisposed || !ListenTogetherService.IsConnected || ListenTogetherService.IsHost)
                    return;
                if (rev > 0)
                {
                    if (rev < lastAppliedUiRemoteRev) return;
                    if (rev == lastAppliedUiRemoteRev && string.Equals(act, "sync_state", StringComparison.OrdinalIgnoreCase) &&
                        cur != null && !string.IsNullOrEmpty(videoId) && string.Equals(cur.VideoId, videoId, StringComparison.OrdinalIgnoreCase))
                        return;
                    lastAppliedUiRemoteRev = rev;
                }
                else
                {
                    if (seq < Interlocked.Read(ref uiRemotePlaybackSeq) && string.Equals(act, "change_track", StringComparison.OrdinalIgnoreCase))
                        return;
                }

                if (!string.IsNullOrEmpty(videoId) && (cur == null || cur.VideoId != videoId))
                {
                    Track t = GetOnline(videoId, string.IsNullOrEmpty(title) ? videoId : title, string.IsNullOrEmpty(artist) ? "Listen Together" : artist, durSec, "");
                    pendingRemoteSyncVideoId = videoId;
                    pendingRemoteSeekSec = Math.Max(0.0, posSec);
                    pendingRemoteSyncAtUtc = DateTime.UtcNow;
                    pendingRemotePlay = isPlaying;
                    pendingRemoteSyncRev = rev;
                    applyingRemoteListenTogether = true;
                    try
                    {
                        int existingIdx = FindTrackInList(queue, t);
                        if (existingIdx >= 0)
                        {
                            queue[existingIdx] = t;
                            PlayIndex(existingIdx);
                        }
                        else
                        {
                            StartQueue(new List<Track> { t }, 0, false);
                        }
                    }
                    finally
                    {
                        applyingRemoteListenTogether = false;
                    }
                    return;
                }
                if (cur == null)
                {
                    if (string.IsNullOrEmpty(videoId))
                        ListenTogetherService.RequestHostStateResync();
                    return;
                }
                if (pendingRemoteSyncVideoId != null && cur.VideoId == pendingRemoteSyncVideoId)
                {
                    pendingRemoteSeekSec = Math.Max(0.0, posSec);
                    pendingRemoteSyncAtUtc = DateTime.UtcNow;
                    pendingRemotePlay = isPlaying;
                    pendingRemoteSyncRev = rev;
                    return;
                }
                double curPos = 0.0;
                try { if (EngOk) curPos = mpvEngine.Position; } catch { }
                applyingRemoteListenTogether = true;
                try
                {
                    bool isSeekAct = string.Equals(act, "seek", StringComparison.OrdinalIgnoreCase);
                    if (isSeekAct)
                    {
                        if (DateTime.UtcNow >= suppressRemoteSeekUntilUtc && Math.Abs(posSec - curPos) > 0.25)
                            SeekTo(Math.Max(0.0, posSec));
                    }
                    else if (Math.Abs(posSec - curPos) > 2.0)
                    {
                        SeekTo(Math.Max(0.0, posSec));
                    }
                    if (string.Equals(act, "pause", StringComparison.OrdinalIgnoreCase) || (!isPlaying && string.Equals(act, "sync_state", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (expectPlaying) TogglePlay();
                    }
                    else if (string.Equals(act, "play", StringComparison.OrdinalIgnoreCase) || (isPlaying && string.Equals(act, "sync_state", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (!expectPlaying) TogglePlay();
                    }
                }
                finally
                {
                    applyingRemoteListenTogether = false;
                }
            }));
        }
        catch { }
    }

    bool IsRemoteQueueSyncing { get { return false; } }

    void OnRemoteListenTogetherQueueBatch(List<Track> batch)
    {
        try
        {
            BeginInvoke(new Action(delegate
            {
                if (IsDisposed || ListenTogetherService.IsHost || !ListenTogetherService.IsConnected)
                    return;

                List<Track> nextQueue = new List<Track>();
                int nextCurIdx = -1;
                if (batch != null)
                {
                    for (int i = 0; i < batch.Count; i++)
                    {
                        Track bt = batch[i];
                        if (bt == null || string.IsNullOrEmpty(bt.VideoId)) continue;
                        Track resolved = GetOnline(bt.VideoId,
                            string.IsNullOrEmpty(bt.Title) ? bt.VideoId : bt.Title,
                            string.IsNullOrEmpty(bt.Artist) ? "Listen Together" : bt.Artist,
                            bt.Dur, "");
                        if (cur != null && nextCurIdx < 0 && Track.SameIdentity(cur, resolved))
                            nextCurIdx = nextQueue.Count;
                        nextQueue.Add(resolved);
                    }
                }

                if (cur != null && nextCurIdx < 0)
                {
                    if (nextQueue.Count > 0)
                    {
                        nextQueue.Insert(0, cur);
                        nextCurIdx = 0;
                    }
                    else
                    {
                        nextQueue.Add(cur);
                        nextCurIdx = 0;
                    }
                }

                bool sameItems = nextQueue.Count == queue.Count;
                if (sameItems)
                {
                    for (int i = 0; i < nextQueue.Count; i++)
                    {
                        if (!Track.SameIdentity(nextQueue[i], queue[i]))
                        {
                            sameItems = false;
                            break;
                        }
                    }
                }
                if (sameItems)
                {
                    if (qIndex != nextCurIdx)
                    {
                        qIndex = nextCurIdx;
                        RefreshQueueSidebar();
                    }
                    return;
                }

                queue = nextQueue;
                baseQueue = new List<Track>(nextQueue);
                qIndex = nextCurIdx;
                if (nextCurIdx >= 0 && nextCurIdx < queue.Count) cur = queue[nextCurIdx];
                RefreshQueueSidebar();
            }));
        }
        catch { }
    }
}
