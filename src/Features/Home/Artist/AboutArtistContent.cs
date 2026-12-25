using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// 1:1 port of ui/screens/AboutArtistContent.kt & LastFM.kt
static partial class AboutArtistDialog
{
    static AboutArtistOverlay activeOverlay;

    public static bool IsOpen
    {
        get { return activeOverlay != null && !activeOverlay.IsDisposed && activeOverlay.Visible; }
    }

    public static Control ActiveControl
    {
        get { return IsOpen ? activeOverlay : null; }
    }

    public static void Show(
        Form owner,
        string name,
        string imgKey,
        string subs,
        string audience,
        string viewCount,
        string bio,
        string channelId,
        List<string> photoKeys,
        List<KeyValuePair<string, string>> similarArtists,
        List<string> similarThumbs,
        Action<string, string, string> onSimilarClicked)
    {
        if (owner == null || owner.IsDisposed) return;
        if (activeOverlay != null && !activeOverlay.IsDisposed)
        {
            activeOverlay.CloseImmediate();
            activeOverlay = null;
        }
        AboutArtistOverlay ov = new AboutArtistOverlay(
            owner, name, imgKey, subs, audience, viewCount, bio, channelId,
            photoKeys, similarArtists, similarThumbs, onSimilarClicked);
        activeOverlay = ov;
        owner.Controls.Add(ov);
        AppWindow mf = owner as AppWindow;
        int topY = mf != null ? mf.TitleBarHeight : 0;
        ov.SetBounds(0, topY, owner.ClientSize.Width, Math.Max(1, owner.ClientSize.Height - topY));
        ov.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        ov.BringToFront();
        ov.StartOpenAnimation();
        ov.Focus();
    }

    public static void CloseImmediate()
    {
        if (activeOverlay != null && !activeOverlay.IsDisposed)
        {
            AboutArtistOverlay ov = activeOverlay;
            activeOverlay = null;
            ov.CloseImmediate();
        }
    }

    public static void LayoutInHost(int width, int height, int bottomPad, int topY)
    {
        if (!IsOpen) return;
        int appH = Math.Max(1, height - topY);
        if (activeOverlay.Bounds.Width != width || activeOverlay.Bounds.Height != appH || activeOverlay.Left != 0 || activeOverlay.Top != topY)
            activeOverlay.SetBounds(0, topY, width, appH);
        activeOverlay.BottomContentPad = Math.Max(0, bottomPad);
    }

    public static void NotifyArtLoaded()
    {
        if (!IsOpen) return;
        try
        {
            if (activeOverlay.IsHandleCreated)
                activeOverlay.BeginInvoke(new Action(delegate
                {
                    if (activeOverlay != null && !activeOverlay.IsDisposed) activeOverlay.Invalidate();
                }));
        }
        catch { }
    }

    sealed class LastFmArtistCacheEntry
    {
        public readonly List<string> Tags = new List<string>();
        public readonly List<string> SimilarArtists = new List<string>();
        public string Listeners = "";
        public string Scrobbles = "";
        public string Bio = "";
        public DateTime FetchedAtUtc;
        public bool Loaded;
    }

    sealed partial class AboutArtistOverlay : Control, IOverlayComponent
    {
        static readonly Dictionary<string, LastFmArtistCacheEntry> lastFmCache =
            new Dictionary<string, LastFmArtistCacheEntry>(StringComparer.OrdinalIgnoreCase);
        static readonly object lastFmCacheSync = new object();

        readonly string canonicalName;
        readonly string displayName;
        readonly string heroImgKey;
        readonly string subsText;
        readonly string audienceText;
        readonly string viewsText;
        readonly string ytBioText;
        readonly List<KeyValuePair<string, string>> ytSimilar = new List<KeyValuePair<string, string>>();
        readonly List<string> ytSimThumbs = new List<string>();
        readonly Action<string, string, string> onSimilarClick;

        // Hero photo state (single plain non-clickable image)
        Bitmap heroPhoto;
        bool heroPhotoLoading = false;
        bool heroPhotoFailed = false;

        // Last.fm official API enrichment state
        readonly List<string> tags = new List<string>();
        readonly List<string> lastfmSimilar = new List<string>();
        string lastfmListeners = "";
        string lastfmPlaycount = "";
        string lastfmBio = "";
        bool isLoadingLastFm = false;

