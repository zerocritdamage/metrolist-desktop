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

// ===============================================================
//  Romanization of Japanese / Korean / Chinese lyrics.
//  Online (Google's transliteration) gives properly spaced readings including kanji;
//  offline kana + hangul conversion is the fallback.
// ===============================================================
static class Romanizer
{
    public static bool IsCjk(char c)
    {
        return (c >= 0x3040 && c <= 0x30FF) || (c >= 0x3400 && c <= 0x9FFF) || (c >= 0xAC00 && c <= 0xD7AF) ||
               (c >= 0x1100 && c <= 0x11FF) || (c >= 0x3130 && c <= 0x318F);
    }

    public static bool HasCjk(string s)
    {
        if (s == null) return false;
        foreach (char c in s) if (IsCjk(c)) return true;
        return false;
    }

    public static bool NeedsRomanization(List<LyricLine> lines)
    {
        int n = 0;
        foreach (LyricLine l in lines) if (HasCjk(l.Text)) n++;
        return n >= 2;
    }

    static string CachePath(Track t)
    {
        string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist", "lyrics");
        Directory.CreateDirectory(dir);
        string key = (t.Artist + "|" + t.Title);
        StringBuilder sb = new StringBuilder();
        foreach (char c in key) sb.Append(char.IsLetterOrDigit(c) && c < 128 ? c : '_');
        sb.Append('_').Append((uint)key.GetHashCode());
        return System.IO.Path.Combine(dir, sb + ".rom");
    }

    static readonly object cacheLock = new object();

    // Fills LyricLine.Rom in the background. Japanese (with kanji) and Korean are converted offline and instantly;
    // only Chinese-only lyrics need the online transliteration.
    public static void Apply(Track t, List<LyricLine> lines, Action onProgress)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                bool kana = false, hangul = false;
                foreach (LyricLine l in lines)
                    foreach (char c in l.Text ?? "")
                    {
                        if ((c >= 0x3040 && c <= 0x30FF)) kana = true;
                        else if ((c >= 0xAC00 && c <= 0xD7AF) || (c >= 0x1100 && c <= 0x11FF) || (c >= 0x3130 && c <= 0x318F)) hangul = true;
                    }

                if (kana || hangul)
                {
                    foreach (LyricLine l in lines)
                    {
                        if (!HasCjk(l.Text)) continue;
                        string r = null;
                        try { r = kana && JpRomaji.Available ? JpRomaji.Convert(l.Text) : Local(l.Text); } catch { }
                        l.Rom = string.IsNullOrEmpty(r) || r == l.Text ? null : r;
                    }
                    if (onProgress != null) onProgress();
                    return;
                }

