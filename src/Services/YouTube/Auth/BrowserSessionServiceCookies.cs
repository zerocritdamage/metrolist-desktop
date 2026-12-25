using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

static partial class BrowserSessionService
{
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
