using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    void SavePlaylists()
    {
        if (skipSaveOnExit) return;
        try
        {
            List<string> l = new List<string>();
            foreach (Playlist p in playlists)
            {
                string meta = "#" + Util.SanitizeField(p.Name) + "\t" + Util.SanitizeField(p.CoverPath) + "\t" + Util.SanitizeField(p.RemoteBrowseId) + "\t" + Util.SanitizeField(p.RemoteThumbUrl);
                l.Add(meta.TrimEnd('\t'));
                l.AddRange(p.Paths);
            }
            File.WriteAllLines(Path.Combine(AppDir(), "playlists.txt"), l.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadPlaylists()
    {
        try
        {
            string f = Path.Combine(AppDir(), "playlists.txt");
            if (File.Exists(f))
            {
                Playlist p = null;
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    if (line.Length == 0) continue;
                    if (line[0] == '#')
                    {
                        string[] parts = line.Substring(1).Split('\t');
                        p = new Playlist();
                        p.Name = parts.Length > 0 ? parts[0] : "";
                        if (parts.Length > 1 && !string.IsNullOrEmpty(parts[1])) p.CoverPath = parts[1];
                        if (parts.Length > 2 && !string.IsNullOrEmpty(parts[2])) p.RemoteBrowseId = parts[2];
                        if (parts.Length > 3 && !string.IsNullOrEmpty(parts[3])) p.RemoteThumbUrl = parts[3];
                        playlists.Add(p);
                    }
                    else if (p != null) p.Paths.Add(line);
                }
            }
        }
        catch { }
        if (playlists.Count == 0 || playlists[0].Name != "Liked songs")
        {
            Playlist liked = new Playlist();
            liked.Name = "Liked songs";
            playlists.Insert(0, liked);
        }
        foreach (string p in playlists[0].Paths) likedSet.Add(p);
        LoadAutoPlaylistCovers();
        LoadSyncedArtists();
        LoadSyncedAlbums();
        LoadSyncedPodcasts();
    }

    void SaveSyncedArtists()
    {
        if (skipSaveOnExit) return;
        try
        {
            List<string> lines = new List<string>();
            foreach (SyncedArtistInfo a in syncedAccountArtists)
            {
                if (a == null || string.IsNullOrEmpty(a.Name)) continue;
                lines.Add(Util.SanitizeField(a.Name) + "\t" + Util.SanitizeField(a.ChannelId) + "\t" + Util.SanitizeField(a.ThumbUrl) + "\t" + Util.SanitizeField(a.SubscriberText));
            }
            File.WriteAllLines(Path.Combine(AppDir(), "account_artists.txt"), lines.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadSyncedArtists()
    {
        syncedAccountArtists.Clear();
        try
        {
            string f = Path.Combine(AppDir(), "account_artists.txt");
            if (!File.Exists(f)) return;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 1 || string.IsNullOrEmpty(parts[0])) continue;
                SyncedArtistInfo a = new SyncedArtistInfo();
                a.Name = parts[0].Trim();
                a.ChannelId = parts.Length > 1 ? parts[1].Trim() : "";
                a.ThumbUrl = parts.Length > 2 ? parts[2].Trim() : "";
                a.SubscriberText = parts.Length > 3 ? parts[3].Trim() : "";
                syncedAccountArtists.Add(a);
                if (!string.IsNullOrEmpty(a.ChannelId)) subscribedArtists.Add(a.ChannelId);
                if (!string.IsNullOrEmpty(a.Name)) subscribedArtists.Add(a.Name);
            }
        }
        catch { }
    }

    void SaveSyncedAlbums()
    {
        if (skipSaveOnExit) return;
        try
        {
            List<string> lines = new List<string>();
            foreach (SyncedAlbumInfo a in syncedAccountAlbums)
            {
                if (a == null || string.IsNullOrEmpty(a.Title)) continue;
                lines.Add(Util.SanitizeField(a.Title) + "\t" + Util.SanitizeField(a.Artist) + "\t" + Util.SanitizeField(a.BrowseId) + "\t" + Util.SanitizeField(a.ThumbUrl) + "\t" + Util.SanitizeField(a.Subtitle));
            }
            File.WriteAllLines(Path.Combine(AppDir(), "account_albums.txt"), lines.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadSyncedAlbums()
    {
        syncedAccountAlbums.Clear();
        try
        {
            string f = Path.Combine(AppDir(), "account_albums.txt");
            if (!File.Exists(f)) return;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 1 || string.IsNullOrEmpty(parts[0])) continue;
                SyncedAlbumInfo a = new SyncedAlbumInfo();
                a.Title = parts[0].Trim();
                a.Artist = parts.Length > 1 ? parts[1].Trim() : "";
                a.BrowseId = parts.Length > 2 ? parts[2].Trim() : "";
                a.ThumbUrl = parts.Length > 3 ? parts[3].Trim() : "";
                a.Subtitle = parts.Length > 4 ? parts[4].Trim() : "";
                syncedAccountAlbums.Add(a);
            }
        }
        catch { }
    }

    void SaveSyncedPodcasts()
    {
        if (skipSaveOnExit) return;
        try
        {
            List<string> lines = new List<string>();
            foreach (SyncedPodcastInfo p in syncedAccountPodcasts)
            {
                if (p == null || string.IsNullOrEmpty(p.Title)) continue;
                lines.Add("#SHOW\t" + Util.SanitizeField(p.Title) + "\t" + Util.SanitizeField(p.Author) + "\t" + Util.SanitizeField(p.BrowseId) + "\t" + Util.SanitizeField(p.ThumbUrl));
            }
            foreach (string epSrc in syncedSavedEpisodeSrcs)
            {
                if (!string.IsNullOrEmpty(epSrc))
                    lines.Add("#EP\t" + Util.SanitizeField(epSrc));
            }
            File.WriteAllLines(Path.Combine(AppDir(), "account_podcasts.txt"), lines.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadSyncedPodcasts()
    {
        syncedAccountPodcasts.Clear();
        syncedSavedEpisodeSrcs.Clear();
        try
        {
            string f = Path.Combine(AppDir(), "account_podcasts.txt");
            if (!File.Exists(f)) return;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] parts = line.Split('\t');
                if (parts.Length >= 2 && parts[0] == "#SHOW" && !string.IsNullOrEmpty(parts[1]))
                {
                    SyncedPodcastInfo sp = new SyncedPodcastInfo();
                    sp.Title = parts[1].Trim();
                    sp.Author = parts.Length > 2 ? parts[2].Trim() : "";
                    sp.BrowseId = parts.Length > 3 ? parts[3].Trim() : "";
                    sp.ThumbUrl = parts.Length > 4 ? parts[4].Trim() : "";
                    syncedAccountPodcasts.Add(sp);
                }
                else if (parts.Length >= 2 && parts[0] == "#EP" && !string.IsNullOrEmpty(parts[1]))
                {
                    syncedSavedEpisodeSrcs.Add(parts[1].Trim());
                }
            }
        }
        catch { }
    }

    void SaveAutoPlaylistCovers()
    {
        try
        {
            List<string> lines = new List<string>();
            foreach (KeyValuePair<string, string> kv in autoPlaylistCovers)
            {
                if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                    lines.Add(kv.Key + "\t" + kv.Value);
            }
            File.WriteAllLines(Path.Combine(AppDir(), "autocovers.txt"), lines.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadAutoPlaylistCovers()
    {
        autoPlaylistCovers.Clear();
        try
        {
            string f = Path.Combine(AppDir(), "autocovers.txt");
            if (!File.Exists(f)) return;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] parts = line.Split(new char[] { '\t' }, 2);
                if (parts.Length == 2 && !string.IsNullOrEmpty(parts[0]) && !string.IsNullOrEmpty(parts[1]))
                    autoPlaylistCovers[parts[0].Trim()] = parts[1].Trim();
            }
        }
        catch { }
    }

    void SaveCache()
    {
        if (skipSaveOnExit) return;
        try
        {
            StringBuilder sb = new StringBuilder();
            foreach (Track t in library)
            {
                if (t.Temp || !t.Meta) continue;
                sb.Append(t.Src).Append('\t').Append(t.Stamp).Append('\t')
                  .Append(Util.SanitizeField(t.Title)).Append('\t').Append(Util.SanitizeField(t.Artist)).Append('\t')
                  .Append(Util.SanitizeField(t.Album)).Append('\t').Append(t.Dur).Append('\t').Append(t.No).Append('\n');
            }
            File.WriteAllText(Path.Combine(AppDir(), "library.cache"), sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadCache()
    {
        try
        {
            string f = Path.Combine(AppDir(), "library.cache");
            if (!File.Exists(f)) return;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length < 7 || !File.Exists(p[0])) continue;
                Track t = new Track();
                t.Src = p[0];
                long.TryParse(p[1], out t.Stamp);
                t.Title = p[2];
                t.Artist = p[3];
                t.Album = p[4];
                int.TryParse(p[5], out t.Dur);
                int.TryParse(p[6], out t.No);
                t.Meta = true;
                if (!byPath.ContainsKey(t.Src)) { library.Add(t); byPath[t.Src] = t; }
                ApplyTrackOverride(t);
            }
        }
        catch { }
    }

    void SaveTrackOverrides()
    {
        try
        {
            List<string> lines = new List<string>();
            foreach (KeyValuePair<string, KeyValuePair<string, string>> kv in trackOverrides)
            {
                lines.Add(Util.SanitizeField(kv.Key) + "\t" + Util.SanitizeField(kv.Value.Key) + "\t" + Util.SanitizeField(kv.Value.Value));
            }
            File.WriteAllLines(Path.Combine(AppDir(), "track_overrides.txt"), lines.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadTrackOverrides()
    {
        try
        {
            trackOverrides.Clear();
            string f = Path.Combine(AppDir(), "track_overrides.txt");
            if (!File.Exists(f)) return;
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length >= 3 && p[0].Length > 0)
                    trackOverrides[p[0]] = new KeyValuePair<string, string>(p[1], p[2]);
            }
        }
        catch { }
    }

    void SaveRecentSearches()
    {
        try
        {
            List<string> lines = new List<string>();
            for (int i = 0; i < searchHistoryTerms.Count; i++)
            {
                string term = (searchHistoryTerms[i] ?? "").Trim();
                if (!string.IsNullOrEmpty(term))
                    lines.Add("Q\t" + Util.SanitizeField(term));
            }
            for (int i = 0; i < recentSearchItems.Count; i++)
            {
                RecentSearchItem it = recentSearchItems[i];
                if (it == null) continue;
                lines.Add(string.Concat(
                    "I\t", it.Kind.ToString(), "\t", Util.SanitizeField(it.Id), "\t", Util.SanitizeField(it.Title), "\t",
                    Util.SanitizeField(it.Artist), "\t", Util.SanitizeField(it.Subtitle), "\t", Util.SanitizeField(it.ThumbUrl), "\t",
                    Util.SanitizeField(it.ChannelId), "\t", Util.SanitizeField(it.BrowseId), "\t", it.Dur.ToString()));
            }
            File.WriteAllLines(Path.Combine(AppDir(), "recent_searches.txt"), lines.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    void LoadRecentSearches()
    {
        try
        {
            string f = Path.Combine(AppDir(), "recent_searches.txt");
            if (!File.Exists(f)) return;
            searchHistoryTerms.Clear();
            recentSearchItems.Clear();
            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                if (string.IsNullOrEmpty(line)) continue;
                string[] p = line.Split('\t');
                if (p.Length >= 2 && p[0] == "Q")
                {
                    string q = p[1].Trim();
                    if (!string.IsNullOrEmpty(q) && !searchHistoryTerms.Any(x => string.Equals(x, q, StringComparison.OrdinalIgnoreCase)))
                        searchHistoryTerms.Add(q);
                }
                else if (p.Length >= 10 && p[0] == "I")
                {
                    RecentSearchItem it = new RecentSearchItem();
                    int.TryParse(p[1], out it.Kind);
                    it.Id = p[2].Trim();
                    it.Title = p[3].Trim();
                    it.Artist = p[4].Trim();
                    it.Subtitle = p[5].Trim();
                    it.ThumbUrl = p[6].Trim();
                    it.ChannelId = p[7].Trim();
                    it.BrowseId = p[8].Trim();
                    int.TryParse(p[9], out it.Dur);
                    if (!string.IsNullOrEmpty(it.Title) || !string.IsNullOrEmpty(it.Id) || !string.IsNullOrEmpty(it.BrowseId))
                        recentSearchItems.Add(it);
                }
            }
        }
        catch { }
    }

    void ApplyTrackOverride(Track t)
    {
        if (t == null || string.IsNullOrEmpty(t.Src)) return;
        KeyValuePair<string, string> ov;
        if (trackOverrides.TryGetValue(t.Src, out ov))
        {
            if (!string.IsNullOrEmpty(ov.Key)) t.Title = ov.Key;
            if (!string.IsNullOrEmpty(ov.Value))
            {
                t.Artist = ov.Value;
                t.Artists = null;
            }
        }
    }
}
