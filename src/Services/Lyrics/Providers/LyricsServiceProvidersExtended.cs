using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

static partial class LyricsService
{
    static string SearchAppleMusicId(Track t, List<Variant> vars, JavaScriptSerializer js)
    {
        string token = PlaylistUrlImporter.GetAppleMusicToken();
        if (string.IsNullOrEmpty(token)) return null;
        string title = vars.Count > 0 ? vars[0].Title : (t != null ? t.Title : "");
        string artist = vars.Count > 0 ? vars[0].Artist : (t != null ? t.Artist : "");
        string q = ((title ?? "") + " " + (artist ?? "")).Trim();
        if (q.Length == 0) return null;

        try
        {
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(
                "https://amp-api.music.apple.com/v1/catalog/us/search?term=" + Uri.EscapeDataString(q) +
                "&types=songs&limit=10&l=en-US&platform=web&format[resources]=map");
            rq.Headers["Authorization"] = "Bearer " + token;
            rq.Headers["Origin"] = "https://music.apple.com";
            rq.Referer = "https://music.apple.com/";
            rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:95.0) Gecko/20100101 Firefox/95.0";
            rq.Accept = "application/json";
            rq.Timeout = 5000;
            rq.ReadWriteTimeout = 5000;
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            string body;
            using (HttpWebResponse rs = (HttpWebResponse)rq.GetResponse())
            using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                body = sr.ReadToEnd();

            Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
            Dictionary<string, object> resObj = root != null && root.ContainsKey("resources") ? root["resources"] as Dictionary<string, object> : null;
            Dictionary<string, object> songsMap = resObj != null && resObj.ContainsKey("songs") ? resObj["songs"] as Dictionary<string, object> : null;
            if (songsMap == null) return null;

            string bestId = null;
            double bestScore = double.NegativeInfinity;
            foreach (KeyValuePair<string, object> kv in songsMap)
            {
                Dictionary<string, object> item = kv.Value as Dictionary<string, object>;
                Dictionary<string, object> attr = item != null && item.ContainsKey("attributes") ? item["attributes"] as Dictionary<string, object> : null;
                if (attr == null) continue;
                string candName = Util.DictStr(attr, "name") ?? "";
                string candArtist = Util.DictStr(attr, "artistName") ?? "";
                double ms = 0;
                object dm;
                if (attr.TryGetValue("durationInMillis", out dm))
                    double.TryParse(Convert.ToString(dm, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
                double diff = (t != null && t.Dur > 0 && ms > 0) ? Math.Abs(ms / 1000.0 - t.Dur) : 0;
                if (t != null && t.Dur > 0 && ms > 0 && diff > 8.0) continue;

                double tSim = Sim(candName, title);
                double aSim = !string.IsNullOrEmpty(artist) ? Sim(candArtist, artist) : 1.0;
                if (tSim < 0.50 || (!string.IsNullOrEmpty(artist) && aSim < 0.35 && tSim < 0.85)) continue;
                double sc = tSim * 80.0 + aSim * 50.0 - diff * 5.0;
                if (sc > bestScore) { bestScore = sc; bestId = kv.Key; }
            }
            return bestId;
        }
        catch (WebException wex)
        {
            HttpWebResponse hr = wex.Response as HttpWebResponse;
            if (hr != null && hr.StatusCode == HttpStatusCode.Unauthorized)
                PlaylistUrlImporter.InvalidateAppleMusicToken();
            return null;
        }
        catch { return null; }
    }

    static void FetchPaxsenix(Track t, List<Variant> vars, JavaScriptSerializer js, out string synced, out string plain)
    {
        synced = null;
        plain = null;
        try
        {
            string appleId = SearchAppleMusicId(t, vars, js);
            if (string.IsNullOrEmpty(appleId)) return;
            string body = Get("https://lyrics.paxsenix.org/apple-music/lyrics?id=" + Uri.EscapeDataString(appleId), null, 4500);
            Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
            if (root == null) return;

            string ttml = Util.DictStr(root, "ttmlContent");
            if (!string.IsNullOrWhiteSpace(ttml))
            {
                string lrc = TtmlToLrc(ttml);
                if (!string.IsNullOrEmpty(lrc)) { synced = lrc; return; }
                plain = ExtractPlainFromTtml(ttml);
            }

            string elrc = Util.DictStr(root, "elrcMultiPerson");
            if (string.IsNullOrWhiteSpace(elrc)) elrc = Util.DictStr(root, "elrc");
            if (!string.IsNullOrWhiteSpace(elrc) && Stamp.IsMatch(elrc)) { synced = elrc; return; }

            IEnumerable contentArr = root.ContainsKey("content") ? root["content"] as IEnumerable : null;
            if (contentArr != null)
            {
                StringBuilder lrcSb = new StringBuilder();
                StringBuilder plSb = new StringBuilder();
                string lType = Util.DictStr(root, "type") ?? "";
                foreach (object lo in contentArr)
                {
                    Dictionary<string, object> ld = lo as Dictionary<string, object>;
                    if (ld == null) continue;
                    IEnumerable toks = ld.ContainsKey("text") ? ld["text"] as IEnumerable : null;
                    if (toks == null) continue;
                    List<Dictionary<string, object>> tokDicts = new List<Dictionary<string, object>>();
                    StringBuilder lineText = new StringBuilder();
                    foreach (object to in toks)
                    {
                        Dictionary<string, object> td = to as Dictionary<string, object>;
                        if (td == null) continue;
                        string wt = Util.DictStr(td, "text");
                        if (!string.IsNullOrEmpty(wt))
                        {
                            tokDicts.Add(td);
                            if (lineText.Length > 0) lineText.Append(' ');
                            lineText.Append(wt);
                        }
                    }
                    string lt = lineText.ToString().Trim();
                    if (lt.Length == 0) continue;
                    plSb.Append(lt).Append('\n');
                    object tsObj;
                    long tsMs = 0;
                    if (ld.TryGetValue("timestamp", out tsObj))
                        long.TryParse(Convert.ToString(tsObj, CultureInfo.InvariantCulture), out tsMs);
                    bool isSyllable = string.Equals(lType, "Syllable", StringComparison.OrdinalIgnoreCase);
                    bool hasTokenTs = false;
                    for (int k = 0; k < tokDicts.Count; k++)
                        if (tokDicts[k].ContainsKey("timestamp")) { hasTokenTs = true; break; }
                    if (isSyllable || tsMs > 0 || hasTokenTs)
                    {
                        AppendLrcLine(lrcSb, tsMs / 1000.0, lt);
                        if (hasTokenTs && tokDicts.Count > 0)
                        {
                            StringBuilder wb = new StringBuilder();
                            wb.Append('<');
                            for (int k = 0; k < tokDicts.Count; k++)
                            {
                                Dictionary<string, object> td = tokDicts[k];
                                string wTxt = (Util.DictStr(td, "text") ?? "").Replace("|", " ").Replace("<", "").Replace(">", "");
                                if (k < tokDicts.Count - 1 && !wTxt.EndsWith(" ") && !wTxt.EndsWith("-"))
                                    wTxt += " ";
                                long wStartMs = tsMs;
                                object wso;
                                if (td.TryGetValue("timestamp", out wso))
                                    long.TryParse(Convert.ToString(wso, CultureInfo.InvariantCulture), out wStartMs);
                                long wEndMs = 0;
                                object weo;
                                if (td.TryGetValue("endtime", out weo))
                                    long.TryParse(Convert.ToString(weo, CultureInfo.InvariantCulture), out wEndMs);
                                if (wEndMs <= wStartMs && td.TryGetValue("duration", out weo))
                                {
                                    long durMs = 0;
                                    if (long.TryParse(Convert.ToString(weo, CultureInfo.InvariantCulture), out durMs) && durMs > 0)
                                        wEndMs = wStartMs + durMs;
                                }
                                if (wEndMs <= wStartMs && k + 1 < tokDicts.Count)
                                {
                                    object nextSo;
                                    long nextMs = 0;
                                    if (tokDicts[k + 1].TryGetValue("timestamp", out nextSo) &&
                                        long.TryParse(Convert.ToString(nextSo, CultureInfo.InvariantCulture), out nextMs) && nextMs > wStartMs)
                                        wEndMs = nextMs;
                                }
                                if (wEndMs <= wStartMs) wEndMs = wStartMs + 350;
                                if (k > 0) wb.Append('|');
                                wb.Append(wTxt).Append(':')
                                  .Append((wStartMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture))
                                  .Append(':')
                                  .Append((wEndMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture));
                            }
                            wb.Append(">\n");
                            lrcSb.Append(wb.ToString());
                        }
                    }
                }
                if (lrcSb.Length > 0 && Stamp.IsMatch(lrcSb.ToString())) { synced = lrcSb.ToString(); return; }
                if (string.IsNullOrEmpty(plain) && plSb.Length > 0) plain = plSb.ToString().Trim();
            }

            if (string.IsNullOrEmpty(plain))
            {
                string pl = Util.DictStr(root, "plain");
                if (!string.IsNullOrWhiteSpace(pl)) plain = pl.Trim();
            }
        }
        catch { }
    }

    // ---------- SimpMusic Lyrics API (https://api-lyrics.simpmusic.org/v1/{videoId}) ----------
    static readonly Regex SimpNoobRx = new Regex(@"^(?:\[\d{1,2}:\d{2}\.\d{2,3}\])+", RegexOptions.Compiled);

    static string FetchSimpMusic(Track t, JavaScriptSerializer js)
    {
        try
        {
            string videoId = t != null ? t.VideoId : null;
            if (string.IsNullOrWhiteSpace(videoId)) return null;
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }

            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create("https://api-lyrics.simpmusic.org/v1/" + Uri.EscapeDataString(videoId.Trim()));
            rq.Method = "GET";
            rq.Timeout = 7000;
            rq.ReadWriteTimeout = 7000;
            rq.UserAgent = "SimpMusicLyrics/1.0";
            rq.Accept = "application/json";
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            string body;
            using (HttpWebResponse rs = (HttpWebResponse)rq.GetResponse())
            using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                body = sr.ReadToEnd();

            if (string.IsNullOrWhiteSpace(body)) return null;
            Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
            if (root == null || !string.Equals(Util.DictStr(root, "type"), "success", StringComparison.OrdinalIgnoreCase)) return null;

            IEnumerable arr = root.ContainsKey("data") ? root["data"] as IEnumerable : null;
            if (arr == null) return null;

            List<Dictionary<string, object>> all = new List<Dictionary<string, object>>();
            List<Dictionary<string, object>> close = new List<Dictionary<string, object>>();
            int targetDur = t.Dur > 0 ? t.Dur : 0;
            foreach (object o in arr)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                all.Add(d);
                if (targetDur > 0)
                {
                    int dSec = 0;
                    object dsObj;
                    if (d.TryGetValue("durationSeconds", out dsObj))
                        int.TryParse(Convert.ToString(dsObj, CultureInfo.InvariantCulture), out dSec);
                    if (Math.Abs(dSec - targetDur) <= 10) close.Add(d);
                }
            }
            if (all.Count == 0) return null;

            List<Dictionary<string, object>> pool = close.Count > 0 ? close : all;
            if (targetDur > 0)
            {
                pool.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
                {
                    int da = 0, db = 0;
                    object oa, ob;
                    if (a.TryGetValue("durationSeconds", out oa)) int.TryParse(Convert.ToString(oa, CultureInfo.InvariantCulture), out da);
                    if (b.TryGetValue("durationSeconds", out ob)) int.TryParse(Convert.ToString(ob, CultureInfo.InvariantCulture), out db);
                    return Math.Abs(da - targetDur).CompareTo(Math.Abs(db - targetDur));
                });
            }

