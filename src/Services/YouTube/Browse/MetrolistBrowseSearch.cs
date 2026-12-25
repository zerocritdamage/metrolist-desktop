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

static partial class MetrolistBrowse
{
    // 1:1 port of YouTube.searchSuggestions(WEB_REMIX, query) from YouTube.kt lines 137-163
    public static void FetchSearchSuggestions(string query, Action<List<string>, List<SearchYTItem>> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            List<string> queries = new List<string>();
            List<SearchYTItem> recommended = new List<SearchYTItem>();
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                string body = "{\"context\":" + ContextJson() + ",\"input\":" + j.Serialize(query ?? "") + "}";
                string resp = MusicPost("music/get_search_suggestions", body);
                Dictionary<string, object> root = j.DeserializeObject(resp) as Dictionary<string, object>;
                IList contents = root != null && root.ContainsKey("contents") ? root["contents"] as IList : null;
                if (contents != null)
                {
                    // Section 0: text query suggestions
                    if (contents.Count > 0)
                    {
                        Dictionary<string, object> sec0 = Util.DictObj(contents[0] as Dictionary<string, object>, "searchSuggestionsSectionRenderer");
                        IList c0 = sec0 != null && sec0.ContainsKey("contents") ? sec0["contents"] as IList : null;
                        if (c0 != null)
                        {
                            foreach (object itemObj in c0)
                            {
                                Dictionary<string, object> sr = Util.DictObj(itemObj as Dictionary<string, object>, "searchSuggestionRenderer");
                                string qTxt = Util.YtText(sr, "suggestion");
                                if (!string.IsNullOrEmpty(qTxt)) queries.Add(qTxt);
                            }
                        }
                    }
                    // Section 1: recommended direct YTItems (songs, artists, albums)
                    if (contents.Count > 1)
                    {
                        Dictionary<string, object> sec1 = Util.DictObj(contents[1] as Dictionary<string, object>, "searchSuggestionsSectionRenderer");
                        IList c1 = sec1 != null && sec1.ContainsKey("contents") ? sec1["contents"] as IList : null;
                        if (c1 != null)
                        {
                            foreach (object itemObj in c1)
                            {
                                Dictionary<string, object> mr = Util.DictObj(itemObj as Dictionary<string, object>, "musicResponsiveListItemRenderer");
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
                JavaScriptSerializer j = Util.NewJson();
                string body = "{\"context\":" + ContextJson() + ",\"query\":" + j.Serialize(query ?? "") + "}";
                string resp = MusicPost("search", body);
                object root = j.DeserializeObject(resp);

                WalkDict(root, delegate(string key, Dictionary<string, object> n)
                {
                    if (key == "musicCardShelfRenderer")
                    {
                        string hdrTitle = Util.YtText(Util.DictObj(Util.DictObj(n, "header"), "musicCardShelfHeaderBasicRenderer"), "title") ?? "Top result";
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
                                Dictionary<string, object> mr = Util.DictObj(co as Dictionary<string, object>, "musicResponsiveListItemRenderer");
                                SearchYTItem subItem = ParseSearchResponsiveItem(mr, fallbackArtist, fallbackChannelId);
                                if (subItem != null) sec.Items.Add(subItem);
                            }
                        }
                        if (sec.Items.Count > 0) sections.Add(sec);
                    }
                    else if (key == "musicShelfRenderer")
                    {
                        string secTitle = Util.YtText(n, "title") ?? "Results";
                        IList contents = n.ContainsKey("contents") ? n["contents"] as IList : null;
                        if (contents == null || contents.Count == 0) return;

                        SearchSummarySection sec = new SearchSummarySection { Title = secTitle };
                        foreach (object co in contents)
                        {
                            Dictionary<string, object> mr = Util.DictObj(co as Dictionary<string, object>, "musicResponsiveListItemRenderer");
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
                JavaScriptSerializer j = Util.NewJson();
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
        JavaScriptSerializer j = Util.NewJson();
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

    static string NormalizeS0Url(string u)
    {
        if (string.IsNullOrEmpty(u)) return "";
        if (u.StartsWith("//")) u = "https:" + u;
        u = Regex.Replace(u, @"=w\d+-h\d+.*$", "=w544-h544-l90-rj");
        u = Regex.Replace(u, @"=s\d+.*$", "=s544");
        return u;
    }

    static string FromThumbDict(Dictionary<string, object> d)
    {
        if (d == null) return null;
        string[] listKeys = new string[] { "thumbnails", "sources" };
        for (int k = 0; k < listKeys.Length; k++)
        {
            IList arr = d.ContainsKey(listKeys[k]) ? d[listKeys[k]] as IList : null;
            if (arr != null && arr.Count > 0)
            {
                string last = null;
                for (int i = 0; i < arr.Count; i++)
                {
                    string u = Util.DictStr(arr[i] as Dictionary<string, object>, "url");
                    if (!string.IsNullOrEmpty(u)) last = u;
                }
                if (!string.IsNullOrEmpty(last)) return last.StartsWith("//") ? ("https:" + last) : last;
            }
        }
        string direct = Util.DictStr(d, "url");
        if (!string.IsNullOrEmpty(direct)) return direct.StartsWith("//") ? ("https:" + direct) : direct;
        return null;
    }

    static string FromAvatarDict(Dictionary<string, object> d)
    {
        if (d == null) return null;
        string u = FromThumbDict(d);
        if (!string.IsNullOrEmpty(u)) return u;
        Dictionary<string, object> mtr = Util.DictObj(d, "musicThumbnailRenderer");
        if (mtr != null)
        {
            u = FromThumbDict(mtr) ?? FromThumbDict(Util.DictObj(mtr, "thumbnail"));
            if (!string.IsNullOrEmpty(u)) return u;
        }
        string[] subKeys = new string[]
        {
            "thumbnail", "croppedSquareThumbnailRenderer", "avatar", "image", "avatarViewModel", "channelAvatarViewModel"
        };
        for (int i = 0; i < subKeys.Length; i++)
        {
            Dictionary<string, object> sub = Util.DictObj(d, subKeys[i]);
            u = FromThumbDict(sub) ?? FromThumbDict(Util.DictObj(sub, "thumbnail"));
            if (!string.IsNullOrEmpty(u)) return u;
        }
        return null;
    }

    static string BestChannelThumb(Dictionary<string, object> h)
    {
        if (h == null) return null;
        string[] directKeys = new string[]
        {
            "channelAvatarViewModel", "avatarViewModel", "thumbnail", "foregroundThumbnail", "musicThumbnailRenderer", "backgroundImage"
        };
        for (int i = 0; i < directKeys.Length; i++)
        {
            string u = FromAvatarDict(Util.DictObj(h, directKeys[i]));
            if (!string.IsNullOrEmpty(u)) return NormalizeS0Url(u);
        }
        string found = null;
        WalkDict(h, delegate(string key, Dictionary<string, object> node)
        {
            if (!string.IsNullOrEmpty(found) || key == null) return;
            if (key.IndexOf("avatar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                key.IndexOf("profilePhoto", StringComparison.OrdinalIgnoreCase) >= 0 ||
                key.IndexOf("channelPhoto", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string u = FromAvatarDict(node);
                if (!string.IsNullOrEmpty(u)) found = u;
            }
        });
        return string.IsNullOrEmpty(found) ? null : NormalizeS0Url(found);
    }

    static Dictionary<string, object> FindArtistHeader(Dictionary<string, object> root)
    {
        Dictionary<string, object> header = Util.DictObj(root, "header");
        Dictionary<string, object> imm = Util.DictObj(header, "musicImmersiveHeaderRenderer")
                                      ?? Util.DictObj(header, "musicVisualHeaderRenderer")
                                      ?? Util.DictObj(header, "musicHeaderRenderer")
                                      ?? Util.DictObj(header, "musicDetailHeaderRenderer")
                                      ?? Util.DictObj(header, "musicResponsiveHeaderRenderer");
        if (imm != null) return imm;

        IList tabs = Util.DictObj(Util.DictObj(root, "contents"), "twoColumnBrowseResultsRenderer") != null
            ? (Util.DictObj(Util.DictObj(root, "contents"), "twoColumnBrowseResultsRenderer")["tabs"] as IList)
            : null;
        if (tabs != null && tabs.Count > 0)
        {
            Dictionary<string, object> sl = Util.DictObj(Util.DictObj(Util.DictObj(tabs[0] as Dictionary<string, object>, "tabRenderer"), "content"), "sectionListRenderer");
            IList secContents = sl != null && sl.ContainsKey("contents") ? sl["contents"] as IList : null;
            if (secContents != null)
            {
                for (int i = 0; i < secContents.Count; i++)
                {
                    Dictionary<string, object> rh = Util.DictObj(secContents[i] as Dictionary<string, object>, "musicResponsiveHeaderRenderer");
                    if (rh != null) return rh;
                }
            }
        }
        return null;
    }

}
