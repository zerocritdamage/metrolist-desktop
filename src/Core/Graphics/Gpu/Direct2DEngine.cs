using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

static partial class Direct2DEngine
{
    static readonly object d2dLock = new object();
    static readonly object warmupPipelineLock = new object();
    static bool enabled = true;
    static bool available = false;
    static volatile bool pipelinesWarmed = false;
    static bool permanentlyUnavailable = false;
    static int recoveryAttempts = 0;
    static string adapterName = "";
    static long totalOps = 0L;

    static IntPtr d3dDev = IntPtr.Zero;
    static IntPtr d3dCtx = IntPtr.Zero;
    static IntPtr dxgiDev = IntPtr.Zero;
    static IntPtr d2dFactory = IntPtr.Zero;
    static IntPtr d2dDevice = IntPtr.Zero;
    static IntPtr dc = IntPtr.Zero;

    static IntPtr uploadBmp = IntPtr.Zero;
    static int uploadW = 0, uploadH = 0;

    static IntPtr scaleTarget = IntPtr.Zero;
    static IntPtr roundTarget = IntPtr.Zero;
    static IntPtr staging = IntPtr.Zero;
    static IntPtr scaleBrush = IntPtr.Zero;
    static int targetW = 0, targetH = 0;

    static IntPtr blurInputBmp = IntPtr.Zero;
    static IntPtr blurEffect = IntPtr.Zero;
    static IntPtr blurOutput = IntPtr.Zero;
    static int blurSide = 0;

    static SetTarget_Fn dcSetTarget;
    static BeginDraw_Fn dcBeginDraw;
    static EndDraw_Fn dcEndDraw;
    static Clear_Fn dcClear;
    static DrawBmp1_Fn dcDrawBmp1;
    static FillRR_Fn dcFillRR;
    static FillEllipse_Fn dcFillEllipse;
    static FillGeom_Fn dcFillGeom;
    static DrawImg_Fn dcDrawImg;
    static CopyFromMem_Fn bmpCopyFromMem;
    static CopyFromBmp_Fn stgCopyFromBmp;
    static Map_Fn stgMap;
    static Unmap_Fn stgUnmap;

    public static bool Enabled
    {
        get { return enabled; }
        set
        {
            lock (d2dLock)
            {
                if (enabled == value) return;
                enabled = value;
                if (!value)
                    ReleaseScratchLocked();
            }
        }
    }

    public static bool IsActive
    {
        get { return enabled && available && dc != IntPtr.Zero; }
    }

    public static bool IsPipelinesWarmed
    {
        get { return pipelinesWarmed && IsActive; }
    }

    public static long TotalOps
    {
        get { return System.Threading.Interlocked.Read(ref totalOps); }
    }

    public static void RecordPresentOp()
    {
        System.Threading.Interlocked.Increment(ref totalOps);
    }

    public static string AdapterName
    {
        get { return adapterName; }
    }

    public static string StatusText
    {
        get
        {
            if (!enabled) return "Disabled - using CPU GDI+";
            if (available && dc != IntPtr.Zero)
                return string.IsNullOrEmpty(adapterName) ? "Direct2D 1.1 hardware" : ("Direct2D 1.1 hardware (" + adapterName + ")");
            return "Unavailable - using CPU GDI+";
        }
    }

    static D2D1_BITMAP_PROPERTIES1 MakeProps(uint options)
    {
        D2D1_BITMAP_PROPERTIES1 p = new D2D1_BITMAP_PROPERTIES1();
        p.pixelFormat.format = DXGI_FORMAT_B8G8R8A8_UNORM;
        p.pixelFormat.alphaMode = D2D1_ALPHA_MODE_PREMULTIPLIED;
        p.dpiX = 96f;
        p.dpiY = 96f;
        p.bitmapOptions = options;
        p.colorContext = IntPtr.Zero;
        return p;
    }

