using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Centered Material 3 modal for downloading, verifying, and installing mpv-2.dll (with DEV demo & live dry-run).
sealed class MpvInstallOverlay : SheetOverlayBase
{
    enum InstallState
    {
        Prompt,
        Downloading,
        Success,
        Error
    }

    public Action<bool> OnInstalled; // arg: wasDryRun
    public Action OnDismissed;

    readonly Func<float, bool> animSub;
    InstallState state = InstallState.Prompt;
    bool dryRunMode = false;
    bool animSubscribed = false;
    float progressFrac = 0f;
    double waveElapsedSec = 0.0;
    string statusText = "";
    string errorText = "";
    Rectangle cardRect, leftBtnRect, rightBtnRect;
    int hoverBtn = -1;   // 0=left, 1=right
    int pressedBtn = -1;
#if METROLIST_DEV
    bool simulatedDemo = false;
    double simElapsedSec = 0.0;
#endif

    protected override bool SupportsGpuSheet { get { return true; } }

    public bool IsDownloading { get { return Visible && state == InstallState.Downloading; } }

    public MpvInstallOverlay()
    {
        animSub = OnAnimTick;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) StopWaveAnim();
        base.Dispose(disposing);
    }

    void StartWaveAnim()
    {
        if (animSubscribed) return;
        animSubscribed = true;
        Anim.Subscribe(animSub, Anim.RateTier.High);
        Anim.Wake();
    }

    void StopWaveAnim()
    {
        if (!animSubscribed) return;
        animSubscribed = false;
        Anim.Unsubscribe(animSub);
    }

    bool OnAnimTick(float dt)
    {
        if (IsDisposed || !Visible || state != InstallState.Downloading)
        {
            StopWaveAnim();
            return false;
        }
        if (dt <= 0f || dt > 0.08f) dt = 0.016f;
        waveElapsedSec += dt;
#if METROLIST_DEV
        if (simulatedDemo)
        {
            simElapsedSec += dt;
            double total = 2.8;
            float f = (float)Math.Max(0.0, Math.Min(1.0, simElapsedSec / total));
            progressFrac = f;
            if (f < 0.14f) statusText = "Checking latest mpv release...";
            else if (f < 0.72f) statusText = string.Format("Downloading mpv package ({0:0.0} MB / 30.0 MB)...", (f - 0.14f) / 0.58f * 30.0f);
            else if (f < 0.90f) statusText = "Extracting mpv-2.dll...";
            else statusText = "Verifying PE binary signature...";
            if (simElapsedSec >= total)
            {
                simulatedDemo = false;
                progressFrac = 1f;
                state = InstallState.Success;
                statusText = "Simulated demo complete. No files were changed.";
                StopWaveAnim();
                Invalidate();
                return false;
            }
        }
#endif
        Invalidate();
        return true;
    }

    public void ShowInstallModal(Control host, bool dryRun, bool autoStart)
    {
        if (host == null || host.IsDisposed) return;
#if METROLIST_DEV
        simulatedDemo = false;
#endif
        dryRunMode = dryRun;
        state = InstallState.Prompt;
        progressFrac = 0f;
        waveElapsedSec = 0.0;
        statusText = dryRun
            ? "Runs a live GitHub download, zip extraction, and PE verification test without replacing your installed mpv-2.dll."
            : "Metrolist requires mpv-2.dll (~30 MB) to stream and play music. Download it automatically from GitHub?";
        errorText = "";
        hoverBtn = -1;
        pressedBtn = -1;
        StopWaveAnim();
        CaptureHostBackdrop(host);
        ComputeRects();
        AnimateSheetOpen("mpvDlg", 0f, 180, null);
        if (autoStart) BeginLiveDownload();
    }

#if METROLIST_DEV
    public void ShowSimulatedDemo(Control host)
    {
        if (host == null || host.IsDisposed) return;
        dryRunMode = true;
        simulatedDemo = true;
        simElapsedSec = 0.0;
        progressFrac = 0f;
        waveElapsedSec = 0.0;
        state = InstallState.Downloading;
        statusText = "Checking latest mpv release...";
        errorText = "";
        hoverBtn = -1;
        pressedBtn = -1;
        CaptureHostBackdrop(host);
        ComputeRects();
        AnimateSheetOpen("mpvDlg", 0f, 180, null);
        StartWaveAnim();
    }
