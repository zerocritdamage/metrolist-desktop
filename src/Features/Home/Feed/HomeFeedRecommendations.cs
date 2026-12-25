using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Related-track and Home recommendation engine for AppWindow
partial class AppWindow
{
    void UpdateRecommendationsForPlayingTrack(Track t)
    {
        if (simplifiedMode || !recsEnabled || t == null || string.IsNullOrEmpty(t.VideoId)) return;
        int pGen = ++relatedPlayGen;
        string vid = t.VideoId;
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<OnlineItem> relSongs = new List<OnlineItem>();
            List<DiscographyItem> relLists = new List<DiscographyItem>();
            MetrolistBrowse.FetchSongRelated(vid, relSongs, relLists);
            if (pGen != relatedPlayGen || (relSongs.Count == 0 && relLists.Count == 0)) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (pGen != relatedPlayGen) return;
                    if (relSongs.Count > 0)
                    {
                        List<Track> nextRel = new List<Track>();
                        foreach (OnlineItem oi in relSongs.Take(12))
                            nextRel.Add(GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId, null, 0, oi.Artists));
                        pendingRelatedSongs = nextRel;
                        hasPendingTrackRelated = true;
                    }
                    if (relLists.Count > 0)
                    {
                        pendingCommunityPlaylists = new List<DiscographyItem>(relLists);
                        hasPendingTrackRelated = true;
                    }
                    if (hasPendingTrackRelated)
                        MaybeRefreshHomeTasteInBackground();
                }));
            }
            catch { }
        });
    }

    // Home: 3-4 artists you like (picked differently every launch/refresh) with Similar-To, Trending, Community Playlists, & Daily Discover mix
    void RefreshRecs(bool force)
    {
        RefreshRecs(force, false);
    }

    void RefreshRecs(bool force, bool silent)
    {
        if (simplifiedMode || !recsEnabled) return;
        if (BrowserSessionService.IsAuthenticated)
        {
            // Browser Google account detected: use pure YouTube Music account taste, no local taste mixing
            homeSections = new List<HomeSection>();
            recTracks = new List<Track>();
            lastPlayedRelatedSongs = new List<Track>();
            homeCommunityPlaylists = new List<DiscographyItem>();
            recLoading = false;
            recAt = DateTime.Now;
            RefreshHomeIfVisible(silent);
            return;
        }
        if (recLoading && !force) return;
        if (!force && !Taste.Dirty && (homeSections.Count > 0 || recTracks.Count > 0) && (DateTime.Now - recAt).TotalHours < 2) return;

        List<string> pool = Taste.ArtistNames(15);
        // Ensure recently played track's split artists immediately seed Home even before long listens complete
        if (cur != null && !string.IsNullOrEmpty(cur.Artist))
        {
            foreach (KeyValuePair<string, string> ap in Track.SplitArtists(cur.Artist, cur.Artists, ""))
                if (!string.IsNullOrEmpty(ap.Key) && !pool.Any(x => string.Equals(x, ap.Key, StringComparison.OrdinalIgnoreCase)))
                    pool.Insert(0, ap.Key);
        }
        foreach (string hKey in history.Take(5))
        {
            Track ht;
            if ((onlineAll.TryGetValue(hKey, out ht) || byPath.TryGetValue(hKey, out ht)) && !string.IsNullOrEmpty(ht.Artist))
            {
                foreach (KeyValuePair<string, string> ap in Track.SplitArtists(ht.Artist, ht.Artists, ""))
                    if (!string.IsNullOrEmpty(ap.Key) && !pool.Any(x => string.Equals(x, ap.Key, StringComparison.OrdinalIgnoreCase)))
                        pool.Add(ap.Key);
            }
        }
        Taste.Dirty = false;
        recLoading = true;
        int gen = ++recGen;
        Random rnd = new Random(sessionSeed + (++recRound) * 997 + (force ? Environment.TickCount : 0));

        // 1. Always fetch fresh Trending / Charts for Home (new trending entries on refresh)
        MetrolistBrowse.FetchExploreAndCharts(delegate(List<OnlineItem> chartItems, List<DiscographyItem> albums)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != recGen) return;
                    if (chartItems != null && chartItems.Count > 0)
                    {
                        List<Track> trList = new List<Track>();
                        foreach (OnlineItem oi in chartItems)
                            trList.Add(GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId, null, 0, oi.Artists));
                        exploreCharts = trList;
                        homeTrendingTracks = trList.Take(16).ToList();
                    }
                    if (MetrolistBrowse.ChartPlaylists != null && MetrolistBrowse.ChartPlaylists.Count > 0)
                        homeChartPlaylists = new List<DiscographyItem>(MetrolistBrowse.ChartPlaylists);
                    if (albums != null && albums.Count > 0)
                        exploreNewAlbums = albums;
                    exploreLoaded = true;
                    RefreshHomeIfVisible(silent);
                }));
            }
            catch { }
        });

        // 2. Fetch "From the community" playlists (Metrolist HomeViewModel.kt#getCommunityPlaylists) from recent songs & artists
        List<string> songSeedVids = new List<string>();
        if (cur != null && !string.IsNullOrEmpty(cur.VideoId)) songSeedVids.Add(cur.VideoId);
        foreach (string hKey in history.Take(12))
        {
            Track ht;
            if ((onlineAll.TryGetValue(hKey, out ht) || byPath.TryGetValue(hKey, out ht)) &&
                !string.IsNullOrEmpty(ht.VideoId) && !songSeedVids.Contains(ht.VideoId))
                songSeedVids.Add(ht.VideoId);
        }
        List<string> commSongSeeds = songSeedVids.OrderBy(x => rnd.Next()).Take(1).ToList();
        List<string> commArtistSeeds = pool.OrderBy(x => rnd.Next()).Take(2).ToList();
        if (commSongSeeds.Count > 0 || commArtistSeeds.Count > 0)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<DiscographyItem> commPool = new List<DiscographyItem>();
                List<OnlineItem> relatedFromSeeds = new List<OnlineItem>();
                object clk = new object();
                int pending = commSongSeeds.Count + commArtistSeeds.Count;
                Action checkDone = delegate
                {
                    bool doneAll;
                    lock (clk) { pending--; doneAll = pending == 0; }
                    if (!doneAll) return;
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (gen != recGen) return;
                            HashSet<string> seenC = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            List<DiscographyItem> finalComm = new List<DiscographyItem>();
                            foreach (DiscographyItem di in commPool.OrderBy(x => rnd.Next()))
                            {
                                string dk = !string.IsNullOrEmpty(di.BrowseId) ? di.BrowseId : di.Title;
                                if (seenC.Add(dk)) finalComm.Add(di);
                                if (finalComm.Count >= 12) break;
                            }
                            if (finalComm.Count > 0)
                                homeCommunityPlaylists = finalComm;
                            if (relatedFromSeeds.Count > 0)
                            {
                                List<Track> relTr = new List<Track>();
                                foreach (OnlineItem oi in relatedFromSeeds.Take(12))
                                    relTr.Add(GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId, null, 0, oi.Artists));
                                lastPlayedRelatedSongs = relTr;
                            }
                            RefreshHomeIfVisible(silent);
                            TrimWorkingSet();
                        }));
                    }
                    catch { }
                };

                foreach (string sv in commSongSeeds)
                {
                    string svId = sv;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            List<OnlineItem> rs = new List<OnlineItem>();
                            List<DiscographyItem> rp = new List<DiscographyItem>();
                            MetrolistBrowse.FetchSongRelated(svId, rs, rp);
                            lock (clk) { relatedFromSeeds.AddRange(rs); commPool.AddRange(rp); }
                        }
                        catch { }
                        checkDone();
                    });
                }
                foreach (string sa in commArtistSeeds)
                {
                    string saName = sa;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            ArtistInfo aInfo = new ArtistInfo();
                            MetrolistBrowse.FetchArtistBrowse("", saName, aInfo, null);
                            if (aInfo.Discography != null)
                            {
                                lock (clk)
                                {
                                    foreach (DiscographyItem di in aInfo.Discography)
                                    {
                                        if (di == null || string.IsNullOrEmpty(di.Title) || string.IsNullOrEmpty(di.BrowseId)) continue;
                                        if (di.Type != "Featured") continue;
                                        string rawId = di.BrowseId.StartsWith("VL", StringComparison.OrdinalIgnoreCase) ? di.BrowseId.Substring(2) : di.BrowseId;
                                        if (rawId.StartsWith("RD", StringComparison.OrdinalIgnoreCase) || rawId.StartsWith("OLAK", StringComparison.OrdinalIgnoreCase)) continue;
                                        if (string.Equals(di.Artist, "YouTube Music", StringComparison.OrdinalIgnoreCase) ||
                                            string.Equals(di.Artist, "YouTube", StringComparison.OrdinalIgnoreCase) ||
                                            string.Equals(di.Artist, saName, StringComparison.OrdinalIgnoreCase)) continue;
                                        commPool.Add(di);
                                    }
                                }
                            }
                        }
                        catch { }
                        checkDone();
                    });
                }
            });
        }

        if (pool.Count == 0)
        {
            recLoading = false;
            recAt = DateTime.Now;
            RefreshHomeIfVisible(silent);
            return;
        }

        List<string> picked = WeightedPick(pool, Math.Min(2, pool.Count), rnd);
        List<string> extra = pool.Where(x => !picked.Contains(x)).OrderBy(x => rnd.Next()).Take(2).ToList();
        List<string> queries = new List<string>(picked);
        queries.AddRange(extra);
        foreach (string term in Taste.TopTerms(2).OrderBy(x => rnd.Next()).Take(1))
            if (!queries.Exists(x => Util.Norm(x) == Util.Norm(term))) queries.Add(term);

        int left = queries.Count;
        Dictionary<string, List<OnlineItem>> gotItems = new Dictionary<string, List<OnlineItem>>();
        Dictionary<string, List<ChannelItem>> gotChans = new Dictionary<string, List<ChannelItem>>();
        object lk = new object();
        foreach (string q0 in queries)
        {
            string q = q0;
            YouTubeCatalogService.SearchAll(q, 20, delegate(List<OnlineItem> items, List<ChannelItem> chans, string err, string token)
            {
                bool all;
                lock (lk) { gotItems[q] = items; gotChans[q] = chans; left--; all = left == 0; }
                if (!all) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (gen != recGen) return;
                        recLoading = false;
                        HashSet<string> seen = new HashSet<string>(history.Take(60));
                        List<HomeSection> sections = new List<HomeSection>();
                        List<OnlineItem> leftovers = new List<OnlineItem>();
                        HashSet<string> used = new HashSet<string>();

                        foreach (string a in picked)
                        {
                            List<OnlineItem> items0; List<ChannelItem> chans0;
                            if (!gotItems.TryGetValue(a, out items0)) continue;
                            gotChans.TryGetValue(a, out chans0);
                            ChannelItem ch = chans0 == null ? null : chans0.Find(c => YouTubeCatalogService.SameArtist(c.Name, a));
                            List<OnlineItem> mine = items0.Where(x => YouTubeCatalogService.SameArtist(x.Uploader, a) || (ch != null && x.ChannelId == ch.Id) ||
                                                                    x.Title.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0)
                                                          .OrderBy(x => seen.Contains("yt:" + x.Id) ? 1 : 0).ThenBy(x => rnd.Next()).ToList();
                            if (mine.Count == 0 && ch == null) continue;
                            HomeSection hs = new HomeSection();
                            hs.Name = ch != null ? ch.Name : a;
                            hs.Ch = ch;
                            foreach (OnlineItem it in mine.Take(5))
                            {
                                hs.Tracks.Add(GetOnline(it.Id, it.Title, string.IsNullOrEmpty(it.Uploader) ? hs.Name : it.Uploader, it.Dur, it.ChannelId, null, 0, it.Artists));
                                used.Add(it.Id);
                            }
                            leftovers.AddRange(mine.Skip(5));
                            sections.Add(hs);
                        }

                        // the mix: related songs from latest played track + other favourite artists + what is left + search terms
                        List<Track> res = new List<Track>();
                        HashSet<string> inMix = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (Track rt in lastPlayedRelatedSongs.OrderBy(x => rnd.Next()).Take(6))
                        {
                            if (!used.Contains(rt.VideoId ?? "") && inMix.Add(rt.Src))
                                res.Add(rt);
                        }
                        List<OnlineItem> mix = new List<OnlineItem>(leftovers);
                        foreach (string a in extra)
                        {
                            List<OnlineItem> l;
                            if (gotItems.TryGetValue(a, out l))
                                mix.AddRange(l.Where(x => YouTubeCatalogService.SameArtist(x.Uploader, a) || x.Title.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0).Take(8));
                        }
                        foreach (string qq in queries)
                            if (!picked.Contains(qq) && !extra.Contains(qq))
                            {
                                List<OnlineItem> l;
                                if (gotItems.TryGetValue(qq, out l)) mix.AddRange(l.Take(6));
                            }
                        foreach (OnlineItem it in mix.OrderBy(x => seen.Contains("yt:" + x.Id) ? 1 : 0).ThenBy(x => rnd.Next()))
                        {
                            if (used.Contains(it.Id)) continue;
                            Track trk = GetOnline(it.Id, it.Title, it.Uploader, it.Dur, it.ChannelId, null, 0, it.Artists);
                            if (!inMix.Add(trk.Src)) continue;
                            res.Add(trk);
                            if (res.Count >= 20) break;
                        }
                        // shuffle again so artists are not in blocks
                        res = res.OrderBy(x => rnd.Next()).ToList();

                        homeSections = sections;
                        recTracks = res;
                        recAt = DateTime.Now;
                        RefreshHomeIfVisible(silent);

                        // Fetch Metrolist-style "Similar to [Artist]" recommendations (Fans might also like / Featured / Related),
                        // keeping hs.Tracks as fallback when no similar items are available
                        for (int si = 0; si < sections.Count; si++)
                        {
                            HomeSection secRef = sections[si];
                            string seedChId = secRef.Ch != null ? (secRef.Ch.Id ?? "") : "";
                            string seedArtName = secRef.Name;
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                try
                                {
                                    ArtistInfo aInfo = new ArtistInfo();
                                    List<OnlineItem> aSongs = new List<OnlineItem>();
                                    MetrolistBrowse.FetchArtistBrowse(seedChId, seedArtName, aInfo, aSongs);
                                    if (gen != recGen) return;

                                    // If channel ID hit a sparse duplicate/Topic channel (e.g. 1 release like HARUNO),
                                    // resolve canonical YouTube Music artist channel by name to get full Fans might also like
                                    if (!string.IsNullOrEmpty(seedChId) && (aInfo.Discography == null || aInfo.Discography.Count <= 2) && !string.IsNullOrEmpty(seedArtName))
                                    {
                                        ArtistInfo fullInfo = new ArtistInfo();
                                        List<OnlineItem> fullSongs = new List<OnlineItem>();
                                        MetrolistBrowse.FetchArtistBrowse("", seedArtName, fullInfo, fullSongs);
                                        if (gen != recGen) return;
                                        if (fullInfo.Discography != null && fullInfo.Discography.Count > (aInfo.Discography != null ? aInfo.Discography.Count : 0))
                                        {
                                            aInfo = fullInfo;
                                            if (fullSongs.Count > aSongs.Count) aSongs = fullSongs;
                                        }
                                    }

                                    List<DiscographyItem> simPool = new List<DiscographyItem>();
                                    HashSet<string> seenSim = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                    if (aInfo.Discography != null)
                                    {
                                        // Prioritize Fans might also like (Artist) & Featured playlists first, then related albums/singles
                                        foreach (DiscographyItem di in aInfo.Discography)
                                        {
                                            if (di == null || string.IsNullOrEmpty(di.Title)) continue;
                                            if (string.Equals(di.Title, seedArtName, StringComparison.OrdinalIgnoreCase)) continue;
                                            if (di.Type == "Artist" || di.Type == "Featured")
                                            {
                                                string dk = !string.IsNullOrEmpty(di.BrowseId) ? di.BrowseId : di.Title;
                                                if (seenSim.Add(dk)) simPool.Add(di);
                                            }
                                        }
                                        // Include collaborations / related releases only if we have fewer than 4 similar artists/playlists
                                        if (simPool.Count < 4)
                                        {
                                            foreach (DiscographyItem di in aInfo.Discography)
                                            {
                                                if (di == null || string.IsNullOrEmpty(di.Title)) continue;
                                                if (di.Type == "Video") continue;
                                                string dk = !string.IsNullOrEmpty(di.BrowseId) ? di.BrowseId : di.Title;
                                                if (seenSim.Add(dk)) simPool.Add(di);
                                            }
                                        }
                                    }

                                    // If artist still has < 4 similar items, supplement with YouTube Music Song Related playlists & songs
                                    List<OnlineItem> extraRelSongs = new List<OnlineItem>();
                                    if (simPool.Count < 4)
                                    {
                                        string seedVid = (secRef.Tracks != null && secRef.Tracks.Count > 0 && !string.IsNullOrEmpty(secRef.Tracks[0].VideoId))
                                            ? secRef.Tracks[0].VideoId
                                            : (aSongs.Count > 0 ? aSongs[0].Id : "");
                                        if (!string.IsNullOrEmpty(seedVid))
                                        {
                                            List<DiscographyItem> relLists = new List<DiscographyItem>();
                                            MetrolistBrowse.FetchSongRelated(seedVid, extraRelSongs, relLists);
                                            if (gen != recGen) return;
                                            foreach (DiscographyItem rl in relLists)
                                            {
                                                if (rl == null || string.IsNullOrEmpty(rl.Title)) continue;
                                                string dk = !string.IsNullOrEmpty(rl.BrowseId) ? rl.BrowseId : rl.Title;
                                                if (seenSim.Add(dk)) simPool.Add(rl);
                                            }
                                        }
                                    }

                                    BeginInvoke(new Action(delegate
                                    {
                                        if (gen != recGen) return;
                                        if (!string.IsNullOrEmpty(aInfo.Id) || !string.IsNullOrEmpty(aInfo.Avatar))
                                        {
                                            CacheArtistAvatar(seedArtName, aInfo.Avatar, aInfo.Id);
                                            if (secRef.Ch == null) secRef.Ch = new ChannelItem { Name = seedArtName, Id = aInfo.Id ?? "", Avatar = aInfo.Avatar ?? "" };
                                            else
                                            {
                                                if (string.IsNullOrEmpty(secRef.Ch.Id) && !string.IsNullOrEmpty(aInfo.Id)) secRef.Ch.Id = aInfo.Id;
                                                if (string.IsNullOrEmpty(secRef.Ch.Avatar) && !string.IsNullOrEmpty(aInfo.Avatar)) secRef.Ch.Avatar = aInfo.Avatar;
                                            }
                                        }
                                        if (extraRelSongs.Count > 0)
                                        {
                                            List<Track> relTr = new List<Track>();
                                            foreach (OnlineItem oi in extraRelSongs.Take(10))
                                                relTr.Add(GetOnline(oi.Id, oi.Title, oi.Uploader, oi.Dur, oi.ChannelId, null, 0, oi.Artists));
                                            secRef.SimilarTracks = relTr;
                                        }
                                        if (simPool.Count > 0)
                                        {
                                            secRef.SimilarItems = simPool.Take(12).ToList();
                                        }
                                        if (simPool.Count > 0 || extraRelSongs.Count > 0) RefreshHomeIfVisible(silent);
                                        TrimWorkingSet();
                                    }));
                                }
                                catch { }
                            });
                        }
                    }));
                }
                catch { }
            });
        }
        RefreshHomeIfVisible(silent);
    }

}
