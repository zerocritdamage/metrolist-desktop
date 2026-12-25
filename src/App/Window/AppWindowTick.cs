using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    internal void FlushThumbLoadedUi()
    {
        thumbDirtyPending = false;
        lastThumbPaintTick = Environment.TickCount;
        if (list != null) { list.NotifyArtLoaded(); list.Invalidate(); }
        if (bar != null)
        {
            bar.InvalidateBackdrop();
            if (bar.Visible) bar.Invalidate();
        }
        if (btnTopAccount != null) btnTopAccount.Invalidate();
        if (accountDialog != null && accountDialog.Visible) accountDialog.Invalidate();
        if (listenTogetherView != null && listenTogetherView.Visible) listenTogetherView.Invalidate();
        if (undoSnackbar != null && undoSnackbar.Visible) undoSnackbar.Invalidate();
        if (addSongSheet != null && addSongSheet.Visible) addSongSheet.Invalidate();
        if (trayMenu != null && !trayMenu.IsDisposed && trayMenu.Visible) SyncTrayMenuState();
        if (AboutArtistDialog.IsOpen) AboutArtistDialog.NotifyArtLoaded();
    }

    bool IsPlayerOccludedByOverlay()
    {
        if (queueOpen && !queueAnimating) return true;
        for (int i = 0; i < Controls.Count; i++)
        {
            Control c = Controls[i];
            if (c != null && c.Visible && c != playerView && (c is SheetOverlayBase || c is IOverlayComponent))
                return true;
        }
        return false;
    }

    int lastIdleTrimTick = Environment.TickCount;
    int lastJpIdleCheckTick = Environment.TickCount;
    int lastThemeGlideTick = 0;
    int lastRpcRetryTick = Environment.TickCount;
    float cookieRepaintAccum = 0f;
    float listCookieRepaintAccum = 0f;

    bool OnCookieAnimFrame(float dt)
    {
        if (ArtLoader.DisableImages) return false;
        if (IsDisposed || !IsHandleCreated || !Visible || WindowState == FormWindowState.Minimized)
            return false;

        bool miniCookieVisible = bar != null && bar.Visible && !playerWanted && !playerAnimating;
        bool listCookieVisible = !playerWanted && list != null && list.Visible && !list.IsScrolling;
        bool queueCookieVisible = queueSidebar != null && queueSidebar.Visible;
        bool anyCookieVisible = miniCookieVisible || listCookieVisible || queueCookieVisible;
        bool miniSpinnerActive = cur != null && IsLoadingNow() && miniCookieVisible;

        bool listSpinnerActive = listCookieVisible && list != null && list.LoadingCurrent;

        if (!anyCookieVisible && !miniSpinnerActive && !listSpinnerActive)
        {
            if (!Theme.UiEnhancements && Math.Abs(artCookieAngle) > 0.001f)
            {
                artCookieAngle = 0f;
                artCookieSettleTarget = -1f;
                wasCookiePlaying = false;
            }
            return false;
        }

        bool playingCookie = expectPlaying && cur != null && Theme.UiEnhancements;
        bool activeAnim = false;
        bool settling = false;

        if (playingCookie)
        {
            wasCookiePlaying = true;
            artCookieSettleTarget = -1f;
            artCookieAngle = (artCookieAngle + dt * 18f) % 360f;
            activeAnim = true;
        }
        else if (wasCookiePlaying && Theme.UiEnhancements)
        {
            if (artCookieSettleTarget < 0f)
                artCookieSettleTarget = (float)(Math.Ceiling(artCookieAngle / 40.0) * 40.0);
            float diff = artCookieSettleTarget - artCookieAngle;
            if (Math.Abs(diff) <= 0.08f)
            {
                artCookieAngle = artCookieSettleTarget % 360f;
                artCookieSettleTarget = -1f;
                wasCookiePlaying = false;
            }
            else
            {
                float k = 1f - (float)Math.Exp(-dt * 12f);
                artCookieAngle += diff * k;
                Anim.RequestHighRate();
                activeAnim = true;
                settling = true;
            }
        }
        else if (!Theme.UiEnhancements && Math.Abs(artCookieAngle) > 0.001f)
        {
            artCookieAngle = 0f;
            artCookieSettleTarget = -1f;
            wasCookiePlaying = false;
            if (miniCookieVisible && bar != null) bar.InvalidateCookie();
            if (queueCookieVisible) queueSidebar.InvalidateCurrentCookie();
            if (listCookieVisible) list.InvalidateCurrentCookie();
            return miniSpinnerActive;
        }

        if (list != null) list.ArtCookieAngle = artCookieAngle;
        if (queueSidebar != null) queueSidebar.ArtCookieAngle = artCookieAngle;

        cookieRepaintAccum += dt;
        listCookieRepaintAccum += dt;
        if (!Anim.EcoMode && (activeAnim || miniSpinnerActive || listSpinnerActive))
            Anim.RequestHighRate();
        float repaintStep = Anim.EcoMode ? 0.04f : 0.016f;
        float listRepaintStep = Anim.EcoMode ? 0.04f : 0.016f;
        if ((settling || cookieRepaintAccum >= repaintStep) && (activeAnim || miniSpinnerActive || wasCookiePlaying))
        {
            cookieRepaintAccum = 0f;
            if (miniCookieVisible && bar != null) bar.InvalidateCookie();
        }
        if ((settling || listCookieRepaintAccum >= listRepaintStep) && (activeAnim || wasCookiePlaying || listSpinnerActive))
        {
            listCookieRepaintAccum = 0f;
            if (queueCookieVisible) queueSidebar.InvalidateCurrentCookie();
            if (listCookieVisible) list.InvalidateCurrentCookie();
        }

        return playingCookie || artCookieSettleTarget >= 0f || miniSpinnerActive || listSpinnerActive;
    }
    // ===============================================================
    //  UI tick
    // ===============================================================
    void OnUiTick(object sender, EventArgs e)
    {
        if (jobs.Count > 0) TickDownloadQueue();
        double pos = 0;
        if (EngOk && cur != null && awaitingStreamResolve)
        {
            if (HasPendingSeekForCurrent())
            {
                double pSec = pendingSessionRestorePosSec;
                playbackProgress = cur.Dur > 0 ? Math.Max(0.0, Math.Min(1.0, pSec / cur.Dur)) : 0.0;
                timeCur = Util.Fmt((int)Math.Round(pSec));
            }
            else
            {
                playbackProgress = 0;
                timeCur = "0:00";
            }
            string totPending = Util.Fmt(cur.Dur);
            if (totPending != timeTot) timeTot = totPending;
        }
        else if (EngOk && cur != null)
        {
            int st = 0;
            bool ok = true;
            try
            {
                st = mpvEngine.playState;
                pos = mpvEngine.Position;
            }
            catch { ok = false; }

            if (ok)
            {
                if (st == 3)
                {
                    bool justStarted = !sawPlaying;
                    sawPlaying = true;
                    failCount = 0;
                    if (justStarted) SyncDiscordPresence();
                    if (pendingRemoteSyncVideoId != null && cur != null && cur.VideoId == pendingRemoteSyncVideoId)
                    {
                        double target = pendingRemoteSeekSec + (pendingRemotePlay ? Math.Max(0.0, (DateTime.UtcNow - pendingRemoteSyncAtUtc).TotalSeconds) : 0.0);
                        int maxDur = DurationNow();
                        if (maxDur > 2 && target > maxDur - 1) target = Math.Max(0.0, maxDur - 1.0);
                        bool wantPlay = pendingRemotePlay;
                        pendingRemoteSyncVideoId = null;
                        applyingRemoteListenTogether = true;
                        try
                        {
                            if (target > 0.5) SeekTo(target);
                            if (!wantPlay && expectPlaying) TogglePlay();
                        }
                        finally
                        {
                            applyingRemoteListenTogether = false;
                        }
                    }
                    ApplyPendingSessionRestoreSeekIfNeeded();
                    if (cacheAfterPlay != null) { Track ct = cacheAfterPlay; cacheAfterPlay = null; EnsureCached(ct, false, false); }
                }
                if (expectPlaying)
                {
                    if (sawPlaying && (st == 8 || st == 1)) { HandleEnded(); return; }
                    if (CheckStartFailure(st)) return;
                }
                try
                {
                    int d = (int)Math.Round(mpvEngine.Duration);
                    if (d > 0 && st == 3 && (cur.Dur <= 0 || (sawPlaying && Math.Abs(d - cur.Dur) >= 2 && d >= pos - 2)))
                    {
                        bool hadNoDur = cur.Dur <= 0;
                        cur.Dur = d;
                        timeTot = Util.Fmt(d);
                        if (playerView != null) playerView.DurationSec = d;
                        if (hadNoDur) SyncDiscordPresence();
                        if (hadNoDur && lyricsLoadedWithoutDur && lyricsFor == cur && (curLyrics == null || !curLyrics.Synced))
                        {
                            lyricsFor = null;
                            LoadLyricsIfNeeded();
                        }
                    }
                }
                catch { }
                int dur = cur.Dur;
                if (expectPlaying && mediaControls != null && mediaControls.IsSmtcActive)
                    mediaControls.UpdateTimeline(pos, dur, false);
                bool holdPendingSeek = HasPendingSeekForCurrent() && (!sawPlaying || (st != 2 && st != 3));
                if (holdPendingSeek)
                    pos = pendingSessionRestorePosSec;
                bool recentCommitHold = lastSeekCommitTick != 0 && unchecked(Environment.TickCount - lastSeekCommitTick) < 700;
                if (recentCommitHold && Math.Abs(pos - lastSeekCommitSec) <= 1.5)
                {
                    lastSeekCommitTick = 0;
                    recentCommitHold = false;
                }
                else if (!recentCommitHold && lastSeekCommitTick != 0)
                {
                    lastSeekCommitTick = 0;
                }
                bool userSeekingNow = holdPendingSeek || recentCommitHold || (playerView != null && (playerView.IsDraggingSeek || playerView.RecentSeekHold));
                bool skipBarPaint = list != null && list.IsScrolling;
                if (!userSeekingNow)
                {
                    double v = dur > 0 ? Math.Min(1.0, pos / dur) : 0;
                    if (Math.Abs(v - playbackProgress) > 0.0004)
                    {
                        playbackProgress = v;
                    }
                    string a = Util.Fmt((int)pos);
                    if (a != timeCur) timeCur = a;
                }
                string b = Util.Fmt(dur);
                if (b != timeTot) timeTot = b;
            }
        }
        bool scrollingNow = list != null && list.IsScrolling;
        if (thumbDirtyPending && !scrollingNow)
            FlushThumbLoadedUi();
        if ((!playerWanted || (queueSidebar != null && queueSidebar.Visible)) &&
            ((expectPlaying && cur != null && Theme.UiEnhancements) || (cur != null && IsLoadingNow())))
            Anim.Wake();
        if (expectPlaying && pos > listenSec) listenSec = pos;
        if (!scrollingNow && (KuromojiTokenizer.IsLoaded || JpRomaji.IsLoaded) && Environment.TickCount - lastJpIdleCheckTick >= 15000)
        {
            lastJpIdleCheckTick = Environment.TickCount;
            bool unloadedJpFast = KuromojiTokenizer.UnloadIfIdle(TimeSpan.FromSeconds(15));
            unloadedJpFast |= JpRomaji.UnloadIfIdle(TimeSpan.FromSeconds(15));
            if (unloadedJpFast) TrimWorkingSet(true);
        }
        if (!scrollingNow && Environment.TickCount - lastIdleTrimTick >= 30000)
        {
            lastIdleTrimTick = Environment.TickCount;
            ArtLoader.TrimCaches(view != ViewKind.Artist);
            if (!(playerView != null && playerView.Visible))
                Gfx.TrimArtistPolyCache();
            TrimTrimmableComponents(false);
            Direct2DEngine.TrimScratch();
            bool unloadedJp = KuromojiTokenizer.UnloadIfIdle(TimeSpan.FromSeconds(15));
            unloadedJp |= JpRomaji.UnloadIfIdle(TimeSpan.FromSeconds(15));
            ArtLoader.DrainDisposeQueue();
            TrimWorkingSet(unloadedJp);
        }
        bool playerOccluded = playerView.Visible && IsPlayerOccludedByOverlay();
        bool wasOccluded = playerView.Occluded;
        playerView.Occluded = playerOccluded;
        if (wasOccluded && !playerOccluded && playerView.Visible)
        {
            Anim.Wake();
            playerView.Invalidate();
        }
        if (UsePhysicalEndpointVolume) SyncPhysicalVolumeFromEndpoint(false);
        bool holdSeekUi = lastSeekCommitTick != 0 && unchecked(Environment.TickCount - lastSeekCommitTick) < 700;
        if (playerView.Visible && !playerOccluded)
        {
            if (!holdSeekUi && !playerView.IsDraggingSeek && !playerView.RecentSeekHold)
            {
                playerView.Progress = playbackProgress;
                playerView.TimeCur = timeCur ?? "0:00";
            }
            if (cur != null && cur.Dur > 0) playerView.DurationSec = cur.Dur;
            playerView.TimeTot = timeTot ?? "0:00";
            playerView.VolumePct = CurrentVolume;
            playerView.Tick(pos);
        }
        if (island != null && island.Visible)
        {
            island.SyncProgress(playbackProgress);
            island.SyncPosition(pos);
            island.TimeCur = timeCur ?? "0:00";
            island.TimeTot = timeTot ?? "0:00";
            island.IsPlaying = expectPlaying && cur != null;
            island.VolumePct = CurrentVolume;
            island.Muted = IsMuted;
            island.RepeatMode = repeat;
            island.AccentColor = Theme.Accent;
            if (playerView != null)
            {
                island.ShowRomanization = playerView.ShowRomanization;
                island.LyricsOffsetMs = playerView.LyricsOffsetMs;
            }
        }

        // Sleep Timer check
        if (sleepTimerUntil > DateTime.MinValue)
        {
            double remSec = (sleepTimerUntil - DateTime.Now).TotalSeconds;
            if (remSec <= 0)
            {
                sleepTimerUntil = DateTime.MinValue;
                if (sleepFadeActive && EngOk)
                {
                    try { mpvEngine.Volume = volume; } catch { }
                }
                sleepFadeActive = false;
                if (sleepStopWhenTimerEnds)
                {
                    sleepStopAtTrackEnd = true;
                    sleepStopWhenTimerEnds = false;
                }
                else
                {
                    sleepStopWhenTimerEnds = false;
                    if (expectPlaying) TogglePlay();
                }
                UpdateSleepTimerLabel();
            }
            else
            {
                if (sleepFadeOut && remSec <= 60.0 && EngOk && expectPlaying)
                {
                    sleepFadeActive = true;
                    int faded = Math.Max(2, (int)Math.Round(volume * (remSec / 60.0)));
                    try { mpvEngine.Volume = faded; } catch { }
                }
                if (DateTime.Now.Second % 5 == 0)
                {
                    UpdateSleepTimerLabel();
                }
            }
        }

        // Whole-app Material 3 palette color glide (paced to ~13 Hz / 10 Hz Eco to avoid 30 Hz tile churn)
        if (Theme.IsGliding)
        {
            int glideMinMs = Anim.EcoMode ? 100 : 75;
            int glideNow = Environment.TickCount;
            if (lastThemeGlideTick == 0 || unchecked(glideNow - lastThemeGlideTick) >= glideMinMs)
            {
                lastThemeGlideTick = glideNow;
                if (Theme.StepGlide(0.45))
                    ApplyThemeColorsToControls(Theme.IsGliding);
            }
        }
        else
        {
            lastThemeGlideTick = 0;
        }
        bool windowHidden = !Visible || WindowState == FormWindowState.Minimized;
        if (!windowHidden) UpdateStatusText(false);
        bool loading = IsLoadingNow();
        if (loading != lastLoading)
        {
            lastLoading = loading;
            list.LoadingCurrent = loading;
            if (!windowHidden) bar.Invalidate();
        }
        if (sawPlaying && expectPlaying && prefetchGen != playGen && pos > 3.0) PrefetchNext();
        if (IntegrationsService.NeedsDiscordReconnect && unchecked(Environment.TickCount - lastRpcRetryTick) >= 10000)
        {
            lastRpcRetryTick = Environment.TickCount;
            SyncDiscordPresence();
        }
        if (!windowHidden)
        {
            if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
                cornerResizeGrip.SyncVisibility(this, isCornerResizing);
            if (volumeBall != null && !volumeBall.IsDisposed)
                volumeBall.SyncVisibility(this, IsResizeVisualActive);
            SyncTitleBarBackState();
        }
        int targetUiMs;
        if (windowHidden)
            targetUiMs = expectPlaying ? 250 : 500;
        else if (playerView != null && playerView.Visible && !playerView.Occluded && expectPlaying)
            targetUiMs = playerView.ShowingLyrics ? (Anim.EcoMode ? 50 : 33) : (Anim.EcoMode ? 120 : 100);
        else if (Theme.IsGliding)
            targetUiMs = Anim.EcoMode ? 100 : 75;
        else
            targetUiMs = expectPlaying ? 66 : (loading ? 150 : 250);
        if (uiTimer != null && uiTimer.Interval != targetUiMs)
            uiTimer.Interval = targetUiMs;
    }
}