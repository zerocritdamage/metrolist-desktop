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
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

static partial class LyricsService
{
    // ---------- BetterLyrics (Metrolist API: https://lyrics-api.boidu.dev/getLyrics + TTMLParser) ----------
    const string TtmlParamNs = "http://www.w3.org/ns/ttml#parameter";
    const string TtmlMetaNs = "http://www.w3.org/ns/ttml#metadata";
    const string TtmlItunesNs = "http://music.apple.com/lyric-ttml-internal";
    const string TtmlLrcNs = "http://lrc.red/lyric-ttml-internal";

    static string FetchBetterLyricsOnce(string title, string artist, int dur, string album, JavaScriptSerializer js)
    {
        try
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            StringBuilder url = new StringBuilder("https://lyrics-api.boidu.dev/getLyrics?s=");
            url.Append(Uri.EscapeDataString(title ?? ""));
            url.Append("&a=").Append(Uri.EscapeDataString(artist ?? ""));
            if (dur > 0)
                url.Append("&d=").Append(dur);
            if (!string.IsNullOrWhiteSpace(album))
                url.Append("&al=").Append(Uri.EscapeDataString(album.Trim()));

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
            string ttml = Util.DictStr(root, "ttml");
            return string.IsNullOrWhiteSpace(ttml) ? null : ttml.Trim();
        }
        catch { return null; }
    }

    static string FetchBetterLyrics(Track t, string artist, string title, JavaScriptSerializer js)
    {
        string album = (t != null && !string.IsNullOrWhiteSpace(t.Album)) ? t.Album.Trim() : null;
        int dur = t != null ? t.Dur : 0;
        string ttml = FetchBetterLyricsOnce(title, artist, dur, album, js);
        if (string.IsNullOrEmpty(ttml) && !string.IsNullOrEmpty(album))
            ttml = FetchBetterLyricsOnce(title, artist, dur, null, js);
        return ttml;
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
        public double EndTime;
        public string Agent = "";
        public string Key = "";
        public bool IsBackground;
        public string RomanText = "";
        public List<TtmlSpanInfo> RomanWords = new List<TtmlSpanInfo>();
        public List<TtmlSpanInfo> Words = new List<TtmlSpanInfo>();
        public List<TtmlParsedLine> BackgroundLines = new List<TtmlParsedLine>();
    }

    static string TtmlAttr(XmlElement el, string localName)
    {
        string v = el.GetAttribute("itunes:" + localName);
        if (!string.IsNullOrEmpty(v)) return v;
        v = el.GetAttribute(localName, TtmlItunesNs);
        if (!string.IsNullOrEmpty(v)) return v;
        v = el.GetAttribute("lrc:" + localName);
        if (!string.IsNullOrEmpty(v)) return v;
        v = el.GetAttribute(localName, TtmlLrcNs);
        if (!string.IsNullOrEmpty(v)) return v;
        v = el.GetAttribute("ttm:" + localName);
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
        string endAttr = TtmlTimingAttr(p, "end");
        double endSec = (!string.IsNullOrEmpty(endAttr) && TtmlTime(endAttr) >= 0) ? (TtmlTime(endAttr) + offset) : -1;
        string agent = TtmlAttr(p, "agent") ?? "";
        string pKey = TtmlAttr(p, "key");
        if (string.IsNullOrEmpty(pKey)) pKey = TtmlAttr(p, "for");
        if (string.IsNullOrEmpty(pKey)) pKey = TtmlAttr(p, "id");

        List<TtmlSpanInfo> spanInfos = new List<TtmlSpanInfo>();
        List<TtmlSpanInfo> inlineRomSpans = new List<TtmlSpanInfo>();
        StringBuilder inlineRomTextSb = new StringBuilder();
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
                else if (role == "x-roman")
                {
                    bool hadChildSpans = false;
                    for (XmlNode rc = el.FirstChild; rc != null; rc = rc.NextSibling)
                    {
                        XmlElement romEl = rc as XmlElement;
                        if (romEl != null && romEl.LocalName == "span")
                        {
                            hadChildSpans = true;
                            ParseTtmlWordSpan(romEl, offset, inlineRomSpans);
                        }
                    }
                    if (!hadChildSpans)
                    {
                        string rb = TtmlTimingAttr(el, "begin");
                        string re = TtmlTimingAttr(el, "end");
                        if (!string.IsNullOrEmpty(rb) && !string.IsNullOrEmpty(re))
                            ParseTtmlWordSpan(el, offset, inlineRomSpans);
                        else
                        {
                            string rt = (el.InnerText ?? "").Trim();
                            if (rt.Length > 0)
                            {
                                if (inlineRomTextSb.Length > 0) inlineRomTextSb.Append(' ');
                                inlineRomTextSb.Append(rt);
                            }
                        }
                    }
                }
                else if (role != "x-translation")
                {
                    ParseTtmlWordSpan(el, offset, spanInfos);
                }
            }
        }

        List<TtmlSpanInfo> words = MergeTtmlSpansIntoWords(spanInfos);
        List<TtmlSpanInfo> inlineRomWords = MergeTtmlSpansIntoWords(inlineRomSpans);
        string inlineRomText = inlineRomWords.Count > 0 ? BuildTtmlLineText(inlineRomWords) : inlineRomTextSb.ToString().Trim();
        string lineText = words.Count == 0 ? GetDirectTtmlText(p).Trim() : BuildTtmlLineText(words);

        if (lineText.Length > 0)
        {
            TtmlParsedLine pl = new TtmlParsedLine
            {
                Text = lineText,
                StartTime = startTime,
                EndTime = endSec > startTime ? endSec : (words.Count > 0 ? words[words.Count - 1].EndTime : startTime + 4.0),
                Agent = agent,
                Key = pKey ?? "",
                IsBackground = isPBackground,
                RomanText = inlineRomText ?? "",
                RomanWords = inlineRomWords,
                Words = words
            };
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
            lines.Add(new TtmlParsedLine { Text = bgText.ToString(), StartTime = bgMin, Agent = agent, IsBackground = true });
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

    static void ParseTransliterationEntries(XmlElement container, double offset, List<TtmlParsedLine> outLines)
    {
        for (XmlNode ch = container.FirstChild; ch != null; ch = ch.NextSibling)
        {
            XmlElement child = ch as XmlElement;
            if (child == null) continue;
            string name = child.LocalName;
            if (name == "transliteration")
            {
                ParseTransliterationEntries(child, offset, outLines);
            }
            else if (name == "text" || name == "p")
            {
                string lineKey = TtmlAttr(child, "for");
                if (string.IsNullOrEmpty(lineKey)) lineKey = TtmlAttr(child, "key");
                if (string.IsNullOrEmpty(lineKey)) lineKey = TtmlAttr(child, "id");

                List<TtmlSpanInfo> spanInfos = new List<TtmlSpanInfo>();
                string firstBegin = null;
                for (XmlNode sc = child.FirstChild; sc != null; sc = sc.NextSibling)
                {
                    XmlElement spanEl = sc as XmlElement;
                    if (spanEl != null && spanEl.LocalName == "span")
                    {
                        if (firstBegin == null)
                        {
                            string fb = TtmlTimingAttr(spanEl, "begin");
                            if (!string.IsNullOrEmpty(fb)) firstBegin = fb;
                        }
                        ParseTtmlWordSpan(spanEl, offset, spanInfos);
                    }
                }

                List<TtmlSpanInfo> words = MergeTtmlSpansIntoWords(spanInfos);
                string lineText = words.Count == 0 ? (child.InnerText ?? "").Trim() : BuildTtmlLineText(words);
                if (lineText.Length == 0) continue;

                double startSec = -1;
                if (words.Count > 0)
                    startSec = words[0].StartTime;
                else
                {
                    string tb = !string.IsNullOrEmpty(firstBegin) ? firstBegin : TtmlTimingAttr(child, "begin");
                    double parsed = !string.IsNullOrEmpty(tb) ? TtmlTime(tb) : -1;
                    if (parsed >= 0) startSec = parsed + offset;
                }

                double endSec = -1;
                if (words.Count > 0)
                    endSec = words[words.Count - 1].EndTime;
                else
                {
                    string te = TtmlTimingAttr(child, "end");
                    double parsed = !string.IsNullOrEmpty(te) ? TtmlTime(te) : -1;
                    if (parsed >= 0) endSec = parsed + offset;
                }

                outLines.Add(new TtmlParsedLine
                {
                    Text = lineText,
                    StartTime = startSec,
                    EndTime = endSec,
                    Key = lineKey ?? "",
                    Words = words
                });
            }
        }
    }

    static bool IsLatinTranslitLang(XmlElement el)
    {
        if (el == null) return false;
        string lang = el.GetAttribute("xml:lang");
        if (string.IsNullOrEmpty(lang)) lang = el.GetAttribute("lang");
        if (string.IsNullOrEmpty(lang)) return false;
        return lang.IndexOf("Latn", StringComparison.OrdinalIgnoreCase) >= 0 ||
               lang.IndexOf("rom", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static List<TtmlParsedLine> ParseTtmlTransliterations(XmlElement root, double globalOffset)
    {
        List<TtmlParsedLine> result = new List<TtmlParsedLine>();
        WalkForTtmlTransliterations(root, globalOffset, result);
        return result;
    }

    static void WalkForTtmlTransliterations(XmlElement node, double offset, List<TtmlParsedLine> outLines)
    {
        for (XmlNode ch = node.FirstChild; ch != null; ch = ch.NextSibling)
        {
            XmlElement child = ch as XmlElement;
            if (child == null) continue;
            string name = child.LocalName;
            if (name == "transliterations")
            {
                List<XmlElement> translits = new List<XmlElement>();
                for (XmlNode tc = child.FirstChild; tc != null; tc = tc.NextSibling)
                {
                    XmlElement tel = tc as XmlElement;
                    if (tel != null && tel.LocalName == "transliteration")
                        translits.Add(tel);
                }
                if (translits.Count > 0)
                {
                    XmlElement picked = null;
                    for (int i = 0; i < translits.Count; i++)
                    {
                        if (IsLatinTranslitLang(translits[i])) { picked = translits[i]; break; }
                    }
                    if (picked != null)
                        ParseTransliterationEntries(picked, offset, outLines);
                    else
                    {
                        for (int i = 0; i < translits.Count && outLines.Count == 0; i++)
                            ParseTransliterationEntries(translits[i], offset, outLines);
                    }
                }
                else
                {
                    ParseTransliterationEntries(child, offset, outLines);
                }
            }
            else if (name == "transliteration")
            {
                ParseTransliterationEntries(child, offset, outLines);
            }
            else
            {
                WalkForTtmlTransliterations(child, offset, outLines);
            }
        }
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
                    List<TtmlParsedLine> romanLines = ParseTtmlTransliterations(root, globalOffset);
                    Dictionary<string, TtmlParsedLine> romanKeyMap = new Dictionary<string, TtmlParsedLine>(StringComparer.Ordinal);
                    int mainTotal = 0;
                    for (int li = 0; li < lines.Count; li++)
                        if (!lines[li].IsBackground) mainTotal++;
                    for (int ri = 0; ri < romanLines.Count; ri++)
                    {
                        TtmlParsedLine rl = romanLines[ri];
                        if (!string.IsNullOrEmpty(rl.Key) && !romanKeyMap.ContainsKey(rl.Key))
                            romanKeyMap[rl.Key] = rl;
                    }

                    int mainIdx = 0;
                    StringBuilder sb = new StringBuilder(lines.Count * 96);
                    for (int li = 0; li < lines.Count; li++)
                    {
                        TtmlParsedLine line = lines[li];
                        if (!line.IsBackground)
                        {
                            int curMainIdx = mainIdx++;
                            if (string.IsNullOrEmpty(line.RomanText) && romanLines.Count > 0)
                            {
                                TtmlParsedLine rm = null;
                                if (!string.IsNullOrEmpty(line.Key))
                                    romanKeyMap.TryGetValue(line.Key, out rm);
                                if (rm == null)
                                {
                                    double bestDiff = 0.25;
                                    for (int ri = 0; ri < romanLines.Count; ri++)
                                    {
                                        TtmlParsedLine cand = romanLines[ri];
                                        if (cand.StartTime < 0) continue;
                                        double d = Math.Abs(cand.StartTime - line.StartTime);
                                        if (d < bestDiff) { bestDiff = d; rm = cand; }
                                    }
                                }
                                if (rm == null && Math.Abs(romanLines.Count - mainTotal) <= 2 && curMainIdx < romanLines.Count)
                                    rm = romanLines[curMainIdx];
                                if (rm != null)
                                {
                                    line.RomanText = rm.Text ?? "";
                                    line.RomanWords = rm.Words;
                                }
                            }
                        }

                        StringBuilder lineBody = new StringBuilder();
                        if (!string.IsNullOrEmpty(line.Agent))
                            lineBody.Append("{agent:").Append(line.Agent).Append('}');
                        if (line.IsBackground)
                            lineBody.Append("{bg}");
                        lineBody.Append(line.Text);
                        AppendLrcLine(sb, line.StartTime, lineBody.ToString());
                        if (line.Words != null && line.Words.Count > 0)
                        {
                            sb.Append('<');
                            for (int wi = 0; wi < line.Words.Count; wi++)
                            {
                                if (wi > 0) sb.Append('|');
                                TtmlSpanInfo w = line.Words[wi];
                                sb.Append(w.Text.Replace("|", " ").Replace("<", "").Replace(">", ""))
                                  .Append(':')
                                  .Append(w.StartTime.ToString("0.###", CultureInfo.InvariantCulture))
                                  .Append(':')
                                  .Append(w.EndTime.ToString("0.###", CultureInfo.InvariantCulture));
                            }
                            sb.Append(">\n");
                        }
                        string romCheckText = line.RomanText;
                        if (string.IsNullOrEmpty(romCheckText) && line.RomanWords != null && line.RomanWords.Count > 0)
                        {
                            StringBuilder rcb = new StringBuilder();
                            for (int wi = 0; wi < line.RomanWords.Count; wi++)
                            {
                                string rt = (line.RomanWords[wi].Text ?? "").Trim();
                                if (rt.Length == 0) continue;
                                if (rcb.Length > 0) rcb.Append(' ');
                                rcb.Append(rt);
                            }
                            romCheckText = rcb.ToString();
                        }
                        if (!string.IsNullOrEmpty(line.RomanText) && !IsRedundantRom(line.Text, line.RomanText))
                            sb.Append("{rom}").Append(line.RomanText.Replace("\r", " ").Replace("\n", " ").Trim()).Append('\n');
                        if (line.RomanWords != null && line.RomanWords.Count > 0 && !IsRedundantRom(line.Text, romCheckText))
                        {
                            sb.Append("<rom|");
                            for (int wi = 0; wi < line.RomanWords.Count; wi++)
                            {
                                if (wi > 0) sb.Append('|');
                                TtmlSpanInfo rw = line.RomanWords[wi];
                                sb.Append((rw.Text ?? "").Replace("|", " ").Replace("<", "").Replace(">", ""))
                                  .Append(':')
                                  .Append(rw.StartTime.ToString("0.###", CultureInfo.InvariantCulture))
                                  .Append(':')
                                  .Append(rw.EndTime.ToString("0.###", CultureInfo.InvariantCulture));
                            }
                            sb.Append(">\n");
                        }
                        foreach (TtmlParsedLine bg in line.BackgroundLines)
                            AppendLrcLine(sb, bg.StartTime, "{bg}" + bg.Text);
                        if (li + 1 < lines.Count && line.EndTime > line.StartTime + 0.1 && lines[li + 1].StartTime - line.EndTime >= 3.5)
                            AppendLrcLine(sb, line.EndTime, "");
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
        return Synced(t, lrc, null);
    }

    static LyricsResult Synced(Track t, string lrc, string provider)
    {
        LyricsResult r = ParseLrc(lrc);
        if (r == null || !r.Synced || r.Lines.Count < 2 || IsJunkAutoCaption(r)) return null;
        if (!string.IsNullOrEmpty(provider)) r.Provider = provider;
        try
        {
            string stored = (lrc ?? "").IndexOf("[x-ml-v:4]", StringComparison.Ordinal) >= 0
                ? lrc : ("[x-ml-v:4]\n" + (lrc ?? ""));
            File.WriteAllText(CacheFile(t), stored, Encoding.UTF8);
        }
        catch { }
        return r;
    }

}
