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
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

// ===============================================================
//  Automatic Browser YouTube Session & Cookie Detector
//  - Scans readable desktop browser profiles (Firefox/Zen/Floorp &
//    Chromium v10/v11 DPAPI profiles) plus %APPDATA%\Metrolist\cookies.txt.
//  - Respects OS/browser security boundaries (skips Chrome/Edge v20
//    App-Bound Encryption & exclusive locks cleanly without bypasses).
//  - Verifies session live via YouTube Music account_menu + SAPISIDHASH.
//  - When no logged-in browser account is detected, Metrolist
//    automatically falls back to the local Taste profile.
// ===============================================================
static class BrowserSessionService
{
    public static bool AutoDetectEnabled = true;
    public static volatile bool DetectionComplete = false;
    public static volatile bool IsAuthenticated = false;
    public static volatile bool SignInInProgress = false;
    public static string SourceBrowser = "";
    public static string AccountName = "";
    public static string AccountHandle = "";
    public static string AccountEmail = "";
    public static string AccountPhotoUrl = "";
    public static string StatusNote = "Checking browser sessions...";

    static readonly object _lk = new object();
    static volatile bool _detecting = false;
    static string _cookieHeader = "";
    static string _sapisid = "";
    static string _sapisid1p = "";
    static string _sapisid3p = "";
    static string _authUser = "0";
    static string _dataSyncId = "";
    static string _pageId = "";
    static string _visitorData = "";
    static string _activeRawCookies = "";

    internal class SavedAccountProfile
    {
        public string Id = "";
        public string Name = "";
        public string Handle = "";
        public string Email = "";
        public string PhotoUrl = "";
        public string SourceBrowser = "";
        public DateTime SavedUtc = DateTime.MinValue;
        public bool IsCurrent = false;
    }

    internal class YouTubeAccountCandidate
    {
        public string Name = "";
        public string Handle = "";
        public string Email = "";
        public string PhotoUrl = "";
        public string AuthUser = "0";
        public string DataSyncId = "";
        public string PageId = "";
        public bool IsSelected = false;
    }

    // ---- Win32 DPAPI (crypt32.dll), CNG AES-GCM (bcrypt.dll), & Windows SQLite (winsqlite3.dll) ----
    [StructLayout(LayoutKind.Sequential)]
    struct DATA_BLOB { public int cbData; public IntPtr pbData; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    static extern bool CryptUnprotectData(ref DATA_BLOB pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr hMem);

    [StructLayout(LayoutKind.Sequential)]
    struct BCRYPT_AUTHENTICATED_CIPHER_MODE_INFO
    {
        public int cbSize;
        public int dwInfoVersion;
        public IntPtr pbNonce;
        public int cbNonce;
        public IntPtr pbAuthData;
        public int cbAuthData;
        public IntPtr pbTag;
        public int cbTag;
        public IntPtr pbMacContext;
        public int cbMacContext;
        public int cbAAD;
        public long cbData;
        public int dwFlags;
    }

    [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)]
    static extern int BCryptOpenAlgorithmProvider(out IntPtr phAlgorithm, string pszAlgId, string pszImplementation, int dwFlags);

    [DllImport("bcrypt.dll")]
    static extern int BCryptCloseAlgorithmProvider(IntPtr hAlgorithm, int dwFlags);

