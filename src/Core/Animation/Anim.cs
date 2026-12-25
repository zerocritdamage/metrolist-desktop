using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// ===============================================================
//  Shared high-refresh frame clock (up to monitor refresh / 240Hz)
// ===============================================================
static class Anim
{
    public enum RateTier
    {
        Observer = 0,
        Ambient = 1,
        High = 2
    }

    struct SubEntry
    {
        public Func<float, bool> Tick;
        public RateTier Tier;
    }

    class Tw
    {
        public string Key;
        public float From, To;
        public int Ms;
        public Func<float, float> Ease;
        public Action<float> Set;
        public Action Done;
        public double StartMs;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeMsg
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public ushort dmSpecVersion;
        public ushort dmDriverVersion;
        public ushort dmSize;
        public ushort dmDriverExtra;
        public uint dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public uint dmDisplayOrientation;
        public uint dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel;
        public uint dmPelsWidth;
        public uint dmPelsHeight;
        public uint dmDisplayFlags;
        public uint dmDisplayFrequency;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROCESS_POWER_THROTTLING_STATE
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("user32.dll")]
    static extern bool PeekMessage(out NativeMsg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetProcessInformation(IntPtr hProcess, int ProcessInformationClass, ref PROCESS_POWER_THROTTLING_STATE ProcessInformation, int ProcessInformationSize);

    const uint CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 0x00000002u;
    const uint TIMER_ALL_ACCESS = 0x001F0003u;
    const uint QS_ALLINPUT = 0x04FFu;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWaitableTimerEx(IntPtr lpTimerAttributes, string lpTimerName, uint dwFlags, uint dwDesiredAccess);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetWaitableTimer(IntPtr hTimer, ref long pDueTime, int lPeriod, IntPtr pfnCompletionRoutine, IntPtr lpArgToCompletionRoutine, bool fResume);

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint MsgWaitForMultipleObjects(uint nCount, ref IntPtr pHandles, bool bWaitAll, uint dwMilliseconds, uint dwWakeMask);

    [DllImport("winmm.dll")]
    static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    static extern uint timeEndPeriod(uint uPeriod);

    public static int TargetHz { get; private set; }
    static int detectedHz;
    static int userFpsOverride = 120;
    static bool ecoMode = false;
    static int activeTargetHz;
    static double frameIntervalMs;
    static double boostUntilMs = 0.0;
    static bool frameRequestedHigh = false;
    static bool frameRequestedMedium = false;
    static double lastRateChangeMs = 0.0;
    static bool powerThrottlingDisabled = false;
    static IntPtr highResTimer = IntPtr.Zero;
    static bool highResTimerTried = false;
    static bool timerPeriodActive = false;

    static Anim()
    {
        detectedHz = DetectRefreshHz(null);
        TargetHz = userFpsOverride > 0 ? userFpsOverride : detectedHz;
        activeTargetHz = TargetHz;
        frameIntervalMs = 1000.0 / activeTargetHz;
    }

    public static int UserFpsOverride { get { return userFpsOverride; } }
    public static int ActiveTargetHz { get { return activeTargetHz; } }
    public static bool EcoMode { get { return ecoMode; } }
    public static bool IsAdaptive { get { return ecoMode; } }
    public static double FrameIntervalMs { get { return frameIntervalMs; } }
    public static int ActiveTweenCount { get { return active.Count; } }
    public static int SubscriberCount { get { return subscribers.Count; } }
    public static bool IsLoopActive { get { return loopActive; } }
    public static bool UsingHighResTimer { get { return highResTimer != IntPtr.Zero; } }
    public static event Action OnLoopBecameIdle;

    static int ComputeTimerInterval(int hz)
    {
        if (highResTimer != IntPtr.Zero)
        {
            if (hz <= 15) return 60;
            if (hz <= 30) return 40;
        }
        if (hz <= 15) return 25;
        if (hz <= 30) return 12;
        return Math.Max(1, Math.Min(4, (int)Math.Floor(1000.0 / Math.Max(1, hz))));
    }

    static void ApplyActiveHz(int nextActiveHz, double nowMs)
    {
        if (nextActiveHz < 1) nextActiveHz = 1;
        if (nextActiveHz > TargetHz) nextActiveHz = TargetHz;
        if (nextActiveHz == activeTargetHz) return;
        bool rampingUp = nextActiveHz > activeTargetHz;
        activeTargetHz = nextActiveHz;
        frameIntervalMs = 1000.0 / activeTargetHz;
        lastRateChangeMs = nowMs;
        if (rampingUp && nextFrameMs > nowMs + frameIntervalMs)
            nextFrameMs = nowMs;
        if (fallbackTimer != null)
            fallbackTimer.Interval = ComputeTimerInterval(activeTargetHz);
    }

    public static void Boost(int holdMs)
    {
        double nowMs = clock.Elapsed.TotalSeconds * 1000.0;
        double until = nowMs + (holdMs > 0 ? holdMs : 450);
        if (until > boostUntilMs) boostUntilMs = until;
        if (ecoMode)
            ApplyActiveHz(Math.Min(TargetHz, 60), nowMs);
    }

    public static void RequestHighRate()
    {
        frameRequestedHigh = true;
    }

    public static void RequestMediumRate()
    {
        frameRequestedMedium = true;
    }

    public static void SetEcoMode(bool enabled)
    {
        ecoMode = enabled;
        double nowMs = clock.Elapsed.TotalSeconds * 1000.0;
        if (!ecoMode)
            ApplyActiveHz(TargetHz, nowMs);
        else if (activeTargetHz > Math.Min(TargetHz, 60))
            ApplyActiveHz(Math.Min(TargetHz, 60), nowMs);
    }

    public static void SetFpsOverride(int hz)
    {
        if (hz != 60 && hz != 120 && hz != 144 && hz != 240) hz = 0;
        userFpsOverride = hz;
        int nextHz = userFpsOverride > 0 ? userFpsOverride : detectedHz;
        TargetHz = nextHz;
        ApplyActiveHz(ecoMode ? Math.Min(TargetHz, 60) : TargetHz, clock.Elapsed.TotalSeconds * 1000.0);
    }

    static readonly List<Tw> active = new List<Tw>();
    static readonly List<SubEntry> subscribers = new List<SubEntry>();
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static System.Windows.Forms.Timer fallbackTimer;
    static bool idleHooked = false;
    static bool loopActive = false;
    static double lastStepMs = 0.0;
    static double nextFrameMs = 0.0;

    static bool fpsTrackingEnabled = false;
#if METROLIST_DEV
    static int fpsTrackingRefCount = 0;
#endif
    static double intervalMinFps = 9999.0;
    static double intervalWorstFrameMs = 0.0;
    static double intervalWorstOverrunMs = 0.0;
    static double intervalWorstOverrunFrameMs = 0.0;
    static readonly double[] fpsStamps = new double[256];
    static int fpsHead = 0;
    static int fpsCount = 0;

    public static bool FpsTrackingEnabled
    {
        get { return fpsTrackingEnabled; }
        set
        {
            fpsTrackingEnabled = value;
            if (!value)
            {
                fpsCount = 0;
                fpsHead = 0;
                MeasuredFps = 0.0;
                MeasuredFrameMs = 0.0;
                WorstFrameMs = 0.0;
                WorstOverrunMs = 0.0;
                intervalMinFps = 9999.0;
                intervalWorstFrameMs = 0.0;
                intervalWorstOverrunMs = 0.0;
                intervalWorstOverrunFrameMs = 0.0;
            }
        }
    }

#if METROLIST_DEV
    public static void AcquireFpsTracking()
    {
        fpsTrackingRefCount++;
        if (fpsTrackingRefCount == 1)
            FpsTrackingEnabled = true;
    }

    public static void ReleaseFpsTracking()
    {
        if (fpsTrackingRefCount > 0) fpsTrackingRefCount--;
        if (fpsTrackingRefCount == 0)
            FpsTrackingEnabled = false;
    }

    public static void ConsumeIntervalStats(out double minFps, out double worstMs)
    {
        double ov, ovFrame;
        ConsumeIntervalStats(out minFps, out worstMs, out ov, out ovFrame);
    }

    public static void ConsumeIntervalStats(out double minFps, out double worstMs, out double worstOverrunMs, out double worstOverrunFrameMs)
    {
        minFps = intervalMinFps < 9000.0 ? intervalMinFps : 0.0;
        worstMs = intervalWorstFrameMs;
        worstOverrunMs = intervalWorstOverrunMs;
        worstOverrunFrameMs = intervalWorstOverrunFrameMs;
        intervalMinFps = 9999.0;
        intervalWorstFrameMs = 0.0;
        intervalWorstOverrunMs = 0.0;
        intervalWorstOverrunFrameMs = 0.0;
    }
#endif

    public static double MeasuredFps { get; private set; }
    public static double MeasuredFrameMs { get; private set; }
    public static double WorstFrameMs { get; private set; }
    public static double WorstOverrunMs { get; private set; }

    static int DetectRefreshHz(string deviceName)
    {
        try
        {
            DEVMODE dm = new DEVMODE();
            dm.dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE));
            if (EnumDisplaySettings(deviceName, -1, ref dm))
            {
                int hz = (int)dm.dmDisplayFrequency;
                if (hz >= 50 && hz <= 240) return hz;
                if (hz > 240) return 240;
            }
        }
        catch { }
        return 144;
    }

    public static void RefreshTargetHz(Control host)
    {
        string dev = null;
        try
        {
            if (host != null && !host.IsDisposed)
                dev = Screen.FromControl(host).DeviceName;
        }
        catch { dev = null; }
        detectedHz = DetectRefreshHz(dev);
        int hz = userFpsOverride > 0 ? userFpsOverride : detectedHz;
        TargetHz = hz;
        double nowMs = clock.Elapsed.TotalSeconds * 1000.0;
        if (!ecoMode)
            ApplyActiveHz(TargetHz, nowMs);
        else if (activeTargetHz > Math.Min(TargetHz, 60))
            ApplyActiveHz(Math.Min(TargetHz, 60), nowMs);
    }

    static void DisableTimerResolutionThrottling()
    {
        if (powerThrottlingDisabled) return;
        powerThrottlingDisabled = true;
        try
        {
            PROCESS_POWER_THROTTLING_STATE info = new PROCESS_POWER_THROTTLING_STATE();
            info.Version = 1u;
            info.ControlMask = 4u; // PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION
            info.StateMask = 0u;
            SetProcessInformation(GetCurrentProcess(), 4, ref info, Marshal.SizeOf(typeof(PROCESS_POWER_THROTTLING_STATE)));
        }
        catch { }
    }

    public static float Linear(float t) { return t; }
    public static float Out(float t) { float u = 1f - t; return 1f - u * u * u; }
    public static float OutQuart(float t) { float u = 1f - t; float u2 = u * u; return 1f - u2 * u2; }
    public static float InOut(float t)
    {
        return t < 0.5f ? 4f * t * t * t : 1f - (float)Math.Pow(-2f * t + 2f, 3) / 2f;
    }

    public static bool SpringStep(ref float x, ref float v, float target, float damping, float omega, float dt, float eps)
    {
        if (x == target && v == 0f) return false;
        int sub = dt > 0.016f ? 2 : 1;
        float h = dt / sub;
        for (int s = 0; s < sub; s++)
        {
            float force = omega * omega * (target - x) - 2f * damping * omega * v;
            v += force * h;
            x += v * h;
        }
        if (Math.Abs(target - x) < eps && Math.Abs(v) < eps * 8f)
        {
            x = target;
            v = 0f;
        }
        return true;
    }

    public static string K(object owner, string name)
    {
        return RuntimeHelpers.GetHashCode(owner) + ":" + name;
    }

    static void EnsureHighResTimer()
    {
        if (highResTimerTried) return;
        highResTimerTried = true;
        try
        {
            highResTimer = CreateWaitableTimerEx(IntPtr.Zero, null, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
        }
        catch
        {
            highResTimer = IntPtr.Zero;
        }
    }

    static void AcquireTimerPeriod()
    {
        if (!UsingHighResTimer && !timerPeriodActive)
        {
            try
            {
                if (timeBeginPeriod(1) == 0) timerPeriodActive = true;
            }
            catch { }
        }
    }

    static void ReleaseTimerPeriod()
    {
        if (timerPeriodActive)
        {
            timerPeriodActive = false;
            try { timeEndPeriod(1); } catch { }
        }
    }

    public static void Shutdown()
    {
        ReleaseTimerPeriod();
    }

    static void EnsureLoopHooks()
    {
        DisableTimerResolutionThrottling();
        EnsureHighResTimer();
        if (!idleHooked)
        {
            idleHooked = true;
            Application.Idle += OnAppIdle;
        }
        if (fallbackTimer == null)
        {
            fallbackTimer = new System.Windows.Forms.Timer();
            fallbackTimer.Interval = ComputeTimerInterval(activeTargetHz);
            fallbackTimer.Tick += OnFallbackTick;
        }
    }

    public static void WarmUp()
    {
        EnsureLoopHooks();
        float sx = 0f, sv = 0f;
        SpringStep(ref sx, ref sv, 1f, 0.85f, 18f, 0.016f, 0.001f);
        float e = Linear(0.5f) + Out(0.5f) + OutQuart(0.5f) + InOut(0.5f);
        if (e < -1f) ReleaseTimerPeriod();
    }

    public static void Subscribe(Func<float, bool> tick)
    {
        Subscribe(tick, RateTier.High);
    }

    public static void Subscribe(Func<float, bool> tick, RateTier tier)
    {
        if (tick == null) return;
        int found = -1;
        for (int i = 0; i < subscribers.Count; i++)
        {
            if (object.ReferenceEquals(subscribers[i].Tick, tick))
            {
                found = i;
                break;
            }
        }
        SubEntry entry = new SubEntry();
        entry.Tick = tick;
        entry.Tier = tier;
        if (found >= 0) subscribers[found] = entry;
        else subscribers.Add(entry);
        EnsureLoopHooks();
        Wake();
    }

    public static void Unsubscribe(Func<float, bool> tick)
    {
        if (tick == null) return;
        for (int i = subscribers.Count - 1; i >= 0; i--)
        {
            if (object.ReferenceEquals(subscribers[i].Tick, tick))
                subscribers.RemoveAt(i);
        }
    }

    public static void Wake()
    {
        EnsureLoopHooks();
        AcquireTimerPeriod();
        double nowMs = clock.Elapsed.TotalSeconds * 1000.0;
        if (!loopActive)
        {
            loopActive = true;
            lastStepMs = nowMs;
            nextFrameMs = nowMs;
        }
        if (fallbackTimer != null && !fallbackTimer.Enabled)
            fallbackTimer.Start();
    }

    public static void Cancel(string key)
    {
        for (int i = active.Count - 1; i >= 0; i--) if (active[i].Key == key) active.RemoveAt(i);
    }

    public static bool IsRunning(string key)
    {
        for (int i = 0; i < active.Count; i++)
            if (active[i].Key == key) return true;
        return false;
    }

    static int ClampInt(int v, int max)
    {
        if (max < 0) max = 0;
        return v < 0 ? 0 : (v > max ? max : v);
    }

    static float ClampFloat(float v, float max)
    {
        if (max < 0f) max = 0f;
        return v < 0f ? 0f : (v > max ? max : v);
    }

    public static bool SmoothScroll(Control owner, string name, int current, ref int target, float delta, int max, int ms, Action<int> apply)
    {
        if (owner == null || owner.IsDisposed || max <= 0) return false;
        string key = K(owner, name);
        if (!IsRunning(key)) target = current;
        target = ClampInt(target, max);
        int next = ClampInt((int)Math.Round(target + delta), max);
        if (next == target && next == current) return false;
        target = next;
        Run(key, current, target, ms > 0 ? ms : 200, OutQuart, delegate(float v)
        {
            if (owner.IsDisposed) { Cancel(key); return; }
            int iv = (int)Math.Round(v);
            if (iv < 0) iv = 0;
            if (apply != null) apply(iv);
        }, null);
        return true;
    }

    public static bool SmoothScrollF(Control owner, string name, float current, ref float target, float delta, float max, int ms, Action<float> apply)
    {
        if (owner == null || owner.IsDisposed || max <= 0f) return false;
        string key = K(owner, name);
        if (!IsRunning(key)) target = current;
        target = ClampFloat(target, max);
        float next = ClampFloat(target + delta, max);
        if (Math.Abs(next - target) < 0.01f && Math.Abs(next - current) < 0.01f) return false;
        target = next;
        Run(key, current, target, ms > 0 ? ms : 200, OutQuart, delegate(float v)
        {
            if (owner.IsDisposed) { Cancel(key); return; }
            float fv = v < 0f ? 0f : v;
            if (apply != null) apply(fv);
        }, null);
        return true;
    }

    public static void ResetScroll(object owner, string name, ref int current, ref int target)
    {
        if (owner != null) Cancel(K(owner, name));
        current = 0;
        target = 0;
    }

    public static void SetScrollDirect(object owner, string name, ref int current, ref int target, int value, int max)
    {
        if (owner != null) Cancel(K(owner, name));
        int v = ClampInt(value, max);
        current = v;
        target = v;
    }

    public static void SetScrollDirectF(object owner, string name, ref float current, ref float target, float value, float max)
    {
        if (owner != null) Cancel(K(owner, name));
        float v = ClampFloat(value, max);
        current = v;
        target = v;
    }

    public static void ClampScroll(object owner, string name, ref int current, ref int target, int max)
    {
        if (max < 0) max = 0;
        current = ClampInt(current, max);
        target = ClampInt(target, max);
        if (current == target && owner != null) Cancel(K(owner, name));
    }

    public static void ClampScrollF(object owner, string name, ref float current, ref float target, float max)
    {
        if (max < 0f) max = 0f;
        current = ClampFloat(current, max);
        target = ClampFloat(target, max);
        if (Math.Abs(current - target) < 0.01f && owner != null) Cancel(K(owner, name));
    }

    public static void Run(string key, float from, float to, int ms, Func<float, float> ease, Action<float> set, Action done)
    {
        Cancel(key);
        if (ms <= 0 || Math.Abs(from - to) < 0.0001f)
        {
            set(to);
            if (done != null) done();
            return;
        }
        Tw t = new Tw();
        t.Key = key; t.From = from; t.To = to; t.Ms = ms; t.Ease = ease; t.Set = set; t.Done = done;
        t.StartMs = clock.Elapsed.TotalSeconds * 1000.0;
        active.Add(t);
        Boost(450);
        Wake();
    }

    static void StepAndAdvance(double nowMs)
    {
        StepAll(nowMs);
        nextFrameMs += frameIntervalMs;
        if (nextFrameMs < nowMs - frameIntervalMs * 2.0)
            nextFrameMs = nowMs + frameIntervalMs;
    }

    static void OnFallbackTick(object sender, EventArgs e)
    {
        if (!loopActive)
        {
            if (fallbackTimer != null) fallbackTimer.Stop();
            return;
        }
        double nowMs = clock.Elapsed.TotalSeconds * 1000.0;
        if (nowMs >= nextFrameMs - 0.5)
            StepAndAdvance(nowMs);
    }

    public static void PumpIfDue()
    {
        if (!loopActive) return;
        double nowMs = clock.Elapsed.TotalSeconds * 1000.0;
        if (nowMs >= nextFrameMs - 0.5)
            StepAndAdvance(nowMs);
    }

    static void OnAppIdle(object sender, EventArgs e)
    {
        if (!loopActive) return;
        NativeMsg msg;
        while (loopActive && !PeekMessage(out msg, IntPtr.Zero, 0, 0, 0))
        {
            double nowMs = clock.Elapsed.TotalSeconds * 1000.0;
            double waitMs = nextFrameMs - nowMs;
            bool interactiveBurst = active.Count > 0 || frameRequestedHigh || nowMs < boostUntilMs;
            if (highResTimer != IntPtr.Zero && waitMs > (ecoMode ? 0.85 : 0.45))
            {
                double lead = ecoMode ? 0.15 : (interactiveBurst ? 0.25 : 0.10);
                double sleepMs = waitMs - lead;
                if (sleepMs < 0.2) sleepMs = 0.2;
                long due100ns = -(long)(sleepMs * 10000.0);
                if (SetWaitableTimer(highResTimer, ref due100ns, 0, IntPtr.Zero, IntPtr.Zero, false))
                {
                    uint capMs = (uint)Math.Max(2, (int)Math.Ceiling(waitMs) + 2);
                    MsgWaitForMultipleObjects(1u, ref highResTimer, false, capMs, QS_ALLINPUT);
                    continue;
                }
            }
            if (ecoMode)
            {
                if (waitMs > 2.2)
                    return;
                if (waitMs > 0.15)
                {
                    Thread.Sleep(1);
                    continue;
                }
            }
            else
            {
                if (activeTargetHz <= 30 && waitMs > 4.0)
                    return;
                if (waitMs > 1.5)
                {
                    Thread.Sleep(1);
                    continue;
                }
                if (waitMs > 0.12)
                {
                    if (interactiveBurst && waitMs <= 0.45) Thread.SpinWait(32);
                    else if (waitMs > 0.25) Thread.Sleep(0);
                    continue;
                }
            }
            StepAndAdvance(nowMs);
        }
    }

    static void StepAll(double nowMs)
    {
        if (fpsTrackingEnabled)
        {
            fpsStamps[fpsHead] = nowMs;
            fpsHead = (fpsHead + 1) & 255;
            if (fpsCount < 256) fpsCount++;

            double windowCutoff = nowMs - 500.0;
            double rateCutoff = Math.Max(windowCutoff, lastRateChangeMs);
            int valid = 0;
            double firstTs = 0.0;
            double prevTs = 0.0;
            double worst = 0.0;
            bool usedRateWindow = false;
            for (int pass = 0; pass < 2; pass++)
            {
                double cutoff = pass == 0 ? rateCutoff : windowCutoff;
                valid = 0;
                firstTs = 0.0;
                prevTs = 0.0;
                worst = 0.0;
                for (int i = 0; i < fpsCount; i++)
                {
                    int idx = (fpsHead - fpsCount + i + 256) & 255;
                    double ts = fpsStamps[idx];
                    if (ts < cutoff) continue;
                    if (valid == 0) firstTs = ts;
                    else
                    {
                        double d = ts - prevTs;
                        if (d > worst) worst = d;
                    }
                    prevTs = ts;
                    valid++;
                }
                if (valid >= 2) { usedRateWindow = (pass == 0); break; }
                if (cutoff == windowCutoff) { usedRateWindow = true; break; }
            }
            if (valid >= 2)
            {
                double spanMs = prevTs - firstTs;
                if (spanMs > 0.5)
                {
                    MeasuredFps = (valid - 1) * 1000.0 / spanMs;
                    MeasuredFrameMs = spanMs / (valid - 1);
                    WorstFrameMs = worst;
                    double overrun = usedRateWindow ? Math.Max(0.0, worst - frameIntervalMs) : 0.0;
                    WorstOverrunMs = overrun;
                    if (usedRateWindow)
                    {
                        if (MeasuredFps > 0.5 && MeasuredFps < intervalMinFps)
                            intervalMinFps = MeasuredFps;
                        if (worst > intervalWorstFrameMs)
                            intervalWorstFrameMs = worst;
                        if (overrun > intervalWorstOverrunMs)
                        {
                            intervalWorstOverrunMs = overrun;
                            intervalWorstOverrunFrameMs = worst;
                        }
                    }
                }
            }
        }

        float dt = lastStepMs > 0.0 ? (float)((nowMs - lastStepMs) / 1000.0) : (float)(frameIntervalMs / 1000.0);
        float maxDt = Math.Min(0.15f, Math.Max(0.05f, (float)(frameIntervalMs * 1.5 / 1000.0)));
        if (dt < 0.0005f) dt = 0.0005f;
        if (dt > maxDt) dt = maxDt;
        lastStepMs = nowMs;

        frameRequestedHigh = false;
        frameRequestedMedium = false;
        if (active.Count > 0)
        {
            List<Tw> snap = new List<Tw>(active);
            foreach (Tw t in snap)
            {
                if (!active.Contains(t)) continue;
                float p = Math.Min(1f, (float)((nowMs - t.StartMs) / t.Ms));
                try { t.Set(t.From + (t.To - t.From) * t.Ease(p)); } catch { active.Remove(t); continue; }
                if (p >= 1f)
                {
                    active.Remove(t);
                    try { if (t.Done != null) t.Done(); } catch { }
                }
            }
        }

        bool anyRealSubActive = false;
        RateTier highestTier = active.Count > 0 ? RateTier.High : RateTier.Ambient;
        if (subscribers.Count > 0)
        {
            List<SubEntry> subSnap = new List<SubEntry>(subscribers);
            foreach (SubEntry sub in subSnap)
            {
                try
                {
                    if (sub.Tick(dt) && sub.Tier != RateTier.Observer)
                    {
                        anyRealSubActive = true;
                        if ((int)sub.Tier > (int)highestTier)
                            highestTier = sub.Tier;
                    }
                }
                catch { }
            }
        }

        if (frameRequestedHigh || nowMs < boostUntilMs)
            highestTier = RateTier.High;

        if (active.Count == 0 && !anyRealSubActive)
        {
            loopActive = false;
            if (fallbackTimer != null && fallbackTimer.Enabled) fallbackTimer.Stop();
            ReleaseTimerPeriod();
            fpsCount = 0;
            fpsHead = 0;
            MeasuredFps = 0.0;
            MeasuredFrameMs = 0.0;
            WorstFrameMs = 0.0;
            WorstOverrunMs = 0.0;
            Action idleCb = OnLoopBecameIdle;
            if (idleCb != null) { try { idleCb(); } catch { } }
        }
        else if (ecoMode)
        {
            int desiredHz = highestTier == RateTier.High
                ? Math.Min(TargetHz, 60)
                : (frameRequestedMedium ? Math.Min(TargetHz, 30) : Math.Min(TargetHz, 20));
            ApplyActiveHz(desiredHz, nowMs);
        }
        else
        {
            int desiredHz = highestTier == RateTier.High
                ? TargetHz
                : (frameRequestedMedium ? Math.Min(TargetHz, 60) : Math.Min(TargetHz, 30));
            ApplyActiveHz(desiredHz, nowMs);
        }
    }
}

