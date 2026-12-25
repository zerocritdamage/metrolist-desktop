using System;
using System.Drawing;
using System.Drawing.Imaging;

// ===============================================================
//  Direct2D VRAM Texture Slots & LRU Row Tile Cache
// ===============================================================
partial class Direct2DPresenter
{

    public void ClearTextureSlot(int idx)
    {
        if (idx < 0 || idx >= SlotCount) return;
        TexSlot s = slots[idx];
        s.FnSetOpacity = null;
        s.FnSetBrushTransform = null;
        s.FnCopyFromMem = null;
        Util.SafeReleaseCom(ref s.Brush);
        Util.SafeReleaseCom(ref s.Bmp);
        s.W = 0;
        s.H = 0;
        s.SrcRef = null;
        s.Gen = 0;
        s.Key = "";
    }

    public void ClearTiles()
    {
        for (int i = 0; i < tiles.Length; i++)
        {
            TileSlot t = tiles[i];
            t.FnCopyFromMem = null;
            Util.SafeReleaseCom(ref t.Bmp);
            t.W = 0;
            t.H = 0;
            t.RowId = -1;
            t.Key = "";
            t.LastBoundsY = 0;
            t.LastUsed = 0L;
        }
        tileUseClock = 0L;
    }

    public void ReleaseTextures()
    {
        for (int i = 0; i < SlotCount; i++) ClearTextureSlot(i);
        ClearTiles();
    }

    public bool SyncTexture(int slotIdx, Bitmap bmp, string key, int gen, bool needBrush)
    {
        if (!drawing || rt == IntPtr.Zero || slotIdx < 0 || slotIdx >= SlotCount || bmp == null)
            return false;

        int w, h;
        try
        {
            w = bmp.Width;
            h = bmp.Height;
        }
        catch
        {
            return false;
        }
        if (w < 1 || h < 1) return false;

        TexSlot s = slots[slotIdx];
        string k = key ?? "";
        bool match = s.Bmp != IntPtr.Zero && ReferenceEquals(s.SrcRef, bmp) &&
            s.W == w && s.H == h && s.Gen == gen && string.Equals(s.Key, k, StringComparison.Ordinal);

        if (!match)
        {
            bool wasTiming = frameTimer.IsRunning;
            if (wasTiming) frameTimer.Stop();
            try
            {
                if (s.Bmp == IntPtr.Zero || s.W != w || s.H != h)
                {
                    ClearTextureSlot(slotIdx);
                    D2D1_BITMAP_PROPERTIES bp = new D2D1_BITMAP_PROPERTIES();
                    bp.pixelFormat.format = DXGI_FORMAT_B8G8R8A8_UNORM;
                    bp.pixelFormat.alphaMode = D2D1_ALPHA_MODE_PREMULTIPLIED;
                    bp.dpiX = 96f;
                    bp.dpiY = 96f;
                    D2D1_SIZE_U sz = new D2D1_SIZE_U { width = (uint)w, height = (uint)h };
                    int hr = fnCreateBmp(rt, sz, IntPtr.Zero, 0u, ref bp, out s.Bmp);
                    if (hr < 0 || s.Bmp == IntPtr.Zero)
                    {
                        ClearTextureSlot(slotIdx);
                        return false;
                    }
                    s.FnCopyFromMem = Util.ComSlot<CopyFromMem_Fn>(s.Bmp, 10);
                    s.W = w;
                    s.H = h;
                }

                BitmapData bd = null;
                try
                {
                    bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                    if (bd.Stride <= 0) return false;
                    D2D1_RECT_U dstU = new D2D1_RECT_U { left = 0u, top = 0u, right = (uint)w, bottom = (uint)h };
                    int hr = s.FnCopyFromMem(s.Bmp, ref dstU, bd.Scan0, (uint)bd.Stride);
                    if (hr < 0)
                    {
                        ClearTextureSlot(slotIdx);
                        return false;
                    }
                }
                catch
                {
                    ClearTextureSlot(slotIdx);
                    return false;
                }
                finally
                {
                    if (bd != null) { try { bmp.UnlockBits(bd); } catch { } }
                }

                s.SrcRef = bmp;
                s.Gen = gen;
                s.Key = k;
            }
            finally
            {
                if (wasTiming) frameTimer.Start();
            }
        }

        if (needBrush && s.Brush == IntPtr.Zero)
        {
            D2D1_BITMAP_BRUSH_PROPERTIES bbp = new D2D1_BITMAP_BRUSH_PROPERTIES();
            bbp.extendModeX = D2D1_EXTEND_MODE_CLAMP;
            bbp.extendModeY = D2D1_EXTEND_MODE_CLAMP;
            bbp.interpolationMode = D2D1_BITMAP_INTERPOLATION_MODE_LINEAR;
            int hr = fnCreateBmpBrush(rt, s.Bmp, ref bbp, IntPtr.Zero, out s.Brush);
            if (hr < 0 || s.Brush == IntPtr.Zero)
            {
                Util.SafeReleaseCom(ref s.Brush);
                s.FnSetOpacity = null;
                s.FnSetBrushTransform = null;
                return false;
            }
            s.FnSetOpacity = Util.ComSlot<SetOpacity_Fn>(s.Brush, 4);
            s.FnSetBrushTransform = Util.ComSlot<SetBrushTransform_Fn>(s.Brush, 5);
        }
        return true;
    }

