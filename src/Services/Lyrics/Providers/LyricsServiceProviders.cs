using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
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
    static void LrclibLookup(string artist, string title, Track t, JavaScriptSerializer js, out string synced, out string plain)
    {
        synced = null;
        plain = null;
        if (artist.Length > 0 && t.Dur > 0)
        {
            try
            {
                string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(title) +
                             "&artist_name=" + Uri.EscapeDataString(artist) +
                             "&duration=" + t.Dur;
                Dictionary<string, object> d = js.DeserializeObject(Get(url)) as Dictionary<string, object>;
                synced = Util.DictStr(d, "syncedLyrics");
                plain = Util.DictStr(d, "plainLyrics");
                if (!string.IsNullOrEmpty(synced)) return;
            }
            catch { }
        }
        try
        {
            string q = (artist + " " + title).Trim();
            IEnumerable arr = js.DeserializeObject(Get("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(q))) as IEnumerable;
            double best = double.MinValue;
            if (arr != null)
                foreach (object o in arr)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    string s = Util.DictStr(d, "syncedLyrics"), p = Util.DictStr(d, "plainLyrics");
                    if (string.IsNullOrEmpty(s) && string.IsNullOrEmpty(p)) continue;
                    double dur = 0;
                    object od;
                    if (d.TryGetValue("duration", out od)) double.TryParse(Convert.ToString(od, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out dur);
                    double durDiff = t.Dur > 0 && dur > 0 ? Math.Abs(dur - t.Dur) : 0;
                    if (durDiff > 8) continue;
                    double tSim = Sim(Util.DictStr(d, "trackName"), title);
                    double aSim = artist.Length > 0 ? Sim(Util.DictStr(d, "artistName"), artist) : 1.0;
                    if (tSim < 0.50 || (artist.Length > 0 && aSim < 0.35 && tSim < 0.85)) continue;
                    double score = tSim * 2 + aSim - durDiff * 0.05 + (string.IsNullOrEmpty(s) ? 0 : 0.4);
                    if (score > best) { best = score; synced = s; plain = p; }
                }
        }
        catch { }
    }

    class KugouHashHit { public string Hash; public double Score; }

    // KuGou: song hash search (mobileservice) -> lyric search/download, with direct keyword search fallback
    static string FetchKugou(string artist, string title, int dur, JavaScriptSerializer js)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(title)) return null;

            // 1. Official Metrolist flow: search song catalog for matching hash + duration (title - artist, then title)
            List<string> songQueries = new List<string>();
            songQueries.Add(artist.Length > 0 ? title + " - " + artist : title);
            if (artist.Length > 0) songQueries.Add(title);

            List<KugouHashHit> hashHits = new List<KugouHashHit>();
            HashSet<string> seenHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int qi = 0; qi < songQueries.Count && hashHits.Count == 0; qi++)
            {
                string kw = songQueries[qi];
                bool titleOnly = artist.Length > 0 && qi > 0;
                try
                {
                    string sUrl = "https://mobileservice.kugou.com/api/v3/search/song?version=9108&plat=0&pagesize=8&showtype=0&keyword=" + Uri.EscapeDataString(kw);
                    Dictionary<string, object> sd = js.DeserializeObject(Get(sUrl, null, 5000)) as Dictionary<string, object>;
                    Dictionary<string, object> data = sd != null && sd.ContainsKey("data") ? sd["data"] as Dictionary<string, object> : null;
                    IEnumerable infos = data != null && data.ContainsKey("info") ? data["info"] as IEnumerable : null;
                    if (infos == null) continue;
                    foreach (object o in infos)
                    {
                        Dictionary<string, object> s = o as Dictionary<string, object>;
                        if (s == null) continue;
                        string hash = Util.DictStr(s, "hash");
                        if (string.IsNullOrEmpty(hash) || !seenHashes.Add(hash)) continue;
                        double songDur = 0;
                        if (s.ContainsKey("duration")) double.TryParse(Convert.ToString(s["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out songDur);
                        double diff = dur > 0 && songDur > 0 ? Math.Abs(songDur - dur) : 0;
                        if (dur > 0 && songDur > 0 && diff > 8) continue;
                        double tSim = Sim(Util.DictStr(s, "songname"), title);
                        double aSim = artist.Length > 0 ? Sim(Util.DictStr(s, "singername"), artist) : 1.0;
                        double minTitle = titleOnly ? 0.75 : (dur > 0 && songDur > 0 ? 0.50 : 0.80);
                        if (tSim < minTitle) continue;
                        if (dur <= 0 || songDur <= 0)
                        {
                            if (artist.Length > 0 && aSim < 0.50 && tSim < 0.95) continue;
                        }
                        else if (artist.Length > 0 && aSim < 0.35 && tSim < 0.80) continue;
                        hashHits.Add(new KugouHashHit { Hash = hash, Score = tSim * 2 + aSim - diff * 0.05 });
                    }
                }
                catch { }
            }

            hashHits.Sort(delegate(KugouHashHit a, KugouHashHit b) { return b.Score.CompareTo(a.Score); });
            for (int i = 0; i < hashHits.Count && i < 2; i++)
            {
                try
                {
                    string hUrl = "https://lyrics.kugou.com/search?ver=1&man=yes&client=pc&hash=" + Uri.EscapeDataString(hashHits[i].Hash);
                    Dictionary<string, object> d = js.DeserializeObject(Get(hUrl, null, 5000)) as Dictionary<string, object>;
                    IEnumerable cands = d != null && d.ContainsKey("candidates") ? d["candidates"] as IEnumerable : null;
                    string lrc = KugouPickAndDownload(cands, artist, title, dur, true, js);
                    if (!string.IsNullOrEmpty(lrc)) return lrc;
                }
                catch { }
            }

            // 2. Fallback: direct keyword search on lyrics.kugou.com
            string dKw = artist.Length > 0 ? title + " - " + artist : title;
            string url = "https://lyrics.kugou.com/search?ver=1&man=yes&client=pc&hash=&keyword=" + Uri.EscapeDataString(dKw) + "&duration=" + (dur > 0 ? dur * 1000 : 0);
            Dictionary<string, object> kd = js.DeserializeObject(Get(url, null, 5000)) as Dictionary<string, object>;
            IEnumerable kCands = kd != null && kd.ContainsKey("candidates") ? kd["candidates"] as IEnumerable : null;
            return KugouPickAndDownload(kCands, artist, title, dur, false, js);
        }
        catch { return null; }
    }

    static string KugouPickAndDownload(IEnumerable cands, string artist, string title, int dur, bool byHash, JavaScriptSerializer js)
    {
        if (cands == null) return null;
        string id = null, key = null;
        double bestScore = double.MinValue;
        foreach (object o in cands)
        {
            Dictionary<string, object> c = o as Dictionary<string, object>;
            if (c == null) continue;
            string cid = c.ContainsKey("id") ? Convert.ToString(c["id"], CultureInfo.InvariantCulture) : null;
            string ckey = Util.DictStr(c, "accesskey");
            if (string.IsNullOrEmpty(cid) || string.IsNullOrEmpty(ckey)) continue;
            double ms = 0;
            if (c.ContainsKey("duration")) double.TryParse(Convert.ToString(c["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
            double diff = dur > 0 && ms > 0 ? Math.Abs(ms / 1000.0 - dur) : 0;
            if (dur > 0 && ms > 0 && diff > 8) continue;
            string cSinger = Util.DictStr(c, "singer");
            if (string.IsNullOrEmpty(cSinger)) cSinger = Util.DictStr(c, "singername");
            double tSim = Sim(Util.DictStr(c, "song"), title);
            double aSim = artist.Length > 0 ? Sim(cSinger, artist) : 1.0;
            if (!byHash && (tSim < 0.50 || (artist.Length > 0 && aSim < 0.35 && tSim < 0.80))) continue;
            double candScore = 0;
            if (c.ContainsKey("score")) double.TryParse(Convert.ToString(c["score"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out candScore);
            double sc = tSim * 2 + aSim - diff * 0.05 + candScore * 0.002;
            if (sc > bestScore) { bestScore = sc; id = cid; key = ckey; }
        }
        if (id == null || key == null) return null;
        string raw = DownloadKugouRaw(id, key, js);
        return raw != null && (Stamp.IsMatch(raw) || YrcLineStamp.IsMatch(raw)) ? raw : null;
    }

    static readonly byte[] KrcXorKey = new byte[] { 64, 71, 97, 119, 94, 50, 116, 71, 81, 54, 49, 45, 206, 210, 110, 105 };

    static string DecodeKrc(byte[] raw)
    {
        if (raw == null || raw.Length <= 6 ||
            raw[0] != (byte)'k' || raw[1] != (byte)'r' || raw[2] != (byte)'c' || raw[3] != (byte)'1')
            return null;
        try
        {
            int len = raw.Length - 4;
            byte[] dec = new byte[len];
            for (int i = 0; i < len; i++)
                dec[i] = (byte)(raw[i + 4] ^ KrcXorKey[i & 15]);
            int hdrSkip = (dec.Length > 2 && dec[0] == 0x78) ? 2 : 0;
            using (MemoryStream msIn = new MemoryStream(dec, hdrSkip, dec.Length - hdrSkip))
            using (DeflateStream ds = new DeflateStream(msIn, CompressionMode.Decompress))
            using (MemoryStream msOut = new MemoryStream())
            {
                ds.CopyTo(msOut);
                return Encoding.UTF8.GetString(msOut.ToArray()).TrimStart('\ufeff');
            }
        }
        catch { return null; }
    }

    static string StripKugouMetaNoise(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        StringBuilder sb = new StringBuilder(text.Length);
        foreach (string raw in text.Replace("\r", "").Split('\n'))
        {
            string tr = raw.Trim();
            if (tr.StartsWith("[kana:", StringComparison.OrdinalIgnoreCase) ||
                tr.StartsWith("[language:", StringComparison.OrdinalIgnoreCase))
                continue;
            sb.Append(raw).Append('\n');
        }
        return sb.ToString();
    }

    static string DownloadKugouRaw(string id, string key, JavaScriptSerializer js)
    {
        try
        {
            Dictionary<string, object> krcDl = js.DeserializeObject(Get(
                "https://lyrics.kugou.com/download?ver=1&client=pc&fmt=krc&charset=utf8&id=" + id + "&accesskey=" + Uri.EscapeDataString(key), null, 5000)) as Dictionary<string, object>;
            string kb64 = Util.DictStr(krcDl, "content");
            if (!string.IsNullOrEmpty(kb64))
            {
                string krc = StripKugouMetaNoise(DecodeKrc(Convert.FromBase64String(kb64)));
                if (!string.IsNullOrEmpty(krc) && (YrcLineStamp.IsMatch(krc) || Stamp.IsMatch(krc)))
                    return krc;
            }
        }
        catch { }
        Dictionary<string, object> dl = js.DeserializeObject(Get(
            "https://lyrics.kugou.com/download?ver=1&client=pc&fmt=lrc&charset=utf8&id=" + id + "&accesskey=" + Uri.EscapeDataString(key), null, 5000)) as Dictionary<string, object>;
        string b64 = Util.DictStr(dl, "content");
        if (string.IsNullOrEmpty(b64)) return null;
        return StripKugouMetaNoise(Encoding.UTF8.GetString(Convert.FromBase64String(b64)).TrimStart('\ufeff'));
    }

    static readonly Regex NeCredit = new Regex(@"^\s*\[[^\]]+\]\s*(作词|作曲|编曲|作詞|編曲|制作人|混音|母带|录音|监制|和声|吉他|贝斯|鼓|弦乐|Lyrics|Composer|Arranger|Producer)\s*[:：]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    static string FetchNetease(string artist, string title, int dur, JavaScriptSerializer js)
    {
        try
        {
            string q = (artist + " " + title).Trim();
            if (q.Length == 0) return null;
            Dictionary<string, object> d = js.DeserializeObject(Get(
                "https://music.163.com/api/search/get/web?csrf_token=&type=1&offset=0&limit=6&s=" + Uri.EscapeDataString(q), "https://music.163.com/")) as Dictionary<string, object>;
            Dictionary<string, object> res = d != null && d.ContainsKey("result") ? d["result"] as Dictionary<string, object> : null;
            IEnumerable songs = res != null && res.ContainsKey("songs") ? res["songs"] as IEnumerable : null;
            if (songs == null) return null;
            string bestId = null;
            double bestScore = double.MinValue;
            foreach (object o in songs)
            {
                Dictionary<string, object> sd = o as Dictionary<string, object>;
                if (sd == null || !sd.ContainsKey("id")) continue;
                double ms = 0;
                if (sd.ContainsKey("duration")) double.TryParse(Convert.ToString(sd["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
                double diff = dur > 0 && ms > 0 ? Math.Abs(ms / 1000.0 - dur) : 0;
                if (dur > 0 && ms > 0 && diff > 6) continue;
                string candName = Util.DictStr(sd, "name");
                string candArtist = "";
                IEnumerable cArtists = sd.ContainsKey("artists") ? sd["artists"] as IEnumerable : null;
                if (cArtists != null)
                {
                    foreach (object ao in cArtists)
                    {
                        Dictionary<string, object> ad = ao as Dictionary<string, object>;
                        string an = ad != null ? Util.DictStr(ad, "name") : "";
                        if (!string.IsNullOrEmpty(an)) candArtist = candArtist.Length == 0 ? an : candArtist + ", " + an;
                    }
                }
                double tSim = Sim(candName, title);
                double aSim = artist.Length > 0 ? Sim(candArtist, artist) : 1.0;
                if (tSim < 0.50 || (artist.Length > 0 && aSim < 0.35 && tSim < 0.85)) continue;
                double sc = tSim * 2 + aSim - diff * 0.05;
                if (sc > bestScore) { bestScore = sc; bestId = Convert.ToString(sd["id"], CultureInfo.InvariantCulture); }
            }
            if (bestId == null) return null;
            string cleaned = DownloadNeteaseRaw(bestId, js);
            return !string.IsNullOrEmpty(cleaned) && Stamp.IsMatch(cleaned) ? cleaned : null;
        }
        catch { return null; }
    }

    static string DownloadNeteaseRaw(string songId, JavaScriptSerializer js)
    {
        try
        {
            Dictionary<string, object> ld = js.DeserializeObject(Get(
                "https://music.163.com/api/song/lyric?lv=1&kv=1&tv=-1&id=" + songId, "https://music.163.com/")) as Dictionary<string, object>;
            Dictionary<string, object> lrc = ld != null && ld.ContainsKey("lrc") ? ld["lrc"] as Dictionary<string, object> : null;
            string text = Util.DictStr(lrc, "lyric");
            if (string.IsNullOrEmpty(text)) return null;
            StringBuilder sb = new StringBuilder();
            foreach (string line in text.Replace("\r", "").Split('\n'))
            {
                if (NeCredit.IsMatch(line)) continue;
                sb.Append(line).Append('\n');
            }
            string res = sb.ToString();
            return string.IsNullOrWhiteSpace(res) ? null : res;
        }
        catch { return null; }
    }

    static string ExtractPlainFromTtml(string ttml)
    {
        if (string.IsNullOrWhiteSpace(ttml)) return null;
        try
        {
            StringBuilder sb = new StringBuilder();
            foreach (Match m in Regex.Matches(ttml, @"<p\b[^>]*>(.*?)</p>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                string line = Regex.Replace(m.Groups[1].Value, @"<[^>]+>", "");
                line = WebUtility.HtmlDecode(line).Replace("\r", " ").Replace("\n", " ");
                line = Regex.Replace(line, @"\s{2,}", " ").Trim();
                if (line.Length > 0) sb.Append(line).Append('\n');
            }
            string res = sb.ToString().Trim();
            return res.Length > 0 ? res : null;
        }
        catch { return null; }
    }

    static readonly string[] LrcredModifiers = new string[]
    {
        "slowed", "reverb", "remix", "mixed", "dj mix", "mashup", "cover", "tribute",
        "karaoke", "instrumental", "acoustic", "sped up", "speed up", "live", "edit",
        "version", "bpm", "guitar", "piano", "lofi", "lo-fi", "nightcore", "club mix",
        "extended mix", "radio edit"
    };

    static void FetchLrcred(Track t, string artist, string title, JavaScriptSerializer js, out string synced, out string plain)
    {
        synced = null;
        plain = null;
        try
        {
            string q = ((title ?? "") + " " + (artist ?? "")).Trim();
            if (q.Length == 0) return;
            string body = Get("https://lrc.red/api/v1?q=" + Uri.EscapeDataString(q), null, 6000);
            Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
            IEnumerable results = root != null && root.ContainsKey("results") ? root["results"] as IEnumerable : null;
            if (results == null) return;

            string targetTitleLow = (title ?? "").ToLowerInvariant();
            string targetAlbumLow = (t != null && !string.IsNullOrEmpty(t.Album)) ? t.Album.ToLowerInvariant() : "";
            string bestUrl = null;
            string bestTiming = null;
            double bestScore = double.NegativeInfinity;

            foreach (object o in results)
            {
                Dictionary<string, object> item = o as Dictionary<string, object>;
                if (item == null) continue;
                string lrcUrl = Util.DictStr(item, "lyricsUrl");
                if (string.IsNullOrEmpty(lrcUrl)) continue;
                string candTitle = Util.DictStr(item, "track_name") ?? "";
                string candArtist = Util.DictStr(item, "artist_name") ?? "";
                string candAlbum = Util.DictStr(item, "album_name") ?? "";
                string timingType = (Util.DictStr(item, "timing_type") ?? "").ToLowerInvariant();

                double dur = 0;
                object od;
                if (item.TryGetValue("duration", out od))
                    double.TryParse(Convert.ToString(od, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out dur);
                double durDiff = (t != null && t.Dur > 0 && dur > 0) ? Math.Abs(dur - t.Dur) : 0;
                if (t != null && t.Dur > 0 && dur > 0 && durDiff > 4.0) continue;

                double tSim = Sim(candTitle, title);
                double aSim = !string.IsNullOrEmpty(artist) ? Sim(candArtist, artist) : 1.0;
                if (tSim < 0.50 || (!string.IsNullOrEmpty(artist) && aSim < 0.35 && tSim < 0.85)) continue;

                double score = tSim * 50.0 + aSim * 30.0;
                if (!string.IsNullOrEmpty(targetAlbumLow) && !string.IsNullOrEmpty(candAlbum))
                    score += Sim(candAlbum, targetAlbumLow) * 20.0;
                if (t != null && t.Dur > 0 && dur > 0)
                {
                    if (durDiff <= 1.0) score += 20.0;
                    else if (durDiff <= 2.0) score += 15.0;
                    else score -= durDiff * 3.0;
                }
                if (timingType == "word") score += 15.0;
                else if (timingType == "line") score += 8.0;
                else score -= 5.0;

                string candLow = candTitle.ToLowerInvariant() + " " + candAlbum.ToLowerInvariant();
                foreach (string kw in LrcredModifiers)
                {
                    if (candLow.Contains(kw) && !targetTitleLow.Contains(kw) && !targetAlbumLow.Contains(kw))
                        score -= 30.0;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestUrl = lrcUrl;
                    bestTiming = timingType;
                }
            }

            if (bestUrl == null || bestScore <= 15.0) return;
            DownloadLrcredPayload(bestUrl, bestTiming, out synced, out plain);
        }
        catch { }
    }

    static void DownloadLrcredPayload(string lrcUrl, string timingType, out string synced, out string plain)
    {
        synced = null;
        plain = null;
        try
        {
            if (string.IsNullOrEmpty(lrcUrl)) return;
            if (lrcUrl.StartsWith("/")) lrcUrl = "https://lrc.red" + lrcUrl;
            string payload = Get(lrcUrl, null, 6000);
            if (string.IsNullOrWhiteSpace(payload)) return;

            if (lrcUrl.EndsWith(".lrc", StringComparison.OrdinalIgnoreCase) || (!payload.TrimStart().StartsWith("<") && Stamp.IsMatch(payload)))
            {
                if (Stamp.IsMatch(payload)) synced = payload;
                else plain = payload.Trim();
                return;
            }

            string lrc = TtmlToLrc(payload);
            if (!string.IsNullOrEmpty(lrc)) synced = lrc;
            else if (timingType == "none" || string.IsNullOrEmpty(lrc))
                plain = ExtractPlainFromTtml(payload);
        }
        catch { }
    }

    static void FetchUnison(Track t, List<Variant> vars, JavaScriptSerializer js, out string synced, out string plain)
    {
        synced = null;
        plain = null;
        List<string> urls = new List<string>();
        string vid = t != null ? t.VideoId : null;
        if (!string.IsNullOrEmpty(vid))
            urls.Add("https://unison.boidu.dev/lyrics?v=" + Uri.EscapeDataString(vid));

        int added = 0;
        foreach (Variant v in vars)
        {
            if (added >= 2) break;
            if (string.IsNullOrEmpty(v.Title)) continue;
            StringBuilder sb = new StringBuilder("https://unison.boidu.dev/lyrics?song=");
            sb.Append(Uri.EscapeDataString(v.Title));
            if (!string.IsNullOrEmpty(v.Artist)) sb.Append("&artist=").Append(Uri.EscapeDataString(v.Artist));
            if (t != null && !string.IsNullOrEmpty(t.Album)) sb.Append("&album=").Append(Uri.EscapeDataString(t.Album.Trim()));
            if (t != null && t.Dur > 0) sb.Append("&duration=").Append(t.Dur);
            urls.Add(sb.ToString());
            added++;
        }

        foreach (string url in urls)
        {
            try
            {
                string body = Get(url, null, 5500);
                Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
                if (root == null) continue;
                object okObj;
                if (root.TryGetValue("success", out okObj) && okObj is bool && !(bool)okObj) continue;
                Dictionary<string, object> data = root.ContainsKey("data") ? root["data"] as Dictionary<string, object> : null;
                if (data == null) continue;
                string rawLyrics = Util.DictStr(data, "lyrics");
                if (string.IsNullOrWhiteSpace(rawLyrics)) continue;
                string fmt = (Util.DictStr(data, "format") ?? "").ToLowerInvariant();
                if (fmt == "ttml" || (fmt == "" && rawLyrics.TrimStart().StartsWith("<")))
                {
                    string lrc = TtmlToLrc(rawLyrics);
                    if (!string.IsNullOrEmpty(lrc)) { synced = lrc; return; }
                    if (string.IsNullOrEmpty(plain)) plain = ExtractPlainFromTtml(rawLyrics);
                }
                else if (fmt == "lrc" || Stamp.IsMatch(rawLyrics))
                {
                    if (Stamp.IsMatch(rawLyrics)) { synced = rawLyrics; return; }
                    if (string.IsNullOrEmpty(plain)) plain = rawLyrics.Trim();
                }
                else if (string.IsNullOrEmpty(plain))
                {
                    plain = rawLyrics.Trim();
                }
            }
            catch { }
        }
    }
}
