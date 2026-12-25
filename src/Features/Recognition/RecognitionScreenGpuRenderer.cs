using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

// ===============================================================
//  Direct2D GPU Compositor for RecognitionOverlay (blob + native GPU waveform)
// ===============================================================
static partial class RecognitionDialog
{
    sealed partial class RecognitionOverlay
    {
        Direct2DPresenter gpuPresenter;
        Bitmap gpuTopBarBmp;
        string gpuTopBarSig = "";
        int gpuTopBarGen = 0;

        Bitmap gpuCenterBmp;
        string gpuCenterSig = "";
        int gpuCenterGen = 0;

        Bitmap gpuStatusBmp;
        string gpuStatusSig = "";
        int gpuStatusGen = 0;

        bool CanUseGpuRecognition()
        {
            return Direct2DEngine.IsActive && !Direct2DPresenter.IsInContentionBackoff &&
                   !IsDisposed && IsHandleCreated && Visible &&
                   Width >= 10 && Height >= 10 && !DesignMode &&
                   tabIdx == 0 && !(histSearchTb != null && histSearchTb.Visible);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x000F && CanUseGpuRecognition())
            {
                if (TryPaintGpu())
                {
                    Direct2DPresenter.ValidateWindow(Handle);
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
            base.WndProc(ref m);
        }

        void EnsureRecognitionTopBar(int pad, int topH)
        {
            string sig = string.Concat(Width, "|", topH, "|", hoverId == 1 ? "1" : "0", "|", hoverId == 2 ? "1" : "0", "|",
                Theme.Bg.ToArgb(), "|", Theme.Text.ToArgb(), "|", Theme.SecondaryContainer.ToArgb());
            if (gpuTopBarBmp != null && gpuTopBarBmp.Width == Width && gpuTopBarBmp.Height == topH &&
                string.Equals(gpuTopBarSig, sig, StringComparison.Ordinal))
                return;

            if (gpuTopBarBmp == null || gpuTopBarBmp.Width != Width || gpuTopBarBmp.Height != topH)
            {
                if (gpuTopBarBmp != null) gpuTopBarBmp.Dispose();
                gpuTopBarBmp = new Bitmap(Width, topH, PixelFormat.Format32bppPArgb);
            }
            using (Graphics tg = Graphics.FromImage(gpuTopBarBmp))
            {
                tg.Clear(Color.Transparent);
                tg.SmoothingMode = SmoothingMode.AntiAlias;
                tg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                PaintTopHeader(tg, pad, topH);
            }
            gpuTopBarSig = sig;
            gpuTopBarGen++;
        }

        bool TryPaintGpu()
        {
            if (gpuPresenter == null) gpuPresenter = new Direct2DPresenter();

            int pad = Dimensions.GridScreenPadding;
            int topH = Dimensions.TopAppBarHeight;
            int btnSz;
            LayoutTopHeaderRects(topH, out btnSz, out hdrBackBtnRect, out hdrHistoryBtnRect);

            gpuPresenter.PauseTiming();
            try
            {
                EnsureRecognitionTopBar(pad, topH);

                if (match != null)
                {
                    micBtnRect = Rectangle.Empty;
                    int bodyH = Math.Max(40, Height - topH);
                    Bitmap art = !string.IsNullOrEmpty(match.CoverArtUrl) ? ArtLoader.GetThumb("url:" + match.CoverArtUrl) : null;
                    string cardSig = string.Concat(
                        "M|", Width, "x", bodyH, "|", match.Title ?? "", "|", match.Artist ?? "", "|",
                        match.YouTubeVideoId ?? "", "|", hoverId, "|", art != null ? art.GetHashCode() : 0, "|",
                        Theme.SurfaceContainerHigh.ToArgb(), "|", Theme.Accent.ToArgb(), "|", Theme.Text.ToArgb());
                    if (gpuCenterBmp == null || gpuCenterBmp.Width != Width || gpuCenterBmp.Height != bodyH ||
                        !string.Equals(gpuCenterSig, cardSig, StringComparison.Ordinal))
                    {
                        if (gpuCenterBmp != null) gpuCenterBmp.Dispose();
                        gpuCenterBmp = new Bitmap(Width, bodyH, PixelFormat.Format32bppPArgb);
                        using (Graphics cg = Graphics.FromImage(gpuCenterBmp))
                        {
                            cg.Clear(Color.Transparent);
                            cg.SmoothingMode = SmoothingMode.AntiAlias;
                            cg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                            cg.TranslateTransform(0f, -topH);
                            PaintMatchCard(cg, pad, topH);
                        }
                        gpuCenterSig = cardSig;
                        gpuCenterGen++;
                    }
                }
                else
                {
                    playBtnRect = Rectangle.Empty;
                    searchBtnRect = Rectangle.Empty;
                    againBtnRect = Rectangle.Empty;
                }
            }
            finally
            {
                gpuPresenter.ResumeTiming();
            }

            if (!gpuPresenter.BeginFrame(Handle, Width, Height)) return false;

            try
            {
                gpuPresenter.Clear(Theme.Bg);
                float enterY = (enterAnim < 0.999f) ? ((1f - enterAnim) * 14f) : 0f;

                if (gpuTopBarBmp != null && gpuPresenter.SyncTexture(Direct2DPresenter.SlotTopBar, gpuTopBarBmp, gpuTopBarSig, gpuTopBarGen, false))
                    gpuPresenter.DrawTexture(Direct2DPresenter.SlotTopBar, new RectangleF(0f, enterY, Width, topH), 1f);

                if (match != null)
                {
                    int bodyH = Math.Max(40, Height - topH);
                    if (gpuCenterBmp != null && gpuPresenter.SyncTexture(Direct2DPresenter.SlotChrome, gpuCenterBmp, gpuCenterSig, gpuCenterGen, false))
                        gpuPresenter.DrawTexture(Direct2DPresenter.SlotChrome, new RectangleF(0f, topH + enterY, Width, bodyH), 1f);
                }
                else
                {
                    float cx = Width * 0.5f;
                    float bodyH = Math.Max(260f, Height - topH);
                    float cy = topH + Math.Max(Dimensions.DpF(130f), bodyH * 0.36f);
                    float baseR = Dimensions.DpF(82f);
                    float maxAura = baseR + Dimensions.DpF(46f);
                    int boxSz = Math.Max(64, (int)Math.Ceiling(maxAura * 2f));
                    micBtnRect = new Rectangle((int)(cx - baseR), (int)(cy - baseR), (int)(baseR * 2f), (int)(baseR * 2f));

                    float wobble = (listening || processing) ? (0.065f + audioLevel * 0.045f + 0.02f * (float)Math.Sin(pulsePhase * 4f)) : 0.055f;
                    float rotDeg = (listening || processing) ? (pulsePhase * 28f) : 0f;
                    float auraR = baseR + Dimensions.DpF(18f) + ((listening || processing) ? (audioLevel * Dimensions.DpF(22f) + 8f * (float)Math.Sin(pulsePhase * 3.5f)) : 0f);
                    string blobSig = string.Concat(
                        "B|", boxSz, "|", listening ? "1" : "0", processing ? "1" : "0", "|", hoverId == 3 ? "1" : "0", "|",
                        (listening || processing) ? Math.Round(pulsePhase * 30f).ToString() : "0", "|",
                        (listening || processing) ? Math.Round(audioLevel * 40f).ToString() : "0", "|",
                        Theme.Accent.ToArgb(), "|", Theme.SecondaryContainer.ToArgb(), "|", Theme.PrimaryContainer.ToArgb());

                    if (gpuCenterBmp == null || gpuCenterBmp.Width != boxSz || gpuCenterBmp.Height != boxSz ||
                        !string.Equals(gpuCenterSig, blobSig, StringComparison.Ordinal))
                    {
                        gpuPresenter.PauseTiming();
                        try
                        {
                            if (gpuCenterBmp == null || gpuCenterBmp.Width != boxSz || gpuCenterBmp.Height != boxSz)
                            {
                                if (gpuCenterBmp != null) gpuCenterBmp.Dispose();
                                gpuCenterBmp = new Bitmap(boxSz, boxSz, PixelFormat.Format32bppPArgb);
                            }
                            using (Graphics bg = Graphics.FromImage(gpuCenterBmp))
                            {
                                bg.Clear(Color.Transparent);
                                bg.SmoothingMode = SmoothingMode.AntiAlias;
                                PaintBlobCore(bg, boxSz * 0.5f, boxSz * 0.5f, baseR, wobble, rotDeg, Math.Min(maxAura - 2f, auraR));
                            }
                            gpuCenterSig = blobSig;
                            gpuCenterGen++;
                        }
                        finally
                        {
                            gpuPresenter.ResumeTiming();
                        }
                    }

                    if (gpuCenterBmp != null && gpuPresenter.SyncTexture(Direct2DPresenter.SlotChrome, gpuCenterBmp, gpuCenterSig, gpuCenterGen, false))
                        gpuPresenter.DrawTexture(Direct2DPresenter.SlotChrome, new RectangleF(cx - boxSz * 0.5f, cy - boxSz * 0.5f + enterY, boxSz, boxSz), 1f);

                    int bars = 21;
                    float barW = Dimensions.DpF(4f);
                    float barGap = Dimensions.DpF(4f);
                    float waveTotalW = bars * barW + (bars - 1) * barGap;
                    float waveX = cx - waveTotalW * 0.5f;
                    float waveCy = cy + baseR + Dimensions.DpF(34f);
                    Color barCol = (listening || processing) ? Theme.Accent : Theme.SurfaceContainerHighest;
                    for (int b = 0; b < bars; b++)
                    {
                        float normDist = Math.Abs(b - 10) / 10f;
                        float env = 1f - normDist * 0.55f;
                        float osc = (listening || processing)
                            ? (0.28f + 0.72f * (float)Math.Abs(Math.Sin(pulsePhase * 6.5f + b * 0.55f)) * Math.Max(0.25f, audioLevel + 0.35f))
                            : 0.14f;
                        float bh = Dimensions.DpF(6f) + Dimensions.DpF(24f) * env * osc;
                        gpuPresenter.FillRoundedSolid(new RectangleF(waveX + b * (barW + barGap), waveCy - bh * 0.5f + enterY, barW, bh), barW * 0.5f, barCol);
                    }

                    int stH = Dimensions.Dp(108);
                    string stSig = string.Concat("S|", Width, "x", stH, "|", statusText ?? "", "|", errorText ?? "", "|",
                        listening ? "1" : "0", "|", Theme.Text.ToArgb(), "|", Theme.Muted.ToArgb(), "|", Theme.Error.ToArgb());
                    if (gpuStatusBmp == null || gpuStatusBmp.Width != Width || gpuStatusBmp.Height != stH ||
                        !string.Equals(gpuStatusSig, stSig, StringComparison.Ordinal))
                    {
                        gpuPresenter.PauseTiming();
                        try
                        {
                            if (gpuStatusBmp == null || gpuStatusBmp.Width != Width || gpuStatusBmp.Height != stH)
                            {
                                if (gpuStatusBmp != null) gpuStatusBmp.Dispose();
                                gpuStatusBmp = new Bitmap(Width, stH, PixelFormat.Format32bppPArgb);
                            }
                            using (Graphics sg = Graphics.FromImage(gpuStatusBmp))
                            {
                                sg.Clear(Color.Transparent);
                                sg.SmoothingMode = SmoothingMode.AntiAlias;
                                sg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                                sg.TranslateTransform(0f, -(waveCy + Dimensions.DpF(20f)));
                                PaintListenStatusText(sg, pad, waveCy);
                            }
                            gpuStatusSig = stSig;
                            gpuStatusGen++;
                        }
                        finally
                        {
                            gpuPresenter.ResumeTiming();
                        }
                    }

                    if (gpuStatusBmp != null && gpuPresenter.SyncTexture(Direct2DPresenter.SlotInfo, gpuStatusBmp, gpuStatusSig, gpuStatusGen, false))
                        gpuPresenter.DrawTexture(Direct2DPresenter.SlotInfo, new RectangleF(0f, waveCy + Dimensions.DpF(20f) + enterY, Width, stH), 1f);
                }

                if (enterAnim < 0.999f)
                {
                    int fadeA = Math.Max(0, Math.Min(255, (int)Math.Round(225f * (1f - enterAnim))));
                    if (fadeA > 0)
                        gpuPresenter.FillSolidRect(new RectangleF(0f, 0f, Width, Height), Color.FromArgb(fadeA, Theme.Bg));
                }

                return gpuPresenter.EndFrame();
            }
            catch
            {
                gpuPresenter.EndFrame();
                return false;
            }
        }

        void DisposeGpuResources()
        {
            gpuTopBarSig = "";
            gpuCenterSig = "";
            gpuStatusSig = "";
            if (gpuTopBarBmp != null) { gpuTopBarBmp.Dispose(); gpuTopBarBmp = null; }
            if (gpuCenterBmp != null) { gpuCenterBmp.Dispose(); gpuCenterBmp = null; }
            if (gpuStatusBmp != null) { gpuStatusBmp.Dispose(); gpuStatusBmp = null; }
            if (gpuPresenter != null) { gpuPresenter.Dispose(); gpuPresenter = null; }
        }
    }
}
