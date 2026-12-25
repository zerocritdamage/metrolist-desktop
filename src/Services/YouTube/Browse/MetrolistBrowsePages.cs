using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

static partial class MetrolistBrowse
{
    private static void TryExtractHeaderMeta(Dictionary<string, object> n, ref string title, ref string artist, ref string channelId, ref int year)
    {
        if (n == null) return;
        string t = Util.YtText(n, "title");
        if (!string.IsNullOrEmpty(t)) title = t;

        string strap = Track.CleanArtist(Util.YtText(n, "straplineTextOne"));
        if (!string.IsNullOrEmpty(strap)) artist = strap;

        Dictionary<string, object> strapObj = Util.DictObj(n, "straplineTextOne");
        IList strapRuns = strapObj != null && strapObj.ContainsKey("runs") ? strapObj["runs"] as IList : null;
        if (strapRuns != null)
        {
            foreach (object ro in strapRuns)
            {
                Dictionary<string, object> rd = ro as Dictionary<string, object>;
                string chId = Util.DictStr(Util.DictObj(Util.DictObj(rd, "navigationEndpoint"), "browseEndpoint"), "browseId");
                if (!string.IsNullOrEmpty(chId) && chId.StartsWith("UC"))
                {
                    if (string.IsNullOrEmpty(channelId)) channelId = chId;
                    break;
                }
            }
        }

        string sub = Util.YtText(n, "subtitle") ?? "";
        if (!string.IsNullOrEmpty(sub) && year == 0)
        {
            Match ym = Regex.Match(sub, @"\b(19\d{2}|20\d{2})\b");
            if (ym.Success) int.TryParse(ym.Groups[1].Value, out year);
        }

        if (string.IsNullOrEmpty(artist))
        {
            string sa, sch, salb;
            int sdur, syr;
            ExtractArtistAndDurFromRuns(Util.DictObj(n, "subtitle"), out sa, out sch, out salb, out sdur, out syr);
            if (!string.IsNullOrEmpty(sa)) artist = sa;
            if (string.IsNullOrEmpty(channelId) && !string.IsNullOrEmpty(sch))
                channelId = sch;
            if (year == 0 && syr > 0)
                year = syr;
        }
    }

