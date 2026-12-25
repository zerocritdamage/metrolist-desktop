using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

enum ThemePaletteStyle
{
    TonalSpot = 0,
    Vibrant = 1,
    Expressive = 2,
    Rainbow = 3,
    FruitSalad = 4,
    Monochrome = 5,
    Neutral = 6,
    Content = 7
}

struct ThemeColorSet
{
    public Color Bg;
    public Color Surface;
    public Color SurfaceHigh;
    public Color SurfaceTop;
    public Color SurfaceContainerLowest;
    public Color SurfaceContainerLow;
    public Color SurfaceContainer;
    public Color SurfaceContainerHigh;
    public Color SurfaceContainerHighest;
    public Color Container;
    public Color OnContainer;
    public Color PrimaryContainer;
    public Color OnPrimaryContainer;
    public Color SecondaryContainer;
    public Color OnSecondaryContainer;
    public Color TertiaryContainer;
    public Color OnTertiaryContainer;
    public Color Accent;
    public Color OnAccent;
    public Color Secondary;
    public Color Tertiary;
    public Color Text;
    public Color Muted;
    public Color Border;
    public Color OutlineVariant;
    public Color Error;
    public Color ErrorContainer;
    public Color OnErrorContainer;
    public Color PlayerBg;
    public Color PlayerSurface;
    public Color PlayerSurfaceHigh;
    public Color IslandBg;
}

// ===============================================================
//  Material 3 Color Utilities (HCT + CAM16 + Celebi Quantizer + Score)
//  Mirrors CommonTheme.kt, ThemePaletteStyle, and ColorSchemeLegibility.kt
// ===============================================================
static class MaterialColor
{
    public static readonly Color DefaultThemeSeed = Color.FromArgb(0x67, 0x50, 0xA4);
    public static readonly Color ArtworkFallbackSeedColor = Color.FromArgb(0x42, 0x85, 0xF4);

    static readonly double[] WhitePointD65 = new double[] { 95.047, 100.0, 108.883 };

    // Precomputed ViewingConditions.DEFAULT (backgroundLstar = 50, adaptingLuminance ~ 11.7257, surround = 2.0)
    static readonly double VcN;
    static readonly double VcAw;
    static readonly double VcNbb;
    static readonly double VcNcb;
    static readonly double VcC;
    static readonly double VcNc;
    static readonly double[] VcRgbD;
    static readonly double VcFl;
    static readonly double VcFlRoot;
    static readonly double VcZ;

    static MaterialColor()
    {
        double backgroundLstar = 50.0;
        double adaptingLum = (200.0 / Math.PI) * YFromLstar(50.0) / 100.0;
        double surround = 2.0;

        double rW = 0.401288 * WhitePointD65[0] + 0.650173 * WhitePointD65[1] - 0.051461 * WhitePointD65[2];
        double gW = -0.250268 * WhitePointD65[0] + 1.204414 * WhitePointD65[1] + 0.045854 * WhitePointD65[2];
        double bW = -0.002079 * WhitePointD65[0] + 0.048952 * WhitePointD65[1] + 0.953127 * WhitePointD65[2];

        double f = 0.8 + surround / 10.0;
        VcC = LerpD(0.59, 0.69, (f - 0.9) * 10.0);
        VcNc = f;
        double d = f * (1.0 - (1.0 / 3.6) * Math.Exp((-adaptingLum - 42.0) / 92.0));
        d = Math.Max(0.0, Math.Min(1.0, d));

        VcRgbD = new double[]
        {
            d * (100.0 / rW) + 1.0 - d,
            d * (100.0 / gW) + 1.0 - d,
            d * (100.0 / bW) + 1.0 - d
        };

        double k = 1.0 / (5.0 * adaptingLum + 1.0);
        double k4 = k * k * k * k;
        double k4F = 1.0 - k4;
        VcFl = k4 * adaptingLum + 0.1 * k4F * k4F * Math.Pow(5.0 * adaptingLum, 1.0 / 3.0);
        VcFlRoot = Math.Pow(VcFl, 0.25);

        VcN = YFromLstar(backgroundLstar) / WhitePointD65[1];
        VcZ = 1.48 + Math.Sqrt(VcN);
        VcNbb = 0.725 / Math.Pow(VcN, 0.2);
        VcNcb = VcNbb;

        double[] rgbAFactors = new double[]
        {
            Math.Pow(VcFl * VcRgbD[0] * rW / 100.0, 0.42),
            Math.Pow(VcFl * VcRgbD[1] * gW / 100.0, 0.42),
            Math.Pow(VcFl * VcRgbD[2] * bW / 100.0, 0.42)
        };
        double[] rgbA = new double[]
        {
            (400.0 * rgbAFactors[0]) / (rgbAFactors[0] + 27.13),
            (400.0 * rgbAFactors[1]) / (rgbAFactors[1] + 27.13),
            (400.0 * rgbAFactors[2]) / (rgbAFactors[2] + 27.13)
        };
        VcAw = (2.0 * rgbA[0] + rgbA[1] + 0.05 * rgbA[2]) * VcNbb;
    }

    static double LerpD(double a, double b, double t)
    {
        return a + (b - a) * t;
    }

    static double SanitizeDegrees(double deg)
    {
        double r = deg % 360.0;
        return r < 0.0 ? r + 360.0 : r;
    }

