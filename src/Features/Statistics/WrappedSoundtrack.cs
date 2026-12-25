using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;

sealed class WrappedSoundtrackPlayer : IDisposable
{
    public Action OnStateChanged;

    readonly Control uiSync;
    readonly Func<Track, string> resolveLocalPath;
    readonly Dictionary<string, string> resolvedUrlCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly object sync = new object();

    volatile MpvPlayer player;
    volatile bool disposed;
    volatile bool playerInitStarted;
    volatile bool muted;
    volatile bool userPaused;
    volatile bool audiblyPlaying;

    int targetVolume;
    int loadGen;
    Track currentTrack;
    string pendingUrlToLoad;
    bool hookSeeked;
    bool fadeStarted;
    bool fadeFinished;
    bool fadingOut;
    double hookSec;
    int hookSeekTick;
    int fadeStartTick;
    int fadeOutStartTick;
    int fadeOutStartVol;
    int fadeOutGen;
    string deferredSrcUrl;
    int pausedAtTick;
    int lastFadeVolApplied = -1;
    System.Windows.Forms.Timer pollTimer;

    public Track CurrentTrack { get { return currentTrack; } }
    public bool IsMuted { get { return muted; } }
    public bool IsAudiblyPlaying { get { return audiblyPlaying && !muted; } }
    public bool IsLoading { get { return !disposed && currentTrack != null && !muted && !userPaused && (!fadeStarted || fadingOut); } }

    public static double ComputeHookStartSec(double durSec)
    {
        if (durSec >= 90.0) return Math.Min(45.0, Math.Max(20.0, durSec * 0.28));
        if (durSec >= 40.0) return Math.Max(8.0, durSec * 0.25);
        return 0.0;
    }

    public WrappedSoundtrackPlayer(Control uiSync, Func<Track, string> resolveLocalPath, int initialVolume, bool initialMuted)
    {
        this.uiSync = uiSync;
        this.resolveLocalPath = resolveLocalPath;
        this.targetVolume = Math.Max(0, Math.Min(100, initialVolume));
        this.muted = initialMuted;

        pollTimer = new System.Windows.Forms.Timer();
        pollTimer.Interval = 50;
        pollTimer.Tick += OnPollTick;
    }

    int CurrentFadedVolume()
    {
        if (muted || !fadeStarted) return 0;
        if (fadeFinished) return targetVolume;
        float f = Util.SmoothStep(unchecked(Environment.TickCount - fadeStartTick) / 550f);
        return (int)Math.Round(targetVolume * f);
    }

    void NotifyStateChanged()
    {
        Action cb = OnStateChanged;
        if (cb != null && !disposed)
        {
            try { cb(); } catch { }
        }
    }

    void EnsurePlayerWarmUp()
    {
        lock (sync)
        {
            if (disposed || player != null || playerInitStarted) return;
            playerInitStarted = true;
        }
        ThreadPool.QueueUserWorkItem(delegate
        {
            MpvPlayer created = null;
            try { created = new MpvPlayer(0); } catch { created = null; }
            string toLoad = null;
            bool isMuted;
            bool mustDispose = false;
            lock (sync)
            {
                if (disposed || created == null)
                {
                    if (created != null) mustDispose = true;
                }
                else
                {
                    player = created;
                    toLoad = pendingUrlToLoad;
                    pendingUrlToLoad = null;
                }
                isMuted = muted;
            }
            if (mustDispose)
            {
                try { created.Dispose(); } catch { }
                return;
            }
            if (created == null || disposed) return;
            try
            {
                created.SetVolume(0);
                created.SetMute(isMuted);
                if (!string.IsNullOrEmpty(toLoad))
                {
                    created.LoadFile(toLoad, "replace");
                    if (userPaused) created.Pause();
                    else created.Play();
                }
            }
            catch { }
        });
    }

    public void SetTargetVolume(int vol)
    {
        targetVolume = Math.Max(0, Math.Min(100, vol));
        MpvPlayer p = player;
        if (p != null && !muted && fadeStarted)
        {
            int fv = CurrentFadedVolume();
            lastFadeVolApplied = fv;
            try { p.SetVolume(fv); } catch { }
        }
    }

