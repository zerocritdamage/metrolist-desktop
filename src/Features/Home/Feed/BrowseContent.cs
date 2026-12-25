using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

// 1:1 port of shared/ui/screens/BrowseContent.kt & androidApp HomeSectionScreen.kt
partial class AppWindow
{
    void OpenBrowsePage(string title, string bid, string bparams, ViewKind parentView)
    {
        OpenBrowsePage(title, bid, bparams, parentView, null, null);
    }

    void OpenBrowsePage(string title, string bid, string bparams, ViewKind parentView, List<ShelfCard> fallbackCards, List<Track> fallbackTracks)
    {
        HidePlayer();
        browseParentView = parentView;
        backView = parentView;
        browseTitle = string.IsNullOrEmpty(title) ? "Browse" : title;
        browseId = bid ?? "";
        browseParams = bparams ?? "";
        browseSections = new List<HomeSectionData>();
        browseStaticCards = fallbackCards != null ? new List<ShelfCard>(fallbackCards) : new List<ShelfCard>();
        browseStaticTracks = fallbackTracks != null ? new List<Track>(fallbackTracks) : new List<Track>();
        browseRankedList = false;
        bool hasFallback = browseStaticCards.Count > 0 || browseStaticTracks.Count > 0;
        browseLoading = !string.IsNullOrEmpty(browseId) || !hasFallback;
        int gen = ++browseGen;

        ClearSavedViewScroll(ViewKind.Browse);
        SetView(ViewKind.Browse);

        if (!string.IsNullOrEmpty(browseId))
        {
            MetrolistBrowse.FetchBrowsePage(browseId, browseParams, browseTitle, delegate(string resolvedTitle, List<HomeSectionData> sections)
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (gen != browseGen || IsDisposed) return;
                        if (!string.IsNullOrEmpty(resolvedTitle)) browseTitle = resolvedTitle;
                        if (sections != null && sections.Count > 0)
                        {
                            browseLoading = false;
                            browseSections = sections;
                            UpdateNav();
                            RefreshList(false);
                            return;
                        }
                        if (browseStaticCards.Count > 0 || browseStaticTracks.Count > 0)
                        {
                            browseLoading = false;
                            UpdateNav();
                            RefreshList(false);
                            return;
                        }
                        FallbackBrowseSearch(gen, browseTitle);
                    }));
                }
                catch { }
            });
        }
        else if (!hasFallback)
        {
            FallbackBrowseSearch(gen, browseTitle);
        }
    }

    void FallbackBrowseSearch(int gen, string queryTitle)
    {
        string q = string.IsNullOrEmpty(queryTitle) ? "music hits" : (queryTitle + " music");
        YouTubeCatalogService.SearchAll(q, 25, delegate(List<OnlineItem> items, List<ChannelItem> chans, string err, string token)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != browseGen || IsDisposed) return;
                    browseLoading = false;
                    List<Track> trs = new List<Track>();
                    if (items != null)
                    {
                        foreach (OnlineItem it in items)
                            trs.Add(GetOnline(it.Id, it.Title, it.Uploader, it.Dur, it.ChannelId, null, 0, it.Artists));
                    }
                    browseStaticTracks = trs;
                    if (view == ViewKind.Browse)
                    {
                        UpdateNav();
                        RefreshList(false);
                    }
                }));
            }
            catch { }
        });
    }

    void OpenHomeSectionPage(string title, List<ShelfCard> cards, List<Track> tracks, ViewKind parentView)
    {
        OpenHomeSectionPage(title, cards, tracks, parentView, false);
    }

    void OpenHomeSectionPage(string title, List<ShelfCard> cards, List<Track> tracks, ViewKind parentView, bool rankedList)
    {
        HidePlayer();
        browseParentView = parentView;
        backView = parentView;
        browseTitle = string.IsNullOrEmpty(title) ? "Browse" : title;
        browseId = "";
        browseParams = "";
        browseLoading = false;
        browseGen++;
        browseSections = new List<HomeSectionData>();
        browseStaticCards = cards != null ? new List<ShelfCard>(cards) : new List<ShelfCard>();
        browseStaticTracks = tracks != null ? new List<Track>(tracks) : new List<Track>();
        browseRankedList = rankedList;
        ClearSavedViewScroll(ViewKind.Browse);
        SetView(ViewKind.Browse);
    }

    Row CreateRankedItemRow(ShelfCard sc, List<Track> trackQueue, int trackQueueIdx)
    {
        bool isSingleTrack = !sc.IsCircle && !sc.IsAlbum && string.IsNullOrEmpty(sc.BrowseId) && sc.Tracks != null && sc.Tracks.Count == 1;
        SearchYTItem yt = new SearchYTItem
        {
            Id = sc.BrowseId ?? "",
            Title = sc.Title ?? "",
            Subtitle = sc.Sub ?? "",
            Artist = sc.Artist ?? "",
            ThumbUrl = sc.ImgKey ?? "",
            Kind = sc.IsCircle ? 3 : (sc.IsAlbum ? 2 : (isSingleTrack ? 0 : 2))
        };
        ShelfCard capSc = sc;
        List<Track> capQueue = trackQueue;
        int capIdx = trackQueueIdx;
        return new Row
        {
            IsYTItem = true,
            CardGroupStyle = 0,
            YTItem = yt,
            Tag = capSc,
            YTItemClicked = delegate
            {
                if (isSingleTrack && capQueue != null && capIdx >= 0 && capQueue.Count > capIdx)
                    StartPickedTrack(capQueue[capIdx], capQueue);
                else if (list != null && list.CardActivated != null)
                    list.CardActivated(capSc);
            }
        };
    }

    void BuildBrowseRows(List<Row> rows, Func<Track, bool> match, out string countText)
    {
        if (browseLoading)
        {
            countText = "Loading...";
            list.EmptyText = "";
            return;
        }

        int totalItems = 0;

        if (browseSections != null && browseSections.Count > 0)
        {
            foreach (HomeSectionData sec in browseSections)
            {
                if (sec == null) continue;
                List<Track> secTracks = new List<Track>();
                foreach (OnlineItem oi in sec.Songs)
                {
                    Track t = GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId, oi.Album, oi.Year, oi.Artists);
                    if (match(t)) secTracks.Add(t);
                }

                List<ShelfCard> secCards = new List<ShelfCard>();
                foreach (DiscographyItem di in sec.Cards)
                {
                    bool isCircle = string.Equals(di.Type, "Artist", StringComparison.OrdinalIgnoreCase) ||
                                    (!string.IsNullOrEmpty(di.BrowseId) && di.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase));
                    secCards.Add(new ShelfCard
                    {
                        Title = di.Title,
                        Sub = string.IsNullOrEmpty(di.Artist) ? di.Type : di.Artist,
                        Artist = di.Artist,
                        BrowseId = di.BrowseId,
                        IsCircle = isCircle,
                        ImgKey = !string.IsNullOrEmpty(di.ThumbUrl) ? ("url:" + di.ThumbUrl) : null
                    });
                }

                if (secCards.Count == 0 && secTracks.Count == 0) continue;

                string secTitle = string.IsNullOrEmpty(sec.Title) ? browseTitle : sec.Title;
                bool singleSongPage = browseSections.Count == 1 && secCards.Count == 0 && secTracks.Count > 0;
                bool omitDupHeader = singleSongPage && string.Equals(secTitle.Trim(), (browseTitle ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

                if (singleSongPage)
                {
                    if (!omitDupHeader)
                        rows.Add(new Row { Head = secTitle });
                    List<Track> playCopy = secTracks;
                    rows.Add(new Row
                    {
                        IsSectionActions = true,
                        SectionPlayClicked = delegate { StartQueue(playCopy, 0, false); },
                        SectionShuffleClicked = delegate { StartQueue(playCopy, 0, true); }
                    });
                }
                else
                {
                    Row hdr = new Row { Head = secTitle };
                    if (secTracks.Count > 0)
                    {
                        List<Track> playCopy = secTracks;
                        hdr.PlayAllClicked = delegate { StartQueue(playCopy, 0, false); };
                    }
                    rows.Add(hdr);
                }

                if (secCards.Count > 0)
                {
                    if (browseSections.Count == 1 && secTracks.Count == 0)
                    {
                        rows.Add(new Row { IsCardGrid = true, Cards = secCards });
                    }
                    else
                    {
                        rows.Add(new Row { IsCardShelf = true, Cards = secCards });
                    }
                    totalItems += secCards.Count;
                }
                foreach (Track st in secTracks)
                {
                    rows.Add(new Row { T = st });
                    totalItems++;
                }
            }
        }
        else if (browseRankedList)
        {
            List<Track> playTracks = new List<Track>();
            if (browseStaticTracks != null && browseStaticTracks.Count > 0)
            {
                for (int ti = 0; ti < browseStaticTracks.Count; ti++)
                {
                    Track st = browseStaticTracks[ti];
                    if (st != null && match(st)) playTracks.Add(st);
                }
                if (playTracks.Count > 0)
                {
                    List<Track> capPlay = playTracks;
                    rows.Add(new Row
                    {
                        IsSectionActions = true,
                        SectionPlayClicked = delegate { StartQueue(capPlay, 0, false); },
                        SectionShuffleClicked = delegate { StartQueue(capPlay, 0, true); }
                    });
                }
            }
            if (browseStaticCards != null && browseStaticCards.Count > 0)
            {
                int trackIdxSeq = 0;
                int avatarQueued = 0;
                for (int ci = 0; ci < browseStaticCards.Count; ci++)
                {
                    ShelfCard sc = browseStaticCards[ci];
                    if (sc == null) continue;
                    bool isSingleTrack = !sc.IsCircle && !sc.IsAlbum && string.IsNullOrEmpty(sc.BrowseId) && sc.Tracks != null && sc.Tracks.Count == 1;
                    if (isSingleTrack && !match(sc.Tracks[0])) continue;
                    if (sc.IsCircle && string.IsNullOrEmpty(sc.ImgKey) && !sc.ImgPending && avatarQueued < 12)
                    {
                        PopulateArtistCardAvatar(sc, !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : sc.Title, sc.BrowseId, true);
                        if (sc.ImgPending) avatarQueued++;
                    }
                    rows.Add(CreateRankedItemRow(sc, playTracks, trackIdxSeq));
                    if (isSingleTrack) trackIdxSeq++;
                    totalItems++;
                }
            }
        }
        else
        {
            bool isUploadedPage = string.Equals(browseTitle, "Uploaded", StringComparison.OrdinalIgnoreCase);
            if (browseStaticCards != null && browseStaticCards.Count > 0)
            {
                rows.Add(new Row { IsCardGrid = true, Cards = new List<ShelfCard>(browseStaticCards) });
                totalItems += browseStaticCards.Count;
            }
            if (browseStaticTracks != null && browseStaticTracks.Count > 0)
            {
                List<Track> filtered = new List<Track>();
                foreach (Track st in browseStaticTracks)
                    if (st != null && match(st)) filtered.Add(st);
                if (filtered.Count > 0)
                {
                    List<Track> playTracks = filtered;
                    if (browseStaticCards != null && browseStaticCards.Count > 0)
                    {
                        rows.Add(new Row
                        {
                            Head = "Songs",
                            PlayAllClicked = delegate { StartQueue(playTracks, 0, false); }
                        });
                    }
                    else
                    {
                        rows.Add(new Row
                        {
                            IsSectionActions = true,
                            SectionPlayClicked = delegate { StartQueue(playTracks, 0, false); },
                            SectionShuffleClicked = delegate { StartQueue(playTracks, 0, true); }
                        });
                    }
                    foreach (Track st in filtered)
                    {
                        rows.Add(new Row { T = st });
                        totalItems++;
                    }
                }
            }
            if (isUploadedPage)
            {
                rows.Add(new Row
                {
                    IsButton = true,
                    Head = "+ Add local music folder",
                    ActionClicked = delegate { AddFolderDialog(); }
                });
                rows.Add(new Row
                {
                    IsButton = true,
                    Head = folders.Count > 0 ? ("Manage folders (" + folders.Count + ") or add audio files") : "+ Add individual audio files",
                    ActionClicked = delegate { if (folders.Count > 0) OpenManageLocalFoldersDrawer(); else AddAudioFilesDialog(); }
                });
            }
        }

        countText = totalItems > 0 ? (totalItems + (totalItems == 1 ? " item" : " items")) : "";
        if (browseLoading)
            list.EmptyText = "Loading...";
        else if (string.Equals(browseTitle, "Uploaded", StringComparison.OrdinalIgnoreCase))
            list.EmptyText = "Add a local folder above to play your own offline songs.";
        else
            list.EmptyText = "Nothing to show here yet.";
    }
}
