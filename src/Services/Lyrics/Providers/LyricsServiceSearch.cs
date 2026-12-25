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
    public static string FormatCandidatePreview(string raw, bool synced, int maxLines)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        List<string> lines = new List<string>();
        foreach (string r in raw.Replace("\r", "").Split('\n'))
        {
            string s = r.Trim();
            if (s.Length == 0 || s.StartsWith("[x-ml-", StringComparison.OrdinalIgnoreCase)) continue;
            if (s.StartsWith("{rom}", StringComparison.Ordinal)) continue;
            if (synced)
            {
                if (s.StartsWith("<") && s.EndsWith(">") && s.IndexOf('|') >= 0 && s.IndexOf(':') >= 0) continue;
                if (!Stamp.IsMatch(s) && !YrcLineStamp.IsMatch(s)) continue;
                s = Stamp.Replace(s, "");
                s = YrcLineStamp.Replace(s, "");
                s = YrcWordTag.Replace(s, "");
                s = ElrcWordTag.Replace(s, "");
                s = TagPrefix.Replace(s, "");
                s = Regex.Replace(s, @"\s{2,}", " ").Trim();
                if (s.Length == 0 || s == "\u266A") continue;
            }
            lines.Add(s);
            if (maxLines > 0 && lines.Count >= maxLines) break;
        }
        return string.Join("\n", lines.ToArray());
    }

    static bool HasRealWordSyncTags(string lrc)
    {
        if (string.IsNullOrEmpty(lrc)) return false;
        int wordLines = 0;
        foreach (string r in lrc.Replace("\r", "").Split('\n'))
        {
            string s = r.Trim();
            if (s.Length == 0) continue;
            if (s.StartsWith("<", StringComparison.Ordinal) && s.EndsWith(">", StringComparison.Ordinal) &&
                !s.StartsWith("<rom|", StringComparison.Ordinal) && s.IndexOf('|') >= 0 && PipeWordLineRx.IsMatch(s))
            {
                wordLines++;
            }
            else if (YrcLineStamp.IsMatch(s))
            {
                string body = YrcLineStamp.Replace(s, "");
                if (YrcWordTag.Matches(body).Count >= 2 || ElrcWordTag.Matches(body).Count >= 2)
                    wordLines++;
            }
            else if (Stamp.IsMatch(s))
            {
                string body = Stamp.Replace(s, "");
                if (YrcWordTag.Matches(body).Count >= 2 || ElrcWordTag.Matches(body).Count >= 2)
                    wordLines++;
            }
            if (wordLines >= 2) return true;
        }
        return false;
    }

    static string BuildCandidatePreview(string raw, bool synced)
    {
        string multi = FormatCandidatePreview(raw, synced, 3);
        if (multi.Length == 0) return "";
        string joined = multi.Replace("\n", " / ");
        if (joined.Length > 160) joined = joined.Substring(0, 157).TrimEnd() + "...";
        return joined;
    }

    static List<LyricsCandidate> SnapshotSorted(List<LyricsCandidate> pool)
    {
        List<LyricsCandidate> copy = new List<LyricsCandidate>(pool);
        copy.Sort(delegate(LyricsCandidate a, LyricsCandidate b)
        {
            int sy = b.Synced.CompareTo(a.Synced);
            if (sy != 0) return sy;
            int ws = b.WordSynced.CompareTo(a.WordSynced);
            if (ws != 0) return ws;
            int ms = b.MatchScore.CompareTo(a.MatchScore);
            if (ms != 0) return ms;
            return string.Compare(a.Provider ?? "", b.Provider ?? "", StringComparison.OrdinalIgnoreCase);
        });
        return copy;
    }

    public static void SearchCandidatesAsync(
        string title, string artist, int durSec, bool titleOnly,
        Func<bool> isCancelled, Action<List<LyricsCandidate>, bool> onResults, Track trackHint)
    {
        string qTitle = (title ?? "").Trim();
        string qArtist = titleOnly ? "" : CleanArtist(artist ?? "");
        if (qTitle.Length == 0)
        {
            if (onResults != null) onResults(new List<LyricsCandidate>(), true);
            return;
        }

        Func<bool> cancelled = delegate { return isCancelled != null && isCancelled(); };
        object gate = new object();
        List<LyricsCandidate> pool = new List<LyricsCandidate>();

        Action<string, string, string, string, int, string, string> addCand =
            delegate(string provider, string cTitle, string cArtist, string cAlbum, int cDur, string rawLrc, string rawPlain)
            {
                string lrc = string.IsNullOrWhiteSpace(rawLrc) ? null : rawLrc.Trim();
                string pln = string.IsNullOrWhiteSpace(rawPlain) ? null : rawPlain.Trim();
                if (lrc != null && !Stamp.IsMatch(lrc) && !YrcLineStamp.IsMatch(lrc))
                {
                    if (pln == null) pln = lrc;
                    lrc = null;
                }
                bool isSynced = lrc != null;
                if (!isSynced && pln == null) return;
                if (IsJunkAutoCaptionRaw(isSynced ? lrc : pln)) return;

                string normT = string.IsNullOrWhiteSpace(cTitle) ? qTitle : cTitle.Trim();
                string normA = cArtist != null ? cArtist.Trim() : "";
                double tSim = FuzzyTitleSim(qTitle, normT);
                double aSim = (!titleOnly && qArtist.Length > 0 && normA.Length > 0)
                    ? Sim(qArtist, normA)
                    : (titleOnly ? 0.85 : 0.50);

                double sc = tSim * 62.0 + aSim * 24.0;
                if (durSec > 0 && cDur > 0)
                {
                    double dd = Math.Abs(durSec - cDur);
                    if (dd <= 3.0) sc += 10.0;
                    else if (dd <= 8.0) sc += 5.0;
                    else if (dd <= 15.0) sc -= 3.0;
                    else sc -= Math.Min(25.0, dd - 15.0);
                }
                else
                {
                    sc += 4.0;
                }
                if (isSynced) sc += 6.0;
                if (IsDisqualifiedVariant(qTitle, normT)) sc -= 30.0;

                LyricsCandidate cand = new LyricsCandidate();
                cand.Provider = provider;
                cand.Title = normT;
                cand.Artist = normA;
                cand.Album = cAlbum != null ? cAlbum.Trim() : "";
                cand.RawLrc = lrc;
                cand.RawPlain = pln;
                cand.Preview = BuildCandidatePreview(isSynced ? lrc : pln, isSynced);
                cand.DurationSec = Math.Max(0, cDur);
                cand.Synced = isSynced;
                cand.WordSynced = isSynced && HasRealWordSyncTags(lrc);
                cand.HasProviderRom = isSynced && (lrc.StartsWith("{rom}", StringComparison.Ordinal) ||
                    lrc.IndexOf("\n{rom}", StringComparison.Ordinal) >= 0 ||
                    lrc.IndexOf("<rom|", StringComparison.Ordinal) >= 0);
                cand.MatchScore = (int)Math.Round(Math.Max(0.0, Math.Min(100.0, sc)));

                string kt = NormWords(cand.Title);
                string ka = NormWords(cand.Artist);
                lock (gate)
                {
                    for (int i = 0; i < pool.Count; i++)
                    {
                        LyricsCandidate ex = pool[i];
                        if (string.Equals(ex.Provider, cand.Provider, StringComparison.OrdinalIgnoreCase) &&
                            NormWords(ex.Title) == kt && NormWords(ex.Artist) == ka &&
                            Math.Abs(ex.DurationSec - cand.DurationSec) <= 1 && ex.Synced == cand.Synced &&
                            ex.WordSynced == cand.WordSynced)
                            return;
                    }
                    pool.Add(cand);
                }
            };

        Track searchTrack = new Track
        {
            Title = qTitle,
            Artist = qArtist,
            Dur = durSec,
            Album = trackHint != null ? (trackHint.Album ?? "") : "",
            Src = trackHint != null ? (trackHint.Src ?? "") : ""
        };
        List<Variant> searchVars = new List<Variant>();
        searchVars.Add(new Variant { Artist = qArtist, Title = qTitle });
        foreach (Variant v in Variants(searchTrack))
        {
            if (searchVars.Count >= 6) break;
            if (!searchVars.Exists(x => string.Equals(x.Artist, v.Artist, StringComparison.OrdinalIgnoreCase) &&
                                        string.Equals(x.Title, v.Title, StringComparison.OrdinalIgnoreCase)))
                searchVars.Add(v);
        }

        List<Action<JavaScriptSerializer>> workers = new List<Action<JavaScriptSerializer>>();

        if (IsProviderEnabled(1))
        {
            workers.Add(delegate(JavaScriptSerializer js)
            {
                int totalCount = 0;
                for (int vi = 0; vi < searchVars.Count && vi < 3 && !cancelled() && totalCount < 16; vi++)
                {
                    Variant v = searchVars[vi];
                    string url = (titleOnly || string.IsNullOrEmpty(v.Artist))
                        ? "https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(v.Title)
                        : "https://lrclib.net/api/search?q=" + Uri.EscapeDataString((v.Artist + " " + v.Title).Trim());
                    IEnumerable arr = js.DeserializeObject(Get(url, null, 6000)) as IEnumerable;
                    int count = 0;
                    if (arr != null)
                        foreach (object o in arr)
                        {
                            if (cancelled() || count >= 8) break;
                            Dictionary<string, object> d = o as Dictionary<string, object>;
                            if (d == null) continue;
                            double cd = 0;
                            object od;
                            if (d.TryGetValue("duration", out od))
                                double.TryParse(Convert.ToString(od, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out cd);
                            addCand("LrcLib", Util.DictStr(d, "trackName"), Util.DictStr(d, "artistName"), Util.DictStr(d, "albumName"), (int)Math.Round(cd), Util.DictStr(d, "syncedLyrics"), Util.DictStr(d, "plainLyrics"));
                            count++;
                            totalCount++;
                        }
                }
            });
        }

        if (IsProviderEnabled(5))
        {
            workers.Add(delegate(JavaScriptSerializer js)
            {
                string q = (qTitle + (qArtist.Length > 0 ? " " + qArtist : "")).Trim();
                string body = Get("https://lrc.red/api/v1?q=" + Uri.EscapeDataString(q), null, 6000);
                Dictionary<string, object> root = js.DeserializeObject(body) as Dictionary<string, object>;
                IEnumerable results = root != null && root.ContainsKey("results") ? root["results"] as IEnumerable : null;
                if (results == null) return;

                List<KeyValuePair<double, Dictionary<string, object>>> picked = new List<KeyValuePair<double, Dictionary<string, object>>>();
                foreach (object o in results)
                {
                    Dictionary<string, object> item = o as Dictionary<string, object>;
                    if (item == null || string.IsNullOrEmpty(Util.DictStr(item, "lyricsUrl"))) continue;
                    string ct = Util.DictStr(item, "track_name") ?? "";
                    string ca = Util.DictStr(item, "artist_name") ?? "";
                    double cd = 0;
                    object od;
                    if (item.TryGetValue("duration", out od))
                        double.TryParse(Convert.ToString(od, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out cd);
                    double sc = FuzzyTitleSim(qTitle, ct) * 60.0 + (qArtist.Length > 0 ? Sim(qArtist, ca) * 25.0 : 15.0);
                    if (durSec > 0 && cd > 0) sc -= Math.Abs(durSec - cd);
                    picked.Add(new KeyValuePair<double, Dictionary<string, object>>(sc, item));
                }
                picked.Sort(delegate(KeyValuePair<double, Dictionary<string, object>> a, KeyValuePair<double, Dictionary<string, object>> b) { return b.Key.CompareTo(a.Key); });
                for (int i = 0; i < picked.Count && i < 4 && !cancelled(); i++)
                {
                    Dictionary<string, object> item = picked[i].Value;
                    double cd = 0;
                    object od;
                    if (item.TryGetValue("duration", out od))
                        double.TryParse(Convert.ToString(od, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out cd);
                    string ls, lp;
                    DownloadLrcredPayload(Util.DictStr(item, "lyricsUrl"), (Util.DictStr(item, "timing_type") ?? "").ToLowerInvariant(), out ls, out lp);
                    addCand("lrc.red", Util.DictStr(item, "track_name"), Util.DictStr(item, "artist_name"), Util.DictStr(item, "album_name"), (int)Math.Round(cd), ls, lp);
                }
            });
        }

        if (IsProviderEnabled(4))
        {
            workers.Add(delegate(JavaScriptSerializer js)
            {
                string kw = qArtist.Length > 0 ? qTitle + " - " + qArtist : qTitle;
                string url = "https://lyrics.kugou.com/search?ver=1&man=yes&client=pc&hash=&keyword=" + Uri.EscapeDataString(kw) + "&duration=" + (durSec > 0 ? durSec * 1000 : 0);
                Dictionary<string, object> kd = js.DeserializeObject(Get(url, null, 5500)) as Dictionary<string, object>;
                IEnumerable cands = kd != null && kd.ContainsKey("candidates") ? kd["candidates"] as IEnumerable : null;
                List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
                if (cands != null)
                    foreach (object co in cands) { Dictionary<string, object> c = co as Dictionary<string, object>; if (c != null) list.Add(c); }

                if (list.Count == 0 && !cancelled())
                {
                    string sUrl = "https://mobileservice.kugou.com/api/v3/search/song?version=9108&plat=0&pagesize=6&showtype=0&keyword=" + Uri.EscapeDataString(kw);
                    Dictionary<string, object> sd = js.DeserializeObject(Get(sUrl, null, 5000)) as Dictionary<string, object>;
                    Dictionary<string, object> data = sd != null && sd.ContainsKey("data") ? sd["data"] as Dictionary<string, object> : null;
                    IEnumerable infos = data != null && data.ContainsKey("info") ? data["info"] as IEnumerable : null;
                    if (infos != null)
                    {
                        string topHash = null;
                        double bestSc = double.NegativeInfinity;
                        foreach (object io in infos)
                        {
                            Dictionary<string, object> s = io as Dictionary<string, object>;
                            if (s == null || string.IsNullOrEmpty(Util.DictStr(s, "hash"))) continue;
                            double sc = FuzzyTitleSim(qTitle, Util.DictStr(s, "songname"));
                            if (sc > bestSc) { bestSc = sc; topHash = Util.DictStr(s, "hash"); }
                        }
                        if (topHash != null && !cancelled())
                        {
                            Dictionary<string, object> hkd = js.DeserializeObject(Get("https://lyrics.kugou.com/search?ver=1&man=yes&client=pc&hash=" + Uri.EscapeDataString(topHash), null, 5000)) as Dictionary<string, object>;
                            IEnumerable hc = hkd != null && hkd.ContainsKey("candidates") ? hkd["candidates"] as IEnumerable : null;
                            if (hc != null) foreach (object co in hc) { Dictionary<string, object> c = co as Dictionary<string, object>; if (c != null) list.Add(c); }
                        }
                    }
                }

                for (int i = 0; i < list.Count && i < 3 && !cancelled(); i++)
                {
                    Dictionary<string, object> c = list[i];
                    string cid = c.ContainsKey("id") ? Convert.ToString(c["id"], CultureInfo.InvariantCulture) : null;
                    string ckey = Util.DictStr(c, "accesskey");
                    if (string.IsNullOrEmpty(cid) || string.IsNullOrEmpty(ckey)) continue;
                    double ms = 0;
                    if (c.ContainsKey("duration"))
                        double.TryParse(Convert.ToString(c["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
                    string singer = Util.DictStr(c, "singer");
                    if (string.IsNullOrEmpty(singer)) singer = Util.DictStr(c, "singername");
                    string raw = DownloadKugouRaw(cid, ckey, js);
                    addCand("KuGou", Util.DictStr(c, "song"), singer, "", (int)Math.Round(ms / 1000.0), raw, null);
                }
            });
        }

        if (IsProviderEnabled(3))
        {
            workers.Add(delegate(JavaScriptSerializer js)
            {
                string q = (qArtist.Length > 0 ? qArtist + " " + qTitle : qTitle).Trim();
                Dictionary<string, object> d = js.DeserializeObject(Get(
                    "https://music.163.com/api/search/get/web?csrf_token=&type=1&offset=0&limit=8&s=" + Uri.EscapeDataString(q),
                    "https://music.163.com/", 6000)) as Dictionary<string, object>;
                Dictionary<string, object> resObj = d != null && d.ContainsKey("result") ? d["result"] as Dictionary<string, object> : null;
                IEnumerable songs = resObj != null && resObj.ContainsKey("songs") ? resObj["songs"] as IEnumerable : null;
                if (songs == null) return;

                List<KeyValuePair<double, Dictionary<string, object>>> ranked = new List<KeyValuePair<double, Dictionary<string, object>>>();
                foreach (object o in songs)
                {
                    Dictionary<string, object> sd = o as Dictionary<string, object>;
                    if (sd == null || !sd.ContainsKey("id")) continue;
                    double ms = 0;
                    if (sd.ContainsKey("duration"))
                        double.TryParse(Convert.ToString(sd["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
                    double sc = FuzzyTitleSim(qTitle, Util.DictStr(sd, "name")) * 60.0;
                    if (durSec > 0 && ms > 0) sc -= Math.Abs(durSec - ms / 1000.0);
                    ranked.Add(new KeyValuePair<double, Dictionary<string, object>>(sc, sd));
                }
                ranked.Sort(delegate(KeyValuePair<double, Dictionary<string, object>> a, KeyValuePair<double, Dictionary<string, object>> b) { return b.Key.CompareTo(a.Key); });
                for (int i = 0; i < ranked.Count && i < 4 && !cancelled(); i++)
                {
                    Dictionary<string, object> sd = ranked[i].Value;
                    string id = Convert.ToString(sd["id"], CultureInfo.InvariantCulture);
                    double ms = 0;
                    if (sd.ContainsKey("duration"))
                        double.TryParse(Convert.ToString(sd["duration"], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out ms);
                    string candArtist = "";
                    IEnumerable cArtists = sd.ContainsKey("artists") ? sd["artists"] as IEnumerable : null;
                    if (cArtists != null)
                        foreach (object ao in cArtists)
                        {
                            Dictionary<string, object> ad = ao as Dictionary<string, object>;
                            string an = ad != null ? Util.DictStr(ad, "name") : "";
                            if (!string.IsNullOrEmpty(an)) candArtist = candArtist.Length == 0 ? an : candArtist + ", " + an;
                        }
                    Dictionary<string, object> al = sd.ContainsKey("album") ? sd["album"] as Dictionary<string, object> : null;
                    string raw = DownloadNeteaseRaw(id, js);
                    addCand("NetEase", Util.DictStr(sd, "name"), candArtist, al != null ? Util.DictStr(al, "name") : "", (int)Math.Round(ms / 1000.0), raw, raw);
                }
            });
        }

        if (IsProviderEnabled(6))
        {
            workers.Add(delegate(JavaScriptSerializer js)
            {
                string us, up;
                FetchUnison(searchTrack, searchVars, js, out us, out up);
                addCand("Unison", qTitle, qArtist, "", durSec, us, up);
            });
        }

        if (IsProviderEnabled(7))
        {
            workers.Add(delegate(JavaScriptSerializer js)
            {
                string psx, ppx;
                FetchPaxsenix(searchTrack, searchVars, js, out psx, out ppx);
                addCand("Paxsenix", qTitle, qArtist, "", durSec, psx, ppx);
            });
        }

        if (IsProviderEnabled(2) && qArtist.Length > 0)
        {
            workers.Add(delegate(JavaScriptSerializer js)
            {
                string album = !string.IsNullOrWhiteSpace(searchTrack.Album) ? searchTrack.Album.Trim() : null;
                for (int vi = 0; vi < searchVars.Count && !cancelled(); vi++)
                {
                    Variant v = searchVars[vi];
                    if (string.IsNullOrEmpty(v.Artist)) continue;
                    string ttml = FetchBetterLyricsOnce(v.Title, v.Artist, durSec, vi == 0 ? album : null, js);
                    if (string.IsNullOrEmpty(ttml) && vi == 0 && !string.IsNullOrEmpty(album))
                        ttml = FetchBetterLyricsOnce(v.Title, v.Artist, durSec, null, js);
                    if (string.IsNullOrEmpty(ttml)) continue;
                    string bs = TtmlToLrc(ttml);
                    string bp = string.IsNullOrEmpty(bs) ? ExtractPlainFromTtml(ttml) : null;
                    addCand("BetterLyrics", v.Title, v.Artist, searchTrack.Album, durSec, bs, bp);
                    break;
                }
            });
        }

        if (IsProviderEnabled(8) && !string.IsNullOrEmpty(searchTrack.VideoId))
        {
            workers.Add(delegate(JavaScriptSerializer js)
            {
                string sm = FetchSimpMusic(searchTrack, js);
                if (!string.IsNullOrEmpty(sm))
                    addCand("SimpMusic", qTitle, qArtist, searchTrack.Album, durSec, sm, null);
            });
        }

        if (IsProviderEnabled(9) && !string.IsNullOrEmpty(searchTrack.VideoId))
        {
            workers.Add(delegate(JavaScriptSerializer js)
            {
                string ytPlain = null;
                string ytLrc = FetchYouTubeMusicLyrics(searchTrack, js, out ytPlain);
                if (!string.IsNullOrEmpty(ytLrc) || !string.IsNullOrEmpty(ytPlain))
                    addCand("YouTube Music", qTitle, qArtist, searchTrack.Album, durSec, ytLrc, ytPlain);
            });
        }

        if (workers.Count == 0)
        {
            if (onResults != null) onResults(new List<LyricsCandidate>(), true);
            return;
        }

        int remaining = workers.Count;
        for (int wi = 0; wi < workers.Count; wi++)
        {
            Action<JavaScriptSerializer> work = workers[wi];
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (!cancelled())
                    {
                        JavaScriptSerializer js = Util.NewJson();
                        work(js);
                    }
                }
                catch { }
                finally
                {
                    bool isDone;
                    List<LyricsCandidate> snap = null;
                    lock (gate)
                    {
                        remaining--;
                        isDone = remaining <= 0;
                        if (!cancelled()) snap = SnapshotSorted(pool);
                    }
                    if (!cancelled() && snap != null && onResults != null)
                        onResults(snap, isDone);
                }
            });
        }
    }

    public static LyricsResult ApplyCandidate(Track t, LyricsCandidate cand, LyricsResult fallbackTimingSource = null)
    {
        if (cand == null) return null;
        string raw = (!string.IsNullOrEmpty(cand.RawLrc) && (cand.Synced || Stamp.IsMatch(cand.RawLrc) || YrcLineStamp.IsMatch(cand.RawLrc)))
            ? cand.RawLrc
            : (cand.RawPlain ?? cand.RawLrc ?? "");
        bool hasStamps = !string.IsNullOrEmpty(cand.RawLrc) && (cand.Synced || Stamp.IsMatch(cand.RawLrc) || YrcLineStamp.IsMatch(cand.RawLrc));

        LyricsResult res = hasStamps ? ParseLrc(cand.RawLrc) : null;
        if (res == null || !res.Synced || res.Lines.Count == 0)
            res = ParsePlain(raw);

        if (t != null && !string.IsNullOrEmpty(t.Src) && res != null)
        {
            ClearTrackCache(t);
            try
            {
                if (res.Synced && res.Lines.Count > 0 && hasStamps && !string.IsNullOrEmpty(cand.RawLrc))
                {
                    string lrcToSave = cand.RawLrc;
                    if (!lrcToSave.StartsWith("[x-ml-v:", StringComparison.OrdinalIgnoreCase))
                        lrcToSave = "[x-ml-v:4]\n" + lrcToSave;
                    File.WriteAllText(CacheFile(t), lrcToSave, Encoding.UTF8);
                }
                else if (res.Synced && res.Lines.Count > 0)
                {
                    StringBuilder lrcOut = new StringBuilder();
                    lrcOut.AppendLine("[x-ml-v:4]");
                    for (int i = 0; i < res.Lines.Count; i++)
                        AppendLrcLine(lrcOut, res.Lines[i].T, res.Lines[i].Text);
                    File.WriteAllText(CacheFile(t), lrcOut.ToString(), Encoding.UTF8);
                }
                else if (!string.IsNullOrEmpty(raw))
                    File.WriteAllText(PlainCacheFile(t), raw, Encoding.UTF8);
            }
            catch { }
        }
        if (res != null)
        {
            res.Status = cand.Provider ?? "";
            res.Provider = cand.Provider ?? "";
        }
        return res;
    }

    // 0 = auto, 1 = LrcLib, 2 = BetterLyrics, 3 = NetEase, 4 = KuGou, 5 = lrc.red, 6 = Unison, 7 = Paxsenix
    public static int Source = 0;
    public static bool EnableBetterLyrics = true;
    public static bool EnableLrcred = true;
    public static bool EnableUnison = true;
    public static bool EnableLrcLib = true;
    public static bool EnableKuGou = true;
    public static bool EnablePaxsenix = true;
    public static bool EnableNetEase = true;
    public static bool EnableSimpMusic = true;
    public static bool EnableYouTube = true;

    public static readonly string[] DefaultProviderOrder =
    {
        "BetterLyrics", "SimpMusic", "Paxsenix", "lrc.red", "Unison", "LrcLib", "KuGou", "NetEase"
    };
    public static List<string> ProviderOrder = new List<string>(DefaultProviderOrder);

    public static string GetProviderOrderCsv()
    {
        return string.Join(",", ProviderOrder.ToArray());
    }

    public static void SetProviderOrderCsv(string csv)
    {
        List<string> next = new List<string>();
        if (!string.IsNullOrWhiteSpace(csv))
        {
            foreach (string raw in csv.Split(','))
            {
                string s = (raw ?? "").Trim();
                for (int d = 0; d < DefaultProviderOrder.Length; d++)
                {
                    if (string.Equals(DefaultProviderOrder[d], s, StringComparison.OrdinalIgnoreCase) && !next.Contains(DefaultProviderOrder[d]))
                    {
                        next.Add(DefaultProviderOrder[d]);
                        break;
                    }
                }
            }
        }
        for (int d = 0; d < DefaultProviderOrder.Length; d++)
        {
            if (!next.Contains(DefaultProviderOrder[d]))
                next.Add(DefaultProviderOrder[d]);
        }
        ProviderOrder = next;
    }

    public static bool IsProviderEnabled(int idx)
    {
        switch (idx)
        {
            case 2: return EnableBetterLyrics;
            case 5: return EnableLrcred;
            case 6: return EnableUnison;
            case 1: return EnableLrcLib;
            case 4: return EnableKuGou;
            case 7: return EnablePaxsenix;
            case 3: return EnableNetEase;
            case 8: return EnableSimpMusic;
            case 9: return EnableYouTube;
            default: return true;
        }
    }

    public static void SetEnabledCsv(string csv)
    {
        if (string.IsNullOrWhiteSpace(csv)) return;
        HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string p in csv.Split(','))
        {
            string s = (p ?? "").Trim();
            if (s.Length > 0) set.Add(s);
        }
        EnableBetterLyrics = set.Contains("BetterLyrics");
        EnableLrcred = set.Contains("lrc.red");
        EnableUnison = set.Contains("Unison");
        EnableLrcLib = set.Contains("LrcLib");
        EnableKuGou = set.Contains("KuGou");
        EnablePaxsenix = set.Contains("Paxsenix");
        EnableNetEase = set.Contains("NetEase");
    }

    public static string GetEnabledCsv()
    {
        List<string> list = new List<string>();
        if (EnableBetterLyrics) list.Add("BetterLyrics");
        if (EnableLrcred) list.Add("lrc.red");
        if (EnableUnison) list.Add("Unison");
        if (EnableLrcLib) list.Add("LrcLib");
        if (EnableKuGou) list.Add("KuGou");
        if (EnablePaxsenix) list.Add("Paxsenix");
        if (EnableNetEase) list.Add("NetEase");
        return list.Count == 0 ? "none" : string.Join(",", list.ToArray());
    }

    static bool Allow(int idx) { return Source == idx || (Source == 0 && IsProviderEnabled(idx)); }

}
