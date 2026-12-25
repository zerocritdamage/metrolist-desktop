using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;

// ===============================================================
//  Metrolist Full-Screen Expressive Player View (Material 3)
//  - Built on the Metrolist - Port layout + spring physics
//  - Tonal artwork-tinted M3 palette (surface, secContainer, pastel accent)
//  - Top bar: circular [v] | [ Headphones | Video ] segmented pill | [Cast]
//  - Straight M3 Thick Seekbar + vertical pill thumb (default, never forced squiggly)
//  - Transport spring weights (0.45 : 1.30 : 0.45) with tonal squircles & pastel Play pill
//  - Bottom 5 connected segmented buttons (Queue, Sleep, Shuffle, Lyrics, Repeat) + [⋮]
//  - Lyrics mode with drag-scroll, Re-sync pill, romanization, compact dock + [Fullscreen | ⋯]
//  - 6 M3 overlays: Sleep Timer, Player More Sheet, Tempo & Pitch Sheet,
//    Song Details Sheet, Lyrics Options Sheet, and Equalizer Chooser Modal
// ===============================================================
partial class PlayerView : Control, IUiComponent, IMemoryTrimmable
{
    Bitmap art;
    public Bitmap Art
    {
        get { return art; }
        set { SetArt(value); }
    }
    public Color Tint = Color.FromArgb(40, 40, 40);
    public string Title = "", Artist = "", Album = "", ChannelId = "", TrackSrc = "";
    public List<KeyValuePair<string, string>> Artists;
    public int DurationSec = 0;
    public List<LyricLine> Lines = new List<LyricLine>();
    public bool Synced;
    public string Status = "";

    // Live Player State synced from AppWindow
    public bool IsPlaying;
    public bool IsLiked;
    public bool ShuffleOn;
    public int RepeatMode; // 0 = Off, 1 = All, 2 = One
    public double Progress; // 0..1
    public string TimeCur = "0:00";
    public string TimeTot = "0:00";
    public int VolumePct = 80;
    public string SleepTimerLabel = "";
    public bool ShowInlineLyrics = false;
    public bool FullscreenLyrics = false;
    public bool ShowRomanization = true;
    public bool Occluded = false;
    public int LyricsOffsetMs = 0;
    public string ActiveLyricsProvider = "";

    // Actions wired to AppWindow
    public Action CloseRequested;
    public Action<double> SeekRequested;
    public Action<double> ProgressDragging; // 0..1 realtime scrub
    public Action<double> ProgressCommitted; // 0..1
    public Action ArtistRequested;
    public Action<string, string> SpecificArtistRequested;
    public Action PlayPauseRequested;
    public Action PrevRequested;
    public Action NextRequested;
    public Action ShuffleRequested;
    public Action RepeatRequested;
    public Action LikeRequested;
    public Action ShareRequested;
    public Action QueueRequested;
    public Action<Point> MoreRequested;
    public Action<int> VolumeChanged;
    public Action SleepTimerRequested;
    public Action RadioRequested;
    public Action TranslateToggled;
    public Action LyricsEditRequested;
    public Action LyricsRefetchRequested;
    public Action<LyricsCandidate> LyricsCandidateSelected;
    public Action<List<string>> LyricsShareRequested;
    public Action<int> LyricsSourceSelected;
    public Action<bool> RomanizationToggled;
    public Action<int> LyricsOffsetChanged;
    public Action<int> SheetDragStarted;
    public Action<int> SheetDragMoved;
    public Action<int, float> SheetDragEnded;

