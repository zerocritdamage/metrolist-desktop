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
{    // ---------------- recommendations (local taste profile) ----------------
    static List<string> WeightedPick(List<string> pool, int n, Random rnd)
    {
        List<string> left = new List<string>(pool), res = new List<string>();
        while (res.Count < n && left.Count > 0)
        {
            double total = 0;
            foreach (string a in left) total += Taste.Score(a) + 0.4;
            double r = rnd.NextDouble() * total;
            int idx = 0;
            for (; idx < left.Count - 1; idx++)
            {
                r -= Taste.Score(left[idx]) + 0.4;
                if (r <= 0) break;
            }
            res.Add(left[idx]);
            left.RemoveAt(idx);
        }
        return res;
    }

    string ActiveHomeChipParams()
    {
        if (homeMoodChip < 0 || homeMoodChip >= MetrolistBrowse.MoodChips.Length || liveHomeChips == null) return null;
        string mood = MetrolistBrowse.MoodChips[homeMoodChip];
        foreach (HomeChip hc in liveHomeChips)
            if (string.Equals(hc.Title, mood, StringComparison.OrdinalIgnoreCase)) return hc.Params;
        return null;
    }

    void OnBrowserSessionChanged()
    {
        UpdateAccountAvatarButton();
        if (accountDialog != null && accountDialog.Visible) accountDialog.Invalidate();
        if (BrowserSessionService.IsAuthenticated)
        {
            RefreshHomeFeed(true);
        }
        else if (view == ViewKind.Home)
        {
            RefreshList(true);
        }
        if (view == ViewKind.Settings) RefreshSettings();
    }

    void UpdateAccountAvatarButton()
    {
        if (btnTopAccount == null) return;
        string url = BrowserSessionService.IsAuthenticated ? BrowserSessionService.AccountPhotoUrl : "";
        string key = !string.IsNullOrEmpty(url) ? ("url:" + url) : null;
        if (btnTopAccount.AvatarKey != key)
        {
            btnTopAccount.AvatarKey = key;
            btnTopAccount.Invalidate();
        }
    }

    void OpenAccountDialog()
    {
        if (accountDialog == null) return;
        HidePlayer();
        if (btnTopAccount != null) { btnTopAccount.Active = true; btnTopAccount.Invalidate(); }
        accountDialog.ShowOverlay(this);
    }

    void ImportAccountCookiesInteractive()
    {
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "Import YouTube / Google cookies.txt";
            ofd.Filter = "Cookies files (*.txt;*.json)|*.txt;*.json|All files (*.*)|*.*";
            try
            {
                List<string> dl = BrowserSessionService.GetDownloadsSearchDirs();
                if (dl.Count > 0) ofd.InitialDirectory = dl[0];
            }
            catch { }
            if (ofd.ShowDialog(this) != DialogResult.OK) return;

            string content = "";
            try { content = System.IO.File.ReadAllText(ofd.FileName, System.Text.Encoding.UTF8); }
            catch { }
            BrowserSessionService.CookiesImportCandidateResult prep = BrowserSessionService.PrepareCookiesImport(content);
            if (!prep.Ok)
            {
                MessageBox.Show(this, string.IsNullOrEmpty(prep.Error)
                    ? "No valid active YouTube Music session was found in that file."
                    : prep.Error,
                    "Import cookies", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (prep.Accounts != null && prep.Accounts.Count > 1)
            {
                using (CookiesConnectDialog picker = new CookiesConnectDialog(prep))
                {
                    if (picker.ShowDialog(this) == DialogResult.OK && picker.Connected)
                    {
                        SaveSettings();
                        OnBrowserSessionChanged();
                    }
                }
                return;
            }
            if (BrowserSessionService.FinalizeCookiesImport(prep, null))
            {
                SaveSettings();
                OnBrowserSessionChanged();
            }
            else
            {
                MessageBox.Show(this, "No valid active YouTube Music session was found in that file.",
                    "Import cookies", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    void RefreshHomeFeed(bool force)
    {
        if (force)
        {
            liveHomeLoaded = false;
            liveHomeLoading = false;
            recLoading = false;
        }
        LoadLiveHomePage(ActiveHomeChipParams());
        RefreshRecs(true);
    }

    void UpdateRecommendationsForPlayingTrack(Track t)
    {
        if (!recsEnabled || t == null || string.IsNullOrEmpty(t.VideoId)) return;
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
                        lastPlayedRelatedSongs = nextRel;

                        // Mix newly related songs into recTracks so Quick Picks & Daily Discover update immediately
                        HashSet<string> seenSrc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        List<Track> merged = new List<Track>();
                        foreach (Track rt in nextRel.Take(6))
                            if (seenSrc.Add(rt.Src)) merged.Add(rt);
                        foreach (Track rt in recTracks)
                            if (seenSrc.Add(rt.Src) && merged.Count < 20) merged.Add(rt);
                        recTracks = merged;
                    }
                    if (relLists.Count > 0)
                    {
                        List<DiscographyItem> mergedComm = new List<DiscographyItem>();
                        HashSet<string> seenComm = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (DiscographyItem di in relLists)
                        {
                            string dk = !string.IsNullOrEmpty(di.BrowseId) ? di.BrowseId : di.Title;
                            if (seenComm.Add(dk)) mergedComm.Add(di);
                        }
                        foreach (DiscographyItem di in homeCommunityPlaylists)
                        {
                            string dk = !string.IsNullOrEmpty(di.BrowseId) ? di.BrowseId : di.Title;
                            if (seenComm.Add(dk) && mergedComm.Count < 12) mergedComm.Add(di);
                        }
                        homeCommunityPlaylists = mergedComm;
                    }
                    if (view == ViewKind.Home) RefreshList(true);
                }));
            }
            catch { }
        });
    }

    // Home: 3-4 artists you like (picked differently every launch/refresh) with Similar-To, Trending, Community Playlists, & Daily Discover mix
    void RefreshRecs(bool force)
    {
        if (!recsEnabled) return;
        if (BrowserSessionService.IsAuthenticated)
        {
            // Browser Google account detected: use pure YouTube Music account taste, no local taste mixing
            homeSections = new List<HomeSection>();
            recTracks = new List<Track>();
            lastPlayedRelatedSongs = new List<Track>();
            homeCommunityPlaylists = new List<DiscographyItem>();
            recLoading = false;
            recAt = DateTime.Now;
            if (view == ViewKind.Home) RefreshList(true);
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
                    if (view == ViewKind.Home) RefreshList(true);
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
        List<string> commSongSeeds = songSeedVids.OrderBy(x => rnd.Next()).Take(2).ToList();
        List<string> commArtistSeeds = pool.OrderBy(x => rnd.Next()).Take(3).ToList();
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
                            if (view == ViewKind.Home) RefreshList(true);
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
                            List<OnlineItem> aSongs = new List<OnlineItem>();
                            MetrolistBrowse.FetchArtistBrowse("", saName, aInfo, aSongs);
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
            if (view == ViewKind.Home) RefreshList(true);
            return;
        }

        List<string> picked = WeightedPick(pool, Math.Min(4, pool.Count), rnd);
        List<string> extra = pool.Where(x => !picked.Contains(x)).OrderBy(x => rnd.Next()).Take(4).ToList();
        List<string> queries = new List<string>(picked);
        queries.AddRange(extra);
        foreach (string term in Taste.TopTerms(3).OrderBy(x => rnd.Next()).Take(2))
            if (!queries.Exists(x => Fuzzy.Norm(x) == Fuzzy.Norm(term))) queries.Add(term);

        int left = queries.Count;
        Dictionary<string, List<OnlineItem>> gotItems = new Dictionary<string, List<OnlineItem>>();
        Dictionary<string, List<ChannelItem>> gotChans = new Dictionary<string, List<ChannelItem>>();
        object lk = new object();
        foreach (string q0 in queries)
        {
            string q = q0;
            YtDlp.SearchAll(q, 20, delegate(List<OnlineItem> items, List<ChannelItem> chans, string err, string token)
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
                            ChannelItem ch = chans0 == null ? null : chans0.Find(c => YtDlp.SameArtist(c.Name, a));
                            List<OnlineItem> mine = items0.Where(x => YtDlp.SameArtist(x.Uploader, a) || (ch != null && x.ChannelId == ch.Id) ||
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
                                mix.AddRange(l.Where(x => YtDlp.SameArtist(x.Uploader, a) || x.Title.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0).Take(8));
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
                        if (view == ViewKind.Home) RefreshList(true);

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
                                        if ((simPool.Count > 0 || extraRelSongs.Count > 0) && view == ViewKind.Home) RefreshList(true);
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
        if (view == ViewKind.Home) RefreshList(true);
    }

    internal static bool TrackMatchesArtist(Track t, string artistName)
    {
        if (t == null || string.IsNullOrEmpty(artistName)) return false;
        if (string.Equals(t.Artist, artistName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t.ArtistShown, artistName, StringComparison.OrdinalIgnoreCase))
            return true;
        List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, t.ChannelId);
        foreach (KeyValuePair<string, string> p in parts)
        {
            if (string.Equals(p.Key, artistName, StringComparison.OrdinalIgnoreCase) ||
                YtDlp.SameArtist(p.Key, artistName))
                return true;
        }
        return false;
    }

    internal static Track FindArtistTrack(IEnumerable<Track> tracks, string artistName, out int matchCount)
    {
        Track first = null;
        matchCount = 0;
        if (tracks == null || string.IsNullOrEmpty(artistName)) return null;
        foreach (Track t in tracks)
        {
            if (TrackMatchesArtist(t, artistName))
            {
                if (first == null) first = t;
                matchCount++;
            }
        }
        return first;
    }

    internal List<string> CollectHomeArtistNames(IEnumerable<Track> speedCandidates, int maxCount)
    {
        List<string> result = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Action<string> addToken = delegate(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            foreach (KeyValuePair<string, string> ap in Track.SplitArtists(raw, null, ""))
            {
                string nm = (ap.Key ?? "").Trim();
                if (nm.Length > 0 && seen.Add(Taste.Key(nm)) && result.Count < maxCount)
                    result.Add(nm);
            }
        };
        foreach (string ta in Taste.ArtistNames(Math.Max(8, maxCount * 2)))
        {
            addToken(ta);
            if (result.Count >= maxCount) return result;
        }
        if (speedCandidates != null)
        {
            foreach (Track ct in speedCandidates)
            {
                if (ct == null) continue;
                foreach (KeyValuePair<string, string> ap in Track.SplitArtists(ct.Artist, ct.Artists, ct.ChannelId))
                {
                    string nm = (ap.Key ?? "").Trim();
                    if (nm.Length > 0 && seen.Add(Taste.Key(nm)) && result.Count < maxCount)
                        result.Add(nm);
                }
                if (result.Count >= maxCount) return result;
            }
        }
        foreach (Track lt in library)
        {
            if (lt == null) continue;
            addToken(lt.Artist);
            if (result.Count >= maxCount) return result;
        }
        return result;
    }

    internal void CacheArtistAvatar(string artistName, string avatarUrl, string channelId)
    {
        string key = Taste.Key(artistName);
        if (string.IsNullOrEmpty(key)) return;
        lock (artistAvatarSync)
        {
            if (!string.IsNullOrEmpty(avatarUrl))
                artistAvatarUrlCache[key] = avatarUrl;
            else if (!artistAvatarUrlCache.ContainsKey(key))
                artistAvatarUrlCache[key] = "";
            if (!string.IsNullOrEmpty(channelId) && channelId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
                artistChannelIdCache[key] = channelId;
        }
        if (!string.IsNullOrEmpty(avatarUrl))
            ArtLoader.Prefetch("url:" + avatarUrl);
    }

    internal string ResolveCachedArtistAvatar(string artistName, string channelIdHint, out string resolvedChId, out bool isResolving)
    {
        resolvedChId = channelIdHint ?? "";
        isResolving = false;
        string key = Taste.Key(artistName);
        if (string.IsNullOrEmpty(key)) return null;

        lock (artistAvatarSync)
        {
            string cachedCh;
            if (artistChannelIdCache.TryGetValue(key, out cachedCh) && !string.IsNullOrEmpty(cachedCh) &&
                (string.IsNullOrEmpty(resolvedChId) || resolvedChId == "UC_ARTIST"))
                resolvedChId = cachedCh;

            string cachedAv;
            if (artistAvatarUrlCache.TryGetValue(key, out cachedAv))
                return string.IsNullOrEmpty(cachedAv) ? null : cachedAv;
        }

        // Check in-memory Home sections & Artist discography before spawning network work
        foreach (HomeSection hs in homeSections)
        {
            if (hs == null) continue;
            if (hs.Ch != null && string.Equals(Taste.Key(hs.Name), key, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(hs.Ch.Avatar))
            {
                CacheArtistAvatar(artistName, hs.Ch.Avatar, hs.Ch.Id);
                if (!string.IsNullOrEmpty(hs.Ch.Id) && (string.IsNullOrEmpty(resolvedChId) || resolvedChId == "UC_ARTIST"))
                    resolvedChId = hs.Ch.Id;
                return hs.Ch.Avatar;
            }
            if (hs.SimilarItems != null)
            {
                foreach (DiscographyItem di in hs.SimilarItems)
                {
                    if (di != null && string.Equals(di.Type, "Artist", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(Taste.Key(di.Title), key, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(di.ThumbUrl))
                    {
                        CacheArtistAvatar(artistName, di.ThumbUrl, di.BrowseId);
                        if (!string.IsNullOrEmpty(di.BrowseId) && (string.IsNullOrEmpty(resolvedChId) || resolvedChId == "UC_ARTIST"))
                            resolvedChId = di.BrowseId;
                        return di.ThumbUrl;
                    }
                }
            }
        }

        isResolving = true;
        QueueArtistAvatarResolve(artistName, resolvedChId == "UC_ARTIST" ? "" : resolvedChId);
        return null;
    }

    internal void PopulateArtistCardAvatar(ShelfCard sc, string artistName, string channelIdHint)
    {
        if (sc == null) return;
        string resolvedChId;
        bool isResolving;
        string av = ResolveCachedArtistAvatar(artistName, channelIdHint, out resolvedChId, out isResolving);
        if (!string.IsNullOrEmpty(resolvedChId) && resolvedChId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
            sc.BrowseId = resolvedChId;
        else if (string.IsNullOrEmpty(sc.BrowseId))
            sc.BrowseId = "UC_ARTIST";
        sc.ImgKey = !string.IsNullOrEmpty(av) ? ("url:" + av) : null;
        sc.ImgPending = isResolving;
    }

    void QueueArtistAvatarResolve(string artistName, string channelIdHint)
    {
        string key = Taste.Key(artistName);
        if (string.IsNullOrEmpty(key)) return;
        lock (artistAvatarSync)
        {
            if (artistAvatarUrlCache.ContainsKey(key) || artistAvatarPending.Contains(key)) return;
            artistAvatarPending.Add(key);
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            string foundAvatar = "";
            string foundId = channelIdHint ?? "";
            try
            {
                ArtistInfo aInfo = new ArtistInfo();
                List<OnlineItem> aSongs = new List<OnlineItem>();
                MetrolistBrowse.FetchArtistBrowse(foundId, artistName, aInfo, aSongs);
                if (string.IsNullOrEmpty(aInfo.Avatar) && !string.IsNullOrEmpty(foundId))
                {
                    ArtistInfo fallbackInfo = new ArtistInfo();
                    List<OnlineItem> fallbackSongs = new List<OnlineItem>();
                    MetrolistBrowse.FetchArtistBrowse("", artistName, fallbackInfo, fallbackSongs);
                    if (!string.IsNullOrEmpty(fallbackInfo.Avatar)) aInfo = fallbackInfo;
                    else if (string.IsNullOrEmpty(aInfo.Id) && !string.IsNullOrEmpty(fallbackInfo.Id)) aInfo.Id = fallbackInfo.Id;
                }
                foundAvatar = aInfo.Avatar ?? "";
                if (!string.IsNullOrEmpty(aInfo.Id)) foundId = aInfo.Id;
            }
            catch { }
            finally
            {
                lock (artistAvatarSync)
                {
                    artistAvatarPending.Remove(key);
                    artistAvatarUrlCache[key] = foundAvatar;
                    if (!string.IsNullOrEmpty(foundId) && foundId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
                        artistChannelIdCache[key] = foundId;
                }
                if (!string.IsNullOrEmpty(foundAvatar))
                    ArtLoader.Prefetch("url:" + foundAvatar);
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (view == ViewKind.Home || view == ViewKind.Stats) RefreshList(true);
                            else if (list != null) list.Invalidate();
                        }));
                    }
                }
                catch { }
            }
        });
    }

    // seconds heard of the song that is being left: feeds the taste profile
    void RecordListen()
    {
        if (cur != null && listenSec > 0) Taste.Played(cur, listenSec, cur.Dur);
        listenSec = 0;
    }

    void OnListHover(int idx)
    {
        hoverIdx = idx;
        hoverTimer.Stop();
        if (idx >= 0) hoverTimer.Start();
    }

    void OnHoverTimer(object sender, EventArgs e)
    {
        hoverTimer.Stop();
        // (nothing to prepare on hover any more: mpv opens the song itself when it is played)
    }
}
