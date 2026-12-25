using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

partial class ExpressiveDrawerOverlay : SheetOverlayBase
{
    public Action OnClosed = null;

    DrawerModel model;
    int scrollY, scrollTarget, maxScrollY;
    bool bioExpanded;

    Rectangle sheetRect;
    Rectangle handleZoneRect;
    Rectangle bodyClipRect;
    Rectangle likeBtnRect;
    Rectangle playBtnRect;
    Rectangle bioRect;
    Rectangle volSliderRect;
    Rectangle volMuteRect;
    List<ArtistHit> artistHits = new List<ArtistHit>();
    Rectangle[] tileRects = new Rectangle[0];
    List<Rectangle> itemRects = new List<Rectangle>();
    List<DrawerActionItem> flatItems = new List<DrawerActionItem>();
    List<int> itemGroupIdx = new List<int>();
    List<bool> itemIsFirst = new List<bool>();
    List<bool> itemIsLast = new List<bool>();

    int hoverKind; // 0=none, 1=like, 2=play, 3=tile, 4=item, 5=bio, 6=artistHit, 7=volMute
    int hoverIdx = -1;
    int pressedKind;
    int pressedIdx = -1;
    readonly AnimMorph itemMorph;
    readonly AnimMorph tileMorph;

    bool dragVol;
    readonly TouchScroller touchScroll = new TouchScroller();

    Bitmap sheetCacheBmp;
    int sheetCacheW, sheetCacheH;
    int sheetCacheGen = 0;
    bool sheetCacheHasHits = false;
    bool sheetCacheDirty = true;
    string cachedBioText = null;
    int cachedBioW = -1;
    bool cachedBioExpanded = false;
    int cachedBioH = 0;
    bool cachedBioOverflows = false;

    public ExpressiveDrawerOverlay()
    {
        Action morphTick = delegate { InvalidateSheetCache(); Invalidate(); };
        itemMorph = new AnimMorph(this, "itemMorph", morphTick);
        tileMorph = new AnimMorph(this, "tileMorph", morphTick);
    }

    void InvalidateSheetCache()
    {
        sheetCacheDirty = true;
        sheetCacheHasHits = false;
    }

    void DisposeSheetCache()
    {
        if (sheetCacheBmp != null) { sheetCacheBmp.Dispose(); sheetCacheBmp = null; }
        sheetCacheW = 0;
        sheetCacheH = 0;
        sheetCacheHasHits = false;
        sheetCacheDirty = true;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        cachedBioW = -1;
        InvalidateSheetCache();
    }

    public override void OnScaleChanged()
    {
        cachedBioW = -1;
        InvalidateSheetCache();
        base.OnScaleChanged();
    }

    public void ShowDrawer(Control host, DrawerModel m)
    {
        if (m == null) return;
        model = m;
        bioExpanded = false;
        cachedBioW = -1;
        closing = false;
        DisposeSheetCache();
        Anim.ResetScroll(this, "scroll", ref scrollY, ref scrollTarget);
        bodyClipRect = Rectangle.Empty;
        hoverKind = 0;
        hoverIdx = -1;
        pressedKind = 0;
        pressedIdx = -1;
        itemMorph.Cancel();
        tileMorph.Cancel();
        touchScroll.Cancel();
        dragVol = false;

        if (Visible && bgSnap != null && host != null &&
            bgSnap.Width == host.ClientSize.Width && bgSnap.Height == host.ClientSize.Height)
        {
            SetBounds(0, 0, host.ClientSize.Width, host.ClientSize.Height);
        }
        else
        {
            CaptureHostBackdrop(host);
        }
        AnimateSheetOpen("sheet", 0.02f, 230, delegate
        {
            if (!IsDisposed) InvalidateSheetCache();
        });
    }

