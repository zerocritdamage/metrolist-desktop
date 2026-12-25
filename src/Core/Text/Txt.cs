using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Text;
using System.Windows.Forms;

struct ArtistHit
{
    public string Name;
    public string BrowseId;
    public RectangleF Rect;
    public bool Ellipsized;
}

static class Txt
{
    static StringFormat Make(StringAlignment a)
    {
        StringFormat f = new StringFormat(StringFormatFlags.NoWrap);
        f.Alignment = a;
        f.LineAlignment = StringAlignment.Center;
        f.Trimming = StringTrimming.EllipsisCharacter;
        return f;
    }
    static StringFormat MakeTypo()
    {
        StringFormat f = new StringFormat(StringFormat.GenericTypographic);
        f.FormatFlags = (f.FormatFlags | StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces) & ~StringFormatFlags.LineLimit;
        f.LineAlignment = StringAlignment.Center;
        f.Trimming = StringTrimming.None;
        return f;
    }
    static StringFormat MakeTypoEllipsis()
    {
        StringFormat f = new StringFormat(StringFormat.GenericTypographic);
        f.FormatFlags = (f.FormatFlags | StringFormatFlags.NoWrap) & ~StringFormatFlags.LineLimit;
        f.LineAlignment = StringAlignment.Center;
        f.Trimming = StringTrimming.EllipsisCharacter;
        return f;
    }
    static StringFormat MakeTypoAlign(StringAlignment a)
    {
        StringFormat f = new StringFormat(StringFormat.GenericTypographic);
        f.Alignment = a;
        f.LineAlignment = StringAlignment.Center;
        f.Trimming = StringTrimming.EllipsisCharacter;
        f.FormatFlags = (f.FormatFlags | StringFormatFlags.NoWrap) & ~StringFormatFlags.LineLimit;
        return f;
    }
    static readonly StringFormat L = Make(StringAlignment.Near);
    static readonly StringFormat Typo = MakeTypo();
    static readonly StringFormat TypoEllipsis = MakeTypoEllipsis();
    static readonly StringFormat TypoL = MakeTypoAlign(StringAlignment.Near);
    static readonly StringFormat TypoC = MakeTypoAlign(StringAlignment.Center);
    static readonly StringFormat TypoR = MakeTypoAlign(StringAlignment.Far);
    static readonly Bitmap mbmp = new Bitmap(1, 1);
    static readonly Graphics mg = Graphics.FromImage(mbmp);
    static readonly Dictionary<string, float> measureCache = new Dictionary<string, float>(256);
    static readonly Dictionary<string, float> measureExactCache = new Dictionary<string, float>(256);
    static readonly Dictionary<string, Font> symbolFontCache = new Dictionary<string, Font>(16);
    static readonly List<Font> retiredSymbolFonts = new List<Font>(16);

    struct TextRun
    {
        public string Text;
        public Font Font;
    }

    static Font GetSymbolFont(Font baseFont)
    {
        string key = baseFont.Size.ToString("0.##") + "|" + ((int)baseFont.Unit).ToString();
        lock (mg)
        {
            Font sf;
            if (!symbolFontCache.TryGetValue(key, out sf))
            {
                sf = new Font("Segoe UI Symbol", baseFont.Size, FontStyle.Regular, baseFont.Unit);
                symbolFontCache[key] = sf;
            }
            return sf;
        }
    }

    public static void ClearCaches()
    {
        lock (mg)
        {
            measureCache.Clear();
            measureExactCache.Clear();
            if (symbolFontCache.Count > 0)
            {
                foreach (Font sf in symbolFontCache.Values)
                    if (sf != null) retiredSymbolFonts.Add(sf);
                symbolFontCache.Clear();
            }
        }
    }

    public static void FlushRetiredFonts()
    {
        List<Font> toDispose = null;
        lock (mg)
        {
            if (retiredSymbolFonts.Count == 0) return;
            toDispose = new List<Font>(retiredSymbolFonts);
            retiredSymbolFonts.Clear();
        }
        for (int i = 0; i < toDispose.Count; i++)
        {
            try { toDispose[i].Dispose(); } catch { }
        }
    }