    // Main player layout rectangles
    Rectangle closeRect, sleepBadgeRect;
    Rectangle artRect, bigArtRect, smallArtRect, titleRect, artistRect;
    List<ArtistHit> artistHits = new List<ArtistHit>();
    string cachedArtistStr;
    List<KeyValuePair<string, string>> cachedArtistsRef;
    string cachedArtistChanId;
    int cachedArtistScaleVer = -1;
    int cachedArtistX, cachedArtistY, cachedArtistMaxW;
    float cachedArtistUsedW;
    int hoverArtistIdx = -1;
    Rectangle splitLeftRect, splitRightRect;
    Rectangle sliderRect, timeCurRect, timeTotRect;
    Rectangle prevCircleRect, playPillRect, nextCircleRect;
    Rectangle queueOpenBtnRect, sleepBtnRect, shuffleBtnRect, lyricsBtnRect, repeatBtnRect, moreCircleRect;
    Rectangle lyricRect;
    Rectangle lyrCopyBarCopyRect, lyrCopyBarClearRect;
    bool draggingArt = false;
    int artDownX = 0;
    bool artMoved = false;
    bool sheetDragCandidate = false;
    bool sheetDragging = false;
    int sheetDragDownScreenX = 0;
    int sheetDragDownScreenY = 0;
    int sheetLastScreenY = 0;
    int sheetLastTick = 0;
    float sheetDragVelY = 0f;
    int seekOverlayDelta = 0;
    DateTime seekOverlayUntil = DateTime.MinValue;
    DateTime lastArtTapAt = DateTime.MinValue;
    int lastArtTapX = 0;
    HashSet<int> selectedLyricLines = new HashSet<int>();
    System.Windows.Forms.Timer lyricHoldTimer;
    int holdLyricIdx = -1;
    bool holdLyricFired = false;
    DateTime lyricLimitMsgUntil = DateTime.MinValue;
    Bitmap cachedBlurBg = null;
    Image cachedBlurSrc = null;
    bool cachedBlurLight = false;
    bool cachedBlurGpu = false;

    // Transport & M3 Expressive spring physics (dampingRatio = 0.6f, stiffness = 500f -> omega = 22.36f)
    float wPrevAnim = 0.60f, wPlayAnim = 1.90f, wNextAnim = 0.60f;
    float vPrevAnim = 0f, vPlayAnim = 0f, vNextAnim = 0f;
    float playCornerAnim = 20f, vPlayCornerAnim = 0f;
    int pressedTransportBtn = 0; // 0 = none, 1 = prev, 2 = play/pause, 3 = next
    int lastPressedTransportBtn = 0;
    DateTime transportPressHoldUntil = DateTime.MinValue;

    int pressedSplitBtn = 0, lastSplitPressed = 0; // 0 = none, 1 = left, 2 = right
    DateTime splitPressHoldUntil = DateTime.MinValue;
    float splitLeftPressAnim = 0f, vSplitLeftPressAnim = 0f;
    float splitRightPressAnim = 0f, vSplitRightPressAnim = 0f;
    float splitLeftCornerR = 5f, vSplitLeftCornerR = 0f;
    float splitRightCornerL = 5f, vSplitRightCornerL = 0f;
    float[] splitHoverAnim = new float[2], vSplitHoverAnim = new float[2];
    RectangleF splitLeftRectF, splitRightRectF;
    float likeActiveAnim = 0f, vLikeActiveAnim = 0f;

    int pressedBotBtn = -1, lastPressedBotBtn = -1;
    bool botPressInside = false;
    int hoverBotIdx = -1;
    DateTime botPressHoldUntil = DateTime.MinValue;
    float[] botPressAnim = new float[5], vBotPressAnim = new float[5];
    float[] botActAnim = new float[5], vBotActAnim = new float[5];
    float[] botHoverAnim = new float[5], vBotHoverAnim = new float[5];
    float[] botCornerL = new float[] { 20f, 5f, 5f, 5f, 5f }, vBotCornerL = new float[5];
    float[] botCornerR = new float[] { 5f, 5f, 5f, 5f, 20f }, vBotCornerR = new float[5];
    bool botStateSynced = false;
    RectangleF[] botRectsF = new RectangleF[5];

    DateTime recentSeekHoldUntil = DateTime.MinValue;

    public bool IsDraggingSeek { get { return draggingSeek; } }
    public bool RecentSeekHold { get { return DateTime.Now < recentSeekHoldUntil; } }
    public bool HasActiveOverlay { get { return overlayMode != 0; } }
    public bool ShowingLyrics { get { return IsLyricsVisible(); } }

    // Overlays: 0=None, 1=SleepTimer, 5=LyricsOptions, 7=LyricsSearch, 8=LyricsProvider
    int overlayMode = 0;
    float sheetAnim = 0f;
    float modalAnim = 1f;
    bool modalClosing = false;
    Rectangle sheetRect;
    readonly SheetDragDismiss lyrSheetDrag = new SheetDragDismiss();

    Rectangle modalCardRect;
    int hoverModalBtn = -1;

