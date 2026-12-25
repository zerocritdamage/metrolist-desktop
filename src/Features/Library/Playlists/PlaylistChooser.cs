using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// 1:1 port of ui/components/PlaylistChooser.kt & PlaylistPickerOrderControls.kt
class PlaylistChooserSheet : SheetOverlayBase
{
    public Func<List<Playlist>> GetPlaylists = null;
    public Func<string, Track> ResolveTrack = null;
    public Action<List<Track>, List<Playlist>> OnAddTracksToPlaylists = null;
    public Action<List<Track>, string> OnCreatePlaylistWithTracks = null;
    public Action OnClosed = null;

    List<Track> pendingTracks = new List<Track>();
    List<Playlist> allPlaylists = new List<Playlist>();
    List<Playlist> sortedPlaylists = new List<Playlist>();
    HashSet<int> selectedIndices = new HashSet<int>();

    int sortMode = 0; // 0 = Library order, 1 = Name, 2 = Song count
    bool sortAsc = true;
    static readonly string[] SortLabels = { "Library order", "Name", "Songs" };

    int scrollY, scrollTarget, maxScrollY;
    int hoverKind; // 0=none, 1=close, 2=sortMode, 3=sortDir, 4=create, 5=row, 6=addBtn
    int hoverIdx = -1;
    readonly TouchScroller touchScroll = new TouchScroller();

    Rectangle sheetRect, sortBtnRect, sortDirRect, createCardRect, addBtnRect, listClipRect;
    List<Rectangle> rowRects = new List<Rectangle>();

    public PlaylistChooserSheet()
    {
    }

    public void ShowChooser(Control host, List<Track> tracks)
    {
        pendingTracks = tracks != null ? new List<Track>(tracks) : new List<Track>();
        selectedIndices.Clear();
        closing = false;
        touchScroll.Cancel();
        Anim.ResetScroll(this, "plscroll", ref scrollY, ref scrollTarget);
        hoverKind = 0;
        hoverIdx = -1;
        RebuildPlaylists();
        CaptureHostBackdrop(host);
        AnimateSheetOpen("plchooser", 0.02f, 230, null);
    }

    void RebuildPlaylists()
    {
        allPlaylists = GetPlaylists != null ? GetPlaylists() : new List<Playlist>();
        sortedPlaylists = new List<Playlist>();
        for (int i = 1; i < allPlaylists.Count; i++)
            sortedPlaylists.Add(allPlaylists[i]);

        if (sortMode == 1)
        {
            sortedPlaylists.Sort(delegate(Playlist a, Playlist b)
            {
                int cmp = string.Compare(a.Name ?? "", b.Name ?? "", StringComparison.CurrentCultureIgnoreCase);
                return sortAsc ? cmp : -cmp;
            });
        }
        else if (sortMode == 2)
        {
            sortedPlaylists.Sort(delegate(Playlist a, Playlist b)
            {
                int ca = a.Paths != null ? a.Paths.Count : 0;
                int cb = b.Paths != null ? b.Paths.Count : 0;
                int cmp = ca.CompareTo(cb);
                return sortAsc ? cmp : -cmp;
            });
        }
        else if (!sortAsc)
        {
            sortedPlaylists.Reverse();
        }
    }

    bool IsAlreadyInPlaylist(Playlist pl)
    {
        if (pl == null || pl.Paths == null || pendingTracks.Count == 0) return false;
        for (int i = 0; i < pendingTracks.Count; i++)
        {
            Track t = pendingTracks[i];
            if (t == null) continue;
            if (pl.Paths.Contains(t.Src)) return true;
        }
        return false;
    }

