using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

// ===============================================================
//  Metrolist YouTube Music InnerTube Browse & Radio Queue Service
//  (1:1 port of YouTube.kt: FEmusic_home, FEmusic_explore,
//   FEmusic_moods_and_genres, FEmusic_charts, MPREb_ Album browse,
//   and RDAMVM Radio/Automix next endpoint)
// ===============================================================
class HomeChip
{
    public string Title;
    public string Params;
}

class HomeSectionData
{
    public string Title;
    public string Label;
    public string BrowseId = "";
    public List<OnlineItem> Songs = new List<OnlineItem>();
    public List<DiscographyItem> Cards = new List<DiscographyItem>();
}

class MoodAndGenreItem
{
    public string Title;
    public Color StripeColor;
    public string BrowseId;
    public string Params;
}

// 1:1 port of YTItem in SearchSummaryPage.kt & SearchPage.kt
// Kind: 0 = Song, 1 = Video, 2 = Album, 3 = Artist, 4 = Playlist
class SearchYTItem
{
    public int Kind;
    public string Id = "";
    public string BrowseId = "";
    public string PlaylistId = "";
    public string Title = "";
    public string Artist = "";
    public string ChannelId = "";
    public string Album = "";
    public string Subtitle = "";
    public string ThumbUrl = "";
    public int Dur = 0;
    public int Year = 0;
    public bool Explicit = false;
}

class SearchSummarySection
{
    public string Title = "";
    public List<SearchYTItem> Items = new List<SearchYTItem>();
}

static class MetrolistBrowse
{
    private const string MusicVer = "1.20250310.01.00";
    private const string MusicUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0";

    public static readonly string[] MoodChips = new string[]
    {
        "Energize", "Workout", "Relax", "Feel good", "Focus", "Party", "Romance", "Sleep", "Commute", "Sad"
    };

    // 1:1 port of YouTube.SearchFilter from YouTube.kt lines 3211-3225 & OnlineSearchResult.kt lines 456-475
    public static readonly string[] SearchFilterLabels = new string[]
    {
        "All", "Songs", "Videos", "Albums", "Artists", "Community playlists", "Featured playlists"
    };

    public static readonly string[] SearchFilterParams = new string[]
    {
        "",
        "EgWKAQIIAWoKEAkQBRAKEAMQBA%3D%3D",
        "EgWKAQIQAWoKEAkQChAFEAMQBA%3D%3D",
        "EgWKAQIYAWoKEAkQChAFEAMQBA%3D%3D",
        "EgWKAQIgAWoKEAkQChAFEAMQBA%3D%3D",
        "EgeKAQQoAEABagoQAxAEEAoQCRAF",
        "EgeKAQQoADgBagwQDhAKEAMQBRAJEAQ%3D"
    };

    private static JavaScriptSerializer Js()
    {
        JavaScriptSerializer js = new JavaScriptSerializer();
        js.MaxJsonLength = int.MaxValue;
        js.RecursionLimit = 200;
        return js;
    }

    private static string MusicPost(string endpoint, string json)
    {
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create("https://music.youtube.com/youtubei/v1/" + endpoint + "?prettyPrint=false");
        rq.Method = "POST";
        rq.ContentType = "application/json";
        rq.UserAgent = MusicUa;
        rq.Timeout = 7000;
        rq.ReadWriteTimeout = 7000;
        rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        rq.Headers["X-Goog-Api-Format-Version"] = "1";
        rq.Headers["X-YouTube-Client-Name"] = "67";
        rq.Headers["X-YouTube-Client-Version"] = MusicVer;
        rq.Headers["Origin"] = "https://music.youtube.com";
        rq.Headers["X-Origin"] = "https://music.youtube.com";
        rq.Referer = "https://music.youtube.com/";
        BrowserSessionService.ApplyAuthHeaders(rq, "https://music.youtube.com");
        byte[] body = Encoding.UTF8.GetBytes(json);
        rq.ContentLength = body.Length;
        using (Stream st = rq.GetRequestStream()) st.Write(body, 0, body.Length);
        using (WebResponse rs = rq.GetResponse())
        using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
            return sr.ReadToEnd();
    }

    private static string _cachedCountryCode = null;
    public static List<DiscographyItem> ChartPlaylists = new List<DiscographyItem>();

    public static string UserCountryCode()
    {
        if (!string.IsNullOrEmpty(_cachedCountryCode)) return _cachedCountryCode;
        string code = null;
        try
        {
            using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Control Panel\International\Geo"))
            {
                if (rk != null)
                {
                    string geo = (rk.GetValue("Name") as string ?? "").Trim().ToUpperInvariant();
                    if (geo.Length == 2 && geo[0] >= 'A' && geo[0] <= 'Z' && geo[1] >= 'A' && geo[1] <= 'Z')
                        code = geo;
                }
            }
        }
        catch { }
        if (string.IsNullOrEmpty(code))
        {
            try
            {
                string reg = (RegionInfo.CurrentRegion.TwoLetterISORegionName ?? "").Trim().ToUpperInvariant();
                if (reg.Length == 2 && reg[0] >= 'A' && reg[0] <= 'Z' && reg[1] >= 'A' && reg[1] <= 'Z')
                    code = reg;
            }
            catch { }
        }
        _cachedCountryCode = string.IsNullOrEmpty(code) ? "US" : code;
        return _cachedCountryCode;
    }

    private static string ContextJson()
    {
        return "{\"client\":{\"clientName\":\"WEB_REMIX\",\"clientVersion\":\"" + MusicVer + "\",\"hl\":\"en\",\"gl\":\"" + UserCountryCode() + "\"}" + BrowserSessionService.ContextUserField() + "}";
    }

    // 1:1 port of YouTube.home(params) -> browse("FEmusic_home") from YouTube.kt & HomePage.kt
    public static void FetchHome(string chipParams, Action<List<HomeChip>, List<HomeSectionData>> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<HomeChip> chips = new List<HomeChip>();
            List<HomeSectionData> sections = new List<HomeSectionData>();
            HashSet<string> seenChipTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenSecTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string paramPart = string.IsNullOrEmpty(chipParams) ? "" : (",\"params\":\"" + chipParams + "\"");
                string body = "{\"context\":" + ContextJson() + ",\"browseId\":\"FEmusic_home\"" + paramPart + "}";
                string resp = MusicPost("browse", body);
                object root = Js().DeserializeObject(resp);
                string nextCont;
                ParseHomeRoot(root, chips, sections, seenChipTitles, seenSecTitles, out nextCont);

                // When authenticated with a browser Google account, also walk initial continuations
                // so personalized shelves (Listen again, Quick picks, Mixed for you, etc.) load completely
                int maxCont = BrowserSessionService.IsAuthenticated ? 3 : 1;
                for (int c = 0; c < maxCont && !string.IsNullOrEmpty(nextCont); c++)
                {
                    string cBody = "{\"context\":" + ContextJson() + ",\"continuation\":" + Js().Serialize(nextCont) + "}";
                    string cResp = MusicPost("browse", cBody);
                    object cRoot = Js().DeserializeObject(cResp);
                    ParseHomeRoot(cRoot, chips, sections, seenChipTitles, seenSecTitles, out nextCont);
                }
            }
            catch { }

