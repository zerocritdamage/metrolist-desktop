using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    List<SItem> BuildSettingsItemsFor(SettingsSub targetSub)
    {
        List<SItem> l = new List<SItem>();
        bool hasDll = MpvPlayer.HasDll();

        if (targetSub == SettingsSub.Root)
        {
            l.Add(SecItem("Interface"));
            l.Add(NavItem("palette", "Appearance", "Theme, dynamic colors, player & display scale", SettingsSub.Appearance));

            l.Add(SecItem("Player & Content"));
            l.Add(NavItem("play", "Player and audio", "Output device, bit-perfect, ReplayGain, EQ, crossfade & timer", SettingsSub.PlayerAudio));
            l.Add(NavItem("language", "Content", "Simplified mode, Home sections, sync & recommendations", SettingsSub.Content));
            l.Add(NavItem("translate", "Lyrics and translation", "Lyrics providers, layout, animation & translation", SettingsSub.Lyrics));

            l.Add(SecItem("Integrations & Desktop"));
            l.Add(NavItem("tune", "Integrations & Dynamic Island", "Discord RPC, Last.fm, Listen Together, Dynamic Island & tray", SettingsSub.IslandTray));
            l.Add(NavItem("discover_tune", "Plugins", "External search providers & custom extensions", SettingsSub.Plugins));

            l.Add(SecItem("Privacy & Storage"));
            l.Add(NavItem("security", "Privacy", "Listening & search history, screenshot & screen share protection", SettingsSub.Privacy));
            l.Add(NavItem("storage", "Storage & data", "Downloads, disk caches, history & app data reset", SettingsSub.Storage));
            l.Add(NavItem("backup", "Backup & import", "Back up, restore & import playlists", SettingsSub.Backup));

            l.Add(SecItem("System"));
            l.Add(NavItem("info", "About", "App info, version, license & updates", SettingsSub.About));
#if METROLIST_DEV
            l.Add(NavItem("tune", "Debug", "Categorized profiler, toast harness, audio lab, M3 gallery & diagnostics", SettingsSub.Debug));
#endif
            return l;
        }

        if (targetSub == SettingsSub.Appearance)
        {
            l.Add(SecItem("Theme & Colors"));
            string[] themeModes = { "Dark", "Light" };
            int curThemeMode = Theme.LightMode ? 1 : 0;
            l.Add(ChoiceItem("contrast", "Theme mode", themeModes, null, curThemeMode,
                delegate(int k)
                {
                    Theme.LightMode = k == 1;
                    ApplyThemeLive(true);
                    SaveSettings();
                    RefreshSettings();
                }));
            l.Add(SwItem("tune", "Colors from song artwork",
                "Override app colors with the current song artwork when available", Theme.DynamicTheme,
                delegate(bool v) { Theme.DynamicTheme = v; ApplyThemeLive(true); SaveSettings(); RefreshSettings(); }));

            Color activeSeed = (Theme.DynamicTheme && hasArtworkSeed)
                ? currentArtworkSeed
                : Theme.Palettes[Math.Max(0, Math.Min(Theme.Palettes.Length - 1, Theme.PaletteIndex))].Seed;
            Color[] styleSwatches = new Color[Theme.PaletteStyleNames.Length];
            for (int i = 0; i < Theme.PaletteStyleNames.Length; i++)
                styleSwatches[i] = Theme.GetStylePreviewColor(i, activeSeed);
            l.Add(ChoiceItem("palette", "Palette style", Theme.PaletteStyleNames, styleSwatches, Theme.PaletteStyle,
                delegate(int k) { Theme.PaletteStyle = k; ApplyThemeLive(true); SaveSettings(); RefreshSettings(); }));

            if (!Theme.DynamicTheme)
            {
                string[] palNames = new string[Theme.Palettes.Length];
                Color[] palSwatches = new Color[Theme.Palettes.Length];
                for (int i = 0; i < Theme.Palettes.Length; i++)
                {
                    palNames[i] = Theme.Palettes[i].Name;
                    palSwatches[i] = Theme.Palettes[i].Seed;
                }
                l.Add(ChoiceItem("palette", "Theme color", palNames, palSwatches, Theme.PaletteIndex,
                    delegate(int k) { Theme.PaletteIndex = k; ApplyThemeLive(true); SaveSettings(); RefreshSettings(); }));
            }

            l.Add(SecItem("Player & Expressive UI"));
            string[] bgNames = { "Default", "Blur artwork", "Gradient" };
            l.Add(ChoiceItem("music_note", "Player background", bgNames, null, Math.Max(0, Math.Min(2, Theme.PlayerBgStyle)),
                delegate(int k) { Theme.PlayerBgStyle = k; ApplyThemeLive(true); SaveSettings(); RefreshSettings(); }));

            string[] sliderNames = { "Default", "Wavy" };
            l.Add(ChoiceItem("sliders", "Slider style", sliderNames, null, Math.Max(0, Math.Min(1, Theme.SliderStyle)),
                delegate(int k) { Theme.SliderStyle = k; if (playerView != null) playerView.Invalidate(); if (bar != null) bar.Invalidate(); SaveSettings(); RefreshSettings(); }));

            l.Add(SwItem("palette", "UI enhancements",
                "Rotating Cookie9Sided artwork and expressive motion feedback", Theme.UiEnhancements,
                delegate(bool v) { Theme.UiEnhancements = v; if (bar != null) bar.Invalidate(); if (playerView != null) playerView.Invalidate(); SaveSettings(); }));

            l.Add(SecItem("Performance & Power"));
            l.Add(SwItem("tune", "Eco / Power saver",
                "Limit animation frame rate (60Hz burst / 30Hz playback) and disable spin-wait to save CPU/GPU & battery", ecoMode,
                delegate(bool on)
                {
                    ecoMode = on;
                    Anim.SetEcoMode(on);
#if METROLIST_DEV
                    RefreshFpsHud();
#endif
                    SaveSettings();
                    RefreshSettings();
                }));
            string gpuSub = !debugGpuAccel
                ? "Disabled - using CPU GDI+ rendering (recommended while gaming)"
                : (Direct2DPresenter.IsInContentionBackoff
                    ? "Auto-paused on CPU fallback due to heavy GPU load (e.g. a 3D game)"
                    : ("Direct2D GPU presenter (" + Direct2DEngine.StatusText + ")"));
            l.Add(SwItem("tune", "Hardware acceleration (GPU)", gpuSub, debugGpuAccel,
                delegate(bool on) { SetGpuAcceleration(on); }));

            l.Add(SecItem("Window & Display Scale"));
            int[] scaleVals = { 0, 85, 100, 115, 125, 150, 175, 200 };
            int autoPct = (int)Math.Round(Dimensions.SystemDpiScale * 100f);
            int curEffPct = (int)Math.Round(Dimensions.EffectiveDisplayScale * 100f);
            string[] scaleNames = { "Auto (" + autoPct + "%)", "85%", "100%", "115%", "125%", "150%", "175%", "200%" };
            int curScale = Dimensions.UserScalePercent;
            int selScaleIdx = Array.IndexOf(scaleVals, curScale);
            if (selScaleIdx < 0)
            {
                selScaleIdx = 0;
                scaleNames[0] = "Custom (" + curEffPct + "%)";
            }
            l.Add(ChoiceItem("tune", "App scale", scaleNames, null, selScaleIdx,
                delegate(int k)
                {
                    int chosen = scaleVals[Math.Max(0, Math.Min(scaleVals.Length - 1, k))];
                    ApplyUniformScalePercent(chosen);
                    RefreshSettings();
                }));
            l.Add(BtnItem("list", "Reset window size",
                "Restore Auto DPI scale & default size (drag bottom-right corner to scale)", "Reset",
                delegate { ResetWindowSize(); RefreshSettings(); }, false));
            return l;
        }

        if (targetSub == SettingsSub.PlayerAudio)
        {
            bool bp = MpvPlayer.BitPerfectMode;
            List<MpvPlayer.AudioOutputDevice> devs = mpvEngine != null
                ? mpvEngine.GetAudioDevices()
                : new List<MpvPlayer.AudioOutputDevice> { new MpvPlayer.AudioOutputDevice { Name = "auto", Description = "System default (Auto)" } };
            string[] devNames = new string[devs.Count];
            string[] devIds = new string[devs.Count];
            int selDev = 0;
            string curDevId = string.IsNullOrEmpty(MpvPlayer.AudioDevice) ? "auto" : MpvPlayer.AudioDevice;
            for (int di = 0; di < devs.Count; di++)
            {
                devIds[di] = devs[di].Name ?? "auto";
                devNames[di] = devs[di].Description ?? devIds[di];
                if (string.Equals(devIds[di], curDevId, StringComparison.OrdinalIgnoreCase))
                    selDev = di;
            }

            l.Add(SecItem("Audio Output & Bit-Perfect"));
            SItem devItem = ChoiceItem("volume_up", "Audio Output Device", devNames, null, selDev,
                delegate(int k)
                {
                    if (k >= 0 && k < devIds.Length)
                    {
                        MpvPlayer.AudioDevice = devIds[k];
                        AudioEndpointVolume.InvalidateCache();
                        if (mpvEngine != null) mpvEngine.ApplyAudioOutput();
                        SyncPhysicalVolumeFromEndpoint(true);
                        SyncPlayerViewState();
                        SaveSettings();
                        RefreshSettings();
                    }
                });
            devItem.Sub = "Route playback to a specific DAC, headset, or speaker";
            l.Add(devItem);

            l.Add(SwItem("graphic_eq", "Bit-Perfect Mode (WASAPI Exclusive)",
                "Bypass Windows mixer & digital DSP (disables EQ, ReplayGain, speed/pitch, karaoke, normalization, skip silence & crossfade)",
                bp,
                delegate(bool v)
                {
                    MpvPlayer.BitPerfectMode = v;
                    if (v && equalizerSheet != null && equalizerSheet.Visible)
                        equalizerSheet.CloseOverlay();
                    if (mpvEngine != null) mpvEngine.ApplyAudioOutput();
                    SyncPhysicalVolumeFromEndpoint(true);
                    SyncPlayerViewState();
                    SaveSettings();
                    RefreshSettings();
                }));

            SItem lockVolItem = SwItem("volume_up", "Lock app volume at 100% (True Bit-Perfect)",
                bp ? (MpvPlayer.BitPerfectLockVolume
                        ? "Pure untouched PCM bits \u00B7 in-app volume automatically controls physical device hardware volume"
                        : "Software app volume active while still bypassing Windows mixer & DSP")
                   : "Available when Bit-Perfect Mode is turned on",
                MpvPlayer.BitPerfectLockVolume,
                delegate(bool v)
                {
                    MpvPlayer.BitPerfectLockVolume = v;
                    if (mpvEngine != null) mpvEngine.ApplyAudioOutput();
                    SyncPhysicalVolumeFromEndpoint(true);
                    SyncPlayerViewState();
                    SaveSettings();
                    RefreshSettings();
                });
            lockVolItem.Disabled = !bp;
            l.Add(lockVolItem);

            string outSummary = mpvEngine != null ? mpvEngine.GetAudioOutputSummary() : (bp ? "Standby \u00B7 WASAPI Exclusive" : "Standby \u00B7 WASAPI Shared");
            l.Add(StatItem("info", "Active Audio Output",
                bp ? (MpvPlayer.BitPerfectLockVolume
                        ? "Direct exclusive DAC path \u00B7 physical hardware volume active"
                        : "Direct exclusive DAC path \u00B7 DSP bypassed, software volume active")
                   : "Windows mixer shared path \u00B7 DSP enabled",
                outSummary, false, bp));

            string[] rgNames = { "Off", "Track", "Album" };
            SItem rgItem = ChoiceItem("tune", "ReplayGain", rgNames, null, Math.Max(0, Math.Min(2, MpvPlayer.ReplayGainMode)),
                delegate(int k)
                {
                    MpvPlayer.ReplayGainMode = k;
                    if (mpvEngine != null) mpvEngine.ApplyAudioOutput();
                    SaveSettings();
                    RefreshSettings();
                });
            rgItem.Sub = bp ? "Bypassed while Bit-Perfect Mode is on" : "Balance perceived loudness from embedded ReplayGain tags";
            rgItem.Disabled = bp;
            l.Add(rgItem);

            l.Add(SecItem("Audio DSP"));
            SItem eqItem = BtnItem("equalizer", "MetroEQ (Parametric Equalizer)",
                bp ? "Disabled while Bit-Perfect Mode is on" : (MpvPlayer.EqEnabled ? "Preset: " + MpvPlayer.EqPresetName : "10-band curve, Q factor, preamp & presets"),
                bp ? "Disabled" : (MpvPlayer.EqEnabled ? "Active" : "Open"),
                delegate { OpenEqualizerDialog(); RefreshSettings(); }, false);
            eqItem.Disabled = bp;
            l.Add(eqItem);

            SItem spdItem = BtnItem("speed", "Playback Speed & Pitch",
                bp ? "Disabled while Bit-Perfect Mode is on" : "Tempo (0.25x-2.00x) and pitch (-12.00 to +12.00 semitones)",
                bp ? "Disabled" : (MpvPlayer.PlaybackSpeed.ToString("0.00") + "x / " + (MpvPlayer.PitchSemitones > 0.005 ? "+" : "") + MpvPlayer.PitchSemitones.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " st"),
                delegate { OpenTempoPitchDialog(); RefreshSettings(); }, false);
            spdItem.Disabled = bp;
            l.Add(spdItem);

            SItem karItem = SwItem("mic", "Karaoke Mode (Vocal Reducer)",
                bp ? "Bypassed while Bit-Perfect Mode is on" : "Dampen center vocals while preserving bass and stereo instruments",
                MpvPlayer.KaraokeEnabled,
                delegate(bool v)
                {
                    MpvPlayer.KaraokeEnabled = v;
                    if (v && MpvPlayer.KaraokeLevel <= 0.005) MpvPlayer.KaraokeLevel = 0.85;
                    if (mpvEngine != null) mpvEngine.RefreshDsp();
                    SaveSettings();
                });
            karItem.Disabled = bp;
            l.Add(karItem);

            SItem normItem = SwItem("graphic_eq", "Audio Normalization",
                bp ? "Bypassed while Bit-Perfect Mode is on" : "Normalize loudness across tracks using dynaudnorm",
                MpvPlayer.NormalizeAudio,
                delegate(bool v) { MpvPlayer.NormalizeAudio = v; if (mpvEngine != null) mpvEngine.RefreshDsp(); SaveSettings(); });
            normItem.Disabled = bp;
            l.Add(normItem);

            SItem skipItem = SwItem("skip_next", "Skip Silence",
                bp ? "Bypassed while Bit-Perfect Mode is on" : "Automatically skip silent passages in audio",
                MpvPlayer.SkipSilence,
                delegate(bool v) { MpvPlayer.SkipSilence = v; if (mpvEngine != null) mpvEngine.RefreshDsp(); SaveSettings(); });
            skipItem.Disabled = bp;
            l.Add(skipItem);

            l.Add(SecItem("Playback & Timer"));
            l.Add(SwItem("radio", "Autoplay / Smart Radio", "Automatically queue related songs when the queue ends",
                autoPlayRadio, SetAutoplayEnabledFromUi));
            int[] xfadeVals = { 0, 700, 2000, 5000, 8000, 12000 };
            string[] xfadeNames = { "Off", "0.7 seconds", "2 seconds", "5 seconds", "8 seconds", "12 seconds" };
            int selXfade = Math.Max(0, Array.IndexOf(xfadeVals, MpvDeck.CrossfadeMs));
            SItem xfadeItem = ChoiceItem("sliders", "Crossfade Duration", xfadeNames, null, selXfade,
                delegate(int k) { MpvDeck.CrossfadeMs = xfadeVals[k]; SaveSettings(); RefreshSettings(); });
            if (bp)
            {
                xfadeItem.Sub = "Disabled while Bit-Perfect Mode is on";
                xfadeItem.Disabled = true;
            }
            l.Add(xfadeItem);
            l.Add(BtnItem("bedtime", "Sleep Timer", "Pause playback after a countdown or end of track",
                sleepStopAtTrackEnd ? "End of Track" : (sleepTimerUntil > DateTime.Now ? "Active" : "Set Timer"),
                delegate { OpenSleepTimerDialog(); RefreshSettings(); }, false));
            return l;
        }

        if (targetSub == SettingsSub.Content)
        {
            l.Add(SecItem("Home Mode"));
            l.Add(SwItem("speed", "Simplified mode",
                "Low-bandwidth classic player: disables online Home feeds, lyrics & images while keeping text-only Search and playback",
                simplifiedMode, delegate(bool v) { ApplySimplifiedMode(v, true); }));

            l.Add(SecItem("Home Sections"));
            bool playlistsOnly = IsHomePlaylistsOnly();
            SItem presetItem = BtnItem("visibility_off", "Quick preset",
                playlistsOnly ? "Showing your playlists only on Home" : "Hide all discovery shelves and keep only your playlists",
                playlistsOnly ? "Show all" : "Playlists only",
                delegate
                {
                    if (IsHomePlaylistsOnly())
                    {
                        hiddenHomeSections.Clear();
                    }
                    else
                    {
                        hiddenHomeSections.Remove("playlists");
                        for (int k = 0; k < NonPlaylistHomeSectionKeys.Length; k++)
                            hiddenHomeSections.Add(NonPlaylistHomeSectionKeys[k]);
                    }
                    InvalidateHomeRowsCache();
                    SaveSettings();
                    RefreshSettings();
                    if (view == ViewKind.Home) RefreshList(true);
                }, false);
            presetItem.Disabled = simplifiedMode;
            l.Add(presetItem);

            Action<string, string, string, string, bool> addSecToggle = delegate(string icon, string title, string sub, string key, bool allowInSimplified)
            {
                string capKey = key;
                SItem sw = SwItem(icon, title, sub, !IsHomeSectionHidden(capKey),
                    delegate(bool v) { SetHomeSectionVisible(capKey, v); });
                sw.Disabled = simplifiedMode && !allowInSimplified;
                l.Add(sw);
            };
            addSecToggle("queue_music", "Your playlists", "Show your playlists on Home", "playlists", true);
            addSecToggle("tune", "Mood filter chips", "Energize, Workout, Relax & mood chips at the top", "chips", false);
            addSecToggle("speed", "Speed dial", "3x3 quick-access Speed dial grid", "speed_dial", false);
            addSecToggle("history", "Keep listening", "Recently played artists and songs carousel", "keep_listening", false);
            addSecToggle("music_note", "Quick picks", "Quick picks 4-row track grid", "quick_picks", false);
            addSecToggle("history", "Forgotten favorites", "Older favorites from your listening history", "forgotten_favorites", false);
            addSecToggle("radio", "Similar to artists", "Artist-based recommendation shelves", "similar_artists", false);
            addSecToggle("discover_tune", "Personalized YouTube Music shelves", "Listen again, Mixed for you & YouTube Music carousels", "ytm_shelves", false);
            addSecToggle("trending_up", "Community, Trending & Charts", "Trending tracks, charts and community playlists", "community_charts", false);
            addSecToggle("palette", "Moods & genres", "Moods & genres browse grid", "moods_genres", false);

            l.Add(SecItem("YouTube Music Account"));
            bool signedIn = BrowserSessionService.IsAuthenticated;
            l.Add(SwItem("sync", "Sync changes to YouTube Music",
                "Write likes, subscriptions, and synced playlist edits back to your YouTube account", ytmTwoWaySync,
                delegate(bool v) { ytmTwoWaySync = v; SaveSettings(); RefreshSettings(); }));
            string syncSub = signedIn
                ? ("Last synced: " + FormatLastSyncedText() + " · Liked songs, playlists, albums, podcasts & artists")
                : "Sign in with a YouTube Music account to sync library items";
            string syncVal = !signedIn ? "Signed out" : (accountLibrarySyncing ? "Syncing..." : "Sync now");
            l.Add(BtnItem("sync", "Sync YouTube Music library", syncSub, syncVal,
                delegate { SyncAccountLibrary(true, true); RefreshSettings(); }, false));

            l.Add(SecItem("Recommendations"));
            l.Add(SwItem("discover_tune", "Personalized recommendations",
                "Curate Home Quick Picks and recommendations from your listening history", recsEnabled,
                delegate(bool v) { recsEnabled = v; Taste.Enabled = v; if (!v) { recTracks = new List<Track>(); } InvalidateHomeRowsCache(); SaveSettings(); }));
            l.Add(BtnItem("block", "Hidden Home items",
                hiddenHomeItems.Count == 0 ? "No hidden Home items" : (hiddenHomeItems.Count + (hiddenHomeItems.Count == 1 ? " item hidden" : " items hidden")),
                hiddenHomeItems.Count == 0 ? "None" : "Restore all",
                delegate
                {
                    if (hiddenHomeItems.Count > 0)
                    {
                        hiddenHomeItems.Clear();
                        InvalidateHomeRowsCache();
                        SaveSettings();
                        RefreshSettings();
                    }
                }, false));
            return l;
        }

        if (targetSub == SettingsSub.Lyrics)
        {
            l.Add(SecItem("Lyrics"));
            l.Add(LyricsPreviewItem());
            l.Add(SwItem("lyrics", "Fetch Lyrics Online", "Automatically fetch synced LRC / TTML lyrics", lyricsOnline,
                delegate(bool v) { lyricsOnline = v; lyricsFor = null; SaveSettings(); }));
            string[] lyrAlignNames = { "Left", "Center" };
            l.Add(ChoiceItem("lyrics", "Lyrics text position", lyrAlignNames, null, Math.Max(0, Math.Min(1, Theme.LyricsTextPosition)),
                delegate(int k) { Theme.LyricsTextPosition = k; if (playerView != null) { playerView.RomUpdated(); } SaveSettings(); RefreshSettings(); }));
            string[] lyrSizeNames = { "Small", "Medium", "Large" };
            l.Add(ChoiceItem("lyrics", "Lyrics text size", lyrSizeNames, null, Math.Max(0, Math.Min(2, Theme.LyricsTextSize)),
                delegate(int k) { Theme.LyricsTextSize = k; if (playerView != null) { playerView.RomUpdated(); } SaveSettings(); RefreshSettings(); }));
            l.Add(ChoiceItem("palette", "Lyrics animation style", Theme.LyricsAnimationStyleNames, null, Math.Max(0, Math.Min(Theme.LyricsAnimationStyleNames.Length - 1, Theme.LyricsAnimationStyle)),
                delegate(int k) { Theme.LyricsAnimationStyle = k; if (playerView != null) playerView.Invalidate(); SaveSettings(); RefreshSettings(); }));
            l.Add(SwItem("group_outlined", "Follow singer", "Align multi-singer and duet lyrics by active vocalist (left / right / center)", Theme.LyricsFollowSinger,
                delegate(bool v) { Theme.LyricsFollowSinger = v; if (playerView != null) playerView.RomUpdated(); SaveSettings(); }));
            l.Add(SecItem("Lyrics Providers"));
            l.Add(SwItem("lyrics", "BetterLyrics", "Word-synced TTML with singer roles, background vocals, and transliterations", LyricsService.EnableBetterLyrics,
                delegate(bool v) { LyricsService.EnableBetterLyrics = v; lyricsSource = 0; LyricsService.Source = 0; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "SimpMusic", "YouTube ID synced and syllable-level lyrics", LyricsService.EnableSimpMusic,
                delegate(bool v) { LyricsService.EnableSimpMusic = v; lyricsSource = 0; LyricsService.Source = 0; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "Paxsenix", "Searches Apple Music for word-synced lyrics and background vocals", LyricsService.EnablePaxsenix,
                delegate(bool v) { LyricsService.EnablePaxsenix = v; lyricsSource = 0; LyricsService.Source = 0; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "lrc.red", "Database of line-level and word-by-word lyrics with timestamps", LyricsService.EnableLrcred,
                delegate(bool v) { LyricsService.EnableLrcred = v; lyricsSource = 0; LyricsService.Source = 0; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "Unison", "Crowdsourced source matching by YouTube ID or metadata", LyricsService.EnableUnison,
                delegate(bool v) { LyricsService.EnableUnison = v; lyricsSource = 0; LyricsService.Source = 0; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "LrcLib", "Community database with line-synced or plain lyrics", LyricsService.EnableLrcLib,
                delegate(bool v) { LyricsService.EnableLrcLib = v; lyricsSource = 0; LyricsService.Source = 0; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "KuGou", "Line-synced LRC with duration matching, useful for Chinese and Asian music", LyricsService.EnableKuGou,
                delegate(bool v) { LyricsService.EnableKuGou = v; lyricsSource = 0; LyricsService.Source = 0; lyricsFor = null; SaveSettings(); }));
            l.Add(SwItem("lyrics", "NetEase", "Synced LRC fallback for Japanese, Chinese, and Asian tracks", LyricsService.EnableNetEase,
                delegate(bool v) { LyricsService.EnableNetEase = v; lyricsSource = 0; LyricsService.Source = 0; lyricsFor = null; SaveSettings(); }));

            l.Add(SecItem("Translation"));
            bool hasAiKey = IntegrationsService.HasAiToken;
            SItem trSw = SwItem("translate", "Translate Lyrics",
                hasAiKey ? "Automatically translate synced lyrics into target language" : "Set up an AI API token below first to enable AI lyrics translation",
                hasAiKey && IntegrationsService.TranslateLyricsEnabled,
                delegate(bool v)
                {
                    if (!IntegrationsService.HasAiToken)
                    {
                        IntegrationsService.TranslateLyricsEnabled = false;
                        RefreshSettings();
                        return;
                    }
                    IntegrationsService.TranslateLyricsEnabled = v;
                    SaveSettings();
                    if (v && curLyrics != null && curLyrics.Lines != null) StartTranslateLyrics();
                    else if (playerView != null) playerView.Invalidate();
                });
            if (!hasAiKey)
            {
                trSw.Disabled = true;
                trSw.Click = delegate
                {
                    if (AiTranslationDialog.Show(this))
                    {
                        SaveSettings();
                        RefreshSettings();
                    }
                };
            }
            l.Add(trSw);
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
            l.Add(BtnItem("discover_tune", "AI Lyrics Translation",
                IntegrationsService.AiTranslateEnabled ? ("AI active: " + IntegrationsService.OpenRouterModel) : "Use OpenRouter / OpenAI-compatible model (falls back to free translator)",
                IntegrationsService.AiTranslateEnabled ? "Active" : "Setup",
                delegate { if (AiTranslationDialog.Show(this)) { SaveSettings(); RefreshSettings(); } }, false));
            return l;
        }

        if (targetSub == SettingsSub.IslandTray)
        {
            l.Add(SecItem("Integrations"));
            l.Add(SwItem("discord", "Discord Rich Presence",
                string.IsNullOrEmpty(IntegrationsService.DiscordStatus) ? "Show current song, artist, and remaining time on Discord" : ("Status: " + IntegrationsService.DiscordStatus),
                IntegrationsService.DiscordRpcEnabled,
                delegate(bool v)
                {
                    IntegrationsService.DiscordRpcEnabled = v;
                    if (!v) IntegrationsService.ClearDiscordPresence();
                    else SyncDiscordPresence();
                    SaveSettings();
                    RefreshSettings();
                }));
            bool lfmReady = !string.IsNullOrEmpty(IntegrationsService.LastFmApiKey) && !string.IsNullOrEmpty(IntegrationsService.LastFmSessionKey);
            SItem lfmItem = SwItem("music_note", "Last.fm Scrobbling",
                IntegrationsService.LastFmEnabled
                    ? (lfmReady ? "Scrobbling played tracks \u2022 Tap to configure" : "Missing API or session keys \u2022 Tap to configure")
                    : (lfmReady ? "Paused \u2022 Tap to configure keys" : "Scrobble played tracks \u2022 Tap to setup"),
                IntegrationsService.LastFmEnabled,
                delegate(bool v)
                {
                    if (v && !lfmReady)
                    {
                        IntegrationsService.LastFmEnabled = true;
                        if (!LastFmConfigDialog.Show(this)) IntegrationsService.LastFmEnabled = false;
                    }
                    else
                    {
                        IntegrationsService.LastFmEnabled = v;
                    }
                    SaveSettings();
                    RefreshSettings();
                });
            lfmItem.Click = delegate { if (LastFmConfigDialog.Show(this)) { SaveSettings(); RefreshSettings(); } };
            l.Add(lfmItem);
            l.Add(SwItem("music_note", "Windows Media Controls (SMTC)", "Show Lock Screen & Quick Settings media card and enable global media keys", smtcEnabled,
                delegate(bool v)
                {
                    smtcEnabled = v;
                    if (mediaControls != null)
                    {
                        mediaControls.SetEnabled(v);
                        if (v) SyncWindowsMediaControls(true);
                    }
                    SaveSettings();
                    RefreshSettings();
                }));
            SItem ltItem = SwItem("group_outlined", "Listen Together",
                !listenTogetherEnabled
                    ? "Off \u2022 Hidden from top bar"
                    : (ListenTogetherService.IsConnected
                        ? ("Connected to room (" + ListenTogetherService.RoomCode + ", max " + ListenTogetherService.EffectiveMaxRoomSize + ") \u2022 Tap to open")
                        : "Sync playback with friends \u2022 Tap to open rooms & settings"),
                listenTogetherEnabled,
                delegate(bool v)
                {
                    listenTogetherEnabled = v;
                    if (!v)
                    {
                        if (ListenTogetherService.IsActive) ListenTogetherService.LeaveRoom(false);
                        SyncDiscordPresence();
                    }
                    LayoutAll();
                    SaveSettings();
                    RefreshSettings();
                });
            if (listenTogetherEnabled)
                ltItem.Click = delegate { backView = view; EnsureListenTogetherView().SetSettingsMode(false); SetView(ViewKind.ListenTogether); };
            l.Add(ltItem);

            l.Add(SecItem("Dynamic Island & MiniPlayer"));
            bool islandOff = dynamicIslandMode == 0;
            l.Add(ChoiceItem("music_note", "Floating widget visibility",
                new string[] { "Off", "Minimized", "Always" }, null, Math.Max(0, Math.Min(2, dynamicIslandMode)),
                delegate(int sel)
                {
                    dynamicIslandMode = Math.Max(0, Math.Min(2, sel));
                    dynamicIslandEnabled = dynamicIslandMode != 0;
                    islandDismissed = false;
                    SyncDynamicIsland();
                    SaveSettings();
                    RefreshSettings();
                }));
            SItem styleItem = ChoiceItem("palette", "Floating widget style",
                new string[] { "Dynamic Island", "MiniPlayer" }, null, Math.Max(0, Math.Min(1, dynamicIslandStyle)),
                delegate(int sel)
                {
                    dynamicIslandStyle = Math.Max(0, Math.Min(1, sel));
                    SyncDynamicIsland();
                    SaveSettings();
                });
            styleItem.Disabled = islandOff;
            l.Add(styleItem);
            SItem islandLyricsItem = SwItem("lyrics", "Show lyrics in widget", "Display synced lyrics on Dynamic Island and MiniPlayer", dynamicIslandLyrics,
                delegate(bool v)
                {
                    dynamicIslandLyrics = v;
                    if (dynamicIslandLyrics && cur != null && lyricsFor != cur) LoadLyricsIfNeeded();
                    SyncDynamicIsland();
                    SaveSettings();
                });
            islandLyricsItem.Disabled = islandOff;
            l.Add(islandLyricsItem);
            SItem islandLockItem = SwItem("security", "Lock widget mouse (gaming mode)", "Ignore hover & clicks while gaming (Ctrl+Shift+L anytime)", dynamicIslandMouseLock,
                delegate(bool v) { dynamicIslandMouseLock = v; SyncDynamicIsland(); SaveSettings(); });
            islandLockItem.Disabled = islandOff;
            l.Add(islandLockItem);

            l.Add(SecItem("Window & Startup"));
            l.Add(ChoiceItem("tune", "When closing window",
                new string[] { "Ask", "Tray", "Exit" }, null, closeAction,
                delegate(int sel) { closeAction = Math.Max(0, Math.Min(2, sel)); SaveSettings(); }));
            bool runAtStartup = IntegrationsService.IsStartWithWindowsEnabled();
            l.Add(SwItem("play", "Start with Windows", "Launch Metrolist automatically when you sign in to Windows", runAtStartup,
                delegate(bool v)
                {
                    IntegrationsService.SetStartWithWindows(v, Application.ExecutablePath, startMinimizedWithWindows);
                    RefreshSettings();
                }));
            SItem startMinItem = SwItem("fullscreen_exit", "Start minimized to tray", "Keep the window tucked in the system tray on startup", startMinimizedWithWindows,
                delegate(bool v)
                {
                    startMinimizedWithWindows = v;
                    if (IntegrationsService.IsStartWithWindowsEnabled())
                        IntegrationsService.SetStartWithWindows(true, Application.ExecutablePath, startMinimizedWithWindows);
                    SaveSettings();
                });
            startMinItem.Disabled = !runAtStartup;
            l.Add(startMinItem);
            return l;
        }

        if (targetSub == SettingsSub.Plugins || targetSub == SettingsSub.PluginDetail)
            return BuildPluginsSettingsItems(targetSub);

        if (targetSub == SettingsSub.Privacy)
        {
            l.Add(SecItem("Listening & Search History"));
            l.Add(SwItem("history", "Pause listening history", "Don't record played songs to history or listening stats", pauseListeningHistory,
                delegate(bool v) { pauseListeningHistory = v; Taste.PauseListenHistory = v; SaveSettings(); }));
            l.Add(SwItem("search", "Pause search history", "Don't save new search queries or tapped search items", pauseSearchHistory,
                delegate(bool v) { pauseSearchHistory = v; SaveSettings(); }));
            l.Add(SwItem("visibility_off", "Hide recent searches", "Hide recent searches and tapped items on the Search screen", hideRecentSearches,
                delegate(bool v) { hideRecentSearches = v; SaveSettings(); if (view == ViewKind.Search) RefreshList(false); }));

            l.Add(SecItem("Screen Protection"));
            l.Add(SwItem("security", "Block screenshots", "Black out Metrolist windows in screenshots and capture tools", blockScreenshots,
                delegate(bool v) { blockScreenshots = v; ApplyScreenCaptureProtection(); SaveSettings(); }));
            l.Add(SwItem("block", "Block screen share", "Hide Metrolist windows from screen sharing (Discord, OBS, Zoom)", blockScreenShare,
                delegate(bool v) { blockScreenShare = v; ApplyScreenCaptureProtection(); SaveSettings(); }));

            l.Add(SecItem("Danger zone"));
            int savedSearchCount = searchHistoryTerms.Count + recentSearchItems.Count;
            l.Add(BtnItem("delete_history", "Clear search history",
                savedSearchCount == 0 ? "No saved search queries or recent items" : (savedSearchCount + (savedSearchCount == 1 ? " saved search item" : " saved search items")),
                "Clear", delegate
                {
                    if (M3DialogForm.ShowAlert(this, "Clear search history",
                        "Clear all saved search queries and recent search items?",
                        "Clear", "Cancel", true) != DialogResult.OK) return;
                    searchHistoryTerms.Clear();
                    recentSearchItems.Clear();
                    Taste.ClearTerms();
                    SaveRecentSearches();
                    RefreshSettings();
                    if (view == ViewKind.Search) RefreshList(false);
                    if (undoSnackbar != null) undoSnackbar.ShowMessage("Search history cleared", null, 3000);
                }, true));
            return l;
        }

        if (targetSub == SettingsSub.Storage)
        {
            long dVal = dlBytes < 0 ? 0L : dlBytes;
            long cVal = cacheBytes < 0 ? 0L : cacheBytes;
            long tVal = thumbBytes < 0 ? 0L : thumbBytes;
            long lVal = lyricsBytes < 0 ? 0L : lyricsBytes;
            long totalUsed = dVal + cVal + tVal + lVal;
            bool loadingStats = cacheBytes < 0 || dlBytes < 0 || thumbBytes < 0 || lyricsBytes < 0;
            long songCapBytes = cacheLimitMB > 0 ? (long)cacheLimitMB * 1024L * 1024L : 0L;
            long heroRefBytes = songCapBytes > 0 ? Math.Max(totalUsed, songCapBytes) : Math.Max(totalUsed, 2L * 1024L * 1024L * 1024L);

            string heroNum, heroUnit;
            SplitStorageHero(totalUsed, out heroNum, out heroUnit);
            SItem sum = new SItem();
            sum.Kind = 8;
            sum.Loading = loadingStats;
            sum.Title = heroNum;
            sum.Value = heroUnit;
            sum.Sub = songCapBytes > 0 ? (Util.FmtBytes(songCapBytes) + " cache cap") : "Unlimited cache";
            sum.UsedBytes = totalUsed;
            sum.LimitBytes = heroRefBytes;
            l.Add(sum);

            l.Add(StorageItem("download", "Downloads", dlBytes, heroRefBytes,
                delegate { ClearDownloads(); dlBytes = -1; RefreshSettings(); LoadStorageStats(settingsGen); }));
            l.Add(StorageItem("music_note", "Song cache", cacheBytes, songCapBytes > 0 ? songCapBytes : heroRefBytes,
                delegate { ClearCache(); cacheBytes = -1; RefreshSettings(); LoadStorageStats(settingsGen); }));
            l.Add(StorageItem("image", "Artwork cache", thumbBytes, heroRefBytes,
                delegate { ArtLoader.ClearDiskCache(); thumbBytes = -1; RefreshSettings(); LoadStorageStats(settingsGen); }));
            l.Add(StorageItem("lyrics", "Lyrics cache", lyricsBytes, heroRefBytes,
                delegate { LyricsService.ClearDiskCache(); lyricsBytes = -1; RefreshSettings(); LoadStorageStats(settingsGen); }));

            l.Add(SecItem("Cache settings"));
            l.Add(SwItem("cached", "Enable song cache", "Save played audio so repeated plays load instantly", cacheEnabled,
                delegate(bool v) { cacheEnabled = v; SaveSettings(); }));
            int[] limits = { 0, 1024, 2048, 5120, 10240 };
            string[] limNames = { "Unlimited", "1 GB", "2 GB", "5 GB", "10 GB" };
            int selLim = Math.Max(0, Array.IndexOf(limits, cacheLimitMB));
            l.Add(ChoiceItem("sliders", "Max song cache size", limNames, null, selLim,
                delegate(int k) { cacheLimitMB = limits[k]; SaveSettings(); EnforceCacheLimit(); LoadStorageStats(settingsGen); RefreshSettings(); }));

            l.Add(SecItem("Downloads & library"));
            string dlSub = dlBytes < 0
                ? "Calculating..."
                : (HasConfiguredDownloadFolder()
                    ? (FormatStorageBytes(dlBytes) + " \u2022 " + downloadFolder)
                    : (FormatStorageBytes(dlBytes) + " saved offline"));
            l.Add(BtnItem("download", "Downloaded music", dlSub, "Open folder",
                delegate { OpenDownloadsFolderInExplorer(); }, false));
            l.Add(BtnItem("playlist_play", "Local music folders", folders.Count == 0 ? "No local folders added" : folders.Count + " folder(s) watched", "Add folder",
                delegate { AddFolderDialog(); RefreshSettings(); }, false));

            l.Add(SecItem("Danger zone"));
            l.Add(BtnItem("delete_history", "Reset taste & stats", "Clears recorded listening history, stats, and local recommendations", "Reset",
                delegate
                {
                    if (M3DialogForm.ShowAlert(this, "Reset taste & stats",
                        "Clear all recorded listening history, stats, and local recommendations?",
                        "Reset", "Cancel", true) != DialogResult.OK) return;
                    Taste.Clear();
                    recTracks = new List<Track>();
                    recAt = DateTime.MinValue;
                    RefreshSettings();
                }, true));
            l.Add(BtnItem("delete", "Reset app data", "Resets settings, playlists, likes, history, and caches without deleting the app", "Reset",
                delegate { ResetAppData(); }, true));
            l.Add(BtnItem("delete", "Uninstall & clean all app data",
                "Removes app data, caches, mpv runtime, URL protocols & temp files, then exits so you can delete Metrolist.exe",
                "Uninstall", delegate { CleanUninstallAppData(); }, true));
            return l;
        }

        if (targetSub == SettingsSub.Backup)
        {
            l.Add(SecItem("Backup & import"));
            l.Add(BtnItem("", "Back up", "Export settings, library database, playlists, likes, and history to a zip file", "",
                delegate { EnsureSensitiveBackupOverlay().ShowDialogOverlay(this); }, false));
            l.Add(BtnItem("", "Restore", "Restore a Metrolist backup. The app will restart after a successful restore.", "",
                delegate { RestoreData(); }, false));
            l.Add(BtnItem("", "Import from another app", "Import likes, playlists and listening history from an InnerTune, OuterTune, ViMusic, RiMusic, Kreate, SimpMusic or Prism backup. The app keeps your current library.", "",
                delegate { ImportFromAnotherApp(); }, false));

            l.Add(SecItem("Playlist imports"));
            l.Add(BtnItem("", "Spotify", "Paste a Spotify playlist or album link", "",
                delegate { OpenLinkPlaylistImport("Spotify"); }, false));
            l.Add(BtnItem("", "Apple Music", "Paste an Apple Music playlist or album link", "",
                delegate { OpenLinkPlaylistImport("Apple Music"); }, false));
            l.Add(BtnItem("", "YouTube Music", "Import public playlists from YouTube or YouTube Music links", "",
                delegate { OpenLinkPlaylistImport("YouTube Music"); }, false));
            l.Add(BtnItem("", "Deezer", "Paste a Deezer playlist or album link", "",
                delegate { OpenLinkPlaylistImport("Deezer"); }, false));
            l.Add(BtnItem("", "Tidal", "Paste a Tidal playlist or album link", "",
                delegate { OpenLinkPlaylistImport("Tidal"); }, false));
            l.Add(BtnItem("", "Amazon Music", "Paste an Amazon Music playlist or album link", "",
                delegate { OpenLinkPlaylistImport("Amazon Music"); }, false));
            l.Add(BtnItem("", "File or text", "Import playlist files (CSV, TSV, M3U, M3U8, JSON)", "",
                delegate { OpenPlaylistImportDialog(); }, false));

            l.Add(SecItem("Local music"));
            l.Add(BtnItem("", "Add local music folder", folders.Count > 0 ? (folders.Count + " watched folder(s) • Add another folder from your PC") : "Choose a folder on your PC to import your own MP3, FLAC, WAV, M4A, or OGG files", "",
                delegate { AddFolderDialog(); }, false));
            l.Add(BtnItem("", "Add offline audio files", "Select individual audio files from your computer", "",
                delegate { AddAudioFilesDialog(); }, false));
            return l;
        }

#if METROLIST_DEV
        if (IsDebugSettingsSub(targetSub))
            return BuildDebugSettingsItems(targetSub);
#endif

        // About
        l.Add(SecItem("Application"));
        l.Add(StatItem("info", "Metrolist Desktop (Fan Port)", "Unofficial, non-profit community port for Windows", "Fan Port", false, false));
        l.Add(BtnItem("language", "Metrolist Desktop Repository", "github.com/" + BuildInfo.GitHubRepo, "GitHub",
            delegate { try { System.Diagnostics.Process.Start(BuildInfo.ReleasesPageUrl); } catch { } }, false));
        l.Add(StatItem("equalizer", "Audio Engine", hasDll ? "Native libmpv (mpv-2.dll) with WASAPI Exclusive & DSP" : "mpv-2.dll missing", hasDll ? "Active" : "Missing", false, hasDll));
        l.Add(StatItem("info", "Version", "Installed desktop release", "v" + BuildInfo.AppVersion, false, true));
        bool hasNewVer = pendingUpdateInfo != null && pendingUpdateInfo.IsUpdateAvailable;
        string updSub = hasNewVer
            ? ("Update " + pendingUpdateInfo.VersionDisplay + " is available")
            : ("Check " + BuildInfo.GitHubRepo + " for new releases and install updates in-app");
        string updBadge = hasNewVer ? ("v" + pendingUpdateInfo.VersionDisplay) : "Check";
        l.Add(BtnItem("download", "Check for Updates", updSub, updBadge,
            delegate { OpenAppUpdateScreen(pendingUpdateInfo, false); }, false));

        l.Add(SecItem("Original Project"));
        l.Add(BtnItem("language", "Original Metrolist Project", "Official Android app by Mo Agamy & contributors", "GitHub",
            delegate { try { System.Diagnostics.Process.Start("https://github.com/MetrolistGroup/Metrolist"); } catch { } }, false));
        l.Add(StatItem("security", "License & Attribution", "GPL-3.0 open-source, non-commercial fan project", "GPL-3.0", false, false));
        return l;
    }
}
