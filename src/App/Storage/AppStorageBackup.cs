using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    void BackupData()
    {
        using (SaveFileDialog sfd = new SaveFileDialog())
        {
            sfd.Title = "Backup Metrolist Data";
            sfd.Filter = "Metrolist Backup (*.zip)|*.zip";
            sfd.FileName = "Metrolist_Backup_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".zip";
            if (sfd.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                SaveSettings();
                SavePlaylists();
                SaveOnline();
                SaveCache();
                AsyncTextFileWriter.FlushAll(1500);
                MusicRecognitionService.SaveHistory();
                EpisodeProgressService.Save();
                ArtistAliasService.Save();
                if (File.Exists(sfd.FileName)) File.Delete(sfd.FileName);

                string[] filesToBackup =
                {
                    "settings.txt", "playlists.txt", "history.txt", "taste.txt",
                    "online.cache", "library.cache", "recognition_history.txt", "episode_progress.txt", "artist_aliases.txt"
                };
                using (ZipArchive zip = ZipFile.Open(sfd.FileName, ZipArchiveMode.Create))
                {
                    string dir = AppDir();
                    foreach (string fn in filesToBackup)
                    {
                        string path = Path.Combine(dir, fn);
                        if (!File.Exists(path)) continue;
                        if (string.Equals(fn, "settings.txt", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] rawLines = File.ReadAllLines(path, Encoding.UTF8);
                            string[] safeLines = SecurityHelpers.StripSensitiveSettingsLines(rawLines);
                            ZipArchiveEntry ze = zip.CreateEntry(fn);
                            using (Stream es = ze.Open())
                            using (StreamWriter sw = new StreamWriter(es, new UTF8Encoding(false)))
                            {
                                for (int si = 0; si < safeLines.Length; si++)
                                    sw.WriteLine(safeLines[si]);
                            }
                        }
                        else
                        {
                            zip.CreateEntryFromFile(path, fn);
                        }
                    }
                    string coversDir = Path.Combine(dir, "covers");
                    if (Directory.Exists(coversDir))
                    {
                        foreach (string cf in Directory.GetFiles(coversDir))
                            zip.CreateEntryFromFile(cf, "covers/" + Path.GetFileName(cf));
                    }
                    string lyrDir = LyricsService.DiskCacheDir();
                    if (Directory.Exists(lyrDir))
                    {
                        foreach (string lf in Directory.GetFiles(lyrDir, "*.lrc"))
                            zip.CreateEntryFromFile(lf, "lyrics/" + Path.GetFileName(lf));
                    }
                }
                M3DialogForm.ShowAlert(this, "Backup Complete", "Metrolist backup saved successfully to:\n" + sfd.FileName);
            }
            catch (Exception ex)
            {
                M3DialogForm.ShowAlert(this, "Backup Error", "Backup failed: " + ex.Message);
            }
        }
    }

    void RestoreData()
    {
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "Restore Metrolist Backup";
            ofd.Filter = "Metrolist Backup (*.zip)|*.zip";
            if (ofd.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                string dir = AppDir();
                using (ZipArchive zip = ZipFile.OpenRead(ofd.FileName))
                {
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string norm = entry.FullName.Replace('\\', '/');
                        string destDir = dir;
                        if (norm.StartsWith("covers/", StringComparison.OrdinalIgnoreCase))
                        {
                            destDir = Path.Combine(dir, "covers");
                            if (!Directory.Exists(destDir)) Directory.CreateDirectory(destDir);
                        }
                        else if (norm.StartsWith("lyrics/", StringComparison.OrdinalIgnoreCase))
                        {
                            destDir = LyricsService.DiskCacheDir();
                            if (!Directory.Exists(destDir)) Directory.CreateDirectory(destDir);
                        }
                        string dest = Path.Combine(destDir, Path.GetFileName(entry.Name));
                        entry.ExtractToFile(dest, true);
                    }
                }
                playlists.Clear();
                likedSet.Clear();
                history.Clear();
                historyEntries.Clear();
                LoadSettings();
                LoadPlaylists();
                LoadOnline();
                LoadHistory();
                Taste.Load();
                InvalidateHomeRowsCache();
                MusicRecognitionService.LoadHistory();
                EpisodeProgressService.Load();
                ArtistAliasService.Load();
                ApplyThemeLive(true);
                RefreshList(false);
                M3DialogForm.ShowAlert(this, "Restore Complete", "Metrolist backup restored successfully!");
            }
            catch (Exception ex)
            {
                M3DialogForm.ShowAlert(this, "Restore Error", "Restore failed: " + ex.Message);
            }
        }
    }

    // Safe in-app data reset (never deletes the executable or external music folders).
    void ResetAppData()
    {
        if (M3DialogForm.ShowAlert(this,
            "Reset App Data",
            "This resets Metrolist data for this profile:\n\n" +
            "  - settings, playlists, likes, history and taste profile\n" +
            "  - saved searches, lyrics, artwork and song cache\n\n" +
            "The application executable and your local music folders are kept.",
            "Reset", "Cancel", true) != DialogResult.OK)
            return;

        List<string> trackedDownloads = new List<string>(dlMap.Values);
        int dlFiles = trackedDownloads.Count;
        bool deleteDownloads = false;
        if (dlFiles > 0)
        {
            DialogResult dr = M3DialogForm.ShowAlert(this,
                "Reset App Data",
                "You have " + dlFiles + " downloaded song(s) in:\n" + DownloadsDir() + "\n\nDelete downloaded songs too?",
                "Delete", "Cancel", true, "Keep");
            if (dr == DialogResult.Cancel) return;
            deleteDownloads = (dr == DialogResult.Yes);
        }

        try
        {
            expectPlaying = false;
            sawPlaying = false;
            cacheAfterPlay = null;
            waitingForCache = false;
            cur = null;
            queue.Clear();
            baseQueue.Clear();
            qIndex = -1;
            if (EngOk)
            {
                try { mpvEngine.Stop(); } catch { }
            }

            folders.Clear();
            playlists.Clear();
            likedSet.Clear();
            history.Clear();
            historyEntries.Clear();
            searchHistoryTerms.Clear();
            recentSearchItems.Clear();
            hiddenHomeItems.Clear();
            pinnedSpeedDial.Clear();
            pinnedSpeedDialOrder.Clear();
            trackOverrides.Clear();
            onlineAll.Clear();
            kept.Clear();
            cacheMap.Clear();
            downloadFolder = "";
            if (deleteDownloads) dlMap.Clear();
            recTracks = new List<Track>();
            recAt = DateTime.MinValue;
            ClearPendingSeek();
            pauseListeningHistory = false;
            pauseSearchHistory = false;
            hideRecentSearches = false;
            blockScreenshots = false;
            blockScreenShare = false;
            listenTogetherEnabled = true;
            Taste.PauseListenHistory = false;
            ApplyScreenCaptureProtection();
            Taste.Clear();
            InvalidateHomeRowsCache();

            string cacheDir = CacheDir();
            try
            {
                foreach (string f in Directory.GetFiles(cacheDir))
                    try { File.Delete(f); } catch { }
            }
            catch { }

            if (deleteDownloads)
            {
                for (int i = 0; i < trackedDownloads.Count; i++)
                {
                    try { if (File.Exists(trackedDownloads[i])) File.Delete(trackedDownloads[i]); } catch { }
                }
            }

            try { ArtLoader.ClearDiskCache(); } catch { }
            try { LyricsService.ClearDiskCache(); } catch { }

            string appDir = AppDir();
            string[] profileFiles = new string[]
            {
                "settings.txt", "session.txt", "playlists.txt", "online.cache", "history.txt",
                "recent_searches.txt", "overrides.txt", "auto_covers.txt", "downloads.idx",
                "cookies.txt", "taste.txt"
            };
            for (int i = 0; i < profileFiles.Length; i++)
            {
                try
                {
                    string p = Path.Combine(appDir, profileFiles[i]);
                    if (File.Exists(p)) File.Delete(p);
                }
                catch { }
            }

            try
            {
                string profWebCache = Path.Combine(appDir, "cache");
                if (Directory.Exists(profWebCache))
                {
                    foreach (string f in Directory.GetFiles(profWebCache))
                        try { File.Delete(f); } catch { }
                }
            }
            catch { }

            cacheBytes = dlBytes = thumbBytes = lyricsBytes = -1;
            Theme.LightMode = false;
            Theme.PaletteIndex = 0;
            Theme.PaletteStyle = 0;
            Theme.DynamicTheme = true;
            Theme.ApplyPalette(0, false);
            ApplyThemeLive(true);

            RebuildMaps();
            AfterLibraryChange();
            RefreshQueueSidebar();
            UpdatePlayButton();
            UpdateLikeButton();
            SetLyricsStatus();
            RefreshList(true);
            RefreshSettings();
            if (undoSnackbar != null) undoSnackbar.ShowMessage("App data reset to defaults", null, 3200);
        }
        catch (Exception ex)
        {
            M3DialogForm.ShowAlert(this, "Reset App Data", "Could not complete reset: " + ex.Message);
        }
    }

    // Removes all AppData, per-user URL protocols, and temp mpv folders without spawning external shells.
    void CleanUninstallAppData()
    {
        string targetDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), BuildInfo.AppDataFolderName);
        EnsureUninstallConfirmOverlay().ShowUninstallModal(this, targetDir, Path.GetFileName(Application.ExecutablePath));
        SyncVolumeBallVisibility();
    }

    void ExecuteCleanUninstallAppData()
    {
        string targetDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), BuildInfo.AppDataFolderName);

        exiting = true;
        skipSaveOnExit = true;
        expectPlaying = false;
        sawPlaying = false;

        if (uiTimer != null) { try { uiTimer.Stop(); uiTimer.Dispose(); } catch { } uiTimer = null; }
        if (metaTimer != null) { try { metaTimer.Stop(); metaTimer.Dispose(); } catch { } metaTimer = null; }
        if (hoverTimer != null) { try { hoverTimer.Stop(); hoverTimer.Dispose(); } catch { } hoverTimer = null; }
        if (suggestTimer != null) { try { suggestTimer.Stop(); suggestTimer.Dispose(); } catch { } suggestTimer = null; }

        try { IntegrationsService.ShutdownDiscordRpc(); } catch { }
        try { ListenTogetherService.LeaveRoom(false); } catch { }
        try { if (island != null && !island.IsDisposed) { island.Close(); island.Dispose(); } island = null; } catch { }
        try { if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed) { cornerResizeGrip.Close(); cornerResizeGrip.Dispose(); } cornerResizeGrip = null; } catch { }
        try { if (volumeBall != null && !volumeBall.IsDisposed) { volumeBall.Close(); volumeBall.Dispose(); } volumeBall = null; } catch { }
        try { if (trayMenu != null && !trayMenu.IsDisposed) { trayMenu.Close(); trayMenu.Dispose(); } trayMenu = null; } catch { }
        if (tray != null)
        {
            try { tray.Visible = false; tray.Dispose(); } catch { }
            tray = null;
        }

        if (mpvEngine != null)
        {
            try { mpvEngine.Stop(); } catch { }
            try { mpvEngine.Dispose(); } catch { }
            mpvEngine = null;
        }
        MpvPlayer.TryUnloadNativeLibrary();

        try { AsyncTextFileWriter.FlushAll(1500); } catch { }

        IntegrationsService.UnregisterProtocolHandlers();
        IntegrationsService.SetStartWithWindows(false, Application.ExecutablePath, false);

        try
        {
            string tempRoot = Path.GetTempPath();
            if (!string.IsNullOrEmpty(tempRoot) && Directory.Exists(tempRoot))
            {
                string[] tempDirs = Directory.GetDirectories(tempRoot, "Metrolist_mpv_*");
                for (int i = 0; i < tempDirs.Length; i++)
                {
                    TryDeleteDirectoryTree(tempDirs[i]);
                }
            }
        }
        catch { }

        TryDeleteDirectoryTree(targetDir);

        try
        {
            Process.Start("explorer.exe", "/select,\"" + Application.ExecutablePath + "\"");
        }
        catch { }

        Close();
    }

    static void TryDeleteDirectoryTree(string dir)
    {
        if (string.IsNullOrEmpty(dir)) return;
        string full;
        try
        {
            full = Path.GetFullPath(dir).TrimEnd('\\', '/');
            string root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root) || full.Length <= root.TrimEnd('\\', '/').Length) return;
        }
        catch
        {
            return;
        }
        if (!Directory.Exists(full)) return;
        try
        {
            Directory.Delete(full, true);
            return;
        }
        catch { }

        try
        {
            string[] files = Directory.GetFiles(full);
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    FileAttributes attrs = File.GetAttributes(files[i]);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(files[i], attrs & ~FileAttributes.ReadOnly);
                    File.Delete(files[i]);
                }
                catch { }
            }
            string[] subDirs = Directory.GetDirectories(full);
            for (int i = 0; i < subDirs.Length; i++)
            {
                TryDeleteDirectoryTree(subDirs[i]);
            }
            Directory.Delete(full, false);
        }
        catch { }
    }
}
