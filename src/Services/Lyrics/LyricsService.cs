using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

// ===============================================================
//  Lyrics: local .lrc  ->  cache  ->  BetterLyrics / lrc.red / Unison / LrcLib / KuGou / Paxsenix / NetEase
// ===============================================================
static class LyricsService
{
    static readonly Regex Stamp = new Regex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);
    static readonly Regex TagPrefix = new Regex(@"^(?:\{bg\}|\{agent:[^}]+\})+", RegexOptions.Compiled);
    static readonly Regex ElrcWordTag = new Regex(@"<\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?>", RegexOptions.Compiled);

    public static LyricsResult ParseLrc(string text)
    {
        LyricsResult res = new LyricsResult();
        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            string trimmed = raw.Trim();
            if (trimmed.StartsWith("<") && trimmed.EndsWith(">") && trimmed.IndexOf('|') >= 0 && trimmed.IndexOf(':') >= 0)
                continue;
            MatchCollection ms = Stamp.Matches(raw);
            if (ms.Count == 0) continue;
            string stripped = ElrcWordTag.Replace(Stamp.Replace(raw, ""), "");
            stripped = Regex.Replace(stripped, @"\s{2,}", " ").Trim();
            string content = TagPrefix.Replace(stripped, "").Trim();
            if (content.Length == 0) content = "\u266A";
            foreach (Match m in ms)
            {
                double t = int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value);
                if (m.Groups[3].Success)
                    t += double.Parse("0." + m.Groups[3].Value, CultureInfo.InvariantCulture);
                LyricLine l = new LyricLine();
                l.T = t;
                l.Text = content;
                res.Lines.Add(l);
            }
        }
        res.Lines.Sort(delegate(LyricLine a, LyricLine b) { return a.T.CompareTo(b.T); });
        res.Synced = res.Lines.Count > 0;
        return res;
    }

    static LyricsResult ParsePlain(string text)
    {
        LyricsResult res = new LyricsResult();
        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            LyricLine l = new LyricLine();
            l.T = -1;
            l.Text = raw.Trim().Length == 0 ? " " : raw.Trim();
            res.Lines.Add(l);
        }
        res.Synced = false;
        return res;
    }

    static string CacheDir()
    {
        string d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist");
        d = System.IO.Path.Combine(d, "lyrics");
        Directory.CreateDirectory(d);
        return d;
    }

    static string CacheFile(Track t)
    {
        using (MD5 md5 = MD5.Create())
        {
            byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(t.Src.ToLowerInvariant()));
            StringBuilder sb = new StringBuilder();
            foreach (byte b in h) sb.Append(b.ToString("x2"));
            return System.IO.Path.Combine(CacheDir(), sb.ToString() + ".lrc");
        }
    }

    public static void Load(Track t, bool online, Action<LyricsResult> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            LyricsResult r = null;
            try
            {
                string side = System.IO.Path.ChangeExtension(t.Src, ".lrc");
                if (File.Exists(side)) r = ParseLrc(File.ReadAllText(side, Encoding.UTF8));
                if (r == null || r.Lines.Count == 0)
                {
                    string cache = CacheFile(t);
                    if (File.Exists(cache)) r = ParseLrc(File.ReadAllText(cache, Encoding.UTF8));
                }
                if (r == null || r.Lines.Count == 0)
                {
                    string pc = PlainCacheFile(t);
                    if (File.Exists(pc)) r = ParsePlain(File.ReadAllText(pc, Encoding.UTF8));
                }
                if ((r == null || r.Lines.Count == 0) && online)
                    r = FetchOnline(t);
            }
            catch { }
            if (r == null || r.Lines.Count == 0)
            {
                r = new LyricsResult();
                r.Status = online
                    ? "No lyrics found for this song."
                    : "No lyrics found. Put a .lrc file next to the song,\nor enable online lyrics in Settings.";
            }
            done(r);
        });
    }

    static string Get(string url) { return Get(url, null, 7000); }

    static string Get(string url, string referer) { return Get(url, referer, 7000); }

    static string Get(string url, string referer, int timeoutMs)
    {
        try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
        rq.UserAgent = referer == null
            ? "Metrolist/1.0 (https://github.com/MetrolistGroup/Metrolist)"
            : "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36";
        if (referer != null) rq.Referer = referer;
        rq.Timeout = timeoutMs;
        rq.ReadWriteTimeout = timeoutMs;
        rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        using (WebResponse rs = rq.GetResponse())
        using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
            return sr.ReadToEnd();
    }

    static string Str(Dictionary<string, object> d, string key)
    {
        object o;
        if (d != null && d.TryGetValue(key, out o)) return o as string;
        return null;
    }

    // ---------- title clean-up: YouTube titles are full of "(Official Video)", "【MV】", "Artist - Song" ----------
    static readonly Regex BracketJunk = new Regex(
        @"\s*[\(\[\{（【「『〈《][^\)\]\}）】」』〉》]*?(official|music\s*video|\bmv\b|m/v|lyric|audio|video|visuali[sz]er|\bhd\b|\bhq\b|4k|full\s*(ver|song|album)?|ver\.?|version|cover|歌ってみた|公式|フル|short|live|remaster|remastered|\bpv\b|ミュージックビデオ|歌詞|lyrics?)[^\)\]\}）】」』〉》]*?[\)\]\}）】」』〉》]",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex FeatPart = new Regex(@"\s*[\(\[]?\s*(feat\.?|ft\.?|featuring)\s+[^\)\]]*[\)\]]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Quoted = new Regex(@"[「『""“]([^」』""”]{2,})[」』""”]", RegexOptions.Compiled);
    static readonly Regex Tail = new Regex(@"\s*[\|｜/／]\s*[^\|｜/／]*$", RegexOptions.Compiled);

    static string CleanTitle(string t)
    {
        string s = t ?? "";
        s = BracketJunk.Replace(s, "");
        s = FeatPart.Replace(s, "");
        s = Regex.Replace(s, @"\s{2,}", " ").Trim(' ', '-', '–', '—', '|', '/');
        return s;
    }

    static string CleanArtist(string a)
    {
        string s = a ?? "";
        s = Regex.Replace(s, @"\s*-\s*Topic$", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s*(VEVO|Official( Channel)?|公式チャンネル|公式)$", "", RegexOptions.IgnoreCase);
        return s.Trim();
    }

    class Variant { public string Artist, Title; }

    // a few (artist, title) guesses, best first
    static List<Variant> Variants(Track t)
    {
        List<Variant> res = new List<Variant>();
        HashSet<string> seen = new HashSet<string>();
        Action<string, string> add = delegate(string a, string ti)
        {
            a = (a ?? "").Trim();
            ti = (ti ?? "").Trim();
            if (ti.Length == 0) return;
            if (seen.Add((a + "|" + ti).ToLowerInvariant())) { Variant v = new Variant(); v.Artist = a; v.Title = ti; res.Add(v); }
        };
        string artist = CleanArtist(t.Artist), title = t.Title ?? "";
        add(t.Artist, title);
        string clean = CleanTitle(title);
        // a leading "【Ado】" that only repeats the artist name
        clean = Regex.Replace(clean, @"^[【\[（(]([^】\]）)]+)[】\]）)]\s*", delegate(Match m) { return Sim(m.Groups[1].Value, artist) >= 0.6 ? "" : m.Value; }).Trim();
        add(artist, clean);
        // "Artist - Song" / "Song - Artist"
        string[] parts = Regex.Split(clean, @"\s+[-–—]\s+");
        if (parts.Length == 2)
        {
            if (Sim(parts[0], artist) >= 0.6) add(artist, parts[1]);
            else if (Sim(parts[1], artist) >= 0.6) add(artist, parts[0]);
            else { add(parts[0], parts[1]); add(parts[1], parts[0]); }
        }
        // 「Song」 style titles
        Match q = Quoted.Match(clean);
        if (q.Success) add(artist, q.Groups[1].Value);
        // "Song | Artist" / "Song / Artist": keep the front part
        string front = Tail.Replace(clean, "").Trim();
        if (front.Length > 0 && front != clean) add(artist, front);
        if (artist.Length == 0) add("", clean);
        return res;
    }

    static string NormWords(string s)
    {
        StringBuilder sb = new StringBuilder();
        foreach (char c in (s ?? "").ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    // 0..1 how alike two names are
    static double Sim(string a, string b)
    {
        string x = NormWords(a), y = NormWords(b);
        if (x.Length == 0 || y.Length == 0) return 0;
        if (x == y) return 1;
        string xs = x.Replace(" ", ""), ys = y.Replace(" ", "");
        if (xs.Contains(ys) || ys.Contains(xs)) return 0.85;
        HashSet<string> wa = new HashSet<string>(x.Split(' ')), wb = new HashSet<string>(y.Split(' '));
        int inter = 0;
        foreach (string w in wa) if (wb.Contains(w)) inter++;
        return inter == 0 ? 0 : (double)inter / (wa.Count + wb.Count - inter);
    }

    static string PlainCacheFile(Track t) { return CacheFile(t).Substring(0, CacheFile(t).Length - 4) + ".txt"; }

    static LyricsResult FetchOnline(Track t)
    {
        JavaScriptSerializer js = new JavaScriptSerializer();
        js.MaxJsonLength = int.MaxValue;
        List<Variant> vars = Variants(t);
        if (vars.Count > 4) vars.RemoveRange(4, vars.Count - 4);
        string plain = null;
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();     // never starve downstream providers
        int phaseBudget = Source == 0 ? 7000 : 22000;
        int totalBudget = Source == 0 ? 40000 : 25000;

        // pass 1: synced lyrics: BetterLyrics -> lrc.red -> Unison -> LrcLib -> KuGou -> Paxsenix -> NetEase
        if (Allow(2))
        {
            long ps = clock.ElapsedMilliseconds;
            List<Variant> blVars = new List<Variant>();
            if (!string.IsNullOrWhiteSpace(t.Title))
                blVars.Add(new Variant { Artist = (t.Artist ?? "").Trim(), Title = t.Title.Trim() });
            foreach (Variant v in vars)
            {
                if (!blVars.Exists(x => string.Equals(x.Artist, v.Artist, StringComparison.OrdinalIgnoreCase) &&
                                        string.Equals(x.Title, v.Title, StringComparison.OrdinalIgnoreCase)))
                    blVars.Add(v);
            }
            foreach (Variant v in blVars)
            {
                if (clock.ElapsedMilliseconds > totalBudget || clock.ElapsedMilliseconds - ps > phaseBudget) break;
                if (string.IsNullOrEmpty(v.Artist)) continue;
                string ttml = FetchBetterLyrics(t, v.Artist, v.Title, js);
                if (string.IsNullOrEmpty(ttml)) continue;
                string lrc = TtmlToLrc(ttml);
                if (!string.IsNullOrEmpty(lrc))
                {
                    LyricsResult br = Synced(t, lrc);
                    if (br != null) return br;
                }
                if (string.IsNullOrEmpty(plain))
                {
                    string pt = ExtractPlainFromTtml(ttml);
                    if (!string.IsNullOrEmpty(pt)) plain = pt;
                }
            }
        }
        if (Allow(5) && clock.ElapsedMilliseconds <= totalBudget)
        {
            long ps = clock.ElapsedMilliseconds;
            foreach (Variant v in vars)
            {
                if (clock.ElapsedMilliseconds > totalBudget || clock.ElapsedMilliseconds - ps > phaseBudget) break;
                string lrSynced = null, lrPlain = null;
                FetchLrcred(t, v.Artist, v.Title, js, out lrSynced, out lrPlain);
                if (!string.IsNullOrEmpty(lrSynced)) { LyricsResult r = Synced(t, lrSynced); if (r != null) return r; }
                if (string.IsNullOrEmpty(plain) && !string.IsNullOrEmpty(lrPlain)) plain = lrPlain;
            }
        }
        if (Allow(6) && clock.ElapsedMilliseconds <= totalBudget)
        {
            string uSynced = null, uPlain = null;
            FetchUnison(t, vars, js, out uSynced, out uPlain);
            if (!string.IsNullOrEmpty(uSynced)) { LyricsResult r = Synced(t, uSynced); if (r != null) return r; }
            if (string.IsNullOrEmpty(plain) && !string.IsNullOrEmpty(uPlain)) plain = uPlain;
        }
        if (Allow(1) && clock.ElapsedMilliseconds <= totalBudget)
        {
            long ps = clock.ElapsedMilliseconds;
            foreach (Variant v in vars)
            {
                if (clock.ElapsedMilliseconds > totalBudget || clock.ElapsedMilliseconds - ps > phaseBudget) break;
                string s = null, p = null;
                LrclibLookup(v.Artist, v.Title, t, js, out s, out p);
                if (!string.IsNullOrEmpty(s)) return Synced(t, s);
                if (plain == null && !string.IsNullOrEmpty(p)) plain = p;
            }
        }
        if (Allow(4) && clock.ElapsedMilliseconds <= totalBudget)
        {
            long ps = clock.ElapsedMilliseconds;
            foreach (Variant v in vars)
            {
                if (clock.ElapsedMilliseconds > totalBudget || clock.ElapsedMilliseconds - ps > phaseBudget) break;
                string kg = FetchKugou(v.Artist, v.Title, t.Dur, js);
                if (!string.IsNullOrEmpty(kg)) { LyricsResult r = Synced(t, kg); if (r != null) return r; }
            }
        }
        if (Allow(7) && clock.ElapsedMilliseconds <= totalBudget)
        {
            string pxSynced = null, pxPlain = null;
            FetchPaxsenix(t, vars, js, out pxSynced, out pxPlain);
            if (!string.IsNullOrEmpty(pxSynced)) { LyricsResult r = Synced(t, pxSynced); if (r != null) return r; }
            if (string.IsNullOrEmpty(plain) && !string.IsNullOrEmpty(pxPlain)) plain = pxPlain;
        }
        if (Allow(3) && clock.ElapsedMilliseconds <= totalBudget)
        {
            long ps = clock.ElapsedMilliseconds;
            foreach (Variant v in vars)
            {
                if (clock.ElapsedMilliseconds > totalBudget || clock.ElapsedMilliseconds - ps > phaseBudget) break;
                string ne = FetchNetease(v.Artist, v.Title, t.Dur, js);
                if (!string.IsNullOrEmpty(ne)) { LyricsResult r = Synced(t, ne); if (r != null) return r; }
            }
        }

        // pass 2: plain text is fine when nothing is synced
        if (string.IsNullOrEmpty(plain))
            foreach (Variant v in vars)
            {
                if (v.Artist.Length == 0) continue;
                try
                {
                    Dictionary<string, object> d = js.DeserializeObject(
                        Get("https://api.lyrics.ovh/v1/" + Uri.EscapeDataString(v.Artist) + "/" + Uri.EscapeDataString(v.Title))) as Dictionary<string, object>;
                    string txt = Str(d, "lyrics");
                    if (!string.IsNullOrEmpty(txt)) { plain = txt; break; }
                }
                catch { }
            }
        if (!string.IsNullOrEmpty(plain))
        {
            try { File.WriteAllText(PlainCacheFile(t), plain, Encoding.UTF8); } catch { }
            return ParsePlain(plain);
        }
        return null;
    }

    // 0 = auto, 1 = LrcLib, 2 = BetterLyrics, 3 = NetEase, 4 = KuGou, 5 = lrc.red, 6 = Unison, 7 = Paxsenix
    public static int Source = 0;
    public static bool EnableBetterLyrics = true;
    public static bool EnableLrcred = true;
    public static bool EnableUnison = true;
    public static bool EnableLrcLib = true;
    public static bool EnableKuGou = true;
    public static bool EnablePaxsenix = true;
    public static bool EnableNetEase = true;

    public static bool IsProviderEnabled(int idx)
    {
        switch (idx)
        {
            case 2: return EnableBetterLyrics;
            case 5: return EnableLrcred;
            case 6: return EnableUnison;
            case 1: return EnableLrcLib;
            case 4: return EnableKuGou;
            case 7: return EnablePaxsenix;
            case 3: return EnableNetEase;
            default: return true;
        }
    }

    public static void SetEnabledCsv(string csv)
    {
        if (string.IsNullOrWhiteSpace(csv)) return;
        HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string p in csv.Split(','))
        {
            string s = (p ?? "").Trim();
            if (s.Length > 0) set.Add(s);
        }
        EnableBetterLyrics = set.Contains("BetterLyrics");
        EnableLrcred = set.Contains("lrc.red");
        EnableUnison = set.Contains("Unison");
        EnableLrcLib = set.Contains("LrcLib");
        EnableKuGou = set.Contains("KuGou");
        EnablePaxsenix = set.Contains("Paxsenix");
        EnableNetEase = set.Contains("NetEase");
    }

    public static string GetEnabledCsv()
    {
        List<string> list = new List<string>();
        if (EnableBetterLyrics) list.Add("BetterLyrics");
        if (EnableLrcred) list.Add("lrc.red");
        if (EnableUnison) list.Add("Unison");
        if (EnableLrcLib) list.Add("LrcLib");
        if (EnableKuGou) list.Add("KuGou");
        if (EnablePaxsenix) list.Add("Paxsenix");
        if (EnableNetEase) list.Add("NetEase");
        return list.Count == 0 ? "none" : string.Join(",", list.ToArray());
    }

    static bool Allow(int idx) { return Source == idx || (Source == 0 && IsProviderEnabled(idx)); }

    public static void ClearCache()
    {
        try
        {
            string dir = Path.GetDirectoryName(CacheFile(new Track { Src = "x", Title = "x", Artist = "x" }));
            foreach (string f in Directory.GetFiles(dir)) try { File.Delete(f); } catch { }
        }
        catch { }
    }

    // ---------- BetterLyrics (Metrolist API: https://lyrics-api.boidu.dev/getLyrics + TTMLParser) ----------
    const string TtmlParamNs = "http://www.w3.org/ns/ttml#parameter";
    const string TtmlMetaNs = "http://www.w3.org/ns/ttml#metadata";

    static string FetchBetterLyrics(Track t, string artist, string title, JavaScriptSerializer js)
    {
        try
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            StringBuilder url = new StringBuilder("https://lyrics-api.boidu.dev/getLyrics?s=");
            url.Append(Uri.EscapeDataString(title ?? ""));
            url.Append("&a=").Append(Uri.EscapeDataString(artist ?? ""));
            if (t.Dur > 0)
                url.Append("&d=").Append(t.Dur);
            if (!string.IsNullOrWhiteSpace(t.Album))
                url.Append("&al=").Append(Uri.EscapeDataString(t.Album.Trim()));

            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url.ToString());
            rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
            rq.Accept = "application/json";
            rq.Timeout = 6000;
            rq.ReadWriteTimeout = 6000;
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            string body;
            using (HttpWebResponse rs = (HttpWebResponse)rq.GetResponse())
            {
                if (rs.StatusCode != HttpStatusCode.OK) return null;
                using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                    body = sr.ReadToEnd();
            }

            Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
            string ttml = Str(root, "ttml");
            return string.IsNullOrWhiteSpace(ttml) ? null : ttml.Trim();
        }
        catch { return null; }
    }

    struct TtmlSpanInfo
    {
        public string Text;
        public double StartTime;
        public double EndTime;
        public bool HasTrailingSpace;
    }

    class TtmlParsedLine
    {
        public string Text;
        public double StartTime;
        public bool IsBackground;
        public List<TtmlParsedLine> BackgroundLines = new List<TtmlParsedLine>();
    }

    static string TtmlAttr(XmlElement el, string localName)
    {
        string v = el.GetAttribute("ttm:" + localName);
        if (!string.IsNullOrEmpty(v)) return v;
        v = el.GetAttribute(localName);
        if (!string.IsNullOrEmpty(v)) return v;
        return el.GetAttribute(localName, TtmlMetaNs) ?? "";
    }

    static string TtmlTimingAttr(XmlElement el, string localName)
    {
        string v = el.GetAttribute(localName);
        if (!string.IsNullOrEmpty(v)) return v;
        return el.GetAttribute(localName, TtmlParamNs) ?? "";
    }

    static XmlElement FindTtmlChild(XmlElement parent, string localName)
    {
        for (XmlNode ch = parent.FirstChild; ch != null; ch = ch.NextSibling)
        {
            XmlElement el = ch as XmlElement;
            if (el != null && el.LocalName == localName) return el;
        }
        return null;
    }

    static string FindFirstSpanBegin(XmlElement p)
    {
        string best = null;
        double bestSec = double.PositiveInfinity;
        for (XmlNode ch = p.FirstChild; ch != null; ch = ch.NextSibling)
        {
            XmlElement el = ch as XmlElement;
            if (el != null && el.LocalName == "span")
            {
                string b = TtmlTimingAttr(el, "begin");
                if (!string.IsNullOrEmpty(b))
                {
                    double s = TtmlTime(b);
                    if (s >= 0 && s < bestSec) { bestSec = s; best = b; }
                }
            }
        }
        return best;
    }

    static void ParseTtmlWordSpan(XmlElement span, double offset, List<TtmlSpanInfo> spanInfos)
    {
        string begin = TtmlTimingAttr(span, "begin");
        string end = TtmlTimingAttr(span, "end");
        string text = span.InnerText ?? "";
        if (!string.IsNullOrEmpty(begin) && !string.IsNullOrEmpty(end))
        {
            double bSec = TtmlTime(begin);
            double eSec = TtmlTime(end);
            if (bSec < 0 || eSec < 0) return;
            XmlNode next = span.NextSibling;
            bool nextIsSpace = next != null &&
                               (next.NodeType == XmlNodeType.Text || next.NodeType == XmlNodeType.Whitespace || next.NodeType == XmlNodeType.SignificantWhitespace) &&
                               !string.IsNullOrEmpty(next.Value) && char.IsWhiteSpace(next.Value[0]);
            bool space = (text.Length > 0 && char.IsWhiteSpace(text[text.Length - 1])) || nextIsSpace;
            spanInfos.Add(new TtmlSpanInfo
            {
                Text = text,
                StartTime = bSec + offset,
                EndTime = eSec + offset,
                HasTrailingSpace = space
            });
        }
    }

    static List<TtmlSpanInfo> MergeTtmlSpansIntoWords(List<TtmlSpanInfo> spanInfos)
    {
        List<TtmlSpanInfo> words = new List<TtmlSpanInfo>();
        if (spanInfos.Count == 0) return words;
        StringBuilder sb = new StringBuilder(spanInfos[0].Text);
        double start = spanInfos[0].StartTime;
        double end = spanInfos[0].EndTime;
        for (int i = 1; i < spanInfos.Count; i++)
        {
            TtmlSpanInfo prev = spanInfos[i - 1];
            TtmlSpanInfo curr = spanInfos[i];
            if (prev.HasTrailingSpace && !prev.Text.EndsWith("-"))
            {
                string w = sb.ToString().Trim();
                if (w.Length > 0) words.Add(new TtmlSpanInfo { Text = w, StartTime = start, EndTime = end, HasTrailingSpace = true });
                sb = new StringBuilder(curr.Text);
                start = curr.StartTime;
                end = curr.EndTime;
            }
            else
            {
                sb.Append(curr.Text);
                end = curr.EndTime;
            }
        }
        string last = sb.ToString().Trim();
        if (last.Length > 0)
            words.Add(new TtmlSpanInfo { Text = last, StartTime = start, EndTime = end, HasTrailingSpace = spanInfos[spanInfos.Count - 1].HasTrailingSpace });
        return words;
    }

    static string BuildTtmlLineText(List<TtmlSpanInfo> words)
    {
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < words.Count; i++)
        {
            sb.Append(words[i].Text);
            if (words[i].HasTrailingSpace && !words[i].Text.EndsWith("-") && i < words.Count - 1)
                sb.Append(' ');
        }
        return sb.ToString().Trim();
    }

    static string GetDirectTtmlText(XmlElement el)
    {
        StringBuilder sb = new StringBuilder();
        for (XmlNode ch = el.FirstChild; ch != null; ch = ch.NextSibling)
        {
            if (ch.NodeType == XmlNodeType.Text || ch.NodeType == XmlNodeType.Whitespace || ch.NodeType == XmlNodeType.SignificantWhitespace)
                sb.Append(ch.Value);
            else if (ch is XmlElement)
            {
                XmlElement sub = (XmlElement)ch;
                if (sub.LocalName == "span")
                {
                    string role = TtmlAttr(sub, "role");
                    if (role != "x-bg" && role != "x-translation" && role != "x-roman")
                        sb.Append(sub.InnerText);
                }
            }
        }
        return sb.ToString();
    }

    static TtmlParsedLine ParseTtmlBackgroundSpan(XmlElement span, double parentStart, double offset)
    {
        string begin = TtmlTimingAttr(span, "begin");
        double start = !string.IsNullOrEmpty(begin) && TtmlTime(begin) >= 0 ? TtmlTime(begin) + offset : parentStart;
        List<TtmlSpanInfo> spanInfos = new List<TtmlSpanInfo>();
        bool hasSpans = false;
        for (XmlNode ch = span.FirstChild; ch != null; ch = ch.NextSibling)
        {
            XmlElement el = ch as XmlElement;
            if (el != null && el.LocalName == "span")
            {
                hasSpans = true;
                string role = TtmlAttr(el, "role");
                if (role != "x-translation" && role != "x-roman")
                    ParseTtmlWordSpan(el, offset, spanInfos);
            }
        }
        if (!hasSpans)
        {
            string raw = (span.InnerText ?? "").Trim();
            return raw.Length > 0 ? new TtmlParsedLine { Text = raw, StartTime = start, IsBackground = true } : null;
        }
        List<TtmlSpanInfo> words = MergeTtmlSpansIntoWords(spanInfos);
        string text = words.Count == 0 ? GetDirectTtmlText(span).Trim() : BuildTtmlLineText(words);
        return text.Length > 0 ? new TtmlParsedLine { Text = text, StartTime = start, IsBackground = true } : null;
    }

    static void ParseTtmlP(XmlElement p, List<TtmlParsedLine> lines, double offset)
    {
        string begin = TtmlTimingAttr(p, "begin");
        if (string.IsNullOrEmpty(begin)) begin = FindFirstSpanBegin(p);
        if (string.IsNullOrEmpty(begin)) return;

        double beginSec = TtmlTime(begin);
        if (beginSec < 0) return;
        double startTime = beginSec + offset;

        List<TtmlSpanInfo> spanInfos = new List<TtmlSpanInfo>();
        List<TtmlParsedLine> bgLines = new List<TtmlParsedLine>();
        bool isPBackground = TtmlAttr(p, "role") == "x-bg";

        for (XmlNode ch = p.FirstChild; ch != null; ch = ch.NextSibling)
        {
            XmlElement el = ch as XmlElement;
            if (el != null && el.LocalName == "span")
            {
                string role = TtmlAttr(el, "role");
                if (role == "x-bg")
                {
                    if (isPBackground) ParseTtmlWordSpan(el, offset, spanInfos);
                    else
                    {
                        TtmlParsedLine bg = ParseTtmlBackgroundSpan(el, startTime, offset);
                        if (bg != null) bgLines.Add(bg);
                    }
                }
                else if (role != "x-translation" && role != "x-roman")
                {
                    ParseTtmlWordSpan(el, offset, spanInfos);
                }
            }
        }

        List<TtmlSpanInfo> words = MergeTtmlSpansIntoWords(spanInfos);
        string lineText = words.Count == 0 ? GetDirectTtmlText(p).Trim() : BuildTtmlLineText(words);

        if (lineText.Length > 0)
        {
            TtmlParsedLine pl = new TtmlParsedLine { Text = lineText, StartTime = startTime, IsBackground = isPBackground };
            if (bgLines.Count > 0)
            {
                StringBuilder bgText = new StringBuilder();
                double bgMin = double.MaxValue;
                foreach (TtmlParsedLine b in bgLines)
                {
                    if (bgText.Length > 0) bgText.Append(' ');
                    bgText.Append(b.Text);
                    if (b.StartTime < bgMin) bgMin = b.StartTime;
                }
                pl.BackgroundLines.Add(new TtmlParsedLine { Text = bgText.ToString(), StartTime = bgMin, IsBackground = true });
            }
            lines.Add(pl);
        }
        else if (bgLines.Count > 0)
        {
            StringBuilder bgText = new StringBuilder();
            double bgMin = double.MaxValue;
            foreach (TtmlParsedLine b in bgLines)
            {
                if (bgText.Length > 0) bgText.Append(' ');
                bgText.Append(b.Text);
                if (b.StartTime < bgMin) bgMin = b.StartTime;
            }
            lines.Add(new TtmlParsedLine { Text = bgText.ToString(), StartTime = bgMin, IsBackground = true });
        }
    }

    static void WalkTtml(XmlElement el, List<TtmlParsedLine> lines, double offset)
    {
        if (el.LocalName == "p")
        {
            ParseTtmlP(el, lines, offset);
            return;
        }
        for (XmlNode ch = el.FirstChild; ch != null; ch = ch.NextSibling)
        {
            XmlElement child = ch as XmlElement;
            if (child != null) WalkTtml(child, lines, offset);
        }
    }

    static void AppendLrcLine(StringBuilder sb, double sec, string text)
    {
        if (sec < 0) sec = 0;
        long ms = (long)Math.Round(sec * 1000.0);
        long m = ms / 60000;
        long s = (ms % 60000) / 1000;
        long c = (ms % 1000) / 10;
        sb.Append('[');
        if (m < 10) sb.Append('0');
        sb.Append(m).Append(':');
        if (s < 10) sb.Append('0');
        sb.Append(s).Append('.');
        if (c < 10) sb.Append('0');
        sb.Append(c).Append(']').Append(text).Append('\n');
    }

    // TTML (timed text) -> LRC lines (1:1 port of Metrolist TTMLParser.kt)
    static string TtmlToLrc(string ttml)
    {
        if (string.IsNullOrWhiteSpace(ttml)) return "";
        try
        {
            XmlDocument doc = new XmlDocument();
            doc.PreserveWhitespace = true;
            doc.XmlResolver = null;
            XmlReaderSettings settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };
            using (StringReader sr = new StringReader(ttml))
            using (XmlReader xr = XmlReader.Create(sr, settings))
                doc.Load(xr);

            XmlElement root = doc.DocumentElement;
            if (root != null)
            {
                double globalOffset = 0.0;
                XmlElement head = FindTtmlChild(root, "head");
                if (head != null)
                {
                    XmlElement meta = FindTtmlChild(head, "metadata");
                    if (meta != null)
                    {
                        XmlElement audio = FindTtmlChild(meta, "audio");
                        if (audio != null)
                        {
                            double off;
                            if (double.TryParse(audio.GetAttribute("lyricOffset"), NumberStyles.Any, CultureInfo.InvariantCulture, out off))
                                globalOffset = off;
                        }
                    }
                }

                List<TtmlParsedLine> lines = new List<TtmlParsedLine>();
                XmlElement body = FindTtmlChild(root, "body");
                if (body != null) WalkTtml(body, lines, globalOffset);

                if (lines.Count > 0)
                {
                    StringBuilder sb = new StringBuilder(lines.Count * 64);
                    foreach (TtmlParsedLine line in lines)
                    {
                        AppendLrcLine(sb, line.StartTime, line.Text);
                        foreach (TtmlParsedLine bg in line.BackgroundLines)
                            AppendLrcLine(sb, bg.StartTime, bg.Text);
                    }
                    return sb.ToString();
                }
            }
        }
        catch { }

        // Regex fallback if TTML XML is malformed
        StringBuilder fb = new StringBuilder();
        foreach (Match m in Regex.Matches(ttml, @"<p\b[^>]*?\bbegin=""([^""]+)""[^>]*>(.*?)</p>", RegexOptions.Singleline))
        {
            double sec = TtmlTime(m.Groups[1].Value);
            string line = Regex.Replace(m.Groups[2].Value, @"<[^>]+>", "");
            line = WebUtility.HtmlDecode(line).Replace("\r", " ").Replace("\n", " ");
            line = Regex.Replace(line, @"\s{2,}", " ").Trim();
            if (line.Length == 0 || sec < 0) continue;
            AppendLrcLine(fb, sec, line);
        }
        return fb.ToString();
    }

    static double TtmlTime(string v)
    {
        try
        {
            v = v.Trim();
            int c1 = v.IndexOf(':');
            if (c1 != -1)
            {
                double total = 0;
                foreach (string part in v.Split(':'))
                    total = total * 60.0 + double.Parse(part, CultureInfo.InvariantCulture);
                return total;
            }
            if (v.EndsWith("ms")) return double.Parse(v.Substring(0, v.Length - 2), CultureInfo.InvariantCulture) / 1000.0;
            if (v.EndsWith("s")) return double.Parse(v.Substring(0, v.Length - 1), CultureInfo.InvariantCulture);
            if (v.EndsWith("m")) return double.Parse(v.Substring(0, v.Length - 1), CultureInfo.InvariantCulture) * 60.0;
            if (v.EndsWith("h")) return double.Parse(v.Substring(0, v.Length - 1), CultureInfo.InvariantCulture) * 3600.0;
            return double.Parse(v, CultureInfo.InvariantCulture);
        }
        catch { return -1; }
    }

    static LyricsResult Synced(Track t, string lrc)
    {
        LyricsResult r = ParseLrc(lrc);
        if (r == null || r.Lines.Count < 2) return null;
        try { File.WriteAllText(CacheFile(t), lrc, Encoding.UTF8); } catch { }
        return r;
    }

    static void LrclibLookup(string artist, string title, Track t, JavaScriptSerializer js, out string synced, out string plain)
    {
        synced = null;
        plain = null;
        if (artist.Length > 0 && t.Dur > 0)
        {
            try
            {
                string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(title) +
                             "&artist_name=" + Uri.EscapeDataString(artist) +
                             "&duration=" + t.Dur;
                Dictionary<string, object> d = js.DeserializeObject(Get(url)) as Dictionary<string, object>;
                synced = Str(d, "syncedLyrics");
                plain = Str(d, "plainLyrics");
                if (!string.IsNullOrEmpty(synced)) return;
            }
            catch { }
        }
        try
        {
            string q = (artist + " " + title).Trim();
            IEnumerable arr = js.DeserializeObject(Get("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(q))) as IEnumerable;
            double best = double.MinValue;
            if (arr != null)
                foreach (object o in arr)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    string s = Str(d, "syncedLyrics"), p = Str(d, "plainLyrics");
                    if (string.IsNullOrEmpty(s) && string.IsNullOrEmpty(p)) continue;
                    double dur = 0;
                    object od;
                    if (d.TryGetValue("duration", out od)) double.TryParse(Convert.ToString(od, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out dur);
                    double durDiff = t.Dur > 0 && dur > 0 ? Math.Abs(dur - t.Dur) : 0;
                    if (durDiff > 8) continue;
                    double tSim = Sim(Str(d, "trackName"), title);
                    double aSim = artist.Length > 0 ? Sim(Str(d, "artistName"), artist) : 1.0;
                    if (tSim < 0.50 || (artist.Length > 0 && aSim < 0.35 && tSim < 0.85)) continue;
                    double score = tSim * 2 + aSim - durDiff * 0.05 + (string.IsNullOrEmpty(s) ? 0 : 0.4);
                    if (score > best) { best = score; synced = s; plain = p; }
                }
        }
        catch { }
    }

    class KugouHashHit { public string Hash; public double Score; }

    // KuGou: song hash search (mobileservice) -> lyric search/download, with direct keyword search fallback
    static string FetchKugou(string artist, string title, int dur, JavaScriptSerializer js)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(title)) return null;

            // 1. Official Metrolist flow: search song catalog for matching hash + duration (title - artist, then title)
            List<string> songQueries = new List<string>();
            songQueries.Add(artist.Length > 0 ? title + " - " + artist : title);
            if (artist.Length > 0) songQueries.Add(title);

            List<KugouHashHit> hashHits = new List<KugouHashHit>();
            HashSet<string> seenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int qi = 0; qi < songQueries.Count && hashHits.Count == 0; qi++)
            {
                string kw = songQueries[qi];
                bool titleOnly = artist.Length > 0 && qi > 0;
                try
                {
                    string sUrl = "https://mobileservice.kugou.com/api/v3/search/song?version=9108&plat=0&pagesize=8&showtype=0&keyword=" + Uri.EscapeDataString(kw);
                    Dictionary<string, object> sd = js.DeserializeObject(Get(sUrl, null, 5000)) as Dictionary<string, object>;
                    Dictionary<string, object> data = sd != null && sd.ContainsKey("data") ? sd["data"] as Dictionary<string, object> : null;
                    IEnumerable infos = data != null && data.ContainsKey("info") ? data["info"] as IEnumerable : null;
                    if (infos == null) continue;
                    foreach (object o in infos)
                    {
                        Dictionary<string, object> s = o as Dictionary<string, object>;
                        if (s == null) continue;
                        string hash = Str(s, "hash");
                        if (string.IsNullOrEmpty(hash) || !seenHashes.Add(hash)) continue;
                        double songDur = 0;
                        if (s.ContainsKey("duration")) double.TryParse(Convert.ToString(s["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out songDur);
                        double diff = dur > 0 && songDur > 0 ? Math.Abs(songDur - dur) : 0;
                        if (dur > 0 && songDur > 0 && diff > 8) continue;
                        double tSim = Sim(Str(s, "songname"), title);
                        double aSim = artist.Length > 0 ? Sim(Str(s, "singername"), artist) : 1.0;
                        double minTitle = titleOnly ? 0.75 : (dur > 0 && songDur > 0 ? 0.50 : 0.80);
                        if (tSim < minTitle) continue;
                        if (dur <= 0 || songDur <= 0)
                        {
                            if (artist.Length > 0 && aSim < 0.50 && tSim < 0.95) continue;
                        }
                        else if (artist.Length > 0 && aSim < 0.35 && tSim < 0.80) continue;
                        hashHits.Add(new KugouHashHit { Hash = hash, Score = tSim * 2 + aSim - diff * 0.05 });
                    }
                }
                catch { }
            }

            hashHits.Sort(delegate(KugouHashHit a, KugouHashHit b) { return b.Score.CompareTo(a.Score); });
            for (int i = 0; i < hashHits.Count && i < 2; i++)
            {
                try
                {
                    string hUrl = "https://lyrics.kugou.com/search?ver=1&man=yes&client=pc&hash=" + Uri.EscapeDataString(hashHits[i].Hash);
                    Dictionary<string, object> d = js.DeserializeObject(Get(hUrl, null, 5000)) as Dictionary<string, object>;
                    IEnumerable cands = d != null && d.ContainsKey("candidates") ? d["candidates"] as IEnumerable : null;
                    string lrc = KugouPickAndDownload(cands, artist, title, dur, true, js);
                    if (!string.IsNullOrEmpty(lrc)) return lrc;
                }
                catch { }
            }

            // 2. Fallback: direct keyword search on lyrics.kugou.com
            string dKw = artist.Length > 0 ? title + " - " + artist : title;
            string url = "https://lyrics.kugou.com/search?ver=1&man=yes&client=pc&hash=&keyword=" + Uri.EscapeDataString(dKw) + "&duration=" + (dur > 0 ? dur * 1000 : 0);
            Dictionary<string, object> kd = js.DeserializeObject(Get(url, null, 5000)) as Dictionary<string, object>;
            IEnumerable kCands = kd != null && kd.ContainsKey("candidates") ? kd["candidates"] as IEnumerable : null;
            return KugouPickAndDownload(kCands, artist, title, dur, false, js);
        }
        catch { return null; }
    }

    static string KugouPickAndDownload(IEnumerable cands, string artist, string title, int dur, bool byHash, JavaScriptSerializer js)
    {
        if (cands == null) return null;
        string id = null, key = null;
        double bestScore = double.MinValue;
        foreach (object o in cands)
        {
            Dictionary<string, object> c = o as Dictionary<string, object>;
            if (c == null) continue;
            string cid = c.ContainsKey("id") ? Convert.ToString(c["id"], CultureInfo.InvariantCulture) : null;
            string ckey = Str(c, "accesskey");
            if (string.IsNullOrEmpty(cid) || string.IsNullOrEmpty(ckey)) continue;
            double ms = 0;
            if (c.ContainsKey("duration")) double.TryParse(Convert.ToString(c["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
            double diff = dur > 0 && ms > 0 ? Math.Abs(ms / 1000.0 - dur) : 0;
            if (dur > 0 && ms > 0 && diff > 8) continue;
            string cSinger = Str(c, "singer");
            if (string.IsNullOrEmpty(cSinger)) cSinger = Str(c, "singername");
            double tSim = Sim(Str(c, "song"), title);
            double aSim = artist.Length > 0 ? Sim(cSinger, artist) : 1.0;
            if (!byHash && (tSim < 0.50 || (artist.Length > 0 && aSim < 0.35 && tSim < 0.80))) continue;
            double candScore = 0;
            if (c.ContainsKey("score")) double.TryParse(Convert.ToString(c["score"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out candScore);
            double sc = tSim * 2 + aSim - diff * 0.05 + candScore * 0.002;
            if (sc > bestScore) { bestScore = sc; id = cid; key = ckey; }
        }
        if (id == null || key == null) return null;
        Dictionary<string, object> dl = js.DeserializeObject(Get(
            "https://lyrics.kugou.com/download?ver=1&client=pc&fmt=lrc&charset=utf8&id=" + id + "&accesskey=" + Uri.EscapeDataString(key), null, 5000)) as Dictionary<string, object>;
        string b64 = Str(dl, "content");
        if (string.IsNullOrEmpty(b64)) return null;
        string text = Encoding.UTF8.GetString(Convert.FromBase64String(b64)).TrimStart('\ufeff');
        return Stamp.IsMatch(text) ? text : null;
    }

    static readonly Regex NeCredit = new Regex(@"^\s*\[[^\]]+\]\s*(作词|作曲|编曲|作詞|編曲|制作人|混音|母带|录音|监制|和声|吉他|贝斯|鼓|弦乐|Lyrics|Composer|Arranger|Producer)\s*[:：]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    static string FetchNetease(string artist, string title, int dur, JavaScriptSerializer js)
    {
        try
        {
            string q = (artist + " " + title).Trim();
            if (q.Length == 0) return null;
            Dictionary<string, object> d = js.DeserializeObject(Get(
                "https://music.163.com/api/search/get/web?csrf_token=&type=1&offset=0&limit=6&s=" + Uri.EscapeDataString(q), "https://music.163.com/")) as Dictionary<string, object>;
            Dictionary<string, object> res = d != null && d.ContainsKey("result") ? d["result"] as Dictionary<string, object> : null;
            IEnumerable songs = res != null && res.ContainsKey("songs") ? res["songs"] as IEnumerable : null;
            if (songs == null) return null;
            string bestId = null;
            double bestScore = double.MinValue;
            foreach (object o in songs)
            {
                Dictionary<string, object> sd = o as Dictionary<string, object>;
                if (sd == null || !sd.ContainsKey("id")) continue;
                double ms = 0;
                if (sd.ContainsKey("duration")) double.TryParse(Convert.ToString(sd["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
                double diff = dur > 0 && ms > 0 ? Math.Abs(ms / 1000.0 - dur) : 0;
                if (dur > 0 && ms > 0 && diff > 6) continue;
                string candName = Str(sd, "name");
                string candArtist = "";
                IEnumerable cArtists = sd.ContainsKey("artists") ? sd["artists"] as IEnumerable : null;
                if (cArtists != null)
                {
                    foreach (object ao in cArtists)
                    {
                        Dictionary<string, object> ad = ao as Dictionary<string, object>;
                        string an = ad != null ? Str(ad, "name") : "";
                        if (!string.IsNullOrEmpty(an)) candArtist = candArtist.Length == 0 ? an : candArtist + ", " + an;
                    }
                }
                double tSim = Sim(candName, title);
                double aSim = artist.Length > 0 ? Sim(candArtist, artist) : 1.0;
                if (tSim < 0.50 || (artist.Length > 0 && aSim < 0.35 && tSim < 0.85)) continue;
                double sc = tSim * 2 + aSim - diff * 0.05;
                if (sc > bestScore) { bestScore = sc; bestId = Convert.ToString(sd["id"], CultureInfo.InvariantCulture); }
            }
            if (bestId == null) return null;
            Dictionary<string, object> ld = js.DeserializeObject(Get(
                "https://music.163.com/api/song/lyric?lv=1&kv=1&tv=-1&id=" + bestId, "https://music.163.com/")) as Dictionary<string, object>;
            Dictionary<string, object> lrc = ld != null && ld.ContainsKey("lrc") ? ld["lrc"] as Dictionary<string, object> : null;
            string text = Str(lrc, "lyric");
            if (string.IsNullOrEmpty(text) || !Stamp.IsMatch(text)) return null;
            StringBuilder sb = new StringBuilder();
            foreach (string line in text.Replace("\r", "").Split('\n'))
            {
                if (NeCredit.IsMatch(line)) continue;
                sb.Append(line).Append('\n');
            }
            return sb.ToString();
        }
        catch { return null; }
    }

    static string ExtractPlainFromTtml(string ttml)
    {
        if (string.IsNullOrWhiteSpace(ttml)) return null;
        try
        {
            StringBuilder sb = new StringBuilder();
            foreach (Match m in Regex.Matches(ttml, @"<p\b[^>]*>(.*?)</p>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                string line = Regex.Replace(m.Groups[1].Value, @"<[^>]+>", "");
                line = WebUtility.HtmlDecode(line).Replace("\r", " ").Replace("\n", " ");
                line = Regex.Replace(line, @"\s{2,}", " ").Trim();
                if (line.Length > 0) sb.Append(line).Append('\n');
            }
            string res = sb.ToString().Trim();
            return res.Length > 0 ? res : null;
        }
        catch { return null; }
    }

    static readonly string[] LrcredModifiers = new string[]
    {
        "slowed", "reverb", "remix", "mixed", "dj mix", "mashup", "cover", "tribute",
        "karaoke", "instrumental", "acoustic", "sped up", "speed up", "live", "edit",
        "version", "bpm", "guitar", "piano", "lofi", "lo-fi", "nightcore", "club mix",
        "extended mix", "radio edit"
    };

    static void FetchLrcred(Track t, string artist, string title, JavaScriptSerializer js, out string synced, out string plain)
    {
        synced = null;
        plain = null;
        try
        {
            string q = ((title ?? "") + " " + (artist ?? "")).Trim();
            if (q.Length == 0) return;
            string body = Get("https://lrc.red/api/v1?q=" + Uri.EscapeDataString(q), null, 6000);
            Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
            IEnumerable results = root != null && root.ContainsKey("results") ? root["results"] as IEnumerable : null;
            if (results == null) return;

            string targetTitleLow = (title ?? "").ToLowerInvariant();
            string targetAlbumLow = (t != null && !string.IsNullOrEmpty(t.Album)) ? t.Album.ToLowerInvariant() : "";
            string bestUrl = null;
            string bestTiming = null;
            double bestScore = double.NegativeInfinity;

            foreach (object o in results)
            {
                Dictionary<string, object> item = o as Dictionary<string, object>;
                if (item == null) continue;
                string lrcUrl = Str(item, "lyricsUrl");
                if (string.IsNullOrEmpty(lrcUrl)) continue;
                string candTitle = Str(item, "track_name") ?? "";
                string candArtist = Str(item, "artist_name") ?? "";
                string candAlbum = Str(item, "album_name") ?? "";
                string timingType = (Str(item, "timing_type") ?? "").ToLowerInvariant();

                double dur = 0;
                object od;
                if (item.TryGetValue("duration", out od))
                    double.TryParse(Convert.ToString(od, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out dur);
                double durDiff = (t != null && t.Dur > 0 && dur > 0) ? Math.Abs(dur - t.Dur) : 0;
                if (t != null && t.Dur > 0 && dur > 0 && durDiff > 4.0) continue;

                double tSim = Sim(candTitle, title);
                double aSim = !string.IsNullOrEmpty(artist) ? Sim(candArtist, artist) : 1.0;
                if (tSim < 0.50 || (!string.IsNullOrEmpty(artist) && aSim < 0.35 && tSim < 0.85)) continue;

                double score = tSim * 50.0 + aSim * 30.0;
                if (!string.IsNullOrEmpty(targetAlbumLow) && !string.IsNullOrEmpty(candAlbum))
                    score += Sim(candAlbum, targetAlbumLow) * 20.0;
                if (t != null && t.Dur > 0 && dur > 0)
                {
                    if (durDiff <= 1.0) score += 20.0;
                    else if (durDiff <= 2.0) score += 15.0;
                    else score -= durDiff * 3.0;
                }
                if (timingType == "word") score += 15.0;
                else if (timingType == "line") score += 8.0;
                else score -= 5.0;

                string candLow = candTitle.ToLowerInvariant() + " " + candAlbum.ToLowerInvariant();
                foreach (string kw in LrcredModifiers)
                {
                    if (candLow.Contains(kw) && !targetTitleLow.Contains(kw) && !targetAlbumLow.Contains(kw))
                        score -= 30.0;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestUrl = lrcUrl;
                    bestTiming = timingType;
                }
            }

            if (bestUrl == null || bestScore <= 15.0) return;
            if (bestUrl.StartsWith("/")) bestUrl = "https://lrc.red" + bestUrl;
            string payload = Get(bestUrl, null, 6000);
            if (string.IsNullOrWhiteSpace(payload)) return;

            if (bestUrl.EndsWith(".lrc", StringComparison.OrdinalIgnoreCase) || (!payload.TrimStart().StartsWith("<") && Stamp.IsMatch(payload)))
            {
                if (Stamp.IsMatch(payload)) synced = payload;
                else plain = payload.Trim();
                return;
            }

            string lrc = TtmlToLrc(payload);
            if (!string.IsNullOrEmpty(lrc)) synced = lrc;
            else if (bestTiming == "none" || string.IsNullOrEmpty(lrc))
                plain = ExtractPlainFromTtml(payload);
        }
        catch { }
    }

    static void FetchUnison(Track t, List<Variant> vars, JavaScriptSerializer js, out string synced, out string plain)
    {
        synced = null;
        plain = null;
        List<string> urls = new List<string>();
        string vid = t != null ? t.VideoId : null;
        if (!string.IsNullOrEmpty(vid))
            urls.Add("https://unison.boidu.dev/lyrics?v=" + Uri.EscapeDataString(vid));

        int added = 0;
        foreach (Variant v in vars)
        {
            if (added >= 2) break;
            if (string.IsNullOrEmpty(v.Title)) continue;
            StringBuilder sb = new StringBuilder("https://unison.boidu.dev/lyrics?song=");
            sb.Append(Uri.EscapeDataString(v.Title));
            if (!string.IsNullOrEmpty(v.Artist)) sb.Append("&artist=").Append(Uri.EscapeDataString(v.Artist));
            if (t != null && !string.IsNullOrEmpty(t.Album)) sb.Append("&album=").Append(Uri.EscapeDataString(t.Album.Trim()));
            if (t != null && t.Dur > 0) sb.Append("&duration=").Append(t.Dur);
            urls.Add(sb.ToString());
            added++;
        }

        foreach (string url in urls)
        {
            try
            {
                string body = Get(url, null, 5500);
                Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
                if (root == null) continue;
                object okObj;
                if (root.TryGetValue("success", out okObj) && okObj is bool && !(bool)okObj) continue;
                Dictionary<string, object> data = root.ContainsKey("data") ? root["data"] as Dictionary<string, object> : null;
                if (data == null) continue;
                string rawLyrics = Str(data, "lyrics");
                if (string.IsNullOrWhiteSpace(rawLyrics)) continue;
                string fmt = (Str(data, "format") ?? "").ToLowerInvariant();
                if (fmt == "ttml" || (fmt == "" && rawLyrics.TrimStart().StartsWith("<")))
                {
                    string lrc = TtmlToLrc(rawLyrics);
                    if (!string.IsNullOrEmpty(lrc)) { synced = lrc; return; }
                    if (string.IsNullOrEmpty(plain)) plain = ExtractPlainFromTtml(rawLyrics);
                }
                else if (fmt == "lrc" || Stamp.IsMatch(rawLyrics))
                {
                    if (Stamp.IsMatch(rawLyrics)) { synced = rawLyrics; return; }
                    if (string.IsNullOrEmpty(plain)) plain = rawLyrics.Trim();
                }
                else if (string.IsNullOrEmpty(plain))
                {
                    plain = rawLyrics.Trim();
                }
            }
            catch { }
        }
    }

    static readonly object AppleTokLock = new object();
    static string appleMusicToken;

    static string GetAppleMusicToken()
    {
        lock (AppleTokLock)
        {
            if (!string.IsNullOrEmpty(appleMusicToken)) return appleMusicToken;
        }
        try
        {
            string html = Get("https://beta.music.apple.com", "https://beta.music.apple.com/", 5000);
            Match jsMatch = Regex.Match(html, @"/assets/index~[^/""']+\.js");
            if (!jsMatch.Success) return null;
            string jsBody = Get("https://beta.music.apple.com" + jsMatch.Value, "https://beta.music.apple.com/", 6000);
            Match tokMatch = Regex.Match(jsBody, @"eyJ[A-Za-z0-9\-_=]+\.[A-Za-z0-9\-_=]+\.[A-Za-z0-9\-_=]+");
            if (!tokMatch.Success) return null;
            lock (AppleTokLock) { appleMusicToken = tokMatch.Value; }
            return tokMatch.Value;
        }
        catch { return null; }
    }

    static string SearchAppleMusicId(Track t, List<Variant> vars, JavaScriptSerializer js)
    {
        string token = GetAppleMusicToken();
        if (string.IsNullOrEmpty(token)) return null;
        string title = vars.Count > 0 ? vars[0].Title : (t != null ? t.Title : "");
        string artist = vars.Count > 0 ? vars[0].Artist : (t != null ? t.Artist : "");
        string q = ((title ?? "") + " " + (artist ?? "")).Trim();
        if (q.Length == 0) return null;

        try
        {
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(
                "https://amp-api.music.apple.com/v1/catalog/us/search?term=" + Uri.EscapeDataString(q) +
                "&types=songs&limit=10&l=en-US&platform=web&format[resources]=map");
            rq.Headers["Authorization"] = "Bearer " + token;
            rq.Headers["Origin"] = "https://music.apple.com";
            rq.Referer = "https://music.apple.com/";
            rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:95.0) Gecko/20100101 Firefox/95.0";
            rq.Accept = "application/json";
            rq.Timeout = 5000;
            rq.ReadWriteTimeout = 5000;
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            string body;
            using (HttpWebResponse rs = (HttpWebResponse)rq.GetResponse())
            using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                body = sr.ReadToEnd();

            Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
            Dictionary<string, object> resObj = root != null && root.ContainsKey("resources") ? root["resources"] as Dictionary<string, object> : null;
            Dictionary<string, object> songsMap = resObj != null && resObj.ContainsKey("songs") ? resObj["songs"] as Dictionary<string, object> : null;
            if (songsMap == null) return null;

            string bestId = null;
            double bestScore = double.NegativeInfinity;
            foreach (KeyValuePair<string, object> kv in songsMap)
            {
                Dictionary<string, object> item = kv.Value as Dictionary<string, object>;
                Dictionary<string, object> attr = item != null && item.ContainsKey("attributes") ? item["attributes"] as Dictionary<string, object> : null;
                if (attr == null) continue;
                string candName = Str(attr, "name") ?? "";
                string candArtist = Str(attr, "artistName") ?? "";
                double ms = 0;
                object dm;
                if (attr.TryGetValue("durationInMillis", out dm))
                    double.TryParse(Convert.ToString(dm, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
                double diff = (t != null && t.Dur > 0 && ms > 0) ? Math.Abs(ms / 1000.0 - t.Dur) : 0;
                if (t != null && t.Dur > 0 && ms > 0 && diff > 8.0) continue;

                double tSim = Sim(candName, title);
                double aSim = !string.IsNullOrEmpty(artist) ? Sim(candArtist, artist) : 1.0;
                if (tSim < 0.50 || (!string.IsNullOrEmpty(artist) && aSim < 0.35 && tSim < 0.85)) continue;
                double sc = tSim * 80.0 + aSim * 50.0 - diff * 5.0;
                if (sc > bestScore) { bestScore = sc; bestId = kv.Key; }
            }
            return bestId;
        }
        catch (WebException wex)
        {
            HttpWebResponse hr = wex.Response as HttpWebResponse;
            if (hr != null && hr.StatusCode == HttpStatusCode.Unauthorized)
                lock (AppleTokLock) { appleMusicToken = null; }
            return null;
        }
        catch { return null; }
    }

    static void FetchPaxsenix(Track t, List<Variant> vars, JavaScriptSerializer js, out string synced, out string plain)
    {
        synced = null;
        plain = null;
        try
        {
            string appleId = SearchAppleMusicId(t, vars, js);
            if (string.IsNullOrEmpty(appleId)) return;
            string body = Get("https://lyrics.paxsenix.org/apple-music/lyrics?id=" + Uri.EscapeDataString(appleId), null, 4500);
            Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
            if (root == null) return;

            string ttml = Str(root, "ttmlContent");
            if (!string.IsNullOrWhiteSpace(ttml))
            {
                string lrc = TtmlToLrc(ttml);
                if (!string.IsNullOrEmpty(lrc)) { synced = lrc; return; }
                plain = ExtractPlainFromTtml(ttml);
            }

            string elrc = Str(root, "elrcMultiPerson");
            if (string.IsNullOrWhiteSpace(elrc)) elrc = Str(root, "elrc");
            if (!string.IsNullOrWhiteSpace(elrc) && Stamp.IsMatch(elrc)) { synced = elrc; return; }

            IEnumerable contentArr = root.ContainsKey("content") ? root["content"] as IEnumerable : null;
            if (contentArr != null)
            {
                StringBuilder lrcSb = new StringBuilder();
                StringBuilder plSb = new StringBuilder();
                string lType = Str(root, "type") ?? "";
                foreach (object lo in contentArr)
                {
                    Dictionary<string, object> ld = lo as Dictionary<string, object>;
                    if (ld == null) continue;
                    IEnumerable toks = ld.ContainsKey("text") ? ld["text"] as IEnumerable : null;
                    if (toks == null) continue;
                    StringBuilder lineText = new StringBuilder();
                    foreach (object to in toks)
                    {
                        Dictionary<string, object> td = to as Dictionary<string, object>;
                        string wt = td != null ? Str(td, "text") : null;
                        if (!string.IsNullOrEmpty(wt))
                        {
                            if (lineText.Length > 0) lineText.Append(' ');
                            lineText.Append(wt);
                        }
                    }
                    string lt = lineText.ToString().Trim();
                    if (lt.Length == 0) continue;
                    plSb.Append(lt).Append('\n');
                    object tsObj;
                    long tsMs = 0;
                    if (ld.TryGetValue("timestamp", out tsObj))
                        long.TryParse(Convert.ToString(tsObj, CultureInfo.InvariantCulture), out tsMs);
                    if (string.Equals(lType, "Syllable", StringComparison.OrdinalIgnoreCase) || tsMs > 0)
                        AppendLrcLine(lrcSb, tsMs / 1000.0, lt);
                }
                if (lrcSb.Length > 0 && Stamp.IsMatch(lrcSb.ToString())) { synced = lrcSb.ToString(); return; }
                if (string.IsNullOrEmpty(plain) && plSb.Length > 0) plain = plSb.ToString().Trim();
            }

            if (string.IsNullOrEmpty(plain))
            {
                string pl = Str(root, "plain");
                if (!string.IsNullOrWhiteSpace(pl)) plain = pl.Trim();
            }
        }
        catch { }
    }
}
