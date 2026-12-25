using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class TaskbarThumbBar : IDisposable
{
    public const int WM_COMMAND = 0x0111;
    public const int THBN_CLICKED = 0x1800;

    public const uint IdPrev = 1001;
    public const uint IdPlayPause = 1002;
    public const uint IdNext = 1003;
    public const uint IdLike = 1004;

    const uint THB_ICON = 0x00000002;
    const uint THB_TOOLTIP = 0x00000004;
    const uint THB_FLAGS = 0x00000008;

    const uint THBF_ENABLED = 0x00000000;
    const uint THBF_DISABLED = 0x00000001;

    public static readonly int TaskbarButtonCreatedMessage = RegisterTaskbarCreatedMsg();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int RegisterWindowMessage(string lpString);

    static int RegisterTaskbarCreatedMsg()
    {
        try { return RegisterWindowMessage("TaskbarButtonCreated"); }
        catch { return 0; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct THUMBBUTTON
    {
        public uint dwMask;
        public uint iId;
        public uint iBitmap;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szTip;
        public uint dwFlags;
    }

    [ComImport]
    [Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList3
    {
        [PreserveSig] int HrInit();
        [PreserveSig] int AddTab(IntPtr hwnd);
        [PreserveSig] int DeleteTab(IntPtr hwnd);
        [PreserveSig] int ActivateTab(IntPtr hwnd);
        [PreserveSig] int SetActiveAlt(IntPtr hwnd);
        [PreserveSig] int MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fFullscreen);
        [PreserveSig] int SetProgressValue(IntPtr hwnd, ulong ullCompleted, ulong ullTotal);
        [PreserveSig] int SetProgressState(IntPtr hwnd, int tbpFlags);
        [PreserveSig] int RegisterTab(IntPtr hwndTab, IntPtr hwndMDI);
        [PreserveSig] int UnregisterTab(IntPtr hwndTab);
        [PreserveSig] int SetTabOrder(IntPtr hwndTab, IntPtr hwndInsertBefore);
        [PreserveSig] int SetTabActive(IntPtr hwndTab, IntPtr hwndMDI, uint dwReserved);
        [PreserveSig] int ThumbBarAddButtons(IntPtr hwnd, uint cButtons, [MarshalAs(UnmanagedType.LPArray)] THUMBBUTTON[] pButtons);
        [PreserveSig] int ThumbBarUpdateButtons(IntPtr hwnd, uint cButtons, [MarshalAs(UnmanagedType.LPArray)] THUMBBUTTON[] pButtons);
        [PreserveSig] int ThumbBarSetImageList(IntPtr hwnd, IntPtr himl);
        [PreserveSig] int SetOverlayIcon(IntPtr hwnd, IntPtr hIcon, [MarshalAs(UnmanagedType.LPWStr)] string pszDescription);
        [PreserveSig] int SetThumbnailTooltip(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string pszTip);
        [PreserveSig] int SetThumbnailClip(IntPtr hwnd, IntPtr prcClip);
    }

    [ComImport]
    [Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    [ClassInterface(ClassInterfaceType.None)]
    class TaskbarList { }

    public Action OnPrev;
    public Action OnPlayPause;
    public Action OnNext;
    public Action OnLike;

    ITaskbarList3 taskbar;
    IntPtr attachedHwnd = IntPtr.Zero;
    bool attached = false;
    bool disposed = false;

    bool lastPlaying = false;
    bool lastHasTrack = false;
    bool lastLiked = false;

    IntPtr icoPrev = IntPtr.Zero;
    IntPtr icoPlay = IntPtr.Zero;
    IntPtr icoPause = IntPtr.Zero;
    IntPtr icoNext = IntPtr.Zero;
    IntPtr icoHeartOutline = IntPtr.Zero;
    IntPtr icoHeartFilled = IntPtr.Zero;

    public TaskbarThumbBar()
    {
        EnsureIcons();
    }

    void EnsureIcons()
    {
        Color monoCol = Color.FromArgb(236, 236, 242);
        Color likeCol = Color.FromArgb(255, 107, 122);

        if (icoPrev == IntPtr.Zero) icoPrev = CreateVectorIcon(delegate(Graphics g) { DrawSkipIcon(g, false, monoCol); });
        if (icoPlay == IntPtr.Zero) icoPlay = CreateVectorIcon(delegate(Graphics g) { DrawPlayIcon(g, monoCol); });
        if (icoPause == IntPtr.Zero) icoPause = CreateVectorIcon(delegate(Graphics g) { DrawPauseIcon(g, monoCol); });
        if (icoNext == IntPtr.Zero) icoNext = CreateVectorIcon(delegate(Graphics g) { DrawSkipIcon(g, true, monoCol); });
        if (icoHeartOutline == IntPtr.Zero) icoHeartOutline = CreateVectorIcon(delegate(Graphics g) { DrawHeartIcon(g, false, monoCol); });
        if (icoHeartFilled == IntPtr.Zero) icoHeartFilled = CreateVectorIcon(delegate(Graphics g) { DrawHeartIcon(g, true, likeCol); });
    }

    static IntPtr CreateVectorIcon(Action<Graphics> paint)
    {
        try
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    paint(g);
                }
                return bmp.GetHicon();
            }
        }
        catch { return IntPtr.Zero; }
    }

    static void DrawSkipIcon(Graphics g, bool next, Color col)
    {
        using (SolidBrush sb = new SolidBrush(col))
        using (Pen p = new Pen(col, 2.8f))
        {
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            if (next)
            {
                PointF[] tri = new PointF[]
                {
                    new PointF(7.5f, 8.0f),
                    new PointF(20.0f, 16.0f),
                    new PointF(7.5f, 24.0f)
                };
                g.FillPolygon(sb, tri);
                g.DrawLine(p, 23.0f, 8.8f, 23.0f, 23.2f);
            }
            else
            {
                PointF[] tri = new PointF[]
                {
                    new PointF(24.5f, 8.0f),
                    new PointF(12.0f, 16.0f),
                    new PointF(24.5f, 24.0f)
                };
                g.FillPolygon(sb, tri);
                g.DrawLine(p, 9.0f, 8.8f, 9.0f, 23.2f);
            }
        }
    }

    static void DrawPlayIcon(Graphics g, Color col)
    {
        using (SolidBrush sb = new SolidBrush(col))
        {
            PointF[] tri = new PointF[]
            {
                new PointF(10.5f, 7.2f),
                new PointF(24.5f, 16.0f),
                new PointF(10.5f, 24.8f)
            };
            g.FillPolygon(sb, tri);
        }
    }

    static void DrawPauseIcon(Graphics g, Color col)
    {
        using (SolidBrush sb = new SolidBrush(col))
        using (GraphicsPath p1 = Gfx.RoundF(new RectangleF(8.8f, 7.8f, 4.8f, 16.4f), 2.0f))
        using (GraphicsPath p2 = Gfx.RoundF(new RectangleF(18.4f, 7.8f, 4.8f, 16.4f), 2.0f))
        {
            g.FillPath(sb, p1);
            g.FillPath(sb, p2);
        }
    }

    static void DrawHeartIcon(Graphics g, bool filled, Color col)
    {
        using (GraphicsPath hp = new GraphicsPath())
        {
            hp.AddBezier(16.0f, 25.0f, 16.0f, 25.0f, 6.2f, 18.6f, 6.2f, 12.2f);
            hp.AddBezier(6.2f, 12.2f, 6.2f, 8.4f, 9.4f, 6.8f, 12.4f, 6.8f);
            hp.AddBezier(12.4f, 6.8f, 14.5f, 6.8f, 15.6f, 8.3f, 16.0f, 9.5f);
            hp.AddBezier(16.0f, 9.5f, 16.4f, 8.3f, 17.5f, 6.8f, 19.6f, 6.8f);
            hp.AddBezier(19.6f, 6.8f, 22.6f, 6.8f, 25.8f, 8.4f, 25.8f, 12.2f);
            hp.AddBezier(25.8f, 12.2f, 25.8f, 18.6f, 16.0f, 25.0f, 16.0f, 25.0f);
            hp.CloseFigure();

            if (filled)
            {
                using (SolidBrush sb = new SolidBrush(col))
                    g.FillPath(sb, hp);
            }
            else
            {
                using (Pen p = new Pen(col, 2.3f))
                {
                    p.LineJoin = LineJoin.Round;
                    g.DrawPath(p, hp);
                }
            }
        }
    }

    bool EnsureTaskbarCom()
    {
        if (disposed) return false;
        if (taskbar != null) return true;
        try
        {
            ITaskbarList3 inst = (ITaskbarList3)new TaskbarList();
            int hr = inst.HrInit();
            if (hr < 0)
            {
                try { Marshal.ReleaseComObject(inst); } catch { }
                return false;
            }
            taskbar = inst;
            return true;
        }
        catch { return false; }
    }

    THUMBBUTTON[] BuildButtons(bool playing, bool hasTrack, bool liked)
    {
        uint trackFlags = hasTrack ? THBF_ENABLED : THBF_DISABLED;
        THUMBBUTTON[] btns = new THUMBBUTTON[4];

        btns[0] = new THUMBBUTTON
        {
            dwMask = THB_ICON | THB_TOOLTIP | THB_FLAGS,
            iId = IdPrev,
            hIcon = icoPrev,
            szTip = "Previous",
            dwFlags = trackFlags
        };
        btns[1] = new THUMBBUTTON
        {
            dwMask = THB_ICON | THB_TOOLTIP | THB_FLAGS,
            iId = IdPlayPause,
            hIcon = playing ? icoPause : icoPlay,
            szTip = playing ? "Pause" : "Play",
            dwFlags = trackFlags
        };
        btns[2] = new THUMBBUTTON
        {
            dwMask = THB_ICON | THB_TOOLTIP | THB_FLAGS,
            iId = IdNext,
            hIcon = icoNext,
            szTip = "Next",
            dwFlags = trackFlags
        };
        btns[3] = new THUMBBUTTON
        {
            dwMask = THB_ICON | THB_TOOLTIP | THB_FLAGS,
            iId = IdLike,
            hIcon = liked ? icoHeartFilled : icoHeartOutline,
            szTip = liked ? "Remove like" : "Like",
            dwFlags = trackFlags
        };

        return btns;
    }

    public void Attach(IntPtr hwnd, bool playing, bool hasTrack, bool liked, bool forceReadd)
    {
        if (disposed || hwnd == IntPtr.Zero) return;
        EnsureIcons();
        if (!EnsureTaskbarCom()) return;

        if (forceReadd || !attached || attachedHwnd != hwnd)
        {
            try
            {
                THUMBBUTTON[] btns = BuildButtons(playing, hasTrack, liked);
                int hr = taskbar.ThumbBarAddButtons(hwnd, (uint)btns.Length, btns);
                if (hr >= 0)
                {
                    attached = true;
                    attachedHwnd = hwnd;
                    lastPlaying = playing;
                    lastHasTrack = hasTrack;
                    lastLiked = liked;
                }
            }
            catch { }
        }
        else
        {
            UpdateState(hwnd, playing, hasTrack, liked);
        }
    }

    public void UpdateState(IntPtr hwnd, bool playing, bool hasTrack, bool liked)
    {
        if (disposed || !attached || taskbar == null || hwnd == IntPtr.Zero || hwnd != attachedHwnd) return;
        if (lastPlaying == playing && lastHasTrack == hasTrack && lastLiked == liked) return;

        try
        {
            THUMBBUTTON[] btns = BuildButtons(playing, hasTrack, liked);
            int hr = taskbar.ThumbBarUpdateButtons(hwnd, (uint)btns.Length, btns);
            if (hr >= 0)
            {
                lastPlaying = playing;
                lastHasTrack = hasTrack;
                lastLiked = liked;
            }
        }
        catch { }
    }

    public bool HandleWndProc(ref Message m, IntPtr hwnd, bool playing, bool hasTrack, bool liked)
    {
        if (disposed) return false;

        if (TaskbarButtonCreatedMessage != 0 && m.Msg == TaskbarButtonCreatedMessage)
        {
            Attach(hwnd, playing, hasTrack, liked, true);
            return false;
        }

        if (m.Msg == WM_COMMAND)
        {
            int hi = (int)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            if (hi == THBN_CLICKED)
            {
                uint id = (uint)(m.WParam.ToInt64() & 0xFFFF);
                if (id == IdPrev) { if (OnPrev != null) OnPrev(); return true; }
                if (id == IdPlayPause) { if (OnPlayPause != null) OnPlayPause(); return true; }
                if (id == IdNext) { if (OnNext != null) OnNext(); return true; }
                if (id == IdLike) { if (OnLike != null) OnLike(); return true; }
            }
        }
        return false;
    }

    static void SafeDestroyIcon(ref IntPtr hIcon)
    {
        if (hIcon != IntPtr.Zero)
        {
            try { Gfx.DestroyIcon(hIcon); } catch { }
            hIcon = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        attached = false;
        attachedHwnd = IntPtr.Zero;

        SafeDestroyIcon(ref icoPrev);
        SafeDestroyIcon(ref icoPlay);
        SafeDestroyIcon(ref icoPause);
        SafeDestroyIcon(ref icoNext);
        SafeDestroyIcon(ref icoHeartOutline);
        SafeDestroyIcon(ref icoHeartFilled);

        if (taskbar != null)
        {
            try { Marshal.ReleaseComObject(taskbar); } catch { }
            taskbar = null;
        }
    }
}
