using System;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;

static partial class MetrolistBrowse
{
    public static void SyncLikeVideoAsync(string videoId, bool like, Action<bool> done)
    {
        if (string.IsNullOrEmpty(videoId) || !BrowserSessionService.IsAuthenticated)
        {
            if (done != null) done(false);
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = false;
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                string body = "{\"context\":" + ContextJson() + ",\"target\":{\"videoId\":" + j.Serialize(videoId) + "}}";
                string resp = MusicPost(like ? "like/like" : "like/removelike", body);
                ok = !string.IsNullOrEmpty(resp);
            }
            catch { ok = false; }
            if (done != null) done(ok);
        });
    }

    public static void SyncSubscribeChannelAsync(string channelId, bool subscribe, Action<bool> done)
    {
        string norm = NormalizeArtistChannelId(channelId);
        if (string.IsNullOrEmpty(norm) || !norm.StartsWith("UC", StringComparison.OrdinalIgnoreCase) || !BrowserSessionService.IsAuthenticated)
        {
            if (done != null) done(false);
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = false;
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                string body = "{\"context\":" + ContextJson() + ",\"channelIds\":[" + j.Serialize(norm) + "]}";
                string resp = MusicPost(subscribe ? "subscription/subscribe" : "subscription/unsubscribe", body);
                ok = !string.IsNullOrEmpty(resp);
            }
            catch { ok = false; }
            if (done != null) done(ok);
        });
    }

    public static void SyncAddToPlaylistAsync(string playlistBrowseId, string videoId, Action<bool, string> done)
    {
        if (string.IsNullOrEmpty(playlistBrowseId) || string.IsNullOrEmpty(videoId) || !BrowserSessionService.IsAuthenticated)
        {
            if (done != null) done(false, "");
            return;
        }
        string pid = StripPlaylistBrowsePrefix(playlistBrowseId);
        if (!IsEditableRemotePlaylistId(pid))
        {
            if (done != null) done(false, "");
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = false;
            string addedSetId = "";
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                string body = "{\"context\":" + ContextJson()
                    + ",\"playlistId\":" + j.Serialize(pid)
                    + ",\"actions\":[{\"action\":\"ACTION_ADD_VIDEO\",\"addedVideoId\":" + j.Serialize(videoId) + "}]}";
                string resp = MusicPost("browse/edit_playlist", body);
                ok = !string.IsNullOrEmpty(resp) && resp.IndexOf("STATUS_FAILED", StringComparison.OrdinalIgnoreCase) < 0;
                if (ok) addedSetId = ExtractAddedSetVideoId(j, resp);
            }
            catch { ok = false; }
            if (done != null) done(ok, addedSetId);
        });
    }

    public static void SyncCreatePlaylistAsync(string title, Action<string> done)
    {
        string cleanTitle = (title ?? "").Trim();
        if (string.IsNullOrEmpty(cleanTitle) || !BrowserSessionService.IsAuthenticated)
        {
            if (done != null) done("");
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            string browseId = "";
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                string body = "{\"context\":" + ContextJson()
                    + ",\"title\":" + j.Serialize(cleanTitle)
                    + ",\"privacyStatus\":\"PRIVATE\"}";
                string resp = MusicPost("playlist/create", body);
                if (!string.IsNullOrEmpty(resp))
                {
                    Dictionary<string, object> root = j.DeserializeObject(resp) as Dictionary<string, object>;
                    string pid = Util.DictStr(root, "playlistId");
                    if (!string.IsNullOrEmpty(pid))
                        browseId = NormalizePlaylistBrowseId(pid);
                }
            }
            catch { browseId = ""; }
            if (done != null) done(browseId);
        });
    }

    public static void SyncRenamePlaylistAsync(string playlistBrowseId, string newTitle, Action<bool> done)
    {
        string cleanTitle = (newTitle ?? "").Trim();
        string pid = StripPlaylistBrowsePrefix(playlistBrowseId);
        if (string.IsNullOrEmpty(cleanTitle) || !IsEditableRemotePlaylistId(pid) || !BrowserSessionService.IsAuthenticated)
        {
            if (done != null) done(false);
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = false;
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                string body = "{\"context\":" + ContextJson()
                    + ",\"playlistId\":" + j.Serialize(pid)
                    + ",\"actions\":[{\"action\":\"ACTION_SET_PLAYLIST_NAME\",\"playlistName\":" + j.Serialize(cleanTitle) + "}]}";
                string resp = MusicPost("browse/edit_playlist", body);
                ok = !string.IsNullOrEmpty(resp) && resp.IndexOf("STATUS_FAILED", StringComparison.OrdinalIgnoreCase) < 0;
            }
            catch { ok = false; }
            if (done != null) done(ok);
        });
    }

    public static void SyncDeletePlaylistAsync(string playlistBrowseId, Action<bool> done)
    {
        string pid = StripPlaylistBrowsePrefix(playlistBrowseId);
        if (string.IsNullOrEmpty(pid) || IsSystemPlaylistBrowseId(playlistBrowseId) || IsSystemPlaylistBrowseId(pid) || !BrowserSessionService.IsAuthenticated)
        {
            if (done != null) done(false);
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = false;
            try
            {
                JavaScriptSerializer j = Util.NewJson();
                string ctx = ContextJson();
                string body = "{\"context\":" + ctx + ",\"playlistId\":" + j.Serialize(pid) + "}";
                string resp = MusicPost("playlist/delete", body);
                ok = !string.IsNullOrEmpty(resp);
                if (!ok)
                {
                    string unlikeBody = "{\"context\":" + ctx + ",\"target\":{\"playlistId\":" + j.Serialize(pid) + "}}";
                    string unlikeResp = MusicPost("like/removelike", unlikeBody);
                    ok = !string.IsNullOrEmpty(unlikeResp);
                }
            }
            catch { ok = false; }
            if (done != null) done(ok);
        });
    }

    public static void SyncRemoveFromPlaylistAsync(string playlistBrowseId, string videoId, string setVideoId, Action<bool> done)
    {
        string pid = StripPlaylistBrowsePrefix(playlistBrowseId);
        if (string.IsNullOrEmpty(videoId) || !IsEditableRemotePlaylistId(pid) || !BrowserSessionService.IsAuthenticated)
        {
            if (done != null) done(false);
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = false;
            try
            {
                string resolvedSvid = (setVideoId ?? "").Trim();
                if (string.IsNullOrEmpty(resolvedSvid))
                    resolvedSvid = ResolveRemoteSetVideoIdSync(playlistBrowseId, videoId);
                if (!string.IsNullOrEmpty(resolvedSvid))
                {
                    JavaScriptSerializer j = Util.NewJson();
                    string body = "{\"context\":" + ContextJson()
                        + ",\"playlistId\":" + j.Serialize(pid)
                        + ",\"actions\":[{\"action\":\"ACTION_REMOVE_VIDEO\",\"setVideoId\":" + j.Serialize(resolvedSvid)
                        + ",\"removedVideoId\":" + j.Serialize(videoId) + "}]}";
                    string resp = MusicPost("browse/edit_playlist", body);
                    ok = !string.IsNullOrEmpty(resp) && resp.IndexOf("STATUS_FAILED", StringComparison.OrdinalIgnoreCase) < 0;
                }
            }
            catch { ok = false; }
            if (done != null) done(ok);
        });
    }

    public static void SyncMovePlaylistVideoAsync(string playlistBrowseId, string videoId, string setVideoId, string successorVideoId, string successorSetVideoId, Action<bool> done)
    {
        string pid = StripPlaylistBrowsePrefix(playlistBrowseId);
        if (string.IsNullOrEmpty(videoId) || !IsEditableRemotePlaylistId(pid) || !BrowserSessionService.IsAuthenticated)
        {
            if (done != null) done(false);
            return;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = false;
            try
            {
                string svid = (setVideoId ?? "").Trim();
                string succSvid = (successorSetVideoId ?? "").Trim();
                bool needSucc = !string.IsNullOrEmpty(successorVideoId);
                if (string.IsNullOrEmpty(svid) || (needSucc && string.IsNullOrEmpty(succSvid)))
                {
                    Dictionary<string, string> resolved = ResolveRemoteSetVideoIdsSync(playlistBrowseId);
                    if (string.IsNullOrEmpty(svid)) resolved.TryGetValue(videoId, out svid);
                    if (needSucc && string.IsNullOrEmpty(succSvid)) resolved.TryGetValue(successorVideoId, out succSvid);
                }

                if (!string.IsNullOrEmpty(svid) && (!needSucc || !string.IsNullOrEmpty(succSvid)))
                {
                    JavaScriptSerializer j = Util.NewJson();
                    string actionJson = "{\"action\":\"ACTION_MOVE_VIDEO_BEFORE\",\"setVideoId\":" + j.Serialize(svid)
                        + (needSucc ? (",\"movedSetVideoIdSuccessor\":" + j.Serialize(succSvid)) : "")
                        + "}";
                    string body = "{\"context\":" + ContextJson()
                        + ",\"playlistId\":" + j.Serialize(pid)
                        + ",\"actions\":[" + actionJson + "]}";
                    string resp = MusicPost("browse/edit_playlist", body);
                    ok = !string.IsNullOrEmpty(resp) && resp.IndexOf("STATUS_FAILED", StringComparison.OrdinalIgnoreCase) < 0;
                }
            }
            catch { ok = false; }
            if (done != null) done(ok);
        });
    }

    static bool IsEditableRemotePlaylistId(string pid)
    {
        if (string.IsNullOrEmpty(pid)) return false;
        if (IsSystemPlaylistBrowseId(pid) || IsSystemPlaylistBrowseId("VL" + pid)) return false;
        return pid.StartsWith("PL", StringComparison.OrdinalIgnoreCase);
    }

    static string ResolveRemoteSetVideoIdSync(string playlistBrowseId, string videoId)
    {
        Dictionary<string, string> map = ResolveRemoteSetVideoIdsSync(playlistBrowseId);
        string svid;
        return map.TryGetValue(videoId, out svid) ? svid : "";
    }

    static Dictionary<string, string> ResolveRemoteSetVideoIdsSync(string playlistBrowseId)
    {
        Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool ok;
        List<OnlineItem> items = FetchPlaylistTracksSync(NormalizePlaylistBrowseId(playlistBrowseId), 3, out ok);
        for (int i = 0; i < items.Count; i++)
        {
            OnlineItem it = items[i];
            if (it != null && !string.IsNullOrEmpty(it.Id) && !string.IsNullOrEmpty(it.SetVideoId) && !map.ContainsKey(it.Id))
                map[it.Id] = it.SetVideoId;
        }
        return map;
    }

    static string ExtractAddedSetVideoId(JavaScriptSerializer j, string resp)
    {
        try
        {
            object root = j.DeserializeObject(resp);
            string found = "";
            WalkDict(root, delegate(string k, Dictionary<string, object> d)
            {
                if (!string.IsNullOrEmpty(found)) return;
                if (k == "playlistEditVideoAddedResultData")
                {
                    string s = Util.DictStr(d, "setVideoId");
                    if (!string.IsNullOrEmpty(s)) found = s.Trim();
                }
            });
            return found;
        }
        catch { return ""; }
    }
}
