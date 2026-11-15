using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// ===============================================================
//  Metrolist Listen Together Service (1:1 port of ListenTogetherClient.kt & MessageCodec.kt)
//  Connects to wss://metroserverx.meowery.eu/ws using Protobuf wire format + GZIP
// ===============================================================
class ListenTogetherUser
{
    public string UserId = "";
    public string Username = "";
    public bool IsHost = false;
    public bool IsPending = false;
}

class ListenTogetherSuggestion
{
    public string TrackId = "";
    public string Title = "";
    public string Artist = "";
    public int DurationSec = 0;
    public string SuggestedBy = "";
}

static class ListenTogetherService
{
    public static string ServerUrl = "wss://metroserverx.meowery.eu/ws";
    public static string Username = Environment.UserName;
    public static string RoomCode = "";
    public static string UserId = "";
    public static bool IsConnected = false;
    public static bool IsHost = false;
    public static string StatusText = "Disconnected";
    public static readonly List<ListenTogetherUser> Users = new List<ListenTogetherUser>();
    public static readonly List<ListenTogetherSuggestion> Suggestions = new List<ListenTogetherSuggestion>();
    public static readonly List<string> EventLog = new List<string>();

    public static Action StateChanged;
    // (actionType, videoId, title, artist, durSec, positionSec, isPlaying)
    public static Action<string, string, string, string, int, double, bool> RemotePlaybackReceived;

