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
    //  UI state helpers
    // ===============================================================
    bool IsLoadingNow()
    {
        return cur != null && expectPlaying && (waitingForCache || !sawPlaying) && !(mpvEngine != null && mpvEngine.OldStillPlaying);
    }

    void SyncPlayerViewState()
    {
        if (playerView == null) return;
        playerView.IsPlaying = expectPlaying;
        playerView.IsLiked = cur != null && IsLiked(cur);
        playerView.IsPinnedSpeedDial = cur != null && pinnedSpeedDial.Contains(cur.Src);
        playerView.DlState = cur != null ? DlState(cur) : -1;
        playerView.VideoId = cur != null ? (cur.VideoId ?? "") : "";
        playerView.ChannelId = cur != null ? (cur.ChannelId ?? "") : "";
        playerView.Artists = cur != null ? cur.Artists : null;
        playerView.DurationSec = cur != null ? cur.Dur : 0;
        playerView.ShuffleOn = shuffle;
        playerView.RepeatMode = repeat;
        playerView.Progress = seek != null ? seek.Value : 0.0;
        playerView.TimeCur = timeCur ?? "0:00";
        playerView.TimeTot = timeTot ?? "0:00";
        playerView.VolumePct = volume;
        playerView.Muted = muted;
        if (playerView.Visible) playerView.Invalidate();
        SyncDynamicIsland();
    }

    void SyncDynamicIsland()
    {
        if (island == null || island.IsDisposed) return;
        island.TrackTitle = cur != null ? (cur.Title ?? "") : "";
        island.TrackArtist = cur != null ? (cur.ArtistShown ?? "") : "";
        island.AlbumArt = cur != null ? barBmp : null;
        island.AccentColor = targetAccent;
        island.IsPlaying = expectPlaying && cur != null;
        island.IsLiked = cur != null && IsLiked(cur);
        island.RepeatMode = repeat;
        island.ShowLyrics = dynamicIslandLyrics;
        island.MouseLocked = dynamicIslandMouseLock;
        if (trayIslandLock != null) trayIslandLock.Text = dynamicIslandMouseLock ? "Unlock Dynamic Island Mouse" : "Lock Dynamic Island Mouse";
        island.VolumePct = volume;
        island.Muted = muted;
        island.Progress = seek != null ? seek.Value : 0.0;
        island.TimeCur = timeCur ?? "0:00";
        island.TimeTot = timeTot ?? "0:00";
        if (cur == null)
        {
            island.LyricsLines = null;
            island.LyricsSynced = false;
            island.LyricsStatus = "";
        }
        else if (curLyrics != null && lyricsFor == cur)
        {
            island.LyricsLines = curLyrics.Lines;
            island.LyricsSynced = curLyrics.Synced;
            island.LyricsStatus = curLyrics.Status;
        }
        else
        {
            island.LyricsLines = null;
            island.LyricsSynced = false;
            island.LyricsStatus = "Looking for lyrics...";
        }

        bool minimized = (WindowState == FormWindowState.Minimized || !Visible) && !exiting;
        if (!minimized) islandDismissed = false;
        bool shouldShow = dynamicIslandEnabled && minimized && !islandDismissed;
        island.SetDesiredVisible(shouldShow, this);
    }

    void UpdatePlayButton()
    {
        if (trayPlay != null) trayPlay.Text = expectPlaying ? "Pause" : "Play";
        if (seek != null) seek.UpdateWaveState(expectPlaying);
        if (bar != null) bar.Invalidate(new Rectangle(8, 6, 54, 54));
        SyncPlayerViewState();
    }

    void RefreshPlayingFlag()
    {
        list.Playing = expectPlaying;
        if (queueList != null) { queueList.Playing = expectPlaying; queueList.Current = cur; queueList.Invalidate(); }
        if (seek != null) seek.UpdateWaveState(expectPlaying);
        SyncPlayerViewState();
        list.Invalidate();
    }

    void UpdateModeButtons()
    {
        SyncPlayerViewState();
    }

    void UpdateLikeButton()
    {
        if (bar != null) bar.Invalidate();
        SyncPlayerViewState();
        list.Invalidate();
    }

    void SetLyricsStatus()
    {
        playerView.SetLyrics(null, false, "Play a song to see its lyrics.");
    }

    void OnTrackChanged()
    {
        barBmp = null;
        barArtAmt = 0f;
        targetAccent = Theme.DefaultAccent;
        playerView.Art = null;
        playerView.Tint = Color.FromArgb(40, 40, 40);
        playerView.Title = cur.Title;
        playerView.Artist = cur.ArtistShown;
        playerView.Artists = cur.Artists;
        playerView.Album = cur.Album ?? "";
        list.Current = cur;
        list.Playing = expectPlaying;
        if (queueList != null) { queueList.Playing = expectPlaying; queueList.Current = cur; queueList.Invalidate(); }
        UpdatePlayButton();
        UpdateLikeButton();

        string tip = cur.Title + " - " + cur.ArtistShown;
        tray.Text = tip.Length > 62 ? tip.Substring(0, 62) : tip;
        Text = cur.Title + " - Metrolist";

        IntegrationsService.UpdateDiscordPresence(cur, expectPlaying, 0);
        if (ListenTogetherService.IsConnected && ListenTogetherService.IsHost)
            ListenTogetherService.BroadcastPlayback("track_change", cur, 0, expectPlaying);

        Track req = cur;
        ArtLoader.LoadLarge(req.Src, delegate(LargeArt la)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (cur != req) return;
                    if (la == null || la.Bmp == null) return;
                    barBmp = la.Bmp;
                    Anim.Run("barart", 0f, 1f, 340, Anim.Out, delegate(float v) { barArtAmt = v; bar.Invalidate(); }, null);
                    playerView.Art = la.Bmp;
                    playerView.Tint = la.Tint;
                    if (Theme.DynamicTheme)
                        targetAccent = Theme.ExtractDominantColor(la.Bmp);
                    else
                        targetAccent = Theme.DefaultAccent;
                    if (island != null && !island.IsDisposed)
                    {
                        island.AlbumArt = la.Bmp;
                        island.AccentColor = targetAccent;
                    }
                    bar.Invalidate();
                    playerView.ForceBgRefresh();
                }));
            }
            catch { }
        });

        if (playerView.Visible || (island != null && island.Visible && dynamicIslandLyrics)) LoadLyricsIfNeeded();
        else { lyricsFor = null; curLyrics = null; SetLyricsStatus(); playerView.SetLyrics(null, false, "Looking for lyrics\u2026"); SyncDynamicIsland(); }

        RefreshQueueSidebar();
        Taste.RecordStart(cur);
        UpdateRecommendationsForPlayingTrack(cur);
        bar.Invalidate();
        list.Invalidate();
    }

    void LoadLyricsIfNeeded()
    {
        if (cur == null || lyricsFor == cur) return;
        lyricsFor = cur;
        curLyrics = null;
        Track req = cur;
        playerView.SetLyrics(null, false, "Looking for lyrics\u2026");
        SyncDynamicIsland();
        LyricsService.Load(req, lyricsOnline, delegate(LyricsResult r)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (cur != req) return;
                    curLyrics = r;
                    romStarted = false;
                    playerView.SetLyrics(r.Lines, r.Synced, r.Status);
                    SyncDynamicIsland();
                    if (Romanizer.NeedsRomanization(r.Lines)) StartRomanize();
                    if (IntegrationsService.TranslateLyricsEnabled) StartTranslateLyrics();
                }));
            }
            catch { }
        });
    }

    void StartTranslateLyrics()
    {
        if (curLyrics == null || curLyrics.Lines == null || curLyrics.Lines.Count == 0 || cur == null) return;
        Track req = cur;
        LyricsResult lr = curLyrics;
        IntegrationsService.TranslateLyricsAsync(lr.Lines, IntegrationsService.TranslateTargetLang, delegate
        {
            try { BeginInvoke(new Action(delegate { if (cur == req && playerView != null) playerView.RomUpdated(); })); } catch { }
        });
    }

    void StartRomanize()
    {
        if (romStarted || curLyrics == null || cur == null) return;
        romStarted = true;
        Track req = cur;
        LyricsResult lr = curLyrics;
        Romanizer.Apply(req, lr.Lines, delegate
        {
            try { BeginInvoke(new Action(delegate { if (cur == req) playerView.RomUpdated(); })); } catch { }
        });
    }

    void TogglePlayer()
    {
        if (playerWanted) HidePlayer(); else ShowPlayer();
    }

    bool playerAnimating;

    void ShowPlayer()
    {
        if (cur == null || playerWanted) return;
        if (accountDialog != null && accountDialog.Visible) accountDialog.CloseOverlay();
        playerWanted = true;
        playerAnimating = true;
        int ch = ClientSize.Height;
        int pw = ClientSize.Width;
        SyncPlayerViewState();
        if (bar != null) bar.Visible = false;
        foreach (MetrolistRailItem r in new MetrolistRailItem[] { railHome, railSearch, railLibrary })
            if (r != null) r.Visible = false;
        playerView.SetBounds(0, ch, pw, ch);
        playerView.Visible = true;
        playerView.BringToFront();
        if (queueOpen && queueSidebar != null) queueSidebar.BringToFront();
        LoadLyricsIfNeeded();
        Anim.Run("player", ch, 0f, 300, Anim.OutQuart, delegate(float v) { playerView.Top = (int)Math.Round(v); }, delegate { playerAnimating = false; });
    }

    void HidePlayer()
    {
        if (!playerWanted) return;
        if (playerView != null && playerView.HasActiveOverlay) playerView.CloseOverlay();
        playerWanted = false;
        playerAnimating = true;
        int ch = ClientSize.Height;
        Anim.Run("player", playerView.Top, ch, 240, Anim.InOut, delegate(float v) { playerView.Top = (int)Math.Round(v); },
                 delegate
                 {
                     playerAnimating = false;
                     if (!playerWanted)
                     {
                         playerView.Visible = false;
                         LayoutAll();
                     }
                 });
    }
}
