using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

class StatsShareEntry
{
    public string Title;
    public string Artist;
    public string Sub;
    public int Plays;
    public long Seconds;
    public Bitmap Art;
    public bool IsCircle;
    public Track TrackRef;
}

class WrappedSnapshot
{
    public string Period;
    public string DisplayYear;
    public string PeriodDateSpan;
    public long TotalPlays;
    public long TotalSeconds;
    public int CombinedPlays;
    public int RecordedPlays;
    public int UniqueSongs;
    public int UniqueArtists;
    public int UniqueAlbums;
    public int ActiveDays;
    public int LongestStreak;
    public DateTime StreakStartDate;
    public DateTime StreakEndDate;
    public int CalendarYear;
    public byte[] YearDayStates;
    public long LongestSessionSeconds;
    public int LongestSessionPlays;
    public DateTime LongestSessionDate;
    public DateTime BiggestDayDate;
    public int BiggestDayPlays;
    public long BiggestDaySeconds;
    public int PeakHour;
    public int PeakHourPlays;
    public int[] HourlyPlays;
    public List<StatsShareEntry> TopTracks;
    public List<StatsShareEntry> TopArtists;
    public List<StatsShareEntry> TopAlbums;
    public List<Bitmap> MixArtworks;
    public List<Track> SoundtrackPool;
    public Color TrackSeedColor;
    public Color ArtistSeedColor;
    public string PeakHourLabel;
    public string PeakHourFullLabel;
    public int ListeningAge;
    public int AverageReleaseYear;
    public string ListeningAgeCaption;
    public string FanBadge;
    public string PersonaTitle;
    public string PersonaTagline;
    public string IntroFlavour;
    public string TopTrackFlavour;
    public string TopArtistFlavour;
    public string TopTracksFlavour;
    public string PersonaFlavour;
    public string FooterFlavour;

    public bool HasAnySoundtrack
    {
        get { return GetSoundtrackForSlide(0) != null; }
    }

    static string TrackKey(Track t)
    {
        if (t == null) return "";
        if (!string.IsNullOrEmpty(t.Src)) return t.Src;
        if (!string.IsNullOrEmpty(t.VideoId)) return "vid:" + t.VideoId;
        return (t.Title ?? "") + "|" + (t.Artist ?? "");
    }

    static Track PickTrack(List<StatsShareEntry> list, int idx)
    {
        if (list == null || idx < 0 || idx >= list.Count || list[idx] == null)
            return null;
        return list[idx].TrackRef;
    }

    static void AddUniqueCandidate(List<Track> pool, HashSet<string> seen, Track t)
    {
        if (t == null) return;
        string k = TrackKey(t);
        if (string.IsNullOrEmpty(k)) return;
        if (seen.Add(k)) pool.Add(t);
    }

    List<Track> BuildUniqueCandidates()
    {
        List<Track> pool = new List<Track>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (TopTracks != null)
        {
            for (int i = 0; i < TopTracks.Count; i++)
                if (TopTracks[i] != null) AddUniqueCandidate(pool, seen, TopTracks[i].TrackRef);
        }
        if (SoundtrackPool != null)
        {
            for (int i = 0; i < SoundtrackPool.Count; i++)
                AddUniqueCandidate(pool, seen, SoundtrackPool[i]);
        }
        if (TopArtists != null)
        {
            for (int i = 0; i < TopArtists.Count; i++)
                if (TopArtists[i] != null) AddUniqueCandidate(pool, seen, TopArtists[i].TrackRef);
        }
        if (TopAlbums != null)
        {
            for (int i = 0; i < TopAlbums.Count; i++)
                if (TopAlbums[i] != null) AddUniqueCandidate(pool, seen, TopAlbums[i].TrackRef);
        }
        return pool;
    }

    static Track PickNextUnused(Track preferred, List<Track> pool, HashSet<string> used)
    {
        if (preferred != null)
        {
            string pk = TrackKey(preferred);
            if (!string.IsNullOrEmpty(pk) && !used.Contains(pk))
            {
                used.Add(pk);
                return preferred;
            }
        }
        for (int i = 0; i < pool.Count; i++)
        {
            Track cand = pool[i];
            string ck = TrackKey(cand);
            if (!string.IsNullOrEmpty(ck) && !used.Contains(ck))
            {
                used.Add(ck);
                return cand;
            }
        }
        return null;
    }

