using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

enum M3CarouselStrategy
{
    MultiBrowse = 0,
    Uncontained = 1
}

/// <summary>
/// Configuration parameters matching official Material 3 Carousel specs (40-56dp small keylines, 8-12dp gaps, masked captions).
/// </summary>
struct M3CarouselSpec
{
    public M3CarouselStrategy Strategy;
    public int PreferredItemWidth;
    public int ItemHeight;
    public int ItemSpacing;
    public int MinSmallWidth;
    public int MaxSmallWidth;
    public int CornerRadius;
    public int CaptionHeight;

    public static M3CarouselSpec MusicShelf(bool isWide, int viewportWidth)
    {
        M3CarouselSpec spec = new M3CarouselSpec();
        spec.Strategy = M3CarouselStrategy.MultiBrowse;
        spec.MinSmallWidth = Dimensions.Dp(36);
        spec.MaxSmallWidth = Dimensions.Dp(52);
        if (isWide)
        {
            spec.ItemSpacing = Dimensions.Dp(12);
            spec.PreferredItemWidth = Math.Max(Dimensions.Dp(210), Math.Min(Dimensions.Dp(280), viewportWidth - Dimensions.Dp(60)));
            spec.ItemHeight = (int)Math.Round(spec.PreferredItemWidth * 9.0 / 16.0);
        }
        else
        {
            spec.ItemSpacing = Dimensions.Dp(8);
            int ideal3W = (viewportWidth - spec.ItemSpacing * 3 - Dimensions.Dp(44)) / 3;
            spec.PreferredItemWidth = Math.Max(Dimensions.Dp(88), Math.Min(Dimensions.Dp(126), ideal3W));
            spec.ItemHeight = spec.PreferredItemWidth;
        }
        spec.CornerRadius = Theme.UiEnhancements ? Dimensions.Dp(12) : Dimensions.Dp(6);
        spec.CaptionHeight = Dimensions.Dp(46);
        return spec;
    }

#if METROLIST_DEV
    public static M3CarouselSpec GalleryPreview(M3CarouselStrategy strategy, int viewportWidth)
    {
        M3CarouselSpec spec = new M3CarouselSpec();
        spec.Strategy = strategy;
        spec.ItemSpacing = Dimensions.Dp(8);
        spec.MinSmallWidth = Dimensions.Dp(40);
        spec.MaxSmallWidth = Dimensions.Dp(56);
        spec.PreferredItemWidth = Math.Max(Dimensions.Dp(112), Math.Min(Dimensions.Dp(156), (int)(viewportWidth * 0.44f)));
        spec.ItemHeight = Dimensions.Dp(96);
        spec.CornerRadius = strategy == M3CarouselStrategy.MultiBrowse ? Dimensions.Dp(28) : Dimensions.Dp(12);
        spec.CaptionHeight = Dimensions.Dp(34);
        return spec;
    }
#endif
}

struct M3CarouselMetrics
{
    public int ViewportWidth;
    public int LargeWidth;
    public int MediumWidth;
    public int SmallWidth;
    public int LargeCount;
    public bool HasMedium;
    public bool HasSmall;
    public int ItemStep;
    public int MaxScroll;
    public int TotalHeight;
}

struct M3CarouselItemLayout
{
    public int Index;
    public Rectangle FullRect;
    public Rectangle MaskRect;
    public Rectangle CardBounds;
    public float VisibleRatio;
    public float CaptionAlpha;
    public int CaptionWidth;
    public int CornerRadius;
}

