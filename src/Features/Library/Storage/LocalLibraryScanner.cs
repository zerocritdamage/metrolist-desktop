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

    const string AudioFileDialogFilter = "Audio files (*.mp3;*.m4a;*.m4b;*.aac;*.wma;*.wav;*.flac;*.ogg;*.opus;*.webm;*.weba;*.mka;*.aiff;*.aif)|*.mp3;*.m4a;*.m4b;*.aac;*.wma;*.wav;*.flac;*.ogg;*.opus;*.webm;*.weba;*.mka;*.aiff;*.aif|All files (*.*)|*.*";

    void AddAudioFilesDialog()
    {
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "Select Offline Audio Files";
            ofd.Multiselect = true;
            ofd.Filter = AudioFileDialogFilter;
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

    void AddLocalFilesToPlaylistDialog(Playlist targetPl)
    {
        if (targetPl == null) return;
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "Add Local Songs";
            ofd.Multiselect = true;
            ofd.Filter = AudioFileDialogFilter;
            if (ofd.ShowDialog(this) != DialogResult.OK || ofd.FileNames == null || ofd.FileNames.Length == 0) return;
            AddLocalPathsToPlaylist(targetPl, ofd.FileNames);
        }
    }

    void AddLocalPathsToPlaylist(Playlist targetPl, string[] paths)
    {
        if (targetPl == null || paths == null || paths.Length == 0) return;
        List<string> files = new List<string>();
        for (int i = 0; i < paths.Length; i++)
        {
            string p = paths[i];
            if (string.IsNullOrEmpty(p)) continue;
            if (Directory.Exists(p)) Walk(p, files);
            else if (File.Exists(p) && IsAudio(p)) files.Add(p);
        }
        if (files.Count == 0)
        {
            if (undoSnackbar != null)
                undoSnackbar.ShowMessage("No supported audio files found", null, 2800);
            return;
        }
        HashSet<string> existing = new HashSet<string>(targetPl.Paths, StringComparer.OrdinalIgnoreCase);
        int added = 0;
        for (int i = 0; i < files.Count; i++)
        {
            Track t = RegisterLocalAudioFile(files[i], true);
            if (t != null && existing.Add(t.Src))
            {
                targetPl.Paths.Add(t.Src);
                added++;
            }
        }
        if (added > 0)
        {
            SavePlaylists();
            SaveCache();
            InvalidateHomeRowsCache();
            if (metaQueue.Count > 0) metaTimer.Start();
            RefreshList(true);
            if (undoSnackbar != null)
                undoSnackbar.ShowMessage("Added " + added + (added == 1 ? " song" : " songs") + " to \"" + targetPl.Name + "\"", null, 3200);
        }
        else if (undoSnackbar != null)
        {
            undoSnackbar.ShowMessage("Selected songs are already in \"" + targetPl.Name + "\"", null, 2800);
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
                        ScanAsync(false);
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

    void ScanAsync(bool showToast = true)
    {
        string[] dirs = folders.ToArray();
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<string> found = new List<string>();
            foreach (string d in dirs) Walk(d, found);
            try { BeginInvoke(new Action(delegate { MergeScan(found, showToast); })); } catch { }
        });
    }

    void MergeScan(List<string> found, bool showToast)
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
            LinkLocalFileArtIfDownloaded(p);
            ArtLoader.Prefetch(t.Src);
        }
        if (metaQueue.Count > 0) metaTimer.Start();
        if (view == ViewKind.Browse && string.Equals(browseTitle, "Uploaded", StringComparison.OrdinalIgnoreCase))
            browseStaticTracks = CollectUniqueTracks(library, null);
        RefreshList(true);
        SaveCache();
        if (showToast && undoSnackbar != null && found != null && found.Count > 0)
            undoSnackbar.ShowMessage("Loaded " + library.Count + " offline song(s) from local folders", null, 3200);
    }

    void LinkLocalFileArtIfDownloaded(string filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return;
        string fn = Path.GetFileName(filePath);
        if (string.IsNullOrEmpty(fn)) return;
        foreach (KeyValuePair<string, string> kv in dlMap)
        {
            if (string.IsNullOrEmpty(kv.Key) || string.IsNullOrEmpty(kv.Value)) continue;
            if (string.Equals(kv.Value, filePath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFileName(kv.Value), fn, StringComparison.OrdinalIgnoreCase))
            {
                ArtLoader.LinkTrackArtSource(filePath, "yt:" + kv.Key);
                return;
            }
        }
        string stem = Path.GetFileNameWithoutExtension(filePath);
        if (string.IsNullOrEmpty(stem)) return;
        foreach (Track ot in onlineAll.Values)
        {
            if (ot == null || string.IsNullOrEmpty(ot.Src)) continue;
            string expectedStem = SanitizeDownloadFileName(ot);
            if (!string.IsNullOrEmpty(expectedStem) && string.Equals(expectedStem, stem, StringComparison.OrdinalIgnoreCase))
            {
                ArtLoader.LinkTrackArtSource(filePath, ot.Src);
                return;
            }
        }
    }

    Track RegisterLocalAudioFile(string filePath, bool temp)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath) || !IsAudio(filePath)) return null;
        Track t;
        if (byPath.TryGetValue(filePath, out t) && t != null)
        {
            if (!temp) t.Temp = false;
            LinkLocalFileArtIfDownloaded(filePath);
            return t;
        }
        t = Track.FromPath(filePath);
        t.Temp = temp;
        library.Add(t);
        byPath[filePath] = t;
        metaQueue.Enqueue(t);
        LinkLocalFileArtIfDownloaded(filePath);
        ArtLoader.InvalidateKey(t.Src);
        ArtLoader.Prefetch(t.Src);
        return t;
    }

    void HandleDroppedPaths(string[] paths)
    {
        if (paths == null || paths.Length == 0) return;

        // Case 1: Open user playlist — add dropped audio files/folders directly into it.
        if (view == ViewKind.Collection && colPlaylist != null)
        {
            AddLocalPathsToPlaylist(colPlaylist, paths);
            return;
        }

        // Case 2: Open Uploaded collection — import into local library without auto-playing.
        if (view == ViewKind.Collection && string.Equals(colKey, "uploaded", StringComparison.OrdinalIgnoreCase))
        {
            OpenPaths(paths, false);
            SaveCache();
            RefreshList(true);
            return;
        }

        // Case 3: Library view — dropped folders become playlists named after the folder.
        if (view == ViewKind.Playlists)
        {
            List<string> dirs = new List<string>();
            List<string> looseFiles = new List<string>();
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (string.IsNullOrEmpty(p)) continue;
                if (Directory.Exists(p)) dirs.Add(p);
                else if (File.Exists(p) && IsAudio(p)) looseFiles.Add(p);
            }

            bool foldersChanged = false;
            bool playlistsChanged = false;
            int createdCount = 0;
            int updatedCount = 0;
            int totalFolderAdded = 0;
            string lastPlName = "";

            for (int di = 0; di < dirs.Count; di++)
            {
                string dir = dirs[di];
                List<string> folderFiles = new List<string>();
                Walk(dir, folderFiles);
                if (folderFiles.Count == 0) continue;

                if (!folders.Contains(dir, StringComparer.OrdinalIgnoreCase))
                {
                    folders.Add(dir);
                    foldersChanged = true;
                }

                string plName = Path.GetFileName(dir.TrimEnd('\\', '/'));
                if (string.IsNullOrWhiteSpace(plName)) plName = "Local Playlist";

                Playlist targetPl = null;
                for (int pi = 1; pi < playlists.Count; pi++)
                {
                    if (playlists[pi] != null && string.Equals(playlists[pi].Name, plName, StringComparison.OrdinalIgnoreCase))
                    {
                        targetPl = playlists[pi];
                        break;
                    }
                }

                bool isNew = false;
                if (targetPl == null)
                {
                    targetPl = new Playlist();
                    targetPl.Name = plName;
                    playlists.Add(targetPl);
                    isNew = true;
                    playlistsChanged = true;
                }

                HashSet<string> existing = new HashSet<string>(targetPl.Paths, StringComparer.OrdinalIgnoreCase);
                int plAdded = 0;
                for (int fi = 0; fi < folderFiles.Count; fi++)
                {
                    Track t = RegisterLocalAudioFile(folderFiles[fi], false);
                    if (t != null && existing.Add(t.Src))
                    {
                        targetPl.Paths.Add(t.Src);
                        plAdded++;
                    }
                }

                if (isNew) createdCount++;
                else if (plAdded > 0) updatedCount++;
                if (plAdded > 0 || isNew) playlistsChanged = true;
                totalFolderAdded += plAdded;
                lastPlName = targetPl.Name;
            }

            int looseAdded = 0;
            for (int li = 0; li < looseFiles.Count; li++)
            {
                if (RegisterLocalAudioFile(looseFiles[li], true) != null)
                    looseAdded++;
            }

            if (foldersChanged) SaveSettings();
            if (playlistsChanged) { SavePlaylists(); InvalidateHomeRowsCache(); }
            if (foldersChanged || playlistsChanged || looseAdded > 0)
            {
                SaveCache();
                if (metaQueue.Count > 0) metaTimer.Start();
                RefreshList(true);
                if (undoSnackbar != null)
                {
                    int touched = createdCount + updatedCount;
                    if (touched == 1 && createdCount == 1)
                        undoSnackbar.ShowMessage("Created playlist \"" + lastPlName + "\" (" + totalFolderAdded + (totalFolderAdded == 1 ? " song)" : " songs)"), null, 3400);
                    else if (touched == 1 && updatedCount == 1)
                        undoSnackbar.ShowMessage("Updated playlist \"" + lastPlName + "\" (+" + totalFolderAdded + (totalFolderAdded == 1 ? " song)" : " songs)"), null, 3400);
                    else if (touched > 1)
                        undoSnackbar.ShowMessage("Imported " + touched + " folder playlists (" + totalFolderAdded + " songs)", null, 3400);
                    else if (looseAdded > 0)
                        undoSnackbar.ShowMessage("Added " + looseAdded + (looseAdded == 1 ? " offline song" : " offline songs") + " to Library", null, 3200);
                }
            }
            else if (dirs.Count > 0 && undoSnackbar != null)
            {
                undoSnackbar.ShowMessage("No supported audio files found in dropped folder", null, 3000);
            }
            return;
        }

        // Case 4: All other views — existing drop behavior.
        OpenPaths(paths, true);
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
