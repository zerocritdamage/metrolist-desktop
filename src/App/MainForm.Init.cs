using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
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
        try
        {
            Type t = Type.GetTypeFromProgID("WMPlayer.OCX.7");
            if (t == null) t = Type.GetTypeFromProgID("WMPlayer.OCX");
            if (t == null) throw new Exception("WMPlayer.OCX is not registered.");
            wmp = Activator.CreateInstance(t);
            wmpOk = true;
        }
        catch (Exception ex)
        {
            wmpOk = false;
            playerError = ex.Message;
        }
        ApplyEngine();
    }

    void ApplyEngine()
    {
        YtDlp.Best = true;
        eng = null;
        if (!MpvPlayer.HasDll()) return;
        try
        {
            MpvDeck m = new MpvDeck(volume);
            if (m.Alive)
            {
                mpvEngine = m;
                eng = m;
                try { eng.settings.mute = muted; } catch { }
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
        if (MessageBox.Show(this,
            "Metrolist requires mpv-2.dll to play and stream music.\n\nWould you like to download it automatically now? (~30 MB)",
            "mpv-2.dll Missing", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            Form progressForm = new Form();
            progressForm.Text = "Downloading mpv-2.dll";
            progressForm.ClientSize = new Size(420, 130);
            progressForm.FormBorderStyle = FormBorderStyle.FixedDialog;
            progressForm.StartPosition = FormStartPosition.CenterParent;
            progressForm.MaximizeBox = false;
            progressForm.MinimizeBox = false;
            progressForm.BackColor = Theme.Bg;
            progressForm.ForeColor = Theme.Text;

            Label lblStatus = new Label();
            lblStatus.Text = "Initializing download...";
            lblStatus.SetBounds(20, 20, 380, 24);
            lblStatus.Font = Theme.Body;
            lblStatus.ForeColor = Theme.Text;
            progressForm.Controls.Add(lblStatus);

            ProgressBar pb = new ProgressBar();
            pb.SetBounds(20, 52, 380, 22);
            pb.Minimum = 0;
            pb.Maximum = 100;
            pb.Value = 0;
            progressForm.Controls.Add(pb);

            progressForm.Shown += delegate
            {
                MpvDownloader.DownloadAsync(
                    delegate(string status, int pct)
                    {
                        try
                        {
                            if (progressForm.IsDisposed) return;
                            progressForm.BeginInvoke((Action)delegate
                            {
                                lblStatus.Text = status;
                                pb.Value = Math.Max(0, Math.Min(100, pct));
                            });
                        }
                        catch { }
                    },
                    delegate(bool success, string error)
                    {
                        try
                        {
                            if (progressForm.IsDisposed) return;
                            progressForm.BeginInvoke((Action)delegate
                            {
                                progressForm.Close();
                                if (success)
                                {
                                    RebuildEngine();
                                    MessageBox.Show(this, "mpv-2.dll was downloaded and installed successfully!", "Metrolist", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                }
                                else
                                {
                                    MessageBox.Show(this, "Failed to download mpv-2.dll:\n" + error, "Download Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                }
                            });
                        }
                        catch { }
                    }
                );
            };

            progressForm.ShowDialog(this);
        }
    }

    MetrolistRailItem Rail(string text, IK kind, string tip)
    {
        MetrolistRailItem r = new MetrolistRailItem(kind, text);
        Controls.Add(r);
        tips.SetToolTip(r, tip);
        return r;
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
        // Metrolist 1:1 Left AppNavigationRail (Screens.MainScreens: Home, Search, Library)
        railHome = Rail("Home", IK.Home, "Home");
        railSearch = Rail("Search", IK.Search, "Search");
        railLibrary = Rail("Library", IK.Library, "Library");

        railHome.Click += delegate { GoHome(); };
        railSearch.Click += delegate { HidePlayer(); SetView(ViewKind.Search); };
        railLibrary.Click += delegate { HidePlayer(); SetView(ViewKind.Playlists); };

        // Metrolist 1:1 TopAppBar right action buttons (History, Stats, Listen Together, Account)
        btnTopHistory = TopBtn(IK.History, "Listening History");
        btnTopStats = TopBtn(IK.Stats, "Stats & Wrapped");
        btnTopTogether = TopBtn(IK.ListenTogether, "Listen Together");
        btnTopAccount = TopBtn(IK.Account, "Account & Settings");
        btnTopAdd = TopBtn(IK.Add, "Import Equalizer Profile");
        btnTopAdd.Visible = false;

        btnTopHistory.Click += delegate { HidePlayer(); backView = ViewKind.Home; SetView(ViewKind.History); };
        btnTopStats.Click += delegate { HidePlayer(); backView = ViewKind.Home; SetView(ViewKind.Stats); };
        btnTopTogether.Click += delegate { HidePlayer(); backView = ViewKind.Home; SetView(ViewKind.ListenTogether); };
        btnTopAccount.Click += delegate { OpenAccountDialog(); };
        btnTopAdd.Click += delegate { if (equalizerView != null) equalizerView.ImportProfileInteractive(); };

        lblView = new Label();
        lblView.Font = Theme.BigTitle;
        lblView.ForeColor = Theme.Text;
        lblView.BackColor = Theme.Bg;
        Controls.Add(lblView);

        lblCount = new Label();
        lblCount.Font = Theme.Small;
        lblCount.ForeColor = Theme.Muted;
        lblCount.BackColor = Theme.Bg;
        Controls.Add(lblCount);

        search = new SearchBox();
        search.QueryChanged += delegate { if (view == ViewKind.Search) UpdateSuggestions(); else RefreshList(false); };
        search.Submitted += delegate
        {
            if (view != ViewKind.Search && view != ViewKind.Home) return;
            if (suggest.Visible && suggest.Selected >= 0) PickSuggestion(suggest.Items[suggest.Selected]);
            else { suggest.SetItems(null); DoOnlineSearch(search.Query); }
        };
        search.NavKey += delegate(Keys k)
        {
            if (!suggest.Visible) return;
            if (k == Keys.Down) suggest.Move(1);
            else if (k == Keys.Up) suggest.Move(-1);
            else suggest.SetItems(null);
        };
        Controls.Add(search);

        suggest = new SuggestPopup();
        suggest.Picked = PickSuggestion;
        Controls.Add(suggest);
        suggestTimer = new System.Windows.Forms.Timer();
        suggestTimer.Interval = 160;
        suggestTimer.Tick += delegate { suggestTimer.Stop(); FetchRemoteSuggestions(); };

        list = new TrackList();
        list.IsLiked = IsLiked;
        list.DownloadState = DlState;
        list.NearEnd = LoadMoreOnline;
        list.MoreClicked = delegate(int idx, Point pt) { OnRowContext(idx, pt); };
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
        list.DownloadClicked = delegate(int idx)
        {
            if (idx < 0 || idx >= list.Rows.Count || list.Rows[idx].IsHeader) return;
            Track dt = list.Rows[idx].T;
            int st = DlState(dt);
            if (st == 0) DownloadManual(dt);
            else if (st == 2) OnRowContext(idx, list.PointToClient(Cursor.Position));
        };
        list.HoverChanged = OnListHover;
        list.Activated = OnActivated;
        list.ContextRequested = OnRowContext;
        list.HeartClicked = delegate(int idx)
        {
            if (idx >= 0 && idx < list.Rows.Count && !list.Rows[idx].IsHeader) ToggleLike(list.Rows[idx].T);
        };
        list.BannerPlayClicked = delegate { PlayCurrentList(false); };
        list.BannerShuffleClicked = delegate { PlayCurrentList(true); };
        list.HeroBackClicked = delegate { SetView(backView); };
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
                OpenArtistPage(!string.IsNullOrEmpty(sc.Title) ? sc.Title : sc.Artist, realChId, avUrl, true);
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

        listenTogetherView = new ListenTogetherView();
        listenTogetherView.Visible = false;
        listenTogetherView.GetCurrentTrack = delegate { return cur; };
        listenTogetherView.GetCurrentPosition = delegate { return EngOk ? Convert.ToDouble(eng.controls.currentPosition) : 0; };
        listenTogetherView.GetIsPlaying = delegate { return expectPlaying; };
        listenTogetherView.SettingsChanged = delegate { SaveSettings(); };
        listenTogetherView.PlaySuggestedTrack = delegate(Track st)
        {
            if (st != null)
            {
                Track onlineT = GetOnline(st.VideoId, st.Title, st.Artist, st.Dur, "");
                StartQueue(new List<Track> { onlineT }, 0, false);
            }
        };
        Controls.Add(listenTogetherView);

        settingsView = new SettingsView();
        settingsView.Visible = false;
        Controls.Add(settingsView);

        equalizerView = new EqualizerView();
        equalizerView.Visible = false;
        equalizerView.OnEqChanged = delegate
        {
            if (mpvEngine != null) mpvEngine.RefreshDsp();
            if (playerView != null && playerView.Visible) playerView.Invalidate();
            SaveSettings();
        };
        Controls.Add(equalizerView);

        accountDialog = new AccountDialogOverlay();
        accountDialog.GetMoreContent = delegate { return recsEnabled; };
        accountDialog.OnMoreContentChanged = delegate(bool v)
        {
            recsEnabled = v;
            Taste.Enabled = v;
            if (!v) recTracks = new List<Track>();
            SaveSettings();
        };
        accountDialog.OnAutoDetectChanged = delegate(bool v)
        {
            BrowserSessionService.AutoDetectEnabled = v;
            SaveSettings();
            BrowserSessionService.DetectAsync(delegate
            {
                try { BeginInvoke(new Action(OnBrowserSessionChanged)); } catch { }
            });
        };
        accountDialog.OnLoginClicked = delegate { BeginAutomaticAccountSignIn(BrowserSessionService.IsAuthenticated); };
        accountDialog.OnImportCookiesClicked = delegate { ImportAccountCookiesInteractive(); };
        accountDialog.OnSignOutClicked = delegate
        {
            BrowserSessionService.AutoDetectEnabled = false;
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
                MessageBox.Show(this, err, "Switch Account", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
        accountDialog.OnClosed = delegate
        {
            if (btnTopAccount != null) { btnTopAccount.Active = view == ViewKind.Settings; btnTopAccount.Invalidate(); }
        };
        Controls.Add(accountDialog);

        btnBack = new IconBtn(IK.Back);
        btnBack.Backdrop = Theme.Bg;
        btnBack.Pad = 0.22f;
        btnBack.Visible = false;
        btnBack.Click += delegate
        {
            if (view == ViewKind.Settings && settingsSub != SettingsSub.Root)
                OpenSettingsSub(SettingsSub.Root);
            else if (view == ViewKind.Album)
                SetView(albumParentView);
            else if (view == ViewKind.ArtistItems)
                SetView(ViewKind.Artist);
            else
                SetView(backView);
        };
        Controls.Add(btnBack);

        // Metrolist 1:1 Floating NewMiniPlayer Pill (MiniPlayer.kt: Artwork on left, [Person] and [Heart] outlined circles on right)
        bar = new Surface();
        bar.BackColor = Theme.Bg;
        bar.Cursor = Cursors.Hand;
        bar.Paint += BarPaint;
        bar.MouseMove += delegate { bar.Invalidate(); };
        bar.MouseLeave += delegate { bar.Invalidate(); };
        bar.MouseDown += delegate(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && cur != null)
            {
                if (e.X < 62) TogglePlay();
                else if (e.X >= bar.Width - 88 && e.X < bar.Width - 46) OpenArtist(cur);
                else if (e.X >= bar.Width - 46) ToggleLike(cur);
                else ShowPlayer();
            }
        };
        Controls.Add(bar);

        seek = new SeekBar();
        seek.AllowSquiggly = true;
        seek.Dragged = delegate(double v)
        {
            int dur = DurationNow();
            timeCur = Util.Fmt((int)(v * dur));
            bar.Invalidate();
        };
        seek.Committed = delegate(double v)
        {
            int dur = DurationNow();
            if (dur > 0) SeekTo(v * dur);
        };
        bar.Controls.Add(seek);

        playerView = new PlayerView();
        playerView.Visible = false;
        playerView.CloseRequested = HidePlayer;
        playerView.SeekRequested = SeekTo;
        playerView.ProgressCommitted = delegate(double v)
        {
            int dur = DurationNow();
            if (dur > 0) SeekTo(v * dur);
        };
        playerView.ArtistRequested = delegate { HidePlayer(); if (cur != null) OpenArtist(cur); };
        playerView.SpecificArtistRequested = delegate(string name, string bid) { HidePlayer(); if (!string.IsNullOrEmpty(name)) OpenArtistPage(name, bid ?? "", null, true); };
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
            if (cur == null) return;
            ContextMenuStrip m = NewMenu();
            m.Items.Add(IsLiked(cur) ? "Remove from Liked Songs" : "Add to Liked Songs", null, delegate { ToggleLike(cur); });
            if (!string.IsNullOrEmpty(cur.Artist))
                AddArtistMenuItems(m, cur, delegate { HidePlayer(); });
            if (cur.IsOnline)
            {
                m.Items.Add("Start Radio", null, delegate { StartRadioForTrack(cur); });
                int ds = DlState(cur);
                if (ds == 0) m.Items.Add("Download for Offline", null, delegate { DownloadManual(cur); });
                else if (ds == 2) m.Items.Add("Remove Offline Download", null, delegate { RemoveDownload(cur); });
                m.Items.Add("Copy YouTube Music Link", null, delegate
                {
                    try { Clipboard.SetText("https://music.youtube.com/watch?v=" + cur.VideoId); } catch { }
                });
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Equalizer & Audio Effects...", null, delegate { OpenEqualizerDialog(); });
            m.Items.Add("Tempo & Pitch...", null, delegate { OpenTempoPitchDialog(); });
            m.Items.Add("Sleep Timer...", null, delegate { OpenSleepTimerDialog(); });
            m.Show(screenPt);
        };
        playerView.VolumeChanged = delegate(int v) { SetVolume(v); };
        playerView.MuteRequested = ToggleMute;
        playerView.EqRequested = delegate
        {
            HidePlayer();
            backView = view;
            SetView(ViewKind.Equalizer);
        };
        playerView.SystemEqRequested = OpenEqualizerDialog;
        playerView.SpeedPitchRequested = OpenTempoPitchDialog;
        playerView.SleepTimerRequested = OpenSleepTimerDialog;
        playerView.SleepTimerCommitted = delegate(int mins, bool endOfTrack)
        {
            sleepStopAtTrackEnd = endOfTrack;
            sleepTimerUntil = mins > 0 ? DateTime.Now.AddMinutes(mins) : DateTime.MinValue;
            UpdateSleepTimerLabel();
        };
        playerView.TempoPitchChanged = delegate
        {
            if (mpvEngine != null) mpvEngine.RefreshDsp();
            if (playerView != null && playerView.Visible) playerView.Invalidate();
            SaveSettings();
        };
        playerView.AddToPlaylistRequested = delegate
        {
            if (cur == null) return;
            ContextMenuStrip pm = NewMenu();
            foreach (Playlist pl in playlists)
            {
                Playlist targetPl = pl;
                pm.Items.Add("Add to \"" + targetPl.Name + "\"", null, delegate
                {
                    if (!targetPl.Paths.Contains(cur.Src, StringComparer.OrdinalIgnoreCase))
                    {
                        targetPl.Paths.Add(cur.Src);
                        SavePlaylists();
                    }
                });
            }
            pm.Items.Add("New playlist...", null, delegate
            {
                Playlist np = new Playlist { Name = "Playlist " + (playlists.Count + 1) };
                np.Paths.Add(cur.Src);
                playlists.Add(np);
                SavePlaylists();
            });
            pm.Show(Cursor.Position);
        };
        playerView.PinSpeedDialRequested = delegate
        {
            if (cur == null) return;
            if (!pinnedSpeedDial.Remove(cur.Src)) pinnedSpeedDial.Add(cur.Src);
            playerView.IsPinnedSpeedDial = pinnedSpeedDial.Contains(cur.Src);
            playerView.Invalidate();
            if (view == ViewKind.Home) RefreshList(true);
        };
        playerView.DownloadRequested = delegate
        {
            if (cur == null || !cur.IsOnline) return;
            int ds = DlState(cur);
            if (ds == 0) DownloadManual(cur);
            else if (ds == 2) RemoveDownload(cur);
            playerView.DlState = DlState(cur);
            playerView.Invalidate();
        };
        playerView.ListenTogetherRequested = delegate
        {
            HidePlayer();
            backView = view;
            SetView(ViewKind.ListenTogether);
        };
        playerView.RadioRequested = delegate { if (cur != null) StartRadioForTrack(cur); };
        playerView.TranslateToggled = ToggleTranslateLyrics;
        Controls.Add(playerView);

        // Full-screen Queue Sheet matching video (00:12 - 00:15, 00:20 - 00:22)
        queueSidebar = new Surface();
        queueSidebar.BackColor = Theme.Bg;
        queueSidebar.Visible = false;
        queueSidebar.Paint += delegate(object s, PaintEventArgs pe)
        {
            using (Pen p = new Pen(Color.FromArgb(30, 255, 255, 255), 1f))
            {
                pe.Graphics.DrawLine(p, 16, 62, queueSidebar.Width - 16, 62);
            }
        };

        lblQueueTitle = new Label();
        lblQueueTitle.Text = "Queue";
        lblQueueTitle.Font = new Font("Segoe UI Semibold", 11.5f, FontStyle.Bold);
        lblQueueTitle.ForeColor = Theme.Text;
        lblQueueTitle.BackColor = Theme.Bg;
        lblQueueTitle.AutoEllipsis = true;
        lblQueueTitle.SetBounds(16, 16, 175, 24);
        queueSidebar.Controls.Add(lblQueueTitle);

        lblQueueCount = new Label();
        lblQueueCount.Text = "0 songs";
        lblQueueCount.Font = Theme.Small;
        lblQueueCount.ForeColor = Theme.Muted;
        lblQueueCount.BackColor = Theme.Bg;
        lblQueueCount.TextAlign = ContentAlignment.MiddleRight;
        lblQueueCount.SetBounds(195, 14, 110, 18);
        queueSidebar.Controls.Add(lblQueueCount);

        lblQueueDuration = new Label();
        lblQueueDuration.Text = "0:00";
        lblQueueDuration.Font = Theme.Small;
        lblQueueDuration.ForeColor = Theme.Muted;
        lblQueueDuration.BackColor = Theme.Bg;
        lblQueueDuration.TextAlign = ContentAlignment.MiddleRight;
        lblQueueDuration.SetBounds(195, 32, 110, 18);
        queueSidebar.Controls.Add(lblQueueDuration);

        btnCloseQueue = new IconBtn(IK.Close);
        btnCloseQueue.Pad = 0.24f;
        btnCloseQueue.Click += delegate { ToggleQueueSidebar(); };
        tips.SetToolTip(btnCloseQueue, "Close queue");
        queueSidebar.Controls.Add(btnCloseQueue);

        btnClearQueue = new FlatBtn(); btnClearQueue.Text = "Clear";
        btnClearQueue.Visible = false;
        btnClearQueue.Click += delegate { queue.Clear(); baseQueue.Clear(); qIndex = -1; RefreshQueueSidebar(); };
        tips.SetToolTip(btnClearQueue, "Clear queue");
        queueSidebar.Controls.Add(btnClearQueue);

        queueList = new TrackList();
        queueList.QueueMode = true;
        queueList.IsLiked = IsLiked;
        queueList.DownloadState = DlState;
        queueList.HeartClicked = delegate(int idx)
        {
            if (idx >= 0 && idx < queue.Count)
            {
                ToggleLike(queue[idx]);
                queueList.Invalidate();
            }
        };
        queueList.ArtistClicked = delegate(int idx)
        {
            if (idx >= 0 && idx < queue.Count)
            {
                Track t = queue[idx];
                if (!string.IsNullOrEmpty(t.Artist)) OpenArtist(t);
            }
        };
        queueList.SpecificArtistClicked = delegate(string name, string bid)
        {
            if (!string.IsNullOrEmpty(name)) OpenArtistPage(name, bid ?? "", null, true);
        };
        queueList.Activated = delegate(int idx)
        {
            if (idx >= 0 && idx < queue.Count)
            {
                qIndex = idx;
                PlayIndex(qIndex);
            }
        };
        queueList.MoreClicked = delegate(int idx, Point pt)
        {
            if (idx >= 0 && idx < queue.Count)
            {
                ContextMenuStrip qm = NewMenu();
                int targetIdx = idx;
                qm.Items.Add("Play now", null, delegate { qIndex = targetIdx; PlayIndex(qIndex); });
                Track qt = queue[targetIdx];
                if (qt != null && qt.IsOnline)
                {
                    qm.Items.Add("Start Radio", null, delegate { StartRadioForTrack(qt); });
                    int ds = DlState(qt);
                    if (ds == 0) qm.Items.Add("Download", null, delegate { DownloadManual(qt); });
                    else if (ds == 2) qm.Items.Add("Remove download", null, delegate { RemoveDownload(qt); });
                }
                qm.Items.Add("Remove from queue", null, delegate { RemoveFromQueue(targetIdx); RefreshQueueSidebar(); });
                qm.Items.Add(new ToolStripSeparator());
                qm.Items.Add("Clear queue", null, delegate { queue.Clear(); baseQueue.Clear(); qIndex = -1; RefreshQueueSidebar(); });
                qm.Show(queueList, pt);
            }
        };
        queueList.ContextRequested = queueList.MoreClicked;
        queueSidebar.Controls.Add(queueList);
        Controls.Add(queueSidebar);
        queueSidebar.BringToFront();
        playerView.BringToFront();
    }

    void OpenEqualizerDialog()
    {
        AudioDialogs.ShowEqualizer(this, delegate
        {
            if (mpvEngine != null) mpvEngine.RefreshDsp();
            if (playerView != null && playerView.Visible) playerView.Invalidate();
            SaveSettings();
        });
    }

    void OpenTempoPitchDialog()
    {
        AudioDialogs.ShowTempoPitch(this, delegate
        {
            if (mpvEngine != null) mpvEngine.RefreshDsp();
            if (playerView != null && playerView.Visible) playerView.Invalidate();
            SaveSettings();
        });
    }

    void OpenSleepTimerDialog()
    {
        AudioDialogs.ShowSleepTimer(this, delegate(int mins, bool endOfTrack)
        {
            sleepStopAtTrackEnd = endOfTrack;
            sleepTimerUntil = mins > 0 ? DateTime.Now.AddMinutes(mins) : DateTime.MinValue;
            UpdateSleepTimerLabel();
        });
    }

    void UpdateSleepTimerLabel()
    {
        if (playerView == null) return;
        if (sleepStopAtTrackEnd) playerView.SleepTimerLabel = "End of Song";
        else if (sleepTimerUntil > DateTime.Now)
        {
            int rem = (int)Math.Ceiling((sleepTimerUntil - DateTime.Now).TotalMinutes);
            playerView.SleepTimerLabel = rem + "m left";
        }
        else playerView.SleepTimerLabel = "";
        if (playerView.Visible) playerView.Invalidate();
    }

    void ToggleTranslateLyrics()
    {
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
                    if (cur != t) StartQueue(radioTracks, 0, false);
                    else
                    {
                        for (int i = 1; i < radioTracks.Count; i++) Enqueue(radioTracks[i]);
                    }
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
        tray.Text = "Metrolist";
        tray.Visible = true;
        tray.DoubleClick += delegate { ShowMain(); };

        ContextMenuStrip m = NewMenu();
        m.Items.Add("Open Metrolist", null, delegate { ShowMain(); });
        trayPlay = new ToolStripMenuItem("Play / Pause");
        trayPlay.Click += delegate { TogglePlay(); };
        m.Items.Add(trayPlay);
        m.Items.Add("Next", null, delegate { Advance(false); });
        m.Items.Add("Previous", null, delegate { Prev(); });
        m.Items.Add(new ToolStripSeparator());
        trayIslandLock = new ToolStripMenuItem(dynamicIslandMouseLock ? "Unlock Dynamic Island Mouse" : "Lock Dynamic Island Mouse");
        trayIslandLock.Click += delegate
        {
            dynamicIslandMouseLock = !dynamicIslandMouseLock;
            SyncDynamicIsland();
            SaveSettings();
        };
        m.Items.Add(trayIslandLock);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Exit", null, delegate { exiting = true; Close(); });
        tray.ContextMenuStrip = m;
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
        };
        island.OnToggleMouseLock = delegate(bool locked)
        {
            dynamicIslandMouseLock = locked;
            SyncDynamicIsland();
            SaveSettings();
        };
        island.OnSetVolume = delegate(int v) { SetVolume(v); SyncDynamicIsland(); };
        island.OnToggleMute = delegate { ToggleMute(); SyncDynamicIsland(); };
        island.OnSeekFraction = delegate(double f)
        {
            if (cur != null && cur.Dur > 0) SeekTo(f * cur.Dur);
        };
        island.OnSeekSeconds = delegate(double sec) { SeekTo(sec); };
        island.OnRestoreApp = delegate { islandDismissed = false; ShowMain(); };
        island.OnDismiss = delegate { islandDismissed = true; SyncDynamicIsland(); };
    }

    void ShowMain()
    {
        islandDismissed = false;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        SyncDynamicIsland();
    }
}
