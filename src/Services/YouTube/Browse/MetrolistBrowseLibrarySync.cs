using System;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;

static partial class MetrolistBrowse
{
    public static void FetchAccountLibraryAsync(Action<AccountLibrarySyncResult> done)
    {
        if (done == null) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            AccountLibrarySyncResult res = new AccountLibrarySyncResult();
            if (!BrowserSessionService.IsAuthenticated)
            {
                res.Error = "Sign in with a YouTube Music account first";
                done(res);
                return;
            }

            try
            {
                bool anySectionOk = false;

                bool likedOk;
                List<OnlineItem> liked = FetchPlaylistTracksSync("FEmusic_liked_videos", 5, out likedOk);
                if (!likedOk || liked.Count == 0)
                {
                    bool vllmOk;
                    List<OnlineItem> vllm = FetchPlaylistTracksSync("VLLM", 5, out vllmOk);
                    if (vllm.Count > liked.Count) liked = vllm;
                    if (vllmOk) likedOk = true;
                }
                if (likedOk) anySectionOk = true;
                res.LikedSongs = liked;

                bool plOk;
                List<SyncedPlaylistInfo> pls = FetchAccountPlaylistsSync(4, out plOk);
                if (plOk) anySectionOk = true;
                for (int i = 0; i < pls.Count && i < 12; i++)
                {
                    try
                    {
                        bool itemOk;
                        List<OnlineItem> tracks = FetchPlaylistTracksSync(pls[i].BrowseId, 1, out itemOk);
                        if (itemOk && tracks.Count > 0) pls[i].Tracks = tracks;
                    }
                    catch { }
                }
                res.Playlists = pls;

                bool artOk;
                List<SyncedArtistInfo> artists = FetchSubscribedArtistsSync(4, out artOk);
                if (artOk) anySectionOk = true;
                res.Artists = artists;

                bool albOk;
                List<SyncedAlbumInfo> albums = FetchSavedAlbumsSync(4, out albOk);
                if (albOk) anySectionOk = true;
                res.Albums = albums;

                bool podOk;
                List<SyncedPodcastInfo> podcasts = FetchSavedPodcastsSync(3, out podOk);
                if (podOk) anySectionOk = true;
                res.Podcasts = podcasts;

                bool epOk;
                List<OnlineItem> savedEps = FetchPlaylistTracksSync("VLSE", 2, out epOk);
                if (epOk) anySectionOk = true;
                res.SavedEpisodes = savedEps;

                res.Ok = anySectionOk;
                if (!anySectionOk)
                    res.Error = "Could not load YouTube Music library";
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Error = ex.Message;
            }

            done(res);
        });
    }

    public static void FetchAccountPlaylistTracksAsync(string browseId, Action<List<OnlineItem>> done)
    {
        if (done == null) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<OnlineItem> tracks = new List<OnlineItem>();
            if (!BrowserSessionService.IsAuthenticated || string.IsNullOrEmpty(browseId))
            {
                done(tracks);
                return;
            }
            try
            {
                bool ok;
                tracks = FetchPlaylistTracksSync(NormalizePlaylistBrowseId(browseId), 4, out ok);
            }
            catch { }
            done(tracks);
        });
    }

    static List<OnlineItem> FetchPlaylistTracksSync(string browseId, int maxPages, out bool anyResponseOk)
    {
        string unusedTitle;
        return FetchPlaylistPageSync(browseId, maxPages, out unusedTitle, out anyResponseOk);
    }

    internal static List<OnlineItem> FetchPlaylistPageSync(string browseId, int maxPages, out string playlistTitle, out bool anyResponseOk)
    {
        playlistTitle = "";
        anyResponseOk = false;
        List<OnlineItem> list = new List<OnlineItem>();
        if (string.IsNullOrEmpty(browseId) || maxPages <= 0) return list;

        JavaScriptSerializer j = Util.NewJson();
        string ctx = ContextJson();
        HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seenConts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string continuation = null;

        for (int page = 0; page < maxPages; page++)
        {
            string body = string.IsNullOrEmpty(continuation)
                ? ("{\"context\":" + ctx + ",\"browseId\":" + j.Serialize(browseId) + "}")
                : ("{\"context\":" + ctx + ",\"continuation\":" + j.Serialize(continuation) + "}");
            string resp = MusicPost("browse", body);
            if (string.IsNullOrEmpty(resp)) break;
            anyResponseOk = true;

            object root = j.DeserializeObject(resp);
            object walkTarget = root;
            if (page == 0)
            {
                string foundTitle = "";
                Dictionary<string, object> shelf = null;
                WalkDict(root, delegate(string key, Dictionary<string, object> n)
                {
                    if (string.IsNullOrEmpty(foundTitle) &&
                        (key == "musicResponsiveHeaderRenderer" || key == "musicDetailHeaderRenderer" ||
                         key == "musicHeaderRenderer" || key == "musicVisualHeaderRenderer"))
                    {
                        string t = (Util.YtText(n, "title") ?? "").Trim();
                        if (!string.IsNullOrEmpty(t)) foundTitle = t;
                    }
                    if (shelf == null && key == "musicPlaylistShelfRenderer")
                        shelf = n;
                });
                if (!string.IsNullOrEmpty(foundTitle)) playlistTitle = foundTitle;
                if (shelf != null) walkTarget = shelf;
            }

            WalkDict(walkTarget, delegate(string key, Dictionary<string, object> n)
            {
                if (key == "musicResponsiveListItemRenderer")
                {
                    OnlineItem it = ParseResponsiveSong(n);
                    if (it == null)
                    {
                        SearchYTItem yt = ParseSearchResponsiveItem(n, "", null);
                        if (yt != null && !string.IsNullOrEmpty(yt.Id) && yt.Kind <= 1)
                        {
                            it = new OnlineItem
                            {
                                Id = yt.Id,
                                Title = yt.Title,
                                Uploader = yt.Artist,
                                ChannelId = yt.ChannelId ?? "",
                                Album = yt.Album ?? "",
                                Dur = yt.Dur,
                                Year = yt.Year
                            };
                        }
                    }
                    if (it != null && !string.IsNullOrEmpty(it.Id) && seenIds.Add(it.Id))
                    {
                        it.SetVideoId = ExtractPlaylistSetVideoId(n);
                        list.Add(it);
                    }
                }
            });

            string next = ExtractContinuationToken(walkTarget);
            if (string.IsNullOrEmpty(next) && walkTarget != root)
                next = ExtractContinuationToken(root);
            if (string.IsNullOrEmpty(next) || !seenConts.Add(next)) break;
            continuation = next;
        }
        return list;
    }

    static List<SyncedPlaylistInfo> FetchAccountPlaylistsSync(int maxPages, out bool anyResponseOk)
    {
        anyResponseOk = false;
        List<SyncedPlaylistInfo> list = new List<SyncedPlaylistInfo>();
        JavaScriptSerializer j = Util.NewJson();
        string ctx = ContextJson();
        HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seenConts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string continuation = null;

        for (int page = 0; page < maxPages; page++)
        {
            string body = string.IsNullOrEmpty(continuation)
                ? ("{\"context\":" + ctx + ",\"browseId\":\"FEmusic_liked_playlists\"}")
                : ("{\"context\":" + ctx + ",\"continuation\":" + j.Serialize(continuation) + "}");
            string resp = MusicPost("browse", body);
            if (string.IsNullOrEmpty(resp)) break;
            anyResponseOk = true;

            object root = j.DeserializeObject(resp);
            WalkDict(root, delegate(string key, Dictionary<string, object> n)
            {
                if (key == "musicTwoRowItemRenderer")
                {
                    string bid = ExtractBrowseId(n);
                    if (string.IsNullOrEmpty(bid))
                    {
                        Dictionary<string, object> playEp = Util.DictObj(n, "playNavigationEndpoint");
                        Dictionary<string, object> watchPl = Util.DictObj(playEp, "watchPlaylistEndpoint");
                        bid = Util.DictStr(watchPl, "playlistId");
                    }
                    bid = NormalizePlaylistBrowseId(bid);
                    if (string.IsNullOrEmpty(bid) || IsSystemPlaylistBrowseId(bid)) return;
                    if (!seenIds.Add(bid)) return;

                    string title = (Util.YtText(n, "title") ?? "").Trim();
                    if (string.IsNullOrEmpty(title)) return;

                    SyncedPlaylistInfo sp = new SyncedPlaylistInfo();
                    sp.BrowseId = bid;
                    sp.Name = title;
                    sp.ThumbUrl = BestThumb(n) ?? "";
                    sp.Subtitle = (Util.YtText(n, "subtitle") ?? "").Trim();
                    list.Add(sp);
                }
                else if (key == "musicResponsiveListItemRenderer")
                {
                    string bid = NormalizePlaylistBrowseId(ExtractBrowseId(n));
                    if (string.IsNullOrEmpty(bid) || IsSystemPlaylistBrowseId(bid)) return;
                    if (!seenIds.Add(bid)) return;

                    string title = ExtractFlexColumnText(n, 0);
                    if (string.IsNullOrEmpty(title)) return;

                    SyncedPlaylistInfo sp = new SyncedPlaylistInfo();
                    sp.BrowseId = bid;
                    sp.Name = title;
                    sp.ThumbUrl = BestThumb(n) ?? "";
                    sp.Subtitle = ExtractFlexColumnText(n, 1);
                    list.Add(sp);
                }
            });

            string next = ExtractContinuationToken(root);
            if (string.IsNullOrEmpty(next) || !seenConts.Add(next)) break;
            continuation = next;
        }
        return list;
    }

    static List<SyncedArtistInfo> FetchSubscribedArtistsSync(int maxPages, out bool anyResponseOk)
    {
        anyResponseOk = false;
        List<SyncedArtistInfo> list = new List<SyncedArtistInfo>();
        JavaScriptSerializer j = Util.NewJson();
        string ctx = ContextJson();
        HashSet<string> seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seenConts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string continuation = null;

        for (int page = 0; page < maxPages; page++)
        {
            string body = string.IsNullOrEmpty(continuation)
                ? ("{\"context\":" + ctx + ",\"browseId\":\"FEmusic_library_corpus_artists\"}")
                : ("{\"context\":" + ctx + ",\"continuation\":" + j.Serialize(continuation) + "}");
            string resp = MusicPost("browse", body);
            if (string.IsNullOrEmpty(resp)) break;
            anyResponseOk = true;

            object root = j.DeserializeObject(resp);
            WalkDict(root, delegate(string key, Dictionary<string, object> n)
            {
                if (key == "musicTwoRowItemRenderer")
                {
                    string cid = NormalizeArtistChannelId(ExtractBrowseId(n));
                    string name = (Util.YtText(n, "title") ?? "").Trim();
                    if (string.IsNullOrEmpty(name)) return;
                    if (!string.IsNullOrEmpty(cid) && !cid.StartsWith("UC", StringComparison.OrdinalIgnoreCase)) return;
                    string dedupeKey = !string.IsNullOrEmpty(cid) ? cid : name;
                    if (!seenKeys.Add(dedupeKey)) return;

                    SyncedArtistInfo sa = new SyncedArtistInfo();
                    sa.Name = name;
                    sa.ChannelId = cid;
                    sa.ThumbUrl = BestThumb(n) ?? "";
                    sa.SubscriberText = (Util.YtText(n, "subtitle") ?? "").Trim();
                    list.Add(sa);
                }
                else if (key == "musicResponsiveListItemRenderer")
                {
                    string cid = NormalizeArtistChannelId(ExtractBrowseId(n));
                    string name = ExtractFlexColumnText(n, 0);
                    if (string.IsNullOrEmpty(name)) return;
                    if (!string.IsNullOrEmpty(cid) && !cid.StartsWith("UC", StringComparison.OrdinalIgnoreCase)) return;
                    string dedupeKey = !string.IsNullOrEmpty(cid) ? cid : name;
                    if (!seenKeys.Add(dedupeKey)) return;

                    SyncedArtistInfo sa = new SyncedArtistInfo();
                    sa.Name = name;
                    sa.ChannelId = cid;
                    sa.ThumbUrl = BestThumb(n) ?? "";
                    sa.SubscriberText = ExtractFlexColumnText(n, 1);
                    list.Add(sa);
                }
            });

            string next = ExtractContinuationToken(root);
            if (string.IsNullOrEmpty(next) || !seenConts.Add(next)) break;
            continuation = next;
        }
        return list;
    }

    static List<SyncedAlbumInfo> FetchSavedAlbumsSync(int maxPages, out bool anyResponseOk)
    {
        anyResponseOk = false;
        List<SyncedAlbumInfo> list = new List<SyncedAlbumInfo>();
        JavaScriptSerializer j = Util.NewJson();
        string ctx = ContextJson();
        HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seenConts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string continuation = null;

        for (int page = 0; page < maxPages; page++)
        {
            string body = string.IsNullOrEmpty(continuation)
                ? ("{\"context\":" + ctx + ",\"browseId\":\"FEmusic_liked_albums\"}")
                : ("{\"context\":" + ctx + ",\"continuation\":" + j.Serialize(continuation) + "}");
            string resp = MusicPost("browse", body);
            if (string.IsNullOrEmpty(resp)) break;
            anyResponseOk = true;

            object root = j.DeserializeObject(resp);
            WalkDict(root, delegate(string key, Dictionary<string, object> n)
            {
                if (key == "musicTwoRowItemRenderer" || key == "musicResponsiveListItemRenderer")
                {
                    string bid = ExtractBrowseId(n);
                    if (string.IsNullOrEmpty(bid) || IsSystemPlaylistBrowseId(bid)) return;
                    if (!bid.StartsWith("MPRE", StringComparison.OrdinalIgnoreCase)
                        && !bid.StartsWith("OLAK", StringComparison.OrdinalIgnoreCase))
                        return;
                    if (!seenIds.Add(bid)) return;

                    string title = key == "musicTwoRowItemRenderer" ? (Util.YtText(n, "title") ?? "").Trim() : ExtractFlexColumnText(n, 0);
                    if (string.IsNullOrEmpty(title)) return;
                    string sub = key == "musicTwoRowItemRenderer" ? (Util.YtText(n, "subtitle") ?? "").Trim() : ExtractFlexColumnText(n, 1);

                    SyncedAlbumInfo sa = new SyncedAlbumInfo();
                    sa.BrowseId = bid;
                    sa.Title = title;
                    sa.Subtitle = sub;
                    sa.Artist = ExtractAlbumArtistFromSubtitle(sub);
                    sa.ThumbUrl = BestThumb(n) ?? "";
                    list.Add(sa);
                }
            });

            string next = ExtractContinuationToken(root);
            if (string.IsNullOrEmpty(next) || !seenConts.Add(next)) break;
            continuation = next;
        }
        return list;
    }

    static List<SyncedPodcastInfo> FetchSavedPodcastsSync(int maxPages, out bool anyResponseOk)
    {
        anyResponseOk = false;
        List<SyncedPodcastInfo> list = new List<SyncedPodcastInfo>();
        JavaScriptSerializer j = Util.NewJson();
        string ctx = ContextJson();
        HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seenConts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string continuation = null;

        for (int page = 0; page < maxPages; page++)
        {
            string body = string.IsNullOrEmpty(continuation)
                ? ("{\"context\":" + ctx + ",\"browseId\":\"FEmusic_library_non_music_audio_list\"}")
                : ("{\"context\":" + ctx + ",\"continuation\":" + j.Serialize(continuation) + "}");
            string resp = MusicPost("browse", body);
            if (string.IsNullOrEmpty(resp)) break;
            anyResponseOk = true;

            object root = j.DeserializeObject(resp);
            WalkDict(root, delegate(string key, Dictionary<string, object> n)
            {
                if (key == "musicTwoRowItemRenderer" || key == "musicResponsiveListItemRenderer")
                {
                    string bid = ExtractBrowseId(n);
                    if (string.IsNullOrEmpty(bid) || IsSystemPlaylistBrowseId(bid)) return;
                    if (!seenIds.Add(bid)) return;

                    string title = key == "musicTwoRowItemRenderer" ? (Util.YtText(n, "title") ?? "").Trim() : ExtractFlexColumnText(n, 0);
                    if (string.IsNullOrEmpty(title)) return;
                    string author = key == "musicTwoRowItemRenderer" ? (Util.YtText(n, "subtitle") ?? "").Trim() : ExtractFlexColumnText(n, 1);

                    SyncedPodcastInfo sp = new SyncedPodcastInfo();
                    sp.BrowseId = bid;
                    sp.Title = title;
                    sp.Author = author;
                    sp.ThumbUrl = BestThumb(n) ?? "";
                    list.Add(sp);
                }
            });

            string next = ExtractContinuationToken(root);
            if (string.IsNullOrEmpty(next) || !seenConts.Add(next)) break;
            continuation = next;
        }
        return list;
    }

    static string ExtractAlbumArtistFromSubtitle(string subtitle)
    {
        if (string.IsNullOrEmpty(subtitle)) return "";
        string[] parts = subtitle.Split(new string[] { " \u2022 ", " \u00B7 ", " - " }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i].Trim();
            if (string.IsNullOrEmpty(p)) continue;
            if (string.Equals(p, "Album", StringComparison.OrdinalIgnoreCase)
                || string.Equals(p, "EP", StringComparison.OrdinalIgnoreCase)
                || string.Equals(p, "Single", StringComparison.OrdinalIgnoreCase)
                || string.Equals(p, "Podcast", StringComparison.OrdinalIgnoreCase))
                continue;
            int yr;
            if (p.Length == 4 && int.TryParse(p, out yr) && yr >= 1900 && yr <= 2100) continue;
            return p;
        }
        return "";
    }

    static string ExtractPlaylistSetVideoId(Dictionary<string, object> n)
    {
        if (n == null) return "";
        Dictionary<string, object> pid = Util.DictObj(n, "playlistItemData");
        string svid = Util.DictStr(pid, "playlistSetVideoId");
        if (!string.IsNullOrEmpty(svid)) return svid.Trim();
        string found = "";
        WalkDict(Util.DictObj(n, "menu"), delegate(string k, Dictionary<string, object> d)
        {
            if (!string.IsNullOrEmpty(found)) return;
            if (k == "editPlaylistEndpoint" || k == "action")
            {
                string s = Util.DictStr(d, "setVideoId");
                if (!string.IsNullOrEmpty(s)) found = s.Trim();
            }
            else
            {
                string s2 = Util.DictStr(d, "playlistSetVideoId");
                if (!string.IsNullOrEmpty(s2)) found = s2.Trim();
            }
        });
        return found;
    }

    static string ExtractContinuationToken(object root)
    {
        string found = null;
        WalkDict(root, delegate(string key, Dictionary<string, object> n)
        {
            if (!string.IsNullOrEmpty(found)) return;
            if (key == "nextContinuationData")
            {
                string c = Util.DictStr(n, "continuation");
                if (!string.IsNullOrEmpty(c)) found = c;
            }
            else if (key == "continuationCommand")
            {
                string t = Util.DictStr(n, "token");
                if (!string.IsNullOrEmpty(t)) found = t;
            }
        });
        return found ?? "";
    }

    static string ExtractBrowseId(Dictionary<string, object> item)
    {
        if (item == null) return "";
        Dictionary<string, object> nav = Util.DictObj(item, "navigationEndpoint");
        Dictionary<string, object> be = Util.DictObj(nav, "browseEndpoint");
        string bid = Util.DictStr(be, "browseId");
        if (!string.IsNullOrEmpty(bid)) return bid.Trim();

        object[] cols = item.ContainsKey("flexColumns") ? (item["flexColumns"] as object[]) : null;
        if (cols != null)
        {
            for (int c = 0; c < cols.Length; c++)
            {
                Dictionary<string, object> col = cols[c] as Dictionary<string, object>;
                Dictionary<string, object> fc = Util.DictObj(col, "musicResponsiveListItemFlexColumnRenderer");
                Dictionary<string, object> txt = Util.DictObj(fc, "text");
                object[] runs = txt != null && txt.ContainsKey("runs") ? (txt["runs"] as object[]) : null;
                if (runs == null) continue;
                for (int r = 0; r < runs.Length; r++)
                {
                    Dictionary<string, object> run = runs[r] as Dictionary<string, object>;
                    Dictionary<string, object> rNav = Util.DictObj(run, "navigationEndpoint");
                    Dictionary<string, object> rBe = Util.DictObj(rNav, "browseEndpoint");
                    string rBid = Util.DictStr(rBe, "browseId");
                    if (!string.IsNullOrEmpty(rBid)) return rBid.Trim();
                }
            }
        }
        return "";
    }

    static string ExtractFlexColumnText(Dictionary<string, object> item, int colIdx)
    {
        if (item == null || colIdx < 0) return "";
        object[] cols = item.ContainsKey("flexColumns") ? (item["flexColumns"] as object[]) : null;
        if (cols == null || colIdx >= cols.Length) return "";
        Dictionary<string, object> col = cols[colIdx] as Dictionary<string, object>;
        Dictionary<string, object> fc = Util.DictObj(col, "musicResponsiveListItemFlexColumnRenderer");
        return (Util.YtText(fc, "text") ?? "").Trim();
    }

    static bool IsSystemPlaylistBrowseId(string id)
    {
        if (string.IsNullOrEmpty(id)) return true;
        string s = id.Trim();
        if (string.Equals(s, "VLLM", StringComparison.OrdinalIgnoreCase)
            || string.Equals(s, "LM", StringComparison.OrdinalIgnoreCase)
            || string.Equals(s, "VLSE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(s, "SE", StringComparison.OrdinalIgnoreCase))
            return true;
        return s.StartsWith("FEmusic_", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("VLFEmusic_", StringComparison.OrdinalIgnoreCase);
    }

    static string NormalizePlaylistBrowseId(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        string s = id.Trim();
        if (s.StartsWith("PL", StringComparison.OrdinalIgnoreCase))
            return "VL" + s;
        return s;
    }

    static string StripPlaylistBrowsePrefix(string browseId)
    {
        if (string.IsNullOrEmpty(browseId)) return "";
        string s = browseId.Trim();
        if (s.StartsWith("VL", StringComparison.OrdinalIgnoreCase) && s.Length > 2)
            return s.Substring(2);
        return s;
    }

    static string NormalizeArtistChannelId(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        string s = id.Trim();
        if (s.StartsWith("MPLA", StringComparison.OrdinalIgnoreCase) && s.Length > 4)
            return s.Substring(4);
        return s;
    }
}