sealed class AnimMorph
{
    readonly Control owner;
    readonly string key;
    readonly Action onFrame;
    int activeIdx = -1;
    float amt = 0f;

    public AnimMorph(Control owner, string tag, Action onFrame)
    {
        this.owner = owner;
        this.key = Anim.K(owner, tag);
        this.onFrame = onFrame;
    }

    public int ActiveIndex { get { return activeIdx; } }
    public float ValueFor(int idx) { return activeIdx == idx ? amt : 0f; }
    public int QuantizedFor(int idx) { float v = ValueFor(idx); return v > 0.01f ? Math.Max(1, (int)Math.Round(v * 32f)) : 0; }

    public void Press(int idx, int ms = 180)
    {
        if (idx < 0) return;
        if (activeIdx != idx) { activeIdx = idx; amt = 0f; }
        RunTo(1f, ms, Anim.Out);
    }

    public void Release(int ms = 280) { if (activeIdx >= 0) RunTo(0f, ms, Anim.InOut); }
    public void Pause() { Anim.Cancel(key); }
    public void Remap(int nextIdx) { if (nextIdx >= 0) activeIdx = nextIdx; else Cancel(); }
    public void Cancel() { Anim.Cancel(key); activeIdx = -1; amt = 0f; }

    void RunTo(float target, int ms, Func<float, float> ease)
    {
        Anim.Run(key, amt, target, ms, ease,
            delegate(float v) { if (owner != null && owner.IsDisposed) { Anim.Cancel(key); return; } amt = v; if (onFrame != null) onFrame(); },
            delegate { if (owner != null && owner.IsDisposed) return; amt = target; if (target <= 0.001f) { amt = 0f; activeIdx = -1; } if (onFrame != null) onFrame(); });
    }
}
