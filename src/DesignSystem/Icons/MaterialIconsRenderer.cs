using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

static partial class MaterialIcons
{
    sealed class SpriteEntry
    {
        public Bitmap Bmp;
        public LinkedListNode<string> Node;
    }

    const int MaxSpriteEntries = 128;
    static readonly object cacheLock = new object();
    static readonly Dictionary<string, GraphicsPath> cache = new Dictionary<string, GraphicsPath>();
    static readonly Dictionary<string, SpriteEntry> spriteCache = new Dictionary<string, SpriteEntry>(MaxSpriteEntries);
    static readonly LinkedList<string> spriteOrder = new LinkedList<string>();

    const int PrewarmSpriteIconCount = 10;
    [ThreadStatic]
    public static bool EphemeralColorPass;

#if METROLIST_DEV
    public static void GetCacheStats(out int pathCount, out int spriteCount, out long estBytes)
    {
        lock (cacheLock)
        {
            pathCount = cache.Count;
            spriteCount = spriteCache.Count;
            long bytes = 0L;
            foreach (SpriteEntry e in spriteCache.Values)
            {
                if (e != null && e.Bmp != null)
                {
                    try { bytes += (long)e.Bmp.Width * e.Bmp.Height * 4L; } catch { }
                }
            }
            estBytes = bytes;
        }
    }
#endif

    public static void TrimSpriteCache()
    {
        lock (cacheLock)
        {
            if (spriteCache.Count == 0) return;
            foreach (SpriteEntry e in spriteCache.Values)
                if (e != null && e.Bmp != null) ArtLoader.EnqueueDispose(e.Bmp);
            spriteCache.Clear();
            spriteOrder.Clear();
        }
    }

    static GraphicsPath GetOrBuildBasePathCloneLocked(string name, IconDef def)
    {
        GraphicsPath basePath;
        if (!cache.TryGetValue(name, out basePath))
        {
            basePath = new GraphicsPath(FillMode.Alternate);
            for (int i = 0; i < def.Paths.Length; i++)
                AddSvg(basePath, def.Paths[i]);
            if (Math.Abs(def.Viewport - 960f) < 1f && basePath.PointCount > 0)
            {
                RectangleF b = basePath.GetBounds();
                if (b.Y < -1f)
                {
                    using (Matrix tm = new Matrix())
                    {
                        tm.Translate(0f, 960f);
                        basePath.Transform(tm);
                    }
                }
            }
            cache[name] = basePath;
        }
        return (GraphicsPath)basePath.Clone();
    }

    static Bitmap RasterizeSprite(GraphicsPath basePathClone, float vp, int rw, int rh, Color col)
    {
        return RasterizeSprite(basePathClone, vp, rw, rh, col, PixelFormat.Format32bppPArgb);
    }

    static Bitmap RasterizeSprite(GraphicsPath basePathClone, float vp, int rw, int rh, Color col, PixelFormat fmt)
    {
        Bitmap sprite = new Bitmap(rw + 2, rh + 2, fmt);
        using (Graphics sg = Graphics.FromImage(sprite))
        using (Matrix m = new Matrix())
        using (SolidBrush sb = new SolidBrush(col))
        {
            sg.Clear(Color.Transparent);
            sg.SmoothingMode = SmoothingMode.HighQuality;
            sg.PixelOffsetMode = PixelOffsetMode.HighQuality;
            m.Translate(1f, 1f);
            m.Scale(rw / vp, rh / vp);
            basePathClone.Transform(m);
            sg.FillPath(sb, basePathClone);
        }
        return sprite;
    }

    static SpriteEntry GetOrBuildSprite(string name, IconDef def, float vp, int rw, int rh, Color col, string sKey, PixelFormat fmt)
    {
        SpriteEntry se;
        lock (cacheLock)
        {
            if (spriteCache.TryGetValue(sKey, out se) && se != null && se.Bmp != null)
            {
                if (se.Node != null && se.Node != spriteOrder.Last)
                {
                    spriteOrder.Remove(se.Node);
                    spriteOrder.AddLast(se.Node);
                }
                return se;
            }
        }

        Bitmap sprite;
        using (GraphicsPath gp = GetBasePathClone(name, def))
            sprite = RasterizeSprite(gp, vp, rw, rh, col, fmt);

        lock (cacheLock)
        {
            SpriteEntry existing;
            if (spriteCache.TryGetValue(sKey, out existing) && existing != null && existing.Bmp != null)
            {
                sprite.Dispose();
                return existing;
            }
            while (spriteCache.Count >= MaxSpriteEntries && spriteOrder.First != null)
            {
                string oldest = spriteOrder.First.Value;
                spriteOrder.RemoveFirst();
                SpriteEntry dead;
                if (spriteCache.TryGetValue(oldest, out dead))
                {
                    spriteCache.Remove(oldest);
                    if (dead != null && dead.Bmp != null) ArtLoader.EnqueueDispose(dead.Bmp);
                }
            }
            SpriteEntry entry = new SpriteEntry();
            entry.Bmp = sprite;
            entry.Node = spriteOrder.AddLast(sKey);
            spriteCache[sKey] = entry;
            return entry;
        }
    }

