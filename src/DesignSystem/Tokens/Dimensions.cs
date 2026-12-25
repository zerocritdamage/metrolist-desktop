using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class Dimensions
{
    // Base desktop-density multiplier at 96 DPI (100% Windows scale):
    // 0.85f brings 1 dp closer to physical phone proportions at 1366x768 @ 100%,
    // while SystemDpiScale / UserScalePercent scales up cleanly on 1440p / 4K / 125%-200% displays.
    public const float BaseUiScale = 0.85f;
    public const float WindowWidthDp = 408f;
    public const float WindowHeightDp = 828f;
    public static float SystemDpiScale = 1.0f;
    public static int UserScalePercent = 0; // 0 = Auto (follow Windows DPI), otherwise 70..250
    public static float UiScale = BaseUiScale;
    public static int ScaleVersion = 1;
    public static float EffectiveDisplayScale { get { return UiScale / BaseUiScale; } }
    public static int WindowWidthPx { get { return Math.Max(1, (int)Math.Round(WindowWidthDp * UiScale)); } }
    public static int WindowHeightPx { get { return Math.Max(1, (int)Math.Round(WindowHeightDp * UiScale)); } }

    [DllImport("user32.dll")]
    static extern uint GetDpiForSystem();

    [DllImport("gdi32.dll")]
    static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

    public static float DetectSystemDpiScale()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            if (dpi >= 72 && dpi <= 480)
                return Math.Max(0.75f, Math.Min(3.0f, dpi / 96f));
        }
        catch { }
        IntPtr hdc = IntPtr.Zero;
        try
        {
            hdc = Gfx.GetDC(IntPtr.Zero);
            if (hdc != IntPtr.Zero)
            {
                int logPx = GetDeviceCaps(hdc, 88); // LOGPIXELSX
                if (logPx >= 72 && logPx <= 480)
                    return Math.Max(0.75f, Math.Min(3.0f, logPx / 96f));
            }
        }
        catch { }
        finally
        {
            if (hdc != IntPtr.Zero)
            {
                try { Gfx.ReleaseDC(IntPtr.Zero, hdc); } catch { }
            }
        }
        return 1.0f;
    }

    public static void InitScale(int userScalePercent)
    {
        SystemDpiScale = DetectSystemDpiScale();
        UserScalePercent = userScalePercent <= 0 ? 0 : Math.Max(70, Math.Min(250, userScalePercent));
        float mult = UserScalePercent > 0 ? (UserScalePercent / 100f) : SystemDpiScale;
        UiScale = BaseUiScale * Math.Max(0.70f, Math.Min(2.50f, mult));
        ScaleVersion++;
    }

    public static bool SetLiveUiScale(float newUiScale, int userScalePercent)
    {
        float clamped = Math.Max(BaseUiScale * 0.70f, Math.Min(BaseUiScale * 2.50f, newUiScale));
        int nextPct = userScalePercent <= 0 ? 0 : Math.Max(70, Math.Min(250, userScalePercent));
        if (Math.Abs(clamped - UiScale) < 0.0005f)
        {
            UserScalePercent = nextPct;
            return false;
        }
        UserScalePercent = nextPct;
        UiScale = clamped;
        ScaleVersion++;
        return true;
    }

    public static void InitFromSettings()
    {
        int parsedScale = 0;
        try
        {
            string appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), BuildInfo.AppDataFolderName);
            string f = Path.Combine(appDir, "settings.txt");
            if (File.Exists(f))
            {
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    if (line.StartsWith("uiScale=", StringComparison.Ordinal))
                    {
                        int n;
                        if (int.TryParse(line.Substring(8), out n))
                            parsedScale = n <= 0 ? 0 : Math.Max(70, Math.Min(250, n));
                        break;
                    }
                }
            }
        }
        catch { }
        InitScale(parsedScale);
    }

    public static int Dp(float dp) { return Math.Max(1, (int)Math.Round(dp * UiScale)); }
    public static float DpF(float dp) { return dp * UiScale; }

    // Window shell (mobile portrait)
    public static int PhonePortraitWidth { get { return Dp(408f); } }
    public static int PhoneMinHeight { get { return Dp(680f); } }
    public static int PhoneMaxHeight { get { return Dp(860f); } }
    public static int TopAppBarHeight { get { return Dp(64f); } }

    // MiniPlayer & FloatingNavigationBar (Dimensions.kt / FloatingNavigationBar.kt)
    public static int MiniPlayerHeight { get { return Dp(64f); } }
    public static int ModernMiniPlayerHorizontalPadding { get { return Dp(12f); } }
    public static int FloatingBarHeight { get { return Dp(64f); } }
    public static int FloatingItemHeight { get { return Dp(48f); } }
    public static int ClassicNavBarHeight { get { return Dp(68f); } }

    // Lists & Cards (Dimensions.kt)
    public static int ListItemHeight { get { return Dp(60f); } }
    public static int QueueItemHeight { get { return Dp(50f); } }
    public static int ListThumbnailSize { get { return Dp(44f); } }
    public static int QueueThumbnailSize { get { return Dp(40f); } }
    public static int SectionHeaderHeight { get { return Dp(50f); } }
    public static int CarouselItemSize { get { return Dp(115f); } }
    public static int GridScreenPadding { get { return Dp(16f); } }

    // Bottom Sheet / PlayerMenu (SheetMediaMenu.kt / PlayerMenu.kt / PlayerMenuComponents.kt)
    public const float SheetMaxHeightFraction = 0.72f;
    public static int SheetHeaderArtworkSize { get { return Dp(52f); } }
    public static int SheetArtistArtworkSize { get { return Dp(64f); } }
    public static int SheetVolumeCardHeight { get { return Dp(84f); } }
    public static int SheetPrimaryActionHeight { get { return Dp(68f); } }
    public static int SheetRowHeight { get { return Dp(44f); } }
    public static int SheetRowWithSubHeight { get { return Dp(54f); } }
}
