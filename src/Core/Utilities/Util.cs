using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Util
{
    public static string Fmt(int sec)
    {
        if (sec < 0) sec = 0;
        int h = sec / 3600, m = (sec % 3600) / 60, s = sec % 60;
        return h > 0 ? string.Format("{0}:{1:00}:{2:00}", h, m, s) : string.Format("{0}:{1:00}", m, s);
    }

    public static Color FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c, r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }
        return Color.FromArgb((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }

    public static Color Lerp(Color a, Color b, double t)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static int ColorDist(Color a, Color b)
    {
        return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
    }

    public static float Clamp01(float v)
    {
        if (v <= 0f) return 0f;
        if (v >= 1f) return 1f;
        return v;
    }

    public static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    public static float SmoothStep(float v)
    {
        float t = Clamp01(v);
        return t * t * (3f - 2f * t);
    }

    public static float SmoothStep(float edge0, float edge1, float x)
    {
        float span = Math.Max(0.0001f, edge1 - edge0);
        return SmoothStep((x - edge0) / span);
    }

    public static string Norm(string s)
    {
        StringBuilder sb = new StringBuilder();
        bool space = false;
        foreach (char c in (s ?? "").ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) { sb.Append(c); space = false; }
            else if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
        }
        return sb.ToString().Trim();
    }

    public static string SanitizeField(string s)
    {
        return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    }

    public static long NowUnix()
    {
        return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
    }

    public static uint ReadU32BE(byte[] b, int off)
    {
        return ((uint)b[off] << 24) | ((uint)b[off + 1] << 16) | ((uint)b[off + 2] << 8) | b[off + 3];
    }

    public static bool ReadFully(Stream s, byte[] buf, int count)
    {
        int off = 0;
        while (off < count)
        {
            int n = s.Read(buf, off, count - off);
            if (n <= 0) return false;
            off += n;
        }
        return true;
    }

    public static string FmtBytes(long b)
    {
        if (b < 1024L * 1024L) return (b / 1024L) + " KB";
        if (b < 1024L * 1024L * 1024L) return (b / 1048576.0).ToString("0.#") + " MB";
        return (b / 1073741824.0).ToString("0.##") + " GB";
    }

    public static float ComputeIntervalPopScale(double iProg)
    {
        if (iProg < 0.06) return (float)(iProg / 0.06);
        if (iProg <= 0.90) return 1.0f;
        if (iProg <= 0.95) return 1.0f + (float)((iProg - 0.90) / 0.05) * 0.20f;
        return Math.Max(0f, 1.20f * (float)(1.0 - (iProg - 0.95) / 0.05));
    }

    public static string DictStr(Dictionary<string, object> d, string key)
    {
        object o;
        if (d != null && d.TryGetValue(key, out o)) return o as string;
        return null;
    }

    public static string DictStrTrim(Dictionary<string, object> d, string key)
    {
        object v;
        if (d != null && d.TryGetValue(key, out v) && v != null) return v.ToString().Trim();
        return "";
    }

    public static Dictionary<string, object> DictObj(Dictionary<string, object> d, string key)
    {
        object o;
        if (d != null && d.TryGetValue(key, out o)) return o as Dictionary<string, object>;
        return null;
    }

    public static string YtText(Dictionary<string, object> d, string key)
    {
        Dictionary<string, object> t = DictObj(d, key);
        if (t == null) return null;
        string st = DictStr(t, "simpleText");
        if (st != null) return st;
        object runsObj;
        if (!t.TryGetValue("runs", out runsObj)) return null;
        System.Collections.IEnumerable runs = runsObj as System.Collections.IEnumerable;
        if (runs == null) return null;
        StringBuilder sb = new StringBuilder();
        foreach (object r in runs) sb.Append(DictStr(r as Dictionary<string, object>, "text"));
        return sb.Length == 0 ? null : sb.ToString();
    }

    public static JavaScriptSerializer NewJson()
    {
        return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
    }

    public static string EscapeJson(string s, bool flattenNewlines = false)
    {
        if (s == null) return "";
        string nl = flattenNewlines ? " " : "\\n";
        string cr = flattenNewlines ? " " : "\\r";
        return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", nl).Replace("\r", cr);
    }

    public static T ComSlot<T>(IntPtr comObj, int slotIndex) where T : class
    {
        IntPtr vtbl = Marshal.ReadIntPtr(comObj);
        IntPtr fn = Marshal.ReadIntPtr(vtbl, slotIndex * IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(fn, typeof(T));
    }

    public static void SafeReleaseCom(ref IntPtr ptr)
    {
        if (ptr != IntPtr.Zero)
        {
            try { Marshal.Release(ptr); } catch { }
            ptr = IntPtr.Zero;
        }
    }

    public static string AppDataDir()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), BuildInfo.AppDataFolderName);
    }

    public static string HttpGetText(string url, string accept, int timeoutMs = 12000)
    {
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = "GET";
        req.Timeout = timeoutMs;
        req.ReadWriteTimeout = timeoutMs;
        req.UserAgent = "Metrolist-Desktop/" + BuildInfo.AppVersion;
        if (!string.IsNullOrEmpty(accept)) req.Accept = accept;
        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
        using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            return sr.ReadToEnd();
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    internal static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out object ppv);

    [DllImport("user32.dll")]
    internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    internal static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    internal static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    const uint QS_ALLINPUT = 0x04FFu;

    [DllImport("user32.dll")]
    static extern uint MsgWaitForMultipleObjects(uint nCount, IntPtr pHandles, bool bWaitAll, uint dwMilliseconds, uint dwWakeMask);

    internal static void WaitForInputOrTimeout(uint timeoutMs)
    {
        try { MsgWaitForMultipleObjects(0u, IntPtr.Zero, false, timeoutMs, QS_ALLINPUT); }
        catch { }
    }

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    internal static void ApplyCaptureProtection(IntPtr hwnd, bool blockScreenshots, bool blockScreenShare)
    {
        if (hwnd == IntPtr.Zero) return;
        try
        {
            if (blockScreenShare)
            {
                if (!SetWindowDisplayAffinity(hwnd, 0x00000011u))
                    SetWindowDisplayAffinity(hwnd, 0x00000001u);
            }
            else if (blockScreenshots)
            {
                SetWindowDisplayAffinity(hwnd, 0x00000001u);
            }
            else
            {
                SetWindowDisplayAffinity(hwnd, 0x00000000u);
            }
        }
        catch { }
    }
}
