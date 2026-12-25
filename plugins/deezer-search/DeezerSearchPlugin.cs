using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Metrolist.Plugins;

namespace DeezerSearchPlugin
{
    public sealed class DeezerSearchProvider : ISearchProviderPlugin
    {
        static readonly Regex RxDeezerUrl = new Regex(
            @"https?://(?:www\.)?deezer\.com(?:/[a-z]{2})?/(track|album|playlist)/(\d+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex RxDigits = new Regex(@"^\d+$", RegexOptions.Compiled);

        IPluginHost host;

        public int ApiVersion { get { return 1; } }
        public string Id { get { return "deezer-search"; } }
        public string Name { get { return "Deezer Search"; } }
        public string Version { get { return "1.0.0"; } }
        public string Author { get { return "zerocritdamage"; } }
        public string Description { get { return "Search Deezer tracks, albums, artists, and playlists with no API key required"; } }
        public string SearchTabLabel { get { return "Deezer"; } }
        public string SearchPlaceholder { get { return "Search Deezer or paste a Deezer link..."; } }

        public IList<PluginSettingField> GetSettingsSchema()
        {
            return new List<PluginSettingField>
            {
                new PluginSettingField
                {
                    Key = "includeCollections",
                    Label = "Include albums, artists & playlists",
                    Description = "Show album, artist, and playlist sections below tracks",
                    Kind = PluginSettingKind.Bool,
                    DefaultValue = "true"
                },
                new PluginSettingField
                {
                    Key = "limit",
                    Label = "Max results per section",
                    Description = "Number of results per section (5-25)",
                    Kind = PluginSettingKind.Text,
                    DefaultValue = "10"
                }
            };
        }

        public void Initialize(IPluginHost pluginHost)
        {
            host = pluginHost;
        }

        public void Shutdown()
        {
            host = null;
        }

        public bool CanHandleUrl(string input)
        {
            string type, id;
            return TryParseDeezerUrl(input, out type, out id);
        }

        static bool TryParseDeezerUrl(string input, out string type, out string id)
        {
            type = "";
            id = "";
            if (string.IsNullOrWhiteSpace(input)) return false;
            Match m = RxDeezerUrl.Match(input.Trim());
            if (!m.Success) return false;
            type = m.Groups[1].Value.ToLowerInvariant();
            id = m.Groups[2].Value;
            return true;
        }

        int GetConfiguredLimit()
        {
            if (host == null) return 10;
            string raw = (host.GetSetting("limit", "10") ?? "10").Trim();
            int n;
            if (!int.TryParse(raw, out n)) return 10;
            if (n < 5) return 5;
            if (n > 25) return 25;
            return n;
        }

        bool GetIncludeCollections()
        {
            if (host == null) return true;
            string raw = (host.GetSetting("includeCollections", "true") ?? "true").Trim();
            return !string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase) && raw != "0";
        }

        string FetchJson(string url, out int status, out string err)
        {
            status = 0;
            err = "";
            Dictionary<string, string> headers = new Dictionary<string, string>();
            headers["Accept"] = "application/json";
            string body = host.HttpGet(url, headers, out status);
            if (status < 200 || status >= 300 || string.IsNullOrEmpty(body))
            {
                err = status > 0 ? ("Deezer API error (HTTP " + status + ").") : "Could not reach Deezer.";
                return null;
            }
            return body;
        }

        static string ExtractDeezerError(Dictionary<string, object> root)
        {
            if (root == null) return "Empty response from Deezer.";
            Dictionary<string, object> errObj = Dict(root, "error");
            if (errObj == null) return "";
            string msg = Str(errObj, "message");
            return !string.IsNullOrEmpty(msg) ? ("Deezer error: " + msg) : "Deezer returned an error.";
        }

