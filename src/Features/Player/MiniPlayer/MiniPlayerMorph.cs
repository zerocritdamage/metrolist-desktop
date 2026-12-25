using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

// Morph snapshot rendering & geometry helpers for MiniPlayerControl <-> PlayerView sheet transitions
partial class MiniPlayerControl
{
    static void GetExpressiveMiniGeometry(int w, int h,
        out RectangleF artR, out RectangleF prevR, out RectangleF playR, out RectangleF nextR)
    {
        float cy = h * 0.5f;
        float artS = Dimensions.DpF(44f);
        float btnS = Dimensions.DpF(36f);
        float step = Dimensions.DpF(44f);
        float pillH = h - 2.25f;
        float artPad = (pillH - artS) * 0.5f;
        artR = new RectangleF(0.75f + artPad, 0.75f + artPad, artS, artS);
        float rx = w - Dimensions.DpF(12f);
        nextR = new RectangleF(rx - btnS, cy - btnS * 0.5f, btnS, btnS); rx -= step;
        playR = new RectangleF(rx - btnS, cy - btnS * 0.5f, btnS, btnS); rx -= step;
        prevR = (w >= Dimensions.Dp(290)) ? new RectangleF(rx - btnS, cy - btnS * 0.5f, btnS, btnS) : RectangleF.Empty;
    }

    public Color GetMorphPillColor()
    {
        return CurrentTrack() != null ? Theme.PrimaryContainer : Theme.SurfaceContainer;
    }

    public float GetMorphPillRadius(int h)
    {
        return Math.Max(1f, (h - 2.25f) * 0.5f);
    }

    public void PaintUnderlayOnly(Graphics g)
    {
        if (!PaintActiveUnderlaySlice(g))
            g.Clear(Theme.Bg);
    }

    public Bitmap RenderMorphContentSnapshot(int w, int h)
    {
        if (w < 8 || h < 8) return null;
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            Track cur = CurrentTrack();
            Bitmap barBmp = ArtworkBitmap();
            float barArtAmt = ArtAlpha();
            bool playing = IsPlayingNow();
            bool loadingNow = cur != null && IsLoadingTrack();
            Color onPill = cur != null ? Theme.OnPrimaryContainer : Theme.Text;
            Color subCol = SongRowComponent.ActiveSubtitleColor(onPill);
            RectangleF artR, prevR, playR, nextR;
            GetExpressiveMiniGeometry(w, h, out artR, out prevR, out playR, out nextR);
            Bitmap art = cur != null ? (ArtLoader.GetThumb(cur.Src) ?? ArtLoader.Placeholder(cur.Title + cur.Artist)) : ArtLoader.Placeholder("none");
            float angle = Theme.UiEnhancements ? CookieAngle() : 0f;
            DrawExpressiveArtworkAndSpinner(g, cur, barBmp, barArtAmt, artR, art, angle, loadingNow);
            DrawExpressiveTextAndControls(g, cur, playing, onPill, subCol, artR, prevR, playR, nextR, false, false, false, loadingNow);
        }
        return bmp;
    }
}
