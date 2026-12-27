using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow : Form
{
    enum ViewKind { Home, Search, ListenTogether, Playlists, Collection, Explore, Stats, History, Offline, Artist, ArtistItems, Album, Browse, Settings }

    [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);
    static readonly string[] AudioExts = { ".mp3", ".m4a", ".m4b", ".aac", ".wma", ".wav", ".flac", ".ogg", ".opus", ".webm", ".weba", ".mka", ".aiff", ".aif" };

    // ---- engine ----
    bool EngOk { get { return mpvEngine != null; } }

    // ---- library / queue ----
    List<Track> library = new List<Track>();
    Dictionary<string, Track> byPath = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase);
    List<Track> queue = new List<Track>(), baseQueue = new List<Track>();
    int qIndex = -1;
    Track cur;
    bool shuffle;
    int repeat;                       // 0 off, 1 all, 2 one
    bool expectPlaying, sawPlaying;
    DateTime loadStart = DateTime.Now;
    int failCount;
    int volume = 80;
    bool muted;
    List<string> folders = new List<string>();
    List<Playlist> playlists = new List<Playlist>();
    HashSet<string> likedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    bool trayClose = true, lyricsOnline = true, onboardingDone = false, exiting, skipSaveOnExit;
    bool autoPlayRadio = true, autoplayFetching = false, autoplayChipsFetching = false;
    int autoplayQueueStart = -1;
    int autoplayReqGen = 0;
    List<RadioChip> autoplayChips = new List<RadioChip>();
    int autoplayChipIndex = 0;
    string autoplaySeedVideoId = "";
    int closeAction = 0; // 0 = ask, 1 = minimize to tray, 2 = close app
    bool startMinimizedWithWindows = true;
    bool launchMinimizedArg = false;
    bool hasSavedWinBounds = false;
    int savedWinX, savedWinY, savedWinW, savedWinH;
    ViewKind view = ViewKind.Home;
    Queue<Track> metaQueue = new Queue<Track>();
    bool metaDirty;
    DateTime lastMetaRefresh = DateTime.MinValue;
    Random rnd = new Random();

    // ---- online + offline cache ----
    Dictionary<string, Track> onlineAll = new Dictionary<string, Track>();
    HashSet<string> kept = new HashSet<string>();
    List<Track> onlineResults = new List<Track>();
    string onlineStatus = "", onlineQuery = "";
    int searchGen, playGen;
    Track cacheAfterPlay;
    StreamFormatInfo curStreamInfo;
    bool waitingForCache, awaitingStreamResolve, srcIsFile = true, lastLoading;
    int lastDlErrTick = unchecked(Environment.TickCount - 10000);
    Dictionary<string, string> cacheMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    Dictionary<string, string> dlMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    string downloadFolder = "";
    int downloadQuality = 0; // 0=Best M4A, 1=Data Saver M4A, 2=Best Opus (WebM)
    Dictionary<string, Job> jobs = new Dictionary<string, Job>();
    List<string> history = new List<string>();
    List<HistoryEntry> historyEntries = new List<HistoryEntry>();
    bool cacheEnabled = true, playerWanted;
    int cacheLimitMB = 2048;
    int prefetchGen = -1, hoverIdx = -1;
    float barArtAmt;
    System.Windows.Forms.Timer hoverTimer;
    string lastDlText = "";
    static readonly string[] CacheExts = { ".m4a", ".mp4", ".mp3", ".aac", ".webm", ".opus" };

    // ---- Metrolist Floating Navigation & TopAppBar ----
    IconBtn btnTopHistory, btnTopTogether, btnTopAccount, btnTopAdd;
    IconBtn btnColEdit, btnColMore, btnColUpload;
    FloatingNavBarControl floatingNav;
    SelectionTopBarControl selectionTopBar;
    float artCookieAngle = 0f;
    float artCookieSettleTarget = -1f;
    bool wasCookiePlaying = false;
    string lastDisplayDevice = "";
    Func<float, bool> cookieFrameSub;
    int debugFpsLimit = 120;
    bool ecoMode = false;
    bool debugGpuAccel = true;
    bool thumbDirtyPending = false;
    int lastThumbPaintTick = 0;
    ListenTogetherView listenTogetherView;
    ListenTogetherJoinToast listenTogetherJoinToast;
    EqualizerSheetOverlay equalizerSheet;
    SleepTimerOverlay sleepTimerOverlay;
    DownloadOverlay downloadOverlay;
    AccountDialogOverlay accountDialog;
    HashSet<string> pinnedSpeedDial = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    List<string> pinnedSpeedDialOrder = new List<string>();
    ToolTip tips = new ToolTip();

    // ---- filter chips & Metrolist state ----
    int homeMoodChip = -1;
    List<Track> moodTracks = new List<Track>();
    bool moodLoading = false;
    List<HomeChip> liveHomeChips = new List<HomeChip>();
    List<HomeSectionData> liveHomeSections = new List<HomeSectionData>();
    List<MoodAndGenreItem> liveMoodsAndGenres = new List<MoodAndGenreItem>();
    bool liveHomeLoaded = false, liveHomeLoading = false;
    bool homeBgDirty = false;
    System.Windows.Forms.Timer homeBgRefreshTimer;
    DateTime lastHomeBgRefreshAt = DateTime.MinValue;
    List<Track> pendingRelatedSongs = null;
    List<DiscographyItem> pendingCommunityPlaylists = null;
    bool hasPendingTrackRelated = false;
    List<Row> cachedHomeRows = null;
    bool homeRowsInvalidated = true;
    int searchFilterChip = 0;
    List<SearchSummarySection> searchSummarySections = new List<SearchSummarySection>();
    List<SearchYTItem> searchFilteredItems = new List<SearchYTItem>();
    List<Metrolist.Plugins.PluginSearchSection> pluginSearchSections = new List<Metrolist.Plugins.PluginSearchSection>();
    Metrolist.Plugins.ISearchProviderPlugin activePluginSearchProvider = null;
    Dictionary<string, Track> pluginResolvedTrackCache = new Dictionary<string, Track>(StringComparer.OrdinalIgnoreCase);
    List<string> searchSuggestQueries = new List<string>();
    List<SearchYTItem> searchSuggestItems = new List<SearchYTItem>();
    List<string> searchHistoryTerms = new List<string>();
    List<RecentSearchItem> recentSearchItems = new List<RecentSearchItem>();
    int libraryFilterChip = -1;
    int librarySortIdx = 0;
    bool librarySortDesc = true;
    bool libraryGridView = true;
    bool librarySearchOpen = false;
    string librarySearchQuery = "";
    bool settingsReturnDirect = false;
    NewPlaylistMenuOverlay newPlaylistMenu;
    CreatePlaylistOverlay createPlaylistOverlay;
    EditArtistAliasOverlay editArtistAliasOverlay;
    SensitiveBackupOverlay sensitiveBackupOverlay;
    PlaylistImportSheetOverlay playlistImportSheet;
    SelectionMenuOverlay selectionMenuOverlay;
    EditCoverOverlay editCoverOverlay;
    AddSongSheetOverlay addSongSheet;
    CustomTitleBar titleBar;
    CloseConfirmOverlay closeConfirmOverlay;
    UninstallConfirmOverlay uninstallConfirmOverlay;
    FileDropOverlay fileDropOverlay;
    MpvInstallOverlay mpvInstallOverlay;
    WrappedStoryOverlay wrappedOverlay;
    StatisticsDateRangeOverlay statsDateOverlay;
    WrappedSoundtrackPlayer wrappedSoundtrack;
    bool wrappedPausedMain = false;
    AppUpdateOverlay appUpdateOverlay;
    UpdateAvailableOverlay updateAvailableOverlay;
    WhatsNewSheetOverlay whatsNewSheet;
    AppUpdateReleaseInfo pendingUpdateInfo;
    DateTime lastUpdateCheckUtc = DateTime.MinValue;
    bool startupUpdateChecked = false;
    CornerResizeGripForm cornerResizeGrip;
    FloatingVolumeBallForm volumeBall;
    ResizeOverlay resizeOverlay;
    bool isCornerResizing = false;
    float pendingCornerScale = 0f;
    BackMouseMessageFilter backMouseFilter;
    ResizeBorderMessageFilter resizeBorderFilter;
    internal int TitleBarHeight { get { return GetTitleBarHeight(); } }
    SearchBox librarySearchBox;
    string colKey = "", colTitle = "";
    IK colIcon = IK.List;
    int colArtStyle = 5;
    Playlist colPlaylist = null;
    int colSortIdx = 0;
    bool colSortDesc = true;
    bool colReorderMode = false;
    bool colSearchOpen = false;
    string colSearchQuery = "";
    Dictionary<string, string> autoPlaylistCovers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    int offlinePlaylistFilterIdx = 0;
    bool offlineFilterExclude = false;
    int offlineSortIdx = 0;
    int statsRangeIdx = 5;
    int statsPeriodMode = 0; // 0 = Continuous, 1 = Calendar
    int statsPresetRangeIdx = 5;
    static readonly string[] StatsRanges = { "1 week", "1 month", "3 months", "6 months", "1 year", "Lifetime" };
    DateTime statsCustomFrom = DateTime.Today.AddDays(-30);
    DateTime statsCustomTo = DateTime.Today;
    List<Track> exploreCharts = new List<Track>();
    List<DiscographyItem> exploreNewAlbums = new List<DiscographyItem>();
    bool exploreLoaded = false, exploreLoading = false;
    DateTime sleepTimerUntil = DateTime.MinValue;
    bool sleepStopAtTrackEnd = false;
    bool sleepStopWhenTimerEnds = false;
    bool sleepFadeOut = false;
    int sleepDefaultMinutes = 15;
    bool sleepStopWhenTimerEndsDefault = false;
    bool sleepFadeOutDefault = false;
    bool sleepFadeActive = false;
    bool lyricsRomanization = true;
    int lyricsOffsetMs = 0;
    bool queueLocked = false;
    int queueFilter = 0; // 0=All, 1=UpNext, 2=Liked, 3=Downloaded
    HashSet<string> dislikedTracks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    HashSet<string> blockedArtists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    HashSet<string> subscribedArtists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    HashSet<string> hiddenHomeItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    List<SyncedArtistInfo> syncedAccountArtists = new List<SyncedArtistInfo>();
    List<SyncedAlbumInfo> syncedAccountAlbums = new List<SyncedAlbumInfo>();
    List<SyncedPodcastInfo> syncedAccountPodcasts = new List<SyncedPodcastInfo>();
    List<string> syncedSavedEpisodeSrcs = new List<string>();
    bool ytmTwoWaySync = true;
    bool accountLibrarySyncing = false;
    int accountLibrarySyncGen = 0;
    DateTime lastAccountLibrarySyncUtc = DateTime.MinValue;
    Playlist pendingRemoteMovePlaylist = null;
    string pendingRemoteMoveSrc = "";
    UndoSnackbarControl undoSnackbar;
    StartupSplashOverlay startupSplash;
    bool startupSplashDone;
    bool postStartupTasksRan;

    string browseTitle = "", browseId = "", browseParams = "";
    bool browseLoading = false;
    int browseGen = 0;
    List<HomeSectionData> browseSections = new List<HomeSectionData>();
    List<ShelfCard> browseStaticCards = new List<ShelfCard>();
    List<Track> browseStaticTracks = new List<Track>();
    bool browseRankedList = false;
    ViewKind browseParentView = ViewKind.Home;

    // ---- stream banner / recommendations ----
    string artistAvatar = "", artistBanner = "", artistSubs = "", artistAudience = "", artistViewCount = "", artistBio = "";
    string artistRadioPlaylistId = "", artistRadioVideoId = "";
    bool artistVerified;
    readonly object artistAvatarSync = new object();
    readonly Dictionary<string, string> artistAvatarUrlCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> artistChannelIdCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> artistAudienceCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> artistAvatarPending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    List<Track> recTracks = new List<Track>();
    List<Track> lastPlayedRelatedSongs = new List<Track>();
    List<Track> homeTrendingTracks = new List<Track>();
    List<DiscographyItem> homeCommunityPlaylists = new List<DiscographyItem>();
    List<DiscographyItem> homeChartPlaylists = new List<DiscographyItem>();
    bool recLoading, recsEnabled = true;
    DateTime recAt = DateTime.MinValue;
    int recGen, relatedPlayGen;
    double listenSec;
    LyricsResult curLyrics;
    bool romStarted;
    string onlineToken;
    List<HomeSection> homeSections = new List<HomeSection>();
    readonly int sessionSeed = Guid.NewGuid().GetHashCode();
    int recRound;
    System.Windows.Forms.Timer suggestTimer;
    int suggestGen;
    int lyricsSource;
    List<OnlineItem> artistPool = new List<OnlineItem>();
    int artistShown;
    string artistToken;
    bool artistFetching, artistWantMore, songsOnly = true;
    bool loadingMore;

    // ---- artist page ----
    string artistName = "", artistChannel = "", artistErr = "";
    List<Track> artistTracks = new List<Track>();
    List<DiscographyItem> artistDiscography = new List<DiscographyItem>();
    bool artistLoading, searching;
    int artistGen;
    ViewKind backView = ViewKind.Home;
    readonly Dictionary<ViewKind, int> savedViewScroll = new Dictionary<ViewKind, int>();
    readonly Dictionary<ViewKind, Dictionary<string, float>> savedViewHorizScroll = new Dictionary<ViewKind, Dictionary<string, float>>();

    // ---- playback engine ----
    MpvDeck mpvEngine;
    bool bootContentReady;
    volatile bool bootWarmupDone;
    int bootWarmupRemaining;

    // ---- settings page ----
    enum SettingsSub
    {
        Root, Appearance, PlayerAudio, Content, Lyrics, IslandTray, Plugins, PluginDetail, Privacy, Storage, Backup, About
#if METROLIST_DEV
        , Debug, DebugPerformance, DebugToasts, DebugAudio, DebugGallery, DebugDiagnostics
#endif
    }
    SettingsView settingsView;
    SettingsSub settingsSub = SettingsSub.Root;
    string activePluginSettingsId = "";
    PluginFieldEditOverlay pluginFieldEditOverlay;
    PluginApplyOverlay pluginApplyOverlay;
    bool pluginApplyBusy = false;
    System.Windows.Forms.Timer pluginApplyDebounceTimer;
    bool? pendingPluginsMasterEnabled;
    readonly Dictionary<string, bool> pendingPluginEnabledChanges = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    string pendingPluginDisableReturnId = "";
    long cacheBytes = -1, dlBytes = -1, thumbBytes = -1, lyricsBytes = -1;
    int settingsGen;

    // ---- look ----
    Color currentArtworkSeed = Theme.DefaultAccent;
    bool hasArtworkSeed = false;
    Bitmap barBmp;
    string timeCur = "0:00", timeTot = "0:00";
    Track lyricsFor;
    bool lyricsLoadedWithoutDur = false;
    Icon appIcon;
    Bitmap logoBmp;

    // ---- controls ----
    TopBarTitleLabel lblView;
    Label lblCount;
    SearchBox search;
    IconBtn btnBack;
    FlatBtn btnStatsWrapped;
    Action statsWrappedAction;
    Action statsShareAction;
    string artistItemsTitle = "";
    bool artistItemsIsSongs = false;
    bool artistItemsLoading = false;
    int artistItemsGen;
    List<ShelfCard> artistItemsCards = new List<ShelfCard>();

    // ---- album page ----
    string albumBrowseId = "", albumTitle = "", albumArtist = "", albumArtistChannelId = "", albumThumbUrl = "", albumYearStr = "", albumMetaStr = "", albumDescription = "";
    bool albumBookmarked = false, albumLoading = false, albumDescExpanded = false, albumSortDesc = false, albumSearchOpen = false;
    int albumGen, albumSortIdx = 0;
    string albumSearchQuery = "";
    List<Track> albumTracks = new List<Track>();
    ViewKind albumParentView = ViewKind.Artist;
    TrackList list;
    PlayerView playerView;
    MiniPlayerControl bar;
    QueueView queueSidebar;
    bool queueOpen;
    double playbackProgress;
    ExpressiveDrawerOverlay expressiveDrawer;
    PlaylistChooserSheet playlistChooser;
    SongDetailsSheet songDetailsSheet;
    SongEditSheet songEditSheet;
    Dictionary<string, KeyValuePair<string, string>> trackOverrides = new Dictionary<string, KeyValuePair<string, string>>(StringComparer.OrdinalIgnoreCase);
    NotifyIcon tray;
    TrayMenuPopup trayMenu;
    TaskbarThumbBar taskbarThumbBar;
    WindowsMediaControls mediaControls;
    bool smtcEnabled = true;
    bool listenTogetherEnabled = true;
    DynamicIslandForm island;
    bool dynamicIslandEnabled = true;
    int dynamicIslandMode = 1; // 0=Off, 1=When minimized, 2=Always while playing
    int dynamicIslandStyle = 0; // 0=Top-notch Dynamic Island, 1=Draggable Floating MiniPlayer
    float dynamicIslandPosX = 0.5f;
    float dynamicIslandPosY = 0.04f;
    bool dynamicIslandMouseLock = false;
    bool dynamicIslandLyrics = false;
    bool islandDismissed = false;
    System.Windows.Forms.Timer uiTimer, metaTimer;

    internal int CurrentVolume { get { return UsePhysicalEndpointVolume ? physicalVolume : volume; } }
    internal bool IsMuted { get { return UsePhysicalEndpointVolume ? physicalMuted : muted; } }
    internal bool CanShowSideControls
    {
        get
        {
            if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized || isCornerResizing)
                return false;
            if (startupSplash != null && startupSplash.Visible) return false;
            if (closeConfirmOverlay != null && closeConfirmOverlay.Visible) return false;
            if (uninstallConfirmOverlay != null && uninstallConfirmOverlay.Visible) return false;
            if (mpvInstallOverlay != null && mpvInstallOverlay.Visible) return false;
            if (wrappedOverlay != null && wrappedOverlay.Visible) return false;
            if (statsDateOverlay != null && statsDateOverlay.Visible) return false;
            if (pluginFieldEditOverlay != null && pluginFieldEditOverlay.Visible) return false;
            if (pluginApplyOverlay != null && pluginApplyOverlay.Visible) return false;
            if (playerWanted || (playerView != null && playerView.Visible)) return false;
            if (playerSheetOverlay != null && playerSheetOverlay.Visible && playerSheetProgress > 0.01f) return false;
            for (int i = 0; i < Controls.Count; i++)
            {
                OnboardingDialog ob = Controls[i] as OnboardingDialog;
                if (ob != null && !ob.IsDisposed && ob.Visible) return false;
            }
            return true;
        }
    }

    internal void SyncVolumeBallVisibility()
    {
        if (volumeBall != null && !volumeBall.IsDisposed)
            volumeBall.SyncVisibility(this, IsResizeVisualActive);
    }

    Size desiredWindowSize = Size.Empty;
    bool allowingExplicitResize = false;
    System.Windows.Forms.Timer bgTrimTimer;

    internal static bool IsValidPortraitWindowSize(int w, int h)
    {
        if (w < 260 || h < 420) return false;
        float expected = Dimensions.WindowWidthDp / Dimensions.WindowHeightDp;
        float actual = (float)w / Math.Max(1, h);
        return Math.Abs(actual - expected) <= 0.06f;
    }

    internal void SetWindowSizeExplicit(int w, int h)
    {
        desiredWindowSize = new Size(Math.Max(MinimumSize.Width, w), Math.Max(MinimumSize.Height, h));
        allowingExplicitResize = true;
        try { Size = desiredWindowSize; }
        finally { allowingExplicitResize = false; }
    }

    internal void SetWindowBoundsExplicit(int x, int y, int w, int h)
    {
        desiredWindowSize = new Size(Math.Max(MinimumSize.Width, w), Math.Max(MinimumSize.Height, h));
        allowingExplicitResize = true;
        try { SetBounds(x, y, desiredWindowSize.Width, desiredWindowSize.Height); }
        finally { allowingExplicitResize = false; }
    }

    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if (!allowingExplicitResize &&
            desiredWindowSize.Width > 0 && desiredWindowSize.Height > 0 &&
            (specified & BoundsSpecified.Size) != 0 &&
            WindowState != FormWindowState.Minimized)
        {
            base.SetBoundsCore(x, y, desiredWindowSize.Width, desiredWindowSize.Height, specified);
            return;
        }
        base.SetBoundsCore(x, y, width, height, specified);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.Style |= 0x00C00000; // WS_CAPTION (native DWM open/minimize/restore animations)
            cp.Style |= 0x00020000; // WS_MINIMIZEBOX
            cp.Style |= 0x00080000; // WS_SYSMENU
            cp.Style &= ~(0x00040000 | 0x00010000); // Strip WS_THICKFRAME & WS_MAXIMIZEBOX to disable Windows Aero Snap & Maximize
            return cp;
        }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (titleBar != null) titleBar.TitleText = Text;
    }

    public AppWindow(string[] args)
    {
        ActiveHost = this;
        InitializeWindowShell(args);
    }

    internal static AppWindow ActiveHost;
    bool pauseListeningHistory = false;
    bool pauseSearchHistory = false;
    bool hideRecentSearches = false;
    bool blockScreenshots = false;
    bool blockScreenShare = false;
    bool simplifiedMode = false;
    HashSet<string> hiddenHomeSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    internal static bool IsCaptureBlocked
    {
        get { return ActiveHost != null && !ActiveHost.IsDisposed && (ActiveHost.blockScreenshots || ActiveHost.blockScreenShare); }
    }

    internal static void ApplyCaptureProtectionTo(Form f)
    {
        if (f == null || f.IsDisposed || !f.IsHandleCreated) return;
        AppWindow host = ActiveHost;
        bool blkShot = host != null && !host.IsDisposed && host.blockScreenshots;
        bool blkShare = host != null && !host.IsDisposed && host.blockScreenShare;
        Util.ApplyCaptureProtection(f.Handle, blkShot, blkShare);
    }

    void ApplyScreenCaptureProtection()
    {
        if (IsHandleCreated)
            Util.ApplyCaptureProtection(Handle, blockScreenshots, blockScreenShare);
        try
        {
            for (int i = 0; i < Application.OpenForms.Count; i++)
            {
                Form f = Application.OpenForms[i];
                if (f != null && !f.IsDisposed && f.IsHandleCreated)
                    Util.ApplyCaptureProtection(f.Handle, blockScreenshots, blockScreenShare);
            }
        }
        catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (ActiveHost == this) ActiveHost = null;
            if (titleBar != null && !titleBar.IsDisposed)
                titleBar.AppLogo = null;
            if (pluginApplyDebounceTimer != null)
            {
                pluginApplyDebounceTimer.Stop();
                pluginApplyDebounceTimer.Dispose();
                pluginApplyDebounceTimer = null;
            }
            if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
            {
                playerSheetOverlay.Dispose();
                playerSheetOverlay = null;
            }
        }
        base.Dispose(disposing);
        if (disposing)
        {
            Theme.ClearCustomBgCache();
            Theme.FlushRetiredFonts();
            Txt.FlushRetiredFonts();
            if (logoBmp != null)
            {
                try { logoBmp.Dispose(); } catch { }
                logoBmp = null;
            }
            if (appIcon != null)
            {
                if (!ReferenceEquals(appIcon, SystemIcons.Application))
                {
                    try { appIcon.Dispose(); } catch { }
                }
                appIcon = null;
            }
        }
    }
}
