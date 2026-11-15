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

// ===============================================================
//  Metrolist Integrations:
//  1) Discord Rich Presence (DiscordPresence.kt / DiscordRpcManager.kt via NamedPipe discord-ipc-0)
//  2) Last.fm Scrobbler (ScrobbleManager.kt)
//  3) AI & Instant Lyrics Translation (OpenRouterService.kt / DeepLService.kt / Google GTX)
// ===============================================================
static class IntegrationsService
{
    // Discord Rich Presence
    public static bool DiscordRpcEnabled = true;
    public static string DiscordStatus = "Idle";
    private const string MetrolistDiscordClientId = "1447278780795064401";
    private static NamedPipeClientStream _pipe;
    private static readonly object _rpcLock = new object();
    private static bool _allowRpcUrls = true;
    private static bool _allowDisplayType = true;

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
    public static string OpenRouterApiKey = "";
    public static string OpenRouterModel = "google/gemini-2.5-flash";

    public static void UpdateDiscordPresence(Track track, bool isPlaying, double posSec)
    {
        if (!DiscordRpcEnabled)
        {
            ClearDiscordPresence();
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            lock (_rpcLock)
            {
                try
                {
                    if (!EnsureDiscordPipe()) return;
                    DrainDiscordPipe();
                    if (track == null || !isPlaying)
                    {
                        ClearDiscordInternal();
                        return;
                    }

                    string payload = BuildDiscordActivityPayload(track, posSec, _allowRpcUrls, _allowDisplayType);
                    SendDiscordFrame(1, payload);

                    // Check if Discord's local IPC rejected optional URL or status_display_type fields
                    string reply = WaitReadDiscordReply(90);
                    if (!string.IsNullOrEmpty(reply) && reply.IndexOf("\"evt\":\"ERROR\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (_allowRpcUrls)
                        {
                            _allowRpcUrls = false;
                            payload = BuildDiscordActivityPayload(track, posSec, false, _allowDisplayType);
                            SendDiscordFrame(1, payload);
                            reply = WaitReadDiscordReply(90);
                        }
                        if (!string.IsNullOrEmpty(reply) && reply.IndexOf("\"evt\":\"ERROR\"", StringComparison.OrdinalIgnoreCase) >= 0 && _allowDisplayType)
                        {
                            _allowDisplayType = false;
                            payload = BuildDiscordActivityPayload(track, posSec, false, false);
                            SendDiscordFrame(1, payload);
                            WaitReadDiscordReply(60);
                        }
                    }

                    DiscordStatus = "Connected (Showing: " + track.Title + ")";
                }
                catch
                {
                    CloseDiscordPipe();
                }
            }
        });
    }

