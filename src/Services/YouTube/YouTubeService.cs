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

public static class YouTubeService
{
    private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
    private static string _cachedVisitorData = null;

    static YouTubeService()
    {
        try
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
        }
        catch { }
    }

    public static string GetVisitorData()
    {
        if (!string.IsNullOrEmpty(_cachedVisitorData))
        {
            return _cachedVisitorData;
        }

        try
        {
            using (WebClient wc = new WebClient())
            {
                wc.Headers["User-Agent"] = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0";
                wc.Headers["Accept-Language"] = "en-US,en;q=0.9";
                string html = wc.DownloadString("https://music.youtube.com/");
                Match m = Regex.Match(html, "\"(?:VISITOR_DATA|visitorData)\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success)
                {
                    _cachedVisitorData = m.Groups[1].Value;
                }
            }
        }
        catch { }
        return _cachedVisitorData;
    }

    public static List<YouTubeSongItem> SearchSongs(string query)
    {
        string token;
        return SearchSongs(query, out token);
    }

    public static List<YouTubeSongItem> SearchSongs(string query, out string continuationToken)
    {
        continuationToken = null;
        List<YouTubeSongItem> list = new List<YouTubeSongItem>();
        if (string.IsNullOrEmpty(query)) return list;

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
                                  "\"query\":\"" + EscapeJsonString(query) + "\"," +
                                  "\"params\":\"EgWKAQIIAWoKEAkQBRAKEAMQBA%3D%3D\"}";

                StringContent content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                HttpResponseMessage response = client.PostAsync("https://music.youtube.com/youtubei/v1/search?prettyPrint=false", content).Result;
                response.EnsureSuccessStatusCode();

                string responseString = response.Content.ReadAsStringAsync().Result;
                Dictionary<string, object> root = Serializer.Deserialize<Dictionary<string, object>>(responseString);

                Dictionary<string, object> respContext = GetDict(root, "responseContext");
                if (respContext != null && respContext.ContainsKey("visitorData"))
                {
                    string v = respContext["visitorData"] as string;
                    if (!string.IsNullOrEmpty(v)) _cachedVisitorData = v;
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
                                  "\"continuation\":\"" + EscapeJsonString(continuationToken) + "\"}";

                StringContent content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                HttpResponseMessage response = client.PostAsync("https://music.youtube.com/youtubei/v1/search?prettyPrint=false", content).Result;
                response.EnsureSuccessStatusCode();

                string responseString = response.Content.ReadAsStringAsync().Result;
                Dictionary<string, object> root = Serializer.Deserialize<Dictionary<string, object>>(responseString);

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

    public static string ResolveAudioStreamUrl(string videoId)
    {
        if (string.IsNullOrEmpty(videoId)) return null;

        // 1. ANDROID_VR 1.65.10 (direct fast unencrypted stream without requiring HTML scrape)
        string url = QueryStreamWithAndroidVr(videoId);
        if (!string.IsNullOrEmpty(url)) return url;

        // 2. VISIONOS 0.1 fallback
        string visitorData = GetVisitorData();
        url = QueryStreamWithVisionOs(videoId, visitorData);
        return url;
    }

    public static bool DownloadAudio(string videoId, string targetDir, out string finalPath, out string error)
    {
        finalPath = null;
        error = null;

        try
        {
            if (string.IsNullOrEmpty(videoId)) { error = "Invalid video id"; return false; }
            Directory.CreateDirectory(targetDir);

            string streamUrl = ResolveAudioStreamUrl(videoId);
            if (string.IsNullOrEmpty(streamUrl))
            {
                error = "Could not resolve audio stream URL.";
                return false;
            }

            string ext = streamUrl.Contains("mime=audio%2Fwebm") || streamUrl.Contains("mime=audio/webm") ? ".webm" : ".m4a";
            string targetFile = Path.Combine(targetDir, videoId + ext);
            string partFile = targetFile + ".part";

            if (File.Exists(targetFile))
            {
                finalPath = targetFile;
                return true;
            }

            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(streamUrl);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
            req.Timeout = 60000;
            req.ReadWriteTimeout = 60000;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream inStream = resp.GetResponseStream())
            using (FileStream outStream = new FileStream(partFile, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] buffer = new byte[65536];
                int bytesRead;
                while ((bytesRead = inStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    outStream.Write(buffer, 0, bytesRead);
                }
            }

            if (File.Exists(targetFile)) File.Delete(targetFile);
            File.Move(partFile, targetFile);

            finalPath = targetFile;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string QueryStreamWithVisionOs(string videoId, string visitorData)
    {
        try
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://music.youtube.com/youtubei/v1/player?prettyPrint=false");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.UserAgent = "Mozilla/5.0 (Macintosh; Intel Mac OS X 14_6) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.5 Safari/605.1.15";
            req.Referer = "https://music.youtube.com/";
            req.Headers["Origin"] = "https://music.youtube.com";
            req.Headers["X-YouTube-Client-Name"] = "101";
            req.Headers["X-YouTube-Client-Version"] = "0.1";
            req.Headers["X-Goog-Api-Format-Version"] = "1";
            req.Headers["Accept-Language"] = "en-US,en;q=0.9";
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;

            if (!string.IsNullOrEmpty(visitorData))
            {
                req.Headers["X-Goog-Visitor-Id"] = visitorData;
            }

            Dictionary<string, object> clientContext = new Dictionary<string, object>();
            clientContext["clientName"] = "VISIONOS";
            clientContext["clientVersion"] = "0.1";
            clientContext["osName"] = "VISION_OS";
            clientContext["osVersion"] = "1.3";
            clientContext["deviceMake"] = "Apple";
            clientContext["deviceModel"] = "RealityDevice14,1";
            clientContext["platform"] = "MOBILE";
            clientContext["hl"] = "en";
            clientContext["gl"] = MetrolistBrowse.UserCountryCode();
            if (!string.IsNullOrEmpty(visitorData)) clientContext["visitorData"] = visitorData;

            Dictionary<string, object> context = new Dictionary<string, object>();
            context["client"] = clientContext;

            Dictionary<string, object> body = new Dictionary<string, object>();
            body["videoId"] = videoId;
            body["contentCheckOk"] = true;
            body["racyCheckOk"] = true;
            body["context"] = context;

            string jsonStr = Serializer.Serialize(body);
            byte[] bytes = Encoding.UTF8.GetBytes(jsonStr);
            req.ContentLength = bytes.Length;

            using (Stream stream = req.GetRequestStream())
            {
                stream.Write(bytes, 0, bytes.Length);
            }

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string respText = reader.ReadToEnd();
                return ExtractBestAudioUrl(respText);
            }
        }
        catch
        {
            return null;
        }
    }

    private static string QueryStreamWithAndroidVr(string videoId)
    {
        try
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://music.youtube.com/youtubei/v1/player?prettyPrint=false");
            req.Method = "POST";
            req.ContentType = "application/json";
            req.UserAgent = "com.google.android.apps.youtube.vr.oculus/1.65.10 (Linux; U; Android 12L; eureka-user Build/SQ3A.220605.009.A1) gzip";
            req.Referer = "https://music.youtube.com/";
            req.Headers["Origin"] = "https://music.youtube.com";
            req.Headers["X-YouTube-Client-Name"] = "28";
            req.Headers["X-YouTube-Client-Version"] = "1.65.10";
            req.Headers["X-Goog-Api-Format-Version"] = "1";
            req.Headers["Accept-Language"] = "en-US,en;q=0.9";
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;

            Dictionary<string, object> clientContext = new Dictionary<string, object>();
            clientContext["clientName"] = "ANDROID_VR";
            clientContext["clientVersion"] = "1.65.10";
            clientContext["osName"] = "Android";
            clientContext["osVersion"] = "12L";
            clientContext["deviceMake"] = "Oculus";
            clientContext["deviceModel"] = "Quest 3";
            clientContext["androidSdkVersion"] = "32";
            clientContext["hl"] = "en";
            clientContext["gl"] = MetrolistBrowse.UserCountryCode();

            Dictionary<string, object> context = new Dictionary<string, object>();
            context["client"] = clientContext;

            Dictionary<string, object> body = new Dictionary<string, object>();
            body["videoId"] = videoId;
            body["contentCheckOk"] = true;
            body["racyCheckOk"] = true;
            body["context"] = context;

            string jsonStr = Serializer.Serialize(body);
            byte[] bytes = Encoding.UTF8.GetBytes(jsonStr);
            req.ContentLength = bytes.Length;

            using (Stream stream = req.GetRequestStream())
            {
                stream.Write(bytes, 0, bytes.Length);
            }

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                string respText = reader.ReadToEnd();
                return ExtractBestAudioUrl(respText);
            }
        }
        catch
        {
            return null;
        }
    }

    private static string ExtractBestAudioUrl(string responseJson)
    {
        try
        {
            Dictionary<string, object> root = Serializer.Deserialize<Dictionary<string, object>>(responseJson);
            if (root == null || !root.ContainsKey("streamingData")) return null;

            Dictionary<string, object> streamingData = GetDict(root, "streamingData");
            if (streamingData == null || !streamingData.ContainsKey("adaptiveFormats")) return null;

            ArrayList formatsList = GetList(streamingData, "adaptiveFormats");
            if (formatsList == null) return null;

            string bestUrl = null;
            int highestBitrate = 0;

            foreach (object item in formatsList)
            {
                Dictionary<string, object> dict = item as Dictionary<string, object>;
                if (dict == null) continue;

                string mime = dict.ContainsKey("mimeType") ? dict["mimeType"] as string : "";
                if (!mime.StartsWith("audio/")) continue;

                int bitrate = dict.ContainsKey("bitrate") ? Convert.ToInt32(dict["bitrate"]) : 0;
                string url = dict.ContainsKey("url") ? dict["url"] as string : null;

                if (!string.IsNullOrEmpty(url))
                {
                    if (bitrate > highestBitrate)
                    {
                        highestBitrate = bitrate;
                        bestUrl = url;
                    }
                }
            }

            return bestUrl;
        }
        catch
        {
            return null;
        }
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

    private static string ExtractChannelId(Dictionary<string, object> col)
    {
        Dictionary<string, object> r = GetDict(col, "musicResponsiveListItemFlexColumnRenderer");
        if (r == null) return string.Empty;

        Dictionary<string, object> text = GetDict(r, "text");
        ArrayList runs = GetList(text, "runs");
        if (runs != null)
        {
            foreach (object runObj in runs)
            {
                Dictionary<string, object> run = runObj as Dictionary<string, object>;
                if (run != null)
                {
                    Dictionary<string, object> nav = GetDict(run, "navigationEndpoint");
                    Dictionary<string, object> be = GetDict(nav, "browseEndpoint");
                    if (be != null && be.ContainsKey("browseId"))
                    {
                        string bid = be["browseId"] as string;
                        if (!string.IsNullOrEmpty(bid)) return bid;
                    }
                }
            }
        }
        return string.Empty;
    }

    private static List<string> ExtractAllRuns(Dictionary<string, object> col)
    {
        List<string> list = new List<string>();
        Dictionary<string, object> r = GetDict(col, "musicResponsiveListItemFlexColumnRenderer");
        if (r == null) return list;

        Dictionary<string, object> text = GetDict(r, "text");
        ArrayList runs = GetList(text, "runs");
        if (runs != null)
        {
            foreach (object runObj in runs)
            {
                Dictionary<string, object> run = runObj as Dictionary<string, object>;
                if (run != null && run.ContainsKey("text"))
                {
                    string t = run["text"] as string;
                    if (!string.IsNullOrEmpty(t) && t != " • ")
                    {
                        list.Add(t);
                    }
                }
            }
        }
        return list;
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

    private static string EscapeJsonString(string s)
    {
        if (s == null) return "";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
    }
}

