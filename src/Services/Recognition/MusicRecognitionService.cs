using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

class RecognitionMatch
{
    public string TrackId = "", Title = "", Artist = "", Album = "";
    public string CoverArtUrl = "", YouTubeVideoId = "", Genre = "", ReleaseDate = "";
    public long Timestamp;
}

// 1:1 port of recognition/MusicRecognitionService.kt & ShazamRecognitionClient.kt (Windows winmm capture)
static class MusicRecognitionService
{
    static readonly object histLock = new object();
    static readonly List<RecognitionMatch> history = new List<RecognitionMatch>();
    static readonly Random rnd = new Random();

    static readonly string[] UserAgents =
    {
        "Dalvik/2.1.0 (Linux; U; Android 13; Pixel 7 Build/TQ3A)",
        "Dalvik/2.1.0 (Linux; U; Android 12; SM-G991B Build/SP1A)",
        "Dalvik/2.1.0 (Linux; U; Android 14; Pixel 8 Build/UQ1A)"
    };
    static readonly string[] Timezones =
    {
        "Europe/London", "Europe/Paris", "America/New_York", "America/Los_Angeles", "Asia/Tokyo"
    };

    [StructLayout(LayoutKind.Sequential)]
    struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WAVEHDR
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    const uint WHDR_DONE = 0x00000001u;
    const uint WAVE_MAPPER = 0xFFFFFFFFu;

