using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;

// 1:1 port of ui/settings/LyricsSettingsPreview.kt
partial class SettingsView
{
    struct PreviewWord
    {
        public string Text;
        public double StartT;
        public double EndT;
    }

    struct PreviewLine
    {
        public double StartT;
        public double EndT;
        public string Text;
        public bool HasWordSync;
        public PreviewWord[] Words;
    }

    static readonly PreviewLine[] LyricsPreviewScript = new PreviewLine[]
    {
        new PreviewLine
        {
            StartT = 0.0, EndT = 3.2,
            Text = "Feel the rhythm move the night",
            HasWordSync = true,
            Words = new PreviewWord[]
            {
                new PreviewWord { Text = "Feel ", StartT = 0.2, EndT = 0.7 },
                new PreviewWord { Text = "the ", StartT = 0.7, EndT = 1.0 },
                new PreviewWord { Text = "rhythm ", StartT = 1.0, EndT = 1.7 },
                new PreviewWord { Text = "move ", StartT = 1.7, EndT = 2.2 },
                new PreviewWord { Text = "the ", StartT = 2.2, EndT = 2.5 },
                new PreviewWord { Text = "night", StartT = 2.5, EndT = 3.1 }
            }
        },
        new PreviewLine
        {
            StartT = 3.2, EndT = 6.6,
            Text = "Every word lights up in time",
            HasWordSync = true,
            Words = new PreviewWord[]
            {
                new PreviewWord { Text = "Every ", StartT = 3.3, EndT = 3.9 },
                new PreviewWord { Text = "word ", StartT = 3.9, EndT = 4.5 },
                new PreviewWord { Text = "lights ", StartT = 4.5, EndT = 5.1 },
                new PreviewWord { Text = "up ", StartT = 5.1, EndT = 5.5 },
                new PreviewWord { Text = "in ", StartT = 5.5, EndT = 5.8 },
                new PreviewWord { Text = "time", StartT = 5.8, EndT = 6.5 }
            }
        },
        new PreviewLine
        {
            StartT = 6.6, EndT = 10.0,
            Text = "Sing along under neon skies",
            HasWordSync = true,
            Words = new PreviewWord[]
            {
                new PreviewWord { Text = "Sing ", StartT = 6.8, EndT = 7.4 },
                new PreviewWord { Text = "along ", StartT = 7.4, EndT = 8.1 },
                new PreviewWord { Text = "under ", StartT = 8.1, EndT = 8.8 },
                new PreviewWord { Text = "neon ", StartT = 8.8, EndT = 9.3 },
                new PreviewWord { Text = "skies", StartT = 9.3, EndT = 9.9 }
            }
        }
    };

    static readonly string[] LyricsPreviewScriptFullTexts = BuildFullTexts(LyricsPreviewScript);

    public Func<List<LyricLine>> LiveLyricsProvider = null;
    public Func<double> LivePositionProvider = null;
    public Func<bool> LiveIsPlayingProvider = null;
    public Func<string> LiveTrackTitleProvider = null;

    // Cached preview state to eliminate per-frame allocations & string re-measurement
    List<LyricLine> previewLyricsSrc;
    int previewLyricsCount = -1;
    readonly List<LyricLine> previewVocalCache = new List<LyricLine>();
    bool previewVocalSynced;

    double previewSmoothPos;
    double previewLastRawPos = -1.0;
    double previewLastPosClockSec;

    PreviewLine[] previewWindowCache;
    string[] previewLineFullTexts;
    int previewWinStartIdx = -1;
    int previewWinCount = 0;
    List<LyricLine> previewWinSrc;
    int previewWinSrcCount = -1;

    float[] previewActiveWordStartX;
    float[] previewActiveWordEndX;
    string previewWordMeasKey = "";

    string previewLastAnimSig = "";
    float previewRepaintAccum = 0f;

    static string[] BuildFullTexts(PreviewLine[] lines)
    {
        if (lines == null) return new string[0];
        string[] res = new string[lines.Length];
        for (int i = 0; i < lines.Length; i++)
        {
            PreviewLine ln = lines[i];
            if (ln.HasWordSync && ln.Words != null && ln.Words.Length > 0)
            {
                StringBuilder sb = new StringBuilder();
                for (int wi = 0; wi < ln.Words.Length; wi++) sb.Append(ln.Words[wi].Text);
                res[i] = sb.ToString().TrimEnd();
            }
            else
            {
                res[i] = (ln.Text ?? "").TrimEnd();
            }
        }
        return res;
    }

