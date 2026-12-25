using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

// ===============================================================
//  Metrolist Integrations:
//  1) Discord Rich Presence (DiscordPresence.kt / DiscordRpcManager.kt via NamedPipe discord-ipc-0)
//  2) Last.fm Scrobbler (ScrobbleManager.kt)
//  3) AI & Instant Lyrics Translation (OpenRouterService.kt / DeepLService.kt / Google GTX)
// ===============================================================
static partial class IntegrationsService
{
    public class DiscordJoinInfo
    {
        public string VideoId = "";
        public long SyncSec = 0;
        public bool IsPlaying = true;
        public int DurSec = 0;
        public string RoomCode = "";
    }

    // Discord Rich Presence
    public static bool DiscordRpcEnabled = true;
    public static string DiscordStatus = "Idle";
    public static Action<string> DiscordJoinRequested;
    public static bool NeedsDiscordReconnect { get { return DiscordRpcEnabled && !_pipeConnected; } }
    private const string MetrolistDiscordClientId = "1447278780795064401";
    private const string DiscordPlayIconUrl = "https://cdn.rcd.gg/PreMiD/resources/play.png";
    private const string DiscordPauseIconUrl = "https://cdn.rcd.gg/PreMiD/resources/pause.png";
    private const string DiscordFallbackIconUrl = "https://raw.githubusercontent.com/MetrolistGroup/Metrolist/main/fastlane/metadata/android/en-US/images/icon.png";
    private static readonly long _sessionStartUnix = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
    private static NamedPipeClientStream _pipe;
    private static volatile bool _pipeConnected = false;
    private static readonly object _rpcLock = new object();
    private static readonly object _rpcQueueLock = new object();
    private static readonly object _rpcArtLock = new object();
    private static PendingRpcState _pendingRpc;
    private static PendingRpcState _lastSentRpc;
    private static bool _rpcWorkerRunning = false;
    private static bool _rpcCapsSettled = false;
    private static readonly Dictionary<string, string> _rpcArtCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> _rpcArtPending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static bool _allowRpcUrls = true;
    private static bool _allowDisplayType = true;
    private static bool _allowPartyPrivacy = true;
    private static bool _allowRpcSecrets = true;
    private static bool _ipcReaderRunning = false;
    private static volatile bool _rpcShuttingDown = false;
    private static string _lastJoinSecret = "";
    private static DateTime _lastJoinAt = DateTime.MinValue;

    private class PendingRpcState
    {
        public Track Track;
        public bool IsPlaying;
        public double PosSec;
        public string BrowseActivity;
        public string RoomCode;
        public int RoomUsers;
        public bool Clear;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool PeekNamedPipe(Microsoft.Win32.SafeHandles.SafePipeHandle hNamedPipe,
        IntPtr lpBuffer, uint nBufferSize, IntPtr lpBytesRead, out uint lpTotalBytesAvail, IntPtr lpBytesLeftThisMessage);

    // Last.fm Scrobbling
    public static bool LastFmEnabled = false;
    public static string LastFmApiKey = "";
    public static string LastFmSharedSecret = "";
    public static string LastFmSessionKey = "";

    // Lyrics Translation
    public static bool TranslateLyricsEnabled = false;
    public static string TranslateTargetLang = "en";
    public static bool AiTranslateEnabled = false;
    public static string AiApiUrl = "https://openrouter.ai/api/v1/chat/completions";
    public static string OpenRouterApiKey = "";
    public static string OpenRouterModel = "google/gemini-2.5-flash";
    public static bool HasAiToken { get { return !string.IsNullOrWhiteSpace(OpenRouterApiKey); } }

    public static void RegisterProtocolHandlers(string exePath)
    {
        if (string.IsNullOrEmpty(exePath)) return;
        try
        {
            string cmd = "\"" + exePath + "\" \"%1\"";
            RegisterSingleProtocol("discord-" + MetrolistDiscordClientId, "URL:Run Metrolist protocol", cmd);
            RegisterSingleProtocol("metrolist", "URL:Metrolist protocol", cmd);
        }
        catch { }
    }