    static double Linearized(int rgbChannel)
    {
        double n = rgbChannel / 255.0;
        if (n <= 0.040449936) return n / 12.92 * 100.0;
        return Math.Pow((n + 0.055) / 1.055, 2.4) * 100.0;
    }

    static int Delinearized(double lin)
    {
        double n = lin / 100.0;
        double d = n <= 0.0031308 ? n * 12.92 : 1.055 * Math.Pow(n, 1.0 / 2.4) - 0.055;
        int v = (int)Math.Round(d * 255.0);
        if (v < 0) return 0;
        if (v > 255) return 255;
        return v;
    }

    public static double LstarFromY(double y)
    {
        double yNorm = y / 100.0;
        double e = 216.0 / 24389.0;
        double fy = yNorm <= e ? (24389.0 / 27.0 * yNorm + 16.0) / 116.0 : Math.Pow(yNorm, 1.0 / 3.0);
        return 116.0 * fy - 16.0;
    }

    public static double YFromLstar(double lstar)
    {
        double ft = (lstar + 16.0) / 116.0;
        double k = 24389.0 / 27.0;
        double fy = ft > 6.0 / 29.0 ? ft * ft * ft : (116.0 * ft - 16.0) / k;
        return fy * 100.0;
    }

    public static void RgbToHct(Color c, out double hue, out double chroma, out double tone)
    {
        double rL = Linearized(c.R);
        double gL = Linearized(c.G);
        double bL = Linearized(c.B);

        double x = 0.41233895 * rL + 0.35762064 * gL + 0.18051042 * bL;
        double y = 0.2126 * rL + 0.7152 * gL + 0.0722 * bL;
        double z = 0.01932141 * rL + 0.11916382 * gL + 0.95034478 * bL;
        tone = LstarFromY(y);

        double rT = 0.401288 * x + 0.650173 * y - 0.051461 * z;
        double gT = -0.250268 * x + 1.204414 * y + 0.045854 * z;
        double bT = -0.002079 * x + 0.048952 * y + 0.953127 * z;

        double rD = VcRgbD[0] * rT;
        double gD = VcRgbD[1] * gT;
        double bD = VcRgbD[2] * bT;

        double rAF = Math.Pow(VcFl * Math.Abs(rD) / 100.0, 0.42);
        double gAF = Math.Pow(VcFl * Math.Abs(gD) / 100.0, 0.42);
        double bAF = Math.Pow(VcFl * Math.Abs(bD) / 100.0, 0.42);

        double rA = Math.Sign(rD) * 400.0 * rAF / (rAF + 27.13);
        double gA = Math.Sign(gD) * 400.0 * gAF / (gAF + 27.13);
        double bA = Math.Sign(bD) * 400.0 * bAF / (bAF + 27.13);

        double a = (11.0 * rA + -12.0 * gA + bA) / 11.0;
        double b = (rA + gA - 2.0 * bA) / 9.0;
        double u = (20.0 * rA + 20.0 * gA + 21.0 * bA) / 20.0;
        double p2 = (40.0 * rA + 20.0 * gA + bA) / 20.0;

        double atan2 = Math.Atan2(b, a);
        double atanDeg = atan2 * 180.0 / Math.PI;
        hue = SanitizeDegrees(atanDeg);

        double ac = p2 * VcNbb;
        double j = 100.0 * Math.Pow(Math.Max(0.0, ac / VcAw), VcC * VcZ);

        double huePrime = hue < 20.14 ? hue + 360.0 : hue;
        double eHue = 0.25 * (Math.Cos(huePrime * Math.PI / 180.0 + 2.0) + 3.8);
        double p1 = 50000.0 / 13.0 * eHue * VcNc * VcNcb;
        double t = p1 * Math.Sqrt(a * a + b * b) / (u + 0.305);
        double alpha = Math.Pow(Math.Max(0.0, t), 0.9) * Math.Pow(1.64 - Math.Pow(0.29, VcN), 0.73);
        chroma = alpha * Math.Sqrt(Math.Max(0.0, j / 100.0));
    }

