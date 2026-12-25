using System;
using System.Collections.Generic;
using System.Linq;

// 1:1 port of ui/screens/PodcastLibraryScreen.kt & PodcastScreen.kt
partial class AppWindow
{
    int podcastFilterChip = 0; // 0 = All, 1 = Episodes, 2 = Downloaded

    bool IsPodcastDownloaded(Track t)
    {
        if (t == null) return false;
        if (!t.IsOnline) return true;
        return list != null && list.DownloadState != null && list.DownloadState(t) == 2;
    }

    void BuildPodcastLibraryRows(List<Row> rows, string q, Func<Track, bool> match)
    {
        Row pChipRow = new Row();
        pChipRow.IsChipRow = true;
        pChipRow.Chips = new string[] { "All", "Episodes", "Downloaded" };
        pChipRow.SelectedChip = Math.Max(0, Math.Min(2, podcastFilterChip));
        pChipRow.ChipClicked = delegate(int cIdx)
        {
            podcastFilterChip = cIdx;
            RefreshList(false);
        };
        rows.Add(pChipRow);

        if (podcastFilterChip == 0 && syncedAccountPodcasts.Count > 0)
        {
            List<ShelfCard> podCards = new List<ShelfCard>();
            string pq = (q ?? "").Trim();
            for (int i = 0; i < syncedAccountPodcasts.Count; i++)
            {
                SyncedPodcastInfo sp = syncedAccountPodcasts[i];
                if (sp == null || string.IsNullOrEmpty(sp.Title)) continue;
                if (pq.Length > 0 && !Has(sp.Title, pq) && !Has(sp.Author, pq)) continue;
                podCards.Add(new ShelfCard
                {
                    Title = sp.Title,
                    Sub = !string.IsNullOrEmpty(sp.Author) ? sp.Author : "Podcast",
                    Artist = sp.Author,
                    BrowseId = sp.BrowseId,
                    ImgKey = !string.IsNullOrEmpty(sp.ThumbUrl) ? ("url:" + sp.ThumbUrl) : null
                });
            }
            if (podCards.Count > 0)
            {
                rows.Add(new Row { Head = "Saved Podcasts", Sub = podCards.Count + (podCards.Count == 1 ? " show" : " shows") });
                rows.Add(new Row { IsCardGrid = true, Cards = podCards });
            }
        }

        List<EpisodeProgressEntry> tracked = EpisodeProgressService.GetTrackedEntries();
        List<Track> resumeTracks = new List<Track>();
        HashSet<string> seenSrc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (podcastFilterChip != 1)
        {
            for (int i = 0; i < tracked.Count; i++)
            {
                EpisodeProgressEntry ep = tracked[i];
                if (ep.Completed) continue;
                Track t;
                if ((byPath.TryGetValue(ep.Src, out t) || onlineAll.TryGetValue(ep.Src, out t)) && t != null && match(t))
                {
                    if (podcastFilterChip == 2 && !IsPodcastDownloaded(t)) continue;
                    if (seenSrc.Add(t.Src)) resumeTracks.Add(t);
                }
            }
        }

        if (resumeTracks.Count > 0 && podcastFilterChip != 1)
        {
            List<Track> capResume = resumeTracks;
            Row rHdr = new Row { Head = "Continue Listening", Sub = resumeTracks.Count + (resumeTracks.Count == 1 ? " episode" : " episodes") };
            rHdr.PlayAllClicked = delegate { StartQueue(capResume, 0, false); };
            rows.Add(rHdr);
            for (int i = 0; i < resumeTracks.Count; i++)
            {
                Track t = resumeTracks[i];
                rows.Add(new Row { T = t, CardGroupStyle = 1, EpisodeProgress = EpisodeProgressService.GetFraction(t.Src, t.Dur) });
            }
        }

        List<Track> episodes = new List<Track>();
        for (int i = 0; i < syncedSavedEpisodeSrcs.Count; i++)
        {
            string epSrc = syncedSavedEpisodeSrcs[i];
            if (string.IsNullOrEmpty(epSrc)) continue;
            Track st;
            if ((onlineAll.TryGetValue(epSrc, out st) || byPath.TryGetValue(epSrc, out st)) && st != null && match(st) &&
                (podcastFilterChip != 2 || IsPodcastDownloaded(st)) && seenSrc.Add(st.Src))
                episodes.Add(st);
        }
        foreach (Track t in onlineAll.Values)
        {
            if (t != null && (t.Dur >= 600 || EpisodeProgressService.HasEntry(t.Src)) && match(t) &&
                (podcastFilterChip != 2 || IsPodcastDownloaded(t)) && seenSrc.Add(t.Src))
                episodes.Add(t);
        }
        foreach (Track t in library)
        {
            if (t != null && (t.Dur >= 600 || EpisodeProgressService.HasEntry(t.Src)) && match(t) &&
                (podcastFilterChip != 2 || IsPodcastDownloaded(t)) && seenSrc.Add(t.Src))
                episodes.Add(t);
        }
        for (int i = 0; i < historyEntries.Count; i++)
        {
            HistoryEntry he = historyEntries[i];
            Track ht;
            if ((byPath.TryGetValue(he.Src, out ht) || onlineAll.TryGetValue(he.Src, out ht)) && ht != null &&
                (ht.Dur >= 600 || EpisodeProgressService.HasEntry(ht.Src)) && match(ht) &&
                (podcastFilterChip != 2 || IsPodcastDownloaded(ht)) && seenSrc.Add(ht.Src))
                episodes.Add(ht);
        }

        if (episodes.Count > 0)
        {
            if (librarySortIdx == 1)
            {
                StringComparer cmp = StringComparer.CurrentCultureIgnoreCase;
                episodes.Sort(delegate(Track a, Track b) { return librarySortDesc ? cmp.Compare(b.Title, a.Title) : cmp.Compare(a.Title, b.Title); });
            }
            else if (!librarySortDesc)
            {
                episodes.Reverse();
            }
            List<Track> capEps = episodes;
            Row eHdr = new Row { Head = podcastFilterChip == 2 ? "Downloaded Episodes" : "Episodes & Long-Form", Sub = episodes.Count + (episodes.Count == 1 ? " episode" : " episodes") };
            eHdr.PlayAllClicked = delegate { StartQueue(capEps, 0, false); };
            rows.Add(eHdr);
            for (int i = 0; i < episodes.Count; i++)
            {
                Track t = episodes[i];
                rows.Add(new Row { T = t, CardGroupStyle = 1, EpisodeProgress = EpisodeProgressService.GetFraction(t.Src, t.Dur) });
            }
        }

        rows.Add(new Row
        {
            IsButton = true,
            Head = "Discover Podcasts on YouTube Music",
            ActionClicked = delegate
            {
                SetView(ViewKind.Search);
                if (search != null) search.SetQueryQuiet("podcast episodes");
                DoOnlineSearch("podcast episodes");
            }
        });
    }
}
