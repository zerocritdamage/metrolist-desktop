using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// 1:1 port of ui/screens/SearchContent.kt & SearchScreen.kt
partial class AppWindow
{
    static string FormatArtistTopSubLine(SearchYTItem sub, Track st, string artistName)
    {
        string raw = (sub != null ? (sub.Subtitle ?? "") : "").Trim();
        if (!string.IsNullOrEmpty(raw))
        {
            string[] rawParts = raw.Split(new char[] { '\u2022', '\u00B7' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> kept = new List<string>();
            for (int i = 0; i < rawParts.Length; i++)
            {
                string part = rawParts[i].Trim();
                if (string.IsNullOrEmpty(part)) continue;
                if (string.Equals(part, "Song", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(artistName) && string.Equals(part, artistName.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                kept.Add(part);
            }
            if (kept.Count > 0)
            {
                string res = string.Join(" \u2022 ", kept.ToArray());
                if (st != null && st.Dur > 0 && res.IndexOf(':') < 0)
                    res = Util.Fmt(st.Dur) + " \u2022 " + res;
                return res;
            }
        }
        if (st != null && st.Dur > 0) return Util.Fmt(st.Dur);
        return st != null ? (st.ArtistShown ?? "") : "";
    }

    static string FormatRecommendedTail(SearchYTItem yt, Track st)
    {
        string raw = (yt != null ? (yt.Subtitle ?? "") : "").Trim();
        if (string.IsNullOrEmpty(raw)) return "";
        string[] parts = raw.Split(new char[] { '\u2022', '\u00B7' }, StringSplitOptions.RemoveEmptyEntries);
        List<string> kept = new List<string>();
        string artistNorm = st != null ? (st.ArtistShown ?? "").Trim() : "";
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i].Trim();
            if (string.IsNullOrEmpty(part)) continue;
            if (string.Equals(part, "Song", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(part, "Track", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(part, "Video", StringComparison.OrdinalIgnoreCase)) continue;
            if (!string.IsNullOrEmpty(artistNorm) && string.Equals(part, artistNorm, StringComparison.OrdinalIgnoreCase)) continue;
            bool looksLikeDur = part.IndexOf(':') > 0 && part.Length <= 8;
            if (looksLikeDur) continue;
            kept.Add(part);
        }
        return kept.Count > 0 ? string.Join(" \u2022 ", kept.ToArray()) : "";
    }

    ShelfCard BuildRecentSearchCard(RecentSearchItem rsi)
    {
        if (rsi == null) return null;
        if ((rsi.Kind == 0 || rsi.Kind == 1) && !string.IsNullOrEmpty(rsi.Id))
        {
            Track tr = GetOnline(rsi.Id, rsi.Title, rsi.Artist, rsi.Dur, rsi.ChannelId);
            if (!string.IsNullOrEmpty(rsi.ThumbUrl)) ArtLoader.RegisterTrackThumb(tr.Src, rsi.ThumbUrl);
            string sub = !string.IsNullOrEmpty(rsi.Subtitle)
                ? rsi.Subtitle
                : (!string.IsNullOrEmpty(rsi.Artist) ? rsi.Artist : (rsi.Dur > 0 ? Util.Fmt(rsi.Dur) : ""));
            return new ShelfCard
            {
                Title = !string.IsNullOrEmpty(rsi.Title) ? rsi.Title : (tr.Title ?? ""),
                Sub = sub,
                Artist = rsi.Artist ?? tr.ArtistShown,
                ImgKey = tr.Src,
                Tracks = new List<Track> { tr },
                IsCircle = false
            };
        }
        bool isArtist = rsi.Kind == 3;
        return new ShelfCard
        {
            Title = rsi.Title ?? "",
            Sub = !string.IsNullOrEmpty(rsi.Subtitle) ? rsi.Subtitle : (isArtist ? "Artist" : (rsi.Artist ?? "")),
            Artist = rsi.Artist ?? "",
            BrowseId = isArtist ? (!string.IsNullOrEmpty(rsi.ChannelId) ? rsi.ChannelId : "UC_ARTIST") : (!string.IsNullOrEmpty(rsi.BrowseId) ? rsi.BrowseId : (rsi.Id ?? "")),
            ImgKey = !string.IsNullOrEmpty(rsi.ThumbUrl) ? ("url:" + rsi.ThumbUrl) : null,
            IsCircle = isArtist
        };
    }

    void BuildSearchRows(List<Row> rows)
    {
        string curInput = (search.Query ?? "").Trim();
        string[] filterLabels = GetSearchFilterLabels();
        if (searchFilterChip >= filterLabels.Length) searchFilterChip = 0;
        Metrolist.Plugins.ISearchProviderPlugin activePlugin = GetSearchPluginForChip(searchFilterChip);
        bool showingResults = !string.IsNullOrEmpty(onlineQuery) &&
                              string.Equals(curInput, onlineQuery, StringComparison.OrdinalIgnoreCase) &&
                              (searching || searchSummarySections.Count > 0 || searchFilteredItems.Count > 0 || pluginSearchSections.Count > 0 || onlineResults.Count > 0);

        if (showingResults)
        {
            // 1:1 port of OnlineSearchResult.kt (Filter ChipsRow + SearchSummary sections, Filtered items, or Plugin provider)
            Row sChips = new Row();
            sChips.IsChipRow = true;
            sChips.Chips = filterLabels;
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

            if (activePlugin != null)
            {
                Metrolist.Plugins.ISearchProviderPlugin capPlugin = activePlugin;
                for (int si = 0; si < pluginSearchSections.Count; si++)
                {
                    Metrolist.Plugins.PluginSearchSection sec = pluginSearchSections[si];
                    if (sec == null || sec.Items == null || sec.Items.Count == 0) continue;
                    if (!string.IsNullOrEmpty(sec.Title))
                        rows.Add(new Row { Head = sec.Title });
                    for (int ii = 0; ii < sec.Items.Count; ii++)
                    {
                        Metrolist.Plugins.PluginSearchItem pi = sec.Items[ii];
                        if (pi == null) continue;
                        string sub = !string.IsNullOrEmpty(pi.Subtitle) ? pi.Subtitle : (pi.Artist ?? "");
                        if (pi.Kind == Metrolist.Plugins.PluginSearchItemKind.Track && pi.DurationSeconds > 0 && sub.IndexOf(':') < 0)
                            sub = string.IsNullOrEmpty(sub) ? Util.Fmt(pi.DurationSeconds) : (sub + " \u2022 " + Util.Fmt(pi.DurationSeconds));
                        SearchYTItem converted = new SearchYTItem
                        {
                            Kind = (int)pi.Kind,
                            Id = pi.Id ?? "",
                            Title = pi.Title ?? "",
                            Artist = pi.Artist ?? "",
                            Album = pi.Album ?? "",
                            Subtitle = sub,
                            ThumbUrl = pi.ThumbUrl ?? "",
                            Dur = pi.DurationSeconds,
                            Year = pi.Year,
                            Explicit = pi.Explicit
                        };
                        Metrolist.Plugins.PluginSearchItem capPi = pi;
                        rows.Add(new Row
                        {
                            IsYTItem = true,
                            CardGroupStyle = 0,
                            YTItem = converted,
                            Tag = capPi,
                            YTItemClicked = delegate { ActivatePluginSearchItem(capPi, capPlugin); }
                        });
                    }
                }
            }
            else if (searchFilterChip == 0)
            {
                bool skipTopSection = false;
                if (searchSummarySections.Count > 0 && searchSummarySections[0].Items != null && searchSummarySections[0].Items.Count > 0)
                {
                    SearchSummarySection topSec = searchSummarySections[0];
                    SearchYTItem topYt = topSec.Items[0];
                    bool topIsTrack = (topYt.Kind == 0 || topYt.Kind == 1) && !string.IsNullOrEmpty(topYt.Id);
                    Track topTrk = topIsTrack ? GetOnline(topYt.Id, topYt.Title, topYt.Artist, topYt.Dur, topYt.ChannelId, topYt.Album, topYt.Year) : null;
                    SearchYTItem capTopYt = topYt;
                    rows.Add(new Row { Head = "Top results" });
                    if (topYt.Kind == 3)
                    {
                        skipTopSection = true;
                        List<Track> subTracks = new List<Track>();
                        List<string> subSubs = new List<string>();
                        for (int k = 1; k < topSec.Items.Count && subTracks.Count < 3; k++)
                        {
                            SearchYTItem sub = topSec.Items[k];
                            if (sub == null || (sub.Kind != 0 && sub.Kind != 1) || string.IsNullOrEmpty(sub.Id)) continue;
                            Track st = GetOnline(sub.Id, sub.Title, sub.Artist, sub.Dur, sub.ChannelId, sub.Album, sub.Year);
                            subTracks.Add(st);
                            subSubs.Add(FormatArtistTopSubLine(sub, st, topYt.Title));
                        }
                        List<Track> capSubs = subTracks;
                        rows.Add(new Row
                        {
                            IsTopResult = true,
                            TopItem = capTopYt,
                            TopSubTracks = capSubs,
                            TopSubSubtitles = subSubs,
                            TopOpenClicked = delegate { ActivateSearchYTItem(capTopYt); },
                            TopMoreClicked = delegate { OpenYTItemDrawer(capTopYt); },
                            TopSubTrackClicked = delegate(int k)
                            {
                                if (k >= 0 && k < capSubs.Count)
                                {
                                    RecordRecentSearchTrack(capSubs[k], subSubs != null && k < subSubs.Count ? subSubs[k] : null);
                                    StartQueue(new List<Track> { capSubs[k] }, 0, false);
                                }
                            },
                            TopSubMoreClicked = delegate(int k)
                            {
                                if (k >= 0 && k < capSubs.Count)
                                    OpenTrackDrawer(capSubs[k], null, -1, delegate { StartQueue(new List<Track> { capSubs[k] }, 0, false); });
                            }
                        });
                    }
                    else
                    {
                        rows.Add(new Row
                        {
                            IsTopResult = true,
                            TopItem = capTopYt,
                            TopTrack = topTrk,
                            TopPlayClicked = topTrk != null ? (Action)delegate { RecordRecentSearchTrack(topTrk, null); StartQueue(new List<Track> { topTrk }, 0, false); } : (Action)delegate { ActivateSearchYTItem(capTopYt); },
                            TopOpenClicked = topTrk != null ? (Action)delegate { RecordRecentSearchTrack(topTrk, null); StartQueue(new List<Track> { topTrk }, 0, false); } : (Action)delegate { ActivateSearchYTItem(capTopYt); },
                            TopSaveClicked = topTrk != null ? (Action)delegate { OpenPlaylistChooser(topTrk); } : (Action)delegate { ActivateSearchYTItem(capTopYt); },
                            TopMoreClicked = topTrk != null
                                ? (Action)delegate { OpenTrackDrawer(topTrk, null, -1, delegate { StartQueue(new List<Track> { topTrk }, 0, false); }); }
                                : (Action)delegate { OpenYTItemDrawer(capTopYt); }
                        });
                    }
                }
                for (int si = 0; si < searchSummarySections.Count; si++)
                {
                    if (si == 0 && skipTopSection) continue;
                    SearchSummarySection sec = searchSummarySections[si];
                    if (sec == null || sec.Items == null || sec.Items.Count == 0) continue;
                    bool isTopSec = (si == 0) || string.Equals(sec.Title, "Top result", StringComparison.OrdinalIgnoreCase) || string.Equals(sec.Title, "Top results", StringComparison.OrdinalIgnoreCase);
                    int startItemIdx = isTopSec ? 1 : 0;
                    if (startItemIdx >= sec.Items.Count) continue;

                    Row hdr = new Row { Head = sec.Title };
                    rows.Add(hdr);

                    for (int ii = startItemIdx; ii < sec.Items.Count; ii++)
                    {
                        SearchYTItem yt = sec.Items[ii];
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
        else if (curInput.Length == 0)
        {
            if (!hideRecentSearches)
            {
                if (recentSearchItems.Count > 0)
                {
                    rows.Add(new Row
                    {
                        Head = "From recent searches",
                        HeaderNeutralColor = true,
                        HeaderClearClicked = delegate
                        {
                            recentSearchItems.Clear();
                            SaveRecentSearches();
                            RefreshList(false);
                        }
                    });
                    List<ShelfCard> recentCards = new List<ShelfCard>();
                    for (int ri = 0; ri < recentSearchItems.Count; ri++)
                    {
                        ShelfCard rc = BuildRecentSearchCard(recentSearchItems[ri]);
                        if (rc != null) recentCards.Add(rc);
                    }
                    if (recentCards.Count > 0)
                        rows.Add(new Row { IsCardShelf = true, Cards = recentCards });
                }

                List<string> histMatches = new List<string>();
                foreach (string hTerm in searchHistoryTerms.Concat(Taste.TopTerms(15)))
                {
                    if (string.IsNullOrEmpty(hTerm)) continue;
                    if (!histMatches.Any(x => string.Equals(x, hTerm, StringComparison.OrdinalIgnoreCase)))
                        histMatches.Add(hTerm);
                    if (histMatches.Count >= 10) break;
                }
                if (histMatches.Count > 0)
                {
                    rows.Add(new Row
                    {
                        Head = "Recent searches",
                        HeaderNeutralColor = true,
                        HeaderClearClicked = delegate
                        {
                            searchHistoryTerms.Clear();
                            Taste.ClearTerms();
                            SaveRecentSearches();
                            RefreshList(false);
                        }
                    });
                    foreach (string ht in histMatches)
                    {
                        string capH = ht;
                        rows.Add(new Row
                        {
                            IsSearchSuggestion = true,
                            IsHistorySuggestion = true,
                            SuggestionGrouped = false,
                            SuggestionText = capH,
                            SuggestionClicked = delegate(string txt) { search.SetQueryQuiet(txt); DoOnlineSearch(txt); },
                            SuggestionFillClicked = delegate(string txt) { search.SetQueryQuiet(txt); UpdateSuggestions(); }
                        });
                    }
                }
            }
        }
        else
        {
            List<KeyValuePair<string, bool>> sugList = new List<KeyValuePair<string, bool>>();
            if (!hideRecentSearches)
            {
                foreach (string hTerm in searchHistoryTerms.Concat(Taste.TopTerms(15)))
                {
                    if (string.IsNullOrEmpty(hTerm)) continue;
                    if (hTerm.IndexOf(curInput, StringComparison.OrdinalIgnoreCase) >= 0 &&
                        !sugList.Any(x => string.Equals(x.Key, hTerm, StringComparison.OrdinalIgnoreCase)))
                    {
                        sugList.Add(new KeyValuePair<string, bool>(hTerm, true));
                    }
                    if (sugList.Count >= 5) break;
                }
            }
            foreach (string sq in searchSuggestQueries)
            {
                if (string.IsNullOrEmpty(sq)) continue;
                if (!sugList.Any(x => string.Equals(x.Key, sq, StringComparison.OrdinalIgnoreCase)))
                    sugList.Add(new KeyValuePair<string, bool>(sq, false));
                if (sugList.Count >= 5) break;
            }

            if (sugList.Count > 0)
            {
                rows.Add(new Row { Head = "Suggestions", HeaderNeutralColor = true });
                foreach (KeyValuePair<string, bool> item in sugList)
                {
                    string capSq = item.Key;
                    rows.Add(new Row
                    {
                        IsSearchSuggestion = true,
                        IsHistorySuggestion = item.Value,
                        SuggestionGrouped = true,
                        SuggestionText = capSq,
                        SuggestionClicked = delegate(string txt) { search.SetQueryQuiet(txt); DoOnlineSearch(txt); },
                        SuggestionFillClicked = delegate(string txt) { search.SetQueryQuiet(txt); UpdateSuggestions(); }
                    });
                }
            }

            if (searchSuggestItems.Count > 0)
            {
                rows.Add(new Row { Head = "Recommended", HeaderNeutralColor = true });
                foreach (SearchYTItem yt in searchSuggestItems)
                {
                    if ((yt.Kind == 0 || yt.Kind == 1) && !string.IsNullOrEmpty(yt.Id))
                    {
                        Track st = GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year);
                        if (!string.IsNullOrEmpty(yt.ThumbUrl)) ArtLoader.RegisterTrackThumb(st.Src, yt.ThumbUrl);
                        rows.Add(new Row
                        {
                            T = st,
                            CardGroupStyle = 1,
                            RowSubTail = FormatRecommendedTail(yt, st)
                        });
                    }
                    else
                    {
                        SearchYTItem capYt = yt;
                        rows.Add(new Row
                        {
                            IsYTItem = true,
                            YTItem = capYt,
                            CardGroupStyle = 1,
                            YTItemClicked = delegate(SearchYTItem clicked) { ActivateSearchYTItem(clicked); }
                        });
                    }
                }
            }
        }

        if (onlineStatus.Length > 0) list.EmptyText = onlineStatus;
        else if (searching) list.EmptyText = activePlugin != null ? ("Searching " + activePlugin.SearchTabLabel + "...") : "Searching YouTube Music...";
        else if (curInput.Length == 0)
            list.EmptyText = "Search songs, albums, artists, or playlists on YouTube Music.";
        else list.EmptyText = "Press Enter to search \"" + curInput + "\"";
    }
}
