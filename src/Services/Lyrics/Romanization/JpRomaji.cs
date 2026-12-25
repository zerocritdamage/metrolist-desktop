using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

// ===============================================================
//  Japanese -> romaji with kanji readings, fully offline.
//  Uses data\jdict.txt (word / stem / single-kanji readings built from JMdict and KANJIDIC2,
//  (c) Electronic Dictionary Research and Development Group, CC BY-SA 4.0, see data\LICENSE-EDRDG.txt).
//  Longest dictionary match first, then verb stems with okurigana, then single kanji.
// ===============================================================
static partial class JpRomaji
{
    static volatile Dictionary<string, string> words = new Dictionary<string, string>();   // 幻想 -> げんそう
    static volatile Dictionary<string, string> stems = new Dictionary<string, string>();   // 行 -> い (行く)
    static volatile HashSet<string> kanaWords = new HashSet<string>();                     // ありがとう
    static volatile Dictionary<char, string[]> kanji = new Dictionary<char, string[]>();   // 愛 -> {あい, いと}
    static int maxWord = 1, maxStem = 1, maxKana = 1;
    static volatile bool loaded;
    static long lastUsedTicksUtc = 0L;
    static readonly object lk = new object();
    public static string DictPath = null;                                                  // tests can point this elsewhere

    const string Particles = "をはがにでとのもへやかねよぞ";
    static readonly Dictionary<string, string> lyricOverrides = BuildLyricOverrides();

    public static bool IsLoaded { get { return loaded; } }
    public static bool Available
    {
        get
        {
            if (loaded) return words.Count > 0 || KuromojiTokenizer.IsLoaded;
            return !string.IsNullOrEmpty(FindDictPath()) || KuromojiTokenizer.IsInstalled;
        }
    }

    static Dictionary<string, string> BuildLyricOverrides()
    {
        Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
        d["火床"] = "ひどこ";
        d["灯火"] = "ともしび";
        d["夜半"] = "よわ";
        d["花篝"] = "はなかがり";
        d["輝る"] = "てる";
        d["輝り"] = "てり";
        d["輝ら"] = "てら";
        d["輝れ"] = "てれ";
        d["輝っ"] = "てっ";
        d["赤々"] = "あかあか";
        d["青々"] = "あおあお";
        d["只中"] = "ただなか";
        d["荒ぶ"] = "すさぶ";
        d["荒び"] = "すさび";
        d["泡沫"] = "うたかた";
        d["設え"] = "しつらえ";
        d["設える"] = "しつらえる";
        d["燃ゆ"] = "もゆ";
        d["伸る"] = "のる";
        d["出づ"] = "いず";
        d["出づる"] = "いずる";
        d["聞ゆ"] = "きこゆ";
        d["聞ゆる"] = "きこゆる";
        d["思ほゆ"] = "おもほゆ";
        d["恐る"] = "おそる";
        d["愛おしき"] = "いとおしき";
        d["愛おしく"] = "いとおしく";
        d["愛おしい"] = "いとおしい";
        d["彼誰時"] = "かわたれどき";
        d["誰そ彼"] = "たそがれ";
        d["現世"] = "うつしよ";
        d["然り"] = "しかり";
        d["たまへ"] = "たまえ";
        d["たまふ"] = "たまう";
        d["給へ"] = "たまえ";
        d["給ふ"] = "たまう";
        d["給ひ"] = "たまい";
        d["過ぐ"] = "すぐ";
        d["過ぐる"] = "すぐる";
        d["ゐろは"] = "いろは";
        return d;
    }

    static void TouchLastUsed()
    {
        Interlocked.Exchange(ref lastUsedTicksUtc, DateTime.UtcNow.Ticks);
    }

