using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// Full in-app Material 3 Expressive update screen (matches upstream App update / Installing flow).
sealed partial class AppUpdateOverlay : Control, IUiComponent, IOverlayComponent
{
    internal enum UpdateScreenState
    {
        Checking = 0,
        UpToDate = 1,
        Available = 2,
        Downloading = 3,
        Installing = 4,
        FallbackSaved = 5,
        Error = 6
    }

    internal sealed class LinkSpan
    {
        public int Start;
        public int Length;
        public string Url;
        public string Display;
    }

    internal sealed class ChangelogBlock
    {
        public int Kind; // 0 = Paragraph, 1 = H1, 2 = H2, 3 = Bullet
        public string Text = "";
        public List<LinkSpan> Links = new List<LinkSpan>();
    }

    internal struct LinkHit
    {
        public RectangleF Rect;
        public string Url;
    }

    static readonly Regex RxInlineLink = new Regex(
        @"(https://[^\s\)\]>""',;]+|@[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?)",
        RegexOptions.Compiled);

    public Action OnDismissed;
    public Action<AppUpdateReleaseInfo> OnReleaseChecked;
    public Action OnRestartRequested;

    int bottomContentPad;
    public int BottomContentPad
    {
        get { return bottomContentPad; }
        set
        {
            int next = Math.Max(0, value);
            if (bottomContentPad != next)
            {
                bottomContentPad = next;
                if (Visible && !IsDisposed) Invalidate();
            }
        }
    }

    public bool IsOpen { get { return Visible && !closing; } }

    UpdateScreenState state = UpdateScreenState.Checking;
    AppUpdateReleaseInfo currentInfo;
    DateTime lastCheckUtc = DateTime.MinValue;
    List<ChangelogBlock> changelogBlocks = new List<ChangelogBlock>();
    float downloadProgress;
    string statusCaption = "";
    string errorMessage = "";
    string fallbackPath = "";
    volatile bool cancelRequested;

    float openAnim;
    bool closing;
    float scrollY;
    float scrollTargetY;
    float maxScrollY;
    readonly TouchScroller touchScroll = new TouchScroller();

    double waveElapsedSec;
    Func<float, bool> waveSub;
#if METROLIST_DEV
    System.Windows.Forms.Timer demoTimer;
    int demoStep;
#endif

    Rectangle backBtnRect;
    Rectangle ctaBtnRect;
    Rectangle waveBarInvalidateRect;
    readonly List<LinkHit> linkHits = new List<LinkHit>();
    int hoverKind; // 0 none, 1 back, 2 cta, 3 link
    int pressedKind;
    string hoverLinkUrl = "";

    public AppUpdateOverlay()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Visible = false;
        BackColor = Theme.Bg;
        waveSub = OnWaveTick;
    }

    public void OpenScreen(AppUpdateReleaseInfo preloaded, DateTime lastCheckedUtc, bool autoStartDownload)
    {
        lastCheckUtc = lastCheckedUtc;
        closing = false;
        cancelRequested = false;
        scrollY = 0f;
        scrollTargetY = 0f;
        maxScrollY = 0f;
        hoverKind = 0;
        pressedKind = 0;
        hoverLinkUrl = "";
        fallbackPath = "";
        errorMessage = "";
        downloadProgress = 0f;
        BackColor = Theme.Bg;

        if (preloaded != null)
        {
            ApplyReleaseInfo(preloaded);
            if (preloaded.CheckedAtUtc > lastCheckUtc)
                lastCheckUtc = preloaded.CheckedAtUtc;
        }
        else
        {
            currentInfo = null;
            changelogBlocks.Clear();
            SetState(UpdateScreenState.Checking, "Checking GitHub releases...");
        }

        if (!Visible)
        {
            openAnim = 0f;
            Visible = true;
        }
        BringToFront();
        Focus();
        Anim.Run(Anim.K(this, "updOpen"), openAnim, 1f, 180, Anim.OutQuart, delegate(float v)
        {
            if (IsDisposed) return;
            openAnim = v;
            Invalidate();
        }, null);

        if (preloaded == null)
            BeginCheck();
        else if (autoStartDownload && preloaded.IsUpdateAvailable && !string.IsNullOrEmpty(preloaded.AssetUrl))
            BeginDownload();
        else
            Invalidate();
    }