    Track FindUnusedArtistTrack(string artistName, List<Track> pool, HashSet<string> used)
    {
        Track a1Track = PickTrack(TopArtists, 0);
        if (a1Track != null)
        {
            string ak = TrackKey(a1Track);
            if (!string.IsNullOrEmpty(ak) && !used.Contains(ak))
            {
                used.Add(ak);
                return a1Track;
            }
        }
        if (!string.IsNullOrEmpty(artistName))
        {
            for (int i = 0; i < pool.Count; i++)
            {
                Track cand = pool[i];
                string ck = TrackKey(cand);
                if (string.IsNullOrEmpty(ck) || used.Contains(ck)) continue;
                string art = cand.ArtistShown ?? cand.Artist ?? "";
                if (!string.IsNullOrEmpty(art) &&
                    art.IndexOf(artistName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    used.Add(ck);
                    return cand;
                }
            }
        }
        return null;
    }

    public Track[] BuildSlideSoundtracks()
    {
        Track[] slots = new Track[11];
        List<Track> pool = BuildUniqueCandidates();
        if (pool.Count == 0) return slots;

        HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Track t1 = PickTrack(TopTracks, 0);
        Track t2 = PickTrack(TopTracks, 1);
        Track t3 = PickTrack(TopTracks, 2);
        Track t4 = PickTrack(TopTracks, 3);
        string topArtistName = (TopArtists != null && TopArtists.Count > 0 && TopArtists[0] != null)
            ? (TopArtists[0].Title ?? "") : "";

        // Slides 0..3 (Intro -> Time -> Peak Hour -> #1 Song) share #1 track seamlessly
        slots[0] = PickNextUnused(t1, pool, used);
        slots[1] = slots[0];
        slots[2] = slots[0];
        slots[3] = slots[0];

        // Slide 4 (Streak) advances to #2 track
        slots[4] = PickNextUnused(t2, pool, used) ?? slots[3];

        // Slides 5..6 (Top Artist & Artist Mix) play a distinct track by #1 artist if available
        Track aTrack = FindUnusedArtistTrack(topArtistName, pool, used) ?? PickNextUnused(t3, pool, used);
        slots[5] = aTrack ?? slots[4];
        slots[6] = slots[5];

        // Slide 7 (Biggest Day)
        slots[7] = PickNextUnused(t4, pool, used) ?? slots[6];

        // Slide 8 (Top Album)
        slots[8] = PickNextUnused(PickTrack(TopAlbums, 0), pool, used)
                ?? PickNextUnused(null, pool, used)
                ?? slots[7];

        // Slide 9 (Listening Age)
        slots[9] = PickNextUnused(null, pool, used) ?? slots[8];

        // Slide 10 (Year in Music Summary): never repeat Slide 0's song
        slots[10] = PickNextUnused(null, pool, used) ?? slots[9];
        return slots;
    }

    public Track GetSoundtrackForSlide(int slideIdx)
    {
        Track[] slots = BuildSlideSoundtracks();
        int clamped = Math.Max(0, Math.Min(slots.Length - 1, slideIdx));
        return slots[clamped];
    }
}

static class WrappedCopyBuilder
{
    public static string FormatDurationFriendly(long sec)
    {
        if (sec <= 0) return "0 min";
        if (sec < 60) return "< 1 min";
        double hours = sec / 3600.0;
        if (hours >= 10.0) return hours.ToString("0.0", CultureInfo.InvariantCulture) + " hrs";
        if (hours >= 1.0)
        {
            long wholeH = sec / 3600;
            long remM = (sec % 3600) / 60;
            return remM > 0 ? (wholeH + "h " + remM + "m") : (wholeH + (wholeH == 1 ? " hr" : " hrs"));
        }
        return Math.Max(1L, sec / 60) + " min";
    }

    public static string FormatHoursMinutes(long sec)
    {
        if (sec <= 0) return "0m";
        if (sec < 60) return sec + "s";
        long hrs = sec / 3600;
        long mins = (sec % 3600) / 60;
        if (hrs > 0) return mins > 0 ? (hrs + "h " + mins + "m") : (hrs + "h");
        return Math.Max(1L, mins) + "m";
    }

