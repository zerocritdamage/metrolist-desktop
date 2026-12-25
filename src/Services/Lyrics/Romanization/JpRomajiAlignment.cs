using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

static partial class JpRomaji
{
    // Aligns full-line contextual romaji across split word-timed segments so compounds (e.g. 燃+やし -> mo+yashi, 手放+し -> te+bana+shi)
    // keep their true dictionary readings instead of falling back to isolated single-kanji readings.
    public static string[] ConvertWordsAligned(IList<string> wordTexts)
    {
        EnsureLoaded();
        if (wordTexts == null || wordTexts.Count == 0) return new string[0];
        if (wordTexts.Count == 1) return new string[] { Convert(wordTexts[0]) ?? "" };
        string[] result = new string[wordTexts.Count];
        StringBuilder full = new StringBuilder();
        List<int> charWord = new List<int>();
        for (int w = 0; w < wordTexts.Count; w++)
        {
            result[w] = "";
            string wt = wordTexts[w] ?? "";
            for (int c = 0; c < wt.Length; c++)
            {
                full.Append(wt[c]);
                charWord.Add(w);
            }
        }
        string fullStr = full.ToString();
        if (fullStr.Length == 0) return result;

        StringBuilder[] wordBufs = new StringBuilder[wordTexts.Count];
        for (int w = 0; w < wordTexts.Count; w++) wordBufs[w] = new StringBuilder();

        List<KuroUnit> kUnits = BuildKuromojiUnits(fullStr);
        if (kUnits != null)
        {
            int fullLen = fullStr.Length;
            for (int u = 0; u < kUnits.Count; u++)
            {
                KuroUnit ku = kUnits[u];
                if (ku.Start < 0 || ku.Start >= fullLen) continue;
                if (ku.IsPunct)
                {
                    if (!string.IsNullOrEmpty(ku.RomOverride))
                    {
                        int pw = charWord[ku.Start];
                        wordBufs[pw].Append(ku.RomOverride);
                    }
                    continue;
                }

                int uEnd = Math.Min(fullLen - 1, ku.Start + Math.Max(1, ku.Length) - 1);
                int wStart = charWord[ku.Start];
                int wEnd = charWord[uEnd];

                if (wStart == wEnd)
                {
                    string piece = ku.RomOverride;
                    if (piece == null)
                    {
                        string kr = ku.Kana ?? "";
                        piece = Kana(kr);
                        if ((kr.EndsWith("っ") || kr.EndsWith("ッ")) && u + 1 < kUnits.Count)
                        {
                            KuroUnit nextU = kUnits[u + 1];
                            if (!nextU.IsPunct && !string.IsNullOrEmpty(nextU.Kana))
                            {
                                string nextHead = Kana(nextU.Kana.Substring(0, 1));
                                if (nextHead.Length > 0)
                                    piece += nextHead.StartsWith("ch") ? "t" : nextHead.Substring(0, 1);
                            }
                        }
                    }
                    if (!string.IsNullOrEmpty(piece))
                    {
                        if (wordBufs[wStart].Length > 0 && !ku.GlueToPrev)
                            wordBufs[wStart].Append(' ');
                        wordBufs[wStart].Append(piece);
                    }
                }
                else if (!string.IsNullOrEmpty(ku.Kana) && ku.RomOverride == null)
                {
                    string[] perChar = SplitReadingAcrossChars(ku.Surface, ku.Kana);
                    bool[] bucketStarted = new bool[wordTexts.Count];
                    for (int k = 0; k < ku.Surface.Length && ku.Start + k < fullLen; k++)
                    {
                        int bw = charWord[ku.Start + k];
                        string chunk = k < perChar.Length ? (perChar[k] ?? "") : "";
                        if ((ku.Surface[k] == 'っ' || ku.Surface[k] == 'ッ') &&
                            k + 1 < ku.Surface.Length && ku.Start + k + 1 < fullLen &&
                            charWord[ku.Start + k + 1] != bw)
                        {
                            string nextC = k + 1 < perChar.Length ? (perChar[k + 1] ?? "") : "";
                            if (nextC.Length > 0)
                                chunk = nextC.StartsWith("ch") ? "t" : nextC.Substring(0, 1);
                        }
                        if (!bucketStarted[bw])
                        {
                            bucketStarted[bw] = true;
                            if (wordBufs[bw].Length > 0 && (k > 0 || !ku.GlueToPrev))
                                wordBufs[bw].Append(' ');
                        }
                        wordBufs[bw].Append(chunk);
                    }
                }
                else if (!string.IsNullOrEmpty(ku.RomOverride))
                {
                    string rom = ku.RomOverride;
                    int splitCharOffset = 0;
                    for (int ci = ku.Start; ci <= uEnd; ci++)
                    {
                        if (charWord[ci] != wStart) { splitCharOffset = ci - ku.Start; break; }
                    }
                    int romSplit = Math.Max(1, Math.Min(rom.Length - 1, (int)Math.Round((double)rom.Length * splitCharOffset / Math.Max(1, ku.Length))));
                    string r1 = rom.Substring(0, romSplit);
                    string r2 = rom.Substring(romSplit);
                    if (r1.Length > 0)
                    {
                        if (wordBufs[wStart].Length > 0 && !ku.GlueToPrev) wordBufs[wStart].Append(' ');
                        wordBufs[wStart].Append(r1);
                    }
                    if (r2.Length > 0)
                    {
                        if (wordBufs[wEnd].Length > 0) wordBufs[wEnd].Append(' ');
                        wordBufs[wEnd].Append(r2);
                    }
                }
            }
            for (int w = 0; w < wordTexts.Count; w++)
                result[w] = wordBufs[w].ToString().Trim();
            return result;
        }

        List<KeyValuePair<string, string>> units = ConvertPerCharacterOffline(fullStr);

        int cursor = 0;
        int n = fullStr.Length;
        bool prevWasParticle = false;
        for (int u = 0; u < units.Count; u++)
        {
            while (cursor < n && (fullStr[cursor] == ' ' || fullStr[cursor] == '\u3000' || fullStr[cursor] == '\t'))
                cursor++;
            if (cursor >= n) break;

            string surf = (units[u].Key ?? "").TrimEnd(' ', '\u3000', '\t');
            string rom = (units[u].Value ?? "").Trim();
            if (surf.Length == 0) continue;

            int matchPos = fullStr.IndexOf(surf, cursor, StringComparison.Ordinal);
            if (matchPos < 0) matchPos = cursor;
            int endPos = Math.Min(n - 1, matchPos + surf.Length - 1);
            int wStart = charWord[matchPos];
            int wEnd = charWord[endPos];

            if (rom.Length > 0)
            {
                bool hadSpaceBeforeUnit = matchPos > 0 && (fullStr[matchPos - 1] == ' ' || fullStr[matchPos - 1] == '\u3000');
                bool curIsParticle = surf.Length == 1 && IsParticle(surf[0]) &&
                    (rom == "wa" || rom == "o" || rom == "e" || rom == "ga" || rom == "no" || rom == "ni" || rom == "de" || rom == "to" || rom == "ya" ||
                     ((rom == "mo" || rom == "ka") && matchPos > 0 && IsKanji(fullStr[matchPos - 1])));
                bool isPunct = rom == "," || rom == "." || rom == "!" || rom == "?" || rom == "...";

                if (wStart == wEnd)
                {
                    StringBuilder wb = wordBufs[wStart];
                    bool hiraToKanji = matchPos > 0 && IsHira(fullStr[matchPos - 1]) && surf.Length > 0 && IsKanji(surf[0]);
                    bool auxNaku = surf == "なく" && matchPos + 2 < n && fullStr[matchPos + 2] == 'な';
                    bool auxNaru = matchPos >= 2 && fullStr[matchPos - 2] == 'な' && fullStr[matchPos - 1] == 'く' && surf.StartsWith("な");
                    bool demWord = surf == "この" || surf == "その" || surf == "あの" || surf == "どの";
                    if (wb.Length > 0 && !isPunct && (hadSpaceBeforeUnit || prevWasParticle || curIsParticle || hiraToKanji || auxNaku || auxNaru || demWord))
                        wb.Append(' ');
                    wb.Append(rom);
                }
                else
                {
                    // Multi-char kana cluster (e.g. "って" spanning "漂っ" + "て") -> keep "te" intact on the second segment
                    int romSplit;
                    if ((surf[0] == 'っ' || surf[0] == 'ッ') && rom.Length >= 3)
                        romSplit = 1;
                    else
                    {
                        int splitCharOffset = 0;
                        for (int ci = matchPos; ci <= endPos; ci++)
                        {
                            if (charWord[ci] != wStart) { splitCharOffset = ci - matchPos; break; }
                        }
                        romSplit = Math.Max(1, Math.Min(rom.Length - 1, (int)Math.Round((double)rom.Length * splitCharOffset / Math.Max(1, surf.Length))));
                    }
                    string r1 = rom.Substring(0, romSplit);
                    string r2 = rom.Substring(romSplit);
                    if (r1.Length > 0) wordBufs[wStart].Append(r1);
                    if (r2.Length > 0)
                    {
                        if (wordBufs[wEnd].Length > 0) wordBufs[wEnd].Append(' ');
                        wordBufs[wEnd].Append(r2);
                    }
                }
                prevWasParticle = curIsParticle;
            }
            else
            {
                prevWasParticle = false;
            }
            cursor = Math.Min(n, matchPos + surf.Length);
        }

        for (int w = 0; w < wordTexts.Count; w++)
            result[w] = wordBufs[w].ToString().Trim();
        return result;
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

        char c0 = t[i];
        if (i + 1 < n && t[i + 1] == '々' && c0 != '々')
        {
            string iterR = ResolveIterationBase(c0);
            if (!string.IsNullOrEmpty(iterR))
            {
                push(Kana(iterR + iterR), false);
                return i + 2;
            }
        }

        // 2) verb / adjective stem followed by its okurigana: 惑 + わせる, 行 + った, 見 + よ
        for (int len = Math.Min(maxStem, n - i); len >= 1; len--)
        {
            string sub = t.Substring(i, len);
            string r;
            int next = i + len;
            bool stemFollow = next < n && IsHira(t[next]) && (!IsParticle(t[next]) || (t[next] == 'よ' && !words.ContainsKey(sub)));
            if (stemFollow && stems.TryGetValue(sub, out r))
            {
                r = Irregular(sub, r, t, next);
                return Okurigana(t, next, r, push);
            }
        }

        char c = t[i];
        string[] kd;
        bool hiraNext = i + 1 < n && IsHira(t[i + 1]) && (!IsParticle(t[i + 1]) || (t[i + 1] == 'よ' && !words.ContainsKey(c.ToString())));

        // 3) single kanji with okurigana: use the kun reading
        if (hiraNext && kanji.TryGetValue(c, out kd) && kd[1].Length > 0 && kd[1].IndexOf('.') >= 0)
        {
            string r = Irregular(c.ToString(), StripKun(kd[1]), t, i + 1);
            return Okurigana(t, i + 1, r, push);
        }

        // 4) single kanji word (夜 -> よる), then contextual reading, then on reading (prefer on-yomi inside unmatched kanji compounds like 愚者 / 鏡人)
        bool nextIsCompoundKanji = i + 1 < n && IsKanji(t[i + 1]) && !StartsStandaloneKanjiWord(t, i + 1);
        bool kanjiAdj = nextIsCompoundKanji || (i > 0 && IsKanji(t[i - 1]));
        string ctx = ContextualSingleKanji(t, i, c);
        if (ctx != null) { push(Kana(ctx), false); return i + 1; }
        string w;
        if (!kanjiAdj && words.TryGetValue(c.ToString(), out w)) { push(Kana(w), false); return i + 1; }
        if (kanji.TryGetValue(c, out kd))
        {
            string kun = StripKun(kd[1] ?? "");
            string r = (!kanjiAdj && kun.Length > 0) ? kun : (kd[0].Length > 0 ? kd[0] : kun);
            if (r.Length > 0) { push(Kana(r), false); return i + 1; }
        }
        if (kanjiAdj && words.TryGetValue(c.ToString(), out w)) { push(Kana(w), false); return i + 1; }

        // unknown kanji: keep it
        push(c.ToString(), false);
        return i + 1;
    }

