using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

static partial class ListenTogetherService
{
    private static void DisconnectInternal(string status)
    {
        Interlocked.Increment(ref _sessionId);
        Interlocked.Increment(ref _modeEpoch);
        CancelQueueSync(true);
        ListenTogetherSounds.StopWaitingForApprovalSound();
        ListenTogetherSounds.StopJoinRequestAlertLoop();
        try { if (_pingTimer != null) _pingTimer.Dispose(); } catch { }
        _pingTimer = null;
        lock (_guestSlotLock)
        {
            try { if (_guestFlushTimer != null) _guestFlushTimer.Dispose(); } catch { }
            _guestFlushTimer = null;
            _guestPendingTrack = null;
            _guestPendingSkipDelta = 0;
            _guestPendingPlayPause = null;
            _guestHasPendingSeek = false;
            _guestPendingSeekSec = 0.0;
            _guestPendingModeEpoch = 0;
            _guestPendingSessionId = 0;
            _guestTrackBurstCount = 0;
            _guestBurstPendingSinceTicks = 0;
            _lastGuestSentTrackId = "";
        }
        ClearPendingHostFreestyle();
        ClearPendingHostBroadcast();
        lock (_sendQueueLock)
        {
            _outboundQueue.Clear();
        }
        try { if (_cts != null) _cts.Cancel(); } catch { }
        try { if (_ws != null) _ws.Dispose(); } catch { }
        _ws = null;
        IsConnected = false;
        IsConnecting = false;
        WaitingForApproval = false;
        IsHost = false;
        HasHostRoomConfig = false;
        HasUnreadVotes = false;
        RoomCode = "";
        UserId = "";
        Interlocked.Exchange(ref _hostPlaybackRev, 0);
        Interlocked.Exchange(ref _guestLastAppliedPlaybackRev, 0);
        Interlocked.Exchange(ref _guestReqSeq, 0);
        Interlocked.Exchange(ref _hostIncomingReqSeq, 0);
        lock (_usersLock)
        {
            Users.Clear();
            PendingJoinRequests.Clear();
            Suggestions.Clear();
            _localVotedTrackIds.Clear();
        }
        lock (_hostFreestyleLock)
        {
            _lastHostFreestyleExecTicks = 0;
        }
        lock (_hostBroadcastLock)
        {
            _lastHostBroadcastSendTicks = 0;
        }
        lock (_rateLimitLock)
        {
            _lastGuestTrackSendTicks = 0;
            _lastGuestPlayPauseSendTicks = 0;
            _lastGuestSeekSendTicks = 0;
            _lastGuestQueueCmdSendTicks = 0;
            _lastGuestVoteSendTicks = 0;
            _lastHostGuestQueueCmdExecTicks = 0;
            _lastHostResyncReplyTicks = 0;
            _lastGuestResyncReqTicks = 0;
            _lastBufferReadyTrackId = "";
            _lastBufferReadyTicks = 0;
        }
        StatusText = status;
        NotifyState();
    }

