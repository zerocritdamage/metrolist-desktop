using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

sealed class WindowsMediaControls : IDisposable
{
    public Action OnPlay;
    public Action OnPause;
    public Action OnStop;
    public Action OnNext;
    public Action OnPrev;
    public Action<double> OnSeekSeconds;

    static readonly Guid IID_IUnknown = new Guid("00000000-0000-0000-c000-000000000046");
    static readonly Guid IID_IAgileObject = new Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90");
    static readonly Guid IID_ISystemMediaTransportControlsInterop = new Guid("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a");
    static readonly Guid IID_ISystemMediaTransportControls = new Guid("99fa3ff4-1742-42a6-902e-087d41f965ec");
    static readonly Guid IID_ISystemMediaTransportControls2 = new Guid("ea98d2f6-7f3c-4af2-a586-72889808efb1");
    static readonly Guid IID_ISystemMediaTransportControlsDisplayUpdater = new Guid("8abbc53e-fa55-4ecf-ad8e-c984e5dd1550");
    static readonly Guid IID_IMusicDisplayProperties = new Guid("6bbf0c59-d0a0-4d26-92a0-f978e1d18e7b");
    static readonly Guid IID_IMusicDisplayProperties2 = new Guid("00368462-97d3-44b9-b00f-008afcefaf18");
    static readonly Guid IID_ISystemMediaTransportControlsButtonPressedEventArgs = new Guid("b7f47116-a56f-4dc8-9e11-92031f4a87c2");
    static readonly Guid IID_IPlaybackPositionChangeRequestedEventArgs = new Guid("b4493f88-eb28-4961-9c14-335e44f3e125");
    static readonly Guid IID_ISystemMediaTransportControlsTimelineProperties = new Guid("5125316a-c3a2-475b-8507-93534dc88f15");
    static readonly Guid IID_IRandomAccessStreamReferenceStatics = new Guid("857309dc-3fbf-4e7d-986f-ef3b1a07a964");
    static readonly Guid IID_IRandomAccessStream = new Guid("905a0fe1-bc53-11df-8c49-001e4fc686da");
    static readonly Guid IID_ButtonPressedHandler = new Guid("0557e996-7b23-5bae-aa81-ea0d671143a4");
    static readonly Guid IID_PlaybackPosChangedHandler = new Guid("44e34f15-bdc0-50a7-ace4-39e91fb753f1");

    const int HotkeyIdNext = 0x7A01;
    const int HotkeyIdPrev = 0x7A02;
    const int HotkeyIdStop = 0x7A03;
    const int HotkeyIdPlayPause = 0x7A04;
    const uint ModNoRepeat = 0x4000;
    const uint VkNext = 0xB0;
    const uint VkPrev = 0xB1;
    const uint VkStop = 0xB2;
    const uint VkPlayPause = 0xB3;
    const int WmHotkey = 0x0312;

    [DllImport("combase.dll", ExactSpelling = true)]
    static extern int WindowsCreateString([MarshalAs(UnmanagedType.LPWStr)] string sourceString, uint length, out IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll", ExactSpelling = true)]
    static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);

    [DllImport("combase.dll", ExactSpelling = true)]
    static extern int RoActivateInstance(IntPtr activatableClassId, out IntPtr instance);

