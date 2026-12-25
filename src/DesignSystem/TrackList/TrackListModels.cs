using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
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
    public bool IsAlbum;
    public string RawTitle;
    public int ArtStyle = -1; // -1 = regular artwork, 0..5 = AutoPlaylistArt style
    public IK FallbackIcon = IK.List;
    public string PinKey = null;
    public string CollectionKey = null;
    public Playlist PlRef = null;
    public List<Track> Tracks = new List<Track>();
    public Rectangle Bounds;
    public Rectangle PlayBounds;
}

class AutoPlaylistCard
{
    public string Title;
    public string Subtitle;
    public IK Icon;
    public int FilterIdx = 0;
    public int ArtStyle; // 0=Liked, 1=Downloaded, 2=Top100, 3=Cached, 4=Uploaded, 5=UserPlaylist
    public string ImgKey;
    public string[] CollageImgKeys;
    public Playlist PlRef;
    public Rectangle Bounds;
    public Rectangle MoreBounds;
    public Action OnClick;
    public Action<Point> OnMoreClick;
}

class Row
{
    public Track T;
    public string Head;
    public string Sub;
    public object Tag = null;
    public bool Banner = false, Link = false;       // big artist banner; Link = clicking it opens the artist page
    public bool Hero;               // full hero banner (artist page)
    public string ImgKey;           // ArtLoader key for the banner picture
    public bool ImgPending;         // True while artist/banner metadata is loading
    public bool Verified;           // Official artist or verified badge
    public bool IsButton;           // Action button row
    public Action ActionClicked;
    public bool IsCardShelf;        // Horizontal card row for Album / Single & EP
    public bool IsCardGrid;         // Expanded multi-row 3-column grid when header arrow (->) is clicked
    public bool GridHasMoreBelow;   // True on intermediate chunked card grid rows to omit trailing gap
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

    // Metrolist ArtistScreen About section fields
    public bool IsAboutRow;
    public string AboutSubs = "";
    public string AboutAudience = "";
    public string AboutBio = "";
    // Upstream ArtistScreen full parity fields
    public string BannerImgKey;
    public bool IsHeroLoading;
    public bool HeroSubscribed;
    public bool HeroBlocked;
    public bool IsArtistLoadingSkeleton;
    public bool IsLatestRelease;
    public ShelfCard LatestCard;
    public Rectangle LatestCardBounds;
    public Rectangle LatestPlayBounds;
    public string AboutImageKey;
    public string AboutViewCount = "";
    public Rectangle AboutCardBounds;
    public bool UseArrowIcon;
    public bool SubAbove;
    public string HeaderImgKey;
    public Action HeaderClicked;

    // Metrolist MoodAndGenresButton Grid
    public bool IsMoodGrid;
    public List<MoodAndGenreItem> MoodItems = new List<MoodAndGenreItem>();
    public Rectangle[] MoodBounds;
    public int CardGroupStyle;
    public string RowSubTail = "";
    public Action<MoodAndGenreItem> MoodClicked;

    // Metrolist LibraryMixScreen Auto-Playlists row (Liked, Downloaded, My top 100, Cached, Uploaded + playlists)
    public bool IsAutoPlaylistRow;
    public bool AutoPlaylistListMode;
    public List<AutoPlaylistCard> AutoPlaylists = new List<AutoPlaylistCard>();
    public Action<int> AutoPlaylistClicked;

    // Library sort + filter search + list/grid view toolbar
    public bool IsLibraryToolbar;
    public string LibTypeLabel;
    public bool LibTypeActive;
    public string LibSortLabel = "Date added";
    public bool LibSortDesc = true;
    public bool LibSearchActive;
    public bool LibGridView = true;
    public bool LibHideViewToggle;
    public bool LibShowReorder;
    public bool LibReorderMode;
    public Rectangle LibTypeBounds;
    public Rectangle LibSortLabelBounds;
    public Rectangle LibSortDirBounds;
    public Rectangle LibReorderBounds;
    public Rectangle LibSearchBounds;
    public Rectangle LibListToggleBounds;
    public Rectangle LibGridToggleBounds;
    public Action LibTypeClicked;
    public Action<Rectangle> LibTypeClickedAt;
    public Action LibSortClicked;
    public Action<Rectangle> LibSortClickedAt;
    public Action LibSortDirClicked;
    public Action LibReorderClicked;
    public Action LibSearchClicked;
    public Action<bool> LibViewModeClicked;

    // Collection detail hero header (artwork + SurfaceContainerHigh info card + Shuffle/Play all)
    public bool IsCollectionHeader;
    public int CollectionArtStyle = -1;
    public IK CollectionIcon = IK.List;
    public string CollectionAuthor = "";
    public string[] CollectionCollageKeys;
    public bool CollectionShowActions;
    public bool CollectionCompactSearch;
    public Rectangle ColShuffleBounds;
    public Rectangle ColPlayAllBounds;
    public Action ColShuffleClicked;
    public Action ColPlayAllClicked;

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
    public bool HeaderNeutralColor;
    public Action HeaderClearClicked;
    public Rectangle HeaderClearBounds;

