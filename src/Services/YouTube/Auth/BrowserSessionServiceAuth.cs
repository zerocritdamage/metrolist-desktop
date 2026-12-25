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
using System.Threading;
using System.Web.Script.Serialization;

static partial class BrowserSessionService
{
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
            JavaScriptSerializer js = Util.NewJson();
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
}
