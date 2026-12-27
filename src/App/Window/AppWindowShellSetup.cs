using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Window constructor shell initialization and startup event wiring for AppWindow
partial class AppWindow
{
    void PaintVisibleStartupSurfaceNow()
    {
        Invalidate(false);
        Update();
        if (titleBar != null && !titleBar.IsDisposed && titleBar.Visible)
            titleBar.Refresh();
        if (startupSplash != null && !startupSplash.IsDisposed && startupSplash.Visible)
        {
            startupSplash.Refresh();
            return;
        }
        if (mpvInstallOverlay != null && !mpvInstallOverlay.IsDisposed && mpvInstallOverlay.Visible)
        {
            mpvInstallOverlay.Refresh();
            return;
        }
        for (int i = 0; i < Controls.Count; i++)
        {
            Control c = Controls[i];
            if (c != null && !c.IsDisposed && c.Visible && c != titleBar)
                c.Refresh();
        }
    }

    void InitializeWindowShell(string[] args)
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = BuildInfo.AppDisplayName;
        Theme.ApplyPalette(Theme.PaletteIndex, Theme.LightMode);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        int workW = 1280, workH = 720;
        try { workW = Screen.PrimaryScreen.WorkingArea.Width; workH = Screen.PrimaryScreen.WorkingArea.Height; } catch { }
        int initW = Dimensions.WindowWidthPx;
        int initH = Dimensions.WindowHeightPx;
        if (initW > workW - 16 || initH > workH - 16)
        {
            float fitScale = Math.Min((workW - 16f) / Dimensions.WindowWidthDp, (workH - 16f) / Dimensions.WindowHeightDp);
            float clampedScale = Math.Max(Dimensions.BaseUiScale * 0.70f, Math.Min(Dimensions.UiScale, fitScale));
            Dimensions.SetLiveUiScale(clampedScale, Dimensions.UserScalePercent);
            initW = Dimensions.WindowWidthPx;
            initH = Dimensions.WindowHeightPx;
        }
        MinimumSize = new Size(
            (int)Math.Round(Dimensions.WindowWidthDp * Dimensions.BaseUiScale * 0.70f),
            (int)Math.Round(Dimensions.WindowHeightDp * Dimensions.BaseUiScale * 0.70f));
        MaximumSize = Size.Empty;
        SetWindowSizeExplicit(initW, initH);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        AllowDrop = true;
        appIcon = LoadIcon();
        Icon = appIcon;
        try { logoBmp = appIcon.ToBitmap(); } catch { }