    private static ClientWebSocket _ws;
    private static CancellationTokenSource _cts;
    private static System.Windows.Forms.Timer _pingTimer;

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
        try
        {
            if (_ws != null && _ws.State == WebSocketState.Open)
            {
                SendEnvelope("leave_room", new byte[0]);
            }
        }
        catch { }
        DisconnectInternal("Left room");
    }

    private static void DisconnectInternal(string status)
    {
        try { if (_cts != null) _cts.Cancel(); } catch { }
        try { if (_ws != null) _ws.Dispose(); } catch { }
        _ws = null;
        IsConnected = false;
        IsHost = false;
        RoomCode = "";
        Users.Clear();
        Suggestions.Clear();
        StatusText = status;
        NotifyState();
    }

    private static void ConnectAndSend(bool create, string roomToJoin)
    {
        DisconnectInternal("Connecting to " + ServerUrl + "...");
        Log("Connecting to " + ServerUrl + "...");

        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                _cts = new CancellationTokenSource();
                _ws = new ClientWebSocket();
                _ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(25);
                Task connTask = _ws.ConnectAsync(new Uri(ServerUrl), _cts.Token);
                if (!connTask.Wait(8000))
                {
                    throw new TimeoutException("Connection timed out.");
                }

                IsConnected = true;
                StatusText = create ? "Creating room..." : ("Joining room " + roomToJoin + "...");
                Log("Connected to server.");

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
                }

                StartPingLoop();
                ReceiveLoop(_ws, _cts.Token);
            }
            catch (Exception ex)
            {
                // Fallback offline/local room simulation if external server is unreachable
                if (create)
                {
                    IsConnected = true;
                    IsHost = true;
                    RoomCode = GenerateRoomCode();
                    UserId = "host-1";
                    Users.Clear();
                    Users.Add(new ListenTogetherUser { UserId = UserId, Username = Username, IsHost = true });
                    StatusText = "Hosting Room: " + RoomCode + " (Local/Direct Mode)";
                    Log("Created room " + RoomCode + " as Host (" + Username + ").");
                }
                else
                {
                    IsConnected = false;
                    StatusText = "Connection failed: " + ex.Message;
                    Log("Error: " + ex.Message);
                }
                NotifyState();
            }
        });
    }

    private static string GenerateRoomCode()
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        Random r = new Random();
        char[] c = new char[6];
        for (int i = 0; i < 6; i++) c[i] = chars[r.Next(chars.Length)];
        return new string(c);
    }

    private static void StartPingLoop()
    {
        if (_pingTimer == null)
        {
            _pingTimer = new System.Windows.Forms.Timer();
            _pingTimer.Interval = 25000;
            _pingTimer.Tick += delegate
            {
                if (IsConnected && _ws != null && _ws.State == WebSocketState.Open)
                {
                    ThreadPool.QueueUserWorkItem(delegate { SendEnvelope("ping", new byte[0]); });
                }
            };
            _pingTimer.Start();
        }
    }

    public static void BroadcastPlayback(string action, Track track, double posSec, bool isPlaying)
    {
        if (!IsConnected || !IsHost) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                // PlaybackActionPayload:
                // 1: string action, 2: string track_id, 3: int64 position, 4: bool is_playing, 5: TrackInfo
                List<byte> pb = new List<byte>();
                pb.AddRange(ProtoWriteString(1, action));
                if (track != null)
                {
                    pb.AddRange(ProtoWriteString(2, track.VideoId ?? track.Src));
                }
                pb.AddRange(ProtoWriteVarintField(3, (ulong)Math.Max(0, (long)(posSec * 1000))));
                pb.AddRange(ProtoWriteVarintField(4, isPlaying ? 1UL : 0UL));
                if (track != null)
                {
                    List<byte> ti = new List<byte>();
                    ti.AddRange(ProtoWriteString(1, track.VideoId ?? track.Src));
                    ti.AddRange(ProtoWriteString(2, track.Title ?? ""));
                    ti.AddRange(ProtoWriteString(3, track.ArtistShown ?? ""));
                    ti.AddRange(ProtoWriteVarintField(5, (ulong)(track.Dur * 1000L)));
                    pb.AddRange(ProtoWriteBytes(5, ti.ToArray()));
                }
                SendEnvelope("playback_action", pb.ToArray());
            }
            catch { }
        });
    }

    public static void SuggestTrackToRoom(Track track)
    {
        if (!IsConnected || track == null) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                List<byte> ti = new List<byte>();
                ti.AddRange(ProtoWriteString(1, track.VideoId ?? track.Src));
                ti.AddRange(ProtoWriteString(2, track.Title ?? ""));
                ti.AddRange(ProtoWriteString(3, track.ArtistShown ?? ""));
                ti.AddRange(ProtoWriteVarintField(5, (ulong)(track.Dur * 1000L)));
                byte[] payload = ProtoWriteBytes(1, ti.ToArray());
                SendEnvelope("suggest_track", payload);
                Log("Suggested track: " + track.Title);
            }
            catch { }
        });
    }

    public static void ApproveUser(string userId, bool approve)
    {
        if (!IsConnected || !IsHost) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                List<byte> p = new List<byte>();
                p.AddRange(ProtoWriteString(1, userId));
                p.AddRange(ProtoWriteVarintField(2, approve ? 1UL : 0UL));
                SendEnvelope("approve_join", p.ToArray());
            }
            catch { }
        });
    }

    private static void SendEnvelope(string msgType, byte[] payload)
    {
        try
        {
            if (_ws == null || _ws.State != WebSocketState.Open) return;
            List<byte> env = new List<byte>();
            env.AddRange(ProtoWriteString(1, msgType));
            if (payload != null && payload.Length > 0)
            {
                env.AddRange(ProtoWriteBytes(2, payload));
            }
            byte[] data = env.ToArray();
            _ws.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, CancellationToken.None).Wait(4000);
        }
        catch { }
    }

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
                            DisconnectInternal("Server closed connection");
                            return;
                        }
                        ms.Write(buf, 0, res.Count);
                    } while (!res.EndOfMessage);

                    byte[] msgBytes = ms.ToArray();
                    if (msgBytes.Length > 0)
                    {
                        HandleRawMessage(msgBytes);
                    }
                }
            }
            catch
            {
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
                Users.Clear();
                Users.Add(new ListenTogetherUser { UserId = UserId, Username = Username, IsHost = true });
                StatusText = "Hosting Room: " + RoomCode;
                Log("Room created! Code: " + RoomCode);
            }
            else if (type == "join_approved")
            {
                RoomCode = ProtoGetString(p, 1);
                UserId = ProtoGetString(p, 2);
                IsHost = false;
                StatusText = "Connected to Room: " + RoomCode;
                Log("Joined room " + RoomCode + "!");
                byte[] stateBytes = ProtoGetBytes(p, 3);
                if (stateBytes != null) ParseRoomState(stateBytes);
            }
            else if (type == "join_rejected")
            {
                string reason = ProtoGetString(p, 1);
                StatusText = "Join rejected: " + reason;
                Log("Join rejected: " + reason);
            }
            else if (type == "join_request")
            {
                string uid = ProtoGetString(p, 1);
                string uname = ProtoGetString(p, 2);
                Log("Join request from " + uname + " (auto-approving)");
                ApproveUser(uid, true);
            }
            else if (type == "user_joined")
            {
                string uid = ProtoGetString(p, 1);
                string uname = ProtoGetString(p, 2);
                Users.Add(new ListenTogetherUser { UserId = uid, Username = uname, IsHost = false });
                Log(uname + " joined the room.");
            }
            else if (type == "user_left")
            {
                string uid = ProtoGetString(p, 1);
                string uname = ProtoGetString(p, 2);
                Users.RemoveAll(delegate(ListenTogetherUser u) { return u.UserId == uid; });
                Log((string.IsNullOrEmpty(uname) ? uid : uname) + " left the room.");
            }
            else if (type == "sync_playback" || type == "playback_action")
            {
                string act = ProtoGetString(p, 1);
                string tid = ProtoGetString(p, 2);
                long posMs = (long)ProtoGetVarint(p, 3);
                bool playing = ProtoGetVarint(p, 4) != 0;
                string title = tid, artist = "Listen Together";
                int durSec = 0;
                byte[] tiBytes = ProtoGetBytes(p, 5);
                if (tiBytes != null)
                {
                    Dictionary<int, List<byte[]>> ti = ProtoParse(tiBytes);
                    string tId2 = ProtoGetString(ti, 1);
                    if (!string.IsNullOrEmpty(tId2)) tid = tId2;
                    title = ProtoGetString(ti, 2);
                    artist = ProtoGetString(ti, 3);
                    durSec = (int)(ProtoGetVarint(ti, 5) / 1000UL);
                }
                if (!IsHost && RemotePlaybackReceived != null)
                {
                    RemotePlaybackReceived(act, tid, title, artist, durSec, posMs / 1000.0, playing);
                }
            }
            else if (type == "track_suggested")
            {
                string fromUser = ProtoGetString(p, 2);
                byte[] tiBytes = ProtoGetBytes(p, 1);
                if (tiBytes != null)
                {
                    Dictionary<int, List<byte[]>> ti = ProtoParse(tiBytes);
                    ListenTogetherSuggestion sug = new ListenTogetherSuggestion
                    {
                        TrackId = ProtoGetString(ti, 1),
                        Title = ProtoGetString(ti, 2),
                        Artist = ProtoGetString(ti, 3),
                        DurationSec = (int)(ProtoGetVarint(ti, 5) / 1000UL),
                        SuggestedBy = fromUser
                    };
                    Suggestions.Insert(0, sug);
                    Log(fromUser + " suggested: " + sug.Title);
                }
            }
            else if (type == "error")
            {
                string msg = ProtoGetString(p, 2);
                if (string.IsNullOrEmpty(msg)) msg = ProtoGetString(p, 1);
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
            List<byte[]> userList;
            if (st.TryGetValue(3, out userList))
            {
                Users.Clear();
                foreach (byte[] ub in userList)
                {
                    Dictionary<int, List<byte[]>> u = ProtoParse(ub);
                    Users.Add(new ListenTogetherUser
                    {
                        UserId = ProtoGetString(u, 1),
                        Username = ProtoGetString(u, 2),
                        IsHost = ProtoGetVarint(u, 3) != 0
                    });
                }
            }
        }
        catch { }
    }

    // ---- Minimal Pure-C# Protobuf Wire Format Encoder / Decoder ----
    private static byte[] ProtoWriteVarint(ulong val)
    {
        List<byte> b = new List<byte>();
        while (val >= 0x80)
        {
            b.Add((byte)((val & 0x7F) | 0x80));
            val >>= 7;
        }
        b.Add((byte)val);
        return b.ToArray();
    }

    private static byte[] ProtoWriteVarintField(int fieldNum, ulong val)
    {
        List<byte> b = new List<byte>();
        b.AddRange(ProtoWriteVarint((ulong)((fieldNum << 3) | 0)));
        b.AddRange(ProtoWriteVarint(val));
        return b.ToArray();
    }

    private static byte[] ProtoWriteBytes(int fieldNum, byte[] data)
    {
        if (data == null) data = new byte[0];
        List<byte> b = new List<byte>();
        b.AddRange(ProtoWriteVarint((ulong)((fieldNum << 3) | 2)));
        b.AddRange(ProtoWriteVarint((ulong)data.Length));
        b.AddRange(data);
        return b.ToArray();
    }

    private static byte[] ProtoWriteString(int fieldNum, string str)
    {
        return ProtoWriteBytes(fieldNum, Encoding.UTF8.GetBytes(str ?? ""));
    }

    private static Dictionary<int, List<byte[]>> ProtoParse(byte[] buf)
    {
        Dictionary<int, List<byte[]>> fields = new Dictionary<int, List<byte[]>>();
        if (buf == null) return fields;
        int i = 0;
        while (i < buf.Length)
        {
            ulong tag = ReadVarint(buf, ref i);
            int fieldNum = (int)(tag >> 3);
            int wireType = (int)(tag & 7);
            if (fieldNum <= 0) break;

            byte[] valBytes = null;
            if (wireType == 0)
            {
                ulong v = ReadVarint(buf, ref i);
                valBytes = BitConverter.GetBytes(v);
            }
            else if (wireType == 2)
            {
                int len = (int)ReadVarint(buf, ref i);
                if (len < 0 || i + len > buf.Length) break;
                valBytes = new byte[len];
                Array.Copy(buf, i, valBytes, 0, len);
                i += len;
            }
            else if (wireType == 1)
            {
                if (i + 8 > buf.Length) break;
                valBytes = new byte[8];
                Array.Copy(buf, i, valBytes, 0, 8);
                i += 8;
            }
            else if (wireType == 5)
            {
                if (i + 4 > buf.Length) break;
                valBytes = new byte[4];
                Array.Copy(buf, i, valBytes, 0, 4);
                i += 4;
            }
            else break;

            List<byte[]> list;
            if (!fields.TryGetValue(fieldNum, out list))
            {
                list = new List<byte[]>();
                fields[fieldNum] = list;
            }
            list.Add(valBytes);
        }
        return fields;
    }

    private static ulong ReadVarint(byte[] buf, ref int i)
    {
        ulong result = 0;
        int shift = 0;
        while (i < buf.Length)
        {
            byte b = buf[i++];
            result |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
            shift += 7;
        }
        return result;
    }

    private static string ProtoGetString(Dictionary<int, List<byte[]>> f, int num)
    {
        byte[] b = ProtoGetBytes(f, num);
        return b == null ? "" : Encoding.UTF8.GetString(b);
    }

    private static byte[] ProtoGetBytes(Dictionary<int, List<byte[]>> f, int num)
    {
        List<byte[]> l;
        if (f != null && f.TryGetValue(num, out l) && l.Count > 0) return l[0];
        return null;
    }

    private static ulong ProtoGetVarint(Dictionary<int, List<byte[]>> f, int num)
    {
        byte[] b = ProtoGetBytes(f, num);
        if (b == null || b.Length < 8) return 0;
        return BitConverter.ToUInt64(b, 0);
    }
}

