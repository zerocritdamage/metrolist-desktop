using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Centered Material 3 modal for picking download quality, save folder, and viewing live download progress.
sealed class DownloadOverlay : SheetOverlayBase
{
    enum ModalState { Setup, Downloading, Done, Error }

    public Func<string> OnPickFolder;
    public Action<List<Track>, int> OnStartDownload;
    public Action<List<Track>> OnCancelDownload;
    public Action<string> OnOpenDownloaded;
    public Func<Track, bool> OnRemoveDownload;

    readonly Func<float, bool> animSub;
    bool animSubscribed = false;
    ModalState state = ModalState.Setup;
    List<Track> tracks = new List<Track>();
    Track activeTrack;
    int selectedQuality = 0;
    string saveFolder = "";
    string lastSavedPath = "";
    string errorText = "";
    string statusText = "";
    float progressFrac = -1f;
    double waveElapsedSec = 0.0;
    int completedCount = 0;
    int totalCount = 0;
    long lastBytes = 0;
    int lastSpeedTick = 0;
    double speedBps = 0.0;
    int hoverTag = -1; // 0..2 quality, 10 folder btn, 20 left btn, 21 right btn, 22 remove btn
    int pressedTag = -1;
    bool isAlreadyDownloaded = false;

    Rectangle cardRect, folderCardRect, removeBtnRect, leftBtnRect, rightBtnRect;
    Rectangle[] qualRects = new Rectangle[3];

    static readonly string[] QualityTitles = new string[] { "Best (M4A)", "Data saver (M4A)", "Best Opus (WebM)" };
    static readonly string[] QualitySubs = new string[]
    {
        "AAC-LC ~128\u2013256 kbps \u2022 Artwork & metadata tags",
        "HE-AAC ~48\u201364 kbps \u2022 Smaller file, artwork & tags",
        "Opus ~150+ kbps \u2022 Highest raw YouTube bitrate"
    };

    protected override bool SupportsGpuSheet { get { return true; } }

