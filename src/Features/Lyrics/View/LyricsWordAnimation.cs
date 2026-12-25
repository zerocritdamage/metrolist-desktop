using System;
using System.Collections.Generic;
using System.Drawing;

// Lyrics animation styles: 0=Simple, 1=None
partial class PlayerView
{
    static bool EndsSpanAfter(string tok)
    {
        if (string.IsNullOrEmpty(tok)) return true;
        char c = tok[tok.Length - 1];
        return char.IsWhiteSpace(c) || c == '\u3000' || c == '、' || c == '。' || c == ',' || c == '.' ||
               c == '!' || c == '?' || c == '！' || c == '？' || c == ')' || c == '）' || c == '」' ||
               c == '』' || c == '/' || c == ';' || c == ':';
    }

    static bool StartsNewSpanBefore(string tok)
    {
        if (string.IsNullOrEmpty(tok)) return true;
        char c = tok[0];
        return char.IsWhiteSpace(c) || c == '\u3000' || c == '(' || c == '（' || c == '「' || c == '『';
    }

    static string JoinSpanRom(List<LyricWord> words, int startIdx, int endIdx, string lineRom)
    {
        List<string> pieces = new List<string>();
        for (int w = startIdx; w <= endIdx && w < words.Count; w++)
        {
            string rt = words[w] != null && words[w].Rom != null ? words[w].Rom.Trim() : "";
            if (rt.Length > 0) pieces.Add(rt);
        }
        if (pieces.Count == 0) return "";
        if (pieces.Count == 1) return pieces[0];
        System.Text.StringBuilder sb = new System.Text.StringBuilder(pieces[0]);
        for (int i = 1; i < pieces.Count; i++)
        {
            string np = pieces[i];
            char c0 = np[0];
            bool startsPunct = c0 == ',' || c0 == '.' || c0 == '!' || c0 == '?' || c0 == '\'' || c0 == ')';
            if (startsPunct)
            {
                sb.Append(np);
                continue;
            }
            string glued = sb.ToString() + np;
            bool inLine = !string.IsNullOrEmpty(lineRom) &&
                          lineRom.IndexOf(glued, StringComparison.OrdinalIgnoreCase) >= 0;
            if (!inLine) sb.Append(' ');
            sb.Append(np);
        }
        return sb.ToString();
    }

    internal static float MeasureFontLineHeight(Graphics g, Font fnt, bool useDirectWrite)
    {
        if (useDirectWrite)
        {
            float dw, dh;
            if (Direct2DTextRenderer.Measure("Hg", fnt, 2000f, true, out dw, out dh) && dh > 0.5f)
                return dh;
        }
        return g != null ? fnt.GetHeight(g) : Math.Max(12f, fnt.Size * 1.25f);
    }

