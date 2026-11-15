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
    //  Context menus
    // ===============================================================
    ContextMenuStrip NewMenu()
    {
        ContextMenuStrip m = new ContextMenuStrip();
        m.Renderer = new ToolStripProfessionalRenderer(new DarkColors());
        m.BackColor = Theme.SurfaceTop;
        m.ForeColor = Theme.Text;
        m.Font = Theme.Body;
        return m;
    }

    void StyleDrop(ToolStripMenuItem mi)
    {
        mi.DropDown.Renderer = new ToolStripProfessionalRenderer(new DarkColors());
        mi.DropDown.BackColor = Theme.SurfaceTop;
        mi.DropDown.ForeColor = Theme.Text;
        mi.DropDown.Font = Theme.Body;
    }

    void OnRowContext(int idx, Point pt)
    {
        if (idx < 0 || idx >= list.Rows.Count) return;
        Row r = list.Rows[idx];
        if (r.Banner) return;
        ContextMenuStrip m = NewMenu();

        if (r.IsHeader)
        {
            Playlist pl = r.Tag as Playlist;
            m.Items.Add("Play", null, delegate { OnActivated(idx); });
            m.Items.Add("Shuffle play", null, delegate { StartQueue(Section(idx), 0, true); });
            if (Section(idx).Any(x => x.IsOnline))
                m.Items.Add("Download all", null, delegate
                {
                    foreach (Track st in Section(idx)) if (st.IsOnline) DownloadManual(st);
                });
            if (pl != null && pl != playlists[0])
            {
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add("Rename", null, delegate
                {
                    string n = Dialogs.Prompt(this, "Rename playlist", "Playlist name", pl.Name);
                    if (!string.IsNullOrEmpty(n)) { pl.Name = n; SavePlaylists(); RefreshList(true); }
                });
                m.Items.Add("Delete playlist", null, delegate
                {
                    playlists.Remove(pl);
                    SavePlaylists();
                    RefreshList(true);
                });
            }
        }
        else
        {
            Track t = r.T;
            m.Items.Add("Play", null, delegate { OnActivated(idx); });
            if (r.Tag is int && queueSidebar != null && queueSidebar.Visible)
            {
                int qi = (int)r.Tag;
                m.Items.Add("Remove from queue", null, delegate { RemoveFromQueue(qi); });
            }
            else
            {
                m.Items.Add("Play next", null, delegate { PlayNext(t); });
                m.Items.Add("Add to queue", null, delegate { Enqueue(t); });
            }
            if (!string.IsNullOrEmpty(t.Artist) && view != ViewKind.Artist)
                AddArtistMenuItems(m, t);
            if (t.IsOnline)
            {
                m.Items.Add("Start Radio", null, delegate { StartRadioForTrack(t); });
                if (ListenTogetherService.IsConnected && !ListenTogetherService.IsHost)
                {
                    m.Items.Add("Suggest to Listen Together", null, delegate
                    {
                        ListenTogetherService.SuggestTrackToRoom(t);
                    });
                }
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(IsLiked(t) ? "Remove from liked songs" : "Add to liked songs", null, delegate { ToggleLike(t); });

            ToolStripMenuItem addTo = new ToolStripMenuItem("Add to playlist");
            StyleDrop(addTo);
            for (int i = 1; i < playlists.Count; i++)
            {
                Playlist pp = playlists[i];
                addTo.DropDownItems.Add(pp.Name, null, delegate { AddToPlaylist(pp, t); });
            }
            if (playlists.Count > 1) addTo.DropDownItems.Add(new ToolStripSeparator());
            addTo.DropDownItems.Add("New playlist\u2026", null, delegate { NewPlaylistWith(t); });
            m.Items.Add(addTo);

            Playlist src = r.Tag as Playlist;
            if (view == ViewKind.Playlists && src != null)
                m.Items.Add("Remove from this playlist", null, delegate
                {
                    src.Paths.Remove(t.Src);
                    if (src == playlists[0]) likedSet.Remove(t.Src);
                    SavePlaylists();
                    RefreshList(true);
                    UpdateLikeButton();
                });

            m.Items.Add(new ToolStripSeparator());
            if (t.IsOnline)
            {
                if (IsDownloaded(t))
                    m.Items.Add("Remove download", null, delegate { RemoveDownload(t); });
                else
                    m.Items.Add("Download", null, delegate { DownloadManual(t); });
                m.Items.Add("Open on YouTube", null, delegate
                {
                    try { Process.Start("https://www.youtube.com/watch?v=" + t.VideoId); } catch { }
                });
            }
            else
                m.Items.Add("Show in Explorer", null, delegate
                {
                    try { Process.Start("explorer.exe", "/select,\"" + t.Src + "\""); } catch { }
                });
        }
        m.Show(list, pt);
    }
}