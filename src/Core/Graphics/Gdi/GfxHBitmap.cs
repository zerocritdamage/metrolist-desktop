using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static partial class Gfx
{
    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int x, y; public POINT(int px, int py) { x = px; y = py; } }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int cx, cy; public SIZE(int w, int h) { cx = w; cy = h; } }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int biSize;
        public int biWidth;
        public int biHeight;
        public short biPlanes;
        public short biBitCount;
        public int biCompression;
        public int biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public int biClrUsed;
        public int biClrImportant;
    }

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    internal static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

    [DllImport("gdi32.dll")]
    internal static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

    [DllImport("gdi32.dll")]
    static extern bool BitBlt(IntPtr hdcDest, int x, int y, int w, int h, IntPtr hdcSrc, int x1, int y1, int rop);

    [DllImport("gdi32.dll")]
    static extern bool StretchBlt(IntPtr hdcDest, int xDest, int yDest, int wDest, int hDest, IntPtr hdcSrc, int xSrc, int ySrc, int wSrc, int hSrc, int rop);

    [DllImport("gdi32.dll")]
    static extern int SetStretchBltMode(IntPtr hdc, int mode);

    [DllImport("msimg32.dll")]
    static extern bool AlphaBlend(IntPtr hdcDest, int xDest, int yDest, int wDest, int hDest, IntPtr hdcSrc, int xSrc, int ySrc, int wSrc, int hSrc, BLENDFUNCTION bf);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
    static extern void CopyMemory(IntPtr dst, IntPtr src, UIntPtr len);

    public static void PushLayeredDC(IntPtr hwnd, IntPtr srcDc, int left, int top, int width, int height, byte alpha)
    {
        if (hwnd == IntPtr.Zero || srcDc == IntPtr.Zero || width <= 0 || height <= 0) return;
        IntPtr screenDc = IntPtr.Zero;
        try
        {
            screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return;
            POINT topPos = new POINT(left, top);
            SIZE sz = new SIZE(width, height);
            POINT srcPt = new POINT(0, 0);
            BLENDFUNCTION blend = new BLENDFUNCTION
            {
                BlendOp = 0,
                BlendFlags = 0,
                SourceConstantAlpha = alpha,
                AlphaFormat = 1
            };
            UpdateLayeredWindow(hwnd, screenDc, ref topPos, ref sz, srcDc, ref srcPt, 0, ref blend, 2);
        }
        catch { }
        finally
        {
            if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    public static void PushLayeredBitmap(IntPtr hwnd, Bitmap bmp, int left, int top, byte alpha)
    {
        if (hwnd == IntPtr.Zero || bmp == null || bmp.Width <= 0 || bmp.Height <= 0) return;
        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hBmp = IntPtr.Zero;
        IntPtr oldBmp = IntPtr.Zero;
        try
        {
            screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return;
            memDc = CreateCompatibleDC(screenDc);
            hBmp = (bmp.PixelFormat == PixelFormat.Format32bppPArgb)
                ? CreatePArgbHBitmap(bmp)
                : bmp.GetHbitmap(Color.FromArgb(0));
            if (hBmp == IntPtr.Zero) return;
            oldBmp = SelectObject(memDc, hBmp);
            POINT topPos = new POINT(left, top);
            SIZE sz = new SIZE(bmp.Width, bmp.Height);
            POINT srcPt = new POINT(0, 0);
            BLENDFUNCTION blend = new BLENDFUNCTION
            {
                BlendOp = 0,
                BlendFlags = 0,
                SourceConstantAlpha = alpha,
                AlphaFormat = 1
            };
            UpdateLayeredWindow(hwnd, screenDc, ref topPos, ref sz, memDc, ref srcPt, 0, ref blend, 2);
        }
        catch { }
        finally
        {
            if (oldBmp != IntPtr.Zero) SelectObject(memDc, oldBmp);
            if (hBmp != IntPtr.Zero) DeleteObject(hBmp);
            if (memDc != IntPtr.Zero) DeleteDC(memDc);
            if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    static IntPtr CreateEmptyPArgbHBitmap(int w, int h, out IntPtr bits)
    {
        bits = IntPtr.Zero;
        if (w <= 0 || h <= 0) return IntPtr.Zero;
        BITMAPINFOHEADER bmi = new BITMAPINFOHEADER();
        bmi.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
        bmi.biWidth = w;
        bmi.biHeight = -h;
        bmi.biPlanes = 1;
        bmi.biBitCount = 32;
        IntPtr hbm = CreateDIBSection(IntPtr.Zero, ref bmi, 0, out bits, IntPtr.Zero, 0);
        if (hbm == IntPtr.Zero || bits == IntPtr.Zero)
        {
            if (hbm != IntPtr.Zero) DeleteObject(hbm);
            bits = IntPtr.Zero;
            return IntPtr.Zero;
        }
        return hbm;
    }

    public static IntPtr CreateEmptyPArgbHBitmap(int w, int h)
    {
        IntPtr bits;
        return CreateEmptyPArgbHBitmap(w, h, out bits);
    }

    /// <summary>
    /// Creates a top-down 32bpp PArgb GDI DIBSection matching src pixels for fast AlphaBlend compositing.
    /// </summary>
    public static IntPtr CreatePArgbHBitmap(Bitmap src)
    {
        if (src == null || src.Width <= 0 || src.Height <= 0) return IntPtr.Zero;
        IntPtr bits;
        IntPtr hbm = CreateEmptyPArgbHBitmap(src.Width, src.Height, out bits);
        if (hbm == IntPtr.Zero) return IntPtr.Zero;
        try
        {
            BitmapData bd = src.LockBits(new Rectangle(0, 0, src.Width, src.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                int rowBytes = src.Width * 4;
                if (bd.Stride == rowBytes)
                {
                    CopyMemory(bits, bd.Scan0, (UIntPtr)((long)rowBytes * src.Height));
                }
                else
                {
                    long srcBase = bd.Scan0.ToInt64();
                    long dstBase = bits.ToInt64();
                    for (int y = 0; y < src.Height; y++)
                        CopyMemory(new IntPtr(dstBase + (long)y * rowBytes), new IntPtr(srcBase + (long)y * bd.Stride), (UIntPtr)rowBytes);
                }
            }
            finally
            {
                src.UnlockBits(bd);
            }
            return hbm;
        }
        catch
        {
            DeleteObject(hbm);
            return IntPtr.Zero;
        }
    }

    public static void DeleteGdiObject(IntPtr hObj)
    {
        if (hObj != IntPtr.Zero) DeleteObject(hObj);
    }

    public static void DeleteHBitmap(ref IntPtr hbm)
    {
        if (hbm != IntPtr.Zero)
        {
            DeleteObject(hbm);
            hbm = IntPtr.Zero;
        }
    }

    public static bool CreateDibSurface(int w, int h, out IntPtr dc, out IntPtr hBmp, out IntPtr oldBmp, out IntPtr bits)
    {
        dc = IntPtr.Zero;
        hBmp = IntPtr.Zero;
        oldBmp = IntPtr.Zero;
        bits = IntPtr.Zero;
        if (w <= 0 || h <= 0) return false;
        IntPtr screenDc = GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero) return false;
        try
        {
            dc = CreateCompatibleDC(screenDc);
            if (dc == IntPtr.Zero) return false;
            hBmp = CreateEmptyPArgbHBitmap(w, h, out bits);
            if (hBmp == IntPtr.Zero || bits == IntPtr.Zero)
            {
                DisposeDibSurface(ref dc, ref hBmp, ref oldBmp);
                bits = IntPtr.Zero;
                return false;
            }
            oldBmp = SelectObject(dc, hBmp);
            return true;
        }
        catch
        {
            DisposeDibSurface(ref dc, ref hBmp, ref oldBmp);
            bits = IntPtr.Zero;
            return false;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    public static void DisposeDibSurface(ref IntPtr dc, ref IntPtr hBmp, ref IntPtr oldBmp)
    {
        if (dc != IntPtr.Zero)
        {
            if (oldBmp != IntPtr.Zero)
            {
                try { SelectObject(dc, oldBmp); } catch { }
                oldBmp = IntPtr.Zero;
            }
            if (hBmp != IntPtr.Zero)
            {
                try { DeleteObject(hBmp); } catch { }
                hBmp = IntPtr.Zero;
            }
            try { DeleteDC(dc); } catch { }
            dc = IntPtr.Zero;
        }
        else if (hBmp != IntPtr.Zero)
        {
            try { DeleteObject(hBmp); } catch { }
            hBmp = IntPtr.Zero;
        }
    }

    public static void ReplacePArgbHBitmap(ref IntPtr hbm, Bitmap src)
    {
        DeleteHBitmap(ref hbm);
        if (src != null)
            hbm = CreatePArgbHBitmap(src);
    }

    public static IntPtr CreateScaledPArgbHBitmap(Bitmap src, int w, int h)
    {
        if (src == null || w <= 0 || h <= 0) return IntPtr.Zero;
        using (Bitmap tmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
        {
            using (Graphics sg = Graphics.FromImage(tmp))
            {
                sg.InterpolationMode = InterpolationMode.Bilinear;
                sg.CompositingMode = CompositingMode.SourceCopy;
                sg.DrawImage(src, new Rectangle(0, 0, w, h));
            }
            return CreatePArgbHBitmap(tmp);
        }
    }

    static bool TryGetTranslationOffset(Graphics g, out int offX, out int offY)
    {
        offX = 0;
        offY = 0;
        using (Matrix m = g.Transform)
        {
            float[] el = m.Elements;
            if (Math.Abs(el[0] - 1f) > 0.001f || Math.Abs(el[1]) > 0.001f ||
                Math.Abs(el[2]) > 0.001f || Math.Abs(el[3] - 1f) > 0.001f)
                return false;
            offX = (int)Math.Round(el[4]);
            offY = (int)Math.Round(el[5]);
            return true;
        }
    }

    /// <summary>
    /// Fast GDI AlphaBlend composite from a pre-multiplied DIBSection when Graphics has an identity/translated transform.
    /// </summary>
    public static bool TryAlphaBlendHBitmap(Graphics g, IntPtr hbm, int srcW, int srcH, Rectangle dest, Rectangle src, byte alpha, bool perPixelAlpha)
    {
        int offX, offY;
        if (g == null || hbm == IntPtr.Zero || alpha == 0 || dest.Width <= 0 || dest.Height <= 0 ||
            src.Width <= 0 || src.Height <= 0 || src.X < 0 || src.Y < 0 || src.Right > srcW || src.Bottom > srcH ||
            !TryGetTranslationOffset(g, out offX, out offY))
            return false;
        IntPtr hdcDest = IntPtr.Zero;
        IntPtr hdcSrc = IntPtr.Zero;
        IntPtr old = IntPtr.Zero;
        try
        {
            hdcDest = g.GetHdc();
            if (hdcDest == IntPtr.Zero) return false;
            hdcSrc = CreateCompatibleDC(hdcDest);
            if (hdcSrc == IntPtr.Zero) return false;
            old = SelectObject(hdcSrc, hbm);
            BLENDFUNCTION bf = new BLENDFUNCTION();
            bf.BlendOp = 0;
            bf.BlendFlags = 0;
            bf.SourceConstantAlpha = alpha;
            bf.AlphaFormat = (byte)(perPixelAlpha ? 1 : 0);
            return AlphaBlend(hdcDest, dest.X + offX, dest.Y + offY, dest.Width, dest.Height, hdcSrc, src.X, src.Y, src.Width, src.Height, bf);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (hdcSrc != IntPtr.Zero)
            {
                if (old != IntPtr.Zero) SelectObject(hdcSrc, old);
                DeleteDC(hdcSrc);
            }
            if (hdcDest != IntPtr.Zero)
                g.ReleaseHdc(hdcDest);
        }
    }

    /// <summary>
    /// Blends two downscaled backdrop DIBSections into a small work buffer and StretchBlts to fullDest in one HDC pass.
    /// </summary>
    public static bool TryBlendStretchHBitmap(Graphics g, IntPtr hBgSm, IntPtr hScrimSm, IntPtr hWorkSm, int smW, int smH, Rectangle fullDest, byte alpha)
    {
        int offX, offY;
        if (g == null || hBgSm == IntPtr.Zero || hScrimSm == IntPtr.Zero || hWorkSm == IntPtr.Zero ||
            alpha == 0 || smW <= 0 || smH <= 0 || fullDest.Width <= 0 || fullDest.Height <= 0 ||
            !TryGetTranslationOffset(g, out offX, out offY))
            return false;
        IntPtr hdcDest = IntPtr.Zero;
        IntPtr hdcWork = IntPtr.Zero;
        IntPtr hdcSrc = IntPtr.Zero;
        IntPtr oldW = IntPtr.Zero;
        IntPtr oldS = IntPtr.Zero;
        try
        {
            hdcDest = g.GetHdc();
            if (hdcDest == IntPtr.Zero) return false;
            hdcWork = CreateCompatibleDC(hdcDest);
            hdcSrc = CreateCompatibleDC(hdcDest);
            if (hdcWork == IntPtr.Zero || hdcSrc == IntPtr.Zero) return false;
            oldW = SelectObject(hdcWork, hWorkSm);
            oldS = SelectObject(hdcSrc, hBgSm);
            BitBlt(hdcWork, 0, 0, smW, smH, hdcSrc, 0, 0, 0x00CC0020);
            SelectObject(hdcSrc, hScrimSm);
            BLENDFUNCTION bf = new BLENDFUNCTION();
            bf.BlendOp = 0;
            bf.BlendFlags = 0;
            bf.SourceConstantAlpha = alpha;
            bf.AlphaFormat = 1;
            AlphaBlend(hdcWork, 0, 0, smW, smH, hdcSrc, 0, 0, smW, smH, bf);
            int prevMode = SetStretchBltMode(hdcDest, 3);
            bool ok = StretchBlt(hdcDest, fullDest.X + offX, fullDest.Y + offY, fullDest.Width, fullDest.Height, hdcWork, 0, 0, smW, smH, 0x00CC0020);
            if (prevMode != 0) SetStretchBltMode(hdcDest, prevMode);
            return ok;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (hdcSrc != IntPtr.Zero)
            {
                if (oldS != IntPtr.Zero) SelectObject(hdcSrc, oldS);
                DeleteDC(hdcSrc);
            }
            if (hdcWork != IntPtr.Zero)
            {
                if (oldW != IntPtr.Zero) SelectObject(hdcWork, oldW);
                DeleteDC(hdcWork);
            }
            if (hdcDest != IntPtr.Zero)
                g.ReleaseHdc(hdcDest);
        }
    }
}
