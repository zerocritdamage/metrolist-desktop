using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

partial class AppWindow
{
    float targetCornerScale;
    int targetCornerLeft, targetCornerTop, targetCornerW, targetCornerH;
    bool cornerResizeDirty;
    long lastCornerResizeTicks;
    Func<float, bool> cornerResizeSub;

    bool IsResizeVisualActive
    {
        get { return isCornerResizing || (resizeOverlay != null && resizeOverlay.IsRevealing); }
    }

    internal static void ComputeAspectResizeTarget(int rawW, int rawH, Rectangle workArea, Size minSize,
        out float newUiScale, out int newW, out int newH)
    {
        float wDp = Dimensions.WindowWidthDp;
        float hDp = Dimensions.WindowHeightDp;
        float projScale = (rawW * wDp + rawH * hDp) / (wDp * wDp + hDp * hDp);
        float minScale = Dimensions.BaseUiScale * 0.70f;
        float maxScale = Math.Min(Dimensions.BaseUiScale * 2.50f,
            Math.Min((workArea.Width - 16f) / wDp, (workArea.Height - 16f) / hDp));
        if (maxScale < minScale) maxScale = minScale;
        newUiScale = Math.Max(minScale, Math.Min(maxScale, projScale));
        newW = Math.Max(minSize.Width, (int)Math.Round(wDp * newUiScale));
        newH = Math.Max(minSize.Height, (int)Math.Round(hDp * newUiScale));
    }

    void LayoutResizePreview()
    {
        int cw = ClientSize.Width, ch = ClientSize.Height;
        if (resizeOverlay != null)
        {
            if (resizeOverlay.Bounds != new Rectangle(0, 0, cw, ch))
                resizeOverlay.SetBounds(0, 0, cw, ch);
            if (!resizeOverlay.Visible)
            {
                resizeOverlay.Visible = true;
                resizeOverlay.BringToFront();
            }
            resizeOverlay.Update();
        }
        if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
            cornerResizeGrip.SyncPosition(this);
    }

    internal void BeginCornerResize()
    {
        if (isCornerResizing) return;
        int cw = ClientSize.Width, ch = ClientSize.Height;

        isCornerResizing = true;
        pendingCornerScale = Dimensions.UiScale;
        targetCornerScale = Dimensions.UiScale;
        targetCornerLeft = Left;
        targetCornerTop = Top;
        targetCornerW = Width;
        targetCornerH = Height;
        cornerResizeDirty = false;
        lastCornerResizeTicks = 0;

        if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
        {
            cornerResizeGrip.Active = true;
            cornerResizeGrip.SyncVisibility(this, true);
        }
        if (volumeBall != null && !volumeBall.IsDisposed)
            volumeBall.SyncVisibility(this, true);

        if (resizeOverlay != null)
        {
            resizeOverlay.SetBounds(0, 0, cw, ch);
            resizeOverlay.BeginPreview();
            resizeOverlay.Update();
        }

        if (cornerResizeSub == null) cornerResizeSub = StepCornerResizeFrame;
        Anim.Subscribe(cornerResizeSub, Anim.RateTier.High);
    }

    internal void UpdateCornerResizePreview(float newUiScale, int left, int top, int w, int h)
    {
        if (!isCornerResizing) return;
        targetCornerScale = newUiScale;
        targetCornerLeft = left;
        targetCornerTop = top;
        targetCornerW = Math.Max(MinimumSize.Width, w);
        targetCornerH = Math.Max(MinimumSize.Height, h);
        cornerResizeDirty = true;

        double minStepMs = Anim.EcoMode ? 16.0 : (Anim.TargetHz >= 100 ? 8.0 : 12.0);
        double elapsedMs = lastCornerResizeTicks == 0
            ? minStepMs
            : (Stopwatch.GetTimestamp() - lastCornerResizeTicks) * 1000.0 / Stopwatch.Frequency;
        if (elapsedMs >= minStepMs)
            FlushPendingCornerResize();
        else
            Anim.Wake();
    }

    bool StepCornerResizeFrame(float dt)
    {
        if (!isCornerResizing || IsDisposed) return false;
        if (cornerResizeDirty)
        {
            FlushPendingCornerResize();
            return true;
        }
        return false;
    }

    void FlushPendingCornerResize()
    {
        cornerResizeDirty = false;
        lastCornerResizeTicks = Stopwatch.GetTimestamp();
        pendingCornerScale = targetCornerScale;
        if (Left != targetCornerLeft || Top != targetCornerTop || Width != targetCornerW || Height != targetCornerH)
            SetWindowBoundsExplicit(targetCornerLeft, targetCornerTop, targetCornerW, targetCornerH);
        LayoutResizePreview();
    }

