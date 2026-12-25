using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{    // ===============================================================
    //  UI state helpers
    // ===============================================================
    bool IsLoadingNow()
    {
        return cur != null && expectPlaying && (waitingForCache || !sawPlaying) && !(mpvEngine != null && mpvEngine.OldStillPlaying);
    }

    void SyncPlayerViewState()
    {
        if (playerView == null) return;
        playerView.IsPlaying = expectPlaying;
        playerView.IsLiked = cur != null && IsLiked(cur);
        playerView.ChannelId = cur != null ? (cur.ChannelId ?? "") : "";
        playerView.TrackSrc = cur != null ? (cur.Src ?? "") : "";
        playerView.ShowRomanization = lyricsRomanization;
        playerView.LyricsOffsetMs = lyricsOffsetMs;
        if (sleepTimerOverlay != null)
        {
            sleepTimerOverlay.SleepDefaultMinutes = sleepDefaultMinutes;
            sleepTimerOverlay.SleepStopWhenTimerEndsDefault = sleepStopWhenTimerEndsDefault;
            sleepTimerOverlay.SleepFadeOutDefault = sleepFadeOutDefault;
        }
        playerView.Artists = cur != null ? cur.Artists : null;
        playerView.DurationSec = cur != null ? cur.Dur : 0;
        playerView.ShuffleOn = shuffle;
        playerView.RepeatMode = repeat;
        playerView.Progress = playbackProgress;
        playerView.TimeCur = timeCur ?? "0:00";
        playerView.TimeTot = timeTot ?? "0:00";
        playerView.VolumePct = CurrentVolume;
        if (playerView.Visible) { Anim.Wake(); playerView.Invalidate(); }
        if (queueSidebar != null)
        {
            queueSidebar.Playing = expectPlaying;
            queueSidebar.ShuffleOn = shuffle;
            queueSidebar.RepeatMode = repeat;
            queueSidebar.SleepTimerLabel = playerView.SleepTimerLabel;
            queueSidebar.Locked = queueLocked;
            queueSidebar.AutoplayOn = autoPlayRadio;
            queueSidebar.FilterMode = queueFilter;
            if (queueSidebar.Visible) queueSidebar.Invalidate();
        }
        SyncDynamicIsland();
    }

    void SyncDynamicIsland()
    {
        if (island == null || island.IsDisposed) return;
        island.TrackTitle = cur != null ? (cur.Title ?? "") : "";
        island.TrackArtist = cur != null ? (cur.ArtistShown ?? "") : "";
        island.AlbumArt = cur != null ? barBmp : null;
        if (island.AccentColor != Theme.Accent)
        {
            island.AccentColor = Theme.Accent;
            island.RefreshTheme();
        }
        island.IsPlaying = expectPlaying && cur != null;
        island.IsLiked = cur != null && IsLiked(cur);
        island.RepeatMode = repeat;
        island.ShowLyrics = dynamicIslandLyrics;
        island.MouseLocked = dynamicIslandMouseLock;
        island.FloatingMiniMode = dynamicIslandStyle == 1;
        island.FloatingXFrac = dynamicIslandPosX;
        island.FloatingYFrac = dynamicIslandPosY;
        SyncTrayMenuState();
        island.VolumePct = CurrentVolume;
        island.Muted = IsMuted;
        island.SyncProgress(playbackProgress);
        island.TimeCur = timeCur ?? "0:00";
        island.TimeTot = timeTot ?? "0:00";
        island.ShowRomanization = playerView != null ? playerView.ShowRomanization : true;
        island.LyricsOffsetMs = playerView != null ? playerView.LyricsOffsetMs : 0;
        if (cur == null)
        {
            island.LyricsLines = null;
            island.LyricsSynced = false;
            island.LyricsStatus = "";
        }
        else if (curLyrics != null && lyricsFor == cur)
        {
            island.LyricsLines = curLyrics.Lines;
            island.LyricsSynced = curLyrics.Synced && LyricsService.HasRealSyncTimestamps(curLyrics.Lines);
            island.LyricsStatus = curLyrics.Status;
        }
        else
        {
            island.LyricsLines = null;
            island.LyricsSynced = false;
            island.LyricsStatus = "Looking for lyrics...";
        }

        bool minimized = (WindowState == FormWindowState.Minimized || !Visible) && !exiting;
        if (!minimized) islandDismissed = false;
        dynamicIslandEnabled = dynamicIslandMode != 0;
        bool shouldShow = false;
        if (!exiting && !islandDismissed)
        {
            if (dynamicIslandMode == 1) shouldShow = minimized;
            else if (dynamicIslandMode == 2) shouldShow = (cur != null || minimized);
        }
        island.SetDesiredVisible(shouldShow, this);
    }

    void SyncTrayMenuState()
    {
        if (trayMenu == null || trayMenu.IsDisposed) return;
        trayMenu.UpdateState(
            cur != null ? (cur.Title ?? "") : "",
            cur != null ? (cur.ArtistShown ?? "") : "",
            cur != null ? barBmp : null,
            cur != null,
            expectPlaying && cur != null,
            dynamicIslandMouseLock,
            CurrentVolume,
            IsMuted);
    }

    void AttachTaskbarThumbBar(bool forceReadd)
    {
        if (taskbarThumbBar == null || !IsHandleCreated) return;
        bool hasTr = cur != null;
        taskbarThumbBar.Attach(Handle, expectPlaying && hasTr, hasTr, hasTr && IsLiked(cur), forceReadd);
    }

    string GetBrowseActivityText()
    {
        switch (view)
        {
            case ViewKind.Home: return "Browsing Home";
            case ViewKind.Search: return "Searching for music";
            case ViewKind.Playlists: return "Browsing Library";
            case ViewKind.Collection: return !string.IsNullOrEmpty(colTitle) ? ("Browsing " + colTitle) : "Browsing Playlist";
            case ViewKind.Explore: return "Exploring Charts";
            case ViewKind.Artist:
            case ViewKind.ArtistItems: return !string.IsNullOrEmpty(artistName) ? ("Viewing " + artistName) : "Viewing Artist";
            case ViewKind.Album: return !string.IsNullOrEmpty(albumTitle) ? ("Viewing " + albumTitle) : "Viewing Album";
            case ViewKind.ListenTogether: return "In Listen Together";
            case ViewKind.Settings:
            case ViewKind.Stats:
            case ViewKind.History:
            case ViewKind.Offline: return "Idle in Metrolist";
            default: return "Browsing songs";
        }
    }

    void SyncDiscordPresence()
    {
        if (simplifiedMode) return;
        double curPos = 0.0;
        if (cur != null && EngOk)
        {
            try { curPos = Math.Max(0.0, mpvEngine.Position); } catch { }
        }
        string roomCode = ListenTogetherService.IsConnected ? (ListenTogetherService.RoomCode ?? "") : "";
        int roomUsers = ListenTogetherService.IsConnected ? Math.Max(1, ListenTogetherService.GetUsersSnapshot().Count) : 0;
        IntegrationsService.UpdateDiscordPresence(cur, expectPlaying && cur != null, curPos, GetBrowseActivityText(), roomCode, roomUsers);
    }

    void BringAppToFront()
    {
        ShowMain();
        try
        {
            if (WindowState == FormWindowState.Minimized) Util.ShowWindow(Handle, 9);
            bool prevTop = TopMost;
            TopMost = true;
            Activate();
            Util.SetForegroundWindow(Handle);
            TopMost = prevTop;
        }
        catch { }
    }

    void OnDiscordJoinSecret(string rawSecret)
    {
        try
        {
            BeginInvoke(new Action(delegate
            {
                IntegrationsService.DiscordJoinInfo info = IntegrationsService.ParseJoinPayload(rawSecret);
                if (ListenTogetherService.BringToFrontOnJoin)
                    BringAppToFront();

                if (!string.IsNullOrEmpty(info.RoomCode))
                {
                    if (!ListenTogetherService.IsConnected || !string.Equals(ListenTogetherService.RoomCode, info.RoomCode, StringComparison.OrdinalIgnoreCase))
                    {
                        ListenTogetherService.JoinRoom(info.RoomCode, ListenTogetherService.Username);
                        HidePlayer();
                        backView = view == ViewKind.ListenTogether ? backView : view;
                        SetView(ViewKind.ListenTogether);
                        if (undoSnackbar != null)
                            undoSnackbar.ShowMessage("Requested to join room " + info.RoomCode, null, 3200);
                    }
                    return;
                }

                if (!string.IsNullOrEmpty(info.VideoId))
                {
                    long nowUnix = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
                    double targetPos = info.IsPlaying
                        ? Math.Max(0.0, (double)(nowUnix - info.SyncSec))
                        : Math.Max(0.0, (double)info.SyncSec);
                    if (info.DurSec > 2 && targetPos > info.DurSec - 1)
                        targetPos = Math.Max(0.0, info.DurSec - 1.0);

                    if (cur != null && string.Equals(cur.VideoId, info.VideoId, StringComparison.OrdinalIgnoreCase))
                    {
                        SeekTo(targetPos);
                        if (info.IsPlaying && !expectPlaying) TogglePlay();
                        else if (!info.IsPlaying && expectPlaying) TogglePlay();
                        return;
                    }

                    Track t = GetOnline(info.VideoId, info.VideoId, "YouTube Music", info.DurSec, "");
                    pendingRemoteSyncVideoId = info.VideoId;
                    pendingRemoteSeekSec = targetPos;
                    pendingRemoteSyncAtUtc = DateTime.UtcNow;
                    pendingRemotePlay = info.IsPlaying;
                    StartQueue(new List<Track> { t }, 0, false);

                    if (string.IsNullOrEmpty(t.Title) || t.Title == info.VideoId || t.Artist == "YouTube Music")
                    {
                        HydrateOnlineTrackMetadata(t);
                    }
                }
            }));
        }
        catch { }
    }

    void SyncTaskbarThumbBar()
    {
        if (taskbarThumbBar != null && IsHandleCreated)
        {
            bool hasTr = cur != null;
            taskbarThumbBar.UpdateState(Handle, expectPlaying && hasTr, hasTr, hasTr && IsLiked(cur));
        }
        SyncWindowsMediaControls(false);
    }

    void AttachWindowsMediaControls()
    {
        if (mediaControls == null || !IsHandleCreated) return;
        mediaControls.Attach(this, smtcEnabled);
        SyncWindowsMediaControls(true);
    }

    void SyncWindowsMediaControls(bool forceTimeline)
    {
        if (mediaControls == null) return;
        bool hasTr = cur != null;
        bool hasQ = hasTr && queue != null && queue.Count > 1;
        mediaControls.UpdatePlayback(hasTr, hasTr && expectPlaying, hasQ || hasTr, hasQ || hasTr);
        if (hasTr)
        {
            mediaControls.UpdateMetadata(cur.Src, cur.Title, cur.ArtistShown, cur.Album ?? "");
            if (forceTimeline)
            {
                double posSec = DurationNow() > 0 ? (playbackProgress * DurationNow()) : 0.0;
                mediaControls.UpdateTimeline(posSec, DurationNow(), true);
            }
        }
        else
        {
            mediaControls.UpdateMetadata("", "", "", "");
            mediaControls.UpdateArtwork("", null);
            mediaControls.UpdateTimeline(0, 0, true);
        }
    }

    void UpdatePlayButton()
    {
        if (trayMenu != null && trayMenu.Visible) SyncTrayMenuState();
        SyncTaskbarThumbBar();
        if (bar != null) bar.Invalidate();
        SyncPlayerViewState();
        Anim.Wake();
    }

    void RefreshPlayingFlag()
    {
        list.Playing = expectPlaying;
        if (queueSidebar != null) { queueSidebar.Playing = expectPlaying; queueSidebar.Current = cur; queueSidebar.CurrentIndex = qIndex; queueSidebar.Invalidate(); }
        SyncPlayerViewState();
        list.Invalidate();
        Anim.Wake();
    }

    void UpdateModeButtons()
    {
        SyncPlayerViewState();
    }

    void UpdateLikeButton()
    {
        SyncTaskbarThumbBar();
        if (bar != null) bar.Invalidate();
        SyncPlayerViewState();
        list.Invalidate();
    }

    void SetLyricsStatus()
    {
        string msg = "Play a song to see its lyrics.";
        playerView.ActiveLyricsProvider = "";
        playerView.SetLyrics(null, false, msg);
    }

    void OnTrackChanged()
    {
        Bitmap oldBarBmp = barBmp;
        barBmp = null;
        barArtAmt = 0f;
        if (trayMenu != null && !trayMenu.IsDisposed && trayMenu.Visible) SyncTrayMenuState();
        playerView.Art = null;
        if (oldBarBmp != null) ArtLoader.EnqueueDispose(oldBarBmp);
        playerView.Title = cur.Title;
        playerView.Artist = cur.ArtistShown;
        playerView.Artists = cur.Artists;
        playerView.Album = cur.Album ?? "";
        list.Current = cur;
        list.Playing = expectPlaying;
        if (queueSidebar != null) { queueSidebar.Playing = expectPlaying; queueSidebar.Current = cur; queueSidebar.CurrentIndex = qIndex; queueSidebar.Invalidate(); }
        UpdatePlayButton();
        UpdateLikeButton();
        SyncWindowsMediaControls(true);

        string tip = cur.Title + " - " + cur.ArtistShown;
        tray.Text = tip.Length > 62 ? tip.Substring(0, 62) : tip;
        Text = cur.Title + " - " + BuildInfo.AppDisplayName;

        SyncDiscordPresence();
        if (ListenTogetherService.IsConnected && ListenTogetherService.IsHost && cur.IsOnline && !string.IsNullOrEmpty(cur.VideoId))
            ListenTogetherService.BroadcastPlayback("change_track", cur, 0, expectPlaying);

        Track req = cur;
        LoadCurrentTrackArt(req);

        if (playerView.Visible || (island != null && island.Visible && dynamicIslandLyrics)) LoadLyricsIfNeeded();
        else
        {
            lyricsFor = null;
            curLyrics = null;
            SetLyricsStatus();
            playerView.ActiveLyricsProvider = "";
            playerView.SetLyrics(null, false, simplifiedMode ? "Lyrics off" : "Looking for lyrics\u2026");
            SyncDynamicIsland();
        }

        RefreshQueueSidebar();
        Taste.RecordStart(cur);
        UpdateRecommendationsForPlayingTrack(cur);
        MaybeRefreshHomeTasteInBackground();
        SavePlaybackSession(false);
        bar.Invalidate();
        list.Invalidate();
    }

    void LoadCurrentTrackArt(Track req)
    {
        if (req == null) return;
        ArtLoader.LoadLarge(req.Src, delegate(LargeArt la)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (cur != req)
                    {
                        if (la != null && la.Bmp != null) ArtLoader.EnqueueDispose(la.Bmp);
                        return;
                    }
                    if (la == null || la.Bmp == null)
                    {
                        hasArtworkSeed = false;
                        ApplyThemeLive(false);
                        if (island != null && !island.IsDisposed)
                        {
                            island.AlbumArt = null;
                            island.AccentColor = Theme.Accent;
                            island.RefreshTheme();
                        }
                        bar.Invalidate();
                        if (playerView != null && playerView.Visible) playerView.ForceBgRefresh();
                        if (mediaControls != null && cur == req) mediaControls.UpdateArtwork(req.Src, null);
                        return;
                    }
                    Bitmap prevBarBmp = barBmp;
                    barBmp = la.Bmp;
                    if (trayMenu != null && !trayMenu.IsDisposed && trayMenu.Visible) SyncTrayMenuState();
                    if (prevBarBmp != null && !object.ReferenceEquals(prevBarBmp, la.Bmp))
                        ArtLoader.EnqueueDispose(prevBarBmp);
                    currentArtworkSeed = la.SeedColor;
                    hasArtworkSeed = true;
                    lastSessionSaveTick = 0;
                    SavePlaybackSession(false);
                    int lastArtQ = -1;
                    Anim.Run("barart", 0f, 1f, 340, Anim.Out, delegate(float v)
                    {
                        if (IsDisposed) return;
                        barArtAmt = v;
                        int q = (int)Math.Round(v * 10f);
                        if (q != lastArtQ || v >= 0.999f)
                        {
                            lastArtQ = q;
                            if (bar != null && !bar.IsDisposed) bar.InvalidateCookie();
                        }
                    }, null);
                    playerView.Art = la.Bmp;
                    playerView.Tint = la.SeedColor;
                    if (island != null && !island.IsDisposed)
                        island.AlbumArt = la.Bmp;
                    ApplyThemeLive(false);
                    if (bar != null) bar.InvalidateCookie();
                    if (playerView != null && playerView.Visible) playerView.ForceBgRefresh();
                    SyncDiscordPresence();
                    if (mediaControls != null && cur == req) mediaControls.UpdateArtwork(req.Src, barBmp);
                }));
            }
            catch { }
        });
    }

    void ApplySimplifiedMode(bool enable, bool saveAndRefresh)
    {
        simplifiedMode = enable;
        ArtLoader.DisableImages = enable;
        if (enable)
        {
            ArtLoader.ClearInMemoryArt();
            ArtLoader.DrainDisposeQueue();
            if (barBmp != null)
            {
                Bitmap oldBar = barBmp;
                barBmp = null;
                ArtLoader.EnqueueDispose(oldBar);
            }
            CancelPendingHomeBgRefresh();
            IntegrationsService.ClearDiscordPresence();
            hasArtworkSeed = false;
            if (playerView != null)
            {
                playerView.Art = null;
                playerView.ForceBgRefresh();
                if (cur != null)
                {
                    lyricsFor = cur;
                    curLyrics = null;
                    playerView.ActiveLyricsProvider = "";
                    playerView.SetLyrics(null, false, "Lyrics off");
                }
                playerView.Invalidate();
            }
            if (island != null && !island.IsDisposed)
                island.AlbumArt = null;
        }
        else
        {
            lyricsFor = null;
            if (cur != null)
            {
                LoadCurrentTrackArt(cur);
                if (playerView != null && playerView.Visible) LoadLyricsIfNeeded();
            }
            if (liveHomeSections.Count == 0 && !liveHomeLoading)
                RefreshHomeFeed(false);
        }
        InvalidateHomeRowsCache();
        if (list != null)
        {
            if (list.Visible && view != ViewKind.Home && view != ViewKind.Search && view != ViewKind.Playlists)
                list.SetRows(list.Rows, true);
            list.NotifyArtLoaded();
            list.Invalidate();
        }
        if (bar != null) bar.Invalidate();
        if (queueSidebar != null) queueSidebar.Invalidate();
        SyncDynamicIsland();
        if (saveAndRefresh)
        {
            SaveSettings();
            RefreshSettings();
            if (view == ViewKind.Home || view == ViewKind.Search || view == ViewKind.Playlists)
                RefreshList(true);
        }
    }

    void LoadLyricsIfNeeded()
    {
        if (cur == null || lyricsFor == cur) return;
        if (simplifiedMode)
        {
            lyricsFor = cur;
            curLyrics = null;
            playerView.ActiveLyricsProvider = "";
            playerView.SetLyrics(null, false, "Lyrics off");
            SyncDynamicIsland();
            return;
        }
        lyricsFor = cur;
        lyricsLoadedWithoutDur = cur.Dur <= 0;
        curLyrics = null;
        Track req = cur;
        playerView.ActiveLyricsProvider = "";
        playerView.SetLyrics(null, false, "Looking for lyrics\u2026");
        SyncDynamicIsland();
        LyricsService.Load(req, lyricsOnline, delegate(LyricsResult r)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (cur != req) return;
                    curLyrics = r;
                    romStarted = false;
                    playerView.ActiveLyricsProvider = r != null ? (r.Provider ?? "") : "";
                    playerView.SetLyrics(r.Lines, r.Synced, r.Status);
                    SyncDynamicIsland();
                    if (settingsView != null && settingsView.Visible) { settingsView.Invalidate(); Anim.Wake(); }
                    if (Romanizer.NeedsRomanization(r.Lines)) StartRomanize();
                    if (IntegrationsService.TranslateLyricsEnabled) StartTranslateLyrics();
                }));
            }
            catch { }
        });
    }

    void StartTranslateLyrics()
    {
        if (curLyrics == null || curLyrics.Lines == null || curLyrics.Lines.Count == 0 || cur == null) return;
        Track req = cur;
        LyricsResult lr = curLyrics;
        IntegrationsService.TranslateLyricsAsync(lr.Lines, IntegrationsService.TranslateTargetLang, delegate
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (cur != req || curLyrics != lr) return;
                    if (playerView != null) playerView.RomUpdated();
                    if (island != null && !island.IsDisposed) island.NotifyLyricsUpdated();
                }));
            }
            catch { }
        });
    }

    void StartRomanize()
    {
        if (romStarted || curLyrics == null || cur == null) return;
        romStarted = true;
        Track req = cur;
        LyricsResult lr = curLyrics;
        Romanizer.Apply(req, lr.Lines, delegate
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (cur != req || curLyrics != lr) return;
                    if (playerView != null) playerView.RomUpdated();
                    if (island != null && !island.IsDisposed) island.NotifyLyricsUpdated();
                }));
            }
            catch { }
        });
    }
}
