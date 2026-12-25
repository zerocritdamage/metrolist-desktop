using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

static partial class JpRomaji
{
    static string ConvertOfflineOnly(string text)
    {
        List<string> toks;
        List<bool> glue;
        List<string> surfs;
        TokenizePhraseCoreOffline(text, out toks, out glue, out surfs);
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

    static void TokenizePhraseCore(string text, out List<string> toks, out List<bool> glue, out List<string> surfs)
    {
        List<KuroUnit> kUnits = BuildKuromojiUnits(text);
        if (kUnits != null)
        {
            List<string> toksList = new List<string>(kUnits.Count);
            List<bool> glueList = new List<bool>(kUnits.Count);
            List<string> surfsList = new List<string>(kUnits.Count);
            toks = toksList;
            glue = glueList;
            surfs = surfsList;
            StringBuilder kanaRun = new StringBuilder();
            StringBuilder surfRun = new StringBuilder();
            bool groupGlue = false;
            string pendingLeading = "";

            Action flushRun = delegate
            {
                if (kanaRun.Length == 0 && surfRun.Length == 0) return;
                string rom = kanaRun.Length > 0 ? Kana(kanaRun.ToString()) : "";
                string sf = surfRun.ToString();
                if (rom.Length > 0)
                {
                    toksList.Add(rom);
                    glueList.Add(groupGlue);
                }
                if (sf.Length > 0)
                {
                    if (groupGlue && surfsList.Count > 0)
                        surfsList[surfsList.Count - 1] += sf;
                    else
                    {
                        if (pendingLeading.Length > 0)
                        {
                            sf = pendingLeading + sf;
                            pendingLeading = "";
                        }
                        surfsList.Add(sf);
                    }
                }
                kanaRun.Length = 0;
                surfRun.Length = 0;
            };

            for (int i = 0; i < kUnits.Count; i++)
            {
                KuroUnit u = kUnits[i];
                if (u.IsPunct && (u.Surface == "「" || u.Surface == "『" || u.Surface == "（" || u.Surface == "【"))
                {
                    flushRun();
                    pendingLeading += u.Surface;
                    continue;
                }
                if (u.Kana != null && u.RomOverride == null)
                {
                    if (kanaRun.Length > 0 && u.GlueToPrev)
                    {
                        kanaRun.Append(u.Kana);
                        surfRun.Append(u.Surface);
                    }
                    else
                    {
                        flushRun();
                        groupGlue = u.GlueToPrev;
                        kanaRun.Append(u.Kana);
                        surfRun.Append(u.Surface);
                    }
                    continue;
                }

                flushRun();
                string r = u.RomOverride ?? "";
                if (r.Length > 0)
                {
                    toksList.Add(r);
                    glueList.Add(u.GlueToPrev);
                }
                if (u.Surface.Length > 0)
                {
                    if (u.GlueToPrev && surfsList.Count > 0)
                        surfsList[surfsList.Count - 1] += u.Surface;
                    else
                    {
                        string sf = u.Surface;
                        if (pendingLeading.Length > 0)
                        {
                            sf = pendingLeading + sf;
                            pendingLeading = "";
                        }
                        surfsList.Add(sf);
                    }
                }
            }
            flushRun();
            if (pendingLeading.Length > 0 && surfsList.Count > 0)
                surfsList[surfsList.Count - 1] += pendingLeading;
            return;
        }
        TokenizePhraseCoreOffline(text, out toks, out glue, out surfs);
    }

    static void TokenizePhraseCoreOffline(string text, out List<string> toks, out List<bool> glue, out List<string> surfs)
    {
        EnsureLoaded();
        List<string> toksList = new List<string>();
        List<bool> glueList = new List<bool>();
        List<string> surfsList = new List<string>();
        toks = toksList;
        glue = glueList;
        surfs = surfsList;
        if (string.IsNullOrEmpty(text)) return;

        int i = 0, n = text.Length;
        string pendingLeading = "";
        Action<int, int, string, bool> emitSpan = delegate(int sIdx, int eIdx, string rom, bool g)
        {
            string surf = (eIdx > sIdx && sIdx >= 0 && eIdx <= n) ? text.Substring(sIdx, eIdx - sIdx) : "";
            if (rom.Length > 0)
            {
                toksList.Add(rom);
                glueList.Add(g);
            }
            if (surf.Length > 0)
            {
                if (g && surfsList.Count > 0)
                {
                    surfsList[surfsList.Count - 1] += surf;
                }
                else
                {
                    if (pendingLeading.Length > 0)
                    {
                        surf = pendingLeading + surf;
                        pendingLeading = "";
                    }
                    surfsList.Add(surf);
                }
            }
        };

        while (i < n)
        {
            char c = text[i];
            if (c == ' ' || c == '\u3000' || c == '\t')
            {
                if (surfsList.Count > 0 && !surfsList[surfsList.Count - 1].EndsWith(" "))
                    surfsList[surfsList.Count - 1] += " ";
                i++;
                continue;
            }

            if (IsHangul(c))
            {
                int j = i;
                while (j < n && IsHangul(text[j])) j++;
                emitSpan(i, j, Kana(text.Substring(i, j - i)), false);
                i = j;
                continue;
            }

            if (IsKata(c))
            {
                int j = i;
                while (j < n && (IsKata(text[j]) || text[j] == 'ー')) j++;
                emitSpan(i, j, Kana(text.Substring(i, j - i)), false);
                i = j;
                continue;
            }

            if (IsKanji(c))
            {
                int kStart = i;
                string kRom = null;
                i = KanjiAt(text, i, delegate(string t, bool g) { kRom = t; });
                if (!string.IsNullOrEmpty(kRom))
                    emitSpan(kStart, i, kRom, false);
                else if (i > kStart)
                    emitSpan(kStart, i, "", false);
                continue;
            }

            if (IsHira(c))
            {
                i = HiraganaAtSpans(text, i, toksList, emitSpan);
                continue;
            }

            // punctuation & brackets
            string punct = null;
            bool openingBracket = (c == '「' || c == '『' || c == '（' || c == '【');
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
                if (openingBracket)
                {
                    pendingLeading += c;
                }
                else if (punct == " ")
                {
                    if (surfsList.Count > 0) surfsList[surfsList.Count - 1] += c;
                }
                else
                {
                    emitSpan(i, i + 1, punct, true);
                }
                i++;
                continue;
            }

            // latin letters, digits and the rest: copy the run as it is
            {
                int j = i;
                while (j < n && text[j] != ' ' && !IsKanji(text[j]) && !IsHira(text[j]) && !IsKata(text[j]) && !IsHangul(text[j]) &&
                       "、。！？，．…〜～・「」『』（）【】".IndexOf(text[j]) < 0) j++;
                if (j == i) j = i + 1;
                emitSpan(i, j, text.Substring(i, j - i), false);
                i = j;
            }
        }
        if (pendingLeading.Length > 0 && surfsList.Count > 0)
            surfsList[surfsList.Count - 1] += pendingLeading;
    }