        bool bioExpanded = false;
        bool lfmBioExpanded = false;
        bool closing = false;
        float openAnim = 0f;

        int scrollY = 0;
        int scrollTarget = 0;
        int maxScrollY = 0;
        int bottomContentPad = 0;
        float genresScrollX = 0f;
        float genresScrollTargetX = 0f;
        float genresMaxScrollX = 0f;

        // Drag / hover tracking
        int dragMode = 0; // 0=none, 1=vertical, 3=genres
        Point dragStartPt;
        float dragStartGenresX = 0f;
        bool dragMoved = false;
        readonly TouchScroller touchScroll = new TouchScroller();
        int hoverKind = 0; // 1=back, 2=lfmToggle, 3=readMore, 4=ytToggle, 5=similar, 6=noBioHint
        int hoverIdx = -1;

        Rectangle backBtnRect;
        Rectangle genresRowRect;
        Rectangle lfmBioCardRect;
        Rectangle lfmBioToggleRect;
        Rectangle lfmReadMoreRect;
        Rectangle bioCardRect;
        Rectangle ytBioToggleRect;
        Rectangle lfmHintRect;
        readonly List<Rectangle> simItemRects = new List<Rectangle>();
        readonly List<string> simDisplayNames = new List<string>();

        System.Windows.Forms.Timer shimmerTimer;
        bool sawShimmer = false;
        readonly Stopwatch shimmerWatch = Stopwatch.StartNew();

        static Font SectionFont { get { return Theme.PxFont("Segoe UI Semibold", 15f, FontStyle.Bold); } }
        static Font StatValueFont { get { return Theme.PxFont("Segoe UI", 21f, FontStyle.Bold); } }
        static Font StatLabelFont { get { return Theme.PxFont("Segoe UI", 11f, FontStyle.Regular); } }
        static Font ChipFont { get { return Theme.PxFont("Segoe UI Semibold", 10f, FontStyle.Bold); } }
        static Font BioFont { get { return Theme.PxFont("Segoe UI", 10.25f, FontStyle.Regular); } }
        static Font ToggleFont { get { return Theme.PxFont("Segoe UI Semibold", 10f, FontStyle.Bold); } }
        static Font SimFont { get { return Theme.PxFont("Segoe UI Semibold", 10.5f, FontStyle.Bold); } }

        public int BottomContentPad
        {
            get { return bottomContentPad; }
            set
            {
                if (bottomContentPad != value)
                {
                    bottomContentPad = value;
                    Invalidate();
                }
            }
        }

        public int ScrollOffset { get { return scrollY; } }
        public int ScrollMax { get { return Math.Max(0, maxScrollY); } }

        public void ScrollByWheel(int delta)
        {
            Anim.SmoothScroll(this, "aascroll", scrollY, ref scrollTarget, -delta * 0.85f, maxScrollY, 200,
                delegate(int v) { scrollY = v; Invalidate(); });
        }

        public AboutArtistOverlay(
            Form owner,
            string name,
            string imgKey,
            string subs,
            string audience,
            string viewCount,
            string bio,
            string chId,
            List<string> photoKeys,
            List<KeyValuePair<string, string>> similarArtists,
            List<string> similarThumbs,
            Action<string, string, string> onSimilarClicked)
        {
            canonicalName = string.IsNullOrEmpty(name) ? "Artist" : name.Trim();
            string aliased = ArtistAliasService.GetDisplay(canonicalName, chId ?? "");
            displayName = string.IsNullOrEmpty(aliased) ? canonicalName : aliased;

            string firstKey = imgKey ?? "";
            if (string.IsNullOrEmpty(firstKey) && photoKeys != null)
            {
                for (int i = 0; i < photoKeys.Count; i++)
                {
                    if (!string.IsNullOrEmpty(photoKeys[i])) { firstKey = photoKeys[i]; break; }
                }
            }
            heroImgKey = firstKey;
            subsText = subs ?? "";
            audienceText = audience ?? "";
            viewsText = viewCount ?? "";
            ytBioText = (bio ?? "").Trim();
            onSimilarClick = onSimilarClicked;

            if (similarArtists != null) ytSimilar.AddRange(similarArtists);
            if (similarThumbs != null) ytSimThumbs.AddRange(similarThumbs);

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            BackColor = Theme.Bg;
            Cursor = AppCursors.Default;

            bool unusedLoading;
            GetHeroPhoto(out unusedLoading);

            string apiKey = IntegrationsService.LastFmApiKey ?? "";
            if (!string.IsNullOrEmpty(apiKey) && !string.IsNullOrEmpty(canonicalName))
            {
                bool needFetch = true;
                LastFmArtistCacheEntry cached = null;
                lock (lastFmCacheSync)
                {
                    if (lastFmCache.TryGetValue(canonicalName, out cached) && cached != null && cached.Loaded &&
                        (DateTime.UtcNow - cached.FetchedAtUtc).TotalHours < 6.0)
                    {
                        needFetch = false;
                    }
                }
                if (!needFetch && cached != null)
                {
                    ApplyCachedLastFm(cached);
                }
                else
                {
                    if (cached != null) ApplyCachedLastFm(cached);
                    isLoadingLastFm = true;
                    StartLastfmApiEnrich(apiKey);
                }
            }
        }

