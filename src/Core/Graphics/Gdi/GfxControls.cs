using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static partial class Gfx
{
    public static void DrawWipedSegment(Graphics g, string text, Font fnt, float x, float y, float width, float g0, float g1, Color litCol, Color dimCol, StringFormat sf)
    {
        if (x + width <= g0)
        {
            using (SolidBrush fb = new SolidBrush(litCol))
                g.DrawString(text, fnt, fb, new PointF(x, y), sf);
            return;
        }
        if (x >= g1)
        {
            using (SolidBrush db = new SolidBrush(dimCol))
                g.DrawString(text, fnt, db, new PointF(x, y), sf);
            return;
        }

        float x0 = x - 1f;
        float spanW = Math.Max(6f, width + 2f);
        float x1 = x0 + spanW;
        Func<float, Color> sampleColor = delegate(float sx)
        {
            if (sx <= g0) return litCol;
            if (sx >= g1) return dimCol;
            float frac = (sx - g0) / Math.Max(1f, g1 - g0);
            int a = (int)Math.Round(litCol.A + (dimCol.A - litCol.A) * frac);
            int r = (int)Math.Round(litCol.R + (dimCol.R - litCol.R) * frac);
            int gr = (int)Math.Round(litCol.G + (dimCol.G - litCol.G) * frac);
            int b = (int)Math.Round(litCol.B + (dimCol.B - litCol.B) * frac);
            return Color.FromArgb(
                Math.Max(0, Math.Min(255, a)),
                Math.Max(0, Math.Min(255, r)),
                Math.Max(0, Math.Min(255, gr)),
                Math.Max(0, Math.Min(255, b)));
        };

        List<float> posList = new List<float>(4);
        List<Color> colList = new List<Color>(4);
        posList.Add(0f);
        colList.Add(sampleColor(x0));
        float t0 = (g0 - x0) / spanW;
        if (t0 > 0.005f && t0 < 0.985f)
        {
            posList.Add(t0);
            colList.Add(litCol);
        }
        float t1 = (g1 - x0) / spanW;
        float minNext = posList[posList.Count - 1] + 0.005f;
        if (t1 > minNext && t1 < 0.992f)
        {
            posList.Add(t1);
            colList.Add(dimCol);
        }
        posList.Add(1f);
        colList.Add(sampleColor(x1));

        using (LinearGradientBrush wb = new LinearGradientBrush(
            new PointF(x0, y), new PointF(x1, y),
            colList[0], colList[colList.Count - 1]))
        {
            ColorBlend cb = new ColorBlend(posList.Count);
            cb.Positions = posList.ToArray();
            cb.Colors = colList.ToArray();
            wb.InterpolationColors = cb;
            wb.WrapMode = WrapMode.TileFlipXY;
            g.DrawString(text, fnt, wb, new PointF(x, y), sf);
        }
    }

    public static void DrawExpressiveSwitch(Graphics g, RectangleF rf, float knob, Color trackOn, Color trackOff, Color thumbOn, Color thumbOff, Color iconOn, Color iconOff, Color borderOff)
    {
        if (rf.Width < 16f || rf.Height < 10f) return;
        float k = Math.Max(0f, Math.Min(1f, knob));
        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        Color trk = Util.Lerp(trackOff, trackOn, k);
        float rad = rf.Height * 0.5f;
        using (GraphicsPath tp = RoundF(rf, rad))
        using (SolidBrush tb = new SolidBrush(trk))
            g.FillPath(tb, tp);

        if (k < 0.99f)
        {
            using (GraphicsPath tp = RoundF(rf, rad))
            using (Pen bp = new Pen(Color.FromArgb(Math.Max(0, Math.Min(255, (int)((1f - k) * borderOff.A))), borderOff), 1.5f))
                g.DrawPath(bp, tp);
        }

        float offSz = rf.Height * 0.56f;
        float onSz = rf.Height * 0.75f;
        float thumbD = offSz + (onSz - offSz) * k;
        float offX = rf.X + (rf.Height - offSz) * 0.5f;
        float onX = rf.Right - (rf.Height - onSz) * 0.5f - onSz;
        float tx = offX + (onX - offX) * k;
        float ty = rf.Y + (rf.Height - thumbD) * 0.5f;

        Color thCol = Util.Lerp(thumbOff, thumbOn, k);
        using (SolidBrush thB = new SolidBrush(thCol))
            g.FillEllipse(thB, tx, ty, thumbD, thumbD);

        float icoPad = thumbD * 0.22f;
        RectangleF icoR = new RectangleF(tx + icoPad, ty + icoPad, Math.Max(4f, thumbD - icoPad * 2f), Math.Max(4f, thumbD - icoPad * 2f));
        if (k >= 0.5f)
            Ico.Draw(g, IK.Check, icoR, Color.FromArgb((int)Math.Round(((k - 0.5f) * 2f) * 255f), iconOn));
        else
            Ico.Draw(g, IK.Close, icoR, Color.FromArgb((int)Math.Round(((0.5f - k) * 2f) * 255f), iconOff));

        g.Restore(st);
    }

    public static void DrawExpressiveSwitch(Graphics g, RectangleF rf, bool on, bool hover)
    {
        Color offTrack = hover ? Theme.SurfaceContainerHighest : Theme.SurfaceContainerHigh;
        DrawExpressiveSwitch(g, rf, on ? 1f : 0f,
            Theme.Accent, offTrack, Theme.OnAccent, Theme.Muted, Theme.Accent, Theme.SurfaceContainerHigh, Theme.OutlineVariant);
    }

    public static void DrawExpressiveSwitch(Graphics g, Rectangle r, bool on, bool hover)
    {
        DrawExpressiveSwitch(g, new RectangleF(r.X, r.Y, r.Width, r.Height), on, hover);
    }

    public static void DrawExpressiveSwitch(Graphics g, Rectangle r, bool on, Color accent, Color onAccent)
    {
        DrawExpressiveSwitch(g, new RectangleF(r.X, r.Y, r.Width, r.Height), on ? 1f : 0f,
            accent, Theme.SurfaceContainerHighest, onAccent, Theme.Muted, accent, Theme.SurfaceContainerHighest, Theme.OutlineVariant);
    }

    public static void DrawNowPlayingBars(Graphics g, RectangleF rf, Color col, bool playing, double phaseSec)
    {
        if (rf.Width < 6f || rf.Height < 6f) return;
        if (!playing)
        {
            float pad = rf.Width * 0.14f;
            Ico.Draw(g, IK.Pause, new RectangleF(rf.X + pad, rf.Y + pad, rf.Width - pad * 2f, rf.Height - pad * 2f), col);
            return;
        }
        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float barW = Math.Max(2f, rf.Width * 0.20f);
        float gap = Math.Max(1f, (rf.Width - barW * 3f) / 4f);
        double[] durations = { 0.40, 0.50, 0.35 };
        float[] starts = { 0.45f, 1.00f, 0.70f };
        float[] ends = { 1.00f, 0.30f, 1.00f };
        using (SolidBrush sb = new SolidBrush(col))
        {
            for (int i = 0; i < 3; i++)
            {
                double cycle = (phaseSec / durations[i]) % 2.0;
                if (cycle < 0.0) cycle += 2.0;
                float t = (float)(cycle <= 1.0 ? cycle : (2.0 - cycle));
                float eased = (i < 2) ? (t * t * (3f - 2f * t)) : t;
                float hFrac = starts[i] + (ends[i] - starts[i]) * eased;
                float bh = Math.Max(barW, rf.Height * hFrac);
                float bx = rf.X + gap * (i + 1) + i * barW;
                float by = rf.Bottom - bh;
                FillRoundF(g, new RectangleF(bx, by, barW, bh), barW * 0.5f, sb);
            }
        }
        g.Restore(st);
    }

    public static void DrawExplicitBadge(Graphics g, float x, float y, float size, Color bgCol, Color fgCol)
    {
        if (size < 6f) return;
        RectangleF rf = new RectangleF(x, y, size, size);
        using (SolidBrush bg = new SolidBrush(bgCol))
            FillRoundF(g, rf, Math.Max(2f, size * 0.22f), bg);
        int key = (int)Math.Round(Math.Max(5.5f, size * 0.58f) * 4f);
        Font f = Theme.PxFont("Segoe UI", key / 4f, FontStyle.Bold);
        Txt.Draw(g, "E", f, fgCol, rf, 1);
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

    static volatile bool bootPipelinesWarmed = false;
    public static bool IsBootPipelinesWarmed { get { return bootPipelinesWarmed; } }

    // GDI+-free prewarm safe to run concurrently while the startup splash animates.
    public static void WarmUpBootNonGdi()
    {
        try
        {
            MaterialColor.BuildScheme(Theme.DefaultAccent, (ThemePaletteStyle)Theme.PaletteStyle, Theme.LightMode);
            string _locWarm = Romanizer.Local("あ");
            bool _mAvailWarm = MandarinRomanizer.Available;
            string _cleanWarm = LyricsService.CleanSearchTitle("Test (Official Video)", "Artist");
            if (_locWarm != null && _mAvailWarm && _cleanWarm != null) { }
        }
        catch { }
    }

    // Pre-compiles/JITs hot graphics paths and bakes core UI icon sprites off the UI thread.
    public static void WarmUpBootPipelines()
    {
        try
        {
            WarmUpBootNonGdi();
            object fKeep;
            fKeep = Theme.Body;
            fKeep = Theme.BodyMed;
            fKeep = Theme.BodyBold;
            fKeep = Theme.Small;
            fKeep = Theme.TitleLarge;
            fKeep = Theme.BigTitle;
            Font lyrMainWarm = Theme.PxFont("Segoe UI", 17f, FontStyle.Bold);
            Font lyrRomWarm = Theme.PxFont("Segoe UI", 11f, FontStyle.Regular);
            if (fKeep != null) { }

            using (Bitmap scratch = new Bitmap(64, 64, PixelFormat.Format32bppPArgb))
            {
                using (Graphics sg = Graphics.FromImage(scratch))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(200, 120, 160, 220)))
                {
                    sg.SmoothingMode = SmoothingMode.AntiAlias;
                    sg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    RectangleF rf = new RectangleF(4f, 4f, 44f, 44f);
                    using (GraphicsPath poly = BuildScallopedPolygon(rf, 9, 0.075f, 15f))
                        sg.FillPath(sb, poly);
                    using (GraphicsPath rp = RoundF(rf, 10f))
                        sg.FillPath(sb, rp);
                    FillRoundF(sg, rf, 12f, sb);
                    M3Cards.DrawSegmentedItem(sg, new RectangleF(4f, 4f, 56f, 24f), true, false, 12f, 4f, Theme.SurfaceContainer, 0f);
                    FillRoundCornersF(sg, rf, 14f, 14f, 4f, 4f, Theme.SurfaceContainer);
                    M3Buttons.DrawButton(sg, new RectangleF(4f, 4f, 56f, 24f), "OK", Theme.Small, null, false, M3ButtonStyle.Filled, 0f, 0f, true);
                    M3Buttons.DrawButton(sg, new RectangleF(4f, 32f, 56f, 24f), "OK", Theme.Small, null, false, M3ButtonStyle.Tonal, 0f, 0f, true);
                    DrawExpressiveSwitch(sg, new Rectangle(4, 32, 44, 26), true, false);
                    M3BottomSheets.DrawSheet(sg, new RectangleF(2f, 2f, 60f, 60f), true, true);
                    M3Sliders.DrawPlaybackSlider(sg, new RectangleF(4f, 20f, 56f, 16f), 0.5, 0.5, M3SliderStyle.Default, false, false, 0.0, Theme.Accent, Theme.SurfaceHigh);
                    M3Sliders.DrawPlaybackSlider(sg, new RectangleF(4f, 20f, 56f, 16f), 0.5, 0.5, M3SliderStyle.Wavy, true, false, 0.5, Theme.Accent, Theme.SurfaceHigh);
                    M3ProgressIndicators.DrawCircularWavy(sg, new RectangleF(16f, 16f, 32f, 32f), 0.5, 0.5, Theme.Accent, Theme.SurfaceHigh, 3f, 7);
                    M3ProgressIndicators.DrawLoadingIndicator(sg, 32f, 32f, 12f, 0.5, Theme.Accent);
                    // Pre-warm Windows CJK/Latin font-linking tables for lyrics without loading 60MB tokenizers.
                    sg.MeasureString("あ愛한A", lyrMainWarm, 60);
                    Txt.DrawExact(sg, "あ愛한A", lyrRomWarm, Theme.Text, new RectangleF(4f, 4f, 56f, 24f), 0);
                }
                using (Bitmap blurTmp = BlurBitmapFast(scratch, 32, 1)) { }
            }

            MaterialIcons.PrewarmCoreIcons(
                new int[] { Dimensions.Dp(20f), Dimensions.Dp(22f) },
                new Color[] { Theme.Text, Theme.Muted, Theme.OnPrimaryContainer });
            bootPipelinesWarmed = true;
        }
        catch { }
    }

    public static void DarkTitleBar(IntPtr handle)
    {
        DarkTitleBar(handle, !Theme.LightMode);
    }

    public static void DarkTitleBar(IntPtr handle, bool dark)
    {
        try
        {
            int v = dark ? 1 : 0;
            DwmSetWindowAttribute(handle, 20, ref v, 4);
            DwmSetWindowAttribute(handle, 19, ref v, 4);
        }
        catch { }
    }

    public static void SetWindowCloaked(IntPtr handle, bool cloaked)
    {
        if (handle == IntPtr.Zero) return;
        try
        {
            int v = cloaked ? 1 : 0;
            DwmSetWindowAttribute(handle, 13, ref v, 4); // DWMWA_CLOAK
        }
        catch { }
    }

    static readonly object chromeSync = new object();
    static readonly Dictionary<IntPtr, long> appliedChromeState = new Dictionary<IntPtr, long>();

    public static void ApplyWindowChrome(IntPtr handle, bool dark)
    {
        if (handle == IntPtr.Zero) return;
        Color borderCol = Theme.Border;
        Color bgCol = Theme.Bg;
        int borderColorRef = borderCol.R | (borderCol.G << 8) | (borderCol.B << 16);
        int bgColorRef = bgCol.R | (bgCol.G << 8) | (bgCol.B << 16);
        long state = ((long)borderColorRef << 25) | ((long)bgColorRef << 1) | (dark ? 1L : 0L);
        lock (chromeSync)
        {
            long prev;
            if (appliedChromeState.TryGetValue(handle, out prev) && prev == state)
                return;
            if (appliedChromeState.Count >= 64) appliedChromeState.Clear();
            appliedChromeState[handle] = state;
        }
        DarkTitleBar(handle, dark);
        try
        {
            int cornerPref = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(handle, 33, ref cornerPref, 4);
        }
        catch { }
        try
        {
            DwmSetWindowAttribute(handle, 34, ref borderColorRef, 4);
        }
        catch { }
        try
        {
            DwmSetWindowAttribute(handle, 35, ref bgColorRef, 4); // DWMWA_CAPTION_COLOR
        }
        catch { }
    }
}