    static void ReleaseScratchLocked()
    {
        ReleaseEffectsLocked();
        if (dc != IntPtr.Zero)
        {
            try { Util.ComSlot<SetTarget_Fn>(dc, 74)(dc, IntPtr.Zero); } catch { }
        }
        Util.SafeReleaseCom(ref blurOutput);
        if (blurEffect != IntPtr.Zero)
        {
            try { Util.ComSlot<SetInput_Fn>(blurEffect, 14)(blurEffect, 0u, IntPtr.Zero, 0); } catch { }
        }
        Util.SafeReleaseCom(ref blurEffect);
        Util.SafeReleaseCom(ref blurInputBmp);
        blurSide = 0;

        Util.SafeReleaseCom(ref scaleBrush);
        Util.SafeReleaseCom(ref staging);
        Util.SafeReleaseCom(ref roundTarget);
        Util.SafeReleaseCom(ref scaleTarget);
        stgCopyFromBmp = null;
        stgMap = null;
        stgUnmap = null;
        targetW = 0;
        targetH = 0;

        Util.SafeReleaseCom(ref uploadBmp);
        bmpCopyFromMem = null;
        uploadW = 0;
        uploadH = 0;
    }

    static void ShutdownLocked(bool resetRecoveryCounter)
    {
        ReleaseScratchLocked();
        dcSetTarget = null;
        dcBeginDraw = null;
        dcEndDraw = null;
        dcClear = null;
        dcDrawBmp1 = null;
        dcFillRR = null;
        dcFillEllipse = null;
        dcFillGeom = null;
        dcDrawImg = null;
        Util.SafeReleaseCom(ref dc);
        Util.SafeReleaseCom(ref d2dDevice);
        Util.SafeReleaseCom(ref d2dFactory);
        Util.SafeReleaseCom(ref dxgiDev);
        Util.SafeReleaseCom(ref d3dCtx);
        Util.SafeReleaseCom(ref d3dDev);
        available = false;
        pipelinesWarmed = false;
        if (resetRecoveryCounter)
        {
            recoveryAttempts = 0;
            permanentlyUnavailable = false;
        }
    }

    static bool EnsureDeviceLocked()
    {
        if (!enabled || permanentlyUnavailable) return false;
        if (available && dc != IntPtr.Zero) return true;
        if (recoveryAttempts >= 3) return false;

        IntPtr adp = IntPtr.Zero;
        try
        {
            uint[] lvls = new uint[] { 0xb100u, 0xb000u, 0xa100u, 0xa000u };
            uint fl;
            int hr = D3D11CreateDevice(
                IntPtr.Zero, D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero,
                D3D11_CREATE_DEVICE_BGRA_SUPPORT, lvls, (uint)lvls.Length, D3D11_SDK_VERSION,
                out d3dDev, out fl, out d3dCtx);
            if (hr < 0 || d3dDev == IntPtr.Zero)
            {
                permanentlyUnavailable = true;
                ShutdownLocked(false);
                return false;
            }

            Guid iidDxgi = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            hr = Util.ComSlot<QI_Fn>(d3dDev, 0)(d3dDev, ref iidDxgi, out dxgiDev);
            if (hr < 0 || dxgiDev == IntPtr.Zero)
            {
                permanentlyUnavailable = true;
                ShutdownLocked(false);
                return false;
            }

            try
            {
                if (Util.ComSlot<GetAdapter_Fn>(dxgiDev, 7)(dxgiDev, out adp) >= 0 && adp != IntPtr.Zero)
                {
                    DXGI_ADAPTER_DESC desc;
                    if (Util.ComSlot<GetDesc_Fn>(adp, 8)(adp, out desc) >= 0 && desc.Description != null)
                        adapterName = desc.Description.Trim();
                }
            }
            catch { }
            finally { Util.SafeReleaseCom(ref adp); }

            Guid iidFac1 = new Guid("bb12d362-daee-4b9a-aa1d-14ba401cfa1f");
            hr = D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, ref iidFac1, IntPtr.Zero, out d2dFactory);
            if (hr < 0 || d2dFactory == IntPtr.Zero)
            {
                permanentlyUnavailable = true;
                ShutdownLocked(false);
                return false;
            }

            hr = Util.ComSlot<CreateDevice_Fn>(d2dFactory, 17)(d2dFactory, dxgiDev, out d2dDevice);
            if (hr < 0 || d2dDevice == IntPtr.Zero)
            {
                permanentlyUnavailable = true;
                ShutdownLocked(false);
                return false;
            }

            hr = Util.ComSlot<CreateDC_Fn>(d2dDevice, 4)(d2dDevice, D2D1_DEVICE_CONTEXT_OPTIONS_NONE, out dc);
            if (hr < 0 || dc == IntPtr.Zero)
            {
                permanentlyUnavailable = true;
                ShutdownLocked(false);
                return false;
            }

            Util.ComSlot<SetAntialiasMode_Fn>(dc, 32)(dc, D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
            dcSetTarget = Util.ComSlot<SetTarget_Fn>(dc, 74);
            dcBeginDraw = Util.ComSlot<BeginDraw_Fn>(dc, 48);
            dcEndDraw = Util.ComSlot<EndDraw_Fn>(dc, 49);
            dcClear = Util.ComSlot<Clear_Fn>(dc, 47);
            dcDrawBmp1 = Util.ComSlot<DrawBmp1_Fn>(dc, 85);
            dcFillRR = Util.ComSlot<FillRR_Fn>(dc, 19);
            dcFillEllipse = Util.ComSlot<FillEllipse_Fn>(dc, 21);
            dcFillGeom = Util.ComSlot<FillGeom_Fn>(dc, 23);
            dcDrawImg = Util.ComSlot<DrawImg_Fn>(dc, 83);
            available = true;
            return true;
        }
        catch
        {
            Util.SafeReleaseCom(ref adp);
            permanentlyUnavailable = true;
            ShutdownLocked(false);
            return false;
        }
    }

