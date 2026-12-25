using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class AutoEqEntry
{
    public string Name = "";
    public string Source = "";
    public string Rig = "";
    public string Form = "";
    public string Path = "";
}

class AutoEqModel
{
    public string Name = "";
    public List<AutoEqEntry> Entries = new List<AutoEqEntry>();
}

class SavedEqProfile
{
    public string Name = "";
    public double PreampDb = 0.0;
    public List<MpvPlayer.MetroEqBand> Bands = new List<MpvPlayer.MetroEqBand>();
}

class TempoPitchPreset
{
    public string Name = "";
    public double Speed = 1.0;
    public double PitchSemitones = 0.0;
}

static class AutoEqService
{
    const string ResultsUrl = "https://raw.githubusercontent.com/jaakkopasanen/AutoEq/master/results";
    static readonly Regex IndexLineRegex = new Regex(@"^- \[(.+)]\(\./(.+)\) by (.+?)(?: on (.+))?$", RegexOptions.Compiled);
    static readonly Regex ParenStripRegex = new Regex(@"\s*\([^)]*\)", RegexOptions.Compiled);
    static readonly Regex PreampRegex = new Regex(@"Preamp:\s*([+-]?[\d.]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex FcRegex = new Regex(@"Fc\s+([\d.]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex GainRegex = new Regex(@"Gain\s+([+-]?[\d.]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex QRegex = new Regex(@"Q\s+([\d.]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly object CacheLock = new object();
    static List<AutoEqModel> cachedModels;

    static string AppDataDir()
    {
        string d = Util.AppDataDir();
        Directory.CreateDirectory(d);
        return d;
    }

    static string ProfilesPath()
    {
        return System.IO.Path.Combine(AppDataDir(), "eq_profiles.txt");
    }

    static string IndexCachePath()
    {
        return System.IO.Path.Combine(AppDataDir(), "autoeq_index.md");
    }

    public static List<AutoEqEntry> ParseAutoEqIndex(string markdown)
    {
        List<AutoEqEntry> list = new List<AutoEqEntry>();
        if (string.IsNullOrEmpty(markdown)) return list;
        string[] lines = markdown.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line[0] != '-') continue;
            Match m = IndexLineRegex.Match(line);
            if (!m.Success) continue;
            string name = m.Groups[1].Value.Trim();
            string path = m.Groups[2].Value.Trim();
            string source = m.Groups[3].Value.Trim();
            string rig = m.Groups[4].Success ? m.Groups[4].Value.Trim() : "";
            string[] segs = path.Split('/');
            if (segs.Length < 2) continue;
            string formDir = segs[1];
            int p20 = formDir.LastIndexOf("%20", StringComparison.OrdinalIgnoreCase);
            string form = p20 >= 0 ? formDir.Substring(p20 + 3) : formDir;
            AutoEqEntry e = new AutoEqEntry();
            e.Name = name;
            e.Path = path;
            e.Source = source;
            e.Rig = rig;
            e.Form = form;
            list.Add(e);
        }
        return list;
    }

    public static List<AutoEqModel> GroupAutoEqModels(List<AutoEqEntry> entries)
    {
        Dictionary<string, List<AutoEqEntry>> byName = new Dictionary<string, List<AutoEqEntry>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> displayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (entries != null)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                AutoEqEntry e = entries[i];
                if (e == null || string.IsNullOrEmpty(e.Name)) continue;
                string key = ParenStripRegex.Replace(e.Name, "").Trim();
                if (key.Length == 0) key = e.Name;
                List<AutoEqEntry> bucket;
                if (!byName.TryGetValue(key, out bucket))
                {
                    bucket = new List<AutoEqEntry>();
                    byName[key] = bucket;
                    displayNames[key] = key;
                }
                bucket.Add(e);
            }
        }
        List<AutoEqModel> models = new List<AutoEqModel>(byName.Count);
        foreach (KeyValuePair<string, List<AutoEqEntry>> kv in byName)
        {
            AutoEqModel m = new AutoEqModel();
            m.Name = displayNames[kv.Key];
            m.Entries = kv.Value;
            models.Add(m);
        }
        models.Sort(delegate(AutoEqModel a, AutoEqModel b)
        {
            return StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        });
        return models;
    }

