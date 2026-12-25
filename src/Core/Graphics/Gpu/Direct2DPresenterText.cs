using System;
using System.Drawing;
using System.Runtime.InteropServices;

// ===============================================================
//  Direct2D GPU text, clip, transform & horizontal wipe primitives
// ===============================================================
partial class Direct2DPresenter
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DrawTextLayout_Fn(IntPtr self, D2D1_POINT_2F origin, IntPtr textLayout, IntPtr defaultForegroundBrush, uint options);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetTransform_Fn(IntPtr self, ref D2D1_MATRIX_3X2_F transform);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetTextAntialiasMode_Fn(IntPtr self, uint mode);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void PushAxisAlignedClip_Fn(IntPtr self, ref D2D1_RECT_F clipRect, uint antialiasMode);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void PopAxisAlignedClip_Fn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetBrushPoint_Fn(IntPtr self, D2D1_POINT_2F pt);

    DrawTextLayout_Fn fnDrawTextLayout;
    SetTransform_Fn fnSetTransform;
    SetTextAntialiasMode_Fn fnSetTextAntialias;
    PushAxisAlignedClip_Fn fnPushClip;
    PopAxisAlignedClip_Fn fnPopClip;

    IntPtr wipeGradStops = IntPtr.Zero;
    IntPtr wipeGradBrush = IntPtr.Zero;
    SetBrushPoint_Fn fnWipeSetStart;
    SetBrushPoint_Fn fnWipeSetEnd;
    int wipeGradLitArgb = 0;
    int wipeGradDimArgb = 0;

    void InitializeTextRendering()
    {
        if (rt == IntPtr.Zero) return;
        fnDrawTextLayout = Util.ComSlot<DrawTextLayout_Fn>(rt, 28);
        fnSetTransform = Util.ComSlot<SetTransform_Fn>(rt, 30);
        fnSetTextAntialias = Util.ComSlot<SetTextAntialiasMode_Fn>(rt, 34);
        fnPushClip = Util.ComSlot<PushAxisAlignedClip_Fn>(rt, 45);
        fnPopClip = Util.ComSlot<PopAxisAlignedClip_Fn>(rt, 46);
        try
        {
            if (fnSetTextAntialias != null)
                fnSetTextAntialias(rt, 2u); // D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE
        }
        catch { }
    }

    void ReleaseWipeBrush()
    {
        fnWipeSetStart = null;
        fnWipeSetEnd = null;
        Util.SafeReleaseCom(ref wipeGradBrush);
        Util.SafeReleaseCom(ref wipeGradStops);
        wipeGradLitArgb = 0;
        wipeGradDimArgb = 0;
    }

    void ReleaseTextRendering()
    {
        ReleaseWipeBrush();
        fnDrawTextLayout = null;
        fnSetTransform = null;
        fnSetTextAntialias = null;
        fnPushClip = null;
        fnPopClip = null;
    }

    public bool CanRenderText
    {
        get { return drawing && rt != IntPtr.Zero && fnDrawTextLayout != null && solidBrush != IntPtr.Zero && fnSetSolidColor != null; }
    }

    public bool PushClip(RectangleF rect)
    {
        if (!drawing || fnPushClip == null || fnPopClip == null || rect.Width <= 0f || rect.Height <= 0f) return false;
        D2D1_RECT_F r = new D2D1_RECT_F { left = rect.X, top = rect.Y, right = rect.Right, bottom = rect.Bottom };
        fnPushClip(rt, ref r, D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
        return true;
    }

    public void PopClip()
    {
        if (!drawing || fnPopClip == null) return;
        fnPopClip(rt);
    }

    public void SetScaleTransform(float scale, float pivotX, float pivotY)
    {
        if (!drawing || fnSetTransform == null) return;
        D2D1_MATRIX_3X2_F xf = new D2D1_MATRIX_3X2_F();
        xf.m11 = scale;
        xf.m22 = scale;
        xf.dx = pivotX * (1f - scale);
        xf.dy = pivotY * (1f - scale);
        fnSetTransform(rt, ref xf);
    }

    public void ResetTransform()
    {
        if (!drawing || fnSetTransform == null) return;
        D2D1_MATRIX_3X2_F xf = new D2D1_MATRIX_3X2_F { m11 = 1f, m22 = 1f };
        fnSetTransform(rt, ref xf);
    }

    public bool BeginVerticalFadeLayer(RectangleF dst, float opacity, float topFadePx, float botFadePx)
    {
        if (!drawing || dst.Width <= 0.5f || dst.Height <= 0.5f) return false;
        if (!EnsureFadeResources(dst, topFadePx, botFadePx)) return false;
        D2D1_LAYER_PARAMETERS lp = new D2D1_LAYER_PARAMETERS();
        lp.contentBounds = new D2D1_RECT_F { left = dst.X, top = dst.Y, right = dst.Right, bottom = dst.Bottom };
        lp.geometricMask = IntPtr.Zero;
        lp.maskAntialiasMode = D2D1_ANTIALIAS_MODE_PER_PRIMITIVE;
        lp.maskTransform = new D2D1_MATRIX_3X2_F { m11 = 1f, m22 = 1f };
        lp.opacity = Math.Max(0f, Math.Min(1f, opacity));
        lp.opacityBrush = fadeMaskBrush;
        lp.layerOptions = 0u;
        fnPushLayer(rt, ref lp, fadeLayer);
        return true;
    }

    public void EndVerticalFadeLayer()
    {
        if (!drawing || fnPopLayer == null) return;
        fnPopLayer(rt);
    }

    public void DrawTextLayoutSolid(float x, float y, IntPtr textLayout, Color col)
    {
        if (!drawing || textLayout == IntPtr.Zero || fnDrawTextLayout == null || solidBrush == IntPtr.Zero || fnSetSolidColor == null || col.A <= 0)
            return;
        D2D1_COLOR_F cf = ToColorF(col);
        fnSetSolidColor(solidBrush, ref cf);
        fnDrawTextLayout(rt, new D2D1_POINT_2F { x = x, y = y }, textLayout, solidBrush, 0u);
    }

    public void DrawTextLayoutHorizontalWipe(float x, float y, IntPtr textLayout, float g0, float g1, Color litCol, Color dimCol)
    {
        if (!drawing || textLayout == IntPtr.Zero || fnDrawTextLayout == null)
            return;
        if (g1 <= g0 + 0.5f) g1 = g0 + 0.5f;

        int litArgb = litCol.ToArgb();
        int dimArgb = dimCol.ToArgb();
        if (wipeGradBrush == IntPtr.Zero || wipeGradLitArgb != litArgb || wipeGradDimArgb != dimArgb)
        {
            ReleaseWipeBrush();
            if (fnCreateStops != null && fnCreateLinGrad != null)
            {
                D2D1_GRADIENT_STOP[] stops = new D2D1_GRADIENT_STOP[2];
                stops[0] = new D2D1_GRADIENT_STOP { position = 0f, color = ToColorF(litCol) };
                stops[1] = new D2D1_GRADIENT_STOP { position = 1f, color = ToColorF(dimCol) };
                if (fnCreateStops(rt, stops, 2u, D2D1_GAMMA_2_2, D2D1_EXTEND_MODE_CLAMP, out wipeGradStops) >= 0 && wipeGradStops != IntPtr.Zero)
                {
                    D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES lgp = new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES();
                    lgp.startPoint = new D2D1_POINT_2F { x = g0, y = y };
                    lgp.endPoint = new D2D1_POINT_2F { x = g1, y = y };
                    if (fnCreateLinGrad(rt, ref lgp, IntPtr.Zero, wipeGradStops, out wipeGradBrush) >= 0 && wipeGradBrush != IntPtr.Zero)
                    {
                        fnWipeSetStart = Util.ComSlot<SetBrushPoint_Fn>(wipeGradBrush, 8);
                        fnWipeSetEnd = Util.ComSlot<SetBrushPoint_Fn>(wipeGradBrush, 9);
                        wipeGradLitArgb = litArgb;
                        wipeGradDimArgb = dimArgb;
                    }
                    else
                    {
                        ReleaseWipeBrush();
                    }
                }
                else
                {
                    ReleaseWipeBrush();
                }
            }
        }

        if (wipeGradBrush != IntPtr.Zero && fnWipeSetStart != null && fnWipeSetEnd != null)
        {
            fnWipeSetStart(wipeGradBrush, new D2D1_POINT_2F { x = g0, y = y });
            fnWipeSetEnd(wipeGradBrush, new D2D1_POINT_2F { x = g1, y = y });
            fnDrawTextLayout(rt, new D2D1_POINT_2F { x = x, y = y }, textLayout, wipeGradBrush, 0u);
        }
        else
        {
            DrawTextLayoutSolid(x, y, textLayout, litCol);
        }
    }
}