    static bool EnsureUploadBitmapLocked(int reqW, int reqH)
    {
        if (uploadBmp != IntPtr.Zero && reqW <= uploadW && reqH <= uploadH)
            return true;

        int nextW = Math.Max(reqW, uploadW > 0 ? uploadW : 256);
        int nextH = Math.Max(reqH, uploadH > 0 ? uploadH : 256);
        Util.SafeReleaseCom(ref uploadBmp);
        uploadW = 0;
        uploadH = 0;

        D2D1_BITMAP_PROPERTIES1 props = MakeProps(D2D1_BITMAP_OPTIONS_NONE);
        D2D1_SIZE_U sz = new D2D1_SIZE_U { width = (uint)nextW, height = (uint)nextH };
        int hr = Util.ComSlot<CreateBmp1_Fn>(dc, 57)(dc, sz, IntPtr.Zero, 0u, ref props, out uploadBmp);
        if (hr < 0 || uploadBmp == IntPtr.Zero)
        {
            Util.SafeReleaseCom(ref uploadBmp);
            return false;
        }
        uploadW = nextW;
        uploadH = nextH;
        bmpCopyFromMem = Util.ComSlot<CopyFromMem_Fn>(uploadBmp, 10);
        return true;
    }

    static bool EnsureWorkTargetsLocked(int reqW, int reqH, bool needBrush)
    {
        if (reqW > targetW || reqH > targetH || scaleTarget == IntPtr.Zero || roundTarget == IntPtr.Zero || staging == IntPtr.Zero)
        {
            int nextW = Math.Max(reqW, targetW > 0 ? targetW : 256);
            int nextH = Math.Max(reqH, targetH > 0 ? targetH : 256);
            Util.ComSlot<SetTarget_Fn>(dc, 74)(dc, IntPtr.Zero);
            Util.SafeReleaseCom(ref scaleBrush);
            Util.SafeReleaseCom(ref staging);
            Util.SafeReleaseCom(ref roundTarget);
            Util.SafeReleaseCom(ref scaleTarget);
            targetW = 0;
            targetH = 0;

            D2D1_SIZE_U sz = new D2D1_SIZE_U { width = (uint)nextW, height = (uint)nextH };
            D2D1_BITMAP_PROPERTIES1 pTgt = MakeProps(D2D1_BITMAP_OPTIONS_TARGET);
            D2D1_BITMAP_PROPERTIES1 pStg = MakeProps(D2D1_BITMAP_OPTIONS_CPU_READ | D2D1_BITMAP_OPTIONS_CANNOT_DRAW);

            if (Util.ComSlot<CreateBmp1_Fn>(dc, 57)(dc, sz, IntPtr.Zero, 0u, ref pTgt, out scaleTarget) < 0 || scaleTarget == IntPtr.Zero ||
                Util.ComSlot<CreateBmp1_Fn>(dc, 57)(dc, sz, IntPtr.Zero, 0u, ref pTgt, out roundTarget) < 0 || roundTarget == IntPtr.Zero ||
                Util.ComSlot<CreateBmp1_Fn>(dc, 57)(dc, sz, IntPtr.Zero, 0u, ref pStg, out staging) < 0 || staging == IntPtr.Zero)
            {
                Util.SafeReleaseCom(ref staging);
                Util.SafeReleaseCom(ref roundTarget);
                Util.SafeReleaseCom(ref scaleTarget);
                return false;
            }
            targetW = nextW;
            targetH = nextH;
            stgCopyFromBmp = Util.ComSlot<CopyFromBmp_Fn>(staging, 8);
            stgMap = Util.ComSlot<Map_Fn>(staging, 14);
            stgUnmap = Util.ComSlot<Unmap_Fn>(staging, 15);
        }

        if (needBrush && scaleBrush == IntPtr.Zero)
        {
            D2D1_BITMAP_BRUSH_PROPERTIES bbp = new D2D1_BITMAP_BRUSH_PROPERTIES
            {
                extendModeX = D2D1_EXTEND_MODE_CLAMP,
                extendModeY = D2D1_EXTEND_MODE_CLAMP,
                interpolationMode = D2D1_BITMAP_INTERPOLATION_MODE_LINEAR
            };
            if (Util.ComSlot<CreateBmpBrush_Fn>(dc, 7)(dc, scaleTarget, ref bbp, IntPtr.Zero, out scaleBrush) < 0 || scaleBrush == IntPtr.Zero)
            {
                Util.SafeReleaseCom(ref scaleBrush);
                return false;
            }
        }
        return true;
    }

