using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

// ===============================================================
//  Direct2D Hardware HWND Scroll Presenter for SettingsView
//  Caches per-item VRAM tiles inside Direct2DPresenter so
//  Settings scrolling composites GPU textures without CPU redraws.
// ===============================================================
partial class SettingsView
{
    const int SearchTileRowId = -2;
    const int PinnedPreviewTileRowId = -3;

    Direct2DPresenter gpuPresenter;
    Bitmap gpuTileScratch;

    void ClearGpuTiles()
    {
        if (gpuPresenter != null) gpuPresenter.ClearTiles();
    }

    void ReleaseGpuResources()
    {
        if (gpuPresenter != null) gpuPresenter.ReleaseTextures();
        if (gpuTileScratch != null) { gpuTileScratch.Dispose(); gpuTileScratch = null; }
    }

    void DisposeGpuResources()
    {
        ReleaseGpuResources();
        if (gpuPresenter != null) { gpuPresenter.Dispose(); gpuPresenter = null; }
    }

    public void TrimMemory(bool aggressive)
    {
        if (aggressive || !Visible) ReleaseGpuResources();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) ReleaseGpuResources();
        else if (anyLoading || hasLivePreview)
        {
            EnsureSettingsAnimSubscribed();
            Anim.Wake();
        }
    }

    bool CanUseGpuScroll()
    {
        if (!Direct2DEngine.IsActive || Direct2DPresenter.IsInContentionBackoff ||
            IsDisposed || !IsHandleCreated || !Visible ||
            Width < 10 || Height < 10 || DesignMode ||
            IsTwoPane || (searchTb != null && searchTb.Visible))
            return false;
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x000F && CanUseGpuScroll())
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

    void EnsureGpuTileScratch(int w, int h)
    {
        if (gpuTileScratch == null || gpuTileScratch.Width < w || gpuTileScratch.Height < h)
        {
            int allocW = Math.Max(w, gpuTileScratch != null ? gpuTileScratch.Width : 0);
            int allocH = Math.Max(h, gpuTileScratch != null ? gpuTileScratch.Height : 0);
            if (gpuTileScratch != null) gpuTileScratch.Dispose();
            gpuTileScratch = new Bitmap(allocW, allocH, PixelFormat.Format32bppPArgb);
        }
    }

    string BuildItemTileKey(int i, int rh)
    {
        SItem it = items[i];
        int knobQ = it.Kind == 1 ? (int)Math.Round(it.Knob * 100f) : 0;
        int pmQ = pressMorph.QuantizedFor(i);
        string dynPart = "";
        if (it.Kind == 7)
        {
            dynPart = ComputePreviewTileStateKey();
        }
        else if (it.Loading)
        {
            dynPart = "|ld|" + (sw.ElapsedMilliseconds / (Anim.EcoMode ? 50 : 33)).ToString();
        }
        return string.Concat(
            itemsVer.ToString(), "|",
            Width.ToString(), "x", rh.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.Bg.ToArgb().ToString(), "|",
            Theme.SurfaceContainer.ToArgb().ToString(), "|",
            Theme.SurfaceContainerHigh.ToArgb().ToString(), "|",
            Theme.Accent.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|",
            Theme.LightMode ? "1" : "0", "|",
            Theme.HasCustomBg ? "1" : "0", "|",
            hover == i ? "1" : "0",
            pmQ.ToString(), "|",
            pressIdx == i ? "1" : "0",
            hoverSwitch == i ? "1" : "0",
            pressSwitch == i ? "1" : "0",
            hoverTrash == i ? "1" : "0",
            pressTrash == i ? "1" : "0",
            it.On ? "1" : "0",
            it.Disabled ? "1" : "0", "|",
            HasTwoTargetSwitch(it) ? "1" : "0", "|",
            it.Sel.ToString(), "|",
            knobQ.ToString(), "|",
            it.Value ?? "",
            dynPart);
    }

    bool DrawOrUploadTile(int rowId, string key, RectangleF dst, int w, int h, Color viewBg, Action<Graphics> renderTile)
    {
        int unusedY;
        if (gpuPresenter.TryDrawCachedTile(rowId, key, dst, out unusedY))
            return true;

        gpuPresenter.PauseTiming();
        try
        {
            EnsureGpuTileScratch(w, h);
            using (Graphics tg = Graphics.FromImage(gpuTileScratch))
            {
                tg.SmoothingMode = SmoothingMode.AntiAlias;
                tg.TextRenderingHint = Theme.HasCustomBg ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.ClearTypeGridFit;
                tg.Clear(Theme.HasCustomBg ? Color.Transparent : viewBg);
                renderTile(tg);
            }
        }
        finally
        {
            gpuPresenter.ResumeTiming();
        }
        return gpuPresenter.UploadAndDrawTile(rowId, key, gpuTileScratch, w, h, dst, 0);
    }

    bool TryPaintGpu()
    {
        if (Width < 10 || Height < 10) return false;
        if (gpuPresenter == null) gpuPresenter = new Direct2DPresenter(32);
        if (!gpuPresenter.BeginFrame(Handle, Width, Height)) return false;

        try
        {
            Color viewBg = BackColor;
            gpuPresenter.Clear(viewBg);
            if (Theme.HasCustomBg) Theme.DrawCustomBgGpu(gpuPresenter, this);
            else gpuPresenter.ClearTextureSlot(Direct2DPresenter.SlotBottomBar);

            int topY = TopStartY();
            int enterOffY = enterAnim < 0.999f ? (int)Math.Round((1f - enterAnim) * 12f) : 0;

            if (ShowSearchBar)
            {
                Rectangle sr = SearchBarRect();
                int sy = sr.Y + enterOffY;
                if (sr.Height > 0 && sy + sr.Height >= 0 && sy <= Height)
                {
                    bool tbFocused = searchTb != null && searchTb.Focused;
                    string tbText = searchTb != null ? (searchTb.Text ?? "") : "";
                    string sKey = string.Concat(
                        Width.ToString(), "x", sr.Height.ToString(), "|",
                        Dimensions.ScaleVersion.ToString(), "|",
                        Theme.Bg.ToArgb().ToString(), "|",
                        Theme.SurfaceContainerHighest.ToArgb().ToString(), "|",
                        Theme.Accent.ToArgb().ToString(), "|",
                        Theme.Muted.ToArgb().ToString(), "|",
                        Theme.Text.ToArgb().ToString(), "|",
                        Theme.LightMode ? "1" : "0", "|",
                        Theme.HasCustomBg ? "1" : "0", "|",
                        tbFocused ? "1" : "0", "|",
                        tbText);
                    Rectangle localSr = new Rectangle(sr.X, 0, sr.Width, sr.Height);
                    RectangleF sDst = new RectangleF(0f, sy, Width, sr.Height);
                    if (!DrawOrUploadTile(SearchTileRowId, sKey, sDst, Width, sr.Height, viewBg,
                        delegate(Graphics tg) { PaintSearchBarPillAt(tg, localSr); }))
                    {
                        gpuPresenter.EndFrame();
                        return false;
                    }
                }
            }

            if (hasPinnedLyricsPreview && string.IsNullOrEmpty(searchQuery))
            {
                int prevY = (ShowSearchBar ? Dimensions.Dp(70) : Dimensions.Dp(8)) - scroll + enterOffY;
                int prevH = Dimensions.Dp(178);
                if (prevH > 0 && prevY + prevH >= 0 && prevY <= Height)
                {
                    int pX0 = X0(), pCw = ContentW();
                    if (!TryDrawLyricsPreviewCardDirect2D(gpuPresenter, new Rectangle(pX0, prevY, pCw, prevH)))
                    {
                        string pKey = string.Concat(
                            Width.ToString(), "x", prevH.ToString(), "|",
                            Dimensions.ScaleVersion.ToString(), "|",
                            Theme.Bg.ToArgb().ToString(), "|",
                            Theme.SurfaceContainer.ToArgb().ToString(), "|",
                            Theme.Accent.ToArgb().ToString(), "|",
                            Theme.Text.ToArgb().ToString(), "|",
                            Theme.Muted.ToArgb().ToString(), "|",
                            Theme.LightMode ? "1" : "0", "|",
                            Theme.HasCustomBg ? "1" : "0",
                            ComputePreviewTileStateKey());
                        RectangleF pDst = new RectangleF(0f, prevY, Width, prevH);
                        if (!DrawOrUploadTile(PinnedPreviewTileRowId, pKey, pDst, Width, prevH, viewBg,
                            delegate(Graphics tg) { DrawLyricsPreviewCard(tg, new Rectangle(pX0, 0, pCw, prevH)); }))
                        {
                            gpuPresenter.EndFrame();
                            return false;
                        }
                    }
                }
            }

            for (int i = 0; i < items.Count; i++)
            {
                int rh = hts[i];
                if (rh <= 0) continue;
                int y = topY + tops[i] - scroll + enterOffY;
                if (y + rh < 0 || y > Height) continue;

                int rowIndex = i;
                RectangleF dst = new RectangleF(0f, y, Width, rh);
                string key = BuildItemTileKey(i, rh);
                if (!DrawOrUploadTile(i, key, dst, Width, rh, viewBg,
                    delegate(Graphics tg) { PaintSettingsItemAt(tg, rowIndex, 0); }))
                {
                    gpuPresenter.EndFrame();
                    return false;
                }
            }

            if (enterAnim < 0.999f)
            {
                int fadeA = Math.Max(0, Math.Min(255, (int)((1f - enterAnim) * 120)));
                if (fadeA > 0)
                    gpuPresenter.FillSolidRect(new RectangleF(0f, 0f, Width, Height), Color.FromArgb(fadeA, viewBg));
            }

            return gpuPresenter.EndFrame();
        }
        catch
        {
            gpuPresenter.EndFrame();
            return false;
        }
    }
}