        LoadSettings();
        ArtLoader.DisableImages = simplifiedMode;
        bool hasMediaLaunchArgs = false;
        if (args != null && args.Length > 0)
        {
            for (int ai = 0; ai < args.Length; ai++)
            {
                string a = args[ai];
                if (string.IsNullOrEmpty(a)) continue;
                if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase))
                    launchMinimizedArg = true;
                else
                    hasMediaLaunchArgs = true;
            }
        }
        if (hasSavedWinBounds)
        {
            try
            {
                Rectangle savedRect = new Rectangle(savedWinX, savedWinY, savedWinW, savedWinH);
                Rectangle? targetWa = null;
                Screen[] screens = Screen.AllScreens;
                for (int si = 0; si < screens.Length; si++)
                {
                    Rectangle wa = screens[si].WorkingArea;
                    Rectangle overlap = Rectangle.Intersect(savedRect, wa);
                    if (overlap.Width >= 80 && overlap.Height >= 80)
                    {
                        targetWa = wa;
                        break;
                    }
                }
                if (targetWa.HasValue)
                {
                    Rectangle wa = targetWa.Value;
                    int nw = initW;
                    int nh = initH;
                    if (IsValidPortraitWindowSize(savedWinW, savedWinH))
                    {
                        if (savedWinW > wa.Width - 16 || savedWinH > wa.Height - 16)
                        {
                            float unusedScale;
                            ComputeAspectResizeTarget(savedWinW, savedWinH, wa, MinimumSize, out unusedScale, out nw, out nh);
                        }
                        else
                        {
                            nw = savedWinW;
                            nh = savedWinH;
                        }
                    }
                    int nx = Math.Max(wa.Left, Math.Min(wa.Right - nw, savedWinX));
                    int ny = Math.Max(wa.Top, Math.Min(wa.Bottom - nh, savedWinY));
                    StartPosition = FormStartPosition.Manual;
                    SetWindowBoundsExplicit(nx, ny, nw, nh);
                }
            }
            catch { }
        }
        Theme.ApplyPalette(Theme.PaletteIndex, Theme.LightMode);
        if (!hasMediaLaunchArgs && Theme.DynamicTheme)
            TryApplySavedSessionSeedBeforeUi();
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        LoadPlaylists();
        LoadTrackOverrides();
        LoadCache();
        LoadOnline();
        LoadHistory();
        LoadRecentSearches();
        Taste.Load();
        MusicRecognitionService.LoadHistory();
        EpisodeProgressService.Load();
        ArtistAliasService.Load();
        if (PluginManager.PluginsEnabled)
        {
            PluginManager.Reload(AppDir());
            ApplyActivePluginTheme(false);
        }
        RebuildMaps();
        InitPlayer();
        ArtLoader.UI = this;

        BuildUi();
        BuildTray();
        BuildDynamicIsland();

        taskbarThumbBar = new TaskbarThumbBar();
        taskbarThumbBar.OnPrev = delegate { Prev(); };
        taskbarThumbBar.OnPlayPause = delegate { TogglePlay(); };
        taskbarThumbBar.OnNext = delegate { Advance(false); };
        taskbarThumbBar.OnLike = delegate { if (cur != null) ToggleLike(cur); };

        mediaControls = new WindowsMediaControls();
        mediaControls.OnPlay = delegate { if (cur != null && !expectPlaying) TogglePlay(); };
        mediaControls.OnPause = delegate { if (cur != null && expectPlaying) TogglePlay(); };
        mediaControls.OnStop = delegate { if (cur != null && expectPlaying) TogglePlay(); };
        mediaControls.OnNext = delegate { Advance(false); };
        mediaControls.OnPrev = delegate { Prev(); };
        mediaControls.OnSeekSeconds = delegate(double sec) { if (cur != null) SeekTo(sec); };

        backMouseFilter = new BackMouseMessageFilter(this);
        Application.AddMessageFilter(backMouseFilter);
        resizeBorderFilter = new ResizeBorderMessageFilter(this);
        Application.AddMessageFilter(resizeBorderFilter);

        ListenTogetherService.StateChanged = delegate
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (!ListenTogetherService.IsConnected)
                    {
                        lastAppliedUiRemoteRev = 0;
                        pendingRemoteSyncVideoId = null;
                        pendingRemoteSyncRev = 0;
                    }
                    if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
                    if (listenTogetherJoinToast != null) listenTogetherJoinToast.SyncPendingRequests();
                    if (list != null && list.Visible) list.Invalidate();
                    if (queueSidebar != null && queueSidebar.Visible) queueSidebar.Invalidate();
                    if (playerView != null && playerView.Visible) playerView.Invalidate();
                    if (view == ViewKind.ListenTogether) RefreshList(true);
                    if (view == ViewKind.Settings && settingsSub == SettingsSub.IslandTray) RefreshSettings();
                    SyncDiscordPresence();
                }));
            }
            catch { }
        };
        ListenTogetherService.JoinRequestReceived = delegate(string uid, string uname)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (ListenTogetherService.BringToFrontOnJoin)
                        BringAppToFront();
                    EnsureListenTogetherJoinToast().SyncPendingRequests();
                    LayoutAll();
                    if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
                }));
            }
            catch { }
        };
        ListenTogetherService.KickedOrRejected = delegate(string msg)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (undoSnackbar != null && !string.IsNullOrEmpty(msg))
                        undoSnackbar.ShowMessage(msg, null, 3800);
                    if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
                    SyncDiscordPresence();
                }));
            }
            catch { }
        };
        ListenTogetherService.SongSuggestionReceived = delegate(ListenTogetherSuggestion sug, bool autoPlayNow)
        {
            if (sug == null || string.IsNullOrEmpty(sug.TrackId)) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || !ListenTogetherService.IsHost) return;
                    Track onlineT = GetOnline(sug.TrackId, string.IsNullOrEmpty(sug.Title) ? sug.TrackId : sug.Title,
                        string.IsNullOrEmpty(sug.Artist) ? "Unknown Artist" : sug.Artist, sug.DurationSec, "");
                    if (autoPlayNow)
                    {
                        StartQueue(new List<Track> { onlineT }, 0, false);
                        if (undoSnackbar != null)
                        {
                            string hdr = !ListenTogetherService.SongVotingEnabled
                                ? ((sug.SuggestedBy ?? "Guest") + " changed song")
                                : "Vote passed \u2022 Now playing";
                            undoSnackbar.ShowTrackNotification(hdr, onlineT, null, 3600, null);
                        }
                    }
                    else if (undoSnackbar != null)
                    {
                        string targetStr = ListenTogetherService.EffectiveVotesRequired > 0 ? ("/" + ListenTogetherService.EffectiveVotesRequired) : "";
                        string hdr = (sug.SuggestedBy ?? "Guest") + " voted (" + sug.VoteCount + targetStr + ")";
                        undoSnackbar.ShowTrackNotification(hdr, onlineT, delegate
                        {
                            ListenTogetherService.ApproveSuggestion(onlineT.VideoId);
                            StartQueue(new List<Track> { onlineT }, 0, false);
                        }, 5500, "Play");
                    }
                    if (list != null && list.Visible) list.Invalidate();
                    if (queueSidebar != null && queueSidebar.Visible) queueSidebar.Invalidate();
                    if (playerView != null && playerView.Visible) playerView.Invalidate();
                    if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
                }));
            }
            catch { }
        };
        ListenTogetherService.HostFreestyleRequestPending = delegate
        {
            try { BeginInvoke(new Action(DrainPendingHostFreestyleRequest)); }
            catch { }
        };
        ListenTogetherService.GuestControlReceived = delegate(string cmd, double posSec, string fromUser)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || !ListenTogetherService.IsHost || ListenTogetherService.SongVotingEnabled) return;
                    if (string.Equals(cmd, "next", StringComparison.OrdinalIgnoreCase))
                    {
                        Advance(false);
                    }
                    else if (string.Equals(cmd, "prev", StringComparison.OrdinalIgnoreCase))
                    {
                        Prev(true);
                    }
                    else if (string.Equals(cmd, "seek", StringComparison.OrdinalIgnoreCase))
                    {
                        SeekTo(Math.Max(0.0, posSec));
                    }
                    else if (string.Equals(cmd, "play", StringComparison.OrdinalIgnoreCase))
                    {
                        double hostPos = 0.0;
                        try { if (EngOk) hostPos = mpvEngine.Position; } catch { }
                        if (posSec >= 0.0 && Math.Abs(posSec - hostPos) > 2.0) SeekTo(posSec);
                        if (!expectPlaying) TogglePlay();
                    }
                    else if (string.Equals(cmd, "pause", StringComparison.OrdinalIgnoreCase))
                    {
                        if (expectPlaying) TogglePlay();
                    }
                    else if (string.Equals(cmd, "qmove", StringComparison.OrdinalIgnoreCase))
                    {
                        int packed = (int)Math.Round(posSec * 1000.0);
                        int fromIdx = packed / 10000;
                        int toIdx = packed % 10000;
                        ReorderQueue(fromIdx, toIdx, true);
                    }
                    else if (string.Equals(cmd, "qclear", StringComparison.OrdinalIgnoreCase))
                    {
                        queue.Clear();
                        baseQueue.Clear();
                        qIndex = -1;
                        RefreshQueueSidebar();
                        ListenTogetherService.BroadcastQueueSync(queue, true);
                    }
                }));
            }
            catch { }
        };
        ListenTogetherService.GuestQueueCommandReceived = delegate(string cmd, Track tr, string fromUser)
        {
            if (tr == null || string.IsNullOrEmpty(tr.VideoId)) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || !ListenTogetherService.IsHost || ListenTogetherService.SongVotingEnabled) return;
                    Track onlineT = GetOnline(tr.VideoId, string.IsNullOrEmpty(tr.Title) ? tr.VideoId : tr.Title,
                        string.IsNullOrEmpty(tr.Artist) ? "Unknown Artist" : tr.Artist, tr.Dur, "");
                    if (string.Equals(cmd, "qnext", StringComparison.OrdinalIgnoreCase))
                    {
                        PlayNext(onlineT);
                        if (undoSnackbar != null)
                            undoSnackbar.ShowTrackNotification((fromUser ?? "Guest") + " queued next", onlineT, null, 3200, null);
                    }
                    else if (string.Equals(cmd, "qadd", StringComparison.OrdinalIgnoreCase))
                    {
                        Enqueue(onlineT);
                        if (undoSnackbar != null)
                            undoSnackbar.ShowTrackNotification((fromUser ?? "Guest") + " added to queue", onlineT, null, 3200, null);
                    }
                    else if (string.Equals(cmd, "qrem", StringComparison.OrdinalIgnoreCase))
                    {
                        int idx = FindTrackInList(queue, onlineT);
                        if (idx >= 0)
                        {
                            RemoveFromQueue(idx);
                            RefreshQueueSidebar();
                        }
                    }
                    else if (string.Equals(cmd, "qradio", StringComparison.OrdinalIgnoreCase))
                    {
                        StartRadioForTrack(onlineT);
                        if (undoSnackbar != null)
                            undoSnackbar.ShowTrackNotification((fromUser ?? "Guest") + " started radio", onlineT, null, 3200, null);
                    }
                }));
            }
            catch { }
        };
        ListenTogetherService.RemotePlaybackReceived = OnRemoteListenTogetherPlayback;
        ListenTogetherService.RemoteQueueBatchReceived = OnRemoteListenTogetherQueueBatch;
        ListenTogetherService.GetHostTrack = delegate { return cur; };
        ListenTogetherService.GetHostQueue = delegate { return new List<Track>(queue); };
        ListenTogetherService.GetHostPosition = delegate { try { return EngOk ? mpvEngine.Position : 0.0; } catch { return 0.0; } };
        ListenTogetherService.GetHostIsPlaying = delegate { return expectPlaying; };
        IntegrationsService.DiscordJoinRequested = OnDiscordJoinSecret;

        ArtLoader.ThumbLoaded = delegate
        {
            if (list != null && list.IsScrolling)
            {
                thumbDirtyPending = true;
                return;
            }
            if (unchecked(Environment.TickCount - lastThumbPaintTick) < 40)
            {
                thumbDirtyPending = true;
                return;
            }
            FlushThumbLoadedUi();
        };

        uiTimer = new System.Windows.Forms.Timer();
        uiTimer.Interval = 33;
        uiTimer.Tick += OnUiTick;
        uiTimer.Start();

        metaTimer = new System.Windows.Forms.Timer();
        metaTimer.Interval = 4;
        metaTimer.Tick += OnMetaTick;

        hoverTimer = new System.Windows.Forms.Timer();
        hoverTimer.Interval = 350;
        hoverTimer.Tick += OnHoverTimer;

        bgTrimTimer = new System.Windows.Forms.Timer();
        bgTrimTimer.Interval = 6000;
        bgTrimTimer.Tick += delegate
        {
            bgTrimTimer.Stop();
            if (!IsDisposed && (WindowState == FormWindowState.Minimized || !Visible))
                TrimTransientMemoryForBackground();
        };

        DragEventHandler onDragEnter = null;
        EventHandler onDragLeave = null;
        DragEventHandler onDragDrop = null;

        onDragEnter = delegate(object s, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                ShowFileDropHintOverlay(onDragEnter, onDragLeave, onDragDrop);
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        };
        onDragLeave = delegate
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || fileDropOverlay == null || !fileDropOverlay.Visible) return;
                    Point clientPt = PointToClient(Cursor.Position);
                    if (!ClientRectangle.Contains(clientPt))
                        fileDropOverlay.HideDropHint(false);
                }));
            }
            catch { }
        };
        onDragDrop = delegate(object s, DragEventArgs e)
        {
            if (fileDropOverlay != null) fileDropOverlay.HideDropHint(true);
            string[] paths = e.Data != null ? (e.Data.GetData(DataFormats.FileDrop) as string[]) : null;
            if (paths != null) HandleDroppedPaths(paths);
        };
        DragEnter += onDragEnter;
        DragLeave += onDragLeave;
        DragDrop += onDragDrop;
        if (list != null)
        {
            list.AllowDrop = true;
            list.DragEnter += onDragEnter;
            list.DragLeave += onDragLeave;
            list.DragDrop += onDragDrop;
        }
        LocationChanged += delegate
        {
            if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
                cornerResizeGrip.SyncPosition(this);
            if (volumeBall != null && !volumeBall.IsDisposed)
                volumeBall.SyncPosition(this);
            try
            {
                string dev = Screen.FromControl(this).DeviceName ?? "";
                if (dev != lastDisplayDevice)
                {
                    lastDisplayDevice = dev;
                    Anim.RefreshTargetHz(this);
                }
            }
            catch { }
        };
        SizeChanged += delegate
        {
            if (isCornerResizing)
                return;
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
                if (desiredWindowSize.Width > 0 && desiredWindowSize.Height > 0)
                    SetWindowSizeExplicit(desiredWindowSize.Width, desiredWindowSize.Height);
                return;
            }
            if (WindowState == FormWindowState.Minimized)
            {
                if (resizeOverlay != null && resizeOverlay.Visible) resizeOverlay.EndPreview();
                SyncDynamicIsland();
                if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
                {
                    cornerResizeGrip.SyncPosition(this);
                    cornerResizeGrip.SyncVisibility(this, false);
                }
                if (volumeBall != null && !volumeBall.IsDisposed)
                {
                    volumeBall.SyncPosition(this);
                    volumeBall.SyncVisibility(this, false);
                }
                if (bgTrimTimer != null)
                {
                    bgTrimTimer.Stop();
                    bgTrimTimer.Start();
                }
                return;
            }
            if (bgTrimTimer != null) bgTrimTimer.Stop();
            LayoutAll();
            InvalidateAllUiControls();
            Anim.Wake();
            SyncDynamicIsland();
            if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
            {
                cornerResizeGrip.SyncPosition(this);
                cornerResizeGrip.SyncVisibility(this, false);
            }
            if (volumeBall != null && !volumeBall.IsDisposed)
            {
                volumeBall.SyncPosition(this);
                volumeBall.SyncVisibility(this, false);
            }