    static bool IsSmallKanaMod(char c)
    {
        return "ゃゅょぁぃぅぇぉゎャュョァィゥェォヮー".IndexOf(c) >= 0;
    }

    static List<string> SplitKanaMorae(string kanaStr)
    {
        List<string> m = new List<string>();
        if (string.IsNullOrEmpty(kanaStr)) return m;
        int i = 0, n = kanaStr.Length;
        while (i < n)
        {
            int s = i;
            if (kanaStr[i] == 'っ' || kanaStr[i] == 'ッ')
            {
                i++;
                if (i < n) i++;
            }
            else
            {
                i++;
            }
            while (i < n && IsSmallKanaMod(kanaStr[i])) i++;
            m.Add(kanaStr.Substring(s, i - s));
        }
        return m;
    }

    static string[] SplitReadingAcrossChars(string surface, string kanaReading)
    {
        int cLen = surface.Length;
        string[] res = new string[cLen];
        string kHira = KatakanaToHiragana(kanaReading);
        if (cLen == 1)
        {
            res[0] = Kana(kHira);
            return res;
        }

        int sLeft = 0, sRight = cLen;
        int kLeft = 0, kRight = kHira.Length;

        while (sRight - sLeft > 1 && kRight - kLeft > 1)
        {
            char sc = surface[sRight - 1];
            if (!IsKana(sc) || IsSmallKanaMod(sc) ||
                (sRight - 2 >= sLeft && ToHiraganaChar(surface[sRight - 2]) == 'っ'))
                break;
            char sh = ToHiraganaChar(sc);
            if (sh != kHira[kRight - 1]) break;
            res[sRight - 1] = Kana(sh.ToString());
            sRight--;
            kRight--;
        }

        while (sRight - sLeft > 1 && kRight - kLeft > 1)
        {
            char sc = surface[sLeft];
            if (!IsKana(sc) || IsSmallKanaMod(sc) || ToHiraganaChar(sc) == 'っ' ||
                (sLeft + 1 < sRight && IsSmallKanaMod(surface[sLeft + 1])))
                break;
            char sh = ToHiraganaChar(sc);
            if (sh != kHira[kLeft]) break;
            res[sLeft] = Kana(sh.ToString());
            sLeft++;
            kLeft++;
        }

        int midLen = sRight - sLeft;
        string midSurf = surface.Substring(sLeft, midLen);
        string midKana = kHira.Substring(kLeft, kRight - kLeft);
        if (midLen == 1)
        {
            res[sLeft] = Kana(midKana);
            return res;
        }

        List<string> morae = SplitKanaMorae(midKana);
        if (morae.Count < midLen)
        {
            string fullRom = Kana(midKana);
            for (int k = 0; k < midLen; k++)
            {
                int s = (k * fullRom.Length) / midLen;
                int e = ((k + 1) * fullRom.Length) / midLen;
                res[sLeft + k] = e > s ? fullRom.Substring(s, e - s) : "";
            }
            return res;
        }
        int pos = 0;
        for (int k = 0; k < midLen; k++)
        {
            int remChars = midLen - k;
            int remMorae = morae.Count - pos;
            if (remChars == 1)
            {
                StringBuilder rest = new StringBuilder();
                while (pos < morae.Count) { rest.Append(morae[pos]); pos++; }
                res[sLeft + k] = Kana(rest.ToString());
                break;
            }
            int take = Math.Max(1, (int)Math.Round((double)remMorae / remChars));
            string[] kd;
            if (kanji.TryGetValue(midSurf[k], out kd))
            {
                for (int candTake = 1; candTake <= remMorae - (remChars - 1); candTake++)
                {
                    StringBuilder sbTry = new StringBuilder();
                    for (int m = 0; m < candTake; m++) sbTry.Append(morae[pos + m]);
                    string tryKana = sbTry.ToString();
                    string onK = kd[0] ?? "";
                    string kunK = StripKun(kd[1] ?? "");
                    if ((onK.Length > 0 && tryKana == onK) || (kunK.Length > 0 && tryKana == kunK))
                    {
                        take = candTake;
                        break;
                    }
                }
            }
            StringBuilder chunk = new StringBuilder();
            for (int m = 0; m < take && pos < morae.Count; m++) { chunk.Append(morae[pos]); pos++; }
            res[sLeft + k] = Kana(chunk.ToString());
        }
        return res;
    }