    public static string FormatClockDuration(long sec)
    {
        if (sec <= 0) return "0:00";
        long hrs = sec / 3600;
        long mins = (sec % 3600) / 60;
        long s = sec % 60;
        if (hrs > 0)
            return hrs.ToString(CultureInfo.InvariantCulture) + ":" +
                   mins.ToString("00", CultureInfo.InvariantCulture) + ":" +
                   s.ToString("00", CultureInfo.InvariantCulture);
        return mins.ToString(CultureInfo.InvariantCulture) + ":" +
               s.ToString("00", CultureInfo.InvariantCulture);
    }

    public static string FormatHourClock(int hour)
    {
        if (hour < 0 || hour > 23) return "Anytime";
        if (hour == 0) return "12:00 AM";
        if (hour == 12) return "12:00 PM";
        return hour < 12 ? (hour + ":00 AM") : ((hour - 12) + ":00 PM");
    }

    public static string FormatHourLabel(int hour)
    {
        if (hour < 0 || hour > 23) return "Anytime";
        if (hour == 0) return "12 AM";
        if (hour == 12) return "12 PM";
        return hour < 12 ? (hour + " AM") : ((hour - 12) + " PM");
    }

    public static void ComputeHeatmapStats(int[] dailyCounts, out int activeDays, out int longestStreak)
    {
        activeDays = 0;
        longestStreak = 0;
        if (dailyCounts == null || dailyCounts.Length == 0) return;
        int cur = 0;
        for (int i = 0; i < dailyCounts.Length; i++)
        {
            if (dailyCounts[i] > 0)
            {
                activeDays++;
                cur++;
                if (cur > longestStreak) longestStreak = cur;
            }
            else
            {
                cur = 0;
            }
        }
    }

