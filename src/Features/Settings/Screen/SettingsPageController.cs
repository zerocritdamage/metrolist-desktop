using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    // ===============================================================
    //  Metrolist Settings Page (Clean Grouped Material 3 Hierarchy)
    // ===============================================================
    static SItem SecItem(string title)
    {
        SItem i = new SItem();
        i.Kind = 0;
        i.Title = title;
        return i;
    }

    static SItem SwItem(string icon, string title, string sub, bool on, Action<bool> toggled)
    {
        SItem i = new SItem();
        i.Kind = 1;
        i.Icon = icon ?? "";
        i.Title = title;
        i.Sub = sub;
        i.On = on;
        i.Toggled = toggled;
        return i;
    }

    static SItem BtnItem(string icon, string title, string sub, string label, Action click, bool danger)
    {
        SItem i = new SItem();
        i.Kind = 2;
        i.Icon = icon ?? "";
        i.Title = title;
        i.Sub = sub;
        i.Btn = label ?? "";
        i.Click = click;
        i.Danger = danger;
        return i;
    }

    static SItem ChoiceItem(string icon, string title, string[] opts, Color[] swatches, int sel, Action<int> chosen)
    {
        SItem i = new SItem();
        i.Kind = 3;
        i.Icon = icon ?? "";
        i.Title = title;
        i.Opts = opts;
        i.Swatches = swatches;
        i.Sel = sel;
        i.Chosen = chosen;
        return i;
    }

    static SItem StatItem(string icon, string title, string sub, string value, bool loading, bool accent)
    {
        SItem i = new SItem();
        i.Kind = 4;
        i.Icon = icon ?? "";
        i.Title = title;
        i.Sub = sub;
        i.Value = value;
        i.Loading = loading;
        i.On = accent;
        return i;
    }

    SItem NavItem(string icon, string title, string sub, SettingsSub target)
    {
        SItem i = new SItem();
        i.Kind = 5;
        i.Icon = icon ?? "";
        i.Title = title;
        i.Sub = sub;
        i.Click = delegate { OpenSettingsSub(target); };
        return i;
    }

    static string FormatStorageBytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        return Util.FmtBytes(bytes);
    }

    static void SplitStorageHero(long bytes, out string numText, out string unitText)
    {
        if (bytes <= 0) { numText = "0"; unitText = "B used"; return; }
        if (bytes < 1024L * 1024L) { numText = (bytes / 1024L).ToString(); unitText = "KB used"; return; }
        if (bytes < 1024L * 1024L * 1024L) { numText = (bytes / 1048576.0).ToString("0.#"); unitText = "MB used"; return; }
        numText = (bytes / 1073741824.0).ToString("0.##"); unitText = "GB used";
    }

    static SItem StorageItem(string icon, string title, long usedBytes, long limitBytes, Action onClear)
    {
        SItem i = new SItem();
        i.Kind = 6;
        i.Icon = icon ?? "";
        i.Title = title;
        i.Loading = usedBytes < 0;
        i.UsedBytes = Math.Max(0L, usedBytes);
        i.LimitBytes = limitBytes;
        i.Sub = usedBytes < 0 ? "Calculating..." : FormatStorageBytes(usedBytes);
        i.Click = onClear;
        return i;
    }

    static SItem LyricsPreviewItem()
    {
        SItem i = new SItem();
        i.Kind = 7;
        i.Title = "Preview";
        return i;
    }

    string SettingsSubTitle(SettingsSub sub)
    {
        switch (sub)
        {
            case SettingsSub.Appearance: return "Appearance";
            case SettingsSub.PlayerAudio: return "Player and audio";
            case SettingsSub.Content: return "Content";
            case SettingsSub.Lyrics: return "Lyrics & translation";
            case SettingsSub.IslandTray: return "Integrations & Dynamic Island";
            case SettingsSub.Plugins: return "Plugins";
            case SettingsSub.PluginDetail:
                LoadedPluginInfo activePlug = FindPluginById(activePluginSettingsId);
                return (activePlug != null && !string.IsNullOrEmpty(activePlug.Name)) ? activePlug.Name : "Plugin Settings";
            case SettingsSub.Privacy: return "Privacy";
            case SettingsSub.Storage: return "Storage & data";
            case SettingsSub.Backup: return "Backup & import";
            case SettingsSub.About: return "About";
#if METROLIST_DEV
            case SettingsSub.Debug: return "Debug Suite";
            case SettingsSub.DebugPerformance: return "Performance & Profiler";
            case SettingsSub.DebugToasts: return "Toasts & Notifications";
            case SettingsSub.DebugAudio: return "Playback & Audio Lab";
            case SettingsSub.DebugGallery: return "M3 Component Gallery";
            case SettingsSub.DebugDiagnostics: return "Diagnostics & Logs";
#endif
            default: return "Settings";
        }
    }

    static long DirBytes(string dir)
    {
        long total = 0;
        try
        {
            foreach (string f in Directory.GetFiles(dir))
            {
                try { total += new FileInfo(f).Length; } catch { }
            }
        }
        catch { }
        return total;
    }

    static readonly SettingsSub[] DesktopSettingSubs = new SettingsSub[]
    {
        SettingsSub.Appearance,
        SettingsSub.PlayerAudio,
        SettingsSub.Content,
        SettingsSub.Lyrics,
        SettingsSub.IslandTray,
        SettingsSub.Plugins,
        SettingsSub.Privacy,
        SettingsSub.Storage,
        SettingsSub.Backup,
        SettingsSub.About
    };

    void EnsureSettingsCategories()
    {
        if (settingsView == null) return;
        List<SItem> cats = new List<SItem>();
        cats.Add(NavItem("palette", "Appearance", "", SettingsSub.Appearance));
        cats.Add(NavItem("play", "Player & audio", "", SettingsSub.PlayerAudio));
        cats.Add(NavItem("language", "Content", "", SettingsSub.Content));
        cats.Add(NavItem("translate", "Lyrics & translation", "", SettingsSub.Lyrics));
        cats.Add(NavItem("tune", "Island & tray", "", SettingsSub.IslandTray));
        cats.Add(NavItem("discover_tune", "Plugins", "", SettingsSub.Plugins));
        cats.Add(NavItem("security", "Privacy", "", SettingsSub.Privacy));
        cats.Add(NavItem("storage", "Storage & data", "", SettingsSub.Storage));
        cats.Add(NavItem("backup", "Backup & import", "", SettingsSub.Backup));
        cats.Add(NavItem("info", "About", "", SettingsSub.About));
        int sel = Array.IndexOf(DesktopSettingSubs, settingsSub);
        if (sel < 0) sel = 0;
        settingsView.SetCategories(cats, sel);
        settingsView.CategorySelected = delegate(int idx)
        {
            if (idx >= 0 && idx < DesktopSettingSubs.Length)
                OpenSettingsSub(DesktopSettingSubs[idx]);
        };
        settingsView.SearchItemsProvider = BuildAllSettingsSearchItems;
        settingsView.LiveLyricsProvider = delegate { return curLyrics != null ? curLyrics.Lines : null; };
        settingsView.LivePositionProvider = delegate { return mpvEngine != null ? mpvEngine.Position : 0.0; };
        settingsView.LiveIsPlayingProvider = delegate { return expectPlaying && cur != null; };
        settingsView.LiveTrackTitleProvider = delegate { return cur != null ? cur.Title : null; };
    }

    List<SItem> BuildAllSettingsSearchItems()
    {
        List<SItem> all = new List<SItem>();
        foreach (SettingsSub sub in DesktopSettingSubs)
            all.AddRange(BuildSettingsItemsFor(sub));
        return all;
    }

    void OpenSettingsSub(SettingsSub target)
    {
        settingsSub = target;
        if (target == SettingsSub.Plugins)
            PluginManager.EnsureDiscovered(AppDir());
        if (target == SettingsSub.Lyrics && cur != null && curLyrics == null)
            LoadLyricsIfNeeded();
        EnsureSettingsCategories();
        UpdateNav();
        if (settingsView != null)
        {
            settingsView.ShowSearchBar = (settingsSub == SettingsSub.Root);
            settingsView.SetItems(BuildSettingsItems(), false);
            settingsView.AnimateEnter();
        }
        if (target == SettingsSub.Storage && (cacheBytes < 0 || dlBytes < 0 || thumbBytes < 0 || lyricsBytes < 0))
            LoadStorageStats(settingsGen);
    }

    void OpenSettingsPage()
    {
        int gen = ++settingsGen;
        cacheBytes = -1;
        dlBytes = -1;
        thumbBytes = -1;
        lyricsBytes = -1;
        lblCount.Text = "";
        EnsureSettingsCategories();
        UpdateNav();
        RefreshSettings();
        LoadStorageStats(gen);
    }

    void LoadStorageStats(int gen)
    {
        List<string> dlFilesSnap = new List<string>(dlMap.Values);
        ThreadPool.QueueUserWorkItem(delegate
        {
            long d = 0;
            for (int i = 0; i < dlFilesSnap.Count; i++)
            {
                try
                {
                    FileInfo fi = new FileInfo(dlFilesSnap[i]);
                    if (fi.Exists) d += fi.Length;
                }
                catch { }
            }
            long c = DirBytes(CacheDir());
            long tb = DirBytes(ArtLoader.DiskCacheDir()), lb = DirBytes(LyricsService.DiskCacheDir());
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != settingsGen || view != ViewKind.Settings) return;
                    cacheBytes = c;
                    dlBytes = d;
                    thumbBytes = tb;
                    lyricsBytes = lb;
                    RefreshSettings();
                }));
            }
            catch { }
        });
    }

    void RefreshSettings()
    {
        if (settingsView == null) return;
        settingsView.ShowSearchBar = (settingsSub == SettingsSub.Root);
        settingsView.SetItems(BuildSettingsItems(), true);
    }

    void BeginAutomaticAccountSignIn(bool forceSwitch = false)
    {
        if (BrowserSessionService.SignInInProgress) return;
        if (BrowserSessionService.IsAuthenticated)
            BrowserSessionService.SaveCurrentProfile();
        LaunchIsolatedDefaultBrowserSignIn(forceSwitch || BrowserSessionService.IsAuthenticated);
    }

    void LaunchIsolatedDefaultBrowserSignIn(bool forceFreshSignIn = false)
    {
        BrowserSessionService.StartInteractiveSignIn(delegate(bool ok, string message)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (ok)
                    {
                        SaveSettings();
                        OnBrowserSessionChanged();
                        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                        Activate();
                    }
                    else if (!string.IsNullOrEmpty(message))
                    {
                        RefreshSettings();
                        M3DialogForm.ShowAlert(this, "YouTube Sign-in", message);
                    }
                    RefreshSettings();
                }));
            }
            catch { }
        }, forceFreshSignIn);
        RefreshSettings();
    }

    List<SItem> BuildSettingsItems()
    {
        return BuildSettingsItemsFor(settingsSub);
    }

    void OpenOnboardingWizard()
    {
        OnboardingDialog.Show(
            this,
            delegate { ApplyThemeLive(true); },
            delegate { BeginAutomaticAccountSignIn(false); },
            delegate { AddFolderDialog(); },
            delegate { return lyricsOnline; },
            delegate(bool v) { lyricsOnline = v; lyricsFor = null; },
            delegate
            {
                onboardingDone = true;
                ApplyThemeLive(true);
                if (playerView != null) playerView.RomUpdated();
                if (mpvEngine != null) mpvEngine.RefreshDsp();
                SaveSettings();
                RefreshSettings();
                SyncVolumeBallVisibility();
            },
            delegate { return lyricsRomanization; },
            delegate(bool v)
            {
                lyricsRomanization = v;
                if (playerView != null) { playerView.ShowRomanization = v; playerView.RomUpdated(); }
                SyncDynamicIsland();
            });
        SyncVolumeBallVisibility();
    }

    Track ResolveOnlineForImport(string vid, string title, string artist, int dur)
    {
        return Track.FromOnline(vid, title, artist, dur);
    }

    void MergeImportedPlaylist(string plName, List<Track> tracks)
    {
        MergeImportedPlaylist(plName, tracks, null);
    }

    int MergeImportedPlaylist(string plName, List<Track> tracks, List<ImportedSkippedTrack> outDuplicates)
    {
        if (tracks == null || tracks.Count == 0) return 0;
        Playlist target = null;
        for (int i = 0; i < playlists.Count; i++)
        {
            if (string.Equals(playlists[i].Name, plName, StringComparison.OrdinalIgnoreCase))
            {
                target = playlists[i];
                break;
            }
        }
        if (target == null)
        {
            target = new Playlist { Name = plName };
            playlists.Add(target);
        }
        int addedCount = MergePlaylistTracks(target, tracks, outDuplicates);
        SavePlaylists();
        SaveOnline();
        RefreshList(true);
        return addedCount;
    }

    internal int MergePlaylistTracks(Playlist target, List<Track> tracks, List<ImportedSkippedTrack> outDuplicates)
    {
        if (target == null || tracks == null || tracks.Count == 0) return 0;
        HashSet<string> preExisting = new HashSet<string>(target.Paths, StringComparer.OrdinalIgnoreCase);
        HashSet<string> existing = new HashSet<string>(target.Paths, StringComparer.OrdinalIgnoreCase);
        int addedCount = 0;
        for (int i = 0; i < tracks.Count; i++)
        {
            Track t = tracks[i];
            if (t == null || string.IsNullOrEmpty(t.Src)) continue;
            if (t.IsOnline && !string.IsNullOrEmpty(t.VideoId))
                t = GetOnline(t.VideoId, t.Title, t.Artist, t.Dur, t.ChannelId);
            KeepNoSave(t);
            if (existing.Add(t.Src))
            {
                target.Paths.Add(t.Src);
                addedCount++;
            }
            else if (outDuplicates != null)
            {
                string titlePart = string.IsNullOrEmpty(t.Title) ? t.Src : t.Title;
                string lbl = !string.IsNullOrEmpty(t.ArtistShown)
                    ? (titlePart + " \u2014 " + t.ArtistShown)
                    : titlePart;
                outDuplicates.Add(new ImportedSkippedTrack
                {
                    Label = lbl,
                    Reason = preExisting.Contains(t.Src) ? "Already in playlist" : "Duplicate match (same YouTube song)"
                });
            }
        }
        return addedCount;
    }

    void OpenPlaylistImportDialog()
    {
        EnsurePlaylistImportSheet().ShowFileOrText(this);
    }

    void OpenLinkPlaylistImport(string provider)
    {
        EnsurePlaylistImportSheet().ShowProvider(this, provider);
    }

    void ImportFromAnotherApp()
    {
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "Import Backup from Another App";
            ofd.Filter = "Backup archives (*.zip)|*.zip|All files (*.*)|*.*";
            if (ofd.ShowDialog(this) != DialogResult.OK) return;

            List<ImportedTrackRow> likedRows;
            Dictionary<string, List<ImportedTrackRow>> importedPlaylists;
            string summary;
            if (!PlaylistUrlImporter.ImportForeignAppBackup(ofd.FileName, out likedRows, out importedPlaylists, out summary))
            {
                M3DialogForm.ShowAlert(this, "Import from another app",
                    string.IsNullOrEmpty(summary) ? "No importable playlists or likes found in backup." : summary);
                return;
            }

            if (undoSnackbar != null) undoSnackbar.ShowMessage("Importing backup (" + summary + ")...", null, 4000);
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Track> likedResolved = new List<Track>();
                foreach (ImportedTrackRow row in likedRows)
                {
                    Track tr = PlaylistImportDialog.ResolveImportedRow(row, ResolveOnlineForImport);
                    if (tr != null) likedResolved.Add(tr);
                }

                Dictionary<string, List<Track>> resolvedPls = new Dictionary<string, List<Track>>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, List<ImportedTrackRow>> kv in importedPlaylists)
                {
                    List<Track> listTr = new List<Track>();
                    foreach (ImportedTrackRow row in kv.Value)
                    {
                        Track tr = PlaylistImportDialog.ResolveImportedRow(row, ResolveOnlineForImport);
                        if (tr != null) listTr.Add(tr);
                    }
                    if (listTr.Count > 0) resolvedPls[kv.Key] = listTr;
                }

                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        for (int li = 0; li < likedResolved.Count; li++)
                        {
                            Track lt = likedResolved[li];
                            if (lt == null || string.IsNullOrEmpty(lt.Src)) continue;
                            if (lt.IsOnline && !string.IsNullOrEmpty(lt.VideoId))
                                lt = GetOnline(lt.VideoId, lt.Title, lt.Artist, lt.Dur, lt.ChannelId);
                            KeepNoSave(lt);
                            if (likedSet.Add(lt.Src) && playlists.Count > 0 && !playlists[0].Paths.Contains(lt.Src))
                                playlists[0].Paths.Add(lt.Src);
                        }
                        foreach (KeyValuePair<string, List<Track>> kv in resolvedPls)
                            MergeImportedPlaylist(kv.Key, kv.Value);
                        SavePlaylists();
                        SaveOnline();
                        RefreshList(true);
                        M3DialogForm.ShowAlert(this, "Import Complete",
                            string.Format("Imported {0} playlist(s) and {1} liked song(s) into your library.", resolvedPls.Count, likedResolved.Count));
                    }));
                }
                catch { }
            });
        }
    }
}
