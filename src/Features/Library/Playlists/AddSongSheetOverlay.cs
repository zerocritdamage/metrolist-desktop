using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Threading;
using System.Windows.Forms;

class AddSongSheetOverlay : SheetOverlayBase
{
    public Action<string, Action<List<Track>, string>> OnSearchRequested;
    public Action<Track, bool> OnAddSong;

    readonly CueTextBox tbSearch;
    Rectangle sheetRect, searchPillRect, tbBounds, clearRect, searchBtnRect, listClipRect;
    Rectangle dupCardRect, dupSkipRect, dupAddRect;
    HashSet<string> existingSrcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    List<Track> results = new List<Track>();
    List<Rectangle> rowRects = new List<Rectangle>();
    Track duplicateTrack = null;
    bool searching = false;
    string errorText = "";
    int scrollY = 0;
    int scrollTarget = 0;
    int maxScrollY = 0;
    int hoverKind = 0; // 1=clear, 2=searchBtn, 3=row, 4=dupSkip, 5=dupAdd
    int hoverIdx = -1;
    int pressedRow = -1;
    readonly TouchScroller touchScroll = new TouchScroller();
    int searchGen = 0;

    public AddSongSheetOverlay()
    {
        tbSearch = new CueTextBox();
        tbSearch.BorderStyle = BorderStyle.None;
        tbSearch.Font = Theme.Body;
        tbSearch.Placeholder = "Search songs";
        tbSearch.PlaceholderColor = Theme.Muted;
        tbSearch.Visible = false;
        tbSearch.GotFocus += delegate { Invalidate(); };
        tbSearch.LostFocus += delegate { Invalidate(); };
        tbSearch.TextChanged += delegate
        {
            ComputeRects();
            Invalidate();
        };
        tbSearch.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; StartSearch(); }
            else if (e.KeyCode == Keys.Escape) { e.Handled = true; e.SuppressKeyPress = true; CloseOverlay(false); }
        };
        tbSearch.MouseEnter += delegate
        {
            if (hoverKind != 0 || hoverIdx != -1)
            {
                hoverKind = 0;
                hoverIdx = -1;
                Cursor = AppCursors.Default;
                Invalidate();
            }
        };
        Controls.Add(tbSearch);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoverKind != 0 || hoverIdx != -1)
        {
            hoverKind = 0;
            hoverIdx = -1;
            Invalidate();
        }
        Cursor = AppCursors.Default;
        base.OnMouseLeave(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            if (duplicateTrack != null)
            {
                duplicateTrack = null;
                if (!closing && !sheetDrag.Active && sheetAnim >= 0.99f)
                {
                    tbSearch.Visible = true;
                    try { tbSearch.Focus(); } catch { }
                }
                Invalidate();
                return;
            }
            CloseOverlay(false);
            return;
        }
        base.OnKeyDown(e);
    }

    public void ShowSheet(Control host, IEnumerable<string> existingPlaylistSrcs)
    {
        searchGen++;
        touchScroll.Cancel();
        pressedRow = -1;
        CaptureHostBackdrop(host);
        existingSrcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (existingPlaylistSrcs != null)
        {
            foreach (string s in existingPlaylistSrcs)
                if (!string.IsNullOrEmpty(s)) existingSrcs.Add(s);
        }
        results = new List<Track>();
        rowRects = new List<Rectangle>();
        duplicateTrack = null;
        searching = false;
        errorText = "";
        Anim.ResetScroll(this, "libovscroll", ref scrollY, ref scrollTarget);
        maxScrollY = 0;
        hoverKind = 0;
        hoverIdx = -1;
        tbSearch.Text = "";
        tbSearch.Visible = false;
        ComputeRects();
        ApplyThemeToInput();
        AnimateSheetOpen("addsheet", 0.02f, 230, delegate
        {
            if (IsDisposed || closing || sheetDrag.Active) return;
            ComputeRects();
            tbSearch.Visible = true;
            try { tbSearch.Focus(); } catch { }
            Invalidate();
        });
    }

    void RestoreAddSearchInput()
    {
        if (IsDisposed || closing || sheetDrag.Active) return;
        ComputeRects();
        if (duplicateTrack == null) tbSearch.Visible = true;
        Invalidate();
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    public void CloseOverlay(bool immediate)
    {
        searchGen++;
        searching = false;
        touchScroll.Cancel();
        pressedRow = -1;
        duplicateTrack = null;
        tbSearch.Visible = false;
        AnimateSheetClose("addsheet", 170, immediate, false, null);
    }

    protected override void Dispose(bool disposing)
    {
        searchGen++;
        if (disposing)
        {
            touchScroll.Cancel();
            Anim.Cancel(Anim.K(this, "addsheet"));
            Anim.Cancel(Anim.K(this, "libovscroll"));
        }
        base.Dispose(disposing);
    }

    void ApplyThemeToInput()
    {
        Color fill = Theme.SurfaceContainerHigh;
        if (tbSearch.BackColor != fill) tbSearch.BackColor = fill;
        if (tbSearch.ForeColor != Theme.Text) tbSearch.ForeColor = Theme.Text;
        tbSearch.PlaceholderColor = Theme.Muted;
    }

    void StartSearch()
    {
        string q = (tbSearch.Text ?? "").Trim();
        if (string.IsNullOrEmpty(q) || OnSearchRequested == null) return;
        int gen = ++searchGen;
        searching = true;
        errorText = "";
        duplicateTrack = null;
        Anim.ResetScroll(this, "libovscroll", ref scrollY, ref scrollTarget);
        ComputeRects();
        Invalidate();

        OnSearchRequested(q, delegate(List<Track> found, string err)
        {
            if (IsDisposed || !Visible || closing || gen != searchGen) return;
            searching = false;
            results = new List<Track>();
            if (found != null)
            {
                foreach (Track tr in found)
                    if (tr != null) results.Add(tr);
            }
            errorText = err ?? "";
            if (string.IsNullOrEmpty(errorText) && results.Count == 0)
                errorText = "No songs found.";
            Anim.ResetScroll(this, "libovscroll", ref scrollY, ref scrollTarget);
            ComputeRects();
            Invalidate();
        });
    }

    void ComputeRects()
    {
        int sw = Math.Min(Width, Dimensions.Dp(480));
        int sx = (Width - sw) / 2;
        int pad = Dimensions.Dp(20);
        int cw = Math.Max(120, sw - pad * 2);

        int sh;
        if (!searching && results.Count == 0 && string.IsNullOrEmpty(errorText))
        {
            sh = Dimensions.Dp(148);
        }
        else
        {
            int desired = Dimensions.Dp(156) + (results.Count > 0 ? results.Count * Dimensions.Dp(64) + Dimensions.Dp(20) : Dimensions.Dp(68));
            sh = Math.Min(Math.Max(Dimensions.Dp(220), Height - Dimensions.Dp(72)), desired);
        }
        int sy = Math.Max(Dimensions.Dp(48), Height - sh);
        sheetRect = new Rectangle(sx, sy, sw, Math.Max(120, Height - sy));

        int sBtnW = Math.Max(Dimensions.Dp(78), (int)Math.Ceiling(Txt.Measure("Search", Theme.BodyBold)) + Dimensions.Dp(28));
        int barH = Dimensions.Dp(46);
        int barY = sy + Dimensions.Dp(66);
        searchBtnRect = new Rectangle(sx + sw - pad - sBtnW, barY, sBtnW, barH);
        int pillW = Math.Max(100, cw - sBtnW - Dimensions.Dp(8));
        searchPillRect = new Rectangle(sx + pad, barY, pillW, barH);

        bool hasText = tbSearch.Text != null && tbSearch.Text.Length > 0;
        int clrSz = Dimensions.Dp(26);
        clearRect = hasText
            ? new Rectangle(searchPillRect.Right - clrSz - Dimensions.Dp(10), searchPillRect.Y + (barH - clrSz) / 2, clrSz, clrSz)
            : Rectangle.Empty;

        int inX = searchPillRect.X + Dimensions.Dp(42);
        int rightLim = hasText ? clearRect.Left - Dimensions.Dp(4) : searchPillRect.Right - Dimensions.Dp(14);
        int inW = Math.Max(40, rightLim - inX);
        int inH = Math.Max(14, tbSearch.PreferredHeight);
        int inY = searchPillRect.Y + (barH - inH) / 2;
        tbBounds = new Rectangle(inX, inY, inW, inH);
        tbSearch.SetBounds(inX, inY, inW, inH);

        int listTop = searchPillRect.Bottom + Dimensions.Dp(14);
        int listH = Math.Max(0, sheetRect.Bottom - Dimensions.Dp(12) - listTop);
        listClipRect = new Rectangle(sx + pad, listTop, cw, listH);

        int rowH = Dimensions.Dp(58);
        int pitch = Dimensions.Dp(64);
        int totalH = results.Count > 0 ? (results.Count * pitch - Dimensions.Dp(6)) : 0;
        maxScrollY = Math.Max(0, totalH - listH);
        Anim.ClampScroll(this, "libovscroll", ref scrollY, ref scrollTarget, maxScrollY);

        if (rowRects == null) rowRects = new List<Rectangle>();
        rowRects.Clear();
        for (int i = 0; i < results.Count; i++)
            rowRects.Add(new Rectangle(listClipRect.X, listClipRect.Y + i * pitch - scrollY, cw, rowH));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Visible) ComputeRects();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!Visible || closing || duplicateTrack != null || results.Count == 0 || maxScrollY <= 0) return;
        Anim.SmoothScroll(this, "libovscroll", scrollY, ref scrollTarget, -e.Delta * 0.85f, maxScrollY, 190,
            delegate(int v) { scrollY = v; ComputeRects(); Invalidate(); });
    }

    void ClearPressedRow() { pressedRow = -1; }
    void OnAddDragStart() { pressedRow = -1; tbSearch.Visible = false; }
    void OnAddScrolled() { ComputeRects(); Invalidate(); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (MoveSheetDrag(e, OnAddDragStart, null))
        {
            base.OnMouseMove(e);
            return;
        }
        if (closing) return;
        if (duplicateTrack == null && MoveSheetScroll(touchScroll, "libovscroll", e, ref scrollY, ref scrollTarget, maxScrollY,
            "addsheet", sheetRect.Height, ClearPressedRow, OnAddScrolled, RestoreAddSearchInput))
        {
            if (sheetDrag.Active) tbSearch.Visible = false;
            base.OnMouseMove(e);
            return;
        }

        int nKind = 0;
        int nIdx = -1;
        bool hand = false;
        bool grab = false;

        if (duplicateTrack != null)
        {
            if (dupSkipRect.Contains(e.Location)) { nKind = 4; hand = true; }
            else if (dupAddRect.Contains(e.Location)) { nKind = 5; hand = true; }
        }
        else
        {
            if (!clearRect.IsEmpty && clearRect.Contains(e.Location)) { nKind = 1; hand = true; }
            else if (searchBtnRect.Contains(e.Location)) { nKind = 2; hand = true; }
            else if (listClipRect.Contains(e.Location))
            {
                for (int i = 0; i < rowRects.Count; i++)
                {
                    if (rowRects[i].Contains(e.Location)) { nKind = 3; nIdx = i; hand = true; break; }
                }
            }
            if (!hand && searchPillRect.Contains(e.Location))
                hand = true;
            else if (!hand && sheetRect.Contains(e.Location) && e.Y < searchPillRect.Top)
                grab = true;
        }

        Cursor nextCur = hand ? AppCursors.Hand : (grab ? AppCursors.Grab : AppCursors.Default);
        if (Cursor != nextCur) Cursor = nextCur;
        if (nKind != hoverKind || nIdx != hoverIdx)
        {
            hoverKind = nKind;
            hoverIdx = nIdx;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || closing) return;
        if (duplicateTrack != null)
        {
            if (dupSkipRect.Contains(e.Location))
            {
                duplicateTrack = null;
                if (!closing && !sheetDrag.Active && sheetAnim >= 0.99f)
                {
                    tbSearch.Visible = true;
                    try { tbSearch.Focus(); } catch { }
                }
                Invalidate();
                return;
            }
            if (dupAddRect.Contains(e.Location))
            {
                Track cap = duplicateTrack;
                duplicateTrack = null;
                Action<Track, bool> cb = OnAddSong;
                CloseOverlay(false);
                if (cb != null) cb(cap, true);
                return;
            }
            if (!dupCardRect.Contains(e.Location))
            {
                duplicateTrack = null;
                if (!closing && !sheetDrag.Active && sheetAnim >= 0.99f)
                {
                    tbSearch.Visible = true;
                    try { tbSearch.Focus(); } catch { }
                }
                Invalidate();
            }
            return;
        }

        if (!sheetRect.Contains(e.Location))
        {
            CloseOverlay(false);
            return;
        }
        if (e.Y < searchPillRect.Top)
        {
            tbSearch.Visible = false;
            BeginSheetDrag("addsheet", e.Y, sheetRect.Height, RestoreAddSearchInput);
            return;
        }
        if (!clearRect.IsEmpty && clearRect.Contains(e.Location))
        {
            tbSearch.Text = "";
            tbSearch.Focus();
            ComputeRects();
            Invalidate();
            return;
        }
        if (searchBtnRect.Contains(e.Location))
        {
            StartSearch();
            return;
        }
        if (searchPillRect.Contains(e.Location))
        {
            tbSearch.Focus();
            return;
        }
        pressedRow = -1;
        if (listClipRect.Contains(e.Location))
        {
            for (int i = 0; i < rowRects.Count && i < results.Count; i++)
                if (rowRects[i].Contains(e.Location)) { pressedRow = i; break; }
            BeginSheetBodyGesture(touchScroll, "libovscroll", e.Location, scrollY, maxScrollY, "addsheet", sheetRect.Height, RestoreAddSearchInput);
            return;
        }
        BeginPendingSheetDrag("addsheet", e.Y, sheetRect.Height, RestoreAddSearchInput);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (EndSheetDrag())
        {
            pressedRow = -1;
            base.OnMouseUp(e);
            return;
        }
        if (touchScroll.End(this, "libovscroll", ref scrollY, ref scrollTarget, maxScrollY, delegate(int v) { scrollY = v; ComputeRects(); Invalidate(); }))
        {
            pressedRow = -1;
            base.OnMouseUp(e);
            return;
        }
        int pr = pressedRow;
        pressedRow = -1;
        if (e.Button == MouseButtons.Left && duplicateTrack == null && pr >= 0 && pr < rowRects.Count && pr < results.Count &&
            listClipRect.Contains(e.Location) && rowRects[pr].Contains(e.Location))
        {
            Track picked = results[pr];
            if (picked != null && !string.IsNullOrEmpty(picked.Src) && existingSrcs.Contains(picked.Src))
            {
                duplicateTrack = picked;
                tbSearch.Visible = false;
                Invalidate();
            }
            else
            {
                Action<Track, bool> cb = OnAddSong;
                CloseOverlay(false);
                if (cb != null && picked != null) cb(picked, false);
            }
        }
        base.OnMouseUp(e);
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        if (duplicateTrack != null)
        {
            dimAlpha = 0;
            settledBounds = Rectangle.Empty;
            drawBounds = Rectangle.Empty;
            sheetOpacity = 1f;
            contentSig = "";
            return false;
        }
        ComputeRects();
        ApplyThemeToInput();
        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        int slideY = (int)Math.Round((1f - t) * sheetRect.Height);
        dimAlpha = M3BottomSheets.ScrimAlpha(t);
        settledBounds = new Rectangle(sheetRect.X, sheetRect.Y, sheetRect.Width, sheetRect.Height + 1);
        drawBounds = new Rectangle(sheetRect.X, sheetRect.Y + slideY, sheetRect.Width, sheetRect.Height + 1);
        sheetOpacity = 1f;
        contentSig = string.Concat(
            Width.ToString(), "x", Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.LightMode ? "1" : "0", "|", Theme.Accent.ToArgb().ToString(), "|", Theme.SurfaceContainerLow.ToArgb().ToString(), "|",
            searching ? "1" : "0", "|", errorText ?? "", "|", results.Count.ToString(), "|",
            scrollY.ToString(), "|", hoverKind.ToString(), "|", hoverIdx.ToString(), "|", tbSearch.Text ?? "");
        return settledBounds.Width > 1 && settledBounds.Height > 1;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintSheetBody(g);
    }

    void PaintSheetBody(Graphics g)
    {
        RectangleF srf = new RectangleF(sheetRect.X, sheetRect.Y, sheetRect.Width, sheetRect.Height + 1f);
        M3BottomSheets.DrawSheet(g, srf, true, true);

        int pad = Dimensions.Dp(20);
        Txt.Draw(g, "Add a song", Theme.PxFont("Segoe UI Semibold", 17f), Theme.Text,
            new RectangleF(sheetRect.X + pad, sheetRect.Y + Dimensions.Dp(24), Math.Max(100, sheetRect.Width - pad * 2), Dimensions.Dp(32)), 0);

        RectangleF pillRf = new RectangleF(searchPillRect.X, searchPillRect.Y, searchPillRect.Width, searchPillRect.Height);
        using (SolidBrush pb = new SolidBrush(Theme.SurfaceContainerHigh))
            Gfx.FillRoundF(g, pillRf, searchPillRect.Height * 0.5f, pb);
        float sIco = Dimensions.DpF(18f);
        Ico.Draw(g, IK.Search, new RectangleF(searchPillRect.X + Dimensions.Dp(14), searchPillRect.Y + (searchPillRect.Height - sIco) * 0.5f, sIco, sIco), Theme.Muted);

        if (!clearRect.IsEmpty)
        {
            if (hoverKind == 1)
            {
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(26, Theme.Text)))
                    Gfx.FillRoundF(g, new RectangleF(clearRect.X, clearRect.Y, clearRect.Width, clearRect.Height), clearRect.Height * 0.5f, cb);
            }
            float cIco = Dimensions.DpF(14f);
            Ico.Draw(g, IK.Close, new RectangleF(clearRect.X + (clearRect.Width - cIco) * 0.5f, clearRect.Y + (clearRect.Height - cIco) * 0.5f, cIco, cIco), Theme.Muted);
        }

        Color sBtnCol = hoverKind == 2 ? Theme.Hover(Theme.Accent, Theme.OnAccent, 0.14f) : Theme.Accent;
        using (SolidBrush sb = new SolidBrush(sBtnCol))
            Gfx.FillRoundF(g, new RectangleF(searchBtnRect.X, searchBtnRect.Y, searchBtnRect.Width, searchBtnRect.Height), searchBtnRect.Height * 0.5f, sb);
        Txt.Draw(g, "Search", Theme.BodyBold, Theme.OnAccent, searchBtnRect, 1);

        if (searching)
        {
            Txt.Draw(g, "Searching songs...", Theme.Body, Theme.Muted,
                new RectangleF(listClipRect.X, listClipRect.Y + Dimensions.Dp(12), listClipRect.Width, Dimensions.Dp(32)), 1);
        }
        else if (!string.IsNullOrEmpty(errorText))
        {
            Txt.Draw(g, errorText, Theme.Body, Theme.Error,
                new RectangleF(listClipRect.X, listClipRect.Y + Dimensions.Dp(12), listClipRect.Width, Dimensions.Dp(32)), 1);
        }
        else if (results.Count > 0 && listClipRect.Height > 0)
        {
            GraphicsState clipList = g.Save();
            g.SetClip(listClipRect);
            int artSz = Dimensions.Dp(42);
            float addIco = Dimensions.DpF(20f);
            for (int i = 0; i < results.Count && i < rowRects.Count; i++)
            {
                Rectangle rr = rowRects[i];
                if (rr.Bottom < listClipRect.Top || rr.Top > listClipRect.Bottom) continue;
                Track tr = results[i];
                bool hot = hoverKind == 3 && hoverIdx == i;
                Color rowBg = hot ? Theme.SurfaceContainerHigh : Theme.SurfaceContainer;
                using (SolidBrush rb = new SolidBrush(rowBg))
                    Gfx.FillRoundF(g, new RectangleF(rr.X, rr.Y, rr.Width, rr.Height), Dimensions.DpF(16f), rb);

                Rectangle artR = new Rectangle(rr.X + Dimensions.Dp(10), rr.Y + (rr.Height - artSz) / 2, artSz, artSz);
                Bitmap thumb = !string.IsNullOrEmpty(tr.Src) ? ArtLoader.GetThumb(tr.Src) : null;
                if (thumb != null)
                {
                    Gfx.DrawRoundImage(g, thumb, artR, Dimensions.Dp(8));
                }
                else
                {
                    using (SolidBrush ab = new SolidBrush(Theme.SurfaceContainerHighest))
                        Gfx.FillRoundF(g, artR, Dimensions.DpF(8f), ab);
                    float nIco = Dimensions.DpF(18f);
                    Ico.Draw(g, IK.Note, new RectangleF(artR.X + (artSz - nIco) * 0.5f, artR.Y + (artSz - nIco) * 0.5f, nIco, nIco), Theme.Muted);
                }

                Rectangle addR = new Rectangle(rr.Right - Dimensions.Dp(38), rr.Y + (rr.Height - Dimensions.Dp(32)) / 2, Dimensions.Dp(32), Dimensions.Dp(32));
                Ico.Draw(g, IK.Add, new RectangleF(addR.X + (addR.Width - addIco) * 0.5f, addR.Y + (addR.Height - addIco) * 0.5f, addIco, addIco), Theme.Text);

                int tx = artR.Right + Dimensions.Dp(12);
                int tw = Math.Max(40, addR.Left - tx - Dimensions.Dp(6));
                Txt.Draw(g, tr.Title ?? "", Theme.BodyBold, Theme.Text,
                    new RectangleF(tx, rr.Y + Dimensions.Dp(10), tw, Dimensions.Dp(20)), 0);
                string sub = tr.ArtistShown ?? "";
                if (tr.Dur > 0) sub = (string.IsNullOrEmpty(sub) ? "" : (sub + " \u2022 ")) + Util.Fmt(tr.Dur);
                Txt.Draw(g, sub, Theme.Small, Theme.Muted,
                    new RectangleF(tx, rr.Y + Dimensions.Dp(31), tw, Dimensions.Dp(16)), 0);
            }
            g.Restore(clipList);
        }

        if (!tbSearch.Visible && duplicateTrack == null)
        {
            string disp = string.IsNullOrEmpty(tbSearch.Text) ? "Search songs" : tbSearch.Text;
            Color dispCol = string.IsNullOrEmpty(tbSearch.Text) ? Theme.Muted : Theme.Text;
            Txt.Draw(g, disp, Theme.Body, dispCol,
                new RectangleF(tbBounds.X, tbBounds.Y, Math.Max(1, tbBounds.Width), tbBounds.Height), 0);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        float t = Math.Max(0f, Math.Min(1f, sheetAnim));
        PaintBackdrop(g, M3BottomSheets.ScrimAlpha(t));

        ComputeRects();
        ApplyThemeToInput();

        int slideY = (int)Math.Round((1f - t) * sheetRect.Height);
        GraphicsState gs = g.Save();
        g.TranslateTransform(0f, slideY);
        PaintSheetBody(g);
        g.Restore(gs);

        if (duplicateTrack != null)
        {
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(145, 0, 0, 0)))
                g.FillRectangle(dim, ClientRectangle);

            int cw = Math.Max(Dimensions.Dp(260), Math.Min(Math.Max(260, Width - Dimensions.Dp(40)), Dimensions.Dp(320)));
            int ch = Dimensions.Dp(176);
            int cx = (Width - cw) / 2;
            int cy = (Height - ch) / 2;
            dupCardRect = new Rectangle(cx, cy, cw, ch);

            using (SolidBrush cb = new SolidBrush(Theme.SurfaceContainerHigh))
                Gfx.FillRoundF(g, new RectangleF(dupCardRect.X, dupCardRect.Y, dupCardRect.Width, dupCardRect.Height), Dimensions.DpF(24f), cb);

            int dpad = Dimensions.Dp(24);
            Txt.Draw(g, "Duplicate song", Theme.PxFont("Segoe UI Semibold", 17f), Theme.Text,
                new RectangleF(cx + dpad, cy + Dimensions.Dp(20), cw - dpad * 2, Dimensions.Dp(30)), 0);

            string dmsg = "\"" + (duplicateTrack.Title ?? "This song") + "\" is already in this playlist.";
            using (SolidBrush mb = new SolidBrush(Theme.Muted))
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisWord;
                g.DrawString(dmsg, Theme.Body, mb,
                    new RectangleF(cx + dpad, cy + Dimensions.Dp(58), cw - dpad * 2, Dimensions.Dp(56)), sf);
            }

            int btnH = Dimensions.Dp(36);
            int btnY = dupCardRect.Bottom - Dimensions.Dp(16) - btnH;
            int addW = (int)Math.Ceiling(Txt.Measure("Add anyway", Theme.BodyBold)) + Dimensions.Dp(24);
            int skipW = (int)Math.Ceiling(Txt.Measure("Skip", Theme.BodyBold)) + Dimensions.Dp(24);
            dupAddRect = new Rectangle(dupCardRect.Right - dpad - addW + Dimensions.Dp(8), btnY, addW, btnH);
            dupSkipRect = new Rectangle(dupAddRect.Left - skipW - Dimensions.Dp(6), btnY, skipW, btnH);

            if (hoverKind == 4)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, Theme.Text)))
                    Gfx.FillRoundF(g, new RectangleF(dupSkipRect.X, dupSkipRect.Y, dupSkipRect.Width, dupSkipRect.Height), btnH * 0.5f, hb);
            }
            Txt.Draw(g, "Skip", Theme.BodyBold, Theme.Text, dupSkipRect, 1);

            if (hoverKind == 5)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(24, Theme.Accent)))
                    Gfx.FillRoundF(g, new RectangleF(dupAddRect.X, dupAddRect.Y, dupAddRect.Width, dupAddRect.Height), btnH * 0.5f, hb);
            }
            Txt.Draw(g, "Add anyway", Theme.BodyBold, Theme.Accent, dupAddRect, 1);
        }
        else
        {
            dupCardRect = Rectangle.Empty;
            dupSkipRect = Rectangle.Empty;
            dupAddRect = Rectangle.Empty;
        }
    }
}
