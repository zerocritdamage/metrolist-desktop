using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    public class Ctl
    {
        readonly MpvDeck d;
        public Ctl(MpvDeck d) { this.d = d; }
        public void play() { d.userPaused = false; d.active.controls.play(); if (d.fading) d.standby.controls.play(); }
        public void pause() { d.userPaused = true; d.active.controls.pause(); if (d.fading) d.standby.controls.pause(); }
        public void stop() { d.CancelPending(); d.pendingFailed = false; d.userPaused = false; d.active.controls.stop(); }
        public double currentPosition
        {
            get { return d.pending && !d.fading ? 0 : (d.fading ? d.standby.Position : d.active.Position); }
            set { if (!d.pending) d.active.controls.currentPosition = value; }
        }
    }

    public class Set
    {
        readonly MpvDeck d;
        public Set(MpvDeck d) { this.d = d; }
        public bool autoStart { get { return true; } set { } }
        public int volume { get { return d.master; } set { d.master = value; d.ApplyVolume(); } }
        public bool mute { get { return d.muted; } set { d.muted = value; d.active.settings.mute = value; if (d.standby != null) d.standby.settings.mute = value; } }
    }

    public class Media
    {
        readonly MpvDeck d;
        public Media(MpvDeck d) { this.d = d; }
        public double duration { get { return d.pending && !d.fading ? 0 : (d.fading ? d.standby.Length : d.active.Length); } }
    }

    public readonly Ctl controls;
    public readonly Set settings;
    public readonly Media currentMedia;

    public static int CrossfadeMs = 700;
    readonly string exe, binDir;
    MpvPlayer active, standby;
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
        active = new MpvPlayer(volume);
        controls = new Ctl(this);
        settings = new Set(this);
        currentMedia = new Media(this);
        timer.Interval = 40;
        timer.Tick += delegate { Poll(); };
        timer.Start();
    }

    public bool Alive { get { return active != null && active.Alive; } }

    public bool OldStillPlaying { get { return pending && !fading && !pendingFailed && active.playState == 3; } }

    public void RefreshDsp()
    {
        try { if (active != null) active.ApplyDsp(); } catch { }
        try { if (standby != null) standby.ApplyDsp(); } catch { }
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
            if (fading) return standby.playState;
            return active.playState;
        }
    }

    void Load(string u)
    {
        url = u ?? "";
        CancelPending();
        pendingFailed = false;
        userPaused = false;
        active.URL = url;
        ApplyVolume();
    }

    void CancelPending()
    {
        if (!pending && !fading) return;
        try { if (standby != null) standby.controls.stop(); } catch { }
        pending = false;
        fading = false;
        ApplyVolume();
    }

    internal void ApplyVolume()
    {
        if (fading) return;
        active.settings.volume = master;
    }

    void Swap()
    {
        MpvPlayer t = active;
        active = standby;
        standby = t;
        try { standby.controls.stop(); } catch { }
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
                try { active.controls.stop(); } catch { }
                Swap();
                active.settings.volume = master;
                pending = false;
                return;
            }
            standby.controls.play();
            fading = true;
            fadeStart = DateTime.Now;
            return;
        }
        int durMs = Math.Max(100, CrossfadeMs);
        double t = (DateTime.Now - fadeStart).TotalMilliseconds / durMs;
        if (t >= 1)
        {
            try { active.controls.stop(); } catch { }
            Swap();
            pending = false;
            fading = false;
            active.settings.volume = master;
            return;
        }
        int v = master;
        active.settings.volume = (int)(v * (1 - t));
        standby.settings.volume = (int)(v * t);
    }

    public void Dispose()
    {
        timer.Stop();
        timer.Dispose();
        try { active.Dispose(); } catch { }
        try { if (standby != null) standby.Dispose(); } catch { }
    }
}
