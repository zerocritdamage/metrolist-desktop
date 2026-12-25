using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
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
                    if (view == ViewKind.Settings) RefreshSettings();
                }
                ScanAsync();
            }
        }
    }

    void AddAudioFilesDialog()
    {
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "Select Offline Audio Files";
            ofd.Multiselect = true;
            ofd.Filter = "Audio files (*.mp3;*.m4a;*.aac;*.wma;*.wav;*.flac;*.ogg;*.opus)|*.mp3;*.m4a;*.aac;*.wma;*.wav;*.flac;*.ogg;*.opus|All files (*.*)|*.*";
            if (ofd.ShowDialog(this) != DialogResult.OK || ofd.FileNames == null || ofd.FileNames.Length == 0) return;
            OpenPaths(ofd.FileNames, false);
            SaveCache();
            if (view == ViewKind.Browse && string.Equals(browseTitle, "Uploaded", StringComparison.OrdinalIgnoreCase))
                browseStaticTracks = CollectUniqueTracks(library, null);
            RefreshList(true);
            if (undoSnackbar != null)
                undoSnackbar.ShowMessage("Added " + ofd.FileNames.Length + " offline audio file(s)", null, 3500);
        }
    }

    void OpenManageLocalFoldersDrawer()
    {
        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = "Local Music Folders",
            Subtitle = folders.Count == 0 ? "No watched folders added yet" : (folders.Count + " watched folder(s)"),
            FallbackIcon = IK.Folder
        };
        DrawerActionGroup gAct = new DrawerActionGroup();
        gAct.Items.Add(new DrawerActionItem
        {
            Icon = IK.Add,
            Title = "Add music folder...",
            OnClick = delegate { AddFolderDialog(); }
        });
        gAct.Items.Add(new DrawerActionItem
        {
            Icon = IK.Note,
            Title = "Add individual audio files...",
            OnClick = delegate { AddAudioFilesDialog(); }
        });
        if (folders.Count > 0)
        {
            gAct.Items.Add(new DrawerActionItem
            {
                Icon = IK.Refresh,
                Title = "Rescan watched folders",
                OnClick = delegate { ScanAsync(); }
            });
        }
        m.Groups.Add(gAct);

        if (folders.Count > 0)
        {
            DrawerActionGroup gList = new DrawerActionGroup();
            foreach (string dir in folders)
            {
                string capDir = dir;
                gList.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Delete,
                    Title = Path.GetFileName(capDir.TrimEnd('\\', '/')),
                    Subtitle = "Remove folder: " + capDir,
                    Danger = true,
                    OnClick = delegate
                    {
                        folders.Remove(capDir);
                        SaveSettings();
                        ScanAsync();
                    }
                });
            }
            m.Groups.Add(gList);
        }
        EnsureExpressiveDrawer().ShowDrawer(this, m);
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
            ArtLoader.Prefetch(t.Src);
        }
        if (metaQueue.Count > 0) metaTimer.Start();
        if (view == ViewKind.Browse && string.Equals(browseTitle, "Uploaded", StringComparison.OrdinalIgnoreCase))
            browseStaticTracks = CollectUniqueTracks(library, null);
        RefreshList(true);
        SaveCache();
        if (undoSnackbar != null && found != null && found.Count > 0)
            undoSnackbar.ShowMessage("Loaded " + library.Count + " offline song(s) from local folders", null, 3200);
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
                    ArtLoader.InvalidateKey(t.Src);
                    ArtLoader.Prefetch(t.Src);
                }
                toPlay.Add(t);
            }
        }
        if (newFolder) { SaveSettings(); ScanAsync(); }
        if (metaQueue.Count > 0) metaTimer.Start();
        if (play && toPlay.Count > 0) StartQueue(toPlay, 0, false);
        RefreshList(true);
    }

    void LoadMeta(Track t)
    {
        try
        {
            string ti, ar, al;
            uint tn;
            double d;
            if (ShellMediaMetadata.TryRead(t.Src, out ti, out ar, out al, out tn, out d))
            {
                if (!string.IsNullOrWhiteSpace(ti) && ti.Trim() != Path.GetFileNameWithoutExtension(t.Src)) t.Title = ti.Trim();
                if (!string.IsNullOrWhiteSpace(ar)) t.Artist = ar.Trim();
                if (!string.IsNullOrWhiteSpace(al)) t.Album = al.Trim();
                if (d > 0) t.Dur = (int)Math.Round(d);
                if (tn > 0) t.No = (int)tn;
            }
        }
        catch { }
        t.Meta = true;
        try { t.Stamp = new FileInfo(t.Src).LastWriteTimeUtc.Ticks; } catch { }
    }

    void OnMetaTick(object sender, EventArgs e)
    {
        if (metaQueue.Count == 0) { metaTimer.Stop(); return; }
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
            TrimWorkingSet();
        }
    }
}