    private static void RegisterSingleProtocol(string scheme, string desc, string cmd)
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey("Software\\Classes\\" + scheme))
        {
            if (key == null) return;
            key.SetValue("", desc, RegistryValueKind.String);
            key.SetValue("URL Protocol", "", RegistryValueKind.String);
            using (RegistryKey cmdKey = key.CreateSubKey("shell\\open\\command"))
            {
                if (cmdKey != null) cmdKey.SetValue("", cmd, RegistryValueKind.String);
            }
        }
    }

    public static void UnregisterProtocolHandlers()
    {
        string[] schemes = new string[]
        {
            "discord-" + MetrolistDiscordClientId,
            "metrolist"
        };
        for (int i = 0; i < schemes.Length; i++)
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree("Software\\Classes\\" + schemes[i], false);
            }
            catch { }
        }
    }

    static string StartupRegValueName()
    {
        return BuildInfo.IsDev ? "MetrolistDesktopDev" : "MetrolistDesktop";
    }

    public static bool IsStartWithWindowsEnabled()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", false))
            {
                if (key == null) return false;
                string val = key.GetValue(StartupRegValueName()) as string;
                return !string.IsNullOrWhiteSpace(val);
            }
        }
        catch
        {
            return false;
        }
    }

    public static bool SetStartWithWindows(bool enable, string exePath, bool startMinimized)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
            {
                if (key == null) return false;
                string name = StartupRegValueName();
                if (!enable)
                {
                    key.DeleteValue(name, false);
                    return true;
                }
                if (string.IsNullOrEmpty(exePath)) return false;
                string cmd = "\"" + exePath.Replace("\"", "") + "\"" + (startMinimized ? " --minimized" : "");
                key.SetValue(name, cmd, RegistryValueKind.String);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    public static DiscordJoinInfo ParseJoinPayload(string raw)
    {
        DiscordJoinInfo info = new DiscordJoinInfo();
        if (string.IsNullOrEmpty(raw)) return info;
        string s = raw.Trim();

        int qIdx = s.IndexOf('?');
        if (qIdx >= 0)
        {
            string query = s.Substring(qIdx + 1);
            int hashIdx = query.IndexOf('#');
            if (hashIdx >= 0) query = query.Substring(0, hashIdx);
            string[] parts = query.Split('&');
            for (int i = 0; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0) continue;
                string k = parts[i].Substring(0, eq);
                string v = parts[i].Substring(eq + 1);
                if (string.Equals(k, "secret", StringComparison.OrdinalIgnoreCase))
                {
                    s = Uri.UnescapeDataString(v);
                    break;
                }
            }
            if (s.IndexOf("://", StringComparison.Ordinal) >= 0)
                s = query;
        }
        else if (s.IndexOf("://", StringComparison.Ordinal) >= 0)
        {
            int schemeEnd = s.IndexOf("://", StringComparison.Ordinal) + 3;
            s = s.Substring(schemeEnd).Trim('/');
        }

        string[] pairs = s.Split('&');
        for (int i = 0; i < pairs.Length; i++)
        {
            int eq = pairs[i].IndexOf('=');
            if (eq <= 0) continue;
            string k = Uri.UnescapeDataString(pairs[i].Substring(0, eq));
            string v = Uri.UnescapeDataString(pairs[i].Substring(eq + 1));
            if (k == "v") info.VideoId = v;
            else if (k == "s") { long n; if (long.TryParse(v, out n)) info.SyncSec = n; }
            else if (k == "p") { info.IsPlaying = (v != "0" && !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)); }
            else if (k == "d") { int n; if (int.TryParse(v, out n)) info.DurSec = Math.Max(0, n); }
            else if (k == "r") { info.RoomCode = v; }
        }
        return info;
    }

    public static void UpdateDiscordPresence(Track track, bool isPlaying, double posSec, string browseActivity, string listenTogetherRoomCode, int listenTogetherUsers)
    {
        if (!DiscordRpcEnabled)
        {
            ClearDiscordPresence();
            return;
        }
        _rpcShuttingDown = false;
        EnqueueRpcState(new PendingRpcState
        {
            Track = track,
            IsPlaying = isPlaying,
            PosSec = posSec,
            BrowseActivity = browseActivity ?? "Browsing songs",
            RoomCode = listenTogetherRoomCode ?? "",
            RoomUsers = listenTogetherUsers,
            Clear = false
        });
    }

    private static void EnqueueRpcState(PendingRpcState state)
    {
        lock (_rpcQueueLock)
        {
            _pendingRpc = state;
            if (_rpcWorkerRunning) return;
            _rpcWorkerRunning = true;
        }
        ThreadPool.QueueUserWorkItem(delegate { RunRpcWorker(); });
    }

    private static void RunRpcWorker()
    {
        while (true)
        {
            PendingRpcState next = null;
            lock (_rpcQueueLock)
            {
                next = _pendingRpc;
                _pendingRpc = null;
                if (next == null || _rpcShuttingDown)
                {
                    _rpcWorkerRunning = false;
                    return;
                }
            }

            List<string> deferredFrames = new List<string>();
            lock (_rpcLock)
            {
                try
                {
                    if (_rpcShuttingDown) continue;
                    if (next.Clear)
                    {
                        ClearDiscordInternal();
                        continue;
                    }
                    if (!EnsureDiscordPipe(deferredFrames)) continue;
                    DrainDiscordPipe(deferredFrames);

                    _lastSentRpc = next;
                    string payload = BuildDiscordActivityPayload(
                        next.Track, next.IsPlaying, next.PosSec, next.BrowseActivity, next.RoomCode, next.RoomUsers,
                        _allowRpcUrls, _allowDisplayType, _allowPartyPrivacy, _allowRpcSecrets);
                    SendDiscordFrame(1, payload);

                    string reply = WaitReadDiscordReply(_rpcCapsSettled ? 20 : 80);
                    if (!string.IsNullOrEmpty(reply)) deferredFrames.Add(reply);
                    if (!string.IsNullOrEmpty(reply) && reply.IndexOf("\"evt\":\"ERROR\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _rpcCapsSettled = false;
                        if (_allowRpcUrls)
                        {
                            _allowRpcUrls = false;
                            payload = BuildDiscordActivityPayload(
                                next.Track, next.IsPlaying, next.PosSec, next.BrowseActivity, next.RoomCode, next.RoomUsers,
                                false, _allowDisplayType, _allowPartyPrivacy, _allowRpcSecrets);
                            SendDiscordFrame(1, payload);
                            reply = WaitReadDiscordReply(80);
                            if (!string.IsNullOrEmpty(reply)) deferredFrames.Add(reply);
                        }
                        if (!string.IsNullOrEmpty(reply) && reply.IndexOf("\"evt\":\"ERROR\"", StringComparison.OrdinalIgnoreCase) >= 0 && _allowDisplayType)
                        {
                            _allowDisplayType = false;
                            payload = BuildDiscordActivityPayload(
                                next.Track, next.IsPlaying, next.PosSec, next.BrowseActivity, next.RoomCode, next.RoomUsers,
                                _allowRpcUrls, false, _allowPartyPrivacy, _allowRpcSecrets);
                            SendDiscordFrame(1, payload);
                            reply = WaitReadDiscordReply(80);
                            if (!string.IsNullOrEmpty(reply)) deferredFrames.Add(reply);
                        }
                        if (!string.IsNullOrEmpty(reply) && reply.IndexOf("\"evt\":\"ERROR\"", StringComparison.OrdinalIgnoreCase) >= 0 && _allowPartyPrivacy)
                        {
                            _allowPartyPrivacy = false;
                            payload = BuildDiscordActivityPayload(
                                next.Track, next.IsPlaying, next.PosSec, next.BrowseActivity, next.RoomCode, next.RoomUsers,
                                _allowRpcUrls, _allowDisplayType, false, _allowRpcSecrets);
                            SendDiscordFrame(1, payload);
                            reply = WaitReadDiscordReply(80);
                            if (!string.IsNullOrEmpty(reply)) deferredFrames.Add(reply);
                        }
                        if (!string.IsNullOrEmpty(reply) && reply.IndexOf("\"evt\":\"ERROR\"", StringComparison.OrdinalIgnoreCase) >= 0 && _allowRpcSecrets)
                        {
                            _allowRpcSecrets = false;
                            payload = BuildDiscordActivityPayload(
                                next.Track, next.IsPlaying, next.PosSec, next.BrowseActivity, next.RoomCode, next.RoomUsers,
                                _allowRpcUrls, _allowDisplayType, _allowPartyPrivacy, false);
                            SendDiscordFrame(1, payload);
                            reply = WaitReadDiscordReply(60);
                            if (!string.IsNullOrEmpty(reply)) deferredFrames.Add(reply);
                        }
                    }
                    else
                    {
                        _rpcCapsSettled = true;
                    }

                    if (next.Track == null)
                        DiscordStatus = "Connected (" + (string.IsNullOrEmpty(next.BrowseActivity) ? "Idle" : next.BrowseActivity) + ")";
                    else if (!next.IsPlaying)
                        DiscordStatus = "Connected (Paused: " + next.Track.Title + ")";
                    else
                        DiscordStatus = "Connected (Playing: " + next.Track.Title + ")";
                }
                catch
                {
                    CloseDiscordPipe();
                }
            }
            DispatchIncomingFrames(deferredFrames);
        }
    }

    private static string ResolveDiscordTrackImage(Track track)
    {
        if (track == null) return DiscordFallbackIconUrl;
        string artUrl = ArtLoader.GetTrackArtUrl(track.Src);
        if (!string.IsNullOrEmpty(artUrl)) return artUrl;

        string key = !string.IsNullOrEmpty(track.Src)
            ? track.Src
            : ((track.Title ?? "") + "|" + (track.ArtistShown ?? ""));
        string cached;
        lock (_rpcArtLock)
        {
            if (_rpcArtCache.TryGetValue(key, out cached))
                return string.IsNullOrEmpty(cached) ? DiscordFallbackIconUrl : cached;
        }

        if (track.IsOnline && !string.IsNullOrEmpty(track.VideoId))
        {
            EnsureRpcTrackArtAsync(track, key, true);
            return "https://i.ytimg.com/vi/" + track.VideoId + "/mqdefault.jpg";
        }

        EnsureRpcTrackArtAsync(track, key, false);
        return DiscordFallbackIconUrl;
    }

    private static void EnsureRpcTrackArtAsync(Track track, string cacheKey, bool probeYtFirst)
    {
        if (track == null || string.IsNullOrEmpty(cacheKey)) return;
        lock (_rpcArtLock)
        {
            if (_rpcArtCache.ContainsKey(cacheKey) || _rpcArtPending.Contains(cacheKey)) return;
            _rpcArtPending.Add(cacheKey);
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            string foundUrl = "";
            try
            {
                if (probeYtFirst && !string.IsNullOrEmpty(track.VideoId))
                {
                    string ytUrl = "https://i.ytimg.com/vi/" + track.VideoId + "/mqdefault.jpg";
                    try
                    {
                        HttpWebRequest hreq = (HttpWebRequest)WebRequest.Create(ytUrl);
                        hreq.Method = "HEAD";
                        hreq.Timeout = 3000;
                        hreq.ReadWriteTimeout = 3000;
                        using (HttpWebResponse hresp = (HttpWebResponse)hreq.GetResponse())
                        {
                            if ((int)hresp.StatusCode >= 200 && (int)hresp.StatusCode < 300)
                                foundUrl = ytUrl;
                        }
                    }
                    catch { }
                }

                if (string.IsNullOrEmpty(foundUrl))
                {
                    string title = (track.Title ?? "").Trim();
                    string artist = (track.ArtistShown ?? "").Trim();
                    if (string.Equals(artist, "Unknown Artist", StringComparison.OrdinalIgnoreCase)) artist = "";
                    string q = (title + " " + artist).Trim();
                    if (!string.IsNullOrEmpty(q))
                    {
                        string itunesUrl = "https://itunes.apple.com/search?media=music&entity=song&limit=1&term=" + Uri.EscapeDataString(q);
                        HttpWebRequest ireq = (HttpWebRequest)WebRequest.Create(itunesUrl);
                        ireq.Timeout = 4000;
                        ireq.ReadWriteTimeout = 4000;
                        ireq.UserAgent = "MetrolistDesktop/1.0";
                        using (HttpWebResponse iresp = (HttpWebResponse)ireq.GetResponse())
                        using (StreamReader sr = new StreamReader(iresp.GetResponseStream(), Encoding.UTF8))
                        {
                            string json = sr.ReadToEnd();
                            JavaScriptSerializer js = new JavaScriptSerializer();
                            Dictionary<string, object> root = js.DeserializeObject(json) as Dictionary<string, object>;
                            object resObj;
                            if (root != null && root.TryGetValue("results", out resObj))
                            {
                                object[] arr = resObj as object[];
                                if (arr == null && resObj is ArrayList) arr = ((ArrayList)resObj).ToArray();
                                if (arr != null && arr.Length > 0)
                                {
                                    Dictionary<string, object> item = arr[0] as Dictionary<string, object>;
                                    object artObj;
                                    if (item != null && item.TryGetValue("artworkUrl100", out artObj))
                                    {
                                        string u = Convert.ToString(artObj) ?? "";
                                        if (!string.IsNullOrEmpty(u))
                                        {
                                            string hi = u.Replace("100x100bb", "512x512bb");
                                            foundUrl = (hi.Length <= 256) ? hi : (u.Length <= 256 ? u : "");
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            finally
            {
                lock (_rpcArtLock)
                {
                    if (!_rpcArtCache.ContainsKey(cacheKey) && _rpcArtCache.Count >= 500)
                        _rpcArtCache.Clear();
                    _rpcArtCache[cacheKey] = foundUrl ?? "";
                    _rpcArtPending.Remove(cacheKey);
                }
            }

            if (!string.IsNullOrEmpty(foundUrl))
            {
                if (!string.IsNullOrEmpty(track.Src))
                    ArtLoader.RegisterTrackThumb(track.Src, foundUrl);
                PendingRpcState last = _lastSentRpc;
                if (last != null && !last.Clear && last.Track == track && DiscordRpcEnabled && !_rpcShuttingDown)
                {
                    EnqueueRpcState(new PendingRpcState
                    {
                        Track = last.Track,
                        IsPlaying = last.IsPlaying,
                        PosSec = last.PosSec,
                        BrowseActivity = last.BrowseActivity,
                        RoomCode = last.RoomCode,
                        RoomUsers = last.RoomUsers,
                        Clear = false
                    });
                }
            }
        });
    }

    private static string ResolvePrimaryChannelId(Track track)
    {
        if (track == null) return null;
        if (!string.IsNullOrEmpty(track.ChannelId) && track.ChannelId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
            return track.ChannelId;
        if (track.Artists != null)
        {
            for (int i = 0; i < track.Artists.Count; i++)
            {
                string cid = track.Artists[i].Value;
                if (!string.IsNullOrEmpty(cid) && cid.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
                    return cid;
            }
        }
        return null;
    }

    private static string EnsureDiscordMinLen(string text)
    {
        if (!string.IsNullOrEmpty(text) && text.Length == 1)
            return text + "\u200B";
        return text;
    }

    private static string BuildDiscordActivityPayload(
        Track track,
        bool isPlaying,
        double posSec,
        string browseActivity,
        string listenTogetherRoomCode,
        int listenTogetherUsers,
        bool includeUrls,
        bool includeDisplayType,
        bool includePartyPrivacy,
        bool includeSecrets)
    {
        long nowUnix = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
        long startUnix = nowUnix - Math.Max(0L, (long)Math.Round(posSec));
        long endUnix = (track != null && track.Dur > 0) ? (startUnix + track.Dur) : 0;

        bool inRoom = !string.IsNullOrEmpty(listenTogetherRoomCode);
        int partyCur = inRoom ? Math.Max(1, listenTogetherUsers) : 1;

        string joinSecret = null;
        if (inRoom && includeSecrets)
        {
            if (track != null && track.IsOnline && !string.IsNullOrEmpty(track.VideoId))
            {
                long syncVal = isPlaying ? startUnix : Math.Max(0L, (long)Math.Round(posSec));
                joinSecret = "v=" + track.VideoId + "&s=" + syncVal + "&p=" + (isPlaying ? "1" : "0") + "&d=" + Math.Max(0, track.Dur) + "&r=" + listenTogetherRoomCode;
            }
            else
            {
                joinSecret = "r=" + listenTogetherRoomCode;
            }
            if (!string.IsNullOrEmpty(joinSecret) && joinSecret.Length > 128)
                joinSecret = "r=" + listenTogetherRoomCode;
        }
        bool useJoinActivity = !string.IsNullOrEmpty(joinSecret);
        int activityType = useJoinActivity ? 0 : 2;

        string details;
        string state;
        string largeImage;
        string largeText = null;
        string smallImage = null;
        string smallText = null;
        string listenUrl = null;
        string button2Label = null;
        string button2Url = null;
        bool useDisplayDetails = false;

        if (track == null)
        {
            details = Util.EscapeJson(EnsureDiscordMinLen(!string.IsNullOrEmpty(browseActivity) ? browseActivity : "Browsing songs"), true);
            state = Util.EscapeJson(inRoom ? "Waiting in Listen Together" : "Idle", true);
            largeImage = DiscordFallbackIconUrl;
            largeText = "Metrolist";
        }
        else
        {
            string rawArtist = track.ArtistShown;
            string artist = string.IsNullOrWhiteSpace(rawArtist) ? "Unknown Artist" : rawArtist.Trim();
            string rawTitle = track.Title;
            string title = string.IsNullOrWhiteSpace(rawTitle) ? "Unknown Title" : rawTitle.Trim();

            largeImage = ResolveDiscordTrackImage(track);

            if (track.IsOnline && !string.IsNullOrEmpty(track.VideoId))
                listenUrl = "https://music.youtube.com/watch?v=" + track.VideoId;
            else
                listenUrl = "https://music.youtube.com/search?q=" + Uri.EscapeDataString((title + " " + artist).Trim());

            details = Util.EscapeJson(EnsureDiscordMinLen(title), true);
            useDisplayDetails = !useJoinActivity && includeDisplayType;

            if (isPlaying)
            {
                state = Util.EscapeJson(EnsureDiscordMinLen(inRoom ? (artist + " \u00b7 Listen Together") : artist), true);
                smallImage = DiscordPlayIconUrl;
                smallText = "Playing";
            }
            else
            {
                state = Util.EscapeJson(EnsureDiscordMinLen(inRoom ? (artist + " \u00b7 Listen Together") : artist), true);
                smallImage = DiscordPauseIconUrl;
                smallText = "Paused";
            }

            if (!useJoinActivity)
            {
                string channelId = ResolvePrimaryChannelId(track);
                if (!string.IsNullOrEmpty(channelId))
                {
                    button2Label = "View Artist";
                    button2Url = "https://music.youtube.com/channel/" + channelId;
                }
                else if (!string.IsNullOrWhiteSpace(track.Album))
                {
                    button2Label = "View Album";
                    button2Url = "https://music.youtube.com/search?q=" + Uri.EscapeDataString((track.Album.Trim() + " " + artist).Trim());
                }
                else if (!string.Equals(artist, "Unknown Artist", StringComparison.OrdinalIgnoreCase))
                {
                    button2Label = "View Artist";
                    button2Url = "https://music.youtube.com/search?q=" + Uri.EscapeDataString(artist);
                }
            }
        }

        int pid = Process.GetCurrentProcess().Id;
        StringBuilder sb = new StringBuilder();
        sb.Append("{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":").Append(pid)
          .Append(",\"activity\":{\"type\":").Append(activityType);
        if (useDisplayDetails)
            sb.Append(",\"status_display_type\":2"); // 2 = Details (shows "Listening to <Song Title>")
        sb.Append(",\"details\":\"").Append(details).Append("\"");
        if (includeUrls && !string.IsNullOrEmpty(listenUrl))
            sb.Append(",\"details_url\":\"").Append(Util.EscapeJson(listenUrl, true)).Append("\"");
        sb.Append(",\"state\":\"").Append(state).Append("\"");

        if (track == null)
            sb.Append(",\"timestamps\":{\"start\":").Append(_sessionStartUnix).Append("}");
        else if (isPlaying && endUnix > startUnix)
            sb.Append(",\"timestamps\":{\"start\":").Append(startUnix).Append(",\"end\":").Append(endUnix).Append("}");

        sb.Append(",\"assets\":{\"large_image\":\"").Append(Util.EscapeJson(largeImage, true)).Append("\"");
        if (!string.IsNullOrEmpty(largeText))
            sb.Append(",\"large_text\":\"").Append(largeText).Append("\"");
        if (includeUrls && !string.IsNullOrEmpty(listenUrl))
            sb.Append(",\"large_url\":\"").Append(Util.EscapeJson(listenUrl, true)).Append("\"");
        if (!string.IsNullOrEmpty(smallImage))
        {
            sb.Append(",\"small_image\":\"").Append(Util.EscapeJson(smallImage, true)).Append("\"");
            if (!string.IsNullOrEmpty(smallText))
                sb.Append(",\"small_text\":\"").Append(smallText).Append("\"");
        }
        sb.Append("}");

        if (useJoinActivity)
        {
            string partyId = "ml_room_" + listenTogetherRoomCode;
            int maxParty = Math.Max(partyCur, Math.Max(2, Math.Min(16, ListenTogetherService.EffectiveMaxRoomSize)));
            sb.Append(",\"party\":{\"id\":\"").Append(Util.EscapeJson(partyId, true)).Append("\",\"size\":[")
              .Append(partyCur).Append(",").Append(maxParty).Append("]");
            if (includePartyPrivacy)
                sb.Append(",\"privacy\":1");
            sb.Append("}");
            sb.Append(",\"secrets\":{\"join\":\"").Append(Util.EscapeJson(joinSecret, true)).Append("\"}");
            sb.Append(",\"instance\":true");
        }
        else if (!string.IsNullOrEmpty(listenUrl) && listenUrl.Length <= 512)
        {
            sb.Append(",\"buttons\":[{\"label\":\"Listen Along\",\"url\":\"")
              .Append(Util.EscapeJson(listenUrl, true)).Append("\"}");
            if (!string.IsNullOrEmpty(button2Label) && !string.IsNullOrEmpty(button2Url) && button2Url.Length <= 512)
            {
                sb.Append(",{\"label\":\"").Append(Util.EscapeJson(button2Label, true)).Append("\",\"url\":\"")
                  .Append(Util.EscapeJson(button2Url, true)).Append("\"}");
            }
            sb.Append("]");
        }

        sb.Append("}},\"nonce\":\"").Append(Guid.NewGuid().ToString()).Append("\"}");
        return sb.ToString();
    }
}
