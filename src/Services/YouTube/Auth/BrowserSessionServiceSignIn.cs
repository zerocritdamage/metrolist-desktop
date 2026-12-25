using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

static partial class BrowserSessionService
{
    static int _signInGen = 0;
    static int _activeCdpPort = 0;

    public static void StartInteractiveSignIn(Action<bool, string> onDone, bool switchAccount = false)
    {
        StartIsolatedFallbackSignIn(onDone, switchAccount);
    }

    internal static string BuildIsolatedSignInArgs(string url, string authDir, int port)
    {
        return "--new-window \"" + (url ?? "") + "\" " +
               "--user-data-dir=\"" + (authDir ?? "") + "\" " +
               "--remote-debugging-address=127.0.0.1 " +
               "--remote-debugging-port=" + port + " " +
               "--no-first-run --no-default-browser-check " +
               "--disable-features=msEdgeSingleSignOn --window-size=960,720";
    }

    static string FriendlyBrowserSignInLabel(string exe)
    {
        string name = (Path.GetFileNameWithoutExtension(exe) ?? "").ToLowerInvariant();
        string fullPath = (exe ?? "").ToLowerInvariant();
        if (name.Contains("msedge") || name.Contains("edge")) return "YouTube Sign-in (Edge)";
        if (name.Contains("chrome") && !name.Contains("chromium")) return "YouTube Sign-in (Chrome)";
        if (name.Contains("brave")) return "YouTube Sign-in (Brave)";
        if (name.Contains("vivaldi")) return "YouTube Sign-in (Vivaldi)";
        if (name.Contains("opera") || fullPath.Contains("\\opera")) return "YouTube Sign-in (Opera)";
        if (name.Contains("chromium")) return "YouTube Sign-in (Chromium)";
        return "YouTube Sign-in (Browser)";
    }

