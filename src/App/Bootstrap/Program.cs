using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Program
{
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int dwProcessId);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static Mutex singleInstanceMutex;

    static void CleanupOldUpdateBinary()
    {
        try
        {
            string oldPath = Application.ExecutablePath + ".old";
            if (File.Exists(oldPath)) File.Delete(oldPath);
        }
        catch { }
    }

    static string[] StripUpdaterArgs(string[] args, out bool isUpdatedRestart)
    {
        isUpdatedRestart = false;
        if (args == null || args.Length == 0) return args;
        List<string> clean = new List<string>(args.Length);
        for (int i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--updated", StringComparison.OrdinalIgnoreCase))
                isUpdatedRestart = true;
            else
                clean.Add(args[i]);
        }
        return clean.ToArray();
    }

    [STAThread]
    static void Main(string[] args)
    {
        try
        {
            if (!SetProcessDpiAwarenessContext(new IntPtr(-4)))
                SetProcessDPIAware();
        }
        catch
        {
            try { SetProcessDPIAware(); } catch { }
        }
        CleanupOldUpdateBinary();
        bool isUpdatedRestart;
        args = StripUpdaterArgs(args, out isUpdatedRestart);
        Dimensions.InitFromSettings();
        bool createdNew = true;
        singleInstanceMutex = new Mutex(true, BuildInfo.SingleInstanceMutexName, out createdNew);
        if (!createdNew && isUpdatedRestart)
        {
            for (int attempt = 0; attempt < 25 && !createdNew; attempt++)
            {
                try { singleInstanceMutex.Dispose(); } catch { }
                singleInstanceMutex = null;
                Thread.Sleep(200);
                singleInstanceMutex = new Mutex(true, BuildInfo.SingleInstanceMutexName, out createdNew);
            }
        }
        if (!createdNew)
        {
            try
            {
                if (args != null && args.Length > 0)
                {
                    List<string> pending = new List<string>();
                    foreach (string a in args) if (!string.IsNullOrEmpty(a)) pending.Add(a);
                    if (pending.Count > 0)
                    {
                        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), BuildInfo.AppDataFolderName);
                        Directory.CreateDirectory(dir);
                        File.WriteAllLines(Path.Combine(dir, "launch_args.txt"), pending.ToArray(), Encoding.UTF8);
                    }
                }
                try { AllowSetForegroundWindow(-1); } catch { }
                using (EventWaitHandle ev = EventWaitHandle.OpenExisting(BuildInfo.ActivateEventName))
                    ev.Set();
            }
            catch { }
            try { singleInstanceMutex.Dispose(); } catch { }
            singleInstanceMutex = null;
            return;
        }

        EventWaitHandle activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, BuildInfo.ActivateEventName);
        RegisteredWaitHandle regWait = null;
        Application.ThreadException += delegate(object s, ThreadExceptionEventArgs exArgs)
        {
            DiagnosticsLogService.RecordCrash("UIThread", exArgs.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs exArgs)
        {
            Exception uex = exArgs.ExceptionObject as Exception;
            if (uex != null) DiagnosticsLogService.RecordCrash("AppDomain", uex);
        };

        try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)(3072 | 12288); }
        catch { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
        ServicePointManager.DefaultConnectionLimit = 32;
        ServicePointManager.Expect100Continue = false;
        ServicePointManager.UseNagleAlgorithm = false;
        int wt, io;
        ThreadPool.GetMinThreads(out wt, out io);
        int targetMin = Math.Max(2, Math.Min(4, Environment.ProcessorCount * 2));
        ThreadPool.SetMinThreads(Math.Max(wt, targetMin), Math.Max(io, targetMin));
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            AppWindow mf = new AppWindow(args);
            regWait = ThreadPool.RegisterWaitForSingleObject(activateEvent, delegate(object state, bool timedOut)
            {
                if (timedOut || mf == null || mf.IsDisposed) return;
                try { mf.BeginInvoke(new Action(mf.ActivateExistingInstance)); } catch { }
            }, null, -1, false);
            Application.Run(mf);
        }
        finally
        {
            try { if (regWait != null) regWait.Unregister(null); } catch { }
            try { activateEvent.Dispose(); } catch { }
            if (singleInstanceMutex != null)
            {
                try { singleInstanceMutex.ReleaseMutex(); } catch { }
                try { singleInstanceMutex.Dispose(); } catch { }
                singleInstanceMutex = null;
            }
            try { Anim.Shutdown(); } catch { }
            try { AudioEndpointVolume.Shutdown(); } catch { }
            try { Direct2DEngine.Shutdown(); } catch { }
        }
    }
}
