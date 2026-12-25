using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

// Compiled ONLY in DEV builds (excluded cleanly from Production).
partial class AppWindow
{
    bool debugShowFps = false;
    FpsHudControl fpsHud;
    ResourceMonitorForm resourceMonitorForm;
    M3ComponentGalleryForm m3GalleryForm;
    Process selfProc;
    TimeSpan lastCpuSample = TimeSpan.Zero;
    DateTime lastCpuSampleUtc = DateTime.MinValue;
    double lastCpuPct = 0.0;
    long lastGpuOpsSample = 0L;

    volatile int cachedThreadCount = 0;
    int lastThreadSampleTick = 0;
    int threadSampleBusy = 0;

    long debugCacheDiskBytes = -1;
    int debugCacheDiskCount = -1;
    int lastCacheDiskTick = 0;
    int cacheDiskBusy = 0;

    void InitDebugOverlay()
    {
        fpsHud = new FpsHudControl();
        fpsHud.Clicked = OpenResourceMonitor;
        Controls.Add(fpsHud);
    }

    internal void SetDebugShowFps(bool enabled)
    {
        debugShowFps = enabled;
        if (titleBar != null && !titleBar.IsDisposed)
            titleBar.SuppressTitle = enabled;
        if (fpsHud != null && !fpsHud.IsDisposed)
            fpsHud.SetActive(enabled);
        LayoutAll();
        if (enabled) Anim.Wake();
    }

    void LayoutDebugOverlay(int W, int topY)
    {
        if (titleBar != null && !titleBar.IsDisposed)
            titleBar.SuppressTitle = debugShowFps;
        if (fpsHud != null && !fpsHud.IsDisposed)
        {
            Size ps = fpsHud.PreferredPillSize();
            int fx = Dimensions.Dp(10);
            int fy = topY > 0
                ? Math.Max(1, (topY - ps.Height) / 2)
                : Dimensions.Dp(8);
            int maxW = topY > 0
                ? Math.Max(Dimensions.Dp(80), W - Dimensions.Dp(116) - fx)
                : Math.Max(Dimensions.Dp(80), W - fx - Dimensions.Dp(10));
            int fw = Math.Min(ps.Width, maxW);
            fpsHud.SetBounds(fx, fy, fw, ps.Height);
            if (fpsHud.Visible) fpsHud.BringToFront();
        }
    }

    void RefreshDebugOverlayTheme()
    {
        if (resourceMonitorForm != null && !resourceMonitorForm.IsDisposed && resourceMonitorForm.Visible)
            resourceMonitorForm.RefreshTheme();
        if (m3GalleryForm != null && !m3GalleryForm.IsDisposed && m3GalleryForm.Visible)
            m3GalleryForm.RefreshTheme();
    }

    void RefreshFpsHud()
    {
        if (fpsHud != null && !fpsHud.IsDisposed)
        {
            LayoutAll();
            fpsHud.Invalidate();
        }
    }

    bool IsDebugOverlayActive()
    {
        return debugShowFps;
    }

    void ShutdownDebugOverlay()
    {
        if (fpsHud != null)
            fpsHud.SetActive(false);
        try { if (resourceMonitorForm != null && !resourceMonitorForm.IsDisposed) resourceMonitorForm.ForceClose(); } catch { }
        try { if (m3GalleryForm != null && !m3GalleryForm.IsDisposed) m3GalleryForm.ForceClose(); } catch { }
        if (selfProc != null)
        {
            try { selfProc.Dispose(); } catch { }
            selfProc = null;
        }
    }

    void AppendDebugSettings(List<string> l)
    {
        l.Add("debugShowFps=" + debugShowFps);
    }

    bool TryLoadDebugSetting(string k, string v)
    {
        if (k == "debugShowFps")
        {
            bool b;
            if (bool.TryParse(v, out b)) debugShowFps = b;
            return true;
        }
        return false;
    }

    static bool IsDebugSettingsSub(SettingsSub sub)
    {
        return sub == SettingsSub.Debug ||
               sub == SettingsSub.DebugPerformance ||
               sub == SettingsSub.DebugToasts ||
               sub == SettingsSub.DebugAudio ||
               sub == SettingsSub.DebugGallery ||
               sub == SettingsSub.DebugDiagnostics;
    }

    static bool IsDebugSubPage(SettingsSub sub)
    {
        return sub == SettingsSub.DebugPerformance ||
               sub == SettingsSub.DebugToasts ||
               sub == SettingsSub.DebugAudio ||
               sub == SettingsSub.DebugGallery ||
               sub == SettingsSub.DebugDiagnostics;
    }

