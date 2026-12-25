using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

static partial class MetrolistBrowse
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

    static readonly object durCacheLock = new object();
    static readonly Dictionary<string, int> durCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> durInFlight = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> durFailed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public static bool TryGetCachedDuration(string videoId, out int dur)
    {
        dur = 0;
        if (string.IsNullOrEmpty(videoId)) return false;
        lock (durCacheLock)
            return durCache.TryGetValue(videoId, out dur) && dur > 0;
    }

    public static void CacheDuration(string videoId, int dur)
    {
        if (string.IsNullOrEmpty(videoId) || dur <= 0) return;
        lock (durCacheLock)
        {
            if (!durCache.ContainsKey(videoId) && durCache.Count >= 2000)
                durCache.Clear();
            durCache[videoId] = dur;
            durFailed.Remove(videoId);
        }
    }

    public static void FetchDurationsBatch(List<string> videoIds, Action<Dictionary<string, int>> done)
    {
        if (videoIds == null || videoIds.Count == 0) return;
        List<string> accepted = new List<string>();
        lock (durCacheLock)
        {
            HashSet<string> batchSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < videoIds.Count && accepted.Count < 40; i++)
            {
                string vid = videoIds[i];
                if (string.IsNullOrEmpty(vid) || vid.Length != 11) continue;
                if (!batchSeen.Add(vid)) continue;
                if (durCache.ContainsKey(vid) || durInFlight.Contains(vid) || durFailed.Contains(vid)) continue;
                durInFlight.Add(vid);
                accepted.Add(vid);
            }
        }
        if (accepted.Count == 0) return;

        ThreadPool.QueueUserWorkItem(delegate
        {
            Dictionary<string, int> resolved = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            bool anyHttpSucceeded = false;
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                string ctx = ContextJson();
                for (int offset = 0; offset < accepted.Count; offset += 25)
                {
                    int take = Math.Min(25, accepted.Count - offset);
                    List<string> chunk = accepted.GetRange(offset, take);
                    try
                    {
                        string body = "{\"context\":" + ctx + ",\"videoIds\":" + j.Serialize(chunk) + "}";
                        string resp = MusicPost("music/get_queue", body);
                        if (!string.IsNullOrEmpty(resp))
                        {
                            anyHttpSucceeded = true;
                            object root = j.DeserializeObject(resp);
                            WalkDict(root, delegate(string key, Dictionary<string, object> n)
                            {
                                if (key == "playlistPanelVideoRenderer")
                                {
                                    string vid = Util.DictStr(n, "videoId");
                                    int d = ParseLen(Util.YtText(n, "lengthText"));
                                    if (!string.IsNullOrEmpty(vid) && d > 0)
                                        resolved[vid] = d;
                                }
                            });
                        }
                    }
                    catch { }
                }
            }
            finally
            {
                lock (durCacheLock)
                {
                    for (int i = 0; i < accepted.Count; i++)
                        durInFlight.Remove(accepted[i]);
                    foreach (KeyValuePair<string, int> kv in resolved)
                    {
                        if (!durCache.ContainsKey(kv.Key) && durCache.Count >= 2000)
                            durCache.Clear();
                        durCache[kv.Key] = kv.Value;
                        durFailed.Remove(kv.Key);
                    }
                    if (anyHttpSucceeded)
                    {
                        for (int i = 0; i < accepted.Count; i++)
                        {
                            string id = accepted[i];
                            if (!resolved.ContainsKey(id))
                            {
                                if (!durFailed.Contains(id) && durFailed.Count >= 500)
                                    durFailed.Clear();
                                durFailed.Add(id);
                            }
                        }
                    }
                }
            }
            if (resolved.Count > 0 && done != null) done(resolved);
        });
    }

    public static void FetchTrackInfo(string videoId, Action<string, string, int, string> done)
    {
        if (string.IsNullOrEmpty(videoId)) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            string title = "";
            string artist = "";
            string channelId = "";
            int durSec = 0;
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                string ctx = ContextJson();
                string body = "{\"context\":" + ctx + ",\"videoIds\":" + j.Serialize(new string[] { videoId }) + "}";
                string resp = MusicPost("music/get_queue", body);
                if (!string.IsNullOrEmpty(resp))
                {
                    object root = j.DeserializeObject(resp);
                    WalkDict(root, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "playlistPanelVideoRenderer" && string.IsNullOrEmpty(title))
                        {
                            string vid = Util.DictStr(n, "videoId");
                            if (!string.Equals(vid, videoId, StringComparison.OrdinalIgnoreCase)) return;
                            title = Util.YtText(n, "title") ?? "";
                            string a, ch, alb;
                            int rDur, rYr;
                            ExtractArtistAndDurFromRuns(Util.DictObj(n, "shortBylineText") ?? Util.DictObj(n, "longBylineText"), out a, out ch, out alb, out rDur, out rYr);
                            if (string.IsNullOrEmpty(a))
                                a = Track.CleanArtist(Util.YtText(n, "shortBylineText") ?? Util.YtText(n, "longBylineText") ?? "");
                            artist = a ?? "";
                            channelId = ch ?? "";
                            durSec = ParseLen(Util.YtText(n, "lengthText"));
                            if (durSec <= 0 && rDur > 0) durSec = rDur;
                        }
                    });
                }
            }
            catch { }
            if (!string.IsNullOrEmpty(title) && done != null)
                done(title, artist, durSec, channelId);
        });
    }

    internal static string MusicPost(string endpoint, string json, int timeoutMs = 7000, bool applyAuth = true)
    {
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create("https://music.youtube.com/youtubei/v1/" + endpoint + "?prettyPrint=false");
        rq.Method = "POST";
        rq.ContentType = "application/json";
        rq.UserAgent = MusicUa;
        rq.Timeout = timeoutMs;
        rq.ReadWriteTimeout = timeoutMs;
        rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        rq.Headers["X-Goog-Api-Format-Version"] = "1";
        rq.Headers["X-YouTube-Client-Name"] = "67";
        rq.Headers["X-YouTube-Client-Version"] = MusicVer;
        rq.Headers["Origin"] = "https://music.youtube.com";
        rq.Headers["X-Origin"] = "https://music.youtube.com";
        rq.Referer = "https://music.youtube.com/";
        if (applyAuth) BrowserSessionService.ApplyAuthHeaders(rq, "https://music.youtube.com");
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

    // 1:1 port of YouTube.browse(browseId, params) -> BrowsePageData (BrowseContent.kt)
    public static void FetchBrowsePage(string browseId, string browseParams, string fallbackTitle, Action<string, List<HomeSectionData>> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            string pageTitle = fallbackTitle ?? "Browse";
            List<HomeSectionData> sections = new List<HomeSectionData>();
            HashSet<string> seenSecTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!string.IsNullOrEmpty(browseId))
                {
                    JavaScriptSerializer j = Util.NewJson();
                    string prmPart = string.IsNullOrEmpty(browseParams) ? "" : (",\"params\":" + j.Serialize(browseParams));
                    string body = "{\"context\":" + ContextJson() + ",\"browseId\":" + j.Serialize(browseId) + prmPart + "}";
                    string resp = MusicPost("browse", body);
                    object root = j.DeserializeObject(resp);

                    string hdrTitle = "";
                    string hdrArtist = "";
                    string hdrChannelId = "";
                    int hdrYear = 0;
                    WalkDict(root, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "musicResponsiveHeaderRenderer" ||
                            key == "musicHeaderRenderer" ||
                            key == "musicDetailHeaderRenderer" ||
                            key == "musicVisualHeaderRenderer")
                        {
                            TryExtractHeaderMeta(n, ref hdrTitle, ref hdrArtist, ref hdrChannelId, ref hdrYear);
                        }
                        else if (key == "musicCarouselShelfRenderer" || key == "musicShelfRenderer" || key == "musicPlaylistShelfRenderer" || key == "gridRenderer")
                        {
                            string secTitle = "";
                            string secMoreBid = "";
                            if (key == "musicCarouselShelfRenderer")
                            {
                                Dictionary<string, object> hdr = Util.DictObj(Util.DictObj(n, "header"), "musicCarouselShelfBasicHeaderRenderer");
                                secTitle = Util.YtText(hdr, "title") ?? "";
                                Dictionary<string, object> mbe = Util.DictObj(Util.DictObj(Util.DictObj(Util.DictObj(hdr, "moreContentButton"), "buttonRenderer"), "navigationEndpoint"), "browseEndpoint");
                                secMoreBid = Util.DictStr(mbe, "browseId");
                            }
                            else if (key == "musicShelfRenderer")
                            {
                                secTitle = Util.YtText(n, "title") ?? "";
                            }
                            else if (key == "gridRenderer")
                            {
                                Dictionary<string, object> hdr = Util.DictObj(Util.DictObj(n, "header"), "gridHeaderRenderer");
                                secTitle = Util.YtText(hdr, "title") ?? "";
                            }
                            string secKey = !string.IsNullOrEmpty(secTitle) ? secTitle : (pageTitle + "_" + sections.Count);
                            if (!seenSecTitles.Add(secKey)) return;

                            HomeSectionData sec = new HomeSectionData
                            {
                                Title = string.IsNullOrEmpty(secTitle) ? pageTitle : secTitle,
                                BrowseId = secMoreBid ?? ""
                            };

                            IList contents = n.ContainsKey("contents") ? n["contents"] as IList : (n.ContainsKey("items") ? n["items"] as IList : null);
                            if (contents != null)
                            {
                                HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                foreach (object itemObj in contents)
                                {
                                    Dictionary<string, object> itemDict = itemObj as Dictionary<string, object>;
                                    if (itemDict == null) continue;

                                    Dictionary<string, object> respItem = Util.DictObj(itemDict, "musicResponsiveListItemRenderer");
                                    if (respItem != null)
                                    {
                                        OnlineItem song = ParseResponsiveSong(respItem);
                                        if (song != null && seenIds.Add(song.Id))
                                        {
                                            sec.Songs.Add(song);
                                            continue;
                                        }
                                        SearchYTItem yt = ParseSearchResponsiveItem(respItem, "", null);
                                        if (yt != null && !string.IsNullOrEmpty(yt.Title))
                                        {
                                            string bid2 = !string.IsNullOrEmpty(yt.BrowseId) ? yt.BrowseId : yt.PlaylistId;
                                            if (!string.IsNullOrEmpty(yt.Id) && yt.Kind <= 1 && seenIds.Add(yt.Id))
                                            {
                                                sec.Songs.Add(new OnlineItem
                                                {
                                                    Id = yt.Id,
                                                    Title = yt.Title,
                                                    Uploader = yt.Artist,
                                                    ChannelId = yt.ChannelId ?? "",
                                                    Album = yt.Album ?? "",
                                                    Dur = yt.Dur,
                                                    Year = yt.Year
                                                });
                                            }
                                            else if (!string.IsNullOrEmpty(bid2) && seenIds.Add(bid2))
                                            {
                                                sec.Cards.Add(new DiscographyItem
                                                {
                                                    Title = yt.Title,
                                                    Artist = yt.Artist,
                                                    Type = yt.Kind == 3 ? "Artist" : (yt.Kind == 2 ? "Album" : "Playlist"),
                                                    BrowseId = bid2,
                                                    ThumbUrl = yt.ThumbUrl ?? ""
                                                });
                                            }
                                        }
                                    }

                                    Dictionary<string, object> twoRow = Util.DictObj(itemDict, "musicTwoRowItemRenderer");
                                    if (twoRow != null)
                                    {
                                        string tTitle = Util.YtText(twoRow, "title");
                                        string tSub = Util.YtText(twoRow, "subtitle") ?? "";
                                        Dictionary<string, object> nav = Util.DictObj(twoRow, "navigationEndpoint");
                                        Dictionary<string, object> we = Util.DictObj(nav, "watchEndpoint");
                                        Dictionary<string, object> be = Util.DictObj(nav, "browseEndpoint");
                                        string vid = Util.DictStr(we, "videoId");
                                        string bid2 = Util.DictStr(be, "browseId");
                                        if (string.IsNullOrEmpty(bid2) && !string.IsNullOrEmpty(Util.DictStr(we, "playlistId")))
                                            bid2 = "VL" + Util.DictStr(we, "playlistId");
                                        string thumb = BestThumb(Util.DictObj(Util.DictObj(twoRow, "thumbnailRenderer"), "musicThumbnailRenderer"));

                                        if (!string.IsNullOrEmpty(vid) && vid.Length == 11 && !string.IsNullOrEmpty(tTitle) && seenIds.Add(vid))
                                        {
                                            string hArtist, hChId, hAlb;
                                            int hDur, hYr;
                                            ExtractArtistAndDurFromRuns(Util.DictObj(twoRow, "subtitle"), out hArtist, out hChId, out hAlb, out hDur, out hYr);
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
                                        else if (!string.IsNullOrEmpty(tTitle) && (!string.IsNullOrEmpty(bid2) || !string.IsNullOrEmpty(thumb)))
                                        {
                                            string keyId = !string.IsNullOrEmpty(bid2) ? bid2 : tTitle;
                                            if (seenIds.Add(keyId))
                                            {
                                                DiscographyItem di = ParseTwoRowCarouselItem(twoRow, sec.Title, "", bid2, "");
                                                sec.Cards.Add(di ?? new DiscographyItem
                                                {
                                                    Title = tTitle,
                                                    Artist = tSub,
                                                    Type = (!string.IsNullOrEmpty(bid2) && bid2.StartsWith("UC", StringComparison.OrdinalIgnoreCase)) ? "Artist" : "Playlist",
                                                    BrowseId = bid2 ?? "",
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
                    // Backfill track metadata when WalkDict visits tracklist before header on album/single pages.
                    for (int si = 0; si < sections.Count; si++)
                    {
                        HomeSectionData sec = sections[si];
                        for (int ti = 0; ti < sec.Songs.Count; ti++)
                        {
                            OnlineItem s = sec.Songs[ti];
                            if (string.IsNullOrEmpty(Track.CleanArtist(s.Uploader)) && !string.IsNullOrEmpty(hdrArtist))
                                s.Uploader = hdrArtist;
                            if (string.IsNullOrEmpty(s.ChannelId) && !string.IsNullOrEmpty(hdrChannelId))
                                s.ChannelId = hdrChannelId;
                            if (string.IsNullOrEmpty(s.Album) && !string.IsNullOrEmpty(hdrTitle))
                                s.Album = hdrTitle;
                            if (s.Year == 0 && hdrYear > 0)
                                s.Year = hdrYear;
                        }
                    }
                    if (!string.IsNullOrEmpty(hdrTitle)) pageTitle = hdrTitle;
                }
            }
            catch { }

            if (done != null) done(pageTitle, sections);
        });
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
            bool loadExplore = string.IsNullOrEmpty(chipParams);
            object exploreLock = new object();
            bool exploreFinished = false;
            List<HomeSectionData> exploreSections = null;

            // Fetch FEmusic_explore in parallel with FEmusic_home so startup Home hydration finishes faster.
            if (loadExplore)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    List<HomeSectionData> localExp = new List<HomeSectionData>();
                    try
                    {
                        string expBody = "{\"context\":" + ContextJson() + ",\"browseId\":\"FEmusic_explore\"}";
                        string expResp = MusicPost("browse", expBody);
                        object expRoot = Util.NewJson().DeserializeObject(expResp);
                        string unusedCont;
                        ParseHomeRoot(expRoot, new List<HomeChip>(), localExp, new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.OrdinalIgnoreCase), out unusedCont);
                    }
                    catch { }
                    lock (exploreLock)
                    {
                        exploreSections = localExp;
                        exploreFinished = true;
                        Monitor.PulseAll(exploreLock);
                    }
                });
            }

            try
            {
                string paramPart = loadExplore ? "" : (",\"params\":\"" + chipParams + "\"");
                string body = "{\"context\":" + ContextJson() + ",\"browseId\":\"FEmusic_home\"" + paramPart + "}";
                string resp = MusicPost("browse", body);
                object root = Util.NewJson().DeserializeObject(resp);
                string nextCont;
                ParseHomeRoot(root, chips, sections, seenChipTitles, seenSecTitles, out nextCont);

                // Warm top visible Home shelf artwork in parallel with continuation fetches.
                if (loadExplore && sections.Count > 0)
                {
                    List<string> warmKeys = new List<string>(20);
                    for (int si = 0; si < sections.Count && warmKeys.Count < 20; si++)
                    {
                        HomeSectionData hs = sections[si];
                        if (hs == null) continue;
                        if (hs.Cards != null)
                        {
                            for (int ci = 0; ci < hs.Cards.Count && warmKeys.Count < 20; ci++)
                            {
                                string tu = hs.Cards[ci] != null ? hs.Cards[ci].ThumbUrl : null;
                                if (!string.IsNullOrEmpty(tu)) warmKeys.Add("url:" + tu);
                            }
                        }
                        if (hs.Songs != null)
                        {
                            for (int ti = 0; ti < hs.Songs.Count && warmKeys.Count < 20; ti++)
                            {
                                string vid = hs.Songs[ti] != null ? hs.Songs[ti].Id : null;
                                if (!string.IsNullOrEmpty(vid)) warmKeys.Add("yt:" + vid);
                            }
                        }
                    }
                    if (warmKeys.Count > 0)
                        ArtLoader.PrefetchBatch(warmKeys, warmKeys.Count, false);
                }

                // Fetch up to 2 Home continuations so both first-time and signed-in users see full multi-shelf Home feeds
                int maxCont = 2;
                for (int c = 0; c < maxCont && !string.IsNullOrEmpty(nextCont); c++)
                {
                    string cBody = "{\"context\":" + ContextJson() + ",\"continuation\":" + Util.NewJson().Serialize(nextCont) + "}";
                    string cResp = MusicPost("browse", cBody);
                    object cRoot = Util.NewJson().DeserializeObject(cResp);
                    ParseHomeRoot(cRoot, chips, sections, seenChipTitles, seenSecTitles, out nextCont);
                }

                // Merge parallel FEmusic_explore shelves on unfiltered Home load
                if (loadExplore)
                {
                    List<HomeSectionData> readyExp = null;
                    lock (exploreLock)
                    {
                        if (!exploreFinished) Monitor.Wait(exploreLock, 2500);
                        if (exploreFinished) readyExp = exploreSections;
                    }
                    if (readyExp != null)
                    {
                        for (int ei = 0; ei < readyExp.Count; ei++)
                        {
                            HomeSectionData es = readyExp[ei];
                            if (es != null && !string.IsNullOrEmpty(es.Title) && seenSecTitles.Add(es.Title))
                                sections.Add(es);
                        }
                    }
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
                string tk = Util.DictStr(n, "continuation");
                if (!string.IsNullOrEmpty(tk) && string.IsNullOrEmpty(cont)) cont = tk;
            }
            else if (key == "continuationCommand")
            {
                string tk = Util.DictStr(n, "token");
                if (!string.IsNullOrEmpty(tk) && string.IsNullOrEmpty(cont)) cont = tk;
            }
            else if (key == "chipCloudChipRenderer")
            {
                string title = Util.YtText(n, "text");
                Dictionary<string, object> be = Util.DictObj(Util.DictObj(n, "navigationEndpoint"), "browseEndpoint");
                string prm = Util.DictStr(be, "params");
                if (!string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(prm) && seenChipTitles.Add(title))
                {
                    chips.Add(new HomeChip { Title = title, Params = prm });
                }
            }
            else if (key == "musicCarouselShelfRenderer")
            {
                Dictionary<string, object> hdr = Util.DictObj(Util.DictObj(n, "header"), "musicCarouselShelfBasicHeaderRenderer");
                string secTitle = Util.YtText(hdr, "title");
                string secLabel = Util.YtText(hdr, "strapline") ?? "";
                if (string.IsNullOrEmpty(secTitle) || !seenSecTitles.Add(secTitle)) return;

                Dictionary<string, object> moreBe = Util.DictObj(Util.DictObj(Util.DictObj(Util.DictObj(hdr, "moreContentButton"), "buttonRenderer"), "navigationEndpoint"), "browseEndpoint");
                if (moreBe == null && hdr != null && hdr.ContainsKey("title"))
                {
                    Dictionary<string, object> tObj = Util.DictObj(hdr, "title");
                    IList tRuns = (tObj != null && tObj.ContainsKey("runs")) ? tObj["runs"] as IList : null;
                    if (tRuns != null && tRuns.Count > 0)
                        moreBe = Util.DictObj(Util.DictObj(tRuns[0] as Dictionary<string, object>, "navigationEndpoint"), "browseEndpoint");
                }
                string secBrowseId = Util.DictStr(moreBe, "browseId") ?? "";
                string secBrowseParams = Util.DictStr(moreBe, "params") ?? "";

                HomeSectionData sec = new HomeSectionData
                {
                    Title = secTitle,
                    Label = secLabel,
                    BrowseId = secBrowseId,
                    BrowseParams = secBrowseParams
                };

                IList contents = n.ContainsKey("contents") ? n["contents"] as IList : null;
                if (contents != null)
                {
                    HashSet<string> seenIds = new HashSet<string>();
                    foreach (object itemObj in contents)
                    {
                        Dictionary<string, object> itemDict = itemObj as Dictionary<string, object>;
                        if (itemDict == null) continue;

                        Dictionary<string, object> respItem = Util.DictObj(itemDict, "musicResponsiveListItemRenderer");
                        if (respItem != null)
                        {
                            OnlineItem song = ParseResponsiveSong(respItem);
                            if (song != null && seenIds.Add(song.Id))
                                sec.Songs.Add(song);
                        }

                        Dictionary<string, object> twoRow = Util.DictObj(itemDict, "musicTwoRowItemRenderer");
                        if (twoRow != null)
                        {
                            string tTitle = Util.YtText(twoRow, "title");
                            string tSub = Util.YtText(twoRow, "subtitle") ?? "";
                            Dictionary<string, object> nav = Util.DictObj(twoRow, "navigationEndpoint");
                            Dictionary<string, object> we = Util.DictObj(nav, "watchEndpoint");
                            Dictionary<string, object> be = Util.DictObj(nav, "browseEndpoint");
                            string vid = Util.DictStr(we, "videoId");
                            string bid = Util.DictStr(be, "browseId");
                            if (string.IsNullOrEmpty(bid) && !string.IsNullOrEmpty(Util.DictStr(we, "playlistId")))
                                bid = "VL" + Util.DictStr(we, "playlistId");
                            string thumb = BestThumb(Util.DictObj(Util.DictObj(twoRow, "thumbnailRenderer"), "musicThumbnailRenderer"));

                            if (!string.IsNullOrEmpty(vid) && vid.Length == 11 && !string.IsNullOrEmpty(tTitle) && seenIds.Add(vid))
                            {
                                string hArtist, hChId, hAlb;
                                int hDur, hYr;
                                ExtractArtistAndDurFromRuns(Util.DictObj(twoRow, "subtitle"), out hArtist, out hChId, out hAlb, out hDur, out hYr);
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
}
