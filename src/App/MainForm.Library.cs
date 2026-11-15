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
    //  Library scanning + metadata
    // ===============================================================
    static bool IsAudio(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return Array.IndexOf(AudioExts, ext) >= 0;
    }

    void AddFolderDialog()
    {
        using (FolderBrowserDialog d = new FolderBrowserDialog())
        {
            d.Description = "Choose a folder that contains your music";
            if (d.ShowDialog(this) == DialogResult.OK)
            {
                if (!folders.Contains(d.SelectedPath, StringComparer.OrdinalIgnoreCase))
                {
                    folders.Add(d.SelectedPath);
                    SaveSettings();
                }
                ScanAsync();
            }
        }
    }

    static void Walk(string dir, List<string> acc)
    {
        try
        {
            foreach (string f in Directory.GetFiles(dir))
                if (IsAudio(f)) acc.Add(f);
        }
        catch { }
        try
        {
            foreach (string d in Directory.GetDirectories(dir)) Walk(d, acc);
        }
        catch { }
    }

    void ScanAsync()
    {
        string[] dirs = folders.ToArray();
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<string> found = new List<string>();
            foreach (string d in dirs) Walk(d, found);
            try { BeginInvoke(new Action(delegate { MergeScan(found); })); } catch { }
        });
    }

    void MergeScan(List<string> found)
    {
        HashSet<string> set = new HashSet<string>(found, StringComparer.OrdinalIgnoreCase);
        library.RemoveAll(t => !t.Temp && !set.Contains(t.Src));
        byPath.Clear();
        foreach (Track t in library) byPath[t.Src] = t;
        foreach (KeyValuePair<string, Track> kv in onlineAll) byPath[kv.Key] = kv.Value;
        foreach (string p in found)
        {
            Track t;
            if (byPath.TryGetValue(p, out t)) { t.Temp = false; continue; }
            t = Track.FromPath(p);
            library.Add(t);
            byPath[p] = t;
            metaQueue.Enqueue(t);
        }
        if (metaQueue.Count > 0 && wmpOk) metaTimer.Start();
        RefreshList(true);
        SaveCache();
    }

    void OpenPaths(IEnumerable<string> paths, bool play)
    {
        List<Track> toPlay = new List<Track>();
        bool newFolder = false;
        foreach (string p in paths)
        {
            if (Directory.Exists(p))
            {
                if (!folders.Contains(p, StringComparer.OrdinalIgnoreCase)) { folders.Add(p); newFolder = true; }
            }
            else if (File.Exists(p) && IsAudio(p))
            {
                Track t;
                if (!byPath.TryGetValue(p, out t))
                {
                    t = Track.FromPath(p);
                    t.Temp = true;
                    library.Add(t);
                    byPath[p] = t;
                    metaQueue.Enqueue(t);
                }
                toPlay.Add(t);
            }
        }
        if (newFolder) { SaveSettings(); ScanAsync(); }
        if (metaQueue.Count > 0 && wmpOk) metaTimer.Start();
        if (play && toPlay.Count > 0) StartQueue(toPlay, 0, false);
        RefreshList(true);
    }

    void LoadMeta(Track t)
    {
        try
        {
            dynamic m = wmp.newMedia(t.Src);
            string ti = m.getItemInfo("Title");
            string ar = m.getItemInfo("Artist");
            string al = m.getItemInfo("Album");
            string tn = m.getItemInfo("WM/TrackNumber");
            double d = Convert.ToDouble(m.duration);
            if (!string.IsNullOrWhiteSpace(ti) && ti.Trim() != Path.GetFileNameWithoutExtension(t.Src)) t.Title = ti.Trim();
            if (!string.IsNullOrWhiteSpace(ar)) t.Artist = ar.Trim();
            if (!string.IsNullOrWhiteSpace(al)) t.Album = al.Trim();
            if (d > 0) t.Dur = (int)Math.Round(d);
            if (!string.IsNullOrEmpty(tn))
            {
                int slash = tn.IndexOf('/');
                int no;
                if (int.TryParse(slash > 0 ? tn.Substring(0, slash) : tn, out no)) t.No = no;
            }
            try { Marshal.ReleaseComObject((object)m); } catch { }
        }
        catch { }
        t.Meta = true;
        try { t.Stamp = new FileInfo(t.Src).LastWriteTimeUtc.Ticks; } catch { }
    }

    void OnMetaTick(object sender, EventArgs e)
    {
        if (!wmpOk) { metaTimer.Stop(); return; }
        Stopwatch sw = Stopwatch.StartNew();
        while (metaQueue.Count > 0 && sw.ElapsedMilliseconds < 30)
        {
            Track t = metaQueue.Dequeue();
            if (!t.Meta) { LoadMeta(t); metaDirty = true; }
        }
        bool done = metaQueue.Count == 0;
        if (metaDirty && (done || (DateTime.Now - lastMetaRefresh).TotalMilliseconds > 900))
        {
            metaDirty = false;
            lastMetaRefresh = DateTime.Now;
            RefreshList(true);
            bar.Invalidate();
        }
        if (done)
        {
            metaTimer.Stop();
            SaveCache();
        }
    }
}