    [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr phwi, uint uDeviceID, ref WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr hwi, IntPtr pwh, int cbwh);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr hwi, IntPtr pwh, int cbwh);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr hwi);
    [DllImport("winmm.dll")] static extern int waveInStop(IntPtr hwi);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr hwi);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, int cbwh);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr hwi);

    static string HistoryPath()
    {
        string dir = Util.AppDataDir();
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        return Path.Combine(dir, "recognition_history.txt");
    }

    static string CleanField(string s)
    {
        return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    public static void LoadHistory()
    {
        lock (histLock)
        {
            history.Clear();
            try
            {
                string f = HistoryPath();
                if (!File.Exists(f)) return;
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string[] p = line.Split('\t');
                    if (p.Length < 4) continue;
                    long ts;
                    long.TryParse(p[0], out ts);
                    RecognitionMatch m = new RecognitionMatch();
                    m.Timestamp = ts;
                    m.TrackId = p[1];
                    m.Title = p[2];
                    m.Artist = p[3];
                    if (p.Length > 4) m.Album = p[4];
                    if (p.Length > 5) m.CoverArtUrl = p[5];
                    if (p.Length > 6) m.YouTubeVideoId = p[6];
                    if (p.Length > 7) m.Genre = p[7];
                    if (p.Length > 8) m.ReleaseDate = p[8];
                    history.Add(m);
                }
            }
            catch { }
        }
    }

    public static void SaveHistory()
    {
        lock (histLock)
        {
            try
            {
                List<string> lines = new List<string>(history.Count);
                for (int i = 0; i < history.Count; i++)
                {
                    RecognitionMatch m = history[i];
                    lines.Add(string.Join("\t", new string[]
                    {
                        m.Timestamp.ToString(),
                        CleanField(m.TrackId),
                        CleanField(m.Title),
                        CleanField(m.Artist),
                        CleanField(m.Album),
                        CleanField(m.CoverArtUrl),
                        CleanField(m.YouTubeVideoId),
                        CleanField(m.Genre),
                        CleanField(m.ReleaseDate)
                    }));
                }
                File.WriteAllLines(HistoryPath(), lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }
    }

    public static List<RecognitionMatch> GetHistory()
    {
        lock (histLock)
        {
            List<RecognitionMatch> res = new List<RecognitionMatch>(history);
            res.Sort(delegate(RecognitionMatch a, RecognitionMatch b) { return b.Timestamp.CompareTo(a.Timestamp); });
            return res;
        }
    }

    public static void AddHistory(RecognitionMatch m)
    {
        if (m == null || string.IsNullOrEmpty(m.Title)) return;
        lock (histLock)
        {
            for (int i = history.Count - 1; i >= 0; i--)
            {
                if ((!string.IsNullOrEmpty(m.TrackId) && string.Equals(history[i].TrackId, m.TrackId, StringComparison.OrdinalIgnoreCase)) ||
                    (string.Equals(history[i].Title, m.Title, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(history[i].Artist, m.Artist, StringComparison.OrdinalIgnoreCase)))
                {
                    history.RemoveAt(i);
                }
            }
            history.Insert(0, m);
            if (history.Count > 150) history.RemoveRange(150, history.Count - 150);
        }
        SaveHistory();
    }

    public static void RemoveHistory(RecognitionMatch m)
    {
        if (m == null) return;
        lock (histLock) { history.Remove(m); }
        SaveHistory();
    }

    public static void ClearHistory()
    {
        lock (histLock) { history.Clear(); }
        SaveHistory();
    }

    static byte[] RecordMicPcm(int maxDurationMs, Func<bool> isCancelled, Action<float> onLevel, out string err)
    {
        err = null;
        if (waveInGetNumDevs() == 0)
        {
            err = "No microphone detected on this device.";
            return null;
        }

        WAVEFORMATEX fmt = new WAVEFORMATEX();
        fmt.wFormatTag = 1; // PCM
        fmt.nChannels = 1;
        fmt.nSamplesPerSec = 16000;
        fmt.wBitsPerSample = 16;
        fmt.nBlockAlign = 2;
        fmt.nAvgBytesPerSec = 32000;
        fmt.cbSize = 0;

        IntPtr hWaveIn = IntPtr.Zero;
        int rc = waveInOpen(out hWaveIn, WAVE_MAPPER, ref fmt, IntPtr.Zero, IntPtr.Zero, 0);
        if (rc != 0 || hWaveIn == IntPtr.Zero)
        {
            err = "Microphone unavailable (error " + rc + ").";
            return null;
        }

        const int bufCount = 4;
        const int chunkBytes = 3200; // 100ms at 16kHz 16-bit mono
        int hdrSize = Marshal.SizeOf(typeof(WAVEHDR));
        byte[][] bufs = new byte[bufCount][];
        GCHandle[] dataPins = new GCHandle[bufCount];
        IntPtr[] hdrPtrs = new IntPtr[bufCount];
        bool started = false;
        MemoryStream recorded = new MemoryStream();

        try
        {
            for (int i = 0; i < bufCount; i++)
            {
                bufs[i] = new byte[chunkBytes];
                dataPins[i] = GCHandle.Alloc(bufs[i], GCHandleType.Pinned);
                hdrPtrs[i] = Marshal.AllocHGlobal(hdrSize);
                WAVEHDR hdr = new WAVEHDR();
                hdr.lpData = dataPins[i].AddrOfPinnedObject();
                hdr.dwBufferLength = (uint)chunkBytes;
                Marshal.StructureToPtr(hdr, hdrPtrs[i], false);
                waveInPrepareHeader(hWaveIn, hdrPtrs[i], hdrSize);
                waveInAddBuffer(hWaveIn, hdrPtrs[i], hdrSize);
            }

            if (waveInStart(hWaveIn) != 0)
            {
                err = "Failed to start microphone capture.";
                return null;
            }
            started = true;

            int elapsed = 0;
            float smoothLevel = 0f;
            while (elapsed < maxDurationMs)
            {
                if (isCancelled != null && isCancelled())
                    return null;

                bool gotAny = false;
                for (int i = 0; i < bufCount; i++)
                {
                    WAVEHDR hdr = (WAVEHDR)Marshal.PtrToStructure(hdrPtrs[i], typeof(WAVEHDR));
                    if ((hdr.dwFlags & WHDR_DONE) != 0)
                    {
                        gotAny = true;
                        int nBytes = (int)Math.Min((uint)chunkBytes, hdr.dwBytesRecorded);
                        if (nBytes > 0)
                        {
                            recorded.Write(bufs[i], 0, nBytes);
                            double sumSq = 0.0;
                            int samples = nBytes / 2;
                            for (int s = 0; s < samples; s++)
                            {
                                short sample = (short)((bufs[i][s * 2] & 0xff) | (bufs[i][s * 2 + 1] << 8));
                                double norm = sample / 32768.0;
                                sumSq += norm * norm;
                            }
                            float rms = samples > 0 ? (float)Math.Sqrt(sumSq / samples) : 0f;
                            float lvl = Math.Max(0f, Math.Min(1f, rms * 4.5f));
                            smoothLevel = smoothLevel * 0.55f + lvl * 0.45f;
                            if (onLevel != null) onLevel(smoothLevel);
                        }
                        hdr.dwFlags &= ~WHDR_DONE;
                        hdr.dwBytesRecorded = 0;
                        Marshal.StructureToPtr(hdr, hdrPtrs[i], false);
                        waveInAddBuffer(hWaveIn, hdrPtrs[i], hdrSize);
                    }
                }
                Thread.Sleep(gotAny ? 15 : 25);
                elapsed += gotAny ? 15 : 25;
            }
            return recorded.ToArray();
        }
        finally
        {
            if (started) { try { waveInStop(hWaveIn); } catch { } }
            try { waveInReset(hWaveIn); } catch { }
            for (int i = 0; i < bufCount; i++)
            {
                if (hdrPtrs[i] != IntPtr.Zero)
                {
                    try { waveInUnprepareHeader(hWaveIn, hdrPtrs[i], hdrSize); } catch { }
                    try { Marshal.FreeHGlobal(hdrPtrs[i]); } catch { }
                }
                if (dataPins[i].IsAllocated)
                {
                    try { dataPins[i].Free(); } catch { }
                }
            }
            try { waveInClose(hWaveIn); } catch { }
            try { recorded.Dispose(); } catch { }
        }
    }

    public static void RecognizeAsync(Func<bool> isCancelled, Action<string> onStatus, Action<float> onLevel, Action<RecognitionMatch, string> onDone)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                if (onStatus != null) onStatus("Listening...");
                string recErr;
                byte[] pcm = RecordMicPcm(7000, isCancelled, onLevel, out recErr);
                if (isCancelled != null && isCancelled()) return;
                if (!string.IsNullOrEmpty(recErr)) { if (onDone != null) onDone(null, recErr); return; }
                if (pcm == null || pcm.Length < 16000)
                {
                    if (onDone != null) onDone(null, "Not enough audio captured. Try again.");
                    return;
                }

                if (onStatus != null) onStatus("Identifying...");
                string sig = ShazamSignatureGenerator.FromI16(pcm);
                long sampleMs = (long)Math.Round(pcm.Length / 32.0);
                long ts = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

                Dictionary<string, object> geo = new Dictionary<string, object>();
                geo["altitude"] = 100.0 + rnd.NextDouble() * 400.0;
                geo["latitude"] = -90.0 + rnd.NextDouble() * 180.0;
                geo["longitude"] = -180.0 + rnd.NextDouble() * 360.0;

                Dictionary<string, object> sigObj = new Dictionary<string, object>();
                sigObj["samplems"] = sampleMs;
                sigObj["timestamp"] = ts;
                sigObj["uri"] = sig;

                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["geolocation"] = geo;
                payload["signature"] = sigObj;
                payload["timestamp"] = ts;
                payload["timezone"] = Timezones[rnd.Next(Timezones.Length)];

                JavaScriptSerializer jss = new JavaScriptSerializer();
                string jsonBody = jss.Serialize(payload);
                string u1 = Guid.NewGuid().ToString().ToUpperInvariant();
                string u2 = Guid.NewGuid().ToString();
                string url = "https://amp.shazam.com/discovery/v5/en-US/US/android/-/tag/" + u1 + "/" + u2 +
                             "?sync=true&webv3=true&sampling=true&connected=&shazamapiversion=v3&sharehub=true&video=v3";

                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.Timeout = 20000;
                req.ContentType = "application/json; charset=utf-8";
                req.UserAgent = UserAgents[rnd.Next(UserAgents.Length)];
                req.Headers["Content-Language"] = "en_US";
                byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody);
                using (Stream rs = req.GetRequestStream())
                    rs.Write(bodyBytes, 0, bodyBytes.Length);

                string respText;
                try
                {
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        respText = sr.ReadToEnd();
                }
                catch (WebException wex)
                {
                    HttpWebResponse hr = wex.Response as HttpWebResponse;
                    if (hr != null && (int)hr.StatusCode == 404)
                    {
                        if (onDone != null) onDone(null, "No match found. Try a clearer section.");
                        return;
                    }
                    throw;
                }

                RecognitionMatch match = ParseResult(respText);
                if (match == null)
                {
                    if (onDone != null) onDone(null, "No match found. Try a clearer section.");
                    return;
                }
                match.Timestamp = ts;
                AddHistory(match);
                if (onDone != null) onDone(match, null);
            }
            catch (Exception ex)
            {
                if (isCancelled != null && isCancelled()) return;
                if (onDone != null) onDone(null, "Recognition failed: " + ex.Message);
            }
        });
    }

    static string ExtractYouTubeVideoId(string url)
    {
        if (string.IsNullOrEmpty(url)) return "";
        Match m = Regex.Match(url, @"(?:v=|youtu\.be/|shorts/)([A-Za-z0-9_-]{11})");
        return m.Success ? m.Groups[1].Value : "";
    }

    static RecognitionMatch ParseResult(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        JavaScriptSerializer jss = new JavaScriptSerializer();
        Dictionary<string, object> root = jss.DeserializeObject(json) as Dictionary<string, object>;
        if (root == null || !root.ContainsKey("track")) return null;
        Dictionary<string, object> track = root["track"] as Dictionary<string, object>;
        if (track == null) return null;

        string title = track.ContainsKey("title") ? Convert.ToString(track["title"]) : "";
        if (string.IsNullOrWhiteSpace(title)) return null;

        RecognitionMatch m = new RecognitionMatch();
        m.TrackId = track.ContainsKey("key") ? Convert.ToString(track["key"]) : "";
        m.Title = title;
        m.Artist = track.ContainsKey("subtitle") ? Convert.ToString(track["subtitle"]) : "";

        Dictionary<string, object> images = track.ContainsKey("images") ? track["images"] as Dictionary<string, object> : null;
        if (images != null)
        {
            string hq = images.ContainsKey("coverarthq") ? Convert.ToString(images["coverarthq"]) : "";
            string std = images.ContainsKey("coverart") ? Convert.ToString(images["coverart"]) : "";
            m.CoverArtUrl = !string.IsNullOrEmpty(hq) ? hq : std;
        }

        Dictionary<string, object> genres = track.ContainsKey("genres") ? track["genres"] as Dictionary<string, object> : null;
        if (genres != null && genres.ContainsKey("primary"))
            m.Genre = Convert.ToString(genres["primary"]);

        object[] sections = track.ContainsKey("sections") ? track["sections"] as object[] : null;
        if (sections != null)
        {
            foreach (object so in sections)
            {
                Dictionary<string, object> sec = so as Dictionary<string, object>;
                if (sec == null) continue;
                if (!string.Equals(sec.ContainsKey("type") ? Convert.ToString(sec["type"]) : "", "SONG", StringComparison.OrdinalIgnoreCase)) continue;
                object[] meta = sec.ContainsKey("metadata") ? sec["metadata"] as object[] : null;
                if (meta == null) break;
                foreach (object mo in meta)
                {
                    Dictionary<string, object> item = mo as Dictionary<string, object>;
                    if (item == null) continue;
                    string k = item.ContainsKey("title") ? Convert.ToString(item["title"]) : "";
                    string v = item.ContainsKey("text") ? Convert.ToString(item["text"]) : "";
                    if (string.Equals(k, "Album", StringComparison.OrdinalIgnoreCase)) m.Album = v;
                    else if (string.Equals(k, "Released", StringComparison.OrdinalIgnoreCase)) m.ReleaseDate = v;
                }
            }
        }

        Dictionary<string, object> hub = track.ContainsKey("hub") ? track["hub"] as Dictionary<string, object> : null;
        if (hub != null && hub.ContainsKey("options"))
        {
            object[] opts = hub["options"] as object[];
            if (opts != null)
            {
                foreach (object oo in opts)
                {
                    Dictionary<string, object> opt = oo as Dictionary<string, object>;
                    if (opt == null) continue;
                    object[] acts = opt.ContainsKey("actions") ? opt["actions"] as object[] : null;
                    if (acts == null) continue;
                    foreach (object ao in acts)
                    {
                        Dictionary<string, object> act = ao as Dictionary<string, object>;
                        if (act == null || !act.ContainsKey("uri")) continue;
                        string yt = ExtractYouTubeVideoId(Convert.ToString(act["uri"]));
                        if (!string.IsNullOrEmpty(yt)) { m.YouTubeVideoId = yt; break; }
                    }
                    if (!string.IsNullOrEmpty(m.YouTubeVideoId)) break;
                }
            }
        }

        return m;
    }
}