#if METROLIST_DEV
            if (WindowState != FormWindowState.Minimized && (expectPlaying || IsDebugOverlayActive()))
                Anim.Wake();
#else
            if (WindowState != FormWindowState.Minimized && expectPlaying)
                Anim.Wake();
#endif
        };
        VisibleChanged += delegate
        {
            SyncDynamicIsland();
            if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
                cornerResizeGrip.SyncVisibility(this, isCornerResizing);
            if (volumeBall != null && !volumeBall.IsDisposed)
            {
                volumeBall.NotifyOnApp();
                volumeBall.SyncVisibility(this, IsResizeVisualActive);
            }
            if (!Visible)
            {
                TrimTransientMemoryForBackground();
                return;
            }
#if METROLIST_DEV
            if (Visible && WindowState != FormWindowState.Minimized && (expectPlaying || IsDebugOverlayActive()))
                Anim.Wake();
#else
            if (Visible && WindowState != FormWindowState.Minimized && expectPlaying)
                Anim.Wake();
#endif
        };
        Activated += delegate
        {
            if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
            {
                cornerResizeGrip.NotifyOnApp();
                cornerResizeGrip.SyncVisibility(this, isCornerResizing);
            }
            if (volumeBall != null && !volumeBall.IsDisposed)
            {
                volumeBall.NotifyOnApp();
                volumeBall.SyncVisibility(this, IsResizeVisualActive);
            }
#if METROLIST_DEV
            if (expectPlaying || IsDebugOverlayActive()) Anim.Wake();
#else
            if (expectPlaying) Anim.Wake();
#endif
        };
        FormClosing += OnClosing;
        FormClosed += delegate
        {
            UnregisterIslandLockHotKey();
            if (backMouseFilter != null)
            {
                try { Application.RemoveMessageFilter(backMouseFilter); } catch { }
                backMouseFilter = null;
            }
            if (resizeBorderFilter != null)
            {
                try { Application.RemoveMessageFilter(resizeBorderFilter); } catch { }
                resizeBorderFilter = null;
            }
            if (cookieFrameSub != null)
            {
                Anim.Unsubscribe(cookieFrameSub);
                cookieFrameSub = null;
            }
            if (cornerResizeSub != null)
            {
                Anim.Unsubscribe(cornerResizeSub);
                cornerResizeSub = null;
            }
            if (uiTimer != null) { uiTimer.Stop(); uiTimer.Dispose(); uiTimer = null; }
            if (metaTimer != null) { metaTimer.Stop(); metaTimer.Dispose(); metaTimer = null; }
            if (hoverTimer != null) { hoverTimer.Stop(); hoverTimer.Dispose(); hoverTimer = null; }
            if (bgTrimTimer != null) { bgTrimTimer.Stop(); bgTrimTimer.Dispose(); bgTrimTimer = null; }
            if (suggestTimer != null) { suggestTimer.Stop(); suggestTimer.Dispose(); suggestTimer = null; }
            if (homeBgRefreshTimer != null) { homeBgRefreshTimer.Stop(); homeBgRefreshTimer.Dispose(); homeBgRefreshTimer = null; }
            if (tips != null) { tips.Dispose(); tips = null; }
            barBmp = null; // Borrowed from ArtLoader; never dispose here.
            try { Anim.Shutdown(); } catch { }
            try { Direct2DEngine.Shutdown(); } catch { }
            IntegrationsService.ShutdownDiscordRpc();
            ListenTogetherService.LeaveRoom(false);
            try { if (island != null && !island.IsDisposed) { island.Close(); island.Dispose(); } island = null; } catch { }
#if METROLIST_DEV
            ShutdownDebugOverlay();
#endif
            try { if (startupSplash != null) startupSplash.DismissImmediate(); } catch { }
            try { if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed) { cornerResizeGrip.Close(); cornerResizeGrip.Dispose(); cornerResizeGrip = null; } } catch { }
            try { if (volumeBall != null && !volumeBall.IsDisposed) { volumeBall.Close(); volumeBall.Dispose(); volumeBall = null; } } catch { }
            try { if (trayMenu != null && !trayMenu.IsDisposed) { trayMenu.Close(); trayMenu.Dispose(); } } catch { }
            try { if (selectionMenuOverlay != null && !selectionMenuOverlay.IsDisposed) { selectionMenuOverlay.Close(); selectionMenuOverlay.Dispose(); selectionMenuOverlay = null; } } catch { }
            try { if (taskbarThumbBar != null) { taskbarThumbBar.Dispose(); taskbarThumbBar = null; } } catch { }
            try { if (mediaControls != null) { mediaControls.Dispose(); mediaControls = null; } } catch { }
            AppCursors.Shutdown();
            if (tray != null)
            {
                tray.Visible = false;
                tray.Dispose();
                tray = null;
            }
            DisposeWrappedSoundtrack();
            try { if (mpvEngine != null) mpvEngine.Dispose(); } catch { }
        };

        Shown += delegate
        {
            try
            {
                Gfx.ApplyWindowChrome(Handle, !Theme.LightMode);
                LayoutAll();
                if (launchMinimizedArg)
                {
                    if (startupSplash != null && startupSplash.IsActive)
                    {
                        startupSplashDone = true;
                        startupSplash.DismissImmediate();
                    }
                    RunPostStartupTasks();
                    UncloakInitialWindow();
                    BeginInvoke(new Action(delegate { if (!IsDisposed) MinimizeToTray(); }));
                }
                else
                {
                    if (!MpvPlayer.HasDll())
                    {
                        if (startupSplash != null && startupSplash.IsActive)
                        {
                            startupSplashDone = true;
                            startupSplash.DismissImmediate();
                        }
                        RunPostStartupTasks();
                        AskInstallMpv();
                    }
                    if (!onboardingDone && !File.Exists(Path.Combine(AppDir(), "settings.txt")))
                    {
                        if (startupSplash != null && startupSplash.IsActive)
                        {
                            startupSplashDone = true;
                            startupSplash.DismissImmediate();
                        }
                        RunPostStartupTasks();
                        onboardingDone = true;
                        SaveSettings();
                        if (mpvInstallOverlay == null || !mpvInstallOverlay.Visible)
                            OpenOnboardingWizard();
                        else
                            BeginInvoke(new Action(delegate { if (!IsDisposed) OpenOnboardingWizard(); }));
                    }
                    if (startupSplash != null && startupSplash.IsActive)
                        startupSplash.BeginClock();
                    LayoutAll();
                    PaintVisibleStartupSurfaceNow();
                    UncloakInitialWindow();
                    BringAppToFront();
                    if (startupSplash == null || !startupSplash.IsActive)
                        RunPostStartupTasks();
                }
            }
            finally
            {
                UncloakInitialWindow();
            }

            BeginInvoke(new Action(delegate
            {
                if (IsDisposed) return;
                try
                {
                    lastDisplayDevice = Screen.FromControl(this).DeviceName ?? "";
                    Anim.RefreshTargetHz(this);
                }
                catch { }
            }));
        };

        ApplyLoadedSettings();
        Direct2DEngine.Enabled = debugGpuAccel;
        Anim.SetFpsOverride(debugFpsLimit);
        Anim.SetEcoMode(ecoMode);