#if METROLIST_DEV
    void StopDemoTimer()
    {
        if (demoTimer != null)
        {
            try { demoTimer.Stop(); demoTimer.Dispose(); } catch { }
            demoTimer = null;
        }
    }

    internal void StartSimulatedInstallDemo(AppUpdateReleaseInfo sample, DateTime lastCheckedUtc)
    {
        StopDemoTimer();
        OpenScreen(sample, lastCheckedUtc, false);
        demoStep = 0;
        downloadProgress = 0f;
        cancelRequested = false;
        SetState(UpdateScreenState.Downloading, "Downloading and installing the update");
        demoTimer = new System.Windows.Forms.Timer();
        demoTimer.Interval = 33;
        demoTimer.Tick += delegate
        {
            if (IsDisposed || !Visible || closing || cancelRequested)
            {
                StopDemoTimer();
                if (!IsDisposed && Visible && !closing && cancelRequested)
                {
                    cancelRequested = false;
                    SetState(UpdateScreenState.Available, "Simulation cancelled.");
                }
                return;
            }
            demoStep++;
            if (demoStep <= 96)
            {
                downloadProgress = Math.Min(1f, demoStep / 96f);
                double totalMb = (sample != null && sample.AssetSizeBytes > 0) ? (sample.AssetSizeBytes / 1048576.0) : 17.6;
                statusCaption = string.Format("Downloading and installing the update ({0:0.0} / {1:0.0} MB)", totalMb * downloadProgress, totalMb);
                Invalidate();
            }
            else if (demoStep == 97)
            {
                downloadProgress = 1f;
                SetState(UpdateScreenState.Installing, "Confirm the update prompt if shown. Metrolist will close briefly while applying the update.");
            }
            else if (demoStep >= 165)
            {
                StopDemoTimer();
                SetState(UpdateScreenState.Available, "Simulation complete (no files modified).");
            }
        };
        demoTimer.Start();
    }
