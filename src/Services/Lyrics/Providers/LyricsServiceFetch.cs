using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

static partial class LyricsService
{
    static LyricsResult FetchOnline(Track t)
    {
        JavaScriptSerializer js = Util.NewJson();
        List<Variant> vars = Variants(t);
        if (vars.Count > 6) vars.RemoveRange(6, vars.Count - 6);
        string plain = null;
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();     // never starve downstream providers

        if (Source == 0)
        {
            List<Variant> blVars = new List<Variant>();
            if (!string.IsNullOrWhiteSpace(t.Title))
                blVars.Add(new Variant { Artist = (t.Artist ?? "").Trim(), Title = t.Title.Trim() });
            foreach (Variant v in vars)
            {
                if (!blVars.Exists(x => string.Equals(x.Artist, v.Artist, StringComparison.OrdinalIgnoreCase) &&
                                        string.Equals(x.Title, v.Title, StringComparison.OrdinalIgnoreCase)))
                    blVars.Add(v);
            }

            List<SyncedProviderWorker> tier1 = new List<SyncedProviderWorker>();
            List<SyncedProviderWorker> tier2 = new List<SyncedProviderWorker>();
            List<string> order = ProviderOrder.Count > 0 ? ProviderOrder : new List<string>(DefaultProviderOrder);
            for (int pi = 0; pi < order.Count; pi++)
            {
                SyncedProviderWorker w = BuildProviderWorker(order[pi], t, vars, blVars);
                if (w == null) continue;
                if (tier1.Count < 6) tier1.Add(w);
                else tier2.Add(w);
            }

            LyricsResult r1 = RunProviderRace(tier1, 7500, true, ref plain);
            if (r1 != null) { SaveSyncedCache(t, r1); return r1; }

            if (Allow(9) && t != null && !string.IsNullOrEmpty(t.VideoId))
            {
                tier2.Add(delegate(JavaScriptSerializer wjs, ref string lp)
                {
                    string ytPlain = null;
                    string ytLrc = FetchYouTubeMusicLyrics(t, wjs, out ytPlain);
                    if (!string.IsNullOrEmpty(ytLrc)) { LyricsResult r = Synced(t, ytLrc, "YouTube Music"); if (r != null) return r; }
                    if (string.IsNullOrEmpty(lp) && !string.IsNullOrEmpty(ytPlain)) lp = ytPlain;
                    return null;
                });
            }

            LyricsResult r2 = RunProviderRace(tier2, 7500, false, ref plain);
            if (r2 != null) { SaveSyncedCache(t, r2); return r2; }
        }
        else
        {
            int phaseBudget = 22000;
            int totalBudget = 25000;

            if (Allow(2))
            {
                long ps = clock.ElapsedMilliseconds;
                List<Variant> blVars = new List<Variant>();
                if (!string.IsNullOrWhiteSpace(t.Title))
                    blVars.Add(new Variant { Artist = (t.Artist ?? "").Trim(), Title = t.Title.Trim() });
                foreach (Variant v in vars)
                {
                    if (!blVars.Exists(x => string.Equals(x.Artist, v.Artist, StringComparison.OrdinalIgnoreCase) &&
                                            string.Equals(x.Title, v.Title, StringComparison.OrdinalIgnoreCase)))
                        blVars.Add(v);
                }
                foreach (Variant v in blVars)
                {
                    if (clock.ElapsedMilliseconds > totalBudget || clock.ElapsedMilliseconds - ps > phaseBudget) break;
                    if (string.IsNullOrEmpty(v.Artist)) continue;
                    string ttml = FetchBetterLyrics(t, v.Artist, v.Title, js);
                    if (string.IsNullOrEmpty(ttml)) continue;
                    string lrc = TtmlToLrc(ttml);
                    if (!string.IsNullOrEmpty(lrc))
                    {
                        LyricsResult br = Synced(t, lrc, "BetterLyrics");
                        if (br != null) return br;
                    }
                    if (string.IsNullOrEmpty(plain))
                    {
                        string pt = ExtractPlainFromTtml(ttml);
                        if (!string.IsNullOrEmpty(pt)) plain = pt;
                    }
                }
            }
            if (Allow(5) && clock.ElapsedMilliseconds <= totalBudget)
            {
                long ps = clock.ElapsedMilliseconds;
                foreach (Variant v in vars)
                {
                    if (clock.ElapsedMilliseconds > totalBudget || clock.ElapsedMilliseconds - ps > phaseBudget) break;
                    string lrSynced = null, lrPlain = null;
                    FetchLrcred(t, v.Artist, v.Title, js, out lrSynced, out lrPlain);
                    if (!string.IsNullOrEmpty(lrSynced)) { LyricsResult r = Synced(t, lrSynced, "lrc.red"); if (r != null) return r; }
                    if (string.IsNullOrEmpty(plain) && !string.IsNullOrEmpty(lrPlain)) plain = lrPlain;
                }
            }
            if (Allow(6) && clock.ElapsedMilliseconds <= totalBudget)
            {
                string uSynced = null, uPlain = null;
                FetchUnison(t, vars, js, out uSynced, out uPlain);
                if (!string.IsNullOrEmpty(uSynced)) { LyricsResult r = Synced(t, uSynced, "Unison"); if (r != null) return r; }
                if (string.IsNullOrEmpty(plain) && !string.IsNullOrEmpty(uPlain)) plain = uPlain;
            }
            if (Allow(1) && clock.ElapsedMilliseconds <= totalBudget)
            {
                long ps = clock.ElapsedMilliseconds;
                foreach (Variant v in vars)
                {
                    if (clock.ElapsedMilliseconds > totalBudget || clock.ElapsedMilliseconds - ps > phaseBudget) break;
                    string s = null, p = null;
                    LrclibLookup(v.Artist, v.Title, t, js, out s, out p);
                    if (!string.IsNullOrEmpty(s)) return Synced(t, s, "LrcLib");
                    if (plain == null && !string.IsNullOrEmpty(p)) plain = p;
                }
            }
            if (Allow(4) && clock.ElapsedMilliseconds <= totalBudget)
            {
                long ps = clock.ElapsedMilliseconds;
                foreach (Variant v in vars)
                {
                    if (clock.ElapsedMilliseconds > totalBudget || clock.ElapsedMilliseconds - ps > phaseBudget) break;
                    string kg = FetchKugou(v.Artist, v.Title, t.Dur, js);
                    if (!string.IsNullOrEmpty(kg)) { LyricsResult r = Synced(t, kg, "KuGou"); if (r != null) return r; }
                }
            }
            if (Allow(7) && clock.ElapsedMilliseconds <= totalBudget)
            {
                string pxSynced = null, pxPlain = null;
                FetchPaxsenix(t, vars, js, out pxSynced, out pxPlain);
                if (!string.IsNullOrEmpty(pxSynced)) { LyricsResult r = Synced(t, pxSynced, "Paxsenix"); if (r != null) return r; }
                if (string.IsNullOrEmpty(plain) && !string.IsNullOrEmpty(pxPlain)) plain = pxPlain;
            }
            if (Allow(3) && clock.ElapsedMilliseconds <= totalBudget)
            {
                long ps = clock.ElapsedMilliseconds;
                foreach (Variant v in vars)
                {
                    if (clock.ElapsedMilliseconds > totalBudget || clock.ElapsedMilliseconds - ps > phaseBudget) break;
                    string ne = FetchNetease(v.Artist, v.Title, t.Dur, js);
                    if (!string.IsNullOrEmpty(ne)) { LyricsResult r = Synced(t, ne, "NetEase"); if (r != null) return r; }
                }
            }
        }

        // pass 1B: cover / unlabeled cover title-only fuzzy matching across searchable providers
        LyricsResult coverRes = TryCoverFallback(t, js, clock, ref plain);
        if (coverRes != null) return coverRes;

        // pass 2: plain text is fine when nothing is synced
        if (string.IsNullOrEmpty(plain))
            foreach (Variant v in vars)
            {
                if (v.Artist.Length == 0) continue;
                try
                {
                    Dictionary<string, object> d = js.DeserializeObject(
                        Get("https://api.lyrics.ovh/v1/" + Uri.EscapeDataString(v.Artist) + "/" + Uri.EscapeDataString(v.Title))) as Dictionary<string, object>;
                    string txt = Util.DictStr(d, "lyrics");
                    if (!string.IsNullOrEmpty(txt)) { plain = txt; break; }
                }
                catch { }
            }
        if (!string.IsNullOrEmpty(plain))
        {
            try { File.WriteAllText(PlainCacheFile(t), plain, Encoding.UTF8); } catch { }
            return ParsePlain(plain);
        }
        return null;
    }

