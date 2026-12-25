using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{    // ===============================================================
    //  Window chrome & closing
    // ===============================================================
    const int WM_HOTKEY = 0x0312;
    const int HotKeyToggleIslandLock = 0x4D4C;
    const uint MOD_CONTROL = 0x0002u;
    const uint MOD_SHIFT = 0x0004u;
    const uint MOD_NOREPEAT = 0x4000u;

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    struct Win32Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct Win32MinMaxInfo
    {
        public Win32Point ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Win32WindowPos
    {
        public IntPtr hwnd, hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }

    bool islandHotKeyRegistered = false;
    bool initialWindowCloaked = false;
    bool initialFramePresented = false;

    void UncloakInitialWindow()
    {
        initialFramePresented = true;
        if (!initialWindowCloaked) return;
        initialWindowCloaked = false;
        if (IsHandleCreated) Gfx.SetWindowCloaked(Handle, false);
    }

    void RegisterIslandLockHotKey()
    {
        if (islandHotKeyRegistered || !IsHandleCreated) return;
        try { islandHotKeyRegistered = Util.RegisterHotKey(Handle, HotKeyToggleIslandLock, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, (uint)Keys.L); }
        catch { islandHotKeyRegistered = false; }
    }

    void UnregisterIslandLockHotKey()
    {
        if (!islandHotKeyRegistered || !IsHandleCreated) return;
        try { Util.UnregisterHotKey(Handle, HotKeyToggleIslandLock); } catch { }
        islandHotKeyRegistered = false;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Gfx.ApplyWindowChrome(Handle, !Theme.LightMode);
        if (!initialFramePresented && !launchMinimizedArg)
        {
            initialWindowCloaked = true;
            Gfx.SetWindowCloaked(Handle, true);
        }
        ApplyScreenCaptureProtection();
        RegisterIslandLockHotKey();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Bg);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0083 && m.WParam != IntPtr.Zero) // WM_NCCALCSIZE: keep 100% borderless client area under WS_CAPTION | WS_THICKFRAME
        {
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == 0x0084) // WM_NCHITTEST: route to custom titlebar drag & fixed-aspect corner resize grip
        {
            m.Result = new IntPtr(1); // HTCLIENT
            return;
        }
        if (m.Msg == 0x00A3) // WM_NCLBUTTONDBLCLK: block titlebar double-click maximize
        {
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == 0x0112) // WM_SYSCOMMAND -> block SC_MAXIMIZE & SC_SIZE
        {
            int sc = m.WParam.ToInt32() & 0xFFF0;
            if (sc == 0xF030 || sc == 0xF000)
                return;
        }
        if (m.Msg == 0x0024 && !allowingExplicitResize &&
            desiredWindowSize.Width > 0 && desiredWindowSize.Height > 0 &&
            m.LParam != IntPtr.Zero) // WM_GETMINMAXINFO: lock min/max track size to portrait window size
        {
            base.WndProc(ref m);
            Win32MinMaxInfo mmi = (Win32MinMaxInfo)Marshal.PtrToStructure(m.LParam, typeof(Win32MinMaxInfo));
            mmi.ptMinTrackSize.X = desiredWindowSize.Width;
            mmi.ptMinTrackSize.Y = desiredWindowSize.Height;
            mmi.ptMaxTrackSize.X = desiredWindowSize.Width;
            mmi.ptMaxTrackSize.Y = desiredWindowSize.Height;
            mmi.ptMaxSize.X = desiredWindowSize.Width;
            mmi.ptMaxSize.Y = desiredWindowSize.Height;
            Marshal.StructureToPtr(mmi, m.LParam, false);
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == 0x0046 && !allowingExplicitResize &&
            desiredWindowSize.Width > 0 && desiredWindowSize.Height > 0 &&
            m.LParam != IntPtr.Zero) // WM_WINDOWPOSCHANGING: block OS Aero Snap resizing while visible
        {
            Win32WindowPos wp = (Win32WindowPos)Marshal.PtrToStructure(m.LParam, typeof(Win32WindowPos));
            if ((wp.flags & 0x0001u) == 0 && (wp.flags & 0x0080u) == 0 &&
                wp.x > -10000 && wp.y > -10000 && wp.cx > 200 && wp.cy > 200 &&
                !IsIconic(Handle))
            {
                if (wp.cx != desiredWindowSize.Width || wp.cy != desiredWindowSize.Height)
                {
                    wp.cx = desiredWindowSize.Width;
                    wp.cy = desiredWindowSize.Height;
                    Marshal.StructureToPtr(wp, m.LParam, false);
                }
            }
        }
        if (m.Msg == 0x0047) // WM_WINDOWPOSCHANGED
        {
            if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
                cornerResizeGrip.SyncPosition(this);
            if (!isCornerResizing && volumeBall != null && !volumeBall.IsDisposed)
                volumeBall.SyncPosition(this);
        }
        if (m.Msg == 0x02E0) // WM_DPICHANGED
        {
            int newDpiX = m.WParam.ToInt32() & 0xFFFF;
            if (newDpiX >= 72 && newDpiX <= 480)
            {
                float newScale = Math.Max(0.75f, Math.Min(3.0f, newDpiX / 96f));
                if (Dimensions.UserScalePercent == 0 &&
                    Math.Abs(newScale - Dimensions.SystemDpiScale) > 0.08f)
                {
                    Dimensions.SystemDpiScale = newScale;
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            if (!IsDisposed) ApplyUniformScalePercent(0);
                        }));
                    }
                    catch { }
                }
            }
        }
        if (taskbarThumbBar != null && IsHandleCreated)
        {
            bool hasTr = cur != null;
            bool playing = expectPlaying && hasTr;
            bool liked = hasTr && IsLiked(cur);
            if (taskbarThumbBar.HandleWndProc(ref m, Handle, playing, hasTr, liked))
                return;
        }
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotKeyToggleIslandLock)
        {
            dynamicIslandMouseLock = !dynamicIslandMouseLock;
            SyncDynamicIsland();
            SaveSettings();
            if (view == ViewKind.Settings && settingsSub == SettingsSub.IslandTray) RefreshSettings();
            if (Visible && WindowState != FormWindowState.Minimized && undoSnackbar != null)
                undoSnackbar.ShowMessage(dynamicIslandMouseLock ? "Dynamic Island mouse locked" : "Dynamic Island mouse unlocked", null, 2200);
            m.Result = IntPtr.Zero;
            return;
        }
        if (mediaControls != null && mediaControls.HandleWndProc(ref m))
            return;
        base.WndProc(ref m);
    }

    bool IsTypingText()
    {
        if (search != null && search.InputFocused) return true;
        if (songEditSheet != null && songEditSheet.Visible) return true;
        if (playlistChooser != null && playlistChooser.Visible) return true;
        Control c = ActiveControl;
        while (c is ContainerControl)
        {
            Control inner = ((ContainerControl)c).ActiveControl;
            if (inner == null || inner == c) break;
            c = inner;
        }
        return c is TextBoxBase;
    }

    bool IsSubRouteView()
    {
        return view == ViewKind.Artist || view == ViewKind.ArtistItems || view == ViewKind.Album ||
               view == ViewKind.Browse || view == ViewKind.Collection ||
               view == ViewKind.History || view == ViewKind.Stats || view == ViewKind.Explore ||
               view == ViewKind.Settings || view == ViewKind.Offline ||
               view == ViewKind.ListenTogether;
    }

    bool HasOpenOverlayComponent()
    {
        for (int i = 0; i < Controls.Count; i++)
        {
            IOverlayComponent ov = Controls[i] as IOverlayComponent;
            if (ov != null && ov.IsOpen) return true;
        }
        return false;
    }

    bool HandleTopOverlayEscape()
    {
        for (int i = 0; i < Controls.Count; i++)
        {
            IOverlayComponent ov = Controls[i] as IOverlayComponent;
            if (ov != null && ov.IsOpen && ov.HandleEscape()) return true;
        }
        return false;
    }

    internal bool CanGoBack()
    {
        if (HasOpenOverlayComponent()) return true;
        if (list != null && list.SelectionMode) return true;
        if (queueOpen) return true;
        if (playerWanted) return true;
        if (view == ViewKind.Playlists && librarySearchOpen) return true;
        if (view == ViewKind.Collection && (colSearchOpen || colReorderMode)) return true;
        return view != ViewKind.Home;
    }

    internal bool PerformBackStep()
    {
        bool handled = false;
        if (HandleTopOverlayEscape()) { handled = true; }
        else if (list != null && list.SelectionMode) { list.ClearSelection(); handled = true; }
        else if (queueOpen) { ToggleQueueSidebar(); handled = true; }
        else if (playerWanted)
        {
            if (playerView != null && playerView.HasActiveOverlay) playerView.CloseOverlay();
            else HidePlayer();
            handled = true;
        }
        else if (view == ViewKind.Playlists && librarySearchOpen) { ToggleLibrarySearch(false); handled = true; }
        else if (IsSubRouteView() || (view == ViewKind.Settings && settingsSub != SettingsSub.Root)) { GoBack(); handled = true; }
        else if (view != ViewKind.Home) { backView = ViewKind.Home; SetView(ViewKind.Home); handled = true; }

        SyncTitleBarBackState();
        return handled;
    }

    void SyncTitleBarBackState()
    {
        if (titleBar != null && !titleBar.IsDisposed)
            titleBar.BackEnabled = CanGoBack();
    }

    sealed class BackMouseMessageFilter : IMessageFilter
    {
        const int WM_XBUTTONDOWN = 0x020B;
        const int WM_XBUTTONUP = 0x020C;
        const int WM_MOUSEHWHEEL = 0x020E;
        const int WM_APPCOMMAND = 0x0319;
        const int XBUTTON1 = 0x0001;
        const int APPCOMMAND_BROWSER_BACKWARD = 1;

        readonly AppWindow host;

        public BackMouseMessageFilter(AppWindow host)
        {
            this.host = host;
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (host == null || host.IsDisposed || !host.Visible) return false;
            if (m.Msg != WM_XBUTTONDOWN && m.Msg != WM_XBUTTONUP && m.Msg != WM_MOUSEHWHEEL && m.Msg != WM_APPCOMMAND)
                return false;

            if (m.Msg == WM_MOUSEHWHEEL)
            {
                Point scrPt = m.LParam != IntPtr.Zero
                    ? new Point((short)(m.LParam.ToInt32() & 0xFFFF), (short)((m.LParam.ToInt32() >> 16) & 0xFFFF))
                    : Cursor.Position;
                Control curCtrl = host;
                while (curCtrl != null)
                {
                    Control next = curCtrl.GetChildAtPoint(curCtrl.PointToClient(scrPt),
                        GetChildAtPointSkip.Invisible | GetChildAtPointSkip.Disabled | GetChildAtPointSkip.Transparent);
                    if (next == null || next == curCtrl) break;
                    curCtrl = next;
                }
                TrackList tl = curCtrl as TrackList;
                if (tl != null && tl.Visible && tl.Handle != m.HWnd)
                {
                    int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                    if (delta != 0 && tl.ScrollHorizWheelDelta(delta, tl.PointToClient(scrPt)))
                        return true;
                }
                return false;
            }

            Control ctrl = Control.FromChildHandle(m.HWnd);
            if (ctrl == null || ctrl.FindForm() != host) return false;

            if (m.Msg == WM_XBUTTONDOWN)
            {
                int btn = (int)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                if (btn == XBUTTON1)
                {
                    if (host.CanGoBack()) host.PerformBackStep();
                    return true;
                }
                return false;
            }
            if (m.Msg == WM_XBUTTONUP)
            {
                int btn = (int)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                return btn == XBUTTON1;
            }
            if (m.Msg == WM_APPCOMMAND)
            {
                int cmd = (int)((m.LParam.ToInt64() >> 16) & 0x0FFF);
                if (cmd == APPCOMMAND_BROWSER_BACKWARD)
                {
                    if (host.CanGoBack()) host.PerformBackStep();
                    return true;
                }
                if (host.mediaControls == null || !host.mediaControls.IsSmtcActive)
                {
                    if (cmd == 14 && host.cur != null) { host.TogglePlay(); return true; } // PLAY_PAUSE
                    if (cmd == 11) { host.Advance(false); return true; } // NEXTTRACK
                    if (cmd == 12) { host.Prev(); return true; } // PREVIOUSTRACK
                    if (cmd == 13 && host.cur != null && host.expectPlaying) { host.TogglePlay(); return true; } // STOP
                    if (cmd == 46 && host.cur != null && !host.expectPlaying) { host.TogglePlay(); return true; } // PLAY
                    if (cmd == 47 && host.cur != null && host.expectPlaying) { host.TogglePlay(); return true; } // PAUSE
                }
            }
            return false;
        }
    }

    sealed class ResizeBorderMessageFilter : IMessageFilter
    {
        const int WM_SETCURSOR = 0x0020;
        const int WM_MOUSEMOVE = 0x0200;
        const int WM_LBUTTONDOWN = 0x0201;
        const int WM_LBUTTONUP = 0x0202;
        const int WM_CAPTURECHANGED = 0x0215;

        const int EdgeRight = 2;
        const int EdgeBottom = 8;
        const int IDC_SIZENWSE = 32642;

        [DllImport("user32.dll")]
        static extern IntPtr SetCapture(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern IntPtr LoadCursor(IntPtr hInstance, int lpCursorName);

        [DllImport("user32.dll")]
        static extern IntPtr SetCursor(IntPtr hCursor);

        readonly AppWindow host;
        int dragEdge = 0;
        int anchorX = 0, anchorY = 0;
        Rectangle dragScreenWa;

        public ResizeBorderMessageFilter(AppWindow host)
        {
            this.host = host;
        }

        // Exact bottom-right corner triangle only: no straight-edge or other-corner stretching.
        internal int HitResizeEdge(Point clientPt)
        {
            if (host == null || host.IsDisposed || !host.Visible) return 0;
            if (host.WindowState != FormWindowState.Normal) return 0;
            int w = host.ClientSize.Width;
            int h = host.ClientSize.Height;
            if (w <= 0 || h <= 0) return 0;
            if (clientPt.X < 0 || clientPt.Y < 0 || clientPt.X >= w || clientPt.Y >= h) return 0;

            int grip = Math.Max(8, Dimensions.Dp(9));
            int dx = w - 1 - clientPt.X;
            int dy = h - 1 - clientPt.Y;
            if (dx >= 0 && dy >= 0 && (dx + dy) <= grip)
                return EdgeRight | EdgeBottom;

            return 0;
        }

        static bool ApplyResizeCursor(int edge)
        {
            if (edge != (EdgeRight | EdgeBottom)) return false;
            try
            {
                IntPtr hCur = LoadCursor(IntPtr.Zero, IDC_SIZENWSE);
                if (hCur != IntPtr.Zero) SetCursor(hCur);
            }
            catch { }
            return true;
        }

        bool BelongsToHost(IntPtr hWnd)
        {
            if (host == null || host.IsDisposed || !host.Visible || hWnd == IntPtr.Zero) return false;
            if (hWnd == host.Handle) return true;
            Control ctrl = Control.FromChildHandle(hWnd);
            return ctrl != null && ctrl.FindForm() == host;
        }

        void EndDrag(bool finalize)
        {
            dragEdge = 0;
            try { Util.ReleaseCapture(); } catch { }
            if (finalize && host != null && !host.IsDisposed)
                host.EndCornerResize();
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (host == null || host.IsDisposed || !host.Visible)
            {
                dragEdge = 0;
                return false;
            }

            if (dragEdge != 0)
            {
                if (m.Msg == WM_MOUSEMOVE)
                {
                    if ((Control.MouseButtons & MouseButtons.Left) == 0)
                    {
                        EndDrag(true);
                        return false;
                    }

                    Point cur = Cursor.Position;
                    float newUiScale;
                    int newW, newH;
                    AppWindow.ComputeAspectResizeTarget(cur.X - anchorX, cur.Y - anchorY, dragScreenWa, host.MinimumSize, out newUiScale, out newW, out newH);
                    if (newW != host.Width || newH != host.Height)
                        host.UpdateCornerResizePreview(newUiScale, anchorX, anchorY, newW, newH);
                    ApplyResizeCursor(dragEdge);
                    return true;
                }
                if (m.Msg == WM_LBUTTONUP)
                {
                    EndDrag(true);
                    return true;
                }
                if (m.Msg == WM_CAPTURECHANGED)
                {
                    EndDrag(true);
                    return false;
                }
                if (m.Msg == WM_SETCURSOR)
                {
                    return ApplyResizeCursor(dragEdge);
                }
                return false;
            }

            if (m.Msg == WM_SETCURSOR)
            {
                if ((Control.MouseButtons & MouseButtons.Left) != 0) return false;
                if (!BelongsToHost(m.HWnd)) return false;
                Point cp = host.PointToClient(Cursor.Position);
                int edge = HitResizeEdge(cp);
                if (edge != 0) return ApplyResizeCursor(edge);
                return false;
            }

            if (m.Msg == WM_LBUTTONDOWN)
            {
                if (!BelongsToHost(m.HWnd)) return false;
                if (host.volumeBall != null && !host.volumeBall.IsDisposed)
                    host.volumeBall.CollapseIfExpanded();
                Point cp = host.PointToClient(Cursor.Position);
                int edge = HitResizeEdge(cp);
                if (edge != 0)
                {
                    dragEdge = edge;
                    Rectangle b = host.Bounds;
                    anchorX = b.Left;
                    anchorY = b.Top;
                    dragScreenWa = Screen.FromRectangle(b).WorkingArea;
                    try { SetCapture(host.Handle); } catch { }
                    ApplyResizeCursor(edge);
                    host.BeginCornerResize();
                    return true;
                }
            }
            return false;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (wrappedOverlay != null && wrappedOverlay.Visible)
        {
            if (keyData == Keys.Left) { wrappedOverlay.StepSlide(-1); return true; }
            if (keyData == Keys.Right) { wrappedOverlay.StepSlide(1); return true; }
            if (keyData == Keys.Space) { wrappedOverlay.ToggleAutoPlay(); return true; }
            if (keyData == Keys.M) { wrappedOverlay.ToggleSoundtrackMute(); return true; }
        }
        if (keyData == Keys.Escape)
        {
            if (PerformBackStep()) return true;
        }
        else if (keyData == Keys.Space)
        {
            if (!IsTypingText())
            {
                TogglePlay();
                return true;
            }
        }
        else if (keyData == (Keys.Control | Keys.K) || keyData == (Keys.Control | Keys.F))
        {
            if (view != ViewKind.Search)
            {
                HidePlayer();
                SetView(ViewKind.Search);
            }
            else if (playerWanted)
            {
                HidePlayer();
            }
            if (search != null && search.Visible) search.FocusInput();
            return true;
        }
        else if (keyData == (Keys.Control | Keys.Left))
        {
            Prev();
            return true;
        }
        else if (keyData == (Keys.Control | Keys.Right))
        {
            Advance(false);
            return true;
        }
        else if (keyData == (Keys.Control | Keys.Up))
        {
            SetVolume(volume + 5);
            return true;
        }
        else if (keyData == (Keys.Control | Keys.Down))
        {
            SetVolume(volume - 5);
            return true;
        }
        else if (keyData == Keys.Apps || keyData == (Keys.Shift | Keys.F10))
        {
            if (cur != null)
            {
                OpenTrackDrawer(cur);
                return true;
            }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    void OnClosing(object sender, FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && !exiting)
        {
            if (closeAction == 1)
            {
                e.Cancel = true;
                MinimizeToTray();
                return;
            }
            if (closeAction != 2)
            {
                e.Cancel = true;
                ShowCloseConfirmOverlay();
                return;
            }
            exiting = true;
        }
        if (skipSaveOnExit) return;
        SaveSettings();
        SavePlaybackSession(true);
        SavePlaylists();
        SaveCache();
        SaveOnline();
        PluginManager.UnloadAll();
        AsyncTextFileWriter.FlushAll(1500);
    }
}
