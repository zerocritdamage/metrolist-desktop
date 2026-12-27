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
    //  Setup & UI Construction
    // ===============================================================
    static Icon LoadIcon()
    {
        try
        {
            Icon i = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (i != null) return i;
        }
        catch { }
        return SystemIcons.Application;
    }

    void InitPlayer()
    {
        ApplyEngine();
    }

    void ApplyEngine()
    {
        mpvEngine = null;
        if (!MpvPlayer.HasDll()) return;
        try
        {
            MpvDeck m = new MpvDeck(volume);
            if (m.Alive)
            {
                mpvEngine = m;
                try { mpvEngine.Mute = muted; } catch { }
                return;
            }
            m.Dispose();
        }
        catch { }
    }

    void RebuildEngine()
    {
        if (mpvEngine != null) return;
        ApplyEngine();
    }

    bool askedMpv;
    void AskInstallMpv()
    {
        if (askedMpv) return;
        askedMpv = true;
        EnsureMpvInstallOverlay().ShowInstallModal(this, false, false);
        SyncVolumeBallVisibility();
    }

    IconBtn TopBtn(IK kind, string tip)
    {
        IconBtn b = new IconBtn(kind);
        b.Backdrop = Theme.Bg;
        b.Pad = 0.22f;
        Controls.Add(b);
        tips.SetToolTip(b, tip);
        return b;
    }

    void BuildUi()
    {
        titleBar = new CustomTitleBar();
        titleBar.AppLogo = logoBmp;
        titleBar.TitleText = Text;
        titleBar.BackEnabled = false;
        titleBar.BackRequested = delegate { PerformBackStep(); };
        titleBar.MinimizeRequested = delegate { WindowState = FormWindowState.Minimized; };
        titleBar.CloseRequested = delegate { HandleUserCloseRequest(); };
        Controls.Add(titleBar);

        floatingNav = new FloatingNavBarControl();
        floatingNav.TabSelected += delegate(int tab)
        {
            if (tab == 0) GoHome();
            else if (tab == 1) { HidePlayer(); SetView(ViewKind.Search); if (search != null) search.FocusInput(); }
            else { HidePlayer(); SetView(ViewKind.Playlists); }
        };
        Controls.Add(floatingNav);

        selectionTopBar = new SelectionTopBarControl();
        selectionTopBar.Visible = false;
        selectionTopBar.CloseRequested += delegate { if (list != null) list.ClearSelection(); };
        selectionTopBar.SelectAllRequested += delegate { if (list != null) list.SelectAllTracks(); };
        selectionTopBar.PlaySelectedRequested += delegate
        {
            if (list == null) return;
            List<Track> sel = list.GetSelectedTracks();
            if (sel.Count > 0) { StartQueue(sel, 0, false); list.ClearSelection(); }
        };
        selectionTopBar.AddToPlaylistRequested += delegate
        {
            if (list == null) return;
            List<Track> sel = list.GetSelectedTracks();
            if (sel.Count > 0) { OpenPlaylistChooser(sel); list.ClearSelection(); }
        };
        selectionTopBar.MoreActionsRequested += delegate
        {
            if (list != null)
                OpenSelectionDrawer(list.GetSelectedTracks(), ActiveSelectionPlaylist(), view == ViewKind.History);
        };
        Controls.Add(selectionTopBar);

        undoSnackbar = new UndoSnackbarControl();
        undoSnackbar.LayoutChanged = delegate { LayoutAll(); };
        Controls.Add(undoSnackbar);
        EnsureListenTogetherJoinToast();

        librarySearchBox = new SearchBox();
        librarySearchBox.Hint = "Search your library";
        librarySearchBox.ShowMicButton = false;
        librarySearchBox.AlwaysShowClear = true;
        librarySearchBox.Visible = false;
        librarySearchBox.QueryChanged += delegate
        {
            if (list != null) list.LibrarySearchText = librarySearchBox.Query ?? "";
            if (view == ViewKind.Collection)
            {
                colSearchQuery = (librarySearchBox.Query ?? "").Trim();
                RefreshList(false);
            }
            else if (view == ViewKind.Album)
            {
                albumSearchQuery = (librarySearchBox.Query ?? "").Trim();
                RefreshList(false);
            }
            else if (view == ViewKind.Playlists)
            {
                librarySearchQuery = librarySearchBox.Query;
                RefreshList(false);
            }
        };
        librarySearchBox.CloseClicked += delegate
        {
            if (view == ViewKind.Collection) ToggleCollectionSearch(false);
            else if (view == ViewKind.Album) ToggleAlbumSearch(false);
            else ToggleLibrarySearch(false);
        };
        Controls.Add(librarySearchBox);

        // Phone TopAppBar action buttons (History + Listen Together + Account)
        btnTopHistory = TopBtn(IK.History, "History");
        btnTopTogether = TopBtn(IK.ListenTogether, "Listen Together");
        btnTopAccount = TopBtn(IK.Account, "Account & Settings");
        btnTopAdd = TopBtn(IK.Add, "Import Equalizer Profile");
        btnTopAdd.Visible = false;

        btnColEdit = TopBtn(IK.Edit, "Edit playlist cover");
        btnColMore = TopBtn(IK.More, "More options");
        btnColUpload = TopBtn(IK.CloudUpload, "Add local music");
        btnColEdit.Pad = 0.225f;
        btnColMore.Pad = 0.225f;
        btnColUpload.Pad = 0.225f;
        btnColEdit.Visible = false;
        btnColMore.Visible = false;
        btnColUpload.Visible = false;
        btnColEdit.Click += delegate { OpenCollectionEditCover(); };
        btnColMore.Click += delegate
        {
            if (view == ViewKind.Album)
            {
                OpenAlbumDrawer(albumBrowseId, albumTitle, albumArtist, albumThumbUrl, albumTracks, albumBookmarked,
                    delegate { albumBookmarked = !albumBookmarked; RefreshList(true); },
                    delegate { OpenAlbumPage(albumBrowseId, albumTitle, albumArtist, albumThumbUrl, albumYearStr); });
            }
            else
            {
                OpenCollectionMoreSheet();
            }
        };
        btnColUpload.Click += delegate { OpenUploadedAddMusicMenu(); };

        btnTopHistory.Click += delegate { HidePlayer(); backView = view; SetView(ViewKind.History); };
        btnTopTogether.Click += delegate { HidePlayer(); backView = ViewKind.Home; SetView(ViewKind.ListenTogether); };
        btnTopAccount.Click += delegate { OpenAccountDialog(); };
        btnTopAdd.Click += delegate
        {
            if (equalizerSheet != null && equalizerSheet.Visible)
                equalizerSheet.ImportProfileInteractive();
        };

        btnBack = new IconBtn(IK.Back);
        btnBack.Backdrop = Theme.Bg;
        btnBack.Pad = 0.225f;
        btnBack.Visible = false;
        btnBack.Click += delegate { GoBack(); };
        Controls.Add(btnBack);

        btnStatsWrapped = new FlatBtn();
        btnStatsWrapped.Style = M3ButtonStyle.Tonal;
        btnStatsWrapped.Font = Theme.SmallBold;
        btnStatsWrapped.Text = "Wrapped";
        btnStatsWrapped.Backdrop = Theme.Bg;
        btnStatsWrapped.Visible = false;
        btnStatsWrapped.Click += delegate { if (statsWrappedAction != null) statsWrappedAction(); };
        Controls.Add(btnStatsWrapped);

        lblView = new TopBarTitleLabel();
        lblView.Font = Theme.BigTitle;
        lblView.ForeColor = Theme.Text;
        lblView.BackColor = Theme.Bg;
        Controls.Add(lblView);

        lblCount = new Label();
        lblCount.UseMnemonic = false;
        lblCount.Font = Theme.Small;
        lblCount.ForeColor = Theme.Muted;
        lblCount.BackColor = Theme.Bg;
        Controls.Add(lblCount);

        search = new SearchBox();
        search.QueryChanged += delegate
        {
            if (ClientSize.Width >= Dimensions.Dp(600) && view != ViewKind.Search && !string.IsNullOrEmpty(search.Query))
            {
                HidePlayer();
                backView = IsSubRouteView() ? ViewKind.Home : view;
                SetView(ViewKind.Search);
                UpdateSuggestions();
                return;
            }
            if (view == ViewKind.Search) UpdateSuggestions();
            else RefreshList(false);
        };
        search.Submitted += delegate
        {
            if (ClientSize.Width >= Dimensions.Dp(600) && view != ViewKind.Search)
            {
                HidePlayer();
                backView = IsSubRouteView() ? ViewKind.Home : view;
                SetView(ViewKind.Search);
            }
            if (view != ViewKind.Search && view != ViewKind.Home) return;
            DoOnlineSearch(search.Query);
        };
        search.MicClicked += delegate { OpenRecognitionScreen(); };
        Controls.Add(search);

        suggestTimer = new System.Windows.Forms.Timer();
        suggestTimer.Interval = 160;
        suggestTimer.Tick += delegate { suggestTimer.Stop(); FetchRemoteSuggestions(); };

        list = new TrackList();
        list.IsLiked = IsLiked;
        list.DownloadState = DlState;
        list.DownloadProgress = DlProgress;
        list.NearEnd = LoadMoreOnline;
        list.ViewDirty = delegate
        {
            if (bar != null) bar.NotifyUnderlayDirty();
        };
        list.ViewFlush = delegate
        {
            if (bar != null && bar.Visible && !bar.IsDisposed) bar.Update();
        };
        list.ReorderTrackMoved = delegate(int fromIdx, int toIdx)
        {
            if (view == ViewKind.Collection && colReorderMode) MoveCollectionTrack(fromIdx, toIdx);
        };
        list.ReorderDragFinished = delegate
        {
            if (view == ViewKind.Collection && colReorderMode)
            {
                SavePlaylists();
                FlushPendingRemotePlaylistReorder();
                RefreshList(true);
            }
        };
        list.LibraryFabClicked = delegate
        {
            if (view == ViewKind.Stats) { if (statsShareAction != null) statsShareAction(); return; }
            Rectangle anchor = !list.LibraryFabBounds.IsEmpty
                ? RectangleToClient(list.RectangleToScreen(list.LibraryFabBounds))
                : new Rectangle(Math.Max(12, ClientSize.Width - Dimensions.Dp(164)), Math.Max(60, ClientSize.Height - Dimensions.Dp(180)), Dimensions.Dp(148), Dimensions.Dp(50));
            if (view == ViewKind.Collection && colPlaylist != null)
            {
                Playlist targetPl = colPlaylist;
                if (string.IsNullOrEmpty(targetPl.RemoteBrowseId))
                {
                    List<NewPlaylistMenuOverlay.MenuOption> opts = new List<NewPlaylistMenuOverlay.MenuOption>
                    {
                        new NewPlaylistMenuOverlay.MenuOption { Label = "Add online song", OnClick = OpenAddSongSheet },
                        new NewPlaylistMenuOverlay.MenuOption { Label = "Add local songs", OnClick = delegate { AddLocalFilesToPlaylistDialog(targetPl); } }
                    };
                    EnsureNewPlaylistMenu().ShowMenu(this, anchor, opts);
                }
                else
                {
                    OpenAddSongSheet();
                }
            }
            else
            {
                EnsureNewPlaylistMenu().ShowMenu(this, anchor);
            }
        };
        list.LibrarySearchSlotPainted = delegate(int rowY) { PositionLibrarySearchBoxAt(rowY); };
        list.MoreClicked = delegate(int idx, Point pt) { OpenRowContext(idx, pt); };
        list.ArtistClicked = delegate(int idx)
        {
            if (idx < 0 || idx >= list.Rows.Count) return;
            Row ar = list.Rows[idx];
            if (ar.Banner)
            {
                ChannelItem ci = ar.Tag as ChannelItem;
                if (ci != null) OpenArtistPage(ci.Name, ci.Id, ci.Avatar, true);
            }
            else if (!ar.IsHeader) OpenArtist(ar.T);
        };
        list.SpecificArtistClicked = delegate(string name, string bid)
        {
            if (!string.IsNullOrEmpty(name)) OpenArtistPage(name, bid ?? "", null, true);
        };
        list.HoverChanged = OnListHover;
        list.Activated = OnActivated;
        list.RowSwipeQueueNext = delegate(Track tr)
        {
            if (tr == null) return;
            PlayNext(tr);
            if (undoSnackbar != null) undoSnackbar.ShowTrackNotification("Queued next", tr, null, 2200, null);
        };
        list.RowSwipeToggleLike = delegate(Track tr)
        {
            if (tr == null) return;
            bool wasLiked = IsLiked(tr);
            ToggleLike(tr);
            if (undoSnackbar != null) undoSnackbar.ShowTrackNotification(wasLiked ? "Removed from Liked" : "Added to Liked", tr, null, 2200, null);
        };
        list.ContextRequested = OpenRowContext;
        list.IsPinnedSpeedDial = delegate(string sSrc) { return !string.IsNullOrEmpty(sSrc) && pinnedSpeedDial.Contains(sSrc); };
        list.SelectionChanged = delegate
        {
            UpdateSelectionBar();
            LayoutAll();
        };
        list.CardContextRequested = OpenShelfCardDrawer;
        list.SpeedDialContextRequested = delegate(Track st, ShelfCard sc)
        {
            if (st != null) OpenSpeedDialTrackDrawer(st);
            else if (sc != null) OpenShelfCardDrawer(sc);
        };
        list.YTItemContextRequested = OpenYTItemDrawer;
        list.HeartClicked = delegate(int idx)
        {
            if (idx >= 0 && idx < list.Rows.Count && !list.Rows[idx].IsHeader) ToggleLike(list.Rows[idx].T);
        };
        list.BannerPlayClicked = delegate { PlayCurrentList(false); };
        list.BannerShuffleClicked = delegate { PlayCurrentList(true); };
        list.BannerRadioClicked = delegate { StartArtistRadio(); };
        list.BannerSubscribeClicked = delegate { ToggleArtistSubscribe(); };
        list.HeroBackClicked = delegate { GoBack(); };
        list.HeroMenuClicked = delegate(Point pt) { OpenArtistMoreMenu(pt); };
        list.HeroUnblockClicked = delegate
        {
            if (!string.IsNullOrEmpty(artistName))
            {
                blockedArtists.Remove(artistName);
                SaveSettings();
                RefreshList(true);
            }
        };
        list.AboutCardClicked = delegate { OpenAboutArtistDialog(); };
        list.CardPlayClicked = delegate(ShelfCard sc)
        {
            if (sc == null) return;
            if (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId.StartsWith("VID:", StringComparison.OrdinalIgnoreCase))
            {
                string vid = sc.BrowseId.Substring(4);
                Track vt = GetOnline(vid, sc.Title, !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : artistName, 0, artistChannel);
                StartQueue(new List<Track> { vt }, 0, false);
                return;
            }
            if (sc.IsAlbum)
            {
                string thUrl = (!string.IsNullOrEmpty(sc.ImgKey) && sc.ImgKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase)) ? sc.ImgKey.Substring(4) : "";
                string albName = !string.IsNullOrEmpty(sc.RawTitle) ? sc.RawTitle : sc.Title;
                OpenAlbumPage(sc.BrowseId ?? "", albName, !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : artistName, thUrl, sc.Sub ?? "", sc.Tracks.Count > 0 ? sc.Tracks : null);
                return;
            }
            if (sc.Tracks.Count > 0)
            {
                StartQueue(sc.Tracks, 0, false);
            }
            else if (!string.IsNullOrEmpty(sc.BrowseId) || !string.IsNullOrEmpty(sc.Title))
            {
                string playBid = (!string.IsNullOrEmpty(sc.BrowseId) && (sc.BrowseId.StartsWith("PL", StringComparison.OrdinalIgnoreCase) || sc.BrowseId.StartsWith("OLAK", StringComparison.OrdinalIgnoreCase)))
                    ? ("VL" + sc.BrowseId)
                    : sc.BrowseId;
                MetrolistBrowse.FetchAlbumTracks(playBid, sc.Title, sc.Artist ?? artistName, delegate(List<OnlineItem> items)
                {
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            List<Track> trs = new List<Track>();
                            foreach (OnlineItem it in items)
                                trs.Add(GetOnline(it.Id, it.Title, string.IsNullOrEmpty(it.Uploader) ? (sc.Artist ?? artistName) : it.Uploader, it.Dur, it.ChannelId, sc.Title, it.Year, it.Artists));
                            if (trs.Count > 0)
                            {
                                sc.Tracks = trs;
                                StartQueue(trs, 0, false);
                            }
                        }));
                    }
                    catch { }
                });
            }
        };
        list.CardActivated = delegate(ShelfCard sc)
        {
            if (sc == null) return;
            if (sc.IsCircle || (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase)))
            {
                string avUrl = (!string.IsNullOrEmpty(sc.ImgKey) && sc.ImgKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase)) ? sc.ImgKey.Substring(4) : null;
                string realChId = (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase) && sc.BrowseId != "UC_ARTIST") ? sc.BrowseId : "";
                OpenArtistPage(!string.IsNullOrEmpty(sc.Artist) ? sc.Artist : sc.Title, realChId, avUrl, true);
                return;
            }
            if (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId.StartsWith("VID:", StringComparison.OrdinalIgnoreCase))
            {
                string vid = sc.BrowseId.Substring(4);
                Track vt = GetOnline(vid, sc.Title, !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : artistName, 0, artistChannel);
                StartQueue(new List<Track> { vt }, 0, false);
                return;
            }
            if (!string.IsNullOrEmpty(sc.BrowseId) &&
                (sc.BrowseId.StartsWith("MPRE", StringComparison.OrdinalIgnoreCase) ||
                 sc.BrowseId.StartsWith("VL", StringComparison.OrdinalIgnoreCase) ||
                 sc.BrowseId.StartsWith("PL", StringComparison.OrdinalIgnoreCase) ||
                 sc.BrowseId.StartsWith("OLAK", StringComparison.OrdinalIgnoreCase)))
            {
                string bid = (sc.BrowseId.StartsWith("PL", StringComparison.OrdinalIgnoreCase) || sc.BrowseId.StartsWith("OLAK", StringComparison.OrdinalIgnoreCase))
                    ? ("VL" + sc.BrowseId)
                    : sc.BrowseId;
                string thUrl = (!string.IsNullOrEmpty(sc.ImgKey) && sc.ImgKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase)) ? sc.ImgKey.Substring(4) : "";
                OpenAlbumPage(bid, sc.Title, !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : artistName, thUrl, sc.Sub ?? "");
                return;
            }
            if (sc.IsAlbum)
            {
                string thUrl = (!string.IsNullOrEmpty(sc.ImgKey) && sc.ImgKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase)) ? sc.ImgKey.Substring(4) : "";
                string albName = !string.IsNullOrEmpty(sc.RawTitle) ? sc.RawTitle : sc.Title;
                OpenAlbumPage(sc.BrowseId ?? "", albName, !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : artistName, thUrl, sc.Sub ?? "", sc.Tracks.Count > 0 ? sc.Tracks : null);
                return;
            }
            if (sc.Tracks.Count > 0)
            {
                if (sc.Tracks.Count == 1)
                {
                    StartQueue(sc.Tracks, 0, false);
                }
                else
                {
                    string thUrl = (!string.IsNullOrEmpty(sc.ImgKey) && sc.ImgKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase)) ? sc.ImgKey.Substring(4) : "";
                    OpenAlbumPage(sc.BrowseId ?? "", sc.Title, !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : artistName, thUrl, sc.Sub ?? "", sc.Tracks);
                }
            }
            else if (!string.IsNullOrEmpty(sc.BrowseId) || !string.IsNullOrEmpty(sc.Title))
            {
                string thUrl = (!string.IsNullOrEmpty(sc.ImgKey) && sc.ImgKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase)) ? sc.ImgKey.Substring(4) : "";
                OpenAlbumPage(sc.BrowseId ?? "", sc.Title, !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : artistName, thUrl, sc.Sub ?? "");
            }
        };
        Controls.Add(list);

        settingsView = new SettingsView();
        settingsView.Visible = false;
        settingsView.Scrolled += delegate { if (bar != null) bar.NotifyUnderlayDirty(); };
        settingsView.ChoicePickerRequested = delegate(string title, string[] opts, Color[] swatches, int selIdx, Action<int> chosen)
        {
            OpenChoiceDrawer(title, opts, swatches, selIdx, chosen);
        };
        Controls.Add(settingsView);

        // Adaptive MiniPlayer (Compact <600px: Expressive / Modern / Vintage) & Desktop StandardBottomPlayer (>=600px)
        bar = new MiniPlayerControl();
        bar.UnderlayList = list;
        bar.UnderlaySettings = settingsView;
        bar.GetCurrentTrack = delegate { return cur; };
        bar.GetArtwork = delegate { return barBmp; };
        bar.GetArtAlpha = delegate { return barArtAmt; };
        bar.GetIsPlaying = delegate { return expectPlaying; };
        bar.GetIsLoading = IsLoadingNow;
        bar.GetCookieAngle = delegate { return artCookieAngle; };
        bar.TogglePlayRequested = TogglePlay;
        bar.NextRequested = delegate { Advance(false); };
        bar.PrevRequested = Prev;
        bar.OpenPlayerRequested = ShowPlayer;
        bar.OpenTrackMenuRequested = delegate(Track tr) { OpenTrackDrawer(tr); };
        bar.VerticalDragStarted = OnMiniPlayerVerticalDragStarted;
        bar.VerticalDragMoved = OnMiniPlayerVerticalDragMoved;
        bar.VerticalDragEnded = OnMiniPlayerVerticalDragEnded;
        Controls.Add(bar);

        playerSheetOverlay = new PlayerSheetTransitionOverlay();
        playerSheetOverlay.Visible = false;
        Controls.Add(playerSheetOverlay);

        resizeOverlay = new ResizeOverlay();
        Controls.Add(resizeOverlay);
        cornerResizeGrip = new CornerResizeGripForm(this);
        volumeBall = new FloatingVolumeBallForm(this);

        playerView = new PlayerView();
        playerView.Visible = false;
        playerView.CloseRequested = HidePlayer;
        playerView.SheetDragStarted = OnPlayerSheetDragStarted;
        playerView.SheetDragMoved = OnPlayerSheetDragMoved;
        playerView.SheetDragEnded = OnPlayerSheetDragEnded;
        playerView.SeekRequested = SeekTo;
        playerView.ProgressDragging = HandleLiveSeekDrag;
        playerView.ProgressCommitted = delegate(double v)
        {
            int dur = DurationNow();
            if (dur > 0) SeekTo(v * dur);
        };
        playerView.ArtistRequested = delegate { if (cur != null) OpenArtist(cur); HidePlayer(); };
        playerView.SpecificArtistRequested = delegate(string name, string bid) { if (!string.IsNullOrEmpty(name)) OpenArtistPage(name, bid ?? "", null, true); HidePlayer(); };
        playerView.PlayPauseRequested = TogglePlay;
        playerView.PrevRequested = Prev;
        playerView.NextRequested = delegate { Advance(false); };
        playerView.ShuffleRequested = ToggleShuffle;
        playerView.RepeatRequested = delegate { repeat = (repeat + 1) % 3; UpdateModeButtons(); SaveSettings(); };
        playerView.LikeRequested = delegate { ToggleLike(cur); };
        playerView.ShareRequested = delegate
        {
            if (cur != null && !string.IsNullOrEmpty(cur.VideoId))
            {
                try { Clipboard.SetText("https://music.youtube.com/watch?v=" + cur.VideoId); } catch { }
            }
        };
        playerView.QueueRequested = ToggleQueueSidebar;
        playerView.MoreRequested = delegate(Point screenPt)
        {
            OpenPlayerMoreDrawer();
        };
        playerView.VolumeChanged = delegate(int v) { SetVolume(v); };
        playerView.SleepTimerRequested = delegate { OpenSleepTimerDialog(); };
        playerView.LyricsEditRequested = delegate { OpenLyricsEditorDialog(); };
        playerView.LyricsCandidateSelected = delegate(LyricsCandidate cand) { ApplyLyricsCandidate(cand); };
        playerView.LyricsShareRequested = delegate(List<string> lines)
        {
            if (cur != null && lines != null && lines.Count > 0)
                LyricsShareDialog.Show(this, cur, playerView.Art, lines, playerView.Tint);
        };
        playerView.LyricsRefetchRequested = delegate
        {
            if (cur == null) return;
            LyricsService.ClearTrackCache(cur);
            lyricsFor = null;
            playerView.ActiveLyricsProvider = "";
            LoadLyricsIfNeeded();
        };
        playerView.LyricsSourceSelected = delegate(int srcIdx)
        {
            lyricsSource = srcIdx;
            LyricsService.Source = srcIdx;
            SaveSettings();
            if (cur != null)
            {
                LyricsService.ClearTrackCache(cur);
                lyricsFor = null;
                LoadLyricsIfNeeded();
            }
        };
        playerView.RomanizationToggled = delegate(bool on)
        {
            lyricsRomanization = on;
            playerView.ShowRomanization = on;
            SaveSettings();
            if (on && curLyrics != null && Romanizer.NeedsRomanization(curLyrics.Lines)) StartRomanize();
            if (playerView != null) playerView.RomUpdated();
        };
        playerView.LyricsOffsetChanged = delegate(int offsetMs)
        {
            lyricsOffsetMs = offsetMs;
            SaveSettings();
        };
        playerView.RadioRequested = delegate { if (cur != null) StartRadioForTrack(cur); };
        playerView.TranslateToggled = ToggleTranslateLyrics;
        Controls.Add(playerView);

        // Expressive M3 Full-screen Queue Sheet
        queueSidebar = new QueueView();
        queueSidebar.Visible = false;
        queueSidebar.IsLikedFn = IsLiked;
        queueSidebar.DlStateFn = DlState;
        queueSidebar.DlProgressFn = DlProgress;
        queueSidebar.CloseRequested = ToggleQueueSidebar;
        queueSidebar.LockToggled = delegate(bool locked)
        {
            queueLocked = locked;
            SaveSettings();
        };
        queueSidebar.AutoplayOn = autoPlayRadio;
        queueSidebar.AutoplayToggled = SetAutoplayEnabledFromUi;
        queueSidebar.AutoplayFilterRequested = delegate(Rectangle btnBounds)
        {
            if (!autoPlayRadio || IsListenTogetherGuest() || autoplayChips == null || autoplayChips.Count == 0) return;
            string[] opts = new string[autoplayChips.Count];
            for (int i = 0; i < autoplayChips.Count; i++)
                opts[i] = (autoplayChips[i] != null && !string.IsNullOrEmpty(autoplayChips[i].Title)) ? autoplayChips[i].Title : "All";
            int curSel = Math.Max(0, Math.Min(opts.Length - 1, autoplayChipIndex));
            Rectangle anchor = RectangleToClient(queueSidebar.RectangleToScreen(btnBounds));
            EnsureSelectionMenuOverlay().ShowMenu(this, anchor, opts, curSel, delegate(int sel)
            {
                if (!autoPlayRadio || IsListenTogetherGuest() || sel < 0 || sel >= autoplayChips.Count) return;
                autoplayChipIndex = sel;
                RadioChip ch = autoplayChips[sel];
                string seed = !string.IsNullOrEmpty(autoplaySeedVideoId) ? autoplaySeedVideoId : (cur != null ? cur.VideoId : "");
                if (ch != null && !string.IsNullOrEmpty(seed))
                    TryAutoplayRelated(seed, ch.PlaylistId, ch.Params, false, true);
            });
        };
        queueSidebar.AutoplayRefreshRequested = RefreshAutoplayQueue;
        queueSidebar.SheetDragChanged = delegate(float anim)
        {
            if (!queueOpen || queueSidebar == null || queueSidebar.IsDisposed) return;
            queueAnimating = true;
            int topY = GetTitleBarHeight();
            int appH = Math.Max(1, ClientSize.Height - topY);
            float clamped = Math.Max(0f, Math.Min(1f, anim));
            int nextTop = topY + (int)Math.Round((1f - clamped) * appH);
            if (queueSidebar.Top != nextTop) queueSidebar.Top = nextTop;
        };
        queueSidebar.SheetDragEnded = delegate
        {
            if (!queueOpen || queueSidebar == null || queueSidebar.IsDisposed) return;
            queueAnimating = false;
            queueSidebar.Top = GetTitleBarHeight();
        };
        queueSidebar.ClearRequested = delegate
        {
            if (IsListenTogetherGuest())
            {
                if (!ListenTogetherService.EffectiveSongVotingEnabled)
                {
                    if (IsRemoteQueueSyncing) ShowGuestRateLimitToast("Syncing host queue...");
                    else if (!ListenTogetherService.SendGuestControlCommand("qclear", 0.0))
                        ShowGuestRateLimitToast("Wait a moment before editing queue");
                }
                else
                    BlockGuestSongChange();
                return;
            }
            queue.Clear();
            baseQueue.Clear();
            qIndex = -1;
            autoplayReqGen++;
            autoplayFetching = false;
            ClearAutoplaySection(false);
            RefreshQueueSidebar();
            SyncHostQueueIfNeeded();
        };
        queueSidebar.FilterChanged = delegate(int fm) { queueFilter = fm; };
        queueSidebar.TrackActivated = delegate(int idx)
        {
            if (idx >= 0 && idx < queue.Count)
            {
                if (IsListenTogetherGuest())
                {
                    PlayIndex(idx);
                    return;
                }
                PlayIndex(idx);
            }
        };
        queueSidebar.ReorderStep = delegate(int fromIdx, int toIdx, bool aboveAp)
        {
            MoveQueueTrackLive(fromIdx, toIdx, aboveAp);
        };
        queueSidebar.ReorderFinished = delegate(int origFromIdx, int finalIdx, bool aboveAp)
        {
            CommitQueueReorder(origFromIdx, finalIdx, aboveAp);
        };
        queueSidebar.TrackSwipeRemoved = delegate(int qi)
        {
            RemoveFromQueue(qi);
            RefreshQueueSidebar();
        };
        queueSidebar.TrackMoreClicked = delegate(int idx, Point screenPt)
        {
            OpenQueueItemDrawer(idx);
        };
        queueSidebar.BatchPlayRequested = delegate(List<int> idxs)
        {
            if (idxs == null || idxs.Count == 0) return;
            int first = idxs[0];
            if (first >= 0 && first < queue.Count)
            {
                if (IsListenTogetherGuest())
                {
                    queueSidebar.ClearSelection();
                    PlayIndex(first);
                    return;
                }
                qIndex = first;
                PlayIndex(qIndex);
            }
            queueSidebar.ClearSelection();
            RefreshQueueSidebar();
        };
        queueSidebar.BatchAddToPlaylistRequested = delegate(List<int> idxs)
        {
            if (idxs == null || idxs.Count == 0) return;
            List<Track> batch = new List<Track>();
            foreach (int qi in idxs)
                if (qi >= 0 && qi < queue.Count && queue[qi] != null) batch.Add(queue[qi]);
            if (batch.Count > 0)
            {
                queueSidebar.ClearSelection();
                OpenPlaylistChooser(batch);
            }
        };
        queueSidebar.BatchDownloadRequested = delegate(List<int> idxs)
        {
            if (idxs == null) return;
            List<Track> batch = new List<Track>();
            foreach (int qi in idxs)
                if (qi >= 0 && qi < queue.Count && queue[qi] != null) batch.Add(queue[qi]);
            DownloadManualBatch(batch);
            queueSidebar.ClearSelection();
            RefreshQueueSidebar();
        };
        queueSidebar.BatchRemoveRequested = delegate(List<int> idxs)
        {
            if (idxs == null || idxs.Count == 0) return;
            idxs.Sort();
            for (int k = idxs.Count - 1; k >= 0; k--)
                RemoveFromQueue(idxs[k]);
            RefreshQueueSidebar();
        };
        queueSidebar.BatchLikeRequested = delegate(List<int> idxs)
        {
            if (idxs == null) return;
            foreach (int qi in idxs)
                if (qi >= 0 && qi < queue.Count && !IsLiked(queue[qi])) ToggleLike(queue[qi]);
            queueSidebar.ClearSelection();
            RefreshQueueSidebar();
        };
        queueSidebar.SleepRequested = delegate { OpenSleepTimerDialog(); };
        queueSidebar.ShuffleRequested = delegate { ToggleShuffle(); SyncPlayerViewState(); };
        queueSidebar.LyricsRequested = delegate
        {
            ToggleQueueSidebar();
            if (!playerWanted) ShowPlayer();
            if (playerView != null) { playerView.ShowInlineLyrics = true; playerView.Invalidate(); LoadLyricsIfNeeded(); }
        };
        queueSidebar.RepeatRequested = delegate { repeat = (repeat + 1) % 3; UpdateModeButtons(); SaveSettings(); SyncPlayerViewState(); };
        queueSidebar.VotePlayRequested = delegate(Track vt)
        {
            if (vt != null)
            {
                Track onlineT = GetOnline(vt.VideoId, vt.Title, vt.Artist, vt.Dur, "");
                StartQueue(new List<Track> { onlineT }, 0, false);
            }
        };
        queueSidebar.VoteQueueNextRequested = delegate(Track vt)
        {
            if (vt != null)
            {
                Track onlineT = GetOnline(vt.VideoId, vt.Title, vt.Artist, vt.Dur, "");
                if (queue.Count == 0 || cur == null)
                {
                    StartQueue(new List<Track> { onlineT }, 0, false);
                }
                else
                {
                    int insertAt = Math.Max(0, Math.Min(queue.Count, qIndex + 1));
                    queue.Insert(insertAt, onlineT);
                    if (!baseQueue.Contains(onlineT)) baseQueue.Add(onlineT);
                    RefreshQueueSidebar();
                    SyncHostQueueIfNeeded();
                    if (undoSnackbar != null)
                        undoSnackbar.ShowTrackNotification("Queued next", onlineT, null, 2800, null);
                }
            }
        };
        Controls.Add(queueSidebar);

        startupSplash = new StartupSplashOverlay();
        startupSplash.OnBeforeFadeOut = delegate
        {
            if (view == ViewKind.Home) RefreshList(true);
            if (list != null) list.FinishEnterImmediate();
            LayoutAll();
        };
        startupSplash.OnFadeComplete = delegate
        {
            startupSplashDone = true;
            RunPostStartupTasks();
        };
        Controls.Add(startupSplash);

        queueSidebar.BringToFront();
        playerView.BringToFront();

#if METROLIST_DEV
        InitDebugOverlay();
#endif
        Cursor = AppCursors.Default;
        AppCursors.ApplyToTree(this);
        cookieFrameSub = OnCookieAnimFrame;
        Anim.Subscribe(cookieFrameSub, Anim.RateTier.Ambient);
    }

    ListenTogetherJoinToast EnsureListenTogetherJoinToast()
    {
        if (listenTogetherJoinToast != null) return listenTogetherJoinToast;
        listenTogetherJoinToast = new ListenTogetherJoinToast();
        listenTogetherJoinToast.OnAccept = delegate(string uid)
        {
            ListenTogetherService.ApproveUser(uid, true);
            SyncDiscordPresence();
            if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
        };
        listenTogetherJoinToast.OnDecline = delegate(string uid, string uname)
        {
            ListenTogetherService.RejectUser(uid, "Declined by host");
            if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
        };
        listenTogetherJoinToast.OnBlock = delegate(string uid, string uname)
        {
            ListenTogetherService.BlockUser(uname, uid);
            SaveSettings();
            SyncDiscordPresence();
            if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
        };
        Controls.Add(listenTogetherJoinToast);
        return listenTogetherJoinToast;
    }

}
