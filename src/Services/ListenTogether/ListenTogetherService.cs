using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

static partial class ListenTogetherService
{
    public const string DefaultServerUrl = "wss://metroserverx.meowery.eu/ws";
    public static string ServerUrl = DefaultServerUrl;
    public static string Username = Environment.UserName;
    public static string RoomCode = "";
    public static string UserId = "";
    public static bool IsConnected = false;
    public static bool IsConnecting = false;
    public static bool WaitingForApproval = false;
    public static bool IsHost = false;
    public static bool IsActive { get { return IsConnected || IsConnecting || WaitingForApproval; } }
    public static bool HasUnreadVotes = false;
    public static int MaxRoomSize = 16;
    public static bool AutoApproveJoinRequests = false;
    public static bool SoundAlertsEnabled = true;
    public static bool BringToFrontOnJoin = true;
    private static bool _songVotingEnabled = true;
    public static bool SongVotingEnabled
    {
        get { return _songVotingEnabled; }
        set
        {
            if (_songVotingEnabled == value) return;
            _songVotingEnabled = value;
            Interlocked.Increment(ref _modeEpoch);
            ClearPendingHostFreestyle();
            ClearPendingHostBroadcast();
            ClearPendingGuestFreestyle();
            if (IsConnected && IsHost)
                SendRoomConfigOnly();
        }
    }
    public static int VotesRequired = 2;
    public static int VoteMinUsers = 2;
    public static bool HasHostRoomConfig = false;
    public static bool RoomSongVotingEnabled = true;
    public static int RoomVotesRequired = 2;
    public static int RoomVoteMinUsers = 2;
    public static int RoomMaxRoomSize = 16;
    public static bool EffectiveSongVotingEnabled { get { return (IsConnected && !IsHost && HasHostRoomConfig) ? RoomSongVotingEnabled : _songVotingEnabled; } }
    public static int EffectiveVotesRequired { get { return (IsConnected && !IsHost && HasHostRoomConfig) ? RoomVotesRequired : VotesRequired; } }
    public static int EffectiveVoteMinUsers { get { return (IsConnected && !IsHost && HasHostRoomConfig) ? RoomVoteMinUsers : VoteMinUsers; } }
    public static int EffectiveMaxRoomSize { get { return (IsConnected && !IsHost && HasHostRoomConfig) ? RoomMaxRoomSize : MaxRoomSize; } }
    public static bool IsGuestSeekLocked { get { return IsConnected && !IsHost && EffectiveSongVotingEnabled; } }
    public static long ModeEpoch { get { return Interlocked.Read(ref _modeEpoch); } }
    public static int SessionId { get { return Interlocked.CompareExchange(ref _sessionId, 0, 0); } }
    private const string RoomConfigPrefix = "__ml_cfg:";
    private const string GuestCmdPrefix = "__ml_cmd:";
    public static string StatusText = "Disconnected";
    public static readonly List<ListenTogetherUser> Users = new List<ListenTogetherUser>();
    public static readonly List<string> BlockedUsernames = new List<string>();
    public static readonly List<ListenTogetherJoinRequest> PendingJoinRequests = new List<ListenTogetherJoinRequest>();
    public static readonly List<ListenTogetherSuggestion> Suggestions = new List<ListenTogetherSuggestion>();
    public static readonly List<string> EventLog = new List<string>();
    private static readonly HashSet<string> _localVotedTrackIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public static Action StateChanged;
    public static Action<string, string> JoinRequestReceived;
    public static Action<string> KickedOrRejected;
    public static Action<ListenTogetherSuggestion, bool> SongSuggestionReceived;
    public static Action HostFreestyleRequestPending;
    public static Action<string, double, string> GuestControlReceived;
    public static Action<string, Track, string> GuestQueueCommandReceived;
    // (actionType, videoId, title, artist, durSec, positionSec, isPlaying, playbackRev)
    public static Action<string, string, string, string, int, double, bool, long> RemotePlaybackReceived;
    public static Action<List<Track>> RemoteQueueBatchReceived;
    public static Func<Track> GetHostTrack;
    public static Func<List<Track>> GetHostQueue;
    public static Func<double> GetHostPosition;
    public static Func<bool> GetHostIsPlaying;