internal static class ShellMediaMetadata
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
        public PROPERTYKEY(Guid fmtid, uint pid) { this.fmtid = fmtid; this.pid = pid; }
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93")]
    interface IShellItem2
    {
        // IShellItem methods (vtable slots 3..7)
        [PreserveSig] int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetParent(out IntPtr ppsi);
        [PreserveSig] int GetDisplayName(uint sigdnName, out IntPtr ppszName);
        [PreserveSig] int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
        [PreserveSig] int Compare(IntPtr psi, uint hint, out int piOrder);
        // IShellItem2 methods (vtable slots 8..20)
        [PreserveSig] int GetPropertyStore(int flags, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetPropertyStoreWithCreateObject(int flags, [MarshalAs(UnmanagedType.IUnknown)] object punkCreateObject, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetPropertyStoreForKeys(IntPtr rgKeys, uint cKeys, int flags, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int GetPropertyDescriptionList(ref PROPERTYKEY keyType, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int Update(IntPtr pbc);
        [PreserveSig] int GetProperty(ref PROPERTYKEY key, out IntPtr ppropvar);
        [PreserveSig] int GetCLSID(ref PROPERTYKEY key, out Guid pclsid);
        [PreserveSig] int GetFileTime(ref PROPERTYKEY key, out long pft);
        [PreserveSig] int GetInt32(ref PROPERTYKEY key, out int pi);
        [PreserveSig] int GetString(ref PROPERTYKEY key, out IntPtr ppsz);
        [PreserveSig] int GetUInt32(ref PROPERTYKEY key, out uint pui);
        [PreserveSig] int GetUInt64(ref PROPERTYKEY key, out ulong pull);
        [PreserveSig] int GetBool(ref PROPERTYKEY key, [MarshalAs(UnmanagedType.Bool)] out bool pf);
    }

    static readonly Guid IidIShellItem2 = new Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93");
    static readonly Guid FmtSummaryInfo = new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9");
    static readonly Guid FmtMusic = new Guid("56A3372E-CE9C-11D2-9F0E-006097C686F6");
    static readonly Guid FmtMedia = new Guid("64440490-4C8B-11D1-8B70-080036B11A03");

    static readonly PROPERTYKEY PKEY_Title = new PROPERTYKEY(FmtSummaryInfo, 2);
    static readonly PROPERTYKEY PKEY_Author = new PROPERTYKEY(FmtSummaryInfo, 4);
    static readonly PROPERTYKEY PKEY_Music_Artist = new PROPERTYKEY(FmtMusic, 2);
    static readonly PROPERTYKEY PKEY_Music_AlbumTitle = new PROPERTYKEY(FmtMusic, 4);
    static readonly PROPERTYKEY PKEY_Music_TrackNumber = new PROPERTYKEY(FmtMusic, 7);
    static readonly PROPERTYKEY PKEY_Media_Duration = new PROPERTYKEY(FmtMedia, 3);

    static string ReadStringProp(IShellItem2 item, PROPERTYKEY key)
    {
        IntPtr pStr = IntPtr.Zero;
        try
        {
            if (item.GetString(ref key, out pStr) == 0 && pStr != IntPtr.Zero)
                return Marshal.PtrToStringUni(pStr);
        }
        catch { }
        finally
        {
            if (pStr != IntPtr.Zero) Marshal.FreeCoTaskMem(pStr);
        }
        return null;
    }

    public static bool TryRead(string filePath, out string title, out string artist, out string album, out uint trackNumber, out double durationSec)
    {
        title = null;
        artist = null;
        album = null;
        trackNumber = 0;
        durationSec = 0.0;
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;

        IShellItem2 item = null;
        try
        {
            Guid iid = IidIShellItem2;
            object rawItem;
            if (Util.SHCreateItemFromParsingName(filePath, IntPtr.Zero, ref iid, out rawItem) != 0 || (item = rawItem as IShellItem2) == null)
                return false;

            title = ReadStringProp(item, PKEY_Title);
            artist = ReadStringProp(item, PKEY_Music_Artist);
            if (string.IsNullOrWhiteSpace(artist))
                artist = ReadStringProp(item, PKEY_Author);
            album = ReadStringProp(item, PKEY_Music_AlbumTitle);

            PROPERTYKEY pkTrack = PKEY_Music_TrackNumber;
            uint tn = 0;
            if (item.GetUInt32(ref pkTrack, out tn) == 0)
                trackNumber = tn;

            PROPERTYKEY pkDur = PKEY_Media_Duration;
            ulong dur100ns = 0;
            if (item.GetUInt64(ref pkDur, out dur100ns) == 0 && dur100ns > 0)
                durationSec = dur100ns / 10000000.0;

            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (item != null)
            {
                try { Marshal.ReleaseComObject(item); } catch { }
            }
        }
    }
}
