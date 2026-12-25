using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// ===============================================================
//  Data
// ===============================================================
class Track
{
    public string Src, Title, Artist = "", Album = "", ChannelId = "";
    public List<KeyValuePair<string, string>> Artists;
    public int Dur, No, Year;
    public bool Meta, Temp;
    public long Stamp;

    static readonly Regex ArtistSplitRx = new Regex(
        @"\s*(?:,|\s&\s|\s/\s|\sfeat\.?\s|\sft\.?\s|\sfeaturing\s|\s\u00D7\s|\sx\s)\s*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<KeyValuePair<string, string>> SplitArtists(string artistStr, List<KeyValuePair<string, string>> explicitArtists, string primaryChannelId)
    {
        List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (explicitArtists != null && explicitArtists.Count > 0)
        {
            for (int i = 0; i < explicitArtists.Count; i++)
            {
                string n = (explicitArtists[i].Key ?? "").Trim();
                if (n.Length == 0 || !seen.Add(n)) continue;
                list.Add(new KeyValuePair<string, string>(n, explicitArtists[i].Value ?? ""));
            }
            if (list.Count > 0) return list;
        }
        if (string.IsNullOrEmpty(artistStr)) return list;
        string[] parts = ArtistSplitRx.Split(artistStr);
        for (int i = 0; i < parts.Length; i++)
        {
            string n = parts[i].Trim();
            if (n.Length == 0 || !seen.Add(n)) continue;
            list.Add(new KeyValuePair<string, string>(n, ""));
        }
        if (list.Count == 1 && !string.IsNullOrEmpty(primaryChannelId))
            list[0] = new KeyValuePair<string, string>(list[0].Key, primaryChannelId);
        return list;
    }

    public bool IsOnline { get { return Src != null && Src.StartsWith("yt:", StringComparison.Ordinal); } }
    public string VideoId { get { return IsOnline ? Src.Substring(3) : null; } }

    public static bool SameIdentity(Track a, Track b)
    {
        if (a == null || b == null) return false;
        if (object.ReferenceEquals(a, b)) return true;
        if (!string.IsNullOrEmpty(a.Src) && string.Equals(a.Src, b.Src, StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.IsNullOrEmpty(a.VideoId) && string.Equals(a.VideoId, b.VideoId, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static string GetShareUrl(Track t)
    {
        if (t == null) return "";
        if (t.IsOnline && !string.IsNullOrEmpty(t.VideoId))
            return "https://music.youtube.com/watch?v=" + t.VideoId;
        return t.Src ?? "";
    }

    static readonly Regex Noise = new Regex(
        @"\s*[\(\[\{][^\)\]\}]*(official|lyric|audio|video|visuali[sz]er|hd|4k|remaster)[^\)\]\}]*[\)\]\}]",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex MetaNoiseRx = new Regex(
        @"^(?:Song|Video|Single|EP|Album|Playlist|Podcast|Episode|Artist|Live|Shorts)$|" +
        @"^\d+(?:[.,]\d+)?\s*[KMB]?\s*\+?\s*(?:views?|plays?|subscribers?|listeners?|monthly\s+listeners?|audience|songs?|tracks?|watching)$|" +
        @"^(?:views?|plays?|subscribers?|listeners?|audience)$|" +
        @"^\d{1,2}:\d{2}(?::\d{2})?$|" +
        @"^(?:19\d{2}|20\d{2})$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsMetadataNoise(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return true;
        string t = token.Trim();
        if (t == "\u2022" || t == "\u00B7" || t == "&" || t == ",") return true;
        return MetaNoiseRx.IsMatch(t);
    }

    public static string CleanArtist(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string s = raw.Trim();
        if (s.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase))
            s = s.Substring(0, s.Length - 8).Trim();

        if (s.IndexOf('\u2022') >= 0 || s.IndexOf('\u00B7') >= 0)
        {
            string[] segs = s.Split(new char[] { '\u2022', '\u00B7' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segs.Length; i++)
            {
                string seg = segs[i].Trim();
                if (IsMetadataNoise(seg)) continue;
                if (seg.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase))
                    seg = seg.Substring(0, seg.Length - 8).Trim();
                if (seg.Length > 0) return seg;
            }
            return "";
        }

        return IsMetadataNoise(s) ? "" : s;
    }

    public static Track FromOnline(string id, string title, string uploader, int dur)
    {
        string t = Noise.Replace(title ?? id, "").Trim();
        string artist = CleanArtist(uploader);

        // Only split title if artist was empty or unknown
        if (string.IsNullOrEmpty(artist) || string.Equals(artist, "Unknown artist", StringComparison.OrdinalIgnoreCase))
        {
            int i = t.IndexOf(" - ", StringComparison.Ordinal);
            if (i > 0 && i < t.Length - 3)
            {
                artist = t.Substring(0, i).Trim();
                t = t.Substring(i + 3).Trim();
            }
        }
        if (t.Length == 0) t = title ?? id;
        Track tr = new Track();
        tr.Src = "yt:" + id;
        tr.Title = t;
        tr.Artist = artist;
        tr.Dur = dur;
        tr.Meta = true;
        return tr;
    }

    public string ArtistShown { get { return string.IsNullOrEmpty(Artist) ? "Unknown artist" : ArtistAliasService.GetDisplay(Artist, ChannelId); } }
    public string AlbumShown { get { return Album ?? ""; } }

    public static Track FromPath(string path)
    {
        Track t = new Track();
        t.Src = path;
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        t.Title = name;
        int i = name.IndexOf(" - ", StringComparison.Ordinal);
        if (i > 0 && i < name.Length - 3)
        {
            t.Artist = name.Substring(0, i).Trim();
            t.Title = name.Substring(i + 3).Trim();
        }
        return t;
    }
}

class Playlist
{
    public string Name;
    public string CoverPath;
    public string RemoteBrowseId = "";
    public string RemoteThumbUrl = "";
    public List<string> Paths = new List<string>();
    public Dictionary<string, string> RemoteSetVideoIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
