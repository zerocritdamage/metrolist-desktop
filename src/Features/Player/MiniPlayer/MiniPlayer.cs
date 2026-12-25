using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

// 1:1 port of ui/components/MiniPlayer.kt & ui/design/expressive/components/ExpressiveMiniPlayer.kt
sealed partial class MiniPlayerControl : Surface, IUiComponent, IMemoryTrimmable
{
    public TrackList UnderlayList;
    public SettingsView UnderlaySettings;
    public Func<Track> GetCurrentTrack;
    public Func<Bitmap> GetArtwork;
    public Func<float> GetArtAlpha;
    public Func<bool> GetIsPlaying;
    public Func<bool> GetIsLoading;
    public Func<float> GetCookieAngle;

    public Action TogglePlayRequested;
    public Action NextRequested;
    public Action PrevRequested;
    public Action OpenPlayerRequested;
    public Action<Track> OpenTrackMenuRequested;
    public Action<int> VerticalDragStarted;
    public Action<int> VerticalDragMoved;
    public Action<int, float> VerticalDragEnded;

    Point mousePos = new Point(-1000, -1000);
    bool mouseIn = false;
    int lastHoverBtn = -1;
    bool pointerDown = false;
    int swipeStartX = 0;
    int downScreenY = 0;
    bool downOnButton = false;
    bool verticalDragging = false;
    bool horizSwiping = false;
    int lastDragScreenY = 0;
    int lastDragTick = 0;
    float dragVelY = 0f;

    Bitmap backdropCache;
    Color backdropBg = Color.Empty;
    bool backdropDirty = true;
    bool cookieFastPending = false;
    Rectangle cookieFastRect = Rectangle.Empty;
    Bitmap pillFgCache;
    string pillFgKey = "";
    Direct2DPresenter gpuPresenter;
    Bitmap staticFgCache;
    Bitmap cookieScratch;
    string backdropSig = "";
    int backdropGen = 0;
    int lastScrollBackdropTick = 0;
    string staticFgSig = "";
    int staticFgGen = 0;
    string cookieSig = "";
    int cookieGen = 0;

    public MiniPlayerControl()
    {
        BackColor = Theme.Bg;
        Cursor = AppCursors.Hand;
        GpuPaintHandler = TryPaintGpu;
    }

    Track CurrentTrack() { return GetCurrentTrack != null ? GetCurrentTrack() : null; }
    Bitmap ArtworkBitmap() { return GetArtwork != null ? GetArtwork() : null; }
    float ArtAlpha() { return GetArtAlpha != null ? GetArtAlpha() : 1f; }
    bool IsPlayingNow() { return GetIsPlaying != null && GetIsPlaying(); }
    bool IsLoadingTrack() { return GetIsLoading != null && GetIsLoading(); }
    float CookieAngle() { return GetCookieAngle != null ? GetCookieAngle() : 0f; }

    public void InvalidateBackdrop()
    {
        backdropDirty = true;
        cookieFastPending = false;
        backdropSig = "";
    }

    public void NotifyUnderlayDirty()
    {
        if (IsDisposed) return;
        bool scrolling = (UnderlayList != null && UnderlayList.IsScrolling) || (UnderlaySettings != null && UnderlaySettings.IsScrolling);
        if (scrolling)
        {
            int minMs = Anim.EcoMode ? 90 : 65;
            int nowTick = Environment.TickCount;
            bool hasCache = backdropCache != null;
            if (hasCache && lastScrollBackdropTick != 0 && unchecked(nowTick - lastScrollBackdropTick) < minMs)
                return;
            lastScrollBackdropTick = nowTick;
        }
        else
        {
            lastScrollBackdropTick = 0;
        }
        InvalidateBackdrop();
        if (Visible) Invalidate();
    }

