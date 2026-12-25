using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// 1:1 port of settings/ArtistNameAliases.kt
static class ArtistAliasService
{
    static readonly object sync = new object();
    static readonly Dictionary<string, string> aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    static string FilePath()
    {
        string d = Util.AppDataDir();
        if (!Directory.Exists(d)) Directory.CreateDirectory(d);
        return Path.Combine(d, "artist_aliases.txt");
    }

    static string ChannelKey(string channelId)
    {
        if (string.IsNullOrWhiteSpace(channelId)) return "";
        string c = channelId.Trim();
        if (string.Equals(c, "UC_ARTIST", StringComparison.OrdinalIgnoreCase)) return "";
        return "ch:" + c;
    }

    static string NameKey(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return "";
        return "nm:" + rawName.Trim().ToLowerInvariant();
    }

    public static void Load()
    {
        lock (sync)
        {
            aliases.Clear();
            try
            {
                string f = FilePath();
                if (!File.Exists(f)) return;
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    string[] p = line.Split(new char[] { '\t' }, 2);
                    if (p.Length == 2 && !string.IsNullOrEmpty(p[0]) && !string.IsNullOrWhiteSpace(p[1]))
                        aliases[p[0]] = p[1].Trim();
                }
            }
            catch { }
        }
    }

    public static void Save()
    {
        lock (sync)
        {
            try
            {
                List<string> lines = new List<string>(aliases.Count);
                foreach (KeyValuePair<string, string> kv in aliases)
                {
                    string k = (kv.Key ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                    string v = (kv.Value ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                    if (k.Length > 0 && v.Length > 0) lines.Add(k + "\t" + v);
                }
                File.WriteAllLines(FilePath(), lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }
    }

    public static string GetDisplay(string rawName, string channelId)
    {
        if (string.IsNullOrEmpty(rawName)) return rawName ?? "";
        lock (sync)
        {
            if (aliases.Count == 0) return rawName;
            string ck = ChannelKey(channelId);
            string val;
            if (ck.Length > 0 && aliases.TryGetValue(ck, out val) && !string.IsNullOrEmpty(val))
                return val;
            string nk = NameKey(rawName);
            if (nk.Length > 0 && aliases.TryGetValue(nk, out val) && !string.IsNullOrEmpty(val))
                return val;
        }
        return rawName;
    }

    public static void SetAlias(string rawName, string channelId, string alias)
    {
        string trimmed = (alias ?? "").Trim();
        if (trimmed.Length == 0 || (!string.IsNullOrEmpty(rawName) && string.Equals(trimmed, rawName.Trim(), StringComparison.Ordinal)))
        {
            ClearAlias(rawName, channelId);
            return;
        }
        lock (sync)
        {
            string ck = ChannelKey(channelId);
            if (ck.Length > 0) aliases[ck] = trimmed;
            string nk = NameKey(rawName);
            if (nk.Length > 0) aliases[nk] = trimmed;
        }
        Save();
    }

    public static void ClearAlias(string rawName, string channelId)
    {
        bool changed = false;
        lock (sync)
        {
            string ck = ChannelKey(channelId);
            if (ck.Length > 0 && aliases.Remove(ck)) changed = true;
            string nk = NameKey(rawName);
            if (nk.Length > 0 && aliases.Remove(nk)) changed = true;
        }
        if (changed) Save();
    }
}