    public static void FetchAlbumPage(string browseId, string fallbackTitle, string fallbackArtist, string fallbackThumb, int fallbackYear, Action<AlbumPageData> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            AlbumPageData data = new AlbumPageData
            {
                BrowseId = browseId ?? "",
                Title = fallbackTitle ?? "",
                Artist = Track.CleanArtist(fallbackArtist),
                ThumbUrl = fallbackThumb ?? "",
                Year = fallbackYear
            };
            try
            {
                if (!string.IsNullOrEmpty(browseId))
                {
                    JavaScriptSerializer j = Util.NewJson();
                    string body = "{\"context\":" + ContextJson() + ",\"browseId\":" + j.Serialize(browseId) + "}";
                    string resp = MusicPost("browse", body);
                    object root = j.DeserializeObject(resp);
                    HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    WalkDict(root, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "musicResponsiveHeaderRenderer" || key == "musicDetailHeaderRenderer")
                        {
                            string hdrTitle = data.Title;
                            string hdrArtist = data.Artist;
                            string hdrCh = data.ArtistChannelId;
                            int hdrYear = data.Year;
                            TryExtractHeaderMeta(n, ref hdrTitle, ref hdrArtist, ref hdrCh, ref hdrYear);
                            data.Title = hdrTitle;
                            data.Artist = hdrArtist;
                            data.ArtistChannelId = hdrCh;
                            data.Year = hdrYear;

                            string sub = Util.YtText(n, "subtitle") ?? "";
                            if (!string.IsNullOrEmpty(sub))
                                data.Subtitle = sub;

                            string secSub = Util.YtText(n, "secondSubtitle") ?? "";
                            if (!string.IsNullOrEmpty(secSub))
                            {
                                secSub = Regex.Replace(secSub, @"\s*[\u2022\u00B7]\s*", " \u2022 ");
                                data.SecondSubtitle = Regex.Replace(secSub, @"\s{2,}", " ").Trim();
                            }

                            Dictionary<string, object> descShelf = Util.DictObj(Util.DictObj(n, "description"), "musicDescriptionShelfRenderer");
                            string desc = descShelf != null ? Util.YtText(descShelf, "description") : "";
                            if (string.IsNullOrEmpty(desc)) desc = Util.YtText(n, "description");
                            if (!string.IsNullOrEmpty(desc)) data.Description = desc.Trim();

                            string th = BestThumb(Util.DictObj(Util.DictObj(n, "thumbnail"), "musicThumbnailRenderer"));
                            if (!string.IsNullOrEmpty(th))
                            {
                                th = Regex.Replace(th, @"=w\d+-h\d+", "=w1200-h1200");
                                th = Regex.Replace(th, @"=s\d+", "=s1200");
                                data.ThumbUrl = th;
                            }
                        }
                        else if (key == "musicPlayButtonRenderer" && string.IsNullOrEmpty(data.PlaylistId))
                        {
                            string plId = Util.DictStr(Util.DictObj(Util.DictObj(n, "playNavigationEndpoint"), "watchPlaylistEndpoint"), "playlistId")
                                       ?? Util.DictStr(Util.DictObj(Util.DictObj(n, "playNavigationEndpoint"), "watchEndpoint"), "playlistId");
                            if (!string.IsNullOrEmpty(plId)) data.PlaylistId = plId;
                        }
                        else if (key == "musicDescriptionShelfRenderer" && string.IsNullOrEmpty(data.Description))
                        {
                            string desc = Util.YtText(n, "description");
                            if (!string.IsNullOrEmpty(desc)) data.Description = desc.Trim();
                        }
                        else if (key == "musicResponsiveListItemRenderer")
                        {
                            SearchYTItem yt = ParseSearchResponsiveItem(n, data.Artist, data.ArtistChannelId);
                            if (yt != null && !string.IsNullOrEmpty(yt.Id) && seen.Add(yt.Id))
                            {
                                data.Tracks.Add(new OnlineItem
                                {
                                    Id = yt.Id,
                                    Title = yt.Title,
                                    Uploader = string.IsNullOrEmpty(yt.Artist) ? data.Artist : yt.Artist,
                                    ChannelId = string.IsNullOrEmpty(yt.ChannelId) ? data.ArtistChannelId : yt.ChannelId,
                                    Album = data.Title,
                                    Dur = yt.Dur,
                                    Year = data.Year > 0 ? data.Year : yt.Year
                                });
                            }
                        }
                    });

                    // Fallback: if tracks were empty and we have a playlistId, browse VL<playlistId>
                    if (data.Tracks.Count == 0 && !string.IsNullOrEmpty(data.PlaylistId))
                    {
                        string vlId = data.PlaylistId.StartsWith("VL") ? data.PlaylistId : ("VL" + data.PlaylistId);
                        string body2 = "{\"context\":" + ContextJson() + ",\"browseId\":" + j.Serialize(vlId) + "}";
                        string resp2 = MusicPost("browse", body2);
                        object root2 = j.DeserializeObject(resp2);
                        WalkDict(root2, delegate(string key, Dictionary<string, object> n)
                        {
                            if (key == "musicResponsiveListItemRenderer")
                            {
                                SearchYTItem yt = ParseSearchResponsiveItem(n, data.Artist, data.ArtistChannelId);
                                if (yt != null && !string.IsNullOrEmpty(yt.Id) && seen.Add(yt.Id))
                                {
                                    data.Tracks.Add(new OnlineItem
                                    {
                                        Id = yt.Id,
                                        Title = yt.Title,
                                        Uploader = string.IsNullOrEmpty(yt.Artist) ? data.Artist : yt.Artist,
                                        ChannelId = string.IsNullOrEmpty(yt.ChannelId) ? data.ArtistChannelId : yt.ChannelId,
                                        Album = data.Title,
                                        Dur = yt.Dur,
                                        Year = data.Year > 0 ? data.Year : yt.Year
                                    });
                                }
                            }
                        });
                    }
                    // Backfill track metadata when WalkDict visited tracklist before the album header.
                    for (int ti = 0; ti < data.Tracks.Count; ti++)
                    {
                        OnlineItem tr = data.Tracks[ti];
                        if (string.IsNullOrEmpty(Track.CleanArtist(tr.Uploader)) && !string.IsNullOrEmpty(data.Artist))
                            tr.Uploader = data.Artist;
                        if (string.IsNullOrEmpty(tr.ChannelId) && !string.IsNullOrEmpty(data.ArtistChannelId))
                            tr.ChannelId = data.ArtistChannelId;
                        if (string.IsNullOrEmpty(tr.Album) && !string.IsNullOrEmpty(data.Title))
                            tr.Album = data.Title;
                        if (tr.Year == 0 && data.Year > 0)
                            tr.Year = data.Year;
                    }
                }
            }
            catch { }

            if (data.Tracks.Count == 0 && !string.IsNullOrEmpty(data.Title))
            {
                try
                {
                    List<ChannelItem> dummy = new List<ChannelItem>();
                    string tok;
                    Innertube.MusicSearch((data.Artist + " " + data.Title).Trim(), data.Tracks, dummy, out tok);
                }
                catch { }
            }

            if (string.IsNullOrEmpty(data.SecondSubtitle) && data.Tracks.Count > 0)
            {
                int totalSec = 0;
                foreach (OnlineItem t in data.Tracks) totalSec += Math.Max(0, t.Dur);
                string durStr = totalSec >= 3600
                    ? string.Format("{0}:{1:D2}:{2:D2}", totalSec / 3600, (totalSec % 3600) / 60, totalSec % 60)
                    : string.Format("{0}:{1:D2}", totalSec / 60, totalSec % 60);
                data.SecondSubtitle = data.Tracks.Count + (data.Tracks.Count == 1 ? " song " : " songs ") + durStr;
            }

            if (done != null) done(data);
        });
    }

    private static SearchYTItem ParseMusicCardShelf(Dictionary<string, object> n)
    {
        if (n == null) return null;
        string title = Util.YtText(n, "title");
        string sub = Util.YtText(n, "subtitle") ?? "";
        if (string.IsNullOrEmpty(title)) return null;
        string thumb = BestThumb(Util.DictObj(n, "thumbnail") != null ? Util.DictObj(Util.DictObj(n, "thumbnail"), "musicThumbnailRenderer") ?? n : n);
        if (!string.IsNullOrEmpty(thumb))
        {
            thumb = Regex.Replace(thumb, @"=w\d+-h\d+", "=w544-h544");
            thumb = Regex.Replace(thumb, @"=s\d+", "=s544");
        }

        Dictionary<string, object> onTap = Util.DictObj(n, "onTap");
        string vid = Util.DictStr(Util.DictObj(onTap, "watchEndpoint"), "videoId");
        string browseId = Util.DictStr(Util.DictObj(onTap, "browseEndpoint"), "browseId");

        SearchYTItem yt = new SearchYTItem();
        yt.Title = title;
        yt.Subtitle = sub;
        yt.ThumbUrl = thumb ?? "";

        if (!string.IsNullOrEmpty(vid) && vid.Length == 11)
        {
            yt.Kind = (sub.StartsWith("Video", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
            yt.Id = vid;
            int yr;
            ExtractArtistAndDurFromRuns(Util.DictObj(n, "subtitle"), out yt.Artist, out yt.ChannelId, out yt.Album, out yt.Dur, out yr);
            yt.Year = yr;
            if (!string.IsNullOrEmpty(yt.ThumbUrl))
                ArtLoader.RegisterTrackThumb("yt:" + vid, yt.ThumbUrl);
            if (!string.IsNullOrEmpty(yt.Artist) && string.IsNullOrEmpty(yt.ThumbUrl))
                yt.ThumbUrl = "https://i.ytimg.com/vi/" + vid + "/hqdefault.jpg";
            return yt;
        }
        if (!string.IsNullOrEmpty(browseId))
        {
            yt.BrowseId = browseId;
            if (browseId.StartsWith("UC"))
            {
                yt.Kind = 3; // Artist
                yt.ChannelId = browseId;
                yt.Artist = title;
            }
            else if (browseId.StartsWith("MPRE"))
            {
                yt.Kind = 2; // Album
                int yr;
                ExtractArtistAndDurFromRuns(Util.DictObj(n, "subtitle"), out yt.Artist, out yt.ChannelId, out yt.Album, out yt.Dur, out yr);
                yt.Year = yr;
            }
            else
            {
                yt.Kind = 4; // Playlist
            }
            return yt;
        }
        return null;
    }

    private static SearchYTItem ParseSearchResponsiveItem(Dictionary<string, object> r, string fallbackArtist, string fallbackChannelId)
    {
        if (r == null) return null;
        string vid = Util.DictStr(Util.DictObj(r, "playlistItemData"), "videoId");
        if (string.IsNullOrEmpty(vid))
            vid = Util.DictStr(Util.DictObj(Util.DictObj(r, "navigationEndpoint"), "watchEndpoint"), "videoId");
        if (string.IsNullOrEmpty(vid))
        {
            Dictionary<string, object> pne = Util.DictObj(Util.DictObj(Util.DictObj(Util.DictObj(r, "overlay"), "musicItemThumbnailOverlayRenderer"), "content"), "musicPlayButtonRenderer");
            vid = Util.DictStr(Util.DictObj(Util.DictObj(pne, "playNavigationEndpoint"), "watchEndpoint"), "videoId");
        }
        string browseId = Util.DictStr(Util.DictObj(Util.DictObj(r, "navigationEndpoint"), "browseEndpoint"), "browseId");
        string pageType = Util.DictStr(Util.DictObj(Util.DictObj(Util.DictObj(Util.DictObj(r, "navigationEndpoint"), "browseEndpoint"), "browseEndpointContextSupportedConfigs"), "browseEndpointContextMusicConfig"), "pageType") ?? "";

        IList flex = r.ContainsKey("flexColumns") ? r["flexColumns"] as IList : null;
        if (flex == null || flex.Count == 0) return null;

        Dictionary<string, object> c0 = Util.DictObj(flex[0] as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer");
        string title = Util.YtText(c0, "text");
        if (string.IsNullOrEmpty(title)) return null;

        if (string.IsNullOrEmpty(vid))
        {
            IList runs0 = Util.DictObj(c0, "text") != null && Util.DictObj(c0, "text").ContainsKey("runs") ? Util.DictObj(c0, "text")["runs"] as IList : null;
            if (runs0 != null && runs0.Count > 0)
                vid = Util.DictStr(Util.DictObj(Util.DictObj(runs0[0] as Dictionary<string, object>, "navigationEndpoint"), "watchEndpoint"), "videoId");
        }
        if (string.IsNullOrEmpty(vid) && string.IsNullOrEmpty(browseId))
        {
            WalkDict(r, delegate(string k, Dictionary<string, object> sub)
            {
                if (string.IsNullOrEmpty(vid) && k == "watchEndpoint")
                {
                    string v = Util.DictStr(sub, "videoId");
                    if (!string.IsNullOrEmpty(v) && v.Length == 11) vid = v;
                }
            });
        }

        string artist = "", channelId = "", album = "";
        int dur = 0, year = 0;
        string subText = "";
        for (int colIdx = 1; colIdx < flex.Count; colIdx++)
        {
            Dictionary<string, object> cCol = Util.DictObj(flex[colIdx] as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer");
            if (colIdx == 1) subText = Util.YtText(cCol, "text") ?? "";
            string a2, ch2, al2;
            int d2, y2;
            ExtractArtistAndDurFromRuns(Util.DictObj(cCol, "text"), out a2, out ch2, out al2, out d2, out y2);
            if (string.IsNullOrEmpty(artist) && !string.IsNullOrEmpty(a2)) artist = a2;
            if (string.IsNullOrEmpty(channelId) && !string.IsNullOrEmpty(ch2)) channelId = ch2;
            if (string.IsNullOrEmpty(album) && !string.IsNullOrEmpty(al2)) album = al2;
            if (dur == 0 && d2 > 0) dur = d2;
            if (year == 0 && y2 > 0) year = y2;
        }

        IList fixedCols = r.ContainsKey("fixedColumns") ? r["fixedColumns"] as IList : null;
        if (dur == 0 && fixedCols != null && fixedCols.Count > 0)
        {
            Dictionary<string, object> fc0 = Util.DictObj(fixedCols[0] as Dictionary<string, object>, "musicResponsiveListItemFixedColumnRenderer")
                                          ?? Util.DictObj(fixedCols[0] as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer");
            dur = ParseLen(Util.YtText(fc0, "text"));
        }

        if (string.IsNullOrEmpty(artist) && !string.IsNullOrEmpty(fallbackArtist)) artist = fallbackArtist;
        if (string.IsNullOrEmpty(channelId) && !string.IsNullOrEmpty(fallbackChannelId)) channelId = fallbackChannelId;

        string thumb = BestThumb(Util.DictObj(r, "thumbnail") != null ? Util.DictObj(Util.DictObj(r, "thumbnail"), "musicThumbnailRenderer") ?? r : r);
        if (!string.IsNullOrEmpty(thumb))
        {
            thumb = Regex.Replace(thumb, @"=w\d+-h\d+", "=w544-h544");
            thumb = Regex.Replace(thumb, @"=s\d+", "=s544");
        }

        SearchYTItem yt = new SearchYTItem();
        yt.Title = title;
        yt.Subtitle = subText;
        yt.Artist = artist;
        yt.ChannelId = channelId;
        yt.Album = album;
        yt.Dur = dur;
        yt.Year = year;
        yt.ThumbUrl = thumb ?? "";

        if (!string.IsNullOrEmpty(vid) && vid.Length == 11 && string.IsNullOrEmpty(browseId))
        {
            yt.Kind = (subText.StartsWith("Video", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
            yt.Id = vid;
            if (!string.IsNullOrEmpty(yt.ThumbUrl))
                ArtLoader.RegisterTrackThumb("yt:" + vid, yt.ThumbUrl);
            return yt;
        }
        if (!string.IsNullOrEmpty(browseId))
        {
            yt.BrowseId = browseId;
            if (browseId.StartsWith("UC") || pageType.Contains("ARTIST") || pageType.Contains("USER_CHANNEL"))
            {
                yt.Kind = 3; // Artist
                yt.ChannelId = browseId;
                yt.Artist = title;
                return yt;
            }
            if (browseId.StartsWith("MPRE") || pageType.Contains("ALBUM"))
            {
                yt.Kind = 2; // Album
                return yt;
            }
            yt.Kind = 4; // Playlist
            return yt;
        }
        if (!string.IsNullOrEmpty(vid) && vid.Length == 11)
        {
            yt.Kind = (subText.StartsWith("Video", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
            yt.Id = vid;
            return yt;
        }
        return null;
    }

    private static void ExtractArtistAndDurFromRuns(Dictionary<string, object> textObj, out string artist, out string channelId, out string album, out int dur, out int year)
    {
        artist = "";
        channelId = "";
        album = "";
        dur = 0;
        year = 0;
        if (textObj == null || !textObj.ContainsKey("runs")) return;
        IList runs = textObj["runs"] as IList;
        if (runs == null) return;
        List<string> artistNames = new List<string>();

        foreach (object ro in runs)
        {
            Dictionary<string, object> rd = ro as Dictionary<string, object>;
            if (rd == null) continue;
            string rawRun = (Util.DictStr(rd, "text") ?? "").Trim();
            if (rawRun.Length == 0) continue;

            Dictionary<string, object> be = Util.DictObj(Util.DictObj(rd, "navigationEndpoint"), "browseEndpoint");
            string bid = Util.DictStr(be, "browseId") ?? "";
            string pt = Util.DictStr(Util.DictObj(Util.DictObj(be, "browseEndpointContextSupportedConfigs"), "browseEndpointContextMusicConfig"), "pageType") ?? "";
            bool isArtistLink = bid.StartsWith("UC") || pt.Contains("ARTIST") || pt.Contains("USER_CHANNEL");
            bool isAlbumLink = bid.StartsWith("MPRE") || pt.Contains("ALBUM");

            string[] segs = rawRun.Split(new char[] { '\u2022', '\u00B7' }, StringSplitOptions.RemoveEmptyEntries);
            for (int si = 0; si < segs.Length; si++)
            {
                string t = segs[si].Trim();
                if (t.Length == 0) continue;

                if (Regex.IsMatch(t, @"^\d{1,2}:\d{2}(:\d{2})?$"))
                {
                    if (dur == 0) dur = ParseLen(t);
                    continue;
                }
                int yr;
                if (t.Length == 4 && int.TryParse(t, out yr) && yr >= 1950 && yr <= 2035)
                {
                    if (year == 0) year = yr;
                    continue;
                }
                if (Track.IsMetadataNoise(t)) continue;

                if (isAlbumLink)
                {
                    if (string.IsNullOrEmpty(album)) album = t;
                }
                else if (isArtistLink)
                {
                    if (!artistNames.Contains(t)) artistNames.Add(t);
                    if (string.IsNullOrEmpty(channelId) && !string.IsNullOrEmpty(bid)) channelId = bid;
                }
                else if (artistNames.Count == 0 && string.IsNullOrEmpty(album))
                {
                    artistNames.Add(t);
                }
            }
        }
        if (artistNames.Count > 0)
            artist = Track.CleanArtist(string.Join(", ", artistNames.ToArray()));
    }

    private static OnlineItem ParseResponsiveSong(Dictionary<string, object> r)
    {
        string id = Util.DictStr(Util.DictObj(r, "playlistItemData"), "videoId");
        IList flex = r.ContainsKey("flexColumns") ? r["flexColumns"] as IList : null;
        string title = null;
        string artist = "", chId = "", alb = "";
        int dur = 0, yr = 0;

        if (flex != null && flex.Count > 0)
        {
            Dictionary<string, object> c0 = Util.DictObj(flex[0] as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer");
            title = Util.YtText(c0, "text");
            if (string.IsNullOrEmpty(id))
            {
                IList runs0 = Util.DictObj(c0, "text") != null && Util.DictObj(c0, "text").ContainsKey("runs") ? Util.DictObj(c0, "text")["runs"] as IList : null;
                if (runs0 != null && runs0.Count > 0)
                {
                    id = Util.DictStr(Util.DictObj(Util.DictObj(runs0[0] as Dictionary<string, object>, "navigationEndpoint"), "watchEndpoint"), "videoId");
                }
            }
            for (int colIdx = 1; colIdx < flex.Count; colIdx++)
            {
                Dictionary<string, object> cCol = Util.DictObj(flex[colIdx] as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer");
                string a2, ch2, al2;
                int d2, y2;
                ExtractArtistAndDurFromRuns(Util.DictObj(cCol, "text"), out a2, out ch2, out al2, out d2, out y2);
                if (string.IsNullOrEmpty(artist) && !string.IsNullOrEmpty(a2)) artist = a2;
                if (string.IsNullOrEmpty(chId) && !string.IsNullOrEmpty(ch2)) chId = ch2;
                if (string.IsNullOrEmpty(alb) && !string.IsNullOrEmpty(al2)) alb = al2;
                if (dur == 0 && d2 > 0) dur = d2;
                if (yr == 0 && y2 > 0) yr = y2;
            }
        }
        IList fixedCols = r.ContainsKey("fixedColumns") ? r["fixedColumns"] as IList : null;
        if (dur == 0 && fixedCols != null && fixedCols.Count > 0)
        {
            Dictionary<string, object> fc0 = Util.DictObj(fixedCols[0] as Dictionary<string, object>, "musicResponsiveListItemFixedColumnRenderer");
            dur = ParseLen(Util.YtText(fc0, "text"));
        }

        if (string.IsNullOrEmpty(id) || id.Length != 11 || string.IsNullOrEmpty(title)) return null;
        string songThumb = BestThumb(Util.DictObj(r, "thumbnail") != null ? Util.DictObj(Util.DictObj(r, "thumbnail"), "musicThumbnailRenderer") ?? r : r);
        if (!string.IsNullOrEmpty(songThumb))
        {
            songThumb = Regex.Replace(songThumb, @"=w\d+-h\d+", "=w544-h544");
            songThumb = Regex.Replace(songThumb, @"=s\d+", "=s544");
            ArtLoader.RegisterTrackThumb("yt:" + id, songThumb);
        }
        OnlineItem it = new OnlineItem();
        it.Id = id;
        it.Title = title;
        it.Uploader = Track.CleanArtist(artist);
        it.ChannelId = chId ?? "";
        it.Album = alb ?? "";
        it.Dur = dur;
        it.Year = yr;
        return it;
    }

    private static string BestThumb(Dictionary<string, object> mtr)
    {
        Dictionary<string, object> th = Util.DictObj(mtr, "thumbnail");
        IList list = th != null && th.ContainsKey("thumbnails") ? th["thumbnails"] as IList : null;
        string last = null;
        if (list != null)
        {
            foreach (object o in list)
            {
                string u = Util.DictStr(o as Dictionary<string, object>, "url");
                if (!string.IsNullOrEmpty(u)) last = u;
            }
        }
        if (last != null && last.StartsWith("//")) last = "https:" + last;
        return last;
    }

    internal static int ParseLen(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        int total = 0;
        foreach (string part in s.Split(':'))
        {
            int v;
            if (!int.TryParse(part.Trim(), out v)) return 0;
            total = total * 60 + v;
        }
        return total;
    }

    private static void WalkDict(object node, Action<string, Dictionary<string, object>> visit)
    {
        Dictionary<string, object> d = node as Dictionary<string, object>;
        if (d != null)
        {
            foreach (KeyValuePair<string, object> kv in d)
            {
                Dictionary<string, object> child = kv.Value as Dictionary<string, object>;
                if (child != null) visit(kv.Key, child);
                WalkDict(kv.Value, visit);
            }
            return;
        }
        IEnumerable list = node as IEnumerable;
        if (list != null && !(node is string))
        {
            foreach (object o in list) WalkDict(o, visit);
        }
    }
}
