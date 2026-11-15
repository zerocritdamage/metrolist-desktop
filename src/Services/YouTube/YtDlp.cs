using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class YtDlp
{
    public static bool Best = true;
    public static bool SongsOnly = true;

    static readonly Regex NotSong = new Regex(
        @"podcast|livestream|live stream|live archive|配信|実況|雑談|歌枠|ASMR|作業用|睡眠用|あそぼう|gameplay|let'?s play|reaction|interview|vlog|radio show|\bepisode\b|\bEP\.? ?\d+\b|full album|full stream|1 hour|2 hours?|10 hours?|時間耐久",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsSong(OnlineItem it)
    {
        if (!SongsOnly) return true;
        if (it.Dur > 0 && (it.Dur > 11 * 60 || it.Dur < 30)) return false;
        return !NotSong.IsMatch(it.Title ?? "");
    }

    public static List<OnlineItem> OnlySongs(List<OnlineItem> l)
    {
        List<OnlineItem> r = new List<OnlineItem>();
        foreach (OnlineItem it in l) if (IsSong(it)) r.Add(it);
        return r;
    }

    public static string BinDir()
    {
        string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist");
        d = Path.Combine(d, "bin");
        try { Directory.CreateDirectory(d); } catch { }
        return d;
    }

    internal static string FindExe(string name)
    {
        try
        {
            string a = Path.Combine(BinDir(), name);
            if (File.Exists(a)) return a;
            string sub = Path.Combine(Path.Combine(BinDir(), Path.GetFileNameWithoutExtension(name)), name);
            if (File.Exists(sub)) return sub;
            string b = Path.Combine(Application.StartupPath, name);
            if (File.Exists(b)) return b;
        }
        catch { }
        string path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string dir in path.Split(';'))
        {
            try
            {
                string d = dir.Trim().Trim('"');
                if (d.Length == 0) continue;
                string c = Path.Combine(d, name);
                if (File.Exists(c)) return c;
            }
            catch { }
        }
        return null;
    }

    // Returns a non-null string indicating native support is active
    public static string Find()
    {
        return MpvPlayer.HasDll() ? "native-libmpv" : "native";
    }

    // No JS runtime needed with native YouTube API
    public static bool HasJsRuntime()
    {
        return true;
    }

    public static string MpvExe()
    {
        string p = MpvPlayer.Find();
        return p ?? "mpv-2.dll";
    }

    public static void Search(string query, int n, Action<List<OnlineItem>, string> done)
    {
        SearchAll(query, n, delegate(List<OnlineItem> items, List<ChannelItem> chans, string err)
        {
            done(items, err);
        });
    }

    public static void SearchAll(string query, int n, Action<List<OnlineItem>, List<ChannelItem>, string> done)
    {
        SearchAll(query, n, delegate(List<OnlineItem> items, List<ChannelItem> chans, string err, string token)
        {
            done(items, chans, err);
        });
    }

    public static void SearchAll(string query, int n, Action<List<OnlineItem>, List<ChannelItem>, string, string> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            string key = WebCache.SearchKey(query);
            CacheEntry hit = WebCache.Get(key);
            if (hit != null)
            {
                done(OnlySongs(hit.Items), hit.Chans, null, hit.Token);
                if (!hit.Fresh)
                {
                    try
                    {
                        List<OnlineItem> i2; List<ChannelItem> c2; string e2, t2;
                        SearchNet(query, n, out i2, out c2, out e2, out t2);
                        if (i2.Count > 0) { CacheEntry ne = new CacheEntry(); ne.Items = i2; ne.Chans = c2; ne.Token = t2; WebCache.Put(key, ne); }
                    }
                    catch { }
                }
                return;
            }

            List<OnlineItem> items; List<ChannelItem> chans; string err, token;
            SearchNet(query, n, out items, out chans, out err, out token);
            if (items.Count > 0)
            {
                CacheEntry ne = new CacheEntry();
                ne.Items = items; ne.Chans = chans; ne.Token = token;
                WebCache.Put(key, ne);
            }
            done(OnlySongs(items), chans, err, token);
        });
    }

    static void SearchNet(string query, int n, out List<OnlineItem> items, out List<ChannelItem> chans, out string err, out string token)
    {
        items = new List<OnlineItem>();
        chans = new List<ChannelItem>();
        err = null;
        token = null;

        try
        {
            string contToken;
            List<YouTubeSongItem> results = YouTubeService.SearchSongs(query, out contToken);
            token = contToken;

            Dictionary<string, ChannelItem> seenArtists = new Dictionary<string, ChannelItem>(StringComparer.OrdinalIgnoreCase);

            foreach (YouTubeSongItem song in results)
            {
                OnlineItem it = new OnlineItem
                {
                    Id = song.VideoId,
                    Title = song.Title,
                    Uploader = song.Artist,
                    ChannelId = song.ChannelId ?? "",
                    Dur = song.DurationSeconds
                };
                items.Add(it);

                if (!string.IsNullOrEmpty(song.Artist) && !seenArtists.ContainsKey(song.Artist))
                {
                    ChannelItem ch = new ChannelItem
                    {
                        Id = song.ChannelId ?? "",
                        Name = song.Artist,
                        Avatar = null,
                        Subs = null
                    };
                    seenArtists[song.Artist] = ch;
                    chans.Add(ch);
                }
            }

            if (items.Count == 0)
            {
                // Fallback to Innertube search
                try { Innertube.Search(query, items, chans, out token); } catch { }
            }

            if (items.Count == 0)
            {
                err = "No results found.";
            }
        }
        catch (Exception ex)
        {
            err = ex.Message;
        }
    }

    public static void SearchMore(string token, Action<List<OnlineItem>, string> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<OnlineItem> items = new List<OnlineItem>();
            string next = null;
            try
            {
                if (!string.IsNullOrEmpty(token))
                {
                    if (token.StartsWith("M:"))
                    {
                        Innertube.MusicSearchMore(token.Substring(2), items, out next);
                        if (next != null) next = "M:" + next;
                    }
                    else
                    {
                        string nextCont;
                        List<YouTubeSongItem> results = YouTubeService.SearchMoreSongs(token, out nextCont);
                        next = nextCont;
                        foreach (YouTubeSongItem song in results)
                        {
                            items.Add(new OnlineItem
                            {
                                Id = song.VideoId,
                                Title = song.Title,
                                Uploader = song.Artist,
                                ChannelId = song.ChannelId ?? "",
                                Dur = song.DurationSeconds
                            });
                        }

                        if (items.Count == 0)
                        {
                            Innertube.SearchMore(token, items, out next);
                        }
                    }
                }
            }
            catch { }
            done(OnlySongs(items), next);
        });
    }

    public static string Compact(double n)
    {
        if (n >= 1e9) return (n / 1e9).ToString("0.##", CultureInfo.InvariantCulture) + "B";
        if (n >= 1e6) return (n / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + "M";
        if (n >= 1e3) return (n / 1e3).ToString("0.#", CultureInfo.InvariantCulture) + "K";
        return ((long)n).ToString(CultureInfo.InvariantCulture);
    }

    static string StripArtist(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        string r = s.Trim().ToLowerInvariant();
        r = Regex.Replace(r, @"\s*-\s*topic$", "");
        r = Regex.Replace(r, @"\s+official.*$", "");
        r = Regex.Replace(r, @"\s+vevo$", "");
        r = Regex.Replace(r, @"[^\w\s]", "");
        return r.Trim();
    }

    public static bool SameArtist(string a, string b)
    {
        string sa = StripArtist(a), sb = StripArtist(b);
        if (sa.Length == 0 || sb.Length == 0) return false;
        if (sa == sb) return true;
        if (sa.Length > 3 && sb.Length > 3)
        {
            if (sa.StartsWith(sb) || sb.StartsWith(sa)) return true;
        }
        return false;
    }

    public static void ArtistPage(string name, string channelId, string knownAvatar, Action<ArtistInfo, List<OnlineItem>, string, bool, string> onResult)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            string keyId = string.IsNullOrEmpty(channelId) ? null : WebCache.ArtistKey(channelId, true);
            string keyName = WebCache.ArtistKey(name, false);
            CacheEntry hit = keyId != null ? WebCache.Get(keyId) : WebCache.Get(keyName);
            if (hit != null && hit.Info != null && hit.Info.Discography != null && hit.Info.Discography.Count > 0)
            {
                onResult(hit.Info, OnlySongs(hit.Items), hit.Token, true, null);
                if (hit.Fresh && !string.IsNullOrEmpty(hit.Info.Avatar)) return;
            }
            bool silent = hit != null && hit.Info != null && hit.Info.Discography != null && hit.Info.Discography.Count > 0;

            ArtistInfo info = new ArtistInfo();
            info.Name = name;
            info.Id = channelId ?? "";
            info.Avatar = knownAvatar ?? "";

            List<OnlineItem> items = new List<OnlineItem>();
            string token = null, err = null;

            // 1. Official YouTube Music WEB_REMIX Artist Browse (1:1 with YouTube.artist(browseId) in YouTube.kt)
            //    Populates high-res Avatar, Subs, Monthly Audience, Bio, Top Songs, Albums, Singles & EPs, Videos, Featured On, and Fans Might Also Like!
            bool browseSucceeded = false;
            try
            {
                MetrolistBrowse.FetchArtistBrowse(info.Id, name, info, items);
                if (info.Discography != null)
                {
                    foreach (DiscographyItem di in info.Discography)
                        if (!string.IsNullOrEmpty(di.ThumbUrl)) ArtLoader.Prefetch("url:" + di.ThumbUrl);
                }
                if (items.Count > 0 && info.Discography != null && info.Discography.Count > 0)
                {
                    browseSucceeded = true;
                }
            }
            catch { }

            if (string.IsNullOrEmpty(info.Avatar) || !info.Verified)
            {
                try
                {
                    ArtistInfo det = Innertube.FetchArtistDetails(name, info.Id);
                    if (string.IsNullOrEmpty(info.Avatar) && !string.IsNullOrEmpty(det.Avatar)) info.Avatar = det.Avatar;
                    if (string.IsNullOrEmpty(info.Subs) && !string.IsNullOrEmpty(det.Subs)) info.Subs = det.Subs;
                    if (string.IsNullOrEmpty(info.Audience) && !string.IsNullOrEmpty(det.Audience)) info.Audience = det.Audience;
                    if (string.IsNullOrEmpty(info.Bio) && !string.IsNullOrEmpty(det.Bio)) info.Bio = det.Bio;
                    if (det.Verified) info.Verified = true;
                    if (string.IsNullOrEmpty(info.Id) && !string.IsNullOrEmpty(det.Id)) info.Id = det.Id;
                }
                catch { }
            }

            // 2. Fallback / supplement discography if WEB_REMIX browse returned no Albums/Singles
            if (info.Discography == null || info.Discography.Count == 0)
            {
                try
                {
                    List<DiscographyItem> disco = Innertube.FetchArtistDiscography(name);
                    if (disco != null && disco.Count > 0)
                    {
                        info.Discography = disco;
                        foreach (DiscographyItem di in disco)
                            if (!string.IsNullOrEmpty(di.ThumbUrl)) ArtLoader.Prefetch("url:" + di.ThumbUrl);
                    }
                }
                catch { }
            }

            if (!browseSucceeded)
            {
                HashSet<string> seen = new HashSet<string>();
                foreach (OnlineItem existing in items) seen.Add(existing.Id);
                try
                {
                    // 3. YouTube Music songs: popular ranked, with albums and duration
                    try
                    {
                        string contToken;
                        List<YouTubeSongItem> songResults = YouTubeService.SearchSongs(name, out contToken);
                        if (!string.IsNullOrEmpty(contToken)) token = "ytm:" + contToken;
                        foreach (YouTubeSongItem song in songResults)
                        {
                            if (SameArtist(song.Artist, name) || song.Title.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                if (seen.Add(song.VideoId))
                                {
                                    items.Add(new OnlineItem
                                    {
                                        Id = song.VideoId,
                                        Title = song.Title,
                                        Uploader = song.Artist,
                                        ChannelId = song.ChannelId ?? "",
                                        Dur = song.DurationSeconds,
                                        Album = song.Album ?? "",
                                        Year = song.Year
                                    });
                                    if (info.Id.Length == 0 && !string.IsNullOrEmpty(song.ChannelId))
                                        info.Id = song.ChannelId;
                                }
                            }
                        }
                    }
                    catch { }

                    // 4. Also merge official channel uploads if available
                    if (info.Id.Length > 0 && info.Id.StartsWith("UC"))
                    {
                        try
                        {
                            string chToken;
                            List<OnlineItem> chItems = OnlySongs(Innertube.ChannelPage(info.Id, info.Name, null, out chToken));
                            foreach (OnlineItem ci in chItems)
                            {
                                if (seen.Add(ci.Id)) items.Add(ci);
                            }
                            if (string.IsNullOrEmpty(token) && !string.IsNullOrEmpty(chToken)) token = chToken;
                        }
                        catch { }
                    }

                    // 5. Fallback to general YouTube search if still empty
                    if (items.Count == 0)
                    {
                        List<ChannelItem> chans = new List<ChannelItem>();
                        try { Innertube.Search(name, items, chans); } catch { }
                        items = OnlySongs(items);
                    }

                    if (items.Count == 0) err = "No songs found for this artist.";
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                }
            }

            if (items.Count > 0)
            {
                CacheEntry ce = new CacheEntry();
                ce.Items = items; ce.Info = info; ce.Token = token;
                WebCache.Put(keyName, ce);
                if (info.Id.Length > 0) WebCache.Put(WebCache.ArtistKey(info.Id, true), ce);
            }
            if (!silent) onResult(info, items, token, true, err);
        });
    }

    public static void ArtistMore(string channelId, string name, string token, Action<List<OnlineItem>, string> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<OnlineItem> items = new List<OnlineItem>();
            string next = null;
            try
            {
                if (!string.IsNullOrEmpty(token) && token.StartsWith("ytm:"))
                {
                    string rawToken = token.Substring(4);
                    string nextCont;
                    List<YouTubeSongItem> results = YouTubeService.SearchMoreSongs(rawToken, out nextCont);
                    next = !string.IsNullOrEmpty(nextCont) ? "ytm:" + nextCont : null;
                    foreach (YouTubeSongItem song in results)
                    {
                        items.Add(new OnlineItem
                        {
                            Id = song.VideoId,
                            Title = song.Title,
                            Uploader = song.Artist,
                            ChannelId = song.ChannelId ?? "",
                            Dur = song.DurationSeconds,
                            Album = song.Album ?? "",
                            Year = song.Year
                        });
                    }
                }
                else if (!string.IsNullOrEmpty(channelId) && channelId.StartsWith("UC"))
                {
                    items = OnlySongs(Innertube.ChannelPage(channelId, name, token, out next));
                }
                else if (!string.IsNullOrEmpty(token))
                {
                    string nextCont;
                    List<YouTubeSongItem> results = YouTubeService.SearchMoreSongs(token, out nextCont);
                    next = nextCont;
                    foreach (YouTubeSongItem song in results)
                    {
                        items.Add(new OnlineItem
                        {
                            Id = song.VideoId,
                            Title = song.Title,
                            Uploader = song.Artist,
                            ChannelId = song.ChannelId ?? "",
                            Dur = song.DurationSeconds,
                            Album = song.Album ?? "",
                            Year = song.Year
                        });
                    }
                }
            }
            catch { }
            done(items, next);
        });
    }

    public static void Download(string id, string dir, Action<bool, string> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            string finalPath;
            string err;
            bool ok = YouTubeService.DownloadAudio(id, dir, out finalPath, out err);
            done(ok, err);
        });
    }

    public static void Version(Action<string> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            done("Native InnerTube / libmpv (No Deno or yt-dlp needed)");
        });
    }

    public static void Update(Action<string> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            done("Metrolist is using native streaming and does not require external updates.");
        });
    }

    public static void Install(Action<string> status, Action<bool, string> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            status("Native libmpv is ready.");
            done(true, "Native streaming engine is active and ready.");
        });
    }

    public static void SuggestQueries(string q, Action<List<string>> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<string> res = new List<string>();
            try
            {
                HttpWebRequest rq = (HttpWebRequest)WebRequest.Create("https://suggestqueries.google.com/complete/search?client=firefox&ds=yt&q=" + Uri.EscapeDataString(q));
                rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Firefox/124.0";
                rq.Timeout = 4000;
                rq.ReadWriteTimeout = 4000;
                string body;
                using (WebResponse rs = rq.GetResponse())
                using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                    body = sr.ReadToEnd();
                System.Collections.IList root = new JavaScriptSerializer().DeserializeObject(body) as System.Collections.IList;
                System.Collections.IList list = root != null && root.Count > 1 ? root[1] as System.Collections.IList : null;
                if (list != null)
                    foreach (object o in list)
                    {
                        string t = o as string;
                        if (!string.IsNullOrEmpty(t)) res.Add(t);
                        if (res.Count >= 6) break;
                    }
            }
            catch { }
            done(res);
        });
    }
}