    public override void CloseOverlay()
    {
        touchScroll.Cancel();
        AnimateSheetClose("plchooser", 170, true, OnClosed);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            touchScroll.Cancel();
            Anim.Cancel(Anim.K(this, "plchooser"));
            Anim.Cancel(Anim.K(this, "plscroll"));
        }
        base.Dispose(disposing);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (maxScrollY > 0)
        {
            Anim.SmoothScroll(this, "plscroll", scrollY, ref scrollTarget, -e.Delta * 0.85f, maxScrollY, 180,
                delegate(int v) { scrollY = v; Invalidate(); });
        }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (MoveSheetDrag(e, null, null)) return;
        if (MoveSheetScroll(touchScroll, "plscroll", e, ref scrollY, ref scrollTarget, maxScrollY,
            "plchooser", sheetRect.Height, null, Invalidate, null))
            return;
        int hk = 0, hi = -1;
        if (sortBtnRect.Contains(e.Location)) hk = 2;
        else if (sortDirRect.Contains(e.Location)) hk = 3;
        else if (addBtnRect.Contains(e.Location)) hk = 6;
        else if (listClipRect.Contains(e.Location))
        {
            if (createCardRect.Contains(e.Location)) hk = 4;
            else
            {
                for (int i = 0; i < rowRects.Count; i++)
                    if (rowRects[i].Contains(e.Location)) { hk = 5; hi = i; break; }
            }
        }
        bool overHeader = sheetRect.Contains(e.Location) && e.Y < sortBtnRect.Top;
        Cursor nextCur = (hk != 0 || !sheetRect.Contains(e.Location)) ? AppCursors.Hand
            : (overHeader ? AppCursors.Grab : AppCursors.Default);
        if (Cursor != nextCur) Cursor = nextCur;
        if (hk != hoverKind || hi != hoverIdx)
        {
            hoverKind = hk; hoverIdx = hi;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left)
        {
            if (!sheetRect.Contains(e.Location)) CloseOverlay();
            return;
        }
        if (!sheetRect.Contains(e.Location)) { CloseOverlay(); return; }
        if (e.Y < sortBtnRect.Top)
        {
            BeginSheetDrag("plchooser", e.Y, sheetRect.Height, null);
            return;
        }
        if (sortBtnRect.Contains(e.Location))
        {
            sortMode = (sortMode + 1) % SortLabels.Length;
            selectedIndices.Clear();
            RebuildPlaylists();
            Invalidate();
            return;
        }
        if (sortDirRect.Contains(e.Location))
        {
            sortAsc = !sortAsc;
            selectedIndices.Clear();
            RebuildPlaylists();
            Invalidate();
            return;
        }
        if (addBtnRect.Contains(e.Location) && selectedIndices.Count > 0)
        {
            List<Playlist> chosen = new List<Playlist>();
            foreach (int idx in selectedIndices)
                if (idx >= 0 && idx < sortedPlaylists.Count) chosen.Add(sortedPlaylists[idx]);
            List<Track> copy = new List<Track>(pendingTracks);
            CloseOverlay();
            if (chosen.Count > 0 && OnAddTracksToPlaylists != null)
                OnAddTracksToPlaylists(copy, chosen);
            return;
        }
        if (listClipRect.Contains(e.Location))
        {
            BeginSheetBodyGesture(touchScroll, "plscroll", e.Location, scrollY, maxScrollY, "plchooser", sheetRect.Height, null);
            return;
        }
        BeginPendingSheetDrag("plchooser", e.Y, sheetRect.Height, null);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (EndSheetDrag()) return;
        if (touchScroll.End(this, "plscroll", ref scrollY, ref scrollTarget, maxScrollY, delegate(int v) { scrollY = v; Invalidate(); }))
            return;
        if (e.Button == MouseButtons.Left && listClipRect.Contains(e.Location))
        {
            if (createCardRect.Contains(e.Location))
            {
                Form hostForm = FindForm();
                string name = Dialogs.Prompt(hostForm, "Create playlist", "Playlist name", "");
                if (!string.IsNullOrEmpty(name))
                {
                    List<Track> copy = new List<Track>(pendingTracks);
                    CloseOverlay();
                    if (OnCreatePlaylistWithTracks != null) OnCreatePlaylistWithTracks(copy, name);
                }
                return;
            }
            for (int i = 0; i < rowRects.Count; i++)
            {
                if (rowRects[i].Contains(e.Location))
                {
                    if (selectedIndices.Contains(i)) selectedIndices.Remove(i);
                    else selectedIndices.Add(i);
                    Invalidate();
                    return;
                }
            }
        }
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    Rectangle ComputeSheetBounds(float anim)
    {
        int sw = Width < Dimensions.Dp(560) ? Width : Math.Min(Dimensions.Dp(520), Width - Dimensions.Dp(32));
        int maxSheetH = Math.Max(Dimensions.Dp(300), (int)(Height * Dimensions.SheetMaxHeightFraction));
        int rowH = Dimensions.Dp(58);
        int createH = Dimensions.Dp(52);
        int createGap = Dimensions.Dp(10);
        int desiredH = Dimensions.Dp(196) + createH + createGap + sortedPlaylists.Count * (rowH + 2);
        int sh = Math.Min(maxSheetH, Math.Max(Dimensions.Dp(320), desiredH));
        int sx = (Width - sw) / 2;
        int sy = Height - sh + (int)Math.Round((1f - anim) * sh);
        return new Rectangle(sx, sy, sw, sh);
    }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        dimAlpha = M3BottomSheets.ScrimAlpha(sheetAnim);
        settledBounds = ComputeSheetBounds(1f);
        drawBounds = ComputeSheetBounds(sheetAnim);
        sheetOpacity = 1f;
        int thumbSig = 0;
        for (int i = 0; i < sortedPlaylists.Count; i++)
        {
            Playlist pl = sortedPlaylists[i];
            if (pl != null && pl.Paths != null && pl.Paths.Count > 0)
            {
                Bitmap b = ArtLoader.GetThumb(pl.Paths[0]);
                if (b != null) thumbSig = unchecked(thumbSig * 31 + b.GetHashCode());
            }
        }
        int selSig = 0;
        foreach (int idx in selectedIndices) selSig = unchecked(selSig * 31 + idx + 1);
        contentSig = string.Concat(
            settledBounds.Width.ToString(), "x", settledBounds.Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.SheetBg().ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            sortMode.ToString(), sortAsc ? "1" : "0", "|",
            pendingTracks.Count.ToString(), "|", sortedPlaylists.Count.ToString(), "|",
            scrollY.ToString(), "|", hoverKind.ToString(), ",", hoverIdx.ToString(), "|",
            selSig.ToString(), "|", thumbSig.ToString());
        return true;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintSheetBody(g, settledBounds);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        PaintBackdrop(g, M3BottomSheets.ScrimAlpha(sheetAnim));
        PaintSheetBody(g, ComputeSheetBounds(sheetAnim));
    }

    void PaintSheetBody(Graphics g, Rectangle bounds)
    {
        sheetRect = bounds;
        int sx = bounds.X, sy = bounds.Y, sw = bounds.Width, sh = bounds.Height;
        int rowH = Dimensions.Dp(58);
        int createH = Dimensions.Dp(52);
        int createGap = Dimensions.Dp(10);

        M3BottomSheets.DrawSheet(g, sheetRect, true, true);

        int pad = Dimensions.Dp(16);
        int innerW = Math.Max(140, sw - pad * 2);

        // Header (omits Close [X] button when displayed as bottom sheet)
        int hdrY = sy + Dimensions.Dp(20);
        int hdrH = Dimensions.Dp(34);
        string hdrTitle = pendingTracks.Count > 1 ? string.Format("Add {0} songs to playlist", pendingTracks.Count) : "Add to playlist";
        Txt.Draw(g, hdrTitle, Theme.TitleLarge, Theme.Text, new RectangleF(sx + pad, hdrY, innerW, hdrH), 0);

        // SplitButton Sort Row
        int sortY = hdrY + hdrH + Dimensions.Dp(10);
        int sortH = Dimensions.Dp(32);
        int sortBtnW = (int)Math.Max(Dimensions.Dp(108), Txt.Measure(SortLabels[sortMode], Theme.SmallBold) + Dimensions.Dp(44));
        int sortDirW = Dimensions.Dp(36);
        sortBtnRect = new Rectangle(sx + pad, sortY, sortBtnW, sortH);
        sortDirRect = new Rectangle(sortBtnRect.Right + 2, sortY, sortDirW, sortH);
        float sortOutR = sortH * 0.5f;
        float sortInR = Dimensions.DpF(4f);
        using (GraphicsPath lp = Gfx.AsymRoundF(sortBtnRect, sortOutR, sortInR))
        using (SolidBrush lb = new SolidBrush(hoverKind == 2 ? Theme.SurfaceContainerHighest : Theme.SecondaryContainer))
            g.FillPath(lb, lp);
        float sortIco = Dimensions.DpF(17f);
        Ico.Draw(g, IK.Sort, new RectangleF(sortBtnRect.X + Dimensions.DpF(11f), sortBtnRect.Y + (sortH - sortIco) * 0.5f, sortIco, sortIco), Theme.OnSecondaryContainer);
        Txt.Draw(g, SortLabels[sortMode], Theme.SmallBold, Theme.OnSecondaryContainer,
            new RectangleF(sortBtnRect.X + Dimensions.Dp(32), sortBtnRect.Y, sortBtnRect.Width - Dimensions.Dp(40), sortBtnRect.Height), 0);

        using (GraphicsPath rp = Gfx.AsymRoundF(sortDirRect, sortInR, sortOutR))
        using (SolidBrush rb = new SolidBrush(hoverKind == 3 ? Theme.SurfaceContainerHighest : Theme.SecondaryContainer))
            g.FillPath(rb, rp);
        Ico.Draw(g, sortAsc ? IK.ArrowUp : IK.ArrowDown, new RectangleF(sortDirRect.X + (sortDirW - sortIco) * 0.5f, sortDirRect.Y + (sortH - sortIco) * 0.5f, sortIco, sortIco), Theme.OnSecondaryContainer);

        // Footer Add button
        int addH = Dimensions.Dp(42);
        addBtnRect = new Rectangle(sx + pad, sy + sh - addH - Dimensions.Dp(14), innerW, addH);
        bool canAdd = selectedIndices.Count > 0;
        string addTxt = selectedIndices.Count > 0 ? string.Format("Add ({0})", selectedIndices.Count) : "Select playlists";
        M3Buttons.DrawButton(g, addBtnRect, addTxt, Theme.TitleSmall, null, false, M3ButtonStyle.Filled, hoverKind == 6 ? 1f : 0f, 0f, canAdd);

        // Scrollable list (Create playlist card + playlist rows)
        int listTop = sortBtnRect.Bottom + Dimensions.Dp(10);
        int listBot = addBtnRect.Top - Dimensions.Dp(10);
        listClipRect = new Rectangle(sx + pad, listTop, innerW, Math.Max(40, listBot - listTop));

        int totalH = createH + createGap + sortedPlaylists.Count * (rowH + 2);
        maxScrollY = Math.Max(0, totalH - listClipRect.Height);
        Anim.ClampScroll(this, "plscroll", ref scrollY, ref scrollTarget, maxScrollY);

        rowRects.Clear();
        createCardRect = Rectangle.Empty;
        GraphicsState st = g.Save();
        g.SetClip(listClipRect, CombineMode.Intersect);
        int ry = listTop - scrollY;

        createCardRect = new Rectangle(sx + pad, ry, innerW, createH);
        if (createCardRect.Bottom >= listClipRect.Top && createCardRect.Top <= listClipRect.Bottom)
        {
            using (SolidBrush crb = new SolidBrush(hoverKind == 4 ? Theme.Hover(Theme.PrimaryContainer, Theme.OnPrimaryContainer, 0.14f) : Theme.PrimaryContainer))
                Gfx.FillRoundF(g, createCardRect, Dimensions.DpF(20f), crb);
            float crIco = Dimensions.DpF(22f);
            Ico.Draw(g, IK.PlaylistAdd, new RectangleF(createCardRect.X + Dimensions.Dp(16), createCardRect.Y + (createH - crIco) * 0.5f, crIco, crIco), Theme.OnPrimaryContainer);
            Txt.Draw(g, "Create playlist", Theme.TitleSmall, Theme.OnPrimaryContainer,
                new RectangleF(createCardRect.X + Dimensions.Dp(50), createCardRect.Y, createCardRect.Width - Dimensions.Dp(66), createCardRect.Height), 0);
        }
        ry += createH + createGap;

        int thumbSz = Dimensions.Dp(40);
        int thumbRad = Dimensions.Dp(8);
        float chkSz = Dimensions.DpF(20f);
        float outerSegR = Dimensions.DpF(20f);
        float innerSegR = Dimensions.DpF(5f);

        for (int i = 0; i < sortedPlaylists.Count; i++)
        {
            Playlist pl = sortedPlaylists[i];
            Rectangle rr = new Rectangle(sx + pad, ry, innerW, rowH);
            rowRects.Add(rr);

            if (rr.Bottom >= listClipRect.Top && rr.Top <= listClipRect.Bottom)
            {
                bool sel = selectedIndices.Contains(i);
                bool already = IsAlreadyInPlaylist(pl);
                bool hot = hoverKind == 5 && hoverIdx == i;
                Color fill = already ? Theme.SecondaryContainer : (hot ? Theme.CardFill(true) : Theme.CardFill(false));
                M3Cards.DrawSegmentedItem(g, rr, i == 0, i == sortedPlaylists.Count - 1, outerSegR, innerSegR, fill, 0f);

                Rectangle thumbR = new Rectangle(rr.X + Dimensions.Dp(12), rr.Y + (rowH - thumbSz) / 2, thumbSz, thumbSz);
                Bitmap bmp = null;
                if (pl.Paths != null && pl.Paths.Count > 0)
                    bmp = ArtLoader.GetThumb(pl.Paths[0]);
                if (bmp != null) Gfx.DrawRoundImage(g, bmp, thumbR, thumbRad);
                else
                {
                    using (SolidBrush tb = new SolidBrush(Theme.SurfaceContainerHighest))
                        Gfx.FillRoundF(g, thumbR, thumbRad, tb);
                    float libIco = Dimensions.DpF(18f);
                    Ico.Draw(g, IK.Library, new RectangleF(thumbR.X + (thumbSz - libIco) * 0.5f, thumbR.Y + (thumbSz - libIco) * 0.5f, libIco, libIco), Theme.Muted);
                }

                int cnt = pl.Paths != null ? pl.Paths.Count : 0;
                string sub = cnt + (cnt == 1 ? " song" : " songs");
                if (already) sub += " \u2022 Already in playlist";
                Color tc = already ? Theme.OnSecondaryContainer : Theme.Text;
                Color sc = already ? Theme.OnSecondaryContainer : Theme.Muted;
                int tx = thumbR.Right + Dimensions.Dp(12);
                int tw = Math.Max(40, rr.Right - Dimensions.Dp(42) - tx);
                Txt.Draw(g, pl.Name ?? "Playlist", Theme.BodyBold, tc, new RectangleF(tx, rr.Y + Dimensions.Dp(9), tw, Dimensions.Dp(20)), 0);
                Txt.Draw(g, sub, Theme.Small, sc, new RectangleF(tx, rr.Y + Dimensions.Dp(30), tw, Dimensions.Dp(18)), 0);

                Ico.Draw(g, sel ? IK.CheckBoxOn : IK.CheckBoxOff,
                    new RectangleF(rr.Right - chkSz - Dimensions.DpF(14f), rr.Y + (rowH - chkSz) * 0.5f, chkSz, chkSz),
                    sel ? Theme.Accent : Theme.Muted);
            }
            ry += rowH + 2;
        }
        if (sortedPlaylists.Count == 0)
        {
            Rectangle emptyR = new Rectangle(listClipRect.X, ry + Dimensions.Dp(12), listClipRect.Width, Dimensions.Dp(36));
            Txt.Draw(g, "No playlists yet. Create one above!", Theme.Body, Theme.Muted, emptyR, 1);
        }

        g.Restore(st);
    }
}