    private static string BuildDiscordActivityPayload(Track track, double posSec, bool includeUrls, bool includeDisplayType)
    {
        long nowUnix = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
        long startUnix = nowUnix - (long)posSec;
        long endUnix = track.Dur > 0 ? (startUnix + track.Dur) : 0;

        string largeImage = track.IsOnline && !string.IsNullOrEmpty(track.VideoId)
            ? ("https://i.ytimg.com/vi/" + track.VideoId + "/hqdefault.jpg")
            : "metrolist";

        string listenUrl = null;
        if (track.IsOnline && !string.IsNullOrEmpty(track.VideoId))
            listenUrl = "https://music.youtube.com/watch?v=" + track.VideoId;
        else if (!string.IsNullOrEmpty(track.Title))
            listenUrl = "https://music.youtube.com/search?q=" + Uri.EscapeDataString((track.Title + " " + (track.ArtistShown ?? "")).Trim());

        string details = EscapeJson(track.Title ?? "Unknown Title");
        string state = EscapeJson("by " + (track.ArtistShown ?? "Unknown Artist"));

        StringBuilder sb = new StringBuilder();
        sb.Append("{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":").Append(Process.GetCurrentProcess().Id)
          .Append(",\"activity\":{\"type\":2");
        if (includeDisplayType)
            sb.Append(",\"status_display_type\":2"); // 2 = Details (shows "Listening to <Song Title>")
        sb.Append(",\"details\":\"").Append(details).Append("\"");
        if (includeUrls && !string.IsNullOrEmpty(listenUrl))
            sb.Append(",\"details_url\":\"").Append(EscapeJson(listenUrl)).Append("\"");
        sb.Append(",\"state\":\"").Append(state).Append("\"");

        if (endUnix > startUnix)
            sb.Append(",\"timestamps\":{\"start\":").Append(startUnix).Append(",\"end\":").Append(endUnix).Append("}");

        sb.Append(",\"assets\":{\"large_image\":\"").Append(EscapeJson(largeImage)).Append("\"");
        if (includeUrls && !string.IsNullOrEmpty(listenUrl))
            sb.Append(",\"large_url\":\"").Append(EscapeJson(listenUrl)).Append("\"");
        sb.Append("}");

        if (!string.IsNullOrEmpty(listenUrl))
        {
            sb.Append(",\"buttons\":[{\"label\":\"Listen on YouTube Music\",\"url\":\"")
              .Append(EscapeJson(listenUrl)).Append("\"}]");
        }

        sb.Append("}},\"nonce\":\"").Append(Guid.NewGuid().ToString()).Append("\"}");
        return sb.ToString();
    }

    public static void ClearDiscordPresence()
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            lock (_rpcLock)
            {
                try { ClearDiscordInternal(); } catch { }
            }
        });
    }

    private static void ClearDiscordInternal()
    {
        if (_pipe == null || !_pipe.IsConnected) return;
        string json = "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + Process.GetCurrentProcess().Id + ",\"activity\":null},\"nonce\":\"" + Guid.NewGuid().ToString() + "\"}";
        SendDiscordFrame(1, json);
        DiscordStatus = "Connected (Idle)";
    }

    private static bool EnsureDiscordPipe()
    {
        if (_pipe != null && _pipe.IsConnected) return true;
        CloseDiscordPipe();
        for (int i = 0; i < 4; i++)
        {
            try
            {
                NamedPipeClientStream p = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.None);
                p.Connect(250);
                _pipe = p;
                string handshake = "{\"v\":1,\"client_id\":\"" + MetrolistDiscordClientId + "\"}";
                SendDiscordFrame(0, handshake);
                WaitReadDiscordReply(120);
                DiscordStatus = "Connected";
                return true;
            }
            catch { }
        }
        DiscordStatus = "Discord not running";
        return false;
    }

    private static void DrainDiscordPipe()
    {
        try
        {
            while (_pipe != null && _pipe.IsConnected)
            {
                uint avail;
                if (!PeekNamedPipe(_pipe.SafePipeHandle, IntPtr.Zero, 0, IntPtr.Zero, out avail, IntPtr.Zero) || avail < 8)
                    break;
                if (ReadDiscordFrame() == null) break;
            }
        }
        catch { }
    }

    private static string WaitReadDiscordReply(int maxWaitMs)
    {
        try
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(maxWaitMs);
            while (_pipe != null && _pipe.IsConnected && DateTime.UtcNow < deadline)
            {
                uint avail;
                if (PeekNamedPipe(_pipe.SafePipeHandle, IntPtr.Zero, 0, IntPtr.Zero, out avail, IntPtr.Zero) && avail >= 8)
                    return ReadDiscordFrame();
                Thread.Sleep(15);
            }
        }
        catch { }
        return null;
    }

    private static string ReadDiscordFrame()
    {
        if (_pipe == null || !_pipe.IsConnected) return null;
        byte[] header = new byte[8];
        int r = 0;
        while (r < 8)
        {
            int n = _pipe.Read(header, r, 8 - r);
            if (n <= 0) return null;
            r += n;
        }
        int len = BitConverter.ToInt32(header, 4);
        if (len <= 0 || len > 1024 * 1024) return "";
        byte[] payload = new byte[len];
        int p = 0;
        while (p < len)
        {
            int n = _pipe.Read(payload, p, len - p);
            if (n <= 0) break;
            p += n;
        }
        return Encoding.UTF8.GetString(payload, 0, p);
    }

    private static void SendDiscordFrame(int op, string json)
    {
        if (_pipe == null || !_pipe.IsConnected) return;
        byte[] payload = Encoding.UTF8.GetBytes(json);
        byte[] header = new byte[8];
        Array.Copy(BitConverter.GetBytes(op), 0, header, 0, 4);
        Array.Copy(BitConverter.GetBytes(payload.Length), 0, header, 4, 4);
        _pipe.Write(header, 0, 8);
        _pipe.Write(payload, 0, payload.Length);
        _pipe.Flush();
    }

    private static void CloseDiscordPipe()
    {
        try { if (_pipe != null) _pipe.Dispose(); } catch { }
        _pipe = null;
    }

    // ---- Last.fm Scrobbling (1:1 with ScrobbleManager.kt) ----
    public static void ScrobbleTrack(Track t)
    {
        if (!LastFmEnabled || t == null || string.IsNullOrEmpty(LastFmApiKey) || string.IsNullOrEmpty(LastFmSharedSecret) || string.IsNullOrEmpty(LastFmSessionKey))
            return;

        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                string ts = ((long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds).ToString();
                SortedDictionary<string, string> p = new SortedDictionary<string, string>(StringComparer.Ordinal);
                p["api_key"] = LastFmApiKey;
                p["artist"] = t.ArtistShown ?? "";
                p["method"] = "track.scrobble";
                p["sk"] = LastFmSessionKey;
                p["timestamp"] = ts;
                p["track"] = t.Title ?? "";

                StringBuilder sigRaw = new StringBuilder();
                StringBuilder postBody = new StringBuilder();
                foreach (KeyValuePair<string, string> kv in p)
                {
                    sigRaw.Append(kv.Key).Append(kv.Value);
                    if (postBody.Length > 0) postBody.Append('&');
                    postBody.Append(Uri.EscapeDataString(kv.Key)).Append('=').Append(Uri.EscapeDataString(kv.Value));
                }
                sigRaw.Append(LastFmSharedSecret);

                string apiSig;
                using (MD5 md5 = MD5.Create())
                {
                    byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(sigRaw.ToString()));
                    StringBuilder hs = new StringBuilder();
                    foreach (byte b in h) hs.Append(b.ToString("x2"));
                    apiSig = hs.ToString();
                }
                postBody.Append("&api_sig=").Append(apiSig).Append("&format=json");

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://ws.audioscrobbler.com/2.0/");
                req.Method = "POST";
                req.ContentType = "application/x-www-form-urlencoded";
                req.Timeout = 7000;
                byte[] bytes = Encoding.UTF8.GetBytes(postBody.ToString());
                req.ContentLength = bytes.Length;
                using (Stream s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
                using (WebResponse r = req.GetResponse()) { }
            }
            catch { }
        });
    }

    // ---- Lyrics Translation (Google GTX + OpenRouter AI support) ----
    public static void TranslateLyricsAsync(List<LyricLine> lines, string targetLang, Action onUpdated)
    {
        if (lines == null || lines.Count == 0) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                StringBuilder batch = new StringBuilder();
                List<int> indices = new List<int>();
                for (int i = 0; i < lines.Count; i++)
                {
                    string txt = (lines[i].Text ?? "").Trim();
                    if (txt.Length == 0 || txt == "\u266A") continue;
                    indices.Add(i);
                    batch.Append(txt.Replace("\n", " ")).Append('\n');
                    if (indices.Count >= 25 || i == lines.Count - 1)
                    {
                        TranslateBatch(lines, indices, batch.ToString(), targetLang);
                        indices.Clear();
                        batch.Length = 0;
                        if (onUpdated != null) onUpdated();
                    }
                }
                if (indices.Count > 0)
                {
                    TranslateBatch(lines, indices, batch.ToString(), targetLang);
                    if (onUpdated != null) onUpdated();
                }
            }
            catch { }
        });
    }

    private static void TranslateBatch(List<LyricLine> lines, List<int> indices, string joinedText, string targetLang)
    {
        try
        {
            string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=" +
                         Uri.EscapeDataString(targetLang) + "&dt=t&q=" + Uri.EscapeDataString(joinedText);
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
            rq.Timeout = 8000;
            string body;
            using (WebResponse rs = rq.GetResponse())
            using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                body = sr.ReadToEnd();

            JavaScriptSerializer js = new JavaScriptSerializer();
            IList root = js.DeserializeObject(body) as IList;
            if (root == null || root.Count == 0) return;
            IList segs = root[0] as IList;
            if (segs == null) return;

            StringBuilder fullTranslated = new StringBuilder();
            foreach (object o in segs)
            {
                IList sa = o as IList;
                if (sa != null && sa.Count > 0 && sa[0] is string)
                    fullTranslated.Append((string)sa[0]);
            }

            string[] transLines = fullTranslated.ToString().Replace("\r", "").Split('\n');
            for (int k = 0; k < indices.Count && k < transLines.Length; k++)
            {
                string tr = transLines[k].Trim();
                int idx = indices[k];
                if (!string.IsNullOrEmpty(tr) && !string.Equals(tr, lines[idx].Text.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    lines[idx].Trans = tr;
                }
            }
        }
        catch { }
    }

    private static string EscapeJson(string s)
    {
        if (s == null) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
    }
}

