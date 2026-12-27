using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{    // ===============================================================
    //  Online streaming, background cache, manual downloads
    // ===============================================================
    static string CacheDir()
    {
        string d = Path.Combine(Path.Combine(AppDir(), "cache"), "songs");
        Directory.CreateDirectory(d);
        return d;
    }

    static string LegacyDownloadsDir()
    {
        string d = Path.Combine(AppDir(), "downloads");
        Directory.CreateDirectory(d);
        return d;
    }

    string DownloadsDir()
    {
        if (!string.IsNullOrEmpty(downloadFolder))
        {
            try { Directory.CreateDirectory(downloadFolder); return downloadFolder; } catch { }
        }
        return LegacyDownloadsDir();
    }

    bool HasConfiguredDownloadFolder()
    {
        return !string.IsNullOrEmpty(downloadFolder) && Directory.Exists(downloadFolder);
    }

    static string DownloadIndexPath()
    {
        return Path.Combine(AppDir(), "downloads.idx");
    }

    static string SanitizeDownloadFileName(Track t)
    {
        string title = (t != null && !string.IsNullOrEmpty(t.Title)) ? t.Title.Trim() : "";
        string artist = (t != null) ? (t.ArtistShown ?? "").Trim() : "";
        if (string.Equals(artist, "Unknown Artist", StringComparison.OrdinalIgnoreCase)) artist = "";
        string raw = (!string.IsNullOrEmpty(artist) && !string.IsNullOrEmpty(title))
            ? (artist + " - " + title)
            : (!string.IsNullOrEmpty(title) ? title : (t != null ? (t.VideoId ?? "track") : "track"));
        char[] bad = Path.GetInvalidFileNameChars();
        StringBuilder sb = new StringBuilder(raw.Length);
        bool prevSpace = false;
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (Array.IndexOf(bad, c) >= 0 || c < 32) c = ' ';
            if (char.IsWhiteSpace(c))
            {
                if (!prevSpace && sb.Length > 0) sb.Append(' ');
                prevSpace = true;
            }
            else
            {
                sb.Append(c);
                prevSpace = false;
            }
        }
        string clean = sb.ToString().Trim().TrimEnd('.');
        if (clean.Length > 120) clean = clean.Substring(0, 120).Trim().TrimEnd('.');
        return string.IsNullOrEmpty(clean) ? (t != null && !string.IsNullOrEmpty(t.VideoId) ? t.VideoId : "track") : clean;
    }

    void SaveDownloadIndex()
    {
        try
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in dlMap)
            {
                if (string.IsNullOrEmpty(kv.Key) || string.IsNullOrEmpty(kv.Value)) continue;
                sb.Append(Util.SanitizeField(kv.Key)).Append('\t').Append(Util.SanitizeField(kv.Value)).Append('\n');
            }
            AsyncTextFileWriter.Enqueue(DownloadIndexPath(), sb.ToString());
        }
        catch { }
    }

    void LoadDownloadIndex()
    {
        try
        {
            string p = DownloadIndexPath();
            if (!File.Exists(p)) return;
            foreach (string line in File.ReadAllLines(p, Encoding.UTF8))
            {
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                string id = line.Substring(0, tab).Trim();
                string fp = line.Substring(tab + 1).Trim();
                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(fp) && IsValidAudioFile(fp))
                    dlMap[id] = fp;
            }
        }
        catch { }
    }

    bool ChooseDownloadFolderDialog()
    {
        using (FolderBrowserDialog d = new FolderBrowserDialog())
        {
            d.Description = "Choose a folder where Metrolist will save downloaded songs";
            d.ShowNewFolderButton = true;
            string initial = !string.IsNullOrEmpty(downloadFolder) && Directory.Exists(downloadFolder)
                ? downloadFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (!string.IsNullOrEmpty(initial) && Directory.Exists(initial))
                d.SelectedPath = initial;
            if (d.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(d.SelectedPath))
                return false;
            try
            {
                Directory.CreateDirectory(d.SelectedPath);
                downloadFolder = d.SelectedPath.Trim();
                SaveSettings();
                RebuildMaps();
                if (view == ViewKind.Settings) RefreshSettings();
                return true;
            }
            catch (Exception ex)
            {
                M3DialogForm.ShowAlert(this, "Download folder", "Could not use that folder.\n" + ErrorText.Friendly(ex));
                return false;
            }
        }
    }

    bool EnsureDownloadFolderConfigured()
    {
        if (HasConfiguredDownloadFolder()) return true;
        if (M3DialogForm.ShowAlert(this,
            "Set up download folder",
            "Choose a folder on your PC where downloaded songs will be saved.\nDownloaded songs are saved as full-quality audio files separate from the stream cache.",
            "Choose folder", "Cancel", false) != DialogResult.OK)
            return false;
        return ChooseDownloadFolderDialog();
    }


    void OpenDownloadsFolderInExplorer()
    {
        if (!HasConfiguredDownloadFolder() && !EnsureDownloadFolderConfigured()) return;
        string dir = DownloadsDir();
        try
        {
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start("explorer.exe", "\"" + dir.Replace("\"", "") + "\"");
        }
        catch { }
    }

    void ShowDownloadedFileInExplorer(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path.Replace("\"", "") + "\"");
            else
                OpenDownloadsFolderInExplorer();
        }
        catch { }
    }

    static void ScanDir(string dir, Dictionary<string, string> map)
    {
        map.Clear();
        try
        {
            DateTime cutoff = DateTime.UtcNow.AddSeconds(-30);
            foreach (string f in Directory.GetFiles(dir))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (Array.IndexOf(CacheExts, ext) < 0) continue;
                try
                {
                    FileInfo fi = new FileInfo(f);
                    if (!fi.Exists || fi.Length <= 0)
                    {
                        if (fi.Exists && fi.LastWriteTimeUtc < cutoff) { try { fi.Delete(); } catch { } }
                        continue;
                    }
                    map[Path.GetFileNameWithoutExtension(f)] = f;
                }
                catch { }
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
        dlMap.Clear();
        if (HasConfiguredDownloadFolder())
        {
            LoadDownloadIndex();
        }
        else
        {
            string legDir = Path.Combine(AppDir(), "downloads");
            if (Directory.Exists(legDir))
                ScanDir(legDir, dlMap);
            LoadDownloadIndex();
        }
    }

    // -1 no button (local file), 0 not downloaded, 1 downloading, 2 downloaded
    int DlState(Track t)
    {
        if (t == null || !t.IsOnline) return -1;
        Job j;
        if (jobs.TryGetValue(t.VideoId, out j) && j.Manual) return 1;
        if (dlMap.ContainsKey(t.VideoId)) return 2;
        return 0;
    }

    bool IsEnginePlayingFile(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !srcIsFile || mpvEngine == null) return false;
        string curUrl = mpvEngine.URL;
        if (string.IsNullOrEmpty(curUrl)) return false;
        return string.Equals(curUrl, filePath, StringComparison.OrdinalIgnoreCase);
    }

    string GetDownloadedFormatSubtitle(Track t)
    {
        string p;
        if (t != null && !string.IsNullOrEmpty(t.VideoId) && dlMap.TryGetValue(t.VideoId, out p) && !string.IsNullOrEmpty(p))
        {
            string ext = Path.GetExtension(p).TrimStart('.').ToUpperInvariant();
            if (!string.IsNullOrEmpty(ext)) return ext + " \u2022 Change format or remove";
        }
        return "Change format or remove";
    }

    float DlProgress(Track t)
    {
        if (t == null || !t.IsOnline) return -1f;
        Job j;
        if (!jobs.TryGetValue(t.VideoId, out j) || !j.Manual) return -1f;
        if (j.Tagging) return 0.99f;
        if (j.TotalBytes > 0) return Math.Max(0f, Math.Min(1f, (float)j.BytesDone / j.TotalBytes));
        return -1f;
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

    static bool IsValidAudioFile(string path)
    {
        if (!Playable(path)) return false;
        try
        {
            FileInfo fi = new FileInfo(path);
            return fi.Exists && fi.Length > 0;
        }
        catch { return false; }
    }

    bool IsValidCachedOrDownloaded(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        string p;
        if (dlMap.TryGetValue(id, out p) && IsValidAudioFile(p)) return true;
        if (cacheMap.TryGetValue(id, out p) && IsValidAudioFile(p)) return true;
        return false;
    }

    // file to play for an online track: automatic stream cache first so downloaded files stay unlocked and separate, then manual download for offline playback
    string PlayablePath(Track t)
    {
        if (t == null || !t.IsOnline) return null;
        string p;
        if (cacheMap.TryGetValue(t.VideoId, out p) && IsValidAudioFile(p)) return p;
        if (dlMap.TryGetValue(t.VideoId, out p) && IsValidAudioFile(p)) return p;
        return null;
    }

    void AfterLibraryChange()
    {
        if (view == ViewKind.Offline) RefreshList(true); else list.Invalidate();
    }

    Track GetOnline(string id, string title, string uploader, int dur, string channelId, string album = null, int year = 0, List<KeyValuePair<string, string>> artists = null)
    {
        int cDur;
        if (dur <= 0 && MetrolistBrowse.TryGetCachedDuration(id, out cDur)) dur = cDur;
        if (dur > 0) MetrolistBrowse.CacheDuration(id, dur);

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
            if (t.Dur <= 0 && dur > 0) t.Dur = dur;
            ApplyTrackOverride(t);
            return t;
        }
        t = Track.FromOnline(id, title, uploader, dur);
        t.ChannelId = channelId ?? "";
        if (artists != null && artists.Count > 0) t.Artists = artists;
        if (!string.IsNullOrEmpty(album)) t.Album = album;
        if (year > 0) t.Year = year;
        ApplyTrackOverride(t);
        onlineAll[key] = t;
        byPath[key] = t;
        return t;
    }

    void KeepNoSave(Track t)
    {
        if (t == null || !t.IsOnline) return;
        onlineAll[t.Src] = t;
        byPath[t.Src] = t;
        kept.Add(t.Src);
    }

    void Keep(Track t)
    {
        if (t == null || !t.IsOnline) return;
        onlineAll[t.Src] = t;
        byPath[t.Src] = t;
        if (kept.Add(t.Src)) SaveOnline();
    }

    static class AsyncTextFileWriter
    {
        sealed class Slot
        {
            public readonly object Lock = new object();
            public string Pending;
            public bool Running;
        }

        static readonly object mapLock = new object();
        static readonly Dictionary<string, Slot> slots = new Dictionary<string, Slot>(StringComparer.OrdinalIgnoreCase);

        static Slot GetSlot(string path)
        {
            lock (mapLock)
            {
                Slot s;
                if (!slots.TryGetValue(path, out s))
                {
                    s = new Slot();
                    slots[path] = s;
                }
                return s;
            }
        }

        public static void Enqueue(string path, string content)
        {
            if (string.IsNullOrEmpty(path)) return;
            Slot s = GetSlot(path);
            bool start = false;
            lock (s.Lock)
            {
                s.Pending = content ?? "";
                if (!s.Running)
                {
                    s.Running = true;
                    start = true;
                }
            }
            if (start) ThreadPool.QueueUserWorkItem(delegate { Drain(path, s); });
        }

        static void Drain(string path, Slot s)
        {
            while (true)
            {
                string data;
                lock (s.Lock)
                {
                    data = s.Pending;
                    s.Pending = null;
                    if (data == null)
                    {
                        s.Running = false;
                        Monitor.PulseAll(s.Lock);
                        return;
                    }
                }
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    string tmp = path + ".tmp";
                    File.WriteAllText(tmp, data, Encoding.UTF8);
                    File.Copy(tmp, path, true);
                    try { File.Delete(tmp); } catch { }
                }
                catch
                {
                    try { File.WriteAllText(path, data, Encoding.UTF8); } catch { }
                }
            }
        }

        public static void FlushAll(int timeoutMs)
        {
            List<Slot> snap;
            lock (mapLock) snap = new List<Slot>(slots.Values);
            int deadline = Environment.TickCount + Math.Max(0, timeoutMs);
            foreach (Slot s in snap)
            {
                lock (s.Lock)
                {
                    while (s.Running)
                    {
                        int rem = unchecked(deadline - Environment.TickCount);
                        if (rem <= 0) break;
                        Monitor.Wait(s.Lock, rem);
                    }
                }
            }
        }
    }

    void SaveOnline()
    {
        if (skipSaveOnExit) return;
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
                sb.Append(t.VideoId).Append('\t').Append(Util.SanitizeField(t.Title)).Append('\t')
                  .Append(Util.SanitizeField(t.Artist)).Append('\t').Append(t.Dur).Append('\t').Append(Util.SanitizeField(t.ChannelId ?? "")).Append('\n');
            }
            AsyncTextFileWriter.Enqueue(Path.Combine(AppDir(), "online.cache"), sb.ToString());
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
        if (pauseListeningHistory || t == null || string.IsNullOrEmpty(t.Src)) return;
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
            StringBuilder sb = new StringBuilder();
            foreach (HistoryEntry he in historyEntries)
            {
                if (string.IsNullOrEmpty(he.Src)) continue;
                if (he.Ts > 0) sb.Append(he.Ts).Append('\t').Append(he.Src).AppendLine();
                else sb.Append(he.Src).AppendLine();
            }
            AsyncTextFileWriter.Enqueue(Path.Combine(AppDir(), "history.txt"), sb.ToString());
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
    const int MaxConcurrentDownloads = 2;
    const int MaxUrgentConcurrentDownloads = 3;
    const int DownloadStaleWatchdogSec = 135;
    int activeDownloadWorkers = 0;
    readonly List<string> downloadQueueOrder = new List<string>();
    int lastDownloadTickMs = 0;
    readonly HashSet<string> modalDlIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    int modalDlTotal = 0;
    int modalDlDone = 0;
    string modalDlLastPath = "";

    // Saves a song to disk. manual=false: automatic cache (evictable). manual=true: kept in Downloads.
    void EnsureCached(Track t, bool manual, bool urgent, bool forceRedownload = false)
    {
        if (t == null || !t.IsOnline) return;
        string id = t.VideoId;
        if (!forceRedownload || !manual)
        {
            string dp;
            if (dlMap.TryGetValue(id, out dp))
            {
                if (IsValidAudioFile(dp)) return;
                try { File.Delete(dp); } catch { }
                dlMap.Remove(id);
            }
        }
        if (!manual)
        {
            string cp;
            if (cacheMap.TryGetValue(id, out cp))
            {
                if (IsValidAudioFile(cp)) return;
                try { File.Delete(cp); } catch { }
                cacheMap.Remove(id);
            }
        }

        Job existing;
        if (jobs.TryGetValue(id, out existing))
        {
            bool upgradingToManual = manual && !existing.Manual;
            if (manual)
            {
                existing.Manual = true;
                if (existing.MaxAutoRetries < 3) existing.MaxAutoRetries = 3;
            }
            if (urgent)
            {
                existing.Urgent = true;
                existing.PlayGen = playGen;
            }
            if (upgradingToManual && existing.Running)
            {
                existing.AttemptGen++;
                existing.Running = false;
                if (activeDownloadWorkers > 0) activeDownloadWorkers--;
                existing.WaitingRetry = false;
                existing.NextRetryUtc = DateTime.MinValue;
                EnqueueDownloadId(id, urgent);
                PumpDownloadQueue();
            }
            else if (existing.WaitingRetry && (manual || urgent))
            {
                existing.WaitingRetry = false;
                existing.NextRetryUtc = DateTime.MinValue;
                EnqueueDownloadId(id, urgent);
                PumpDownloadQueue();
            }
            else if (existing.Running && (DateTime.UtcNow - existing.StartedUtc).TotalSeconds > DownloadStaleWatchdogSec)
            {
                existing.AttemptGen++;
                existing.Running = false;
                if (activeDownloadWorkers > 0) activeDownloadWorkers--;
                existing.ForceRefreshSession = true;
                existing.ClientIndex = (existing.ClientIndex + 1) % 3;
                EnqueueDownloadId(id, urgent);
                PumpDownloadQueue();
            }
            else if (!existing.Running && !existing.WaitingRetry)
            {
                EnqueueDownloadId(id, urgent);
                PumpDownloadQueue();
            }
            UpdateStatusText(false);
            return;
        }

        Job j = new Job();
        j.T = t;
        j.Manual = manual;
        j.Urgent = urgent;
        j.PlayGen = urgent ? playGen : 0;
        j.MaxAutoRetries = manual ? 3 : 1;
        j.EnqueuedUtc = DateTime.UtcNow;
        jobs[id] = j;
        EnqueueDownloadId(id, urgent);
        UpdateStatusText(false);
        PumpDownloadQueue();
    }

    void EnqueueDownloadId(string id, bool urgent)
    {
        if (string.IsNullOrEmpty(id)) return;
        int idx = downloadQueueOrder.IndexOf(id);
        if (idx >= 0)
        {
            if (urgent && idx > 0)
            {
                downloadQueueOrder.RemoveAt(idx);
                downloadQueueOrder.Insert(0, id);
            }
            return;
        }
        if (urgent) downloadQueueOrder.Insert(0, id);
        else downloadQueueOrder.Add(id);
    }

    void PumpDownloadQueue()
    {
        for (int i = downloadQueueOrder.Count - 1; i >= 0; i--)
        {
            string qid = downloadQueueOrder[i];
            Job qj;
            if (!jobs.TryGetValue(qid, out qj) || qj.Cancelled || qj.Running || qj.WaitingRetry)
                downloadQueueOrder.RemoveAt(i);
        }

        while (downloadQueueOrder.Count > 0)
        {
            int pickIdx = -1;
            for (int i = 0; i < downloadQueueOrder.Count; i++)
            {
                Job cand;
                if (jobs.TryGetValue(downloadQueueOrder[i], out cand) && cand.Urgent) { pickIdx = i; break; }
            }
            if (pickIdx < 0)
            {
                for (int i = 0; i < downloadQueueOrder.Count; i++)
                {
                    Job cand;
                    if (jobs.TryGetValue(downloadQueueOrder[i], out cand) && cand.Manual) { pickIdx = i; break; }
                }
            }
            if (pickIdx < 0) pickIdx = 0;

            string nextId = downloadQueueOrder[pickIdx];
            Job nextJob;
            if (!jobs.TryGetValue(nextId, out nextJob))
            {
                downloadQueueOrder.RemoveAt(pickIdx);
                continue;
            }

            int cap = nextJob.Urgent ? MaxUrgentConcurrentDownloads : MaxConcurrentDownloads;
            if (activeDownloadWorkers >= cap) break;

            downloadQueueOrder.RemoveAt(pickIdx);
            nextJob.Cancelled = false;
            nextJob.WaitingRetry = false;
            nextJob.Running = true;
            nextJob.StartedUtc = DateTime.UtcNow;
            nextJob.AttemptGen++;
            activeDownloadWorkers++;
            StartDownloadAttempt(nextJob, nextJob.AttemptGen);
        }
        UpdateStatusText(false);
    }

    void StartDownloadAttempt(Job j, int attemptGen)
    {
        string id = j.T.VideoId;
        string targetDir = j.Manual ? DownloadsDir() : CacheDir();
        string baseName = j.Manual ? SanitizeDownloadFileName(j.T) : null;
        int qMode = j.Manual ? Math.Max(0, Math.Min(2, downloadQuality)) : -1;
        j.BytesDone = 0;
        j.TotalBytes = 0;
        j.Tagging = false;

        Action<long, long> onProg = null;
        Action<string> onPost = null;
        if (j.Manual)
        {
            onProg = delegate(long doneB, long totalB)
            {
                j.BytesDone = doneB;
                j.TotalBytes = totalB;
                try
                {
                    if (!IsDisposed && IsHandleCreated && !j.Cancelled && j.AttemptGen == attemptGen)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (IsDisposed || j.Cancelled || j.AttemptGen != attemptGen) return;
                            UpdateStatusText(false);
                            if (downloadOverlay != null && downloadOverlay.Visible && modalDlIds.Contains(id))
                                downloadOverlay.UpdateProgress(id, doneB, totalB, j.Tagging, modalDlDone, modalDlTotal, j.T);
                            if (list != null && list.Visible) list.Invalidate();
                            if (queueSidebar != null && queueSidebar.Visible) queueSidebar.Invalidate();
                        }));
                    }
                }
                catch { }
            };
            onPost = delegate(string savedPath)
            {
                bool isM4a = savedPath.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase);
                j.Tagging = true;
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (IsDisposed) return;
                            UpdateStatusText(false);
                            if (downloadOverlay != null && downloadOverlay.Visible && modalDlIds.Contains(id))
                                downloadOverlay.UpdateProgress(id, j.BytesDone, j.TotalBytes, true, modalDlDone, modalDlTotal, j.T);
                        }));
                    }
                }
                catch { }
                byte[] cover = Mp4TagWriter.FetchCoverJpeg(j.T);
                if (isM4a)
                    Mp4TagWriter.EmbedTags(savedPath, j.T.Title ?? "", j.T.ArtistShown ?? "", j.T.Album ?? "", j.T.Year, cover);
                if (cover != null && cover.Length > 128)
                    ArtLoader.SaveLocalCoverCache(savedPath, cover);
                ArtLoader.LinkTrackArtSource(savedPath, j.T.Src);
                j.Tagging = false;
            };
        }

        YouTubeCatalogService.Download(id, targetDir, baseName, qMode, j.ClientIndex, j.ForceRefreshSession,
            delegate { return IsDisposed || j.Cancelled || j.AttemptGen != attemptGen; },
            onProg,
            onPost,
            delegate(bool ok, string finalPath, string err, bool retryable)
            {
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke(new Action(delegate { OnJobDone(j, attemptGen, ok, finalPath, err, retryable); }));
                }
                catch { }
            });
    }

    void OnJobDone(Job j, int attemptGen, bool ok, string finalPath, string err, bool retryable)
    {
        if (j == null || j.T == null) return;
        string id = j.T.VideoId;
        Job current;
        if (!jobs.TryGetValue(id, out current) || current != j || j.Cancelled || j.AttemptGen != attemptGen)
            return;

        j.Running = false;
        j.Tagging = false;
        if (activeDownloadWorkers > 0) activeDownloadWorkers--;
        if (ok && j.Manual)
        {
            if (!string.IsNullOrEmpty(finalPath) && IsValidAudioFile(finalPath))
            {
                string prevPath;
                bool hadPrev = dlMap.TryGetValue(id, out prevPath);
                if (hadPrev && !string.IsNullOrEmpty(prevPath) && !string.Equals(prevPath, finalPath, StringComparison.OrdinalIgnoreCase))
                {
                    if (!IsEnginePlayingFile(prevPath) && File.Exists(prevPath))
                    {
                        try { File.Delete(prevPath); } catch { }
                    }
                    string prevDir = Path.GetDirectoryName(prevPath) ?? "";
                    string newDir = Path.GetDirectoryName(finalPath) ?? "";
                    string prevExt = Path.GetExtension(prevPath) ?? "";
                    string newExt = Path.GetExtension(finalPath) ?? "";
                    if (string.Equals(prevDir, newDir, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(prevExt, newExt, StringComparison.OrdinalIgnoreCase) &&
                        !File.Exists(prevPath))
                    {
                        try { File.Move(finalPath, prevPath); finalPath = prevPath; } catch { }
                    }
                }
                dlMap[id] = finalPath;
                SaveDownloadIndex();
            }
            else
            {
                ok = false;
                err = "The downloaded file could not be verified.";
                retryable = true;
            }
        }
        else
        {
            RebuildMaps();
            if (ok && !IsValidCachedOrDownloaded(id))
            {
                ok = false;
                err = "The downloaded file could not be verified.";
                retryable = true;
            }
        }

        bool isCurrent = cur != null && cur.Src == j.T.Src && (j.PlayGen == 0 || j.PlayGen == playGen);
        if (ok)
        {
            jobs.Remove(id);
            Keep(j.T);
            EnforceCacheLimit();
            if (isCurrent && expectPlaying && !sawPlaying && (waitingForCache || mpvEngine == null)) TryUseCache(playGen);
            if (j.Manual)
            {
                if (queueSidebar != null && queueSidebar.Visible) queueSidebar.Invalidate();
                string donePath = finalPath;
                bool trackedInModal = modalDlIds.Remove(id);
                if (trackedInModal)
                {
                    modalDlDone++;
                    modalDlLastPath = donePath;
                    if (downloadOverlay != null && downloadOverlay.Visible)
                    {
                        if (modalDlIds.Count == 0)
                            downloadOverlay.MarkCompleted(modalDlDone, modalDlTotal, modalDlLastPath);
                        else
                            downloadOverlay.UpdateProgress(id, j.TotalBytes, j.TotalBytes, false, modalDlDone, modalDlTotal, null);
                    }
                    else if (undoSnackbar != null && Visible && WindowState != FormWindowState.Minimized)
                    {
                        undoSnackbar.ShowTrackNotification("Downloaded", j.T, delegate { ShowDownloadedFileInExplorer(donePath); }, 4500, "Open");
                    }
                }
                else
                {
                    if (undoSnackbar != null && Visible && WindowState != FormWindowState.Minimized)
                        undoSnackbar.ShowTrackNotification("Downloaded", j.T, delegate { ShowDownloadedFileInExplorer(donePath); }, 4500, "Open");
                    else if (tray != null)
                        tray.ShowBalloonTip(3500, "Metrolist - downloaded", j.T.Title ?? "Song saved offline", ToolTipIcon.Info);
                }
                if (expressiveDrawer != null && expressiveDrawer.Visible) expressiveDrawer.RefreshCurrentModel();
            }
        }
        else
        {
            HandleJobFailureOrRetry(j, isCurrent, err, retryable);
        }
        PumpDownloadQueue();
        UpdateStatusText(false);
        AfterLibraryChange();
    }

    void HandleJobFailureOrRetry(Job j, bool isCurrent, string err, bool retryable)
    {
        string id = j.T.VideoId;
        if (retryable && j.RetryCount < j.MaxAutoRetries && !IsDisposed)
        {
            j.RetryCount++;
            j.ClientIndex = (j.ClientIndex + 1) % 3;
            j.ForceRefreshSession = true;
            int delaySec = j.RetryCount == 1 ? 2 : (j.RetryCount == 2 ? 5 : 12);
            j.WaitingRetry = true;
            j.LastError = err;
            j.NextRetryUtc = DateTime.UtcNow.AddSeconds(delaySec);
#if METROLIST_DEV
            DiagnosticsLogService.LogPlayback("DownloadRetry", "Retry " + j.RetryCount + "/" + j.MaxAutoRetries + " for " + (j.T.Title ?? id) + " in " + delaySec + "s (" + (err ?? "error") + ")");
#endif
            return;
        }

        jobs.Remove(id);
        bool failedInModal = modalDlIds.Remove(id);
        if (failedInModal && downloadOverlay != null && downloadOverlay.Visible)
        {
            if (modalDlIds.Count == 0)
                downloadOverlay.MarkError((err ?? "Download failed.").Replace("\n", " "));
        }
#if METROLIST_DEV
        DiagnosticsLogService.LogPlayback("DownloadFailed", (j.T.Title ?? id) + ": " + (err ?? "Download failed."));
#endif
        if (isCurrent && waitingForCache)
        {
            waitingForCache = false;
            HandleFailed();
        }
        if ((j.Manual || isCurrent) && unchecked(Environment.TickCount - lastDlErrTick) > 4000)
        {
            lastDlErrTick = Environment.TickCount;
            string msg = (err ?? "Download failed.").Replace("\n", " ");
            if (msg.Length > 120) msg = msg.Substring(0, 120);
            string what = string.IsNullOrEmpty(j.T.Title) ? "Download failed" : ("Download failed - " + j.T.Title);
            Track retryT = j.T;
            bool retryManual = j.Manual;
            if (undoSnackbar != null && Visible && WindowState != FormWindowState.Minimized)
                undoSnackbar.ShowError(what, msg, delegate { EnsureCached(retryT, retryManual, false); }, 6500);
            else if (tray != null)
                tray.ShowBalloonTip(5000, "Metrolist - download failed", msg, ToolTipIcon.Warning);
        }
    }

    void TickDownloadQueue()
    {
        if (jobs.Count == 0 || IsDisposed) return;
        int nowTick = Environment.TickCount;
        if (unchecked(nowTick - lastDownloadTickMs) < 500) return;
        lastDownloadTickMs = nowTick;

        DateTime now = DateTime.UtcNow;
        bool needPump = false;
        List<Job> snap = new List<Job>(jobs.Values);
        for (int i = 0; i < snap.Count; i++)
        {
            Job j = snap[i];
            if (j == null || j.T == null || j.Cancelled) continue;
            if (j.WaitingRetry && now >= j.NextRetryUtc)
            {
                j.WaitingRetry = false;
                EnqueueDownloadId(j.T.VideoId, j.Urgent);
                needPump = true;
            }
            else if (j.Running && (now - j.StartedUtc).TotalSeconds > DownloadStaleWatchdogSec)
            {
                j.AttemptGen++;
                j.Running = false;
                if (activeDownloadWorkers > 0) activeDownloadWorkers--;
                bool isCurrent = cur != null && cur.Src == j.T.Src && (j.PlayGen == 0 || j.PlayGen == playGen);
#if METROLIST_DEV
                DiagnosticsLogService.LogPlayback("DownloadWatchdog", "Recovering stalled download for " + (j.T.Title ?? j.T.VideoId));
#endif
                HandleJobFailureOrRetry(j, isCurrent, "Download timed out.", true);
                needPump = true;
            }
        }
        if (needPump)
        {
            PumpDownloadQueue();
            UpdateStatusText(false);
            AfterLibraryChange();
        }
    }

    void CancelDownload(Track t)
    {
        if (t == null || !t.IsOnline) return;
        string id = t.VideoId;
        Job j;
        if (!jobs.TryGetValue(id, out j)) return;
        j.Cancelled = true;
        j.AttemptGen++;
        if (j.Running && activeDownloadWorkers > 0) activeDownloadWorkers--;
        jobs.Remove(id);
        modalDlIds.Remove(id);
        downloadQueueOrder.Remove(id);
        PumpDownloadQueue();
        UpdateStatusText(false);
        AfterLibraryChange();
        if (expressiveDrawer != null && expressiveDrawer.Visible) expressiveDrawer.RefreshCurrentModel();
        if (queueSidebar != null && queueSidebar.Visible) queueSidebar.Invalidate();
    }

    string GetDownloadStatusLabel(Track t)
    {
        if (t == null || !t.IsOnline) return "Downloading\u2026";
        Job j;
        if (!jobs.TryGetValue(t.VideoId, out j)) return "Downloading\u2026";
        if (j.WaitingRetry) return "Retrying (" + j.RetryCount + "/" + j.MaxAutoRetries + ")\u2026";
        if (!j.Running) return "Queued\u2026";
        if (j.Tagging) return "Saving artwork & tags\u2026";
        if (j.RetryCount > 0) return "Retrying (" + j.RetryCount + "/" + j.MaxAutoRetries + ")\u2026";
        if (j.TotalBytes > 0 && j.BytesDone > 0)
        {
            int pct = Math.Max(0, Math.Min(100, (int)Math.Round(j.BytesDone * 100.0 / j.TotalBytes)));
            return string.Format("Downloading {0}% ({1} / {2})", pct, Util.FmtBytes(j.BytesDone), Util.FmtBytes(j.TotalBytes));
        }
        if (j.BytesDone > 0)
            return "Downloading " + Util.FmtBytes(j.BytesDone) + "\u2026";
        return "Downloading\u2026";
    }

    void StartModalDownload(List<Track> tracks, int quality)
    {
        if (tracks == null || tracks.Count == 0) return;
        downloadQuality = Math.Max(0, Math.Min(2, quality));
        SaveSettings();
        modalDlIds.Clear();
        modalDlDone = 0;
        modalDlTotal = 0;
        modalDlLastPath = "";
        bool allowRedownload = tracks.Count == 1;
        for (int i = 0; i < tracks.Count; i++)
        {
            Track t = tracks[i];
            if (t == null || !t.IsOnline || (!allowRedownload && IsDownloaded(t))) continue;
            modalDlIds.Add(t.VideoId);
            modalDlTotal++;
            Keep(t);
            EnsureCached(t, true, false, allowRedownload);
        }
        if (modalDlTotal == 0 && downloadOverlay != null && downloadOverlay.Visible)
            downloadOverlay.MarkCompleted(0, 0, DownloadsDir());
        UpdateStatusText(false);
        AfterLibraryChange();
        if (expressiveDrawer != null && expressiveDrawer.Visible) expressiveDrawer.RefreshCurrentModel();
    }

    void CancelModalDownloads(List<Track> tracks)
    {
        if (tracks != null)
        {
            for (int i = 0; i < tracks.Count; i++)
                if (tracks[i] != null) CancelDownload(tracks[i]);
        }
        modalDlIds.Clear();
        modalDlDone = 0;
        modalDlTotal = 0;
    }

    void DownloadManual(Track t, bool allowRedownload = false)
    {
        if (t == null || !t.IsOnline) return;
        if (!allowRedownload && IsDownloaded(t)) return;
        int initialQ = Math.Max(0, Math.Min(2, downloadQuality));
        string curPath;
        if (allowRedownload && dlMap.TryGetValue(t.VideoId, out curPath) && !string.IsNullOrEmpty(curPath))
        {
            if (curPath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase)) initialQ = 2;
            else if (initialQ == 2) initialQ = 0;
        }
        List<Track> single = new List<Track>();
        single.Add(t);
        EnsureDownloadOverlay().ShowForTracks(this, single, initialQ,
            HasConfiguredDownloadFolder() ? downloadFolder : "", IsDownloaded(t));
    }

    void DownloadManualBatch(IEnumerable<Track> tracks)
    {
        if (tracks == null) return;
        List<Track> todo = new List<Track>();
        foreach (Track t in tracks)
        {
            if (t != null && t.IsOnline && !IsDownloaded(t) && DlState(t) == 0)
                todo.Add(t);
        }
        if (todo.Count == 0) return;
        EnsureDownloadOverlay().ShowForTracks(this, todo, Math.Max(0, Math.Min(2, downloadQuality)),
            HasConfiguredDownloadFolder() ? downloadFolder : "");
    }

    bool RemoveDownload(Track t)
    {
        string p;
        if (t == null || !t.IsOnline || !dlMap.TryGetValue(t.VideoId, out p)) return false;
        if (IsEnginePlayingFile(p))
        {
            M3DialogForm.ShowAlert(this, "Metrolist", "This song is currently playing from the downloaded file. Remove it after it finishes.");
            return false;
        }
        try { if (File.Exists(p)) File.Delete(p); }
        catch
        {
            M3DialogForm.ShowAlert(this, "Metrolist", "Could not remove the downloaded file because it is in use by another app.");
            return false;
        }
        dlMap.Remove(t.VideoId);
        SaveDownloadIndex();
        RebuildMaps();
        AfterLibraryChange();
        if (expressiveDrawer != null && expressiveDrawer.Visible) expressiveDrawer.RefreshCurrentModel();
        if (queueSidebar != null && queueSidebar.Visible) queueSidebar.Invalidate();
        return true;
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
        if (M3DialogForm.ShowAlert(this, "Clear Cache",
            "Delete the automatically cached songs?\n(Your downloads and your own music files are not touched.)",
            "Delete", "Cancel", true) != DialogResult.OK) return;
        foreach (string p in new List<string>(cacheMap.Values))
        {
            string id = Path.GetFileNameWithoutExtension(p);
            if (cur != null && cur.IsOnline && cur.VideoId == id && srcIsFile) continue;
            try { File.Delete(p); } catch { }
        }
        RebuildMaps();
        AfterLibraryChange();
    }

    void ClearDownloads()
    {
        if (M3DialogForm.ShowAlert(this, "Clear Downloads",
            "Delete all downloaded songs stored for offline playback?\n(Your local music files and playlists are kept.)",
            "Delete", "Cancel", true) != DialogResult.OK) return;
        foreach (KeyValuePair<string, string> kv in new List<KeyValuePair<string, string>>(dlMap))
        {
            if (IsEnginePlayingFile(kv.Value)) continue;
            try
            {
                if (File.Exists(kv.Value)) File.Delete(kv.Value);
                if (!File.Exists(kv.Value)) dlMap.Remove(kv.Key);
            }
            catch { }
        }
        SaveDownloadIndex();
        RebuildMaps();
        AfterLibraryChange();
    }

    void UpdateStatusText(bool force)
    {
        int totalManual = 0;
        int running = 0;
        int queued = 0;
        int retrying = 0;
        long progDone = 0;
        long progTotal = 0;
        bool anyTagging = false;
        foreach (Job j in jobs.Values)
        {
            if (!j.Manual) continue;
            totalManual++;
            if (j.WaitingRetry) retrying++;
            else if (j.Running)
            {
                running++;
                if (j.Tagging) anyTagging = true;
                if (j.TotalBytes > 0) { progDone += j.BytesDone; progTotal += j.TotalBytes; }
            }
            else queued++;
        }
        if (list != null) list.HasBusy = totalManual > 0;
        string dl = "";
        if (totalManual > 0)
        {
            string pctTxt = "";
            if (anyTagging && totalManual == 1) pctTxt = " (saving tags)";
            else if (progTotal > 0 && progDone > 0)
                pctTxt = " (" + Math.Max(0, Math.Min(100, (int)Math.Round(progDone * 100.0 / progTotal))) + "%)";
            if (queued > 0)
                dl = "   \u00B7   Downloading " + Math.Max(1, running) + pctTxt + " (" + queued + " queued)\u2026";
            else if (running == 0 && retrying > 0)
                dl = "   \u00B7   Retrying " + retrying + (retrying == 1 ? " download\u2026" : " downloads\u2026");
            else
                dl = "   \u00B7   Downloading " + totalManual + pctTxt + "\u2026";
        }
        if (!force && dl == lastDlText) return;
        lastDlText = dl;
        lblCount.Text = dl;
        lblCount.Visible = !string.IsNullOrEmpty(dl);
    }
}
