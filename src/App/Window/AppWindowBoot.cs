using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class AppWindow
{
    internal void ActivateExistingInstance()
    {
        BringAppToFront();
        try
        {
            string f = Path.Combine(AppDir(), "launch_args.txt");
            if (File.Exists(f))
            {
                string[] lines = File.ReadAllLines(f, Encoding.UTF8);
                File.Delete(f);
                HandleLaunchArgs(lines);
            }
        }
        catch { }
    }

    void HandleLaunchArgs(string[] args)
    {
        if (args == null || args.Length == 0) return;
        List<string> files = new List<string>();
        foreach (string a in args)
        {
            if (string.IsNullOrEmpty(a)) continue;
            if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase)) continue;
            if (a.StartsWith("metrolist://", StringComparison.OrdinalIgnoreCase) ||
                a.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (HandleYouTubeDeepLink(a)) continue;
                if (a.StartsWith("metrolist://", StringComparison.OrdinalIgnoreCase))
                    OnDiscordJoinSecret(a);
            }
            else if (a.StartsWith("discord-", StringComparison.OrdinalIgnoreCase))
            {
                OnDiscordJoinSecret(a);
            }
            else if (File.Exists(a) && IsAudio(a))
            {
                files.Add(a);
            }
        }
        if (files.Count > 0) OpenPaths(files, true);
    }

    private static int trimBusy = 0;

    internal static void TrimWorkingSet()
    {
        TrimWorkingSet(false);
    }

    internal static void TrimWorkingSet(bool compactLoh)
    {
        if (System.Threading.Interlocked.CompareExchange(ref trimBusy, 1, 0) != 0) return;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                bool eco = Anim.EcoMode;
                if (compactLoh)
                {
                    System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(2, GCCollectionMode.Forced, true, true);
                }
                else
                {
                    GC.Collect(2, eco ? GCCollectionMode.Forced : GCCollectionMode.Optimized, false);
                }
                Process p = Process.GetCurrentProcess();
                long limitBytes = (eco ? 34L : 44L) * 1024L * 1024L;
                if (compactLoh || p.WorkingSet64 > limitBytes)
                {
                    SetProcessWorkingSetSize(p.Handle, (IntPtr)(-1), (IntPtr)(-1));
                }
            }
            catch { }
            finally
            {
                System.Threading.Interlocked.Exchange(ref trimBusy, 0);
            }
        });
    }

    void TrimTrimmableComponents(bool aggressive)
    {
        for (int i = 0; i < Controls.Count; i++)
        {
            IMemoryTrimmable tr = Controls[i] as IMemoryTrimmable;
            if (tr != null) tr.TrimMemory(aggressive);
        }
        if (island != null && !island.IsDisposed)
            island.TrimMemory(aggressive);
    }

    void TrimTransientMemoryForBackground()
    {
        TrimTrimmableComponents(true);
        Gfx.TrimArtistPolyCache();
        WebCache.TrimMemory();
        ArtLoader.TrimCaches(true);
        ArtLoader.DrainDisposeQueue();
        TrimWorkingSet(true);
    }

    internal void SetGpuAcceleration(bool on)
    {
        debugGpuAccel = on;
        Direct2DEngine.Enabled = on;
        Direct2DPresenter.ResetContentionBackoff();
        if (on) Direct2DEngine.WarmUp();
        Gfx.TrimArtistPolyCache();
        if (bar != null) bar.InvalidateBackdrop();
        if (list != null) list.Invalidate();
        if (bar != null) bar.Invalidate();
        if (playerView != null && playerView.Visible) playerView.Invalidate();
#if METROLIST_DEV
        if (fpsHud != null) fpsHud.Invalidate();
#endif
        SaveSettings();
        RefreshSettings();
    }

    void RunPostStartupTasks()
    {
        if (postStartupTasksRan || IsDisposed) return;
        postStartupTasksRan = true;
        AttachTaskbarThumbBar(false);
        AttachWindowsMediaControls();
        if (cornerResizeGrip != null && !cornerResizeGrip.IsDisposed)
        {
            cornerResizeGrip.AttachOwner(this);
            cornerResizeGrip.SyncVisibility(this, false);
        }
        if (volumeBall != null && !volumeBall.IsDisposed)
        {
            volumeBall.AttachOwner(this);
            volumeBall.SyncPosition(this);
            volumeBall.SyncVisibility(this, false);
        }
        EnsureAutoplayChipsLoaded();
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { IntegrationsService.RegisterProtocolHandlers(Application.ExecutablePath); } catch { }
            try { Gfx.WarmUpBootPipelines(); } catch { }
        });
        SyncDiscordPresence();
        ScanAsync(false);
        for (int i = 0; i < library.Count; i++) if (!library[i].Meta) metaQueue.Enqueue(library[i]);
        if (metaQueue.Count > 0) metaTimer.Start();

        int wnAttempts = 0;
        System.Windows.Forms.Timer wnT = new System.Windows.Forms.Timer();
        wnT.Interval = 1200;
        wnT.Tick += delegate
        {
            wnAttempts++;
            if (IsDisposed) { wnT.Stop(); wnT.Dispose(); return; }
            if (TryShowPendingWhatsNew() || wnAttempts >= 4)
            {
                wnT.Stop();
                wnT.Dispose();
                return;
            }
            wnT.Interval = 1500;
        };
        wnT.Start();

        System.Windows.Forms.Timer updT = new System.Windows.Forms.Timer();
        updT.Interval = 4000;
        updT.Tick += delegate
        {
            updT.Stop();
            updT.Dispose();
            if (!IsDisposed) CheckForUpdatesSilentlyOnStartup();
        };
        updT.Start();

        int trimPasses = 0;
        System.Windows.Forms.Timer trimT = new System.Windows.Forms.Timer();
        trimT.Interval = 3200;
        trimT.Tick += delegate
        {
            if (IsDisposed) { trimT.Stop(); trimT.Dispose(); return; }
            trimPasses++;
            ArtLoader.DrainDisposeQueue();
            if (bootWarmupDone) TrimWorkingSet();
            if (trimPasses >= 3)
            {
                trimT.Stop();
                trimT.Dispose();
            }
        };
        trimT.Start();
    }

    void StartBootPrewarm()
    {
        bootWarmupDone = false;
        bootWarmupRemaining = 2;
        Anim.WarmUp();
        if (debugGpuAccel) Direct2DPresenter.WarmUpUiFactory();

        if (mpvEngine != null && MpvPlayer.HasDll())
            mpvEngine.WarmUpAsync(OnBootWarmupPartDone);
        else
            OnBootWarmupPartDone();

        bool gpuOn = debugGpuAccel;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                if (gpuOn) Direct2DEngine.WarmUpPipelines();
                Gfx.WarmUpBootNonGdi();
            }
            catch { }
            finally
            {
                OnBootWarmupPartDone();
            }
        });
    }

    void OnBootWarmupPartDone()
    {
        if (Interlocked.Decrement(ref bootWarmupRemaining) == 0)
        {
            bootWarmupDone = true;
            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (!IsDisposed && bootContentReady)
                            TryCompleteStartupSplash(true);
                    }));
                }
            }
            catch { }
        }
    }

    void TryCompleteStartupSplash(bool contentReady)
    {
        if (contentReady) bootContentReady = true;
        if (startupSplashDone || startupSplash == null || !startupSplash.IsActive) return;
        if (bootContentReady)
        {
            if (!bootWarmupDone)
            {
                startupSplash.SetStatus("Warming audio & graphics...");
                return;
            }
            startupSplashDone = true;
            startupSplash.NotifyReady();
        }
    }
}