    // 5. Lyrics options sheet state & inline LyricsOffsetEditor
    bool lyricsSourcesOpen = false;
    bool showOffsetEditor = false;
    bool draggingOffsetSlider = false;
    string copiedFeedback = "";
    DateTime copiedFeedbackUntil = DateTime.MinValue;
    Rectangle lyrTileEditRect, lyrTileRefetchRect, lyrTileSourcesRect, lyrTileCopyRect;
    Rectangle lyrSwTranslateRect, lyrSwRomanizeRect, lyrOffsetRowRect;
    Rectangle lyrSearchBtnRect;
    Rectangle offEditorCardRect, offSliderRect, offMinus50Rect, offPlus50Rect, offResetBtnRect, offDoneBtnRect;
    Rectangle[] lyrSourceOptRects = new Rectangle[8];
    static readonly string[] LyrSourceLabels = new string[]
    {
        "Auto", "BetterLyrics", "LrcLib", "lrc.red", "Unison", "KuGou", "Paxsenix", "NetEase"
    };
    static readonly int[] LyrSourceIds = new int[] { 0, 2, 1, 5, 6, 4, 7, 3 };

    int hoverBtn = -1;
    bool draggingSeek;
    double dragSeekVal;

    double pos;
    double smoothPos;
    double smoothPosLastClockSec;
    int cur = -1;
    int exitWordLineIdx = -1;
    double exitWordStartAdj = 0.0;
    DateTime exitWordUntil = DateTime.MinValue;
    int gapAnimAfterIdx = -2;
    float gapAnimOpen = 0f;
    sealed class RubySpan
    {
        public int FirstWordIdx;
        public int LastWordIdx;
        public string MainText;
        public string RomText;
        public float SpanX;
        public float SpanW;
        public float MainX;
        public float MainW;
        public float RomX;
        public float RomW;
    }

    sealed class WordLineLayoutCache
    {
        public float BoxWidth;
        public Font FontRef;
        public Font RomFontRef;
        public string LineRomRef;
        public bool ShowRuby;
        public bool HasRubyRom;
        public bool MeasuredWithDirectWrite;
        public float MainRowH;
        public float RomRowH;
        public float LineH;
        public List<string> RowTexts;
        public List<float> RowWidths;
        public List<List<int>> RowWordIndices;
        public List<List<RubySpan>> RowRubySpans;
        public int[] WordRow;
        public float[] WordStartX;
        public float[] WordEndX;
        public float[] WordMainLocStart;
        public float[] WordMainLocEnd;
        public float[] WordRomLocStart;
        public float[] WordRomLocEnd;
        public float[] WordTextWidth;
        public float[] WordRomWidth;
        public bool[] WordIsLastOnRow;
    }
    readonly Dictionary<LyricLine, WordLineLayoutCache> wordLayoutCache = new Dictionary<LyricLine, WordLineLayoutCache>();
    float scrollY, vScrollY, userOffset;
    float lyricsAnim = 0f, vLyricsAnim = 0f;
    float fullscreenAnim = 0f, vFullscreenAnim = 0f;
    Bitmap lyricLayer = null;
    IntPtr lyricLayerHbm = IntPtr.Zero;
    Bitmap intervalRingBmp = null;
    int intervalRingGen = 0;
    bool lyricLayerHbmDirty = true;
    bool lyricLayerValid = false;
    string lyricLayerSig = "";
    int lyricLayerGen = 0;
    Direct2DPresenter gpuPresenter = null;
    Bitmap gpuChromeLayer = null;
    string gpuChromeSig = "";
    int gpuChromeGen = 0;
    Bitmap gpuSliderLayer = null;
    string gpuSliderSig = "";
    int gpuSliderGen = 0;
    Bitmap gpuTopBarLayer = null;
    string gpuTopBarSig = "";
    int gpuTopBarGen = 0;
    Bitmap gpuInfoLayer = null;
    string gpuInfoSig = "";
    int gpuInfoGen = 0;
    Bitmap gpuTransportLayer = null;
    string gpuTransportSig = "";
    int gpuTransportGen = 0;
    Bitmap gpuBottomLayer = null;
    string gpuBottomSig = "";
    int gpuBottomGen = 0;
    Bitmap gpuVinylLayer = null;
    string gpuVinylSig = "";
    int gpuVinylGen = 0;
    float vinylAngle = 0f;
    float vinylSpeed = 0f;
    float vinylPulsePhase = 0f;
    float vinylPaintAccum = 0f;
    int playerBandX = 0;
    int playerBandW = 0;
    int[] lyricMaskBuf = null;
    float wordLyricAccum = 0f;
    float lyricAnimPaintAccum = 0f;
    float lyrTransPaintAccum = 0f;
    float overlaySearchPaintAccum = 0f;
    bool lyrTransPendingFinal = false;
    float sliderWaveAccum = 0f;
    long lastLyricLayerBuildMs = 0;
    bool lyricAnimPendingFinal = false;
    bool lyricHasTopFade = false;
    bool lyricHasBotFade = false;
    long lastSeekDragPaintMs = 0;
    bool autoScrollEnabled = true;
    bool hasMultiSinger = false;
    bool draggingLyrics, lyricDragMoved, hoverResync;
    int lyricDragStartY;
    float lyricDragStartOff;
    Rectangle resyncBtnRect = Rectangle.Empty;
    float[] hs = new float[0], ts = new float[0], th = new float[0], rh = new float[0], bh = new float[0];
    float[] lineScaleAnim = new float[0], lineAlphaAnim = new float[0], lineStaggerY = new float[0], lineLiftAnim = new float[0];
    float totalH;
    int laidW = -1, ver, laidVer = -1, laidTextSize = -1;
    bool laidWithDirectWrite = false;
    Bitmap bg;
    Bitmap bgWithScrim;
    IntPtr bgSmHbm = IntPtr.Zero;
    IntPtr scrimSmHbm = IntPtr.Zero;
    IntPtr scrimWorkHbm = IntPtr.Zero;
    int scrimSmW = 0, scrimSmH = 0;
    string bgWithScrimKey = "";
    Bitmap prevBg;

