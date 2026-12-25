using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

static partial class LyricsService
{
    // ---------- title clean-up, cover regex & fuzzy matching ----------
    static readonly Regex BracketJunk = new Regex(
        @"\s*[\(\[\{（【「『〈《][^\)\]\}）】」』〉》]*?(official|music\s*video|\bmv\b|m/v|lyric|audio|video|visuali[sz]er|\bhd\b|\bhq\b|4k|full\s*(ver|song|album)?|ver\.?|version|cover|utaite|歌ってみた|うたってみた|弾き語り|カバー|翻唱|커버|公式|フル|short|live|remaster|remastered|\bpv\b|ミュージックビデオ|歌詞|lyrics?|acoustic|piano|vocal|band|english|japanese|korean|indonesian|female|male|tribute|prod\.|arr\.|arrangement|romaji|subbed|english\s*sub|tv\s*size|inst\.?)[^\)\]\}）】」』〉》]*?[\)\]\}）】」』〉》]",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex FeatPart = new Regex(@"\s*[\(\[（]?\s*(feat\.?|ft\.?|featuring)\s+[^\)\]）]*[\)\]）]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Quoted = new Regex(@"[「『""“]([^」』""”]{2,})[」』""”]", RegexOptions.Compiled);
    static readonly Regex Tail = new Regex(@"\s*[\|｜/／]\s*[^\|｜/／]*$", RegexOptions.Compiled);
    static readonly Regex CoverHintRegex = new Regex(
        @"(?:\b(?:cover(?:ed)?(?:\s+by)?|utaite|tribute|rendition|(?:acoustic|piano|vocal|rock|metal|band|english|japanese|korean|indonesian|female|male|guitar)\s+(?:cover|ver(?:sion)?))\b|歌ってみた|うたってみた|カバー|弾き語り|翻唱|커버|불러보았다)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex CoverSuffixRegex = new Regex(
        @"(?:\s*[-–—/|｜／]\s*(?:cover(?:ed)?(?:\s+by\b.*)?|utaite.*|tribute.*|歌ってみた.*|うたってみた.*|カバー.*|弾き語り.*|翻唱.*|커버.*|불러보았다.*)|\s+(?:cover(?:ed)?\s+by\b.*|歌ってみた.*|うたってみた.*|翻唱.*|커버.*))$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex VersionSuffixRegex = new Regex(
        @"\s*[-–—]\s*(?:remaster(?:ed)?(?:\s*\d{2,4})?|\d{4}\s*remaster(?:ed)?|radio\s*edit|single\s*ver(?:sion)?|album\s*ver(?:sion)?|full\s*ver(?:sion)?|original\s*mix)[\s\-–—]*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex BilingualParenRegex = new Regex(@"[\(\[（]([^\)\]）]{2,})[\)\]）]", RegexOptions.Compiled);
    static readonly Regex DisqualifyingVariantRegex = new Regex(
        @"\b(instrumental|karaoke|off\s*vocal|slowed|sped\s*up|speed\s*up|nightcore|8d|remix|mashup|medley|piano\s*tutorial|synthesia)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static string NormalizeUnicode(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        try
        {
            string d = s.Normalize(NormalizationForm.FormD);
            StringBuilder sb = new StringBuilder(d.Length);
            for (int i = 0; i < d.Length; i++)
            {
                char ch = d[i];
                int code = (int)ch;
                if (code >= 0x0300 && code <= 0x036F) continue;
                if (code == 0x200B || code == 0x200C || code == 0x200D || code == 0xFEFF) continue;
                sb.Append(ch);
            }
            return sb.ToString().Normalize(NormalizationForm.FormKC);
        }
        catch { return s; }
    }

    public static bool IsLikelyCover(string title)
    {
        if (string.IsNullOrEmpty(title)) return false;
        return CoverHintRegex.IsMatch(NormalizeUnicode(title));
    }

    static bool IsDisqualifiedVariant(string queryTitle, string candidateTitle)
    {
        string qt = NormalizeUnicode(queryTitle ?? "");
        string ct = NormalizeUnicode(candidateTitle ?? "");
        MatchCollection mc = DisqualifyingVariantRegex.Matches(ct);
        for (int i = 0; i < mc.Count; i++)
        {
            string kw = mc[i].Value;
            if (!Regex.IsMatch(qt, @"\b" + Regex.Escape(kw) + @"\b", RegexOptions.IgnoreCase))
                return true;
        }
        return false;
    }

    static string CleanTitle(string t)
    {
        string s = NormalizeUnicode(t ?? "");
        s = BracketJunk.Replace(s, "");
        s = FeatPart.Replace(s, "");
        s = CoverSuffixRegex.Replace(s, "");
        s = VersionSuffixRegex.Replace(s, "");
        s = Regex.Replace(s, @"\s{2,}", " ").Trim(' ', '-', '–', '—', '|', '/');
        return s;
    }

    static string CleanCoreTitle(string t)
    {
        string s = CleanTitle(t);
        s = CoverHintRegex.Replace(s, " ");
        s = Regex.Replace(s, @"\s{2,}", " ").Trim(' ', '-', '–', '—', '|', '/', ':');
        return s;
    }

    public static string CleanSearchTitle(string rawTitle, string rawArtist)
    {
        string artist = CleanArtist(rawArtist);
        string clean = CleanCoreTitle(rawTitle ?? "");
        if (!string.IsNullOrEmpty(artist))
        {
            clean = Regex.Replace(clean, @"^[【\[（(]([^】\]）)]+)[】\]）)]\s*", delegate(Match m)
            {
                return (Sim(m.Groups[1].Value, artist) >= 0.55 || IsLikelyCover(rawTitle)) ? "" : m.Value;
            }).Trim();
        }
        string[] parts = Regex.Split(clean, @"\s+[-–—/｜|]\s+");
        if (parts.Length == 2)
        {
            if (!string.IsNullOrEmpty(artist) && Sim(parts[0], artist) >= 0.55) clean = parts[1].Trim();
            else if (!string.IsNullOrEmpty(artist) && Sim(parts[1], artist) >= 0.55) clean = parts[0].Trim();
        }
        Match q = Quoted.Match(clean);
        if (q.Success && (q.Value.Length >= clean.Length - 2 || clean.Length > q.Groups[1].Value.Length + 6))
            clean = q.Groups[1].Value.Trim();
        return string.IsNullOrEmpty(clean) ? (rawTitle ?? "").Trim() : clean;
    }

    static string CleanArtist(string a)
    {
        string s = NormalizeUnicode(a ?? "");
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
        bool isCover = IsLikelyCover(title);
        add(t.Artist, title);
        string clean = CleanCoreTitle(title);
        // a leading "【Ado】" that repeats the artist name (or cover artist tag)
        clean = Regex.Replace(clean, @"^[【\[（(]([^】\]）)]+)[】\]）)]\s*", delegate(Match m)
        {
            return (Sim(m.Groups[1].Value, artist) >= 0.55 || isCover) ? "" : m.Value;
        }).Trim();
        add(artist, clean);
        // "Artist - Song" / "Song - Artist" / "Song / OriginalArtist"
        string[] parts = Regex.Split(clean, @"\s+[-–—/｜|]\s+");
        if (parts.Length == 2)
        {
            if (Sim(parts[0], artist) >= 0.55) add(artist, parts[1]);
            else if (Sim(parts[1], artist) >= 0.55) add(artist, parts[0]);
            else
            {
                if (artist.Length > 0)
                {
                    add(artist, parts[0]);
                    add(artist, parts[1]);
                }
                add(parts[0], parts[1]);
                add(parts[1], parts[0]);
                if (isCover)
                {
                    add("", parts[0]);
                    add("", parts[1]);
                }
            }
        }
        // 「Song」 style titles
        Match q = Quoted.Match(clean);
        if (q.Success) add(artist, q.Groups[1].Value);
        // Bilingual parenthetical alternate titles e.g. "夜に駆ける (Racing into the Night)"
        MatchCollection bm = BilingualParenRegex.Matches(clean);
        if (bm.Count > 0)
        {
            string mainOnly = BilingualParenRegex.Replace(clean, " ").Trim();
            mainOnly = Regex.Replace(mainOnly, @"\s{2,}", " ").Trim(' ', '-', '–', '—', '|', '/');
            if (mainOnly.Length > 0 && mainOnly != clean) add(artist, mainOnly);
            for (int bi = 0; bi < bm.Count; bi++)
            {
                string alt = bm[bi].Groups[1].Value.Trim();
                if (alt.Length >= 2 && !CoverHintRegex.IsMatch(alt) && !DisqualifyingVariantRegex.IsMatch(alt))
                    add(artist, alt);
            }
        }
        // "Song | Artist" / "Song / Artist": keep the front part
        string front = Tail.Replace(clean, "").Trim();
        if (front.Length > 0 && front != clean) add(artist, front);
        if (ContainsCjk(clean))
        {
            string romTitle = (JpRomaji.Convert(clean) ?? "").Trim();
            romTitle = Regex.Replace(romTitle, @"\s+", " ").Trim(' ', ',', '.', '-', '!', '?');
            if (romTitle.Length >= 2 && !ContainsCjk(romTitle) &&
                !string.Equals(romTitle, clean, StringComparison.OrdinalIgnoreCase))
                add(artist, romTitle);
        }
        if (artist.Length == 0) add("", clean);
        return res;
    }

    static bool ContainsCjk(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++)
        {
            int c = (int)s[i];
            if ((c >= 0x3040 && c <= 0x30FF) || (c >= 0x4E00 && c <= 0x9FFF) || (c >= 0xAC00 && c <= 0xD7AF))
                return true;
        }
        return false;
    }