    [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)]
    static extern int BCryptSetProperty(IntPtr hObject, string pszProperty, byte[] pbInput, int cbInput, int dwFlags);

    [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)]
    static extern int BCryptGetProperty(IntPtr hObject, string pszProperty, byte[] pbOutput, int cbOutput, out int pcbResult, int dwFlags);

    [DllImport("bcrypt.dll")]
    static extern int BCryptGenerateSymmetricKey(IntPtr hAlgorithm, out IntPtr phKey, byte[] pbKeyObject, int cbKeyObject, byte[] pbSecret, int cbSecret, int dwFlags);

    [DllImport("bcrypt.dll")]
    static extern int BCryptDestroyKey(IntPtr hKey);

    [DllImport("bcrypt.dll")]
    static extern int BCryptDecrypt(IntPtr hKey, byte[] pbInput, int cbInput, ref BCRYPT_AUTHENTICATED_CIPHER_MODE_INFO pPaddingInfo,
        byte[] pbIV, int cbIV, byte[] pbOutput, int cbOutput, out int pcbResult, int dwFlags);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_open_v2(byte[] filename, out IntPtr ppDb, int flags, IntPtr zVfs);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_close(IntPtr db);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_prepare_v2(IntPtr db, byte[] zSql, int nByte, out IntPtr ppStmt, IntPtr pzTail);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_step(IntPtr pStmt);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_finalize(IntPtr pStmt);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr sqlite3_column_text(IntPtr pStmt, int iCol);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr sqlite3_column_blob(IntPtr pStmt, int iCol);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_column_bytes(IntPtr pStmt, int iCol);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern long sqlite3_column_int64(IntPtr pStmt, int iCol);

    public static string SavedCookiesPath()
    {
        string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist");
        try { Directory.CreateDirectory(d); } catch { }
        return Path.Combine(d, "cookies.txt");
    }

    public static string SavedProfilesDir()
    {
        string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist", "profiles");
        try { Directory.CreateDirectory(d); } catch { }
        return d;
    }

    static string ComputeProfileId(string name, string handle, string email, string authUser, string pageId, string dataSyncId)
    {
        string key = ((email ?? "") + "|" + (handle ?? "") + "|" + (name ?? "") + "|" + (pageId ?? "") + "|" + (dataSyncId ?? "") + "|" + (authUser ?? "0")).Trim().ToLowerInvariant();
        return Sha1Hex(key).Substring(0, 16);
    }

    internal static string CurrentProfileId()
    {
        lock (_lk)
        {
            if (!IsAuthenticated) return "";
            return ComputeProfileId(AccountName, AccountHandle, AccountEmail, _authUser, _pageId, _dataSyncId);
        }
    }

    public static bool SaveCurrentProfile()
    {
        string raw, name, handle, email, photo, src, au, ds, pid, vd, id, ckHdr;
        lock (_lk)
        {
            if (!IsAuthenticated || string.IsNullOrEmpty(_cookieHeader)) return false;
            raw = _activeRawCookies;
            ckHdr = _cookieHeader;
            name = AccountName ?? "";
            handle = AccountHandle ?? "";
            email = AccountEmail ?? "";
            photo = AccountPhotoUrl ?? "";
            src = SourceBrowser ?? "Saved profile";
            au = string.IsNullOrWhiteSpace(_authUser) ? "0" : _authUser;
            ds = _dataSyncId ?? "";
            pid = _pageId ?? "";
            vd = _visitorData ?? "";
            id = ComputeProfileId(name, handle, email, au, pid, ds);
        }
        try
        {
            if (string.IsNullOrEmpty(raw))
            {
                string sc = SavedCookiesPath();
                if (File.Exists(sc)) raw = File.ReadAllText(sc, Encoding.UTF8);
            }
            Dictionary<string, string> jar = !string.IsNullOrEmpty(raw) ? ParseCookieFileText(raw) : ParseCookieFileText(ckHdr);
            string body = UpsertNetscapeMetadata(raw, jar, au, ds, pid, vd);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Metrolist-ProfileId: " + id);
            if (!string.IsNullOrEmpty(name)) sb.AppendLine("# Metrolist-ProfileName: " + name.Replace("\r", "").Replace("\n", " "));
            if (!string.IsNullOrEmpty(handle)) sb.AppendLine("# Metrolist-ProfileHandle: " + handle.Replace("\r", "").Replace("\n", " "));
            if (!string.IsNullOrEmpty(email)) sb.AppendLine("# Metrolist-ProfileEmail: " + email.Replace("\r", "").Replace("\n", " "));
            if (!string.IsNullOrEmpty(photo)) sb.AppendLine("# Metrolist-ProfilePhoto: " + photo.Replace("\r", "").Replace("\n", " "));
            if (!string.IsNullOrEmpty(src)) sb.AppendLine("# Metrolist-ProfileSource: " + src.Replace("\r", "").Replace("\n", " "));
            sb.AppendLine("# Metrolist-ProfileSavedUtc: " + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            sb.Append(body);
            string path = Path.Combine(SavedProfilesDir(), id + ".txt");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return true;
        }
        catch { return false; }
    }

    static SavedAccountProfile ParseProfileHeader(string idFromFile, string content)
    {
        SavedAccountProfile p = new SavedAccountProfile { Id = idFromFile };
        if (string.IsNullOrEmpty(content)) return p;
        string[] lines = content.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            string l = lines[i].Trim();
            if (!l.StartsWith("# Metrolist-Profile")) break;
            if (l.StartsWith("# Metrolist-ProfileName:", StringComparison.OrdinalIgnoreCase))
                p.Name = l.Substring(24).Trim();
            else if (l.StartsWith("# Metrolist-ProfileHandle:", StringComparison.OrdinalIgnoreCase))
                p.Handle = l.Substring(26).Trim();
            else if (l.StartsWith("# Metrolist-ProfileEmail:", StringComparison.OrdinalIgnoreCase))
                p.Email = l.Substring(25).Trim();
            else if (l.StartsWith("# Metrolist-ProfilePhoto:", StringComparison.OrdinalIgnoreCase))
                p.PhotoUrl = l.Substring(25).Trim();
            else if (l.StartsWith("# Metrolist-ProfileSource:", StringComparison.OrdinalIgnoreCase))
                p.SourceBrowser = l.Substring(26).Trim();
            else if (l.StartsWith("# Metrolist-ProfileSavedUtc:", StringComparison.OrdinalIgnoreCase))
            {
                DateTime dt;
                if (DateTime.TryParse(l.Substring(28).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out dt))
                    p.SavedUtc = dt;
            }
        }
        return p;
    }

    internal static List<SavedAccountProfile> GetSavedProfiles()
    {
        List<SavedAccountProfile> list = new List<SavedAccountProfile>();
        string curId = CurrentProfileId();
        try
        {
            string dir = SavedProfilesDir();
            if (!Directory.Exists(dir)) return list;
            string[] files = Directory.GetFiles(dir, "*.txt");
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    string id = Path.GetFileNameWithoutExtension(files[i]);
                    string content = File.ReadAllText(files[i], Encoding.UTF8);
                    SavedAccountProfile p = ParseProfileHeader(id, content);
                    if (p.SavedUtc == DateTime.MinValue) p.SavedUtc = File.GetLastWriteTimeUtc(files[i]);
                    p.IsCurrent = !string.IsNullOrEmpty(curId) && string.Equals(curId, id, StringComparison.OrdinalIgnoreCase);
                    if (string.IsNullOrEmpty(p.Name) && string.IsNullOrEmpty(p.Handle) && string.IsNullOrEmpty(p.Email))
                        p.Name = "YouTube Account";
                    list.Add(p);
                }
                catch { }
            }
            list.Sort(delegate(SavedAccountProfile a, SavedAccountProfile b)
            {
                if (a.IsCurrent != b.IsCurrent) return a.IsCurrent ? -1 : 1;
                return b.SavedUtc.CompareTo(a.SavedUtc);
            });
        }
        catch { }
        return list;
    }

    public static bool SwitchToProfile(string profileId, out string error)
    {
        error = "";
        if (string.IsNullOrEmpty(profileId)) { error = "Invalid profile."; return false; }
        foreach (char c in Path.GetInvalidFileNameChars())
            if (profileId.IndexOf(c) >= 0) { error = "Invalid profile."; return false; }
        string path = Path.Combine(SavedProfilesDir(), profileId + ".txt");
        if (!File.Exists(path)) { error = "Profile not found."; return false; }

        try
        {
            if (IsAuthenticated) SaveCurrentProfile();
            string rawText = File.ReadAllText(path, Encoding.UTF8);
            SavedAccountProfile meta = ParseProfileHeader(profileId, rawText);
            Dictionary<string, string> jar = ParseCookieFileText(rawText);
            string au, ds, pid, vd;
            ParseCookieMetadata(rawText, out au, out ds, out pid, out vd);
            string src = !string.IsNullOrEmpty(meta.SourceBrowser) ? meta.SourceBrowser : "Saved profile";
            if (!TryActivateJar(src, jar, au, ds, pid, vd, meta.Name, meta.Handle, meta.Email, meta.PhotoUrl))
            {
                error = "Saved session expired for " + (!string.IsNullOrEmpty(meta.Name) ? meta.Name : "this account") + ". Please sign in again.";
                return false;
            }
            lock (_lk) { _activeRawCookies = rawText; }
            AutoDetectEnabled = true;
            DetectionComplete = true;
            try { File.WriteAllText(SavedCookiesPath(), rawText, new UTF8Encoding(false)); } catch { }
            SaveCurrentProfile();
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static void RemoveSavedProfile(string profileId)
    {
        if (string.IsNullOrEmpty(profileId)) return;
        foreach (char c in Path.GetInvalidFileNameChars())
            if (profileId.IndexOf(c) >= 0) return;
        try
        {
            string path = Path.Combine(SavedProfilesDir(), profileId + ".txt");
            if (File.Exists(path)) File.Delete(path);
        }
        catch { }
    }

    public static void DetectAsync(Action onDone)
    {
        if (_detecting) return;
        _detecting = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { DetectNow(); }
            catch { }
            finally { _detecting = false; DetectionComplete = true; }
            if (onDone != null) onDone();
        });
    }

    public static void DetectNow()
    {
        if (!AutoDetectEnabled)
        {
            ClearSession("Auto-detect disabled; using local taste");
            DetectionComplete = true;
            return;
        }

        bool sawLocked = false;
        bool sawV20 = false;

        // 1. Saved / exported %APPDATA%\Metrolist\cookies.txt
        string savedPath = SavedCookiesPath();
        if (File.Exists(savedPath))
        {
            try
            {
                string rawText = File.ReadAllText(savedPath, Encoding.UTF8);
                Dictionary<string, string> jar = ParseCookieFileText(rawText);
                string au, ds, pid, vd;
                ParseCookieMetadata(rawText, out au, out ds, out pid, out vd);
                if (TryActivateJar("Saved session", jar, au, ds, pid, vd))
                {
                    lock (_lk) { _activeRawCookies = rawText; }
                    SaveCurrentProfile();
                    return;
                }
            }
            catch { }
        }

        // 2. Gecko browsers (Firefox / Zen / Floorp / LibreWolf / Waterfox — unencrypted SQLite cookies)
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string[] geckoRoots = new string[]
        {
            "Mozilla Firefox|" + Path.Combine(appData, @"Mozilla\Firefox\Profiles"),
            "Zen Browser|" + Path.Combine(appData, @"zen\Profiles"),
            "Floorp|" + Path.Combine(appData, @"Floorp\Profiles"),
            "LibreWolf|" + Path.Combine(appData, @"LibreWolf\Profiles"),
            "Waterfox|" + Path.Combine(appData, @"Waterfox\Profiles")
        };
        foreach (string gr in geckoRoots)
        {
            string[] gp = gr.Split('|');
            if (!Directory.Exists(gp[1])) continue;
            string[] profs = SafeGetDirs(gp[1]);
            foreach (string prof in profs)
            {
                string dbPath = Path.Combine(prof, "cookies.sqlite");
                if (!File.Exists(dbPath)) continue;
                bool lck;
                Dictionary<string, string> jar = ReadGeckoCookies(dbPath, out lck);
                if (lck) sawLocked = true;
                if (TryActivateJar(gp[0], jar)) return;
            }
        }

        // 3. Chromium browsers (DPAPI v10/v11 only; App-Bound v20 & OS locks are skipped cleanly)
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] chromRoots = new string[]
        {
            "Chrome|" + Path.Combine(localAppData, @"Google\Chrome\User Data"),
            "Edge|" + Path.Combine(localAppData, @"Microsoft\Edge\User Data"),
            "Brave|" + Path.Combine(localAppData, @"BraveSoftware\Brave-Browser\User Data"),
            "Vivaldi|" + Path.Combine(localAppData, @"Vivaldi\User Data"),
            "Opera|" + Path.Combine(appData, @"Opera Software\Opera Stable"),
            "Opera GX|" + Path.Combine(appData, @"Opera Software\Opera GX Stable"),
            "Chromium|" + Path.Combine(localAppData, @"Chromium\User Data")
        };
        foreach (string cr in chromRoots)
        {
            string[] cp = cr.Split('|');
            string userDataDir = cp[1];
            if (!Directory.Exists(userDataDir)) continue;
            byte[] masterKey = ReadChromiumMasterKey(Path.Combine(userDataDir, "Local State"));

            List<string> profDirs = new List<string>();
            if (File.Exists(Path.Combine(userDataDir, @"Network\Cookies")) || File.Exists(Path.Combine(userDataDir, "Cookies")))
                profDirs.Add(userDataDir);
            foreach (string sub in SafeGetDirs(userDataDir))
            {
                string dn = Path.GetFileName(sub);
                if (string.Equals(dn, "Default", StringComparison.OrdinalIgnoreCase) ||
                    dn.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase))
                    profDirs.Add(sub);
            }

            foreach (string pdir in profDirs)
            {
                string cdb = Path.Combine(pdir, @"Network\Cookies");
                if (!File.Exists(cdb)) cdb = Path.Combine(pdir, "Cookies");
                if (!File.Exists(cdb)) continue;
                bool lck, v20;
                Dictionary<string, string> jar = ReadChromiumCookies(cdb, masterKey, out lck, out v20);
                if (lck) sawLocked = true;
                if (v20) sawV20 = true;
                string label = profDirs.Count > 1 ? (cp[0] + " (" + Path.GetFileName(pdir) + ")") : cp[0];
                if (TryActivateJar(label, jar)) return;
            }
        }

        string note = "Not signed in — using local taste";
        if (sawV20) note = "Browser uses App-Bound cookies (v20); using local taste (or import cookies.txt)";
        else if (sawLocked) note = "Browser cookie DB locked while open; using local taste";
        ClearSession(note);
        DetectionComplete = true;
    }

    public class CookiesImportCandidateResult
    {
        public bool Ok;
        public string Error = "";
        public string RawContent = "";
        public Dictionary<string, string> Jar;
        public string AuthUser = "0";
        public string DataSyncId = "";
        public string PageId = "";
        public string VisitorData = "";
        public List<YouTubeAccountCandidate> Accounts = new List<YouTubeAccountCandidate>();
    }

    public static bool LooksLikeYouTubeCookies(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return false;
        bool hasSap = content.IndexOf("SAPISID", StringComparison.Ordinal) >= 0 ||
                      content.IndexOf("__Secure-3PAPISID", StringComparison.Ordinal) >= 0 ||
                      content.IndexOf("__Secure-1PAPISID", StringComparison.Ordinal) >= 0;
        if (!hasSap) return false;
        bool hasDomain = content.IndexOf("youtube.com", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         content.IndexOf("google.com", StringComparison.OrdinalIgnoreCase) >= 0;
        if (hasDomain) return true;
        return content.IndexOf("SID=", StringComparison.Ordinal) >= 0 ||
               content.IndexOf("__Secure-1PSID=", StringComparison.Ordinal) >= 0 ||
               content.IndexOf("__Secure-3PSID=", StringComparison.Ordinal) >= 0 ||
               content.IndexOf("LOGIN_INFO=", StringComparison.Ordinal) >= 0;
    }

    public static CookiesImportCandidateResult PrepareCookiesImport(string content)
    {
        CookiesImportCandidateResult res = new CookiesImportCandidateResult();
        res.RawContent = content ?? "";
        Dictionary<string, string> jar = ParseCookieFileText(content);
        res.Jar = jar;
        string sap = FirstOf(jar, "SAPISID", "__Secure-3PAPISID", "__Secure-1PAPISID");
        string sid = FirstOf(jar, "SID", "__Secure-3PSID", "__Secure-1PSID", "LOGIN_INFO");
        if (string.IsNullOrEmpty(sap) || string.IsNullOrEmpty(sid))
        {
            res.Error = "No active YouTube sign-in cookies were found. Make sure you are signed in to music.youtube.com in your browser and export all youtube.com cookies (including HttpOnly cookies).";
            return res;
        }
        string au, ds, pid, vd;
        ParseCookieMetadata(content, out au, out ds, out pid, out vd);
        string sap1p = jar.ContainsKey("__Secure-1PAPISID") ? jar["__Secure-1PAPISID"] : "";
        string sap3p = jar.ContainsKey("__Secure-3PAPISID") ? jar["__Secure-3PAPISID"] : "";
        string hdr = BuildCookieHeader(jar);
        string fn, fh, fe, fp;
        if (!VerifyWithYouTubeMusic(hdr, sap, sap1p, sap3p, au, ds, pid, out fn, out fh, out fe, out fp))
        {
            res.Error = "Those YouTube cookies appear expired or incomplete. Refresh music.youtube.com in your browser and export again.";
            return res;
        }
        List<YouTubeAccountCandidate> cands = string.IsNullOrEmpty(ds)
            ? FetchYouTubeAccounts(hdr, sap, sap1p, sap3p, au)
            : new List<YouTubeAccountCandidate>();
        if (cands != null && cands.Count == 1)
        {
            YouTubeAccountCandidate only = cands[0];
            au = string.IsNullOrWhiteSpace(only.AuthUser) ? au : only.AuthUser;
            if (!string.IsNullOrEmpty(only.DataSyncId)) ds = only.DataSyncId;
            if (!string.IsNullOrEmpty(only.PageId)) pid = only.PageId;
        }
        res.AuthUser = au;
        res.DataSyncId = ds;
        res.PageId = pid;
        res.VisitorData = vd;
        res.Accounts = cands ?? new List<YouTubeAccountCandidate>();
        res.Ok = true;
        return res;
    }

    public static bool FinalizeCookiesImport(CookiesImportCandidateResult prep, YouTubeAccountCandidate chosenOrNull)
    {
        if (prep == null || !prep.Ok || prep.Jar == null) return false;
        string au = prep.AuthUser;
        string ds = prep.DataSyncId;
        string pid = prep.PageId;
        string fn = "", fh = "", fe = "", fp = "";
        if (chosenOrNull != null)
        {
            au = string.IsNullOrWhiteSpace(chosenOrNull.AuthUser) ? "0" : chosenOrNull.AuthUser;
            ds = !string.IsNullOrEmpty(chosenOrNull.DataSyncId)
                ? chosenOrNull.DataSyncId
                : (!string.IsNullOrEmpty(chosenOrNull.PageId) ? chosenOrNull.PageId : "");
            pid = chosenOrNull.PageId ?? "";
            fn = chosenOrNull.Name ?? "";
            fh = chosenOrNull.Handle ?? "";
            fe = chosenOrNull.Email ?? "";
            fp = chosenOrNull.PhotoUrl ?? "";
        }
        if (!TryActivateJar("cookies.txt", prep.Jar, au, ds, pid, prep.VisitorData, fn, fh, fe, fp))
            return false;
        try
        {
            string toSave = UpsertNetscapeMetadata(prep.RawContent, prep.Jar, au, ds, pid, prep.VisitorData);
            lock (_lk) { _activeRawCookies = toSave; }
            File.WriteAllText(SavedCookiesPath(), toSave, new UTF8Encoding(false));
            SaveCurrentProfile();
        }
        catch { }
        DetectionComplete = true;
        return true;
    }

    public static bool ImportCookiesFile(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
        try
        {
            string content = File.ReadAllText(filePath, Encoding.UTF8);
            CookiesImportCandidateResult prep = PrepareCookiesImport(content);
            return prep.Ok && FinalizeCookiesImport(prep, null);
        }
        catch { }
        return false;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr pszPath);

    public static List<string> GetDownloadsSearchDirs()
    {
        List<string> dirs = new List<string>();
        try
        {
            Guid downloadsGuid = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr pPath = IntPtr.Zero;
            if (SHGetKnownFolderPath(ref downloadsGuid, 0, IntPtr.Zero, out pPath) == 0 && pPath != IntPtr.Zero)
            {
                try
                {
                    string kf = Marshal.PtrToStringUni(pPath);
                    if (!string.IsNullOrEmpty(kf) && Directory.Exists(kf))
                        dirs.Add(kf);
                }
                finally { Marshal.FreeCoTaskMem(pPath); }
            }
        }
        catch { }
        try
        {
            string profDl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (!string.IsNullOrEmpty(profDl) && Directory.Exists(profDl) &&
                !dirs.Exists(delegate(string d) { return string.Equals(d, profDl, StringComparison.OrdinalIgnoreCase); }))
                dirs.Add(profDl);
        }
        catch { }
        return dirs;
    }

    public static void StartIsolatedFallbackSignIn(Action<bool, string> onDone, bool switchAccount = false)
    {
        int myGen = Interlocked.Increment(ref _signInGen);
        RunIsolatedBrowserSignIn(onDone, myGen, switchAccount);
    }

    public static void ClearSavedCookies()
    {
        try { string p = SavedCookiesPath(); if (File.Exists(p)) File.Delete(p); } catch { }
        ClearSession("Cleared saved cookies; using local taste");
    }

    public static void SignOut()
    {
        try { string p = SavedCookiesPath(); if (File.Exists(p)) File.Delete(p); } catch { }
        string webAuthDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist", "WebAuth");
        try
        {
            string c1 = Path.Combine(webAuthDir, @"Default\Network\Cookies");
            string c2 = Path.Combine(webAuthDir, @"Default\Cookies");
            if (File.Exists(c1)) File.Delete(c1);
            if (File.Exists(c2)) File.Delete(c2);
        }
        catch { }
        ClearSession("Signed out — using local taste");
    }

    public static string AccountSummary()
    {
        if (!IsAuthenticated) return "";
        List<string> parts = new List<string>();
        if (!string.IsNullOrEmpty(AccountName)) parts.Add(AccountName);
        if (!string.IsNullOrEmpty(AccountHandle)) parts.Add(AccountHandle);
        if (!string.IsNullOrEmpty(AccountEmail) &&
            !string.Equals(AccountEmail, AccountHandle, StringComparison.OrdinalIgnoreCase))
            parts.Add(AccountEmail);
        return parts.Count > 0 ? string.Join(" · ", parts.ToArray()) : "YouTube Account";
    }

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
               "--remote-debugging-port=" + port + " " +
               "--remote-allow-origins=* --no-first-run --no-default-browser-check " +
               "--disable-features=msEdgeSingleSignOn --window-size=960,720";
    }

    static string FriendlyBrowserSignInLabel(string exe)
    {
        string name = (Path.GetFileNameWithoutExtension(exe) ?? "").ToLowerInvariant();
        if (name.Contains("chrome")) return "YouTube Sign-in (Chrome)";
        if (name.Contains("msedge") || name.Contains("edge")) return "YouTube Sign-in (Edge)";
        if (name.Contains("brave")) return "YouTube Sign-in (Brave)";
        if (name.Contains("vivaldi")) return "YouTube Sign-in (Vivaldi)";
        if (name.Contains("opera")) return "YouTube Sign-in (Opera)";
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
                    msg = "No supported browser (Chrome, Edge, Brave, Vivaldi, Opera) found for sign-in.";
                    return;
                }
                int prevPort = Interlocked.Exchange(ref _activeCdpPort, 0);
                if (prevPort > 0)
                {
                    CloseCdpBrowser(prevPort);
                    Thread.Sleep(350);
                }

                port = FindFreePort();
                authDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist", "WebAuth");
                try { Directory.CreateDirectory(authDir); } catch { }
                if (switchAccount)
                {
                    string[] staleFiles = new string[]
                    {
                        Path.Combine(authDir, @"Default\Network\Cookies"),
                        Path.Combine(authDir, @"Default\Network\Cookies-journal"),
                        Path.Combine(authDir, @"Default\Cookies"),
                        Path.Combine(authDir, @"Default\Cookies-journal")
                    };
                    for (int si = 0; si < staleFiles.Length; si++)
                        try { if (File.Exists(staleFiles[si])) File.Delete(staleFiles[si]); } catch { }
                }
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
                        try { File.WriteAllText(SavedCookiesPath(), serialized, new UTF8Encoding(false)); } catch { }
                        AutoDetectEnabled = true;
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

    static readonly HashSet<string> _chromiumExeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe", "msedge.exe", "brave.exe", "vivaldi.exe", "opera.exe", "chromium.exe", "thorium.exe"
    };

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

    static string FindDefaultChromiumBrowserExe(out string profileArg)
    {
        profileArg = "";
        try
        {
            string[] schemes = new string[] { "https", "http" };
            for (int i = 0; i < schemes.Length; i++)
            {
                using (RegistryKey uc = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\" + schemes[i] + @"\UserChoice"))
                {
                    if (uc == null) continue;
                    string progId = uc.GetValue("ProgId") as string;
                    if (string.IsNullOrEmpty(progId)) continue;
                    string sub = progId + @"\shell\open\command";
                    string cmd = null;
                    using (RegistryKey k1 = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + sub))
                        if (k1 != null) cmd = k1.GetValue(null) as string;
                    if (string.IsNullOrEmpty(cmd))
                    {
                        using (RegistryKey k2 = Registry.ClassesRoot.OpenSubKey(sub))
                            if (k2 != null) cmd = k2.GetValue(null) as string;
                    }
                    string pArg;
                    string exe = ParseBrowserCommandExe(cmd, out pArg);
                    if (!string.IsNullOrEmpty(exe) && File.Exists(exe) &&
                        _chromiumExeNames.Contains(Path.GetFileName(exe)))
                    {
                        profileArg = pArg;
                        return exe;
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
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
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
            if (string.IsNullOrEmpty(wsUrl)) return null;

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
                if (!string.IsNullOrEmpty(wsUrl))
                    SendCdpCommand(wsUrl, "{\"id\":99,\"method\":\"Browser.close\"}");
            }
        }
        catch { }
    }

    internal static string SerializeNetscapeCookies(List<CdpCookie> cookies)
    {
        return SerializeNetscapeCookies(cookies, null, null, null, null);
    }

    internal static string SerializeNetscapeCookies(List<CdpCookie> cookies, string authUser, string dataSyncId, string pageId, string visitorData)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("# Netscape HTTP Cookie File");
        if (!string.IsNullOrEmpty(authUser)) sb.AppendLine("# Metrolist-AuthUser: " + authUser.Trim());
        if (!string.IsNullOrEmpty(dataSyncId)) sb.AppendLine("# Metrolist-DataSyncId: " + dataSyncId.Trim());
        if (!string.IsNullOrEmpty(pageId)) sb.AppendLine("# Metrolist-PageId: " + pageId.Trim());
        if (!string.IsNullOrEmpty(visitorData)) sb.AppendLine("# Metrolist-VisitorData: " + visitorData.Trim());
        if (cookies == null) return sb.ToString();
        for (int i = 0; i < cookies.Count; i++)
        {
            CdpCookie c = cookies[i];
            if (c == null || string.IsNullOrEmpty(c.Name) || string.IsNullOrEmpty(c.Domain)) continue;
            string dom = c.Domain.ToLowerInvariant();
            if (!dom.Contains("youtube.com") && !dom.Contains("google.com")) continue;
            bool includeSub = dom.StartsWith(".");
            long exp = c.Expires > 0 ? c.Expires : 2147483647L;
            sb.Append(c.Domain).Append('\t')
              .Append(includeSub ? "TRUE" : "FALSE").Append('\t')
              .Append(string.IsNullOrEmpty(c.Path) ? "/" : c.Path).Append('\t')
              .Append(c.Secure ? "TRUE" : "FALSE").Append('\t')
              .Append(exp).Append('\t')
              .Append(c.Name).Append('\t')
              .Append(c.Value ?? "").AppendLine();
        }
        return sb.ToString();
    }

    internal static void ParseCookieMetadata(string content, out string authUser, out string dataSyncId, out string pageId, out string visitorData)
    {
        authUser = "0";
        dataSyncId = "";
        pageId = "";
        visitorData = "";
        if (string.IsNullOrEmpty(content)) return;
        string normalized = UnescapeCmdCurlIfNeeded(content);
        string[] lines = normalized.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            string l = lines[i].Trim();
            if (l.StartsWith("# Metrolist-AuthUser:", StringComparison.OrdinalIgnoreCase))
                authUser = l.Substring(21).Trim();
            else if (l.StartsWith("# Metrolist-DataSyncId:", StringComparison.OrdinalIgnoreCase))
                dataSyncId = l.Substring(23).Trim();
            else if (l.StartsWith("# Metrolist-PageId:", StringComparison.OrdinalIgnoreCase))
                pageId = l.Substring(19).Trim();
            else if (l.StartsWith("# Metrolist-VisitorData:", StringComparison.OrdinalIgnoreCase))
                visitorData = l.Substring(24).Trim();
            else if (l.StartsWith("x-goog-authuser:", StringComparison.OrdinalIgnoreCase))
                authUser = l.Substring(16).Trim();
            else if (l.StartsWith("x-goog-pageid:", StringComparison.OrdinalIgnoreCase))
                pageId = l.Substring(14).Trim();
            else if (l.StartsWith("x-goog-visitor-id:", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(visitorData))
                visitorData = l.Substring(18).Trim();
        }
        if (string.IsNullOrEmpty(pageId))
        {
            Match mPid = Regex.Match(normalized, @"(?:""x-goog-pageid""\s*:\s*""|x-goog-pageid:\s*)([0-9A-Za-z_\-]+)", RegexOptions.IgnoreCase);
            if (mPid.Success) pageId = mPid.Groups[1].Value.Trim();
        }
        if (authUser == "0")
        {
            Match mAu = Regex.Match(normalized, @"(?:""x-goog-authuser""\s*:\s*""|x-goog-authuser:\s*)([0-9]+)", RegexOptions.IgnoreCase);
            if (mAu.Success) authUser = mAu.Groups[1].Value.Trim();
        }
        if (string.IsNullOrEmpty(visitorData))
        {
            Match mVd = Regex.Match(normalized, @"(?:""x-goog-visitor-id""\s*:\s*""|x-goog-visitor-id:\s*)([A-Za-z0-9%_\-=]+)", RegexOptions.IgnoreCase);
            if (mVd.Success) visitorData = mVd.Groups[1].Value.Trim();
        }
        if (string.IsNullOrWhiteSpace(authUser)) authUser = "0";
    }

    static string UnescapeCmdCurlIfNeeded(string content)
    {
        if (string.IsNullOrEmpty(content)) return "";
        if (content.IndexOf("^\"", StringComparison.Ordinal) < 0 &&
            content.IndexOf("^\r", StringComparison.Ordinal) < 0 &&
            content.IndexOf("^\n", StringComparison.Ordinal) < 0)
            return content;
        string s = Regex.Replace(content, @"\^\r?\n\s*", " ");
        s = Regex.Replace(s, @"\^([\^""&%<>|!\(\)])", "$1");
        return s;
    }

    static string ExtractCookieHeaderText(string content)
    {
        string txt = UnescapeCmdCurlIfNeeded(content).Trim();
        if (string.IsNullOrEmpty(txt)) return "";

        // 1. Chrome DevTools "Copy as cURL" (-b / --cookie or -H 'cookie: ...' / -H "cookie: ...")
        Match mCurlB = Regex.Match(txt, @"(?:^|\s)(?:-b|--cookie)\s+(?:'([^']+)'|""([^""]+)"")", RegexOptions.IgnoreCase);
        if (mCurlB.Success)
            return !string.IsNullOrEmpty(mCurlB.Groups[1].Value) ? mCurlB.Groups[1].Value : mCurlB.Groups[2].Value;

        Match mCurlH = Regex.Match(txt, @"(?:-H|--header)\s+(?:'cookie:\s*([^']+)'|""cookie:\s*([^""]+)"")", RegexOptions.IgnoreCase);
        if (mCurlH.Success)
            return !string.IsNullOrEmpty(mCurlH.Groups[1].Value) ? mCurlH.Groups[1].Value : mCurlH.Groups[2].Value;

        // 2. Chrome DevTools "Copy as fetch" ("cookie": "...")
        Match mFetch = Regex.Match(txt, @"""cookie""\s*:\s*""([^""]+)""", RegexOptions.IgnoreCase);
        if (mFetch.Success)
            return mFetch.Groups[1].Value;

        // 3. Chrome DevTools "Copy request headers" or multi-line HTTP headers (line starting with cookie:)
        string[] rawLines = txt.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < rawLines.Length; i++)
        {
            string l = rawLines[i].Trim();
            if (l.StartsWith("cookie:", StringComparison.OrdinalIgnoreCase))
                return l.Substring(7).Trim();
        }

        // 4. Plain "Cookie: a=b; c=d" or "a=b; c=d"
        if (txt.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase))
            txt = txt.Substring(7).Trim();
        return txt;
    }

    internal static string UpsertNetscapeMetadata(string rawContent, Dictionary<string, string> jar,
        string authUser, string dataSyncId, string pageId, string visitorData)
    {
        List<string> bodyLines = new List<string>();
        bool hasNetscape = false;
        if (!string.IsNullOrEmpty(rawContent))
        {
            string[] lines = rawContent.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i].Trim();
                if (raw.Length == 0) continue;
                if (raw.StartsWith("# Netscape", StringComparison.OrdinalIgnoreCase) ||
                    raw.StartsWith("# HTTP Cookie", StringComparison.OrdinalIgnoreCase) ||
                    raw.StartsWith("# Metrolist-", StringComparison.OrdinalIgnoreCase))
                    continue;
                string probe = raw.StartsWith("#HttpOnly_", StringComparison.OrdinalIgnoreCase)
                    ? raw.Substring(10) : raw;
                if (!probe.StartsWith("#") && probe.Split('\t').Length >= 7)
                {
                    hasNetscape = true;
                    bodyLines.Add(lines[i]);
                }
            }
        }
        if (hasNetscape && bodyLines.Count > 0)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Netscape HTTP Cookie File");
            if (!string.IsNullOrEmpty(authUser)) sb.AppendLine("# Metrolist-AuthUser: " + authUser.Trim());
            if (!string.IsNullOrEmpty(dataSyncId)) sb.AppendLine("# Metrolist-DataSyncId: " + dataSyncId.Trim());
            if (!string.IsNullOrEmpty(pageId)) sb.AppendLine("# Metrolist-PageId: " + pageId.Trim());
            if (!string.IsNullOrEmpty(visitorData)) sb.AppendLine("# Metrolist-VisitorData: " + visitorData.Trim());
            for (int i = 0; i < bodyLines.Count; i++)
                sb.AppendLine(bodyLines[i]);
            return sb.ToString();
        }
        List<CdpCookie> synthesized = new List<CdpCookie>();
        if (jar != null)
        {
            foreach (KeyValuePair<string, string> kv in jar)
            {
                synthesized.Add(new CdpCookie
                {
                    Domain = ".youtube.com",
                    Name = kv.Key,
                    Value = kv.Value,
                    Path = "/",
                    Secure = true,
                    Expires = 2147483647L
                });
            }
        }
        return SerializeNetscapeCookies(synthesized, authUser, dataSyncId, pageId, visitorData);
    }

    static void ClearSession(string note)
    {
        lock (_lk)
        {
            _cookieHeader = "";
            _sapisid = "";
            _sapisid1p = "";
            _sapisid3p = "";
            _authUser = "0";
            _dataSyncId = "";
            _pageId = "";
            _visitorData = "";
            _activeRawCookies = "";
            SourceBrowser = "";
            AccountName = "";
            AccountHandle = "";
            AccountEmail = "";
            AccountPhotoUrl = "";
            IsAuthenticated = false;
            StatusNote = note ?? "Using local taste";
        }
    }

    static bool TryActivateJar(string sourceName, Dictionary<string, string> jar)
    {
        return TryActivateJar(sourceName, jar, "0", "", "", "");
    }

    static bool TryActivateJar(string sourceName, Dictionary<string, string> jar, string authUser, string dataSyncId, string pageId, string visitorData,
        string fallbackName = "", string fallbackHandle = "", string fallbackEmail = "", string fallbackPhoto = "")
    {
        if (jar == null || jar.Count == 0) return false;
        string sap = FirstOf(jar, "SAPISID", "__Secure-3PAPISID", "__Secure-1PAPISID");
        string sid = FirstOf(jar, "SID", "__Secure-3PSID", "__Secure-1PSID", "LOGIN_INFO");
        if (string.IsNullOrEmpty(sap) || string.IsNullOrEmpty(sid)) return false;

        string sap1p = jar.ContainsKey("__Secure-1PAPISID") ? jar["__Secure-1PAPISID"] : "";
        string sap3p = jar.ContainsKey("__Secure-3PAPISID") ? jar["__Secure-3PAPISID"] : "";
        string hdr = BuildCookieHeader(jar);
        string au = string.IsNullOrWhiteSpace(authUser) ? "0" : authUser.Trim();
        string ds = (dataSyncId ?? "").Trim();
        string pid = (pageId ?? "").Trim();
        string vd = (visitorData ?? "").Trim();

        string accName, accHandle, accEmail, accPhoto;
        if (!VerifyWithYouTubeMusic(hdr, sap, sap1p, sap3p, au, ds, pid, out accName, out accHandle, out accEmail, out accPhoto))
            return false;

        if (!string.IsNullOrEmpty(fallbackName) &&
            (string.IsNullOrEmpty(accName) || (!string.IsNullOrEmpty(fallbackHandle) && string.IsNullOrEmpty(accHandle))))
        {
            accName = fallbackName;
            if (!string.IsNullOrEmpty(fallbackHandle)) accHandle = fallbackHandle;
            if (!string.IsNullOrEmpty(fallbackEmail)) accEmail = fallbackEmail;
            if (!string.IsNullOrEmpty(fallbackPhoto)) accPhoto = fallbackPhoto;
        }

        lock (_lk)
        {
            _cookieHeader = hdr;
            _sapisid = sap;
            _sapisid1p = sap1p;
            _sapisid3p = sap3p;
            _authUser = au;
            _dataSyncId = ds;
            _pageId = pid;
            _visitorData = vd;
            SourceBrowser = sourceName ?? "Browser";
            AccountName = accName ?? "";
            AccountHandle = accHandle ?? "";
            AccountEmail = accEmail ?? "";
            AccountPhotoUrl = accPhoto ?? "";
            IsAuthenticated = true;
            DetectionComplete = true;
            string who = AccountSummary();
            StatusNote = "Connected as " + who + " (" + SourceBrowser + ")";
        }
        return true;
    }

    public static string ContextUserField()
    {
        string ds, pid;
        lock (_lk)
        {
            if (!IsAuthenticated) return "";
            ds = _dataSyncId;
            pid = _pageId;
        }
        string eff = !string.IsNullOrEmpty(ds) ? ds : pid;
        if (string.IsNullOrEmpty(eff)) return "";
        return ",\"user\":{\"onBehalfOfUser\":" + new JavaScriptSerializer().Serialize(eff) + "}";
    }

    public static void ApplyAuthHeaders(HttpWebRequest rq, string origin)
    {
        if (rq == null) return;
        string cookie, sap, s1, s3, au, pid, vd;
        lock (_lk)
        {
            if (!IsAuthenticated || string.IsNullOrEmpty(_cookieHeader)) return;
            cookie = _cookieHeader;
            sap = _sapisid;
            s1 = _sapisid1p;
            s3 = _sapisid3p;
            au = _authUser;
            pid = _pageId;
            vd = _visitorData;
        }
        rq.Headers["Cookie"] = cookie;
        rq.Headers["X-Goog-AuthUser"] = string.IsNullOrEmpty(au) ? "0" : au;
        if (!string.IsNullOrEmpty(pid)) rq.Headers["X-Goog-PageId"] = pid;
        if (!string.IsNullOrEmpty(vd)) rq.Headers["X-Goog-Visitor-Id"] = vd;
        string auth = BuildAuthHeaderValue(sap, s1, s3, string.IsNullOrEmpty(origin) ? "https://music.youtube.com" : origin);
        if (!string.IsNullOrEmpty(auth)) rq.Headers["Authorization"] = auth;
    }

    public static string BuildAuthHeaderValue(string sapisid, string sapisid1p, string sapisid3p, string origin)
    {
        long ts = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        List<string> parts = new List<string>();
        if (!string.IsNullOrEmpty(sapisid))
            parts.Add("SAPISIDHASH " + ts + "_" + Sha1Hex(ts + " " + sapisid + " " + origin));
        if (!string.IsNullOrEmpty(sapisid1p))
            parts.Add("SAPISID1PHASH " + ts + "_" + Sha1Hex(ts + " " + sapisid1p + " " + origin));
        if (!string.IsNullOrEmpty(sapisid3p))
            parts.Add("SAPISID3PHASH " + ts + "_" + Sha1Hex(ts + " " + sapisid3p + " " + origin));
        return string.Join(" ", parts.ToArray());
    }

    static string Sha1Hex(string text)
    {
        using (SHA1CryptoServiceProvider sha = new SHA1CryptoServiceProvider())
        {
            byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
            StringBuilder sb = new StringBuilder(h.Length * 2);
            for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
            return sb.ToString();
        }
    }

    static string PostAccountEndpoint(string url, string clientNameHeader, string clientVer, string clientName, string bodyJson,
        string cookieHdr, string sap, string s1, string s3, string origin, string authUser, string pageId)
    {
        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
        rq.Method = "POST";
        rq.ContentType = "application/json";
        rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0";
        rq.Timeout = 7000;
        rq.ReadWriteTimeout = 7000;
        rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        rq.Headers["X-Goog-Api-Format-Version"] = "1";
        rq.Headers["X-YouTube-Client-Name"] = clientNameHeader;
        rq.Headers["X-YouTube-Client-Version"] = clientVer;
        rq.Headers["Origin"] = origin;
        rq.Headers["X-Origin"] = origin;
        rq.Referer = origin + "/";
        rq.Headers["Cookie"] = cookieHdr;
        rq.Headers["X-Goog-AuthUser"] = string.IsNullOrEmpty(authUser) ? "0" : authUser;
        if (!string.IsNullOrEmpty(pageId)) rq.Headers["X-Goog-PageId"] = pageId;
        string auth = BuildAuthHeaderValue(sap, s1, s3, origin);
        if (!string.IsNullOrEmpty(auth)) rq.Headers["Authorization"] = auth;
        byte[] body = Encoding.UTF8.GetBytes(bodyJson);
        rq.ContentLength = body.Length;
        using (Stream st = rq.GetRequestStream()) st.Write(body, 0, body.Length);
        using (WebResponse rs = rq.GetResponse())
        using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
            return sr.ReadToEnd();
    }

    static bool VerifyWithYouTubeMusic(string cookieHdr, string sap, string s1, string s3, string authUser, string dataSyncId, string pageId,
        out string accName, out string accHandle, out string accEmail, out string accPhoto)
    {
        accName = "";
        accHandle = "";
        accEmail = "";
        accPhoto = "";
        try
        {
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
            string eff = !string.IsNullOrEmpty(dataSyncId) ? dataSyncId : pageId;
            string userField = !string.IsNullOrEmpty(eff) ? (",\"user\":{\"onBehalfOfUser\":" + js.Serialize(eff) + "}") : "";
            string bodyJson = "{\"context\":{\"client\":{\"clientName\":\"WEB_REMIX\",\"clientVersion\":\"1.20250310.01.00\",\"hl\":\"en\",\"gl\":\"" + MetrolistBrowse.UserCountryCode() + "\"}" + userField + "}}";
            string resp = PostAccountEndpoint(
                "https://music.youtube.com/youtubei/v1/account/account_menu?prettyPrint=false",
                "67", "1.20250310.01.00", "WEB_REMIX", bodyJson,
                cookieHdr, sap, s1, s3, "https://music.youtube.com", authUser, pageId);

            object root = js.DeserializeObject(resp);
            string actName = "", actHandle = "", actEmail = "", actPhoto = "";
            string selName = "", selHandle = "", selEmail = "", selPhoto = "";
            string googName = "", googHandle = "", googEmail = "", googPhoto = "";
            WalkJson(root, delegate(string key, Dictionary<string, object> n)
            {
                if (key == "activeAccountHeaderRenderer")
                {
                    string nm = JsonText(n, "accountName") ?? JsonText(n, "name");
                    string hd = JsonText(n, "channelHandle");
                    string em = JsonText(n, "email");
                    string ph = JsonThumbUrl(n, "accountPhoto");
                    if (!string.IsNullOrEmpty(nm) && string.IsNullOrEmpty(actName)) actName = nm;
                    if (!string.IsNullOrEmpty(hd) && string.IsNullOrEmpty(actHandle)) actHandle = hd;
                    if (!string.IsNullOrEmpty(em) && string.IsNullOrEmpty(actEmail)) actEmail = em;
                    if (!string.IsNullOrEmpty(ph) && string.IsNullOrEmpty(actPhoto)) actPhoto = ph;
                }
                else if (key == "googleAccountHeaderRenderer")
                {
                    string nm = JsonText(n, "accountName") ?? JsonText(n, "name");
                    string hd = JsonText(n, "channelHandle");
                    string em = JsonText(n, "email");
                    string ph = JsonThumbUrl(n, "accountPhoto");
                    if (!string.IsNullOrEmpty(nm) && string.IsNullOrEmpty(googName)) googName = nm;
                    if (!string.IsNullOrEmpty(hd) && string.IsNullOrEmpty(googHandle)) googHandle = hd;
                    if (!string.IsNullOrEmpty(em) && string.IsNullOrEmpty(googEmail)) googEmail = em;
                    if (!string.IsNullOrEmpty(ph) && string.IsNullOrEmpty(googPhoto)) googPhoto = ph;
                }
                else if (key == "accountItemRenderer" || key == "accountItem")
                {
                    object sel;
                    if (n.TryGetValue("isSelected", out sel) && sel is bool && (bool)sel)
                    {
                        string nm = JsonText(n, "accountName");
                        string hd = JsonText(n, "channelHandle");
                        string by = JsonText(n, "accountByline");
                        string ph = JsonThumbUrl(n, "accountPhoto");
                        if (!string.IsNullOrEmpty(nm) && string.IsNullOrEmpty(selName)) selName = nm;
                        if (!string.IsNullOrEmpty(hd) && string.IsNullOrEmpty(selHandle)) selHandle = hd;
                        if (!string.IsNullOrEmpty(ph) && string.IsNullOrEmpty(selPhoto)) selPhoto = ph;
                        if (!string.IsNullOrEmpty(by))
                        {
                            if (by.StartsWith("@") && string.IsNullOrEmpty(selHandle)) selHandle = by;
                            else if (by.Contains("@") && !by.StartsWith("@") && string.IsNullOrEmpty(selEmail)) selEmail = by;
                        }
                    }
                }
            });
            accName = !string.IsNullOrEmpty(actName) ? actName : (!string.IsNullOrEmpty(selName) ? selName : googName);
            accHandle = !string.IsNullOrEmpty(actHandle) ? actHandle : (!string.IsNullOrEmpty(selHandle) ? selHandle : googHandle);
            accEmail = !string.IsNullOrEmpty(actEmail) ? actEmail : (!string.IsNullOrEmpty(selEmail) ? selEmail : googEmail);
            accPhoto = !string.IsNullOrEmpty(actPhoto) ? actPhoto : (!string.IsNullOrEmpty(selPhoto) ? selPhoto : googPhoto);
            return !string.IsNullOrEmpty(accName) || !string.IsNullOrEmpty(accHandle) || !string.IsNullOrEmpty(accEmail);
        }
        catch
        {
            return false;
        }
    }

    internal static List<YouTubeAccountCandidate> ExtractAccountCandidatesFromJson(string json, string defaultAuthUser)
    {
        List<YouTubeAccountCandidate> list = new List<YouTubeAccountCandidate>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
            object root = js.DeserializeObject(json ?? "");
            WalkJson(root, delegate(string key, Dictionary<string, object> n)
            {
                if (key != "accountItemRenderer" && key != "accountItem") return;
                string nm = JsonText(n, "accountName");
                if (string.IsNullOrEmpty(nm)) return;
                string hd = JsonText(n, "channelHandle") ?? "";
                string by = JsonText(n, "accountByline") ?? "";
                string ph = JsonThumbUrl(n, "accountPhoto") ?? "";
                string em = "";
                if (!string.IsNullOrEmpty(by))
                {
                    if (by.StartsWith("@") && string.IsNullOrEmpty(hd)) hd = by;
                    else if (by.Contains("@") && !by.StartsWith("@")) em = by;
                }
                object selObj;
                bool isSel = n.TryGetValue("isSelected", out selObj) && selObj is bool && (bool)selObj;
                string au = string.IsNullOrWhiteSpace(defaultAuthUser) ? "0" : defaultAuthUser.Trim();
                string pageId = "";
                string dataSyncId = "";
                WalkJson(n, delegate(string k2, Dictionary<string, object> m)
                {
                    if (k2 == "pageIdToken" && string.IsNullOrEmpty(pageId))
                    {
                        object po;
                        if (m.TryGetValue("pageId", out po) && po is string) pageId = (string)po;
                    }
                    else if (k2 == "datasyncIdToken" && string.IsNullOrEmpty(dataSyncId))
                    {
                        object dso;
                        if (m.TryGetValue("datasyncIdToken", out dso) && dso is string)
                        {
                            string rawDs = (string)dso;
                            int sep = rawDs.IndexOf("||", StringComparison.Ordinal);
                            dataSyncId = sep >= 0 ? rawDs.Substring(0, sep) : rawDs;
                        }
                    }
                    else if (k2 == "accountSigninToken")
                    {
                        object uo;
                        if (m.TryGetValue("signinUrl", out uo) && uo is string)
                        {
                            string su = (string)uo;
                            System.Text.RegularExpressions.Match mx = System.Text.RegularExpressions.Regex.Match(su, @"[?&]authuser=(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            if (mx.Success) au = mx.Groups[1].Value;
                        }
                    }
                });
                string dedup = !string.IsNullOrEmpty(pageId) ? ("p:" + pageId)
                    : (!string.IsNullOrEmpty(dataSyncId) ? ("d:" + dataSyncId)
                    : (!string.IsNullOrEmpty(hd) ? ("h:" + au + ":" + hd) : ("n:" + au + ":" + nm)));
                if (!seen.Add(dedup)) return;
                YouTubeAccountCandidate c = new YouTubeAccountCandidate();
                c.Name = nm;
                c.Handle = hd;
                c.Email = em;
                c.PhotoUrl = ph;
                c.AuthUser = au;
                c.PageId = pageId;
                c.DataSyncId = dataSyncId;
                c.IsSelected = isSel;
                list.Add(c);
            });
        }
        catch { }
        return list;
    }

    static List<YouTubeAccountCandidate> FetchYouTubeAccounts(string cookieHdr, string sap, string s1, string s3, string hintAuthUser)
    {
        List<YouTubeAccountCandidate> merged = new List<YouTubeAccountCandidate>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> tryUsers = new List<string>();
        if (!string.IsNullOrWhiteSpace(hintAuthUser)) tryUsers.Add(hintAuthUser.Trim());
        if (!tryUsers.Contains("0")) tryUsers.Add("0");
        if (!tryUsers.Contains("1")) tryUsers.Add("1");

        for (int ui = 0; ui < tryUsers.Count; ui++)
        {
            string au = tryUsers[ui];
            // Probe authuser=1 too unless we already found multiple channels/accounts
            if (ui > 0 && merged.Count > 1 && au == "1" && tryUsers[0] != "1") break;
            try
            {
                string bodyJson = "{\"context\":{\"client\":{\"clientName\":\"WEB\",\"clientVersion\":\"2.20250601.01.00\",\"hl\":\"en\",\"gl\":\"" + MetrolistBrowse.UserCountryCode() + "\"}},\"accountReadMask\":{\"returnOwner\":true,\"returnBrandAccounts\":true,\"returnPersonaAccounts\":true}}";
                string resp = PostAccountEndpoint(
                    "https://www.youtube.com/youtubei/v1/account/accounts_list?prettyPrint=false",
                    "1", "2.20250601.01.00", "WEB", bodyJson,
                    cookieHdr, sap, s1, s3, "https://www.youtube.com", au, "");
                foreach (YouTubeAccountCandidate c in ExtractAccountCandidatesFromJson(resp, au))
                {
                    string key = !string.IsNullOrEmpty(c.PageId) ? c.PageId : (!string.IsNullOrEmpty(c.DataSyncId) ? c.DataSyncId : (c.AuthUser + "|" + c.Name + "|" + c.Handle));
                    if (seen.Add(key)) merged.Add(c);
                }
            }
            catch { }
        }
        if (merged.Count == 0)
        {
            try
            {
                string au = string.IsNullOrWhiteSpace(hintAuthUser) ? "0" : hintAuthUser.Trim();
                string bodyJson = "{\"context\":{\"client\":{\"clientName\":\"WEB_REMIX\",\"clientVersion\":\"1.20250310.01.00\",\"hl\":\"en\",\"gl\":\"" + MetrolistBrowse.UserCountryCode() + "\"}}}";
                string resp = PostAccountEndpoint(
                    "https://music.youtube.com/youtubei/v1/account/account_menu?prettyPrint=false",
                    "67", "1.20250310.01.00", "WEB_REMIX", bodyJson,
                    cookieHdr, sap, s1, s3, "https://music.youtube.com", au, "");
                foreach (YouTubeAccountCandidate c in ExtractAccountCandidatesFromJson(resp, au))
                {
                    string key = !string.IsNullOrEmpty(c.PageId) ? c.PageId : (!string.IsNullOrEmpty(c.DataSyncId) ? c.DataSyncId : (c.AuthUser + "|" + c.Name + "|" + c.Handle));
                    if (seen.Add(key)) merged.Add(c);
                }
            }
            catch { }
        }
        return merged;
    }

    // ---- Cookie parsers & browser database readers ----
    internal static Dictionary<string, string> ParseCookieFileText(string content)
    {
        Dictionary<string, string> jar = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(content)) return jar;

        bool sawNetscape = false;
        string[] lines = content.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("#HttpOnly_", StringComparison.OrdinalIgnoreCase))
                line = line.Substring(10).Trim();
            else if (line.StartsWith("#"))
                continue;
            string[] cols = line.Split('\t');
            if (cols.Length >= 7)
            {
                sawNetscape = true;
                string dom = cols[0].Trim().ToLowerInvariant();
                if (!dom.Contains("youtube.com") && !dom.Contains("google.com")) continue;
                string nm = cols[5].Trim();
                string val = cols[6].Trim();
                if (nm.Length > 0 && val.Length > 0 && (dom.Contains("youtube.com") || !jar.ContainsKey(nm)))
                    jar[nm] = val;
            }
        }
        if (!sawNetscape)
        {
            string txt = content.Trim();
            if (txt.StartsWith("[") || txt.StartsWith("{"))
            {
                try
                {
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    js.MaxJsonLength = 16 * 1024 * 1024;
                    object parsed = js.DeserializeObject(txt);
                    object[] arr = parsed as object[];
                    if (arr == null)
                    {
                        Dictionary<string, object> obj = parsed as Dictionary<string, object>;
                        if (obj != null && obj.ContainsKey("cookies"))
                            arr = obj["cookies"] as object[];
                    }
                    if (arr != null)
                    {
                        foreach (object item in arr)
                        {
                            Dictionary<string, object> row = item as Dictionary<string, object>;
                            if (row == null) continue;
                            string dom = (row.ContainsKey("domain") && row["domain"] != null ? row["domain"].ToString() : "").Trim().ToLowerInvariant();
                            if (!dom.Contains("youtube.com") && !dom.Contains("google.com")) continue;
                            string nm = (row.ContainsKey("name") && row["name"] != null ? row["name"].ToString() : "").Trim();
                            string val = (row.ContainsKey("value") && row["value"] != null ? row["value"].ToString() : "").Trim();
                            if (nm.Length > 0 && val.Length > 0 && (dom.Contains("youtube.com") || !jar.ContainsKey(nm)))
                                jar[nm] = val;
                        }
                        if (jar.Count > 0) return jar;
                    }
                }
                catch { }
            }
            // Fallback: Chrome DevTools Copy request headers / Copy as cURL / Copy as fetch / raw Cookie string
            string cookieStr = ExtractCookieHeaderText(content);
            foreach (string pair in cookieStr.Split(';'))
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                string nm = pair.Substring(0, eq).Trim();
                string val = pair.Substring(eq + 1).Trim();
                if (nm.Length > 0 && val.Length > 0 && nm.IndexOfAny(new char[] { ' ', '\t', '\r', '\n', ':', '{', '}' }) < 0)
                    jar[nm] = val;
            }
        }
        return jar;
    }

    static Dictionary<string, string> ReadGeckoCookies(string dbPath, out bool locked)
    {
        locked = false;
        Dictionary<string, string> jar = new Dictionary<string, string>(StringComparer.Ordinal);
        string tmp = CopyDbTemp(dbPath, out locked);
        if (tmp == null) return jar;
        IntPtr db = IntPtr.Zero;
        IntPtr stmt = IntPtr.Zero;
        try
        {
            if (sqlite3_open_v2(Encoding.UTF8.GetBytes(tmp + "\0"), out db, 1, IntPtr.Zero) != 0) return jar;
            string sql = "SELECT host, name, value, expiry FROM moz_cookies WHERE host LIKE '%youtube.com' OR host LIKE '%google.com'";
            if (sqlite3_prepare_v2(db, Encoding.UTF8.GetBytes(sql), -1, out stmt, IntPtr.Zero) != 0) return jar;
            long nowSec = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            while (sqlite3_step(stmt) == 100)
            {
                string host = ColStr(stmt, 0).ToLowerInvariant();
                string name = ColStr(stmt, 1);
                string val = ColStr(stmt, 2);
                long exp = sqlite3_column_int64(stmt, 3);
                if (exp > 0 && exp < nowSec) continue;
                if (name.Length > 0 && val.Length > 0 && (host.Contains("youtube.com") || !jar.ContainsKey(name)))
                    jar[name] = val;
            }
        }
        catch { }
        finally
        {
            if (stmt != IntPtr.Zero) try { sqlite3_finalize(stmt); } catch { }
            if (db != IntPtr.Zero) try { sqlite3_close(db); } catch { }
            TryDeleteTempDb(tmp);
        }
        return jar;
    }

    static Dictionary<string, string> ReadChromiumCookies(string dbPath, byte[] masterKey, out bool locked, out bool sawV20)
    {
        locked = false;
        sawV20 = false;
        Dictionary<string, string> jar = new Dictionary<string, string>(StringComparer.Ordinal);
        string tmp = CopyDbTemp(dbPath, out locked);
        if (tmp == null) return jar;
        IntPtr db = IntPtr.Zero;
        IntPtr stmt = IntPtr.Zero;
        try
        {
            if (sqlite3_open_v2(Encoding.UTF8.GetBytes(tmp + "\0"), out db, 1, IntPtr.Zero) != 0) return jar;
            string sql = "SELECT host_key, name, value, encrypted_value, expires_utc FROM cookies WHERE host_key LIKE '%youtube.com' OR host_key LIKE '%google.com'";
            if (sqlite3_prepare_v2(db, Encoding.UTF8.GetBytes(sql), -1, out stmt, IntPtr.Zero) != 0) return jar;
            long nowWinFileTimeUs = (DateTime.UtcNow.ToFileTimeUtc()) / 10;
            while (sqlite3_step(stmt) == 100)
            {
                string host = ColStr(stmt, 0).ToLowerInvariant();
                string name = ColStr(stmt, 1);
                string plain = ColStr(stmt, 2);
                byte[] enc = ColBytes(stmt, 3);
                long exp = sqlite3_column_int64(stmt, 4);
                if (exp > 0 && exp < nowWinFileTimeUs) continue;
                string val = plain;
                if (string.IsNullOrEmpty(val) && enc != null && enc.Length > 0)
                {
                    if (enc.Length >= 3 && enc[0] == (byte)'v' && enc[1] == (byte)'2' && enc[2] == (byte)'0')
                    {
                        sawV20 = true;
                        continue;
                    }
                    val = DecryptChromiumValue(enc, masterKey);
                }
                if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(val) && (host.Contains("youtube.com") || !jar.ContainsKey(name)))
                    jar[name] = val;
            }
        }
        catch { }
        finally
        {
            if (stmt != IntPtr.Zero) try { sqlite3_finalize(stmt); } catch { }
            if (db != IntPtr.Zero) try { sqlite3_close(db); } catch { }
            TryDeleteTempDb(tmp);
        }
        return jar;
    }

    static byte[] ReadChromiumMasterKey(string localStatePath)
    {
        try
        {
            if (!File.Exists(localStatePath)) return null;
            JavaScriptSerializer js = new JavaScriptSerializer();
            Dictionary<string, object> root = js.DeserializeObject(File.ReadAllText(localStatePath, Encoding.UTF8)) as Dictionary<string, object>;
            if (root == null || !root.ContainsKey("os_crypt")) return null;
            Dictionary<string, object> osc = root["os_crypt"] as Dictionary<string, object>;
            if (osc == null || !osc.ContainsKey("encrypted_key")) return null;
            string b64 = osc["encrypted_key"] as string;
            if (string.IsNullOrEmpty(b64)) return null;
            byte[] raw = Convert.FromBase64String(b64);
            // Strip "DPAPI" 5-byte prefix
            if (raw.Length <= 5 || raw[0] != (byte)'D' || raw[1] != (byte)'P' || raw[2] != (byte)'A' || raw[3] != (byte)'P' || raw[4] != (byte)'I')
                return null;
            byte[] enc = new byte[raw.Length - 5];
            Buffer.BlockCopy(raw, 5, enc, 0, enc.Length);
            return DpapiUnprotect(enc);
        }
        catch { return null; }
    }

    internal static string DecryptChromiumValue(byte[] enc, byte[] masterKey)
    {
        if (enc == null || enc.Length == 0) return "";
        if (enc.Length > 3 + 12 + 16 && masterKey != null && enc[0] == (byte)'v' && enc[1] == (byte)'1' && (enc[2] == (byte)'0' || enc[2] == (byte)'1'))
        {
            byte[] nonce = new byte[12];
            byte[] tag = new byte[16];
            int cipherLen = enc.Length - 3 - 12 - 16;
            byte[] cipher = new byte[cipherLen];
            Buffer.BlockCopy(enc, 3, nonce, 0, 12);
            Buffer.BlockCopy(enc, 15, cipher, 0, cipherLen);
            Buffer.BlockCopy(enc, enc.Length - 16, tag, 0, 16);
            byte[] plain = AesGcmDecrypt(masterKey, nonce, cipher, tag);
            return plain != null ? Encoding.UTF8.GetString(plain) : "";
        }
        byte[] leg = DpapiUnprotect(enc);
        return leg != null ? Encoding.UTF8.GetString(leg) : "";
    }

    static byte[] DpapiUnprotect(byte[] data)
    {
        if (data == null || data.Length == 0) return null;
        DATA_BLOB inBlob = new DATA_BLOB();
        DATA_BLOB outBlob = new DATA_BLOB();
        inBlob.cbData = data.Length;
        inBlob.pbData = Marshal.AllocHGlobal(data.Length);
        try
        {
            Marshal.Copy(data, 0, inBlob.pbData, data.Length);
            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out outBlob))
                return null;
            byte[] res = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, res, 0, outBlob.cbData);
            return res;
        }
        catch { return null; }
        finally
        {
            if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }

    internal static byte[] AesGcmDecrypt(byte[] key, byte[] nonce, byte[] cipher, byte[] tag)
    {
        if (key == null || nonce == null || cipher == null || tag == null) return null;
        IntPtr hAlg = IntPtr.Zero;
        IntPtr hKey = IntPtr.Zero;
        GCHandle hNonce = new GCHandle();
        GCHandle hTag = new GCHandle();
        try
        {
            if (BCryptOpenAlgorithmProvider(out hAlg, "AES", null, 0) != 0) return null;
            byte[] gcmMode = Encoding.Unicode.GetBytes("ChainingModeGCM\0");
            if (BCryptSetProperty(hAlg, "ChainingMode", gcmMode, gcmMode.Length, 0) != 0) return null;

            byte[] lenBuf = new byte[4];
            int cbRes;
            int objLen = 512;
            if (BCryptGetProperty(hAlg, "ObjectLength", lenBuf, 4, out cbRes, 0) == 0 && cbRes == 4)
                objLen = BitConverter.ToInt32(lenBuf, 0);
            byte[] keyObj = new byte[Math.Max(64, objLen)];
            if (BCryptGenerateSymmetricKey(hAlg, out hKey, keyObj, keyObj.Length, key, key.Length, 0) != 0) return null;

            hNonce = GCHandle.Alloc(nonce, GCHandleType.Pinned);
            hTag = GCHandle.Alloc(tag, GCHandleType.Pinned);
            BCRYPT_AUTHENTICATED_CIPHER_MODE_INFO auth = new BCRYPT_AUTHENTICATED_CIPHER_MODE_INFO
            {
                cbSize = Marshal.SizeOf(typeof(BCRYPT_AUTHENTICATED_CIPHER_MODE_INFO)),
                dwInfoVersion = 1,
                pbNonce = hNonce.AddrOfPinnedObject(),
                cbNonce = nonce.Length,
                pbTag = hTag.AddrOfPinnedObject(),
                cbTag = tag.Length
            };
            byte[] plain = new byte[cipher.Length];
            int ptLen = 0;
            if (BCryptDecrypt(hKey, cipher, cipher.Length, ref auth, null, 0, plain, plain.Length, out ptLen, 0) != 0)
                return null;
            if (ptLen != plain.Length) Array.Resize(ref plain, ptLen);
            return plain;
        }
        catch { return null; }
        finally
        {
            if (hNonce.IsAllocated) hNonce.Free();
            if (hTag.IsAllocated) hTag.Free();
            if (hKey != IntPtr.Zero) BCryptDestroyKey(hKey);
            if (hAlg != IntPtr.Zero) BCryptCloseAlgorithmProvider(hAlg, 0);
        }
    }

    static string CopyDbTemp(string dbPath, out bool locked)
    {
        locked = false;
        string tmp = Path.Combine(Path.GetTempPath(), "metro_ck_" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (FileStream src = new FileStream(dbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (FileStream dst = File.Create(tmp))
                src.CopyTo(dst);
            try
            {
                if (File.Exists(dbPath + "-wal"))
                {
                    using (FileStream srcW = new FileStream(dbPath + "-wal", FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (FileStream dstW = File.Create(tmp + "-wal"))
                        srcW.CopyTo(dstW);
                }
            }
            catch { }
            return tmp;
        }
        catch (IOException)
        {
            locked = true;
            TryDeleteTempDb(tmp);
            return null;
        }
        catch
        {
            TryDeleteTempDb(tmp);
            return null;
        }
    }

    static void TryDeleteTempDb(string tmp)
    {
        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        try { if (File.Exists(tmp + "-wal")) File.Delete(tmp + "-wal"); } catch { }
        try { if (File.Exists(tmp + "-shm")) File.Delete(tmp + "-shm"); } catch { }
    }

    static string ColStr(IntPtr stmt, int col)
    {
        IntPtr p = sqlite3_column_text(stmt, col);
        if (p == IntPtr.Zero) return "";
        int n = sqlite3_column_bytes(stmt, col);
        if (n <= 0) return "";
        byte[] b = new byte[n];
        Marshal.Copy(p, b, 0, n);
        return Encoding.UTF8.GetString(b);
    }

    static byte[] ColBytes(IntPtr stmt, int col)
    {
        IntPtr p = sqlite3_column_blob(stmt, col);
        int n = sqlite3_column_bytes(stmt, col);
        if (p == IntPtr.Zero || n <= 0) return null;
        byte[] b = new byte[n];
        Marshal.Copy(p, b, 0, n);
        return b;
    }

    static string[] SafeGetDirs(string path)
    {
        try { return Directory.GetDirectories(path); } catch { return new string[0]; }
    }

    static string FirstOf(Dictionary<string, string> d, params string[] keys)
    {
        foreach (string k in keys)
        {
            string v;
            if (d.TryGetValue(k, out v) && !string.IsNullOrEmpty(v)) return v;
        }
        return "";
    }

    static string BuildCookieHeader(Dictionary<string, string> jar)
    {
        StringBuilder sb = new StringBuilder();
        foreach (KeyValuePair<string, string> kv in jar)
        {
            if (sb.Length > 0) sb.Append("; ");
            sb.Append(kv.Key).Append('=').Append(kv.Value);
        }
        return sb.ToString();
    }

    static void WalkJson(object node, Action<string, Dictionary<string, object>> visit)
    {
        Dictionary<string, object> d = node as Dictionary<string, object>;
        if (d != null)
        {
            foreach (KeyValuePair<string, object> kv in d)
            {
                Dictionary<string, object> ch = kv.Value as Dictionary<string, object>;
                if (ch != null) visit(kv.Key, ch);
                WalkJson(kv.Value, visit);
            }
            return;
        }
        IEnumerable list = node as IEnumerable;
        if (list != null && !(node is string))
            foreach (object o in list) WalkJson(o, visit);
    }

    static string JsonText(Dictionary<string, object> d, string key)
    {
        object o;
        if (d == null || !d.TryGetValue(key, out o)) return null;
        Dictionary<string, object> obj = o as Dictionary<string, object>;
        if (obj == null) return o as string;
        object st;
        if (obj.TryGetValue("simpleText", out st) && st is string) return (string)st;
        object runsObj;
        if (obj.TryGetValue("runs", out runsObj) && runsObj is IEnumerable)
        {
            StringBuilder sb = new StringBuilder();
            foreach (object r in (IEnumerable)runsObj)
            {
                Dictionary<string, object> rd = r as Dictionary<string, object>;
                object txt;
                if (rd != null && rd.TryGetValue("text", out txt) && txt is string) sb.Append((string)txt);
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }
        return null;
    }

    static string JsonThumbUrl(Dictionary<string, object> d, string key)
    {
        object o;
        if (d == null || !d.TryGetValue(key, out o)) return null;
        Dictionary<string, object> obj = o as Dictionary<string, object>;
        if (obj == null) return null;
        object thumbsObj;
        if (!obj.TryGetValue("thumbnails", out thumbsObj) || !(thumbsObj is IEnumerable)) return null;
        string best = null;
        foreach (object t in (IEnumerable)thumbsObj)
        {
            Dictionary<string, object> td = t as Dictionary<string, object>;
            object uo;
            if (td != null && td.TryGetValue("url", out uo) && uo is string && ((string)uo).Length > 0)
                best = (string)uo;
        }
        if (string.IsNullOrEmpty(best)) return null;
        if (best.StartsWith("//")) best = "https:" + best;
        best = best.Replace("=s88-", "=s176-").Replace("=s48-", "=s176-");
        return best;
    }
}
