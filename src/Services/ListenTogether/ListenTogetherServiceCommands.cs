using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

static partial class ListenTogetherService
{
    public static void RequestHostStateResync()
    {
        if (!IsConnected || IsHost) return;
        if (!TryConsumeCooldown(ref _lastGuestResyncReqTicks, 3000)) return;
        EnqueueEnvelope("suggest_track", BuildGuestCmdPayload("sync", "0", "__ml_cmd", "sync"), "guest_sync");
    }

    public static bool SendGuestControlCommand(string cmd, double posSec)
    {
        if (!IsConnected || IsHost || EffectiveSongVotingEnabled || string.IsNullOrEmpty(cmd)) return false;

        if (string.Equals(cmd, "next", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(cmd, "prev", StringComparison.OrdinalIgnoreCase))
        {
            int delta = string.Equals(cmd, "next", StringComparison.OrdinalIgnoreCase) ? 1 : -1;
            bool sendNow = false;
            int combinedSteps = 1;
            string sendCmd = delta > 0 ? "next" : "prev";
            long now = DateTime.UtcNow.Ticks;
            long minTicks = GuestTrackPaceBaseMs * TimeSpan.TicksPerMillisecond;
            lock (_guestSlotLock)
            {
                bool isIdle = (_guestPendingTrack == null && _guestPendingSkipDelta == 0) &&
                              (_lastGuestTrackSendTicks == 0 || (now - _lastGuestTrackSendTicks) >= minTicks);
                if (isIdle)
                {
                    _lastGuestTrackSendTicks = now;
                    _lastGuestSentTrackId = "";
                    _guestTrackBurstCount = 0;
                    _guestBurstPendingSinceTicks = 0;
                    _guestHasPendingSeek = false;
                    _guestPendingPlayPause = null;
                    sendNow = true;
                }
                else
                {
                    _guestPendingTrack = null;
                    int nextDelta = _guestPendingSkipDelta + delta;
                    if (nextDelta > 25) nextDelta = 25;
                    else if (nextDelta < -25) nextDelta = -25;
                    _guestPendingSkipDelta = nextDelta;
                    _guestHasPendingSeek = false;
                    _guestPendingPlayPause = null;
                    _guestPendingModeEpoch = ModeEpoch;
                    _guestPendingSessionId = SessionId;
                    _guestTrackBurstCount++;
                    if (_guestBurstPendingSinceTicks == 0) _guestBurstPendingSinceTicks = now;
                    int delayMs = ComputeAdaptiveDelayMs(_guestTrackBurstCount, GuestTrackPaceBaseMs, GuestTrackPaceMedMs, GuestTrackPaceHeavyMs);
                    RescheduleGuestFlushLocked(delayMs, _guestBurstPendingSinceTicks, GuestTrackMaxStarveMs);
                }
            }
            if (sendNow)
            {
                Interlocked.Increment(ref _guestReqSeq);
                EnqueueEnvelope("suggest_track", BuildGuestCmdPayload(sendCmd, combinedSteps.ToString(), "__ml_cmd", sendCmd), "guest_track");
            }
            return true;
        }

        if (string.Equals(cmd, "seek", StringComparison.OrdinalIgnoreCase))
        {
            bool sendNow = false;
            long now = DateTime.UtcNow.Ticks;
            long minTicks = GuestSeekPaceMs * TimeSpan.TicksPerMillisecond;
            lock (_guestSlotLock)
            {
                bool isIdle = !_guestHasPendingSeek && (_lastGuestSeekSendTicks == 0 || (now - _lastGuestSeekSendTicks) >= minTicks);
                if (isIdle)
                {
                    _lastGuestSeekSendTicks = now;
                    sendNow = true;
                }
                else
                {
                    _guestHasPendingSeek = true;
                    _guestPendingSeekSec = posSec;
                    _guestPendingModeEpoch = ModeEpoch;
                    _guestPendingSessionId = SessionId;
                    RescheduleGuestFlushLocked(GuestSeekPaceMs, 0, 0);
                }
            }
            if (sendNow)
            {
                long posMs = Math.Max(0L, (long)Math.Round(posSec * 1000.0));
                EnqueueEnvelope("suggest_track", BuildGuestCmdPayload("seek", posMs.ToString(), "__ml_cmd", "seek"), "guest_seek");
            }
            return true;
        }

        if (string.Equals(cmd, "play", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(cmd, "pause", StringComparison.OrdinalIgnoreCase))
        {
            bool sendNow = false;
            long now = DateTime.UtcNow.Ticks;
            long minTicks = GuestPlayPausePaceMs * TimeSpan.TicksPerMillisecond;
            lock (_guestSlotLock)
            {
                bool isIdle = string.IsNullOrEmpty(_guestPendingPlayPause) && (_lastGuestPlayPauseSendTicks == 0 || (now - _lastGuestPlayPauseSendTicks) >= minTicks);
                if (isIdle)
                {
                    _lastGuestPlayPauseSendTicks = now;
                    sendNow = true;
                }
                else
                {
                    _guestPendingPlayPause = cmd;
                    _guestPendingModeEpoch = ModeEpoch;
                    _guestPendingSessionId = SessionId;
                    RescheduleGuestFlushLocked(GuestPlayPausePaceMs, 0, 0);
                }
            }
            if (sendNow)
            {
                long posMs = Math.Max(0L, (long)Math.Round(posSec * 1000.0));
                EnqueueEnvelope("suggest_track", BuildGuestCmdPayload(cmd, posMs.ToString(), "__ml_cmd", cmd), "guest_playpause");
            }
            return true;
        }

        if (!TryConsumeCooldown(ref _lastGuestQueueCmdSendTicks, GuestQueueCmdCooldownMs)) return false;
        long qArg = Math.Max(0L, (long)Math.Round(posSec * 1000.0));
        EnqueueEnvelope("suggest_track", BuildGuestCmdPayload(cmd, qArg.ToString(), "__ml_cmd", cmd), null);
        return true;
    }

    public static bool SendGuestQueueCommand(string cmd, Track track)
    {
        if (!IsConnected || IsHost || EffectiveSongVotingEnabled || string.IsNullOrEmpty(cmd) || track == null || string.IsNullOrEmpty(track.VideoId))
            return false;
        if (!TryConsumeCooldown(ref _lastGuestQueueCmdSendTicks, GuestQueueCmdCooldownMs))
            return false;
        string cmdId = GuestCmdPrefix + cmd + ":" + track.VideoId;
        List<byte> ti = new List<byte>();
        ti.AddRange(ProtoWriteString(1, cmdId));
        ti.AddRange(ProtoWriteString(2, track.Title ?? ""));
        ti.AddRange(ProtoWriteString(3, track.ArtistShown ?? ""));
        ti.AddRange(ProtoWriteString(4, track.Album ?? ""));
        ti.AddRange(ProtoWriteVarintField(5, (ulong)Math.Max(1000L, track.Dur * 1000L)));
        EnqueueEnvelope("suggest_track", ProtoWriteBytes(1, ti.ToArray()), null);
        return true;
    }

    public static bool SuggestTrackToRoom(Track track)
    {
        if (!IsConnected || track == null) return false;
        string tid = track.VideoId ?? track.Src ?? "";
        if (EffectiveSongVotingEnabled)
        {
            if (!string.IsNullOrEmpty(tid) && HasLocalVoted(tid))
                return true;
            if (!TryConsumeCooldown(ref _lastGuestVoteSendTicks, GuestVoteCooldownMs))
                return false;
            if (!string.IsNullOrEmpty(tid))
            {
                lock (_usersLock)
                {
                    _localVotedTrackIds.Add(tid);
                    if (!IsHost)
                    {
                        ListenTogetherSuggestion existing = null;
                        for (int i = 0; i < Suggestions.Count; i++)
                        {
                            ListenTogetherSuggestion s = Suggestions[i];
                            if (s != null && string.Equals(s.TrackId, tid, StringComparison.OrdinalIgnoreCase))
                            {
                                existing = s;
                                break;
                            }
                        }
                        if (existing == null)
                        {
                            ListenTogetherSuggestion sug = new ListenTogetherSuggestion
                            {
                                SuggestionId = "",
                                TrackId = tid,
                                Title = string.IsNullOrEmpty(track.Title) ? tid : track.Title,
                                Artist = string.IsNullOrEmpty(track.ArtistShown) ? "Unknown Artist" : track.ArtistShown,
                                DurationSec = track.Dur,
                                SuggestedBy = Username
                            };
                            string voterKey = !string.IsNullOrEmpty(UserId) ? UserId : Username;
                            if (!string.IsNullOrEmpty(voterKey)) sug.VoterUserIds.Add(voterKey);
                            Suggestions.Insert(0, sug);
                        }
                        HasUnreadVotes = true;
                    }
                }
                NotifyState();
            }
            EnqueueEnvelope("suggest_track", BuildSuggestTrackPayload(track), null);
            Log("Suggested track: " + track.Title);
            return true;
        }

        if (!IsHost)
        {
            bool sendNow = false;
            bool skipDup = false;
            long now = DateTime.UtcNow.Ticks;
            long minTicks = GuestTrackPaceBaseMs * TimeSpan.TicksPerMillisecond;
            lock (_guestSlotLock)
            {
                bool isIdle = (_guestPendingTrack == null && _guestPendingSkipDelta == 0) &&
                              (_lastGuestTrackSendTicks == 0 || (now - _lastGuestTrackSendTicks) >= minTicks);
                if (isIdle)
                {
                    if (!string.IsNullOrEmpty(tid) &&
                        string.Equals(tid, _lastGuestSentTrackId, StringComparison.OrdinalIgnoreCase) &&
                        _lastGuestTrackSendTicks > 0 &&
                        (now - _lastGuestTrackSendTicks) < GuestSameTrackDedupMs * TimeSpan.TicksPerMillisecond)
                    {
                        skipDup = true;
                    }
                    else
                    {
                        _lastGuestSentTrackId = tid;
                        _lastGuestTrackSendTicks = now;
                        _guestTrackBurstCount = 0;
                        _guestBurstPendingSinceTicks = 0;
                        _guestPendingSkipDelta = 0;
                        _guestHasPendingSeek = false;
                        _guestPendingPlayPause = null;
                        sendNow = true;
                    }
                }
                else
                {
                    _guestPendingTrack = track;
                    _guestPendingSkipDelta = 0;
                    _guestHasPendingSeek = false;
                    _guestPendingPlayPause = null;
                    _guestPendingModeEpoch = ModeEpoch;
                    _guestPendingSessionId = SessionId;
                    _guestTrackBurstCount++;
                    if (_guestBurstPendingSinceTicks == 0) _guestBurstPendingSinceTicks = now;
                    int delayMs = ComputeAdaptiveDelayMs(_guestTrackBurstCount, GuestTrackPaceBaseMs, GuestTrackPaceMedMs, GuestTrackPaceHeavyMs);
                    RescheduleGuestFlushLocked(delayMs, _guestBurstPendingSinceTicks, GuestTrackMaxStarveMs);
                }
            }
            if (skipDup) return true;
            if (sendNow)
            {
                Interlocked.Increment(ref _guestReqSeq);
                EnqueueEnvelope("suggest_track", BuildSuggestTrackPayload(track), "guest_track");
                Log("Suggested track: " + track.Title);
            }
            return true;
        }

        EnqueueEnvelope("suggest_track", BuildSuggestTrackPayload(track), null);
        Log("Suggested track: " + track.Title);
        return true;
    }

    public static void ApproveSuggestion(string trackOrSugId)
    {
        if (string.IsNullOrEmpty(trackOrSugId)) return;
        List<string> sugIdsToSend = new List<string>();
        lock (_usersLock)
        {
            for (int i = Suggestions.Count - 1; i >= 0; i--)
            {
                ListenTogetherSuggestion s = Suggestions[i];
                if (s == null) continue;
                bool match = string.Equals(s.TrackId, trackOrSugId, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(s.SuggestionId, trackOrSugId, StringComparison.OrdinalIgnoreCase);
                if (match)
                {
                    if (!string.IsNullOrEmpty(s.TrackId)) _localVotedTrackIds.Remove(s.TrackId);
                    for (int k = 0; k < s.SuggestionIds.Count; k++)
                    {
                        if (!string.IsNullOrEmpty(s.SuggestionIds[k]) && !sugIdsToSend.Contains(s.SuggestionIds[k]))
                            sugIdsToSend.Add(s.SuggestionIds[k]);
                    }
                    if (!string.IsNullOrEmpty(s.SuggestionId) && !sugIdsToSend.Contains(s.SuggestionId))
                        sugIdsToSend.Add(s.SuggestionId);
                    Suggestions.RemoveAt(i);
                }
            }
            _localVotedTrackIds.Remove(trackOrSugId);
            if (Suggestions.Count == 0) HasUnreadVotes = false;
        }
        if (IsConnected && IsHost && sugIdsToSend.Count > 0)
        {
            for (int i = 0; i < sugIdsToSend.Count; i++)
                EnqueueEnvelope("approve_suggestion", ProtoWriteString(1, sugIdsToSend[i]), null);
        }
        NotifyState();
    }

    public static void RejectSuggestion(string trackOrSugId, string reason)
    {
        if (string.IsNullOrEmpty(trackOrSugId)) return;
        List<string> sugIdsToSend = new List<string>();
        lock (_usersLock)
        {
            for (int i = Suggestions.Count - 1; i >= 0; i--)
            {
                ListenTogetherSuggestion s = Suggestions[i];
                if (s == null) continue;
                bool match = string.Equals(s.TrackId, trackOrSugId, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(s.SuggestionId, trackOrSugId, StringComparison.OrdinalIgnoreCase);
                if (match)
                {
                    if (!string.IsNullOrEmpty(s.TrackId)) _localVotedTrackIds.Remove(s.TrackId);
                    for (int k = 0; k < s.SuggestionIds.Count; k++)
                    {
                        if (!string.IsNullOrEmpty(s.SuggestionIds[k]) && !sugIdsToSend.Contains(s.SuggestionIds[k]))
                            sugIdsToSend.Add(s.SuggestionIds[k]);
                    }
                    if (!string.IsNullOrEmpty(s.SuggestionId) && !sugIdsToSend.Contains(s.SuggestionId))
                        sugIdsToSend.Add(s.SuggestionId);
                    Suggestions.RemoveAt(i);
                }
            }
            if (Suggestions.Count == 0) HasUnreadVotes = false;
        }
        if (IsConnected && IsHost && sugIdsToSend.Count > 0)
        {
            for (int i = 0; i < sugIdsToSend.Count; i++)
            {
                List<byte> p = new List<byte>();
                p.AddRange(ProtoWriteString(1, sugIdsToSend[i]));
                if (!string.IsNullOrEmpty(reason)) p.AddRange(ProtoWriteString(2, reason));
                EnqueueEnvelope("reject_suggestion", p.ToArray(), null);
            }
        }
        NotifyState();
    }

    private static void SyncHostAlertLoop()
    {
        int pendingCount = 0;
        lock (_usersLock) { pendingCount = PendingJoinRequests.Count; }
        if (pendingCount == 0) ListenTogetherSounds.StopJoinRequestAlertLoop();
    }

    public static void RejectUser(string userId, string reason)
    {
        if (string.IsNullOrEmpty(userId)) return;
        lock (_usersLock)
        {
            PendingJoinRequests.RemoveAll(delegate(ListenTogetherJoinRequest r) { return r.UserId == userId; });
        }
        SyncHostAlertLoop();
        if (IsConnected && IsHost)
        {
            List<byte> p = new List<byte>();
            p.AddRange(ProtoWriteString(1, userId));
            if (!string.IsNullOrEmpty(reason))
                p.AddRange(ProtoWriteString(2, reason));
            EnqueueEnvelope("reject_join", p.ToArray(), null);
        }
        NotifyState();
    }

    public static void ApproveUser(string userId, bool approve)
    {
        if (string.IsNullOrEmpty(userId)) return;
        if (!approve)
        {
            RejectUser(userId, "Declined by host");
            return;
        }
        if (!IsConnected || !IsHost) return;
        lock (_usersLock)
        {
            PendingJoinRequests.RemoveAll(delegate(ListenTogetherJoinRequest r) { return r.UserId == userId; });
        }
        SyncHostAlertLoop();
        if (GetConnectedUserCount() >= MaxRoomSize)
        {
            Log("Room full (" + MaxRoomSize + ") \u2014 declined join request");
            RejectUser(userId, "Room is full");
            return;
        }
        // ApproveJoinPayload: 1: string user_id
        EnqueueEnvelope("approve_join", ProtoWriteString(1, userId), null);
        NotifyState();
    }

    public static void KickUser(string userId, string reason)
    {
        if (!IsConnected || !IsHost || string.IsNullOrEmpty(userId) || userId == UserId) return;
        string kickedName = userId;
        lock (_usersLock)
        {
            for (int i = 0; i < Users.Count; i++)
            {
                if (Users[i] != null && Users[i].UserId == userId)
                {
                    if (!string.IsNullOrEmpty(Users[i].Username))
                        kickedName = Users[i].Username;
                    break;
                }
            }
            Users.RemoveAll(delegate(ListenTogetherUser u) { return u.UserId == userId; });
        }
        // KickUserPayload: 1: string user_id, 2: string reason
        List<byte> p = new List<byte>();
        p.AddRange(ProtoWriteString(1, userId));
        if (!string.IsNullOrEmpty(reason))
            p.AddRange(ProtoWriteString(2, reason));
        EnqueueEnvelope("kick_user", p.ToArray(), null);
        Log("Kicked " + kickedName);
    }

    public static void BlockUser(string username, string userId)
    {
        string trimmed = (username ?? "").Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            lock (_usersLock)
            {
                bool exists = false;
                for (int i = 0; i < BlockedUsernames.Count; i++)
                {
                    if (string.Equals(BlockedUsernames[i], trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists) BlockedUsernames.Add(trimmed);
            }
        }

        List<string> rejectIds = new List<string>();
        List<string> kickIds = new List<string>();
        lock (_usersLock)
        {
            for (int i = PendingJoinRequests.Count - 1; i >= 0; i--)
            {
                ListenTogetherJoinRequest r = PendingJoinRequests[i];
                if (r == null) continue;
                bool match = (!string.IsNullOrEmpty(userId) && r.UserId == userId) ||
                             (!string.IsNullOrEmpty(trimmed) && string.Equals((r.Username ?? "").Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
                if (match)
                {
                    if (!string.IsNullOrEmpty(r.UserId)) rejectIds.Add(r.UserId);
                    PendingJoinRequests.RemoveAt(i);
                }
            }
            if (IsConnected && IsHost)
            {
                for (int i = 0; i < Users.Count; i++)
                {
                    ListenTogetherUser u = Users[i];
                    if (u == null || u.IsHost || u.UserId == UserId) continue;
                    bool match = (!string.IsNullOrEmpty(userId) && u.UserId == userId) ||
                                 (!string.IsNullOrEmpty(trimmed) && string.Equals((u.Username ?? "").Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
                    if (match && !string.IsNullOrEmpty(u.UserId))
                        kickIds.Add(u.UserId);
                }
            }
        }
        if (!string.IsNullOrEmpty(userId) && !rejectIds.Contains(userId) && IsConnected && IsHost)
        {
            bool isConnectedMember = kickIds.Contains(userId);
            if (!isConnectedMember) rejectIds.Add(userId);
        }

        for (int i = 0; i < rejectIds.Count; i++)
            RejectUser(rejectIds[i], "Blocked by host");
        for (int i = 0; i < kickIds.Count; i++)
            KickUser(kickIds[i], "Blocked by host");
        SyncHostAlertLoop();

        if (!string.IsNullOrEmpty(trimmed))
            Log("Blocked user: " + trimmed);
        else
            NotifyState();
    }

    public static void UnblockUser(string username)
    {
        if (string.IsNullOrWhiteSpace(username)) return;
        string trimmed = username.Trim();
        bool removed = false;
        lock (_usersLock)
        {
            for (int i = BlockedUsernames.Count - 1; i >= 0; i--)
            {
                if (string.Equals(BlockedUsernames[i], trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    BlockedUsernames.RemoveAt(i);
                    removed = true;
                }
            }
        }
        if (removed) Log("Unblocked user: " + trimmed);
    }
}
