using System;
using System.Collections.Generic;
using System.Windows.Forms;

partial class AppWindow
{
    const int HomeBgDebounceMs = 2500;
    const double HomeBgCooldownSec = 45.0;

    bool HasHomeTasteContent()
    {
        return (homeSections != null && homeSections.Count > 0) ||
               (recTracks != null && recTracks.Count > 0) ||
               (liveHomeSections != null && liveHomeSections.Count > 0);
    }

    bool IsUserViewingHome()
    {
        return view == ViewKind.Home && !playerWanted;
    }

    void InvalidateHomeRowsCache()
    {
        homeRowsInvalidated = true;
        cachedHomeRows = null;
    }

    void CancelPendingHomeBgRefresh()
    {
        if (homeBgRefreshTimer != null)
            homeBgRefreshTimer.Stop();
    }

    void CommitPendingTrackRelated()
    {
        if (!hasPendingTrackRelated) return;

        if (pendingRelatedSongs != null && pendingRelatedSongs.Count > 0)
        {
            lastPlayedRelatedSongs = pendingRelatedSongs;

            HashSet<string> seenSrc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<Track> merged = new List<Track>();
            int takeLimit = Math.Min(6, pendingRelatedSongs.Count);
            for (int i = 0; i < takeLimit; i++)
            {
                Track rt = pendingRelatedSongs[i];
                if (rt != null && !string.IsNullOrEmpty(rt.Src) && seenSrc.Add(rt.Src))
                    merged.Add(rt);
            }
            if (recTracks != null)
            {
                for (int i = 0; i < recTracks.Count && merged.Count < 20; i++)
                {
                    Track rt = recTracks[i];
                    if (rt != null && !string.IsNullOrEmpty(rt.Src) && seenSrc.Add(rt.Src))
                        merged.Add(rt);
                }
            }
            recTracks = merged;
        }

        if (pendingCommunityPlaylists != null && pendingCommunityPlaylists.Count > 0)
        {
            List<DiscographyItem> mergedComm = new List<DiscographyItem>();
            HashSet<string> seenComm = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < pendingCommunityPlaylists.Count; i++)
            {
                DiscographyItem di = pendingCommunityPlaylists[i];
                if (di == null) continue;
                string dk = !string.IsNullOrEmpty(di.BrowseId) ? di.BrowseId : (di.Title ?? "");
                if (!string.IsNullOrEmpty(dk) && seenComm.Add(dk))
                    mergedComm.Add(di);
            }
            if (homeCommunityPlaylists != null)
            {
                for (int i = 0; i < homeCommunityPlaylists.Count && mergedComm.Count < 12; i++)
                {
                    DiscographyItem di = homeCommunityPlaylists[i];
                    if (di == null) continue;
                    string dk = !string.IsNullOrEmpty(di.BrowseId) ? di.BrowseId : (di.Title ?? "");
                    if (!string.IsNullOrEmpty(dk) && seenComm.Add(dk))
                        mergedComm.Add(di);
                }
            }
            homeCommunityPlaylists = mergedComm;
        }