#endif

    void ApplyReleaseInfo(AppUpdateReleaseInfo info)
    {
        currentInfo = info;
        if (info == null)
        {
            changelogBlocks.Clear();
            SetState(UpdateScreenState.UpToDate, "");
            return;
        }
        changelogBlocks = ParseChangelogMarkdown(info.Body);
        if (info.IsUpdateAvailable)
            SetState(UpdateScreenState.Available, "Click Update to download and restart Metrolist automatically.");
        else
            SetState(UpdateScreenState.UpToDate, "");
    }

    void SetState(UpdateScreenState next, string caption)
    {
        state = next;
        statusCaption = caption ?? "";
        bool needWave = state == UpdateScreenState.Checking ||
                        state == UpdateScreenState.Downloading ||
                        state == UpdateScreenState.Installing;
        if (needWave)
        {
            Anim.Subscribe(waveSub, Anim.RateTier.High);
        }
        else
        {
            Anim.Unsubscribe(waveSub);
            waveElapsedSec = 0.0;
        }
        if (!IsDisposed && Visible) Invalidate();
    }

    bool OnWaveTick(float dt)
    {
        if (IsDisposed || !Visible) return false;
        bool needWave = state == UpdateScreenState.Checking ||
                        state == UpdateScreenState.Downloading ||
                        state == UpdateScreenState.Installing;
        if (!needWave) return false;
        waveElapsedSec += Math.Max(0.004, Math.Min(0.06, dt));
        if (openAnim >= 0.995f && !closing && !waveBarInvalidateRect.IsEmpty)
            Invalidate(waveBarInvalidateRect);
        else
            Invalidate();
        return true;
    }

    void BeginCheck()
    {
        errorMessage = "";
        fallbackPath = "";
        downloadProgress = 0f;
        SetState(UpdateScreenState.Checking, "Checking " + BuildInfo.GitHubRepo + "...");
        UpdatesDialog.FetchLatestReleaseAsync(delegate(AppUpdateReleaseInfo info, string err)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (IsDisposed) return;
                    if (!string.IsNullOrEmpty(err) || info == null)
                    {
                        errorMessage = string.IsNullOrEmpty(err) ? "Could not reach GitHub releases." : err;
                        SetState(UpdateScreenState.Error, "");
                        return;
                    }
                    lastCheckUtc = info.CheckedAtUtc;
                    ApplyReleaseInfo(info);
                    scrollY = 0f;
                    scrollTargetY = 0f;
                    if (OnReleaseChecked != null) OnReleaseChecked(info);
                }));
            }
            catch { }
        });
    }

    void BeginDownload()
    {
        if (currentInfo == null || string.IsNullOrEmpty(currentInfo.AssetUrl))
        {
            string url = (currentInfo != null && !string.IsNullOrEmpty(currentInfo.HtmlUrl))
                ? currentInfo.HtmlUrl : BuildInfo.ReleasesPageUrl;
            OpenSafeExternalUrl(url);
            return;
        }
        cancelRequested = false;
        downloadProgress = 0f;
        errorMessage = "";
        fallbackPath = "";
        SetState(UpdateScreenState.Downloading, "Connecting to GitHub...");
        UpdatesDialog.DownloadAndInstallAsync(
            currentInfo,
            delegate { return cancelRequested || IsDisposed; },
            delegate(float frac, bool isInstalling, string caption)
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        if (isInstalling)
                        {
                            downloadProgress = 1f;
                            SetState(UpdateScreenState.Installing, "Metrolist will close briefly while the update is applied.");
                        }
                        else if (!cancelRequested)
                        {
                            downloadProgress = Math.Max(0f, Math.Min(1f, frac));
                            statusCaption = string.IsNullOrEmpty(caption) ? "Downloading and installing the update" : caption;
                            Invalidate();
                        }
                    }));
                }
                catch { }
            },
            delegate(bool installedInPlace, bool wasCancelled, string savedPath, string err)
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed) return;
                        if (wasCancelled)
                        {
                            cancelRequested = false;
                            SetState(UpdateScreenState.Available, "Update cancelled.");
                            return;
                        }
                        if (!string.IsNullOrEmpty(err))
                        {
                            errorMessage = err;
                            SetState(UpdateScreenState.Error, "");
                            return;
                        }
                        if (installedInPlace)
                        {
                            statusCaption = "Restarting Metrolist...";
                            Invalidate();
                            if (OnRestartRequested != null) OnRestartRequested();
                            return;
                        }
                        fallbackPath = savedPath ?? "";
                        SetState(UpdateScreenState.FallbackSaved, "Folder is read-only. Saved update to Downloads.");
                    }));
                }
                catch { }
            });
    }

    void OnCtaClicked()
    {
        if (state == UpdateScreenState.UpToDate || state == UpdateScreenState.Error)
        {
            BeginCheck();
            return;
        }
        if (state == UpdateScreenState.Available)
        {
            BeginDownload();
            return;
        }
        if (state == UpdateScreenState.Downloading)
        {
            cancelRequested = true;
            statusCaption = "Cancelling download...";
            Invalidate();
            return;
        }
        if (state == UpdateScreenState.FallbackSaved && !string.IsNullOrEmpty(fallbackPath) && File.Exists(fallbackPath))
        {
            try { Process.Start("explorer.exe", "/select,\"" + fallbackPath + "\""); } catch { }
            CloseOverlay();
        }
    }

    public bool HandleEscape()
    {
        if (!Visible || closing) return false;
        if (state == UpdateScreenState.Installing) return true;
        CloseOverlay();
        return true;
    }

    public void Dismiss()
    {
        CloseOverlay();
    }

    public void CloseOverlay()
    {
        if (!Visible || closing) return;
        if (state == UpdateScreenState.Installing) return;
        if (state == UpdateScreenState.Downloading) cancelRequested = true;
#if METROLIST_DEV
        StopDemoTimer();
#endif
        closing = true;
        touchScroll.Cancel();
        Anim.Unsubscribe(waveSub);
        Anim.Cancel(Anim.K(this, "updScroll"));
        Anim.Run(Anim.K(this, "updOpen"), openAnim, 0f, 140, Anim.Out, delegate(float v)
        {
            if (IsDisposed) return;
            openAnim = v;
            Invalidate();
        }, delegate
        {
            if (IsDisposed) return;
            closing = false;
            Visible = false;
            if (OnDismissed != null) OnDismissed();
        });
    }

    public void OnThemeChanged()
    {
        BackColor = Theme.Bg;
        if (Visible && !IsDisposed) Invalidate();
    }

    public void OnScaleChanged()
    {
        if (Visible && !IsDisposed) Invalidate();
    }

    internal static void OpenSafeExternalUrl(string url)
    {
        if (SecurityHelpers.IsSafeHttpsUrl(url, "github.com", "githubusercontent.com"))
        {
            try { Process.Start(url); } catch { }
        }
    }

    static string StripBoldMarkers(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Replace("**", "").Replace("__", "");
    }

    internal static List<ChangelogBlock> ParseChangelogMarkdown(string md)
    {
        List<ChangelogBlock> blocks = new List<ChangelogBlock>();
        if (string.IsNullOrWhiteSpace(md)) return blocks;
        string normalized = md.Replace("\r\n", "\n").Replace("\r", "\n");
        string[] lines = normalized.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = (lines[i] ?? "").Trim();
            if (line.Length == 0 || line == "---" || line == "***") continue;

            ChangelogBlock b = new ChangelogBlock();
            if (line.StartsWith("### ", StringComparison.Ordinal) || line.StartsWith("## ", StringComparison.Ordinal))
            {
                b.Kind = 2;
                int sp = line.IndexOf(' ');
                b.Text = StripBoldMarkers(line.Substring(sp + 1).Trim());
            }
            else if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                b.Kind = 1;
                b.Text = StripBoldMarkers(line.Substring(2).Trim());
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith("\u2022 ", StringComparison.Ordinal))
            {
                b.Kind = 3;
                b.Text = StripBoldMarkers(line.Substring(2).Trim());
            }
            else
            {
                b.Kind = 0;
                b.Text = StripBoldMarkers(line);
            }

            if (b.Text.Length == 0) continue;
            MatchCollection ms = RxInlineLink.Matches(b.Text);
            for (int mi = 0; mi < ms.Count; mi++)
            {
                Match m = ms[mi];
                string tok = m.Value;
                string url = tok.StartsWith("@", StringComparison.Ordinal)
                    ? ("https://github.com/" + tok.Substring(1))
                    : tok;
                if (url.EndsWith(".", StringComparison.Ordinal) || url.EndsWith(",", StringComparison.Ordinal))
                {
                    tok = tok.Substring(0, tok.Length - 1);
                    url = url.Substring(0, url.Length - 1);
                }
                LinkSpan ls = new LinkSpan();
                ls.Start = m.Index;
                ls.Length = tok.Length;
                ls.Display = tok;
                ls.Url = url;
                b.Links.Add(ls);
            }
            blocks.Add(b);
        }
        return blocks;
    }

    string HitTestLink(Point pt)
    {
        for (int i = 0; i < linkHits.Count; i++)
        {
            if (linkHits[i].Rect.Contains(pt.X, pt.Y))
                return linkHits[i].Url;
        }
        return null;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (maxScrollY > 0.5f)
        {
            float delta = -(e.Delta / 120f) * Dimensions.DpF(64f);
            Anim.SmoothScrollF(this, "updScroll", scrollY, ref scrollTargetY, delta, maxScrollY, 180, delegate(float v)
            {
                scrollY = v;
                Invalidate();
            });
        }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (touchScroll.MoveF(this, "updScroll", e, ref scrollY, ref scrollTargetY, maxScrollY, 4, null, delegate { Invalidate(); }, null))
            return;

        int nextKind = 0;
        string nextUrl = "";
        if (backBtnRect.Contains(e.Location)) nextKind = 1;
        else if (ctaBtnRect.Contains(e.Location) && IsCtaEnabled()) nextKind = 2;
        else
        {
            string hitUrl = HitTestLink(e.Location);
            if (!string.IsNullOrEmpty(hitUrl)) { nextKind = 3; nextUrl = hitUrl; }
        }
        Cursor = nextKind != 0 ? AppCursors.Hand : AppCursors.Default;
        if (nextKind != hoverKind || nextUrl != hoverLinkUrl)
        {
            hoverKind = nextKind;
            hoverLinkUrl = nextUrl;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Cursor = AppCursors.Default;
        if (hoverKind != 0 || pressedKind != 0)
        {
            hoverKind = 0;
            pressedKind = 0;
            hoverLinkUrl = "";
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        Focus();
        if (backBtnRect.Contains(e.Location)) { pressedKind = 1; Invalidate(); return; }
        if (ctaBtnRect.Contains(e.Location) && IsCtaEnabled()) { pressedKind = 2; Invalidate(); return; }
        string hitUrl = HitTestLink(e.Location);
        if (!string.IsNullOrEmpty(hitUrl)) { pressedKind = 3; hoverLinkUrl = hitUrl; Invalidate(); return; }

        int topBarH = Dimensions.Dp(52);
        int footerTop = ComputeFooterTop();
        if (e.Y > topBarH && e.Y < footerTop)
            touchScroll.Begin(this, "updScroll", e.Location, scrollY, maxScrollY);
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (touchScroll.EndF(this, "updScroll", ref scrollY, ref scrollTargetY, maxScrollY, delegate(float v) { scrollY = v; Invalidate(); }))
            return;

        int prev = pressedKind;
        string prevUrl = hoverLinkUrl;
        pressedKind = 0;
        Invalidate();
        if (prev == 1 && backBtnRect.Contains(e.Location))
        {
            if (state != UpdateScreenState.Installing) CloseOverlay();
            return;
        }
        if (prev == 2 && ctaBtnRect.Contains(e.Location) && IsCtaEnabled())
        {
            OnCtaClicked();
            return;
        }
        if (prev == 3 && !string.IsNullOrEmpty(prevUrl) && string.Equals(HitTestLink(e.Location), prevUrl, StringComparison.Ordinal))
        {
            OpenSafeExternalUrl(prevUrl);
            return;
        }
        base.OnMouseUp(e);
    }

    bool IsCtaEnabled()
    {
        return state != UpdateScreenState.Checking && state != UpdateScreenState.Installing;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            cancelRequested = true;
#if METROLIST_DEV
            StopDemoTimer();
#endif
            touchScroll.Cancel();
            Anim.Cancel(Anim.K(this, "updOpen"));
            Anim.Cancel(Anim.K(this, "updScroll"));
            Anim.Unsubscribe(waveSub);
        }
        base.Dispose(disposing);
    }
}
