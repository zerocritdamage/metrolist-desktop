using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Explore, Mood, and hidden Home item helpers for AppWindow
partial class AppWindow
{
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
        if (simplifiedMode) return;
        InvalidateHomeRowsCache();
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
        YouTubeCatalogService.SearchAll(mood + " music mix", 25, delegate(List<OnlineItem> items, List<ChannelItem> chans, string err, string token)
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

    void HideHomeItem(string key, string displayTitle)
    {
        if (string.IsNullOrEmpty(key)) return;
        hiddenHomeItems.Add(key);
        InvalidateHomeRowsCache();
        SaveSettings();
        RefreshList(true);
        if (undoSnackbar != null)
        {
            string label = string.IsNullOrEmpty(displayTitle) ? "Item" : displayTitle;
            if (label.Length > 24) label = label.Substring(0, 24) + "\u2026";
            undoSnackbar.ShowMessage("Hidden \"" + label + "\"", delegate
            {
                hiddenHomeItems.Remove(key);
                InvalidateHomeRowsCache();
                SaveSettings();
                RefreshList(true);
            }, 4500);
        }
    }

    bool IsHomeItemHidden(Track t)
    {
        if (t == null || hiddenHomeItems.Count == 0) return false;
        if (!string.IsNullOrEmpty(t.Src) && hiddenHomeItems.Contains(t.Src)) return true;
        return !string.IsNullOrEmpty(t.VideoId) && hiddenHomeItems.Contains(t.VideoId);
    }

    bool IsHomeCardHidden(string browseId, string title)
    {
        if (hiddenHomeItems.Count == 0) return false;
        if (!string.IsNullOrEmpty(browseId) && hiddenHomeItems.Contains(browseId)) return true;
        return !string.IsNullOrEmpty(title) && hiddenHomeItems.Contains(title);
    }


    void BuildExploreRows(List<Row> rows, out string countText)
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
                        OpenBrowsePage(item.Title, item.BrowseId, item.Params, ViewKind.Explore);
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
}
