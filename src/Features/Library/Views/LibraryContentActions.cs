using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

partial class AppWindow
{
    void OpenCollectionMoreSheet()
    {
        List<Track> trSnap = ResolveCollectionTracks(colKey, colPlaylist, colKey == "top100" ? colSortIdx : 0);
        OpenCollectionMoreSheetFor(colKey, colTitle, colIcon, colArtStyle, colPlaylist, trSnap);
    }

    void OpenCollectionMoreSheetFor(string key, string title, IK icon, int artStyle, Playlist userPl, List<Track> tracks)
    {
        List<Track> trCopy = tracks != null ? new List<Track>(tracks) : new List<Track>();
        string capKey = key ?? "";
        string capTitle = string.IsNullOrEmpty(title) ? "Playlist" : title;
        string imgKey = GetCollectionCoverImgKey(capKey, userPl, trCopy);
        string customPath = GetCollectionCoverPath(capKey, userPl);
        string headerImg = (!string.IsNullOrEmpty(customPath) && File.Exists(customPath)) ? ("img:" + customPath) : "";

        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = capTitle,
            Subtitle = "",
            ImgKey = !string.IsNullOrEmpty(headerImg) ? headerImg : (artStyle == 5 && !string.IsNullOrEmpty(imgKey) ? imgKey : ""),
            ArtStyle = artStyle,
            FallbackIcon = icon,
            ShowPlay = false,
            OnPlay = delegate { if (trCopy.Count > 0) StartQueue(trCopy, 0, false); }
        };

        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Shuffle,
            Label = "Shuffle",
            Enabled = trCopy.Count > 0,
            OnClick = delegate { if (trCopy.Count > 0) StartQueue(trCopy, 0, true); }
        });

        DrawerActionGroup gQueue = new DrawerActionGroup();
        gQueue.Items.Add(new DrawerActionItem
        {
            Icon = IK.List,
            Title = "Play next",
            Subtitle = "Add to the top of your queue",
            Enabled = trCopy.Count > 0,
            OnClick = delegate { for (int i = trCopy.Count - 1; i >= 0; i--) PlayNext(trCopy[i]); }
        });
        gQueue.Items.Add(new DrawerActionItem
        {
            Icon = IK.Queue,
            Title = "Add to queue",
            Subtitle = "Add to the bottom of your queue",
            Enabled = trCopy.Count > 0,
            OnClick = delegate { foreach (Track t in trCopy) Enqueue(t); }
        });
        m.Groups.Add(gQueue);

        string pinKey = "col:" + capKey;
        bool isPinned = pinnedSpeedDial.Contains(pinKey);
        DrawerActionGroup gLib = new DrawerActionGroup();
        gLib.Items.Add(new DrawerActionItem
        {
            Icon = isPinned ? IK.Unpin : IK.Pin,
            Title = isPinned ? "Unpin from Speed dial" : "Pin to Speed dial",
            OnClick = delegate { ToggleSpeedDialPin(pinKey); }
        });
        gLib.Items.Add(new DrawerActionItem
        {
            Icon = IK.VisibilityOff,
            Title = "Hide locally",
            OnClick = delegate
            {
                if (!hiddenHomeItems.Contains(pinKey))
                {
                    hiddenHomeItems.Add(pinKey);
                    InvalidateHomeRowsCache();
                    SaveSettings();
                    if (view == ViewKind.Collection && string.Equals(colKey, capKey, StringComparison.OrdinalIgnoreCase))
                        GoBack();
                    else
                        RefreshList(true);
                    if (undoSnackbar != null)
                    {
                        undoSnackbar.ShowMessage("Hidden \"" + capTitle + "\"", delegate
                        {
                            hiddenHomeItems.Remove(pinKey);
                            InvalidateHomeRowsCache();
                            SaveSettings();
                            RefreshList(true);
                        }, 4500);
                    }
                }
            }
        });
        gLib.Items.Add(new DrawerActionItem
        {
            Icon = IK.Download,
            Title = "Download",
            Subtitle = "Make available for offline playback",
            Enabled = trCopy.Any(x => x != null && x.IsOnline),
            KeepOpen = true,
            OnClick = delegate
            {
                DownloadManualBatch(trCopy);
            }
        });
        m.Groups.Add(gLib);

        DrawerActionGroup gExp = new DrawerActionGroup();
        gExp.Items.Add(new DrawerActionItem
        {
            Icon = IK.Share,
            Title = "Export playlist",
            OnClick = delegate { CollectionExportDialog.Show(this, capTitle, trCopy); }
        });
        m.Groups.Add(gExp);

        if (string.Equals(capKey, "downloaded", StringComparison.OrdinalIgnoreCase))
        {
            DrawerActionGroup gDl = new DrawerActionGroup();
            gDl.Items.Add(new DrawerActionItem
            {
                Icon = IK.Folder,
                Title = "Open download folder",
                Subtitle = HasConfiguredDownloadFolder() ? downloadFolder : DownloadsDir(),
                OnClick = delegate { OpenDownloadsFolderInExplorer(); }
            });
            m.Groups.Add(gDl);
        }

        if (string.Equals(capKey, "uploaded", StringComparison.OrdinalIgnoreCase))
        {
            DrawerActionGroup gUp = new DrawerActionGroup();
            gUp.Items.Add(new DrawerActionItem
            {
                Icon = IK.Folder,
                Title = "Add music folder...",
                OnClick = delegate { AddFolderDialog(); }
            });
            gUp.Items.Add(new DrawerActionItem
            {
                Icon = IK.Note,
                Title = "Add audio files...",
                OnClick = delegate { AddAudioFilesDialog(); }
            });
            if (folders.Count > 0)
            {
                gUp.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Sparkle,
                    Title = "Manage watched folders (" + folders.Count + ")",
                    OnClick = delegate { OpenManageLocalFoldersDrawer(); }
                });
            }
            m.Groups.Add(gUp);
        }

        if (userPl != null)
        {
            DrawerActionGroup gPl = new DrawerActionGroup();
            gPl.Items.Add(new DrawerActionItem
            {
                Icon = IK.Edit,
                Title = "Rename playlist",
                OnClick = delegate
                {
                    string nn = Dialogs.Prompt(this, "Rename playlist", "Playlist name:", userPl.Name);
                    if (!string.IsNullOrWhiteSpace(nn))
                    {
                        string oldName = userPl.Name ?? "";
                        string newName = nn.Trim();
                        userPl.Name = newName;
                        if (colPlaylist == userPl)
                        {
                            colTitle = newName;
                            colKey = "pl:" + newName;
                        }
                        string oldPin = "col:pl:" + oldName;
                        string newPin = "col:pl:" + newName;
                        if (!string.Equals(oldPin, newPin, StringComparison.OrdinalIgnoreCase) && pinnedSpeedDial.Remove(oldPin))
                        {
                            pinnedSpeedDial.Add(newPin);
                            for (int pi = 0; pi < pinnedSpeedDialOrder.Count; pi++)
                            {
                                if (string.Equals(pinnedSpeedDialOrder[pi], oldPin, StringComparison.OrdinalIgnoreCase))
                                    pinnedSpeedDialOrder[pi] = newPin;
                            }
                            InvalidateHomeRowsCache();
                            SaveSettings();
                        }
                        SavePlaylists();
                        if (!string.IsNullOrEmpty(userPl.RemoteBrowseId) && CanSyncWritesToYouTube())
                            MetrolistBrowse.SyncRenamePlaylistAsync(userPl.RemoteBrowseId, newName, null);
                        RefreshList(true);
                    }
                }
            });
            gPl.Items.Add(new DrawerActionItem
            {
                Icon = IK.Delete,
                Title = "Delete playlist",
                Danger = true,
                OnClick = delegate { DeletePlaylistWithSafePrompt(userPl); }
            });
            m.Groups.Add(gPl);
        }

        EnsureExpressiveDrawer().ShowDrawer(this, m);
    }

    AutoPlaylistCard MakeLibraryPlaylistCard(string key, string title, string sub, IK icon, int artStyle, List<Track> tracks, Playlist userPl)
    {
        List<Track> trSnap = tracks != null ? new List<Track>(tracks) : new List<Track>();
        string imgKey = GetCollectionCoverImgKey(key, userPl, trSnap);
        string[] collageKeys = GetCollectionCoverCollageKeys(key, userPl, trSnap);
        return new AutoPlaylistCard
        {
            Title = title,
            Subtitle = sub,
            Icon = icon,
            ArtStyle = artStyle,
            ImgKey = imgKey,
            CollageImgKeys = collageKeys,
            PlRef = userPl,
            OnClick = delegate { OpenLibraryCollection(key, title, icon, artStyle, userPl); },
            OnMoreClick = delegate(Point pt) { OpenCollectionMoreSheetFor(key, title, icon, artStyle, userPl, trSnap); }
        };
    }

    void MoveCollectionTrack(int fromIdx, int toIdx)
    {
        Playlist targetPl = colPlaylist ?? (string.Equals(colKey, "liked", StringComparison.OrdinalIgnoreCase) && playlists.Count > 0 ? playlists[0] : null);
        if (targetPl == null) return;
        List<Track> tracks = CollectPlaylistTracks(targetPl);
        if (fromIdx < 0 || fromIdx >= tracks.Count || toIdx < 0 || toIdx >= tracks.Count || fromIdx == toIdx) return;
        Track mv = tracks[fromIdx];
        tracks.RemoveAt(fromIdx);
        tracks.Insert(toIdx, mv);
        targetPl.Paths = new List<string>(tracks.Count);
        foreach (Track tr in tracks)
        {
            if (tr != null && !string.IsNullOrEmpty(tr.Src))
                targetPl.Paths.Add(tr.Src);
        }
        if (!string.IsNullOrEmpty(targetPl.RemoteBrowseId) && mv != null && !string.IsNullOrEmpty(mv.Src))
        {
            pendingRemoteMovePlaylist = targetPl;
            pendingRemoteMoveSrc = mv.Src;
        }
        if (list != null && list.Rows.Count > 0 && list.Rows[0].IsCollectionHeader)
        {
            list.Rows[0].CollectionCollageKeys = GetCollectionCoverCollageKeys(colKey, colPlaylist, tracks);
            list.Rows[0].ImgKey = GetCollectionCoverImgKey(colKey, colPlaylist, tracks);
        }
    }
}
