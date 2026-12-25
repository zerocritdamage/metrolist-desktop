using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

partial class AppWindow
{
    void BuildCollectionRows(List<Row> rows, Func<Track, bool> match, StringComparer cmp, out string countText)
    {
        bool isTop100 = string.Equals(colKey, "top100", StringComparison.OrdinalIgnoreCase);
        string[] sortOpts = isTop100
            ? new string[] { "All time", "Past 24 hours", "Past week", "Past month", "Past year" }
            : new string[] { "Playlist order", "Title", "Artist", "Duration" };
        if (colSortIdx < 0 || colSortIdx >= sortOpts.Length) colSortIdx = 0;

        List<Track> allTracks = ResolveCollectionTracks(colKey, colPlaylist, isTop100 ? colSortIdx : 0);
        int totalCount = allTracks.Count;
        bool canReorder = (colPlaylist != null || (string.Equals(colKey, "liked", StringComparison.OrdinalIgnoreCase) && playlists.Count > 0)) && totalCount >= 1;
        if (!canReorder && colReorderMode) colReorderMode = false;

        string cq = (colSearchQuery ?? "").Trim();
        List<Track> filtered = new List<Track>();
        foreach (Track t in allTracks)
        {
            if (t == null) continue;
            if (!colReorderMode && !match(t)) continue;
            if (!colReorderMode && cq.Length > 0 && !Has(t.Title, cq) && !Has(t.ArtistShown, cq) && !Has(t.Album, cq)) continue;
            filtered.Add(t);
        }

        if (!colReorderMode)
        {
            if (isTop100)
            {
                if (!colSortDesc) filtered.Reverse();
            }
            else if (colSortIdx == 1)
            {
                filtered.Sort(delegate(Track a, Track b) { return colSortDesc ? cmp.Compare(b.Title, a.Title) : cmp.Compare(a.Title, b.Title); });
            }
            else if (colSortIdx == 2)
            {
                filtered.Sort(delegate(Track a, Track b) { return colSortDesc ? cmp.Compare(b.ArtistShown, a.ArtistShown) : cmp.Compare(a.ArtistShown, b.ArtistShown); });
            }
            else if (colSortIdx == 3)
            {
                filtered.Sort(delegate(Track a, Track b) { return colSortDesc ? b.Dur.CompareTo(a.Dur) : a.Dur.CompareTo(b.Dur); });
            }
            else if (!colSortDesc)
            {
                filtered.Reverse();
            }
        }

        List<Track> playSnap = new List<Track>(filtered);
        string coverKey = GetCollectionCoverImgKey(colKey, colPlaylist, allTracks);
        string[] collageKeys = GetCollectionCoverCollageKeys(colKey, colPlaylist, allTracks);
        rows.Add(new Row
        {
            IsCollectionHeader = true,
            Head = colTitle,
            Sub = totalCount + (totalCount == 1 ? " song" : " songs"),
            CollectionArtStyle = colArtStyle,
            CollectionIcon = colIcon,
            CollectionAuthor = colPlaylist != null ? "You" : "",
            ImgKey = coverKey,
            CollectionCollageKeys = collageKeys,
            CollectionShowActions = playSnap.Count > 0,
            CollectionCompactSearch = colSearchOpen,
            ColShuffleClicked = delegate { if (playSnap.Count > 0) StartQueue(playSnap, 0, true); },
            ColPlayAllClicked = delegate { if (playSnap.Count > 0) StartQueue(playSnap, 0, false); }
        });

        if (!colSearchOpen)
        {
            Row toolRow = new Row();
            toolRow.IsLibraryToolbar = true;
            toolRow.LibHideViewToggle = true;
            toolRow.LibShowReorder = canReorder;
            toolRow.LibReorderMode = colReorderMode;
            toolRow.LibSortLabel = sortOpts[colSortIdx];
            toolRow.LibSortDesc = colSortDesc;
            toolRow.LibSearchActive = false;
            toolRow.LibSortClickedAt = delegate(Rectangle bounds)
            {
                Rectangle anchor = RectangleToClient(list.RectangleToScreen(bounds));
                EnsureSelectionMenuOverlay().ShowMenu(this, anchor, sortOpts, colSortIdx, delegate(int idx)
                {
                    colSortIdx = idx;
                    RefreshList(true);
                });
            };
            toolRow.LibSortDirClicked = delegate
            {
                colSortDesc = !colSortDesc;
                RefreshList(true);
            };
            toolRow.LibReorderClicked = delegate
            {
                colReorderMode = !colReorderMode;
                if (colReorderMode)
                {
                    colSearchOpen = false;
                    colSearchQuery = "";
                    colSortIdx = 0;
                    colSortDesc = true;
                }
                RefreshList(true);
                LayoutAll();
            };
            toolRow.LibSearchClicked = delegate
            {
                ToggleCollectionSearch(true);
            };
            rows.Add(toolRow);
        }
        else
        {
            rows.Add(new Row { IsLibrarySearchSpacer = true });
        }

        foreach (Track t in filtered)
            rows.Add(new Row { T = t, CardGroupStyle = 1 });

        countText = "";
        list.EmptyText = "";
    }