    static void RunIsolatedBrowserSignIn(Action<bool, string> onDone, int myGen, bool switchAccount)
    {
        if (switchAccount && IsAuthenticated) SaveCurrentProfile();
        SignInInProgress = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            Process proc = null;
            bool ok = false;
            string msg = "";
            string authDir = "";
            int port = 0;
            try
            {
                string exe = FindBrowserExe();
                if (string.IsNullOrEmpty(exe))
                {
                    msg = "No supported Chromium-based browser (Edge, Chrome, Brave, Vivaldi, Opera, etc.) found for sign-in.";
                    return;
                }
                int prevPort = Interlocked.Exchange(ref _activeCdpPort, 0);
                if (prevPort > 0)
                {
                    CloseCdpBrowser(prevPort);
                    Thread.Sleep(350);
                }

                port = FindFreePort();
                if (switchAccount) ClearIsolatedWebAuthDir();
                authDir = Path.Combine(Util.AppDataDir(), "WebAuth");
                try { Directory.CreateDirectory(authDir); } catch { }
                string args = BuildIsolatedSignInArgs(
                    "https://accounts.google.com/ServiceLogin?service=youtube&passive=true&continue=https%3A%2F%2Fmusic.youtube.com%2F",
                    authDir,
                    port);

                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                proc = Process.Start(psi);
                Interlocked.Exchange(ref _activeCdpPort, port);

                DateTime startUtc = DateTime.UtcNow;
                DateTime deadline = startUtc.AddMinutes(5);
                DateTime lastVerify = DateTime.MinValue;
                bool cdpSeen = false;
                int cdpMisses = 0;
                while (DateTime.UtcNow < deadline && myGen == Volatile.Read(ref _signInGen))
                {
                    Thread.Sleep(600);
                    bool onYtm;
                    List<CdpCookie> all = FetchCdpCookies(port, out onYtm);
                    if (all == null)
                    {
                        cdpMisses++;
                        if (cdpSeen && cdpMisses >= 4) break;
                        if (!cdpSeen && proc != null && proc.HasExited && (DateTime.UtcNow - startUtc).TotalSeconds > 12) break;
                        continue;
                    }
                    cdpSeen = true;
                    cdpMisses = 0;
                    if (!onYtm) continue;

                    Dictionary<string, string> jar = new Dictionary<string, string>(StringComparer.Ordinal);
                    for (int i = 0; i < all.Count; i++)
                    {
                        CdpCookie ck = all[i];
                        if (ck == null || string.IsNullOrEmpty(ck.Name) || ck.Value == null) continue;
                        string dom = (ck.Domain ?? "").ToLowerInvariant();
                        if (!dom.Contains("youtube.com") && !dom.Contains("google.com")) continue;
                        if (dom.Contains("youtube.com") || !jar.ContainsKey(ck.Name))
                            jar[ck.Name] = ck.Value;
                    }
                    string sap = FirstOf(jar, "SAPISID", "__Secure-3PAPISID", "__Secure-1PAPISID");
                    string sid = FirstOf(jar, "SID", "__Secure-3PSID", "__Secure-1PSID", "LOGIN_INFO");
                    if (string.IsNullOrEmpty(sap) || string.IsNullOrEmpty(sid)) continue;
                    if ((DateTime.UtcNow - lastVerify).TotalMilliseconds < 1500) continue;
                    lastVerify = DateTime.UtcNow;

                    string label = FriendlyBrowserSignInLabel(exe);
                    if (TryActivateJar(label, jar))
                    {
                        string serialized = SerializeNetscapeCookies(all);
                        lock (_lk) { _activeRawCookies = serialized; }
                        try { SecurityHelpers.WriteProtectedTextFile(SavedCookiesPath(), serialized); } catch { }
                        DetectionComplete = true;
                        SaveCurrentProfile();
                        ok = true;
                        msg = "Connected as " + AccountSummary();
                        CloseCdpBrowser(port);
                        break;
                    }
                }
                if (!ok && string.IsNullOrEmpty(msg) && myGen == Volatile.Read(ref _signInGen))
                    msg = (DateTime.UtcNow >= deadline) ? "Sign-in timed out." : "Sign-in window closed before completing login.";
            }
            catch (Exception ex)
            {
                msg = ex.Message;
            }
            finally
            {
                if (port > 0)
                    Interlocked.CompareExchange(ref _activeCdpPort, 0, port);
                if (ok && proc != null && !proc.HasExited)
                {
                    try { proc.WaitForExit(1500); } catch { }
                    try { if (!proc.HasExited) proc.CloseMainWindow(); } catch { }
                }
                if (myGen == Volatile.Read(ref _signInGen))
                {
                    SignInInProgress = false;
                    if (onDone != null)
                    {
                        try { onDone(ok, msg); } catch { }
                    }
                }
            }
        });
    }

    internal class CdpCookie
    {
        public string Domain, Name, Value, Path;
        public bool Secure;
        public long Expires;
    }

    internal static string ParseBrowserCommandExe(string cmd, out string profileArg)
    {
        profileArg = "";
        if (string.IsNullOrWhiteSpace(cmd)) return null;
        string trimmed = cmd.Trim();
        string exe = null;
        string rest = "";
        if (trimmed[0] == '"')
        {
            int endQuote = trimmed.IndexOf('"', 1);
            if (endQuote > 1)
            {
                exe = trimmed.Substring(1, endQuote - 1);
                rest = trimmed.Substring(endQuote + 1);
            }
        }
        else
        {
            int exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0)
            {
                exe = trimmed.Substring(0, exeIdx + 4);
                rest = trimmed.Substring(exeIdx + 4);
            }
        }
        if (!string.IsNullOrEmpty(exe))
            exe = Environment.ExpandEnvironmentVariables(exe);
        if (!string.IsNullOrEmpty(rest))
        {
            int pIdx = rest.IndexOf("--profile-directory=", StringComparison.OrdinalIgnoreCase);
            if (pIdx >= 0)
            {
                int valStart = pIdx + "--profile-directory=".Length;
                if (valStart < rest.Length && rest[valStart] == '"')
                {
                    int valEnd = rest.IndexOf('"', valStart + 1);
                    if (valEnd > valStart)
                        profileArg = rest.Substring(pIdx, valEnd - pIdx + 1);
                }
                else
                {
                    int sp = rest.IndexOf(' ', valStart);
                    profileArg = sp > pIdx ? rest.Substring(pIdx, sp - pIdx) : rest.Substring(pIdx);
                }
            }
        }
        return exe;
    }

    static bool HasChromiumMarkersInDir(string dir)
    {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
        if (File.Exists(Path.Combine(dir, "xul.dll"))) return false;
        if (File.Exists(Path.Combine(dir, "chrome_elf.dll")) ||
            File.Exists(Path.Combine(dir, "msedge_elf.dll")) ||
            File.Exists(Path.Combine(dir, "v8_context_snapshot.bin")) ||
            File.Exists(Path.Combine(dir, "chrome_100_percent.pak")) ||
            File.Exists(Path.Combine(dir, "chrome.dll")))
            return true;
        return File.Exists(Path.Combine(dir, "resources.pak")) &&
               File.Exists(Path.Combine(dir, "icudtl.dat"));
    }

    internal static bool IsChromiumBrowserExe(string exePath)
    {
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return false;
        string fileName = Path.GetFileName(exePath) ?? "";
        if (string.Equals(fileName, "iexplore.exe", StringComparison.OrdinalIgnoreCase)) return false;
        string dir = Path.GetDirectoryName(exePath);
        if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "xul.dll"))) return false;
        if (HasChromiumMarkersInDir(dir)) return true;
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
        {
            try
            {
                string[] subDirs = Directory.GetDirectories(dir);
                int limit = Math.Min(subDirs.Length, 24);
                for (int i = 0; i < limit; i++)
                {
                    if (HasChromiumMarkersInDir(subDirs[i])) return true;
                }
            }
            catch { }
        }
        return false;
    }

    internal static string ResolveChromiumExecutable(string exePath)
    {
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
        string fileName = Path.GetFileName(exePath) ?? "";
        if (string.Equals(fileName, "launcher.exe", StringComparison.OrdinalIgnoreCase))
        {
            string dir = Path.GetDirectoryName(exePath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                string directOpera = Path.Combine(dir, "opera.exe");
                if (File.Exists(directOpera)) return directOpera;
                try
                {
                    string[] subDirs = Directory.GetDirectories(dir);
                    Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);
                    int scanned = 0;
                    for (int i = subDirs.Length - 1; i >= 0 && scanned < 24; i--, scanned++)
                    {
                        string verOpera = Path.Combine(subDirs[i], "opera.exe");
                        if (File.Exists(verOpera)) return verOpera;
                    }
                }
                catch { }
            }
        }
        return IsChromiumBrowserExe(exePath) ? exePath : null;
    }

    static string ResolveChromiumFromCommand(string cmd, out string profileArg)
    {
        profileArg = "";
        if (string.IsNullOrEmpty(cmd)) return null;
        string pArg;
        string exe = ParseBrowserCommandExe(cmd, out pArg);
        string resolved = ResolveChromiumExecutable(exe);
        if (!string.IsNullOrEmpty(resolved))
        {
            profileArg = pArg;
            return resolved;
        }
        return null;
    }

    static string ReadOpenCommandForProgId(string progId)
    {
        if (string.IsNullOrEmpty(progId)) return null;
        string sub = progId + @"\shell\open\command";
        using (RegistryKey k1 = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + sub))
            if (k1 != null)
            {
                string cmd = k1.GetValue(null) as string;
                if (!string.IsNullOrEmpty(cmd)) return cmd;
            }
        using (RegistryKey k2 = Registry.ClassesRoot.OpenSubKey(sub))
            if (k2 != null)
            {
                string cmd = k2.GetValue(null) as string;
                if (!string.IsNullOrEmpty(cmd)) return cmd;
            }
        return null;
    }

    static string FindDefaultChromiumBrowserExe(out string profileArg)
    {
        profileArg = "";
        try
        {
            string[] schemes = new string[] { "https", "http" };
            string[] ucSubKeys = new string[] { @"\UserChoiceLatest\ProgId", @"\UserChoice" };
            for (int i = 0; i < schemes.Length; i++)
            {
                string baseAssoc = @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\" + schemes[i];
                for (int u = 0; u < ucSubKeys.Length; u++)
                {
                    using (RegistryKey uc = Registry.CurrentUser.OpenSubKey(baseAssoc + ucSubKeys[u]))
                    {
                        if (uc == null) continue;
                        string progId = uc.GetValue("ProgId") as string;
                        string cmd = ReadOpenCommandForProgId(progId);
                        string resolved = ResolveChromiumFromCommand(cmd, out profileArg);
                        if (!string.IsNullOrEmpty(resolved)) return resolved;
                    }
                }
            }

            using (RegistryKey smi = Registry.CurrentUser.OpenSubKey(@"Software\Clients\StartMenuInternet"))
            {
                if (smi != null)
                {
                    string client = smi.GetValue(null) as string;
                    if (!string.IsNullOrEmpty(client))
                    {
                        string cmdSub = @"Software\Clients\StartMenuInternet\" + client + @"\shell\open\command";
                        string cmd = null;
                        using (RegistryKey ck1 = Registry.CurrentUser.OpenSubKey(cmdSub))
                            if (ck1 != null) cmd = ck1.GetValue(null) as string;
                        if (string.IsNullOrEmpty(cmd))
                        {
                            using (RegistryKey ck2 = Registry.LocalMachine.OpenSubKey(cmdSub))
                                if (ck2 != null) cmd = ck2.GetValue(null) as string;
                        }
                        string resolved = ResolveChromiumFromCommand(cmd, out profileArg);
                        if (!string.IsNullOrEmpty(resolved)) return resolved;
                    }
                }
            }
        }
        catch { }
        return null;
    }

    static string FindBrowserExe()
    {
        string unusedProfile;
        string defExe = FindDefaultChromiumBrowserExe(out unusedProfile);
        if (!string.IsNullOrEmpty(defExe)) return defExe;
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string lad = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] cands = new string[]
        {
            Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(lad, @"Google\Chrome\Application\chrome.exe")
        };
        for (int i = 0; i < cands.Length; i++)
            if (!string.IsNullOrEmpty(cands[i]) && File.Exists(cands[i])) return cands[i];
        return null;
    }

    static int FindFreePort()
    {
        TcpListener l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    static string HttpGetLocal(string url)
    {
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
        rq.Timeout = 1500;
        rq.ReadWriteTimeout = 1500;
        rq.Proxy = null;
        using (WebResponse rs = rq.GetResponse())
        using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
            return sr.ReadToEnd();
    }

    static string SendCdpCommand(string wsUrl, string jsonCmd)
    {
        if (!SecurityHelpers.IsSafeLoopbackWsUrl(wsUrl, 0))
            throw new InvalidOperationException("Refused non-loopback CDP WebSocket URL.");
        using (ClientWebSocket ws = new ClientWebSocket())
        using (CancellationTokenSource cts = new CancellationTokenSource(3000))
        {
            ws.ConnectAsync(new Uri(wsUrl), cts.Token).GetAwaiter().GetResult();
            byte[] sendBuf = Encoding.UTF8.GetBytes(jsonCmd);
            ws.SendAsync(new ArraySegment<byte>(sendBuf), WebSocketMessageType.Text, true, cts.Token).GetAwaiter().GetResult();

            MemoryStream ms = new MemoryStream();
            byte[] buf = new byte[16384];
            while (ws.State == WebSocketState.Open)
            {
                WebSocketReceiveResult r = ws.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token).GetAwaiter().GetResult();
                if (r.MessageType == WebSocketMessageType.Close) break;
                ms.Write(buf, 0, r.Count);
                if (r.EndOfMessage) break;
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    static List<CdpCookie> FetchCdpCookies(int port, out bool onYouTubeMusic)
    {
        onYouTubeMusic = false;
        try
        {
            string pagesJson = HttpGetLocal("http://127.0.0.1:" + port + "/json/list");
            JavaScriptSerializer js = Util.NewJson();
            object[] pages = js.DeserializeObject(pagesJson) as object[];
            if (pages == null) return null;
            string wsUrl = null;
            for (int i = 0; i < pages.Length; i++)
            {
                Dictionary<string, object> p = pages[i] as Dictionary<string, object>;
                if (p == null) continue;
                object typeObj, wsObj, urlObj;
                if (p.TryGetValue("type", out typeObj) && string.Equals(typeObj as string, "page", StringComparison.OrdinalIgnoreCase))
                {
                    if (p.TryGetValue("url", out urlObj) && (urlObj as string ?? "").IndexOf("music.youtube.com", StringComparison.OrdinalIgnoreCase) >= 0)
                        onYouTubeMusic = true;
                    if (wsUrl == null && p.TryGetValue("webSocketDebuggerUrl", out wsObj) && wsObj is string)
                        wsUrl = (string)wsObj;
                }
            }
            if (string.IsNullOrEmpty(wsUrl) || !SecurityHelpers.IsSafeLoopbackWsUrl(wsUrl, port)) return null;

            string resp = SendCdpCommand(wsUrl, "{\"id\":1,\"method\":\"Network.getAllCookies\"}");
            Dictionary<string, object> root = js.DeserializeObject(resp) as Dictionary<string, object>;
            if (root == null || !root.ContainsKey("result")) return null;
            Dictionary<string, object> res = root["result"] as Dictionary<string, object>;
            if (res == null || !res.ContainsKey("cookies")) return null;
            object[] arr = res["cookies"] as object[];
            if (arr == null) return null;

            List<CdpCookie> list = new List<CdpCookie>(arr.Length);
            for (int i = 0; i < arr.Length; i++)
            {
                Dictionary<string, object> d = arr[i] as Dictionary<string, object>;
                if (d == null) continue;
                CdpCookie c = new CdpCookie();
                c.Domain = d.ContainsKey("domain") ? Convert.ToString(d["domain"]) : "";
                c.Name = d.ContainsKey("name") ? Convert.ToString(d["name"]) : "";
                c.Value = d.ContainsKey("value") ? Convert.ToString(d["value"]) : "";
                c.Path = d.ContainsKey("path") ? Convert.ToString(d["path"]) : "/";
                c.Secure = d.ContainsKey("secure") && Convert.ToBoolean(d["secure"]);
                c.Expires = d.ContainsKey("expires") ? (long)Math.Max(0.0, Convert.ToDouble(d["expires"])) : 0L;
                list.Add(c);
            }
            return list;
        }
        catch { return null; }
    }

    static void CloseCdpBrowser(int port)
    {
        try
        {
            string verJson = HttpGetLocal("http://127.0.0.1:" + port + "/json/version");
            JavaScriptSerializer js = new JavaScriptSerializer();
            Dictionary<string, object> root = js.DeserializeObject(verJson) as Dictionary<string, object>;
            if (root != null && root.ContainsKey("webSocketDebuggerUrl"))
            {
                string wsUrl = root["webSocketDebuggerUrl"] as string;
                if (!string.IsNullOrEmpty(wsUrl) && SecurityHelpers.IsSafeLoopbackWsUrl(wsUrl, port))
                    SendCdpCommand(wsUrl, "{\"id\":99,\"method\":\"Browser.close\"}");
            }
        }
        catch { }
    }
}
