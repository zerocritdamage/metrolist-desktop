using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    ListenTogetherView EnsureListenTogetherView()
    {
        if (listenTogetherView != null) return listenTogetherView;
        listenTogetherView = new ListenTogetherView();
        listenTogetherView.Visible = false;
        listenTogetherView.GetCurrentTrack = delegate { return cur; };
        listenTogetherView.GetCurrentPosition = delegate { return EngOk ? mpvEngine.Position : 0.0; };
        listenTogetherView.GetIsPlaying = delegate { return expectPlaying; };
        listenTogetherView.SettingsChanged = delegate
        {
            SaveSettings();
            SyncDiscordPresence();
            if (view == ViewKind.Settings) RefreshSettings();
        };
        Controls.Add(listenTogetherView);
        LayoutAll();
        return listenTogetherView;
    }

    EqualizerSheetOverlay EnsureEqualizerSheet()
    {
        if (equalizerSheet != null) return equalizerSheet;
        equalizerSheet = new EqualizerSheetOverlay();
        equalizerSheet.OnEqChanged = delegate
        {
            if (mpvEngine != null) mpvEngine.RefreshDsp();
            if (playerView != null && playerView.Visible) playerView.Invalidate();
            SaveSettings();
        };
        Controls.Add(equalizerSheet);
        return equalizerSheet;
    }

    AccountDialogOverlay EnsureAccountDialog()
    {
        if (accountDialog != null) return accountDialog;
        accountDialog = new AccountDialogOverlay();
        accountDialog.OnSyncLibraryClicked = delegate { SyncAccountLibrary(true, true); };
        accountDialog.IsSyncingLibrary = delegate { return accountLibrarySyncing; };
        accountDialog.GetSyncStatusText = delegate { return FormatLastSyncedText(); };
        accountDialog.OnLoginClicked = delegate { BeginAutomaticAccountSignIn(BrowserSessionService.IsAuthenticated); };
        accountDialog.OnSignOutClicked = delegate
        {
            BrowserSessionService.SignOut();
            SaveSettings();
            OnBrowserSessionChanged();
        };
        accountDialog.OnSwitchProfileClicked = delegate(string profileId)
        {
            string err;
            if (BrowserSessionService.SwitchToProfile(profileId, out err))
            {
                SaveSettings();
                OnBrowserSessionChanged();
                RefreshSettings();
            }
            else if (!string.IsNullOrEmpty(err))
            {
                M3DialogForm.ShowAlert(this, "Switch Account", err);
            }
        };
        accountDialog.OnRemoveProfileClicked = delegate(string profileId)
        {
            BrowserSessionService.RemoveSavedProfile(profileId);
        };
        accountDialog.OnIntegrationsClicked = delegate
        {
            HidePlayer();
            backView = view == ViewKind.Settings ? backView : view;
            if (backView == ViewKind.Settings) backView = ViewKind.Home;
            settingsSub = SettingsSub.IslandTray;
            SetView(ViewKind.Settings);
        };
        accountDialog.OnSettingsClicked = delegate
        {
            HidePlayer();
            backView = view == ViewKind.Settings ? backView : view;
            if (backView == ViewKind.Settings) backView = ViewKind.Home;
            settingsSub = SettingsSub.Root;
            SetView(ViewKind.Settings);
        };
        accountDialog.OnStatisticsClicked = delegate
        {
            HidePlayer();
            SetView(ViewKind.Stats);
        };
        accountDialog.OnDismissing = delegate
        {
            SyncTitleBarBackState();
        };
        accountDialog.OnClosed = delegate
        {
            if (btnTopAccount != null) { btnTopAccount.Active = view == ViewKind.Settings; btnTopAccount.Invalidate(); }
            SyncTitleBarBackState();
        };
        Controls.Add(accountDialog);
        return accountDialog;
    }

    internal void HoldSettingsMorphForSheet()
    {
        if (settingsView != null && !settingsView.IsDisposed && settingsView.Visible)
            settingsView.HoldActiveMorph();
    }

    internal void ReleaseSettingsMorphForSheet()
    {
        if (settingsView != null && !settingsView.IsDisposed)
            settingsView.ReleaseHeldMorph();
    }

    ExpressiveDrawerOverlay EnsureExpressiveDrawer()
    {
        if (expressiveDrawer == null)
        {
            expressiveDrawer = new ExpressiveDrawerOverlay();
            Controls.Add(expressiveDrawer);
        }
        return expressiveDrawer;
    }

    PlaylistChooserSheet EnsurePlaylistChooser()
    {
        if (playlistChooser == null)
        {
            playlistChooser = new PlaylistChooserSheet();
            playlistChooser.GetPlaylists = delegate { return playlists; };
            playlistChooser.OnAddTracksToPlaylists = delegate(List<Track> trs, List<Playlist> pls)
            {
                if (trs == null || pls == null) return;
                foreach (Playlist pl in pls)
                {
                    foreach (Track t in trs) AddToPlaylist(pl, t);
                }
            };
            playlistChooser.OnCreatePlaylistWithTracks = delegate(List<Track> trs, string name)
            {
                if (string.IsNullOrEmpty(name)) return;
                Playlist p = playlists.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.CurrentCultureIgnoreCase));
                bool isNewPl = (p == null);
                if (isNewPl)
                {
                    p = new Playlist { Name = name };
                    playlists.Add(p);
                }
                if (trs != null) foreach (Track t in trs) AddToPlaylist(p, t);
                if (isNewPl) CreatePlaylistSynced(p, trs);
            };
            Controls.Add(playlistChooser);
        }
        return playlistChooser;
    }

    SongDetailsSheet EnsureSongDetailsSheet()
    {
        if (songDetailsSheet == null)
        {
            songDetailsSheet = new SongDetailsSheet();
            songDetailsSheet.DlStateFn = DlState;
            Controls.Add(songDetailsSheet);
        }
        return songDetailsSheet;
    }

    SongEditSheet EnsureSongEditSheet()
    {
        if (songEditSheet == null)
        {
            songEditSheet = new SongEditSheet();
            songEditSheet.OnSave = delegate(Track t, string nt, string na)
            {
                if (t == null) return;
                t.Title = nt;
                t.Artist = na;
                t.Artists = null;
                trackOverrides[t.Src] = new KeyValuePair<string, string>(nt, na);
                SaveTrackOverrides();
                SaveOnline();
                SaveCache();
                if (cur == t)
                {
                    if (playerView != null) { playerView.Title = t.Title; playerView.Artist = t.ArtistShown; playerView.Artists = null; playerView.Invalidate(); }
                    if (bar != null) bar.Invalidate();
                    Text = t.Title + " - " + BuildInfo.AppDisplayName;
                }
                RefreshList(true);
                RefreshQueueSidebar();
            };
            songEditSheet.OnReset = delegate(Track t)
            {
                if (t == null) return;
                trackOverrides.Remove(t.Src);
                SaveTrackOverrides();
                RefreshList(true);
            };
            Controls.Add(songEditSheet);
        }
        return songEditSheet;
    }

    NewPlaylistMenuOverlay EnsureNewPlaylistMenu()
    {
        if (newPlaylistMenu == null)
        {
            newPlaylistMenu = new NewPlaylistMenuOverlay();
            newPlaylistMenu.OnCreatePlaylist = delegate
            {
                EnsureCreatePlaylistOverlay().ShowDialogOverlay(this);
            };
            newPlaylistMenu.OnImportPlaylist = delegate
            {
                HidePlayer();
                backView = ViewKind.Playlists;
                settingsReturnDirect = true;
                SetView(ViewKind.Settings);
                OpenSettingsSub(SettingsSub.Backup);
            };
            newPlaylistMenu.OnAddLocalFolder = delegate
            {
                AddFolderDialog();
            };
            Controls.Add(newPlaylistMenu);
        }
        return newPlaylistMenu;
    }

    CreatePlaylistOverlay EnsureCreatePlaylistOverlay()
    {
        if (createPlaylistOverlay == null)
        {
            createPlaylistOverlay = new CreatePlaylistOverlay();
            createPlaylistOverlay.OnCreated = delegate(string name)
            {
                if (string.IsNullOrWhiteSpace(name)) return;
                Playlist np = new Playlist { Name = name.Trim() };
                playlists.Add(np);
                SavePlaylists();
                CreatePlaylistSynced(np, null);
                OpenLibraryCollection("pl:" + np.Name, np.Name, IK.List, 5, np);
            };
            Controls.Add(createPlaylistOverlay);
        }
        return createPlaylistOverlay;
    }

    EditArtistAliasOverlay EnsureEditArtistAliasOverlay()
    {
        if (editArtistAliasOverlay == null)
        {
            editArtistAliasOverlay = new EditArtistAliasOverlay();
            editArtistAliasOverlay.OnChanged = delegate
            {
                if (expressiveDrawer != null && expressiveDrawer.Visible) expressiveDrawer.CloseOverlay();
                SyncPlayerViewState();
                RefreshList(true);
            };
            Controls.Add(editArtistAliasOverlay);
        }
        return editArtistAliasOverlay;
    }

    PluginFieldEditOverlay EnsurePluginFieldEditOverlay()
    {
        if (pluginFieldEditOverlay == null)
        {
            pluginFieldEditOverlay = new PluginFieldEditOverlay();
            Controls.Add(pluginFieldEditOverlay);
        }
        return pluginFieldEditOverlay;
    }

    PluginApplyOverlay EnsurePluginApplyOverlay()
    {
        if (pluginApplyOverlay == null)
        {
            pluginApplyOverlay = new PluginApplyOverlay();
            Controls.Add(pluginApplyOverlay);
        }
        return pluginApplyOverlay;
    }

    SensitiveBackupOverlay EnsureSensitiveBackupOverlay()
    {
        if (sensitiveBackupOverlay == null)
        {
            sensitiveBackupOverlay = new SensitiveBackupOverlay();
            sensitiveBackupOverlay.OnConfirmed = delegate
            {
                BackupData();
            };
            Controls.Add(sensitiveBackupOverlay);
        }
        return sensitiveBackupOverlay;
    }

    void MinimizeToTray()
    {
        Hide();
        if (bgTrimTimer != null)
        {
            bgTrimTimer.Stop();
            bgTrimTimer.Start();
        }
        SyncDynamicIsland();
    }

    CloseConfirmOverlay EnsureCloseConfirmOverlay()
    {
        if (closeConfirmOverlay == null)
        {
            closeConfirmOverlay = new CloseConfirmOverlay();
            closeConfirmOverlay.OnMinimizeToTray = delegate(bool remember)
            {
                if (remember) { closeAction = 1; SaveSettings(); }
                MinimizeToTray();
            };
            closeConfirmOverlay.OnCloseApp = delegate(bool remember)
            {
                if (remember) { closeAction = 2; SaveSettings(); }
                exiting = true;
                Close();
            };
            Controls.Add(closeConfirmOverlay);
        }
        return closeConfirmOverlay;
    }

    UninstallConfirmOverlay EnsureUninstallConfirmOverlay()
    {
        if (uninstallConfirmOverlay == null)
        {
            uninstallConfirmOverlay = new UninstallConfirmOverlay();
            uninstallConfirmOverlay.OnConfirmUninstall = delegate { ExecuteCleanUninstallAppData(); };
            uninstallConfirmOverlay.OnDismissed = delegate { SyncVolumeBallVisibility(); };
            Controls.Add(uninstallConfirmOverlay);
        }
        return uninstallConfirmOverlay;
    }

    MpvInstallOverlay EnsureMpvInstallOverlay()
    {
        if (mpvInstallOverlay == null)
        {
            mpvInstallOverlay = new MpvInstallOverlay();
            mpvInstallOverlay.OnInstalled = delegate(bool wasDryRun)
            {
                if (!wasDryRun) RebuildEngine();
#if METROLIST_DEV
                if (settingsSub == SettingsSub.DebugAudio || settingsSub == SettingsSub.DebugDiagnostics)
                    RefreshSettings();
#endif
            };
            mpvInstallOverlay.OnDismissed = delegate { SyncVolumeBallVisibility(); };
            Controls.Add(mpvInstallOverlay);
        }
        return mpvInstallOverlay;
    }

    void HandleUserCloseRequest()
    {
        if (closeAction == 1)
        {
            MinimizeToTray();
            return;
        }
        if (closeAction == 2)
        {
            exiting = true;
            Close();
            return;
        }
        ShowCloseConfirmOverlay();
    }

    void ShowCloseConfirmOverlay()
    {
        if (!Visible || WindowState == FormWindowState.Minimized)
            ShowMain();
        EnsureCloseConfirmOverlay().ShowDialogOverlay(this);
    }

    PlaylistImportSheetOverlay EnsurePlaylistImportSheet()
    {
        if (playlistImportSheet == null)
        {
            playlistImportSheet = new PlaylistImportSheetOverlay();
            playlistImportSheet.ResolveOnline = ResolveOnlineForImport;
            playlistImportSheet.OnImportedDetailed = delegate(string plName, List<Track> trs, List<ImportedSkippedTrack> unmatched, int sourceTotal)
            {
                List<ImportedSkippedTrack> dups = new List<ImportedSkippedTrack>();
                int added = MergeImportedPlaylist(plName, trs, dups);
                List<ImportedSkippedTrack> allSkipped = new List<ImportedSkippedTrack>();
                if (unmatched != null && unmatched.Count > 0) allSkipped.AddRange(unmatched);
                if (dups.Count > 0) allSkipped.AddRange(dups);

                if (undoSnackbar != null)
                {
                    if (allSkipped.Count == 0 && added > 0)
                    {
                        undoSnackbar.ShowMessage("Imported " + added + (added == 1 ? " song" : " songs") + " to \"" + plName + "\"", null, 3500);
                    }
                    else if (allSkipped.Count > 0)
                    {
                        int uCount = unmatched != null ? unmatched.Count : 0;
                        int dCount = dups.Count;
                        string title = added == 0
                            ? "No new songs added"
                            : string.Format("Imported {0} of {1} songs", added, sourceTotal);
                        string body;
                        if (uCount > 0 && dCount > 0)
                            body = string.Format("{0} couldn't be loaded \u2022 {1} duplicate{2}", uCount, dCount, dCount == 1 ? "" : "s");
                        else if (uCount > 0)
                            body = uCount == 1 ? "1 song couldn't be loaded" : (uCount + " songs couldn't be loaded");
                        else
                            body = dCount == 1 ? "1 duplicate skipped" : (dCount + " duplicates skipped");

                        List<ImportedSkippedTrack> capSkipped = allSkipped;
                        string capName = plName;
                        int capAdded = added;
                        int capTotal = sourceTotal;
                        undoSnackbar.ShowNotice(title, body, delegate
                        {
                            PlaylistImportNoticeDialog.Show(this, capName, capAdded, capTotal, capSkipped);
                        }, 9500, "Details");
                    }
                }
            };
            playlistImportSheet.OnImported = delegate(string plName, List<Track> trs)
            {
                int added = MergeImportedPlaylist(plName, trs, null);
                if (undoSnackbar != null && added > 0)
                    undoSnackbar.ShowMessage("Imported " + added + (added == 1 ? " song" : " songs") + " to \"" + plName + "\"", null, 3500);
            };
            Controls.Add(playlistImportSheet);
        }
        return playlistImportSheet;
    }

    SelectionMenuOverlay EnsureSelectionMenuOverlay()
    {
        if (selectionMenuOverlay == null || selectionMenuOverlay.IsDisposed)
            selectionMenuOverlay = new SelectionMenuOverlay();
        return selectionMenuOverlay;
    }

    StatisticsDateRangeOverlay EnsureStatsDateRangeOverlay()
    {
        if (statsDateOverlay == null || statsDateOverlay.IsDisposed)
        {
            statsDateOverlay = new StatisticsDateRangeOverlay();
            Controls.Add(statsDateOverlay);
        }
        return statsDateOverlay;
    }

    EditCoverOverlay EnsureEditCoverOverlay()
    {
        if (editCoverOverlay == null)
        {
            editCoverOverlay = new EditCoverOverlay();
            Controls.Add(editCoverOverlay);
        }
        return editCoverOverlay;
    }

    AddSongSheetOverlay EnsureAddSongSheet()
    {
        if (addSongSheet == null)
        {
            addSongSheet = new AddSongSheetOverlay();
            addSongSheet.OnSearchRequested = delegate(string q, Action<List<Track>, string> done)
            {
                string filterParam = MetrolistBrowse.SearchFilterParams.Length > 1 ? MetrolistBrowse.SearchFilterParams[1] : "";
                MetrolistBrowse.FetchSearchFiltered(q, filterParam, delegate(List<SearchYTItem> items, string err)
                {
                    List<Track> found = new List<Track>();
                    if (items != null)
                    {
                        foreach (SearchYTItem yt in items)
                        {
                            if (yt != null && (yt.Kind == 0 || yt.Kind == 1) && !string.IsNullOrEmpty(yt.Id))
                                found.Add(GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year));
                        }
                    }
                    if (found.Count > 0)
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            try
                            {
                                BeginInvoke(new Action(delegate
                                {
                                    if (!IsDisposed && done != null) done(found, err);
                                }));
                            }
                            catch { }
                        }
                        return;
                    }
                    YouTubeCatalogService.SearchAll(q, 20, delegate(List<OnlineItem> yitems, List<ChannelItem> chans, string yerr, string token)
                    {
                        List<Track> fb = new List<Track>();
                        if (yitems != null)
                        {
                            foreach (OnlineItem it in yitems)
                            {
                                if (it != null && !string.IsNullOrEmpty(it.Id))
                                    fb.Add(GetOnline(it.Id, it.Title, it.Uploader, it.Dur, it.ChannelId, null, 0, it.Artists));
                            }
                        }
                        string finalErr = fb.Count > 0 ? "" : (!string.IsNullOrEmpty(yerr) ? yerr : err);
                        if (!IsDisposed && IsHandleCreated)
                        {
                            try
                            {
                                BeginInvoke(new Action(delegate
                                {
                                    if (!IsDisposed && done != null) done(fb, finalErr);
                                }));
                            }
                            catch { }
                        }
                    });
                });
            };
            addSongSheet.OnAddSong = delegate(Track tr, bool allowDup)
            {
                if (colPlaylist != null && tr != null)
                {
                    AddToPlaylist(colPlaylist, tr, allowDup);
                    if (undoSnackbar != null)
                        undoSnackbar.ShowMessage("Added \"" + (tr.Title ?? "Song") + "\"", null, 3000);
                }
            };
            Controls.Add(addSongSheet);
        }
        return addSongSheet;
    }

    void OpenEqualizerDialog()
    {
        if (MpvPlayer.BitPerfectMode)
        {
            if (undoSnackbar != null)
                undoSnackbar.ShowMessage("Equalizer and DSP are disabled while Bit-Perfect mode is on", null, 2600);
            return;
        }
        EnsureEqualizerSheet().ShowDrawer(this, false);
    }

    void OpenTempoPitchDialog()
    {
        if (MpvPlayer.BitPerfectMode)
        {
            if (undoSnackbar != null)
                undoSnackbar.ShowMessage("Equalizer and DSP are disabled while Bit-Perfect mode is on", null, 2600);
            return;
        }
        EnsureEqualizerSheet().ShowTempoPitch(this);
    }

    DownloadOverlay EnsureDownloadOverlay()
    {
        if (downloadOverlay != null) return downloadOverlay;
        downloadOverlay = new DownloadOverlay();
        downloadOverlay.OnPickFolder = delegate
        {
            return ChooseDownloadFolderDialog() ? downloadFolder : "";
        };
        downloadOverlay.OnStartDownload = delegate(List<Track> items, int qMode)
        {
            StartModalDownload(items, qMode);
        };
        downloadOverlay.OnCancelDownload = delegate(List<Track> items)
        {
            CancelModalDownloads(items);
        };
        downloadOverlay.OnOpenDownloaded = delegate(string savedPath)
        {
            if (!string.IsNullOrEmpty(savedPath) && File.Exists(savedPath))
                ShowDownloadedFileInExplorer(savedPath);
            else
                OpenDownloadsFolderInExplorer();
        };
        downloadOverlay.OnRemoveDownload = delegate(Track t)
        {
            return RemoveDownload(t);
        };
        Controls.Add(downloadOverlay);
        return downloadOverlay;
    }

    SleepTimerOverlay EnsureSleepTimerOverlay()
    {
        if (sleepTimerOverlay != null) return sleepTimerOverlay;
        sleepTimerOverlay = new SleepTimerOverlay();
        sleepTimerOverlay.SleepTimerCommitted = delegate(int mins, bool endOfTrack, bool stopWhenTimerEnds, bool fadeOut, bool setAsDefault)
        {
            sleepStopAtTrackEnd = endOfTrack;
            sleepTimerUntil = mins > 0 ? DateTime.Now.AddMinutes(mins) : DateTime.MinValue;
            sleepStopWhenTimerEnds = stopWhenTimerEnds;
            sleepFadeOut = fadeOut;
            sleepFadeActive = false;
            if (setAsDefault)
            {
                if (mins > 0) sleepDefaultMinutes = mins;
                sleepStopWhenTimerEndsDefault = stopWhenTimerEnds;
                sleepFadeOutDefault = fadeOut;
                SaveSettings();
            }
            if (EngOk && mins == 0 && !endOfTrack) { try { mpvEngine.Volume = volume; } catch { } }
            UpdateSleepTimerLabel();
            RefreshQueueSidebar();
        };
        Controls.Add(sleepTimerOverlay);
        return sleepTimerOverlay;
    }

    void OpenSleepTimerDialog()
    {
        SleepTimerOverlay ov = EnsureSleepTimerOverlay();
        ov.SleepTimerLabel = playerView != null ? playerView.SleepTimerLabel : "";
        ov.SleepDefaultMinutes = sleepDefaultMinutes;
        ov.SleepStopWhenTimerEndsDefault = sleepStopWhenTimerEndsDefault;
        ov.SleepFadeOutDefault = sleepFadeOutDefault;
        ov.ShowDialogOverlay(this);
    }

    void UpdateSleepTimerLabel()
    {
        string lbl = "";
        if (sleepStopAtTrackEnd) lbl = "End of Song";
        else if (sleepTimerUntil > DateTime.Now)
        {
            int rem = (int)Math.Ceiling((sleepTimerUntil - DateTime.Now).TotalMinutes);
            lbl = rem + "m left";
        }
        if (playerView != null)
        {
            playerView.SleepTimerLabel = lbl;
            if (playerView.Visible) playerView.Invalidate();
        }
        if (sleepTimerOverlay != null)
        {
            sleepTimerOverlay.SleepTimerLabel = lbl;
            if (sleepTimerOverlay.Visible) sleepTimerOverlay.Invalidate();
        }
        if (queueSidebar != null)
        {
            queueSidebar.SleepTimerLabel = lbl;
            if (queueSidebar.Visible) queueSidebar.Invalidate();
        }
    }

    void OpenRecognitionScreen()
    {
        RecognitionDialog.Show(this, delegate(RecognitionMatch m)
        {
            if (m == null) return;
            if (!string.IsNullOrEmpty(m.YouTubeVideoId))
            {
                Track tr = GetOnline(m.YouTubeVideoId, m.Title, m.Artist, 0, "");
                StartQueue(new List<Track>(new Track[] { tr }), 0, false);
                return;
            }
            string q = ((m.Title ?? "") + " " + (m.Artist ?? "")).Trim();
            if (!string.IsNullOrEmpty(q))
            {
                HidePlayer();
                SetView(ViewKind.Search);
                if (search != null) search.SetQueryQuiet(q);
                DoOnlineSearch(q);
            }
        });
    }

    void OpenLyricsEditorDialog()
    {
        if (cur == null) return;
        string edited = LyricsEditorDialog.Show(this, cur, curLyrics, delegate { return mpvEngine != null ? mpvEngine.Position : 0.0; });
        if (edited == null) return;
        LyricsResult res = LyricsService.SaveCustomLyrics(cur, edited);
        curLyrics = res;
        romStarted = false;
        if (playerView != null)
        {
            playerView.ActiveLyricsProvider = res.Provider ?? "";
            playerView.SetLyrics(res.Lines, res.Synced, res.Status);
        }
        if (Romanizer.NeedsRomanization(res.Lines)) StartRomanize();
        if (IntegrationsService.TranslateLyricsEnabled) StartTranslateLyrics();
        SyncDynamicIsland();
        if (island != null && !island.IsDisposed) island.NotifyLyricsUpdated();
    }

    void ApplyLyricsCandidate(LyricsCandidate picked)
    {
        if (picked == null || cur == null) return;
        LyricsResult res = LyricsService.ApplyCandidate(cur, picked, curLyrics);
        if (res == null) return;
        curLyrics = res;
        lyricsFor = cur;
        romStarted = false;
        if (playerView != null)
        {
            playerView.ActiveLyricsProvider = res.Provider ?? "";
            playerView.SetLyrics(res.Lines, res.Synced, res.Status);
        }
        if (Romanizer.NeedsRomanization(res.Lines)) StartRomanize();
        if (IntegrationsService.TranslateLyricsEnabled) StartTranslateLyrics();
        SyncDynamicIsland();
        if (island != null && !island.IsDisposed) island.NotifyLyricsUpdated();
    }

    void ToggleTranslateLyrics()
    {
        if (!IntegrationsService.HasAiToken)
        {
            IntegrationsService.TranslateLyricsEnabled = false;
            if (AiTranslationDialog.Show(this))
            {
                SaveSettings();
                RefreshSettings();
            }
            if (!IntegrationsService.HasAiToken)
            {
                if (playerView != null) playerView.Invalidate();
                return;
            }
        }
        IntegrationsService.TranslateLyricsEnabled = !IntegrationsService.TranslateLyricsEnabled;
        SaveSettings();
        if (IntegrationsService.TranslateLyricsEnabled && curLyrics != null && curLyrics.Lines.Count > 0)
        {
            StartTranslateLyrics();
        }
        if (playerView != null) playerView.RomUpdated();
    }

    void StartRadioForTrack(Track t)
    {
        if (t == null || !t.IsOnline || string.IsNullOrEmpty(t.VideoId)) return;
        if (IsListenTogetherGuest())
        {
            if (!ListenTogetherService.EffectiveSongVotingEnabled)
            {
                if (!ListenTogetherService.SendGuestQueueCommand("qradio", t))
                    ShowGuestRateLimitToast("Wait a moment before editing queue");
                else if (undoSnackbar != null)
                    undoSnackbar.ShowTrackNotification("Started radio for the room", t, null, 2800, null);
            }
            else
            {
                BlockGuestSongChange();
            }
            return;
        }
        MetrolistBrowse.FetchRadioQueue(t.VideoId, delegate(List<OnlineItem> items)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (items == null || items.Count == 0) return;
                    List<Track> radioTracks = new List<Track>();
                    radioTracks.Add(t);
                    HashSet<string> seen = new HashSet<string>();
                    seen.Add(t.VideoId);
                    foreach (OnlineItem it in items)
                    {
                        if (seen.Add(it.Id))
                            radioTracks.Add(GetOnline(it.Id, it.Title, it.Uploader, it.Dur, it.ChannelId, null, 0, it.Artists));
                    }
                    if (!autoPlayRadio) { autoPlayRadio = true; SaveSettings(); }
                    if (cur != t) StartPickedTrack(t, radioTracks);
                    else PopulateAutoplayFromSiblings(t, radioTracks);
                    if (!queueOpen) ToggleQueueSidebar();
                }));
            }
            catch { }
        });
    }

    void ApplyLoadedSettings()
    {
        UpdateModeButtons();
        UpdatePlayButton();
        UpdateLikeButton();
        SetLyricsStatus();
    }

    void BuildTray()
    {
        tray = new NotifyIcon();
        tray.Icon = appIcon;
        tray.Text = BuildInfo.AppDisplayName;
        tray.Visible = true;
        tray.DoubleClick += delegate { ShowMain(); };

        trayMenu = new TrayMenuPopup();
        trayMenu.OnOpenApp = delegate { ShowMain(); };
        trayMenu.OnPlayPause = delegate { TogglePlay(); SyncTrayMenuState(); };
        trayMenu.OnPrev = delegate { Prev(); SyncTrayMenuState(); };
        trayMenu.OnNext = delegate { Advance(false); SyncTrayMenuState(); };
        trayMenu.OnToggleIslandLock = delegate
        {
            dynamicIslandMouseLock = !dynamicIslandMouseLock;
            SyncDynamicIsland();
            SaveSettings();
            SyncTrayMenuState();
        };
        trayMenu.OnVolumeChanged = delegate(int v) { SetVolume(v); SyncDynamicIsland(); };
        trayMenu.OnToggleMute = delegate { ToggleMute(); SyncDynamicIsland(); SyncTrayMenuState(); };
        trayMenu.OnExit = delegate { exiting = true; Close(); };

        tray.MouseUp += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                SyncTrayMenuState();
                trayMenu.ShowAtCursor(Cursor.Position);
            }
        };
    }

    void BuildDynamicIsland()
    {
        island = new DynamicIslandForm();
        island.OnPlayPause = delegate { TogglePlay(); };
        island.OnNext = delegate { Advance(false); };
        island.OnPrev = delegate { Prev(); };
        island.OnToggleLike = delegate { if (cur != null) ToggleLike(cur); };
        island.OnCycleRepeat = delegate { repeat = (repeat + 1) % 3; UpdateModeButtons(); SaveSettings(); };
        island.OnToggleLyrics = delegate
        {
            dynamicIslandLyrics = !dynamicIslandLyrics;
            island.ShowLyrics = dynamicIslandLyrics;
            if (dynamicIslandLyrics && cur != null && lyricsFor != cur) LoadLyricsIfNeeded();
            SyncDynamicIsland();
            SaveSettings();
            if (view == ViewKind.Settings && settingsSub == SettingsSub.IslandTray) RefreshSettings();
        };
        island.OnToggleMouseLock = delegate(bool locked)
        {
            dynamicIslandMouseLock = locked;
            SyncDynamicIsland();
            SaveSettings();
            if (view == ViewKind.Settings && settingsSub == SettingsSub.IslandTray) RefreshSettings();
        };
        island.OnSetVolume = delegate(int v) { SetVolume(v); SyncDynamicIsland(); };
        island.OnToggleMute = delegate { ToggleMute(); SyncDynamicIsland(); };
        island.OnSeekFraction = delegate(double f)
        {
            int dur = DurationNow();
            if (cur != null && dur > 0) SeekTo(f * dur);
        };
        island.OnSeekSeconds = delegate(double sec) { SeekTo(sec); };
        island.OnRestoreApp = delegate { islandDismissed = false; ShowMain(); };
        island.OnDismiss = delegate { islandDismissed = true; SyncDynamicIsland(); };
        island.OnFloatingPositionSaved = delegate(float xf, float yf)
        {
            dynamicIslandPosX = xf;
            dynamicIslandPosY = yf;
            SaveSettings();
        };
    }

    void ShowMain()
    {
        islandDismissed = false;
        if (bgTrimTimer != null) bgTrimTimer.Stop();
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        InvalidateAllUiControls();
        Anim.Wake();
        SyncDynamicIsland();
    }
}
