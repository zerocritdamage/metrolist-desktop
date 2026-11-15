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
    //  Metrolist 1:1 Views (HomeScreen, SearchScreen, ListenTogetherScreen,
    //  LibraryMixScreen, HistoryScreen, StatsScreen, ArtistScreen)
    // ===============================================================
    void SetView(ViewKind v)
    {
        bool changedView = v != view;
        if (suggest != null) { suggestTimer.Stop(); suggest.SetItems(null); }
        if (view == ViewKind.Search) onlineQuery = search.Query;
        view = v;
        search.Hint = v == ViewKind.Search ? "Search YouTube Music..." : "Filter...";
        search.SetQueryQuiet(v == ViewKind.Search ? onlineQuery : "");
        UpdateNav();

        bool st = v == ViewKind.Settings;
        bool isLt = v == ViewKind.ListenTogether;
        bool isEq = v == ViewKind.Equalizer;

        settingsView.Visible = st;
        if (listenTogetherView != null) listenTogetherView.Visible = isLt;
        if (equalizerView != null) equalizerView.Visible = isEq;
        list.Visible = !st && !isLt && !isEq;

        LayoutAll();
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
        else if (isEq)
        {
            if (equalizerView != null)
            {
                if (changedView) equalizerView.AnimateEnter();
                equalizerView.Invalidate();
            }
        }
        else
        {
            if (v == ViewKind.Explore && !exploreLoaded && !exploreLoading) LoadExplorePage();
            if (v == ViewKind.Home && !liveHomeLoaded && !liveHomeLoading) LoadLiveHomePage(ActiveHomeChipParams());
            RefreshList(false);
            if (v == ViewKind.Home) RefreshRecs(Taste.Dirty);
            if (changedView) list.AnimateEnter();
        }
    }

    void LoadLiveHomePage(string chipParams)
    {
        if (liveHomeLoading) return;
        liveHomeLoading = true;
        RefreshList(true);

        MetrolistBrowse.FetchHome(chipParams, delegate(List<HomeChip> chips, List<HomeSectionData> sections)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    liveHomeLoading = false;
                    liveHomeLoaded = true;
                    if (chips != null && chips.Count > 0 && string.IsNullOrEmpty(chipParams))
                        liveHomeChips = chips;
                    if (sections != null && sections.Count > 0)
                        liveHomeSections = sections;
                    if (view == ViewKind.Home) RefreshList(true);
                }));
            }
            catch { }
        });

        if (liveMoodsAndGenres.Count == 0)
        {
            MetrolistBrowse.FetchMoodsAndGenres(delegate(List<MoodAndGenreItem> moods)
            {
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (moods != null && moods.Count > 0)
                            liveMoodsAndGenres = moods;
                        if (view == ViewKind.Home) RefreshList(true);
                    }));
                }
                catch { }
            });
        }
    }

    void LoadExplorePage()
    {
        if (exploreLoading) return;
        exploreLoading = true;
        RefreshList(true);
        MetrolistBrowse.FetchExploreAndCharts(delegate(List<OnlineItem> chartItems, List<DiscographyItem> albums)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    exploreLoading = false;
                    exploreLoaded = true;
                    List<Track> trs = new List<Track>();
                    foreach (OnlineItem it in chartItems)
                        trs.Add(GetOnline(it.Id, it.Title, it.Uploader, it.Dur, it.ChannelId));
                    exploreCharts = trs;
                    exploreNewAlbums = albums ?? new List<DiscographyItem>();
                    if (view == ViewKind.Explore) RefreshList(true);
                }));
            }
            catch { }
        });
    }

    void LoadHomeMood(int chipIdx)
    {
        if (homeMoodChip == chipIdx) homeMoodChip = -1;
        else homeMoodChip = chipIdx;

        if (homeMoodChip < 0)
        {
            moodTracks.Clear();
            moodLoading = false;
            LoadLiveHomePage(null);
            RefreshList(false);
            return;
        }

        // Check if we have a live YouTube Home chip param from FEmusic_home
        string mood = homeMoodChip < MetrolistBrowse.MoodChips.Length ? MetrolistBrowse.MoodChips[homeMoodChip] : "Music";
        string liveParam = null;
        if (liveHomeChips != null)
        {
            foreach (HomeChip hc in liveHomeChips)
            {
                if (string.Equals(hc.Title, mood, StringComparison.OrdinalIgnoreCase))
                {
                    liveParam = hc.Params;
                    break;
                }
            }
        }
        if (!string.IsNullOrEmpty(liveParam))
        {
            LoadLiveHomePage(liveParam);
        }

        moodLoading = true;
        moodTracks.Clear();
        RefreshList(false);
        YtDlp.SearchAll(mood + " music mix", 25, delegate(List<OnlineItem> items, List<ChannelItem> chans, string err, string token)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    moodLoading = false;
                    List<Track> res = new List<Track>();
                    foreach (OnlineItem it in items)
                        res.Add(GetOnline(it.Id, it.Title, it.Uploader, it.Dur, it.ChannelId));
                    moodTracks = res;
                    if (view == ViewKind.Home) RefreshList(false);
                }));
            }
            catch { }
        });
    }

    void OnRemoteListenTogetherPlayback(string act, string videoId, string title, string artist, int durSec, double posSec, bool isPlaying)
    {
        try
        {
            BeginInvoke(new Action(delegate
            {
                if (string.IsNullOrEmpty(videoId)) return;
                Track t = GetOnline(videoId, string.IsNullOrEmpty(title) ? videoId : title, string.IsNullOrEmpty(artist) ? "Listen Together" : artist, durSec, "");
                if (cur == null || cur.VideoId != videoId)
                {
                    StartQueue(new List<Track> { t }, 0, false);
                }
                if (Math.Abs(posSec - (EngOk ? Convert.ToDouble(eng.controls.currentPosition) : 0)) > 3.0)
                {
                    SeekTo(posSec);
                }
                if (isPlaying && !expectPlaying) TogglePlay();
                else if (!isPlaying && expectPlaying) TogglePlay();
            }));
        }
        catch { }
    }

    bool queueAnimating;

    void ToggleQueueSidebar()
    {
        queueOpen = !queueOpen;
        RefreshQueueSidebar();
        int H = ClientSize.Height, W = ClientSize.Width;
        if (queueSidebar == null) { LayoutAll(); return; }
        queueAnimating = true;
        if (queueOpen)
        {
            int startTop = queueSidebar.Visible ? queueSidebar.Top : H;
            queueSidebar.SetBounds(0, startTop, W, H);
            queueSidebar.Visible = true;
            queueSidebar.BringToFront();
            LayoutAll();
            Anim.Run("queue", startTop, 0f, 260, Anim.OutQuart,
                delegate(float v) { if (queueSidebar != null && !queueSidebar.IsDisposed) queueSidebar.Top = (int)Math.Round(v); },
                delegate { queueAnimating = false; });
        }
        else
        {
            Anim.Run("queue", queueSidebar.Top, (float)H, 210, Anim.InOut,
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

    void RefreshQueueSidebar()
    {
        if (queueList == null) return;
        if (lblQueueTitle != null) lblQueueTitle.Text = cur != null && !string.IsNullOrEmpty(cur.Title) ? cur.Title : "Queue";
        if (lblQueueCount != null) lblQueueCount.Text = queue.Count + (queue.Count == 1 ? " song" : " songs");
        int totalDur = 0;
        for (int i = 0; i < queue.Count; i++) if (queue[i] != null && queue[i].Dur > 0) totalDur += queue[i].Dur;
        if (lblQueueDuration != null) lblQueueDuration.Text = Util.Fmt(totalDur);

        if (!queueOpen) return;
        queueList.Current = cur;
        queueList.Playing = expectPlaying;
        List<Row> rows = new List<Row>();
        for (int i = 0; i < queue.Count; i++)
        {
            Row r = new Row { T = queue[i], Tag = i };
            rows.Add(r);
        }
        queueList.EmptyText = "The queue is empty.";
        queueList.SetRows(rows, true);
    }

    void UpdateNav()
    {
        ViewKind hl = (view == ViewKind.Artist || view == ViewKind.ArtistItems || view == ViewKind.Album || view == ViewKind.History || view == ViewKind.Stats ||
                       view == ViewKind.Explore || view == ViewKind.Settings ||
                       view == ViewKind.Equalizer || view == ViewKind.ListenTogether) ? backView : view;

        if (railHome != null) { railHome.Selected = hl == ViewKind.Home; railHome.Invalidate(); }
        if (railSearch != null) { railSearch.Selected = hl == ViewKind.Search || view == ViewKind.Search; railSearch.Invalidate(); }
        if (railLibrary != null) { railLibrary.Selected = hl == ViewKind.Playlists || view == ViewKind.Playlists || view == ViewKind.Offline; railLibrary.Invalidate(); }

        if (btnTopHistory != null) { btnTopHistory.Active = view == ViewKind.History; btnTopHistory.Invalidate(); }
        if (btnTopStats != null) { btnTopStats.Active = view == ViewKind.Stats; btnTopStats.Invalidate(); }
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
            case ViewKind.Stats: title = "Stats"; break;
            case ViewKind.History: title = "History"; break;
            case ViewKind.Offline: title = "Offline Music"; break;
            case ViewKind.Settings: title = SettingsSubTitle(settingsSub); break;
            case ViewKind.Equalizer: title = "Equalizer"; break;
            case ViewKind.Artist: title = ""; break;
            case ViewKind.ArtistItems: title = artistItemsTitle; break;
            case ViewKind.Album: title = albumTitle; break;
        }
        if (lblView != null && lblView.Text != title) lblView.Text = title;
    }

    void GoHome()
    {
        bool alreadyHome = (view == ViewKind.Home && !playerWanted);
        HidePlayer();
        backView = ViewKind.Home;
        if (alreadyHome)
        {
            RefreshHomeFeed(true);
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
        StartQueue(all, 0, shuffleNow);
    }

    Track ResolveTrackByKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        Track t;
        if (onlineAll.TryGetValue(key, out t) && t != null) return t;
        if (byPath.TryGetValue(key, out t) && t != null) return t;
        return null;
    }

    static string FormatStatDuration(long sec)
    {
        if (sec < 0) sec = 0;
        long m = sec / 60;
        long s = sec % 60;
        return m + ":" + s.ToString("00");
    }

    ShelfCard BuildPeriodPlaylistCard(string title, long sinceTs, Func<Track, bool> match)
    {
        int unused;
        List<Taste.StatEntry> entries = Taste.SongStats(sinceTs, 30, out unused);
        List<Track> tracks = new List<Track>();
        List<string> imgs = new List<string>();
        foreach (Taste.StatEntry se in entries)
        {
            Track t = ResolveTrackByKey(se.Key);
            if (t != null && match(t))
            {
                tracks.Add(t);
                if (imgs.Count < 4 && !string.IsNullOrEmpty(t.Src) && !imgs.Contains(t.Src))
                    imgs.Add(t.Src);
            }
        }
        if (tracks.Count == 0) return null;
        ShelfCard sc = new ShelfCard();
        sc.Title = title;
        sc.Sub = tracks.Count + (tracks.Count == 1 ? " song" : " songs");
        sc.BrowseId = "STATS_" + title.Replace(" ", "_").ToUpperInvariant();
        sc.ImgKey = imgs[0];
        sc.CollageImgKeys = imgs.Count >= 2 ? imgs.ToArray() : null;
        sc.Tracks.AddRange(tracks);
        return sc;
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
        if (view == ViewKind.Equalizer) { if (equalizerView != null) equalizerView.Invalidate(); UpdateNav(); return; }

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
                {
                    // 1. Metrolist ChipsRow (screenshot_1.png: Energize, Workout, Relax, Feel good, ...)
                    Row chipRow = new Row();
                    chipRow.IsChipRow = true;
                    chipRow.Chips = MetrolistBrowse.MoodChips;
                    chipRow.SelectedChip = homeMoodChip;
                    chipRow.ChipClicked = delegate(int cIdx) { LoadHomeMood(cIdx); };
                    rows.Add(chipRow);

                    if (homeMoodChip >= 0 && moodTracks.Count > 0)
                    {
                        string moodName = MetrolistBrowse.MoodChips[homeMoodChip];
                        rows.Add(new Row { Head = moodName + " Mix" });
                        foreach (Track mt in moodTracks) rows.Add(new Row { T = mt });
                    }

                    bool useAccountTaste = BrowserSessionService.IsAuthenticated;
                    bool hasPersonalTaste = Taste.HasData || history.Count > 0 || historyEntries.Count > 0 ||
                                            pinnedSpeedDial.Count > 0 || library.Count > 0 || likedSet.Count > 0;

                    if (!useAccountTaste && !hasPersonalTaste && homeMoodChip < 0)
                    {
                        rows.Add(new Row
                        {
                            Head = "Build your music taste",
                            Sub = "Search and play songs you like to unlock Keep listening, Speed dial, and picks."
                        });
                        rows.Add(new Row
                        {
                            IsButton = true,
                            Head = "Search music",
                            ActionClicked = delegate { SetView(ViewKind.Search); search.Focus(); }
                        });
                    }

                    // Local taste sections are ONLY used as fallback when no browser Google/YouTube account is detected AND user has real listening/library history
                    if (!useAccountTaste && hasPersonalTaste)
                    {
                    // Collect SpeedDial, KeepListening & QuickPicks candidates from pinned items, history, recommendations, and live home
                    List<Track> speedCandidates = new List<Track>();
                    HashSet<string> seenSpeed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string pSrc in pinnedSpeedDial)
                    {
                        Track pt;
                        if ((onlineAll.TryGetValue(pSrc, out pt) || byPath.TryGetValue(pSrc, out pt)) && seenSpeed.Add(pt.Src))
                            speedCandidates.Add(pt);
                    }
                    foreach (string key in history)
                    {
                        Track ht;
                        if ((onlineAll.TryGetValue(key, out ht) || byPath.TryGetValue(key, out ht)) && seenSpeed.Add(ht.Src))
                            speedCandidates.Add(ht);
                    }
                    foreach (Track rt in recTracks)
                        if (seenSpeed.Add(rt.Src)) speedCandidates.Add(rt);
                    foreach (HomeSectionData sec in liveHomeSections)
                    {
                        foreach (OnlineItem oi in sec.Songs)
                        {
                            Track lt = GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId);
                            if (seenSpeed.Add(lt.Src)) speedCandidates.Add(lt);
                        }
                    }

                    // 2. Keep listening Horizontal LazyRow Carousel FIRST (00:00 in video: circular artist cards with "11 songs", "1 song", "12 songs")
                    List<Track> allArtistPool = speedCandidates.Concat(library).ToList();
                    List<string> topArtists = CollectHomeArtistNames(speedCandidates, 4);
                    if (speedCandidates.Count > 0 || topArtists.Count > 0)
                    {
                        List<ShelfCard> keepCards = new List<ShelfCard>();
                        foreach (string aName in topArtists.Take(4))
                        {
                            int songCnt;
                            Track firstByArtist = FindArtistTrack(allArtistPool, aName, out songCnt);
                            string chHint = (firstByArtist != null && !string.IsNullOrEmpty(firstByArtist.ChannelId) && firstByArtist.ChannelId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
                                ? firstByArtist.ChannelId : "UC_ARTIST";
                            ShelfCard ac = new ShelfCard
                            {
                                Title = aName,
                                Sub = Math.Max(1, songCnt) + (Math.Max(1, songCnt) == 1 ? " song" : " songs"),
                                Artist = aName,
                                BrowseId = chHint,
                                IsCircle = true,
                                Tracks = allArtistPool.Where(x => TrackMatchesArtist(x, aName)).ToList()
                            };
                            PopulateArtistCardAvatar(ac, aName, chHint);
                            keepCards.Add(ac);
                        }
                        foreach (Track kt in speedCandidates.Take(6))
                        {
                            if (keepCards.Count >= 9) break;
                            keepCards.Add(new ShelfCard
                            {
                                Title = kt.Title,
                                Sub = kt.ArtistShown,
                                Artist = kt.ArtistShown,
                                ImgKey = kt.Src,
                                Tracks = new List<Track> { kt }
                            });
                        }
                        if (keepCards.Count > 0)
                        {
                            rows.Add(new Row { Head = "Keep listening" });
                            rows.Add(new Row { IsCardShelf = true, Cards = keepCards });
                        }
                    }

                    // 3. Speed Dial 3x3 HorizontalPager Grid (00:00 in video: top-row circular artists "Artist >" + square song tiles + light-blue Shuffle square)
                    if (speedCandidates.Count > 0)
                    {
                        rows.Add(new Row { Head = "Speed dial" });
                        Row sdRow = new Row();
                        sdRow.IsSpeedDial = true;

                        List<ShelfCard> sdArtists = new List<ShelfCard>();
                        List<string> topSdArtists = CollectHomeArtistNames(speedCandidates, 3);
                        foreach (string aName in topSdArtists.Take(3))
                        {
                            int unusedCnt;
                            Track firstByArtist = FindArtistTrack(allArtistPool, aName, out unusedCnt);
                            string chHint = (firstByArtist != null && !string.IsNullOrEmpty(firstByArtist.ChannelId))
                                ? firstByArtist.ChannelId : "UC_ARTIST";
                            ShelfCard sdCard = new ShelfCard
                            {
                                Title = aName,
                                Artist = aName,
                                BrowseId = chHint,
                                IsCircle = true
                            };
                            PopulateArtistCardAvatar(sdCard, aName, chHint);
                            sdArtists.Add(sdCard);
                        }
                        sdRow.SpeedDialArtists = sdArtists;
                        sdRow.SpeedDialArtistClicked = delegate(ShelfCard sc)
                        {
                            if (sc != null)
                                OpenArtistPage(sc.Title, sc.BrowseId != "UC_ARTIST" ? sc.BrowseId : "", null, true);
                        };

                        sdRow.SpeedDialTracks = speedCandidates.Take(22).ToList();
                        sdRow.SpeedDialClicked = delegate(Track st)
                        {
                            if (st != null) StartQueue(speedCandidates, Math.Max(0, speedCandidates.IndexOf(st)), false);
                        };
                        sdRow.RandomizeClicked = delegate
                        {
                            if (speedCandidates.Count > 0)
                                StartQueue(speedCandidates, rnd.Next(speedCandidates.Count), true);
                        };
                        rows.Add(sdRow);
                    }

                    // 4. Quick picks 4-Row Horizontal Grid Section ("Quick picks" + Outlined "Play all" pill)
                    List<Track> qpPool = new List<Track>();
                    HashSet<string> qpSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (Track rt in lastPlayedRelatedSongs)
                        if (rt != null && qpSeen.Add(rt.Src)) qpPool.Add(rt);
                    foreach (Track ct in speedCandidates)
                        if (ct != null && qpSeen.Add(ct.Src)) qpPool.Add(ct);
                    if (qpPool.Count > 0)
                    {
                        List<Track> qpTracks = qpPool.Take(16).ToList();
                        rows.Add(new Row
                        {
                            Head = "Quick picks",
                            PlayAllClicked = delegate { StartQueue(qpTracks, 0, false); }
                        });
                        Row qpRow = new Row();
                        qpRow.IsQuickPicksGrid = true;
                        qpRow.QuickPickTracks = qpTracks;
                        qpRow.QuickPickClicked = delegate(Track qt)
                        {
                            if (qt != null) StartQueue(qpTracks, Math.Max(0, qpTracks.IndexOf(qt)), false);
                        };
                        qpRow.QuickPickMoreClicked = delegate(Track qt, Point screenPt)
                        {
                            if (qt == null) return;
                            ContextMenuStrip m = NewMenu();
                            m.Items.Add("Play now", null, delegate { StartQueue(qpTracks, Math.Max(0, qpTracks.IndexOf(qt)), false); });
                            m.Items.Add("Play next", null, delegate { PlayNext(qt); });
                            m.Items.Add("Add to queue", null, delegate { Enqueue(qt); });
                            m.Items.Add(IsLiked(qt) ? "Remove from Liked Songs" : "Add to Liked Songs", null, delegate { ToggleLike(qt); });
                            if (!string.IsNullOrEmpty(qt.Artist))
                                AddArtistMenuItems(m, qt);
                            if (qt.IsOnline)
                                m.Items.Add("Start Radio", null, delegate { StartRadioForTrack(qt); });
                            m.Show(screenPt);
                        };
                        rows.Add(qpRow);
                    }

                    // 4b. "From the community" Playlists Carousel (HomeScreen.kt lines 1873-1907 & HomeViewModel.kt#getCommunityPlaylists)
                    if (homeCommunityPlaylists.Count > 0)
                    {
                        rows.Add(new Row { Head = "From the community" });
                        List<ShelfCard> commCards = new List<ShelfCard>();
                        foreach (DiscographyItem cp in homeCommunityPlaylists)
                        {
                            commCards.Add(new ShelfCard
                            {
                                Title = cp.Title,
                                Sub = string.IsNullOrEmpty(cp.Artist) ? "Community playlist" : cp.Artist,
                                Artist = cp.Artist,
                                BrowseId = cp.BrowseId,
                                ImgKey = !string.IsNullOrEmpty(cp.ThumbUrl) ? ("url:" + cp.ThumbUrl) : null
                            });
                        }
                        rows.Add(new Row { IsCardShelf = true, Cards = commCards });
                    }

                    // 5. Your Daily Discover Multi-Browse Carousel (HomeScreen.kt lines 506-643 & 1933-1980)
                    List<DailyDiscoverItem> discoverCards = new List<DailyDiscoverItem>();
                    List<string> topArtSeed = Taste.ArtistNames(4);
                    string seedLabel = cur != null && !string.IsNullOrEmpty(cur.ArtistShown)
                        ? ("Because you played " + cur.ArtistShown)
                        : (topArtSeed.Count > 0 ? ("Because you listen to " + topArtSeed[0]) : "Based on your listening");
                    List<Track> ddPool = new List<Track>();
                    HashSet<string> ddSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (Track dt in lastPlayedRelatedSongs)
                        if (dt != null && ddSeen.Add(dt.Src)) ddPool.Add(dt);
                    foreach (Track dt in recTracks)
                        if (dt != null && ddSeen.Add(dt.Src)) ddPool.Add(dt);
                    foreach (Track dt in speedCandidates)
                        if (dt != null && ddSeen.Add(dt.Src)) ddPool.Add(dt);
                    foreach (Track dt in ddPool.Take(8))
                    {
                        discoverCards.Add(new DailyDiscoverItem
                        {
                            Song = dt,
                            SeedText = !string.IsNullOrEmpty(dt.Artist) ? ("Sounds like " + dt.ArtistShown) : seedLabel
                        });
                    }
                    if (discoverCards.Count > 0)
                    {
                        rows.Add(new Row
                        {
                            Head = "Your daily discover",
                            PlayAllClicked = delegate
                            {
                                List<Track> dList = discoverCards.Select(x => x.Song).Where(x => x != null).ToList();
                                if (dList.Count > 0) StartQueue(dList, 0, false);
                            }
                        });
                        Row ddRow = new Row();
                        ddRow.IsDailyDiscover = true;
                        ddRow.DiscoverItems = discoverCards;
                        ddRow.DiscoverClicked = delegate(Track dt)
                        {
                            if (dt != null)
                            {
                                List<Track> dList = discoverCards.Select(x => x.Song).Where(x => x != null).ToList();
                                StartQueue(dList, Math.Max(0, dList.IndexOf(dt)), false);
                            }
                        };
                        rows.Add(ddRow);
                    }

                    // 6. "Similar to [Artist]" Horizontal Carousels (HomeScreen.kt lines 2196-2285)
                    foreach (HomeSection hs in homeSections)
                    {
                        bool hasSim = hs.SimilarItems != null && hs.SimilarItems.Count > 0;
                        if (!hasSim && (hs.Tracks == null || hs.Tracks.Count == 0)) continue;
                        List<Track> hsTracks = hs.Tracks ?? new List<Track>();
                        string seedName = hs.Name;
                        string seedCid = hs.Ch != null ? (hs.Ch.Id ?? "") : "";
                        string seedAv = hs.Ch != null ? (hs.Ch.Avatar ?? "") : "";
                        bool seedPending = false;
                        if (string.IsNullOrEmpty(seedAv))
                        {
                            string unusedSeedCh;
                            seedAv = ResolveCachedArtistAvatar(seedName, seedCid, out unusedSeedCh, out seedPending) ?? "";
                        }
                        rows.Add(new Row
                        {
                            Head = seedName,
                            Sub = "Similar to",
                            SubAbove = true,
                            HeaderImgKey = !string.IsNullOrEmpty(seedAv) ? ("url:" + seedAv) : null,
                            ImgPending = seedPending,
                            UseArrowIcon = true,
                            HeaderClicked = delegate { OpenArtistPage(seedName, seedCid, seedAv, true); }
                        });
                        List<ShelfCard> simCards = new List<ShelfCard>();
                        if (hasSim)
                        {
                            foreach (DiscographyItem di in hs.SimilarItems)
                            {
                                string subTxt = di.Type == "Artist"
                                    ? (!string.IsNullOrEmpty(di.Artist) ? di.Artist : "Artist")
                                    : (!string.IsNullOrEmpty(di.Artist) ? di.Artist : di.Type);
                                string bid = !string.IsNullOrEmpty(di.BrowseId)
                                    ? di.BrowseId
                                    : (di.Type == "Artist" ? "UC_ARTIST" : "");
                                simCards.Add(new ShelfCard
                                {
                                    Title = di.Title,
                                    Sub = subTxt,
                                    Artist = !string.IsNullOrEmpty(di.Artist) ? di.Artist : di.Title,
                                    BrowseId = bid,
                                    ImgKey = !string.IsNullOrEmpty(di.ThumbUrl) ? ("url:" + di.ThumbUrl) : null
                                });
                            }
                        }
                        else
                        {
                            // Fallback: original artist's own songs when no similar items are available
                            foreach (Track st in hsTracks.Take(10))
                            {
                                simCards.Add(new ShelfCard
                                {
                                    Title = st.Title,
                                    Sub = st.ArtistShown,
                                    Artist = st.ArtistShown,
                                    ImgKey = st.Src,
                                    Tracks = new List<Track> { st }
                                });
                            }
                        }
                        if (simCards.Count < 4)
                        {
                            HashSet<string> seenSimCard = new HashSet<string>(simCards.Select(c => c.Title + "|" + c.BrowseId), StringComparer.OrdinalIgnoreCase);
                            if (hs.SimilarTracks != null)
                            {
                                foreach (Track st in hs.SimilarTracks)
                                {
                                    if (simCards.Count >= 12) break;
                                    string sk = st.Title + "|";
                                    if (!seenSimCard.Add(sk)) continue;
                                    simCards.Add(new ShelfCard
                                    {
                                        Title = st.Title,
                                        Sub = st.ArtistShown,
                                        Artist = st.ArtistShown,
                                        ImgKey = st.Src,
                                        Tracks = new List<Track> { st }
                                    });
                                }
                            }
                            foreach (Track st in hsTracks)
                            {
                                if (simCards.Count >= 10) break;
                                string sk = st.Title + "|";
                                if (!seenSimCard.Add(sk)) continue;
                                simCards.Add(new ShelfCard
                                {
                                    Title = st.Title,
                                    Sub = st.ArtistShown,
                                    Artist = st.ArtistShown,
                                    ImgKey = st.Src,
                                    Tracks = new List<Track> { st }
                                });
                            }
                        }
                        if (simCards.Count > 0)
                            rows.Add(new Row { IsCardShelf = true, Cards = simCards });
                    }
                    } // end if (!useAccountTaste)

                    // 7. Country Trending & Charts Playlists Shelf
                    bool hasLiveTrending = liveHomeSections.Any(s => s != null && !string.IsNullOrEmpty(s.Title) && s.Title.IndexOf("Trending", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (!useAccountTaste && homeTrendingTracks.Count > 0 && !hasLiveTrending)
                    {
                        List<Track> trList = homeTrendingTracks.Take(12).ToList();
                        rows.Add(new Row
                        {
                            Head = "Trending",
                            PlayAllClicked = delegate { StartQueue(trList, 0, false); }
                        });
                        List<ShelfCard> trCards = new List<ShelfCard>();
                        foreach (Track trk in trList)
                        {
                            trCards.Add(new ShelfCard
                            {
                                Title = trk.Title,
                                Sub = trk.ArtistShown,
                                Artist = trk.ArtistShown,
                                ImgKey = trk.Src,
                                Tracks = new List<Track> { trk }
                            });
                        }
                        rows.Add(new Row { IsCardShelf = true, Cards = trCards });
                    }
                    if (!useAccountTaste && homeChartPlaylists.Count > 0)
                    {
                        rows.Add(new Row { Head = "Charts & playlists" });
                        List<ShelfCard> chCards = new List<ShelfCard>();
                        foreach (DiscographyItem cp in homeChartPlaylists)
                        {
                            chCards.Add(new ShelfCard
                            {
                                Title = cp.Title,
                                Sub = cp.Artist,
                                Artist = cp.Artist,
                                BrowseId = cp.BrowseId,
                                ImgKey = !string.IsNullOrEmpty(cp.ThumbUrl) ? ("url:" + cp.ThumbUrl) : null
                            });
                        }
                        rows.Add(new Row { IsCardShelf = true, Cards = chCards });
                    }

                    // 8. Live YouTube Music Home Page Sections (Full Google Account Taste when browser session active, plus unauthenticated country playlists/charts)
                    foreach (HomeSectionData sec in liveHomeSections)
                    {
                        List<Track> secTracks = new List<Track>();
                        foreach (OnlineItem oi in sec.Songs.Take(16))
                            secTracks.Add(GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId));

                        if (sec.Cards.Count == 0 && secTracks.Count == 0) continue;
                        if (!useAccountTaste && !hasPersonalTaste && string.Equals(sec.Title, "Quick picks", StringComparison.OrdinalIgnoreCase)) continue;

                        if (string.Equals(sec.Title, "Quick picks", StringComparison.OrdinalIgnoreCase) && secTracks.Count >= 4 && sec.Cards.Count == 0)
                        {
                            List<Track> qpLive = secTracks;
                            rows.Add(new Row
                            {
                                Head = sec.Title,
                                PlayAllClicked = delegate { StartQueue(qpLive, 0, false); }
                            });
                            Row qpRow = new Row();
                            qpRow.IsQuickPicksGrid = true;
                            qpRow.QuickPickTracks = qpLive;
                            qpRow.QuickPickClicked = delegate(Track qt)
                            {
                                if (qt != null) StartQueue(qpLive, Math.Max(0, qpLive.IndexOf(qt)), false);
                            };
                            qpRow.QuickPickMoreClicked = delegate(Track qt, Point screenPt)
                            {
                                if (qt == null) return;
                                ContextMenuStrip m = NewMenu();
                                m.Items.Add("Play now", null, delegate { StartQueue(qpLive, Math.Max(0, qpLive.IndexOf(qt)), false); });
                                m.Items.Add("Play next", null, delegate { PlayNext(qt); });
                                m.Items.Add("Add to queue", null, delegate { Enqueue(qt); });
                                m.Items.Add(IsLiked(qt) ? "Remove from Liked Songs" : "Add to Liked Songs", null, delegate { ToggleLike(qt); });
                                if (!string.IsNullOrEmpty(qt.Artist)) AddArtistMenuItems(m, qt);
                                if (qt.IsOnline) m.Items.Add("Start Radio", null, delegate { StartRadioForTrack(qt); });
                                m.Show(screenPt);
                            };
                            rows.Add(qpRow);
                            continue;
                        }

                        Row secHdr = new Row { Head = sec.Title };
                        if (secTracks.Count > 0)
                        {
                            List<Track> playAllList = secTracks;
                            secHdr.PlayAllClicked = delegate { StartQueue(playAllList, 0, false); };
                        }
                        rows.Add(secHdr);

                        List<ShelfCard> cards = new List<ShelfCard>();
                        foreach (DiscographyItem di in sec.Cards)
                        {
                            cards.Add(new ShelfCard
                            {
                                Title = di.Title,
                                Sub = di.Artist,
                                Artist = di.Artist,
                                BrowseId = di.BrowseId,
                                ImgKey = !string.IsNullOrEmpty(di.ThumbUrl) ? ("url:" + di.ThumbUrl) : null
                            });
                        }
                        foreach (Track st in secTracks)
                        {
                            cards.Add(new ShelfCard
                            {
                                Title = st.Title,
                                Sub = st.ArtistShown,
                                Artist = st.ArtistShown,
                                ImgKey = st.Src,
                                Tracks = new List<Track> { st }
                            });
                        }
                        if (cards.Count > 0)
                            rows.Add(new Row { IsCardShelf = true, Cards = cards });
                    }

                    // 8. Mood & Genres Colored Pill Grid
                    if (liveMoodsAndGenres.Count > 0)
                    {
                        rows.Add(new Row { Head = "Mood & genres" });
                        Row mgRow = new Row();
                        mgRow.IsMoodGrid = true;
                        mgRow.MoodItems = liveMoodsAndGenres.Take(16).ToList();
                        mgRow.MoodClicked = delegate(MoodAndGenreItem item)
                        {
                            if (item != null && !string.IsNullOrEmpty(item.Title))
                            {
                                SetView(ViewKind.Search);
                                search.SetQueryQuiet(item.Title + " music mix");
                                DoOnlineSearch(item.Title + " music mix");
                            }
                        };
                        rows.Add(mgRow);
                    }

                    list.EmptyText = "Loading Metrolist Home feed from YouTube Music...";
                }
                break;

            case ViewKind.Search:
                {
                    string curInput = (search.Query ?? "").Trim();
                    bool showingResults = !string.IsNullOrEmpty(onlineQuery) &&
                                          string.Equals(curInput, onlineQuery, StringComparison.OrdinalIgnoreCase) &&
                                          (searching || searchSummarySections.Count > 0 || searchFilteredItems.Count > 0 || onlineResults.Count > 0);

                    if (showingResults)
                    {
                        // 1:1 port of OnlineSearchResult.kt (Filter ChipsRow + SearchSummary sections or Filtered items)
                        Row sChips = new Row();
                        sChips.IsChipRow = true;
                        sChips.Chips = MetrolistBrowse.SearchFilterLabels;
                        sChips.SelectedChip = searchFilterChip;
                        sChips.ChipClicked = delegate(int cIdx)
                        {
                            if (searchFilterChip != cIdx)
                            {
                                searchFilterChip = cIdx;
                                searching = true;
                                RefreshList(false);
                                RunMetrolistSearch(onlineQuery, searchFilterChip, ++searchGen);
                            }
                        };
                        rows.Add(sChips);

                        if (searchFilterChip == 0)
                        {
                            foreach (SearchSummarySection sec in searchSummarySections)
                            {
                                List<Track> secSongs = new List<Track>();
                                foreach (SearchYTItem yt in sec.Items)
                                {
                                    if ((yt.Kind == 0 || yt.Kind == 1) && !string.IsNullOrEmpty(yt.Id))
                                        secSongs.Add(GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year));
                                }

                                Row hdr = new Row { Head = sec.Title };
                                if (secSongs.Count > 1)
                                {
                                    List<Track> playList = secSongs;
                                    hdr.PlayAllClicked = delegate { StartQueue(playList, 0, false); };
                                }
                                rows.Add(hdr);

                                foreach (SearchYTItem yt in sec.Items)
                                {
                                    if ((yt.Kind == 0 || yt.Kind == 1) && !string.IsNullOrEmpty(yt.Id))
                                    {
                                        Track st = GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year);
                                        rows.Add(new Row { T = st });
                                    }
                                    else
                                    {
                                        SearchYTItem capYt = yt;
                                        rows.Add(new Row
                                        {
                                            IsYTItem = true,
                                            YTItem = capYt,
                                            YTItemClicked = delegate(SearchYTItem clicked) { ActivateSearchYTItem(clicked); }
                                        });
                                    }
                                }
                            }
                        }
                        else
                        {
                            foreach (SearchYTItem yt in searchFilteredItems)
                            {
                                if ((yt.Kind == 0 || yt.Kind == 1) && !string.IsNullOrEmpty(yt.Id))
                                {
                                    Track st = GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year);
                                    rows.Add(new Row { T = st });
                                }
                                else
                                {
                                    SearchYTItem capYt = yt;
                                    rows.Add(new Row
                                    {
                                        IsYTItem = true,
                                        YTItem = capYt,
                                        YTItemClicked = delegate(SearchYTItem clicked) { ActivateSearchYTItem(clicked); }
                                    });
                                }
                            }
                        }
                    }
                    else
                    {
                        // 1:1 port of OnlineSearchScreen.kt (Search History + Live WEB_REMIX Suggestions + Recommended Items)
                        List<string> histMatches = new List<string>();
                        foreach (string hTerm in searchHistoryTerms.Concat(Taste.TopTerms(15)))
                        {
                            if (string.IsNullOrEmpty(hTerm)) continue;
                            if (curInput.Length == 0 || hTerm.IndexOf(curInput, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                if (!histMatches.Any(x => string.Equals(x, hTerm, StringComparison.OrdinalIgnoreCase)))
                                    histMatches.Add(hTerm);
                            }
                            if (histMatches.Count >= 6) break;
                        }

                        foreach (string ht in histMatches)
                        {
                            string capH = ht;
                            rows.Add(new Row
                            {
                                IsSearchSuggestion = true,
                                IsHistorySuggestion = true,
                                SuggestionText = capH,
                                SuggestionClicked = delegate(string txt) { search.SetQueryQuiet(txt); DoOnlineSearch(txt); },
                                SuggestionFillClicked = delegate(string txt) { search.SetQueryQuiet(txt); UpdateSuggestions(); },
                                SuggestionDeleteClicked = delegate(string txt)
                                {
                                    searchHistoryTerms.RemoveAll(x => string.Equals(x, txt, StringComparison.OrdinalIgnoreCase));
                                    RefreshList(true);
                                }
                            });
                        }

                        foreach (string sq in searchSuggestQueries)
                        {
                            if (histMatches.Any(x => string.Equals(x, sq, StringComparison.OrdinalIgnoreCase))) continue;
                            string capSq = sq;
                            rows.Add(new Row
                            {
                                IsSearchSuggestion = true,
                                IsHistorySuggestion = false,
                                SuggestionText = capSq,
                                SuggestionClicked = delegate(string txt) { search.SetQueryQuiet(txt); DoOnlineSearch(txt); },
                                SuggestionFillClicked = delegate(string txt) { search.SetQueryQuiet(txt); UpdateSuggestions(); }
                            });
                        }

                        if (searchSuggestItems.Count > 0)
                        {
                            rows.Add(new Row { Head = "Suggestions" });
                            foreach (SearchYTItem yt in searchSuggestItems)
                            {
                                if ((yt.Kind == 0 || yt.Kind == 1) && !string.IsNullOrEmpty(yt.Id))
                                {
                                    Track st = GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year);
                                    rows.Add(new Row { T = st });
                                }
                                else
                                {
                                    SearchYTItem capYt = yt;
                                    rows.Add(new Row
                                    {
                                        IsYTItem = true,
                                        YTItem = capYt,
                                        YTItemClicked = delegate(SearchYTItem clicked) { ActivateSearchYTItem(clicked); }
                                    });
                                }
                            }
                        }
                    }

                    if (onlineStatus.Length > 0) list.EmptyText = onlineStatus;
                    else if (searching) list.EmptyText = "Searching YouTube Music...";
                    else if (curInput.Length == 0)
                        list.EmptyText = "Search songs, albums, artists, or playlists on YouTube Music.";
                    else list.EmptyText = "Press Enter to search \"" + curInput + "\"";
                }
                break;

            case ViewKind.Playlists:
                {
                    // 1. Library Filter Chips (00:34 & 00:52 in video: Playlists, Songs, Albums, Artists, Podcasts)
                    Row libChips = new Row();
                    libChips.IsChipRow = true;
                    libChips.Chips = new string[] { "Playlists", "Songs", "Albums", "Artists", "Podcasts", "Local" };
                    libChips.SelectedChip = libraryFilterChip;
                    libChips.ChipClicked = delegate(int cIdx) { libraryFilterChip = cIdx; RefreshList(false); };
                    rows.Add(libChips);

                    // 2. Metrolist 2x2 Auto-Playlists Square Grid (00:34 & 00:52 in video: Liked, Downloaded, Cached, My Top 50)
                    Row autoRow = new Row();
                    autoRow.IsAutoPlaylistRow = true;
                    autoRow.AutoPlaylists = new List<AutoPlaylistCard>
                    {
                        new AutoPlaylistCard
                        {
                            Title = "Liked",
                            Subtitle = likedSet.Count + " songs",
                            Icon = IK.HeartFill,
                            Tint = Color.FromArgb(0xED, 0x55, 0x64),
                            FilterIdx = 2
                        },
                        new AutoPlaylistCard
                        {
                            Title = "Downloaded",
                            Subtitle = dlMap.Count + " songs",
                            Icon = IK.DownloadDone,
                            Tint = Color.FromArgb(0x48, 0xCF, 0xAD),
                            FilterIdx = 4
                        },
                        new AutoPlaylistCard
                        {
                            Title = "Cached",
                            Subtitle = cacheMap.Count + " songs",
                            Icon = IK.Cached,
                            Tint = Color.FromArgb(0x5D, 0x9C, 0xEC),
                            FilterIdx = 5
                        },
                        new AutoPlaylistCard
                        {
                            Title = "My Top 50",
                            Subtitle = "Most played",
                            Icon = IK.TrendingUp,
                            Tint = Color.FromArgb(0xFF, 0xCE, 0x54),
                            FilterIdx = 3
                        }
                    };
                    autoRow.AutoPlaylistClicked = delegate(int fIdx)
                    {
                        libraryFilterChip = fIdx;
                        RefreshList(false);
                    };
                    rows.Add(autoRow);

                    rows.Add(new Row
                    {
                        IsButton = true,
                        Head = "+ New Playlist",
                        ActionClicked = delegate
                        {
                            string name = Dialogs.Prompt(this, "New Playlist", "Playlist name:", "");
                            if (!string.IsNullOrEmpty(name))
                            {
                                Playlist np = new Playlist { Name = name.Trim() };
                                playlists.Add(np);
                                SavePlaylists();
                                RefreshList(true);
                            }
                        }
                    });

                    if (libraryFilterChip == 0 || libraryFilterChip == 1 || libraryFilterChip == 2)
                    {
                        for (int pi = 0; pi < playlists.Count; pi++)
                        {
                            if (libraryFilterChip == 2 && pi != 0) continue;
                            if (libraryFilterChip == 1 && pi == 0 && playlists.Count > 1) continue;
                            if (pi == 0 && likedSet.Count == 0) continue;
                            Playlist pl = playlists[pi];
                            List<Track> tr = new List<Track>();
                            foreach (string p in pl.Paths)
                            {
                                Track t;
                                if ((byPath.TryGetValue(p, out t) || onlineAll.TryGetValue(p, out t)) && match(t)) tr.Add(t);
                            }
                            if (pi == 0 && tr.Count == 0) continue;
                            if (q.Length > 0 && tr.Count == 0) continue;
                            Row h = new Row();
                            h.Head = pl.Name;
                            h.Sub = tr.Count + " songs";
                            h.Tag = pl;
                            rows.Add(h);
                            foreach (Track t in tr) rows.Add(new Row { T = t, Tag = pl });
                        }
                    }

                    if (libraryFilterChip == 0 || libraryFilterChip == 3)
                    {
                        List<KeyValuePair<string, int>> topSrc = Taste.TopPlayedSources(50);
                        if (topSrc.Count > 0)
                        {
                            rows.Add(new Row { Head = "My Top 50", Sub = "Most played tracks in Metrolist" });
                            foreach (KeyValuePair<string, int> kv in topSrc)
                            {
                                Track t;
                                if ((byPath.TryGetValue(kv.Key, out t) || onlineAll.TryGetValue(kv.Key, out t)) && match(t))
                                    rows.Add(new Row { T = t });
                            }
                        }
                    }

                    if (libraryFilterChip == 4)
                    {
                        rows.Add(new Row { Head = "Downloaded Songs", Sub = "Saved for offline playback" });
                        foreach (Track t in onlineAll.Values.Where(x => dlMap.ContainsKey(x.VideoId)).Where(match).OrderBy(x => x.Title, cmp))
                            rows.Add(new Row { T = t });
                    }

                    if (libraryFilterChip == 5)
                    {
                        rows.Add(new Row { Head = "Cached Songs", Sub = "Automatically cached during streaming" });
                        foreach (Track t in onlineAll.Values.Where(x => cacheMap.ContainsKey(x.VideoId)).Where(match).OrderBy(x => x.Title, cmp))
                            rows.Add(new Row { T = t });
                    }

                    if (libraryFilterChip == 0 || libraryFilterChip == 6)
                    {
                        List<Track> locals = library.Where(match).OrderBy(x => x.Title, cmp).ToList();
                        if (locals.Count > 0)
                        {
                            rows.Add(new Row { Head = "Local Audio Files", Sub = locals.Count + " files from watched folders" });
                            foreach (Track t in locals) rows.Add(new Row { T = t });
                        }
                    }

                    countText = playlists.Count + " playlists";
                    list.EmptyText = "Your library is empty.";
                }
                break;

            case ViewKind.History:
                {
                    Row hChipRow = new Row();
                    hChipRow.IsChipRow = true;
                    bool hasHist = historyEntries.Count > 0 || history.Count > 0;
                    hChipRow.Chips = hasHist ? new string[] { "Local", "Clear history" } : new string[] { "Local" };
                    hChipRow.SelectedChip = 0;
                    hChipRow.ChipClicked = delegate(int cIdx)
                    {
                        if (cIdx == 1)
                        {
                            ClearHistoryData();
                            RefreshList(false);
                        }
                    };
                    rows.Add(hChipRow);

                    int shownCount = 0;
                    DateTime nowLocal = DateTime.Now;
                    List<HistoryEntry> srcEntries = historyEntries;
                    if (srcEntries.Count == 0 && history.Count > 0)
                    {
                        srcEntries = new List<HistoryEntry>();
                        foreach (string hk in history) srcEntries.Add(new HistoryEntry { Ts = 0, Src = hk });
                    }

                    string curBucket = null;
                    foreach (HistoryEntry he in srcEntries)
                    {
                        Track ht = ResolveTrackByKey(he.Src);
                        if (ht == null || !match(ht)) continue;
                        string b = HistoryBucketForTs(he.Ts, nowLocal);
                        if (!string.Equals(b, curBucket, StringComparison.Ordinal))
                        {
                            curBucket = b;
                            rows.Add(new Row { Head = curBucket });
                        }
                        rows.Add(new Row { T = ht });
                        shownCount++;
                    }
                    countText = shownCount + (shownCount == 1 ? " song" : " songs");
                    list.EmptyText = "No listening history yet.\nSongs you play will appear here.";
                }
                break;

            case ViewKind.Explore:
                {
                    if (exploreNewAlbums.Count > 0)
                    {
                        rows.Add(new Row { Head = "New Release Albums", Sub = "Fresh albums & singles on YouTube Music (click card to play)" });
                        List<ShelfCard> cards = new List<ShelfCard>();
                        foreach (DiscographyItem di in exploreNewAlbums)
                        {
                            ShelfCard sc = new ShelfCard
                            {
                                Title = di.Title,
                                Sub = di.Artist,
                                Artist = di.Artist,
                                BrowseId = di.BrowseId,
                                ImgKey = !string.IsNullOrEmpty(di.ThumbUrl) ? ("url:" + di.ThumbUrl) : null
                            };
                            cards.Add(sc);
                        }
                        rows.Add(new Row { IsCardShelf = true, Cards = cards });
                    }

                    rows.Add(new Row
                    {
                        Head = "Top Charts & Trending Songs",
                        Sub = exploreLoading ? "Loading YouTube Music Charts..." : "Most streamed hits right now"
                    });
                    foreach (Track t in exploreCharts)
                        rows.Add(new Row { T = t });

                    if (liveMoodsAndGenres.Count > 0)
                    {
                        rows.Add(new Row { Head = "Moods & Genres", Sub = "Explore curated playlists by mood" });
                        Row mgRow = new Row();
                        mgRow.IsMoodGrid = true;
                        mgRow.MoodItems = liveMoodsAndGenres;
                        mgRow.MoodClicked = delegate(MoodAndGenreItem item)
                        {
                            if (item != null && !string.IsNullOrEmpty(item.Title))
                            {
                                SetView(ViewKind.Search);
                                search.SetQueryQuiet(item.Title + " music mix");
                                DoOnlineSearch(item.Title + " music mix");
                            }
                        };
                        rows.Add(mgRow);
                    }

                    rows.Add(new Row
                    {
                        IsButton = true,
                        Head = "Refresh Charts & New Releases",
                        ActionClicked = delegate { exploreLoaded = false; LoadExplorePage(); }
                    });
                    countText = exploreCharts.Count > 0 ? (exploreCharts.Count + " chart tracks") : "";
                    list.EmptyText = exploreLoading ? "Loading Explore & Charts..." : "Click Refresh to load YouTube Music Charts.";
                }
                break;

            case ViewKind.Stats:
                {
                    Row sChipRow = new Row();
                    sChipRow.IsChipRow = true;
                    sChipRow.Chips = StatsRanges;
                    sChipRow.SelectedChip = Math.Max(0, Math.Min(StatsRanges.Length - 1, statsRangeIdx));
                    sChipRow.ChipClicked = delegate(int cIdx)
                    {
                        statsRangeIdx = cIdx;
                        RefreshList(false);
                    };
                    rows.Add(sChipRow);

                    long nowUnix = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                    long[] lookbackDays = { 7, 30, 90, 180, 365, 0 };
                    long days = lookbackDays[Math.Max(0, Math.Min(lookbackDays.Length - 1, statsRangeIdx))];
                    long sinceTs = days > 0 ? Math.Max(1, nowUnix - days * 86400L) : 0;

                    List<ShelfCard> plCards = new List<ShelfCard>();
                    ShelfCard wkCard = BuildPeriodPlaylistCard("Weekly Most", Math.Max(1, nowUnix - 7L * 86400L), match);
                    if (wkCard != null) plCards.Add(wkCard);
                    ShelfCard moCard = BuildPeriodPlaylistCard("Monthly Most", Math.Max(1, nowUnix - 30L * 86400L), match);
                    if (moCard != null) plCards.Add(moCard);
                    if (plCards.Count > 0)
                    {
                        rows.Add(new Row { Head = plCards.Count + (plCards.Count == 1 ? " playlist" : " playlists") });
                        rows.Add(new Row { IsCardShelf = true, Cards = plCards });
                    }

                    int totalSongCount;
                    List<Taste.StatEntry> topSongStats = Taste.SongStats(sinceTs, 25, out totalSongCount);
                    List<ShelfCard> songCards = new List<ShelfCard>();
                    List<Track> allTopTracks = new List<Track>();
                    int sRank = 1;
                    foreach (Taste.StatEntry se in topSongStats)
                    {
                        Track t = ResolveTrackByKey(se.Key);
                        if (t == null || !match(t)) continue;
                        allTopTracks.Add(t);
                        long secs = se.Seconds > 0 ? se.Seconds : (long)se.Count * Math.Max(1, t.Dur);
                        ShelfCard sc = new ShelfCard();
                        sc.Title = sRank + ". " + t.Title;
                        sc.Sub = se.Count + (se.Count == 1 ? " time" : " times") + " \u2022 " + FormatStatDuration(secs);
                        sc.Artist = t.Artist;
                        sc.ImgKey = t.Src;
                        sc.Tracks.Add(t);
                        songCards.Add(sc);
                        sRank++;
                    }
                    if (songCards.Count > 0)
                    {
                        Row songHdr = new Row();
                        songHdr.Head = songCards.Count + (songCards.Count == 1 ? " Song" : " Songs");
                        List<Track> capturedTop = allTopTracks;
                        songHdr.PlayAllClicked = delegate { if (capturedTop.Count > 0) StartQueue(capturedTop, 0, false); };
                        rows.Add(songHdr);
                        rows.Add(new Row { IsCardShelf = true, Cards = songCards });
                    }

                    int totalArtistCount;
                    List<Taste.StatEntry> artistStats = Taste.ArtistStats(sinceTs, 20, out totalArtistCount);
                    if (sinceTs <= 0 && artistStats.Count == 0 && allTopTracks.Count > 0)
                    {
                        Dictionary<string, Taste.StatEntry> syn = new Dictionary<string, Taste.StatEntry>(StringComparer.OrdinalIgnoreCase);
                        for (int ti = 0; ti < topSongStats.Count; ti++)
                        {
                            Track t = ResolveTrackByKey(topSongStats[ti].Key);
                            if (t == null || string.IsNullOrEmpty(t.Artist)) continue;
                            long tSec = topSongStats[ti].Seconds > 0 ? topSongStats[ti].Seconds : (long)topSongStats[ti].Count * Math.Max(1, t.Dur);
                            List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, "");
                            if (parts.Count == 0) parts.Add(new KeyValuePair<string, string>(t.Artist, ""));
                            foreach (KeyValuePair<string, string> p in parts)
                            {
                                string ak = Taste.Key(p.Key);
                                if (ak.Length == 0) continue;
                                Taste.StatEntry ase;
                                if (!syn.TryGetValue(ak, out ase)) { ase = new Taste.StatEntry { Key = p.Key }; syn[ak] = ase; }
                                ase.Count += topSongStats[ti].Count;
                                ase.Seconds += tSec;
                            }
                        }
                        artistStats = new List<Taste.StatEntry>(syn.Values);
                        artistStats.Sort(delegate(Taste.StatEntry a, Taste.StatEntry b)
                        {
                            int c = b.Count.CompareTo(a.Count);
                            return c != 0 ? c : b.Seconds.CompareTo(a.Seconds);
                        });
                        totalArtistCount = artistStats.Count;
                    }

                    List<ShelfCard> artistCards = new List<ShelfCard>();
                    int aRank = 1;
                    foreach (Taste.StatEntry ae in artistStats)
                    {
                        if (q.Length > 0 && !Has(ae.Key, q)) continue;
                        int unusedStatCnt;
                        Track artTrack = FindArtistTrack(allTopTracks, ae.Key, out unusedStatCnt)
                                      ?? FindArtistTrack(onlineAll.Values, ae.Key, out unusedStatCnt)
                                      ?? FindArtistTrack(library, ae.Key, out unusedStatCnt);
                        string matchedChId = (artTrack != null && !string.IsNullOrEmpty(artTrack.ChannelId)) ? artTrack.ChannelId : "";
                        ShelfCard ac = new ShelfCard();
                        ac.Title = aRank + ". " + ae.Key;
                        ac.Artist = ae.Key;
                        ac.Sub = ae.Count + (ae.Count == 1 ? " time" : " times") + " \u2022 " + FormatStatDuration(ae.Seconds);
                        ac.BrowseId = (!string.IsNullOrEmpty(matchedChId) && matchedChId.StartsWith("UC", StringComparison.OrdinalIgnoreCase)) ? matchedChId : "UC_ARTIST";
                        ac.IsCircle = true;
                        PopulateArtistCardAvatar(ac, ae.Key, matchedChId);
                        artistCards.Add(ac);
                        aRank++;
                    }
                    if (artistCards.Count > 0)
                    {
                        rows.Add(new Row { Head = artistCards.Count + (artistCards.Count == 1 ? " Artist" : " Artists") });
                        rows.Add(new Row { IsCardShelf = true, Cards = artistCards });
                    }

                    countText = songCards.Count + (songCards.Count == 1 ? " song" : " songs");
                    list.EmptyText = "No listening stats for this period yet.\nPlay songs to see your top songs and artists.";
                }
                break;

            case ViewKind.Artist:
                {
                    Row ab = new Row();
                    ab.Banner = true;
                    ab.Hero = true;
                    ab.Head = artistName;
                    ab.Verified = artistVerified;
                    ab.ImgKey = artistAvatar.Length > 0 ? "url:" + artistAvatar : null;
                    ab.ImgPending = artistLoading && artistAvatar.Length == 0;
                    ab.Sub = artistSubs.Length > 0 ? artistSubs : "Artist";
                    rows.Add(ab);

                    // Expandable About Section (00:00 - 00:02 in video: "About" + subscriber & monthly audience + bio with "...show more" / "...show less")
                    if (!artistLoading || !string.IsNullOrEmpty(artistBio) || !string.IsNullOrEmpty(artistSubs))
                    {
                        rows.Add(new Row
                        {
                            IsAboutRow = true,
                            AboutSubs = !string.IsNullOrEmpty(artistSubs) ? artistSubs : "",
                            AboutAudience = !string.IsNullOrEmpty(artistAudience) ? artistAudience : "",
                            AboutBio = !string.IsNullOrEmpty(artistBio) ? artistBio : (artistName + " — Official Artist Channel on YouTube Music.")
                        });
                    }

                    List<Track> filtered = artistTracks.Where(match).Where(x => x != null).ToList();
                    if (!artistLoading || filtered.Count > 0)
                    {
                        Row sh = new Row();
                        sh.Head = "Top songs";
                        sh.UseArrowIcon = true;
                        sh.HeaderClicked = delegate
                        {
                            artistItemsTitle = "Top songs";
                            artistItemsIsSongs = true;
                            artistItemsLoading = false;
                            if (artistShown < artistPool.Count)
                            {
                                artistShown = artistPool.Count;
                                RebuildArtistTracks();
                            }
                            if (artistToken != null) FetchMoreArtist();
                            SetView(ViewKind.ArtistItems);
                        };
                        rows.Add(sh);

                        int songsToShow = Math.Min(5, filtered.Count);
                        for (int idx = 0; idx < songsToShow; idx++)
                        {
                            rows.Add(new Row { T = filtered[idx] });
                        }
                    }

                    // Group discography items by their section title in order (Albums, Singles & EPs, Videos, Live performances, Featured on, Playlists by..., Fans might also like)
                    List<string> secOrder = new List<string>();
                    Dictionary<string, List<ShelfCard>> secCards = new Dictionary<string, List<ShelfCard>>(StringComparer.OrdinalIgnoreCase);
                    Dictionary<string, string> secMoreBrowse = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    Dictionary<string, string> secMoreParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                    if (artistDiscography != null && artistDiscography.Count > 0)
                    {
                        foreach (DiscographyItem di in artistDiscography)
                        {
                            if (di == null || string.IsNullOrEmpty(di.Title)) continue;
                            string secTitle = !string.IsNullOrEmpty(di.Section) ? di.Section :
                                              (string.Equals(di.Type, "Single", StringComparison.OrdinalIgnoreCase) || string.Equals(di.Type, "EP", StringComparison.OrdinalIgnoreCase) ? "Singles & EPs" :
                                               (string.Equals(di.Type, "Video", StringComparison.OrdinalIgnoreCase) ? "Videos" :
                                                (string.Equals(di.Type, "Featured", StringComparison.OrdinalIgnoreCase) ? "Featured on" :
                                                 (string.Equals(di.Type, "Artist", StringComparison.OrdinalIgnoreCase) ? "Fans might also like" : "Albums"))));

                            List<ShelfCard> listForSec;
                            if (!secCards.TryGetValue(secTitle, out listForSec))
                            {
                                listForSec = new List<ShelfCard>();
                                secCards[secTitle] = listForSec;
                                secOrder.Add(secTitle);
                            }
                            if (!string.IsNullOrEmpty(di.MoreBrowseId) && !secMoreBrowse.ContainsKey(secTitle))
                            {
                                secMoreBrowse[secTitle] = di.MoreBrowseId;
                                secMoreParams[secTitle] = di.MoreParams ?? "";
                            }

                            string yrStr = di.Year > 0 ? di.Year.ToString() : "";
                            string imgKey = !string.IsNullOrEmpty(di.ThumbUrl) ? ("url:" + di.ThumbUrl) : null;
                            if (imgKey == null && !string.IsNullOrEmpty(di.BrowseId) && di.BrowseId.StartsWith("VID:"))
                                imgKey = "yt:" + di.BrowseId.Substring(4);

                            bool isWide = string.Equals(di.Type, "Video", StringComparison.OrdinalIgnoreCase) ||
                                          secTitle.IndexOf("Video", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                          secTitle.IndexOf("Live", StringComparison.OrdinalIgnoreCase) >= 0;

                            string subTxt = yrStr;
                            if (string.Equals(di.Type, "Single", StringComparison.OrdinalIgnoreCase) || string.Equals(di.Type, "EP", StringComparison.OrdinalIgnoreCase))
                                subTxt = !string.IsNullOrEmpty(yrStr) ? yrStr : di.Type;
                            else if (isWide || string.Equals(di.Type, "Featured", StringComparison.OrdinalIgnoreCase))
                                subTxt = !string.IsNullOrEmpty(di.Artist) ? di.Artist : artistName;
                            else if (string.Equals(di.Type, "Artist", StringComparison.OrdinalIgnoreCase))
                                subTxt = !string.IsNullOrEmpty(di.Artist) && !string.Equals(di.Artist, artistName, StringComparison.OrdinalIgnoreCase) ? di.Artist : "Artist";
                            else if (string.IsNullOrEmpty(subTxt))
                                subTxt = "Album";

                            bool isArtistCard = string.Equals(di.Type, "Artist", StringComparison.OrdinalIgnoreCase) ||
                                                (!string.IsNullOrEmpty(di.BrowseId) && di.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase));
                            listForSec.Add(new ShelfCard
                            {
                                Title = di.Title,
                                Sub = subTxt,
                                Artist = isArtistCard ? di.Title : artistName,
                                BrowseId = di.BrowseId ?? "",
                                ImgKey = imgKey,
                                IsWidescreen = isWide,
                                IsCircle = isArtistCard
                            });
                        }
                    }

                    if (secOrder.Count == 0 && artistTracks.Count > 0)
                    {
                        List<ShelfCard> albumCards = new List<ShelfCard>();
                        List<ShelfCard> singleCards = new List<ShelfCard>();
                        var groups = artistTracks
                            .Where(x => x != null && !string.IsNullOrEmpty(x.Album))
                            .GroupBy(x => x.Album)
                            .ToList();

                        foreach (var grp in groups)
                        {
                            string albumName = grp.Key;
                            Track first = grp.First();
                            int yr = grp.Max(x => x.Year);
                            string yrStr = yr > 0 ? yr.ToString() : "";

                            bool isSingle = grp.Count() <= 2 ||
                                            albumName.IndexOf("Single", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                            albumName.IndexOf("EP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                            string.Equals(albumName, first.Title, StringComparison.OrdinalIgnoreCase);

                            ShelfCard sc = new ShelfCard
                            {
                                Title = albumName,
                                Artist = artistName,
                                ImgKey = first.Src,
                                Tracks = grp.ToList(),
                                Sub = !string.IsNullOrEmpty(yrStr) ? yrStr : (isSingle ? "Single" : "Album")
                            };
                            if (isSingle) singleCards.Add(sc);
                            else albumCards.Add(sc);
                        }
                        if (albumCards.Count > 0) { secOrder.Add("Albums"); secCards["Albums"] = albumCards; }
                        if (singleCards.Count > 0) { secOrder.Add("Singles & EPs"); secCards["Singles & EPs"] = singleCards; }
                    }

                    foreach (string sTitle in secOrder)
                    {
                        List<ShelfCard> cardsList = secCards[sTitle];
                        if (cardsList == null || cardsList.Count == 0) continue;
                        string capSecTitle = sTitle;
                        List<ShelfCard> capCards = cardsList;
                        string moreBid = secMoreBrowse.ContainsKey(sTitle) ? secMoreBrowse[sTitle] : "";
                        string morePrm = secMoreParams.ContainsKey(sTitle) ? secMoreParams[sTitle] : "";
                        bool hasArrow = !string.IsNullOrEmpty(moreBid) ||
                                        sTitle.IndexOf("Album", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        sTitle.IndexOf("Single", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        sTitle.IndexOf("Video", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        sTitle.IndexOf("Live", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        cardsList.Count > 3;

                        Row secHdr = new Row
                        {
                            Head = capSecTitle,
                            Sub = "",
                            UseArrowIcon = hasArrow
                        };
                        if (hasArrow)
                        {
                            secHdr.HeaderClicked = delegate
                            {
                                artistItemsTitle = capSecTitle;
                                artistItemsIsSongs = false;
                                artistItemsCards = new List<ShelfCard>(capCards);
                                if (!string.IsNullOrEmpty(moreBid))
                                {
                                    artistItemsLoading = true;
                                    artistItemsCards.Clear();
                                    int gen = ++artistItemsGen;
                                    SetView(ViewKind.ArtistItems);
                                    MetrolistBrowse.FetchArtistItems(moreBid, morePrm, capSecTitle, artistName, delegate(List<DiscographyItem> fullCards, List<OnlineItem> fullSongs)
                                    {
                                        try
                                        {
                                            BeginInvoke(new Action(delegate
                                            {
                                                if (gen != artistItemsGen) return;
                                                artistItemsLoading = false;
                                                if (fullCards != null && fullCards.Count > 0)
                                                {
                                                    List<ShelfCard> built = new List<ShelfCard>();
                                                    bool isWideSec = capSecTitle.IndexOf("Video", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                                     capSecTitle.IndexOf("Live", StringComparison.OrdinalIgnoreCase) >= 0;
                                                    foreach (DiscographyItem fdi in fullCards)
                                                    {
                                                        string yrS = fdi.Year > 0 ? fdi.Year.ToString() : "";
                                                        string ik = !string.IsNullOrEmpty(fdi.ThumbUrl) ? ("url:" + fdi.ThumbUrl) : null;
                                                        if (ik == null && !string.IsNullOrEmpty(fdi.BrowseId) && fdi.BrowseId.StartsWith("VID:"))
                                                            ik = "yt:" + fdi.BrowseId.Substring(4);
                                                        if (ik != null) ArtLoader.Prefetch(ik);
                                                        bool isArtistCard = string.Equals(fdi.Type, "Artist", StringComparison.OrdinalIgnoreCase) ||
                                                                            (!string.IsNullOrEmpty(fdi.BrowseId) && fdi.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase));
                                                        built.Add(new ShelfCard
                                                        {
                                                            Title = fdi.Title,
                                                            Sub = !string.IsNullOrEmpty(yrS) ? yrS : (!string.IsNullOrEmpty(fdi.Artist) ? fdi.Artist : fdi.Type),
                                                            Artist = isArtistCard ? fdi.Title : artistName,
                                                            BrowseId = fdi.BrowseId ?? "",
                                                            ImgKey = ik,
                                                            IsWidescreen = isWideSec || string.Equals(fdi.Type, "Video", StringComparison.OrdinalIgnoreCase),
                                                            IsCircle = isArtistCard
                                                        });
                                                    }
                                                    artistItemsCards = built;
                                                }
                                                else
                                                {
                                                    artistItemsCards = new List<ShelfCard>(capCards);
                                                }
                                                if (view == ViewKind.ArtistItems) RefreshList(false);
                                            }));
                                        }
                                        catch { }
                                    });
                                }
                                else
                                {
                                    artistItemsLoading = false;
                                    SetView(ViewKind.ArtistItems);
                                }
                            };
                        }
                        rows.Add(secHdr);
                        rows.Add(new Row
                        {
                            IsCardShelf = true,
                            Cards = capCards
                        });
                    }

                    countText = "";
                }
                list.EmptyText = artistErr.Length > 0 ? artistErr : "No songs found.";
                break;

            case ViewKind.ArtistItems:
                {
                    if (artistItemsIsSongs)
                    {
                        List<Track> filtered = artistTracks.Where(match).Where(x => x != null).ToList();

                        for (int idx = 0; idx < filtered.Count; idx++)
                            rows.Add(new Row { T = filtered[idx] });

                        countText = filtered.Count + " songs";
                        list.EmptyText = artistErr.Length > 0 ? artistErr : "No songs found.";
                    }
                    else
                    {
                        if (artistItemsCards != null && artistItemsCards.Count > 0)
                        {
                            rows.Add(new Row
                            {
                                IsCardGrid = true,
                                Cards = artistItemsCards
                            });
                        }
                        countText = artistItemsCards != null ? (artistItemsCards.Count + " items") : "";
                        list.EmptyText = artistItemsLoading ? "Loading..." : "No items found.";
                    }
                }
                break;

            case ViewKind.Album:
                {
                    Row albHdr = new Row
                    {
                        IsAlbumHeader = true,
                        Head = albumTitle,
                        AlbumArtist = albumArtist,
                        AlbumArtistChannelId = albumArtistChannelId,
                        AlbumYear = albumYearStr,
                        AlbumMeta = albumMetaStr,
                        AlbumBookmarked = albumBookmarked,
                        ImgKey = !string.IsNullOrEmpty(albumThumbUrl) ? ("url:" + albumThumbUrl) : (albumTracks.Count > 0 ? albumTracks[0].Src : null),
                        AlbumArtistClicked = delegate
                        {
                            if (!string.IsNullOrEmpty(albumArtist))
                                OpenArtistSplitOrDirect(albumArtist, null, albumArtistChannelId, true);
                        },
                        AlbumBookmarkClicked = delegate
                        {
                            albumBookmarked = !albumBookmarked;
                            RefreshList(true);
                        },
                        AlbumPlayClicked = delegate
                        {
                            if (albumTracks.Count > 0)
                                StartQueue(albumTracks, 0, false);
                        },
                        AlbumMoreClicked = delegate(Point pt)
                        {
                            ContextMenuStrip m = NewMenu();
                            m.Items.Add("Shuffle", null, delegate { if (albumTracks.Count > 0) StartQueue(albumTracks, 0, true); });
                            m.Items.Add("Share", null, delegate
                            {
                                try
                                {
                                    string url = !string.IsNullOrEmpty(albumBrowseId) ? ("https://music.youtube.com/browse/" + albumBrowseId) : albumTitle;
                                    Clipboard.SetText(url);
                                }
                                catch { }
                            });
                            m.Items.Add("Play next", null, delegate
                            {
                                for (int i = albumTracks.Count - 1; i >= 0; i--) PlayNext(albumTracks[i]);
                            });
                            m.Items.Add("Add to queue", null, delegate
                            {
                                foreach (Track at in albumTracks) Enqueue(at);
                            });
                            ToolStripMenuItem addTo = new ToolStripMenuItem("Add to playlist");
                            StyleDrop(addTo);
                            for (int i = 1; i < playlists.Count; i++)
                            {
                                Playlist pp = playlists[i];
                                addTo.DropDownItems.Add(pp.Name, null, delegate { foreach (Track at in albumTracks) AddToPlaylist(pp, at); });
                            }
                            m.Items.Add(addTo);
                            m.Items.Add("Pin to speed dial", null, delegate
                            {
                                if (albumTracks.Count > 0)
                                {
                                    pinnedSpeedDial.Add(albumTracks[0].Src);
                                    SaveSettings();
                                }
                            });
                            m.Items.Add("Download", null, delegate
                            {
                                foreach (Track at in albumTracks) if (at.IsOnline) DownloadManual(at);
                            });
                            if (!string.IsNullOrEmpty(albumArtist))
                            {
                                m.Items.Add("View artist", null, delegate
                                {
                                    OpenArtistSplitOrDirect(albumArtist, null, albumArtistChannelId, true);
                                });
                            }
                            m.Items.Add("Refetch", null, delegate
                            {
                                OpenAlbumPage(albumBrowseId, albumTitle, albumArtist, albumThumbUrl, albumYearStr);
                            });
                            m.Show(list, pt);
                        }
                    };
                    rows.Add(albHdr);

                    for (int idx = 0; idx < albumTracks.Count; idx++)
                    {
                        rows.Add(new Row
                        {
                            T = albumTracks[idx],
                            AlbumTrackNo = idx + 1
                        });
                    }
                    countText = albumTracks.Count > 0 ? (albumTracks.Count + " songs") : "";
                    list.EmptyText = albumLoading ? "" : "No songs found in this album.";
                }
                break;

            case ViewKind.Offline:
                foreach (Track t in onlineAll.Values.Where(x => dlMap.ContainsKey(x.VideoId)).Where(match).OrderBy(x => x.Title, cmp))
                    rows.Add(new Row { T = t });
                countText = rows.Count + " downloaded songs";
                list.EmptyText = "Nothing downloaded yet.\nRight-click a song and choose Download to keep it for offline listening.";
                break;
        }

        baseCount = countText;
        UpdateStatusText(true);
        list.ShowShuffleFab = (view == ViewKind.History || view == ViewKind.Stats);
        list.ShuffleFabClicked = delegate
        {
            PlayCurrentList(true);
        };
        list.Current = cur;
        list.Playing = expectPlaying;
        list.SkeletonGrid = (view == ViewKind.ArtistItems && !artistItemsIsSongs && artistItemsLoading);
        list.SetRows(rows, keepScroll);
        UpdateNav();
        list.Skeleton = (view == ViewKind.Search && (searching || loadingMore)) ||
                        (view == ViewKind.Home && (recLoading || moodLoading || liveHomeLoading) && rows.Count <= 1 && (history.Count == 0 || BrowserSessionService.IsAuthenticated)) ||
                        (view == ViewKind.Explore && exploreLoading && exploreCharts.Count == 0) ||
                        (view == ViewKind.Album && albumLoading && albumTracks.Count == 0) ||
                        (view == ViewKind.ArtistItems && !artistItemsIsSongs && artistItemsLoading) ||
                        ((view == ViewKind.Artist || (view == ViewKind.ArtistItems && artistItemsIsSongs)) && (artistLoading || (artistFetching && artistWantMore)));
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
        if (!r.IsHeader && cur != null && r.T.Src == cur.Src) { TogglePlay(); return; }
        if (r.Tag is int && !r.IsHeader && queueSidebar != null && queueSidebar.Visible)
        {
            PlayIndex((int)r.Tag);
            return;
        }
        List<Track> sec = Section(idx);
        if (sec.Count == 0) return;
        int start = r.IsHeader ? 0 : Math.Max(0, sec.IndexOf(r.T));
        StartQueue(sec, start, false);
    }
}