    private static void ConnectAndSend(bool create, string roomToJoin)
    {
        DisconnectInternal(create ? "Creating room..." : ("Joining room " + roomToJoin + "..."));
        IsConnecting = true;
        WaitingForApproval = !create;
        StatusText = create ? "Creating room..." : ("Joining room " + roomToJoin + "...");
        Log("Connecting to " + ServerUrl + "...");
        NotifyState();

        ThreadPool.QueueUserWorkItem(delegate
        {
            ClientWebSocket localWs = null;
            CancellationTokenSource localCts = null;
            try
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
                localCts = new CancellationTokenSource();
                localWs = new ClientWebSocket();
                localWs.Options.KeepAliveInterval = TimeSpan.FromSeconds(25);
                _cts = localCts;
                _ws = localWs;

                Task connTask = localWs.ConnectAsync(new Uri(ServerUrl), localCts.Token);
                if (!connTask.Wait(8000))
                    throw new TimeoutException("Connection timed out.");

                StatusText = create ? "Creating room..." : ("Waiting for approval in " + roomToJoin + "...");
                Log("Connected to server.");
                NotifyState();

                if (create)
                {
                    // CreateRoomPayload: 1: string username
                    byte[] payload = ProtoWriteString(1, Username);
                    SendEnvelope("create_room", payload);
                }
                else
                {
                    // JoinRoomPayload: 1: string room_code, 2: string username
                    List<byte> p = new List<byte>();
                    p.AddRange(ProtoWriteString(1, roomToJoin));
                    p.AddRange(ProtoWriteString(2, Username));
                    SendEnvelope("join_room", p.ToArray());
                    ListenTogetherSounds.StartWaitingForApprovalSound();
                }

                StartPingLoop();
                ReceiveLoop(localWs, localCts.Token);
                if (!localCts.IsCancellationRequested && (_ws == localWs) && (IsConnected || IsConnecting || WaitingForApproval))
                {
                    bool wasConn = IsConnected;
                    DisconnectInternal("Disconnected from server");
                    if (wasConn) ListenTogetherSounds.PlayUserDisconnected();
                }
            }
            catch (Exception ex)
            {
                if (_ws == localWs || _ws == null)
                {
                    ListenTogetherSounds.StopWaitingForApprovalSound();
                    IsConnected = false;
                    IsConnecting = false;
                    WaitingForApproval = false;
                    IsHost = false;
                    RoomCode = "";
                    StatusText = "Connection failed: " + ex.Message;
                    Log("Error: " + ex.Message);
                    NotifyState();
                }
            }
        });
    }

    private static void StartPingLoop()
    {
        try { if (_pingTimer != null) _pingTimer.Dispose(); } catch { }
        _pingTimer = new System.Threading.Timer(delegate
        {
            try
            {
                ClientWebSocket ws = _ws;
                if ((IsConnected || IsConnecting || WaitingForApproval) && ws != null && ws.State == WebSocketState.Open)
                {
                    long nowMs = (long)(DateTime.UtcNow - UnixEpoch).TotalMilliseconds;
                    long seq = Interlocked.Increment(ref _pingSeq);
                    List<byte> pp = new List<byte>();
                    pp.AddRange(ProtoWriteVarintField(1, (ulong)Math.Max(0L, nowMs)));
                    pp.AddRange(ProtoWriteVarintField(2, (ulong)seq));
                    EnqueueEnvelope("ping", pp.ToArray(), "ping");
                }
            }
            catch { }
        }, null, 25000, 25000);
    }

    private static byte[] BuildPlaybackActionPayload(string action, Track track, double posSec, long playbackRev, bool isPlaying)
    {
        // PlaybackActionPayload (matches PortableMessageCodec.kt):
        // 1: string action, 2: string track_id, 3: int64 position (ms), 4: TrackInfo, 7: queue_title (room cfg)
        List<byte> pb = new List<byte>();
        pb.AddRange(ProtoWriteString(1, action));
        string vid = track != null ? (track.VideoId ?? "") : "";
        if (!string.IsNullOrEmpty(vid))
            pb.AddRange(ProtoWriteString(2, vid));
        pb.AddRange(ProtoWriteVarintField(3, (ulong)Math.Max(0, (long)(posSec * 1000))));
        string cfg = EncodeRoomConfig(playbackRev, isPlaying);
        if (track != null && !string.IsNullOrEmpty(vid))
        {
            List<byte> ti = new List<byte>();
            ti.AddRange(ProtoWriteString(1, vid));
            ti.AddRange(ProtoWriteString(2, track.Title ?? ""));
            ti.AddRange(ProtoWriteString(3, track.ArtistShown ?? ""));
            ti.AddRange(ProtoWriteString(4, track.Album ?? ""));
            ti.AddRange(ProtoWriteVarintField(5, (ulong)Math.Max(0L, track.Dur * 1000L)));
            ti.AddRange(ProtoWriteString(7, cfg));
            pb.AddRange(ProtoWriteBytes(4, ti.ToArray()));
        }
        pb.AddRange(ProtoWriteString(7, cfg));
        return pb.ToArray();
    }

    private static void BroadcastCurrentHostState(bool sendTrackChange)
    {
        if (!IsConnected || !IsHost || GetHostTrack == null) return;
        Track t = null;
        double pos = 0.0;
        bool playing = false;
        try
        {
            t = GetHostTrack();
            pos = GetHostPosition != null ? GetHostPosition() : 0.0;
            playing = GetHostIsPlaying != null && GetHostIsPlaying();
        }
        catch { return; }
        if (t == null || string.IsNullOrEmpty(t.VideoId)) return;
        if (sendTrackChange)
        {
            long revTrack = Interlocked.Increment(ref _hostPlaybackRev);
            byte[] pbTrack = BuildPlaybackActionPayload("change_track", t, pos, revTrack, playing);
            EnqueueEnvelope("playback_action", pbTrack, "host_track");
        }
        long revPlay = Interlocked.Increment(ref _hostPlaybackRev);
        byte[] pbPlay = BuildPlaybackActionPayload(playing ? "play" : "pause", t, pos, revPlay, playing);
        EnqueueEnvelope("playback_action", pbPlay, "host_playpause");
    }

    private static string GetBroadcastCoalesceKey(string action)
    {
        if (string.Equals(action, "change_track", StringComparison.OrdinalIgnoreCase)) return "host_track";
        if (string.Equals(action, "play", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(action, "pause", StringComparison.OrdinalIgnoreCase)) return "host_playpause";
        if (string.Equals(action, "seek", StringComparison.OrdinalIgnoreCase)) return "host_seek";
        return null;
    }

    private static void FlushHostBroadcastSlot(object state)
    {
        string action = null;
        Track track = null;
        double posSec = 0.0;
        bool isPlaying = false;
        long rev = 0;
        int sid = 0;
        long now = DateTime.UtcNow.Ticks;

        lock (_hostBroadcastLock)
        {
            action = _hostPendingBroadcastAction;
            track = _hostPendingBroadcastTrack;
            posSec = _hostPendingBroadcastPos;
            isPlaying = _hostPendingBroadcastPlaying;
            rev = _hostPendingBroadcastRev;
            sid = _hostPendingBroadcastSessionId;

            _hostPendingBroadcastAction = null;
            _hostPendingBroadcastTrack = null;
            _hostBroadcastBurstCount = 0;
            _hostBroadcastPendingSinceTicks = 0;
            if (!string.IsNullOrEmpty(action))
                _lastHostBroadcastSendTicks = now;
        }

        if (string.IsNullOrEmpty(action) || !IsConnected || !IsHost || sid != SessionId)
            return;
        if (string.Equals(action, "change_track", StringComparison.OrdinalIgnoreCase) &&
            (track == null || string.IsNullOrEmpty(track.VideoId)))
            return;

        byte[] pb = BuildPlaybackActionPayload(action, track, posSec, rev, isPlaying);
        EnqueueEnvelope("playback_action", pb, GetBroadcastCoalesceKey(action));
    }

    public static void BroadcastPlayback(string action, Track track, double posSec, bool isPlaying)
    {
        if (!IsConnected || !IsHost) return;
        if (string.Equals(action, "change_track", StringComparison.OrdinalIgnoreCase) &&
            (track == null || string.IsNullOrEmpty(track.VideoId)))
            return;

        long rev = Interlocked.Increment(ref _hostPlaybackRev);
        long now = DateTime.UtcNow.Ticks;
        long baseTicks = HostBroadcastPaceBaseMs * TimeSpan.TicksPerMillisecond;
        bool sendNow = false;

        lock (_hostBroadcastLock)
        {
            bool isIdle = string.IsNullOrEmpty(_hostPendingBroadcastAction) &&
                          (_lastHostBroadcastSendTicks == 0 || (now - _lastHostBroadcastSendTicks) >= baseTicks);
            if (isIdle)
            {
                _lastHostBroadcastSendTicks = now;
                _hostBroadcastBurstCount = 0;
                _hostBroadcastPendingSinceTicks = 0;
                sendNow = true;
            }
            else
            {
                bool pendingIsTrack = string.Equals(_hostPendingBroadcastAction, "change_track", StringComparison.OrdinalIgnoreCase);
                bool incomingIsTrack = string.Equals(action, "change_track", StringComparison.OrdinalIgnoreCase);
                if (!pendingIsTrack || incomingIsTrack)
                {
                    _hostPendingBroadcastAction = action;
                    _hostPendingBroadcastTrack = track;
                }
                else if (track != null && !string.IsNullOrEmpty(track.VideoId) && _hostPendingBroadcastTrack == null)
                {
                    _hostPendingBroadcastTrack = track;
                }
                _hostPendingBroadcastPos = posSec;
                _hostPendingBroadcastPlaying = isPlaying;
                _hostPendingBroadcastRev = rev;
                _hostPendingBroadcastSessionId = SessionId;

                _hostBroadcastBurstCount++;
                if (_hostBroadcastPendingSinceTicks == 0) _hostBroadcastPendingSinceTicks = now;
                int delayMs = ComputeAdaptiveDelayMs(_hostBroadcastBurstCount, HostBroadcastPaceBaseMs, HostBroadcastPaceMedMs, HostBroadcastPaceHeavyMs);
                long elapsedPendingMs = Math.Max(0L, (now - _hostBroadcastPendingSinceTicks) / TimeSpan.TicksPerMillisecond);
                int remainStarve = Math.Max(15, HostBroadcastMaxStarveMs - (int)elapsedPendingMs);
                int due = Math.Max(15, Math.Min(delayMs, remainStarve));
                if (_hostBroadcastFlushTimer == null)
                {
                    _hostBroadcastFlushTimer = new System.Threading.Timer(FlushHostBroadcastSlot, null, due, Timeout.Infinite);
                }
                else
                {
                    try { _hostBroadcastFlushTimer.Change(due, Timeout.Infinite); }
                    catch { }
                }
            }
        }

        if (sendNow)
        {
            byte[] pb = BuildPlaybackActionPayload(action, track, posSec, rev, isPlaying);
            EnqueueEnvelope("playback_action", pb, GetBroadcastCoalesceKey(action));
        }
    }

    private static byte[] BuildGuestCmdPayload(string cmd, string arg, string title, string artist)
    {
        string cmdId = GuestCmdPrefix + cmd + ":" + (arg ?? "");
        List<byte> ti = new List<byte>();
        ti.AddRange(ProtoWriteString(1, cmdId));
        ti.AddRange(ProtoWriteString(2, string.IsNullOrEmpty(title) ? "__ml_cmd" : title));
        ti.AddRange(ProtoWriteString(3, string.IsNullOrEmpty(artist) ? cmd : artist));
        ti.AddRange(ProtoWriteVarintField(5, 1000UL));
        return ProtoWriteBytes(1, ti.ToArray());
    }

    private static byte[] BuildSuggestTrackPayload(Track track)
    {
        string tid = track.VideoId ?? track.Src ?? "";
        List<byte> ti = new List<byte>();
        ti.AddRange(ProtoWriteString(1, tid));
        ti.AddRange(ProtoWriteString(2, track.Title ?? ""));
        ti.AddRange(ProtoWriteString(3, track.ArtistShown ?? ""));
        ti.AddRange(ProtoWriteString(4, track.Album ?? ""));
        ti.AddRange(ProtoWriteVarintField(5, (ulong)Math.Max(0L, track.Dur * 1000L)));
        return ProtoWriteBytes(1, ti.ToArray());
    }

    private static void RescheduleGuestFlushLocked(int delayMs, long pendingSinceTicks, int maxStarveMs)
    {
        int due = Math.Max(15, delayMs);
        if (pendingSinceTicks > 0 && maxStarveMs > 0)
        {
            long elapsedMs = Math.Max(0L, (DateTime.UtcNow.Ticks - pendingSinceTicks) / TimeSpan.TicksPerMillisecond);
            int remain = Math.Max(15, maxStarveMs - (int)elapsedMs);
            if (due > remain) due = remain;
        }
        if (_guestFlushTimer == null)
        {
            _guestFlushTimer = new System.Threading.Timer(FlushGuestPendingSlot, null, due, Timeout.Infinite);
        }
        else
        {
            try { _guestFlushTimer.Change(due, Timeout.Infinite); }
            catch { }
        }
    }

    private static void FlushGuestPendingSlot(object state)
    {
        Track trackToSend = null;
        int skipToSend = 0;
        string ppToSend = null;
        bool seekToSend = false;
        double seekSecToSend = 0.0;
        long epoch = 0;
        int sid = 0;
        long now = DateTime.UtcNow.Ticks;
        bool skipDupTrack = false;

        lock (_guestSlotLock)
        {
            epoch = _guestPendingModeEpoch;
            sid = _guestPendingSessionId;
            _guestTrackBurstCount = 0;
            _guestBurstPendingSinceTicks = 0;
            if (_guestPendingTrack != null)
            {
                trackToSend = _guestPendingTrack;
                _guestPendingTrack = null;
                _guestPendingSkipDelta = 0;
                string vid = trackToSend.VideoId ?? trackToSend.Src ?? "";
                if (!string.IsNullOrEmpty(vid) &&
                    string.Equals(vid, _lastGuestSentTrackId, StringComparison.OrdinalIgnoreCase) &&
                    _lastGuestTrackSendTicks > 0 &&
                    (now - _lastGuestTrackSendTicks) < GuestSameTrackDedupMs * TimeSpan.TicksPerMillisecond)
                {
                    skipDupTrack = true;
                }
                else
                {
                    _lastGuestSentTrackId = vid;
                    _lastGuestTrackSendTicks = now;
                }
            }
            else if (_guestPendingSkipDelta != 0)
            {
                skipToSend = _guestPendingSkipDelta;
                _guestPendingSkipDelta = 0;
                _lastGuestSentTrackId = "";
                _lastGuestTrackSendTicks = now;
            }
            if (!string.IsNullOrEmpty(_guestPendingPlayPause))
            {
                ppToSend = _guestPendingPlayPause;
                _guestPendingPlayPause = null;
                _lastGuestPlayPauseSendTicks = now;
            }
            if (_guestHasPendingSeek)
            {
                seekToSend = true;
                seekSecToSend = _guestPendingSeekSec;
                _guestHasPendingSeek = false;
                _lastGuestSeekSendTicks = now;
            }
        }

        if (!IsConnected || IsHost || EffectiveSongVotingEnabled || sid != SessionId || epoch != ModeEpoch)
            return;

        if (trackToSend != null && !skipDupTrack)
        {
            Interlocked.Increment(ref _guestReqSeq);
            EnqueueEnvelope("suggest_track", BuildSuggestTrackPayload(trackToSend), "guest_track");
            Log("Suggested track: " + trackToSend.Title);
        }
        else if (skipToSend != 0)
        {
            Interlocked.Increment(ref _guestReqSeq);
            string skipCmd = skipToSend > 0 ? "next" : "prev";
            string steps = Math.Min(25, Math.Abs(skipToSend)).ToString();
            EnqueueEnvelope("suggest_track", BuildGuestCmdPayload(skipCmd, steps, "__ml_cmd", skipCmd), "guest_track");
        }
        if (!string.IsNullOrEmpty(ppToSend) && trackToSend == null && skipToSend == 0)
            EnqueueEnvelope("suggest_track", BuildGuestCmdPayload(ppToSend, "0", "__ml_cmd", ppToSend), "guest_playpause");
        if (seekToSend && trackToSend == null && skipToSend == 0)
        {
            long posMs = Math.Max(0L, (long)Math.Round(seekSecToSend * 1000.0));
            EnqueueEnvelope("suggest_track", BuildGuestCmdPayload("seek", posMs.ToString(), "__ml_cmd", "seek"), "guest_seek");
        }
    }

    private static void EnqueueEnvelope(string msgType, byte[] payload, string coalesceKey)
    {
        int sid = SessionId;
        lock (_sendQueueLock)
        {
            if (!string.IsNullOrEmpty(coalesceKey))
            {
                for (int i = _outboundQueue.Count - 1; i >= 0; i--)
                {
                    OutboundEnvelope existing = _outboundQueue[i];
                    if (existing == null) { _outboundQueue.RemoveAt(i); continue; }
                    if (existing.SessionId != sid) { _outboundQueue.RemoveAt(i); continue; }
                    bool match = string.Equals(existing.CoalesceKey, coalesceKey, StringComparison.Ordinal);
                    if (!match && string.Equals(coalesceKey, "host_track", StringComparison.Ordinal))
                        match = string.Equals(existing.CoalesceKey, "host_playpause", StringComparison.Ordinal) ||
                                string.Equals(existing.CoalesceKey, "host_seek", StringComparison.Ordinal);
                    else if (!match && string.Equals(coalesceKey, "guest_track", StringComparison.Ordinal))
                        match = string.Equals(existing.CoalesceKey, "guest_playpause", StringComparison.Ordinal) ||
                                string.Equals(existing.CoalesceKey, "guest_seek", StringComparison.Ordinal);
                    if (match) _outboundQueue.RemoveAt(i);
                }
            }
            if (_outboundQueue.Count >= 256)
            {
                for (int i = 0; i < _outboundQueue.Count && _outboundQueue.Count >= 256; i++)
                {
                    if (!string.IsNullOrEmpty(_outboundQueue[i].CoalesceKey))
                    {
                        _outboundQueue.RemoveAt(i);
                        i--;
                    }
                }
                if (_outboundQueue.Count >= 256)
                    _outboundQueue.RemoveAt(0);
            }
            _outboundQueue.Add(new OutboundEnvelope
            {
                MsgType = msgType,
                Payload = payload,
                CoalesceKey = coalesceKey,
                SessionId = sid
            });
            if (!_sendDrainRunning)
            {
                _sendDrainRunning = true;
                ThreadPool.QueueUserWorkItem(DrainOutboundQueue);
            }
        }
    }

    private static void DrainOutboundQueue(object state)
    {
        while (true)
        {
            OutboundEnvelope item = null;
            int remaining = 0;
            lock (_sendQueueLock)
            {
                if (_outboundQueue.Count == 0)
                {
                    _sendDrainRunning = false;
                    return;
                }
                item = _outboundQueue[0];
                _outboundQueue.RemoveAt(0);
                remaining = _outboundQueue.Count;
            }
            if (item == null || item.SessionId != SessionId) continue;
            SendEnvelope(item.MsgType, item.Payload);
            if (remaining > 2) Thread.Sleep(OutboundBacklogPaceMs);
        }
    }

    private static void SendEnvelope(string msgType, byte[] payload)
    {
        bool timedOut = false;
        string errMsg = null;
        try
        {
            lock (_sendLock)
            {
                ClientWebSocket ws = _ws;
                if (ws == null || ws.State != WebSocketState.Open) return;
                List<byte> env = new List<byte>();
                env.AddRange(ProtoWriteString(1, msgType));
                if (payload != null && payload.Length > 0)
                    env.AddRange(ProtoWriteBytes(2, payload));
                byte[] data = env.ToArray();

                CancellationTokenSource rootCts = _cts;
                CancellationTokenSource sendCts = (rootCts != null && !rootCts.IsCancellationRequested)
                    ? CancellationTokenSource.CreateLinkedTokenSource(rootCts.Token)
                    : new CancellationTokenSource();
                try
                {
                    sendCts.CancelAfter(5000);
                    Task sendTask = ws.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, sendCts.Token);
                    sendTask.Wait();
                }
                catch (OperationCanceledException)
                {
                    if (rootCts == null || !rootCts.IsCancellationRequested)
                        timedOut = true;
                }
                catch (AggregateException ag)
                {
                    Exception inner = ag.InnerException ?? ag;
                    if (inner is OperationCanceledException)
                    {
                        if (rootCts == null || !rootCts.IsCancellationRequested)
                            timedOut = true;
                    }
                    else if (rootCts == null || !rootCts.IsCancellationRequested)
                    {
                        errMsg = inner.Message;
                    }
                }
                finally
                {
                    try { sendCts.Dispose(); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            errMsg = ex.Message;
        }
        if (timedOut) Log("WebSocket send timed out (" + msgType + ")");
        else if (!string.IsNullOrEmpty(errMsg)) Log("WebSocket send failed (" + msgType + "): " + errMsg);
    }
}