#endif

    void BeginLiveDownload()
    {
#if METROLIST_DEV
        simulatedDemo = false;
#endif
        state = InstallState.Downloading;
        progressFrac = 0f;
        waveElapsedSec = 0.0;
        statusText = "Checking latest mpv release...";
        errorText = "";
        hoverBtn = -1;
        pressedBtn = -1;
        ComputeRects();
        StartWaveAnim();
        Invalidate();

        bool runDry = dryRunMode;
        MpvDownloader.DownloadAsync(
            delegate(string st, int pct)
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed || state != InstallState.Downloading) return;
                        statusText = st ?? "";
                        progressFrac = Math.Max(0f, Math.Min(1f, pct / 100f));
                        Invalidate();
                    }));
                }
                catch { }
            },
            delegate(bool success, string err)
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        StopWaveAnim();
                        if (success)
                        {
                            progressFrac = 1f;
                            state = InstallState.Success;
                            statusText = runDry
                                ? "Live download, extraction, and PE verification succeeded. Your installed mpv-2.dll was untouched."
                                : "mpv-2.dll was downloaded, verified, and installed successfully.";
                            if (OnInstalled != null) OnInstalled(runDry);
                        }
                        else
                        {
                            state = InstallState.Error;
                            errorText = string.IsNullOrEmpty(err) ? "Download failed. Please check your connection and try again." : err;
                            statusText = errorText;
                        }
                        ComputeRects();
                        Invalidate();
                    }));
                }
                catch { }
            },
            runDry);
    }

    public override bool HandleEscape()
    {
        if (!Visible || closing) return false;
        if (state == InstallState.Downloading) return true;
        CloseOverlay(false, delegate { if (OnDismissed != null) OnDismissed(); });
        return true;
    }

    public override void CloseOverlay()
    {
        if (state == InstallState.Downloading) return;
        CloseOverlay(false, null);
    }

    void CloseOverlay(bool immediate, Action afterClose)
    {
        StopWaveAnim();
        hoverBtn = -1;
        pressedBtn = -1;
        AnimateSheetClose("mpvDlg", 140, immediate, false, afterClose);
    }

    string TitleLabel()
    {
        if (state == InstallState.Downloading) return dryRunMode ? "Testing mpv-2.dll..." : "Downloading mpv-2.dll";
        if (state == InstallState.Success) return dryRunMode ? "Verification passed" : "mpv-2.dll installed";
        if (state == InstallState.Error) return "Download failed";
        return dryRunMode ? "Test mpv-2.dll download" : "mpv-2.dll required";
    }

    string RightBtnLabel()
    {
        if (state == InstallState.Prompt) return dryRunMode ? "Run Live Test" : "Download";
        if (state == InstallState.Downloading) return "Installing...";
        if (state == InstallState.Success) return "Done";
        return "Retry";
    }

    void ComputeRects()
    {
        int cardW = Math.Max(Dimensions.Dp(272), Math.Min(Math.Max(272, Width - Dimensions.Dp(40)), Dimensions.Dp(328)));
        int pad = Dimensions.Dp(22);
        int innerW = cardW - pad * 2;
        int hdrH = Dimensions.Dp(36);
        int btnH = Dimensions.Dp(36);

        string bodyTxt = state == InstallState.Error ? errorText : statusText;
        int bodyH = Txt.MeasureWrappedHeight(bodyTxt, Theme.Body, innerW, Dimensions.Dp(38));
        int barBlockH = state == InstallState.Downloading ? (Dimensions.Dp(18) + Dimensions.Dp(14)) : 0;

        int cardH = pad + hdrH + Dimensions.Dp(14) + barBlockH + bodyH + Dimensions.Dp(20) + btnH + Dimensions.Dp(16);
        int x = (Width - cardW) / 2;
        int y = Math.Max(Dimensions.Dp(8), (Height - cardH) / 2);
        cardRect = new Rectangle(x, y, cardW, cardH);

        int by = cardRect.Bottom - Dimensions.Dp(16) - btnH;
        string rLabel = RightBtnLabel();
        int rW = Math.Max(Dimensions.Dp(82), (int)Math.Ceiling(Txt.MeasureExact(rLabel, Theme.BodyBold)) + Dimensions.Dp(28));
        rightBtnRect = new Rectangle(cardRect.Right - pad - rW, by, rW, btnH);

        if (state == InstallState.Prompt || state == InstallState.Error)
        {
            string lLabel = state == InstallState.Error ? "Close" : "Not now";
            int lW = Math.Max(Dimensions.Dp(68), (int)Math.Ceiling(Txt.MeasureExact(lLabel, Theme.BodyBold)) + Dimensions.Dp(22));
            leftBtnRect = new Rectangle(rightBtnRect.Left - Dimensions.Dp(8) - lW, by, lW, btnH);
        }
        else
        {
            leftBtnRect = Rectangle.Empty;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        int next = -1;
        if (leftBtnRect != Rectangle.Empty && leftBtnRect.Contains(e.Location)) next = 0;
        else if (state != InstallState.Downloading && rightBtnRect.Contains(e.Location)) next = 1;
        bool outsideCanClose = state != InstallState.Downloading && !cardRect.Contains(e.Location);
        Cursor = (next >= 0 || outsideCanClose) ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverBtn) { hoverBtn = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Cursor = AppCursors.Default;
        if (hoverBtn != -1 || pressedBtn != -1) { hoverBtn = -1; pressedBtn = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (leftBtnRect != Rectangle.Empty && leftBtnRect.Contains(e.Location)) { pressedBtn = 0; Invalidate(); return; }
        if (state != InstallState.Downloading && rightBtnRect.Contains(e.Location)) { pressedBtn = 1; Invalidate(); return; }
        if (state != InstallState.Downloading && !cardRect.Contains(e.Location))
        {
            CloseOverlay(false, delegate { if (OnDismissed != null) OnDismissed(); });
            return;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        int prev = pressedBtn;
        pressedBtn = -1;
        Invalidate();
        if (prev == 0 && leftBtnRect != Rectangle.Empty && leftBtnRect.Contains(e.Location))
        {
            CloseOverlay(false, delegate { if (OnDismissed != null) OnDismissed(); });
            return;
        }
        if (prev == 1 && rightBtnRect.Contains(e.Location))
        {
            if (state == InstallState.Prompt || state == InstallState.Error)
                BeginLiveDownload();
            else if (state == InstallState.Success)
                CloseOverlay(false, delegate { if (OnDismissed != null) OnDismissed(); });
            return;
        }
        base.OnMouseUp(e);
    }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds,
        out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeRects();
        bool ok = DescribeScaleModalGpu(cardRect, 14, 0.94f, 148f, 112f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        int waveBucket = state == InstallState.Downloading ? (int)Math.Floor(waveElapsedSec * 60.0) : 0;
        contentSig = string.Concat(
            settledBounds.Width, "x", settledBounds.Height, "|", Dimensions.ScaleVersion, "|",
            M3Dialogs.ModalBg.ToArgb(), "|", Theme.Accent.ToArgb(), "|", Theme.Error.ToArgb(), "|",
            Theme.Text.ToArgb(), "|", Theme.LightMode ? 1 : 0, "|",
            (int)state, "|", dryRunMode ? 1 : 0, "|", (int)Math.Round(progressFrac * 200f), "|",
            waveBucket, "|", statusText, "|", errorText, "|", hoverBtn, "|", pressedBtn);
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        ComputeRects();
        PaintCard(g);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        ComputeRects();
        PaintScaleModalFallback(g, cardRect, 0.94f, 148f, 112f, PaintCard);
    }

    void PaintCard(Graphics g)
    {
        RectangleF cardRf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        M3Dialogs.DrawModalSurface(g, cardRf, 1f, Dimensions.DpF(24f), true);

        int pad = Dimensions.Dp(22);
        int innerW = cardRect.Width - pad * 2;
        int x = cardRect.X + pad;
        int y = cardRect.Y + pad;

        int badgeSz = Dimensions.Dp(36);
        RectangleF badgeRf = new RectangleF(x, y, badgeSz, badgeSz);
        Color badgeBg = state == InstallState.Error ? Theme.ErrorContainer : Theme.PrimaryContainer;
        Color badgeFg = state == InstallState.Error ? Theme.OnErrorContainer : Theme.OnPrimaryContainer;
        string iconName = state == InstallState.Error ? "close" : (state == InstallState.Success ? "check" : "download");
        using (SolidBrush bb = new SolidBrush(badgeBg))
            Gfx.FillRoundF(g, badgeRf, Dimensions.DpF(12f), bb);
        float icoSz = Dimensions.DpF(20f);
        MaterialIcons.Draw(g, iconName,
            new RectangleF(badgeRf.X + (badgeSz - icoSz) * 0.5f, badgeRf.Y + (badgeSz - icoSz) * 0.5f, icoSz, icoSz),
            badgeFg);

        int pctReserve = state == InstallState.Downloading ? Dimensions.Dp(42) : 0;
        Txt.Draw(g, TitleLabel(), Theme.TitleLarge, Theme.Text,
            new RectangleF(x + badgeSz + Dimensions.Dp(12), y, Math.Max(60, innerW - badgeSz - Dimensions.Dp(12) - pctReserve), badgeSz), 0);
        if (state == InstallState.Downloading)
        {
            string pctStr = string.Format("{0}%", (int)Math.Round(progressFrac * 100f));
            Txt.Draw(g, pctStr, Theme.BodyBold, Theme.Accent,
                new RectangleF(cardRect.Right - pad - pctReserve, y, pctReserve, badgeSz), 2);
        }
        y += badgeSz + Dimensions.Dp(14);

        if (state == InstallState.Downloading)
        {
            RectangleF barRf = new RectangleF(x, y, innerW, Dimensions.DpF(14f));
            Color trackCol = Color.FromArgb(145, Theme.PrimaryContainer);
            M3ProgressIndicators.DrawLinearWavy(g, barRf, progressFrac, waveElapsedSec, Theme.Accent, trackCol, Dimensions.DpF(3.5f), true);
            y += Dimensions.Dp(18) + Dimensions.Dp(14);
        }

        string bodyTxt = state == InstallState.Error ? errorText : statusText;
        Color bodyCol = state == InstallState.Error ? Theme.Error : Theme.Muted;
        int bodyH = Txt.MeasureWrappedHeight(bodyTxt, Theme.Body, innerW, Dimensions.Dp(38));
        Txt.DrawWrapped(g, bodyTxt, Theme.Body, bodyCol, new RectangleF(x, y, innerW, bodyH));

        if (leftBtnRect != Rectangle.Empty)
        {
            string lLabel = state == InstallState.Error ? "Close" : "Not now";
            if (hoverBtn == 0 || pressedBtn == 0)
            {
                Color lBg = M3Buttons.ApplyStateLayer(Color.Transparent, Theme.Text, hoverBtn == 0 ? 1f : 0f, pressedBtn == 0 ? 1f : 0f);
                using (SolidBrush lb = new SolidBrush(lBg))
                    Gfx.FillRoundF(g, leftBtnRect, leftBtnRect.Height * 0.5f, lb);
            }
            Txt.Draw(g, lLabel, Theme.BodyBold, Theme.Text, leftBtnRect, 1);
        }

        string rLabel = RightBtnLabel();
        if (state == InstallState.Downloading)
        {
            using (SolidBrush db = new SolidBrush(Theme.SurfaceContainerHigh))
                Gfx.FillRoundF(g, rightBtnRect, rightBtnRect.Height * 0.5f, db);
            Txt.Draw(g, rLabel, Theme.BodyBold, Color.FromArgb(115, Theme.Text), rightBtnRect, 1);
        }
        else
        {
            Color rBg = M3Buttons.ApplyStateLayer(Theme.Accent, Theme.OnAccent, hoverBtn == 1 ? 1f : 0f, pressedBtn == 1 ? 1f : 0f);
            using (SolidBrush rb = new SolidBrush(rBg))
                Gfx.FillRoundF(g, rightBtnRect, rightBtnRect.Height * 0.5f, rb);
            Txt.Draw(g, rLabel, Theme.BodyBold, Theme.OnAccent, rightBtnRect, 1);
        }
    }
}
