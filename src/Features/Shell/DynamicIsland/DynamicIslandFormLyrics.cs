using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

sealed partial class DynamicIslandForm
{
    double SmoothLyricPos()
    {
        if (!IsPlaying || _draggingSeek) return PositionSec;
        double delta = _clock.Elapsed.TotalSeconds - _smoothPosLastClockSec;
        if (delta < 0) delta = 0;
        if (delta > 0.35) delta = 0.35;
        return _smoothPos + delta * Math.Max(0.25, MpvPlayer.PlaybackSpeed);
    }

    bool _hasActiveWordSyncedLine()
    {
        if (!LyricsSynced || LyricsLines == null || _lyricCurIdx < 0 || _lyricCurIdx >= LyricsLines.Count) return false;
        List<LyricWord> ws = LyricsLines[_lyricCurIdx].Words;
        return ws != null && ws.Count > 0;
    }

    void UpdateIslandMultiSinger()
    {
        _hasMultiSinger = false;
        if (LyricsLines == null) return;
        string firstAgent = null;
        for (int i = 0; i < LyricsLines.Count; i++)
        {
            string ag = LyricsLines[i].Agent;
            if (string.IsNullOrEmpty(ag)) continue;
            if (string.Equals(ag, "v2", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ag, "v1000", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ag, "v3", StringComparison.OrdinalIgnoreCase))
            {
                _hasMultiSinger = true;
                return;
            }
            if (firstAgent == null) firstAgent = ag;
            else if (!string.Equals(firstAgent, ag, StringComparison.OrdinalIgnoreCase))
            {
                _hasMultiSinger = true;
                return;
            }
        }
    }

    bool HasIslandRubyRom(int i)
    {
        return ShowRomanization && LyricsLines != null && i >= 0 && i < LyricsLines.Count &&
               LyricsLines[i].HasWordRom();
    }

    bool IslandRomVisible(int i)
    {
        return ShowRomanization && LyricsLines != null && i >= 0 && i < LyricsLines.Count &&
               !HasIslandRubyRom(i) && !string.IsNullOrEmpty(LyricsLines[i].Rom);
    }

    static bool IslandTransVisible(LyricLine line)
    {
        return IntegrationsService.TranslateLyricsEnabled && line != null && !string.IsNullOrEmpty(line.Trans);
    }

    static float IslandGapSlotHeight() { return 36f; }

    float IslandGapShiftForLine(int lineIdx)
    {
        return (_gapAnimOpen > 0.002f && _gapAnimAfterIdx >= -1 && lineIdx > _gapAnimAfterIdx)
            ? (IslandGapSlotHeight() * _gapAnimOpen)
            : 0f;
    }

    float IslandLineY(int i, float boxTopY)
    {
        if (LyricsSynced) return boxTopY + 4f + _lyricTs[i] + IslandGapShiftForLine(i) - _lyricScrollY - _lyricUserOffset;
        return boxTopY + 6f + _lyricTs[i] - _lyricUserOffset;
    }

    bool TryGetActiveIntervalGap(double nowAdj, out int gapAfterLineIdx, out double gapStartT, out double gapEndT, out double nextVocalT)
    {
        gapAfterLineIdx = -2;
        gapStartT = 0.0;
        gapEndT = 0.0;
        nextVocalT = 0.0;
        if (!LyricsSynced || LyricsLines == null || LyricsLines.Count == 0) return false;

        if (!string.IsNullOrEmpty(LyricsLines[0].Text) && LyricsLines[0].T >= 3.0 && nowAdj >= 0.0 && nowAdj < LyricsLines[0].T)
        {
            gapAfterLineIdx = -1;
            gapStartT = 0.0;
            nextVocalT = LyricsLines[0].T;
            gapEndT = nextVocalT > 2.0 ? nextVocalT - 0.8 : nextVocalT;
            return true;
        }

        if (_lyricCurIdx >= 0 && _lyricCurIdx < LyricsLines.Count)
        {
            if (string.IsNullOrEmpty(LyricsLines[_lyricCurIdx].Text))
            {
                for (int j = _lyricCurIdx + 1; j < LyricsLines.Count; j++)
                {
                    if (!string.IsNullOrEmpty(LyricsLines[j].Text))
                    {
                        double span = LyricsLines[j].T - LyricsLines[_lyricCurIdx].T;
                        if (span >= 4.0 && nowAdj >= LyricsLines[_lyricCurIdx].T && nowAdj < LyricsLines[j].T)
                        {
                            gapAfterLineIdx = _lyricCurIdx - 1;
                            gapStartT = LyricsLines[_lyricCurIdx].T;
                            nextVocalT = LyricsLines[j].T;
                            gapEndT = nextVocalT > gapStartT + 1.2 ? nextVocalT - 0.8 : nextVocalT;
                            return true;
                        }
                        break;
                    }
                }
            }
            else
            {
                double endT = LyricsLines[_lyricCurIdx].EndT > LyricsLines[_lyricCurIdx].T ? LyricsLines[_lyricCurIdx].EndT : LyricsLines[_lyricCurIdx].T;
                for (int j = _lyricCurIdx + 1; j < LyricsLines.Count; j++)
                {
                    if (!string.IsNullOrEmpty(LyricsLines[j].Text))
                    {
                        double span = LyricsLines[j].T - endT;
                        if (span >= 4.0 && nowAdj >= endT + 0.31 && nowAdj < LyricsLines[j].T)
                        {
                            gapAfterLineIdx = _lyricCurIdx;
                            gapStartT = endT + 0.31;
                            nextVocalT = LyricsLines[j].T;
                            gapEndT = nextVocalT > gapStartT + 1.2 ? nextVocalT - 0.8 : nextVocalT;
                            return true;
                        }
                        break;
                    }
                }
            }
        }
        return false;
    }

