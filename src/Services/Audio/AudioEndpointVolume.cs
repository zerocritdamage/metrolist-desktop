using System;
using System.Runtime.InteropServices;
using System.Threading;

// Zero-dependency Windows Core Audio (MMDevice + IAudioEndpointVolume) interop
// so Bit-Perfect WASAPI Exclusive mode can control the physical hardware volume
// while keeping libmpv's software audio pipeline untouched at 100%.
static class AudioEndpointVolume
{
    const int ClsCtxAll = 0x17;
    const int DataFlowRender = 0;
    const int RoleMultimedia = 1;
    const int DeviceStateActive = 1;

    static readonly Guid ClsidMMDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
    static readonly Guid IidIAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IMMDeviceCollection ppDevices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);

        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out uint pcDevices);

        [PreserveSig]
        int Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);

        [PreserveSig]
        int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);

        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(IntPtr pNotify);

        [PreserveSig]
        int UnregisterControlChangeNotify(IntPtr pNotify);

        [PreserveSig]
        int GetChannelCount(out uint pnChannelCount);

        [PreserveSig]
        int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);

        [PreserveSig]
        int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);

        [PreserveSig]
        int GetMasterVolumeLevel(out float pfLevelDB);

        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float pfLevel);

        [PreserveSig]
        int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);

        [PreserveSig]
        int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);

        [PreserveSig]
        int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);

        [PreserveSig]
        int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);

        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);

        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }

    static readonly object workerLock = new object();
    static Thread workerThread;
    static bool workerStarted = false;
    static volatile bool workerStop = false;
    static bool hasPendingVolume = false;
    static int pendingVolume = 80;
    static bool pendingUnmute = false;
    static bool hasPendingMute = false;
    static bool pendingMute = false;
    static bool hasPendingQuery = false;
    static Action<int, bool> pendingQueryCallback = null;
    static bool cacheInvalidateRequested = false;
    static string pendingDevice = "auto";
    static int lastWriteTick = 0;

    // Worker-owned COM endpoint cache (touched exclusively on workerThread)
    static IMMDeviceEnumerator cachedEnum;
    static IMMDevice cachedDev;
    static IAudioEndpointVolume cachedEp;
    static string cachedDevKey;

    static IMMDevice ResolveRenderDevice(IMMDeviceEnumerator enumerator, string mpvAudioDevice)
    {
        if (enumerator == null) return null;

        if (!string.IsNullOrEmpty(mpvAudioDevice) &&
            mpvAudioDevice.StartsWith("wasapi/", StringComparison.OrdinalIgnoreCase))
        {
            string suffix = mpvAudioDevice.Substring(7).Trim();
            if (!string.IsNullOrEmpty(suffix))
            {
                IMMDeviceCollection col = null;
                try
                {
                    if (enumerator.EnumAudioEndpoints(DataFlowRender, DeviceStateActive, out col) == 0 && col != null)
                    {
                        uint count = 0;
                        if (col.GetCount(out count) == 0)
                        {
                            for (uint i = 0; i < count; i++)
                            {
                                IMMDevice cand = null;
                                if (col.Item(i, out cand) == 0 && cand != null)
                                {
                                    string id = null;
                                    try { cand.GetId(out id); } catch { }
                                    if (!string.IsNullOrEmpty(id) &&
                                        (string.Equals(id, suffix, StringComparison.OrdinalIgnoreCase) ||
                                         id.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
                                    {
                                        return cand;
                                    }
                                    ReleaseCom(cand);
                                }
                            }
                        }
                    }
                }
                catch { }
                finally { ReleaseCom(col); }
            }
        }

        IMMDevice defDev = null;
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(DataFlowRender, RoleMultimedia, out defDev) == 0)
                return defDev;
        }
        catch { ReleaseCom(defDev); }
        return null;
    }

    static bool WithEndpoint(string mpvAudioDevice, Func<IAudioEndpointVolume, bool> action)
    {
        IMMDeviceEnumerator enumerator = null;
        IMMDevice dev = null;
        object epObj = null;
        try
        {
            Type t = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator, false);
            if (t == null) return false;
            enumerator = Activator.CreateInstance(t) as IMMDeviceEnumerator;
            if (enumerator == null) return false;
            dev = ResolveRenderDevice(enumerator, mpvAudioDevice);
            if (dev == null) return false;
            Guid iid = IidIAudioEndpointVolume;
            if (dev.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out epObj) != 0 || epObj == null)
                return false;
            IAudioEndpointVolume ep = epObj as IAudioEndpointVolume;
            if (ep == null) return false;
            return action(ep);
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseCom(epObj);
            ReleaseCom(dev);
            ReleaseCom(enumerator);
        }
    }

    static void ReleaseCom(object obj)
    {
        if (obj != null)
        {
            try { Marshal.ReleaseComObject(obj); } catch { }
        }
    }

    static void ReleaseEndpointOnWorker(bool releaseEnumerator)
    {
        ReleaseCom(cachedEp);
        cachedEp = null;
        ReleaseCom(cachedDev);
        cachedDev = null;
        cachedDevKey = null;
        if (releaseEnumerator)
        {
            ReleaseCom(cachedEnum);
            cachedEnum = null;
        }
    }

    static IAudioEndpointVolume EnsureCachedEndpointOnWorker(string devKey)
    {
        string key = string.IsNullOrEmpty(devKey) ? "auto" : devKey;
        if (cachedEp != null && string.Equals(cachedDevKey, key, StringComparison.OrdinalIgnoreCase))
            return cachedEp;

        ReleaseEndpointOnWorker(false);
        try
        {
            if (cachedEnum == null)
            {
                Type t = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator, false);
                if (t == null) return null;
                cachedEnum = Activator.CreateInstance(t) as IMMDeviceEnumerator;
                if (cachedEnum == null) return null;
            }
            cachedDev = ResolveRenderDevice(cachedEnum, key);
            if (cachedDev == null)
            {
                ReleaseEndpointOnWorker(true);
                return null;
            }
            Guid iid = IidIAudioEndpointVolume;
            object epObj = null;
            if (cachedDev.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out epObj) != 0 || epObj == null)
            {
                ReleaseEndpointOnWorker(true);
                return null;
            }
            cachedEp = epObj as IAudioEndpointVolume;
            if (cachedEp == null)
            {
                ReleaseCom(epObj);
                ReleaseEndpointOnWorker(true);
                return null;
            }
            cachedDevKey = key;
            return cachedEp;
        }
        catch
        {
            ReleaseEndpointOnWorker(true);
            return null;
        }
    }

    static void EnsureWorkerLocked()
    {
        if (workerStarted && workerThread != null && workerThread.IsAlive)
            return;
        workerStop = false;
        workerStarted = true;
        workerThread = new Thread(WorkerLoop);
        workerThread.IsBackground = true;
        try { workerThread.SetApartmentState(ApartmentState.MTA); } catch { }
        workerThread.Start();
    }

    static void WorkerLoop()
    {
        try
        {
            while (true)
            {
                bool doInvalidate;
                bool doVol;
                int volVal;
                bool doUnmute;
                bool doMute;
                bool muteVal;
                bool doQuery;
                Action<int, bool> qCb;
                string devKey;

                lock (workerLock)
                {
                    while (!workerStop && !cacheInvalidateRequested && !hasPendingVolume && !hasPendingMute && !hasPendingQuery)
                        Monitor.Wait(workerLock);

                    if (workerStop)
                        return;

                    doInvalidate = cacheInvalidateRequested;
                    cacheInvalidateRequested = false;

                    doVol = hasPendingVolume;
                    volVal = pendingVolume;
                    doUnmute = pendingUnmute;
                    hasPendingVolume = false;
                    pendingUnmute = false;

                    doMute = hasPendingMute;
                    muteVal = pendingMute;
                    hasPendingMute = false;

                    doQuery = hasPendingQuery;
                    qCb = pendingQueryCallback;
                    hasPendingQuery = false;
                    pendingQueryCallback = null;

                    devKey = pendingDevice;
                }

                if (doInvalidate)
                    ReleaseEndpointOnWorker(true);

                if (doVol)
                {
                    float scalar = Math.Max(0, Math.Min(100, volVal)) / 100f;
                    bool applied = false;
                    for (int attempt = 0; attempt < 2 && !applied; attempt++)
                    {
                        try
                        {
                            IAudioEndpointVolume ep = EnsureCachedEndpointOnWorker(devKey);
                            if (ep == null) break;
                            Guid ctx = Guid.Empty;
                            int hr = ep.SetMasterVolumeLevelScalar(scalar, ref ctx);
                            if (hr == 0)
                            {
                                if (doUnmute)
                                    ep.SetMute(false, ref ctx);
                                applied = true;
                            }
                            else
                            {
                                ReleaseEndpointOnWorker(true);
                            }
                        }
                        catch
                        {
                            ReleaseEndpointOnWorker(true);
                        }
                    }
                }

                if (doMute)
                {
                    bool applied = false;
                    for (int attempt = 0; attempt < 2 && !applied; attempt++)
                    {
                        try
                        {
                            IAudioEndpointVolume ep = EnsureCachedEndpointOnWorker(devKey);
                            if (ep == null) break;
                            Guid ctx = Guid.Empty;
                            if (ep.SetMute(muteVal, ref ctx) == 0)
                                applied = true;
                            else
                                ReleaseEndpointOnWorker(true);
                        }
                        catch
                        {
                            ReleaseEndpointOnWorker(true);
                        }
                    }
                }

                if (doQuery && qCb != null)
                {
                    int pct = 80;
                    bool m = false;
                    bool got = false;
                    for (int attempt = 0; attempt < 2 && !got; attempt++)
                    {
                        try
                        {
                            IAudioEndpointVolume ep = EnsureCachedEndpointOnWorker(devKey);
                            if (ep == null) break;
                            float scalar = 0.8f;
                            if (ep.GetMasterVolumeLevelScalar(out scalar) == 0)
                            {
                                ep.GetMute(out m);
                                pct = Math.Max(0, Math.Min(100, (int)Math.Round(scalar * 100f)));
                                got = true;
                            }
                            else
                            {
                                ReleaseEndpointOnWorker(true);
                            }
                        }
                        catch
                        {
                            ReleaseEndpointOnWorker(true);
                        }
                    }
                    if (got)
                    {
                        try { qCb(pct, m); } catch { }
                    }
                }
            }
        }
        finally
        {
            ReleaseEndpointOnWorker(true);
            lock (workerLock) { workerStarted = false; }
        }
    }

    public static bool HasRecentWrite(int windowMs)
    {
        int t = Interlocked.CompareExchange(ref lastWriteTick, 0, 0);
        return t != 0 && unchecked(Environment.TickCount - t) < windowMs;
    }

    public static void SetVolumeAsync(string mpvAudioDevice, int percent, bool unmute)
    {
        int clamped = Math.Max(0, Math.Min(100, percent));
        lock (workerLock)
        {
            pendingDevice = string.IsNullOrEmpty(mpvAudioDevice) ? "auto" : mpvAudioDevice;
            pendingVolume = clamped;
            pendingUnmute = pendingUnmute || unmute;
            hasPendingVolume = true;
            Interlocked.Exchange(ref lastWriteTick, Environment.TickCount);
            EnsureWorkerLocked();
            Monitor.Pulse(workerLock);
        }
    }

    public static void SetMuteAsync(string mpvAudioDevice, bool muted)
    {
        lock (workerLock)
        {
            pendingDevice = string.IsNullOrEmpty(mpvAudioDevice) ? "auto" : mpvAudioDevice;
            pendingMute = muted;
            hasPendingMute = true;
            if (muted) pendingUnmute = false;
            Interlocked.Exchange(ref lastWriteTick, Environment.TickCount);
            EnsureWorkerLocked();
            Monitor.Pulse(workerLock);
        }
    }

    public static void QueryVolumeAsync(string mpvAudioDevice, Action<int, bool> onResult)
    {
        if (onResult == null) return;
        lock (workerLock)
        {
            pendingDevice = string.IsNullOrEmpty(mpvAudioDevice) ? "auto" : mpvAudioDevice;
            pendingQueryCallback = onResult;
            hasPendingQuery = true;
            EnsureWorkerLocked();
            Monitor.Pulse(workerLock);
        }
    }

    public static void InvalidateCache()
    {
        lock (workerLock)
        {
            if (!workerStarted) return;
            cacheInvalidateRequested = true;
            Monitor.Pulse(workerLock);
        }
    }

    public static void Shutdown()
    {
        Thread t = null;
        lock (workerLock)
        {
            workerStop = true;
            hasPendingVolume = false;
            hasPendingMute = false;
            hasPendingQuery = false;
            pendingQueryCallback = null;
            Monitor.PulseAll(workerLock);
            t = workerThread;
        }
        if (t != null && t.IsAlive && Thread.CurrentThread != t)
        {
            try { t.Join(300); } catch { }
        }
    }

    public static bool TryGetVolume(string mpvAudioDevice, out int percent, out bool muted)
    {
        int outPct = 80;
        bool outMute = false;
        bool ok = WithEndpoint(mpvAudioDevice, delegate(IAudioEndpointVolume ep)
        {
            float scalar = 0.8f;
            bool m = false;
            if (ep.GetMasterVolumeLevelScalar(out scalar) != 0) return false;
            ep.GetMute(out m);
            outPct = Math.Max(0, Math.Min(100, (int)Math.Round(scalar * 100f)));
            outMute = m;
            return true;
        });
        percent = outPct;
        muted = outMute;
        return ok;
    }

    public static bool TrySetVolume(string mpvAudioDevice, int percent)
    {
        int clamped = Math.Max(0, Math.Min(100, percent));
        float scalar = clamped / 100f;
        bool ok = WithEndpoint(mpvAudioDevice, delegate(IAudioEndpointVolume ep)
        {
            Guid ctx = Guid.Empty;
            return ep.SetMasterVolumeLevelScalar(scalar, ref ctx) == 0;
        });
        if (ok)
        {
            lock (workerLock)
            {
                hasPendingVolume = false;
                Interlocked.Exchange(ref lastWriteTick, Environment.TickCount);
            }
        }
        return ok;
    }
}
