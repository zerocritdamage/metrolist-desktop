using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// ===============================================================
//  Direct2D hardware bitmap post-processing effects (vertical alpha edge fade)
// ===============================================================
static partial class Direct2DEngine
{
    const uint D2D1_EXTEND_MODE_CLAMP_FX = 0u;
    const uint D2D1_GAMMA_2_2_FX = 0u;

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_GRADIENT_STOP
    {
        public float position;
        public D2D1_COLOR_F color;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES
    {
        public D2D1_POINT_2F startPoint, endPoint;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D2D1_MATRIX_3X2_F
    {
        public float m11, m12, m21, m22, dx, dy;
    }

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

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateStops_Fn(IntPtr self, D2D1_GRADIENT_STOP[] stops, uint count, uint gamma, uint extendMode, out IntPtr col);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateLinGrad_Fn(IntPtr self, ref D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES lgp, IntPtr bp, IntPtr stopCol, out IntPtr brush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateLayer_Fn(IntPtr self, IntPtr sizePtr, out IntPtr layer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void PushLayer_Fn(IntPtr self, ref D2D1_LAYER_PARAMETERS layerParams, IntPtr layer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void PopLayer_Fn(IntPtr self);

    static IntPtr fxFadeLayer = IntPtr.Zero;
    static IntPtr fxFadeBrush = IntPtr.Zero;
    static float fxCachedH = -1f;
    static float fxCachedTop = -1f;
    static float fxCachedBot = -1f;

    static void ReleaseEffectsLocked()
    {
        Util.SafeReleaseCom(ref fxFadeBrush);
        Util.SafeReleaseCom(ref fxFadeLayer);
        fxCachedH = -1f;
        fxCachedTop = -1f;
        fxCachedBot = -1f;
    }

    public static bool TryApplyVerticalAlphaFadeInPlace(Bitmap bmp, int topFadePx, int botFadePx)
    {
        if (!enabled || bmp == null || (topFadePx <= 0 && botFadePx <= 0)) return false;
        int w = bmp.Width;
        int h = bmp.Height;
        if (w < 2 || h < 2 || w > 2048 || h > 2048) return false;

        lock (d2dLock)
        {
            if (!EnsureDeviceLocked()) return false;
            try
            {
                Rectangle fullSrc = new Rectangle(0, 0, w, h);
                if (!UploadBitmapRectLocked(bmp, fullSrc)) return false;
                if (!EnsureWorkTargetsLocked(w, h, false)) return false;

                if (fxFadeLayer == IntPtr.Zero)
                {
                    if (Util.ComSlot<CreateLayer_Fn>(dc, 13)(dc, IntPtr.Zero, out fxFadeLayer) < 0 || fxFadeLayer == IntPtr.Zero)
                        return false;
                }

                float topVal = Math.Max(0, topFadePx);
                float botVal = Math.Max(0, botFadePx);
                bool match = fxFadeBrush != IntPtr.Zero &&
                    Math.Abs(fxCachedH - h) < 0.25f &&
                    Math.Abs(fxCachedTop - topVal) < 0.5f &&
                    Math.Abs(fxCachedBot - botVal) < 0.5f;

                if (!match)
                {
                    Util.SafeReleaseCom(ref fxFadeBrush);
                    float fh = Math.Max(1f, h);
                    float topF = Math.Max(0.001f, Math.Min(0.49f, topVal / fh));
                    float botF = Math.Max(0.001f, Math.Min(0.49f, botVal / fh));
                    D2D1_GRADIENT_STOP[] stops = new D2D1_GRADIENT_STOP[4];
                    stops[0] = new D2D1_GRADIENT_STOP { position = 0f, color = new D2D1_COLOR_F { r = 1f, g = 1f, b = 1f, a = topVal > 0.5f ? 0f : 1f } };
                    stops[1] = new D2D1_GRADIENT_STOP { position = topF, color = new D2D1_COLOR_F { r = 1f, g = 1f, b = 1f, a = 1f } };
                    stops[2] = new D2D1_GRADIENT_STOP { position = 1f - botF, color = new D2D1_COLOR_F { r = 1f, g = 1f, b = 1f, a = 1f } };
                    stops[3] = new D2D1_GRADIENT_STOP { position = 1f, color = new D2D1_COLOR_F { r = 1f, g = 1f, b = 1f, a = botVal > 0.5f ? 0f : 1f } };

                    IntPtr stopCol = IntPtr.Zero;
                    if (Util.ComSlot<CreateStops_Fn>(dc, 9)(dc, stops, 4u, D2D1_GAMMA_2_2_FX, D2D1_EXTEND_MODE_CLAMP_FX, out stopCol) < 0 || stopCol == IntPtr.Zero)
                        return false;
                    try
                    {
                        D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES lgp = new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES();
                        lgp.startPoint = new D2D1_POINT_2F { x = 0f, y = 0f };
                        lgp.endPoint = new D2D1_POINT_2F { x = 0f, y = h };
                        if (Util.ComSlot<CreateLinGrad_Fn>(dc, 10)(dc, ref lgp, IntPtr.Zero, stopCol, out fxFadeBrush) < 0 || fxFadeBrush == IntPtr.Zero)
                        {
                            fxFadeBrush = IntPtr.Zero;
                            return false;
                        }
                    }
                    finally
                    {
                        Util.SafeReleaseCom(ref stopCol);
                    }
                    fxCachedH = h;
                    fxCachedTop = topVal;
                    fxCachedBot = botVal;
                }

                D2D1_COLOR_F transparent = new D2D1_COLOR_F();
                D2D1_RECT_F dstR = new D2D1_RECT_F { left = 0f, top = 0f, right = w, bottom = h };
                D2D1_RECT_F srcR = new D2D1_RECT_F { left = 0f, top = 0f, right = w, bottom = h };
                D2D1_LAYER_PARAMETERS lp = new D2D1_LAYER_PARAMETERS();
                lp.contentBounds = dstR;
                lp.geometricMask = IntPtr.Zero;
                lp.maskAntialiasMode = D2D1_ANTIALIAS_MODE_PER_PRIMITIVE;
                lp.maskTransform = new D2D1_MATRIX_3X2_F { m11 = 1f, m22 = 1f };
                lp.opacity = 1f;
                lp.opacityBrush = fxFadeBrush;
                lp.layerOptions = 0u;

                dcSetTarget(dc, roundTarget);
                dcBeginDraw(dc);
                dcClear(dc, ref transparent);
                Util.ComSlot<PushLayer_Fn>(dc, 40)(dc, ref lp, fxFadeLayer);
                dcDrawBmp1(dc, uploadBmp, ref dstR, 1f, D2D1_INTERPOLATION_MODE_LINEAR, ref srcR, IntPtr.Zero);
                Util.ComSlot<PopLayer_Fn>(dc, 41)(dc);
                int hr = dcEndDraw(dc, IntPtr.Zero, IntPtr.Zero);
                if (hr < 0)
                {
                    HandleEndDrawFailureLocked(hr);
                    return false;
                }

                D2D1_POINT_2U pt0 = new D2D1_POINT_2U();
                D2D1_RECT_U srcU = new D2D1_RECT_U { left = 0u, top = 0u, right = (uint)w, bottom = (uint)h };
                int cHr = stgCopyFromBmp(staging, ref pt0, roundTarget, ref srcU);
                if (cHr < 0)
                {
                    HandleEndDrawFailureLocked(cHr);
                    return false;
                }

                D2D1_MAPPED_RECT mr;
                int mHr = stgMap(staging, D2D1_MAP_OPTIONS_READ, out mr);
                if (mHr < 0 || mr.bits == IntPtr.Zero)
                {
                    HandleEndDrawFailureLocked(mHr);
                    return false;
                }

                try
                {
                    BitmapData obd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                    try
                    {
                        int rowBytes = w * 4;
                        int dstStride = obd.Stride;
                        int srcPitch = (int)mr.pitch;
                        if (srcPitch == rowBytes && dstStride == rowBytes)
                        {
                            RtlMoveMemory(obd.Scan0, mr.bits, (UIntPtr)((long)rowBytes * h));
                        }
                        else
                        {
                            long sBase = mr.bits.ToInt64();
                            long dBase = obd.Scan0.ToInt64();
                            for (int y = 0; y < h; y++)
                                RtlMoveMemory(new IntPtr(dBase + (long)y * dstStride), new IntPtr(sBase + (long)y * srcPitch), (UIntPtr)rowBytes);
                        }
                    }
                    finally
                    {
                        bmp.UnlockBits(obd);
                    }
                }
                finally
                {
                    try { if (stgUnmap != null) stgUnmap(staging); } catch { }
                }

                System.Threading.Interlocked.Increment(ref totalOps);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