    private class OutboundEnvelope
    {
        public string MsgType;
        public byte[] Payload;
        public string CoalesceKey;
        public int SessionId;
    }

    private static readonly object _usersLock = new object();
    private static readonly object _sendLock = new object();
    private static readonly object _sendQueueLock = new object();
    private static readonly object _queueSyncLock = new object();
    private static readonly object _rateLimitLock = new object();
    private static readonly object _guestSlotLock = new object();
    private static readonly object _hostFreestyleLock = new object();
    private static readonly object _hostBroadcastLock = new object();

    private static readonly List<OutboundEnvelope> _outboundQueue = new List<OutboundEnvelope>();
    private static bool _sendDrainRunning = false;

    private const int GuestTrackPaceBaseMs = 220;
    private const int GuestTrackPaceMedMs = 400;
    private const int GuestTrackPaceHeavyMs = 650;
    private const int GuestTrackMaxStarveMs = 900;
    private const int GuestPlayPausePaceMs = 180;
    private const int GuestSeekPaceMs = 120;
    private const int GuestVoteCooldownMs = 600;
    private const int GuestSameTrackDedupMs = 1000;
    private const int GuestQueueCmdCooldownMs = 250;
    private const int HostGuestQueueCmdCooldownMs = 250;

    private const int HostFreestylePaceBaseMs = 260;
    private const int HostFreestylePaceMedMs = 450;
    private const int HostFreestylePaceHeavyMs = 650;
    private const int HostFreestyleMaxStarveMs = 900;

    private const int HostBroadcastPaceBaseMs = 260;
    private const int HostBroadcastPaceMedMs = 450;
    private const int HostBroadcastPaceHeavyMs = 650;
    private const int HostBroadcastMaxStarveMs = 900;

    private const int BufferReadyDedupMs = 400;
    private const int OutboundBacklogPaceMs = 25;

    private static long _lastGuestTrackSendTicks = 0;
    private static long _lastGuestPlayPauseSendTicks = 0;
    private static long _lastGuestSeekSendTicks = 0;
    private static long _lastGuestQueueCmdSendTicks = 0;
    private static long _lastGuestVoteSendTicks = 0;
    private static long _lastHostGuestQueueCmdExecTicks = 0;
    private static long _lastHostResyncReplyTicks = 0;
    private static long _lastGuestResyncReqTicks = 0;

    private static string _lastBufferReadyTrackId = "";
    private static long _lastBufferReadyTicks = 0;

    private static int _sessionId = 1;
    private static long _modeEpoch = 1;
    private static long _hostPlaybackRev = 0;
    private static long _guestLastAppliedPlaybackRev = 0;
    private static long _guestReqSeq = 0;
    private static long _hostIncomingReqSeq = 0;

    private static Track _guestPendingTrack = null;
    private static int _guestPendingSkipDelta = 0;
    private static string _guestPendingPlayPause = null;
    private static bool _guestHasPendingSeek = false;
    private static double _guestPendingSeekSec = 0.0;
    private static long _guestPendingModeEpoch = 0;
    private static int _guestPendingSessionId = 0;
    private static int _guestTrackBurstCount = 0;
    private static long _guestBurstPendingSinceTicks = 0;
    private static string _lastGuestSentTrackId = "";
    private static System.Threading.Timer _guestFlushTimer = null;

    private static HostFreestyleRequest _pendingHostFreestyle = null;
    private static bool _hostFreestyleReady = false;
    private static bool _hostFreestyleNotifyQueued = false;
    private static long _lastHostFreestyleExecTicks = 0;
    private static int _hostFreestyleBurstCount = 0;
    private static long _hostFreestylePendingSinceTicks = 0;
    private static System.Threading.Timer _hostFreestyleFlushTimer = null;

    private static string _hostPendingBroadcastAction = null;
    private static Track _hostPendingBroadcastTrack = null;
    private static double _hostPendingBroadcastPos = 0.0;
    private static bool _hostPendingBroadcastPlaying = false;
    private static long _hostPendingBroadcastRev = 0;
    private static int _hostPendingBroadcastSessionId = 0;
    private static long _lastHostBroadcastSendTicks = 0;
    private static int _hostBroadcastBurstCount = 0;
    private static long _hostBroadcastPendingSinceTicks = 0;
    private static System.Threading.Timer _hostBroadcastFlushTimer = null;

