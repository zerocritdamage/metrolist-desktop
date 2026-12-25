using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// 1:1 port of ui/screens/PlaylistContent.kt & StoredPlaylistContent.kt
partial class AppWindow
{
    void BuildAlbumRows(List<Row> rows, out string countText)
    {
        string[] sortOpts = new string[] { "Album order", "Title", "Artist", "Duration" };
        if (albumSortIdx < 0 || albumSortIdx >= sortOpts.Length) albumSortIdx = 0;

        string aq = (albumSearchQuery ?? "").Trim();
        List<KeyValuePair<int, Track>> indexed = new List<KeyValuePair<int, Track>>();
        for (int idx = 0; idx < albumTracks.Count; idx++)
        {
            Track tr = albumTracks[idx];
            if (tr == null) continue;
            if (aq.Length > 0 && !Has(tr.Title, aq) && !Has(tr.ArtistShown, aq)) continue;
            indexed.Add(new KeyValuePair<int, Track>(idx + 1, tr));
        }

        StringComparer cmp = StringComparer.CurrentCultureIgnoreCase;
        if (albumSortIdx == 0)
        {
            if (albumSortDesc) indexed.Reverse();
        }
        else if (albumSortIdx == 1)
        {
            indexed.Sort(delegate(KeyValuePair<int, Track> a, KeyValuePair<int, Track> b)
            {
                return albumSortDesc ? cmp.Compare(b.Value.Title, a.Value.Title) : cmp.Compare(a.Value.Title, b.Value.Title);
            });
        }
        else if (albumSortIdx == 2)
        {
            indexed.Sort(delegate(KeyValuePair<int, Track> a, KeyValuePair<int, Track> b)
            {
                return albumSortDesc ? cmp.Compare(b.Value.ArtistShown, a.Value.ArtistShown) : cmp.Compare(a.Value.ArtistShown, b.Value.ArtistShown);
            });
        }
        else if (albumSortIdx == 3)
        {
            indexed.Sort(delegate(KeyValuePair<int, Track> a, KeyValuePair<int, Track> b)
            {
                return albumSortDesc ? b.Value.Dur.CompareTo(a.Value.Dur) : a.Value.Dur.CompareTo(b.Value.Dur);
            });
        }

        List<Track> playSnap = new List<Track>(indexed.Count);
        for (int idx = 0; idx < indexed.Count; idx++) playSnap.Add(indexed[idx].Value);

        Row albHdr = new Row
        {
            IsAlbumHeader = true,
            Head = albumTitle,
            AlbumArtist = albumArtist,
            AlbumArtistChannelId = albumArtistChannelId,
            AlbumYear = albumYearStr,
            AlbumMeta = albumMetaStr,
            AlbumDescription = albumDescription,
            AlbumDescExpanded = albumDescExpanded,
            AlbumCompactSearch = albumSearchOpen,
            AlbumBookmarked = albumBookmarked,
            ImgKey = !string.IsNullOrEmpty(albumThumbUrl) ? ("url:" + albumThumbUrl) : (albumTracks.Count > 0 ? albumTracks[0].Src : null),
            AlbumArtistClicked = delegate
            {
                if (!string.IsNullOrEmpty(albumArtist))
                    OpenArtistSplitOrDirect(albumArtist, null, albumArtistChannelId, true);
            },
            AlbumDescToggleClicked = delegate
            {
                albumDescExpanded = !albumDescExpanded;
                RefreshList(true);
            },
            AlbumBookmarkClicked = delegate
            {
                albumBookmarked = !albumBookmarked;
                RefreshList(true);
            },
            AlbumPlayClicked = delegate
            {
                if (playSnap.Count > 0)
                    StartQueue(playSnap, 0, false);
            },
            AlbumShuffleClicked = delegate
            {
                if (playSnap.Count > 0)
                    StartQueue(playSnap, 0, true);
            }
        };
        rows.Add(albHdr);

        if (albumTracks.Count > 0)
        {
            if (!albumSearchOpen)
            {
                Row toolRow = new Row();
                toolRow.IsLibraryToolbar = true;
                toolRow.LibHideViewToggle = true;
                toolRow.LibShowReorder = false;
                toolRow.LibSortLabel = sortOpts[albumSortIdx];
                toolRow.LibSortDesc = albumSortDesc;
                toolRow.LibSearchActive = false;
                toolRow.LibSortClickedAt = delegate(Rectangle bounds)
                {
                    Rectangle anchor = RectangleToClient(list.RectangleToScreen(bounds));
                    EnsureSelectionMenuOverlay().ShowMenu(this, anchor, sortOpts, albumSortIdx, delegate(int idx)
                    {
                        albumSortIdx = idx;
                        RefreshList(true);
                    });
                };
                toolRow.LibSortClicked = delegate
                {
                    OpenChoiceDrawer("Sort by", sortOpts, null, albumSortIdx, delegate(int idx)
                    {
                        albumSortIdx = idx;
                        RefreshList(true);
                    });
                };
                toolRow.LibSortDirClicked = delegate
                {
                    albumSortDesc = !albumSortDesc;
                    RefreshList(true);
                };
                toolRow.LibSearchClicked = delegate
                {
                    ToggleAlbumSearch(true);
                };
                rows.Add(toolRow);
            }
            else
            {
                rows.Add(new Row { IsLibrarySearchSpacer = true });
            }
        }

        for (int idx = 0; idx < indexed.Count; idx++)
        {
            rows.Add(new Row
            {
                T = indexed[idx].Value,
                AlbumTrackNo = indexed[idx].Key
            });
        }
        countText = albumTracks.Count > 0 ? (albumTracks.Count + " songs") : "";
        list.EmptyText = albumLoading ? "" : (aq.Length > 0 ? "No matching songs." : "No songs found in this album.");
    }

