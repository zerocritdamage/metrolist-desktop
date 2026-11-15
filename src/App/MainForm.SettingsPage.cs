using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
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

    static SItem StorageItem(string icon, string title, long usedBytes, long limitBytes)
    {
        SItem i = new SItem();
        i.Kind = 6;
        i.Icon = icon ?? "";
        i.Title = title;
        i.UsedBytes = Math.Max(0L, usedBytes);
        i.LimitBytes = limitBytes;
        string usedStr = usedBytes < 0 ? "Calculating..." : FmtBytes(usedBytes);
        string limStr = limitBytes > 0 ? FmtBytes(limitBytes) : "Unlimited";
        i.Sub = usedBytes < 0 ? "Calculating..." : (usedStr + " / " + limStr);
        return i;
    }

    static string SettingsSubTitle(SettingsSub sub)
    {
        switch (sub)
        {
            case SettingsSub.Appearance: return "Appearance";
            case SettingsSub.PlayerAudio: return "Player and audio";
            case SettingsSub.Content: return "Content";
            case SettingsSub.Lyrics: return "Lyrics & translation";
            case SettingsSub.IslandTray: return "Dynamic Island & integrations";
            case SettingsSub.Privacy: return "Privacy";
            case SettingsSub.Storage: return "Storage";
            case SettingsSub.Backup: return "Backup and restore";
            case SettingsSub.About: return "About";
            default: return "Settings";
        }
    }

    static string FmtBytes(long b)
    {
        if (b < 1024L * 1024) return (b / 1024) + " KB";
        if (b < 1024L * 1024 * 1024) return (b / 1048576.0).ToString("0.#") + " MB";
        return (b / 1073741824.0).ToString("0.##") + " GB";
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

    void OpenSettingsSub(SettingsSub target)
    {
        settingsSub = target;
        UpdateNav();
        if (settingsView != null)
        {
            settingsView.SetItems(BuildSettingsItems(), false);
            settingsView.AnimateEnter();
        }
        if (target == SettingsSub.Storage && (cacheBytes < 0 || dlBytes < 0))
            LoadStorageStats(settingsGen);
    }

    void OpenSettingsPage()
    {
        int gen = ++settingsGen;
        cacheBytes = -1;
        dlBytes = -1;
        lblCount.Text = "";
        baseCount = "";
        UpdateNav();
        RefreshSettings();
        LoadStorageStats(gen);
    }

    void LoadStorageStats(int gen)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            long c = DirBytes(CacheDir()), d = DirBytes(DownloadsDir());
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != settingsGen || view != ViewKind.Settings) return;
                    cacheBytes = c;
                    dlBytes = d;
                    RefreshSettings();
                }));
            }
            catch { }
        });
    }

    void RefreshSettings()
    {
        if (settingsView == null) return;
        settingsView.SetItems(BuildSettingsItems(), true);
    }

    bool _loginFlowPending = false;

    void BeginAutomaticAccountSignIn(bool forceSwitch = false)
    {
        if (_loginFlowPending || BrowserSessionService.SignInInProgress) return;
        if (forceSwitch || BrowserSessionService.IsAuthenticated)
        {
            BrowserSessionService.SaveCurrentProfile();
            LaunchIsolatedDefaultBrowserSignIn(true);
            return;
        }
        _loginFlowPending = true;
        BrowserSessionService.AutoDetectEnabled = true;
        BrowserSessionService.DetectAsync(delegate
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    _loginFlowPending = false;
                    if (BrowserSessionService.IsAuthenticated)
                    {
                        BrowserSessionService.SaveCurrentProfile();
                        SaveSettings();
                        OnBrowserSessionChanged();
                        RefreshSettings();
                        return;
                    }
                    LaunchIsolatedDefaultBrowserSignIn(false);
                }));
            }
            catch { _loginFlowPending = false; }
        });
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
                        MessageBox.Show(this, message, "YouTube Sign-in", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
        List<SItem> l = new List<SItem>();
        bool hasDll = MpvPlayer.HasDll();
        bool signedIn = BrowserSessionService.IsAuthenticated;
        string acctSummary = BrowserSessionService.AccountSummary();

        if (settingsSub == SettingsSub.Root)
        {
            l.Add(SecItem("Interface"));
            l.Add(NavItem("palette", "Appearance", "Dynamic theme, pure black OLED & color palette", SettingsSub.Appearance));

            l.Add(SecItem("Player & Content"));
            l.Add(NavItem("play", "Player and audio", "Equalizer, speed, pitch, normalization, crossfade & timer", SettingsSub.PlayerAudio));
            l.Add(NavItem("language", "Content", "Personalized recommendations & home feed", SettingsSub.Content));
            l.Add(NavItem("translate", "Lyrics and translation", "Lyrics providers & automatic translation", SettingsSub.Lyrics));

            l.Add(SecItem("Desktop & Integrations"));
            l.Add(NavItem("tune", "Dynamic Island and integrations", "Floating playback pill, gaming mouse lock, tray & Discord RPC", SettingsSub.IslandTray));

            l.Add(SecItem("Privacy & Storage"));
            l.Add(NavItem("security", "Privacy", "Reset listening history & recommendations", SettingsSub.Privacy));
            l.Add(NavItem("storage", "Storage", "Local folders, streaming song cache & limits", SettingsSub.Storage));
            l.Add(NavItem("backup", "Backup and restore", "Export or restore .zip backups & reset app data", SettingsSub.Backup));

            l.Add(SecItem("System"));
            l.Add(NavItem("info", "About", "App info, license & audio engine", SettingsSub.About));
            return l;
        }

        if (settingsSub == SettingsSub.Appearance)
        {
            l.Add(SecItem("Theme & Appearance"));
            l.Add(SwItem("tune", "Dynamic Theme", "Extract Material 3 accent colors from current song artwork", Theme.DynamicTheme,
                delegate(bool v) { Theme.DynamicTheme = v; ApplyThemeLive(); SaveSettings(); }));
            l.Add(SwItem("contrast", "Pure Black (OLED)", "Use #000000 pure black background", Theme.PureBlack,
                delegate(bool v) { Theme.PureBlack = v; ApplyThemeLive(); SaveSettings(); RefreshSettings(); }));

            string[] palNames = new string[Theme.Palettes.Length];
            Color[] palSwatches = new Color[Theme.Palettes.Length];
            for (int i = 0; i < Theme.Palettes.Length; i++)
            {
                palNames[i] = Theme.Palettes[i].Name;
                palSwatches[i] = Theme.Palettes[i].Seed;
            }
            l.Add(ChoiceItem("palette", "Theme Palette", palNames, palSwatches, Theme.PaletteIndex,
                delegate(int k) { Theme.PaletteIndex = k; ApplyThemeLive(); SaveSettings(); RefreshSettings(); }));
            return l;
        }

        if (settingsSub == SettingsSub.PlayerAudio)
        {
            l.Add(SecItem("Audio DSP"));
            l.Add(BtnItem("equalizer", "10-Band Parametric Equalizer",
                MpvPlayer.EqEnabled ? "Preset: " + MpvPlayer.EqPresetName : "31Hz-16kHz bands, presets & EqualizerAPO profiles",
                MpvPlayer.EqEnabled ? "Active" : "Open",
                delegate { OpenEqualizerDialog(); RefreshSettings(); }, false));
            l.Add(BtnItem("speed", "Playback Speed & Pitch",
                "Tempo (0.25x-2.0x) and pitch (-12 to +12 semitones)",
                MpvPlayer.PlaybackSpeed.ToString("0.00") + "x / " + (MpvPlayer.PitchSemitones >= 0 ? "+" : "") + MpvPlayer.PitchSemitones + " st",
                delegate { OpenTempoPitchDialog(); RefreshSettings(); }, false));
            l.Add(SwItem("graphic_eq", "Audio Normalization", "Normalize loudness across tracks using dynaudnorm", MpvPlayer.NormalizeAudio,
                delegate(bool v) { MpvPlayer.NormalizeAudio = v; if (mpvEngine != null) mpvEngine.RefreshDsp(); SaveSettings(); }));
            l.Add(SwItem("skip_next", "Skip Silence", "Automatically skip silent passages in audio", MpvPlayer.SkipSilence,
                delegate(bool v) { MpvPlayer.SkipSilence = v; if (mpvEngine != null) mpvEngine.RefreshDsp(); SaveSettings(); }));

            l.Add(SecItem("Playback & Timer"));
            int[] xfadeVals = { 0, 700, 2000, 5000, 8000, 12000 };
            string[] xfadeNames = { "Off", "0.7 seconds", "2 seconds", "5 seconds", "8 seconds", "12 seconds" };
            int selXfade = Math.Max(0, Array.IndexOf(xfadeVals, MpvDeck.CrossfadeMs));
            l.Add(ChoiceItem("sliders", "Crossfade Duration", xfadeNames, null, selXfade,
                delegate(int k) { MpvDeck.CrossfadeMs = xfadeVals[k]; SaveSettings(); RefreshSettings(); }));
            l.Add(BtnItem("bedtime", "Sleep Timer", "Pause playback after a countdown or end of track",
                sleepStopAtTrackEnd ? "End of Track" : (sleepTimerUntil > DateTime.Now ? "Active" : "Set Timer"),
                delegate { OpenSleepTimerDialog(); RefreshSettings(); }, false));
            return l;
        }

        if (settingsSub == SettingsSub.Content)
        {
            l.Add(SecItem("Recommendations"));
            l.Add(SwItem("discover_tune", "Personalized recommendations",
                "Curate Home Quick Picks and recommendations from your listening history", recsEnabled,
                delegate(bool v) { recsEnabled = v; Taste.Enabled = v; if (!v) { recTracks = new List<Track>(); } SaveSettings(); }));
            return l;
        }

        if (settingsSub == SettingsSub.Lyrics)
        {
            l.Add(SecItem("Lyrics"));
            l.Add(SwItem("lyrics", "Fetch Lyrics Online", "Automatically fetch synced LRC / TTML lyrics", lyricsOnline,
                delegate(bool v) { lyricsOnline = v; lyricsFor = null; SaveSettings(); }));
            string[] lyrProviders = { "Auto (All)", "LrcLib", "BetterLyrics", "NetEase", "KuGou", "lrc.red", "Unison", "Paxsenix" };
            l.Add(ChoiceItem("cached", "Preferred Lyrics Provider", lyrProviders, null, Math.Max(0, Math.Min(lyrProviders.Length - 1, lyricsSource)),
                delegate(int k) { lyricsSource = k; LyricsService.Source = k; lyricsFor = null; SaveSettings(); RefreshSettings(); if (cur != null) LoadLyricsIfNeeded(); }));

            l.Add(SecItem("Lyrics Providers"));
            l.Add(SwItem("lyrics", "BetterLyrics", "Word-synced TTML with singer roles, background vocals, and transliterations", LyricsService.EnableBetterLyrics,
                delegate(bool v) { LyricsService.EnableBetterLyrics = v; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "lrc.red", "Database of line-level and word-by-word lyrics with timestamps", LyricsService.EnableLrcred,
                delegate(bool v) { LyricsService.EnableLrcred = v; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "Unison", "Crowdsourced source matching by YouTube ID or metadata", LyricsService.EnableUnison,
                delegate(bool v) { LyricsService.EnableUnison = v; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "LrcLib", "Community database with line-synced or plain lyrics", LyricsService.EnableLrcLib,
                delegate(bool v) { LyricsService.EnableLrcLib = v; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "KuGou", "Line-synced LRC with duration matching, useful for Chinese and Asian music", LyricsService.EnableKuGou,
                delegate(bool v) { LyricsService.EnableKuGou = v; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "Paxsenix", "Searches Apple Music for word-synced lyrics and background vocals", LyricsService.EnablePaxsenix,
                delegate(bool v) { LyricsService.EnablePaxsenix = v; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "NetEase", "Synced LRC fallback for Japanese, Chinese, and Asian tracks", LyricsService.EnableNetEase,
                delegate(bool v) { LyricsService.EnableNetEase = v; lyricsFor = null; SaveSettings(); }));

            l.Add(SecItem("Translation"));
            l.Add(SwItem("translate", "Translate Lyrics", "Automatically translate synced lyrics into target language", IntegrationsService.TranslateLyricsEnabled,
                delegate(bool v)
                {
                    IntegrationsService.TranslateLyricsEnabled = v;
                    SaveSettings();
                    if (v && curLyrics != null && curLyrics.Lines != null) StartTranslateLyrics();
                    else if (playerView != null) playerView.Invalidate();
                }));
            string[] langCodes = { "en", "id", "ja", "ko", "es", "fr", "de", "pt", "ru", "zh-CN" };
            string[] langNames = { "English", "Indonesian", "Japanese", "Korean", "Spanish", "French", "German", "Portuguese", "Russian", "Chinese" };
            int selLang = Math.Max(0, Array.IndexOf(langCodes, IntegrationsService.TranslateTargetLang));
            l.Add(ChoiceItem("language", "Target Language", langNames, null, selLang,
                delegate(int k)
                {
                    IntegrationsService.TranslateTargetLang = langCodes[k];
                    SaveSettings();
                    RefreshSettings();
                    if (curLyrics != null && curLyrics.Lines != null)
                    {
                        foreach (LyricLine ll in curLyrics.Lines) ll.Trans = null;
                        if (IntegrationsService.TranslateLyricsEnabled) StartTranslateLyrics();
                    }
                }));
            return l;
        }

        if (settingsSub == SettingsSub.IslandTray)
        {
            l.Add(SecItem("Dynamic Island & Window"));
            l.Add(SwItem("music_note", "Dynamic Island (when minimized)", "Show floating playback pill at the top of the screen when minimized", dynamicIslandEnabled,
                delegate(bool v) { dynamicIslandEnabled = v; islandDismissed = false; SyncDynamicIsland(); SaveSettings(); }));
            l.Add(SwItem("security", "Lock Dynamic Island mouse (gaming mode)", "Ignore cursor hover and clicks while gaming (unlock from tray or here)", dynamicIslandMouseLock,
                delegate(bool v) { dynamicIslandMouseLock = v; SyncDynamicIsland(); SaveSettings(); }));
            l.Add(SwItem("tune", "Keep playing in system tray", "Closing the window minimizes Metrolist to the system tray", trayClose,
                delegate(bool v) { trayClose = v; SaveSettings(); }));

            l.Add(SecItem("Social"));
            l.Add(SwItem("discord", "Discord Rich Presence", "Show current song, artist, and remaining time on Discord", IntegrationsService.DiscordRpcEnabled,
                delegate(bool v)
                {
                    IntegrationsService.DiscordRpcEnabled = v;
                    if (!v) IntegrationsService.ClearDiscordPresence();
                    else if (cur != null) IntegrationsService.UpdateDiscordPresence(cur, expectPlaying, 0);
                    SaveSettings();
                    RefreshSettings();
                }));
            return l;
        }

        if (settingsSub == SettingsSub.Privacy)
        {
            l.Add(SecItem("Listen history & taste"));
            l.Add(BtnItem("delete_history", "Reset taste & stats", "Clears recorded listening history, stats, and local recommendations", "Reset",
                delegate { Taste.Clear(); recTracks = new List<Track>(); recAt = DateTime.MinValue; RefreshSettings(); }, true));
            return l;
        }

        if (settingsSub == SettingsSub.Storage)
        {
            l.Add(SecItem("Local Music"));
            l.Add(BtnItem("playlist_play", "Local Music Folders", folders.Count == 0 ? "No local folders added" : folders.Count + " folder(s) watched", "Add Folder",
                delegate { AddFolderDialog(); RefreshSettings(); }, false));
            l.Add(StatItem("download", "Downloaded music", "Offline saved tracks", dlBytes < 0 ? "" : FmtBytes(dlBytes), dlBytes < 0, false));

            l.Add(SecItem("Song Cache"));
            l.Add(SwItem("cached", "Enable song cache", "Save played audio so repeated plays load instantly", cacheEnabled,
                delegate(bool v) { cacheEnabled = v; SaveSettings(); }));
            int[] limits = { 0, 1024, 2048, 5120, 10240 };
            string[] limNames = { "Unlimited", "1 GB", "2 GB", "5 GB", "10 GB" };
            int selLim = Math.Max(0, Array.IndexOf(limits, cacheLimitMB));
            l.Add(ChoiceItem("sliders", "Max song cache size", limNames, null, selLim,
                delegate(int k) { cacheLimitMB = limits[k]; SaveSettings(); EnforceCacheLimit(); LoadStorageStats(settingsGen); RefreshSettings(); }));
            l.Add(StorageItem("storage", "Cached songs", cacheBytes, cacheLimitMB > 0 ? (long)cacheLimitMB * 1024L * 1024L : 0L));
            l.Add(BtnItem("delete", "Clear song cache", "Free up space by deleting cached streaming songs", "Clear",
                delegate { ClearCache(); cacheBytes = -1; RefreshSettings(); LoadStorageStats(settingsGen); }, true));
            return l;
        }

        if (settingsSub == SettingsSub.Backup)
        {
            l.Add(SecItem("Backup & Restore"));
            l.Add(BtnItem("backup", "Backup Metrolist Data (.zip)", "Export settings, playlists, liked songs, history, and stats", "Backup",
                delegate { BackupData(); }, false));
            l.Add(BtnItem("restore", "Restore Backup (.zip)", "Restore settings, playlists, liked songs, and stats from a backup", "Restore",
                delegate { RestoreData(); }, false));

            l.Add(SecItem("Reset"));
            l.Add(BtnItem("delete", "Reset all app data", "Permanently deletes settings, cache, taste profile, and Metrolist data", "Reset all",
                delegate { SelfDestruct(); }, true));
            return l;
        }

        // About
        l.Add(SecItem("Application"));
        l.Add(StatItem("info", "Metrolist Desktop (Fan Port)", "Unofficial, non-profit community port for Windows", "Fan Port", false, true));
        l.Add(BtnItem("language", "Original Metrolist Project", "Official Android app by Mo Agamy & contributors", "GitHub",
            delegate { try { System.Diagnostics.Process.Start("https://github.com/MetrolistGroup/Metrolist"); } catch { } }, false));
        l.Add(StatItem("security", "License & Attribution", "GPL-3.0 open-source, non-commercial fan project", "GPL-3.0", false, false));
        l.Add(StatItem("equalizer", "Audio Engine", hasDll ? "Native libmpv (mpv-2.dll) with dual-deck crossfade & DSP" : "mpv-2.dll missing", hasDll ? "Active" : "Missing", false, hasDll));
        return l;
    }
}
