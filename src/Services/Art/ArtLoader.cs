using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class LargeArt
{
    public Bitmap Bmp;
    public Color Accent, Tint;
    public bool HasColor;
}

// ===============================================================
//  Album art: ID3 (mp3), MP4 (m4a), FLAC, folder images
// ===============================================================
static class ArtLoader
{
    static readonly Dictionary<string, Bitmap> thumbs = new Dictionary<string, Bitmap>();
    static readonly HashSet<string> pending = new HashSet<string>();
    static readonly Dictionary<string, Bitmap> heroes = new Dictionary<string, Bitmap>();
    static readonly HashSet<string> pendingHero = new HashSet<string>();
    static readonly Dictionary<int, Bitmap> ph = new Dictionary<int, Bitmap>();
    static readonly object sync = new object();
    static bool notifyQueued;

    public static Control UI;
    public static Action ThumbLoaded;
    public static void Prefetch(string path) { if (!string.IsNullOrEmpty(path)) GetThumb(path); }

    public static bool IsLoading(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        lock (sync)
        {
            if (pending.Contains(key)) return true;
            return !thumbs.ContainsKey(key);
        }
    }

    public static bool IsHeroLoading(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        lock (sync)
        {
            if (pendingHero.Contains(key)) return true;
            return !heroes.ContainsKey(key);
        }
    }

    public static Bitmap GetHero(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        lock (sync)
        {
            Bitmap b;
            if (heroes.TryGetValue(path, out b)) return b;
            if (!pendingHero.Contains(path))
            {
                pendingHero.Add(path);
                ThreadPool.QueueUserWorkItem(LoadHero, path);
            }
        }
        return GetThumb(path);
    }

    static void LoadHero(object o)
    {
        string path = (string)o;
        Bitmap result = null;
        try
        {
            byte[] data = ExtractArt(path, true);
            if (data != null)
                using (MemoryStream ms = new MemoryStream(data))
                using (Image img = Image.FromStream(ms))
                {
                    int s = Math.Max(320, Math.Min(Math.Min(img.Width, img.Height), 512));
                    result = Square(img, s);
                }
        }
        catch { result = null; }
        lock (sync)
        {
            if (heroes.Count > 16) heroes.Clear();
            heroes[path] = result;
            pendingHero.Remove(path);
        }
        Notify();
    }

    public static Bitmap GetThumb(string path)
    {
        lock (sync)
        {
            Bitmap b;
            if (thumbs.TryGetValue(path, out b)) return b;
            if (!pending.Contains(path))
            {
                pending.Add(path);
                ThreadPool.QueueUserWorkItem(LoadThumb, path);
            }
        }
        return null;
    }