        void ApplyCachedLastFm(LastFmArtistCacheEntry cached)
        {
            if (cached == null) return;
            tags.Clear();
            tags.AddRange(cached.Tags);
            lastfmSimilar.Clear();
            lastfmSimilar.AddRange(cached.SimilarArtists);
            if (!string.IsNullOrEmpty(cached.Listeners)) lastfmListeners = cached.Listeners;
            if (!string.IsNullOrEmpty(cached.Scrobbles)) lastfmPlaycount = cached.Scrobbles;
            if (!string.IsNullOrEmpty(cached.Bio)) lastfmBio = cached.Bio;
        }

        public void StartOpenAnimation()
        {
            closing = false;
            openAnim = 0.02f;
            Anim.Cancel(Anim.K(this, "aboutOpen"));
            Anim.Run(Anim.K(this, "aboutOpen"), 0.02f, 1f, 200, Anim.OutQuart,
                delegate(float v) { if (!IsDisposed) { openAnim = v; Invalidate(); } },
                delegate { if (!IsDisposed) { openAnim = 1f; Invalidate(); } });
        }

        void EnsureShimmerTimer(bool needShimmer)
        {
            bool activeWork = needShimmer && (heroPhotoLoading || isLoadingLastFm);
            if (activeWork)
            {
                if (shimmerTimer == null)
                {
                    shimmerTimer = new System.Windows.Forms.Timer();
                    shimmerTimer.Tick += delegate
                    {
                        if (IsDisposed || !Visible || !sawShimmer || (!heroPhotoLoading && !isLoadingLastFm))
                        {
                            if (shimmerTimer != null) shimmerTimer.Stop();
                            return;
                        }
                        Invalidate();
                    };
                }
                shimmerTimer.Interval = Anim.EcoMode ? 90 : 66;
                if (!shimmerTimer.Enabled) shimmerTimer.Start();
            }
            else if (shimmerTimer != null && shimmerTimer.Enabled)
            {
                shimmerTimer.Stop();
            }
        }

        Bitmap GetHeroPhoto(out bool isLoading)
        {
            isLoading = false;
            if (heroPhoto != null) return heroPhoto;
            if (string.IsNullOrEmpty(heroImgKey)) return null;

            Bitmap artFallback = ArtLoader.GetBanner(heroImgKey) ?? ArtLoader.GetHero(heroImgKey);
            if (artFallback != null) return artFallback;

            if (heroPhotoFailed) return null;
            isLoading = true;
            if (!heroPhotoLoading)
            {
                heroPhotoLoading = true;
                LoadHeroPhotoAsync(heroImgKey);
            }
            return null;
        }