    void GetIslandIntervalGapBounds(int afterIdx, float baseOffsetY, out float gapTopY, out float gapBotY)
    {
        float slotH = IslandGapSlotHeight() * _gapAnimOpen;
        int prevV = afterIdx;
        while (LyricsLines != null && prevV >= 0 && prevV < LyricsLines.Count && string.IsNullOrEmpty(LyricsLines[prevV].Text)) prevV--;
        if (prevV >= 0 && prevV < _lyricTs.Length && prevV < _lyricHs.Length)
        {
            float prevContentH = _lyricTh[prevV] + _lyricRh[prevV] + _lyricBh[prevV];
            if (prevContentH <= 1f) prevContentH = _lyricHs[prevV];
            gapTopY = baseOffsetY + _lyricTs[prevV] + prevContentH;
            gapBotY = baseOffsetY + _lyricTs[prevV] + _lyricHs[prevV] + slotH;
        }
        else
        {
            gapTopY = baseOffsetY;
            gapBotY = baseOffsetY + slotH;
        }
    }

    float TargetLyricScrollY()
    {
        if (!LyricsSynced) return 0f;
        float boxH = Math.Max(40f, _rcLyricsPanel.Height - 8f);
        if (_gapAnimOpen > 0.1f && _gapAnimAfterIdx >= -1 && LyricsLines != null && _lyricTs.Length == LyricsLines.Count)
        {
            float slotTop, slotBot;
            GetIslandIntervalGapBounds(_gapAnimAfterIdx, 0f, out slotTop, out slotBot);
            return (slotTop + slotBot) * 0.5f - boxH * 0.46f;
        }
        if (_lyricCurIdx < 0 || _lyricCurIdx >= _lyricTs.Length) return -(boxH * 0.22f);
        float contentH = _lyricTh[_lyricCurIdx] + _lyricRh[_lyricCurIdx] + _lyricBh[_lyricCurIdx];
        if (contentH <= 1f) contentH = _lyricHs[_lyricCurIdx];
        return _lyricTs[_lyricCurIdx] + IslandGapShiftForLine(_lyricCurIdx) + contentH * 0.5f - boxH * 0.48f;
    }

    int GetIslandLineBounds(int idx, float boxLeft, float boxWidth, out float bx, out float bw)
    {
        float inset = 6f;
        float baseX = boxLeft + inset;
        float baseW = Math.Max(40f, boxWidth - inset * 2f);
        if (Theme.LyricsFollowSinger && _hasMultiSinger && LyricsLines != null && idx >= 0 && idx < LyricsLines.Count)
        {
            string ag = LyricsLines[idx].Agent;
            float sidePad = baseW * 0.08f;
            if (string.Equals(ag, "v2", StringComparison.OrdinalIgnoreCase))
            {
                bx = baseX + sidePad;
                bw = Math.Max(36f, baseW - sidePad);
                return 2;
            }
            if (string.Equals(ag, "v1000", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ag, "v3", StringComparison.OrdinalIgnoreCase))
            {
                float cPad = baseW * 0.04f;
                bx = baseX + cPad;
                bw = Math.Max(36f, baseW - cPad * 2f);
                return 1;
            }
            bx = baseX;
            bw = Math.Max(36f, baseW - sidePad);
            return 0;
        }
        bx = baseX;
        bw = baseW;
        return Theme.LyricsTextPosition == 0 ? 0 : 1;
    }