    void FreeScrimHBitmaps()
    {
        Gfx.DeleteHBitmap(ref bgSmHbm);
        Gfx.DeleteHBitmap(ref scrimSmHbm);
        Gfx.DeleteHBitmap(ref scrimWorkHbm);
        scrimSmW = 0;
        scrimSmH = 0;
    }
    float bgFadeT = 1f;
    string bgKey = "";
    string gpuDirectBgKey = "";
    Color gpuBgCurTop = Color.Empty;
    Color gpuBgCurBot = Color.Empty;
    Color gpuBgPrevTop = Color.Empty;
    Color gpuBgPrevBot = Color.Empty;
    Bitmap prevBlurBg = null;
    int gpuBlurGen = 0;
    int gpuPrevBlurGen = 0;
    Bitmap prevArtSnap;
    float artFadeT = 1f;
    double lastPaintedSliderProg = -1.0;
    string lastPaintedTimeCur = null;
    string lastPaintedTimeTot = null;
    Func<float, bool> frameSub;
    Stopwatch clock = Stopwatch.StartNew();

    static Font LyProviderFont { get { return Theme.PxFont("Segoe UI", 9.2f, FontStyle.Regular); } }
    static readonly float[] LySizes = { 21.0f, 27.0f, 31.5f };
    static readonly float[] LyBgSizes = { 13.0f, 16.7f, 19.5f };
    static readonly float[] RomSizes = { 13.0f, 16.7f, 19.5f };
    static readonly float[] TransSizes = { 13.0f, 16.7f, 19.5f };
    static Font GetLyricMainFont() { return Theme.PxFont("Segoe UI", LySizes[Math.Max(0, Math.Min(2, Theme.LyricsTextSize))], FontStyle.Bold); }
    static Font GetLyricBgFont() { return Theme.PxFont("Segoe UI", LyBgSizes[Math.Max(0, Math.Min(2, Theme.LyricsTextSize))], FontStyle.Bold); }
    static Font GetLyricRomFont() { return Theme.PxFont("Segoe UI Semibold", RomSizes[Math.Max(0, Math.Min(2, Theme.LyricsTextSize))], FontStyle.Bold); }
    static Font GetLyricTransFont() { return Theme.PxFont("Segoe UI", TransSizes[Math.Max(0, Math.Min(2, Theme.LyricsTextSize))], FontStyle.Regular); }
    static Font ResyncFont { get { return Theme.PxFont("Segoe UI", 9.2f, FontStyle.Bold); } }
    static Font TitleFont { get { return Theme.PxFont("Segoe UI Semibold", 15.0f, FontStyle.Bold); } }
    static Font ArtistFont { get { return Theme.PxFont("Segoe UI", 10.8f, FontStyle.Regular); } }
    static Font PlayPillFont { get { return Theme.PxFont("Segoe UI Semibold", 12.8f, FontStyle.Bold); } }
    static Font TimeFont { get { return Theme.PxFont("Segoe UI", 8.5f, FontStyle.Regular); } }
    static Font DialogTitleFont { get { return Theme.PxFont("Segoe UI Semibold", 14f, FontStyle.Bold); } }
    static Font ClockNumFont { get { return Theme.PxFont("Segoe UI Semibold", 24f, FontStyle.Bold); } }
    static Font SheetItemTitleFont { get { return Theme.PxFont("Segoe UI", 10.2f, FontStyle.Regular); } }
    static Font SheetItemTitleBold { get { return Theme.PxFont("Segoe UI Semibold", 10.2f, FontStyle.Bold); } }
    static Font SheetItemSubFont { get { return Theme.PxFont("Segoe UI", 8.8f, FontStyle.Regular); } }
    static Font TileLabelFont { get { return Theme.PxFont("Segoe UI", 8.8f, FontStyle.Regular); } }