    static bool HasEnoughTitleContent(string s)
    {
        string n = NormWords(s);
        if (n.Length == 0) return false;
        string compact = n.Replace(" ", "");
        return ContainsCjk(compact) ? compact.Length >= 2 : compact.Length >= 3;
    }

    static string NormWords(string s)
    {
        string norm = NormalizeUnicode(s ?? "");
        StringBuilder sb = new StringBuilder(norm.Length);
        foreach (char c in norm.ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    static int LevDist(string a, string b)
    {
        int[] prev = new int[b.Length + 1];
        int[] cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            int[] tmp = prev; prev = cur; cur = tmp;
        }
        return prev[b.Length];
    }

    static double DiceBigram(string a, string b)
    {
        if (a.Length < 2 || b.Length < 2) return a == b ? 1.0 : 0.0;
        Dictionary<string, int> counts = new Dictionary<string, int>();
        for (int i = 0; i < a.Length - 1; i++)
        {
            string bg = a.Substring(i, 2);
            int cur;
            counts.TryGetValue(bg, out cur);
            counts[bg] = cur + 1;
        }
        int inter = 0;
        for (int i = 0; i < b.Length - 1; i++)
        {
            string bg = b.Substring(i, 2);
            int cur;
            if (counts.TryGetValue(bg, out cur) && cur > 0)
            {
                inter++;
                counts[bg] = cur - 1;
            }
        }
        return (2.0 * inter) / ((a.Length - 1) + (b.Length - 1));
    }

    static double FuzzyPairSim(string x, string y)
    {
        if (x.Length == 0 || y.Length == 0) return 0;
        if (x == y) return 1.0;
        string xs = x.Replace(" ", ""), ys = y.Replace(" ", "");
        if (xs == ys) return 0.98;

        double best = 0.0;
        string shorter = xs.Length <= ys.Length ? xs : ys;
        string longer = xs.Length <= ys.Length ? ys : xs;
        bool longEnough = ContainsCjk(shorter) ? shorter.Length >= 2 : shorter.Length >= 4;
        if (longEnough && longer.Contains(shorter))
        {
            double ratio = (double)shorter.Length / Math.Max(1, longer.Length);
            if (ratio >= 0.55)
                best = Math.Max(best, 0.85 + 0.10 * ratio);
            else if (ratio >= 0.35)
                best = Math.Max(best, 0.55 + 0.35 * ratio);
        }

        HashSet<string> wa = new HashSet<string>(x.Split(' ')), wb = new HashSet<string>(y.Split(' '));
        int inter = 0;
        foreach (string w in wa) if (wb.Contains(w)) inter++;
        if (inter > 0)
            best = Math.Max(best, (double)inter / (wa.Count + wb.Count - inter));

        if (xs.Length >= 3 && ys.Length >= 3)
        {
            int maxLen = Math.Max(xs.Length, ys.Length);
            double levSim = 1.0 - (double)LevDist(xs, ys) / maxLen;
            best = Math.Max(best, levSim);
        }
        if (xs.Length >= 2 && ys.Length >= 2)
        {
            double dice = DiceBigram(xs, ys);
            best = Math.Max(best, dice);
        }
        return best;
    }

    // 0..1 how alike two names are
    static double Sim(string a, string b)
    {
        return FuzzyPairSim(NormWords(a), NormWords(b));
    }

    public static double FuzzyTitleSim(string a, string b)
    {
        double raw = FuzzyPairSim(NormWords(a), NormWords(b));
        double core = FuzzyPairSim(NormWords(CleanCoreTitle(a)), NormWords(CleanCoreTitle(b)));
        return Math.Max(raw, core);
    }

    static string PlainCacheFile(Track t) { return CacheFile(t).Substring(0, CacheFile(t).Length - 4) + ".txt"; }

    delegate LyricsResult SyncedProviderWorker(JavaScriptSerializer js, ref string localPlain);

    static bool HasWordSync(LyricsResult r)
    {
        if (r == null || r.Lines == null) return false;
        int cnt = 0;
        for (int i = 0; i < r.Lines.Count; i++)
        {
            LyricLine ln = r.Lines[i];
            if (ln != null && ln.Words != null && ln.Words.Count > 0)
            {
                cnt++;
                if (cnt >= 2) return true;
            }
        }
        return false;
    }

    static bool HasAnyCjkLine(LyricsResult r)
    {
        if (r == null || r.Lines == null) return false;
        for (int i = 0; i < r.Lines.Count; i++)
        {
            LyricLine ln = r.Lines[i];
            if (ln != null && Romanizer.HasCjk(ln.Text)) return true;
        }
        return false;
    }

    static bool HasProviderRom(LyricsResult r)
    {
        if (r == null || r.Lines == null) return false;
        for (int i = 0; i < r.Lines.Count; i++)
        {
            LyricLine ln = r.Lines[i];
            if (ln != null && ln.RomFromProvider && !string.IsNullOrEmpty(ln.Rom)) return true;
        }
        return false;
    }

    static int ResultRank(LyricsResult r)
    {
        if (r == null) return 0;
        return 1 + (HasWordSync(r) ? 2 : 0) + (HasProviderRom(r) ? 3 : 0);
    }

    static void SaveSyncedCache(Track t, LyricsResult r)
    {
        if (t == null || r == null || string.IsNullOrEmpty(r.RawText)) return;
        try
        {
            string raw = r.RawText.Replace("[x-ml-v:4]\n", "").Replace("[x-ml-v:4]", "")
                                  .Replace("[x-ml-v:3]\n", "").Replace("[x-ml-v:3]", "")
                                  .Replace("[x-ml-v:2]\n", "").Replace("[x-ml-v:2]", "");
            File.WriteAllText(CacheFile(t), "[x-ml-v:4]\n" + raw.TrimStart('\r', '\n'), Encoding.UTF8);
        }
        catch { }
    }

    static LyricsResult RunProviderRace(List<SyncedProviderWorker> workers, int maxWaitMs, bool preferWordSync, ref string plain)
    {
        if (workers == null || workers.Count == 0) return null;
        object gate = new object();
        LyricsResult best = null;
        int bestRank = 0;
        string bestPlain = null;
        int remaining = workers.Count;

        for (int i = 0; i < workers.Count; i++)
        {
            SyncedProviderWorker w = workers[i];
            ThreadPool.QueueUserWorkItem(delegate
            {
                string localPlain = null;
                LyricsResult hit = null;
                try
                {
                    lock (gate)
                    {
                        if (bestRank >= 6 || (bestRank >= 3 && best != null && !HasAnyCjkLine(best)) || (!preferWordSync && best != null))
                            return;
                    }
                    JavaScriptSerializer wjs = Util.NewJson();
                    hit = w(wjs, ref localPlain);
                }
                catch { }
                finally
                {
                    lock (gate)
                    {
                        if (hit != null)
                        {
                            int rk = ResultRank(hit);
                            if (rk > bestRank)
                            {
                                best = hit;
                                bestRank = rk;
                            }
                        }
                        if (string.IsNullOrEmpty(bestPlain) && !string.IsNullOrEmpty(localPlain)) bestPlain = localPlain;
                        remaining--;
                        Monitor.PulseAll(gate);
                    }
                }
            });
        }

        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        int graceDeadline = Math.Min(maxWaitMs, 5500);
        lock (gate)
        {
            while (remaining > 0)
            {
                if (bestRank >= 6 || (bestRank >= 3 && best != null && !HasAnyCjkLine(best)) || (!preferWordSync && best != null))
                    break;
                int limit = best != null ? graceDeadline : maxWaitMs;
                int left = limit - (int)sw.ElapsedMilliseconds;
                if (left <= 0) break;
                Monitor.Wait(gate, left);
            }
            if (string.IsNullOrEmpty(plain) && !string.IsNullOrEmpty(bestPlain)) plain = bestPlain;
            return best;
        }
    }

    static SyncedProviderWorker BuildProviderWorker(string name, Track t, List<Variant> vars, List<Variant> blVars)
    {
        switch (name)
        {
            case "BetterLyrics":
                if (!Allow(2)) return null;
                return delegate(JavaScriptSerializer wjs, ref string lp)
                {
                    string album = (t != null && !string.IsNullOrWhiteSpace(t.Album)) ? t.Album.Trim() : null;
                    int dur = t != null ? t.Dur : 0;
                    for (int vi = 0; vi < blVars.Count; vi++)
                    {
                        Variant v = blVars[vi];
                        if (string.IsNullOrEmpty(v.Artist)) continue;
                        string ttml = FetchBetterLyricsOnce(v.Title, v.Artist, dur, vi == 0 ? album : null, wjs);
                        if (string.IsNullOrEmpty(ttml) && vi == 0 && !string.IsNullOrEmpty(album))
                            ttml = FetchBetterLyricsOnce(v.Title, v.Artist, dur, null, wjs);
                        if (string.IsNullOrEmpty(ttml)) continue;
                        string lrc = TtmlToLrc(ttml);
                        if (!string.IsNullOrEmpty(lrc))
                        {
                            LyricsResult br = Synced(t, lrc, "BetterLyrics");
                            if (br != null) return br;
                        }
                        if (string.IsNullOrEmpty(lp))
                        {
                            string pt = ExtractPlainFromTtml(ttml);
                            if (!string.IsNullOrEmpty(pt)) lp = pt;
                        }
                    }
                    return null;
                };
            case "SimpMusic":
                if (!Allow(8) || t == null || string.IsNullOrEmpty(t.VideoId)) return null;
                return delegate(JavaScriptSerializer wjs, ref string lp)
                {
                    string sm = FetchSimpMusic(t, wjs);
                    return !string.IsNullOrEmpty(sm) ? Synced(t, sm, "SimpMusic") : null;
                };
            case "Paxsenix":
                if (!Allow(7)) return null;
                return delegate(JavaScriptSerializer wjs, ref string lp)
                {
                    string pxSynced = null, pxPlain = null;
                    FetchPaxsenix(t, vars, wjs, out pxSynced, out pxPlain);
                    if (!string.IsNullOrEmpty(pxSynced)) { LyricsResult r = Synced(t, pxSynced, "Paxsenix"); if (r != null) return r; }
                    if (string.IsNullOrEmpty(lp) && !string.IsNullOrEmpty(pxPlain)) lp = pxPlain;
                    return null;
                };
            case "lrc.red":
                if (!Allow(5)) return null;
                return delegate(JavaScriptSerializer wjs, ref string lp)
                {
                    foreach (Variant v in vars)
                    {
                        string lrSynced = null, lrPlain = null;
                        FetchLrcred(t, v.Artist, v.Title, wjs, out lrSynced, out lrPlain);
                        if (!string.IsNullOrEmpty(lrSynced)) { LyricsResult r = Synced(t, lrSynced, "lrc.red"); if (r != null) return r; }
                        if (string.IsNullOrEmpty(lp) && !string.IsNullOrEmpty(lrPlain)) lp = lrPlain;
                    }
                    return null;
                };
            case "Unison":
                if (!Allow(6)) return null;
                return delegate(JavaScriptSerializer wjs, ref string lp)
                {
                    string uSynced = null, uPlain = null;
                    FetchUnison(t, vars, wjs, out uSynced, out uPlain);
                    if (!string.IsNullOrEmpty(uSynced)) { LyricsResult r = Synced(t, uSynced, "Unison"); if (r != null) return r; }
                    if (string.IsNullOrEmpty(lp) && !string.IsNullOrEmpty(uPlain)) lp = uPlain;
                    return null;
                };
            case "LrcLib":
                if (!Allow(1)) return null;
                return delegate(JavaScriptSerializer wjs, ref string lp)
                {
                    foreach (Variant v in vars)
                    {
                        string s = null, p = null;
                        LrclibLookup(v.Artist, v.Title, t, wjs, out s, out p);
                        if (!string.IsNullOrEmpty(s)) { LyricsResult r = Synced(t, s, "LrcLib"); if (r != null) return r; }
                        if (string.IsNullOrEmpty(lp) && !string.IsNullOrEmpty(p)) lp = p;
                    }
                    return null;
                };
            case "KuGou":
                if (!Allow(4)) return null;
                return delegate(JavaScriptSerializer wjs, ref string lp)
                {
                    foreach (Variant v in vars)
                    {
                        string kg = FetchKugou(v.Artist, v.Title, t.Dur, wjs);
                        if (!string.IsNullOrEmpty(kg)) { LyricsResult r = Synced(t, kg, "KuGou"); if (r != null) return r; }
                    }
                    return null;
                };
            case "NetEase":
                if (!Allow(3)) return null;
                return delegate(JavaScriptSerializer wjs, ref string lp)
                {
                    foreach (Variant v in vars)
                    {
                        string ne = FetchNetease(v.Artist, v.Title, t.Dur, wjs);
                        if (!string.IsNullOrEmpty(ne)) { LyricsResult r = Synced(t, ne, "NetEase"); if (r != null) return r; }
                    }
                    return null;
                };
            default:
                return null;
        }
    }
}
