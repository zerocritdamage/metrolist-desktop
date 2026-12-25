using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Unified morphing player sheet transitions, interactive drags & MiniPlayer enter/dismiss
partial class AppWindow
{
    PlayerSheetTransitionOverlay playerSheetOverlay;
    bool playerAnimating;
    bool playerSheetDragging;
    float playerSheetProgress;

    void ComputeBottomChromeTargets(out bool showNav, out int navTargetY, out int navH, out int navPadBottom,
        out bool showBar, out int barTargetY, out int barH)
    {
        int H = ClientSize.Height;
        bool isSubRoute = IsSubRouteView();
        showNav = !isSubRoute;
        navH = showNav ? Dimensions.ClassicNavBarHeight : 0;
        navPadBottom = 0;
        navTargetY = H - navH;

        showBar = cur != null;
        int miniH = showBar ? Dimensions.MiniPlayerHeight : 0;
        int miniGap = showBar ? Dimensions.Dp(6) : 0;
        barH = showBar ? Math.Max(Dimensions.Dp(58), miniH) : 0;
        barTargetY = H - (navH + navPadBottom) - miniH - miniGap;
    }

    RectangleF ComputeCollapsedMiniLocalRect(int topY, out int pillW, out int barH, out int barTargetY)
    {
        bool showNav, showBar;
        int navTargetY, navH, navPadBottom;
        ComputeBottomChromeTargets(out showNav, out navTargetY, out navH, out navPadBottom, out showBar, out barTargetY, out barH);
        int W = ClientSize.Width;
        int miniPadX = Dimensions.ModernMiniPlayerHorizontalPadding;
        pillW = Math.Max(Dimensions.Dp(220), W - miniPadX * 2);
        int pillX = (W - pillW) / 2;
        if (barH < Dimensions.Dp(58))
        {
            int miniH = Dimensions.MiniPlayerHeight;
            barH = Math.Max(Dimensions.Dp(58), miniH);
            barTargetY = ClientSize.Height - (navH + navPadBottom) - miniH - Dimensions.Dp(6);
        }
        return new RectangleF(pillX, barTargetY - topY, pillW, barH);
    }

    Bitmap CaptureHostBackdropWithoutMiniPlayer(int topY, int W, int appH, RectangleF collapsedLocal)
    {
        Bitmap bgSnap = SheetOverlayBase.CaptureBackdropRegion(this, playerSheetOverlay, new Rectangle(0, topY, W, appH));
        if (bgSnap == null || bar == null) return bgSnap;
        try
        {
            Rectangle patchRect = Rectangle.Round(collapsedLocal);
            patchRect.Intersect(new Rectangle(0, 0, bgSnap.Width, bgSnap.Height));
            if (patchRect.Width > 0 && patchRect.Height > 0)
            {
                using (Graphics g = Graphics.FromImage(bgSnap))
                {
                    GraphicsState st = g.Save();
                    try
                    {
                        g.SetClip(patchRect, CombineMode.Intersect);
                        g.TranslateTransform(collapsedLocal.X, collapsedLocal.Y);
                        bar.PaintUnderlayOnly(g);
                    }
                    finally
                    {
                        g.Restore(st);
                    }
                }
            }
        }
        catch { }
        return bgSnap;
    }