        public PluginSearchResult Search(string query)
        {
            PluginSearchResult res = new PluginSearchResult();
            string q = (query ?? "").Trim();
            if (q.Length == 0)
            {
                res.Error = "Enter a search query or paste a Deezer link.";
                return res;
            }
            if (CanHandleUrl(q))
                return ResolveUrl(q);
            if (host == null)
            {
                res.Error = "Plugin is not initialized.";
                return res;
            }

            int limit = GetConfiguredLimit();
            int colLimit = Math.Min(limit, 6);
            string esc = Uri.EscapeDataString(q);
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

            int status;
            string err;
            string trackJson = FetchJson("https://api.deezer.com/search/track?q=" + esc + "&limit=" + limit, out status, out err);
            if (trackJson == null)
            {
                res.Error = err;
                return res;
            }

            try
            {
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(trackJson);
                string apiErr = ExtractDeezerError(root);
                if (!string.IsNullOrEmpty(apiErr))
                {
                    res.Error = apiErr;
                    return res;
                }
                ParseTracksSection(List(root, "data"), "Tracks", "", "", res);
            }
            catch (Exception ex)
            {
                res.Error = "Failed to parse Deezer response: " + ex.Message;
                return res;
            }

            if (GetIncludeCollections())
            {
                TryFetchAlbums(js, "https://api.deezer.com/search/album?q=" + esc + "&limit=" + colLimit, res);
                TryFetchArtists(js, "https://api.deezer.com/search/artist?q=" + esc + "&limit=" + colLimit, res);
                TryFetchPlaylists(js, "https://api.deezer.com/search/playlist?q=" + esc + "&limit=" + colLimit, res);
            }

            return res;
        }

        void TryFetchAlbums(JavaScriptSerializer js, string url, PluginSearchResult res)
        {
            int status;
            string err;
            string json = FetchJson(url, out status, out err);
            if (json == null) return;
            try
            {
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(json);
                IList data = List(root, "data");
                if (data == null || data.Count == 0) return;
                PluginSearchSection sec = new PluginSearchSection { Title = "Albums" };
                for (int i = 0; i < data.Count; i++)
                {
                    Dictionary<string, object> obj = data[i] as Dictionary<string, object>;
                    if (obj == null) continue;
                    string title = Str(obj, "title");
                    if (string.IsNullOrEmpty(title)) continue;
                    string artist = Str(Dict(obj, "artist"), "name");
                    int nbTracks = Int(obj, "nb_tracks", 0);
                    string sub = string.IsNullOrEmpty(artist) ? "Album" : ("Album \u2022 " + artist);
                    if (nbTracks > 0) sub = sub + " \u2022 " + nbTracks + (nbTracks == 1 ? " track" : " tracks");
                    string cover = Str(obj, "cover_medium");
                    if (string.IsNullOrEmpty(cover)) cover = Str(obj, "cover_big");
                    string id = Str(obj, "id");
                    string link = Str(obj, "link");
                    if (string.IsNullOrEmpty(link) && !string.IsNullOrEmpty(id))
                        link = "https://www.deezer.com/album/" + id;
                    sec.Items.Add(new PluginSearchItem
                    {
                        Kind = PluginSearchItemKind.Album,
                        Id = id,
                        Title = title,
                        Artist = artist,
                        Subtitle = sub,
                        ThumbUrl = cover,
                        SourceUrl = link,
                        Explicit = Bool(obj, "explicit_lyrics")
                    });
                }
                if (sec.Items.Count > 0) res.Sections.Add(sec);
            }
            catch { }
        }

        void TryFetchArtists(JavaScriptSerializer js, string url, PluginSearchResult res)
        {
            int status;
            string err;
            string json = FetchJson(url, out status, out err);
            if (json == null) return;
            try
            {
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(json);
                IList data = List(root, "data");
                if (data == null || data.Count == 0) return;
                PluginSearchSection sec = new PluginSearchSection { Title = "Artists" };
                for (int i = 0; i < data.Count; i++)
                {
                    Dictionary<string, object> obj = data[i] as Dictionary<string, object>;
                    if (obj == null) continue;
                    string name = Str(obj, "name");
                    if (string.IsNullOrEmpty(name)) continue;
                    string pic = Str(obj, "picture_medium");
                    if (string.IsNullOrEmpty(pic)) pic = Str(obj, "picture_big");
                    string id = Str(obj, "id");
                    string link = Str(obj, "link");
                    if (string.IsNullOrEmpty(link) && !string.IsNullOrEmpty(id))
                        link = "https://www.deezer.com/artist/" + id;
                    sec.Items.Add(new PluginSearchItem
                    {
                        Kind = PluginSearchItemKind.Artist,
                        Id = id,
                        Title = name,
                        Artist = name,
                        Subtitle = "Artist",
                        ThumbUrl = pic,
                        SourceUrl = link
                    });
                }
                if (sec.Items.Count > 0) res.Sections.Add(sec);
            }
            catch { }
        }

