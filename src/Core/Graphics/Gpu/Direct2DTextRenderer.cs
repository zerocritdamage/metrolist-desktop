using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;

// ===============================================================
//  DirectWrite COM factory + bounded IDWriteTextFormat / IDWriteTextLayout cache.
//  Used by GPU lyrics layout measurement and Direct2D GPU text rendering.
// ===============================================================
static class Direct2DTextRenderer
{
    [StructLayout(LayoutKind.Sequential)]
    struct DWRITE_TEXT_METRICS
    {
        public float left;
        public float top;
        public float width;
        public float widthIncludingTrailingWhitespace;
        public float height;
        public float layoutWidth;
        public float layoutHeight;
        public uint maxBidiReorderingDepth;
        public uint lineCount;
    }

    [DllImport("dwrite.dll")]
    static extern int DWriteCreateFactory(uint factoryType, ref Guid iid, out IntPtr factory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateTextFormat_Fn(
        IntPtr self,
        [MarshalAs(UnmanagedType.LPWStr)] string fontFamilyName,
        IntPtr fontCollection,
        uint fontWeight,
        uint fontStyle,
        uint fontStretch,
        float fontSize,
        [MarshalAs(UnmanagedType.LPWStr)] string localeName,
        out IntPtr textFormat);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateTextLayout_Fn(
        IntPtr self,
        [MarshalAs(UnmanagedType.LPWStr)] string text,
        uint stringLength,
        IntPtr textFormat,
        float maxWidth,
        float maxHeight,
        out IntPtr textLayout);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetFormatUint_Fn(IntPtr self, uint val);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetMetrics_Fn(IntPtr self, out DWRITE_TEXT_METRICS metrics);

    sealed class FormatEntry
    {
        public IntPtr Ptr;
        public string Key;
    }

    sealed class LayoutEntry
    {
        public IntPtr Ptr;
        public float WidthWithTrailing;
        public float Height;
    }

    static readonly object syncLock = new object();
    static IntPtr dwFactory = IntPtr.Zero;
    static bool factoryFailed = false;
    static CreateTextFormat_Fn fnCreateTextFormat;
    static CreateTextLayout_Fn fnCreateTextLayout;

    static readonly Dictionary<string, FormatEntry> formatCache = new Dictionary<string, FormatEntry>(32, StringComparer.Ordinal);
    static readonly List<string> formatOrder = new List<string>(32);
    static readonly Dictionary<string, LayoutEntry> layoutCache = new Dictionary<string, LayoutEntry>(256, StringComparer.Ordinal);
    static readonly List<string> layoutOrder = new List<string>(256);

    const int MaxFormatCache = 64;
    const int MaxLayoutCache = 256;

    static bool EnsureFactoryLocked()
    {
        if (dwFactory != IntPtr.Zero) return fnCreateTextFormat != null && fnCreateTextLayout != null;
        if (factoryFailed) return false;
        try
        {
            Guid iid = new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
            int hr = DWriteCreateFactory(0u, ref iid, out dwFactory);
            if (hr < 0 || dwFactory == IntPtr.Zero)
            {
                Util.SafeReleaseCom(ref dwFactory);
                factoryFailed = true;
                return false;
            }
            fnCreateTextFormat = Util.ComSlot<CreateTextFormat_Fn>(dwFactory, 15);
            fnCreateTextLayout = Util.ComSlot<CreateTextLayout_Fn>(dwFactory, 18);
            return true;
        }
        catch
        {
            Util.SafeReleaseCom(ref dwFactory);
            fnCreateTextFormat = null;
            fnCreateTextLayout = null;
            factoryFailed = true;
            return false;
        }
    }

    public static bool IsAvailable
    {
        get
        {
            lock (syncLock)
                return EnsureFactoryLocked();
        }
    }

    static void DescribeFont(Font fnt, out string family, out uint weight, out uint style, out float dipSize)
    {
        string rawName = fnt != null && fnt.FontFamily != null ? fnt.FontFamily.Name : "Segoe UI";
        bool isSemi = rawName.IndexOf("Semibold", StringComparison.OrdinalIgnoreCase) >= 0;
        if (isSemi && rawName.StartsWith("Segoe UI", StringComparison.OrdinalIgnoreCase))
            family = "Segoe UI";
        else
            family = rawName;

        if (fnt != null && fnt.Bold)
            weight = 700u;
        else if (isSemi)
            weight = 600u;
        else
            weight = 400u;

        style = (fnt != null && fnt.Italic) ? 2u : 0u;
        if (fnt == null)
            dipSize = 14f;
        else if (fnt.Unit == GraphicsUnit.Pixel)
            dipSize = Math.Max(4f, fnt.Size);
        else
            dipSize = Math.Max(4f, fnt.SizeInPoints * (96f / 72f));
    }

    static FormatEntry GetOrCreateFormatLocked(Font fnt, int alignMode, bool noWrap)
    {
        string family;
        uint weight, style;
        float dipSize;
        DescribeFont(fnt, out family, out weight, out style, out dipSize);
        int dipKey = (int)Math.Round(dipSize * 10f);
        uint dwAlign = alignMode == 1 ? 2u : (alignMode == 2 ? 1u : 0u);
        uint wrapMode = noWrap ? 1u : 0u;
        string key = string.Concat(family, "|", dipKey.ToString(CultureInfo.InvariantCulture), "|",
            weight.ToString(CultureInfo.InvariantCulture), "|", style.ToString(CultureInfo.InvariantCulture), "|",
            dwAlign.ToString(CultureInfo.InvariantCulture), "|", wrapMode.ToString(CultureInfo.InvariantCulture));

        FormatEntry entry;
        if (formatCache.TryGetValue(key, out entry) && entry != null && entry.Ptr != IntPtr.Zero)
            return entry;

        IntPtr fmt = IntPtr.Zero;
        int hr = fnCreateTextFormat(dwFactory, family, IntPtr.Zero, weight, style, 5u, dipSize, "en-us", out fmt);
        if (hr < 0 || fmt == IntPtr.Zero)
        {
            Util.SafeReleaseCom(ref fmt);
            return null;
        }
        try
        {
            Util.ComSlot<SetFormatUint_Fn>(fmt, 3)(fmt, dwAlign);
            Util.ComSlot<SetFormatUint_Fn>(fmt, 4)(fmt, 0u);
            Util.ComSlot<SetFormatUint_Fn>(fmt, 5)(fmt, wrapMode);
        }
        catch { }

        entry = new FormatEntry { Ptr = fmt, Key = key };
        formatCache[key] = entry;
        formatOrder.Add(key);
        while (formatOrder.Count > MaxFormatCache)
        {
            string ev = formatOrder[0];
            formatOrder.RemoveAt(0);
            FormatEntry old;
            if (formatCache.TryGetValue(ev, out old))
            {
                formatCache.Remove(ev);
                if (old != null) Util.SafeReleaseCom(ref old.Ptr);
            }
        }
        return entry;
    }

    static LayoutEntry GetOrCreateLayoutEntryLocked(string text, Font fnt, float maxWidth, float maxHeight, int alignMode, bool noWrap)
    {
        if (string.IsNullOrEmpty(text) || fnt == null) return null;
        if (!EnsureFactoryLocked()) return null;

        FormatEntry fmt = GetOrCreateFormatLocked(fnt, alignMode, noWrap);
        if (fmt == null || fmt.Ptr == IntPtr.Zero) return null;

        int maxWKey = (int)Math.Round(Math.Max(1f, maxWidth));
        int maxHKey = noWrap ? 0 : (int)Math.Round(Math.Max(1f, maxHeight));
        string key = string.Concat(fmt.Key, "|", maxWKey.ToString(CultureInfo.InvariantCulture), "|",
            maxHKey.ToString(CultureInfo.InvariantCulture), "|", text);

        LayoutEntry entry;
        if (layoutCache.TryGetValue(key, out entry) && entry != null && entry.Ptr != IntPtr.Zero)
        {
            int idx = layoutOrder.IndexOf(key);
            if (idx >= 0 && idx < layoutOrder.Count - 1)
            {
                layoutOrder.RemoveAt(idx);
                layoutOrder.Add(key);
            }
            return entry;
        }

        IntPtr lay = IntPtr.Zero;
        float wArg = Math.Max(1f, maxWidth);
        float hArg = noWrap ? 2000f : Math.Max(1f, maxHeight);
        int hr = fnCreateTextLayout(dwFactory, text, (uint)text.Length, fmt.Ptr, wArg, hArg, out lay);
        if (hr < 0 || lay == IntPtr.Zero)
        {
            Util.SafeReleaseCom(ref lay);
            return null;
        }

        DWRITE_TEXT_METRICS tm;
        float widthWithTrailing = 0f;
        float height = 0f;
        try
        {
            if (Util.ComSlot<GetMetrics_Fn>(lay, 60)(lay, out tm) >= 0)
            {
                widthWithTrailing = Math.Max(tm.width, tm.widthIncludingTrailingWhitespace);
                height = tm.height;
            }
        }
        catch { }

        entry = new LayoutEntry
        {
            Ptr = lay,
            WidthWithTrailing = widthWithTrailing,
            Height = height
        };
        layoutCache[key] = entry;
        layoutOrder.Add(key);
        while (layoutOrder.Count > MaxLayoutCache)
        {
            string ev = layoutOrder[0];
            layoutOrder.RemoveAt(0);
            LayoutEntry old;
            if (layoutCache.TryGetValue(ev, out old))
            {
                layoutCache.Remove(ev);
                if (old != null) Util.SafeReleaseCom(ref old.Ptr);
            }
        }
        return entry;
    }

    public static IntPtr GetOrCreateLayout(string text, Font fnt, float maxWidth, float maxHeight, int alignMode, bool noWrap)
    {
        lock (syncLock)
        {
            LayoutEntry e = GetOrCreateLayoutEntryLocked(text, fnt, maxWidth, maxHeight, alignMode, noWrap);
            return e != null ? e.Ptr : IntPtr.Zero;
        }
    }

    public static bool Measure(string text, Font fnt, float maxWidth, bool noWrap, out float widthWithTrailing, out float height)
    {
        widthWithTrailing = 0f;
        height = 0f;
        if (fnt == null) return false;
        if (string.IsNullOrEmpty(text))
        {
            lock (syncLock)
            {
                LayoutEntry sp = GetOrCreateLayoutEntryLocked(" ", fnt, 2000f, 2000f, 0, true);
                if (sp != null) height = sp.Height;
                return sp != null;
            }
        }
        lock (syncLock)
        {
            LayoutEntry e = GetOrCreateLayoutEntryLocked(text, fnt, maxWidth, 2000f, 0, noWrap);
            if (e == null) return false;
            widthWithTrailing = e.WidthWithTrailing;
            height = e.Height;
            return true;
        }
    }

    public static void TrimCache()
    {
        lock (syncLock)
        {
            foreach (LayoutEntry e in layoutCache.Values)
                if (e != null) Util.SafeReleaseCom(ref e.Ptr);
            layoutCache.Clear();
            layoutOrder.Clear();

            foreach (FormatEntry f in formatCache.Values)
                if (f != null) Util.SafeReleaseCom(ref f.Ptr);
            formatCache.Clear();
            formatOrder.Clear();
        }
    }

    public static void Shutdown()
    {
        lock (syncLock)
        {
            TrimCache();
            fnCreateTextFormat = null;
            fnCreateTextLayout = null;
            Util.SafeReleaseCom(ref dwFactory);
            factoryFailed = false;
        }
    }
}
