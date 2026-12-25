using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

class ServiceRowInfo
{
    public string Name;
    public string Status;
    public string Detail;
    public string MemoryText;
    public int StateLevel; // 2=active green, 1=idle/warm amber, 0=off muted
}

class ServiceResourceSnapshot
{
    public double CpuPercent;
    public long WorkingSetBytes;
    public long ManagedHeapBytes;
    public int ThreadCount;
    public double Fps;
    public double FrameMs;
    public double WorstFrameMs;
    public double IntervalMinFps;
    public double IntervalWorstFrameMs;
    public double WorstOverrunMs;
    public double IntervalWorstOverrunMs;
    public double IntervalWorstOverrunFrameMs;
    public int TargetHz;
    public bool EcoMode;
    public bool HighResTimer;
    public bool LoopActive;
    public string ActiveSection;
    public string ActiveActivity;
    public long GpuTotalOps;
    public long GpuOpsDelta;
    public List<ServiceRowInfo> Services = new List<ServiceRowInfo>();
}

class ResourceMonitorForm : Form
{
    sealed class SectionStat
    {
        public string Name;
        public double MinFps;
        public double WorstFrameMs;
        public double PeakCpu;
        public long PeakRamBytes;
        public int Samples;
        public int IssueCount;
        public string LastIssue;
    }

    public Func<ServiceResourceSnapshot> SnapshotProvider;
    public Action OnTrimMemory;
    public Action OnToggleEco;

    const int HistoryLen = 36;
    readonly System.Windows.Forms.Timer refreshTimer;
    readonly float[] fpsHist = new float[HistoryLen];
    readonly float[] cpuHist = new float[HistoryLen];
    readonly Dictionary<string, SectionStat> sectionStats = new Dictionary<string, SectionStat>(StringComparer.Ordinal);
    readonly List<string> sectionOrder = new List<string>();

    Form hostForm;
    ServiceResourceSnapshot snapshot;
    int histCount = 0;
    int histHead = 0;
    int scrollY = 0;
    int scrollTarget = 0;
    int maxScrollY = 0;
    bool allowClose = false;
    bool trackingAcquired = false;
    bool dragWin = false;
    bool resizing = false;
    Point dragStartScreen;
    Point dragOrigLoc;
    Size resizeOrigSize;
    bool hoverSnap, hoverReset, hoverClose, hoverTrim, hoverEco, hoverGrip;
    Rectangle headerRect, snapBtnRect, resetBtnRect, closeBtnRect, bodyClipRect, trimBtnRect, ecoBtnRect, gripRect;

    protected override bool ShowWithoutActivation { get { return true; } }

    public ResourceMonitorForm()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = "Metrolist [DEV] Resource Monitor";
        MinimumSize = new Size(300, 420);
        BackColor = Theme.Bg;

