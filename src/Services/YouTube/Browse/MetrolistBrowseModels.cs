using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

// ===============================================================
//  Metrolist YouTube Music InnerTube Browse & Radio Queue Service
//  (1:1 port of YouTube.kt: FEmusic_home, FEmusic_explore,
//   FEmusic_moods_and_genres, FEmusic_charts, MPREb_ Album browse,
//   and RDAMVM Radio/Automix next endpoint)
// ===============================================================
class HomeChip
{
    public string Title;
    public string Params;
}

class RadioChip
{
    public string Title;
    public string PlaylistId;
    public string Params;
    public bool Selected;
}

class HomeSectionData
{
    public string Title;
    public string Label;
    public string BrowseId = "";
    public string BrowseParams = "";
    public List<OnlineItem> Songs = new List<OnlineItem>();
    public List<DiscographyItem> Cards = new List<DiscographyItem>();
}

class MoodAndGenreItem
{
    public string Title;
    public Color StripeColor;
    public string BrowseId;
    public string Params;
}

// 1:1 port of YTItem in SearchSummaryPage.kt & SearchPage.kt
// Kind: 0 = Song, 1 = Video, 2 = Album, 3 = Artist, 4 = Playlist
class SearchYTItem
{
    public int Kind;
    public string Id = "";
    public string BrowseId = "";
    public string PlaylistId = "";
    public string Title = "";
    public string Artist = "";
    public string ChannelId = "";
    public string Album = "";
    public string Subtitle = "";
    public string ThumbUrl = "";
    public int Dur = 0;
    public int Year = 0;
    public bool Explicit = false;
}

class SearchSummarySection
{
    public string Title = "";
    public List<SearchYTItem> Items = new List<SearchYTItem>();
}