    void EnsurePreviewVocalCache(List<LyricLine> live)
    {
        int liveCount = live != null ? live.Count : 0;
        if (ReferenceEquals(live, previewLyricsSrc) && liveCount == previewLyricsCount) return;

        previewLyricsSrc = live;
        previewLyricsCount = liveCount;
        previewVocalCache.Clear();
        previewWindowCache = null;
        previewLineFullTexts = null;
        previewWinStartIdx = -1;
        previewWinCount = 0;
        previewWinSrc = null;
        previewWinSrcCount = -1;
        previewWordMeasKey = "";
        previewLastRawPos = -1.0;

        if (live != null && liveCount > 0)
        {
            for (int i = 0; i < liveCount; i++)
            {
                if (live[i] != null && !string.IsNullOrWhiteSpace(live[i].Text))
                    previewVocalCache.Add(live[i]);
            }
        }
        previewVocalSynced = LyricsService.HasRealSyncTimestamps(previewVocalCache);
    }

    double SmoothPreviewPos(double rawPos, bool isPlaying)
    {
        double nowClk = sw.Elapsed.TotalSeconds;
        if (!isPlaying)
        {
            previewSmoothPos = rawPos;
            previewLastRawPos = rawPos;
            previewLastPosClockSec = nowClk;
            return rawPos;
        }
        double delta = nowClk - previewLastPosClockSec;
        if (delta < 0.0) delta = 0.0;
        if (delta > 0.35) delta = 0.35;
        double est = previewSmoothPos + delta * Math.Max(0.25, MpvPlayer.PlaybackSpeed);
        if (previewLastRawPos < 0.0 || Math.Abs(rawPos - est) > 0.35 || rawPos < est - 0.15)
            previewSmoothPos = rawPos;
        else if (Math.Abs(rawPos - previewLastRawPos) > 0.0001)
            previewSmoothPos = est + (rawPos - est) * 0.25;
        else
            previewSmoothPos = est;
        previewLastRawPos = rawPos;
        previewLastPosClockSec = nowClk;
        return previewSmoothPos;
    }

    void EnsurePreviewWindowCache(int startIdx, int winCount)
    {
        if (previewWindowCache != null &&
            ReferenceEquals(previewWinSrc, previewLyricsSrc) &&
            previewWinSrcCount == previewLyricsCount &&
            previewWinStartIdx == startIdx &&
            previewWinCount == winCount)
            return;

        PreviewLine[] res = new PreviewLine[winCount];
        for (int w = 0; w < winCount; w++)
        {
            LyricLine src = previewVocalCache[startIdx + w];
            double ls = src.T >= 0 ? src.T : ((startIdx + w) * 3.2);
            double le = src.EndT > ls ? src.EndT : (ls + 3.2);
            PreviewWord[] pws = null;
            bool hasWordSync = previewVocalSynced && src.Words != null && src.Words.Count > 0;
            if (hasWordSync)
            {
                pws = new PreviewWord[src.Words.Count];
                for (int k = 0; k < src.Words.Count; k++)
                {
                    string wt = src.Words[k].Text ?? "";
                    if (k < src.Words.Count - 1 && wt.Length > 0 && !wt.EndsWith(" ") && !wt.EndsWith("-") && !Romanizer.IsCjk(wt[wt.Length - 1]))
                        wt += " ";
                    pws[k] = new PreviewWord { Text = wt, StartT = src.Words[k].StartT, EndT = src.Words[k].EndT };
                }
            }
            res[w] = new PreviewLine { StartT = ls, EndT = le, Text = src.Text ?? "", HasWordSync = hasWordSync, Words = pws };
        }
        previewWindowCache = res;
        previewLineFullTexts = BuildFullTexts(res);
        previewWinSrc = previewLyricsSrc;
        previewWinSrcCount = previewLyricsCount;
        previewWinStartIdx = startIdx;
        previewWinCount = winCount;
        previewWordMeasKey = "";
    }

    PreviewLine[] GetEffectivePreviewLines(
        out double nowSec, out int activeIdx, out string trackLabel, out bool isSyncedPreview, out string[] fullTexts)
    {
        bool unusedFallback, unusedPlaying;
        double unusedRawPos;
        return GetEffectivePreviewLinesCore(
            out nowSec, out activeIdx, out trackLabel, out isSyncedPreview, out fullTexts,
            out unusedFallback, out unusedPlaying, out unusedRawPos);
    }

