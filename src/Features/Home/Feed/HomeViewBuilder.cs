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
    void OpenSpeedDialCard(ShelfCard sc)
    {
        if (sc == null) return;
        if (!string.IsNullOrEmpty(sc.CollectionKey))
            OpenLibraryCollection(sc.CollectionKey, sc.Title, sc.FallbackIcon, sc.ArtStyle, sc.PlRef);
        else if (sc.IsCircle)
            OpenArtistPage(sc.Title, sc.BrowseId != "UC_ARTIST" ? sc.BrowseId : "", null, true);
        else if (!string.IsNullOrEmpty(sc.BrowseId))
        {
            if (sc.BrowseId.StartsWith("MPRE", StringComparison.OrdinalIgnoreCase) ||
                sc.BrowseId.StartsWith("VL", StringComparison.OrdinalIgnoreCase) ||
                sc.BrowseId.StartsWith("PL", StringComparison.OrdinalIgnoreCase) ||
                sc.BrowseId.StartsWith("OLAK", StringComparison.OrdinalIgnoreCase))
            {
                string bid = (sc.BrowseId.StartsWith("PL", StringComparison.OrdinalIgnoreCase) || sc.BrowseId.StartsWith("OLAK", StringComparison.OrdinalIgnoreCase))
                    ? ("VL" + sc.BrowseId)
                    : sc.BrowseId;
                string thUrl = (!string.IsNullOrEmpty(sc.ImgKey) && sc.ImgKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase)) ? sc.ImgKey.Substring(4) : "";
                OpenAlbumPage(bid, sc.Title, sc.Artist ?? "", thUrl, sc.Sub ?? "");
            }
            else
            {
                OpenBrowsePage(sc.Title, sc.BrowseId, "", ViewKind.Home);
            }
        }
        else if (sc.Tracks != null && sc.Tracks.Count > 0)
        {
            if (sc.Tracks.Count == 1)
                StartQueue(sc.Tracks, 0, false);
            else
            {
                string thUrl = (!string.IsNullOrEmpty(sc.ImgKey) && sc.ImgKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase)) ? sc.ImgKey.Substring(4) : "";
                OpenAlbumPage("", sc.Title, sc.Artist ?? "", thUrl, sc.Sub ?? "", sc.Tracks);
            }
        }
    }

    void LoadLiveHomePage(string chipParams)
    {
        LoadLiveHomePage(chipParams, false);
    }

    void LoadLiveHomePage(string chipParams, bool silent)
    {
        if (simplifiedMode)
        {
            liveHomeLoading = false;
            TryCompleteStartupSplash(true);
            return;
        }
        if (liveHomeLoading) return;
        liveHomeLoading = true;
        if (!silent) RefreshList(true);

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
                    RefreshHomeIfVisible(silent);
                    TryCompleteStartupSplash(true);
                    if (startupSplash == null || !startupSplash.IsActive)
                        TrimWorkingSet();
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
                        RefreshHomeIfVisible(silent);
                    }));
                }
                catch { }
            });
        }
    }

    static readonly string[] NonPlaylistHomeSectionKeys = new string[]
    {
        "chips", "speed_dial", "keep_listening", "quick_picks", "forgotten_favorites",
        "similar_artists", "ytm_shelves", "community_charts", "moods_genres"
    };

    bool IsHomeSectionHidden(string key)
    {
        return !string.IsNullOrEmpty(key) && hiddenHomeSections.Contains(key);
    }

    void SetHomeSectionVisible(string key, bool visible)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (visible) hiddenHomeSections.Remove(key);
        else hiddenHomeSections.Add(key);
        InvalidateHomeRowsCache();
        SaveSettings();
        if (view == ViewKind.Home) RefreshList(true);
    }

    bool IsHomePlaylistsOnly()
    {
        if (IsHomeSectionHidden("playlists")) return false;
        for (int i = 0; i < NonPlaylistHomeSectionKeys.Length; i++)
            if (!IsHomeSectionHidden(NonPlaylistHomeSectionKeys[i])) return false;
        return true;
    }

    void AppendHomePlaylistsSection(List<Row> rows, bool simplifiedLayout)
    {
        List<AutoPlaylistCard> cards = new List<AutoPlaylistCard>();
        if (simplifiedLayout || IsHomePlaylistsOnly())
        {
            List<Track> likedTracks = playlists.Count > 0 ? CollectPlaylistTracks(playlists[0]) : new List<Track>();
            if (likedTracks.Count == 0 && likedSet.Count > 0)
            {
                List<Track> ltPool = new List<Track>();
                foreach (string lk in likedSet)
                {
                    Track t = ResolveTrackByKey(lk);
                    if (t != null) ltPool.Add(t);
                }
                likedTracks = CollectUniqueTracks(ltPool, null);
            }
            if (!hiddenHomeItems.Contains("col:liked"))
                cards.Add(MakeLibraryPlaylistCard("liked", "Liked", likedTracks.Count + (likedTracks.Count == 1 ? " song" : " songs"), IK.HeartFill, 0, likedTracks, null));

            List<Track> dlTracks = CollectUniqueTracks(
                onlineAll.Values.Where(x => x != null && !string.IsNullOrEmpty(x.VideoId) && dlMap.ContainsKey(x.VideoId)), null);
            if (!hiddenHomeItems.Contains("col:downloaded"))
                cards.Add(MakeLibraryPlaylistCard("downloaded", "Downloaded", dlTracks.Count + (dlTracks.Count == 1 ? " song" : " songs"), IK.Download, 1, dlTracks, null));
        }

        for (int pi = 1; pi < playlists.Count; pi++)
        {
            Playlist pl = playlists[pi];
            if (pl == null) continue;
            string plKey = "pl:" + (pl.Name ?? "");
            if (hiddenHomeItems.Contains("col:" + plKey)) continue;
            List<Track> plTracks = CollectPlaylistTracks(pl);
            string sub = (plTracks.Count == 0 && !string.IsNullOrEmpty(pl.RemoteBrowseId))
                ? "YouTube Music playlist"
                : (plTracks.Count + (plTracks.Count == 1 ? " song" : " songs"));
            cards.Add(MakeLibraryPlaylistCard(plKey, pl.Name, sub, IK.List, 5, plTracks, pl));
        }

        if (cards.Count > 0)
        {
            rows.Add(new Row { Head = "Your playlists" });
            rows.Add(new Row { IsAutoPlaylistRow = true, AutoPlaylistListMode = simplifiedLayout, AutoPlaylists = cards });
        }
    }

    static ShelfCard MakeTrackShelfCard(Track t)
    {
        return new ShelfCard
        {
            Title = t.Title,
            Sub = t.ArtistShown,
            Artist = t.ArtistShown,
            ImgKey = t.Src,
            Tracks = new List<Track> { t }
        };
    }

    static ShelfCard MakeDiscographyShelfCard(DiscographyItem di, string fallbackSub)
    {
        return new ShelfCard
        {
            Title = di.Title,
            Sub = string.IsNullOrEmpty(di.Artist) ? fallbackSub : di.Artist,
            Artist = di.Artist,
            BrowseId = di.BrowseId,
            ImgKey = !string.IsNullOrEmpty(di.ThumbUrl) ? ("url:" + di.ThumbUrl) : null
        };
    }

    Row MakeQuickPicksGridRow(List<Track> tracks)
    {
        Row qpRow = new Row();
        qpRow.IsQuickPicksGrid = true;
        qpRow.QuickPickTracks = tracks;
        qpRow.QuickPickClicked = delegate(Track qt)
        {
            if (qt != null) StartPickedTrack(qt, tracks);
        };
        qpRow.QuickPickMoreClicked = delegate(Track qt, Point screenPt)
        {
            if (qt == null) return;
            OpenTrackDrawer(qt, null, -1, delegate { StartPickedTrack(qt, tracks); });
        };
        return qpRow;
    }

    static void AppendShelfSection(List<Row> rows, string title, List<ShelfCard> cards, Action onHeaderClick)
    {
        if (cards == null || cards.Count == 0) return;
        Row hdr = new Row { Head = title };
        if (cards.Count > 3 && onHeaderClick != null)
        {
            hdr.UseArrowIcon = true;
            hdr.HeaderClicked = onHeaderClick;
        }
        rows.Add(hdr);
        rows.Add(new Row { IsCardShelf = true, Cards = cards });
    }

    void BuildHomeRows(List<Row> rows)
    {
        if (simplifiedMode)
        {
            if (!IsHomeSectionHidden("playlists"))
                AppendHomePlaylistsSection(rows, true);

            List<Track> simpleTracks = new List<Track>();
            HashSet<string> seenSimple = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < history.Count && simpleTracks.Count < 30; i++)
            {
                Track ht = ResolveTrackByKey(history[i]);
                if (ht != null && !IsHomeItemHidden(ht) && seenSimple.Add(ht.Src))
                    simpleTracks.Add(ht);
            }
            for (int i = 0; i < library.Count && simpleTracks.Count < 30; i++)
            {
                Track lt = library[i];
                if (lt != null && !IsHomeItemHidden(lt) && seenSimple.Add(lt.Src))
                    simpleTracks.Add(lt);
            }
            if (dlMap.Count > 0 && simpleTracks.Count < 30)
            {
                foreach (Track dt in onlineAll.Values)
                {
                    if (simpleTracks.Count >= 30) break;
                    if (dt != null && !string.IsNullOrEmpty(dt.VideoId) && dlMap.ContainsKey(dt.VideoId) &&
                        !IsHomeItemHidden(dt) && seenSimple.Add(dt.Src))
                        simpleTracks.Add(dt);
                }
            }
            if (simpleTracks.Count > 0)
            {
                rows.Add(new Row { Head = "Recent & library" });
                for (int i = 0; i < simpleTracks.Count; i++)
                    rows.Add(new Row { T = simpleTracks[i] });
            }
            list.EmptyText = "Simplified mode \u2022 Use Search to find and play music, or add a local folder in Settings.";
            return;
        }

        // 1. Metrolist ChipsRow (Energize, Workout, Relax, Feel good, ...)
        if (!IsHomeSectionHidden("chips"))
        {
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
        }

        if (!IsHomeSectionHidden("playlists"))
            AppendHomePlaylistsSection(rows, false);

        bool useAccountTaste = BrowserSessionService.IsAuthenticated;
        bool hasPersonalTaste = Taste.HasData || history.Count > 0 || historyEntries.Count > 0 ||
                                pinnedSpeedDial.Count > 0 || library.Count > 0 || likedSet.Count > 0;
        HashSet<string> addedHomeTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!useAccountTaste && hasPersonalTaste)
            AppendLocalTasteHomeSections(rows, addedHomeTitles);

        AppendLiveSpeedDialSection(rows, addedHomeTitles);
        AppendLiveHomeSections(rows, useAccountTaste, addedHomeTitles);

        list.EmptyText = (rows.Count == 0 && hiddenHomeSections.Count > 0)
            ? "Home sections are hidden. Manage them in Settings \u203A Content."
            : "Loading Metrolist Home feed from YouTube Music...";
    }

    void AppendLocalTasteHomeSections(List<Row> rows, HashSet<string> addedHomeTitles)
    {
        List<Track> speedCandidates = new List<Track>();
        HashSet<string> seenSpeed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string pSrc in pinnedSpeedDialOrder)
        {
            Track pt;
            if ((onlineAll.TryGetValue(pSrc, out pt) || byPath.TryGetValue(pSrc, out pt)) && !IsHomeItemHidden(pt) && seenSpeed.Add(pt.Src))
                speedCandidates.Add(pt);
        }
        foreach (string key in history)
        {
            Track ht;
            if ((onlineAll.TryGetValue(key, out ht) || byPath.TryGetValue(key, out ht)) && !IsHomeItemHidden(ht) && seenSpeed.Add(ht.Src))
                speedCandidates.Add(ht);
        }
        foreach (Track rt in recTracks)
            if (!IsHomeItemHidden(rt) && seenSpeed.Add(rt.Src)) speedCandidates.Add(rt);
        foreach (HomeSectionData sec in liveHomeSections)
        {
            foreach (OnlineItem oi in sec.Songs)
            {
                Track lt = GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId);
                if (!IsHomeItemHidden(lt) && seenSpeed.Add(lt.Src)) speedCandidates.Add(lt);
            }
        }

        // Speed Dial 3x3 HorizontalPager Grid
        HashSet<string> homeUsedTracks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<ShelfCard> pinnedSdCards = BuildPinnedSpeedDialCards(false);
        List<Track> allArtistPool = speedCandidates.Concat(library).ToList();
        List<string> topArtists = CollectHomeArtistNames(speedCandidates, 4);
        if (!IsHomeSectionHidden("speed_dial") && (pinnedSdCards.Count > 0 || speedCandidates.Count > 0))
        {
            addedHomeTitles.Add("Speed dial");
            rows.Add(new Row { Head = "Speed dial" });
            Row sdRow = new Row();
            sdRow.IsSpeedDial = true;

            List<ShelfCard> sdArtists = new List<ShelfCard>(pinnedSdCards);
            HashSet<string> pinnedArtistKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ShelfCard pc in pinnedSdCards)
            {
                if (pc == null || !pc.IsCircle) continue;
                if (!string.IsNullOrEmpty(pc.BrowseId) && pc.BrowseId != "UC_ARTIST") pinnedArtistKeys.Add(pc.BrowseId);
                if (!string.IsNullOrEmpty(pc.Artist)) pinnedArtistKeys.Add(pc.Artist);
                if (!string.IsNullOrEmpty(pc.Title)) pinnedArtistKeys.Add(pc.Title);
            }
            foreach (string aName in CollectHomeArtistNames(speedCandidates, 3).Take(3))
            {
                int unusedCnt;
                Track firstByArtist = FindArtistTrack(allArtistPool, aName, out unusedCnt);
                string chHint = (firstByArtist != null && !string.IsNullOrEmpty(firstByArtist.ChannelId))
                    ? firstByArtist.ChannelId : "UC_ARTIST";
                if (IsHomeCardHidden(chHint != "UC_ARTIST" ? chHint : "", aName)) continue;
                if (pinnedArtistKeys.Contains(aName) || (chHint != "UC_ARTIST" && pinnedArtistKeys.Contains(chHint))) continue;
                ShelfCard sdCard = new ShelfCard
                {
                    Title = ArtistAliasService.GetDisplay(aName, chHint != "UC_ARTIST" ? chHint : ""),
                    Artist = aName,
                    BrowseId = chHint,
                    IsCircle = true
                };
                PopulateArtistCardAvatar(sdCard, aName, chHint);
                sdArtists.Add(sdCard);
            }
            sdRow.SpeedDialArtists = sdArtists;
            sdRow.SpeedDialArtistClicked = OpenSpeedDialCard;

            sdRow.SpeedDialTracks = speedCandidates.Take(22).ToList();
            List<Track> sdTrackSnap = sdRow.SpeedDialTracks;
            foreach (Track st in sdTrackSnap)
                if (st != null && !string.IsNullOrEmpty(st.Src)) homeUsedTracks.Add(st.Src);
            sdRow.SpeedDialClicked = delegate(Track st) { if (st != null) StartPickedTrack(st, sdTrackSnap); };
            sdRow.RandomizeClicked = delegate
            {
                List<Track> pool = sdTrackSnap.Count > 0 ? sdTrackSnap : speedCandidates;
                if (pool.Count > 0) StartPickedTrack(pool[rnd.Next(pool.Count)], sdTrackSnap);
            };
            rows.Add(sdRow);
        }

        // Keep listening Carousel
        if (!IsHomeSectionHidden("keep_listening") && (speedCandidates.Count > 0 || topArtists.Count > 0))
        {
            List<ShelfCard> keepCards = new List<ShelfCard>();
            foreach (string aName in topArtists.Take(4))
            {
                if (IsHomeCardHidden("", aName)) continue;
                int songCnt;
                Track firstByArtist = FindArtistTrack(allArtistPool, aName, out songCnt);
                string chHint = (firstByArtist != null && !string.IsNullOrEmpty(firstByArtist.ChannelId) && firstByArtist.ChannelId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
                    ? firstByArtist.ChannelId : "UC_ARTIST";
                ShelfCard ac = new ShelfCard
                {
                    Title = aName,
                    Sub = ResolveCachedArtistAudience(aName, chHint),
                    Artist = aName,
                    BrowseId = chHint,
                    IsCircle = true,
                    Tracks = allArtistPool.Where(x => TrackMatchesArtist(x, aName)).ToList()
                };
                PopulateArtistCardAvatar(ac, aName, chHint);
                if (string.IsNullOrEmpty(ac.Sub) && !ac.ImgPending && !HasCachedArtistAudience(aName))
                    QueueArtistAvatarResolve(aName, chHint == "UC_ARTIST" ? "" : chHint);
                keepCards.Add(ac);
            }
            foreach (Track kt in speedCandidates.Take(6))
            {
                if (keepCards.Count >= 9) break;
                if (!IsHomeItemHidden(kt)) keepCards.Add(MakeTrackShelfCard(kt));
            }
            if (keepCards.Count > 0)
            {
                addedHomeTitles.Add("Keep listening");
                AppendShelfSection(rows, "Keep listening", keepCards, delegate { backView = ViewKind.Home; SetView(ViewKind.History); });
            }
        }

        // Quick picks 4-Row Horizontal Grid
        List<Track> qpPool = new List<Track>();
        HashSet<string> qpSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Track rt in lastPlayedRelatedSongs)
            if (rt != null && !IsHomeItemHidden(rt) && qpSeen.Add(rt.Src)) qpPool.Add(rt);
        foreach (Track ct in speedCandidates)
            if (ct != null && !IsHomeItemHidden(ct) && qpSeen.Add(ct.Src)) qpPool.Add(ct);
        foreach (HomeSectionData sec in liveHomeSections)
        {
            if (sec == null || sec.Songs == null || !string.Equals(sec.Title, "Quick picks", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (OnlineItem oi in sec.Songs)
            {
                Track lt = GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId);
                if (lt != null && !IsHomeItemHidden(lt) && qpSeen.Add(lt.Src)) qpPool.Add(lt);
            }
        }
        foreach (Track rt in recTracks)
            if (rt != null && !IsHomeItemHidden(rt) && qpSeen.Add(rt.Src)) qpPool.Add(rt);
        if (qpPool.Count < 12)
        {
            foreach (HomeSectionData sec in liveHomeSections)
            {
                if (sec == null || sec.Songs == null) continue;
                foreach (OnlineItem oi in sec.Songs)
                {
                    Track lt = GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId);
                    if (lt != null && !IsHomeItemHidden(lt) && qpSeen.Add(lt.Src)) qpPool.Add(lt);
                    if (qpPool.Count >= 12) break;
                }
                if (qpPool.Count >= 12) break;
            }
        }
        if (qpPool.Count < 8)
        {
            foreach (Track lt in library)
            {
                if (lt != null && !IsHomeItemHidden(lt) && qpSeen.Add(lt.Src)) qpPool.Add(lt);
                if (qpPool.Count >= 8) break;
            }
        }
        if (!IsHomeSectionHidden("quick_picks") && qpPool.Count > 0)
        {
            addedHomeTitles.Add("Quick picks");
            List<Track> qpTracks = qpPool.Take(16).ToList();
            foreach (Track qt in qpTracks)
                if (qt != null && !string.IsNullOrEmpty(qt.Src)) homeUsedTracks.Add(qt.Src);
            rows.Add(new Row { Head = "Quick picks", PlayAllClicked = delegate { StartQueue(qpTracks, 0, false); } });
            rows.Add(MakeQuickPicksGridRow(qpTracks));
        }

        // Forgotten favorites Carousel
        if (!IsHomeSectionHidden("forgotten_favorites") && history.Count > 10)
        {
            List<Track> ffTracks = new List<Track>();
            List<ShelfCard> ffCards = new List<ShelfCard>();
            foreach (string hk in history.Skip(6))
            {
                Track ht = ResolveTrackByKey(hk);
                if (ht == null || homeUsedTracks.Contains(ht.Src)) continue;
                homeUsedTracks.Add(ht.Src);
                ffTracks.Add(ht);
                ffCards.Add(MakeTrackShelfCard(ht));
                if (ffCards.Count >= 12) break;
            }
            if (ffCards.Count > 0 && addedHomeTitles.Add("Forgotten favorites"))
            {
                List<Track> ffList = ffTracks;
                AppendShelfSection(rows, "Forgotten favorites", ffCards, delegate { OpenHomeSectionPage("Forgotten favorites", null, ffList, ViewKind.Home); });
            }
        }

        // "From the community" Playlists Carousel
        if (!IsHomeSectionHidden("community_charts") && homeCommunityPlaylists.Count > 0 && addedHomeTitles.Add("From the community"))
        {
            List<ShelfCard> commCards = new List<ShelfCard>();
            foreach (DiscographyItem cp in homeCommunityPlaylists)
                if (!IsHomeCardHidden(cp.BrowseId, cp.Title))
                    commCards.Add(MakeDiscographyShelfCard(cp, "Community playlist"));
            List<ShelfCard> commSnap = new List<ShelfCard>(commCards);
            AppendShelfSection(rows, "From the community", commCards, delegate { OpenHomeSectionPage("From the community", commSnap, null, ViewKind.Home); });
        }

        // "Similar to [Artist]" Carousels
        if (!IsHomeSectionHidden("similar_artists"))
        {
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
                    foreach (Track st in hsTracks.Take(10))
                        simCards.Add(MakeTrackShelfCard(st));
                }
                if (simCards.Count < 4)
                {
                    HashSet<string> seenSimCard = new HashSet<string>(simCards.Select(c => c.Title + "|" + c.BrowseId), StringComparer.OrdinalIgnoreCase);
                    if (hs.SimilarTracks != null)
                    {
                        foreach (Track st in hs.SimilarTracks)
                        {
                            if (simCards.Count >= 12) break;
                            if (seenSimCard.Add(st.Title + "|")) simCards.Add(MakeTrackShelfCard(st));
                        }
                    }
                    foreach (Track st in hsTracks)
                    {
                        if (simCards.Count >= 10) break;
                        if (seenSimCard.Add(st.Title + "|")) simCards.Add(MakeTrackShelfCard(st));
                    }
                }
                if (simCards.Count > 0)
                    rows.Add(new Row { IsCardShelf = true, Cards = simCards });
            }
        }
    }

    void AppendLiveSpeedDialSection(List<Row> rows, HashSet<string> addedHomeTitles)
    {
        if (IsHomeSectionHidden("speed_dial") || homeMoodChip >= 0 || addedHomeTitles.Contains("Speed dial"))
            return;

        List<ShelfCard> sdCards = BuildPinnedSpeedDialCards(true);
        HashSet<string> seenSdCards = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<Track> livePool = new List<Track>();
        HashSet<string> seenLiveTracks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int pi = 0; pi < sdCards.Count; pi++)
        {
            ShelfCard pc = sdCards[pi];
            if (pc == null) continue;
            if (pc.IsCircle)
            {
                if (!string.IsNullOrEmpty(pc.BrowseId) && pc.BrowseId != "UC_ARTIST") seenSdCards.Add(pc.BrowseId);
                if (!string.IsNullOrEmpty(pc.Artist)) seenSdCards.Add(pc.Artist);
                if (!string.IsNullOrEmpty(pc.Title)) seenSdCards.Add(pc.Title);
            }
            else if (!string.IsNullOrEmpty(pc.CollectionKey)) seenSdCards.Add("col:" + pc.CollectionKey);
            else if (!string.IsNullOrEmpty(pc.PinKey)) seenLiveTracks.Add(pc.PinKey);
        }

        foreach (HomeSectionData sec in liveHomeSections)
        {
            if (sec == null) continue;
            foreach (DiscographyItem di in sec.Cards)
            {
                if (di == null || string.IsNullOrEmpty(di.Title) || IsHomeCardHidden(di.BrowseId, di.Title)) continue;
                string ck = !string.IsNullOrEmpty(di.BrowseId) ? di.BrowseId : di.Title;
                if (seenSdCards.Add(ck)) sdCards.Add(MakeDiscographyShelfCard(di, di.Artist));
            }
            foreach (OnlineItem oi in sec.Songs)
            {
                Track lt = GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId);
                if (!IsHomeItemHidden(lt) && seenLiveTracks.Add(lt.Src)) livePool.Add(lt);
            }
        }
        foreach (DiscographyItem cp in homeChartPlaylists)
        {
            if (cp == null || string.IsNullOrEmpty(cp.Title) || IsHomeCardHidden(cp.BrowseId, cp.Title)) continue;
            string ck = !string.IsNullOrEmpty(cp.BrowseId) ? cp.BrowseId : cp.Title;
            if (seenSdCards.Add(ck)) sdCards.Add(MakeDiscographyShelfCard(cp, cp.Artist));
        }
        foreach (Track trk in homeTrendingTracks)
        {
            if (trk != null && !IsHomeItemHidden(trk) && seenLiveTracks.Add(trk.Src))
                livePool.Add(trk);
        }

        if (sdCards.Count == 0 && livePool.Count == 0) return;

        addedHomeTitles.Add("Speed dial");
        List<ShelfCard> snapCards = new List<ShelfCard>(sdCards);
        List<Track> snapTracks = new List<Track>(livePool);
        Row sdHdr = new Row { Head = "Speed dial" };
        if (sdCards.Count + livePool.Count > 3)
        {
            sdHdr.UseArrowIcon = true;
            sdHdr.HeaderClicked = delegate { OpenHomeSectionPage("Speed dial", snapCards, snapTracks, ViewKind.Home); };
        }
        rows.Add(sdHdr);
        Row sdRow = new Row();
        sdRow.IsSpeedDial = true;
        sdRow.SpeedDialArtists = sdCards.Take(16).ToList();
        sdRow.SpeedDialTracks = livePool.Take(Math.Max(0, 16 - sdRow.SpeedDialArtists.Count)).ToList();
        List<Track> sdPoolSnap = sdRow.SpeedDialTracks;
        sdRow.SpeedDialArtistClicked = OpenSpeedDialCard;
        sdRow.SpeedDialClicked = delegate(Track st) { if (st != null) StartPickedTrack(st, sdPoolSnap); };
        sdRow.RandomizeClicked = delegate
        {
            List<Track> pool = sdPoolSnap.Count > 0 ? sdPoolSnap : livePool;
            if (pool.Count > 0) StartPickedTrack(pool[rnd.Next(pool.Count)], sdPoolSnap);
            else if (sdCards.Count > 0) OpenSpeedDialCard(sdCards[rnd.Next(sdCards.Count)]);
        };
        rows.Add(sdRow);
    }

    void AppendLiveHomeSections(List<Row> rows, bool useAccountTaste, HashSet<string> addedHomeTitles)
    {
        bool hasLiveTrending = liveHomeSections.Any(s => s != null && !string.IsNullOrEmpty(s.Title) && s.Title.IndexOf("Trending", StringComparison.OrdinalIgnoreCase) >= 0);
        if (!IsHomeSectionHidden("community_charts") && !useAccountTaste && homeTrendingTracks.Count > 0 && !hasLiveTrending && addedHomeTitles.Add("Trending"))
        {
            List<Track> trList = homeTrendingTracks.Where(t => !IsHomeItemHidden(t)).Take(12).ToList();
            List<ShelfCard> trCards = new List<ShelfCard>();
            foreach (Track trk in trList) trCards.Add(MakeTrackShelfCard(trk));
            AppendShelfSection(rows, "Trending", trCards, delegate { OpenHomeSectionPage("Trending", null, trList, ViewKind.Home); });
        }
        if (!IsHomeSectionHidden("community_charts") && !useAccountTaste && homeChartPlaylists.Count > 0 && addedHomeTitles.Add("Charts & playlists"))
        {
            List<ShelfCard> chCards = new List<ShelfCard>();
            foreach (DiscographyItem cp in homeChartPlaylists)
                if (!IsHomeCardHidden(cp.BrowseId, cp.Title))
                    chCards.Add(MakeDiscographyShelfCard(cp, cp.Artist));
            List<ShelfCard> chSnap = new List<ShelfCard>(chCards);
            AppendShelfSection(rows, "Charts & playlists", chCards, delegate { OpenHomeSectionPage("Charts & playlists", chSnap, null, ViewKind.Home); });
        }

        int liveRendered = 0;
        bool moodGridAdded = false;
        Action appendMoodGrid = delegate
        {
            if (IsHomeSectionHidden("moods_genres") || moodGridAdded || liveMoodsAndGenres.Count == 0) return;
            moodGridAdded = true;
            rows.Add(new Row { Head = "Moods & genres" });
            Row mgRow = new Row();
            mgRow.IsMoodGrid = true;
            mgRow.MoodItems = liveMoodsAndGenres.Take(16).ToList();
            mgRow.MoodClicked = delegate(MoodAndGenreItem item)
            {
                if (item != null && !string.IsNullOrEmpty(item.Title))
                    OpenBrowsePage(item.Title, item.BrowseId, item.Params, ViewKind.Home);
            };
            rows.Add(mgRow);
        };
        foreach (HomeSectionData sec in liveHomeSections)
        {
            string secTitleTrim = sec != null && sec.Title != null ? sec.Title.Trim() : "";
            if (string.Equals(secTitleTrim, "Quick picks", StringComparison.OrdinalIgnoreCase))
            { if (IsHomeSectionHidden("quick_picks")) continue; }
            else if (string.Equals(secTitleTrim, "Keep listening", StringComparison.OrdinalIgnoreCase))
            { if (IsHomeSectionHidden("keep_listening")) continue; }
            else if (string.Equals(secTitleTrim, "Forgotten favorites", StringComparison.OrdinalIgnoreCase))
            { if (IsHomeSectionHidden("forgotten_favorites")) continue; }
            else if (string.Equals(secTitleTrim, "Speed dial", StringComparison.OrdinalIgnoreCase))
            { if (IsHomeSectionHidden("speed_dial")) continue; }
            else if (secTitleTrim.IndexOf("Trending", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     secTitleTrim.IndexOf("Chart", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     secTitleTrim.IndexOf("community", StringComparison.OrdinalIgnoreCase) >= 0)
            { if (IsHomeSectionHidden("community_charts")) continue; }
            else if (IsHomeSectionHidden("ytm_shelves")) continue;

            List<Track> allSecTracks = new List<Track>();
            foreach (OnlineItem oi in sec.Songs)
            {
                Track st = GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId);
                if (!IsHomeItemHidden(st)) allSecTracks.Add(st);
            }
            List<Track> secTracks = allSecTracks.Take(16).ToList();

            List<ShelfCard> cards = new List<ShelfCard>();
            foreach (DiscographyItem di in sec.Cards)
                if (!IsHomeCardHidden(di.BrowseId, di.Title))
                    cards.Add(MakeDiscographyShelfCard(di, di.Artist));
            if (cards.Count == 0 && secTracks.Count == 0) continue;
            if (!string.IsNullOrEmpty(sec.Title) && !addedHomeTitles.Add(sec.Title.Trim())) continue;

            HomeSectionData capSec = sec;
            List<Track> capAllLive = allSecTracks;
            if (secTracks.Count >= 4 && cards.Count == 0)
            {
                List<Track> qpLive = secTracks;
                rows.Add(new Row
                {
                    Head = sec.Title,
                    UseArrowIcon = true,
                    HeaderClicked = delegate
                    {
                        if (!string.IsNullOrEmpty(capSec.BrowseId))
                            OpenBrowsePage(capSec.Title, capSec.BrowseId, capSec.BrowseParams, ViewKind.Home, null, capAllLive);
                        else
                            OpenHomeSectionPage(capSec.Title, null, capAllLive, ViewKind.Home);
                    },
                    PlayAllClicked = delegate { StartQueue(qpLive, 0, false); }
                });
                rows.Add(MakeQuickPicksGridRow(qpLive));
            }
            else
            {
                foreach (Track st in secTracks) cards.Add(MakeTrackShelfCard(st));
                List<ShelfCard> capCards = new List<ShelfCard>(cards);
                AppendShelfSection(rows, sec.Title, cards, delegate
                {
                    if (!string.IsNullOrEmpty(capSec.BrowseId))
                        OpenBrowsePage(capSec.Title, capSec.BrowseId, capSec.BrowseParams, ViewKind.Home, capCards, capAllLive);
                    else
                        OpenHomeSectionPage(capSec.Title, capCards, capAllLive, ViewKind.Home);
                });
            }

            liveRendered++;
            if (liveRendered == 4) appendMoodGrid();
        }
        appendMoodGrid();
    }
}