    static string FindDictPath()
    {
        string path = DictPath;
        if (!string.IsNullOrEmpty(path))
            return File.Exists(path) ? path : null;
        try
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = new string[]
            {
                Path.Combine(Path.Combine(AppWindow.AppDir(), "data"), "jdict.txt"),
                Path.Combine(Path.Combine(AppWindow.SharedRuntimeDir(), "data"), "jdict.txt"),
                Path.GetFullPath(Path.Combine(exeDir, "..\\data\\jdict.txt")),
                Path.Combine(Path.Combine(exeDir, "data"), "jdict.txt")
            };
            foreach (string c in candidates)
                if (File.Exists(c)) return c;
        }
        catch { }
        return null;
    }

    public static bool Unload()
    {
        lock (lk)
        {
            if (!loaded) return false;
            words = new Dictionary<string, string>();
            stems = new Dictionary<string, string>();
            kanaWords = new HashSet<string>();
            kanji = new Dictionary<char, string[]>();
            maxWord = 1;
            maxStem = 1;
            maxKana = 1;
            loaded = false;
            Interlocked.Exchange(ref lastUsedTicksUtc, 0L);
            return true;
        }
    }

    public static bool UnloadIfIdle(TimeSpan maxIdle)
    {
        if (!loaded) return false;
        long last = Interlocked.Read(ref lastUsedTicksUtc);
        if (last > 0L && DateTime.UtcNow.Ticks - last >= maxIdle.Ticks)
            return Unload();
        return false;
    }

    static void EnsureLoaded()
    {
        TouchLastUsed();
        if (loaded) return;
        lock (lk)
        {
            TouchLastUsed();
            if (loaded) return;
            try
            {
                string path = FindDictPath();
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    loaded = true;
                    return;
                }
                Dictionary<string, string> nextWords = new Dictionary<string, string>();
                Dictionary<string, string> nextStems = new Dictionary<string, string>();
                HashSet<string> nextKana = new HashSet<string>();
                Dictionary<char, string[]> nextKanji = new Dictionary<char, string[]>();
                int mw = 1, ms = 1, mk = 1;
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 2) continue;
                    switch (p[0])
                    {
                        case "W": if (p.Length >= 3) { nextWords[p[1]] = p[2]; if (p[1].Length > mw) mw = p[1].Length; } break;
                        case "S": if (p.Length >= 3) { nextStems[p[1]] = p[2]; if (p[1].Length > ms) ms = p[1].Length; } break;
                        case "H": nextKana.Add(p[1]); if (p[1].Length > mk) mk = p[1].Length; break;
                        case "K": if (p.Length >= 4 && p[1].Length == 1) nextKanji[p[1][0]] = new string[] { p[2], p[3] }; break;
                    }
                }
                nextStems["燃"] = "も";
                nextStems["呆"] = "あき";
                nextWords["燃や"] = "もや";
                if (mw < 2) mw = 2;
                words = nextWords;
                stems = nextStems;
                kanaWords = nextKana;
                kanji = nextKanji;
                maxWord = mw;
                maxStem = ms;
                maxKana = mk;
            }
            catch { }
            loaded = true;
        }
    }

    static bool IsKanji(char c) { return (c >= 0x4E00 && c <= 0x9FFF) || (c >= 0x3400 && c <= 0x4DBF) || c == '々'; }
    static bool IsHira(char c) { return c >= 0x3041 && c <= 0x309F; }
    static bool IsKata(char c) { return (c >= 0x30A1 && c <= 0x30FA) || c == 'ー' || c == 'ヽ' || c == 'ヾ'; }
    static bool IsKana(char c) { return IsHira(c) || IsKata(c); }
    static bool IsHangul(char c) { return (c >= 0xAC00 && c <= 0xD7A3) || (c >= 0x1100 && c <= 0x11FF) || (c >= 0x3130 && c <= 0x318F); }
    static bool IsParticle(char c) { return Particles.IndexOf(c) >= 0; }

    static char ToHiraganaChar(char c)
    {
        if (c >= 0x30A1 && c <= 0x30F6) return (char)(c - 0x60);
        return c;
    }

    static string KatakanaToHiragana(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        char[] arr = s.ToCharArray();
        bool changed = false;
        for (int i = 0; i < arr.Length; i++)
        {
            char h = ToHiraganaChar(arr[i]);
            if (h != arr[i]) { arr[i] = h; changed = true; }
        }
        return changed ? new string(arr) : s;
    }

    static bool HasAnyKanji(string s)
    {
        for (int i = 0; i < s.Length; i++) if (IsKanji(s[i])) return true;
        return false;
    }

    static bool HasAnyKana(string s)
    {
        for (int i = 0; i < s.Length; i++) if (IsKana(s[i])) return true;
        return false;
    }

    static bool HasAnyHangul(string s)
    {
        for (int i = 0; i < s.Length; i++) if (IsHangul(s[i])) return true;
        return false;
    }

    static string Kana(string s) { return Romanizer.Local(s); }

    static string StripKun(string k)
    {
        int d = k.IndexOfAny(new char[] { '.', '-' });
        return d >= 0 ? k.Substring(0, d) : k;
    }

    static string ResolveIterationBase(char c)
    {
        string w;
        if (words.TryGetValue(c.ToString(), out w) && !string.IsNullOrEmpty(w))
            return w;
        string[] kd;
        if (kanji.TryGetValue(c, out kd))
        {
            string kun = StripKun(kd[1] ?? "");
            if (kun.Length > 0) return kun;
            if (!string.IsNullOrEmpty(kd[0])) return kd[0];
        }
        return null;
    }

    static bool StartsStandaloneKanjiWord(string text, int idx)
    {
        int n = text.Length;
        if (idx >= n || !IsKanji(text[idx])) return false;
        for (int len = Math.Min(maxWord, n - idx); len >= 2; len--)
            if (words.ContainsKey(text.Substring(idx, len))) return true;
        for (int len = Math.Min(maxStem, n - idx); len >= 1; len--)
        {
            int next = idx + len;
            if (next < n && IsHira(text[next]) && !IsParticle(text[next]) && stems.ContainsKey(text.Substring(idx, len)))
                return true;
        }
        return false;
    }

    // one line of lyrics -> romaji (null when there is nothing to romanize)
    public static string Convert(string text)
    {
        EnsureLoaded();
        List<string> toks;
        List<bool> glue;
        List<string> surfs;
        TokenizePhraseCore(text, out toks, out glue, out surfs);
        if (toks.Count == 0) return null;

        StringBuilder sb = new StringBuilder();
        for (int k = 0; k < toks.Count; k++)
        {
            if (k > 0 && !glue[k]) sb.Append(' ');
            sb.Append(toks[k]);
        }
        string r = sb.ToString().Trim();
        return r.Length == 0 ? null : r;
    }

    // Splits a phrase/line into natural Japanese lexical surface chunks (e.g. "あと、", "何回", "数えたら")
    // sharing Convert()'s exact dictionary/stem/particle boundaries, with spaces & closing punct attached cleanly.
    public static List<string> SplitPhraseSurfaces(string text)
    {
        EnsureLoaded();
        List<string> toks;
        List<bool> glue;
        List<string> surfs;
        TokenizePhraseCore(text, out toks, out glue, out surfs);
        return surfs;
    }

    sealed class KuroUnit
    {
        public string Surface;
        public int Start;
        public int Length;
        public string Pos1;
        public string Pos2;
        public string Kana;
        public string RomOverride;
        public bool GlueToPrev;
        public bool IsPunct;
    }

    static bool IsUnreadableKanjiToken(KuromojiToken t)
    {
        return t != null && !string.IsNullOrEmpty(t.Surface) &&
               (!t.IsKnown || string.IsNullOrEmpty(t.Reading) || t.Reading == "*") &&
               HasAnyKanji(t.Surface);
    }

    static string ResolveUnknownKanjiKana(string fullText, int start, int length)
    {
        string surf = fullText.Substring(start, length);
        string w;
        if (words.TryGetValue(surf, out w) && !string.IsNullOrEmpty(w))
            return w;

        string[] kd;
        if (length == 1)
        {
            bool prevK = start > 0 && IsKanji(fullText[start - 1]);
            bool nextK = start + 1 < fullText.Length && IsKanji(fullText[start + 1]) && !StartsStandaloneKanjiWord(fullText, start + 1);
            bool adjK = prevK || nextK;
            if (kanji.TryGetValue(surf[0], out kd))
            {
                string kun = StripKun(kd[1] ?? "");
                string on = kd[0] ?? "";
                string r = (!adjK && kun.Length > 0) ? kun : (on.Length > 0 ? on : kun);
                return r.Length > 0 ? r : null;
            }
            return null;
        }

        StringBuilder sb = new StringBuilder();
        string prevPart = "";
        for (int i = 0; i < surf.Length; i++)
        {
            char ch = surf[i];
            if (ch == '々' && prevPart.Length > 0)
            {
                sb.Append(prevPart);
                continue;
            }
            if (kanji.TryGetValue(ch, out kd))
            {
                string on = kd[0] ?? "";
                string kun = StripKun(kd[1] ?? "");
                string part = on.Length > 0 ? on : kun;
                if (part.Length == 0) return null;
                sb.Append(part);
                prevPart = part;
            }
            else if (IsKana(ch))
            {
                sb.Append(ch);
                prevPart = ch.ToString();
            }
            else
            {
                return null;
            }
        }
        return sb.Length > 0 ? sb.ToString() : null;
    }

    static bool TryModernVerbStem(string stemSurf, string[] modernEnds, string[] modernReadEnds, string classicalKanaEnd, out string resultKana)
    {
        resultKana = null;
        for (int i = 0; i < modernEnds.Length; i++)
        {
            string probe = stemSurf + modernEnds[i];
            List<KuromojiToken> toks = KuromojiTokenizer.Tokenize(probe);
            if (toks != null && toks.Count == 1)
            {
                KuromojiToken t0 = toks[0];
                if (t0.IsKnown && t0.Pos1 == "動詞" && t0.Surface == probe &&
                    !string.IsNullOrEmpty(t0.Reading) && t0.Reading != "*" &&
                    t0.Reading.EndsWith(modernReadEnds[i], StringComparison.Ordinal))
                {
                    resultKana = t0.Reading.Substring(0, t0.Reading.Length - modernReadEnds[i].Length) + classicalKanaEnd;
                    return true;
                }
            }
        }
        return false;
    }

    static bool TryResolveClassicalVerb(KuromojiToken tok, KuromojiToken nxt, out string verbKana)
    {
        verbKana = null;
        if (tok == null || nxt == null) return false;
        if (nxt.Start != tok.Start + tok.Length) return false;
        if (string.IsNullOrEmpty(tok.Surface) || tok.Surface.Length > 3 || !HasAnyKanji(tok.Surface)) return false;

        string end = nxt.Surface ?? "";
        if (end == "ふ")
        {
            if (TryModernVerbStem(tok.Surface, new string[] { "う" }, new string[] { "ウ" }, "ウ", out verbKana))
                return true;
            if (tok.IsKnown && tok.Pos1 == "動詞" && !string.IsNullOrEmpty(tok.Reading) && tok.Reading != "*")
            {
                verbKana = tok.Reading + "ウ";
                return true;
            }
            return false;
        }
        if (end == "ゆ")
            return TryModernVerbStem(tok.Surface, new string[] { "える" }, new string[] { "エル" }, "ユ", out verbKana);
        if (end == "ゆる")
            return TryModernVerbStem(tok.Surface, new string[] { "える" }, new string[] { "エル" }, "ユル", out verbKana);
        if (end == "つる")
            return TryModernVerbStem(tok.Surface, new string[] { "てる", "ちる" }, new string[] { "テル", "チル" }, "ツル", out verbKana);
        if (end == "ぐる")
            return TryModernVerbStem(tok.Surface, new string[] { "ぎる", "げる" }, new string[] { "ギル", "ゲル" }, "グル", out verbKana);
        if (end == "くる")
            return TryModernVerbStem(tok.Surface, new string[] { "きる", "ける" }, new string[] { "キル", "ケル" }, "クル", out verbKana);
        if (end == "く" && (tok.Surface == "生" || nxt.Pos1 == "動詞"))
            return TryModernVerbStem(tok.Surface, new string[] { "きる", "ける" }, new string[] { "キル", "ケル" }, "ク", out verbKana);
        if (end == "むる")
            return TryModernVerbStem(tok.Surface, new string[] { "める" }, new string[] { "メル" }, "ムル", out verbKana);
        if (end == "ぶる")
            return TryModernVerbStem(tok.Surface, new string[] { "びる", "べる" }, new string[] { "ビル", "ベル" }, "ブル", out verbKana);
        if (end == "づ")
            return TryModernVerbStem(tok.Surface, new string[] { "じる", "ずる" }, new string[] { "ジル", "ズル" }, "ズ", out verbKana);
        if (end == "づる")
            return TryModernVerbStem(tok.Surface, new string[] { "じる", "ずる" }, new string[] { "ジル", "ズル" }, "ズル", out verbKana);
        return false;
    }

    static List<KuroUnit> BuildKuromojiUnits(string text)
    {
        if (string.IsNullOrEmpty(text) || !KuromojiTokenizer.TryLoadIfInstalled())
            return null;
        List<KuromojiToken> raw = KuromojiTokenizer.Tokenize(text);
        if (raw == null) return null;

        EnsureLoaded();
        List<KuroUnit> units = new List<KuroUnit>(raw.Count);
        bool spacePending = false;
        int idx = 0;

        while (idx < raw.Count)
        {
            KuromojiToken tok = raw[idx];
            string ovKana = null;
            int advance = 1;

            for (int span = Math.Min(3, raw.Count - idx); span >= 1; span--)
            {
                int s0 = raw[idx].Start;
                int e0 = raw[idx + span - 1].Start + raw[idx + span - 1].Length;
                string sub = text.Substring(s0, e0 - s0);
                if (lyricOverrides.TryGetValue(sub, out ovKana))
                {
                    KuromojiToken merged = new KuromojiToken();
                    merged.Surface = sub;
                    merged.Start = s0;
                    merged.Length = e0 - s0;
                    merged.Pos1 = (sub == "設え" || sub == "設える" || sub.StartsWith("輝")) ? "動詞" : raw[idx].Pos1;
                    merged.Pos2 = raw[idx].Pos2;
                    merged.Reading = ovKana;
                    merged.Pronunciation = ovKana;
                    merged.IsKnown = true;
                    tok = merged;
                    advance = span;
                    break;
                }
            }

            if (ovKana == null && idx + 1 < raw.Count && raw[idx + 1].Surface == "々" &&
                (raw[idx + 1].Reading == "*" || raw[idx + 1].Reading == "々" || string.IsNullOrEmpty(raw[idx + 1].Reading)) &&
                tok.Surface.Length >= 1 && IsKanji(tok.Surface[tok.Surface.Length - 1]))
            {
                char lastK = tok.Surface[tok.Surface.Length - 1];
                string repKana = (tok.Surface.Length == 1 && !string.IsNullOrEmpty(tok.Reading) && tok.Reading != "*")
                    ? tok.Reading
                    : ResolveIterationBase(lastK);
                if (!string.IsNullOrEmpty(repKana))
                {
                    string baseR = (tok.IsKnown && !string.IsNullOrEmpty(tok.Reading) && tok.Reading != "*") ? tok.Reading : repKana;
                    string combinedKana = baseR + repKana;
                    KuromojiToken merged = new KuromojiToken();
                    merged.Surface = tok.Surface + "々";
                    merged.Start = tok.Start;
                    merged.Length = tok.Length + 1;
                    merged.Pos1 = tok.Pos1;
                    merged.Pos2 = tok.Pos2;
                    merged.Reading = combinedKana;
                    merged.Pronunciation = combinedKana;
                    merged.IsKnown = true;
                    tok = merged;
                    ovKana = combinedKana;
                    advance = 2;
                }
            }

            if (ovKana == null && advance == 1 && idx + 1 < raw.Count)
            {
                string classicalKana;
                if (TryResolveClassicalVerb(tok, raw[idx + 1], out classicalKana))
                {
                    KuromojiToken nxt = raw[idx + 1];
                    KuromojiToken merged = new KuromojiToken();
                    merged.Surface = tok.Surface + nxt.Surface;
                    merged.Start = tok.Start;
                    merged.Length = tok.Length + nxt.Length;
                    merged.Pos1 = "動詞";
                    merged.Pos2 = "自立";
                    merged.Reading = classicalKana;
                    merged.Pronunciation = classicalKana;
                    merged.IsKnown = true;
                    tok = merged;
                    ovKana = classicalKana;
                    advance = 2;
                }
            }

            if (ovKana == null && advance == 1 && idx + 1 < raw.Count &&
                tok.Surface.Length == 1 && IsKanji(tok.Surface[0]) &&
                (!tok.IsKnown || (tok.Pos1 == "名詞" && tok.Pos2 == "固有名詞")))
            {
                KuromojiToken nxt = raw[idx + 1];
                string stemR;
                if (nxt.Start == tok.Start + tok.Length && nxt.Surface.Length == 1 &&
                    IsHira(nxt.Surface[0]) && !IsParticle(nxt.Surface[0]) &&
                    (nxt.Pos1 == "助動詞" || nxt.Pos1 == "名詞" || !nxt.IsKnown) &&
                    stems.TryGetValue(tok.Surface, out stemR) && !string.IsNullOrEmpty(stemR))
                {
                    stemR = Irregular(tok.Surface, stemR, text, nxt.Start);
                    string verbKana = stemR + nxt.Surface;
                    KuromojiToken merged = new KuromojiToken();
                    merged.Surface = tok.Surface + nxt.Surface;
                    merged.Start = tok.Start;
                    merged.Length = tok.Length + nxt.Length;
                    merged.Pos1 = "動詞";
                    merged.Pos2 = "自立";
                    merged.Reading = verbKana;
                    merged.Pronunciation = verbKana;
                    merged.IsKnown = true;
                    tok = merged;
                    ovKana = verbKana;
                    advance = 2;
                }
            }

            if (ovKana == null && advance == 1 && IsUnreadableKanjiToken(tok))
            {
                int runLen = 1;
                int runEnd = tok.Start + tok.Length;
                while (idx + runLen < raw.Count)
                {
                    KuromojiToken nxt = raw[idx + runLen];
                    if (nxt.Start == runEnd && IsUnreadableKanjiToken(nxt))
                    {
                        runEnd += nxt.Length;
                        runLen++;
                    }
                    else
                    {
                        break;
                    }
                }
                if (runLen >= 2)
                {
                    KuromojiToken merged = new KuromojiToken();
                    merged.Surface = text.Substring(tok.Start, runEnd - tok.Start);
                    merged.Start = tok.Start;
                    merged.Length = runEnd - tok.Start;
                    merged.Pos1 = tok.Pos1;
                    merged.Pos2 = tok.Pos2;
                    merged.Reading = "*";
                    merged.Pronunciation = "*";
                    merged.IsKnown = false;
                    tok = merged;
                    advance = runLen;
                }
            }

            idx += advance;

            string surf = tok.Surface ?? "";
            if (surf.Length == 0 || surf.Trim().Length == 0)
            {
                spacePending = true;
                continue;
            }

            if (surf.Length == 1)
            {
                char pc = surf[0];
                string punct = null;
                switch (pc)
                {
                    case '、': case '，': punct = ","; break;
                    case '。': case '．': punct = "."; break;
                    case '！': punct = "!"; break;
                    case '？': punct = "?"; break;
                    case '…': punct = "..."; break;
                    case '〜': case '～': punct = "~"; break;
                    case '・': punct = " "; break;
                    case '「': case '」': case '『': case '』': case '（': case '）': case '【': case '】': punct = ""; break;
                }
                if (punct != null)
                {
                    if (punct == " ")
                    {
                        spacePending = true;
                        continue;
                    }
                    KuroUnit pu = new KuroUnit();
                    pu.Surface = surf;
                    pu.Start = tok.Start;
                    pu.Length = tok.Length;
                    pu.Pos1 = tok.Pos1;
                    pu.Pos2 = tok.Pos2;
                    pu.RomOverride = punct;
                    pu.IsPunct = true;
                    pu.GlueToPrev = true;
                    units.Add(pu);
                    spacePending = false;
                    continue;
                }
            }

            KuroUnit u = new KuroUnit();
            u.Surface = surf;
            u.Start = tok.Start;
            u.Length = tok.Length;
            u.Pos1 = tok.Pos1 ?? "";
            u.Pos2 = tok.Pos2 ?? "";

            KuroUnit prev = units.Count > 0 ? units[units.Count - 1] : null;
            bool forceSeparatePrev = false;

            if (ovKana != null)
            {
                u.Kana = ovKana;
            }
            else if (surf == "生")
            {
                string ctx = ContextualSingleKanji(text, tok.Start, '生');
                if (ctx != null) u.Kana = ctx;
            }
            else if (surf == "我" && !(idx < raw.Count && raw[idx].Surface == "が"))
            {
                u.Kana = "われ";
            }
            else if (surf == "者" && u.Pos2 == "接尾" && prev != null && !prev.IsPunct &&
                     (prev.Pos1 == "形容詞" || prev.Pos1 == "動詞" || prev.Pos1 == "連体詞"))
            {
                u.Kana = "もの";
                forceSeparatePrev = true;
            }

            if (u.Kana == null && u.RomOverride == null)
            {
                if (!HasAnyKanji(surf) && !HasAnyKana(surf))
                {
                    if (HasAnyHangul(surf))
                        u.Kana = surf;
                    else
                        u.RomOverride = surf;
                }
                else if (!tok.IsKnown || string.IsNullOrEmpty(tok.Reading) || tok.Reading == "*")
                {
                    if (HasAnyKanji(surf))
                    {
                        string unkKana = ResolveUnknownKanjiKana(text, tok.Start, tok.Length);
                        if (!string.IsNullOrEmpty(unkKana))
                            u.Kana = unkKana;
                        else
                            u.RomOverride = ConvertOfflineOnly(surf) ?? "";
                    }
                    else
                        u.Kana = surf;
                }
                else
                {
                    bool usePron = u.Pos1 == "助詞" || surf == "こんにちは" || surf == "こんばんは" ||
                                   (u.Pos1 == "動詞" && surf.EndsWith("ふ"));
                    string r = usePron
                        ? ((tok.Pronunciation != "*" && !string.IsNullOrEmpty(tok.Pronunciation)) ? tok.Pronunciation : tok.Reading)
                        : ((tok.Reading != "*" && !string.IsNullOrEmpty(tok.Reading)) ? tok.Reading : tok.Pronunciation);
                    if (u.Pos1 == "動詞" && surf.EndsWith("ふ") && r != null && r.EndsWith("フ"))
                        r = r.Substring(0, r.Length - 1) + "ウ";
                    u.Kana = (r == "*" || string.IsNullOrEmpty(r)) ? surf : r;
                }
            }

            if (prev != null && !prev.IsPunct && !spacePending && !forceSeparatePrev)
            {
                bool prevEndsTsu = !string.IsNullOrEmpty(prev.Kana) && (prev.Kana.EndsWith("っ") || prev.Kana.EndsWith("ッ"));
                bool prevVerbLike = prev.Pos1 == "動詞" || prev.Pos1 == "形容詞" || prev.Pos1 == "助動詞" || prev.Pos2 == "接尾" || prev.Pos2 == "非自立";
                if (prevEndsTsu || surf == "々" || u.Pos2 == "接尾")
                {
                    u.GlueToPrev = true;
                }
                else if (u.Pos1 == "助動詞" && (prevVerbLike || (surf == "たる" && prev.Pos1 == "名詞")))
                {
                    u.GlueToPrev = true;
                }
                else if (prev.Pos1 == "動詞" &&
                         (surf == "ぬる" || surf == "たまへ" || surf == "たまふ" || surf == "たまえ" || surf == "給へ" || surf == "給ふ" || surf == "給ひ"))
                {
                    u.GlueToPrev = true;
                }
                else if (u.Pos1 == "助詞" && u.Pos2 == "接続助詞" && prevVerbLike &&
                         (surf == "て" || surf == "で" || surf == "ば" || surf == "ど" || surf == "ちゃ" || surf == "じゃ" || surf == "ても" || surf == "でも"))
                {
                    u.GlueToPrev = true;
                }
                else if (u.RomOverride != null && prev.RomOverride != null && (surf == "'" || prev.Surface == "'"))
                {
                    u.GlueToPrev = true;
                }
            }

            units.Add(u);
            spacePending = false;
        }
        return units;
    }

}