    internal void EndCornerResize()
    {
        if (!isCornerResizing) return;
        if (cornerResizeSub != null) Anim.Unsubscribe(cornerResizeSub);
        if (cornerResizeDirty) FlushPendingCornerResize();
        isCornerResizing = false;
        float finalScale = pendingCornerScale > 0f ? pendingCornerScale : Dimensions.UiScale;
        int pct = (int)Math.Round((finalScale / Dimensions.BaseUiScale) * 100f);
        if (Dimensions.SetLiveUiScale(finalScale, pct))
        {
            Txt.ClearCaches();
            RefreshScaledUiTree();
        }
        LayoutAll();
        if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
        {
            cornerResizeGrip.Active = false;
            cornerResizeGrip.RefreshScaleAndPosition(this);
        }
        if (volumeBall != null && !volumeBall.IsDisposed)
            volumeBall.RefreshScaleAndPosition(this);
        if (island != null && !island.IsDisposed) island.RefreshScale(this);
        SaveSettings();

        Bitmap revealSnap = (resizeOverlay != null && !resizeOverlay.IsDisposed && resizeOverlay.Visible)
            ? SheetOverlayBase.CaptureBackdrop(this, resizeOverlay)
            : null;
        if (resizeOverlay != null && !resizeOverlay.IsDisposed && revealSnap != null)
        {
            resizeOverlay.BeginReveal(revealSnap, delegate
            {
                if (IsDisposed) return;
                if (volumeBall != null && !volumeBall.IsDisposed)
                    volumeBall.SyncVisibility(this, IsResizeVisualActive);
                InvalidateAllUiControls();
                Update();
                Theme.FlushRetiredFonts();
                Txt.FlushRetiredFonts();
            });
        }
        else
        {
            if (revealSnap != null) { try { revealSnap.Dispose(); } catch { } }
            if (resizeOverlay != null) resizeOverlay.EndPreview();
            if (volumeBall != null && !volumeBall.IsDisposed)
                volumeBall.SyncVisibility(this, false);
            InvalidateAllUiControls();
            Update();
            Theme.FlushRetiredFonts();
            Txt.FlushRetiredFonts();
        }
    }