    static List<string> BuildCoverQueryTitles(Track t)
    {
        List<string> res = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (t == null || string.IsNullOrWhiteSpace(t.Title)) return res;

        string raw = t.Title;
        string artist = CleanArtist(t.Artist);
        Action<string> tryAdd = delegate(string q)
        {
            string s = (q ?? "").Trim(' ', '-', '–', '—', '|', '/');
            if (s.Length == 0 || res.Count >= 4) return;
            if (!HasEnoughTitleContent(s)) return;
            if (seen.Add(s)) res.Add(s);
        };

        tryAdd(CleanSearchTitle(raw, t.Artist));
        string core = CleanCoreTitle(raw);
        tryAdd(core);
        string front = Tail.Replace(core, "").Trim();
        if (front.Length > 0) tryAdd(front);

        Match qm = Quoted.Match(core);
        if (qm.Success) tryAdd(qm.Groups[1].Value);

        MatchCollection bm = BilingualParenRegex.Matches(core);
        if (bm.Count > 0)
        {
            string mainOnly = BilingualParenRegex.Replace(core, " ").Trim();
            tryAdd(Regex.Replace(mainOnly, @"\s{2,}", " "));
            for (int bi = 0; bi < bm.Count; bi++)
            {
                string alt = bm[bi].Groups[1].Value.Trim();
                if (!CoverHintRegex.IsMatch(alt) && !DisqualifyingVariantRegex.IsMatch(alt))
                    tryAdd(alt);
            }
        }

        string[] parts = Regex.Split(core, @"\s+[-–—/｜|]\s+");
        if (parts.Length == 2)
        {
            for (int pi = 0; pi < 2; pi++)
            {
                string pt = parts[pi].Trim();
                if (artist.Length == 0 || Sim(pt, artist) < 0.70)
                    tryAdd(pt);
            }
        }
        return res;
    }