/// <summary>
/// Shared Material 3 Multi-Browse and Uncontained carousel layout engine and mask/caption renderer.
/// </summary>
static class M3Carousel
{
    public static M3CarouselMetrics ComputeMetrics(int viewportWidth, int itemCount, M3CarouselSpec spec)
    {
        int w = Math.Max(120, viewportWidth);
        int g = Math.Max(0, spec.ItemSpacing);
        int pref = Math.Max(32, Math.Min(w, spec.PreferredItemWidth));
        int minSmall = Math.Max(20, Math.Min(spec.MinSmallWidth, pref / 2));
        int maxSmall = Math.Max(minSmall, Math.Min(spec.MaxSmallWidth, pref / 2));

        M3CarouselMetrics m = new M3CarouselMetrics();
        m.ViewportWidth = w;
        m.TotalHeight = Math.Max(16, spec.ItemHeight) + Math.Max(0, spec.CaptionHeight);

        int fitAllW = itemCount > 0 ? (itemCount * pref + Math.Max(0, itemCount - 1) * g) : 0;
        if (itemCount <= 0 || fitAllW <= w)
        {
            m.LargeWidth = pref;
            m.LargeCount = Math.Max(1, itemCount);
            m.HasMedium = false;
            m.HasSmall = false;
            m.MediumWidth = pref;
            m.SmallWidth = minSmall;
            m.ItemStep = pref + g;
            m.MaxScroll = 0;
            return m;
        }

        if (spec.Strategy == M3CarouselStrategy.Uncontained)
        {
            m.LargeWidth = pref;
            m.LargeCount = Math.Max(1, w / Math.Max(1, pref + g));
            m.HasMedium = false;
            m.HasSmall = false;
            m.MediumWidth = pref;
            m.SmallWidth = minSmall;
            m.ItemStep = pref + g;
            m.MaxScroll = Math.Max(0, itemCount * pref + Math.Max(0, itemCount - 1) * g - w);
            return m;
        }

        // Solve keyline arrangement fitting viewport width cleanly: [L x lc] + [S]
        int targetSmall = Math.Max(minSmall, Math.Min(maxSmall, (int)Math.Round(pref * 0.40f)));
        int bestErr = int.MaxValue;
        int bestLc = 1, bestL = pref, bestS = targetSmall;
        bool bestFound = false;

        int maxTryLc = Math.Max(1, Math.Min(itemCount - 1, (w + g) / Math.Max(1, (int)(pref * 0.78f) + g)));
        for (int lc = maxTryLc; lc >= 1; lc--)
        {
            if (lc >= itemCount) continue;
            int avail = w - lc * g;
            if (avail <= lc * 40 + 16) continue;

            int minLarge = Math.Max((int)Math.Ceiling(minSmall * 1.8), (int)Math.Round(pref * 0.80f));
            int maxLarge = Math.Min(avail, (int)Math.Round(pref * 1.20f));
            if (minLarge > maxLarge) minLarge = Math.Max(40, Math.Min(maxLarge, minSmall * 2));

            int largeW = Math.Max(minLarge, Math.Min(maxLarge, (avail - targetSmall) / lc));
            int remS = avail - lc * largeW;
            if (remS < minSmall && largeW > minLarge)
            {
                int trim = (minSmall - remS + lc - 1) / lc;
                largeW = Math.Max(minLarge, largeW - trim);
                remS = avail - lc * largeW;
            }
            else if (remS > maxSmall && largeW < maxLarge)
            {
                int grow = (remS - maxSmall) / lc;
                largeW = Math.Min(maxLarge, largeW + grow);
                remS = avail - lc * largeW;
            }

            if (remS >= minSmall && remS <= Math.Min(maxSmall, largeW / 2) && largeW >= minLarge)
            {
                int err = Math.Abs(largeW - pref) * 2 + Math.Abs(remS - targetSmall);
                if (err < bestErr)
                {
                    bestErr = err;
                    bestLc = lc;
                    bestL = largeW;
                    bestS = remS;
                    bestFound = true;
                }
            }
        }

        if (!bestFound)
        {
            bestLc = Math.Max(1, Math.Min(itemCount - 1, w / Math.Max(1, pref + g)));
            bestS = Math.Max(16, Math.Min(maxSmall, (int)Math.Round(w * 0.22f)));
            int avail = Math.Max(bestLc * 40 + 16, w - bestLc * g);
            bestL = Math.Max(40, Math.Min(avail - 16, (avail - bestS) / bestLc));
            bestS = Math.Max(16, w - bestLc * bestL - bestLc * g);
        }

        m.LargeCount = bestLc;
        m.LargeWidth = bestL;
        m.MediumWidth = bestL;
        m.SmallWidth = bestS;
        m.HasMedium = false;
        m.HasSmall = true;
        m.ItemStep = bestL + g;
        m.MaxScroll = Math.Max(0, (itemCount - m.LargeCount) * m.ItemStep);
        return m;
    }

