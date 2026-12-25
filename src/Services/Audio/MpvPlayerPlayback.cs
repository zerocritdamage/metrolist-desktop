using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

partial class MpvPlayer
{
    private void LoadFileNative(int gen, string targetUrl, string mode)
    {
        if (gen != Interlocked.CompareExchange(ref _loadGen, 0, 0) || _isDisposed)
            return;
        lock (_handleLock)
        {
            if (gen != Interlocked.CompareExchange(ref _loadGen, 0, 0) || _handle == IntPtr.Zero || _isDisposed)
                return;
            SetPropertyStringNative("pause", "no");
        }
        ApplyDspNative(false);
        lock (_handleLock)
        {
            if (gen != Interlocked.CompareExchange(ref _loadGen, 0, 0) || _handle == IntPtr.Zero || _isDisposed)
                return;
            IntPtr pCmd = Utf8StringToPtr("loadfile");
            IntPtr pPath = Utf8StringToPtr(targetUrl ?? "");
            IntPtr pMode = Utf8StringToPtr(mode ?? "replace");
            try
            {
                IntPtr[] args = new IntPtr[] { pCmd, pPath, pMode, IntPtr.Zero };
                int status = mpv_command(_handle, args);
                if (gen == Interlocked.CompareExchange(ref _loadGen, 0, 0))
                {
                    _lastPos = 0;
                    _lastDur = 0;
                    _seekInFlight = false;
                    System.Threading.Interlocked.Exchange(ref _cachedPosBits, 0);
                    System.Threading.Interlocked.Exchange(ref _cachedDurBits, 0);
                    if (status < 0)
                    {
                        _failed = true;
                        _loading = false;
                        _cachedPlayState = 1;
                    }
                    _pendingNativeLoad = false;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(pCmd);
                Marshal.FreeHGlobal(pPath);
                Marshal.FreeHGlobal(pMode);
            }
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
        _seekInFlight = false;
        System.Threading.Interlocked.Exchange(ref _cachedPosBits, 0);
        System.Threading.Interlocked.Exchange(ref _cachedDurBits, 0);
        _cachedPlayState = 9;

        string targetUrl = _url;
        string targetMode = mode ?? "replace";
        int gen = Interlocked.Increment(ref _loadGen);
        _pendingNativeLoad = true;
        EnqueueCommand(delegate { LoadFileNative(gen, targetUrl, targetMode); });
    }

    public void Play()
    {
        EnsureHandle();
        _paused = false;
        if (_loaded && !_eof && !_failed) _cachedPlayState = 3;
        EnqueueCommand(delegate
        {
            lock (_handleLock)
            {
                if (_handle != IntPtr.Zero && !_isDisposed) SetPropertyStringNative("pause", "no");
            }
        });
    }

    public void Pause()
    {
        EnsureHandle();
        _paused = true;
        if (_loaded && !_eof && !_failed) _cachedPlayState = 2;
        EnqueueCommand(delegate
        {
            lock (_handleLock)
            {
                if (_handle != IntPtr.Zero && !_isDisposed) SetPropertyStringNative("pause", "yes");
            }
        });
    }

    public void Stop()
    {
        if (_handle == IntPtr.Zero || _isDisposed) return;
        Interlocked.Increment(ref _loadGen);
        _pendingNativeLoad = false;
        _loaded = false;
        _loading = false;
        _eof = false;
        _paused = true;
        _idleActive = true;
        _lastPos = 0;
        _lastDur = 0;
        _seekInFlight = false;
        System.Threading.Interlocked.Exchange(ref _cachedPosBits, 0);
        System.Threading.Interlocked.Exchange(ref _cachedDurBits, 0);
        _cachedPlayState = 1;

        EnqueueCommand(delegate
        {
            lock (_handleLock)
            {
                if (_handle == IntPtr.Zero || _isDisposed) return;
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
        });
    }

    public void Seek(double seconds)
    {
        EnsureHandle();
        double clamped = seconds < 0 ? 0 : seconds;
        long bits = BitConverter.DoubleToInt64Bits(clamped);
        _lastPos = clamped;
        System.Threading.Interlocked.Exchange(ref _cachedPosBits, bits);
        System.Threading.Interlocked.Exchange(ref _seekTargetBits, bits);
        _seekIssuedTick = Environment.TickCount;
        _seekInFlight = true;
        int sGen = Interlocked.Increment(ref _seekGen);
        EnqueueCommand(delegate
        {
            if (sGen != Interlocked.CompareExchange(ref _seekGen, 0, 0)) return;
            lock (_handleLock)
            {
                if (_handle == IntPtr.Zero || _isDisposed) return;
                IntPtr pCmd = Utf8StringToPtr("seek");
                IntPtr pPos = Utf8StringToPtr(clamped.ToString(CultureInfo.InvariantCulture));
                IntPtr pMode = Utf8StringToPtr("absolute");
                try
                {
                    IntPtr[] args = new IntPtr[] { pCmd, pPos, pMode, IntPtr.Zero };
                    mpv_command(_handle, args);
                }
                catch { }
                finally
                {
                    Marshal.FreeHGlobal(pCmd);
                    Marshal.FreeHGlobal(pPos);
                    Marshal.FreeHGlobal(pMode);
                }
            }
        });
    }

    private void SetVolumeNative(int volume)
    {
        lock (_handleLock)
        {
            if (_handle == IntPtr.Zero || _isDisposed) return;
            int eff = (BitPerfectMode && BitPerfectLockVolume) ? 100 : volume;
            SetPropertyStringNative("volume", eff.ToString(CultureInfo.InvariantCulture));
        }
    }

    public void SetVolume(int volume)
    {
        EnsureHandle();
        if (volume < 0) volume = 0;
        if (volume > 100) volume = 100;
        _volume = volume;
        int v = volume;
        EnqueueCommand(delegate { SetVolumeNative(v); });
    }

    public void SetMute(bool mute)
    {
        EnsureHandle();
        _mute = mute;
        bool m = mute;
        EnqueueCommand(delegate
        {
            lock (_handleLock)
            {
                if (_handle != IntPtr.Zero && !_isDisposed)
                    SetPropertyStringNative("mute", m ? "yes" : "no");
            }
        });
    }

    private void SetOptionString(string name, string value)
    {
        byte[] nameBytes = ToUtf8Bytes(name);
        byte[] valueBytes = ToUtf8Bytes(value);
        mpv_set_option_string(_handle, nameBytes, valueBytes);
    }

    private void SetPropertyStringNative(string name, string value)
    {
        if (_handle == IntPtr.Zero || _isDisposed) return;
        byte[] nameBytes = ToUtf8Bytes(name);
        byte[] valueBytes = ToUtf8Bytes(value);
        mpv_set_property_string(_handle, nameBytes, valueBytes);
    }

    private static string PtrToUtf8String(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero) return null;
        int len = 0;
        while (Marshal.ReadByte(ptr, len) != 0) len++;
        if (len == 0) return "";
        byte[] buf = new byte[len];
        Marshal.Copy(ptr, buf, 0, len);
        return Encoding.UTF8.GetString(buf);
    }

    private string GetPropertyStringNative(string name)
    {
        if (_handle == IntPtr.Zero || _isDisposed) return null;
        IntPtr p = mpv_get_property_string(_handle, ToUtf8Bytes(name));
        if (p == IntPtr.Zero) return null;
        try { return PtrToUtf8String(p); }
        finally { mpv_free(p); }
    }

    public List<AudioOutputDevice> GetAudioDevices()
    {
        List<AudioOutputDevice> result = new List<AudioOutputDevice>();
        result.Add(new AudioOutputDevice { Name = "auto", Description = "System default (Auto)" });
        string raw = null;
        lock (_handleLock)
        {
            if (_handle == IntPtr.Zero || _isDisposed) return result;
            raw = GetPropertyStringNative("audio-device-list");
        }
        if (string.IsNullOrEmpty(raw)) return result;

        try
        {
            JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 1048576 };
            IList arr = js.DeserializeObject(raw) as IList;
            if (arr == null) return result;

            List<AudioOutputDevice> wasapiList = new List<AudioOutputDevice>();
            List<AudioOutputDevice> otherList = new List<AudioOutputDevice>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            seen.Add("auto");

            for (int i = 0; i < arr.Count; i++)
            {
                Dictionary<string, object> d = arr[i] as Dictionary<string, object>;
                if (d == null) continue;
                string nm = d.ContainsKey("name") ? (d["name"] as string ?? "").Trim() : "";
                string desc = d.ContainsKey("description") ? (d["description"] as string ?? "").Trim() : "";
                if (string.IsNullOrEmpty(nm) || !seen.Add(nm)) continue;
                if (string.IsNullOrEmpty(desc)) desc = nm;
                AudioOutputDevice item = new AudioOutputDevice { Name = nm, Description = desc };
                if (nm.StartsWith("wasapi/", StringComparison.OrdinalIgnoreCase))
                    wasapiList.Add(item);
                else
                    otherList.Add(item);
            }

            List<AudioOutputDevice> pick = wasapiList.Count > 0 ? wasapiList : otherList;
            for (int i = 0; i < pick.Count; i++) result.Add(pick[i]);
        }
        catch { }
        return result;
    }

    public string GetAudioOutputSummary()
    {
        string modeLabel = BitPerfectMode ? "WASAPI Exclusive" : "WASAPI Shared";
        string sr = null;
        string fmt = null;
        string ao = null;
        string excl = null;
        lock (_handleLock)
        {
            if (_handle == IntPtr.Zero || _isDisposed) return "Standby \u00B7 " + modeLabel;
            sr = GetPropertyStringNative("audio-out-params/samplerate");
            fmt = GetPropertyStringNative("audio-out-params/format");
            ao = GetPropertyStringNative("current-ao");
            excl = GetPropertyStringNative("audio-exclusive");
        }
        bool isExcl = BitPerfectMode || string.Equals(excl, "yes", StringComparison.OrdinalIgnoreCase);
        string driverLabel = !string.IsNullOrEmpty(ao) ? ao.ToUpperInvariant() : "WASAPI";
        if (driverLabel == "WASAPI") driverLabel = isExcl ? "WASAPI Exclusive" : "WASAPI Shared";

        double hz;
        if (!string.IsNullOrEmpty(sr) && double.TryParse(sr, NumberStyles.Any, CultureInfo.InvariantCulture, out hz) && hz > 0)
        {
            string hzTxt = (hz / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " kHz";
            if (!string.IsNullOrEmpty(fmt))
                return hzTxt + " \u00B7 " + fmt + " \u00B7 " + driverLabel;
            return hzTxt + " \u00B7 " + driverLabel;
        }
        return "Idle \u00B7 " + driverLabel;
    }

    private void ApplyAudioOutputNative()
    {
        string desired = string.IsNullOrEmpty(AudioDevice) ? "auto" : AudioDevice;
        if (!string.Equals(desired, "auto", StringComparison.OrdinalIgnoreCase))
        {
            List<AudioOutputDevice> devs = GetAudioDevices();
            bool found = false;
            for (int i = 0; i < devs.Count; i++)
            {
                if (string.Equals(devs[i].Name, desired, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }
            if (!found) desired = "auto";
        }

        lock (_handleLock)
        {
            if (_handle == IntPtr.Zero || _isDisposed) return;
            SetPropertyStringNative("ao", BitPerfectMode ? "wasapi" : "wasapi,auto");
            SetPropertyStringNative("audio-device", desired);
            SetPropertyStringNative("audio-exclusive", BitPerfectMode ? "yes" : "no");
            SetPropertyStringNative("replaygain", BitPerfectMode ? "no" : ReplayGainOptionString());
        }
        ApplyDspNative(true);
        SetVolumeNative(_volume);
        lock (_handleLock)
        {
            if (_handle == IntPtr.Zero || _isDisposed) return;
            IntPtr pCmd = Utf8StringToPtr("ao-reload");
            try
            {
                IntPtr[] args = new IntPtr[] { pCmd, IntPtr.Zero };
                mpv_command(_handle, args);
            }
            catch { }
            finally { Marshal.FreeHGlobal(pCmd); }
        }
    }

    public void ApplyAudioOutput()
    {
        if (_handle == IntPtr.Zero || _isDisposed) return;
        EnqueueCommand(delegate { ApplyAudioOutputNative(); });
    }

    private void RefreshCachedState(bool forceFull)
    {
        IntPtr h = _handle;
        if (h == IntPtr.Zero || _isDisposed) return;
        if (_pendingNativeLoad)
        {
            _cachedPlayState = 9;
            return;
        }

        double val = 0;
        if (mpv_get_property_double(h, PropTimePos, MPV_FORMAT_DOUBLE, out val) >= 0)
        {
            if (!double.IsNaN(val) && !double.IsInfinity(val) && val >= 0)
            {
                bool acceptPos = true;
                if (_seekInFlight)
                {
                    double target = BitConverter.Int64BitsToDouble(System.Threading.Interlocked.Read(ref _seekTargetBits));
                    if (Math.Abs(val - target) < 1.25 || unchecked(Environment.TickCount - _seekIssuedTick) >= 750)
                        _seekInFlight = false;
                    else
                        acceptPos = false;
                }
                if (acceptPos)
                {
                    _lastPos = val;
                    System.Threading.Interlocked.Exchange(ref _cachedPosBits, BitConverter.DoubleToInt64Bits(val));
                }
            }
        }

        if (forceFull || _lastDur <= 0 || (++_durPollCount % 10 == 0))
        {
            double dur = 0;
            if (mpv_get_property_double(h, PropDuration, MPV_FORMAT_DOUBLE, out dur) >= 0)
            {
                if (!double.IsNaN(dur) && !double.IsInfinity(dur) && dur > 0)
                {
                    _lastDur = dur;
                    System.Threading.Interlocked.Exchange(ref _cachedDurBits, BitConverter.DoubleToInt64Bits(dur));
                }
            }
        }

        int idleFlag = 0;
        if (mpv_get_property_flag(h, PropIdleActive, MPV_FORMAT_FLAG, out idleFlag) >= 0)
            _idleActive = idleFlag != 0;

        int coreIdleFlag = 0;
        if (mpv_get_property_flag(h, PropCoreIdle, MPV_FORMAT_FLAG, out coreIdleFlag) >= 0)
            _coreIdle = coreIdleFlag != 0;

        int pauseFlag = 0;
        if (mpv_get_property_flag(h, PropPause, MPV_FORMAT_FLAG, out pauseFlag) >= 0)
            _paused = pauseFlag != 0;

        if (_failed) { _cachedPlayState = 1; return; }
        if (_eof) { _cachedPlayState = 8; return; }

        double pos = BitConverter.Int64BitsToDouble(System.Threading.Interlocked.Read(ref _cachedPosBits));
        double d = BitConverter.Int64BitsToDouble(System.Threading.Interlocked.Read(ref _cachedDurBits));
        if (_loading && !_loaded)
        {
            if (pos > 0 || d > 0 || !_idleActive)
            {
                _loaded = true;
                _loading = false;
            }
            else
            {
                _cachedPlayState = 9;
                return;
            }
        }

        if (!_loaded && _idleActive) { _cachedPlayState = 1; return; }
        if (_paused) { _cachedPlayState = 2; return; }
        if (_coreIdle && pos <= 0) { _cachedPlayState = 6; return; }
        _cachedPlayState = 3;
    }

    private void EventLoop()
    {
        while (!_isDisposed)
        {
            IntPtr h = _handle;
            if (h == IntPtr.Zero || _isDisposed) break;
            try
            {
                bool activePlay = !_paused && (_loaded || _loading) && !_eof && !_failed;
                double waitSec = activePlay ? (Anim.EcoMode ? 0.12 : 0.06) : 1.5;
                IntPtr pEv = mpv_wait_event(h, waitSec);
                if (_isDisposed || _handle == IntPtr.Zero) break;
                if (pEv == IntPtr.Zero)
                {
                    if (activePlay) RefreshCachedState(false);
                    continue;
                }

                mpv_event ev = (mpv_event)Marshal.PtrToStructure(pEv, typeof(mpv_event));
                if (ev.event_id == 0)
                {
                    if (activePlay) RefreshCachedState(false);
                    continue;
                }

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
                    if (!_paused)
                    {
                        EnqueueCommand(delegate
                        {
                            if (_paused || _isDisposed) return;
                            lock (_handleLock)
                            {
                                if (_handle != IntPtr.Zero && !_isDisposed)
                                    SetPropertyStringNative("pause", "no");
                            }
                        });
                    }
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
                else if (ev.event_id == 21)
                {
                    _seekInFlight = false;
                }
                RefreshCachedState(true);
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
            lock (_cmdLock)
            {
                _cmdStop = true;
                _cmdQueue.Clear();
                Monitor.PulseAll(_cmdLock);
            }
            if (_cmdThread != null && _cmdThread.IsAlive && Thread.CurrentThread != _cmdThread)
            {
                try { _cmdThread.Join(400); } catch { }
            }
            IntPtr h;
            lock (_handleLock) { h = _handle; }
            if (h != IntPtr.Zero)
            {
                try { mpv_wakeup(h); } catch { }
            }
            if (_eventThread != null && _eventThread.IsAlive && Thread.CurrentThread != _eventThread)
            {
                try { _eventThread.Join(500); } catch { }
            }
            lock (_handleLock)
            {
                h = _handle;
                _handle = IntPtr.Zero;
            }
            if (h != IntPtr.Zero)
            {
                try { mpv_terminate_destroy(h); } catch { }
            }
        }
        GC.SuppressFinalize(this);
    }

    public static void TryUnloadNativeLibrary()
    {
        try
        {
            for (int i = 0; i < 8; i++)
            {
                IntPtr h = GetModuleHandle(MpvDll);
                if (h == IntPtr.Zero || !FreeLibrary(h)) break;
            }
        }
        catch { }
    }

    ~MpvPlayer()
    {
        Dispose();
    }
}