    public static bool NeedsFallback(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (char.IsHighSurrogate(c) || c == '\uFE0E' || c == '\uFE0F') return true;
        }
        return false;
    }

    static List<TextRun> BuildRuns(string s, Font baseFont)
    {
        List<TextRun> runs = new List<TextRun>();
        if (string.IsNullOrEmpty(s)) return runs;
        StringBuilder cur = new StringBuilder();
        Font curFont = null;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\uFE0E' || c == '\uFE0F') continue;
            int advance = 1;
            Font want = baseFont;
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
            {
                int cp = char.ConvertToUtf32(c, s[i + 1]);
                advance = 2;
                if (cp >= 0x10000 && cp < 0x20000) want = GetSymbolFont(baseFont);
            }
            if (curFont != null && !ReferenceEquals(curFont, want) && cur.Length > 0)
            {
                runs.Add(new TextRun { Text = cur.ToString(), Font = curFont });
                cur.Length = 0;
            }
            curFont = want;
            cur.Append(s, i, advance);
            if (advance == 2) i++;
        }
        if (cur.Length > 0 && curFont != null)
            runs.Add(new TextRun { Text = cur.ToString(), Font = curFont });
        return runs;
    }

    static float MeasureRunsWidthLocked(List<TextRun> runs)
    {
        float w = 0f;
        for (int i = 0; i < runs.Count; i++)
            w += mg.MeasureString(runs[i].Text, runs[i].Font, 100000, Typo).Width;
        return w;
    }

    static string CacheKey(string s, Font f)
    {
        return f.GetHashCode().ToString() + ":" + s;
    }

    public static float Measure(string s, Font f)
    {
        if (string.IsNullOrEmpty(s)) return 0f;
        string key = CacheKey(s, f);
        lock (mg)
        {
            float cached;
            if (measureCache.TryGetValue(key, out cached)) return cached;
            float w = NeedsFallback(s) ? MeasureRunsWidthLocked(BuildRuns(s, f)) : mg.MeasureString(s, f, 100000, L).Width;
            if (measureCache.Count > 2048) measureCache.Clear();
            measureCache[key] = w;
            return w;
        }
    }

    public static float MeasureExact(string s, Font f)
    {
        if (string.IsNullOrEmpty(s)) return 0f;
        string key = CacheKey(s, f);
        lock (mg)
        {
            float cached;
            if (measureExactCache.TryGetValue(key, out cached)) return cached;
            float w = NeedsFallback(s) ? MeasureRunsWidthLocked(BuildRuns(s, f)) : mg.MeasureString(s, f, 100000, Typo).Width;
            if (measureExactCache.Count > 2048) measureExactCache.Clear();
            measureExactCache[key] = w;
            return w;
        }
    }

    static void DrawRuns(Graphics g, string s, Font f, Color c, RectangleF r, int align, bool ellipsis)
    {
        List<TextRun> runs = BuildRuns(s, f);
        if (runs.Count == 0) return;

        float[] runWidths = new float[runs.Count];
        float totalW = 0f;
        for (int i = 0; i < runs.Count; i++)
        {
            runWidths[i] = g.MeasureString(runs[i].Text, runs[i].Font, 100000, Typo).Width;
            totalW += runWidths[i];
        }

        GraphicsState gs = g.Save();
        g.SetClip(r, CombineMode.Intersect);
        try
        {
            using (SolidBrush b = new SolidBrush(c))
            {
                if (!ellipsis || totalW <= r.Width + 0.5f)
                {
                    float x = align == 1 ? (r.X + (r.Width - totalW) * 0.5f) : (align == 2 ? (r.Right - totalW) : r.X);
                    for (int i = 0; i < runs.Count; i++)
                    {
                        g.DrawString(runs[i].Text, runs[i].Font, b, new RectangleF(x, r.Y, 10000f, r.Height), Typo);
                        x += runWidths[i];
                    }
                }
                else
                {
                    float ellW = g.MeasureString("...", f, 100000, Typo).Width;
                    float limit = Math.Max(0f, r.Width - ellW);
                    float x = r.X;
                    for (int i = 0; i < runs.Count; i++)
                    {
                        float rw = runWidths[i];
                        if ((x - r.X) + rw <= limit)
                        {
                            g.DrawString(runs[i].Text, runs[i].Font, b, new RectangleF(x, r.Y, 10000f, r.Height), Typo);
                            x += rw;
                        }
                        else
                        {
                            string rt = runs[i].Text;
                            float remW = Math.Max(0f, limit - (x - r.X));
                            int fitLen = 0;
                            for (int len = 1; len <= rt.Length; len++)
                            {
                                if (char.IsHighSurrogate(rt[len - 1]) && len < rt.Length && char.IsLowSurrogate(rt[len]))
                                    len++;
                                string sub = rt.Substring(0, len);
                                if (g.MeasureString(sub, runs[i].Font, 100000, Typo).Width <= remW)
                                    fitLen = len;
                                else
                                    break;
                            }
                            if (fitLen > 0)
                            {
                                string prefix = rt.Substring(0, fitLen);
                                float pw = g.MeasureString(prefix, runs[i].Font, 100000, Typo).Width;
                                g.DrawString(prefix, runs[i].Font, b, new RectangleF(x, r.Y, 10000f, r.Height), Typo);
                                x += pw;
                            }
                            g.DrawString("...", f, b, new RectangleF(x, r.Y, 10000f, r.Height), Typo);
                            break;
                        }
                    }
                }
            }
        }
        finally
        {
            g.Restore(gs);
        }
    }

    // align: 0 left, 1 center, 2 right
    public static void Draw(Graphics g, string s, Font f, Color c, RectangleF r, int align)
    {
        DrawExact(g, s, f, c, r, align);
    }

    public static void DrawExact(Graphics g, string s, Font f, Color c, RectangleF r, int align)
    {
        if (string.IsNullOrEmpty(s)) return;
        if (NeedsFallback(s))
        {
            DrawRuns(g, s, f, c, r, align, true);
            return;
        }
        using (SolidBrush b = new SolidBrush(c))
            g.DrawString(s, f, b, r, align == 0 ? TypoL : (align == 1 ? TypoC : TypoR));
    }

    public static void DrawTopBarTitle(Graphics g, string text, Font font, Color col, float x, float barTopY, float maxW, float barH)
    {
        if (g == null || string.IsNullOrEmpty(text) || font == null || maxW <= 2f || barH <= 2f) return;
        float dy = 0f;
        try
        {
            FontFamily ff = font.FontFamily;
            FontStyle fs = font.Style;
            float em = ff.GetEmHeight(fs);
            float asc = ff.GetCellAscent(fs);
            float desc = ff.GetCellDescent(fs);
            float ls = asc + desc;
            if (em > 0f && ls > 0f)
            {
                float cellH = font.GetHeight(g);
                // Align optical mixed-case center (between cap midpoint and x-height midpoint) to bar center.
                dy = -((asc - 0.31f * em) - ls * 0.5f) / ls * cellH;
            }
        }
        catch { dy = -Dimensions.DpF(2f); }
        DrawExact(g, text, font, col, new RectangleF(x, barTopY + dy, maxW, barH), 0);
    }

    public static List<ArtistHit> LayoutArtists(List<KeyValuePair<string, string>> artists, Font f, float x, float y, float maxW, float lineH, bool centered, out float endX)
    {
        List<ArtistHit> res = new List<ArtistHit>();
        endX = x;
        if (artists == null || artists.Count == 0 || maxW <= 8f) return res;

        float commaW = MeasureExact(", ", f);
        float[] widths = new float[artists.Count];
        float totalW = 0f;
        for (int i = 0; i < artists.Count; i++)
        {
            if (i > 0) totalW += commaW;
            widths[i] = MeasureExact(artists[i].Key, f);
            totalW += widths[i];
        }

        float curX = centered ? x + Math.Max(0f, (maxW - Math.Min(totalW, maxW)) / 2f) : x;
        float rightLim = x + maxW;
        for (int i = 0; i < artists.Count; i++)
        {
            if (i > 0)
            {
                if (curX + commaW >= rightLim - 10f) break;
                curX += commaW;
            }
            float avail = rightLim - curX;
            if (avail < 14f) break;
            bool ell = widths[i] > avail;
            float drawW = Math.Min(widths[i], avail);
            res.Add(new ArtistHit
            {
                Name = artists[i].Key,
                BrowseId = artists[i].Value ?? "",
                Rect = new RectangleF(curX, y, Math.Max(1f, drawW), lineH),
                Ellipsized = ell
            });
            curX += drawW;
            if (ell) break;
        }
        endX = curX;
        return res;
    }

    public static float DrawArtists(Graphics g, List<ArtistHit> hits, Font f, Color normalCol, Color hoverCol, int hoverIdx, bool underlineHover)
    {
        if (hits == null || hits.Count == 0) return 0f;
        float endX = hits[0].Rect.X;
        float commaW = MeasureExact(", ", f);
        using (SolidBrush nb = new SolidBrush(normalCol))
        using (SolidBrush hb = new SolidBrush(hoverCol))
        {
            for (int i = 0; i < hits.Count; i++)
            {
                ArtistHit h = hits[i];
                if (i > 0)
                {
                    RectangleF cr = new RectangleF(h.Rect.X - commaW, h.Rect.Y, commaW + 2f, h.Rect.Height);
                    g.DrawString(", ", f, nb, cr, Typo);
                }
                bool hot = (i == hoverIdx);
                RectangleF drawR = new RectangleF(h.Rect.X, h.Rect.Y, h.Rect.Width + 2f, h.Rect.Height);
                if (NeedsFallback(h.Name))
                {
                    DrawRuns(g, h.Name, f, hot ? hoverCol : normalCol, h.Ellipsized ? h.Rect : drawR, 0, h.Ellipsized);
                }
                else if (h.Ellipsized)
                {
                    g.DrawString(h.Name, f, hot ? hb : nb, h.Rect, TypoEllipsis);
                }
                else
                {
                    g.DrawString(h.Name, f, hot ? hb : nb, drawR, Typo);
                }
                if (hot && underlineHover)
                {
                    using (Pen p = new Pen(hoverCol, 1.1f))
                    {
                        float uy = h.Rect.Bottom - 2f;
                        g.DrawLine(p, h.Rect.X, uy, h.Rect.Right, uy);
                    }
                }
                endX = h.Rect.Right;
            }
        }
        return endX;
    }

    public static int MeasureWrappedHeight(string text, Font font, int maxW, int fallback)
    {
        if (string.IsNullOrEmpty(text) || font == null) return fallback;
        try
        {
            lock (mg)
            {
                using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                {
                    sf.FormatFlags = StringFormatFlags.LineLimit;
                    sf.Trimming = StringTrimming.Word;
                    SizeF sz = mg.MeasureString(text, font, new SizeF(Math.Max(40, maxW), 4000f), sf);
                    return Math.Max(16, (int)Math.Ceiling(sz.Height) + 2);
                }
            }
        }
        catch { return fallback; }
    }

    public static void DrawWrapped(Graphics g, string text, Font font, Color col, RectangleF rf)
    {
        DrawWrapped(g, text, font, col, rf, StringTrimming.Word);
    }

    public static void DrawWrapped(Graphics g, string text, Font font, Color col, RectangleF rf, StringTrimming trimming)
    {
        if (g == null || string.IsNullOrEmpty(text) || rf.Width <= 2f || rf.Height <= 2f) return;
        using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
        using (SolidBrush sb = new SolidBrush(col))
        {
            sf.FormatFlags = StringFormatFlags.LineLimit;
            sf.Trimming = trimming;
            g.DrawString(text, font, sb, rf, sf);
        }
    }
}