    PreviewLine[] GetEffectivePreviewLinesCore(
        out double nowSec, out int activeIdx, out string trackLabel, out bool isSyncedPreview,
        out string[] fullTexts, out bool usingFallback, out bool isPlaying, out double rawPos)
    {
        trackLabel = null;
        usingFallback = false;
        isPlaying = LiveIsPlayingProvider != null && LiveIsPlayingProvider();
        rawPos = LivePositionProvider != null ? LivePositionProvider() : 0.0;

        List<LyricLine> live = LiveLyricsProvider != null ? LiveLyricsProvider() : null;
        EnsurePreviewVocalCache(live);

        if (previewVocalCache.Count > 0)
        {
            trackLabel = LiveTrackTitleProvider != null ? LiveTrackTitleProvider() : null;
            isSyncedPreview = previewVocalSynced;
            int winCount = Math.Min(3, previewVocalCache.Count);

            if (!isSyncedPreview)
            {
                nowSec = 0.0;
                activeIdx = -1;
                EnsurePreviewWindowCache(0, winCount);
                fullTexts = previewLineFullTexts;
                return previewWindowCache;
            }

            int curVocal = 0;
            if (rawPos > 0.01 || isPlaying)
            {
                nowSec = SmoothPreviewPos(rawPos, isPlaying);
                for (int i = 0; i < previewVocalCache.Count; i++)
                {
                    if (previewVocalCache[i].T <= nowSec + 0.12) curVocal = i;
                    else break;
                }
            }
            else
            {
                int cycleIdx = (int)((sw.ElapsedMilliseconds / 3200L) % Math.Max(1, Math.Min(12, previewVocalCache.Count)));
                curVocal = cycleIdx;
                double s0 = previewVocalCache[curVocal].T;
                double e0 = previewVocalCache[curVocal].EndT > s0 ? previewVocalCache[curVocal].EndT : (s0 + 3.2);
                double frac = (sw.ElapsedMilliseconds % 3200L) / 3200.0;
                nowSec = s0 + (e0 - s0) * frac;
            }

            int startIdx = Math.Max(0, Math.Min(previewVocalCache.Count - winCount, curVocal - 1));
            activeIdx = curVocal - startIdx;
            EnsurePreviewWindowCache(startIdx, winCount);
            fullTexts = previewLineFullTexts;
            return previewWindowCache;
        }

        usingFallback = true;
        isSyncedPreview = true;
        nowSec = (sw.ElapsedMilliseconds % 10000L) / 1000.0;
        activeIdx = 0;
        for (int li = 0; li < LyricsPreviewScript.Length; li++)
        {
            if (nowSec >= LyricsPreviewScript[li].StartT && nowSec < LyricsPreviewScript[li].EndT)
            {
                activeIdx = li;
                break;
            }
        }
        fullTexts = LyricsPreviewScriptFullTexts;
        return LyricsPreviewScript;
    }

    bool StepPreviewAnimation(float dt, Rectangle prevRect)
    {
        if (prevRect.Height <= 0 || prevRect.Bottom <= 0 || prevRect.Top >= Height)
            return false;

        double nowSec, rawPos;
        int activeIdx;
        string trackLbl;
        bool isSyncedPreview, usingFallback, isPlaying;
        string[] fullTexts;
        PreviewLine[] script = GetEffectivePreviewLinesCore(
            out nowSec, out activeIdx, out trackLbl, out isSyncedPreview, out fullTexts,
            out usingFallback, out isPlaying, out rawPos);

        bool hasActiveWordLine = Theme.LyricsAnimationStyle == 0 &&
            isSyncedPreview &&
            activeIdx >= 0 && activeIdx < script.Length &&
            script[activeIdx].HasWordSync &&
            script[activeIdx].Words != null && script[activeIdx].Words.Length > 0;

        bool activeWordAnim = hasActiveWordLine && (usingFallback || isPlaying || rawPos <= 0.01);
        if (activeWordAnim)
        {
            Anim.RequestMediumRate();
            previewRepaintAccum += dt;
            float step = Anim.EcoMode ? 0.033f : 0.016f;
            if (previewRepaintAccum >= step)
            {
                previewRepaintAccum = 0f;
                Invalidate(prevRect);
            }
            return true;
        }

        previewRepaintAccum = 0f;
        string firstLine = (script.Length > 0 && script[0].Text != null) ? script[0].Text : "";
        string sig = string.Concat(
            trackLbl ?? "", "|",
            isSyncedPreview ? "1" : "0", "|",
            activeIdx.ToString(), "|",
            firstLine, "|",
            Theme.LyricsAnimationStyle.ToString(), "|",
            Theme.LyricsTextPosition.ToString(), "|",
            Theme.LyricsTextSize.ToString());
        if (!string.Equals(sig, previewLastAnimSig, StringComparison.Ordinal))
        {
            previewLastAnimSig = sig;
            Invalidate(prevRect);
        }

        if (isSyncedPreview && (usingFallback || isPlaying || rawPos <= 0.01))
            return true;
        return false;
    }

