using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

static class SecurityHelpers
{
    const string DpapiPrefix = "dpapi:v1:";
    static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("MetrolistDesktop.DPAPI.v1");

    static readonly Regex RxAuthHeader = new Regex(
        @"(Authorization:\s*)(?:Bearer|SAPISIDHASH|Basic)\s+[^\r\n]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex RxCookiePair = new Regex(
        @"\b(SAPISID|__Secure-3PAPISID|__Secure-1PAPISID|__Secure-3PSID|__Secure-1PSID|LOGIN_INFO|HSID|SSID|APISID|SID)=[^;\s\r\n&""']+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex RxOpenAiKey = new Regex(
        @"\bsk-(?:or-v1-)?[A-Za-z0-9_-]{12,}\b",
        RegexOptions.Compiled);
    static readonly Regex RxQuerySecret = new Regex(
        @"([?&](?:api_key|key|token|secret|sk|session)=)[^&\s\r\n""']+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly HashSet<string> SensitiveSettingsKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "aiApiKey",
        "lastFmApiKey",
        "lastFmSecret",
        "lastFmSession"
    };

    static string StripBom(string value)
    {
        if (!string.IsNullOrEmpty(value) && value[0] == '\uFEFF')
            return value.Substring(1);
        return value;
    }

    public static bool IsProtected(string value)
    {
        string s = StripBom(value);
        return !string.IsNullOrEmpty(s) && s.StartsWith(DpapiPrefix, StringComparison.Ordinal);
    }

    public static string ProtectString(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        if (IsProtected(plain)) return StripBom(plain);
        byte[] raw = Encoding.UTF8.GetBytes(plain);
        byte[] enc = ProtectedData.Protect(raw, DpapiEntropy, DataProtectionScope.CurrentUser);
        return DpapiPrefix + Convert.ToBase64String(enc);
    }

    public static string UnprotectString(string stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        string s = StripBom(stored);
        if (!s.StartsWith(DpapiPrefix, StringComparison.Ordinal))
            return stored;
        try
        {
            string b64 = s.Substring(DpapiPrefix.Length).Trim();
            byte[] enc = Convert.FromBase64String(b64);
            byte[] raw = ProtectedData.Unprotect(enc, DpapiEntropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(raw);
        }
        catch (CryptographicException)
        {
            return "";
        }
        catch (FormatException)
        {
            return "";
        }
    }

    public static bool IsFileProtected(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
        try
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
            {
                char[] buf = new char[16];
                int n = sr.Read(buf, 0, buf.Length);
                if (n < DpapiPrefix.Length) return false;
                return IsProtected(new string(buf, 0, n));
            }
        }
        catch
        {
            return false;
        }
    }

    public static void WriteProtectedTextFile(string path, string plainText)
    {
        if (string.IsNullOrEmpty(path)) return;
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);
        string protectedPayload = ProtectString(plainText ?? "");
        File.WriteAllText(path, protectedPayload, new UTF8Encoding(false));
    }

    public static string ReadProtectedTextFile(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "";
        string raw = File.ReadAllText(path, Encoding.UTF8);
        return UnprotectString(raw);
    }

    public static bool IsSafeHttpsUrl(string url, params string[] allowedHostSuffixes)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        Uri uri;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (string.IsNullOrEmpty(uri.Host)) return false;
        if (!string.IsNullOrEmpty(uri.UserInfo)) return false;

        if (allowedHostSuffixes != null && allowedHostSuffixes.Length > 0)
        {
            bool matched = false;
            string host = uri.Host;
            for (int i = 0; i < allowedHostSuffixes.Length; i++)
            {
                string suffix = allowedHostSuffixes[i];
                if (string.IsNullOrWhiteSpace(suffix)) continue;
                string s = suffix.Trim().TrimStart('.');
                if (string.Equals(host, s, StringComparison.OrdinalIgnoreCase) ||
                    host.EndsWith("." + s, StringComparison.OrdinalIgnoreCase))
                {
                    matched = true;
                    break;
                }
            }
            if (!matched) return false;
        }
        return true;
    }

    public static bool IsSafeLoopbackWsUrl(string url, int expectedPort)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        Uri uri;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)) return false;
        if (!string.Equals(uri.Scheme, "ws", StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(uri.Host, "127.0.0.1", StringComparison.Ordinal)) return false;
        if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (expectedPort > 0 && uri.Port != expectedPort) return false;
        return true;
    }

    public static bool IsSafeVideoId(string videoId)
    {
        if (string.IsNullOrEmpty(videoId)) return false;
        if (videoId.Length < 1 || videoId.Length > 32) return false;
        for (int i = 0; i < videoId.Length; i++)
        {
            char c = videoId[i];
            bool ok = (c >= 'A' && c <= 'Z') ||
                      (c >= 'a' && c <= 'z') ||
                      (c >= '0' && c <= '9') ||
                      c == '_' || c == '-';
            if (!ok) return false;
        }
        return true;
    }

    public static bool IsValidPeFile(string path, long minBytes)
    {
        if (string.IsNullOrEmpty(path)) return false;
        try
        {
            FileInfo fi = new FileInfo(path);
            long minLen = Math.Max(64L, minBytes);
            if (!fi.Exists || fi.Length < minLen) return false;

            byte[] dos = new byte[64];
            byte[] peSig = new byte[4];
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (fs.Read(dos, 0, dos.Length) != dos.Length) return false;
                if (dos[0] != (byte)'M' || dos[1] != (byte)'Z') return false;
                int peOffset = BitConverter.ToInt32(dos, 0x3C);
                if (peOffset < 0x40 || peOffset > fi.Length - 4) return false;
                fs.Seek(peOffset, SeekOrigin.Begin);
                if (fs.Read(peSig, 0, peSig.Length) != peSig.Length) return false;
            }
            return peSig[0] == (byte)'P' && peSig[1] == (byte)'E' && peSig[2] == 0 && peSig[3] == 0;
        }
        catch
        {
            return false;
        }
    }

    public static string[] StripSensitiveSettingsLines(string[] lines)
    {
        if (lines == null || lines.Length == 0) return new string[0];
        List<string> kept = new List<string>(lines.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line == null) continue;
            int eq = line.IndexOf('=');
            if (eq > 0)
            {
                string key = StripBom(line.Substring(0, eq)).Trim();
                if (SensitiveSettingsKeys.Contains(key))
                    continue;
            }
            kept.Add(line);
        }
        return kept.ToArray();
    }

    public static string RedactSecrets(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string s = RxAuthHeader.Replace(text, "$1[REDACTED]");
        s = RxCookiePair.Replace(s, "$1=[REDACTED]");
        s = RxOpenAiKey.Replace(s, "[REDACTED_KEY]");
        s = RxQuerySecret.Replace(s, "$1[REDACTED]");
        return s;
    }
}
