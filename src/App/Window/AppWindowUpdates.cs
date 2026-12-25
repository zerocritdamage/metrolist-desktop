using System;
using System.Drawing;
using System.Windows.Forms;

// AppWindow wiring for the in-app updater screen, update-available modal, and post-update What's New sheet.
partial class AppWindow
{
    AppUpdateOverlay EnsureAppUpdateOverlay()
    {
        if (appUpdateOverlay == null)
        {
            appUpdateOverlay = new AppUpdateOverlay();
            appUpdateOverlay.OnReleaseChecked = delegate(AppUpdateReleaseInfo info)
            {
                if (info == null) return;
                if (info.CheckedAtUtc > lastUpdateCheckUtc)
                    lastUpdateCheckUtc = info.CheckedAtUtc;
                pendingUpdateInfo = info.IsUpdateAvailable ? info : null;
                SaveSettings();
                if (view == ViewKind.Settings && settingsSub == SettingsSub.About)
                    RefreshSettings();
            };
            appUpdateOverlay.OnDismissed = delegate
            {
                LayoutAll();
                SyncTitleBarBackState();
            };
            appUpdateOverlay.OnRestartRequested = delegate
            {
                exiting = true;
                Close();
                Application.Exit();
            };
            Controls.Add(appUpdateOverlay);
        }
        return appUpdateOverlay;
    }

    UpdateAvailableOverlay EnsureUpdateAvailableOverlay()
    {
        if (updateAvailableOverlay == null)
        {
            updateAvailableOverlay = new UpdateAvailableOverlay();
            updateAvailableOverlay.OnUpdateClicked = delegate(AppUpdateReleaseInfo info)
            {
                OpenAppUpdateScreen(info, true);
            };
            updateAvailableOverlay.OnDismissed = delegate
            {
                SyncTitleBarBackState();
            };
            Controls.Add(updateAvailableOverlay);
        }
        return updateAvailableOverlay;
    }

    WhatsNewSheetOverlay EnsureWhatsNewSheet()
    {
        if (whatsNewSheet == null)
        {
            whatsNewSheet = new WhatsNewSheetOverlay();
            whatsNewSheet.OnDismissed = delegate
            {
                SyncTitleBarBackState();
            };
            Controls.Add(whatsNewSheet);
        }
        return whatsNewSheet;
    }

    internal void OpenAppUpdateScreen(AppUpdateReleaseInfo preloaded, bool autoStartDownload)
    {
        HidePlayer();
        if (queueOpen) ToggleQueueSidebar();
        AppUpdateOverlay ov = EnsureAppUpdateOverlay();
        int topY = GetTitleBarHeight();
        int W = ClientSize.Width;
        int appH = Math.Max(1, ClientSize.Height - topY);
        ov.SetBounds(0, topY, W, appH);
        bool showBarNow = !playerWanted && !playerAnimating && cur != null;
        int miniH = showBarNow ? Dimensions.MiniPlayerHeight : 0;
        int miniGap = showBarNow ? Dimensions.Dp(6) : 0;
        ov.BottomContentPad = showBarNow ? (miniH + miniGap + Dimensions.Dp(8)) : 0;
        ov.OpenScreen(preloaded, lastUpdateCheckUtc, autoStartDownload);
        LayoutAll();
        SyncTitleBarBackState();
    }

    bool TryShowPendingWhatsNew()
    {
        if (IsDisposed || !Visible || WindowState == FormWindowState.Minimized) return false;
        if (startupSplash != null && startupSplash.IsActive) return false;
        if (HasOpenOverlayComponent()) return false;
        string ver, body;
        if (!UpdatesDialog.TryConsumePendingWhatsNew(out ver, out body)) return false;
        EnsureWhatsNewSheet().ShowWhatsNew(this, ver, body);
        LayoutAll();
        SyncTitleBarBackState();
        return true;
    }

    void CheckForUpdatesSilentlyOnStartup()
    {
        if (startupUpdateChecked || IsDisposed) return;
        startupUpdateChecked = true;
        UpdatesDialog.FetchLatestReleaseAsync(delegate(AppUpdateReleaseInfo info, string err)
        {
            if (info == null || !string.IsNullOrEmpty(err) || IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (info.CheckedAtUtc > lastUpdateCheckUtc)
                        lastUpdateCheckUtc = info.CheckedAtUtc;
                    pendingUpdateInfo = info.IsUpdateAvailable ? info : null;
                    SaveSettings();
                    if (view == ViewKind.Settings && settingsSub == SettingsSub.About)
                        RefreshSettings();
                    if (info.IsUpdateAvailable && Visible && WindowState != FormWindowState.Minimized &&
                        (startupSplash == null || !startupSplash.IsActive) && !HasOpenOverlayComponent())
                    {
                        EnsureUpdateAvailableOverlay().ShowUpdateModal(this, info);
                        LayoutAll();
                    }
                }));
            }
            catch { }
        });
    }
}