    static bool UploadBitmapRectLocked(Bitmap src, Rectangle srcRect)
    {
        if (!EnsureUploadBitmapLocked(srcRect.Width, srcRect.Height)) return false;
        BitmapData bd = null;
        try
        {
            bd = src.LockBits(srcRect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            if (bd.Stride <= 0) return false;
            D2D1_RECT_U dstU = new D2D1_RECT_U { left = 0u, top = 0u, right = (uint)srcRect.Width, bottom = (uint)srcRect.Height };
            int hr = bmpCopyFromMem(uploadBmp, ref dstU, bd.Scan0, (uint)bd.Stride);
            return hr >= 0;
        }
        finally
        {
            if (bd != null)
            {
                try { src.UnlockBits(bd); } catch { }
            }
        }
    }

    static Bitmap ReadBackTargetLocked(IntPtr tgt, int w, int h, out int hrOut)
    {
        hrOut = 0;
        D2D1_POINT_2U pt0 = new D2D1_POINT_2U();
        D2D1_RECT_U srcU = new D2D1_RECT_U { left = 0u, top = 0u, right = (uint)w, bottom = (uint)h };
        hrOut = stgCopyFromBmp(staging, ref pt0, tgt, ref srcU);
        if (hrOut < 0) return null;

        D2D1_MAPPED_RECT mr;
        hrOut = stgMap(staging, D2D1_MAP_OPTIONS_READ, out mr);
        if (hrOut < 0 || mr.bits == IntPtr.Zero) return null;

        Bitmap result = null;
        try
        {
            result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            BitmapData obd = result.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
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
                result.UnlockBits(obd);
            }
            return result;
        }
        catch
        {
            if (result != null) { result.Dispose(); }
            return null;
        }
        finally
        {
            try { if (stgUnmap != null) stgUnmap(staging); } catch { }
        }
    }

    static void HandleEndDrawFailureLocked(int hr)
    {
        if (hr == D2DERR_RECREATE_TARGET)
        {
            recoveryAttempts++;
            ShutdownLocked(false);
        }
    }

