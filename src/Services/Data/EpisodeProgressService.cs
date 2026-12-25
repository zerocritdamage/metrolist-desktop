using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

class EpisodeProgressEntry
{
    public string Src = "";
    public double PositionSec;
    public double DurationSec;
    public bool Completed;
    public long UpdatedUnix;
}

// 1:1 port of shared/state/EpisodeListeningState.kt
static class EpisodeProgressService
{
    static readonly object sync = new object();
    static readonly Dictionary<string, EpisodeProgressEntry> entries = new Dictionary<string, EpisodeProgressEntry>(StringComparer.OrdinalIgnoreCase);
    static long lastWriteTick = 0;

    static string FilePath()
    {
        string dir = Util.AppDataDir();
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        return Path.Combine(dir, "episode_progress.txt");
    }

    static long NowUnix()
    {
        return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
    }

    public static void Load()
    {
        lock (sync)
        {
            entries.Clear();
            try
            {
                string f = FilePath();
                if (!File.Exists(f)) return;
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string[] p = line.Split('\t');
                    if (p.Length < 5 || string.IsNullOrEmpty(p[0])) continue;
                    double pos, dur;
                    bool comp;
                    long ts;
                    double.TryParse(p[1], NumberStyles.Any, CultureInfo.InvariantCulture, out pos);
                    double.TryParse(p[2], NumberStyles.Any, CultureInfo.InvariantCulture, out dur);
                    bool.TryParse(p[3], out comp);
                    long.TryParse(p[4], out ts);
                    entries[p[0]] = new EpisodeProgressEntry
                    {
                        Src = p[0],
                        PositionSec = pos,
                        DurationSec = dur,
                        Completed = comp,
                        UpdatedUnix = ts
                    };
                }
            }
            catch { }
        }
    }

    public static void Save()
    {
        lock (sync)
        {
            SaveLocked();
        }
    }

    static void SaveLocked()
    {
        try
        {
            List<string> lines = new List<string>(entries.Count);
            foreach (EpisodeProgressEntry e in entries.Values)
            {
                string cleanSrc = (e.Src ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                lines.Add(string.Join("\t", new string[]
                {
                    cleanSrc,
                    e.PositionSec.ToString("0.###", CultureInfo.InvariantCulture),
                    e.DurationSec.ToString("0.###", CultureInfo.InvariantCulture),
                    e.Completed ? "true" : "false",
                    e.UpdatedUnix.ToString(CultureInfo.InvariantCulture)
                }));
            }
            File.WriteAllLines(FilePath(), lines.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    public static bool HasEntry(string src)
    {
        if (string.IsNullOrEmpty(src)) return false;
        lock (sync) return entries.ContainsKey(src);
    }

    public static void UpdateProgress(Track t, double posSec, double durSec, bool forceSave)
    {
        if (t == null || string.IsNullOrEmpty(t.Src)) return;
        double effDur = durSec > 0 ? durSec : t.Dur;
        bool shouldTrack = effDur >= 600.0 || HasEntry(t.Src);
        if (!shouldTrack) return;

        lock (sync)
        {
            EpisodeProgressEntry e;
            if (!entries.TryGetValue(t.Src, out e))
            {
                e = new EpisodeProgressEntry { Src = t.Src };
                entries[t.Src] = e;
            }
            e.PositionSec = Math.Max(0.0, posSec);
            if (effDur > 0.0) e.DurationSec = effDur;
            if (e.DurationSec > 0.0 && (posSec >= e.DurationSec * 0.92 || e.DurationSec - posSec <= 30.0))
                e.Completed = true;
            else if (posSec < e.DurationSec * 0.85 && posSec > 2.0 && forceSave)
                e.Completed = false;
            e.UpdatedUnix = NowUnix();

            long nowTick = Environment.TickCount & 0x7fffffff;
            if (forceSave || Math.Abs(nowTick - lastWriteTick) >= 15000)
            {
                lastWriteTick = nowTick;
                SaveLocked();
            }
        }
    }

    public static void SetCompleted(string src, bool completed, int durSec)
    {
        if (string.IsNullOrEmpty(src)) return;
        lock (sync)
        {
            EpisodeProgressEntry e;
            if (!entries.TryGetValue(src, out e))
            {
                e = new EpisodeProgressEntry { Src = src, DurationSec = durSec };
                entries[src] = e;
            }
            e.Completed = completed;
            if (completed && e.DurationSec > 0) e.PositionSec = e.DurationSec;
            else if (!completed && e.PositionSec >= e.DurationSec * 0.92) e.PositionSec = 0.0;
            e.UpdatedUnix = NowUnix();
            SaveLocked();
        }
    }

    public static void Reset(string src)
    {
        if (string.IsNullOrEmpty(src)) return;
        lock (sync)
        {
            if (entries.Remove(src)) SaveLocked();
        }
    }

    public static float GetFraction(string src, int durSec)
    {
        if (string.IsNullOrEmpty(src)) return -1f;
        lock (sync)
        {
            EpisodeProgressEntry e;
            if (!entries.TryGetValue(src, out e)) return -1f;
            if (e.Completed) return 1f;
            double d = durSec > 0 ? durSec : e.DurationSec;
            if (d <= 0.0) return e.PositionSec > 1.0 ? 0.05f : 0f;
            return (float)Math.Max(0.0, Math.Min(0.99, e.PositionSec / d));
        }
    }

    public static List<EpisodeProgressEntry> GetTrackedEntries()
    {
        lock (sync)
        {
            List<EpisodeProgressEntry> list = new List<EpisodeProgressEntry>(entries.Values);
            list.Sort(delegate(EpisodeProgressEntry a, EpisodeProgressEntry b) { return b.UpdatedUnix.CompareTo(a.UpdatedUnix); });
            return list;
        }
    }
}