            for (int pi = 0; pi < pool.Count; pi++)
            {
                Dictionary<string, object> cand = pool[pi];
                string rich = Util.DictStr(cand, "richSyncLyrics");
                string synced = Util.DictStr(cand, "syncedLyrics");
                string raw = (!string.IsNullOrWhiteSpace(rich) && Stamp.IsMatch(rich)) ? rich : synced;
                if (string.IsNullOrWhiteSpace(raw)) continue;

                StringBuilder cleaned = new StringBuilder();
                foreach (string line in raw.Replace("\r", "").Split('\n'))
                {
                    string stripped = SimpNoobRx.Replace(line.Trim(), "").Trim();
                    if (string.Equals(stripped, "Synced by Noob.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (cleaned.Length > 0) cleaned.Append('\n');
                    cleaned.Append(line);
                }
                string res = cleaned.ToString().Trim();
                if (res.Length > 0 && Stamp.IsMatch(res) && !IsJunkAutoCaptionRaw(res))
                    return res;
            }
            return null;
        }
        catch { return null; }
    }

    // ---------- YouTube Music Official Lyrics (next -> MPLYt* browse) ----------
    static string YouTubeMusicPost(string endpoint, bool androidMusic, string extraPropsJson)
    {
        try
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            HttpWebRequest rq = (HttpWebRequest)WebRequest.Create("https://music.youtube.com/youtubei/v1/" + endpoint + "?prettyPrint=false");
            rq.Method = "POST";
            rq.Timeout = 7000;
            rq.ReadWriteTimeout = 7000;
            rq.ContentType = "application/json";
            rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

            string gl = MetrolistBrowse.UserCountryCode();
            string ctx;
            if (androidMusic)
            {
                rq.UserAgent = "com.google.android.apps.youtube.music/8.25.52 (Linux; U; Android 14) gzip";
                rq.Headers.Add("X-Goog-Api-Format-Version", "2");
                ctx = "{\"client\":{\"clientName\":\"ANDROID_MUSIC\",\"clientVersion\":\"8.25.52\",\"androidSdkVersion\":34,\"hl\":\"en\",\"gl\":\"" + gl + "\"}}";
            }
            else
            {
                rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/134.0.0.0 Safari/537.36";
                rq.Headers.Add("X-Origin", "https://music.youtube.com");
                rq.Headers.Add("Origin", "https://music.youtube.com");
                BrowserSessionService.ApplyAuthHeaders(rq, "https://music.youtube.com");
                ctx = "{\"client\":{\"clientName\":\"WEB_REMIX\",\"clientVersion\":\"1.20250310.01.00\",\"hl\":\"en\",\"gl\":\"" + gl + "\"}" + BrowserSessionService.ContextUserField() + "}";
            }

            string body = "{\"context\":" + ctx + (string.IsNullOrEmpty(extraPropsJson) ? "" : "," + extraPropsJson) + "}";
            byte[] data = Encoding.UTF8.GetBytes(body);
            using (Stream s = rq.GetRequestStream()) s.Write(data, 0, data.Length);
            using (HttpWebResponse rs = (HttpWebResponse)rq.GetResponse())
            using (StreamReader sr = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }
        catch { return null; }
    }

