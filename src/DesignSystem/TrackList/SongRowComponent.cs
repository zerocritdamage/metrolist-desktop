using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Shared reusable song-row geometry and painting primitives across TrackList, Home QuickPicks, Search, and QueueScreen.
static class SongRowComponent
{
    public static int RowHeight { get { return Dimensions.Dp(60f); } }
    public static int QuickPickRowHeight { get { return RowHeight; } }
    public static int ArtSize { get { return Dimensions.Dp(44f); } }
    public static int ArtCornerRadius { get { return Dimensions.Dp(6f); } }
    public static int ArtToTextGap { get { return Dimensions.Dp(10f); } }
    public static float HoverCornerRadius { get { return Dimensions.DpF(12f); } }
    public static float BadgeIconSize { get { return Dimensions.DpF(12f); } }
    public static int BadgeStep { get { return Dimensions.Dp(16f); } }
    public static int MoreButtonSize() { return Dimensions.Dp(32f); }
    public static int ArtPaddingX(bool compact) { return Dimensions.Dp(6f); }
    public static int MorePaddingX(bool compact) { return Dimensions.Dp(8f); }

    public static int RowMarginX(bool grouped)
    {
        return grouped
            ? Dimensions.GridScreenPadding
            : Math.Max(Dimensions.Dp(4f), Dimensions.GridScreenPadding - ArtPaddingX(false));
    }

    public static RectangleF ComputeRowBounds(int rowMarginX, int y, int width, int barW, int rowH)
    {
        return new RectangleF(rowMarginX, y + 1.5f, Math.Max(40, width - rowMarginX * 2 - barW), rowH - 3f);
    }

    public static Color ActiveSubtitleColor(Color onPill)
    {
        return Color.FromArgb(178, onPill);
    }

    public static void DrawRowBackground(Graphics g, RectangleF rowRf, bool isCur, bool isSelected, float hoverAmt)
    {
        M3ListItems.DrawStateBackground(g, rowRf, isCur, isSelected, hoverAmt, 0f, HoverCornerRadius);
    }

    public static void DrawCardOrRowBackground(
        Graphics g, RectangleF rowRf, int grpStyle, bool prevNeighbor, bool nextNeighbor,
        bool isCur, bool isSelected, float hoverAmt, out float topRad, out float botRad)
    {
        float outerRad = Dimensions.DpF(grpStyle == 2 ? 20f : 16f);
        float innerRad = Dimensions.DpF(grpStyle == 2 ? 5f : 4f);
        if (grpStyle <= 0)
        {
            DrawRowBackground(g, rowRf, isCur, isSelected, hoverAmt);
            topRad = botRad = isCur ? (rowRf.Height * 0.5f) : HoverCornerRadius;
            return;
        }
        if (isCur)
        {
            using (SolidBrush b = new SolidBrush(Theme.PrimaryContainer))
                Gfx.FillRoundF(g, rowRf, rowRf.Height * 0.5f, b);
            topRad = botRad = rowRf.Height * 0.5f;
            return;
        }
        topRad = !prevNeighbor ? outerRad : innerRad;
        botRad = !nextNeighbor ? outerRad : innerRad;
        if (isSelected)
        {
            M3Cards.DrawSegmentedItem(g, rowRf, !prevNeighbor, !nextNeighbor, outerRad, innerRad, Theme.PrimaryContainer, 0f);
        }
        else if (grpStyle == 1)
        {
            Color rowFill = hoverAmt > 0.01f ? Util.Lerp(Theme.SurfaceContainer, Theme.SurfaceContainerHighest, hoverAmt) : Theme.SurfaceContainer;
            M3Cards.DrawSegmentedItem(g, rowRf, !prevNeighbor, !nextNeighbor, outerRad, innerRad, rowFill, 0f);
        }
        else
        {
            Color rowFill = hoverAmt > 0.01f ? Util.Lerp(Theme.CardFill(false), Theme.CardFill(true), hoverAmt) : Theme.CardFill(false);
            M3Cards.DrawSegmentedItem(g, rowRf, !prevNeighbor, !nextNeighbor, outerRad, innerRad, rowFill, 0f);
        }
    }

    public static void ComputeTextLayout(RectangleF rowRf, int textX, int textRight, out RectangleF titleRect, out RectangleF subRect)
    {
        float titleH = Dimensions.DpF(18f);
        float subH = Dimensions.DpF(16f);
        float gap = Dimensions.DpF(1f);
        float totalH = titleH + gap + subH;
        float topY = rowRf.Y + (rowRf.Height - totalH) * 0.5f;
        float w = Math.Max(40f, textRight - textX);
        titleRect = new RectangleF(textX, topY, w, titleH);
        subRect = new RectangleF(textX, topY + titleH + gap, w, subH);
    }

    public static Rectangle ComputeMoreRect(RectangleF rowRf, bool compact)
    {
        int mSz = MoreButtonSize();
        int x = (int)Math.Round(rowRf.Right) - MorePaddingX(compact) - mSz;
        int y = (int)Math.Round(rowRf.Y + (rowRf.Height - mSz) * 0.5f);
        return new Rectangle(x, y, mSz, mSz);
    }

