using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// ===============================================================
//  UI-thread Direct2D HWND presenter for WinForms controls.
//  Renders cached VRAM textures, rounded artwork, and gradients
//  directly to the control HWND with zero synchronous GetDC locks.
// ===============================================================
sealed partial class Direct2DPresenter : IDisposable
{
    public const int SlotBg = 0;
    public const int SlotPrevBg = 1;
    public const int SlotArt = 2;
    public const int SlotPrevArt = 3;
    public const int SlotLyrics = 4;
    public const int SlotChrome = 5;
    public const int SlotSlider = 6;
    public const int SlotTopBar = 7;
    public const int SlotInfo = 8;
    public const int SlotTransport = 9;
    public const int SlotBottomBar = 10;
    const int SlotCount = 11;

    const uint D2D1_FACTORY_TYPE_SINGLE_THREADED = 0u;
    const uint D2D1_RENDER_TARGET_TYPE_HARDWARE = 2u;
    const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87u;
    const uint D2D1_ALPHA_MODE_PREMULTIPLIED = 1u;
    const uint D2D1_ALPHA_MODE_IGNORE = 3u;
    const uint D2D1_RENDER_TARGET_USAGE_NONE = 0u;
    const uint D2D1_PRESENT_OPTIONS_IMMEDIATELY = 2u;
    const uint D2D1_EXTEND_MODE_CLAMP = 0u;
    const uint D2D1_BITMAP_INTERPOLATION_MODE_LINEAR = 1u;
    const uint D2D1_GAMMA_2_2 = 0u;
    const uint D2D1_ANTIALIAS_MODE_PER_PRIMITIVE = 0u;
    const int D2DERR_RECREATE_TARGET = unchecked((int)0x8899000C);

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_PIXEL_FORMAT { public uint format; public uint alphaMode; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_RENDER_TARGET_PROPERTIES
    {
        public uint type;
        public D2D1_PIXEL_FORMAT pixelFormat;
        public float dpiX, dpiY;
        public uint usage;
        public uint minLevel;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_SIZE_U { public uint width, height; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_HWND_RENDER_TARGET_PROPERTIES
    {
        public IntPtr hwnd;
        public D2D1_SIZE_U pixelSize;
        public uint presentOptions;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_BITMAP_PROPERTIES
    {
        public D2D1_PIXEL_FORMAT pixelFormat;
        public float dpiX, dpiY;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_RECT_U { public uint left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_RECT_F { public float left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_ROUNDED_RECT { public D2D1_RECT_F rect; public float radiusX, radiusY; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_POINT_2F { public float x, y; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_COLOR_F { public float r, g, b, a; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_GRADIENT_STOP { public float position; public D2D1_COLOR_F color; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES { public D2D1_POINT_2F startPoint, endPoint; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_BITMAP_BRUSH_PROPERTIES { public uint extendModeX, extendModeY, interpolationMode; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_MATRIX_3X2_F { public float m11, m12, m21, m22, dx, dy; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_LAYER_PARAMETERS
    {
        public D2D1_RECT_F contentBounds;
        public IntPtr geometricMask;
        public uint maskAntialiasMode;
        public D2D1_MATRIX_3X2_F maskTransform;
        public float opacity;
        public IntPtr opacityBrush;
        public uint layerOptions;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateHwndRT_Fn(IntPtr self, ref D2D1_RENDER_TARGET_PROPERTIES rtProps, ref D2D1_HWND_RENDER_TARGET_PROPERTIES hwndProps, out IntPtr rt);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBitmap_Fn(IntPtr self, D2D1_SIZE_U sz, IntPtr srcData, uint pitch, ref D2D1_BITMAP_PROPERTIES props, out IntPtr bmp);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBmpBrush_Fn(IntPtr self, IntPtr bmp, ref D2D1_BITMAP_BRUSH_PROPERTIES bbp, IntPtr bp, out IntPtr brush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateSolidBrush_Fn(IntPtr self, ref D2D1_COLOR_F col, IntPtr bp, out IntPtr brush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateStops_Fn(IntPtr self, D2D1_GRADIENT_STOP[] stops, uint count, uint gamma, uint extendMode, out IntPtr col);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateLinGrad_Fn(IntPtr self, ref D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES lgp, IntPtr bp, IntPtr stopCol, out IntPtr brush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void FillRect_Fn(IntPtr self, ref D2D1_RECT_F rect, IntPtr brush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void FillRR_Fn(IntPtr self, ref D2D1_ROUNDED_RECT rr, IntPtr brush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DrawBitmap_Fn(IntPtr self, IntPtr bmp, ref D2D1_RECT_F dst, float opacity, uint interp, ref D2D1_RECT_F src);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetAntialias_Fn(IntPtr self, uint mode);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Clear_Fn(IntPtr self, ref D2D1_COLOR_F col);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void BeginDraw_Fn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EndDraw_Fn(IntPtr self, IntPtr tag1, IntPtr tag2);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Resize_Fn(IntPtr self, ref D2D1_SIZE_U sz);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CopyFromMem_Fn(IntPtr self, ref D2D1_RECT_U dst, IntPtr srcData, uint pitch);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetOpacity_Fn(IntPtr self, float opacity);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetBrushTransform_Fn(IntPtr self, ref D2D1_MATRIX_3X2_F xf);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetSolidColor_Fn(IntPtr self, ref D2D1_COLOR_F col);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateLayer_Fn(IntPtr self, IntPtr sizePtr, out IntPtr layer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void PushLayer_Fn(IntPtr self, ref D2D1_LAYER_PARAMETERS layerParams, IntPtr layer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void PopLayer_Fn(IntPtr self);

    sealed class TexSlot
    {
        public IntPtr Bmp;
        public IntPtr Brush;
        public CopyFromMem_Fn FnCopyFromMem;
        public SetOpacity_Fn FnSetOpacity;
        public SetBrushTransform_Fn FnSetBrushTransform;
        public int W;
        public int H;
        public object SrcRef;
        public int Gen;
        public string Key = "";
    }

    sealed class TileSlot
    {
        public IntPtr Bmp;
        public CopyFromMem_Fn FnCopyFromMem;
        public int W;
        public int H;
        public int RowId = -1;
        public string Key = "";
        public int LastBoundsY;
        public long LastUsed;
    }

    static IntPtr sharedFactory = IntPtr.Zero;
    static bool sharedFactoryFailed = false;
    static CreateHwndRT_Fn fnSharedCreateHwndRT;
    static int consecutiveSlowFrames = 0;
    static int backoffUntilTick = 0;
    static readonly Stopwatch frameTimer = new Stopwatch();

    readonly TexSlot[] slots = new TexSlot[SlotCount];
    readonly TileSlot[] tiles;
    long tileUseClock = 0L;
    IntPtr rt = IntPtr.Zero;
    IntPtr solidBrush = IntPtr.Zero;
    IntPtr cachedGradStops = IntPtr.Zero;
    IntPtr cachedGradBrush = IntPtr.Zero;
    float cachedGradTop = float.NaN;
    float cachedGradBot = float.NaN;
    int cachedGradC0 = 0;
    int cachedGradC1 = 0;
    IntPtr fadeLayer = IntPtr.Zero;
    IntPtr fadeMaskBrush = IntPtr.Zero;
    float cachedFadeTop = float.NaN;
    float cachedFadeBot = float.NaN;
    float cachedFadeTopPx = -1f;
    float cachedFadeBotPx = -1f;
    IntPtr targetHwnd = IntPtr.Zero;
    int rtW = 0, rtH = 0;
    int recreateFailures = 0;
    bool permanentlyFailed = false;
    bool drawing = false;
    bool frameWasCold = false;
    bool disposed = false;

    BeginDraw_Fn fnBeginDraw;
    EndDraw_Fn fnEndDraw;
    Clear_Fn fnClear;
    DrawBitmap_Fn fnDrawBmp;
    FillRect_Fn fnFillRect;
    FillRR_Fn fnFillRR;
    Resize_Fn fnResize;
    CreateBitmap_Fn fnCreateBmp;
    CreateBmpBrush_Fn fnCreateBmpBrush;
    CreateStops_Fn fnCreateStops;
    CreateLinGrad_Fn fnCreateLinGrad;
    SetSolidColor_Fn fnSetSolidColor;
    CreateLayer_Fn fnCreateLayer;
    PushLayer_Fn fnPushLayer;
    PopLayer_Fn fnPopLayer;

    public Direct2DPresenter() : this(0)
    {
    }

    public Direct2DPresenter(int tileCapacity)
    {
        for (int i = 0; i < SlotCount; i++) slots[i] = new TexSlot();
        int cap = Math.Max(0, tileCapacity);
        tiles = new TileSlot[cap];
        for (int i = 0; i < cap; i++) tiles[i] = new TileSlot();
    }

    public static bool IsInContentionBackoff
    {
        get
        {
            int until = backoffUntilTick;
            if (until == 0) return false;
            if (unchecked(Environment.TickCount - until) < 0) return true;
            backoffUntilTick = 0;
            return false;
        }
    }

    public static void ResetContentionBackoff()
    {
        consecutiveSlowFrames = 0;
        backoffUntilTick = 0;
    }

    public static void ShutdownSharedFactory()
    {
        fnSharedCreateHwndRT = null;
        Util.SafeReleaseCom(ref sharedFactory);
        sharedFactoryFailed = false;
        Direct2DTextRenderer.Shutdown();
    }

    static D2D1_COLOR_F ToColorF(Color c)
    {
        D2D1_COLOR_F cf = new D2D1_COLOR_F();
        cf.r = c.R / 255f;
        cf.g = c.G / 255f;
        cf.b = c.B / 255f;
        cf.a = c.A / 255f;
        return cf;
    }


    void ReleaseCachedGradient()
    {
        Util.SafeReleaseCom(ref cachedGradBrush);
        Util.SafeReleaseCom(ref cachedGradStops);
        cachedGradTop = float.NaN;
        cachedGradBot = float.NaN;
        cachedGradC0 = 0;
        cachedGradC1 = 0;
    }

    void ReleaseFadeResources()
    {
        Util.SafeReleaseCom(ref fadeMaskBrush);
        Util.SafeReleaseCom(ref fadeLayer);
        cachedFadeTop = float.NaN;
        cachedFadeBot = float.NaN;
        cachedFadeTopPx = -1f;
        cachedFadeBotPx = -1f;
    }

    void ReleaseRenderTarget()
    {
        ReleaseTextures();
        ReleaseCachedGradient();
        ReleaseFadeResources();
        ReleaseTextRendering();
        fnSetSolidColor = null;
        Util.SafeReleaseCom(ref solidBrush);
        Util.SafeReleaseCom(ref rt);
        fnBeginDraw = null;
        fnEndDraw = null;
        fnClear = null;
        fnDrawBmp = null;
        fnFillRect = null;
        fnFillRR = null;
        fnResize = null;
        fnCreateBmp = null;
        fnCreateBmpBrush = null;
        fnCreateStops = null;
        fnCreateLinGrad = null;
        fnCreateLayer = null;
        fnPushLayer = null;
        fnPopLayer = null;
        targetHwnd = IntPtr.Zero;
        rtW = 0;
        rtH = 0;
        drawing = false;
    }

    static bool EnsureSharedFactory()
    {
        if (sharedFactory != IntPtr.Zero) return true;
        if (sharedFactoryFailed) return false;
        Guid iidFactory = new Guid("06152247-6f50-465a-9245-118bfd3b6007");
        int hr = Direct2DEngine.D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, ref iidFactory, IntPtr.Zero, out sharedFactory);
        if (hr < 0 || sharedFactory == IntPtr.Zero)
        {
            Util.SafeReleaseCom(ref sharedFactory);
            fnSharedCreateHwndRT = null;
            sharedFactoryFailed = true;
            return false;
        }
        fnSharedCreateHwndRT = Util.ComSlot<CreateHwndRT_Fn>(sharedFactory, 14);
        return true;
    }

    public static void WarmUpUiFactory()
    {
        if (Direct2DEngine.Enabled) EnsureSharedFactory();
    }

    bool EnsureRenderTarget(IntPtr hwnd, int w, int h)
    {
        if (disposed || permanentlyFailed || hwnd == IntPtr.Zero || w < 2 || h < 2) return false;
        if (recreateFailures >= 3) return false;
        if (!EnsureSharedFactory() || fnSharedCreateHwndRT == null)
        {
            permanentlyFailed = sharedFactoryFailed;
            return false;
        }

        if (rt != IntPtr.Zero && targetHwnd == hwnd)
        {
            if (rtW != w || rtH != h)
            {
                D2D1_SIZE_U sz = new D2D1_SIZE_U { width = (uint)w, height = (uint)h };
                int rhr = fnResize(rt, ref sz);
                if (rhr < 0)
                {
                    ReleaseRenderTarget();
                }
                else
                {
                    rtW = w;
                    rtH = h;
                    return true;
                }
            }
            else
            {
                return true;
            }
        }
        else if (rt != IntPtr.Zero)
        {
            ReleaseRenderTarget();
        }

        D2D1_RENDER_TARGET_PROPERTIES rtProps = new D2D1_RENDER_TARGET_PROPERTIES();
        rtProps.type = D2D1_RENDER_TARGET_TYPE_HARDWARE;
        rtProps.pixelFormat.format = DXGI_FORMAT_B8G8R8A8_UNORM;
        rtProps.pixelFormat.alphaMode = D2D1_ALPHA_MODE_IGNORE;
        rtProps.dpiX = 96f;
        rtProps.dpiY = 96f;
        rtProps.usage = D2D1_RENDER_TARGET_USAGE_NONE;
        rtProps.minLevel = 0u;

        D2D1_HWND_RENDER_TARGET_PROPERTIES hProps = new D2D1_HWND_RENDER_TARGET_PROPERTIES();
        hProps.hwnd = hwnd;
        hProps.pixelSize.width = (uint)w;
        hProps.pixelSize.height = (uint)h;
        hProps.presentOptions = D2D1_PRESENT_OPTIONS_IMMEDIATELY;

        int hr = fnSharedCreateHwndRT(sharedFactory, ref rtProps, ref hProps, out rt);
        if (hr < 0 || rt == IntPtr.Zero)
        {
            ReleaseRenderTarget();
            recreateFailures++;
            return false;
        }

        Util.ComSlot<SetAntialias_Fn>(rt, 32)(rt, D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
        fnBeginDraw = Util.ComSlot<BeginDraw_Fn>(rt, 48);
        fnEndDraw = Util.ComSlot<EndDraw_Fn>(rt, 49);
        fnClear = Util.ComSlot<Clear_Fn>(rt, 47);
        fnDrawBmp = Util.ComSlot<DrawBitmap_Fn>(rt, 26);
        fnFillRect = Util.ComSlot<FillRect_Fn>(rt, 17);
        fnFillRR = Util.ComSlot<FillRR_Fn>(rt, 19);
        fnResize = Util.ComSlot<Resize_Fn>(rt, 58);
        fnCreateBmp = Util.ComSlot<CreateBitmap_Fn>(rt, 4);
        fnCreateBmpBrush = Util.ComSlot<CreateBmpBrush_Fn>(rt, 7);
        fnCreateStops = Util.ComSlot<CreateStops_Fn>(rt, 9);
        fnCreateLinGrad = Util.ComSlot<CreateLinGrad_Fn>(rt, 10);
        fnCreateLayer = Util.ComSlot<CreateLayer_Fn>(rt, 13);
        fnPushLayer = Util.ComSlot<PushLayer_Fn>(rt, 40);
        fnPopLayer = Util.ComSlot<PopLayer_Fn>(rt, 41);

        D2D1_COLOR_F initC = new D2D1_COLOR_F();
        initC.a = 1f;
        Util.ComSlot<CreateSolidBrush_Fn>(rt, 8)(rt, ref initC, IntPtr.Zero, out solidBrush);
        if (solidBrush != IntPtr.Zero)
            fnSetSolidColor = Util.ComSlot<SetSolidColor_Fn>(solidBrush, 8);
        InitializeTextRendering();

        targetHwnd = hwnd;
        rtW = w;
        rtH = h;
        return true;
    }

    public bool BeginFrame(IntPtr hwnd, int w, int h)
    {
        if (IsInContentionBackoff) return false;
        frameWasCold = (rt == IntPtr.Zero);
        frameTimer.Restart();
        if (!EnsureRenderTarget(hwnd, w, h))
        {
            if (frameTimer.Elapsed.TotalMilliseconds > 60.0)
            {
                backoffUntilTick = unchecked(Environment.TickCount + 10000);
                consecutiveSlowFrames = 0;
            }
            return false;
        }
        try
        {
            fnBeginDraw(rt);
            drawing = true;
            return true;
        }
        catch
        {
            frameTimer.Stop();
            ReleaseRenderTarget();
            return false;
        }
    }

    public void PauseTiming()
    {
        if (drawing && frameTimer.IsRunning) frameTimer.Stop();
    }

    public void ResumeTiming()
    {
        if (drawing && !frameTimer.IsRunning) frameTimer.Start();
    }

    public void Clear(Color c)
    {
        if (!drawing) return;
        D2D1_COLOR_F cf = ToColorF(c);
        fnClear(rt, ref cf);
    }

    bool EnsureFadeResources(RectangleF dst, float topFadePx, float botFadePx)
    {
        if (fnCreateLayer == null || fnPushLayer == null || fnPopLayer == null ||
            fnCreateStops == null || fnCreateLinGrad == null ||
            dst.Height <= 1f || (topFadePx <= 0.5f && botFadePx <= 0.5f))
            return false;

        if (fadeLayer == IntPtr.Zero)
        {
            if (fnCreateLayer(rt, IntPtr.Zero, out fadeLayer) < 0 || fadeLayer == IntPtr.Zero)
                return false;
        }

        bool match = fadeMaskBrush != IntPtr.Zero &&
            !float.IsNaN(cachedFadeTop) &&
            Math.Abs(cachedFadeTop - dst.Y) < 0.25f &&
            Math.Abs(cachedFadeBot - dst.Bottom) < 0.25f &&
            Math.Abs(cachedFadeTopPx - topFadePx) < 0.5f &&
            Math.Abs(cachedFadeBotPx - botFadePx) < 0.5f;

        if (!match)
        {
            Util.SafeReleaseCom(ref fadeMaskBrush);
            float h = Math.Max(1f, dst.Height);
            float topF = Math.Max(0.001f, Math.Min(0.49f, topFadePx / h));
            float botF = Math.Max(0.001f, Math.Min(0.49f, botFadePx / h));
            D2D1_COLOR_F whiteClearTop = new D2D1_COLOR_F { r = 1f, g = 1f, b = 1f, a = topFadePx > 0.5f ? 0f : 1f };
            D2D1_COLOR_F whiteOpaque = new D2D1_COLOR_F { r = 1f, g = 1f, b = 1f, a = 1f };
            D2D1_COLOR_F whiteClearBot = new D2D1_COLOR_F { r = 1f, g = 1f, b = 1f, a = botFadePx > 0.5f ? 0f : 1f };
            D2D1_GRADIENT_STOP[] stops = new D2D1_GRADIENT_STOP[4];
            stops[0] = new D2D1_GRADIENT_STOP { position = 0f, color = whiteClearTop };
            stops[1] = new D2D1_GRADIENT_STOP { position = topF, color = whiteOpaque };
            stops[2] = new D2D1_GRADIENT_STOP { position = 1f - botF, color = whiteOpaque };
            stops[3] = new D2D1_GRADIENT_STOP { position = 1f, color = whiteClearBot };

            IntPtr maskStops = IntPtr.Zero;
            if (fnCreateStops(rt, stops, 4u, D2D1_GAMMA_2_2, D2D1_EXTEND_MODE_CLAMP, out maskStops) < 0 || maskStops == IntPtr.Zero)
                return false;
            try
            {
                D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES lgp = new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES();
                lgp.startPoint = new D2D1_POINT_2F { x = 0f, y = dst.Y };
                lgp.endPoint = new D2D1_POINT_2F { x = 0f, y = dst.Bottom };
                if (fnCreateLinGrad(rt, ref lgp, IntPtr.Zero, maskStops, out fadeMaskBrush) < 0 || fadeMaskBrush == IntPtr.Zero)
                {
                    fadeMaskBrush = IntPtr.Zero;
                    return false;
                }
            }
            finally
            {
                Util.SafeReleaseCom(ref maskStops);
            }
            cachedFadeTop = dst.Y;
            cachedFadeBot = dst.Bottom;
            cachedFadeTopPx = topFadePx;
            cachedFadeBotPx = botFadePx;
        }
        return fadeLayer != IntPtr.Zero && fadeMaskBrush != IntPtr.Zero;
    }

    public void FillSolidRect(RectangleF dst, Color c)
    {
        if (!drawing || solidBrush == IntPtr.Zero || fnSetSolidColor == null || c.A <= 0 || dst.Width <= 0.5f || dst.Height <= 0.5f) return;
        D2D1_COLOR_F cf = ToColorF(c);
        fnSetSolidColor(solidBrush, ref cf);
        D2D1_RECT_F r = new D2D1_RECT_F { left = dst.X, top = dst.Y, right = dst.Right, bottom = dst.Bottom };
        fnFillRect(rt, ref r, solidBrush);
    }

    public void FillRoundedSolid(RectangleF dst, float radius, Color c)
    {
        if (!drawing || solidBrush == IntPtr.Zero || fnSetSolidColor == null || c.A <= 0 || dst.Width <= 0.5f || dst.Height <= 0.5f) return;
        D2D1_COLOR_F cf = ToColorF(c);
        fnSetSolidColor(solidBrush, ref cf);
        float rad = Math.Max(0.5f, Math.Min(radius, Math.Min(dst.Width, dst.Height) * 0.5f));
        D2D1_ROUNDED_RECT rr = new D2D1_ROUNDED_RECT();
        rr.rect.left = dst.X;
        rr.rect.top = dst.Y;
        rr.rect.right = dst.Right;
        rr.rect.bottom = dst.Bottom;
        rr.radiusX = rad;
        rr.radiusY = rad;
        fnFillRR(rt, ref rr, solidBrush);
    }

    public void FillVerticalGradient(RectangleF dst, Color topColor, Color bottomColor)
    {
        if (!drawing || fnCreateStops == null || fnCreateLinGrad == null || dst.Width <= 0.5f || dst.Height <= 0.5f) return;
        int c0 = topColor.ToArgb();
        int c1 = bottomColor.ToArgb();
        bool match = cachedGradBrush != IntPtr.Zero &&
            !float.IsNaN(cachedGradTop) &&
            Math.Abs(cachedGradTop - dst.Y) < 0.25f &&
            Math.Abs(cachedGradBot - dst.Bottom) < 0.25f &&
            cachedGradC0 == c0 && cachedGradC1 == c1;

        if (!match)
        {
            ReleaseCachedGradient();
            D2D1_GRADIENT_STOP[] stops = new D2D1_GRADIENT_STOP[2];
            stops[0] = new D2D1_GRADIENT_STOP { position = 0f, color = ToColorF(topColor) };
            stops[1] = new D2D1_GRADIENT_STOP { position = 1f, color = ToColorF(bottomColor) };
            if (fnCreateStops(rt, stops, 2u, D2D1_GAMMA_2_2, D2D1_EXTEND_MODE_CLAMP, out cachedGradStops) < 0 || cachedGradStops == IntPtr.Zero)
            {
                ReleaseCachedGradient();
                return;
            }

            D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES lgp = new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES();
            lgp.startPoint = new D2D1_POINT_2F { x = dst.X, y = dst.Y };
            lgp.endPoint = new D2D1_POINT_2F { x = dst.X, y = dst.Bottom };
            if (fnCreateLinGrad(rt, ref lgp, IntPtr.Zero, cachedGradStops, out cachedGradBrush) < 0 || cachedGradBrush == IntPtr.Zero)
            {
                ReleaseCachedGradient();
                return;
            }

            cachedGradTop = dst.Y;
            cachedGradBot = dst.Bottom;
            cachedGradC0 = c0;
            cachedGradC1 = c1;
        }

        D2D1_RECT_F r = new D2D1_RECT_F { left = dst.X, top = dst.Y, right = dst.Right, bottom = dst.Bottom };
        fnFillRect(rt, ref r, cachedGradBrush);
    }

    public bool EndFrame()
    {
        if (!drawing || rt == IntPtr.Zero) return false;
        drawing = false;

        int hr = unchecked((int)0x80004005);
        try
        {
            hr = fnEndDraw(rt, IntPtr.Zero, IntPtr.Zero);
        }
        catch
        {
            hr = D2DERR_RECREATE_TARGET;
        }

        if (hr < 0)
        {
            frameTimer.Stop();
            if (hr == D2DERR_RECREATE_TARGET) recreateFailures++;
            ReleaseRenderTarget();
            return false;
        }

        frameTimer.Stop();
        double elapsedMs = frameTimer.Elapsed.TotalMilliseconds;
        if (frameWasCold)
        {
            if (elapsedMs > 250.0)
            {
                consecutiveSlowFrames++;
                if (consecutiveSlowFrames >= 2)
                {
                    backoffUntilTick = unchecked(Environment.TickCount + 10000);
                    consecutiveSlowFrames = 0;
                }
            }
            else consecutiveSlowFrames = 0;
        }
        else if (elapsedMs > 120.0)
        {
            consecutiveSlowFrames += 2;
            if (consecutiveSlowFrames >= 3)
            {
                backoffUntilTick = unchecked(Environment.TickCount + 10000);
                consecutiveSlowFrames = 0;
            }
        }
        else if (elapsedMs > 35.0)
        {
            consecutiveSlowFrames++;
            if (consecutiveSlowFrames >= 3)
            {
                backoffUntilTick = unchecked(Environment.TickCount + 10000);
                consecutiveSlowFrames = 0;
            }
        }
        else
        {
            consecutiveSlowFrames = 0;
        }

        recreateFailures = 0;
        Direct2DEngine.RecordPresentOp();
        return true;
    }

    [DllImport("user32.dll")]
    static extern bool ValidateRect(IntPtr hWnd, IntPtr lpRect);

    public static void ValidateWindow(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero) ValidateRect(hwnd, IntPtr.Zero);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        ReleaseRenderTarget();
    }
}
