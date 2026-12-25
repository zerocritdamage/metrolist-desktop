using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

partial class AppWindow
{
    // ===============================================================
    //  Universal Material 3 Expressive Bottom-Sheet Drawers & Pickers
    //  (Triple-dot, 450ms Hold, and Right-click all use these drawers)
    // ===============================================================
    void OpenArtistSplitOrPicker(Track t, Action afterNavigate = null)
    {
        if (t == null || string.IsNullOrEmpty(t.Artist)) return;
        List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, t.IsOnline ? (t.ChannelId ?? "") : "");
        if (parts.Count == 1)
        {
            OpenArtistPage(parts[0].Key, parts[0].Value, null, t.IsOnline);
            if (afterNavigate != null) afterNavigate();
            return;
        }
        if (parts.Count > 1)
        {
            OpenArtistPickerDrawer(parts, t.IsOnline, afterNavigate);
            return;
        }
        OpenArtistPage(t.Artist, t.ChannelId ?? "", null, t.IsOnline);
        if (afterNavigate != null) afterNavigate();
    }

    void OpenArtistPickerDrawer(List<KeyValuePair<string, string>> parts, bool online, Action afterNavigate = null)
    {
        if (parts == null || parts.Count == 0) return;
        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = "Artists",
            Subtitle = parts.Count + " artists",
            FallbackIcon = IK.Person
        };
        DrawerActionGroup grp = new DrawerActionGroup();
        for (int i = 0; i < parts.Count; i++)
        {
            KeyValuePair<string, string> ap = parts[i];
            grp.Items.Add(new DrawerActionItem
            {
                Icon = IK.Person,
                Title = ap.Key,
                OnClick = delegate
                {
                    OpenArtistPage(ap.Key, ap.Value, null, online);
                    if (afterNavigate != null) afterNavigate();
                }
            });
        }
        m.Groups.Add(grp);
        EnsureExpressiveDrawer().ShowDrawer(this, m);
    }

    void OpenPlaylistChooser(Track t)
    {
        if (t == null) return;
        OpenPlaylistChooser(new List<Track> { t });
    }

    void OpenPlaylistChooser(List<Track> tracks)
    {
        if (tracks == null || tracks.Count == 0) return;
        EnsurePlaylistChooser().ShowChooser(this, tracks);
    }

    void OpenSongDetails(Track t)
    {
        if (t == null) return;
        StreamFormatInfo sInfo = (cur == t) ? curStreamInfo : null;
        string localPath = t.IsOnline ? PlayablePath(t) : t.Src;
        EnsureSongDetailsSheet().ShowDetails(this, t, sInfo, localPath);
    }

    void OpenSongEditor(Track t)
    {
        if (t == null) return;
        EnsureSongEditSheet().ShowEditor(this, t);
    }

    void OpenChoiceDrawer(string title, string[] opts, Color[] swatches, int sel, Action<int> chosen)
    {
        if (opts == null || opts.Length == 0) return;
        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = title ?? "Choose",
            Subtitle = (sel >= 0 && sel < opts.Length) ? opts[sel] : "",
            FallbackIcon = IK.Sparkle
        };
        DrawerActionGroup grp = new DrawerActionGroup();
        for (int i = 0; i < opts.Length; i++)
        {
            int idx = i;
            bool hasSw = swatches != null && idx < swatches.Length;
            grp.Items.Add(new DrawerActionItem
            {
                Icon = IK.None,
                Title = opts[idx],
                IsChecked = idx == sel,
                HasSwatch = hasSw,
                SwatchColor = hasSw ? swatches[idx] : Theme.Accent,
                OnClick = delegate
                {
                    for (int j = 0; j < grp.Items.Count; j++) grp.Items[j].IsChecked = (j == idx);
                    if (chosen != null) chosen(idx);
                }
            });
        }
        m.Groups.Add(grp);
        EnsureExpressiveDrawer().ShowDrawer(this, m);
    }

    void CopyTrackLink(Track t)
    {
        string url = Track.GetShareUrl(t);
        if (!string.IsNullOrEmpty(url))
        {
            try { Clipboard.SetText(url); } catch { }
        }
    }

    void OpenRowContext(int idx, Point pt)
    {
        if (idx < 0 || idx >= list.Rows.Count) return;
        Row r = list.Rows[idx];
        if (r.Banner) return;

        if (r.IsHeader)
        {
            Playlist pl = r.Tag as Playlist;
            OpenPlaylistDrawer(pl, idx, r.Head);
            return;
        }
        if (r.IsYTItem && r.Tag is Metrolist.Plugins.PluginSearchItem)
        {
            OpenPluginSearchItemDrawer((Metrolist.Plugins.PluginSearchItem)r.Tag, activePluginSearchProvider);
            return;
        }
        if (r.IsYTItem && r.YTItem != null)
        {
            OpenYTItemDrawer(r.YTItem);
            return;
        }
        if (r.T != null)
        {
            Playlist srcPl = r.Tag as Playlist;
            int queueIdx = (r.Tag is int && queueSidebar != null && queueSidebar.Visible) ? (int)r.Tag : -1;
            OpenTrackDrawer(r.T, srcPl, queueIdx, delegate { OnActivated(idx); });
        }
    }

    void OpenTrackDrawer(Track t, Playlist sourcePlaylist = null, int queueIndex = -1, Action onPlayOverride = null, bool isPlayerMenu = false)
    {
        if (t == null) return;
        EnsureExpressiveDrawer();
        DrawerModel m = BuildTrackDrawerModel(t, sourcePlaylist, queueIndex, onPlayOverride, isPlayerMenu);
        if (m == null) return;
        m.RefreshBuilder = delegate { return BuildTrackDrawerModel(t, sourcePlaylist, queueIndex, onPlayOverride, isPlayerMenu); };
        expressiveDrawer.ShowDrawer(this, m);
    }

    DrawerModel BuildTrackDrawerModel(Track t, Playlist sourcePlaylist, int queueIndex, Action onPlayOverride, bool isPlayerMenu)
    {
        if (t == null) return null;
        bool isGuest = ListenTogetherService.IsConnected && !ListenTogetherService.IsHost;
        bool liked = IsLiked(t);
        string dKey = !string.IsNullOrEmpty(t.VideoId) ? t.VideoId : (t.Src ?? "");
        bool disliked = !string.IsNullOrEmpty(dKey) && dislikedTracks.Contains(dKey);
        bool pinned = !string.IsNullOrEmpty(t.Src) && pinnedSpeedDial.Contains(t.Src);
        int dl = DlState(t);

        DrawerModel m = new DrawerModel();
        m.Header = new DrawerHeader
        {
            Title = t.Title ?? "Song",
            Subtitle = t.ArtistShown + (t.Dur > 0 ? (" \u2022 " + Util.Fmt(t.Dur)) : ""),
            ImgKey = t.Src,
            Artists = Track.SplitArtists(t.Artist, t.Artists, t.IsOnline ? (t.ChannelId ?? "") : ""),
            FallbackIcon = IK.Note,
            ShowLike = !isPlayerMenu,
            IsLiked = liked,
            OnLike = delegate { ToggleLike(t); },
            ShowPlay = false,
            OnPlay = onPlayOverride ?? delegate { StartQueue(new List<Track> { t }, 0, false); },
            OnArtistLinkClicked = delegate(string nm, string bid)
            {
                OpenArtistPage(nm, bid, null, t.IsOnline);
                if (isPlayerMenu) HidePlayer();
            }
        };

        if (isPlayerMenu)
        {
            m.ShowVolume = true;
            if (UsePhysicalEndpointVolume) SyncPhysicalVolumeFromEndpoint(true);
            m.Volume = CurrentVolume;
            m.Muted = IsMuted;
            m.OnVolumeChanged = delegate(int v) { SetVolumeLive(v, false); };
            m.OnVolumeCommitted = delegate(int v) { SetVolumeLive(v, true); };
            m.OnToggleMute = delegate { ToggleMute(); };
        }

        bool isVotingGuest = isGuest && ListenTogetherService.EffectiveSongVotingEnabled;

        // Primary 3-tile row (Radio | Add to playlist | Share)
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Radio,
            Label = "Start radio",
            Enabled = t.IsOnline && !isVotingGuest,
            OnClick = delegate { StartRadioForTrack(t); }
        });
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.PlaylistAdd,
            Label = "Add to playlist",
            Enabled = true,
            KeepOpen = true,
            OnClick = delegate { OpenPlaylistChooser(t); }
        });
        m.PrimaryActions.Add(new DrawerPrimaryAction
        {
            Icon = IK.Share,
            Label = "Share",
            Enabled = !string.IsNullOrEmpty(Track.GetShareUrl(t)),
            OnClick = delegate { CopyTrackLink(t); },
            OnAltClick = delegate { CopyTrackLink(t); }
        });

        // Group 1: Queue actions
        DrawerActionGroup gQueue = new DrawerActionGroup();
        if (isVotingGuest && t.IsOnline)
        {
            gQueue.Items.Add(new DrawerActionItem
            {
                Icon = IK.Queue,
                Title = "Suggest to host",
                Subtitle = "Suggest this song to Listen Together host",
                OnClick = delegate { ListenTogetherService.SuggestTrackToRoom(t); }
            });
        }
        else if (!isPlayerMenu)
        {
            if (queueIndex >= 0)
            {
                int qCap = queueIndex;
                gQueue.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Play,
                    Title = "Play now",
                    OnClick = delegate
                    {
                        if (IsListenTogetherGuest()) { PlayIndex(qCap); }
                        else { qIndex = qCap; PlayIndex(qIndex); }
                    }
                });
                gQueue.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Delete,
                    Title = "Remove from queue",
                    Danger = true,
                    OnClick = delegate { RemoveFromQueue(qCap); RefreshQueueSidebar(); }
                });
            }
            else
            {
                gQueue.Items.Add(new DrawerActionItem
                {
                    Icon = IK.List,
                    Title = "Play next",
                    Subtitle = "Play after current song",
                    OnClick = delegate { PlayNext(t); }
                });
                gQueue.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Queue,
                    Title = "Add to queue",
                    Subtitle = "Add to end of queue",
                    OnClick = delegate { Enqueue(t); }
                });
            }
        }
        if (gQueue.Items.Count > 0) m.Groups.Add(gQueue);

        // Group 2: Playlist Removal & Reorder (if inside user playlist)
        if (sourcePlaylist != null && view == ViewKind.Playlists)
        {
            Playlist srcCap = sourcePlaylist;
            int pIdx = srcCap.Paths.IndexOf(t.Src);
            DrawerActionGroup gRem = new DrawerActionGroup();
            if (pIdx > 0)
            {
                int upIdx = pIdx;
                gRem.Items.Add(new DrawerActionItem
                {
                    Icon = IK.ArrowUp,
                    Title = "Move up in playlist",
                    OnClick = delegate
                    {
                        if (upIdx > 0 && upIdx < srcCap.Paths.Count)
                        {
                            string tmp = srcCap.Paths[upIdx];
                            srcCap.Paths[upIdx] = srcCap.Paths[upIdx - 1];
                            srcCap.Paths[upIdx - 1] = tmp;
                            SavePlaylists();
                            RefreshList(true);
                        }
                    }
                });
            }
            if (pIdx >= 0 && pIdx < srcCap.Paths.Count - 1)
            {
                int dnIdx = pIdx;
                gRem.Items.Add(new DrawerActionItem
                {
                    Icon = IK.ArrowDown,
                    Title = "Move down in playlist",
                    OnClick = delegate
                    {
                        if (dnIdx >= 0 && dnIdx < srcCap.Paths.Count - 1)
                        {
                            string tmp = srcCap.Paths[dnIdx];
                            srcCap.Paths[dnIdx] = srcCap.Paths[dnIdx + 1];
                            srcCap.Paths[dnIdx + 1] = tmp;
                            SavePlaylists();
                            RefreshList(true);
                        }
                    }
                });
            }
            gRem.Items.Add(new DrawerActionItem
            {
                Icon = IK.Delete,
                Title = "Remove from this playlist",
                Danger = true,
                OnClick = delegate
                {
                    srcCap.Paths.Remove(t.Src);
                    if (srcCap == playlists[0]) likedSet.Remove(t.Src);
                    SavePlaylists();
                    SyncRemoveTrackFromRemotePlaylist(srcCap, t);
                    RefreshList(true);
                    UpdateLikeButton();
                }
            });
            m.Groups.Add(gRem);
        }

        // Group 3: Navigation (View Artist, View Album, Song Details)
        DrawerActionGroup gNav = new DrawerActionGroup();
        if (!string.IsNullOrEmpty(t.Artist))
        {
            gNav.Items.Add(new DrawerActionItem
            {
                Icon = IK.Person,
                Title = "View artist",
                Subtitle = t.ArtistShown,
                OnClick = delegate
                {
                    OpenArtistSplitOrPicker(t, isPlayerMenu ? (Action)delegate { HidePlayer(); } : null);
                }
            });
        }
        if (!string.IsNullOrEmpty(t.Album))
        {
            gNav.Items.Add(new DrawerActionItem
            {
                Icon = IK.Disc,
                Title = "View album",
                Subtitle = t.Album,
                OnClick = delegate
                {
                    OpenAlbumPage("", t.Album, t.ArtistShown, "", "");
                    if (isPlayerMenu) HidePlayer();
                }
            });
        }
        gNav.Items.Add(new DrawerActionItem
        {
            Icon = IK.Info,
            Title = "Song details",
            KeepOpen = true,
            OnClick = delegate { OpenSongDetails(t); }
        });
        if (gNav.Items.Count > 0) m.Groups.Add(gNav);

        // Group 4: Library & Moderation
        DrawerActionGroup gLib = new DrawerActionGroup();
        if (t.IsOnline)
        {
            if (dl == 2)
            {
                gLib.Items.Add(new DrawerActionItem
                {
                    Icon = IK.DownloadDone,
                    Title = "Downloaded",
                    Subtitle = GetDownloadedFormatSubtitle(t),
                    KeepOpen = true,
                    OnClick = delegate { DownloadManual(t, true); }
                });
                gLib.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Folder,
                    Title = "Show in Explorer",
                    OnClick = delegate
                    {
                        string dlPath;
                        if (dlMap.TryGetValue(t.VideoId, out dlPath)) ShowDownloadedFileInExplorer(dlPath);
                        else OpenDownloadsFolderInExplorer();
                    }
                });
            }
            else if (dl == 1)
            {
                gLib.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Close,
                    Title = "Cancel download",
                    Subtitle = GetDownloadStatusLabel(t),
                    KeepOpen = true,
                    OnClick = delegate { CancelDownload(t); }
                });
            }
            else
            {
                gLib.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Download,
                    Title = "Download",
                    KeepOpen = true,
                    OnClick = delegate { DownloadManual(t, false); }
                });
            }
        }
        gLib.Items.Add(new DrawerActionItem
        {
            Icon = pinned ? IK.Unpin : IK.Pin,
            Title = pinned ? "Unpin from Speed Dial" : "Pin to Speed Dial",
            OnClick = delegate { ToggleSpeedDialPin(t.Src); }
        });
        gLib.Items.Add(new DrawerActionItem
        {
            Icon = IK.Edit,
            Title = "Edit",
            KeepOpen = true,
            OnClick = delegate { OpenSongEditor(t); }
        });
        gLib.Items.Add(new DrawerActionItem
        {
            Icon = IK.ThumbDown,
            Title = disliked ? "Remove dislike" : "Dislike song",
            OnClick = delegate
            {
                if (string.IsNullOrEmpty(dKey)) return;
                if (!dislikedTracks.Remove(dKey))
                {
                    dislikedTracks.Add(dKey);
                    SaveSettings();
                    if (cur == t && queue.Count > 1) Advance(false);
                }
                else
                {
                    SaveSettings();
                }
                SyncPlayerViewState();
            }
        });
        if (!string.IsNullOrEmpty(t.Artist))
        {
            bool blk = blockedArtists.Contains(t.Artist);
            gLib.Items.Add(new DrawerActionItem
            {
                Icon = IK.Block,
                Title = blk ? "Unblock artist" : "Block artist",
                Subtitle = t.ArtistShown,
                Danger = !blk,
                OnClick = delegate
                {
                    if (!blockedArtists.Remove(t.Artist))
                    {
                        blockedArtists.Add(t.Artist);
                        SaveSettings();
                        if (cur == t && queue.Count > 1) Advance(false);
                    }
                    else
                    {
                        SaveSettings();
                    }
                    SyncPlayerViewState();
                    RefreshList(true);
                }
            });
        }
        if (t.IsOnline && !string.IsNullOrEmpty(t.VideoId))
        {
            gLib.Items.Add(new DrawerActionItem
            {
                Icon = IK.Globe,
                Title = "Open on YouTube Music",
                OnClick = delegate { try { if (SecurityHelpers.IsSafeVideoId(t.VideoId)) Process.Start("https://music.youtube.com/watch?v=" + t.VideoId); } catch { } }
            });
        }
        else if (!string.IsNullOrEmpty(t.Src))
        {
            gLib.Items.Add(new DrawerActionItem
            {
                Icon = IK.Folder,
                Title = "Show in Explorer",
                OnClick = delegate { try { if (System.IO.File.Exists(t.Src)) Process.Start("explorer.exe", "/select,\"" + t.Src.Replace("\"", "") + "\""); } catch { } }
            });
        }
        if (gLib.Items.Count > 0) m.Groups.Add(gLib);

        // Group 5: Audio, Timer & Integrations (in Player More or Queue Drawer)
        if (isPlayerMenu)
        {
            DrawerActionGroup gAudio = new DrawerActionGroup();
            bool bpOn = MpvPlayer.BitPerfectMode;
            gAudio.Items.Add(new DrawerActionItem
            {
                Icon = IK.Volume,
                Title = bpOn ? "Bit-Perfect mode (On)" : "Bit-Perfect mode",
                Subtitle = bpOn ? "WASAPI Exclusive active \u2014 tap to switch back to Shared" : "Bypass Windows mixer & DSP for direct DAC output",
                IsChecked = bpOn,
                OnClick = delegate
                {
                    MpvPlayer.BitPerfectMode = !MpvPlayer.BitPerfectMode;
                    if (MpvPlayer.BitPerfectMode && equalizerSheet != null && equalizerSheet.Visible)
                        equalizerSheet.CloseOverlay();
                    if (mpvEngine != null) mpvEngine.ApplyAudioOutput();
                    SyncPhysicalVolumeFromEndpoint(true);
                    SyncPlayerViewState();
                    SaveSettings();
                    if (undoSnackbar != null)
                        undoSnackbar.ShowMessage(MpvPlayer.BitPerfectMode ? "Bit-Perfect mode enabled (WASAPI Exclusive)" : "Bit-Perfect mode disabled (Shared)", null, 2400);
                    if (playerView != null && playerView.Visible) playerView.Invalidate();
                }
            });
            gAudio.Items.Add(new DrawerActionItem
            {
                Icon = IK.ListenTogether,
                Title = "Listen Together",
                Subtitle = ListenTogetherService.IsConnected ? "Connected to room" : "Listen in sync with friends",
                OnClick = delegate { backView = view; SetView(ViewKind.ListenTogether); HidePlayer(); }
            });
            gAudio.Items.Add(new DrawerActionItem
            {
                Icon = IK.Equalizer,
                Title = "Equalizer",
                Subtitle = bpOn ? "Disabled while Bit-Perfect mode is on" : (MpvPlayer.EqEnabled ? ("Preset: " + MpvPlayer.EqPresetName) : "Adjust audio equalizer"),
                Enabled = !bpOn,
                KeepOpen = true,
                OnClick = delegate { OpenEqualizerDialog(); }
            });
            gAudio.Items.Add(new DrawerActionItem
            {
                Icon = IK.Speed,
                Title = "Tempo and pitch",
                Subtitle = bpOn
                    ? "Disabled while Bit-Perfect mode is on"
                    : (string.Format("{0:0.00}x speed, {1:+0.0;-0.0;0} st", MpvPlayer.PlaybackSpeed, MpvPlayer.PitchSemitones)
                        + (MpvPlayer.KaraokeEnabled ? string.Format(", Karaoke {0}%", (int)Math.Round(MpvPlayer.KaraokeLevel * 100.0)) : "")),
                Enabled = !bpOn,
                KeepOpen = true,
                OnClick = delegate { OpenTempoPitchDialog(); }
            });
            gAudio.Items.Add(new DrawerActionItem
            {
                Icon = IK.Mic,
                Title = (!bpOn && MpvPlayer.KaraokeEnabled) ? "Karaoke mode (On)" : "Karaoke mode",
                Subtitle = bpOn
                    ? "Disabled while Bit-Perfect mode is on"
                    : (MpvPlayer.KaraokeEnabled
                        ? string.Format("Vocal reducer at {0}% \u2014 tap to turn off", (int)Math.Round(MpvPlayer.KaraokeLevel * 100.0))
                        : "Dampen center vocals for sing-along"),
                Enabled = !bpOn,
                OnClick = delegate
                {
                    if (MpvPlayer.BitPerfectMode) return;
                    MpvPlayer.KaraokeEnabled = !MpvPlayer.KaraokeEnabled;
                    if (MpvPlayer.KaraokeEnabled && MpvPlayer.KaraokeLevel <= 0.005) MpvPlayer.KaraokeLevel = 0.85;
                    if (mpvEngine != null) mpvEngine.RefreshDsp();
                    SaveSettings();
                    if (playerView != null && playerView.Visible) playerView.Invalidate();
                }
            });
            if (!isGuest)
            {
                bool activeTimer = sleepStopAtTrackEnd || sleepTimerUntil > DateTime.Now;
                gAudio.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Bedtime,
                    Title = activeTimer ? ("Sleep timer (" + (playerView != null ? playerView.SleepTimerLabel : "Active") + ")") : "Sleep timer",
                    Subtitle = activeTimer ? "Tap to edit or cancel timer" : "Stop playback after set time",
                    OnClick = delegate { OpenSleepTimerDialog(); }
                });
            }
            m.Groups.Add(gAudio);
        }

        if (t.Dur >= 600 || EpisodeProgressService.GetFraction(t.Src, t.Dur) >= 0f)
        {
            float frac = EpisodeProgressService.GetFraction(t.Src, t.Dur);
            bool completed = frac >= 1f;
            Track epTrack = t;
            DrawerActionGroup gEp = new DrawerActionGroup();
            gEp.Items.Add(new DrawerActionItem
            {
                Icon = IK.Check,
                Title = completed ? "Mark as unplayed" : "Mark as played",
                OnClick = delegate
                {
                    EpisodeProgressService.SetCompleted(epTrack.Src, !completed, epTrack.Dur);
                    RefreshList(true);
                }
            });
            if (frac >= 0f)
            {
                gEp.Items.Add(new DrawerActionItem
                {
                    Icon = IK.Replay,
                    Title = "Reset episode progress",
                    OnClick = delegate
                    {
                        EpisodeProgressService.Reset(epTrack.Src);
                        RefreshList(true);
                    }
                });
            }
            m.Groups.Add(gEp);
        }

        if (view == ViewKind.Home && !isPlayerMenu && !string.IsNullOrEmpty(t.Src))
        {
            DrawerActionGroup gHomeHide = new DrawerActionGroup();
            gHomeHide.Items.Add(new DrawerActionItem
            {
                Icon = IK.Close,
                Title = "Hide from Home",
                OnClick = delegate { HideHomeItem(t.Src, t.Title); }
            });
            m.Groups.Add(gHomeHide);
        }

        return m;
    }
}
