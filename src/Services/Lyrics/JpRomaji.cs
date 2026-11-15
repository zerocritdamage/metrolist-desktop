using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// ===============================================================
//  Japanese -> romaji with kanji readings, fully offline.
//  Uses data\jdict.txt (word / stem / single-kanji readings built from JMdict and KANJIDIC2,
//  (c) Electronic Dictionary Research and Development Group, CC BY-SA 4.0, see data\LICENSE-EDRDG.txt).
//  Longest dictionary match first, then verb stems with okurigana, then single kanji.
// ===============================================================
static class JpRomaji
{
    static readonly Dictionary<string, string> words = new Dictionary<string, string>();   // 幻想 -> げんそう
    static readonly Dictionary<string, string> stems = new Dictionary<string, string>();   // 行 -> い (行く)
    static readonly HashSet<string> kanaWords = new HashSet<string>();                     // ありがとう
    static readonly Dictionary<char, string[]> kanji = new Dictionary<char, string[]>();   // 愛 -> {あい, いと}
    static int maxWord = 1, maxStem = 1, maxKana = 1;
    static bool loaded;
    static readonly object lk = new object();
    public static string DictPath = null;                                                  // tests can point this elsewhere

    const string Particles = "をはがにでとのもへやかねよぞ";

    public static bool Available { get { EnsureLoaded(); return words.Count > 0; } }