#if METROLIST_DEV
        SetDebugShowFps(debugShowFps);
#endif
        ApplyThemeColorsToControls();
        LayoutAll();
        SetView(ViewKind.Home);
        if (!hasMediaLaunchArgs)
        {
            RestorePlaybackSession();
            LayoutAll();
        }
        if (!hasMediaLaunchArgs && !launchMinimizedArg)
        {
            bool waitAuthBoot = !BrowserSessionService.DetectionComplete && BrowserSessionService.HasSavedSessionFile();
            if (startupSplash != null)
            {
                startupSplash.Start(this, waitAuthBoot ? "Restoring session..." : "Loading your music...");
                LayoutAll();
            }
        }
        StartBootPrewarm();
        if (simplifiedMode)
            TryCompleteStartupSplash(true);
        BrowserSessionService.RestoreSavedSessionAsync(delegate
        {
            try { BeginInvoke(new Action(OnBrowserSessionChanged)); } catch { }
        });

        if (hasMediaLaunchArgs)
        {
            string[] startupArgs = new string[args.Length];
            Array.Copy(args, startupArgs, args.Length);
            Shown += delegate { HandleLaunchArgs(startupArgs); };
        }
    }

    void ShowFileDropHintOverlay(DragEventHandler onDragEnter, EventHandler onDragLeave, DragEventHandler onDragDrop)
    {
        if (fileDropOverlay == null || fileDropOverlay.IsDisposed)
        {
            fileDropOverlay = new FileDropOverlay();
            fileDropOverlay.DragEnter += onDragEnter;
            fileDropOverlay.DragLeave += onDragLeave;
            fileDropOverlay.DragDrop += onDragDrop;
            Controls.Add(fileDropOverlay);
        }

        IK icon;
        string title;
        string sub;
        if (view == ViewKind.Collection && colPlaylist != null)
        {
            icon = IK.PlaylistAdd;
            title = "Drop to add to \"" + colPlaylist.Name + "\"";
            sub = "Drop folders or audio files (MP3, FLAC, M4A, Opus, WebM)";
        }
        else if (view == ViewKind.Collection && string.Equals(colKey, "uploaded", StringComparison.OrdinalIgnoreCase))
        {
            icon = IK.CloudUpload;
            title = "Drop music to add offline";
            sub = "Folders and audio files will be added to Uploaded";
        }
        else if (view == ViewKind.Playlists)
        {
            icon = IK.CloudUpload;
            title = "Drop folder to create playlist";
            sub = "Folders become named playlists \u2022 Or drop audio files to add";
        }
        else
        {
            icon = IK.Note;
            title = "Drop audio files to play";
            sub = "Drop a folder in Library to auto-create a playlist";
        }

        fileDropOverlay.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
        fileDropOverlay.ShowDropHint(this, icon, title, sub);
    }
}
