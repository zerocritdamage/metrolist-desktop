using System;
using System.Collections.Generic;

partial class AppWindow
{
    readonly HashSet<string> syncingRemotePlaylists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> hydratedRemotePlaylists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    bool CanSyncWritesToYouTube()
    {
        return ytmTwoWaySync && BrowserSessionService.IsAuthenticated;
    }

    string FormatLastSyncedText()
    {
        if (accountLibrarySyncing) return "Syncing...";
        if (lastAccountLibrarySyncUtc <= DateTime.MinValue) return "Never synced";
        TimeSpan age = DateTime.UtcNow - lastAccountLibrarySyncUtc;
        if (age.TotalSeconds < 60) return "Just now";
        if (age.TotalMinutes < 60) return ((int)Math.Floor(age.TotalMinutes)) + "m ago";
        if (age.TotalHours < 24) return ((int)Math.Floor(age.TotalHours)) + "h ago";
        return lastAccountLibrarySyncUtc.ToLocalTime().ToString("MMM d, HH:mm");
    }

    void SyncAccountLibrary(bool force, bool showToast)
    {
        if (!BrowserSessionService.IsAuthenticated)
        {
            if (showToast && undoSnackbar != null)
                undoSnackbar.ShowMessage("Sign in with a YouTube Music account first", null, 3000);
            return;
        }
        if (accountLibrarySyncing) return;
        if (!force && (DateTime.UtcNow - lastAccountLibrarySyncUtc).TotalSeconds < 60) return;

        accountLibrarySyncing = true;
        int gen = ++accountLibrarySyncGen;
        if (accountDialog != null && accountDialog.Visible) accountDialog.Invalidate();
        if (view == ViewKind.Settings) RefreshSettings();

        MetrolistBrowse.FetchAccountLibraryAsync(delegate(AccountLibrarySyncResult res)
        {
            try
            {
                if (IsDisposed || Disposing || !IsHandleCreated) return;
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || Disposing) return;
                    if (gen != accountLibrarySyncGen) return;

                    accountLibrarySyncing = false;
                    if (res == null || !res.Ok)
                    {
                        if (accountDialog != null && accountDialog.Visible) accountDialog.Invalidate();
                        if (view == ViewKind.Settings) RefreshSettings();
                        if (showToast && undoSnackbar != null)
                        {
                            string err = (res != null && !string.IsNullOrEmpty(res.Error)) ? res.Error : "Library sync failed";
                            undoSnackbar.ShowMessage(err, null, 3200);
                        }
                        return;
                    }

                    lastAccountLibrarySyncUtc = DateTime.UtcNow;
                    ApplyAccountLibrarySyncResult(res, showToast);
                }));
            }
            catch { }
        });
    }

    void ApplyAccountLibrarySyncResult(AccountLibrarySyncResult res, bool showToast)
    {
        if (playlists.Count == 0 || playlists[0].Name != "Liked songs")
        {
            Playlist liked = new Playlist();
            liked.Name = "Liked songs";
            playlists.Insert(0, liked);
        }

        int likedAdded = 0;
        if (res.LikedSongs != null)
        {
            Playlist likedPl = playlists[0];
            for (int i = 0; i < res.LikedSongs.Count; i++)
            {
                Track t = RegisterSyncedOnlineTrack(res.LikedSongs[i]);
                if (t == null) continue;
                if (likedSet.Add(t.Src))
                {
                    likedPl.Paths.Add(t.Src);
                    likedAdded++;
                }
            }
        }

        int plSynced = 0;
        if (res.Playlists != null)
        {
            for (int i = 0; i < res.Playlists.Count; i++)
            {
                SyncedPlaylistInfo sp = res.Playlists[i];
                if (sp == null || string.IsNullOrEmpty(sp.Name) || string.IsNullOrEmpty(sp.BrowseId)) continue;

                Playlist target = FindPlaylistForRemoteSync(sp.BrowseId, sp.Name);
                if (target == null)
                {
                    target = new Playlist();
                    target.Name = sp.Name;
                    playlists.Add(target);
                }

                target.RemoteBrowseId = sp.BrowseId;
                if (!string.IsNullOrEmpty(sp.ThumbUrl))
                    target.RemoteThumbUrl = sp.ThumbUrl;

                if (sp.Tracks != null && sp.Tracks.Count > 0)
                {
                    HashSet<string> existing = new HashSet<string>(target.Paths, StringComparer.OrdinalIgnoreCase);
                    for (int k = 0; k < sp.Tracks.Count; k++)
                    {
                        OnlineItem item = sp.Tracks[k];
                        Track tr = RegisterSyncedOnlineTrack(item);
                        if (tr == null) continue;
                        if (item != null && !string.IsNullOrEmpty(item.SetVideoId))
                            target.RemoteSetVideoIds[tr.Src] = item.SetVideoId;
                        if (existing.Add(tr.Src))
                            target.Paths.Add(tr.Src);
                    }
                }
                plSynced++;
            }
        }

        syncedAccountArtists.Clear();
        HashSet<string> seenArtists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (res.Artists != null)
        {
            for (int i = 0; i < res.Artists.Count; i++)
            {
                SyncedArtistInfo a = res.Artists[i];
                if (a == null || string.IsNullOrEmpty(a.Name)) continue;
                string key = !string.IsNullOrEmpty(a.ChannelId) ? a.ChannelId : a.Name;
                if (!seenArtists.Add(key)) continue;

                syncedAccountArtists.Add(a);
                if (!string.IsNullOrEmpty(a.ChannelId)) subscribedArtists.Add(a.ChannelId);
                if (!string.IsNullOrEmpty(a.Name)) subscribedArtists.Add(a.Name);
            }
        }

        syncedAccountAlbums.Clear();
        HashSet<string> seenAlbums = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (res.Albums != null)
        {
            for (int i = 0; i < res.Albums.Count; i++)
            {
                SyncedAlbumInfo al = res.Albums[i];
                if (al == null || string.IsNullOrEmpty(al.Title)) continue;
                string key = !string.IsNullOrEmpty(al.BrowseId) ? al.BrowseId : al.Title;
                if (seenAlbums.Add(key)) syncedAccountAlbums.Add(al);
            }
        }

        syncedAccountPodcasts.Clear();
        HashSet<string> seenPods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (res.Podcasts != null)
        {
            for (int i = 0; i < res.Podcasts.Count; i++)
            {
                SyncedPodcastInfo pd = res.Podcasts[i];
                if (pd == null || string.IsNullOrEmpty(pd.Title)) continue;
                string key = !string.IsNullOrEmpty(pd.BrowseId) ? pd.BrowseId : pd.Title;
                if (seenPods.Add(key)) syncedAccountPodcasts.Add(pd);
            }
        }

        syncedSavedEpisodeSrcs.Clear();
        HashSet<string> seenEps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (res.SavedEpisodes != null)
        {
            for (int i = 0; i < res.SavedEpisodes.Count; i++)
            {
                Track epTr = RegisterSyncedOnlineTrack(res.SavedEpisodes[i]);
                if (epTr != null && seenEps.Add(epTr.Src))
                    syncedSavedEpisodeSrcs.Add(epTr.Src);
            }
        }

        SaveOnline();
        SavePlaylists();
        SaveSyncedArtists();
        SaveSyncedAlbums();
        SaveSyncedPodcasts();
        SaveSettings();

        UpdateLikeButton();
        if (accountDialog != null && accountDialog.Visible) accountDialog.Invalidate();
        if (view == ViewKind.Settings) RefreshSettings();
        if (view == ViewKind.Playlists || view == ViewKind.Collection) RefreshList(true);

        if (showToast && undoSnackbar != null)
        {
            int likedTotal = res.LikedSongs != null ? res.LikedSongs.Count : 0;
            string msg = string.Format("Synced {0} liked, {1} playlists, {2} albums, {3} artists",
                likedTotal, plSynced, syncedAccountAlbums.Count, syncedAccountArtists.Count);
            undoSnackbar.ShowMessage(msg, null, 3400);
        }
    }

    Track RegisterSyncedOnlineTrack(OnlineItem item)
    {
        if (item == null || string.IsNullOrEmpty(item.Id)) return null;
        Track t = GetOnline(item.Id, item.Title, item.Uploader, item.Dur, item.ChannelId, item.Album, item.Year, item.Artists);
        KeepNoSave(t);
        return t;
    }

    Playlist FindPlaylistForRemoteSync(string browseId, string name)
    {
        for (int i = 1; i < playlists.Count; i++)
        {
            Playlist p = playlists[i];
            if (p != null && !string.IsNullOrEmpty(p.RemoteBrowseId)
                && string.Equals(p.RemoteBrowseId, browseId, StringComparison.OrdinalIgnoreCase))
                return p;
        }
        for (int i = 1; i < playlists.Count; i++)
        {
            Playlist p = playlists[i];
            if (p != null && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                return p;
        }
        return null;
    }

    void EnsureSyncedPlaylistTracksLoaded(Playlist pl)
    {
        if (pl == null || string.IsNullOrEmpty(pl.RemoteBrowseId) || !BrowserSessionService.IsAuthenticated) return;
        string bid = pl.RemoteBrowseId;
        if (pl.Paths.Count > 0 && hydratedRemotePlaylists.Contains(bid)) return;
        if (!syncingRemotePlaylists.Add(bid)) return;

        int gen = accountLibrarySyncGen;
        MetrolistBrowse.FetchAccountPlaylistTracksAsync(bid, delegate(List<OnlineItem> items)
        {
            try
            {
                if (IsDisposed || Disposing || !IsHandleCreated) return;
                BeginInvoke(new Action(delegate
                {
                    syncingRemotePlaylists.Remove(bid);
                    if (IsDisposed || Disposing) return;
                    if (gen != accountLibrarySyncGen) return;

                    hydratedRemotePlaylists.Add(bid);
                    if (items == null || items.Count == 0) return;

                    HashSet<string> existing = new HashSet<string>(pl.Paths, StringComparer.OrdinalIgnoreCase);
                    bool changed = false;
                    for (int i = 0; i < items.Count; i++)
                    {
                        OnlineItem it = items[i];
                        Track tr = RegisterSyncedOnlineTrack(it);
                        if (tr == null) continue;
                        if (it != null && !string.IsNullOrEmpty(it.SetVideoId))
                            pl.RemoteSetVideoIds[tr.Src] = it.SetVideoId;
                        if (existing.Add(tr.Src))
                        {
                            pl.Paths.Add(tr.Src);
                            changed = true;
                        }
                    }

                    if (changed)
                    {
                        SaveOnline();
                        SavePlaylists();
                        if ((view == ViewKind.Collection && colPlaylist == pl) || view == ViewKind.Playlists)
                            RefreshList(true);
                    }
                }));
            }
            catch { }
        });
    }

    void ClearAccountLibrarySyncState()
    {
        accountLibrarySyncGen++;
        accountLibrarySyncing = false;
        lastAccountLibrarySyncUtc = DateTime.MinValue;
        pendingRemoteMovePlaylist = null;
        pendingRemoteMoveSrc = "";
        syncingRemotePlaylists.Clear();
        hydratedRemotePlaylists.Clear();
        syncedAccountArtists.Clear();
        syncedAccountAlbums.Clear();
        syncedAccountPodcasts.Clear();
        syncedSavedEpisodeSrcs.Clear();
        SaveSyncedArtists();
        SaveSyncedAlbums();
        SaveSyncedPodcasts();
        SaveSettings();
        if (accountDialog != null && accountDialog.Visible) accountDialog.Invalidate();
        if (view == ViewKind.Settings) RefreshSettings();
        if (view == ViewKind.Playlists) RefreshList(true);
    }

    void CreatePlaylistSynced(Playlist np, List<Track> initialTracks)
    {
        if (np == null || !string.IsNullOrEmpty(np.RemoteBrowseId) || !CanSyncWritesToYouTube()) return;
        int gen = accountLibrarySyncGen;
        List<Track> snapTracks = initialTracks != null ? new List<Track>(initialTracks) : null;
        MetrolistBrowse.SyncCreatePlaylistAsync(np.Name, delegate(string browseId)
        {
            if (string.IsNullOrEmpty(browseId)) return;
            try
            {
                if (IsDisposed || Disposing || !IsHandleCreated) return;
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || Disposing || gen != accountLibrarySyncGen) return;
                    np.RemoteBrowseId = browseId;
                    SavePlaylists();
                    if (snapTracks != null)
                    {
                        for (int i = 0; i < snapTracks.Count; i++)
                            SyncAddTrackToRemotePlaylist(np, snapTracks[i]);
                    }
                    if (view == ViewKind.Playlists || view == ViewKind.Collection) RefreshList(true);
                }));
            }
            catch { }
        });
    }

    void SyncAddTrackToRemotePlaylist(Playlist p, Track t)
    {
        if (!CanSyncWritesToYouTube() || p == null || t == null || !t.IsOnline || string.IsNullOrEmpty(t.VideoId) || string.IsNullOrEmpty(p.RemoteBrowseId))
            return;
        string srcKey = t.Src;
        MetrolistBrowse.SyncAddToPlaylistAsync(p.RemoteBrowseId, t.VideoId, delegate(bool ok, string setVideoId)
        {
            if (!ok || string.IsNullOrEmpty(setVideoId) || string.IsNullOrEmpty(srcKey)) return;
            try
            {
                if (IsDisposed || Disposing || !IsHandleCreated) return;
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed || Disposing) return;
                    p.RemoteSetVideoIds[srcKey] = setVideoId;
                }));
            }
            catch { }
        });
    }

    void SyncRemoveTrackFromRemotePlaylist(Playlist p, Track t)
    {
        if (!CanSyncWritesToYouTube() || p == null || t == null || !t.IsOnline || string.IsNullOrEmpty(t.VideoId))
            return;
        if (playlists.Count > 0 && p == playlists[0])
        {
            MetrolistBrowse.SyncLikeVideoAsync(t.VideoId, false, null);
            return;
        }
        if (string.IsNullOrEmpty(p.RemoteBrowseId)) return;
        string svid = "";
        p.RemoteSetVideoIds.TryGetValue(t.Src, out svid);
        p.RemoteSetVideoIds.Remove(t.Src);
        MetrolistBrowse.SyncRemoveFromPlaylistAsync(p.RemoteBrowseId, t.VideoId, svid, null);
    }

    bool DeletePlaylistWithSafePrompt(Playlist userPl)
    {
        if (userPl == null) return false;
        bool deleteRemote = false;
        if (!string.IsNullOrEmpty(userPl.RemoteBrowseId) && CanSyncWritesToYouTube())
        {
            int choice = Dialogs.Choose(this,
                "Delete \"" + (userPl.Name ?? "Playlist") + "\"?",
                new string[] { "Remove from Metrolist only", "Also delete on YouTube Music" }, 0);
            if (choice < 0) return false;
            deleteRemote = (choice == 1);
        }

        string delPin = "col:pl:" + (userPl.Name ?? "");
        if (pinnedSpeedDial.Remove(delPin))
        {
            for (int pi = pinnedSpeedDialOrder.Count - 1; pi >= 0; pi--)
            {
                if (string.Equals(pinnedSpeedDialOrder[pi], delPin, StringComparison.OrdinalIgnoreCase))
                    pinnedSpeedDialOrder.RemoveAt(pi);
            }
            InvalidateHomeRowsCache();
            SaveSettings();
        }
        playlists.Remove(userPl);
        SavePlaylists();
        if (view == ViewKind.Collection && colPlaylist == userPl) GoBack();
        else RefreshList(true);

        if (deleteRemote)
            MetrolistBrowse.SyncDeletePlaylistAsync(userPl.RemoteBrowseId, null);
        return true;
    }

    void FlushPendingRemotePlaylistReorder()
    {
        Playlist pl = pendingRemoteMovePlaylist;
        string mvSrc = pendingRemoteMoveSrc;
        pendingRemoteMovePlaylist = null;
        pendingRemoteMoveSrc = "";
        if (pl == null || string.IsNullOrEmpty(mvSrc) || string.IsNullOrEmpty(pl.RemoteBrowseId) || !CanSyncWritesToYouTube())
            return;

        int idx = pl.Paths.FindIndex(delegate(string s) { return string.Equals(s, mvSrc, StringComparison.OrdinalIgnoreCase); });
        if (idx < 0) return;
        string vid = ExtractOnlineVideoIdFromSrc(mvSrc);
        if (string.IsNullOrEmpty(vid)) return;

        string svid = "";
        pl.RemoteSetVideoIds.TryGetValue(mvSrc, out svid);

        string succVid = "";
        string succSvid = "";
        if (idx + 1 < pl.Paths.Count)
        {
            string nextSrc = pl.Paths[idx + 1];
            succVid = ExtractOnlineVideoIdFromSrc(nextSrc);
            if (!string.IsNullOrEmpty(nextSrc))
                pl.RemoteSetVideoIds.TryGetValue(nextSrc, out succSvid);
        }

        MetrolistBrowse.SyncMovePlaylistVideoAsync(pl.RemoteBrowseId, vid, svid, succVid, succSvid, null);
    }

    static string ExtractOnlineVideoIdFromSrc(string src)
    {
        if (string.IsNullOrEmpty(src)) return "";
        if (src.StartsWith("yt:", StringComparison.OrdinalIgnoreCase) && src.Length > 3)
            return src.Substring(3);
        return "";
    }
}
