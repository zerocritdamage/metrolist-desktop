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

partial class MainForm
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
        if (view == ViewKind.Playlists) RefreshList(true);
        UpdateLikeButton();
    }

    void AddToPlaylist(Playlist p, Track t)
    {
        Keep(t);
        if (!p.Paths.Contains(t.Src)) p.Paths.Add(t.Src);
        SavePlaylists();
        if (view == ViewKind.Playlists) RefreshList(true);
    }

    void NewPlaylistWith(Track t)
    {
        string name = Dialogs.Prompt(this, "New playlist", "Playlist name", "");
        if (string.IsNullOrEmpty(name)) return;
        Playlist p = playlists.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.CurrentCultureIgnoreCase));
        if (p == null)
        {
            p = new Playlist();
            p.Name = name;
            playlists.Add(p);
        }
        AddToPlaylist(p, t);
    }
}