    static string FindBrowseIdByPrefix(object node, string prefix)
    {
        if (node == null) return null;
        Dictionary<string, object> d = node as Dictionary<string, object>;
        if (d != null)
        {
            string bId = Util.DictStr(d, "browseId");
            if (!string.IsNullOrEmpty(bId) && bId.StartsWith(prefix, StringComparison.Ordinal))
                return bId;
            foreach (KeyValuePair<string, object> kv in d)
            {
                string hit = FindBrowseIdByPrefix(kv.Value, prefix);
                if (!string.IsNullOrEmpty(hit)) return hit;
            }
            return null;
        }
        IEnumerable arr = node as IEnumerable;
        if (arr != null && !(node is string))
        {
            foreach (object item in arr)
            {
                string hit = FindBrowseIdByPrefix(item, prefix);
                if (!string.IsNullOrEmpty(hit)) return hit;
            }
        }
        return null;
    }

    static void CollectYouTubeTimedLines(object node, List<KeyValuePair<double, string>> outLines)
    {
        if (node == null) return;
        Dictionary<string, object> d = node as Dictionary<string, object>;
        if (d != null)
        {
            object timedArrObj;
            if (d.TryGetValue("timedLyricsData", out timedArrObj) && timedArrObj is IEnumerable && !(timedArrObj is string))
            {
                foreach (object item in (IEnumerable)timedArrObj)
                {
                    Dictionary<string, object> ld = item as Dictionary<string, object>;
                    if (ld == null) continue;
                    string txt = Util.DictStr(ld, "lyricLine");
                    Dictionary<string, object> cue = ld.ContainsKey("cueRange") ? ld["cueRange"] as Dictionary<string, object> : null;
                    if (txt != null && cue != null)
                    {
                        long startMs = 0;
                        object so;
                        if (cue.TryGetValue("startTimeMilliseconds", out so))
                            long.TryParse(Convert.ToString(so, CultureInfo.InvariantCulture), out startMs);
                        outLines.Add(new KeyValuePair<double, string>(startMs / 1000.0, txt));
                    }
                }
                if (outLines.Count > 0) return;
            }

            if (d.ContainsKey("lyricLine") && d.ContainsKey("cueRange"))
            {
                string txt = Util.DictStr(d, "lyricLine");
                Dictionary<string, object> cue = d["cueRange"] as Dictionary<string, object>;
                if (txt != null && cue != null)
                {
                    long startMs = 0;
                    object so;
                    if (cue.TryGetValue("startTimeMilliseconds", out so))
                        long.TryParse(Convert.ToString(so, CultureInfo.InvariantCulture), out startMs);
                    outLines.Add(new KeyValuePair<double, string>(startMs / 1000.0, txt));
                }
            }

            foreach (KeyValuePair<string, object> kv in d)
                CollectYouTubeTimedLines(kv.Value, outLines);
            return;
        }
        IEnumerable arr = node as IEnumerable;
        if (arr != null && !(node is string))
        {
            foreach (object item in arr)
                CollectYouTubeTimedLines(item, outLines);
        }
    }