    public static int PrewarmCoreIcons(int[] sizes, Color[] colors)
    {
        int warmed = 0;
        for (int i = 0; i < CoreBootIcons.Length; i++)
        {
            string name = CoreBootIcons[i];
            IconDef def;
            if (!defs.TryGetValue(name, out def)) continue;
            float vp = def.Viewport > 0f ? def.Viewport : 24f;

            using (GraphicsPath bp = GetBasePathClone(name, def))
            {
                warmed++;
                if (i >= PrewarmSpriteIconCount || sizes == null || sizes.Length == 0 || colors == null || colors.Length == 0)
                    continue;
                int sz = sizes[0];
                if (sz < 2 || sz + 2 > 96) continue;
                int colorLimit = Math.Min(2, colors.Length);
                for (int ci = 0; ci < colorLimit; ci++)
                {
                    Color col = colors[ci];
                    string sKey = string.Concat(name, "|", sz.ToString(), "x", sz.ToString(), "|", col.ToArgb().ToString());
                    bool exists;
                    lock (cacheLock)
                    {
                        exists = spriteCache.ContainsKey(sKey) || spriteCache.Count >= 180;
                    }
                    if (exists) continue;

                    using (GraphicsPath gp = (GraphicsPath)bp.Clone())
                    {
                        Bitmap sprite = RasterizeSprite(gp, vp, sz, sz, col);
                        lock (cacheLock)
                        {
                            if (spriteCache.ContainsKey(sKey) || spriteCache.Count >= MaxSpriteEntries)
                            {
                                sprite.Dispose();
                            }
                            else
                            {
                                SpriteEntry entry = new SpriteEntry();
                                entry.Bmp = sprite;
                                entry.Node = spriteOrder.AddLast(sKey);
                                spriteCache[sKey] = entry;
                                warmed++;
                            }
                        }
                    }
                }
            }
        }
        return warmed;
    }

    static GraphicsPath GetBasePathClone(string name, IconDef def)
    {
        lock (cacheLock)
        {
            return GetOrBuildBasePathCloneLocked(name, def);
        }
    }

    public static bool Draw(Graphics g, string name, RectangleF r, Color col)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (col.A == 0) return true;
        IconDef def;
        if (!defs.TryGetValue(name, out def)) return false;

        float vp = def.Viewport > 0f ? def.Viewport : 24f;
        int rw = Math.Max(1, (int)Math.Round(r.Width));
        int rh = Math.Max(1, (int)Math.Round(r.Height));
        int pw = rw + 2;
        int ph = rh + 2;
        if (col.A == 255 && !Theme.IsGliding && !EphemeralColorPass && pw >= 4 && ph >= 4 && pw <= 96 && ph <= 96)
        {
            string sKey = string.Concat(name, "|", rw.ToString(), "x", rh.ToString(), "|", col.ToArgb().ToString());
            SpriteEntry se = GetOrBuildSprite(name, def, vp, rw, rh, col, sKey, PixelFormat.Format32bppPArgb);
            lock (se)
            {
                g.DrawImageUnscaled(se.Bmp, (int)Math.Round(r.X) - 1, (int)Math.Round(r.Y) - 1);
            }
            return true;
        }

