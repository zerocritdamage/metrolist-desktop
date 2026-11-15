using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// ===============================================================
//  Metrolist Material 3 Theme & 19 Preset Color Palettes (1:1 with Theme.kt & ThemeScreen.kt)
// ===============================================================
static class Theme
{
    public struct PalettePreset
    {
        public string Name;
        public Color Seed;
        public PalettePreset(string name, int r, int g, int b)
        {
            Name = name;
            Seed = Color.FromArgb(r, g, b);
        }
    }

    // All 19 official Metrolist color palettes from ThemeScreen.kt
    public static readonly PalettePreset[] Palettes = new PalettePreset[]
    {
        new PalettePreset("Default (Periwinkle)", 0xC5, 0xC6, 0xFF),
        new PalettePreset("Crimson",              0xED, 0x55, 0x64),
        new PalettePreset("Rose",                 0xEC, 0x40, 0x7A),
        new PalettePreset("Purple",               0xAB, 0x47, 0xBC),
        new PalettePreset("Deep Purple",          0x7E, 0x57, 0xC2),
        new PalettePreset("Indigo",               0x5C, 0x6B, 0xC0),
        new PalettePreset("Blue",                 0x42, 0xA5, 0xF5),
        new PalettePreset("Sky Blue",             0x29, 0xB6, 0xF6),
        new PalettePreset("Cyan",                 0x26, 0xC6, 0xDA),
        new PalettePreset("Teal",                 0x26, 0xA6, 0x9A),
        new PalettePreset("Green",                0x66, 0xBB, 0x6A),
        new PalettePreset("Light Green",          0x9C, 0xCC, 0x65),
        new PalettePreset("Lime",                 0xD4, 0xE1, 0x57),
        new PalettePreset("Yellow",               0xFF, 0xEE, 0x58),
        new PalettePreset("Amber",                0xFF, 0xCA, 0x28),
        new PalettePreset("Orange",               0xFF, 0xA7, 0x26),
        new PalettePreset("Deep Orange",          0xFF, 0x70, 0x43),
        new PalettePreset("Brown",                0x8D, 0x6E, 0x63),
        new PalettePreset("Blue Grey",            0x78, 0x90, 0x9C)
    };

    // Metrolist Material 3 Default Periwinkle Accent (#C5C6FF)
    public static Color DefaultAccent = Color.FromArgb(0xC5, 0xC6, 0xFF);
    public static int PaletteIndex = 0;
    public static bool DynamicTheme = true;
    public static bool PureBlack = true;
    public static bool LightMode = false;
    // 0 = Default (M3 Thick bar thumb), 1 = Squiggly, 2 = Wavy, 3 = Slim
    public static int SliderStyle = 0;
    // 0 = Blur, 1 = Gradient, 2 = Default, 3 = PureBlack
    public static int PlayerBgStyle = 3;

    public static Color Bg          = Color.FromArgb(0, 0, 0);
    public static Color Surface     = Color.FromArgb(18, 19, 25);
    public static Color SurfaceHigh = Color.FromArgb(27, 28, 38);
    public static Color SurfaceTop  = Color.FromArgb(42, 44, 58);
    public static Color Container   = Color.FromArgb(62, 66, 89);
    public static Color Text        = Color.FromArgb(255, 255, 255);
    public static Color Muted       = Color.FromArgb(156, 159, 174);
    public static Color Border      = Color.FromArgb(52, 54, 68);
    public static Color Accent      = DefaultAccent;
    public static Color OnAccent    = Color.FromArgb(24, 25, 38);

    public const int RSmall = 6, RCard = 12, RPill = 999;

