using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

// 1:1 port of ui/components/lyrics/LyricsView.kt
partial class PlayerView
{
    float GapSlotHeight()
    {
        return Dimensions.DpF(60f);
    }

    float GapShiftForLine(int lineIdx)
    {
        return (gapAnimOpen > 0.002f && gapAnimAfterIdx >= -1 && lineIdx > gapAnimAfterIdx)
            ? (GapSlotHeight() * gapAnimOpen)
            : 0f;
    }

    bool TryGetActiveIntervalGap(double nowAdj, out int gapAfterLineIdx, out double gapStartT, out double gapEndT, out double nextVocalT)
    {
        gapAfterLineIdx = -2;
        gapStartT = 0.0;
        gapEndT = 0.0;
        nextVocalT = 0.0;
        if (!Synced || Lines == null || Lines.Count == 0) return false;

        if (!string.IsNullOrEmpty(Lines[0].Text) && Lines[0].T >= 3.0 && nowAdj >= 0.0 && nowAdj < Lines[0].T)
        {
            gapAfterLineIdx = -1;
            gapStartT = 0.0;
            nextVocalT = Lines[0].T;
            gapEndT = nextVocalT > 2.0 ? nextVocalT - 0.8 : nextVocalT;
            return true;
        }

        if (cur >= 0 && cur < Lines.Count)
        {
            if (string.IsNullOrEmpty(Lines[cur].Text))
            {
                for (int j = cur + 1; j < Lines.Count; j++)
                {
                    if (!string.IsNullOrEmpty(Lines[j].Text))
                    {
                        double span = Lines[j].T - Lines[cur].T;
                        if (span >= 4.0 && nowAdj >= Lines[cur].T && nowAdj < Lines[j].T)
                        {
                            gapAfterLineIdx = cur - 1;
                            gapStartT = Lines[cur].T;
                            nextVocalT = Lines[j].T;
                            gapEndT = nextVocalT > gapStartT + 1.2 ? nextVocalT - 0.8 : nextVocalT;
                            return true;
                        }
                        break;
                    }
                }
            }
            else
            {
                double endT = Lines[cur].EndT > Lines[cur].T ? Lines[cur].EndT : Lines[cur].T;
                for (int j = cur + 1; j < Lines.Count; j++)
                {
                    if (!string.IsNullOrEmpty(Lines[j].Text))
                    {
                        double span = Lines[j].T - endT;
                        if (span >= 4.0 && nowAdj >= endT + 0.31 && nowAdj < Lines[j].T)
                        {
                            gapAfterLineIdx = cur;
                            gapStartT = endT + 0.31;
                            nextVocalT = Lines[j].T;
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

    void GetIntervalGapBounds(int afterIdx, float baseOffsetY, out float gapTopY, out float gapBotY)
    {
        float slotH = GapSlotHeight() * gapAnimOpen;
        int prevV = afterIdx;
        while (prevV >= 0 && prevV < Lines.Count && string.IsNullOrEmpty(Lines[prevV].Text)) prevV--;
        if (prevV >= 0 && prevV < ts.Length)
        {
            float prevContentH = th[prevV] + rh[prevV] + bh[prevV];
            if (prevContentH <= 1f) prevContentH = hs[prevV];
            gapTopY = baseOffsetY + ts[prevV] + prevContentH;
            gapBotY = baseOffsetY + ts[prevV] + hs[prevV] + slotH;
        }
        else
        {
            gapTopY = baseOffsetY;
            gapBotY = baseOffsetY + slotH;
        }
    }

    float Target()
    {
        if (!Synced) return 0f;
        float boxH = Math.Max(140f, lyricRect.Height);
        if (gapAnimOpen > 0.1f && gapAnimAfterIdx >= -1 && ts.Length == Lines.Count)
        {
            float slotTop, slotBot;
            GetIntervalGapBounds(gapAnimAfterIdx, 0f, out slotTop, out slotBot);
            float slotCenter = (slotTop + slotBot) * 0.5f;
            return slotCenter - boxH * 0.46f;
        }
        if (cur < 0 || cur >= ts.Length)
            return -(boxH * 0.25f);
        float contentH = th[cur] + rh[cur] + bh[cur];
        if (contentH <= 1f) contentH = hs[cur];
        return ts[cur] + GapShiftForLine(cur) + contentH * 0.5f - boxH * 0.48f;
    }

    float LineY(int i)
    {
        if (Synced) return lyricRect.Y + 8f + ts[i] + GapShiftForLine(i) - scrollY - userOffset;
        return lyricRect.Y + 12f + ts[i] - userOffset;
    }

    bool IsLyricsLoading()
    {
        return Lines.Count == 0 && !string.IsNullOrEmpty(Status) &&
               (Status.IndexOf("Looking", StringComparison.OrdinalIgnoreCase) >= 0 ||
                Status.IndexOf("Loading", StringComparison.OrdinalIgnoreCase) >= 0 ||
                Status.IndexOf("Searching", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    double SmoothPos()
    {
        if (!IsPlaying || draggingSeek) return pos;
        double delta = clock.Elapsed.TotalSeconds - smoothPosLastClockSec;
        if (delta < 0) delta = 0;
        if (delta > 0.35) delta = 0.35;
        return smoothPos + delta * Math.Max(0.25, MpvPlayer.PlaybackSpeed);
    }

    bool HasActiveWordSyncedLine()
    {
        if (!Synced || cur < 0 || cur >= Lines.Count) return false;
        List<LyricWord> ws = Lines[cur].Words;
        return ws != null && ws.Count > 0;
    }

    bool HasActiveIntervalRing()
    {
        if (!Synced || Lines == null || Lines.Count == 0) return false;
        int ga;
        double gs, ge, gn;
        return TryGetActiveIntervalGap(SmoothPos() + (LyricsOffsetMs / 1000.0), out ga, out gs, out ge, out gn) || gapAnimOpen > 0.005f;
    }

    bool HasRubyRom(int i)
    {
        return ShowRomanization && i >= 0 && i < Lines.Count && Lines[i].HasWordRom();
    }
    bool RomVisible(int i) { return ShowRomanization && !HasRubyRom(i) && !string.IsNullOrEmpty(Lines[i].Rom); }
    bool TransVisible(int i) { return IntegrationsService.TranslateLyricsEnabled && !string.IsNullOrEmpty(Lines[i].Trans); }

    int GetLineHorizontalBounds(int idx, out int boxX, out int boxW)
    {
        int inset = Dimensions.Dp(12);
        int baseX = lyricRect.X + inset;
        int baseW = Math.Max(60, lyricRect.Width - inset * 2);
        if (Theme.LyricsFollowSinger && hasMultiSinger && idx >= 0 && idx < Lines.Count)
        {
            string ag = Lines[idx].Agent;
            int sidePad = (int)Math.Round(baseW * 0.10f);
            if (string.Equals(ag, "v2", StringComparison.OrdinalIgnoreCase))
            {
                boxX = baseX + sidePad;
                boxW = Math.Max(50, baseW - sidePad);
                return 2; // Right
            }
            if (string.Equals(ag, "v1000", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ag, "v3", StringComparison.OrdinalIgnoreCase))
            {
                int centerPad = (int)Math.Round(baseW * 0.05f);
                boxX = baseX + centerPad;
                boxW = Math.Max(50, baseW - centerPad * 2);
                return 1; // Center
            }
            boxX = baseX;
            boxW = Math.Max(50, baseW - sidePad);
            return 0; // Left
        }
        boxX = baseX;
        boxW = baseW;
        return Theme.LyricsTextPosition == 0 ? 0 : 1;
    }

    void LayoutLines(Graphics g)
    {
        LayoutLines(g, false);
    }

    void LayoutLines(Graphics g, bool useDirectWrite)
    {
        int txtSzIdx = Math.Max(0, Math.Min(2, Theme.LyricsTextSize));
        if (laidW == lyricRect.Width && laidVer == ver && laidTextSize == txtSzIdx && laidWithDirectWrite == useDirectWrite) return;
        if (laidTextSize != txtSzIdx)
        {
            wordLayoutCache.Clear();
            laidTextSize = txtSzIdx;
        }
        laidW = lyricRect.Width;
        laidVer = ver;
        laidWithDirectWrite = useDirectWrite;
        Font mainFont = GetLyricMainFont();
        Font bgFont = GetLyricBgFont();
        Font romFont = GetLyricRomFont();
        Font transFont = GetLyricTransFont();
        int n = Lines.Count;
        hs = new float[n];
        ts = new float[n];
        th = new float[n];
        rh = new float[n];
        bh = new float[n];
        float y = 0f;
        float linePad = Dimensions.DpF(24f);
        float subPad = Dimensions.DpF(2.5f);
        for (int i = 0; i < n; i++)
        {
            int bx, bw;
            GetLineHorizontalBounds(i, out bx, out bw);
            string txt = Lines[i].Text ?? "";
            if (txt.Length == 0)
            {
                th[i] = 0f;
                bh[i] = 0f;
                rh[i] = 0f;
                hs[i] = 0f;
                ts[i] = y;
                continue;
            }

            float mainH = MeasureWrappedBlockHeight(g, txt, mainFont, bw, useDirectWrite);
            bool ruby = HasRubyRom(i);
            if (Lines[i].Words != null && Lines[i].Words.Count > 0)
            {
                WordLineLayoutCache wc = EnsureWordLayoutCache(g, Lines[i], mainFont, romFont, Math.Max(50, bw), ShowRomanization, useDirectWrite);
                if (wc != null && wc.RowTexts != null && wc.RowTexts.Count > 0)
                    mainH = Math.Max(mainH, wc.RowTexts.Count * wc.LineH);
            }
            th[i] = mainH;
            float h = mainH + linePad;
            if (!string.IsNullOrEmpty(Lines[i].BackgroundText))
            {
                float bHeight = MeasureWrappedBlockHeight(g, Lines[i].BackgroundText, bgFont, bw, useDirectWrite) + subPad;
                bh[i] = bHeight;
                h += bHeight;
            }
            else bh[i] = 0f;
            if (RomVisible(i))
            {
                float rHeight = MeasureWrappedBlockHeight(g, Lines[i].Rom, romFont, bw, useDirectWrite) + subPad;
                rh[i] = rHeight;
                h += rHeight;
            }
            else rh[i] = 0f;
            if (TransVisible(i))
                h += MeasureWrappedBlockHeight(g, Lines[i].Trans, transFont, bw, useDirectWrite) + subPad;

            hs[i] = h;
            ts[i] = y;
            y += h;
        }
        totalH = y;
    }

    void PremeasureLyrics()
    {
        if (Lines == null || Lines.Count == 0 || Width <= 60 || IsWideLayout()) return;
        int colW = Math.Max(Dimensions.Dp(268), Math.Min(Dimensions.Dp(396), Width - Dimensions.Dp(48)));
        int padX = (Width - colW) / 2;
        int targetW = Math.Min(Width - 12, colW + 16);
        int txtSzIdx = Math.Max(0, Math.Min(2, Theme.LyricsTextSize));
        bool useDw = Direct2DEngine.IsActive && Direct2DTextRenderer.IsAvailable;
        if (laidW == targetW && laidVer == ver && laidTextSize == txtSzIdx && laidWithDirectWrite == useDw) return;

        Rectangle savedRect = lyricRect;
        bool restoreRect = lyricRect.Width != targetW;
        if (restoreRect)
            lyricRect = new Rectangle(Math.Max(6, padX - 8), Dimensions.Dp(14), targetW, Math.Max(120, Height / 2));
        try
        {
            if (useDw)
            {
                LayoutLines(null, true);
            }
            else
            {
                using (Bitmap tmp = new Bitmap(1, 1, PixelFormat.Format32bppPArgb))
                using (Graphics mg = Graphics.FromImage(tmp))
                    LayoutLines(mg, false);
            }
        }
        catch { }
        finally
        {
            if (restoreRect) lyricRect = savedRect;
        }
    }

    void ApplyVerticalAlphaFade(Bitmap bmp, int topFadeH, int botFadeH, bool fadeTop, bool fadeBot)
    {
        if (bmp == null || (!fadeTop && !fadeBot)) return;
        int w = bmp.Width, h = bmp.Height;
        if (w <= 0 || h <= 0 || (topFadeH <= 0 && botFadeH <= 0)) return;

        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            int stride = bd.Stride;
            if (stride != w * 4) return;
            if (fadeTop && topFadeH > 0)
            {
                int topRows = Math.Min(h, topFadeH);
                int topInts = w * topRows;
                if (lyricMaskBuf == null || lyricMaskBuf.Length < topInts)
                    lyricMaskBuf = new int[topInts];
                Marshal.Copy(bd.Scan0, lyricMaskBuf, 0, topInts);
                for (int y = 0; y < topRows; y++)
                {
                    float t = Math.Max(0f, Math.Min(1f, (y + 0.5f) / topFadeH));
                    float fy = t * t * (3f - 2f * t);
                    int scale = Math.Max(0, Math.Min(256, (int)(fy * 256f + 0.5f)));
                    int rowOff = y * w;
                    int endOff = rowOff + w;
                    if (scale == 0) { Array.Clear(lyricMaskBuf, rowOff, w); continue; }
                    for (int idx = rowOff; idx < endOff; idx++)
                    {
                        int px = lyricMaskBuf[idx];
                        if (px == 0) continue;
                        int a = (((px >> 24) & 0xFF) * scale) >> 8;
                        int r = (((px >> 16) & 0xFF) * scale) >> 8;
                        int g = (((px >> 8) & 0xFF) * scale) >> 8;
                        int b = ((px & 0xFF) * scale) >> 8;
                        lyricMaskBuf[idx] = (a << 24) | (r << 16) | (g << 8) | b;
                    }
                }
                Marshal.Copy(lyricMaskBuf, 0, bd.Scan0, topInts);
            }
            if (fadeBot && botFadeH > 0)
            {
                int startY = Math.Max(0, h - botFadeH);
                int botRows = h - startY;
                int botInts = w * botRows;
                if (lyricMaskBuf == null || lyricMaskBuf.Length < botInts)
                    lyricMaskBuf = new int[botInts];
                IntPtr botPtr = new IntPtr(bd.Scan0.ToInt64() + (long)startY * stride);
                Marshal.Copy(botPtr, lyricMaskBuf, 0, botInts);
                for (int y = startY; y < h; y++)
                {
                    float t = Math.Max(0f, Math.Min(1f, (h - y - 0.5f) / botFadeH));
                    float fy = t * t * (3f - 2f * t);
                    int scale = Math.Max(0, Math.Min(256, (int)(fy * 256f + 0.5f)));
                    int rowOff = (y - startY) * w;
                    int endOff = rowOff + w;
                    if (scale == 0) { Array.Clear(lyricMaskBuf, rowOff, w); continue; }
                    for (int idx = rowOff; idx < endOff; idx++)
                    {
                        int px = lyricMaskBuf[idx];
                        if (px == 0) continue;
                        int a = (((px >> 24) & 0xFF) * scale) >> 8;
                        int r = (((px >> 16) & 0xFF) * scale) >> 8;
                        int g = (((px >> 8) & 0xFF) * scale) >> 8;
                        int b = ((px & 0xFF) * scale) >> 8;
                        lyricMaskBuf[idx] = (a << 24) | (r << 16) | (g << 8) | b;
                    }
                }
                Marshal.Copy(lyricMaskBuf, 0, botPtr, botInts);
            }
        }
        finally
        {
            bmp.UnlockBits(bd);
        }
    }

    bool EnsureLyricsLayerReady(Graphics measureG, bool buildHbm)
    {
        if (lyricRect.Width <= 4 || lyricRect.Height <= 4 || Lines.Count == 0) return false;
        Color acc = AccentCol();
        Color muted = MutedCol();
        Color lyricInk = UsesDarkPlayerBackdrop() || !Theme.LightMode
            ? Util.Lerp(acc, Color.White, 0.72)
            : Util.Lerp(acc, Color.Black, 0.55);

        if (lyricLayer == null || lyricLayer.Width != lyricRect.Width || lyricLayer.Height != lyricRect.Height)
        {
            Gfx.DeleteHBitmap(ref lyricLayerHbm);
            if (lyricLayer != null) ArtLoader.EnqueueDispose(lyricLayer);
            lyricLayer = new Bitmap(lyricRect.Width, lyricRect.Height, PixelFormat.Format32bppPArgb);
            lyricLayerValid = false;
            lyricLayerGen++;
        }

        if (measureG != null)
        {
            LayoutLines(measureG);
        }
        else
        {
            using (Graphics mg = Graphics.FromImage(lyricLayer))
            {
                LayoutLines(mg);
            }
        }

        Font mainFont = GetLyricMainFont();
        Font bgFont = GetLyricBgFont();
        Font romFont = GetLyricRomFont();
        Font transFont = GetLyricTransFont();
        double nowAdj = SmoothPos() + (LyricsOffsetMs / 1000.0);
        double phaseSec = clock.Elapsed.TotalSeconds;

        int gAfter;
        double gStart, gEnd, gNext;
        bool inIntervalGap = TryGetActiveIntervalGap(nowAdj, out gAfter, out gStart, out gEnd, out gNext);
        bool wordExiting = exitWordLineIdx >= 0 && DateTime.Now < exitWordUntil;
        bool dynamicLyricFrame = selectedLyricLines.Count > 0 ||
            (inIntervalGap && gapAnimOpen > 0.04f) ||
            wordExiting ||
            (Synced && IsPlaying && HasActiveWordSyncedLine());
        string sig = string.Concat(
            lyricRect.Width.ToString(), "x", lyricRect.Height.ToString(), "|",
            ver.ToString(), "|", Lines.Count.ToString(), "|", cur.ToString(), "|",
            Synced ? "1" : "0", ShowRomanization ? "1" : "0", IntegrationsService.TranslateLyricsEnabled ? "1" : "0",
            Theme.LyricsTextSize.ToString(), "|", Theme.LyricsTextPosition.ToString(), "|",
            Theme.LyricsAnimationStyle.ToString(), "|", Theme.LightMode ? "1" : "0",
            Theme.PlayerBgStyle.ToString(), "|", Dimensions.ScaleVersion.ToString(), "|",
            lyricInk.ToArgb().ToString(), "|", muted.ToArgb().ToString(), "|", acc.ToArgb().ToString(), "|",
            ((int)Math.Round(scrollY * 4f)).ToString(), "|", ((int)Math.Round(userOffset * 4f)).ToString(), "|",
            ((int)Math.Round(gapAnimOpen * 200f)).ToString(), "|", gapAnimAfterIdx.ToString(), "|",
            LyricsOffsetMs.ToString(), "|", Status ?? "", "|", buildHbm ? "1" : "0");

        int topFadeH = Math.Max(Dimensions.Dp(20), Math.Min(Dimensions.Dp(88), lyricRect.Height / 5));
        int botFadeH = Math.Max(Dimensions.Dp(20), Math.Min(Dimensions.Dp(64), lyricRect.Height / 7));

        bool sigChanged = !string.Equals(lyricLayerSig, sig, StringComparison.Ordinal);
        long nowBuildMs = clock.ElapsedMilliseconds;
        int minDynMs = Anim.EcoMode ? 33 : 16;
        bool dynDue = dynamicLyricFrame && (lastLyricLayerBuildMs == 0 || (nowBuildMs - lastLyricLayerBuildMs) >= minDynMs);
        if (!lyricLayerValid || sigChanged || dynDue)
        {
            bool anyTopFadePx = false;
            bool anyBotFadePx = false;
            using (Graphics lg = Graphics.FromImage(lyricLayer))
            {
                lg.Clear(Color.Transparent);
                lg.SmoothingMode = SmoothingMode.AntiAlias;
                lg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                lg.TranslateTransform(-lyricRect.X, -lyricRect.Y);

                using (StringFormat sf = new StringFormat())
                {
                    sf.LineAlignment = StringAlignment.Near;

                    if (selectedLyricLines.Count == 0 && inIntervalGap && gapAnimOpen > 0.04f)
                {
                    double iProg = Math.Max(0.0, Math.Min(1.0, (nowAdj - gStart) / Math.Max(0.2, gEnd - gStart)));
                    float fadeIn = (float)Math.Max(0.0, Math.Min(1.0, (nowAdj - gStart) / 0.25));
                    float popScale = nowAdj >= gEnd
                        ? Util.ComputeIntervalPopScale(0.90 + 0.10 * Math.Max(0.0, Math.Min(1.0, (nowAdj - gEnd) / Math.Max(0.15, gNext - gEnd))))
                        : fadeIn;
                    if (popScale > 0.04f)
                    {
                        float ringSz = Dimensions.DpF(34f) * popScale;
                        float rx = lyricRect.X + (lyricRect.Width - ringSz) * 0.5f;
                        float gapTopY, gapBotY;
                        GetIntervalGapBounds(gAfter, lyricRect.Y + 8f - scrollY - userOffset, out gapTopY, out gapBotY);
                        float ry = (gapTopY + gapBotY - ringSz) * 0.5f;
                        int ringA = Math.Max(1, Math.Min(255, (int)Math.Round(255f * fadeIn * Math.Min(1f, gapAnimOpen * 1.4f))));
                        if (ry + ringSz > lyricRect.Y - 4f && ry < lyricRect.Bottom + 4f)
                        {
                            if (ry < lyricRect.Y + topFadeH) anyTopFadePx = true;
                            if (ry + ringSz > lyricRect.Bottom - botFadeH) anyBotFadePx = true;
                            Color ringActive = (UsesDarkPlayerBackdrop() || !Theme.LightMode)
                                ? Color.FromArgb(ringA, Util.Lerp(lyricInk, Color.White, 0.55))
                                : Color.FromArgb(ringA, lyricInk);
                            Color ringTrack = Color.FromArgb(Math.Max(1, (int)Math.Round(ringA * 0.36f)), lyricInk);
                            M3ProgressIndicators.DrawCircularWavy(lg, new RectangleF(rx, ry, ringSz, ringSz), iProg, phaseSec,
                                ringActive, ringTrack, Dimensions.DpF(4.0f) * Math.Min(1f, popScale), 7);
                        }
                    }
                }

                for (int i = 0; i < Lines.Count; i++)
                {
                    float stagger = (i < lineStaggerY.Length) ? lineStaggerY[i] : 0f;
                    float y = LineY(i) + stagger;
                    if (hs[i] <= 0.5f || y + hs[i] < lyricRect.Y - 8 || y > lyricRect.Bottom + 8) continue;
                    if (y < lyricRect.Y + topFadeH) anyTopFadePx = true;
                    if (y + hs[i] > lyricRect.Bottom - botFadeH) anyBotFadePx = true;

                    int bx, bw;
                    int alignMode = GetLineHorizontalBounds(i, out bx, out bw);
                    sf.Alignment = alignMode == 1 ? StringAlignment.Center : (alignMode == 2 ? StringAlignment.Far : StringAlignment.Near);

                    bool isActive = Synced && !inIntervalGap && i == cur;
                    bool isSel = selectedLyricLines.Contains(i);

                    if (string.IsNullOrEmpty(Lines[i].Text))
                        continue;

                    if (isSel)
                    {
                        float selInset = Dimensions.DpF(6f);
                        RectangleF selPill = new RectangleF(lyricRect.X + selInset, y - Dimensions.DpF(4f), lyricRect.Width - selInset * 2f, hs[i] - Dimensions.DpF(6f));
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(38, acc)))
                            Gfx.FillRoundF(lg, selPill, Dimensions.DpF(12f), sb);
                    }

                    // Smooth line scale/alpha transition + 250ms finishing exit sweep for outgoing word-synced line
                    float animScale = (i < lineScaleAnim.Length && lineScaleAnim[i] > 0.1f) ? lineScaleAnim[i] : ((!Synced || isActive) ? 1.0f : 0.93f);
                    float animAlpha = (i < lineAlphaAnim.Length && lineAlphaAnim[i] > 0.01f) ? lineAlphaAnim[i] : ((!Synced || isActive) ? 1.0f : 0.35f);
                    float lineLift = 0f;
                    int alphaByte = isSel ? 245 : Math.Max(35, Math.Min(255, (int)Math.Round(255f * animAlpha)));
                    Color lineCol = Color.FromArgb(alphaByte, lyricInk.R, lyricInk.G, lyricInk.B);

                    float pivotX = alignMode == 1 ? (bx + bw * 0.5f) : (alignMode == 2 ? (bx + bw) : bx);
                    float pivotY = y + lineLift + th[i] * 0.5f;
                    GraphicsState lineGs = null;
                    if (Math.Abs(animScale - 1.0f) > 0.003f && !isSel)
                    {
                        lineGs = lg.Save();
                        lg.TranslateTransform(pivotX, pivotY);
                        lg.ScaleTransform(animScale, animScale);
                        lg.TranslateTransform(-pivotX, -pivotY);
                    }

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
                        DrawWordSyncedLine(lg, Lines[i], mainFont, textRf, alignMode, lineNowAdj, lyricInk, acc, (isActive || isFinishing) && !isSel, alphaByte);
                    }
                    else
                    {
                        using (SolidBrush b = new SolidBrush(lineCol))
                            lg.DrawString(Lines[i].Text, mainFont, b, textRf, sf);
                    }

                    float subY = y + lineLift + th[i] + Dimensions.DpF(4f);
                    if (!string.IsNullOrEmpty(Lines[i].BackgroundText) && bh[i] > 0f && (isActive || selectedLyricLines.Count > 0))
                    {
                        int bgA = isSel ? 215 : Math.Max(30, Math.Min(210, (int)Math.Round(190f * animAlpha)));
                        Color bgVocalCol = Color.FromArgb(bgA, lyricInk.R, lyricInk.G, lyricInk.B);
                        using (SolidBrush bgB = new SolidBrush(bgVocalCol))
                            lg.DrawString(Lines[i].BackgroundText, bgFont, bgB, new RectangleF(bx, subY, bw, bh[i] + 4f), sf);
                        subY += bh[i];
                    }
                    if (RomVisible(i))
                    {
                        int romA = isSel ? 235 : Math.Max(48, Math.Min(240, (int)Math.Round(240f * animAlpha)));
                        Color romCol = Color.FromArgb(romA, lyricInk.R, lyricInk.G, lyricInk.B);
                        using (SolidBrush rb = new SolidBrush(romCol))
                            lg.DrawString(Lines[i].Rom, romFont, rb, new RectangleF(bx, subY, bw, rh[i] + 4f), sf);
                        subY += rh[i];
                    }
                    if (TransVisible(i))
                    {
                        int trA = isSel ? 200 : Math.Max(60, Math.Min(190, (int)Math.Round(185f * animAlpha)));
                        Color trCol = Color.FromArgb(trA, lyricInk.R, lyricInk.G, lyricInk.B);
                        using (SolidBrush tb = new SolidBrush(trCol))
                            lg.DrawString(Lines[i].Trans, transFont, tb, new RectangleF(bx, subY, bw, hs[i] - (subY - y)), sf);
                        subY += lg.MeasureString(Lines[i].Trans, transFont, Math.Max(50, bw)).Height + Dimensions.DpF(4f);
                    }

                    if (lineGs != null) lg.Restore(lineGs);
                }

                // Provider attribution footer at bottom of lyrics scroll
                if (!string.IsNullOrEmpty(Status) && !IsLyricsLoading() && Lines.Count > 0)
                {
                    float footY = LineY(Lines.Count - 1) + hs[Lines.Count - 1] + 10f;
                    if (footY < lyricRect.Bottom)
                    {
                        if (footY < lyricRect.Y + topFadeH) anyTopFadePx = true;
                        if (footY + 20f > lyricRect.Bottom - botFadeH) anyBotFadePx = true;
                        string provLbl = Status.IndexOf("Lyrics", StringComparison.OrdinalIgnoreCase) >= 0 || Status.Length <= 18
                            ? ("Lyrics provided by " + Status) : Status;
                        Txt.Draw(lg, provLbl, LyProviderFont, Color.FromArgb(125, muted.R, muted.G, muted.B),
                            new RectangleF(lyricRect.X + 14, footY, lyricRect.Width - 28, 20f), Theme.LyricsTextPosition == 0 ? 0 : 1);
                    }
                }
            }
            }

            // Asymmetric vertical edge mask: GPU shader layer on Direct2D frames; CPU alpha fallback when buildHbm is requested
            lyricHasTopFade = anyTopFadePx;
            lyricHasBotFade = anyBotFadePx;
            if (buildHbm)
                ApplyVerticalAlphaFade(lyricLayer, topFadeH, botFadeH, anyTopFadePx, anyBotFadePx);
            lyricLayerHbmDirty = buildHbm;
            lyricLayerSig = sig;
            lyricLayerValid = !dynamicLyricFrame;
            lyricLayerGen++;
            lastLyricLayerBuildMs = nowBuildMs;
        }

        if (buildHbm && lyricLayerHbmDirty && lyricLayer != null)
        {
            Gfx.ReplacePArgbHBitmap(ref lyricLayerHbm, lyricLayer);
            lyricLayerHbmDirty = false;
        }

        return lyricLayer != null;
    }

    void DrawLyricsOverlays(Graphics g, float layerAlpha)
    {
        if (layerAlpha <= 0.005f || lyricRect.Width <= 4 || lyricRect.Height <= 4) return;
        Color acc = AccentCol();
        Color txt = TextCol();
        Color muted = MutedCol();
        lyrCopyBarCopyRect = Rectangle.Empty;
        lyrCopyBarClearRect = Rectangle.Empty;

        if (Lines.Count == 0)
        {
            resyncBtnRect = Rectangle.Empty;
            int aAcc = Math.Max(1, Math.Min(255, (int)Math.Round(acc.A * layerAlpha)));
            int aMuted = Math.Max(1, Math.Min(255, (int)Math.Round(muted.A * layerAlpha)));
            if (IsLyricsLoading())
            {
                float cx = lyricRect.X + lyricRect.Width / 2f;
                float cy = lyricRect.Y + lyricRect.Height / 2f - 14f;
                M3ProgressIndicators.DrawLoadingIndicator(g, cx, cy, 22f, clock.ElapsedMilliseconds / 1000.0, Color.FromArgb(aAcc, acc));
                Txt.Draw(g, Status, LyProviderFont, Color.FromArgb(aMuted, muted),
                         new RectangleF(lyricRect.X, cy + 34f, lyricRect.Width, 22f), 1);
                return;
            }

            string msg = string.IsNullOrEmpty(Status) ? "Lyrics not found" : Status;
            Font msgFont = msg.Length > 18 ? Theme.TitleMedium : GetLyricMainFont();
            using (StringFormat msgSf = new StringFormat())
            using (SolidBrush msgBr = new SolidBrush(Color.FromArgb(aMuted, muted)))
            {
                msgSf.Alignment = StringAlignment.Center;
                msgSf.LineAlignment = StringAlignment.Center;
                msgSf.Trimming = StringTrimming.EllipsisWord;
                g.DrawString(msg, msgFont, msgBr, lyricRect, msgSf);
            }
            return;
        }

        if (layerAlpha <= 0.5f)
        {
            resyncBtnRect = Rectangle.Empty;
            return;
        }

        if (selectedLyricLines.Count > 0)
        {
            // Upstream LyricsView.kt:1609-1650: RoundedCornerShape(24.dp), surfaceContainerHigh, "N of 5 selected" (or Max 5 lines error), Cancel & Share in primary
            resyncBtnRect = Rectangle.Empty;
            int barW = Math.Min(lyricRect.Width - Dimensions.Dp(12), Dimensions.Dp(320));
            int barH = Dimensions.Dp(44);
            int bx = lyricRect.X + (lyricRect.Width - barW) / 2;
            int by = lyricRect.Bottom - barH - Dimensions.Dp(4);
            RectangleF barRf = new RectangleF(bx, by, barW, barH);
            using (SolidBrush sb = new SolidBrush(Theme.SurfaceContainerHigh))
                Gfx.FillRoundF(g, barRf, Dimensions.DpF(24f), sb);
            bool showLimit = DateTime.Now < lyricLimitMsgUntil;
            Txt.Draw(g, showLimit ? "Max 5 lines" : (selectedLyricLines.Count + " of 5 selected"),
                ResyncFont, showLimit ? Theme.Error : txt, new RectangleF(bx + Dimensions.Dp(16), by, Dimensions.Dp(124), barH), 0);
            int cancelW = Dimensions.Dp(62), shareW = Dimensions.Dp(64), actH = Dimensions.Dp(32), actGap = Dimensions.Dp(4);
            int actY = by + (barH - actH) / 2;
            lyrCopyBarCopyRect = new Rectangle(bx + barW - shareW - Dimensions.Dp(8), actY, shareW, actH);
            lyrCopyBarClearRect = new Rectangle(lyrCopyBarCopyRect.X - cancelW - actGap, actY, cancelW, actH);
            Txt.Draw(g, "Cancel", ResyncFont, acc, lyrCopyBarClearRect, 1);
            Txt.Draw(g, "Share", ResyncFont, acc, lyrCopyBarCopyRect, 1);
        }
        else if (Synced && Lines.Count > 0 && (!autoScrollEnabled || Math.Abs(userOffset) > 4f))
        {
            int bw = Dimensions.Dp(132), bh = Dimensions.Dp(38);
            resyncBtnRect = new Rectangle(lyricRect.X + (lyricRect.Width - bw) / 2, lyricRect.Bottom - bh - Dimensions.Dp(32), bw, bh);
            Color pillBg = hoverResync ? Theme.Hover(Theme.SecondaryContainer, Theme.OnSecondaryContainer, 0.12f) : Theme.SecondaryContainer;
            using (GraphicsPath rp = Gfx.Round(resyncBtnRect, bh / 2))
            using (SolidBrush rb = new SolidBrush(pillBg))
                g.FillPath(rb, rp);
            float rIco = Dimensions.DpF(20f);
            Ico.Draw(g, IK.Sync, new RectangleF(resyncBtnRect.X + Dimensions.DpF(12f), resyncBtnRect.Y + (bh - rIco) * 0.5f, rIco, rIco), Theme.OnSecondaryContainer);
            Txt.Draw(g, "Auto scroll", ResyncFont, Theme.OnSecondaryContainer,
                new RectangleF(resyncBtnRect.X + Dimensions.DpF(34f), resyncBtnRect.Y, resyncBtnRect.Width - Dimensions.DpF(40f), bh), 1);
        }
        else
        {
            resyncBtnRect = Rectangle.Empty;
        }

        if (showOffsetEditor)
            DrawInlineLyricsOffsetEditor(g);
    }

    void DrawLyricsBox(Graphics g, float layerAlpha)
    {
        if (layerAlpha <= 0.005f || lyricRect.Width <= 4 || lyricRect.Height <= 4) return;
        if (Lines.Count == 0)
        {
            DrawLyricsOverlays(g, layerAlpha);
            return;
        }

        if (EnsureLyricsLayerReady(g, layerAlpha < 0.996f))
        {
            if (layerAlpha >= 0.996f)
            {
                g.DrawImageUnscaled(lyricLayer, lyricRect.X, lyricRect.Y);
            }
            else
            {
                byte la = (byte)Math.Max(1, Math.Min(255, (int)Math.Round(layerAlpha * 255f)));
                if (!Gfx.TryAlphaBlendHBitmap(g, lyricLayerHbm, lyricLayer.Width, lyricLayer.Height, lyricRect, new Rectangle(0, 0, lyricLayer.Width, lyricLayer.Height), la, true))
                    Gfx.DrawBitmapAlpha(g, lyricLayer, lyricRect, new Rectangle(0, 0, lyricLayer.Width, lyricLayer.Height), layerAlpha);
            }
        }

        DrawLyricsOverlays(g, layerAlpha);
    }

    // 1:1 port of LyricsOffsetEditor.kt (borderless inline panel, large centered ms readout flanked by 48dp tonal -/+ circles, slider below)
    void DrawInlineLyricsOffsetEditor(Graphics g)
    {
        Color cardBg = SurfaceHighCol();
        Color sec = SecContCol();
        Color onSec = OnSecCol();
        Color acc = AccentCol();
        Color onAcc = OnAccentCol();
        Color txt = TextCol();
        Color muted = MutedCol();

        int cardW = Math.Min(Width - Dimensions.Dp(24), Dimensions.Dp(360));
        int cardH = Dimensions.Dp(148);
        int cx = (Width - cardW) / 2;
        int cy = Math.Min(Height - cardH - Dimensions.Dp(14), lyricRect.Bottom - cardH - Dimensions.Dp(4));
        offEditorCardRect = new Rectangle(cx, cy, cardW, cardH);

        using (GraphicsPath gp = Gfx.Round(offEditorCardRect, Dimensions.Dp(24)))
        using (SolidBrush sb = new SolidBrush(cardBg))
            g.FillPath(sb, gp);

        int pad = Dimensions.Dp(16);
        int y = cy + Dimensions.Dp(12);
        Txt.Draw(g, "Lyrics offset", SheetItemTitleBold, txt, new RectangleF(cx + pad, y + Dimensions.Dp(3), Dimensions.Dp(140), Dimensions.Dp(22)), 0);

        int btnSz = Dimensions.Dp(28);
        offDoneBtnRect = new Rectangle(cx + cardW - pad - btnSz, y, btnSz, btnSz);
        offResetBtnRect = new Rectangle(offDoneBtnRect.X - btnSz - Dimensions.Dp(6), y, btnSz, btnSz);
        using (SolidBrush db = new SolidBrush(acc))
            g.FillEllipse(db, offDoneBtnRect);
        float hdrIco = Dimensions.DpF(16f);
        Ico.Draw(g, IK.Check, new RectangleF(offDoneBtnRect.X + (btnSz - hdrIco) * 0.5f, offDoneBtnRect.Y + (btnSz - hdrIco) * 0.5f, hdrIco, hdrIco), onAcc);
        Ico.Draw(g, IK.Replay, new RectangleF(offResetBtnRect.X + (btnSz - hdrIco) * 0.5f, offResetBtnRect.Y + (btnSz - hdrIco) * 0.5f, hdrIco, hdrIco), LyricsOffsetMs != 0 ? txt : muted);

        y += Dimensions.Dp(34);
        int stepSz = Dimensions.Dp(48);
        offMinus50Rect = new Rectangle(cx + pad, y, stepSz, stepSz);
        offPlus50Rect = new Rectangle(cx + cardW - pad - stepSz, y, stepSz, stepSz);
        using (SolidBrush sbMin = new SolidBrush(sec))
            g.FillEllipse(sbMin, offMinus50Rect);
        using (SolidBrush sbPls = new SolidBrush(sec))
            g.FillEllipse(sbPls, offPlus50Rect);
        float stpIco = Dimensions.DpF(22f);
        Ico.Draw(g, IK.Remove, new RectangleF(offMinus50Rect.X + (stepSz - stpIco) * 0.5f, offMinus50Rect.Y + (stepSz - stpIco) * 0.5f, stpIco, stpIco), onSec);
        Ico.Draw(g, IK.Add, new RectangleF(offPlus50Rect.X + (stepSz - stpIco) * 0.5f, offPlus50Rect.Y + (stepSz - stpIco) * 0.5f, stpIco, stpIco), onSec);

        string offBadge = (LyricsOffsetMs > 0 ? "+" : "") + LyricsOffsetMs + " ms";
        Rectangle valR = new Rectangle(offMinus50Rect.Right + Dimensions.Dp(8), y, Math.Max(Dimensions.Dp(80), offPlus50Rect.X - offMinus50Rect.Right - Dimensions.Dp(16)), stepSz);
        Txt.Draw(g, offBadge, ClockNumFont, txt, valR, 1);

        y += stepSz + Dimensions.Dp(12);
        offSliderRect = new Rectangle(cx + pad, y, cardW - pad * 2, Dimensions.Dp(26));
        float norm = Math.Max(0f, Math.Min(1f, (LyricsOffsetMs + 3000f) / 6000f));
        float trH = Dimensions.DpF(6f);
        float trY = offSliderRect.Y + (offSliderRect.Height - trH) * 0.5f;
        RectangleF trRf = new RectangleF(offSliderRect.X, trY, offSliderRect.Width, trH);
        using (SolidBrush trB = new SolidBrush(SurfaceCol()))
            Gfx.FillRoundF(g, trRf, trH * 0.5f, trB);
        float centerX = offSliderRect.X + offSliderRect.Width * 0.5f;
        float knobX = offSliderRect.X + offSliderRect.Width * norm;
        float fillL = Math.Min(centerX, knobX);
        float fillW = Math.Max(Dimensions.DpF(2f), Math.Abs(knobX - centerX));
        float knobSz = Dimensions.DpF(16f);
        using (SolidBrush actB = new SolidBrush(acc))
        {
            Gfx.FillRoundF(g, new RectangleF(fillL, trY, fillW, trH), trH * 0.5f, actB);
            g.FillEllipse(actB, knobX - knobSz * 0.5f, offSliderRect.Y + (offSliderRect.Height - knobSz) * 0.5f, knobSz, knobSz);
        }
    }
}
