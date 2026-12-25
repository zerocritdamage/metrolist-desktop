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

// Artist browse and discography carousel parsing for MetrolistBrowse
static partial class MetrolistBrowse
{
    // 1:1 port of YouTube.artist(browseId) from YouTubeArtistParser.kt & ArtistPage.kt
    public static void FetchArtistBrowse(string channelId, string artistName, ArtistInfo info, List<OnlineItem> outSongs)
    {
        try
        {
            JavaScriptSerializer j = Util.NewJson();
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

            // 2. Parse header across immersive/visual/detail/responsive renderers
            Dictionary<string, object> imm = FindArtistHeader(root);
            if (imm != null)
            {
                string hTitle = Util.YtText(imm, "title");
                if (!string.IsNullOrEmpty(hTitle)) info.Name = hTitle;

                Dictionary<string, object> bannerMtr = Util.DictObj(Util.DictObj(imm, "thumbnail"), "musicThumbnailRenderer")
                                                    ?? Util.DictObj(Util.DictObj(imm, "foregroundThumbnail"), "musicThumbnailRenderer")
                                                    ?? Util.DictObj(Util.DictObj(imm, "backgroundImage"), "musicThumbnailRenderer");
                string bannerUrl = NormalizeS0Url(BestThumb(bannerMtr) ?? "");
                if (!string.IsNullOrEmpty(bannerUrl)) info.Banner = bannerUrl;

                string chAvatar = BestChannelThumb(imm);
                if (!string.IsNullOrEmpty(chAvatar)) info.Avatar = chAvatar;
                else if (!string.IsNullOrEmpty(info.Banner)) info.Avatar = info.Banner;

                string desc = Util.YtText(imm, "description");
                if (!string.IsNullOrEmpty(desc)) info.Bio = desc;

                string monthly = Util.YtText(imm, "monthlyListenerCount");
                if (!string.IsNullOrEmpty(monthly)) info.Audience = monthly;

                Dictionary<string, object> radioBtn = Util.DictObj(Util.DictObj(imm, "startRadioButton"), "buttonRenderer");
                if (radioBtn != null)
                {
                    object disObj;
                    bool isDisabled = radioBtn.TryGetValue("isDisabled", out disObj) && disObj is bool && (bool)disObj;
                    if (!isDisabled)
                    {
                        Dictionary<string, object> nav = Util.DictObj(radioBtn, "navigationEndpoint");
                        Dictionary<string, object> ep = Util.DictObj(nav, "watchEndpoint") ?? Util.DictObj(nav, "watchPlaylistEndpoint");
                        if (ep != null)
                        {
                            info.RadioPlaylistId = Util.DictStr(ep, "playlistId") ?? "";
                            info.RadioVideoId = Util.DictStr(ep, "videoId") ?? "";
                        }
                    }
                }

                Dictionary<string, object> subBtn = Util.DictObj(Util.DictObj(imm, "subscriptionButton"), "subscribeButtonRenderer")
                                                 ?? Util.DictObj(Util.DictObj(imm, "subscriptionButton2"), "subscribeButtonRenderer");
                if (subBtn != null)
                {
                    object subObj;
                    if (subBtn.TryGetValue("subscribed", out subObj) && subObj is bool)
                        info.IsSubscribed = (bool)subObj;
                    string subTxt = Util.YtText(subBtn, "subscriberCountWithSubscribeText")
                                 ?? Util.YtText(subBtn, "longSubscriberCountText")
                                 ?? Util.YtText(subBtn, "shortSubscriberCountText")
                                 ?? Util.YtText(subBtn, "subscriberCountText");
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
            if (outSongs != null)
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
                    string d = Util.YtText(n, "description");
                    if (!string.IsNullOrEmpty(d) && d.Length > (info.Bio ?? "").Length)
                        info.Bio = d;
                    string vc = Util.YtText(n, "subheader");
                    if (!string.IsNullOrEmpty(vc) && string.IsNullOrEmpty(info.ViewCount))
                        info.ViewCount = vc;
                }
                else if (key == "musicShelfRenderer")
                {
                    if (outSongs == null) return;
                    Dictionary<string, object> botBe = Util.DictObj(Util.DictObj(n, "bottomEndpoint"), "browseEndpoint");
                    if (botBe != null && string.IsNullOrEmpty(songsMoreBrowseId))
                    {
                        songsMoreBrowseId = Util.DictStr(botBe, "browseId");
                        songsMoreParams = Util.DictStr(botBe, "params");
                    }
                    IList contents = n.ContainsKey("contents") ? n["contents"] as IList : null;
                    if (contents == null) return;
                    foreach (object co in contents)
                    {
                        Dictionary<string, object> mr = Util.DictObj(co as Dictionary<string, object>, "musicResponsiveListItemRenderer");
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
                    Dictionary<string, object> hdr = Util.DictObj(Util.DictObj(n, "header"), "musicCarouselShelfBasicHeaderRenderer");
                    string secTitle = (Util.YtText(hdr, "title") ?? "").Trim();
                    if (string.IsNullOrEmpty(secTitle)) return;

                    Dictionary<string, object> moreBe = Util.DictObj(Util.DictObj(Util.DictObj(Util.DictObj(hdr, "moreContentButton"), "buttonRenderer"), "navigationEndpoint"), "browseEndpoint")
                                                     ?? Util.DictObj(Util.DictObj(hdr, "title") != null && Util.DictObj(hdr, "title").ContainsKey("runs") && (Util.DictObj(hdr, "title")["runs"] as IList) != null && (Util.DictObj(hdr, "title")["runs"] as IList).Count > 0 ? Util.DictObj(((Util.DictObj(hdr, "title")["runs"] as IList)[0] as Dictionary<string, object>), "navigationEndpoint") : null, "browseEndpoint");
                    string secMoreBrowseId = Util.DictStr(moreBe, "browseId") ?? "";
                    string secMoreParams = Util.DictStr(moreBe, "params") ?? "";

                    IList contents = n.ContainsKey("contents") ? n["contents"] as IList : null;
                    if (contents == null) return;

                    foreach (object co in contents)
                    {
                        Dictionary<string, object> itemDict = co as Dictionary<string, object>;
                        if (itemDict == null) continue;

                        Dictionary<string, object> twoRow = Util.DictObj(itemDict, "musicTwoRowItemRenderer");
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
            if (outSongs != null && !string.IsNullOrEmpty(songsMoreBrowseId) && outSongs.Count <= 6)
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
        string tTitle = Util.YtText(twoRow, "title");
        if (string.IsNullOrEmpty(tTitle)) return null;
        string tSub = Util.YtText(twoRow, "subtitle") ?? "";
        Dictionary<string, object> nav = Util.DictObj(twoRow, "navigationEndpoint");
        Dictionary<string, object> we = Util.DictObj(nav, "watchEndpoint");
        Dictionary<string, object> be = Util.DictObj(nav, "browseEndpoint");
        string vid = Util.DictStr(we, "videoId");
        string bid = Util.DictStr(be, "browseId") ?? "";
        string pageType = Util.DictStr(Util.DictObj(Util.DictObj(be, "browseEndpointContextSupportedConfigs"), "browseEndpointContextMusicConfig"), "pageType") ?? "";
        string aspectRatio = Util.DictStr(twoRow, "aspectRatio") ?? "";

        Dictionary<string, object> playNav = Util.DictObj(Util.DictObj(Util.DictObj(Util.DictObj(twoRow, "thumbnailOverlay"), "musicItemThumbnailOverlayRenderer"), "content"), "musicPlayButtonRenderer");
        Dictionary<string, object> playEp = Util.DictObj(playNav, "playNavigationEndpoint");
        if (string.IsNullOrEmpty(vid))
            vid = Util.DictStr(Util.DictObj(playEp, "watchEndpoint"), "videoId");
        string playPlistId = Util.DictStr(Util.DictObj(playEp, "watchPlaylistEndpoint"), "playlistId")
                          ?? Util.DictStr(Util.DictObj(playEp, "watchEndpoint"), "playlistId");
        if (string.IsNullOrEmpty(bid) && !string.IsNullOrEmpty(playPlistId))
            bid = playPlistId.StartsWith("VL") ? playPlistId : ("VL" + playPlistId);

        string thumb = BestThumb(Util.DictObj(Util.DictObj(twoRow, "thumbnailRenderer"), "musicThumbnailRenderer"));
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
                    JavaScriptSerializer j = Util.NewJson();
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
}
