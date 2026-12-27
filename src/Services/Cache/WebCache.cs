using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// ===============================================================
//  Disk + memory cache for search results and artist pages, so the same search / artist never hits YouTube twice.
//  Entries older than FreshHours are still shown instantly; the caller refreshes them quietly in the background.
// ===============================================================
class CacheEntry
{
    public List<OnlineItem> Items = new List<OnlineItem>();
    public List<ChannelItem> Chans = new List<ChannelItem>();
    public ArtistInfo Info;
    public string Token;
    public DateTime At = DateTime.Now;

    public bool Fresh { get { return (DateTime.Now - At).TotalHours < WebCache.FreshHours; } }
}

static class WebCache
{
    public const double FreshHours = 6;
    const double MaxAgeDays = 14;
    const int MaxMemEntries = 64;
    static readonly Dictionary<string, CacheEntry> mem = new Dictionary<string, CacheEntry>();
    static readonly List<string> memOrder = new List<string>(MaxMemEntries + 1);
    static readonly object lk = new object();
    static bool trimmed;

    static string Dir()
    {
        string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), BuildInfo.AppDataFolderName, "cache");
        Directory.CreateDirectory(d);
        return d;
    }

    static void TouchMemLocked(string key, CacheEntry e)
    {
        if (string.IsNullOrEmpty(key)) return;
        mem[key] = e;
        int idx = memOrder.IndexOf(key);
        if (idx >= 0)
        {
            if (idx == memOrder.Count - 1) return;
            memOrder.RemoveAt(idx);
        }
        memOrder.Add(key);
        while (memOrder.Count > MaxMemEntries)
        {
            string oldest = memOrder[0];
            memOrder.RemoveAt(0);
            mem.Remove(oldest);
        }
    }

    public static void TrimMemory()
    {
        lock (lk)
        {
            mem.Clear();
            memOrder.Clear();
        }
    }

    static string FileFor(string key)
    {
        using (MD5 md5 = MD5.Create())
        {
            byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(key));
            StringBuilder sb = new StringBuilder();
            foreach (byte b in h) sb.Append(b.ToString("x2"));
            return Path.Combine(Dir(), sb + ".txt");
        }
    }


    public static string SearchKey(string q) { return "s:" + (q ?? "").Trim().ToLowerInvariant(); }
    public static string ArtistKey(string idOrName, bool isId) { return (isId ? "a4:" : "an4:") + (idOrName ?? "").Trim().ToLowerInvariant(); }
    public static CacheEntry Get(string key)
    {
        lock (lk)
        {
            CacheEntry e;
            if (mem.TryGetValue(key, out e))
            {
                if ((DateTime.Now - e.At).TotalDays > MaxAgeDays)
                {
                    mem.Remove(key);
                    memOrder.Remove(key);
                    return null;
                }
                TouchMemLocked(key, e);
                return e;
            }
        }
        try
        {
            string f = FileFor(key);
            if (!File.Exists(f)) return null;
            CacheEntry e = new CacheEntry();
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length == 0) continue;
                if (p[0] == "H" && p.Length >= 2)
                {
                    long ticks;
                    if (long.TryParse(p[1], out ticks)) e.At = new DateTime(ticks);
                    if (p.Length >= 3 && p[2].Length > 0) e.Token = p[2];
                }
                else if (p[0] == "I" && p.Length >= 6)
                {
                    OnlineItem it = new OnlineItem();
                    it.Id = p[1]; it.Title = p[2]; it.Uploader = p[3];
                    int.TryParse(p[4], out it.Dur);
                    it.ChannelId = p[5];
                    if (p.Length >= 7 && p[6].Length > 0) it.Album = p[6];
                    if (p.Length >= 8) int.TryParse(p[7], out it.Year);
                    e.Items.Add(it);
                }
                else if (p[0] == "C" && p.Length >= 5)
                {
                    ChannelItem c = new ChannelItem();
                    c.Id = p[1]; c.Name = p[2]; c.Avatar = p[3].Length > 0 ? p[3] : null; c.Subs = p[4].Length > 0 ? p[4] : null; if (p.Length >= 6) c.Verified = p[5] == "1";
                    e.Chans.Add(c);
                }
                else if (p[0] == "A" && p.Length >= 5)
                {
                    e.Info = new ArtistInfo();
                    e.Info.Id = p[1]; e.Info.Name = p[2]; e.Info.Avatar = p[3]; e.Info.Subs = p[4]; if (p.Length >= 6) e.Info.Verified = p[5] == "1";
                    if (p.Length >= 7) e.Info.Audience = p[6];
                    if (p.Length >= 8) e.Info.Bio = p[7];
                    if (p.Length >= 9) e.Info.SongsMoreBrowseId = p[8];
                    if (p.Length >= 10) e.Info.SongsMoreParams = p[9];
                    if (p.Length >= 11) e.Info.Banner = p[10];
                    if (p.Length >= 12) e.Info.ViewCount = p[11];
                    if (p.Length >= 13) e.Info.RadioPlaylistId = p[12];
                    if (p.Length >= 14) e.Info.RadioVideoId = p[13];
                }
                else if (p[0] == "D" && p.Length >= 6)
                {
                    if (e.Info == null) e.Info = new ArtistInfo();
                    DiscographyItem di = new DiscographyItem();
                    di.Title = p[1]; di.Type = p[2]; di.ThumbUrl = p[3];
                    int.TryParse(p[4], out di.Year);
                    di.BrowseId = p[5];
                    if (p.Length >= 7) di.Artist = p[6];
                    if (p.Length >= 8) di.Section = p[7];
                    if (p.Length >= 9) di.MoreBrowseId = p[8];
                    if (p.Length >= 10) di.MoreParams = p[9];
                    e.Info.Discography.Add(di);
                }
            }
            if ((DateTime.Now - e.At).TotalDays > MaxAgeDays || (e.Items.Count == 0 && e.Chans.Count == 0 && e.Info == null)) return null;
            lock (lk) { TouchMemLocked(key, e); }
            return e;
        }
        catch { return null; }
    }

    public static void Put(string key, CacheEntry e)
    {
        if (e == null || (e.Items.Count == 0 && e.Chans.Count == 0 && e.Info == null)) return;
        e.At = DateTime.Now;
        lock (lk) { TouchMemLocked(key, e); }
        try
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("H\t").Append(e.At.Ticks).Append('\t').Append(Util.SanitizeField(e.Token)).Append('\n');
            if (e.Info != null)
            {
                sb.Append("A\t").Append(Util.SanitizeField(e.Info.Id)).Append('\t').Append(Util.SanitizeField(e.Info.Name)).Append('\t').Append(Util.SanitizeField(e.Info.Avatar)).Append('\t').Append(Util.SanitizeField(e.Info.Subs)).Append('\t').Append(e.Info.Verified ? "1" : "0").Append('\t').Append(Util.SanitizeField(e.Info.Audience)).Append('\t').Append(Util.SanitizeField(e.Info.Bio)).Append('\t').Append(Util.SanitizeField(e.Info.SongsMoreBrowseId)).Append('\t').Append(Util.SanitizeField(e.Info.SongsMoreParams)).Append('\t').Append(Util.SanitizeField(e.Info.Banner)).Append('\t').Append(Util.SanitizeField(e.Info.ViewCount)).Append('\t').Append(Util.SanitizeField(e.Info.RadioPlaylistId)).Append('\t').Append(Util.SanitizeField(e.Info.RadioVideoId)).Append('\n');
                foreach (DiscographyItem di in e.Info.Discography)
                    sb.Append("D\t").Append(Util.SanitizeField(di.Title)).Append('\t').Append(Util.SanitizeField(di.Type)).Append('\t').Append(Util.SanitizeField(di.ThumbUrl)).Append('\t').Append(di.Year).Append('\t').Append(Util.SanitizeField(di.BrowseId)).Append('\t').Append(Util.SanitizeField(di.Artist)).Append('\t').Append(Util.SanitizeField(di.Section)).Append('\t').Append(Util.SanitizeField(di.MoreBrowseId)).Append('\t').Append(Util.SanitizeField(di.MoreParams)).Append('\n');
            }
            foreach (ChannelItem c in e.Chans)
                sb.Append("C\t").Append(Util.SanitizeField(c.Id)).Append('\t').Append(Util.SanitizeField(c.Name)).Append('\t').Append(Util.SanitizeField(c.Avatar)).Append('\t').Append(Util.SanitizeField(c.Subs)).Append('\t').Append(c.Verified ? "1" : "0").Append('\n');
            foreach (OnlineItem it in e.Items)
                sb.Append("I\t").Append(Util.SanitizeField(it.Id)).Append('\t').Append(Util.SanitizeField(it.Title)).Append('\t').Append(Util.SanitizeField(it.Uploader)).Append('\t').Append(it.Dur).Append('\t').Append(Util.SanitizeField(it.ChannelId)).Append('\t').Append(Util.SanitizeField(it.Album)).Append('\t').Append(it.Year).Append('\n');
            File.WriteAllText(FileFor(key), sb.ToString(), Encoding.UTF8);
            Trim();
        }
        catch { }
    }

    // keep the folder small: once per run drop expired files and the oldest beyond 500
    static void Trim()
    {
        if (trimmed) return;
        trimmed = true;
        try
        {
            FileInfo[] files = new DirectoryInfo(Dir()).GetFiles("*.txt");
            Array.Sort(files, delegate(FileInfo a, FileInfo b) { return b.LastWriteTime.CompareTo(a.LastWriteTime); });
            for (int i = 0; i < files.Length; i++)
                if (i >= 500 || (DateTime.Now - files[i].LastWriteTime).TotalDays > MaxAgeDays)
                    try { files[i].Delete(); } catch { }
        }
        catch { }
    }
}