    static float KeylineWidthAtStep(int k, int stepIdx, int maxStep, M3CarouselMetrics m)
    {
        if (k >= stepIdx && k < stepIdx + m.LargeCount)
            return m.LargeWidth;

        if (k < stepIdx)
        {
            int distL = stepIdx - k;
            if (stepIdx == maxStep && distL == 1 && m.HasSmall)
                return m.SmallWidth;
            return 0f;
        }

        int distR = k - (stepIdx + m.LargeCount) + 1;
        if (stepIdx < maxStep && distR == 1 && m.HasSmall)
            return m.SmallWidth;
        return 0f;
    }

    static bool HasStepGapAfter(int k, int stepIdx, int maxStep, int itemCount, M3CarouselMetrics m)
    {
        return k + 1 < itemCount &&
               KeylineWidthAtStep(k, stepIdx, maxStep, m) > 0.5f &&
               KeylineWidthAtStep(k + 1, stepIdx, maxStep, m) > 0.5f;
    }

    public static M3CarouselMetrics ComputeLayout(
        int viewportWidth,
        int itemCount,
        float scrollX,
        M3CarouselSpec spec,
        int originX,
        int originY,
        List<M3CarouselItemLayout> outItems)
    {
        if (outItems != null) outItems.Clear();
        M3CarouselMetrics m = ComputeMetrics(viewportWidth, itemCount, spec);
        if (outItems == null || itemCount <= 0) return m;

        int g = Math.Max(0, spec.ItemSpacing);
        int w = m.ViewportWidth;
        int h = Math.Max(16, spec.ItemHeight);
        int capH = Math.Max(0, spec.CaptionHeight);
        float clampedScroll = Math.Max(0f, Math.Min(m.MaxScroll, scrollX));

        if (m.MaxScroll <= 0 || spec.Strategy == M3CarouselStrategy.Uncontained)
        {
            int step = m.LargeWidth + g;
            for (int k = 0; k < itemCount; k++)
            {
                float fullX = originX + k * step - clampedScroll;
                float visLeft = Math.Max(originX, fullX);
                float visRight = Math.Min(originX + w, fullX + m.LargeWidth);
                if (visRight - visLeft < 4f) continue;

                int fx = (int)Math.Round(fullX);
                int mx = (int)Math.Round(visLeft);
                int mw = Math.Max(4, (int)Math.Round(visRight - visLeft));
                outItems.Add(BuildItemLayout(k, fx, mx, mw, originY, m.LargeWidth, h, capH, spec.CornerRadius));
            }
            return m;
        }

        int maxStep = Math.Max(1, itemCount - m.LargeCount);
        float f = m.ItemStep > 0 ? Math.Max(0f, Math.Min(maxStep, clampedScroll / m.ItemStep)) : 0f;
        int p0 = Math.Min(maxStep, (int)Math.Floor(f));
        int p1 = Math.Min(maxStep, p0 + 1);
        float frac = f - p0;

        float xCursor = originX;
        int firstVis = Math.Max(0, p0 - 2);
        int lastVis = Math.Min(itemCount - 1, p1 + m.LargeCount + 2);

        for (int k = firstVis; k <= lastVis; k++)
        {
            float w0 = KeylineWidthAtStep(k, p0, maxStep, m);
            float w1 = KeylineWidthAtStep(k, p1, maxStep, m);
            float width = w0 + (w1 - w0) * frac;

            float g0 = HasStepGapAfter(k, p0, maxStep, itemCount, m) ? g : 0f;
            float g1 = HasStepGapAfter(k, p1, maxStep, itemCount, m) ? g : 0f;
            float gap = g0 + (g1 - g0) * frac;

            if (width >= 4f)
            {
                int mx = (int)Math.Round(xCursor);
                int rightLim = originX + w;
                int mw = Math.Max(0, Math.Min(rightLim - mx, (int)Math.Round(xCursor + width) - mx));
                if (mw >= 4)
                {
                    int fx = mx + (mw - m.LargeWidth) / 2;
                    outItems.Add(BuildItemLayout(k, fx, mx, mw, originY, m.LargeWidth, h, capH, spec.CornerRadius));
                }
            }
            xCursor += width + gap;
        }

        return m;
    }