    static string ContextualSingleKanji(string text, int i, char c)
    {
        if (c == '生')
        {
            int p = i - 1;
            while (p >= 0 && (text[p] == ' ' || text[p] == '\u3000' || text[p] == '\t')) p--;
            string prev = p >= 0 ? text.Substring(0, p + 1) : "";

            int nx = i + 1;
            int n = text.Length;
            while (nx < n && (text[nx] == ' ' || text[nx] == '\u3000' || text[nx] == '\t')) nx++;
            char nextC = nx < n ? text[nx] : '\0';
            if (nextC != '\0' && IsKata(nextC)) return null;

            if (prev.EndsWith("この") || prev.EndsWith("その") || prev.EndsWith("あの") ||
                prev.EndsWith("わが") || prev.EndsWith("我が") || prev.EndsWith("一"))
                return "せい";
            if (nextC == 'の' || nextC == 'を' || nextC == 'が' || nextC == 'は' || nextC == 'に' ||
                nextC == 'と' || nextC == 'へ' || nextC == 'で' || nextC == 'も' || nextC == 'や' ||
                nextC == 'ま' || nextC == 'か' || nextC == 'よ')
                return "せい";
        }
        if (i > 0 && text[i - 1] == 'を')
        {
            int nx = i + 1;
            while (nx < text.Length && (text[nx] == ' ' || text[nx] == '\u3000' || text[nx] == '\t')) nx++;
            string stemR;
            if (nx >= text.Length && stems.TryGetValue(c.ToString(), out stemR))
                return stemR;
        }
        return null;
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
        if ((kanjiStem == "解" || kanjiStem == "分") && next < t.Length)
        {
            char c = t[next];
            if (c == 'ら' || c == 'り' || c == 'る' || c == 'れ' || c == 'ろ' || c == 'っ') return "わか";
        }
        if (kanjiStem == "輝" && next < t.Length)
        {
            char c = t[next];
            if (c == 'ら' || c == 'り' || c == 'る' || c == 'れ' || c == 'ろ' || c == 'っ') return "て";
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
            if (j > pos && j + 1 < t.Length && t[j + 1] == 'の' &&
                (t[j] == 'こ' || t[j] == 'そ' || t[j] == 'あ' || t[j] == 'ど'))
                break;
            if (j > pos && j + 3 < t.Length && t[j] == 'な' && t[j + 1] == 'く' && t[j + 2] == 'な' &&
                (t[j + 3] == 'る' || t[j + 3] == 'っ' || t[j + 3] == 'り' || t[j + 3] == 'ら' || t[j + 3] == 'れ'))
                break;
            j++;
        }
        push(Kana(stemReading + t.Substring(pos, j - pos)), false);
        return j;
    }