    // Metrolist OnlineSearchScreen SuggestionItem (History clock / Search icon + query + delete/fill buttons)
    public bool IsSearchSuggestion;
    public bool IsHistorySuggestion;
    public bool SuggestionGrouped;
    public string SuggestionText = "";
    public Action<string> SuggestionClicked;
    public Action<string> SuggestionFillClicked;
    public Rectangle SuggestionFillBounds;

    // Metrolist OnlineSearchResult YouTubeListItem for Artist / Album / Playlist
    public bool IsYTItem;
    public SearchYTItem YTItem;
    public Action<SearchYTItem> YTItemClicked;

    // Album header & numbered tracklist
    public bool IsAlbumHeader;
    public string AlbumArtist = "";
    public string AlbumArtistChannelId = "";
    public string AlbumYear = "";
    public string AlbumMeta = "";
    public bool AlbumBookmarked;
    public Action AlbumArtistClicked;
    public Action AlbumPlayClicked;
    public Action AlbumBookmarkClicked;
    public Rectangle AlbumArtistBounds;
    public List<ArtistHit> AlbumArtistHits;
    public Rectangle AlbumBookmarkBounds;
    public Rectangle AlbumPlayBounds;
    public Rectangle AlbumShuffleBounds;
    public Action AlbumShuffleClicked;
    public Rectangle AlbumMoreBounds;
    public string AlbumDescription = "";
    public bool AlbumDescExpanded;
    public bool AlbumCompactSearch;
    public Rectangle AlbumDescToggleBounds;
    public Action AlbumDescToggleClicked;
    public int AlbumTrackNo; // > 0 on AlbumScreen song rows

    // HomeSectionScreen [Play] [Shuffle] two-pill action row
    public bool IsSectionActions;
    public Action SectionPlayClicked;
    public Action SectionShuffleClicked;
    public Rectangle SectionPlayBounds;
    public Rectangle SectionShuffleBounds;
    public bool IsLibrarySearchSpacer;

    // Expressive Top Result & Stats Summary rows
    public bool IsTopResult;
    public SearchYTItem TopItem;
    public Track TopTrack = null;
    public Action TopPlayClicked;
    public Action TopOpenClicked;
    public Action TopSaveClicked;
    public Action TopMoreClicked;
    public List<Track> TopSubTracks;
    public List<string> TopSubSubtitles;
    public Action<int> TopSubTrackClicked;
    public Action<int> TopSubMoreClicked;
    public Rectangle TopHeaderBounds;
    public Rectangle TopMoreBounds;
    public Rectangle TopPlayBounds;
    public Rectangle TopSaveBounds;
    public Rectangle[] TopSubBounds;
    public Rectangle[] TopSubMoreBounds;

    public bool IsStatsHero;
    public string StatsHeroSub;
    public Rectangle StatsShuffleBounds;
    public Action StatsShuffleClicked;

    public bool IsStatsPeriodBar;
    public string StatsModeLabel;
    public Rectangle StatsModeBounds;
    public Action<Rectangle> StatsModeClickedAt;

    public bool IsStatsSummary;
    public string[] StatLabels, StatValues;

    public bool IsStatsChart;
    public int ChartMode; // 0 = scrollable 24h bar, 1 = interactive Monday-aligned calendar heatmap
    public int[] HeatmapCounts;
    public DateTime HeatmapStartDate;
    public int SelectedDayIdx = -1;
    public Rectangle[] HeatmapCellBounds;
    public int SelectedHourIdx = -1;
    public Rectangle[] ChartBarBounds;
    public Rectangle ChartTrackBounds;
    public bool ChartScrollInitPending;
    public string ChartTitle, ChartSubtitle;
    public string[] ChartLabels, ChartValueLabels;
    public float[] ChartValues;
    public float EpisodeProgress = -1f;

    // Horizontal drag / carousel paging state (HomeScreen.kt HorizontalPager / LazyHorizontalGrid / MultiBrowseCarousel)
    public float ScrollX;
    public float TargetScrollX;
    public float ScrollXVel;
    public int HorizAnimMode; // 0 = idle, 1 = smooth target glide (wheel/touchpad), 2 = inertial fling momentum
    public float AnimPagePos;
    public int MaxScrollX;
    public int PageIndex;
    public int PageCount;
    public int PageStride;
    public Rectangle[] DotBounds;

    public bool IsHeader { get { return T == null && !IsTopResult && !IsStatsHero && !IsStatsPeriodBar && !IsStatsSummary && !IsStatsChart; } }
}