    public void SetPaused(bool paused)
    {
        if (disposed || userPaused == paused) return;
        userPaused = paused;
        MpvPlayer p = player;
        if (paused)
        {
            pausedAtTick = Environment.TickCount;
            if (p != null)
            {
                try { p.Pause(); } catch { }
            }
        }
        else
        {
            if (fadeStarted && !fadeFinished && pausedAtTick != 0)
                fadeStartTick += unchecked(Environment.TickCount - pausedAtTick);
            if (p != null)
            {
                try
                {
                    p.Play();
                    if (fadeStarted && !muted)
                    {
                        int fv = CurrentFadedVolume();
                        lastFadeVolApplied = fv;
                        p.SetVolume(fv);
                    }
                }
                catch { }
            }
        }
        NotifyStateChanged();
    }

    public void SetMuted(bool m)
    {
        if (muted == m) return;
        muted = m;
        MpvPlayer p = player;
        if (p != null)
        {
            try
            {
                p.SetMute(m);
                p.SetVolume(m ? 0 : CurrentFadedVolume());
            }
            catch { }
        }
        NotifyStateChanged();
    }

    public void PlayTrack(Track track)
    {
        if (disposed || track == null) return;
        if (currentTrack != null && Track.SameIdentity(currentTrack, track)) return;

        bool wasAudible = (player != null && fadeStarted && !muted && !userPaused && lastFadeVolApplied > 0);
        currentTrack = track;
        hookSeeked = false;
        fadeStarted = false;
        fadeFinished = false;
        audiblyPlaying = false;
        hookSec = 0.0;
        int gen = Interlocked.Increment(ref loadGen);
        if (wasAudible)
        {
            fadingOut = true;
            fadeOutStartTick = Environment.TickCount;
            fadeOutStartVol = Math.Max(1, lastFadeVolApplied);
            fadeOutGen = gen;
            deferredSrcUrl = null;
            if (pollTimer != null && !pollTimer.Enabled) pollTimer.Start();
        }
        else
        {
            fadingOut = false;
            deferredSrcUrl = null;
            lastFadeVolApplied = -1;
        }
        NotifyStateChanged();

        EnsurePlayerWarmUp();

        string localPath = null;
        if (resolveLocalPath != null)
        {
            try { localPath = resolveLocalPath(track); } catch { localPath = null; }
        }
        if (!string.IsNullOrEmpty(localPath) && File.Exists(localPath))
        {
            StartLoadedUrl(gen, localPath);
            return;
        }
        if (!track.IsOnline && !string.IsNullOrEmpty(track.Src) && File.Exists(track.Src))
        {
            StartLoadedUrl(gen, track.Src);
            return;
        }
        if (track.IsOnline && !string.IsNullOrEmpty(track.VideoId))
        {
            string vid = track.VideoId;
            string cachedUrl = null;
            lock (sync)
            {
                resolvedUrlCache.TryGetValue(vid, out cachedUrl);
            }
            if (!string.IsNullOrEmpty(cachedUrl))
            {
                StartLoadedUrl(gen, cachedUrl);
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (disposed || gen != Interlocked.CompareExchange(ref loadGen, 0, 0)) return;
                StreamFormatInfo info = null;
                try
                {
                    info = YouTubeService.ResolveAudioStream(vid, delegate
                    {
                        return disposed || gen != Interlocked.CompareExchange(ref loadGen, 0, 0);
                    });
                }
                catch { info = null; }
                string resolved = info != null ? info.Url : null;
                if (string.IsNullOrEmpty(resolved)) return;
                lock (sync)
                {
                    resolvedUrlCache[vid] = resolved;
                }
                if (disposed || gen != Interlocked.CompareExchange(ref loadGen, 0, 0)) return;
                if (uiSync != null && !uiSync.IsDisposed && uiSync.IsHandleCreated)
                {
                    try
                    {
                        uiSync.BeginInvoke(new Action(delegate
                        {
                            StartLoadedUrl(gen, resolved);
                        }));
                    }
                    catch { }
                }
            });
        }
    }

    void StartLoadedUrl(int gen, string srcUrl)
    {
        if (disposed || gen != loadGen || string.IsNullOrEmpty(srcUrl)) return;
        if (pollTimer != null && !pollTimer.Enabled) pollTimer.Start();

        if (fadingOut && fadeOutGen == gen)
        {
            deferredSrcUrl = srcUrl;
            return;
        }
        CommitLoadNow(srcUrl);
    }

    void CommitLoadNow(string srcUrl)
    {
        if (disposed || string.IsNullOrEmpty(srcUrl)) return;
        MpvPlayer p;
        lock (sync)
        {
            if (disposed) return;
            p = player;
            if (p == null)
            {
                pendingUrlToLoad = srcUrl;
                return;
            }
            pendingUrlToLoad = null;
        }
        try
        {
            lastFadeVolApplied = 0;
            p.SetVolume(0);
            p.SetMute(muted);
            p.LoadFile(srcUrl, "replace");
            if (userPaused) p.Pause();
            else p.Play();
        }
        catch { }
    }

    void BeginFadeIn(MpvPlayer p)
    {
        fadeStarted = true;
        fadeFinished = false;
        fadeStartTick = Environment.TickCount;
        lastFadeVolApplied = -1;
        audiblyPlaying = true;
        if (muted && p != null)
        {
            try { p.SetVolume(0); } catch { }
        }
        NotifyStateChanged();
    }

    void OnPollTick(object sender, EventArgs e)
    {
        if (disposed) return;
        MpvPlayer p = player;
        if (p == null) return;

        if (fadingOut)
        {
            float fp = Math.Min(1f, Math.Max(0f, unchecked(Environment.TickCount - fadeOutStartTick) / 240f));
            float rem = (1f - fp) * (1f - fp);
            int fv = (muted || userPaused) ? 0 : (int)Math.Round(fadeOutStartVol * rem);
            if (fv != lastFadeVolApplied)
            {
                lastFadeVolApplied = fv;
                try { p.SetVolume(fv); } catch { }
            }
            if (fp >= 1f || muted || userPaused)
            {
                fadingOut = false;
                try { p.SetVolume(0); } catch { }
                lastFadeVolApplied = 0;
                if (!string.IsNullOrEmpty(deferredSrcUrl))
                {
                    string next = deferredSrcUrl;
                    deferredSrcUrl = null;
                    CommitLoadNow(next);
                }
            }
            return;
        }

        int st;
        try { st = p.playState; } catch { return; }

        if (!hookSeeked && (p.Loaded || st == 3))
        {
            double dur = p.Length > 0 ? p.Length : (currentTrack != null ? currentTrack.Dur : 0);
            hookSec = ComputeHookStartSec(dur);
            hookSeeked = true;
            hookSeekTick = Environment.TickCount;
            if (hookSec > 1.0)
            {
                try { p.Seek(hookSec); } catch { }
            }
            else if (!userPaused)
            {
                BeginFadeIn(p);
            }
            return;
        }

        if (userPaused) return;

        if (hookSeeked && !fadeStarted)
        {
            if (hookSec <= 1.0 || Math.Abs(p.Position - hookSec) < 2.5 ||
                unchecked(Environment.TickCount - hookSeekTick) >= 350)
            {
                BeginFadeIn(p);
            }
            return;
        }

        if (fadeStarted)
        {
            if (st == 8)
            {
                try
                {
                    p.Seek(hookSec);
                    p.Play();
                }
                catch { }
                BeginFadeIn(p);
                return;
            }
            if (!fadeFinished)
            {
                float f = Math.Min(1f, Math.Max(0f, unchecked(Environment.TickCount - fadeStartTick) / 550f));
                int v = muted ? 0 : (int)Math.Round(targetVolume * Util.SmoothStep(f));
                if (v != lastFadeVolApplied)
                {
                    lastFadeVolApplied = v;
                    try { p.SetVolume(v); } catch { }
                }
                if (f >= 1f)
                {
                    fadeFinished = true;
                    if (!muted)
                    {
                        try { p.SetVolume(targetVolume); } catch { }
                    }
                }
            }
        }
    }

    public void Dispose()
    {
        MpvPlayer p;
        lock (sync)
        {
            if (disposed) return;
            disposed = true;
            pendingUrlToLoad = null;
            p = player;
            player = null;
        }
        Interlocked.Increment(ref loadGen);
        if (pollTimer != null)
        {
            try { pollTimer.Stop(); pollTimer.Dispose(); } catch { }
            pollTimer = null;
        }
        if (p != null)
        {
            int startVol = (!muted && fadeStarted && lastFadeVolApplied > 0) ? lastFadeVolApplied : 0;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (startVol > 0)
                    {
                        for (int step = 2; step >= 0; step--)
                        {
                            try { p.SetVolume((startVol * step) / 3); } catch { }
                            Thread.Sleep(25);
                        }
                    }
                    p.Stop();
                    p.Dispose();
                }
                catch { }
            });
        }
    }
}

