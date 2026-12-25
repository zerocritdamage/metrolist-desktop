using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

static partial class ListenTogetherService
{
    private static void ReceiveLoop(ClientWebSocket ws, CancellationToken token)
    {
        byte[] buf = new byte[65536];
        while (!token.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    WebSocketReceiveResult res;
                    do
                    {
                        Task<WebSocketReceiveResult> t = ws.ReceiveAsync(new ArraySegment<byte>(buf), token);
                        t.Wait(token);
                        res = t.Result;
                        if (res.MessageType == WebSocketMessageType.Close)
                        {
                            string closeInfo = ws.CloseStatus.HasValue ? ws.CloseStatus.Value.ToString() : "Normal";
                            if (!string.IsNullOrEmpty(ws.CloseStatusDescription))
                                closeInfo += ": " + ws.CloseStatusDescription;
                            Log("Server closed connection (" + closeInfo + ")");
                            DisconnectInternal("Server closed connection");
                            return;
                        }
                        ms.Write(buf, 0, res.Count);
                    } while (!res.EndOfMessage);

                    byte[] msgBytes = ms.ToArray();
                    if (msgBytes.Length > 0)
                        HandleRawMessage(msgBytes);
                }
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested)
                {
                    Exception root = ex;
                    while (root.InnerException != null) root = root.InnerException;
                    string closeInfo = ws.CloseStatus.HasValue ? (" Close=" + ws.CloseStatus.Value + " " + (ws.CloseStatusDescription ?? "")) : "";
                    Log("Connection lost (" + ws.State + closeInfo + "): " + root.Message);
                }
                break;
            }
        }
    }

    private static void HandleRawMessage(byte[] data)
    {
        try
        {
            Dictionary<int, List<byte[]>> env = ProtoParse(data);
            string type = ProtoGetString(env, 1);
            byte[] payload = ProtoGetBytes(env, 2);
            bool compressed = ProtoGetVarint(env, 3) != 0;

            if (compressed && payload != null && payload.Length > 0)
            {
                using (MemoryStream inMs = new MemoryStream(payload))
                using (GZipStream gz = new GZipStream(inMs, CompressionMode.Decompress))
                using (MemoryStream outMs = new MemoryStream())
                {
                    byte[] b = new byte[4096];
                    int r;
                    while ((r = gz.Read(b, 0, b.Length)) > 0) outMs.Write(b, 0, r);
                    payload = outMs.ToArray();
                }
            }

            Dictionary<int, List<byte[]>> p = payload != null ? ProtoParse(payload) : new Dictionary<int, List<byte[]>>();

            if (type == "room_created")
            {
                RoomCode = ProtoGetString(p, 1);
                UserId = ProtoGetString(p, 2);
                IsHost = true;
                lock (_usersLock)
                {
                    Users.Clear();
                    Users.Add(new ListenTogetherUser { UserId = UserId, Username = Username, IsHost = true, IsConnected = true });
                }
                IsConnecting = false;
                WaitingForApproval = false;
                IsConnected = true;
                StatusText = "Hosting room " + RoomCode;
                Log("Room created! Code: " + RoomCode);
                BroadcastRoomConfig();
                BroadcastCurrentHostState(true);
            }
            else if (type == "join_approved")
            {
                RoomCode = ProtoGetString(p, 1);
                UserId = ProtoGetString(p, 2);
                IsHost = false;
                // JoinApprovedPayload: 1=room_code, 2=user_id, 3=session_token, 4=RoomState
                byte[] stateBytes = ProtoGetBytes(p, 4);
                if (stateBytes != null) ParseRoomState(stateBytes);
                lock (_usersLock)
                {
                    if (Users.Count == 0 && !string.IsNullOrEmpty(UserId))
                        Users.Add(new ListenTogetherUser { UserId = UserId, Username = Username, IsHost = false, IsConnected = true });
                }
                IsConnecting = false;
                WaitingForApproval = false;
                IsConnected = true;
                StatusText = "Connected to room " + RoomCode;
                Log("Joined room " + RoomCode + "!");
                ListenTogetherSounds.StopWaitingForApprovalSound();
                ListenTogetherSounds.PlayUserJoined();
            }
            else if (type == "reconnected")
            {
                RoomCode = ProtoGetString(p, 1);
                UserId = ProtoGetString(p, 2);
                IsHost = ProtoGetVarint(p, 4) != 0;
                byte[] stateBytes = ProtoGetBytes(p, 3);
                if (stateBytes != null) ParseRoomState(stateBytes);
                IsConnecting = false;
                WaitingForApproval = false;
                IsConnected = true;
                ListenTogetherSounds.StopWaitingForApprovalSound();
                StatusText = (IsHost ? "Hosting room " : "Connected to room ") + RoomCode;
                Log("Reconnected to room " + RoomCode);
                if (!IsHost) RequestHostStateResync();
            }
            else if (type == "join_rejected")
            {
                string reason = ProtoGetString(p, 1);
                IsConnected = false;
                IsConnecting = false;
                WaitingForApproval = false;
                ListenTogetherSounds.StopWaitingForApprovalSound();
                RoomCode = "";
                StatusText = "Join rejected: " + reason;
                Log("Join rejected: " + reason);
                ListenTogetherSounds.PlayUserDisconnected();
                if (KickedOrRejected != null)
                {
                    try { KickedOrRejected("Join declined" + (string.IsNullOrEmpty(reason) ? "" : (": " + reason))); }
                    catch { }
                }
            }
            else if (type == "join_request")
            {
                string uid = ProtoGetString(p, 1);
                string uname = ProtoGetString(p, 2);
                if (IsUserBlocked(uname))
                {
                    Log("Auto-declined blocked user: " + uname);
                    RejectUser(uid, "Blocked by host");
                }
                else if (GetConnectedUserCount() >= MaxRoomSize)
                {
                    Log("Room full (" + MaxRoomSize + ") \u2014 declined " + uname);
                    RejectUser(uid, "Room is full");
                }
                else if (AutoApproveJoinRequests)
                {
                    Log("Auto-approved " + uname);
                    ApproveUser(uid, true);
                }
                else
                {
                    lock (_usersLock)
                    {
                        bool exists = false;
                        for (int i = 0; i < PendingJoinRequests.Count; i++)
                        {
                            if (PendingJoinRequests[i] != null && PendingJoinRequests[i].UserId == uid)
                            {
                                PendingJoinRequests[i].Username = uname;
                                exists = true;
                                break;
                            }
                        }
                        if (!exists)
                            PendingJoinRequests.Add(new ListenTogetherJoinRequest { UserId = uid, Username = uname });
                    }
                    Log("Join request from " + uname);
                    ListenTogetherSounds.StartJoinRequestAlertLoop();
                    if (JoinRequestReceived != null)
                    {
                        try { JoinRequestReceived(uid, uname); }
                        catch { }
                    }
                }
            }
            else if (type == "user_joined")
            {
                string uid = ProtoGetString(p, 1);
                string uname = ProtoGetString(p, 2);
                lock (_usersLock)
                {
                    ListenTogetherUser existing = Users.Find(delegate(ListenTogetherUser u) { return u.UserId == uid; });
                    if (existing != null)
                    {
                        if (!string.IsNullOrEmpty(uname)) existing.Username = uname;
                        existing.IsConnected = true;
                    }
                    else
                    {
                        Users.Add(new ListenTogetherUser { UserId = uid, Username = uname, IsHost = false, IsConnected = true });
                    }
                }
                Log(uname + " joined the room.");
                if (uid != UserId) ListenTogetherSounds.PlayUserJoined();
                if (IsHost)
                {
                    SendRoomConfigOnly();
                    BroadcastCurrentHostState(false);
                    BroadcastQueueSync(null, true);
                }
            }
            else if (type == "user_left")
            {
                string uid = ProtoGetString(p, 1);
                string uname = ProtoGetString(p, 2);
                lock (_usersLock)
                {
                    Users.RemoveAll(delegate(ListenTogetherUser u) { return u.UserId == uid; });
                }
                if (IsHost && GetConnectedUserCount() <= 1) CancelQueueSync(true);
                Log((string.IsNullOrEmpty(uname) ? uid : uname) + " left the room.");
                if (uid != UserId) ListenTogetherSounds.PlayUserDisconnected();
            }
            else if (type == "user_disconnected")
            {
                string uid = ProtoGetString(p, 1);
                string uname = ProtoGetString(p, 2);
                lock (_usersLock)
                {
                    ListenTogetherUser existing = Users.Find(delegate(ListenTogetherUser u) { return u.UserId == uid; });
                    if (existing != null) existing.IsConnected = false;
                }
                if (IsHost && GetConnectedUserCount() <= 1) CancelQueueSync(true);
                Log((string.IsNullOrEmpty(uname) ? uid : uname) + " disconnected.");
                if (uid != UserId) ListenTogetherSounds.PlayUserDisconnected();
            }
            else if (type == "user_reconnected")
            {
                string uid = ProtoGetString(p, 1);
                string uname = ProtoGetString(p, 2);
                lock (_usersLock)
                {
                    ListenTogetherUser existing = Users.Find(delegate(ListenTogetherUser u) { return u.UserId == uid; });
                    if (existing != null)
                    {
                        if (!string.IsNullOrEmpty(uname)) existing.Username = uname;
                        existing.IsConnected = true;
                    }
                    else if (!string.IsNullOrEmpty(uid))
                    {
                        Users.Add(new ListenTogetherUser { UserId = uid, Username = uname, IsHost = false, IsConnected = true });
                    }
                }
                Log((string.IsNullOrEmpty(uname) ? uid : uname) + " reconnected.");
            }
            else if (type == "host_changed")
            {
                string newHostId = ProtoGetString(p, 1);
                string newHostName = ProtoGetString(p, 2);
                lock (_usersLock)
                {
                    for (int i = 0; i < Users.Count; i++)
                        Users[i].IsHost = (Users[i].UserId == newHostId);
                }
                IsHost = (!string.IsNullOrEmpty(UserId) && UserId == newHostId);
                Interlocked.Exchange(ref _hostPlaybackRev, 0);
                Interlocked.Exchange(ref _guestLastAppliedPlaybackRev, 0);
                ClearPendingHostFreestyle();
                ClearPendingHostBroadcast();
                ClearPendingGuestFreestyle();
                Log("Host changed to " + (string.IsNullOrEmpty(newHostName) ? newHostId : newHostName));
                if (IsConnected)
                {
                    if (IsHost)
                    {
                        SendRoomConfigOnly();
                        BroadcastCurrentHostState(true);
                    }
                    else
                    {
                        RequestHostStateResync();
                    }
                }
            }
            else if (type == "kicked")
            {
                string reason = ProtoGetString(p, 1);
                string msg = string.Equals(reason, "Host ended the session", StringComparison.OrdinalIgnoreCase)
                    ? "Host ended the session"
                    : ("Removed from room" + (string.IsNullOrEmpty(reason) ? "" : (": " + reason)));
                DisconnectInternal(msg);
                ListenTogetherSounds.PlayUserDisconnected();
                if (KickedOrRejected != null)
                {
                    try { KickedOrRejected(msg); }
                    catch { }
                }
                return;
            }
            else if (type == "sync_playback" || type == "playback_action")
            {
                string act = ProtoGetString(p, 1);
                string tid = ProtoGetString(p, 2);
                long posMs = (long)ProtoGetVarint(p, 3);
                string title = tid, artist = "Listen Together";
                int durSec = 0;
                long revP = 0, revT = 0;
                bool hasPlayP = false, playP = false, hasPlayT = false, playT = false;
                TryApplyHostRoomConfig(ProtoGetString(p, 7), out revP, out hasPlayP, out playP);
                byte[] tiBytes = ProtoGetBytes(p, 4);
                if (tiBytes != null)
                {
                    Dictionary<int, List<byte[]>> ti = ProtoParse(tiBytes);
                    string tId2 = ProtoGetString(ti, 1);
                    if (!string.IsNullOrEmpty(tId2)) tid = tId2;
                    string t2 = ProtoGetString(ti, 2);
                    if (!string.IsNullOrEmpty(t2)) title = t2;
                    string a2 = ProtoGetString(ti, 3);
                    if (!string.IsNullOrEmpty(a2)) artist = a2;
                    durSec = (int)(ProtoGetVarint(ti, 5) / 1000UL);
                    TryApplyHostRoomConfig(ProtoGetString(ti, 7), out revT, out hasPlayT, out playT);
                }
                long rev = Math.Max(revP, revT);
                bool playing = hasPlayT ? playT : (hasPlayP ? playP : !string.Equals(act, "pause", StringComparison.OrdinalIgnoreCase));
                List<Track> syncedQ = ParseQueueTracks(p, 6);
                if (string.Equals(act, "change_track", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(tid))
                {
                    lock (_usersLock)
                    {
                        _localVotedTrackIds.Remove(tid);
                        Suggestions.RemoveAll(delegate(ListenTogetherSuggestion s) { return s != null && string.Equals(s.TrackId, tid, StringComparison.OrdinalIgnoreCase); });
                        if (Suggestions.Count == 0) HasUnreadVotes = false;
                    }
                }
                if (!IsHost && IsConnected)
                {
                    if (string.Equals(act, "sync_queue", StringComparison.OrdinalIgnoreCase))
                    {
                        if (syncedQ.Count > 0 && RemoteQueueBatchReceived != null)
                            RemoteQueueBatchReceived(syncedQ);
                    }
                    else if (string.Equals(act, "queue_clear", StringComparison.OrdinalIgnoreCase))
                    {
                        if (RemoteQueueBatchReceived != null)
                            RemoteQueueBatchReceived(new List<Track>());
                    }
                    else if (string.Equals(act, "change_track", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(act, "play", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(act, "pause", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(act, "seek", StringComparison.OrdinalIgnoreCase))
                    {
                        if (rev > 0)
                        {
                            long curRev = Interlocked.Read(ref _guestLastAppliedPlaybackRev);
                            if (rev < curRev)
                            {
                                Log("Ignored stale " + act + " (rev " + rev + " < " + curRev + ")");
                                return;
                            }
                            Interlocked.Exchange(ref _guestLastAppliedPlaybackRev, rev);
                        }
                        if (RemotePlaybackReceived != null)
                            RemotePlaybackReceived(act, tid, title, artist, durSec, posMs / 1000.0, playing, rev);
                    }
                }
            }
            else if (type == "buffer_wait")
            {
                string tid = ProtoGetString(p, 1);
                if (!string.IsNullOrEmpty(tid))
                {
                    bool sendReady = true;
                    long now = DateTime.UtcNow.Ticks;
                    lock (_rateLimitLock)
                    {
                        if (string.Equals(_lastBufferReadyTrackId, tid, StringComparison.OrdinalIgnoreCase) &&
                            _lastBufferReadyTicks > 0 &&
                            (now - _lastBufferReadyTicks) < BufferReadyDedupMs * TimeSpan.TicksPerMillisecond)
                        {
                            sendReady = false;
                        }
                        else
                        {
                            _lastBufferReadyTrackId = tid;
                            _lastBufferReadyTicks = now;
                        }
                    }
                    if (sendReady)
                        EnqueueEnvelope("buffer_ready", ProtoWriteString(1, tid), "buffer_ready");
                }
            }
            else if (type == "sync_state")
            {
                bool playing = ProtoGetVarint(p, 2) != 0;
                long posMs = (long)ProtoGetVarint(p, 3);
                long rev8 = 0, revT = 0;
                bool hasPlay8 = false, play8 = false, hasPlayT = false, playT = false;
                TryApplyHostRoomConfig(ProtoGetString(p, 8), out rev8, out hasPlay8, out play8);
                ParseQueueTracks(p, 5);
                byte[] tiBytes = ProtoGetBytes(p, 1);
                if (tiBytes != null)
                {
                    Dictionary<int, List<byte[]>> ti = ProtoParse(tiBytes);
                    TryApplyHostRoomConfig(ProtoGetString(ti, 7), out revT, out hasPlayT, out playT);
                    long rev = Math.Max(rev8, revT);
                    bool effectivePlaying = hasPlayT ? playT : (hasPlay8 ? play8 : playing);
                    if (!IsHost && IsConnected)
                    {
                        if (rev > 0)
                        {
                            long curRev = Interlocked.Read(ref _guestLastAppliedPlaybackRev);
                            if (rev < curRev)
                            {
                                Log("Ignored stale sync_state (rev " + rev + " < " + curRev + ")");
                                return;
                            }
                            Interlocked.Exchange(ref _guestLastAppliedPlaybackRev, rev);
                        }
                        if (RemotePlaybackReceived != null)
                        {
                            string tid = ProtoGetString(ti, 1);
                            string title = ProtoGetString(ti, 2);
                            string artist = ProtoGetString(ti, 3);
                            int durSec = (int)(ProtoGetVarint(ti, 5) / 1000UL);
                            RemotePlaybackReceived("sync_state", tid, title, artist, durSec, posMs / 1000.0, effectivePlaying, rev);
                        }
                    }
                }
            }
            else if (type == "suggestion_received" || type == "track_suggested")
            {
                string sugId = ProtoGetString(p, 1);
                string fromUid = ProtoGetString(p, 2);
                string fromUser = ProtoGetString(p, 3);
                if (string.IsNullOrEmpty(fromUser)) fromUser = fromUid;
                byte[] tiBytes = ProtoGetBytes(p, 4);
                if (tiBytes == null) tiBytes = ProtoGetBytes(p, 1);
                if (tiBytes != null)
                {
                    Dictionary<int, List<byte[]>> ti = ProtoParse(tiBytes);
                    string tid = ProtoGetString(ti, 1);
                    if (!string.IsNullOrEmpty(tid) && tid.StartsWith(GuestCmdPrefix, StringComparison.Ordinal))
                    {
                        if (!string.IsNullOrEmpty(sugId))
                            EnqueueEnvelope("approve_suggestion", ProtoWriteString(1, sugId), "approve_freestyle");
                        if (IsHost)
                        {
                            string rest = tid.Substring(GuestCmdPrefix.Length);
                            int sep = rest.IndexOf(':');
                            string cmd = sep >= 0 ? rest.Substring(0, sep) : rest;
                            string arg = sep >= 0 ? rest.Substring(sep + 1) : "";
                            if (string.Equals(cmd, "sync", StringComparison.OrdinalIgnoreCase))
                            {
                                if (TryConsumeCooldown(ref _lastHostResyncReplyTicks, 2500))
                                    BroadcastCurrentHostState(true);
                                return;
                            }
                            if (!_songVotingEnabled)
                            {
                                if (string.Equals(cmd, "next", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(cmd, "prev", StringComparison.OrdinalIgnoreCase))
                                {
                                    long parsedSteps = 1;
                                    int steps = 1;
                                    if (!string.IsNullOrEmpty(arg) && long.TryParse(arg, out parsedSteps) && parsedSteps > 0)
                                        steps = (int)Math.Min(25L, parsedSteps);
                                    int delta = string.Equals(cmd, "next", StringComparison.OrdinalIgnoreCase) ? steps : -steps;
                                    bool shouldNotify = false;
                                    lock (_hostFreestyleLock)
                                    {
                                        shouldNotify = StageHostFreestyleLocked(false, null, delta, fromUser, false, 0.0, false, false);
                                    }
                                    if (shouldNotify) NotifyHostFreestylePending();
                                    return;
                                }
                                if (string.Equals(cmd, "seek", StringComparison.OrdinalIgnoreCase))
                                {
                                    long posMs = 0;
                                    if (!string.IsNullOrEmpty(arg)) long.TryParse(arg, out posMs);
                                    bool shouldNotify = false;
                                    lock (_hostFreestyleLock)
                                    {
                                        shouldNotify = StageHostFreestyleLocked(false, null, 0, fromUser, true, posMs / 1000.0, false, false);
                                    }
                                    if (shouldNotify) NotifyHostFreestylePending();
                                    return;
                                }
                                if (string.Equals(cmd, "play", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(cmd, "pause", StringComparison.OrdinalIgnoreCase))
                                {
                                    bool shouldNotify = false;
                                    bool wantPlay = string.Equals(cmd, "play", StringComparison.OrdinalIgnoreCase);
                                    lock (_hostFreestyleLock)
                                    {
                                        shouldNotify = StageHostFreestyleLocked(false, null, 0, fromUser, false, 0.0, true, wantPlay);
                                    }
                                    if (shouldNotify) NotifyHostFreestylePending();
                                    return;
                                }
                                if (!TryConsumeCooldown(ref _lastHostGuestQueueCmdExecTicks, HostGuestQueueCmdCooldownMs))
                                {
                                    Log("Rate-limited guest command (" + cmd + ") from " + fromUser);
                                    return;
                                }
                                if (cmd == "qnext" || cmd == "qadd" || cmd == "qrem" || cmd == "qradio")
                                {
                                    if (GuestQueueCommandReceived != null && !string.IsNullOrEmpty(arg))
                                    {
                                        Track qt = Track.FromOnline(arg, ProtoGetString(ti, 2), ProtoGetString(ti, 3), (int)(ProtoGetVarint(ti, 5) / 1000UL));
                                        try { GuestQueueCommandReceived(cmd, qt, fromUser); }
                                        catch { }
                                    }
                                }
                                else if (GuestControlReceived != null)
                                {
                                    long posMs = 0;
                                    if (!string.IsNullOrEmpty(arg)) long.TryParse(arg, out posMs);
                                    try { GuestControlReceived(cmd, posMs / 1000.0, fromUser); }
                                    catch { }
                                }
                            }
                        }
                        return;
                    }
                    string title = ProtoGetString(ti, 2);
                    string artist = ProtoGetString(ti, 3);
                    int durSec = (int)(ProtoGetVarint(ti, 5) / 1000UL);
                    if (IsHost && !_songVotingEnabled)
                    {
                        if (!string.IsNullOrEmpty(sugId))
                            EnqueueEnvelope("approve_suggestion", ProtoWriteString(1, sugId), "approve_freestyle");
                        ListenTogetherSuggestion directSnap = new ListenTogetherSuggestion
                        {
                            SuggestionId = sugId,
                            TrackId = tid,
                            Title = title,
                            Artist = artist,
                            DurationSec = durSec,
                            SuggestedBy = fromUser
                        };
                        bool shouldNotify = false;
                        lock (_hostFreestyleLock)
                        {
                            shouldNotify = StageHostFreestyleLocked(true, directSnap, 0, fromUser, false, 0.0, false, false);
                        }
                        Log(fromUser + " played: " + (string.IsNullOrEmpty(title) ? tid : title));
                        if (shouldNotify) NotifyHostFreestylePending();
                        return;
                    }
                    string voterKey = !string.IsNullOrEmpty(fromUid) ? fromUid : (string.IsNullOrEmpty(fromUser) ? sugId : fromUser);

                    ListenTogetherSuggestion snapshot = null;
                    bool isDuplicateVote = false;
                    bool autoPlay = false;
                    lock (_usersLock)
                    {
                        ListenTogetherSuggestion existing = null;
                        for (int i = 0; i < Suggestions.Count; i++)
                        {
                            ListenTogetherSuggestion s = Suggestions[i];
                            if (s != null && !string.IsNullOrEmpty(tid) && string.Equals(s.TrackId, tid, StringComparison.OrdinalIgnoreCase))
                            {
                                existing = s;
                                break;
                            }
                        }
                        if (existing != null)
                        {
                            if (!string.IsNullOrEmpty(voterKey) && existing.VoterUserIds.Contains(voterKey))
                            {
                                isDuplicateVote = true;
                            }
                            else
                            {
                                if (!string.IsNullOrEmpty(sugId) && !existing.SuggestionIds.Contains(sugId))
                                    existing.SuggestionIds.Add(sugId);
                                if (!string.IsNullOrEmpty(voterKey))
                                    existing.VoterUserIds.Add(voterKey);
                                snapshot = CloneSuggestion(existing);
                            }
                        }
                        else
                        {
                            ListenTogetherSuggestion sug = new ListenTogetherSuggestion
                            {
                                SuggestionId = sugId,
                                TrackId = tid,
                                Title = title,
                                Artist = artist,
                                DurationSec = durSec,
                                SuggestedBy = fromUser
                            };
                            if (!string.IsNullOrEmpty(sugId)) sug.SuggestionIds.Add(sugId);
                            if (!string.IsNullOrEmpty(voterKey)) sug.VoterUserIds.Add(voterKey);
                            Suggestions.Insert(0, sug);
                            snapshot = CloneSuggestion(sug);
                        }
                    }

                    if (isDuplicateVote)
                        return;

                    if (snapshot != null)
                    {
                        autoPlay = IsHost && (VotesRequired > 0 && snapshot.VoteCount >= VotesRequired);
                        Log(fromUser + " suggested: " + snapshot.Title + " (" + snapshot.VoteCount + " vote" + (snapshot.VoteCount == 1 ? "" : "s") + ")");
                        if (!autoPlay) HasUnreadVotes = true;
                        if (autoPlay)
                            ApproveSuggestion(snapshot.TrackId);
                        if (IsHost && SongSuggestionReceived != null)
                        {
                            try { SongSuggestionReceived(snapshot, autoPlay); }
                            catch { }
                        }
                    }
                }
            }
            else if (type == "suggestion_approved")
            {
                string sugId = ProtoGetString(p, 1);
                byte[] tiBytes = ProtoGetBytes(p, 2);
                string tid = "";
                if (tiBytes != null)
                {
                    Dictionary<int, List<byte[]>> ti = ProtoParse(tiBytes);
                    tid = ProtoGetString(ti, 1);
                }
                lock (_usersLock)
                {
                    if (!string.IsNullOrEmpty(tid)) _localVotedTrackIds.Remove(tid);
                    Suggestions.RemoveAll(delegate(ListenTogetherSuggestion s)
                    {
                        if (s == null) return true;
                        if (!string.IsNullOrEmpty(tid) && string.Equals(s.TrackId, tid, StringComparison.OrdinalIgnoreCase)) return true;
                        if (!string.IsNullOrEmpty(sugId) && (s.SuggestionId == sugId || s.SuggestionIds.Contains(sugId))) return true;
                        return false;
                    });
                    if (Suggestions.Count == 0) HasUnreadVotes = false;
                }
            }
            else if (type == "suggestion_rejected")
            {
                string sugId = ProtoGetString(p, 1);
                string reason = ProtoGetString(p, 2);
                lock (_usersLock)
                {
                    int removed = Suggestions.RemoveAll(delegate(ListenTogetherSuggestion s)
                    {
                        if (s == null) return true;
                        if (!string.IsNullOrEmpty(sugId) && (s.SuggestionId == sugId || s.SuggestionIds.Contains(sugId)))
                        {
                            if (!string.IsNullOrEmpty(s.TrackId)) _localVotedTrackIds.Remove(s.TrackId);
                            return true;
                        }
                        return false;
                    });
                    // Server does not echo suggestion_id on guest suggest_track; fall back to removing oldest pending local suggestion
                    if (removed == 0 && !IsHost && Suggestions.Count > 0)
                    {
                        ListenTogetherSuggestion oldest = Suggestions[Suggestions.Count - 1];
                        if (oldest != null && !string.IsNullOrEmpty(oldest.TrackId))
                            _localVotedTrackIds.Remove(oldest.TrackId);
                        Suggestions.RemoveAt(Suggestions.Count - 1);
                    }
                    if (Suggestions.Count == 0) HasUnreadVotes = false;
                }
                Log("Song suggestion declined" + (string.IsNullOrEmpty(reason) ? "" : (": " + reason)));
            }
            else if (type == "error")
            {
                string msg = ProtoGetString(p, 2);
                if (string.IsNullOrEmpty(msg)) msg = ProtoGetString(p, 1);
                IsConnecting = false;
                WaitingForApproval = false;
                ListenTogetherSounds.StopWaitingForApprovalSound();
                if (string.IsNullOrEmpty(RoomCode)) IsConnected = false;
                StatusText = "Error: " + msg;
                Log("Server error: " + msg);
            }
            NotifyState();
        }
        catch { }
    }

    private static void ParseRoomState(byte[] stateBytes)
    {
        try
        {
            Dictionary<int, List<byte[]>> st = ProtoParse(stateBytes);
            string hostId = ProtoGetString(st, 2);
            List<byte[]> userList;
            if (st.TryGetValue(3, out userList))
            {
                lock (_usersLock)
                {
                    Users.Clear();
                    foreach (byte[] ub in userList)
                    {
                        Dictionary<int, List<byte[]>> u = ProtoParse(ub);
                        string uid = ProtoGetString(u, 1);
                        bool hasConnField = u.ContainsKey(4);
                        bool conn = !hasConnField || ProtoGetVarint(u, 4) != 0;
                        bool isH = ProtoGetVarint(u, 3) != 0 || (!string.IsNullOrEmpty(hostId) && uid == hostId);
                        Users.Add(new ListenTogetherUser
                        {
                            UserId = uid,
                            Username = ProtoGetString(u, 2),
                            IsHost = isH,
                            IsConnected = conn
                        });
                    }
                }
            }
            if (!string.IsNullOrEmpty(hostId) && !string.IsNullOrEmpty(UserId))
                IsHost = (UserId == hostId);

            long revSt = 0, revTi = 0;
            bool hasPlaySt = false, playSt = false, hasPlayTi = false, playTi = false;
            TryApplyHostRoomConfig(ProtoGetString(st, 11), out revSt, out hasPlaySt, out playSt);
            ParseQueueTracks(st, 9);
            byte[] curTrackBytes = ProtoGetBytes(st, 4);
            if (curTrackBytes != null)
            {
                Dictionary<int, List<byte[]>> ti = ProtoParse(curTrackBytes);
                TryApplyHostRoomConfig(ProtoGetString(ti, 7), out revTi, out hasPlayTi, out playTi);
                long rev = Math.Max(revSt, revTi);
                if (!IsHost)
                {
                    if (rev > 0)
                    {
                        long curRev = Interlocked.Read(ref _guestLastAppliedPlaybackRev);
                        if (rev > curRev) Interlocked.Exchange(ref _guestLastAppliedPlaybackRev, rev);
                    }
                    if (RemotePlaybackReceived != null)
                    {
                        string tid = ProtoGetString(ti, 1);
                        string title = ProtoGetString(ti, 2);
                        string artist = ProtoGetString(ti, 3);
                        int durSec = (int)(ProtoGetVarint(ti, 5) / 1000UL);
                        bool playing = hasPlayTi ? playTi : (hasPlaySt ? playSt : (ProtoGetVarint(st, 5) != 0));
                        long posMs = (long)ProtoGetVarint(st, 6);
                        if (!string.IsNullOrEmpty(tid))
                            RemotePlaybackReceived("sync_state", tid, title, artist, durSec, posMs / 1000.0, playing, rev);
                    }
                }
            }
        }
        catch { }
    }

}
