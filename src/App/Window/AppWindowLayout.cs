using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{    // ===============================================================
    //  1:1 Phone Portrait Shell, TopAppBar, 3 MiniPlayer Styles
    // ===============================================================

    int GetTitleBarHeight()
    {
        return (titleBar != null && titleBar.Visible) ? CustomTitleBar.BarHeight : 0;
    }

    Color GetTopBarBgColor()
    {
        return Theme.Bg;
    }

    Color GetTopBarPillColor()
    {
        return GetTopBarBgColor();
    }

    void ApplyThemeColorsToControls(bool isGlideStep = false)
    {
        Color chromeBg = Theme.Bg;
        Color topBarBg = GetTopBarBgColor();
        Color topPillBg = GetTopBarPillColor();

        if (BackColor != chromeBg) BackColor = chromeBg;
        if (ForeColor != Theme.Text) ForeColor = Theme.Text;
        if (lblView != null)
        {
            if (lblView.ForeColor != Theme.Text) lblView.ForeColor = Theme.Text;
            if (lblView.BackColor != topPillBg) lblView.BackColor = topPillBg;
            if (lblView.Visible) lblView.Invalidate();
        }
        if (lblCount != null)
        {
            if (lblCount.ForeColor != Theme.Muted) lblCount.ForeColor = Theme.Muted;
            if (lblCount.BackColor != topBarBg) lblCount.BackColor = topBarBg;
            if (lblCount.Visible) lblCount.Invalidate();
        }
        for (int i = 0; i < Controls.Count; i++)
        {
            Control ctrl = Controls[i];
            if (isGlideStep && (ctrl is TrackList || ctrl is SettingsView || ctrl is ListenTogetherView))
                continue;
            IUiComponent ui = ctrl as IUiComponent;
            if (ui != null) ui.OnThemeChanged();
        }
        if (btnBack != null) { btnBack.Backdrop = topBarBg; if (btnBack.Visible) btnBack.Invalidate(); }
        if (btnStatsWrapped != null) { btnStatsWrapped.Backdrop = topBarBg; if (btnStatsWrapped.Visible) btnStatsWrapped.Invalidate(); }
        foreach (IconBtn tb in new IconBtn[] { btnTopHistory, btnTopTogether, btnTopAccount, btnTopAdd })
            if (tb != null) { tb.Backdrop = topPillBg; if (tb.Visible) tb.Invalidate(); }
        foreach (IconBtn cb in new IconBtn[] { btnColEdit, btnColMore, btnColUpload })
            if (cb != null) { cb.Backdrop = topBarBg; if (cb.Visible) cb.Invalidate(); }
        if (!isGlideStep)
        {
            if (island != null && !island.IsDisposed) island.OnThemeChanged();
            if (trayMenu != null && !trayMenu.IsDisposed && trayMenu.Visible) { SyncTrayMenuState(); trayMenu.OnThemeChanged(); }
            if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed) cornerResizeGrip.RequestRedraw();
            if (volumeBall != null && !volumeBall.IsDisposed) volumeBall.RequestRedraw();
            if (resizeOverlay != null && resizeOverlay.Visible) resizeOverlay.Invalidate();
            AppCursors.RefreshAndApply(this, cornerResizeGrip, volumeBall, island, trayMenu);
#if METROLIST_DEV
            RefreshDebugOverlayTheme();
#endif
        }
        if (startupSplash != null && startupSplash.Visible) startupSplash.Invalidate();
        Invalidate();
    }

    float navSubRouteVis = 1f;

    void LayoutAll()
    {
        int W = ClientSize.Width, H = ClientSize.Height;
        if (W <= 0 || H <= 0 || bar == null) return;

        if (BackColor != Theme.Bg) BackColor = Theme.Bg;
        if (list != null && list.BackColor != Theme.Bg) list.BackColor = Theme.Bg;
        if (settingsView != null && settingsView.BackColor != Theme.Bg) settingsView.BackColor = Theme.Bg;
        if (listenTogetherView != null && listenTogetherView.BackColor != Theme.Bg) listenTogetherView.BackColor = Theme.Bg;
        if (search != null) search.DesktopMode = false;

        bool isSearch = view == ViewKind.Search;
        bool isArtistHero = view == ViewKind.Artist;
        bool isCollection = view == ViewKind.Collection;
        bool isSubRoute = view == ViewKind.Artist || view == ViewKind.ArtistItems || view == ViewKind.Album ||
                          view == ViewKind.Browse || isCollection ||
                          view == ViewKind.History || view == ViewKind.Stats || view == ViewKind.Explore ||
                          view == ViewKind.Settings || view == ViewKind.Offline ||
                          view == ViewKind.ListenTogether;
        bool showBar = !playerWanted && !playerAnimating && cur != null;
        bool selMode = list != null && list.SelectionMode && list.Visible && !playerWanted;

        int topY = 0;
        if (titleBar != null)
        {
            titleBar.Visible = true;
            titleBar.BackColor = Theme.Bg;
            topY = CustomTitleBar.BarHeight;
            titleBar.SetBounds(0, 0, W, topY);
        }
        int appH = Math.Max(100, H - topY);

        int topH = Dimensions.TopAppBarHeight;
        int topBottom = topY + topH;
        int fullNavH = Dimensions.ClassicNavBarHeight;
        int fullNavPad = 0;
        bool updaterOpen = appUpdateOverlay != null && appUpdateOverlay.Visible;
        bool showNav = (!playerWanted || playerAnimating) && !updaterOpen && (!isSubRoute || navSubRouteVis > 0.01f);
        int navTotal = showNav ? (int)Math.Round((fullNavH + fullNavPad) * Math.Max(0f, Math.Min(1f, navSubRouteVis))) : 0;
        int navPadX = 0;
        bool reserveBar = !playerWanted && cur != null;
        int miniH = reserveBar ? Dimensions.MiniPlayerHeight : 0;
        int miniGap = reserveBar ? Dimensions.Dp(6) : 0;
        int bottomAreaH = navTotal + miniH + miniGap;
        int contentH = Math.Max(topBottom + 100, H - bottomAreaH);

        if (floatingNav != null)
        {
            bool wasHidden = !floatingNav.Visible;
            floatingNav.Visible = showNav;
            floatingNav.BackColor = Theme.Bg;
            if (showNav)
            {
                if (wasHidden) floatingNav.ApplyTheme();
                int navY = H - navTotal;
                floatingNav.SetBounds(navPadX, navY, Math.Max(180, W - navPadX * 2), fullNavH);
            }
        }

        bool showTopActions = !isSearch && !isSubRoute;
        bool showTopTogether = showTopActions && listenTogetherEnabled;
        bool showTopAdd = false;
        Color topBarBg = GetTopBarBgColor();
        Color topPillBg = GetTopBarPillColor();
        if (btnTopAdd != null) { btnTopAdd.Backdrop = topBarBg; btnTopAdd.Visible = showTopAdd; }
        if (btnTopHistory != null) { btnTopHistory.Backdrop = topPillBg; btnTopHistory.Visible = showTopActions; }
        if (btnTopTogether != null) { btnTopTogether.Backdrop = topPillBg; btnTopTogether.Visible = showTopTogether; }
        if (btnTopAccount != null) { btnTopAccount.Backdrop = topPillBg; btnTopAccount.Visible = showTopActions; }

        int btnSz = Dimensions.Dp(38);
        int btnY = topY + (topH - btnSz) / 2;
        int btnGap = Dimensions.Dp(8);
        int rx = W - Dimensions.Dp(16);
        if (showTopActions)
        {
            if (btnTopAccount != null) { rx -= btnSz; btnTopAccount.SetBounds(rx, btnY, btnSz, btnSz); rx -= btnGap; }
            if (showTopTogether && btnTopTogether != null) { rx -= btnSz; btnTopTogether.SetBounds(rx, btnY, btnSz, btnSz); rx -= btnGap; }
            if (btnTopHistory != null) { rx -= btnSz; btnTopHistory.SetBounds(rx, btnY, btnSz, btnSz); rx -= btnGap; }
            if (showTopAdd && btnTopAdd != null) { rx -= btnSz; btnTopAdd.SetBounds(rx, btnY, btnSz, btnSz); rx -= btnGap; }
        }

        int subBtnSz = Dimensions.Dp(40);
        int subBtnY = topY + (topH - subBtnSz) / 2;
        bool isAlbum = view == ViewKind.Album;
        if (isCollection)
        {
            int colSz = subBtnSz;
            int colY = subBtnY;
            int colGap = Dimensions.Dp(4);
            int cx = W - Dimensions.Dp(10);
            if (btnColUpload != null)
            {
                bool showUp = string.Equals(colKey, "uploaded", StringComparison.OrdinalIgnoreCase);
                btnColUpload.Backdrop = topBarBg;
                btnColUpload.Visible = showUp;
                if (showUp) { cx -= colSz; btnColUpload.SetBounds(cx, colY, colSz, colSz); cx -= colGap; }
            }
            if (btnColMore != null)
            {
                btnColMore.Backdrop = topBarBg;
                btnColMore.Visible = true;
                cx -= colSz; btnColMore.SetBounds(cx, colY, colSz, colSz); cx -= colGap;
            }
            if (btnColEdit != null)
            {
                btnColEdit.Backdrop = topBarBg;
                btnColEdit.Visible = true;
                cx -= colSz; btnColEdit.SetBounds(cx, colY, colSz, colSz);
            }
        }
        else if (isAlbum)
        {
            if (btnColEdit != null) btnColEdit.Visible = false;
            if (btnColUpload != null) btnColUpload.Visible = false;
            if (btnColMore != null)
            {
                int colSz = subBtnSz;
                int colY = subBtnY;
                btnColMore.Backdrop = topBarBg;
                btnColMore.Visible = true;
                rx = W - Dimensions.Dp(10) - colSz;
                btnColMore.SetBounds(rx, colY, colSz, colSz);
                rx -= Dimensions.Dp(8);
            }
        }
        else
        {
            if (btnColEdit != null) btnColEdit.Visible = false;
            if (btnColMore != null) btnColMore.Visible = false;
            if (btnColUpload != null) btnColUpload.Visible = false;
        }

        bool backWasHidden = !btnBack.Visible;
        btnBack.Backdrop = topBarBg;
        btnBack.Visible = isSubRoute && !isArtistHero;
        if (btnBack.Visible && backWasHidden) btnBack.Invalidate();

        if (lblView != null) { lblView.BackColor = topPillBg; lblView.Font = Theme.BigTitle; }

        if (isArtistHero || isCollection)
        {
            lblView.Visible = false;
            lblCount.Visible = false;
            search.Visible = false;
            if (isCollection) btnBack.SetBounds(Dimensions.Dp(12), subBtnY, subBtnSz, subBtnSz);
        }
        else if (isSearch)
        {
            lblView.Visible = false;
            lblCount.Visible = false;
            bool wasHidden = !search.Visible;
            search.Visible = true;
            if (wasHidden) search.ApplyTheme();
            int sh = Dimensions.Dp(38);
            search.SetBounds(Dimensions.Dp(16), topY + (topH - sh) / 2, Math.Max(140, W - Dimensions.Dp(32)), sh);
        }
        else if (isSubRoute)
        {
            btnBack.SetBounds(Dimensions.Dp(12), subBtnY, subBtnSz, subBtnSz);
            search.Visible = false;
            lblView.Visible = true;
            lblCount.Visible = false;
            int titleX = btnBack.Right + Dimensions.Dp(10);
            int titleRight = rx;
            bool showWrappedBtn = view == ViewKind.Stats && !playerWanted && !selMode && statsWrappedAction != null;
            if (btnStatsWrapped != null)
            {
                btnStatsWrapped.Visible = showWrappedBtn;
                if (showWrappedBtn)
                {
                    btnStatsWrapped.Backdrop = Theme.Bg;
                    btnStatsWrapped.Font = Theme.SmallBold;
                    string wLbl = "Wrapped";
                    if (btnStatsWrapped.Text != wLbl) btnStatsWrapped.Text = wLbl;
                    int wH = Dimensions.Dp(32);
                    int wW = Math.Max(Dimensions.Dp(74), (int)Txt.MeasureExact(wLbl, Theme.SmallBold) + Dimensions.Dp(26));
                    btnStatsWrapped.SetBounds(W - Dimensions.Dp(14) - wW, topY + (topH - wH) / 2, wW, wH);
                    titleRight = btnStatsWrapped.Left - Dimensions.Dp(8);
                }
            }
            lblView.SetBounds(titleX, subBtnY, Math.Max(70, titleRight - titleX), subBtnSz);
        }
        else
        {
            search.Visible = false;
            lblView.Visible = true;
            lblCount.Visible = false;
            lblView.SetBounds(Dimensions.Dp(16), topY, Math.Max(70, rx - Dimensions.Dp(18)), topH);
        }

        Rectangle bodyRect = new Rectangle(0, topBottom, W, Math.Max(100, contentH - topBottom));
        if (selectionTopBar != null)
        {
            selectionTopBar.Visible = selMode;
            if (selMode)
            {
                selectionTopBar.SetBounds(0, topY, W, topH);
                selectionTopBar.BringToFront();
            }
        }

        int listBottom = Math.Max(topBottom + 100, H - navTotal);
        if (isArtistHero && !selMode)
            list.SetBounds(0, topY, W, Math.Max(100, listBottom - topY));
        else
            list.SetBounds(0, topBottom, W, Math.Max(100, listBottom - topBottom));
        list.BottomContentPad = reserveBar ? (miniH + miniGap) : 0;

        if (librarySearchBox != null)
        {
            bool showLibSearch = ((view == ViewKind.Playlists && librarySearchOpen) || (view == ViewKind.Collection && colSearchOpen) || (view == ViewKind.Album && albumSearchOpen))
                              && !playerWanted && !selMode;
            if (!showLibSearch)
            {
                if (librarySearchBox.Visible) librarySearchBox.Visible = false;
            }
            else if (view == ViewKind.Playlists)
            {
                PositionLibrarySearchBoxAt(Dimensions.Dp(48));
            }
            else if (list != null)
            {
                list.Invalidate();
            }
        }
        if (listenTogetherView != null) listenTogetherView.SetBounds(bodyRect.X, bodyRect.Y, bodyRect.Width, bodyRect.Height);
        settingsView.SetBounds(0, topBottom, W, Math.Max(100, listBottom - topBottom));
        settingsView.BottomContentPad = reserveBar ? (miniH + miniGap) : 0;

        int miniPadX = Dimensions.ModernMiniPlayerHorizontalPadding;
        int pillW = Math.Max(Dimensions.Dp(220), W - miniPadX * 2);
        int pillX = (W - pillW) / 2;
        int pillY = H - navTotal - miniH - miniGap;
        bar.Visible = showBar;
        bar.BackColor = Theme.Bg;
        bar.SetBounds(pillX, pillY, pillW, Math.Max(Dimensions.Dp(58), miniH));

        if (bar.Region != null)
        {
            Region oldReg = bar.Region;
            bar.Region = null;
            oldReg.Dispose();
        }
        bar.InvalidateBackdrop();
        if (showBar) bar.Invalidate();

        if (btnStatsWrapped != null && !(isSubRoute && view == ViewKind.Stats && !playerWanted && !selMode && statsWrappedAction != null))
            btnStatsWrapped.Visible = false;
        bool showColAddFab = view == ViewKind.Collection && colPlaylist != null && !colSearchOpen && !colReorderMode && !playerWanted && !selMode;
        bool showStatsShareFab = view == ViewKind.Stats && !playerWanted && !selMode && statsShareAction != null;
        bool showLibFab = (view == ViewKind.Playlists && !playerWanted && !selMode && !isSubRoute) || showColAddFab || showStatsShareFab;
        string nextFabLabel = showStatsShareFab ? "Share" : (showColAddFab ? "Add a song" : "New playlist");
        IK nextFabIcon = showStatsShareFab ? IK.Share : IK.Add;
        if (list.ShowLibraryFab != showLibFab || list.LibraryFabLabel != nextFabLabel ||
            list.LibraryFabIcon != nextFabIcon || list.LibraryFabCompactOnScroll != showStatsShareFab)
        {
            list.ShowLibraryFab = showLibFab;
            list.LibraryFabLabel = nextFabLabel;
            list.LibraryFabIcon = nextFabIcon;
            list.LibraryFabCompactOnScroll = showStatsShareFab;
            list.Invalidate();
        }

        if (AboutArtistDialog.IsOpen)
        {
            AboutArtistDialog.LayoutInHost(W, H, showBar ? (miniH + miniGap + Dimensions.Dp(8)) : 0, topY);
            Control aCtrl = AboutArtistDialog.ActiveControl;
            if (aCtrl != null) aCtrl.BringToFront();
        }
        if (appUpdateOverlay != null && appUpdateOverlay.Visible)
        {
            appUpdateOverlay.SetBounds(0, topY, W, appH);
            appUpdateOverlay.BottomContentPad = showBar ? (miniH + miniGap + Dimensions.Dp(8)) : 0;
            appUpdateOverlay.BringToFront();
        }

        if (!playerAnimating) playerView.SetBounds(0, playerWanted ? topY : H, W, appH);
        else { playerView.Width = W; playerView.Height = appH; }
        bool pluginOverlayOpen = pluginApplyOverlay != null && pluginApplyOverlay.Visible;
        if (floatingNav != null && floatingNav.Visible && !pluginOverlayOpen)
            floatingNav.BringToFront();
        if (bar.Visible && !pluginOverlayOpen)
            bar.BringToFront();
        if (playerWanted && !playerAnimating)
            playerView.BringToFront();
        if (playerSheetOverlay != null && playerSheetOverlay.Visible)
        {
            if (playerSheetOverlay.Width != W || playerSheetOverlay.Height != appH)
            {
                Anim.Cancel("player");
                if (playerWanted) FinishShowPlayer();
                else FinishHidePlayer();
            }
            else
            {
                playerSheetOverlay.BringToFront();
            }
        }

        if (queueSidebar != null)
        {
            if (!queueAnimating)
            {
                queueSidebar.Visible = queueOpen;
                queueSidebar.SetBounds(0, topY, W, appH);
            }
            else
            {
                queueSidebar.Width = W;
                queueSidebar.Height = appH;
            }
            if (queueOpen || queueAnimating) queueSidebar.BringToFront();
        }

        if (accountDialog != null && accountDialog.Visible)
        {
            accountDialog.SetBounds(0, 0, W, H);
            accountDialog.BringToFront();
        }
        if (expressiveDrawer != null && expressiveDrawer.Visible)
        {
            expressiveDrawer.SetBounds(0, 0, W, H);
            expressiveDrawer.BringToFront();
        }
        if (equalizerSheet != null && equalizerSheet.Visible)
        {
            equalizerSheet.SetBounds(0, 0, W, H);
            equalizerSheet.BringToFront();
        }
        if (sleepTimerOverlay != null && sleepTimerOverlay.Visible)
        {
            sleepTimerOverlay.SetBounds(0, 0, W, H);
            sleepTimerOverlay.BringToFront();
        }
        if (downloadOverlay != null && downloadOverlay.Visible)
        {
            downloadOverlay.SetBounds(0, 0, W, H);
            downloadOverlay.BringToFront();
        }
        if (playlistChooser != null && playlistChooser.Visible)
        {
            playlistChooser.SetBounds(0, 0, W, H);
            playlistChooser.BringToFront();
        }
        if (songDetailsSheet != null && songDetailsSheet.Visible)
        {
            songDetailsSheet.SetBounds(0, 0, W, H);
            songDetailsSheet.BringToFront();
        }
        if (songEditSheet != null && songEditSheet.Visible)
        {
            songEditSheet.SetBounds(0, 0, W, H);
            songEditSheet.BringToFront();
        }
        if (newPlaylistMenu != null && newPlaylistMenu.Visible)
        {
            newPlaylistMenu.SetBounds(0, 0, W, H);
            newPlaylistMenu.BringToFront();
        }
        if (createPlaylistOverlay != null && createPlaylistOverlay.Visible)
        {
            createPlaylistOverlay.SetBounds(0, 0, W, H);
            createPlaylistOverlay.BringToFront();
        }
        if (sensitiveBackupOverlay != null && sensitiveBackupOverlay.Visible)
        {
            sensitiveBackupOverlay.SetBounds(0, 0, W, H);
            sensitiveBackupOverlay.BringToFront();
        }
        if (playlistImportSheet != null && playlistImportSheet.Visible)
        {
            playlistImportSheet.SetBounds(0, 0, W, H);
            playlistImportSheet.BringToFront();
        }
        if (selectionMenuOverlay != null && !selectionMenuOverlay.IsDisposed && selectionMenuOverlay.Visible)
            selectionMenuOverlay.CloseOverlay(true);
        if (editCoverOverlay != null && editCoverOverlay.Visible)
        {
            editCoverOverlay.SetBounds(0, 0, W, H);
            editCoverOverlay.BringToFront();
        }
        if (editArtistAliasOverlay != null && editArtistAliasOverlay.Visible)
        {
            editArtistAliasOverlay.SetBounds(0, 0, W, H);
            editArtistAliasOverlay.BringToFront();
        }
        if (pluginFieldEditOverlay != null && pluginFieldEditOverlay.Visible)
        {
            pluginFieldEditOverlay.SetBounds(0, 0, W, H);
            pluginFieldEditOverlay.BringToFront();
        }
        if (pluginApplyOverlay != null && pluginApplyOverlay.Visible)
        {
            pluginApplyOverlay.SetBounds(0, 0, W, H);
            pluginApplyOverlay.BringToFront();
        }
        if (addSongSheet != null && addSongSheet.Visible)
        {
            addSongSheet.SetBounds(0, 0, W, H);
            addSongSheet.BringToFront();
        }
        PositionTopNotifications(W, topY, topBottom);
        if (RecognitionDialog.IsOpen) RecognitionDialog.LayoutIfOpen(W, H, topY);
        if (startupSplash != null && startupSplash.Visible)
        {
            startupSplash.SetBounds(0, topY, W, appH);
            startupSplash.BringToFront();
        }
        if (closeConfirmOverlay != null && closeConfirmOverlay.Visible)
        {
            closeConfirmOverlay.SetBounds(0, 0, W, H);
            closeConfirmOverlay.BringToFront();
        }
        if (uninstallConfirmOverlay != null && uninstallConfirmOverlay.Visible)
        {
            uninstallConfirmOverlay.SetBounds(0, 0, W, H);
            uninstallConfirmOverlay.BringToFront();
        }
        if (mpvInstallOverlay != null && mpvInstallOverlay.Visible)
        {
            mpvInstallOverlay.SetBounds(0, 0, W, H);
            mpvInstallOverlay.BringToFront();
        }
        if (wrappedOverlay != null && wrappedOverlay.Visible)
        {
            wrappedOverlay.SetBounds(0, topY, W, appH);
            wrappedOverlay.BringToFront();
        }
        if (statsDateOverlay != null && statsDateOverlay.Visible)
        {
            statsDateOverlay.SetBounds(0, 0, W, H);
            statsDateOverlay.BringToFront();
        }
        if (updateAvailableOverlay != null && updateAvailableOverlay.Visible)
        {
            updateAvailableOverlay.SetBounds(0, 0, W, H);
            updateAvailableOverlay.BringToFront();
        }
        if (whatsNewSheet != null && whatsNewSheet.Visible)
        {
            whatsNewSheet.SetBounds(0, 0, W, H);
            whatsNewSheet.BringToFront();
        }
        if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
            cornerResizeGrip.SyncPosition(this);
        if (volumeBall != null && !volumeBall.IsDisposed)
            volumeBall.SyncPosition(this);
        if (resizeOverlay != null && resizeOverlay.Visible)
        {
            resizeOverlay.SetBounds(0, 0, W, H);
            resizeOverlay.BringToFront();
        }
#if METROLIST_DEV
        LayoutDebugOverlay(W, topY);
#endif
        M3ModalHostOverlay.LayoutActiveInHost(this, W, H);
        SyncTitleBarBackState();

        Invalidate();
    }

    void PositionTopNotifications(int w, int topY, int topBottom)
    {
        int baseTop = playerWanted ? (topY + Dimensions.Dp(10)) : (topBottom + Dimensions.Dp(10));
        int nextTop = baseTop;
        if (listenTogetherJoinToast != null)
        {
            int toastW = Math.Max(Dimensions.Dp(260), Math.Min(w - Dimensions.Dp(24), Dimensions.Dp(344)));
            int toastH = Dimensions.Dp(108);
            int toastX = (w - toastW) / 2;
            listenTogetherJoinToast.SetBounds(toastX, baseTop, toastW, toastH);
            if (listenTogetherJoinToast.Visible)
            {
                listenTogetherJoinToast.BringToFront();
                nextTop = baseTop + toastH + Dimensions.Dp(8);
            }
        }
        if (undoSnackbar != null)
        {
            int sbW = Math.Max(Dimensions.Dp(220), Math.Min(w - Dimensions.Dp(24), Dimensions.Dp(360)));
            int sbH = undoSnackbar.PreferredHeight;
            int sbX = (w - sbW) / 2;
            undoSnackbar.SetBounds(sbX, nextTop, sbW, sbH);
            if (undoSnackbar.Visible) undoSnackbar.BringToFront();
        }
    }

    void PositionLibrarySearchBoxAt(int rowY)
    {
        if (librarySearchBox == null || list == null) return;
        bool activeViewSearch = (view == ViewKind.Playlists && librarySearchOpen) || (view == ViewKind.Collection && colSearchOpen) || (view == ViewKind.Album && albumSearchOpen);
        bool canShow = activeViewSearch && !playerWanted && !(list.SelectionMode) &&
                       list.EnterAnim >= 0.999f && list.LibrarySearchExpand >= 0.98f &&
                       rowY >= -Dimensions.Dp(4) && rowY + Dimensions.Dp(42) <= list.Height - list.BottomContentPad;
        if (!canShow)
        {
            if (librarySearchBox.Visible) librarySearchBox.Visible = false;
            return;
        }
        int pad = Dimensions.GridScreenPadding;
        int h = Dimensions.Dp(42);
        Rectangle target = new Rectangle(list.Left + pad, list.Top + rowY + Dimensions.Dp(6), Math.Max(140, list.Width - pad * 2), h);
        if (librarySearchBox.Bounds != target) librarySearchBox.Bounds = target;
        if (!librarySearchBox.Visible)
        {
            librarySearchBox.ApplyTheme();
            librarySearchBox.Visible = true;
            librarySearchBox.BringToFront();
        }
    }

    public void PaintHostBackground(Graphics g)
    {
        if (g == null) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (!Theme.DrawCustomBgGdi(g, ClientSize.Width, ClientSize.Height, 0, 0, Theme.Bg))
            g.Clear(Theme.Bg);
        Color topBarBg = GetTopBarBgColor();
        int topY = GetTitleBarHeight();
        if (topBarBg != Theme.Bg)
        {
            using (SolidBrush tb = new SolidBrush(topBarBg))
                g.FillRectangle(tb, 0, topY, ClientSize.Width, Dimensions.TopAppBarHeight);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        PaintHostBackground(e.Graphics);
    }
}