    bool BeginPlayerMorphSession(bool fromExpanded, float initialProgress)
    {
        if (playerSheetOverlay == null || playerSheetOverlay.IsDisposed || bar == null || playerView == null)
            return false;
        int topY = GetTitleBarHeight();
        int W = ClientSize.Width;
        int H = ClientSize.Height;
        int appH = Math.Max(1, H - topY);
        if (W < 10 || appH < 10) return false;

        int pillW, barH, barTargetY;
        RectangleF collapsedLocal = ComputeCollapsedMiniLocalRect(topY, out pillW, out barH, out barTargetY);
        Rectangle overlayBounds = new Rectangle(0, topY, W, appH);
        Color miniBg = bar.GetMorphPillColor();
        float miniRad = bar.GetMorphPillRadius(barH);
        bool modernBorder = false;
        Bitmap miniSnap = bar.RenderMorphContentSnapshot(pillW, barH);

        if (!fromExpanded)
        {
            SyncPlayerViewState();
            if (cur != null && playerView.Art == null)
            {
                Bitmap handoffArt = barBmp ?? ArtLoader.GetThumb(cur.Src);
                if (handoffArt != null) playerView.Art = handoffArt;
            }
            playerView.ForceBgRefresh();
            Bitmap playerSnap = playerView.RenderMorphSnapshot(W, appH);
            Bitmap bgSnap = CaptureHostBackdropWithoutMiniPlayer(topY, W, appH, collapsedLocal);
            playerSheetProgress = initialProgress;
            playerSheetOverlay.BeginTransition(overlayBounds, collapsedLocal, miniRad, miniBg,
                playerView.GetMorphSurfaceColor(), modernBorder, bgSnap, miniSnap, playerSnap, initialProgress);
            if (bar.Visible) bar.Visible = false;
        }
        else
        {
            Bitmap playerSnap = playerView.RenderMorphSnapshot(W, appH);
            playerSheetProgress = initialProgress;
            playerSheetOverlay.BeginTransition(overlayBounds, collapsedLocal, miniRad, miniBg,
                playerView.GetMorphSurfaceColor(), modernBorder, null, miniSnap, playerSnap, initialProgress);
            playerView.Visible = false;

            bool st = view == ViewKind.Settings;
            bool isLt = view == ViewKind.ListenTogether;
            if (settingsView != null && !settingsView.IsDisposed) settingsView.Visible = st;
            if (listenTogetherView != null && !listenTogetherView.IsDisposed) listenTogetherView.Visible = isLt;
            if (list != null && !list.IsDisposed) list.Visible = !st && !isLt;
            bar.Visible = false;
            LayoutAll();

            Bitmap bgSnap = SheetOverlayBase.CaptureBackdropRegion(this, playerSheetOverlay, overlayBounds);
            playerSheetOverlay.UpdateHostBackdrop(bgSnap);
        }
        if (queueOpen && queueSidebar != null && !queueSidebar.IsDisposed)
            queueSidebar.BringToFront();
        return true;
    }

    void FinishShowPlayer()
    {
        int topY = GetTitleBarHeight();
        int W = ClientSize.Width;
        int appH = Math.Max(1, ClientSize.Height - topY);
        playerAnimating = false;
        playerSheetDragging = false;
        playerSheetProgress = 1f;
        if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
            playerSheetOverlay.EndTransition();
        if (playerWanted && playerView != null && !playerView.IsDisposed)
        {
            playerView.SetBounds(0, topY, W, appH);
            playerView.Visible = true;
            playerView.BringToFront();
            if (queueOpen && queueSidebar != null && !queueSidebar.IsDisposed)
                queueSidebar.BringToFront();
            if (bar != null && !bar.IsDisposed)
            {
                bar.Visible = false;
                bar.TrimMemory(true);
            }
            if (floatingNav != null && !floatingNav.IsDisposed) floatingNav.Visible = false;
            if (list != null && !list.IsDisposed)
            {
                list.Visible = false;
                list.ReleaseTransientGpuMemory();
                list.TrimCachedStrips();
            }
            if (settingsView != null && !settingsView.IsDisposed) settingsView.Visible = false;
            if (listenTogetherView != null && !listenTogetherView.IsDisposed) listenTogetherView.Visible = false;
            ArtLoader.TrimLargeBitmapsOnly();
            ArtLoader.DrainDisposeQueue();
            PositionTopNotifications(W, topY, topY + Dimensions.TopAppBarHeight);
        }
        SyncTitleBarBackState();
        SyncVolumeBallVisibility();
    }

    void FinishHidePlayer()
    {
        playerAnimating = false;
        playerSheetDragging = false;
        playerSheetProgress = 0f;
        if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
            playerSheetOverlay.EndTransition();
        if (!playerWanted)
        {
            if (playerView != null && !playerView.IsDisposed) playerView.Visible = false;
            bool st = view == ViewKind.Settings;
            bool isLt = view == ViewKind.ListenTogether;
            if (settingsView != null && !settingsView.IsDisposed) settingsView.Visible = st;
            if (listenTogetherView != null && !listenTogetherView.IsDisposed) listenTogetherView.Visible = isLt;
            if (list != null && !list.IsDisposed) list.Visible = !st && !isLt;
            LayoutAll();
        }
        SyncTitleBarBackState();
        SyncVolumeBallVisibility();
    }

