using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// ===============================================================
//  Virtualised track / header list
// ===============================================================
class ShelfCard
{
    public string Title;
    public string Sub;
    public string Artist;
    public string BrowseId;
    public string ImgKey;
    public bool ImgPending;
    public string[] CollageImgKeys;
    public bool IsWidescreen;
    public bool IsCircle;
    public List<Track> Tracks = new List<Track>();
    public Rectangle Bounds;
    public Rectangle PlayBounds;
}

class DailyDiscoverItem
{
    public Track Song;
    public string SeedText;
    public Rectangle Bounds;
}

class AutoPlaylistCard
{
    public string Title;
    public string Subtitle;
    public IK Icon;
    public Color Tint;
    public int FilterIdx;
    public Rectangle Bounds;
}

class Row
{
    public Track T;
    public string Head;
    public string Sub;
    public object Tag;
    public bool Banner = false, Link = false;       // big artist banner; Link = clicking it opens the artist page
    public bool Hero;               // full hero banner (artist page)
    public string ImgKey;           // ArtLoader key for the banner picture
    public bool ImgPending;         // True while artist/banner metadata is loading
    public bool Verified;           // Official artist or verified badge
    public bool IsButton;           // Action button row
    public Action ActionClicked;
    public bool IsCardShelf;        // Horizontal card row for Album / Single & EP
    public bool IsCardGrid;         // Expanded multi-row 3-column grid when header arrow (->) is clicked
    public List<ShelfCard> Cards = new List<ShelfCard>();
    public bool IsChipRow;          // Material 3 Filter Chip Strip
    public string[] Chips;
    public int SelectedChip;
    public Action<int> ChipClicked;
    public Rectangle[] ChipBounds;

    // Metrolist HomeScreen SpeedDial (Circular artist items + Square tiles + Shuffle tile)
    public bool IsSpeedDial;
    public List<ShelfCard> SpeedDialArtists = new List<ShelfCard>();
    public List<Track> SpeedDialTracks = new List<Track>();
    public Rectangle[] SpeedDialArtistBounds;
    public Rectangle[] SpeedDialBounds;
    public Rectangle RandomizeBounds;
    public Action<ShelfCard> SpeedDialArtistClicked;
    public Action<Track> SpeedDialClicked;
    public Action RandomizeClicked;

    // Metrolist ArtistScreen About expandable section (01:08 - 01:12 in video)
    public bool IsAboutRow;
    public string AboutSubs = "";
    public string AboutAudience = "";
    public string AboutBio = "";
    public bool AboutExpanded;
    public float AboutExpandAnim;
    public Rectangle AboutToggleBounds;
    public bool UseArrowIcon;
    public bool SubAbove;
    public string HeaderImgKey;
    public Action HeaderClicked;

    // Metrolist HomeScreen DailyDiscoverCard (240px full-bleed rounded cards with seed caption)
    public bool IsDailyDiscover;
    public List<DailyDiscoverItem> DiscoverItems = new List<DailyDiscoverItem>();
    public Action<Track> DiscoverClicked;

    // Metrolist MoodAndGenresButton Grid
    public bool IsMoodGrid;
    public List<MoodAndGenreItem> MoodItems = new List<MoodAndGenreItem>();
    public Rectangle[] MoodBounds;
    public Action<MoodAndGenreItem> MoodClicked;

    // Metrolist LibraryMixScreen Auto-Playlists row (Liked, Offline, Cached, Top 50)
    public bool IsAutoPlaylistRow;
    public List<AutoPlaylistCard> AutoPlaylists = new List<AutoPlaylistCard>();
    public Action<int> AutoPlaylistClicked;

    // Metrolist HomeScreen QuickPicks (4-row x multi-column HorizontalLazyGrid of SongListItems)
    public bool IsQuickPicksGrid;
    public List<Track> QuickPickTracks = new List<Track>();
    public Rectangle[] QuickPickBounds;
    public Rectangle[] QuickPickMoreBounds;
    public Action<Track> QuickPickClicked;
    public Action<Track, Point> QuickPickMoreClicked;

    // Metrolist NavigationTitle "Play all" outlined button
    public Action PlayAllClicked;
    public Rectangle PlayAllBounds;

    // Metrolist OnlineSearchScreen SuggestionItem (History clock / Search icon + query + delete/fill buttons)
    public bool IsSearchSuggestion;
    public bool IsHistorySuggestion;
    public string SuggestionText = "";
    public Action<string> SuggestionClicked;
    public Action<string> SuggestionFillClicked;
    public Action<string> SuggestionDeleteClicked;
    public Rectangle SuggestionDeleteBounds;
    public Rectangle SuggestionFillBounds;

    // Metrolist OnlineSearchResult YouTubeListItem for Artist / Album / Playlist
    public bool IsYTItem;
    public SearchYTItem YTItem;
    public Action<SearchYTItem> YTItemClicked;

    // Metrolist AlbumScreen header & numbered tracklist (00:24 - 00:31 in video)
    public bool IsAlbumHeader;
    public string AlbumArtist = "";
    public string AlbumArtistChannelId = "";
    public string AlbumYear = "";
    public string AlbumMeta = "";
    public bool AlbumBookmarked;
    public Action AlbumArtistClicked;
    public Action AlbumPlayClicked;
    public Action AlbumBookmarkClicked;
    public Action<Point> AlbumMoreClicked;
    public Rectangle AlbumArtistBounds;
    public List<ArtistHit> AlbumArtistHits;
    public Rectangle AlbumBookmarkBounds;
    public Rectangle AlbumPlayBounds;
    public Rectangle AlbumMoreBounds;
    public int AlbumTrackNo; // > 0 on AlbumScreen song rows

    // Horizontal drag / carousel paging state (HomeScreen.kt HorizontalPager / LazyHorizontalGrid / MultiBrowseCarousel)
    public float ScrollX;
    public float AnimPagePos;
    public int MaxScrollX;
    public int PageIndex;
    public int PageCount;
    public int PageStride;
    public Rectangle[] DotBounds;

    public bool IsHeader { get { return T == null; } }
}

class TrackList : Control
{
    public const int TrackH = 56, HeadH = 46, BannerH = 136, HeroH = 416;
    public List<Row> Rows = new List<Row>();
    public Track Current;
    public string EmptyText = "";
    public Func<Track, bool> IsLiked;
    public Func<Track, int> DownloadState;      // -1 no button (local file), 0 not downloaded, 1 downloading, 2 downloaded
    public Action<int> Activated;               // single click on a song, double click on a header
    public Action<int, Point> ContextRequested;
    public Action<int, Point> MoreClicked;
    public Action<int> HeartClicked;
    public Action<int> DownloadClicked;
    public Action<int> ArtistClicked;
    public Action<string, string> SpecificArtistClicked;
    public Action<int> HoverChanged;
    public bool QueueMode;
    public Action BannerPlayClicked;
    public Action BannerShuffleClicked;
    public Action HeroBackClicked;
    public Action<ShelfCard> CardActivated;
    public Action<ShelfCard> CardPlayClicked;
    public bool SkeletonGrid;
    public bool ShowShuffleFab;
    public Action ShuffleFabClicked;
    Rectangle heroBackRect = Rectangle.Empty;
    Rectangle heroShuffleRect = Rectangle.Empty;
    Rectangle heroPlayRect = Rectangle.Empty;
    Rectangle heroSubRect = Rectangle.Empty;
    Rectangle fabShuffleRect = Rectangle.Empty;
    bool artistSubscribed = false;

    public Action NearEnd;          // scrolled close to the bottom: load the next page
    int nearEndFor = -1;

    int CurrentTrackH { get { return QueueMode ? 48 : TrackH; } }
    const int AboutCollapsedMaxH = 54;

    int MeasureAboutBioRawHeight(Row r)
    {
        int bw = BarW();
        int w = Math.Max(240, (Width > 100 ? Width : 360) - bw - 32);
        string bio = !string.IsNullOrEmpty(r.AboutBio) ? r.AboutBio : "Official artist channel on YouTube Music.";
        try
        {
            using (Bitmap b = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(b))
            {
                SizeF sz = g.MeasureString(bio, Theme.Body, w);
                return Math.Max(20, (int)Math.Ceiling(sz.Height) + 4);
            }
        }
        catch
        {
            return 130;
        }
    }

    bool NeedsAboutToggle(Row r)
    {
        return MeasureAboutBioRawHeight(r) > AboutCollapsedMaxH + 4;
    }

    int MeasureAboutBioFullHeight(Row r)
    {
        return MeasureAboutBioRawHeight(r);
    }

    int GetAboutBioHeight(Row r)
    {
        int fullH = MeasureAboutBioFullHeight(r);
        int colH = Math.Min(AboutCollapsedMaxH, fullH);
        float t = Math.Max(0f, Math.Min(1f, r.AboutExpandAnim));
        return (int)Math.Round(colH + (fullH - colH) * t);
    }

    void GetShelfMetrics(bool isWide, out int availW, out int gap, out int cardW, out int artH)
    {
        availW = Math.Max(260, (Width > 100 ? Width : 360) - BarW() - 32);
        gap = 14;
        cardW = isWide
            ? Math.Max(152, Math.Min(206, (int)(availW * 0.38)))
            : Math.Max(92, Math.Min(118, (int)((availW - gap * 2) / Math.Max(3.0, availW / 118.0))));
        artH = isWide ? (int)Math.Round(cardW * 9.0 / 16.0) : cardW;
    }

    void GetGridMetrics(bool isWide, out int availW, out int cols, out int gap, out int cardW, out int artH)
    {
        availW = Math.Max(260, (Width > 100 ? Width : 360) - BarW() - 32);
        gap = 14;
        cols = isWide
            ? (availW >= 680 ? 3 : 2)
            : (availW >= 860 ? 5 : (availW >= 660 ? 4 : (availW >= 480 ? 3 : 2)));
        cardW = Math.Min(isWide ? 260 : 210, (availW - gap * (cols - 1)) / cols);
        artH = isWide ? (int)Math.Round(cardW * 9.0 / 16.0) : cardW;
    }

    void GetSpeedDialMetrics(out int availW, out int gap, out int tileS, out int rowStride)
    {
        availW = Math.Max(260, (Width > 100 ? Width : 360) - BarW() - 32);
        gap = 12;
        tileS = Math.Min(118, (availW - gap * 2) / 3);
        rowStride = tileS + 28;
    }

    void GetAutoPlaylistMetrics(out int availW, out int cols, out int gap, out int cardW, out int rowPitch)
    {
        availW = Math.Max(240, (Width > 100 ? Width : 360) - BarW() - 32);
        gap = 14;
        cols = availW >= 540 ? 4 : 2;
        cardW = Math.Max(80, (availW - gap * (cols - 1)) / cols);
        rowPitch = cardW + 34;
    }

    int RowH(Row r)
    {
        if (r.IsAlbumHeader) return 384;
        if (r.Banner) return r.Hero ? HeroH : BannerH;
        if (r.IsAboutRow)
        {
            int hdrH = 34;
            if (!string.IsNullOrEmpty(r.AboutSubs)) hdrH += 18;
            if (!string.IsNullOrEmpty(r.AboutAudience)) hdrH += 22;
            else hdrH += 6;
            int bioH = GetAboutBioHeight(r);
            return hdrH + bioH + (NeedsAboutToggle(r) ? 28 : 10);
        }
        if (r.IsCardGrid)
        {
            int availW, cols, gap, cardW, artH;
            bool isWide = r.Cards != null && r.Cards.Count > 0 && r.Cards[0].IsWidescreen;
            GetGridMetrics(isWide, out availW, out cols, out gap, out cardW, out artH);
            int count = r.Cards != null ? r.Cards.Count : 0;
            int numRows = Math.Max(1, (count + cols - 1) / cols);
            return numRows * (artH + 54) + 12;
        }
        if (r.IsCardShelf)
        {
            int availW, gap, cardW, artH;
            bool isWide = r.Cards != null && r.Cards.Count > 0 && r.Cards[0].IsWidescreen;
            GetShelfMetrics(isWide, out availW, out gap, out cardW, out artH);
            return artH + 68;
        }
        if (r.IsSpeedDial)
        {
            int availW, gap, tileS, rowStride;
            GetSpeedDialMetrics(out availW, out gap, out tileS, out rowStride);
            int artCount = r.SpeedDialArtists != null ? r.SpeedDialArtists.Count : 0;
            int trkCount = r.SpeedDialTracks != null ? r.SpeedDialTracks.Count : 0;
            int count = artCount + trkCount + 1;
            int rowsOnPage = Math.Max(1, Math.Min(3, (count + 2) / 3));
            return rowsOnPage * rowStride + 28;
        }
        if (r.IsQuickPicksGrid) return 256;
        if (r.IsDailyDiscover) return 224;
        if (r.IsMoodGrid)
        {
            int count = r.MoodItems != null ? r.MoodItems.Count : 0;
            int cols = Width >= 720 ? 4 : 2;
            int rows = Math.Max(1, (count + cols - 1) / cols);
            return rows * 54 + 12;
        }
        if (r.IsAutoPlaylistRow)
        {
            int availW, cols, gap, cardW, rowPitch;
            GetAutoPlaylistMetrics(out availW, out cols, out gap, out cardW, out rowPitch);
            int count = r.AutoPlaylists != null ? r.AutoPlaylists.Count : 4;
            int rows = Math.Max(1, (count + cols - 1) / cols);
            return rows * rowPitch + 16;
        }
        if (r.IsSearchSuggestion) return 46;
        if (r.IsYTItem) return TrackH;
        if (r.IsChipRow) return 44;
        if (r.IsButton) return 46;
        if (r.IsHeader) return r.SubAbove && !string.IsNullOrEmpty(r.Sub) ? 54 : HeadH;
        return CurrentTrackH;
    }

    void RecalcTops()
    {
        tops = new int[Rows.Count + 1];
        int y = 0;
        for (int i = 0; i < Rows.Count; i++)
        {
            tops[i] = y;
            y += RowH(Rows[i]);
        }
        tops[Rows.Count] = y;
        contentH = y + 16;
        ClampScroll();
    }

    class Ripple { public int Idx; public float X, Y, T; }

    bool playing, loadingCur, skeleton, hasBusy, paintedShimmer, sawShimmer;
    int scroll, scrollTarget, hover = -1, sel = -1, contentH, rowsVer;
    int[] tops = new int[1];
    float[] rowHover = new float[0];
    bool dragBar, hoverBar, mouseIn, hoverArtist;
    int hoverArtistSubIdx = -1;
    ArtistHit downArtistHit;
    float barAlpha = 0f;
    float enterAnim = 1f;
    int dragOff;
    bool dragHoriz;
    int dragHorizRow = -1;
    float dragStartScrollX;
    float dragStartPagePos;
    int dragStartPage;
    Point lastMouse;
    int downIdx = -1;
    Point downPt;
    int downKind;                               // 0 row, 1 artist name, 2 other button (already handled)
    DateTime lastActTime = DateTime.MinValue;
    int lastActIdx = -1;
    List<Ripple> ripples = new List<Ripple>();
    int popIdx = -1;
    float popT;
    Stopwatch sw = Stopwatch.StartNew();
    System.Windows.Forms.Timer animTimer;
    System.Windows.Forms.Timer barHideTimer;