        void TryFetchPlaylists(JavaScriptSerializer js, string url, PluginSearchResult res)
        {
            int status;
            string err;
            string json = FetchJson(url, out status, out err);
            if (json == null) return;
            try
            {
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(json);
                IList data = List(root, "data");
                if (data == null || data.Count == 0) return;
                PluginSearchSection sec = new PluginSearchSection { Title = "Playlists" };
                for (int i = 0; i < data.Count; i++)
                {
                    Dictionary<string, object> obj = data[i] as Dictionary<string, object>;
                    if (obj == null) continue;
                    string title = Str(obj, "title");
                    if (string.IsNullOrEmpty(title)) continue;
                    string owner = Str(Dict(obj, "user"), "name");
                    string sub = string.IsNullOrEmpty(owner) ? "Playlist" : ("Playlist \u2022 " + owner);
                    string pic = Str(obj, "picture_medium");
                    if (string.IsNullOrEmpty(pic)) pic = Str(obj, "picture_big");
                    string id = Str(obj, "id");
                    string link = Str(obj, "link");
                    if (string.IsNullOrEmpty(link) && !string.IsNullOrEmpty(id))
                        link = "https://www.deezer.com/playlist/" + id;
                    sec.Items.Add(new PluginSearchItem
                    {
                        Kind = PluginSearchItemKind.Playlist,
                        Id = id,
                        Title = title,
                        Artist = owner,
                        Subtitle = sub,
                        ThumbUrl = pic,
                        SourceUrl = link
                    });
                }
                if (sec.Items.Count > 0) res.Sections.Add(sec);
            }
            catch { }
        }

        public PluginSearchResult ResolveUrl(string url)
        {
            PluginSearchResult res = new PluginSearchResult();
            if (host == null)
            {
                res.Error = "Plugin is not initialized.";
                return res;
            }
            string type, id;
            if (!TryParseDeezerUrl(url, out type, out id))
            {
                res.Error = "Invalid Deezer track, album, or playlist link.";
                return res;
            }

            int status;
            string err;
            string json = FetchJson("https://api.deezer.com/" + type + "/" + id, out status, out err);
            if (json == null)
            {
                res.Error = err;
                return res;
            }

            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(json);
                string apiErr = ExtractDeezerError(root);
                if (!string.IsNullOrEmpty(apiErr))
                {
                    res.Error = apiErr;
                    return res;
                }

                if (type == "track")
                {
                    PluginSearchItem item = ParseTrackItem(root, "", "", "");
                    if (item != null)
                    {
                        PluginSearchSection sec = new PluginSearchSection { Title = "Track" };
                        sec.Items.Add(item);
                        res.Sections.Add(sec);
                    }
                    else
                    {
                        res.Error = "Deezer track metadata was empty.";
                    }
                    return res;
                }

                string colTitle = Str(root, "title");
                if (string.IsNullOrEmpty(colTitle))
                    colTitle = type == "album" ? "Album" : "Playlist";
                string fallbackArtist = Str(Dict(root, "artist"), "name");
                string fallbackCover = Str(root, type == "album" ? "cover_medium" : "picture_medium");
                if (string.IsNullOrEmpty(fallbackCover))
                    fallbackCover = Str(root, type == "album" ? "cover_big" : "picture_big");
                string fallbackAlbum = type == "album" ? colTitle : "";

                IList data = List(Dict(root, "tracks"), "data");
                ParseTracksSection(data, colTitle, fallbackArtist, fallbackCover, res, fallbackAlbum);
                if (res.Sections.Count == 0)
                    res.Error = "No tracks found in this Deezer " + type + ".";
            }
            catch (Exception ex)
            {
                res.Error = "Failed to parse Deezer link: " + ex.Message;
            }
            return res;
        }

        public List<PluginSearchItem> GetCollectionTracks(PluginSearchItem collection)
        {
            List<PluginSearchItem> items = new List<PluginSearchItem>();
            if (collection == null) return items;
            string url = collection.SourceUrl ?? "";
            if (!CanHandleUrl(url) && !string.IsNullOrEmpty(collection.Id) && RxDigits.IsMatch(collection.Id))
            {
                string kind = collection.Kind == PluginSearchItemKind.Album ? "album" : "playlist";
                url = "https://www.deezer.com/" + kind + "/" + collection.Id;
            }
            if (!CanHandleUrl(url)) return items;
            PluginSearchResult res = ResolveUrl(url);
            if (res != null && res.Sections != null)
            {
                for (int i = 0; i < res.Sections.Count; i++)
                {
                    if (res.Sections[i] != null && res.Sections[i].Items != null)
                        items.AddRange(res.Sections[i].Items);
                }
            }
            return items;
        }

