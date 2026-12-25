using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

// Deep-link parsing and handling for metrolist:// and YouTube Music / YouTube HTTPS URLs
partial class AppWindow
{
    static readonly Regex RxYtDuration = new Regex(
        @"^(?:(\d+)h)?(?:(\d+)m)?(?:(\d+)s?)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static bool IsSafeYouTubeIdToken(string token, int minLen, int maxLen)
    {
        if (string.IsNullOrEmpty(token)) return false;
        if (token.Length < minLen || token.Length > maxLen) return false;
        for (int i = 0; i < token.Length; i++)
        {
            char c = token[i];
            bool ok = (c >= 'A' && c <= 'Z') ||
                      (c >= 'a' && c <= 'z') ||
                      (c >= '0' && c <= '9') ||
                      c == '_' || c == '-';
            if (!ok) return false;
        }
        return true;
    }

    public static int ParseYouTubeTimestampSec(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;
        string s = raw.Trim();
        int plain;
        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out plain))
            return Math.Max(0, Math.Min(86400, plain));
        Match m = RxYtDuration.Match(s);
        if (!m.Success) return 0;
        int h = 0, min = 0, sec = 0;
        if (m.Groups[1].Success) int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out h);
        if (m.Groups[2].Success) int.TryParse(m.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out min);
        if (m.Groups[3].Success) int.TryParse(m.Groups[3].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out sec);
        long total = (long)h * 3600L + (long)min * 60L + (long)sec;
        if (total < 0L) return 0;
        if (total > 86400L) return 86400;
        return (int)total;
    }

    static Dictionary<string, string> ParseQueryPairs(string query)
    {
        Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(query)) return map;
        string q = query.TrimStart('?');
        string[] pairs = q.Split('&');
        for (int i = 0; i < pairs.Length; i++)
        {
            string p = pairs[i];
            if (string.IsNullOrEmpty(p)) continue;
            int eq = p.IndexOf('=');
            if (eq <= 0) continue;
            string k = Uri.UnescapeDataString(p.Substring(0, eq));
            string v = Uri.UnescapeDataString(p.Substring(eq + 1).Replace('+', ' '));
            if (!map.ContainsKey(k)) map[k] = v;
        }
        return map;
    }

    static bool ClassifyBrowseId(string id, out string kind, out string targetId)
    {
        kind = "";
        targetId = "";
        if (!IsSafeYouTubeIdToken(id, 4, 80)) return false;
        if (id.StartsWith("UC", StringComparison.Ordinal))
        {
            kind = "artist";
            targetId = id;
            return true;
        }
        if (id.StartsWith("VL", StringComparison.Ordinal))
        {
            kind = "playlist";
            targetId = id;
            return true;
        }
        if (id.StartsWith("MPREb", StringComparison.Ordinal) ||
            id.StartsWith("OLAK", StringComparison.Ordinal) ||
            id.StartsWith("PL", StringComparison.Ordinal))
        {
            kind = id.StartsWith("PL", StringComparison.Ordinal) ? "playlist" : "album";
            targetId = id;
            return true;
        }
        kind = "album";
        targetId = id;
        return true;
    }

    public static bool TryParseDeepLink(string rawInput, out string kind, out string targetId, out int startSec)
    {
        kind = "";
        targetId = "";
        startSec = 0;
        if (string.IsNullOrWhiteSpace(rawInput)) return false;
        string raw = rawInput.Trim();

        Uri uri;
        if (!Uri.TryCreate(raw, UriKind.Absolute, out uri)) return false;
        string scheme = (uri.Scheme ?? "").ToLowerInvariant();
        Dictionary<string, string> qp = ParseQueryPairs(uri.Query);

        if (scheme == "metrolist")
        {
            string host = (uri.Host ?? "").ToLowerInvariant();
            string pathSeg = (uri.AbsolutePath ?? "").Trim('/');
            string firstSeg = pathSeg;
            int slash = pathSeg.IndexOf('/');
            if (slash >= 0) firstSeg = pathSeg.Substring(0, slash);

            if (host == "watch" || host == "track" || host == "song")
            {
                string vid = !string.IsNullOrEmpty(firstSeg) ? firstSeg : (qp.ContainsKey("v") ? qp["v"] : "");
                if (!SecurityHelpers.IsSafeVideoId(vid)) return false;
                kind = "track";
                targetId = vid;
                if (qp.ContainsKey("t")) startSec = ParseYouTubeTimestampSec(qp["t"]);
                return true;
            }
            if (host == "playlist")
            {
                string listId = !string.IsNullOrEmpty(firstSeg) ? firstSeg : (qp.ContainsKey("list") ? qp["list"] : "");
                if (!IsSafeYouTubeIdToken(listId, 4, 80)) return false;
                kind = "playlist";
                targetId = listId;
                return true;
            }
            if (host == "album")
            {
                string bid = !string.IsNullOrEmpty(firstSeg) ? firstSeg : (qp.ContainsKey("id") ? qp["id"] : "");
                if (!IsSafeYouTubeIdToken(bid, 4, 80)) return false;
                kind = "album";
                targetId = bid;
                return true;
            }
            if (host == "artist" || host == "channel")
            {
                string cid = !string.IsNullOrEmpty(firstSeg) ? firstSeg : (qp.ContainsKey("id") ? qp["id"] : "");
                if (!IsSafeYouTubeIdToken(cid, 4, 80)) return false;
                kind = "artist";
                targetId = cid;
                return true;
            }
            return false;
        }

        if (!SecurityHelpers.IsSafeHttpsUrl(raw, "youtube.com", "youtu.be"))
            return false;

        string h = (uri.Host ?? "").ToLowerInvariant();
        string path = (uri.AbsolutePath ?? "").Trim('/');
        string[] segs = string.IsNullOrEmpty(path) ? new string[0] : path.Split('/');

        if (h == "youtu.be")
        {
            if (segs.Length >= 1 && SecurityHelpers.IsSafeVideoId(segs[0]))
            {
                kind = "track";
                targetId = segs[0];
                if (qp.ContainsKey("t")) startSec = ParseYouTubeTimestampSec(qp["t"]);
                return true;
            }
            return false;
        }

        if (segs.Length >= 1 && string.Equals(segs[0], "watch", StringComparison.OrdinalIgnoreCase))
        {
            if (qp.ContainsKey("v") && SecurityHelpers.IsSafeVideoId(qp["v"]))
            {
                kind = "track";
                targetId = qp["v"];
                if (qp.ContainsKey("t")) startSec = ParseYouTubeTimestampSec(qp["t"]);
                return true;
            }
            if (qp.ContainsKey("list") && IsSafeYouTubeIdToken(qp["list"], 4, 80))
            {
                kind = "playlist";
                targetId = qp["list"];
                return true;
            }
            return false;
        }

        if (segs.Length >= 1 && string.Equals(segs[0], "playlist", StringComparison.OrdinalIgnoreCase))
        {
            if (qp.ContainsKey("list") && IsSafeYouTubeIdToken(qp["list"], 4, 80))
            {
                kind = "playlist";
                targetId = qp["list"];
                return true;
            }
            return false;
        }

        if (segs.Length >= 2 && string.Equals(segs[0], "browse", StringComparison.OrdinalIgnoreCase))
            return ClassifyBrowseId(segs[1], out kind, out targetId);

        if (segs.Length >= 2 && string.Equals(segs[0], "channel", StringComparison.OrdinalIgnoreCase))
        {
            if (IsSafeYouTubeIdToken(segs[1], 4, 80) && segs[1].StartsWith("UC", StringComparison.Ordinal))
            {
                kind = "artist";
                targetId = segs[1];
                return true;
            }
        }

        return false;
    }

    void HydrateOnlineTrackMetadata(Track t)
    {
        if (t == null || string.IsNullOrEmpty(t.VideoId)) return;
        string reqVid = t.VideoId;
        MetrolistBrowse.FetchTrackInfo(reqVid, delegate(string rTitle, string rArtist, int rDur, string rCh)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (!string.IsNullOrEmpty(rTitle)) t.Title = rTitle;
                    if (!string.IsNullOrEmpty(rArtist)) t.Artist = rArtist;
                    if (!string.IsNullOrEmpty(rCh)) t.ChannelId = rCh;
                    if (rDur > 0 && t.Dur <= 0) t.Dur = rDur;
                    if (cur == t)
                    {
                        if (playerView != null)
                        {
                            playerView.Title = t.Title;
                            playerView.Artist = t.ArtistShown;
                            playerView.ChannelId = t.ChannelId ?? "";
                            if (t.Dur > 0) playerView.DurationSec = t.Dur;
                            playerView.Invalidate();
                        }
                        if (t.Dur > 0) timeTot = Util.Fmt(t.Dur);
                        if (bar != null) bar.Invalidate();
                        Text = t.Title + " - " + BuildInfo.AppDisplayName;
                        SyncTrayMenuState();
                        SyncDynamicIsland();
                        SyncDiscordPresence();
                    }
                    if (list != null) list.Invalidate();
                }));
            }
            catch { }
        });
    }

    bool HandleYouTubeDeepLink(string rawInput)
    {
        string kind, targetId;
        int startSec;
        if (!TryParseDeepLink(rawInput, out kind, out targetId, out startSec))
            return false;

        BringAppToFront();
        if (kind == "track")
        {
            Track t = GetOnline(targetId, targetId, "YouTube Music", 0, "");
            if (startSec > 0)
                SetPendingSeekForTrack(t, startSec);
            StartQueue(new List<Track> { t }, 0, false);
            HydrateOnlineTrackMetadata(t);
            return true;
        }
        if (kind == "playlist")
        {
            HidePlayer();
            string vlId = targetId.StartsWith("VL", StringComparison.OrdinalIgnoreCase) ? targetId : ("VL" + targetId);
            OpenAlbumPage(vlId, "Playlist", "YouTube Music", "", "");
            return true;
        }
        if (kind == "album")
        {
            HidePlayer();
            OpenAlbumPage(targetId, "Album", "YouTube Music", "", "");
            return true;
        }
        if (kind == "artist")
        {
            HidePlayer();
            OpenArtistPage("Artist", targetId, "", true);
            return true;
        }
        return false;
    }
}