    IslandWordLayoutCache EnsureIslandWordLayoutCache(Graphics g, LyricLine line, Font fnt, Font romFnt, float boxWidth, bool showRuby)
    {
        List<LyricWord> words = line.Words;
        if (words == null || words.Count == 0) return null;

        bool wantRuby = showRuby && line.HasWordRom();
        IslandWordLayoutCache wc;
        if (_islandWordCache.TryGetValue(line, out wc) &&
            ReferenceEquals(wc.FontRef, fnt) &&
            ReferenceEquals(wc.RomFontRef, romFnt) &&
            wc.ShowRuby == wantRuby &&
            Math.Abs(wc.BoxWidth - boxWidth) <= 0.5f &&
            wc.WordRow != null && wc.WordRow.Length == words.Count)
        {
            return wc;
        }

        using (StringFormat mSf = new StringFormat(StringFormat.GenericTypographic))
        {
            mSf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            if (_islandWordCache.Count > 256) _islandWordCache.Clear();
            wc = new IslandWordLayoutCache();
            wc.FontRef = fnt;
            wc.RomFontRef = romFnt;
            wc.ShowRuby = wantRuby;
            wc.BoxWidth = boxWidth;
            wc.MainRowH = fnt.GetHeight(g) + 1.5f;
            wc.RomRowH = wantRuby ? (romFnt.GetHeight(g) + 1f) : 0f;
            wc.LineH = wantRuby ? (wc.MainRowH + wc.RomRowH + 2f) : wc.MainRowH;
            wc.RowTexts = new List<string>();
            wc.RowWidths = new List<float>();
            wc.RowWordIndices = new List<List<int>>();
            wc.WordRow = new int[words.Count];
            wc.WordStartX = new float[words.Count];
            wc.WordEndX = new float[words.Count];
            wc.WordTextWidth = new float[words.Count];
            wc.WordRomWidth = new float[words.Count];
            wc.WordIsLastOnRow = new bool[words.Count];

            float safeBoxW = Math.Max(24f, boxWidth - 10f);
            float romGap = 1.5f;
            for (int w = 0; w < words.Count; w++)
            {
                string wt = words[w].Text ?? "";
                wc.WordTextWidth[w] = wt.Length > 0 ? g.MeasureString(wt, fnt, 2000, mSf).Width : 0f;
                if (wantRuby)
                {
                    string rt = (words[w].Rom ?? "").Trim();
                    wc.WordRomWidth[w] = rt.Length > 0 ? (g.MeasureString(rt, romFnt, 2000, mSf).Width + romGap) : 0f;
                }
                else
                {
                    wc.WordRomWidth[w] = 0f;
                }
            }

            List<int> curRow = new List<int>();
            float curW = 0f;
            int idx = 0;
            while (idx < words.Count)
            {
                int grpEnd = idx;
                float grpW = Math.Max(wc.WordTextWidth[idx], wc.WordRomWidth[idx]);
                while (grpEnd + 1 < words.Count)
                {
                    string curTok = words[grpEnd].Text ?? "";
                    string nextTok = words[grpEnd + 1].Text ?? "";
                    if (curTok.Length > 0 && char.IsWhiteSpace(curTok[curTok.Length - 1])) break;
                    if (nextTok.Length > 0 && char.IsWhiteSpace(nextTok[0])) break;
                    grpEnd++;
                    grpW += Math.Max(wc.WordTextWidth[grpEnd], wc.WordRomWidth[grpEnd]);
                }

                if (curRow.Count > 0 && curW + grpW > safeBoxW && grpW <= safeBoxW)
                {
                    wc.RowWordIndices.Add(curRow);
                    curRow = new List<int>();
                    curW = 0f;
                }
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
                    float rx = 0f;
                    for (int k = 0; k < rIdxs.Count; k++)
                    {
                        int wi = rIdxs[k];
                        float slotW = Math.Max(wc.WordTextWidth[wi], wc.WordRomWidth[wi]);
                        wc.WordRow[wi] = r;
                        wc.WordStartX[wi] = rx;
                        wc.WordEndX[wi] = rx + slotW;
                        wc.WordIsLastOnRow[wi] = (k == rIdxs.Count - 1);
                        rx += slotW;
                    }
                    wc.RowWidths.Add(rx);
                }
                else
                {
                    float rowW = rowStr.Length > 0 ? g.MeasureString(rowStr, fnt, 2000, mSf).Width : 0f;
                    wc.RowWidths.Add(rowW);
                    for (int k = 0; k < rIdxs.Count; k++)
                    {
                        int wi = rIdxs[k];
                        int sIdx = Math.Max(0, Math.Min(rowStr.Length, cStart[k]));
                        int eIdx = Math.Max(sIdx, Math.Min(rowStr.Length, cEnd[k]));
                        wc.WordRow[wi] = r;
                        wc.WordStartX[wi] = sIdx > 0 ? g.MeasureString(rowStr.Substring(0, sIdx), fnt, 2000, mSf).Width : 0f;
                        wc.WordEndX[wi] = eIdx > 0 ? g.MeasureString(rowStr.Substring(0, eIdx), fnt, 2000, mSf).Width : 0f;
                        wc.WordIsLastOnRow[wi] = (k == rIdxs.Count - 1);
                    }
                }
            }
            _islandWordCache[line] = wc;
            return wc;
        }
    }
}
