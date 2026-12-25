using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

public class StreamFormatInfo
{
    public string Url { get; set; }
    public string Client { get; set; }
    public string Profile { get; set; }
    public string UserAgent { get; set; }
    public int Itag { get; set; }
    public string MimeType { get; set; }
    public string Codecs { get; set; }
    public int BitrateKbps { get; set; }
    public int SampleRate { get; set; }
    public double? LoudnessDb { get; set; }
    public long ContentLength { get; set; }
    public string Author { get; set; }
    public string ChannelId { get; set; }
    public int DurationSec { get; set; }
}

public class YouTubeSongItem
{
    public string VideoId { get; set; }
    public string Title { get; set; }
    public string Artist { get; set; }
    public string ChannelId { get; set; }
    public string Album { get; set; }
    public string Duration { get; set; }
    public int DurationSeconds { get; set; }
    public int Year { get; set; }

    public override string ToString()
    {
        return string.Format("{0} - {1} ({2})", Title, Artist, Duration);
    }
}

public static partial class YouTubeService
{
    private const string AndroidVrUserAgent = "com.google.android.apps.youtube.vr.oculus/1.65.10 (Linux; U; Android 12L; eureka-user Build/SQ3A.220605.009.A1) gzip";
    private const string VisionOsUserAgent = "Mozilla/5.0 (Macintosh; Intel Mac OS X 14_6) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Safari/605.1.15";
    private const string IosUserAgent = "com.google.ios.youtube/20.10.4 (iPhone16,2; U; CPU iOS 18_3_2 like Mac OS X;)";
    private static readonly TimeSpan VisitorDataTtl = TimeSpan.FromMinutes(20);
    private static readonly object _visitorLock = new object();
    private static readonly HttpClient SearchHttpClient = CreateSearchHttpClient();
    private static string _cachedVisitorData = null;
    private static DateTime _visitorDataFetchedUtc = DateTime.MinValue;

    public static void InvalidateVisitorData()
    {
        lock (_visitorLock)
        {
            _cachedVisitorData = null;
            _visitorDataFetchedUtc = DateTime.MinValue;
        }
    }

