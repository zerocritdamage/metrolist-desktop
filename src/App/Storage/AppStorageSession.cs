using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

// Playback session persistence (active queue, track, timestamp, shuffle/repeat)
// Restores paused without auto-play or polluting taste/listening history.
partial class AppWindow
{
    string pendingSessionRestoreSrc;
    double pendingSessionRestorePosSec;
    int lastSessionSaveTick;

    static string SessionFilePath()
    {
        return Path.Combine(AppDir(), "session.txt");
    }

    static string CleanSessionField(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    internal static string FormatSessionHeader(int qIdx, double posSec, bool shuf, int rep)
    {
        return FormatSessionHeader(qIdx, posSec, shuf, rep, 0);
    }

    internal static string FormatSessionHeader(int qIdx, double posSec, bool shuf, int rep, int seedArgb)
    {
        return FormatSessionHeader(qIdx, posSec, shuf, rep, seedArgb, -1);
    }

    internal static string FormatSessionHeader(int qIdx, double posSec, bool shuf, int rep, int seedArgb, int autoplayStart)
    {
        int safeIdx = Math.Max(0, qIdx);
        double safePos = Math.Max(0.0, posSec);
        int safeRep = Math.Max(0, Math.Min(2, rep));
        string hdr = string.Format(
            CultureInfo.InvariantCulture,
            "v1\t{0}\t{1:0.###}\t{2}\t{3}",
            safeIdx, safePos, shuf ? "1" : "0", safeRep);
        if (seedArgb != 0 || autoplayStart >= 0)
            hdr += "\t" + (seedArgb != 0 ? seedArgb.ToString("X8", CultureInfo.InvariantCulture) : "0");
        if (autoplayStart >= 0)
            hdr += "\t" + autoplayStart.ToString(CultureInfo.InvariantCulture);
        return hdr;
    }

    internal static bool TryParseSessionHeader(string line, out int qIdx, out double posSec, out bool shuf, out int rep)
    {
        int unusedSeed, unusedAp;
        return TryParseSessionHeader(line, out qIdx, out posSec, out shuf, out rep, out unusedSeed, out unusedAp);
    }

    internal static bool TryParseSessionHeader(string line, out int qIdx, out double posSec, out bool shuf, out int rep, out int seedArgb)
    {
        int unusedAp;
        return TryParseSessionHeader(line, out qIdx, out posSec, out shuf, out rep, out seedArgb, out unusedAp);
    }

    internal static bool TryParseSessionHeader(string line, out int qIdx, out double posSec, out bool shuf, out int rep, out int seedArgb, out int autoplayStart)
    {
        qIdx = 0;
        posSec = 0.0;
        shuf = false;
        rep = 0;
        seedArgb = 0;
        autoplayStart = -1;
        if (string.IsNullOrEmpty(line)) return false;
        string[] parts = line.Split('\t');
        if (parts.Length < 5 || !string.Equals(parts[0], "v1", StringComparison.Ordinal)) return false;
        int qi, rp;
        double ps;
        if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out qi)) return false;
        if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out ps)) return false;
        if (!int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out rp)) return false;
        if (parts.Length >= 6 && !string.IsNullOrWhiteSpace(parts[5]))
        {
            string sRaw = parts[5].Trim();
            int parsedSeed;
            if (int.TryParse(sRaw, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out parsedSeed) ||
                int.TryParse(sRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedSeed))
            {
                seedArgb = parsedSeed;
            }
        }
        if (parts.Length >= 7 && !string.IsNullOrWhiteSpace(parts[6]))
        {
            int parsedAp;
            if (int.TryParse(parts[6].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedAp) && parsedAp >= 0)
                autoplayStart = parsedAp;
        }
        qIdx = Math.Max(0, qi);
        posSec = Math.Max(0.0, ps);
        shuf = (parts[3] == "1" || string.Equals(parts[3], "true", StringComparison.OrdinalIgnoreCase));
        rep = Math.Max(0, Math.Min(2, rp));
        return true;
    }

    void TryApplySavedSessionSeedBeforeUi()
    {
        try
        {
            string path = SessionFilePath();
            if (!File.Exists(path)) return;
            string firstLine;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                firstLine = sr.ReadLine();
            int qi, rp, seedArgb;
            double ps;
            bool shuf;
            if (TryParseSessionHeader(firstLine, out qi, out ps, out shuf, out rp, out seedArgb) && seedArgb != 0)
            {
                currentArtworkSeed = Color.FromArgb(255, Color.FromArgb(seedArgb));
                hasArtworkSeed = true;
                Theme.ApplyScheme(currentArtworkSeed, true);
            }
        }
        catch { }
    }

    bool HasPendingSeekForCurrent()
    {
        return cur != null && !string.IsNullOrEmpty(pendingSessionRestoreSrc) &&
               string.Equals(cur.Src, pendingSessionRestoreSrc, StringComparison.OrdinalIgnoreCase);
    }

    void ClearPendingSeek()
    {
        pendingSessionRestoreSrc = null;
        pendingSessionRestorePosSec = 0.0;
    }

    void SetPendingSeekForTrack(Track t, double sec)
    {
        if (t == null || string.IsNullOrEmpty(t.Src))
        {
            ClearPendingSeek();
            return;
        }
        pendingSessionRestoreSrc = t.Src;
        pendingSessionRestorePosSec = Math.Max(0.0, sec);
    }

    void ClearSavedPlaybackSession()
    {
        ClearPendingSeek();
        try
        {
            string p = SessionFilePath();
            if (File.Exists(p)) File.Delete(p);
        }
        catch { }
    }

    void SavePlaybackSession(bool immediate)
    {
        if (skipSaveOnExit) return;
        int now = Environment.TickCount;
        if (!immediate && lastSessionSaveTick != 0 && unchecked(now - lastSessionSaveTick) < 2000)
            return;
        lastSessionSaveTick = now;

        try
        {
            string path = SessionFilePath();
            if (cur == null || queue == null || queue.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }

            double posSec = 0.0;
            if (sawPlaying && EngOk)
            {
                try { posSec = mpvEngine.Position; } catch { }
            }
            else if (HasPendingSeekForCurrent() && pendingSessionRestorePosSec > 0.0)
            {
                posSec = pendingSessionRestorePosSec;
            }
            else if (playbackProgress > 0.0 && cur.Dur > 0)
            {
                posSec = playbackProgress * cur.Dur;
            }
            if (double.IsNaN(posSec) || double.IsInfinity(posSec) || posSec < 0.0) posSec = 0.0;

            const int maxSaved = 100;
            int total = queue.Count;
            int safeCurIdx = Math.Max(0, Math.Min(total - 1, qIndex));
            int startIdx = 0;
            int endIdx = total;
            if (total > maxSaved)
            {
                startIdx = Math.Max(0, safeCurIdx - (maxSaved / 2));
                endIdx = Math.Min(total, startIdx + maxSaved);
                if (endIdx - startIdx < maxSaved)
                    startIdx = Math.Max(0, endIdx - maxSaved);
            }

            int savedQIdx = 0;
            int savedAutoplayStart = -1;
            List<string> lines = new List<string>(endIdx - startIdx + 1);
            lines.Add(""); // placeholder for header
            int written = 0;
            for (int i = startIdx; i < endIdx; i++)
            {
                Track t = queue[i];
                if (t == null || string.IsNullOrEmpty(t.Src)) continue;
                if (savedAutoplayStart < 0 && autoplayQueueStart >= 0 && i >= autoplayQueueStart)
                    savedAutoplayStart = written;
                if (i == safeCurIdx) savedQIdx = written;
                lines.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "T\t{0}\t{1}\t{2}\t{3}\t{4}\t{5}",
                    CleanSessionField(t.Src),
                    CleanSessionField(t.Title),
                    CleanSessionField(t.Artist),
                    CleanSessionField(t.Album),
                    CleanSessionField(t.ChannelId),
                    Math.Max(0, t.Dur)));
                written++;
            }

            if (written == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }

            if (autoPlayRadio && savedAutoplayStart >= 0)
            {
                if (!string.IsNullOrEmpty(autoplaySeedVideoId))
                    lines.Add("S\t" + CleanSessionField(autoplaySeedVideoId));
                if (autoplayChips != null && autoplayChips.Count > 0)
                {
                    for (int ci = 0; ci < autoplayChips.Count; ci++)
                    {
                        RadioChip ch = autoplayChips[ci];
                        if (ch == null) continue;
                        lines.Add(string.Format(
                            CultureInfo.InvariantCulture,
                            "C\t{0}\t{1}\t{2}\t{3}",
                            CleanSessionField(ch.Title),
                            CleanSessionField(ch.PlaylistId),
                            CleanSessionField(ch.Params),
                            (ci == autoplayChipIndex) ? "1" : "0"));
                    }
                }
            }

            lines[0] = FormatSessionHeader(savedQIdx, posSec, shuffle, repeat, hasArtworkSeed ? currentArtworkSeed.ToArgb() : 0, savedAutoplayStart);
            if (immediate)
                File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
            else
                AsyncTextFileWriter.Enqueue(path, string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine);
        }
        catch { }
    }

    void ApplyRestoredTrackUi(Track t)
    {
        if (t == null) return;
        if (playerView != null)
        {
            playerView.Art = null;
            playerView.Title = t.Title ?? "";
            playerView.Artist = t.ArtistShown;
            playerView.Artists = t.Artists;
            playerView.Album = t.Album ?? "";
            playerView.ChannelId = t.ChannelId ?? "";
            playerView.TrackSrc = t.Src ?? "";
            playerView.DurationSec = t.Dur;
            playerView.Progress = playbackProgress;
            playerView.TimeCur = timeCur ?? "0:00";
            playerView.TimeTot = timeTot ?? "0:00";
        }
        if (list != null)
        {
            list.Current = t;
            list.Playing = false;
        }
        if (queueSidebar != null)
        {
            queueSidebar.Playing = false;
            queueSidebar.Current = t;
            queueSidebar.CurrentIndex = qIndex;
            queueSidebar.Invalidate();
        }
        UpdatePlayButton();
        UpdateLikeButton();
        SyncWindowsMediaControls(true);
        RefreshQueueSidebar();
        string tip = (t.Title ?? "") + " - " + t.ArtistShown;
        if (tray != null) tray.Text = tip.Length > 62 ? tip.Substring(0, 62) : tip;
        Text = (t.Title ?? "") + " - " + BuildInfo.AppDisplayName;
        if (bar != null) bar.Invalidate();
        if (list != null) list.Invalidate();

        Track req = t;
        ArtLoader.LoadLarge(req.Src, delegate(LargeArt la)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || cur != req)
                    {
                        if (la != null && la.Bmp != null) ArtLoader.EnqueueDispose(la.Bmp);
                        return;
                    }
                    if (la == null || la.Bmp == null) return;
                    Bitmap prevBarBmp = barBmp;
                    barBmp = la.Bmp;
                    barArtAmt = 1f;
                    if (prevBarBmp != null && !object.ReferenceEquals(prevBarBmp, la.Bmp))
                        ArtLoader.EnqueueDispose(prevBarBmp);
                    bool seedChanged = !hasArtworkSeed || currentArtworkSeed.ToArgb() != la.SeedColor.ToArgb();
                    currentArtworkSeed = la.SeedColor;
                    hasArtworkSeed = true;
                    if (playerView != null)
                    {
                        playerView.Art = la.Bmp;
                        playerView.Tint = la.SeedColor;
                    }
                    if (island != null && !island.IsDisposed) island.AlbumArt = la.Bmp;
                    if (seedChanged)
                    {
                        ApplyThemeLive(false);
                        lastSessionSaveTick = 0;
                        SavePlaybackSession(false);
                    }
                    if (bar != null) bar.InvalidateCookie();
                    if (mediaControls != null && cur == req) mediaControls.UpdateArtwork(req.Src, barBmp);
                }));
            }
            catch { }
        });
    }

    void RestorePlaybackSession()
    {
        try
        {
            string path = SessionFilePath();
            if (!File.Exists(path)) return;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines == null || lines.Length < 2) return;

            int savedQIdx, savedSeedArgb, savedAutoplayStart;
            double posSec;
            bool shuf;
            int rep;
            if (!TryParseSessionHeader(lines[0], out savedQIdx, out posSec, out shuf, out rep, out savedSeedArgb, out savedAutoplayStart))
                return;

            List<Track> restored = new List<Track>();
            string restoredSeed = "";
            List<RadioChip> restoredChips = new List<RadioChip>();
            int restoredChipIdx = 0;
            int restoredIdx = 0;
            int restoredAutoplayStart = -1;
            int rawTrackOrdinal = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line))
                    continue;
                if (line.StartsWith("S\t", StringComparison.Ordinal))
                {
                    string s = line.Substring(2).Trim();
                    if (SecurityHelpers.IsSafeVideoId(s)) restoredSeed = s;
                    continue;
                }
                if (line.StartsWith("C\t", StringComparison.Ordinal))
                {
                    string[] cParts = line.Split('\t');
                    if (cParts.Length >= 4)
                    {
                        bool sel = cParts.Length >= 5 && (cParts[4] == "1" || string.Equals(cParts[4], "true", StringComparison.OrdinalIgnoreCase));
                        if (sel) restoredChipIdx = restoredChips.Count;
                        restoredChips.Add(new RadioChip
                        {
                            Title = string.IsNullOrEmpty(cParts[1]) ? "All" : cParts[1],
                            PlaylistId = cParts[2] ?? "",
                            Params = cParts[3] ?? "",
                            Selected = sel
                        });
                    }
                    continue;
                }
                if (!line.StartsWith("T\t", StringComparison.Ordinal))
                    continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 7) continue;
                string src = parts[1];
                string title = parts[2];
                string artist = parts[3];
                string album = parts[4];
                string channelId = parts[5];
                int dur = 0;
                int.TryParse(parts[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out dur);
                if (dur < 0) dur = 0;

                Track t = null;
                if (src.StartsWith("yt:", StringComparison.Ordinal) && src.Length > 3)
                {
                    string vid = src.Substring(3);
                    if (SecurityHelpers.IsSafeVideoId(vid))
                        t = GetOnline(vid, string.IsNullOrEmpty(title) ? vid : title, artist, dur, channelId, album, 0);
                }
                else if (!string.IsNullOrEmpty(src) && File.Exists(src))
                {
                    for (int li = 0; li < library.Count; li++)
                    {
                        if (string.Equals(library[li].Src, src, StringComparison.OrdinalIgnoreCase))
                        {
                            t = library[li];
                            break;
                        }
                    }
                    if (t == null)
                    {
                        t = new Track
                        {
                            Src = src,
                            Title = string.IsNullOrEmpty(title) ? Path.GetFileNameWithoutExtension(src) : title,
                            Artist = artist ?? "",
                            Album = album ?? "",
                            ChannelId = channelId ?? "",
                            Dur = dur,
                            Meta = true
                        };
                    }
                }

                if (t != null)
                {
                    if (restoredAutoplayStart < 0 && savedAutoplayStart >= 0 && rawTrackOrdinal >= savedAutoplayStart)
                        restoredAutoplayStart = restored.Count;
                    if (rawTrackOrdinal == savedQIdx) restoredIdx = restored.Count;
                    restored.Add(t);
                }
                else if (rawTrackOrdinal < savedQIdx)
                {
                    restoredIdx = Math.Max(0, restored.Count);
                }
                rawTrackOrdinal++;
            }

            if (restored.Count == 0) return;
            restoredIdx = Math.Max(0, Math.Min(restored.Count - 1, restoredIdx));

            if (!autoPlayRadio && restoredAutoplayStart >= 0)
            {
                int cutAt = Math.Max(restoredAutoplayStart, restoredIdx + 1);
                if (cutAt < restored.Count)
                    restored.RemoveRange(cutAt, restored.Count - cutAt);
                autoplayQueueStart = -1;
            }
            else
            {
                autoplayQueueStart = (restoredAutoplayStart >= 0 && restoredAutoplayStart < restored.Count)
                    ? restoredAutoplayStart
                    : -1;
            }
            autoplayChips.Clear();
            autoplayChipIndex = 0;
            if (autoPlayRadio && autoplayQueueStart >= 0 && restoredChips.Count > 0)
            {
                autoplayChips.AddRange(restoredChips);
                autoplayChipIndex = Math.Max(0, Math.Min(autoplayChips.Count - 1, restoredChipIdx));
            }

            shuffle = shuf;
            repeat = rep;
            baseQueue = (autoplayQueueStart >= 0 && autoplayQueueStart <= restored.Count)
                ? restored.GetRange(0, autoplayQueueStart)
                : new List<Track>(restored);
            queue = new List<Track>(restored);
            qIndex = restoredIdx;
            cur = queue[qIndex];
            autoplaySeedVideoId = !string.IsNullOrEmpty(restoredSeed)
                ? restoredSeed
                : ((cur != null && cur.IsOnline) ? (cur.VideoId ?? "") : "");
            expectPlaying = false;
            sawPlaying = false;

            if (cur.Dur > 2 && posSec > cur.Dur - 1)
                posSec = Math.Max(0.0, cur.Dur - 1.0);
            SetPendingSeekForTrack(cur, posSec);
            timeCur = Util.Fmt((int)Math.Round(posSec));
            timeTot = Util.Fmt(cur.Dur);
            playbackProgress = (cur.Dur > 0) ? Math.Max(0.0, Math.Min(1.0, posSec / cur.Dur)) : 0.0;
            ApplyRestoredTrackUi(cur);
        }
        catch { }
    }

    void ApplyPendingSessionRestoreSeekIfNeeded()
    {
        if (!HasPendingSeekForCurrent()) return;
        double target = pendingSessionRestorePosSec;
        ClearPendingSeek();
        int maxDur = DurationNow();
        if (maxDur > 2 && target > maxDur - 1)
            target = Math.Max(0.0, maxDur - 1.0);
        if (target > 0.25)
            SeekTo(target);
    }
}