    public DownloadOverlay()
    {
        animSub = OnAnimTick;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopWaveAnim();
            Anim.Cancel(Anim.K(this, "dlDlg"));
        }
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
        if (IsDisposed || !Visible || state != ModalState.Downloading)
        {
            StopWaveAnim();
            return false;
        }
        if (dt <= 0f || dt > 0.08f) dt = 0.016f;
        waveElapsedSec += dt;
        Invalidate();
        return true;
    }

    public void ShowForTracks(Control host, List<Track> items, int currentQuality, string currentFolder, bool alreadyDownloaded = false)
    {
        if (host == null || host.IsDisposed || items == null || items.Count == 0) return;
        tracks = new List<Track>(items);
        activeTrack = items[0];
        isAlreadyDownloaded = alreadyDownloaded && items.Count == 1;
        selectedQuality = Math.Max(0, Math.Min(2, currentQuality));
        saveFolder = currentFolder ?? "";
        lastSavedPath = "";
        errorText = "";
        statusText = "Preparing download\u2026";
        progressFrac = -1f;
        completedCount = 0;
        totalCount = items.Count;
        lastBytes = 0;
        lastSpeedTick = Environment.TickCount;
        speedBps = 0.0;
        hoverTag = -1;
        pressedTag = -1;
        state = ModalState.Setup;
        StopWaveAnim();
        CaptureHostBackdrop(host);
        ComputeRects(0);
        AnimateSheetOpen("dlDlg", 0f, 180, null);
    }

    public void UpdateProgress(string videoId, long doneBytes, long totalBytes, bool tagging, int doneCount, int totCount, Track curTrack)
    {
        if (IsDisposed || !Visible || state != ModalState.Downloading) return;
        if (curTrack != null) activeTrack = curTrack;
        completedCount = doneCount;
        totalCount = Math.Max(1, totCount);
        if (tagging)
        {
            progressFrac = 0.99f;
            statusText = "Saving artwork & metadata tags\u2026";
            Invalidate();
            return;
        }

        int nowTick = Environment.TickCount;
        int dtMs = unchecked(nowTick - lastSpeedTick);
        if (doneBytes < lastBytes)
        {
            lastBytes = doneBytes;
            lastSpeedTick = nowTick;
            speedBps = 0.0;
        }
        else if (dtMs >= 250 && doneBytes > lastBytes)
        {
            double inst = (doneBytes - lastBytes) * 1000.0 / dtMs;
            speedBps = speedBps > 0.0 ? (speedBps * 0.65 + inst * 0.35) : inst;
            lastBytes = doneBytes;
            lastSpeedTick = nowTick;
        }

        if (totalBytes > 0)
        {
            progressFrac = Math.Max(0f, Math.Min(1f, (float)doneBytes / totalBytes));
            int pct = Math.Max(0, Math.Min(100, (int)Math.Round(progressFrac * 100.0)));
            string spd = speedBps > 1024.0 ? (" \u2022 " + Util.FmtBytes((long)speedBps) + "/s") : "";
            statusText = string.Format("{0}% ({1} / {2}){3}", pct, Util.FmtBytes(doneBytes), Util.FmtBytes(totalBytes), spd);
        }
        else if (doneBytes > 0)
        {
            progressFrac = -1f;
            statusText = "Downloading " + Util.FmtBytes(doneBytes) + "\u2026";
        }
        else
        {
            progressFrac = -1f;
            statusText = "Connecting\u2026";
        }
        Invalidate();
    }

    public void MarkCompleted(int doneCount, int totCount, string savedPath)
    {
        if (IsDisposed || !Visible) return;
        completedCount = doneCount;
        totalCount = Math.Max(1, totCount);
        lastSavedPath = savedPath ?? lastSavedPath;
        progressFrac = 1f;
        state = ModalState.Done;
        bool isM4a = !string.IsNullOrEmpty(lastSavedPath) && lastSavedPath.EndsWith(".m4a", StringComparison.OrdinalIgnoreCase);
        statusText = totalCount == 1
            ? (isM4a ? "Saved with album artwork and metadata tags." : "Saved to your download folder.")
            : string.Format("Saved {0} song{1} to your download folder.", doneCount, doneCount == 1 ? "" : "s");
        StopWaveAnim();
        ComputeRects(0);
        Invalidate();
    }

    public void MarkError(string message)
    {
        if (IsDisposed || !Visible) return;
        state = ModalState.Error;
        errorText = string.IsNullOrEmpty(message) ? "Download failed. Please try again." : message;
        StopWaveAnim();
        ComputeRects(0);
        Invalidate();
    }

    public override void CloseOverlay()
    {
        StopWaveAnim();
        AnimateSheetClose("dlDlg", 140, false, false, null);
    }

    void ComputeRects(int yOff)
    {
        int cardW = Math.Min(Dimensions.Dp(356), Math.Max(260, Width - Dimensions.Dp(32)));
        int cardH;
        if (state == ModalState.Setup) cardH = Dimensions.Dp(402);
        else if (state == ModalState.Downloading) cardH = Dimensions.Dp(216);
        else cardH = Dimensions.Dp(208);
        cardRect = new Rectangle((Width - cardW) / 2, Math.Max(Dimensions.Dp(12), (Height - cardH) / 2 + yOff), cardW, cardH);

        int pad = Dimensions.Dp(20);
        int innerW = cardW - pad * 2;

        if (state == ModalState.Setup)
        {
            int qy = cardRect.Y + Dimensions.Dp(104);
            int qh = Dimensions.Dp(52);
            int qGap = Dimensions.Dp(3);
            for (int i = 0; i < 3; i++)
            {
                qualRects[i] = new Rectangle(cardRect.X + pad, qy, innerW, qh);
                qy += qh + qGap;
            }
            int fy = qualRects[2].Bottom + Dimensions.Dp(12);
            folderCardRect = new Rectangle(cardRect.X + pad, fy, innerW, Dimensions.Dp(50));
        }
        else
        {
            for (int i = 0; i < 3; i++) qualRects[i] = Rectangle.Empty;
            folderCardRect = Rectangle.Empty;
        }

        int btnH = Dimensions.Dp(38);
        int btnY = cardRect.Bottom - btnH - Dimensions.Dp(20);
        int gap = Dimensions.Dp(8);
        if (state == ModalState.Setup)
        {
            removeBtnRect = isAlreadyDownloaded ? new Rectangle(cardRect.X + pad, btnY, btnH, btnH) : Rectangle.Empty;
            int rightW = Dimensions.Dp(118);
            int leftW = Dimensions.Dp(74);
            rightBtnRect = new Rectangle(cardRect.Right - pad - rightW, btnY, rightW, btnH);
            leftBtnRect = new Rectangle(rightBtnRect.X - gap - leftW, btnY, leftW, btnH);
        }
        else
        {
            removeBtnRect = Rectangle.Empty;
            int rightW = Dimensions.Dp(state == ModalState.Done ? 88 : 94);
            int leftW = Dimensions.Dp(state == ModalState.Done ? 126 : 82);
            rightBtnRect = new Rectangle(cardRect.Right - pad - rightW, btnY, rightW, btnH);
            leftBtnRect = new Rectangle(rightBtnRect.X - gap - leftW, btnY, leftW, btnH);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects(0);
    }

    int HitTest(Point pt)
    {
        if (state == ModalState.Setup && isAlreadyDownloaded && removeBtnRect.Contains(pt)) return 22;
        if (rightBtnRect.Contains(pt)) return 21;
        if (leftBtnRect.Contains(pt)) return 20;
        if (state == ModalState.Setup)
        {
            if (folderCardRect.Contains(pt)) return 10;
            for (int i = 0; i < 3; i++)
                if (qualRects[i].Contains(pt)) return i;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (closing) return;
        int ht = HitTest(e.Location);
        Cursor = ht >= 0 ? AppCursors.Hand : AppCursors.Default;
        if (ht != hoverTag) { hoverTag = ht; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Cursor = AppCursors.Default;
        if (hoverTag != -1 || pressedTag != -1) { hoverTag = -1; pressedTag = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (!cardRect.Contains(e.Location))
        {
            CloseOverlay();
            return;
        }
        int ht = HitTest(e.Location);
        if (ht >= 0) { pressedTag = ht; Invalidate(); return; }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        int prev = pressedTag;
        pressedTag = -1;
        Invalidate();
        int ht = HitTest(e.Location);
        if (prev < 0 || prev != ht) { base.OnMouseUp(e); return; }

        if (state == ModalState.Setup)
        {
            if (ht >= 0 && ht <= 2)
            {
                selectedQuality = ht;
                Invalidate();
                return;
            }
            if (ht == 10 && OnPickFolder != null)
            {
                string picked = OnPickFolder();
                if (!string.IsNullOrEmpty(picked)) saveFolder = picked;
                Invalidate();
                return;
            }
            if (ht == 22 && isAlreadyDownloaded && OnRemoveDownload != null)
            {
                Track target = activeTrack ?? (tracks.Count > 0 ? tracks[0] : null);
                if (target != null && OnRemoveDownload(target))
                    CloseOverlay();
                return;
            }
            if (ht == 20)
            {
                CloseOverlay();
                return;
            }
            if (ht == 21)
            {
                if (string.IsNullOrEmpty(saveFolder))
                {
                    if (OnPickFolder == null) return;
                    string picked = OnPickFolder();
                    if (string.IsNullOrEmpty(picked)) return;
                    saveFolder = picked;
                }
                BeginDownloadNow();
                return;
            }
        }
        else if (state == ModalState.Downloading)
        {
            if (ht == 20)
            {
                CloseOverlay();
                return;
            }
            if (ht == 21)
            {
                List<Track> cancelList = new List<Track>(tracks);
                StopWaveAnim();
                if (OnCancelDownload != null) OnCancelDownload(cancelList);
                CloseOverlay();
                return;
            }
        }
        else if (state == ModalState.Done)
        {
            if (ht == 20)
            {
                string target = lastSavedPath;
                CloseOverlay();
                if (OnOpenDownloaded != null) OnOpenDownloaded(target);
                return;
            }
            if (ht == 21)
            {
                CloseOverlay();
                return;
            }
        }
        else if (state == ModalState.Error)
        {
            if (ht == 20)
            {
                BeginDownloadNow();
                return;
            }
            if (ht == 21)
            {
                CloseOverlay();
                return;
            }
        }
        base.OnMouseUp(e);
    }

    void BeginDownloadNow()
    {
        state = ModalState.Downloading;
        progressFrac = -1f;
        statusText = "Connecting\u2026";
        errorText = "";
        waveElapsedSec = 0.0;
        lastBytes = 0;
        lastSpeedTick = Environment.TickCount;
        speedBps = 0.0;
        completedCount = 0;
        hoverTag = -1;
        pressedTag = -1;
        ComputeRects(0);
        StartWaveAnim();
        if (OnStartDownload != null) OnStartDownload(new List<Track>(tracks), selectedQuality);
        Invalidate();
    }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeRects(0);
        bool ok = DescribeSlideModalGpu(cardRect, 12, 18, 165f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        int waveQ = state == ModalState.Downloading ? (int)Math.Round(waveElapsedSec * 30.0) : 0;
        contentSig = string.Concat(
            settledBounds.Width.ToString(), "x", settledBounds.Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            M3Dialogs.ModalBg.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            ((int)state).ToString(), "|", selectedQuality.ToString(), "|",
            saveFolder ?? "", "|", statusText ?? "", "|", errorText ?? "", "|",
            hoverTag.ToString(), "|", pressedTag.ToString(), "|",
            ((int)Math.Round(progressFrac * 100f)).ToString(), "|", waveQ.ToString(), "|",
            completedCount.ToString(), "/", totalCount.ToString(),
            isAlreadyDownloaded ? "|1" : "|0");
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        ComputeRects(0);
        PaintCard(g, 1f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, (int)Math.Round(165f * t));
        int yOff = (int)Math.Round((1f - t) * Dimensions.Dp(18));
        ComputeRects(yOff);
        PaintCard(g, t);
    }

    void PaintCard(Graphics g, float t)
    {
        RectangleF cardRf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        M3Dialogs.DrawModalSurface(g, cardRf, t, Dimensions.DpF(28f), true);

        int pad = Dimensions.Dp(20);
        int innerW = cardRect.Width - pad * 2;
        int x = cardRect.X + pad;
        int y = cardRect.Y + Dimensions.Dp(20);

        // Header
        int artSz = Dimensions.Dp(44);
        Rectangle artR = new Rectangle(x, y, artSz, artSz);
        Track hdrTrack = activeTrack ?? (tracks.Count > 0 ? tracks[0] : null);
        Bitmap thumb = (tracks.Count == 1 && hdrTrack != null) ? ArtLoader.GetThumb(hdrTrack.Src) : null;
        if (thumb != null)
        {
            Gfx.DrawRoundImage(g, thumb, artR, Dimensions.Dp(12));
        }
        else
        {
            Color badgeBg = state == ModalState.Error ? Theme.ErrorContainer : Theme.PrimaryContainer;
            Color badgeFg = state == ModalState.Error ? Theme.OnErrorContainer : Theme.OnPrimaryContainer;
            using (SolidBrush bb = new SolidBrush(badgeBg))
                Gfx.FillRoundF(g, artR, Dimensions.DpF(12f), bb);
            float icoS = Dimensions.DpF(22f);
            IK hdrIcon = state == ModalState.Done ? IK.DownloadDone : (state == ModalState.Error ? IK.Close : IK.Download);
            Ico.Draw(g, hdrIcon, new RectangleF(artR.X + (artSz - icoS) * 0.5f, artR.Y + (artSz - icoS) * 0.5f, icoS, icoS), badgeFg);
        }

        string titleTxt;
        if (state == ModalState.Setup)
            titleTxt = totalCount == 1 ? (isAlreadyDownloaded ? "Manage download" : "Download song") : ("Download " + totalCount + " songs");
        else if (state == ModalState.Downloading)
            titleTxt = totalCount == 1 ? "Downloading\u2026" : string.Format("Downloading ({0}/{1})", Math.Min(totalCount, completedCount + 1), totalCount);
        else if (state == ModalState.Done)
            titleTxt = totalCount == 1 ? "Download complete" : "Downloads complete";
        else
            titleTxt = "Download failed";

        string subTxt = hdrTrack != null
            ? (string.IsNullOrEmpty(hdrTrack.ArtistShown) ? hdrTrack.Title : (hdrTrack.Title + " \u2022 " + hdrTrack.ArtistShown))
            : "";

        int tx = artR.Right + Dimensions.Dp(12);
        int tw = Math.Max(60, cardRect.Right - pad - tx);
        Txt.DrawExact(g, titleTxt, Theme.HeadFont, Theme.Text, new RectangleF(tx, y + Dimensions.Dp(2), tw, Dimensions.Dp(22)), 0);
        Txt.DrawExact(g, subTxt, Theme.Small, Theme.Muted, new RectangleF(tx, y + Dimensions.Dp(24), tw, Dimensions.Dp(18)), 0);

        if (state == ModalState.Setup)
        {
            Txt.DrawExact(g, "Audio quality", Theme.SmallBold, Theme.Muted, new RectangleF(x, y + artSz + Dimensions.Dp(16), innerW, Dimensions.Dp(18)), 0);
            float outR = Dimensions.DpF(16f);
            float inR = Dimensions.DpF(5f);
            for (int i = 0; i < 3; i++)
            {
                bool sel = selectedQuality == i;
                bool hot = hoverTag == i;
                Color bg = sel ? Theme.PrimaryContainer : (hot ? Theme.SurfaceContainerHighest : Theme.SurfaceContainerLow);
                M3Cards.DrawSegmentedItem(g, qualRects[i], i == 0, i == 2, outR, inR, bg, 0f);

                // Radio dot
                float radSz = Dimensions.DpF(18f);
                float rx = qualRects[i].Right - Dimensions.DpF(14f) - radSz;
                float ry = qualRects[i].Y + (qualRects[i].Height - radSz) * 0.5f;
                RectangleF radRf = new RectangleF(rx, ry, radSz, radSz);
                using (Pen rp = new Pen(sel ? Theme.Accent : Theme.Muted, Dimensions.DpF(1.7f)))
                    g.DrawEllipse(rp, radRf);
                if (sel)
                {
                    float dotSz = Dimensions.DpF(9f);
                    using (SolidBrush db = new SolidBrush(Theme.Accent))
                        g.FillEllipse(db, rx + (radSz - dotSz) * 0.5f, ry + (radSz - dotSz) * 0.5f, dotSz, dotSz);
                }

                int qtx = qualRects[i].X + Dimensions.Dp(14);
                int qtw = Math.Max(40, (int)rx - qtx - Dimensions.Dp(10));
                Txt.DrawExact(g, QualityTitles[i], Theme.BodyBold, sel ? Theme.OnPrimaryContainer : Theme.Text,
                    new RectangleF(qtx, qualRects[i].Y + Dimensions.Dp(8), qtw, Dimensions.Dp(19)), 0);
                Txt.DrawExact(g, QualitySubs[i], Theme.Small, sel ? SongRowComponent.ActiveSubtitleColor(Theme.OnPrimaryContainer) : Theme.Muted,
                    new RectangleF(qtx, qualRects[i].Y + Dimensions.Dp(27), qtw, Dimensions.Dp(17)), 0);
            }

            bool fHot = hoverTag == 10;
            bool fDown = pressedTag == 10;
            Color fBg = fDown ? Theme.PrimaryContainer : (fHot ? Theme.SurfaceContainerHighest : Theme.SurfaceContainerLow);
            using (SolidBrush fb = new SolidBrush(fBg))
                Gfx.FillRoundF(g, folderCardRect, Dimensions.DpF(16f), fb);

            int icoWrap = Dimensions.Dp(32);
            Rectangle icoBgR = new Rectangle(folderCardRect.X + Dimensions.Dp(10), folderCardRect.Y + (folderCardRect.Height - icoWrap) / 2, icoWrap, icoWrap);
            using (SolidBrush ib = new SolidBrush(Theme.SecondaryContainer))
                g.FillEllipse(ib, icoBgR);
            float fIcoSz = Dimensions.DpF(16f);
            Ico.Draw(g, IK.Folder, new RectangleF(icoBgR.X + (icoWrap - fIcoSz) * 0.5f, icoBgR.Y + (icoWrap - fIcoSz) * 0.5f, fIcoSz, fIcoSz), Theme.OnSecondaryContainer);

            float chevSz = Dimensions.DpF(16f);
            float chevX = folderCardRect.Right - Dimensions.DpF(12f) - chevSz;
            Ico.Draw(g, IK.ChevronRight, new RectangleF(chevX, folderCardRect.Y + (folderCardRect.Height - chevSz) * 0.5f, chevSz, chevSz), fHot ? Theme.Text : Theme.Muted);

            int ftx = icoBgR.Right + Dimensions.Dp(10);
            int ftw = Math.Max(40, (int)chevX - ftx - Dimensions.Dp(8));
            Txt.DrawExact(g, "Save folder", Theme.SmallBold, Theme.Muted,
                new RectangleF(ftx, folderCardRect.Y + Dimensions.Dp(8), ftw, Dimensions.Dp(16)), 0);
            bool hasDir = !string.IsNullOrEmpty(saveFolder);
            Txt.DrawExact(g, hasDir ? saveFolder : "Choose a folder", Theme.Small,
                hasDir ? Theme.Text : Theme.Accent,
                new RectangleF(ftx, folderCardRect.Y + Dimensions.Dp(25), ftw, Dimensions.Dp(17)), 0);

            if (isAlreadyDownloaded && !removeBtnRect.IsEmpty)
            {
                bool rHot = hoverTag == 22 || pressedTag == 22;
                M3Buttons.DrawIconButton(g, removeBtnRect, IK.Delete, false,
                    rHot ? Theme.ErrorContainer : Theme.SurfaceContainerLow,
                    rHot ? Theme.OnErrorContainer : Theme.Error,
                    Color.Transparent, -1f,
                    hoverTag == 22 ? 1f : 0f, pressedTag == 22 ? 1f : 0f, true, Dimensions.DpF(18f));
            }
            M3Buttons.DrawButton(g, leftBtnRect, "Cancel", Theme.SmallBold, null, false,
                Color.Transparent, Theme.Accent, Color.Transparent, -1f, 0f,
                hoverTag == 20 ? 1f : 0f, pressedTag == 20 ? 1f : 0f, true, false);
            M3Buttons.DrawButton(g, rightBtnRect, "Download", Theme.SmallBold, IK.Download, false,
                Theme.Accent, Theme.OnAccent, Color.Transparent, -1f, Dimensions.DpF(16f),
                hoverTag == 21 ? 1f : 0f, pressedTag == 21 ? 1f : 0f, true, false);
        }
        else if (state == ModalState.Downloading)
        {
            RectangleF barRf = new RectangleF(x, y + artSz + Dimensions.Dp(26), innerW, Dimensions.DpF(14f));
            if (progressFrac >= 0f)
                M3ProgressIndicators.DrawLinearWavy(g, barRf, progressFrac, waveElapsedSec, Theme.Accent, Theme.SurfaceContainerHighest, Dimensions.DpF(5f), true);
            else
                M3ProgressIndicators.DrawLinearWavyIndeterminate(g, barRf, waveElapsedSec, Theme.Accent, Theme.SurfaceContainerHighest, Dimensions.DpF(5f));

            Txt.DrawExact(g, statusText, Theme.Small, Theme.Muted,
                new RectangleF(x, barRf.Bottom + Dimensions.Dp(10), innerW, Dimensions.Dp(20)), 0);

            bool cHot = hoverTag == 21 || pressedTag == 21;
            M3Buttons.DrawButton(g, leftBtnRect, "Hide", Theme.SmallBold, null, false,
                Color.Transparent, Theme.Accent, Color.Transparent, -1f, 0f,
                hoverTag == 20 ? 1f : 0f, pressedTag == 20 ? 1f : 0f, true, false);
            M3Buttons.DrawButton(g, rightBtnRect, "Cancel", Theme.SmallBold, null, false,
                cHot ? Theme.ErrorContainer : Theme.SurfaceContainerLow,
                cHot ? Theme.OnErrorContainer : Theme.Error,
                Color.Transparent, -1f, 0f,
                hoverTag == 21 ? 1f : 0f, pressedTag == 21 ? 1f : 0f, true, false);
        }
        else if (state == ModalState.Done)
        {
            using (SolidBrush mb = new SolidBrush(Theme.Muted))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near;
                sf.Trimming = StringTrimming.Word;
                g.DrawString(statusText, Theme.Body, mb,
                    new RectangleF(x, y + artSz + Dimensions.Dp(22), innerW, Dimensions.Dp(48)), sf);
            }

            M3Buttons.DrawButton(g, leftBtnRect, "Open folder", Theme.SmallBold, IK.Folder, false,
                Theme.SecondaryContainer, Theme.OnSecondaryContainer, Color.Transparent, -1f, Dimensions.DpF(15f),
                hoverTag == 20 ? 1f : 0f, pressedTag == 20 ? 1f : 0f, true, false);
            M3Buttons.DrawButton(g, rightBtnRect, "Done", Theme.SmallBold, null, false,
                Theme.Accent, Theme.OnAccent, Color.Transparent, -1f, 0f,
                hoverTag == 21 ? 1f : 0f, pressedTag == 21 ? 1f : 0f, true, false);
        }
        else
        {
            using (SolidBrush eb = new SolidBrush(Theme.Error))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near;
                sf.Trimming = StringTrimming.Word;
                g.DrawString(errorText, Theme.Body, eb,
                    new RectangleF(x, y + artSz + Dimensions.Dp(22), innerW, Dimensions.Dp(48)), sf);
            }

            M3Buttons.DrawButton(g, leftBtnRect, "Retry", Theme.SmallBold, null, false,
                Theme.SecondaryContainer, Theme.OnSecondaryContainer, Color.Transparent, -1f, 0f,
                hoverTag == 20 ? 1f : 0f, pressedTag == 20 ? 1f : 0f, true, false);
            M3Buttons.DrawButton(g, rightBtnRect, "Close", Theme.SmallBold, null, false,
                Theme.Accent, Theme.OnAccent, Color.Transparent, -1f, 0f,
                hoverTag == 21 ? 1f : 0f, pressedTag == 21 ? 1f : 0f, true, false);
        }
    }
}