    [DllImport("ole32.dll", ExactSpelling = true)]
    static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport("ole32.dll", ExactSpelling = true)]
    static extern void CoUninitialize();

    [DllImport("shlwapi.dll", ExactSpelling = true)]
    static extern IntPtr SHCreateMemStream(byte[] pInit, uint cbInit);

    [DllImport("shcore.dll", ExactSpelling = true)]
    static extern int CreateRandomAccessStreamOverStream(IntPtr stream, int options, ref Guid riid, out IntPtr ppv);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnGetForWindow(IntPtr self, IntPtr hwnd, ref Guid riid, out IntPtr result);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnPutInt32(IntPtr self, int val);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnPutBool(IntPtr self, byte val);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnPutHString(IntPtr self, IntPtr hstr);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnPutTimeSpan(IntPtr self, long ticks);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnPutIntPtr(IntPtr self, IntPtr ptr);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnGetIntPtr(IntPtr self, out IntPtr ptr);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnGetInt32(IntPtr self, out int val);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnGetInt64(IntPtr self, out long val);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnCallVoid(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnAddEvent(IntPtr self, IntPtr handler, out long token);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnRemoveEvent(IntPtr self, long token);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnCreateFromStream(IntPtr self, IntPtr ras, out IntPtr streamRef);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnComQi(IntPtr self, ref Guid riid, out IntPtr ppv);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate uint FnComAddRefRelease(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int FnEventInvoke(IntPtr self, IntPtr sender, IntPtr args);

    sealed class AgileEventSink
    {
        static readonly object SinkLock = new object();
        static readonly Dictionary<IntPtr, AgileEventSink> ActiveSinks = new Dictionary<IntPtr, AgileEventSink>();

        public IntPtr ObjPtr;
        public IntPtr VtblPtr;
        public Guid HandlerIid;
        public int RefCount;
        public Action<IntPtr> Callback;
        public volatile bool Disposed;

        FnComQi fnQi;
        FnComAddRefRelease fnAddRef;
        FnComAddRefRelease fnRelease;
        FnEventInvoke fnInvoke;

        public static AgileEventSink Create(Guid iid, Action<IntPtr> callback)
        {
            AgileEventSink sink = new AgileEventSink();
            sink.HandlerIid = iid;
            sink.Callback = callback;
            sink.RefCount = 1;

            sink.fnQi = sink.OnQueryInterface;
            sink.fnAddRef = sink.OnAddRef;
            sink.fnRelease = sink.OnRelease;
            sink.fnInvoke = sink.OnInvoke;

            int ptrSz = IntPtr.Size;
            sink.VtblPtr = Marshal.AllocHGlobal(ptrSz * 4);
            Marshal.WriteIntPtr(sink.VtblPtr, 0 * ptrSz, Marshal.GetFunctionPointerForDelegate(sink.fnQi));
            Marshal.WriteIntPtr(sink.VtblPtr, 1 * ptrSz, Marshal.GetFunctionPointerForDelegate(sink.fnAddRef));
            Marshal.WriteIntPtr(sink.VtblPtr, 2 * ptrSz, Marshal.GetFunctionPointerForDelegate(sink.fnRelease));
            Marshal.WriteIntPtr(sink.VtblPtr, 3 * ptrSz, Marshal.GetFunctionPointerForDelegate(sink.fnInvoke));

            sink.ObjPtr = Marshal.AllocHGlobal(ptrSz);
            Marshal.WriteIntPtr(sink.ObjPtr, sink.VtblPtr);

            lock (SinkLock)
                ActiveSinks[sink.ObjPtr] = sink;

            return sink;
        }

        public void ReleaseOwner()
        {
            Disposed = true;
            Callback = null;
            OnRelease(ObjPtr);
        }

        int OnQueryInterface(IntPtr self, ref Guid riid, out IntPtr ppv)
        {
            if (riid == IID_IUnknown || riid == IID_IAgileObject || riid == HandlerIid)
            {
                Interlocked.Increment(ref RefCount);
                ppv = self;
                return 0;
            }
            ppv = IntPtr.Zero;
            return unchecked((int)0x80004002);
        }

        uint OnAddRef(IntPtr self)
        {
            return (uint)Interlocked.Increment(ref RefCount);
        }

        uint OnRelease(IntPtr self)
        {
            int c = Interlocked.Decrement(ref RefCount);
            if (c <= 0)
            {
                lock (SinkLock)
                {
                    if (!ActiveSinks.Remove(ObjPtr)) return 0;
                }
                try
                {
                    if (ObjPtr != IntPtr.Zero) Marshal.FreeHGlobal(ObjPtr);
                    if (VtblPtr != IntPtr.Zero) Marshal.FreeHGlobal(VtblPtr);
                }
                catch { }
                ObjPtr = IntPtr.Zero;
                VtblPtr = IntPtr.Zero;
                return 0;
            }
            return (uint)c;
        }

        int OnInvoke(IntPtr self, IntPtr sender, IntPtr args)
        {
            Action<IntPtr> cb = Callback;
            if (!Disposed && cb != null)
            {
                try { cb(args); }
                catch { }
            }
            return 0;
        }
    }

    readonly object comLock = new object();
    Control host;
    IntPtr attachedHwnd;
    bool enabled = true;
    bool disposed;

    IntPtr smtc;
    IntPtr smtc2;
    IntPtr updater;
    IntPtr musicProps;
    IntPtr musicProps2;
    long buttonPressedToken;
    long posChangeToken;
    AgileEventSink buttonSink;
    AgileEventSink posSink;

    bool fallbackHotkeys;
    IntPtr hotkeyHwnd;

    string lastPlaySig = "";
    string lastMetaSig = "";
    string lastArtSig = "";
    int artGen;
    double lastTimelinePos = -100;
    double lastTimelineDur = -100;
    int lastTimelineTick;
    string lastError = "";

    public bool IsSmtcActive
    {
        get { lock (comLock) return enabled && !disposed && smtc != IntPtr.Zero; }
    }

    public bool IsFallbackHotkeysActive
    {
        get { lock (comLock) return enabled && !disposed && fallbackHotkeys; }
    }

    public bool Enabled
    {
        get { lock (comLock) return enabled; }
    }

    public string LastError
    {
        get { lock (comLock) return lastError; }
    }

    public void Attach(Control hostControl, bool isEnabled)
    {
        lock (comLock)
        {
            if (disposed) return;
            host = hostControl;
            enabled = isEnabled;
            IntPtr hwnd = (hostControl != null && hostControl.IsHandleCreated) ? hostControl.Handle : IntPtr.Zero;
            if (hwnd == IntPtr.Zero) return;

            if (!enabled)
            {
                UnregisterHotkeysLocked();
                if (smtc != IntPtr.Zero) SetSmtcEnabledLocked(false);
                attachedHwnd = hwnd;
                return;
            }

            if (attachedHwnd == hwnd && (smtc != IntPtr.Zero || fallbackHotkeys))
                return;

            ReleaseSmtcLocked();
            UnregisterHotkeysLocked();
            attachedHwnd = hwnd;

            if (!TryInitSmtcLocked(hwnd))
                RegisterHotkeysLocked(hwnd);
        }
    }

    public void SetEnabled(bool isEnabled)
    {
        lock (comLock)
        {
            if (disposed || enabled == isEnabled) return;
            enabled = isEnabled;
            if (!enabled)
            {
                UnregisterHotkeysLocked();
                if (smtc != IntPtr.Zero)
                {
                    CallPutInt32(smtc, 7, 0); // MediaPlaybackStatus.Closed
                    SetSmtcEnabledLocked(false);
                }
                lastPlaySig = "";
                lastMetaSig = "";
                lastArtSig = "";
                artGen++;
            }
            else
            {
                IntPtr hwnd = (host != null && !host.IsDisposed && host.IsHandleCreated) ? host.Handle : attachedHwnd;
                if (hwnd != IntPtr.Zero)
                {
                    if (smtc == IntPtr.Zero)
                    {
                        if (!TryInitSmtcLocked(hwnd))
                            RegisterHotkeysLocked(hwnd);
                    }
                    else
                    {
                        SetSmtcEnabledLocked(true);
                    }
                }
            }
        }
    }

    public void UpdatePlayback(bool hasTrack, bool playing, bool canPrev, bool canNext)
    {
        lock (comLock)
        {
            if (disposed || !enabled || smtc == IntPtr.Zero) return;
            string sig = string.Concat(hasTrack ? "1" : "0", playing ? "1" : "0", canPrev ? "1" : "0", canNext ? "1" : "0");
            if (string.Equals(sig, lastPlaySig, StringComparison.Ordinal)) return;
            lastPlaySig = sig;

            try
            {
                CallPutBool(smtc, 11, (byte)(hasTrack ? 1 : 0)); // IsEnabled
                CallPutBool(smtc, 13, (byte)(hasTrack ? 1 : 0)); // IsPlayEnabled
                CallPutBool(smtc, 15, (byte)(hasTrack ? 1 : 0)); // IsStopEnabled
                CallPutBool(smtc, 17, (byte)(hasTrack ? 1 : 0)); // IsPauseEnabled
                CallPutBool(smtc, 25, (byte)(hasTrack && canPrev ? 1 : 0)); // IsPreviousEnabled
                CallPutBool(smtc, 27, (byte)(hasTrack && canNext ? 1 : 0)); // IsNextEnabled
                int status = !hasTrack ? 0 : (playing ? 3 : 4); // Closed / Playing / Paused
                CallPutInt32(smtc, 7, status);
            }
            catch (Exception ex) { lastError = ex.Message; }
        }
    }

    public void UpdateMetadata(string srcKey, string title, string artist, string album)
    {
        lock (comLock)
        {
            if (disposed || !enabled || updater == IntPtr.Zero) return;
            string cleanTitle = title ?? "";
            string cleanArtist = artist ?? "";
            string cleanAlbum = album ?? "";
            string sig = string.Concat(srcKey ?? "", "|", cleanTitle, "|", cleanArtist, "|", cleanAlbum);
            if (string.Equals(sig, lastMetaSig, StringComparison.Ordinal)) return;
            lastMetaSig = sig;

            try
            {
                if (string.IsNullOrEmpty(srcKey) && string.IsNullOrEmpty(cleanTitle))
                {
                    CallVoid(updater, 16); // ClearAll resets Type to Unknown
                    CallVoid(updater, 17); // Update
                    Util.SafeReleaseCom(ref musicProps2);
                    Util.SafeReleaseCom(ref musicProps);
                    return;
                }
                if (!EnsureMusicPropsLocked()) return;
                PutHString(musicProps, 7, cleanTitle);
                PutHString(musicProps, 11, cleanArtist);
                if (musicProps2 != IntPtr.Zero)
                    PutHString(musicProps2, 7, cleanAlbum);
                CallVoid(updater, 17); // Update
            }
            catch (Exception ex) { lastError = ex.Message; }
        }
    }

    public void UpdateArtwork(string srcKey, Bitmap art)
    {
        Bitmap snap = null;
        int myGen;
        lock (comLock)
        {
            if (disposed || !enabled || updater == IntPtr.Zero) return;
            string key = srcKey ?? "";
            int hash = art != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(art) : 0;
            string sig = key + "|" + hash.ToString();
            if (string.Equals(sig, lastArtSig, StringComparison.Ordinal)) return;
            lastArtSig = sig;
            myGen = ++artGen;

            if (art == null)
            {
                try
                {
                    CallPutIntPtr(updater, 11, IntPtr.Zero); // Thumbnail = null
                    CallVoid(updater, 17); // Update
                }
                catch (Exception ex) { lastError = ex.Message; }
                return;
            }

            try
            {
                int side = Math.Min(256, Math.Max(64, Math.Max(art.Width, art.Height)));
                snap = new Bitmap(side, side, PixelFormat.Format24bppRgb);
                using (Graphics g = Graphics.FromImage(snap))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawImage(art, new Rectangle(0, 0, side, side));
                }
            }
            catch { if (snap != null) { snap.Dispose(); snap = null; } return; }
        }

        ThreadPool.QueueUserWorkItem(delegate
        {
            byte[] pngBytes = null;
            try
            {
                using (snap)
                using (MemoryStream ms = new MemoryStream())
                {
                    snap.Save(ms, ImageFormat.Png);
                    pngBytes = ms.ToArray();
                }
            }
            catch { pngBytes = null; }

            if (pngBytes == null || pngBytes.Length == 0) return;

            int initHr = CoInitializeEx(IntPtr.Zero, 0);
            try
            {
                IntPtr memStream = IntPtr.Zero;
                IntPtr ras = IntPtr.Zero;
                IntPtr refStatics = IntPtr.Zero;
                IntPtr streamRef = IntPtr.Zero;
                try
                {
                    memStream = SHCreateMemStream(pngBytes, (uint)pngBytes.Length);
                    if (memStream == IntPtr.Zero) return;

                    Guid rasIid = IID_IRandomAccessStream;
                    if (CreateRandomAccessStreamOverStream(memStream, 0, ref rasIid, out ras) != 0 || ras == IntPtr.Zero)
                        return;

                    refStatics = ActivateFactory("Windows.Storage.Streams.RandomAccessStreamReference", IID_IRandomAccessStreamReferenceStatics);
                    if (refStatics == IntPtr.Zero) return;

                    FnCreateFromStream fnCreate = Util.ComSlot<FnCreateFromStream>(refStatics, 8);
                    if (fnCreate(refStatics, ras, out streamRef) != 0 || streamRef == IntPtr.Zero)
                        return;

                    lock (comLock)
                    {
                        if (disposed || !enabled || updater == IntPtr.Zero || myGen != artGen) return;
                        CallPutIntPtr(updater, 11, streamRef);
                        CallVoid(updater, 17);
                    }
                }
                catch (Exception ex)
                {
                    lock (comLock) { lastError = ex.Message; }
                }
                finally
                {
                    Util.SafeReleaseCom(ref streamRef);
                    Util.SafeReleaseCom(ref refStatics);
                    Util.SafeReleaseCom(ref ras);
                    Util.SafeReleaseCom(ref memStream);
                }
            }
            finally
            {
                if (initHr == 0 || initHr == 1) CoUninitialize();
            }
        });
    }

    public void UpdateTimeline(double positionSec, double durationSec, bool force)
    {
        lock (comLock)
        {
            if (disposed || !enabled || smtc2 == IntPtr.Zero) return;
            int now = Environment.TickCount;
            if (!force && lastTimelineTick != 0 && unchecked(now - lastTimelineTick) < 4000
                && Math.Abs(durationSec - lastTimelineDur) < 0.5 && Math.Abs(positionSec - lastTimelinePos) < 2.5)
                return;

            lastTimelineTick = now;
            lastTimelinePos = positionSec;
            lastTimelineDur = durationSec;

            IntPtr props = IntPtr.Zero;
            try
            {
                props = ActivateInstance("Windows.Media.SystemMediaTransportControlsTimelineProperties");
                if (props == IntPtr.Zero) return;

                double safeDur = durationSec > 0 ? durationSec : 0;
                double safePos = Math.Max(0, positionSec);
                if (safeDur > 0 && safePos > safeDur) safePos = safeDur;
                long durTicks = (long)Math.Round(safeDur * 10000000.0);
                long posTicks = (long)Math.Round(safePos * 10000000.0);

                CallPutTimeSpan(props, 7, 0);        // StartTime
                CallPutTimeSpan(props, 9, durTicks); // EndTime
                CallPutTimeSpan(props, 11, 0);       // MinSeekTime
                CallPutTimeSpan(props, 13, durTicks);// MaxSeekTime
                CallPutTimeSpan(props, 15, posTicks);// Position

                FnPutIntPtr fnUpdateTl = Util.ComSlot<FnPutIntPtr>(smtc2, 12);
                fnUpdateTl(smtc2, props);
            }
            catch (Exception ex) { lastError = ex.Message; }
            finally { Util.SafeReleaseCom(ref props); }
        }
    }

    public bool HandleWndProc(ref Message m)
    {
        if (m.Msg != WmHotkey) return false;
        int id = m.WParam.ToInt32();
        if (id == HotkeyIdPlayPause)
        {
            Dispatch(delegate
            {
                bool isPlaying = false;
                lock (comLock) { isPlaying = (lastPlaySig.Length >= 2 && lastPlaySig[1] == '1'); }
                Action act = isPlaying ? OnPause : OnPlay;
                if (act != null) act();
                else if (OnPlay != null) OnPlay();
            });
            return true;
        }
        if (id == HotkeyIdNext) { Dispatch(delegate { if (OnNext != null) OnNext(); }); return true; }
        if (id == HotkeyIdPrev) { Dispatch(delegate { if (OnPrev != null) OnPrev(); }); return true; }
        if (id == HotkeyIdStop) { Dispatch(delegate { if (OnStop != null) OnStop(); }); return true; }
        return false;
    }

    public void Dispose()
    {
        lock (comLock)
        {
            if (disposed) return;
            disposed = true;
            enabled = false;
            artGen++;
            UnregisterHotkeysLocked();
            ReleaseSmtcLocked();
            host = null;
        }
    }

    bool TryInitSmtcLocked(IntPtr hwnd)
    {
        IntPtr interop = IntPtr.Zero;
        try
        {
            interop = ActivateFactory("Windows.Media.SystemMediaTransportControls", IID_ISystemMediaTransportControlsInterop);
            if (interop == IntPtr.Zero) return false;

            FnGetForWindow fnGet = Util.ComSlot<FnGetForWindow>(interop, 6);
            Guid smtcIid = IID_ISystemMediaTransportControls;
            int hr = fnGet(interop, hwnd, ref smtcIid, out smtc);
            if (hr != 0 || smtc == IntPtr.Zero) { smtc = IntPtr.Zero; return false; }

            FnGetIntPtr fnUpd = Util.ComSlot<FnGetIntPtr>(smtc, 8);
            if (fnUpd(smtc, out updater) != 0 || updater == IntPtr.Zero)
            {
                ReleaseSmtcLocked();
                return false;
            }

            if (!EnsureMusicPropsLocked())
            {
                ReleaseSmtcLocked();
                return false;
            }

            Guid smtc2Iid = IID_ISystemMediaTransportControls2;
            if (Marshal.QueryInterface(smtc, ref smtc2Iid, out smtc2) != 0)
                smtc2 = IntPtr.Zero;

            buttonSink = AgileEventSink.Create(IID_ButtonPressedHandler, HandleButtonPressed);
            FnAddEvent fnAddBtn = Util.ComSlot<FnAddEvent>(smtc, 32);
            if (fnAddBtn(smtc, buttonSink.ObjPtr, out buttonPressedToken) != 0)
            {
                buttonSink.ReleaseOwner();
                buttonSink = null;
                buttonPressedToken = 0;
            }

            if (smtc2 != IntPtr.Zero)
            {
                posSink = AgileEventSink.Create(IID_PlaybackPosChangedHandler, HandlePositionRequested);
                FnAddEvent fnAddPos = Util.ComSlot<FnAddEvent>(smtc2, 13);
                if (fnAddPos(smtc2, posSink.ObjPtr, out posChangeToken) != 0)
                {
                    posSink.ReleaseOwner();
                    posSink = null;
                    posChangeToken = 0;
                }
            }

            SetSmtcEnabledLocked(true);
            lastError = "";
            return true;
        }
        catch (Exception ex)
        {
            lastError = ex.Message;
            ReleaseSmtcLocked();
            return false;
        }
        finally
        {
            Util.SafeReleaseCom(ref interop);
        }
    }

    bool EnsureMusicPropsLocked()
    {
        if (updater == IntPtr.Zero) return false;
        CallPutInt32(updater, 7, 1); // MediaPlaybackType.Music required before MusicProperties
        if (musicProps != IntPtr.Zero) return true;
        FnGetIntPtr fnProps = Util.ComSlot<FnGetIntPtr>(updater, 12);
        if (fnProps(updater, out musicProps) != 0 || musicProps == IntPtr.Zero)
        {
            musicProps = IntPtr.Zero;
            return false;
        }
        Guid mp2Iid = IID_IMusicDisplayProperties2;
        if (Marshal.QueryInterface(musicProps, ref mp2Iid, out musicProps2) != 0)
            musicProps2 = IntPtr.Zero;
        return true;
    }

    void SetSmtcEnabledLocked(bool on)
    {
        if (smtc == IntPtr.Zero) return;
        try { CallPutBool(smtc, 11, (byte)(on ? 1 : 0)); }
        catch { }
    }

    void ReleaseSmtcLocked()
    {
        if (smtc != IntPtr.Zero && buttonPressedToken != 0)
        {
            try { Util.ComSlot<FnRemoveEvent>(smtc, 33)(smtc, buttonPressedToken); }
            catch { }
            buttonPressedToken = 0;
        }
        if (smtc2 != IntPtr.Zero && posChangeToken != 0)
        {
            try { Util.ComSlot<FnRemoveEvent>(smtc2, 14)(smtc2, posChangeToken); }
            catch { }
            posChangeToken = 0;
        }
        if (buttonSink != null) { buttonSink.ReleaseOwner(); buttonSink = null; }
        if (posSink != null) { posSink.ReleaseOwner(); posSink = null; }
        if (smtc != IntPtr.Zero) SetSmtcEnabledLocked(false);

        Util.SafeReleaseCom(ref musicProps2);
        Util.SafeReleaseCom(ref musicProps);
        Util.SafeReleaseCom(ref updater);
        Util.SafeReleaseCom(ref smtc2);
        Util.SafeReleaseCom(ref smtc);
    }

    void RegisterHotkeysLocked(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || fallbackHotkeys) return;
        bool any = false;
        if (Util.RegisterHotKey(hwnd, HotkeyIdPlayPause, ModNoRepeat, VkPlayPause)) any = true;
        if (Util.RegisterHotKey(hwnd, HotkeyIdNext, ModNoRepeat, VkNext)) any = true;
        if (Util.RegisterHotKey(hwnd, HotkeyIdPrev, ModNoRepeat, VkPrev)) any = true;
        if (Util.RegisterHotKey(hwnd, HotkeyIdStop, ModNoRepeat, VkStop)) any = true;
        fallbackHotkeys = any;
        hotkeyHwnd = any ? hwnd : IntPtr.Zero;
    }

    void UnregisterHotkeysLocked()
    {
        if (!fallbackHotkeys || hotkeyHwnd == IntPtr.Zero) { fallbackHotkeys = false; hotkeyHwnd = IntPtr.Zero; return; }
        try { Util.UnregisterHotKey(hotkeyHwnd, HotkeyIdPlayPause); } catch { }
        try { Util.UnregisterHotKey(hotkeyHwnd, HotkeyIdNext); } catch { }
        try { Util.UnregisterHotKey(hotkeyHwnd, HotkeyIdPrev); } catch { }
        try { Util.UnregisterHotKey(hotkeyHwnd, HotkeyIdStop); } catch { }
        fallbackHotkeys = false;
        hotkeyHwnd = IntPtr.Zero;
    }

    void HandleButtonPressed(IntPtr argsPtr)
    {
        if (argsPtr == IntPtr.Zero) return;
        IntPtr typed = IntPtr.Zero;
        try
        {
            Guid iid = IID_ISystemMediaTransportControlsButtonPressedEventArgs;
            if (Marshal.QueryInterface(argsPtr, ref iid, out typed) != 0 || typed == IntPtr.Zero) return;
            int btn;
            if (Util.ComSlot<FnGetInt32>(typed, 6)(typed, out btn) != 0) return;

            Dispatch(delegate
            {
                if (btn == 0 && OnPlay != null) OnPlay();
                else if (btn == 1 && OnPause != null) OnPause();
                else if (btn == 2 && OnStop != null) OnStop();
                else if (btn == 6 && OnNext != null) OnNext();
                else if (btn == 7 && OnPrev != null) OnPrev();
            });
        }
        catch { }
        finally { Util.SafeReleaseCom(ref typed); }
    }

    void HandlePositionRequested(IntPtr argsPtr)
    {
        if (argsPtr == IntPtr.Zero) return;
        IntPtr typed = IntPtr.Zero;
        try
        {
            Guid iid = IID_IPlaybackPositionChangeRequestedEventArgs;
            if (Marshal.QueryInterface(argsPtr, ref iid, out typed) != 0 || typed == IntPtr.Zero) return;
            long ticks;
            if (Util.ComSlot<FnGetInt64>(typed, 6)(typed, out ticks) != 0) return;
            double sec = Math.Max(0.0, ticks / 10000000.0);
            Dispatch(delegate { if (OnSeekSeconds != null) OnSeekSeconds(sec); });
        }
        catch { }
        finally { Util.SafeReleaseCom(ref typed); }
    }

    void Dispatch(Action action)
    {
        Control c;
        lock (comLock) { if (disposed) return; c = host; }
        if (c == null || c.IsDisposed || !c.IsHandleCreated) return;
        try
        {
            c.BeginInvoke(new Action(delegate
            {
                if (!c.IsDisposed && !disposed && action != null) action();
            }));
        }
        catch { }
    }

    static void CallPutInt32(IntPtr comObj, int slot, int val) { Util.ComSlot<FnPutInt32>(comObj, slot)(comObj, val); }
    static void CallPutBool(IntPtr comObj, int slot, byte val) { Util.ComSlot<FnPutBool>(comObj, slot)(comObj, val); }
    static void CallPutIntPtr(IntPtr comObj, int slot, IntPtr val) { Util.ComSlot<FnPutIntPtr>(comObj, slot)(comObj, val); }
    static void CallPutTimeSpan(IntPtr comObj, int slot, long ticks) { Util.ComSlot<FnPutTimeSpan>(comObj, slot)(comObj, ticks); }
    static void CallVoid(IntPtr comObj, int slot) { Util.ComSlot<FnCallVoid>(comObj, slot)(comObj); }

    static void PutHString(IntPtr comObj, int slot, string text)
    {
        IntPtr hs = IntPtr.Zero;
        try
        {
            string s = text ?? "";
            if (WindowsCreateString(s, (uint)s.Length, out hs) == 0)
                Util.ComSlot<FnPutHString>(comObj, slot)(comObj, hs);
        }
        finally
        {
            if (hs != IntPtr.Zero) WindowsDeleteString(hs);
        }
    }

    static IntPtr ActivateFactory(string className, Guid iid)
    {
        IntPtr hs = IntPtr.Zero;
        try
        {
            if (WindowsCreateString(className, (uint)className.Length, out hs) != 0) return IntPtr.Zero;
            IntPtr factory;
            return (RoGetActivationFactory(hs, ref iid, out factory) == 0) ? factory : IntPtr.Zero;
        }
        finally
        {
            if (hs != IntPtr.Zero) WindowsDeleteString(hs);
        }
    }

    static IntPtr ActivateInstance(string className)
    {
        IntPtr hs = IntPtr.Zero;
        try
        {
            if (WindowsCreateString(className, (uint)className.Length, out hs) != 0) return IntPtr.Zero;
            IntPtr inst;
            return (RoActivateInstance(hs, out inst) == 0) ? inst : IntPtr.Zero;
        }
        finally
        {
            if (hs != IntPtr.Zero) WindowsDeleteString(hs);
        }
    }

}
