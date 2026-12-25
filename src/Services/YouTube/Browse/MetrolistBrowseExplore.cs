using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

static partial class MetrolistBrowse
{
    // 1:1 port of YouTube.moodAndGenres() -> browse("FEmusic_moods_and_genres") from MoodAndGenres.kt
    public static void FetchMoodsAndGenres(Action<List<MoodAndGenreItem>> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<MoodAndGenreItem> list = new List<MoodAndGenreItem>();
            try
            {
                string body = "{\"context\":" + ContextJson() + ",\"browseId\":\"FEmusic_moods_and_genres\"}";
                string resp = MusicPost("browse", body);
                object root = Util.NewJson().DeserializeObject(resp);
                HashSet<string> seen = new HashSet<string>();
                WalkDict(root, delegate(string key, Dictionary<string, object> n)
                {
                    if (key == "musicNavigationButtonRenderer")
                    {
                        string title = Util.YtText(n, "buttonText");
                        Dictionary<string, object> solid = Util.DictObj(n, "solid");
                        long stripeRaw = 0xFFED5564;
                        if (solid != null && solid.ContainsKey("leftStripeColor"))
                        {
                            try { stripeRaw = Convert.ToInt64(solid["leftStripeColor"]); } catch { }
                        }
                        Dictionary<string, object> be = Util.DictObj(Util.DictObj(n, "clickCommand"), "browseEndpoint");
                        string bid = Util.DictStr(be, "browseId");
                        string prm = Util.DictStr(be, "params");
                        if (!string.IsNullOrEmpty(title) && seen.Add(title))
                        {
                            Color col = Color.FromArgb(255,
                                (int)((stripeRaw >> 16) & 0xFF),
                                (int)((stripeRaw >> 8) & 0xFF),
                                (int)(stripeRaw & 0xFF));
                            list.Add(new MoodAndGenreItem
                            {
                                Title = title,
                                StripeColor = col,
                                BrowseId = bid ?? "",
                                Params = prm ?? ""
                            });
                        }
                    }
                });
            }
            catch { }

            if (list.Count == 0)
            {
                Color[] palette = new Color[]
                {
                    Color.FromArgb(0xED, 0x55, 0x64), Color.FromArgb(0xFF, 0xCE, 0x54),
                    Color.FromArgb(0x48, 0xCF, 0xAD), Color.FromArgb(0x5D, 0x9C, 0xEC),
                    Color.FromArgb(0xAC, 0x92, 0xEC), Color.FromArgb(0xEC, 0x87, 0xC0),
                    Color.FromArgb(0xA0, 0xD4, 0x68), Color.FromArgb(0xFC, 0x6E, 0x51),
                    Color.FromArgb(0x4F, 0xC1, 0xE9), Color.FromArgb(0xB3, 0x9D, 0xDB)
                };
                string[] fallbacks = new string[]
                {
                    "Chill", "Commute", "Energy Boosters", "Feel Good", "Focus",
                    "Party", "Romance", "Sleep", "Workout", "Pop", "Hip-Hop",
                    "Rock", "R&B & Soul", "Indie & Alternative", "Dance & Electronic", "J-Pop", "K-Pop"
                };
                for (int i = 0; i < fallbacks.Length; i++)
                {
                    list.Add(new MoodAndGenreItem
                    {
                        Title = fallbacks[i],
                        StripeColor = palette[i % palette.Length],
                        BrowseId = "",
                        Params = ""
                    });
                }
            }

            if (done != null) done(list);
        });
    }

    // Synchronous helper for background threads: YouTube.next(videoId)?.relatedEndpoint -> YouTube.related(endpoint)
    public static void FetchSongRelated(string videoId, List<OnlineItem> outSongs, List<DiscographyItem> outPlaylists)
    {
        if (string.IsNullOrEmpty(videoId)) return;
        try
        {
            JavaScriptSerializer j = Util.NewJson();
            string nextBody = "{\"context\":" + ContextJson() + ",\"videoId\":" + j.Serialize(videoId) + ",\"isAudioOnly\":true}";
            string nextResp = MusicPost("next", nextBody);
            object nextRoot = j.DeserializeObject(nextResp);

            string relBrowseId = "";
            string relParams = "";
            WalkDict(nextRoot, delegate(string key, Dictionary<string, object> n)
            {
                if (!string.IsNullOrEmpty(relBrowseId)) return;
                if (key == "tabRenderer")
                {
                    string tabTitle = Util.YtText(n, "title") ?? "";
                    Dictionary<string, object> be = Util.DictObj(Util.DictObj(n, "endpoint"), "browseEndpoint");
                    string bid = Util.DictStr(be, "browseId");
                    if (!string.IsNullOrEmpty(bid) &&
                        (bid.StartsWith("MPTRt", StringComparison.OrdinalIgnoreCase) ||
                         bid.IndexOf("related", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         string.Equals(tabTitle, "Related", StringComparison.OrdinalIgnoreCase)))
                    {
                        relBrowseId = bid;
                        relParams = Util.DictStr(be, "params");
                    }
                }
            });

            if (string.IsNullOrEmpty(relBrowseId)) return;
            string pPart = string.IsNullOrEmpty(relParams) ? "" : (",\"params\":" + j.Serialize(relParams));
            string relBody = "{\"context\":" + ContextJson() + ",\"browseId\":" + j.Serialize(relBrowseId) + pPart + "}";
            string relResp = MusicPost("browse", relBody);
            object relRoot = j.DeserializeObject(relResp);

            HashSet<string> seenSongs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenLists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            WalkDict(relRoot, delegate(string key, Dictionary<string, object> n)
            {
                if (key == "musicResponsiveListItemRenderer" && outSongs != null)
                {
                    OnlineItem it = ParseResponsiveSong(n);
                    if (it != null && !string.IsNullOrEmpty(it.Id) && !string.Equals(it.Id, videoId, StringComparison.OrdinalIgnoreCase) && seenSongs.Add(it.Id))
                        outSongs.Add(it);
                }
                else if (key == "musicTwoRowItemRenderer" && outPlaylists != null)
                {
                    string tTitle = Util.YtText(n, "title");
                    string tSub = Util.YtText(n, "subtitle") ?? "";
                    Dictionary<string, object> nav = Util.DictObj(n, "navigationEndpoint");
                    Dictionary<string, object> be = Util.DictObj(nav, "browseEndpoint");
                    Dictionary<string, object> we = Util.DictObj(nav, "watchEndpoint");
                    string bid = Util.DictStr(be, "browseId");
                    string pid = Util.DictStr(we, "playlistId");
                    if (string.IsNullOrEmpty(bid) && !string.IsNullOrEmpty(pid))
                        bid = pid.StartsWith("VL") ? pid : ("VL" + pid);

                    if (!string.IsNullOrEmpty(tTitle) && !string.IsNullOrEmpty(bid))
                    {
                        bool isPlaylist = bid.StartsWith("VL", StringComparison.OrdinalIgnoreCase) ||
                                          bid.StartsWith("PL", StringComparison.OrdinalIgnoreCase);
                        string rawId = bid.StartsWith("VL", StringComparison.OrdinalIgnoreCase) ? bid.Substring(2) : bid;
                        bool isRadioOrAlbum = rawId.StartsWith("RD", StringComparison.OrdinalIgnoreCase) ||
                                              rawId.StartsWith("OLAK", StringComparison.OrdinalIgnoreCase) ||
                                              bid.StartsWith("MPRE", StringComparison.OrdinalIgnoreCase);
                        bool isOfficial = string.Equals(tSub, "YouTube Music", StringComparison.OrdinalIgnoreCase) ||
                                          string.Equals(tSub, "YouTube", StringComparison.OrdinalIgnoreCase) ||
                                          string.Equals(tSub, "Playlist", StringComparison.OrdinalIgnoreCase);
                        if (isPlaylist && !isRadioOrAlbum && !isOfficial && seenLists.Add(bid))
                        {
                            string thumb = BestThumb(Util.DictObj(Util.DictObj(n, "thumbnailRenderer"), "musicThumbnailRenderer"));
                            outPlaylists.Add(new DiscographyItem
                            {
                                Title = tTitle,
                                Artist = string.IsNullOrEmpty(tSub) ? "Community playlist" : tSub,
                                Type = "Featured",
                                BrowseId = bid.StartsWith("VL", StringComparison.OrdinalIgnoreCase) ? bid : ("VL" + bid),
                                ThumbUrl = thumb ?? ""
                            });
                        }
                    }
                }
            });
        }
        catch { }
    }

    static List<OnlineItem> ParseRadioNextResponse(object root)
    {
        List<OnlineItem> list = new List<OnlineItem>();
        HashSet<string> seen = new HashSet<string>();
        WalkDict(root, delegate(string key, Dictionary<string, object> n)
        {
            if (key == "playlistPanelVideoRenderer")
            {
                string vid = Util.DictStr(n, "videoId");
                string title = Util.YtText(n, "title");
                string artist, rCh, rAlb;
                int rDur, rYr;
                ExtractArtistAndDurFromRuns(Util.DictObj(n, "shortBylineText") ?? Util.DictObj(n, "longBylineText"), out artist, out rCh, out rAlb, out rDur, out rYr);
                if (string.IsNullOrEmpty(artist))
                    artist = Track.CleanArtist(Util.YtText(n, "shortBylineText") ?? Util.YtText(n, "longBylineText") ?? "");
                if (string.IsNullOrEmpty(artist)) artist = "YouTube Music";
                string lenTxt = Util.YtText(n, "lengthText");
                if (!string.IsNullOrEmpty(vid) && vid.Length == 11 && !string.IsNullOrEmpty(title) && seen.Add(vid))
                {
                    OnlineItem it = new OnlineItem();
                    it.Id = vid;
                    it.Title = title;
                    it.Uploader = artist;
                    it.ChannelId = rCh ?? "";
                    it.Album = rAlb ?? "";
                    it.Dur = rDur > 0 ? rDur : ParseLen(lenTxt);
                    it.Year = rYr;
                    list.Add(it);
                }
            }
        });
        return list;
    }

    static List<RadioChip> ParseRadioChips(object root)
    {
        List<RadioChip> chips = new List<RadioChip>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        WalkDict(root, delegate(string key, Dictionary<string, object> n)
        {
            if (key != "chipCloudChipRenderer") return;
            Dictionary<string, object> ne = Util.DictObj(n, "navigationEndpoint");
            Dictionary<string, object> quc = Util.DictObj(ne, "queueUpdateCommand");
            Dictionary<string, object> fcc = Util.DictObj(quc, "fetchContentsCommand");
            Dictionary<string, object> we = Util.DictObj(fcc, "watchEndpoint");
            if (we == null) return;
            string title = Util.YtText(n, "text");
            if (string.IsNullOrEmpty(title) || !seen.Add(title)) return;
            string plId = Util.DictStr(we, "playlistId");
            string prm = Util.DictStr(we, "params");
            bool sel = n.ContainsKey("isSelected") && n["isSelected"] is bool && (bool)n["isSelected"];
            chips.Add(new RadioChip
            {
                Title = title,
                PlaylistId = plId ?? "",
                Params = prm ?? "",
                Selected = sel
            });
        });
        return chips;
    }

    // Fetch Radio / Automix queue + filter chips for a videoId (1:1 with YouTube.next / RDAMVM)
    public static void FetchRadioQueueWithChips(string videoId, string playlistId, string chipParams, Action<List<OnlineItem>, List<RadioChip>> done)
    {
        if (string.IsNullOrEmpty(videoId))
        {
            if (done != null) done(new List<OnlineItem>(), new List<RadioChip>());
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<OnlineItem> list = new List<OnlineItem>();
            List<RadioChip> chips = new List<RadioChip>();
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                string effPl = !string.IsNullOrEmpty(playlistId) ? playlistId : ("RDAMVM" + videoId);
                StringBuilder sb = new StringBuilder();
                sb.Append("{\"context\":").Append(ContextJson());
                sb.Append(",\"videoId\":").Append(j.Serialize(videoId));
                sb.Append(",\"playlistId\":").Append(j.Serialize(effPl));
                if (!string.IsNullOrEmpty(chipParams))
                    sb.Append(",\"params\":").Append(j.Serialize(chipParams));
                sb.Append(",\"isAudioOnly\":true,\"enablePersistentPlaylistPanel\":true,\"tunerSettingValue\":\"AUTOMIX_SETTING_NORMAL\"}");
                string resp = MusicPost("next", sb.ToString());
                object root = j.DeserializeObject(resp);
                list = ParseRadioNextResponse(root);
                chips = ParseRadioChips(root);
            }
            catch { }
            if (done != null) done(list, chips);
        });
    }

    public static void FetchRadioQueue(string videoId, Action<List<OnlineItem>> done)
    {
        FetchRadioQueueWithChips(videoId, null, null, delegate(List<OnlineItem> items, List<RadioChip> unused)
        {
            if (done != null) done(items);
        });
    }

    public static void FetchArtistRadioQueue(string playlistId, string videoId, Action<List<OnlineItem>> done)
    {
        if (string.IsNullOrEmpty(playlistId) && string.IsNullOrEmpty(videoId))
        {
            if (done != null) done(new List<OnlineItem>());
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<OnlineItem> list = new List<OnlineItem>();
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                StringBuilder sb = new StringBuilder();
                sb.Append("{\"context\":").Append(ContextJson());
                if (!string.IsNullOrEmpty(videoId)) sb.Append(",\"videoId\":").Append(j.Serialize(videoId));
                if (!string.IsNullOrEmpty(playlistId)) sb.Append(",\"playlistId\":").Append(j.Serialize(playlistId));
                sb.Append(",\"isAudioOnly\":true}");
                string resp = MusicPost("next", sb.ToString());
                list = ParseRadioNextResponse(j.DeserializeObject(resp));
            }
            catch { }
            if (done != null) done(list);
        });
    }

    // Fetch YouTube Music Charts & New Releases (FEmusic_charts + FEmusic_explore + FEmusic_new_releases_albums)
    public static void FetchExploreAndCharts(Action<List<OnlineItem>, List<DiscographyItem>> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<OnlineItem> chartSongs = new List<OnlineItem>();
            List<DiscographyItem> chartPls = new List<DiscographyItem>();
            List<DiscographyItem> newAlbums = new List<DiscographyItem>();
            HashSet<string> seen = new HashSet<string>();
            try
            {
                string body = "{\"context\":" + ContextJson() + ",\"browseId\":\"FEmusic_charts\",\"params\":\"ggMGCgQIgAQ%3D\"}";
                string resp = MusicPost("browse", body);
                object root = Util.NewJson().DeserializeObject(resp);
                HashSet<string> seenPl = new HashSet<string>();
                WalkDict(root, delegate(string key, Dictionary<string, object> n)
                {
                    if (key == "musicResponsiveListItemRenderer")
                    {
                        OnlineItem it = ParseResponsiveSong(n);
                        if (it != null && seen.Add(it.Id)) chartSongs.Add(it);
                    }
                    else if (key == "musicTwoRowItemRenderer")
                    {
                        string title = Util.YtText(n, "title");
                        string sub = Util.YtText(n, "subtitle") ?? "";
                        Dictionary<string, object> be = Util.DictObj(Util.DictObj(n, "navigationEndpoint"), "browseEndpoint");
                        string bid = Util.DictStr(be, "browseId");
                        string thumb = BestThumb(Util.DictObj(Util.DictObj(n, "thumbnailRenderer"), "musicThumbnailRenderer"));
                        if (!string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(bid) &&
                            (bid.StartsWith("VL", StringComparison.OrdinalIgnoreCase) || bid.StartsWith("PL", StringComparison.OrdinalIgnoreCase)) &&
                            seenPl.Add(bid))
                        {
                            chartPls.Add(new DiscographyItem
                            {
                                Title = title,
                                Artist = string.IsNullOrEmpty(sub) ? "YouTube Music Charts" : sub,
                                Type = "Playlist",
                                BrowseId = bid.StartsWith("VL", StringComparison.OrdinalIgnoreCase) ? bid : ("VL" + bid),
                                ThumbUrl = thumb
                            });
                        }
                    }
                });

                // Country charts return chart playlist cards (e.g. Trending 20 Indonesia); browse the top chart playlist for localized trending tracks
                if (chartSongs.Count < 5 && chartPls.Count > 0)
                {
                    string plBid = chartPls[0].BrowseId;
                    string plBody = "{\"context\":" + ContextJson() + ",\"browseId\":" + Util.NewJson().Serialize(plBid) + "}";
                    string plResp = MusicPost("browse", plBody);
                    object plRoot = Util.NewJson().DeserializeObject(plResp);
                    WalkDict(plRoot, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "musicResponsiveListItemRenderer")
                        {
                            OnlineItem it = ParseResponsiveSong(n);
                            if (it != null && seen.Add(it.Id)) chartSongs.Add(it);
                        }
                    });
                }
            }
            catch { }

            if (chartPls.Count > 0)
                ChartPlaylists = chartPls;

            // Fallback to FEmusic_explore Trending section for the user's country
            if (chartSongs.Count < 5)
            {
                try
                {
                    string exBody = "{\"context\":" + ContextJson() + ",\"browseId\":\"FEmusic_explore\"}";
                    string exResp = MusicPost("browse", exBody);
                    object exRoot = Util.NewJson().DeserializeObject(exResp);
                    WalkDict(exRoot, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "musicResponsiveListItemRenderer")
                        {
                            OnlineItem it = ParseResponsiveSong(n);
                            if (it != null && seen.Add(it.Id)) chartSongs.Add(it);
                        }
                    });
                }
                catch { }
            }

            if (chartSongs.Count < 5)
            {
                try
                {
                    List<ChannelItem> dummy = new List<ChannelItem>();
                    string tok;
                    Innertube.MusicSearch("Trending Music " + UserCountryCode(), chartSongs, dummy, out tok);
                }
                catch { }
            }

            try
            {
                string body = "{\"context\":" + ContextJson() + ",\"browseId\":\"FEmusic_new_releases_albums\"}";
                string resp = MusicPost("browse", body);
                object root = Util.NewJson().DeserializeObject(resp);
                HashSet<string> seenAlb = new HashSet<string>();
                WalkDict(root, delegate(string key, Dictionary<string, object> n)
                {
                    if (key == "musicTwoRowItemRenderer")
                    {
                        string title = Util.YtText(n, "title");
                        string sub = Util.YtText(n, "subtitle") ?? "";
                        Dictionary<string, object> be = Util.DictObj(Util.DictObj(n, "navigationEndpoint"), "browseEndpoint");
                        string bid = Util.DictStr(be, "browseId");
                        string thumb = BestThumb(Util.DictObj(Util.DictObj(n, "thumbnailRenderer"), "musicThumbnailRenderer"));
                        if (!string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(bid) && seenAlb.Add(bid))
                        {
                            newAlbums.Add(new DiscographyItem
                            {
                                Title = title,
                                Artist = sub,
                                Type = "Album",
                                BrowseId = bid,
                                ThumbUrl = thumb
                            });
                        }
                    }
                });
            }
            catch { }

            if (done != null) done(chartSongs, newAlbums);
        });
    }

    // Fetch tracks inside an Album (MPREb_...) or Playlist (VL...)
    public static void FetchAlbumTracks(string browseId, string albumTitle, string artistName, Action<List<OnlineItem>> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<OnlineItem> tracks = new List<OnlineItem>();
            string resolvedTitle = albumTitle ?? "";
            string resolvedArtist = Track.CleanArtist(artistName);
            string resolvedChannelId = "";
            int resolvedYear = 0;
            try
            {
                if (!string.IsNullOrEmpty(browseId))
                {
                    string body = "{\"context\":" + ContextJson() + ",\"browseId\":\"" + browseId + "\"}";
                    string resp = MusicPost("browse", body);
                    object root = Util.NewJson().DeserializeObject(resp);
                    HashSet<string> seen = new HashSet<string>();
                    WalkDict(root, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "musicResponsiveHeaderRenderer" || key == "musicDetailHeaderRenderer")
                        {
                            TryExtractHeaderMeta(n, ref resolvedTitle, ref resolvedArtist, ref resolvedChannelId, ref resolvedYear);
                        }
                        else if (key == "musicResponsiveListItemRenderer")
                        {
                            OnlineItem it = ParseResponsiveSong(n);
                            if (it != null && seen.Add(it.Id))
                            {
                                if (string.IsNullOrEmpty(Track.CleanArtist(it.Uploader)) && !string.IsNullOrEmpty(resolvedArtist))
                                    it.Uploader = resolvedArtist;
                                if (string.IsNullOrEmpty(it.ChannelId) && !string.IsNullOrEmpty(resolvedChannelId))
                                    it.ChannelId = resolvedChannelId;
                                it.Album = albumTitle;
                                tracks.Add(it);
                            }
                        }
                    });
                    for (int ti = 0; ti < tracks.Count; ti++)
                    {
                        OnlineItem it = tracks[ti];
                        if (string.IsNullOrEmpty(Track.CleanArtist(it.Uploader)) && !string.IsNullOrEmpty(resolvedArtist))
                            it.Uploader = resolvedArtist;
                        if (string.IsNullOrEmpty(it.ChannelId) && !string.IsNullOrEmpty(resolvedChannelId))
                            it.ChannelId = resolvedChannelId;
                    }
                }
            }
            catch { }

            if (tracks.Count == 0 && !string.IsNullOrEmpty(albumTitle))
            {
                try
                {
                    List<ChannelItem> dummy = new List<ChannelItem>();
                    string tok;
                    Innertube.MusicSearch((resolvedArtist + " " + albumTitle).Trim(), tracks, dummy, out tok);
                }
                catch { }
            }

            if (done != null) done(tracks);
        });
    }
}