    public void DrawTexture(int slotIdx, RectangleF dst, float opacity)
    {
        if (!drawing || slotIdx < 0 || slotIdx >= SlotCount || opacity <= 0.001f) return;
        TexSlot s = slots[slotIdx];
        if (s.Bmp == IntPtr.Zero || dst.Width <= 0.5f || dst.Height <= 0.5f) return;

        D2D1_RECT_F dstR = new D2D1_RECT_F { left = dst.X, top = dst.Y, right = dst.Right, bottom = dst.Bottom };
        D2D1_RECT_F srcR = new D2D1_RECT_F { left = 0f, top = 0f, right = s.W, bottom = s.H };
        float op = Math.Max(0f, Math.Min(1f, opacity));
        fnDrawBmp(rt, s.Bmp, ref dstR, op, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR, ref srcR);
    }

    public void DrawTexture(int slotIdx, RectangleF dst, RectangleF src, float opacity)
    {
        if (!drawing || slotIdx < 0 || slotIdx >= SlotCount || opacity <= 0.001f) return;
        TexSlot s = slots[slotIdx];
        if (s.Bmp == IntPtr.Zero || dst.Width <= 0.5f || dst.Height <= 0.5f || src.Width <= 0.5f || src.Height <= 0.5f) return;

        D2D1_RECT_F dstR = new D2D1_RECT_F { left = dst.X, top = dst.Y, right = dst.Right, bottom = dst.Bottom };
        D2D1_RECT_F srcR = new D2D1_RECT_F { left = src.X, top = src.Y, right = src.Right, bottom = src.Bottom };
        float op = Math.Max(0f, Math.Min(1f, opacity));
        fnDrawBmp(rt, s.Bmp, ref dstR, op, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR, ref srcR);
    }

    public void DrawTextureWithVerticalAlphaFade(int slotIdx, RectangleF dst, float opacity, float topFadePx, float botFadePx)
    {
        if (!drawing || slotIdx < 0 || slotIdx >= SlotCount || opacity <= 0.001f) return;
        TexSlot s = slots[slotIdx];
        if (s.Bmp == IntPtr.Zero || dst.Width <= 0.5f || dst.Height <= 0.5f) return;
        if (!EnsureFadeResources(dst, topFadePx, botFadePx))
        {
            DrawTexture(slotIdx, dst, opacity);
            return;
        }

        D2D1_LAYER_PARAMETERS lp = new D2D1_LAYER_PARAMETERS();
        lp.contentBounds = new D2D1_RECT_F { left = dst.X, top = dst.Y, right = dst.Right, bottom = dst.Bottom };
        lp.geometricMask = IntPtr.Zero;
        lp.maskAntialiasMode = D2D1_ANTIALIAS_MODE_PER_PRIMITIVE;
        lp.maskTransform = new D2D1_MATRIX_3X2_F { m11 = 1f, m22 = 1f };
        lp.opacity = Math.Max(0f, Math.Min(1f, opacity));
        lp.opacityBrush = fadeMaskBrush;
        lp.layerOptions = 0u;

        fnPushLayer(rt, ref lp, fadeLayer);
        try
        {
            DrawTexture(slotIdx, dst, 1f);
        }
        finally
        {
            fnPopLayer(rt);
        }
    }

