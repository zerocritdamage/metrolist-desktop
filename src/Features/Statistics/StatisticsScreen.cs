using System;
using System.Collections.Generic;
using System.Drawing;

// Matches Refrences/statistic.mp4 layout: Hero + Range Chips + Tracks/Albums/Artists + Overview + Activity + Listening habits
partial class AppWindow
{
    void BuildStatsRows(List<Row> rows, string q, Func<Track, bool> match, out string countText)
    {
        DateTime epochUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        long nowUnix = (long)(DateTime.UtcNow - epochUtc).TotalSeconds;
        long[] lookbackDays = { 7, 30, 90, 180, 365, 0, 30 };
        long sinceTs;
        long untilTs = 0;
        string periodLabel;
        if (statsRangeIdx == 6)
        {
            sinceTs = Math.Max(1L, (long)(statsCustomFrom.Date.ToUniversalTime() - epochUtc).TotalSeconds);
            untilTs = Math.Max(sinceTs + 86399L, (long)(statsCustomTo.Date.AddDays(1).AddSeconds(-1).ToUniversalTime() - epochUtc).TotalSeconds);
            periodLabel = statsCustomFrom.ToString("MMM d") + " - " + statsCustomTo.ToString("MMM d, yyyy");
        }
        else
        {
            int presetIdx = Math.Max(0, Math.Min(StatsRanges.Length - 1, statsRangeIdx));
            periodLabel = StatsRanges[presetIdx];
            if (statsPeriodMode == 1)
            {
                DateTime today = DateTime.Today;
                DateTime calFrom = today;
                if (presetIdx == 0)
                    calFrom = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
                else if (presetIdx == 1)
                    calFrom = new DateTime(today.Year, today.Month, 1);
                else if (presetIdx == 2)
                    calFrom = new DateTime(today.Year, ((today.Month - 1) / 3) * 3 + 1, 1);
                else if (presetIdx == 3)
                    calFrom = new DateTime(today.Year, ((today.Month - 1) / 6) * 6 + 1, 1);
                else if (presetIdx == 4)
                    calFrom = new DateTime(today.Year, 1, 1);
                sinceTs = (presetIdx == 5) ? 0L : Math.Max(1L, (long)(calFrom.ToUniversalTime() - epochUtc).TotalSeconds);
            }
            else
            {
                long days = lookbackDays[presetIdx];
                sinceTs = days > 0 ? Math.Max(1L, nowUnix - days * 86400L) : 0L;
            }
        }

        int totalSongCount;
        List<Taste.StatEntry> topSongStats = Taste.SongStats(sinceTs, untilTs, 100, out totalSongCount);
        List<ShelfCard> songCards = new List<ShelfCard>();
        List<Track> allTopTracks = new List<Track>();
        int sRank = 1;
        foreach (Taste.StatEntry se in topSongStats)
        {
            Track t = ResolveTrackByKey(se.Key);
            if (t == null || !match(t)) continue;
            allTopTracks.Add(t);
            long secs = se.Seconds > 0 ? se.Seconds : (long)se.Count * Math.Max(1, t.Dur);
            ShelfCard sc = new ShelfCard();
            sc.Title = sRank + ". " + t.Title;
            sc.Sub = se.Count + (se.Count == 1 ? " time" : " times") + " \u00B7 " + WrappedCopyBuilder.FormatClockDuration(secs);
            sc.Artist = t.Artist;
            sc.ImgKey = t.Src;
            sc.Tracks.Add(t);
            songCards.Add(sc);
            sRank++;
        }

        // Aggregate albums from top song stats (fallback to title if album metadata is absent)
        Dictionary<string, ShelfCard> albumCardMap = new Dictionary<string, ShelfCard>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, long> albumSecMap = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> albumPlayMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int pass = 0; pass < 2 && albumCardMap.Count == 0; pass++)
        {
            foreach (Taste.StatEntry se in topSongStats)
            {
                Track t = ResolveTrackByKey(se.Key);
                if (t == null || !match(t)) continue;
                string alb = (t.Album ?? "").Trim();
                if (pass == 0 && alb.Length == 0) continue;
                if (alb.Length == 0) alb = t.Title ?? "Single";
                long secs = se.Seconds > 0 ? se.Seconds : (long)se.Count * Math.Max(1, t.Dur);
                ShelfCard ac;
                if (!albumCardMap.TryGetValue(alb, out ac))
                {
                    ac = new ShelfCard();
                    ac.Title = alb;
                    ac.Artist = t.Artist;
                    ac.ImgKey = t.Src;
                    ac.Tracks.Add(t);
                    albumCardMap[alb] = ac;
                    albumPlayMap[alb] = se.Count;
                    albumSecMap[alb] = secs;
                }
                else
                {
                    ac.Tracks.Add(t);
                    albumPlayMap[alb] += se.Count;
                    albumSecMap[alb] += secs;
                }
            }
        }
        List<ShelfCard> albumCards = new List<ShelfCard>(albumCardMap.Values);
        albumCards.Sort(delegate(ShelfCard a, ShelfCard b)
        {
            int c = albumPlayMap[b.Title].CompareTo(albumPlayMap[a.Title]);
            return c != 0 ? c : albumSecMap[b.Title].CompareTo(albumSecMap[a.Title]);
        });
        if (albumCards.Count > 100) albumCards.RemoveRange(100, albumCards.Count - 100);
        List<Track> allAlbumTracks = new List<Track>();
        HashSet<string> seenAlbSrc = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int ai = 0; ai < albumCards.Count; ai++)
        {
            ShelfCard ac = albumCards[ai];
            string rawName = ac.Title;
            int plays = albumPlayMap[rawName];
            long secs = albumSecMap[rawName];
            ac.IsAlbum = true;
            ac.RawTitle = rawName;
            ac.Title = (ai + 1) + ". " + rawName;
            ac.Sub = plays + (plays == 1 ? " time" : " times") + " \u00B7 " + WrappedCopyBuilder.FormatClockDuration(secs);
            for (int ti = 0; ti < ac.Tracks.Count; ti++)
            {
                Track at = ac.Tracks[ti];
                if (at != null && seenAlbSrc.Add(at.Src ?? "")) allAlbumTracks.Add(at);
            }
        }

        int totalArtistCount;
        List<Taste.StatEntry> artistStats = Taste.ArtistStats(sinceTs, untilTs, 100, out totalArtistCount);
        if (sinceTs <= 0 && untilTs <= 0 && artistStats.Count == 0 && allTopTracks.Count > 0)
        {
            Dictionary<string, Taste.StatEntry> syn = new Dictionary<string, Taste.StatEntry>(StringComparer.OrdinalIgnoreCase);
            for (int ti = 0; ti < topSongStats.Count; ti++)
            {
                Track t = ResolveTrackByKey(topSongStats[ti].Key);
                if (t == null || string.IsNullOrEmpty(t.Artist)) continue;
                long tSec = topSongStats[ti].Seconds > 0 ? topSongStats[ti].Seconds : (long)topSongStats[ti].Count * Math.Max(1, t.Dur);
                List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, "");
                if (parts.Count == 0) parts.Add(new KeyValuePair<string, string>(t.Artist, ""));
                foreach (KeyValuePair<string, string> p in parts)
                {
                    string ak = Taste.Key(p.Key);
                    if (ak.Length == 0) continue;
                    Taste.StatEntry ase;
                    if (!syn.TryGetValue(ak, out ase)) { ase = new Taste.StatEntry { Key = p.Key }; syn[ak] = ase; }
                    ase.Count += topSongStats[ti].Count;
                    ase.Seconds += tSec;
                }
            }
            artistStats = new List<Taste.StatEntry>(syn.Values);
            artistStats.Sort(delegate(Taste.StatEntry a, Taste.StatEntry b)
            {
                int c = b.Count.CompareTo(a.Count);
                return c != 0 ? c : b.Seconds.CompareTo(a.Seconds);
            });
            totalArtistCount = artistStats.Count;
        }

        Dictionary<string, Track> artistTrackMap = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase);
        IEnumerable<Track>[] artistPools = new IEnumerable<Track>[] { allTopTracks, onlineAll.Values, library };
        for (int pi = 0; pi < artistPools.Length; pi++)
        {
            foreach (Track pt in artistPools[pi])
            {
                if (pt == null || string.IsNullOrEmpty(pt.Artist)) continue;
                List<KeyValuePair<string, string>> parts = Track.SplitArtists(pt.Artist, pt.Artists, "");
                if (parts.Count == 0) parts.Add(new KeyValuePair<string, string>(pt.Artist, ""));
                for (int ki = 0; ki < parts.Count; ki++)
                {
                    string ak = Taste.Key(parts[ki].Key);
                    if (ak.Length > 0 && !artistTrackMap.ContainsKey(ak))
                        artistTrackMap[ak] = pt;
                }
            }
        }

        List<ShelfCard> artistCards = new List<ShelfCard>();
        int aRank = 1;
        foreach (Taste.StatEntry ae in artistStats)
        {
            if (q.Length > 0 && !Has(ae.Key, q)) continue;
            Track artTrack;
            artistTrackMap.TryGetValue(Taste.Key(ae.Key), out artTrack);
            string matchedChId = (artTrack != null && !string.IsNullOrEmpty(artTrack.ChannelId)) ? artTrack.ChannelId : "";
            ShelfCard ac = new ShelfCard();
            ac.Title = aRank + ". " + ae.Key;
            ac.Artist = ae.Key;
            ac.Sub = ae.Count + (ae.Count == 1 ? " time" : " times") + " \u00B7 " + WrappedCopyBuilder.FormatClockDuration(ae.Seconds);
            ac.BrowseId = (!string.IsNullOrEmpty(matchedChId) && matchedChId.StartsWith("UC", StringComparison.OrdinalIgnoreCase)) ? matchedChId : "UC_ARTIST";
            ac.IsCircle = true;
            PopulateArtistCardAvatar(ac, ae.Key, matchedChId, aRank <= 5);
            artistCards.Add(ac);
            aRank++;
        }

        long totPlays = 0, totSec = 0;
        HashSet<string> uniqueAlbums = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Taste.StatEntry se in topSongStats)
        {
            totPlays += se.Count;
            Track st = ResolveTrackByKey(se.Key);
            totSec += se.Seconds > 0 ? se.Seconds : (st != null ? (long)se.Count * Math.Max(1, st.Dur) : 0);
            if (st != null && !string.IsNullOrEmpty(st.Album)) uniqueAlbums.Add(st.Album.Trim());
        }
        int albumCount = uniqueAlbums.Count > 0 ? uniqueAlbums.Count : songCards.Count;

        // 1. Hero subtitle + full-width Shuffle pill
        if (totPlays > 0 || allTopTracks.Count > 0)
        {
            List<Track> shufCap = allTopTracks;
            string sub = periodLabel + ": " + totPlays + (totPlays == 1 ? " play, " : " plays, ") +
                         WrappedCopyBuilder.FormatHoursMinutes(totSec) + " of listening.";
            rows.Add(new Row
            {
                IsStatsHero = true,
                StatsHeroSub = sub,
                StatsShuffleClicked = delegate { if (shufCap.Count > 0) StartQueue(shufCap, 0, true); }
            });
        }

        // 2. Composite period mode dropdown + connected range toggle group
        float prevPeriodScrollX = 0f;
        if (list != null && list.Rows != null)
        {
            for (int ri = 0; ri < list.Rows.Count; ri++)
            {
                if (list.Rows[ri] != null && list.Rows[ri].IsStatsPeriodBar)
                {
                    prevPeriodScrollX = list.Rows[ri].ScrollX;
                    break;
                }
            }
        }
        Row sPeriodRow = new Row();
        sPeriodRow.IsStatsPeriodBar = true;
        sPeriodRow.StatsModeLabel = (statsRangeIdx == 6) ? "Custom dates" : (statsPeriodMode == 1 ? "Calendar" : "Continuous");
        sPeriodRow.Chips = StatsRanges;
        sPeriodRow.SelectedChip = (statsRangeIdx == 6) ? -1 : Math.Max(0, Math.Min(StatsRanges.Length - 1, statsRangeIdx));
        sPeriodRow.ScrollX = prevPeriodScrollX;
        sPeriodRow.TargetScrollX = prevPeriodScrollX;
        sPeriodRow.StatsModeClickedAt = delegate(Rectangle bounds)
        {
            Rectangle anchor = RectangleToClient(list.RectangleToScreen(bounds));
            string[] modeOpts = new string[] { "Continuous", "Calendar", "Choose dates" };
            int activeModeOpt = (statsRangeIdx == 6) ? 2 : (statsPeriodMode == 1 ? 1 : 0);
            EnsureSelectionMenuOverlay().ShowMenu(this, anchor, modeOpts, activeModeOpt, delegate(int mIdx)
            {
                if (mIdx == 0)
                {
                    statsPeriodMode = 0;
                    if (statsRangeIdx == 6) statsRangeIdx = statsPresetRangeIdx;
                    RefreshList(false);
                }
                else if (mIdx == 1)
                {
                    statsPeriodMode = 1;
                    if (statsRangeIdx == 6) statsRangeIdx = statsPresetRangeIdx;
                    RefreshList(false);
                }
                else if (mIdx == 2)
                {
                    EnsureStatsDateRangeOverlay().ShowPicker(this, statsCustomFrom, statsCustomTo, delegate(DateTime cf, DateTime ct)
                    {
                        statsCustomFrom = cf;
                        statsCustomTo = ct;
                        statsRangeIdx = 6;
                        RefreshList(false);
                    });
                }
            });
        };
        sPeriodRow.ChipClicked = delegate(int cIdx)
        {
            statsPresetRangeIdx = cIdx;
            statsRangeIdx = cIdx;
            RefreshList(false);
        };
        rows.Add(sPeriodRow);

        // 3. N tracks grouped list (top 5 preview, -> opens full ranked list)
        if (songCards.Count > 0)
        {
            List<Track> capTopTracks = allTopTracks;
            List<ShelfCard> capAllSongs = songCards;
            string songHdrTitle = songCards.Count + (songCards.Count == 1 ? " track" : " tracks");
            Row songHdr = new Row { Head = songHdrTitle, UseArrowIcon = true };
            songHdr.HeaderClicked = delegate { OpenHomeSectionPage(songHdrTitle, capAllSongs, capTopTracks, ViewKind.Stats, true); };
            rows.Add(songHdr);
            int topShow = Math.Min(5, songCards.Count);
            for (int si = 0; si < topShow; si++)
                rows.Add(CreateRankedItemRow(songCards[si], allTopTracks, si));
        }

        // 4. N albums grouped list (top 5 preview, -> opens full ranked list)
        if (albumCards.Count > 0)
        {
            List<ShelfCard> capAllAlbums = albumCards;
            List<Track> capAllAlbumTracks = allAlbumTracks;
            string albHdrTitle = albumCards.Count + (albumCards.Count == 1 ? " album" : " albums");
            Row albHdr = new Row { Head = albHdrTitle, UseArrowIcon = true };
            albHdr.HeaderClicked = delegate { OpenHomeSectionPage(albHdrTitle, capAllAlbums, capAllAlbumTracks, ViewKind.Stats, true); };
            rows.Add(albHdr);
            int albShow = Math.Min(5, albumCards.Count);
            for (int ai = 0; ai < albShow; ai++)
                rows.Add(CreateRankedItemRow(albumCards[ai], null, -1));
        }

        // 5. N artists grouped list (top 5 preview, -> opens full ranked list)
        if (artistCards.Count > 0)
        {
            List<ShelfCard> capAllArtists = artistCards;
            string artHdrTitle = artistCards.Count + (artistCards.Count == 1 ? " artist" : " artists");
            Row artHdr = new Row { Head = artHdrTitle, UseArrowIcon = true };
            artHdr.HeaderClicked = delegate { OpenHomeSectionPage(artHdrTitle, capAllArtists, null, ViewKind.Stats, true); };
            rows.Add(artHdr);
            int artShow = Math.Min(5, artistCards.Count);
            for (int ai = 0; ai < artShow; ai++)
                rows.Add(CreateRankedItemRow(artistCards[ai], null, -1));
        }

        // 6. Direct 2x2 Overview cards
        if (totPlays > 0 || songCards.Count > 0)
        {
            rows.Add(new Row
            {
                IsStatsSummary = true,
                StatLabels = new string[] { "Plays", "Time", "Artists", "Albums" },
                StatValues = new string[]
                {
                    totPlays.ToString(),
                    WrappedCopyBuilder.FormatHoursMinutes(totSec),
                    (totalArtistCount > 0 ? totalArtistCount : artistCards.Count).ToString(),
                    albumCount.ToString()
                }
            });
        }

        // 7. Interactive Monday-aligned Activity calendar heatmap
        int diffToMon = ((int)DateTime.Today.DayOfWeek + 6) % 7;
        DateTime thisMonday = DateTime.Today.AddDays(-diffToMon);
        int calWeeks = statsRangeIdx == 0 ? 2 : (statsRangeIdx == 1 ? 5 : 12);
        DateTime calStart = thisMonday.AddDays(-(calWeeks - 1) * 7);
        int[] calCounts = Taste.DailyCountsBetween(calStart, calWeeks * 7);
        bool anyCal = false;
        for (int ci = 0; ci < calCounts.Length; ci++)
        {
            if (calCounts[ci] > 0) { anyCal = true; break; }
        }
        int[] heatmapCounts = Taste.DailyHeatmap(84);
        if (anyCal || totPlays > 0)
        {
            rows.Add(new Row
            {
                IsStatsChart = true,
                ChartMode = 1,
                ChartTitle = "Activity",
                HeatmapCounts = calCounts,
                HeatmapStartDate = calStart,
                SelectedDayIdx = (int)(DateTime.Today - calStart).TotalDays
            });
        }

        // 8. Interactive scrollable 24-hour Listening habits bar chart
        int[] hourlyPlays = Taste.HourlyActivity(sinceTs, untilTs);
        int peakHr = WrappedCopyBuilder.FindPeakHour(hourlyPlays);
        if (peakHr >= 0 || totPlays > 0)
        {
            string[] hLabels = new string[24];
            float[] hVals = new float[24];
            string[] hValLbls = new string[24];
            for (int h = 0; h < 24; h++)
            {
                hLabels[h] = h.ToString();
                hVals[h] = (float)hourlyPlays[h];
                hValLbls[h] = hourlyPlays[h] > 0 ? hourlyPlays[h].ToString() : "";
            }
            int selHr = peakHr >= 0 ? peakHr : 12;
            rows.Add(new Row
            {
                IsStatsChart = true,
                ChartMode = 0,
                ChartTitle = "Listening habits",
                ChartSubtitle = periodLabel,
                ChartLabels = hLabels,
                ChartValues = hVals,
                ChartValueLabels = hValLbls,
                SelectedHourIdx = selHr,
                ScrollX = 0f,
                ChartScrollInitPending = true
            });
        }

        // Lazy Wrapped / Share snapshot builders wired to top-bar Wrapped button & bottom-right Share FAB
        if (totPlays > 0 || songCards.Count > 0)
        {
            List<Taste.StatEntry> capAllSongStats = new List<Taste.StatEntry>(topSongStats);
            long capSinceTs = sinceTs;
            long capUntilTs = untilTs;
            List<Taste.StatEntry> capTopSongStats = new List<Taste.StatEntry>();
            int tLim = Math.Min(5, topSongStats.Count);
            for (int si = 0; si < tLim; si++) capTopSongStats.Add(topSongStats[si]);

            List<Taste.StatEntry> capArtistStats = new List<Taste.StatEntry>();
            List<string> capArtistImgKeys = new List<string>();
            int aLim = Math.Min(5, artistStats.Count);
            for (int ai = 0; ai < aLim; ai++)
            {
                capArtistStats.Add(artistStats[ai]);
                capArtistImgKeys.Add(ai < artistCards.Count ? (artistCards[ai].ImgKey ?? "") : "");
            }

            List<Track> capAllTopTracks = new List<Track>(allTopTracks);
            Dictionary<string, Track> capArtistTrackMap = artistTrackMap;
            string capPeriod = periodLabel;
            string capQuery = q;
            long capTotPlays = totPlays;
            long capTotSec = totSec;
            int capUniqueSongs = totalSongCount > 0 ? totalSongCount : songCards.Count;
            int capUniqueArtists = totalArtistCount > 0 ? totalArtistCount : artistCards.Count;
            int capAlbumCount = albumCount;
            int[] capHeatmap = heatmapCounts;
            int[] capHourly = hourlyPlays;

            Func<WrappedSnapshot> buildSnap = delegate
            {
                List<StatsShareEntry> shareTracks = new List<StatsShareEntry>();
                for (int si = 0; si < capTopSongStats.Count; si++)
                {
                    Taste.StatEntry se = capTopSongStats[si];
                    Track tr = ResolveTrackByKey(se.Key);
                    if (tr == null) continue;
                    if (capQuery.Length > 0 && !Has(tr.Title, capQuery) && !Has(tr.ArtistShown, capQuery)) continue;
                    long secs = se.Seconds > 0 ? se.Seconds : (long)se.Count * Math.Max(1, tr.Dur);
                    shareTracks.Add(new StatsShareEntry
                    {
                        Title = tr.Title,
                        Artist = tr.ArtistShown,
                        Sub = se.Count + (se.Count == 1 ? " time" : " times") + " \u00B7 " + WrappedCopyBuilder.FormatClockDuration(secs),
                        Plays = se.Count,
                        Seconds = secs,
                        Art = ArtLoader.GetThumb(tr.Src),
                        IsCircle = false,
                        TrackRef = tr
                    });
                }
                List<StatsShareEntry> shareArtists = new List<StatsShareEntry>();
                for (int ai = 0; ai < capArtistStats.Count; ai++)
                {
                    Taste.StatEntry ae = capArtistStats[ai];
                    if (capQuery.Length > 0 && !Has(ae.Key, capQuery)) continue;
                    string imgKey = ai < capArtistImgKeys.Count ? capArtistImgKeys[ai] : "";
                    Track sigTrack;
                    capArtistTrackMap.TryGetValue(Taste.Key(ae.Key), out sigTrack);
                    shareArtists.Add(new StatsShareEntry
                    {
                        Title = ae.Key,
                        Artist = ae.Key,
                        Sub = ae.Count + (ae.Count == 1 ? " time" : " times") + " \u00B7 " + WrappedCopyBuilder.FormatClockDuration(ae.Seconds),
                        Plays = ae.Count,
                        Seconds = ae.Seconds,
                        Art = !string.IsNullOrEmpty(imgKey) ? ArtLoader.GetThumb(imgKey) : null,
                        IsCircle = true,
                        TrackRef = sigTrack
                    });
                }
                WrappedSnapshot capSnap = WrappedCopyBuilder.Build(
                    capPeriod, capTotPlays, capTotSec, capUniqueSongs, capUniqueArtists, capAlbumCount,
                    capHeatmap, capHourly, shareTracks, shareArtists);
                capSnap.SoundtrackPool = capAllTopTracks;

                Taste.PeriodInsights ins = Taste.ComputePeriodInsights(capSinceTs, capUntilTs);
                List<StatsShareEntry> shareAlbums = new List<StatsShareEntry>();
                Dictionary<string, StatsShareEntry> albumMap = new Dictionary<string, StatsShareEntry>(StringComparer.OrdinalIgnoreCase);
                long yearSum = 0;
                long yearW = 0;
                int curYr = DateTime.Now.Year;
                for (int pass = 0; pass < 2 && albumMap.Count == 0; pass++)
                {
                    for (int si = 0; si < capAllSongStats.Count; si++)
                    {
                        Taste.StatEntry se = capAllSongStats[si];
                        Track tr = ResolveTrackByKey(se.Key);
                        if (tr == null) continue;
                        if (capQuery.Length > 0 && !Has(tr.Title, capQuery) && !Has(tr.ArtistShown, capQuery)) continue;
                        if (pass == 0 && tr.Year >= 1950 && tr.Year <= curYr)
                        {
                            long w = Math.Max(1, se.Count);
                            yearSum += (long)tr.Year * w;
                            yearW += w;
                        }
                        string albName = (tr.Album ?? "").Trim();
                        if (pass == 0 && albName.Length == 0) continue;
                        if (albName.Length == 0) albName = tr.Title ?? "Single";
                        long secs = se.Seconds > 0 ? se.Seconds : (long)se.Count * Math.Max(1, tr.Dur);
                        StatsShareEntry ae;
                        if (!albumMap.TryGetValue(albName, out ae))
                        {
                            ae = new StatsShareEntry { Title = albName, Artist = tr.ArtistShown, Plays = se.Count, Seconds = secs, Art = ArtLoader.GetThumb(tr.Src), IsCircle = false, TrackRef = tr };
                            albumMap[albName] = ae;
                        }
                        else
                        {
                            ae.Plays += se.Count;
                            ae.Seconds += secs;
                            if (ae.Art == null) ae.Art = ArtLoader.GetThumb(tr.Src);
                        }
                    }
                }
                List<StatsShareEntry> sortedAlbums = new List<StatsShareEntry>(albumMap.Values);
                sortedAlbums.Sort(delegate(StatsShareEntry a, StatsShareEntry b)
                {
                    int c = b.Plays.CompareTo(a.Plays);
                    return c != 0 ? c : b.Seconds.CompareTo(a.Seconds);
                });
                int albLim = Math.Min(5, sortedAlbums.Count);
                for (int ai = 0; ai < albLim; ai++)
                {
                    StatsShareEntry item = sortedAlbums[ai];
                    item.Sub = item.Plays + (item.Plays == 1 ? " time" : " times") + " \u00B7 " + WrappedCopyBuilder.FormatClockDuration(item.Seconds);
                    shareAlbums.Add(item);
                }

                List<Bitmap> mixArtworks = new List<Bitmap>();
                HashSet<Bitmap> seenBmps = new HashSet<Bitmap>();
                for (int i = 0; i < shareArtists.Count && mixArtworks.Count < 12; i++)
                    if (shareArtists[i].Art != null && seenBmps.Add(shareArtists[i].Art)) mixArtworks.Add(shareArtists[i].Art);
                for (int i = 0; i < shareTracks.Count && mixArtworks.Count < 12; i++)
                    if (shareTracks[i].Art != null && seenBmps.Add(shareTracks[i].Art)) mixArtworks.Add(shareTracks[i].Art);
                for (int i = 0; i < shareAlbums.Count && mixArtworks.Count < 12; i++)
                    if (shareAlbums[i].Art != null && seenBmps.Add(shareAlbums[i].Art)) mixArtworks.Add(shareAlbums[i].Art);
                for (int i = 0; i < capAllTopTracks.Count && mixArtworks.Count < 12; i++)
                {
                    Bitmap tb = ArtLoader.GetThumb(capAllTopTracks[i].Src);
                    if (tb != null && seenBmps.Add(tb)) mixArtworks.Add(tb);
                }

                int avgYear = yearW > 0 ? (int)Math.Round((double)yearSum / yearW) : 0;
                WrappedCopyBuilder.ApplyPeriodInsights(capSnap, ins, shareAlbums, mixArtworks, avgYear);
                return capSnap;
            };

            statsWrappedAction = delegate { OpenWrappedOverlay(buildSnap()); };
            statsShareAction = delegate { OpenWrappedShareOverlay(buildSnap()); };
        }
        else
        {
            statsWrappedAction = null;
            statsShareAction = null;
        }

        if (view == ViewKind.Stats && ((btnStatsWrapped != null && btnStatsWrapped.Visible != (statsWrappedAction != null && !playerWanted)) ||
            (list != null && list.LibraryFabCompactOnScroll != (statsShareAction != null && !playerWanted))))
            LayoutAll();

        countText = songCards.Count + (songCards.Count == 1 ? " track" : " tracks");
        list.EmptyText = "No listening stats for this period yet.\nPlay songs to see your top songs and artists.";
    }
}
