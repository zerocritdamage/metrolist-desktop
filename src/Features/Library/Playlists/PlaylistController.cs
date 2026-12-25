using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{    // ===============================================================
    //  Likes and playlists
    // ===============================================================
    bool IsLiked(Track t)
    {
        return t != null && likedSet.Contains(t.Src);
    }

    void ToggleLike(Track t)
    {
        if (t == null) return;
        Keep(t);
        if (likedSet.Contains(t.Src)) { likedSet.Remove(t.Src); playlists[0].Paths.Remove(t.Src); }
        else { likedSet.Add(t.Src); playlists[0].Paths.Add(t.Src); }
        Taste.Liked(t, likedSet.Contains(t.Src));
        SavePlaylists();
        if (t.IsOnline && !string.IsNullOrEmpty(t.VideoId) && CanSyncWritesToYouTube())
            MetrolistBrowse.SyncLikeVideoAsync(t.VideoId, likedSet.Contains(t.Src), null);
        if (view == ViewKind.Playlists) RefreshList(true);
        UpdateLikeButton();
    }

    void AddToPlaylist(Playlist p, Track t)
    {
        AddToPlaylist(p, t, false);
    }

    void AddToPlaylist(Playlist p, Track t, bool allowDuplicate)
    {
        if (p == null || t == null) return;
        Keep(t);
        bool added = false;
        if (allowDuplicate || !p.Paths.Contains(t.Src)) { p.Paths.Add(t.Src); added = true; }
        SavePlaylists();
        if (added)
            SyncAddTrackToRemotePlaylist(p, t);
        if (view == ViewKind.Playlists || view == ViewKind.Collection) RefreshList(true);
    }

    void ToggleSpeedDialPin(string src)
    {
        if (string.IsNullOrEmpty(src)) return;
        bool nowPinned;
        if (pinnedSpeedDial.Remove(src))
        {
            for (int i = pinnedSpeedDialOrder.Count - 1; i >= 0; i--)
                if (string.Equals(pinnedSpeedDialOrder[i], src, StringComparison.OrdinalIgnoreCase))
                    pinnedSpeedDialOrder.RemoveAt(i);
            nowPinned = false;
        }
        else
        {
            pinnedSpeedDial.Add(src);
            pinnedSpeedDialOrder.Add(src);
            nowPinned = true;
        }
        InvalidateHomeRowsCache();
        SaveSettings();
        SyncPlayerViewState();
        if (view == ViewKind.Home) RefreshList(true);
        if (undoSnackbar != null)
            undoSnackbar.ShowMessage(nowPinned ? "Pinned to Speed dial" : "Unpinned from Speed dial", null, 2500);
    }

    void MoveSpeedDialPin(string src, int delta)
    {
        if (string.IsNullOrEmpty(src) || delta == 0) return;
        int idx = -1;
        for (int i = 0; i < pinnedSpeedDialOrder.Count; i++)
        {
            if (string.Equals(pinnedSpeedDialOrder[i], src, StringComparison.OrdinalIgnoreCase))
            {
                idx = i;
                break;
            }
        }
        if (idx < 0) return;
        int next = idx + delta;
        if (next < 0 || next >= pinnedSpeedDialOrder.Count) return;
        string item = pinnedSpeedDialOrder[idx];
        pinnedSpeedDialOrder.RemoveAt(idx);
        pinnedSpeedDialOrder.Insert(next, item);
        InvalidateHomeRowsCache();
        SaveSettings();
        if (view == ViewKind.Home) RefreshList(true);
    }
}