    static string FmtMb(long bytes)
    {
        if (bytes <= 0) return "0 MB";
        if (bytes < 1024L * 1024L) return string.Format(CultureInfo.InvariantCulture, "{0:0} KB", bytes / 1024.0);
        return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024.0 * 1024.0));
    }

    static string ShortName(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Trim();
        return s.Length > 22 ? (s.Substring(0, 21) + "\u2026") : s;
    }

    string GetActiveSectionLabel()
    {
        string baseSec;
        if (playerWanted)
        {
            baseSec = "Player \u00b7 " + ((playerView != null && playerView.ShowInlineLyrics) ? "Lyrics" : "Artwork");
            if (queueOpen) baseSec += " + Queue";
        }
        else if (queueOpen)
        {
            baseSec = "Queue";
        }
        else
        {
            switch (view)
            {
                case ViewKind.Home: baseSec = "Home"; break;
                case ViewKind.Search: baseSec = "Search"; break;
                case ViewKind.Playlists: baseSec = "Library"; break;
                case ViewKind.Explore: baseSec = "Explore"; break;
                case ViewKind.History: baseSec = "History"; break;
                case ViewKind.Stats: baseSec = "Statistics"; break;
                case ViewKind.Offline: baseSec = "Downloads"; break;
                case ViewKind.ListenTogether: baseSec = "Listen Together"; break;
                case ViewKind.Artist: baseSec = string.IsNullOrEmpty(artistName) ? "Artist" : ("Artist \u00b7 " + ShortName(artistName)); break;
                case ViewKind.ArtistItems: baseSec = string.IsNullOrEmpty(artistItemsTitle) ? "Artist Items" : ShortName(artistItemsTitle); break;
                case ViewKind.Album: baseSec = string.IsNullOrEmpty(albumTitle) ? "Album" : ("Album \u00b7 " + ShortName(albumTitle)); break;
                case ViewKind.Collection: baseSec = string.IsNullOrEmpty(colTitle) ? "Playlist" : ("Playlist \u00b7 " + ShortName(colTitle)); break;
                case ViewKind.Browse: baseSec = string.IsNullOrEmpty(browseTitle) ? "Browse" : ShortName(browseTitle); break;
                case ViewKind.Settings: baseSec = settingsSub == SettingsSub.Root ? "Settings" : ("Settings \u00b7 " + SettingsSubTitle(settingsSub)); break;
                default: baseSec = "Home"; break;
            }
        }

        string ov = null;
        if (closeConfirmOverlay != null && closeConfirmOverlay.Visible) ov = "Close Prompt";
        else if (RecognitionDialog.IsOpen) ov = "Recognition";
        else if (AboutArtistDialog.IsOpen) ov = "About Artist";
        else if (equalizerSheet != null && equalizerSheet.Visible) ov = "Equalizer";
        else if (expressiveDrawer != null && expressiveDrawer.Visible) ov = "Media Drawer";
        else if (songDetailsSheet != null && songDetailsSheet.Visible) ov = "Song Details";
        else if (songEditSheet != null && songEditSheet.Visible) ov = "Edit Song";
        else if (playlistChooser != null && playlistChooser.Visible) ov = "Playlist Chooser";
        else if (addSongSheet != null && addSongSheet.Visible) ov = "Add Song";
        else if (playlistImportSheet != null && playlistImportSheet.Visible) ov = "Import Playlist";
        else if (createPlaylistOverlay != null && createPlaylistOverlay.Visible) ov = "New Playlist";
        else if (newPlaylistMenu != null && newPlaylistMenu.Visible) ov = "Playlist Menu";
        else if (accountDialog != null && accountDialog.Visible) ov = "Account";
        else if (playerWanted && playerView != null && playerView.HasActiveOverlay) ov = "Player Sheet";

        return string.IsNullOrEmpty(ov) ? baseSec : (baseSec + " \u00b7 " + ov);
    }

    string GetActiveActivityLabel(int pendingArt, long gpuOpsDelta)
    {
        List<string> acts = new List<string>();
        if (list != null && list.Visible && list.IsScrolling) acts.Add("Scrolling");
        if (Theme.IsGliding) acts.Add("Theme glide");
        if (Anim.ActiveTweenCount > 0) acts.Add("Tweens (" + Anim.ActiveTweenCount + ")");
        if (cur != null && IsLoadingNow()) acts.Add("Buffering");
        else if (cur != null && expectPlaying) acts.Add("Playing");
        if (pendingArt > 0) acts.Add("Art loading (" + pendingArt + ")");
        if (cacheAfterPlay != null || waitingForCache) acts.Add("Song caching");
        if (gpuOpsDelta > 0) acts.Add("GPU (+" + gpuOpsDelta + " ops)");
        return acts.Count == 0 ? "Idle" : string.Join(" \u00b7 ", acts.ToArray());
    }

    void ScheduleThreadCountRefresh()
    {
        int nowTick = Environment.TickCount;
        if (cachedThreadCount > 0 && unchecked(nowTick - lastThreadSampleTick) < 2000) return;
        if (Interlocked.CompareExchange(ref threadSampleBusy, 1, 0) != 0) return;
        lastThreadSampleTick = nowTick;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                using (Process p = Process.GetCurrentProcess())
                    cachedThreadCount = p.Threads.Count;
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref threadSampleBusy, 0);
            }
        });
    }

    void ScheduleDebugCacheDiskRefresh()
    {
        if (cacheBytes >= 0)
        {
            debugCacheDiskBytes = cacheBytes;
            debugCacheDiskCount = cacheMap.Count;
            return;
        }
        int nowTick = Environment.TickCount;
        int curCnt = cacheMap.Count;
        if (debugCacheDiskBytes >= 0 && curCnt == debugCacheDiskCount && unchecked(nowTick - lastCacheDiskTick) < 10000)
            return;
        if (Interlocked.CompareExchange(ref cacheDiskBusy, 1, 0) != 0) return;
        lastCacheDiskTick = nowTick;
        debugCacheDiskCount = curCnt;
        string cDir = CacheDir();
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { debugCacheDiskBytes = DirBytes(cDir); }
            catch { }
            finally { Interlocked.Exchange(ref cacheDiskBusy, 0); }
        });
    }

    internal ServiceResourceSnapshot BuildResourceSnapshot()
    {
        ServiceResourceSnapshot s = new ServiceResourceSnapshot();
        if (selfProc == null) selfProc = Process.GetCurrentProcess();
        else selfProc.Refresh();

        DateTime nowUtc = DateTime.UtcNow;
        TimeSpan cpuNow = selfProc.TotalProcessorTime;
        if (lastCpuSampleUtc != DateTime.MinValue)
        {
            double wallMs = (nowUtc - lastCpuSampleUtc).TotalMilliseconds;
            double cpuMs = (cpuNow - lastCpuSample).TotalMilliseconds;
            if (wallMs > 120.0 && Environment.ProcessorCount > 0)
            {
                double pct = (cpuMs / (wallMs * Environment.ProcessorCount)) * 100.0;
                if (pct < 0.0) pct = 0.0;
                if (pct > 100.0) pct = 100.0;
                lastCpuPct = pct;
            }
        }
        lastCpuSample = cpuNow;
        lastCpuSampleUtc = nowUtc;

        ScheduleThreadCountRefresh();
        ScheduleDebugCacheDiskRefresh();

        int thCnt, heCnt, bnCnt, penCnt;
        long artBytes;
        ArtLoader.GetCacheStats(out thCnt, out heCnt, out bnCnt, out penCnt, out artBytes);

        long gpuNow = Direct2DEngine.TotalOps;
        long gpuDelta = Math.Max(0L, gpuNow - lastGpuOpsSample);
        lastGpuOpsSample = gpuNow;

        double intMinFps, intWorstMs, intWorstOverrunMs, intWorstOverrunFrameMs;
        Anim.ConsumeIntervalStats(out intMinFps, out intWorstMs, out intWorstOverrunMs, out intWorstOverrunFrameMs);

        s.CpuPercent = lastCpuPct;
        s.WorkingSetBytes = selfProc.WorkingSet64;
        s.ManagedHeapBytes = GC.GetTotalMemory(false);
        s.ThreadCount = cachedThreadCount > 0 ? cachedThreadCount : 1;
        s.Fps = Anim.MeasuredFps > 0.5 ? Anim.MeasuredFps : intMinFps;
        s.FrameMs = Anim.MeasuredFrameMs > 0.05 ? Anim.MeasuredFrameMs : (s.Fps > 0.5 ? (1000.0 / s.Fps) : 0.0);
        s.WorstFrameMs = Math.Max(Anim.WorstFrameMs, intWorstMs);
        s.IntervalMinFps = intMinFps;
        s.IntervalWorstFrameMs = intWorstMs;
        s.WorstOverrunMs = Anim.WorstOverrunMs;
        s.IntervalWorstOverrunMs = intWorstOverrunMs;
        s.IntervalWorstOverrunFrameMs = intWorstOverrunFrameMs;
        s.TargetHz = Anim.ActiveTargetHz;
        s.EcoMode = Anim.EcoMode;
        s.HighResTimer = Anim.UsingHighResTimer;
        s.LoopActive = Anim.IsLoopActive;
        s.GpuTotalOps = gpuNow;
        s.GpuOpsDelta = gpuDelta;
        s.ActiveSection = GetActiveSectionLabel();
        s.ActiveActivity = GetActiveActivityLabel(penCnt, gpuDelta);

        bool loopOn = Anim.IsLoopActive;
        s.Services.Add(new ServiceRowInfo
        {
            Name = "UI Animation Engine",
            Status = loopOn ? (Anim.EcoMode ? "Eco " + Anim.ActiveTargetHz + "Hz" : Anim.ActiveTargetHz + "Hz") : "Idle",
            Detail = string.Format("Tweens: {0} | Subs: {1} | {2}", Anim.ActiveTweenCount, Anim.SubscriberCount, Anim.UsingHighResTimer ? "Hi-Res Timer" : "Sleep"),
            MemoryText = Anim.MeasuredFps > 0.5 ? string.Format("{0:0} FPS", Anim.MeasuredFps) : "Idle",
            StateLevel = loopOn ? 2 : 1
        });

        bool mpvReady = mpvEngine != null && mpvEngine.IsReady;
        bool isPlayingNow = cur != null && expectPlaying;
        string mpvStatus = !mpvReady ? "Cold / Standby" : (IsLoadingNow() ? "Buffering" : (isPlayingNow ? "Playing" : (cur != null ? "Paused" : "Ready")));
        s.Services.Add(new ServiceRowInfo
        {
            Name = "Audio Engine (libmpv)",
            Status = mpvStatus,
            Detail = string.Format("DSP: {0} | {1}", MpvPlayer.ActiveDspSummary(), cur != null ? (srcIsFile ? "Local/Cache" : "Online Stream") : "No active track"),
            MemoryText = mpvReady ? "4MiB demuxer" : "Not loaded",
            StateLevel = isPlayingNow ? 2 : (mpvReady ? 1 : 0)
        });

        bool d2dAct;
        string d2dAdp;
        int d2dW, d2dH, d2dBlur;
        long d2dBytes;
        Direct2DEngine.GetDiagnosticStats(out d2dAct, out d2dAdp, out d2dW, out d2dH, out d2dBlur, out d2dBytes);
        bool d2dBackoff = Direct2DPresenter.IsInContentionBackoff;
        s.Services.Add(new ServiceRowInfo
        {
            Name = "Direct2D GPU Renderer",
            Status = d2dBackoff ? "Backoff (CPU)" : (d2dAct ? (gpuDelta > 0 ? "Active (+" + gpuDelta + ")" : "Hardware") : (debugGpuAccel ? "Standby" : "Disabled")),
            Detail = string.IsNullOrEmpty(d2dAdp) ? "CPU GDI+ fallback" : (d2dAdp + " | Ops: " + gpuNow),
            MemoryText = d2dBytes > 0 ? ("Scratch " + FmtMb(d2dBytes)) : "Scratch 0 KB",
            StateLevel = d2dBackoff ? 1 : (d2dAct ? (gpuDelta > 0 ? 2 : 1) : 0)
        });

        s.Services.Add(new ServiceRowInfo
        {
            Name = "Artwork Loader & Cache",
            Status = penCnt > 0 ? ("Loading (" + penCnt + ")") : "Cached",
            Detail = string.Format("Thumbs: {0} | Heroes: {1} | Banners: {2}", thCnt, heCnt, bnCnt),
            MemoryText = FmtMb(artBytes),
            StateLevel = penCnt > 0 ? 2 : 1
        });

        int rtCnt, polyCnt, apCnt, icPathCnt, icSprCnt;
        long rtBytes, icBytes;
        Gfx.GetCacheStats(out rtCnt, out rtBytes, out polyCnt, out apCnt);
        MaterialIcons.GetCacheStats(out icPathCnt, out icSprCnt, out icBytes);
        s.Services.Add(new ServiceRowInfo
        {
            Name = "UI Bitmap & Icon Caches",
            Status = (rtCnt + icSprCnt) > 0 ? "Warm" : "Empty",
            Detail = string.Format("Round: {0} | Poly: {1} | Sprites: {2}/{3}", rtCnt, polyCnt + apCnt, icSprCnt, icPathCnt),
            MemoryText = FmtMb(rtBytes + icBytes),
            StateLevel = 1
        });

        bool cachingActive = cacheAfterPlay != null || waitingForCache;
        long shownCacheBytes = cacheBytes >= 0 ? cacheBytes : (debugCacheDiskBytes >= 0 ? debugCacheDiskBytes : 0L);
        s.Services.Add(new ServiceRowInfo
        {
            Name = "Song Cache & Downloads",
            Status = cachingActive ? "Caching" : (cacheEnabled ? "Enabled" : "Off"),
            Detail = string.Format("Cached: {0} tracks | Downloaded: {1}", cacheMap.Count, dlMap.Count),
            MemoryText = (cacheBytes < 0 && debugCacheDiskBytes < 0) ? "Scanning..." : (FmtMb(shownCacheBytes) + " disk"),
            StateLevel = cachingActive ? 2 : (cacheEnabled ? 1 : 0)
        });

        bool kuroLoaded = KuromojiTokenizer.IsLoaded;
        bool jpLoaded = JpRomaji.IsLoaded;
        long romBytes = KuromojiTokenizer.EstimatedMemoryBytes + (jpLoaded ? 10L * 1024L * 1024L : 0L);
        s.Services.Add(new ServiceRowInfo
        {
            Name = "Lyrics & Romanizer",
            Status = kuroLoaded ? "IPADIC Active" : (jpLoaded ? "JDict Active" : "Unloaded"),
            Detail = string.Format("Kuromoji: {0} | JDict: {1}", kuroLoaded ? "Loaded" : (KuromojiTokenizer.IsInstalled ? "Idle" : "Off"), jpLoaded ? "Loaded" : "Idle"),
            MemoryText = romBytes > 0 ? FmtMb(romBytes) : "0 MB",
            StateLevel = kuroLoaded ? 2 : (jpLoaded ? 1 : 0)
        });

        List<string> intActive = new List<string>();
        if (IntegrationsService.DiscordRpcEnabled) intActive.Add("Discord");
        if (ListenTogetherService.IsConnected) intActive.Add("Together");
        if (dynamicIslandEnabled && island != null && !island.IsDisposed && island.Visible) intActive.Add("Island");
        if (IntegrationsService.LastFmEnabled) intActive.Add("Last.fm");
        if (curLyrics != null) intActive.Add("Lyrics");
        s.Services.Add(new ServiceRowInfo
        {
            Name = "Background Integrations",
            Status = intActive.Count > 0 ? (intActive.Count + " On") : "Idle",
            Detail = intActive.Count > 0 ? string.Join(", ", intActive.ToArray()) : "Discord/Island/Lyrics inactive",
            MemoryText = "Lightweight",
            StateLevel = intActive.Count > 0 ? 1 : 0
        });

        return s;
    }

    internal void OpenResourceMonitor()
    {
        if (IsDisposed) return;
        if (resourceMonitorForm == null || resourceMonitorForm.IsDisposed)
        {
            resourceMonitorForm = new ResourceMonitorForm();
            resourceMonitorForm.SnapshotProvider = BuildResourceSnapshot;
            resourceMonitorForm.OnTrimMemory = delegate
            {
                ArtLoader.TrimCaches(true);
                Gfx.TrimArtistPolyCache();
                Direct2DEngine.TrimScratch();
                KuromojiTokenizer.Unload();
                JpRomaji.Unload();
                if (playerView != null && !playerView.Visible) playerView.TrimBackdropCaches(false);
                ArtLoader.DrainDisposeQueue();
                TrimWorkingSet(true);
            };
            resourceMonitorForm.OnToggleEco = delegate
            {
                ecoMode = !ecoMode;
                Anim.SetEcoMode(ecoMode);
                RefreshFpsHud();
                SaveSettings();
                if (view == ViewKind.Settings) RefreshSettings();
            };
        }
        resourceMonitorForm.ToggleBeside(this);
    }

    internal void OpenM3Gallery()
    {
        if (IsDisposed) return;
        if (m3GalleryForm == null || m3GalleryForm.IsDisposed)
            m3GalleryForm = new M3ComponentGalleryForm();
        m3GalleryForm.ToggleBeside(this);
    }

    List<SItem> BuildDebugSettingsItems(SettingsSub sub)
    {
        List<SItem> l = new List<SItem>();

        if (sub == SettingsSub.DebugPerformance)
        {
            l.Add(SecItem("Live Profiler & Frame Control"));
            l.Add(SwItem("tune", "Show FPS counter", "Display live app frame rate and frame time overlay (click pill for Monitor)", debugShowFps,
                delegate(bool on) { SetDebugShowFps(on); SaveSettings(); }));
            l.Add(BtnItem("stats", "Services & Resource Monitor", "Inspect live CPU %, RAM caches, threads, and active services", "Open",
                delegate { OpenResourceMonitor(); }, false));
            l.Add(StatItem("tune", "Power mode", ecoMode ? "Eco ON (configure in Appearance -> Performance)" : "Full Refresh Rate (configure in Appearance)", ecoMode ? "Eco ON" : "Standard", false, ecoMode));
            int[] fpsOpts = new int[] { 0, 60, 120, 144, 240 };
            int fpsIdx = 0;
            for (int fi = 0; fi < fpsOpts.Length; fi++) if (fpsOpts[fi] == debugFpsLimit) { fpsIdx = fi; break; }
            l.Add(ChoiceItem("tune", "FPS limit", new string[] { "Display Hz", "60 FPS", "120 FPS", "144 FPS", "240 FPS" }, null, fpsIdx,
                delegate(int k)
                {
                    int[] vals = new int[] { 0, 60, 120, 144, 240 };
                    if (k >= 0 && k < vals.Length) debugFpsLimit = vals[k];
                    Anim.SetFpsOverride(debugFpsLimit);
                    SaveSettings();
                    RefreshSettings();
                }));
            l.Add(SwItem("tune", "GPU acceleration", Direct2DEngine.StatusText, debugGpuAccel,
                delegate(bool on) { SetGpuAcceleration(on); }));

            l.Add(SecItem("Memory & Cache Actions"));
            l.Add(BtnItem("delete", "Trim RAM & Caches", "Evict artwork/poly/D2D scratch caches and compact working set", "Trim",
                delegate
                {
                    ArtLoader.TrimCaches(true);
                    Gfx.TrimArtistPolyCache();
                    Direct2DEngine.TrimScratch();
                    KuromojiTokenizer.Unload();
                    JpRomaji.Unload();
                    if (playerView != null && !playerView.Visible) playerView.TrimBackdropCaches(false);
                    ArtLoader.DrainDisposeQueue();
                    TrimWorkingSet(true);
                    DebugInfo("Caches & working set trimmed");
                }, false));
            l.Add(BtnItem("delete", "Clear Icon Sprite Cache", "Flush rasterized icon sprite cache and re-warm on next paint", "Clear",
                delegate
                {
                    MaterialIcons.TrimSpriteCache();
                    DebugInfo("Icon sprite cache cleared");
                }, false));
            return l;
        }

        if (sub == SettingsSub.DebugToasts)
        {
            l.Add(SecItem("Error Toasts & Priority"));
            l.Add(BtnItem("info", "Connection lost", "Download failed with a dropped connection and a Retry button", "Show",
                delegate { DebugShowError("Download failed - " + DebugTrack().Title, ErrorText.Friendly(new IOException("EOF")), true); }, false));
            l.Add(BtnItem("info", "Long error message", "Checks how a long title and message are truncated", "Show",
                delegate { DebugShowError("Download failed - A very long song title that should be cut off cleanly", "The server refused the request and returned a long explanation that does not fit on one line.", true); }, false));
            l.Add(BtnItem("info", "Disk full", "Save failure without a Retry button", "Show",
                delegate { DebugShowError("Download failed", "Not enough disk space to save the file.", false); }, false));
            l.Add(BtnItem("history", "Error priority test", "Info toast, then an error over it, then an info toast that must be ignored", "Run",
                delegate { DebugPriorityTest(); }, false));

            l.Add(SecItem("Info & Action Snackbars"));
            l.Add(BtnItem("info", "Info toast", "Plain message", "Show",
                delegate { if (undoSnackbar != null) undoSnackbar.ShowMessage("Added to queue", null, 3000); }, false));
            l.Add(BtnItem("info", "Info toast with action", "Message with an Undo button", "Show",
                delegate { if (undoSnackbar != null) undoSnackbar.ShowMessage("Removed from queue", delegate { if (undoSnackbar != null) undoSnackbar.ShowMessage("Undo pressed", null, 2000); }, 5000); }, false));

            l.Add(SecItem("Listen Together Join Requests (as KP)"));
            l.Add(BtnItem("tune", "KP wants to join", "Host join request with Accept, Decline and Block", "Show",
                delegate { DebugJoinToast("KP", 1); }, false));
            l.Add(BtnItem("tune", "KP wants to join (3 waiting)", "Join request with more requests queued behind it", "Show",
                delegate { DebugJoinToast("KP", 3); }, false));
            l.Add(BtnItem("tune", "Long username join request", "Checks how a long guest name is truncated", "Show",
                delegate { DebugJoinToast("KP the Extremely Long Username Test", 1); }, false));

            l.Add(SecItem("Listen Together Room Toasts (as John Doe)"));
            l.Add(BtnItem("tune", "John Doe added to queue", "Guest adds a song to the host queue", "Show",
                delegate { DebugUserToast("added to queue"); }, false));
            l.Add(BtnItem("tune", "John Doe queued next", "Guest plays a song next", "Show",
                delegate { DebugUserToast("queued next"); }, false));
            l.Add(BtnItem("tune", "John Doe removed from queue", "Guest removes a song from the queue", "Show",
                delegate { DebugUserToast("removed from queue"); }, false));
            l.Add(BtnItem("tune", "John Doe started radio", "Guest starts radio from a song", "Show",
                delegate { DebugUserToast("started radio"); }, false));
            l.Add(BtnItem("tune", "John Doe changed song", "Guest changes the current song", "Show",
                delegate { DebugUserToast("changed song"); }, false));
            l.Add(BtnItem("tune", "John Doe voted (2/3)", "Voting mode toast with a Play button", "Show",
                delegate { if (undoSnackbar != null) undoSnackbar.ShowTrackNotification(DebugUser + " voted (2/3)", DebugTrack(), delegate { if (undoSnackbar != null) undoSnackbar.ShowMessage("Play pressed", null, 2000); }, 5500, "Play"); }, false));
            l.Add(BtnItem("tune", "Track toast", "Your own action, no user name", "Show",
                delegate { if (undoSnackbar != null) undoSnackbar.ShowTrackNotification("Playing for the room", DebugTrack(), null, 3500, null); }, false));

            l.Add(SecItem("App & System Tray Toasts"));
            l.Add(BtnItem("info", "Request sent", "After joining a room by link", "Show",
                delegate { DebugInfo("Requested to join room ABCD12"); }, false));
            l.Add(BtnItem("info", "Declined / kicked", "Shown to a guest when the host declines", "Show",
                delegate { DebugInfo("Declined by host"); }, false));
            l.Add(BtnItem("info", "Host-only action", "Guest tries to change songs without permission", "Show",
                delegate { DebugInfo("Only the host can change songs in Listen Together"); }, false));
            l.Add(BtnItem("info", "Rate limit", "Guest is changing songs too quickly", "Show",
                delegate { DebugInfo("Wait a moment before changing songs"); }, false));
            l.Add(BtnItem("info", "Speed dial pin", "Pinned to Speed dial", "Show",
                delegate { DebugInfo("Pinned to Speed dial"); }, false));
            l.Add(BtnItem("info", "Import finished", "Playlist import result", "Show",
                delegate { DebugInfo("Imported 12 songs to \"My playlist\""); }, false));
            l.Add(BtnItem("info", "Hidden with Undo", "Hiding a home item", "Show",
                delegate { if (undoSnackbar != null) undoSnackbar.ShowMessage("Hidden \"Sample item\"", delegate { DebugInfo("Undo pressed"); }, 5000); }, false));
            l.Add(BtnItem("info", "Windows tray notification", "Native balloon shown when the window is hidden", "Show",
                delegate { if (tray != null) tray.ShowBalloonTip(5000, BuildInfo.AppDisplayName + " - download failed", ErrorText.Friendly(new IOException("EOF")), ToolTipIcon.Warning); }, false));
            return l;
        }

        if (sub == SettingsSub.DebugAudio)
        {
            bool mpvReady = mpvEngine != null && mpvEngine.IsReady;
            bool isPlayingNow = cur != null && expectPlaying;
            l.Add(SecItem("Audio Engine State"));
            l.Add(StatItem("equalizer", "libmpv Engine", MpvPlayer.HasDll() ? (mpvReady ? "Initialized and warm" : "DLL available (cold)") : "mpv-2.dll missing",
                mpvReady ? (isPlayingNow ? "Playing" : (cur != null ? "Ready / Loaded" : "Ready")) : "Cold", false, mpvReady));
            string afChain = MpvPlayer.BuildAfFilterChain();
            int lavfiCount = 0;
            int searchAt = 0;
            while ((searchAt = afChain.IndexOf("lavfi=[", searchAt, StringComparison.Ordinal)) >= 0)
            {
                lavfiCount++;
                searchAt += 7;
            }
            string dspDetail = lavfiCount > 0 ? (MpvPlayer.ActiveDspSummary() + " (" + lavfiCount + " lavfi graph" + (lavfiCount > 1 ? "s" : "") + ")") : MpvPlayer.ActiveDspSummary();
            l.Add(StatItem("tune", "Active DSP Filters", dspDetail, MpvPlayer.EqPresetName ?? "Flat", false, MpvPlayer.EqEnabled || MpvPlayer.NormalizeAudio || MpvPlayer.KaraokeEnabled || MpvPlayer.SkipSilence));
            l.Add(StatItem("music_note", "Current Source", cur != null ? (cur.Title + " (" + (srcIsFile ? "Local / Cache" : "Online Stream") + ")") : "No active track",
                cur != null ? (timeCur + " / " + timeTot) : "Idle", false, cur != null));
            l.Add(StatItem("storage", "Song Cache Index", cacheMap.Count + " cached | " + dlMap.Count + " downloaded",
                debugCacheDiskBytes >= 0 ? FmtMb(debugCacheDiskBytes) : "Check Monitor", false, cacheEnabled));

            l.Add(SecItem("Audio Lab Actions"));
            l.Add(BtnItem("play", "Warm Up libmpv", "Pre-initialize native libmpv off the UI thread", "Warm",
                delegate
                {
                    if (mpvEngine != null)
                        mpvEngine.WarmUpAsync(delegate { try { BeginInvoke(new Action(delegate { DebugInfo("libmpv is ready"); if (settingsSub == SettingsSub.DebugAudio) RefreshSettings(); })); } catch { } });
                }, false));
            l.Add(BtnItem("tune", "Re-apply DSP Chain", "Rebuild and push current EQ, preamp, speed & normalization filters", "Apply",
                delegate
                {
                    if (mpvEngine != null) mpvEngine.RefreshDsp();
                    DebugInfo("DSP filter chain refreshed (" + MpvPlayer.ActiveDspSummary() + ")");
                }, false));
            l.Add(BtnItem("equalizer", "Open Equalizer Sheet", "Open the interactive M3 Equalizer, AutoEQ & Tempo/Pitch sheet", "Open",
                delegate { EnsureEqualizerSheet().ShowDrawer(this, false); }, false));
            l.Add(BtnItem("download", "Test mpv-2.dll Installer (Simulated)", "Preview the native M3 mpv-2.dll download & wavy progress modal", "Demo",
                delegate
                {
                    EnsureMpvInstallOverlay().ShowSimulatedDemo(this);
                    SyncVolumeBallVisibility();
                }, false));
            l.Add(BtnItem("download", "Test mpv-2.dll Download (Live)",
                MpvPlayer.HasDll() ? "Run a live GitHub download + zip + PE verification dry run" : "Download and install mpv-2.dll from GitHub", "Test",
                delegate
                {
                    EnsureMpvInstallOverlay().ShowInstallModal(this, MpvPlayer.HasDll(), false);
                    SyncVolumeBallVisibility();
                }, false));
            l.Add(BtnItem("history", "Refresh Audio Stats", "Reload live engine, DSP & cache indicators", "Refresh",
                delegate { RefreshSettings(); }, false));
            return l;
        }

        if (sub == SettingsSub.DebugGallery)
        {
            string modeLabel = Theme.LightMode ? "Light" : "Dark";
            string styleName = (Theme.PaletteStyle >= 0 && Theme.PaletteStyle < Theme.PaletteStyleNames.Length)
                ? Theme.PaletteStyleNames[Theme.PaletteStyle]
                : "Default";
            l.Add(SecItem("Interactive Sandbox"));
            l.Add(BtnItem("palette", "Open M3 Component Gallery", "Launch detached side-by-side Material 3 token & component playground", "Open",
                delegate { OpenM3Gallery(); }, false));
            l.Add(StatItem("contrast", "Active Theme Tokens",
                modeLabel + " | Style: " + styleName + " | Dynamic Art: " + (Theme.DynamicTheme ? "On" : "Off"),
                string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", Theme.Accent.R, Theme.Accent.G, Theme.Accent.B),
                false, true));
            l.Add(BtnItem("palette", "Cycle Palette Style", "Step through Material 3 tonal palette algorithms in real time", "Next",
                delegate
                {
                    Theme.PaletteStyle = (Theme.PaletteStyle + 1) % Theme.PaletteStyleNames.Length;
                    ApplyThemeLive(true);
                    SaveSettings();
                    RefreshSettings();
                }, false));
            l.Add(BtnItem("contrast", "Toggle Light / Dark", "Quick-switch host & gallery theme polarity", "Switch",
                delegate
                {
                    Theme.LightMode = !Theme.LightMode;
                    ApplyThemeLive(true);
                    SaveSettings();
                    RefreshSettings();
                }, false));
            return l;
        }

        if (sub == SettingsSub.DebugDiagnostics)
        {
            int thCnt, heCnt, bnCnt, penCnt;
            long artBytes;
            ArtLoader.GetCacheStats(out thCnt, out heCnt, out bnCnt, out penCnt, out artBytes);
            int rtCnt, polyCnt, apCnt, icPathCnt, icSprCnt;
            long rtBytes, icBytes;
            Gfx.GetCacheStats(out rtCnt, out rtBytes, out polyCnt, out apCnt);
            MaterialIcons.GetCacheStats(out icPathCnt, out icSprCnt, out icBytes);

            l.Add(SecItem("Runtime Identity"));
            l.Add(StatItem("info", "Build Identity", "Publisher: " + BuildInfo.Publisher + " | Mode: DEV (METROLIST_DEV)", BuildInfo.AppDisplayName, false, true));
            l.Add(StatItem("storage", "DEV AppData Profile", AppDir(), Environment.ProcessorCount + " CPU cores", false, true));
            l.Add(StatItem("storage", "Shared Runtime Assets", SharedRuntimeDir(), MpvPlayer.HasDll() ? "mpv-2.dll OK" : "Missing", false, MpvPlayer.HasDll()));
            l.Add(StatItem("stats", "Active In-Memory Caches",
                string.Format("Art: {0} ({1}) | Round/Poly: {2} ({3}) | Sprites: {4}/{5}", thCnt + heCnt + bnCnt, FmtMb(artBytes), rtCnt + polyCnt + apCnt, FmtMb(rtBytes), icSprCnt, icPathCnt),
                FmtMb(artBytes + rtBytes + icBytes), false, true));

            l.Add(SecItem("Logs & Developer Tools"));
            int evCount = DiagnosticsLogService.PlaybackEventCount;
            l.Add(BtnItem("tune", "Playback Event Log", evCount + (evCount == 1 ? " event recorded" : " events recorded"), "Open",
                delegate { PlaybackLogDialog.Show(this); }, false));
            int crashCount = DiagnosticsLogService.ListCrashLogFiles().Count;
            l.Add(BtnItem("info", "Crash Logs", crashCount + (crashCount == 1 ? " crash report saved" : " crash reports saved"), "Open",
                delegate { CrashLogsDialog.Show(this); }, false));
            l.Add(BtnItem("palette", "Replay Onboarding Wizard", "Open first-run theme & sign-in wizard", "Open",
                delegate { OpenOnboardingWizard(); }, false));
            l.Add(BtnItem("download", "Open Update Screen (Sample)", "Inspect full M3 Expressive update screen with sample changelog", "Open",
                delegate
                {
                    AppUpdateReleaseInfo sample = new AppUpdateReleaseInfo();
                    sample.Tag = "v2.1.0";
                    sample.VersionDisplay = "2.1.0";
                    sample.ReleaseTitle = "Audio & UI polish";
                    sample.PublishedDate = DateTime.Now.ToString("yyyy-MM-dd");
                    sample.AssetSizeBytes = 18454937L;
                    sample.IsUpdateAvailable = true;
                    sample.CheckedAtUtc = DateTime.UtcNow;
                    sample.Body = "# Desktop polish, rebuilt\nSmoother animations, faster startup, and a refreshed in-app updater.\n## Highlights\n- In-app M3 Expressive updater with wavy progress bar (@zerocritdamage)\n- Native Windows DWM minimize & restore animations\n- Borderless corner resize reveal animation\n## Fixes\n- Fixed taskbar spam horizontal growth\n- More reliable downloads and lyrics sync\n\nFull changelog:\nhttps://github.com/zerocritdamage/metrolist-desktop/releases";
                    OpenAppUpdateScreen(sample, false);
                }, false));
            l.Add(BtnItem("download", "Open Update Modal (Sample)", "Inspect the centered Update available prompt modal", "Open",
                delegate
                {
                    AppUpdateReleaseInfo sample = new AppUpdateReleaseInfo();
                    sample.Tag = "v2.1.0";
                    sample.VersionDisplay = "2.1.0";
                    sample.ReleaseTitle = "Audio & UI polish";
                    sample.PublishedDate = DateTime.Now.ToString("yyyy-MM-dd");
                    sample.AssetSizeBytes = 18454937L;
                    sample.IsUpdateAvailable = true;
                    sample.CheckedAtUtc = DateTime.UtcNow;
                    sample.Body = "# Desktop polish, rebuilt\nSmoother animations, faster startup, and a refreshed in-app updater.\n## Highlights\n- In-app M3 Expressive updater (@zerocritdamage)\n- Native Windows DWM animations";
                    EnsureUpdateAvailableOverlay().ShowUpdateModal(this, sample);
                    LayoutAll();
                }, false));
            l.Add(BtnItem("download", "Open Update Installing Demo", "Simulate live wavy Downloading and Installing progress", "Play",
                delegate
                {
                    AppUpdateReleaseInfo sample = new AppUpdateReleaseInfo();
                    sample.Tag = "v2.1.0";
                    sample.VersionDisplay = "2.1.0";
                    sample.ReleaseTitle = "Audio & UI polish";
                    sample.PublishedDate = DateTime.Now.ToString("yyyy-MM-dd");
                    sample.AssetSizeBytes = 18454937L;
                    sample.IsUpdateAvailable = true;
                    sample.CheckedAtUtc = DateTime.UtcNow;
                    sample.Body = "# Desktop polish, rebuilt\nSmoother animations, faster startup, and a refreshed in-app updater.\n## Highlights\n- In-app M3 Expressive updater with wavy progress bar (@zerocritdamage)\n- Native Windows DWM minimize & restore animations\n- Borderless corner resize reveal animation";
                    OpenAppUpdateScreen(sample, false);
                    appUpdateOverlay.StartSimulatedInstallDemo(sample, DateTime.UtcNow);
                }, false));
            l.Add(BtnItem("download", "Open What's New Sheet (Sample)", "Inspect the post-update What's new bottom sheet", "Open",
                delegate
                {
                    string sampleMd = "# Desktop polish, rebuilt\nSmoother animations, faster startup, and a refreshed in-app updater.\n## Highlights\n- In-app M3 Expressive updater with wavy progress bar (@zerocritdamage)\n- Native Windows DWM minimize & restore animations\n- Borderless corner resize reveal animation\n- Post-update What's new bottom sheet\n## Fixes\n- Fixed taskbar spam horizontal growth\n- More reliable downloads and lyrics sync\n\nFull changelog:\nhttps://github.com/zerocritdamage/metrolist-desktop/releases";
                    EnsureWhatsNewSheet().ShowWhatsNew(this, "2.1.0", sampleMd);
                    LayoutAll();
                }, false));
            l.Add(BtnItem("storage", "Open DEV AppData Folder", "Open isolated Metrolist-Dev profile directory in Explorer", "Open",
                delegate { try { Process.Start("explorer.exe", AppDir()); } catch { } }, false));
            return l;
        }

        // SettingsSub.Debug (Categorized Debug Suite Hub)
        l.Add(SecItem("Build Environment"));
        l.Add(StatItem("info", BuildInfo.AppDisplayName + " (" + BuildInfo.Publisher + ")",
            "Isolated DEV profile: " + BuildInfo.AppDataFolderName + " | " + Environment.ProcessorCount + " logical cores",
            "DEV", false, true));
        l.Add(BtnItem("stats", "Open Resource Monitor", "Launch detached live CPU, RAM, FPS & service profiler window", "Open",
            delegate { OpenResourceMonitor(); }, false));
        l.Add(BtnItem("palette", "Open M3 Component Gallery", "Launch detached Material 3 tokens & interactive component sandbox", "Open",
            delegate { OpenM3Gallery(); }, false));

        l.Add(SecItem("Debug Categories"));
        l.Add(NavItem("stats", "Performance & Profiler", "FPS overlay, Resource Monitor, Eco mode, FPS cap, GPU & RAM trim", SettingsSub.DebugPerformance));
        l.Add(NavItem("info", "Toasts & Notifications", "Error priority, Undo snackbars, Listen Together & Tray balloon tests", SettingsSub.DebugToasts));
        l.Add(NavItem("equalizer", "Playback & Audio Lab", "libmpv state, DSP filter summary, stream source & cache tools", SettingsSub.DebugAudio));
        l.Add(NavItem("palette", "M3 Component Gallery", "Live Material 3 color tokens, typography & component sandbox", SettingsSub.DebugGallery));
        l.Add(NavItem("storage", "Diagnostics & Logs", "Playback log, crash logs, cache counts, onboarding & DEV folder", SettingsSub.DebugDiagnostics));
        return l;
    }

    const string DebugUser = "John Doe";

    void DebugInfo(string msg)
    {
        if (undoSnackbar != null) undoSnackbar.ShowMessage(msg, null, 3200);
    }

    void DebugJoinToast(string name, int queued)
    {
        ListenTogetherJoinToast jt = EnsureListenTogetherJoinToast();
        jt.OnPreviewAction = delegate(string m) { DebugInfo(m + " (preview)"); };
        jt.ShowPreview(name, queued);
        LayoutAll();
    }

    void DebugUserToast(string action)
    {
        if (undoSnackbar != null)
            undoSnackbar.ShowTrackNotification(DebugUser + " " + action, DebugTrack(), null, 3200, null);
    }

    Track DebugTrack()
    {
        if (cur != null) return cur;
        Track t = new Track();
        t.Src = "yt:dQw4w9WgXcQ";
        t.Title = "Sample Song";
        t.Artist = "Sample Artist";
        return t;
    }

    void DebugShowError(string title, string msg, bool withRetry)
    {
        if (undoSnackbar == null) return;
        Action retry = null;
        if (withRetry)
            retry = delegate { if (undoSnackbar != null) undoSnackbar.ShowMessage("Retry pressed", null, 2000); };
        undoSnackbar.ShowError(title, msg, retry, 6500);
    }

    void DebugPriorityTest()
    {
        if (undoSnackbar == null) return;
        undoSnackbar.Dismiss();
        undoSnackbar.ShowMessage("Info toast (will be replaced)", null, 4000);
        int step = 0;
        System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
        t.Interval = 900;
        t.Tick += delegate
        {
            step++;
            if (undoSnackbar == null) { t.Stop(); t.Dispose(); return; }
            if (step == 1)
                undoSnackbar.ShowError("Error on top", "This replaced the info toast.", null, 6500);
            else if (step == 2)
                undoSnackbar.ShowMessage("This info toast should be ignored", null, 3000);
            else
            {
                t.Stop();
                t.Dispose();
            }
        };
        t.Start();
    }
}
