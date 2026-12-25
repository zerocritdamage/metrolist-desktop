using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed partial class DynamicIslandForm
{
    void DrawIslandWordSyncedLine(Graphics g, LyricLine line, Font fnt, RectangleF box, int alignMode, double nowAdj, Color txtCol, Color accCol, bool isActiveLine, int lineAlphaByte)
    {
        List<LyricWord> words = line.Words;
        if (words == null || words.Count == 0) return;

        IslandWordLayoutCache wc = EnsureIslandWordLayoutCache(g, line, fnt, FLyricRom, box.Width, ShowRomanization);
        if (wc == null) return;

        using (StringFormat mSf = new StringFormat(StringFormat.GenericTypographic))
        {
            mSf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

            int style = Theme.LyricsAnimationStyle; // 0=Simple, 1=None
            int litAlpha = Math.Max(35, Math.Min(255, lineAlphaByte));
            int dimAlpha = Math.Min(175, litAlpha);
            int romLitAlpha = Math.Max(95, (int)Math.Round(litAlpha * 0.88f));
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
                    if (wc.ShowRuby)
                    {
                        List<int> rIdxs = wc.RowWordIndices[r];
                        using (SolidBrush fb = new SolidBrush(flatMainCol))
                        using (SolidBrush rb = new SolidBrush(flatRomCol))
                        {
                            for (int k = 0; k < rIdxs.Count; k++)
                            {
                                int wi = rIdxs[k];
                                float sx = rowX + wc.WordStartX[wi];
                                float slotW = Math.Max(1f, wc.WordEndX[wi] - wc.WordStartX[wi]);
                                string wt = (words[wi].Text ?? "").TrimEnd();
                                if (wt.Length > 0)
                                {
                                    float mx = wc.WordRomWidth[wi] > wc.WordTextWidth[wi]
                                        ? (sx + (slotW - wc.WordTextWidth[wi]) * 0.5f)
                                        : sx;
                                    g.DrawString(wt, fnt, fb, new PointF(mx, ry), mSf);
                                }
                                string rt = (words[wi].Rom ?? "").Trim();
                                if (rt.Length > 0)
                                {
                                    float rExactW = Math.Max(1f, g.MeasureString(rt, FLyricRom, 2000, mSf).Width);
                                    float rx = sx + Math.Max(0f, (slotW - rExactW) * 0.5f);
                                    g.DrawString(rt, FLyricRom, rb, new PointF(rx, ry + wc.MainRowH - 1f), mSf);
                                }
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
            float gradientWidth = Math.Max(12f, fontH * gradMult);
            float halfGrad = gradientWidth * 0.5f;

            int activeRow = -1;
            int activeWordIdx = -1;
            float localWiperX = 0f;
            bool isLastOnRow = false;
            float activeWordProg = 0f;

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

            float rowLiftOffset = 0f;

            Color fullRomCol = Color.FromArgb(romLitAlpha, fullWordCol);
            Color dimRomCol = Color.FromArgb(Math.Min(150, romLitAlpha), txtCol.R, txtCol.G, txtCol.B);
            for (int r = 0; r < rowCount; r++)
            {
                string rowText = wc.RowTexts[r];
                if (rowText.Length == 0) continue;
                float rowW = wc.RowWidths[r];
                float rowX = alignMode == 1 ? (box.X + (box.Width - rowW) * 0.5f)
                           : (alignMode == 2 ? (box.Right - rowW) : box.X);
                if (rowX < box.X) rowX = box.X;
                float ry = box.Y + r * wc.LineH + (r == activeRow ? rowLiftOffset : 0f);

                if (wc.ShowRuby)
                {
                    List<int> rIdxs = wc.RowWordIndices[r];
                    int m = rIdxs.Count;
                    if (m == 0) continue;

                    float[] mainWs = new float[m];
                    float[] romWs = new float[m];
                    float[] mainLocStart = new float[m];
                    float[] romLocStart = new float[m];
                    float[] mainXs = new float[m];
                    float[] romXs = new float[m];
                    string[] wTexts = new string[m];
                    string[] rTexts = new string[m];
                    float cumMain = 0f;
                    float cumRom = 0f;
                    int activeK = -1;

                    for (int k = 0; k < m; k++)
                    {
                        int wi = rIdxs[k];
                        if (wi == activeWordIdx) activeK = k;
                        float sx = rowX + wc.WordStartX[wi];
                        float slotW = Math.Max(1f, wc.WordEndX[wi] - wc.WordStartX[wi]);

                        string wt = (words[wi].Text ?? "").TrimEnd();
                        string rt = (words[wi].Rom ?? "").Trim();
                        wTexts[k] = wt;
                        rTexts[k] = rt;

                        float mw = wt.Length > 0 ? Math.Max(1f, g.MeasureString(wt, fnt, 2000, mSf).Width) : 1f;
                        float rw = rt.Length > 0 ? Math.Max(1f, g.MeasureString(rt, FLyricRom, 2000, mSf).Width) : 0f;
                        mainWs[k] = mw;
                        romWs[k] = rw;
                        mainLocStart[k] = cumMain;
                        romLocStart[k] = cumRom;
                        cumMain += mw;
                        cumRom += rw;

                        mainXs[k] = wc.WordRomWidth[wi] > wc.WordTextWidth[wi]
                            ? (sx + (slotW - wc.WordTextWidth[wi]) * 0.5f)
                            : sx;
                        romXs[k] = sx + Math.Max(0f, (slotW - rw) * 0.5f);
                    }

                    float romFontH = FLyricRom.GetHeight(g);
                    float romGradW = Math.Max(16f, romFontH * gradMult * 1.25f);
                    float romHalfGrad = romGradW * 0.5f;

                    float mBandStart, mBandEnd, rBandStart, rBandEnd;
                    if (r < activeRow)
                    {
                        mBandStart = cumMain + 2f;
                        mBandEnd = cumMain + gradientWidth + 2f;
                        rBandStart = cumRom + 2f;
                        rBandEnd = cumRom + romGradW + 2f;
                    }
                    else if (r > activeRow || activeK < 0)
                    {
                        mBandStart = -gradientWidth - 2f;
                        mBandEnd = -2f;
                        rBandStart = -romGradW - 2f;
                        rBandEnd = -2f;
                    }
                    else
                    {
                        float p = Math.Max(0f, Math.Min(1f, activeWordProg));
                        float rawMainX = mainLocStart[activeK] + mainWs[activeK] * p;
                        float uMain = cumMain > 1f ? Math.Max(0f, Math.Min(1f, rawMainX / cumMain)) : p;
                        float mainCenter = rawMainX + halfGrad * (2f * uMain - 1f);
                        mBandStart = mainCenter - halfGrad;
                        mBandEnd = mainCenter + halfGrad;

                        float rawRomX = romLocStart[activeK] + romWs[activeK] * p;
                        float uRom = cumRom > 1f ? Math.Max(0f, Math.Min(1f, rawRomX / cumRom)) : uMain;
                        float romCenter = rawRomX + romHalfGrad * (2f * uRom - 1f);
                        rBandStart = romCenter - romHalfGrad;
                        rBandEnd = romCenter + romHalfGrad;
                    }

                    for (int k = 0; k < m; k++)
                    {
                        if (wTexts[k].Length > 0)
                        {
                            float g0m = mainXs[k] + (mBandStart - mainLocStart[k]);
                            float g1m = mainXs[k] + (mBandEnd - mainLocStart[k]);
                            Gfx.DrawWipedSegment(g, wTexts[k], fnt, mainXs[k], ry, mainWs[k], g0m, g1m, fullWordCol, dimWordCol, mSf);
                        }
                        if (rTexts[k].Length > 0)
                        {
                            float g0r = romXs[k] + (rBandStart - romLocStart[k]);
                            float g1r = romXs[k] + (rBandEnd - romLocStart[k]);
                            Gfx.DrawWipedSegment(g, rTexts[k], FLyricRom, romXs[k], ry + wc.MainRowH - 1f, romWs[k], g0r, g1r, fullRomCol, dimRomCol, mSf);
                        }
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
                        Gfx.DrawWipedSegment(g, rowText, fnt, rowX, ry, rowW, rowX + center - halfGrad, rowX + center + halfGrad, fullWordCol, dimWordCol, mSf);
                    }
                }
            }
        }
    }

    void ApplyLyricVerticalFade(Bitmap bmp, int topFadeH, int botFadeH, float masterAlpha)
    {
        if (bmp == null) return;
        int w = bmp.Width, h = bmp.Height;
        if (w <= 0 || h <= 0) return;

        bool fullMaster = masterAlpha >= 0.996f;
        if (fullMaster && topFadeH <= 0 && botFadeH <= 0) return;

        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            int stride = bd.Stride;
            if (stride != w * 4) return;
            if (fullMaster)
            {
                if (topFadeH > 0)
                {
                    int topRows = Math.Min(h, topFadeH);
                    int topInts = w * topRows;
                    if (_lyricMaskBuf == null || _lyricMaskBuf.Length < topInts)
                        _lyricMaskBuf = new int[topInts];
                    Marshal.Copy(bd.Scan0, _lyricMaskBuf, 0, topInts);
                    for (int y = 0; y < topRows; y++)
                    {
                        float t = Math.Max(0f, Math.Min(1f, (y + 0.5f) / topFadeH));
                        float fy = t * t * (3f - 2f * t);
                        int scale = Math.Max(0, Math.Min(256, (int)(fy * 256f + 0.5f)));
                        int rowOff = y * w;
                        int endOff = rowOff + w;
                        if (scale == 0) { Array.Clear(_lyricMaskBuf, rowOff, w); continue; }
                        for (int idx = rowOff; idx < endOff; idx++)
                        {
                            int px = _lyricMaskBuf[idx];
                            if (px == 0) continue;
                            int a = (((px >> 24) & 0xFF) * scale) >> 8;
                            int r = (((px >> 16) & 0xFF) * scale) >> 8;
                            int g = (((px >> 8) & 0xFF) * scale) >> 8;
                            int b = ((px & 0xFF) * scale) >> 8;
                            _lyricMaskBuf[idx] = (a << 24) | (r << 16) | (g << 8) | b;
                        }
                    }
                    Marshal.Copy(_lyricMaskBuf, 0, bd.Scan0, topInts);
                }
                if (botFadeH > 0)
                {
                    int startY = Math.Max(0, h - botFadeH);
                    int botRows = h - startY;
                    int botInts = w * botRows;
                    if (_lyricMaskBuf == null || _lyricMaskBuf.Length < botInts)
                        _lyricMaskBuf = new int[botInts];
                    IntPtr botPtr = new IntPtr(bd.Scan0.ToInt64() + (long)startY * stride);
                    Marshal.Copy(botPtr, _lyricMaskBuf, 0, botInts);
                    for (int y = startY; y < h; y++)
                    {
                        float t = Math.Max(0f, Math.Min(1f, (h - y - 0.5f) / botFadeH));
                        float fy = t * t * (3f - 2f * t);
                        int scale = Math.Max(0, Math.Min(256, (int)(fy * 256f + 0.5f)));
                        int rowOff = (y - startY) * w;
                        int endOff = rowOff + w;
                        if (scale == 0) { Array.Clear(_lyricMaskBuf, rowOff, w); continue; }
                        for (int idx = rowOff; idx < endOff; idx++)
                        {
                            int px = _lyricMaskBuf[idx];
                            if (px == 0) continue;
                            int a = (((px >> 24) & 0xFF) * scale) >> 8;
                            int r = (((px >> 16) & 0xFF) * scale) >> 8;
                            int g = (((px >> 8) & 0xFF) * scale) >> 8;
                            int b = ((px & 0xFF) * scale) >> 8;
                            _lyricMaskBuf[idx] = (a << 24) | (r << 16) | (g << 8) | b;
                        }
                    }
                    Marshal.Copy(_lyricMaskBuf, 0, botPtr, botInts);
                }
            }
            else
            {
                int totalInts = w * h;
                if (_lyricMaskBuf == null || _lyricMaskBuf.Length < totalInts)
                    _lyricMaskBuf = new int[totalInts];
                Marshal.Copy(bd.Scan0, _lyricMaskBuf, 0, totalInts);
                for (int y = 0; y < h; y++)
                {
                    float fy = masterAlpha;
                    if (topFadeH > 0 && y < topFadeH)
                    {
                        float t = Math.Max(0f, Math.Min(1f, (y + 0.5f) / topFadeH));
                        fy *= t * t * (3f - 2f * t);
                    }
                    if (botFadeH > 0 && y >= h - botFadeH)
                    {
                        float t = Math.Max(0f, Math.Min(1f, (h - y - 0.5f) / botFadeH));
                        fy *= t * t * (3f - 2f * t);
                    }
                    if (fy >= 0.996f) continue;

                    int scale = Math.Max(0, Math.Min(256, (int)(fy * 256f + 0.5f)));
                    int rowOff = y * w;
                    int endOff = rowOff + w;
                    if (scale == 0)
                    {
                        Array.Clear(_lyricMaskBuf, rowOff, w);
                        continue;
                    }
                    for (int idx = rowOff; idx < endOff; idx++)
                    {
                        int px = _lyricMaskBuf[idx];
                        if (px == 0) continue;
                        int a = (((px >> 24) & 0xFF) * scale) >> 8;
                        int r = (((px >> 16) & 0xFF) * scale) >> 8;
                        int g = (((px >> 8) & 0xFF) * scale) >> 8;
                        int b = ((px & 0xFF) * scale) >> 8;
                        _lyricMaskBuf[idx] = (a << 24) | (r << 16) | (g << 8) | b;
                    }
                }
                Marshal.Copy(_lyricMaskBuf, 0, bd.Scan0, totalInts);
            }
        }
        finally
        {
            bmp.UnlockBits(bd);
        }
    }

    void EnsureLyricsLayout(Graphics g)
    {
        List<LyricLine> lines = LyricsLines;
        int cnt = lines != null ? lines.Count : 0;
        float w = Math.Max(48f, _rcLyricsPanel.Width - 20f);
        if (ReferenceEquals(_layoutForLines, lines) && _layoutCount == cnt && _layoutVer == _lyricVer && Math.Abs(_layoutWidth - w) < 0.5f) return;

        _layoutForLines = lines;
        _layoutCount = cnt;
        _layoutVer = _lyricVer;
        _layoutWidth = w;
        UpdateIslandMultiSinger();

        if (cnt == 0)
        {
            _lyricTs = new float[0];
            _lyricHs = new float[0];
            _lyricTh = new float[0];
            _lyricRh = new float[0];
            _lyricBh = new float[0];
            _lyricTotalH = 0f;
            return;
        }

        _lyricTs = new float[cnt];
        _lyricHs = new float[cnt];
        _lyricTh = new float[cnt];
        _lyricRh = new float[cnt];
        _lyricBh = new float[cnt];

        float y = 0f;
        float linePad = 12f;
        float subPad = 1.5f;
        float panelW = Math.Max(48f, _rcLyricsPanel.Width - 8f);
        for (int i = 0; i < cnt; i++)
        {
            float bx, bw;
            GetIslandLineBounds(i, 0f, panelW, out bx, out bw);
            string txt = lines[i].Text ?? "";
            if (txt.Length == 0)
            {
                _lyricTh[i] = 0f;
                _lyricRh[i] = 0f;
                _lyricBh[i] = 0f;
                _lyricHs[i] = 0f;
                _lyricTs[i] = y;
                continue;
            }

            float mainH = g.MeasureString(txt, FLyricMain, (int)Math.Max(40f, bw)).Height;
            if (lines[i].Words != null && lines[i].Words.Count > 0)
            {
                IslandWordLayoutCache wc = EnsureIslandWordLayoutCache(g, lines[i], FLyricMain, FLyricRom, Math.Max(36f, bw), ShowRomanization);
                if (wc != null && wc.RowTexts != null && wc.RowTexts.Count > 0)
                    mainH = Math.Max(mainH, wc.RowTexts.Count * wc.LineH);
            }
            _lyricTh[i] = mainH;

            float h = mainH + linePad;
            if (!string.IsNullOrEmpty(lines[i].BackgroundText))
            {
                float bH = g.MeasureString(lines[i].BackgroundText, FLyricBg, (int)Math.Max(40f, bw)).Height + subPad;
                _lyricBh[i] = bH;
                h += bH;
            }
            else _lyricBh[i] = 0f;

            if (IslandRomVisible(i))
            {
                float rH = g.MeasureString(lines[i].Rom, FLyricRom, (int)Math.Max(40f, bw)).Height + subPad;
                _lyricRh[i] = rH;
                h += rH;
            }
            else _lyricRh[i] = 0f;

            if (IslandTransVisible(lines[i]))
                h += g.MeasureString(lines[i].Trans, FLyricTrans, (int)Math.Max(40f, bw)).Height + subPad;

            _lyricHs[i] = h;
            _lyricTs[i] = y;
            y += h;
        }
        _lyricTotalH = y;
    }

    void DrawSideLyricsPage(Graphics g, float alpha, float dividerX)
    {
        int a = (int)(alpha * 255f);
        if (a <= 3) return;

        using (Pen div = new Pen(Color.FromArgb((int)(a * 0.45f), Theme.Border), 1f))
            g.DrawLine(div, dividerX, _rcPill.Y + 14f, dividerX, _rcPill.Bottom - 14f);

        RectangleF box = new RectangleF(_rcLyricsPanel.X + 4f, _rcLyricsPanel.Y + 4f, Math.Max(16f, _rcLyricsPanel.Width - 8f), Math.Max(16f, _rcLyricsPanel.Height - 8f));
        _lyricHits.Clear();

        List<LyricLine> lines = LyricsLines;
        if (lines == null || lines.Count == 0)
        {
            string st = LyricsStatus ?? "Looking for lyrics...";
            bool loading = st.IndexOf("Looking", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           st.IndexOf("Loading", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           st.IndexOf("Searching", StringComparison.OrdinalIgnoreCase) >= 0;
            if (loading)
            {
                float mcx = box.X + box.Width / 2f;
                float mcy = box.Y + box.Height / 2f - 10f;
                M3ProgressIndicators.DrawLoadingIndicator(g, mcx, mcy, 13f, _clock.Elapsed.TotalSeconds, Color.FromArgb(a, Theme.Accent));
                using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(a * 0.80f), Theme.Muted)))
                using (StringFormat ssf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
                    g.DrawString(st, FLyricSub, sb, new RectangleF(box.X, mcy + 18f, box.Width, 18f), ssf);
            }
            else
            {
                using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(a * 0.72f), Theme.Muted)))
                using (StringFormat ssf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(string.IsNullOrEmpty(st) ? "Lyrics not found" : st, FLyricSub, sb, box, ssf);
            }
            return;
        }

        int lw = (int)Math.Ceiling(box.Width);
        int lh = (int)Math.Ceiling(box.Height);
        if (lw <= 4 || lh <= 4) return;
        float sc = IslandScale;
        int physLw = Math.Max(4, (int)Math.Ceiling(lw * sc));
        int physLh = Math.Max(4, (int)Math.Ceiling(lh * sc));

        EnsureLyricsLayout(g);
        if (_lyricLayer == null || _lyricLayer.Width != physLw || _lyricLayer.Height != physLh)
        {
            if (_lyricLayer != null) _lyricLayer.Dispose();
            _lyricLayer = new Bitmap(physLw, physLh, PixelFormat.Format32bppPArgb);
            _lyricLayerValid = false;
        }

        bool darkBackdrop = !Theme.LightMode || (GetIslandBgColor().GetBrightness() < 0.5f);
        Color lyricInk = (darkBackdrop || !Theme.LightMode)
            ? Util.Lerp(Theme.Accent, Color.White, 0.88)
            : Util.Lerp(Theme.Accent, Color.Black, 0.78);

        double nowAdj = SmoothLyricPos() + (LyricsOffsetMs / 1000.0);
        double phaseSec = _clock.Elapsed.TotalSeconds;

        int gAfter;
        double gStart, gEnd, gNext;
        bool inIntervalGap = TryGetActiveIntervalGap(nowAdj, out gAfter, out gStart, out gEnd, out gNext);
        bool wordExiting = _exitWordLineIdx >= 0 && DateTime.Now < _exitWordUntil;
        bool dynamicFrame = (inIntervalGap && _gapAnimOpen > 0.04f) ||
                            wordExiting ||
                            (LyricsSynced && IsPlaying && _hasActiveWordSyncedLine());

        for (int i = 0; i < lines.Count; i++)
        {
            float stagger = (i < _lyricStaggerY.Length) ? _lyricStaggerY[i] : 0f;
            float ly = IslandLineY(i, box.Y) + stagger;
            if (_lyricHs[i] <= 0.5f || ly + _lyricHs[i] < box.Y - 4f || ly > box.Bottom + 4f) continue;
            float bx, bw;
            GetIslandLineBounds(i, box.X, box.Width, out bx, out bw);
            _lyricHits.Add(new KeyValuePair<int, RectangleF>(i, new RectangleF(bx, ly, bw, _lyricHs[i])));
        }

        string sig = string.Concat(
            physLw, "x", physLh, "|", (int)Math.Round(sc * 100f), "|",
            _lyricVer, "|", lines.Count, "|", _lyricCurIdx, "|",
            LyricsSynced ? "1" : "0", ShowRomanization ? "1" : "0",
            IntegrationsService.TranslateLyricsEnabled ? "1" : "0",
            Theme.LightMode ? "1" : "0", Theme.LyricsAnimationStyle.ToString(), "|",
            lyricInk.ToArgb(), "|", Theme.Accent.ToArgb(), "|",
            (int)Math.Round(_lyricScrollY * 4f), "|", (int)Math.Round(_lyricUserOffset * 4f), "|",
            (int)Math.Round(_gapAnimOpen * 100f), "|", _gapAnimAfterIdx, "|", LyricsOffsetMs);

        bool sigChanged = !string.Equals(_lyricLayerSig, sig, StringComparison.Ordinal);
        long nowBuildMs = _clock.ElapsedMilliseconds;
        int minDynMs = Anim.EcoMode ? 50 : 33;
        bool dynDue = dynamicFrame && (_lastLyricBuildMs == 0L || (nowBuildMs - _lastLyricBuildMs) >= minDynMs);

        if (!_lyricLayerValid || sigChanged || dynDue)
        {
            using (Graphics lg = Graphics.FromImage(_lyricLayer))
            {
                lg.Clear(Color.Transparent);
                lg.SmoothingMode = SmoothingMode.AntiAlias;
                lg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                if (Math.Abs(sc - 1f) > 0.01f) lg.ScaleTransform(sc, sc);
                lg.TranslateTransform(-box.X, -box.Y);

                using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Near })
                {
                    if (inIntervalGap && _gapAnimOpen > 0.04f)
                    {
                        double iProg = Math.Max(0.0, Math.Min(1.0, (nowAdj - gStart) / Math.Max(0.2, gEnd - gStart)));
                        float fadeIn = (float)Math.Max(0.0, Math.Min(1.0, (nowAdj - gStart) / 0.25));
                        float popScale = nowAdj >= gEnd
                            ? Util.ComputeIntervalPopScale(0.90 + 0.10 * Math.Max(0.0, Math.Min(1.0, (nowAdj - gEnd) / Math.Max(0.15, gNext - gEnd))))
                            : fadeIn;
                        if (popScale > 0.04f)
                        {
                            float ringSz = 24f * popScale;
                            float rx = box.X + (box.Width - ringSz) * 0.5f;
                            float gapTopY, gapBotY;
                            GetIslandIntervalGapBounds(gAfter, box.Y + 4f - _lyricScrollY - _lyricUserOffset, out gapTopY, out gapBotY);
                            float ry = (gapTopY + gapBotY - ringSz) * 0.5f;
                            int ringA = Math.Max(1, Math.Min(255, (int)Math.Round(255f * fadeIn * Math.Min(1f, _gapAnimOpen * 1.4f))));
                            if (ry + ringSz > box.Y - 4f && ry < box.Bottom + 4f)
                            {
                                Color ringActive = (darkBackdrop || !Theme.LightMode)
                                    ? Color.FromArgb(ringA, Util.Lerp(lyricInk, Color.White, 0.55))
                                    : Color.FromArgb(ringA, lyricInk);
                                Color ringTrack = Color.FromArgb(Math.Max(1, (int)Math.Round(ringA * 0.36f)), lyricInk);
                                M3ProgressIndicators.DrawCircularWavy(lg, new RectangleF(rx, ry, ringSz, ringSz), iProg, phaseSec,
                                    ringActive, ringTrack, 3.0f * Math.Min(1f, popScale), 7);
                            }
                        }
                    }

                    for (int i = 0; i < lines.Count; i++)
                    {
                        float stagger = (i < _lyricStaggerY.Length) ? _lyricStaggerY[i] : 0f;
                        float ly = IslandLineY(i, box.Y) + stagger;
                        if (_lyricHs[i] <= 0.5f || ly + _lyricHs[i] < box.Y - 4f || ly > box.Bottom + 4f) continue;

                        float bx, bw;
                        int alignMode = GetIslandLineBounds(i, box.X, box.Width, out bx, out bw);
                        sf.Alignment = alignMode == 1 ? StringAlignment.Center : (alignMode == 2 ? StringAlignment.Far : StringAlignment.Near);

                        bool isActive = LyricsSynced && !inIntervalGap && i == _lyricCurIdx;

                        float animScale = (i < _lyricScaleAnim.Length && _lyricScaleAnim[i] > 0.1f) ? _lyricScaleAnim[i] : ((!LyricsSynced || isActive) ? 1.0f : 0.95f);
                        float animAlpha = (i < _lyricAlphaAnim.Length && _lyricAlphaAnim[i] > 0.01f) ? _lyricAlphaAnim[i] : ((!LyricsSynced || isActive) ? 1.0f : 0.64f);
                        int alphaByte = Math.Max(35, Math.Min(255, (int)Math.Round(255f * animAlpha)));
                        Color lineCol = Color.FromArgb(alphaByte, lyricInk.R, lyricInk.G, lyricInk.B);

                        float pivotX = alignMode == 1 ? (bx + bw * 0.5f) : (alignMode == 2 ? (bx + bw) : bx);
                        float pivotY = ly + _lyricTh[i] * 0.5f;
                        GraphicsState lineGs = null;
                        if (Math.Abs(animScale - 1.0f) > 0.003f)
                        {
                            lineGs = lg.Save();
                            lg.TranslateTransform(pivotX, pivotY);
                            lg.ScaleTransform(animScale, animScale);
                            lg.TranslateTransform(-pivotX, -pivotY);
                        }

                        RectangleF textRf = new RectangleF(bx, ly, bw, _lyricTh[i] + 4f);
                        if (lines[i].Words != null && lines[i].Words.Count > 0)
                        {
                            bool isFinishing = !isActive && i == _exitWordLineIdx && DateTime.Now < _exitWordUntil;
                            double lineNowAdj = nowAdj;
                            if (isFinishing)
                            {
                                double remMs = (_exitWordUntil - DateTime.Now).TotalMilliseconds;
                                double frac = Math.Max(0.0, Math.Min(1.0, 1.0 - remMs / 250.0));
                                double targetEndT = lines[i].Words[lines[i].Words.Count - 1].EndT + 0.08;
                                lineNowAdj = _exitWordStartAdj + Math.Max(0.0, targetEndT - _exitWordStartAdj) * frac;
                            }
                            DrawIslandWordSyncedLine(lg, lines[i], FLyricMain, textRf, alignMode, lineNowAdj, lyricInk, Theme.Accent, isActive || isFinishing, alphaByte);
                        }
                        else
                        {
                            using (SolidBrush lb = new SolidBrush(lineCol))
                                lg.DrawString(lines[i].Text ?? "", FLyricMain, lb, textRf, sf);
                        }

                        float sy = ly + _lyricTh[i] + 2f;
                        if (!string.IsNullOrEmpty(lines[i].BackgroundText) && _lyricBh[i] > 0f && isActive)
                        {
                            int bgA = Math.Max(30, Math.Min(210, (int)Math.Round(190f * animAlpha)));
                            using (SolidBrush bgB = new SolidBrush(Color.FromArgb(bgA, lyricInk.R, lyricInk.G, lyricInk.B)))
                                lg.DrawString(lines[i].BackgroundText, FLyricBg, bgB, new RectangleF(bx, sy, bw, _lyricBh[i] + 3f), sf);
                            sy += _lyricBh[i];
                        }
                        if (IslandRomVisible(i))
                        {
                            int romA = Math.Max(110, Math.Min(248, (int)Math.Round(248f * animAlpha)));
                            using (SolidBrush rb = new SolidBrush(Color.FromArgb(romA, lyricInk.R, lyricInk.G, lyricInk.B)))
                                lg.DrawString(lines[i].Rom, FLyricRom, rb, new RectangleF(bx, sy, bw, _lyricRh[i] + 3f), sf);
                            sy += _lyricRh[i];
                        }
                        if (IslandTransVisible(lines[i]))
                        {
                            int trA = Math.Max(110, Math.Min(220, (int)Math.Round(220f * animAlpha)));
                            using (SolidBrush tb = new SolidBrush(Color.FromArgb(trA, lyricInk.R, lyricInk.G, lyricInk.B)))
                                lg.DrawString(lines[i].Trans, FLyricTrans, tb, new RectangleF(bx, sy, bw, Math.Max(12f, _lyricHs[i] - (sy - ly))), sf);
                        }

                        if (lineGs != null) lg.Restore(lineGs);
                    }
                }
            }

            int topFadePx = Math.Min((int)Math.Round(14f * sc), physLh / 7);
            int botFadePx = Math.Min((int)Math.Round(14f * sc), physLh / 7);
            if (!Direct2DEngine.TryApplyVerticalAlphaFadeInPlace(_lyricLayer, topFadePx, botFadePx))
                ApplyLyricVerticalFade(_lyricLayer, topFadePx, botFadePx, 1f);

            _lyricLayerSig = sig;
            _lyricLayerValid = !dynamicFrame;
            _lastLyricBuildMs = nowBuildMs;
        }

        RectangleF dstLayer = new RectangleF((int)Math.Round(box.X), (int)Math.Round(box.Y), physLw / sc, physLh / sc);
        RectangleF srcLayer = new RectangleF(0f, 0f, physLw, physLh);
        if (alpha >= 0.995f)
            g.DrawImage(_lyricLayer, dstLayer, srcLayer, GraphicsUnit.Pixel);
        else
            Gfx.DrawBitmapAlpha(g, _lyricLayer, Rectangle.Round(dstLayer), Rectangle.Round(srcLayer), alpha);
    }
}
