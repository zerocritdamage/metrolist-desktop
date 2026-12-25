using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Room config encoding, host freestyle staging, and queue sync for ListenTogetherService
static partial class ListenTogetherService
{
    private static string EncodeRoomConfig()
    {
        return EncodeRoomConfig(Interlocked.Read(ref _hostPlaybackRev), null);
    }

    private static string EncodeRoomConfig(long playbackRev, bool? isPlayingOpt)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append(RoomConfigPrefix);
        sb.Append("v=").Append(_songVotingEnabled ? "1" : "0");
        sb.Append(";r=").Append(VotesRequired);
        sb.Append(";m=").Append(VoteMinUsers);
        sb.Append(";s=").Append(MaxRoomSize);
        if (playbackRev > 0)
            sb.Append(";rev=").Append(playbackRev);
        if (isPlayingOpt.HasValue)
            sb.Append(";p=").Append(isPlayingOpt.Value ? "1" : "0");
        return sb.ToString();
    }

    private static bool TryApplyHostRoomConfig(string raw)
    {
        long parsedRev;
        bool hasPlaying;
        bool parsedPlaying;
        return TryApplyHostRoomConfig(raw, out parsedRev, out hasPlaying, out parsedPlaying);
    }

    private static bool TryApplyHostRoomConfig(string raw, out long parsedRev, out bool hasPlaying, out bool parsedPlaying)
    {
        parsedRev = 0;
        hasPlaying = false;
        parsedPlaying = false;
        if (string.IsNullOrEmpty(raw) || !raw.StartsWith(RoomConfigPrefix, StringComparison.Ordinal))
            return false;
        string body = raw.Substring(RoomConfigPrefix.Length);
        bool v = RoomSongVotingEnabled;
        int r = RoomVotesRequired;
        int m = RoomVoteMinUsers;
        int s = RoomMaxRoomSize;
        string[] parts = body.Split(';');
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            string k = part.Substring(0, eq);
            string val = part.Substring(eq + 1);
            int parsed;
            long parsedLong;
            if (k == "v") v = (val != "0");
            else if (k == "r" && int.TryParse(val, out parsed)) r = Math.Max(0, Math.Min(8, parsed));
            else if (k == "m" && int.TryParse(val, out parsed)) m = Math.Max(1, Math.Min(8, parsed));
            else if (k == "s" && int.TryParse(val, out parsed)) s = Math.Max(2, Math.Min(16, parsed));
            else if (k == "rev" && long.TryParse(val, out parsedLong) && parsedLong > 0) parsedRev = parsedLong;
            else if (k == "p") { hasPlaying = true; parsedPlaying = (val != "0"); }
        }
        bool votingChanged = HasHostRoomConfig && (RoomSongVotingEnabled != v);
        RoomSongVotingEnabled = v;
        RoomVotesRequired = r;
        RoomVoteMinUsers = m;
        RoomMaxRoomSize = s;
        HasHostRoomConfig = true;
        if (votingChanged)
        {
            Interlocked.Increment(ref _modeEpoch);
            ClearPendingGuestFreestyle();
        }
        if (!RoomSongVotingEnabled)
        {
            lock (_usersLock)
            {
                Suggestions.Clear();
                _localVotedTrackIds.Clear();
                HasUnreadVotes = false;
            }
        }
        return true;
    }

    private static int ComputeAdaptiveDelayMs(int burstCount, int baseMs, int medMs, int heavyMs)
    {
        if (burstCount <= 2) return baseMs;
        if (burstCount <= 5) return medMs;
        return heavyMs;
    }

    private static void ClearPendingHostFreestyle()
    {
        lock (_hostFreestyleLock)
        {
            try { if (_hostFreestyleFlushTimer != null) _hostFreestyleFlushTimer.Dispose(); } catch { }
            _hostFreestyleFlushTimer = null;
            _pendingHostFreestyle = null;
            _hostFreestyleReady = false;
            _hostFreestyleNotifyQueued = false;
            _hostFreestyleBurstCount = 0;
            _hostFreestylePendingSinceTicks = 0;
        }
    }

    private static void ClearPendingHostBroadcast()
    {
        lock (_hostBroadcastLock)
        {
            try { if (_hostBroadcastFlushTimer != null) _hostBroadcastFlushTimer.Dispose(); } catch { }
            _hostBroadcastFlushTimer = null;
            _hostPendingBroadcastAction = null;
            _hostPendingBroadcastTrack = null;
            _hostPendingBroadcastPos = 0.0;
            _hostPendingBroadcastPlaying = false;
            _hostPendingBroadcastRev = 0;
            _hostPendingBroadcastSessionId = 0;
            _hostBroadcastBurstCount = 0;
            _hostBroadcastPendingSinceTicks = 0;
        }
    }

    private static void ClearPendingGuestFreestyle()
    {
        lock (_guestSlotLock)
        {
            _guestPendingTrack = null;
            _guestPendingSkipDelta = 0;
            _guestPendingPlayPause = null;
            _guestHasPendingSeek = false;
            _guestPendingSeekSec = 0.0;
            _guestPendingModeEpoch = 0;
            _guestPendingSessionId = 0;
            _guestTrackBurstCount = 0;
            _guestBurstPendingSinceTicks = 0;
        }
    }

    public static HostFreestyleRequest TakePendingHostFreestyleRequest()
    {
        HostFreestyleRequest req;
        lock (_hostFreestyleLock)
        {
            if (!_hostFreestyleReady || _pendingHostFreestyle == null)
                return null;
            req = _pendingHostFreestyle;
            _pendingHostFreestyle = null;
            _hostFreestyleReady = false;
            _hostFreestyleNotifyQueued = false;
            _lastHostFreestyleExecTicks = DateTime.UtcNow.Ticks;
        }
        return req;
    }

    private static void FlushHostFreestyleSlot(object state)
    {
        bool shouldNotify = false;
        lock (_hostFreestyleLock)
        {
            if (_pendingHostFreestyle == null || !IsConnected || !IsHost || _songVotingEnabled ||
                _pendingHostFreestyle.SessionId != SessionId || _pendingHostFreestyle.ModeEpoch != ModeEpoch)
            {
                _pendingHostFreestyle = null;
                _hostFreestyleReady = false;
                _hostFreestylePendingSinceTicks = 0;
                _hostFreestyleBurstCount = 0;
                _hostFreestyleNotifyQueued = false;
                return;
            }
            _hostFreestyleReady = true;
            _hostFreestylePendingSinceTicks = 0;
            _hostFreestyleBurstCount = 0;
            if (!_hostFreestyleNotifyQueued)
            {
                _hostFreestyleNotifyQueued = true;
                shouldNotify = true;
            }
        }
        if (shouldNotify) NotifyHostFreestylePending();
    }

    private static bool StageHostFreestyleLocked(bool isTrack, ListenTogetherSuggestion sug, int skipDelta, string fromUser, bool hasSeek, double seekSec, bool hasPlayPause, bool wantPlay)
    {
        if (_pendingHostFreestyle == null) _pendingHostFreestyle = new HostFreestyleRequest();
        if (isTrack)
        {
            _pendingHostFreestyle.HasTrack = true;
            _pendingHostFreestyle.TrackSuggestion = sug;
            _pendingHostFreestyle.SkipDelta = 0;
            _pendingHostFreestyle.SkipFromUser = fromUser;
            _pendingHostFreestyle.HasSeek = false;
            _pendingHostFreestyle.HasPlayPause = false;
        }
        else if (skipDelta != 0)
        {
            _pendingHostFreestyle.HasTrack = false;
            _pendingHostFreestyle.TrackSuggestion = null;
            _pendingHostFreestyle.HasSeek = false;
            _pendingHostFreestyle.HasPlayPause = false;
            int nextDelta = _pendingHostFreestyle.SkipDelta + skipDelta;
            if (nextDelta > 25) nextDelta = 25;
            else if (nextDelta < -25) nextDelta = -25;
            _pendingHostFreestyle.SkipDelta = nextDelta;
            _pendingHostFreestyle.SkipFromUser = fromUser;
        }
        else if (hasSeek)
        {
            _pendingHostFreestyle.HasSeek = true;
            _pendingHostFreestyle.SeekPosSec = seekSec;
        }
        else if (hasPlayPause)
        {
            _pendingHostFreestyle.HasPlayPause = true;
            _pendingHostFreestyle.WantPlay = wantPlay;
        }

        _pendingHostFreestyle.RequestRev = Interlocked.Increment(ref _hostIncomingReqSeq);
        _pendingHostFreestyle.ModeEpoch = ModeEpoch;
        _pendingHostFreestyle.SessionId = SessionId;

        if (_hostFreestyleReady)
        {
            if (!_hostFreestyleNotifyQueued)
            {
                _hostFreestyleNotifyQueued = true;
                return true;
            }
            return false;
        }

        long now = DateTime.UtcNow.Ticks;
        long baseTicks = HostFreestylePaceBaseMs * TimeSpan.TicksPerMillisecond;
        if (_lastHostFreestyleExecTicks == 0 || (now - _lastHostFreestyleExecTicks) >= baseTicks)
        {
            _hostFreestyleReady = true;
            _hostFreestyleBurstCount = 0;
            _hostFreestylePendingSinceTicks = 0;
            _hostFreestyleNotifyQueued = true;
            return true;
        }

        _hostFreestyleBurstCount++;
        if (_hostFreestylePendingSinceTicks == 0) _hostFreestylePendingSinceTicks = now;
        int delayMs = ComputeAdaptiveDelayMs(_hostFreestyleBurstCount, HostFreestylePaceBaseMs, HostFreestylePaceMedMs, HostFreestylePaceHeavyMs);
        long elapsedPendingMs = Math.Max(0L, (now - _hostFreestylePendingSinceTicks) / TimeSpan.TicksPerMillisecond);
        int remainStarve = Math.Max(15, HostFreestyleMaxStarveMs - (int)elapsedPendingMs);
        int due = Math.Max(15, Math.Min(delayMs, remainStarve));
        if (_hostFreestyleFlushTimer == null)
        {
            _hostFreestyleFlushTimer = new System.Threading.Timer(FlushHostFreestyleSlot, null, due, Timeout.Infinite);
        }
        else
        {
            try { _hostFreestyleFlushTimer.Change(due, Timeout.Infinite); }
            catch { }
        }
        return false;
    }

    private static void NotifyHostFreestylePending()
    {
        Action cb = HostFreestyleRequestPending;
        if (cb != null)
        {
            try { cb(); } catch { }
        }
    }

    private static byte[] BuildQueueTrackInfoBytes(Track track, string suggestedBy)
    {
        string vid = track != null ? (track.VideoId ?? track.Src ?? "") : "";
        List<byte> ti = new List<byte>();
        ti.AddRange(ProtoWriteString(1, vid));
        ti.AddRange(ProtoWriteString(2, track != null ? (track.Title ?? "") : ""));
        ti.AddRange(ProtoWriteString(3, track != null ? (track.ArtistShown ?? "") : ""));
        ti.AddRange(ProtoWriteVarintField(5, (ulong)Math.Max(0L, (track != null ? track.Dur : 0) * 1000L)));
        if (!string.IsNullOrEmpty(suggestedBy))
            ti.AddRange(ProtoWriteString(7, suggestedBy));
        return ti.ToArray();
    }

    private static List<Track> ParseQueueTracks(Dictionary<int, List<byte[]>> fields, int fieldNum)
    {
        List<Track> list = new List<Track>();
        if (fields == null) return list;
        List<byte[]> items;
        if (!fields.TryGetValue(fieldNum, out items) || items == null) return list;
        for (int i = 0; i < items.Count; i++)
        {
            byte[] tb = items[i];
            if (tb == null || tb.Length == 0) continue;
            Dictionary<int, List<byte[]>> ti = ProtoParse(tb);
            TryApplyHostRoomConfig(ProtoGetString(ti, 7));
            string tid = ProtoGetString(ti, 1);
            if (string.IsNullOrEmpty(tid)) continue;
            string title = ProtoGetString(ti, 2);
            string artist = ProtoGetString(ti, 3);
            int durSec = (int)(ProtoGetVarint(ti, 5) / 1000UL);
            list.Add(Track.FromOnline(tid,
                string.IsNullOrEmpty(title) ? tid : title,
                string.IsNullOrEmpty(artist) ? "Listen Together" : artist,
                durSec));
        }
        return list;
    }

    private static void CancelQueueSync(bool resetSig)
    {
        lock (_queueSyncLock)
        {
            try { if (_queueSyncCts != null) _queueSyncCts.Cancel(); } catch { }
            try { if (_queueSyncCts != null) _queueSyncCts.Dispose(); } catch { }
            _queueSyncCts = null;
            if (resetSig) _lastSyncedQueueSig = "";
        }
    }

    private static void SendRoomConfigOnly()
    {
        if (!IsConnected || !IsHost) return;
        string cfg = EncodeRoomConfig();
        List<byte> pb = new List<byte>();
        pb.AddRange(ProtoWriteString(1, "sync_queue"));
        pb.AddRange(ProtoWriteString(7, cfg));
        EnqueueEnvelope("playback_action", pb.ToArray(), "room_cfg");
    }

    private static void BroadcastRoomConfig()
    {
        SendRoomConfigOnly();
    }

    private static bool TryConsumeCooldown(ref long lastTicks, int cooldownMs)
    {
        long now = DateTime.UtcNow.Ticks;
        long minTicks = cooldownMs * TimeSpan.TicksPerMillisecond;
        lock (_rateLimitLock)
        {
            if (lastTicks > 0 && (now - lastTicks) < minTicks)
                return false;
            lastTicks = now;
            return true;
        }
    }

    public static void BroadcastQueueSync(List<Track> tracks, bool isGuestJoin)
    {
        if (!IsConnected || !IsHost || GetConnectedUserCount() <= 1) return;
        List<Track> fallbackSource = tracks != null ? new List<Track>(tracks) : null;

        CancellationTokenSource cts = new CancellationTokenSource();
        CancellationToken token = cts.Token;
        lock (_queueSyncLock)
        {
            try { if (_queueSyncCts != null) _queueSyncCts.Cancel(); } catch { }
            try { if (_queueSyncCts != null) _queueSyncCts.Dispose(); } catch { }
            _queueSyncCts = cts;
        }

        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                int waitSteps = isGuestJoin ? 20 : 12; // 1000ms after guest join, 600ms debounce on edits
                for (int w = 0; w < waitSteps; w++)
                {
                    if (token.IsCancellationRequested || !IsConnected || !IsHost || GetConnectedUserCount() <= 1) return;
                    Thread.Sleep(50);
                }
                if (token.IsCancellationRequested || !IsConnected || !IsHost || GetConnectedUserCount() <= 1) return;

                // Snapshot live host state after settling so we never push stale pre-edit entries
                Track hostTrack = null;
                List<Track> source = null;
                try
                {
                    if (GetHostTrack != null) hostTrack = GetHostTrack();
                    if (GetHostQueue != null) source = GetHostQueue();
                }
                catch { }
                if (source == null) source = fallbackSource;

                List<Track> onlineAll = new List<Track>();
                if (source != null)
                {
                    for (int i = 0; i < source.Count; i++)
                    {
                        Track t = source[i];
                        if (t == null || !t.IsOnline || string.IsNullOrEmpty(t.VideoId)) continue;
                        onlineAll.Add(t);
                    }
                }
                if (onlineAll.Count == 0 && hostTrack != null && hostTrack.IsOnline && !string.IsNullOrEmpty(hostTrack.VideoId))
                    onlineAll.Add(hostTrack);

                const int MaxSyncedEntries = 150;
                List<Track> window = new List<Track>();
                for (int i = 0; i < onlineAll.Count && window.Count < MaxSyncedEntries; i++)
                    window.Add(onlineAll[i]);

                StringBuilder sigSb = new StringBuilder();
                for (int i = 0; i < window.Count; i++)
                {
                    if (i > 0) sigSb.Append('|');
                    sigSb.Append(window[i].VideoId);
                }
                string sig = sigSb.ToString();

                lock (_queueSyncLock)
                {
                    if (token.IsCancellationRequested) return;
                    if (!isGuestJoin && string.Equals(sig, _lastSyncedQueueSig, StringComparison.Ordinal))
                        return;
                    _lastSyncedQueueSig = sig;
                }

                string cfg = EncodeRoomConfig();
                if (window.Count == 0)
                {
                    List<byte> pbEmpty = new List<byte>();
                    pbEmpty.AddRange(ProtoWriteString(1, "queue_clear"));
                    pbEmpty.AddRange(ProtoWriteString(7, cfg));
                    EnqueueEnvelope("playback_action", pbEmpty.ToArray(), "host_queue");
                    return;
                }

                List<byte> pb = new List<byte>();
                pb.AddRange(ProtoWriteString(1, "sync_queue"));
                for (int i = 0; i < window.Count; i++)
                    pb.AddRange(ProtoWriteBytes(6, BuildQueueTrackInfoBytes(window[i], i == 0 ? cfg : null)));
                pb.AddRange(ProtoWriteString(7, cfg));
                EnqueueEnvelope("playback_action", pb.ToArray(), "host_queue");
            }
            catch { }
        });
    }

}
