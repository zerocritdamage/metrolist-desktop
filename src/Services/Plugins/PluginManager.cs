using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using Metrolist.Plugins;

sealed class LoadedPluginInfo
{
    public string Id = "";
    public string Name = "";
    public string Version = "";
    public string Author = "";
    public string Description = "";
    public string FolderPath = "";
    public string AssemblyPath = "";
    public string ManifestError = "";
    public string RuntimeError = "";
    public bool Enabled = true;
    public bool IsLoaded = false;
    public IMetrolistPlugin Instance;
    public ISearchProviderPlugin SearchProvider;
    public IThemePlugin ThemeProvider;
    public IList<PluginSettingField> SettingsSchema = new List<PluginSettingField>();
}

static class PluginManager
{
    public const int CurrentApiVersion = 1;
    public static bool PluginsEnabled = false;

    static readonly object syncLock = new object();
    static readonly HashSet<string> disabledPluginIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly List<LoadedPluginInfo> discovered = new List<LoadedPluginInfo>();
    static bool resolverAttached = false;
    static bool hasDiscoveredOnce = false;

    public static string UserPluginsDir(string appDataDir)
    {
        return Path.Combine(appDataDir ?? "", "plugins");
    }

    public static string PortablePluginsDir()
    {
        try
        {
            string loc = typeof(PluginManager).Assembly.Location;
            if (!string.IsNullOrEmpty(loc))
            {
                string dir = Path.GetDirectoryName(loc);
                if (!string.IsNullOrEmpty(dir)) return Path.Combine(dir, "plugins");
            }
        }
        catch { }
        string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? "";
        return Path.Combine(baseDir, "plugins");
    }

    static string SettingsDir(string appDataDir)
    {
        return Path.Combine(appDataDir ?? "", "plugin-settings");
    }

