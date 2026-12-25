using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// ===============================================================
//  Direct2D + DirectWrite GPU Lyrics Renderer for PlayerView
// ===============================================================
partial class PlayerView
{
    static Color ScaleAlphaColor(Color baseCol, int alphaByte, float layerFade)
    {
        int a = Math.Max(1, Math.Min(255, (int)Math.Round(alphaByte * layerFade)));
        return Color.FromArgb(a, baseCol.R, baseCol.G, baseCol.B);
    }

    static bool HasAnyTopOrBotFadePixels(
        int top, int bottom, int topFadeH, int botFadeH,
        float itemTop, float itemBot, ref bool anyTop, ref bool anyBot)
    {
        if (itemTop < top + topFadeH) anyTop = true;
        if (itemBot > bottom - botFadeH) anyBot = true;
        return anyTop && anyBot;
    }

    void DrawIntervalRingGpu(
        Direct2DPresenter gpu, float rx, float ry, float ringSz,
        double iProg, double phaseSec, int ringA, Color lyricInk, bool darkBackdrop)
    {
        int bmpSz = Math.Max(24, (int)Math.Ceiling(ringSz) + 6);
        if (intervalRingBmp == null || intervalRingBmp.Width != bmpSz || intervalRingBmp.Height != bmpSz)
        {
            if (intervalRingBmp != null) intervalRingBmp.Dispose();
            intervalRingBmp = new Bitmap(bmpSz, bmpSz, PixelFormat.Format32bppPArgb);
        }
        Color ringActive = darkBackdrop
            ? Color.FromArgb(ringA, Util.Lerp(lyricInk, Color.White, 0.55))
            : Color.FromArgb(ringA, lyricInk);
        Color ringTrack = Color.FromArgb(Math.Max(1, (int)Math.Round(ringA * 0.36f)), lyricInk);
        using (Graphics rg = Graphics.FromImage(intervalRingBmp))
        {
            rg.Clear(Color.Transparent);
            rg.SmoothingMode = SmoothingMode.AntiAlias;
            float strokeW = Dimensions.DpF(4.0f) * Math.Min(1f, ringSz / Math.Max(1f, Dimensions.DpF(34f)));
            M3ProgressIndicators.DrawCircularWavy(rg, new RectangleF(3f, 3f, ringSz, ringSz), iProg, phaseSec, ringActive, ringTrack, strokeW, 7);
        }
        intervalRingGen++;
        string ringKey = "ring|" + bmpSz + "|" + intervalRingGen;
        if (gpu.SyncTexture(Direct2DPresenter.SlotLyrics, intervalRingBmp, ringKey, intervalRingGen, false))
            gpu.DrawTexture(Direct2DPresenter.SlotLyrics, new RectangleF(rx - 3f, ry - 3f, bmpSz, bmpSz), 1f);
    }

