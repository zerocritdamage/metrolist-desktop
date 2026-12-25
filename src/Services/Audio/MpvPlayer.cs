using System;
using System.Collections;
using System.Collections.Generic;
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
partial class MpvPlayer : IDisposable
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

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeLibrary(IntPtr hModule);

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

    [DllImport(MpvDll, EntryPoint = "mpv_free", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mpv_free(IntPtr data);

    [DllImport(MpvDll, EntryPoint = "mpv_get_property", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_get_property_double(IntPtr ctx, byte[] name, int format, out double data);

    [DllImport(MpvDll, EntryPoint = "mpv_get_property", CallingConvention = CallingConvention.Cdecl)]
    private static extern int mpv_get_property_flag(IntPtr ctx, byte[] name, int format, out int data);

    [DllImport(MpvDll, EntryPoint = "mpv_wait_event", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr mpv_wait_event(IntPtr ctx, double timeout);

    [DllImport(MpvDll, EntryPoint = "mpv_wakeup", CallingConvention = CallingConvention.Cdecl)]
    private static extern void mpv_wakeup(IntPtr ctx);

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
    public class MetroEqBand
    {
        public double Freq;
        public double Gain;
        public double Q;
        public bool Enabled;
        public MetroEqBand() { Q = 1.42; Enabled = true; }
        public MetroEqBand(double freq, double gain, double q, bool enabled)
        {
            Freq = freq; Gain = gain; Q = q; Enabled = enabled;
        }
        public MetroEqBand Clone() { return new MetroEqBand(Freq, Gain, Q, Enabled); }
    }

    public sealed class AudioOutputDevice
    {
        public string Name;
        public string Description;
    }

    public static string AudioDevice = "auto";
    public static bool BitPerfectMode = false;
    public static bool BitPerfectLockVolume = true;
    public static int ReplayGainMode = 0; // 0 = Off, 1 = Track, 2 = Album

    public static string ReplayGainOptionString()
    {
        return ReplayGainMode == 1 ? "track" : (ReplayGainMode == 2 ? "album" : "no");
    }

    public static double PlaybackSpeed = 1.0;
    public static double PitchSemitones = 0.0;
    public static bool KaraokeEnabled = false;
    public static double KaraokeLevel = 0.85; // 0.0..1.0 center-vocal dampening strength
    public static bool NormalizeAudio = false;
    public static bool SkipSilence = false;
    public static bool EqEnabled = false;
    public static double EqPreampDb = 0.0;
    public static readonly int[] EqFreqs = new int[] { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
    public static readonly double[] EqBands = new double[10];
    public static readonly int[] MetroDefaultFreqs = new int[] { 28, 56, 112, 224, 447, 893, 1782, 3557, 7096, 14158 };
    public static List<MetroEqBand> MetroBands = CreateDefaultMetroBands();
    public static string EqPresetName = "Flat";

    public static List<MetroEqBand> CreateDefaultMetroBands()
    {
        List<MetroEqBand> list = new List<MetroEqBand>();
        for (int i = 0; i < MetroDefaultFreqs.Length; i++)
            list.Add(new MetroEqBand(MetroDefaultFreqs[i], 0.0, 1.42, true));
        return list;
    }

    public static void ResetMetroBands()
    {
        MetroBands = CreateDefaultMetroBands();
        EqPreampDb = 0.0;
        for (int i = 0; i < EqBands.Length; i++) EqBands[i] = 0.0;
    }

    public static void SyncMetroToLegacyBands()
    {
        if (MetroBands == null) return;
        for (int i = 0; i < EqBands.Length; i++)
        {
            if (i < MetroBands.Count && MetroBands[i].Enabled)
                EqBands[i] = Math.Max(-12.0, Math.Min(12.0, MetroBands[i].Gain));
            else
                EqBands[i] = 0.0;
        }
    }

    public static void SyncLegacyBandsToMetro()
    {
        if (MetroBands == null || MetroBands.Count == 0)
            MetroBands = CreateDefaultMetroBands();
        for (int i = 0; i < EqBands.Length && i < MetroBands.Count; i++)
            MetroBands[i].Gain = EqBands[i];
    }

    private static readonly byte[] PropTimePos = Encoding.UTF8.GetBytes("time-pos\0");
    private static readonly byte[] PropDuration = Encoding.UTF8.GetBytes("duration\0");
    private static readonly byte[] PropIdleActive = Encoding.UTF8.GetBytes("idle-active\0");
    private static readonly byte[] PropCoreIdle = Encoding.UTF8.GetBytes("core-idle\0");
    private static readonly byte[] PropPause = Encoding.UTF8.GetBytes("pause\0");

    private IntPtr _handle = IntPtr.Zero;
    private volatile bool _isDisposed = false;
    private Thread _eventThread;
    private Thread _cmdThread;
    private readonly object _handleLock = new object();
    private readonly object _cmdLock = new object();
    private readonly Queue<Action> _cmdQueue = new Queue<Action>();
    private bool _cmdStop = false;
    private int _loadGen = 0;
    private int _seekGen = 0;
    private volatile bool _seekInFlight = false;
    private long _seekTargetBits = 0;
    private int _seekIssuedTick = 0;
    private string _lastDspKey = "";
    private volatile bool _loading = false;
    private volatile bool _loaded = false;
    private volatile bool _pendingNativeLoad = false;
    private volatile bool _failed = false;
    private volatile bool _eof = false;
    private volatile bool _paused = true;
    private volatile bool _coreIdle = false;
    private volatile bool _idleActive = true;
    private long _cachedPosBits = 0;
    private long _cachedDurBits = 0;
    private volatile int _cachedPlayState = 1;
    private double _lastPos = 0;
    private double _lastDur = 0;
    private int _durPollCount = 0;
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
            AppWindow.AppDir(),
            AppWindow.SharedRuntimeDir(),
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
        SetOptionString("vid", "no");
        SetOptionString("sub", "no");
        SetOptionString("audio-display", "no");
        SetOptionString("osc", "no");
        SetOptionString("load-scripts", "no");
        SetOptionString("ytdl", "no");
        SetOptionString("audio-client-name", "Metrolist");
        SetOptionString("ao", BitPerfectMode ? "wasapi" : "wasapi,auto");
        SetOptionString("gapless-audio", "yes");
        SetOptionString("audio-device", string.IsNullOrEmpty(AudioDevice) ? "auto" : AudioDevice);
        SetOptionString("audio-exclusive", BitPerfectMode ? "yes" : "no");
        SetOptionString("replaygain", BitPerfectMode ? "no" : ReplayGainOptionString());
        SetOptionString("user-agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36");
        SetOptionString("demuxer-max-bytes", "2MiB");
        SetOptionString("demuxer-max-back-bytes", "512KiB");
        SetOptionString("demuxer-readahead-secs", "10");
        SetOptionString("audio-pitch-correction", "yes");
        SetOptionString("ad-lavc-threads", "1");
        SetOptionString("vd-lavc-threads", "1");

        int status = mpv_initialize(_handle);
        if (status < 0)
        {
            mpv_terminate_destroy(_handle);
            _handle = IntPtr.Zero;
            throw new InvalidOperationException("mpv_initialize failed with error code: " + status);
        }

        SetVolumeNative(_volume);
        ApplyDspNative(true);

        _cmdThread = new Thread(CommandLoop);
        _cmdThread.IsBackground = true;
        _cmdThread.Start();

        _eventThread = new Thread(EventLoop);
        _eventThread.IsBackground = true;
        _eventThread.Start();
    }

#if METROLIST_DEV
    public static string ActiveDspSummary()
    {
        if (BitPerfectMode) return "Bit-Perfect (WASAPI Exclusive)";
        List<string> parts = new List<string>();
        if (EqEnabled) parts.Add("EQ");
        if (NormalizeAudio) parts.Add("Norm");
        if (KaraokeEnabled && KaraokeLevel > 0.005) parts.Add("Karaoke");
        if (SkipSilence) parts.Add("SkipSilence");
        if (ReplayGainMode == 1) parts.Add("RG-Track");
        else if (ReplayGainMode == 2) parts.Add("RG-Album");
        if (Math.Abs(PlaybackSpeed - 1.0) > 0.01) parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:0.##}x", PlaybackSpeed));
        if (Math.Abs(PitchSemitones) > 0.05) parts.Add(string.Format(CultureInfo.InvariantCulture, "{0:+0.#;-0.#;0}st", PitchSemitones));
        return parts.Count == 0 ? "Off" : string.Join(", ", parts.ToArray());
    }
#endif

    public static string BuildKaraokeFilter()
    {
        double s = Math.Max(0.0, Math.Min(1.0, KaraokeLevel));
        if (!KaraokeEnabled || s <= 0.005) return null;
        double dry = Math.Max(0.0, 1.0 - s);
        // Bass-preserving Mid-Side vocal reducer: keeps <170Hz kick/bass and stereo Side intact while attenuating center vocals
        return string.Format(CultureInfo.InvariantCulture,
            "lavfi=[aformat=channel_layouts=stereo,asplit=2[km][ks];[km]pan=mono|c0=0.5*c0+0.5*c1,asplit=2[klo][kfull];[klo]lowpass=f=170:poles=2,volume={0:0.###}[kb];[kfull]volume={1:0.###}[kv];[kb][kv]amix=inputs=2:normalize=0[kmout];[ks]pan=mono|c0=0.5*c0-0.5*c1[ksout];[kmout][ksout]amerge=inputs=2,pan=stereo|c0=c0+c1|c1=c0-c1]",
            s, dry);
    }

    private void EnqueueCommand(Action act)
    {
        if (act == null || _isDisposed || _handle == IntPtr.Zero) return;
        lock (_cmdLock)
        {
            if (_isDisposed || _cmdStop) return;
            _cmdQueue.Enqueue(act);
            Monitor.Pulse(_cmdLock);
        }
    }

    private void CommandLoop()
    {
        while (true)
        {
            Action act = null;
            lock (_cmdLock)
            {
                while (_cmdQueue.Count == 0 && !_cmdStop && !_isDisposed)
                    Monitor.Wait(_cmdLock);
                if ((_cmdStop || _isDisposed) && _cmdQueue.Count == 0)
                    return;
                act = _cmdQueue.Dequeue();
            }
            if (act != null && !_isDisposed)
            {
                try { act(); } catch { }
            }
        }
    }

    private string BuildDspKey(double spd, double pitchMul, string karaokeAf)
    {
        StringBuilder sb = new StringBuilder(160);
        sb.Append(BitPerfectMode ? '1' : '0').Append('|')
          .Append(ReplayGainMode.ToString(CultureInfo.InvariantCulture)).Append('|')
          .Append(spd.ToString("0.000", CultureInfo.InvariantCulture)).Append('|')
          .Append(pitchMul.ToString("0.0000", CultureInfo.InvariantCulture)).Append('|')
          .Append(karaokeAf ?? "").Append('|')
          .Append(NormalizeAudio ? '1' : '0').Append('|')
          .Append(SkipSilence ? '1' : '0').Append('|')
          .Append(EqEnabled ? '1' : '0');
        if (EqEnabled)
        {
            sb.Append('|').Append(EqPreampDb.ToString("0.0", CultureInfo.InvariantCulture));
            if (MetroBands != null && MetroBands.Count > 0)
            {
                for (int i = 0; i < MetroBands.Count; i++)
                {
                    MetroEqBand b = MetroBands[i];
                    if (b == null) { sb.Append(";n"); continue; }
                    sb.Append(';').Append(b.Enabled ? '1' : '0').Append(',')
                      .Append(b.Freq.ToString("0.##", CultureInfo.InvariantCulture)).Append(',')
                      .Append(b.Q.ToString("0.##", CultureInfo.InvariantCulture)).Append(',')
                      .Append(b.Gain.ToString("0.##", CultureInfo.InvariantCulture));
                }
            }
            else
            {
                for (int i = 0; i < EqFreqs.Length && i < EqBands.Length; i++)
                    sb.Append(';').Append(EqFreqs[i]).Append(':').Append(EqBands[i].ToString("0.0", CultureInfo.InvariantCulture));
            }
        }
        return sb.ToString();
    }

    public static string BuildAfFilterChain()
    {
        return BuildAfFilterChain(BuildKaraokeFilter());
    }

    static string BuildAfFilterChain(string karaokeAf)
    {
        List<string> topFilters = new List<string>();
        if (!string.IsNullOrEmpty(karaokeAf))
            topFilters.Add(karaokeAf);

        List<string> linearNodes = new List<string>();
        if (NormalizeAudio)
            linearNodes.Add("dynaudnorm=f=150:g=15:p=0.90");
        if (SkipSilence)
            linearNodes.Add("silenceremove=start_periods=1:stop_periods=-1:stop_threshold=-50dB:stop_duration=0.4");
        if (EqEnabled)
        {
            if (Math.Abs(EqPreampDb) > 0.05)
            {
                double pre = Math.Max(-24.0, Math.Min(12.0, EqPreampDb));
                linearNodes.Add(string.Format(CultureInfo.InvariantCulture, "volume=volume={0:0.0}dB", pre));
            }
            if (MetroBands != null && MetroBands.Count > 0)
            {
                for (int i = 0; i < MetroBands.Count; i++)
                {
                    MetroEqBand b = MetroBands[i];
                    if (b == null || !b.Enabled || Math.Abs(b.Gain) <= 0.05) continue;
                    double freq = Math.Max(20.0, Math.Min(20000.0, b.Freq));
                    double q = Math.Max(0.1, Math.Min(10.0, b.Q));
                    double g = Math.Max(-24.0, Math.Min(24.0, b.Gain));
                    linearNodes.Add(string.Format(CultureInfo.InvariantCulture, "equalizer=f={0:0.##}:width_type=q:w={1:0.##}:g={2:0.##}", freq, q, g));
                }
            }
            else
            {
                for (int i = 0; i < EqFreqs.Length && i < EqBands.Length; i++)
                {
                    double g = EqBands[i];
                    if (Math.Abs(g) > 0.05)
                        linearNodes.Add(string.Format(CultureInfo.InvariantCulture, "equalizer=f={0}:width_type=o:w=1.2:g={1:0.0}", EqFreqs[i], g));
                }
            }
        }
        if (linearNodes.Count > 0)
            topFilters.Add("lavfi=[" + string.Join(",", linearNodes.ToArray()) + "]");

        return topFilters.Count > 0 ? string.Join(",", topFilters.ToArray()) : "";
    }

    private void ApplyDspNative(bool force)
    {
        lock (_handleLock)
        {
            if (_handle == IntPtr.Zero || _isDisposed) return;
            try
            {
                if (BitPerfectMode)
                {
                    int effVol = BitPerfectLockVolume ? 100 : _volume;
                    string bpKey = "BP:" + (BitPerfectLockVolume ? "1" : "0") + ":" + effVol.ToString(CultureInfo.InvariantCulture);
                    if (!force && bpKey == _lastDspKey) return;
                    _lastDspKey = bpKey;
                    SetPropertyStringNative("audio-pitch-correction", "no");
                    SetPropertyStringNative("speed", "1.000");
                    try { SetPropertyStringNative("pitch", "1.0000"); } catch { }
                    SetPropertyStringNative("af", "");
                    SetPropertyStringNative("replaygain", "no");
                    SetPropertyStringNative("volume", effVol.ToString(CultureInfo.InvariantCulture));
                    return;
                }

                double spd = Math.Max(0.25, Math.Min(2.0, PlaybackSpeed));
                double pitchMul = Math.Pow(2.0, PitchSemitones / 12.0);
                string karaokeAf = BuildKaraokeFilter();
                string key = BuildDspKey(spd, pitchMul, karaokeAf);
                if (!force && key == _lastDspKey) return;
                _lastDspKey = key;

                SetPropertyStringNative("audio-pitch-correction", "yes");
                SetPropertyStringNative("speed", spd.ToString("0.000", CultureInfo.InvariantCulture));
                try
                {
                    SetPropertyStringNative("pitch", pitchMul.ToString("0.0000", CultureInfo.InvariantCulture));
                }
                catch { }

                string afChain = BuildAfFilterChain(karaokeAf);
                SetPropertyStringNative("af", afChain);
                SetPropertyStringNative("replaygain", ReplayGainOptionString());
                SetPropertyStringNative("volume", _volume.ToString(CultureInfo.InvariantCulture));
            }
            catch { }
        }
    }

    public void ApplyDsp()
    {
        if (_handle == IntPtr.Zero || _isDisposed) return;
        EnqueueCommand(delegate { ApplyDspNative(true); });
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
            return BitConverter.Int64BitsToDouble(System.Threading.Interlocked.Read(ref _cachedPosBits));
        }
    }

    public double Length
    {
        get
        {
            if (_handle == IntPtr.Zero || _isDisposed) return 0;
            return BitConverter.Int64BitsToDouble(System.Threading.Interlocked.Read(ref _cachedDurBits));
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
            return _cachedPlayState;
        }
    }
}