    public void RefreshScale()
    {
        laidW = -1;
        cachedArtistScaleVer = -1;
        lyricLayerValid = false;
        wordLayoutCache.Clear();
        Invalidate();
    }

    public PlayerView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        frameSub = StepFrame;
        Anim.Subscribe(frameSub, Anim.RateTier.Ambient);
        lyricHoldTimer = new System.Windows.Forms.Timer();
        lyricHoldTimer.Interval = 450;
        lyricHoldTimer.Tick += delegate
        {
            lyricHoldTimer.Stop();
            if (holdLyricIdx >= 0 && holdLyricIdx < Lines.Count)
            {
                holdLyricFired = true;
                draggingLyrics = false;
                Capture = false;
                ToggleLyricSelection(holdLyricIdx);
            }
        };
    }

    bool IsWideLayout()
    {
        return false;
    }

    bool IsLyricsVisible()
    {
        return ShowInlineLyrics || lyricsAnim > 0.01f || IsWideLayout();
    }

    void ToggleLyricSelection(int i)
    {
        if (i < 0 || i >= Lines.Count) return;
        if (selectedLyricLines.Contains(i)) selectedLyricLines.Remove(i);
        else if (selectedLyricLines.Count < 5) selectedLyricLines.Add(i);
        else lyricLimitMsgUntil = DateTime.Now.AddSeconds(2);
        Invalidate(lyricRect);
    }

    int HitLyricLine(Point pt)
    {
        if (!lyricRect.Contains(pt) || ts.Length != Lines.Count) return -1;
        for (int i = 0; i < Lines.Count; i++)
        {
            float y = LineY(i);
            if (pt.Y >= y && pt.Y < y + hs[i]) return i;
        }
        return -1;
    }

    // Unified Material 3 palette helpers
    Color BgCol() { return Theme.PlayerBgColor; }
    Color SurfaceCol() { return Theme.PlayerSurfaceColor; }
    Color SurfaceHighCol() { return Theme.PlayerSurfaceHighColor; }
    Color SecContCol() { return Theme.Container; }
    Color OnSecCol() { return Theme.OnContainer; }
    static bool UsesDarkPlayerBackdrop() { return Theme.PlayerBgStyle == 1 || Theme.PlayerBgStyle == 2; }
    Color AccentCol() { return Theme.Accent; }
    Color OnAccentCol() { return Theme.OnAccent; }
    Color TextCol() { return UsesDarkPlayerBackdrop() ? Color.White : Theme.Text; }
    Color MutedCol() { return UsesDarkPlayerBackdrop() ? Color.FromArgb(186, 255, 255, 255) : Theme.Muted; }
    Color OutlineCol() { return Theme.Border; }

    public void CloseOverlay()
    {
        lyrSheetDrag.Cancel(this);
        modalClosing = true;
        HideInAppSearchInputs();
        lyrPickGen++;
        lyrPickSearching = false;
        bool isSheet = overlayMode == 5;
        if (isSheet && sheetAnim > 0.05f)
        {
            SheetOverlayBase.RunSheetTween(this, "sheet", sheetAnim, 0f, 190, Anim.InOut,
                delegate(float v) { sheetAnim = v; },
                delegate
                {
                    overlayMode = 0;
                    sheetAnim = 0f;
                    modalClosing = false;
                    HideInAppSearchInputs();
                    if (!IsDisposed) Invalidate();
                });
        }
        else if ((overlayMode == 7 || overlayMode == 8) && modalAnim > 0.05f)
        {
            SheetOverlayBase.RunSheetTween(this, "modal", modalAnim, 0f, 160, Anim.InOut,
                delegate(float v) { modalAnim = v; },
                delegate
                {
                    overlayMode = 0;
                    sheetAnim = 0f;
                    modalAnim = 1f;
                    modalClosing = false;
                    HideInAppSearchInputs();
                    if (!IsDisposed) Invalidate();
                });
        }
        else if (overlayMode != 0)
        {
            overlayMode = 0;
            sheetAnim = 0f;
            modalAnim = 1f;
            modalClosing = false;
            HideInAppSearchInputs();
            Invalidate();
        }
    }

    public void OpenLyricsOptionsSheet()
    {
        lyrSheetDrag.Cancel(this);
        modalClosing = false;
        HideInAppSearchInputs();
        overlayMode = 5;
        lyricsSourcesOpen = false;
        sheetAnim = 0f;
        SheetOverlayBase.RunSheetTween(this, "sheet", 0f, 1f, 200, Anim.OutQuart,
            delegate(float v) { sheetAnim = v; }, null);
    }

    static Bitmap CopyArtSnapshot(Bitmap src)
    {
        if (src == null || src.Width <= 0 || src.Height <= 0) return null;
        try
        {
            Bitmap copy = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(copy))
                g.DrawImageUnscaled(src, 0, 0);
            return copy;
        }
        catch
        {
            return null;
        }
    }

    void StartArtCrossfade()
    {
        artFadeT = 0f;
        Anim.Run(Anim.K(this, "artfade"), 0f, 1f, 360, Anim.Out,
            delegate(float v)
            {
                if (IsDisposed) return;
                artFadeT = v;
                if (!artRect.IsEmpty) Invalidate(Rectangle.Inflate(artRect, 4, 4));
                else Invalidate();
            },
            delegate
            {
                if (IsDisposed) return;
                artFadeT = 1f;
                if (prevArtSnap != null)
                {
                    ArtLoader.EnqueueDispose(prevArtSnap);
                    prevArtSnap = null;
                }
                if (!artRect.IsEmpty) Invalidate(Rectangle.Inflate(artRect, 4, 4));
                else Invalidate();
            });
    }

    void CancelArtCrossfade()
    {
        Anim.Cancel(Anim.K(this, "artfade"));
        artFadeT = 1f;
        if (prevArtSnap != null)
        {
            ArtLoader.EnqueueDispose(prevArtSnap);
            prevArtSnap = null;
        }
    }

    void SetArt(Bitmap next)
    {
        if (object.ReferenceEquals(art, next)) return;
        if (Visible && !IsDisposed)
        {
            if (art != null)
            {
                Anim.Cancel(Anim.K(this, "artfade"));
                if (prevArtSnap != null) ArtLoader.EnqueueDispose(prevArtSnap);
                prevArtSnap = CopyArtSnapshot(art);
            }
            art = next;
            if (prevArtSnap != null)
            {
                if (next != null) StartArtCrossfade();
                else artFadeT = 0f;
            }
            else
            {
                artFadeT = 1f;
            }
        }
        else
        {
            art = next;
            CancelArtCrossfade();
        }
    }

    public void OnThemeChanged()
    {
        if (Visible)
        {
            if (!Theme.IsGliding)
            {
                bgKey = "";
                gpuDirectBgKey = "";
                lastLyricLayerBuildMs = 0;
            }
            Invalidate();
        }
    }

    public void OnScaleChanged()
    {
        RefreshScale();
    }

    public void TrimMemory(bool aggressive)
    {
        if (aggressive) TrimBackdropCaches(true);
        else if (!Visible) TrimBackdropCaches(false);
    }
}