    void ShowPlayer()
    {
        if (cur == null || (playerWanted && !playerSheetDragging && !playerAnimating)) return;
        if (accountDialog != null && accountDialog.Visible) accountDialog.CloseOverlay(true);
        Anim.Cancel("player");
        bool wasMorphing = playerSheetOverlay != null && playerSheetOverlay.Visible;
        playerWanted = true;
        SyncVolumeBallVisibility();
        playerAnimating = true;
        playerSheetDragging = false;
        MaybeRefreshHomeTasteInBackground();
        LoadLyricsIfNeeded();

        if (!wasMorphing)
        {
            if (!BeginPlayerMorphSession(false, 0f))
            {
                FinishShowPlayer();
                return;
            }
        }
        else if (playerSheetProgress < 0f)
        {
            playerSheetProgress = 0f;
            playerSheetOverlay.SetProgress(0f);
        }

        int topY = GetTitleBarHeight();
        int W = ClientSize.Width;
        PositionTopNotifications(W, topY, topY + Dimensions.TopAppBarHeight);
        SyncTitleBarBackState();

        float startP = Math.Max(0f, Math.Min(1f, playerSheetProgress));
        int durMs = Math.Max(140, (int)Math.Round(320f * (1f - startP)));
        Anim.Run("player", startP, 1f, durMs, Anim.OutQuart,
            delegate(float v)
            {
                playerSheetProgress = v;
                if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
                    playerSheetOverlay.SetProgress(v);
            },
            delegate
            {
                if (playerWanted) FinishShowPlayer();
            });
    }

    void HidePlayer()
    {
        HidePlayer(false);
    }

    void HidePlayer(bool immediate)
    {
        if (!playerWanted && !playerAnimating && !playerSheetDragging) return;
        if (expressiveDrawer != null && expressiveDrawer.Visible) expressiveDrawer.CloseOverlay(true);
        if (playerView != null && playerView.HasActiveOverlay) playerView.CloseOverlay();
        Anim.Cancel("player");
        bool wasMorphing = playerSheetOverlay != null && playerSheetOverlay.Visible;
        playerWanted = false;
        playerSheetDragging = false;

        if (view == ViewKind.Home) CancelPendingHomeBgRefresh();
        if (view == ViewKind.Home && homeBgDirty)
        {
            homeBgDirty = false;
            InvalidateHomeRowsCache();
            RefreshList(true);
        }

        if (immediate)
        {
            FinishHidePlayer();
            return;
        }

        playerAnimating = true;
        if (!wasMorphing)
        {
            if (!BeginPlayerMorphSession(true, 1f))
            {
                FinishHidePlayer();
                return;
            }
        }

        SyncTitleBarBackState();
        float startP = Math.Max(0f, Math.Min(1f, playerSheetProgress));
        int durMs = Math.Max(140, (int)Math.Round(290f * Math.Max(0.1f, startP)));
        Anim.Run("player", startP, 0f, durMs, Anim.OutQuart,
            delegate(float v)
            {
                playerSheetProgress = v;
                if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
                    playerSheetOverlay.SetProgress(v);
            },
            delegate
            {
                if (!playerWanted) FinishHidePlayer();
            });
    }

