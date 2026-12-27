using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static partial class ArtLoader
{
    static Image LoadSourceImage(string path, bool large, int shellSize)
    {
        if (string.IsNullOrEmpty(path)) return null;
        byte[] data = ExtractArt(path, large);
        if (data != null && data.Length > 0)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(data))
                using (Image decoded = Image.FromStream(ms))
                {
                    if (decoded != null && decoded.Width > 0 && decoded.Height > 0)
                    {
                        Bitmap copy = new Bitmap(decoded.Width, decoded.Height, PixelFormat.Format32bppPArgb);
                        using (Graphics g = Graphics.FromImage(copy))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.DrawImage(decoded, 0, 0, decoded.Width, decoded.Height);
                        }
                        return copy;
                    }
                }
            }
            catch { }
        }
        if (!path.StartsWith("yt:", StringComparison.Ordinal) &&
            !path.StartsWith("url:", StringComparison.Ordinal) &&
            !path.StartsWith("img:", StringComparison.Ordinal))
        {
            try
            {
                if (File.Exists(path))
                    return TryLoadShellThumbnail(path, shellSize);
            }
            catch { }
        }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NATIVE_SIZE
    {
        public int cx;
        public int cy;
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage([In] NATIVE_SIZE size, [In] int flags, out IntPtr phbm);
    }

    static Bitmap TryLoadShellThumbnail(string filePath, int size)
    {
        if (string.IsNullOrEmpty(filePath)) return null;
        Bitmap result = null;
        Exception ignore = null;
        Thread th = new Thread(delegate()
        {
            IShellItemImageFactory factory = null;
            IntPtr hBmp = IntPtr.Zero;
            try
            {
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                object rawFactory;
                int hr = Util.SHCreateItemFromParsingName(filePath, IntPtr.Zero, ref iid, out rawFactory);
                factory = rawFactory as IShellItemImageFactory;
                if (hr == 0 && factory != null)
                {
                    NATIVE_SIZE nsz = new NATIVE_SIZE();
                    nsz.cx = Math.Max(64, size);
                    nsz.cy = Math.Max(64, size);
                    // SIIGBF_THUMBNAILONLY (0x08) | SIIGBF_BIGGERSIZEOK (0x01) -> real embedded/shell thumbnail only, never generic file icon
                    hr = factory.GetImage(nsz, 0x09, out hBmp);
                    if (hr == 0 && hBmp != IntPtr.Zero)
                    {
                        using (Bitmap raw = Image.FromHbitmap(hBmp))
                        {
                            if (raw.Width > 0 && raw.Height > 0)
                            {
                                Bitmap clean = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppPArgb);
                                using (Graphics g = Graphics.FromImage(clean))
                                {
                                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                    g.DrawImage(raw, 0, 0, raw.Width, raw.Height);
                                }
                                result = clean;
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { ignore = ex; }
            finally
            {
                if (hBmp != IntPtr.Zero) { try { Gfx.DeleteGdiObject(hBmp); } catch { } }
                if (factory != null) { try { Marshal.ReleaseComObject(factory); } catch { } }
            }
        });
        th.IsBackground = true;
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
        th.Join(2500);
        if (ignore != null && result != null) { result.Dispose(); result = null; }
        return result;
    }

    static Rectangle DetectContentRect(Image img)
    {
        if (img == null) return new Rectangle(0, 0, 1, 1);
        int w = img.Width, h = img.Height;
        Rectangle full = new Rectangle(0, 0, w, h);
        Bitmap b = img as Bitmap;
        if (b == null || w < 32 || h < 32) return full;

        // Protect intentionally dark album covers: ensure center content is not solid near-black.
        bool centerHasContent = false;
        int cx0 = w / 4, cx1 = (w * 3) / 4;
        int cy0 = h / 4, cy1 = (h * 3) / 4;
        for (int gy = 0; gy < 3 && !centerHasContent; gy++)
        {
            int sy = cy0 + ((cy1 - cy0) * (gy + 1)) / 4;
            for (int gx = 0; gx < 3; gx++)
            {
                int sx = cx0 + ((cx1 - cx0) * (gx + 1)) / 4;
                Color cc = b.GetPixel(sx, sy);
                if (cc.R > 20 || cc.G > 20 || cc.B > 20) { centerHasContent = true; break; }
            }
        }
        if (!centerHasContent) return full;

        int maxTrimY = (int)(h * 0.22f);
        int minBarY = Math.Max(4, (int)(h * 0.05f));
        int tolY = Math.Max(6, (int)(h * 0.03f));
        int topBar = 0;
        for (int y = 0; y < maxTrimY; y++)
        {
            bool allBlack = true;
            for (int k = 1; k <= 9; k++)
            {
                Color c = b.GetPixel((w * k) / 10, y);
                if (c.R > 14 || c.G > 14 || c.B > 14) { allBlack = false; break; }
            }
            if (!allBlack) break;
            topBar++;
        }
        int botBar = 0;
        for (int y = h - 1; y >= h - maxTrimY; y--)
        {
            bool allBlack = true;
            for (int k = 1; k <= 9; k++)
            {
                Color c = b.GetPixel((w * k) / 10, y);
                if (c.R > 14 || c.G > 14 || c.B > 14) { allBlack = false; break; }
            }
            if (!allBlack) break;
            botBar++;
        }
        int cropY = 0, cropH = h;
        if (topBar >= minBarY && botBar >= minBarY && Math.Abs(topBar - botBar) <= tolY)
        {
            int nh = h - topBar - botBar;
            if (nh >= 16) { cropY = topBar; cropH = nh; }
        }

        int maxTrimX = (int)(w * 0.22f);
        int minBarX = Math.Max(4, (int)(w * 0.05f));
        int tolX = Math.Max(6, (int)(w * 0.03f));
        int leftBar = 0;
        for (int x = 0; x < maxTrimX; x++)
        {
            bool allBlack = true;
            for (int k = 1; k <= 9; k++)
            {
                Color c = b.GetPixel(x, cropY + (cropH * k) / 10);
                if (c.R > 14 || c.G > 14 || c.B > 14) { allBlack = false; break; }
            }
            if (!allBlack) break;
            leftBar++;
        }
        int rightBar = 0;
        for (int x = w - 1; x >= w - maxTrimX; x--)
        {
            bool allBlack = true;
            for (int k = 1; k <= 9; k++)
            {
                Color c = b.GetPixel(x, cropY + (cropH * k) / 10);
                if (c.R > 14 || c.G > 14 || c.B > 14) { allBlack = false; break; }
            }
            if (!allBlack) break;
            rightBar++;
        }
        int cropX = 0, cropW = w;
        if (leftBar >= minBarX && rightBar >= minBarX && Math.Abs(leftBar - rightBar) <= tolX)
        {
            int nw = w - leftBar - rightBar;
            if (nw >= 16) { cropX = leftBar; cropW = nw; }
        }

        return new Rectangle(cropX, cropY, Math.Max(16, cropW), Math.Max(16, cropH));
    }

    static Bitmap Square(Image img, int size)
    {
        Rectangle content = DetectContentRect(img);
        int s = Math.Max(1, Math.Min(content.Width, content.Height));
        Rectangle src = new Rectangle(content.X + (content.Width - s) / 2, content.Y + (content.Height - s) / 2, s, s);
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, new Rectangle(0, 0, size, size), src, GraphicsUnit.Pixel);
        }
        return bmp;
    }

    // ---------- placeholders ----------
    public static Bitmap Placeholder(string seed)
    {
        int hue = ((seed ?? "").GetHashCode() & 0x7fffffff) % 360;
        int key = hue / 12;
        lock (sync)
        {
            Bitmap b;
            if (ph.TryGetValue(key, out b)) return b;
            b = MakePlaceholder(key * 12, 96);
            ph[key] = b;
            return b;
        }
    }

    static Bitmap phLarge;
    static int phLargeHue = -1, phLargeSize;

    // crisp placeholder for the big player view (one cached copy)
    public static Bitmap PlaceholderLarge(string seed, int size)
    {
        int hue = (((seed ?? "").GetHashCode() & 0x7fffffff) % 360) / 12 * 12;
        size = Math.Max(64, (size / 32) * 32);
        lock (sync)
        {
            if (phLarge == null || phLargeHue != hue || phLargeSize != size)
            {
                if (phLarge != null) EnqueueDisposeLocked(phLarge);
                phLarge = MakePlaceholder(hue, size);
                phLargeHue = hue;
                phLargeSize = size;
            }
            return phLarge;
        }
    }

    static Bitmap MakePlaceholder(int hue, int size)
    {
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(0, 0, size, size),
                   Util.FromHsv(hue, 0.45, 0.58), Util.FromHsv(hue + 35, 0.55, 0.30), 55f))
            {
                lb.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(lb, 0, 0, size, size);
            }
            Ico.Draw(g, IK.Note, new RectangleF(size * 0.28f, size * 0.28f, size * 0.44f, size * 0.44f), Color.FromArgb(170, 255, 255, 255));
        }
        return bmp;
    }

    // ---------- extraction ----------
    static string ThumbDir()
    {
        string d = System.IO.Path.Combine(System.IO.Path.Combine(Util.AppDataDir(), "cache"), "thumbs");
        Directory.CreateDirectory(d);
        return d;
    }

    public static string DiskCacheDir()
    {
        return ThumbDir();
    }

    public static void ClearDiskCache()
    {
        try
        {
            string dir = ThumbDir();
            foreach (string f in Directory.GetFiles(dir))
            {
                try { File.Delete(f); } catch { }
            }
        }
        catch { }
        TrimCaches(true);
    }

    static byte[] HttpBytes(string url)
    {
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
        rq.UserAgent = "Mozilla/5.0";
        rq.Timeout = 8000;
        rq.ReadWriteTimeout = 8000;
        using (WebResponse rs = rq.GetResponse())
        using (Stream s = rs.GetResponseStream())
        using (MemoryStream ms = new MemoryStream())
        {
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }

    static readonly Regex YtVideoThumbRx = new Regex(
        @"(/vi(?:_webp)?/[^/?#]+/)(mqdefault|hqdefault|sddefault|hq720|maxresdefault)(\.(?:jpg|webp))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static bool IsYouTubeThumbUrl(string url)
    {
        return !string.IsNullOrEmpty(url) &&
               url.IndexOf("ytimg.com", StringComparison.OrdinalIgnoreCase) >= 0 &&
               YtVideoThumbRx.IsMatch(url);
    }

    static string NormalizeGoogleImageUrl(string url, bool large)
    {
        if (string.IsNullOrEmpty(url)) return url;
        if (IsYouTubeThumbUrl(url))
        {
            return YtVideoThumbRx.Replace(url, delegate(Match m)
            {
                string quality = m.Groups[2].Value.ToLowerInvariant();
                // hqdefault/sddefault bake 4:3 black letterboxing into the JPEG; upgrade to maxresdefault/mqdefault.
                if (large && (quality == "hqdefault" || quality == "sddefault" || quality == "mqdefault"))
                    return m.Groups[1].Value + "maxresdefault" + m.Groups[3].Value;
                if (!large && (quality == "hqdefault" || quality == "sddefault"))
                    return m.Groups[1].Value + "mqdefault" + m.Groups[3].Value;
                return m.Value;
            });
        }
        if (url.IndexOf("googleusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
            url.IndexOf("ggpht.com", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            string targetW = large ? "=w544-h544-l90-rj" : "=w180-h180-l90-rj";
            string targetS = large ? "=s544" : "=s180";
            string up = Regex.Replace(url, @"=w\d+-h\d+[^&?]*", targetW);
            if (up == url) up = Regex.Replace(url, @"=s\d+[^&?]*", targetS);
            return up;
        }
        return url;
    }

    static string GetUrlThumbCachePath(string url, bool large)
    {
        bool isYt = IsYouTubeThumbUrl(url);
        string targetUrl = NormalizeGoogleImageUrl(url, large);
        string name;
        using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create())
            name = BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(targetUrl))).Replace("-", "");
        string prefix = isYt ? (large ? "uhd_v2_" : "u_v2_") : (large ? "uhd_" : "u_");
        return System.IO.Path.Combine(ThumbDir(), prefix + name + ".jpg");
    }

    static string GetOnlineThumbCachePath(string id, bool large)
    {
        return System.IO.Path.Combine(ThumbDir(), id + (large ? "_l2.jpg" : "_s2.jpg"));
    }

    static bool HasDiskThumb(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        try
        {
            if (path.StartsWith("yt:", StringComparison.Ordinal))
            {
                string mappedUrl = null;
                lock (sync) { customThumbUrls.TryGetValue(path, out mappedUrl); }
                if (!string.IsNullOrEmpty(mappedUrl) && File.Exists(GetUrlThumbCachePath(mappedUrl, false)))
                    return true;
                return File.Exists(GetOnlineThumbCachePath(path.Substring(3), false));
            }
            if (path.StartsWith("url:", StringComparison.Ordinal))
                return File.Exists(GetUrlThumbCachePath(path.Substring(4), false));
            if (path.StartsWith("img:", StringComparison.Ordinal))
                return true;
            return true;
        }
        catch
        {
            return false;
        }
    }

    static void WarmDiskThumb(string path)
    {
        if (string.IsNullOrEmpty(path) || HasDiskThumb(path)) return;
        try { ExtractArt(path, false); } catch { }
    }

    // Thumbnails for YouTube tracks are saved to disk so artwork also works offline.
    static byte[] UrlArt(string url, bool large)
    {
        bool isYt = IsYouTubeThumbUrl(url);
        string targetUrl = NormalizeGoogleImageUrl(url, large);
        string f = GetUrlThumbCachePath(url, large);
        long maxDiskBytes = large ? (450 * 1024) : (120 * 1024);
        try
        {
            if (File.Exists(f) && new FileInfo(f).Length <= maxDiskBytes)
                return File.ReadAllBytes(f);
        }
        catch { }
        List<string> candList = new List<string>();
        candList.Add(targetUrl);
        if (isYt)
        {
            string mqUrl = YtVideoThumbRx.Replace(targetUrl, "$1mqdefault$3");
            if (!string.Equals(mqUrl, targetUrl, StringComparison.OrdinalIgnoreCase))
                candList.Add(mqUrl);
        }
        else if (large && targetUrl != url)
        {
            candList.Add(NormalizeGoogleImageUrl(url, false));
        }
        foreach (string cand in candList)
        {
            try
            {
                byte[] b = HttpBytes(cand);
                int minBytes = (isYt && cand.IndexOf("maxresdefault", StringComparison.OrdinalIgnoreCase) >= 0) ? 2500 : 500;
                if (b != null && b.Length > minBytes)
                {
                    try { if (b.Length <= maxDiskBytes) File.WriteAllBytes(f, b); } catch { }
                    return b;
                }
            }
            catch { }
        }
        return null;
    }

    static byte[] OnlineArt(string id, bool large)
    {
        string f = GetOnlineThumbCachePath(id, large);
        try { if (File.Exists(f)) return File.ReadAllBytes(f); } catch { }
        string[] urls = large
            ? new string[] {
                "https://i.ytimg.com/vi/" + id + "/maxresdefault.jpg",
                "https://i.ytimg.com/vi/" + id + "/hq720.jpg",
                "https://i.ytimg.com/vi/" + id + "/mqdefault.jpg"
            }
            : new string[] { "https://i.ytimg.com/vi/" + id + "/mqdefault.jpg" };
        foreach (string u in urls)
        {
            try
            {
                byte[] b = HttpBytes(u);
                int minBytes = u.EndsWith("/mqdefault.jpg", StringComparison.OrdinalIgnoreCase) ? 1000 : 2500;
                if (b != null && b.Length > minBytes)
                {
                    try { File.WriteAllBytes(f, b); } catch { }
                    return b;
                }
            }
            catch { }
        }
        return null;
    }

    static byte[] ExtractArt(string path, bool large)
    {
        if (path.StartsWith("yt:", StringComparison.Ordinal))
        {
            string mappedUrl = null;
            lock (sync) { customThumbUrls.TryGetValue(path, out mappedUrl); }
            if (!string.IsNullOrEmpty(mappedUrl))
            {
                byte[] customBytes = UrlArt(mappedUrl, large);
                if (customBytes != null) return customBytes;
            }
            return OnlineArt(path.Substring(3), large);
        }
        if (path.StartsWith("url:", StringComparison.Ordinal)) return UrlArt(path.Substring(4), large);
        if (path.StartsWith("img:", StringComparison.Ordinal))
        {
            string imgPath = path.Substring(4);
            try { if (File.Exists(imgPath) && new FileInfo(imgPath).Length < 12 * 1024 * 1024) return File.ReadAllBytes(imgPath); } catch { }
            return null;
        }
        string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        byte[] data = null;
        try
        {
            if (ext == ".mp3") data = FromId3(path);
            else if (ext == ".m4a" || ext == ".aac" || ext == ".mp4" || ext == ".m4b") data = FromMp4(path);
            else if (ext == ".flac") data = FromFlac(path);
            else if (ext == ".ogg" || ext == ".opus") data = FromOgg(path);
            else if (ext == ".wav") data = FromWav(path);
            else if (ext == ".wma" || ext == ".asf") data = FromWma(path);
        }
        catch { data = null; }
        if (data == null) data = SidecarArt(path);
        if (data == null) data = FolderArt(System.IO.Path.GetDirectoryName(path));
        if (data == null) data = CachedLocalArt(path);
        if (data == null)
        {
            string mapped = null;
            string mappedUrl = null;
            lock (sync)
            {
                if (customThumbUrls.TryGetValue(path, out mapped) && !string.IsNullOrEmpty(mapped) && mapped.StartsWith("yt:", StringComparison.Ordinal))
                    customThumbUrls.TryGetValue(mapped, out mappedUrl);
            }
            if (!string.IsNullOrEmpty(mapped))
            {
                if (mapped.StartsWith("yt:", StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(mappedUrl) && mappedUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                        data = UrlArt(mappedUrl, large);
                    if (data == null)
                        data = OnlineArt(mapped.Substring(3), large);
                }
                else if (mapped.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    data = UrlArt(mapped, large);
                }
            }
        }
        return data;
    }

    static string GetLocalCoverCachePath(string audioPath)
    {
        string name = (System.IO.Path.GetFileName(audioPath) ?? "").Trim().ToLowerInvariant();
        if (name.Length == 0) return null;
        string hex;
        using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create())
            hex = BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(name))).Replace("-", "");
        return System.IO.Path.Combine(ThumbDir(), "loc_" + hex + ".jpg");
    }

    public static void SaveLocalCoverCache(string audioPath, byte[] jpegBytes)
    {
        if (string.IsNullOrEmpty(audioPath) || jpegBytes == null || jpegBytes.Length <= 128) return;
        try
        {
            string f = GetLocalCoverCachePath(audioPath);
            if (string.IsNullOrEmpty(f)) return;
            File.WriteAllBytes(f, jpegBytes);
            InvalidateKey(audioPath);
        }
        catch { }
    }

    static byte[] CachedLocalArt(string audioPath)
    {
        if (string.IsNullOrEmpty(audioPath)) return null;
        try
        {
            string f = GetLocalCoverCachePath(audioPath);
            if (!string.IsNullOrEmpty(f) && File.Exists(f) && new FileInfo(f).Length < 8 * 1024 * 1024)
                return File.ReadAllBytes(f);
        }
        catch { }
        return null;
    }

    static byte[] SidecarArt(string audioPath)
    {
        if (string.IsNullOrEmpty(audioPath)) return null;
        try
        {
            string dir = System.IO.Path.GetDirectoryName(audioPath);
            string baseName = System.IO.Path.GetFileNameWithoutExtension(audioPath);
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(baseName)) return null;
            string[] exts = { ".jpg", ".jpeg", ".png" };
            foreach (string e in exts)
            {
                string p = System.IO.Path.Combine(dir, baseName + e);
                try
                {
                    if (File.Exists(p) && new FileInfo(p).Length < 8 * 1024 * 1024)
                        return File.ReadAllBytes(p);
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    static byte[] FolderArt(string dir)
    {
        if (string.IsNullOrEmpty(dir)) return null;
        string[] names = { "cover", "folder", "front", "album", "albumart" };
        string[] exts = { ".jpg", ".jpeg", ".png" };
        foreach (string n in names)
            foreach (string e in exts)
            {
                string p = System.IO.Path.Combine(dir, n + e);
                try
                {
                    if (File.Exists(p) && new FileInfo(p).Length < 8 * 1024 * 1024) return File.ReadAllBytes(p);
                }
                catch { }
            }
        return null;
    }

    static long BE64(byte[] b, int o)
    {
        uint hi = Util.ReadU32BE(b, o);
        uint lo = Util.ReadU32BE(b, o + 4);
        return ((long)hi << 32) | lo;
    }
    static int LE32(byte[] b, int o) { return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24); }
    static int SyncSafe(byte[] b, int o) { return (b[o] << 21) | (b[o + 1] << 14) | (b[o + 2] << 7) | b[o + 3]; }

    static byte[] RemoveUnsync(byte[] b, int start, int count)
    {
        byte[] outBuf = new byte[count];
        int w = 0;
        int end = start + count;
        for (int i = start; i < end; i++)
        {
            byte cur = b[i];
            outBuf[w++] = cur;
            if (cur == 0xFF && i + 1 < end && b[i + 1] == 0x00)
                i++;
        }
        if (w == count) return outBuf;
        byte[] trimmed = new byte[w];
        Array.Copy(outBuf, 0, trimmed, 0, w);
        return trimmed;
    }

    static bool IsValidFrameId(byte[] b, int pos)
    {
        if (pos + 4 > b.Length) return false;
        for (int k = 0; k < 4; k++)
        {
            byte ch = b[pos + k];
            bool ok = (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9');
            if (!ok) return false;
        }
        return true;
    }
}
