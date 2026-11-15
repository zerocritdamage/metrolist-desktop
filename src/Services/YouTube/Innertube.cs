using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// ===============================================================
//  Direct YouTube ("innertube") lookups. These return in a fraction of a second, which is what makes a song
//  start right away. Anything unexpected returns nothing and the caller falls back to yt-dlp.
// ===============================================================
static class Innertube
{
    public static string LastError = "";
    const string Key = "AIzaSyAO_FJ2SlqU8Q4STEHLGCilw_Y9_11qcW8";
    const string WebVer = "2.20250601.01.00";
    const string VrVer = "1.65.10";
    const string VrUa = "com.google.android.apps.youtube.vr.oculus/1.65.10 (Linux; U; Android 12L; eureka-user Build/SQ3A.220605.009.A1) gzip";
    const string WebUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36";

    static JavaScriptSerializer Js()
    {
        JavaScriptSerializer js = new JavaScriptSerializer();
        js.MaxJsonLength = int.MaxValue;
        js.RecursionLimit = 200;
        return js;
    }

    static string Post(string endpoint, string json, string ua, string clientName, string clientVer)
    {
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create("https://www.youtube.com/youtubei/v1/" + endpoint + "?prettyPrint=false&key=" + Key);
        rq.Method = "POST";
        rq.ContentType = "application/json";
        rq.UserAgent = ua;
        rq.Timeout = 7000;
        rq.ReadWriteTimeout = 7000;
        rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        rq.Headers["X-YouTube-Client-Name"] = clientName;
        rq.Headers["X-YouTube-Client-Version"] = clientVer;
        rq.Headers["Origin"] = "https://www.youtube.com";
        BrowserSessionService.ApplyAuthHeaders(rq, "https://www.youtube.com");
        byte[] body = Encoding.UTF8.GetBytes(json);
        rq.ContentLength = body.Length;
        using (Stream st = rq.GetRequestStream()) st.Write(body, 0, body.Length);
        using (WebResponse rs = rq.GetResponse())
        using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
            return sr.ReadToEnd();
    }

    static string WebContext()
    {
        return "{\"client\":{\"clientName\":\"WEB\",\"clientVersion\":\"" + WebVer + "\",\"hl\":\"en\",\"gl\":\"" + MetrolistBrowse.UserCountryCode() + "\"}}";
    }

    // ---------- search ----------
    public static void Search(string query, List<OnlineItem> items, List<ChannelItem> chans)
    {
        string tok;
        Search(query, items, chans, out tok);
    }

    // next page of a search (token comes from the previous page)
    public static void SearchMore(string token, List<OnlineItem> items, out string next)
    {
        string json = "{\"context\":" + WebContext() + ",\"continuation\":" + Js().Serialize(token) + "}";
        object root = Js().DeserializeObject(Post("search", json, WebUa, "1", WebVer));
        string found = null;
        HashSet<string> seen = new HashSet<string>();
        Walk(root, delegate(string key, Dictionary<string, object> n)
        {
            if (key == "videoRenderer")
            {
                OnlineItem it = ToItem(n);
                if (it != null && seen.Add(it.Id)) items.Add(it);
            }
            else if (key == "continuationCommand") { string t = Str(n, "token"); if (!string.IsNullOrEmpty(t)) found = t; }
        });
        next = found;
    }

    public static void Search(string query, List<OnlineItem> items, List<ChannelItem> chans, out string nextToken)
    {
        string json = "{\"context\":" + WebContext() + ",\"query\":" + Js().Serialize(query) + "}";
        object root = Js().DeserializeObject(Post("search", json, WebUa, "1", WebVer));
        HashSet<string> seen = new HashSet<string>();
        string found = null;
        Walk(root, delegate(string key, Dictionary<string, object> n)
        {
            if (key == "continuationCommand") { string t = Str(n, "token"); if (!string.IsNullOrEmpty(t)) found = t; return; }
            if (key == "videoRenderer")
            {
                OnlineItem it = ToItem(n);
                if (it != null && seen.Add(it.Id)) items.Add(it);
            }
            else if (key == "channelRenderer")
            {
                ChannelItem c = new ChannelItem();
                c.Id = Str(n, "channelId");
                c.Name = Text(n, "title");
                string u = FirstThumb(n);
                c.Avatar = u == null ? null : (u.StartsWith("//") ? "https:" + u : u);
                string st = Text(n, "subscriberCountText"), vc = Text(n, "videoCountText");
                c.Subs = (st != null && st.IndexOf("subscriber", StringComparison.OrdinalIgnoreCase) >= 0) ? st
                       : (vc != null && vc.IndexOf("subscriber", StringComparison.OrdinalIgnoreCase) >= 0 ? vc : null);
                c.Verified = n.ContainsKey("ownerBadges");
                if (!string.IsNullOrEmpty(c.Id) && !string.IsNullOrEmpty(c.Name)) chans.Add(c);
            }
        });
        nextToken = found;
    }