    static bool Cam16JchToLinearRgb(double j, double c, double h, out double rL, out double gL, out double bL, out double yVal)
    {
        rL = gL = bL = yVal = 0.0;
        if (j <= 0.0) return true;
        if (j >= 100.0 && c <= 0.0001) { rL = gL = bL = yVal = 100.0; return true; }

        double alpha = c <= 0.0 ? 0.0 : c / Math.Sqrt(j / 100.0);
        double t = Math.Pow(alpha / Math.Pow(1.64 - Math.Pow(0.29, VcN), 0.73), 1.0 / 0.9);
        double hRad = h * Math.PI / 180.0;
        double eHue = 0.25 * (Math.Cos(hRad + 2.0) + 3.8);
        double ac = VcAw * Math.Pow(j / 100.0, 1.0 / VcC / VcZ);
        double p1 = eHue * (50000.0 / 13.0) * VcNc * VcNcb;
        double p2 = ac / VcNbb;
        double hSin = Math.Sin(hRad);
        double hCos = Math.Cos(hRad);
        double denom = 23.0 * p1 + 11.0 * t * hCos + 108.0 * t * hSin;
        if (Math.Abs(denom) < 1e-9) return false;
        double gamma = 23.0 * (p2 + 0.305) * t / denom;
        double a = gamma * hCos;
        double b = gamma * hSin;
        double rA = (460.0 * p2 + 451.0 * a + 288.0 * b) / 1403.0;
        double gA = (460.0 * p2 - 891.0 * a - 261.0 * b) / 1403.0;
        double bA = (460.0 * p2 - 220.0 * a - 6300.0 * b) / 1403.0;

        if (Math.Abs(rA) >= 399.9 || Math.Abs(gA) >= 399.9 || Math.Abs(bA) >= 399.9) return false;

        double rCBase = Math.Max(0.0, (27.13 * Math.Abs(rA)) / (400.0 - Math.Abs(rA)));
        double gCBase = Math.Max(0.0, (27.13 * Math.Abs(gA)) / (400.0 - Math.Abs(gA)));
        double bCBase = Math.Max(0.0, (27.13 * Math.Abs(bA)) / (400.0 - Math.Abs(bA)));

        double rC = Math.Sign(rA) * (100.0 / VcFl) * Math.Pow(rCBase, 1.0 / 0.42);
        double gC = Math.Sign(gA) * (100.0 / VcFl) * Math.Pow(gCBase, 1.0 / 0.42);
        double bC = Math.Sign(bA) * (100.0 / VcFl) * Math.Pow(bCBase, 1.0 / 0.42);

        double rF = rC / VcRgbD[0];
        double gF = gC / VcRgbD[1];
        double bF = bC / VcRgbD[2];

        double x = 1.86206786 * rF - 1.01125463 * gF + 0.14918677 * bF;
        double y = 0.38752654 * rF + 0.62144744 * gF - 0.00897398 * bF;
        double z = -0.01584150 * rF - 0.03412294 * gF + 1.04996444 * bF;

        rL = 3.2413774792388685 * x - 1.5376652402851851 * y - 0.49885366846268053 * z;
        gL = -0.9691452513005321 * x + 1.8758853451067872 * y + 0.04156585616912061 * z;
        bL = 0.05562093689691305 * x - 0.20395524564742123 * y + 1.0571799111220335 * z;
        yVal = y;
        return true;
    }

    static bool FindByChromaAndTone(double hue, double chroma, double targetY, out double rL, out double gL, out double bL)
    {
        rL = gL = bL = 0.0;
        double lo = 0.0, hi = 100.0;
        bool foundAny = false;
        double bestR = 0.0, bestG = 0.0, bestB = 0.0;
        double bestErr = double.MaxValue;

        for (int iter = 0; iter < 28; iter++)
        {
            double mid = (lo + hi) * 0.5;
            double tr, tg, tb, ty;
            if (!Cam16JchToLinearRgb(mid, chroma, hue, out tr, out tg, out tb, out ty))
            {
                lo = mid;
                continue;
            }
            double err = Math.Abs(ty - targetY);
            if (err < bestErr)
            {
                bestErr = err;
                bestR = tr; bestG = tg; bestB = tb;
                foundAny = true;
            }
            if (ty < targetY) lo = mid;
            else hi = mid;
        }

        if (!foundAny || bestErr > 0.35) return false;
        const double eps = -0.15;
        const double maxC = 100.15;
        if (bestR < eps || bestG < eps || bestB < eps || bestR > maxC || bestG > maxC || bestB > maxC)
            return false;

        rL = bestR; gL = bestG; bL = bestB;
        return true;
    }