    static string FindDescriptionRunsText(object node)
    {
        if (node == null) return null;
        Dictionary<string, object> d = node as Dictionary<string, object>;
        if (d != null)
        {
            object shelfObj;
            if (d.TryGetValue("musicDescriptionShelfRenderer", out shelfObj))
            {
                Dictionary<string, object> shelf = shelfObj as Dictionary<string, object>;
                Dictionary<string, object> desc = (shelf != null && shelf.ContainsKey("description")) ? shelf["description"] as Dictionary<string, object> : null;
                IEnumerable runs = (desc != null && desc.ContainsKey("runs")) ? desc["runs"] as IEnumerable : null;
                if (runs != null)
                {
                    StringBuilder sb = new StringBuilder();
                    foreach (object ro in runs)
                    {
                        Dictionary<string, object> rd = ro as Dictionary<string, object>;
                        if (rd != null) sb.Append(Util.DictStr(rd, "text") ?? "");
                    }
                    string s = sb.ToString().Trim();
                    if (s.Length > 0) return s;
                }
            }
            foreach (KeyValuePair<string, object> kv in d)
            {
                string hit = FindDescriptionRunsText(kv.Value);
                if (!string.IsNullOrEmpty(hit)) return hit;
            }
            return null;
        }
        IEnumerable arr = node as IEnumerable;
        if (arr != null && !(node is string))
        {
            foreach (object item in arr)
            {
                string hit = FindDescriptionRunsText(item);
                if (!string.IsNullOrEmpty(hit)) return hit;
            }
        }
        return null;
    }