        void LoadHeroPhotoAsync(string key)
        {
            string reqKey = key;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Bitmap decodedBmp = null;
                try
                {
                    try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
                    string rawUrl = reqKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase) ? reqKey.Substring(4) : reqKey;
                    if (!string.IsNullOrEmpty(rawUrl) && rawUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    {
                        if (rawUrl.IndexOf("freetls.fastly.net", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            rawUrl.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                        {
                            rawUrl = rawUrl.Substring(0, rawUrl.Length - 5) + ".jpg";
                        }
                        HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(rawUrl);
                        rq.Method = "GET";
                        rq.Timeout = 8000;
                        rq.ReadWriteTimeout = 8000;
                        rq.AllowAutoRedirect = true;
                        rq.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36";
                        rq.Accept = "image/jpeg, image/png, image/*;q=0.8";
                        using (HttpWebResponse resp = (HttpWebResponse)rq.GetResponse())
                        using (Stream st = resp.GetResponseStream())
                        using (MemoryStream ms = new MemoryStream())
                        {
                            byte[] buf = new byte[16384];
                            int r;
                            long tot = 0;
                            while ((r = st.Read(buf, 0, buf.Length)) > 0 && tot < 12 * 1024 * 1024)
                            {
                                ms.Write(buf, 0, r);
                                tot += r;
                            }
                            ms.Position = 0;
                            if (tot > 256)
                            {
                                using (Image img = Image.FromStream(ms))
                                {
                                    if (img != null && img.Width > 0 && img.Height > 0)
                                    {
                                        int dw = img.Width;
                                        int dh = img.Height;
                                        if (dw > 720 || dh > 960)
                                        {
                                            float sc = Math.Min(720f / dw, 960f / dh);
                                            dw = Math.Max(1, (int)Math.Round(dw * sc));
                                            dh = Math.Max(1, (int)Math.Round(dh * sc));
                                        }
                                        Bitmap copy = new Bitmap(dw, dh, PixelFormat.Format32bppPArgb);
                                        using (Graphics g = Graphics.FromImage(copy))
                                        {
                                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                            g.SmoothingMode = SmoothingMode.HighQuality;
                                            g.DrawImage(img, new Rectangle(0, 0, dw, dh), new Rectangle(0, 0, img.Width, img.Height), GraphicsUnit.Pixel);
                                        }
                                        decodedBmp = copy;
                                    }
                                }
                            }
                        }
                    }
                }
                catch
                {
                    if (decodedBmp != null) { decodedBmp.Dispose(); decodedBmp = null; }
                }

                if (!IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (IsDisposed)
                            {
                                if (decodedBmp != null) decodedBmp.Dispose();
                                return;
                            }
                            heroPhotoLoading = false;
                            if (decodedBmp != null)
                            {
                                if (heroPhoto != null) heroPhoto.Dispose();
                                heroPhoto = decodedBmp;
                            }
                            else
                            {
                                heroPhotoFailed = true;
                            }
                            Invalidate();
                        }));
                    }
                    catch
                    {
                        if (decodedBmp != null) decodedBmp.Dispose();
                    }
                }
                else
                {
                    if (decodedBmp != null) decodedBmp.Dispose();
                }
            });
        }

        static string EncodeLastFmArtist(string artist)
        {
            return Uri.EscapeDataString((artist ?? "").Trim()).Replace("%20", "+");
        }

        static string CleanNumberString(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            return Regex.Replace(raw.Trim(), @"[,\s\u00A0]", "");
        }

        static string CleanBioText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = Regex.Replace(raw, @"<[^>]+>", " ");
            s = WebUtility.HtmlDecode(s);
            s = s.Replace("\r", " ").Replace("\n", " ");
            s = Regex.Replace(s, @"\s{2,}", " ").Trim();
            s = Regex.Replace(s, @"\s*Read more on Last\.fm\.?\s*$", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s*read more\s*$", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\s*\u2026\s*$", "");
            return s.Trim();
        }

        static string FetchJsonSafe(string url)
        {
            try
            {
                HttpWebRequest rq = (HttpWebRequest)WebRequest.Create(url);
                rq.Method = "GET";
                rq.Timeout = 5500;
                rq.ReadWriteTimeout = 5500;
                rq.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                rq.UserAgent = "MetrolistDesktop/1.0";
                using (HttpWebResponse resp = (HttpWebResponse)rq.GetResponse())
                using (Stream st = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch { return null; }
        }

        static IEnumerable AsJsonObjects(object val)
        {
            if (val == null) yield break;
            if (val is ArrayList)
            {
                foreach (object item in (ArrayList)val) yield return item;
            }
            else if (val is object[])
            {
                foreach (object item in (object[])val) yield return item;
            }
            else if (val is Dictionary<string, object>)
            {
                yield return val;
            }
        }

        void StartLastfmApiEnrich(string apiKeySnap)
        {
            string reqArtist = canonicalName;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
                LastFmArtistCacheEntry result = new LastFmArtistCacheEntry();
                try
                {
                    string apiUrl = "https://ws.audioscrobbler.com/2.0/?method=artist.getinfo&artist=" +
                        Uri.EscapeDataString(reqArtist) + "&api_key=" + Uri.EscapeDataString(apiKeySnap) + "&format=json&autocorrect=1";
                    string jsonText = FetchJsonSafe(apiUrl);
                    if (!string.IsNullOrEmpty(jsonText))
                    {
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        Dictionary<string, object> root = ser.DeserializeObject(jsonText) as Dictionary<string, object>;
                        Dictionary<string, object> artistObj = root != null && root.ContainsKey("artist")
                            ? root["artist"] as Dictionary<string, object> : null;
                        if (artistObj != null)
                        {
                            Dictionary<string, object> statsObj = artistObj.ContainsKey("stats") ? artistObj["stats"] as Dictionary<string, object> : null;
                            if (statsObj != null)
                            {
                                if (statsObj.ContainsKey("listeners") && statsObj["listeners"] != null)
                                    result.Listeners = CleanNumberString(statsObj["listeners"].ToString());
                                if (statsObj.ContainsKey("playcount") && statsObj["playcount"] != null)
                                    result.Scrobbles = CleanNumberString(statsObj["playcount"].ToString());
                            }
                            Dictionary<string, object> bioObj = artistObj.ContainsKey("bio") ? artistObj["bio"] as Dictionary<string, object> : null;
                            if (bioObj != null && bioObj.ContainsKey("summary") && bioObj["summary"] != null)
                            {
                                string b = CleanBioText(bioObj["summary"].ToString());
                                if (b.Length > 20) result.Bio = b;
                            }
                            Dictionary<string, object> tagsObj = artistObj.ContainsKey("tags") ? artistObj["tags"] as Dictionary<string, object> : null;
                            if (tagsObj != null && tagsObj.ContainsKey("tag"))
                            {
                                foreach (object item in AsJsonObjects(tagsObj["tag"]))
                                {
                                    Dictionary<string, object> d = item as Dictionary<string, object>;
                                    if (d != null && d.ContainsKey("name") && d["name"] != null)
                                    {
                                        string tg = d["name"].ToString().Trim();
                                        if (tg.Length > 1 && tg.Length <= 30 && !result.Tags.Contains(tg))
                                        {
                                            result.Tags.Add(tg);
                                            if (result.Tags.Count >= 8) break;
                                        }
                                    }
                                }
                            }
                            Dictionary<string, object> simObj = artistObj.ContainsKey("similar") ? artistObj["similar"] as Dictionary<string, object> : null;
                            if (simObj != null && simObj.ContainsKey("artist"))
                            {
                                foreach (object item in AsJsonObjects(simObj["artist"]))
                                {
                                    Dictionary<string, object> d = item as Dictionary<string, object>;
                                    if (d != null && d.ContainsKey("name") && d["name"] != null)
                                    {
                                        string sn = d["name"].ToString().Trim();
                                        if (!string.IsNullOrEmpty(sn) && !result.SimilarArtists.Contains(sn) &&
                                            !string.Equals(sn, reqArtist, StringComparison.OrdinalIgnoreCase))
                                        {
                                            result.SimilarArtists.Add(sn);
                                            if (result.SimilarArtists.Count >= 6) break;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }

                result.FetchedAtUtc = DateTime.UtcNow;
                result.Loaded = true;
                lock (lastFmCacheSync)
                {
                    if (lastFmCache.Count > 40) lastFmCache.Clear();
                    lastFmCache[reqArtist] = result;
                }

                if (!IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (IsDisposed) return;
                            ApplyCachedLastFm(result);
                            isLoadingLastFm = false;
                            Invalidate();
                        }));
                    }
                    catch { }
                }
            });
        }

        public bool IsOpen { get { return !IsDisposed && Visible; } }

        public bool HandleEscape()
        {
            if (!IsOpen) return false;
            CloseScreen();
            return true;
        }

        public void Dismiss()
        {
            if (IsOpen) CloseScreen();
        }

        public void OnThemeChanged()
        {
            if (Visible) Invalidate();
        }

        public void OnScaleChanged()
        {
            if (Visible) Invalidate();
        }
    }
}