    // a hiragana run: dictionary words first, particles on their own
    static int HiraganaAtSpans(string t, int i, List<string> toks, Action<int, int, string, bool> emitSpan)
    {
        int n = t.Length;
        int runEnd = i;
        while (runEnd < n && IsHira(t[runEnd])) runEnd++;

        int pos = i;
        int pendStart = i;
        StringBuilder pending = new StringBuilder();
        Action flush = delegate
        {
            if (pending.Length > 0)
            {
                emitSpan(pendStart, pos, Kana(pending.ToString()), false);
                pending.Length = 0;
            }
        };
        while (pos < runEnd)
        {
            // known kana word (ありがとう, だから, あと, ずっと ...)
            int hit = 0;
            for (int len = Math.Min(maxKana, runEnd - pos); len >= 2; len--)
                if (kanaWords.Contains(t.Substring(pos, len))) { hit = len; break; }
            if (hit == 2 && pos == i && i > 0 && IsParticle(t[pos]) && (IsKanji(t[i - 1]) || IsKata(t[i - 1]))) hit = 0;
            if (hit >= 4 && pos > 0 && IsHira(t[pos - 1]) && t[pos] == 'な' && t[pos + 1] == 'く' && t[pos + 2] == 'な')
                hit = 2;
            if (hit > 0)
            {
                flush();
                emitSpan(pos, pos + hit, Kana(t.Substring(pos, hit)), false);
                pos += hit;
                pendStart = pos;
                continue;
            }
            char c = t[pos];
            if (IsParticle(c) && (pos > i || toks.Count > 0 || pending.Length > 0))
            {
                flush();
                string p = c == 'は' ? "wa" : (c == 'へ' ? "e" : (c == 'を' ? "o" : Kana(c.ToString())));
                emitSpan(pos, pos + 1, p, false);
                pos++;
                pendStart = pos;
                continue;
            }
            if (pending.Length == 0) pendStart = pos;
            pending.Append(c);
            pos++;
        }
        flush();
        return runEnd;
    }
}
