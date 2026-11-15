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
    //  1:1 Metrolist OnlineSearchViewModel & ArtistViewModel Logic
    //  (OnlineSearchResult.kt, YouTube.searchSummary, YouTube.search)
    // ===============================================================
    void DoOnlineSearch(string q)
    {
        q = (q ?? "").Trim();
        if (q.Length == 0) return;
        onlineQuery = q;
        if (search != null && !string.Equals((search.Query ?? "").Trim(), q, StringComparison.OrdinalIgnoreCase))
            search.SetQueryQuiet(q);
        if (view != ViewKind.Search)
        {
            HidePlayer();
            SetView(ViewKind.Search);
        }
        if (!searchHistoryTerms.Any(x => string.Equals(x, q, StringComparison.OrdinalIgnoreCase)))
            searchHistoryTerms.Insert(0, q);
        if (searchHistoryTerms.Count > 25) searchHistoryTerms.RemoveAt(searchHistoryTerms.Count - 1);

        searchSuggestQueries.Clear();
        searchSuggestItems.Clear();
        onlineResults = new List<Track>();
        searchSummarySections = new List<SearchSummarySection>();
        searchFilteredItems = new List<SearchYTItem>();
        onlineStatus = "";
        searching = true;
        Taste.Searched(q);
        RefreshList(false);
        int gen = ++searchGen;
        onlineToken = null;

        RunMetrolistSearch(q, searchFilterChip, gen);
    }

    void RunMetrolistSearch(string q, int chipIdx, int gen)
    {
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

    void FallbackSearch(string q, int gen)
    {
        YtDlp.SearchAll(q, 25, delegate(List<OnlineItem> items, List<ChannelItem> chans, string err, string token)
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

    void ActivateSearchYTItem(SearchYTItem yt)
    {
        if (yt == null) return;
        if (yt.Kind == 0 || yt.Kind == 1)
        {
            Track t = GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year);
            List<Track> qList = onlineResults.Count > 0 && onlineResults.Contains(t) ? onlineResults : new List<Track> { t };
            StartQueue(qList, Math.Max(0, qList.IndexOf(t)), false);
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
        YtDlp.SearchMore(tok, delegate(List<OnlineItem> items, string next)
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
    void AddArtistMenuItems(ContextMenuStrip m, Track t, Action beforeOpen = null)
    {
        if (t == null || string.IsNullOrEmpty(t.Artist)) return;
        List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, t.IsOnline ? (t.ChannelId ?? "") : "");
        if (parts.Count > 1)
        {
            ToolStripMenuItem sub = new ToolStripMenuItem("Go to artist");
            StyleDrop(sub);
            for (int i = 0; i < parts.Count; i++)
            {
                KeyValuePair<string, string> ap = parts[i];
                bool isOnline = t.IsOnline;
                sub.DropDownItems.Add(ap.Key, null, delegate
                {
                    if (beforeOpen != null) beforeOpen();
                    OpenArtistPage(ap.Key, ap.Value, null, isOnline);
                });
            }
            m.Items.Add(sub);
        }
        else if (parts.Count == 1)
        {
            KeyValuePair<string, string> ap = parts[0];
            bool isOnline = t.IsOnline;
            m.Items.Add("Go to artist (" + ap.Key + ")", null, delegate
            {
                if (beforeOpen != null) beforeOpen();
                OpenArtistPage(ap.Key, ap.Value, null, isOnline);
            });
        }
    }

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
        if (view != ViewKind.Artist && view != ViewKind.ArtistItems && view != ViewKind.Album) backView = view;
        artistName = name;
        artistChannel = channelId ?? "";
        artistAvatar = avatar ?? "";
        artistSubs = "";
        artistAudience = "";
        artistBio = "";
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
            SetView(ViewKind.Artist);
            return;
        }

        artistLoading = true;
        SetView(ViewKind.Artist);
        YtDlp.ArtistPage(name, artistChannel, avatar, delegate(ArtistInfo info, List<OnlineItem> items, string token, bool final, string err)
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
                        if (!string.IsNullOrEmpty(info.Subs)) artistSubs = info.Subs;
                        if (!string.IsNullOrEmpty(info.Audience)) artistAudience = info.Audience;
                        if (!string.IsNullOrEmpty(info.Bio)) artistBio = info.Bio;
                        if (!string.IsNullOrEmpty(info.Id)) artistChannel = info.Id;
                        CacheArtistAvatar(name, artistAvatar, artistChannel);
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

    void OpenAlbumPage(string browseId, string title, string artist, string thumbUrl, string subHint, List<Track> initialTracks = null)
    {
        if (view != ViewKind.Album) albumParentView = view;
        albumBrowseId = browseId ?? "";
        albumTitle = title ?? "Album";
        albumArtist = !string.IsNullOrEmpty(artist) ? artist : artistName;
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
        albumTracks = initialTracks != null ? new List<Track>(initialTracks) : new List<Track>();
        if (albumTracks.Count > 0)
        {
            int totalSec = 0;
            foreach (Track t in albumTracks) totalSec += Math.Max(0, t.Dur);
            string durStr = totalSec >= 3600
                ? string.Format("{0}:{1:D2}:{2:D2}", totalSec / 3600, (totalSec % 3600) / 60, totalSec % 60)
                : string.Format("{0}:{1:D2}", totalSec / 60, totalSec % 60);
            albumMetaStr = albumTracks.Count + (albumTracks.Count == 1 ? " song " : " songs ") + durStr;
        }
        albumLoading = albumTracks.Count == 0;
        int gen = ++albumGen;
        SetView(ViewKind.Album);

        if (albumTracks.Count > 0 && string.IsNullOrEmpty(albumBrowseId)) return;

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
        YtDlp.ArtistMore(artistChannel, artistName, tok, delegate(List<OnlineItem> items, string next)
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