    public static bool WarmUp()
    {
        lock (d2dLock)
        {
            return EnsureDeviceLocked();
        }
    }

#if METROLIST_DEV
    public static void GetDiagnosticStats(out bool active, out string adapter, out int surfW, out int surfH, out int blurSz, out long estScratchBytes)
    {
        lock (d2dLock)
        {
            active = enabled && available && dc != IntPtr.Zero;
            adapter = adapterName ?? "";
            surfW = targetW;
            surfH = targetH;
            blurSz = blurSide;
            long bytes = 0L;
            if (uploadBmp != IntPtr.Zero && uploadW > 0 && uploadH > 0)
                bytes += (long)uploadW * uploadH * 4L;
            if (targetW > 0 && targetH > 0)
            {
                if (scaleTarget != IntPtr.Zero) bytes += (long)targetW * targetH * 4L;
                if (roundTarget != IntPtr.Zero) bytes += (long)targetW * targetH * 4L;
                if (staging != IntPtr.Zero) bytes += (long)targetW * targetH * 4L;
            }
            if (blurInputBmp != IntPtr.Zero && blurSide > 0)
                bytes += (long)blurSide * blurSide * 4L;
            estScratchBytes = bytes;
        }
    }
#endif

    public static bool WarmUpPipelines()
    {
        if (!enabled) return false;
        lock (warmupPipelineLock)
        {
            if (!WarmUp()) return false;
            if (pipelinesWarmed) return true;
            try
            {
                using (Bitmap dummy = new Bitmap(64, 64, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    using (Graphics g = Graphics.FromImage(dummy))
                        g.Clear(Color.FromArgb(255, 80, 140, 220));

                    Rectangle fullSrc = new Rectangle(0, 0, 64, 64);
                    Bitmap rBmp = TryBuildRoundedBitmap(dummy, fullSrc, 48, 48, 8f, false);
                    if (rBmp != null) rBmp.Dispose();

                    PointF[] oct = new PointF[8];
                    for (int i = 0; i < 8; i++)
                    {
                        double a = (Math.PI * 2.0 * i) / 8.0;
                        oct[i] = new PointF(24f + (float)(22.0 * Math.Cos(a)), 24f + (float)(22.0 * Math.Sin(a)));
                    }
                    Bitmap pBmp = TryBuildPolygonBitmap(dummy, fullSrc, 48, 48, new RectangleF(1f, 1f, 46f, 46f), oct);
                    if (pBmp != null) pBmp.Dispose();

                    Bitmap bBmp = TryBlurBitmap(dummy, 32, 8f);
                    if (bBmp != null) bBmp.Dispose();

                    TryApplyVerticalAlphaFadeInPlace(dummy, 8, 8);
                }
                bool dwReady = Direct2DTextRenderer.IsAvailable;
                if (dwReady) { float dw, dh; Direct2DTextRenderer.Measure("Warm", Theme.Body, 200f, true, out dw, out dh); }
                TrimScratch();
                pipelinesWarmed = true;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public static void TrimScratch()
    {
        lock (d2dLock)
        {
            ReleaseScratchLocked();
        }
        Direct2DTextRenderer.TrimCache();
    }

    public static void Shutdown()
    {
        lock (d2dLock)
        {
            ShutdownLocked(true);
        }
        Direct2DPresenter.ShutdownSharedFactory();
        Direct2DPresenter.ResetContentionBackoff();
    }

    static bool ValidateSourceAndSize(Bitmap src, Rectangle srcRect, int w, int h)
    {
        if (!enabled || src == null || w < 2 || h < 2 || w > 2048 || h > 2048) return false;
        if (srcRect.Width <= 0 || srcRect.Height <= 0 || srcRect.Width > 4096 || srcRect.Height > 4096) return false;
        return srcRect.X >= 0 && srcRect.Y >= 0 && srcRect.Right <= src.Width && srcRect.Bottom <= src.Height;
    }

    static bool ScaleSourceToTargetLocked(Bitmap src, Rectangle srcRect, RectangleF dstRect, int workW, int workH, bool needBrush)
    {
        if (!UploadBitmapRectLocked(src, srcRect)) return false;
        if (!EnsureWorkTargetsLocked(workW, workH, needBrush)) return false;

        D2D1_COLOR_F transparent = new D2D1_COLOR_F();
        D2D1_RECT_F dstR = new D2D1_RECT_F { left = dstRect.X, top = dstRect.Y, right = dstRect.Right, bottom = dstRect.Bottom };
        D2D1_RECT_F srcR = new D2D1_RECT_F { left = 0f, top = 0f, right = srcRect.Width, bottom = srcRect.Height };

        dcSetTarget(dc, scaleTarget);
        dcBeginDraw(dc);
        dcClear(dc, ref transparent);
        dcDrawBmp1(dc, uploadBmp, ref dstR, 1f, D2D1_INTERPOLATION_MODE_HIGH_QUALITY_CUBIC, ref srcR, IntPtr.Zero);
        int hr = dcEndDraw(dc, IntPtr.Zero, IntPtr.Zero);
        if (hr < 0)
        {
            HandleEndDrawFailureLocked(hr);
            return false;
        }
        return true;
    }

    public static Bitmap TryScaleBitmap(Bitmap src, Rectangle srcRect, int w, int h)
    {
        if (!ValidateSourceAndSize(src, srcRect, w, h)) return null;

        lock (d2dLock)
        {
            if (!EnsureDeviceLocked()) return null;
            try
            {
                if (!ScaleSourceToTargetLocked(src, srcRect, new RectangleF(0f, 0f, w, h), w, h, false))
                    return null;

                int readHr;
                Bitmap outBmp = ReadBackTargetLocked(scaleTarget, w, h, out readHr);
                if (readHr < 0) HandleEndDrawFailureLocked(readHr);
                if (outBmp != null) System.Threading.Interlocked.Increment(ref totalOps);
                return outBmp;
            }
            catch
            {
                return null;
            }
        }
    }

    public static Bitmap TryBuildRoundedBitmap(Bitmap src, Rectangle srcRect, int w, int h, float radius, bool isCircle)
    {
        if (!ValidateSourceAndSize(src, srcRect, w, h)) return null;

        lock (d2dLock)
        {
            if (!EnsureDeviceLocked()) return null;
            try
            {
                if (!ScaleSourceToTargetLocked(src, srcRect, new RectangleF(0f, 0f, w, h), w, h, true))
                    return null;

                D2D1_COLOR_F transparent = new D2D1_COLOR_F();
                D2D1_RECT_F dstR = new D2D1_RECT_F { left = 0f, top = 0f, right = w, bottom = h };
                dcSetTarget(dc, roundTarget);
                dcBeginDraw(dc);
                dcClear(dc, ref transparent);
                if (isCircle)
                {
                    D2D1_ELLIPSE el = new D2D1_ELLIPSE { pointX = w * 0.5f, pointY = h * 0.5f, radiusX = w * 0.5f, radiusY = h * 0.5f };
                    dcFillEllipse(dc, ref el, scaleBrush);
                }
                else
                {
                    float rad = Math.Max(0.5f, Math.Min(radius, Math.Min(w, h) * 0.5f));
                    D2D1_ROUNDED_RECT rr = new D2D1_ROUNDED_RECT { rect = dstR, radiusX = rad, radiusY = rad };
                    dcFillRR(dc, ref rr, scaleBrush);
                }
                int hr = dcEndDraw(dc, IntPtr.Zero, IntPtr.Zero);
                if (hr < 0)
                {
                    HandleEndDrawFailureLocked(hr);
                    return null;
                }

                int readHr;
                Bitmap outBmp = ReadBackTargetLocked(roundTarget, w, h, out readHr);
                if (readHr < 0) HandleEndDrawFailureLocked(readHr);
                if (outBmp != null) System.Threading.Interlocked.Increment(ref totalOps);
                return outBmp;
            }
            catch
            {
                return null;
            }
        }
    }

    static bool EnsureBlurResourcesLocked(int side)
    {
        if (blurInputBmp != IntPtr.Zero && blurEffect != IntPtr.Zero && blurOutput != IntPtr.Zero && blurSide == side)
            return true;

        Util.ComSlot<SetTarget_Fn>(dc, 74)(dc, IntPtr.Zero);
        Util.SafeReleaseCom(ref blurOutput);
        if (blurEffect != IntPtr.Zero)
        {
            try { Util.ComSlot<SetInput_Fn>(blurEffect, 14)(blurEffect, 0u, IntPtr.Zero, 0); } catch { }
        }
        Util.SafeReleaseCom(ref blurEffect);
        Util.SafeReleaseCom(ref blurInputBmp);
        blurSide = 0;

        D2D1_SIZE_U sz = new D2D1_SIZE_U { width = (uint)side, height = (uint)side };
        D2D1_BITMAP_PROPERTIES1 pTgt = MakeProps(D2D1_BITMAP_OPTIONS_TARGET);
        if (Util.ComSlot<CreateBmp1_Fn>(dc, 57)(dc, sz, IntPtr.Zero, 0u, ref pTgt, out blurInputBmp) < 0 || blurInputBmp == IntPtr.Zero)
        {
            Util.SafeReleaseCom(ref blurInputBmp);
            return false;
        }

        Guid clsidBlur = new Guid("1feb6d69-2fe6-4ac9-8c58-1d7f93e7a6a5");
        if (Util.ComSlot<CreateEffect_Fn>(dc, 63)(dc, ref clsidBlur, out blurEffect) < 0 || blurEffect == IntPtr.Zero)
        {
            Util.SafeReleaseCom(ref blurEffect);
            Util.SafeReleaseCom(ref blurInputBmp);
            return false;
        }

        Util.ComSlot<SetInput_Fn>(blurEffect, 14)(blurEffect, 0u, blurInputBmp, 1);

        GCHandle hOpt = GCHandle.Alloc(D2D1_GAUSSIANBLUR_OPTIMIZATION_BALANCED, GCHandleType.Pinned);
        GCHandle hBm = GCHandle.Alloc(D2D1_BORDER_MODE_HARD, GCHandleType.Pinned);
        try
        {
            Util.ComSlot<SetVal_Fn>(blurEffect, 9)(blurEffect, D2D1_GAUSSIANBLUR_PROP_OPTIMIZATION, 0u, hOpt.AddrOfPinnedObject(), 4u);
            Util.ComSlot<SetVal_Fn>(blurEffect, 9)(blurEffect, D2D1_GAUSSIANBLUR_PROP_BORDER_MODE, 0u, hBm.AddrOfPinnedObject(), 4u);
        }
        finally
        {
            hOpt.Free();
            hBm.Free();
        }

        Util.ComSlot<GetOutput_Fn>(blurEffect, 18)(blurEffect, out blurOutput);
        if (blurOutput == IntPtr.Zero)
        {
            Util.SafeReleaseCom(ref blurEffect);
            Util.SafeReleaseCom(ref blurInputBmp);
            return false;
        }
        blurSide = side;
        return true;
    }

    public static Bitmap TryBuildPolygonBitmap(Bitmap src, Rectangle srcRect, int outW, int outH, RectangleF polyRect, PointF[] polyPts)
    {
        if (polyPts == null || polyPts.Length < 3 || !ValidateSourceAndSize(src, srcRect, outW, outH)) return null;

        lock (d2dLock)
        {
            if (!EnsureDeviceLocked()) return null;
            IntPtr pg = IntPtr.Zero;
            IntPtr sink = IntPtr.Zero;
            try
            {
                if (!ScaleSourceToTargetLocked(src, srcRect, polyRect, outW, outH, true))
                    return null;

                D2D1_COLOR_F transparent = new D2D1_COLOR_F();
                int hr = Util.ComSlot<CreatePathGeom_Fn>(d2dFactory, 10)(d2dFactory, out pg);
                if (hr < 0 || pg == IntPtr.Zero) return null;
                hr = Util.ComSlot<OpenSink_Fn>(pg, 17)(pg, out sink);
                if (hr < 0 || sink == IntPtr.Zero) return null;

                D2D1_POINT_2F[] dPts = new D2D1_POINT_2F[polyPts.Length];
                for (int i = 0; i < polyPts.Length; i++)
                    dPts[i] = new D2D1_POINT_2F { x = polyPts[i].X, y = polyPts[i].Y };

                Util.ComSlot<BeginFig_Fn>(sink, 5)(sink, dPts[0], 0u);
                GCHandle hPts = GCHandle.Alloc(dPts, GCHandleType.Pinned);
                try
                {
                    Util.ComSlot<AddLines_Fn>(sink, 6)(sink, new IntPtr(hPts.AddrOfPinnedObject().ToInt64() + 8), (uint)(dPts.Length - 1));
                }
                finally
                {
                    hPts.Free();
                }
                Util.ComSlot<EndFig_Fn>(sink, 8)(sink, 1u);
                hr = Util.ComSlot<CloseSink_Fn>(sink, 9)(sink);
                Util.SafeReleaseCom(ref sink);
                if (hr < 0) return null;

                dcSetTarget(dc, roundTarget);
                dcBeginDraw(dc);
                dcClear(dc, ref transparent);
                dcFillGeom(dc, pg, scaleBrush, IntPtr.Zero);
                hr = dcEndDraw(dc, IntPtr.Zero, IntPtr.Zero);
                if (hr < 0)
                {
                    HandleEndDrawFailureLocked(hr);
                    return null;
                }

                int readHr;
                Bitmap outBmp = ReadBackTargetLocked(roundTarget, outW, outH, out readHr);
                if (readHr < 0) HandleEndDrawFailureLocked(readHr);
                if (outBmp != null) System.Threading.Interlocked.Increment(ref totalOps);
                return outBmp;
            }
            catch
            {
                return null;
            }
            finally
            {
                Util.SafeReleaseCom(ref sink);
                Util.SafeReleaseCom(ref pg);
            }
        }
    }

    public static Bitmap TryBlurBitmap(Bitmap src, int side, float stdDev)
    {
        if (!enabled || src == null || side < 16 || side > 512) return null;
        if (src.Width <= 1 || src.Height <= 1 || src.Width > 4096 || src.Height > 4096) return null;

        lock (d2dLock)
        {
            if (!EnsureDeviceLocked()) return null;
            try
            {
                Rectangle fullSrc = new Rectangle(0, 0, src.Width, src.Height);
                if (!UploadBitmapRectLocked(src, fullSrc)) return null;
                if (!EnsureWorkTargetsLocked(side, side, false)) return null;
                if (!EnsureBlurResourcesLocked(side)) return null;

                D2D1_COLOR_F transparent = new D2D1_COLOR_F();
                D2D1_RECT_F dstR = new D2D1_RECT_F { left = 0f, top = 0f, right = side, bottom = side };
                D2D1_RECT_F srcR = new D2D1_RECT_F { left = 0f, top = 0f, right = src.Width, bottom = src.Height };

                dcSetTarget(dc, blurInputBmp);
                dcBeginDraw(dc);
                dcClear(dc, ref transparent);
                dcDrawBmp1(dc, uploadBmp, ref dstR, 1f, D2D1_INTERPOLATION_MODE_LINEAR, ref srcR, IntPtr.Zero);
                int hr = dcEndDraw(dc, IntPtr.Zero, IntPtr.Zero);
                if (hr < 0)
                {
                    HandleEndDrawFailureLocked(hr);
                    return null;
                }

                float clampedDev = Math.Max(0.5f, Math.Min(64f, stdDev));
                GCHandle hDev = GCHandle.Alloc(clampedDev, GCHandleType.Pinned);
                try
                {
                    Util.ComSlot<SetVal_Fn>(blurEffect, 9)(blurEffect, D2D1_GAUSSIANBLUR_PROP_STANDARD_DEVIATION, 0u, hDev.AddrOfPinnedObject(), 4u);
                }
                finally
                {
                    hDev.Free();
                }

                D2D1_POINT_2F pt0 = new D2D1_POINT_2F();
                dcSetTarget(dc, roundTarget);
                dcBeginDraw(dc);
                dcClear(dc, ref transparent);
                dcDrawImg(dc, blurOutput, ref pt0, IntPtr.Zero, D2D1_INTERPOLATION_MODE_LINEAR, D2D1_COMPOSITE_MODE_SOURCE_OVER);
                hr = dcEndDraw(dc, IntPtr.Zero, IntPtr.Zero);
                if (hr < 0)
                {
                    HandleEndDrawFailureLocked(hr);
                    return null;
                }

                int readHr;
                Bitmap outBmp = ReadBackTargetLocked(roundTarget, side, side, out readHr);
                if (readHr < 0) HandleEndDrawFailureLocked(readHr);
                if (outBmp != null) System.Threading.Interlocked.Increment(ref totalOps);
                return outBmp;
            }
            catch
            {
                return null;
            }
        }
    }
}
