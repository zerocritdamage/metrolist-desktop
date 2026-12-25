using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Text;

// 1:1 port of ui/screens/HomeContent.kt & ui/components/HomeComponents.kt & SpeedDialGrid.kt
static class AutoPlaylistArt
{
    static readonly Dictionary<string, Bitmap> artCache = new Dictionary<string, Bitmap>();
    static readonly List<string> artCacheOrder = new List<string>();

    public static void TrimCache()
    {
        if (artCache.Count == 0) return;
        foreach (Bitmap b in artCache.Values)
            if (b != null) ArtLoader.EnqueueDispose(b);
        artCache.Clear();
        artCacheOrder.Clear();
    }

    public static void Draw(Graphics g, Rectangle rect, float radius, int artStyle, IK icon, string customImgKey)
    {
        Draw(g, rect, radius, artStyle, icon, customImgKey, null);
    }

    static void DrawCoverTile(Graphics g, Bitmap bmp, Rectangle tile)
    {
        if (tile.Width <= 0 || tile.Height <= 0) return;
        GraphicsState st = g.Save();
        g.SetClip(tile, CombineMode.Intersect);
        if (bmp != null && bmp.Width > 0 && bmp.Height > 0)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float srcAspect = (float)bmp.Width / bmp.Height;
            float dstAspect = (float)tile.Width / tile.Height;
            Rectangle src;
            if (Math.Abs(srcAspect - dstAspect) < 0.02f)
            {
                src = new Rectangle(0, 0, bmp.Width, bmp.Height);
            }
            else if (srcAspect > dstAspect)
            {
                int newW = Math.Max(1, (int)Math.Round(bmp.Height * dstAspect));
                src = new Rectangle((bmp.Width - newW) / 2, 0, newW, bmp.Height);
            }
            else
            {
                int newH = Math.Max(1, (int)Math.Round(bmp.Width / dstAspect));
                src = new Rectangle(0, (bmp.Height - newH) / 2, bmp.Width, newH);
            }
            g.DrawImage(bmp, tile, src, GraphicsUnit.Pixel);
        }
        else
        {
            using (SolidBrush ph = new SolidBrush(Theme.SurfaceContainerHigh))
                g.FillRectangle(ph, tile);
        }
        g.Restore(st);
    }

    static bool TryDrawCachedArt(Graphics g, Rectangle rect, string cacheKey)
    {
        Bitmap cached;
        if (artCache.TryGetValue(cacheKey, out cached) && cached != null)
        {
            int idx = artCacheOrder.IndexOf(cacheKey);
            if (idx >= 0 && idx < artCacheOrder.Count - 1)
            {
                artCacheOrder.RemoveAt(idx);
                artCacheOrder.Add(cacheKey);
            }
            g.DrawImageUnscaled(cached, rect.X, rect.Y);
            return true;
        }
        return false;
    }

    static void StoreCachedArt(string cacheKey, Bitmap rounded)
    {
        artCache[cacheKey] = rounded;
        artCacheOrder.Add(cacheKey);
        while (artCacheOrder.Count > 32)
        {
            string ev = artCacheOrder[0];
            artCacheOrder.RemoveAt(0);
            Bitmap old;
            if (artCache.TryGetValue(ev, out old))
            {
                artCache.Remove(ev);
                if (old != null) ArtLoader.EnqueueDispose(old);
            }
        }
    }

    public static void Draw(Graphics g, Rectangle rect, float radius, int artStyle, IK icon, string customImgKey, string[] collageKeys)
    {
        if (rect.Width <= 1 || rect.Height <= 1) return;
        float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) * 0.5f);
        if (!string.IsNullOrEmpty(customImgKey) && (collageKeys == null || collageKeys.Length <= 1))
        {
            Bitmap bmp = rect.Width >= 160 ? (ArtLoader.GetHero(customImgKey) ?? ArtLoader.GetThumb(customImgKey)) : ArtLoader.GetThumb(customImgKey);
            if (bmp != null)
            {
                Gfx.DrawRoundImage(g, bmp, rect, (int)Math.Round(r));
                return;
            }
        }
        if (collageKeys != null && collageKeys.Length >= 2)
        {
            int n = Math.Min(4, collageKeys.Length);
            int hw = rect.Width / 2;
            int hh = rect.Height / 2;
            int tileMax = Math.Max(hw, hh);
            bool useHero = tileMax >= 180;
            StringBuilder settledSb = new StringBuilder(128);
            settledSb.Append(useHero ? "col_hq|" : "col_sq|")
                     .Append(rect.Width).Append('x').Append(rect.Height)
                     .Append('|').Append((int)Math.Round(r * 10f))
                     .Append('|').Append(Theme.SurfaceContainerHigh.ToArgb());
            for (int q = 0; q < n; q++)
                settledSb.Append('|').Append(collageKeys[q] ?? "");
            string settledKey = settledSb.ToString();
            if (TryDrawCachedArt(g, rect, settledKey)) return;

            Bitmap[] tileBmps = new Bitmap[n];
            bool allSettled = true;
            StringBuilder keySb = new StringBuilder(128);
            keySb.Append("col|").Append(rect.Width).Append('x').Append(rect.Height)
                 .Append('|').Append((int)Math.Round(r * 10f))
                 .Append('|').Append(Theme.SurfaceContainerHigh.ToArgb());
            for (int q = 0; q < n; q++)
            {
                string qk = collageKeys[q];
                Bitmap qb = null;
                if (!string.IsNullOrEmpty(qk))
                {
                    qb = useHero ? (ArtLoader.GetHero(qk) ?? ArtLoader.GetThumb(qk)) : ArtLoader.GetThumb(qk);
                    if (qb == null || (useHero ? ArtLoader.IsHeroLoading(qk) : ArtLoader.IsLoading(qk)))
                        allSettled = false;
                }
                tileBmps[q] = qb;
                keySb.Append('|').Append(qk ?? "").Append('#').Append(qb != null ? RuntimeHelpers.GetHashCode(qb) : 0);
            }
            string colCacheKey = allSettled ? settledKey : keySb.ToString();
            if (TryDrawCachedArt(g, rect, colCacheKey)) return;

            Rectangle[] tiles;
            if (n == 2)
            {
                tiles = new Rectangle[]
                {
                    new Rectangle(0, 0, hw, rect.Height),
                    new Rectangle(hw, 0, rect.Width - hw, rect.Height)
                };
            }
            else if (n == 3)
            {
                tiles = new Rectangle[]
                {
                    new Rectangle(0, 0, hw, hh),
                    new Rectangle(hw, 0, rect.Width - hw, hh),
                    new Rectangle(0, hh, rect.Width, rect.Height - hh)
                };
            }
            else
            {
                tiles = new Rectangle[]
                {
                    new Rectangle(0, 0, hw, hh),
                    new Rectangle(hw, 0, rect.Width - hw, hh),
                    new Rectangle(0, hh, hw, rect.Height - hh),
                    new Rectangle(hw, hh, rect.Width - hw, rect.Height - hh)
                };
            }
            Bitmap colRounded = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppPArgb);
            using (Bitmap tmp = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics tg = Graphics.FromImage(tmp))
                {
                    tg.SmoothingMode = SmoothingMode.AntiAlias;
                    tg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    tg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    tg.CompositingQuality = CompositingQuality.HighQuality;
                    for (int q = 0; q < n; q++)
                        DrawCoverTile(tg, tileBmps[q], tiles[q]);
                }
                using (Graphics rg = Graphics.FromImage(colRounded))
                {
                    rg.Clear(Color.Transparent);
                    Gfx.DrawAntiAliasedRoundBitmap(rg, tmp, new Rectangle(0, 0, rect.Width, rect.Height), r);
                }
            }
            StoreCachedArt(colCacheKey, colRounded);
            g.DrawImageUnscaled(colRounded, rect.X, rect.Y);
            return;
        }
        if (collageKeys != null && collageKeys.Length == 1 && !string.IsNullOrEmpty(collageKeys[0]))
        {
            string k0 = collageKeys[0];
            Bitmap b0 = rect.Width >= 160 ? (ArtLoader.GetHero(k0) ?? ArtLoader.GetThumb(k0)) : ArtLoader.GetThumb(k0);
            if (b0 != null)
            {
                Gfx.DrawRoundImage(g, b0, rect, (int)Math.Round(r));
                return;
            }
        }
        if (artStyle == 5)
        {
            string pl5Key = string.Concat("pl5|", rect.Width.ToString(), "x", rect.Height.ToString(), "|",
                ((int)Math.Round(r * 10f)).ToString(), "|", Theme.SecondaryContainer.ToArgb().ToString(), "|",
                Theme.PrimaryContainer.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
                Theme.OnSecondaryContainer.ToArgb().ToString());
            if (TryDrawCachedArt(g, rect, pl5Key)) return;

            Bitmap pl5Rounded = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppPArgb);
            using (Bitmap tmp = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics tg = Graphics.FromImage(tmp))
                {
                    tg.SmoothingMode = SmoothingMode.AntiAlias;
                    tg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    tg.CompositingQuality = CompositingQuality.HighQuality;
                    RectangleF gradRf = new RectangleF(-1f, -1f, rect.Width + 2f, rect.Height + 2f);
                    using (LinearGradientBrush lg = new LinearGradientBrush(gradRf,
                        Theme.SecondaryContainer, Theme.PrimaryContainer, LinearGradientMode.ForwardDiagonal))
                    {
                        lg.WrapMode = WrapMode.TileFlipXY;
                        tg.FillRectangle(lg, 0f, 0f, rect.Width, rect.Height);
                    }
                    using (SolidBrush blob = new SolidBrush(Color.FromArgb(40, Theme.Accent)))
                        tg.FillEllipse(blob, rect.Width * 0.35f, rect.Height * 0.35f, rect.Width * 0.85f, rect.Height * 0.85f);
                }
                using (Graphics rg = Graphics.FromImage(pl5Rounded))
                {
                    rg.Clear(Color.Transparent);
                    Gfx.DrawAntiAliasedRoundBitmap(rg, tmp, new Rectangle(0, 0, rect.Width, rect.Height), r);
                    float pIco = rect.Width * 0.44f;
                    Ico.Draw(rg, IK.List, new RectangleF((rect.Width - pIco) * 0.5f, (rect.Height - pIco) * 0.5f, pIco, pIco), Theme.OnSecondaryContainer);
                }
            }
            StoreCachedArt(pl5Key, pl5Rounded);
            g.DrawImageUnscaled(pl5Rounded, rect.X, rect.Y);
            return;
        }

        string cacheKey = rect.Width + "x" + rect.Height + "|" + ((int)Math.Round(r * 10f)) + "|" + artStyle + "|" + ((int)icon);
        if (TryDrawCachedArt(g, rect, cacheKey)) return;

        Color c1, c2, wave1, wave2, fgCol;
        switch (artStyle)
        {
            case 0: // Liked
                c1 = Color.FromArgb(0xFF, 0x3D, 0x7F);
                c2 = Color.FromArgb(0xEC, 0x00, 0x6C);
                wave1 = Color.FromArgb(145, 0xFF, 0x9E, 0xC4);
                wave2 = Color.FromArgb(125, 0xBE, 0x12, 0x52);
                fgCol = Color.FromArgb(0x63, 0x05, 0x26);
                break;
            case 1: // Downloaded
                c1 = Color.FromArgb(0xFB, 0xBF, 0x24);
                c2 = Color.FromArgb(0xF9, 0x73, 0x16);
                wave1 = Color.FromArgb(135, 0xFE, 0xE2, 0x9B);
                wave2 = Color.FromArgb(115, 0xEA, 0x58, 0x0C);
                fgCol = Color.FromArgb(0x5B, 0x2E, 0x0A);
                break;
            case 2: // My top 100
                c1 = Color.FromArgb(0x6E, 0xE7, 0xB7);
                c2 = Color.FromArgb(0xBE, 0xF2, 0x64);
                wave1 = Color.FromArgb(135, 0x22, 0xC5, 0x5E);
                wave2 = Color.FromArgb(130, 0xEC, 0xFC, 0xCB);
                fgCol = Color.FromArgb(0x13, 0x3E, 0x22);
                break;
            case 3: // Cached
                c1 = Color.FromArgb(0xA3, 0xE6, 0x35);
                c2 = Color.FromArgb(0x4F, 0x46, 0xE5);
                wave1 = Color.FromArgb(145, 0x5E, 0x86, 0xF5);
                wave2 = Color.FromArgb(130, 0xD9, 0xF9, 0x9D);
                fgCol = Color.FromArgb(0x1D, 0x27, 0x3B);
                break;
            default: // Uploaded
                c1 = Color.FromArgb(0xA5, 0xF3, 0xFC);
                c2 = Color.FromArgb(0x25, 0x63, 0xEB);
                wave1 = Color.FromArgb(135, 0x38, 0xBD, 0xF8);
                wave2 = Color.FromArgb(120, 0xDB, 0xEA, 0xFE);
                fgCol = Color.FromArgb(0x17, 0x30, 0x6E);
                break;
        }

        Bitmap rounded = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppPArgb);
        using (Bitmap flat = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppPArgb))
        {
            using (Graphics fg = Graphics.FromImage(flat))
            {
                fg.SmoothingMode = SmoothingMode.AntiAlias;
                fg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                fg.CompositingQuality = CompositingQuality.HighQuality;
                float w = rect.Width, h = rect.Height;
                using (LinearGradientBrush lg = new LinearGradientBrush(new RectangleF(-1f, -1f, w + 2f, h + 2f), c1, c2, 42f))
                {
                    lg.WrapMode = WrapMode.TileFlipXY;
                    fg.FillRectangle(lg, 0f, 0f, w, h);
                }

                using (SolidBrush b1 = new SolidBrush(wave1))
                using (SolidBrush b2 = new SolidBrush(wave2))
                {
                    if (artStyle == 0)
                    {
                        fg.FillEllipse(b1, -w * 0.15f, h * 0.08f, w * 0.95f, h * 0.95f);
                        fg.FillPie(b2, w * 0.25f, -h * 0.20f, w * 1.15f, h * 1.25f, 45f, 180f);
                    }
                    else if (artStyle == 1)
                    {
                        PointF[] tri1 = { new PointF(-2f, h * 0.18f), new PointF(w * 0.62f, h * 0.52f), new PointF(-2f, h * 0.92f) };
                        PointF[] tri2 = { new PointF(w + 2f, h * 0.04f), new PointF(w + 2f, h + 2f), new PointF(w * 0.38f, h + 2f) };
                        fg.FillPolygon(b1, tri1);
                        fg.FillPolygon(b2, tri2);
                    }
                    else if (artStyle == 2)
                    {
                        fg.FillEllipse(b1, -w * 0.22f, -h * 0.30f, w * 0.85f, h * 0.85f);
                        fg.FillEllipse(b2, w * 0.10f, h * 0.18f, w * 1.10f, h * 1.10f);
                    }
                    else if (artStyle == 3)
                    {
                        fg.FillEllipse(b1, w * 0.12f, h * 0.05f, w * 1.05f, h * 1.05f);
                        fg.FillEllipse(b2, -w * 0.32f, h * 0.42f, w * 0.85f, h * 0.85f);
                    }
                    else
                    {
                        fg.FillEllipse(b2, -w * 0.12f, -h * 0.18f, w * 0.92f, h * 0.92f);
                        fg.FillEllipse(b1, w * 0.18f, h * 0.28f, w * 1.05f, h * 0.95f);
                    }
                }

                float icoSz = w * 0.50f;
                Ico.Draw(fg, icon, new RectangleF((w - icoSz) * 0.5f, (h - icoSz) * 0.5f, icoSz, icoSz), fgCol, icon == IK.HeartFill);
            }

            using (Graphics rg = Graphics.FromImage(rounded))
            {
                rg.Clear(Color.Transparent);
                Gfx.DrawAntiAliasedRoundBitmap(rg, flat, new Rectangle(0, 0, rect.Width, rect.Height), r);
            }
        }

        StoreCachedArt(cacheKey, rounded);
        g.DrawImageUnscaled(rounded, rect.X, rect.Y);
    }
}