    static bool AcceptsCoverMatch(string rawTitle, string qTitle, string candTitle, int trackDur, double candDur, out double sim, out double durDiff)
    {
        sim = 0.0;
        durDiff = (trackDur > 0 && candDur > 0) ? Math.Abs(candDur - trackDur) : 0.0;
        if (string.IsNullOrWhiteSpace(candTitle) || IsDisqualifiedVariant(rawTitle, candTitle)) return false;

        sim = Math.Max(FuzzyTitleSim(qTitle, candTitle), FuzzyTitleSim(CleanCoreTitle(rawTitle), candTitle));
        if (trackDur > 0 && candDur > 0)
        {
            if (durDiff > 25.0 || (durDiff > 15.0 && sim < 0.92)) return false;
        }
        double minSim = (trackDur > 0 && candDur > 0 && durDiff <= 8.0) ? 0.78 : 0.82;
        return sim >= minSim;
    }

    static LyricsResult TryCoverFallback(Track t, JavaScriptSerializer js, System.Diagnostics.Stopwatch clock, ref string plain)
    {
        if (t == null) return null;
        List<string> titles = BuildCoverQueryTitles(t);
        if (titles.Count == 0) return null;

        long ps = clock.ElapsedMilliseconds;
        const int coverBudget = 8000;
        string rawTitle = t.Title ?? "";
        int dur = t.Dur;
        string bestSynced = null;
        double bestSyncedScore = double.NegativeInfinity;
        string bestPlain = null;
        double bestPlainScore = double.NegativeInfinity;

        if (Allow(1))
        {
            for (int ti = 0; ti < titles.Count && clock.ElapsedMilliseconds - ps <= coverBudget; ti++)
            {
                string qt = titles[ti];
                try
                {
                    IEnumerable arr = js.DeserializeObject(Get("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(qt), null, 5500)) as IEnumerable;
                    if (arr == null) continue;
                    foreach (object o in arr)
                    {
                        Dictionary<string, object> d = o as Dictionary<string, object>;
                        if (d == null) continue;
                        string s = Util.DictStr(d, "syncedLyrics"), p = Util.DictStr(d, "plainLyrics");
                        if (string.IsNullOrEmpty(s) && string.IsNullOrEmpty(p)) continue;
                        double cd = 0;
                        object od;
                        if (d.TryGetValue("duration", out od))
                            double.TryParse(Convert.ToString(od, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out cd);
                        double sim, dd;
                        if (!AcceptsCoverMatch(rawTitle, qt, Util.DictStr(d, "trackName"), dur, cd, out sim, out dd)) continue;
                        double baseSc = sim * 100.0 - dd * 1.2;
                        if (!string.IsNullOrEmpty(s) && Stamp.IsMatch(s))
                        {
                            double sc = baseSc + 20.0;
                            if (sc > bestSyncedScore) { bestSyncedScore = sc; bestSynced = s; }
                        }
                        else if (!string.IsNullOrEmpty(p) && baseSc > bestPlainScore)
                        {
                            bestPlainScore = baseSc;
                            bestPlain = p;
                        }
                    }
                    if (bestSynced != null && bestSyncedScore >= 106.0)
                    {
                        LyricsResult r = Synced(t, bestSynced);
                        if (r != null) return r;
                    }
                }
                catch { }
            }
        }

        if (Allow(5) && clock.ElapsedMilliseconds - ps <= coverBudget)
        {
            for (int ti = 0; ti < titles.Count && ti < 2 && clock.ElapsedMilliseconds - ps <= coverBudget; ti++)
            {
                string qt = titles[ti];
                try
                {
                    string body = Get("https://lrc.red/api/v1?q=" + Uri.EscapeDataString(qt), null, 5500);
                    Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
                    IEnumerable results = root != null && root.ContainsKey("results") ? root["results"] as IEnumerable : null;
                    if (results == null) continue;

                    string topUrl = null, topTiming = null;
                    double topItemScore = double.NegativeInfinity;
                    foreach (object o in results)
                    {
                        Dictionary<string, object> item = o as Dictionary<string, object>;
                        if (item == null) continue;
                        string lrcUrl = Util.DictStr(item, "lyricsUrl");
                        if (string.IsNullOrEmpty(lrcUrl)) continue;
                        double cd = 0;
                        object od;
                        if (item.TryGetValue("duration", out od))
                            double.TryParse(Convert.ToString(od, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out cd);
                        double sim, dd;
                        if (!AcceptsCoverMatch(rawTitle, qt, Util.DictStr(item, "track_name"), dur, cd, out sim, out dd)) continue;
                        string tt = (Util.DictStr(item, "timing_type") ?? "").ToLowerInvariant();
                        double sc = sim * 100.0 - dd * 1.2 + (tt == "word" ? 6.0 : (tt == "line" ? 3.0 : 0.0));
                        if (sc > topItemScore) { topItemScore = sc; topUrl = lrcUrl; topTiming = tt; }
                    }
                    if (topUrl != null)
                    {
                        string ls, lp;
                        DownloadLrcredPayload(topUrl, topTiming, out ls, out lp);
                        if (!string.IsNullOrEmpty(ls) && Stamp.IsMatch(ls))
                        {
                            double sc = topItemScore + 20.0;
                            if (sc > bestSyncedScore) { bestSyncedScore = sc; bestSynced = ls; }
                        }
                        else if (!string.IsNullOrEmpty(lp) && topItemScore > bestPlainScore)
                        {
                            bestPlainScore = topItemScore;
                            bestPlain = lp;
                        }
                        if (bestSynced != null && bestSyncedScore >= 106.0)
                        {
                            LyricsResult r = Synced(t, bestSynced);
                            if (r != null) return r;
                        }
                    }
                }
                catch { }
            }
        }

        if (Allow(4) && clock.ElapsedMilliseconds - ps <= coverBudget)
        {
            for (int ti = 0; ti < titles.Count && ti < 2 && clock.ElapsedMilliseconds - ps <= coverBudget; ti++)
            {
                string qt = titles[ti];
                try
                {
                    string sUrl = "https://mobileservice.kugou.com/api/v3/search/song?version=9108&plat=0&pagesize=8&showtype=0&keyword=" + Uri.EscapeDataString(qt);
                    Dictionary<string, object> sd = js.DeserializeObject(Get(sUrl, null, 4500)) as Dictionary<string, object>;
                    Dictionary<string, object> data = sd != null && sd.ContainsKey("data") ? sd["data"] as Dictionary<string, object> : null;
                    IEnumerable infos = data != null && data.ContainsKey("info") ? data["info"] as IEnumerable : null;
                    if (infos == null) continue;

                    string topHash = null;
                    double topSc = double.NegativeInfinity;
                    foreach (object o in infos)
                    {
                        Dictionary<string, object> s = o as Dictionary<string, object>;
                        if (s == null) continue;
                        string hash = Util.DictStr(s, "hash");
                        if (string.IsNullOrEmpty(hash)) continue;
                        double cd = 0;
                        if (s.ContainsKey("duration"))
                            double.TryParse(Convert.ToString(s["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out cd);
                        double sim, dd;
                        if (!AcceptsCoverMatch(rawTitle, qt, Util.DictStr(s, "songname"), dur, cd, out sim, out dd)) continue;
                        double sc = sim * 100.0 - dd * 1.2;
                        if (sc > topSc) { topSc = sc; topHash = hash; }
                    }
                    if (topHash != null)
                    {
                        string hUrl = "https://lyrics.kugou.com/search?ver=1&man=yes&client=pc&hash=" + Uri.EscapeDataString(topHash);
                        Dictionary<string, object> kd = js.DeserializeObject(Get(hUrl, null, 4500)) as Dictionary<string, object>;
                        IEnumerable cands = kd != null && kd.ContainsKey("candidates") ? kd["candidates"] as IEnumerable : null;
                        if (cands != null)
                        {
                            string cid = null, ckey = null;
                            double bestC = double.NegativeInfinity;
                            foreach (object co in cands)
                            {
                                Dictionary<string, object> c = co as Dictionary<string, object>;
                                if (c == null) continue;
                                string tid = c.ContainsKey("id") ? Convert.ToString(c["id"], CultureInfo.InvariantCulture) : null;
                                string tkey = Util.DictStr(c, "accesskey");
                                if (string.IsNullOrEmpty(tid) || string.IsNullOrEmpty(tkey)) continue;
                                double ms = 0;
                                if (c.ContainsKey("duration"))
                                    double.TryParse(Convert.ToString(c["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
                                double dd = (dur > 0 && ms > 0) ? Math.Abs(ms / 1000.0 - dur) : 0.0;
                                if (dur > 0 && ms > 0 && dd > 25.0) continue;
                                double cs = 0;
                                if (c.ContainsKey("score"))
                                    double.TryParse(Convert.ToString(c["score"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out cs);
                                double sc2 = cs - dd * 2.0;
                                if (sc2 > bestC) { bestC = sc2; cid = tid; ckey = tkey; }
                            }
                            if (cid != null)
                            {
                                string rawLrc = DownloadKugouRaw(cid, ckey, js);
                                if (!string.IsNullOrEmpty(rawLrc) && (Stamp.IsMatch(rawLrc) || YrcLineStamp.IsMatch(rawLrc)))
                                {
                                    double sc = topSc + 20.0;
                                    if (sc > bestSyncedScore) { bestSyncedScore = sc; bestSynced = rawLrc; }
                                    if (bestSyncedScore >= 106.0)
                                    {
                                        LyricsResult r = Synced(t, bestSynced);
                                        if (r != null) return r;
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
        }

        if (Allow(3) && clock.ElapsedMilliseconds - ps <= coverBudget)
        {
            for (int ti = 0; ti < titles.Count && ti < 2 && clock.ElapsedMilliseconds - ps <= coverBudget; ti++)
            {
                string qt = titles[ti];
                try
                {
                    Dictionary<string, object> d = js.DeserializeObject(Get(
                        "https://music.163.com/api/search/get/web?csrf_token=&type=1&offset=0&limit=8&s=" + Uri.EscapeDataString(qt),
                        "https://music.163.com/", 5500)) as Dictionary<string, object>;
                    Dictionary<string, object> resObj = d != null && d.ContainsKey("result") ? d["result"] as Dictionary<string, object> : null;
                    IEnumerable songs = resObj != null && resObj.ContainsKey("songs") ? resObj["songs"] as IEnumerable : null;
                    if (songs == null) continue;

                    string topId = null;
                    double topSc = double.NegativeInfinity;
                    foreach (object o in songs)
                    {
                        Dictionary<string, object> sd = o as Dictionary<string, object>;
                        if (sd == null || !sd.ContainsKey("id")) continue;
                        double ms = 0;
                        if (sd.ContainsKey("duration"))
                            double.TryParse(Convert.ToString(sd["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
                        double sim, dd;
                        if (!AcceptsCoverMatch(rawTitle, qt, Util.DictStr(sd, "name"), dur, ms / 1000.0, out sim, out dd)) continue;
                        double sc = sim * 100.0 - dd * 1.2;
                        if (sc > topSc) { topSc = sc; topId = Convert.ToString(sd["id"], CultureInfo.InvariantCulture); }
                    }
                    if (topId != null)
                    {
                        string rawLrc = DownloadNeteaseRaw(topId, js);
                        if (!string.IsNullOrEmpty(rawLrc) && Stamp.IsMatch(rawLrc))
                        {
                            double sc = topSc + 20.0;
                            if (sc > bestSyncedScore) { bestSyncedScore = sc; bestSynced = rawLrc; }
                            if (bestSyncedScore >= 106.0)
                            {
                                LyricsResult r = Synced(t, bestSynced);
                                if (r != null) return r;
                            }
                        }
                    }
                }
                catch { }
            }
        }

        if (!string.IsNullOrEmpty(bestSynced))
        {
            LyricsResult r = Synced(t, bestSynced);
            if (r != null) return r;
        }
        if (string.IsNullOrEmpty(plain) && !string.IsNullOrEmpty(bestPlain))
            plain = bestPlain;
        return null;
    }
}
