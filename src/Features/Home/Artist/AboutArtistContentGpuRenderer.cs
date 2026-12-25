using System;
using System.Drawing;
using System.Windows.Forms;

static partial class AboutArtistDialog
{
    // Direct2D Hardware HWND Scroll & Open-Slide Presenter for AboutArtistOverlay
    sealed partial class AboutArtistOverlay
    {
        const int MaxGpuDocHeight = 3200;

        readonly GpuDocPresenter gpuDoc = new GpuDocPresenter();
        int gpuDocOffsetRef = 0;

        void ReleaseGpuResources()
        {
            gpuDocOffsetRef = 0;
            gpuDoc.ReleaseTextures();
        }

        void DisposeGpuResources()
        {
            gpuDocOffsetRef = 0;
            gpuDoc.Dispose();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) ReleaseGpuResources();
        }

        bool CanUseGpuAbout()
        {
            return GpuDocPresenter.CanUse(this) &&
                   Width < Dimensions.Dp(920) && !heroPhotoLoading && !isLoadingLastFm && !sawShimmer;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x000F && CanUseGpuAbout())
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

        void ShiftAboutDocHitRects(int dy)
        {
            if (dy == 0) return;
            GpuDocPresenter.ShiftRectY(ref genresRowRect, dy);
            GpuDocPresenter.ShiftRectY(ref lfmBioCardRect, dy);
            GpuDocPresenter.ShiftRectY(ref lfmBioToggleRect, dy);
            GpuDocPresenter.ShiftRectY(ref lfmReadMoreRect, dy);
            GpuDocPresenter.ShiftRectY(ref bioCardRect, dy);
            GpuDocPresenter.ShiftRectY(ref ytBioToggleRect, dy);
            GpuDocPresenter.ShiftRectY(ref lfmHintRect, dy);
            for (int i = 0; i < simItemRects.Count; i++)
            {
                Rectangle sr = simItemRects[i];
                if (!sr.IsEmpty) simItemRects[i] = new Rectangle(sr.X, sr.Y + dy, sr.Width, sr.Height);
            }
        }

        string BuildAboutDocSig(int topH)
        {
            int simThumbSig = 0;
            for (int i = 0; i < ytSimThumbs.Count; i++)
            {
                string tk = ytSimThumbs[i];
                Bitmap b = !string.IsNullOrEmpty(tk) ? ArtLoader.GetThumb(tk) : null;
                if (b != null) simThumbSig = unchecked(simThumbSig * 31 + b.GetHashCode());
            }
            int docHover = hoverKind >= 2 ? hoverKind : 0;
            int docHoverIdx = hoverKind == 5 ? hoverIdx : -1;
            return string.Concat(
                Width.ToString(), "x", topH.ToString(), "|", Dimensions.ScaleVersion.ToString(), "|",
                Theme.Bg.ToArgb().ToString(), "|", Theme.SurfaceContainer.ToArgb().ToString(), "|",
                Theme.SurfaceContainerHigh.ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
                Theme.Text.ToArgb().ToString(), "|", Theme.Muted.ToArgb().ToString(), "|",
                Theme.LightMode ? "1" : "0", "|", bottomContentPad.ToString(), "|",
                bioExpanded ? "1" : "0", lfmBioExpanded ? "1" : "0", heroPhotoFailed ? "1" : "0", "|",
                heroPhoto != null ? heroPhoto.GetHashCode().ToString() : "0", "|",
                tags.Count.ToString(), ",", lastfmSimilar.Count.ToString(), ",", ytSimilar.Count.ToString(), "|",
                (lastfmListeners ?? "").Length.ToString(), ",", (lastfmPlaycount ?? "").Length.ToString(), ",", (lastfmBio ?? "").Length.ToString(), "|",
                ((int)Math.Round(genresScrollX)).ToString(), "|",
                docHover.ToString(), ",", docHoverIdx.ToString(), "|", simThumbSig.ToString());
        }

        bool TryPaintGpu()
        {
            if (Width < 10 || Height < 10) return false;
            int topH = Dimensions.TopAppBarHeight;
            float tAnim = Math.Max(0f, Math.Min(1f, openAnim));
            int animY = (int)Math.Round((1f - tAnim) * Dimensions.Dp(18));
            int targetOffset = 0;
            string docSig = BuildAboutDocSig(topH);
            string topSig = string.Concat(
                Width.ToString(), "x", topH.ToString(), "|", Dimensions.ScaleVersion.ToString(), "|",
                Theme.Bg.ToArgb().ToString(), "|", Theme.Text.ToArgb().ToString(), "|",
                Theme.LightMode ? "1" : "0", "|", displayName ?? "", "|", (hoverKind == 1 ? "1" : "0"));

            return gpuDoc.PresentPinnedHeaderDoc(
                Handle, Width, Height, topH, MaxGpuDocHeight,
                docSig,
                delegate(Graphics mg)
                {
                    sawShimmer = false;
                    int endY = PaintAboutVerticalBody(mg, Width, topH, 0, 0, 0.0);
                    if (sawShimmer)
                    {
                        EnsureShimmerTimer(true);
                        return 0;
                    }
                    gpuDocOffsetRef = 0;
                    return Math.Max(1, endY - topH + bottomContentPad + Dimensions.Dp(28));
                },
                delegate(Graphics dg) { PaintAboutVerticalBody(dg, Width, topH, 0, 0, 0.0); },
                delegate(int docH)
                {
                    maxScrollY = Math.Max(0, docH - (Height - topH));
                    Anim.ClampScroll(this, "aascroll", ref scrollY, ref scrollTarget, maxScrollY);
                    targetOffset = -scrollY + animY;
                    int dy = targetOffset - gpuDocOffsetRef;
                    if (dy != 0)
                    {
                        ShiftAboutDocHitRects(dy);
                        gpuDocOffsetRef = targetOffset;
                    }
                },
                delegate { return targetOffset; },
                topSig,
                delegate(Graphics tg) { PaintAboutTopBar(tg, Width, topH); },
                delegate { EnsureShimmerTimer(false); });
        }
    }
}