    public TrackList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        TabStop = true;
        barHideTimer = new System.Windows.Forms.Timer();
        barHideTimer.Interval = 1100;
        barHideTimer.Tick += delegate
        {
            barHideTimer.Stop();
            if (!dragBar && !hoverBar)
                Anim.Run(Anim.K(this, "bar"), barAlpha, 0f, 320, Anim.Out, delegate(float v) { barAlpha = v; Invalidate(); }, null);
        };
    }

    public void AnimateEnter()
    {
        enterAnim = 0f;
        Anim.Run(Anim.K(this, "enter"), 0f, 1f, 210, Anim.OutQuart, delegate(float v) { enterAnim = v; Invalidate(); }, null);
    }

    public void ScrollToTop()
    {
        SmoothTo(0);
    }

    void ShowFloatingBar()
    {
        if (contentH <= Height) return;
        barHideTimer.Stop();
        if (barAlpha < 0.99f)
            Anim.Run(Anim.K(this, "bar"), barAlpha, 1f, 130, Anim.Out, delegate(float v) { barAlpha = v; Invalidate(); }, null);
        if (!dragBar && !hoverBar) barHideTimer.Start();
    }

    public bool Playing
    {
        get { return playing; }
        set { if (playing == value) return; playing = value; UpdateTimer(); Invalidate(); }
    }

    public bool LoadingCurrent
    {
        get { return loadingCur; }
        set { if (loadingCur == value) return; loadingCur = value; UpdateTimer(); Invalidate(); }
    }

    // shimmering placeholder rows shown while a search / artist page is loading
    public bool Skeleton
    {
        get { return skeleton; }
        set { if (skeleton == value) return; skeleton = value; UpdateTimer(); Invalidate(); }
    }

    // some download spinner is visible
    public bool HasBusy
    {
        get { return hasBusy; }
        set { if (hasBusy == value) return; hasBusy = value; UpdateTimer(); Invalidate(); }
    }

    void UpdateTimer()
    {
        bool need = playing || loadingCur || skeleton || hasBusy || paintedShimmer;
        if (need && animTimer == null)
        {
            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = 4;
            animTimer.Tick += delegate { AnimTick(); };
        }
        if (animTimer != null) animTimer.Enabled = need;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (animTimer != null) animTimer.Dispose();
            if (barHideTimer != null) barHideTimer.Dispose();
        }
        base.Dispose(disposing);
    }

    void AnimTick()
    {
        if (skeleton || hasBusy || paintedShimmer) { Invalidate(); return; }
        if (Current == null || Rows.Count == 0) return;
        int first = IndexAt(scroll);
        if (first < 0) return;
        for (int i = first; i < Rows.Count && tops[i] - scroll < Height; i++)
        {
            Row r = Rows[i];
            if (r.T != null && Current != null && r.T.Src == Current.Src)
                Invalidate(new Rectangle(0, tops[i] - scroll, Width, TrackH));
        }
    }

    public void SetRows(List<Row> rows, bool keepScroll)
    {
        Rows = rows;
        rowsVer++;
        tops = new int[rows.Count + 1];
        int y = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            tops[i] = y;
            y += RowH(rows[i]);
        }
        tops[rows.Count] = y;
        contentH = y + 16;
        rowHover = new float[rows.Count];
        hover = -1;
        sel = -1;
        hoverArtist = false;
        ripples.Clear();
        Anim.Cancel(Anim.K(this, "scroll"));
        if (!keepScroll) scroll = 0;
        nearEndFor = -1;
        ClampScroll();
        Invalidate();
    }

    void ClampScroll()
    {
        int max = Math.Max(0, contentH - Height);
        if (scroll > max) scroll = max;
        if (scroll < 0) scroll = 0;
        scrollTarget = scroll;
    }

    void SmoothTo(int target)
    {
        int max = Math.Max(0, contentH - Height);
        target = Math.Max(0, Math.Min(max, target));
        scrollTarget = target;
        ShowFloatingBar();
        Anim.Run(Anim.K(this, "scroll"), scroll, target, 240, Anim.OutQuart, delegate(float v)
        {
            scroll = (int)Math.Round(v);
            if (mouseIn && !dragBar) UpdateHover(lastMouse);
            Invalidate();
        }, null);
    }

    int BarW() { return 0; }

    int IndexAt(int yy)
    {
        int n = Rows.Count;
        if (n == 0 || yy < 0 || yy >= tops[n]) return -1;
        int lo = 0, hi = n - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (tops[mid] <= yy) lo = mid; else hi = mid - 1;
        }
        return lo;
    }

    // ---- column geometry (right side: duration | download | heart | more) ----
    int MoreX() { return QueueMode ? Width - 36 : Width - 42; }
    int HeartX() { return MoreX() - 34; }
    int DlX() { return HeartX() - 34; }
    int DurX() { return QueueMode ? MoreX() - 38 : DlX() - 8 - 56; }

    Rectangle MoreRect(int i) { return new Rectangle(MoreX(), tops[i] - scroll + (CurrentTrackH - 28) / 2, 28, 28); }
    Rectangle HeartRect(int i) { return QueueMode ? new Rectangle(DurX() + 4, tops[i] - scroll + (CurrentTrackH - 26) / 2, 26, 26) : new Rectangle(HeartX(), tops[i] - scroll + (CurrentTrackH - 30) / 2, 30, 30); }
    Rectangle DlRect(int i) { return QueueMode ? Rectangle.Empty : new Rectangle(DlX(), tops[i] - scroll + (CurrentTrackH - 30) / 2, 30, 30); }

    int TextRight(Track t)
    {
        if (QueueMode) return DurX() - 8;
        bool showAlbum = Width > 860 && !string.IsNullOrEmpty(t.Album);
        return showAlbum ? (int)(Width * 0.50) - 16 : DurX() - 12;
    }

    List<ArtistHit> ArtistHitsForRow(int i, out float endX)
    {
        endX = 0f;
        if (i < 0 || i >= Rows.Count) return new List<ArtistHit>();
        Track t = Rows[i].T;
        if (t == null || string.IsNullOrEmpty(t.Artist)) return new List<ArtistHit>();
        int tx = QueueMode ? 52 : (Rows[i].AlbumTrackNo > 0 ? 52 : 68);
        int subX = tx;
        if (IsLiked != null && IsLiked(t)) subX += 18;
        int ds = DownloadState != null ? DownloadState(t) : -1;
        if (ds == 1 || ds == 2) subX += 18;
        int maxW = Math.Max(30, TextRight(t) - subX);
        int yOff = QueueMode ? 26 : 31;
        List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, t.IsOnline ? (t.ChannelId ?? "") : "");
        return Txt.LayoutArtists(parts, Theme.Small, subX, tops[i] - scroll + yOff, maxW, 18f, false, out endX);
    }

    int HitArtistHitList(List<ArtistHit> hits, Point p, out ArtistHit matched)
    {
        matched = new ArtistHit();
        if (hits == null) return -1;
        for (int k = 0; k < hits.Count; k++)
        {
            if (hits[k].Rect.Contains(p))
            {
                matched = hits[k];
                return k;
            }
        }
        return -1;
    }

    bool HasDl(int i)
    {
        return !QueueMode && DownloadState != null && Rows[i].T != null && DownloadState(Rows[i].T) >= 0;
    }

    Rectangle BarThumb()
    {
        int pad = 4;
        int trackH = Math.Max(40, Height - pad * 2);
        int th = Math.Max(36, (int)((long)trackH * Height / Math.Max(1, contentH)));
        int range = Math.Max(1, trackH - th);
        int span = contentH - Height;
        int ty = span <= 0 ? 0 : (int)((long)scroll * range / span);
        int w = (dragBar || hoverBar) ? 6 : 4;
        return new Rectangle(Width - w - 3, pad + ty, w, th);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RecalcTops();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        mouseIn = true;
        base.OnMouseEnter(e);
        Form f = FindForm();
        if (!Focused && f != null && !(f.ActiveControl is TextBox) && !(f.ActiveControl is SearchBox)) Focus();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        mouseIn = false;
        hoverBar = false;
        hoverArtist = false;
        hoverArtistSubIdx = -1;
        SetHover(-1);
        if (!dragBar && contentH > Height && barAlpha > 0.01f) barHideTimer.Start();
        base.OnMouseLeave(e);
    }

    void FadeRow(int i, float to)
    {
        if (i < 0 || i >= rowHover.Length) return;
        int ver = rowsVer;
        Anim.Run(Anim.K(this, "rh" + i), rowHover[i], to, 160, Anim.Out, delegate(float v)
        {
            if (ver == rowsVer && i < rowHover.Length) { rowHover[i] = v; Invalidate(); }
        }, null);
    }

    void SetHover(int idx)
    {
        if (idx == hover) return;
        int old = hover;
        hover = idx;
        FadeRow(old, 0f);
        FadeRow(idx, 1f);
        if (HoverChanged != null) HoverChanged(idx);
        Invalidate();
    }

    void UpdateHover(Point p)
    {
        if (Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero && heroBackRect.Contains(p))
        {
            Cursor = Cursors.Hand;
            SetHover(-1);
            Invalidate();
            return;
        }
        if (ShowShuffleFab && fabShuffleRect.Contains(p))
        {
            Cursor = Cursors.Hand;
            SetHover(-1);
            Invalidate();
            return;
        }
        int idx = IndexAt(p.Y + scroll);
        bool art = false;
        int artSub = -1;
        bool hand = false;
        if (idx >= 0 && idx < Rows.Count)
        {
            if (Rows[idx].IsButton || Rows[idx].IsCardShelf || Rows[idx].IsCardGrid || Rows[idx].IsChipRow ||
                Rows[idx].IsSpeedDial || Rows[idx].IsQuickPicksGrid || Rows[idx].IsDailyDiscover || Rows[idx].IsMoodGrid ||
                Rows[idx].IsAutoPlaylistRow || Rows[idx].IsSearchSuggestion || Rows[idx].IsYTItem ||
                (Rows[idx].IsAboutRow && NeedsAboutToggle(Rows[idx])) ||
                Rows[idx].IsAlbumHeader) hand = true;
            else if (Rows[idx].IsHeader && Rows[idx].HeaderClicked != null) hand = true;
            else if (Rows[idx].IsHeader && Rows[idx].PlayAllClicked != null && Rows[idx].PlayAllBounds.Contains(p)) hand = true;
            else if (Rows[idx].Banner && Rows[idx].Hero)
            {
                if (heroShuffleRect.Contains(p) || heroPlayRect.Contains(p) || heroSubRect.Contains(p)) hand = true;
            }
            else if (Rows[idx].Banner && Rows[idx].Link) hand = true;
            else if (Rows[idx].T != null)
            {
                hand = true;
                float dummyEnd;
                ArtistHit tmp;
                artSub = HitArtistHitList(ArtistHitsForRow(idx, out dummyEnd), p, out tmp);
                art = artSub >= 0;
            }
        }
        if (art != hoverArtist || artSub != hoverArtistSubIdx) { hoverArtist = art; hoverArtistSubIdx = artSub; }
        Cursor = hand ? Cursors.Hand : Cursors.Default;
        SetHover(idx);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (ModifierKeys == Keys.Shift)
        {
            Point p = PointToClient(Cursor.Position);
            int idx = IndexAt(p.Y + scroll);
            if (idx >= 0 && idx < Rows.Count && (Rows[idx].IsCardShelf || Rows[idx].IsChipRow))
            {
                Row r = Rows[idx];
                r.ScrollX = Math.Max(0f, Math.Min(r.MaxScrollX, r.ScrollX - e.Delta * 0.7f));
                Invalidate();
                return;
            }
        }
        SmoothTo(scrollTarget - (int)(e.Delta * 0.9));
        base.OnMouseWheel(e);
    }

    void AnimateCarouselToPage(Row r, int targetPage)
    {
        if (r == null) return;
        int maxP = Math.Max(1, r.PageCount);
        targetPage = Math.Max(0, Math.Min(maxP - 1, targetPage));
        r.PageIndex = targetPage;
        float from = r.AnimPagePos;
        float to = (float)targetPage;
        if (Math.Abs(from - to) < 0.005f)
        {
            r.AnimPagePos = to;
            if (r.PageStride > 0) r.ScrollX = to * r.PageStride;
            Invalidate();
            return;
        }
        Anim.Run(Anim.K(r, "cpage"), from, to, 240, Anim.Out, delegate(float v)
        {
            r.AnimPagePos = v;
            if (r.PageStride > 0) r.ScrollX = v * r.PageStride;
            Invalidate();
        }, delegate
        {
            r.AnimPagePos = to;
            if (r.PageStride > 0) r.ScrollX = to * r.PageStride;
            Invalidate();
        });
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        lastMouse = e.Location;
        if (dragBar)
        {
            int pad = 4;
            int trackH = Math.Max(40, Height - pad * 2);
            int th = BarThumb().Height;
            int range = Math.Max(1, trackH - th);
            Anim.Cancel(Anim.K(this, "scroll"));
            scroll = (int)((long)(e.Y - pad - dragOff) * (contentH - Height) / range);
            ClampScroll();
            Invalidate();
            return;
        }
        bool overBar = contentH > Height && e.X >= Width - 13;
        if (overBar != hoverBar)
        {
            hoverBar = overBar;
            if (hoverBar) ShowFloatingBar();
            else if (!dragBar && barAlpha > 0.01f) barHideTimer.Start();
            Invalidate();
        }
        if (e.Button == MouseButtons.Left && downIdx >= 0 && downIdx < Rows.Count)
        {
            Row hr = Rows[downIdx];
            bool canDragHoriz = hr.IsChipRow || hr.IsCardShelf || hr.IsSpeedDial || hr.IsDailyDiscover || hr.IsQuickPicksGrid;
            if (canDragHoriz)
            {
                int dx = e.X - downPt.X;
                int dy = e.Y - downPt.Y;
                if (!dragHoriz && Math.Abs(dx) > 6 && Math.Abs(dx) > Math.Abs(dy))
                {
                    dragHoriz = true;
                    dragHorizRow = downIdx;
                    Anim.Cancel(Anim.K(hr, "cpage"));
                    Capture = true;
                }
                if (dragHoriz && dragHorizRow == downIdx)
                {
                    if (hr.IsChipRow || hr.IsCardShelf)
                    {
                        hr.ScrollX = Math.Max(0f, Math.Min(hr.MaxScrollX, dragStartScrollX - dx));
                        Invalidate();
                    }
                    else
                    {
                        int stride = Math.Max(180, hr.PageStride > 0 ? hr.PageStride : (Width - BarW() - 28));
                        int maxP = Math.Max(1, hr.PageCount);
                        float newPos = dragStartPagePos - (float)dx / stride;
                        newPos = Math.Max(0f, Math.Min(maxP - 1f, newPos));
                        hr.AnimPagePos = newPos;
                        hr.ScrollX = newPos * stride;
                        Invalidate();
                    }
                    return;
                }
            }
        }
        UpdateHover(e.Location);
        base.OnMouseMove(e);
    }

    void PopHeart(int idx)
    {
        popIdx = idx;
        Anim.Run(Anim.K(this, "pop"), 0f, 1f, 380, Anim.Linear, delegate(float v) { popT = v; Invalidate(); },
                 delegate { popIdx = -1; Invalidate(); });
    }

    void StartRipple(int idx, int x, int y)
    {
        Ripple r = new Ripple();
        r.Idx = idx;
        r.X = x;
        r.Y = y - (tops[idx] - scroll);
        ripples.Add(r);
        Anim.Run(Anim.K(r, "rip"), 0f, 1f, 520, Anim.Out, delegate(float v) { r.T = v; Invalidate(); },
                 delegate { ripples.Remove(r); Invalidate(); });
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (e.Button == MouseButtons.Left)
        {
            if (Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero && heroBackRect.Contains(e.Location))
            {
                if (HeroBackClicked != null) HeroBackClicked();
                return;
            }
            if (ShowShuffleFab && fabShuffleRect.Contains(e.Location))
            {
                if (ShuffleFabClicked != null) ShuffleFabClicked();
                return;
            }
            if (contentH > Height && e.X >= Width - 13)
            {
                Rectangle th = BarThumb();
                dragBar = true;
                ShowFloatingBar();
                if (e.Y >= th.Y && e.Y <= th.Bottom) dragOff = e.Y - th.Y;
                else
                {
                    int pad = 4;
                    int trackH = Math.Max(40, Height - pad * 2);
                    dragOff = th.Height / 2;
                    int range = Math.Max(1, trackH - th.Height);
                    Anim.Cancel(Anim.K(this, "scroll"));
                    scroll = (int)((long)(e.Y - pad - dragOff) * (contentH - Height) / range);
                    ClampScroll();
                    Invalidate();
                }
                return;
            }
            int idx = IndexAt(e.Y + scroll);
            downIdx = idx;
            downPt = e.Location;
            downKind = 0;
            dragHoriz = false;
            dragHorizRow = -1;
            if (idx >= 0)
            {
                sel = idx;
                Row curR = Rows[idx];
                dragStartScrollX = curR.ScrollX;
                dragStartPagePos = curR.AnimPagePos;
                dragStartPage = curR.PageIndex;
                if (curR.DotBounds != null)
                {
                    for (int d = 0; d < curR.DotBounds.Length; d++)
                    {
                        if (curR.DotBounds[d].Contains(e.Location))
                        {
                            AnimateCarouselToPage(curR, d);
                            downKind = 2;
                            return;
                        }
                    }
                }
                if (Rows[idx].Banner && Rows[idx].Hero)
                {
                    if (heroShuffleRect.Contains(e.Location) || heroPlayRect.Contains(e.Location) || heroSubRect.Contains(e.Location))
                    {
                        downKind = 5;
                        Invalidate();
                        return;
                    }
                }
                if (Rows[idx].Banner && Rows[idx].Link) downKind = 3;
                else if (Rows[idx].IsButton) downKind = 4;
                else if (Rows[idx].IsCardShelf || Rows[idx].IsCardGrid) downKind = 6;
                else if (Rows[idx].IsChipRow) downKind = 7;
                else if (Rows[idx].IsSpeedDial) downKind = 8;
                else if (Rows[idx].IsDailyDiscover) downKind = 9;
                else if (Rows[idx].IsMoodGrid) downKind = 10;
                else if (Rows[idx].IsAutoPlaylistRow) downKind = 11;
                else if (Rows[idx].IsQuickPicksGrid) downKind = 12;
                else if (Rows[idx].IsHeader && Rows[idx].PlayAllClicked != null && Rows[idx].PlayAllBounds.Contains(e.Location)) downKind = 13;
                else if (Rows[idx].IsHeader && Rows[idx].HeaderClicked != null) downKind = 17;
                else if (Rows[idx].IsSearchSuggestion) downKind = 14;
                else if (Rows[idx].IsYTItem) downKind = 15;
                else if (Rows[idx].IsAboutRow && NeedsAboutToggle(Rows[idx])) downKind = 16;
                else if (Rows[idx].IsAlbumHeader) downKind = 18;
                else if (Rows[idx].T != null)
                {
                    if (MoreRect(idx).Contains(e.Location))
                    {
                        downKind = 2;
                        Rectangle mr = MoreRect(idx);
                        if (MoreClicked != null) MoreClicked(idx, new Point(mr.X + mr.Width / 2, mr.Y + mr.Height));
                    }
                    else if (HeartRect(idx).Contains(e.Location))
                    {
                        downKind = 2;
                        PopHeart(idx);
                        if (HeartClicked != null) HeartClicked(idx);
                    }
                    else if (HasDl(idx) && DlRect(idx).Contains(e.Location))
                    {
                        downKind = 2;
                        if (DownloadClicked != null) DownloadClicked(idx);
                    }
                    else
                    {
                        float dummyEnd;
                        ArtistHit hitTok;
                        if (HitArtistHitList(ArtistHitsForRow(idx, out dummyEnd), e.Location, out hitTok) >= 0)
                        {
                            downKind = 1;
                            downArtistHit = hitTok;
                        }
                        else StartRipple(idx, e.X, e.Y);
                    }
                }
                Invalidate();
            }
        }
        else if (e.Button == MouseButtons.Right)
        {
            int idx = IndexAt(e.Y + scroll);
            if (idx >= 0)
            {
                sel = idx;
                Invalidate();
                if (ContextRequested != null) ContextRequested(idx, e.Location);
            }
        }
        base.OnMouseDown(e);
    }

    // one click on a song starts it (like a streaming app); a click on the artist name opens the artist
    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool wasDrag = dragBar;
        dragBar = false;
        if (wasDrag && !hoverBar && contentH > Height)
        {
            barHideTimer.Stop();
            barHideTimer.Start();
            Invalidate();
        }
        if (dragHoriz)
        {
            int dx = e.X - downPt.X;
            if (dragHorizRow >= 0 && dragHorizRow < Rows.Count)
            {
                Row hr = Rows[dragHorizRow];
                if (!hr.IsChipRow && !hr.IsCardShelf)
                {
                    int maxP = Math.Max(1, hr.PageCount);
                    int targetPage = dragStartPage;
                    if (dx < -26) targetPage = Math.Min(maxP - 1, dragStartPage + 1);
                    else if (dx > 26) targetPage = Math.Max(0, dragStartPage - 1);
                    else targetPage = Math.Max(0, Math.Min(maxP - 1, (int)Math.Round(hr.AnimPagePos)));
                    AnimateCarouselToPage(hr, targetPage);
                }
            }
            dragHoriz = false;
            dragHorizRow = -1;
            Capture = false;
            downIdx = -1;
            Invalidate();
            base.OnMouseUp(e);
            return;
        }
        if (!wasDrag && e.Button == MouseButtons.Left && downIdx >= 0 && downKind != 2)
        {
            int idx = IndexAt(e.Y + scroll);
            if (downKind == 5 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].Banner && Rows[idx].Hero)
            {
                downIdx = -1;
                if (heroSubRect.Contains(e.Location))
                {
                    artistSubscribed = !artistSubscribed;
                    Invalidate();
                    return;
                }
                if (heroShuffleRect.Contains(e.Location))
                {
                    if (BannerShuffleClicked != null) BannerShuffleClicked();
                    return;
                }
                if (heroPlayRect.Contains(e.Location))
                {
                    if (BannerPlayClicked != null) BannerPlayClicked();
                    return;
                }
                return;
            }
            if (downKind == 12 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsQuickPicksGrid)
            {
                downIdx = -1;
                Row qpr = Rows[idx];
                if (qpr.QuickPickMoreBounds != null && qpr.QuickPickMoreClicked != null)
                {
                    for (int k = 0; k < qpr.QuickPickMoreBounds.Length && k < qpr.QuickPickTracks.Count; k++)
                    {
                        if (qpr.QuickPickMoreBounds[k].Contains(e.Location))
                        {
                            qpr.QuickPickMoreClicked(qpr.QuickPickTracks[k], e.Location);
                            return;
                        }
                    }
                }
                if (qpr.QuickPickBounds != null && qpr.QuickPickClicked != null)
                {
                    for (int k = 0; k < qpr.QuickPickBounds.Length && k < qpr.QuickPickTracks.Count; k++)
                    {
                        if (qpr.QuickPickBounds[k].Contains(e.Location))
                        {
                            qpr.QuickPickClicked(qpr.QuickPickTracks[k]);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 13 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsHeader)
            {
                downIdx = -1;
                if (Rows[idx].PlayAllBounds.Contains(e.Location) && Rows[idx].PlayAllClicked != null)
                    Rows[idx].PlayAllClicked();
                return;
            }
            if (downKind == 14 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsSearchSuggestion)
            {
                downIdx = -1;
                Row sgr = Rows[idx];
                if (sgr.IsHistorySuggestion && sgr.SuggestionDeleteBounds.Contains(e.Location))
                {
                    if (sgr.SuggestionDeleteClicked != null) sgr.SuggestionDeleteClicked(sgr.SuggestionText);
                    return;
                }
                if (sgr.SuggestionFillBounds.Contains(e.Location))
                {
                    if (sgr.SuggestionFillClicked != null) sgr.SuggestionFillClicked(sgr.SuggestionText);
                    return;
                }
                if (sgr.SuggestionClicked != null) sgr.SuggestionClicked(sgr.SuggestionText);
                return;
            }
            if (downKind == 15 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsYTItem)
            {
                downIdx = -1;
                Row ytr = Rows[idx];
                if (ytr.YTItemClicked != null && ytr.YTItem != null) ytr.YTItemClicked(ytr.YTItem);
                return;
            }
            if (downKind == 17 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsHeader)
            {
                downIdx = -1;
                if (Rows[idx].HeaderClicked != null)
                    Rows[idx].HeaderClicked();
                return;
            }
            if (downKind == 16 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsAboutRow)
            {
                downIdx = -1;
                Row abr = Rows[idx];
                abr.AboutExpanded = !abr.AboutExpanded;
                float fromA = abr.AboutExpandAnim;
                float toA = abr.AboutExpanded ? 1f : 0f;
                Anim.Run(Anim.K(abr, "about"), fromA, toA, 260, Anim.InOut, delegate(float v)
                {
                    abr.AboutExpandAnim = v;
                    RecalcTops();
                    Invalidate();
                }, delegate
                {
                    abr.AboutExpandAnim = toA;
                    RecalcTops();
                    Invalidate();
                });
                return;
            }
            if (downKind == 8 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsSpeedDial)
            {
                downIdx = -1;
                Row sr = Rows[idx];
                if (sr.RandomizeBounds.Contains(e.Location))
                {
                    if (sr.RandomizeClicked != null) sr.RandomizeClicked();
                    return;
                }
                if (sr.SpeedDialArtistBounds != null && sr.SpeedDialArtistClicked != null && sr.SpeedDialArtists != null)
                {
                    for (int k = 0; k < sr.SpeedDialArtistBounds.Length && k < sr.SpeedDialArtists.Count; k++)
                    {
                        if (sr.SpeedDialArtistBounds[k].Contains(e.Location))
                        {
                            sr.SpeedDialArtistClicked(sr.SpeedDialArtists[k]);
                            return;
                        }
                    }
                }
                if (sr.SpeedDialBounds != null && sr.SpeedDialClicked != null)
                {
                    for (int k = 0; k < sr.SpeedDialBounds.Length && k < sr.SpeedDialTracks.Count; k++)
                    {
                        if (sr.SpeedDialBounds[k].Contains(e.Location))
                        {
                            sr.SpeedDialClicked(sr.SpeedDialTracks[k]);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 9 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsDailyDiscover)
            {
                downIdx = -1;
                Row dr = Rows[idx];
                if (dr.DiscoverItems != null && dr.DiscoverItems.Count > 0)
                {
                    int actIdx = Math.Max(0, Math.Min(dr.DiscoverItems.Count - 1, dr.PageIndex));
                    for (int k = 0; k < dr.DiscoverItems.Count; k++)
                    {
                        DailyDiscoverItem ddi = dr.DiscoverItems[k];
                        if (ddi.Bounds.Contains(e.Location))
                        {
                            if (k != actIdx)
                            {
                                AnimateCarouselToPage(dr, k);
                                return;
                            }
                            if (dr.DiscoverClicked != null && ddi.Song != null)
                            {
                                dr.DiscoverClicked(ddi.Song);
                                return;
                            }
                        }
                    }
                }
                return;
            }
            if (downKind == 10 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsMoodGrid)
            {
                downIdx = -1;
                Row mr = Rows[idx];
                if (mr.MoodBounds != null && mr.MoodClicked != null && mr.MoodItems != null)
                {
                    for (int k = 0; k < mr.MoodBounds.Length && k < mr.MoodItems.Count; k++)
                    {
                        if (mr.MoodBounds[k].Contains(e.Location))
                        {
                            mr.MoodClicked(mr.MoodItems[k]);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 11 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsAutoPlaylistRow)
            {
                downIdx = -1;
                Row ar = Rows[idx];
                if (ar.AutoPlaylistClicked != null && ar.AutoPlaylists != null)
                {
                    foreach (AutoPlaylistCard apc in ar.AutoPlaylists)
                    {
                        if (apc.Bounds.Contains(e.Location))
                        {
                            ar.AutoPlaylistClicked(apc.FilterIdx);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 7 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsChipRow)
            {
                downIdx = -1;
                Row chr = Rows[idx];
                if (chr.ChipBounds != null && chr.ChipClicked != null)
                {
                    for (int k = 0; k < chr.ChipBounds.Length; k++)
                    {
                        if (chr.ChipBounds[k].Contains(e.Location))
                        {
                            chr.ChipClicked(k);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 18 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsAlbumHeader)
            {
                downIdx = -1;
                Row alr = Rows[idx];
                if (alr.AlbumBookmarkBounds.Contains(e.Location))
                {
                    if (alr.AlbumBookmarkClicked != null) alr.AlbumBookmarkClicked();
                    Invalidate();
                    return;
                }
                if (alr.AlbumPlayBounds.Contains(e.Location))
                {
                    if (alr.AlbumPlayClicked != null) alr.AlbumPlayClicked();
                    return;
                }
                if (alr.AlbumMoreBounds.Contains(e.Location))
                {
                    if (alr.AlbumMoreClicked != null) alr.AlbumMoreClicked(e.Location);
                    return;
                }
                ArtistHit albHit;
                if (HitArtistHitList(alr.AlbumArtistHits, e.Location, out albHit) >= 0)
                {
                    if (SpecificArtistClicked != null) SpecificArtistClicked(albHit.Name, albHit.BrowseId);
                    else if (alr.AlbumArtistClicked != null) alr.AlbumArtistClicked();
                    return;
                }
                if (alr.AlbumArtistBounds.Contains(e.Location))
                {
                    if (alr.AlbumArtistClicked != null) alr.AlbumArtistClicked();
                    return;
                }
                return;
            }
            if (downKind == 6 && idx == downIdx && idx >= 0 && idx < Rows.Count && (Rows[idx].IsCardShelf || Rows[idx].IsCardGrid))
            {
                downIdx = -1;
                Row cr = Rows[idx];
                foreach (ShelfCard sc in cr.Cards)
                {
                    if (sc.PlayBounds.Contains(e.Location) && CardPlayClicked != null)
                    {
                        CardPlayClicked(sc);
                        return;
                    }
                    if (sc.Bounds.Contains(e.Location))
                    {
                        if (CardActivated != null) CardActivated(sc);
                        return;
                    }
                }
                return;
            }
            if (downKind == 4 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsButton)
            {
                downIdx = -1;
                if (Rows[idx].ActionClicked != null) Rows[idx].ActionClicked();
                return;
            }
            if (downKind == 3 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].Banner)
            {
                downIdx = -1;
                if (ArtistClicked != null) ArtistClicked(idx);
            }
            else if (idx == downIdx && idx < Rows.Count && Rows[idx].T != null &&
                Math.Abs(e.X - downPt.X) < 8 && Math.Abs(e.Y - downPt.Y) < 8)
            {
                if (downKind == 1)
                {
                    downIdx = -1;
                    if (!string.IsNullOrEmpty(downArtistHit.Name) && SpecificArtistClicked != null)
                        SpecificArtistClicked(downArtistHit.Name, downArtistHit.BrowseId);
                    else if (ArtistClicked != null)
                        ArtistClicked(idx);
                    downArtistHit = new ArtistHit();
                }
                else
                {
                    bool dup = idx == lastActIdx && (DateTime.Now - lastActTime).TotalMilliseconds < 500;
                    if (!dup)
                    {
                        lastActIdx = idx;
                        lastActTime = DateTime.Now;
                        downIdx = -1;
                        if (Activated != null) Activated(idx);
                    }
                }
            }
        }
        downIdx = -1;
        base.OnMouseUp(e);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int idx = IndexAt(e.Y + scroll);
            if (idx >= 0 && Rows[idx].IsHeader && Activated != null) Activated(idx);
        }
        base.OnMouseDoubleClick(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Enter ||
            keyData == Keys.PageUp || keyData == Keys.PageDown) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Down) MoveSel(1);
        else if (e.KeyCode == Keys.Up) MoveSel(-1);
        else if (e.KeyCode == Keys.Enter) { if (sel >= 0 && Activated != null) Activated(sel); }
        else if (e.KeyCode == Keys.PageDown) SmoothTo(scrollTarget + (int)(Height * 0.9));
        else if (e.KeyCode == Keys.PageUp) SmoothTo(scrollTarget - (int)(Height * 0.9));
        base.OnKeyDown(e);
    }

    void MoveSel(int d)
    {
        int i = sel;
        do { i += d; } while (i >= 0 && i < Rows.Count && Rows[i].IsHeader);
        if (i < 0 || i >= Rows.Count) return;
        sel = i;
        int top = tops[i], bottom = tops[i + 1];
        if (top < scrollTarget) SmoothTo(top);
        else if (bottom > scrollTarget + Height) SmoothTo(bottom - Height);
        Invalidate();
    }

    // ------------------------------------------------------------ painting
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Bg);
        sawShimmer = false;

        if (Rows.Count == 0)
        {
            if (skeleton) DrawSkeleton(g, 0);
            else Txt.Draw(g, EmptyText, Theme.HeadFont, Theme.Muted, new RectangleF(20, 0, Width - 40, Math.Min(Height, 300)), 1);
            if (paintedShimmer) { paintedShimmer = false; UpdateTimer(); }
            return;
        }

        bool hasHero = Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero;
        GraphicsState enterGs = null;
        if (enterAnim < 0.999f)
        {
            enterGs = g.Save();
            if (!hasHero) g.TranslateTransform(0f, (1f - enterAnim) * 14f);
        }

        int first = IndexAt(scroll);
        if (first < 0) first = 0;
        for (int i = first; i < Rows.Count && tops[i] - scroll < Height; i++)
        {
            int y = tops[i] - scroll;
            DrawRow(g, i, y);
        }

        if (skeleton) DrawSkeleton(g, tops[Rows.Count] - scroll);
        if (NearEnd != null && Rows.Count > 0 && nearEndFor != Rows.Count && scroll + Height >= contentH - 500)
        {
            nearEndFor = Rows.Count;
            BeginInvoke(NearEnd);
        }

        if (enterGs != null)
        {
            g.Restore(enterGs);
            int fadeA = Math.Max(0, Math.Min(255, (int)Math.Round(225f * (1f - enterAnim))));
            if (fadeA > 0)
            {
                using (SolidBrush fadeB = new SolidBrush(Color.FromArgb(fadeA, Theme.Bg)))
                    g.FillRectangle(fadeB, ClientRectangle);
            }
        }

        // Floating Shuffle FAB on History / Stats
        if (ShowShuffleFab)
        {
            int rightMargin = 20;
            int shufSize = 54;
            fabShuffleRect = new Rectangle(Width - rightMargin - shufSize, Height - shufSize - 16, shufSize, shufSize);

            Point mouse = PointToClient(Cursor.Position);
            bool hotShuf = fabShuffleRect.Contains(mouse) && !dragBar;

            using (GraphicsPath sp = Gfx.Round(fabShuffleRect, 16))
            using (SolidBrush sb = new SolidBrush(hotShuf ? Color.FromArgb(92, 96, 126) : Color.FromArgb(72, 76, 102)))
                g.FillPath(sb, sp);
            Ico.Draw(g, IK.Shuffle, new RectangleF(fabShuffleRect.X + 15, fabShuffleRect.Y + 15, 24, 24), Color.FromArgb(228, 230, 255));
        }
        else
        {
            fabShuffleRect = Rectangle.Empty;
        }

        // Top-left Back Icon overlay on full-screen Artist Hero page (01:06 - 01:32 in video & ArtistScreen.kt: ONLY '<-' on top-left, no top-right icons!)
        if (Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero)
        {
            heroBackRect = new Rectangle(10, 10, 36, 36);
            Point mouse = PointToClient(Cursor.Position);
            bool hotBack = heroBackRect.Contains(mouse) && !dragBar;
            if (scroll > 190)
            {
                int topAlpha = Math.Min(255, (scroll - 190) * 4);
                GraphicsState tgs = g.Save();
                g.PixelOffsetMode = PixelOffsetMode.Half;
                using (SolidBrush topBarBrush = new SolidBrush(Color.FromArgb(topAlpha, Theme.Bg)))
                    g.FillRectangle(topBarBrush, new Rectangle(-1, -1, Width + 2, 57));
                using (LinearGradientBrush topEdge = new LinearGradientBrush(
                    new Point(0, 55), new Point(0, 67),
                    Color.FromArgb(topAlpha, Theme.Bg), Color.FromArgb(0, Theme.Bg)))
                {
                    topEdge.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(topEdge, new Rectangle(-1, 55, Width + 2, 12));
                }
                g.Restore(tgs);
                Txt.Draw(g, Rows[0].Head ?? "", Theme.BigTitle, Color.FromArgb(topAlpha, Theme.Text),
                         new RectangleF(heroBackRect.Right + 6, 11, Width - heroBackRect.Right - 24, 32), 0);
            }
            Ico.Draw(g, IK.Back, new RectangleF(heroBackRect.X + 7, heroBackRect.Y + 7, 22, 22),
                     hotBack ? Color.White : Color.FromArgb(205, 210, 226));
        }
        else
        {
            heroBackRect = Rectangle.Empty;
        }

        // Floating overlay scrollbar (never reserves layout space)
        if (contentH > Height && barAlpha > 0.01f)
        {
            Rectangle th = BarThumb();
            int a = Math.Max(0, Math.Min(255, (int)Math.Round((dragBar ? 190 : (hoverBar ? 155 : 110)) * barAlpha)));
            using (GraphicsPath p = Gfx.Round(th, Math.Max(2, th.Width / 2)))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                g.FillPath(b, p);
        }
        if (sawShimmer != paintedShimmer)
        {
            paintedShimmer = sawShimmer;
            UpdateTimer();
        }
    }

    // 1:1 port of Metrolist ShimmerHost + ListItemPlaceHolder / GridItemPlaceHolder (00:02-00:03, 00:12, 00:26 in video)
    void DrawSkeleton(Graphics g, int y0)
    {
        double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
        if (SkeletonGrid)
        {
            int bw = BarW();
            int availW, cols, gap, cardW, artH;
            GetGridMetrics(false, out availW, out cols, out gap, out cardW, out artH);
            int startX = 16;
            int rowStride = cardW + 54;
            for (int r = 0; r < 3; r++)
            {
                int cy = y0 + 8 + r * rowStride;
                if (cy > Height) break;
                for (int c = 0; c < cols; c++)
                {
                    int cx = startX + c * (cardW + gap);
                    Shimmer(g, new Rectangle(cx, cy, cardW, cardW), 10, ph, r * cols + c);
                    Shimmer(g, new Rectangle(cx, cy + cardW + 10, (int)(cardW * 0.78), 14), 4, ph, r * cols + c);
                    Shimmer(g, new Rectangle(cx, cy + cardW + 28, (int)(cardW * 0.48), 12), 4, ph, r * cols + c);
                }
            }
            return;
        }
        int rows = Math.Max(3, Math.Min(12, (Height - y0) / TrackH + 1));
        for (int r = 0; r < rows; r++)
        {
            int y = y0 + r * TrackH + 2;
            if (y > Height) break;
            Shimmer(g, new Rectangle(16, y + (TrackH - 48) / 2, 48, 48), 6, ph, r);
            Shimmer(g, new Rectangle(76, y + 11, Math.Max(140, Width - 150), 15), 4, ph, r);
            Shimmer(g, new Rectangle(76, y + 31, Math.Max(100, Width - 210), 13), 4, ph, r);
        }
    }

    void Shimmer(Graphics g, Rectangle rc, int rad, double ph, int row)
    {
        double wave = 0.5 + 0.5 * Math.Sin(ph - rc.X / 140.0 - row * 0.45);
        Color c = Util.Lerp(Theme.SurfaceHigh, Theme.SurfaceTop, wave);
        using (GraphicsPath p = Gfx.Round(rc, rad))
        using (SolidBrush b = new SolidBrush(c))
            g.FillPath(b, p);
    }

    void DrawEq(Graphics g, Rectangle art)
    {
        double t = sw.ElapsedMilliseconds / 1000.0;
        float bw = 4f, gap = 3f, total = 3 * bw + 2 * gap;
        float x0 = art.X + (art.Width - total) / 2f, baseY = art.Y + art.Height / 2f + 9f;
        using (SolidBrush b = new SolidBrush(Theme.Accent))
            for (int k = 0; k < 3; k++)
            {
                float h = 5f + 13f * (float)(0.5 + 0.5 * Math.Sin(t * (5.0 + k * 1.7) + k * 1.9));
                g.FillRectangle(b, x0 + k * (bw + gap), baseY - h, bw, h);
            }
    }

    void DrawSpinner(Graphics g, RectangleF rc, float width, Color col, int trackAlpha)
    {
        float ang = (float)((sw.ElapsedMilliseconds * 0.5) % 360.0);
        using (Pen tr = new Pen(Color.FromArgb(trackAlpha, 255, 255, 255), width)) g.DrawEllipse(tr, rc);
        using (Pen p = new Pen(col, width))
        {
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            g.DrawArc(p, rc, ang, 100f);
        }
    }

    static readonly Font BannerFont = new Font("Segoe UI", 17f, FontStyle.Regular);
    static readonly Font HeroFont = new Font("Segoe UI", 21f, FontStyle.Regular);
    static readonly Font NavTitleFont = new Font("Segoe UI", 14.5f, FontStyle.Regular);
    static readonly Font AlbumTitleFont = new Font("Segoe UI", 15f, FontStyle.Regular);

    void DrawArtistPlaceholderCircle(Graphics g, Rectangle rc)
    {
        using (SolidBrush sb = new SolidBrush(Theme.SurfaceHigh))
            g.FillEllipse(sb, rc);
        int icoSz = Math.Max(18, Math.Min(44, (int)Math.Round(rc.Width * 0.42)));
        Ico.Draw(g, IK.Person, new RectangleF(rc.X + (rc.Width - icoSz) / 2f, rc.Y + (rc.Height - icoSz) / 2f, icoSz, icoSz), Theme.Muted);
    }

    // 1:1 port of Metrolist ArtistScreen.kt Header (screenshot_2.png) & Search Artist Card
    void DrawBanner(Graphics g, Row r, int i, int y)
    {
        float ha = i < rowHover.Length ? rowHover[i] : 0f;
        int bw = BarW();
        Bitmap img = r.ImgKey != null ? (r.Hero ? ArtLoader.GetHero(r.ImgKey) : ArtLoader.GetThumb(r.ImgKey)) : null;

        if (r.Hero)
        {
            int heroW = Math.Max(100, Width - bw);
            Rectangle heroBounds = new Rectangle(0, y, heroW, HeroH);
            GraphicsState heroClip = g.Save();
            g.SetClip(heroBounds, CombineMode.Intersect);
            using (SolidBrush bgBrush = new SolidBrush(Theme.Bg))
                g.FillRectangle(bgBrush, heroBounds);

            // 1. Full-screen HD edge-to-edge Artist Artwork starting at Y=0 fading smoothly into pure black (01:06 - 01:32 in video)
            int artH = 332;
            Rectangle artDest = new Rectangle(0, y, heroW, artH);
            if (img != null)
            {
                Gfx.DrawRoundImage(g, img, new Rectangle(-1, y - 1, heroW + 2, artH + 2), 0);
            }
            else if (r.ImgPending || (!string.IsNullOrEmpty(r.ImgKey) && ArtLoader.IsHeroLoading(r.ImgKey)))
            {
                sawShimmer = true;
                double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                Shimmer(g, artDest, 0, ph, 0);
            }
            else
            {
                using (SolidBrush sb = new SolidBrush(Theme.SurfaceHigh))
                    g.FillRectangle(sb, artDest);
                Ico.Draw(g, IK.Person, new RectangleF(heroW / 2f - 36, y + artH / 2f - 36, 72, 72), Theme.Muted);
            }

            // Use Half pixel offset across gradients so no 0.5px image edge bleeds at left/bottom boundaries
            g.PixelOffsetMode = PixelOffsetMode.Half;

            // Subtle top scrim so the top-left '<-' back arrow is always crisp over bright HD artist photos
            using (LinearGradientBrush topScrim = new LinearGradientBrush(
                new Point(0, artDest.Top - 1),
                new Point(0, artDest.Top + 69),
                Color.FromArgb(115, 0, 0, 0),
                Color.FromArgb(0, 0, 0, 0)))
            {
                topScrim.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(topScrim, new Rectangle(-1, artDest.Top, heroW + 2, 68));
            }

            // Smooth vertical gradient fade to Theme.Bg across lower half of artist image
            int fadeH = 160;
            using (LinearGradientBrush vgb = new LinearGradientBrush(
                new Point(0, artDest.Bottom - fadeH),
                new Point(0, artDest.Bottom + 2),
                Color.FromArgb(0, Theme.Bg),
                Theme.Bg))
            {
                vgb.WrapMode = WrapMode.TileFlipXY;
                g.FillRectangle(vgb, new Rectangle(-1, artDest.Bottom - fadeH, heroW + 2, fadeH + 1));
            }
            using (SolidBrush botFill = new SolidBrush(Theme.Bg))
                g.FillRectangle(botFill, new Rectangle(-1, artDest.Bottom - 2, heroW + 2, Math.Max(10, HeroH - artH + 6)));

            g.PixelOffsetMode = PixelOffsetMode.Default;

            // 2. Bold Artist Name on left (01:08 in video: "Aimer")
            int leftX = 18;
            int titleY = artDest.Bottom - 26;
            Txt.Draw(g, r.Head ?? "", HeroFont, Color.White, new RectangleF(leftX, titleY, heroW - 36, 38), 0);

            // 3. Action Row below Artist Name (01:08 & 01:29 -> 01:30 in video):
            //    Left: Red-tinted pill [ Subscribe ] when unsubscribed, Outlined pill [ Subscribed ] when subscribed
            //    Center: Outlined pill [ ((•)) Radio ]
            //    Right: Light-blue circular [ 🔀 ] Shuffle button (48x48, #9CCBFB)
            int btnY = titleY + 46;
            Point mouse = PointToClient(Cursor.Position);

            heroSubRect = new Rectangle(leftX, btnY, 108, 38);
            bool hoverSub = heroSubRect.Contains(mouse) && !dragBar;
            using (GraphicsPath gp = Gfx.Round(heroSubRect, 19))
            {
                if (!artistSubscribed)
                {
                    using (SolidBrush sb = new SolidBrush(hoverSub ? Color.FromArgb(62, 30, 36) : Color.FromArgb(42, 23, 27)))
                        g.FillPath(sb, gp);
                    using (Pen bp = new Pen(Color.FromArgb(95, 255, 180, 171), 1.2f))
                        g.DrawPath(bp, gp);
                }
                else
                {
                    if (hoverSub)
                    {
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(40, Theme.Accent)))
                            g.FillPath(sb, gp);
                    }
                    using (Pen bp = new Pen(Color.FromArgb(110, 114, 132), 1.2f))
                        g.DrawPath(bp, gp);
                }
            }
            Txt.Draw(g, artistSubscribed ? "Subscribed" : "Subscribe", Theme.SmallBold,
                     artistSubscribed ? Color.FromArgb(214, 216, 240) : Color.FromArgb(255, 180, 171), heroSubRect, 1);

            heroPlayRect = new Rectangle(heroSubRect.Right + 12, btnY, 102, 38);
            bool hoverRadio = heroPlayRect.Contains(mouse) && !dragBar;
            using (GraphicsPath gp = Gfx.Round(heroPlayRect, 19))
            {
                if (hoverRadio)
                {
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(40, Theme.Accent)))
                        g.FillPath(sb, gp);
                }
                using (Pen bp = new Pen(Color.FromArgb(110, 114, 132), 1.2f))
                    g.DrawPath(bp, gp);
            }
            Ico.Draw(g, IK.Radio, new RectangleF(heroPlayRect.X + 16, btnY + 10, 18, 18), Color.FromArgb(214, 216, 240));
            Txt.Draw(g, "Radio", Theme.SmallBold, Color.FromArgb(214, 216, 240), new RectangleF(heroPlayRect.X + 38, btnY, 56, 38), 0);

            heroShuffleRect = new Rectangle(heroW - 18 - 48, btnY - 5, 48, 48);
            bool hoverShuf = heroShuffleRect.Contains(mouse) && !dragBar;
            using (SolidBrush sb = new SolidBrush(hoverShuf ? Color.FromArgb(182, 222, 255) : Color.FromArgb(156, 203, 251)))
                g.FillEllipse(sb, heroShuffleRect);
            Ico.Draw(g, IK.Shuffle, new RectangleF(heroShuffleRect.X + 13, heroShuffleRect.Y + 13, 22, 22), Color.FromArgb(18, 30, 48));

            g.Restore(heroClip);
            return;
        }

        // Clean YouTube Music artist card on Search results: circular avatar, hover feedback, verified badge
        Rectangle rc = new Rectangle(12, y + 4, Math.Max(100, Width - 24 - bw), BannerH - 8);
        if (ha > 0.01f)
        {
            using (GraphicsPath gp = Gfx.Round(rc, 12))
            using (SolidBrush hb = new SolidBrush(Util.Lerp(Theme.Bg, Theme.SurfaceHigh, ha * 0.65f)))
                g.FillPath(hb, gp);
        }
        int avs = 108;
        Rectangle av = new Rectangle(rc.X + 16, rc.Y + (rc.Height - avs) / 2, avs, avs);
        if (img != null)
        {
            Gfx.DrawRoundImage(g, img, av, Theme.RPill);
        }
        else if (r.ImgPending || (!string.IsNullOrEmpty(r.ImgKey) && ArtLoader.IsLoading(r.ImgKey)))
        {
            sawShimmer = true;
            double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
            Shimmer(g, av, Theme.RPill, ph, i);
        }
        else
        {
            DrawArtistPlaceholderCircle(g, av);
        }
        if (ha > 0.05f)
        {
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(28 * ha), 255, 255, 255)))
                Gfx.FillRoundF(g, new RectangleF(av.X - 0.35f, av.Y - 0.35f, av.Width + 0.7f, av.Height + 0.7f), Theme.RPill, sb);
        }

        float tx = av.Right + 26, tw = Math.Max(40, rc.Right - tx - 20);
        float ty = rc.Y + (rc.Height - 74) / 2f;

        // Artist Name
        float nW = Txt.Measure(r.Head ?? "", BannerFont);
        Txt.Draw(g, r.Head, BannerFont, Theme.Text, new RectangleF(tx, ty, Math.Min(tw, nW + 8), 40), 0);

        // Verified Artist Badge (Official Artist Channel music note badge)
        if (r.Verified)
        {
            float bx = tx + Math.Min(tw - 28, nW + 10);
            float by = ty + 10;
            RectangleF badgeBg = new RectangleF(bx, by, 20, 20);
            using (SolidBrush bgb = new SolidBrush(Color.FromArgb(45, Theme.Text)))
                g.FillEllipse(bgb, badgeBg);
            Ico.Draw(g, IK.Note, new RectangleF(bx + 2, by + 2, 16, 16), Theme.Text);
        }

        string sText = r.Sub ?? "";
        if (r.Verified && !sText.StartsWith("Official Artist", StringComparison.OrdinalIgnoreCase))
        {
            string cleanSub = sText.StartsWith("Artist", StringComparison.OrdinalIgnoreCase) ? sText.Substring(6).TrimStart(' ', '\u00B7', '\u2022') : sText;
                cleanSub = cleanSub.Trim(' ', '\u00B7', '\u2022');
            sText = string.IsNullOrEmpty(cleanSub) ? "Official Artist Channel" : "Official Artist  \u00B7  " + cleanSub;
        }
        Txt.Draw(g, sText, Theme.Body, Theme.Muted, new RectangleF(tx, ty + 42, tw, 22), 0);

        if (r.Link)
        {
            Txt.Draw(g, "View artist  \u203A", Theme.BodyBold, Util.Lerp(Theme.Muted, Theme.Text, ha), new RectangleF(tx, ty + 68, tw, 22), 0);
        }
    }

    // Centered 8dp circular pagination dots (HomeScreen.kt lines 1732-1758)
    void DrawPaginationDots(Graphics g, Row r, int yDots, int pageCount, int activePage)
    {
        r.PageCount = Math.Max(1, pageCount);
        if (pageCount <= 1)
        {
            r.DotBounds = new Rectangle[0];
            return;
        }
        int dotSize = 8;
        int dotGap = 8;
        int totalW = pageCount * dotSize + (pageCount - 1) * dotGap;
        int startX = (Width - BarW() - totalW) / 2;
        r.DotBounds = new Rectangle[pageCount];

        for (int p = 0; p < pageCount; p++)
        {
            int dx = startX + p * (dotSize + dotGap);
            r.DotBounds[p] = new Rectangle(dx - 4, yDots - 4, dotSize + 8, dotSize + 8);
            Color c = (p == activePage) ? Theme.Accent : Color.FromArgb(95, 142, 145, 162);
            using (SolidBrush b = new SolidBrush(c))
                g.FillEllipse(b, new RectangleF(dx, yDots, dotSize, dotSize));
        }
    }

    // 1:1 port of Metrolist AlbumScreen.kt Header (00:24 - 00:31 in video):
    // Centered 200x200 rounded-10px album cover, centered Album Title, clickable Artist Name, Year,
    // Song count + total duration ("40 songs 2:30:01"), and 3 circular buttons: [ ♡ ] [ ▶ ] [ ⋯ ]
    void DrawAlbumHeader(Graphics g, Row r, int i, int y)
    {
        int bw = BarW();
        int w = Math.Max(260, Width - bw);
        int cx = w / 2;
        Point mouse = PointToClient(Cursor.Position);
        double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;

        // 1. Centered 200x200 Album Cover
        int coverS = 196;
        Rectangle coverRect = new Rectangle(cx - coverS / 2, y + 8, coverS, coverS);
        Bitmap bmp = !string.IsNullOrEmpty(r.ImgKey) ? ArtLoader.GetHero(r.ImgKey) : null;
        if (bmp != null)
        {
            Gfx.DrawRoundImage(g, bmp, coverRect, 10);
        }
        else
        {
            Shimmer(g, coverRect, 10, ph, 0);
        }

        int curY = coverRect.Bottom + 14;

        // 2. Centered Album Title
        Txt.Draw(g, r.Head ?? "Album", AlbumTitleFont, Color.White, new RectangleF(16, curY, w - 32, 24), 1);
        curY += 24;

        // 3. Centered clickable Artist Name(s) (each artist token highlights independently on hover)
        string artName = !string.IsNullOrEmpty(r.AlbumArtist) ? r.AlbumArtist : "Artist";
        List<KeyValuePair<string, string>> albArtists = Track.SplitArtists(artName, null, r.AlbumArtistChannelId);
        float albEndX;
        r.AlbumArtistHits = Txt.LayoutArtists(albArtists, Theme.Body, 16f, curY, Math.Max(40, w - 32), 20f, true, out albEndX);
        float artW = Math.Min(w - 40, Txt.Measure(artName, Theme.Body) + 12f);
        r.AlbumArtistBounds = new Rectangle((int)(cx - artW / 2f), curY, (int)artW, 20);
        if (r.AlbumArtistHits != null && r.AlbumArtistHits.Count > 0)
        {
            ArtistHit tmpAlb;
            int hotAlbIdx = dragBar ? -1 : HitArtistHitList(r.AlbumArtistHits, mouse, out tmpAlb);
            Txt.DrawArtists(g, r.AlbumArtistHits, Theme.Body, Color.White, Theme.Accent, hotAlbIdx, true);
        }
        else
        {
            bool hotArt = r.AlbumArtistBounds.Contains(mouse) && !dragBar;
            Txt.Draw(g, artName, Theme.Body, hotArt ? Theme.Accent : Color.White, new RectangleF(16, curY, w - 32, 20), 1);
        }
        curY += 20;

        // 4. Centered Year
        if (!string.IsNullOrEmpty(r.AlbumYear))
        {
            Txt.Draw(g, r.AlbumYear, Theme.Small, Theme.Muted, new RectangleF(16, curY, w - 32, 18), 1);
            curY += 18;
        }

        // 5. Centered Song Count & Total Duration ("40 songs 2:30:01")
        if (!string.IsNullOrEmpty(r.AlbumMeta))
        {
            Txt.Draw(g, r.AlbumMeta, Theme.Small, Theme.Muted, new RectangleF(16, curY, w - 32, 18), 1);
            curY += 24;
        }
        else
        {
            curY += 12;
        }

        // 6. Centered 3 Circular Action Buttons: [ ♡ ] (44x44) + [ ▶ ] (62x62 accent) + [ ⋯ ] (44x44)
        int btnCenterY = curY + 31;
        r.AlbumPlayBounds = new Rectangle(cx - 31, btnCenterY - 31, 62, 62);
        r.AlbumBookmarkBounds = new Rectangle(r.AlbumPlayBounds.Left - 24 - 44, btnCenterY - 22, 44, 44);
        r.AlbumMoreBounds = new Rectangle(r.AlbumPlayBounds.Right + 24, btnCenterY - 22, 44, 44);

        bool hotBook = r.AlbumBookmarkBounds.Contains(mouse) && !dragBar;
        bool hotPlay = r.AlbumPlayBounds.Contains(mouse) && !dragBar;
        bool hotMore = r.AlbumMoreBounds.Contains(mouse) && !dragBar;

        using (SolidBrush bb = new SolidBrush(hotBook ? Theme.SurfaceTop : Color.FromArgb(28, 30, 38)))
            g.FillEllipse(bb, r.AlbumBookmarkBounds);
        Ico.Draw(g, r.AlbumBookmarked ? IK.HeartFill : IK.Heart,
                 new RectangleF(r.AlbumBookmarkBounds.X + 12, r.AlbumBookmarkBounds.Y + 12, 20, 20),
                 r.AlbumBookmarked ? Theme.Accent : Color.White);

        using (SolidBrush pb = new SolidBrush(hotPlay ? Color.FromArgb(186, 224, 255) : Color.FromArgb(156, 203, 251)))
            g.FillEllipse(pb, r.AlbumPlayBounds);
        Ico.Draw(g, IK.Play, new RectangleF(r.AlbumPlayBounds.X + 19, r.AlbumPlayBounds.Y + 19, 24, 24), Color.FromArgb(18, 30, 48));

        using (SolidBrush mb = new SolidBrush(hotMore ? Theme.SurfaceTop : Color.FromArgb(28, 30, 38)))
            g.FillEllipse(mb, r.AlbumMoreBounds);
        Ico.Draw(g, IK.More, new RectangleF(r.AlbumMoreBounds.X + 12, r.AlbumMoreBounds.Y + 12, 20, 20), Color.White);
    }

    // 1:1 port of Metrolist LazyRow horizontal carousel (00:08-00:11, 00:14-00:22 in video):
    // Shows ~2.45 cards across the viewport so the 3rd card peeks at the right edge, supports smooth drag & Shift+Wheel scrolling,
    // supports 16:9 widescreen cards for Videos / Live performances, and separates Play button click from Card body click!
    void DrawCardShelf(Graphics g, Row r, int i, int y)
    {
        if (r.Cards == null || r.Cards.Count == 0) return;
        int bw = BarW();
        bool isWide = r.Cards[0].IsWidescreen;
        int availW, gap, cardW, artH;
        GetShelfMetrics(isWide, out availW, out gap, out cardW, out artH);
        int cardH = artH + 50;

        int totalTrackW = r.Cards.Count * cardW + Math.Max(0, r.Cards.Count - 1) * gap;
        r.MaxScrollX = Math.Max(0, totalTrackW - availW);
        if (r.ScrollX > r.MaxScrollX) r.ScrollX = r.MaxScrollX;
        if (r.ScrollX < 0) r.ScrollX = 0;
        r.DotBounds = new Rectangle[0];

        int startX = 16;
        int scrollPx = (int)Math.Round(r.ScrollX);
        Point mouse = PointToClient(Cursor.Position);
        double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;

        GraphicsState clipState = g.Save();
        g.SetClip(new Rectangle(0, y - 2, Width - bw, cardH + 22), CombineMode.Intersect);

        for (int k = 0; k < r.Cards.Count; k++)
        {
            ShelfCard sc = r.Cards[k];
            int cx = startX + k * (cardW + gap) - scrollPx;
            Rectangle cardRect = new Rectangle(cx, y + 6, cardW, cardH);
            sc.Bounds = (cardRect.Right > 8 && cardRect.Left < Width - bw - 8) ? cardRect : Rectangle.Empty;
            sc.PlayBounds = Rectangle.Empty;
            if (cardRect.Right < 0 || cardRect.Left > Width - bw) continue;

            bool hoverCard = cardRect.Contains(mouse) && !dragBar && !dragHoriz;
            bool isArtistCircle = sc.IsCircle || (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase));

            if (hoverCard)
            {
                using (GraphicsPath hp = Gfx.Round(new Rectangle(cardRect.X - 6, cardRect.Y - 6, cardRect.Width + 12, cardRect.Height + 10), 14))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }

            Rectangle artRect = new Rectangle(cardRect.X, cardRect.Y, cardW, artH);
            int radius = isArtistCircle ? Theme.RPill : 10;
            bool hasCollage = !isArtistCircle && sc.CollageImgKeys != null && sc.CollageImgKeys.Length >= 2;
            if (hasCollage)
            {
                GraphicsState cs = g.Save();
                using (GraphicsPath cp = Gfx.Round(artRect, radius))
                {
                    g.SetClip(cp, CombineMode.Intersect);
                    int hw = cardW / 2, hh = artH / 2;
                    Rectangle[] quads = {
                        new Rectangle(artRect.X, artRect.Y, hw, hh),
                        new Rectangle(artRect.X + hw, artRect.Y, cardW - hw, hh),
                        new Rectangle(artRect.X, artRect.Y + hh, hw, artH - hh),
                        new Rectangle(artRect.X + hw, artRect.Y + hh, cardW - hw, artH - hh)
                    };
                    for (int q = 0; q < 4; q++)
                    {
                        string qKey = sc.CollageImgKeys[q % sc.CollageImgKeys.Length];
                        Bitmap qb = !string.IsNullOrEmpty(qKey) ? ArtLoader.GetThumb(qKey) : null;
                        if (qb != null)
                        {
                            float s = Math.Max((float)quads[q].Width / qb.Width, (float)quads[q].Height / qb.Height);
                            float dw = qb.Width * s, dh = qb.Height * s;
                            g.DrawImage(qb, quads[q].X + (quads[q].Width - dw) / 2f, quads[q].Y + (quads[q].Height - dh) / 2f, dw, dh);
                        }
                        else
                        {
                            using (SolidBrush qph = new SolidBrush(Theme.SurfaceHigh))
                                g.FillRectangle(qph, quads[q]);
                        }
                    }
                    using (Pen divP = new Pen(Theme.Bg, 1.5f))
                    {
                        g.DrawLine(divP, artRect.X + hw, artRect.Y, artRect.X + hw, artRect.Bottom);
                        g.DrawLine(divP, artRect.X, artRect.Y + hh, artRect.Right, artRect.Y + hh);
                    }
                }
                g.Restore(cs);
            }
            else
            {
                Bitmap thumb = !string.IsNullOrEmpty(sc.ImgKey) ? ArtLoader.GetThumb(sc.ImgKey) : null;
                if (thumb != null)
                {
                    Gfx.DrawRoundImage(g, thumb, artRect, radius);
                }
                else if (isArtistCircle)
                {
                    bool loadingArt = sc.ImgPending || (!string.IsNullOrEmpty(sc.ImgKey) && ArtLoader.IsLoading(sc.ImgKey));
                    if (loadingArt)
                    {
                        sawShimmer = true;
                        Shimmer(g, artRect, radius, ph, k);
                    }
                    else
                    {
                        DrawArtistPlaceholderCircle(g, artRect);
                    }
                }
                else
                {
                    bool loadingArt = sc.ImgPending || (!string.IsNullOrEmpty(sc.ImgKey) && ArtLoader.IsLoading(sc.ImgKey));
                    if (loadingArt)
                    {
                        sawShimmer = true;
                        Shimmer(g, artRect, radius, ph, k);
                    }
                    else
                    {
                        Gfx.DrawRoundImage(g, ArtLoader.Placeholder(sc.Title + sc.Artist), artRect, radius);
                    }
                }
            }

            if (isArtistCircle && hoverCard)
            {
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                    Gfx.FillRoundF(g, new RectangleF(artRect.X - 0.35f, artRect.Y - 0.35f, artRect.Width + 0.7f, artRect.Height + 0.7f), Theme.RPill, sb);
            }

            if (!isArtistCircle && !isWide && !hasCollage)
            {
                if (hoverCard)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(42, 0, 0, 0)))
                        Gfx.FillRoundF(g, new RectangleF(artRect.X - 0.35f, artRect.Y - 0.35f, artRect.Width + 0.7f, artRect.Height + 0.7f), radius + 0.2f, hb);
                }
                Rectangle playCircle = new Rectangle(artRect.Right - 36, artRect.Bottom - 36, 28, 28);
                sc.PlayBounds = sc.Bounds.IsEmpty ? Rectangle.Empty : playCircle;
                bool hotPlay = playCircle.Contains(mouse) && !dragBar && !dragHoriz;
                using (SolidBrush pb = new SolidBrush(hotPlay ? Theme.Accent : Color.FromArgb(205, 22, 24, 32)))
                    g.FillEllipse(pb, playCircle);
                Ico.Draw(g, IK.Play, new RectangleF(playCircle.X + 6, playCircle.Y + 6, 16, 16),
                         hotPlay ? Theme.OnAccent : Color.White);
            }

            int align = isArtistCircle ? 1 : 0;
            Rectangle titleRect = new Rectangle(cardRect.X, artRect.Bottom + 8, cardW, 18);
            Txt.Draw(g, sc.Title, Theme.BodyBold, hoverCard ? Theme.Accent : Color.White, titleRect, align);

            Rectangle subRect = new Rectangle(cardRect.X, titleRect.Bottom + 2, cardW, 16);
            Txt.Draw(g, sc.Sub, Theme.Small, Theme.Muted, subRect, align);
        }

        g.Restore(clipState);
    }

    // 1:1 port of Metrolist ArtistItemsScreen.kt LazyVerticalGrid (responsive columns & balanced card geometry)
    void DrawCardGrid(Graphics g, Row r, int i, int y)
    {
        if (r.Cards == null || r.Cards.Count == 0) return;
        int bw = BarW();
        bool isWide = r.Cards[0].IsWidescreen;
        int availW, cols, gap, cardW, artH;
        GetGridMetrics(isWide, out availW, out cols, out gap, out cardW, out artH);
        int rowStride = artH + 54;
        int startX = 16;
        Point mouse = PointToClient(Cursor.Position);
        double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;

        for (int k = 0; k < r.Cards.Count; k++)
        {
            ShelfCard sc = r.Cards[k];
            int col = k % cols;
            int row = k / cols;
            int cx = startX + col * (cardW + gap);
            int cy = y + 4 + row * rowStride;
            Rectangle cardRect = new Rectangle(cx, cy, cardW, artH + 46);
            sc.Bounds = cardRect;
            sc.PlayBounds = Rectangle.Empty;
            if (cardRect.Bottom < 0 || cardRect.Top > Height) continue;

            bool hoverCard = cardRect.Contains(mouse) && !dragBar;
            bool isArtistCircle = sc.IsCircle || (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase));

            if (hoverCard)
            {
                using (GraphicsPath hp = Gfx.Round(new Rectangle(cardRect.X - 6, cardRect.Y - 6, cardRect.Width + 12, cardRect.Height + 10), 14))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
                    g.FillPath(hb, hp);
            }

            Rectangle artRect = new Rectangle(cardRect.X, cy, cardW, artH);
            Bitmap thumb = !string.IsNullOrEmpty(sc.ImgKey) ? ArtLoader.GetThumb(sc.ImgKey) : null;
            int radius = isArtistCircle ? Theme.RPill : 10;
            if (thumb != null)
            {
                Gfx.DrawRoundImage(g, thumb, artRect, radius);
            }
            else if (isArtistCircle)
            {
                bool loadingArt = sc.ImgPending || (!string.IsNullOrEmpty(sc.ImgKey) && ArtLoader.IsLoading(sc.ImgKey));
                if (loadingArt)
                {
                    sawShimmer = true;
                    Shimmer(g, artRect, radius, ph, k);
                }
                else
                {
                    DrawArtistPlaceholderCircle(g, artRect);
                }
            }
            else
            {
                bool loadingArt = sc.ImgPending || (!string.IsNullOrEmpty(sc.ImgKey) && ArtLoader.IsLoading(sc.ImgKey));
                if (loadingArt)
                {
                    sawShimmer = true;
                    Shimmer(g, artRect, radius, ph, k);
                }
                else
                {
                    Gfx.DrawRoundImage(g, ArtLoader.Placeholder(sc.Title + sc.Artist), artRect, radius);
                }
            }

            if (isArtistCircle && hoverCard)
            {
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                    Gfx.FillRoundF(g, new RectangleF(artRect.X - 0.35f, artRect.Y - 0.35f, artRect.Width + 0.7f, artRect.Height + 0.7f), Theme.RPill, sb);
            }

            if (!isArtistCircle && !isWide)
            {
                if (hoverCard)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(42, 0, 0, 0)))
                        Gfx.FillRoundF(g, new RectangleF(artRect.X - 0.35f, artRect.Y - 0.35f, artRect.Width + 0.7f, artRect.Height + 0.7f), radius + 0.2f, hb);
                }
                Rectangle playCircle = new Rectangle(artRect.Right - 36, artRect.Bottom - 36, 28, 28);
                sc.PlayBounds = playCircle;
                bool hotPlay = playCircle.Contains(mouse) && !dragBar;
                using (SolidBrush pb = new SolidBrush(hotPlay ? Theme.Accent : Color.FromArgb(205, 22, 24, 32)))
                    g.FillEllipse(pb, playCircle);
                Ico.Draw(g, IK.Play, new RectangleF(playCircle.X + 6, playCircle.Y + 6, 16, 16),
                         hotPlay ? Theme.OnAccent : Color.White);
            }

            int align = isArtistCircle ? 1 : 0;
            Rectangle titleRect = new Rectangle(cardRect.X, artRect.Bottom + 8, cardW, 18);
            Txt.Draw(g, sc.Title, Theme.BodyBold, hoverCard ? Theme.Accent : Color.White, titleRect, align);

            Rectangle subRect = new Rectangle(cardRect.X, titleRect.Bottom + 2, cardW, 16);
            Txt.Draw(g, sc.Sub, Theme.Small, Theme.Muted, subRect, align);
        }
    }

    // 1:1 port of HomeScreen.kt SpeedDial (00:00 in video):
    // 3x3 HorizontalPager Grid of circular artist items ("Artist >") + square rounded-12px song tiles + light-blue #4E6887 Shuffle square tile!
    void DrawSpeedDial(Graphics g, Row r, int i, int y)
    {
        if (r.SpeedDialTracks == null) return;
        int bw = BarW();
        int availW, gap, tileS, rowStride;
        GetSpeedDialMetrics(out availW, out gap, out tileS, out rowStride);
        int artCount = r.SpeedDialArtists != null ? r.SpeedDialArtists.Count : 0;
        int trkCount = r.SpeedDialTracks.Count;
        int totalItems = artCount + trkCount;

        int pageCount = totalItems <= 8 ? 1 : (1 + (totalItems - 8 + 8) / 9);
        r.PageCount = pageCount;
        r.PageIndex = Math.Max(0, Math.Min(pageCount - 1, r.PageIndex));
        r.SpeedDialArtistBounds = new Rectangle[artCount];
        r.SpeedDialBounds = new Rectangle[trkCount];
        r.RandomizeBounds = Rectangle.Empty;

        Point mouse = PointToClient(Cursor.Position);
        int gridW = 3 * tileS + 2 * gap;
        int startX = (Width - bw - gridW) / 2;
        int pageStride = gridW + gap * 2;
        r.PageStride = pageStride;
        int scrollPx = (int)Math.Round(r.AnimPagePos * pageStride);

        int rowsUsed = Math.Max(1, Math.Min(3, ((totalItems + 1) + 2) / 3));
        GraphicsState clipState = g.Save();
        g.SetClip(new Rectangle(startX - 6, y - 6, gridW + 12, rowsUsed * rowStride + 12), CombineMode.Intersect);

        for (int p = 0; p < pageCount; p++)
        {
            int pageOffsetX = startX + p * pageStride - scrollPx;
            if (pageOffsetX + gridW < startX || pageOffsetX > startX + gridW) continue;

            int startIdx = p == 0 ? 0 : (8 + (p - 1) * 9);
            int maxOnPage = p == 0 ? Math.Min(8, totalItems) : Math.Min(9, totalItems - startIdx);
            int totalSlotsOnPage = p == 0 ? (maxOnPage + 1) : maxOnPage;

            for (int slot = 0; slot < totalSlotsOnPage; slot++)
            {
                int col = slot % 3;
                int row = slot / 3;
                int tx = pageOffsetX + col * (tileS + gap);
                int ty = y + 4 + row * rowStride;
                Rectangle tr = new Rectangle(tx, ty, tileS, tileS);
                bool visibleOnPage = (tr.Right > startX + 8 && tr.Left < startX + gridW - 8);

                if (p == 0 && slot == maxOnPage)
                {
                    if (visibleOnPage) r.RandomizeBounds = tr;
                    bool hotRand = visibleOnPage && tr.Contains(mouse) && !dragBar && !dragHoriz;
                    using (GraphicsPath gp = Gfx.Round(tr, 12))
                    using (SolidBrush sb = new SolidBrush(hotRand ? Color.FromArgb(92, 120, 152) : Color.FromArgb(78, 104, 135)))
                        g.FillPath(sb, gp);
                    Ico.Draw(g, IK.Shuffle, new RectangleF(tr.X + (tileS - 32) / 2f, tr.Y + (tileS - 32) / 2f, 32, 32), Color.FromArgb(228, 240, 255));
                }
                else
                {
                    int itemIdx = startIdx + slot;
                    if (itemIdx >= totalItems) continue;

                    if (itemIdx < artCount)
                    {
                        ShelfCard ac = r.SpeedDialArtists[itemIdx];
                        Rectangle fullRect = new Rectangle(tx, ty, tileS, tileS + 22);
                        if (visibleOnPage) r.SpeedDialArtistBounds[itemIdx] = fullRect;
                        bool hotArt = visibleOnPage && fullRect.Contains(mouse) && !dragBar && !dragHoriz;
                        if (hotArt)
                        {
                            using (GraphicsPath hp = Gfx.Round(new Rectangle(tx - 5, ty - 5, tileS + 10, tileS + 28), 14))
                            using (SolidBrush hb = new SolidBrush(Color.FromArgb(22, 255, 255, 255)))
                                g.FillPath(hb, hp);
                        }
                        Bitmap abmp = !string.IsNullOrEmpty(ac.ImgKey) ? ArtLoader.GetThumb(ac.ImgKey) : null;
                        if (abmp != null)
                        {
                            Gfx.DrawRoundImage(g, abmp, tr, Theme.RPill);
                        }
                        else if (ac.ImgPending || (!string.IsNullOrEmpty(ac.ImgKey) && ArtLoader.IsLoading(ac.ImgKey)))
                        {
                            sawShimmer = true;
                            double sdPh = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                            Shimmer(g, tr, Theme.RPill, sdPh, itemIdx);
                        }
                        else
                        {
                            DrawArtistPlaceholderCircle(g, tr);
                        }
                        if (hotArt)
                        {
                            using (SolidBrush sb = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
                                Gfx.FillRoundF(g, new RectangleF(tr.X - 0.35f, tr.Y - 0.35f, tr.Width + 0.7f, tr.Height + 0.7f), Theme.RPill, sb);
                        }
                        Txt.Draw(g, (ac.Title ?? "Artist") + " \u203A", Theme.SmallBold, hotArt ? Theme.Accent : Color.White,
                                 new RectangleF(tr.X, tr.Bottom + 4, tileS, 18), 1);
                    }
                    else
                    {
                        int trackIdx = itemIdx - artCount;
                        if (trackIdx >= trkCount) continue;
                        Track st = r.SpeedDialTracks[trackIdx];
                        if (visibleOnPage) r.SpeedDialBounds[trackIdx] = tr;
                        bool hot = visibleOnPage && tr.Contains(mouse) && !dragBar && !dragHoriz;
                        bool isCur = Current != null && st.Src == Current.Src;

                        Bitmap bmp = ArtLoader.GetThumb(st.Src) ?? ArtLoader.Placeholder(st.Title + st.Artist);
                        Gfx.DrawRoundImage(g, bmp, tr, 12);

                        RectangleF rf = new RectangleF(tr.X, tr.Y, tr.Width, tr.Height);
                        RectangleF rfEdge = new RectangleF(tr.X - 0.35f, tr.Y - 0.35f, tr.Width + 0.7f, tr.Height + 0.7f);
                        using (LinearGradientBrush lgb = new LinearGradientBrush(
                            new PointF(tr.X, tr.Y), new PointF(tr.X, tr.Bottom + 0.5f),
                            Color.FromArgb(0, 0, 0, 0), Color.FromArgb(228, 0, 0, 0)))
                        {
                            ColorBlend cb = new ColorBlend(3);
                            cb.Colors = new Color[] { Color.FromArgb(0, 0, 0, 0), Color.FromArgb(15, 0, 0, 0), Color.FromArgb(228, 0, 0, 0) };
                            cb.Positions = new float[] { 0f, 0.48f, 1f };
                            lgb.InterpolationColors = cb;
                            lgb.WrapMode = WrapMode.TileFlipXY;
                            Gfx.FillRoundF(g, rfEdge, 12.2f, lgb);
                        }
                        if (hot || isCur)
                        {
                            using (SolidBrush hb = new SolidBrush(Color.FromArgb(isCur ? 95 : 55, 0, 0, 0)))
                                Gfx.FillRoundF(g, rfEdge, 12.2f, hb);
                        }
                        if (hot)
                        {
                            using (SolidBrush hl = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
                                Gfx.FillRoundF(g, rf, 12f, hl);
                        }

                        if (isCur)
                        {
                            if (playing) DrawEq(g, tr);
                            else Ico.Draw(g, IK.Play, new RectangleF(tr.X + (tileS - 24) / 2f, tr.Y + (tileS - 24) / 2f, 24, 24), Color.White);
                        }
                        else if (hot)
                        {
                            Rectangle playCircle = new Rectangle(tr.X + (tileS - 32) / 2, tr.Y + (tileS - 32) / 2, 32, 32);
                            using (SolidBrush pb = new SolidBrush(Color.FromArgb(210, Theme.Accent)))
                                g.FillEllipse(pb, playCircle);
                            Ico.Draw(g, IK.Play, new RectangleF(playCircle.X + 7, playCircle.Y + 7, 18, 18), Theme.OnAccent);
                        }

                        Txt.Draw(g, st.Title, Theme.SmallBold, hot ? Theme.Accent : Color.White, new RectangleF(tr.X + 6, tr.Bottom - 22, tileS - 12, 16), 0);
                    }
                }
            }
        }

        g.Restore(clipState);

        int dotsY = y + 4 + rowsUsed * rowStride + 2;
        DrawPaginationDots(g, r, dotsY, pageCount, r.PageIndex);
    }

    // 1:1 port of HomeScreen.kt DailyDiscoverCard:
    // Exact 1 full-width card per page (no cut-off peeking next card, center-cropped non-squished artwork via Gfx.DrawRoundImage) + smooth slide animation!
    void DrawDailyDiscover(Graphics g, Row r, int i, int y)
    {
        if (r.DiscoverItems == null || r.DiscoverItems.Count == 0) return;
        int count = r.DiscoverItems.Count;
        r.PageCount = count;
        r.PageIndex = Math.Max(0, Math.Min(count - 1, r.PageIndex));
        for (int k = 0; k < count; k++) r.DiscoverItems[k].Bounds = Rectangle.Empty;

        int bw = BarW();
        int availW = Math.Max(260, Width - bw - 32);
        int startX = 16;
        int cardW = availW >= 540 ? Math.Min(340, (int)((availW - 14) * 0.62)) : availW;
        int cardH = 190;
        int gap = 14;
        int pageStride = cardW + gap;
        r.PageStride = pageStride;
        int scrollPx = (int)Math.Round(r.AnimPagePos * pageStride);

        Point mouse = PointToClient(Cursor.Position);

        GraphicsState clipState = g.Save();
        g.SetClip(new Rectangle(startX, y + 4, availW, cardH + 4), CombineMode.Intersect);

        for (int k = 0; k < count; k++)
        {
            DailyDiscoverItem item = r.DiscoverItems[k];
            int cx = startX + k * pageStride - scrollPx;
            Rectangle cardRect = new Rectangle(cx, y + 4, cardW, cardH);
            if (cardRect.Right < startX || cardRect.Left > startX + availW) continue;
            if (cardRect.Right > startX + 20 && cardRect.Left < startX + availW - 20)
                item.Bounds = cardRect;

            if (item.Song != null)
            {
                bool hot = cardRect.Contains(mouse) && !dragBar && !dragHoriz;
                Bitmap bmp = ArtLoader.GetThumb(item.Song.Src) ?? ArtLoader.Placeholder(item.Song.Title + item.Song.Artist);
                Gfx.DrawRoundImage(g, bmp, cardRect, 18);

                RectangleF rf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
                RectangleF rfEdge = new RectangleF(cardRect.X - 0.35f, cardRect.Y - 0.35f, cardRect.Width + 0.7f, cardRect.Height + 0.7f);
                using (LinearGradientBrush lgb = new LinearGradientBrush(
                    new PointF(cardRect.X, cardRect.Top), new PointF(cardRect.X, cardRect.Bottom + 0.5f),
                    Color.FromArgb(125, 0, 0, 0), Color.FromArgb(215, 0, 0, 0)))
                {
                    lgb.WrapMode = WrapMode.TileFlipXY;
                    Gfx.FillRoundF(g, rfEdge, 18.2f, lgb);
                }
                if (hot)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(26, 255, 255, 255)))
                        Gfx.FillRoundF(g, rf, 18f, hb);
                }

                using (Font ddTitleFont = new Font("Segoe UI", 13.5f, FontStyle.Regular))
                {
                    Txt.Draw(g, item.Song.Title, ddTitleFont, Color.White, new RectangleF(cardRect.X + 16, cardRect.Y + 14, cardW - 32, 24), 0);
                }
                Txt.Draw(g, item.Song.ArtistShown, Theme.Body, Color.FromArgb(195, 255, 255, 255),
                         new RectangleF(cardRect.X + 16, cardRect.Y + 40, cardW - 32, 18), 0);

                Txt.Draw(g, item.SeedText ?? "Based on your listening", Theme.Small, Color.FromArgb(185, 255, 255, 255),
                         new RectangleF(cardRect.X + 16, cardRect.Bottom - 30, cardW - 32, 18), 0);
            }
        }

        g.Restore(clipState);

        DrawPaginationDots(g, r, y + cardH + 12, count, r.PageIndex);
    }

    // 1:1 port of MoodAndGenresButton grid from MoodAndGenresScreen.kt (lines 125-149)
    // Clean surfaceContainer RoundedCornerShape(6.dp) button with NO colored stripe!
    void DrawMoodGrid(Graphics g, Row r, int i, int y)
    {
        if (r.MoodItems == null || r.MoodItems.Count == 0) return;
        int cols = Width >= 720 ? 4 : 2;
        int availW = Math.Max(260, Width - BarW() - 28);
        int gap = 8;
        int pillW = (availW - gap * (cols - 1)) / cols;
        int pillH = 44;
        int startX = (Width - BarW() - availW) / 2;
        Point mouse = PointToClient(Cursor.Position);
        r.MoodBounds = new Rectangle[r.MoodItems.Count];

        for (int k = 0; k < r.MoodItems.Count; k++)
        {
            int col = k % cols;
            int row = k / cols;
            int px = startX + col * (pillW + gap);
            int py = y + 4 + row * (pillH + gap);
            Rectangle pr = new Rectangle(px, py, pillW, pillH);
            r.MoodBounds[k] = pr;
            MoodAndGenreItem item = r.MoodItems[k];
            bool hot = pr.Contains(mouse) && !dragBar;

            using (GraphicsPath gp = Gfx.Round(pr, 6))
            using (SolidBrush sb = new SolidBrush(hot ? Theme.SurfaceTop : Theme.SurfaceHigh))
                g.FillPath(sb, gp);

            Txt.Draw(g, item.Title, Theme.BodyBold, Theme.Text, new RectangleF(pr.X + 12, pr.Y, pr.Width - 20, pr.Height), 0);
        }
    }

    // 1:1 port of LibraryMixScreen.kt 2x2 Auto-Playlist square tiles (00:34 & 00:52 in video: Liked, Downloaded, Cached, My Top 50)
    void DrawAutoPlaylistRow(Graphics g, Row r, int i, int y)
    {
        if (r.AutoPlaylists == null || r.AutoPlaylists.Count == 0) return;
        int count = r.AutoPlaylists.Count;
        int availW, cols, gap, cardW, rowPitch;
        GetAutoPlaylistMetrics(out availW, out cols, out gap, out cardW, out rowPitch);
        Point mouse = PointToClient(Cursor.Position);

        for (int k = 0; k < count; k++)
        {
            int col = k % cols;
            int row = k / cols;
            AutoPlaylistCard apc = r.AutoPlaylists[k];
            int cx = 16 + col * (cardW + gap);
            int cy = y + 6 + row * rowPitch;
            Rectangle sqRect = new Rectangle(cx, cy, cardW, cardW);
            apc.Bounds = new Rectangle(cx, cy, cardW, cardW + 28);
            bool hot = apc.Bounds.Contains(mouse) && !dragBar;

            using (GraphicsPath gp = Gfx.Round(sqRect, 12))
            using (SolidBrush sb = new SolidBrush(hot ? Theme.SurfaceTop : Color.FromArgb(24, 25, 31)))
                g.FillPath(sb, gp);

            Ico.Draw(g, apc.Icon, new RectangleF(sqRect.X + (cardW - 48) / 2f, sqRect.Y + (cardW - 48) / 2f, 48, 48),
                     hot ? Theme.Accent : Color.FromArgb(228, 230, 242));

            Txt.Draw(g, apc.Title, Theme.BodyBold, hot ? Theme.Accent : Color.White, new RectangleF(cx + 2, sqRect.Bottom + 6, cardW - 4, 22), 0);
        }
    }

    // 1:1 port of ArtistScreen.kt About expandable section (01:08 - 01:12 in video) with smooth animation & zero blank gap
    void DrawAboutRow(Graphics g, Row r, int i, int y)
    {
        int bw = BarW();
        int w = Math.Max(240, Width - bw - 32);
        Txt.Draw(g, "About", NavTitleFont, Color.FromArgb(228, 230, 248), new RectangleF(16, y + 6, w, 26), 0);
        int curY = y + 34;
        if (!string.IsNullOrEmpty(r.AboutSubs))
        {
            Txt.Draw(g, r.AboutSubs, Theme.SmallBold, Theme.Muted, new RectangleF(16, curY, w, 18), 0);
            curY += 18;
        }
        if (!string.IsNullOrEmpty(r.AboutAudience))
        {
            Txt.Draw(g, r.AboutAudience, Theme.Small, Theme.Muted, new RectangleF(16, curY, w, 18), 0);
            curY += 22;
        }
        else
        {
            curY += 6;
        }

        string bio = !string.IsNullOrEmpty(r.AboutBio) ? r.AboutBio : "Official artist channel on YouTube Music.";
        int bioH = GetAboutBioHeight(r);
        GraphicsState gs = g.Save();
        g.SetClip(new Rectangle(16, curY, w, bioH), CombineMode.Intersect);
        using (StringFormat sf = new StringFormat())
        {
            sf.Trimming = StringTrimming.EllipsisWord;
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(215, 217, 232)))
                g.DrawString(bio, Theme.Body, tb, new RectangleF(16, curY, w, bioH + (r.AboutExpandAnim < 0.99f ? 0 : 12)), sf);
        }
        g.Restore(gs);

        if (NeedsAboutToggle(r))
        {
            string toggleTxt = r.AboutExpanded ? "Show Less" : "Show More";
            r.AboutToggleBounds = new Rectangle(16, curY + bioH + 2, 120, 22);
            bool hotToggle = (i == hover) && !dragBar;
            float haToggle = (i < rowHover.Length) ? rowHover[i] : 0f;
            Color toggleCol = Color.FromArgb(
                255 + (int)((Theme.Accent.R - 255) * haToggle),
                255 + (int)((Theme.Accent.G - 255) * haToggle),
                255 + (int)((Theme.Accent.B - 255) * haToggle));
            Txt.Draw(g, toggleTxt, Theme.BodyBold, hotToggle || haToggle > 0.02f ? toggleCol : Color.White, r.AboutToggleBounds, 0);
        }
        else
        {
            r.AboutToggleBounds = Rectangle.Empty;
        }
    }

    // 1:1 port of HomeScreen.kt QuickPicks HorizontalLazyGrid(rows = GridCells.Fixed(4)) (screenshot_1.png)
    // Exact 1 full-width column (4 songs) per page with smooth horizontal slide animation and pagination dots below!
    void DrawQuickPicksGrid(Graphics g, Row r, int i, int y)
    {
        if (r.QuickPickTracks == null || r.QuickPickTracks.Count == 0) return;
        int bw = BarW();
        int colW = Math.Max(260, Width - bw - 28);
        int startX = (Width - bw - colW) / 2;
        int gap = 12;
        int stride = colW + gap;
        r.PageStride = stride;

        int count = r.QuickPickTracks.Count;
        int totalCols = Math.Max(1, (count + 3) / 4);
        r.PageCount = totalCols;
        r.MaxScrollX = Math.Max(0, (totalCols - 1) * stride);
        r.PageIndex = Math.Max(0, Math.Min(totalCols - 1, r.PageIndex));
        int scrollPx = (int)Math.Round(r.AnimPagePos * stride);

        int rowH = 54;
        r.QuickPickBounds = new Rectangle[count];
        r.QuickPickMoreBounds = new Rectangle[count];
        Point mouse = PointToClient(Cursor.Position);

        GraphicsState clipState = g.Save();
        g.SetClip(new Rectangle(startX, y + 2, colW, 4 * rowH + 4), CombineMode.Intersect);

        for (int k = 0; k < count; k++)
        {
            int col = k / 4;
            int row = k % 4;
            int cx = startX + col * stride - scrollPx;
            int cy = y + 2 + row * rowH;
            Rectangle cellRect = new Rectangle(cx, cy, colW, rowH - 2);
            bool visible = (cellRect.Right > startX + 16 && cellRect.Left < startX + colW - 16);
            r.QuickPickBounds[k] = visible ? cellRect : Rectangle.Empty;

            Rectangle moreR = new Rectangle(cellRect.Right - 30, cellRect.Y + (cellRect.Height - 26) / 2, 26, 26);
            r.QuickPickMoreBounds[k] = visible ? moreR : Rectangle.Empty;

            if (cellRect.Right < startX || cellRect.Left > startX + colW) continue;

            Track qt = r.QuickPickTracks[k];
            bool isCur = Current != null && qt.Src == Current.Src;
            bool hotCell = visible && cellRect.Contains(mouse) && !dragBar && !dragHoriz;
            bool hotMore = visible && moreR.Contains(mouse) && !dragBar && !dragHoriz;

            if (isCur)
            {
                using (GraphicsPath gp = Gfx.Round(cellRect, 8))
                using (SolidBrush sb = new SolidBrush(Theme.Container))
                    g.FillPath(sb, gp);
            }
            else if (hotCell)
            {
                using (GraphicsPath gp = Gfx.Round(cellRect, 8))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
                    g.FillPath(sb, gp);
            }

            Rectangle artRect = new Rectangle(cellRect.X + 6, cellRect.Y + 6, 40, 40);
            Bitmap bmp = ArtLoader.GetThumb(qt.Src) ?? ArtLoader.Placeholder(qt.Title + qt.Artist);
            Gfx.DrawRoundImage(g, bmp, artRect, 6);
            if (isCur)
            {
                using (SolidBrush ob = new SolidBrush(Color.FromArgb(145, 0, 0, 0)))
                    Gfx.FillRoundF(g, new RectangleF(artRect.X - 0.35f, artRect.Y - 0.35f, artRect.Width + 0.7f, artRect.Height + 0.7f), 6.2f, ob);
                if (playing) DrawEq(g, artRect);
                else Ico.Draw(g, IK.Play, new RectangleF(artRect.X + 10, artRect.Y + 10, 20, 20), Color.White);
            }
            else if (hotCell)
            {
                using (SolidBrush ob = new SolidBrush(Color.FromArgb(140, 0, 0, 0)))
                    Gfx.FillRoundF(g, new RectangleF(artRect.X - 0.35f, artRect.Y - 0.35f, artRect.Width + 0.7f, artRect.Height + 0.7f), 6.2f, ob);
                Ico.Draw(g, IK.Play, new RectangleF(artRect.X + 10, artRect.Y + 10, 20, 20), Color.White);
            }

            int tx = artRect.Right + 10;
            int tw = Math.Max(40, moreR.Left - tx - 6);
            Txt.Draw(g, qt.Title, Theme.BodyBold, isCur ? Theme.Accent : Color.White, new RectangleF(tx, cellRect.Y + 6, tw, 18), 0);

            string sub = qt.ArtistShown;
            if (qt.Dur > 0) sub += " \u2022 " + Util.Fmt(qt.Dur);
            int badgeX = tx;
            if (IsLiked != null && IsLiked(qt))
            {
                Ico.Draw(g, IK.HeartFill, new RectangleF(badgeX, cellRect.Y + 27, 13, 13), Color.FromArgb(0xED, 0x55, 0x64));
                badgeX += 16;
            }
            if (DownloadState != null && DownloadState(qt) == 2)
            {
                Ico.Draw(g, IK.DownloadDone, new RectangleF(badgeX, cellRect.Y + 27, 13, 13), Theme.Muted);
                badgeX += 16;
            }
            Txt.Draw(g, sub, Theme.Small, Theme.Muted, new RectangleF(badgeX, cellRect.Y + 25, Math.Max(20, moreR.Left - badgeX - 4), 16), 0);

            if (hotMore)
            {
                using (SolidBrush mb = new SolidBrush(Color.FromArgb(36, 255, 255, 255)))
                    g.FillEllipse(mb, moreR);
            }
            Ico.Draw(g, IK.More, new RectangleF(moreR.X + 3, moreR.Y + 3, 20, 20), hotMore ? Color.White : Theme.Muted);
        }

        g.Restore(clipState);

        // Centered pagination dots below the 4-row horizontal grid
        DrawPaginationDots(g, r, y + 4 + 4 * rowH + 6, totalCols, r.PageIndex);
    }

    // 1:1 port of OnlineSearchScreen.kt SuggestionItem (History clock / Search icon + query + delete/fill buttons)
    void DrawSearchSuggestionRow(Graphics g, Row r, int i, int y)
    {
        int bw = BarW();
        float ha = i < rowHover.Length ? rowHover[i] : 0f;
        Rectangle rowRect = new Rectangle(8, y + 2, Width - 16 - bw, 46);
        if (ha > 0.01f)
        {
            using (GraphicsPath gp = Gfx.Round(rowRect, 8))
            using (SolidBrush sb = new SolidBrush(Util.Lerp(Theme.Bg, Theme.SurfaceHigh, ha * 0.7f)))
                g.FillPath(sb, gp);
        }

        Ico.Draw(g, r.IsHistorySuggestion ? IK.History : IK.Search, new RectangleF(20, y + 15, 20, 20), Theme.Muted);

        Point mouse = PointToClient(Cursor.Position);
        int rightX = Width - bw - 16;
        if (r.IsHistorySuggestion)
        {
            r.SuggestionDeleteBounds = new Rectangle(rightX - 32, y + 9, 32, 32);
            bool hotDel = r.SuggestionDeleteBounds.Contains(mouse) && !dragBar;
            if (hotDel)
            {
                using (SolidBrush db = new SolidBrush(Color.FromArgb(36, 255, 255, 255)))
                    g.FillEllipse(db, r.SuggestionDeleteBounds);
            }
            Ico.Draw(g, IK.Close, new RectangleF(r.SuggestionDeleteBounds.X + 7, r.SuggestionDeleteBounds.Y + 7, 18, 18), hotDel ? Color.White : Theme.Muted);
            rightX -= 36;
        }
        else
        {
            r.SuggestionDeleteBounds = Rectangle.Empty;
        }
        r.SuggestionFillBounds = new Rectangle(rightX - 32, y + 9, 32, 32);
        bool hotFill = r.SuggestionFillBounds.Contains(mouse) && !dragBar;
        if (hotFill)
        {
            using (SolidBrush fb = new SolidBrush(Color.FromArgb(36, 255, 255, 255)))
                g.FillEllipse(fb, r.SuggestionFillBounds);
        }
        Ico.Draw(g, IK.ArrowTopLeft, new RectangleF(r.SuggestionFillBounds.X + 7, r.SuggestionFillBounds.Y + 7, 18, 18), hotFill ? Color.White : Theme.Muted);

        Txt.Draw(g, r.SuggestionText, Theme.Body, Theme.Text, new RectangleF(54, y + 14, Math.Max(40, r.SuggestionFillBounds.Left - 62), 22), 0);
    }

    // 1:1 port of YouTubeListItem in Items.kt for Album / Artist / Playlist rows in OnlineSearchResult.kt
    void DrawYTItemRow(Graphics g, Row r, int i, int y)
    {
        if (r.YTItem == null) return;
        SearchYTItem yt = r.YTItem;
        int bw = BarW();
        float ha = i < rowHover.Length ? rowHover[i] : 0f;
        Rectangle rowRect = new Rectangle(8, y + 2, Width - 16 - bw, TrackH - 4);
        if (ha > 0.01f || i == sel)
        {
            using (GraphicsPath gp = Gfx.Round(rowRect, 8))
            using (SolidBrush sb = new SolidBrush(Util.Lerp(Theme.Bg, Theme.SurfaceHigh, Math.Max(ha * 0.7f, i == sel ? 0.35f : 0f))))
                g.FillPath(sb, gp);
        }

        Rectangle art = new Rectangle(16, y + (TrackH - 48) / 2, 48, 48);
        string imgKey = !string.IsNullOrEmpty(yt.ThumbUrl) ? ("url:" + yt.ThumbUrl) : null;
        Bitmap bmp = imgKey != null ? ArtLoader.GetThumb(imgKey) : null;
        if (bmp != null)
        {
            Gfx.DrawRoundImage(g, bmp, art, yt.Kind == 3 ? Theme.RPill : 6);
        }
        else if (imgKey != null && ArtLoader.IsLoading(imgKey))
        {
            sawShimmer = true;
            double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
            Shimmer(g, art, yt.Kind == 3 ? Theme.RPill : 6, ph, i);
        }
        else
        {
            using (GraphicsPath gp = Gfx.Round(art, yt.Kind == 3 ? Theme.RPill : 6))
            using (SolidBrush sb = new SolidBrush(Theme.SurfaceHigh))
                g.FillPath(sb, gp);
            Ico.Draw(g, yt.Kind == 3 ? IK.Person : IK.Disc, new RectangleF(art.X + 12, art.Y + 12, 24, 24), Theme.Muted);
        }

        if (ha > 0.05f && yt.Kind != 3)
        {
            using (SolidBrush ob = new SolidBrush(Color.FromArgb((int)(140 * ha), 0, 0, 0)))
                Gfx.FillRoundF(g, new RectangleF(art.X - 0.35f, art.Y - 0.35f, art.Width + 0.7f, art.Height + 0.7f), 6.2f, ob);
            Ico.Draw(g, IK.Play, new RectangleF(art.X + 14, art.Y + 14, 20, 20), Color.FromArgb((int)(255 * ha), 255, 255, 255));
        }
        else if (ha > 0.05f && yt.Kind == 3)
        {
            using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(28 * ha), 255, 255, 255)))
                Gfx.FillRoundF(g, new RectangleF(art.X - 0.35f, art.Y - 0.35f, art.Width + 0.7f, art.Height + 0.7f), Theme.RPill, sb);
        }

        int tx = art.Right + 12;
        int tw = Math.Max(40, Width - bw - tx - 44);
        Txt.Draw(g, yt.Title, Theme.BodyBold, ha > 0.2f ? Theme.Accent : Theme.Text, new RectangleF(tx, y + 9, tw, 20), 0);

        string sub = !string.IsNullOrEmpty(yt.Subtitle) ? yt.Subtitle :
                     (yt.Kind == 3 ? "Artist" : (yt.Kind == 2 ? ("Album" + (!string.IsNullOrEmpty(yt.Artist) ? " \u2022 " + yt.Artist : "")) : "Playlist"));
        Txt.Draw(g, sub, Theme.Small, Theme.Muted, new RectangleF(tx, y + 31, tw, 18), 0);

        Ico.Draw(g, IK.ChevronRight, new RectangleF(Width - bw - 36, y + (TrackH - 20) / 2f, 20, 20), ha > 0.2f ? Color.White : Color.FromArgb(165, 170, 188));
    }

    void DrawRow(Graphics g, int i, int y)
    {
        Row r = Rows[i];
        int bw = BarW();

        if (r.IsAlbumHeader) { DrawAlbumHeader(g, r, i, y); return; }
        if (r.Banner) { DrawBanner(g, r, i, y); return; }
        if (r.IsAboutRow) { DrawAboutRow(g, r, i, y); return; }

        if (r.IsCardGrid) { DrawCardGrid(g, r, i, y); return; }
        if (r.IsCardShelf) { DrawCardShelf(g, r, i, y); return; }
        if (r.IsSpeedDial) { DrawSpeedDial(g, r, i, y); return; }
        if (r.IsQuickPicksGrid) { DrawQuickPicksGrid(g, r, i, y); return; }
        if (r.IsDailyDiscover) { DrawDailyDiscover(g, r, i, y); return; }
        if (r.IsMoodGrid) { DrawMoodGrid(g, r, i, y); return; }
        if (r.IsAutoPlaylistRow) { DrawAutoPlaylistRow(g, r, i, y); return; }
        if (r.IsSearchSuggestion) { DrawSearchSuggestionRow(g, r, i, y); return; }
        if (r.IsYTItem) { DrawYTItemRow(g, r, i, y); return; }

        if (r.IsChipRow && r.Chips != null && r.Chips.Length > 0)
        {
            if (r.ChipBounds == null || r.ChipBounds.Length != r.Chips.Length)
                r.ChipBounds = new Rectangle[r.Chips.Length];
            int totalChipW = 0;
            int[] chipWidths = new int[r.Chips.Length];
            for (int k = 0; k < r.Chips.Length; k++)
            {
                chipWidths[k] = Math.Max(52, (int)Txt.Measure(r.Chips[k], Theme.SmallBold) + 26);
                totalChipW += chipWidths[k] + (k > 0 ? 8 : 0);
            }
            int availChipW = Math.Max(200, Width - bw - 32);
            r.MaxScrollX = Math.Max(0, totalChipW - availChipW);
            if (r.ScrollX > r.MaxScrollX) r.ScrollX = r.MaxScrollX;

            int cx = 16 - (int)r.ScrollX;
            int cy = y + 7;
            Point mouse = PointToClient(Cursor.Position);
            for (int k = 0; k < r.Chips.Length; k++)
            {
                int cw = chipWidths[k];
                Rectangle cr = new Rectangle(cx, cy, cw, 32);
                r.ChipBounds[k] = cr;
                cx += cw + 8;
                if (cr.Right < 0 || cr.Left > Width) continue;

                bool selChip = k == r.SelectedChip;
                bool hotChip = cr.Contains(mouse) && !dragBar && !dragHoriz;
                Color fill = selChip ? Theme.Accent : (hotChip ? Color.FromArgb(40, 42, 54) : Color.FromArgb(24, 25, 31));
                Color fg = selChip ? Theme.OnAccent : Color.FromArgb(228, 230, 242);
                using (GraphicsPath gp = Gfx.Round(cr, 8))
                using (SolidBrush sb = new SolidBrush(fill))
                    g.FillPath(sb, gp);
                Txt.Draw(g, r.Chips[k], selChip ? Theme.SmallBold : Theme.Small, fg, cr, 1);
            }
            return;
        }

        if (r.IsButton)
        {
            float ha = i < rowHover.Length ? rowHover[i] : 0f;
            int btnW = Math.Max(120, (int)Txt.Measure(r.Head ?? "", Theme.BodyBold) + 36);
            int btnH = 34;
            int thB = CurrentTrackH;
            Rectangle btnRect = new Rectangle(16, y + (thB - btnH) / 2, btnW, btnH);
            Color bg = Util.Lerp(Theme.SurfaceHigh, Theme.SurfaceTop, ha);
            if (i == sel) bg = Util.Lerp(bg, Theme.Accent, 0.15);

            using (GraphicsPath gp = Gfx.Round(btnRect, 17))
            using (SolidBrush sb = new SolidBrush(bg))
            using (Pen p = new Pen(Color.FromArgb(40, Theme.Text), 1f))
            {
                g.FillPath(sb, gp);
                g.DrawPath(p, gp);
            }
            Txt.Draw(g, r.Head, Theme.BodyBold, Theme.Text, btnRect, 1);
            return;
        }

        // 1:1 port of Metrolist NavigationTitle.kt (bold lavender-white title + Outlined "Play all" pill or glowing Arrow)
        if (r.IsHeader)
        {
            float haHdr = i < rowHover.Length ? rowHover[i] : 0f;
            bool clickableHdr = r.HeaderClicked != null;
            int hdrH = RowH(r);
            Color hdrCol = Color.FromArgb(228, 230, 248);
            bool hasSub = !string.IsNullOrEmpty(r.Sub);
            int txtX = 16;
            if (!string.IsNullOrEmpty(r.HeaderImgKey) || r.ImgPending)
            {
                Rectangle avRect = new Rectangle(16, y + (hdrH - 36) / 2, 36, 36);
                Bitmap hThumb = !string.IsNullOrEmpty(r.HeaderImgKey) ? ArtLoader.GetThumb(r.HeaderImgKey) : null;
                if (hThumb != null)
                {
                    Gfx.DrawRoundImage(g, hThumb, avRect, Theme.RPill);
                    txtX = 62;
                }
                else if (r.ImgPending || (!string.IsNullOrEmpty(r.HeaderImgKey) && ArtLoader.IsLoading(r.HeaderImgKey)))
                {
                    sawShimmer = true;
                    double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                    Shimmer(g, avRect, Theme.RPill, ph, i);
                    txtX = 62;
                }
                else if (r.HeaderClicked != null)
                {
                    DrawArtistPlaceholderCircle(g, avRect);
                    txtX = 62;
                }
            }
            int rightReserve = r.PlayAllClicked != null ? 98 : (r.UseArrowIcon ? 42 : 16);
            int txtW = Math.Max(80, Width - txtX - rightReserve - bw);
            Font hdrFont = NavTitleFont;
            if (!string.IsNullOrEmpty(r.Head) && Txt.Measure(r.Head, hdrFont) > txtW)
                hdrFont = Theme.HeadFont;
            if (hasSub && r.SubAbove)
            {
                Txt.Draw(g, r.Sub, Theme.Small, Theme.Muted, new RectangleF(txtX, y + 6, txtW, 16), 0);
                Txt.Draw(g, r.Head, hdrFont, clickableHdr && haHdr > 0.05f ? Util.Lerp(hdrCol, Theme.Accent, haHdr) : hdrCol,
                         new RectangleF(txtX, y + 22, txtW, 25), 0);
            }
            else if (hasSub)
            {
                Txt.Draw(g, r.Head, hdrFont, hdrCol, new RectangleF(txtX, y + 6, txtW, 24), 0);
                Txt.Draw(g, r.Sub, Theme.Small, Theme.Muted, new RectangleF(txtX, y + 30, Math.Max(80, Width - txtX - 24 - bw), 20), 0);
            }
            else
            {
                Txt.Draw(g, r.Head, hdrFont, hdrCol, new RectangleF(txtX, y, txtW, hdrH), 0);
            }

            if (r.PlayAllClicked != null)
            {
                Rectangle paRect = new Rectangle(Width - bw - 88, y + (hdrH - 28) / 2, 72, 28);
                r.PlayAllBounds = paRect;
                Point mouse = PointToClient(Cursor.Position);
                bool hotPa = paRect.Contains(mouse) && !dragBar;
                using (GraphicsPath gp = Gfx.Round(paRect, 14))
                {
                    if (hotPa)
                    {
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(38, Theme.Accent)))
                            g.FillPath(sb, gp);
                    }
                    using (Pen bp = new Pen(Color.FromArgb(100, 104, 122), 1.1f))
                        Gfx.DrawRoundOutline(g, paRect, 14f, bp);
                }
                Txt.Draw(g, "Play all", Theme.SmallBold, Color.FromArgb(220, 222, 240), paRect, 1);
            }
            else if (r.UseArrowIcon)
            {
                RectangleF arrowRect = new RectangleF(Width - bw - 38, y + (hdrH - 20) / 2f, 20, 20);
                Color baseArrow = Color.FromArgb(165, 170, 188);
                Color arrowCol = clickableHdr && haHdr > 0.02f
                    ? Util.Lerp(baseArrow, Color.White, haHdr)
                    : baseArrow;
                Ico.Draw(g, IK.ArrowRight, arrowRect, arrowCol);
            }
            return;
        }

        // 1:1 port of Metrolist Items.kt ListItem / SongListItem + smooth desktop mouse hover feedback
        Track t = r.T;
        if (t == null) return;
        bool isCur = Current != null && t.Src == Current.Src;
        float haRow = i < rowHover.Length ? rowHover[i] : 0f;
        int th = CurrentTrackH;
        Rectangle rowRect = QueueMode
            ? new Rectangle(4, y + 2, Width - 8 - bw, th - 4)
            : new Rectangle(8, y + 2, Width - 16 - bw, th - 4);

        if (isCur)
        {
            using (GraphicsPath p = Gfx.Round(rowRect, 8))
            using (SolidBrush b = new SolidBrush(Theme.Container))
                g.FillPath(b, p);
        }
        else if (haRow > 0.01f)
        {
            using (GraphicsPath p = Gfx.Round(rowRect, 8))
            using (SolidBrush b = new SolidBrush(Util.Lerp(Theme.Bg, Theme.SurfaceHigh, haRow * 0.65f)))
                g.FillPath(b, p);
        }

        for (int k = 0; k < ripples.Count; k++)
        {
            Ripple rp = ripples[k];
            if (rp.Idx != i) continue;
            GraphicsState st = g.Save();
            using (GraphicsPath p = Gfx.Round(rowRect, 8)) g.SetClip(p, CombineMode.Intersect);
            float rad = 30f + rp.T * rowRect.Width * 0.55f;
            using (SolidBrush rb = new SolidBrush(Color.FromArgb(Math.Max(0, (int)(52 * (1f - rp.T))), 255, 255, 255)))
                g.FillEllipse(rb, rp.X - rad, y + rp.Y - rad, rad * 2, rad * 2);
            g.Restore(st);
        }

        int artSize = QueueMode ? 36 : 40;
        int artX = QueueMode ? 12 : 16;
        Rectangle art = new Rectangle(artX, y + (th - artSize) / 2, artSize, artSize);
        int tx;
        if (r.AlbumTrackNo > 0 && !QueueMode)
        {
            Rectangle numRect = new Rectangle(12, y + (th - 24) / 2, 34, 24);
            if (isCur)
            {
                if (loadingCur) DrawSpinner(g, new RectangleF(19, y + (th - 18) / 2f, 18, 18), 2f, Theme.Accent, 70);
                else if (playing) DrawEq(g, new Rectangle(16, y + (th - 24) / 2, 26, 24));
                else Ico.Draw(g, IK.Play, new RectangleF(20, y + (th - 18) / 2f, 18, 18), Theme.Accent);
            }
            else if (haRow > 0.15f)
            {
                Ico.Draw(g, IK.Play, new RectangleF(20, y + (th - 18) / 2f, 18, 18), Color.White);
            }
            else
            {
                Txt.Draw(g, r.AlbumTrackNo.ToString(), Theme.Body, Theme.Muted, numRect, 1);
            }
            tx = 52;
        }
        else
        {
            Bitmap bmp = ArtLoader.GetThumb(t.Src);
            if (bmp != null)
            {
                Gfx.DrawRoundImage(g, bmp, art, 6);
            }
            else if (t.IsOnline || ArtLoader.IsLoading(t.Src))
            {
                sawShimmer = true;
                double ph = sw.ElapsedMilliseconds / 1000.0 * 4.2;
                Shimmer(g, art, 6, ph, i);
            }
            else
            {
                Gfx.DrawRoundImage(g, ArtLoader.Placeholder(t.Title + t.Artist), art, 6);
            }
            if (isCur)
            {
                using (SolidBrush ob = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                    Gfx.FillRoundF(g, new RectangleF(art.X - 0.35f, art.Y - 0.35f, art.Width + 0.7f, art.Height + 0.7f), 6.2f, ob);
                if (loadingCur) DrawSpinner(g, new RectangleF(art.X + 8, art.Y + 8, art.Width - 16, art.Height - 16), 2.2f, Theme.Accent, 70);
                else if (playing) DrawEq(g, art);
                else Ico.Draw(g, IK.Play, new RectangleF(art.X + (art.Width - 20) / 2f, art.Y + (art.Height - 20) / 2f, 20, 20), Color.White);
            }
            else if (haRow > 0.05f)
            {
                using (SolidBrush ob = new SolidBrush(Color.FromArgb((int)(145 * haRow), 0, 0, 0)))
                    Gfx.FillRoundF(g, new RectangleF(art.X - 0.35f, art.Y - 0.35f, art.Width + 0.7f, art.Height + 0.7f), 6.2f, ob);
                Ico.Draw(g, IK.Play, new RectangleF(art.X + (art.Width - 20) / 2f, art.Y + (art.Height - 20) / 2f, 20, 20),
                         Color.FromArgb((int)(255 * haRow), 255, 255, 255));
            }
            tx = art.Right + 12;
        }
        int titleY = QueueMode ? y + 6 : y + 9;
        int artistY = QueueMode ? y + 26 : y + 31;
        int rightIconsX = QueueMode ? MoreX() - 4 : HeartX() - 8;

        Txt.Draw(g, t.Title, Theme.BodyBold, isCur ? Theme.Accent : Theme.Text,
                 new RectangleF(tx, titleY, Math.Max(40, rightIconsX - tx), 20), 0);

        // Metrolist Subtitle row: [Heart badge] [Downloaded badge] Artist • Album • Duration (joinByBullet in Items.kt)
        bool liked = IsLiked != null && IsLiked(t);
        int ds = DownloadState != null ? DownloadState(t) : -1;
        int subX = tx;
        if (liked)
        {
            Ico.Draw(g, IK.HeartFill, new RectangleF(subX, artistY + 2, 14, 14), Theme.Accent);
            subX += 18;
        }
        if (ds == 2)
        {
            Ico.Draw(g, IK.DownloadDone, new RectangleF(subX, artistY + 2, 14, 14), Theme.Muted);
            subX += 18;
        }
        else if (ds == 1)
        {
            DrawSpinner(g, new RectangleF(subX, artistY + 2, 14, 14), 1.8f, Theme.Accent, 55);
            subX += 18;
        }

        string tailLine = "";
        if (!QueueMode && r.AlbumTrackNo <= 0 && !string.IsNullOrEmpty(t.Album))
            tailLine += " \u2022 " + t.Album;
        if (t.Dur > 0)
            tailLine += " \u2022 " + Util.Fmt(t.Dur);

        float dummyEnd;
        List<ArtistHit> rowArtists = ArtistHitsForRow(i, out dummyEnd);
        int rowHotArtIdx = (i == hover && hoverArtist && !dragBar) ? hoverArtistSubIdx : -1;
        if (rowArtists.Count > 0)
        {
            float afterArtistsX = Txt.DrawArtists(g, rowArtists, Theme.Small, Theme.Muted, Theme.Text, rowHotArtIdx, true);
            if (!string.IsNullOrEmpty(tailLine) && rightIconsX - afterArtistsX > 16f)
                Txt.Draw(g, tailLine, Theme.Small, Theme.Muted,
                         new RectangleF(afterArtistsX, artistY, Math.Max(10, rightIconsX - afterArtistsX), 18), 0);
        }
        else
        {
            string fallbackLine = t.ArtistShown + tailLine;
            Txt.Draw(g, fallbackLine, Theme.Small, Theme.Muted,
                     new RectangleF(subX, artistY, Math.Max(40, rightIconsX - subX), 18), 0);
        }

        Point rowMouse = PointToClient(Cursor.Position);
        // Trailing icons (Heart on hover + 3-dots menu button, matching Metrolist SongListItem trailingContent)
        if (!QueueMode && (liked || haRow > 0.05f || i == sel))
        {
            Rectangle hr = HeartRect(i);
            bool hotHeart = hr.Contains(rowMouse) && !dragBar;
            if (hotHeart)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(36, 255, 255, 255)))
                    g.FillEllipse(hb, hr);
            }
            float sc = i == popIdx ? 1f + 0.4f * (float)Math.Sin(Math.PI * popT) : 1f;
            float hs = 20f * sc, cx = HeartX() + 15, cy = y + th / 2f;
            int a = liked ? 255 : (int)(255 * Math.Min(1f, haRow * 1.5f + (i == sel ? 0.6f : 0f)));
            Color hc = liked ? Theme.Accent : (hotHeart ? Color.White : Color.FromArgb(Math.Min(255, a), Theme.Muted));
            Ico.Draw(g, liked ? IK.HeartFill : IK.Heart, new RectangleF(cx - hs / 2, cy - hs / 2, hs, hs), hc);
        }

        Rectangle mr = MoreRect(i);
        bool hotMoreBtn = mr.Contains(rowMouse) && !dragBar;
        if (hotMoreBtn)
        {
            using (SolidBrush mb = new SolidBrush(Color.FromArgb(36, 255, 255, 255)))
                g.FillEllipse(mb, mr);
        }
        Ico.Draw(g, IK.More, new RectangleF(mr.X + 2, y + (th - 24) / 2f, 24, 24),
                 hotMoreBtn ? Color.White : Color.FromArgb(QueueMode ? (int)(255 * Math.Min(1f, haRow * 1.6f + 0.35f)) : 190, Theme.Muted));
    }
}
