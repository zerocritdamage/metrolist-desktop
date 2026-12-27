using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    // ===============================================================
    //  Persistence & Settings
    // ===============================================================
    internal static string AppDir()
    {
        string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), BuildInfo.AppDataFolderName);
        Directory.CreateDirectory(d);
        return d;
    }

    internal static string SharedRuntimeDir()
    {
        string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), BuildInfo.SharedRuntimeFolderName);
        Directory.CreateDirectory(d);
        return d;
    }

    internal void SaveVolumeDockPosition()
    {
        SaveSettings();
    }

    void SaveSettings()
    {
        if (skipSaveOnExit) return;
        try
        {
            List<string> l = new List<string>();
            l.Add("folders=" + string.Join("|", folders.ToArray()));
            l.Add("volume=" + volume);
            l.Add("shuffle=" + shuffle);
            l.Add("repeat=" + repeat);
            l.Add("trayClose=" + trayClose);
            l.Add("closeAction=" + closeAction);
            l.Add("startMinimizedWithWindows=" + startMinimizedWithWindows);
            if (IsHandleCreated && WindowState == FormWindowState.Normal &&
                Left > -10000 && Top > -10000 &&
                Width >= MinimumSize.Width && Height >= MinimumSize.Height &&
                IsValidPortraitWindowSize(Width, Height))
            {
                savedWinX = Left;
                savedWinY = Top;
                savedWinW = Width;
                savedWinH = Height;
                hasSavedWinBounds = true;
            }
            if (hasSavedWinBounds && IsValidPortraitWindowSize(savedWinW, savedWinH))
            {
                l.Add(string.Format(CultureInfo.InvariantCulture, "winBounds={0},{1},{2},{3}",
                    savedWinX, savedWinY, savedWinW, savedWinH));
            }
            l.Add("dynamicIsland=" + (dynamicIslandMode != 0));
            l.Add("dynamicIslandMode=" + dynamicIslandMode);
            l.Add("dynamicIslandStyle=" + dynamicIslandStyle);
            l.Add("dynamicIslandPosX=" + dynamicIslandPosX.ToString("0.####", CultureInfo.InvariantCulture));
            l.Add("dynamicIslandPosY=" + dynamicIslandPosY.ToString("0.####", CultureInfo.InvariantCulture));
            l.Add("dynamicIslandLock=" + dynamicIslandMouseLock);
            l.Add("dynamicIslandLyrics=" + dynamicIslandLyrics);
            l.Add("smtcEnabled=" + smtcEnabled);
            l.Add("listenTogetherEnabled=" + listenTogetherEnabled);
            l.Add("lyricsOnline=" + lyricsOnline);
            l.Add("cacheEnabled=" + cacheEnabled);
            l.Add("cacheMB=" + cacheLimitMB);
            l.Add("downloadFolder=" + (downloadFolder ?? ""));
            l.Add("downloadQuality=" + downloadQuality);
            l.Add("lyricsSource=" + lyricsSource);
            l.Add("lyricsEnabledProviders=" + LyricsService.GetEnabledCsv());
            l.Add("songsOnly=" + songsOnly);
            l.Add("recs=" + recsEnabled);
            l.Add("pauseListeningHistory=" + pauseListeningHistory);
            l.Add("pauseSearchHistory=" + pauseSearchHistory);
            l.Add("hideRecentSearches=" + hideRecentSearches);
            l.Add("blockScreenshots=" + blockScreenshots);
            l.Add("blockScreenShare=" + blockScreenShare);
            l.Add("simplifiedMode=" + simplifiedMode);

            // Metrolist Appearance & Theme
            l.Add("paletteIndex=" + Theme.PaletteIndex);
            l.Add("paletteStyle=" + Theme.PaletteStyle);
            l.Add("dynamicTheme=" + Theme.DynamicTheme);
            l.Add("lightMode=" + Theme.LightMode);
            l.Add("playerBgStyle=" + Theme.PlayerBgStyle);
            l.Add("sliderStyle=" + Theme.SliderStyle);
            l.Add("uiEnhancements=" + Theme.UiEnhancements);
            l.Add("lyricsTextPosition=" + Theme.LyricsTextPosition);
            l.Add("lyricsTextSize=" + Theme.LyricsTextSize);
            l.Add("lyricsAnimationStyle=" + Theme.LyricsAnimationStyle);
            l.Add("lyricsFollowSinger=" + Theme.LyricsFollowSinger);
            l.Add("uiScale=" + Dimensions.UserScalePercent);
            l.Add("volumeDockLeft=" + FloatingVolumeBallForm.DockOnLeft);
            l.Add("volumeDockY=" + FloatingVolumeBallForm.DockYFrac.ToString("0.###", CultureInfo.InvariantCulture));

            // Metrolist Audio & DSP
            l.Add("audioDevice=" + (MpvPlayer.AudioDevice ?? "auto"));
            l.Add("bitPerfectMode=" + MpvPlayer.BitPerfectMode);
            l.Add("bitPerfectLockVolume=" + MpvPlayer.BitPerfectLockVolume);
            l.Add("replayGainMode=" + MpvPlayer.ReplayGainMode);
            l.Add("crossfadeMs=" + MpvDeck.CrossfadeMs);
            l.Add("autoPlayRadio=" + autoPlayRadio);
            l.Add("eqEnabled=" + MpvPlayer.EqEnabled);
            l.Add("eqPreset=" + MpvPlayer.EqPresetName);
            l.Add("eqPreamp=" + MpvPlayer.EqPreampDb.ToString("0.00", CultureInfo.InvariantCulture));
            MpvPlayer.SyncMetroToLegacyBands();
            string[] eqStrs = new string[10];
            for (int i = 0; i < 10; i++) eqStrs[i] = MpvPlayer.EqBands[i].ToString("0.0", CultureInfo.InvariantCulture);
            l.Add("eqBands=" + string.Join(",", eqStrs));
            List<string> bandSpecs = new List<string>();
            if (MpvPlayer.MetroBands != null)
            {
                for (int i = 0; i < MpvPlayer.MetroBands.Count; i++)
                {
                    MpvPlayer.MetroEqBand b = MpvPlayer.MetroBands[i];
                    bandSpecs.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.##}:{1:0.##}:{2:0.##}:{3}", b.Freq, b.Gain, b.Q, b.Enabled ? 1 : 0));
                }
            }
            l.Add("eqBandSpec=" + string.Join("|", bandSpecs.ToArray()));
            l.Add("normalizeAudio=" + MpvPlayer.NormalizeAudio);
            l.Add("skipSilence=" + MpvPlayer.SkipSilence);
            l.Add("playbackSpeed=" + MpvPlayer.PlaybackSpeed.ToString("0.00", CultureInfo.InvariantCulture));
            l.Add("pitchSemitones=" + MpvPlayer.PitchSemitones.ToString("0.00", CultureInfo.InvariantCulture));
            l.Add("karaokeEnabled=" + MpvPlayer.KaraokeEnabled);
            l.Add("karaokeLevel=" + MpvPlayer.KaraokeLevel.ToString("0.00", CultureInfo.InvariantCulture));
            l.Add("lyricsRomanization=" + lyricsRomanization);
            l.Add("lyricsOffsetMs=" + lyricsOffsetMs);
            l.Add("sleepDefaultMinutes=" + sleepDefaultMinutes);
            l.Add("sleepStopAtEndDefault=" + sleepStopWhenTimerEndsDefault);
            l.Add("sleepFadeOutDefault=" + sleepFadeOutDefault);
            l.Add("queueLocked=" + queueLocked);
            AppendPipeSet(l, "dislikedTracks", dislikedTracks);
            AppendPipeSet(l, "blockedArtists", blockedArtists);
            AppendPipeSet(l, "subscribedArtists", subscribedArtists);

            // Metrolist Lyrics Translation & Integrations
            l.Add("lyricsProviderOrder=" + LyricsService.GetProviderOrderCsv());
            AppendPipeSet(l, "hiddenHomeItems", hiddenHomeItems);
            AppendPipeSet(l, "hiddenHomeSections", hiddenHomeSections);
            if (pinnedSpeedDialOrder.Count > 0)
                l.Add("pinnedSpeedDial=" + string.Join("|", pinnedSpeedDialOrder.ToArray()));
            l.Add("ytmTwoWaySync=" + ytmTwoWaySync);
            if (lastAccountLibrarySyncUtc > DateTime.MinValue)
                l.Add("lastYtmSyncTicks=" + lastAccountLibrarySyncUtc.Ticks);
            if (lastUpdateCheckUtc > DateTime.MinValue)
                l.Add("lastUpdateCheckTicks=" + lastUpdateCheckUtc.Ticks);
            l.Add("translateLyrics=" + IntegrationsService.TranslateLyricsEnabled);
            l.Add("translateLang=" + IntegrationsService.TranslateTargetLang);
            l.Add("aiTranslateEnabled=" + IntegrationsService.AiTranslateEnabled);
            l.Add("aiApiUrl=" + IntegrationsService.AiApiUrl);
            l.Add("aiApiKey=" + SecurityHelpers.ProtectString(IntegrationsService.OpenRouterApiKey));
            l.Add("aiModel=" + IntegrationsService.OpenRouterModel);
            l.Add("discordRpc=" + IntegrationsService.DiscordRpcEnabled);
            l.Add("lastFmEnabled=" + IntegrationsService.LastFmEnabled);
            l.Add("lastFmApiKey=" + SecurityHelpers.ProtectString(IntegrationsService.LastFmApiKey));
            l.Add("lastFmSecret=" + SecurityHelpers.ProtectString(IntegrationsService.LastFmSharedSecret));
            l.Add("lastFmSession=" + SecurityHelpers.ProtectString(IntegrationsService.LastFmSessionKey));
            l.Add("listenTogetherServer=" + ListenTogetherService.ServerUrl);
            l.Add("listenTogetherUser=" + ListenTogetherService.Username);
            l.Add("listenTogetherMaxSize=" + ListenTogetherService.MaxRoomSize);
            l.Add("listenTogetherAutoApprove=" + (ListenTogetherService.AutoApproveJoinRequests ? "1" : "0"));
            l.Add("listenTogetherBringToFront=" + (ListenTogetherService.BringToFrontOnJoin ? "1" : "0"));
            l.Add("listenTogetherVoteEnabled=" + (ListenTogetherService.SongVotingEnabled ? "1" : "0"));
            l.Add("listenTogetherVotesRequired=" + ListenTogetherService.VotesRequired);
            l.Add("listenTogetherVoteMinUsers=" + ListenTogetherService.VoteMinUsers);
            l.Add("listenTogetherBlocked=" + ListenTogetherService.SerializeBlockedUsers());
            l.Add("onboardingDone=" + onboardingDone);
            l.Add("libraryGridView=" + (libraryGridView ? "1" : "0"));
            l.Add("pluginsEnabled=" + PluginManager.PluginsEnabled);
            l.Add("disabledPlugins=" + PluginManager.GetDisabledCsv());
#if METROLIST_DEV
            AppendDebugSettings(l);
#endif
            l.Add("debugFpsLimit=" + debugFpsLimit);
            l.Add("ecoMode=" + ecoMode);
            l.Add("debugGpuAccel=" + debugGpuAccel);

            File.WriteAllLines(Path.Combine(AppDir(), "settings.txt"), l.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    static void AppendPipeSet(List<string> l, string key, HashSet<string> set)
    {
        if (set == null || set.Count == 0) return;
        string[] arr = new string[set.Count];
        set.CopyTo(arr);
        l.Add(key + "=" + string.Join("|", arr));
    }

    static bool ParseBool(string v, bool cur)
    {
        bool b;
        return bool.TryParse(v, out b) ? b : cur;
    }

    static int ParseInt(string v, int cur, int min, int max)
    {
        int n;
        if (!int.TryParse(v, out n)) return cur;
        return n < min ? min : (n > max ? max : n);
    }

    static float ParseFloat(string v, float cur, float min, float max)
    {
        float fv;
        if (!float.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out fv)) return cur;
        return fv < min ? min : (fv > max ? max : fv);
    }

    static double ParseDouble(string v, double cur, double min, double max)
    {
        double d;
        if (!double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out d)) return cur;
        return d < min ? min : (d > max ? max : d);
    }

    static void ParsePipeInto(string v, ICollection<string> dst)
    {
        if (string.IsNullOrEmpty(v) || dst == null) return;
        foreach (string item in v.Split('|'))
            if (item.Length > 0) dst.Add(item);
    }

    static string UnprotectSetting(string v, ref bool migrateSecrets)
    {
        if (!string.IsNullOrEmpty(v) && !SecurityHelpers.IsProtected(v))
            migrateSecrets = true;
        return SecurityHelpers.UnprotectString(v);
    }

    void LoadSettings()
    {
        try
        {
            string f = Path.Combine(AppDir(), "settings.txt");
            bool sawEcoModeKey = false;
            bool sawFpsLimitKey = false;
            bool sawIslandModeKey = false;
            if (!File.Exists(f))
            {
                if (Environment.ProcessorCount <= 2)
                {
                    ecoMode = true;
                    debugFpsLimit = 60;
                }
                return;
            }
            bool sawOnboardingKey = false;
            bool migrateSecrets = false;
            bool hasEqBandSpec = false;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1);
                int n;
                bool b;
                long ticks;
                switch (k)
                {
                    case "folders": ParsePipeInto(v, folders); break;
                    case "volume": volume = ParseInt(v, volume, 0, 100); break;
                    case "shuffle": shuffle = ParseBool(v, shuffle); break;
                    case "repeat": repeat = ParseInt(v, repeat, 0, 2); break;
                    case "trayClose": trayClose = ParseBool(v, trayClose); break;
                    case "closeAction": closeAction = ParseInt(v, closeAction, 0, 2); break;
                    case "startMinimizedWithWindows": startMinimizedWithWindows = ParseBool(v, startMinimizedWithWindows); break;
                    case "winBounds":
                        {
                            string[] wb = v.Split(',');
                            if (wb.Length == 4)
                            {
                                int bx, by, bw, bh;
                                if (int.TryParse(wb[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out bx) &&
                                    int.TryParse(wb[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out by) &&
                                    int.TryParse(wb[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out bw) &&
                                    int.TryParse(wb[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out bh) &&
                                    bw >= 260 && bh >= 420)
                                {
                                    savedWinX = bx; savedWinY = by; savedWinW = bw; savedWinH = bh;
                                    hasSavedWinBounds = true;
                                }
                            }
                            break;
                        }
                    case "dynamicIsland":
                        if (bool.TryParse(v, out b))
                        {
                            dynamicIslandEnabled = b;
                            if (!sawIslandModeKey) dynamicIslandMode = b ? 1 : 0;
                        }
                        break;
                    case "dynamicIslandMode":
                        if (int.TryParse(v, out n))
                        {
                            dynamicIslandMode = Math.Max(0, Math.Min(2, n));
                            dynamicIslandEnabled = dynamicIslandMode != 0;
                            sawIslandModeKey = true;
                        }
                        break;
                    case "dynamicIslandStyle": dynamicIslandStyle = ParseInt(v, dynamicIslandStyle, 0, 1); break;
                    case "dynamicIslandPosX": dynamicIslandPosX = ParseFloat(v, dynamicIslandPosX, 0f, 1f); break;
                    case "dynamicIslandPosY": dynamicIslandPosY = ParseFloat(v, dynamicIslandPosY, 0f, 1f); break;
                    case "dynamicIslandLock": dynamicIslandMouseLock = ParseBool(v, dynamicIslandMouseLock); break;
                    case "dynamicIslandLyrics": dynamicIslandLyrics = ParseBool(v, dynamicIslandLyrics); break;
                    case "smtcEnabled": smtcEnabled = ParseBool(v, smtcEnabled); break;
                    case "listenTogetherEnabled": listenTogetherEnabled = ParseBool(v, listenTogetherEnabled); break;
                    case "lyricsOnline": lyricsOnline = ParseBool(v, lyricsOnline); break;
                    case "cacheEnabled": cacheEnabled = ParseBool(v, cacheEnabled); break;
                    case "cacheMB": cacheLimitMB = ParseInt(v, cacheLimitMB, 0, int.MaxValue); break;
                    case "downloadFolder": downloadFolder = (v ?? "").Trim(); break;
                    case "downloadQuality": downloadQuality = ParseInt(v, downloadQuality, 0, 2); break;
                    case "lyricsSource":
                        if (int.TryParse(v, out n)) { lyricsSource = Math.Max(0, Math.Min(7, n)); LyricsService.Source = lyricsSource; }
                        break;
                    case "lyricsEnabledProviders": LyricsService.SetEnabledCsv(v); break;
                    case "songsOnly":
                        if (bool.TryParse(v, out b)) { songsOnly = b; YouTubeCatalogService.SongsOnly = b; }
                        break;
                    case "recs":
                        if (bool.TryParse(v, out b)) { recsEnabled = b; Taste.Enabled = b; }
                        break;
                    case "pauseListeningHistory":
                        if (bool.TryParse(v, out b)) { pauseListeningHistory = b; Taste.PauseListenHistory = b; }
                        break;
                    case "pauseSearchHistory": pauseSearchHistory = ParseBool(v, pauseSearchHistory); break;
                    case "hideRecentSearches": hideRecentSearches = ParseBool(v, hideRecentSearches); break;
                    case "blockScreenshots": blockScreenshots = ParseBool(v, blockScreenshots); break;
                    case "blockScreenShare": blockScreenShare = ParseBool(v, blockScreenShare); break;
                    case "simplifiedMode": simplifiedMode = ParseBool(v, simplifiedMode); break;
                    case "ytmTwoWaySync": ytmTwoWaySync = ParseBool(v, ytmTwoWaySync); break;
                    case "lastYtmSyncTicks":
                        if (long.TryParse(v, out ticks) && ticks > 0) lastAccountLibrarySyncUtc = new DateTime(ticks, DateTimeKind.Utc);
                        break;
                    case "lastUpdateCheckTicks":
                        if (long.TryParse(v, out ticks) && ticks > 0) lastUpdateCheckUtc = new DateTime(ticks, DateTimeKind.Utc);
                        break;
                    case "paletteIndex": Theme.PaletteIndex = ParseInt(v, Theme.PaletteIndex, 0, Theme.Palettes.Length - 1); break;
                    case "paletteStyle": Theme.PaletteStyle = ParseInt(v, Theme.PaletteStyle, 0, Theme.PaletteStyleNames.Length - 1); break;
                    case "dynamicTheme": Theme.DynamicTheme = ParseBool(v, Theme.DynamicTheme); break;
                    case "lightMode": Theme.LightMode = ParseBool(v, Theme.LightMode); break;
                    case "playerBgStyle":
                        if (int.TryParse(v, out n))
                        {
                            if (n == 3) n = 0; else if (n == 4) n = 2;
                            Theme.PlayerBgStyle = Math.Max(0, Math.Min(2, n));
                        }
                        break;
                    case "sliderStyle":
                        if (int.TryParse(v, out n)) Theme.SliderStyle = (n == 1) ? 1 : 0;
                        break;
                    case "uiEnhancements": Theme.UiEnhancements = ParseBool(v, Theme.UiEnhancements); break;
                    case "lyricsTextPosition": Theme.LyricsTextPosition = ParseInt(v, Theme.LyricsTextPosition, 0, 1); break;
                    case "lyricsTextSize": Theme.LyricsTextSize = ParseInt(v, Theme.LyricsTextSize, 0, 2); break;
                    case "lyricsAnimationStyle": Theme.LyricsAnimationStyle = ParseInt(v, Theme.LyricsAnimationStyle, 0, 1); break;
                    case "lyricsFollowSinger": Theme.LyricsFollowSinger = ParseBool(v, Theme.LyricsFollowSinger); break;
                    case "volumeDockLeft": FloatingVolumeBallForm.DockOnLeft = ParseBool(v, FloatingVolumeBallForm.DockOnLeft); break;
                    case "volumeDockY": FloatingVolumeBallForm.DockYFrac = ParseFloat(v, FloatingVolumeBallForm.DockYFrac, 0f, 1f); break;
                    case "audioDevice": MpvPlayer.AudioDevice = string.IsNullOrEmpty(v) ? "auto" : v.Trim(); break;
                    case "bitPerfectMode": MpvPlayer.BitPerfectMode = ParseBool(v, MpvPlayer.BitPerfectMode); break;
                    case "bitPerfectLockVolume": MpvPlayer.BitPerfectLockVolume = ParseBool(v, MpvPlayer.BitPerfectLockVolume); break;
                    case "replayGainMode": MpvPlayer.ReplayGainMode = ParseInt(v, MpvPlayer.ReplayGainMode, 0, 2); break;
                    case "crossfadeMs": MpvDeck.CrossfadeMs = ParseInt(v, MpvDeck.CrossfadeMs, 0, 12000); break;
                    case "autoPlayRadio": autoPlayRadio = v != "False" && v != "0"; break;
                    case "eqEnabled": MpvPlayer.EqEnabled = ParseBool(v, MpvPlayer.EqEnabled); break;
                    case "eqPreset": MpvPlayer.EqPresetName = v; break;
                    case "eqPreamp": MpvPlayer.EqPreampDb = ParseDouble(v, MpvPlayer.EqPreampDb, -24.0, 12.0); break;
                    case "eqBands":
                        {
                            string[] parts = v.Split(',');
                            for (int bi = 0; bi < Math.Min(10, parts.Length); bi++)
                                MpvPlayer.EqBands[bi] = ParseDouble(parts[bi], MpvPlayer.EqBands[bi], -12.0, 12.0);
                            break;
                        }
                    case "eqBandSpec":
                        {
                            List<MpvPlayer.MetroEqBand> parsed = new List<MpvPlayer.MetroEqBand>();
                            string[] items = v.Split('|');
                            for (int bi = 0; bi < items.Length; bi++)
                            {
                                string[] flds = items[bi].Split(':');
                                if (flds.Length >= 4)
                                {
                                    double fr, gn, qv;
                                    int en;
                                    if (double.TryParse(flds[0], NumberStyles.Any, CultureInfo.InvariantCulture, out fr) &&
                                        double.TryParse(flds[1], NumberStyles.Any, CultureInfo.InvariantCulture, out gn) &&
                                        double.TryParse(flds[2], NumberStyles.Any, CultureInfo.InvariantCulture, out qv) &&
                                        int.TryParse(flds[3], out en))
                                    {
                                        parsed.Add(new MpvPlayer.MetroEqBand(
                                            Math.Max(20.0, Math.Min(20000.0, fr)),
                                            Math.Max(-24.0, Math.Min(24.0, gn)),
                                            Math.Max(0.1, Math.Min(10.0, qv)),
                                            en != 0));
                                    }
                                }
                            }
                            if (parsed.Count > 0) { MpvPlayer.MetroBands = parsed; hasEqBandSpec = true; }
                            break;
                        }
                    case "normalizeAudio": MpvPlayer.NormalizeAudio = ParseBool(v, MpvPlayer.NormalizeAudio); break;
                    case "skipSilence": MpvPlayer.SkipSilence = ParseBool(v, MpvPlayer.SkipSilence); break;
                    case "playbackSpeed": MpvPlayer.PlaybackSpeed = ParseDouble(v, MpvPlayer.PlaybackSpeed, 0.25, 2.0); break;
                    case "pitchSemitones": MpvPlayer.PitchSemitones = ParseDouble(v, MpvPlayer.PitchSemitones, -12.0, 12.0); break;
                    case "karaokeEnabled": MpvPlayer.KaraokeEnabled = ParseBool(v, MpvPlayer.KaraokeEnabled); break;
                    case "karaokeLevel": MpvPlayer.KaraokeLevel = ParseDouble(v, MpvPlayer.KaraokeLevel, 0.0, 1.0); break;
                    case "lyricsRomanization": lyricsRomanization = ParseBool(v, lyricsRomanization); break;
                    case "lyricsOffsetMs": lyricsOffsetMs = ParseInt(v, lyricsOffsetMs, -10000, 10000); break;
                    case "sleepDefaultMinutes": sleepDefaultMinutes = ParseInt(v, sleepDefaultMinutes, 1, 720); break;
                    case "sleepStopAtEndDefault": sleepStopWhenTimerEndsDefault = ParseBool(v, sleepStopWhenTimerEndsDefault); break;
                    case "sleepFadeOutDefault": sleepFadeOutDefault = ParseBool(v, sleepFadeOutDefault); break;
                    case "queueLocked": queueLocked = ParseBool(v, queueLocked); break;
                    case "dislikedTracks": ParsePipeInto(v, dislikedTracks); break;
                    case "blockedArtists": ParsePipeInto(v, blockedArtists); break;
                    case "subscribedArtists": ParsePipeInto(v, subscribedArtists); break;
                    case "pinnedSpeedDial":
                        foreach (string sSrc in v.Split('|'))
                            if (!string.IsNullOrEmpty(sSrc) && pinnedSpeedDial.Add(sSrc))
                                pinnedSpeedDialOrder.Add(sSrc);
                        break;
                    case "lyricsProviderOrder": LyricsService.SetProviderOrderCsv(v); break;
                    case "hiddenHomeItems": ParsePipeInto(v, hiddenHomeItems); break;
                    case "hiddenHomeSections": ParsePipeInto(v, hiddenHomeSections); break;
                    case "translateLyrics": IntegrationsService.TranslateLyricsEnabled = ParseBool(v, IntegrationsService.TranslateLyricsEnabled); break;
                    case "translateLang": if (!string.IsNullOrEmpty(v)) IntegrationsService.TranslateTargetLang = v; break;
                    case "aiTranslateEnabled": IntegrationsService.AiTranslateEnabled = ParseBool(v, IntegrationsService.AiTranslateEnabled); break;
                    case "aiApiUrl": if (!string.IsNullOrEmpty(v)) IntegrationsService.AiApiUrl = v; break;
                    case "aiApiKey": IntegrationsService.OpenRouterApiKey = UnprotectSetting(v, ref migrateSecrets); break;
                    case "aiModel": if (!string.IsNullOrEmpty(v)) IntegrationsService.OpenRouterModel = v; break;
                    case "discordRpc": IntegrationsService.DiscordRpcEnabled = ParseBool(v, IntegrationsService.DiscordRpcEnabled); break;
                    case "lastFmEnabled": IntegrationsService.LastFmEnabled = ParseBool(v, IntegrationsService.LastFmEnabled); break;
                    case "lastFmApiKey": IntegrationsService.LastFmApiKey = UnprotectSetting(v, ref migrateSecrets); break;
                    case "lastFmSecret": IntegrationsService.LastFmSharedSecret = UnprotectSetting(v, ref migrateSecrets); break;
                    case "lastFmSession": IntegrationsService.LastFmSessionKey = UnprotectSetting(v, ref migrateSecrets); break;
                    case "listenTogetherServer": if (!string.IsNullOrEmpty(v)) ListenTogetherService.ServerUrl = v; break;
                    case "listenTogetherUser": if (!string.IsNullOrEmpty(v)) ListenTogetherService.Username = v; break;
                    case "listenTogetherMaxSize": if (int.TryParse(v, out n)) ListenTogetherService.SetMaxRoomSize(n); break;
                    case "listenTogetherAutoApprove": ListenTogetherService.AutoApproveJoinRequests = (v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase)); break;
                    case "listenTogetherBringToFront": ListenTogetherService.BringToFrontOnJoin = (v != "0" && !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)); break;
                    case "listenTogetherVoteEnabled": ListenTogetherService.SongVotingEnabled = (v != "0" && !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)); break;
                    case "listenTogetherVotesRequired": if (int.TryParse(v, out n)) ListenTogetherService.SetVotesRequired(n); break;
                    case "listenTogetherVoteMinUsers": if (int.TryParse(v, out n)) ListenTogetherService.SetVoteMinUsers(n); break;
                    case "listenTogetherBlocked": ListenTogetherService.LoadBlockedUsers(v); break;
                    case "onboardingDone": sawOnboardingKey = true; onboardingDone = ParseBool(v, onboardingDone); break;
                    case "libraryGridView": libraryGridView = v != "0"; break;
                    case "pluginsEnabled": PluginManager.PluginsEnabled = ParseBool(v, PluginManager.PluginsEnabled); break;
                    case "disabledPlugins": PluginManager.LoadDisabledCsv(v); break;
                    case "debugFpsLimit":
                        sawFpsLimitKey = true;
                        if (int.TryParse(v, out n)) debugFpsLimit = (n == 60 || n == 120 || n == 144 || n == 240) ? n : 0;
                        break;
                    case "ecoMode": sawEcoModeKey = true; ecoMode = ParseBool(v, ecoMode); break;
                    case "debugGpuAccel": debugGpuAccel = ParseBool(v, debugGpuAccel); break;
#if METROLIST_DEV
                    default: TryLoadDebugSetting(k, v); break;
#endif
                }
            }
            if (!sawOnboardingKey) onboardingDone = true;
            if (!IntegrationsService.HasAiToken)
            {
                IntegrationsService.AiTranslateEnabled = false;
                IntegrationsService.TranslateLyricsEnabled = false;
            }
            if (!hasEqBandSpec) MpvPlayer.SyncLegacyBandsToMetro();
            if (Environment.ProcessorCount <= 2)
            {
                if (!sawEcoModeKey) ecoMode = true;
                if (!sawFpsLimitKey) debugFpsLimit = 60;
            }
            if (migrateSecrets) SaveSettings();
            Taste.PauseListenHistory = pauseListeningHistory;
            if (IsHandleCreated) ApplyScreenCaptureProtection();
            Theme.ApplyPalette(Theme.PaletteIndex, Theme.LightMode);
        }
        catch { }
    }

    void ApplyThemeLive(bool immediate = false)
    {
        Theme.DefaultAccent = Theme.Palettes[Math.Max(0, Math.Min(Theme.Palettes.Length - 1, Theme.PaletteIndex))].Seed;
        Color seed = (Theme.DynamicTheme && hasArtworkSeed) ? currentArtworkSeed : Theme.DefaultAccent;
        Theme.ApplyScheme(seed, immediate);
        if (IsHandleCreated) Gfx.ApplyWindowChrome(Handle, !Theme.LightMode);
        if (playerView != null) playerView.Tint = seed;
        ApplyThemeColorsToControls();
    }
}