    static bool IsValidPluginId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
        for (int i = 0; i < id.Length; i++)
        {
            char c = id[i];
            bool ok = (c >= 'A' && c <= 'Z') ||
                      (c >= 'a' && c <= 'z') ||
                      (c >= '0' && c <= '9') ||
                      c == '.' || c == '_' || c == '-';
            if (!ok) return false;
        }
        return true;
    }

    static string SanitizeId(string id)
    {
        if (string.IsNullOrEmpty(id)) return "plugin";
        StringBuilder sb = new StringBuilder(id.Length);
        for (int i = 0; i < id.Length; i++)
        {
            char c = id[i];
            bool ok = (c >= 'A' && c <= 'Z') ||
                      (c >= 'a' && c <= 'z') ||
                      (c >= '0' && c <= '9') ||
                      c == '.' || c == '_' || c == '-';
            sb.Append(ok ? c : '_');
        }
        return sb.Length > 0 ? sb.ToString() : "plugin";
    }

    public static string GetDisabledCsv()
    {
        lock (syncLock)
        {
            if (disabledPluginIds.Count == 0) return "";
            string[] arr = new string[disabledPluginIds.Count];
            disabledPluginIds.CopyTo(arr);
            Array.Sort(arr, StringComparer.OrdinalIgnoreCase);
            return string.Join(",", arr);
        }
    }

    public static void LoadDisabledCsv(string csv)
    {
        lock (syncLock)
        {
            disabledPluginIds.Clear();
            if (string.IsNullOrEmpty(csv)) return;
            string[] parts = csv.Split(new char[] { ',', '|' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i].Trim();
                if (IsValidPluginId(id)) disabledPluginIds.Add(id);
            }
        }
    }

    public static bool IsPluginDisabled(string id)
    {
        if (string.IsNullOrEmpty(id)) return true;
        lock (syncLock)
        {
            return disabledPluginIds.Contains(id);
        }
    }

    public static void SetPluginEnabled(string id, bool enabled, string appDataDir)
    {
        if (string.IsNullOrEmpty(id)) return;
        lock (syncLock)
        {
            if (enabled) disabledPluginIds.Remove(id);
            else disabledPluginIds.Add(id);
        }
        Reload(appDataDir);
    }

    static void EnsureAssemblyResolver()
    {
        lock (syncLock)
        {
            if (resolverAttached) return;
            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
            resolverAttached = true;
        }
    }

    static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
    {
        try
        {
            if (args == null || string.IsNullOrEmpty(args.Name)) return null;
            AssemblyName requested = new AssemblyName(args.Name);
            string reqName = requested.Name ?? "";
            if (reqName.StartsWith("Metrolist", StringComparison.OrdinalIgnoreCase))
                return typeof(PluginManager).Assembly;
        }
        catch { }
        return null;
    }

    static string ReadJsonString(Dictionary<string, object> dict, string key)
    {
        if (dict == null || string.IsNullOrEmpty(key)) return "";
        object val;
        if (!dict.TryGetValue(key, out val) || val == null) return "";
        return val.ToString().Trim();
    }

    static int ReadJsonInt(Dictionary<string, object> dict, string key, int fallback)
    {
        if (dict == null || string.IsNullOrEmpty(key)) return fallback;
        object val;
        if (!dict.TryGetValue(key, out val) || val == null) return fallback;
        int parsed;
        if (int.TryParse(val.ToString(), out parsed)) return parsed;
        return fallback;
    }

    static LoadedPluginInfo ParseManifest(string folderPath)
    {
        LoadedPluginInfo info = new LoadedPluginInfo();
        info.FolderPath = folderPath;
        info.Name = Path.GetFileName(folderPath) ?? "Plugin";

        string manifestPath = Path.Combine(folderPath, "plugin.json");
        if (!File.Exists(manifestPath))
        {
            info.ManifestError = "Missing plugin.json";
            return info;
        }

        Dictionary<string, object> map;
        try
        {
            string raw = File.ReadAllText(manifestPath, Encoding.UTF8);
            JavaScriptSerializer js = new JavaScriptSerializer();
            map = js.Deserialize<Dictionary<string, object>>(raw);
        }
        catch (Exception ex)
        {
            info.ManifestError = "Invalid plugin.json: " + ex.Message;
            return info;
        }

        string id = ReadJsonString(map, "id");
        if (!IsValidPluginId(id))
        {
            info.ManifestError = "Invalid or missing plugin id";
            return info;
        }
        info.Id = id;

        string name = ReadJsonString(map, "name");
        info.Name = !string.IsNullOrEmpty(name) ? name : id;
        info.Version = ReadJsonString(map, "version");
        if (string.IsNullOrEmpty(info.Version)) info.Version = "1.0.0";
        info.Author = ReadJsonString(map, "author");
        info.Description = ReadJsonString(map, "description");

        int apiVer = ReadJsonInt(map, "apiVersion", 1);
        if (apiVer > CurrentApiVersion)
        {
            info.ManifestError = "Requires newer Plugin API v" + apiVer;
            return info;
        }

        string entry = ReadJsonString(map, "entryAssembly");
        if (string.IsNullOrEmpty(entry))
        {
            info.ManifestError = "Missing entryAssembly";
            return info;
        }

        string fullFolder = Path.GetFullPath(folderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string fullPrefix = fullFolder + Path.DirectorySeparatorChar;
        string fullAsm;
        try
        {
            fullAsm = Path.GetFullPath(Path.Combine(fullFolder, entry));
        }
        catch
        {
            info.ManifestError = "Invalid entryAssembly path";
            return info;
        }

        if (!fullAsm.StartsWith(fullPrefix, StringComparison.OrdinalIgnoreCase) ||
            !fullAsm.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            info.ManifestError = "entryAssembly must be a .dll inside the plugin folder";
            return info;
        }

        info.AssemblyPath = fullAsm;
        if (!File.Exists(fullAsm))
        {
            info.ManifestError = "Missing assembly: " + entry;
            return info;
        }

        return info;
    }

    static void ShutdownInstanceSafe(IMetrolistPlugin instance)
    {
        if (instance == null) return;
        try { instance.Shutdown(); } catch { }
    }

    public static void UnloadAll()
    {
        List<IMetrolistPlugin> toShutdown = new List<IMetrolistPlugin>();
        lock (syncLock)
        {
            for (int i = 0; i < discovered.Count; i++)
            {
                LoadedPluginInfo p = discovered[i];
                if (p.Instance != null)
                {
                    toShutdown.Add(p.Instance);
                    p.Instance = null;
                }
                p.SearchProvider = null;
                p.ThemeProvider = null;
                p.IsLoaded = false;
            }
        }
        for (int i = 0; i < toShutdown.Count; i++)
            ShutdownInstanceSafe(toShutdown[i]);
    }

    public static void EnsureDiscovered(string appDataDir)
    {
        lock (syncLock)
        {
            if (hasDiscoveredOnce) return;
        }
        Reload(appDataDir);
    }

    public static void Reload(string appDataDir)
    {
        UnloadAll();

        List<LoadedPluginInfo> nextList = new List<LoadedPluginInfo>();
        HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string[] roots = new string[]
        {
            PortablePluginsDir(),
            UserPluginsDir(appDataDir)
        };

        for (int r = 0; r < roots.Length; r++)
        {
            string root = roots[r];
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
            string[] dirs;
            try { dirs = Directory.GetDirectories(root); }
            catch { continue; }
            Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);

            for (int d = 0; d < dirs.Length; d++)
            {
                string dir = dirs[d];
                if (!File.Exists(Path.Combine(dir, "plugin.json"))) continue;
                LoadedPluginInfo info = ParseManifest(dir);
                if (!string.IsNullOrEmpty(info.Id))
                {
                    if (!seenIds.Add(info.Id)) continue;
                    info.Enabled = !IsPluginDisabled(info.Id);
                }
                else
                {
                    info.Enabled = false;
                }
                nextList.Add(info);
            }
        }

        if (PluginsEnabled)
        {
            EnsureAssemblyResolver();
            for (int i = 0; i < nextList.Count; i++)
            {
                LoadedPluginInfo info = nextList[i];
                if (!string.IsNullOrEmpty(info.ManifestError) || !info.Enabled) continue;
                TryLoadPlugin(info, appDataDir);
            }
        }

        lock (syncLock)
        {
            discovered.Clear();
            discovered.AddRange(nextList);
            hasDiscoveredOnce = true;
        }
    }

    static void TryLoadPlugin(LoadedPluginInfo info, string appDataDir)
    {
        try
        {
            Assembly asm = Assembly.LoadFrom(info.AssemblyPath);
            Type pluginIface = typeof(IMetrolistPlugin);
            Type foundType = null;
            Type[] types = asm.GetTypes();
            for (int i = 0; i < types.Length; i++)
            {
                Type t = types[i];
                if (!t.IsClass || t.IsAbstract || !pluginIface.IsAssignableFrom(t)) continue;
                if (t.GetConstructor(Type.EmptyTypes) == null) continue;
                foundType = t;
                break;
            }
            if (foundType == null)
            {
                info.RuntimeError = "No IMetrolistPlugin entry type found";
                return;
            }

            IMetrolistPlugin inst = Activator.CreateInstance(foundType) as IMetrolistPlugin;
            if (inst == null)
            {
                info.RuntimeError = "Failed to instantiate plugin";
                return;
            }
            if (inst.ApiVersion > CurrentApiVersion)
            {
                info.RuntimeError = "Plugin requires API v" + inst.ApiVersion;
                return;
            }

            IPluginHost host = new PluginHostBridge(info.Id, appDataDir);
            inst.Initialize(host);

            IList<PluginSettingField> schema = null;
            try { schema = inst.GetSettingsSchema(); }
            catch { schema = null; }

            info.Instance = inst;
            info.SearchProvider = inst as ISearchProviderPlugin;
            info.ThemeProvider = inst as IThemePlugin;
            info.SettingsSchema = schema ?? new List<PluginSettingField>();
            info.IsLoaded = true;
            info.RuntimeError = "";
        }
        catch (ReflectionTypeLoadException rtle)
        {
            string msg = rtle.Message;
            if (rtle.LoaderExceptions != null && rtle.LoaderExceptions.Length > 0 && rtle.LoaderExceptions[0] != null)
                msg = rtle.LoaderExceptions[0].Message;
            info.RuntimeError = msg;
        }
        catch (Exception ex)
        {
            info.RuntimeError = ex.Message;
        }
    }

    public static List<LoadedPluginInfo> GetDiscoveredPluginsSnapshot()
    {
        lock (syncLock)
        {
            return new List<LoadedPluginInfo>(discovered);
        }
    }

    public static List<ISearchProviderPlugin> GetSearchProviders()
    {
        List<ISearchProviderPlugin> list = new List<ISearchProviderPlugin>();
        if (!PluginsEnabled) return list;
        lock (syncLock)
        {
            for (int i = 0; i < discovered.Count; i++)
            {
                LoadedPluginInfo p = discovered[i];
                if (p.IsLoaded && p.Enabled && p.SearchProvider != null)
                    list.Add(p.SearchProvider);
            }
        }
        return list;
    }

    public static PluginThemeOverrides GetActiveThemeOverrides()
    {
        if (!PluginsEnabled) return null;
        List<IThemePlugin> active = new List<IThemePlugin>();
        lock (syncLock)
        {
            for (int i = 0; i < discovered.Count; i++)
            {
                LoadedPluginInfo p = discovered[i];
                if (p.IsLoaded && p.Enabled && p.ThemeProvider != null)
                    active.Add(p.ThemeProvider);
            }
        }
        if (active.Count == 0) return null;
        PluginThemeOverrides merged = new PluginThemeOverrides();
        bool any = false;
        for (int i = 0; i < active.Count; i++)
        {
            try
            {
                PluginThemeOverrides ov = active[i].GetThemeOverrides();
                if (ov == null) continue;
                if (!string.IsNullOrEmpty(ov.FontFamily))
                    merged.FontFamily = ov.FontFamily;
                if (ov.FontScale > 0.1f && Math.Abs(ov.FontScale - 1.0f) > 0.001f)
                    merged.FontScale = ov.FontScale;
                if (!string.IsNullOrEmpty(ov.BackgroundImagePath))
                {
                    merged.BackgroundImagePath = ov.BackgroundImagePath;
                    merged.BackgroundOpacity = ov.BackgroundOpacity;
                    merged.BackgroundBlur = ov.BackgroundBlur;
                }
                any = true;
            }
            catch { }
        }
        return any ? merged : null;
    }

    public static ISearchProviderPlugin FindUrlSearchPlugin(string input)
    {
        if (!PluginsEnabled || string.IsNullOrWhiteSpace(input)) return null;
        List<ISearchProviderPlugin> providers = GetSearchProviders();
        for (int i = 0; i < providers.Count; i++)
        {
            try
            {
                if (providers[i].CanHandleUrl(input))
                    return providers[i];
            }
            catch { }
        }
        return null;
    }

    static Dictionary<string, string> ReadSettingsMap(string filePath)
    {
        Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return map;
        try
        {
            string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1);
                if (k.Length > 0) map[k] = v;
            }
        }
        catch { }
        return map;
    }

    public static string GetPluginSetting(string appDataDir, string pluginId, string key, string defaultValue, bool isSecret)
    {
        if (string.IsNullOrEmpty(key)) return defaultValue ?? "";
        string file = Path.Combine(SettingsDir(appDataDir), SanitizeId(pluginId) + ".txt");
        Dictionary<string, string> map = ReadSettingsMap(file);
        string raw;
        if (!map.TryGetValue(key, out raw)) return defaultValue ?? "";
        if (isSecret || SecurityHelpers.IsProtected(raw))
            return SecurityHelpers.UnprotectString(raw);
        return raw;
    }

    public static void SetPluginSetting(string appDataDir, string pluginId, string key, string value, bool isSecret)
    {
        if (string.IsNullOrEmpty(key)) return;
        string cleanKey = key.Replace("=", "").Replace("\r", "").Replace("\n", "").Trim();
        if (cleanKey.Length == 0) return;
        string cleanVal = (value ?? "").Replace("\r", "").Replace("\n", "");
        string dir = SettingsDir(appDataDir);
        string file = Path.Combine(dir, SanitizeId(pluginId) + ".txt");
        try
        {
            Directory.CreateDirectory(dir);
            Dictionary<string, string> map = ReadSettingsMap(file);
            map[cleanKey] = (isSecret && cleanVal.Length > 0)
                ? SecurityHelpers.ProtectString(cleanVal)
                : cleanVal;

            List<string> lines = new List<string>(map.Count);
            foreach (KeyValuePair<string, string> kv in map)
                lines.Add(kv.Key + "=" + kv.Value);
            lines.Sort(StringComparer.OrdinalIgnoreCase);

            string tmp = file + ".tmp";
            File.WriteAllLines(tmp, lines.ToArray(), new UTF8Encoding(false));
            if (File.Exists(file))
                File.Replace(tmp, file, null);
            else
                File.Move(tmp, file);
        }
        catch { }
    }

    static string ExecuteHttp(string method, string url, string formBody, IDictionary<string, string> headers, out int statusCode)
    {
        statusCode = 0;
        if (!SecurityHelpers.IsSafeHttpsUrl(url))
            return "";

        try
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Timeout = 12000;
            req.ReadWriteTimeout = 12000;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.UserAgent = "MetrolistDesktop/" + BuildInfo.AppVersion;

            if (headers != null)
            {
                foreach (KeyValuePair<string, string> kv in headers)
                {
                    if (string.IsNullOrEmpty(kv.Key) || kv.Value == null) continue;
                    if (string.Equals(kv.Key, "Accept", StringComparison.OrdinalIgnoreCase))
                        req.Accept = kv.Value;
                    else if (string.Equals(kv.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                        req.ContentType = kv.Value;
                    else if (string.Equals(kv.Key, "User-Agent", StringComparison.OrdinalIgnoreCase))
                        req.UserAgent = kv.Value;
                    else
                        req.Headers[kv.Key] = kv.Value;
                }
            }

            if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(req.ContentType))
                    req.ContentType = "application/x-www-form-urlencoded";
                byte[] bodyBytes = Encoding.UTF8.GetBytes(formBody ?? "");
                req.ContentLength = bodyBytes.Length;
                using (Stream st = req.GetRequestStream())
                    st.Write(bodyBytes, 0, bodyBytes.Length);
            }

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                statusCode = (int)resp.StatusCode;
                using (Stream rs = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
        }
        catch (WebException wex)
        {
            HttpWebResponse errResp = wex.Response as HttpWebResponse;
            if (errResp != null)
            {
                try
                {
                    statusCode = (int)errResp.StatusCode;
                    using (Stream rs = errResp.GetResponseStream())
                    using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                        return sr.ReadToEnd();
                }
                catch { }
                finally { errResp.Close(); }
            }
            return "";
        }
        catch
        {
            return "";
        }
    }

    sealed class PluginHostBridge : IPluginHost
    {
        readonly string pluginId;
        readonly string appDataDir;

        public PluginHostBridge(string pluginId, string appDataDir)
        {
            this.pluginId = pluginId;
            this.appDataDir = appDataDir;
        }

        public int HostApiVersion { get { return CurrentApiVersion; } }
        public string AppVersion { get { return BuildInfo.AppVersion; } }

        public string GetSetting(string key, string defaultValue)
        {
            return PluginManager.GetPluginSetting(appDataDir, pluginId, key, defaultValue, false);
        }

        public void SetSetting(string key, string value, bool isSecret)
        {
            PluginManager.SetPluginSetting(appDataDir, pluginId, key, value, isSecret);
        }

        public string HttpGet(string url, IDictionary<string, string> headers, out int statusCode)
        {
            return ExecuteHttp("GET", url, null, headers, out statusCode);
        }

        public string HttpPostForm(string url, string formBody, IDictionary<string, string> headers, out int statusCode)
        {
            return ExecuteHttp("POST", url, formBody, headers, out statusCode);
        }
    }
}
