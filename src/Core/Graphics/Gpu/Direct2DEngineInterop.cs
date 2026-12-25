using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// COM/Win32 structs, constants, P/Invoke imports, and delegate signatures for Direct2DEngine
static partial class Direct2DEngine
{
    const uint D3D_DRIVER_TYPE_HARDWARE = 1u;
    const uint D3D11_CREATE_DEVICE_BGRA_SUPPORT = 0x20u;
    const uint D3D11_SDK_VERSION = 7u;
    const uint D2D1_FACTORY_TYPE_SINGLE_THREADED = 0u;
    const uint D2D1_DEVICE_CONTEXT_OPTIONS_NONE = 0u;
    const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87u;
    const uint D2D1_ALPHA_MODE_PREMULTIPLIED = 1u;
    const uint D2D1_BITMAP_OPTIONS_NONE = 0u;
    const uint D2D1_BITMAP_OPTIONS_TARGET = 1u;
    const uint D2D1_BITMAP_OPTIONS_CPU_READ = 4u;
    const uint D2D1_BITMAP_OPTIONS_CANNOT_DRAW = 2u;
    const uint D2D1_MAP_OPTIONS_READ = 1u;
    const uint D2D1_EXTEND_MODE_CLAMP = 0u;
    const uint D2D1_BITMAP_INTERPOLATION_MODE_LINEAR = 1u;
    const uint D2D1_INTERPOLATION_MODE_LINEAR = 1u;
    const uint D2D1_INTERPOLATION_MODE_HIGH_QUALITY_CUBIC = 5u;
    const uint D2D1_COMPOSITE_MODE_SOURCE_OVER = 0u;
    const uint D2D1_ANTIALIAS_MODE_PER_PRIMITIVE = 0u;
    const uint D2D1_GAUSSIANBLUR_PROP_STANDARD_DEVIATION = 0u;
    const uint D2D1_GAUSSIANBLUR_PROP_OPTIMIZATION = 1u;
    const uint D2D1_GAUSSIANBLUR_PROP_BORDER_MODE = 2u;
    const uint D2D1_GAUSSIANBLUR_OPTIMIZATION_BALANCED = 1u;
    const uint D2D1_BORDER_MODE_HARD = 1u;
    const int D2DERR_RECREATE_TARGET = unchecked((int)0x8899000C);

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_PIXEL_FORMAT { public uint format; public uint alphaMode; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_BITMAP_PROPERTIES1
    {
        public D2D1_PIXEL_FORMAT pixelFormat;
        public float dpiX, dpiY;
        public uint bitmapOptions;
        public IntPtr colorContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_SIZE_U { public uint width, height; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_POINT_2U { public uint x, y; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_POINT_2F { public float x, y; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_RECT_U { public uint left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_RECT_F { public float left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_ROUNDED_RECT { public D2D1_RECT_F rect; public float radiusX, radiusY; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_ELLIPSE { public float pointX, pointY, radiusX, radiusY; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_COLOR_F { public float r, g, b, a; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_BITMAP_BRUSH_PROPERTIES { public uint extendModeX, extendModeY, interpolationMode; }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_MAPPED_RECT { public uint pitch; public IntPtr bits; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DXGI_ADAPTER_DESC
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public long AdapterLuid;
    }

    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(
        IntPtr adapter, uint driverType, IntPtr software, uint flags,
        uint[] featureLevels, uint numLevels, uint sdkVersion,
        out IntPtr device, out uint featureLevel, out IntPtr immediateContext);

    [DllImport("d2d1.dll")]
    internal static extern int D2D1CreateFactory(uint factoryType, ref Guid riid, IntPtr factoryOptions, out IntPtr factory);

    [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
    static extern void RtlMoveMemory(IntPtr dst, IntPtr src, UIntPtr length);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int QI_Fn(IntPtr self, ref Guid riid, out IntPtr ppv);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetAdapter_Fn(IntPtr self, out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc_Fn(IntPtr self, out DXGI_ADAPTER_DESC desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateDevice_Fn(IntPtr self, IntPtr dxgiDev, out IntPtr d2dDev);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateDC_Fn(IntPtr self, uint opts, out IntPtr dc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBmp1_Fn(IntPtr self, D2D1_SIZE_U size, IntPtr src, uint pitch, ref D2D1_BITMAP_PROPERTIES1 props, out IntPtr bmp);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBmpBrush_Fn(IntPtr self, IntPtr bmp, ref D2D1_BITMAP_BRUSH_PROPERTIES props, IntPtr brushProps, out IntPtr brush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateEffect_Fn(IntPtr self, ref Guid id, out IntPtr eff);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreatePathGeom_Fn(IntPtr self, out IntPtr pg);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int OpenSink_Fn(IntPtr self, out IntPtr sink);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void BeginFig_Fn(IntPtr self, D2D1_POINT_2F pt, uint figBegin);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void AddLines_Fn(IntPtr self, IntPtr pts, uint count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void EndFig_Fn(IntPtr self, uint figEnd);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CloseSink_Fn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetAntialiasMode_Fn(IntPtr self, uint mode);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetTarget_Fn(IntPtr self, IntPtr target);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void BeginDraw_Fn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EndDraw_Fn(IntPtr self, IntPtr tag1, IntPtr tag2);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Clear_Fn(IntPtr self, ref D2D1_COLOR_F col);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DrawBmp1_Fn(IntPtr self, IntPtr bmp, ref D2D1_RECT_F dst, float opacity, uint interp, ref D2D1_RECT_F src, IntPtr persp);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void FillRR_Fn(IntPtr self, ref D2D1_ROUNDED_RECT rr, IntPtr brush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void FillEllipse_Fn(IntPtr self, ref D2D1_ELLIPSE el, IntPtr brush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void FillGeom_Fn(IntPtr self, IntPtr geom, IntPtr brush, IntPtr opBrush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DrawImg_Fn(IntPtr self, IntPtr img, ref D2D1_POINT_2F off, IntPtr rect, uint interp, uint comp);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CopyFromBmp_Fn(IntPtr self, ref D2D1_POINT_2U pt, IntPtr srcBmp, ref D2D1_RECT_U srcRect);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CopyFromMem_Fn(IntPtr self, ref D2D1_RECT_U dstRect, IntPtr srcData, uint pitch);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Map_Fn(IntPtr self, uint opts, out D2D1_MAPPED_RECT mr);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Unmap_Fn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetVal_Fn(IntPtr self, uint idx, uint type, IntPtr data, uint sz);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetInput_Fn(IntPtr self, uint idx, IntPtr img, int invalidate);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void GetOutput_Fn(IntPtr self, out IntPtr img);

}
