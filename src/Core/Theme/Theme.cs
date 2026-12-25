using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

// ===============================================================
//  Metrolist Material 3 Theme & 19 Preset Color Palettes + 8 Palette Styles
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

    public static readonly string[] PaletteStyleNames = new string[]
    {
        "Tonal spot",
        "Vibrant",
        "Expressive",
        "Rainbow",
        "Fruit salad",
        "Monochrome",
        "Neutral",
        "Content"
    };

    // Metrolist Material 3 Default Periwinkle Accent (#C5C6FF)
    public static Color DefaultAccent = Color.FromArgb(0xC5, 0xC6, 0xFF);
    public static int PaletteIndex = 0;
    public static int PaletteStyle = 0;
    public static bool DynamicTheme = true;
    public static bool LightMode = false;
    // 0 = Default, 1 = Blur artwork, 2 = Gradient
    public static int PlayerBgStyle = 0;
    // 0 = Default, 1 = Wavy
    public static int SliderStyle = 0;
    public static bool UiEnhancements = true;
    // 0 = Left, 1 = Center (upstream default)
    public static int LyricsTextPosition = 1;
    // 0 = Small (0.88x), 1 = Medium (1.0x default), 2 = Large (1.15x)
    public static int LyricsTextSize = 1;
    // 0 = Simple (default), 1 = None
    public static int LyricsAnimationStyle = 0;
    public static readonly string[] LyricsAnimationStyleNames = { "Simple", "None" };
    public static bool LyricsFollowSinger = true;

    public static Color ActiveSeed = DefaultAccent;
    public static ThemeColorSet CurrentScheme;
    public static ThemeColorSet TargetScheme;

    public static Color Bg                     = Color.FromArgb(14, 14, 18);
    public static Color Surface                = Color.FromArgb(20, 20, 26);
    public static Color SurfaceHigh            = Color.FromArgb(28, 29, 38);
    public static Color SurfaceTop             = Color.FromArgb(42, 44, 58);
    public static Color SurfaceContainerLowest = Color.FromArgb(10, 10, 14);
    public static Color SurfaceContainerLow    = Color.FromArgb(20, 20, 26);
    public static Color SurfaceContainer       = Color.FromArgb(24, 25, 33);
    public static Color SurfaceContainerHigh   = Color.FromArgb(32, 33, 43);
    public static Color SurfaceContainerHighest= Color.FromArgb(42, 44, 58);
    public static Color Container              = Color.FromArgb(62, 66, 89);
    public static Color OnContainer            = Color.FromArgb(228, 230, 255);
    public static Color PrimaryContainer       = Color.FromArgb(62, 66, 89);
    public static Color OnPrimaryContainer     = Color.FromArgb(228, 230, 255);
    public static Color SecondaryContainer     = Color.FromArgb(62, 66, 89);
    public static Color OnSecondaryContainer   = Color.FromArgb(228, 230, 255);
    public static Color TertiaryContainer      = Color.FromArgb(74, 56, 72);
    public static Color OnTertiaryContainer    = Color.FromArgb(248, 216, 234);
    public static Color Text                   = Color.FromArgb(245, 245, 250);
    public static Color Muted                  = Color.FromArgb(165, 168, 184);
    public static Color Border                 = Color.FromArgb(60, 62, 78);
    public static Color OutlineVariant         = Color.FromArgb(68, 70, 86);
    public static Color Error                  = Color.FromArgb(255, 180, 171);
    public static Color ErrorContainer         = Color.FromArgb(147, 0, 10);
    public static Color OnErrorContainer       = Color.FromArgb(255, 218, 214);
    public static Color Accent                 = DefaultAccent;
    public static Color OnAccent               = Color.FromArgb(24, 25, 38);
    public static Color Secondary              = Color.FromArgb(198, 199, 224);
    public static Color Tertiary               = Color.FromArgb(230, 188, 214);
    public static Color PlayerBgColor          = Color.FromArgb(16, 16, 22);
    public static Color PlayerSurfaceColor     = Color.FromArgb(26, 26, 34);
    public static Color PlayerSurfaceHighColor = Color.FromArgb(38, 39, 50);
    public static Color IslandBgColor          = Color.FromArgb(20, 20, 26);

    public const int RSmall = 6, RCard = 12, RPill = 999;
    public const int RSheet = 32, RMenu = 28, RGroupOuter = 20, RGroupInner = 5, RListOuter = 16, RListInner = 4, RThumbSm = 8, RThumb = 12;

    static Theme()
    {
        ApplyScheme(Palettes[0].Seed, true);
    }

    static void PublishScheme(ThemeColorSet s)
    {
        Bg = s.Bg;
        Surface = s.Surface;
        SurfaceHigh = s.SurfaceHigh;
        SurfaceTop = s.SurfaceTop;
        SurfaceContainerLowest = s.SurfaceContainerLowest;
        SurfaceContainerLow = s.SurfaceContainerLow;
        SurfaceContainer = s.SurfaceContainer;
        SurfaceContainerHigh = s.SurfaceContainerHigh;
        SurfaceContainerHighest = s.SurfaceContainerHighest;
        Container = s.Container;
        OnContainer = s.OnContainer;
        PrimaryContainer = s.PrimaryContainer;
        OnPrimaryContainer = s.OnPrimaryContainer;
        SecondaryContainer = s.SecondaryContainer;
        OnSecondaryContainer = s.OnSecondaryContainer;
        TertiaryContainer = s.TertiaryContainer;
        OnTertiaryContainer = s.OnTertiaryContainer;
        Accent = s.Accent;
        OnAccent = s.OnAccent;
        Secondary = s.Secondary;
        Tertiary = s.Tertiary;
        Text = s.Text;
        Muted = s.Muted;
        Border = s.Border;
        OutlineVariant = s.OutlineVariant;
        Error = s.Error;
        ErrorContainer = s.ErrorContainer;
        OnErrorContainer = s.OnErrorContainer;
        PlayerBgColor = s.PlayerBg;
        PlayerSurfaceColor = s.PlayerSurface;
        PlayerSurfaceHighColor = s.PlayerSurfaceHigh;
        IslandBgColor = s.IslandBg;
    }

    public static Color CardFill(bool pressed)
    {
        return pressed ? SurfaceContainerHighest : SurfaceContainerHigh;
    }

    public static Color SheetBg()
    {
        return SurfaceContainerLow;
    }

    public static void ApplyScheme(Color seed, bool immediate)
    {
        if (PaletteStyle < 0 || PaletteStyle >= PaletteStyleNames.Length) PaletteStyle = 0;
        ActiveSeed = seed;
        TargetScheme = MaterialColor.BuildScheme(seed, (ThemePaletteStyle)PaletteStyle, LightMode);
        if (immediate)
        {
            CurrentScheme = TargetScheme;
            PublishScheme(CurrentScheme);
        }
    }

    public static bool IsGliding { get { return !MaterialColor.Equals(CurrentScheme, TargetScheme); } }

    public static bool StepGlide(double rate)
    {
        if (MaterialColor.Equals(CurrentScheme, TargetScheme)) return false;
        if (MaterialColor.MaxDist(CurrentScheme, TargetScheme) <= 6)
        {
            CurrentScheme = TargetScheme;
            PublishScheme(CurrentScheme);
            return true;
        }
        CurrentScheme = MaterialColor.Lerp(CurrentScheme, TargetScheme, rate);
        PublishScheme(CurrentScheme);
        return true;
    }

    public static void ApplyPalette(int index, bool lightMode)
    {
        if (index < 0 || index >= Palettes.Length) index = 0;
        PaletteIndex = index;
        LightMode = lightMode;
        DefaultAccent = Palettes[index].Seed;
        ApplyScheme(DefaultAccent, true);
    }

    public static Color GetStylePreviewColor(int styleIndex, Color seed)
    {
        if (styleIndex < 0 || styleIndex >= PaletteStyleNames.Length) styleIndex = 0;
        return MaterialColor.BuildScheme(seed, (ThemePaletteStyle)styleIndex, LightMode).Accent;
    }

    public static Color Hover(Color fill, Color content, float amount)
    {
        return Util.Lerp(fill, content, Math.Max(0f, Math.Min(1f, amount)));
    }

    public static Color OnOf(Color a)
    {
        double lum = (0.299 * a.R + 0.587 * a.G + 0.114 * a.B) / 255.0;
        if (lum > 0.52) return Color.FromArgb(18, 16, 22);
        return Color.FromArgb(250, 250, 252);
    }

    static readonly object fontLock = new object();
    static float cachedFontUiScale = -1f;
    static int fontVersion = 1;
    static int cachedFontVersion = -1;
    static readonly Dictionary<string, Font> activeFonts = new Dictionary<string, Font>(64);
    static readonly List<Font> retiredFonts = new List<Font>(64);

    public static string CustomFontFamily = "";
    public static float CustomFontScale = 1.0f;

    public static bool SetCustomFont(string family, float scale)
    {
        string validFamily = "";
        string trimmed = (family ?? "").Trim();
        if (trimmed.Length > 0)
        {
            try
            {
                using (FontFamily ff = new FontFamily(trimmed))
                    validFamily = ff.Name;
            }
            catch
            {
                validFamily = "";
            }
        }
        float clamped = Math.Max(0.85f, Math.Min(1.25f, scale > 0.01f ? scale : 1.0f));
        if (string.Equals(CustomFontFamily, validFamily, StringComparison.OrdinalIgnoreCase) &&
            Math.Abs(CustomFontScale - clamped) < 0.001f)
            return false;
        CustomFontFamily = validFamily;
        CustomFontScale = clamped;
        fontVersion++;
        Dimensions.ScaleVersion++;
        return true;
    }

    static Font CreateSafeFont(string family, float px, FontStyle style, string fallbackFamily, FontStyle fallbackStyle)
    {
        try
        {
            using (FontFamily ff = new FontFamily(family))
            {
                FontStyle useStyle = style;
                if (!ff.IsStyleAvailable(useStyle))
                {
                    if ((useStyle & FontStyle.Bold) != 0 && ff.IsStyleAvailable(FontStyle.Bold))
                        useStyle = FontStyle.Bold;
                    else if (ff.IsStyleAvailable(FontStyle.Regular))
                        useStyle = FontStyle.Regular;
                    else if (ff.IsStyleAvailable(FontStyle.Italic))
                        useStyle = FontStyle.Italic;
                    else if (ff.IsStyleAvailable(FontStyle.Bold))
                        useStyle = FontStyle.Bold;
                }
                return new Font(ff, px, useStyle, GraphicsUnit.Pixel);
            }
        }
        catch
        {
            return new Font(fallbackFamily, px, fallbackStyle, GraphicsUnit.Pixel);
        }
    }

    public static Font PxFont(string family, float ptAt96Dpi, FontStyle style)
    {
        bool isUiBase = string.Equals(family, "Segoe UI", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(family, "Segoe UI Semibold", StringComparison.OrdinalIgnoreCase);
        string resolvedFamily = family;
        FontStyle resolvedStyle = style;
        float mult = 1.0f;
        if (isUiBase)
        {
            mult = CustomFontScale;
            if (!string.IsNullOrEmpty(CustomFontFamily))
            {
                resolvedFamily = CustomFontFamily;
                if (string.Equals(family, "Segoe UI Semibold", StringComparison.OrdinalIgnoreCase) &&
                    (resolvedStyle & FontStyle.Bold) == 0)
                    resolvedStyle |= FontStyle.Bold;
            }
        }
        string key = resolvedFamily + "|" + ptAt96Dpi.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "|" + ((int)resolvedStyle).ToString() + "|" + mult.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        lock (fontLock)
        {
            if (Math.Abs(cachedFontUiScale - Dimensions.UiScale) > 0.0005f || cachedFontVersion != fontVersion)
            {
                if (activeFonts.Count > 0)
                {
                    foreach (Font old in activeFonts.Values)
                        if (old != null) retiredFonts.Add(old);
                    activeFonts.Clear();
                }
                cachedFontUiScale = Dimensions.UiScale;
                cachedFontVersion = fontVersion;
            }
            Font f;
            if (!activeFonts.TryGetValue(key, out f))
            {
                float px = Math.Max(4f, ptAt96Dpi * (96f / 72f) * Dimensions.UiScale * mult);
                f = CreateSafeFont(resolvedFamily, px, resolvedStyle, family, style);
                activeFonts[key] = f;
            }
            return f;
        }
    }

    public static Font PxFont(string family, float ptAt96Dpi)
    {
        return PxFont(family, ptAt96Dpi, FontStyle.Regular);
    }

    public static void FlushRetiredFonts()
    {
        List<Font> toDispose = null;
        lock (fontLock)
        {
            if (retiredFonts.Count == 0) return;
            toDispose = new List<Font>(retiredFonts);
            retiredFonts.Clear();
        }
        for (int i = 0; i < toDispose.Count; i++)
        {
            try { toDispose[i].Dispose(); } catch { }
        }
    }

    public static Font Body          { get { return PxFont("Segoe UI", 9.5f, FontStyle.Regular); } }
    public static Font BodyMed       { get { return PxFont("Segoe UI Semibold", 9.5f, FontStyle.Regular); } }
    public static Font BodyBold      { get { return PxFont("Segoe UI Semibold", 9.5f, FontStyle.Bold); } }
    public static Font Small         { get { return PxFont("Segoe UI", 8.5f, FontStyle.Regular); } }
    public static Font SmallBold     { get { return PxFont("Segoe UI Semibold", 8.5f, FontStyle.Bold); } }
    public static Font LabelSmall    { get { return PxFont("Segoe UI Semibold", 7.8f, FontStyle.Regular); } }
    public static Font TitleSmall    { get { return PxFont("Segoe UI Semibold", 9.5f, FontStyle.Bold); } }
    public static Font TitleMedium   { get { return PxFont("Segoe UI Semibold", 10.8f, FontStyle.Bold); } }
    public static Font TitleLarge    { get { return PxFont("Segoe UI Semibold", 13.5f, FontStyle.Bold); } }
    public static Font HeadlineSmall { get { return PxFont("Segoe UI", 15.5f, FontStyle.Bold); } }
    public static Font HeadFont      { get { return PxFont("Segoe UI Semibold", 11.5f, FontStyle.Regular); } }
    public static Font BigTitle      { get { return PxFont("Segoe UI", 16f, FontStyle.Bold); } }

    static readonly object bgLock = new object();
    static Bitmap cachedBgRaw;
    static int cachedBgW, cachedBgH, cachedBgVer = -1;
    public static string CustomBgPath = "";
    public static float CustomBgOpacity = 0.25f;
    public static int CustomBgBlur = 2;
    public static int CustomBgVersion = 0;
    public static bool HasCustomBg { get { return !string.IsNullOrEmpty(CustomBgPath); } }

    public static bool SetCustomBackground(string imagePath, float opacity, int blurPasses)
    {
        return SetCustomBackground(imagePath, opacity, blurPasses, null);
    }

    public static bool SetCustomBackground(string imagePath, float opacity, int blurPasses, Bitmap prebuiltRaw)
    {
        string validPath = "";
        string trimmed = (imagePath ?? "").Trim();
        if (trimmed.Length > 0)
        {
            try { if (File.Exists(trimmed)) validPath = Path.GetFullPath(trimmed); }
            catch { validPath = ""; }
        }
        float clampedOp = Math.Max(0.05f, Math.Min(0.85f, opacity > 0.01f ? opacity : 0.25f));
        int clampedBlur = Math.Max(0, Math.Min(6, blurPasses));
        lock (bgLock)
        {
            if (string.Equals(CustomBgPath, validPath, StringComparison.OrdinalIgnoreCase) &&
                Math.Abs(CustomBgOpacity - clampedOp) < 0.001f &&
                CustomBgBlur == clampedBlur)
            {
                if (prebuiltRaw != null) { try { prebuiltRaw.Dispose(); } catch { } }
                return false;
            }
            CustomBgPath = validPath;
            CustomBgOpacity = clampedOp;
            CustomBgBlur = clampedBlur;
            CustomBgVersion++;
            if (cachedBgRaw != null) { try { cachedBgRaw.Dispose(); } catch { } cachedBgRaw = null; }
            if (!string.IsNullOrEmpty(validPath) && prebuiltRaw != null)
            {
                cachedBgRaw = prebuiltRaw;
                cachedBgW = prebuiltRaw.Width;
                cachedBgH = prebuiltRaw.Height;
                cachedBgVer = CustomBgVersion;
            }
            else
            {
                if (prebuiltRaw != null) { try { prebuiltRaw.Dispose(); } catch { } }
                cachedBgW = 0;
                cachedBgH = 0;
                cachedBgVer = -1;
            }
        }
        Dimensions.ScaleVersion++;
        return true;
    }

    public static void ClearCustomBgCache()
    {
        lock (bgLock)
        {
            if (cachedBgRaw != null) { try { cachedBgRaw.Dispose(); } catch { } cachedBgRaw = null; }
            cachedBgW = 0;
            cachedBgH = 0;
            cachedBgVer = -1;
        }
    }

    public static Bitmap BuildCustomBgBitmapOffThread(string imagePath, int blurPasses, int targetW, int targetH)
    {
        if (string.IsNullOrEmpty(imagePath) || targetW < 2 || targetH < 2) return null;
        string path;
        try
        {
            if (!File.Exists(imagePath)) return null;
            path = Path.GetFullPath(imagePath);
        }
        catch { return null; }

        int clampedBlur = Math.Max(0, Math.Min(6, blurPasses));
        Bitmap result = null;
        try
        {
            byte[] rawBytes = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(rawBytes))
            using (Image srcImg = Image.FromStream(ms, false, true))
            using (Bitmap cropped = new Bitmap(targetW, targetH, PixelFormat.Format32bppPArgb))
            {
                using (Graphics cg = Graphics.FromImage(cropped))
                {
                    cg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    Rectangle dstR = new Rectangle(0, 0, targetW, targetH);
                    Rectangle srcR = Rectangle.Intersect(Gfx.CropSrcRect(srcImg, dstR), new Rectangle(0, 0, srcImg.Width, srcImg.Height));
                    if (srcR.Width > 0 && srcR.Height > 0)
                        cg.DrawImage(srcImg, dstR, srcR, GraphicsUnit.Pixel);
                }

                result = new Bitmap(targetW, targetH, PixelFormat.Format32bppPArgb);
                if (clampedBlur > 0)
                {
                    int blurSz = Math.Min(260, Math.Max(140, Math.Max(targetW, targetH) / 3));
                    using (Bitmap blurred = Gfx.BlurBitmapFast(cropped, blurSz, clampedBlur))
                    using (Graphics rg = Graphics.FromImage(result))
                    {
                        rg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        rg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        if (blurred != null)
                            rg.DrawImage(blurred, new Rectangle(0, 0, targetW, targetH));
                        else
                            rg.DrawImage(cropped, new Rectangle(0, 0, targetW, targetH));
                    }
                }
                else
                {
                    using (Graphics rg = Graphics.FromImage(result))
                        rg.DrawImageUnscaled(cropped, 0, 0);
                }
            }
            return result;
        }
        catch
        {
            if (result != null) { try { result.Dispose(); } catch { } }
            return null;
        }
    }

    public static Bitmap GetCustomBgBitmap(int targetW, int targetH)
    {
        if (!HasCustomBg || targetW < 2 || targetH < 2) return null;
        string path;
        int blurPasses;
        int ver;
        lock (bgLock)
        {
            if (cachedBgRaw != null && cachedBgW == targetW && cachedBgH == targetH && cachedBgVer == CustomBgVersion)
                return cachedBgRaw;
            path = CustomBgPath;
            blurPasses = CustomBgBlur;
            ver = CustomBgVersion;
        }
        if (string.IsNullOrEmpty(path)) return null;

        Bitmap result = BuildCustomBgBitmapOffThread(path, blurPasses, targetW, targetH);
        if (result == null) return null;

        lock (bgLock)
        {
            if (ver != CustomBgVersion)
            {
                try { result.Dispose(); } catch { }
                return cachedBgRaw;
            }
            if (cachedBgRaw != null) { try { cachedBgRaw.Dispose(); } catch { } }
            cachedBgRaw = result;
            cachedBgW = targetW;
            cachedBgH = targetH;
            cachedBgVer = ver;
            return cachedBgRaw;
        }
    }

    public static bool DrawCustomBgGdi(Graphics g, int hostW, int hostH, int offsetX, int offsetY, Color baseBg)
    {
        if (!HasCustomBg || g == null || hostW < 2 || hostH < 2) return false;
        Bitmap bg = GetCustomBgBitmap(hostW, hostH);
        if (bg == null) return false;
        g.Clear(baseBg);
        Gfx.DrawBitmapAlpha(g, bg, new Rectangle(-offsetX, -offsetY, hostW, hostH), new Rectangle(0, 0, bg.Width, bg.Height), CustomBgOpacity);
        return true;
    }

    public static bool DrawCustomBgForControl(Graphics g, Control c, Color baseBg)
    {
        if (!HasCustomBg || g == null || c == null) return false;
        Form host = c.FindForm();
        int hw = (host != null && host.ClientSize.Width > 0) ? host.ClientSize.Width : c.Width;
        int hh = (host != null && host.ClientSize.Height > 0) ? host.ClientSize.Height : c.Height;
        return DrawCustomBgGdi(g, hw, hh, c.Left, c.Top, baseBg);
    }

    public static void DrawCustomBgGpu(Direct2DPresenter presenter, Control c)
    {
        if (!HasCustomBg || presenter == null || c == null) return;
        Form host = c.FindForm();
        int hw = (host != null && host.ClientSize.Width > 0) ? host.ClientSize.Width : c.Width;
        int hh = (host != null && host.ClientSize.Height > 0) ? host.ClientSize.Height : c.Height;
        Bitmap bg = GetCustomBgBitmap(hw, hh);
        if (bg == null) return;
        string sig = hw.ToString() + "x" + hh.ToString() + "|bg|" + CustomBgVersion.ToString();
        if (presenter.SyncTexture(Direct2DPresenter.SlotBottomBar, bg, sig, CustomBgVersion, false))
        {
            float sx = Math.Max(0f, Math.Min(bg.Width - 1f, c.Left));
            float sy = Math.Max(0f, Math.Min(bg.Height - 1f, c.Top));
            float sw = Math.Max(1f, Math.Min(bg.Width - sx, c.Width));
            float sh = Math.Max(1f, Math.Min(bg.Height - sy, c.Height));
            presenter.DrawTexture(
                Direct2DPresenter.SlotBottomBar,
                new RectangleF(0f, 0f, c.Width, c.Height),
                new RectangleF(sx, sy, sw, sh),
                CustomBgOpacity);
        }
    }
}