    string ComputePreviewTileStateKey()
    {
        double nowSec, rawPos;
        int activeIdx;
        string trackLbl;
        bool isSyncedPreview, usingFallback, isPlaying;
        string[] fullTexts;
        PreviewLine[] script = GetEffectivePreviewLinesCore(
            out nowSec, out activeIdx, out trackLbl, out isSyncedPreview, out fullTexts,
            out usingFallback, out isPlaying, out rawPos);

        int wipeBucket = 0;
        if (Theme.LyricsAnimationStyle == 0 && isSyncedPreview &&
            activeIdx >= 0 && activeIdx < script.Length && script[activeIdx].HasWordSync)
        {
            int stepMs = Anim.EcoMode ? 33 : 16;
            wipeBucket = (int)Math.Round((nowSec * 1000.0) / stepMs);
        }
        string firstLine = (script.Length > 0 && script[0].Text != null) ? script[0].Text : "";
        return string.Concat(
            "|lp|", trackLbl ?? "", "|",
            isSyncedPreview ? "1" : "0", "|",
            activeIdx.ToString(), "|",
            firstLine, "|",
            wipeBucket.ToString(), "|",
            Theme.LyricsTextSize.ToString(), "|",
            Theme.LyricsTextPosition.ToString(), "|",
            Theme.LyricsAnimationStyle.ToString(), "|",
            Theme.LyricsFollowSinger ? "1" : "0", "|",
            Theme.PlayerBgStyle.ToString());
    }

    void EnsurePreviewWordOffsetsDirect2D(string fullText, PreviewWord[] words, Font fnt)
    {
        string key = string.Concat(
            Dimensions.ScaleVersion.ToString(), "|",
            fnt != null ? fnt.Size.ToString("0.##", CultureInfo.InvariantCulture) : "0", "|",
            fullText ?? "");
        if (string.Equals(previewWordMeasKey, key, StringComparison.Ordinal) &&
            previewActiveWordStartX != null && previewActiveWordStartX.Length == words.Length)
            return;

        previewActiveWordStartX = new float[words.Length];
        previewActiveWordEndX = new float[words.Length];
        int charAcc = 0;
        string txt = fullText ?? "";
        for (int wi = 0; wi < words.Length; wi++)
        {
            float sx = 0f, ex = 0f, dh;
            if (charAcc > 0)
                Direct2DTextRenderer.Measure(txt.Substring(0, Math.Min(txt.Length, charAcc)), fnt, 2000f, true, out sx, out dh);
            charAcc += (words[wi].Text ?? "").Length;
            if (charAcc > 0)
                Direct2DTextRenderer.Measure(txt.Substring(0, Math.Min(txt.Length, charAcc)), fnt, 2000f, true, out ex, out dh);
            previewActiveWordStartX[wi] = sx;
            previewActiveWordEndX[wi] = ex;
        }
        previewWordMeasKey = key;
    }

    static float ComputeWiperXFromBounds(PreviewWord[] words, float[] startXs, float[] endXs, float rowW, double nowSec)
    {
        if (words == null || words.Length == 0) return rowW;
        if (nowSec < words[0].StartT) return 0f;
        if (nowSec >= words[words.Length - 1].EndT) return rowW + Dimensions.DpF(24f);
        for (int wi = 0; wi < words.Length; wi++)
        {
            PreviewWord w = words[wi];
            if (nowSec <= w.EndT || wi == words.Length - 1)
            {
                double dur = Math.Max(0.05, w.EndT - w.StartT);
                float wpActive = (float)Math.Max(0.0, Math.Min(1.0, (nowSec - w.StartT) / dur));
                return startXs[wi] + (endXs[wi] - startXs[wi]) * wpActive;
            }
        }
        return rowW;
    }