    void AnimateMiniPlayerAppear()
    {
        if (cur == null || playerWanted || playerAnimating || !Visible || !IsHandleCreated) return;
        if (playerSheetOverlay == null || playerSheetOverlay.IsDisposed || bar == null) return;
        LayoutAll();
        int topY = GetTitleBarHeight();
        int W = ClientSize.Width;
        int H = ClientSize.Height;
        int appH = Math.Max(1, H - topY);
        if (W < 10 || appH < 10) return;

        int pillW, barH, barTargetY;
        RectangleF collapsedLocal = ComputeCollapsedMiniLocalRect(topY, out pillW, out barH, out barTargetY);
        Rectangle overlayBounds = new Rectangle(0, topY, W, appH);
        Color miniBg = bar.GetMorphPillColor();
        float miniRad = bar.GetMorphPillRadius(barH);
        bool modernBorder = false;
        Bitmap miniSnap = bar.RenderMorphContentSnapshot(pillW, barH);
        Bitmap bgSnap = CaptureHostBackdropWithoutMiniPlayer(topY, W, appH, collapsedLocal);

        Anim.Cancel("player");
        playerAnimating = true;
        playerSheetDragging = false;
        playerSheetProgress = -1f;
        playerSheetOverlay.BeginTransition(overlayBounds, collapsedLocal, miniRad, miniBg,
            playerView != null ? playerView.GetMorphSurfaceColor() : Theme.Bg,
            modernBorder, bgSnap, miniSnap, null, -1f);
        bar.Visible = false;

        Anim.Run("player", -1f, 0f, 220, Anim.OutQuart,
            delegate(float v)
            {
                playerSheetProgress = v;
                if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
                    playerSheetOverlay.SetProgress(v);
            },
            delegate
            {
                if (!playerWanted) FinishHidePlayer();
            });
    }

    void FinishDismissMiniPlayer()
    {
        if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
            playerSheetOverlay.EndTransition();
        playerAnimating = false;
        playerSheetDragging = false;
        playerWanted = false;
        playerSheetProgress = 0f;

        StopAtEnd();
        ClearSavedPlaybackSession();
        cur = null;
        queue.Clear();
        baseQueue.Clear();
        qIndex = -1;
        lyricsFor = null;
        curLyrics = null;
        hasArtworkSeed = false;

        Bitmap oldBarBmp = barBmp;
        barBmp = null;
        barArtAmt = 0f;
        if (playerView != null && !playerView.IsDisposed)
        {
            playerView.Visible = false;
            playerView.Art = null;
            playerView.Title = "";
            playerView.Artist = "";
            playerView.Album = "";
        }
        if (oldBarBmp != null) ArtLoader.EnqueueDispose(oldBarBmp);
        if (list != null && !list.IsDisposed) { list.Current = null; list.Playing = false; list.Invalidate(); }
        if (queueSidebar != null && !queueSidebar.IsDisposed)
        {
            queueSidebar.Current = null;
            queueSidebar.CurrentIndex = -1;
            queueSidebar.Playing = false;
            queueSidebar.Invalidate();
        }

        Text = BuildInfo.AppDisplayName;
        if (tray != null) tray.Text = BuildInfo.AppDisplayName;
        SyncDiscordPresence();
        SyncWindowsMediaControls(true);
        ApplyThemeLive(false);
        LayoutAll();
        SyncTitleBarBackState();
        SyncVolumeBallVisibility();
    }

    void OnMiniPlayerVerticalDragStarted(int dy)
    {
        if (cur == null || playerWanted || playerAnimating) return;
        Anim.Cancel("player");
        playerAnimating = true;
        playerSheetDragging = true;
        if (!BeginPlayerMorphSession(false, 0f))
        {
            playerAnimating = false;
            playerSheetDragging = false;
            return;
        }
        OnMiniPlayerVerticalDragMoved(dy);
    }

    void OnMiniPlayerVerticalDragMoved(int dy)
    {
        if (!playerSheetDragging || playerSheetOverlay == null || !playerSheetOverlay.Visible) return;
        int topY = GetTitleBarHeight();
        int pillW, barH, barTargetY;
        RectangleF collapsedLocal = ComputeCollapsedMiniLocalRect(topY, out pillW, out barH, out barTargetY);
        float p;
        if (dy <= 0)
        {
            float dragRange = Math.Max(Dimensions.DpF(240f), collapsedLocal.Top);
            p = Math.Max(0f, Math.Min(1f, -dy / dragRange));
        }
        else
        {
            float dismissRange = Math.Max(1f, barH + Dimensions.DpF(12f));
            p = -Math.Max(0f, Math.Min(1f, dy / dismissRange));
        }
        playerSheetProgress = p;
        playerSheetOverlay.SetProgress(p);
        if (p > 0.01f && volumeBall != null && !volumeBall.IsDisposed && volumeBall.Visible)
            SyncVolumeBallVisibility();
    }