    public static RectangleF ComputeCookieRect(RectangleF rowRf, Rectangle fallbackArt, bool concentricWithPill)
    {
        float sz = (!fallbackArt.IsEmpty && fallbackArt.Width > 0 && fallbackArt.Height > 0)
            ? Math.Min(fallbackArt.Width, fallbackArt.Height)
            : Math.Min(Dimensions.DpF(44f), Math.Max(Dimensions.DpF(32f), rowRf.Height - Dimensions.DpF(14f)));
        float x = concentricWithPill
            ? (rowRf.X + (rowRf.Height - sz) * 0.5f)
            : (!fallbackArt.IsEmpty ? (fallbackArt.X + (fallbackArt.Width - sz) * 0.5f) : (rowRf.X + (rowRf.Height - sz) * 0.5f));
        float y = rowRf.Y + (rowRf.Height - sz) * 0.5f;
        return new RectangleF(x, y, sz, sz);
    }

    public static void DrawMoreButton(Graphics g, Rectangle moreRect, bool isCur, bool hotMore, Color activeIconCol, Color idleIconCol)
    {
        if (moreRect.IsEmpty) return;
        float mIco = Math.Min(Dimensions.DpF(20f), moreRect.Width * 0.72f);
        Color fg;
        if (isCur)
            fg = hotMore ? Color.FromArgb(255, activeIconCol) : Color.FromArgb(145, activeIconCol);
        else
            fg = hotMore ? Theme.Text : Color.FromArgb(135, idleIconCol);
        Ico.Draw(g, IK.More, new RectangleF(moreRect.X + (moreRect.Width - mIco) * 0.5f, moreRect.Y + (moreRect.Height - mIco) * 0.5f, mIco, mIco), fg);
    }

    public static RectangleF DrawThumbnail(
        Graphics g,
        RectangleF rowRf,
        Rectangle artRect,
        Bitmap bmp,
        string fallbackSeed,
        bool isCur,
        bool playing,
        float cookieAngle,
        bool concentricCookie,
        bool allowScalloped,
        int cornerRad,
        bool loading,
        Action<RectangleF> drawSpinner,
        Action<Rectangle> drawEq)
    {
        Bitmap showBmp = bmp ?? ArtLoader.Placeholder(fallbackSeed);
        if (isCur && allowScalloped && Theme.UiEnhancements)
        {
            RectangleF cookieRf = ComputeCookieRect(rowRf, artRect, concentricCookie);
            using (GraphicsPath poly = Gfx.BuildScallopedPolygon(cookieRf, 9, 0.075f, cookieAngle))
                Gfx.DrawPolygonImage(g, showBmp, poly, cookieRf, 1f);
            if (loading && drawSpinner != null)
                drawSpinner(new RectangleF(cookieRf.X + cookieRf.Width * 0.25f, cookieRf.Y + cookieRf.Height * 0.25f, cookieRf.Width * 0.5f, cookieRf.Height * 0.5f));
            return cookieRf;
        }

        Gfx.DrawRoundImage(g, showBmp, artRect, cornerRad);
        if (isCur)
        {
            using (SolidBrush ob = new SolidBrush(Color.FromArgb(145, 0, 0, 0)))
                Gfx.FillRoundF(g, new RectangleF(artRect.X - 0.35f, artRect.Y - 0.35f, artRect.Width + 0.7f, artRect.Height + 0.7f), cornerRad + 0.2f, ob);
            if (loading && drawSpinner != null)
                drawSpinner(new RectangleF(artRect.X + artRect.Width * 0.22f, artRect.Y + artRect.Height * 0.22f, artRect.Width * 0.56f, artRect.Height * 0.56f));
            else if (playing && drawEq != null)
                drawEq(artRect);
            else
            {
                float pSz = Dimensions.DpF(18f);
                Ico.Draw(g, IK.Play, new RectangleF(artRect.X + (artRect.Width - pSz) * 0.5f, artRect.Y + (artRect.Height - pSz) * 0.5f, pSz, pSz), Color.White);
            }
        }
        return new RectangleF(artRect.X, artRect.Y, artRect.Width, artRect.Height);
    }

    public static void DrawDragGrip(Graphics g, float cx, float cy, Color col)
    {
        float dotD = Dimensions.DpF(2.5f);
        float colGap = Dimensions.DpF(5.2f);
        float rowGap = Dimensions.DpF(5.2f);
        using (SolidBrush db = new SolidBrush(col))
        {
            for (int c = 0; c < 2; c++)
            {
                float dx = cx + (c == 0 ? -colGap * 0.5f : colGap * 0.5f) - dotD * 0.5f;
                for (int rr = -1; rr <= 1; rr++)
                {
                    float dy = cy + rr * rowGap - dotD * 0.5f;
                    g.FillEllipse(db, dx, dy, dotD, dotD);
                }
            }
        }
    }
}
