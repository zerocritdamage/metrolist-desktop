using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// ===============================================================
//  Two mpv players behind one deck for seamless gapless / crossfade transitions.
// ===============================================================
class MpvDeck : IDisposable
{
    public static int CrossfadeMs = 700;
    readonly string exe, binDir;
    readonly object initLock = new object();
    volatile MpvPlayer active, standby;
    volatile bool isReady;
    volatile bool warming, disposed, hasPendingColdLoad;
    string pendingColdUrl;
    int master = 80;
    bool muted, userPaused, pending, pendingFailed, fading;
    DateTime fadeStart;
    string url = "";
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

    public MpvDeck(int volume = 80) : this(null, volume, null) { }

    public MpvDeck(string exe, int volume, string binDir)
    {
        this.exe = exe;
        this.binDir = binDir;
        master = volume;
        timer.Interval = 40;
        timer.Tick += delegate { Poll(); };
    }

    public void Play()
    {
        userPaused = false;
        if (active != null) active.Play();
        if (fading && standby != null) standby.Play();
    }

    public void Pause()
    {
        userPaused = true;
        if (active != null) active.Pause();
        if (fading && standby != null) standby.Pause();
    }

    public void Stop()
    {
        lock (initLock)
        {
            hasPendingColdLoad = false;
            pendingColdUrl = null;
        }
        CancelPending();
        pendingFailed = false;
        userPaused = false;
        if (active != null) active.Stop();
    }

    public double Position
    {
        get { return pending && !fading ? 0 : (fading && standby != null ? standby.Position : (active != null ? active.Position : 0)); }
        set { if (!pending && active != null) active.Seek(value); }
    }

    public double Duration
    {
        get { return pending && !fading ? 0 : (fading && standby != null ? standby.Length : (active != null ? active.Length : 0)); }
    }

    public int Volume
    {
        get { return master; }
        set { master = value; ApplyVolume(); }
    }

    public bool Mute
    {
        get { return muted; }
        set
        {
            MpvPlayer a;
            MpvPlayer s;
            lock (initLock)
            {
                muted = value;
                a = active;
                s = standby;
            }
            if (a != null) a.SetMute(value);
            if (s != null) s.SetMute(value);
        }
    }

    public bool IsReady { get { return active != null && isReady; } }