                // Chinese: online transliteration (cached on disk)
                string cp = CachePath(t);
                if (File.Exists(cp))
                {
                    string[] saved = File.ReadAllLines(cp, Encoding.UTF8);
                    if (saved.Length == lines.Count)
                    {
                        for (int i = 0; i < saved.Length; i++) lines[i].Rom = saved[i].Length == 0 ? null : saved[i];
                        if (onProgress != null) onProgress();
                        return;
                    }
                }
                int next = -1, doneCount = 0, online = 0;
                object lk = new object();
                ManualResetEvent all = new ManualResetEvent(false);
                int alive = 3;
                for (int w = 0; w < 3; w++)
                {
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        while (true)
                        {
                            int i;
                            lock (lk) { i = ++next; }
                            if (i >= lines.Count) break;
                            if (!HasCjk(lines[i].Text)) continue;
                            string r = null;
                            try { r = Online(lines[i].Text); } catch { }
                            lock (lk)
                            {
                                if (!string.IsNullOrEmpty(r)) { lines[i].Rom = r; online++; }
                                doneCount++;
                                if (doneCount % 8 == 0 && onProgress != null) onProgress();
                            }
                        }
                        if (Interlocked.Decrement(ref alive) == 0) all.Set();
                    });
                }
                all.WaitOne(45000);
                if (onProgress != null) onProgress();
                if (online > 0)
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (LyricLine l in lines) sb.Append((l.Rom ?? "").Replace("\r", " ").Replace("\n", " ")).Append('\n');
                    lock (cacheLock) { File.WriteAllText(cp, sb.ToString(), Encoding.UTF8); }
                }
            }
            catch { }
        });
    }

    static string Online(string text)
    {
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(
            "https://translate.googleapis.com/translate_a/single?client=gtx&sl=auto&tl=en&dt=t&dt=rm&q=" + Uri.EscapeDataString(text));
        rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36";
        rq.Timeout = 8000;
        rq.ReadWriteTimeout = 8000;
        string body;
        using (WebResponse rs = rq.GetResponse())
        using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
            body = sr.ReadToEnd();
        JavaScriptSerializer js = new JavaScriptSerializer();
        System.Collections.IList root = js.DeserializeObject(body) as System.Collections.IList;
        if (root == null || root.Count == 0) return null;
        System.Collections.IList segs = root[0] as System.Collections.IList;
        if (segs == null) return null;
        StringBuilder sb = new StringBuilder();
        foreach (object o in segs)
        {
            System.Collections.IList sa = o as System.Collections.IList;
            if (sa != null && sa.Count > 3 && sa[3] is string) sb.Append((string)sa[3]);
        }
        string r = sb.ToString().Trim();
        return r.Length == 0 ? null : r;
    }

    // ---------------------------------------------------------- offline kana / hangul
    static readonly Dictionary<char, string> Kana = BuildKana();

    static Dictionary<char, string> BuildKana()
    {
        string src = "あa いi うu えe おo かka きki くku けke こko さsa しshi すsu せse そso たta ちchi つtsu てte とto なna にni ぬnu ねne のno " +
                     "はha ひhi ふfu へhe ほho まma みmi むmu めme もmo やya ゆyu よyo らra りri るru れre ろro わwa をo んn " +
                     "がga ぎgi ぐgu げge ごgo ざza じji ずzu ぜze ぞzo だda ぢji づzu でde どdo ばba びbi ぶbu べbe ぼbo ぱpa ぴpi ぷpu ぺpe ぽpo ゔvu " +
                     "ぁa ぃi ぅu ぇe ぉo ゎwa";
        Dictionary<char, string> d = new Dictionary<char, string>();
        foreach (string p in src.Split(' ')) d[p[0]] = p.Substring(1);
        return d;
    }

    static char ToHira(char c)
    {
        if (c >= 0x30A1 && c <= 0x30F6) return (char)(c - 0x60);
        return c;
    }

    public static string Local(string text)
    {
        StringBuilder sb = new StringBuilder();
        bool geminate = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c >= 0xAC00 && c <= 0xD7A3) { sb.Append(Hangul(c)); continue; }
            char h = ToHira(c);
            if (h == 'っ')
            {
                geminate = true;
                continue;
            }
            if (h == 'ー')
            {
                if (sb.Length > 0 && "aiueo".IndexOf(sb[sb.Length - 1]) >= 0) sb.Append(sb[sb.Length - 1]);
                continue;
            }
            string r;
            if (Kana.TryGetValue(h, out r))
            {
                if (i + 1 < text.Length && "きぎしじちぢにひびぴみり".IndexOf(h) >= 0)
                {
                    char nx = ToHira(text[i + 1]);
                    if (nx == 'ゃ' || nx == 'ゅ' || nx == 'ょ')
                    {
                        string stem = r.Substring(0, r.Length - 1);
                        string v = nx == 'ゃ' ? "a" : (nx == 'ゅ' ? "u" : "o");
                        r = stem + (stem == "sh" || stem == "j" || stem == "ch" ? v : "y" + v);
                        i++;
                    }
                }
                if (geminate)
                {
                    r = (r.StartsWith("ch") ? "t" : r.Substring(0, 1)) + r;
                    geminate = false;
                }
                sb.Append(r);
                continue;
            }
            geminate = false;
            sb.Append(c);
        }
        return sb.ToString().Replace('\u3000', ' ');
    }

    static readonly string[] HL = { "g", "kk", "n", "d", "tt", "r", "m", "b", "pp", "s", "ss", "", "j", "jj", "ch", "k", "t", "p", "h" };
    static readonly string[] HV = { "a", "ae", "ya", "yae", "eo", "e", "yeo", "ye", "o", "wa", "wae", "oe", "yo", "u", "wo", "we", "wi", "yu", "eu", "ui", "i" };
    static readonly string[] HT = { "", "k", "kk", "ks", "n", "nj", "nh", "t", "l", "lk", "lm", "lb", "ls", "lt", "lp", "lh", "m", "p", "ps", "t", "t", "ng", "t", "t", "k", "t", "p", "t" };

    static string Hangul(char c)
    {
        int s = c - 0xAC00;
        int l = s / 588, v = (s % 588) / 28, t = s % 28;
        return HL[l] + HV[v] + HT[t];
    }
}
