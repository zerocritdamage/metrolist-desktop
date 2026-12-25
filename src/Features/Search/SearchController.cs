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
    //  1:1 Metrolist OnlineSearchViewModel & ArtistViewModel Logic
    //  (OnlineSearchResult.kt, YouTube.searchSummary, YouTube.search)
    // ===============================================================
    void DoOnlineSearch(string q)
    {
        q = (q ?? "").Trim();
        if (q.Length == 0) return;
        if (HandleYouTubeDeepLink(q)) return;
        onlineQuery = q;
        if (search != null && !string.Equals((search.Query ?? "").Trim(), q, StringComparison.OrdinalIgnoreCase))
            search.SetQueryQuiet(q);
        if (view != ViewKind.Search)
        {
            HidePlayer();
            ClearSavedViewScroll(ViewKind.Search);
            SetView(ViewKind.Search);
        }
        if (!pauseSearchHistory)
        {
            searchHistoryTerms.RemoveAll(x => string.Equals(x, q, StringComparison.OrdinalIgnoreCase));
            searchHistoryTerms.Insert(0, q);
            if (searchHistoryTerms.Count > 25) searchHistoryTerms.RemoveAt(searchHistoryTerms.Count - 1);
            SaveRecentSearches();
        }

        searchSuggestQueries.Clear();
        searchSuggestItems.Clear();
        onlineResults = new List<Track>();
        searchSummarySections = new List<SearchSummarySection>();
        searchFilteredItems = new List<SearchYTItem>();
        pluginSearchSections = new List<Metrolist.Plugins.PluginSearchSection>();
        onlineStatus = "";
        searching = true;
        if (!pauseSearchHistory) Taste.Searched(q);
        RefreshList(false);
        int gen = ++searchGen;
        onlineToken = null;

        Metrolist.Plugins.ISearchProviderPlugin urlPlugin = PluginManager.FindUrlSearchPlugin(q);
        if (urlPlugin != null)
        {
            List<Metrolist.Plugins.ISearchProviderPlugin> providers = PluginManager.GetSearchProviders();
            int pIdx = providers.IndexOf(urlPlugin);
            if (pIdx >= 0) searchFilterChip = MetrolistBrowse.SearchFilterLabels.Length + pIdx;
            RunPluginSearch(urlPlugin, q, gen, true);
            return;
        }

        RunMetrolistSearch(q, searchFilterChip, gen);
    }

    string[] GetSearchFilterLabels()
    {
        List<Metrolist.Plugins.ISearchProviderPlugin> providers = PluginManager.GetSearchProviders();
        if (providers.Count == 0) return MetrolistBrowse.SearchFilterLabels;
        string[] baseLabels = MetrolistBrowse.SearchFilterLabels;
        string[] combined = new string[baseLabels.Length + providers.Count];
        Array.Copy(baseLabels, combined, baseLabels.Length);
        for (int i = 0; i < providers.Count; i++)
        {
            string lbl = "";
            try { lbl = providers[i].SearchTabLabel; } catch { }
            combined[baseLabels.Length + i] = !string.IsNullOrEmpty(lbl) ? lbl : providers[i].Name;
        }
        return combined;
    }

    Metrolist.Plugins.ISearchProviderPlugin GetSearchPluginForChip(int chipIdx)
    {
        int baseLen = MetrolistBrowse.SearchFilterLabels.Length;
        if (chipIdx < baseLen) return null;
        List<Metrolist.Plugins.ISearchProviderPlugin> providers = PluginManager.GetSearchProviders();
        int idx = chipIdx - baseLen;
        if (idx >= 0 && idx < providers.Count) return providers[idx];
        return null;
    }

    void RunMetrolistSearch(string q, int chipIdx, int gen)
    {
        Metrolist.Plugins.ISearchProviderPlugin sp = GetSearchPluginForChip(chipIdx);
        if (sp != null)
        {
            bool isUrl = false;
            try { isUrl = sp.CanHandleUrl(q); } catch { }
            RunPluginSearch(sp, q, gen, isUrl);
            return;
        }
        if (chipIdx >= MetrolistBrowse.SearchFilterLabels.Length)
        {
            chipIdx = 0;
            searchFilterChip = 0;
        }
        activePluginSearchProvider = null;
        pluginSearchSections.Clear();
        if (chipIdx <= 0)
        {
            // All tab -> YouTube.searchSummary(WEB_REMIX, query)
            MetrolistBrowse.FetchSearchSummary(q, delegate(List<SearchSummarySection> sections, string err)
            {
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (gen != searchGen) return;
                        if (sections != null && sections.Count > 0)
                        {
                            searching = false;
                            searchSummarySections = sections;
                            List<Track> allSongs = new List<Track>();
                            foreach (SearchSummarySection sec in sections)
                            {
                                foreach (SearchYTItem yt in sec.Items)
                                {
                                    if ((yt.Kind == 0 || yt.Kind == 1) && !string.IsNullOrEmpty(yt.Id))
                                    {
                                        Track t = GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year);
                                        allSongs.Add(t);
                                    }
                                }
                            }
                            onlineResults = allSongs;
                            onlineStatus = "";
                            if (view == ViewKind.Search) { LayoutAll(); RefreshList(false); }
                        }
                        else
                        {
                            // Fallback if WEB_REMIX summary returned empty
                            FallbackSearch(q, gen);
                        }
                    }));
                }
                catch { }
            });
        }
        else
        {
            // Filtered tab -> YouTube.search(WEB_REMIX, query, SearchFilter)
            string filterParam = chipIdx < MetrolistBrowse.SearchFilterParams.Length ? MetrolistBrowse.SearchFilterParams[chipIdx] : "";
            MetrolistBrowse.FetchSearchFiltered(q, filterParam, delegate(List<SearchYTItem> items, string err)
            {
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (gen != searchGen) return;
                        searching = false;
                        searchFilteredItems = items ?? new List<SearchYTItem>();
                        List<Track> allSongs = new List<Track>();
                        foreach (SearchYTItem yt in searchFilteredItems)
                        {
                            if ((yt.Kind == 0 || yt.Kind == 1) && !string.IsNullOrEmpty(yt.Id))
                            {
                                Track t = GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year);
                                allSongs.Add(t);
                            }
                        }
                        onlineResults = allSongs;
                        onlineStatus = searchFilteredItems.Count > 0 ? "" : (err ?? "No results found.");
                        if (view == ViewKind.Search) { LayoutAll(); RefreshList(false); }
                    }));
                }
                catch { }
            });
        }
    }

    void RunPluginSearch(Metrolist.Plugins.ISearchProviderPlugin plugin, string q, int gen, bool isUrl)
    {
        activePluginSearchProvider = plugin;
        pluginSearchSections = new List<Metrolist.Plugins.PluginSearchSection>();
        ThreadPool.QueueUserWorkItem(delegate
        {
            Metrolist.Plugins.PluginSearchResult res = null;
            string err = "";
            try
            {
                res = isUrl ? plugin.ResolveUrl(q) : plugin.Search(q);
            }
            catch (Exception ex)
            {
                err = "Plugin error: " + ex.Message;
            }
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != searchGen || IsDisposed) return;
                    searching = false;
                    pluginSearchSections = (res != null && res.Sections != null)
                        ? res.Sections
                        : new List<Metrolist.Plugins.PluginSearchSection>();
                    bool anyItems = false;
                    for (int i = 0; i < pluginSearchSections.Count; i++)
                    {
                        if (pluginSearchSections[i] != null && pluginSearchSections[i].Items != null && pluginSearchSections[i].Items.Count > 0)
                        {
                            anyItems = true;
                            break;
                        }
                    }
                    if (!string.IsNullOrEmpty(err))
                        onlineStatus = err;
                    else if (res != null && !string.IsNullOrEmpty(res.Error))
                        onlineStatus = res.Error;
                    else
                        onlineStatus = anyItems ? "" : "No results found.";
                    if (view == ViewKind.Search) { LayoutAll(); RefreshList(false); }
                }));
            }
            catch { }
        });
    }

    void ActivatePluginSearchItem(Metrolist.Plugins.PluginSearchItem item, Metrolist.Plugins.ISearchProviderPlugin plugin)
    {
        if (item == null) return;
        if (item.Kind == Metrolist.Plugins.PluginSearchItemKind.Track)
        {
            ResolveAndPlayPluginTrack(item, delegate(Track t)
            {
                StartQueue(new List<Track> { t }, 0, false);
            });
            return;
        }
        if (item.Kind == Metrolist.Plugins.PluginSearchItemKind.Artist)
        {
            OpenArtistPage(item.Title, "", item.ThumbUrl, true);
            return;
        }
        if (plugin == null) return;
        searching = true;
        onlineStatus = "";
        pluginSearchSections = new List<Metrolist.Plugins.PluginSearchSection>();
        int gen = ++searchGen;
        if (view == ViewKind.Search) { LayoutAll(); RefreshList(false); }
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<Metrolist.Plugins.PluginSearchItem> tracks = null;
            string err = "";
            try { tracks = plugin.GetCollectionTracks(item); }
            catch (Exception ex) { err = "Failed to load tracks: " + ex.Message; }
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != searchGen || IsDisposed) return;
                    searching = false;
                    if (tracks != null && tracks.Count > 0)
                    {
                        Metrolist.Plugins.PluginSearchSection sec = new Metrolist.Plugins.PluginSearchSection
                        {
                            Title = !string.IsNullOrEmpty(item.Title) ? item.Title : "Tracks",
                            Items = tracks
                        };
                        pluginSearchSections = new List<Metrolist.Plugins.PluginSearchSection> { sec };
                        onlineStatus = "";
                    }
                    else
                    {
                        onlineStatus = !string.IsNullOrEmpty(err) ? err : "No tracks found.";
                        if (undoSnackbar != null)
                            undoSnackbar.ShowNotice("Plugin", onlineStatus, null, 3000, null);
                    }
                    if (view == ViewKind.Search) { LayoutAll(); RefreshList(false); }
                }));
            }
            catch { }
        });
    }

    void ResolveAndPlayPluginTrack(Metrolist.Plugins.PluginSearchItem item, Action<Track> onResolved)
    {
        if (item == null || onResolved == null) return;
        string cacheKey = (item.Id ?? "") + "|" + (item.Title ?? "") + "|" + (item.Artist ?? "");
        Track cached;
        if (pluginResolvedTrackCache.TryGetValue(cacheKey, out cached) && cached != null)
        {
            onResolved(cached);
            return;
        }
        if (undoSnackbar != null)
            undoSnackbar.ShowNotice("Matching track", item.Title ?? "Song", null, 2500, null);

        ImportedTrackRow row = new ImportedTrackRow
        {
            Title = item.Title ?? "",
            Artist = item.Artist ?? "",
            Dur = item.DurationSeconds
        };
        ThreadPool.QueueUserWorkItem(delegate
        {
            Track resolved = null;
            try
            {
                resolved = PlaylistImportDialog.ResolveImportedRow(row, delegate(string vid, string t, string a, int dur)
                {
                    return GetOnline(vid, t, a, dur, "", item.Album ?? "", item.Year);
                });
            }
            catch { }
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (resolved == null)
                    {
                        if (undoSnackbar != null)
                            undoSnackbar.ShowError("Not found", "Could not match \"" + (item.Title ?? "") + "\" on YouTube Music.", null, 3500);
                        return;
                    }
                    if (!string.IsNullOrEmpty(item.ThumbUrl) && string.IsNullOrEmpty(ArtLoader.GetTrackArtUrl(resolved.Src)))
                        ArtLoader.RegisterTrackThumb(resolved.Src, item.ThumbUrl);
                    pluginResolvedTrackCache[cacheKey] = resolved;
                    onResolved(resolved);
                }));
            }
            catch { }
        });
    }

    void FallbackSearch(string q, int gen)
    {
        YouTubeCatalogService.SearchAll(q, 25, delegate(List<OnlineItem> items, List<ChannelItem> chans, string err, string token)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != searchGen) return;
                    searching = false;
                    onlineToken = token;
                    List<Track> res = new List<Track>();
                    SearchSummarySection sec = new SearchSummarySection { Title = "Songs" };
                    foreach (OnlineItem it in items)
                    {
                        res.Add(GetOnline(it.Id, it.Title, it.Uploader, it.Dur, it.ChannelId, null, 0, it.Artists));
                        sec.Items.Add(new SearchYTItem
                        {
                            Kind = 0,
                            Id = it.Id,
                            Title = it.Title,
                            Artist = it.Uploader,
                            ChannelId = it.ChannelId,
                            Dur = it.Dur
                        });
                    }
                    onlineResults = res;
                    if (sec.Items.Count > 0)
                        searchSummarySections = new List<SearchSummarySection> { sec };
                    onlineStatus = res.Count > 0 ? "" : (err ?? "No results.");
                    if (view == ViewKind.Search) { LayoutAll(); RefreshList(false); }
                }));
            }
            catch { }
        });
    }

    static string RecentSearchKey(RecentSearchItem it)
    {
        if (it == null) return "";
        if ((it.Kind == 0 || it.Kind == 1) && !string.IsNullOrEmpty(it.Id))
            return "T:" + it.Id;
        if (it.Kind == 3)
            return "A:" + (!string.IsNullOrEmpty(it.ChannelId) ? it.ChannelId : (it.Title ?? ""));
        return "B:" + (!string.IsNullOrEmpty(it.BrowseId) ? it.BrowseId : (!string.IsNullOrEmpty(it.Id) ? it.Id : (it.Title ?? "")));
    }

    void UpsertRecentSearchItem(RecentSearchItem item)
    {
        if (pauseSearchHistory || item == null) return;
        string key = RecentSearchKey(item);
        if (!string.IsNullOrEmpty(key))
            recentSearchItems.RemoveAll(x => string.Equals(RecentSearchKey(x), key, StringComparison.OrdinalIgnoreCase));
        recentSearchItems.Insert(0, item);
        if (recentSearchItems.Count > 16)
            recentSearchItems.RemoveRange(16, recentSearchItems.Count - 16);
        SaveRecentSearches();
    }

    void RecordRecentSearchItem(SearchYTItem yt)
    {
        if (yt == null) return;
        UpsertRecentSearchItem(new RecentSearchItem
        {
            Kind = yt.Kind,
            Id = yt.Id ?? "",
            Title = yt.Title ?? "",
            Artist = yt.Artist ?? "",
            Subtitle = yt.Subtitle ?? "",
            ThumbUrl = yt.ThumbUrl ?? "",
            ChannelId = yt.ChannelId ?? "",
            BrowseId = yt.BrowseId ?? "",
            Dur = yt.Dur
        });
    }

    void RecordRecentSearchTrack(Track t, string subtitle)
    {
        if (t == null || !t.IsOnline || string.IsNullOrEmpty(t.VideoId)) return;
        string sub = !string.IsNullOrEmpty(subtitle) ? subtitle : (t.ArtistShown ?? "");
        UpsertRecentSearchItem(new RecentSearchItem
        {
            Kind = 0,
            Id = t.VideoId,
            Title = t.Title ?? "",
            Artist = t.ArtistShown ?? "",
            Subtitle = sub,
            ThumbUrl = ArtLoader.GetTrackArtUrl(t.Src) ?? "",
            ChannelId = t.ChannelId ?? "",
            BrowseId = "",
            Dur = t.Dur
        });
    }

    void ActivateSearchYTItem(SearchYTItem yt)
    {
        if (yt == null) return;
        if (view == ViewKind.Search) RecordRecentSearchItem(yt);
        if (yt.Kind == 0 || yt.Kind == 1)
        {
            Track t = GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year);
            StartQueue(new List<Track> { t }, 0, false);
        }
        else if (yt.Kind == 3)
        {
            OpenArtistPage(yt.Title, yt.ChannelId, yt.ThumbUrl, true);
        }
        else if (yt.Kind == 2 || yt.Kind == 4)
        {
            OpenAlbumPage(yt.BrowseId, yt.Title, yt.Artist, yt.ThumbUrl, yt.Year > 0 ? yt.Year.ToString() : yt.Subtitle);
        }
    }

    // scrolled near the bottom of the search results: fetch the next page
    void LoadMoreOnline()
    {
        if (view == ViewKind.Artist || (view == ViewKind.ArtistItems && artistItemsIsSongs)) { RevealArtist(); return; }
        if (view != ViewKind.Search || onlineToken == null || loadingMore || searching || onlineResults.Count == 0) return;
        loadingMore = true;
        string tok = onlineToken;
        int gen = searchGen;
        RefreshList(true);
        YouTubeCatalogService.SearchMore(tok, delegate(List<OnlineItem> items, string next)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    loadingMore = false;
                    if (gen != searchGen) return;
                    onlineToken = items.Count > 0 ? next : null;
                    List<Track> added = new List<Track>();
                    foreach (OnlineItem it in items)
                    {
                        Track t = GetOnline(it.Id, it.Title, it.Uploader, it.Dur, it.ChannelId, null, 0, it.Artists);
                        if (!onlineResults.Contains(t)) { onlineResults.Add(t); added.Add(t); }
                    }
                    if (view == ViewKind.Search) RefreshList(true);
                }));
            }
            catch { }
        });
    }

    // Artist page: everything the artist has (YouTube channel + search) streamed like a proper artist page
    void OpenArtist(Track t)
    {
        if (t == null || string.IsNullOrEmpty(t.Artist)) return;
        OpenArtistSplitOrDirect(t.Artist, t.Artists, t.IsOnline ? (t.ChannelId ?? "") : "", t.IsOnline);
    }

    void OpenArtistSplitOrDirect(string rawName, List<KeyValuePair<string, string>> explicitArtists, string channelId, bool online)
    {
        List<KeyValuePair<string, string>> parts = Track.SplitArtists(rawName, explicitArtists, channelId);
        if (parts.Count > 0)
        {
            OpenArtistPage(parts[0].Key, parts[0].Value, null, online);
            return;
        }
        OpenArtistPage(rawName, channelId, null, online);
    }

    void OpenArtistPage(string name, string channelId, string avatar, bool online)
    {
        if (string.IsNullOrEmpty(name)) return;
        if (view == ViewKind.Artist && !artistLoading && (artistTracks.Count > 0 || artistPool.Count > 0) &&
            string.Equals(artistName, name, StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrEmpty(channelId) || string.IsNullOrEmpty(artistChannel) ||
             string.Equals(artistChannel, channelId, StringComparison.OrdinalIgnoreCase)))
        {
            if (expressiveDrawer != null && expressiveDrawer.Visible) expressiveDrawer.CloseOverlay(true);
            return;
        }
        if (view != ViewKind.Artist && view != ViewKind.ArtistItems && view != ViewKind.Album) backView = view;
        artistName = name;
        artistChannel = channelId ?? "";
        artistAvatar = avatar ?? "";
        artistBanner = "";
        artistSubs = "";
        artistAudience = "";
        artistViewCount = "";
        artistBio = "";
        artistRadioPlaylistId = "";
        artistRadioVideoId = "";
        artistVerified = false;
        artistErr = "";
        artistTracks = new List<Track>();
        artistDiscography = new List<DiscographyItem>();
        artistPool = new List<OnlineItem>();
        artistShown = 0;
        artistToken = null;
        artistFetching = false;
        artistWantMore = false;
        int gen = ++artistGen;
        Taste.ArtistOpened(name);

        if (string.IsNullOrEmpty(artistAvatar))
        {
            string unusedCh;
            bool unusedPending;
            string cachedAv = ResolveCachedArtistAvatar(name, artistChannel, out unusedCh, out unusedPending);
            if (!string.IsNullOrEmpty(cachedAv)) artistAvatar = cachedAv;
        }
        if (!online)
        {
            artistLoading = false;
            artistTracks = library.Where(x => TrackMatchesArtist(x, name))
                .OrderBy(x => x.AlbumShown, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.No == 0 ? int.MaxValue : x.No).ThenBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
            ClearSavedViewScroll(ViewKind.Artist);
            ClearSavedViewScroll(ViewKind.ArtistItems);
            SetView(ViewKind.Artist);
            return;
        }

        artistLoading = true;
        ClearSavedViewScroll(ViewKind.Artist);
        ClearSavedViewScroll(ViewKind.ArtistItems);
        SetView(ViewKind.Artist);
        YouTubeCatalogService.ArtistPage(name, artistChannel, avatar, delegate(ArtistInfo info, List<OnlineItem> items, string token, bool final, string err)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != artistGen) return;
                    if (items.Count > 0 || final)
                    {
                        artistPool = new List<OnlineItem>(items);
                        artistToken = token;
                        artistShown = artistPool.Count;
                    }
                    if (info != null)
                    {
                        if (info.Verified) artistVerified = true;
                        if (!string.IsNullOrEmpty(info.Avatar)) artistAvatar = info.Avatar;
                        if (!string.IsNullOrEmpty(info.Banner)) artistBanner = info.Banner;
                        if (!string.IsNullOrEmpty(info.Subs)) artistSubs = info.Subs;
                        if (!string.IsNullOrEmpty(info.Audience)) artistAudience = info.Audience;
                        if (!string.IsNullOrEmpty(info.ViewCount)) artistViewCount = info.ViewCount;
                        if (!string.IsNullOrEmpty(info.Bio)) artistBio = info.Bio;
                        if (!string.IsNullOrEmpty(info.Id)) artistChannel = info.Id;
                        if (!string.IsNullOrEmpty(info.RadioPlaylistId)) artistRadioPlaylistId = info.RadioPlaylistId;
                        if (!string.IsNullOrEmpty(info.RadioVideoId)) artistRadioVideoId = info.RadioVideoId;
                        if (info.IsSubscribed && !string.IsNullOrEmpty(ArtistSubKey()))
                            subscribedArtists.Add(ArtistSubKey());
                        CacheArtistAvatar(name, artistAvatar, artistChannel);
                        if (!string.IsNullOrEmpty(artistBanner)) ArtLoader.GetBanner("url:" + artistBanner);
                        if (info.Discography != null && info.Discography.Count > 0)
                            artistDiscography = new List<DiscographyItem>(info.Discography);
                    }
                    if (final || items.Count > 0) artistLoading = false;
                    if (final) artistErr = artistPool.Count > 0 ? "" : (err ?? "No songs found.");
                    RebuildArtistTracks();
                    if (view == ViewKind.Artist || view == ViewKind.ArtistItems) RefreshList(true);
                }));
            }
            catch { }
        });
    }

    string ArtistSubKey()
    {
        if (!string.IsNullOrEmpty(artistChannel) && artistChannel.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
            return artistChannel;
        return (artistName ?? "").Trim();
    }

    bool IsArtistSubscribed()
    {
        string k = ArtistSubKey();
        if (!string.IsNullOrEmpty(k) && subscribedArtists.Contains(k)) return true;
        string nm = (artistName ?? "").Trim();
        return !string.IsNullOrEmpty(nm) && subscribedArtists.Contains(nm);
    }

    void ToggleArtistSubscribe()
    {
        string k = ArtistSubKey();
        string nm = (artistName ?? "").Trim();
        string cid = (artistChannel ?? "").Trim();
        bool nowSub;
        if (IsArtistSubscribed())
        {
            if (!string.IsNullOrEmpty(k)) subscribedArtists.Remove(k);
            if (!string.IsNullOrEmpty(nm)) subscribedArtists.Remove(nm);
            if (!string.IsNullOrEmpty(cid)) subscribedArtists.Remove(cid);
            for (int i = syncedAccountArtists.Count - 1; i >= 0; i--)
            {
                SyncedArtistInfo sa = syncedAccountArtists[i];
                if (sa == null) { syncedAccountArtists.RemoveAt(i); continue; }
                bool matchCid = !string.IsNullOrEmpty(cid) && string.Equals(sa.ChannelId, cid, StringComparison.OrdinalIgnoreCase);
                bool matchNm = !string.IsNullOrEmpty(nm) && string.Equals(sa.Name, nm, StringComparison.OrdinalIgnoreCase);
                if (matchCid || matchNm) syncedAccountArtists.RemoveAt(i);
            }
            nowSub = false;
        }
        else
        {
            if (!string.IsNullOrEmpty(k)) subscribedArtists.Add(k);
            if (!string.IsNullOrEmpty(cid)) subscribedArtists.Add(cid);
            if (!string.IsNullOrEmpty(nm))
            {
                bool found = false;
                for (int i = 0; i < syncedAccountArtists.Count; i++)
                {
                    SyncedArtistInfo sa = syncedAccountArtists[i];
                    if (sa == null) continue;
                    if ((!string.IsNullOrEmpty(cid) && string.Equals(sa.ChannelId, cid, StringComparison.OrdinalIgnoreCase))
                        || string.Equals(sa.Name, nm, StringComparison.OrdinalIgnoreCase))
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    SyncedArtistInfo add = new SyncedArtistInfo();
                    add.Name = nm;
                    add.ChannelId = cid;
                    add.ThumbUrl = artistAvatar ?? "";
                    syncedAccountArtists.Add(add);
                }
            }
            nowSub = true;
            if (list != null) list.TriggerSubscribeConfetti();
        }
        SaveSyncedArtists();
        SaveSettings();
        if (!string.IsNullOrEmpty(cid) && cid.StartsWith("UC", StringComparison.OrdinalIgnoreCase) && CanSyncWritesToYouTube())
            MetrolistBrowse.SyncSubscribeChannelAsync(cid, nowSub, null);
        if (list != null && list.Rows.Count > 0 && list.Rows[0].Hero)
        {
            list.Rows[0].HeroSubscribed = nowSub;
            list.Invalidate();
        }
    }

    void StartArtistRadio()
    {
        if (!string.IsNullOrEmpty(artistRadioPlaylistId))
        {
            MetrolistBrowse.FetchArtistRadioQueue(artistRadioPlaylistId, artistRadioVideoId, delegate(List<OnlineItem> items)
            {
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        List<Track> trs = new List<Track>();
                        foreach (OnlineItem it in items)
                        {
                            trs.Add(GetOnline(it.Id, it.Title, string.IsNullOrEmpty(it.Uploader) ? artistName : it.Uploader,
                                              it.Dur, string.IsNullOrEmpty(it.ChannelId) ? artistChannel : it.ChannelId,
                                              it.Album, it.Year, it.Artists));
                        }
                        if (trs.Count > 0)
                        {
                            if (!autoPlayRadio) { autoPlayRadio = true; SaveSettings(); }
                            StartPickedTrack(trs[0], trs);
                        }
                        else if (artistTracks.Count > 0 && artistTracks[0].IsOnline && !string.IsNullOrEmpty(artistTracks[0].VideoId))
                            StartRadioForTrack(artistTracks[0]);
                        else if (artistTracks.Count > 0)
                        {
                            if (!autoPlayRadio) { autoPlayRadio = true; SaveSettings(); }
                            StartPickedTrack(artistTracks[rnd.Next(artistTracks.Count)], artistTracks);
                        }
                    }));
                }
                catch { }
            });
            return;
        }
        if (artistTracks.Count > 0 && artistTracks[0].IsOnline && !string.IsNullOrEmpty(artistTracks[0].VideoId))
            StartRadioForTrack(artistTracks[0]);
        else if (artistTracks.Count > 0)
        {
            if (!autoPlayRadio) { autoPlayRadio = true; SaveSettings(); }
            StartPickedTrack(artistTracks[rnd.Next(artistTracks.Count)], artistTracks);
        }
    }

    void OpenArtistMoreMenu(Point clientPt)
    {
        string imgKey = !string.IsNullOrEmpty(artistAvatar) ? ("url:" + artistAvatar)
                      : (!string.IsNullOrEmpty(artistBanner) ? ("url:" + artistBanner) : "");
        OpenArtistDrawer(artistName, artistChannel, imgKey, artistSubs, artistAudience, artistBio, true);
    }

    void OpenAboutArtistDialog()
    {
        string imgKey = !string.IsNullOrEmpty(artistBanner) ? ("url:" + artistBanner)
                      : (!string.IsNullOrEmpty(artistAvatar) ? ("url:" + artistAvatar) : null);
        List<string> photoKeys = new List<string>();
        if (!string.IsNullOrEmpty(artistBanner)) photoKeys.Add("url:" + artistBanner);
        if (!string.IsNullOrEmpty(artistAvatar) && !string.Equals(artistAvatar, artistBanner, StringComparison.OrdinalIgnoreCase))
            photoKeys.Add("url:" + artistAvatar);

        List<KeyValuePair<string, string>> similar = new List<KeyValuePair<string, string>>();
        List<string> simThumbs = new List<string>();
        if (artistDiscography != null)
        {
            for (int i = 0; i < artistDiscography.Count; i++)
            {
                DiscographyItem di = artistDiscography[i];
                if (di != null && (string.Equals(di.Type, "Artist", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(di.Section, "Fans might also like", StringComparison.OrdinalIgnoreCase)))
                {
                    if (!string.IsNullOrEmpty(di.Title))
                    {
                        similar.Add(new KeyValuePair<string, string>(di.Title, di.BrowseId ?? ""));
                        simThumbs.Add(!string.IsNullOrEmpty(di.ThumbUrl) ? ("url:" + di.ThumbUrl) : "");
                    }
                }
            }
        }

        AboutArtistDialog.Show(this, artistName, imgKey, artistSubs, artistAudience, artistViewCount, artistBio, artistChannel,
            photoKeys, similar, simThumbs, delegate(string simName, string simBid, string simThumb)
            {
                string rawThumb = (!string.IsNullOrEmpty(simThumb) && simThumb.StartsWith("url:", StringComparison.OrdinalIgnoreCase))
                    ? simThumb.Substring(4) : simThumb;
                OpenArtistPage(simName, simBid ?? "", rawThumb, true);
            });
        LayoutAll();
    }

    void OpenAlbumPage(string browseId, string title, string artist, string thumbUrl, string subHint, List<Track> initialTracks = null)
    {
        string targetTitle = title ?? "Album";
        string targetArtist = !string.IsNullOrEmpty(artist) ? artist : artistName;
        bool sameAlbum = !string.IsNullOrEmpty(browseId)
            ? string.Equals(albumBrowseId, browseId, StringComparison.OrdinalIgnoreCase)
            : (string.Equals(albumTitle, targetTitle, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(albumArtist, targetArtist, StringComparison.OrdinalIgnoreCase));
        if (view == ViewKind.Album && !albumLoading && albumTracks.Count > 0 && sameAlbum)
        {
            if (expressiveDrawer != null && expressiveDrawer.Visible) expressiveDrawer.CloseOverlay(true);
            return;
        }
        if (view != ViewKind.Album) albumParentView = view;
        albumBrowseId = browseId ?? "";
        albumTitle = targetTitle;
        albumArtist = targetArtist;
        albumArtistChannelId = string.Equals(albumArtist, artistName, StringComparison.OrdinalIgnoreCase) ? artistChannel : "";
        albumThumbUrl = thumbUrl ?? "";
        albumBookmarked = false;

        int parsedYear = 0;
        if (!string.IsNullOrEmpty(subHint))
        {
            var ym = System.Text.RegularExpressions.Regex.Match(subHint, @"\b(19\d{2}|20\d{2})\b");
            if (ym.Success) int.TryParse(ym.Groups[1].Value, out parsedYear);
        }
        albumYearStr = parsedYear > 0 ? parsedYear.ToString() : "";
        albumMetaStr = "";
        albumDescription = "";
        albumDescExpanded = false;
        albumSortIdx = 0;
        albumSortDesc = false;
        albumSearchOpen = false;
        albumSearchQuery = "";
        albumTracks = initialTracks != null ? new List<Track>(initialTracks) : new List<Track>();
        if (albumTracks.Count > 0)
        {
            int totalSec = 0;
            foreach (Track t in albumTracks) totalSec += Math.Max(0, t.Dur);
            string durStr = totalSec >= 3600
                ? string.Format("{0}:{1:D2}:{2:D2}", totalSec / 3600, (totalSec % 3600) / 60, totalSec % 60)
                : string.Format("{0}:{1:D2}", totalSec / 60, totalSec % 60);
            albumMetaStr = albumTracks.Count + (albumTracks.Count == 1 ? " song \u2022 " : " songs \u2022 ") + durStr;
        }
        albumLoading = albumTracks.Count == 0;
        int gen = ++albumGen;
        ClearSavedViewScroll(ViewKind.Album);
        SetView(ViewKind.Album);

        if (albumTracks.Count > 0 && string.IsNullOrEmpty(albumBrowseId) && !albumTracks[0].IsOnline) return;

        MetrolistBrowse.FetchAlbumPage(albumBrowseId, albumTitle, albumArtist, albumThumbUrl, parsedYear, delegate(AlbumPageData data)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != albumGen) return;
                    albumLoading = false;
                    if (data != null)
                    {
                        if (!string.IsNullOrEmpty(data.Title)) albumTitle = data.Title;
                        if (!string.IsNullOrEmpty(data.Artist)) albumArtist = data.Artist;
                        if (!string.IsNullOrEmpty(data.ArtistChannelId)) albumArtistChannelId = data.ArtistChannelId;
                        if (!string.IsNullOrEmpty(data.ThumbUrl)) albumThumbUrl = data.ThumbUrl;
                        if (data.Year > 0) albumYearStr = data.Year.ToString();
                        if (!string.IsNullOrEmpty(data.SecondSubtitle)) albumMetaStr = data.SecondSubtitle;
                        if (!string.IsNullOrEmpty(data.Description)) albumDescription = data.Description;
                        if (data.Tracks != null && data.Tracks.Count > 0)
                        {
                            List<Track> trs = new List<Track>();
                            foreach (OnlineItem it in data.Tracks)
                            {
                                trs.Add(GetOnline(it.Id, it.Title, string.IsNullOrEmpty(it.Uploader) ? albumArtist : it.Uploader,
                                                  it.Dur, string.IsNullOrEmpty(it.ChannelId) ? albumArtistChannelId : it.ChannelId,
                                                  albumTitle, data.Year > 0 ? data.Year : it.Year));
                            }
                            albumTracks = trs;
                        }
                    }
                    if (view == ViewKind.Album) RefreshList(true);
                }));
            }
            catch { }
        });
    }

    void RebuildArtistTracks()
    {
        List<Track> res = new List<Track>();
        for (int i = 0; i < Math.Min(artistShown, artistPool.Count); i++)
        {
            OnlineItem it = artistPool[i];
            res.Add(GetOnline(it.Id, it.Title, string.IsNullOrEmpty(it.Uploader) ? artistName : it.Uploader, it.Dur,
                              string.IsNullOrEmpty(it.ChannelId) ? artistChannel : it.ChannelId, it.Album, it.Year));
        }
        artistTracks = res;
    }

    void RevealArtist()
    {
        if (view != ViewKind.Artist && !(view == ViewKind.ArtistItems && artistItemsIsSongs)) return;
        if (artistShown < artistPool.Count)
        {
            artistShown = Math.Min(artistPool.Count, artistShown + (view == ViewKind.ArtistItems ? 25 : 10));
            RebuildArtistTracks();
            RefreshList(true);
        }
        else if (artistToken != null) { artistWantMore = true; FetchMoreArtist(); }
        if (artistPool.Count - artistShown < 10 && artistToken != null) FetchMoreArtist();
    }

    void FetchMoreArtist()
    {
        if (artistFetching || artistToken == null || string.IsNullOrEmpty(artistChannel)) return;
        artistFetching = true;
        int gen = artistGen;
        string tok = artistToken;
        if (artistWantMore) RefreshList(true);
        YouTubeCatalogService.ArtistMore(artistChannel, artistName, tok, delegate(List<OnlineItem> items, string next)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (gen != artistGen) return;
                    artistFetching = false;
                    HashSet<string> have = new HashSet<string>();
                    foreach (OnlineItem o in artistPool) have.Add(o.Id);
                    foreach (OnlineItem it in items) if (have.Add(it.Id)) artistPool.Add(it);
                    artistToken = items.Count > 0 ? next : null;
                    if (artistWantMore || (view == ViewKind.ArtistItems && artistItemsIsSongs)) { artistWantMore = false; RevealArtist(); }
                    else if (view == ViewKind.Artist || view == ViewKind.ArtistItems) RefreshList(true);
                }));
            }
            catch { }
        });
    }
}
