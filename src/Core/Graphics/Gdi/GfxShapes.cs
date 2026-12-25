using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

static partial class Gfx
{
    public static GraphicsPath Round(Rectangle r, int radius)
    {
        return RoundF(new RectangleF(r.X, r.Y, r.Width, r.Height), radius);
    }

    public static GraphicsPath RoundF(RectangleF r, float radius)
    {
        GraphicsPath p = new GraphicsPath();
        if (radius <= 0f || r.Width <= 1f || r.Height <= 1f) { p.AddRectangle(r); return p; }
        float half = Math.Max(0.5f, Math.Min(r.Width, r.Height) / 2f);
        float rad = radius >= half ? half : radius;
        float d = Math.Max(1f, rad * 2f);
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRoundF(Graphics g, RectangleF rf, float radius, Brush brush)
    {
        if (rf.Width <= 1f || rf.Height <= 1f || brush == null) return;
        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        bool isCircle = Math.Abs(rf.Width - rf.Height) <= 1.5f && radius >= Math.Min(rf.Width, rf.Height) / 2f - 0.5f;
        if (isCircle)
            g.FillEllipse(brush, rf);
        else
            using (GraphicsPath p = RoundF(rf, radius))
                g.FillPath(brush, p);
        g.Restore(st);
    }

    public static void DrawRoundOutline(Graphics g, Rectangle r, float radius, Pen pen)
    {
        if (r.Width <= 1 || r.Height <= 1 || pen == null) return;
        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        RectangleF rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
        bool isCircle = Math.Abs(rf.Width - rf.Height) <= 1.5f && radius >= Math.Min(rf.Width, rf.Height) / 2f - 0.5f;
        if (isCircle)
            g.DrawEllipse(pen, rf);
        else
            using (GraphicsPath p = RoundF(rf, radius))
                g.DrawPath(pen, p);
        g.Restore(st);
    }

    public static void DrawRoundBorderHalf(Graphics g, RectangleF rf, float radius, Pen pen)
    {
        if (rf.Width <= 1f || rf.Height <= 1f || pen == null) return;
        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using (GraphicsPath p = RoundF(new RectangleF(rf.X + 0.5f, rf.Y + 0.5f, rf.Width - 1f, rf.Height - 1f), radius))
            g.DrawPath(pen, p);
        g.Restore(st);
    }

    public static GraphicsPath AsymRoundF(RectangleF r, float rLeft, float rRight)
    {
        GraphicsPath p = new GraphicsPath();
        if (r.Width <= 1f || r.Height <= 1f) { p.AddRectangle(r); return p; }
        float maxR = Math.Min(r.Width, r.Height) / 2f;
        float rl = Math.Max(0.5f, Math.Min(maxR, rLeft));
        float rr = Math.Max(0.5f, Math.Min(maxR, rRight));
        float dl = Math.Max(1f, rl * 2f);
        float dr = Math.Max(1f, rr * 2f);
        p.AddArc(r.X, r.Y, dl, dl, 180, 90);
        p.AddArc(r.Right - dr, r.Y, dr, dr, 270, 90);
        p.AddArc(r.Right - dr, r.Bottom - dr, dr, dr, 0, 90);
        p.AddArc(r.X, r.Bottom - dl, dl, dl, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static GraphicsPath AsymRoundVertF(RectangleF r, float rTop, float rBottom)
    {
        GraphicsPath p = new GraphicsPath();
        if (r.Width <= 1f || r.Height <= 1f) { p.AddRectangle(r); return p; }
        float maxR = Math.Min(r.Width, r.Height) / 2f;
        float rt = Math.Max(0.5f, Math.Min(maxR, rTop));
        float rb = Math.Max(0.5f, Math.Min(maxR, rBottom));
        float dt = Math.Max(1f, rt * 2f);
        float db = Math.Max(1f, rb * 2f);
        p.AddArc(r.X, r.Y, dt, dt, 180, 90);
        p.AddArc(r.Right - dt, r.Y, dt, dt, 270, 90);
        p.AddArc(r.Right - db, r.Bottom - db, db, db, 0, 90);
        p.AddArc(r.X, r.Bottom - db, db, db, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static GraphicsPath RoundCornersF(RectangleF r, float rTL, float rTR, float rBR, float rBL)
    {
        GraphicsPath p = new GraphicsPath();
        if (r.Width <= 0f || r.Height <= 0f) { p.AddRectangle(r); return p; }
        float maxR = Math.Min(r.Width, r.Height) * 0.5f;
        rTL = Math.Max(0f, Math.Min(maxR, rTL));
        rTR = Math.Max(0f, Math.Min(maxR, rTR));
        rBR = Math.Max(0f, Math.Min(maxR, rBR));
        rBL = Math.Max(0f, Math.Min(maxR, rBL));

        if (rTL > 0.2f) p.AddArc(r.X, r.Y, rTL * 2f, rTL * 2f, 180f, 90f);
        else p.AddLine(r.X, r.Y, r.X, r.Y);

        if (rTR > 0.2f) p.AddArc(r.Right - rTR * 2f, r.Y, rTR * 2f, rTR * 2f, 270f, 90f);
        else p.AddLine(r.Right, r.Y, r.Right, r.Y);

        if (rBR > 0.2f) p.AddArc(r.Right - rBR * 2f, r.Bottom - rBR * 2f, rBR * 2f, rBR * 2f, 0f, 90f);
        else p.AddLine(r.Right, r.Bottom, r.Right, r.Bottom);

        if (rBL > 0.2f) p.AddArc(r.X, r.Bottom - rBL * 2f, rBL * 2f, rBL * 2f, 90f, 90f);
        else p.AddLine(r.X, r.Bottom, r.X, r.Bottom);

        p.CloseFigure();
        return p;
    }

    public static void FillRoundCornersF(Graphics g, RectangleF r, float rTL, float rTR, float rBR, float rBL, Color fill)
    {
        using (GraphicsPath p = RoundCornersF(r, rTL, rTR, rBR, rBL))
        using (SolidBrush b = new SolidBrush(fill))
            g.FillPath(b, p);
    }

    static PointF[] BuildScallopedPoints(RectangleF rect, int lobes, float depthRatio, float rotationDeg, int minSteps)
    {
        float cx = rect.X + rect.Width * 0.5f;
        float cy = rect.Y + rect.Height * 0.5f;
        float rx = rect.Width * 0.5f;
        float ry = rect.Height * 0.5f;
        double rot = rotationDeg * Math.PI / 180.0;
        int n = Math.Max(minSteps, lobes * 12);
        PointF[] pts = new PointF[n];
        for (int i = 0; i < n; i++)
        {
            double localTh = (i * 2.0 * Math.PI) / n;
            double th = localTh + rot;
            double mod = 1.0 - depthRatio + depthRatio * Math.Cos(lobes * localTh);
            pts[i] = new PointF(cx + (float)(rx * mod * Math.Cos(th)), cy + (float)(ry * mod * Math.Sin(th)));
        }
        return pts;
    }

    public static GraphicsPath BuildScallopedPolygon(RectangleF rect, int lobes, float depthRatio, float rotationDeg)
    {
        GraphicsPath gp = new GraphicsPath();
        if (rect.Width <= 2f || rect.Height <= 2f || lobes < 3)
        {
            gp.AddEllipse(rect);
            return gp;
        }
        gp.AddClosedCurve(BuildScallopedPoints(rect, lobes, depthRatio, rotationDeg, 64), 0.35f);
        return gp;
    }

    static bool TryGetArtistShapeSpec(string seed, out int lobes, out float depthRatio, out float rotationDeg)
    {
        lobes = 0;
        depthRatio = 0f;
        rotationDeg = 0f;
        if (!Theme.UiEnhancements || string.IsNullOrEmpty(seed))
            return false;
        uint h = 2166136261u;
        for (int i = 0; i < seed.Length; i++)
        {
            h ^= seed[i];
            h *= 16777619u;
        }
        int kind = (int)(h % 9u);
        rotationDeg = ((int)((h >> 8) % 8u)) * 45f;
        switch (kind)
        {
            case 0: lobes = 12; depthRatio = 0.090f; break; // Sunny
            case 1: lobes = 4;  depthRatio = 0.090f; break; // Cookie4
            case 2: lobes = 6;  depthRatio = 0.085f; break; // Cookie6
            case 3: lobes = 7;  depthRatio = 0.080f; break; // Cookie7
            case 4: lobes = 9;  depthRatio = 0.075f; break; // Cookie9
            case 5: lobes = 12; depthRatio = 0.065f; break; // Cookie12
            case 6: lobes = 8;  depthRatio = 0.100f; break; // Clover8
            case 7: lobes = 10; depthRatio = 0.070f; break; // Puffy
            default: lobes = 5; depthRatio = 0.075f; break; // Bun
        }
        return true;
    }

    static PointF[] BuildArtistPolygonPoints(RectangleF rect, string seed, int minSteps)
    {
        int lobes;
        float depthRatio, rot;
        if (rect.Width <= 4f || rect.Height <= 4f || !TryGetArtistShapeSpec(seed, out lobes, out depthRatio, out rot))
            return null;
        return BuildScallopedPoints(rect, lobes, depthRatio, rot, minSteps);
    }

    public static GraphicsPath BuildArtistPolygon(RectangleF rect, string seed)
    {
        int lobes;
        float depthRatio, rot;
        if (rect.Width <= 4f || rect.Height <= 4f || !TryGetArtistShapeSpec(seed, out lobes, out depthRatio, out rot))
        {
            GraphicsPath circle = new GraphicsPath();
            circle.AddEllipse(rect);
            return circle;
        }
        return BuildScallopedPolygon(rect, lobes, depthRatio, rot);
    }

    sealed class PolyScaledCacheEntry
    {
        public Bitmap Bmp;
        public Image SrcRef;
    }

    static readonly Dictionary<string, PolyScaledCacheEntry> polyScaledCache = new Dictionary<string, PolyScaledCacheEntry>();
    static readonly List<string> polyScaledOrder = new List<string>();

    static Bitmap GetOrBuildScaledPolyBitmap(Image img, Rectangle src, int w, int h)
    {
        string key = RuntimeHelpers.GetHashCode(img) + "|" + src.X + "," + src.Y + "," + src.Width + "," + src.Height + "|" + w + "x" + h;
        PolyScaledCacheEntry entry;
        if (polyScaledCache.TryGetValue(key, out entry) && entry != null && object.ReferenceEquals(entry.SrcRef, img) && entry.Bmp != null)
        {
            int idx = polyScaledOrder.IndexOf(key);
            if (idx >= 0 && idx < polyScaledOrder.Count - 1)
            {
                polyScaledOrder.RemoveAt(idx);
                polyScaledOrder.Add(key);
            }
            return entry.Bmp;
        }
        if (entry != null && entry.Bmp != null)
        {
            ArtLoader.EnqueueDispose(entry.Bmp);
            polyScaledCache.Remove(key);
            polyScaledOrder.Remove(key);
        }

        Bitmap created = CreateScaledCopy(img, src, w, h);
        polyScaledCache[key] = new PolyScaledCacheEntry { Bmp = created, SrcRef = img };
        polyScaledOrder.Add(key);
        while (polyScaledOrder.Count > 36)
        {
            string ev = polyScaledOrder[0];
            polyScaledOrder.RemoveAt(0);
            PolyScaledCacheEntry old;
            if (polyScaledCache.TryGetValue(ev, out old))
            {
                polyScaledCache.Remove(ev);
                if (old != null && old.Bmp != null) ArtLoader.EnqueueDispose(old.Bmp);
            }
        }
        return created;
    }

    static void FillTransformedTexture(Graphics g, TextureBrush tb, GraphicsPath clipPath, RectangleF dest, int w, int h)
    {
        tb.TranslateTransform(dest.X, dest.Y);
        if (Math.Abs(dest.Width - w) > 0.01f || Math.Abs(dest.Height - h) > 0.01f)
            tb.ScaleTransform(dest.Width / (float)w, dest.Height / (float)h);
        g.FillPath(tb, clipPath);
    }

    public static void DrawPolygonImage(Graphics g, Image img, GraphicsPath clipPath, RectangleF dest, float alpha)
    {
        if (img == null || clipPath == null || alpha <= 0.003f || dest.Width <= 1f || dest.Height <= 1f) return;
        int w = Math.Max(2, (int)Math.Ceiling(dest.Width));
        int h = Math.Max(2, (int)Math.Ceiling(dest.Height));
        Rectangle destI = new Rectangle((int)Math.Floor(dest.X), (int)Math.Floor(dest.Y), w, h);
        Rectangle src = Rectangle.Intersect(CropSrcRect(img, destI), new Rectangle(0, 0, img.Width, img.Height));
        if (src.Width <= 0 || src.Height <= 0) return;

        GraphicsState st = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighSpeed;

            Bitmap scaled = GetOrBuildScaledPolyBitmap(img, src, w, h);
            if (alpha >= 0.999f)
            {
                using (TextureBrush tb = new TextureBrush(scaled, WrapMode.Clamp, new Rectangle(0, 0, w, h)))
                    FillTransformedTexture(g, tb, clipPath, dest, w, h);
            }
            else
            {
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    ColorMatrix cm = new ColorMatrix();
                    cm.Matrix33 = Math.Min(1f, alpha);
                    ia.SetColorMatrix(cm);
                    using (TextureBrush tb = new TextureBrush(scaled, new Rectangle(0, 0, w, h), ia))
                        FillTransformedTexture(g, tb, clipPath, dest, w, h);
                }
            }
        }
        finally
        {
            g.Restore(st);
        }
    }

    sealed class ArtistPolyCacheEntry
    {
        public Bitmap Bmp;
        public Image SrcRef;
        public bool IsFast;
    }

    static readonly Dictionary<string, ArtistPolyCacheEntry> artistPolyCache = new Dictionary<string, ArtistPolyCacheEntry>();
    static readonly List<string> artistPolyOrder = new List<string>();

    static Bitmap GetOrBuildCachedArtistPolygonBitmap(Image img, RectangleF cacheDest, string seed)
    {
        if (img == null || cacheDest.Width <= 1f || cacheDest.Height <= 1f) return null;
        int w = Math.Max(2, (int)Math.Round(cacheDest.Width));
        int h = Math.Max(2, (int)Math.Round(cacheDest.Height));
        string key = (seed ?? "") + "|" + w + "x" + h;
        ArtistPolyCacheEntry entry;
        if (artistPolyCache.TryGetValue(key, out entry) && entry != null && object.ReferenceEquals(entry.SrcRef, img) && entry.Bmp != null)
        {
            if (!entry.IsFast || FastScrollQuality)
            {
                int idx = artistPolyOrder.IndexOf(key);
                if (idx >= 0 && idx < artistPolyOrder.Count - 1)
                {
                    artistPolyOrder.RemoveAt(idx);
                    artistPolyOrder.Add(key);
                }
                return entry.Bmp;
            }
            if (hqBudgetActive && hqUpgradeBudget <= 0)
            {
                PendingHqUpgrade = true;
                int idx = artistPolyOrder.IndexOf(key);
                if (idx >= 0 && idx < artistPolyOrder.Count - 1)
                {
                    artistPolyOrder.RemoveAt(idx);
                    artistPolyOrder.Add(key);
                }
                return entry.Bmp;
            }
        }
        if (entry != null && entry.Bmp != null)
        {
            ArtLoader.EnqueueDispose(entry.Bmp);
            artistPolyCache.Remove(key);
            artistPolyOrder.Remove(key);
        }

        bool buildFast = FastScrollQuality || (hqBudgetActive && hqUpgradeBudget <= 0);
        if (buildFast)
        {
            if (!FastScrollQuality && hqBudgetActive) PendingHqUpgrade = true;
        }
        else if (hqBudgetActive)
        {
            hqUpgradeBudget--;
        }

        Bitmap cached = null;
        bool builtWithGpu = false;
        RectangleF localRf = new RectangleF(1f, 1f, w, h);
        if (!buildFast && Direct2DEngine.IsActive && (long)w * h >= 12000L && img is Bitmap)
        {
            PointF[] pts = BuildArtistPolygonPoints(localRf, seed, 96);
            Rectangle srcCrop = Rectangle.Intersect(CropSrcRect(img, Rectangle.Round(cacheDest)), new Rectangle(0, 0, img.Width, img.Height));
            if (pts != null && srcCrop.Width > 0 && srcCrop.Height > 0)
            {
                cached = Direct2DEngine.TryBuildPolygonBitmap((Bitmap)img, srcCrop, w + 2, h + 2, localRf, pts);
                if (cached != null)
                    builtWithGpu = true;
            }
        }
        if (cached == null)
        {
            cached = new Bitmap(w + 2, h + 2, PixelFormat.Format32bppPArgb);
            using (Graphics cg = Graphics.FromImage(cached))
            {
                cg.Clear(Color.Transparent);
                using (GraphicsPath poly = BuildArtistPolygon(localRf, seed))
                {
                    if (buildFast)
                    {
                        Rectangle srcFast = Rectangle.Intersect(CropSrcRect(img, Rectangle.Round(cacheDest)), new Rectangle(0, 0, img.Width, img.Height));
                        if (srcFast.Width > 0 && srcFast.Height > 0)
                        {
                            cg.SmoothingMode = SmoothingMode.AntiAlias;
                            cg.InterpolationMode = InterpolationMode.Bilinear;
                            cg.CompositingQuality = CompositingQuality.HighSpeed;
                            cg.SetClip(poly, CombineMode.Intersect);
                            cg.DrawImage(img, localRf, srcFast, GraphicsUnit.Pixel);
                        }
                    }
                    else
                    {
                        DrawPolygonImage(cg, img, poly, localRf, 1f);
                    }
                }
            }
        }

        artistPolyCache[key] = new ArtistPolyCacheEntry { Bmp = cached, SrcRef = img, IsFast = !builtWithGpu && buildFast };
        artistPolyOrder.Add(key);
        while (artistPolyOrder.Count > 36)
        {
            string ev = artistPolyOrder[0];
            artistPolyOrder.RemoveAt(0);
            ArtistPolyCacheEntry old;
            if (artistPolyCache.TryGetValue(ev, out old))
            {
                artistPolyCache.Remove(ev);
                if (old != null && old.Bmp != null) ArtLoader.EnqueueDispose(old.Bmp);
            }
        }
        return cached;
    }

    public static void DrawCachedArtistPolygon(Graphics g, Image img, RectangleF dest, string seed)
    {
        DrawCachedArtistPolygonScaled(g, img, dest, dest, seed);
    }

    public static void DrawCachedArtistPolygonScaled(Graphics g, Image img, RectangleF cacheSizeRef, RectangleF drawDest, string seed)
    {
        if (g == null || img == null || drawDest.Width <= 1f || drawDest.Height <= 1f) return;
        Bitmap cached = GetOrBuildCachedArtistPolygonBitmap(img, cacheSizeRef, seed);
        if (cached == null) return;
        int w = Math.Max(2, (int)Math.Round(cacheSizeRef.Width));
        int h = Math.Max(2, (int)Math.Round(cacheSizeRef.Height));
        if (Math.Abs(drawDest.Width - w) <= 1f && Math.Abs(drawDest.Height - h) <= 1f)
        {
            g.DrawImageUnscaled(cached, (int)Math.Round(drawDest.X) - 1, (int)Math.Round(drawDest.Y) - 1);
            return;
        }
        GraphicsState st = g.Save();
        try
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(cached,
                new RectangleF(drawDest.X - 1f, drawDest.Y - 1f, drawDest.Width + 2f, drawDest.Height + 2f),
                new RectangleF(0f, 0f, cached.Width, cached.Height),
                GraphicsUnit.Pixel);
        }
        finally
        {
            g.Restore(st);
        }
    }

    public static void DrawVinylDisc(Graphics g, float cx, float cy, float diameter, Color discCol, Color grooveCol, float rotDeg)
    {
        if (g == null || diameter <= 2f) return;
        float r = diameter * 0.5f;
        RectangleF rf = new RectangleF(cx - r, cy - r, diameter, diameter);
        using (SolidBrush db = new SolidBrush(discCol))
            g.FillEllipse(db, rf);
        using (SolidBrush sheen = new SolidBrush(Color.FromArgb(38, 255, 255, 255)))
        {
            g.FillPie(sheen, rf.X, rf.Y, rf.Width, rf.Height, rotDeg - 24f, 48f);
            g.FillPie(sheen, rf.X, rf.Y, rf.Width, rf.Height, rotDeg + 156f, 48f);
        }
        using (Pen gp = new Pen(grooveCol, Math.Max(0.7f, diameter * 0.0045f)))
        {
            for (int i = 1; i <= 14; i++)
            {
                float gr = r * (0.40f + 0.56f * (i / 14f));
                g.DrawEllipse(gp, cx - gr, cy - gr, gr * 2f, gr * 2f);
            }
        }
    }

    public static void TrimArtistPolyCache()
    {
        TrimRoundedThumbCache();
        AutoPlaylistArt.TrimCache();
        MaterialIcons.TrimSpriteCache();
        Direct2DEngine.TrimScratch();
        if (polyScaledCache.Count > 0)
        {
            foreach (PolyScaledCacheEntry pe in polyScaledCache.Values)
                if (pe != null && pe.Bmp != null) ArtLoader.EnqueueDispose(pe.Bmp);
            polyScaledCache.Clear();
            polyScaledOrder.Clear();
        }
        if (artistPolyCache.Count == 0) return;
        foreach (ArtistPolyCacheEntry e in artistPolyCache.Values)
            if (e != null && e.Bmp != null) ArtLoader.EnqueueDispose(e.Bmp);
        artistPolyCache.Clear();
        artistPolyOrder.Clear();
    }
}
