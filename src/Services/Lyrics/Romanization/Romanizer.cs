using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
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
        if (lines == null) return false;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i] != null && HasCjk(lines[i].Text)) return true;
        }
        return false;
    }

    static bool HasHangul(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if ((c >= 0xAC00 && c <= 0xD7AF) || (c >= 0x1100 && c <= 0x11FF) || (c >= 0x3130 && c <= 0x318F))
                return true;
        }
        return false;
    }

    static bool HasKana(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c >= 0x3040 && c <= 0x30FF) return true;
        }
        return false;
    }

    static string ComputeLinesHash(List<LyricLine> lines)
    {
        StringBuilder sb = new StringBuilder();
        if (lines != null)
        {
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                if (lines[i] != null && !string.IsNullOrEmpty(lines[i].Text))
                    sb.Append(lines[i].Text);
            }
        }
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
            StringBuilder hex = new StringBuilder(12);
            for (int i = 0; i < 6 && i < hash.Length; i++)
                hex.Append(hash[i].ToString("x2"));
            return hex.ToString();
        }
    }

    static string CachePath(Track t, List<LyricLine> lines)
    {
        string dir = System.IO.Path.Combine(Util.AppDataDir(), "lyrics");
        Directory.CreateDirectory(dir);
        string key = t != null ? (t.Artist + "|" + t.Title) : "";
        StringBuilder sb = new StringBuilder();
        foreach (char c in key) sb.Append(char.IsLetterOrDigit(c) && c < 128 ? c : '_');
        sb.Append('_').Append((uint)key.GetHashCode()).Append('_').Append(ComputeLinesHash(lines));
        return System.IO.Path.Combine(dir, sb + "_v15.rom");
    }

    static readonly object cacheLock = new object();

    static bool HasAnyWordRom(LyricLine l)
    {
        if (l == null || l.Words == null || l.Words.Count == 0) return false;
        for (int w = 0; w < l.Words.Count; w++)
        {
            if (l.Words[w] != null && !string.IsNullOrWhiteSpace(l.Words[w].Rom))
                return true;
        }
        return false;
    }

    static void AlignProviderRomToWords(LyricLine l, string fullRom)
    {
        if (l == null || l.Words == null || l.Words.Count == 0 || string.IsNullOrEmpty(fullRom)) return;
        if (HasAnyWordRom(l)) return;
        string[] toks = fullRom.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (toks.Length == 0) return;

        List<int> targetIdxs = new List<int>();
        for (int w = 0; w < l.Words.Count; w++)
        {
            LyricWord lw = l.Words[w];
            if (lw != null && HasCjk(lw.Text))
                targetIdxs.Add(w);
        }
        if (targetIdxs.Count == 0)
        {
            for (int w = 0; w < l.Words.Count; w++)
            {
                LyricWord lw = l.Words[w];
                if (lw != null && !string.IsNullOrWhiteSpace(lw.Text))
                    targetIdxs.Add(w);
            }
        }
        if (targetIdxs.Count == 0) return;

        int nTok = toks.Length;
        int nWord = targetIdxs.Count;
        for (int k = 0; k < nWord; k++)
        {
            LyricWord lw = l.Words[targetIdxs[k]];
            int s = (k * nTok) / nWord;
            int e = ((k + 1) * nTok) / nWord;
            if (e <= s) e = Math.Min(nTok, s + 1);
            if (s < nTok)
            {
                StringBuilder wb = new StringBuilder();
                for (int ti = s; ti < e; ti++)
                {
                    if (wb.Length > 0) wb.Append(' ');
                    wb.Append(toks[ti]);
                }
                string piece = wb.ToString().Trim();
                if (piece.Length > 0) lw.Rom = piece;
            }
        }
    }

    // Fills LyricLine.Rom in the background. Japanese, Chinese, and Korean are converted offline and instantly;
    // online transliteration is used as a fallback if available.
    public static void Apply(Track t, List<LyricLine> lines, Action onProgress)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                bool songHasKana = false;
                bool anyNeedsLocal = false;
                foreach (LyricLine l in lines)
                {
                    if (l == null) continue;
                    string txt = l.Text ?? "";
                    for (int cIdx = 0; cIdx < txt.Length; cIdx++)
                    {
                        char c = txt[cIdx];
                        if (c >= 0x3040 && c <= 0x30FF) songHasKana = true;
                    }
                    if (l.RomFromProvider && !string.IsNullOrEmpty(l.Rom))
                        AlignProviderRomToWords(l, l.Rom);
                    else if (HasCjk(txt))
                        anyNeedsLocal = true;
                }

                if (!anyNeedsLocal)
                {
                    if (onProgress != null) onProgress();
                    return;
                }

                // Check cache on disk first (keyed by track + lyric lines content hash)
                string cp = CachePath(t, lines);
                if (File.Exists(cp))
                {
                    string[] saved = File.ReadAllLines(cp, Encoding.UTF8);
                    if (saved.Length == lines.Count)
                    {
                        for (int i = 0; i < saved.Length; i++)
                        {
                            if (lines[i] == null) continue;
                            if (lines[i].RomFromProvider && !string.IsNullOrEmpty(lines[i].Rom))
                                continue;
                            lines[i].Rom = saved[i].Length == 0 ? null : saved[i];
                            if (lines[i].Words != null && lines[i].Words.Count > 0 && HasCjk(lines[i].Text))
                            {
                                if (!string.IsNullOrEmpty(lines[i].Rom))
                                {
                                    AlignProviderRomToWords(lines[i], lines[i].Rom);
                                }
                                else
                                {
                                    bool lHangul = HasHangul(lines[i].Text);
                                    bool lKana = HasKana(lines[i].Text);
                                    if (!(!lHangul && (lKana || songHasKana)))
                                        PopulateWordRomanization(lines[i], false, lines[i].Rom);
                                }
                            }
                        }
                        if (onProgress != null) onProgress();
                        return;
                    }
                }

                if (songHasKana)
                    KuromojiTokenizer.TryLoadIfInstalled();

                bool neededOnline = false;
                List<int> jpOnlineRefine = new List<int>();
                for (int i = 0; i < lines.Count; i++)
                {
                    LyricLine l = lines[i];
                    if (l == null || (l.RomFromProvider && !string.IsNullOrEmpty(l.Rom)) || !HasCjk(l.Text)) continue;

                    string lt = l.Text ?? "";
                    bool lineKana = HasKana(lt);
                    bool lineHangul = HasHangul(lt);
                    bool useJp = false;

                    string rom = null;
                    if (lineHangul && !lineKana)
                    {
                        rom = Local(lt);
                    }
                    else if (lineKana || (songHasKana && JpRomaji.Available))
                    {
                        useJp = true;
                        rom = JpRomaji.Convert(lt);
                    }
                    else
                    {
                        // Chinese / Hanzi without kana
                        if (MandarinRomanizer.Available)
                        {
                            rom = MandarinRomanizer.Convert(lt);
                        }
                        if (string.IsNullOrEmpty(rom) && JpRomaji.Available && songHasKana)
                        {
                            useJp = true;
                            rom = JpRomaji.Convert(lt);
                        }
                        if (string.IsNullOrEmpty(rom))
                        {
                            neededOnline = true;
                        }
                    }

                    if (!string.IsNullOrEmpty(rom) && rom != lt)
                    {
                        l.Rom = rom;
                        PopulateWordRomanization(l, useJp, rom);
                    }
                    if (useJp && (string.IsNullOrEmpty(l.Rom) || HasCjk(l.Rom) || HasMissingCjkWordRom(l)))
                    {
                        jpOnlineRefine.Add(i);
                        neededOnline = true;
                    }
                }

                if (onProgress != null) onProgress();

                if (songHasKana && !KuromojiTokenizer.IsLoaded)
                {
                    if (KuromojiTokenizer.EnsureInstalledAndLoaded())
                    {
                        jpOnlineRefine.Clear();
                        neededOnline = false;
                        for (int i = 0; i < lines.Count; i++)
                        {
                            LyricLine l = lines[i];
                            if (l == null || (l.RomFromProvider && !string.IsNullOrEmpty(l.Rom)) || !HasCjk(l.Text)) continue;
                            string lt = l.Text ?? "";
                            bool lineKana = HasKana(lt);
                            bool lineHangul = HasHangul(lt);
                            if (lineHangul && !lineKana) continue;
                            if (!lineKana && !songHasKana) continue;

                            string rom = JpRomaji.Convert(lt);
                            if (!string.IsNullOrEmpty(rom) && rom != lt)
                            {
                                l.Rom = rom;
                                PopulateWordRomanization(l, true, rom);
                            }
                            if (string.IsNullOrEmpty(l.Rom) || HasCjk(l.Rom) || HasMissingCjkWordRom(l))
                            {
                                jpOnlineRefine.Add(i);
                                neededOnline = true;
                            }
                        }
                        if (onProgress != null) onProgress();
                    }
                }

                // Online fallback for Chinese lines or Japanese lines containing rare/unknown kanji
                if (neededOnline)
                {
                    for (int idx = 0; idx < jpOnlineRefine.Count; idx++)
                    {
                        int i = jpOnlineRefine[idx];
                        LyricLine l = lines[i];
                        if (l == null || (l.RomFromProvider && !string.IsNullOrEmpty(l.Rom)) || string.IsNullOrEmpty(l.Text)) continue;
                        string r = null;
                        try { r = Online(l.Text, "ja"); } catch { }
                        if (!string.IsNullOrEmpty(r) && !HasCjk(r) && r != l.Text)
                        {
                            l.Rom = r;
                            AlignOnlineRomToWords(l, r);
                        }
                    }
                    for (int i = 0; i < lines.Count; i++)
                    {
                        LyricLine l = lines[i];
                        if (l == null || (l.RomFromProvider && !string.IsNullOrEmpty(l.Rom)) || !HasCjk(l.Text) || !string.IsNullOrEmpty(l.Rom)) continue;
                        string r = null;
                        try { r = Online(l.Text, "auto"); } catch { }
                        if (!string.IsNullOrEmpty(r) && r != l.Text)
                        {
                            l.Rom = r;
                            PopulateWordRomanization(l, false, r);
                        }
                    }
                    if (onProgress != null) onProgress();
                }

                // Cache romanized lines (only persist Japanese cache once Kuromoji is loaded)
                if (!songHasKana || KuromojiTokenizer.IsLoaded)
                {
                    try
                    {
                        StringBuilder sb = new StringBuilder();
                        foreach (LyricLine l in lines) sb.Append((l.Rom ?? "").Replace("\r", " ").Replace("\n", " ")).Append('\n');
                        lock (cacheLock) { File.WriteAllText(cp, sb.ToString(), Encoding.UTF8); }
                    }
                    catch { }
                }
            }
            catch { }
        });
    }

    public static void PopulateWordRomanization(LyricLine l, bool useJp, string romText)
    {
        if (l == null || string.IsNullOrEmpty(l.Text) || !HasCjk(l.Text)) return;
        try
        {
            if (string.IsNullOrEmpty(l.Rom) && !string.IsNullOrEmpty(romText))
                l.Rom = romText;

            // If line has existing word-level timing, annotate words contextually without splitting compounds
            if (l.Words != null && l.Words.Count > 0)
            {
                if (useJp && JpRomaji.Available)
                {
                    List<string> segs = new List<string>(l.Words.Count);
                    for (int w = 0; w < l.Words.Count; w++)
                        segs.Add(l.Words[w] != null ? (l.Words[w].Text ?? "") : "");
                    string[] aligned = JpRomaji.ConvertWordsAligned(segs);
                    for (int w = 0; w < l.Words.Count && w < aligned.Length; w++)
                    {
                        if (l.Words[w] != null && !string.IsNullOrEmpty(aligned[w]))
                            l.Words[w].Rom = aligned[w];
                    }
                    return;
                }
                for (int w = 0; w < l.Words.Count; w++)
                {
                    LyricWord word = l.Words[w];
                    if (word == null || string.IsNullOrEmpty(word.Text)) continue;
                    if (!HasCjk(word.Text)) continue;
                    word.Rom = null;
                    if (HasHangul(word.Text))
                    {
                        string wr = Local(word.Text);
                        if (!string.IsNullOrEmpty(wr) && wr != word.Text) word.Rom = wr;
                    }
                    else
                    {
                        string wr = MandarinRomanizer.Available ? MandarinRomanizer.Convert(word.Text) : null;
                        if (string.IsNullOrEmpty(wr))
                        {
                            string loc = Local(word.Text);
                            if (!string.IsNullOrEmpty(loc) && loc != word.Text) wr = loc;
                        }
                        if (!string.IsNullOrEmpty(wr)) word.Rom = wr;
                    }
                }
            }
        }
        catch { }
    }

    static bool HasMissingCjkWordRom(LyricLine l)
    {
        if (l == null || l.Words == null || l.Words.Count == 0) return false;
        for (int w = 0; w < l.Words.Count; w++)
        {
            LyricWord lw = l.Words[w];
            if (lw != null && HasCjk(lw.Text) && (string.IsNullOrEmpty(lw.Rom) || HasCjk(lw.Rom)))
                return true;
        }
        return false;
    }

    static void AlignOnlineRomToWords(LyricLine l, string fullRom)
    {
        if (l == null || l.Words == null || l.Words.Count == 0 || string.IsNullOrEmpty(fullRom)) return;
        string[] toks = fullRom.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (toks.Length == 0) return;

        List<int> cjkIdxs = new List<int>();
        for (int w = 0; w < l.Words.Count; w++)
        {
            LyricWord lw = l.Words[w];
            if (lw != null && HasCjk(lw.Text))
                cjkIdxs.Add(w);
        }
        if (cjkIdxs.Count == 0) return;

        int nTok = toks.Length;
        int nWord = cjkIdxs.Count;
        for (int k = 0; k < nWord; k++)
        {
            LyricWord lw = l.Words[cjkIdxs[k]];
            if (!string.IsNullOrEmpty(lw.Rom) && !HasCjk(lw.Rom) && nWord != nTok)
                continue;
            int s = (k * nTok) / nWord;
            int e = ((k + 1) * nTok) / nWord;
            if (e <= s) e = Math.Min(nTok, s + 1);
            if (s < nTok)
            {
                StringBuilder wb = new StringBuilder();
                for (int ti = s; ti < e; ti++)
                {
                    if (wb.Length > 0) wb.Append(' ');
                    wb.Append(toks[ti]);
                }
                string piece = wb.ToString().Trim();
                if (piece.Length > 0) lw.Rom = piece;
            }
        }
    }

    static string Online(string text)
    {
        return Online(text, "auto");
    }

    static string Online(string text, string srcLang)
    {
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(
            "https://translate.googleapis.com/translate_a/single?client=gtx&sl=" + Uri.EscapeDataString(srcLang ?? "auto") + "&tl=en&dt=t&dt=rm&q=" + Uri.EscapeDataString(text));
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
                     "ぁa ぃi ぅu ぇe ぉo ゎwa ゐi ゑe";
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
