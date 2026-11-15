using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
{    // ===============================================================
    //  Persistence & Backup / Restore
    // ===============================================================
    internal static string AppDir()
    {
        string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist");
        Directory.CreateDirectory(d);
        return d;
    }

    void SaveSettings()
    {
        try
        {
            List<string> l = new List<string>();
            l.Add("folders=" + string.Join("|", folders.ToArray()));
            l.Add("volume=" + volume);
            l.Add("shuffle=" + shuffle);
            l.Add("repeat=" + repeat);
            l.Add("trayClose=" + trayClose);
            l.Add("dynamicIsland=" + dynamicIslandEnabled);
            l.Add("dynamicIslandLock=" + dynamicIslandMouseLock);
            l.Add("dynamicIslandLyrics=" + dynamicIslandLyrics);
            l.Add("lyricsOnline=" + lyricsOnline);
            l.Add("cacheEnabled=" + cacheEnabled);
            l.Add("cacheMB=" + cacheLimitMB);
            l.Add("lyricsSource=" + lyricsSource);
            l.Add("lyricsEnabledProviders=" + LyricsService.GetEnabledCsv());
            l.Add("songsOnly=" + songsOnly);
            l.Add("recs=" + recsEnabled);
            l.Add("browserAutoDetect=" + BrowserSessionService.AutoDetectEnabled);

            // Metrolist Appearance & Theme
            l.Add("uiVer=4");
            l.Add("paletteIndex=" + Theme.PaletteIndex);
            l.Add("dynamicTheme=" + Theme.DynamicTheme);
            l.Add("pureBlack=" + Theme.PureBlack);
            l.Add("playerBgStyle=" + Theme.PlayerBgStyle);

            // Metrolist Audio & DSP
            l.Add("crossfadeMs=" + MpvDeck.CrossfadeMs);
            l.Add("eqEnabled=" + MpvPlayer.EqEnabled);
            l.Add("eqPreset=" + MpvPlayer.EqPresetName);
            string[] eqStrs = new string[10];
            for (int i = 0; i < 10; i++) eqStrs[i] = MpvPlayer.EqBands[i].ToString("0.0", CultureInfo.InvariantCulture);
            l.Add("eqBands=" + string.Join(",", eqStrs));
            l.Add("normalizeAudio=" + MpvPlayer.NormalizeAudio);
            l.Add("skipSilence=" + MpvPlayer.SkipSilence);
            l.Add("playbackSpeed=" + MpvPlayer.PlaybackSpeed.ToString("0.00", CultureInfo.InvariantCulture));
            l.Add("pitchSemitones=" + MpvPlayer.PitchSemitones);

            // Metrolist Lyrics Translation & Integrations
            l.Add("translateLyrics=" + IntegrationsService.TranslateLyricsEnabled);
            l.Add("translateLang=" + IntegrationsService.TranslateTargetLang);
            l.Add("discordRpc=" + IntegrationsService.DiscordRpcEnabled);
            l.Add("lastFmEnabled=" + IntegrationsService.LastFmEnabled);
            l.Add("lastFmApiKey=" + IntegrationsService.LastFmApiKey);
            l.Add("lastFmSecret=" + IntegrationsService.LastFmSharedSecret);
            l.Add("lastFmSession=" + IntegrationsService.LastFmSessionKey);
            l.Add("listenTogetherServer=" + ListenTogetherService.ServerUrl);
            l.Add("listenTogetherUser=" + ListenTogetherService.Username);

            File.WriteAllLines(Path.Combine(AppDir(), "settings.txt"), l.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadSettings()
    {
        try
        {
            string f = Path.Combine(AppDir(), "settings.txt");
            if (!File.Exists(f)) return;
            int uiVer = 0;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1);
                if (k == "uiVer") { int.TryParse(v, out uiVer); }
                else if (k == "folders") { foreach (string p in v.Split('|')) if (p.Length > 0) folders.Add(p); }
                else if (k == "volume") { int n; if (int.TryParse(v, out n)) volume = Math.Max(0, Math.Min(100, n)); }
                else if (k == "shuffle") { bool b; if (bool.TryParse(v, out b)) shuffle = b; }
                else if (k == "repeat") { int n; if (int.TryParse(v, out n)) repeat = Math.Max(0, Math.Min(2, n)); }
                else if (k == "trayClose") { bool b; if (bool.TryParse(v, out b)) trayClose = b; }
                else if (k == "dynamicIsland") { bool b; if (bool.TryParse(v, out b)) dynamicIslandEnabled = b; }
                else if (k == "dynamicIslandLock") { bool b; if (bool.TryParse(v, out b)) dynamicIslandMouseLock = b; }
                else if (k == "dynamicIslandLyrics") { bool b; if (bool.TryParse(v, out b)) dynamicIslandLyrics = b; }
                else if (k == "lyricsOnline") { bool b; if (bool.TryParse(v, out b)) lyricsOnline = b; }
                else if (k == "cacheEnabled") { bool b; if (bool.TryParse(v, out b)) cacheEnabled = b; }
                else if (k == "cacheMB") { int n; if (int.TryParse(v, out n)) cacheLimitMB = Math.Max(0, n); }
                else if (k == "lyricsSource") { int n; if (int.TryParse(v, out n)) { lyricsSource = Math.Max(0, Math.Min(7, n)); LyricsService.Source = lyricsSource; } }
                else if (k == "lyricsEnabledProviders") { LyricsService.SetEnabledCsv(v); }
                else if (k == "songsOnly") { bool b; if (bool.TryParse(v, out b)) { songsOnly = b; YtDlp.SongsOnly = b; } }
                else if (k == "recs") { bool b; if (bool.TryParse(v, out b)) { recsEnabled = b; Taste.Enabled = b; } }
                else if (k == "browserAutoDetect") { bool b; if (bool.TryParse(v, out b)) BrowserSessionService.AutoDetectEnabled = b; }
                else if (k == "paletteIndex") { int n; if (int.TryParse(v, out n)) Theme.PaletteIndex = Math.Max(0, Math.Min(Theme.Palettes.Length - 1, n)); }
                else if (k == "dynamicTheme") { bool b; if (bool.TryParse(v, out b)) Theme.DynamicTheme = b; }
                else if (k == "pureBlack") { bool b; if (bool.TryParse(v, out b)) Theme.PureBlack = b; }
                else if (k == "playerBgStyle") { int n; if (int.TryParse(v, out n)) Theme.PlayerBgStyle = Math.Max(0, Math.Min(3, n)); }
                else if (k == "crossfadeMs") { int n; if (int.TryParse(v, out n)) MpvDeck.CrossfadeMs = Math.Max(0, Math.Min(12000, n)); }
                else if (k == "eqEnabled") { bool b; if (bool.TryParse(v, out b)) MpvPlayer.EqEnabled = b; }
                else if (k == "eqPreset") { MpvPlayer.EqPresetName = v; }
                else if (k == "eqBands")
                {
                    string[] parts = v.Split(',');
                    for (int bi = 0; bi < Math.Min(10, parts.Length); bi++)
                    {
                        double d;
                        if (double.TryParse(parts[bi], NumberStyles.Any, CultureInfo.InvariantCulture, out d))
                            MpvPlayer.EqBands[bi] = Math.Max(-12.0, Math.Min(12.0, d));
                    }
                }
                else if (k == "normalizeAudio") { bool b; if (bool.TryParse(v, out b)) MpvPlayer.NormalizeAudio = b; }
                else if (k == "skipSilence") { bool b; if (bool.TryParse(v, out b)) MpvPlayer.SkipSilence = b; }
                else if (k == "playbackSpeed") { double d; if (double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out d)) MpvPlayer.PlaybackSpeed = Math.Max(0.25, Math.Min(2.0, d)); }
                else if (k == "pitchSemitones") { int p; if (int.TryParse(v, out p)) MpvPlayer.PitchSemitones = Math.Max(-12, Math.Min(12, p)); }
                else if (k == "translateLyrics") { bool b; if (bool.TryParse(v, out b)) IntegrationsService.TranslateLyricsEnabled = b; }
                else if (k == "translateLang") { if (!string.IsNullOrEmpty(v)) IntegrationsService.TranslateTargetLang = v; }
                else if (k == "discordRpc") { bool b; if (bool.TryParse(v, out b)) IntegrationsService.DiscordRpcEnabled = b; }
                else if (k == "lastFmEnabled") { bool b; if (bool.TryParse(v, out b)) IntegrationsService.LastFmEnabled = b; }
                else if (k == "lastFmApiKey") { IntegrationsService.LastFmApiKey = v; }
                else if (k == "lastFmSecret") { IntegrationsService.LastFmSharedSecret = v; }
                else if (k == "lastFmSession") { IntegrationsService.LastFmSessionKey = v; }
                else if (k == "listenTogetherServer") { if (!string.IsNullOrEmpty(v)) ListenTogetherService.ServerUrl = v; }
                else if (k == "listenTogetherUser") { if (!string.IsNullOrEmpty(v)) ListenTogetherService.Username = v; }
            }
            if (uiVer < 4)
            {
                Theme.PaletteIndex = 0;
                Theme.PureBlack = true;
                Theme.PlayerBgStyle = 3;
            }
            Theme.LightMode = false;
            Theme.SliderStyle = 0;
            Theme.ApplyPalette(Theme.PaletteIndex, Theme.PureBlack, false);
            targetAccent = Theme.DefaultAccent;
        }
        catch { }
    }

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
                if (File.Exists(sfd.FileName)) File.Delete(sfd.FileName);

                string[] filesToBackup = { "settings.txt", "playlists.txt", "history.txt", "taste.txt", "online.cache", "library.cache" };
                using (ZipArchive zip = ZipFile.Open(sfd.FileName, ZipArchiveMode.Create))
                {
                    string dir = AppDir();
                    foreach (string fn in filesToBackup)
                    {
                        string path = Path.Combine(dir, fn);
                        if (File.Exists(path)) zip.CreateEntryFromFile(path, fn);
                    }
                }
                MessageBox.Show(this, "Metrolist backup saved successfully to:\n" + sfd.FileName, "Backup Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Backup failed: " + ex.Message, "Backup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
                        string dest = Path.Combine(dir, Path.GetFileName(entry.Name));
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
                ApplyThemeLive();
                RefreshList(false);
                MessageBox.Show(this, "Metrolist backup restored successfully!", "Restore Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Restore failed: " + ex.Message, "Restore Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    void ApplyThemeLive()
    {
        Theme.ApplyPalette(Theme.PaletteIndex, Theme.PureBlack, Theme.LightMode);
        if (!Theme.DynamicTheme || barBmp == null)
            targetAccent = Theme.DefaultAccent;
        else
            targetAccent = Theme.ExtractDominantColor(barBmp);

        ApplyThemeColorsToControls();
        if (seek != null) { seek.UpdateWaveState(expectPlaying); seek.Invalidate(); }
    }

    void SavePlaylists()
    {
        try
        {
            List<string> l = new List<string>();
            foreach (Playlist p in playlists)
            {
                l.Add("#" + p.Name);
                l.AddRange(p.Paths);
            }
            File.WriteAllLines(Path.Combine(AppDir(), "playlists.txt"), l.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadPlaylists()
    {
        try
        {
            string f = Path.Combine(AppDir(), "playlists.txt");
            if (File.Exists(f))
            {
                Playlist p = null;
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    if (line.Length == 0) continue;
                    if (line[0] == '#') { p = new Playlist(); p.Name = line.Substring(1); playlists.Add(p); }
                    else if (p != null) p.Paths.Add(line);
                }
            }
        }
        catch { }
        if (playlists.Count == 0 || playlists[0].Name != "Liked songs")
        {
            Playlist liked = new Playlist();
            liked.Name = "Liked songs";
            playlists.Insert(0, liked);
        }
        foreach (string p in playlists[0].Paths) likedSet.Add(p);
    }

    void SaveCache()
    {
        try
        {
            StringBuilder sb = new StringBuilder();
            foreach (Track t in library)
            {
                if (t.Temp || !t.Meta) continue;
                sb.Append(t.Src).Append('\t').Append(t.Stamp).Append('\t')
                  .Append(Clean(t.Title)).Append('\t').Append(Clean(t.Artist)).Append('\t')
                  .Append(Clean(t.Album)).Append('\t').Append(t.Dur).Append('\t').Append(t.No).Append('\n');
            }
            File.WriteAllText(Path.Combine(AppDir(), "library.cache"), sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    static string Clean(string s)
    {
        return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    }

    void LoadCache()
    {
        try
        {
            string f = Path.Combine(AppDir(), "library.cache");
            if (!File.Exists(f)) return;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length < 7 || !File.Exists(p[0])) continue;
                Track t = new Track();
                t.Src = p[0];
                long.TryParse(p[1], out t.Stamp);
                t.Title = p[2];
                t.Artist = p[3];
                t.Album = p[4];
                int.TryParse(p[5], out t.Dur);
                int.TryParse(p[6], out t.No);
                t.Meta = true;
                if (!byPath.ContainsKey(t.Src)) { library.Add(t); byPath[t.Src] = t; }
            }
        }
        catch { }
    }
}
