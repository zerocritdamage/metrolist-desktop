using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

class OnlineItem
{
    public string Id, Title, Uploader, ChannelId, Album;
    public string SetVideoId = "";
    public List<KeyValuePair<string, string>> Artists;
    public int Dur;
    public int Year;
}

class ChannelItem
{
    public string Id, Name, Avatar, Subs;
    public bool Verified;
}

class DiscographyItem
{
    public string Title = "", Type = "Album", Artist = "", BrowseId = "", ThumbUrl = "", Section = "", MoreBrowseId = "", MoreParams = "";
    public int Year;
}

class AlbumPageData
{
    public string BrowseId = "", PlaylistId = "", Title = "", Artist = "", ArtistChannelId = "", ThumbUrl = "", Subtitle = "", SecondSubtitle = "", Description = "";
    public int Year;
    public List<OnlineItem> Tracks = new List<OnlineItem>();
}

class ArtistInfo
{
    public string Id = "", Name = "", Avatar = "", Banner = "", Subs = "", Audience = "", ViewCount = "", Bio = "", SongsMoreBrowseId = "", SongsMoreParams = "", RadioPlaylistId = "", RadioVideoId = "";
    public bool Verified, IsSubscribed;
    public List<DiscographyItem> Discography = new List<DiscographyItem>();
}

class SyncedPlaylistInfo
{
    public string Name = "";
    public string BrowseId = "";
    public string ThumbUrl = "";
    public string Subtitle = "";
    public List<OnlineItem> Tracks = new List<OnlineItem>();
}

class SyncedArtistInfo
{
    public string Name = "";
    public string ChannelId = "";
    public string ThumbUrl = "";
    public string SubscriberText = "";
}

class SyncedAlbumInfo
{
    public string Title = "";
    public string Artist = "";
    public string BrowseId = "";
    public string ThumbUrl = "";
    public string Subtitle = "";
}

class SyncedPodcastInfo
{
    public string Title = "";
    public string Author = "";
    public string BrowseId = "";
    public string ThumbUrl = "";
}

class AccountLibrarySyncResult
{
    public bool Ok;
    public string Error = "";
    public List<OnlineItem> LikedSongs = new List<OnlineItem>();
    public List<SyncedPlaylistInfo> Playlists = new List<SyncedPlaylistInfo>();
    public List<SyncedArtistInfo> Artists = new List<SyncedArtistInfo>();
    public List<SyncedAlbumInfo> Albums = new List<SyncedAlbumInfo>();
    public List<SyncedPodcastInfo> Podcasts = new List<SyncedPodcastInfo>();
    public List<OnlineItem> SavedEpisodes = new List<OnlineItem>();
}