        refreshTimer = new System.Windows.Forms.Timer();
        refreshTimer.Interval = 750;
        refreshTimer.Tick += delegate
        {
            if (Visible && !IsDisposed)
                RefreshSnapshot();
        };
    }

    void SetFpsTracking(bool on)
    {
        if (on && !trackingAcquired)
        {
            trackingAcquired = true;
            Anim.AcquireFpsTracking();
        }
        else if (!on && trackingAcquired)
        {
            trackingAcquired = false;
            Anim.ReleaseFpsTracking();
        }
    }

    public void OpenBeside(Form host)
    {
        if (host == null || host.IsDisposed) return;
        hostForm = host;
        if (Owner != host) Owner = host;
        SetFpsTracking(true);
        PositionBesideHost();
        RefreshSnapshot();
        if (!Visible) Show(host);
        RefreshTheme();
        refreshTimer.Start();
        Invalidate();
    }

    public void ToggleBeside(Form host)
    {
        if (Visible)
        {
            refreshTimer.Stop();
            SetFpsTracking(false);
            Hide();
        }
        else
        {
            OpenBeside(host);
        }
    }

    public void PositionBesideHost()
    {
        if (hostForm == null || hostForm.IsDisposed) return;
        Screen scr = Screen.FromControl(hostForm);
        Rectangle wa = scr.WorkingArea;
        int targetW = Dimensions.Dp(360);
        int targetH = Math.Max(Dimensions.Dp(480), Math.Min(wa.Height, hostForm.Height));
        int gap = Dimensions.Dp(8);
        int x;
        if (hostForm.Right + gap + targetW <= wa.Right)
            x = hostForm.Right + gap;
        else if (hostForm.Left - gap - targetW >= wa.Left)
            x = hostForm.Left - gap - targetW;
        else
            x = Math.Max(wa.Left, wa.Right - targetW);
        int y = Math.Max(wa.Top, Math.Min(wa.Bottom - targetH, hostForm.Top));
        SetBounds(x, y, targetW, targetH);
    }

    public void ForceClose()
    {
        allowClose = true;
        refreshTimer.Stop();
        SetFpsTracking(false);
        Anim.Cancel(Anim.K(this, "monscroll"));
        if (!IsDisposed) Close();
    }

    public void ResetStats()
    {
        sectionStats.Clear();
        sectionOrder.Clear();
        histCount = 0;
        histHead = 0;
        scrollY = 0;
        scrollTarget = 0;
        snapshot = null;
        RefreshSnapshot();
    }

    public void RefreshTheme()
    {
        if (BackColor != Theme.Bg) BackColor = Theme.Bg;
        if (IsHandleCreated) Gfx.ApplyWindowChrome(Handle, !Theme.LightMode);
        Invalidate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            refreshTimer.Stop();
            SetFpsTracking(false);
            Hide();
            return;
        }
        refreshTimer.Stop();
        SetFpsTracking(false);
        base.OnFormClosing(e);
    }

    static string DetectHealthIssue(ServiceResourceSnapshot s, out int sev)
    {
        sev = 2;
        if (s == null) return "Waiting";
        int targetHz = s.TargetHz > 0 ? s.TargetHz : 60;
        int greenFloor = targetHz >= 60 ? 55 : Math.Max(12, (int)Math.Round(targetHz * 0.85));
        double lowFpsFloor = targetHz >= 60 ? 30.0 : Math.Max(10.0, targetHz * 0.60);
        double worstOverrun = s.LoopActive ? Math.Max(s.WorstOverrunMs, s.IntervalWorstOverrunMs) : s.IntervalWorstOverrunMs;
        double worstDisplayMs = (s.IntervalWorstOverrunMs >= s.WorstOverrunMs && s.IntervalWorstOverrunFrameMs > 0.5)
            ? s.IntervalWorstOverrunFrameMs
            : s.WorstFrameMs;
        if (s.CpuPercent >= 12.0) { sev = 0; return string.Format(CultureInfo.InvariantCulture, "CPU spike ({0:0.#}%)", s.CpuPercent); }
        if (s.LoopActive && s.Fps > 0.5 && s.Fps < lowFpsFloor) { sev = 0; return string.Format(CultureInfo.InvariantCulture, "Low FPS ({0:0})", s.Fps); }
        if (worstOverrun > 24.0) { sev = 0; return string.Format(CultureInfo.InvariantCulture, "Hitch ({0:0}ms)", worstDisplayMs); }
        if (s.WorkingSetBytes >= 110L * 1024L * 1024L) { sev = 1; return "RAM >110MB"; }
        if (s.LoopActive && s.Fps > 0.5 && s.Fps < greenFloor) { sev = 1; return string.Format(CultureInfo.InvariantCulture, "FPS dip ({0:0})", s.Fps); }
        if (worstOverrun > 12.0) { sev = 1; return string.Format(CultureInfo.InvariantCulture, "Frame >{0:0}ms", worstDisplayMs); }
        if (s.WorkingSetBytes >= 85L * 1024L * 1024L) { sev = 1; return "RAM >85MB"; }
        return "Smooth";
    }

    public void RefreshSnapshot()
    {
        if (SnapshotProvider != null)
        {
            try { snapshot = SnapshotProvider(); } catch { }
        }
        if (snapshot != null)
            RecordSample(snapshot);
        if (!IsDisposed) Invalidate();
    }

    void RecordSample(ServiceResourceSnapshot s)
    {
        fpsHist[histHead] = (float)Math.Max(0.0, s.Fps);
        cpuHist[histHead] = (float)Math.Max(0.0, Math.Min(100.0, s.CpuPercent));
        histHead = (histHead + 1) % HistoryLen;
        if (histCount < HistoryLen) histCount++;

        string sec = string.IsNullOrEmpty(s.ActiveSection) ? "Home" : s.ActiveSection;
        SectionStat st;
        if (!sectionStats.TryGetValue(sec, out st))
        {
            st = new SectionStat { Name = sec, MinFps = 9999.0 };
            sectionStats[sec] = st;
            sectionOrder.Insert(0, sec);
            while (sectionOrder.Count > 14)
            {
                string drop = sectionOrder[sectionOrder.Count - 1];
                sectionOrder.RemoveAt(sectionOrder.Count - 1);
                sectionStats.Remove(drop);
            }
        }
        st.Samples++;
        if (s.LoopActive && s.Fps > 0.5 && s.Fps < st.MinFps) st.MinFps = s.Fps;
        if (s.IntervalMinFps > 0.5 && s.IntervalMinFps < st.MinFps) st.MinFps = s.IntervalMinFps;
        if (s.LoopActive && s.WorstFrameMs > st.WorstFrameMs) st.WorstFrameMs = s.WorstFrameMs;
        if (s.IntervalWorstFrameMs > st.WorstFrameMs) st.WorstFrameMs = s.IntervalWorstFrameMs;
        if (s.CpuPercent > st.PeakCpu) st.PeakCpu = s.CpuPercent;
        if (s.WorkingSetBytes > st.PeakRamBytes) st.PeakRamBytes = s.WorkingSetBytes;

        int sev;
        string issue = DetectHealthIssue(s, out sev);
        if (sev < 2)
        {
            st.IssueCount++;
            st.LastIssue = issue;
        }
    }

    static string FmtMem(long bytes)
    {
        if (bytes < 0) return "0 KB";
        if (bytes < 1024L * 1024L) return string.Format(CultureInfo.InvariantCulture, "{0:0} KB", bytes / 1024.0);
        return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024.0 * 1024.0));
    }

    static Color StateColor(int level)
    {
        if (level >= 2) return Color.FromArgb(0x4A, 0xDE, 0x80);
        if (level == 1) return Color.FromArgb(0xFB, 0xBF, 0x24);
        return Theme.Muted;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (maxScrollY <= 0) return;
        Anim.SmoothScroll(this, "monscroll", scrollY, ref scrollTarget, -e.Delta * 0.65f, maxScrollY, 140,
            delegate(int v)
            {
                if (v != scrollY)
                {
                    scrollY = v;
                    if (!bodyClipRect.IsEmpty) Invalidate(bodyClipRect);
                    else Invalidate();
                }
            });
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragWin)
        {
            Point cur = Cursor.Position;
            Location = new Point(dragOrigLoc.X + (cur.X - dragStartScreen.X), dragOrigLoc.Y + (cur.Y - dragStartScreen.Y));
            return;
        }
        if (resizing)
        {
            Point cur = Cursor.Position;
            Size = new Size(
                Math.Max(MinimumSize.Width, resizeOrigSize.Width + (cur.X - dragStartScreen.X)),
                Math.Max(MinimumSize.Height, resizeOrigSize.Height + (cur.Y - dragStartScreen.Y)));
            return;
        }
        bool hs = !snapBtnRect.IsEmpty && snapBtnRect.Contains(e.Location);
        bool hr = !resetBtnRect.IsEmpty && resetBtnRect.Contains(e.Location);
        bool hc = !closeBtnRect.IsEmpty && closeBtnRect.Contains(e.Location);
        bool ht = !trimBtnRect.IsEmpty && trimBtnRect.Contains(e.Location);
        bool he = !ecoBtnRect.IsEmpty && ecoBtnRect.Contains(e.Location);
        bool hg = !gripRect.IsEmpty && gripRect.Contains(e.Location);
        bool chg = hs != hoverSnap || hr != hoverReset || hc != hoverClose || ht != hoverTrim || he != hoverEco || hg != hoverGrip;
        hoverSnap = hs; hoverReset = hr; hoverClose = hc; hoverTrim = ht; hoverEco = he; hoverGrip = hg;
        Cursor = hg ? AppCursors.SizeNWSE : ((hs || hr || hc || ht || he) ? AppCursors.Hand : AppCursors.Default);
        if (chg) Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverSnap || hoverReset || hoverClose || hoverTrim || hoverEco || hoverGrip)
        {
            hoverSnap = hoverReset = hoverClose = hoverTrim = hoverEco = hoverGrip = false;
            if (!dragWin && !resizing) Cursor = AppCursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;

        if (!gripRect.IsEmpty && gripRect.Contains(e.Location))
        {
            resizing = true;
            dragStartScreen = Cursor.Position;
            resizeOrigSize = Size;
            Capture = true;
            return;
        }
        if (closeBtnRect.Contains(e.Location)) { refreshTimer.Stop(); SetFpsTracking(false); Hide(); return; }
        if (snapBtnRect.Contains(e.Location)) { PositionBesideHost(); return; }
        if (resetBtnRect.Contains(e.Location)) { ResetStats(); return; }
        if (trimBtnRect.Contains(e.Location)) { if (OnTrimMemory != null) OnTrimMemory(); RefreshSnapshot(); return; }
        if (ecoBtnRect.Contains(e.Location)) { if (OnToggleEco != null) OnToggleEco(); RefreshSnapshot(); return; }
        if (headerRect.Contains(e.Location))
        {
            dragWin = true;
            dragStartScreen = Cursor.Position;
            dragOrigLoc = Location;
            Capture = true;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (dragWin || resizing)
        {
            dragWin = false;
            resizing = false;
            Capture = false;
        }
    }

    void DrawHeaderPill(Graphics g, Rectangle r, string text, bool hot)
    {
        Color bg = hot ? Theme.Hover(Theme.SurfaceContainerHigh, Theme.Text, 0.14f) : Theme.SurfaceContainerHigh;
        using (SolidBrush b = new SolidBrush(bg))
            Gfx.FillRoundF(g, r, r.Height * 0.5f, b);
        Txt.DrawExact(g, text, Theme.LabelSmall, Theme.Text, r, 1);
    }

    void DrawMetricCard(Graphics g, Rectangle r, string title, string value, string sub, Color dotCol)
    {
        using (SolidBrush cb = new SolidBrush(Theme.SurfaceContainerHigh))
            Gfx.FillRoundF(g, r, Dimensions.DpF(12f), cb);

        int padX = Dimensions.Dp(10);
        int padY = Dimensions.Dp(7);
        float dotS = Dimensions.DpF(6.5f);
        using (SolidBrush db = new SolidBrush(dotCol))
            g.FillEllipse(db, r.X + padX, r.Y + padY + Dimensions.DpF(3.5f), dotS, dotS);

        Txt.DrawExact(g, title, Theme.Small, Theme.Muted,
            new RectangleF(r.X + padX + dotS + Dimensions.DpF(5f), r.Y + padY, Math.Max(20f, r.Width - padX * 2 - dotS - 5f), Dimensions.DpF(14f)), 0);
        Txt.DrawExact(g, value, Theme.BodyBold, Theme.Text,
            new RectangleF(r.X + padX, r.Y + padY + Dimensions.DpF(16f), Math.Max(20f, r.Width - padX * 2), Dimensions.DpF(18f)), 0);
        Txt.DrawExact(g, sub, Theme.LabelSmall, Theme.Muted,
            new RectangleF(r.X + padX, r.Y + padY + Dimensions.DpF(34f), Math.Max(20f, r.Width - padX * 2), Dimensions.DpF(13f)), 0);
    }

    void DrawSparklines(Graphics g, Rectangle r, double targetHz)
    {
        using (SolidBrush cb = new SolidBrush(Theme.SurfaceContainerHigh))
            Gfx.FillRoundF(g, r, Dimensions.DpF(12f), cb);

        int padX = Dimensions.Dp(10);
        int hdrH = Dimensions.Dp(15);
        Txt.DrawExact(g, "FPS (green) vs CPU % (accent)", Theme.LabelSmall, Theme.Muted,
            new RectangleF(r.X + padX, r.Y + Dimensions.Dp(4), r.Width - padX * 2, hdrH), 0);

        RectangleF plot = new RectangleF(r.X + padX, r.Y + hdrH + Dimensions.Dp(4), r.Width - padX * 2, Math.Max(8f, r.Height - hdrH - Dimensions.Dp(10)));
        using (Pen gridP = new Pen(Color.FromArgb(30, Theme.Text), 1f))
            g.DrawLine(gridP, plot.X, plot.Bottom, plot.Right, plot.Bottom);

        if (histCount < 2) return;
        float maxFps = Math.Max(60f, (float)targetHz);
        PointF[] fpsPts = new PointF[histCount];
        PointF[] cpuPts = new PointF[histCount];
        int start = (histHead - histCount + HistoryLen) % HistoryLen;
        for (int i = 0; i < histCount; i++)
        {
            int idx = (start + i) % HistoryLen;
            float px = plot.X + (histCount > 1 ? (plot.Width * i / (histCount - 1)) : 0f);
            float fNorm = Math.Max(0f, Math.Min(1f, fpsHist[idx] / maxFps));
            float cNorm = Math.Max(0f, Math.Min(1f, cpuHist[idx] / 25f));
            fpsPts[i] = new PointF(px, plot.Bottom - fNorm * plot.Height);
            cpuPts[i] = new PointF(px, plot.Bottom - cNorm * plot.Height);
        }
        using (Pen fp = new Pen(Color.FromArgb(0x4A, 0xDE, 0x80), 1.6f))
            g.DrawLines(fp, fpsPts);
        using (Pen cp = new Pen(Theme.Accent, 1.5f))
            g.DrawLines(cp, cpuPts);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        int padX = Dimensions.Dp(12);
        int hdrH = Dimensions.Dp(34);
        int contentW = Math.Max(120, Width - padX * 2);
        ServiceResourceSnapshot s = snapshot ?? new ServiceResourceSnapshot();
        bool bodyOnly = !bodyClipRect.IsEmpty && e.ClipRectangle.Width > 0 && e.ClipRectangle.Height > 0 && bodyClipRect.Contains(e.ClipRectangle);

        if (!bodyOnly)
        {
            g.Clear(Theme.Bg);
            using (Pen bp = new Pen(Color.FromArgb(55, Theme.OutlineVariant), 1f))
                g.DrawRectangle(bp, 0, 0, Width - 1, Height - 1);

            headerRect = new Rectangle(0, 0, Width, hdrH);
            using (SolidBrush hb = new SolidBrush(Theme.SurfaceContainer))
                g.FillRectangle(hb, headerRect);

            int closeSz = Dimensions.Dp(24);
            int pillH = Dimensions.Dp(20);
            int pillGap = Dimensions.Dp(6);
            int yHdrCenter = (hdrH - pillH) / 2;
            closeBtnRect = new Rectangle(Width - Dimensions.Dp(8) - closeSz, (hdrH - closeSz) / 2, closeSz, closeSz);
            resetBtnRect = new Rectangle(closeBtnRect.Left - pillGap - Dimensions.Dp(44), yHdrCenter, Dimensions.Dp(44), pillH);
            snapBtnRect = new Rectangle(resetBtnRect.Left - pillGap - Dimensions.Dp(42), yHdrCenter, Dimensions.Dp(42), pillH);

            DrawHeaderPill(g, snapBtnRect, "Snap", hoverSnap);
            DrawHeaderPill(g, resetBtnRect, "Reset", hoverReset);
            if (hoverClose)
            {
                using (SolidBrush hcb = new SolidBrush(Color.FromArgb(35, Theme.Text)))
                    g.FillEllipse(hcb, closeBtnRect);
            }
            float cIco = Dimensions.DpF(14f);
            Ico.Draw(g, IK.Close, new RectangleF(closeBtnRect.X + (closeSz - cIco) * 0.5f, closeBtnRect.Y + (closeSz - cIco) * 0.5f, cIco, cIco), Theme.Text);
            Txt.DrawExact(g, "Resource Monitor", Theme.BodyBold, Theme.Text,
                new RectangleF(padX, 0, Math.Max(40, snapBtnRect.Left - padX - 6), hdrH), 0);

            int curY = hdrH + Dimensions.Dp(8);

            // Active section + live health detector card
            int secH = Dimensions.Dp(46);
            Rectangle secRect = new Rectangle(padX, curY, contentW, secH);
            using (SolidBrush sb = new SolidBrush(Theme.SurfaceContainer))
                Gfx.FillRoundF(g, secRect, Dimensions.DpF(12f), sb);

            int healthSev;
            string healthText = DetectHealthIssue(s, out healthSev);
            Color healthCol = StateColor(healthSev);
            int badgeW = Math.Max(Dimensions.Dp(64), (int)Math.Ceiling(Txt.MeasureExact(healthText, Theme.LabelSmall)) + Dimensions.Dp(14));
            Rectangle badgeR = new Rectangle(secRect.Right - Dimensions.Dp(8) - badgeW, secRect.Y + Dimensions.Dp(6), badgeW, Dimensions.Dp(18));
            using (SolidBrush bb = new SolidBrush(Color.FromArgb(34, healthCol)))
                Gfx.FillRoundF(g, badgeR, badgeR.Height * 0.5f, bb);
            Txt.DrawExact(g, healthText, Theme.LabelSmall, healthCol, badgeR, 1);

            Txt.Draw(g, string.IsNullOrEmpty(s.ActiveSection) ? "Home" : s.ActiveSection, Theme.BodyBold, Theme.Text,
                new RectangleF(secRect.X + Dimensions.Dp(10), secRect.Y + Dimensions.Dp(5), Math.Max(40, badgeR.Left - secRect.X - Dimensions.Dp(14)), Dimensions.Dp(18)), 0);
            Txt.Draw(g, string.IsNullOrEmpty(s.ActiveActivity) ? "Idle" : s.ActiveActivity, Theme.LabelSmall, Theme.Muted,
                new RectangleF(secRect.X + Dimensions.Dp(10), secRect.Y + Dimensions.Dp(24), Math.Max(40, contentW - Dimensions.Dp(20)), Dimensions.Dp(16)), 0);
            curY += secH + Dimensions.Dp(8);

            // 2x2 summary grid
            int gap = Dimensions.Dp(8);
            int cardW = Math.Max(60, (contentW - gap) / 2);
            int cardH = Dimensions.Dp(54);
            Color cpuCol = s.CpuPercent < 3.0 ? Color.FromArgb(0x4A, 0xDE, 0x80) : (s.CpuPercent < 10.0 ? Color.FromArgb(0xFB, 0xBF, 0x24) : Color.FromArgb(0xF8, 0x71, 0x71));
            Color ramCol = s.WorkingSetBytes < 70L * 1024L * 1024L ? Color.FromArgb(0x4A, 0xDE, 0x80) : (s.WorkingSetBytes < 140L * 1024L * 1024L ? Color.FromArgb(0xFB, 0xBF, 0x24) : Color.FromArgb(0xF8, 0x71, 0x71));
            Color fpsCol = FpsHudControl.StatusColorForFps(s.Fps, s.Fps > 0.5);

            DrawMetricCard(g, new Rectangle(padX, curY, cardW, cardH),
                "CPU Usage", string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.CpuPercent),
                s.HighResTimer ? "Hi-Res Timer" : "Sleep Timer", cpuCol);
            DrawMetricCard(g, new Rectangle(padX + cardW + gap, curY, cardW, cardH),
                "Memory (RAM)", FmtMem(s.WorkingSetBytes),
                "Heap " + FmtMem(s.ManagedHeapBytes), ramCol);
            DrawMetricCard(g, new Rectangle(padX, curY + cardH + gap, cardW, cardH),
                "FPS / Frame", s.Fps > 0.5 ? string.Format(CultureInfo.InvariantCulture, "{0:0} FPS ({1:0.#}ms)", s.Fps, s.FrameMs) : ("Target " + s.TargetHz + " Hz"),
                "Worst " + string.Format(CultureInfo.InvariantCulture, "{0:0.#}ms", s.WorstFrameMs), fpsCol);
            DrawMetricCard(g, new Rectangle(padX + cardW + gap, curY + cardH + gap, cardW, cardH),
                "Threads / GPU", s.ThreadCount + " threads",
                Direct2DEngine.IsActive ? ("D2D ops: " + s.GpuTotalOps + " (+" + s.GpuOpsDelta + ")") : "CPU GDI+ mode", Theme.Accent);
            curY += cardH * 2 + gap + Dimensions.Dp(8);

            int sparkH = Dimensions.Dp(46);
            DrawSparklines(g, new Rectangle(padX, curY, contentW, sparkH), Math.Max(60, s.TargetHz));
            curY += sparkH + Dimensions.Dp(8);

            // Footer buttons
            int footerH = Dimensions.Dp(34);
            int footerY = Height - Dimensions.Dp(12) - footerH;
            int fBtnW = Math.Max(60, (contentW - gap) / 2);
            trimBtnRect = new Rectangle(padX, footerY, fBtnW, footerH);
            ecoBtnRect = new Rectangle(padX + fBtnW + gap, footerY, fBtnW, footerH);
            using (SolidBrush tb = new SolidBrush(hoverTrim ? Theme.Hover(Theme.SecondaryContainer, Theme.OnSecondaryContainer, 0.12f) : Theme.SecondaryContainer))
                Gfx.FillRoundF(g, trimBtnRect, footerH * 0.5f, tb);
            Txt.DrawExact(g, "Trim RAM", Theme.SmallBold, Theme.OnSecondaryContainer, trimBtnRect, 1);

            Color ecoBase = s.EcoMode ? Theme.PrimaryContainer : Theme.SurfaceContainerHigh;
            Color ecoFg = s.EcoMode ? Theme.OnPrimaryContainer : Theme.Text;
            using (SolidBrush eb = new SolidBrush(hoverEco ? Theme.Hover(ecoBase, ecoFg, 0.12f) : ecoBase))
                Gfx.FillRoundF(g, ecoBtnRect, footerH * 0.5f, eb);
            Txt.DrawExact(g, s.EcoMode ? "Eco: ON" : "Eco: OFF", Theme.SmallBold, ecoFg, ecoBtnRect, 1);

            int listBottom = footerY - Dimensions.Dp(8);
            bodyClipRect = new Rectangle(padX, curY, contentW, Math.Max(20, listBottom - curY));
        }
        else
        {
            using (SolidBrush bgb = new SolidBrush(Theme.Bg))
                g.FillRectangle(bgb, bodyClipRect);
        }

        int hdrItemH = Dimensions.Dp(20);
        int secRowH = Dimensions.Dp(40);
        int srvRowH = Dimensions.Dp(48);
        int itemGap = Dimensions.Dp(5);
        int srvCount = s.Services != null ? s.Services.Count : 0;
        int secCount = sectionOrder.Count;
        int totalBodyH = hdrItemH + (secCount * (secRowH + itemGap)) + Dimensions.Dp(6) + hdrItemH + (srvCount * (srvRowH + itemGap));
        maxScrollY = Math.Max(0, totalBodyH - bodyClipRect.Height);
        Anim.ClampScroll(this, "monscroll", ref scrollY, ref scrollTarget, maxScrollY);

        GraphicsState listSt = g.Save();
        g.SetClip(bodyClipRect, CombineMode.Intersect);
        int y = bodyClipRect.Y - scrollY;

        Txt.DrawExact(g, "Visited Sections (" + secCount + ")", Theme.LabelSmall, Theme.Accent,
            new RectangleF(bodyClipRect.X, y, bodyClipRect.Width, hdrItemH), 0);
        y += hdrItemH;
        for (int i = 0; i < secCount; i++)
        {
            SectionStat st;
            if (!sectionStats.TryGetValue(sectionOrder[i], out st)) { y += secRowH + itemGap; continue; }
            if (y + secRowH >= bodyClipRect.Top && y <= bodyClipRect.Bottom)
            {
                Rectangle rr = new Rectangle(bodyClipRect.X, y, bodyClipRect.Width, secRowH);
                M3Cards.DrawSegmentedItem(g, rr, i == 0, i == secCount - 1, Dimensions.DpF(10f), Dimensions.DpF(4f), Theme.SurfaceContainerHigh, 0f);
                Color dot = st.IssueCount > 0 ? Color.FromArgb(0xFB, 0xBF, 0x24) : Color.FromArgb(0x4A, 0xDE, 0x80);
                float ds = Dimensions.DpF(6.5f);
                using (SolidBrush db = new SolidBrush(dot))
                    g.FillEllipse(db, rr.X + Dimensions.Dp(9), rr.Y + Dimensions.Dp(10), ds, ds);

                string fpsMinStr = st.MinFps < 9000.0 ? string.Format(CultureInfo.InvariantCulture, "Min {0:0}fps", st.MinFps) : "Idle";
                string statLine = string.Format(CultureInfo.InvariantCulture, "{0} | Worst {1:0}ms | Peak {2:0.#}% | {3}",
                    fpsMinStr, st.WorstFrameMs, st.PeakCpu, FmtMem(st.PeakRamBytes));
                string rightTag = st.IssueCount > 0 ? (st.IssueCount + "x " + (st.LastIssue ?? "Issue")) : "OK";
                int rw = Dimensions.Dp(102);
                Txt.Draw(g, st.Name, Theme.SmallBold, Theme.Text,
                    new RectangleF(rr.X + Dimensions.Dp(21), rr.Y + Dimensions.Dp(4), Math.Max(40, rr.Width - rw - Dimensions.Dp(28)), Dimensions.Dp(16)), 0);
                Txt.DrawExact(g, rightTag, Theme.LabelSmall, dot,
                    new RectangleF(rr.Right - rw - Dimensions.Dp(8), rr.Y + Dimensions.Dp(4), rw, Dimensions.Dp(16)), 2);
                Txt.Draw(g, statLine, Theme.LabelSmall, Theme.Muted,
                    new RectangleF(rr.X + Dimensions.Dp(21), rr.Y + Dimensions.Dp(21), Math.Max(40, rr.Width - rw - Dimensions.Dp(28)), Dimensions.Dp(14)), 0);
            }
            y += secRowH + itemGap;
        }

        y += Dimensions.Dp(6);
        Txt.DrawExact(g, "Services & Caches", Theme.LabelSmall, Theme.Accent,
            new RectangleF(bodyClipRect.X, y, bodyClipRect.Width, hdrItemH), 0);
        y += hdrItemH;
        for (int i = 0; i < srvCount; i++)
        {
            ServiceRowInfo row = s.Services[i];
            if (y + srvRowH >= bodyClipRect.Top && y <= bodyClipRect.Bottom)
            {
                Rectangle rr = new Rectangle(bodyClipRect.X, y, bodyClipRect.Width, srvRowH);
                M3Cards.DrawSegmentedItem(g, rr, i == 0, i == srvCount - 1, Dimensions.DpF(10f), Dimensions.DpF(4f), Theme.SurfaceContainerHigh, 0f);
                Color dotCol = StateColor(row.StateLevel);
                float dSz = Dimensions.DpF(7f);
                using (SolidBrush db = new SolidBrush(dotCol))
                    g.FillEllipse(db, rr.X + Dimensions.Dp(9), rr.Y + Dimensions.Dp(11), dSz, dSz);

                int rightW = Dimensions.Dp(108);
                float tx = rr.X + Dimensions.Dp(21);
                float tw = Math.Max(40f, rr.Right - rightW - tx - Dimensions.Dp(6));
                Txt.Draw(g, row.Name ?? "", Theme.SmallBold, Theme.Text, new RectangleF(tx, rr.Y + Dimensions.Dp(6), tw, Dimensions.Dp(16)), 0);
                Txt.Draw(g, row.Detail ?? "", Theme.LabelSmall, Theme.Muted, new RectangleF(tx, rr.Y + Dimensions.Dp(24), tw, Dimensions.Dp(15)), 0);
                Txt.DrawExact(g, row.Status ?? "", Theme.LabelSmall, dotCol, new RectangleF(rr.Right - rightW - Dimensions.Dp(8), rr.Y + Dimensions.Dp(6), rightW, Dimensions.Dp(16)), 2);
                Txt.DrawExact(g, row.MemoryText ?? "", Theme.LabelSmall, Theme.Muted, new RectangleF(rr.Right - rightW - Dimensions.Dp(8), rr.Y + Dimensions.Dp(24), rightW, Dimensions.Dp(15)), 2);
            }
            y += srvRowH + itemGap;
        }
        g.Restore(listSt);

        if (!bodyOnly)
        {
            int gSz = Dimensions.Dp(12);
            gripRect = new Rectangle(Width - gSz, Height - gSz, gSz, gSz);
            using (Pen gp = new Pen(Color.FromArgb(hoverGrip ? 190 : 85, Theme.Muted), 1.2f))
            {
                g.DrawLine(gp, Width - 3, Height - 9, Width - 9, Height - 3);
                g.DrawLine(gp, Width - 3, Height - 5, Width - 5, Height - 3);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            refreshTimer.Stop();
            refreshTimer.Dispose();
            SetFpsTracking(false);
        }
        base.Dispose(disposing);
    }
}