    private static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static ClientWebSocket _ws;
    private static CancellationTokenSource _cts;
    private static CancellationTokenSource _queueSyncCts;
    private static string _lastSyncedQueueSig = "";
    private static System.Threading.Timer _pingTimer;
    private static long _pingSeq = 0;

    public static List<ListenTogetherUser> GetUsersSnapshot()
    {
        lock (_usersLock)
        {
            List<ListenTogetherUser> copy = new List<ListenTogetherUser>(Users.Count);
            for (int i = 0; i < Users.Count; i++)
            {
                ListenTogetherUser u = Users[i];
                if (u == null) continue;
                copy.Add(new ListenTogetherUser
                {
                    UserId = u.UserId,
                    Username = u.Username,
                    IsHost = u.IsHost,
                    IsPending = u.IsPending,
                    IsConnected = u.IsConnected
                });
            }
            return copy;
        }
    }

    public static int GetConnectedUserCount()
    {
        lock (_usersLock)
        {
            int count = 0;
            for (int i = 0; i < Users.Count; i++)
            {
                if (Users[i] != null && Users[i].IsConnected) count++;
            }
            if (IsConnected && count < 1) count = 1;
            return count;
        }
    }

    public static List<ListenTogetherJoinRequest> GetPendingJoinRequestsSnapshot()
    {
        lock (_usersLock)
        {
            List<ListenTogetherJoinRequest> copy = new List<ListenTogetherJoinRequest>(PendingJoinRequests.Count);
            for (int i = 0; i < PendingJoinRequests.Count; i++)
            {
                ListenTogetherJoinRequest r = PendingJoinRequests[i];
                if (r == null) continue;
                copy.Add(new ListenTogetherJoinRequest { UserId = r.UserId, Username = r.Username });
            }
            return copy;
        }
    }

    public static List<string> GetBlockedUsersSnapshot()
    {
        lock (_usersLock)
        {
            return new List<string>(BlockedUsernames);
        }
    }