    static string FetchYouTubeMusicLyrics(Track t, JavaScriptSerializer js, out string plainOut)
    {
        plainOut = null;
        try
        {
            string videoId = t != null ? t.VideoId : null;
            if (string.IsNullOrWhiteSpace(videoId)) return null;

            string nextJson = YouTubeMusicPost("next", false, "\"videoId\":\"" + videoId.Trim().Replace("\"", "") + "\"");
            if (string.IsNullOrWhiteSpace(nextJson)) return null;
            Dictionary<string, object> nextObj = js.DeserializeObject(nextJson) as Dictionary<string, object>;
            if (nextObj == null) return null;

            string browseId = null;
            try
            {
                Dictionary<string, object> contents = nextObj["contents"] as Dictionary<string, object>;
                Dictionary<string, object> sc = contents["singleColumnMusicWatchNextResultsRenderer"] as Dictionary<string, object>;
                Dictionary<string, object> tr = sc["tabbedRenderer"] as Dictionary<string, object>;
                Dictionary<string, object> wn = tr["watchNextTabbedResultsRenderer"] as Dictionary<string, object>;
                IEnumerable tabs = wn["tabs"] as IEnumerable;
                if (tabs != null)
                {
                    foreach (object tabObj in tabs)
                    {
                        Dictionary<string, object> td = tabObj as Dictionary<string, object>;
                        Dictionary<string, object> tabR = (td != null && td.ContainsKey("tabRenderer")) ? td["tabRenderer"] as Dictionary<string, object> : null;
                        if (tabR == null) continue;
                        Dictionary<string, object> ep = tabR.ContainsKey("endpoint") ? tabR["endpoint"] as Dictionary<string, object> : null;
                        Dictionary<string, object> be = (ep != null && ep.ContainsKey("browseEndpoint")) ? ep["browseEndpoint"] as Dictionary<string, object> : null;
                        string bId = Util.DictStr(be, "browseId");
                        if (!string.IsNullOrEmpty(bId) && (bId.StartsWith("MPLYt", StringComparison.Ordinal) || string.Equals(Util.DictStr(tabR, "title"), "Lyrics", StringComparison.OrdinalIgnoreCase)))
                        {
                            browseId = bId;
                            break;
                        }
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(browseId))
                browseId = FindBrowseIdByPrefix(nextObj, "MPLYt");
            if (string.IsNullOrEmpty(browseId)) return null;

            string browseProp = "\"browseId\":\"" + browseId.Replace("\"", "") + "\"";
            string androidJson = YouTubeMusicPost("browse", true, browseProp);
            Dictionary<string, object> androidObj = !string.IsNullOrWhiteSpace(androidJson)
                ? js.DeserializeObject(androidJson) as Dictionary<string, object> : null;

            if (androidObj != null)
            {
                List<KeyValuePair<double, string>> timed = new List<KeyValuePair<double, string>>();
                CollectYouTubeTimedLines(androidObj, timed);
                bool hasTimed = false;
                for (int i = 0; i < timed.Count; i++)
                    if (timed[i].Key > 0.0) { hasTimed = true; break; }

                if (hasTimed && timed.Count >= 2)
                {
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < timed.Count; i++)
                    {
                        string lt = (timed[i].Value ?? "").Trim();
                        if (lt.Length == 0) continue;
                        AppendLrcLine(sb, timed[i].Key, lt);
                    }
                    string lrc = sb.ToString();
                    if (Stamp.IsMatch(lrc)) return lrc;
                }

                plainOut = FindDescriptionRunsText(androidObj);
            }

            if (string.IsNullOrEmpty(plainOut))
            {
                string webJson = YouTubeMusicPost("browse", false, browseProp);
                Dictionary<string, object> webObj = !string.IsNullOrWhiteSpace(webJson)
                    ? js.DeserializeObject(webJson) as Dictionary<string, object> : null;
                if (webObj != null)
                    plainOut = FindDescriptionRunsText(webObj);
            }
        }
        catch { }
        return null;
    }
}