    internal void ApplyUniformScalePercent(int scalePercent)
    {
        if (resizeOverlay != null && resizeOverlay.Visible) resizeOverlay.EndPreview();
        Rectangle wa = Screen.FromControl(this).WorkingArea;
        float mult = scalePercent <= 0 ? Dimensions.SystemDpiScale : (Math.Max(70, Math.Min(250, scalePercent)) / 100f);
        float wDp = Dimensions.WindowWidthDp;
        float hDp = Dimensions.WindowHeightDp;
        float targetScale = Dimensions.BaseUiScale * mult;
        float minScale = Dimensions.BaseUiScale * 0.70f;
        float maxScale = Math.Min(Dimensions.BaseUiScale * 2.50f, Math.Min((wa.Width - 16f) / wDp, (wa.Height - 16f) / hDp));
        if (maxScale < minScale) maxScale = minScale;
        targetScale = Math.Max(minScale, Math.Min(maxScale, targetScale));

        int nextW = Math.Max(MinimumSize.Width, (int)Math.Round(wDp * targetScale));
        int nextH = Math.Max(MinimumSize.Height, (int)Math.Round(hDp * targetScale));
        int centerX = Left + Width / 2;
        int centerY = Top + Height / 2;
        int nextL = Math.Max(wa.Left, Math.Min(wa.Right - nextW, centerX - nextW / 2));
        int nextT = Math.Max(wa.Top, Math.Min(wa.Bottom - nextH, centerY - nextH / 2));

        bool scaleChanged = Dimensions.SetLiveUiScale(targetScale, scalePercent);
        if (scaleChanged)
        {
            Txt.ClearCaches();
            RefreshScaledUiTree();
        }
        if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
        SetWindowBoundsExplicit(nextL, nextT, nextW, nextH);
        LayoutAll();
        if (island != null && !island.IsDisposed) island.RefreshScale(this);
        if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed) cornerResizeGrip.RefreshScaleAndPosition(this);
        if (volumeBall != null && !volumeBall.IsDisposed) volumeBall.RefreshScaleAndPosition(this);
        InvalidateAllUiControls();
        Update();
        Theme.FlushRetiredFonts();
        Txt.FlushRetiredFonts();
        SaveSettings();
    }

    static void SetControlFontFresh(Control c, Font f)
    {
        if (c == null || c.IsDisposed || f == null) return;
        Font cur = null;
        try { cur = c.Font; } catch { cur = null; }
        if (ReferenceEquals(cur, f)) return;
        bool equalsOld = false;
        if (cur != null)
        {
            try { equalsOld = f.Equals(cur); } catch { equalsOld = true; }
        }
        if (equalsOld) c.Font = null;
        c.Font = f;
    }

    void RefreshScaledUiTree(bool refreshCursors = true)
    {
        SetControlFontFresh(this, Theme.Body);
        SetControlFontFresh(lblView, Theme.BigTitle);
        SetControlFontFresh(lblCount, Theme.Small);
        SetControlFontFresh(btnStatsWrapped, Theme.SmallBold);
        for (int i = 0; i < Controls.Count; i++)
        {
            IUiComponent ui = Controls[i] as IUiComponent;
            if (ui != null) ui.OnScaleChanged();
        }
        if (refreshCursors)
            AppCursors.RefreshAndApply(this, cornerResizeGrip, volumeBall, island, trayMenu);
    }

    void InvalidateAllUiControls()
    {
        if (titleBar != null) titleBar.Invalidate();
        if (lblView != null && lblView.Visible) lblView.Invalidate();
        if (lblCount != null && lblCount.Visible) lblCount.Invalidate();
        if (btnBack != null && btnBack.Visible) btnBack.Invalidate();
        if (btnStatsWrapped != null && btnStatsWrapped.Visible) btnStatsWrapped.Invalidate();
        if (btnTopHistory != null && btnTopHistory.Visible) btnTopHistory.Invalidate();
        if (btnTopTogether != null && btnTopTogether.Visible) btnTopTogether.Invalidate();
        if (btnTopAccount != null && btnTopAccount.Visible) btnTopAccount.Invalidate();
        if (btnTopAdd != null && btnTopAdd.Visible) btnTopAdd.Invalidate();
        if (btnColEdit != null && btnColEdit.Visible) btnColEdit.Invalidate();
        if (btnColMore != null && btnColMore.Visible) btnColMore.Invalidate();
        if (btnColUpload != null && btnColUpload.Visible) btnColUpload.Invalidate();
        if (search != null && search.Visible) search.Invalidate();
        if (librarySearchBox != null && librarySearchBox.Visible) librarySearchBox.Invalidate();
        if (list != null) list.Invalidate();
        if (settingsView != null) settingsView.Invalidate();
        if (floatingNav != null) floatingNav.Invalidate();
        if (selectionTopBar != null && selectionTopBar.Visible) selectionTopBar.Invalidate();
        if (queueSidebar != null) queueSidebar.Invalidate();
        if (equalizerSheet != null && equalizerSheet.Visible) equalizerSheet.Invalidate();
        if (bar != null) bar.Invalidate();
        if (undoSnackbar != null) undoSnackbar.Invalidate();
        if (listenTogetherJoinToast != null) listenTogetherJoinToast.Invalidate();
        if (accountDialog != null && accountDialog.Visible) accountDialog.Invalidate();
        if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed) cornerResizeGrip.RequestRedraw();
        if (volumeBall != null && !volumeBall.IsDisposed) volumeBall.RequestRedraw();
        if (resizeOverlay != null && resizeOverlay.Visible) resizeOverlay.Invalidate();
        Invalidate();
    }

    internal void HydratePluginThemeUi(bool fontChanged, bool bgChanged)
    {
        if (!IsHandleCreated || IsDisposed || (!fontChanged && !bgChanged)) return;
        if (fontChanged)
        {
            Txt.ClearCaches();
            Direct2DTextRenderer.TrimCache();
            RefreshScaledUiTree(false);
            LayoutAll();
            if (bar != null) bar.NotifyUnderlayDirty();
            if (island != null && !island.IsDisposed) island.RefreshScale(this);
            InvalidateAllUiControls();
        }
        else
        {
            if (bar != null) bar.NotifyUnderlayDirty();
            InvalidateAllUiControls();
        }
        if (pluginApplyOverlay == null || !pluginApplyOverlay.Visible)
            Update();
    }

    internal void ApplyActivePluginTheme(bool refreshUi)
    {
        Metrolist.Plugins.PluginThemeOverrides ov = PluginManager.GetActiveThemeOverrides();
        string fam = ov != null ? (ov.FontFamily ?? "") : "";
        float sc = (ov != null && ov.FontScale > 0.1f) ? ov.FontScale : 1.0f;
        string bgPath = ov != null ? (ov.BackgroundImagePath ?? "") : "";
        float bgOp = ov != null ? ov.BackgroundOpacity : 0.25f;
        int bgBlur = ov != null ? ov.BackgroundBlur : 2;
        bool fontChanged = Theme.SetCustomFont(fam, sc);
        bool bgChanged = Theme.SetCustomBackground(bgPath, bgOp, bgBlur);
        if ((fontChanged || bgChanged) && refreshUi)
            HydratePluginThemeUi(fontChanged, bgChanged);
    }

    internal void ResetWindowSize()
    {
        ApplyUniformScalePercent(0);
        Rectangle wa = Screen.FromControl(this).WorkingArea;
        Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2), wa.Top + Math.Max(0, (wa.Height - Height) / 2));
    }
}