    public static List<AutoEqModel> SearchAutoEqModels(List<AutoEqModel> models, string query)
    {
        List<AutoEqModel> res = new List<AutoEqModel>();
        if (models == null) return res;
        string needle = (query ?? "").Trim().ToLowerInvariant();
        if (needle.Length == 0)
        {
            res.AddRange(models);
            return res;
        }
        string[] words = Regex.Split(needle, @"\s+");
        for (int i = 0; i < models.Count; i++)
        {
            AutoEqModel m = models[i];
            if (m == null || string.IsNullOrEmpty(m.Name)) continue;
            string low = m.Name.ToLowerInvariant();
            bool ok = true;
            for (int w = 0; w < words.Length; w++)
            {
                if (words[w].Length > 0 && low.IndexOf(words[w], StringComparison.Ordinal) < 0)
                {
                    ok = false;
                    break;
                }
            }
            if (ok) res.Add(m);
        }
        string firstWord = words.Length > 0 ? words[0] : needle;
        res.Sort(delegate(AutoEqModel a, AutoEqModel b)
        {
            int ra = RankSearchModel(a.Name.ToLowerInvariant(), needle, firstWord);
            int rb = RankSearchModel(b.Name.ToLowerInvariant(), needle, firstWord);
            if (ra != rb) return ra.CompareTo(rb);
            return StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        });
        return res;
    }