partial class AppWindow
{
    WrappedStoryOverlay EnsureWrappedOverlay()
    {
        if (wrappedOverlay == null)
        {
            wrappedOverlay = new WrappedStoryOverlay();
            wrappedOverlay.OnSlideChanged = OnWrappedSlideChanged;
            wrappedOverlay.OnSoundtrackMuteToggled = OnWrappedSoundtrackMuteToggled;
            wrappedOverlay.OnPlaybackPauseChanged = OnWrappedPauseChanged;
            wrappedOverlay.OnDismissed = OnWrappedOverlayDismissed;
            Controls.Add(wrappedOverlay);
        }
        return wrappedOverlay;
    }

    void OpenWrappedOverlay(WrappedSnapshot snap)
    {
        if (snap == null) return;
        CloseWrappedSoundtrack(false);

        bool canAudio = snap.HasAnySoundtrack && MpvPlayer.HasDll() &&
                        !ListenTogetherService.IsConnected && !MpvPlayer.BitPerfectMode;
        if (canAudio)
        {
            if (expectPlaying && EngOk)
            {
                wrappedPausedMain = true;
                expectPlaying = false;
                try { mpvEngine.Pause(); } catch { }
                UpdatePlayButton();
                RefreshPlayingFlag();
            }
            wrappedSoundtrack = new WrappedSoundtrackPlayer(this, PlayablePath, CurrentVolume, IsMuted);
            wrappedSoundtrack.OnStateChanged = SyncWrappedOverlaySoundtrackUi;
            wrappedSoundtrack.PlayTrack(snap.GetSoundtrackForSlide(0));
        }

        EnsureWrappedOverlay().ShowWrapped(this, snap, TitleBarHeight);
        SyncWrappedOverlaySoundtrackUi();
        SyncVolumeBallVisibility();
    }

