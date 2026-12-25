using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// ===============================================================
//  YouTube Session Manager
//  - Manages explicit sign-in sessions and saved accounts.
//  - Verifies session live via YouTube Music account_menu + SAPISIDHASH.
//  - When no account is signed in, Metrolist uses the local Taste profile.
// ===============================================================
static partial class BrowserSessionService
{
    public static volatile bool DetectionComplete = false;
    public static volatile bool IsAuthenticated = false;
    public static volatile bool SignInInProgress = false;
    public static string SourceBrowser = "";
    public static string AccountName = "";
    public static string AccountHandle = "";
    public static string AccountEmail = "";
    public static string AccountPhotoUrl = "";
    public static string StatusNote = "Not signed in";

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

    public static string SavedCookiesPath()
    {
        string d = Util.AppDataDir();
        try { Directory.CreateDirectory(d); } catch { }
        return Path.Combine(d, "cookies.txt");
    }

    public static string SavedProfilesDir()
    {
        string d = Path.Combine(Util.AppDataDir(), "profiles");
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
                if (File.Exists(sc)) raw = SecurityHelpers.ReadProtectedTextFile(sc);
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
            SecurityHelpers.WriteProtectedTextFile(path, sb.ToString());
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
                    bool wasProtected = SecurityHelpers.IsFileProtected(files[i]);
                    string content = SecurityHelpers.ReadProtectedTextFile(files[i]);
                    if (!string.IsNullOrEmpty(content) && !wasProtected)
                        try { SecurityHelpers.WriteProtectedTextFile(files[i], content); } catch { }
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
            string rawText = SecurityHelpers.ReadProtectedTextFile(path);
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
            DetectionComplete = true;
            try { SecurityHelpers.WriteProtectedTextFile(SavedCookiesPath(), rawText); } catch { }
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

    public static bool HasSavedSessionFile()
    {
        try { return File.Exists(SavedCookiesPath()); }
        catch { return false; }
    }

    public static void RestoreSavedSessionAsync(Action onDone)
    {
        if (_detecting) return;
        _detecting = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { RestoreSavedSessionNow(); }
            catch { }
            finally { _detecting = false; DetectionComplete = true; }
            if (onDone != null) onDone();
        });
    }

    public static void RestoreSavedSessionNow()
    {
        string savedPath = SavedCookiesPath();
        if (File.Exists(savedPath))
        {
            try
            {
                bool wasProtected = SecurityHelpers.IsFileProtected(savedPath);
                string rawText = SecurityHelpers.ReadProtectedTextFile(savedPath);
                Dictionary<string, string> jar = ParseCookieFileText(rawText);
                string au, ds, pid, vd;
                ParseCookieMetadata(rawText, out au, out ds, out pid, out vd);
                if (TryActivateJar("Saved session", jar, au, ds, pid, vd))
                {
                    if (!wasProtected && !string.IsNullOrEmpty(rawText))
                        try { SecurityHelpers.WriteProtectedTextFile(savedPath, rawText); } catch { }
                    lock (_lk) { _activeRawCookies = rawText; }
                    SaveCurrentProfile();
                    return;
                }
            }
            catch { }
        }

        ClearSession("Not signed in \u2014 using local taste");
        DetectionComplete = true;
    }

    public static void StartIsolatedFallbackSignIn(Action<bool, string> onDone, bool switchAccount = false)
    {
        int myGen = Interlocked.Increment(ref _signInGen);
        RunIsolatedBrowserSignIn(onDone, myGen, switchAccount);
    }

    static void ClearIsolatedWebAuthDir()
    {
        string webAuthDir = Path.Combine(Util.AppDataDir(), "WebAuth");
        try
        {
            if (Directory.Exists(webAuthDir))
                Directory.Delete(webAuthDir, true);
        }
        catch { }
    }

    public static void SignOut()
    {
        try { string p = SavedCookiesPath(); if (File.Exists(p)) File.Delete(p); } catch { }
        ClearIsolatedWebAuthDir();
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
}
