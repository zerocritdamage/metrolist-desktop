using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

class LargeArt
{
    public Bitmap Bmp;
    public Color SeedColor, Accent, Tint;
    public bool HasColor;
}

// ===============================================================
//  Album art: ID3 (mp3), MP4 (m4a), FLAC, folder images
// ===============================================================
static partial class ArtLoader
{
    static readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>();
    static readonly List<string> thumbOrder = new List<string>();
    static readonly HashSet<string> pending = new HashSet<string>();
    static readonly Dictionary<string, Bitmap> heroes = new Dictionary<string, Bitmap>();
    static readonly List<string> heroOrder = new List<string>();
    static readonly HashSet<string> pendingHero = new HashSet<string>();
    static readonly Dictionary<string, Bitmap> banners = new Dictionary<string, Bitmap>();
    static readonly List<string> bannerOrder = new List<string>();
    static readonly HashSet<string> pendingBanner = new HashSet<string>();
    static readonly Dictionary<int, Bitmap> ph = new Dictionary<int, Bitmap>();
    static readonly Dictionary<string, string> customThumbUrls = new Dictionary<string, string>(StringComparer.Ordinal);
    static readonly List<Bitmap> disposeQueue = new List<Bitmap>();
    static readonly object sync = new object();
    static bool notifyQueued;
    static bool disposeQueued;
    static int missingArtCounter = 0;
    public static volatile bool DisableImages = false;

    public static int MissingArtCounter { get { return missingArtCounter; } }

    public static void LinkTrackArtSource(string srcKey, string targetSrcKey)
    {
        if (string.IsNullOrEmpty(srcKey) || string.IsNullOrEmpty(targetSrcKey)) return;
        lock (sync)
        {
            if (!customThumbUrls.ContainsKey(srcKey) && customThumbUrls.Count >= 2000)
                customThumbUrls.Clear();
            customThumbUrls[srcKey] = targetSrcKey;
        }
    }

