using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class AppWindow
{
    void OpenPlayerMoreDrawer()
    {
        if (cur == null) return;
        OpenTrackDrawer(cur, null, -1, null, true);
    }

    void OpenQueueItemDrawer(int idx)
    {
        if (idx < 0 || idx >= queue.Count) return;
        Track qt = queue[idx];
        int cap = idx;
        OpenTrackDrawer(qt, null, cap, delegate
        {
            if (IsListenTogetherGuest()) { PlayIndex(cap); }
            else { qIndex = cap; PlayIndex(qIndex); }
        }, false);
    }

    void OpenAlbumDrawer(string browseId, string title, string artist, string thumbUrl, List<Track> tracks, bool isBookmarked = false, Action onToggleBookmark = null, Action onRefetch = null, Action onHideFromHome = null)
    {
        EnsureExpressiveDrawer();
        List<Track> listTracks = tracks ?? new List<Track>();
        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = title ?? "Album",
            Subtitle = !string.IsNullOrEmpty(artist) ? artist : (listTracks.Count + " songs"),
            ImgKey = !string.IsNullOrEmpty(thumbUrl) ? ("url:" + thumbUrl) : (listTracks.Count > 0 ? listTracks[0].Src : ""),
            FallbackIcon = IK.Disc,
            ShowLike = onToggleBookmark != null,
            IsLiked = isBookmarked,
            OnLike = onToggleBookmark,
            ShowPlay = false,
            OnPlay = delegate { if (listTracks.Count > 0) StartQueue(listTracks, 0, false); }
        };

        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Play,
            Label = "Play",
            Enabled = listTracks.Count > 0,
            OnClick = delegate { if (listTracks.Count > 0) StartQueue(listTracks, 0, false); }
        });
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Shuffle,
            Label = "Shuffle",
            Enabled = listTracks.Count > 0,
            OnClick = delegate { if (listTracks.Count > 0) StartQueue(listTracks, 0, true); }
        });
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Share,
            Label = "Share",
            Enabled = !string.IsNullOrEmpty(browseId) || !string.IsNullOrEmpty(title),
            OnClick = delegate
            {
                try
                {
                    string url = !string.IsNullOrEmpty(browseId) ? ("https://music.youtube.com/browse/" + browseId) : title;
                    Clipboard.SetText(url);
                }
                catch { }
            }
        });

        if (listTracks.Count > 0)
        {
            DrawerActionGroup gQ = new DrawerActionGroup();
            gQ.Items.Add(new DrawerActionItem
            {
                Icon = IK.List,
                Title = "Play next",
                OnClick = delegate { for (int i = listTracks.Count - 1; i >= 0; i--) PlayNext(listTracks[i]); }
            });
            gQ.Items.Add(new DrawerActionItem
            {
                Icon = IK.Queue,
                Title = "Add to queue",
                OnClick = delegate { foreach (Track at in listTracks) Enqueue(at); }
            });
            m.Groups.Add(gQ);

            DrawerActionGroup gL = new DrawerActionGroup();
            gL.Items.Add(new DrawerActionItem
            {
                Icon = IK.PlaylistAdd,
                Title = "Add to playlist",
                KeepOpen = true,
                OnClick = delegate { OpenPlaylistChooser(listTracks); }
            });
            bool albumPinned = listTracks.Count > 0 && !string.IsNullOrEmpty(listTracks[0].Src) && pinnedSpeedDial.Contains(listTracks[0].Src);
            gL.Items.Add(new DrawerActionItem
            {
                Icon = albumPinned ? IK.Unpin : IK.Pin,
                Title = albumPinned ? "Unpin from Speed Dial" : "Pin to Speed Dial",
                OnClick = delegate
                {
                    if (listTracks.Count > 0) ToggleSpeedDialPin(listTracks[0].Src);
                }
            });
            if (listTracks.Any(x => x.IsOnline))
            {
                gL.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Download,
                    Title = "Download all",
                    KeepOpen = true,
                    OnClick = delegate { DownloadManualBatch(listTracks); }
                });
            }
            gL.Items.Add(new DrawerActionItem
            {
                Icon = IK.Share,
                Title = "Export album",
                Subtitle = "Save as CSV or M3U",
                KeepOpen = true,
                OnClick = delegate
                {
                    if (CollectionExportDialog.Show(this, title ?? "Album", listTracks) == DialogResult.OK &&
                        expressiveDrawer != null && expressiveDrawer.Visible)
                        expressiveDrawer.CloseOverlay();
                }
            });
            m.Groups.Add(gL);
        }

        DrawerActionGroup gNav = new DrawerActionGroup();
        if (!string.IsNullOrEmpty(artist))
        {
            gNav.Items.Add(new DrawerActionItem
            {
                Icon = IK.Person,
                Title = "View artist",
                Subtitle = artist,
                OnClick = delegate { OpenArtistSplitOrDirect(artist, null, albumArtistChannelId, true); }
            });
        }
        if (onRefetch != null)
        {
            gNav.Items.Add(new DrawerActionItem
            {
                Icon = IK.Refresh,
                Title = "Refetch",
                OnClick = onRefetch
            });
        }
        if (onHideFromHome != null)
        {
            gNav.Items.Add(new DrawerActionItem
            {
                Icon = IK.Close,
                Title = "Hide from Home",
                OnClick = onHideFromHome
            });
        }
        if (gNav.Items.Count > 0) m.Groups.Add(gNav);

        expressiveDrawer.ShowDrawer(this, m);
    }

    void OpenArtistDrawer(string name, string channelId, string imgKey, string subs, string audience, string bio, bool includePageActions)
    {
        if (string.IsNullOrEmpty(name)) return;
        EnsureExpressiveDrawer();
        bool isBlocked = blockedArtists.Contains(name);
        bool pinned = !string.IsNullOrEmpty(FindPinnedArtistKey(name, channelId));

        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = ArtistAliasService.GetDisplay(name, channelId),
            Subtitle = !string.IsNullOrEmpty(audience) ? audience : subs,
            ImgKey = imgKey ?? "",
            IsArtist = true,
            FallbackIcon = IK.Person,
            Bio = bio ?? ""
        };

        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Shuffle,
            Label = "Shuffle",
            OnClick = delegate
            {
                if (includePageActions) PlayCurrentList(true);
                else OpenArtistPage(name, channelId ?? "", null, true);
            }
        });
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Share,
            Label = "Share",
            OnClick = delegate
            {
                try
                {
                    string txt = (!string.IsNullOrEmpty(channelId) && channelId.StartsWith("UC", StringComparison.OrdinalIgnoreCase))
                        ? ("https://music.youtube.com/channel/" + channelId) : name;
                    Clipboard.SetText(txt);
                }
                catch { }
            }
        });

        DrawerActionGroup gMod = new DrawerActionGroup();
        gMod.Items.Add(new DrawerActionItem
        {
            Icon = pinned ? IK.Unpin : IK.Pin,
            Title = pinned ? "Unpin from Speed dial" : "Pin to Speed dial",
            OnClick = delegate { ToggleArtistSpeedDialPin(name, channelId, imgKey); }
        });
        gMod.Items.Add(new DrawerActionItem
        {
            Icon = IK.Block,
            Title = isBlocked ? "Unblock artist" : "Block artist",
            OnClick = delegate
            {
                if (isBlocked) blockedArtists.Remove(name);
                else blockedArtists.Add(name);
                SaveSettings();
                RefreshList(true);
            }
        });
        gMod.Items.Add(new DrawerActionItem
        {
            Icon = IK.Edit,
            Title = "Edit artist",
            KeepOpen = true,
            OnClick = delegate
            {
                EnsureEditArtistAliasOverlay().ShowDialogOverlay(this, name, channelId);
            }
        });
        gMod.Items.Add(new DrawerActionItem
        {
            Icon = IK.VisibilityOff,
            Title = "Hide from Home",
            OnClick = delegate
            {
                string hideKey = !string.IsNullOrEmpty(channelId) ? channelId : name;
                HideHomeItem(hideKey, ArtistAliasService.GetDisplay(name, channelId));
            }
        });
        m.Groups.Add(gMod);

        expressiveDrawer.ShowDrawer(this, m);
    }

    void OpenSpeedDialTrackDrawer(Track t)
    {
        if (t == null) return;
        EnsureExpressiveDrawer();
        bool pinned = !string.IsNullOrEmpty(t.Src) && pinnedSpeedDial.Contains(t.Src);
        int pinIdx = -1;
        if (pinned)
        {
            for (int i = 0; i < pinnedSpeedDialOrder.Count; i++)
            {
                if (string.Equals(pinnedSpeedDialOrder[i], t.Src, StringComparison.OrdinalIgnoreCase))
                {
                    pinIdx = i;
                    break;
                }
            }
        }

        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = t.Title ?? "Track",
            Subtitle = t.ArtistShown,
            ImgKey = t.Src,
            FallbackIcon = IK.Note,
            ShowPlay = false,
            OnPlay = delegate { StartQueue(new List<Track>(new Track[] { t }), 0, false); }
        };

        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Play,
            Label = "Play",
            OnClick = delegate { StartQueue(new List<Track>(new Track[] { t }), 0, false); }
        });
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Radio,
            Label = "Start radio",
            Enabled = t.IsOnline,
            OnClick = delegate { if (t.IsOnline) StartRadioForTrack(t); }
        });
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.PlaylistAdd,
            Label = "Add to playlist",
            KeepOpen = true,
            OnClick = delegate { OpenPlaylistChooser(t); }
        });

        DrawerActionGroup gPin = new DrawerActionGroup();
        gPin.Items.Add(new DrawerActionItem
        {
            Icon = pinned ? IK.Unpin : IK.Pin,
            Title = pinned ? "Unpin from Speed Dial" : "Pin to Speed Dial",
            OnClick = delegate { ToggleSpeedDialPin(t.Src); }
        });
        if (pinned && pinIdx > 0)
        {
            gPin.Items.Add(new DrawerActionItem
            {
                Icon = IK.ChevronLeft,
                Title = "Move left",
                OnClick = delegate { MoveSpeedDialPin(t.Src, -1); }
            });
        }
        if (pinned && pinIdx >= 0 && pinIdx < pinnedSpeedDialOrder.Count - 1)
        {
            gPin.Items.Add(new DrawerActionItem
            {
                Icon = IK.ChevronRight,
                Title = "Move right",
                OnClick = delegate { MoveSpeedDialPin(t.Src, 1); }
            });
        }
        m.Groups.Add(gPin);

        DrawerActionGroup gMore = new DrawerActionGroup();
        gMore.Items.Add(new DrawerActionItem
        {
            Icon = IK.More,
            Title = "More track options",
            OnClick = delegate { OpenTrackDrawer(t); }
        });
        m.Groups.Add(gMore);

        expressiveDrawer.ShowDrawer(this, m);
    }

    void OpenPlaylistDrawer(Playlist pl, int headerRowIdx, string fallbackTitle)
    {
        EnsureExpressiveDrawer();
        List<Track> secTracks = Section(headerRowIdx);
        string title = pl != null ? pl.Name : (fallbackTitle ?? "Playlist");
        string thumbSrc = (pl != null && !string.IsNullOrEmpty(pl.CoverPath)) ? ("img:" + pl.CoverPath) : (secTracks.Count > 0 ? secTracks[0].Src : "");

        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = title,
            Subtitle = secTracks.Count + (secTracks.Count == 1 ? " song" : " songs"),
            ImgKey = thumbSrc,
            FallbackIcon = IK.Library,
            ShowPlay = false,
            OnPlay = delegate { if (secTracks.Count > 0) StartQueue(secTracks, 0, false); }
        };

        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Play,
            Label = "Play",
            Enabled = secTracks.Count > 0,
            OnClick = delegate { if (secTracks.Count > 0) StartQueue(secTracks, 0, false); }
        });
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Shuffle,
            Label = "Shuffle",
            Enabled = secTracks.Count > 0,
            OnClick = delegate { if (secTracks.Count > 0) StartQueue(secTracks, 0, true); }
        });

        if (secTracks.Count > 0)
        {
            DrawerActionGroup gQ = new DrawerActionGroup();
            gQ.Items.Add(new DrawerActionItem
            {
                Icon = IK.List,
                Title = "Play next",
                OnClick = delegate { for (int i = secTracks.Count - 1; i >= 0; i--) PlayNext(secTracks[i]); }
            });
            gQ.Items.Add(new DrawerActionItem
            {
                Icon = IK.Queue,
                Title = "Add to queue",
                OnClick = delegate { foreach (Track t in secTracks) Enqueue(t); }
            });
            m.Groups.Add(gQ);

            if (secTracks.Any(x => x.IsOnline))
            {
                DrawerActionGroup gDl = new DrawerActionGroup();
                gDl.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Download,
                    Title = "Download all",
                    KeepOpen = true,
                    OnClick = delegate { DownloadManualBatch(secTracks); }
                });
                m.Groups.Add(gDl);
            }

            DrawerActionGroup gExp = new DrawerActionGroup();
            gExp.Items.Add(new DrawerActionItem
            {
                Icon = IK.Share,
                Title = "Export playlist",
                Subtitle = "Save as CSV or M3U",
                KeepOpen = true,
                OnClick = delegate
                {
                    if (CollectionExportDialog.Show(this, title, secTracks) == DialogResult.OK &&
                        expressiveDrawer != null && expressiveDrawer.Visible)
                        expressiveDrawer.CloseOverlay();
                }
            });
            m.Groups.Add(gExp);
        }

        if (pl != null && playlists.Count > 0 && pl != playlists[0])
        {
            DrawerActionGroup gManage = new DrawerActionGroup();
            gManage.Items.Add(new DrawerActionItem
            {
                Icon = IK.Image,
                Title = "Edit playlist cover",
                KeepOpen = true,
                OnClick = delegate
                {
                    Playlist plSnap = pl;
                    string plKey = "pl:" + (plSnap.Name ?? "");
                    bool hasCustom = !string.IsNullOrEmpty(plSnap.CoverPath) && System.IO.File.Exists(plSnap.CoverPath);
                    EnsureEditCoverOverlay().ShowDialogOverlay(
                        this,
                        hasCustom,
                        delegate
                        {
                            using (OpenFileDialog ofd = new OpenFileDialog())
                            {
                                ofd.Title = "Choose Playlist Cover Image";
                                ofd.Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif";
                                if (ofd.ShowDialog(this) == DialogResult.OK)
                                    SaveCollectionCoverImage(plKey, plSnap, ofd.FileName);
                            }
                        },
                        delegate { ClearCollectionCoverImage(plKey, plSnap); });
                }
            });
            gManage.Items.Add(new DrawerActionItem
            {
                Icon = IK.Edit,
                Title = "Rename playlist",
                KeepOpen = true,
                OnClick = delegate
                {
                    string n = Dialogs.Prompt(this, "Rename playlist", "Playlist name", pl.Name);
                    if (!string.IsNullOrEmpty(n))
                    {
                        pl.Name = n;
                        SavePlaylists();
                        RefreshList(true);
                        if (expressiveDrawer != null && expressiveDrawer.Visible)
                            expressiveDrawer.CloseOverlay();
                    }
                }
            });
            gManage.Items.Add(new DrawerActionItem
            {
                Icon = IK.Delete,
                Title = "Delete playlist",
                Danger = true,
                KeepOpen = true,
                OnClick = delegate
                {
                    if (DeletePlaylistWithSafePrompt(pl) && expressiveDrawer != null && expressiveDrawer.Visible)
                        expressiveDrawer.CloseOverlay();
                }
            });
            m.Groups.Add(gManage);
        }

        expressiveDrawer.ShowDrawer(this, m);
    }

    void OpenShelfCardDrawer(ShelfCard sc)
    {
        if (sc == null) return;
        if (!string.IsNullOrEmpty(sc.CollectionKey))
        {
            OpenCollectionMoreSheetFor(sc.CollectionKey, sc.Title, sc.FallbackIcon, sc.ArtStyle, sc.PlRef, sc.Tracks);
            return;
        }
        if (!string.IsNullOrEmpty(sc.PinKey) && sc.Tracks != null && sc.Tracks.Count == 1 && string.IsNullOrEmpty(sc.BrowseId))
        {
            OpenSpeedDialTrackDrawer(sc.Tracks[0]);
            return;
        }
        EnsureExpressiveDrawer();
        bool isArtist = sc.IsCircle || (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId.StartsWith("UC", StringComparison.OrdinalIgnoreCase));
        if (isArtist)
        {
            string realChId = (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId != "UC_ARTIST") ? sc.BrowseId : "";
            string realName = !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : sc.Title;
            OpenArtistDrawer(realName, realChId, sc.ImgKey, sc.Sub, "", "", false);
            return;
        }
        if (!string.IsNullOrEmpty(sc.BrowseId) && sc.BrowseId.StartsWith("VID:", StringComparison.OrdinalIgnoreCase))
        {
            string vid = sc.BrowseId.Substring(4);
            Track vt = GetOnline(vid, sc.Title, !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : artistName, 0, artistChannel);
            OpenTrackDrawer(vt);
            return;
        }
        if (!sc.IsAlbum && sc.Tracks.Count == 1 && string.IsNullOrEmpty(sc.BrowseId))
        {
            OpenTrackDrawer(sc.Tracks[0]);
            return;
        }
        string thumb = (!string.IsNullOrEmpty(sc.ImgKey) && sc.ImgKey.StartsWith("url:", StringComparison.OrdinalIgnoreCase))
            ? sc.ImgKey.Substring(4) : "";
        string bid = sc.BrowseId ?? "";
        string albTitle = !string.IsNullOrEmpty(sc.RawTitle) ? sc.RawTitle : sc.Title;
        string hideKey = !string.IsNullOrEmpty(bid) ? bid : (albTitle ?? "");
        Action hideAct = (view == ViewKind.Home && !string.IsNullOrEmpty(hideKey))
            ? (Action)delegate { HideHomeItem(hideKey, albTitle); }
            : null;
        OpenAlbumDrawer(bid, albTitle, !string.IsNullOrEmpty(sc.Artist) ? sc.Artist : sc.Sub, thumb, sc.Tracks, false, null,
            delegate
            {
                if (!string.IsNullOrEmpty(bid) || sc.IsAlbum)
                    OpenAlbumPage(bid, albTitle, sc.Artist, thumb, sc.Sub ?? "", sc.Tracks.Count > 0 ? sc.Tracks : null);
            }, hideAct);
    }

    void OpenYTItemDrawer(SearchYTItem yt)
    {
        if (yt == null) return;
        if (yt.Kind == 0 || yt.Kind == 1)
        {
            Track t = GetOnline(yt.Id, yt.Title, yt.Artist, yt.Dur, yt.ChannelId, yt.Album, yt.Year);
            OpenTrackDrawer(t);
            return;
        }
        if (yt.Kind == 3)
        {
            OpenArtistDrawer(yt.Title, yt.BrowseId, !string.IsNullOrEmpty(yt.ThumbUrl) ? ("url:" + yt.ThumbUrl) : "", yt.Subtitle, "", "", false);
            return;
        }
        string bid = !string.IsNullOrEmpty(yt.BrowseId) ? yt.BrowseId : yt.PlaylistId;
        OpenAlbumDrawer(bid, yt.Title, yt.Artist, yt.ThumbUrl, null, false, null,
            delegate
            {
                if (!string.IsNullOrEmpty(bid))
                    OpenAlbumPage(bid, yt.Title, yt.Artist, yt.ThumbUrl, yt.Subtitle ?? "");
            });
    }

    void OpenPluginSearchItemDrawer(Metrolist.Plugins.PluginSearchItem item, Metrolist.Plugins.ISearchProviderPlugin plugin)
    {
        if (item == null) return;
        EnsureExpressiveDrawer();
        DrawerModel m = new DrawerModel();
        bool isTrack = item.Kind == Metrolist.Plugins.PluginSearchItemKind.Track;
        bool isArtist = item.Kind == Metrolist.Plugins.PluginSearchItemKind.Artist;
        string imgKey = !string.IsNullOrEmpty(item.ThumbUrl)
            ? (item.ThumbUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? ("url:" + item.ThumbUrl) : item.ThumbUrl)
            : "";
        string sub = !string.IsNullOrEmpty(item.Subtitle) ? item.Subtitle : (item.Artist ?? "");
        if (isTrack && item.DurationSeconds > 0 && sub.IndexOf(':') < 0)
            sub = string.IsNullOrEmpty(sub) ? Util.Fmt(item.DurationSeconds) : (sub + " \u2022 " + Util.Fmt(item.DurationSeconds));
        m.Header = new DrawerHeader
        {
            Title = !string.IsNullOrEmpty(item.Title) ? item.Title : "Item",
            Subtitle = sub,
            ImgKey = imgKey,
            FallbackIcon = isArtist ? IK.Person : (isTrack ? IK.Note : IK.Disc)
        };

        if (isTrack)
        {
            m.PrimaryActions.Add(new DrawerPrimaryAction
            {
                Icon = IK.Play,
                Label = "Play",
                OnClick = delegate { ResolveAndPlayPluginTrack(item, delegate(Track t) { StartQueue(new List<Track> { t }, 0, false); }); }
            });
            m.PrimaryActions.Add(new DrawerPrimaryAction
            {
                Icon = IK.Queue,
                Label = "Queue",
                OnClick = delegate { ResolveAndPlayPluginTrack(item, delegate(Track t) { Enqueue(t); }); }
            });
            m.PrimaryActions.Add(new DrawerPrimaryAction
            {
                Icon = IK.PlaylistAdd,
                Label = "Save",
                OnClick = delegate { ResolveAndPlayPluginTrack(item, delegate(Track t) { OpenPlaylistChooser(t); }); }
            });
        }

        DrawerActionGroup grp = new DrawerActionGroup();
        if (!isTrack)
        {
            grp.Items.Add(new DrawerActionItem
            {
                Icon = isArtist ? IK.Person : IK.List,
                Title = isArtist ? "Open artist" : "View tracks",
                OnClick = delegate { ActivatePluginSearchItem(item, plugin); }
            });
        }
        if (!isTrack && !isArtist && !string.IsNullOrEmpty(item.SourceUrl))
        {
            string detected = PlaylistUrlImporter.DetectProvider(item.SourceUrl);
            if (!string.IsNullOrEmpty(detected))
            {
                grp.Items.Add(new DrawerActionItem
                {
                    Icon = IK.PlaylistAdd,
                    Title = "Import to library",
                    OnClick = delegate { OpenLinkPlaylistImport(detected); }
                });
            }
        }
        if (!string.IsNullOrEmpty(item.SourceUrl) && SecurityHelpers.IsSafeHttpsUrl(item.SourceUrl))
        {
            string capUrl = item.SourceUrl;
            grp.Items.Add(new DrawerActionItem
            {
                Icon = IK.Copy,
                Title = "Copy link",
                OnClick = delegate { try { Clipboard.SetText(capUrl); } catch { } }
            });
            if (SecurityHelpers.IsSafeHttpsUrl(capUrl))
            {
                grp.Items.Add(new DrawerActionItem
                {
                    Icon = IK.OpenInNew,
                    Title = "Open in browser",
                    OnClick = delegate { try { System.Diagnostics.Process.Start(capUrl); } catch { } }
                });
            }
        }
        if (grp.Items.Count > 0) m.Groups.Add(grp);
        expressiveDrawer.ShowDrawer(this, m);
    }

    void OpenSelectionDrawer(List<Track> selected, Playlist sourcePlaylist, bool isHistory)
    {
        if (selected == null || selected.Count == 0) return;
        EnsureExpressiveDrawer();
        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = selected.Count + " selected",
            Subtitle = "Batch actions",
            ImgKey = selected[0].Src,
            FallbackIcon = isHistory ? IK.Delete : IK.Queue
        };

        if (isHistory)
        {
            DrawerActionGroup gHist = new DrawerActionGroup();
            gHist.Items.Add(new DrawerActionItem
            {
                Icon = IK.Delete,
                Title = "Remove from history",
                Danger = true,
                OnClick = delegate
                {
                    foreach (Track t in selected)
                    {
                        history.Remove(t.Src);
                        for (int i = historyEntries.Count - 1; i >= 0; i--)
                            if (string.Equals(historyEntries[i].Src, t.Src, StringComparison.OrdinalIgnoreCase))
                                historyEntries.RemoveAt(i);
                    }
                    SaveHistoryFile();
                    list.ClearSelection();
                    RefreshList(true);
                }
            });
            m.Groups.Add(gHist);
            expressiveDrawer.ShowDrawer(this, m);
            return;
        }

        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Play,
            Label = "Play",
            OnClick = delegate { StartQueue(selected, 0, false); list.ClearSelection(); }
        });
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Shuffle,
            Label = "Shuffle",
            OnClick = delegate { StartQueue(selected, 0, true); list.ClearSelection(); }
        });
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.PlaylistAdd,
            Label = "Add to playlist",
            OnClick = delegate { OpenPlaylistChooser(selected); list.ClearSelection(); }
        });

        DrawerActionGroup gQ = new DrawerActionGroup();
        gQ.Items.Add(new DrawerActionItem
        {
            Icon = IK.List,
            Title = "Play next",
            OnClick = delegate { for (int i = selected.Count - 1; i >= 0; i--) PlayNext(selected[i]); list.ClearSelection(); }
        });
        gQ.Items.Add(new DrawerActionItem
        {
            Icon = IK.Queue,
            Title = "Add to queue",
            OnClick = delegate { foreach (Track t in selected) Enqueue(t); list.ClearSelection(); }
        });
        m.Groups.Add(gQ);

        DrawerActionGroup gLib = new DrawerActionGroup();
        gLib.Items.Add(new DrawerActionItem
        {
            Icon = IK.Heart,
            Title = "Like all",
            OnClick = delegate
            {
                foreach (Track t in selected) if (!IsLiked(t)) ToggleLike(t);
                list.ClearSelection();
            }
        });
        if (selected.Any(x => x.IsOnline && DlState(x) == 0))
        {
            gLib.Items.Add(new DrawerActionItem
            {
                Icon = IK.Download,
                Title = "Download selected",
                OnClick = delegate
                {
                    DownloadManualBatch(selected);
                    list.ClearSelection();
                }
            });
        }
        if (sourcePlaylist != null)
        {
            Playlist srcCap = sourcePlaylist;
            gLib.Items.Add(new DrawerActionItem
            {
                Icon = IK.Delete,
                Title = "Remove from playlist",
                Danger = true,
                OnClick = delegate
                {
                    foreach (Track t in selected)
                    {
                        srcCap.Paths.Remove(t.Src);
                        if (srcCap == playlists[0]) likedSet.Remove(t.Src);
                        SyncRemoveTrackFromRemotePlaylist(srcCap, t);
                    }
                    SavePlaylists();
                    list.ClearSelection();
                    RefreshList(true);
                    UpdateLikeButton();
                }
            });
        }
        m.Groups.Add(gLib);
        expressiveDrawer.ShowDrawer(this, m);
    }
}
