using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class OnlineItem
{
    public string Id, Title, Uploader, ChannelId, Album;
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
    public string BrowseId = "", PlaylistId = "", Title = "", Artist = "", ArtistChannelId = "", ThumbUrl = "", Subtitle = "", SecondSubtitle = "";
    public int Year;
    public List<OnlineItem> Tracks = new List<OnlineItem>();
}

class ArtistInfo
{
    public string Id = "", Name = "", Avatar = "", Subs = "", Audience = "", Bio = "", SongsMoreBrowseId = "", SongsMoreParams = "";
    public bool Verified;
    public List<DiscographyItem> Discography = new List<DiscographyItem>();
}