    static List<KeyValuePair<string, string>> ConvertPerCharacterOffline(string text)
    {
        EnsureLoaded();
        List<KeyValuePair<string, string>> units = new List<KeyValuePair<string, string>>();
        if (string.IsNullOrEmpty(text)) return units;
        int i = 0, n = text.Length;
        Action<string, string> emit = delegate(string surf, string rom)
        {
            if (!string.IsNullOrEmpty(surf))
                units.Add(new KeyValuePair<string, string>(surf, rom ?? ""));
        };

        while (i < n)
        {
            char c = text[i];
            if (c == ' ' || c == '\u3000' || c == '\t')
            {
                if (units.Count > 0)
                {
                    KeyValuePair<string, string> prev = units[units.Count - 1];
                    if (!prev.Key.EndsWith(" "))
                        units[units.Count - 1] = new KeyValuePair<string, string>(prev.Key + " ", prev.Value);
                }
                i++;
                continue;
            }

            if (IsHangul(c))
            {
                emit(c.ToString(), Kana(c.ToString()));
                i++;
                continue;
            }

            if (IsKata(c))
            {
                int s = i;
                if (c == 'ッ' && i + 1 < n && IsKata(text[i + 1])) i += 2;
                else i++;
                while (i < n && IsSmallKanaMod(text[i])) i++;
                string sub = text.Substring(s, i - s);
                emit(sub, Kana(sub));
                continue;
            }

            if (IsKanji(c))
            {
                int matchedLen = 0;
                string matchedReading = null;
                for (int len = Math.Min(maxWord, n - i); len >= 2; len--)
                {
                    string sub = text.Substring(i, len);
                    string r;
                    if (words.TryGetValue(sub, out r))
                    {
                        matchedLen = len;
                        matchedReading = r;
                        break;
                    }
                }
                if (matchedLen >= 2 && matchedReading != null)
                {
                    string sub = text.Substring(i, matchedLen);
                    string[] perChar = SplitReadingAcrossChars(sub, matchedReading);
                    for (int k = 0; k < matchedLen; k++)
                        emit(sub[k].ToString(), perChar[k]);
                    i += matchedLen;
                    continue;
                }

                if (i + 1 < n && text[i + 1] == '々' && c != '々')
                {
                    string iterR = ResolveIterationBase(c);
                    if (!string.IsNullOrEmpty(iterR))
                    {
                        string romPart = Kana(iterR);
                        emit(c.ToString(), romPart);
                        emit("々", romPart);
                        i += 2;
                        continue;
                    }
                }

                bool didStem = false;
                for (int len = Math.Min(maxStem, n - i); len >= 1; len--)
                {
                    string sub = text.Substring(i, len);
                    string r;
                    int next = i + len;
                    bool stemFollow = next < n && IsHira(text[next]) && (!IsParticle(text[next]) || (text[next] == 'よ' && !words.ContainsKey(sub)));
                    if (stemFollow && stems.TryGetValue(sub, out r))
                    {
                        r = Irregular(sub, r, text, next);
                        string[] perChar = SplitReadingAcrossChars(sub, r);
                        for (int k = 0; k < len; k++)
                            emit(sub[k].ToString(), perChar[k]);
                        i = next;
                        didStem = true;
                        break;
                    }
                }
                if (didStem) continue;

                string[] kd;
                bool hiraNext = i + 1 < n && IsHira(text[i + 1]) && (!IsParticle(text[i + 1]) || (text[i + 1] == 'よ' && !words.ContainsKey(c.ToString())));
                if (hiraNext && kanji.TryGetValue(c, out kd) && kd[1].Length > 0 && kd[1].IndexOf('.') >= 0)
                {
                    string r = Irregular(c.ToString(), StripKun(kd[1]), text, i + 1);
                    emit(c.ToString(), Kana(r));
                    i++;
                    continue;
                }
                bool nextIsCompoundKanji = i + 1 < n && IsKanji(text[i + 1]) && !StartsStandaloneKanjiWord(text, i + 1);
                bool kanjiAdj = nextIsCompoundKanji || (i > 0 && IsKanji(text[i - 1]));
                string ctx = ContextualSingleKanji(text, i, c);
                if (ctx != null)
                {
                    emit(c.ToString(), Kana(ctx));
                    i++;
                    continue;
                }
                string w;
                if (!kanjiAdj && words.TryGetValue(c.ToString(), out w))
                {
                    emit(c.ToString(), Kana(w));
                    i++;
                    continue;
                }
                if (kanji.TryGetValue(c, out kd))
                {
                    string kun = StripKun(kd[1] ?? "");
                    string r = (!kanjiAdj && kun.Length > 0) ? kun : (kd[0].Length > 0 ? kd[0] : kun);
                    emit(c.ToString(), r.Length > 0 ? Kana(r) : "");
                    i++;
                    continue;
                }
                if (kanjiAdj && words.TryGetValue(c.ToString(), out w))
                {
                    emit(c.ToString(), Kana(w));
                    i++;
                    continue;
                }
                emit(c.ToString(), "");
                i++;
                continue;
            }

            if (IsHira(c))
            {
                int kwHit = 0;
                for (int len = Math.Min(maxKana, n - i); len >= 2; len--)
                    if (kanaWords.Contains(text.Substring(i, len))) { kwHit = len; break; }
                if (kwHit == 2 && i > 0 && IsParticle(text[i]) && (IsKanji(text[i - 1]) || IsKata(text[i - 1]))) kwHit = 0;
                if (kwHit >= 4 && i > 0 && IsHira(text[i - 1]) && text[i] == 'な' && text[i + 1] == 'く' && text[i + 2] == 'な')
                    kwHit = 2;
                if (kwHit >= 2)
                {
                    string kwSub = text.Substring(i, kwHit);
                    emit(kwSub, Kana(kwSub));
                    i += kwHit;
                    continue;
                }
                if (IsParticle(c) && i > 0 && (IsKanji(text[i - 1]) || IsKata(text[i - 1]) || IsHira(text[i - 1])))
                {
                    string p = c == 'は' ? "wa" : (c == 'へ' ? "e" : (c == 'を' ? "o" : Kana(c.ToString())));
                    emit(c.ToString(), p);
                    i++;
                    continue;
                }
                int s = i;
                if (c == 'っ' && i + 1 < n && IsHira(text[i + 1])) i += 2;
                else i++;
                while (i < n && IsSmallKanaMod(text[i])) i++;
                string sub = text.Substring(s, i - s);
                emit(sub, Kana(sub));
                continue;
            }

            // Latin words, hyphenated segments, numbers, punctuation
            int j = i;
            while (j < n && text[j] != ' ' && !IsKanji(text[j]) && !IsHira(text[j]) && !IsKata(text[j]) && !IsHangul(text[j]))
            {
                if (text[j] == '-' && j > i) { j++; break; }
                j++;
            }
            if (j == i) j = i + 1;
            emit(text.Substring(i, j - i), "");
            i = j;
        }
        return units;
    }
}
