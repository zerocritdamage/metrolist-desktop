using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

#if METROLIST_DEV
class PlaybackLogEntry
{
    public long TimestampMs;
    public string EventName = "";
    public string Detail = "";
}
#endif

// 1:1 port of crash/CrashStore.kt & youtube/playback/PlaybackEventLog.kt
static class DiagnosticsLogService
{
#if METROLIST_DEV
    static readonly object sync = new object();
    static readonly List<PlaybackLogEntry> playbackEvents = new List<PlaybackLogEntry>();
#endif

    static string CrashDir()
    {
        string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), BuildInfo.AppDataFolderName);
        d = Path.Combine(d, "crash_logs");
        if (!Directory.Exists(d)) Directory.CreateDirectory(d);
        return d;
    }

#if METROLIST_DEV
    public static void LogPlayback(string eventName, string detail)
    {
        long nowMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        lock (sync)
        {
            playbackEvents.Add(new PlaybackLogEntry
            {
                TimestampMs = nowMs,
                EventName = eventName ?? "",
                Detail = SecurityHelpers.RedactSecrets(detail ?? "")
            });
            if (playbackEvents.Count > 300)
                playbackEvents.RemoveRange(0, playbackEvents.Count - 300);
        }
    }

    public static int PlaybackEventCount
    {
        get { lock (sync) return playbackEvents.Count; }
    }

    public static List<PlaybackLogEntry> GetPlaybackEvents()
    {
        lock (sync) return new List<PlaybackLogEntry>(playbackEvents);
    }

    public static string FormatPlaybackLog()
    {
        List<PlaybackLogEntry> copy = GetPlaybackEvents();
        if (copy.Count == 0) return "No playback events recorded yet.";
        DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        StringBuilder sb = new StringBuilder();
        for (int i = copy.Count - 1; i >= 0; i--)
        {
            PlaybackLogEntry e = copy[i];
            DateTime dt = epoch.AddMilliseconds(e.TimestampMs).ToLocalTime();
            sb.Append('[')
              .Append(dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
              .Append("] ")
              .Append(e.EventName)
              .Append(" - ")
              .AppendLine(e.Detail);
        }
        return sb.ToString();
    }

    public static void ClearPlaybackEvents()
    {
        lock (sync) playbackEvents.Clear();
    }
#endif

    public static void RecordCrash(string source, Exception ex)
    {
        if (ex == null) return;
        try
        {
            string dir = CrashDir();
            string name = "crash_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".log";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Metrolist Crash Report");
            sb.AppendLine("Time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture));
            sb.AppendLine("Source: " + (source ?? "Unknown"));
            sb.AppendLine("OS: " + Environment.OSVersion);
            sb.AppendLine("CLR: " + Environment.Version);
            sb.AppendLine("----------------------------------------");
            sb.AppendLine(SecurityHelpers.RedactSecrets(ex.ToString()));
            File.WriteAllText(Path.Combine(dir, name), sb.ToString(), Encoding.UTF8);

            string[] files = Directory.GetFiles(dir, "crash_*.log");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length - 20; i++)
            {
                try { File.Delete(files[i]); } catch { }
            }
        }
        catch { }
    }

#if METROLIST_DEV
    public static List<string> ListCrashLogFiles()
    {
        List<string> list = new List<string>();
        try
        {
            string dir = CrashDir();
            string[] files = Directory.GetFiles(dir, "*.log");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = files.Length - 1; i >= 0; i--)
                list.Add(files[i]);
        }
        catch { }
        return list;
    }

    public static string ReadCrashLog(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
        try { return File.ReadAllText(path, Encoding.UTF8); }
        catch { return ""; }
    }

    public static void ClearCrashLogs()
    {
        try
        {
            string dir = CrashDir();
            foreach (string f in Directory.GetFiles(dir, "*.log"))
            {
                try { File.Delete(f); } catch { }
            }
        }
        catch { }
    }
#endif
}
