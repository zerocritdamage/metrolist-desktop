using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

struct M3NavDestination
{
    public IK Icon;
    public string Label;

    public M3NavDestination(IK icon, string label)
    {
        Icon = icon;
        Label = label;
    }
}

#if METROLIST_DEV
struct M3FloatingNavGeometry
{
    public RectangleF Capsule;
    public RectangleF HomeSeg;
    public RectangleF LibrarySeg;
    public RectangleF SearchFab;
}
#endif

static class M3NavigationBar
{
    public static Font ClassicLabelFont
    {
        get { return Theme.PxFont("Segoe UI Semibold", 8.5f, FontStyle.Regular); }
    }

    public static float ClassicIndicatorWidthPx()
    {
        return Dimensions.DpF(64f);
    }

    public static float ClassicIndicatorHeightPx()
    {
        return Dimensions.DpF(32f);
    }

    public static float IconSizePx()
    {
        return Dimensions.DpF(24f);
    }

#if METROLIST_DEV
    public static M3FloatingNavGeometry ComputeFloatingGeometry(RectangleF bounds, float pillAnim, int activeTab)
    {
        float h = Math.Min((float)Dimensions.FloatingBarHeight, Math.Max(Dimensions.DpF(40f), bounds.Height));
        float cy = bounds.Y + bounds.Height * 0.5f;
        int homeTw = TextRenderer.MeasureText("Home", Theme.BodyBold, new Size(200, 30), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
        int libTw = TextRenderer.MeasureText("Library", Theme.BodyBold, new Size(200, 30), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;

        float t = Math.Max(0f, Math.Min(1f, pillAnim));
        float homeExp = activeTab == 1 ? 0f : (1f - t);
        float libExp = activeTab == 1 ? 0f : t;

        float segBase = Dimensions.DpF(30f);
        float iconExpand = Dimensions.DpF(26f);
        float homeW = segBase + iconExpand * homeExp + homeTw;
        float libW = segBase + iconExpand * libExp + libTw;
        float padH = Dimensions.DpF(8f);
        float itemGap = Dimensions.DpF(4f);
        float capW = padH * 2f + homeW + itemGap + libW;
        float fabSz = h;
        float gap = Dimensions.DpF(12f);
        float totalW = capW + gap + fabSz;
        float startX = bounds.X + Math.Max(0f, (bounds.Width - totalW) * 0.5f);

        M3FloatingNavGeometry geo = new M3FloatingNavGeometry();
        geo.Capsule = new RectangleF(startX, cy - h * 0.5f, capW, h);
        float itemH = Math.Min((float)Dimensions.FloatingItemHeight, h - Dimensions.DpF(12f));
        float itemY = cy - itemH * 0.5f;
        geo.HomeSeg = new RectangleF(geo.Capsule.X + padH, itemY, homeW, itemH);
        geo.LibrarySeg = new RectangleF(geo.HomeSeg.Right + itemGap, itemY, libW, itemH);
        geo.SearchFab = new RectangleF(geo.Capsule.Right + gap, cy - fabSz * 0.5f, fabSz, fabSz);
        return geo;
    }
#endif

    public static int HitTestClassic(RectangleF bounds, int count, Point pt)
    {
        if (count <= 0 || bounds.Width <= 1f || !bounds.Contains(pt.X, pt.Y)) return -1;
        int idx = (int)((pt.X - bounds.X) * count / bounds.Width);
        return Math.Max(0, Math.Min(count - 1, idx));
    }

#if METROLIST_DEV
    public static int HitTestFloating(RectangleF bounds, float pillAnim, int activeTab, Point pt)
    {
        M3FloatingNavGeometry geo = ComputeFloatingGeometry(bounds, pillAnim, activeTab);
        if (geo.SearchFab.Contains(pt.X, pt.Y)) return 10;
        if (geo.HomeSeg.Contains(pt.X, pt.Y)) return 0;
        if (geo.LibrarySeg.Contains(pt.X, pt.Y)) return 1;
        if (geo.Capsule.Contains(pt.X, pt.Y))
            return pt.X < geo.HomeSeg.Right + 2f ? 0 : 1;
        return -1;
    }
#endif

#if METROLIST_DEV
    public static void DrawClassic(
        Graphics g, RectangleF bounds, M3NavDestination[] items,
        int activeIndex, int hoverIndex, int downIndex)
    {
        DrawClassic(g, bounds, items, activeIndex, hoverIndex, downIndex, 1f);
    }
#endif

    public static void DrawClassic(
        Graphics g, RectangleF bounds, M3NavDestination[] items,
        int activeIndex, int hoverIndex, int downIndex, float indicatorAnim)
    {
        if (g == null || items == null || items.Length == 0 || bounds.Width <= 4f || bounds.Height <= 4f) return;

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.None;
        using (SolidBrush bg = new SolidBrush(Theme.SurfaceContainer))
            g.FillRectangle(bg, Rectangle.Round(bounds));
        if (Theme.LightMode)
        {
            using (Pen sep = new Pen(Color.FromArgb(95, Theme.OutlineVariant), 1f))
                g.DrawLine(sep, bounds.X, bounds.Y + 0.5f, bounds.Right, bounds.Y + 0.5f);
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float colW = bounds.Width / items.Length;
        float pillW = ClassicIndicatorWidthPx();
        float pillH = Math.Min(ClassicIndicatorHeightPx(), Math.Max(Dimensions.DpF(24f), bounds.Height - Dimensions.DpF(26f)));
        float iconS = Math.Min(IconSizePx(), pillH - Dimensions.DpF(4f));
        float labelGap = Dimensions.DpF(4f);
        float labelH = Dimensions.DpF(15f);
        float groupH = pillH + labelGap + labelH;
        float pillY = bounds.Y + (bounds.Height - groupH) * 0.5f;
        float anim = Math.Max(0f, Math.Min(1f, indicatorAnim));

        for (int i = 0; i < items.Length; i++)
        {
            bool act = activeIndex == i;
            bool hov = hoverIndex == i;
            bool prs = downIndex == i;
            float cx = bounds.X + colW * i + colW * 0.5f;
            RectangleF pill = new RectangleF(cx - pillW * 0.5f, pillY, pillW, pillH);

            if (act)
            {
                float curPillW = pillW * (0.40f + 0.60f * anim);
                RectangleF animPill = new RectangleF(cx - curPillW * 0.5f, pillY, curPillW, pillH);
                Color basePCol = M3Buttons.ApplyStateLayer(Theme.SecondaryContainer, Theme.OnSecondaryContainer, hov ? 1f : 0f, prs ? 1f : 0f);
                Color pCol = Color.FromArgb(Math.Max(0, Math.Min(255, (int)Math.Round(basePCol.A * anim))), basePCol);
                using (SolidBrush pb = new SolidBrush(pCol))
                    Gfx.FillRoundF(g, animPill, pillH * 0.5f, pb);
            }
            else if (hov || prs)
            {
                Color hCol = M3Buttons.ApplyStateLayer(Color.Transparent, Theme.Text, hov ? 1f : 0f, prs ? 1f : 0f);
                if (hCol.A > 0)
                {
                    using (SolidBrush hb = new SolidBrush(hCol))
                        Gfx.FillRoundF(g, pill, pillH * 0.5f, hb);
                }
            }

            Color ic = act ? Util.Lerp(Theme.Muted, Theme.OnSecondaryContainer, anim) : Theme.Muted;
            Ico.Draw(g, items[i].Icon, new RectangleF(cx - iconS * 0.5f, pill.Y + (pillH - iconS) * 0.5f, iconS, iconS), ic, act);

            Color lc = act ? Util.Lerp(Theme.Muted, Theme.Text, anim) : Theme.Muted;
            Txt.Draw(g, items[i].Label ?? "", ClassicLabelFont, lc,
                new RectangleF(bounds.X + colW * i, pill.Bottom + labelGap, colW, labelH), 1);
        }

        g.Restore(st);
    }

#if METROLIST_DEV
    public static void DrawFloating(
        Graphics g, RectangleF bounds, int activeTab, float pillAnim, int hoverIdx, int downIdx)
    {
        if (g == null || bounds.Width <= 40f || bounds.Height <= 20f) return;

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        M3FloatingNavGeometry geo = ComputeFloatingGeometry(bounds, pillAnim, activeTab);
        float capRad = geo.Capsule.Height * 0.5f;
        using (SolidBrush shb = new SolidBrush(Color.FromArgb(Theme.LightMode ? 28 : 54, 0, 0, 0)))
        {
            Gfx.FillRoundF(g, new RectangleF(geo.Capsule.X, geo.Capsule.Y + Dimensions.DpF(2f), geo.Capsule.Width, geo.Capsule.Height), capRad, shb);
            Gfx.FillRoundF(g, new RectangleF(geo.SearchFab.X, geo.SearchFab.Y + Dimensions.DpF(2f), geo.SearchFab.Width, geo.SearchFab.Height), geo.SearchFab.Width * 0.5f, shb);
        }
        using (SolidBrush cb = new SolidBrush(Theme.SurfaceContainer))
            Gfx.FillRoundF(g, geo.Capsule, capRad, cb);

        RectangleF[] segs = new RectangleF[] { geo.HomeSeg, geo.LibrarySeg };
        string[] capLabels = new string[] { "Home", "Library" };
        IK[] capIcons = new IK[] { IK.Home, IK.Library };
        int[] capDests = new int[] { 0, 2 };
        float t = Math.Max(0f, Math.Min(1f, pillAnim));
        float[] segExps = activeTab == 1 ? new float[] { 0f, 0f } : new float[] { 1f - t, t };
        float iconSize = Dimensions.DpF(23f);
        float insetX = Dimensions.DpF(15f);
        float gapBase = Dimensions.DpF(8f);

        for (int i = 0; i < 2; i++)
        {
            RectangleF seg = segs[i];
            float segExp = segExps[i];
            bool act = activeTab == capDests[i];
            bool hov = hoverIdx == i && !act;
            bool prs = downIdx == i;
            if (segExp > 0.02f)
            {
                int actA = Math.Max(0, Math.Min(255, (int)Math.Round(255f * segExp)));
                Color segFill = M3Buttons.ApplyStateLayer(
                    Color.FromArgb(actA, Theme.SecondaryContainer),
                    Theme.OnSecondaryContainer,
                    hov ? 1f : 0f,
                    prs ? 1f : 0f);
                using (SolidBrush ab = new SolidBrush(segFill))
                    Gfx.FillRoundF(g, seg, seg.Height * 0.5f, ab);
            }
            else if (hov || prs)
            {
                Color stateFill = M3Buttons.ApplyStateLayer(Color.Transparent, Theme.Text, hov ? 1f : 0f, prs ? 1f : 0f);
                if (stateFill.A > 0)
                {
                    using (SolidBrush hb = new SolidBrush(stateFill))
                        Gfx.FillRoundF(g, seg, seg.Height * 0.5f, hb);
                }
            }

            float cy = seg.Y + seg.Height * 0.5f;
            Color txtCol = Util.Lerp(Theme.Muted, Theme.OnSecondaryContainer, segExp);
            if (segExp > 0.08f)
            {
                float gapPx = gapBase * segExp;
                float sx = seg.X + insetX;
                int icoA = Math.Max(0, Math.Min(255, (int)Math.Round(255f * segExp)));
                Ico.Draw(g, capIcons[i], new RectangleF(sx, cy - iconSize * 0.5f, iconSize, iconSize),
                    Color.FromArgb(icoA, Theme.OnSecondaryContainer), true);
                float textX = sx + iconSize * segExp + gapPx;
                TextRenderer.DrawText(g, capLabels[i], Theme.BodyBold,
                    new Rectangle((int)textX, (int)seg.Y, (int)Math.Max(20f, seg.Right - textX - 6f), (int)seg.Height),
                    txtCol,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, capLabels[i], Theme.BodyBold,
                    new Rectangle((int)seg.X, (int)seg.Y, (int)seg.Width, (int)seg.Height),
                    txtCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        bool fabAct = activeTab == 1;
        bool fabHov = hoverIdx == 10;
        bool fabPrs = downIdx == 10;
        Color fabFill = fabAct ? Theme.SecondaryContainer : Theme.SurfaceContainer;
        Color fabFg = fabAct ? Theme.OnSecondaryContainer : Theme.Text;
        M3Buttons.DrawIconButton(
            g, geo.SearchFab, IK.Search, fabAct,
            fabFill, fabFg, Color.Transparent, -1f,
            fabHov ? 1f : 0f, fabPrs ? 1f : 0f, true, IconSizePx());

        g.Restore(st);
    }
#endif
}