    static YouTubeService()
    {
        try
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
        }
        catch { }
    }

    static HttpClient CreateSearchHttpClient()
    {
        try
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
        }
        catch { }
        HttpClient client = new HttpClient();
        client.Timeout = TimeSpan.FromSeconds(10);
        client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        client.DefaultRequestHeaders.Add("X-YouTube-Client-Name", "67");
        client.DefaultRequestHeaders.Add("X-YouTube-Client-Version", "1.20250310.01.00");
        client.DefaultRequestHeaders.Add("Origin", "https://music.youtube.com");
        client.DefaultRequestHeaders.Add("Referer", "https://music.youtube.com/");
        return client;
    }

    public static string GetVisitorData(bool forceRefresh)
    {
        string cached;
        lock (_visitorLock)
        {
            cached = _cachedVisitorData;
            if (!forceRefresh && !string.IsNullOrEmpty(cached) && (DateTime.UtcNow - _visitorDataFetchedUtc) < VisitorDataTtl)
                return cached;
        }

        string fetched = null;
        try
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://music.youtube.com/");
            req.Method = "GET";
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0";
            req.Headers["Accept-Language"] = "en-US,en;q=0.9";
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;
            req.KeepAlive = !forceRefresh;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string html = sr.ReadToEnd();
                Match m = Regex.Match(html, "\"(?:VISITOR_DATA|visitorData)\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success) fetched = m.Groups[1].Value;
            }
        }
        catch { }

        if (!string.IsNullOrEmpty(fetched))
        {
            lock (_visitorLock)
            {
                _cachedVisitorData = fetched;
                _visitorDataFetchedUtc = DateTime.UtcNow;
            }
            return fetched;
        }
        return forceRefresh ? null : cached;
    }

    public static List<YouTubeSongItem> SearchSongs(string query)
    {
        string token;
        return SearchSongs(query, out token);
    }

    public static List<YouTubeSongItem> SearchSongs(string query, out string continuationToken)
    {
        return SearchWithParams(query, "EgWKAQIIAWoKEAkQBRAKEAMQBA%3D%3D", out continuationToken);
    }

    public static List<YouTubeSongItem> SearchVideos(string query)
    {
        string token;
        return SearchWithParams(query, "EgWKAQIQAWoKEAkQChAFEAMQBA%3D%3D", out token);
    }

    static List<YouTubeSongItem> SearchWithParams(string query, string filterParams, out string continuationToken)
    {
        continuationToken = null;
        List<YouTubeSongItem> list = new List<YouTubeSongItem>();
        if (string.IsNullOrEmpty(query)) return list;

        try
        {
            string jsonBody = "{\"context\":{\"client\":{\"clientName\":\"WEB_REMIX\",\"clientVersion\":\"1.20250310.01.00\",\"hl\":\"en\",\"gl\":\"" + MetrolistBrowse.UserCountryCode() + "\"}}," +
                              "\"query\":\"" + Util.EscapeJson(query) + "\"," +
                              "\"params\":\"" + filterParams + "\"}";

            using (StringContent content = new StringContent(jsonBody, Encoding.UTF8, "application/json"))
            using (HttpResponseMessage response = SearchHttpClient.PostAsync("https://music.youtube.com/youtubei/v1/search?prettyPrint=false", content).Result)
            {
                response.EnsureSuccessStatusCode();

                string responseString = response.Content.ReadAsStringAsync().Result;
                JavaScriptSerializer localJs = Util.NewJson();
                Dictionary<string, object> root = localJs.Deserialize<Dictionary<string, object>>(responseString);

                Dictionary<string, object> respContext = GetDict(root, "responseContext");
                if (respContext != null && respContext.ContainsKey("visitorData"))
                {
                    string v = respContext["visitorData"] as string;
                    if (!string.IsNullOrEmpty(v))
                    {
                        lock (_visitorLock)
                        {
                            _cachedVisitorData = v;
                            _visitorDataFetchedUtc = DateTime.UtcNow;
                        }
                    }
                }

                Dictionary<string, object> contents = GetDict(root, "contents");
                Dictionary<string, object> tabbedResults = GetDict(contents, "tabbedSearchResultsRenderer");
                ArrayList tabs = GetList(tabbedResults, "tabs");
                if (tabs != null && tabs.Count > 0)
                {
                    Dictionary<string, object> tab0 = tabs[0] as Dictionary<string, object>;
                    Dictionary<string, object> tabRenderer = GetDict(tab0, "tabRenderer");
                    Dictionary<string, object> tabContent = GetDict(tabRenderer, "content");
                    Dictionary<string, object> sectionList = GetDict(tabContent, "sectionListRenderer");
                    ArrayList sectionContents = GetList(sectionList, "contents");

                    if (sectionContents != null)
                    {
                        foreach (object secObj in sectionContents)
                        {
                            Dictionary<string, object> sec = secObj as Dictionary<string, object>;
                            Dictionary<string, object> musicShelf = GetDict(sec, "musicShelfRenderer");
                            if (musicShelf != null)
                            {
                                ArrayList continuations = GetList(musicShelf, "continuations");
                                if (continuations != null && continuations.Count > 0)
                                {
                                    Dictionary<string, object> c0 = continuations[0] as Dictionary<string, object>;
                                    Dictionary<string, object> ncd = GetDict(c0, "nextContinuationData");
                                    if (ncd != null && ncd.ContainsKey("continuation"))
                                    {
                                        continuationToken = ncd["continuation"] as string;
                                    }
                                }

                                ArrayList items = GetList(musicShelf, "contents");
                                if (items != null)
                                {
                                    foreach (object itemObj in items)
                                    {
                                        Dictionary<string, object> itemDict = itemObj as Dictionary<string, object>;
                                        Dictionary<string, object> row = GetDict(itemDict, "musicResponsiveListItemRenderer");
                                        if (row != null)
                                        {
                                            YouTubeSongItem song = ParseResponsiveRow(row);
                                            if (song != null && !string.IsNullOrEmpty(song.VideoId))
                                            {
                                                list.Add(song);
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        catch { }

        return list;
    }

    public static List<YouTubeSongItem> SearchMoreSongs(string continuationToken, out string nextContinuationToken)
    {
        nextContinuationToken = null;
        List<YouTubeSongItem> list = new List<YouTubeSongItem>();
        if (string.IsNullOrEmpty(continuationToken)) return list;

        try
        {
            using (HttpClient client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(10);
                client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
                client.DefaultRequestHeaders.Add("X-YouTube-Client-Name", "67");
                client.DefaultRequestHeaders.Add("X-YouTube-Client-Version", "1.20250310.01.00");
                client.DefaultRequestHeaders.Add("Origin", "https://music.youtube.com");
                client.DefaultRequestHeaders.Add("Referer", "https://music.youtube.com/");

                string jsonBody = "{\"context\":{\"client\":{\"clientName\":\"WEB_REMIX\",\"clientVersion\":\"1.20250310.01.00\",\"hl\":\"en\",\"gl\":\"" + MetrolistBrowse.UserCountryCode() + "\"}}," +
                                  "\"continuation\":\"" + Util.EscapeJson(continuationToken) + "\"}";

                StringContent content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                HttpResponseMessage response = client.PostAsync("https://music.youtube.com/youtubei/v1/search?prettyPrint=false", content).Result;
                response.EnsureSuccessStatusCode();

                string responseString = response.Content.ReadAsStringAsync().Result;
                Dictionary<string, object> root = Util.NewJson().Deserialize<Dictionary<string, object>>(responseString);

                Dictionary<string, object> cc = GetDict(root, "continuationContents");
                if (cc != null)
                {
                    Dictionary<string, object> msc = GetDict(cc, "musicShelfContinuation");
                    if (msc != null)
                    {
                        ArrayList continuations = GetList(msc, "continuations");
                        if (continuations != null && continuations.Count > 0)
                        {
                            Dictionary<string, object> c0 = continuations[0] as Dictionary<string, object>;
                            Dictionary<string, object> ncd = GetDict(c0, "nextContinuationData");
                            if (ncd != null && ncd.ContainsKey("continuation"))
                            {
                                nextContinuationToken = ncd["continuation"] as string;
                            }
                        }

                        ArrayList items = GetList(msc, "contents");
                        if (items != null)
                        {
                            foreach (object itemObj in items)
                            {
                                Dictionary<string, object> itemDict = itemObj as Dictionary<string, object>;
                                Dictionary<string, object> row = GetDict(itemDict, "musicResponsiveListItemRenderer");
                                if (row != null)
                                {
                                    YouTubeSongItem song = ParseResponsiveRow(row);
                                    if (song != null && !string.IsNullOrEmpty(song.VideoId))
                                    {
                                        list.Add(song);
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        catch { }

        return list;
    }

    private static YouTubeSongItem ParseResponsiveRow(Dictionary<string, object> row)
    {
        YouTubeSongItem result = new YouTubeSongItem();

        Dictionary<string, object> playlistItemData = GetDict(row, "playlistItemData");
        if (playlistItemData != null && playlistItemData.ContainsKey("videoId"))
        {
            result.VideoId = playlistItemData["videoId"] as string;
        }

        ArrayList flexColumns = GetList(row, "flexColumns");
        if (flexColumns != null && flexColumns.Count > 0)
        {
            Dictionary<string, object> col0 = flexColumns[0] as Dictionary<string, object>;
            result.Title = ExtractRunsText(col0);

            if (flexColumns.Count > 1)
            {
                Dictionary<string, object> col1 = flexColumns[1] as Dictionary<string, object>;
                ExtractMetadataFromCol(col1, result);
            }
        }

        ArrayList fixedColumns = GetList(row, "fixedColumns");
        if (fixedColumns != null && fixedColumns.Count > 0 && string.IsNullOrEmpty(result.Duration))
        {
            Dictionary<string, object> colFixed = fixedColumns[0] as Dictionary<string, object>;
            result.Duration = ExtractRunsText(colFixed);
        }

        if (string.IsNullOrEmpty(result.Duration))
        {
            result.Duration = "--:--";
            result.DurationSeconds = 0;
        }
        else
        {
            result.DurationSeconds = ParseDurationSeconds(result.Duration);
        }

        if (string.IsNullOrEmpty(result.Artist))
        {
            result.Artist = "Unknown Artist";
        }

        return result;
    }

    private static int ParseDurationSeconds(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        int total = 0;
        foreach (string part in s.Split(':', '.', ','))
        {
            int v;
            if (!int.TryParse(part.Trim(), out v)) return 0;
            total = total * 60 + v;
        }
        return total;
    }

    private static void ExtractMetadataFromCol(Dictionary<string, object> col, YouTubeSongItem result)
    {
        Dictionary<string, object> r = GetDict(col, "musicResponsiveListItemFlexColumnRenderer");
        if (r == null) return;
        Dictionary<string, object> text = GetDict(r, "text");
        ArrayList runs = GetList(text, "runs");
        if (runs == null) return;

        List<string> artistList = new List<string>();
        string channelId = null;
        string album = null;
        string dur = null;

        foreach (object runObj in runs)
        {
            Dictionary<string, object> run = runObj as Dictionary<string, object>;
            if (run == null) continue;
            string txt = run.ContainsKey("text") ? (run["text"] as string ?? "").Trim() : "";
            if (string.IsNullOrEmpty(txt) || txt == "•" || txt == "Song" || txt == "Video") continue;

            Dictionary<string, object> nav = GetDict(run, "navigationEndpoint");
            Dictionary<string, object> be = nav != null ? GetDict(nav, "browseEndpoint") : null;
            string pageType = null;
            if (be != null)
            {
                Dictionary<string, object> configs = GetDict(be, "browseEndpointContextSupportedConfigs");
                Dictionary<string, object> mconf = configs != null ? GetDict(configs, "browseEndpointContextMusicConfig") : null;
                if (mconf != null && mconf.ContainsKey("pageType")) pageType = mconf["pageType"] as string;
            }

            if (pageType == "MUSIC_PAGE_TYPE_ARTIST" || pageType == "MUSIC_PAGE_TYPE_USER_CHANNEL")
            {
                artistList.Add(txt);
                if (channelId == null && be != null && be.ContainsKey("browseId")) channelId = be["browseId"] as string;
            }
            else if (pageType == "MUSIC_PAGE_TYPE_ALBUM")
            {
                if (album == null) album = txt;
            }
            int yr;
            if (txt.Length == 4 && int.TryParse(txt, out yr) && yr >= 1950 && yr <= 2035)
            {
                result.Year = yr;
            }
            else if (txt.Contains(":") && (txt.Length >= 3 && txt.Length <= 8))
            {
                dur = txt;
            }
            else
            {
                // Unlinked run
                if (artistList.Count == 0 && album == null)
                {
                    artistList.Add(txt);
                }
                else if (album == null && dur == null)
                {
                    album = txt;
                }
            }
        }

        if (artistList.Count > 0) result.Artist = string.Join(", ", artistList.ToArray());
        if (channelId != null) result.ChannelId = channelId;
        if (album != null) result.Album = album;
        if (dur != null) result.Duration = dur;
    }

    private static string ExtractRunsText(Dictionary<string, object> col)
    {
        Dictionary<string, object> r = GetDict(col, "musicResponsiveListItemFlexColumnRenderer");
        if (r == null) r = GetDict(col, "musicResponsiveListItemFixedColumnRenderer");
        if (r == null) return string.Empty;

        Dictionary<string, object> text = GetDict(r, "text");
        ArrayList runs = GetList(text, "runs");
        if (runs != null && runs.Count > 0)
        {
            Dictionary<string, object> run0 = runs[0] as Dictionary<string, object>;
            if (run0 != null && run0.ContainsKey("text"))
            {
                return run0["text"] as string;
            }
        }
        return string.Empty;
    }

    private static Dictionary<string, object> GetDict(Dictionary<string, object> dict, string key)
    {
        if (dict != null && dict.ContainsKey(key))
        {
            return dict[key] as Dictionary<string, object>;
        }
        return null;
    }

    private static ArrayList GetList(Dictionary<string, object> dict, string key)
    {
        if (dict != null && dict.ContainsKey(key))
        {
            return dict[key] as ArrayList;
        }
        return null;
    }
}

