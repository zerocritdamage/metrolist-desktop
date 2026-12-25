using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// ===============================================================
//  Metrolist Listen Together Service (1:1 port of ListenTogetherManager & PortableMessageCodec)
//  Connects to wss://metroserverx.meowery.eu/ws using Protobuf wire format + GZIP
// ===============================================================
class ListenTogetherUser
{
    public string UserId = "";
    public string Username = "";
    public bool IsHost = false;
    public bool IsPending = false;
    public bool IsConnected = true;
}

class ListenTogetherJoinRequest
{
    public string UserId = "";
    public string Username = "";
}

class ListenTogetherSuggestion
{
    public string SuggestionId = "";
    public string TrackId = "";
    public string Title = "";
    public string Artist = "";
    public int DurationSec = 0;
    public string SuggestedBy = "";
    public readonly List<string> VoterUserIds = new List<string>();
    public readonly List<string> SuggestionIds = new List<string>();
    public int VoteCount { get { return Math.Max(1, VoterUserIds.Count); } }
}

class HostFreestyleRequest
{
    public long RequestRev;
    public long ModeEpoch;
    public int SessionId;
    public bool HasTrack;
    public ListenTogetherSuggestion TrackSuggestion;
    public int SkipDelta;
    public string SkipFromUser;
    public bool HasPlayPause;
    public bool WantPlay;
    public bool HasSeek;
    public double SeekPosSec;
}