        if (pw >= 4 && ph >= 4 && pw <= 96 && ph <= 96)
        {
            string wKey = string.Concat(name, "|", rw.ToString(), "x", rh.ToString(), "|#W");
            SpriteEntry se = GetOrBuildSprite(name, def, vp, rw, rh, Color.White, wKey, PixelFormat.Format32bppArgb);
            ColorMatrix cm = new ColorMatrix();
            cm.Matrix00 = col.R / 255f;
            cm.Matrix11 = col.G / 255f;
            cm.Matrix22 = col.B / 255f;
            cm.Matrix33 = col.A / 255f;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                Rectangle dest = new Rectangle((int)Math.Round(r.X) - 1, (int)Math.Round(r.Y) - 1, pw, ph);
                lock (se)
                {
                    g.DrawImage(se.Bmp, dest, 0, 0, pw, ph, GraphicsUnit.Pixel, ia);
                }
            }
            return true;
        }

        SmoothingMode sm = g.SmoothingMode;
        PixelOffsetMode pm = g.PixelOffsetMode;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        using (GraphicsPath gp = GetBasePathClone(name, def))
        using (Matrix m = new Matrix())
        using (SolidBrush sb = new SolidBrush(col))
        {
            m.Translate(r.X, r.Y);
            m.Scale(r.Width / vp, r.Height / vp);
            gp.Transform(m);
            g.FillPath(sb, gp);
        }

        g.SmoothingMode = sm;
        g.PixelOffsetMode = pm;
        return true;
    }

    static void AddSvg(GraphicsPath gp, string d)
    {
        int i = 0, len = d.Length;
        float cx = 0, cy = 0, sx = 0, sy = 0;
        float lastC2x = 0, lastC2y = 0;
        float lastQx = 0, lastQy = 0;
        char cmd = ' ';
        char prevCmd = ' ';

        while (i < len)
        {
            SkipWs(d, ref i);
            if (i >= len) break;

            char ch = d[i];
            if (char.IsLetter(ch))
            {
                cmd = ch;
                i++;
                if (cmd == 'Z' || cmd == 'z')
                {
                    gp.CloseFigure();
                    cx = sx;
                    cy = sy;
                    prevCmd = cmd;
                    continue;
                }
            }

            switch (cmd)
            {
                case 'M':
                    cx = ReadNum(d, ref i); cy = ReadNum(d, ref i);
                    gp.StartFigure();
                    sx = cx; sy = cy;
                    prevCmd = cmd;
                    cmd = 'L';
                    break;
                case 'm':
                    cx += ReadNum(d, ref i); cy += ReadNum(d, ref i);
                    gp.StartFigure();
                    sx = cx; sy = cy;
                    prevCmd = cmd;
                    cmd = 'l';
                    break;
                case 'L':
                    {
                        float nx = ReadNum(d, ref i), ny = ReadNum(d, ref i);
                        if (Math.Abs(nx - cx) > 1e-4f || Math.Abs(ny - cy) > 1e-4f)
                            gp.AddLine(cx, cy, nx, ny);
                        cx = nx; cy = ny;
                        prevCmd = 'L';
                    }
                    break;
                case 'l':
                    {
                        float nx = cx + ReadNum(d, ref i), ny = cy + ReadNum(d, ref i);
                        if (Math.Abs(nx - cx) > 1e-4f || Math.Abs(ny - cy) > 1e-4f)
                            gp.AddLine(cx, cy, nx, ny);
                        cx = nx; cy = ny;
                        prevCmd = 'l';
                    }
                    break;
                case 'H':
                    {
                        float nx = ReadNum(d, ref i);
                        if (Math.Abs(nx - cx) > 1e-4f)
                            gp.AddLine(cx, cy, nx, cy);
                        cx = nx;
                        prevCmd = 'H';
                    }
                    break;
                case 'h':
                    {
                        float nx = cx + ReadNum(d, ref i);
                        if (Math.Abs(nx - cx) > 1e-4f)
                            gp.AddLine(cx, cy, nx, cy);
                        cx = nx;
                        prevCmd = 'h';
                    }
                    break;
                case 'V':
                    {
                        float ny = ReadNum(d, ref i);
                        if (Math.Abs(ny - cy) > 1e-4f)
                            gp.AddLine(cx, cy, cx, ny);
                        cy = ny;
                        prevCmd = 'V';
                    }
                    break;
                case 'v':
                    {
                        float ny = cy + ReadNum(d, ref i);
                        if (Math.Abs(ny - cy) > 1e-4f)
                            gp.AddLine(cx, cy, cx, ny);
                        cy = ny;
                        prevCmd = 'v';
                    }
                    break;
                case 'C':
                    {
                        float x1 = ReadNum(d, ref i), y1 = ReadNum(d, ref i);
                        float x2 = ReadNum(d, ref i), y2 = ReadNum(d, ref i);
                        float x = ReadNum(d, ref i), y = ReadNum(d, ref i);
                        gp.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                        lastC2x = x2; lastC2y = y2;
                        cx = x; cy = y;
                        prevCmd = 'C';
                    }
                    break;
                case 'c':
                    {
                        float x1 = cx + ReadNum(d, ref i), y1 = cy + ReadNum(d, ref i);
                        float x2 = cx + ReadNum(d, ref i), y2 = cy + ReadNum(d, ref i);
                        float x = cx + ReadNum(d, ref i), y = cy + ReadNum(d, ref i);
                        gp.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                        lastC2x = x2; lastC2y = y2;
                        cx = x; cy = y;
                        prevCmd = 'c';
                    }
                    break;
                case 'S':
                    {
                        float x1 = (prevCmd == 'C' || prevCmd == 'c' || prevCmd == 'S' || prevCmd == 's') ? (2f * cx - lastC2x) : cx;
                        float y1 = (prevCmd == 'C' || prevCmd == 'c' || prevCmd == 'S' || prevCmd == 's') ? (2f * cy - lastC2y) : cy;
                        float x2 = ReadNum(d, ref i), y2 = ReadNum(d, ref i);
                        float x = ReadNum(d, ref i), y = ReadNum(d, ref i);
                        gp.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                        lastC2x = x2; lastC2y = y2;
                        cx = x; cy = y;
                        prevCmd = 'S';
                    }
                    break;
                case 's':
                    {
                        float x1 = (prevCmd == 'C' || prevCmd == 'c' || prevCmd == 'S' || prevCmd == 's') ? (2f * cx - lastC2x) : cx;
                        float y1 = (prevCmd == 'C' || prevCmd == 'c' || prevCmd == 'S' || prevCmd == 's') ? (2f * cy - lastC2y) : cy;
                        float x2 = cx + ReadNum(d, ref i), y2 = cy + ReadNum(d, ref i);
                        float x = cx + ReadNum(d, ref i), y = cy + ReadNum(d, ref i);
                        gp.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                        lastC2x = x2; lastC2y = y2;
                        cx = x; cy = y;
                        prevCmd = 's';
                    }
                    break;
                case 'Q':
                    {
                        float qx = ReadNum(d, ref i), qy = ReadNum(d, ref i);
                        float x = ReadNum(d, ref i), y = ReadNum(d, ref i);
                        AddQuad(gp, cx, cy, qx, qy, x, y);
                        lastQx = qx; lastQy = qy;
                        cx = x; cy = y;
                        prevCmd = 'Q';
                    }
                    break;
                case 'q':
                    {
                        float qx = cx + ReadNum(d, ref i), qy = cy + ReadNum(d, ref i);
                        float x = cx + ReadNum(d, ref i), y = cy + ReadNum(d, ref i);
                        AddQuad(gp, cx, cy, qx, qy, x, y);
                        lastQx = qx; lastQy = qy;
                        cx = x; cy = y;
                        prevCmd = 'q';
                    }
                    break;
                case 'T':
                    {
                        float qx = (prevCmd == 'Q' || prevCmd == 'q' || prevCmd == 'T' || prevCmd == 't') ? (2f * cx - lastQx) : cx;
                        float qy = (prevCmd == 'Q' || prevCmd == 'q' || prevCmd == 'T' || prevCmd == 't') ? (2f * cy - lastQy) : cy;
                        float x = ReadNum(d, ref i), y = ReadNum(d, ref i);
                        AddQuad(gp, cx, cy, qx, qy, x, y);
                        lastQx = qx; lastQy = qy;
                        cx = x; cy = y;
                        prevCmd = 'T';
                    }
                    break;
                case 't':
                    {
                        float qx = (prevCmd == 'Q' || prevCmd == 'q' || prevCmd == 'T' || prevCmd == 't') ? (2f * cx - lastQx) : cx;
                        float qy = (prevCmd == 'Q' || prevCmd == 'q' || prevCmd == 'T' || prevCmd == 't') ? (2f * cy - lastQy) : cy;
                        float x = cx + ReadNum(d, ref i), y = cy + ReadNum(d, ref i);
                        AddQuad(gp, cx, cy, qx, qy, x, y);
                        lastQx = qx; lastQy = qy;
                        cx = x; cy = y;
                        prevCmd = 't';
                    }
                    break;
                default:
                    i++;
                    break;
            }
        }
    }

    static void AddQuad(GraphicsPath gp, float x0, float y0, float qx, float qy, float x, float y)
    {
        if (Math.Abs(x - x0) < 1e-4f && Math.Abs(y - y0) < 1e-4f && Math.Abs(qx - x0) < 1e-4f && Math.Abs(qy - y0) < 1e-4f)
            return;
        float c1x = x0 + (2f / 3f) * (qx - x0);
        float c1y = y0 + (2f / 3f) * (qy - y0);
        float c2x = x + (2f / 3f) * (qx - x);
        float c2y = y + (2f / 3f) * (qy - y);
        gp.AddBezier(x0, y0, c1x, c1y, c2x, c2y, x, y);
    }

    static void SkipWs(string s, ref int i)
    {
        while (i < s.Length && (s[i] == ' ' || s[i] == ',' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n'))
            i++;
    }

    static float ReadNum(string s, ref int i)
    {
        SkipWs(s, ref i);
        int start = i;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
        bool hasDot = false;
        while (i < s.Length)
        {
            char c = s[i];
            if (c >= '0' && c <= '9') { i++; continue; }
            if (c == '.' && !hasDot) { hasDot = true; i++; continue; }
            break;
        }
        if (i == start) return 0f;
        float v;
        float.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        return v;
    }
}