    void OpenWrappedShareOverlay(WrappedSnapshot snap)
    {
        if (snap == null) return;
        CloseWrappedSoundtrack(false);
        EnsureWrappedOverlay().ShowWrappedShareOnly(this, snap, TitleBarHeight);
        SyncWrappedOverlaySoundtrackUi();
        SyncVolumeBallVisibility();
    }

    void OnWrappedPauseChanged(bool paused)
    {
        if (wrappedSoundtrack != null)
            wrappedSoundtrack.SetPaused(paused);
    }

    void OnWrappedSlideChanged(int slideIdx)
    {
        if (wrappedSoundtrack == null || wrappedOverlay == null || wrappedOverlay.Snapshot == null)
            return;
        wrappedSoundtrack.PlayTrack(wrappedOverlay.Snapshot.GetSoundtrackForSlide(slideIdx));
        SyncWrappedOverlaySoundtrackUi();
    }

    void OnWrappedSoundtrackMuteToggled(bool muted)
    {
        if (wrappedSoundtrack == null) return;
        wrappedSoundtrack.SetMuted(muted);
        SyncWrappedOverlaySoundtrackUi();
    }

    void OnWrappedOverlayDismissed()
    {
        CloseWrappedSoundtrack(true);
        SyncVolumeBallVisibility();
    }

    void SyncWrappedOverlaySoundtrackUi()
    {
        if (wrappedOverlay == null || wrappedOverlay.IsDisposed) return;
        wrappedOverlay.SetSoundtrackState(
            wrappedSoundtrack != null,
            wrappedSoundtrack != null && wrappedSoundtrack.IsMuted,
            wrappedSoundtrack != null && wrappedSoundtrack.IsLoading);
    }

    void CloseWrappedSoundtrack(bool resumeMain)
    {
        if (wrappedSoundtrack != null)
        {
            WrappedSoundtrackPlayer prev = wrappedSoundtrack;
            wrappedSoundtrack = null;
            prev.Dispose();
        }
        if (resumeMain && wrappedPausedMain)
        {
            wrappedPausedMain = false;
            if (!IsDisposed && !exiting && cur != null && EngOk)
            {
                expectPlaying = true;
                try { mpvEngine.Play(); } catch { }
                UpdatePlayButton();
                RefreshPlayingFlag();
            }
        }
        else
        {
            wrappedPausedMain = false;
        }
    }

    void DisposeWrappedSoundtrack()
    {
        CloseWrappedSoundtrack(false);
    }

    void SyncWrappedSoundtrackVolume()
    {
        if (wrappedSoundtrack != null)
            wrappedSoundtrack.SetTargetVolume(CurrentVolume);
    }
}