            if (done != null) done(chips, sections);
        });
    }

    private static void ParseHomeRoot(object root, List<HomeChip> chips, List<HomeSectionData> sections,
        HashSet<string> seenChipTitles, HashSet<string> seenSecTitles, out string nextContToken)
    {
        string cont = null;
        WalkDict(root, delegate(string key, Dictionary<string, object> n)
        {
            if (key == "nextContinuationData")
            {
                string tk = Str(n, "continuation");
                if (!string.IsNullOrEmpty(tk) && string.IsNullOrEmpty(cont)) cont = tk;
            }
            else if (key == "continuationCommand")
            {
                string tk = Str(n, "token");
                if (!string.IsNullOrEmpty(tk) && string.IsNullOrEmpty(cont)) cont = tk;
            }
            else if (key == "chipCloudChipRenderer")
            {
                string title = TextOf(n, "text");
                Dictionary<string, object> be = Obj(Obj(n, "navigationEndpoint"), "browseEndpoint");
                string prm = Str(be, "params");
                if (!string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(prm) && seenChipTitles.Add(title))
                {
                    chips.Add(new HomeChip { Title = title, Params = prm });
                }
            }
            else if (key == "musicCarouselShelfRenderer")
            {
                Dictionary<string, object> hdr = Obj(Obj(n, "header"), "musicCarouselShelfBasicHeaderRenderer");
                string secTitle = TextOf(hdr, "title");
                string secLabel = TextOf(hdr, "strapline") ?? "";
                if (string.IsNullOrEmpty(secTitle) || !seenSecTitles.Add(secTitle)) return;

                HomeSectionData sec = new HomeSectionData
                {
                    Title = secTitle,
                    Label = secLabel
                };

                IList contents = n.ContainsKey("contents") ? n["contents"] as IList : null;
                if (contents != null)
                {
                    HashSet<string> seenIds = new HashSet<string>();
                    foreach (object itemObj in contents)
                    {
                        Dictionary<string, object> itemDict = itemObj as Dictionary<string, object>;
                        if (itemDict == null) continue;

                        Dictionary<string, object> respItem = Obj(itemDict, "musicResponsiveListItemRenderer");
                        if (respItem != null)
                        {
                            OnlineItem song = ParseResponsiveSong(respItem);
                            if (song != null && seenIds.Add(song.Id))
                                sec.Songs.Add(song);
                        }

                        Dictionary<string, object> twoRow = Obj(itemDict, "musicTwoRowItemRenderer");
                        if (twoRow != null)
                        {
                            string tTitle = TextOf(twoRow, "title");
                            string tSub = TextOf(twoRow, "subtitle") ?? "";
                            Dictionary<string, object> nav = Obj(twoRow, "navigationEndpoint");
                            Dictionary<string, object> we = Obj(nav, "watchEndpoint");
                            Dictionary<string, object> be = Obj(nav, "browseEndpoint");
                            string vid = Str(we, "videoId");
                            string bid = Str(be, "browseId");
                            if (string.IsNullOrEmpty(bid) && !string.IsNullOrEmpty(Str(we, "playlistId")))
                                bid = "VL" + Str(we, "playlistId");
                            string thumb = BestThumb(Obj(Obj(twoRow, "thumbnailRenderer"), "musicThumbnailRenderer"));

                            if (!string.IsNullOrEmpty(vid) && vid.Length == 11 && !string.IsNullOrEmpty(tTitle) && seenIds.Add(vid))
                            {
                                string hArtist, hChId, hAlb;
                                int hDur, hYr;
                                ExtractArtistAndDurFromRuns(Obj(twoRow, "subtitle"), out hArtist, out hChId, out hAlb, out hDur, out hYr);
                                if (string.IsNullOrEmpty(hArtist)) hArtist = Track.CleanArtist(tSub);
                                sec.Songs.Add(new OnlineItem
                                {
                                    Id = vid,
                                    Title = tTitle,
                                    Uploader = hArtist,
                                    ChannelId = hChId ?? "",
                                    Album = hAlb ?? "",
                                    Dur = hDur,
                                    Year = hYr
                                });
                            }
                            else if (!string.IsNullOrEmpty(tTitle) && (!string.IsNullOrEmpty(bid) || !string.IsNullOrEmpty(thumb)))
                            {
                                string keyId = !string.IsNullOrEmpty(bid) ? bid : tTitle;
                                if (seenIds.Add(keyId))
                                {
                                    string cSub = Track.CleanArtist(tSub);
                                    sec.Cards.Add(new DiscographyItem
                                    {
                                        Title = tTitle,
                                        Artist = string.IsNullOrEmpty(cSub) ? tSub : cSub,
                                        Type = "Playlist",
                                        BrowseId = bid ?? "",
                                        ThumbUrl = thumb
                                    });
                                }
                            }
                        }
                    }
                }

                if (sec.Songs.Count > 0 || sec.Cards.Count > 0)
                    sections.Add(sec);
            }
        });
        nextContToken = cont;
    }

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
                object root = Js().DeserializeObject(resp);
                HashSet<string> seen = new HashSet<string>();
                WalkDict(root, delegate(string key, Dictionary<string, object> n)
                {
                    if (key == "musicNavigationButtonRenderer")
                    {
                        string title = TextOf(n, "buttonText");
                        Dictionary<string, object> solid = Obj(n, "solid");
                        long stripeRaw = 0xFFED5564;
                        if (solid != null && solid.ContainsKey("leftStripeColor"))
                        {
                            try { stripeRaw = Convert.ToInt64(solid["leftStripeColor"]); } catch { }
                        }
                        Dictionary<string, object> be = Obj(Obj(n, "clickCommand"), "browseEndpoint");
                        string bid = Str(be, "browseId");
                        string prm = Str(be, "params");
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
            JavaScriptSerializer j = Js();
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
                    string tabTitle = TextOf(n, "title") ?? "";
                    Dictionary<string, object> be = Obj(Obj(n, "endpoint"), "browseEndpoint");
                    string bid = Str(be, "browseId");
                    if (!string.IsNullOrEmpty(bid) &&
                        (bid.StartsWith("MPTRt", StringComparison.OrdinalIgnoreCase) ||
                         bid.IndexOf("related", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         string.Equals(tabTitle, "Related", StringComparison.OrdinalIgnoreCase)))
                    {
                        relBrowseId = bid;
                        relParams = Str(be, "params");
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
                    string tTitle = TextOf(n, "title");
                    string tSub = TextOf(n, "subtitle") ?? "";
                    Dictionary<string, object> nav = Obj(n, "navigationEndpoint");
                    Dictionary<string, object> be = Obj(nav, "browseEndpoint");
                    Dictionary<string, object> we = Obj(nav, "watchEndpoint");
                    string bid = Str(be, "browseId");
                    string pid = Str(we, "playlistId");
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
                            string thumb = BestThumb(Obj(Obj(n, "thumbnailRenderer"), "musicThumbnailRenderer"));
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

    // Fetch Radio / Automix queue for a videoId (1:1 with YouTube.next / RDAMVM)
    public static void FetchRadioQueue(string videoId, Action<List<OnlineItem>> done)
    {
        if (string.IsNullOrEmpty(videoId)) { if (done != null) done(new List<OnlineItem>()); return; }
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<OnlineItem> list = new List<OnlineItem>();
            try
            {
                string body = "{\"context\":" + ContextJson() + ",\"videoId\":\"" + videoId + "\",\"playlistId\":\"RDAMVM" + videoId + "\",\"isAudioOnly\":true}";
                string resp = MusicPost("next", body);
                object root = Js().DeserializeObject(resp);
                HashSet<string> seen = new HashSet<string>();
                WalkDict(root, delegate(string key, Dictionary<string, object> n)
                {
                    if (key == "playlistPanelVideoRenderer")
                    {
                        string vid = Str(n, "videoId");
                        string title = TextOf(n, "title");
                        string artist, rCh, rAlb;
                        int rDur, rYr;
                        ExtractArtistAndDurFromRuns(Obj(n, "shortBylineText") ?? Obj(n, "longBylineText"), out artist, out rCh, out rAlb, out rDur, out rYr);
                        if (string.IsNullOrEmpty(artist))
                            artist = Track.CleanArtist(TextOf(n, "shortBylineText") ?? TextOf(n, "longBylineText") ?? "");
                        if (string.IsNullOrEmpty(artist)) artist = "YouTube Music";
                        string lenTxt = TextOf(n, "lengthText");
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
                object root = Js().DeserializeObject(resp);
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
                        string title = TextOf(n, "title");
                        string sub = TextOf(n, "subtitle") ?? "";
                        Dictionary<string, object> be = Obj(Obj(n, "navigationEndpoint"), "browseEndpoint");
                        string bid = Str(be, "browseId");
                        string thumb = BestThumb(Obj(Obj(n, "thumbnailRenderer"), "musicThumbnailRenderer"));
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
                    string plBody = "{\"context\":" + ContextJson() + ",\"browseId\":" + Js().Serialize(plBid) + "}";
                    string plResp = MusicPost("browse", plBody);
                    object plRoot = Js().DeserializeObject(plResp);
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
                    object exRoot = Js().DeserializeObject(exResp);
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
                object root = Js().DeserializeObject(resp);
                HashSet<string> seenAlb = new HashSet<string>();
                WalkDict(root, delegate(string key, Dictionary<string, object> n)
                {
                    if (key == "musicTwoRowItemRenderer")
                    {
                        string title = TextOf(n, "title");
                        string sub = TextOf(n, "subtitle") ?? "";
                        Dictionary<string, object> be = Obj(Obj(n, "navigationEndpoint"), "browseEndpoint");
                        string bid = Str(be, "browseId");
                        string thumb = BestThumb(Obj(Obj(n, "thumbnailRenderer"), "musicThumbnailRenderer"));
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
            try
            {
                if (!string.IsNullOrEmpty(browseId))
                {
                    string body = "{\"context\":" + ContextJson() + ",\"browseId\":\"" + browseId + "\"}";
                    string resp = MusicPost("browse", body);
                    object root = Js().DeserializeObject(resp);
                    HashSet<string> seen = new HashSet<string>();
                    WalkDict(root, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "musicResponsiveListItemRenderer")
                        {
                            OnlineItem it = ParseResponsiveSong(n);
                            if (it != null && seen.Add(it.Id))
                            {
                                if (string.IsNullOrEmpty(it.Uploader)) it.Uploader = artistName;
                                it.Album = albumTitle;
                                tracks.Add(it);
                            }
                        }
                    });
                }
            }
            catch { }

            if (tracks.Count == 0 && !string.IsNullOrEmpty(albumTitle))
            {
                try
                {
                    List<ChannelItem> dummy = new List<ChannelItem>();
                    string tok;
                    Innertube.MusicSearch((artistName + " " + albumTitle).Trim(), tracks, dummy, out tok);
                }
                catch { }
            }

            if (done != null) done(tracks);
        });
    }

    // 1:1 port of YouTube.searchSuggestions(WEB_REMIX, query) from YouTube.kt lines 137-163
    public static void FetchSearchSuggestions(string query, Action<List<string>, List<SearchYTItem>> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<string> queries = new List<string>();
            List<SearchYTItem> recommended = new List<SearchYTItem>();
            try
            {
                JavaScriptSerializer j = Js();
                string body = "{\"context\":" + ContextJson() + ",\"input\":" + j.Serialize(query ?? "") + "}";
                string resp = MusicPost("music/get_search_suggestions", body);
                Dictionary<string, object> root = j.DeserializeObject(resp) as Dictionary<string, object>;
                IList contents = root != null && root.ContainsKey("contents") ? root["contents"] as IList : null;
                if (contents != null)
                {
                    // Section 0: text query suggestions
                    if (contents.Count > 0)
                    {
                        Dictionary<string, object> sec0 = Obj(contents[0] as Dictionary<string, object>, "searchSuggestionsSectionRenderer");
                        IList c0 = sec0 != null && sec0.ContainsKey("contents") ? sec0["contents"] as IList : null;
                        if (c0 != null)
                        {
                            foreach (object itemObj in c0)
                            {
                                Dictionary<string, object> sr = Obj(itemObj as Dictionary<string, object>, "searchSuggestionRenderer");
                                string qTxt = TextOf(sr, "suggestion");
                                if (!string.IsNullOrEmpty(qTxt)) queries.Add(qTxt);
                            }
                        }
                    }
                    // Section 1: recommended direct YTItems (songs, artists, albums)
                    if (contents.Count > 1)
                    {
                        Dictionary<string, object> sec1 = Obj(contents[1] as Dictionary<string, object>, "searchSuggestionsSectionRenderer");
                        IList c1 = sec1 != null && sec1.ContainsKey("contents") ? sec1["contents"] as IList : null;
                        if (c1 != null)
                        {
                            foreach (object itemObj in c1)
                            {
                                Dictionary<string, object> mr = Obj(itemObj as Dictionary<string, object>, "musicResponsiveListItemRenderer");
                                SearchYTItem yt = ParseSearchResponsiveItem(mr, null, null);
                                if (yt != null) recommended.Add(yt);
                            }
                        }
                    }
                }
            }
            catch { }
            if (done != null) done(queries, recommended);
        });
    }

    // 1:1 port of YouTube.searchSummary(WEB_REMIX, query) from YouTube.kt lines 166-284
    public static void FetchSearchSummary(string query, Action<List<SearchSummarySection>, string> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<SearchSummarySection> sections = new List<SearchSummarySection>();
            string err = null;
            try
            {
                JavaScriptSerializer j = Js();
                string body = "{\"context\":" + ContextJson() + ",\"query\":" + j.Serialize(query ?? "") + "}";
                string resp = MusicPost("search", body);
                object root = j.DeserializeObject(resp);

                WalkDict(root, delegate(string key, Dictionary<string, object> n)
                {
                    if (key == "musicCardShelfRenderer")
                    {
                        string hdrTitle = TextOf(Obj(Obj(n, "header"), "musicCardShelfHeaderBasicRenderer"), "title") ?? "Top result";
                        SearchSummarySection sec = new SearchSummarySection { Title = hdrTitle };
                        SearchYTItem mainCard = ParseMusicCardShelf(n);
                        if (mainCard != null) sec.Items.Add(mainCard);

                        string fallbackArtist = (mainCard != null && mainCard.Kind == 3) ? mainCard.Title : null;
                        string fallbackChannelId = (mainCard != null && mainCard.Kind == 3) ? mainCard.ChannelId : null;

                        IList subContents = n.ContainsKey("contents") ? n["contents"] as IList : null;
                        if (subContents != null)
                        {
                            foreach (object co in subContents)
                            {
                                Dictionary<string, object> mr = Obj(co as Dictionary<string, object>, "musicResponsiveListItemRenderer");
                                SearchYTItem subItem = ParseSearchResponsiveItem(mr, fallbackArtist, fallbackChannelId);
                                if (subItem != null) sec.Items.Add(subItem);
                            }
                        }
                        if (sec.Items.Count > 0) sections.Add(sec);
                    }
                    else if (key == "musicShelfRenderer")
                    {
                        string secTitle = TextOf(n, "title") ?? "Results";
                        IList contents = n.ContainsKey("contents") ? n["contents"] as IList : null;
                        if (contents == null || contents.Count == 0) return;

                        SearchSummarySection sec = new SearchSummarySection { Title = secTitle };
                        foreach (object co in contents)
                        {
                            Dictionary<string, object> mr = Obj(co as Dictionary<string, object>, "musicResponsiveListItemRenderer");
                            SearchYTItem item = ParseSearchResponsiveItem(mr, null, null);
                            if (item != null) sec.Items.Add(item);
                        }
                        if (sec.Items.Count > 0) sections.Add(sec);
                    }
                });

                int songCount = 0;
                HashSet<string> haveSongs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (SearchSummarySection s in sections)
                {
                    foreach (SearchYTItem it in s.Items)
                    {
                        if ((it.Kind == 0 || it.Kind == 1) && !string.IsNullOrEmpty(it.Id))
                        {
                            songCount++;
                            haveSongs.Add(it.Id);
                        }
                    }
                }

                if (songCount < 5)
                {
                    try
                    {
                        string songBody = "{\"context\":" + ContextJson() + ",\"query\":" + j.Serialize(query ?? "") + ",\"params\":\"EgWKAQIIAWoKEAkQBRAKEAMQBA%3D%3D\"}";
                        string songResp = MusicPost("search", songBody);
                        object songRoot = j.DeserializeObject(songResp);
                        SearchSummarySection songSec = null;
                        foreach (SearchSummarySection s in sections)
                        {
                            if (string.Equals(s.Title, "Songs", StringComparison.OrdinalIgnoreCase)) { songSec = s; break; }
                        }
                        bool createdSongSec = false;
                        if (songSec == null)
                        {
                            songSec = new SearchSummarySection { Title = "Songs" };
                            createdSongSec = true;
                        }
                        WalkDict(songRoot, delegate(string key, Dictionary<string, object> n)
                        {
                            if (key == "musicResponsiveListItemRenderer")
                            {
                                SearchYTItem item = ParseSearchResponsiveItem(n, null, null);
                                if (item != null && !string.IsNullOrEmpty(item.Id) && haveSongs.Add(item.Id))
                                {
                                    item.Kind = 0;
                                    if (songSec.Items.Count < 15) songSec.Items.Add(item);
                                }
                            }
                        });
                        if (createdSongSec && songSec.Items.Count > 0)
                        {
                            if (sections.Count > 0) sections.Insert(1, songSec);
                            else sections.Add(songSec);
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex) { err = ex.Message; }
            if (done != null) done(sections, err);
        });
    }

    // 1:1 port of YouTube.search(WEB_REMIX, query, filter) from YouTube.kt lines 316-356
    public static void FetchSearchFiltered(string query, string filterParam, Action<List<SearchYTItem>, string> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<SearchYTItem> items = new List<SearchYTItem>();
            string err = null;
            try
            {
                JavaScriptSerializer j = Js();
                string paramPart = string.IsNullOrEmpty(filterParam) ? "" : (",\"params\":\"" + filterParam + "\"");
                string body = "{\"context\":" + ContextJson() + ",\"query\":" + j.Serialize(query ?? "") + paramPart + "}";
                string resp = MusicPost("search", body);
                object root = j.DeserializeObject(resp);

                HashSet<string> seen = new HashSet<string>();
                WalkDict(root, delegate(string key, Dictionary<string, object> n)
                {
                    if (key == "musicResponsiveListItemRenderer")
                    {
                        SearchYTItem item = ParseSearchResponsiveItem(n, null, null);
                        if (item != null)
                        {
                            string k = item.Kind + ":" + (string.IsNullOrEmpty(item.Id) ? item.BrowseId : item.Id);
                            if (seen.Add(k)) items.Add(item);
                        }
                    }
                });
            }
            catch (Exception ex) { err = ex.Message; }
            if (done != null) done(items, err);
        });
    }

    private static string ResolveMusicArtistBrowseId(string artistName, ArtistInfo info)
    {
        if (string.IsNullOrEmpty(artistName)) return "";
        JavaScriptSerializer j = Js();
        string foundId = "";
        string[] paramTries = new string[] { ",\"params\":\"EgWKAQIgAWoKEAkQChAFEAMQBA%3D%3D\"", "" };
        foreach (string prm in paramTries)
        {
            if (!string.IsNullOrEmpty(foundId)) break;
            try
            {
                string ab = "{\"context\":" + ContextJson() + ",\"query\":" + j.Serialize(artistName) + prm + "}";
                string aresp = MusicPost("search", ab);
                object aroot = j.DeserializeObject(aresp);
                WalkDict(aroot, delegate(string key, Dictionary<string, object> n)
                {
                    if (!string.IsNullOrEmpty(foundId)) return;
                    if (key == "musicCardShelfRenderer")
                    {
                        SearchYTItem card = ParseMusicCardShelf(n);
                        if (card != null && card.Kind == 3 && !string.IsNullOrEmpty(card.BrowseId) && card.BrowseId.StartsWith("UC"))
                        {
                            foundId = card.BrowseId;
                            if (info != null && string.IsNullOrEmpty(info.Avatar) && !string.IsNullOrEmpty(card.ThumbUrl))
                                info.Avatar = card.ThumbUrl;
                        }
                    }
                    else if (key == "musicResponsiveListItemRenderer")
                    {
                        SearchYTItem yt = ParseSearchResponsiveItem(n, null, null);
                        if (yt != null && yt.Kind == 3 && !string.IsNullOrEmpty(yt.BrowseId) && yt.BrowseId.StartsWith("UC"))
                        {
                            foundId = yt.BrowseId;
                            if (info != null && string.IsNullOrEmpty(info.Avatar) && !string.IsNullOrEmpty(yt.ThumbUrl))
                                info.Avatar = yt.ThumbUrl;
                            if (info != null && string.IsNullOrEmpty(info.Subs) && !string.IsNullOrEmpty(yt.Subtitle))
                                info.Subs = yt.Subtitle;
                        }
                    }
                });
            }
            catch { }
        }
        return foundId;
    }

    // 1:1 port of YouTube.artist(browseId) from YouTube.kt lines 622-816 & ArtistPage.kt
    public static void FetchArtistBrowse(string channelId, string artistName, ArtistInfo info, List<OnlineItem> outSongs)
    {
        try
        {
            JavaScriptSerializer j = Js();
            string browseId = channelId ?? "";

            // 1. If we don't have a UC... browseId yet, find it via WEB_REMIX Artist search
            if (string.IsNullOrEmpty(browseId) || !browseId.StartsWith("UC"))
            {
                browseId = ResolveMusicArtistBrowseId(artistName, info);
            }

            if (string.IsNullOrEmpty(browseId) || !browseId.StartsWith("UC")) return;

            string body = "{\"context\":" + ContextJson() + ",\"browseId\":" + j.Serialize(browseId) + "}";
            string resp = MusicPost("browse", body);
            Dictionary<string, object> root = j.DeserializeObject(resp) as Dictionary<string, object>;

            // If browseId was a regular YouTube creator channel (returns noindex/no contents on music.youtube.com), resolve the official YTM Artist channel!
            if ((root == null || !root.ContainsKey("contents")) && !string.IsNullOrEmpty(artistName))
            {
                string resolved = ResolveMusicArtistBrowseId(artistName, info);
                if (!string.IsNullOrEmpty(resolved) && resolved.StartsWith("UC") && !string.Equals(resolved, browseId, StringComparison.OrdinalIgnoreCase))
                {
                    browseId = resolved;
                    body = "{\"context\":" + ContextJson() + ",\"browseId\":" + j.Serialize(browseId) + "}";
                    resp = MusicPost("browse", body);
                    root = j.DeserializeObject(resp) as Dictionary<string, object>;
                }
            }

            if (root == null) return;
            info.Id = browseId;
            info.Verified = true;

            // 2. Parse header (musicImmersiveHeaderRenderer / musicVisualHeaderRenderer / musicHeaderRenderer)
            Dictionary<string, object> header = Obj(root, "header");
            Dictionary<string, object> imm = Obj(header, "musicImmersiveHeaderRenderer")
                                          ?? Obj(header, "musicVisualHeaderRenderer")
                                          ?? Obj(header, "musicHeaderRenderer");
            if (imm != null)
            {
                string hTitle = TextOf(imm, "title");
                if (!string.IsNullOrEmpty(hTitle)) info.Name = hTitle;

                Dictionary<string, object> mtr = Obj(Obj(imm, "thumbnail"), "musicThumbnailRenderer")
                                              ?? Obj(Obj(imm, "foregroundThumbnail"), "musicThumbnailRenderer");
                string hThumb = BestThumb(mtr);
                if (!string.IsNullOrEmpty(hThumb))
                {
                    hThumb = Regex.Replace(hThumb, @"=w\d+-h\d+", "=w1200-h1200");
                    hThumb = Regex.Replace(hThumb, @"=s\d+", "=s1200");
                    info.Avatar = hThumb;
                }

                string desc = TextOf(imm, "description");
                if (!string.IsNullOrEmpty(desc)) info.Bio = desc;

                string monthly = TextOf(imm, "monthlyListenerCount");
                if (!string.IsNullOrEmpty(monthly)) info.Audience = monthly;

                Dictionary<string, object> subBtn = Obj(Obj(imm, "subscriptionButton"), "subscribeButtonRenderer")
                                                 ?? Obj(Obj(imm, "subscriptionButton2"), "subscribeButtonRenderer");
                if (subBtn != null)
                {
                    string subTxt = TextOf(subBtn, "subscriberCountWithSubscribeText")
                                 ?? TextOf(subBtn, "longSubscriberCountText")
                                 ?? TextOf(subBtn, "shortSubscriberCountText")
                                 ?? TextOf(subBtn, "subscriberCountText");
                    if (!string.IsNullOrEmpty(subTxt))
                    {
                        if (subTxt.IndexOf("subscriber", StringComparison.OrdinalIgnoreCase) < 0)
                            subTxt = subTxt + " subscribers";
                        info.Subs = subTxt;
                    }
                }
            }

            // 3. Parse sectionListRenderer contents (Top songs shelf, Albums, Singles & EPs, Videos, Live performances, Featured on, Playlists by..., Fans might also like, Description)
            HashSet<string> seenSongs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (OnlineItem existing in outSongs) seenSongs.Add(existing.Id);
            HashSet<string> seenDisco = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DiscographyItem existing in info.Discography)
                seenDisco.Add((existing.Section ?? existing.Type ?? "") + ":" + (string.IsNullOrEmpty(existing.BrowseId) ? existing.Title : existing.BrowseId));

            string songsMoreBrowseId = null;
            string songsMoreParams = null;

            WalkDict(root, delegate(string key, Dictionary<string, object> n)
            {
                if (key == "musicDescriptionShelfRenderer")
                {
                    string d = TextOf(n, "description");
                    if (!string.IsNullOrEmpty(d) && d.Length > (info.Bio ?? "").Length)
                        info.Bio = d;
                }
                else if (key == "musicShelfRenderer")
                {
                    Dictionary<string, object> botBe = Obj(Obj(n, "bottomEndpoint"), "browseEndpoint");
                    if (botBe != null && string.IsNullOrEmpty(songsMoreBrowseId))
                    {
                        songsMoreBrowseId = Str(botBe, "browseId");
                        songsMoreParams = Str(botBe, "params");
                    }
                    IList contents = n.ContainsKey("contents") ? n["contents"] as IList : null;
                    if (contents == null) return;
                    foreach (object co in contents)
                    {
                        Dictionary<string, object> mr = Obj(co as Dictionary<string, object>, "musicResponsiveListItemRenderer");
                        SearchYTItem yt = ParseSearchResponsiveItem(mr, info.Name, browseId);
                        if (yt != null && (yt.Kind == 0 || yt.Kind == 1) && !string.IsNullOrEmpty(yt.Id) && seenSongs.Add(yt.Id))
                        {
                            outSongs.Add(new OnlineItem
                            {
                                Id = yt.Id,
                                Title = yt.Title,
                                Uploader = string.IsNullOrEmpty(yt.Artist) ? info.Name : yt.Artist,
                                ChannelId = string.IsNullOrEmpty(yt.ChannelId) ? browseId : yt.ChannelId,
                                Album = yt.Album ?? "",
                                Dur = yt.Dur,
                                Year = yt.Year
                            });
                        }
                    }
                }
                else if (key == "musicCarouselShelfRenderer")
                {
                    Dictionary<string, object> hdr = Obj(Obj(n, "header"), "musicCarouselShelfBasicHeaderRenderer");
                    string secTitle = (TextOf(hdr, "title") ?? "").Trim();
                    if (string.IsNullOrEmpty(secTitle)) return;

                    Dictionary<string, object> moreBe = Obj(Obj(Obj(Obj(hdr, "moreContentButton"), "buttonRenderer"), "navigationEndpoint"), "browseEndpoint")
                                                     ?? Obj(Obj(hdr, "title") != null && Obj(hdr, "title").ContainsKey("runs") && (Obj(hdr, "title")["runs"] as IList) != null && (Obj(hdr, "title")["runs"] as IList).Count > 0 ? Obj(((Obj(hdr, "title")["runs"] as IList)[0] as Dictionary<string, object>), "navigationEndpoint") : null, "browseEndpoint");
                    string secMoreBrowseId = Str(moreBe, "browseId") ?? "";
                    string secMoreParams = Str(moreBe, "params") ?? "";

                    IList contents = n.ContainsKey("contents") ? n["contents"] as IList : null;
                    if (contents == null) return;

                    foreach (object co in contents)
                    {
                        Dictionary<string, object> itemDict = co as Dictionary<string, object>;
                        if (itemDict == null) continue;

                        Dictionary<string, object> twoRow = Obj(itemDict, "musicTwoRowItemRenderer");
                        if (twoRow != null)
                        {
                            DiscographyItem di = ParseTwoRowCarouselItem(twoRow, secTitle, info.Name, secMoreBrowseId, secMoreParams);
                            if (di != null)
                            {
                                string dedupKey = (di.Section ?? di.Type) + ":" + (string.IsNullOrEmpty(di.BrowseId) ? di.Title : di.BrowseId);
                                if (seenDisco.Add(dedupKey))
                                    info.Discography.Add(di);
                            }
                        }
                    }
                }
            });

            if (!string.IsNullOrEmpty(songsMoreBrowseId))
            {
                info.SongsMoreBrowseId = songsMoreBrowseId;
                info.SongsMoreParams = songsMoreParams ?? "";
            }

            // 4. If the artist page had a "More songs" browseId (e.g. VL... top songs playlist) and we have <= 6 songs, fetch it!
            if (!string.IsNullOrEmpty(songsMoreBrowseId) && outSongs.Count <= 6)
            {
                try
                {
                    string prmPart = string.IsNullOrEmpty(songsMoreParams) ? "" : (",\"params\":" + j.Serialize(songsMoreParams));
                    string mb = "{\"context\":" + ContextJson() + ",\"browseId\":" + j.Serialize(songsMoreBrowseId) + prmPart + "}";
                    string mresp = MusicPost("browse", mb);
                    object mroot = j.DeserializeObject(mresp);
                    WalkDict(mroot, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "musicResponsiveListItemRenderer")
                        {
                            SearchYTItem yt = ParseSearchResponsiveItem(n, info.Name, browseId);
                            if (yt != null && (yt.Kind == 0 || yt.Kind == 1) && !string.IsNullOrEmpty(yt.Id) && seenSongs.Add(yt.Id))
                            {
                                outSongs.Add(new OnlineItem
                                {
                                    Id = yt.Id,
                                    Title = yt.Title,
                                    Uploader = string.IsNullOrEmpty(yt.Artist) ? info.Name : yt.Artist,
                                    ChannelId = string.IsNullOrEmpty(yt.ChannelId) ? browseId : yt.ChannelId,
                                    Album = yt.Album ?? "",
                                    Dur = yt.Dur,
                                    Year = yt.Year
                                });
                            }
                        }
                    });
                }
                catch { }
            }
        }
        catch { }
    }

    private static DiscographyItem ParseTwoRowCarouselItem(Dictionary<string, object> twoRow, string secTitle, string artistName, string secMoreBrowseId, string secMoreParams)
    {
        if (twoRow == null) return null;
        string tTitle = TextOf(twoRow, "title");
        if (string.IsNullOrEmpty(tTitle)) return null;
        string tSub = TextOf(twoRow, "subtitle") ?? "";
        Dictionary<string, object> nav = Obj(twoRow, "navigationEndpoint");
        Dictionary<string, object> we = Obj(nav, "watchEndpoint");
        Dictionary<string, object> be = Obj(nav, "browseEndpoint");
        string vid = Str(we, "videoId");
        string bid = Str(be, "browseId") ?? "";
        string pageType = Str(Obj(Obj(be, "browseEndpointContextSupportedConfigs"), "browseEndpointContextMusicConfig"), "pageType") ?? "";
        string aspectRatio = Str(twoRow, "aspectRatio") ?? "";

        Dictionary<string, object> playNav = Obj(Obj(Obj(Obj(twoRow, "thumbnailOverlay"), "musicItemThumbnailOverlayRenderer"), "content"), "musicPlayButtonRenderer");
        Dictionary<string, object> playEp = Obj(playNav, "playNavigationEndpoint");
        if (string.IsNullOrEmpty(vid))
            vid = Str(Obj(playEp, "watchEndpoint"), "videoId");
        string playPlistId = Str(Obj(playEp, "watchPlaylistEndpoint"), "playlistId")
                          ?? Str(Obj(playEp, "watchEndpoint"), "playlistId");
        if (string.IsNullOrEmpty(bid) && !string.IsNullOrEmpty(playPlistId))
            bid = playPlistId.StartsWith("VL") ? playPlistId : ("VL" + playPlistId);

        string thumb = BestThumb(Obj(Obj(twoRow, "thumbnailRenderer"), "musicThumbnailRenderer"));
        if (!string.IsNullOrEmpty(thumb))
        {
            if (aspectRatio.IndexOf("16_9", StringComparison.OrdinalIgnoreCase) < 0 && !thumb.Contains("ytimg.com/vi/"))
            {
                thumb = Regex.Replace(thumb, @"=w\d+-h\d+", "=w544-h544");
                thumb = Regex.Replace(thumb, @"=s\d+", "=s544");
            }
        }

        int year = 0;
        Match ym = Regex.Match(tSub, @"\b(19\d{2}|20\d{2})\b");
        if (ym.Success) int.TryParse(ym.Groups[1].Value, out year);

        bool isSinglesSection = secTitle.IndexOf("Single", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                secTitle.IndexOf("EP", StringComparison.OrdinalIgnoreCase) >= 0;
        bool isAlbumsSection = secTitle.IndexOf("Album", StringComparison.OrdinalIgnoreCase) >= 0;
        bool isVideosSection = secTitle.IndexOf("Video", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               secTitle.IndexOf("Live", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               aspectRatio.IndexOf("16_9", StringComparison.OrdinalIgnoreCase) >= 0;
        bool isFeaturedSection = secTitle.IndexOf("Featured", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 secTitle.IndexOf("Playlist", StringComparison.OrdinalIgnoreCase) >= 0;
        bool isFansSection = secTitle.IndexOf("Fans", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             secTitle.IndexOf("Similar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             secTitle.IndexOf("Artist", StringComparison.OrdinalIgnoreCase) >= 0;

        string itemType = "Album";
        if (isSinglesSection || tSub.IndexOf("Single", StringComparison.OrdinalIgnoreCase) >= 0 || tSub.IndexOf("EP", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            itemType = (tSub.IndexOf("EP", StringComparison.OrdinalIgnoreCase) >= 0) ? "EP" : "Single";
        }
        else if (isAlbumsSection || bid.StartsWith("MPRE") || pageType.Contains("ALBUM"))
        {
            itemType = "Album";
        }
        else if (isFansSection || bid.StartsWith("UC") || pageType.Contains("ARTIST"))
        {
            itemType = "Artist";
        }
        else if (isVideosSection || (!string.IsNullOrEmpty(vid) && vid.Length == 11))
        {
            itemType = "Video";
            if (!string.IsNullOrEmpty(vid)) bid = "VID:" + vid;
        }
        else if (isFeaturedSection || bid.StartsWith("VL") || pageType.Contains("PLAYLIST"))
        {
            itemType = "Featured";
        }

        return new DiscographyItem
        {
            Title = tTitle,
            Type = itemType,
            Section = secTitle,
            MoreBrowseId = secMoreBrowseId ?? "",
            MoreParams = secMoreParams ?? "",
            Year = year,
            Artist = (itemType == "Artist" || itemType == "Featured" || itemType == "Video") && !string.IsNullOrEmpty(tSub) ? tSub : (artistName ?? ""),
            BrowseId = bid,
            ThumbUrl = thumb ?? ""
        };
    }

    // 1:1 port of YouTube.artistItems(endpoint) from YouTube.kt lines 818-862 & ArtistItemsPage.kt
    public static void FetchArtistItems(string browseId, string browseParams, string secTitle, string artistName, Action<List<DiscographyItem>, List<OnlineItem>> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<DiscographyItem> cards = new List<DiscographyItem>();
            List<OnlineItem> songs = new List<OnlineItem>();
            try
            {
                if (!string.IsNullOrEmpty(browseId))
                {
                    JavaScriptSerializer j = Js();
                    string prmPart = string.IsNullOrEmpty(browseParams) ? "" : (",\"params\":" + j.Serialize(browseParams));
                    string body = "{\"context\":" + ContextJson() + ",\"browseId\":" + j.Serialize(browseId) + prmPart + "}";
                    string resp = MusicPost("browse", body);
                    object root = j.DeserializeObject(resp);
                    HashSet<string> seenCards = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    HashSet<string> seenSongs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    WalkDict(root, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "musicTwoRowItemRenderer")
                        {
                            DiscographyItem di = ParseTwoRowCarouselItem(n, secTitle ?? "Albums", artistName ?? "", browseId, browseParams);
                            if (di != null)
                            {
                                string k = string.IsNullOrEmpty(di.BrowseId) ? di.Title : di.BrowseId;
                                if (seenCards.Add(k)) cards.Add(di);
                            }
                        }
                        else if (key == "musicResponsiveListItemRenderer")
                        {
                            SearchYTItem yt = ParseSearchResponsiveItem(n, artistName, null);
                            if (yt != null && !string.IsNullOrEmpty(yt.Id) && seenSongs.Add(yt.Id))
                            {
                                songs.Add(new OnlineItem
                                {
                                    Id = yt.Id,
                                    Title = yt.Title,
                                    Uploader = string.IsNullOrEmpty(yt.Artist) ? (artistName ?? "") : yt.Artist,
                                    ChannelId = yt.ChannelId ?? "",
                                    Album = yt.Album ?? "",
                                    Dur = yt.Dur,
                                    Year = yt.Year
                                });
                            }
                        }
                    });
                }
            }
            catch { }
            if (done != null) done(cards, songs);
        });
    }

    // 1:1 port of YouTube.album(browseId) from YouTube.kt lines 450-620 & AlbumPage.kt
    public static void FetchAlbumPage(string browseId, string fallbackTitle, string fallbackArtist, string fallbackThumb, int fallbackYear, Action<AlbumPageData> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            AlbumPageData data = new AlbumPageData
            {
                BrowseId = browseId ?? "",
                Title = fallbackTitle ?? "",
                Artist = fallbackArtist ?? "",
                ThumbUrl = fallbackThumb ?? "",
                Year = fallbackYear
            };
            try
            {
                if (!string.IsNullOrEmpty(browseId))
                {
                    JavaScriptSerializer j = Js();
                    string body = "{\"context\":" + ContextJson() + ",\"browseId\":" + j.Serialize(browseId) + "}";
                    string resp = MusicPost("browse", body);
                    object root = j.DeserializeObject(resp);
                    HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    WalkDict(root, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "musicResponsiveHeaderRenderer" || key == "musicDetailHeaderRenderer")
                        {
                            string t = TextOf(n, "title");
                            if (!string.IsNullOrEmpty(t)) data.Title = t;

                            string strap = TextOf(n, "straplineTextOne");
                            if (!string.IsNullOrEmpty(strap)) data.Artist = strap;

                            Dictionary<string, object> strapObj = Obj(n, "straplineTextOne");
                            IList strapRuns = strapObj != null && strapObj.ContainsKey("runs") ? strapObj["runs"] as IList : null;
                            if (strapRuns != null)
                            {
                                foreach (object ro in strapRuns)
                                {
                                    Dictionary<string, object> rd = ro as Dictionary<string, object>;
                                    string chId = Str(Obj(Obj(rd, "navigationEndpoint"), "browseEndpoint"), "browseId");
                                    if (!string.IsNullOrEmpty(chId) && chId.StartsWith("UC"))
                                    {
                                        data.ArtistChannelId = chId;
                                        break;
                                    }
                                }
                            }

                            string sub = TextOf(n, "subtitle") ?? "";
                            if (!string.IsNullOrEmpty(sub))
                            {
                                data.Subtitle = sub;
                                Match ym = Regex.Match(sub, @"\b(19\d{2}|20\d{2})\b");
                                if (ym.Success) int.TryParse(ym.Groups[1].Value, out data.Year);
                            }

                            string secSub = TextOf(n, "secondSubtitle") ?? "";
                            if (!string.IsNullOrEmpty(secSub))
                                data.SecondSubtitle = secSub.Replace("•", " ").Replace("  ", " ").Trim();

                            string th = BestThumb(Obj(Obj(n, "thumbnail"), "musicThumbnailRenderer"));
                            if (!string.IsNullOrEmpty(th))
                            {
                                th = Regex.Replace(th, @"=w\d+-h\d+", "=w1200-h1200");
                                th = Regex.Replace(th, @"=s\d+", "=s1200");
                                data.ThumbUrl = th;
                            }
                        }
                        else if (key == "musicPlayButtonRenderer" && string.IsNullOrEmpty(data.PlaylistId))
                        {
                            string plId = Str(Obj(Obj(n, "playNavigationEndpoint"), "watchPlaylistEndpoint"), "playlistId")
                                       ?? Str(Obj(Obj(n, "playNavigationEndpoint"), "watchEndpoint"), "playlistId");
                            if (!string.IsNullOrEmpty(plId)) data.PlaylistId = plId;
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
        string title = TextOf(n, "title");
        string sub = TextOf(n, "subtitle") ?? "";
        if (string.IsNullOrEmpty(title)) return null;
        string thumb = BestThumb(Obj(n, "thumbnail") != null ? Obj(Obj(n, "thumbnail"), "musicThumbnailRenderer") ?? n : n);
        if (!string.IsNullOrEmpty(thumb))
        {
            thumb = Regex.Replace(thumb, @"=w\d+-h\d+", "=w544-h544");
            thumb = Regex.Replace(thumb, @"=s\d+", "=s544");
        }

        Dictionary<string, object> onTap = Obj(n, "onTap");
        string vid = Str(Obj(onTap, "watchEndpoint"), "videoId");
        string browseId = Str(Obj(onTap, "browseEndpoint"), "browseId");

        SearchYTItem yt = new SearchYTItem();
        yt.Title = title;
        yt.Subtitle = sub;
        yt.ThumbUrl = thumb ?? "";

        if (!string.IsNullOrEmpty(vid) && vid.Length == 11)
        {
            yt.Kind = (sub.StartsWith("Video", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
            yt.Id = vid;
            int yr;
            ExtractArtistAndDurFromRuns(Obj(n, "subtitle"), out yt.Artist, out yt.ChannelId, out yt.Album, out yt.Dur, out yr);
            yt.Year = yr;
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
                ExtractArtistAndDurFromRuns(Obj(n, "subtitle"), out yt.Artist, out yt.ChannelId, out yt.Album, out yt.Dur, out yr);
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
        string vid = Str(Obj(r, "playlistItemData"), "videoId");
        if (string.IsNullOrEmpty(vid))
            vid = Str(Obj(Obj(r, "navigationEndpoint"), "watchEndpoint"), "videoId");
        if (string.IsNullOrEmpty(vid))
        {
            Dictionary<string, object> pne = Obj(Obj(Obj(Obj(r, "overlay"), "musicItemThumbnailOverlayRenderer"), "content"), "musicPlayButtonRenderer");
            vid = Str(Obj(Obj(pne, "playNavigationEndpoint"), "watchEndpoint"), "videoId");
        }
        string browseId = Str(Obj(Obj(r, "navigationEndpoint"), "browseEndpoint"), "browseId");
        string pageType = Str(Obj(Obj(Obj(Obj(r, "navigationEndpoint"), "browseEndpoint"), "browseEndpointContextSupportedConfigs"), "browseEndpointContextMusicConfig"), "pageType") ?? "";

        IList flex = r.ContainsKey("flexColumns") ? r["flexColumns"] as IList : null;
        if (flex == null || flex.Count == 0) return null;

        Dictionary<string, object> c0 = Obj(flex[0] as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer");
        string title = TextOf(c0, "text");
        if (string.IsNullOrEmpty(title)) return null;

        if (string.IsNullOrEmpty(vid))
        {
            IList runs0 = Obj(c0, "text") != null && Obj(c0, "text").ContainsKey("runs") ? Obj(c0, "text")["runs"] as IList : null;
            if (runs0 != null && runs0.Count > 0)
                vid = Str(Obj(Obj(runs0[0] as Dictionary<string, object>, "navigationEndpoint"), "watchEndpoint"), "videoId");
        }
        if (string.IsNullOrEmpty(vid) && string.IsNullOrEmpty(browseId))
        {
            WalkDict(r, delegate(string k, Dictionary<string, object> sub)
            {
                if (string.IsNullOrEmpty(vid) && k == "watchEndpoint")
                {
                    string v = Str(sub, "videoId");
                    if (!string.IsNullOrEmpty(v) && v.Length == 11) vid = v;
                }
            });
        }

        string artist = "", channelId = "", album = "";
        int dur = 0, year = 0;
        string subText = "";
        for (int colIdx = 1; colIdx < flex.Count; colIdx++)
        {
            Dictionary<string, object> cCol = Obj(flex[colIdx] as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer");
            if (colIdx == 1) subText = TextOf(cCol, "text") ?? "";
            string a2, ch2, al2;
            int d2, y2;
            ExtractArtistAndDurFromRuns(Obj(cCol, "text"), out a2, out ch2, out al2, out d2, out y2);
            if (string.IsNullOrEmpty(artist) && !string.IsNullOrEmpty(a2)) artist = a2;
            if (string.IsNullOrEmpty(channelId) && !string.IsNullOrEmpty(ch2)) channelId = ch2;
            if (string.IsNullOrEmpty(album) && !string.IsNullOrEmpty(al2)) album = al2;
            if (dur == 0 && d2 > 0) dur = d2;
            if (year == 0 && y2 > 0) year = y2;
        }

        IList fixedCols = r.ContainsKey("fixedColumns") ? r["fixedColumns"] as IList : null;
        if (dur == 0 && fixedCols != null && fixedCols.Count > 0)
        {
            Dictionary<string, object> fc0 = Obj(fixedCols[0] as Dictionary<string, object>, "musicResponsiveListItemFixedColumnRenderer")
                                          ?? Obj(fixedCols[0] as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer");
            dur = ParseLen(TextOf(fc0, "text"));
        }

        if (string.IsNullOrEmpty(artist) && !string.IsNullOrEmpty(fallbackArtist)) artist = fallbackArtist;
        if (string.IsNullOrEmpty(channelId) && !string.IsNullOrEmpty(fallbackChannelId)) channelId = fallbackChannelId;

        string thumb = BestThumb(Obj(r, "thumbnail") != null ? Obj(Obj(r, "thumbnail"), "musicThumbnailRenderer") ?? r : r);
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
            string rawRun = (Str(rd, "text") ?? "").Trim();
            if (rawRun.Length == 0) continue;

            Dictionary<string, object> be = Obj(Obj(rd, "navigationEndpoint"), "browseEndpoint");
            string bid = Str(be, "browseId") ?? "";
            string pt = Str(Obj(Obj(be, "browseEndpointContextSupportedConfigs"), "browseEndpointContextMusicConfig"), "pageType") ?? "";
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
        string id = Str(Obj(r, "playlistItemData"), "videoId");
        IList flex = r.ContainsKey("flexColumns") ? r["flexColumns"] as IList : null;
        string title = null;
        string artist = "", chId = "", alb = "";
        int dur = 0, yr = 0;

        if (flex != null && flex.Count > 0)
        {
            Dictionary<string, object> c0 = Obj(flex[0] as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer");
            title = TextOf(c0, "text");
            if (string.IsNullOrEmpty(id))
            {
                IList runs0 = Obj(c0, "text") != null && Obj(c0, "text").ContainsKey("runs") ? Obj(c0, "text")["runs"] as IList : null;
                if (runs0 != null && runs0.Count > 0)
                {
                    id = Str(Obj(Obj(runs0[0] as Dictionary<string, object>, "navigationEndpoint"), "watchEndpoint"), "videoId");
                }
            }
            for (int colIdx = 1; colIdx < flex.Count; colIdx++)
            {
                Dictionary<string, object> cCol = Obj(flex[colIdx] as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer");
                string a2, ch2, al2;
                int d2, y2;
                ExtractArtistAndDurFromRuns(Obj(cCol, "text"), out a2, out ch2, out al2, out d2, out y2);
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
            Dictionary<string, object> fc0 = Obj(fixedCols[0] as Dictionary<string, object>, "musicResponsiveListItemFixedColumnRenderer");
            dur = ParseLen(TextOf(fc0, "text"));
        }

        if (string.IsNullOrEmpty(id) || id.Length != 11 || string.IsNullOrEmpty(title)) return null;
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
        Dictionary<string, object> th = Obj(mtr, "thumbnail");
        IList list = th != null && th.ContainsKey("thumbnails") ? th["thumbnails"] as IList : null;
        string last = null;
        if (list != null)
        {
            foreach (object o in list)
            {
                string u = Str(o as Dictionary<string, object>, "url");
                if (!string.IsNullOrEmpty(u)) last = u;
            }
        }
        if (last != null && last.StartsWith("//")) last = "https:" + last;
        return last;
    }

    private static int ParseLen(string s)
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

    private static string Str(Dictionary<string, object> d, string key)
    {
        object o;
        if (d != null && d.TryGetValue(key, out o)) return o as string;
        return null;
    }

    private static Dictionary<string, object> Obj(Dictionary<string, object> d, string key)
    {
        object o;
        if (d != null && d.TryGetValue(key, out o)) return o as Dictionary<string, object>;
        return null;
    }

    private static string TextOf(Dictionary<string, object> d, string key)
    {
        Dictionary<string, object> t = Obj(d, key);
        if (t == null) return null;
        string st = Str(t, "simpleText");
        if (st != null) return st;
        IEnumerable runs = t.ContainsKey("runs") ? t["runs"] as IEnumerable : null;
        if (runs == null) return null;
        StringBuilder sb = new StringBuilder();
        foreach (object r in runs) sb.Append(Str(r as Dictionary<string, object>, "text"));
        return sb.Length == 0 ? null : sb.ToString();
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