    public static void ApplyPalette(int index, bool pureBlack, bool lightMode)
    {
        if (index < 0 || index >= Palettes.Length) index = 0;
        PaletteIndex = index;
        PureBlack = pureBlack;
        LightMode = lightMode;
        DefaultAccent = Palettes[index].Seed;
        Accent = DefaultAccent;
        OnAccent = OnOf(Accent);

        if (lightMode)
        {
            Bg          = Color.FromArgb(250, 248, 252);
            Surface     = Color.FromArgb(240, 237, 244);
            SurfaceHigh = Color.FromArgb(228, 224, 235);
            SurfaceTop  = Color.FromArgb(212, 207, 222);
            Container   = Util.Lerp(Color.FromArgb(230, 226, 236), DefaultAccent, 0.14);
            Text        = Color.FromArgb(24, 22, 28);
            Muted       = Color.FromArgb(100, 96, 110);
            Border      = Color.FromArgb(218, 214, 226);
        }
        else if (pureBlack)
        {
            Bg          = Color.FromArgb(0, 0, 0);
            Surface     = Color.FromArgb(18, 19, 25);
            SurfaceHigh = Color.FromArgb(27, 28, 38);
            SurfaceTop  = Color.FromArgb(44, 46, 60);
            Container   = Util.Lerp(Color.FromArgb(52, 55, 74), DefaultAccent, 0.22);
            Text        = Color.FromArgb(255, 255, 255);
            Muted       = Color.FromArgb(156, 159, 174);
            Border      = Color.FromArgb(52, 54, 68);
        }
        else
        {
            Bg          = Util.Lerp(Color.FromArgb(12, 12, 16), DefaultAccent, 0.03);
            Surface     = Util.Lerp(Color.FromArgb(20, 21, 28), DefaultAccent, 0.05);
            SurfaceHigh = Util.Lerp(Color.FromArgb(29, 30, 40), DefaultAccent, 0.07);
            SurfaceTop  = Util.Lerp(Color.FromArgb(46, 48, 62), DefaultAccent, 0.09);
            Container   = Util.Lerp(Color.FromArgb(54, 57, 76), DefaultAccent, 0.24);
            Text        = Color.FromArgb(250, 250, 254);
            Muted       = Color.FromArgb(160, 163, 178);
            Border      = Color.FromArgb(54, 56, 70);
        }
    }

    // Extract dominant vibrant color from album art (1:1 with PlayerColorExtractor.kt)
    public static Color ExtractDominantColor(Bitmap bmp)
    {
        if (bmp == null) return DefaultAccent;
        try
        {
            double bestScore = -1;
            Color best = DefaultAccent;
            int stepX = Math.Max(1, bmp.Width / 24);
            int stepY = Math.Max(1, bmp.Height / 24);
            for (int y = 0; y < bmp.Height; y += stepY)
            {
                for (int x = 0; x < bmp.Width; x += stepX)
                {
                    Color c = bmp.GetPixel(x, y);
                    float sat = c.GetSaturation();
                    float bri = c.GetBrightness();
                    if (bri < 0.18f || bri > 0.92f || sat < 0.22f) continue;
                    double score = sat * 2.5 + (1.0 - Math.Abs(bri - 0.58) * 1.5);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = c;
                    }
                }
            }
            if (bestScore > 0)
            {
                // Boost lightness slightly for Material 3 dark theme legibility
                return Util.FromHsv(best.GetHue(), Math.Min(0.82, Math.Max(0.45, best.GetSaturation())), 0.88);
            }
        }
        catch { }
        return DefaultAccent;
    }

    public static Color OnOf(Color a)
    {
        double lum = (0.299 * a.R + 0.587 * a.G + 0.114 * a.B) / 255.0;
        if (lum > 0.52) return Color.FromArgb(18, 16, 22);
        return Color.FromArgb(250, 250, 252);
    }

    public static readonly Font Body     = new Font("Segoe UI", 9.5f, FontStyle.Regular);
    public static readonly Font BodyBold = new Font("Segoe UI", 9.5f, FontStyle.Regular);
    public static readonly Font Small    = new Font("Segoe UI", 8.5f, FontStyle.Regular);
    public static readonly Font SmallBold= new Font("Segoe UI", 8.5f, FontStyle.Regular);
    public static readonly Font HeadFont = new Font("Segoe UI", 11.5f, FontStyle.Regular);
    public static readonly Font BigTitle = new Font("Segoe UI", 16f, FontStyle.Regular);
}