    public void ReleaseTransientCaches()
    {
        if (backdropCache != null) { backdropCache.Dispose(); backdropCache = null; }
        if (staticFgCache != null) { staticFgCache.Dispose(); staticFgCache = null; }
        if (cookieScratch != null) { cookieScratch.Dispose(); cookieScratch = null; }
        if (pillFgCache != null) { pillFgCache.Dispose(); pillFgCache = null; }
        if (gpuPresenter != null) gpuPresenter.ReleaseTextures();
        backdropDirty = true;
        cookieFastPending = false;
        backdropSig = "";
        lastScrollBackdropTick = 0;
        staticFgSig = "";
        cookieSig = "";
        pillFgKey = "";
    }

    public void OnThemeChanged()
    {
        if (BackColor != Theme.Bg) BackColor = Theme.Bg;
        if (Visible) Invalidate();
    }

    public void OnScaleChanged()
    {
        InvalidateBackdrop();
        if (Visible) Invalidate();
    }

    public void TrimMemory(bool aggressive)
    {
        if (aggressive || !Visible) ReleaseTransientCaches();
    }

    int HitHoverTarget(Point pt)
    {
        if (Width <= 0 || Height <= 0) return -1;
        PointF pf = new PointF(pt.X, pt.Y);
        RectangleF aR, prR, plR, nR;
        GetExpressiveMiniGeometry(Width, Height, out aR, out prR, out plR, out nR);
        if (!prR.IsEmpty && prR.Contains(pf)) return 1;
        if (plR.Contains(pf)) return 2;
        if (nR.Contains(pf)) return 3;
        if (aR.Contains(pf)) return 4;
        return 0;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        mousePos = e.Location;
        mouseIn = true;
        if (pointerDown && !downOnButton && CurrentTrack() != null)
        {
            int curScreenY = Cursor.Position.Y;
            int dy = curScreenY - downScreenY;
            int dx = e.X - swipeStartX;
            int slop = Dimensions.Dp(7);
            if (!verticalDragging && !horizSwiping && (Math.Abs(dy) > slop || Math.Abs(dx) > slop))
            {
                if (Math.Abs(dy) > Math.Abs(dx) * 1.15f)
                {
                    verticalDragging = true;
                    lastDragScreenY = curScreenY;
                    lastDragTick = Environment.TickCount;
                    dragVelY = 0f;
                    Capture = true;
                    if (VerticalDragStarted != null) VerticalDragStarted(dy);
                }
                else
                {
                    horizSwiping = true;
                }
            }
            if (verticalDragging)
            {
                int nowTick = Environment.TickCount;
                int dtMs = unchecked(nowTick - lastDragTick);
                if (dtMs > 0)
                {
                    float instVel = (curScreenY - lastDragScreenY) * 1000f / dtMs;
                    dragVelY = dragVelY * 0.4f + instVel * 0.6f;
                    lastDragScreenY = curScreenY;
                    lastDragTick = nowTick;
                }
                if (VerticalDragMoved != null) VerticalDragMoved(dy);
                return;
            }
        }
        int hit = HitHoverTarget(e.Location);
        if (hit != lastHoverBtn)
        {
            lastHoverBtn = hit;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        mouseIn = false;
        lastHoverBtn = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        mousePos = e.Location;
        mouseIn = true;
        Track cur = CurrentTrack();
        if (e.Button == MouseButtons.Right && cur != null)
        {
            if (OpenTrackMenuRequested != null) OpenTrackMenuRequested(cur);
            return;
        }
        if (e.Button == MouseButtons.Left)
        {
            int hit = HitHoverTarget(e.Location);
            downOnButton = hit == 1 || hit == 2 || hit == 3;
            pointerDown = true;
            swipeStartX = e.X;
            downScreenY = Cursor.Position.Y;
            lastDragScreenY = downScreenY;
            lastDragTick = Environment.TickCount;
            dragVelY = 0f;
            verticalDragging = false;
            horizSwiping = false;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            base.OnMouseUp(e);
            return;
        }

        if (verticalDragging)
        {
            verticalDragging = false;
            pointerDown = false;
            horizSwiping = false;
            Capture = false;
            int dy = Cursor.Position.Y - downScreenY;
            float vel = unchecked(Environment.TickCount - lastDragTick) > 120 ? 0f : dragVelY;
            dragVelY = 0f;
            if (VerticalDragEnded != null) VerticalDragEnded(dy, vel);
            return;
        }

        bool wasDown = pointerDown;
        pointerDown = false;
        horizSwiping = false;
        Track cur = CurrentTrack();
        int dx = e.X - swipeStartX;
        if (wasDown && cur != null && Math.Abs(dx) > 65)
        {
            if (dx > 0) { if (PrevRequested != null) PrevRequested(); }
            else { if (NextRequested != null) NextRequested(); }
            return;
        }
        if (cur == null) return;

        RectangleF aR, prR, plR, nR;
        GetExpressiveMiniGeometry(Width, Height, out aR, out prR, out plR, out nR);
        PointF pt = new PointF(e.X, e.Y);
        if (plR.Contains(pt)) { if (TogglePlayRequested != null) TogglePlayRequested(); }
        else if (nR.Contains(pt)) { if (NextRequested != null) NextRequested(); }
        else if (!prR.IsEmpty && prR.Contains(pt)) { if (PrevRequested != null) PrevRequested(); }
        else { if (OpenPlayerRequested != null) OpenPlayerRequested(); }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (verticalDragging && !Capture)
        {
            verticalDragging = false;
            pointerDown = false;
            horizSwiping = false;
            int dy = Cursor.Position.Y - downScreenY;
            dragVelY = 0f;
            if (VerticalDragEnded != null) VerticalDragEnded(dy, 0f);
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (UnderlayList != null && UnderlayList.Visible)
            UnderlayList.ScrollWheelDelta(e.Delta);
        else if (UnderlaySettings != null && UnderlaySettings.Visible)
            UnderlaySettings.ScrollByWheel(e.Delta);
        base.OnMouseWheel(e);
    }

    public void InvalidateCookie()
    {
        if (IsDisposed || !Visible || Width <= 0 || Height <= 0) return;
        RectangleF artR, prevR, playR, nextR;
        GetExpressiveMiniGeometry(Width, Height, out artR, out prevR, out playR, out nextR);
        float inflate = Math.Max(3f, Dimensions.DpF(3f));
        Rectangle artDirty = Rectangle.Ceiling(RectangleF.Inflate(artR, inflate, inflate));
        artDirty.Intersect(ClientRectangle);
        if (!artDirty.IsEmpty)
        {
            cookieFastPending = true;
            cookieFastRect = artDirty;
            Invalidate(artDirty);
        }
    }

    bool PaintActiveUnderlaySlice(Graphics g)
    {
        if (UnderlayList != null && UnderlayList.Visible && Bounds.IntersectsWith(UnderlayList.Bounds))
        {
            Rectangle slice = new Rectangle(Left - UnderlayList.Left, Top - UnderlayList.Top, Width, Height);
            UnderlayList.PaintUnderlay(g, slice);
            return true;
        }
        if (UnderlaySettings != null && UnderlaySettings.Visible && Bounds.IntersectsWith(UnderlaySettings.Bounds))
        {
            Rectangle slice = new Rectangle(Left - UnderlaySettings.Left, Top - UnderlaySettings.Top, Width, Height);
            UnderlaySettings.PaintUnderlay(g, slice);
            return true;
        }
        return false;
    }

    void DrawExpressiveUnderlay(Graphics g, RectangleF pillRf, float rad)
    {
        bool hasList = UnderlayList != null && UnderlayList.Visible && Bounds.IntersectsWith(UnderlayList.Bounds);
        bool hasSet = !hasList && UnderlaySettings != null && UnderlaySettings.Visible && Bounds.IntersectsWith(UnderlaySettings.Bounds);
        if (hasList || hasSet)
        {
            GraphicsState uSt = g.Save();
            using (GraphicsPath pillInner = Gfx.RoundF(RectangleF.Inflate(pillRf, -2f, -2f), Math.Max(1f, rad - 2f)))
            {
                g.SetClip(pillInner, CombineMode.Exclude);
                PaintActiveUnderlaySlice(g);
            }
            g.Restore(uSt);
        }
        else
        {
            g.Clear(Theme.Bg);
        }
    }

    static void DrawExpressivePillChrome(Graphics g, RectangleF pillRf, float rad, Color pillBg)
    {
        using (SolidBrush shb = new SolidBrush(Color.FromArgb(Theme.LightMode ? 24 : 58, 0, 0, 0)))
            Gfx.FillRoundF(g, new RectangleF(pillRf.X, pillRf.Y + 1.5f, pillRf.Width, pillRf.Height), rad, shb);
        using (SolidBrush sb = new SolidBrush(pillBg))
            Gfx.FillRoundF(g, pillRf, rad, sb);
    }

    void DrawExpressiveBackdrop(Graphics g, RectangleF pillRf, float rad, Color pillBg)
    {
        DrawExpressiveUnderlay(g, pillRf, rad);
        DrawExpressivePillChrome(g, pillRf, rad, pillBg);
    }

    void DrawExpressiveArtworkAndSpinner(Graphics g, Track cur, Bitmap barBmp, float barArtAmt,
        RectangleF artR, Bitmap art, float angle, bool loadingNow)
    {
        if (ArtLoader.DisableImages) return;
        using (GraphicsPath poly = Gfx.BuildScallopedPolygon(artR, 9, 0.075f, angle))
        {
            if (barBmp != null && cur != null && barArtAmt >= 0.995f)
            {
                Gfx.DrawPolygonImage(g, barBmp, poly, artR, 1f);
            }
            else
            {
                Gfx.DrawPolygonImage(g, art, poly, artR, 1f);
                if (barBmp != null && cur != null && barArtAmt > 0.01f)
                    Gfx.DrawPolygonImage(g, barBmp, poly, artR, barArtAmt);
            }
        }
        if (cur != null && loadingNow)
        {
            using (SolidBrush ov = new SolidBrush(Color.FromArgb(115, 0, 0, 0)))
            using (GraphicsPath poly = Gfx.BuildScallopedPolygon(artR, 9, 0.075f, angle))
                g.FillPath(ov, poly);
            M3ProgressIndicators.DrawLoadingIndicator(g, artR.X + artR.Width * 0.5f, artR.Y + artR.Height * 0.5f, Dimensions.DpF(11f), Environment.TickCount / 1000.0, Color.White);
        }
    }

    void DrawExpressiveTextAndControls(Graphics g, Track cur, bool playing, Color onPill, Color subCol,
        RectangleF artR, RectangleF prevR, RectangleF playR, RectangleF nextR,
        bool hotPrev, bool hotPlay, bool hotNext, bool loadingNow)
    {
        float tx = ArtLoader.DisableImages ? Dimensions.DpF(18f) : (artR.Right + Dimensions.DpF(10f));
        float tRight = !prevR.IsEmpty ? prevR.X - Dimensions.DpF(8f) : playR.X - Dimensions.DpF(8f);
        RectangleF pillRf = new RectangleF(0.75f, 0.75f, Width - 1.5f, Height - 2.25f);
        RectangleF titleRf, subRf;
        SongRowComponent.ComputeTextLayout(pillRf, (int)Math.Round(tx), (int)Math.Round(tRight), out titleRf, out subRf);
        float btnIconSz = Dimensions.DpF(21f);
        if (cur != null)
        {
            Txt.DrawExact(g, cur.Title, Theme.BodyBold, onPill, titleRf, 0);
            Txt.DrawExact(g, loadingNow ? "Loading\u2026" : cur.ArtistShown, Theme.Small, subCol, subRf, 0);

            Color sideBg = Theme.LightMode ? Theme.SurfaceContainerLowest : Theme.OnAccent;
            Color sideFg = Theme.Accent;

            if (!prevR.IsEmpty)
                M3Buttons.DrawIconButton(g, prevR, IK.Prev, true, sideBg, sideFg, Color.Transparent, -1f, hotPrev ? 1f : 0f, 0f, true, btnIconSz);

            M3Buttons.DrawIconButton(g, playR, playing ? IK.Pause : IK.Play, true, Theme.Accent, Theme.OnAccent, Color.Transparent, -1f, hotPlay ? 1f : 0f, 0f, true, btnIconSz);
            M3Buttons.DrawIconButton(g, nextR, IK.Next, true, sideBg, sideFg, Color.Transparent, -1f, hotNext ? 1f : 0f, 0f, true, btnIconSz);
        }
        else
        {
            Txt.DrawExact(g, "Metrolist", Theme.BodyBold, onPill, titleRf, 0);
            Txt.DrawExact(g, "Tap any song to start playing", Theme.Small, subCol, subRf, 0);
        }
    }

    void DrawExpressiveForeground(Graphics g, Track cur, Bitmap barBmp, float barArtAmt, bool playing,
        RectangleF pillRf, float rad, Color pillBg, Color onPill, Color subCol,
        RectangleF artR, RectangleF prevR, RectangleF playR, RectangleF nextR,
        bool hotPrev, bool hotPlay, bool hotNext, Bitmap art, float angle, bool loadingNow)
    {
        DrawExpressivePillChrome(g, pillRf, rad, pillBg);
        DrawExpressiveArtworkAndSpinner(g, cur, barBmp, barArtAmt, artR, art, angle, loadingNow);
        DrawExpressiveTextAndControls(g, cur, playing, onPill, subCol, artR, prevR, playR, nextR, hotPrev, hotPlay, hotNext, loadingNow);
    }

    bool TryPaintGpu(IntPtr hwnd, int w, int h)
    {
        if (w < 10 || h < 10) return false;
        if (Direct2DPresenter.IsInContentionBackoff) return false;
        if (pillFgCache != null) { pillFgCache.Dispose(); pillFgCache = null; pillFgKey = ""; }
        if (gpuPresenter == null) gpuPresenter = new Direct2DPresenter();
        if (!gpuPresenter.BeginFrame(hwnd, w, h)) return false;

        try
        {
            Track cur = CurrentTrack();
            Bitmap barBmp = ArtworkBitmap();
            float barArtAmt = ArtAlpha();
            bool playing = IsPlayingNow();
            bool loadingNow = cur != null && IsLoadingTrack();
            Point bm = mouseIn ? mousePos : new Point(-1000, -1000);
            bool inBar = mouseIn && ClientRectangle.Contains(bm);
            RectangleF pillRf = new RectangleF(0.75f, 0.75f, w - 1.5f, h - 2.25f);
            float rad = pillRf.Height * 0.5f;
            Color pillBg = cur != null ? Theme.PrimaryContainer : Theme.SurfaceContainer;
            Color onPill = cur != null ? Theme.OnPrimaryContainer : Theme.Text;
            Color subCol = SongRowComponent.ActiveSubtitleColor(onPill);

            RectangleF artR, prevR, playR, nextR;
            GetExpressiveMiniGeometry(w, h, out artR, out prevR, out playR, out nextR);
            bool hotPrev = inBar && !prevR.IsEmpty && prevR.Contains(bm.X, bm.Y);
            bool hotPlay = inBar && playR.Contains(bm.X, bm.Y);
            bool hotNext = inBar && nextR.Contains(bm.X, bm.Y);
            Bitmap art = cur != null ? (ArtLoader.GetThumb(cur.Src) ?? ArtLoader.Placeholder(cur.Title + cur.Artist)) : ArtLoader.Placeholder("none");
            float angle = Theme.UiEnhancements ? CookieAngle() : 0f;

            bool listVis = UnderlayList != null && UnderlayList.Visible;
            bool setVis = !listVis && UnderlaySettings != null && UnderlaySettings.Visible;
            bool listScrolling = (listVis && UnderlayList.IsScrolling) || (setVis && UnderlaySettings.IsScrolling);
            int uScroll = listVis ? UnderlayList.ScrollY : (setVis ? UnderlaySettings.ScrollOffset : 0);
            int uRelX = listVis ? (Left - UnderlayList.Left) : (setVis ? (Left - UnderlaySettings.Left) : 0);
            int uRelY = listVis ? (Top - UnderlayList.Top) : (setVis ? (Top - UnderlaySettings.Top) : 0);
            string uTag = listVis ? "L" : (setVis ? "S" : "N");
            int uVer = listVis ? UnderlayList.ContentVersion : (setVis ? UnderlaySettings.ContentVersion : 0);
            int uEnt = listVis ? (int)Math.Round(UnderlayList.EnterAnim * 20f) : 20;
            string bgSig = string.Concat(w.ToString(), "x", h.ToString(), "|", pillBg.ToArgb().ToString(), "|",
                Theme.Bg.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|",
                uTag, ":", uScroll.ToString(), "|", uVer.ToString(), "|", uEnt.ToString(), "|",
                uRelX.ToString(), ",", uRelY.ToString(), "|",
                listScrolling ? "1" : "0", "|", Dimensions.ScaleVersion.ToString());
            bool structuralBgMismatch = backdropCache == null ||
                backdropCache.Width != w || backdropCache.Height != h || backdropBg != pillBg;
            bool needBgRebuild = structuralBgMismatch || backdropDirty || !string.Equals(backdropSig, bgSig, StringComparison.Ordinal);
            if (needBgRebuild && listScrolling && !structuralBgMismatch && !backdropDirty)
            {
                int minMs = Anim.EcoMode ? 90 : 65;
                if (lastScrollBackdropTick != 0 && unchecked(Environment.TickCount - lastScrollBackdropTick) < minMs)
                    needBgRebuild = false;
            }
            if (needBgRebuild)
            {
                gpuPresenter.PauseTiming();
                try
                {
                    if (backdropCache == null || backdropCache.Width != w || backdropCache.Height != h)
                    {
                        if (backdropCache != null) backdropCache.Dispose();
                        backdropCache = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    }
                    using (Graphics cg = Graphics.FromImage(backdropCache))
                    {
                        cg.SmoothingMode = SmoothingMode.AntiAlias;
                        cg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        cg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                        DrawExpressiveBackdrop(cg, pillRf, rad, pillBg);
                    }
                    backdropBg = pillBg;
                    backdropDirty = false;
                    backdropSig = bgSig;
                    backdropGen++;
                    if (listScrolling) lastScrollBackdropTick = Environment.TickCount;
                }
                finally
                {
                    gpuPresenter.ResumeTiming();
                }
            }

            string fgSig = string.Concat(
                w.ToString(), "x", h.ToString(), "|",
                cur != null ? (cur.Src ?? "") : "", "|",
                cur != null ? (cur.Title ?? "") : "", "|",
                cur != null ? (cur.ArtistShown ?? "") : "", "|",
                playing ? "1" : "0", loadingNow ? "1" : "0",
                hotPrev ? "1" : "0", hotPlay ? "1" : "0", hotNext ? "1" : "0", "|",
                onPill.ToArgb().ToString(), "|", subCol.ToArgb().ToString(), "|",
                Theme.Accent.ToArgb().ToString(), "|", Theme.OnAccent.ToArgb().ToString(), "|",
                Theme.LightMode ? "1" : "0", "|",
                ArtLoader.DisableImages ? "1" : "0", "|",
                Dimensions.ScaleVersion.ToString());
            if (staticFgCache == null || staticFgCache.Width != w || staticFgCache.Height != h ||
                !string.Equals(staticFgSig, fgSig, StringComparison.Ordinal))
            {
                gpuPresenter.PauseTiming();
                try
                {
                    if (staticFgCache == null || staticFgCache.Width != w || staticFgCache.Height != h)
                    {
                        if (staticFgCache != null) staticFgCache.Dispose();
                        staticFgCache = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    }
                    using (Graphics fg = Graphics.FromImage(staticFgCache))
                    {
                        fg.Clear(Color.Transparent);
                        fg.SmoothingMode = SmoothingMode.AntiAlias;
                        fg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        fg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        DrawExpressiveTextAndControls(fg, cur, playing, onPill, subCol, artR, prevR, playR, nextR, hotPrev, hotPlay, hotNext, loadingNow);
                    }
                    staticFgSig = fgSig;
                    staticFgGen++;
                }
                finally
                {
                    gpuPresenter.ResumeTiming();
                }
            }

            float inflate = Math.Max(4f, Dimensions.DpF(4f));
            Rectangle artBox = Rectangle.Intersect(new Rectangle(0, 0, w, h), Rectangle.Ceiling(RectangleF.Inflate(artR, inflate, inflate)));
            string cSig = string.Concat(
                artBox.X.ToString(), ",", artBox.Y.ToString(), ",", artBox.Width.ToString(), "x", artBox.Height.ToString(), "|",
                cur != null ? (cur.Src ?? "") : "", "|",
                loadingNow ? (Environment.TickCount / 16).ToString() : "0", "|",
                ((int)Math.Round(angle * 10f)).ToString(), "|",
                ((int)Math.Round(barArtAmt * 100f)).ToString(), "|",
                art != null ? RuntimeHelpers.GetHashCode(art).ToString() : "0", "|",
                barBmp != null ? RuntimeHelpers.GetHashCode(barBmp).ToString() : "0");
            if (!ArtLoader.DisableImages && artBox.Width >= 2 && artBox.Height >= 2 &&
                (cookieScratch == null || cookieScratch.Width != artBox.Width || cookieScratch.Height != artBox.Height ||
                 !string.Equals(cookieSig, cSig, StringComparison.Ordinal)))
            {
                gpuPresenter.PauseTiming();
                try
                {
                    if (cookieScratch == null || cookieScratch.Width != artBox.Width || cookieScratch.Height != artBox.Height)
                    {
                        if (cookieScratch != null) cookieScratch.Dispose();
                        cookieScratch = new Bitmap(artBox.Width, artBox.Height, PixelFormat.Format32bppPArgb);
                    }
                    using (Graphics ag = Graphics.FromImage(cookieScratch))
                    {
                        ag.Clear(Color.Transparent);
                        ag.SmoothingMode = SmoothingMode.AntiAlias;
                        ag.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        ag.TranslateTransform(-artBox.X, -artBox.Y);
                        DrawExpressiveArtworkAndSpinner(ag, cur, barBmp, barArtAmt, artR, art, angle, loadingNow);
                    }
                    cookieSig = cSig;
                    cookieGen++;
                }
                finally
                {
                    gpuPresenter.ResumeTiming();
                }
            }

            RectangleF fullR = new RectangleF(0f, 0f, w, h);
            if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotBg, backdropCache, backdropSig, backdropGen, false))
                gpuPresenter.DrawTexture(Direct2DPresenter.SlotBg, fullR, 1f);
            if (gpuPresenter.SyncTexture(Direct2DPresenter.SlotPrevBg, staticFgCache, staticFgSig, staticFgGen, false))
                gpuPresenter.DrawTexture(Direct2DPresenter.SlotPrevBg, fullR, 1f);
            if (!ArtLoader.DisableImages && artBox.Width >= 2 && artBox.Height >= 2 && cookieScratch != null &&
                gpuPresenter.SyncTexture(Direct2DPresenter.SlotArt, cookieScratch, cookieSig, cookieGen, false))
                gpuPresenter.DrawTexture(Direct2DPresenter.SlotArt, artBox, 1f);

            return gpuPresenter.EndFrame();
        }
        catch
        {
            gpuPresenter.EndFrame();
            return false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (backdropCache != null) { backdropCache.Dispose(); backdropCache = null; }
            if (pillFgCache != null) { pillFgCache.Dispose(); pillFgCache = null; }
            if (staticFgCache != null) { staticFgCache.Dispose(); staticFgCache = null; }
            if (cookieScratch != null) { cookieScratch.Dispose(); cookieScratch = null; }
            if (gpuPresenter != null) { gpuPresenter.Dispose(); gpuPresenter = null; }
        }
        base.Dispose(disposing);
    }
}