    public void DrawRoundedTexture(int slotIdx, RectangleF dst, float radius, float opacity)
    {
        if (!drawing || slotIdx < 0 || slotIdx >= SlotCount || opacity <= 0.001f) return;
        TexSlot s = slots[slotIdx];
        if (s.Bmp == IntPtr.Zero || s.Brush == IntPtr.Zero || s.FnSetOpacity == null || s.FnSetBrushTransform == null ||
            dst.Width <= 0.5f || dst.Height <= 0.5f) return;

        D2D1_MATRIX_3X2_F xf = new D2D1_MATRIX_3X2_F();
        xf.m11 = dst.Width / Math.Max(1f, s.W);
        xf.m22 = dst.Height / Math.Max(1f, s.H);
        xf.dx = dst.X;
        xf.dy = dst.Y;
        s.FnSetOpacity(s.Brush, Math.Max(0f, Math.Min(1f, opacity)));
        s.FnSetBrushTransform(s.Brush, ref xf);

        float rad = Math.Max(0.5f, Math.Min(radius, Math.Min(dst.Width, dst.Height) * 0.5f));
        D2D1_ROUNDED_RECT rr = new D2D1_ROUNDED_RECT();
        rr.rect.left = dst.X;
        rr.rect.top = dst.Y;
        rr.rect.right = dst.Right;
        rr.rect.bottom = dst.Bottom;
        rr.radiusX = rad;
        rr.radiusY = rad;
        fnFillRR(rt, ref rr, s.Brush);
    }

    public void DrawRoundedTextureCropped(int slotIdx, RectangleF clipRect, float radius, RectangleF texDst, float opacity)
    {
        if (!drawing || slotIdx < 0 || slotIdx >= SlotCount || opacity <= 0.001f ||
            clipRect.Width <= 0.5f || clipRect.Height <= 0.5f ||
            texDst.Width <= 0.5f || texDst.Height <= 0.5f) return;
        TexSlot s = slots[slotIdx];
        if (s.Bmp == IntPtr.Zero || s.Brush == IntPtr.Zero || s.FnSetOpacity == null || s.FnSetBrushTransform == null)
            return;

        D2D1_MATRIX_3X2_F xf = new D2D1_MATRIX_3X2_F();
        xf.m11 = texDst.Width / Math.Max(1f, s.W);
        xf.m22 = texDst.Height / Math.Max(1f, s.H);
        xf.dx = texDst.X;
        xf.dy = texDst.Y;
        s.FnSetOpacity(s.Brush, Math.Max(0f, Math.Min(1f, opacity)));
        s.FnSetBrushTransform(s.Brush, ref xf);

        if (radius < 0.5f)
        {
            D2D1_RECT_F r = new D2D1_RECT_F { left = clipRect.X, top = clipRect.Y, right = clipRect.Right, bottom = clipRect.Bottom };
            fnFillRect(rt, ref r, s.Brush);
            return;
        }

        float rad = Math.Max(0.5f, Math.Min(radius, Math.Min(clipRect.Width, clipRect.Height) * 0.5f));
        D2D1_ROUNDED_RECT rr = new D2D1_ROUNDED_RECT();
        rr.rect.left = clipRect.X;
        rr.rect.top = clipRect.Y;
        rr.rect.right = clipRect.Right;
        rr.rect.bottom = clipRect.Bottom;
        rr.radiusX = rad;
        rr.radiusY = rad;
        fnFillRR(rt, ref rr, s.Brush);
    }

    public bool TryDrawCachedTile(int rowId, string key, RectangleF dst, out int lastBoundsY)
    {
        lastBoundsY = 0;
        if (!drawing || tiles.Length == 0 || dst.Width <= 0.5f || dst.Height <= 0.5f) return false;
        int dw = (int)Math.Round(dst.Width);
        int dh = (int)Math.Round(dst.Height);
        string k = key ?? "";
        for (int i = 0; i < tiles.Length; i++)
        {
            TileSlot t = tiles[i];
            if (t.RowId == rowId && t.Bmp != IntPtr.Zero && t.W >= dw && t.H >= dh && string.Equals(t.Key, k, StringComparison.Ordinal))
            {
                t.LastUsed = ++tileUseClock;
                lastBoundsY = t.LastBoundsY;
                D2D1_RECT_F dstR = new D2D1_RECT_F { left = dst.X, top = dst.Y, right = dst.Right, bottom = dst.Bottom };
                D2D1_RECT_F srcR = new D2D1_RECT_F { left = 0f, top = 0f, right = dst.Width, bottom = dst.Height };
                fnDrawBmp(rt, t.Bmp, ref dstR, 1f, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR, ref srcR);
                return true;
            }
        }
        return false;
    }