    bool TryDrawLyricsPreviewCardDirect2D(Direct2DPresenter gpu, Rectangle card)
    {
        if (gpu == null || !gpu.CanRenderText || !Direct2DTextRenderer.IsAvailable || card.Width < 20 || card.Height < 20)
            return false;

        double nowSec;
        int activeIdx;
        string trackLbl;
        bool isSyncedPreview;
        string[] fullTexts;
        PreviewLine[] script = GetEffectivePreviewLines(out nowSec, out activeIdx, out trackLbl, out isSyncedPreview, out fullTexts);

        RectangleF rf = new RectangleF(card.X, card.Y, card.Width, card.Height);
        gpu.FillRoundedSolid(rf, Dimensions.DpF(28f), Theme.SurfaceContainer);

        int padX = Dimensions.Dp(16);
        int hdrY = card.Y + Dimensions.Dp(12);
        int hdrH = Dimensions.Dp(18);
        string hdrText = string.IsNullOrEmpty(trackLbl) ? "Preview" : ("Preview \u2022 " + trackLbl);
        float hdrLeftW = Math.Max(80f, card.Width / 2f - padX);
        RectangleF hdrLeftRect = new RectangleF(card.X + padX, hdrY, hdrLeftW, hdrH);
        bool clipHdrL = gpu.PushClip(hdrLeftRect);
        try
        {
            IntPtr hdrLay = Direct2DTextRenderer.GetOrCreateLayout(hdrText, SecFont, hdrLeftW, hdrH, 0, true);
            if (hdrLay != IntPtr.Zero) gpu.DrawTextLayoutSolid(hdrLeftRect.X, hdrLeftRect.Y, hdrLay, Theme.Text);
        }
        finally
        {
            if (clipHdrL) gpu.PopClip();
        }

        int align = Math.Max(0, Math.Min(1, Theme.LyricsTextPosition));
        int szIdx = Math.Max(0, Math.Min(2, Theme.LyricsTextSize));
        int style = Math.Max(0, Math.Min(Theme.LyricsAnimationStyleNames.Length - 1, Theme.LyricsAnimationStyle));
        string alignName = align == 0 ? "Left" : "Center";
        string sizeName = szIdx == 0 ? "Small" : (szIdx == 2 ? "Large" : "Medium");
        string styleName = Theme.LyricsAnimationStyleNames[style];
        string badge = string.Format(CultureInfo.InvariantCulture, "{0} \u2022 {1} \u2022 {2}", styleName, alignName, sizeName);
        float badgeW = Math.Max(60f, card.Width - padX * 2f - Dimensions.Dp(110));
        RectangleF badgeRect = new RectangleF(card.X + padX + Dimensions.Dp(110), hdrY, badgeW, hdrH);
        bool clipHdrR = gpu.PushClip(badgeRect);
        try
        {
            IntPtr badgeLay = Direct2DTextRenderer.GetOrCreateLayout(badge, SubFont, badgeW, hdrH, 2, true);
            if (badgeLay != IntPtr.Zero) gpu.DrawTextLayoutSolid(badgeRect.X, badgeRect.Y, badgeLay, Theme.Muted);
        }
        finally
        {
            if (clipHdrR) gpu.PopClip();
        }

        float sizeScale = szIdx == 0 ? 0.88f : (szIdx == 2 ? 1.15f : 1.0f);
        float activePt = 12.5f * sizeScale;
        Font fAct = Theme.PxFont("Segoe UI", activePt, FontStyle.Bold);
        Font fDim = Theme.PxFont("Segoe UI", activePt * 0.93f, FontStyle.Bold);

        int bodyTop = card.Y + Dimensions.Dp(40);
        int bodyH = Math.Max(Dimensions.Dp(80), card.Height - Dimensions.Dp(52));
        int linePitch = bodyH / Math.Max(1, script.Length);
        float maxW = Math.Max(100f, card.Width - padX * 2f);
        RectangleF bodyRect = new RectangleF(card.X + padX, bodyTop - Dimensions.Dp(4), maxW, bodyH + Dimensions.Dp(8));

        bool clipBody = gpu.PushClip(bodyRect);
        try
        {
            for (int li = 0; li < script.Length; li++)
            {
                PreviewLine ln = script[li];
                string fullText = (fullTexts != null && li < fullTexts.Length) ? (fullTexts[li] ?? "") : (ln.Text ?? "").TrimEnd();
                if (fullText.Length == 0) continue;

                bool isAct = !isSyncedPreview || li == activeIdx;
                Font fnt = isAct ? fAct : fDim;
                float rowW, fontH;
                Direct2DTextRenderer.Measure(fullText, fnt, 2000f, true, out rowW, out fontH);
                if (fontH <= 0.5f) fontH = Math.Max(12f, fnt.Size * 1.25f);
                float baseY = bodyTop + li * linePitch + Math.Max(0f, (linePitch - fontH) * 0.5f);
                float rowX = align == 1 ? (card.X + padX + (maxW - rowW) * 0.5f) : (card.X + padX);
                if (rowX < card.X + padX) rowX = card.X + padX;

                IntPtr lay = Direct2DTextRenderer.GetOrCreateLayout(fullText, fnt, 2000f, 200f, 0, true);
                if (lay == IntPtr.Zero) continue;

                if (!isSyncedPreview || !isAct || style == 1 || !ln.HasWordSync || ln.Words == null || ln.Words.Length == 0)
                {
                    Color col = (!isSyncedPreview || isAct)
                        ? Theme.Text
                        : Color.FromArgb(90, Theme.Text.R, Theme.Text.G, Theme.Text.B);
                    gpu.DrawTextLayoutSolid(rowX, baseY, lay, col);
                    continue;
                }

                EnsurePreviewWordOffsetsDirect2D(fullText, ln.Words, fnt);
                float wiperX = ComputeWiperXFromBounds(ln.Words, previewActiveWordStartX, previewActiveWordEndX, rowW, nowSec);
                Color dimCol = Color.FromArgb(105, Theme.Text.R, Theme.Text.G, Theme.Text.B);
                float gradW = Math.Max(14f, fontH * 1.35f);
                float halfGrad = gradW * 0.5f;
                float g0 = rowX + Math.Max(0f, wiperX - halfGrad);
                float g1 = rowX + Math.Max(2f, wiperX + halfGrad);
                gpu.DrawTextLayoutHorizontalWipe(rowX, baseY, lay, g0, g1, Theme.Text, dimCol);
            }
        }
        finally
        {
            if (clipBody) gpu.PopClip();
        }
        return true;
    }

