using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

class ImportedSkippedTrack
{
    public string Label = "";
    public string Reason = "";
}

class ImportedPlaylistResult
{
    public string Title = "";
    public string Source = "";
    public string Error = "";
    public int SkippedUnavailable = 0;
    public List<ImportedTrackRow> Tracks = new List<ImportedTrackRow>();
}

static class PlaylistUrlImporter
{
    const string BrowserUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36";
    static readonly object _appleTokLock = new object();
    static string _cachedAppleJwt = "";
    static DateTime _appleJwtExpiryUtc = DateTime.MinValue;

    static string HttpGetText(string url, string acceptHeader, Dictionary<string, string> extraHeaders, out string finalUrl, out int statusCode)
    {
        finalUrl = url;
        statusCode = 0;
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
        rq.Method = "GET";
        rq.Timeout = 15000;
        rq.ReadWriteTimeout = 15000;
        rq.UserAgent = BrowserUa;
        rq.AllowAutoRedirect = true;
        rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        if (!string.IsNullOrEmpty(acceptHeader)) rq.Accept = acceptHeader;
        if (extraHeaders != null)
        {
            foreach (KeyValuePair<string, string> kv in extraHeaders)
                rq.Headers[kv.Key] = kv.Value;
        }
        try
        {
            using (HttpWebResponse rp = (HttpWebResponse)rq.GetResponse())
            {
                statusCode = (int)rp.StatusCode;
                if (rp.ResponseUri != null) finalUrl = rp.ResponseUri.ToString();
                using (Stream st = rp.GetResponseStream())
                using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
        }
        catch (WebException wex)
        {
            HttpWebResponse errRp = wex.Response as HttpWebResponse;
            if (errRp != null) statusCode = (int)errRp.StatusCode;
            return null;
        }
    }

    static IList ListProp(Dictionary<string, object> d, string key)
    {
        object v;
        if (d != null && d.TryGetValue(key, out v))
            return v as IList;
        return null;
    }

    public static string DetectProvider(string input)
    {
        string lower = (input ?? "").Trim().ToLowerInvariant();
        if (lower.Contains("spotify.com") || lower.StartsWith("spotify:")) return "Spotify";
        if (lower.Contains("music.apple.com") || lower.StartsWith("pl.")) return "Apple Music";
        if (lower.Contains("deezer.com") || lower.Contains("deezer.page.link")) return "Deezer";
        if (lower.Contains("tidal.com")) return "Tidal";
        if (lower.Contains("music.amazon.")) return "Amazon Music";
        if (lower.Contains("youtube.com") || lower.Contains("youtu.be") ||
            lower.StartsWith("vl", StringComparison.OrdinalIgnoreCase) ||
            lower.StartsWith("pl", StringComparison.OrdinalIgnoreCase) ||
            lower.StartsWith("olak", StringComparison.OrdinalIgnoreCase))
            return "YouTube Music";
        return "";
    }

    public static ImportedPlaylistResult ImportFromProvider(string provider, string input)
    {
        string trimmed = (input ?? "").Trim();
        if (string.IsNullOrEmpty(trimmed))
            return new ImportedPlaylistResult { Error = "Please paste a playlist or album link." };

        string target = provider;
        if (string.IsNullOrEmpty(target)) target = DetectProvider(trimmed);
        if (string.IsNullOrEmpty(target)) target = "YouTube Music";

        if (string.Equals(target, "Spotify", StringComparison.OrdinalIgnoreCase)) return ImportSpotify(trimmed);
        if (string.Equals(target, "Apple Music", StringComparison.OrdinalIgnoreCase)) return ImportAppleMusic(trimmed);
        if (string.Equals(target, "Deezer", StringComparison.OrdinalIgnoreCase)) return ImportDeezer(trimmed);
        if (string.Equals(target, "Tidal", StringComparison.OrdinalIgnoreCase)) return ImportTidal(trimmed);
        if (string.Equals(target, "Amazon Music", StringComparison.OrdinalIgnoreCase)) return ImportAmazonMusic(trimmed);
        return ImportYouTubeMusic(trimmed);
    }

    public static ImportedPlaylistResult ImportSpotify(string input)
    {
        ImportedPlaylistResult res = new ImportedPlaylistResult { Source = "Spotify" };
        string type = null, id = null;

        Match mPl = Regex.Match(input, @"spotify\.com/(?:[a-zA-Z0-9_-]+/)?playlist/([a-zA-Z0-9]+)");
        if (mPl.Success) { type = "playlist"; id = mPl.Groups[1].Value; }
        else
        {
            Match mAl = Regex.Match(input, @"spotify\.com/(?:[a-zA-Z0-9_-]+/)?album/([a-zA-Z0-9]+)");
            if (mAl.Success) { type = "album"; id = mAl.Groups[1].Value; }
            else
            {
                Match mUri = Regex.Match(input, @"spotify:(playlist|album):([a-zA-Z0-9]+)");
                if (mUri.Success) { type = mUri.Groups[1].Value; id = mUri.Groups[2].Value; }
                else if (Regex.IsMatch(input, @"^[a-zA-Z0-9]{22}$")) { type = "playlist"; id = input; }
            }
        }
        if (string.IsNullOrEmpty(id))
        {
            res.Error = "Invalid Spotify playlist or album link.";
            return res;
        }

        string unused;
        int code;
        string html = HttpGetText("https://open.spotify.com/embed/" + type + "/" + id, "text/html", null, out unused, out code);
        if (string.IsNullOrEmpty(html))
        {
            res.Error = code > 0 ? ("Spotify playlist not accessible (HTTP " + code + ").") : "Could not reach Spotify.";
            return res;
        }

        Match nextData = Regex.Match(html, @"<script\s+id=""__NEXT_DATA__""[^>]*>(.*?)</script>", RegexOptions.Singleline);
        if (!nextData.Success)
        {
            res.Error = "Could not parse Spotify embed data.";
            return res;
        }

        try
        {
            JavaScriptSerializer js = Util.NewJson();
            Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(nextData.Groups[1].Value);
            Dictionary<string, object> entity = Util.DictObj(Util.DictObj(Util.DictObj(Util.DictObj(Util.DictObj(root, "props"), "pageProps"), "state"), "data"), "entity");
            if (entity == null)
            {
                res.Error = "Spotify playlist metadata was empty.";
                return res;
            }
            string name = Util.DictStrTrim(entity, "name");
            if (string.IsNullOrEmpty(name)) name = Util.DictStrTrim(entity, "title");
            res.Title = !string.IsNullOrEmpty(name) ? name : "Spotify Import";

            IList list = ListProp(entity, "trackList");
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    Dictionary<string, object> tObj = list[i] as Dictionary<string, object>;
                    if (tObj == null)
                    {
                        res.SkippedUnavailable++;
                        continue;
                    }
                    string title = Util.DictStrTrim(tObj, "title");
                    if (string.IsNullOrEmpty(title))
                    {
                        res.SkippedUnavailable++;
                        continue;
                    }
                    string artist = Util.DictStrTrim(tObj, "subtitle").Replace('\u00A0', ' ');
                    int durSec = 0;
                    object durObj;
                    if (tObj.TryGetValue("duration", out durObj) && durObj != null)
                    {
                        long ms;
                        if (long.TryParse(durObj.ToString(), out ms) && ms > 0) durSec = (int)(ms / 1000);
                    }
                    res.Tracks.Add(new ImportedTrackRow { Title = title, Artist = artist, Dur = durSec });
                }
            }
        }
        catch (Exception ex)
        {
            res.Error = "Failed to parse Spotify playlist: " + ex.Message;
        }
        if (res.Tracks.Count == 0 && string.IsNullOrEmpty(res.Error))
            res.Error = "No tracks found in this Spotify playlist.";
        return res;
    }

    public static ImportedPlaylistResult ImportDeezer(string input)
    {
        ImportedPlaylistResult res = new ImportedPlaylistResult { Source = "Deezer" };
        string url = input;
        if (url.IndexOf("deezer.page.link", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            string redirected;
            int unusedCode;
            HttpGetText(url, "text/html", null, out redirected, out unusedCode);
            if (!string.IsNullOrEmpty(redirected)) url = redirected;
        }

        string kind = null, id = null;
        Match mPl = Regex.Match(url, @"deezer\.com(?:/[a-z]{2})?/playlist/(\d+)", RegexOptions.IgnoreCase);
        if (mPl.Success) { kind = "playlist"; id = mPl.Groups[1].Value; }
        else
        {
            Match mAl = Regex.Match(url, @"deezer\.com(?:/[a-z]{2})?/album/(\d+)", RegexOptions.IgnoreCase);
            if (mAl.Success) { kind = "album"; id = mAl.Groups[1].Value; }
            else if (Regex.IsMatch(url, @"^\d+$")) { kind = "playlist"; id = url; }
        }
        if (string.IsNullOrEmpty(id))
        {
            res.Error = "Invalid Deezer playlist or album link.";
            return res;
        }

        string unused;
        int code;
        string json = HttpGetText("https://api.deezer.com/" + kind + "/" + id, "application/json", null, out unused, out code);
        if (string.IsNullOrEmpty(json))
        {
            res.Error = code > 0 ? ("Deezer API error (HTTP " + code + ").") : "Could not reach Deezer.";
            return res;
        }

        try
        {
            JavaScriptSerializer js = Util.NewJson();
            Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(json);
            if (root != null && root.ContainsKey("error"))
            {
                res.Error = "Deezer playlist not found or is private.";
                return res;
            }
            string title = Util.DictStrTrim(root, "title");
            res.Title = !string.IsNullOrEmpty(title) ? title : "Deezer Import";
            Dictionary<string, object> albumArtist = Util.DictObj(root, "artist");
            string fallbackArtist = Util.DictStrTrim(albumArtist, "name");

            Dictionary<string, object> tracksWrap = Util.DictObj(root, "tracks");
            IList data = ListProp(tracksWrap, "data");
            if (data != null)
            {
                for (int i = 0; i < data.Count; i++)
                {
                    Dictionary<string, object> tObj = data[i] as Dictionary<string, object>;
                    if (tObj == null) continue;
                    string tTitle = Util.DictStrTrim(tObj, "title");
                    if (string.IsNullOrEmpty(tTitle)) continue;
                    string artist = Util.DictStrTrim(Util.DictObj(tObj, "artist"), "name");
                    if (string.IsNullOrEmpty(artist)) artist = fallbackArtist;
                    int durSec = 0;
                    int.TryParse(Util.DictStrTrim(tObj, "duration"), out durSec);
                    res.Tracks.Add(new ImportedTrackRow { Title = tTitle, Artist = artist, Dur = Math.Max(0, durSec) });
                }
            }
        }
        catch (Exception ex)
        {
            res.Error = "Failed to parse Deezer response: " + ex.Message;
        }
        if (res.Tracks.Count == 0 && string.IsNullOrEmpty(res.Error))
            res.Error = "No tracks found in this Deezer " + kind + ".";
        return res;
    }

    internal static string GetAppleMusicToken()
    {
        lock (_appleTokLock)
        {
            if (!string.IsNullOrEmpty(_cachedAppleJwt) && DateTime.UtcNow < _appleJwtExpiryUtc)
                return _cachedAppleJwt;
        }

        string unused;
        int code;
        string html = HttpGetText("https://music.apple.com/browse", "text/html", null, out unused, out code);
        if (string.IsNullOrEmpty(html)) return null;
        Match bm = Regex.Match(html, @"/assets/index[^""'\s]*\.js");
        if (!bm.Success) return null;

        string jsBody = HttpGetText("https://music.apple.com" + bm.Value, "*/*", null, out unused, out code);
        if (string.IsNullOrEmpty(jsBody)) return null;
        Match jm = Regex.Match(jsBody, @"eyJ[A-Za-z0-9_-]{20,}\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+");
        if (!jm.Success) return null;

        lock (_appleTokLock)
        {
            _cachedAppleJwt = jm.Value;
            _appleJwtExpiryUtc = DateTime.UtcNow.AddHours(6);
            return _cachedAppleJwt;
        }
    }

    internal static void InvalidateAppleMusicToken()
    {
        lock (_appleTokLock)
        {
            _cachedAppleJwt = "";
            _appleJwtExpiryUtc = DateTime.MinValue;
        }
    }

    public static ImportedPlaylistResult ImportAppleMusic(string input)
    {
        ImportedPlaylistResult res = new ImportedPlaylistResult { Source = "Apple Music" };
        string storefront = "us";
        string id = null;
        bool isAlbum = false;

        Match mPl = Regex.Match(input, @"music\.apple\.com(?:/([a-z]{2}))?/playlist/(?:[^/]+/)?(pl\.[a-zA-Z0-9_-]+)", RegexOptions.IgnoreCase);
        if (mPl.Success)
        {
            if (!string.IsNullOrEmpty(mPl.Groups[1].Value)) storefront = mPl.Groups[1].Value.ToLowerInvariant();
            id = mPl.Groups[2].Value;
        }
        else
        {
            Match mAl = Regex.Match(input, @"music\.apple\.com(?:/([a-z]{2}))?/album/(?:[^/]+/)?(\d+)", RegexOptions.IgnoreCase);
            if (mAl.Success)
            {
                if (!string.IsNullOrEmpty(mAl.Groups[1].Value)) storefront = mAl.Groups[1].Value.ToLowerInvariant();
                id = mAl.Groups[2].Value;
                isAlbum = true;
            }
            else
            {
                Match mDirect = Regex.Match(input, @"(pl\.[a-zA-Z0-9_-]+)");
                if (mDirect.Success) id = mDirect.Groups[1].Value;
            }
        }
        if (string.IsNullOrEmpty(id))
        {
            res.Error = "Invalid Apple Music playlist or album link.";
            return res;
        }

        string token = GetAppleMusicToken();
        if (string.IsNullOrEmpty(token))
        {
            res.Error = "Could not obtain Apple Music public catalog token.";
            return res;
        }

        Dictionary<string, string> hdr = new Dictionary<string, string>();
        hdr["Authorization"] = "Bearer " + token;
        hdr["Origin"] = "https://music.apple.com";

        string endpoint = isAlbum
            ? ("https://api.music.apple.com/v1/catalog/" + storefront + "/albums/" + id)
            : ("https://api.music.apple.com/v1/catalog/" + storefront + "/playlists/" + id);
        string unused;
        int code;
        string metaJson = HttpGetText(endpoint, "application/json", hdr, out unused, out code);
        if (string.IsNullOrEmpty(metaJson))
        {
            res.Error = code > 0 ? ("Apple Music item not found (HTTP " + code + ").") : "Could not reach Apple Music.";
            return res;
        }

        try
        {
            JavaScriptSerializer js = Util.NewJson();
            Dictionary<string, object> metaRoot = js.Deserialize<Dictionary<string, object>>(metaJson);
            IList metaData = ListProp(metaRoot, "data");
            Dictionary<string, object> entity = (metaData != null && metaData.Count > 0) ? metaData[0] as Dictionary<string, object> : null;
            Dictionary<string, object> attr = Util.DictObj(entity, "attributes");
            string name = Util.DictStrTrim(attr, "name");
            res.Title = !string.IsNullOrEmpty(name) ? name : "Apple Music Import";

            IList initialTracks = null;
            if (isAlbum)
                initialTracks = ListProp(Util.DictObj(Util.DictObj(entity, "relationships"), "tracks"), "data");

            if (isAlbum && initialTracks != null && initialTracks.Count > 0)
            {
                AppendAppleTracks(res.Tracks, initialTracks);
            }
            else
            {
                string nextUrl = endpoint + "/tracks?limit=100";
                int guard = 0;
                while (!string.IsNullOrEmpty(nextUrl) && guard++ < 25)
                {
                    if (nextUrl.StartsWith("/")) nextUrl = "https://api.music.apple.com" + nextUrl;
                    string pageJson = HttpGetText(nextUrl, "application/json", hdr, out unused, out code);
                    if (string.IsNullOrEmpty(pageJson)) break;
                    Dictionary<string, object> pageRoot = js.Deserialize<Dictionary<string, object>>(pageJson);
                    IList dataArr = ListProp(pageRoot, "data");
                    if (dataArr == null || dataArr.Count == 0) break;
                    AppendAppleTracks(res.Tracks, dataArr);
                    nextUrl = Util.DictStrTrim(pageRoot, "next");
                }
            }
        }
        catch (Exception ex)
        {
            res.Error = "Failed to parse Apple Music data: " + ex.Message;
        }
        if (res.Tracks.Count == 0 && string.IsNullOrEmpty(res.Error))
            res.Error = "No tracks found in this Apple Music link.";
        return res;
    }

    static void AppendAppleTracks(List<ImportedTrackRow> dest, IList dataArr)
    {
        for (int i = 0; i < dataArr.Count; i++)
        {
            Dictionary<string, object> item = dataArr[i] as Dictionary<string, object>;
            Dictionary<string, object> tAttr = Util.DictObj(item, "attributes");
            if (tAttr == null) continue;
            string title = Util.DictStrTrim(tAttr, "name");
            if (string.IsNullOrEmpty(title)) continue;
            string artist = Util.DictStrTrim(tAttr, "artistName");
            string album = Util.DictStrTrim(tAttr, "albumName");
            int durSec = 0;
            long ms;
            if (long.TryParse(Util.DictStrTrim(tAttr, "durationInMillis"), out ms) && ms > 0)
                durSec = (int)(ms / 1000);
            dest.Add(new ImportedTrackRow { Title = title, Artist = artist, Album = album, Dur = durSec });
        }
    }

    public static ImportedPlaylistResult ImportTidal(string input)
    {
        ImportedPlaylistResult res = new ImportedPlaylistResult { Source = "Tidal" };
        string kind = null, id = null;
        Match mPl = Regex.Match(input, @"tidal\.com(?:/browse)?/playlist/([a-f0-9-]+)", RegexOptions.IgnoreCase);
        if (mPl.Success) { kind = "playlists"; id = mPl.Groups[1].Value; }
        else
        {
            Match mAl = Regex.Match(input, @"tidal\.com(?:/browse)?/album/(\d+)", RegexOptions.IgnoreCase);
            if (mAl.Success) { kind = "albums"; id = mAl.Groups[1].Value; }
        }
        if (string.IsNullOrEmpty(id))
        {
            res.Error = "Invalid Tidal playlist or album link.";
            return res;
        }

        string unused;
        int code;
        string html = HttpGetText("https://embed.tidal.com/" + kind + "/" + id, "text/html", null, out unused, out code);
        if (string.IsNullOrEmpty(html))
        {
            res.Error = code > 0 ? ("Tidal embed not found (HTTP " + code + ").") : "Could not reach Tidal.";
            return res;
        }

        Match ogTitle = Regex.Match(html, @"<meta\s+property=""og:title""\s+content=""([^""]+)""", RegexOptions.IgnoreCase);
        res.Title = ogTitle.Success ? WebUtility.HtmlDecode(ogTitle.Groups[1].Value).Trim() : "Tidal Import";

        Match nextData = Regex.Match(html, @"<script\s+id=""__NEXT_DATA__""[^>]*>(.*?)</script>", RegexOptions.Singleline);
        if (nextData.Success)
        {
            try
            {
                JavaScriptSerializer js = Util.NewJson();
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(nextData.Groups[1].Value);
                Dictionary<string, object> pp = Util.DictObj(Util.DictObj(root, "props"), "pageProps");
                IList trackList = ListProp(Util.DictObj(pp, "playlist"), "tracks") ?? ListProp(Util.DictObj(pp, "album"), "tracks") ?? ListProp(pp, "tracks");
                if (trackList != null)
                {
                    for (int i = 0; i < trackList.Count; i++)
                    {
                        Dictionary<string, object> tObj = trackList[i] as Dictionary<string, object>;
                        if (tObj == null) continue;
                        string title = Util.DictStrTrim(tObj, "title");
                        if (string.IsNullOrEmpty(title)) continue;
                        string artist = "";
                        IList arts = ListProp(tObj, "artists");
                        if (arts != null && arts.Count > 0)
                            artist = Util.DictStrTrim(arts[0] as Dictionary<string, object>, "name");
                        if (string.IsNullOrEmpty(artist))
                            artist = Util.DictStrTrim(Util.DictObj(tObj, "artist"), "name");
                        int durSec = 0;
                        int.TryParse(Util.DictStrTrim(tObj, "duration"), out durSec);
                        res.Tracks.Add(new ImportedTrackRow { Title = title, Artist = artist, Dur = Math.Max(0, durSec) });
                    }
                }
            }
            catch (Exception ex)
            {
                res.Error = "Failed to parse Tidal embed: " + ex.Message;
            }
        }
        if (res.Tracks.Count == 0 && string.IsNullOrEmpty(res.Error))
            res.Error = "No tracks found in this Tidal link.";
        return res;
    }

    public static ImportedPlaylistResult ImportAmazonMusic(string input)
    {
        ImportedPlaylistResult res = new ImportedPlaylistResult { Source = "Amazon Music" };
        string url = input.Trim();
        if (url.StartsWith("music.amazon.", StringComparison.OrdinalIgnoreCase)) url = "https://" + url;
        if (url.IndexOf("music.amazon.", StringComparison.OrdinalIgnoreCase) < 0)
        {
            res.Error = "Invalid Amazon Music playlist or album link.";
            return res;
        }

        string unused;
        int code;
        string html = HttpGetText(url, "text/html", null, out unused, out code);
        if (string.IsNullOrEmpty(html))
        {
            res.Error = code > 0 ? ("Amazon Music page not found (HTTP " + code + ").") : "Could not reach Amazon Music.";
            return res;
        }

        Match ld = Regex.Match(html, @"<script\s+type=""application/ld\+json"">(.*?)</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (ld.Success)
        {
            try
            {
                JavaScriptSerializer js = Util.NewJson();
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(ld.Groups[1].Value);
                string title = Util.DictStrTrim(root, "name");
                res.Title = !string.IsNullOrEmpty(title) ? title : "Amazon Music Import";
                IList trackList = ListProp(root, "trackList") ?? ListProp(root, "tracks") ?? ListProp(root, "itemListElement");
                if (trackList != null)
                {
                    for (int i = 0; i < trackList.Count; i++)
                    {
                        Dictionary<string, object> tObj = trackList[i] as Dictionary<string, object>;
                        if (tObj == null) continue;
                        string name = Util.DictStrTrim(tObj, "name");
                        if (string.IsNullOrEmpty(name)) continue;
                        string artist = Util.DictStrTrim(Util.DictObj(tObj, "byArtist"), "name");
                        if (string.IsNullOrEmpty(artist)) artist = Util.DictStrTrim(tObj, "artist");
                        res.Tracks.Add(new ImportedTrackRow { Title = name, Artist = artist });
                    }
                }
            }
            catch (Exception ex)
            {
                res.Error = "Failed to parse Amazon Music page: " + ex.Message;
            }
        }
        if (res.Tracks.Count == 0 && string.IsNullOrEmpty(res.Error))
            res.Error = "No tracks found in this Amazon Music link.";
        return res;
    }

    public static ImportedPlaylistResult ImportYouTubeMusic(string input)
    {
        ImportedPlaylistResult res = new ImportedPlaylistResult { Source = "YouTube Music" };
        string bid = input.Trim();
        Match listMatch = Regex.Match(bid, @"[?&]list=([A-Za-z0-9_-]+)");
        Match browseMatch = Regex.Match(bid, @"/browse/(VL[A-Za-z0-9_-]+|MPRE[A-Za-z0-9_-]+)", RegexOptions.IgnoreCase);
        if (listMatch.Success) bid = listMatch.Groups[1].Value;
        else if (browseMatch.Success) bid = browseMatch.Groups[1].Value;
        else if (Regex.IsMatch(bid, @"^[A-Za-z0-9_-]{12,}$") == false)
        {
            res.Error = "Invalid YouTube / YouTube Music playlist link.";
            return res;
        }
        if (!bid.StartsWith("VL", StringComparison.OrdinalIgnoreCase) &&
            !bid.StartsWith("MPRE", StringComparison.OrdinalIgnoreCase) &&
            (bid.StartsWith("PL", StringComparison.OrdinalIgnoreCase) ||
             bid.StartsWith("OLAK", StringComparison.OrdinalIgnoreCase) ||
             bid.StartsWith("RD", StringComparison.OrdinalIgnoreCase)))
            bid = "VL" + bid;

        string resolvedTitle = null;
        bool anyOk;
        List<OnlineItem> items = MetrolistBrowse.FetchPlaylistPageSync(bid, 10, out resolvedTitle, out anyOk);
        res.Title = !string.IsNullOrEmpty(resolvedTitle) ? resolvedTitle : "YouTube Music Import";
        if (items != null && items.Count > 0)
        {
            for (int i = 0; i < items.Count; i++)
            {
                OnlineItem oi = items[i];
                if (oi == null || string.IsNullOrEmpty(oi.Id)) continue;
                res.Tracks.Add(new ImportedTrackRow
                {
                    Title = oi.Title ?? "",
                    Artist = oi.Uploader ?? "",
                    Album = oi.Album ?? "",
                    Url = "https://music.youtube.com/watch?v=" + oi.Id,
                    Dur = oi.Dur
                });
            }
        }
        else
        {
            List<HomeSectionData> sections = null;
            using (ManualResetEvent done = new ManualResetEvent(false))
            {
                MetrolistBrowse.FetchBrowsePage(bid, "", res.Title, delegate(string ttl, List<HomeSectionData> secs)
                {
                    if (!string.IsNullOrEmpty(ttl)) resolvedTitle = ttl;
                    sections = secs;
                    done.Set();
                });
                done.WaitOne(16000);
            }
            if (!string.IsNullOrEmpty(resolvedTitle)) res.Title = resolvedTitle;
            if (sections != null)
            {
                for (int si = 0; si < sections.Count; si++)
                {
                    HomeSectionData sec = sections[si];
                    if (sec == null || sec.Songs == null) continue;
                    for (int k = 0; k < sec.Songs.Count; k++)
                    {
                        OnlineItem oi = sec.Songs[k];
                        if (oi == null || string.IsNullOrEmpty(oi.Id)) continue;
                        res.Tracks.Add(new ImportedTrackRow
                        {
                            Title = oi.Title ?? "",
                            Artist = oi.Uploader ?? "",
                            Album = oi.Album ?? "",
                            Url = "https://music.youtube.com/watch?v=" + oi.Id,
                            Dur = oi.Dur
                        });
                    }
                }
            }
        }
        if (res.Tracks.Count == 0)
            res.Error = "No public tracks found at this YouTube Music link.";
        return res;
    }

    public static bool ImportForeignAppBackup(
        string zipPath,
        out List<ImportedTrackRow> likedRows,
        out Dictionary<string, List<ImportedTrackRow>> importedPlaylists,
        out string summary)
    {
        likedRows = new List<ImportedTrackRow>();
        importedPlaylists = new Dictionary<string, List<ImportedTrackRow>>(StringComparer.OrdinalIgnoreCase);
        summary = "";
        if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath)) return false;

        try
        {
            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string lower = entry.FullName.ToLowerInvariant();
                    if (lower.EndsWith(".m3u") || lower.EndsWith(".m3u8"))
                    {
                        string content;
                        using (StreamReader sr = new StreamReader(entry.Open(), Encoding.UTF8))
                            content = sr.ReadToEnd();
                        List<ImportedTrackRow> rows = PlaylistFileParser.ParseM3uText(content);
                        if (rows.Count > 0)
                            importedPlaylists[Path.GetFileNameWithoutExtension(entry.Name)] = rows;
                    }
                    else if (lower.EndsWith(".csv") || lower.EndsWith(".tsv"))
                    {
                        string content;
                        using (StreamReader sr = new StreamReader(entry.Open(), Encoding.UTF8))
                            content = sr.ReadToEnd();
                        char delim = lower.EndsWith(".tsv") ? '\t' : ',';
                        List<string[]> grid = PlaylistFileParser.ParseDelimitedText(content, delim);
                        CsvColumnMapping map = PlaylistFileParser.GuessMapping(grid);
                        List<ImportedTrackRow> rows = PlaylistFileParser.ExtractCsvTracks(grid, map);
                        if (rows.Count > 0)
                        {
                            string baseName = Path.GetFileNameWithoutExtension(entry.Name);
                            if (baseName.IndexOf("like", StringComparison.OrdinalIgnoreCase) >= 0)
                                likedRows.AddRange(rows);
                            else
                                importedPlaylists[baseName] = rows;
                        }
                    }
                    else if (lower.EndsWith(".json"))
                    {
                        string content;
                        using (StreamReader sr = new StreamReader(entry.Open(), Encoding.UTF8))
                            content = sr.ReadToEnd();
                        TryExtractForeignJsonBackup(entry.Name, content, likedRows, importedPlaylists);
                    }
                    else if (entry.Name.Equals("playlists.txt", StringComparison.OrdinalIgnoreCase))
                    {
                        string content;
                        using (StreamReader sr = new StreamReader(entry.Open(), Encoding.UTF8))
                            content = sr.ReadToEnd();
                        TryExtractMetrolistPlaylistsTxt(content, likedRows, importedPlaylists);
                    }
                }
            }

            int totalTracks = likedRows.Count;
            foreach (KeyValuePair<string, List<ImportedTrackRow>> kv in importedPlaylists)
                totalTracks += kv.Value.Count;

            if (totalTracks == 0)
            {
                summary = "No importable playlists or liked songs were found inside this backup archive.";
                return false;
            }
            summary = string.Format("Found {0} playlist(s) and {1} liked track entries.", importedPlaylists.Count, likedRows.Count);
            return true;
        }
        catch (Exception ex)
        {
            summary = "Could not read archive: " + ex.Message;
            return false;
        }
    }

    static void TryExtractForeignJsonBackup(
        string fileName,
        string content,
        List<ImportedTrackRow> likedRows,
        Dictionary<string, List<ImportedTrackRow>> importedPlaylists)
    {
        if (string.IsNullOrWhiteSpace(content)) return;
        try
        {
            JavaScriptSerializer js = Util.NewJson();
            object parsed = js.DeserializeObject(content);
            Dictionary<string, object> dict = parsed as Dictionary<string, object>;
            if (dict != null)
            {
                IList pls = ListProp(dict, "playlists");
                if (pls != null)
                {
                    for (int i = 0; i < pls.Count; i++)
                    {
                        Dictionary<string, object> po = pls[i] as Dictionary<string, object>;
                        if (po == null) continue;
                        string pname = Util.DictStrTrim(po, "name");
                        if (string.IsNullOrEmpty(pname)) pname = Util.DictStrTrim(po, "title");
                        if (string.IsNullOrEmpty(pname)) pname = "Imported Playlist " + (i + 1);
                        List<ImportedTrackRow> trs = PlaylistFileParser.ParseJsonTrackArray(ListProp(po, "tracks") ?? ListProp(po, "songs"));
                        if (trs.Count > 0) importedPlaylists[pname] = trs;
                    }
                }
                IList likes = ListProp(dict, "likes") ?? ListProp(dict, "likedSongs") ?? ListProp(dict, "favorites");
                if (likes != null)
                    likedRows.AddRange(PlaylistFileParser.ParseJsonTrackArray(likes));
                IList tracks = ListProp(dict, "tracks") ?? ListProp(dict, "songs");
                if (tracks != null && pls == null)
                {
                    List<ImportedTrackRow> rows = PlaylistFileParser.ParseJsonTrackArray(tracks);
                    if (rows.Count > 0)
                        importedPlaylists[Path.GetFileNameWithoutExtension(fileName)] = rows;
                }
            }
            else if (parsed is IList)
            {
                List<ImportedTrackRow> rows = PlaylistFileParser.ParseJsonTrackArray(parsed as IList);
                if (rows.Count > 0)
                    importedPlaylists[Path.GetFileNameWithoutExtension(fileName)] = rows;
            }
        }
        catch { }
    }

    static void TryExtractMetrolistPlaylistsTxt(
        string content,
        List<ImportedTrackRow> likedRows,
        Dictionary<string, List<ImportedTrackRow>> importedPlaylists)
    {
        if (string.IsNullOrEmpty(content)) return;
        string curName = "";
        bool isLiked = false;
        foreach (string rawLine in content.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (line.StartsWith("PLAYLIST:", StringComparison.OrdinalIgnoreCase))
            {
                curName = line.Substring(9).Trim();
                isLiked = curName.Equals("Liked Songs", StringComparison.OrdinalIgnoreCase) || curName.Equals("Liked", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (line.StartsWith("COVER:", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.IsNullOrEmpty(curName)) continue;

            ImportedTrackRow r = new ImportedTrackRow();
            if (line.StartsWith("yt:", StringComparison.OrdinalIgnoreCase))
            {
                string id = line.Substring(3).Trim();
                if (id.Length == 11) r.Url = "https://music.youtube.com/watch?v=" + id;
            }
            else if (File.Exists(line))
            {
                r.Url = line;
                r.Title = Path.GetFileNameWithoutExtension(line);
            }
            if (string.IsNullOrEmpty(r.Url) && string.IsNullOrEmpty(r.Title)) continue;
            if (isLiked) likedRows.Add(r);
            else
            {
                List<ImportedTrackRow> target;
                if (!importedPlaylists.TryGetValue(curName, out target))
                {
                    target = new List<ImportedTrackRow>();
                    importedPlaylists[curName] = target;
                }
                target.Add(r);
            }
        }
    }
}
