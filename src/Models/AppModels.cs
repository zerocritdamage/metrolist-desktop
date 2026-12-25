using System;
using System.Collections.Generic;

class Job
{
    public Track T;
    public bool Manual;
    public bool Urgent;
    public int PlayGen;
    public int RetryCount;
    public int MaxAutoRetries;
    public int ClientIndex;
    public bool ForceRefreshSession;
    public bool Running;
    public bool WaitingRetry;
    public bool Cancelled;
    public int AttemptGen;
    public DateTime EnqueuedUtc;
    public DateTime StartedUtc;
    public DateTime NextRetryUtc;
    public string LastError;
    public long BytesDone;
    public long TotalBytes;
    public bool Tagging;
}
class HistoryEntry { public long Ts; public string Src; }

class RecentSearchItem
{
    public int Kind;
    public string Id = "";
    public string Title = "";
    public string Artist = "";
    public string Subtitle = "";
    public string ThumbUrl = "";
    public string ChannelId = "";
    public string BrowseId = "";
    public int Dur;
}

class HomeSection
{
    public string Name;
    public ChannelItem Ch;
    public List<Track> Tracks = new List<Track>();
    public List<DiscographyItem> SimilarItems = new List<DiscographyItem>();
    public List<Track> SimilarTracks = new List<Track>();
}
