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
            if (dislikedTracks.Count > 0)
            {
                string[] disArr = new string[dislikedTracks.Count];
                dislikedTracks.CopyTo(disArr);
                l.Add("dislikedTracks=" + string.Join("|", disArr));
            }
            if (blockedArtists.Count > 0)
            {
                string[] blkArr = new string[blockedArtists.Count];
                blockedArtists.CopyTo(blkArr);
                l.Add("blockedArtists=" + string.Join("|", blkArr));
            }
            if (subscribedArtists.Count > 0)
            {
                string[] subArr = new string[subscribedArtists.Count];
                subscribedArtists.CopyTo(subArr);
                l.Add("subscribedArtists=" + string.Join("|", subArr));
            }

            // Metrolist Lyrics Translation & Integrations
            l.Add("lyricsProviderOrder=" + LyricsService.GetProviderOrderCsv());
            if (hiddenHomeItems.Count > 0)
            {
                string[] hhArr = new string[hiddenHomeItems.Count];
                hiddenHomeItems.CopyTo(hhArr);
                l.Add("hiddenHomeItems=" + string.Join("|", hhArr));
            }
            if (hiddenHomeSections.Count > 0)
            {
                string[] hsArr = new string[hiddenHomeSections.Count];
                hiddenHomeSections.CopyTo(hsArr);
                l.Add("hiddenHomeSections=" + string.Join("|", hsArr));
            }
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
                if (k == "folders") { foreach (string p in v.Split('|')) if (p.Length > 0) folders.Add(p); }
                else if (k == "volume") { int n; if (int.TryParse(v, out n)) volume = Math.Max(0, Math.Min(100, n)); }
                else if (k == "shuffle") { bool b; if (bool.TryParse(v, out b)) shuffle = b; }
                else if (k == "repeat") { int n; if (int.TryParse(v, out n)) repeat = Math.Max(0, Math.Min(2, n)); }
                else if (k == "trayClose") { bool b; if (bool.TryParse(v, out b)) trayClose = b; }
                else if (k == "closeAction") { int n; if (int.TryParse(v, out n)) closeAction = Math.Max(0, Math.Min(2, n)); }
                else if (k == "startMinimizedWithWindows") { bool b; if (bool.TryParse(v, out b)) startMinimizedWithWindows = b; }
                else if (k == "winBounds")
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
                            savedWinX = bx;
                            savedWinY = by;
                            savedWinW = bw;
                            savedWinH = bh;
                            hasSavedWinBounds = true;
                        }
                    }
                }
                else if (k == "dynamicIsland") { bool b; if (bool.TryParse(v, out b)) { dynamicIslandEnabled = b; if (!sawIslandModeKey) dynamicIslandMode = b ? 1 : 0; } }
                else if (k == "dynamicIslandMode") { int n; if (int.TryParse(v, out n)) { dynamicIslandMode = Math.Max(0, Math.Min(2, n)); dynamicIslandEnabled = dynamicIslandMode != 0; sawIslandModeKey = true; } }
                else if (k == "dynamicIslandStyle") { int n; if (int.TryParse(v, out n)) dynamicIslandStyle = Math.Max(0, Math.Min(1, n)); }
                else if (k == "dynamicIslandPosX") { float fv; if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) dynamicIslandPosX = Math.Max(0f, Math.Min(1f, fv)); }
                else if (k == "dynamicIslandPosY") { float fv; if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out fv)) dynamicIslandPosY = Math.Max(0f, Math.Min(1f, fv)); }
                else if (k == "dynamicIslandLock") { bool b; if (bool.TryParse(v, out b)) dynamicIslandMouseLock = b; }
                else if (k == "dynamicIslandLyrics") { bool b; if (bool.TryParse(v, out b)) dynamicIslandLyrics = b; }
                else if (k == "smtcEnabled") { bool b; if (bool.TryParse(v, out b)) smtcEnabled = b; }
                else if (k == "listenTogetherEnabled") { bool b; if (bool.TryParse(v, out b)) listenTogetherEnabled = b; }
                else if (k == "lyricsOnline") { bool b; if (bool.TryParse(v, out b)) lyricsOnline = b; }
                else if (k == "cacheEnabled") { bool b; if (bool.TryParse(v, out b)) cacheEnabled = b; }
                else if (k == "cacheMB") { int n; if (int.TryParse(v, out n)) cacheLimitMB = Math.Max(0, n); }
                else if (k == "downloadFolder") { downloadFolder = (v ?? "").Trim(); }
                else if (k == "downloadQuality") { int n; if (int.TryParse(v, out n)) downloadQuality = Math.Max(0, Math.Min(2, n)); }
                else if (k == "lyricsSource") { int n; if (int.TryParse(v, out n)) { lyricsSource = Math.Max(0, Math.Min(7, n)); LyricsService.Source = lyricsSource; } }
                else if (k == "lyricsEnabledProviders") { LyricsService.SetEnabledCsv(v); }
                else if (k == "songsOnly") { bool b; if (bool.TryParse(v, out b)) { songsOnly = b; YouTubeCatalogService.SongsOnly = b; } }
                else if (k == "recs") { bool b; if (bool.TryParse(v, out b)) { recsEnabled = b; Taste.Enabled = b; } }
                else if (k == "pauseListeningHistory") { bool b; if (bool.TryParse(v, out b)) { pauseListeningHistory = b; Taste.PauseListenHistory = b; } }
                else if (k == "pauseSearchHistory") { bool b; if (bool.TryParse(v, out b)) pauseSearchHistory = b; }
                else if (k == "hideRecentSearches") { bool b; if (bool.TryParse(v, out b)) hideRecentSearches = b; }
                else if (k == "blockScreenshots") { bool b; if (bool.TryParse(v, out b)) blockScreenshots = b; }
                else if (k == "blockScreenShare") { bool b; if (bool.TryParse(v, out b)) blockScreenShare = b; }
                else if (k == "simplifiedMode") { bool b; if (bool.TryParse(v, out b)) simplifiedMode = b; }
                else if (k == "ytmTwoWaySync") { bool b; if (bool.TryParse(v, out b)) ytmTwoWaySync = b; }
                else if (k == "lastYtmSyncTicks") { long ticks; if (long.TryParse(v, out ticks) && ticks > 0) lastAccountLibrarySyncUtc = new DateTime(ticks, DateTimeKind.Utc); }
                else if (k == "lastUpdateCheckTicks") { long ticks; if (long.TryParse(v, out ticks) && ticks > 0) lastUpdateCheckUtc = new DateTime(ticks, DateTimeKind.Utc); }
                else if (k == "paletteIndex") { int n; if (int.TryParse(v, out n)) Theme.PaletteIndex = Math.Max(0, Math.Min(Theme.Palettes.Length - 1, n)); }
                else if (k == "paletteStyle") { int n; if (int.TryParse(v, out n)) Theme.PaletteStyle = Math.Max(0, Math.Min(Theme.PaletteStyleNames.Length - 1, n)); }
                else if (k == "dynamicTheme") { bool b; if (bool.TryParse(v, out b)) Theme.DynamicTheme = b; }
                else if (k == "lightMode") { bool b; if (bool.TryParse(v, out b)) Theme.LightMode = b; }
                else if (k == "playerBgStyle") { int n; if (int.TryParse(v, out n)) { if (n == 3) n = 0; else if (n == 4) n = 2; Theme.PlayerBgStyle = Math.Max(0, Math.Min(2, n)); } }
                else if (k == "sliderStyle") { int n; if (int.TryParse(v, out n)) Theme.SliderStyle = (n == 1) ? 1 : 0; }
                else if (k == "uiEnhancements") { bool b; if (bool.TryParse(v, out b)) Theme.UiEnhancements = b; }
                else if (k == "lyricsTextPosition") { int n; if (int.TryParse(v, out n)) Theme.LyricsTextPosition = Math.Max(0, Math.Min(1, n)); }
                else if (k == "lyricsTextSize") { int n; if (int.TryParse(v, out n)) Theme.LyricsTextSize = Math.Max(0, Math.Min(2, n)); }
                else if (k == "lyricsAnimationStyle") { int n; if (int.TryParse(v, out n)) Theme.LyricsAnimationStyle = Math.Max(0, Math.Min(1, n)); }
                else if (k == "lyricsFollowSinger") { bool b; if (bool.TryParse(v, out b)) Theme.LyricsFollowSinger = b; }
                else if (k == "volumeDockLeft") { bool b; if (bool.TryParse(v, out b)) FloatingVolumeBallForm.DockOnLeft = b; }
                else if (k == "volumeDockY") { float dockY; if (float.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out dockY)) FloatingVolumeBallForm.DockYFrac = Math.Max(0.0f, Math.Min(1.0f, dockY)); }
                else if (k == "audioDevice") { MpvPlayer.AudioDevice = string.IsNullOrEmpty(v) ? "auto" : v.Trim(); }
                else if (k == "bitPerfectMode") { bool b; if (bool.TryParse(v, out b)) MpvPlayer.BitPerfectMode = b; }
                else if (k == "bitPerfectLockVolume") { bool b; if (bool.TryParse(v, out b)) MpvPlayer.BitPerfectLockVolume = b; }
                else if (k == "replayGainMode") { int n; if (int.TryParse(v, out n)) MpvPlayer.ReplayGainMode = Math.Max(0, Math.Min(2, n)); }
                else if (k == "crossfadeMs") { int n; if (int.TryParse(v, out n)) MpvDeck.CrossfadeMs = Math.Max(0, Math.Min(12000, n)); }
                else if (k == "autoPlayRadio") autoPlayRadio = v != "False" && v != "0";
                else if (k == "eqEnabled") { bool b; if (bool.TryParse(v, out b)) MpvPlayer.EqEnabled = b; }
                else if (k == "eqPreset") { MpvPlayer.EqPresetName = v; }
                else if (k == "eqPreamp") { double d; if (double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out d)) MpvPlayer.EqPreampDb = Math.Max(-24.0, Math.Min(12.0, d)); }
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
                else if (k == "eqBandSpec")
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
                }
                else if (k == "normalizeAudio") { bool b; if (bool.TryParse(v, out b)) MpvPlayer.NormalizeAudio = b; }
                else if (k == "skipSilence") { bool b; if (bool.TryParse(v, out b)) MpvPlayer.SkipSilence = b; }
                else if (k == "playbackSpeed") { double d; if (double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out d)) MpvPlayer.PlaybackSpeed = Math.Max(0.25, Math.Min(2.0, d)); }
                else if (k == "pitchSemitones") { double p; if (double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out p)) MpvPlayer.PitchSemitones = Math.Max(-12.0, Math.Min(12.0, p)); }
                else if (k == "karaokeEnabled") { bool b; if (bool.TryParse(v, out b)) MpvPlayer.KaraokeEnabled = b; }
                else if (k == "karaokeLevel") { double kl; if (double.TryParse(v, NumberStyles.Any, CultureInfo.InvariantCulture, out kl)) MpvPlayer.KaraokeLevel = Math.Max(0.0, Math.Min(1.0, kl)); }
                else if (k == "lyricsRomanization") { bool b; if (bool.TryParse(v, out b)) lyricsRomanization = b; }
                else if (k == "lyricsOffsetMs") { int n; if (int.TryParse(v, out n)) lyricsOffsetMs = Math.Max(-10000, Math.Min(10000, n)); }
                else if (k == "sleepDefaultMinutes") { int n; if (int.TryParse(v, out n)) sleepDefaultMinutes = Math.Max(1, Math.Min(720, n)); }
                else if (k == "sleepStopAtEndDefault") { bool b; if (bool.TryParse(v, out b)) sleepStopWhenTimerEndsDefault = b; }
                else if (k == "sleepFadeOutDefault") { bool b; if (bool.TryParse(v, out b)) sleepFadeOutDefault = b; }
                else if (k == "queueLocked") { bool b; if (bool.TryParse(v, out b)) queueLocked = b; }
                else if (k == "dislikedTracks") { foreach (string id in v.Split('|')) if (!string.IsNullOrEmpty(id)) dislikedTracks.Add(id); }
                else if (k == "blockedArtists") { foreach (string a in v.Split('|')) if (!string.IsNullOrEmpty(a)) blockedArtists.Add(a); }
                else if (k == "subscribedArtists") { foreach (string a in v.Split('|')) if (!string.IsNullOrEmpty(a)) subscribedArtists.Add(a); }
                else if (k == "pinnedSpeedDial")
                {
                    foreach (string sSrc in v.Split('|'))
                        if (!string.IsNullOrEmpty(sSrc) && pinnedSpeedDial.Add(sSrc))
                            pinnedSpeedDialOrder.Add(sSrc);
                }
                else if (k == "lyricsProviderOrder") { LyricsService.SetProviderOrderCsv(v); }
                else if (k == "hiddenHomeItems") { foreach (string hk in v.Split('|')) if (!string.IsNullOrEmpty(hk)) hiddenHomeItems.Add(hk); }
                else if (k == "hiddenHomeSections") { foreach (string hs in v.Split('|')) if (!string.IsNullOrEmpty(hs)) hiddenHomeSections.Add(hs); }
                else if (k == "translateLyrics") { bool b; if (bool.TryParse(v, out b)) IntegrationsService.TranslateLyricsEnabled = b; }
                else if (k == "translateLang") { if (!string.IsNullOrEmpty(v)) IntegrationsService.TranslateTargetLang = v; }
                else if (k == "aiTranslateEnabled") { bool b; if (bool.TryParse(v, out b)) IntegrationsService.AiTranslateEnabled = b; }
                else if (k == "aiApiUrl") { if (!string.IsNullOrEmpty(v)) IntegrationsService.AiApiUrl = v; }
                else if (k == "aiApiKey") { if (!string.IsNullOrEmpty(v) && !SecurityHelpers.IsProtected(v)) migrateSecrets = true; IntegrationsService.OpenRouterApiKey = SecurityHelpers.UnprotectString(v); }
                else if (k == "aiModel") { if (!string.IsNullOrEmpty(v)) IntegrationsService.OpenRouterModel = v; }
                else if (k == "discordRpc") { bool b; if (bool.TryParse(v, out b)) IntegrationsService.DiscordRpcEnabled = b; }
                else if (k == "lastFmEnabled") { bool b; if (bool.TryParse(v, out b)) IntegrationsService.LastFmEnabled = b; }
                else if (k == "lastFmApiKey") { if (!string.IsNullOrEmpty(v) && !SecurityHelpers.IsProtected(v)) migrateSecrets = true; IntegrationsService.LastFmApiKey = SecurityHelpers.UnprotectString(v); }
                else if (k == "lastFmSecret") { if (!string.IsNullOrEmpty(v) && !SecurityHelpers.IsProtected(v)) migrateSecrets = true; IntegrationsService.LastFmSharedSecret = SecurityHelpers.UnprotectString(v); }
                else if (k == "lastFmSession") { if (!string.IsNullOrEmpty(v) && !SecurityHelpers.IsProtected(v)) migrateSecrets = true; IntegrationsService.LastFmSessionKey = SecurityHelpers.UnprotectString(v); }
                else if (k == "listenTogetherServer") { if (!string.IsNullOrEmpty(v)) ListenTogetherService.ServerUrl = v; }
                else if (k == "listenTogetherUser") { if (!string.IsNullOrEmpty(v)) ListenTogetherService.Username = v; }
                else if (k == "listenTogetherMaxSize") { int msz; if (int.TryParse(v, out msz)) ListenTogetherService.SetMaxRoomSize(msz); }
                else if (k == "listenTogetherAutoApprove") { ListenTogetherService.AutoApproveJoinRequests = (v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase)); }
                else if (k == "listenTogetherBringToFront") { ListenTogetherService.BringToFrontOnJoin = (v != "0" && !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)); }
                else if (k == "listenTogetherVoteEnabled") { ListenTogetherService.SongVotingEnabled = (v != "0" && !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)); }
                else if (k == "listenTogetherVotesRequired") { int vr; if (int.TryParse(v, out vr)) ListenTogetherService.SetVotesRequired(vr); }
                else if (k == "listenTogetherVoteMinUsers") { int vmu; if (int.TryParse(v, out vmu)) ListenTogetherService.SetVoteMinUsers(vmu); }
                else if (k == "listenTogetherBlocked") { ListenTogetherService.LoadBlockedUsers(v); }
                else if (k == "onboardingDone") { sawOnboardingKey = true; bool b; if (bool.TryParse(v, out b)) onboardingDone = b; }
                else if (k == "libraryGridView") { libraryGridView = v != "0"; }
                else if (k == "pluginsEnabled") { bool b; if (bool.TryParse(v, out b)) PluginManager.PluginsEnabled = b; }
                else if (k == "disabledPlugins") { PluginManager.LoadDisabledCsv(v); }
#if METROLIST_DEV
                else if (TryLoadDebugSetting(k, v)) { }
#endif
                else if (k == "debugFpsLimit") { sawFpsLimitKey = true; int n; if (int.TryParse(v, out n)) debugFpsLimit = (n == 60 || n == 120 || n == 144 || n == 240) ? n : 0; }
                else if (k == "ecoMode") { sawEcoModeKey = true; bool b; if (bool.TryParse(v, out b)) ecoMode = b; }
                else if (k == "debugGpuAccel") { bool b; if (bool.TryParse(v, out b)) debugGpuAccel = b; }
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