    static void EnsureLoaded()
    {
        lock (lk)
        {
            if (loaded) return;
            loaded = true;
            try
            {
                string path = DictPath;
                if (string.IsNullOrEmpty(path))
                {
                    string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                    string[] candidates = new string[]
                    {
                        Path.Combine(Path.Combine(MainForm.AppDir(), "data"), "jdict.txt"),
                        Path.GetFullPath(Path.Combine(exeDir, "..\\data\\jdict.txt")),
                        Path.Combine(Path.Combine(exeDir, "data"), "jdict.txt")
                    };
                    foreach (string c in candidates)
                        if (File.Exists(c)) { path = c; break; }
                }
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 2) continue;
                    switch (p[0])
                    {
                        case "W": if (p.Length >= 3) { words[p[1]] = p[2]; if (p[1].Length > maxWord) maxWord = p[1].Length; } break;
                        case "S": if (p.Length >= 3) { stems[p[1]] = p[2]; if (p[1].Length > maxStem) maxStem = p[1].Length; } break;
                        case "H": kanaWords.Add(p[1]); if (p[1].Length > maxKana) maxKana = p[1].Length; break;
                        case "K": if (p.Length >= 4 && p[1].Length == 1) kanji[p[1][0]] = new string[] { p[2], p[3] }; break;
                    }
                }
            }
            catch { }
        }
    }

    static bool IsKanji(char c) { return (c >= 0x4E00 && c <= 0x9FFF) || (c >= 0x3400 && c <= 0x4DBF) || c == '々'; }
    static bool IsHira(char c) { return c >= 0x3041 && c <= 0x309F; }
    static bool IsKata(char c) { return (c >= 0x30A1 && c <= 0x30FA) || c == 'ー' || c == 'ヽ' || c == 'ヾ'; }
    static bool IsHangul(char c) { return (c >= 0xAC00 && c <= 0xD7A3) || (c >= 0x1100 && c <= 0x11FF) || (c >= 0x3130 && c <= 0x318F); }
    static bool IsParticle(char c) { return Particles.IndexOf(c) >= 0; }

    static string Kana(string s) { return Romanizer.Local(s); }

    static string StripKun(string k)
    {
        int d = k.IndexOfAny(new char[] { '.', '-' });
        return d >= 0 ? k.Substring(0, d) : k;
    }

    // one line of lyrics -> romaji (null when there is nothing to romanize)
    public static string Convert(string text)
    {
        EnsureLoaded();
        if (string.IsNullOrEmpty(text)) return null;
        List<string> toks = new List<string>();
        List<bool> glue = new List<bool>();             // true = attach to the previous token without a space
        int i = 0, n = text.Length;
        Action<string, bool> push = delegate(string t, bool g) { if (t.Length > 0) { toks.Add(t); glue.Add(g); } };

        while (i < n)
        {
            char c = text[i];
            if (c == ' ' || c == '\u3000' || c == '\t') { i++; continue; }

            if (IsHangul(c))
            {
                int j = i;
                while (j < n && IsHangul(text[j])) j++;
                push(Kana(text.Substring(i, j - i)), false);
                i = j;
                continue;
            }

            if (IsKata(c))
            {
                int j = i;
                while (j < n && (IsKata(text[j]) || text[j] == 'ー')) j++;
                push(Kana(text.Substring(i, j - i)), false);
                i = j;
                continue;
            }

            if (IsKanji(c))
            {
                i = KanjiAt(text, i, push);
                continue;
            }

            if (IsHira(c))
            {
                i = HiraganaAt(text, i, toks, glue, push);
                continue;
            }

            // punctuation
            string punct = null;
            switch (c)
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
                if (punct == " " || punct == "") { i++; continue; }
                push(punct, true);
                i++;
                continue;
            }

            // latin letters, digits and the rest: copy the run as it is
            {
                int j = i;
                while (j < n && text[j] != ' ' && !IsKanji(text[j]) && !IsHira(text[j]) && !IsKata(text[j]) && !IsHangul(text[j]) &&
                       "、。！？，．…〜～・「」『』（）【】".IndexOf(text[j]) < 0) j++;
                if (j == i) j = i + 1;
                push(text.Substring(i, j - i), false);
                i = j;
            }
        }

        StringBuilder sb = new StringBuilder();
        for (int k = 0; k < toks.Count; k++)
        {
            if (k > 0 && !glue[k]) sb.Append(' ');
            sb.Append(toks[k]);
        }
        string r = sb.ToString().Trim();
        return r.Length == 0 ? null : r;
    }

    // a kanji starts here: returns the index after what was consumed
    static int KanjiAt(string t, int i, Action<string, bool> push)
    {
        int n = t.Length;

        // 1) longest dictionary word (may include okurigana, e.g. 行う, 見える)
        for (int len = Math.Min(maxWord, n - i); len >= 2; len--)
        {
            string sub = t.Substring(i, len);
            string r;
            if (words.TryGetValue(sub, out r))
            {
                push(Kana(r), false);
                return i + len;
            }
        }

        // 2) verb / adjective stem followed by its okurigana: 惑 + わせる, 行 + った
        for (int len = Math.Min(maxStem, n - i); len >= 1; len--)
        {
            string sub = t.Substring(i, len);
            string r;
            int next = i + len;
            if (next < n && IsHira(t[next]) && !IsParticle(t[next]) && stems.TryGetValue(sub, out r))
            {
                r = Irregular(sub, r, t, next);
                return Okurigana(t, next, r, push);
            }
        }

        char c = t[i];
        string[] kd;
        bool hiraNext = i + 1 < n && IsHira(t[i + 1]) && !IsParticle(t[i + 1]);

        // 3) single kanji with okurigana: use the kun reading
        if (hiraNext && kanji.TryGetValue(c, out kd) && kd[1].Length > 0)
        {
            string r = Irregular(c.ToString(), StripKun(kd[1]), t, i + 1);
            return Okurigana(t, i + 1, r, push);
        }

        // 4) single kanji word (夜 -> よる), then on reading
        string w;
        if (words.TryGetValue(c.ToString(), out w)) { push(Kana(w), false); return i + 1; }
        if (kanji.TryGetValue(c, out kd))
        {
            string r = kd[0].Length > 0 ? kd[0] : StripKun(kd[1]);
            if (r.Length > 0) { push(Kana(r), false); return i + 1; }
        }

        // unknown kanji: keep it
        push(c.ToString(), false);
        return i + 1;
    }

    // verbs like 来る change their stem: き / こ / く
    static string Irregular(string kanjiStem, string reading, string t, int next)
    {
        if (kanjiStem == "来" && next < t.Length)
        {
            char c = t[next];
            if (c == 'た' || c == 'て' || c == 'ま') return "き";
            if (c == 'な' || c == 'さ' || c == 'よ') return "こ";
        }
        return reading;
    }

    // stem reading + the hiragana that follow (okurigana) form one word
    static int Okurigana(string t, int pos, string stemReading, Action<string, bool> push)
    {
        int j = pos;
        while (j < t.Length && IsHira(t[j]) && j - pos < 5)
        {
            // a particle ends the word (but not the small tsu before it: 行った + り)
            if (j > pos && IsParticle(t[j]) && t[j - 1] != 'っ') break;
            j++;
        }
        push(Kana(stemReading + t.Substring(pos, j - pos)), false);
        return j;
    }

    // a hiragana run: dictionary words first, particles on their own
    static int HiraganaAt(string t, int i, List<string> toks, List<bool> glue, Action<string, bool> push)
    {
        int n = t.Length;
        int runEnd = i;
        while (runEnd < n && IsHira(t[runEnd])) runEnd++;

        int pos = i;
        StringBuilder pending = new StringBuilder();
        Action flush = delegate
        {
            if (pending.Length > 0) { push(Kana(pending.ToString()), false); pending.Length = 0; }
        };
        while (pos < runEnd)
        {
            // known kana word (ありがとう, だから ...)
            int hit = 0;
            for (int len = Math.Min(maxKana, runEnd - pos); len >= 2; len--)
                if (kanaWords.Contains(t.Substring(pos, len))) { hit = len; break; }
            if (hit == 2 && pos == i && i > 0 && IsParticle(t[pos]) && (IsKanji(t[i - 1]) || IsKata(t[i - 1]))) hit = 0;
            if (hit > 0)
            {
                flush();
                push(Kana(t.Substring(pos, hit)), false);
                pos += hit;
                continue;
            }
            char c = t[pos];
            if (IsParticle(c) && (pos > i || toks.Count > 0 || pending.Length > 0))
            {
                flush();
                string p = c == 'は' ? "wa" : (c == 'へ' ? "e" : (c == 'を' ? "o" : Kana(c.ToString())));
                push(p, false);
                pos++;
                continue;
            }
            pending.Append(c);
            pos++;
            // a small tsu / long vowel mark belongs to what follows
        }
        flush();
        return runEnd;
    }
}