        static void ParseTracksSection(IList data, string sectionTitle, string fallbackArtist, string fallbackCover, PluginSearchResult res)
        {
            ParseTracksSection(data, sectionTitle, fallbackArtist, fallbackCover, res, "");
        }

        static void ParseTracksSection(IList data, string sectionTitle, string fallbackArtist, string fallbackCover, PluginSearchResult res, string fallbackAlbum)
        {
            if (data == null || data.Count == 0) return;
            PluginSearchSection sec = new PluginSearchSection { Title = sectionTitle };
            for (int i = 0; i < data.Count; i++)
            {
                Dictionary<string, object> obj = data[i] as Dictionary<string, object>;
                PluginSearchItem item = ParseTrackItem(obj, fallbackArtist, fallbackCover, fallbackAlbum);
                if (item != null) sec.Items.Add(item);
            }
            if (sec.Items.Count > 0) res.Sections.Add(sec);
        }

        static PluginSearchItem ParseTrackItem(Dictionary<string, object> obj, string fallbackArtist, string fallbackCover, string fallbackAlbum)
        {
            if (obj == null) return null;
            string title = Str(obj, "title");
            if (string.IsNullOrEmpty(title)) return null;
            string artist = Str(Dict(obj, "artist"), "name");
            if (string.IsNullOrEmpty(artist)) artist = fallbackArtist;
            Dictionary<string, object> alb = Dict(obj, "album");
            string albumName = Str(alb, "title");
            if (string.IsNullOrEmpty(albumName)) albumName = fallbackAlbum;
            string cover = Str(alb, "cover_medium");
            if (string.IsNullOrEmpty(cover)) cover = Str(alb, "cover_big");
            if (string.IsNullOrEmpty(cover)) cover = fallbackCover;
            string id = Str(obj, "id");
            string link = Str(obj, "link");
            if (string.IsNullOrEmpty(link) && !string.IsNullOrEmpty(id))
                link = "https://www.deezer.com/track/" + id;
            string sub = !string.IsNullOrEmpty(albumName)
                ? (string.IsNullOrEmpty(artist) ? albumName : (artist + " \u2022 " + albumName))
                : artist;
            return new PluginSearchItem
            {
                Kind = PluginSearchItemKind.Track,
                Id = id,
                Title = title,
                Artist = artist,
                Album = albumName,
                Subtitle = sub,
                ThumbUrl = cover,
                SourceUrl = link,
                DurationSeconds = Math.Max(0, Int(obj, "duration", 0)),
                Explicit = Bool(obj, "explicit_lyrics")
            };
        }

        static Dictionary<string, object> Dict(Dictionary<string, object> parent, string key)
        {
            if (parent == null || string.IsNullOrEmpty(key)) return null;
            object v;
            return parent.TryGetValue(key, out v) ? (v as Dictionary<string, object>) : null;
        }

        static IList List(Dictionary<string, object> parent, string key)
        {
            if (parent == null || string.IsNullOrEmpty(key)) return null;
            object v;
            return parent.TryGetValue(key, out v) ? (v as IList) : null;
        }

        static string Str(Dictionary<string, object> parent, string key)
        {
            if (parent == null || string.IsNullOrEmpty(key)) return "";
            object v;
            return (parent.TryGetValue(key, out v) && v != null) ? v.ToString().Trim() : "";
        }

        static int Int(Dictionary<string, object> parent, string key, int fallback)
        {
            if (parent == null || string.IsNullOrEmpty(key)) return fallback;
            object v;
            if (!parent.TryGetValue(key, out v) || v == null) return fallback;
            long n;
            if (long.TryParse(v.ToString(), out n)) return (int)n;
            return fallback;
        }

        static bool Bool(Dictionary<string, object> parent, string key)
        {
            if (parent == null || string.IsNullOrEmpty(key)) return false;
            object v;
            if (!parent.TryGetValue(key, out v) || v == null) return false;
            bool b;
            return bool.TryParse(v.ToString(), out b) && b;
        }
    }
}
