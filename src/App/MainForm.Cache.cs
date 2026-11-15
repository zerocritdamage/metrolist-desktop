using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
{    // ===============================================================
    //  Online streaming, background cache, manual downloads
    // ===============================================================
    static string CacheDir()
    {
        string d = Path.Combine(Path.Combine(AppDir(), "cache"), "songs");
        Directory.CreateDirectory(d);
        return d;
    }

    static string DownloadsDir()
    {
        string d = Path.Combine(AppDir(), "downloads");
        Directory.CreateDirectory(d);
        return d;
    }

    static void ScanDir(string dir, Dictionary<string, string> map)
    {
        map.Clear();
        try
        {
            foreach (string f in Directory.GetFiles(dir))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (Array.IndexOf(CacheExts, ext) < 0) continue;
                map[Path.GetFileNameWithoutExtension(f)] = f;
            }
        }
        catch { }
    }

    void RebuildMaps()
    {
        try
        {
            // older builds kept songs directly in cache\ ; move them into the songs folder
            string root = Path.Combine(AppDir(), "cache");
            foreach (string f in Directory.GetFiles(root))
            {
                if (Array.IndexOf(CacheExts, Path.GetExtension(f).ToLowerInvariant()) < 0) continue;
                string dest = Path.Combine(CacheDir(), Path.GetFileName(f));
                if (!File.Exists(dest)) File.Move(f, dest);
            }
        }
        catch { }
        ScanDir(CacheDir(), cacheMap);
        ScanDir(DownloadsDir(), dlMap);
    }

    // -1 no button (local file), 0 not downloaded, 1 downloading, 2 downloaded
    int DlState(Track t)
    {
        if (t == null || !t.IsOnline) return -1;
        if (dlMap.ContainsKey(t.VideoId)) return 2;
        Job j;
        if (jobs.TryGetValue(t.VideoId, out j) && j.Manual) return 1;
        return 0;
    }

    bool IsDownloaded(Track t)
    {
        return t != null && t.IsOnline && dlMap.ContainsKey(t.VideoId);
    }

    // libmpv plays all audio formats (m4a, mp4, mp3, aac, webm, opus)
    static bool Playable(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        string e = Path.GetExtension(path).ToLowerInvariant();
        return Array.IndexOf(CacheExts, e) >= 0;
    }

    // file to play for an online track: manual download first, then automatic cache
    string PlayablePath(Track t)
    {
        if (t == null || !t.IsOnline) return null;
        string p;
        if (dlMap.TryGetValue(t.VideoId, out p) && File.Exists(p) && Playable(p)) return p;
        if (cacheMap.TryGetValue(t.VideoId, out p) && File.Exists(p) && Playable(p)) return p;
        return null;
    }

    void AfterLibraryChange()
    {
        if (view == ViewKind.Offline) RefreshList(true); else list.Invalidate();
    }

    Track GetOnline(string id, string title, string uploader, int dur, string channelId, string album = null, int year = 0, List<KeyValuePair<string, string>> artists = null)
    {
        string key = "yt:" + id;
        Track t;
        if (onlineAll.TryGetValue(key, out t))
        {
            string cleanedExisting = Track.CleanArtist(t.Artist);
            if (!string.Equals(t.Artist, cleanedExisting, StringComparison.Ordinal))
                t.Artist = cleanedExisting;
            if (string.IsNullOrEmpty(t.Artist))
            {
                string cleanedNew = Track.CleanArtist(uploader);
                if (!string.IsNullOrEmpty(cleanedNew)) t.Artist = cleanedNew;
            }
            if (string.IsNullOrEmpty(t.ChannelId) && !string.IsNullOrEmpty(channelId)) t.ChannelId = channelId;
            if ((t.Artists == null || t.Artists.Count == 0) && artists != null && artists.Count > 0) t.Artists = artists;
            if (string.IsNullOrEmpty(t.Album) && !string.IsNullOrEmpty(album)) t.Album = album;
            if (t.Year == 0 && year > 0) t.Year = year;
            return t;
        }
        t = Track.FromOnline(id, title, uploader, dur);
        t.ChannelId = channelId ?? "";
        if (artists != null && artists.Count > 0) t.Artists = artists;
        if (!string.IsNullOrEmpty(album)) t.Album = album;
        if (year > 0) t.Year = year;
        onlineAll[key] = t;
        byPath[key] = t;
        return t;
    }

    void Keep(Track t)
    {
        if (t == null || !t.IsOnline) return;
        onlineAll[t.Src] = t;
        byPath[t.Src] = t;
        if (kept.Add(t.Src)) SaveOnline();
    }

    void SaveOnline()
    {
        try
        {
            // only remember songs that are still referenced somewhere
            HashSet<string> need = new HashSet<string>(history);
            foreach (Playlist p in playlists) foreach (string s in p.Paths) need.Add(s);
            foreach (string id in dlMap.Keys) need.Add("yt:" + id);
            foreach (string id in cacheMap.Keys) need.Add("yt:" + id);

            StringBuilder sb = new StringBuilder();
            foreach (string key in kept)
            {
                Track t;
                if (!need.Contains(key) || !onlineAll.TryGetValue(key, out t)) continue;
                sb.Append(t.VideoId).Append('\t').Append(Clean(t.Title)).Append('\t')
                  .Append(Clean(t.Artist)).Append('\t').Append(t.Dur).Append('\t').Append(Clean(t.ChannelId ?? "")).Append('\n');
            }
            File.WriteAllText(Path.Combine(AppDir(), "online.cache"), sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadOnline()
    {
        try
        {
            string f = Path.Combine(AppDir(), "online.cache");
            if (!File.Exists(f)) return;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length < 4 || p[0].Length == 0) continue;
                Track t = new Track();
                t.Src = "yt:" + p[0];
                t.Title = p[1];
                t.Artist = Track.CleanArtist(p[2]);
                int.TryParse(p[3], out t.Dur);
                if (p.Length >= 5) t.ChannelId = p[4].Trim();
                t.Meta = true;
                onlineAll[t.Src] = t;
                byPath[t.Src] = t;
                kept.Add(t.Src);
            }
        }
        catch { }
    }

    internal static string HistoryBucketForTs(long ts, DateTime localNow)
    {
        if (ts <= 0) return "Earlier";
        DateTime dt = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts).ToLocalTime();
        DateTime today = localNow.Date;
        DateTime day = dt.Date;
        if (day == today) return "Today";
        if (day == today.AddDays(-1)) return "Yesterday";
        int diffDow = ((int)today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        DateTime weekStart = today.AddDays(-diffDow);
        DateTime lastWeekStart = weekStart.AddDays(-7);
        if (day >= weekStart) return "This week";
        if (day >= lastWeekStart) return "Last week";
        return dt.ToString("yyyy/MM");
    }

    void AddHistory(Track t)
    {
        if (t == null || string.IsNullOrEmpty(t.Src)) return;
        history.Remove(t.Src);
        history.Insert(0, t.Src);
        if (history.Count > 200) history.RemoveRange(200, history.Count - 200);

        long nowTs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        DateTime nowLocal = DateTime.Now;
        string nowBucket = HistoryBucketForTs(nowTs, nowLocal);
        for (int i = historyEntries.Count - 1; i >= 0; i--)
        {
            if (string.Equals(historyEntries[i].Src, t.Src, StringComparison.OrdinalIgnoreCase) &&
                HistoryBucketForTs(historyEntries[i].Ts, nowLocal) == nowBucket)
            {
                historyEntries.RemoveAt(i);
            }
        }
        historyEntries.Insert(0, new HistoryEntry { Ts = nowTs, Src = t.Src });
        if (historyEntries.Count > 250) historyEntries.RemoveRange(250, historyEntries.Count - 250);
        SaveHistoryFile();
    }

    void SaveHistoryFile()
    {
        try
        {
            List<string> lines = new List<string>();
            foreach (HistoryEntry he in historyEntries)
            {
                if (string.IsNullOrEmpty(he.Src)) continue;
                lines.Add(he.Ts > 0 ? (he.Ts + "\t" + he.Src) : he.Src);
            }
            File.WriteAllLines(Path.Combine(AppDir(), "history.txt"), lines.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    void ClearHistoryData()
    {
        history.Clear();
        historyEntries.Clear();
        SaveHistoryFile();
    }

    void LoadHistory()
    {
        try
        {
            string f = Path.Combine(AppDir(), "history.txt");
            if (File.Exists(f))
            {
                foreach (string raw in File.ReadAllLines(f, Encoding.UTF8))
                {
                    if (string.IsNullOrEmpty(raw)) continue;
                    int tab = raw.IndexOf('\t');
                    long ts = 0;
                    string src = raw;
                    if (tab > 0 && long.TryParse(raw.Substring(0, tab), out ts))
                        src = raw.Substring(tab + 1);
                    if (string.IsNullOrEmpty(src)) continue;
                    historyEntries.Add(new HistoryEntry { Ts = ts, Src = src });
                    if (!history.Contains(src)) history.Add(src);
                }
            }
        }
        catch { }
    }

    // ---------------- cache + downloads ----------------
    // Saves a song to disk. manual=false: automatic cache (evictable). manual=true: kept in Downloads.
    void EnsureCached(Track t, bool manual, bool urgent)
    {
        if (t == null || !t.IsOnline) return;
        string id = t.VideoId;
        if (dlMap.ContainsKey(id)) return;
        string cp;
        if (cacheMap.TryGetValue(id, out cp) && File.Exists(cp))
        {
            if (manual) { MoveToDownloads(cp); Keep(t); AfterLibraryChange(); }
            return;
        }
        Job existing;
        if (jobs.TryGetValue(id, out existing))
        {
            if (manual) { existing.Manual = true; UpdateStatusText(false); }
            return;
        }

        Job j = new Job();
        j.T = t;
        j.Manual = manual;
        jobs[id] = j;
        UpdateStatusText(false);
        FallbackDownload(j);
    }

    // Native download into the cache / downloads folder
    void FallbackDownload(Job j)
    {
        YtDlp.Download(j.T.VideoId, CacheDir(), delegate(bool ok, string err)
        {
            try { BeginInvoke(new Action(delegate { OnJobDone(j, ok, err); })); } catch { }
        });
    }

    void OnJobDone(Job j, bool ok, string err)
    {
        string id = j.T.VideoId;
        jobs.Remove(id);
        RebuildMaps();
        if (ok && !cacheMap.ContainsKey(id) && !dlMap.ContainsKey(id))
        {
            ok = false;
            err = "The downloaded file could not be verified.";
        }

        bool isCurrent = cur != null && cur.Src == j.T.Src;
        if (ok)
        {
            Keep(j.T);
            string cp;
            if (j.Manual && cacheMap.TryGetValue(id, out cp)) MoveToDownloads(cp);
            EnforceCacheLimit();
            if (isCurrent && expectPlaying && !sawPlaying && (waitingForCache || mpvEngine == null)) TryUseCache();
        }
        else
        {
            if (isCurrent && waitingForCache)
            {
                waitingForCache = false;
                HandleFailed();
            }
            if ((j.Manual || isCurrent) && !dlErrShown)
            {
                dlErrShown = true;
                string msg = (err ?? "Download failed.").Replace("\n", " ");
                if (msg.Length > 200) msg = msg.Substring(0, 200);
                tray.ShowBalloonTip(5000, "Metrolist - download failed", msg, ToolTipIcon.Warning);
            }
        }
        UpdateStatusText(false);
        AfterLibraryChange();
    }

    void MoveToDownloads(string path)
    {
        try
        {
            string dest = Path.Combine(DownloadsDir(), Path.GetFileName(path));
            if (File.Exists(dest)) File.Delete(dest);
            try { File.Move(path, dest); }
            catch { File.Copy(path, dest, true); }
        }
        catch { }
        RebuildMaps();
    }

    void DownloadManual(Track t)
    {
        if (t == null || !t.IsOnline) return;
        Keep(t);
        if (IsDownloaded(t)) return;
        EnsureCached(t, true, false);
        UpdateStatusText(false);
        AfterLibraryChange();
    }

    void RemoveDownload(Track t)
    {
        string p;
        if (t == null || !t.IsOnline || !dlMap.TryGetValue(t.VideoId, out p)) return;
        if (cur != null && cur.Src == t.Src && srcIsFile && expectPlaying)
        {
            MessageBox.Show(this, "This song is playing right now. Remove it after it finishes.", "Metrolist");
            return;
        }
        try { File.Delete(p); } catch { }
        RebuildMaps();
        AfterLibraryChange();
    }

    // keeps the automatic cache under the size limit (oldest played first); downloads are never touched
    void EnforceCacheLimit()
    {
        if (cacheLimitMB <= 0) return;
        long limit = cacheLimitMB * 1024L * 1024L;
        List<FileInfo> files = new List<FileInfo>();
        foreach (string p in cacheMap.Values)
        {
            try { files.Add(new FileInfo(p)); } catch { }
        }
        long total = 0;
        foreach (FileInfo fi in files) total += fi.Length;
        if (total <= limit) return;
        foreach (FileInfo fi in files.OrderBy(x => x.LastWriteTimeUtc))
        {
            if (total <= limit) break;
            string id = Path.GetFileNameWithoutExtension(fi.Name);
            if (cur != null && cur.IsOnline && cur.VideoId == id) continue;
            long len = fi.Length;
            try { fi.Delete(); total -= len; cacheMap.Remove(id); } catch { }
        }
    }

    void ClearCache()
    {
        if (MessageBox.Show(this, "Delete the automatically cached songs?\n(Your downloads and your own music files are not touched.)",
            "Metrolist", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        foreach (string p in new List<string>(cacheMap.Values))
        {
            string id = Path.GetFileNameWithoutExtension(p);
            if (cur != null && cur.IsOnline && cur.VideoId == id && srcIsFile) continue;
            try { File.Delete(p); } catch { }
        }
        RebuildMaps();
        AfterLibraryChange();
    }

    void UpdateStatusText(bool force)
    {
        int n = 0;
        foreach (Job j in jobs.Values) if (j.Manual) n++;
        if (list != null) list.HasBusy = n > 0;
        string dl = n > 0 ? "   \u00B7   Downloading " + n + "\u2026" : "";
        if (!force && dl == lastDlText) return;
        lastDlText = dl;
        lblCount.Text = dl;
        lblCount.Visible = !string.IsNullOrEmpty(dl);
    }
}
