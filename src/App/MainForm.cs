using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class MainForm : Form
{
    enum ViewKind { Home, Search, ListenTogether, Playlists, Explore, Stats, History, Offline, Artist, ArtistItems, Album, Settings, Equalizer }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint uPeriod);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint uPeriod);

    static readonly string[] AudioExts = { ".mp3", ".m4a", ".aac", ".wma", ".wav", ".flac", ".ogg", ".opus" };

    // ---- engine ----
    dynamic wmp;
    bool wmpOk;
    bool EngOk { get { return mpvEngine != null; } }
    string playerError = "";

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
    bool trayClose = true, lyricsOnline = true, exiting, trayHinted;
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
    bool waitingForCache, srcIsFile = true, lastLoading, dlErrShown;
    DateTime resolveStart = DateTime.Now;
    Dictionary<string, string> cacheMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    Dictionary<string, string> dlMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    class Job { public Track T; public bool Manual; }
    Dictionary<string, Job> jobs = new Dictionary<string, Job>();
    class HistoryEntry { public long Ts; public string Src; }
    List<string> history = new List<string>();
    List<HistoryEntry> historyEntries = new List<HistoryEntry>();
    bool cacheEnabled = true, playerWanted;
    int cacheLimitMB = 2048;
    int prefetchGen = -1, hoverIdx = -1;
    float barArtAmt;
    System.Windows.Forms.Timer hoverTimer;
    string baseCount = "", lastDlText = "";
    static readonly string[] CacheExts = { ".m4a", ".mp4", ".mp3", ".aac", ".webm", ".opus" };

    // ---- Metrolist NavigationRail & TopAppBar ----
    MetrolistRailItem railHome, railSearch, railLibrary;
    IconBtn btnTopHistory, btnTopStats, btnTopTogether, btnTopAccount, btnTopAdd;
    ListenTogetherView listenTogetherView;
    EqualizerView equalizerView;
    AccountDialogOverlay accountDialog;
    HashSet<string> pinnedSpeedDial = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    ToolTip tips = new ToolTip();

    // ---- filter chips & Metrolist state ----
    int homeMoodChip = -1;
    List<Track> moodTracks = new List<Track>();
    bool moodLoading = false;
    List<HomeChip> liveHomeChips = new List<HomeChip>();
    List<HomeSectionData> liveHomeSections = new List<HomeSectionData>();
    List<MoodAndGenreItem> liveMoodsAndGenres = new List<MoodAndGenreItem>();
    bool liveHomeLoaded = false, liveHomeLoading = false;
    int searchFilterChip = 0;
    List<SearchSummarySection> searchSummarySections = new List<SearchSummarySection>();
    List<SearchYTItem> searchFilteredItems = new List<SearchYTItem>();
    List<string> searchSuggestQueries = new List<string>();
    List<SearchYTItem> searchSuggestItems = new List<SearchYTItem>();
    List<string> searchHistoryTerms = new List<string>();
    int libraryFilterChip = 0;
    int statsRangeIdx = 5;
    static readonly string[] StatsRanges = { "1 week", "1 month", "3 months", "6 months", "1 year", "All time" };
    List<Track> exploreCharts = new List<Track>();
    List<DiscographyItem> exploreNewAlbums = new List<DiscographyItem>();
    bool exploreLoaded = false, exploreLoading = false;
    DateTime sleepTimerUntil = DateTime.MinValue;
    bool sleepStopAtTrackEnd = false;

    // ---- stream banner / recommendations ----
    string artistAvatar = "", artistSubs = "", artistAudience = "", artistBio = "";
    bool artistVerified;
    readonly object artistAvatarSync = new object();
    readonly Dictionary<string, string> artistAvatarUrlCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> artistChannelIdCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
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
    class HomeSection
    {
        public string Name;
        public ChannelItem Ch;
        public List<Track> Tracks = new List<Track>();
        public List<DiscographyItem> SimilarItems = new List<DiscographyItem>();
        public List<Track> SimilarTracks = new List<Track>();
    }
    List<HomeSection> homeSections = new List<HomeSection>();
    readonly int sessionSeed = Guid.NewGuid().GetHashCode();
    int recRound;
    SuggestPopup suggest;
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

    // ---- playback engine ----
    dynamic eng;
    MpvDeck mpvEngine;

    // ---- settings page ----
    enum SettingsSub { Root, Appearance, PlayerAudio, Content, Lyrics, IslandTray, Privacy, Storage, Backup, About }
    SettingsView settingsView;
    SettingsSub settingsSub = SettingsSub.Root;
    long cacheBytes = -1, dlBytes = -1;
    int settingsGen;

    // ---- look ----
    Color targetAccent = Theme.DefaultAccent;
    Bitmap barBmp;
    string timeCur = "0:00", timeTot = "0:00";
    int leftTextW = 230;
    Track lyricsFor;
    Icon appIcon;
    Bitmap logoBmp;

    // ---- controls ----
    Label lblView, lblCount;
    SearchBox search;
    IconBtn btnBack;
    string artistItemsTitle = "";
    bool artistItemsIsSongs = false;
    bool artistItemsLoading = false;
    int artistItemsGen;
    List<ShelfCard> artistItemsCards = new List<ShelfCard>();

    // ---- album page (00:24 - 00:31 in video) ----
    string albumBrowseId = "", albumTitle = "", albumArtist = "", albumArtistChannelId = "", albumThumbUrl = "", albumYearStr = "", albumMetaStr = "";
    bool albumBookmarked = false, albumLoading = false;
    int albumGen;
    List<Track> albumTracks = new List<Track>();
    ViewKind albumParentView = ViewKind.Artist;
    TrackList list;
    PlayerView playerView;
    Surface bar;
    Surface queueSidebar;
    TrackList queueList;
    Label lblQueueTitle, lblQueueCount, lblQueueDuration;
    IconBtn btnCloseQueue;
    FlatBtn btnClearQueue;
    bool queueOpen;
    SeekBar seek;
    NotifyIcon tray;
    ToolStripMenuItem trayPlay, trayIslandLock;
    DynamicIslandForm island;
    bool dynamicIslandEnabled = true;
    bool dynamicIslandMouseLock = false;
    bool dynamicIslandLyrics = false;
    bool islandDismissed = false;
    System.Windows.Forms.Timer uiTimer, metaTimer;

    [STAThread]
    static void Main(string[] args)
    {
        bool createdNew = true;
        Mutex singleMutex = new Mutex(true, "Local\\Metrolist_SingleInstance_v1", out createdNew);
        if (!createdNew)
        {
            try
            {
                if (args != null && args.Length > 0)
                {
                    List<string> pending = new List<string>();
                    foreach (string a in args) if (!string.IsNullOrEmpty(a)) pending.Add(a);
                    if (pending.Count > 0)
                    {
                        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Metrolist");
                        Directory.CreateDirectory(dir);
                        File.WriteAllLines(Path.Combine(dir, "launch_args.txt"), pending.ToArray(), Encoding.UTF8);
                    }
                }
                using (EventWaitHandle ev = EventWaitHandle.OpenExisting("Local\\Metrolist_Activate_v1"))
                    ev.Set();
            }
            catch { }
            try { singleMutex.Dispose(); } catch { }
            return;
        }

        EventWaitHandle activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\Metrolist_Activate_v1");
        RegisteredWaitHandle regWait = null;

        ServicePointManager.SecurityProtocol = (SecurityProtocolType)(3072 | 768 | 192);
        ServicePointManager.DefaultConnectionLimit = 32;
        ServicePointManager.Expect100Continue = false;
        ServicePointManager.UseNagleAlgorithm = false;
        int wt, io;
        ThreadPool.GetMinThreads(out wt, out io);
        ThreadPool.SetMinThreads(Math.Max(wt, 8), Math.Max(io, 8));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { timeBeginPeriod(1); } catch { }
        try
        {
            MainForm mf = new MainForm(args);
            regWait = ThreadPool.RegisterWaitForSingleObject(activateEvent, delegate(object state, bool timedOut)
            {
                if (timedOut || mf == null || mf.IsDisposed) return;
                try { mf.BeginInvoke(new Action(mf.ActivateExistingInstance)); } catch { }
            }, null, -1, false);
            Application.Run(mf);
        }
        finally
        {
            try { if (regWait != null) regWait.Unregister(null); } catch { }
            try { activateEvent.Dispose(); } catch { }
            try { singleMutex.ReleaseMutex(); singleMutex.Dispose(); } catch { }
            try { timeEndPeriod(1); } catch { }
        }
    }

    internal void ActivateExistingInstance()
    {
        ShowMain();
        try
        {
            if (WindowState == FormWindowState.Minimized) ShowWindow(Handle, 9);
            SetForegroundWindow(Handle);
        }
        catch { }
        try
        {
            string f = Path.Combine(AppDir(), "launch_args.txt");
            if (File.Exists(f))
            {
                string[] lines = File.ReadAllLines(f, Encoding.UTF8);
                File.Delete(f);
                List<string> files = new List<string>();
                foreach (string a in lines) if (File.Exists(a) && IsAudio(a)) files.Add(a);
                if (files.Count > 0) OpenPaths(files, true);
            }
        }
        catch { }
    }

    internal static void TrimWorkingSet()
    {
        try
        {
            GC.Collect(2, GCCollectionMode.Optimized, false);
            SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
        }
        catch { }
    }

    public MainForm(string[] args)
    {
        Text = "Metrolist";
        Theme.ApplyPalette(Theme.PaletteIndex, Theme.PureBlack, Theme.LightMode);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Body;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        int workH = 720;
        try { workH = Screen.PrimaryScreen.WorkingArea.Height; } catch { }
        int targetH = Math.Max(560, Math.Min(670, workH - 64));
        ClientSize = new Size(360, targetH);
        MinimumSize = Size.Empty;
        MaximumSize = Size.Empty;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        AllowDrop = true;
        appIcon = LoadIcon();
        Icon = appIcon;
        try { logoBmp = appIcon.ToBitmap(); } catch { }

        LoadSettings();
        Theme.ApplyPalette(Theme.PaletteIndex, Theme.PureBlack, Theme.LightMode);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        targetAccent = Theme.DefaultAccent;
        LoadPlaylists();
        LoadCache();
        LoadOnline();
        LoadHistory();
        Taste.Load();
        RebuildMaps();
        InitPlayer();
        ArtLoader.UI = this;

        BuildUi();
        BuildTray();
        BuildDynamicIsland();

        ListenTogetherService.StateChanged = delegate
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
                    if (view == ViewKind.ListenTogether) RefreshList(true);
                }));
            }
            catch { }
        };
        ListenTogetherService.RemotePlaybackReceived = OnRemoteListenTogetherPlayback;

        ArtLoader.ThumbLoaded = delegate
        {
            list.Invalidate();
            bar.Invalidate();
            if (btnTopAccount != null) btnTopAccount.Invalidate();
            if (accountDialog != null && accountDialog.Visible) accountDialog.Invalidate();
            if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
        };

        uiTimer = new System.Windows.Forms.Timer();
        uiTimer.Interval = 12;
        uiTimer.Tick += OnUiTick;
        uiTimer.Start();

        metaTimer = new System.Windows.Forms.Timer();
        metaTimer.Interval = 4;
        metaTimer.Tick += OnMetaTick;

        hoverTimer = new System.Windows.Forms.Timer();
        hoverTimer.Interval = 350;
        hoverTimer.Tick += OnHoverTimer;

        DragEnter += delegate(object s, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        };
        DragDrop += delegate(object s, DragEventArgs e)
        {
            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths != null) OpenPaths(paths, true);
        };
        SizeChanged += delegate { LayoutAll(); SyncDynamicIsland(); };
        VisibleChanged += delegate { SyncDynamicIsland(); };
        FormClosing += OnClosing;
        FormClosed += delegate
        {
            IntegrationsService.ClearDiscordPresence();
            ListenTogetherService.LeaveRoom();
            try { if (island != null && !island.IsDisposed) island.Close(); } catch { }
            tray.Visible = false;
            tray.Dispose();
            try { if (mpvEngine != null) mpvEngine.Dispose(); } catch { }
            try { if (wmpOk) Marshal.ReleaseComObject((object)wmp); } catch { }
        };

        Shown += delegate
        {
            Gfx.DarkTitleBar(Handle);
            LayoutAll();
            ScanAsync();
            for (int i = 0; i < library.Count; i++) if (!library[i].Meta) metaQueue.Enqueue(library[i]);
            if (metaQueue.Count > 0 && wmpOk) metaTimer.Start();

            if (!MpvPlayer.HasDll())
            {
                AskInstallMpv();
            }
            System.Windows.Forms.Timer trimT = new System.Windows.Forms.Timer();
            trimT.Interval = 4500;
            trimT.Tick += delegate
            {
                trimT.Stop();
                trimT.Dispose();
                TrimWorkingSet();
            };
            trimT.Start();
        };

        ApplyLoadedSettings();
        ApplyThemeColorsToControls();
        LayoutAll();
        SetView(ViewKind.Home);
        BrowserSessionService.DetectAsync(delegate
        {
            try { BeginInvoke(new Action(OnBrowserSessionChanged)); } catch { }
        });

        if (args != null && args.Length > 0)
        {
            List<string> files = new List<string>();
            foreach (string a in args) if (File.Exists(a) && IsAudio(a)) files.Add(a);
            if (files.Count > 0) Shown += delegate { OpenPaths(files, true); };
        }
    }
}
