using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// ===============================================================
//  Metrolist Local Taste Profile & Listening Statistics (StatsScreen.kt & Wrapped port)
// ===============================================================
static class Taste
{
    class E { public double W; public long Last; public string Disp; }
    public class StatEntry { public string Key; public int Count; public long Seconds; }
    class PlayEvent { public long Ts; public string Src; public string Artists; public int Sec; }

    static readonly Dictionary<string, E> artists = new Dictionary<string, E>();
    static readonly Dictionary<string, E> terms = new Dictionary<string, E>();
    static readonly Dictionary<string, int> songCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    static readonly List<PlayEvent> events = new List<PlayEvent>();
    public static long TotalListenSeconds = 0;
    public static int TotalTracksPlayed = 0;
    static readonly object lk = new object();
    const double HalfLifeDays = 30.0;
    public static bool Enabled = true;
    public static volatile bool Dirty = false;

    static string FilePath()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "taste.txt");
    }

    static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }

    public static string Key(string s)
    {
        s = (s ?? "").Trim().ToLowerInvariant();
        if (s.EndsWith(" - topic")) s = s.Substring(0, s.Length - 8);
        return s;
    }

    static double Eff(E e, long now)
    {
        double days = Math.Max(0, (now - e.Last) / 86400.0);
        return e.W * Math.Pow(0.5, days / HalfLifeDays);
    }

    static void Add(Dictionary<string, E> d, string key, double delta, string disp)
    {
        if (key.Length == 0) return;
        long now = Now();
        lock (lk)
        {
            E e;
            if (!d.TryGetValue(key, out e)) { e = new E(); d[key] = e; }
            e.W = Math.Max(0, Eff(e, now) + delta);
            e.Last = now;
            if (!string.IsNullOrEmpty(disp)) e.Disp = disp;
        }
        Save();
    }

    public static void RecordStart(Track t)
    {
        if (!Enabled || t == null || string.IsNullOrEmpty(t.Artist)) return;
        List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, "");
        if (parts.Count == 0)
            parts.Add(new KeyValuePair<string, string>(t.Artist, ""));
        double perArtist = parts.Count > 1 ? 0.3 : 0.45;
        foreach (KeyValuePair<string, string> p in parts)
            if (!string.IsNullOrEmpty(p.Key)) Add(artists, Key(p.Key), perArtist, p.Key);
        if (!string.IsNullOrEmpty(t.Title))
            Add(terms, Key(t.ArtistShown), 0.25, t.ArtistShown);
        Dirty = true;
    }

    public static void Played(Track t, double listened, int dur)
    {
        if (t == null) return;
        if (listened >= 5)
        {
            lock (lk)
            {
                TotalListenSeconds += (long)Math.Round(listened);
                if (listened >= 15 && !string.IsNullOrEmpty(t.Src))
                {
                    TotalTracksPlayed++;
                    int c;
                    songCounts.TryGetValue(t.Src, out c);
                    songCounts[t.Src] = c + 1;
                    RecordEventLocked(t.Src, ExtractArtistPipe(t), (int)Math.Round(Math.Max(listened, 0)), Now());
                    Dirty = true;
                }
            }
        }
        if (!Enabled || string.IsNullOrEmpty(t.Artist)) { Save(); return; }
        double frac = dur > 0 ? listened / dur : 0;
        List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, "");
        if (parts.Count == 0) parts.Add(new KeyValuePair<string, string>(t.Artist, ""));
        if (listened >= 30 || frac >= 0.5)
        {
            double delta = frac >= 0.9 ? 1.5 : 1.0;
            foreach (KeyValuePair<string, string> p in parts)
                if (!string.IsNullOrEmpty(p.Key)) Add(artists, Key(p.Key), delta / Math.Max(1, parts.Count * 0.75), p.Key);
            Dirty = true;
            IntegrationsService.ScrobbleTrack(t);
        }
        else if (listened < 8)
        {
            foreach (KeyValuePair<string, string> p in parts)
                if (!string.IsNullOrEmpty(p.Key)) Add(artists, Key(p.Key), -0.2, p.Key);
        }
    }

    public static int GetPlayCount(string src)
    {
        if (string.IsNullOrEmpty(src)) return 0;
        lock (lk)
        {
            int c;
            return songCounts.TryGetValue(src, out c) ? c : 0;
        }
    }

    static string ExtractArtistPipe(Track t)
    {
        if (t == null || string.IsNullOrEmpty(t.Artist)) return "";
        List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, "");
        if (parts.Count == 0) return t.Artist.Replace('|', ' ').Trim();
        StringBuilder sb = new StringBuilder();
        foreach (KeyValuePair<string, string> p in parts)
        {
            string nm = (p.Key ?? "").Replace('|', ' ').Trim();
            if (nm.Length == 0) continue;
            if (sb.Length > 0) sb.Append('|');
            sb.Append(nm);
        }
        return sb.ToString();
    }

    static void RecordEventLocked(string src, string artistPipe, int sec, long ts)
    {
        events.Add(new PlayEvent
        {
            Ts = ts > 0 ? ts : Now(),
            Src = src ?? "",
            Artists = artistPipe ?? "",
            Sec = Math.Max(0, sec)
        });
        if (events.Count > 4000) events.RemoveRange(0, events.Count - 4000);
    }

    public static void RecordTestEvent(string src, string artistsPipe, int sec, long ts)
    {
        if (string.IsNullOrEmpty(src)) return;
        lock (lk)
        {
            int c;
            songCounts.TryGetValue(src, out c);
            songCounts[src] = c + 1;
            TotalListenSeconds += Math.Max(0, sec);
            TotalTracksPlayed++;
            RecordEventLocked(src, artistsPipe ?? "", sec, ts > 0 ? ts : Now());
            Dirty = true;
        }
    }

    public static List<KeyValuePair<string, int>> TopPlayedSources(int n)
    {
        lock (lk)
        {
            return songCounts.OrderByDescending(kv => kv.Value).Take(n).ToList();
        }
    }

    public static List<StatEntry> SongStats(long sinceTs, int max, out int totalUnique)
    {
        lock (lk)
        {
            Dictionary<string, StatEntry> map = new Dictionary<string, StatEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (PlayEvent ev in events)
            {
                if (ev.Ts < sinceTs || string.IsNullOrEmpty(ev.Src)) continue;
                StatEntry se;
                if (!map.TryGetValue(ev.Src, out se))
                {
                    se = new StatEntry { Key = ev.Src };
                    map[ev.Src] = se;
                }
                se.Count++;
                se.Seconds += Math.Max(0, ev.Sec);
            }
            if (sinceTs <= 0)
            {
                foreach (KeyValuePair<string, int> kv in songCounts)
                {
                    if (kv.Value <= 0 || string.IsNullOrEmpty(kv.Key)) continue;
                    StatEntry se;
                    if (!map.TryGetValue(kv.Key, out se))
                    {
                        se = new StatEntry { Key = kv.Key, Count = kv.Value };
                        map[kv.Key] = se;
                    }
                    else if (kv.Value > se.Count)
                    {
                        se.Count = kv.Value;
                    }
                }
            }
            List<StatEntry> list = map.Values
                .OrderByDescending(s => s.Count)
                .ThenByDescending(s => s.Seconds)
                .ToList();
            totalUnique = list.Count;
            return list.Take(Math.Max(0, max)).ToList();
        }
    }

    public static List<StatEntry> ArtistStats(long sinceTs, int max, out int totalUnique)
    {
        lock (lk)
        {
            Dictionary<string, StatEntry> map = new Dictionary<string, StatEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (PlayEvent ev in events)
            {
                if (ev.Ts < sinceTs || string.IsNullOrEmpty(ev.Artists)) continue;
                string[] parts = ev.Artists.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in parts)
                {
                    string disp = raw.Trim();
                    string k = Key(disp);
                    if (k.Length == 0 || !seen.Add(k)) continue;
                    StatEntry se;
                    if (!map.TryGetValue(k, out se))
                    {
                        se = new StatEntry { Key = disp };
                        map[k] = se;
                    }
                    else if (disp.Length > 0)
                    {
                        se.Key = disp;
                    }
                    se.Count++;
                    se.Seconds += Math.Max(0, ev.Sec);
                }
            }
            List<StatEntry> list = map.Values
                .OrderByDescending(s => s.Count)
                .ThenByDescending(s => s.Seconds)
                .ToList();
            totalUnique = list.Count;
            return list.Take(Math.Max(0, max)).ToList();
        }
    }

    public static void Liked(Track t, bool liked)
    {
        if (!Enabled || t == null || string.IsNullOrEmpty(t.Artist)) return;
        List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, "");
        if (parts.Count == 0) parts.Add(new KeyValuePair<string, string>(t.Artist, ""));
        double delta = (liked ? 2.5 : -1.5) / Math.Max(1.0, parts.Count * 0.75);
        foreach (KeyValuePair<string, string> p in parts)
            if (!string.IsNullOrEmpty(p.Key)) Add(artists, Key(p.Key), delta, p.Key);
    }

    public static void Searched(string q)
    {
        if (!Enabled) return;
        Add(terms, Key(q), 0.6, q.Trim());
    }

    public static void ArtistOpened(string name)
    {
        if (!Enabled) return;
        Add(artists, Key(name), 0.8, name);
    }

    public static bool HasData
    {
        get { lock (lk) return artists.Values.Any(e => e.W > 0.5); }
    }

    public static List<string> TopArtists(int n)
    {
        long now = Now();
        lock (lk)
            return artists.Where(kv => Eff(kv.Value, now) >= 0.9)
                .OrderByDescending(kv => Eff(kv.Value, now)).Take(n).Select(kv => kv.Key).ToList();
    }

    public static List<string> ArtistNames(int n)
    {
        long now = Now();
        List<string> rawList;
        lock (lk)
            rawList = artists.Where(kv => Eff(kv.Value, now) >= 0.5)
                .OrderByDescending(kv => Eff(kv.Value, now))
                .Select(kv => string.IsNullOrEmpty(kv.Value.Disp) ? kv.Key : kv.Value.Disp)
                .ToList();
        List<string> res = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in rawList)
        {
            List<KeyValuePair<string, string>> parts = Track.SplitArtists(raw, null, "");
            if (parts.Count == 0 && !string.IsNullOrEmpty(raw))
                parts.Add(new KeyValuePair<string, string>(raw, ""));
            foreach (KeyValuePair<string, string> p in parts)
            {
                string nm = (p.Key ?? "").Trim();
                string nk = Key(nm);
                if (nm.Length > 0 && seen.Add(nk))
                {
                    res.Add(nm);
                    if (res.Count >= n) return res;
                }
            }
        }
        return res;
    }

    public static List<string> TopTerms(int n)
    {
        long now = Now();
        lock (lk)
            return terms.Where(kv => Eff(kv.Value, now) >= 0.5)
                .OrderByDescending(kv => Eff(kv.Value, now)).Take(n).Select(kv => kv.Key).ToList();
    }

    public static double Score(string artist)
    {
        long now = Now();
        lock (lk)
        {
            E e;
            return artists.TryGetValue(Key(artist), out e) ? Eff(e, now) : 0.0;
        }
    }

    public static void Clear()
    {
        lock (lk)
        {
            artists.Clear();
            terms.Clear();
            songCounts.Clear();
            events.Clear();
            TotalListenSeconds = 0;
            TotalTracksPlayed = 0;
        }
        try { File.Delete(FilePath()); } catch { }
    }

    static void Write(StringBuilder sb, char kind, Dictionary<string, E> d)
    {
        foreach (KeyValuePair<string, E> kv in d)
            sb.Append(kind).Append('\t').Append(kv.Key.Replace('\t', ' ').Replace('\n', ' ')).Append('\t')
              .Append(kv.Value.W.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)).Append('\t')
              .Append(kv.Value.Last).Append('\t').Append((kv.Value.Disp ?? "").Replace('\t', ' ').Replace('\n', ' ')).Append('\n');
    }

    static void Save()
    {
        try
        {
            StringBuilder sb = new StringBuilder();
            lock (lk)
            {
                Write(sb, 'A', artists);
                Write(sb, 'T', terms);
                sb.Append("M\t").Append(TotalListenSeconds).Append('\t').Append(TotalTracksPlayed).Append('\n');
                foreach (KeyValuePair<string, int> sc in songCounts)
                {
                    sb.Append("C\t").Append(sc.Key.Replace('\t', ' ').Replace('\n', ' ')).Append('\t').Append(sc.Value).Append('\n');
                }
                foreach (PlayEvent ev in events)
                {
                    sb.Append("P\t").Append(ev.Ts).Append('\t')
                      .Append((ev.Src ?? "").Replace('\t', ' ').Replace('\n', ' ')).Append('\t')
                      .Append((ev.Artists ?? "").Replace('\t', ' ').Replace('\n', ' ')).Append('\t')
                      .Append(ev.Sec).Append('\n');
                }
            }
            File.WriteAllText(FilePath(), sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }

    public static void Load()
    {
        try
        {
            string f = FilePath();
            if (!File.Exists(f)) return;
            lock (lk)
            {
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 2) continue;
                    if (p[0] == "M" && p.Length >= 3)
                    {
                        long.TryParse(p[1], out TotalListenSeconds);
                        int.TryParse(p[2], out TotalTracksPlayed);
                        continue;
                    }
                    if (p[0] == "C" && p.Length >= 3)
                    {
                        int cnt;
                        if (int.TryParse(p[2], out cnt) && cnt > 0) songCounts[p[1]] = cnt;
                        continue;
                    }
                    if (p[0] == "P" && p.Length >= 5)
                    {
                        long ts;
                        int sec;
                        if (long.TryParse(p[1], out ts) && int.TryParse(p[4], out sec))
                            RecordEventLocked(p[2], p[3], sec, ts);
                        continue;
                    }
                    if (p.Length < 4) continue;
                    double w;
                    long last;
                    if (!double.TryParse(p[2], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out w)) continue;
                    if (!long.TryParse(p[3], out last)) continue;
                    E e = new E();
                    e.W = w;
                    e.Last = last;
                    if (p.Length >= 5) e.Disp = p[4];
                    if (p[0] == "A") artists[p[1]] = e;
                    else if (p[0] == "T") terms[p[1]] = e;
                }
            }
        }
        catch { }
    }
}