    void BuildOfflineRows(List<Row> rows, Func<Track, bool> match, StringComparer cmp, out string countText)
    {
        List<string> plChips = new List<string>();
        plChips.Add("All");
        for (int i = 0; i < playlists.Count; i++)
            plChips.Add(playlists[i].Name ?? "Playlist");

        if (offlinePlaylistFilterIdx > playlists.Count) offlinePlaylistFilterIdx = 0;
        Row plChipRow = new Row();
        plChipRow.IsChipRow = true;
        plChipRow.Chips = plChips.ToArray();
        plChipRow.SelectedChip = offlinePlaylistFilterIdx;
        plChipRow.ChipClicked = delegate(int cIdx)
        {
            offlinePlaylistFilterIdx = cIdx;
            if (cIdx == 0) offlineFilterExclude = false;
            RefreshList(false);
        };
        rows.Add(plChipRow);

        HashSet<string> plSet = null;
        if (offlinePlaylistFilterIdx > 0 && offlinePlaylistFilterIdx - 1 < playlists.Count)
        {
            plSet = new HashSet<string>(playlists[offlinePlaylistFilterIdx - 1].Paths, StringComparer.OrdinalIgnoreCase);
            Row incRow = new Row();
            incRow.IsChipRow = true;
            incRow.Chips = new string[] { "In playlist", "Not in playlist" };
            incRow.SelectedChip = offlineFilterExclude ? 1 : 0;
            incRow.ChipClicked = delegate(int cIdx) { offlineFilterExclude = (cIdx == 1); RefreshList(false); };
            rows.Add(incRow);
        }

        Row sortRow = new Row();
        sortRow.IsChipRow = true;
        sortRow.Chips = new string[] { "Title", "Artist", "Duration" };
        sortRow.SelectedChip = Math.Max(0, Math.Min(2, offlineSortIdx));
        sortRow.ChipClicked = delegate(int cIdx) { offlineSortIdx = cIdx; RefreshList(false); };
        rows.Add(sortRow);

        List<Track> activeDlTracks = new List<Track>();
        foreach (Job j in jobs.Values)
        {
            if (j == null || !j.Manual || j.T == null || dlMap.ContainsKey(j.T.VideoId)) continue;
            if (!match(j.T)) continue;
            if (plSet != null)
            {
                bool inPl = plSet.Contains(j.T.Src);
                if (offlineFilterExclude ? inPl : !inPl) continue;
            }
            activeDlTracks.Add(j.T);
        }
        if (activeDlTracks.Count > 0)
        {
            Row actHdr = new Row { Head = activeDlTracks.Count == 1 ? "1 active download" : (activeDlTracks.Count + " active downloads") };
            rows.Add(actHdr);
            foreach (Track at in activeDlTracks) rows.Add(new Row { T = at, CardGroupStyle = 1 });
        }

        List<Track> dlTracks = new List<Track>();
        foreach (Track t in onlineAll.Values)
        {
            if (t == null || string.IsNullOrEmpty(t.VideoId) || !dlMap.ContainsKey(t.VideoId)) continue;
            if (!match(t)) continue;
            if (plSet != null)
            {
                bool inPl = plSet.Contains(t.Src);
                if (offlineFilterExclude ? inPl : !inPl) continue;
            }
            dlTracks.Add(t);
        }

        if (offlineSortIdx == 1)
            dlTracks.Sort(delegate(Track a, Track b) { int c = cmp.Compare(a.ArtistShown, b.ArtistShown); return c != 0 ? c : cmp.Compare(a.Title, b.Title); });
        else if (offlineSortIdx == 2)
            dlTracks.Sort(delegate(Track a, Track b) { return b.Dur.CompareTo(a.Dur); });
        else
            dlTracks.Sort(delegate(Track a, Track b) { return cmp.Compare(a.Title, b.Title); });

        if (dlTracks.Count > 0)
        {
            List<Track> capDl = dlTracks;
            Row hdr = new Row { Head = dlTracks.Count + (dlTracks.Count == 1 ? " downloaded song" : " downloaded songs") };
            hdr.PlayAllClicked = delegate { StartQueue(capDl, 0, false); };
            rows.Add(hdr);
            foreach (Track t in dlTracks) rows.Add(new Row { T = t, CardGroupStyle = 1 });
        }

        countText = dlTracks.Count + " downloaded songs";
        list.EmptyText = (dlTracks.Count > 0 || activeDlTracks.Count > 0)
            ? ""
            : (offlinePlaylistFilterIdx > 0
                ? "No downloaded songs match this playlist filter."
                : "Nothing downloaded yet.\nOpen a song menu and choose Download to keep it for offline listening.");
    }
}