    public static int FindPeakHour(int[] hourlyPlays)
    {
        if (hourlyPlays == null || hourlyPlays.Length == 0) return -1;
        int bestIdx = -1;
        int bestVal = 0;
        int lim = Math.Min(24, hourlyPlays.Length);
        for (int i = 0; i < lim; i++)
        {
            if (hourlyPlays[i] > bestVal)
            {
                bestVal = hourlyPlays[i];
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    static Color ExtractArtSeed(Bitmap bmp, Color fallback)
    {
        if (bmp == null) return fallback;
        try
        {
            bool hasColor;
            Color seed = MaterialColor.ExtractSeedColor(bmp, out hasColor);
            if (hasColor) return seed;
        }
        catch { }
        return fallback;
    }

    public static WrappedSnapshot Build(
        string period,
        long totalPlays,
        long totalSeconds,
        int uniqueSongs,
        int uniqueArtists,
        int uniqueAlbums,
        int[] dailyCounts,
        int[] hourlyPlays,
        List<StatsShareEntry> topTracks,
        List<StatsShareEntry> topArtists)
    {
        WrappedSnapshot s = new WrappedSnapshot();
        s.Period = string.IsNullOrEmpty(period) ? "All time" : period;
        int curYr = DateTime.Now.Year;
        string pLow = s.Period.ToLowerInvariant();
        if (pLow.IndexOf("all time", StringComparison.Ordinal) >= 0 ||
            pLow.IndexOf("1 year", StringComparison.Ordinal) >= 0 ||
            pLow.IndexOf("year", StringComparison.Ordinal) >= 0)
            s.DisplayYear = curYr.ToString(CultureInfo.InvariantCulture);
        else
            s.DisplayYear = s.Period;
        s.CalendarYear = curYr;
        s.YearDayStates = new byte[366];
        s.PeriodDateSpan = new DateTime(curYr, 1, 1).ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture) +
                           " \u2013 " +
                           new DateTime(curYr, 12, 31).ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
        s.TotalPlays = Math.Max(0L, totalPlays);
        s.TotalSeconds = Math.Max(0L, totalSeconds);
        s.CombinedPlays = (int)Math.Min(int.MaxValue, s.TotalPlays);
        s.RecordedPlays = s.CombinedPlays;
        s.UniqueSongs = Math.Max(topTracks != null ? topTracks.Count : 0, uniqueSongs);
        s.UniqueArtists = Math.Max(topArtists != null ? topArtists.Count : 0, uniqueArtists);
        s.UniqueAlbums = Math.Max(0, uniqueAlbums);
        s.HourlyPlays = (hourlyPlays != null && hourlyPlays.Length >= 24) ? hourlyPlays : new int[24];
        s.TopTracks = topTracks ?? new List<StatsShareEntry>();
        s.TopArtists = topArtists ?? new List<StatsShareEntry>();
        s.TopAlbums = new List<StatsShareEntry>();
        s.MixArtworks = new List<Bitmap>();

        int actDays, bestStreak;
        ComputeHeatmapStats(dailyCounts, out actDays, out bestStreak);
        s.ActiveDays = actDays;
        s.LongestStreak = bestStreak;
        s.PeakHour = FindPeakHour(s.HourlyPlays);
        s.PeakHourPlays = (s.PeakHour >= 0 && s.PeakHour < s.HourlyPlays.Length) ? s.HourlyPlays[s.PeakHour] : 0;
        s.PeakHourLabel = FormatHourLabel(s.PeakHour);
        s.PeakHourFullLabel = FormatHourClock(s.PeakHour);
        ApplyListeningAge(s, 0);

        Bitmap trackArt = s.TopTracks.Count > 0 ? s.TopTracks[0].Art : null;
        Bitmap artistArt = s.TopArtists.Count > 0 ? s.TopArtists[0].Art : null;
        Color fallback = Theme.Accent;
        s.TrackSeedColor = ExtractArtSeed(trackArt, fallback);
        s.ArtistSeedColor = ExtractArtSeed(artistArt, s.TrackSeedColor);

        StatsShareEntry t1 = s.TopTracks.Count > 0 ? s.TopTracks[0] : null;
        StatsShareEntry t2 = s.TopTracks.Count > 1 ? s.TopTracks[1] : null;
        StatsShareEntry a1 = s.TopArtists.Count > 0 ? s.TopArtists[0] : null;
        StatsShareEntry a2 = s.TopArtists.Count > 1 ? s.TopArtists[1] : null;

        double a1Share = (a1 != null && s.TotalPlays > 0) ? Math.Min(1.0, (double)a1.Plays / s.TotalPlays) : 0.0;
        double t1Share = (t1 != null && s.TotalPlays > 0) ? Math.Min(1.0, (double)t1.Plays / s.TotalPlays) : 0.0;
        int a1Pct = (int)Math.Round(a1Share * 100.0);
        int t1Pct = (int)Math.Round(t1Share * 100.0);

        // Fan loyalty badge for #1 artist
        if (a1 != null && (a1Share >= 0.45 || a1.Plays >= 100))
            s.FanBadge = "Top 0.5% Superfan";
        else if (a1 != null && (a1Share >= 0.25 || a1.Plays >= 35))
            s.FanBadge = "Devoted Listener";
        else if (a1 != null && a1.Plays >= 10)
            s.FanBadge = "Core Rotation";
        else
            s.FanBadge = "Rising Favorite";

        // Time-of-day vibe
        string todPrefix;
        string todDesc;
        if (s.PeakHour >= 0 && s.PeakHour <= 4)
        {
            todPrefix = "Midnight";
            todDesc = "after-midnight hours";
        }
        else if (s.PeakHour >= 5 && s.PeakHour <= 8)
        {
            todPrefix = "Dawn";
            todDesc = "early morning";
        }
        else if (s.PeakHour >= 9 && s.PeakHour <= 11)
        {
            todPrefix = "Morning";
            todDesc = "late morning";
        }
        else if (s.PeakHour >= 12 && s.PeakHour <= 16)
        {
            todPrefix = "Afternoon";
            todDesc = "midday stretch";
        }
        else if (s.PeakHour >= 17 && s.PeakHour <= 20)
        {
            todPrefix = "Golden-Hour";
            todDesc = "evening wind-down";
        }
        else if (s.PeakHour >= 21 && s.PeakHour <= 23)
        {
            todPrefix = "Late-Night";
            todDesc = "late-night sessions";
        }
        else
        {
            todPrefix = "Everyday";
            todDesc = "every hour of the day";
        }

        // Persona archetype combining listening style + time-of-day
        if (t1 != null && (t1Share >= 0.30 || t1.Plays >= 50))
        {
            s.PersonaTitle = "The " + todPrefix + " Loop Alchemist";
            s.PersonaTagline = "When a track clicks, you wear it out with pride.";
        }
        else if (a1 != null && a1Share >= 0.40)
        {
            s.PersonaTitle = "The " + todPrefix + " Devotee";
            s.PersonaTagline = "Loyalty is your signature sound.";
        }
        else if (s.UniqueArtists >= 12 && a1Share < 0.25)
        {
            s.PersonaTitle = "The " + todPrefix + " Explorer";
            s.PersonaTagline = "Always chasing the next favorite discovery.";
        }
        else if (s.LongestStreak >= 5)
        {
            s.PersonaTitle = "The " + todPrefix + " Purist";
            s.PersonaTagline = "Consistent rhythm, day after day.";
        }
        else
        {
            s.PersonaTitle = "The " + todPrefix + " Curator";
            s.PersonaTagline = "Handpicked moods, zero skips required.";
        }

        // Intro flavour
        string friendlyTime = FormatDurationFriendly(s.TotalSeconds);
        if (s.LongestStreak >= 3)
            s.IntroFlavour = "That is " + friendlyTime + " of pure soundtrack, fueled by a " + s.LongestStreak + "-day listening streak across " + s.ActiveDays + " active days.";
        else if (s.TotalSeconds >= 36000)
            s.IntroFlavour = friendlyTime + " of music, " + s.UniqueSongs + " songs, and " + s.UniqueArtists + " artists — your speakers definitely earned a break.";
        else
            s.IntroFlavour = "Every play adds up. You spun " + s.TotalPlays + " tracks across " + s.UniqueArtists + " artists in this chapter.";

        // #1 Song flavour
        if (t1 != null)
        {
            string byArtist = !string.IsNullOrEmpty(t1.Artist) ? (" by " + t1.Artist) : "";
            if (t1.Plays >= 100)
                s.TopTrackFlavour = "You hit replay on \"" + t1.Title + "\"" + byArtist + " " + t1.Plays + " times. At " + t1Pct + "% of all plays, it officially lives rent-free in your head.";
            else if (t1.Plays >= 25)
                s.TopTrackFlavour = "\"" + t1.Title + "\"" + byArtist + " owned your queue with " + t1.Plays + " spins — " + FormatHoursMinutes(t1.Seconds) + " spent inside one chorus.";
            else if (t1.Plays >= 5)
                s.TopTrackFlavour = "Your go-to comfort track: \"" + t1.Title + "\"" + byArtist + ", played " + t1.Plays + " times (" + FormatHoursMinutes(t1.Seconds) + ").";
            else
                s.TopTrackFlavour = "\"" + t1.Title + "\"" + byArtist + " took the early crown in your rotation.";
        }
        else
        {
            s.TopTrackFlavour = "Keep playing songs to crown your next #1 anthem.";
        }

        // #1 Artist flavour
        if (a1 != null)
        {
            if (a1Share >= 0.45 && a2 != null)
                s.TopArtistFlavour = NonEmptyOr(a1.Title, "Your top artist") + " accounted for " + a1Pct + "% of your listening — leading " + a2.Title + " by " + Math.Max(1, a1.Plays - a2.Plays) + " plays.";
            else if (a1.Plays >= 50)
                s.TopArtistFlavour = "When the mood struck, you reached for " + a1.Title + " " + a1.Plays + " times — " + FormatHoursMinutes(a1.Seconds) + " of pure dedication.";
            else if (a2 != null)
                s.TopArtistFlavour = a1.Title + " claimed the top spot with " + a1.Plays + " plays, edging out " + a2.Title + " (" + a2.Plays + ").";
            else
                s.TopArtistFlavour = a1.Title + " set the tone for this recap with " + a1.Plays + " plays.";
        }
        else
        {
            s.TopArtistFlavour = "Explore more artists to unlock your superfan badge.";
        }

        // Top tracks countdown flavour
        if (t1 != null && t2 != null)
        {
            int gap = t1.Plays - t2.Plays;
            if (gap >= 20)
                s.TopTracksFlavour = "\"" + t1.Title + "\" lapped the chart — " + gap + " plays ahead of \"" + t2.Title + "\".";
            else if (gap <= 3)
                s.TopTracksFlavour = "Photo finish at the top: only " + Math.Max(1, gap) + (gap == 1 ? " play" : " plays") + " separated #1 and #2.";
            else
                s.TopTracksFlavour = "These " + s.TopTracks.Count + " songs defined your " + s.Period.ToLowerInvariant() + " soundtrack.";
        }
        else
        {
            s.TopTracksFlavour = "Your defining tracks, ranked by plays and listening time.";
        }

        // Persona flavour
        if (s.PeakHour >= 0)
            s.PersonaFlavour = "Your speakers peaked around " + s.PeakHourLabel + " — thriving in the " + todDesc + " with " + s.UniqueArtists + " unique voices.";
        else
            s.PersonaFlavour = "Across " + s.UniqueSongs + " songs and " + s.UniqueArtists + " artists, you kept your own unmistakable rhythm.";

        // Summary poster footer
        if (a1 != null && t1 != null)
            s.FooterFlavour = a1.Title + " led the way while \"" + t1.Title + "\" stole the repeat button.";
        else if (t1 != null)
            s.FooterFlavour = "\"" + t1.Title + "\" was the heartbeat of this chapter.";
        else
            s.FooterFlavour = "Your personal listening snapshot on Metrolist Desktop.";

        return s;
    }

    static void ApplyListeningAge(WrappedSnapshot s, int weightedAvgYear)
    {
        if (s == null) return;
        int curYear = DateTime.Now.Year;
        if (weightedAvgYear >= 1950 && weightedAvgYear <= curYear)
        {
            s.AverageReleaseYear = weightedAvgYear;
            s.ListeningAge = Math.Max(16, Math.Min(75, 18 + (curYear - weightedAvgYear)));
            int decade = (weightedAvgYear / 10) * 10;
            s.ListeningAgeCaption = "Your streams average " + weightedAvgYear + ", with " + decade + "s energy leading the way.";
        }
        else
        {
            int fallbackYear = Math.Max(1950, curYear - 1);
            int curDecade = (curYear / 10) * 10;
            s.AverageReleaseYear = fallbackYear;
            s.ListeningAge = 18 + ((Math.Max(0, s.UniqueArtists) + Math.Max(0, s.LongestStreak)) % 11);
            s.ListeningAgeCaption = "Your rotation leans modern, blending " + s.UniqueArtists + " artists with " + curDecade + "s energy.";
        }
    }

    public static void ApplyPeriodInsights(
        WrappedSnapshot s,
        Taste.PeriodInsights ins,
        List<StatsShareEntry> topAlbums,
        List<Bitmap> mixArtworks,
        int weightedAvgYear)
    {
        if (s == null) return;
        s.TopAlbums = topAlbums ?? new List<StatsShareEntry>();
        s.MixArtworks = mixArtworks ?? new List<Bitmap>();
        if (ins != null)
        {
            if (ins.CombinedPlays > 0)
            {
                s.CombinedPlays = ins.CombinedPlays;
                s.RecordedPlays = ins.RecordedPlays;
            }
            if (ins.LongestStreakDays > 0)
            {
                s.LongestStreak = ins.LongestStreakDays;
                s.StreakStartDate = ins.StreakStartDate;
                s.StreakEndDate = ins.StreakEndDate;
            }
            if (ins.CalendarYear >= 1970) s.CalendarYear = ins.CalendarYear;
            if (ins.YearDayStates != null && ins.YearDayStates.Length >= 366)
                s.YearDayStates = ins.YearDayStates;
            s.LongestSessionSeconds = ins.LongestSessionSeconds;
            s.LongestSessionPlays = ins.LongestSessionPlays;
            s.LongestSessionDate = ins.LongestSessionDate;
            s.BiggestDayDate = ins.BiggestDayDate;
            s.BiggestDayPlays = ins.BiggestDayPlays;
            s.BiggestDaySeconds = ins.BiggestDaySeconds;
            if (ins.PeriodStartDate != DateTime.MinValue && ins.PeriodEndDate != DateTime.MinValue)
            {
                s.PeriodDateSpan = ins.PeriodStartDate.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture) +
                                   " \u2013 " +
                                   ins.PeriodEndDate.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);
            }
            string pLow = (s.Period ?? "").ToLowerInvariant();
            if (pLow.IndexOf("all time", StringComparison.Ordinal) >= 0 ||
                pLow.IndexOf("year", StringComparison.Ordinal) >= 0)
                s.DisplayYear = s.CalendarYear.ToString(CultureInfo.InvariantCulture);
        }
        ApplyListeningAge(s, weightedAvgYear);
    }

    static string NonEmptyOr(string v, string fallback)
    {
        return string.IsNullOrEmpty(v) ? fallback : v;
    }
}