    void OnMiniPlayerVerticalDragEnded(int dy, float velY)
    {
        if (!playerSheetDragging) return;
        playerSheetDragging = false;
        float flingThresh = Dimensions.DpF(250f);

        if (playerSheetProgress >= 0f)
        {
            bool expand = velY < -flingThresh || (Math.Abs(velY) <= flingThresh && playerSheetProgress >= 0.35f);
            if (expand)
            {
                ShowPlayer();
            }
            else
            {
                float startP = playerSheetProgress;
                int durMs = Math.Max(110, (int)Math.Round(180f * Math.Max(0.2f, startP)));
                Anim.Run("player", startP, 0f, durMs, Anim.OutQuart,
                    delegate(float v)
                    {
                        playerSheetProgress = v;
                        if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
                            playerSheetOverlay.SetProgress(v);
                    },
                    delegate
                    {
                        if (!playerWanted) FinishHidePlayer();
                    });
            }
            return;
        }

        bool dismiss = velY > flingThresh || (Math.Abs(velY) <= flingThresh && playerSheetProgress <= -0.45f);
        if (dismiss)
        {
            float startP = playerSheetProgress;
            int durMs = Math.Max(110, (int)Math.Round(180f * Math.Max(0.2f, 1f + startP)));
            Anim.Run("player", startP, -1f, durMs, Anim.OutQuart,
                delegate(float v)
                {
                    playerSheetProgress = v;
                    if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
                        playerSheetOverlay.SetProgress(v);
                },
                delegate { FinishDismissMiniPlayer(); });
        }
        else
        {
            float startP = playerSheetProgress;
            int durMs = Math.Max(110, (int)Math.Round(180f * Math.Max(0.2f, -startP)));
            Anim.Run("player", startP, 0f, durMs, Anim.OutQuart,
                delegate(float v)
                {
                    playerSheetProgress = v;
                    if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
                        playerSheetOverlay.SetProgress(v);
                },
                delegate
                {
                    if (!playerWanted) FinishHidePlayer();
                });
        }
    }

    void OnPlayerSheetDragStarted(int dy)
    {
        if (!playerWanted || playerAnimating || (playerView != null && playerView.HasActiveOverlay)) return;
        Anim.Cancel("player");
        playerAnimating = true;
        playerSheetDragging = true;
        if (!BeginPlayerMorphSession(true, 1f))
        {
            playerAnimating = false;
            playerSheetDragging = false;
            return;
        }
        OnPlayerSheetDragMoved(dy);
    }

    void OnPlayerSheetDragMoved(int dy)
    {
        if (!playerSheetDragging || playerSheetOverlay == null || !playerSheetOverlay.Visible) return;
        int topY = GetTitleBarHeight();
        int pillW, barH, barTargetY;
        RectangleF collapsedLocal = ComputeCollapsedMiniLocalRect(topY, out pillW, out barH, out barTargetY);
        float dragRange = Math.Max(Dimensions.DpF(240f), collapsedLocal.Top);
        float p = Math.Max(0f, Math.Min(1f, 1f - dy / dragRange));
        playerSheetProgress = p;
        playerSheetOverlay.SetProgress(p);
        if (p > 0.01f && volumeBall != null && !volumeBall.IsDisposed && volumeBall.Visible)
            SyncVolumeBallVisibility();
    }

    void OnPlayerSheetDragEnded(int dy, float velY)
    {
        if (!playerSheetDragging) return;
        playerSheetDragging = false;
        float flingThresh = Dimensions.DpF(250f);
        bool collapse = velY > flingThresh || (Math.Abs(velY) <= flingThresh && playerSheetProgress <= 0.65f);
        if (collapse)
        {
            HidePlayer(false);
        }
        else
        {
            float startP = playerSheetProgress;
            int durMs = Math.Max(110, (int)Math.Round(180f * Math.Max(0.2f, 1f - startP)));
            Anim.Run("player", startP, 1f, durMs, Anim.OutQuart,
                delegate(float v)
                {
                    playerSheetProgress = v;
                    if (playerSheetOverlay != null && !playerSheetOverlay.IsDisposed)
                        playerSheetOverlay.SetProgress(v);
                },
                delegate
                {
                    if (playerWanted) FinishShowPlayer();
                });
        }
    }
}