    public static void RegisterTrackThumb(string srcKey, string thumbUrl)
    {
        if (string.IsNullOrEmpty(srcKey) || string.IsNullOrEmpty(thumbUrl)) return;
        if (thumbUrl.IndexOf("http", StringComparison.OrdinalIgnoreCase) != 0) return;
        bool isMusicArt = thumbUrl.IndexOf("googleusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                          thumbUrl.IndexOf("ggpht.com", StringComparison.OrdinalIgnoreCase) >= 0;
        lock (sync)
        {
            string prev;
            if (customThumbUrls.TryGetValue(srcKey, out prev))
            {
                bool prevIsMusic = prev.IndexOf("googleusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   prev.IndexOf("ggpht.com", StringComparison.OrdinalIgnoreCase) >= 0;
                if (prevIsMusic && !isMusicArt) return;
            }
            if (!customThumbUrls.ContainsKey(srcKey) && customThumbUrls.Count >= 2000)
                customThumbUrls.Clear();
            customThumbUrls[srcKey] = thumbUrl;
        }
    }

    public static string GetTrackArtUrl(string srcKey)
    {
        if (string.IsNullOrEmpty(srcKey)) return null;
        string mapped = null;
        lock (sync)
        {
            customThumbUrls.TryGetValue(srcKey, out mapped);
        }
        if (string.IsNullOrEmpty(mapped)) return null;
        if (mapped.IndexOf("http", StringComparison.OrdinalIgnoreCase) != 0) return null;
        bool isMusicArt = mapped.IndexOf("googleusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                          mapped.IndexOf("ggpht.com", StringComparison.OrdinalIgnoreCase) >= 0;
        string norm = isMusicArt ? NormalizeGoogleImageUrl(mapped, true) : mapped;
        if (!string.IsNullOrEmpty(norm) && norm.Length > 256)
        {
            int q = norm.IndexOf('?');
            if (q > 0) norm = norm.Substring(0, q);
        }
        if (string.IsNullOrEmpty(norm) || norm.Length > 256) return null;
        return norm;
    }

    static Bitmap ShrinkIfLarger(Bitmap src, int maxW, int maxH)
    {
        if (src == null) return null;
        if (src.Width <= maxW && src.Height <= maxH) return src;
        float scale = Math.Min((float)maxW / Math.Max(1, src.Width), (float)maxH / Math.Max(1, src.Height));
        int nw = Math.Max(1, (int)Math.Round(src.Width * scale));
        int nh = Math.Max(1, (int)Math.Round(src.Height * scale));
        Bitmap dst = new Bitmap(nw, nh, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, new Rectangle(0, 0, nw, nh), new Rectangle(0, 0, src.Width, src.Height), GraphicsUnit.Pixel);
        }
        try { src.Dispose(); } catch { }
        return dst;
    }

    static void TouchOrderLocked(List<string> order, string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        int idx = order.IndexOf(key);
        if (idx >= 0)
        {
            if (idx == order.Count - 1) return;
            order.RemoveAt(idx);
        }
        order.Add(key);
    }

    public static void EnqueueDispose(Bitmap bmp)
    {
        if (bmp == null) return;
        lock (sync)
        {
            EnqueueDisposeLocked(bmp);
        }
    }

    static bool IsSharedPlaceholderLocked(Bitmap bmp)
    {
        if (bmp == null) return false;
        if (object.ReferenceEquals(bmp, phLarge)) return true;
        foreach (Bitmap p in ph.Values)
            if (object.ReferenceEquals(bmp, p)) return true;
        return false;
    }

    static void EnqueueDisposeLocked(Bitmap bmp)
    {
        if (bmp == null || IsSharedPlaceholderLocked(bmp)) return;
        if (!disposeQueue.Contains(bmp)) disposeQueue.Add(bmp);
        if (!disposeQueued)
        {
            try
            {
                System.Windows.Forms.FormCollection forms = System.Windows.Forms.Application.OpenForms;
                if (forms != null && forms.Count > 0)
                {
                    System.Windows.Forms.Form f = forms[0];
                    if (f != null && !f.IsDisposed && f.IsHandleCreated)
                    {
                        disposeQueued = true;
                        f.BeginInvoke(new Action(DrainDisposeQueue));
                    }
                }
            }
            catch { disposeQueued = false; }
        }
    }

    public static void DrainDisposeQueue()
    {
        Bitmap[] batch = null;
        lock (sync)
        {
            disposeQueued = false;
            if (disposeQueue.Count > 0)
            {
                batch = disposeQueue.ToArray();
                disposeQueue.Clear();
            }
        }
        if (batch == null) return;
        for (int i = 0; i < batch.Length; i++)
        {
            try { if (batch[i] != null) batch[i].Dispose(); } catch { }
        }
    }

    static void PutCacheLocked(Dictionary<string, Bitmap> map, List<string> order, string key, Bitmap value, int maxCount)
    {
        if (string.IsNullOrEmpty(key)) return;
        Bitmap old;
        if (map.TryGetValue(key, out old) && old != null && !object.ReferenceEquals(old, value))
            EnqueueDisposeLocked(old);
        map[key] = value;
        TouchOrderLocked(order, key);
        while (order.Count > maxCount)
        {
            string evict = order[0];
            order.RemoveAt(0);
            Bitmap evictBmp;
            if (map.TryGetValue(evict, out evictBmp))
            {
                map.Remove(evict);
                if (evictBmp != null) EnqueueDisposeLocked(evictBmp);
            }
        }
    }

    static void ClearCacheLocked(Dictionary<string, Bitmap> map, List<string> order, int keepCount)
    {
        while (order.Count > keepCount)
        {
            string evict = order[0];
            order.RemoveAt(0);
            Bitmap evictBmp;
            if (map.TryGetValue(evict, out evictBmp))
            {
                map.Remove(evict);
                if (evictBmp != null) EnqueueDisposeLocked(evictBmp);
            }
        }
        if (keepCount == 0 && map.Count > 0)
        {
            foreach (Bitmap b in map.Values)
                if (b != null) EnqueueDisposeLocked(b);
            map.Clear();
            order.Clear();
        }
    }

    public static void TrimCaches(bool dropLarge)
    {
        lock (sync)
        {
            ClearCacheLocked(thumbs, thumbOrder, dropLarge ? 32 : 72);
            if (dropLarge)
            {
                ClearCacheLocked(heroes, heroOrder, 0);
                ClearCacheLocked(banners, bannerOrder, 0);
            }
            else
            {
                ClearCacheLocked(heroes, heroOrder, 4);
                ClearCacheLocked(banners, bannerOrder, 1);
            }
        }
    }

    public static void TrimLargeBitmapsOnly()
    {
        lock (sync)
        {
            ClearCacheLocked(heroes, heroOrder, 0);
            ClearCacheLocked(banners, bannerOrder, 0);
        }
    }

    public static void ClearInMemoryArt()
    {
        lock (sync)
        {
            ClearCacheLocked(thumbs, thumbOrder, 0);
            ClearCacheLocked(heroes, heroOrder, 0);
            ClearCacheLocked(banners, bannerOrder, 0);
            pending.Clear();
            pendingHero.Clear();
            pendingBanner.Clear();
        }
    }

#if METROLIST_DEV
    static long SumMapBitmapBytesLocked(Dictionary<string, Bitmap> map)
    {
        long bytes = 0L;
        foreach (Bitmap b in map.Values)
        {
            if (b == null) continue;
            try { bytes += (long)b.Width * b.Height * 4L; } catch { }
        }
        return bytes;
    }

    public static void GetCacheStats(out int thumbCount, out int heroCount, out int bannerCount, out int pendingCount, out long estBytes)
    {
        lock (sync)
        {
            thumbCount = thumbs.Count;
            heroCount = heroes.Count;
            bannerCount = banners.Count;
            pendingCount = pending.Count + pendingHero.Count + pendingBanner.Count;
            estBytes = SumMapBitmapBytesLocked(thumbs) + SumMapBitmapBytesLocked(heroes) + SumMapBitmapBytesLocked(banners);
        }
    }
#endif

    public static void InvalidateKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        lock (sync)
        {
            Bitmap b;
            if (thumbs.TryGetValue(key, out b)) { thumbs.Remove(key); if (b != null) EnqueueDisposeLocked(b); }
            thumbOrder.Remove(key);
            if (heroes.TryGetValue(key, out b)) { heroes.Remove(key); if (b != null) EnqueueDisposeLocked(b); }
            heroOrder.Remove(key);
            if (banners.TryGetValue(key, out b)) { banners.Remove(key); if (b != null) EnqueueDisposeLocked(b); }
            bannerOrder.Remove(key);
            pending.Remove(key);
            pendingHero.Remove(key);
            pendingBanner.Remove(key);
        }
    }

    public static Control UI;
    public static Action ThumbLoaded;
    static int prefetchBatchGen = 0;
    public static void Prefetch(string path) { if (!DisableImages && !string.IsNullOrEmpty(path)) GetThumb(path); }

    public static void PrefetchBatch(List<string> keys, int warmMemoryCount, bool notifyUi)
    {
        if (DisableImages || keys == null || keys.Count == 0) return;
        List<string> batch = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < keys.Count; i++)
        {
            string k = keys[i];
            if (string.IsNullOrEmpty(k) || !seen.Add(k)) continue;
            batch.Add(k);
            if (batch.Count >= 72) break;
        }
        if (batch.Count == 0) return;
        int memCap = Math.Max(0, Math.Min(Math.Min(28, batch.Count), warmMemoryCount));
        int myGen = Interlocked.Increment(ref prefetchBatchGen);
        int nextIdx = -1;
        int workers = Math.Min(2, batch.Count);
        for (int w = 0; w < workers; w++)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                while (Interlocked.CompareExchange(ref prefetchBatchGen, 0, 0) == myGen)
                {
                    int idx = Interlocked.Increment(ref nextIdx);
                    if (idx >= batch.Count) break;
                    string key = batch[idx];
                    if (idx < memCap)
                    {
                        bool shouldLoad = false;
                        lock (sync)
                        {
                            if (thumbs.ContainsKey(key))
                                TouchOrderLocked(thumbOrder, key);
                            else if (!pending.Contains(key))
                            {
                                pending.Add(key);
                                shouldLoad = true;
                            }
                        }
                        if (!shouldLoad) continue;
                        Bitmap result = null;
                        try
                        {
                            using (Image img = LoadSourceImage(key, false, 256))
                            {
                                if (img != null)
                                    result = Square(img, 120);
                            }
                        }
                        catch { result = null; }
                        result = ShrinkIfLarger(result, 200, 200);
                        lock (sync)
                        {
                            PutCacheLocked(thumbs, thumbOrder, key, result, 48);
                            pending.Remove(key);
                        }
                        if (notifyUi) Notify();
                    }
                    else
                    {
                        bool skipDisk;
                        lock (sync) { skipDisk = thumbs.ContainsKey(key) || pending.Contains(key); }
                        if (skipDisk) continue;
                        WarmDiskThumb(key);
                    }
                }
            });
        }
    }

    public static bool IsLoading(string key)
    {
        if (DisableImages || string.IsNullOrEmpty(key)) return false;
        lock (sync)
        {
            if (pending.Contains(key)) return true;
            return !thumbs.ContainsKey(key);
        }
    }

    public static bool IsHeroLoading(string key)
    {
        if (DisableImages || string.IsNullOrEmpty(key)) return false;
        lock (sync)
        {
            if (pendingHero.Contains(key)) return true;
            return !heroes.ContainsKey(key);
        }
    }

    public static bool IsBannerLoading(string key)
    {
        if (DisableImages || string.IsNullOrEmpty(key)) return false;
        lock (sync)
        {
            if (pendingBanner.Contains(key)) return true;
            return !banners.ContainsKey(key);
        }
    }

    public static Bitmap GetHero(string path)
    {
        if (DisableImages || string.IsNullOrEmpty(path)) return null;
        lock (sync)
        {
            Bitmap b;
            if (heroes.TryGetValue(path, out b))
            {
                TouchOrderLocked(heroOrder, path);
                return b;
            }
            if (!pendingHero.Contains(path))
            {
                pendingHero.Add(path);
                ThreadPool.QueueUserWorkItem(LoadHero, path);
            }
        }
        Interlocked.Increment(ref missingArtCounter);
        return GetThumb(path);
    }

    public static Bitmap GetBanner(string path)
    {
        if (DisableImages || string.IsNullOrEmpty(path)) return null;
        lock (sync)
        {
            Bitmap b;
            if (banners.TryGetValue(path, out b)) return b;
            if (!pendingBanner.Contains(path))
            {
                pendingBanner.Add(path);
                ThreadPool.QueueUserWorkItem(LoadBanner, path);
            }
        }
        Interlocked.Increment(ref missingArtCounter);
        return GetHero(path);
    }

    static void LoadHero(object o)
    {
        string path = (string)o;
        Bitmap result = null;
        try
        {
            using (Image img = LoadSourceImage(path, true, 512))
            {
                if (img != null)
                {
                    int s = Math.Max(320, Math.Min(Math.Min(img.Width, img.Height), 720));
                    result = Square(img, s);
                }
            }
        }
        catch { result = null; }
        result = ShrinkIfLarger(result, 384, 384);
        lock (sync)
        {
            PutCacheLocked(heroes, heroOrder, path, result, 8);
            pendingHero.Remove(path);
        }
        Notify();
    }

    static void LoadBanner(object o)
    {
        string path = (string)o;
        Bitmap result = null;
        try
        {
            using (Image img = LoadSourceImage(path, true, 720))
            {
                if (img != null)
                {
                    int w = img.Width;
                    int h = img.Height;
                    if (w > 0 && h > 0)
                    {
                        if (w > 1200)
                        {
                            h = Math.Max(1, (int)Math.Round(h * (1200.0 / w)));
                            w = 1200;
                        }
                        if (h > 900)
                        {
                            w = Math.Max(1, (int)Math.Round(w * (900.0 / h)));
                            h = 900;
                        }
                        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(img, new Rectangle(0, 0, w, h), new Rectangle(0, 0, img.Width, img.Height), GraphicsUnit.Pixel);
                        }
                        result = bmp;
                    }
                }
            }
        }
        catch { result = null; }
        result = ShrinkIfLarger(result, 720, 540);
        lock (sync)
        {
            PutCacheLocked(banners, bannerOrder, path, result, 1);
            pendingBanner.Remove(path);
        }
        Notify();
    }

    public static Bitmap GetThumb(string path)
    {
        if (DisableImages) return null;
        lock (sync)
        {
            Bitmap b;
            if (thumbs.TryGetValue(path, out b))
            {
                TouchOrderLocked(thumbOrder, path);
                return b;
            }
            if (!pending.Contains(path))
            {
                pending.Add(path);
                ThreadPool.QueueUserWorkItem(LoadThumb, path);
            }
        }
        Interlocked.Increment(ref missingArtCounter);
        return null;
    }

    static void LoadThumb(object o)
    {
        string path = (string)o;
        Bitmap result = null;
        try
        {
            using (Image img = LoadSourceImage(path, false, 256))
            {
                if (img != null)
                    result = Square(img, 120);
            }
        }
        catch { result = null; }
        result = ShrinkIfLarger(result, 200, 200);
        lock (sync)
        {
            PutCacheLocked(thumbs, thumbOrder, path, result, 96);
            pending.Remove(path);
        }
        Notify();
    }

    static void Notify()
    {
        lock (sync)
        {
            if (notifyQueued) return;
            notifyQueued = true;
        }
        try
        {
            UI.BeginInvoke(new Action(delegate
            {
                lock (sync) { notifyQueued = false; }
                if (ThumbLoaded != null) ThumbLoaded();
            }));
        }
        catch { lock (sync) { notifyQueued = false; } }
    }

    public static void LoadLarge(string path, Action<LargeArt> done)
    {
        if (DisableImages)
        {
            if (done != null) done(null);
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            LargeArt la = null;
            try
            {
                using (Image img = LoadSourceImage(path, true, 512))
                {
                    if (img != null)
                    {
                        la = new LargeArt();
                        int s = Math.Min(Math.Min(img.Width, img.Height), 480);
                        la.Bmp = Square(img, s);
                        bool hasCol;
                        la.SeedColor = MaterialColor.ExtractSeedColor(la.Bmp, out hasCol);
                        la.HasColor = hasCol;
                        la.Accent = la.SeedColor;
                        la.Tint = la.SeedColor;
                    }
                }
            }
            catch { la = null; }
            done(la);
        });
    }
}
