using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Custom Material-3 vector cursors scaled with UI DPI and contrasted for Light/Dark themes.
static class AppCursors
{
    [StructLayout(LayoutKind.Sequential)]
    struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);

    static readonly object sync = new object();
    static bool built = false;
    static bool builtLight = false;
    static int builtScaleBucket = -1;

    static Cursor curDefault, curHand, curIBeam, curSizeNS, curSizeNWSE, curGrab, curGrabbing;
    static IntPtr[] liveHandles = new IntPtr[0];

    public static Cursor Default { get { EnsureBuilt(); return curDefault; } }
    public static Cursor Hand { get { EnsureBuilt(); return curHand; } }
    public static Cursor IBeam { get { EnsureBuilt(); return curIBeam; } }
    public static Cursor SizeNS { get { EnsureBuilt(); return curSizeNS; } }
    public static Cursor SizeNWSE { get { EnsureBuilt(); return curSizeNWSE; } }
    public static Cursor Grab { get { EnsureBuilt(); return curGrab; } }
    public static Cursor Grabbing { get { EnsureBuilt(); return curGrabbing; } }

    static int CurrentScaleBucket()
    {
        return Math.Max(10, Math.Min(60, (int)Math.Round(Dimensions.UiScale * 20f)));
    }

    static void EnsureBuilt()
    {
        int sb = CurrentScaleBucket();
        bool light = Theme.LightMode;
        if (built && builtLight == light && builtScaleBucket == sb) return;
        IntPtr[] obsolete;
        lock (sync)
        {
            if (built && builtLight == light && builtScaleBucket == sb) return;
            obsolete = RebuildLocked(light, sb);
        }
        DestroyHandles(obsolete);
    }

    public static void RefreshAndApply(params Control[] roots)
    {
        int sb = CurrentScaleBucket();
        bool light = Theme.LightMode;
        IntPtr[] obsolete = null;
        Cursor[] oldSet = null;
        bool rebuilt = false;
        lock (sync)
        {
            if (!built || builtLight != light || builtScaleBucket != sb)
            {
                if (built) oldSet = new Cursor[] { curDefault, curHand, curIBeam, curSizeNS, curSizeNWSE, curGrab, curGrabbing };
                obsolete = RebuildLocked(light, sb);
                rebuilt = true;
            }
        }
        if (!rebuilt) return;
        if (roots != null)
        {
            for (int i = 0; i < roots.Length; i++)
                ApplyToTreeCore(roots[i], oldSet);
        }
        DestroyHandles(obsolete);
    }

    static IntPtr[] RebuildLocked(bool light, int sb)
    {
        int sz = Math.Max(24, Math.Min(48, (int)Math.Round(32f * Dimensions.UiScale)));
        float s = sz / 32f;
        Color fillCol = light ? Color.FromArgb(248, 251, 251, 254) : Color.FromArgb(248, 26, 27, 34);
        Color strokeCol = light ? Color.FromArgb(250, 22, 23, 30) : Color.FromArgb(250, 244, 245, 250);
        Color shadowCol = Color.FromArgb(light ? 48 : 88, 0, 0, 0);

        IntPtr[] oldHandles = liveHandles;
        IntPtr[] newHandles = new IntPtr[7];

        curDefault = CreateVectorCursor(sz, ClampHot(sz, 5f * s), ClampHot(sz, 4f * s), ref newHandles[0], delegate(Graphics g)
        {
            PaintArrow(g, s, fillCol, strokeCol, shadowCol);
        });
        curHand = CreateVectorCursor(sz, ClampHot(sz, 12f * s), ClampHot(sz, 4f * s), ref newHandles[1], delegate(Graphics g)
        {
            PaintHand(g, s, fillCol, strokeCol, shadowCol);
        });
        curIBeam = CreateVectorCursor(sz, sz / 2, sz / 2, ref newHandles[2], delegate(Graphics g)
        {
            PaintIBeam(g, s, fillCol, strokeCol, shadowCol);
        });
        curSizeNS = CreateVectorCursor(sz, sz / 2, sz / 2, ref newHandles[3], delegate(Graphics g)
        {
            PaintDoubleArrow(g, s, false, fillCol, strokeCol, shadowCol);
        });
        curSizeNWSE = CreateVectorCursor(sz, sz / 2, sz / 2, ref newHandles[4], delegate(Graphics g)
        {
            PaintDoubleArrow(g, s, true, fillCol, strokeCol, shadowCol);
        });
        curGrab = CreateVectorCursor(sz, ClampHot(sz, 16f * s), ClampHot(sz, 14f * s), ref newHandles[5], delegate(Graphics g)
        {
            PaintGrab(g, s, fillCol, strokeCol, shadowCol);
        });
        curGrabbing = CreateVectorCursor(sz, ClampHot(sz, 16f * s), ClampHot(sz, 15f * s), ref newHandles[6], delegate(Graphics g)
        {
            PaintGrabbing(g, s, fillCol, strokeCol, shadowCol);
        });

        liveHandles = newHandles;
        builtLight = light;
        builtScaleBucket = sb;
        built = true;
        return oldHandles;
    }

    public static void ApplyToTree(Control root)
    {
        ApplyToTreeCore(root, null);
    }

    static void ApplyToTreeCore(Control root, Cursor[] oldSet)
    {
        if (root == null || root.IsDisposed) return;
        EnsureBuilt();
        try
        {
            if (root is TextBoxBase) root.Cursor = curIBeam;
            else if (root is CornerResizeGripForm) root.Cursor = curSizeNWSE;
            else root.Cursor = MapToCurrent(root.Cursor, oldSet);
        }
        catch { }

        Control.ControlCollection children = root.Controls;
        for (int i = 0; i < children.Count; i++)
            ApplyToTreeCore(children[i], oldSet);
    }

    static Cursor MapToCurrent(Cursor cur, Cursor[] oldSet)
    {
        if (cur == null || cur == Cursors.Default || cur == curDefault) return curDefault;
        if (cur == Cursors.Hand || cur == curHand) return curHand;
        if (cur == Cursors.IBeam || cur == curIBeam) return curIBeam;
        if (cur == Cursors.SizeNS || cur == curSizeNS) return curSizeNS;
        if (cur == Cursors.SizeNWSE || cur == curSizeNWSE) return curSizeNWSE;
        if (cur == curGrab) return curGrab;
        if (cur == curGrabbing) return curGrabbing;
        if (oldSet != null && oldSet.Length == 7)
        {
            if (cur == oldSet[0]) return curDefault;
            if (cur == oldSet[1]) return curHand;
            if (cur == oldSet[2]) return curIBeam;
            if (cur == oldSet[3]) return curSizeNS;
            if (cur == oldSet[4]) return curSizeNWSE;
            if (cur == oldSet[5]) return curGrab;
            if (cur == oldSet[6]) return curGrabbing;
        }
        return curDefault;
    }

    public static void Shutdown()
    {
        IntPtr[] toDestroy;
        lock (sync)
        {
            toDestroy = liveHandles;
            liveHandles = new IntPtr[0];
            curDefault = null;
            curHand = null;
            curIBeam = null;
            curSizeNS = null;
            curSizeNWSE = null;
            curGrab = null;
            curGrabbing = null;
            built = false;
            builtScaleBucket = -1;
        }
        DestroyHandles(toDestroy);
    }

    static void DestroyHandles(IntPtr[] handles)
    {
        if (handles == null) return;
        for (int i = 0; i < handles.Length; i++)
        {
            if (handles[i] != IntPtr.Zero)
            {
                try { Gfx.DestroyIcon(handles[i]); } catch { }
            }
        }
    }

    static int ClampHot(int sz, float v)
    {
        return Math.Max(0, Math.Min(sz - 1, (int)Math.Round(v)));
    }

    static Cursor CreateVectorCursor(int sz, int hotX, int hotY, ref IntPtr outHandle, Action<Graphics> painter)
    {
        using (Bitmap bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
        using (Bitmap maskBmp = new Bitmap(sz, sz, PixelFormat.Format1bppIndexed))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                painter(g);
            }

            IntPtr hColor = IntPtr.Zero;
            IntPtr hMask = IntPtr.Zero;
            try
            {
                hColor = bmp.GetHbitmap(Color.FromArgb(0));
                hMask = maskBmp.GetHbitmap();
                ICONINFO ii = new ICONINFO
                {
                    fIcon = false,
                    xHotspot = hotX,
                    yHotspot = hotY,
                    hbmMask = hMask,
                    hbmColor = hColor
                };
                IntPtr hIcon = CreateIconIndirect(ref ii);
                if (hIcon != IntPtr.Zero)
                {
                    outHandle = hIcon;
                    return new Cursor(hIcon);
                }
            }
            finally
            {
                if (hColor != IntPtr.Zero) Gfx.DeleteObject(hColor);
                if (hMask != IntPtr.Zero) Gfx.DeleteObject(hMask);
            }
        }
        return Cursors.Default;
    }

    static void PaintArrow(Graphics g, float s, Color fillCol, Color strokeCol, Color shadowCol)
    {
        PointF[] pts = new PointF[]
        {
            new PointF(5.2f * s, 4.2f * s),
            new PointF(5.2f * s, 22.8f * s),
            new PointF(10.0f * s, 18.2f * s),
            new PointF(13.2f * s, 25.2f * s),
            new PointF(15.7f * s, 24.0f * s),
            new PointF(12.5f * s, 17.0f * s),
            new PointF(19.3f * s, 16.8f * s)
        };
        DrawClosedShape(g, pts, s, fillCol, strokeCol, shadowCol);
    }

    static void PaintHand(Graphics g, float s, Color fillCol, Color strokeCol, Color shadowCol)
    {
        PointF[] pts = new PointF[]
        {
            new PointF(11.4f * s, 4.2f * s),
            new PointF(13.6f * s, 4.2f * s),
            new PointF(14.3f * s, 11.4f * s),
            new PointF(16.8f * s, 11.0f * s),
            new PointF(19.3f * s, 11.6f * s),
            new PointF(21.4f * s, 12.6f * s),
            new PointF(21.8f * s, 18.4f * s),
            new PointF(20.1f * s, 23.6f * s),
            new PointF(17.4f * s, 25.6f * s),
            new PointF(11.8f * s, 25.6f * s),
            new PointF(9.2f * s, 22.6f * s),
            new PointF(6.2f * s, 17.6f * s),
            new PointF(7.4f * s, 15.6f * s),
            new PointF(10.5f * s, 17.6f * s),
            new PointF(10.6f * s, 5.2f * s)
        };
        DrawClosedShape(g, pts, s, fillCol, strokeCol, shadowCol);
    }

    static void PaintGrab(Graphics g, float s, Color fillCol, Color strokeCol, Color shadowCol)
    {
        PointF[] pts = new PointF[]
        {
            new PointF(11.0f * s, 25.5f * s),
            new PointF(9.2f * s, 21.8f * s),
            new PointF(5.5f * s, 16.4f * s),
            new PointF(7.2f * s, 14.5f * s),
            new PointF(10.0f * s, 16.8f * s),
            new PointF(9.4f * s, 8.6f * s),
            new PointF(11.1f * s, 8.6f * s),
            new PointF(12.1f * s, 13.5f * s),
            new PointF(12.9f * s, 6.4f * s),
            new PointF(14.8f * s, 6.4f * s),
            new PointF(15.6f * s, 13.1f * s),
            new PointF(16.7f * s, 7.2f * s),
            new PointF(18.6f * s, 7.5f * s),
            new PointF(18.7f * s, 13.6f * s),
            new PointF(20.6f * s, 10.2f * s),
            new PointF(22.4f * s, 11.0f * s),
            new PointF(21.9f * s, 19.6f * s),
            new PointF(19.4f * s, 25.5f * s)
        };
        DrawClosedShape(g, pts, s, fillCol, strokeCol, shadowCol);
    }

    static void PaintGrabbing(Graphics g, float s, Color fillCol, Color strokeCol, Color shadowCol)
    {
        PointF[] pts = new PointF[]
        {
            new PointF(11.0f * s, 24.5f * s),
            new PointF(9.2f * s, 21.2f * s),
            new PointF(7.6f * s, 17.5f * s),
            new PointF(8.9f * s, 15.5f * s),
            new PointF(10.6f * s, 16.6f * s),
            new PointF(10.6f * s, 12.4f * s),
            new PointF(13.3f * s, 11.3f * s),
            new PointF(16.0f * s, 11.1f * s),
            new PointF(18.8f * s, 11.5f * s),
            new PointF(21.3f * s, 12.8f * s),
            new PointF(21.6f * s, 19.0f * s),
            new PointF(19.5f * s, 24.5f * s)
        };
        DrawClosedShape(g, pts, s, fillCol, strokeCol, shadowCol);
        using (Pen cp = new Pen(strokeCol, 1.3f * s))
        {
            cp.StartCap = LineCap.Round;
            cp.EndCap = LineCap.Round;
            g.DrawLine(cp, 13.3f * s, 12.2f * s, 13.3f * s, 15.8f * s);
            g.DrawLine(cp, 16.0f * s, 12.0f * s, 16.0f * s, 15.8f * s);
            g.DrawLine(cp, 18.7f * s, 12.4f * s, 18.7f * s, 15.8f * s);
        }
    }

    static void DrawClosedShape(Graphics g, PointF[] pts, float s, Color fillCol, Color strokeCol, Color shadowCol)
    {
        using (GraphicsPath gp = new GraphicsPath())
        {
            gp.AddPolygon(pts);
            GraphicsState st = g.Save();
            g.TranslateTransform(0.8f * s, 1.3f * s);
            using (Pen shP = new Pen(shadowCol, 3.0f * s))
            using (SolidBrush shB = new SolidBrush(shadowCol))
            {
                shP.LineJoin = LineJoin.Round;
                g.DrawPath(shP, gp);
                g.FillPath(shB, gp);
            }
            g.Restore(st);

            using (Pen borderP = new Pen(strokeCol, 2.5f * s))
            using (SolidBrush fillB = new SolidBrush(fillCol))
            {
                borderP.LineJoin = LineJoin.Round;
                g.DrawPath(borderP, gp);
                g.FillPath(fillB, gp);
            }
        }
    }

    static void PaintIBeam(Graphics g, float s, Color fillCol, Color strokeCol, Color shadowCol)
    {
        float cx = 16f * s;
        float top = 7.0f * s;
        float bot = 25.0f * s;
        float cap = 3.2f * s;

        using (GraphicsPath gp = new GraphicsPath())
        {
            gp.AddLine(cx - cap, top, cx + cap, top);
            gp.StartFigure();
            gp.AddLine(cx, top, cx, bot);
            gp.StartFigure();
            gp.AddLine(cx - cap, bot, cx + cap, bot);
            DrawStrokeGlyph(g, gp, s, fillCol, strokeCol, shadowCol);
        }
    }

    static void PaintDoubleArrow(Graphics g, float s, bool diagonal, Color fillCol, Color strokeCol, Color shadowCol)
    {
        using (GraphicsPath gp = new GraphicsPath())
        {
            if (diagonal)
            {
                gp.AddLine(7.5f * s, 7.5f * s, 24.5f * s, 24.5f * s);
                gp.StartFigure();
                gp.AddLines(new PointF[] { new PointF(7.5f * s, 13.5f * s), new PointF(7.5f * s, 7.5f * s), new PointF(13.5f * s, 7.5f * s) });
                gp.StartFigure();
                gp.AddLines(new PointF[] { new PointF(18.5f * s, 24.5f * s), new PointF(24.5f * s, 24.5f * s), new PointF(24.5f * s, 18.5f * s) });
            }
            else
            {
                float cx = 16f * s;
                gp.AddLine(cx, 5.5f * s, cx, 26.5f * s);
                gp.StartFigure();
                gp.AddLines(new PointF[] { new PointF(cx - 4.2f * s, 10.0f * s), new PointF(cx, 5.5f * s), new PointF(cx + 4.2f * s, 10.0f * s) });
                gp.StartFigure();
                gp.AddLines(new PointF[] { new PointF(cx - 4.2f * s, 22.0f * s), new PointF(cx, 26.5f * s), new PointF(cx + 4.2f * s, 22.0f * s) });
            }
            DrawStrokeGlyph(g, gp, s, fillCol, strokeCol, shadowCol);
        }
    }

    static void DrawStrokeGlyph(Graphics g, GraphicsPath gp, float s, Color fillCol, Color strokeCol, Color shadowCol)
    {
        GraphicsState st = g.Save();
        g.TranslateTransform(0.6f * s, 1.0f * s);
        using (Pen shP = new Pen(shadowCol, 4.2f * s))
        {
            shP.StartCap = LineCap.Round;
            shP.EndCap = LineCap.Round;
            shP.LineJoin = LineJoin.Round;
            g.DrawPath(shP, gp);
        }
        g.Restore(st);

        using (Pen haloP = new Pen(strokeCol, 3.6f * s))
        using (Pen coreP = new Pen(fillCol, 1.7f * s))
        {
            haloP.StartCap = LineCap.Round;
            haloP.EndCap = LineCap.Round;
            haloP.LineJoin = LineJoin.Round;
            coreP.StartCap = LineCap.Round;
            coreP.EndCap = LineCap.Round;
            coreP.LineJoin = LineJoin.Round;
            g.DrawPath(haloP, gp);
            g.DrawPath(coreP, gp);
        }
    }
}
