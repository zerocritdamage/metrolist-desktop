using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

// GDI+ fallback paint path for Expressive pill MiniPlayer
sealed partial class MiniPlayerControl
{
    protected override void OnPaint(PaintEventArgs e)
    {
        if (!Direct2DEngine.IsActive)
        {
            if (gpuPresenter != null) gpuPresenter.ReleaseTextures();
            if (staticFgCache != null) { staticFgCache.Dispose(); staticFgCache = null; staticFgSig = ""; }
            if (cookieScratch != null) { cookieScratch.Dispose(); cookieScratch = null; cookieSig = ""; }
        }
        PaintContent(e.Graphics, e.ClipRectangle);
    }

    void PaintContent(Graphics g, Rectangle clipRect)
    {
        if (Width <= 0 || Height <= 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        Track cur = CurrentTrack();
        Bitmap barBmp = ArtworkBitmap();
        float barArtAmt = ArtAlpha();
        bool playing = IsPlayingNow();
        bool loadingNow = cur != null && IsLoadingTrack();
        Point bm = mouseIn ? mousePos : new Point(-1000, -1000);
        bool inBar = mouseIn && ClientRectangle.Contains(bm);

        // Upstream 1:1 ExpressiveMiniPlayer.kt: PrimaryContainer capsule, 44dp rotating cookie art, [Prev | Play/Pause | Next]
        RectangleF pillRf = new RectangleF(0.75f, 0.75f, Width - 1.5f, Height - 2.25f);
        float rad = pillRf.Height * 0.5f;
        Color pillBg = cur != null ? Theme.PrimaryContainer : Theme.SurfaceContainer;
        Color onPill = cur != null ? Theme.OnPrimaryContainer : Theme.Text;
        Color subCol = SongRowComponent.ActiveSubtitleColor(onPill);

        RectangleF artR, prevR, playR, nextR;
        GetExpressiveMiniGeometry(Width, Height, out artR, out prevR, out playR, out nextR);
        bool hotPrev = inBar && !prevR.IsEmpty && prevR.Contains(bm.X, bm.Y);
        bool hotPlay = inBar && playR.Contains(bm.X, bm.Y);
        bool hotNext = inBar && nextR.Contains(bm.X, bm.Y);
        Bitmap art = cur != null ? (ArtLoader.GetThumb(cur.Src) ?? ArtLoader.Placeholder(cur.Title + cur.Artist)) : ArtLoader.Placeholder("none");
        float angle = Theme.UiEnhancements ? CookieAngle() : 0f;

        bool wantFast = cookieFastPending;
        cookieFastPending = false;
        bool fastCookie = wantFast && !backdropDirty &&
            backdropCache != null && backdropCache.Width == Width && backdropCache.Height == Height &&
            backdropBg == pillBg &&
            clipRect.Width > 0 && clipRect.Height > 0 &&
            clipRect.Left >= cookieFastRect.Left - 2 && clipRect.Top >= cookieFastRect.Top - 2 &&
            clipRect.Right <= cookieFastRect.Right + 2 && clipRect.Bottom <= cookieFastRect.Bottom + 2;

        if (fastCookie)
        {
            g.DrawImage(backdropCache, clipRect.X, clipRect.Y, clipRect, GraphicsUnit.Pixel);
            DrawExpressiveArtworkAndSpinner(g, cur, barBmp, barArtAmt, artR, art, angle, loadingNow);
            return;
        }

        if ((UnderlayList != null && UnderlayList.Visible && UnderlayList.IsScrolling) ||
            (UnderlaySettings != null && UnderlaySettings.Visible && UnderlaySettings.IsScrolling))
        {
            string fgKey = string.Concat(
                Width.ToString(), "|", Height.ToString(), "|",
                cur != null ? (cur.Src ?? "") : "", "|",
                cur != null ? (cur.Title ?? "") : "", "|",
                playing ? "1" : "0", "|",
                loadingNow ? "1" : "0", "|",
                pillBg.ToArgb().ToString(), "|",
                onPill.ToArgb().ToString(), "|",
                Theme.LightMode ? "1" : "0", "|",
                Theme.UiEnhancements ? "1" : "0", "|",
                ArtLoader.DisableImages ? "1" : "0", "|",
                ((int)Math.Round(angle * 10f)).ToString(), "|",
                art != null ? RuntimeHelpers.GetHashCode(art).ToString() : "0");
            if (pillFgCache == null || pillFgCache.Width != Width || pillFgCache.Height != Height || pillFgKey != fgKey)
            {
                if (pillFgCache == null || pillFgCache.Width != Width || pillFgCache.Height != Height)
                {
                    if (pillFgCache != null) pillFgCache.Dispose();
                    pillFgCache = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppPArgb);
                }
                using (Graphics fg = Graphics.FromImage(pillFgCache))
                {
                    fg.Clear(Color.Transparent);
                    fg.SmoothingMode = SmoothingMode.AntiAlias;
                    fg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    fg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    DrawExpressiveForeground(fg, cur, barBmp, barArtAmt, playing, pillRf, rad, pillBg, onPill, subCol, artR, prevR, playR, nextR, false, false, false, art, angle, loadingNow);
                }
                pillFgKey = fgKey;
            }
            DrawExpressiveUnderlay(g, pillRf, rad);
            g.DrawImageUnscaled(pillFgCache, 0, 0);
            return;
        }

        if (hotPrev || hotPlay || hotNext) pillFgKey = "";
        if (clipRect.Width >= Width - 2 && clipRect.Height >= Height - 2)
        {
            if (backdropCache == null || backdropCache.Width != Width || backdropCache.Height != Height)
            {
                if (backdropCache != null) backdropCache.Dispose();
                backdropCache = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppPArgb);
            }
            using (Graphics cg = Graphics.FromImage(backdropCache))
            {
                cg.SmoothingMode = SmoothingMode.AntiAlias;
                cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                cg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                DrawExpressiveBackdrop(cg, pillRf, rad, pillBg);
            }
            backdropBg = pillBg;
            backdropDirty = false;
            g.DrawImageUnscaled(backdropCache, 0, 0);
        }
        else
        {
            DrawExpressiveBackdrop(g, pillRf, rad, pillBg);
        }

        DrawExpressiveArtworkAndSpinner(g, cur, barBmp, barArtAmt, artR, art, angle, loadingNow);
        DrawExpressiveTextAndControls(g, cur, playing, onPill, subCol, artR, prevR, playR, nextR, hotPrev, hotPlay, hotNext, loadingNow);
    }
}