    static M3CarouselItemLayout BuildItemLayout(
        int index, int fullX, int maskX, int maskW, int originY, int largeW, int height, int captionH, int baseRadius)
    {
        M3CarouselItemLayout item = new M3CarouselItemLayout();
        item.Index = index;
        item.FullRect = new Rectangle(fullX, originY, largeW, height);
        item.MaskRect = new Rectangle(maskX, originY, maskW, height);
        item.CardBounds = new Rectangle(maskX, originY, maskW, height + captionH);
        float visRatio = largeW > 0 ? Math.Max(0f, Math.Min(1f, maskW / (float)largeW)) : 1f;
        item.VisibleRatio = visRatio;
        // Exact upstream CarouselCaption.kt opacity curve: fade out smoothly below 50% width
        item.CaptionAlpha = Math.Max(0f, Math.Min(1f, (visRatio - 0.50f) * 2.0f));
        item.CaptionWidth = Math.Max(maskW, largeW / 2);
        int maxRad = Math.Max(2, Math.Min(maskW, height) / 2);
        item.CornerRadius = Math.Max(2, Math.Min(baseRadius, maxRad));
        return item;
    }

    public static float SnapScroll(float scrollX, M3CarouselMetrics metrics)
    {
        if (metrics.MaxScroll <= 0 || metrics.ItemStep <= 0) return 0f;
        float snapped = (float)Math.Round(scrollX / metrics.ItemStep) * metrics.ItemStep;
        return Math.Max(0f, Math.Min(metrics.MaxScroll, snapped));
    }

    public static void DrawMaskedImage(Graphics g, Image img, Rectangle maskRect, Rectangle fullRect, int cornerRadius)
    {
        if (g == null || img == null || maskRect.Width <= 1 || maskRect.Height <= 1) return;
        if (maskRect.Width == fullRect.Width && maskRect.Height == fullRect.Height)
        {
            Gfx.DrawRoundImage(g, img, maskRect, cornerRadius);
            return;
        }

        GraphicsState st = g.Save();
        try
        {
            using (GraphicsPath maskClip = Gfx.RoundF(new RectangleF(maskRect.X, maskRect.Y, maskRect.Width, maskRect.Height), cornerRadius))
                g.SetClip(maskClip, CombineMode.Intersect);
            int fullRad = Math.Max(cornerRadius, Math.Min(fullRect.Width, fullRect.Height) / 8);
            Gfx.DrawRoundImage(g, img, fullRect, Math.Min(cornerRadius, fullRad));
        }
        finally
        {
            g.Restore(st);
        }
    }

    public static void DrawStateLayer(Graphics g, Rectangle maskRect, int cornerRadius, bool hover, bool pressed)
    {
        if (g == null || (!hover && !pressed) || maskRect.Width <= 1 || maskRect.Height <= 1) return;
        int alpha = pressed ? 31 : 20;
        using (SolidBrush sb = new SolidBrush(Color.FromArgb(alpha, Theme.Text)))
            Gfx.FillRoundF(g, new RectangleF(maskRect.X, maskRect.Y, maskRect.Width, maskRect.Height), cornerRadius, sb);
    }

    public static void DrawCaption(Graphics g, M3CarouselItemLayout item, string title, string subtitle, int align, Color titleColor, Color subColor)
    {
        if (g == null || item.CaptionAlpha <= 0.02f || item.MaskRect.Width < 18) return;
        int ta = Math.Max(0, Math.Min(255, (int)Math.Round(titleColor.A * item.CaptionAlpha)));
        int sa = Math.Max(0, Math.Min(255, (int)Math.Round(subColor.A * item.CaptionAlpha)));
        if (ta <= 3) return;

        int capW = Math.Max(12, Math.Min(item.MaskRect.Width, item.CaptionWidth));
        Rectangle titleRect = new Rectangle(item.MaskRect.X, item.MaskRect.Bottom + Dimensions.Dp(5), capW, Dimensions.Dp(18));
        Txt.Draw(g, title, Theme.BodyBold, Color.FromArgb(ta, titleColor), titleRect, align);

        if (!string.IsNullOrEmpty(subtitle) && sa > 3)
        {
            Rectangle subRect = new Rectangle(item.MaskRect.X, titleRect.Bottom + 1, capW, Dimensions.Dp(16));
            Txt.Draw(g, subtitle, Theme.Small, Color.FromArgb(sa, subColor), subRect, align);
        }
    }
}
