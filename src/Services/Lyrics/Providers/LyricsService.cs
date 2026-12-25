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
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Xml;

// ===============================================================
//  Lyrics: local .lrc  ->  cache  ->  BetterLyrics / lrc.red / Unison / LrcLib / KuGou / Paxsenix / NetEase
// ===============================================================
static partial class LyricsService
{
    static readonly Regex Stamp = new Regex(@"\[\s*(\d{1,3})\s*:\s*(\d{1,2})(?:\s*[.:,]\s*(\d{1,4}))?\s*\]", RegexOptions.Compiled);
    static readonly Regex YrcLineStamp = new Regex(@"^\[\s*(\d{1,9})\s*,\s*(\d{1,9})\s*\]", RegexOptions.Compiled | RegexOptions.Multiline);
    static readonly Regex YrcWordTag = new Regex(@"(?:\((\d{1,9}),(\d{1,9})(?:,\d+)?\)|<(\d{1,9}),(\d{1,9})(?:,\d+)?>)", RegexOptions.Compiled);
    static readonly Regex TagPrefix = new Regex(@"^(?:\{bg\}|\{agent:[^}]+\})+", RegexOptions.Compiled);
    static readonly Regex AgentTagRx = new Regex(@"\{agent:([^}]+)\}", RegexOptions.Compiled);
    static readonly Regex ElrcWordTag = new Regex(@"<\s*(\d{1,3})\s*:\s*(\d{1,2})(?:\s*[.:,]\s*(\d{1,4}))?\s*>", RegexOptions.Compiled);
    static readonly Regex InlineSingerBracketRx = new Regex(@"^\[([A-Za-z\u3040-\u9FFF\uAC00-\uD7AF][^\]:]{0,22})\]\s*", RegexOptions.Compiled);
    static readonly Regex InlineSingerColonRx = new Regex(@"^(?:\(([A-Za-z\u3040-\u9FFF\uAC00-\uD7AF♂♀][^\):：]{0,18})[:：]\)|([A-Za-z\u3040-\u9FFF\uAC00-\uD7AF♂♀][^:：\s]{0,16})\s*[:：])\s+", RegexOptions.Compiled);
    static readonly Regex WordTokenRx = new Regex(@"[\u3040-\u30FF][\u3099-\u309Cゃゅょぁぃぅぇぉゎャュョァィゥェォヮー]*|[\u3400-\u9FFF\uAC00-\uD7AF]|[^\s\u3040-\u30FF\u3400-\u9FFF\uAC00-\uD7AF-]+-?\s*", RegexOptions.Compiled);
    static readonly Regex AutoCaptionTagRegex = new Regex(@"\[(?:音楽|Music|拍手|Applause|笑い|Laughter|歓声|Cheering)\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex PipeWordLineRx = new Regex(@"^<[^<>]+:\d+(?:\.\d+)?:\d+(?:\.\d+)?(?:\|[^<>]+:\d+(?:\.\d+)?:\d+(?:\.\d+)?)+>$", RegexOptions.Compiled | RegexOptions.Multiline);

    static bool IsCjkWordChar(char c)
    {
        return (c >= 0x3040 && c <= 0x30FF) || (c >= 0x3400 && c <= 0x9FFF) || (c >= 0xAC00 && c <= 0xD7AF);
    }

    static string StripElrcAndCleanSpaces(string rawBody)
    {
        if (string.IsNullOrEmpty(rawBody)) return "";
        StringBuilder sb = new StringBuilder(rawBody.Length);
        int i = 0, n = rawBody.Length;
        while (i < n)
        {
            if (rawBody[i] == '<')
            {
                Match m = ElrcWordTag.Match(rawBody, i);
                if (m.Success && m.Index == i)
                {
                    int afterIdx = i + m.Length;
                    // Drop artificial ELRC tag-delimiter space between CJK tokens (e.g. "燃 <00:11.70>や" -> "燃や")
                    if (sb.Length >= 2 && sb[sb.Length - 1] == ' ' && IsCjkWordChar(sb[sb.Length - 2]) &&
                        afterIdx < n && IsCjkWordChar(rawBody[afterIdx]))
                    {
                        sb.Length -= 1;
                    }
                    i = afterIdx;
                    continue;
                }
            }
            sb.Append(rawBody[i]);
            i++;
        }
        return sb.ToString();
    }

    /// <summary>
    /// Detects YouTube ASR closed-caption dumps (e.g. "[音楽]" / "[Music]" noise markers)
    /// so providers or stale caches don't beat real lyrics.
    /// </summary>
    public static bool IsJunkAutoCaptionRaw(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        int tagLines = 0;
        int nonEmpty = 0;
        foreach (string line in raw.Replace("\r", "").Split('\n'))
        {
            string s = Stamp.Replace(line.Trim(), "");
            s = ElrcWordTag.Replace(s, "");
            s = TagPrefix.Replace(s, "").Trim();
            if (s.Length == 0 || s.StartsWith("[x-ml-", StringComparison.OrdinalIgnoreCase)) continue;
            nonEmpty++;
            if (AutoCaptionTagRegex.IsMatch(s))
            {
                tagLines++;
                string stripped = AutoCaptionTagRegex.Replace(s, "").Trim();
                if (stripped.Length > 0) return true; // inline tag mid-sentence like "アスファルトに[音楽]"
            }
        }
        return tagLines >= 2 || (tagLines >= 1 && nonEmpty <= 4);
    }

    static bool IsJunkAutoCaption(LyricsResult r)
    {
        if (r == null || r.Lines == null || r.Lines.Count == 0) return false;
        int tagLines = 0;
        int nonEmpty = 0;
        for (int i = 0; i < r.Lines.Count; i++)
        {
            string txt = (r.Lines[i].Text ?? "").Trim();
            if (txt.Length == 0) continue;
            nonEmpty++;
            if (AutoCaptionTagRegex.IsMatch(txt))
            {
                tagLines++;
                string stripped = AutoCaptionTagRegex.Replace(txt, "").Trim();
                if (stripped.Length > 0) return true;
            }
        }
        return tagLines >= 2 || (tagLines >= 1 && nonEmpty <= 4);
    }

    static double ParseStampMatch(Match m)
    {
        double t = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 60.0 +
                   int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        if (m.Groups[3].Success)
        {
            string frac = m.Groups[3].Value;
            if (frac.Length == 1) t += int.Parse(frac, CultureInfo.InvariantCulture) / 10.0;
            else if (frac.Length == 2) t += int.Parse(frac, CultureInfo.InvariantCulture) / 100.0;
            else if (frac.Length == 3) t += int.Parse(frac, CultureInfo.InvariantCulture) / 1000.0;
            else t += double.Parse("0." + frac, CultureInfo.InvariantCulture);
        }
        return t;
    }

    static List<LyricWord> ParseYrcWords(string rawBody, double lineStartT)
    {
        MatchCollection wm = YrcWordTag.Matches(rawBody);
        if (wm.Count == 0) return null;
        List<LyricWord> words = new List<LyricWord>();
        for (int i = 0; i < wm.Count; i++)
        {
            Match m = wm[i];
            string sStr = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[3].Value;
            string dStr = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[4].Value;
            long sMs = 0, dMs = 250;
            long.TryParse(sStr, NumberStyles.Any, CultureInfo.InvariantCulture, out sMs);
            long.TryParse(dStr, NumberStyles.Any, CultureInfo.InvariantCulture, out dMs);
            bool isKrcRel = m.Groups[3].Success;
            double wt;
            if (isKrcRel)
            {
                wt = lineStartT + (sMs / 1000.0);
            }
            else
            {
                wt = sMs >= 1000 || lineStartT <= 0.01 ? (sMs / 1000.0) : (lineStartT + sMs / 1000.0);
                if (wt < lineStartT - 0.5) wt = lineStartT + (sMs / 1000.0);
            }
            double endT = wt + Math.Max(0.05, dMs / 1000.0);
            int textStart = m.Index + m.Length;
            int textEnd = (i + 1 < wm.Count) ? wm[i + 1].Index : rawBody.Length;
            string seg = textEnd > textStart ? rawBody.Substring(textStart, textEnd - textStart) : "";
            if (seg.Length == 0) continue;
            if (seg.Trim().Length == 0 && words.Count > 0)
            {
                words[words.Count - 1].Text += seg;
                continue;
            }
            words.Add(new LyricWord { Text = seg, StartT = wt, EndT = endT });
        }
        return words.Count > 0 ? words : null;
    }

    static string MapSingerLabelToAgent(string rawSinger, List<string> seenSingers)
    {
        if (string.IsNullOrWhiteSpace(rawSinger)) return null;
        string s = rawSinger.Trim();
        string low = s.ToLowerInvariant();
        if (low == "ti" || low == "ar" || low == "al" || low == "by" || low == "offset" || low == "length" || low == "re" || low == "ve" ||
            low == "verse" || low == "chorus" || low == "intro" || low == "outro" || low == "bridge" || low == "hook" || low == "pre-chorus" || low == "instrumental")
            return null;
        if (low == "all" || low == "both" || low == "together" || low == "duet" || low == "chorus/all" || s == "合唱" || s == "全員" || s == "二人")
            return "v1000";
        if (low == "v1" || low == "v2" || low == "v3" || low == "v1000")
            return low;
        int idx = -1;
        for (int i = 0; i < seenSingers.Count; i++)
        {
            if (string.Equals(seenSingers[i], s, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
        }
        if (idx < 0)
        {
            idx = seenSingers.Count;
            seenSingers.Add(s);
        }
        if (idx == 0) return "v1";
        if (idx == 1) return "v2";
        return "v1000";
    }

    public static void SynthesizeOrSubdivideWords(LyricLine l)
    {
        // Only genuine word/syllable-timed lines (TTML / ELRC / YRC) should use word-by-word rendering.
        // Line-synced LRC lines keep Words == null so the whole active line highlights cleanly without fake mid-line wipes.
        if (l == null || string.IsNullOrEmpty(l.Text) || l.Words == null || l.Words.Count == 0) return;
        double lineStart = l.T >= 0 ? l.T : 0.0;
        double lineEnd = l.EndT > lineStart ? l.EndT : (lineStart + 3.2);

        // Subdivide multi-hyphen tokens or unsplit line-level CJK/long tokens into lexical word chunks so ruby aligns cleanly without 1-char stretching
        {
            bool needsSub = false;
            int wCount = l.Words.Count;
            for (int i = 0; i < wCount; i++)
            {
                string wt = l.Words[i].Text ?? "";
                string wtTrim = wt.Trim();
                if (wt.IndexOf('-') >= 0 && wt.Length > 4) { needsSub = true; break; }
                if (Romanizer.HasCjk(wtTrim) && ((wCount == 1 && wtTrim.Length >= 3) || wtTrim.Length >= 6)) { needsSub = true; break; }
                if (!Romanizer.HasCjk(wtTrim) && wtTrim.Length > 14) { needsSub = true; break; }
            }
            if (!needsSub) return;

            List<LyricWord> expanded = new List<LyricWord>(l.Words.Count + 4);
            for (int i = 0; i < l.Words.Count; i++)
            {
                LyricWord w = l.Words[i];
                string wt = w.Text ?? "";
                string wtTrim = wt.Trim();
                List<string> pieces = new List<string>();
                if (Romanizer.HasCjk(wtTrim) && JpRomaji.Available && wt.IndexOf('-') < 0 &&
                    ((wCount == 1 && wtTrim.Length >= 3) || wtTrim.Length >= 6))
                {
                    pieces = JpRomaji.SplitPhraseSurfaces(wt);
                }
                else
                {
                    MatchCollection subs = WordTokenRx.Matches(wt);
                    if (subs.Count <= 1 && wtTrim.Length <= 14)
                    {
                        expanded.Add(w);
                        continue;
                    }
                    if (subs.Count > 1)
                    {
                        for (int m = 0; m < subs.Count; m++) pieces.Add(subs[m].Value);
                    }
                    else
                    {
                        for (int c = 0; c < wt.Length; c += 6)
                            pieces.Add(wt.Substring(c, Math.Min(6, wt.Length - c)));
                    }
                }
                if (pieces == null || pieces.Count <= 1)
                {
                    expanded.Add(w);
                    continue;
                }
                int totLen = 0;
                for (int p = 0; p < pieces.Count; p++) totLen += Math.Max(1, pieces[p].Trim().Length);
                if (totLen <= 0) totLen = 1;
                double wSpan = Math.Max(0.05, w.EndT - w.StartT);
                int accLen = 0;
                string[] provRomToks = (l.RomFromProvider && !string.IsNullOrEmpty(w.Rom))
                    ? w.Rom.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                    : null;
                for (int p = 0; p < pieces.Count; p++)
                {
                    int pLen = Math.Max(1, pieces[p].Trim().Length);
                    double sT = w.StartT + wSpan * ((double)accLen / totLen);
                    accLen += pLen;
                    double eT = w.StartT + wSpan * ((double)accLen / totLen);
                    string pieceRom = w.Rom ?? "";
                    if (provRomToks != null && provRomToks.Length > 0)
                    {
                        int rs = (p * provRomToks.Length) / pieces.Count;
                        int re = ((p + 1) * provRomToks.Length) / pieces.Count;
                        if (re > rs)
                            pieceRom = string.Join(" ", provRomToks, rs, re - rs);
                        else
                            pieceRom = "";
                    }
                    expanded.Add(new LyricWord { Text = pieces[p], Rom = pieceRom, StartT = sT, EndT = Math.Max(sT + 0.04, eT) });
                }
            }
            l.Words = expanded;
        }
    }

    static List<LyricWord> ParseElrcWords(string rawBody, double lineStartT)
    {
        MatchCollection wm = ElrcWordTag.Matches(rawBody);
        if (wm.Count == 0) return null;
        List<LyricWord> words = new List<LyricWord>();
        for (int i = 0; i < wm.Count; i++)
        {
            double wt = ParseStampMatch(wm[i]);
            int textStart = wm[i].Index + wm[i].Length;
            int textEnd = (i + 1 < wm.Count) ? wm[i + 1].Index : rawBody.Length;
            double nextT = (i + 1 < wm.Count) ? ParseStampMatch(wm[i + 1]) : (wt + 0.35);
            string seg = textEnd > textStart ? rawBody.Substring(textStart, textEnd - textStart) : "";
            if (seg.Trim().Length == 0)
            {
                if (words.Count > 0 && wt > words[words.Count - 1].StartT)
                    words[words.Count - 1].EndT = wt;
                continue;
            }
            if (i + 1 < wm.Count && seg.EndsWith(" "))
            {
                string trimmedSeg = seg.TrimEnd();
                if (trimmedSeg.Length > 0 && IsCjkWordChar(trimmedSeg[trimmedSeg.Length - 1]))
                {
                    int nextStart = wm[i + 1].Index + wm[i + 1].Length;
                    if (nextStart < rawBody.Length && IsCjkWordChar(rawBody[nextStart]))
                        seg = trimmedSeg;
                }
            }
            words.Add(new LyricWord
            {
                Text = seg,
                StartT = wt >= 0 ? wt : lineStartT,
                EndT = Math.Max(wt + 0.08, nextT)
            });
        }
        return words.Count > 0 ? words : null;
    }

    static List<LyricWord> ParsePipeWordLine(string trimmed, string parentLineText)
    {
        string inner = trimmed.Substring(1, trimmed.Length - 2);
        string[] parts = inner.Split('|');
        List<LyricWord> words = new List<LyricWord>();
        int scanIdx = 0;
        string refText = parentLineText ?? "";
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i];
            int lastColon = p.LastIndexOf(':');
            if (lastColon <= 0) continue;
            int prevColon = p.LastIndexOf(':', lastColon - 1);
            if (prevColon <= 0) continue;
            string wText = p.Substring(0, prevColon);
            double sT, eT;
            if (double.TryParse(p.Substring(prevColon + 1, lastColon - prevColon - 1), NumberStyles.Any, CultureInfo.InvariantCulture, out sT) &&
                double.TryParse(p.Substring(lastColon + 1), NumberStyles.Any, CultureInfo.InvariantCulture, out eT))
            {
                if (wText.Length > 0 && i < parts.Length - 1 && !wText.EndsWith(" ") && !wText.EndsWith("-"))
                {
                    if (refText.Length > 0)
                    {
                        int hit = refText.IndexOf(wText, scanIdx, StringComparison.Ordinal);
                        if (hit >= 0)
                        {
                            int after = hit + wText.Length;
                            scanIdx = after;
                            if (after < refText.Length && refText[after] == ' ')
                                wText += " ";
                        }
                    }
                    else if (!IsCjkWordChar(wText[wText.Length - 1]))
                    {
                        wText += " ";
                    }
                }
                words.Add(new LyricWord { Text = wText, StartT = sT, EndT = Math.Max(sT + 0.05, eT) });
            }
        }
        return words.Count > 0 ? words : null;
    }

    static List<LyricWord> ParsePipeRomLine(string trimmed)
    {
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < 7) return null;
        string inner = trimmed.Substring(5, trimmed.Length - 6);
        string[] parts = inner.Split('|');
        List<LyricWord> words = new List<LyricWord>();
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i];
            int lastColon = p.LastIndexOf(':');
            if (lastColon <= 0) continue;
            int prevColon = p.LastIndexOf(':', lastColon - 1);
            if (prevColon <= 0) continue;
            string wText = WebUtility.HtmlDecode(p.Substring(0, prevColon)).Trim();
            double sT, eT;
            if (wText.Length > 0 &&
                double.TryParse(p.Substring(prevColon + 1, lastColon - prevColon - 1), NumberStyles.Any, CultureInfo.InvariantCulture, out sT) &&
                double.TryParse(p.Substring(lastColon + 1), NumberStyles.Any, CultureInfo.InvariantCulture, out eT))
            {
                words.Add(new LyricWord { Text = wText, StartT = sT, EndT = Math.Max(sT + 0.05, eT) });
            }
        }
        return words.Count > 0 ? words : null;
    }

    static bool IsRedundantRom(string orig, string rom)
    {
        if (string.IsNullOrWhiteSpace(rom) || string.IsNullOrWhiteSpace(orig)) return true;
        string a = Regex.Replace(orig.Trim(), @"\s+", " ");
        string b = Regex.Replace(rom.Trim(), @"\s+", " ");
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
        if (!Romanizer.HasCjk(a))
        {
            bool hasNonLatin = false;
            for (int i = 0; i < a.Length; i++)
            {
                char c = a[i];
                if (c > 0x024F && !char.IsPunctuation(c) && !char.IsSymbol(c) && !char.IsWhiteSpace(c))
                {
                    hasNonLatin = true;
                    break;
                }
            }
            if (!hasNonLatin) return true;
        }
        return false;
    }

    static void AssignTimedRomWords(LyricLine line, List<LyricWord> romWords)
    {
        if (line == null || romWords == null || romWords.Count == 0) return;
        StringBuilder full = new StringBuilder();
        for (int ri = 0; ri < romWords.Count; ri++)
        {
            string rt = (romWords[ri].Text ?? "").Trim();
            if (rt.Length == 0) continue;
            if (full.Length > 0) full.Append(' ');
            full.Append(rt);
        }
        if (IsRedundantRom(line.Text, full.ToString())) return;
        if (string.IsNullOrEmpty(line.Rom) && full.Length > 0)
            line.Rom = full.ToString();
        line.RomFromProvider = true;

        if (line.Words == null || line.Words.Count == 0) return;
        for (int wi = 0; wi < line.Words.Count; wi++)
            if (line.Words[wi] != null) line.Words[wi].Rom = "";

        for (int ri = 0; ri < romWords.Count; ri++)
        {
            LyricWord rw = romWords[ri];
            string rt = (rw.Text ?? "").Trim();
            if (rt.Length == 0) continue;

            int bestIdx = -1;
            double bestOverlap = 0.0;
            double rwMid = (rw.StartT + rw.EndT) * 0.5;
            double bestDist = double.MaxValue;

            for (int wi = 0; wi < line.Words.Count; wi++)
            {
                LyricWord mw = line.Words[wi];
                if (mw == null) continue;
                double ov = Math.Min(rw.EndT, mw.EndT) - Math.Max(rw.StartT, mw.StartT);
                double mwMid = (mw.StartT + mw.EndT) * 0.5;
                double dist = Math.Abs(rwMid - mwMid);
                if (ov > bestOverlap + 0.0001 || (Math.Abs(ov - bestOverlap) <= 0.0001 && bestOverlap <= 0.0 && dist < bestDist))
                {
                    bestOverlap = Math.Max(0.0, ov);
                    bestDist = dist;
                    bestIdx = wi;
                }
            }
            if (bestIdx >= 0)
            {
                LyricWord target = line.Words[bestIdx];
                if (!IsRedundantRom(target.Text, rt))
                    target.Rom = string.IsNullOrEmpty(target.Rom) ? rt : (target.Rom + " " + rt);
            }
        }
    }

    public static LyricsResult ParseLrc(string text)
    {
        LyricsResult res = new LyricsResult();
        res.RawText = text ?? "";
        LyricLine lastAdded = null;
        List<string> seenSingers = new List<string>();
        string currentSectionAgent = null;
        foreach (string raw in (text ?? "").Replace("\r", "").Split('\n'))
        {
            string trimmed = raw.Trim();
            if (trimmed.StartsWith("{rom}", StringComparison.Ordinal))
            {
                if (lastAdded != null)
                {
                    string pr = WebUtility.HtmlDecode(trimmed.Substring(5)).Trim();
                    if (pr.Length > 0 && !IsRedundantRom(lastAdded.Text, pr))
                    {
                        lastAdded.Rom = pr;
                        lastAdded.RomFromProvider = true;
                    }
                }
                continue;
            }
            if (trimmed.StartsWith("<rom|", StringComparison.Ordinal) && trimmed.EndsWith(">"))
            {
                if (lastAdded != null)
                    AssignTimedRomWords(lastAdded, ParsePipeRomLine(trimmed));
                continue;
            }
            if (trimmed.StartsWith("<") && trimmed.EndsWith(">") && trimmed.IndexOf(':') >= 0 && !ElrcWordTag.IsMatch(trimmed))
            {
                if (lastAdded != null && (lastAdded.Words == null || lastAdded.Words.Count == 0))
                    lastAdded.Words = ParsePipeWordLine(trimmed, lastAdded.Text);
                continue;
            }
            Match yrcLineM = YrcLineStamp.Match(trimmed);
            MatchCollection ms = Stamp.Matches(raw);
            if (ms.Count == 0 && !yrcLineM.Success) continue;
            string afterStamps = yrcLineM.Success
                ? trimmed.Substring(yrcLineM.Length).Trim()
                : Stamp.Replace(raw, "").Trim();

            bool isBg = false;
            string agent = null;
            Match tm = TagPrefix.Match(afterStamps);
            if (tm.Success)
            {
                string prefix = tm.Value;
                if (prefix.IndexOf("{bg}", StringComparison.OrdinalIgnoreCase) >= 0)
                    isBg = true;
                Match am = AgentTagRx.Match(prefix);
                if (am.Success)
                    agent = am.Groups[1].Value.Trim();
                afterStamps = afterStamps.Substring(tm.Length).Trim();
            }

            string stripped = StripElrcAndCleanSpaces(afterStamps);
            stripped = YrcWordTag.Replace(stripped, "");
            string content = WebUtility.HtmlDecode(Regex.Replace(stripped, @"\s{2,}", " ").Trim());

            if (string.IsNullOrEmpty(agent) && content.Length > 0)
            {
                Match bm = InlineSingerBracketRx.Match(content);
                if (bm.Success)
                {
                    string mapped = MapSingerLabelToAgent(bm.Groups[1].Value, seenSingers);
                    if (mapped != null)
                    {
                        string rem = content.Substring(bm.Length).Trim();
                        if (rem.Length == 0)
                        {
                            currentSectionAgent = mapped;
                            continue;
                        }
                        agent = mapped;
                        currentSectionAgent = mapped;
                        content = rem;
                    }
                }
                else
                {
                    Match cm = InlineSingerColonRx.Match(content);
                    if (cm.Success)
                    {
                        string sLbl = cm.Groups[1].Success ? cm.Groups[1].Value : cm.Groups[2].Value;
                        string mapped = MapSingerLabelToAgent(sLbl, seenSingers);
                        if (mapped != null)
                        {
                            agent = mapped;
                            currentSectionAgent = mapped;
                            content = content.Substring(cm.Length).Trim();
                        }
                    }
                }
                if (string.IsNullOrEmpty(agent) && currentSectionAgent != null)
                    agent = currentSectionAgent;
            }

            if (yrcLineM.Success)
            {
                long sMs = 0, dMs = 3000;
                long.TryParse(yrcLineM.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out sMs);
                long.TryParse(yrcLineM.Groups[2].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out dMs);
                double t = sMs / 1000.0;
                LyricLine l = new LyricLine();
                l.T = t;
                l.EndT = t + Math.Max(0.25, dMs / 1000.0);
                l.Text = content;
                l.IsBackground = isBg;
                l.Agent = agent;
                l.Words = content.Length > 0 ? (ParseYrcWords(afterStamps, t) ?? ParseElrcWords(afterStamps, t)) : null;
                res.Lines.Add(l);
                lastAdded = l;
                continue;
            }

            foreach (Match m in ms)
            {
                double t = ParseStampMatch(m);
                LyricLine l = new LyricLine();
                l.T = t;
                l.Text = content;
                l.IsBackground = isBg;
                l.Agent = agent;
                l.Words = content.Length > 0 ? (ParseElrcWords(afterStamps, t) ?? ParseYrcWords(afterStamps, t)) : null;
                res.Lines.Add(l);
                lastAdded = l;
            }
        }
        res.Lines.Sort(delegate(LyricLine a, LyricLine b)
        {
            int c = a.T.CompareTo(b.T);
            if (c != 0) return c;
            return a.IsBackground.CompareTo(b.IsBackground);
        });

        // Fold {bg} background vocal lines into their parent vocal line's BackgroundText
        List<LyricLine> merged = new List<LyricLine>(res.Lines.Count);
        for (int i = 0; i < res.Lines.Count; i++)
        {
            LyricLine cur = res.Lines[i];
            if (cur.IsBackground && cur.Text.Length > 0 && merged.Count > 0)
            {
                LyricLine prev = merged[merged.Count - 1];
                if (!prev.IsBackground && prev.Text.Length > 0 && Math.Abs(cur.T - prev.T) <= 4.0)
                {
                    string bgClean = cur.Text;
                    if (!bgClean.StartsWith("(")) bgClean = "(" + bgClean + ")";
                    prev.BackgroundText = string.IsNullOrEmpty(prev.BackgroundText)
                        ? bgClean
                        : (prev.BackgroundText + " " + bgClean);
                    continue;
                }
            }
            merged.Add(cur);
        }
        res.Lines = merged;

        for (int i = 0; i < res.Lines.Count; i++)
        {
            LyricLine l = res.Lines[i];
            double nextT = (i + 1 < res.Lines.Count) ? res.Lines[i + 1].T : (l.T + 5.0);
            if (l.Words != null && l.Words.Count > 0)
            {
                double lastW = l.Words[l.Words.Count - 1].EndT;
                l.EndT = lastW > l.T ? Math.Min(nextT, lastW) : nextT;
            }
            else if (l.EndT <= l.T)
            {
                l.EndT = nextT;
            }
            SynthesizeOrSubdivideWords(l);
        }

        res.Synced = HasRealSyncTimestamps(res.Lines);
        if (!res.Synced)
        {
            for (int i = 0; i < res.Lines.Count; i++)
            {
                res.Lines[i].T = -1;
                res.Lines[i].EndT = 0;
                res.Lines[i].Words = null;
            }
        }
        return res;
    }

    public static bool HasRealSyncTimestamps(List<LyricLine> lines)
    {
        if (lines == null || lines.Count == 0) return false;
        int nonEmpty = 0;
        int zeroCount = 0;
        int distinctCount = 0;
        double minT = double.MaxValue;
        double maxT = double.MinValue;
        double lastDistinctT = double.NegativeInfinity;
        for (int i = 0; i < lines.Count; i++)
        {
            LyricLine l = lines[i];
            if (l == null || string.IsNullOrWhiteSpace(l.Text)) continue;
            if (l.T < 0) return false;
            nonEmpty++;
            if (l.T <= 0.001) zeroCount++;
            if (l.T < minT) minT = l.T;
            if (l.T > maxT) maxT = l.T;
            if (distinctCount == 0 || Math.Abs(l.T - lastDistinctT) > 0.01)
            {
                distinctCount++;
                lastDistinctT = l.T;
            }
        }
        if (nonEmpty == 0) return false;
        if (nonEmpty == 1) return maxT > 0.01;
        if (distinctCount < 2 || (maxT - minT) <= 0.05) return false;
        if (nonEmpty >= 4 && zeroCount >= nonEmpty - 1) return false;
        return true;
    }

    static LyricsResult ParsePlain(string text)
    {
        LyricsResult res = new LyricsResult();
        res.RawText = text ?? "";
        foreach (string raw in (text ?? "").Replace("\r", "").Split('\n'))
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
        string d = System.IO.Path.Combine(Util.AppDataDir(), "lyrics");
        Directory.CreateDirectory(d);
        return d;
    }

    public static string DiskCacheDir()
    {
        return CacheDir();
    }

    public static void ClearDiskCache()
    {
        try
        {
            string dir = CacheDir();
            foreach (string f in Directory.GetFiles(dir))
            {
                try { File.Delete(f); } catch { }
            }
        }
        catch { }
    }

    public static string CacheFile(Track t)
    {
        using (MD5 md5 = MD5.Create())
        {
            byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(t.Src.ToLowerInvariant()));
            StringBuilder sb = new StringBuilder();
            foreach (byte b in h) sb.Append(b.ToString("x2"));
            return System.IO.Path.Combine(CacheDir(), sb.ToString() + ".lrc");
        }
    }

    public static void ClearTrackCache(Track t)
    {
        if (t == null || string.IsNullOrEmpty(t.Src)) return;
        try { string cf = CacheFile(t); if (File.Exists(cf)) File.Delete(cf); } catch { }
        try { string pf = PlainCacheFile(t); if (File.Exists(pf)) File.Delete(pf); } catch { }
    }

    public static LyricsResult SaveCustomLyrics(Track t, string rawText)
    {
        LyricsResult r = ParseLrc(rawText ?? "");
        if (!r.Synced || r.Lines.Count == 0)
            r = ParsePlain(rawText ?? "");
        if (t != null && !string.IsNullOrEmpty(t.Src))
        {
            ClearTrackCache(t);
            try
            {
                if (r.Synced) File.WriteAllText(CacheFile(t), rawText ?? "", Encoding.UTF8);
                else File.WriteAllText(PlainCacheFile(t), rawText ?? "", Encoding.UTF8);
            }
            catch { }
        }
        return r;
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
                    if (File.Exists(cache))
                    {
                        string rawCache = File.ReadAllText(cache, Encoding.UTF8);
                        r = ParseLrc(rawCache);
                        if (r != null && IsJunkAutoCaption(r) && online)
                        {
                            r = null;
                            try { File.Delete(cache); } catch { }
                        }
                        if (r != null && r.Synced &&
                            rawCache.IndexOf("[x-ml-v:4]", StringComparison.Ordinal) < 0 &&
                            (!HasWordSync(r) || (HasAnyCjkLine(r) && !HasProviderRom(r))) &&
                            online && Source == 0)
                        {
                            LyricsResult upgraded = FetchOnline(t);
                            if (upgraded != null && upgraded.Lines.Count > 0 &&
                                (HasProviderRom(upgraded) || (!HasWordSync(r) && HasWordSync(upgraded))))
                            {
                                r = upgraded;
                            }
                            else
                            {
                                try
                                {
                                    string stamped = rawCache.Replace("[x-ml-v:3]\n", "").Replace("[x-ml-v:3]", "")
                                                             .Replace("[x-ml-v:2]\n", "").Replace("[x-ml-v:2]", "");
                                    File.WriteAllText(cache, "[x-ml-v:4]\n" + stamped.TrimStart('\r', '\n'), Encoding.UTF8);
                                }
                                catch { }
                            }
                        }
                    }
                }
                if (r == null || r.Lines.Count == 0)
                {
                    string pc = PlainCacheFile(t);
                    if (File.Exists(pc))
                    {
                        r = ParsePlain(File.ReadAllText(pc, Encoding.UTF8));
                        if (r != null && IsJunkAutoCaption(r) && online)
                        {
                            r = null;
                            try { File.Delete(pc); } catch { }
                        }
                    }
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

}
