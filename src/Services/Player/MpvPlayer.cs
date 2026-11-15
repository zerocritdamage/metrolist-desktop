using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// ===============================================================
//  Native libmpv player engine for Metrolist.
//  Talks directly to mpv-2.dll via P/Invoke (CallingConvention.Cdecl).
//  Supports audio DSP: 10-band Equalizer, Audio Normalization, Skip Silence,
//  Tempo / Playback Speed, and Pitch Shifting.
// ===============================================================
class MpvPlayer : IDisposable
{
    private const string MpvDll = "mpv-2.dll";

    private const int MPV_FORMAT_NONE = 0;
    private const int MPV_FORMAT_STRING = 1;
    private const int MPV_FORMAT_OSD_STRING = 2;
    private const int MPV_FORMAT_FLAG = 3;
    private const int MPV_FORMAT_INT64 = 4;
    private const int MPV_FORMAT_DOUBLE = 5;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool SetDllDirectory(string lpPathName);

    [DllImport(MpvDll, EntryPoint = "mpv_create", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mpv_create();

    [DllImport(MpvDll, EntryPoint = "mpv_initialize", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_initialize(IntPtr ctx);

    [DllImport(MpvDll, EntryPoint = "mpv_terminate_destroy", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mpv_terminate_destroy(IntPtr ctx);

    [DllImport(MpvDll, EntryPoint = "mpv_command", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_command(IntPtr ctx, IntPtr[] args);

    [DllImport(MpvDll, EntryPoint = "mpv_set_option_string", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_set_option_string(IntPtr ctx, byte[] name, byte[] data);

    [DllImport(MpvDll, EntryPoint = "mpv_set_property_string", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_set_property_string(IntPtr ctx, byte[] name, byte[] data);

    [DllImport(MpvDll, EntryPoint = "mpv_get_property_string", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mpv_get_property_string(IntPtr ctx, byte[] name);

    [DllImport(MpvDll, EntryPoint = "mpv_get_property", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_get_property_double(IntPtr ctx, byte[] name, int format, out double data);

    [DllImport(MpvDll, EntryPoint = "mpv_get_property", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_get_property_flag(IntPtr ctx, byte[] name, int format, out int data);

    [DllImport(MpvDll, EntryPoint = "mpv_free", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mpv_free(IntPtr data);

    [DllImport(MpvDll, EntryPoint = "mpv_wait_event", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mpv_wait_event(IntPtr ctx, double timeout);

    [DllImport(MpvDll, EntryPoint = "mpv_event_name", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mpv_event_name(int event_id);

    [StructLayout(LayoutKind.Sequential)]
    private struct mpv_event
    {
        public int event_id;
        public int error;
        public ulong reply_userdata;
        public IntPtr data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct mpv_event_end_file
    {
        public int reason;
        public int error;
        public long playlist_entry_id;
        public long playlist_insert_id;
        public int playlist_insert_num_entries;
    }

    // Global DSP state shared by all MpvPlayer instances
    public static double PlaybackSpeed = 1.0;
    public static int PitchSemitones = 0;
    public static bool NormalizeAudio = false;
    public static bool SkipSilence = false;
    public static bool EqEnabled = false;
    public static readonly int[] EqFreqs = new int[] { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
    public static readonly double[] EqBands = new double[10];
    public static string EqPresetName = "Flat";

    public class Ctl
    {
        readonly MpvPlayer p;
        public Ctl(MpvPlayer p) { this.p = p; }
        public void play() { p.Play(); }
        public void pause() { p.Pause(); }
        public void stop() { p.Stop(); }
        public double currentPosition
        {
            get { return p.Position; }
            set { p.Seek(value); }
        }
    }

    public class Set
    {
        readonly MpvPlayer p;
        public Set(MpvPlayer p) { this.p = p; }
        public bool autoStart { get { return true; } set { } }
        public int volume { get { return p.Volume; } set { p.SetVolume(value); } }
        public bool mute { get { return p.Mute; } set { p.SetMute(value); } }
    }

    public class Media
    {
        readonly MpvPlayer p;
        public Media(MpvPlayer p) { this.p = p; }
        public double duration { get { return p.Length; } }
    }

    public readonly Ctl controls;
    public readonly Set settings;
    public readonly Media currentMedia;

    private IntPtr _handle = IntPtr.Zero;
    private bool _isDisposed = false;
    private Thread _eventThread;
    private volatile bool _loading = false;
    private volatile bool _loaded = false;
    private volatile bool _failed = false;
    private volatile bool _eof = false;
    private volatile bool _paused = true;
    private volatile bool _coreIdle = false;
    private volatile bool _idleActive = true;
    private double _lastPos = 0;
    private double _lastDur = 0;
    private int _volume = 80;
    private bool _mute = false;
    private string _url = "";

    static MpvPlayer()
    {
        EnsureDllDirectory();
    }

    private static string[] GetDllSearchPaths()
    {
        string exeDir = AppDomain.CurrentDomain.BaseDirectory;
        return new string[]
        {
            MainForm.AppDir(),
            Path.GetFullPath(Path.Combine(exeDir, "..\\lib")),
            exeDir,
            Path.Combine(exeDir, "lib"),
            Path.Combine(exeDir, "bin")
        };
    }

    private static void EnsureDllDirectory()
    {
        try
        {
            foreach (string dir in GetDllSearchPaths())
            {
                if (Directory.Exists(dir) &&
                    (File.Exists(Path.Combine(dir, MpvDll)) || File.Exists(Path.Combine(dir, "libmpv-2.dll"))))
                {
                    SetDllDirectory(dir);
                    break;
                }
            }
        }
        catch { }
    }

    public static bool HasDll()
    {
        return Find() != null;
    }

    public static string Find()
    {
        try
        {
            foreach (string dir in GetDllSearchPaths())
            {
                if (!Directory.Exists(dir)) continue;
                string p1 = Path.Combine(dir, MpvDll);
                if (File.Exists(p1)) return p1;
                string p2 = Path.Combine(dir, "libmpv-2.dll");
                if (File.Exists(p2)) return p2;
            }
        }
        catch { }
        return null;
    }

    public MpvPlayer() : this(80) { }

    public MpvPlayer(int volume)
    {
        controls = new Ctl(this);
        settings = new Set(this);
        currentMedia = new Media(this);
        _volume = volume;
        Initialize();
    }

    public MpvPlayer(string exe, int volume, string binDir) : this(volume) { }

    private void Initialize()
    {
        EnsureDllDirectory();
        _handle = mpv_create();
        if (_handle == IntPtr.Zero)
        {
            throw new InvalidOperationException("Failed to create libmpv instance. mpv-2.dll was not found or could not be loaded.");
        }

        SetOptionString("vo", "null");
        SetOptionString("audio-display", "no");
        SetOptionString("ytdl", "no");
        SetOptionString("audio-client-name", "Metrolist");
        SetOptionString("user-agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36");
        SetOptionString("demuxer-max-bytes", "48MiB");
        SetOptionString("demuxer-readahead-secs", "60");
        SetOptionString("audio-pitch-correction", "yes");

        int status = mpv_initialize(_handle);
        if (status < 0)
        {
            mpv_terminate_destroy(_handle);
            _handle = IntPtr.Zero;
            throw new InvalidOperationException("mpv_initialize failed with error code: " + status);
        }

        SetVolume(_volume);
        ApplyDsp();

        _eventThread = new Thread(EventLoop);
        _eventThread.IsBackground = true;
        _eventThread.Start();
    }

    public void ApplyDsp()
    {
        if (_handle == IntPtr.Zero || _isDisposed) return;
        try
        {
            double spd = Math.Max(0.25, Math.Min(2.0, PlaybackSpeed));
            double pitchMul = Math.Pow(2.0, PitchSemitones / 12.0);
            SetPropertyString("audio-pitch-correction", "yes");
            SetPropertyString("speed", spd.ToString("0.000", CultureInfo.InvariantCulture));
            try
            {
                SetPropertyString("pitch", pitchMul.ToString("0.0000", CultureInfo.InvariantCulture));
            }
            catch { }

            List<string> filters = new List<string>();
            if (NormalizeAudio)
            {
                filters.Add("lavfi=[dynaudnorm=f=150:g=15:p=0.90]");
            }
            if (SkipSilence)
            {
                filters.Add("lavfi=[silenceremove=start_periods=1:stop_periods=-1:stop_threshold=-50dB:stop_duration=0.4]");
            }
            if (EqEnabled)
            {
                for (int i = 0; i < EqFreqs.Length && i < EqBands.Length; i++)
                {
                    double g = EqBands[i];
                    if (Math.Abs(g) > 0.05)
                    {
                        filters.Add(string.Format(CultureInfo.InvariantCulture, "lavfi=[equalizer=f={0}:width_type=o:w=1.2:g={1:0.0}]", EqFreqs[i], g));
                    }
                }
            }
            string afChain = filters.Count > 0 ? string.Join(",", filters.ToArray()) : "";
            SetPropertyString("af", afChain);
        }
        catch { }
    }

    public bool Alive
    {
        get { return _handle != IntPtr.Zero && !_isDisposed; }
    }

    public bool Loaded { get { return _loaded; } }
    public bool Failed { get { return _failed; } }

    public double Position
    {
        get
        {
            if (_handle == IntPtr.Zero || _isDisposed) return 0;
            double val = 0;
            if (mpv_get_property_double(_handle, ToUtf8Bytes("time-pos"), MPV_FORMAT_DOUBLE, out val) >= 0)
            {
                if (!double.IsNaN(val) && !double.IsInfinity(val) && val >= 0) _lastPos = val;
            }
            return _lastPos;
        }
    }

    public double Length
    {
        get
        {
            if (_handle == IntPtr.Zero || _isDisposed) return 0;
            double val = 0;
            if (mpv_get_property_double(_handle, ToUtf8Bytes("duration"), MPV_FORMAT_DOUBLE, out val) >= 0)
            {
                if (!double.IsNaN(val) && !double.IsInfinity(val) && val > 0) _lastDur = val;
            }
            return _lastDur;
        }
    }

    public string URL
    {
        get { return _url; }
        set
        {
            _url = value ?? "";
            LoadFile(_url, "replace");
        }
    }

    public int Volume
    {
        get { return _volume; }
        set { SetVolume(value); }
    }

    public bool Mute
    {
        get { return _mute; }
        set { SetMute(value); }
    }

    public int playState
    {
        get
        {
            if (_handle == IntPtr.Zero || _isDisposed) return 1;
            if (_failed) return 1;
            if (_eof) return 8;

            int idleFlag = 0;
            if (mpv_get_property_flag(_handle, ToUtf8Bytes("idle-active"), MPV_FORMAT_FLAG, out idleFlag) >= 0)
                _idleActive = idleFlag != 0;

            int coreIdleFlag = 0;
            if (mpv_get_property_flag(_handle, ToUtf8Bytes("core-idle"), MPV_FORMAT_FLAG, out coreIdleFlag) >= 0)
                _coreIdle = coreIdleFlag != 0;

            if (_loading && !_loaded)
            {
                if (Position > 0 || Length > 0 || !_idleActive)
                {
                    _loaded = true;
                    _loading = false;
                }
                else
                {
                    return 9;
                }
            }

            if (!_loaded && _idleActive) return 1;
            if (IsPaused()) return 2;
            if (_coreIdle && Position <= 0) return 6;

            return 3;
        }
    }

    public void LoadFile(string pathOrUrl, string mode = "replace")
    {
        EnsureHandle();
        _url = pathOrUrl ?? "";
        _loading = true;
        _loaded = false;
        _failed = false;
        _eof = false;
        _paused = false;
        _lastPos = 0;
        _lastDur = 0;

        SetPropertyString("pause", "no");
        ApplyDsp();
        IntPtr pCmd = Utf8StringToPtr("loadfile");
        IntPtr pPath = Utf8StringToPtr(_url);
        IntPtr pMode = Utf8StringToPtr(mode);
        try
        {
            IntPtr[] args = new IntPtr[] { pCmd, pPath, pMode, IntPtr.Zero };
            int status = mpv_command(_handle, args);
            if (status < 0)
            {
                _failed = true;
                _loading = false;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(pCmd);
            Marshal.FreeHGlobal(pPath);
            Marshal.FreeHGlobal(pMode);
        }
    }

    public void LoadPaused(string pathOrUrl)
    {
        EnsureHandle();
        _url = pathOrUrl ?? "";
        _loading = true;
        _loaded = false;
        _failed = false;
        _eof = false;
        _paused = true;
        _lastPos = 0;
        _lastDur = 0;

        SetPropertyString("pause", "yes");
        ApplyDsp();
        IntPtr pCmd = Utf8StringToPtr("loadfile");
        IntPtr pPath = Utf8StringToPtr(_url);
        IntPtr pMode = Utf8StringToPtr("replace");
        try
        {
            IntPtr[] args = new IntPtr[] { pCmd, pPath, pMode, IntPtr.Zero };
            int status = mpv_command(_handle, args);
            if (status < 0)
            {
                _failed = true;
                _loading = false;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(pCmd);
            Marshal.FreeHGlobal(pPath);
            Marshal.FreeHGlobal(pMode);
        }
    }

    public void Play()
    {
        EnsureHandle();
        _paused = false;
        SetPropertyString("pause", "no");
    }

    public void Pause()
    {
        EnsureHandle();
        _paused = true;
        SetPropertyString("pause", "yes");
    }

    public void TogglePause()
    {
        bool paused = IsPaused();
        if (paused) Play(); else Pause();
    }

    public bool IsPaused()
    {
        if (_handle == IntPtr.Zero || _isDisposed) return true;
        int flag = 0;
        int status = mpv_get_property_flag(_handle, ToUtf8Bytes("pause"), MPV_FORMAT_FLAG, out flag);
        if (status >= 0) return flag != 0;
        return _paused;
    }

    public void Stop()
    {
        if (_handle == IntPtr.Zero || _isDisposed) return;
        _loaded = false;
        _loading = false;
        _eof = false;
        _paused = true;

        IntPtr pCmd = Utf8StringToPtr("stop");
        try
        {
            IntPtr[] args = new IntPtr[] { pCmd, IntPtr.Zero };
            mpv_command(_handle, args);
        }
        catch { }
        finally
        {
            Marshal.FreeHGlobal(pCmd);
        }
    }

    public void Seek(double seconds)
    {
        EnsureHandle();
        IntPtr pCmd = Utf8StringToPtr("seek");
        IntPtr pPos = Utf8StringToPtr(seconds.ToString(CultureInfo.InvariantCulture));
        IntPtr pMode = Utf8StringToPtr("absolute");
        try
        {
            IntPtr[] args = new IntPtr[] { pCmd, pPos, pMode, IntPtr.Zero };
            mpv_command(_handle, args);
            _lastPos = seconds;
        }
        finally
        {
            Marshal.FreeHGlobal(pCmd);
            Marshal.FreeHGlobal(pPos);
            Marshal.FreeHGlobal(pMode);
        }
    }

    public void SetVolume(int volume)
    {
        EnsureHandle();
        if (volume < 0) volume = 0;
        if (volume > 100) volume = 100;
        _volume = volume;
        SetPropertyString("volume", volume.ToString(CultureInfo.InvariantCulture));
    }

    public void SetMute(bool mute)
    {
        EnsureHandle();
        _mute = mute;
        SetPropertyString("mute", mute ? "yes" : "no");
    }

    private void SetOptionString(string name, string value)
    {
        byte[] nameBytes = ToUtf8Bytes(name);
        byte[] valueBytes = ToUtf8Bytes(value);
        mpv_set_option_string(_handle, nameBytes, valueBytes);
    }

    private void SetPropertyString(string name, string value)
    {
        byte[] nameBytes = ToUtf8Bytes(name);
        byte[] valueBytes = ToUtf8Bytes(value);
        mpv_set_property_string(_handle, nameBytes, valueBytes);
    }

    private void EventLoop()
    {
        while (!_isDisposed && _handle != IntPtr.Zero)
        {
            try
            {
                IntPtr pEv = mpv_wait_event(_handle, 0.2);
                if (pEv == IntPtr.Zero) continue;

                mpv_event ev = (mpv_event)Marshal.PtrToStructure(pEv, typeof(mpv_event));
                if (ev.event_id == 0) continue;

                if (ev.event_id == 1)
                {
                    break;
                }
                else if (ev.event_id == 6)
                {
                    _loading = true;
                    _failed = false;
                    _eof = false;
                }
                else if (ev.event_id == 8)
                {
                    _loaded = true;
                    _loading = false;
                    _eof = false;
                    _failed = false;
                    if (!_paused) SetPropertyString("pause", "no");
                }
                else if (ev.event_id == 7)
                {
                    if (ev.data != IntPtr.Zero)
                    {
                        mpv_event_end_file ef = (mpv_event_end_file)Marshal.PtrToStructure(ev.data, typeof(mpv_event_end_file));
                        if (ef.reason == 0)
                        {
                            _eof = true;
                            _loaded = false;
                            _loading = false;
                        }
                        else if (ef.reason == 4)
                        {
                            _failed = true;
                            _loaded = false;
                            _loading = false;
                        }
                    }
                }
            }
            catch
            {
                break;
            }
        }
    }

    private static byte[] ToUtf8Bytes(string str)
    {
        if (str == null) return new byte[] { 0 };
        byte[] bytes = Encoding.UTF8.GetBytes(str);
        byte[] result = new byte[bytes.Length + 1];
        Array.Copy(bytes, result, bytes.Length);
        result[bytes.Length] = 0;
        return result;
    }

    private static IntPtr Utf8StringToPtr(string str)
    {
        byte[] bytes = ToUtf8Bytes(str);
        IntPtr ptr = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, ptr, bytes.Length);
        return ptr;
    }

    private void EnsureHandle()
    {
        if (_handle == IntPtr.Zero || _isDisposed)
        {
            throw new ObjectDisposedException("MpvPlayer", "libmpv instance has been disposed or was not initialized.");
        }
    }

    public void Dispose()
    {
        if (!_isDisposed)
        {
            _isDisposed = true;
            if (_handle != IntPtr.Zero)
            {
                IntPtr h = _handle;
                _handle = IntPtr.Zero;
                try { mpv_terminate_destroy(h); } catch { }
            }
        }
        GC.SuppressFinalize(this);
    }

    ~MpvPlayer()
    {
        Dispose();
    }
}