    internal static float MeasureWordSpanWidth(Graphics g, string text, Font fnt, StringFormat mSf, bool useDirectWrite)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        if (useDirectWrite)
        {
            float dw, dh;
            if (Direct2DTextRenderer.Measure(text, fnt, 2000f, true, out dw, out dh))
                return dw;
        }
        return g != null ? g.MeasureString(text, fnt, 2000, mSf).Width : 0f;
    }

    internal static float MeasureWrappedBlockHeight(Graphics g, string text, Font fnt, int maxWidth, bool useDirectWrite)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        if (useDirectWrite)
        {
            float dw, dh;
            if (Direct2DTextRenderer.Measure(text, fnt, Math.Max(50, maxWidth), false, out dw, out dh) && dh > 0.5f)
                return dh;
        }
        return g != null ? g.MeasureString(text, fnt, Math.Max(50, maxWidth)).Height : MeasureFontLineHeight(null, fnt, useDirectWrite);
    }

    WordLineLayoutCache EnsureWordLayoutCache(Graphics g, LyricLine line, Font fnt, Font romFnt, float boxWidth, bool showRuby)
    {
        return EnsureWordLayoutCache(g, line, fnt, romFnt, boxWidth, showRuby, false);
    }

    WordLineLayoutCache EnsureWordLayoutCache(Graphics g, LyricLine line, Font fnt, Font romFnt, float boxWidth, bool showRuby, bool useDirectWrite)
    {
        List<LyricWord> words = line.Words;
        if (words == null || words.Count == 0) return null;

        bool wantRuby = showRuby && line.HasWordRom();
        WordLineLayoutCache wc;
        if (wordLayoutCache.TryGetValue(line, out wc) &&
            ReferenceEquals(wc.FontRef, fnt) &&
            ReferenceEquals(wc.RomFontRef, romFnt) &&
            string.Equals(wc.LineRomRef, line.Rom, StringComparison.Ordinal) &&
            wc.ShowRuby == wantRuby &&
            wc.MeasuredWithDirectWrite == useDirectWrite &&
            Math.Abs(wc.BoxWidth - boxWidth) <= 0.5f &&
            wc.WordRow != null && wc.WordRow.Length == words.Count)
        {
            return wc;
        }

        using (StringFormat mSf = new StringFormat(StringFormat.GenericTypographic))
        {
            mSf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            if (wordLayoutCache.Count > 512) wordLayoutCache.Clear();
            wc = new WordLineLayoutCache();
            wc.FontRef = fnt;
            wc.RomFontRef = romFnt;
            wc.LineRomRef = line.Rom;
            wc.ShowRuby = wantRuby;
            wc.HasRubyRom = wantRuby;
            wc.MeasuredWithDirectWrite = useDirectWrite;
            wc.BoxWidth = boxWidth;
            wc.MainRowH = MeasureFontLineHeight(g, fnt, useDirectWrite) + 2f;
            wc.RomRowH = wantRuby ? (MeasureFontLineHeight(g, romFnt, useDirectWrite) + 1f) : 0f;
            wc.LineH = wantRuby ? (wc.MainRowH + wc.RomRowH + Dimensions.DpF(4f)) : wc.MainRowH;
            wc.RowTexts = new List<string>();
            wc.RowWidths = new List<float>();
            wc.RowWordIndices = new List<List<int>>();
            wc.RowRubySpans = new List<List<RubySpan>>();
            wc.WordRow = new int[words.Count];
            wc.WordStartX = new float[words.Count];
            wc.WordEndX = new float[words.Count];
            wc.WordMainLocStart = new float[words.Count];
            wc.WordMainLocEnd = new float[words.Count];
            wc.WordRomLocStart = new float[words.Count];
            wc.WordRomLocEnd = new float[words.Count];
            wc.WordTextWidth = new float[words.Count];
            wc.WordRomWidth = new float[words.Count];
            wc.WordIsLastOnRow = new bool[words.Count];

            float safeBoxW = Math.Max(40f, boxWidth - Dimensions.DpF(18f));
            float romGap = Dimensions.DpF(2f);
            for (int w = 0; w < words.Count; w++)
            {
                string wt = words[w].Text ?? "";
                wc.WordTextWidth[w] = MeasureWordSpanWidth(g, wt, fnt, mSf, useDirectWrite);
                if (wantRuby)
                {
                    string rt = (words[w].Rom ?? "").Trim();
                    wc.WordRomWidth[w] = rt.Length > 0 ? (MeasureWordSpanWidth(g, rt, romFnt, mSf, useDirectWrite) + romGap) : 0f;
                }
                else
                {
                    wc.WordRomWidth[w] = 0f;
                }
            }

            // Group contiguous non-whitespace word tokens when wrapping so compounds aren't split mid-word
            List<int> curRow = new List<int>();
            float curW = 0f;
            int idx = 0;
            while (idx < words.Count)
            {
                int grpEnd = idx;
                while (grpEnd + 1 < words.Count)
                {
                    string curTok = words[grpEnd].Text ?? "";
                    string nextTok = words[grpEnd + 1].Text ?? "";
                    if (EndsSpanAfter(curTok) || StartsNewSpanBefore(nextTok)) break;
                    grpEnd++;
                }

                System.Text.StringBuilder gSb = new System.Text.StringBuilder();
                for (int w = idx; w <= grpEnd; w++) gSb.Append(words[w].Text ?? "");
                string gMain = gSb.ToString();
                float grpMainW = MeasureWordSpanWidth(g, gMain, fnt, mSf, useDirectWrite);
                string gRom = wantRuby ? JoinSpanRom(words, idx, grpEnd, line.Rom) : "";
                float grpRomW = gRom.Length > 0 ? (MeasureWordSpanWidth(g, gRom, romFnt, mSf, useDirectWrite) + romGap) : 0f;
                float grpW = Math.Max(grpMainW, grpRomW);

                if (curRow.Count > 0 && curW + grpW > safeBoxW && grpW <= safeBoxW)
                {
                    wc.RowWordIndices.Add(curRow);
                    curRow = new List<int>();
                    curW = 0f;
                }
                if (curRow.Count == 0 && grpW <= safeBoxW)
                {
                    for (int w = idx; w <= grpEnd; w++) curRow.Add(w);
                    curW = grpW;
                }
                else
                {
                    for (int w = idx; w <= grpEnd; w++)
                    {
                        float slotW = Math.Max(wc.WordTextWidth[w], wc.WordRomWidth[w]);
                        if (curRow.Count > 0 && curW + slotW > safeBoxW)
                        {
                            wc.RowWordIndices.Add(curRow);
                            curRow = new List<int>();
                            curW = 0f;
                        }
                        curRow.Add(w);
                        curW += slotW;
                    }
                }
                idx = grpEnd + 1;
            }
            if (curRow.Count > 0) wc.RowWordIndices.Add(curRow);

            for (int r = 0; r < wc.RowWordIndices.Count; r++)
            {
                List<int> rIdxs = wc.RowWordIndices[r];
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                int[] cStart = new int[rIdxs.Count];
                int[] cEnd = new int[rIdxs.Count];
                for (int k = 0; k < rIdxs.Count; k++)
                {
                    int wi = rIdxs[k];
                    string wt = words[wi].Text ?? "";
                    cStart[k] = sb.Length;
                    sb.Append(wt);
                    cEnd[k] = sb.Length;
                }
                string rowStr = sb.ToString().TrimEnd();
                wc.RowTexts.Add(rowStr);

                if (wantRuby)
                {
                    List<RubySpan> rowSpans = new List<RubySpan>();
                    float rx = 0f;
                    float cumMain = 0f;
                    float cumRom = 0f;
                    int sStart = 0;
                    while (sStart < rIdxs.Count)
                    {
                        int sEnd = sStart;
                        while (sEnd + 1 < rIdxs.Count)
                        {
                            string curTok = words[rIdxs[sEnd]].Text ?? "";
                            string nextTok = words[rIdxs[sEnd + 1]].Text ?? "";
                            if (EndsSpanAfter(curTok) || StartsNewSpanBefore(nextTok)) break;
                            sEnd++;
                        }

                        System.Text.StringBuilder spSb = new System.Text.StringBuilder();
                        int[] spTokStart = new int[sEnd - sStart + 1];
                        int[] spTokEnd = new int[sEnd - sStart + 1];
                        for (int k = sStart; k <= sEnd; k++)
                        {
                            int wi = rIdxs[k];
                            spTokStart[k - sStart] = spSb.Length;
                            spSb.Append(words[wi].Text ?? "");
                            spTokEnd[k - sStart] = spSb.Length;
                        }
                        string rawMain = spSb.ToString();
                        string drawMain = rawMain.TrimEnd();
                        float rawMainW = MeasureWordSpanWidth(g, rawMain, fnt, mSf, useDirectWrite);
                        float drawMainW = MeasureWordSpanWidth(g, drawMain, fnt, mSf, useDirectWrite);
                        string romStr = JoinSpanRom(words, rIdxs[sStart], rIdxs[sEnd], line.Rom);
                        float romExactW = MeasureWordSpanWidth(g, romStr, romFnt, mSf, useDirectWrite);
                        float romSlotW = romExactW > 0f ? (romExactW + romGap) : 0f;
                        float spanW = Math.Max(rawMainW, romSlotW);

                        float mainX = romSlotW > rawMainW ? (rx + (spanW - drawMainW) * 0.5f) : rx;
                        float romX = rx + Math.Max(0f, (spanW - romExactW) * 0.5f);

                        RubySpan sp = new RubySpan();
                        sp.FirstWordIdx = rIdxs[sStart];
                        sp.LastWordIdx = rIdxs[sEnd];
                        sp.MainText = drawMain;
                        sp.RomText = romStr;
                        sp.SpanX = rx;
                        sp.SpanW = spanW;
                        sp.MainX = mainX;
                        sp.MainW = drawMainW;
                        sp.RomX = romX;
                        sp.RomW = romExactW;
                        rowSpans.Add(sp);

                        bool allHaveRom = romExactW > 0f;
                        float[] tokRomWs = new float[sEnd - sStart + 1];
                        float tokRomSum = 0f;
                        for (int k = sStart; k <= sEnd; k++)
                        {
                            int wi = rIdxs[k];
                            string wrt = (words[wi].Rom ?? "").Trim();
                            if (wrt.Length == 0) allHaveRom = false;
                            else
                            {
                                float trw = MeasureWordSpanWidth(g, wrt, romFnt, mSf, useDirectWrite);
                                tokRomWs[k - sStart] = trw;
                                tokRomSum += trw;
                            }
                        }

                        float romCursor = cumRom;
                        for (int k = sStart; k <= sEnd; k++)
                        {
                            int wi = rIdxs[k];
                            int rel = k - sStart;
                            int cs = Math.Max(0, Math.Min(drawMain.Length, spTokStart[rel]));
                            int ce = Math.Max(cs, Math.Min(drawMain.Length, spTokEnd[rel]));
                            float subS = cs > 0 ? MeasureWordSpanWidth(g, drawMain.Substring(0, cs), fnt, mSf, useDirectWrite) : 0f;
                            float subE = ce > 0 ? MeasureWordSpanWidth(g, drawMain.Substring(0, ce), fnt, mSf, useDirectWrite) : subS;
                            wc.WordRow[wi] = r;
                            if (drawMain.Length == 0 && rawMainW > 0f)
                            {
                                wc.WordStartX[wi] = mainX;
                                wc.WordEndX[wi] = mainX + rawMainW;
                            }
                            else
                            {
                                wc.WordStartX[wi] = mainX + subS;
                                wc.WordEndX[wi] = mainX + subE;
                            }
                            wc.WordMainLocStart[wi] = cumMain + subS;
                            wc.WordMainLocEnd[wi] = cumMain + subE;
                            wc.WordIsLastOnRow[wi] = (k == rIdxs.Count - 1);

                            float sliceRomW = 0f;
                            if (romExactW > 0f)
                            {
                                if (k == sEnd)
                                    sliceRomW = Math.Max(0f, (cumRom + romExactW) - romCursor);
                                else if (allHaveRom && tokRomSum > 0.1f)
                                    sliceRomW = romExactW * (tokRomWs[rel] / tokRomSum);
                                else if (drawMainW > 0.1f)
                                    sliceRomW = romExactW * Math.Max(0f, (subE - subS) / drawMainW);
                                else
                                    sliceRomW = romExactW / Math.Max(1, sEnd - sStart + 1);
                            }
                            wc.WordRomLocStart[wi] = romCursor;
                            wc.WordRomLocEnd[wi] = romCursor + sliceRomW;
                            romCursor += sliceRomW;
                        }

                        rx += spanW;
                        cumMain += drawMainW;
                        cumRom += romExactW;
                        sStart = sEnd + 1;
                    }
                    wc.RowRubySpans.Add(rowSpans);
                    wc.RowWidths.Add(rx);
                }
                else
                {
                    wc.RowRubySpans.Add(null);
                    float rowW = MeasureWordSpanWidth(g, rowStr, fnt, mSf, useDirectWrite);
                    wc.RowWidths.Add(rowW);
                    for (int k = 0; k < rIdxs.Count; k++)
                    {
                        int wi = rIdxs[k];
                        int sIdx = Math.Max(0, Math.Min(rowStr.Length, cStart[k]));
                        int eIdx = Math.Max(sIdx, Math.Min(rowStr.Length, cEnd[k]));
                        wc.WordRow[wi] = r;
                        wc.WordStartX[wi] = sIdx > 0 ? MeasureWordSpanWidth(g, rowStr.Substring(0, sIdx), fnt, mSf, useDirectWrite) : 0f;
                        wc.WordEndX[wi] = eIdx > 0 ? MeasureWordSpanWidth(g, rowStr.Substring(0, eIdx), fnt, mSf, useDirectWrite) : 0f;
                        wc.WordIsLastOnRow[wi] = (k == rIdxs.Count - 1);
                    }
                }
            }
            wordLayoutCache[line] = wc;
            return wc;
        }
    }

    static void ComputeWordTimingState(
        WordLineLayoutCache wc, List<LyricWord> words, float fontH, int style, double nowAdj,
        out int activeRow, out int activeWordIdx, out float localWiperX, out bool isLastOnRow,
        out float activeWordProg, out float rowLiftOffset)
    {
        int rowCount = wc.RowTexts.Count;
        activeRow = -1;
        activeWordIdx = -1;
        localWiperX = 0f;
        isLastOnRow = false;
        activeWordProg = 0f;

        if (nowAdj < words[0].StartT)
        {
            activeRow = -1;
        }
        else if (nowAdj >= words[words.Count - 1].EndT)
        {
            activeRow = rowCount;
        }
        else
        {
            for (int w = 0; w < words.Count; w++)
            {
                LyricWord lw = words[w];
                if (nowAdj < lw.StartT)
                {
                    if (w > 0)
                    {
                        int pw = w - 1;
                        activeRow = wc.WordRow[pw];
                        activeWordIdx = pw;
                        double gap = lw.StartT - words[pw].EndT;
                        if (wc.WordRow[pw] == wc.WordRow[w] && gap > 0.001 && gap <= 0.45)
                        {
                            float gp = (float)Math.Max(0.0, Math.Min(1.0, (nowAdj - words[pw].EndT) / gap));
                            localWiperX = wc.WordEndX[pw] + (wc.WordStartX[w] - wc.WordEndX[pw]) * gp;
                            isLastOnRow = false;
                            activeWordProg = 1f;
                        }
                        else
                        {
                            localWiperX = wc.WordEndX[pw];
                            isLastOnRow = wc.WordIsLastOnRow[pw];
                            activeWordProg = 1f;
                        }
                    }
                    break;
                }
                if (nowAdj <= lw.EndT || w == words.Count - 1)
                {
                    double dur = Math.Max(0.001, lw.EndT - lw.StartT);
                    float wp = (float)Math.Max(0.0, Math.Min(1.0, (nowAdj - lw.StartT) / dur));
                    activeRow = wc.WordRow[w];
                    activeWordIdx = w;
                    localWiperX = wc.WordStartX[w] + (wc.WordEndX[w] - wc.WordStartX[w]) * wp;
                    isLastOnRow = wc.WordIsLastOnRow[w];
                    activeWordProg = wp;
                    break;
                }
            }
        }

        rowLiftOffset = 0f;
    }

    static void ComputeRubyRowWipeBands(
        WordLineLayoutCache wc, int r, int activeRow, int activeWordIdx, float activeWordProg,
        float cumMain, float cumRom, float gradientWidth, float halfGrad, float romGradW, float romHalfGrad,
        out float mBandStart, out float mBandEnd, out float rBandStart, out float rBandEnd)
    {
        if (r < activeRow)
        {
            mBandStart = cumMain + 2f;
            mBandEnd = cumMain + gradientWidth + 2f;
            rBandStart = cumRom + 2f;
            rBandEnd = cumRom + romGradW + 2f;
        }
        else if (r > activeRow || activeWordIdx < 0 || activeWordIdx >= wc.WordMainLocStart.Length)
        {
            mBandStart = -gradientWidth - 2f;
            mBandEnd = -2f;
            rBandStart = -romGradW - 2f;
            rBandEnd = -2f;
        }
        else
        {
            float p = Math.Max(0f, Math.Min(1f, activeWordProg));
            float mS = wc.WordMainLocStart[activeWordIdx];
            float mE = wc.WordMainLocEnd[activeWordIdx];
            float rawMainX = mS + (mE - mS) * p;
            float uMain = cumMain > 1f ? Math.Max(0f, Math.Min(1f, rawMainX / cumMain)) : p;
            float mainCenter = rawMainX + halfGrad * (2f * uMain - 1f);
            mBandStart = mainCenter - halfGrad;
            mBandEnd = mainCenter + halfGrad;

            float rS = wc.WordRomLocStart[activeWordIdx];
            float rE = wc.WordRomLocEnd[activeWordIdx];
            float rawRomX = rS + (rE - rS) * p;
            float uRom = cumRom > 1f ? Math.Max(0f, Math.Min(1f, rawRomX / cumRom)) : uMain;
            float romCenter = rawRomX + romHalfGrad * (2f * uRom - 1f);
            rBandStart = romCenter - romHalfGrad;
            rBandEnd = romCenter + romHalfGrad;
        }
    }

    void DrawWordSyncedLine(Graphics g, LyricLine line, Font fnt, RectangleF box, int alignMode, double nowAdj, Color txtCol, Color accCol, bool isActiveLine, int lineAlphaByte)
    {
        List<LyricWord> words = line.Words;
        if (words == null || words.Count == 0) return;

        Font romFnt = GetLyricRomFont();
        WordLineLayoutCache wc = EnsureWordLayoutCache(g, line, fnt, romFnt, box.Width, ShowRomanization);
        if (wc == null) return;

        using (StringFormat mSf = new StringFormat(StringFormat.GenericTypographic))
        {
            mSf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

            int style = Theme.LyricsAnimationStyle; // 0=Simple, 1=None
            int litAlpha = Math.Max(35, Math.Min(255, lineAlphaByte));
            int dimAlpha = Math.Min(105, litAlpha);
            int romLitAlpha = Math.Max(40, (int)Math.Round(litAlpha * 0.90f));
            Color dimWordCol = Color.FromArgb(dimAlpha, txtCol.R, txtCol.G, txtCol.B);
            Color baseLitRgb = txtCol;
            Color fullWordCol = Color.FromArgb(litAlpha, txtCol.R, txtCol.G, txtCol.B);

            int rowCount = wc.RowTexts.Count;

            if (!isActiveLine || style == 1)
            {
                Color flatMainCol = isActiveLine ? fullWordCol : Color.FromArgb(litAlpha, baseLitRgb.R, baseLitRgb.G, baseLitRgb.B);
                Color flatRomCol = Color.FromArgb(romLitAlpha, flatMainCol);
                for (int r = 0; r < rowCount; r++)
                {
                    float rowW = wc.RowWidths[r];
                    float rowX = alignMode == 1 ? (box.X + (box.Width - rowW) * 0.5f)
                               : (alignMode == 2 ? (box.Right - rowW) : box.X);
                    if (rowX < box.X) rowX = box.X;
                    float ry = box.Y + r * wc.LineH;
                    if (wc.ShowRuby && wc.RowRubySpans != null && r < wc.RowRubySpans.Count && wc.RowRubySpans[r] != null)
                    {
                        List<RubySpan> spans = wc.RowRubySpans[r];
                        using (SolidBrush fb = new SolidBrush(flatMainCol))
                        using (SolidBrush rb = new SolidBrush(flatRomCol))
                        {
                            for (int s = 0; s < spans.Count; s++)
                            {
                                RubySpan sp = spans[s];
                                if (!string.IsNullOrEmpty(sp.MainText))
                                    g.DrawString(sp.MainText, fnt, fb, new PointF(rowX + sp.MainX, ry), mSf);
                                if (!string.IsNullOrEmpty(sp.RomText))
                                    g.DrawString(sp.RomText, romFnt, rb, new PointF(rowX + sp.RomX, ry + wc.MainRowH - 1f), mSf);
                            }
                        }
                    }
                    else
                    {
                        string rowText = wc.RowTexts[r];
                        if (rowText.Length == 0) continue;
                        using (SolidBrush fb = new SolidBrush(flatMainCol))
                            g.DrawString(rowText, fnt, fb, new PointF(rowX, ry), mSf);
                    }
                }
                return;
            }

            float fontH = fnt.GetHeight(g);
            float gradMult = 1.35f;
            float gradientWidth = Math.Max(14f, fontH * gradMult);
            float halfGrad = gradientWidth * 0.5f;

            int activeRow, activeWordIdx;
            float localWiperX, activeWordProg, rowLiftOffset;
            bool isLastOnRow;
            ComputeWordTimingState(wc, words, fontH, style, nowAdj,
                out activeRow, out activeWordIdx, out localWiperX, out isLastOnRow, out activeWordProg, out rowLiftOffset);

            Color fullRomCol = Color.FromArgb(romLitAlpha, fullWordCol);
            Color dimRomCol = Color.FromArgb(Math.Min(92, romLitAlpha), txtCol.R, txtCol.G, txtCol.B);
            for (int r = 0; r < rowCount; r++)
            {
                string rowText = wc.RowTexts[r];
                if (rowText.Length == 0) continue;
                float rowW = wc.RowWidths[r];
                float rowX = alignMode == 1 ? (box.X + (box.Width - rowW) * 0.5f)
                           : (alignMode == 2 ? (box.Right - rowW) : box.X);
                if (rowX < box.X) rowX = box.X;
                float ry = box.Y + r * wc.LineH + (r == activeRow ? rowLiftOffset : 0f);

                if (wc.ShowRuby && wc.RowRubySpans != null && r < wc.RowRubySpans.Count && wc.RowRubySpans[r] != null)
                {
                    List<RubySpan> spans = wc.RowRubySpans[r];
                    if (spans.Count == 0) continue;

                    float cumMain = 0f;
                    float cumRom = 0f;
                    for (int s = 0; s < spans.Count; s++)
                    {
                        cumMain += Math.Max(spans[s].MainText.Length > 0 ? 1f : 0f, spans[s].MainW);
                        cumRom += spans[s].RomW;
                    }

                    float romFontH = romFnt.GetHeight(g);
                    float romGradW = Math.Max(16f, romFontH * gradMult * 1.25f);
                    float romHalfGrad = romGradW * 0.5f;

                    float mBandStart, mBandEnd, rBandStart, rBandEnd;
                    ComputeRubyRowWipeBands(wc, r, activeRow, activeWordIdx, activeWordProg,
                        cumMain, cumRom, gradientWidth, halfGrad, romGradW, romHalfGrad,
                        out mBandStart, out mBandEnd, out rBandStart, out rBandEnd);

                    float spanMainLoc = 0f;
                    float spanRomLoc = 0f;
                    for (int s = 0; s < spans.Count; s++)
                    {
                        RubySpan sp = spans[s];
                        float smw = sp.MainText.Length > 0 ? Math.Max(1f, sp.MainW) : 0f;
                        if (sp.MainText.Length > 0)
                        {
                            float mx = rowX + sp.MainX;
                            float g0m = mx + (mBandStart - spanMainLoc);
                            float g1m = mx + (mBandEnd - spanMainLoc);
                            DrawWipedSegment(g, sp.MainText, fnt, mx, ry, smw, g0m, g1m, fullWordCol, dimWordCol, mSf);
                        }
                        if (sp.RomText.Length > 0)
                        {
                            float rx = rowX + sp.RomX;
                            float srw = Math.Max(1f, sp.RomW);
                            float g0r = rx + (rBandStart - spanRomLoc);
                            float g1r = rx + (rBandEnd - spanRomLoc);
                            DrawWipedSegment(g, sp.RomText, romFnt, rx, ry + wc.MainRowH - 1f, srw, g0r, g1r, fullRomCol, dimRomCol, mSf);
                        }
                        spanMainLoc += smw;
                        spanRomLoc += sp.RomW;
                    }
                    continue;
                }

                if (r < activeRow)
                {
                    using (SolidBrush fb = new SolidBrush(fullWordCol))
                        g.DrawString(rowText, fnt, fb, new PointF(rowX, ry), mSf);
                }
                else if (r > activeRow)
                {
                    using (SolidBrush db = new SolidBrush(dimWordCol))
                        g.DrawString(rowText, fnt, db, new PointF(rowX, ry), mSf);
                }
                else
                {
                    float rawX = Math.Max(0f, Math.Min(rowW, localWiperX));
                    if (rawX <= 0.001f)
                    {
                        using (SolidBrush db = new SolidBrush(dimWordCol))
                            g.DrawString(rowText, fnt, db, new PointF(rowX, ry), mSf);
                    }
                    else if (rawX >= rowW - 0.001f && (!isLastOnRow || activeWordProg >= 0.999f))
                    {
                        using (SolidBrush fb = new SolidBrush(fullWordCol))
                            g.DrawString(rowText, fnt, fb, new PointF(rowX, ry), mSf);
                    }
                    else
                    {
                        float uRow = rowW > 1f ? (rawX / rowW) : 0f;
                        float center = rawX + halfGrad * (2f * uRow - 1f);
                        DrawWipedSegment(g, rowText, fnt, rowX, ry, rowW, rowX + center - halfGrad, rowX + center + halfGrad, fullWordCol, dimWordCol, mSf);
                    }
                }
            }
        }
    }

    static void DrawWipedSegment(Graphics g, string text, Font fnt, float x, float y, float width, float g0, float g1, Color litCol, Color dimCol, StringFormat sf)
    {
        Gfx.DrawWipedSegment(g, text, fnt, x, y, width, g0, g1, litCol, dimCol, sf);
    }
}