    static void LoadThumb(object o)
    {
        string path = (string)o;
        Bitmap result = null;
        try
        {
            byte[] data = ExtractArt(path, false);
            if (data != null)
                using (MemoryStream ms = new MemoryStream(data))
                using (Image img = Image.FromStream(ms))
                    result = Square(img, 144);
        }
        catch { result = null; }
        lock (sync)
        {
            if (thumbs.Count > 180) thumbs.Clear();
            thumbs[path] = result;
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
        ThreadPool.QueueUserWorkItem(delegate
        {
            LargeArt la = null;
            try
            {
                byte[] data = ExtractArt(path, true);
                if (data != null)
                    using (MemoryStream ms = new MemoryStream(data))
                    using (Image img = Image.FromStream(ms))
                    {
                        la = new LargeArt();
                        int s = Math.Min(Math.Min(img.Width, img.Height), 720);
                        la.Bmp = Square(img, s);
                        Dominant(la.Bmp, la);
                    }
            }
            catch { la = null; }
            done(la);
        });
    }

    static Bitmap Square(Image img, int size)
    {
        int s = Math.Min(img.Width, img.Height);
        Rectangle src = new Rectangle((img.Width - s) / 2, (img.Height - s) / 2, s, s);
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, new Rectangle(0, 0, size, size), src, GraphicsUnit.Pixel);
        }
        return bmp;
    }

    static void Dominant(Bitmap src, LargeArt la)
    {
        double r = 0, g = 0, b = 0, ws = 0;
        using (Bitmap sm = new Bitmap(src, new Size(16, 16)))
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    Color c = sm.GetPixel(x, y);
                    double mx = Math.Max(c.R, Math.Max(c.G, c.B)), mn = Math.Min(c.R, Math.Min(c.G, c.B));
                    double sat = mx <= 0 ? 0 : (mx - mn) / mx;
                    double w = 0.05 + sat * sat * (mx / 255.0);
                    r += c.R * w; g += c.G * w; b += c.B * w; ws += w;
                }
        Color avg = Color.FromArgb((int)(r / ws), (int)(g / ws), (int)(b / ws));
        if (avg.GetSaturation() < 0.12f)
        {
            la.HasColor = false;
            la.Accent = Theme.DefaultAccent;
            la.Tint = Color.FromArgb(40, 40, 40);
        }
        else
        {
            la.HasColor = true;
            double h = avg.GetHue();
            la.Accent = Util.FromHsv(h, 0.42, 0.97);
            la.Tint = Util.FromHsv(h, 0.55, 0.32);
        }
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
                g.FillRectangle(lb, 0, 0, size, size);
            Ico.Draw(g, IK.Note, new RectangleF(size * 0.28f, size * 0.28f, size * 0.44f, size * 0.44f), Color.FromArgb(170, 255, 255, 255));
        }
        return bmp;
    }

    // ---------- extraction ----------
    static string ThumbDir()
    {
        string d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist");
        d = System.IO.Path.Combine(System.IO.Path.Combine(d, "cache"), "thumbs");
        Directory.CreateDirectory(d);
        return d;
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

    static string UpgradeUrlToHd(string url)
    {
        if (string.IsNullOrEmpty(url)) return url;
        if (url.IndexOf("googleusercontent.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
            url.IndexOf("ggpht.com", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            string up = Regex.Replace(url, @"=w\d+-h\d+[^&?]*", "=w1080-h1080-l90-rj");
            if (up == url) up = Regex.Replace(url, @"=s\d+[^&?]*", "=s1080");
            return up;
        }
        return url;
    }

    // Thumbnails for YouTube tracks are saved to disk so artwork also works offline.
    static byte[] UrlArt(string url, bool large)
    {
        string targetUrl = large ? UpgradeUrlToHd(url) : url;
        string name;
        using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create())
            name = BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(targetUrl))).Replace("-", "");
        string f = System.IO.Path.Combine(ThumbDir(), (large ? "uhd_" : "u_") + name + ".jpg");
        try { if (File.Exists(f)) return File.ReadAllBytes(f); } catch { }
        string[] candidates = (large && targetUrl != url) ? new string[] { targetUrl, url } : new string[] { targetUrl };
        foreach (string cand in candidates)
        {
            try
            {
                byte[] b = HttpBytes(cand);
                if (b != null && b.Length > 500)
                {
                    try { File.WriteAllBytes(f, b); } catch { }
                    return b;
                }
            }
            catch { }
        }
        return null;
    }

    static byte[] OnlineArt(string id, bool large)
    {
        string f = System.IO.Path.Combine(ThumbDir(), id + (large ? "_l.jpg" : "_s.jpg"));
        try { if (File.Exists(f)) return File.ReadAllBytes(f); } catch { }
        string[] urls = large
            ? new string[] { "https://i.ytimg.com/vi/" + id + "/maxresdefault.jpg", "https://i.ytimg.com/vi/" + id + "/mqdefault.jpg" }
            : new string[] { "https://i.ytimg.com/vi/" + id + "/mqdefault.jpg" };
        foreach (string u in urls)
        {
            try
            {
                byte[] b = HttpBytes(u);
                if (b != null && b.Length > 1500)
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
        if (path.StartsWith("yt:", StringComparison.Ordinal)) return OnlineArt(path.Substring(3), large);
        if (path.StartsWith("url:", StringComparison.Ordinal)) return UrlArt(path.Substring(4), large);
        string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        byte[] data = null;
        try
        {
            if (ext == ".mp3") data = FromId3(path);
            else if (ext == ".m4a" || ext == ".aac" || ext == ".mp4") data = FromMp4(path);
            else if (ext == ".flac") data = FromFlac(path);
        }
        catch { data = null; }
        if (data == null) data = FolderArt(System.IO.Path.GetDirectoryName(path));
        return data;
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

    static int BE32(byte[] b, int o) { return (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]; }
    static int SyncSafe(byte[] b, int o) { return (b[o] << 21) | (b[o + 1] << 14) | (b[o + 2] << 7) | b[o + 3]; }

    static bool ReadFully(Stream s, byte[] buf, int n)
    {
        int r = 0;
        while (r < n)
        {
            int k = s.Read(buf, r, n - r);
            if (k <= 0) return false;
            r += k;
        }
        return true;
    }

    static byte[] FromId3(string path)
    {
        using (FileStream fs = File.OpenRead(path))
        {
            byte[] h = new byte[10];
            if (!ReadFully(fs, h, 10)) return null;
            if (h[0] != 'I' || h[1] != 'D' || h[2] != '3') return null;
            int ver = h[3], flags = h[5];
            int size = SyncSafe(h, 6);
            if (size <= 0 || size > 24 * 1024 * 1024) return null;
            byte[] tag = new byte[size];
            if (!ReadFully(fs, tag, size)) return null;
            int pos = 0;
            if ((flags & 0x40) != 0 && ver >= 3 && size > 4)
                pos += ver == 4 ? SyncSafe(tag, 0) : BE32(tag, 0) + 4;
            while (pos + 10 <= size)
            {
                if (tag[pos] == 0) break;
                string id = Encoding.ASCII.GetString(tag, pos, 4);
                int fsz = ver == 4 ? SyncSafe(tag, pos + 4) : BE32(tag, pos + 4);
                int dp = pos + 10;
                if (fsz <= 0 || dp + fsz > size) break;
                if (id == "APIC") return ParseApic(tag, dp, dp + fsz);
                pos = dp + fsz;
            }
        }
        return null;
    }

    static byte[] ParseApic(byte[] b, int p, int end)
    {
        int enc = b[p];
        int i = p + 1;
        while (i < end && b[i] != 0) i++;   // mime
        i += 2;                              // terminator + picture type
        if (enc == 0 || enc == 3)
        {
            while (i < end && b[i] != 0) i++;
            i++;
        }
        else
        {
            while (i + 1 < end && !(b[i] == 0 && b[i + 1] == 0)) i += 2;
            i += 2;
        }
        if (i >= end) return null;
        byte[] img = new byte[end - i];
        Array.Copy(b, i, img, 0, img.Length);
        return img;
    }

    static byte[] FromMp4(string path)
    {
        if (new FileInfo(path).Length > 120L * 1024 * 1024) return null;
        byte[] b = File.ReadAllBytes(path);
        for (int i = 4; i + 24 < b.Length; i++)
        {
            if (b[i] == 'c' && b[i + 1] == 'o' && b[i + 2] == 'v' && b[i + 3] == 'r')
            {
                int dsz = BE32(b, i + 4);
                if (b[i + 8] == 'd' && b[i + 9] == 'a' && b[i + 10] == 't' && b[i + 11] == 'a' &&
                    dsz > 16 && (long)i + 4 + dsz <= b.Length)
                {
                    byte[] img = new byte[dsz - 16];
                    Array.Copy(b, i + 20, img, 0, img.Length);
                    return img;
                }
            }
        }
        return null;
    }

    static byte[] FromFlac(string path)
    {
        using (FileStream fs = File.OpenRead(path))
        {
            byte[] sig = new byte[4];
            if (!ReadFully(fs, sig, 4) || sig[0] != 'f' || sig[1] != 'L' || sig[2] != 'a' || sig[3] != 'C') return null;
            while (true)
            {
                int hb = fs.ReadByte();
                if (hb < 0) return null;
                bool last = (hb & 0x80) != 0;
                int type = hb & 0x7F;
                byte[] l = new byte[3];
                if (!ReadFully(fs, l, 3)) return null;
                int len = (l[0] << 16) | (l[1] << 8) | l[2];
                if (type == 6)
                {
                    if (len <= 0 || len > 24 * 1024 * 1024) return null;
                    byte[] blk = new byte[len];
                    if (!ReadFully(fs, blk, len)) return null;
                    int p = 4;
                    p += 4 + BE32(blk, p);          // mime
                    p += 4 + BE32(blk, p);          // description
                    p += 16;                        // width, height, depth, colours
                    int dl = BE32(blk, p);
                    p += 4;
                    if (dl <= 0 || p + dl > len) return null;
                    byte[] img = new byte[dl];
                    Array.Copy(blk, p, img, 0, dl);
                    return img;
                }
                fs.Seek(len, SeekOrigin.Current);
                if (last) break;
            }
        }
        return null;
    }
}