    void DrawLyricsPreviewCard(Graphics g, Rectangle card)
    {
        RectangleF rf = new RectangleF(card.X, card.Y, card.Width, card.Height);
        Color cardBg = Theme.SurfaceContainer;
        using (SolidBrush bg = new SolidBrush(cardBg))
            Gfx.FillRoundF(g, rf, Dimensions.DpF(28f), bg);

        double nowSec;
        int activeIdx;
        string trackLbl;
        bool isSyncedPreview;
        string[] fullTexts;
        PreviewLine[] script = GetEffectivePreviewLines(out nowSec, out activeIdx, out trackLbl, out isSyncedPreview, out fullTexts);

        int padX = Dimensions.Dp(16);
        int hdrY = card.Y + Dimensions.Dp(12);
        string hdrText = string.IsNullOrEmpty(trackLbl) ? "Preview" : ("Preview \u2022 " + trackLbl);
        Txt.Draw(g, hdrText, SecFont, Theme.Text, new RectangleF(card.X + padX, hdrY, Math.Max(80, card.Width / 2 - padX), Dimensions.Dp(18)), 0);

        int align = Math.Max(0, Math.Min(1, Theme.LyricsTextPosition));
        int szIdx = Math.Max(0, Math.Min(2, Theme.LyricsTextSize));
        int style = Math.Max(0, Math.Min(Theme.LyricsAnimationStyleNames.Length - 1, Theme.LyricsAnimationStyle));
        string alignName = align == 0 ? "Left" : "Center";
        string sizeName = szIdx == 0 ? "Small" : (szIdx == 2 ? "Large" : "Medium");
        string styleName = Theme.LyricsAnimationStyleNames[style];
        string badge = string.Format(CultureInfo.InvariantCulture, "{0} \u2022 {1} \u2022 {2}", styleName, alignName, sizeName);
        Txt.Draw(g, badge, SubFont, Theme.Muted,
            new RectangleF(card.X + padX + Dimensions.Dp(110), hdrY, Math.Max(60, card.Width - padX * 2 - Dimensions.Dp(110)), Dimensions.Dp(18)), 2);

        float sizeScale = szIdx == 0 ? 0.88f : (szIdx == 2 ? 1.15f : 1.0f);
        float activePt = 12.5f * sizeScale;

        // Match PlayerView bold lyrics font and 0.93x inactive scale.
        Font fAct = Theme.PxFont("Segoe UI", activePt, FontStyle.Bold);
        Font fDim = Theme.PxFont("Segoe UI", activePt * 0.93f, FontStyle.Bold);
        System.Drawing.Text.TextRenderingHint prevHint = g.TextRenderingHint;
        using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
        {
            sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
            int bodyTop = card.Y + Dimensions.Dp(40);
            int bodyH = Math.Max(Dimensions.Dp(80), card.Height - Dimensions.Dp(52));
            int linePitch = bodyH / Math.Max(1, script.Length);
            float maxW = Math.Max(100f, card.Width - padX * 2f);

            GraphicsState clip = g.Save();
            g.SetClip(new RectangleF(card.X + padX, bodyTop - Dimensions.Dp(4), maxW, bodyH + Dimensions.Dp(8)), CombineMode.Intersect);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

            for (int li = 0; li < script.Length; li++)
            {
                PreviewLine ln = script[li];
                bool isAct = !isSyncedPreview || li == activeIdx;
                Font fnt = isAct ? fAct : fDim;
                float fontH = fnt.GetHeight(g);
                float baseY = bodyTop + li * linePitch + Math.Max(0f, (linePitch - fontH) * 0.5f);

                string fullText = (fullTexts != null && li < fullTexts.Length) ? (fullTexts[li] ?? "") : (ln.Text ?? "").TrimEnd();
                float rowW = g.MeasureString(fullText, fnt, 2000, sf).Width;
                float rowX = align == 1 ? (card.X + padX + (maxW - rowW) * 0.5f) : (card.X + padX);
                if (rowX < card.X + padX) rowX = card.X + padX;

                if (!isSyncedPreview || !isAct || style == 1 || !ln.HasWordSync || ln.Words == null || ln.Words.Length == 0)
                {
                    Color col = (!isSyncedPreview || isAct)
                        ? Theme.Text
                        : Color.FromArgb(90, Theme.Text.R, Theme.Text.G, Theme.Text.B);
                    using (SolidBrush br = new SolidBrush(col))
                        g.DrawString(fullText, fnt, br, new PointF(rowX, baseY), sf);
                    continue;
                }

                // Compute word wiper position on the active word-synced line.
                PreviewWord[] words = ln.Words;
                float wiperX = rowW;
                if (nowSec < words[0].StartT)
                {
                    wiperX = 0f;
                }
                else if (nowSec >= words[words.Length - 1].EndT)
                {
                    wiperX = rowW + Dimensions.DpF(24f);
                }
                else
                {
                    int charAcc = 0;
                    for (int wi = 0; wi < words.Length; wi++)
                    {
                        PreviewWord w = words[wi];
                        float sx = charAcc > 0 ? g.MeasureString(fullText.Substring(0, Math.Min(fullText.Length, charAcc)), fnt, 2000, sf).Width : 0f;
                        charAcc += w.Text.Length;
                        float ex = charAcc > 0 ? g.MeasureString(fullText.Substring(0, Math.Min(fullText.Length, charAcc)), fnt, 2000, sf).Width : 0f;
                        if (nowSec <= w.EndT || wi == words.Length - 1)
                        {
                            double dur = Math.Max(0.05, w.EndT - w.StartT);
                            float wpActive = (float)Math.Max(0.0, Math.Min(1.0, (nowSec - w.StartT) / dur));
                            wiperX = sx + (ex - sx) * wpActive;
                            break;
                        }
                    }
                }

                // Match PlayerView dim alpha (105) and wipe gradient width (1.35x font height).
                Color dimCol = Color.FromArgb(105, Theme.Text.R, Theme.Text.G, Theme.Text.B);
                Color fullCol = Theme.Text;
                float gradW = Math.Max(14f, fontH * 1.35f);
                float halfGrad = gradW * 0.5f;
                float g0 = rowX + Math.Max(0f, wiperX - halfGrad);
                float g1 = rowX + Math.Max(2f, wiperX + halfGrad);
                Gfx.DrawWipedSegment(g, fullText, fnt, rowX, baseY, rowW, g0, g1, fullCol, dimCol, sf);
            }
            g.TextRenderingHint = prevHint;
            g.Restore(clip);
        }
    }
}