        pendingRelatedSongs = null;
        pendingCommunityPlaylists = null;
        hasPendingTrackRelated = false;
    }

    void RefreshHomeIfVisible(bool silent)
    {
        InvalidateHomeRowsCache();
        if (view != ViewKind.Home || playerWanted || (silent && HasHomeTasteContent()))
        {
            homeBgDirty = true;
            PrefetchHomeArtInBackground();
            return;
        }
        homeBgDirty = false;
        RefreshList(true);
    }

    void MaybeRefreshHomeTasteInBackground()
    {
        if (!recsEnabled || IsUserViewingHome())
        {
            CancelPendingHomeBgRefresh();
            return;
        }
        if (!BrowserSessionService.DetectionComplete && BrowserSessionService.HasSavedSessionFile()) return;
        bool stale = HasHomeTasteContent() && (DateTime.Now - recAt).TotalHours >= 2.0;
        if (!Taste.Dirty && !hasPendingTrackRelated && !stale) return;
        if (lastHomeBgRefreshAt != DateTime.MinValue && (DateTime.Now - lastHomeBgRefreshAt).TotalSeconds < HomeBgCooldownSec)
            return;

        if (homeBgRefreshTimer == null)
        {
            homeBgRefreshTimer = new System.Windows.Forms.Timer();
            homeBgRefreshTimer.Interval = HomeBgDebounceMs;
            homeBgRefreshTimer.Tick += delegate
            {
                if (homeBgRefreshTimer != null) homeBgRefreshTimer.Stop();
                RunDebouncedHomeBgRefresh();
            };
        }
        homeBgRefreshTimer.Stop();
        homeBgRefreshTimer.Interval = HomeBgDebounceMs;
        homeBgRefreshTimer.Start();
    }

    void RunDebouncedHomeBgRefresh()
    {
        if (IsDisposed || !recsEnabled || IsUserViewingHome()) return;
        if (lastHomeBgRefreshAt != DateTime.MinValue && (DateTime.Now - lastHomeBgRefreshAt).TotalSeconds < HomeBgCooldownSec)
            return;
        bool stale = HasHomeTasteContent() && (DateTime.Now - recAt).TotalHours >= 2.0;
        if (!Taste.Dirty && !hasPendingTrackRelated && !stale) return;

        lastHomeBgRefreshAt = DateTime.Now;
        bool hadPendingRel = hasPendingTrackRelated;
        CommitPendingTrackRelated();

        if (BrowserSessionService.IsAuthenticated)
        {
            if (liveHomeLoading) return;
            Taste.Dirty = false;
            recAt = DateTime.Now;
            LoadLiveHomePage(ActiveHomeChipParams(), true);
        }
        else
        {
            if (!recLoading)
            {
                RefreshRecs(true, true);
            }
            else if (hadPendingRel)
            {
                homeBgDirty = true;
                InvalidateHomeRowsCache();
                PrefetchHomeArtInBackground();
            }
        }
    }

    void PatchCachedHomeArtistAvatar(string artistName, string newKey, string audienceText = null)
    {
        if (cachedHomeRows == null || string.IsNullOrEmpty(artistName)) return;
        for (int ri = 0; ri < cachedHomeRows.Count; ri++)
        {
            Row r = cachedHomeRows[ri];
            if (r == null) continue;
            if (r.IsHeader && r.ImgPending && string.Equals(r.Head, artistName, StringComparison.OrdinalIgnoreCase))
            {
                if (newKey != null) r.HeaderImgKey = newKey;
                r.ImgPending = false;
            }
            if (r.Cards != null)
            {
                for (int ci = 0; ci < r.Cards.Count; ci++)
                {
                    ShelfCard sc = r.Cards[ci];
                    if (sc == null) continue;
                    bool matchesArtist = string.Equals(sc.Title, artistName, StringComparison.OrdinalIgnoreCase) ||
                                         string.Equals(sc.Artist, artistName, StringComparison.OrdinalIgnoreCase);
                    if (!matchesArtist) continue;
                    if (sc.ImgPending)
                    {
                        if (newKey != null) sc.ImgKey = newKey;
                        sc.ImgPending = false;
                    }
                    if (sc.IsCircle && !string.IsNullOrEmpty(audienceText) && string.IsNullOrEmpty(sc.Sub))
                        sc.Sub = audienceText;
                }
            }
            if (r.SpeedDialArtists != null)
            {
                for (int si = 0; si < r.SpeedDialArtists.Count; si++)
                {
                    ShelfCard sc = r.SpeedDialArtists[si];
                    if (sc != null && sc.ImgPending &&
                        (string.Equals(sc.Title, artistName, StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(sc.Artist, artistName, StringComparison.OrdinalIgnoreCase)))
                    {
                        if (newKey != null) sc.ImgKey = newKey;
                        sc.ImgPending = false;
                    }
                }
            }
        }
    }

    void PrefetchHomeArtInBackground()
    {
        if (simplifiedMode) return;
        List<string> keys = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        Action<string> addKey = delegate(string k)
        {
            if (!string.IsNullOrEmpty(k) && seen.Add(k)) keys.Add(k);
        };
        Action<string> addUrl = delegate(string url)
        {
            if (!string.IsNullOrEmpty(url)) addKey("url:" + url);
        };

        List<Track> speedCandidates = new List<Track>();
        if (pinnedSpeedDialOrder != null)
        {
            for (int i = 0; i < pinnedSpeedDialOrder.Count; i++)
            {
                string pSrc = pinnedSpeedDialOrder[i];
                if (string.IsNullOrEmpty(pSrc)) continue;
                Track pt;
                if ((onlineAll.TryGetValue(pSrc, out pt) || byPath.TryGetValue(pSrc, out pt)) && pt != null)
                {
                    addKey(pt.Src);
                    speedCandidates.Add(pt);
                }
            }
        }
        if (history != null)
        {
            int lim = Math.Min(12, history.Count);
            for (int i = 0; i < lim; i++)
            {
                string hKey = history[i];
                if (string.IsNullOrEmpty(hKey)) continue;
                Track ht;
                if ((onlineAll.TryGetValue(hKey, out ht) || byPath.TryGetValue(hKey, out ht)) && ht != null)
                {
                    addKey(ht.Src);
                    speedCandidates.Add(ht);
                }
            }
        }

        if (!BrowserSessionService.IsAuthenticated)
        {
            List<string> topArtists = CollectHomeArtistNames(speedCandidates, 4);
            for (int i = 0; i < topArtists.Count; i++)
            {
                string unusedCh;
                bool unusedPending;
                string av = ResolveCachedArtistAvatar(topArtists[i], "", out unusedCh, out unusedPending);
                addUrl(av);
            }
        }
        if (homeSections != null)
        {
            for (int i = 0; i < homeSections.Count; i++)
            {
                HomeSection hs = homeSections[i];
                if (hs == null) continue;
                string seedAv = hs.Ch != null ? (hs.Ch.Avatar ?? "") : "";
                if (!string.IsNullOrEmpty(seedAv))
                {
                    addUrl(seedAv);
                }
                else
                {
                    string unusedCh;
                    bool unusedPending;
                    addUrl(ResolveCachedArtistAvatar(hs.Name, hs.Ch != null ? (hs.Ch.Id ?? "") : "", out unusedCh, out unusedPending));
                }
            }
        }

        if (lastPlayedRelatedSongs != null)
        {
            int lim = Math.Min(12, lastPlayedRelatedSongs.Count);
            for (int i = 0; i < lim; i++)
                if (lastPlayedRelatedSongs[i] != null) addKey(lastPlayedRelatedSongs[i].Src);
        }
        if (recTracks != null)
        {
            int lim = Math.Min(12, recTracks.Count);
            for (int i = 0; i < lim; i++)
                if (recTracks[i] != null) addKey(recTracks[i].Src);
        }
        if (homeCommunityPlaylists != null)
        {
            for (int i = 0; i < homeCommunityPlaylists.Count; i++)
                if (homeCommunityPlaylists[i] != null) addUrl(homeCommunityPlaylists[i].ThumbUrl);
        }
        if (homeSections != null)
        {
            for (int i = 0; i < homeSections.Count; i++)
            {
                HomeSection hs = homeSections[i];
                if (hs == null) continue;
                if (hs.SimilarItems != null)
                {
                    for (int j = 0; j < hs.SimilarItems.Count; j++)
                        if (hs.SimilarItems[j] != null) addUrl(hs.SimilarItems[j].ThumbUrl);
                }
                if (hs.Tracks != null)
                {
                    for (int j = 0; j < hs.Tracks.Count; j++)
                        if (hs.Tracks[j] != null) addKey(hs.Tracks[j].Src);
                }
            }
        }
        if (homeTrendingTracks != null)
        {
            for (int i = 0; i < homeTrendingTracks.Count; i++)
                if (homeTrendingTracks[i] != null) addKey(homeTrendingTracks[i].Src);
        }
        if (homeChartPlaylists != null)
        {
            for (int i = 0; i < homeChartPlaylists.Count; i++)
                if (homeChartPlaylists[i] != null) addUrl(homeChartPlaylists[i].ThumbUrl);
        }
        if (liveHomeSections != null)
        {
            for (int i = 0; i < liveHomeSections.Count; i++)
            {
                HomeSectionData sec = liveHomeSections[i];
                if (sec == null) continue;
                if (sec.Cards != null)
                {
                    for (int j = 0; j < sec.Cards.Count; j++)
                        if (sec.Cards[j] != null) addUrl(sec.Cards[j].ThumbUrl);
                }
                if (sec.Songs != null)
                {
                    for (int j = 0; j < sec.Songs.Count; j++)
                    {
                        OnlineItem oi = sec.Songs[j];
                        if (oi != null && !string.IsNullOrEmpty(oi.Id))
                            addKey("yt:" + oi.Id);
                    }
                }
            }
        }

        if (keys.Count > 0)
            ArtLoader.PrefetchBatch(keys, 24, IsUserViewingHome());
    }
}