    public static Color HctToRgb(double hue, double chroma, double tone)
    {
        if (tone <= 0.0001) return Color.Black;
        if (tone >= 99.9999) return Color.White;
        hue = SanitizeDegrees(hue);
        double targetY = YFromLstar(tone);

        if (chroma <= 0.4)
        {
            int g = Delinearized(targetY);
            return Color.FromArgb(g, g, g);
        }

        double bestR, bestG, bestB;
        if (FindByChromaAndTone(hue, chroma, targetY, out bestR, out bestG, out bestB))
            return Color.FromArgb(Delinearized(bestR), Delinearized(bestG), Delinearized(bestB));

        double lo = 0.0, hi = chroma;
        bestR = bestG = bestB = targetY;
        for (int iter = 0; iter < 18; iter++)
        {
            double mid = (lo + hi) * 0.5;
            double tr, tg, tb;
            if (FindByChromaAndTone(hue, mid, targetY, out tr, out tg, out tb))
            {
                bestR = tr; bestG = tg; bestB = tb;
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }
        return Color.FromArgb(Delinearized(bestR), Delinearized(bestG), Delinearized(bestB));
    }

    // ===============================================================
    //  Artwork Quantizer (5-bit RGB clustering) + Official MCU Score
    // ===============================================================
    struct ClusterItem
    {
        public Color Col;
        public int Count;
        public double Hue;
        public double Chroma;
    }

    public static Color ExtractSeedColor(Bitmap bmp, out bool hasColor)
    {
        hasColor = false;
        if (bmp == null || bmp.Width <= 0 || bmp.Height <= 0) return ArtworkFallbackSeedColor;

        try
        {
            int w = bmp.Width;
            int h = bmp.Height;
            const int side = 64;
            int[] counts = new int[32768];
            long[] sumR = new long[32768];
            long[] sumG = new long[32768];
            long[] sumB = new long[32768];
            int totalOpaque = 0;

            BitmapData bd = null;
            try
            {
                bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stride = bd.Stride;
                byte[] bytes = new byte[Math.Abs(stride) * h];
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, bytes, 0, bytes.Length);
                int absStride = Math.Abs(stride);

                for (int gy = 0; gy < side; gy++)
                {
                    int py = (gy * h) / side;
                    int rowOff = stride >= 0 ? py * absStride : (h - 1 - py) * absStride;
                    for (int gx = 0; gx < side; gx++)
                    {
                        int px = (gx * w) / side;
                        int off = rowOff + px * 4;
                        byte b = bytes[off];
                        byte g = bytes[off + 1];
                        byte r = bytes[off + 2];
                        byte a = bytes[off + 3];
                        if (a < 128) continue;

                        int key = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
                        counts[key]++;
                        sumR[key] += r;
                        sumG[key] += g;
                        sumB[key] += b;
                        totalOpaque++;
                    }
                }
            }
            finally
            {
                if (bd != null) bmp.UnlockBits(bd);
            }

            if (totalOpaque == 0) return ArtworkFallbackSeedColor;

            List<int> activeKeys = new List<int>(256);
            for (int k = 0; k < counts.Length; k++)
                if (counts[k] > 0) activeKeys.Add(k);

            activeKeys.Sort(delegate(int a, int b) { return counts[b].CompareTo(counts[a]); });
            if (activeKeys.Count > 128) activeKeys.RemoveRange(128, activeKeys.Count - 128);

            List<ClusterItem> clusters = new List<ClusterItem>(activeKeys.Count);
            double[] huePop = new double[360];
            double popSum = 0.0;

            for (int i = 0; i < activeKeys.Count; i++)
            {
                int k = activeKeys[i];
                int cnt = counts[k];
                Color mean = Color.FromArgb((int)(sumR[k] / cnt), (int)(sumG[k] / cnt), (int)(sumB[k] / cnt));
                double ch, cc, ct;
                RgbToHct(mean, out ch, out cc, out ct);
                int hIdx = ((int)Math.Round(ch)) % 360;
                if (hIdx < 0) hIdx += 360;
                huePop[hIdx] += cnt;
                popSum += cnt;
                clusters.Add(new ClusterItem { Col = mean, Count = cnt, Hue = ch, Chroma = cc });
            }

            if (popSum <= 0.0) return ArtworkFallbackSeedColor;

            double[] hueExcited = new double[360];
            for (int h0 = 0; h0 < 360; h0++)
            {
                double p = huePop[h0] / popSum;
                if (p <= 0.0) continue;
                for (int d = -14; d <= 15; d++)
                {
                    int idx = (h0 + d + 360) % 360;
                    hueExcited[idx] += p;
                }
            }

            double bestScore = double.NegativeInfinity;
            Color bestColor = ArtworkFallbackSeedColor;
            for (int i = 0; i < clusters.Count; i++)
            {
                ClusterItem cl = clusters[i];
                if (cl.Chroma < 5.0) continue;
                int hIdx = ((int)Math.Round(cl.Hue)) % 360;
                if (hIdx < 0) hIdx += 360;
                double excited = hueExcited[hIdx];
                if (excited <= 0.01) continue;

                double propScore = excited * 70.0;
                double chromaWeight = cl.Chroma < 48.0 ? 0.1 : 0.3;
                double chromaScore = (cl.Chroma - 48.0) * chromaWeight;
                double score = propScore + chromaScore;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestColor = cl.Col;
                    hasColor = true;
                }
            }

            return hasColor ? bestColor : ArtworkFallbackSeedColor;
        }
        catch
        {
            hasColor = false;
            return ArtworkFallbackSeedColor;
        }
    }

    // ===============================================================
    //  Material 3 Dynamic Color Scheme Generator (8 Palette Styles)
    // ===============================================================
    static readonly double[] VibrantHues = { 0, 41, 61, 101, 131, 181, 251, 301, 360 };
    static readonly double[] VibrantSecRotations = { 18, 15, 10, 12, 15, 18, 15, 12, 12 };
    static readonly double[] VibrantTertRotations = { 35, 30, 20, 25, 30, 35, 30, 25, 25 };

    static readonly double[] ExpressiveHues = { 0, 21, 51, 121, 151, 191, 271, 321, 360 };
    static readonly double[] ExpressiveSecRotations = { 45, 95, 45, 20, 45, 90, 45, 45, 45 };
    static readonly double[] ExpressiveTertRotations = { 120, 120, 20, 45, 20, 15, 20, 120, 120 };

    static double RotatedHue(double sourceHue, double[] hues, double[] rotations)
    {
        for (int i = 0; i < hues.Length - 1; i++)
        {
            if (sourceHue >= hues[i] && sourceHue < hues[i + 1])
                return SanitizeDegrees(sourceHue + rotations[i]);
        }
        return sourceHue;
    }

    static double RelativeLuminance(Color c)
    {
        double r = Linearized(c.R) / 100.0;
        double g = Linearized(c.G) / 100.0;
        double b = Linearized(c.B) / 100.0;
        return 0.2126 * r + 0.7152 * g + 0.0722 * b;
    }

    public static double ContrastRatio(Color a, Color b)
    {
        double la = RelativeLuminance(a);
        double lb = RelativeLuminance(b);
        double hi = Math.Max(la, lb);
        double lo = Math.Min(la, lb);
        return (hi + 0.05) / (lo + 0.05);
    }

    static bool IsLegible(ThemeColorSet s)
    {
        return ContrastRatio(s.Text, s.Bg) >= 4.5
            && ContrastRatio(s.Text, s.SurfaceHigh) >= 4.5
            && ContrastRatio(s.OnAccent, s.Accent) >= 4.0
            && ContrastRatio(s.OnContainer, s.Container) >= 4.0
            && ContrastRatio(s.Accent, s.Surface) >= 2.5;
    }

    static void ComputePaletteHuesAndChromas(Color seed, ThemePaletteStyle style,
        out double pH, out double pC,
        out double sH, out double sC,
        out double tH, out double tC,
        out double nH, out double nC,
        out double nvH, out double nvC)
    {
        double h, c, t;
        RgbToHct(seed, out h, out c, out t);

        pH = h; pC = 36.0;
        sH = h; sC = 16.0;
        tH = SanitizeDegrees(h + 60.0); tC = 24.0;
        nH = h; nC = 6.0;
        nvH = h; nvC = 8.0;

        switch (style)
        {
            case ThemePaletteStyle.Vibrant:
                pH = h; pC = 120.0;
                sH = RotatedHue(h, VibrantHues, VibrantSecRotations); sC = 24.0;
                tH = RotatedHue(h, VibrantHues, VibrantTertRotations); tC = 32.0;
                nH = h; nC = 10.0;
                nvH = h; nvC = 12.0;
                break;

            case ThemePaletteStyle.Expressive:
                pH = SanitizeDegrees(h + 240.0); pC = 40.0;
                sH = RotatedHue(h, ExpressiveHues, ExpressiveSecRotations); sC = 24.0;
                tH = RotatedHue(h, ExpressiveHues, ExpressiveTertRotations); tC = 32.0;
                nH = SanitizeDegrees(h + 15.0); nC = 8.0;
                nvH = SanitizeDegrees(h + 15.0); nvC = 12.0;
                break;

            case ThemePaletteStyle.Rainbow:
                pH = h; pC = 48.0;
                sH = h; sC = 16.0;
                tH = SanitizeDegrees(h + 60.0); tC = 24.0;
                nH = h; nC = 0.0;
                nvH = h; nvC = 0.0;
                break;

            case ThemePaletteStyle.FruitSalad:
                pH = SanitizeDegrees(h - 50.0); pC = 48.0;
                sH = SanitizeDegrees(h - 50.0); sC = 36.0;
                tH = h; tC = 36.0;
                nH = h; nC = 10.0;
                nvH = h; nvC = 16.0;
                break;

            case ThemePaletteStyle.Monochrome:
                pH = h; pC = 0.0;
                sH = h; sC = 0.0;
                tH = h; tC = 0.0;
                nH = h; nC = 0.0;
                nvH = h; nvC = 0.0;
                break;

            case ThemePaletteStyle.Neutral:
                pH = h; pC = 12.0;
                sH = h; sC = 8.0;
                tH = h; tC = 16.0;
                nH = h; nC = 2.0;
                nvH = h; nvC = 2.0;
                break;

            case ThemePaletteStyle.Content:
                pH = h; pC = Math.Max(12.0, c);
                sH = h; sC = Math.Max(Math.Max(c - 32.0, c * 0.5), 10.0);
                tH = SanitizeDegrees(h + 35.0); tC = Math.Max(16.0, c * 0.85);
                nH = h; nC = Math.Max(4.0, Math.Min(16.0, c / 7.5));
                nvH = h; nvC = Math.Max(8.0, Math.Min(20.0, c / 7.5 + 4.0));
                break;

            case ThemePaletteStyle.TonalSpot:
            default:
                pH = h; pC = 36.0;
                sH = h; sC = 16.0;
                tH = SanitizeDegrees(h + 60.0); tC = 24.0;
                nH = h; nC = 6.0;
                nvH = h; nvC = 8.0;
                break;
        }
    }

    static ThemeColorSet BuildDarkSchemeCore(Color seed, ThemePaletteStyle style)
    {
        double pH, pC, sH, sC, tH, tC, nH, nC, nvH, nvC;
        ComputePaletteHuesAndChromas(seed, style, out pH, out pC, out sH, out sC, out tH, out tC, out nH, out nC, out nvH, out nvC);
        bool isMono = style == ThemePaletteStyle.Monochrome;

        ThemeColorSet res = new ThemeColorSet();
        res.Bg = HctToRgb(nH, nC, 6.0);
        res.SurfaceContainerLowest = HctToRgb(nH, nC, 4.0);
        res.SurfaceContainerLow = HctToRgb(nH, nC, 10.0);
        res.SurfaceContainer = HctToRgb(nH, nC, 12.0);
        res.SurfaceContainerHigh = HctToRgb(nH, nC, 17.0);
        res.SurfaceContainerHighest = HctToRgb(nH, nC, 22.0);

        res.Surface = res.SurfaceContainer;
        res.SurfaceHigh = res.SurfaceContainerHigh;
        res.SurfaceTop = res.SurfaceContainerHighest;

        res.SecondaryContainer = HctToRgb(sH, sC, 30.0);
        res.OnSecondaryContainer = HctToRgb(sH, sC, 90.0);
        res.Container = res.SecondaryContainer;
        res.OnContainer = res.OnSecondaryContainer;

        res.PrimaryContainer = HctToRgb(pH, pC, 30.0);
        res.OnPrimaryContainer = HctToRgb(pH, pC, 90.0);
        res.TertiaryContainer = HctToRgb(tH, tC, 30.0);
        res.OnTertiaryContainer = HctToRgb(tH, tC, 90.0);

        res.Accent = isMono ? HctToRgb(0.0, 0.0, 94.0) : HctToRgb(pH, pC, 80.0);
        res.OnAccent = isMono ? HctToRgb(0.0, 0.0, 10.0) : HctToRgb(pH, pC, 20.0);
        res.Secondary = HctToRgb(sH, sC, 80.0);
        res.Tertiary = HctToRgb(tH, tC, 80.0);
        res.Text = HctToRgb(nH, Math.Min(nC, 6.0), 93.0);
        res.Muted = HctToRgb(nvH, nvC, 73.0);
        res.Border = HctToRgb(nvH, nvC, 32.0);
        res.OutlineVariant = HctToRgb(nvH, nvC, 30.0);
        res.Error = Color.FromArgb(0xFF, 0xB4, 0xAB);
        res.ErrorContainer = Color.FromArgb(0x93, 0x00, 0x0A);
        res.OnErrorContainer = Color.FromArgb(0xFF, 0xDA, 0xD6);

        res.PlayerBg = HctToRgb(nH, Math.Min(18.0, nC * 1.25), 7.5);
        res.PlayerSurface = HctToRgb(nH, Math.Min(20.0, nC * 1.25), 13.5);
        res.PlayerSurfaceHigh = HctToRgb(nH, Math.Min(22.0, nC * 1.25), 19.5);
        res.IslandBg = HctToRgb(nH, Math.Min(18.0, nC * 1.15), 10.5);

        if (ContrastRatio(res.OnAccent, res.Accent) < 4.5)
            res.OnAccent = Theme.OnOf(res.Accent);

        return res;
    }

    static ThemeColorSet BuildLightSchemeCore(Color seed, ThemePaletteStyle style)
    {
        double pH, pC, sH, sC, tH, tC, nH, nC, nvH, nvC;
        ComputePaletteHuesAndChromas(seed, style, out pH, out pC, out sH, out sC, out tH, out tC, out nH, out nC, out nvH, out nvC);
        bool isMono = style == ThemePaletteStyle.Monochrome;

        double lnC = nC > 0.1 ? Math.Min(18.0, nC * 1.45 + 2.0) : 0.0;
        double lnvC = nvC > 0.1 ? Math.Min(22.0, nvC * 1.45 + 2.5) : 0.0;
        double lpContC = pC > 0.1 ? Math.Max(pC, 36.0) : 0.0;
        double lsContC = sC > 0.1 ? Math.Min(36.0, sC * 1.45 + 4.0) : 0.0;
        double ltContC = tC > 0.1 ? Math.Min(40.0, tC * 1.35 + 4.0) : 0.0;

        ThemeColorSet res = new ThemeColorSet();
        res.Bg = HctToRgb(nH, lnC, 94.5);
        res.SurfaceContainerLowest = HctToRgb(nH, lnC, 98.5);
        res.SurfaceContainerLow = HctToRgb(nH, lnC, 91.5);
        res.SurfaceContainer = HctToRgb(nH, lnC, 89.0);
        res.SurfaceContainerHigh = HctToRgb(nH, lnC, 86.0);
        res.SurfaceContainerHighest = HctToRgb(nH, lnC, 82.0);

        res.Surface = res.SurfaceContainer;
        res.SurfaceHigh = res.SurfaceContainerHigh;
        res.SurfaceTop = res.SurfaceContainerHighest;

        res.SecondaryContainer = HctToRgb(sH, lsContC, 84.0);
        res.OnSecondaryContainer = HctToRgb(sH, sC, 12.0);
        res.Container = res.SecondaryContainer;
        res.OnContainer = res.OnSecondaryContainer;

        res.PrimaryContainer = HctToRgb(pH, lpContC, 83.0);
        res.OnPrimaryContainer = HctToRgb(pH, pC, 12.0);
        res.TertiaryContainer = HctToRgb(tH, ltContC, 84.0);
        res.OnTertiaryContainer = HctToRgb(tH, tC, 12.0);

        res.Accent = isMono ? HctToRgb(0.0, 0.0, 12.0) : HctToRgb(pH, pC, 36.0);
        res.OnAccent = Color.White;
        res.Secondary = HctToRgb(sH, sC, 38.0);
        res.Tertiary = HctToRgb(tH, tC, 38.0);
        res.Text = HctToRgb(nH, Math.Min(lnC, 6.0), 10.0);
        res.Muted = HctToRgb(nvH, lnvC, 40.0);
        res.Border = HctToRgb(nvH, lnvC, 68.0);
        res.OutlineVariant = HctToRgb(nvH, lnvC, 72.0);
        res.Error = Color.FromArgb(0xBA, 0x1A, 0x1A);
        res.ErrorContainer = Color.FromArgb(0xFF, 0xDA, 0xD6);
        res.OnErrorContainer = Color.FromArgb(0x41, 0x00, 0x02);

        res.PlayerBg = HctToRgb(nH, Math.Min(20.0, lnC * 1.15), 93.0);
        res.PlayerSurface = HctToRgb(nH, Math.Min(22.0, lnC * 1.15), 87.5);
        res.PlayerSurfaceHigh = HctToRgb(nH, Math.Min(24.0, lnC * 1.15), 83.0);
        res.IslandBg = HctToRgb(nH, Math.Min(18.0, nC * 1.15), 11.0);

        if (ContrastRatio(res.OnAccent, res.Accent) < 4.5)
            res.OnAccent = Theme.OnOf(res.Accent);

        return res;
    }

    public static ThemeColorSet BuildDarkScheme(Color seed, ThemePaletteStyle style)
    {
        ThemeColorSet scheme = BuildDarkSchemeCore(seed, style);
        if (seed.ToArgb() == DefaultThemeSeed.ToArgb() || IsLegible(scheme))
            return scheme;
        return BuildDarkSchemeCore(DefaultThemeSeed, style);
    }

    public static ThemeColorSet BuildLightScheme(Color seed, ThemePaletteStyle style)
    {
        ThemeColorSet scheme = BuildLightSchemeCore(seed, style);
        if (seed.ToArgb() == DefaultThemeSeed.ToArgb() || IsLegible(scheme))
            return scheme;
        return BuildLightSchemeCore(DefaultThemeSeed, style);
    }

    public static ThemeColorSet BuildScheme(Color seed, ThemePaletteStyle style, bool lightMode)
    {
        return lightMode ? BuildLightScheme(seed, style) : BuildDarkScheme(seed, style);
    }

    static int StepChan(int a, int b, double t)
    {
        if (a == b || t <= 0.0) return a;
        if (t >= 1.0) return b;
        double d = (b - a) * t;
        int step = d > 0.0 ? Math.Max(1, (int)Math.Round(d)) : Math.Min(-1, (int)Math.Round(d));
        int v = a + step;
        if (b > a && v > b) return b;
        if (b < a && v < b) return b;
        return v;
    }

    static Color GlideColor(Color a, Color b, double t)
    {
        if (a.ToArgb() == b.ToArgb()) return b;
        return Color.FromArgb(StepChan(a.R, b.R, t), StepChan(a.G, b.G, t), StepChan(a.B, b.B, t));
    }

    public static ThemeColorSet Lerp(ThemeColorSet a, ThemeColorSet b, double t)
    {
        if (t <= 0.0) return a;
        if (t >= 1.0) return b;
        ThemeColorSet res = new ThemeColorSet();
        res.Bg = GlideColor(a.Bg, b.Bg, t);
        res.Surface = GlideColor(a.Surface, b.Surface, t);
        res.SurfaceHigh = GlideColor(a.SurfaceHigh, b.SurfaceHigh, t);
        res.SurfaceTop = GlideColor(a.SurfaceTop, b.SurfaceTop, t);
        res.SurfaceContainerLowest = GlideColor(a.SurfaceContainerLowest, b.SurfaceContainerLowest, t);
        res.SurfaceContainerLow = GlideColor(a.SurfaceContainerLow, b.SurfaceContainerLow, t);
        res.SurfaceContainer = GlideColor(a.SurfaceContainer, b.SurfaceContainer, t);
        res.SurfaceContainerHigh = GlideColor(a.SurfaceContainerHigh, b.SurfaceContainerHigh, t);
        res.SurfaceContainerHighest = GlideColor(a.SurfaceContainerHighest, b.SurfaceContainerHighest, t);
        res.Container = GlideColor(a.Container, b.Container, t);
        res.OnContainer = GlideColor(a.OnContainer, b.OnContainer, t);
        res.PrimaryContainer = GlideColor(a.PrimaryContainer, b.PrimaryContainer, t);
        res.OnPrimaryContainer = GlideColor(a.OnPrimaryContainer, b.OnPrimaryContainer, t);
        res.SecondaryContainer = GlideColor(a.SecondaryContainer, b.SecondaryContainer, t);
        res.OnSecondaryContainer = GlideColor(a.OnSecondaryContainer, b.OnSecondaryContainer, t);
        res.TertiaryContainer = GlideColor(a.TertiaryContainer, b.TertiaryContainer, t);
        res.OnTertiaryContainer = GlideColor(a.OnTertiaryContainer, b.OnTertiaryContainer, t);
        res.Accent = GlideColor(a.Accent, b.Accent, t);
        res.OnAccent = GlideColor(a.OnAccent, b.OnAccent, t);
        res.Secondary = GlideColor(a.Secondary, b.Secondary, t);
        res.Tertiary = GlideColor(a.Tertiary, b.Tertiary, t);
        res.Text = GlideColor(a.Text, b.Text, t);
        res.Muted = GlideColor(a.Muted, b.Muted, t);
        res.Border = GlideColor(a.Border, b.Border, t);
        res.OutlineVariant = GlideColor(a.OutlineVariant, b.OutlineVariant, t);
        res.Error = GlideColor(a.Error, b.Error, t);
        res.ErrorContainer = GlideColor(a.ErrorContainer, b.ErrorContainer, t);
        res.OnErrorContainer = GlideColor(a.OnErrorContainer, b.OnErrorContainer, t);
        res.PlayerBg = GlideColor(a.PlayerBg, b.PlayerBg, t);
        res.PlayerSurface = GlideColor(a.PlayerSurface, b.PlayerSurface, t);
        res.PlayerSurfaceHigh = GlideColor(a.PlayerSurfaceHigh, b.PlayerSurfaceHigh, t);
        res.IslandBg = GlideColor(a.IslandBg, b.IslandBg, t);
        return res;
    }

    public static int MaxDist(ThemeColorSet a, ThemeColorSet b)
    {
        int d = Util.ColorDist(a.Bg, b.Bg);
        d = Math.Max(d, Util.ColorDist(a.Surface, b.Surface));
        d = Math.Max(d, Util.ColorDist(a.SurfaceHigh, b.SurfaceHigh));
        d = Math.Max(d, Util.ColorDist(a.SurfaceTop, b.SurfaceTop));
        d = Math.Max(d, Util.ColorDist(a.SurfaceContainerLowest, b.SurfaceContainerLowest));
        d = Math.Max(d, Util.ColorDist(a.SurfaceContainerLow, b.SurfaceContainerLow));
        d = Math.Max(d, Util.ColorDist(a.SurfaceContainer, b.SurfaceContainer));
        d = Math.Max(d, Util.ColorDist(a.SurfaceContainerHigh, b.SurfaceContainerHigh));
        d = Math.Max(d, Util.ColorDist(a.SurfaceContainerHighest, b.SurfaceContainerHighest));
        d = Math.Max(d, Util.ColorDist(a.Container, b.Container));
        d = Math.Max(d, Util.ColorDist(a.OnContainer, b.OnContainer));
        d = Math.Max(d, Util.ColorDist(a.PrimaryContainer, b.PrimaryContainer));
        d = Math.Max(d, Util.ColorDist(a.OnPrimaryContainer, b.OnPrimaryContainer));
        d = Math.Max(d, Util.ColorDist(a.SecondaryContainer, b.SecondaryContainer));
        d = Math.Max(d, Util.ColorDist(a.OnSecondaryContainer, b.OnSecondaryContainer));
        d = Math.Max(d, Util.ColorDist(a.Accent, b.Accent));
        d = Math.Max(d, Util.ColorDist(a.OnAccent, b.OnAccent));
        d = Math.Max(d, Util.ColorDist(a.Secondary, b.Secondary));
        d = Math.Max(d, Util.ColorDist(a.Tertiary, b.Tertiary));
        d = Math.Max(d, Util.ColorDist(a.Text, b.Text));
        d = Math.Max(d, Util.ColorDist(a.Muted, b.Muted));
        d = Math.Max(d, Util.ColorDist(a.Border, b.Border));
        d = Math.Max(d, Util.ColorDist(a.PlayerBg, b.PlayerBg));
        d = Math.Max(d, Util.ColorDist(a.PlayerSurface, b.PlayerSurface));
        d = Math.Max(d, Util.ColorDist(a.PlayerSurfaceHigh, b.PlayerSurfaceHigh));
        d = Math.Max(d, Util.ColorDist(a.IslandBg, b.IslandBg));
        return d;
    }

    public static bool Equals(ThemeColorSet a, ThemeColorSet b)
    {
        return a.Bg.ToArgb() == b.Bg.ToArgb()
            && a.Surface.ToArgb() == b.Surface.ToArgb()
            && a.SurfaceHigh.ToArgb() == b.SurfaceHigh.ToArgb()
            && a.SurfaceTop.ToArgb() == b.SurfaceTop.ToArgb()
            && a.SurfaceContainerLowest.ToArgb() == b.SurfaceContainerLowest.ToArgb()
            && a.SurfaceContainerLow.ToArgb() == b.SurfaceContainerLow.ToArgb()
            && a.SurfaceContainer.ToArgb() == b.SurfaceContainer.ToArgb()
            && a.SurfaceContainerHigh.ToArgb() == b.SurfaceContainerHigh.ToArgb()
            && a.SurfaceContainerHighest.ToArgb() == b.SurfaceContainerHighest.ToArgb()
            && a.Container.ToArgb() == b.Container.ToArgb()
            && a.OnContainer.ToArgb() == b.OnContainer.ToArgb()
            && a.PrimaryContainer.ToArgb() == b.PrimaryContainer.ToArgb()
            && a.OnPrimaryContainer.ToArgb() == b.OnPrimaryContainer.ToArgb()
            && a.SecondaryContainer.ToArgb() == b.SecondaryContainer.ToArgb()
            && a.OnSecondaryContainer.ToArgb() == b.OnSecondaryContainer.ToArgb()
            && a.Accent.ToArgb() == b.Accent.ToArgb()
            && a.OnAccent.ToArgb() == b.OnAccent.ToArgb()
            && a.Secondary.ToArgb() == b.Secondary.ToArgb()
            && a.Tertiary.ToArgb() == b.Tertiary.ToArgb()
            && a.Text.ToArgb() == b.Text.ToArgb()
            && a.Muted.ToArgb() == b.Muted.ToArgb()
            && a.Border.ToArgb() == b.Border.ToArgb()
            && a.PlayerBg.ToArgb() == b.PlayerBg.ToArgb()
            && a.PlayerSurface.ToArgb() == b.PlayerSurface.ToArgb()
            && a.PlayerSurfaceHigh.ToArgb() == b.PlayerSurfaceHigh.ToArgb()
            && a.IslandBg.ToArgb() == b.IslandBg.ToArgb();
    }
}
