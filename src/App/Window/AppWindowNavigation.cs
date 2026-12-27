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
    //  Metrolist 1:1 Views (HomeScreen, SearchScreen, ListenTogetherScreen,
    //  LibraryMixScreen, HistoryScreen, StatsScreen, ArtistScreen)
    // ===============================================================
    void ClearSavedViewScroll(ViewKind vk)
    {
        savedViewScroll.Remove(vk);
        savedViewHorizScroll.Remove(vk);
    }

    void SetView(ViewKind v)
    {
        ViewKind prev = view;
        bool prevSubRoute = IsSubRouteView();
        bool changedView = v != view;
        if (changedView && playerAnimating && !playerWanted)
            HidePlayer(true);
        if (changedView && list != null && prev != ViewKind.Settings && prev != ViewKind.ListenTogether)
        {
            savedViewScroll[prev] = list.ScrollY;
            Dictionary<string, float> hs = list.CaptureHorizScrollState();
            if (hs != null && hs.Count > 0) savedViewHorizScroll[prev] = hs;
            else savedViewHorizScroll.Remove(prev);
        }
        if (suggestTimer != null) suggestTimer.Stop();
        if (v != ViewKind.Playlists)
        {
            if (newPlaylistMenu != null && newPlaylistMenu.Visible) newPlaylistMenu.CloseOverlay(true);
            if (createPlaylistOverlay != null && createPlaylistOverlay.Visible) createPlaylistOverlay.CloseOverlay(true);
        }
        if (v != ViewKind.Settings)
        {
            if (sensitiveBackupOverlay != null && sensitiveBackupOverlay.Visible) sensitiveBackupOverlay.CloseOverlay(true);
            if (playlistImportSheet != null && playlistImportSheet.Visible) playlistImportSheet.CloseOverlay(true);
        }
        if (selectionMenuOverlay != null && !selectionMenuOverlay.IsDisposed && selectionMenuOverlay.Visible) selectionMenuOverlay.CloseOverlay(true);
        if (expressiveDrawer != null && expressiveDrawer.Visible) expressiveDrawer.CloseOverlay(true);
        if (editCoverOverlay != null && editCoverOverlay.Visible) editCoverOverlay.CloseOverlay(true);
        if (editArtistAliasOverlay != null && editArtistAliasOverlay.Visible) editArtistAliasOverlay.CloseOverlay(true);
        if (pluginFieldEditOverlay != null && pluginFieldEditOverlay.Visible) pluginFieldEditOverlay.CloseOverlay(true);
        if (closeConfirmOverlay != null && closeConfirmOverlay.Visible) closeConfirmOverlay.CloseOverlay(true);
        if (uninstallConfirmOverlay != null && uninstallConfirmOverlay.Visible) uninstallConfirmOverlay.CloseOverlay(true);
        if (mpvInstallOverlay != null && mpvInstallOverlay.Visible && !mpvInstallOverlay.IsDownloading) mpvInstallOverlay.CloseOverlay();
        if (wrappedOverlay != null && wrappedOverlay.Visible) wrappedOverlay.CloseOverlay(true);
        if (statsDateOverlay != null && statsDateOverlay.Visible) statsDateOverlay.CloseOverlay(true);
        if (AboutArtistDialog.IsOpen) AboutArtistDialog.CloseImmediate();
        if (RecognitionDialog.IsOpen) RecognitionDialog.CloseIfOpen();
        if (v != ViewKind.Collection)
        {
            if (addSongSheet != null && addSongSheet.Visible) addSongSheet.CloseOverlay(true);
            colSearchOpen = false;
            colSearchQuery = "";
            colReorderMode = false;
        }
        if (v != ViewKind.Album)
        {
            albumSearchOpen = false;
            albumSearchQuery = "";
        }
        if (list != null && list.SelectionMode) list.ClearSelection();
        if (view == ViewKind.Search) onlineQuery = search.Query;
        view = v;
        bool nextSubRoute = IsSubRouteView();
        if (changedView && prevSubRoute != nextSubRoute)
        {
            float targetVis = nextSubRoute ? 0f : 1f;
            if (!playerWanted && !playerAnimating && IsHandleCreated)
            {
                Anim.Run("navSlide", navSubRouteVis, targetVis, 200, Anim.OutQuart,
                    delegate(float val) { navSubRouteVis = val; LayoutAll(); },
                    delegate { navSubRouteVis = targetVis; LayoutAll(); });
            }
            else
            {
                Anim.Cancel("navSlide");
                navSubRouteVis = targetVis;
            }
        }
        search.Hint = (v == ViewKind.Search) ? "Search songs, artists, podcasts" : "Filter...";
        if (!search.InputFocused)
            search.SetQueryQuiet(v == ViewKind.Search ? onlineQuery : "");
        else if (v == ViewKind.Search)
            onlineQuery = search.Query;
        UpdateNav();

        bool st = v == ViewKind.Settings;
        bool isLt = v == ViewKind.ListenTogether;
        if (changedView && prev == ViewKind.Artist && v != ViewKind.Artist && v != ViewKind.ArtistItems && v != ViewKind.Album)
        {
            ArtLoader.TrimLargeBitmapsOnly();
            if (list != null) list.TrimCachedStrips();
            TrimWorkingSet();
        }
        if (isLt) EnsureListenTogetherView();

        bool waitAuth = !BrowserSessionService.DetectionComplete && BrowserSessionService.HasSavedSessionFile();
        SuspendLayout();
        try
        {
            bool occludedByPlayer = playerWanted && !playerAnimating;
            settingsView.Visible = st && !occludedByPlayer;
            if (listenTogetherView != null) listenTogetherView.Visible = isLt && !occludedByPlayer;
            list.Visible = !st && !isLt && !occludedByPlayer;
            if (list != null)
            {
                if (v == ViewKind.Playlists)
                {
                    list.LibrarySearchHint = "Search your library";
                    list.LibrarySearchText = librarySearchQuery ?? "";
                }
                else if (v == ViewKind.Collection)
                {
                    list.LibrarySearchHint = "Search songs";
                    list.LibrarySearchText = colSearchQuery ?? "";
                }
                if (changedView && !st && !isLt) list.PrepareEnter();
            }

            if (!st && !isLt)
            {
                if (v != ViewKind.Home && startupSplash != null && startupSplash.IsActive)
                    TryCompleteStartupSplash(true);
                if (v == ViewKind.Explore && !exploreLoaded && !exploreLoading) LoadExplorePage();
                if (v == ViewKind.Home)
                {
                    CancelPendingHomeBgRefresh();
                    if (homeBgDirty)
                    {
                        homeBgDirty = false;
                        InvalidateHomeRowsCache();
                    }
                    if (!waitAuth && !liveHomeLoaded && !liveHomeLoading) LoadLiveHomePage(ActiveHomeChipParams(), false);
                }
                RefreshList(false);
                if (v == ViewKind.Home && !waitAuth && !HasHomeTasteContent()) RefreshRecs(false, false);
            }

            LayoutAll();
            if (changedView && !st && !isLt && list != null)
            {
                int savedY = 0;
                savedViewScroll.TryGetValue(v, out savedY);
                Dictionary<string, float> savedH = null;
                savedViewHorizScroll.TryGetValue(v, out savedH);
                if (savedY > 0 || (savedH != null && savedH.Count > 0))
                    list.RestoreScrollState(savedY, savedH);
            }
        }
        finally
        {
            ResumeLayout(false);
        }

        if (changedView)
            Invalidate(new Rectangle(0, GetTitleBarHeight(), ClientSize.Width, Dimensions.TopAppBarHeight));

        if (st)
        {
            OpenSettingsPage();
            if (changedView) settingsView.AnimateEnter();
        }
        else if (isLt)
        {
            if (listenTogetherView != null)
            {
                if (changedView) listenTogetherView.AnimateEnter();
                listenTogetherView.Invalidate();
            }
        }
        else
        {
            if (changedView)
                list.AnimateEnter();
        }
        if (v != ViewKind.Home) MaybeRefreshHomeTasteInBackground();
        if (cur == null) SyncDiscordPresence();
    }

    void ToggleLibrarySearch(bool open)
    {
        if (open)
        {
            librarySearchOpen = true;
            if (librarySearchBox != null)
            {
                librarySearchBox.Hint = "Search your library";
                librarySearchBox.Invalidate();
            }
            if (list != null)
            {
                list.LibrarySearchHint = "Search your library";
                list.LibrarySearchText = librarySearchQuery ?? "";
                list.LibrarySearchExpand = 0.02f;
            }
            RefreshList(false);
            if (list != null)
            {
                list.AnimateLibrarySearchExpand(true, delegate
                {
                    if (librarySearchOpen && librarySearchBox != null)
                    {
                        if (list != null) list.Update();
                        librarySearchBox.FocusInput();
                    }
                });
            }
            else if (librarySearchBox != null)
            {
                librarySearchBox.FocusInput();
            }
        }
        else
        {
            string closingText = librarySearchBox != null ? (librarySearchBox.Query ?? "") : (librarySearchQuery ?? "");
            librarySearchQuery = "";
            if (librarySearchOpen && list != null)
            {
                list.LibrarySearchText = closingText;
                if (list.LibrarySearchExpand > 0.975f) list.LibrarySearchExpand = 0.975f;
            }
            if (librarySearchBox != null)
            {
                librarySearchBox.Visible = false;
                librarySearchBox.SetQueryQuiet("");
            }
            if (!librarySearchOpen) return;
            if (list != null)
            {
                list.AnimateLibrarySearchExpand(false, delegate
                {
                    librarySearchOpen = false;
                    if (list != null) list.LibrarySearchText = "";
                    RefreshList(false);
                    LayoutAll();
                });
            }
            else
            {
                librarySearchOpen = false;
                RefreshList(false);
                LayoutAll();
            }
        }
    }

    void ToggleInlineTrackSearch(bool open, string currentQuery, Action<bool> setOpen, Action clearQuery, Func<bool> isStillOpen)
    {
        if (open)
        {
            setOpen(true);
            if (librarySearchBox != null)
            {
                librarySearchBox.Hint = "Search songs";
                librarySearchBox.SetQueryQuiet(currentQuery ?? "");
            }
            if (list != null)
            {
                list.LibrarySearchHint = "Search songs";
                list.LibrarySearchText = currentQuery ?? "";
                list.LibrarySearchExpand = 0.02f;
            }
            RefreshList(false);
            LayoutAll();
            if (list != null)
            {
                list.AnimateLibrarySearchExpand(true, delegate
                {
                    if (isStillOpen() && librarySearchBox != null)
                    {
                        if (list != null) list.Update();
                        librarySearchBox.ApplyTheme();
                        librarySearchBox.Visible = true;
                        librarySearchBox.BringToFront();
                        librarySearchBox.FocusInput();
                    }
                });
            }
            else if (librarySearchBox != null)
            {
                librarySearchBox.ApplyTheme();
                librarySearchBox.Visible = true;
                librarySearchBox.BringToFront();
                librarySearchBox.FocusInput();
            }
        }
        else
        {
            clearQuery();
            if (librarySearchBox != null)
            {
                librarySearchBox.Visible = false;
                librarySearchBox.SetQueryQuiet("");
            }
            if (!isStillOpen()) return;
            setOpen(false);
            if (list != null)
            {
                list.LibrarySearchText = "";
                list.LibrarySearchExpand = 1f;
            }
            RefreshList(false);
            LayoutAll();
        }
    }

    void ToggleCollectionSearch(bool open)
    {
        if (open) colReorderMode = false;
        ToggleInlineTrackSearch(open, colSearchQuery,
            delegate(bool v) { colSearchOpen = v; },
            delegate { colSearchQuery = ""; },
            delegate { return colSearchOpen; });
    }

    void ToggleAlbumSearch(bool open)
    {
        ToggleInlineTrackSearch(open, albumSearchQuery,
            delegate(bool v) { albumSearchOpen = v; },
            delegate { albumSearchQuery = ""; },
            delegate { return albumSearchOpen; });
    }


    bool queueAnimating;

    void ToggleQueueSidebar()
    {
        queueOpen = !queueOpen;
        RefreshQueueSidebar();
        int H = ClientSize.Height, W = ClientSize.Width;
        int topY = GetTitleBarHeight();
        int appH = Math.Max(1, H - topY);
        if (queueSidebar == null) { LayoutAll(); return; }
        queueSidebar.CancelSheetDrag();
        queueAnimating = true;
        if (queueOpen)
        {
            EnsureAutoplayChipsLoaded();
            int startTop = queueSidebar.Visible ? queueSidebar.Top : H;
            queueSidebar.SetBounds(0, startTop, W, appH);
            queueSidebar.Visible = true;
            queueSidebar.BringToFront();
            LayoutAll();
            Anim.Run("queue", startTop, (float)topY, 260, Anim.OutQuart,
                delegate(float v) { if (queueSidebar != null && !queueSidebar.IsDisposed) queueSidebar.Top = (int)Math.Round(v); },
                delegate { queueAnimating = false; });
        }
        else
        {
            float remFrac = Math.Max(0f, Math.Min(1f, (float)(H - queueSidebar.Top) / Math.Max(1, appH)));
            int closeMs = Math.Max(90, (int)Math.Round(210f * remFrac));
            Anim.Run("queue", queueSidebar.Top, (float)H, closeMs, Anim.InOut,
                delegate(float v) { if (queueSidebar != null && !queueSidebar.IsDisposed) queueSidebar.Top = (int)Math.Round(v); },
                delegate
                {
                    queueAnimating = false;
                    if (!queueOpen && queueSidebar != null && !queueSidebar.IsDisposed)
                    {
                        queueSidebar.Visible = false;
                        LayoutAll();
                    }
                });
        }
    }

    void GoBack()
    {
        if (view == ViewKind.ListenTogether && listenTogetherView != null && listenTogetherView.InSettingsMode)
        {
            listenTogetherView.SetSettingsMode(false);
        }
        else if (view == ViewKind.Settings && settingsSub != SettingsSub.Root)
        {
#if METROLIST_DEV
            if (IsDebugSubPage(settingsSub))
            {
                OpenSettingsSub(SettingsSub.Debug);
                return;
            }
#endif
            if (settingsSub == SettingsSub.PluginDetail)
            {
                OpenSettingsSub(SettingsSub.Plugins);
                return;
            }
            if (settingsReturnDirect)
            {
                settingsReturnDirect = false;
                SetView(backView);
            }
            else
            {
                OpenSettingsSub(SettingsSub.Root);
            }
        }
        else if (view == ViewKind.Album)
        {
            if (albumSearchOpen) ToggleAlbumSearch(false);
            else SetView(albumParentView);
        }
        else if (view == ViewKind.Browse)
            SetView(browseParentView);
        else if (view == ViewKind.Collection)
        {
            if (colSearchOpen) ToggleCollectionSearch(false);
            else if (colReorderMode) { colReorderMode = false; RefreshList(true); LayoutAll(); }
            else SetView(ViewKind.Playlists);
        }
        else if (view == ViewKind.ArtistItems)
            SetView(ViewKind.Artist);
        else
            SetView(backView == view ? ViewKind.Home : backView);
    }

    void UpdateSelectionBar()
    {
        if (selectionTopBar == null || list == null) return;
        int total = 0;
        for (int i = 0; i < list.Rows.Count; i++) if (list.Rows[i].T != null) total++;
        int sel = list.SelectedSrcs.Count;
        selectionTopBar.UpdateCount(sel, total > 0 && sel >= total);
    }

    Playlist ActiveSelectionPlaylist()
    {
        if (list == null) return null;
        for (int i = 0; i < list.Rows.Count; i++)
        {
            Row r = list.Rows[i];
            if (r.T != null && list.SelectedSrcs.Contains(r.T.Src))
                return r.Tag as Playlist;
        }
        return null;
    }

    void RefreshQueueSidebar()
    {
        if (queueSidebar == null) return;
        queueSidebar.Current = cur;
        queueSidebar.CurrentIndex = qIndex;
        queueSidebar.Playing = expectPlaying;
        queueSidebar.ShuffleOn = shuffle;
        queueSidebar.RepeatMode = repeat;
        if (autoplayQueueStart >= queue.Count) autoplayQueueStart = -1;
        queueSidebar.Locked = queueLocked;
        queueSidebar.AutoplayOn = autoPlayRadio;
        queueSidebar.AutoplayStartIndex = autoplayQueueStart;
        queueSidebar.AutoplayChips = autoplayChips;
        queueSidebar.AutoplayChipIndex = autoplayChipIndex;
        queueSidebar.AutoplayLoading = autoplayFetching;
        queueSidebar.FilterMode = 0;
        queueSidebar.QueueTitle = (view == ViewKind.Album && !string.IsNullOrEmpty(albumTitle)) ? albumTitle : "";
        queueSidebar.SleepTimerLabel = playerView != null ? playerView.SleepTimerLabel : "";
        queueSidebar.SetQueue(queue, cur, qIndex);
    }

    void UpdateNav()
    {
        ViewKind hl = (view == ViewKind.Artist || view == ViewKind.ArtistItems || view == ViewKind.Album || view == ViewKind.Browse ||
                       view == ViewKind.Collection || view == ViewKind.History || view == ViewKind.Stats ||
                       view == ViewKind.Explore || view == ViewKind.Settings ||
                       view == ViewKind.ListenTogether) ? backView : view;

        if (floatingNav != null)
        {
            int tab = 0;
            if (view == ViewKind.Search || hl == ViewKind.Search) tab = 1;
            else if (view == ViewKind.Playlists || view == ViewKind.Offline || hl == ViewKind.Playlists) tab = 2;
            if (floatingNav.ActiveTab != tab) floatingNav.SetActiveTab(tab);
            else floatingNav.Invalidate();
        }
        if (btnTopHistory != null) { btnTopHistory.Active = view == ViewKind.History; btnTopHistory.Invalidate(); }
        if (btnTopTogether != null) { btnTopTogether.Active = view == ViewKind.ListenTogether; btnTopTogether.Invalidate(); }
        if (btnTopAccount != null) { btnTopAccount.Active = (accountDialog != null && accountDialog.Visible) || view == ViewKind.Settings; btnTopAccount.Invalidate(); }
        UpdateAccountAvatarButton();

        string title = "Home";
        switch (view)
        {
            case ViewKind.Home: title = "Home"; break;
            case ViewKind.Search: title = "Search"; break;
            case ViewKind.ListenTogether: title = "Together"; break;
            case ViewKind.Playlists: title = "Library"; break;
            case ViewKind.Explore: title = "Explore & Charts"; break;
            case ViewKind.Stats: title = "Statistics"; break;
            case ViewKind.History: title = "History"; break;
            case ViewKind.Offline: title = "Offline Music"; break;
            case ViewKind.Settings: title = SettingsSubTitle(settingsSub); break;
            case ViewKind.Artist: title = ""; break;
            case ViewKind.ArtistItems: title = artistItemsTitle; break;
            case ViewKind.Album: title = albumTitle; break;
            case ViewKind.Browse: title = string.IsNullOrEmpty(browseTitle) ? "Browse" : browseTitle; break;
            case ViewKind.Collection: title = ""; break;
        }
        if (lblView != null && lblView.Text != title) lblView.Text = title;
        SyncTitleBarBackState();
    }


    void GoHome()
    {
        bool alreadyHome = (view == ViewKind.Home && !playerWanted);
        HidePlayer();
        backView = ViewKind.Home;
        if (alreadyHome)
        {
            if (list != null) list.ScrollToTop();
            return;
        }
        SetView(ViewKind.Home);
    }

    void PlayCurrentList(bool shuffleNow)
    {
        List<Track> all = new List<Track>();
        foreach (Row r in list.Rows) if (r.T != null) all.Add(r.T);
        if (all.Count == 0)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Row r in list.Rows)
            {
                if (r.IsCardShelf && r.Cards != null)
                {
                    foreach (ShelfCard sc in r.Cards)
                    {
                        if (sc.IsCircle || sc.Tracks == null) continue;
                        foreach (Track st in sc.Tracks)
                            if (st != null && !string.IsNullOrEmpty(st.Src) && seen.Add(st.Src))
                                all.Add(st);
                    }
                }
            }
        }
        if (all.Count == 0) return;
        if (view == ViewKind.Home && all.Count > 1)
        {
            List<Track> unique = new List<Track>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < all.Count; i++)
            {
                Track tr = all[i];
                if (tr != null && !string.IsNullOrEmpty(tr.Src) && seen.Add(tr.Src))
                    unique.Add(tr);
            }
            if (unique.Count > 0)
            {
                Track pick = unique[rnd.Next(unique.Count)];
                List<Track> sibs = new List<Track>();
                for (int i = 0; i < unique.Count; i++)
                {
                    if (!Track.SameIdentity(unique[i], pick))
                        sibs.Add(unique[i]);
                }
                for (int i = sibs.Count - 1; i > 0; i--)
                {
                    int j = rnd.Next(i + 1);
                    Track tmp = sibs[i]; sibs[i] = sibs[j]; sibs[j] = tmp;
                }
                if (sibs.Count > 15) sibs.RemoveRange(15, sibs.Count - 15);
                StartPickedTrack(pick, sibs);
                return;
            }
        }
        StartQueue(all, 0, shuffleNow);
    }

    Track ResolveTrackByKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        Track t;
        if (onlineAll.TryGetValue(key, out t) && t != null) return t;
        if (byPath.TryGetValue(key, out t) && t != null) return t;
        if (!key.StartsWith("yt:", StringComparison.OrdinalIgnoreCase) && File.Exists(key) && IsAudio(key))
        {
            Track lt = RegisterLocalAudioFile(key, true);
            if (lt != null && metaQueue.Count > 0) metaTimer.Start();
            return lt;
        }
        return null;
    }

    static bool Has(string s, string q)
    {
        return s != null && s.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
    }

    void RefreshList(bool keepScroll)
    {
        if (list == null) return;
        if (view == ViewKind.Settings) { RefreshSettings(); return; }
        if (view == ViewKind.ListenTogether) { if (listenTogetherView != null) listenTogetherView.Invalidate(); UpdateNav(); return; }

        string q = search.Query.Trim();
        Func<Track, bool> match = delegate(Track t)
        {
            return q.Length == 0 || Has(t.Title, q) || Has(t.Artist, q) || Has(t.Album, q);
        };
        StringComparer cmp = StringComparer.CurrentCultureIgnoreCase;
        List<Row> rows = new List<Row>();
        string countText = "";

        switch (view)
        {
            case ViewKind.Home:
                if (!homeRowsInvalidated && !homeBgDirty && cachedHomeRows != null && cachedHomeRows.Count > 1 && homeMoodChip < 0)
                {
                    rows.AddRange(cachedHomeRows);
                }
                else
                {
                    BuildHomeRows(rows);
                    if (rows.Count > 1 && homeMoodChip < 0)
                    {
                        cachedHomeRows = new List<Row>(rows);
                        homeRowsInvalidated = false;
                    }
                    PrefetchHomeArtInBackground();
                }
                break;

            case ViewKind.Search:
                BuildSearchRows(rows);
                break;

            case ViewKind.Playlists:
                BuildLibraryRows(rows, q, match, cmp, out countText);
                break;

            case ViewKind.Collection:
                BuildCollectionRows(rows, match, cmp, out countText);
                break;

            case ViewKind.History:
                BuildHistoryRows(rows, match, out countText);
                break;


            case ViewKind.Explore:
                BuildExploreRows(rows, out countText);
                break;

            case ViewKind.Stats:
                BuildStatsRows(rows, q, match, out countText);
                break;


            case ViewKind.Artist:
                BuildArtistRows(rows, match, out countText);
                break;

            case ViewKind.ArtistItems:
                BuildArtistItemsRows(rows, match, out countText);
                break;

            case ViewKind.Album:
                BuildAlbumRows(rows, out countText);
                break;

            case ViewKind.Browse:
                BuildBrowseRows(rows, match, out countText);
                break;

            case ViewKind.Offline:
                BuildOfflineRows(rows, match, cmp, out countText);
                break;
        }

        UpdateStatusText(true);
        list.ShowShuffleFab = (view == ViewKind.Home);
        string curSearchInput = (search.Query ?? "").Trim();
        bool searchShowingResults = !string.IsNullOrEmpty(onlineQuery)
            && string.Equals(curSearchInput, onlineQuery, StringComparison.OrdinalIgnoreCase)
            && (searching || searchSummarySections.Count > 0 || searchFilteredItems.Count > 0 || onlineResults.Count > 0);
        list.ShowRecognitionFab = (view == ViewKind.Home) || (view == ViewKind.Search && !searchShowingResults);
        list.ShuffleFabClicked = delegate
        {
            PlayCurrentList(true);
        };
        list.RecognitionFabClicked = delegate
        {
            OpenRecognitionScreen();
        };
        bool homeWaitingAuth = !BrowserSessionService.DetectionComplete && BrowserSessionService.HasSavedSessionFile();
        bool splashOpaque = startupSplash != null && startupSplash.IsOpaque;
        list.Current = cur;
        list.Playing = expectPlaying;
        list.ReorderMode = (view == ViewKind.Collection && colReorderMode && !list.SelectionMode);
        list.SkeletonGrid = (view == ViewKind.ArtistItems && !artistItemsIsSongs && artistItemsLoading);
        list.SkeletonHome = (view == ViewKind.Home && rows.Count <= 1);
        list.SetRows(rows, keepScroll);
        EnrichMissingDurations(rows);
        UpdateNav();
        list.Skeleton = !splashOpaque && (
                        (view == ViewKind.Search && (searching || loadingMore)) ||
                        (view == ViewKind.Home && (homeWaitingAuth || recLoading || moodLoading || liveHomeLoading) && rows.Count <= 1) ||
                        (view == ViewKind.Explore && exploreLoading && exploreCharts.Count == 0) ||
                        (view == ViewKind.Album && albumLoading && albumTracks.Count == 0) ||
                        (view == ViewKind.Browse && browseLoading) ||
                        (view == ViewKind.ArtistItems && !artistItemsIsSongs && artistItemsLoading) ||
                        ((view == ViewKind.Artist && artistFetching && artistWantMore) ||
                         (view == ViewKind.ArtistItems && artistItemsIsSongs && (artistLoading || (artistFetching && artistWantMore)))));
        if (view == ViewKind.Home && !homeWaitingAuth && liveHomeLoaded && rows.Count > 1)
            TryCompleteStartupSplash(true);
    }

    static void CollectMissingDuration(Track t, List<string> missing, HashSet<string> seen)
    {
        if (t == null || !t.IsOnline || t.Dur > 0 || string.IsNullOrEmpty(t.VideoId)) return;
        int cDur;
        if (MetrolistBrowse.TryGetCachedDuration(t.VideoId, out cDur))
        {
            t.Dur = cDur;
            return;
        }
        if (seen.Add(t.VideoId)) missing.Add(t.VideoId);
    }

    void EnrichMissingDurations(List<Row> rows)
    {
        if (rows == null || rows.Count == 0) return;
        List<string> missing = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < rows.Count; i++)
        {
            Row r = rows[i];
            if (r == null) continue;
            CollectMissingDuration(r.T, missing, seen);
            CollectMissingDuration(r.TopTrack, missing, seen);
            if (r.TopSubTracks != null)
                for (int ts = 0; ts < r.TopSubTracks.Count; ts++) CollectMissingDuration(r.TopSubTracks[ts], missing, seen);
            if (r.QuickPickTracks != null)
                for (int q = 0; q < r.QuickPickTracks.Count; q++) CollectMissingDuration(r.QuickPickTracks[q], missing, seen);
            if (r.Cards != null)
                for (int c = 0; c < r.Cards.Count; c++)
                    if (r.Cards[c] != null && r.Cards[c].Tracks != null && r.Cards[c].Tracks.Count == 1)
                        CollectMissingDuration(r.Cards[c].Tracks[0], missing, seen);
            if (r.SpeedDialArtists != null)
                for (int c = 0; c < r.SpeedDialArtists.Count; c++)
                    if (r.SpeedDialArtists[c] != null && r.SpeedDialArtists[c].Tracks != null && r.SpeedDialArtists[c].Tracks.Count == 1)
                        CollectMissingDuration(r.SpeedDialArtists[c].Tracks[0], missing, seen);
        }
        if (missing.Count == 0) return;

        MetrolistBrowse.FetchDurationsBatch(missing, delegate(Dictionary<string, int> resolved)
        {
            if (resolved == null || resolved.Count == 0 || IsDisposed) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    bool anyUpdated = false;
                    foreach (KeyValuePair<string, int> kv in resolved)
                    {
                        string key = "yt:" + kv.Key;
                        Track t;
                        if (onlineAll.TryGetValue(key, out t) && t != null && t.Dur <= 0 && kv.Value > 0)
                        {
                            t.Dur = kv.Value;
                            anyUpdated = true;
                        }
                        if (byPath.TryGetValue(key, out t) && t != null && t.Dur <= 0 && kv.Value > 0)
                        {
                            t.Dur = kv.Value;
                            anyUpdated = true;
                        }
                    }
                    if (anyUpdated)
                    {
                        if (list != null) list.Invalidate();
                        if (bar != null && bar.Visible) bar.Invalidate();
                        if (queueSidebar != null && queueSidebar.Visible) queueSidebar.Invalidate();
                    }
                }));
            }
            catch { }
        });
    }

    List<Track> Section(int idx)
    {
        List<Track> res = new List<Track>();
        if (idx < 0 || idx >= list.Rows.Count) return res;
        int lo = idx, hi;
        if (list.Rows[idx].IsHeader) lo = idx + 1;
        else while (lo > 0 && !list.Rows[lo - 1].IsHeader) lo--;
        hi = lo;
        while (hi < list.Rows.Count && !list.Rows[hi].IsHeader) { if (list.Rows[hi].T != null) res.Add(list.Rows[hi].T); hi++; }
        return res;
    }

    void OnActivated(int idx)
    {
        if (idx < 0 || idx >= list.Rows.Count) return;
        Row r = list.Rows[idx];
        if (r.Banner)
        {
            ChannelItem bc = r.Tag as ChannelItem;
            if (r.Link && bc != null) OpenArtistPage(bc.Name, bc.Id, bc.Avatar, true);
            return;
        }
        if (view == ViewKind.Search && !r.IsHeader && r.T != null)
        {
            string sub = !string.IsNullOrEmpty(r.RowSubTail) ? (r.T.ArtistShown + " \u2022 " + r.RowSubTail) : null;
            RecordRecentSearchTrack(r.T, sub);
        }
        if (!r.IsHeader && cur != null && r.T.Src == cur.Src) { TogglePlay(); return; }
        if (r.Tag is int && !r.IsHeader && queueSidebar != null && queueSidebar.Visible)
        {
            PlayIndex((int)r.Tag);
            return;
        }
        if (view == ViewKind.Search && !r.IsHeader && r.T != null)
        {
            StartQueue(new List<Track> { r.T }, 0, false);
            return;
        }
        if (!r.IsHeader && r.T != null)
        {
            StartPickedTrack(r.T, Section(idx));
            return;
        }
        List<Track> sec = Section(idx);
        if (sec.Count == 0) return;
        int start = r.IsHeader ? 0 : Math.Max(0, sec.IndexOf(r.T));
        StartQueue(sec, start, false);
    }
}
