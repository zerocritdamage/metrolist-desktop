using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static partial class Gfx
{
    internal static Rectangle CropSrcRect(Image img, Rectangle dest)
    {
        if (img == null || img.Width <= 0 || img.Height <= 0 || dest.Width <= 0 || dest.Height <= 0)
            return new Rectangle(0, 0, img != null ? img.Width : 1, img != null ? img.Height : 1);
        float srcAspect = (float)img.Width / img.Height;
        float dstAspect = (float)dest.Width / dest.Height;
        if (Math.Abs(srcAspect - dstAspect) < 0.02f)
            return new Rectangle(0, 0, img.Width, img.Height);
        if (srcAspect > dstAspect)
        {
            int newW = Math.Max(1, (int)Math.Round(img.Height * dstAspect));
            int x = (img.Width - newW) / 2;
            return new Rectangle(x, 0, newW, img.Height);
        }
        else
        {
            int newH = Math.Max(1, (int)Math.Round(img.Width / dstAspect));
            int y = (img.Height - newH) / 2;
            return new Rectangle(0, y, img.Width, newH);
        }
    }

    public static void DrawBitmapAlpha(Graphics g, Image img, Rectangle dest, Rectangle src, float alpha)
    {
        if (g == null || img == null || alpha <= 0.003f || dest.Width <= 0 || dest.Height <= 0 || src.Width <= 0 || src.Height <= 0)
            return;
        if (alpha >= 0.999f)
        {
            g.DrawImage(img, dest, src, GraphicsUnit.Pixel);
            return;
        }
        using (ImageAttributes ia = new ImageAttributes())
        {
            ColorMatrix cm = new ColorMatrix();
            cm.Matrix33 = Math.Max(0f, Math.Min(1f, alpha));
            ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
            g.DrawImage(img, dest, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
        }
    }

    static void DrawCachedRoundBitmap(Graphics g, Bitmap bmp, Rectangle r, float alpha)
    {
        if (alpha >= 0.999f)
            g.DrawImageUnscaled(bmp, r.X, r.Y);
        else
            DrawBitmapAlpha(g, bmp, r, new Rectangle(0, 0, r.Width, r.Height), alpha);
    }

    public static void DrawRoundImage(Graphics g, Image img, Rectangle r, int rad)
    {
        DrawRoundImageAlpha(g, img, r, rad, 1f);
    }

    public static void DrawAntiAliasedRoundBitmap(Graphics g, Bitmap src, Rectangle dest, float radius)
    {
        if (g == null || src == null || dest.Width <= 1 || dest.Height <= 1) return;
        GraphicsState st = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            using (TextureBrush tb = new TextureBrush(src, WrapMode.Clamp))
            {
                tb.TranslateTransform(dest.X, dest.Y);
                if (src.Width != dest.Width || src.Height != dest.Height)
                    tb.ScaleTransform((float)dest.Width / src.Width, (float)dest.Height / src.Height);
                RectangleF rf = new RectangleF(dest.X, dest.Y, dest.Width, dest.Height);
                bool isCircle = Math.Abs(rf.Width - rf.Height) <= 1.5f && radius >= Math.Min(rf.Width, rf.Height) / 2f - 0.5f;
                if (isCircle)
                    g.FillEllipse(tb, rf);
                else
                    using (GraphicsPath gp = RoundF(rf, radius))
                        g.FillPath(tb, gp);
            }
        }
        finally
        {
            g.Restore(st);
        }
    }

    private sealed class RoundThumbCacheEntry
    {
        public Image Source;
        public int SrcX, SrcY, SrcW, SrcH, Width, Height, Radius;
        public Bitmap Bmp;
        public IntPtr HBitmap;
        public LinkedListNode<string> Node;
        public bool IsFast;
        public long ByteSize;
    }

    private static void DisposeRoundThumbEntry(RoundThumbCacheEntry entry)
    {
        if (entry == null) return;
        DeleteHBitmap(ref entry.HBitmap);
        if (entry.Bmp != null) ArtLoader.EnqueueDispose(entry.Bmp);
    }

    private const int MaxRoundThumbEntries = 128;
    private const long MaxRoundThumbBytes = 6L * 1024L * 1024L;
    private static long roundThumbBytes = 0L;

#if METROLIST_DEV
    public static void GetCacheStats(out int roundCount, out long roundBytes, out int polyCount, out int artistPolyCount)
    {
        roundCount = roundThumbCache.Count;
        roundBytes = roundThumbBytes;
        polyCount = polyScaledCache.Count;
        artistPolyCount = artistPolyCache.Count;
    }
#endif
    public static bool FastScrollQuality = false;
    public static bool PendingHqUpgrade = false;
    private static bool hqBudgetActive = false;
    private static int hqUpgradeBudget = 0;

    public static void BeginPaintFrame(bool fastScroll, bool useHqBudget)
    {
        FastScrollQuality = fastScroll;
        hqBudgetActive = useHqBudget;
        hqUpgradeBudget = fastScroll ? 0 : 2;
        PendingHqUpgrade = false;
    }

    public static void EndPaintFrame(bool prevFastScroll)
    {
        FastScrollQuality = prevFastScroll;
        hqBudgetActive = false;
    }
    private static readonly Dictionary<string, RoundThumbCacheEntry> roundThumbCache = new Dictionary<string, RoundThumbCacheEntry>(MaxRoundThumbEntries);
    private static readonly LinkedList<string> roundThumbOrder = new LinkedList<string>();

    private static Bitmap CreateScaledCopy(Image img, Rectangle src, int w, int h)
    {
        if (Direct2DEngine.IsActive && (long)w * h >= 12000L)
        {
            Bitmap srcBmp = img as Bitmap;
            Bitmap gpuScaled = srcBmp != null ? Direct2DEngine.TryScaleBitmap(srcBmp, src, w, h) : null;
            if (gpuScaled != null) return gpuScaled;
        }
        Bitmap scaled = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (Graphics sg = Graphics.FromImage(scaled))
        using (ImageAttributes wrapIa = new ImageAttributes())
        {
            wrapIa.SetWrapMode(WrapMode.TileFlipXY);
            sg.SmoothingMode = SmoothingMode.HighQuality;
            sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
            sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
            sg.CompositingQuality = CompositingQuality.HighQuality;
            sg.DrawImage(img, new Rectangle(0, 0, w, h), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, wrapIa);
        }
        return scaled;
    }

    private static RoundThumbCacheEntry GetOrBuildRoundEntry(Image img, Rectangle src, int w, int h, int rad)
    {
        if (img == null || src.Width <= 0 || src.Height <= 0 || rad <= 0 || w <= 1 || h <= 1 || w > 960 || h > 960 || (long)w * h > 650000L)
            return null;

        string key = string.Concat(
            RuntimeHelpers.GetHashCode(img).ToString(), "|",
            src.X.ToString(), ",", src.Y.ToString(), ",", src.Width.ToString(), ",", src.Height.ToString(), "|",
            w.ToString(), "x", h.ToString(), "|", rad.ToString());
        RoundThumbCacheEntry cached;
        if (roundThumbCache.TryGetValue(key, out cached) &&
            cached != null && cached.Bmp != null &&
            object.ReferenceEquals(cached.Source, img) &&
            cached.SrcX == src.X && cached.SrcY == src.Y && cached.SrcW == src.Width && cached.SrcH == src.Height &&
            cached.Width == w && cached.Height == h && cached.Radius == rad)
        {
            if (!cached.IsFast || FastScrollQuality)
            {
                if (cached.Node != null && cached.Node != roundThumbOrder.Last)
                {
                    roundThumbOrder.Remove(cached.Node);
                    roundThumbOrder.AddLast(cached.Node);
                }
                return cached;
            }
            if (hqBudgetActive && hqUpgradeBudget <= 0)
            {
                PendingHqUpgrade = true;
                if (cached.Node != null && cached.Node != roundThumbOrder.Last)
                {
                    roundThumbOrder.Remove(cached.Node);
                    roundThumbOrder.AddLast(cached.Node);
                }
                return cached;
            }
        }

        bool buildFast = FastScrollQuality || (hqBudgetActive && hqUpgradeBudget <= 0);
        if (buildFast)
        {
            if (!FastScrollQuality && hqBudgetActive) PendingHqUpgrade = true;
        }
        else if (hqBudgetActive)
        {
            hqUpgradeBudget--;
        }

        Bitmap bmp = null;
        bool builtWithGpu = false;
        try
        {
            if (!buildFast && Direct2DEngine.IsActive && (long)w * h >= 12000L)
            {
                Bitmap srcBmp = img as Bitmap;
                bool isCircle = Math.Abs(w - h) <= 1 && rad >= Math.Min(w, h) / 2;
                bmp = srcBmp != null ? Direct2DEngine.TryBuildRoundedBitmap(srcBmp, src, w, h, rad, isCircle) : null;
                if (bmp != null)
                    builtWithGpu = true;
            }
            if (bmp == null)
            {
                bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                if (buildFast)
                {
                    using (Graphics bg = Graphics.FromImage(bmp))
                    {
                        bg.SmoothingMode = SmoothingMode.AntiAlias;
                        bg.InterpolationMode = InterpolationMode.Bilinear;
                        bg.CompositingMode = CompositingMode.SourceOver;
                        bg.CompositingQuality = CompositingQuality.HighSpeed;
                        bg.Clear(Color.Transparent);
                        RectangleF rf = new RectangleF(0f, 0f, w, h);
                        bool isCircle = Math.Abs(rf.Width - rf.Height) <= 1.5f && rad >= Math.Min(rf.Width, rf.Height) / 2f - 0.5f;
                        using (GraphicsPath gpFast = new GraphicsPath())
                        {
                            if (isCircle)
                                gpFast.AddEllipse(rf);
                            else
                            {
                                using (GraphicsPath p = RoundF(rf, rad))
                                    gpFast.AddPath(p, false);
                            }
                            bg.SetClip(gpFast, CombineMode.Intersect);
                            bg.DrawImage(img, new Rectangle(0, 0, w, h), src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel);
                        }
                    }
                }
                else
                {
                    Rectangle scaledSrc = new Rectangle(0, 0, w, h);
                    using (Bitmap scaled = CreateScaledCopy(img, src, w, h))
                    using (Graphics bg = Graphics.FromImage(bmp))
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        bg.SmoothingMode = SmoothingMode.AntiAlias;
                        bg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        bg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        bg.CompositingMode = CompositingMode.SourceOver;
                        bg.CompositingQuality = CompositingQuality.HighQuality;
                        bg.Clear(Color.Transparent);
                        using (TextureBrush tb = new TextureBrush(scaled, scaledSrc, ia))
                        {
                            RectangleF rf = new RectangleF(0f, 0f, w, h);
                            bool isCircle = Math.Abs(rf.Width - rf.Height) <= 1.5f && rad >= Math.Min(rf.Width, rf.Height) / 2f - 0.5f;
                            if (isCircle)
                                bg.FillEllipse(tb, rf);
                            else
                                using (GraphicsPath p = RoundF(rf, rad))
                                    bg.FillPath(tb, p);
                        }
                    }
                }
            }

            long entryBytes = (long)w * h * 4L;
            if (cached != null)
            {
                if (cached.Node != null) roundThumbOrder.Remove(cached.Node);
                roundThumbBytes = Math.Max(0L, roundThumbBytes - cached.ByteSize);
                DisposeRoundThumbEntry(cached);
                roundThumbCache.Remove(key);
            }
            long capBytes = Anim.EcoMode ? (3L * 1024L * 1024L) : MaxRoundThumbBytes;
            while ((roundThumbCache.Count >= MaxRoundThumbEntries || roundThumbBytes + entryBytes > capBytes) && roundThumbOrder.First != null)
            {
                string oldest = roundThumbOrder.First.Value;
                roundThumbOrder.RemoveFirst();
                RoundThumbCacheEntry dead;
                if (roundThumbCache.TryGetValue(oldest, out dead))
                {
                    roundThumbCache.Remove(oldest);
                    if (dead != null)
                    {
                        roundThumbBytes = Math.Max(0L, roundThumbBytes - dead.ByteSize);
                        DisposeRoundThumbEntry(dead);
                    }
                }
            }
            RoundThumbCacheEntry entry = new RoundThumbCacheEntry();
            entry.Source = img;
            entry.SrcX = src.X; entry.SrcY = src.Y; entry.SrcW = src.Width; entry.SrcH = src.Height;
            entry.Width = w; entry.Height = h; entry.Radius = rad;
            entry.Bmp = bmp;
            entry.IsFast = !builtWithGpu && buildFast;
            entry.ByteSize = entryBytes;
            entry.Node = roundThumbOrder.AddLast(key);
            roundThumbCache[key] = entry;
            roundThumbBytes += entryBytes;
            return entry;
        }
        catch
        {
            if (bmp != null) ArtLoader.EnqueueDispose(bmp);
            return null;
        }
    }

    public static void DrawRoundImageAlpha(Graphics g, Image img, Rectangle r, int rad, float alpha)
    {
        if (img == null || alpha <= 0.003f || r.Width <= 1 || r.Height <= 1) return;
        Rectangle src = Rectangle.Intersect(CropSrcRect(img, r), new Rectangle(0, 0, img.Width, img.Height));
        if (src.Width <= 0 || src.Height <= 0) return;

        if (rad > 0)
        {
            RoundThumbCacheEntry cachedEntry = GetOrBuildRoundEntry(img, src, r.Width, r.Height, rad);
            if (cachedEntry != null && cachedEntry.Bmp != null)
            {
                DrawCachedRoundBitmap(g, cachedEntry.Bmp, r, alpha);
                return;
            }
        }

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = FastScrollQuality ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = FastScrollQuality ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;

        using (ImageAttributes ia = new ImageAttributes())
        {
            ia.SetWrapMode(WrapMode.TileFlipXY);
            if (alpha < 0.999f)
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = Math.Min(1f, alpha);
                ia.SetColorMatrix(cm);
            }

            if (rad <= 0)
            {
                g.SetClip(r, CombineMode.Intersect);
                g.DrawImage(img, r, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            else
            {
                bool preScale = !FastScrollQuality && r.Width <= 960 && r.Height <= 960 && (src.Width > r.Width * 1.15f || src.Height > r.Height * 1.15f);
                Bitmap scaled = preScale ? CreateScaledCopy(img, src, r.Width, r.Height) : null;
                try
                {
                    Image brushImg = scaled != null ? (Image)scaled : img;
                    Rectangle brushSrc = scaled != null ? new Rectangle(0, 0, r.Width, r.Height) : src;
                    using (TextureBrush tb = new TextureBrush(brushImg, brushSrc, ia))
                    {
                        tb.TranslateTransform(r.X, r.Y);
                        if (scaled == null)
                            tb.ScaleTransform(r.Width / (float)src.Width, r.Height / (float)src.Height);
                        RectangleF rf = new RectangleF(r.X, r.Y, r.Width, r.Height);
                        bool isCircle = Math.Abs(rf.Width - rf.Height) <= 1.5f && rad >= Math.Min(rf.Width, rf.Height) / 2f - 0.5f;
                        if (isCircle)
                            g.FillEllipse(tb, rf);
                        else
                            using (GraphicsPath p = RoundF(rf, rad))
                                g.FillPath(tb, p);
                    }
                }
                finally
                {
                    if (scaled != null) scaled.Dispose();
                }
            }
        }
        g.Restore(st);
    }

    /// <summary>
    /// Draws a rounded image scaled cleanly from its settled cached bitmap into destRect,
    /// avoiding per-frame roundThumbCache misses during size morph animations.
    /// </summary>
    public static void DrawScaledRoundImageAlpha(Graphics g, Image img, Rectangle cacheRect, int cacheRad, Rectangle destRect, int destRad, float alpha)
    {
        if (g == null || img == null || alpha <= 0.003f || destRect.Width <= 1 || destRect.Height <= 1) return;
        if (cacheRect.Width <= 1 || cacheRect.Height <= 1 || cacheRad <= 0)
        {
            DrawRoundImageAlpha(g, img, destRect, destRad, alpha);
            return;
        }
        Rectangle src = Rectangle.Intersect(CropSrcRect(img, cacheRect), new Rectangle(0, 0, img.Width, img.Height));
        if (src.Width <= 0 || src.Height <= 0) return;

        RoundThumbCacheEntry entry = GetOrBuildRoundEntry(img, src, cacheRect.Width, cacheRect.Height, cacheRad);
        Bitmap cachedBmp = entry != null ? entry.Bmp : null;
        if (cachedBmp == null)
        {
            DrawRoundImageAlpha(g, img, destRect, destRad, alpha);
            return;
        }

        if (destRad <= 0)
        {
            DrawBitmapAlpha(g, cachedBmp, destRect, new Rectangle(0, 0, cachedBmp.Width, cachedBmp.Height), alpha);
            return;
        }

        if (entry.HBitmap == IntPtr.Zero)
            entry.HBitmap = CreatePArgbHBitmap(cachedBmp);
        byte aByte = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(alpha * 255f)));
        if (entry.HBitmap != IntPtr.Zero &&
            TryAlphaBlendHBitmap(g, entry.HBitmap, cachedBmp.Width, cachedBmp.Height, destRect, new Rectangle(0, 0, cachedBmp.Width, cachedBmp.Height), aByte, true))
        {
            return;
        }

        GraphicsState st = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;

            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                if (alpha < 0.999f)
                {
                    ColorMatrix cm = new ColorMatrix();
                    cm.Matrix33 = Math.Max(0f, Math.Min(1f, alpha));
                    ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                }
                Rectangle bmpRect = new Rectangle(0, 0, cachedBmp.Width, cachedBmp.Height);
                using (TextureBrush tb = new TextureBrush(cachedBmp, bmpRect, ia))
                {
                    tb.TranslateTransform(destRect.X, destRect.Y);
                    tb.ScaleTransform(destRect.Width / (float)cachedBmp.Width, destRect.Height / (float)cachedBmp.Height);
                    RectangleF rf = new RectangleF(destRect.X, destRect.Y, destRect.Width, destRect.Height);
                    using (GraphicsPath p = RoundF(rf, destRad))
                        g.FillPath(tb, p);
                }
            }
        }
        finally
        {
            g.Restore(st);
        }
    }

    public static void TrimRoundedThumbCache()
    {
        if (roundThumbCache.Count == 0) return;
        foreach (RoundThumbCacheEntry e in roundThumbCache.Values)
            DisposeRoundThumbEntry(e);
        roundThumbCache.Clear();
        roundThumbOrder.Clear();
        roundThumbBytes = 0L;
    }

    public static Bitmap BlurBitmapFast(Bitmap src, int targetSize, int blurPasses)
    {
        if (src == null || src.Width <= 1 || src.Height <= 1) return null;
        int maxSide = Direct2DEngine.IsActive ? 256 : 192;
        int side = Math.Max(16, Math.Min(maxSide, targetSize));
        if (Direct2DEngine.IsActive)
        {
            float stdDev = Math.Max(2.5f, (side / 140f) * (2.6f * Math.Max(1, blurPasses)));
            Bitmap gpuBlur = Direct2DEngine.TryBlurBitmap(src, side, stdDev);
            if (gpuBlur != null) return gpuBlur;
        }
        Bitmap small = new Bitmap(side, side, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(small))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(src, new Rectangle(0, 0, side, side));
        }

        BitmapData bd = null;
        try
        {
            bd = small.LockBits(new Rectangle(0, 0, side, side), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int stride = Math.Abs(bd.Stride);
            byte[] buf = new byte[stride * side];
            byte[] tmp = new byte[stride * side];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            int rad = Math.Max(2, side / 12);

            for (int pass = 0; pass < blurPasses; pass++)
            {
                // Horizontal pass
                for (int y = 0; y < side; y++)
                {
                    int rowOff = y * stride;
                    int sr = 0, sg = 0, sb = 0, sa = 0;
                    int win = rad * 2 + 1;
                    for (int k = -rad; k <= rad; k++)
                    {
                        int xk = Math.Max(0, Math.Min(side - 1, k));
                        int o = rowOff + xk * 4;
                        sb += buf[o]; sg += buf[o + 1]; sr += buf[o + 2]; sa += buf[o + 3];
                    }
                    for (int x = 0; x < side; x++)
                    {
                        int o = rowOff + x * 4;
                        tmp[o] = (byte)(sb / win);
                        tmp[o + 1] = (byte)(sg / win);
                        tmp[o + 2] = (byte)(sr / win);
                        tmp[o + 3] = (byte)(sa / win);

                        int xOut = Math.Max(0, x - rad);
                        int xIn = Math.Min(side - 1, x + rad + 1);
                        int oOut = rowOff + xOut * 4;
                        int oIn = rowOff + xIn * 4;
                        sb += buf[oIn] - buf[oOut];
                        sg += buf[oIn + 1] - buf[oOut + 1];
                        sr += buf[oIn + 2] - buf[oOut + 2];
                        sa += buf[oIn + 3] - buf[oOut + 3];
                    }
                }
                // Vertical pass
                for (int x = 0; x < side; x++)
                {
                    int sr = 0, sg = 0, sb = 0, sa = 0;
                    int win = rad * 2 + 1;
                    for (int k = -rad; k <= rad; k++)
                    {
                        int yk = Math.Max(0, Math.Min(side - 1, k));
                        int o = yk * stride + x * 4;
                        sb += tmp[o]; sg += tmp[o + 1]; sr += tmp[o + 2]; sa += tmp[o + 3];
                    }
                    for (int y = 0; y < side; y++)
                    {
                        int o = y * stride + x * 4;
                        buf[o] = (byte)(sb / win);
                        buf[o + 1] = (byte)(sg / win);
                        buf[o + 2] = (byte)(sr / win);
                        buf[o + 3] = (byte)(sa / win);

                        int yOut = Math.Max(0, y - rad);
                        int yIn = Math.Min(side - 1, y + rad + 1);
                        int oOut = yOut * stride + x * 4;
                        int oIn = yIn * stride + x * 4;
                        sb += tmp[oIn] - tmp[oOut];
                        sg += tmp[oIn + 1] - tmp[oOut + 1];
                        sr += tmp[oIn + 2] - tmp[oOut + 2];
                        sa += tmp[oIn + 3] - tmp[oOut + 3];
                    }
                }
            }
            Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
        }
        finally
        {
            if (bd != null) small.UnlockBits(bd);
        }
        return small;
    }
}