    static int RankSearchModel(string name, string needle, string firstWord)
    {
        if (name == needle) return 0;
        if (name.StartsWith(needle, StringComparison.Ordinal)) return 1;
        string[] parts = name.Split(new char[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].StartsWith(firstWord, StringComparison.Ordinal)) return 2;
        }
        return 3;
    }

    public static bool ParseParametricEqText(string content, out double preampDb, out List<MpvPlayer.MetroEqBand> bands)
    {
        preampDb = 0.0;
        bands = new List<MpvPlayer.MetroEqBand>();
        if (string.IsNullOrEmpty(content)) return false;

        string[] lines = content.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.IndexOf("Preamp:", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Match mp = PreampRegex.Match(line);
                double pv;
                if (mp.Success && double.TryParse(mp.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out pv))
                    preampDb = Math.Max(-24.0, Math.Min(12.0, pv));
            }
            if (line.IndexOf("Fc", StringComparison.OrdinalIgnoreCase) >= 0 &&
                line.IndexOf("Gain", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Match mFc = FcRegex.Match(line);
                Match mGain = GainRegex.Match(line);
                Match mQ = QRegex.Match(line);
                double fc, gain, q = 1.42;
                if (mFc.Success && mGain.Success &&
                    double.TryParse(mFc.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out fc) &&
                    double.TryParse(mGain.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out gain))
                {
                    if (mQ.Success)
                    {
                        double parsedQ;
                        if (double.TryParse(mQ.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out parsedQ))
                            q = parsedQ;
                    }
                    bands.Add(new MpvPlayer.MetroEqBand(
                        Math.Max(20.0, Math.Min(20000.0, fc)),
                        Math.Max(-24.0, Math.Min(24.0, gain)),
                        Math.Max(0.1, Math.Min(20.0, q)),
                        true));
                }
            }
        }
        if (bands.Count == 0) return false;
        bands.Sort(delegate(MpvPlayer.MetroEqBand a, MpvPlayer.MetroEqBand b) { return a.Freq.CompareTo(b.Freq); });
        return true;
    }

    static string DownloadText(string url)
    {
        try
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
        }
        catch { }
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = "GET";
        req.UserAgent = "Metrolist-Desktop/1.0";
        req.Timeout = 20000;
        req.ReadWriteTimeout = 20000;
        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
        using (Stream s = resp.GetResponseStream())
        using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
            return sr.ReadToEnd();
    }

    public static void FetchModelsAsync(Action<List<AutoEqModel>, string> callback)
    {
        lock (CacheLock)
        {
            if (cachedModels != null && cachedModels.Count > 0)
            {
                List<AutoEqModel> snap = cachedModels;
                if (callback != null) callback(snap, null);
                return;
            }
        }

        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                string cacheFile = IndexCachePath();
                string md = null;
                if (File.Exists(cacheFile))
                {
                    DateTime mtime = File.GetLastWriteTimeUtc(cacheFile);
                    if ((DateTime.UtcNow - mtime).TotalDays < 7.0)
                    {
                        try { md = File.ReadAllText(cacheFile, Encoding.UTF8); } catch { md = null; }
                    }
                }
                if (string.IsNullOrEmpty(md))
                {
                    md = DownloadText(ResultsUrl + "/INDEX.md");
                    if (!string.IsNullOrEmpty(md))
                    {
                        try { File.WriteAllText(cacheFile, md, Encoding.UTF8); } catch { }
                    }
                }
                List<AutoEqModel> parsed = GroupAutoEqModels(ParseAutoEqIndex(md));
                if (parsed.Count == 0)
                {
                    if (callback != null) callback(null, "Empty AutoEQ catalog");
                    return;
                }
                lock (CacheLock) { cachedModels = parsed; }
                if (callback != null) callback(parsed, null);
            }
            catch (Exception ex)
            {
                if (callback != null) callback(null, ex.Message);
            }
        });
    }

    public static void FetchProfileAsync(AutoEqEntry entry, Action<SavedEqProfile, string> callback)
    {
        if (entry == null || string.IsNullOrEmpty(entry.Path))
        {
            if (callback != null) callback(null, "Invalid AutoEQ entry");
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                int slash = entry.Path.LastIndexOf('/');
                string leaf = slash >= 0 ? entry.Path.Substring(slash + 1) : entry.Path;
                string url = ResultsUrl + "/" + entry.Path + "/" + leaf + "%20ParametricEQ.txt";
                string txt = DownloadText(url);
                double preamp;
                List<MpvPlayer.MetroEqBand> bands;
                if (!ParseParametricEqText(txt, out preamp, out bands))
                {
                    if (callback != null) callback(null, "Invalid AutoEQ profile format");
                    return;
                }
                SavedEqProfile p = new SavedEqProfile();
                p.Name = entry.Name;
                p.PreampDb = preamp;
                p.Bands = bands;
                if (callback != null) callback(p, null);
            }
            catch (Exception ex)
            {
                if (callback != null) callback(null, ex.Message);
            }
        });
    }

    public static List<SavedEqProfile> LoadSavedProfiles()
    {
        List<SavedEqProfile> list = new List<SavedEqProfile>();
        try
        {
            string f = ProfilesPath();
            if (!File.Exists(f)) return list;
            foreach (string raw in File.ReadAllLines(f, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string[] cols = raw.Split('\t');
                if (cols.Length < 3) continue;
                string name = cols[0].Trim();
                double preamp = 0.0;
                double.TryParse(cols[1], NumberStyles.Any, CultureInfo.InvariantCulture, out preamp);
                List<MpvPlayer.MetroEqBand> bands = new List<MpvPlayer.MetroEqBand>();
                string[] bParts = cols[2].Split('|');
                for (int i = 0; i < bParts.Length; i++)
                {
                    string[] kv = bParts[i].Split(':');
                    if (kv.Length < 4) continue;
                    double fr, gn, q;
                    int en;
                    if (double.TryParse(kv[0], NumberStyles.Any, CultureInfo.InvariantCulture, out fr) &&
                        double.TryParse(kv[1], NumberStyles.Any, CultureInfo.InvariantCulture, out gn) &&
                        double.TryParse(kv[2], NumberStyles.Any, CultureInfo.InvariantCulture, out q) &&
                        int.TryParse(kv[3], NumberStyles.Any, CultureInfo.InvariantCulture, out en))
                    {
                        bands.Add(new MpvPlayer.MetroEqBand(
                            Math.Max(20.0, Math.Min(20000.0, fr)),
                            Math.Max(-24.0, Math.Min(24.0, gn)),
                            Math.Max(0.1, Math.Min(20.0, q)),
                            en != 0));
                    }
                }
                if (!string.IsNullOrEmpty(name) && bands.Count > 0)
                {
                    SavedEqProfile sp = new SavedEqProfile();
                    sp.Name = name;
                    sp.PreampDb = Math.Max(-24.0, Math.Min(12.0, preamp));
                    sp.Bands = bands;
                    list.Add(sp);
                }
            }
        }
        catch { }
        return list;
    }

    static void WriteSavedProfiles(List<SavedEqProfile> list)
    {
        try
        {
            List<string> lines = new List<string>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                SavedEqProfile p = list[i];
                if (p == null || string.IsNullOrEmpty(p.Name) || p.Bands == null || p.Bands.Count == 0) continue;
                string safeName = p.Name.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
                List<string> bs = new List<string>(p.Bands.Count);
                for (int b = 0; b < p.Bands.Count; b++)
                {
                    MpvPlayer.MetroEqBand mb = p.Bands[b];
                    bs.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.##}:{1:0.##}:{2:0.##}:{3}", mb.Freq, mb.Gain, mb.Q, mb.Enabled ? 1 : 0));
                }
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0}\t{1:0.##}\t{2}", safeName, p.PreampDb, string.Join("|", bs.ToArray())));
            }
            File.WriteAllLines(ProfilesPath(), lines.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    public static void SaveProfile(SavedEqProfile profile)
    {
        if (profile == null || string.IsNullOrWhiteSpace(profile.Name) || profile.Bands == null || profile.Bands.Count == 0) return;
        List<SavedEqProfile> list = LoadSavedProfiles();
        SavedEqProfile copy = new SavedEqProfile();
        copy.Name = profile.Name.Trim();
        copy.PreampDb = profile.PreampDb;
        copy.Bands = new List<MpvPlayer.MetroEqBand>(profile.Bands.Count);
        for (int i = 0; i < profile.Bands.Count; i++)
            copy.Bands.Add(profile.Bands[i].Clone());

        bool replaced = false;
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i].Name, copy.Name, StringComparison.OrdinalIgnoreCase))
            {
                list[i] = copy;
                replaced = true;
                break;
            }
        }
        if (!replaced) list.Add(copy);
        WriteSavedProfiles(list);
    }

    public static bool DeleteProfile(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        List<SavedEqProfile> list = LoadSavedProfiles();
        bool removed = false;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (string.Equals(list[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                list.RemoveAt(i);
                removed = true;
            }
        }
        if (removed) WriteSavedProfiles(list);
        return removed;
    }

    public static bool RenameProfile(string oldName, string newName)
    {
        if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName)) return false;
        List<SavedEqProfile> list = LoadSavedProfiles();
        string cleanNew = newName.Trim();
        int idx = -1;
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i].Name, oldName, StringComparison.OrdinalIgnoreCase))
                idx = i;
            else if (string.Equals(list[i].Name, cleanNew, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        if (idx < 0) return false;
        list[idx].Name = cleanNew;
        WriteSavedProfiles(list);
        return true;
    }

    static string TempoPresetsPath()
    {
        return System.IO.Path.Combine(AppDataDir(), "tempo_presets.txt");
    }

    public static string FormatTempoPresetLine(TempoPitchPreset p)
    {
        if (p == null || string.IsNullOrWhiteSpace(p.Name)) return "";
        string safeName = p.Name.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        double spd = Math.Max(0.5, Math.Min(2.0, p.Speed));
        double pit = Math.Max(-12.0, Math.Min(12.0, p.PitchSemitones));
        return string.Format(CultureInfo.InvariantCulture, "{0}\t{1:0.00}\t{2:0.00}", safeName, spd, pit);
    }

    public static List<TempoPitchPreset> ParseTempoPresetLines(string[] lines)
    {
        List<TempoPitchPreset> list = new List<TempoPitchPreset>();
        if (lines == null) return list;
        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string[] cols = raw.Split('\t');
            if (cols.Length < 3) continue;
            string name = cols[0].Trim();
            double spd, pit;
            if (name.Length > 0 &&
                double.TryParse(cols[1], NumberStyles.Any, CultureInfo.InvariantCulture, out spd) &&
                double.TryParse(cols[2], NumberStyles.Any, CultureInfo.InvariantCulture, out pit))
            {
                TempoPitchPreset tp = new TempoPitchPreset();
                tp.Name = name;
                tp.Speed = Math.Max(0.5, Math.Min(2.0, spd));
                tp.PitchSemitones = Math.Max(-12.0, Math.Min(12.0, pit));
                list.Add(tp);
            }
        }
        return list;
    }

    public static List<TempoPitchPreset> LoadTempoPresets()
    {
        try
        {
            string f = TempoPresetsPath();
            if (!File.Exists(f)) return new List<TempoPitchPreset>();
            return ParseTempoPresetLines(File.ReadAllLines(f, Encoding.UTF8));
        }
        catch { return new List<TempoPitchPreset>(); }
    }

    static void WriteTempoPresets(List<TempoPitchPreset> list)
    {
        try
        {
            List<string> lines = new List<string>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                string ln = FormatTempoPresetLine(list[i]);
                if (ln.Length > 0) lines.Add(ln);
            }
            File.WriteAllLines(TempoPresetsPath(), lines.ToArray(), Encoding.UTF8);
        }
        catch { }
    }

    public static void SaveTempoPreset(string name, double speed, double pitchSemitones)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        List<TempoPitchPreset> list = LoadTempoPresets();
        TempoPitchPreset tp = new TempoPitchPreset();
        tp.Name = name.Trim();
        tp.Speed = Math.Max(0.5, Math.Min(2.0, speed));
        tp.PitchSemitones = Math.Max(-12.0, Math.Min(12.0, pitchSemitones));
        bool replaced = false;
        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i].Name, tp.Name, StringComparison.OrdinalIgnoreCase))
            {
                list[i] = tp;
                replaced = true;
                break;
            }
        }
        if (!replaced) list.Add(tp);
        WriteTempoPresets(list);
    }

    public static bool DeleteTempoPreset(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        List<TempoPitchPreset> list = LoadTempoPresets();
        bool removed = false;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (string.Equals(list[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                list.RemoveAt(i);
                removed = true;
            }
        }
        if (removed) WriteTempoPresets(list);
        return removed;
    }
}