    public void SetTileBoundsY(int rowId, int boundsY)
    {
        for (int i = 0; i < tiles.Length; i++)
        {
            if (tiles[i].RowId == rowId)
            {
                tiles[i].LastBoundsY = boundsY;
                return;
            }
        }
    }

    public bool UploadAndDrawTile(int rowId, string key, Bitmap src, int srcW, int srcH, RectangleF dst, int boundsY)
    {
        if (!drawing || rt == IntPtr.Zero || tiles.Length == 0 || src == null || srcW < 1 || srcH < 1)
            return false;

        TileSlot chosen = null;
        for (int i = 0; i < tiles.Length; i++)
        {
            if (tiles[i].RowId == rowId) { chosen = tiles[i]; break; }
        }
        if (chosen == null)
        {
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i].Bmp == IntPtr.Zero) { chosen = tiles[i]; break; }
            }
        }
        if (chosen == null)
        {
            chosen = tiles[0];
            for (int i = 1; i < tiles.Length; i++)
            {
                if (tiles[i].LastUsed < chosen.LastUsed) chosen = tiles[i];
            }
        }

        bool wasTiming = frameTimer.IsRunning;
        if (wasTiming) frameTimer.Stop();
        try
        {
            if (chosen.Bmp == IntPtr.Zero || chosen.FnCopyFromMem == null || chosen.W < srcW || chosen.H < srcH || chosen.W > srcW * 2 || chosen.H > srcH * 2)
            {
                chosen.FnCopyFromMem = null;
                Util.SafeReleaseCom(ref chosen.Bmp);
                chosen.W = 0;
                chosen.H = 0;
                chosen.RowId = -1;
                chosen.Key = "";
                D2D1_BITMAP_PROPERTIES bp = new D2D1_BITMAP_PROPERTIES();
                bp.pixelFormat.format = DXGI_FORMAT_B8G8R8A8_UNORM;
                bp.pixelFormat.alphaMode = D2D1_ALPHA_MODE_PREMULTIPLIED;
                bp.dpiX = 96f;
                bp.dpiY = 96f;
                D2D1_SIZE_U sz = new D2D1_SIZE_U { width = (uint)srcW, height = (uint)srcH };
                int hr = fnCreateBmp(rt, sz, IntPtr.Zero, 0u, ref bp, out chosen.Bmp);
                if (hr < 0 || chosen.Bmp == IntPtr.Zero)
                {
                    chosen.FnCopyFromMem = null;
                    Util.SafeReleaseCom(ref chosen.Bmp);
                    return false;
                }
                chosen.FnCopyFromMem = Util.ComSlot<CopyFromMem_Fn>(chosen.Bmp, 10);
                chosen.W = srcW;
                chosen.H = srcH;
            }

            BitmapData bd = null;
            try
            {
                bd = src.LockBits(new Rectangle(0, 0, srcW, srcH), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                if (bd.Stride <= 0) return false;
                D2D1_RECT_U dstU = new D2D1_RECT_U { left = 0u, top = 0u, right = (uint)srcW, bottom = (uint)srcH };
                int hr = chosen.FnCopyFromMem(chosen.Bmp, ref dstU, bd.Scan0, (uint)bd.Stride);
                if (hr < 0)
                {
                    chosen.FnCopyFromMem = null;
                    Util.SafeReleaseCom(ref chosen.Bmp);
                    chosen.W = 0;
                    chosen.H = 0;
                    chosen.RowId = -1;
                    chosen.Key = "";
                    return false;
                }
            }
            catch
            {
                chosen.FnCopyFromMem = null;
                Util.SafeReleaseCom(ref chosen.Bmp);
                chosen.W = 0;
                chosen.H = 0;
                chosen.RowId = -1;
                chosen.Key = "";
                return false;
            }
            finally
            {
                if (bd != null) { try { src.UnlockBits(bd); } catch { } }
            }

            chosen.RowId = rowId;
            chosen.Key = key ?? "";
            chosen.LastBoundsY = boundsY;
            chosen.LastUsed = ++tileUseClock;
        }
        finally
        {
            if (wasTiming) frameTimer.Start();
        }

        D2D1_RECT_F dstR = new D2D1_RECT_F { left = dst.X, top = dst.Y, right = dst.Right, bottom = dst.Bottom };
        D2D1_RECT_F srcR = new D2D1_RECT_F { left = 0f, top = 0f, right = srcW, bottom = srcH };
        fnDrawBmp(rt, chosen.Bmp, ref dstR, 1f, D2D1_BITMAP_INTERPOLATION_MODE_LINEAR, ref srcR);
        return true;
    }
}