    void OpenAddSongSheet()
    {
        if (colPlaylist == null) return;
        EnsureAddSongSheet().ShowSheet(this, colPlaylist.Paths);
    }

    void BuildLibraryRows(List<Row> rows, string q, Func<Track, bool> match, StringComparer cmp, out string countText)
    {
        string effQ = !string.IsNullOrWhiteSpace(librarySearchQuery) ? librarySearchQuery.Trim() : (q ?? "").Trim();
        Func<Track, bool> libMatch = delegate(Track t)
        {
            if (t == null) return false;
            if (!match(t)) return false;
            if (effQ.Length == 0) return true;
            return Has(t.Title, effQ) || Has(t.Artist, effQ) || Has(t.Album, effQ);
        };

        // 1. Type dropdown + Sort + Search + List/Grid Toolbar
        string[] typeOpts = new string[] { "All", "Tracks", "Playlists", "Artists", "Albums", "Podcasts" };
        int selTypeIdx = (libraryFilterChip >= 0 && libraryFilterChip <= 4) ? (libraryFilterChip + 1) : 0;
        string[] sortOpts;
        if (libraryFilterChip == 0)
            sortOpts = new string[] { "Date added", "Name", "Artist" };
        else if (libraryFilterChip == 2 || libraryFilterChip == 3)
            sortOpts = new string[] { "Songs in library", "Name" };
        else if (libraryFilterChip == 4)
            sortOpts = new string[] { "Date added", "Name" };
        else
            sortOpts = new string[] { "Date added", "Name", "Song count" };
        int effSortIdx = (librarySortIdx >= 0 && librarySortIdx < sortOpts.Length) ? librarySortIdx : 0;
        Row toolRow = new Row();
        toolRow.IsLibraryToolbar = true;
        toolRow.LibHideViewToggle = (libraryFilterChip == 0 || libraryFilterChip == 4);
        toolRow.LibTypeLabel = typeOpts[selTypeIdx];
        toolRow.LibTypeActive = libraryFilterChip >= 0;
        Action<int> pickType = delegate(int idx)
        {
            int nf = idx == 0 ? -1 : (idx - 1);
            if (libraryFilterChip == nf) return;
            libraryFilterChip = nf;
            RefreshList(false);
            if (list != null) list.AnimateEnter();
        };
        toolRow.LibTypeClickedAt = delegate(Rectangle bounds)
        {
            Rectangle anchor = RectangleToClient(list.RectangleToScreen(bounds));
            EnsureSelectionMenuOverlay().ShowMenu(this, anchor, typeOpts, selTypeIdx, pickType);
        };
        toolRow.LibTypeClicked = delegate
        {
            OpenChoiceDrawer("Library type", typeOpts, null, selTypeIdx, pickType);
        };
        toolRow.LibSortLabel = sortOpts[effSortIdx];
        toolRow.LibSortDesc = librarySortDesc;
        toolRow.LibSearchActive = librarySearchOpen;
        toolRow.LibGridView = libraryGridView;
        Action<int> pickSort = delegate(int idx)
        {
            librarySortIdx = idx;
            RefreshList(false);
        };
        toolRow.LibSortClickedAt = delegate(Rectangle bounds)
        {
            Rectangle anchor = RectangleToClient(list.RectangleToScreen(bounds));
            EnsureSelectionMenuOverlay().ShowMenu(this, anchor, sortOpts, effSortIdx, pickSort);
        };
        toolRow.LibSortClicked = delegate
        {
            OpenChoiceDrawer("Sort by", sortOpts, null, effSortIdx, pickSort);
        };
        toolRow.LibSortDirClicked = delegate
        {
            librarySortDesc = !librarySortDesc;
            RefreshList(false);
        };
        toolRow.LibSearchClicked = delegate
        {
            ToggleLibrarySearch(!librarySearchOpen);
        };
        toolRow.LibViewModeClicked = delegate(bool isGrid)
        {
            if (libraryGridView == isGrid) return;
            libraryGridView = isGrid;
            SaveSettings();
            RefreshList(false);
            if (list != null) list.AnimateEnter();
        };
        rows.Add(toolRow);
        if (librarySearchOpen)
            rows.Add(new Row { IsLibrarySearchSpacer = true });

        // 3. Overview (-1) or Playlists (1): 5 Illustrated Auto-Playlists + User Playlists
        if (libraryFilterChip < 0 || libraryFilterChip == 1)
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

            List<Track> dlTracks = CollectUniqueTracks(
                onlineAll.Values.Where(x => x != null && !string.IsNullOrEmpty(x.VideoId) && dlMap.ContainsKey(x.VideoId)), null);

            List<Track> top100Pool = new List<Track>();
            foreach (KeyValuePair<string, int> kv in Taste.TopPlayedSources(100))
            {
                Track t = ResolveTrackByKey(kv.Key);
                if (t != null) top100Pool.Add(t);
            }
            List<Track> top100Tracks = CollectUniqueTracks(top100Pool, null);

            List<Track> cachedTracks = CollectUniqueTracks(
                onlineAll.Values.Where(x => x != null && !string.IsNullOrEmpty(x.VideoId) && cacheMap.ContainsKey(x.VideoId)), null);

            List<Track> uploadedTracks = CollectUniqueTracks(library, null);

            List<AutoPlaylistCard> cards = new List<AutoPlaylistCard>();
            string uploadedSub = uploadedTracks.Count > 0
                ? (uploadedTracks.Count + (uploadedTracks.Count == 1 ? " offline song" : " offline songs"))
                : "Your uploaded songs";
            if (libraryFilterChip < 0)
            {
                if (!hiddenHomeItems.Contains("col:liked")) cards.Add(MakeLibraryPlaylistCard("liked", "Liked", "Favorite songs", IK.HeartFill, 0, likedTracks, null));
                if (!hiddenHomeItems.Contains("col:downloaded")) cards.Add(MakeLibraryPlaylistCard("downloaded", "Downloaded", "Offline songs", IK.Download, 1, dlTracks, null));
                if (!hiddenHomeItems.Contains("col:top100")) cards.Add(MakeLibraryPlaylistCard("top100", "My top 100", "Your top songs", IK.TrendingUp, 2, top100Tracks, null));
                if (!hiddenHomeItems.Contains("col:cached")) cards.Add(MakeLibraryPlaylistCard("cached", "Cached", "Cached songs", IK.Cached, 3, cachedTracks, null));
                if (!hiddenHomeItems.Contains("col:uploaded")) cards.Add(MakeLibraryPlaylistCard("uploaded", "Uploaded", uploadedSub, IK.CloudUpload, 4, uploadedTracks, null));
            }
            else
            {
                if (!hiddenHomeItems.Contains("col:liked")) cards.Add(MakeLibraryPlaylistCard("liked", "Liked", likedTracks.Count + (likedTracks.Count == 1 ? " song" : " songs"), IK.HeartFill, 0, likedTracks, null));
            }

            List<Playlist> userPlaylists = new List<Playlist>();
            for (int pi = 1; pi < playlists.Count; pi++)
                if (playlists[pi] != null) userPlaylists.Add(playlists[pi]);

            if (effSortIdx == 1)
                userPlaylists.Sort(delegate(Playlist a, Playlist b) { return librarySortDesc ? string.Compare(b.Name, a.Name, StringComparison.OrdinalIgnoreCase) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            else if (effSortIdx == 2)
                userPlaylists.Sort(delegate(Playlist a, Playlist b) { return librarySortDesc ? b.Paths.Count.CompareTo(a.Paths.Count) : a.Paths.Count.CompareTo(b.Paths.Count); });
            else if (!librarySortDesc)
                userPlaylists.Reverse();

            foreach (Playlist pl in userPlaylists)
            {
                string plKey = "pl:" + (pl.Name ?? "");
                if (hiddenHomeItems.Contains("col:" + plKey)) continue;
                List<Track> plTracks = CollectPlaylistTracks(pl);
                string sub = (plTracks.Count == 0 && !string.IsNullOrEmpty(pl.RemoteBrowseId))
                    ? "YouTube Music playlist"
                    : (plTracks.Count + (plTracks.Count == 1 ? " song" : " songs"));
                cards.Add(MakeLibraryPlaylistCard(plKey, pl.Name, sub, IK.List, 5, plTracks, pl));
            }

            if (effQ.Length > 0)
            {
                cards = cards.Where(c => Has(c.Title, effQ) || Has(c.Subtitle, effQ)).ToList();
            }

            if (cards.Count > 0)
            {
                Row autoRow = new Row();
                autoRow.IsAutoPlaylistRow = true;
                autoRow.AutoPlaylistListMode = !libraryGridView;
                autoRow.AutoPlaylists = cards;
                autoRow.AutoPlaylistClicked = delegate(int fIdx) { libraryFilterChip = fIdx; RefreshList(false); if (list != null) list.AnimateEnter(); };
                rows.Add(autoRow);
            }

            countText = cards.Count + (cards.Count == 1 ? " item" : " items");
            list.EmptyText = effQ.Length > 0 ? "No matching playlists." : "Your library is empty.";
            return;
        }

        // 4. Tracks tab (0)
        if (libraryFilterChip == 0)
        {
            List<Track> allTracks = CollectAllLibraryTracks(libMatch);
            if (effSortIdx == 1)
                allTracks.Sort(delegate(Track a, Track b) { return librarySortDesc ? cmp.Compare(b.Title, a.Title) : cmp.Compare(a.Title, b.Title); });
            else if (effSortIdx == 2)
                allTracks.Sort(delegate(Track a, Track b) { return librarySortDesc ? cmp.Compare(b.ArtistShown, a.ArtistShown) : cmp.Compare(a.ArtistShown, b.ArtistShown); });
            else if (!librarySortDesc)
                allTracks.Reverse();

            if (allTracks.Count > 0)
            {
                List<Track> playAll = allTracks;
                rows.Add(new Row
                {
                    IsSectionActions = true,
                    SectionPlayClicked = delegate { StartQueue(playAll, 0, false); },
                    SectionShuffleClicked = delegate { StartQueue(playAll, 0, true); }
                });
                foreach (Track t in allTracks) rows.Add(new Row { T = t });
            }
            countText = allTracks.Count + (allTracks.Count == 1 ? " song" : " songs");
            list.EmptyText = effQ.Length > 0 ? "No matching songs." : "No saved, liked, or local tracks yet.";
            return;
        }

        // 5. Artists tab (2)
        if (libraryFilterChip == 2)
        {
            Dictionary<string, List<Track>> byArtist = new Dictionary<string, List<Track>>(StringComparer.OrdinalIgnoreCase);
            foreach (Track t in CollectAllLibraryTracks(libMatch))
            {
                string an = (t.ArtistShown ?? "").Trim();
                if (string.IsNullOrEmpty(an)) continue;
                List<Track> listAt;
                if (!byArtist.TryGetValue(an, out listAt))
                {
                    listAt = new List<Track>();
                    byArtist[an] = listAt;
                }
                listAt.Add(t);
            }

            List<KeyValuePair<string, List<Track>>> artistEntries = new List<KeyValuePair<string, List<Track>>>(byArtist);
            if (effSortIdx == 1)
                artistEntries.Sort(delegate(KeyValuePair<string, List<Track>> a, KeyValuePair<string, List<Track>> b) { return librarySortDesc ? cmp.Compare(b.Key, a.Key) : cmp.Compare(a.Key, b.Key); });
            else
                artistEntries.Sort(delegate(KeyValuePair<string, List<Track>> a, KeyValuePair<string, List<Track>> b) { return librarySortDesc ? b.Value.Count.CompareTo(a.Value.Count) : a.Value.Count.CompareTo(b.Value.Count); });

            Dictionary<string, SyncedArtistInfo> syncedById = new Dictionary<string, SyncedArtistInfo>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, SyncedArtistInfo> syncedByName = new Dictionary<string, SyncedArtistInfo>(StringComparer.OrdinalIgnoreCase);
            HashSet<SyncedArtistInfo> matchedSynced = new HashSet<SyncedArtistInfo>();
            for (int i = 0; i < syncedAccountArtists.Count; i++)
            {
                SyncedArtistInfo sa = syncedAccountArtists[i];
                if (sa == null) continue;
                if (!string.IsNullOrEmpty(sa.ChannelId) && !syncedById.ContainsKey(sa.ChannelId))
                    syncedById[sa.ChannelId] = sa;
                if (!string.IsNullOrEmpty(sa.Name) && !syncedByName.ContainsKey(sa.Name))
                    syncedByName[sa.Name] = sa;
            }

            List<ShelfCard> artistCards = new List<ShelfCard>();
            foreach (KeyValuePair<string, List<Track>> kv in artistEntries)
            {
                Track rep = kv.Value[0];
                string cid = !string.IsNullOrEmpty(rep.ChannelId) ? rep.ChannelId : "";
                SyncedArtistInfo saMatch = null;
                if (!string.IsNullOrEmpty(cid)) syncedById.TryGetValue(cid, out saMatch);
                if (saMatch == null && !string.IsNullOrEmpty(kv.Key)) syncedByName.TryGetValue(kv.Key, out saMatch);
                if (saMatch != null) matchedSynced.Add(saMatch);

                string useCid = !string.IsNullOrEmpty(cid) ? cid
                    : (saMatch != null && !string.IsNullOrEmpty(saMatch.ChannelId) ? saMatch.ChannelId : "UC_ARTIST");
                string imgKey = (saMatch != null && !string.IsNullOrEmpty(saMatch.ThumbUrl))
                    ? ("url:" + saMatch.ThumbUrl)
                    : rep.Src;

                artistCards.Add(new ShelfCard
                {
                    Title = kv.Key,
                    Sub = kv.Value.Count + (kv.Value.Count == 1 ? " song in library" : " songs in library"),
                    Artist = kv.Key,
                    BrowseId = useCid,
                    IsCircle = true,
                    ImgKey = imgKey,
                    Tracks = kv.Value
                });
            }

            for (int i = 0; i < syncedAccountArtists.Count; i++)
            {
                SyncedArtistInfo sa = syncedAccountArtists[i];
                if (sa == null || string.IsNullOrEmpty(sa.Name) || matchedSynced.Contains(sa)) continue;
                artistCards.Add(new ShelfCard
                {
                    Title = sa.Name,
                    Sub = !string.IsNullOrEmpty(sa.SubscriberText) ? sa.SubscriberText : "Subscribed artist",
                    Artist = sa.Name,
                    BrowseId = !string.IsNullOrEmpty(sa.ChannelId) ? sa.ChannelId : "UC_ARTIST",
                    IsCircle = true,
                    ImgKey = !string.IsNullOrEmpty(sa.ThumbUrl) ? ("url:" + sa.ThumbUrl) : null
                });
            }

            if (artistCards.Count > 0)
            {
                if (libraryGridView)
                {
                    rows.Add(new Row { IsCardGrid = true, Cards = artistCards });
                }
                else
                {
                    foreach (ShelfCard sc in artistCards)
                    {
                        ShelfCard cap = sc;
                        rows.Add(new Row
                        {
                            IsYTItem = true,
                            CardGroupStyle = 0,
                            YTItem = new SearchYTItem
                            {
                                Kind = 3,
                                Title = cap.Title,
                                Subtitle = cap.Sub,
                                Artist = cap.Artist,
                                Id = cap.BrowseId,
                                ThumbUrl = cap.ImgKey
                            },
                            YTItemClicked = delegate(SearchYTItem clicked)
                            {
                                string realCid = (cap.BrowseId != "UC_ARTIST") ? cap.BrowseId : "";
                                OpenArtistPage(cap.Title, realCid, null, true);
                            }
                        });
                    }
                }
            }
            countText = artistCards.Count + (artistCards.Count == 1 ? " artist" : " artists");
            list.EmptyText = effQ.Length > 0 ? "No matching artists." : "No artists in library yet.";
            return;
        }

        // 6. Albums tab (3)
        if (libraryFilterChip == 3)
        {
            Dictionary<string, List<Track>> byAlbum = new Dictionary<string, List<Track>>(StringComparer.OrdinalIgnoreCase);
            foreach (Track t in CollectAllLibraryTracks(libMatch))
            {
                string al = (t.Album ?? "").Trim();
                if (string.IsNullOrEmpty(al)) continue;
                List<Track> listAl;
                if (!byAlbum.TryGetValue(al, out listAl))
                {
                    listAl = new List<Track>();
                    byAlbum[al] = listAl;
                }
                listAl.Add(t);
            }

            List<KeyValuePair<string, List<Track>>> albumEntries = new List<KeyValuePair<string, List<Track>>>(byAlbum);
            if (effSortIdx == 1)
                albumEntries.Sort(delegate(KeyValuePair<string, List<Track>> a, KeyValuePair<string, List<Track>> b) { return librarySortDesc ? cmp.Compare(b.Key, a.Key) : cmp.Compare(a.Key, b.Key); });
            else
                albumEntries.Sort(delegate(KeyValuePair<string, List<Track>> a, KeyValuePair<string, List<Track>> b) { return librarySortDesc ? b.Value.Count.CompareTo(a.Value.Count) : a.Value.Count.CompareTo(b.Value.Count); });

            Dictionary<string, SyncedAlbumInfo> syncedAlbumByTitle = new Dictionary<string, SyncedAlbumInfo>(StringComparer.OrdinalIgnoreCase);
            HashSet<SyncedAlbumInfo> matchedSyncedAlbums = new HashSet<SyncedAlbumInfo>();
            for (int i = 0; i < syncedAccountAlbums.Count; i++)
            {
                SyncedAlbumInfo sa = syncedAccountAlbums[i];
                if (sa == null || string.IsNullOrEmpty(sa.Title)) continue;
                if (!syncedAlbumByTitle.ContainsKey(sa.Title))
                    syncedAlbumByTitle[sa.Title] = sa;
            }

            List<ShelfCard> albumCards = new List<ShelfCard>();
            foreach (KeyValuePair<string, List<Track>> kv in albumEntries)
            {
                Track rep = kv.Value[0];
                SyncedAlbumInfo saMatch = null;
                syncedAlbumByTitle.TryGetValue(kv.Key, out saMatch);
                if (saMatch != null) matchedSyncedAlbums.Add(saMatch);

                string artistSub = !string.IsNullOrEmpty(rep.ArtistShown) ? rep.ArtistShown
                    : (saMatch != null && !string.IsNullOrEmpty(saMatch.Artist) ? saMatch.Artist : (kv.Value.Count + " songs"));
                albumCards.Add(new ShelfCard
                {
                    Title = kv.Key,
                    Sub = artistSub,
                    Artist = !string.IsNullOrEmpty(rep.ArtistShown) ? rep.ArtistShown : (saMatch != null ? saMatch.Artist : ""),
                    BrowseId = saMatch != null ? saMatch.BrowseId : "",
                    ImgKey = !string.IsNullOrEmpty(rep.Src) ? rep.Src : (saMatch != null && !string.IsNullOrEmpty(saMatch.ThumbUrl) ? ("url:" + saMatch.ThumbUrl) : null),
                    Tracks = kv.Value
                });
            }

            for (int i = 0; i < syncedAccountAlbums.Count; i++)
            {
                SyncedAlbumInfo sa = syncedAccountAlbums[i];
                if (sa == null || string.IsNullOrEmpty(sa.Title) || matchedSyncedAlbums.Contains(sa)) continue;
                if (effQ.Length > 0 && !Has(sa.Title, effQ) && !Has(sa.Artist, effQ)) continue;
                albumCards.Add(new ShelfCard
                {
                    Title = sa.Title,
                    Sub = !string.IsNullOrEmpty(sa.Artist) ? sa.Artist : (!string.IsNullOrEmpty(sa.Subtitle) ? sa.Subtitle : "Saved album"),
                    Artist = sa.Artist,
                    BrowseId = sa.BrowseId,
                    ImgKey = !string.IsNullOrEmpty(sa.ThumbUrl) ? ("url:" + sa.ThumbUrl) : null
                });
            }

            if (albumCards.Count > 0)
            {
                if (libraryGridView)
                {
                    rows.Add(new Row { IsCardGrid = true, Cards = albumCards });
                }
                else
                {
                    foreach (ShelfCard sc in albumCards)
                    {
                        ShelfCard cap = sc;
                        rows.Add(new Row
                        {
                            IsYTItem = true,
                            CardGroupStyle = 0,
                            YTItem = new SearchYTItem
                            {
                                Kind = 2,
                                Title = cap.Title,
                                Subtitle = cap.Sub,
                                Artist = cap.Artist,
                                Id = cap.BrowseId,
                                ThumbUrl = cap.ImgKey
                            },
                            YTItemClicked = delegate(SearchYTItem clicked)
                            {
                                if (!string.IsNullOrEmpty(cap.BrowseId))
                                {
                                    string thUrl = (!string.IsNullOrEmpty(cap.ImgKey) && cap.ImgKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase)) ? cap.ImgKey.Substring(4) : "";
                                    OpenAlbumPage(cap.BrowseId, cap.Title, cap.Artist, thUrl, cap.Sub ?? "", cap.Tracks);
                                }
                                else
                                {
                                    OpenHomeSectionPage(cap.Title, null, cap.Tracks, ViewKind.Playlists);
                                }
                            }
                        });
                    }
                }
            }
            countText = albumCards.Count + (albumCards.Count == 1 ? " album" : " albums");
            list.EmptyText = effQ.Length > 0 ? "No matching albums." : "No albums in library yet.";
            return;
        }

        // 7. Podcasts tab (4)
        BuildPodcastLibraryRows(rows, effQ, libMatch);
        countText = "";
        list.EmptyText = "No saved or downloaded podcasts yet.";
    }
}