    public void WarmUpAsync(Action onDone)
    {
        if (!MpvPlayer.HasDll())
        {
            if (onDone != null) { try { onDone(); } catch { } }
            return;
        }
        lock (initLock)
        {
            if (disposed || active != null || warming)
            {
                if (onDone != null) { try { onDone(); } catch { } }
                return;
            }
            warming = true;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            MpvPlayer created = null;
            try { created = new MpvPlayer(master); } catch { created = null; }
            string coldUrl = null;
            bool coldPaused = false;
            int vol = master;
            bool isMuted = muted;
            bool abortDispose = false;
            lock (initLock)
            {
                warming = false;
                if (disposed || created == null)
                {
                    if (created != null) abortDispose = true;
                    if (created == null && hasPendingColdLoad)
                    {
                        pendingFailed = true;
                        hasPendingColdLoad = false;
                        pendingColdUrl = null;
                    }
                }
                else
                {
                    active = created;
                    isReady = true;
                    vol = master;
                    isMuted = muted;
                    if (hasPendingColdLoad && !string.IsNullOrEmpty(pendingColdUrl))
                    {
                        coldUrl = pendingColdUrl;
                        coldPaused = userPaused;
                        hasPendingColdLoad = false;
                        pendingColdUrl = null;
                    }
                }
            }
            if (abortDispose)
            {
                try { created.Dispose(); } catch { }
            }
            else if (created != null && !disposed)
            {
                try
                {
                    created.SetVolume(vol);
                    if (isMuted) created.SetMute(true);
                }
                catch { }
                if (!string.IsNullOrEmpty(coldUrl))
                {
                    try
                    {
                        created.LoadFile(coldUrl, "replace");
                        if (coldPaused) created.Pause();
                    }
                    catch { }
                }
            }
            if (onDone != null) { try { onDone(); } catch { } }
        });
    }

    public bool Alive { get { MpvPlayer a = active; return a != null ? a.Alive : MpvPlayer.HasDll(); } }

    public bool OldStillPlaying { get { return pending && !fading && !pendingFailed && active != null && active.playState == 3; } }

    public void RefreshDsp()
    {
        try { if (active != null) active.ApplyDsp(); } catch { }
        try { if (standby != null) standby.ApplyDsp(); } catch { }
    }

    public void ApplyAudioOutput()
    {
        MpvPlayer s = null;
        if (MpvPlayer.BitPerfectMode)
        {
            CancelPending();
            lock (initLock)
            {
                s = standby;
                standby = null;
            }
            if (s != null) { try { s.Dispose(); } catch { } }
        }
        MpvPlayer a = active;
        try { if (a != null) a.ApplyAudioOutput(); } catch { }
        if (!MpvPlayer.BitPerfectMode)
        {
            try { if (standby != null) standby.ApplyAudioOutput(); } catch { }
        }
    }

    public List<MpvPlayer.AudioOutputDevice> GetAudioDevices()
    {
        MpvPlayer a = active;
        if (a != null && a.Alive) return a.GetAudioDevices();
        List<MpvPlayer.AudioOutputDevice> fallback = new List<MpvPlayer.AudioOutputDevice>();
        fallback.Add(new MpvPlayer.AudioOutputDevice { Name = "auto", Description = "System default (Auto)" });
        if (!string.IsNullOrEmpty(MpvPlayer.AudioDevice) &&
            !string.Equals(MpvPlayer.AudioDevice, "auto", StringComparison.OrdinalIgnoreCase))
        {
            fallback.Add(new MpvPlayer.AudioOutputDevice { Name = MpvPlayer.AudioDevice, Description = MpvPlayer.AudioDevice });
        }
        return fallback;
    }

    public string GetAudioOutputSummary()
    {
        MpvPlayer a = active;
        if (a != null && a.Alive) return a.GetAudioOutputSummary();
        return MpvPlayer.BitPerfectMode ? "Standby \u00B7 WASAPI Exclusive" : "Standby \u00B7 WASAPI Shared";
    }

    public string URL
    {
        get { return url; }
        set { Load(value); }
    }

    public int playState
    {
        get
        {
            if (pendingFailed) return 1;
            if (pending && !fading) return 9;
            if (fading && standby != null) return standby.playState;
            MpvPlayer a = active;
            if (a != null) return a.playState;
            if (hasPendingColdLoad && !disposed) return 9;
            return 1;
        }
    }

    void Load(string u)
    {
        url = u ?? "";
        CancelPending();
        pendingFailed = false;
        userPaused = false;
        if (string.IsNullOrEmpty(url))
        {
            MpvPlayer actClear;
            lock (initLock)
            {
                hasPendingColdLoad = false;
                pendingColdUrl = null;
                actClear = active;
            }
            if (actClear != null) actClear.URL = "";
            return;
        }
        MpvPlayer curActive;
        bool startWarm = false;
        lock (initLock)
        {
            if (disposed) return;
            curActive = active;
            if (curActive == null)
            {
                hasPendingColdLoad = true;
                pendingColdUrl = url;
                if (!warming) startWarm = true;
            }
            else
            {
                hasPendingColdLoad = false;
                pendingColdUrl = null;
            }
        }
        if (curActive == null)
        {
            if (startWarm) WarmUpAsync(null);
            return;
        }
        curActive.URL = url;
        ApplyVolume();
    }

    void CancelPending()
    {
        if (!pending && !fading) return;
        try { if (standby != null) standby.Stop(); } catch { }
        pending = false;
        fading = false;
        timer.Stop();
        ApplyVolume();
    }

    internal void ApplyVolume()
    {
        if (fading || active == null) return;
        active.SetVolume(master);
    }

    void Swap()
    {
        MpvPlayer t = active;
        active = standby;
        standby = t;
        try { standby.Stop(); } catch { }
    }

    void Poll()
    {
        if (!pending) return;
        if (!fading)
        {
            if (standby.Failed) { pending = false; pendingFailed = true; return; }
            if (!standby.Loaded) return;
            if (userPaused)
            {
                try { active.Stop(); } catch { }
                Swap();
                active.SetVolume(master);
                pending = false;
                return;
            }
            standby.Play();
            fading = true;
            fadeStart = DateTime.Now;
            return;
        }
        int durMs = Math.Max(100, CrossfadeMs);
        double t = (DateTime.Now - fadeStart).TotalMilliseconds / durMs;
        if (t >= 1)
        {
            try { active.Stop(); } catch { }
            Swap();
            pending = false;
            fading = false;
            active.SetVolume(master);
            return;
        }
        int v = master;
        active.SetVolume((int)(v * (1 - t)));
        standby.SetVolume((int)(v * t));
    }

    public void Dispose()
    {
        MpvPlayer a;
        MpvPlayer s;
        lock (initLock)
        {
            disposed = true;
            hasPendingColdLoad = false;
            pendingColdUrl = null;
            isReady = false;
            a = active;
            s = standby;
            active = null;
            standby = null;
        }
        timer.Stop();
        timer.Dispose();
        try { if (a != null) a.Dispose(); } catch { }
        try { if (s != null) s.Dispose(); } catch { }
    }
}