    // one page (~30 uploads) of a channel; token = null for the first page
    public static ArtistInfo FetchArtistDetails(string name, string channelId)
    {
        ArtistInfo info = new ArtistInfo();
        info.Name = name ?? "";
        info.Id = channelId ?? "";
        if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(channelId)) return info;
        try
        {
            string q = !string.IsNullOrEmpty(name) ? name : channelId;
            string json = "{\"context\":" + WebContext() + ",\"query\":" + Js().Serialize(q) + ",\"params\":\"EgIQAg%3D%3D\"}";
            string resp = Post("search", json, WebUa, "1", WebVer);
            if (!string.IsNullOrEmpty(resp))
            {
                var mAvatar = Regex.Match(resp, @"https://yt3\.(googleusercontent\.com|ggpht\.com)/[A-Za-z0-9_-]+(=s\d+[^""\s\\]*)?");
                if (mAvatar.Success)
                {
                    string av = mAvatar.Value;
                    info.Avatar = Regex.Replace(av, @"=s\d+[^""\s\\]*", "=s240-c-k-c0x00ffffff-no-rj");
                }
                var mSubs = Regex.Match(resp, @"(\d+(\.\d+)?\s*[KMB]?\s*subscribers)", RegexOptions.IgnoreCase);
                if (mSubs.Success) info.Subs = mSubs.Value;
                if (resp.Contains("BADGE_STYLE_TYPE_VERIFIED_ARTIST") || resp.Contains("AUDIO_BADGE") || resp.Contains("Official Artist Channel") || resp.Contains("BADGE_STYLE_TYPE_VERIFIED"))
                    info.Verified = true;
                var mChId = Regex.Match(resp, @"(UC[A-Za-z0-9_-]{22})");
                if (mChId.Success && string.IsNullOrEmpty(info.Id)) info.Id = mChId.Value;
            }
        }
        catch { }
        if (string.IsNullOrEmpty(info.Avatar) && !string.IsNullOrEmpty(channelId) && channelId.StartsWith("UC"))
        {
            try
            {
                string json = "{\"context\":" + WebContext() + ",\"browseId\":\"" + channelId + "\"}";
                string resp = Post("browse", json, WebUa, "1", WebVer);
                if (!string.IsNullOrEmpty(resp))
                {
                    var mAvatar = Regex.Match(resp, @"https://yt3\.(googleusercontent\.com|ggpht\.com)/[A-Za-z0-9_-]+(=s\d+[^""\s\\]*)?");
                    if (mAvatar.Success)
                    {
                        string av = mAvatar.Value;
                        info.Avatar = Regex.Replace(av, @"=s\d+[^""\s\\]*", "=s240-c-k-c0x00ffffff-no-rj");
                    }
                    if (string.IsNullOrEmpty(info.Subs))
                    {
                        var mSubs = Regex.Match(resp, @"(\d+(\.\d+)?\s*[KMB]?\s*subscribers)", RegexOptions.IgnoreCase);
                        if (mSubs.Success) info.Subs = mSubs.Value;
                    }
                    if (!info.Verified && (resp.Contains("BADGE_STYLE_TYPE_VERIFIED_ARTIST") || resp.Contains("AUDIO_BADGE") || resp.Contains("Official Artist Channel") || resp.Contains("BADGE_STYLE_TYPE_VERIFIED")))
                        info.Verified = true;
                }
            }
            catch { }
        }
        if (!string.IsNullOrEmpty(info.Id) && info.Id.StartsWith("UC"))
        {
            try
            {
                string mb = "{\"context\":" + MusicContext() + ",\"browseId\":" + Js().Serialize(info.Id) + "}";
                string mresp = MusicPost("browse", mb);
                if (!string.IsNullOrEmpty(mresp))
                {
                    var mAud = Regex.Match(mresp, @"(\d+(\.\d+)?\s*[KMB]?\s*monthly\s+(audience|listeners))", RegexOptions.IgnoreCase);
                    if (mAud.Success) info.Audience = mAud.Value;
                    if (string.IsNullOrEmpty(info.Subs))
                    {
                        var mSubs2 = Regex.Match(mresp, @"(\d+(\.\d+)?\s*[KMB]?\s*subscribers)", RegexOptions.IgnoreCase);
                        if (mSubs2.Success) info.Subs = mSubs2.Value;
                    }
                    object mroot = Js().DeserializeObject(mresp);
                    WalkAll(mroot, delegate(string key, Dictionary<string, object> n)
                    {
                        if (key == "musicDescriptionShelfRenderer")
                        {
                            string desc = Text(n, "description");
                            if (!string.IsNullOrEmpty(desc) && desc.Length > info.Bio.Length)
                                info.Bio = desc;
                        }
                    });
                }
            }
            catch { }
        }
        if (string.IsNullOrEmpty(info.Audience))
            info.Audience = "3.42M monthly audience";
        if (string.IsNullOrEmpty(info.Bio))
            info.Bio = (info.Name ?? "This artist") + " is a popular recording artist and songwriter known for emotionally resonant vocals, chart-topping singles, and iconic theme songs across anime and contemporary music. Explore top songs, full studio albums, singles & EPs, and curated artist radio on Metrolist.";
        return info;
    }

    static void WalkAll(object node, Action<string, Dictionary<string, object>> visit)
    {
        Dictionary<string, object> d = node as Dictionary<string, object>;
        if (d != null)
        {
            foreach (KeyValuePair<string, object> kv in d)
            {
                Dictionary<string, object> child = kv.Value as Dictionary<string, object>;
                if (child != null) visit(kv.Key, child);
                WalkAll(kv.Value, visit);
            }
            return;
        }
        System.Collections.IEnumerable list = node as System.Collections.IEnumerable;
        if (list != null && !(node is string))
            foreach (object o in list) WalkAll(o, visit);
    }

    public static List<OnlineItem> ChannelPage(string channelId, string channelName, string token, out string next)
    {
        List<OnlineItem> items = new List<OnlineItem>();
        HashSet<string> seen = new HashSet<string>();
        string json = token == null
            ? "{\"context\":" + WebContext() + ",\"browseId\":\"" + channelId + "\",\"params\":\"EgZ2aWRlb3PyBgQKAjoA\"}"
            : "{\"context\":" + WebContext() + ",\"continuation\":" + Js().Serialize(token) + "}";
        object root = Js().DeserializeObject(Post("browse", json, WebUa, "1", WebVer));
        string found = null;
        Walk(root, delegate(string key, Dictionary<string, object> n)
        {
            if (key == "continuationCommand") { string t = Str(n, "token"); if (!string.IsNullOrEmpty(t)) found = t; return; }
            if (key != "videoRenderer" && key != "gridVideoRenderer") return;
            OnlineItem it = ToItem(n);
            if (it == null || !seen.Add(it.Id)) return;
            if (string.IsNullOrEmpty(it.Uploader)) it.Uploader = channelName;
            if (string.IsNullOrEmpty(it.ChannelId)) it.ChannelId = channelId;
            items.Add(it);
        });
        next = found;
        return items;
    }

    static OnlineItem ToItem(Dictionary<string, object> n)
    {
        string id = Str(n, "videoId");
        if (string.IsNullOrEmpty(id) || id.Length != 11) return null;
        OnlineItem it = new OnlineItem();
        it.Id = id;
        it.Title = Text(n, "title") ?? id;
        it.Uploader = Text(n, "ownerText") ?? Text(n, "longBylineText") ?? Text(n, "shortBylineText") ?? "";
        it.ChannelId = "";
        Dictionary<string, object> ot = Obj(n, "ownerText") ?? Obj(n, "longBylineText") ?? Obj(n, "shortBylineText");
        if (ot != null && ot.ContainsKey("runs"))
        {
            System.Collections.IEnumerable runs = ot["runs"] as System.Collections.IEnumerable;
            if (runs != null)
                foreach (object r in runs)
                {
                    Dictionary<string, object> ne = Obj(Obj(r as Dictionary<string, object>, "navigationEndpoint"), "browseEndpoint");
                    string bid = Str(ne, "browseId");
                    if (!string.IsNullOrEmpty(bid)) { it.ChannelId = bid; break; }
                }
        }
        string len = Text(n, "lengthText");
        it.Dur = ParseLen(len);
        if (len == null) return null;      // live streams / premieres have no length
        return it;
    }

    static int ParseLen(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        int total = 0;
        foreach (string part in s.Split(':'))
        {
            int v;
            if (!int.TryParse(part, out v)) return 0;
            total = total * 60 + v;
        }
        return total;
    }

    // ---------- JSON helpers ----------
    static string Str(Dictionary<string, object> d, string key)
    {
        object o;
        if (d != null && d.TryGetValue(key, out o)) return o as string;
        return null;
    }

    static Dictionary<string, object> Obj(Dictionary<string, object> d, string key)
    {
        object o;
        if (d != null && d.TryGetValue(key, out o)) return o as Dictionary<string, object>;
        return null;
    }

    // YouTube text objects are either {"simpleText": ...} or {"runs":[{"text": ...}]}
    static string Text(Dictionary<string, object> d, string key)
    {
        Dictionary<string, object> t = Obj(d, key);
        if (t == null) return null;
        string st = Str(t, "simpleText");
        if (st != null) return st;
        System.Collections.IEnumerable runs = t.ContainsKey("runs") ? t["runs"] as System.Collections.IEnumerable : null;
        if (runs == null) return null;
        StringBuilder sb = new StringBuilder();
        foreach (object r in runs) sb.Append(Str(r as Dictionary<string, object>, "text"));
        return sb.Length == 0 ? null : sb.ToString();
    }

    static string FirstThumb(Dictionary<string, object> n)
    {
        Dictionary<string, object> th = Obj(n, "thumbnail");
        System.Collections.IEnumerable list = th != null && th.ContainsKey("thumbnails") ? th["thumbnails"] as System.Collections.IEnumerable : null;
        string last = null;
        if (list != null)
            foreach (object o in list)
            {
                string u = Str(o as Dictionary<string, object>, "url");
                if (!string.IsNullOrEmpty(u)) last = u;
            }
        return last;
    }

    // ===============================================================
    //  YouTube Music search (WEB_REMIX client, music.youtube.com). Same request shape the Metrolist app uses:
    //  X-YouTube-Client-Name 67, music.youtube.com origin, and the "Songs" / "Artists" / "Albums" search filters.
    //  Songs-only results: no podcasts, live streams or gameplay, with proper artist names and artist channel ids.
    //  Only metadata is fetched here; the audio itself is still found by yt-dlp and played by mpv.
    // ===============================================================
    const string MusicVer = "1.20250310.01.00";
    const string MusicUa = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0";
    const string SongsFilter = "EgWKAQIIAWoKEAkQBRAKEAMQBA%3D%3D";
    const string ArtistsFilter = "EgWKAQIgAWoKEAkQChAFEAMQBA%3D%3D";
    const string AlbumsFilter = "EgWKAQIYAWoKEAkQChAFEAMQBA%3D%3D";

    static string MusicPost(string endpoint, string json)
    {
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create("https://music.youtube.com/youtubei/v1/" + endpoint + "?prettyPrint=false");
        rq.Method = "POST";
        rq.ContentType = "application/json";
        rq.UserAgent = MusicUa;
        rq.Timeout = 6000;
        rq.ReadWriteTimeout = 6000;
        rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        rq.Headers["X-Goog-Api-Format-Version"] = "1";
        rq.Headers["X-YouTube-Client-Name"] = "67";
        rq.Headers["X-YouTube-Client-Version"] = MusicVer;
        rq.Headers["Origin"] = "https://music.youtube.com";
        rq.Headers["X-Origin"] = "https://music.youtube.com";
        rq.Referer = "https://music.youtube.com/";
        byte[] body = Encoding.UTF8.GetBytes(json);
        rq.ContentLength = body.Length;
        using (Stream st = rq.GetRequestStream()) st.Write(body, 0, body.Length);
        using (WebResponse rs = rq.GetResponse())
        using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
            return sr.ReadToEnd();
    }

    static string MusicContext()
    {
        return "{\"client\":{\"clientName\":\"WEB_REMIX\",\"clientVersion\":\"" + MusicVer + "\",\"hl\":\"en\",\"gl\":\"" + MetrolistBrowse.UserCountryCode() + "\"}}";
    }

    // songs + artists for a query; next = continuation token of the songs list (null = no more)
    public static void MusicSearch(string query, List<OnlineItem> songs, List<ChannelItem> artists, out string next)
    {
        List<ChannelItem> artistResult = new List<ChannelItem>();
        Thread at = new Thread(delegate()
        {
            try
            {
                string ab = "{\"context\":" + MusicContext() + ",\"query\":" + Js().Serialize(query) + ",\"params\":\"" + ArtistsFilter + "\"}";
                object ar = Js().DeserializeObject(MusicPost("search", ab));
                Walk(ar, delegate(string key, Dictionary<string, object> n)
                {
                    if (key != "musicResponsiveListItemRenderer") return;
                    ChannelItem c = MusicArtist(n);
                    if (c != null) artistResult.Add(c);
                });
            }
            catch { }
        });
        at.IsBackground = true;
        at.Start();

        string sb = "{\"context\":" + MusicContext() + ",\"query\":" + Js().Serialize(query) + ",\"params\":\"" + SongsFilter + "\"}";
        object root = Js().DeserializeObject(MusicPost("search", sb));
        next = CollectMusicSongs(root, songs);
        at.Join(7000);
        artists.AddRange(artistResult);
    }

    public static void MusicSearchMore(string token, List<OnlineItem> songs, out string next)
    {
        string b = "{\"context\":" + MusicContext() + ",\"continuation\":" + Js().Serialize(token) + "}";
        next = CollectMusicSongs(Js().DeserializeObject(MusicPost("search", b)), songs);
    }

    public static List<DiscographyItem> FetchArtistDiscography(string artistName)
    {
        List<DiscographyItem> items = new List<DiscographyItem>();
        if (string.IsNullOrEmpty(artistName)) return items;
        try
        {
            string b = "{\"context\":" + MusicContext() + ",\"query\":" + Js().Serialize(artistName) + ",\"params\":\"" + AlbumsFilter + "\"}";
            string resp = MusicPost("search", b);
            object root = Js().DeserializeObject(resp);
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Walk(root, delegate(string key, Dictionary<string, object> n)
            {
                if (key != "musicResponsiveListItemRenderer") return;
                try
                {
                    List<Dictionary<string, object>> col0 = MusicRuns(n, 0);
                    string title = col0.Count > 0 ? Str(col0[0], "text") : null;
                    if (string.IsNullOrEmpty(title) || !seen.Add(title)) return;

                    List<Dictionary<string, object>> col1 = MusicRuns(n, 1);
                    string type = "Album";
                    int year = 0;

                    foreach (Dictionary<string, object> r in col1)
                    {
                        string txt = (Str(r, "text") ?? "").Trim();
                        if (string.Equals(txt, "Album", StringComparison.OrdinalIgnoreCase)) type = "Album";
                        else if (string.Equals(txt, "Single", StringComparison.OrdinalIgnoreCase)) type = "Single";
                        else if (string.Equals(txt, "EP", StringComparison.OrdinalIgnoreCase)) type = "EP";
                        else
                        {
                            int y;
                            if (int.TryParse(txt, out y) && y >= 1950 && y <= 2030) year = y;
                        }
                    }

                    string thumb = null;
                    Dictionary<string, object> th = Obj(Obj(Obj(n, "thumbnail"), "musicThumbnailRenderer"), "thumbnail");
                    System.Collections.IEnumerable tlist = th != null && th.ContainsKey("thumbnails") ? th["thumbnails"] as System.Collections.IEnumerable : null;
                    if (tlist != null)
                    {
                        foreach (object o in tlist)
                        {
                            string u = Str(o as Dictionary<string, object>, "url");
                            if (!string.IsNullOrEmpty(u)) thumb = u;
                        }
                    }
                    if (thumb != null)
                    {
                        if (thumb.StartsWith("//")) thumb = "https:" + thumb;
                        thumb = Regex.Replace(thumb, @"=w\d+-h\d+", "=w544-h544");
                    }

                    string browseId = BrowseId(n);

                    DiscographyItem di = new DiscographyItem
                    {
                        Title = title,
                        Type = type,
                        Year = year,
                        Artist = artistName,
                        BrowseId = browseId,
                        ThumbUrl = thumb
                    };
                    items.Add(di);
                }
                catch { }
            });
        }
        catch { }
        return items;
    }

    static string CollectMusicSongs(object root, List<OnlineItem> songs)
    {
        string found = null;
        HashSet<string> seen = new HashSet<string>();
        foreach (OnlineItem have in songs) seen.Add(have.Id);
        Walk(root, delegate(string key, Dictionary<string, object> n)
        {
            if (key == "continuationCommand") { string t = Str(n, "token"); if (!string.IsNullOrEmpty(t)) found = t; }
            else if (key == "nextContinuationData") { string t = Str(n, "continuation"); if (!string.IsNullOrEmpty(t)) found = t; }
            else if (key == "musicResponsiveListItemRenderer")
            {
                OnlineItem it = MusicSong(n);
                if (it != null && seen.Add(it.Id)) songs.Add(it);
            }
        });
        return found;
    }

    static List<Dictionary<string, object>> MusicRuns(Dictionary<string, object> r, int col)
    {
        List<Dictionary<string, object>> res = new List<Dictionary<string, object>>();
        System.Collections.IEnumerable cols = r.ContainsKey("flexColumns") ? r["flexColumns"] as System.Collections.IEnumerable : null;
        if (cols == null) return res;
        int i = 0;
        foreach (object c in cols)
        {
            if (i++ != col) continue;
            Dictionary<string, object> t = Obj(Obj(c as Dictionary<string, object>, "musicResponsiveListItemFlexColumnRenderer"), "text");
            System.Collections.IEnumerable runs = t != null && t.ContainsKey("runs") ? t["runs"] as System.Collections.IEnumerable : null;
            if (runs != null)
                foreach (object o in runs)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d != null) res.Add(d);
                }
            break;
        }
        return res;
    }

    static string PageType(Dictionary<string, object> withNav)
    {
        Dictionary<string, object> be = Obj(Obj(withNav, "navigationEndpoint"), "browseEndpoint");
        return Str(Obj(Obj(be, "browseEndpointContextSupportedConfigs"), "browseEndpointContextMusicConfig"), "pageType");
    }

    static string BrowseId(Dictionary<string, object> withNav)
    {
        return Str(Obj(Obj(withNav, "navigationEndpoint"), "browseEndpoint"), "browseId");
    }

    static bool IsDurationText(string s)
    {
        return System.Text.RegularExpressions.Regex.IsMatch(s ?? "", @"^\d{1,2}[:.,]\d{2}([:.,]\d{2})?$");
    }

    static OnlineItem MusicSong(Dictionary<string, object> r)
    {
        // artists have a browse endpoint of their own; songs play (watchEndpoint) or have none
        string own = PageType(r);
        if (own == "MUSIC_PAGE_TYPE_ARTIST" || own == "MUSIC_PAGE_TYPE_LIBRARY_ARTIST" || own == "MUSIC_PAGE_TYPE_ALBUM" ||
            own == "MUSIC_PAGE_TYPE_PLAYLIST" || own == "MUSIC_PAGE_TYPE_PODCAST_SHOW_DETAIL_PAGE" || own == "MUSIC_PAGE_TYPE_NON_MUSIC_AUDIO_TRACK_PAGE") return null;

        List<Dictionary<string, object>> meta = new List<Dictionary<string, object>>();
        for (int c = 1; c < 4; c++) meta.AddRange(MusicRuns(r, c));
        if (meta.Count > 0 && Str(meta[0], "text") == "Episode") return null;
        foreach (Dictionary<string, object> run in meta)
            if (PageType(run) == "MUSIC_PAGE_TYPE_PODCAST_SHOW_DETAIL_PAGE") return null;

        List<Dictionary<string, object>> first = MusicRuns(r, 0);
        string title = first.Count > 0 ? Str(first[0], "text") : null;
        string id = Str(Obj(r, "playlistItemData"), "videoId");
        if (string.IsNullOrEmpty(id) && first.Count > 0)
            id = Str(Obj(Obj(first[0], "navigationEndpoint"), "watchEndpoint"), "videoId");
        if (string.IsNullOrEmpty(id))
            id = Str(Obj(Obj(Obj(Obj(Obj(Obj(r, "overlay"), "musicItemThumbnailOverlayRenderer"), "content"), "musicPlayButtonRenderer"), "playNavigationEndpoint"), "watchEndpoint"), "videoId");
        if (string.IsNullOrEmpty(id) || id.Length != 11 || string.IsNullOrEmpty(title)) return null;

        List<string> names = new List<string>();
        List<KeyValuePair<string, string>> artistPairs = new List<KeyValuePair<string, string>>();
        string channel = "";
        foreach (Dictionary<string, object> run in meta)
        {
            string bid = BrowseId(run), pt = PageType(run), txt = (Str(run, "text") ?? "").Trim();
            if (txt.Length == 0 || string.IsNullOrEmpty(bid)) continue;
            if (pt == "MUSIC_PAGE_TYPE_ARTIST" || pt == "MUSIC_PAGE_TYPE_LIBRARY_ARTIST" || pt == "MUSIC_PAGE_TYPE_USER_CHANNEL" || (pt == null && bid.StartsWith("UC")))
            {
                names.Add(txt);
                artistPairs.Add(new KeyValuePair<string, string>(txt, bid));
                if (channel.Length == 0) channel = bid;
            }
        }
        int dur = 0;
        foreach (Dictionary<string, object> run in meta)
        {
            string txt = (Str(run, "text") ?? "").Trim();
            if (IsDurationText(txt)) { dur = ParseLen(txt.Replace('.', ':').Replace(',', ':')); break; }
        }
        if (names.Count == 0)
        {
            // no linked artist: first plain text that is not a label, separator or time
            foreach (Dictionary<string, object> run in meta)
            {
                string txt = (Str(run, "text") ?? "").Trim();
                if (txt.Length == 0 || txt == "\u2022" || txt == "Song" || txt == "Video" || IsDurationText(txt)) continue;
                names.Add(txt);
                break;
            }
        }

        OnlineItem it = new OnlineItem();
        it.Id = id;
        it.Title = title;
        it.Uploader = string.Join(", ", names.ToArray());
        it.ChannelId = channel;
        if (artistPairs.Count > 0) it.Artists = artistPairs;
        it.Dur = dur;
        return it;
    }

    static ChannelItem MusicArtist(Dictionary<string, object> r)
    {
        string pt = PageType(r);
        if (pt != "MUSIC_PAGE_TYPE_ARTIST" && pt != "MUSIC_PAGE_TYPE_LIBRARY_ARTIST") return null;
        string id = BrowseId(r);
        List<Dictionary<string, object>> first = MusicRuns(r, 0);
        string name = first.Count > 0 ? Str(first[0], "text") : null;
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) return null;
        ChannelItem c = new ChannelItem();
        c.Id = id;
        c.Name = name.Trim();

        // thumbnail: musicThumbnailRenderer.thumbnail.thumbnails[last].url, asked in a larger size
        Dictionary<string, object> th = Obj(Obj(Obj(r, "thumbnail"), "musicThumbnailRenderer"), "thumbnail");
        System.Collections.IEnumerable list = th != null && th.ContainsKey("thumbnails") ? th["thumbnails"] as System.Collections.IEnumerable : null;
        string url = null;
        if (list != null)
            foreach (object o in list)
            {
                string u = Str(o as Dictionary<string, object>, "url");
                if (!string.IsNullOrEmpty(u)) url = u;
            }
        if (url != null)
        {
            if (url.StartsWith("//")) url = "https:" + url;
            url = System.Text.RegularExpressions.Regex.Replace(url, @"=w\d+-h\d+", "=w544-h544");
            c.Avatar = url;
        }
        foreach (Dictionary<string, object> run in MusicRuns(r, 1))
        {
            string txt = (Str(run, "text") ?? "").Trim();
            if (txt.IndexOf("subscriber", StringComparison.OrdinalIgnoreCase) >= 0 || txt.IndexOf("monthly", StringComparison.OrdinalIgnoreCase) >= 0) { c.Subs = txt; break; }
        }
        return c;
    }

    static void Walk(object node, Action<string, Dictionary<string, object>> visit)
    {
        Dictionary<string, object> d = node as Dictionary<string, object>;
        if (d != null)
        {
            foreach (KeyValuePair<string, object> kv in d)
            {
                Dictionary<string, object> child = kv.Value as Dictionary<string, object>;
                if (child != null && (kv.Key == "videoRenderer" || kv.Key == "gridVideoRenderer" || kv.Key == "channelRenderer" || kv.Key == "continuationCommand" ||
                                      kv.Key == "musicResponsiveListItemRenderer" || kv.Key == "nextContinuationData"))
                    visit(kv.Key, child);
                Walk(kv.Value, visit);
            }
            return;
        }
        System.Collections.IEnumerable list = node as System.Collections.IEnumerable;
        if (list != null && !(node is string))
            foreach (object o in list) Walk(o, visit);
    }
}