    void DrawWordSyncedLineDirect2D(
        Direct2DPresenter gpu, LyricLine line, Font fnt, RectangleF box, int alignMode,
        double nowAdj, Color txtCol, Color accCol, bool isActiveLine, int lineAlphaByte, float layerFade)
    {
        List<LyricWord> words = line.Words;
        if (words == null || words.Count == 0) return;

        Font romFnt = GetLyricRomFont();
        WordLineLayoutCache wc = EnsureWordLayoutCache(null, line, fnt, romFnt, box.Width, ShowRomanization, true);
        if (wc == null) return;

        int style = Theme.LyricsAnimationStyle; // 0=Simple, 1=None
        int litAlpha = Math.Max(20, Math.Min(255, (int)Math.Round(lineAlphaByte * layerFade)));
        int dimAlpha = Math.Min((int)Math.Round(105f * layerFade), litAlpha);
        int romLitAlpha = Math.Max(20, (int)Math.Round(litAlpha * 0.90f));
        Color dimWordCol = Color.FromArgb(Math.Max(1, dimAlpha), txtCol.R, txtCol.G, txtCol.B);
        Color fullWordCol = Color.FromArgb(Math.Max(1, litAlpha), txtCol.R, txtCol.G, txtCol.B);

        int rowCount = wc.RowTexts.Count;
        if (!isActiveLine || style == 1)
        {
            Color flatRomCol = Color.FromArgb(Math.Max(1, romLitAlpha), fullWordCol);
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
                    for (int s = 0; s < spans.Count; s++)
                    {
                        RubySpan sp = spans[s];
                        if (!string.IsNullOrEmpty(sp.MainText))
                        {
                            IntPtr ml = Direct2DTextRenderer.GetOrCreateLayout(sp.MainText, fnt, 2000f, 200f, 0, true);
                            if (ml != IntPtr.Zero) gpu.DrawTextLayoutSolid(rowX + sp.MainX, ry, ml, fullWordCol);
                        }
                        if (!string.IsNullOrEmpty(sp.RomText))
                        {
                            IntPtr rl = Direct2DTextRenderer.GetOrCreateLayout(sp.RomText, romFnt, 2000f, 200f, 0, true);
                            if (rl != IntPtr.Zero) gpu.DrawTextLayoutSolid(rowX + sp.RomX, ry + wc.MainRowH - 1f, rl, flatRomCol);
                        }
                    }
                }
                else
                {
                    string rowText = wc.RowTexts[r];
                    if (rowText.Length == 0) continue;
                    IntPtr rowLay = Direct2DTextRenderer.GetOrCreateLayout(rowText, fnt, 2000f, 200f, 0, true);
                    if (rowLay != IntPtr.Zero) gpu.DrawTextLayoutSolid(rowX, ry, rowLay, fullWordCol);
                }
            }
            return;
        }

        float fontH = MeasureFontLineHeight(null, fnt, true);
        float gradMult = 1.35f;
        float gradientWidth = Math.Max(14f, fontH * gradMult);
        float halfGrad = gradientWidth * 0.5f;

        int activeRow, activeWordIdx;
        float localWiperX, activeWordProg, rowLiftOffset;
        bool isLastOnRow;
        ComputeWordTimingState(wc, words, fontH, style, nowAdj,
            out activeRow, out activeWordIdx, out localWiperX, out isLastOnRow, out activeWordProg, out rowLiftOffset);

        Color fullRomCol = Color.FromArgb(Math.Max(1, romLitAlpha), fullWordCol);
        Color dimRomCol = Color.FromArgb(Math.Max(1, Math.Min((int)Math.Round(92f * layerFade), romLitAlpha)), txtCol.R, txtCol.G, txtCol.B);
        float romFontH = MeasureFontLineHeight(null, romFnt, true);
        float romGradW = Math.Max(16f, romFontH * gradMult * 1.25f);
        float romHalfGrad = romGradW * 0.5f;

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
                        IntPtr ml = Direct2DTextRenderer.GetOrCreateLayout(sp.MainText, fnt, 2000f, 200f, 0, true);
                        if (ml != IntPtr.Zero)
                        {
                            float g0m = mx + (mBandStart - spanMainLoc);
                            float g1m = mx + (mBandEnd - spanMainLoc);
                            if (g1m <= mx) gpu.DrawTextLayoutSolid(mx, ry, ml, dimWordCol);
                            else if (g0m >= mx + smw) gpu.DrawTextLayoutSolid(mx, ry, ml, fullWordCol);
                            else gpu.DrawTextLayoutHorizontalWipe(mx, ry, ml, g0m, g1m, fullWordCol, dimWordCol);
                        }
                    }
                    if (sp.RomText.Length > 0)
                    {
                        float rx = rowX + sp.RomX;
                        float rry = ry + wc.MainRowH - 1f;
                        float srw = Math.Max(1f, sp.RomW);
                        IntPtr rl = Direct2DTextRenderer.GetOrCreateLayout(sp.RomText, romFnt, 2000f, 200f, 0, true);
                        if (rl != IntPtr.Zero)
                        {
                            float g0r = rx + (rBandStart - spanRomLoc);
                            float g1r = rx + (rBandEnd - spanRomLoc);
                            if (g1r <= rx) gpu.DrawTextLayoutSolid(rx, rry, rl, dimRomCol);
                            else if (g0r >= rx + srw) gpu.DrawTextLayoutSolid(rx, rry, rl, fullRomCol);
                            else gpu.DrawTextLayoutHorizontalWipe(rx, rry, rl, g0r, g1r, fullRomCol, dimRomCol);
                        }
                    }
                    spanMainLoc += smw;
                    spanRomLoc += sp.RomW;
                }
                continue;
            }

            IntPtr lineLay = Direct2DTextRenderer.GetOrCreateLayout(rowText, fnt, 2000f, 200f, 0, true);
            if (lineLay == IntPtr.Zero) continue;

            if (r < activeRow)
            {
                gpu.DrawTextLayoutSolid(rowX, ry, lineLay, fullWordCol);
            }
            else if (r > activeRow)
            {
                gpu.DrawTextLayoutSolid(rowX, ry, lineLay, dimWordCol);
            }
            else
            {
                float rawX = Math.Max(0f, Math.Min(rowW, localWiperX));
                if (rawX <= 0.001f)
                {
                    gpu.DrawTextLayoutSolid(rowX, ry, lineLay, dimWordCol);
                }
                else if (rawX >= rowW - 0.001f && (!isLastOnRow || activeWordProg >= 0.999f))
                {
                    gpu.DrawTextLayoutSolid(rowX, ry, lineLay, fullWordCol);
                }
                else
                {
                    float uRow = rowW > 1f ? (rawX / rowW) : 0f;
                    float center = rawX + halfGrad * (2f * uRow - 1f);
                    gpu.DrawTextLayoutHorizontalWipe(rowX, ry, lineLay, rowX + center - halfGrad, rowX + center + halfGrad, fullWordCol, dimWordCol);
                }
            }
        }
    }

    bool TryDrawLyricsDirect2D(Direct2DPresenter gpu, float lyrAlpha)
    {
        if (gpu == null || !gpu.CanRenderText || !Direct2DTextRenderer.IsAvailable ||
            lyricRect.Width <= 4 || lyricRect.Height <= 4 || Lines.Count == 0 || lyrAlpha <= 0.005f)
            return false;

        LayoutLines(null, true);

        Color acc = AccentCol();
        Color muted = MutedCol();
        bool darkBackdrop = UsesDarkPlayerBackdrop() || !Theme.LightMode;
        Color lyricInk = darkBackdrop ? Util.Lerp(acc, Color.White, 0.72) : Util.Lerp(acc, Color.Black, 0.55);

        Font mainFont = GetLyricMainFont();
        Font bgFont = GetLyricBgFont();
        Font romFont = GetLyricRomFont();
        Font transFont = GetLyricTransFont();
        double nowAdj = SmoothPos() + (LyricsOffsetMs / 1000.0);
        double phaseSec = clock.Elapsed.TotalSeconds;

        int gAfter;
        double gStart, gEnd, gNext;
        bool inIntervalGap = TryGetActiveIntervalGap(nowAdj, out gAfter, out gStart, out gEnd, out gNext);
        int topFadeH = Math.Max(Dimensions.Dp(20), Math.Min(Dimensions.Dp(88), lyricRect.Height / 5));
        int botFadeH = Math.Max(Dimensions.Dp(20), Math.Min(Dimensions.Dp(64), lyricRect.Height / 7));

        bool anyTopFadePx = false;
        bool anyBotFadePx = false;
        bool hasRing = selectedLyricLines.Count == 0 && inIntervalGap && gapAnimOpen > 0.04f;
        float ringSz = 0f, rxRing = 0f, ryRing = 0f;
        int ringA = 0;
        double ringProg = 0.0;
        if (hasRing)
        {
            ringProg = Math.Max(0.0, Math.Min(1.0, (nowAdj - gStart) / Math.Max(0.2, gEnd - gStart)));
            float fadeIn = (float)Math.Max(0.0, Math.Min(1.0, (nowAdj - gStart) / 0.25));
            float popScale = nowAdj >= gEnd
                ? Util.ComputeIntervalPopScale(0.90 + 0.10 * Math.Max(0.0, Math.Min(1.0, (nowAdj - gEnd) / Math.Max(0.15, gNext - gEnd))))
                : fadeIn;
            if (popScale > 0.04f)
            {
                ringSz = Dimensions.DpF(34f) * popScale;
                rxRing = lyricRect.X + (lyricRect.Width - ringSz) * 0.5f;
                float gapTopY, gapBotY;
                GetIntervalGapBounds(gAfter, lyricRect.Y + 8f - scrollY - userOffset, out gapTopY, out gapBotY);
                ryRing = (gapTopY + gapBotY - ringSz) * 0.5f;
                ringA = Math.Max(1, Math.Min(255, (int)Math.Round(255f * fadeIn * Math.Min(1f, gapAnimOpen * 1.4f))));
                if (ryRing + ringSz > lyricRect.Y - 4f && ryRing < lyricRect.Bottom + 4f)
                    HasAnyTopOrBotFadePixels(lyricRect.Y, lyricRect.Bottom, topFadeH, botFadeH, ryRing, ryRing + ringSz, ref anyTopFadePx, ref anyBotFadePx);
                else
                    hasRing = false;
            }
            else hasRing = false;
        }

        for (int i = 0; i < Lines.Count; i++)
        {
            float stagger = (i < lineStaggerY.Length) ? lineStaggerY[i] : 0f;
            float y = LineY(i) + stagger;
            if (hs[i] <= 0.5f || y + hs[i] < lyricRect.Y - 8 || y > lyricRect.Bottom + 8) continue;
            if (HasAnyTopOrBotFadePixels(lyricRect.Y, lyricRect.Bottom, topFadeH, botFadeH, y, y + hs[i], ref anyTopFadePx, ref anyBotFadePx))
                break;
        }

        float footY = 0f;
        bool hasFooter = !string.IsNullOrEmpty(Status) && !IsLyricsLoading() && Lines.Count > 0;
        if (hasFooter)
        {
            footY = LineY(Lines.Count - 1) + hs[Lines.Count - 1] + 10f;
            if (footY < lyricRect.Bottom)
                HasAnyTopOrBotFadePixels(lyricRect.Y, lyricRect.Bottom, topFadeH, botFadeH, footY, footY + 20f, ref anyTopFadePx, ref anyBotFadePx);
            else
                hasFooter = false;
        }

        lyricHasTopFade = anyTopFadePx;
        lyricHasBotFade = anyBotFadePx;

        bool pushedClip = gpu.PushClip(lyricRect);
        bool pushedFade = (anyTopFadePx || anyBotFadePx) &&
            gpu.BeginVerticalFadeLayer(lyricRect, lyrAlpha, anyTopFadePx ? topFadeH : 0f, anyBotFadePx ? botFadeH : 0f);
        float effAlphaScale = pushedFade ? 1f : lyrAlpha;

        try
        {
            if (hasRing)
            {
                int scaledRingA = Math.Max(1, Math.Min(255, (int)Math.Round(ringA * effAlphaScale)));
                DrawIntervalRingGpu(gpu, rxRing, ryRing, ringSz, ringProg, phaseSec, scaledRingA, lyricInk, darkBackdrop);
            }

            for (int i = 0; i < Lines.Count; i++)
            {
                if (string.IsNullOrEmpty(Lines[i].Text)) continue;
                float stagger = (i < lineStaggerY.Length) ? lineStaggerY[i] : 0f;
                float y = LineY(i) + stagger;
                if (hs[i] <= 0.5f || y + hs[i] < lyricRect.Y - 8 || y > lyricRect.Bottom + 8) continue;

                int bx, bw;
                int alignMode = GetLineHorizontalBounds(i, out bx, out bw);
                bool isActive = Synced && !inIntervalGap && i == cur;
                bool isSel = selectedLyricLines.Contains(i);

                if (isSel)
                {
                    float selInset = Dimensions.DpF(6f);
                    RectangleF selPill = new RectangleF(lyricRect.X + selInset, y - Dimensions.DpF(4f), lyricRect.Width - selInset * 2f, hs[i] - Dimensions.DpF(6f));
                    gpu.FillRoundedSolid(selPill, Dimensions.DpF(12f), ScaleAlphaColor(acc, 38, effAlphaScale));
                }

                float animScale = (i < lineScaleAnim.Length && lineScaleAnim[i] > 0.1f) ? lineScaleAnim[i] : ((!Synced || isActive) ? 1.0f : 0.93f);
                float animAlpha = (i < lineAlphaAnim.Length && lineAlphaAnim[i] > 0.01f) ? lineAlphaAnim[i] : ((!Synced || isActive) ? 1.0f : 0.35f);
                float lineLift = 0f;
                int alphaByte = isSel ? 245 : Math.Max(35, Math.Min(255, (int)Math.Round(255f * animAlpha)));
                Color lineCol = ScaleAlphaColor(lyricInk, alphaByte, effAlphaScale);

                float pivotX = alignMode == 1 ? (bx + bw * 0.5f) : (alignMode == 2 ? (bx + bw) : bx);
                float pivotY = y + lineLift + th[i] * 0.5f;
                bool scaled = Math.Abs(animScale - 1.0f) > 0.003f && !isSel;
                if (scaled) gpu.SetScaleTransform(animScale, pivotX, pivotY);
                try
                {
                    RectangleF textRf = new RectangleF(bx, y + lineLift, bw, th[i] + 8f);
                    if (Lines[i].Words != null && Lines[i].Words.Count > 0)
                    {
                        bool isFinishing = !isActive && !isSel && i == exitWordLineIdx && DateTime.Now < exitWordUntil;
                        double lineNowAdj = nowAdj;
                        if (isFinishing)
                        {
                            double remMs = (exitWordUntil - DateTime.Now).TotalMilliseconds;
                            double frac = Math.Max(0.0, Math.Min(1.0, 1.0 - remMs / 250.0));
                            double targetEndT = Lines[i].Words[Lines[i].Words.Count - 1].EndT + 0.08;
                            lineNowAdj = exitWordStartAdj + Math.Max(0.0, targetEndT - exitWordStartAdj) * frac;
                        }
                        DrawWordSyncedLineDirect2D(gpu, Lines[i], mainFont, textRf, alignMode, lineNowAdj, lyricInk, acc, (isActive || isFinishing) && !isSel, alphaByte, effAlphaScale);
                    }
                    else
                    {
                        IntPtr mainLay = Direct2DTextRenderer.GetOrCreateLayout(Lines[i].Text, mainFont, Math.Max(50f, bw), th[i] + 24f, alignMode, false);
                        if (mainLay != IntPtr.Zero)
                            gpu.DrawTextLayoutSolid(bx, y + lineLift, mainLay, lineCol);
                    }

                    float subY = y + lineLift + th[i] + Dimensions.DpF(4f);
                    if (!string.IsNullOrEmpty(Lines[i].BackgroundText) && bh[i] > 0f && (isActive || selectedLyricLines.Count > 0))
                    {
                        int bgA = isSel ? 215 : Math.Max(30, Math.Min(210, (int)Math.Round(190f * animAlpha)));
                        IntPtr bgLay = Direct2DTextRenderer.GetOrCreateLayout(Lines[i].BackgroundText, bgFont, Math.Max(50f, bw), bh[i] + 12f, alignMode, false);
                        if (bgLay != IntPtr.Zero)
                            gpu.DrawTextLayoutSolid(bx, subY, bgLay, ScaleAlphaColor(lyricInk, bgA, effAlphaScale));
                        subY += bh[i];
                    }
                    if (RomVisible(i))
                    {
                        int romA = isSel ? 235 : Math.Max(48, Math.Min(240, (int)Math.Round(240f * animAlpha)));
                        IntPtr romLay = Direct2DTextRenderer.GetOrCreateLayout(Lines[i].Rom, romFont, Math.Max(50f, bw), rh[i] + 12f, alignMode, false);
                        if (romLay != IntPtr.Zero)
                            gpu.DrawTextLayoutSolid(bx, subY, romLay, ScaleAlphaColor(lyricInk, romA, effAlphaScale));
                        subY += rh[i];
                    }
                    if (TransVisible(i))
                    {
                        int trA = isSel ? 200 : Math.Max(60, Math.Min(190, (int)Math.Round(185f * animAlpha)));
                        IntPtr trLay = Direct2DTextRenderer.GetOrCreateLayout(Lines[i].Trans, transFont, Math.Max(50f, bw), Math.Max(20f, hs[i] - (subY - y) + 12f), alignMode, false);
                        if (trLay != IntPtr.Zero)
                            gpu.DrawTextLayoutSolid(bx, subY, trLay, ScaleAlphaColor(lyricInk, trA, effAlphaScale));
                    }
                }
                finally
                {
                    if (scaled) gpu.ResetTransform();
                }
            }

            if (hasFooter)
            {
                string provLbl = Status.IndexOf("Lyrics", StringComparison.OrdinalIgnoreCase) >= 0 || Status.Length <= 18
                    ? ("Lyrics provided by " + Status) : Status;
                IntPtr footLay = Direct2DTextRenderer.GetOrCreateLayout(provLbl, LyProviderFont, Math.Max(40f, lyricRect.Width - 28f), 28f, Theme.LyricsTextPosition == 0 ? 0 : 1, false);
                if (footLay != IntPtr.Zero)
                    gpu.DrawTextLayoutSolid(lyricRect.X + 14f, footY, footLay, ScaleAlphaColor(muted, 125, effAlphaScale));
            }
        }
        finally
        {
            if (pushedFade) gpu.EndVerticalFadeLayer();
            if (pushedClip) gpu.PopClip();
        }
        return true;
    }
}