    public static bool IsUserBlocked(string username)
    {
        if (string.IsNullOrWhiteSpace(username)) return false;
        string trimmed = username.Trim();
        lock (_usersLock)
        {
            for (int i = 0; i < BlockedUsernames.Count; i++)
            {
                if (string.Equals(BlockedUsernames[i], trimmed, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    public static void SetMaxRoomSize(int size)
    {
        int clamped = Math.Max(2, Math.Min(16, size));
        if (MaxRoomSize == clamped) return;
        MaxRoomSize = clamped;
        NotifyState();
    }

    public static void SetVotesRequired(int count)
    {
        int clamped = Math.Max(0, Math.Min(8, count));
        if (VotesRequired == clamped) return;
        VotesRequired = clamped;
        NotifyState();
    }

    public static void SetVoteMinUsers(int count)
    {
        int clamped = Math.Max(1, Math.Min(8, count));
        if (VoteMinUsers == clamped) return;
        VoteMinUsers = clamped;
        NotifyState();
    }

    public static int GetPendingVoteCount()
    {
        lock (_usersLock)
        {
            return Suggestions.Count;
        }
    }

    public static bool HasLocalVoted(string videoId)
    {
        if (string.IsNullOrEmpty(videoId)) return false;
        lock (_usersLock)
        {
            return _localVotedTrackIds.Contains(videoId);
        }
    }

    public static List<ListenTogetherSuggestion> GetSuggestionsSnapshot()
    {
        lock (_usersLock)
        {
            List<ListenTogetherSuggestion> copy = new List<ListenTogetherSuggestion>(Suggestions.Count);
            for (int i = 0; i < Suggestions.Count; i++)
            {
                ListenTogetherSuggestion s = Suggestions[i];
                if (s == null) continue;
                copy.Add(CloneSuggestion(s));
            }
            return copy;
        }
    }

    private static ListenTogetherSuggestion CloneSuggestion(ListenTogetherSuggestion s)
    {
        ListenTogetherSuggestion c = new ListenTogetherSuggestion
        {
            SuggestionId = s.SuggestionId,
            TrackId = s.TrackId,
            Title = s.Title,
            Artist = s.Artist,
            DurationSec = s.DurationSec,
            SuggestedBy = s.SuggestedBy
        };
        c.VoterUserIds.AddRange(s.VoterUserIds);
        c.SuggestionIds.AddRange(s.SuggestionIds);
        return c;
    }

    public static string SerializeBlockedUsers()
    {
        List<string> snap = GetBlockedUsersSnapshot();
        if (snap.Count == 0) return "";
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < snap.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(snap[i])) continue;
            if (sb.Length > 0) sb.Append(',');
            sb.Append(Uri.EscapeDataString(snap[i].Trim()));
        }
        return sb.ToString();
    }

    public static void LoadBlockedUsers(string raw)
    {
        lock (_usersLock)
        {
            BlockedUsernames.Clear();
            if (string.IsNullOrWhiteSpace(raw)) return;
            string[] parts = raw.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(parts[i])) continue;
                string name;
                try { name = Uri.UnescapeDataString(parts[i].Trim()).Trim(); }
                catch { name = parts[i].Trim(); }
                if (string.IsNullOrEmpty(name)) continue;
                bool exists = false;
                for (int j = 0; j < BlockedUsernames.Count; j++)
                {
                    if (string.Equals(BlockedUsernames[j], name, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists) BlockedUsernames.Add(name);
            }
        }
    }

    public static void Log(string msg)
    {
        lock (EventLog)
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg;
            EventLog.Insert(0, line);
            if (EventLog.Count > 40) EventLog.RemoveAt(EventLog.Count - 1);
        }
        NotifyState();
    }

    private static void NotifyState()
    {
        if (StateChanged != null)
        {
            try { StateChanged(); } catch { }
        }
    }

    public static void CreateRoom(string username)
    {
        if (!string.IsNullOrEmpty(username)) Username = username.Trim();
        ConnectAndSend(true, null);
    }

    public static void JoinRoom(string roomCode, string username)
    {
        if (!string.IsNullOrEmpty(username)) Username = username.Trim();
        if (string.IsNullOrEmpty(roomCode)) return;
        ConnectAndSend(false, roomCode.Trim().ToUpperInvariant());
    }

    public static void LeaveRoom()
    {
        LeaveRoom(true);
    }

    public static void LeaveRoom(bool playSound)
    {
        bool wasActive = IsConnected || WaitingForApproval;
        bool wasHost = IsHost && IsConnected;
        try
        {
            if (_ws != null && _ws.State == WebSocketState.Open)
            {
                if (wasHost)
                {
                    List<string> pendingToReject = new List<string>();
                    List<string> guestsToKick = new List<string>();
                    lock (_usersLock)
                    {
                        for (int i = 0; i < PendingJoinRequests.Count; i++)
                        {
                            ListenTogetherJoinRequest r = PendingJoinRequests[i];
                            if (r != null && !string.IsNullOrEmpty(r.UserId))
                                pendingToReject.Add(r.UserId);
                        }
                        for (int i = 0; i < Users.Count; i++)
                        {
                            ListenTogetherUser u = Users[i];
                            if (u != null && !u.IsHost && !string.IsNullOrEmpty(u.UserId) && u.UserId != UserId)
                                guestsToKick.Add(u.UserId);
                        }
                    }
                    for (int i = 0; i < pendingToReject.Count; i++)
                    {
                        List<byte> rp = new List<byte>();
                        rp.AddRange(ProtoWriteString(1, pendingToReject[i]));
                        rp.AddRange(ProtoWriteString(2, "Host ended the session"));
                        SendEnvelope("reject_join", rp.ToArray());
                    }
                    for (int i = 0; i < guestsToKick.Count; i++)
                    {
                        List<byte> kp = new List<byte>();
                        kp.AddRange(ProtoWriteString(1, guestsToKick[i]));
                        kp.AddRange(ProtoWriteString(2, "Host ended the session"));
                        SendEnvelope("kick_user", kp.ToArray());
                    }
                    if (pendingToReject.Count > 0 || guestsToKick.Count > 0)
                        Thread.Sleep(80);
                }
                SendEnvelope("leave_room", new byte[0]);
            }
        }
        catch { }
        DisconnectInternal(wasHost ? "Ended session" : "Left room");
        if (playSound && wasActive) ListenTogetherSounds.PlayUserDisconnected();
    }

}
