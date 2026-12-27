using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

partial class TrackList : VirtualListView, IUiComponent, IMemoryTrimmable
{
    public static int TrackH { get { return Dimensions.ListItemHeight; } }
    public static int BannerH { get { return Dimensions.Dp(136f); } }
    public Func<string, bool> IsPinnedSpeedDial = null;
    public float ArtCookieAngle = 0f;
    public List<Row> Rows = new List<Row>();
    List<Row> sourceRows;
    int lastGridCols = -1;
    int lastGridWideCols = -1;
    public Track Current;
    public string EmptyText = "";
    public Func<Track, bool> IsLiked;
    public Func<Track, int> DownloadState;      // -1 no button (local file), 0 not downloaded, 1 downloading, 2 downloaded
    public Func<Track, float> DownloadProgress; // 0..1 while downloading, -1 indeterminate
    public Action<int> Activated;               // single click on a song, double click on a header
    public Action<int, Point> ContextRequested;
    public Action<int, Point> MoreClicked;
    public Action<int> HeartClicked;
    public Action<int> ArtistClicked;
    public Action<string, string> SpecificArtistClicked;
    public Action<int> HoverChanged;
    public bool QueueMode = false;
    public bool SelectionMode = false;
    public HashSet<string> SelectedSrcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public Action SelectionChanged;

    public void ClearSelection()
    {
        SelectionMode = false;
        SelectedSrcs.Clear();
        if (SelectionChanged != null) SelectionChanged();
        Invalidate();
    }

    public void SelectAllTracks()
    {
        SelectionMode = true;
        int total = 0;
        for (int i = 0; i < Rows.Count; i++) if (Rows[i].T != null) total++;
        if (SelectedSrcs.Count >= total && total > 0) SelectedSrcs.Clear();
        else
        {
            for (int i = 0; i < Rows.Count; i++)
                if (Rows[i].T != null && !string.IsNullOrEmpty(Rows[i].T.Src)) SelectedSrcs.Add(Rows[i].T.Src);
        }
        if (SelectionChanged != null) SelectionChanged();
        Invalidate();
    }