    public void RefreshCurrentModel()
    {
        if (IsDisposed || !Visible || closing || model == null || model.RefreshBuilder == null) return;
        DrawerModel updated = model.RefreshBuilder();
        if (updated == null) return;
        updated.RefreshBuilder = model.RefreshBuilder;
        model = updated;
        hoverKind = 0;
        hoverIdx = -1;
        pressedKind = 0;
        pressedIdx = -1;
        InvalidateSheetCache();
        Invalidate();
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    public void CloseOverlay(bool immediate)
    {
        touchScroll.Cancel();
        AnimateSheetClose("sheet", 170, immediate, true, delegate
        {
            itemMorph.Cancel();
            tileMorph.Cancel();
            hoverKind = 0;
            hoverIdx = -1;
            pressedKind = 0;
            pressedIdx = -1;
            DisposeSheetCache();
            if (OnClosed != null) OnClosed();
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            touchScroll.Cancel();
            itemMorph.Cancel();
            tileMorph.Cancel();
            DisposeSheetCache();
        }
        base.Dispose(disposing);
    }

    int SheetW()
    {
        if (Width < Dimensions.Dp(560)) return Width;
        return Math.Min(Dimensions.Dp(480), Width - Dimensions.Dp(32));
    }

    int MeasureBioHeight(string bio, int textW)
    {
        bool overflows;
        return MeasureBioHeight(bio, textW, out overflows);
    }

    int MeasureBioHeight(string bio, int textW, out bool overflows)
    {
        overflows = false;
        if (string.IsNullOrEmpty(bio) || textW < 60) return 0;
        if (cachedBioW == textW && cachedBioExpanded == bioExpanded && string.Equals(cachedBioText, bio, StringComparison.Ordinal))
        {
            overflows = cachedBioOverflows;
            return cachedBioH;
        }
        try
        {
            using (Bitmap b = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(b))
            {
                SizeF sz = g.MeasureString(bio, Theme.Small, textW);
                float lineH = Math.Max(14f, Theme.Small.GetHeight(g));
                int collapsedTextH = (int)Math.Ceiling(lineH * 3f) + Dimensions.Dp(4);
                int fullTextH = Math.Max(Dimensions.Dp(36), Math.Min(Dimensions.Dp(200), (int)Math.Ceiling(sz.Height) + Dimensions.Dp(4)));
                overflows = (int)Math.Ceiling(sz.Height) > collapsedTextH - Dimensions.Dp(2);
                int toggleH = overflows ? Dimensions.Dp(22) : 0;
                int totalBioH = (bioExpanded ? fullTextH : Math.Min(fullTextH, collapsedTextH)) + toggleH;
                cachedBioText = bio;
                cachedBioW = textW;
                cachedBioExpanded = bioExpanded;
                cachedBioOverflows = overflows;
                cachedBioH = totalBioH;
                return totalBioH;
            }
        }
        catch { return Dimensions.Dp(60); }
    }

    int ComputeSheetGeometry(out int headerEndY, out int bodyViewTop, out int bodyViewBottom, out int totalBodyH)
    {
        int sw = SheetW();
        int sx = (Width - sw) / 2;
        int pad = Dimensions.Dp(16);
        int innerW = Math.Max(140, sw - pad * 2);

        int handleZoneH = Dimensions.Dp(20);
        int topBlockH = handleZoneH;
        int hdrInset = Dimensions.Dp(16);
        int bioTextW = Math.Max(80, innerW - hdrInset * 2);

        int groupGap = Dimensions.Dp(8);
        int itemGap = 2;
        int bodyH = Dimensions.Dp(4);
        if (model != null)
        {
            if (model.Header != null)
            {
                int artSz = model.Header.IsArtist ? Dimensions.SheetArtistArtworkSize : Dimensions.SheetHeaderArtworkSize;
                bodyH += artSz + Dimensions.Dp(12);
                if (!string.IsNullOrEmpty(model.Header.Bio))
                    bodyH += MeasureBioHeight(model.Header.Bio, bioTextW) + Dimensions.Dp(8);
            }
            if (model.ShowVolume) bodyH += Dimensions.SheetVolumeCardHeight + groupGap;
            if (model.PrimaryActions != null && model.PrimaryActions.Count > 0)
                bodyH += Dimensions.SheetPrimaryActionHeight + groupGap;
            if (model.Groups != null)
            {
                for (int gi = 0; gi < model.Groups.Count; gi++)
                {
                    DrawerActionGroup grp = model.Groups[gi];
                    if (grp == null || grp.Items == null || grp.Items.Count == 0) continue;
                    for (int ii = 0; ii < grp.Items.Count; ii++)
                    {
                        DrawerActionItem it = grp.Items[ii];
                        int rh = string.IsNullOrEmpty(it.Subtitle) ? Dimensions.SheetRowHeight : Dimensions.SheetRowWithSubHeight;
                        bodyH += rh;
                        if (ii < grp.Items.Count - 1) bodyH += itemGap;
                    }
                    bodyH += groupGap;
                }
            }
            if (!string.IsNullOrEmpty(model.FooterText)) bodyH += Dimensions.Dp(24);
        }
        bodyH += Dimensions.Dp(14);

        int maxSheetH = Math.Max(200, (int)(Height * Dimensions.SheetMaxHeightFraction));
        int desiredSheetH = topBlockH + bodyH;
        int sh = Math.Min(maxSheetH, desiredSheetH);
        int hiddenOffset = (int)Math.Round((1f - sheetAnim) * sh);
        int sy = Height - sh + hiddenOffset;

        sheetRect = new Rectangle(sx, sy, sw, sh);
        handleZoneRect = new Rectangle(sx, sy, sw, Dimensions.Dp(24));
        headerEndY = sy + topBlockH;
        bodyViewTop = headerEndY;
        bodyViewBottom = sy + sh;
        bodyClipRect = new Rectangle(sx, Math.Max(sy, bodyViewTop), sw, Math.Max(10, bodyViewBottom - bodyViewTop));
        totalBodyH = bodyH;
        maxScrollY = Math.Max(0, bodyH - Math.Max(40, bodyViewBottom - bodyViewTop));
        Anim.ClampScroll(this, "scroll", ref scrollY, ref scrollTarget, maxScrollY);
        return sx;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (maxScrollY > 0)
        {
            Anim.SmoothScroll(this, "scroll", scrollY, ref scrollTarget, -e.Delta * 0.85f, maxScrollY, 180,
                delegate(int v) { scrollY = v; InvalidateSheetCache(); Invalidate(); });
        }
        base.OnMouseWheel(e);
    }

    void ReleaseDrawerPress()
    {
        if (pressedKind == 4) itemMorph.Release();
        else if (pressedKind == 3) tileMorph.Release();
        pressedKind = 0;
        pressedIdx = -1;
    }

    void OnDrawerSnapBack()
    {
        if (!IsDisposed) { InvalidateSheetCache(); Invalidate(); }
    }

    void ClearDrawerHoverAndPress()
    {
        ReleaseDrawerPress();
        if (hoverKind != 0) { hoverKind = 0; hoverIdx = -1; InvalidateSheetCache(); }
    }

    void OnDrawerScrollStep() { InvalidateSheetCache(); Invalidate(); }

    void OnDrawerDragStep() { Invalidate(); Update(); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (MoveSheetDrag(e, ClearDrawerHoverAndPress, OnDrawerDragStep)) return;
        if (dragVol && model != null && model.ShowVolume && volSliderRect.Width > 8)
        {
            double frac = Math.Max(0.0, Math.Min(1.0, (e.X - volSliderRect.X) / (double)volSliderRect.Width));
            int nv = (int)Math.Round(frac * 100.0);
            if (nv != model.Volume)
            {
                model.Volume = nv;
                model.Muted = nv == 0;
                if (model.OnVolumeChanged != null) model.OnVolumeChanged(nv);
                InvalidateSheetCache();
                Invalidate();
            }
            return;
        }
        if (MoveSheetScroll(touchScroll, "scroll", e, ref scrollY, ref scrollTarget, maxScrollY,
            "sheet", sheetRect.Height, ReleaseDrawerPress, OnDrawerScrollStep, OnDrawerSnapBack))
        {
            if (sheetDrag.Active && hoverKind != 0) { hoverKind = 0; hoverIdx = -1; InvalidateSheetCache(); }
            return;
        }

        int hk, hi;
        HitTest(e.Location, out hk, out hi);
        Cursor nextCur = (hk != 0 || !sheetRect.Contains(e.Location)) ? AppCursors.Hand
            : (handleZoneRect.Contains(e.Location) ? AppCursors.Grab : AppCursors.Default);
        if (Cursor != nextCur) Cursor = nextCur;
        if (hk != hoverKind || hi != hoverIdx)
        {
            hoverKind = hk;
            hoverIdx = hi;
            InvalidateSheetCache();
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (pressedKind == 4) itemMorph.Release();
        else if (pressedKind == 3) tileMorph.Release();
        if (hoverKind != 0) { hoverKind = 0; hoverIdx = -1; InvalidateSheetCache(); Invalidate(); }
    }

    void HitTest(Point pt, out int kind, out int idx)
    {
        kind = 0; idx = -1;
        if (!bodyClipRect.Contains(pt)) return;
        if (likeBtnRect != Rectangle.Empty && likeBtnRect.Contains(pt)) { kind = 1; return; }
        if (playBtnRect != Rectangle.Empty && playBtnRect.Contains(pt)) { kind = 2; return; }
        if (bioRect != Rectangle.Empty && bioRect.Contains(pt)) { kind = 5; return; }
        for (int i = 0; i < artistHits.Count; i++)
            if (artistHits[i].Rect.Contains(pt)) { kind = 6; idx = i; return; }
        if (volMuteRect != Rectangle.Empty && volMuteRect.Contains(pt)) { kind = 7; return; }
        for (int i = 0; i < tileRects.Length; i++)
        {
            if (tileRects[i] != Rectangle.Empty && tileRects[i].Contains(pt))
            {
                if (model != null && model.PrimaryActions != null && i < model.PrimaryActions.Count && model.PrimaryActions[i].Enabled)
                {
                    kind = 3;
                    idx = i;
                }
                return;
            }
        }
        for (int i = 0; i < itemRects.Count; i++)
        {
            if (itemRects[i] != Rectangle.Empty && itemRects[i].Contains(pt))
            {
                if (i < flatItems.Count && flatItems[i].Enabled)
                {
                    kind = 4;
                    idx = i;
                }
                return;
            }
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button == MouseButtons.Right)
        {
            int hk, hi;
            HitTest(e.Location, out hk, out hi);
            if (hk == 3 && model != null && hi >= 0 && hi < model.PrimaryActions.Count)
            {
                DrawerPrimaryAction pa = model.PrimaryActions[hi];
                if (pa.Enabled && pa.OnAltClick != null)
                {
                    pa.OnAltClick();
                    CloseOverlay();
                    return;
                }
            }
            if (!sheetRect.Contains(e.Location)) CloseOverlay();
            return;
        }
        if (e.Button != MouseButtons.Left) return;

        if (!sheetRect.Contains(e.Location))
        {
            CloseOverlay();
            return;
        }

        if (model != null && model.ShowVolume && volSliderRect != Rectangle.Empty)
        {
            Rectangle volHit = Rectangle.Inflate(volSliderRect, 6, 10);
            if (bodyClipRect.Contains(e.Location) && volHit.Contains(e.Location))
            {
                dragVol = true;
                Capture = true;
                double frac = Math.Max(0.0, Math.Min(1.0, (e.X - volSliderRect.X) / (double)Math.Max(1, volSliderRect.Width)));
                int nv = (int)Math.Round(frac * 100.0);
                model.Volume = nv;
                model.Muted = nv == 0;
                if (model.OnVolumeChanged != null) model.OnVolumeChanged(nv);
                InvalidateSheetCache();
                Invalidate();
                return;
            }
        }

        if (handleZoneRect.Contains(e.Location))
        {
            ReleaseDrawerPress();
            if (hoverKind != 0)
            {
                hoverKind = 0;
                hoverIdx = -1;
                InvalidateSheetCache();
            }
            BeginSheetDrag("sheet", e.Y, sheetRect.Height, OnDrawerSnapBack);
            return;
        }

        int hk2, hi2;
        HitTest(e.Location, out hk2, out hi2);
        pressedKind = hk2;
        pressedIdx = hi2;
        if (hk2 == 4 && hi2 >= 0) itemMorph.Press(hi2);
        else if (hk2 == 3 && hi2 >= 0) tileMorph.Press(hi2);

        if (bodyClipRect.Contains(e.Location))
            BeginSheetBodyGesture(touchScroll, "scroll", e.Location, scrollY, maxScrollY, "sheet", sheetRect.Height, OnDrawerSnapBack);
        InvalidateSheetCache();
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (EndSheetDrag())
        {
            pressedKind = 0;
            pressedIdx = -1;
            return;
        }
        if (dragVol)
        {
            dragVol = false;
            Capture = false;
            if (model != null && model.OnVolumeCommitted != null) model.OnVolumeCommitted(model.Volume);
            InvalidateSheetCache();
            Invalidate();
            return;
        }
        if (touchScroll.End(this, "scroll", ref scrollY, ref scrollTarget, maxScrollY, delegate(int v) { scrollY = v; InvalidateSheetCache(); Invalidate(); }))
        {
            pressedKind = 0;
            pressedIdx = -1;
            return;
        }

        int pk = pressedKind;
        int pi = pressedIdx;
        pressedKind = 0;
        pressedIdx = -1;

        int hk = 0, hi = -1;
        bool validClick = e.Button == MouseButtons.Left && model != null;
        if (validClick)
        {
            HitTest(e.Location, out hk, out hi);
            validClick = hk == pk && hi == pi;
        }

        if (validClick && hk == 3 && model.PrimaryActions != null && hi >= 0 && hi < model.PrimaryActions.Count)
        {
            DrawerPrimaryAction pa = model.PrimaryActions[hi];
            if (pa.Enabled && pa.OnClick != null)
            {
                Action act = pa.OnClick;
                if (!pa.KeepOpen)
                {
                    tileMorph.Press(hi, 110);
                    InvalidateSheetCache();
                    Invalidate();
                    CloseOverlay();
                }
                else
                {
                    tileMorph.Release();
                    InvalidateSheetCache();
                    Invalidate();
                }
                act();
                return;
            }
        }
        if (validClick && hk == 4 && hi >= 0 && hi < flatItems.Count)
        {
            DrawerActionItem it = flatItems[hi];
            if (it.Enabled && it.OnClick != null)
            {
                Action act = it.OnClick;
                if (!it.KeepOpen)
                {
                    itemMorph.Press(hi, 110);
                    InvalidateSheetCache();
                    Invalidate();
                    CloseOverlay();
                }
                else
                {
                    itemMorph.Release();
                    InvalidateSheetCache();
                    Invalidate();
                }
                act();
                return;
            }
        }

        if (pk == 4) itemMorph.Release();
        else if (pk == 3) tileMorph.Release();
        InvalidateSheetCache();
        Invalidate();

        if (!validClick) return;

        if (hk == 1 && model.Header != null && model.Header.OnLike != null)
        {
            model.Header.IsLiked = !model.Header.IsLiked;
            model.Header.OnLike();
            InvalidateSheetCache();
            Invalidate();
            return;
        }
        if (hk == 2 && model.Header != null && model.Header.OnPlay != null)
        {
            Action act = model.Header.OnPlay;
            CloseOverlay();
            act();
            return;
        }
        if (hk == 5)
        {
            bioExpanded = !bioExpanded;
            InvalidateSheetCache();
            Invalidate();
            return;
        }
        if (hk == 6 && model.Header != null && model.Header.OnArtistLinkClicked != null && hi >= 0 && hi < artistHits.Count)
        {
            ArtistHit ah = artistHits[hi];
            Action<string, string> act = model.Header.OnArtistLinkClicked;
            CloseOverlay();
            act(ah.Name, ah.BrowseId);
            return;
        }
        if (hk == 7 && model.ShowVolume && model.OnToggleMute != null)
        {
            model.Muted = !model.Muted;
            model.OnToggleMute();
            InvalidateSheetCache();
            Invalidate();
            return;
        }
    }
}