    public List<Track> GetSelectedTracks()
    {
        List<Track> res = new List<Track>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < Rows.Count; i++)
        {
            Track t = Rows[i].T;
            if (t != null && SelectedSrcs.Contains(t.Src) && seen.Add(t.Src))
                res.Add(t);
        }
        return res;
    }
    public Action BannerPlayClicked;
    public Action BannerShuffleClicked;
    public Action BannerRadioClicked;
    public Action BannerSubscribeClicked;
    public Action HeroBackClicked;
    public Action<Point> HeroMenuClicked;
    public Action HeroUnblockClicked;
    public Action AboutCardClicked;
    public Action<ShelfCard> CardActivated;
    public Action<ShelfCard> CardPlayClicked;
    public Action<ShelfCard> CardContextRequested;
    public Action<Track, ShelfCard> SpeedDialContextRequested;
    public Action<SearchYTItem> YTItemContextRequested;
    public Action<int> LibrarySearchSlotPainted;
    public float LibrarySearchExpand = 1f;
    public string LibrarySearchText = "";
    public string LibrarySearchHint = "Search your library";
    static Font LibrarySearchProxyFont { get { return Theme.PxFont("Segoe UI", 11f); } }
    public float EnterAnim { get { return enterAnim; } }
    public int ContentVersion { get { return contentVersion; } }
    public Action<Track> RowSwipeQueueNext;
    public Action<Track> RowSwipeToggleLike;
    float libSortDirAnim = 1f;
    float libSortDirTarget = 1f;
    bool libToolbarAnimInit = false;
    public bool SkeletonGrid;
    public bool SkeletonHome;
    public bool ShowShuffleFab;
    public Action ShuffleFabClicked;
    public bool ShowRecognitionFab;
    public Action RecognitionFabClicked;
    public bool ShowLibraryFab;
    public string LibraryFabLabel = "";
    public IK LibraryFabIcon = IK.Add;
    public bool LibraryFabCompactOnScroll;
    public Action LibraryFabClicked;
    public Rectangle LibraryFabBounds { get { return fabLibraryRect; } }
    public bool ReorderMode;
    public Action<int, int> ReorderTrackMoved;
    public Action ReorderDragFinished;
    Rectangle heroBackRect = Rectangle.Empty;
    Rectangle heroMoreRect = Rectangle.Empty;
    Rectangle heroUnblockRect = Rectangle.Empty;
    Rectangle heroRadioRect = Rectangle.Empty;
    Rectangle heroShuffleRect = Rectangle.Empty;
    Rectangle heroPlayRect = Rectangle.Empty;
    Rectangle heroSubRect = Rectangle.Empty;
    Rectangle fabShuffleRect = Rectangle.Empty;
    Rectangle fabRecognitionRect = Rectangle.Empty;
    Rectangle fabLibraryRect = Rectangle.Empty;
    bool fabLibraryHover = false;
    bool fabLibraryPressed = false;
    float libFabExpandAnim = 1f;
    float vLibFabExpandAnim = 0f;
    bool paintingUnderlay = false;
    Rectangle activePaintClip = Rectangle.Empty;
    bool InvalidateCarouselRow(int rowIdx)
    {
        if (rowIdx < 0 || rowIdx >= Rows.Count || tops == null || rowIdx + 1 >= tops.Length)
            return false;
        int ry = tops[rowIdx] - scroll;
        int rh = tops[rowIdx + 1] - tops[rowIdx];
        Rectangle rowRect = Rectangle.Intersect(new Rectangle(0, ry - 6, Width, rh + 12), ClientRectangle);
        if (rowRect.IsEmpty) return false;
        Invalidate(rowRect);
        bool overlapsBottom = bottomContentPad > 0 && rowRect.Bottom > Height - bottomContentPad - Dimensions.Dp(12);
        if (overlapsBottom)
            NotifyViewDirty();
        return overlapsBottom;
    }
    bool artistSubscribed = false;

    struct HeroConfetti
    {
        public float X, Y, VX, VY, Size, Rot, VRot, Alpha;
        public Color Col;
    }

    // Hero M3 Expressive springs, confetti & collapsible TopAppBar state
    float[] heroActionPress = new float[4];
    float[] vHeroActionPress = new float[4];
    float[] heroActionHover = new float[4];
    float[] vHeroActionHover = new float[4];
    float[] heroActionCornerL = new float[] { 12f, 16f, 5f, 5f };
    float[] vHeroActionCornerL = new float[4];
    float[] heroActionCornerR = new float[] { 12f, 5f, 5f, 16f };
    float[] vHeroActionCornerR = new float[4];
    float heroSubColorAnim = 0f;
    float vHeroSubColorAnim = 0f;
    float heroAppBarProgress = 0f;
    float vHeroAppBarProgress = 0f;
    int heroPressedBtn = -1;
    int heroLastPressedBtn = -1;
    int heroHoverActionBtn = -1;
    bool heroPressInside = false;
    long heroPressHoldUntil = 0;
    RectangleF[] heroActionRectsF = new RectangleF[4];
    const int StatsPeriodMax = 6;
    float[] statsPeriodPress = new float[StatsPeriodMax];
    float[] vStatsPeriodPress = new float[StatsPeriodMax];
    float[] statsPeriodHover = new float[StatsPeriodMax];
    float[] vStatsPeriodHover = new float[StatsPeriodMax];
    float[] statsPeriodAct = new float[StatsPeriodMax];
    float[] vStatsPeriodAct = new float[StatsPeriodMax];
    float[] statsPeriodCornerL = new float[StatsPeriodMax];
    float[] vStatsPeriodCornerL = new float[StatsPeriodMax];
    float[] statsPeriodCornerR = new float[StatsPeriodMax];
    float[] vStatsPeriodCornerR = new float[StatsPeriodMax];
    readonly RectangleF[] statsPeriodRectsF = new RectangleF[StatsPeriodMax];
    bool statsPeriodStateSynced = false;
    int statsPeriodPressedIdx = -1;
    int statsPeriodLastPressedIdx = -1;
    bool statsPeriodPressInside = false;
    long statsPeriodPressHoldUntil = 0;
    int statsPeriodHoverIdx = -1;

    readonly List<HeroConfetti> confetti = new List<HeroConfetti>();
    bool confettiActive = false;
    readonly Random confettiRng = new Random();

    // Cached Artist layout & pre-rendered bitmap strips to prevent hover/scroll lag
    string cachedHeroTitle = null;
    List<string> cachedHeroTitleLines = null;
    int cachedHeroTitleW = -1;
    int cachedHeroTitleH = 28;
    Bitmap cachedHeroStrip = null;
    Bitmap cachedHeroSrc = null;
    int cachedHeroW, cachedHeroH, cachedHeroBg;
    bool cachedHeroSquare;
    Bitmap cachedAboutStrip = null;
    Bitmap cachedAboutSrc = null;
    int cachedAboutW, cachedAboutH, cachedAboutRad, cachedAboutBg;
    int lastTopHot = -1;
    int lastHeroExtraHot = 0;
    int lastLatestHot = 0;
    bool lastAboutHot = false;
    long lastShimmerPaintMs = 0;
    readonly HashSet<int> gpuPendingArtRows = new HashSet<int>();

    public void TrimCachedStrips()
    {
        if (cachedHeroStrip != null) { ArtLoader.EnqueueDispose(cachedHeroStrip); cachedHeroStrip = null; cachedHeroSrc = null; }
        if (cachedAboutStrip != null) { ArtLoader.EnqueueDispose(cachedAboutStrip); cachedAboutStrip = null; cachedAboutSrc = null; }
    }

    public void RefreshScale()
    {
        cachedHeroTitle = null;
        cachedHeroTitleLines = null;
        cachedHeroTitleW = -1;
        TrimCachedStrips();
        RecalcTops();
        Invalidate();
    }

    int lastSubHoverRow = -1;
    int lastSubHoverItem = -1;

    public Action NearEnd;          // scrolled close to the bottom: load the next page
    int nearEndFor = -1;

    int CurrentTrackH { get { return QueueMode ? Dimensions.QueueItemHeight : TrackH; } }
    int GetRowArtSize() { return QueueMode ? Dimensions.QueueThumbnailSize : SongRowComponent.ArtSize; }

    int GetTopResultHeight(Row r)
    {
        if (r != null && r.TopItem != null && r.TopItem.Kind == 3)
        {
            int subCount = r.TopSubTracks != null ? Math.Min(3, r.TopSubTracks.Count) : 0;
            int cardH = Dimensions.Dp(76) + (subCount > 0 ? (Dimensions.Dp(6) + subCount * SongRowComponent.RowHeight + Dimensions.Dp(8)) : Dimensions.Dp(4));
            return cardH + Dimensions.Dp(10);
        }
        int songCardH = Dimensions.Dp(14) + Dimensions.Dp(64) + Dimensions.Dp(14) + Dimensions.Dp(38) + Dimensions.Dp(14);
        return songCardH + Dimensions.Dp(10);
    }

    int RowH(Row r)
    {
        if (r.IsCollectionHeader) return GetCollectionHeaderHeight(r);
        if (r.IsAlbumHeader) return GetAlbumHeaderHeight(r);
        if (r.Banner) return r.Hero ? GetHeroTotalHeight(r) : BannerH;
        if (r.IsArtistLoadingSkeleton)
        {
            bool isSpacious = Width >= Dimensions.Dp(600);
            int imgSz = isSpacious ? Dimensions.Dp(180) : Dimensions.Dp(135);
            int pad = Dimensions.Dp(16);
            return Dimensions.Dp(10) + Dimensions.Dp(30) + (imgSz + pad * 2) + Dimensions.Dp(16) + Dimensions.Dp(30) + 5 * TrackH + Dimensions.Dp(16);
        }
        if (r.IsLatestRelease)
        {
            if (ArtLoader.DisableImages) return Dimensions.Dp(108);
            bool isSpacious = Width >= Dimensions.Dp(600);
            int imgSz = isSpacious ? Dimensions.Dp(180) : Dimensions.Dp(135);
            int pad = Dimensions.Dp(16);
            return imgSz + pad * 2 + Dimensions.Dp(12);
        }
        if (r.IsAboutRow) return AboutCardHeight(r);
        if (r.IsCardGrid)
        {
            int count = r.Cards != null ? r.Cards.Count : 0;
            if (ArtLoader.DisableImages) return Math.Max(1, count) * SongRowComponent.RowHeight + Dimensions.Dp(8);
            int availW, cols, gap, cardW, artH;
            bool isWide = r.Cards != null && r.Cards.Count > 0 && r.Cards[0].IsWidescreen;
            GetGridMetrics(isWide, out availW, out cols, out gap, out cardW, out artH);
            int numRows = Math.Max(1, (count + cols - 1) / cols);
            return numRows * (artH + Dimensions.Dp(52)) + (r.GridHasMoreBelow ? 0 : Dimensions.Dp(12));
        }
        if (r.IsCardShelf)
        {
            if (ArtLoader.DisableImages) return Dimensions.Dp(78);
            int availW;
            bool isWide = r.Cards != null && r.Cards.Count > 0 && r.Cards[0].IsWidescreen;
            M3CarouselSpec spec = GetCardShelfSpec(isWide, out availW);
            return spec.ItemHeight + spec.CaptionHeight + Dimensions.Dp(14);
        }
        if (r.IsSpeedDial)
        {
            int availW, gap, tileS, rowStride;
            GetSpeedDialMetrics(out availW, out gap, out tileS, out rowStride);
            int artCount = r.SpeedDialArtists != null ? r.SpeedDialArtists.Count : 0;
            int trkCount = r.SpeedDialTracks != null ? r.SpeedDialTracks.Count : 0;
            int count = artCount + trkCount + 1;
            int rowsOnPage = Math.Max(1, Math.Min(3, (count + 2) / 3));
            return rowsOnPage * rowStride + Dimensions.Dp(26);
        }
        if (r.IsQuickPicksGrid) return 4 * SongRowComponent.QuickPickRowHeight + Dimensions.Dp(10);
        if (r.IsMoodGrid)
        {
            int count = r.MoodItems != null ? r.MoodItems.Count : 0;
            int rowsUsed = Math.Min(4, Math.Max(1, count));
            return rowsUsed * Dimensions.Dp(52) + Math.Max(0, rowsUsed - 1) * 5 + Dimensions.Dp(16);
        }
        if (r.IsAutoPlaylistRow)
        {
            int count = r.AutoPlaylists != null ? r.AutoPlaylists.Count : 0;
            if (r.AutoPlaylistListMode || ArtLoader.DisableImages)
                return Math.Max(1, count) * SongRowComponent.RowHeight + Dimensions.Dp(8);
            int availW, cols, gap, cardW, rowPitch;
            GetAutoPlaylistMetrics(out availW, out cols, out gap, out cardW, out rowPitch);
            int rows = Math.Max(1, (Math.Max(1, count) + cols - 1) / cols);
            return rows * rowPitch + Dimensions.Dp(16);
        }
        if (r.IsTopResult) return GetTopResultHeight(r);
        if (r.IsStatsHero) return Dimensions.Dp(92);
        if (r.IsStatsPeriodBar) return Dimensions.Dp(56);
        if (r.IsStatsSummary) return Dimensions.Dp(188);
        if (r.IsStatsChart) return r.ChartMode == 1 ? Dimensions.Dp(296) : Dimensions.Dp(262);
        if (r.IsSearchSuggestion) return r.SuggestionGrouped ? Dimensions.Dp(54) : Dimensions.Dp(50);
        if (r.IsYTItem) return TrackH;
        if (r.IsChipRow) return Dimensions.Dp(48);
        if (r.IsButton) return Dimensions.Dp(44);
        if (r.IsLibraryToolbar) return Dimensions.Dp(42);
        if (r.IsLibrarySearchSpacer) return Math.Max(0, (int)Math.Round(Dimensions.Dp(54) * Math.Max(0f, Math.Min(1f, LibrarySearchExpand))));
        if (r.IsSectionActions) return Dimensions.Dp(48);
        if (r.IsHeader) return r.SubAbove && !string.IsNullOrEmpty(r.Sub) ? Dimensions.Dp(58) : Dimensions.SectionHeaderHeight;
        return CurrentTrackH;
    }
    class Ripple { public int Idx; public float X, Y, T; }
    sealed class CachedArtistRow
    {
        public string TrackSrc;
        public bool Liked;
        public int DlState;
        public float MaxW;
        public int SubX;
        public float RelEndX;
        public List<ArtistHit> RelHits;
    }

    bool playing, loadingCur, skeleton, hasBusy, paintedShimmer, sawShimmer, needHqUpgradePass;
    int hover = -1, sel = -1, rowsVer, contentVersion;
    float[] rowHover = new float[0];
    readonly Dictionary<int, CachedArtistRow> artistHitCache = new Dictionary<int, CachedArtistRow>();
    int artistCacheVer = -1, artistCacheW = -1;
    bool artistCacheSel = false, artistCacheReorder = false, artistCacheQueue = false, artistCacheInlineHeart = false, artistCacheNoImg = false;
    bool mouseIn, hoverArtist;
    int hoverArtistSubIdx = -1;
    ArtistHit downArtistHit;
    float enterAnim = 1f;
    bool dragHoriz;
    bool cpageAnimating;
    double lastHorizAnimPaintMs = 0.0;
    int dragHorizRow = -1;
    int dragHorizAnchorX;
    float dragHorizVelX;
    double dragHorizLastMoveMs = 0.0;
    bool dragVertPending = false;
    int dragVertAnchorY = 0;
    int dragVertStartScroll = 0;
    float dragVertVelY = 0f;
    int swipeRowIdx = -1;
    float swipeRowOffset = 0f;
    bool swipeRowDragging = false;
    int swipeRowAnchorX = 0;
    double dragVertLastMoveMs = 0.0;
    double lastDragPaintMs = 0.0;
    int pendingHorizDirtyRow = -1;
    bool pendingDragBarDirty = false;
    bool dragReorder;
    int dragReorderRow = -1;
    int dragReorderPendingRow = -1;
    int dragReorderMouseY;
    int dragReorderGrabOffY;
    bool dragReorderMoved;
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
    long lastTrackRowAnimMs = 0;
    System.Windows.Forms.Timer holdTimer;
    bool holdArmed;
    bool holdFired;
    int holdRowIdx = -1;
    Point holdPt;

    public TrackList()
    {
        holdTimer = new System.Windows.Forms.Timer();
        holdTimer.Interval = 450;
        holdTimer.Tick += OnHoldTimerTick;
    }

    public override bool IsScrolling { get { return base.IsScrolling || dragHoriz || cpageAnimating || HasActiveHorizAnim(); } }
    protected override int ItemCount { get { return Rows.Count; } }
    protected override int GetItemHeight(int index) { return RowH(Rows[index]); }
    protected override int ContentTailPadding
    {
        get { return (ShowLibraryFab || ShowShuffleFab || ShowRecognitionFab) ? Dimensions.Dp(76) : 16; }
    }

    public int GetLibrarySearchSlotY()
    {
        if (Rows == null || tops == null || tops.Length <= Rows.Count) return -1000;
        for (int i = 0; i < Rows.Count; i++)
        {
            if (Rows[i] != null && Rows[i].IsLibrarySearchSpacer)
                return tops[i] - scroll;
        }
        return -1000;
    }

    public void RefreshTailPadding()
    {
        RecalcTops();
        Invalidate();
    }

    internal bool IsPointOverActiveFab(Point pt)
    {
        return (ShowLibraryFab && !fabLibraryRect.IsEmpty && fabLibraryRect.Contains(pt)) ||
               (ShowShuffleFab && !fabShuffleRect.IsEmpty && fabShuffleRect.Contains(pt)) ||
               (ShowRecognitionFab && !fabRecognitionRect.IsEmpty && fabRecognitionRect.Contains(pt));
    }

    protected override bool NeedsAdditionalFrameTick()
    {
        return needHqUpgradePass || pendingHorizDirtyRow >= 0 || pendingDragBarDirty || HasActiveHorizAnim() ||
               (!ArtLoader.DisableImages && ((playing && !Theme.UiEnhancements && Current != null && Rows.Count > 0) || loadingCur)) ||
               skeleton || hasBusy || paintedShimmer || HasActiveHeroAnim() || HasActiveStatsPeriodAnim() || HasActiveLibFabAnim();
    }

    protected override void OnScrollSettled()
    {
        if (mouseIn) UpdateHover(lastMouse);
    }

    protected override bool OnVirtualFrameTick(float dt)
    {
        if (pendingHorizDirtyRow >= 0)
        {
            int rIdx = pendingHorizDirtyRow;
            pendingHorizDirtyRow = -1;
            lastDragPaintMs = sw.Elapsed.TotalMilliseconds;
            InvalidateCarouselRow(rIdx);
        }
        if (pendingDragBarDirty)
        {
            pendingDragBarDirty = false;
            lastDragPaintMs = sw.Elapsed.TotalMilliseconds;
            Invalidate();
            NotifyViewDirty();
        }
        bool horizActive = StepHorizAnim(dt);
        AnimTick(dt);
        return horizActive || needHqUpgradePass || pendingHorizDirtyRow >= 0 || pendingDragBarDirty || HasActiveHeroAnim() || HasActiveStatsPeriodAnim() || HasActiveLibFabAnim();
    }

    public void PrepareEnter()
    {
        enterAnim = 0f;
        if (LibrarySearchSlotPainted != null) LibrarySearchSlotPainted(-1000);
    }

    public void FinishEnterImmediate()
    {
        Anim.Cancel(Anim.K(this, "enter"));
        enterAnim = 1f;
    }

    bool CanSwipeSongRow(int idx)
    {
        if (SelectionMode || ReorderMode || QueueMode || idx < 0 || idx >= Rows.Count) return false;
        Row r = Rows[idx];
        return r != null && r.T != null && !r.IsHeader && !r.IsCardShelf && !r.IsCardGrid &&
               !r.IsSpeedDial && !r.IsMoodGrid && !r.IsQuickPicksGrid && !r.IsAutoPlaylistRow &&
               !r.Banner && !r.IsSearchSuggestion && !r.IsYTItem && !r.IsAlbumHeader &&
               !r.IsLibraryToolbar && !r.IsSectionActions;
    }

    public void AnimateEnter()
    {
        PrepareEnter();
        Anim.Run(Anim.K(this, "enter"), 0f, 1f, 210, Anim.OutQuart,
            delegate(float v) { enterAnim = v; Invalidate(); },
            delegate { if (!IsDisposed) { enterAnim = 1f; contentVersion++; NotifyViewDirty(); Invalidate(); } });
    }

    public void AnimateLibrarySearchExpand(bool open, Action onFinished)
    {
        Anim.Cancel(Anim.K(this, "libSearchExp"));
        float target = open ? 1f : 0f;
        float start = Math.Max(0f, Math.Min(1f, LibrarySearchExpand));
        int dur = open ? 250 : 200;
        Anim.Run(Anim.K(this, "libSearchExp"), start, target, dur, open ? (Func<float, float>)Anim.OutQuart : Anim.InOut,
            delegate(float v)
            {
                if (IsDisposed) return;
                LibrarySearchExpand = v;
                RecalcTops();
                ClampScroll();
                Invalidate();
                NotifyViewDirty();
            },
            delegate
            {
                if (IsDisposed) return;
                LibrarySearchExpand = target;
                RecalcTops();
                ClampScroll();
                Invalidate();
                NotifyViewDirty();
                if (onFinished != null) onFinished();
            });
    }

    internal void SyncLibraryToolbarAnim(Row r)
    {
        if (r == null) return;
        float td = r.LibSortDesc ? 1f : 0f;
        if (!libToolbarAnimInit)
        {
            libToolbarAnimInit = true;
            libSortDirAnim = td;
            libSortDirTarget = td;
            return;
        }
        if (Math.Abs(libSortDirTarget - td) > 0.01f)
        {
            libSortDirTarget = td;
            Anim.Cancel(Anim.K(this, "libSortDir"));
            Anim.Run(Anim.K(this, "libSortDir"), libSortDirAnim, td, 160, Anim.OutQuart,
                delegate(float v) { if (!IsDisposed) { libSortDirAnim = v; Anim.RequestHighRate(); Invalidate(); } },
                delegate { if (!IsDisposed) { libSortDirAnim = td; Invalidate(); } });
        }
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

    bool ShouldShowHeroAppBar()
    {
        if (Rows.Count == 0 || !Rows[0].Banner || !Rows[0].Hero) return false;
        int imgH = GetHeroImageHeight();
        int topH = GetHeroTopBarHeight();
        int padV = Width >= Dimensions.Dp(960) ? Dimensions.Dp(24) : Dimensions.Dp(16);
        int titleH = MeasureHeroTitleHeight(Rows[0].Head, Width > 0 ? Width : 360);
        int titleBottom = imgH + padV + titleH - scroll;
        return IndexAt(scroll) > 0 || titleBottom <= topH;
    }

    void GetHeroCornerTargets(int k, bool held, out float cL, out float cR)
    {
        float u = Dimensions.UiScale * GetArtistScale();
        float btnH = GetHeroActionHeight();
        float outerRest = btnH * 0.5f;
        float outerPress = btnH * 0.34f;
        float innerRest = Math.Max(3f, 6f * u);
        float innerPress = Math.Max(2f, 3.5f * u);
        if (k == 0)
        {
            float r = held ? Math.Max(4f, 6f * u) : (artistSubscribed ? outerRest : Math.Min(outerRest, Math.Max(10f, 14f * u)));
            cL = r;
            cR = r;
        }
        else if (k == 1)
        {
            cL = held ? outerPress : outerRest;
            cR = held ? innerPress : innerRest;
        }
        else if (k == 2)
        {
            cL = held ? innerPress : innerRest;
            cR = held ? innerPress : innerRest;
        }
        else
        {
            cL = held ? innerPress : innerRest;
            cR = held ? outerPress : outerRest;
        }
    }

    bool HasActiveHeroAnim()
    {
        if (Rows.Count == 0 || !Rows[0].Banner || !Rows[0].Hero) return false;
        if (confettiActive || heroPressedBtn >= 0 || sw.ElapsedMilliseconds < heroPressHoldUntil) return true;
        float appTarget = ShouldShowHeroAppBar() ? 1f : 0f;
        if (Math.Abs(heroAppBarProgress - appTarget) > 0.002f || vHeroAppBarProgress != 0f) return true;
        float subTarget = artistSubscribed ? 1f : 0f;
        if (Math.Abs(heroSubColorAnim - subTarget) > 0.002f || vHeroSubColorAnim != 0f) return true;
        for (int k = 0; k < 4; k++)
        {
            bool held = (heroPressedBtn == k && heroPressInside) ||
                        (heroPressedBtn < 0 && heroLastPressedBtn == k && sw.ElapsedMilliseconds < heroPressHoldUntil);
            float pTgt = held ? 1f : 0f;
            float hTgt = (heroHoverActionBtn == k) ? 1f : 0f;
            float cLTgt, cRTgt;
            GetHeroCornerTargets(k, held, out cLTgt, out cRTgt);
            if (Math.Abs(heroActionPress[k] - pTgt) > 0.002f || vHeroActionPress[k] != 0f) return true;
            if (Math.Abs(heroActionHover[k] - hTgt) > 0.005f || vHeroActionHover[k] != 0f) return true;
            if (Math.Abs(heroActionCornerL[k] - cLTgt) > 0.03f || vHeroActionCornerL[k] != 0f) return true;
            if (Math.Abs(heroActionCornerR[k] - cRTgt) > 0.03f || vHeroActionCornerR[k] != 0f) return true;
        }
        return false;
    }

    int FindStatsPeriodRowIndex()
    {
        if (Rows == null) return -1;
        for (int i = 0; i < Rows.Count; i++)
            if (Rows[i] != null && Rows[i].IsStatsPeriodBar) return i;
        return -1;
    }

    bool HasActiveStatsPeriodAnim()
    {
        int spIdx = FindStatsPeriodRowIndex();
        if (spIdx < 0) return false;
        Row spRow = Rows[spIdx];
        if (spRow.Chips == null || spRow.Chips.Length == 0) return false;
        if (!statsPeriodStateSynced) return true;
        if (statsPeriodPressedIdx >= 0 || sw.ElapsedMilliseconds < statsPeriodPressHoldUntil) return true;
        int n = Math.Min(StatsPeriodMax, spRow.Chips.Length);
        float halfH = Dimensions.DpF(20f), innerRest = Dimensions.DpF(5f), innerPress = Dimensions.DpF(3f);
        long nowMs = sw.ElapsedMilliseconds;
        for (int k = 0; k < n; k++)
        {
            bool isSel = (k == spRow.SelectedChip);
            bool held = (statsPeriodPressedIdx == k && statsPeriodPressInside) ||
                        (statsPeriodPressedIdx < 0 && statsPeriodLastPressedIdx == k && nowMs < statsPeriodPressHoldUntil);
            float pTgt = held ? 1f : 0f;
            float hTgt = (statsPeriodHoverIdx == k) ? 1f : 0f;
            float aTgt = isSel ? 1f : 0f;
            float lTgt = held ? (k == 0 ? halfH : innerPress) : (isSel ? halfH : (k == 0 ? halfH : innerRest));
            float rTgt = held ? (k == n - 1 ? halfH : innerPress) : (isSel ? halfH : (k == n - 1 ? halfH : innerRest));
            if (Math.Abs(statsPeriodPress[k] - pTgt) > 0.002f || vStatsPeriodPress[k] != 0f) return true;
            if (Math.Abs(statsPeriodHover[k] - hTgt) > 0.005f || vStatsPeriodHover[k] != 0f) return true;
            if (Math.Abs(statsPeriodAct[k] - aTgt) > 0.003f || vStatsPeriodAct[k] != 0f) return true;
            if (Math.Abs(statsPeriodCornerL[k] - lTgt) > 0.04f || vStatsPeriodCornerL[k] != 0f) return true;
            if (Math.Abs(statsPeriodCornerR[k] - rTgt) > 0.04f || vStatsPeriodCornerR[k] != 0f) return true;
        }
        return false;
    }

    bool HasActiveLibFabAnim()
    {
        if (!ShowLibraryFab || !LibraryFabCompactOnScroll) return false;
        float tgt = scroll > Dimensions.Dp(48) ? 0f : 1f;
        return Math.Abs(libFabExpandAnim - tgt) > 0.004f || vLibFabExpandAnim != 0f;
    }

    public void InvalidateCurrentCookie()
    {
        if (IsDisposed || !IsHandleCreated || !Visible || Current == null || Rows.Count == 0 || !Theme.UiEnhancements || IsScrolling)
            return;
        int first = Math.Max(0, IndexAt(scroll));
        int qpBandW = SongRowComponent.ArtPaddingX(true) + SongRowComponent.ArtSize + Dimensions.Dp(3);
        int cookiePad = Dimensions.Dp(3);
        for (int i = first; i < Rows.Count && tops[i] - scroll < Height; i++)
        {
            Row r = Rows[i];
            if (r.IsQuickPicksGrid && r.QuickPickTracks != null && r.QuickPickBounds != null)
            {
                int lim = Math.Min(r.QuickPickTracks.Count, r.QuickPickBounds.Length);
                for (int k = 0; k < lim; k++)
                {
                    Track qt = r.QuickPickTracks[k];
                    Rectangle qb = r.QuickPickBounds[k];
                    if (qt != null && qt.Src == Current.Src && !qb.IsEmpty)
                        Invalidate(new Rectangle(qb.X, qb.Y, Math.Min(qb.Width, qpBandW), qb.Height));
                }
            }
            else if (r.IsTopResult && r.TopSubTracks != null && r.TopSubBounds != null)
            {
                int lim = Math.Min(r.TopSubTracks.Count, r.TopSubBounds.Length);
                for (int k = 0; k < lim; k++)
                {
                    Track st = r.TopSubTracks[k];
                    Rectangle sb = r.TopSubBounds[k];
                    if (st != null && st.Src == Current.Src && !sb.IsEmpty)
                        Invalidate(new Rectangle(sb.X, sb.Y, Math.Min(sb.Width, qpBandW), sb.Height));
                }
            }
            else if (r.T != null && (r.T == Current || r.T.Src == Current.Src))
            {
                int rowY = tops[i] - scroll;
                int rh = tops[i + 1] - tops[i];
                int mx = GetRowMarginX(i);
                bool isAlbumGrouped = r.AlbumTrackNo > 0 && !QueueMode;
                int leadShift = GetRowLeadShift();
                int cookieLeft = isAlbumGrouped ? (mx + Dimensions.Dp(10) + leadShift - cookiePad) : (GetRowArtX(i) - cookiePad);
                int cookieRight = (isAlbumGrouped ? (mx + Dimensions.Dp(46) + leadShift) : (GetRowArtX(i) + GetRowArtSize())) + cookiePad;
                int x = Math.Max(mx, cookieLeft);
                int w = Math.Max(1, Math.Min(Width - x, cookieRight - x));
                Invalidate(new Rectangle(x, rowY, w, rh));
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (holdTimer != null)
            {
                holdTimer.Stop();
                holdTimer.Dispose();
                holdTimer = null;
            }
            if (cachedHeroStrip != null) { cachedHeroStrip.Dispose(); cachedHeroStrip = null; }
            if (cachedAboutStrip != null) { cachedAboutStrip.Dispose(); cachedAboutStrip = null; }
            DisposeGpuResources();
        }
        base.Dispose(disposing);
    }

    public void OnThemeChanged()
    {
        if (BackColor != Theme.Bg) BackColor = Theme.Bg;
        if (Visible) Invalidate();
    }

    public void OnScaleChanged()
    {
        RefreshScale();
    }

    public void TrimMemory(bool aggressive)
    {
        if (aggressive) ReleaseTransientGpuMemory();
        else TrimIdleScratch();
        if (aggressive || Rows.Count == 0 || !(Rows[0].Banner && Rows[0].Hero))
            TrimCachedStrips();
    }
}
