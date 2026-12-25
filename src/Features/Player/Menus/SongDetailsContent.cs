using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

// 1:1 port of ui/menu/SongDetailsContent.kt
class SongDetailsSheet : SheetOverlayBase
{
    public Func<Track, int> DlStateFn = null;
    public Action OnClosed = null;

    class DetailRow
    {
        public string Label;
        public string Value;
        public Action CustomClick;
    }

    class DetailSection
    {
        public IK Icon;
        public string Title;
        public List<DetailRow> Rows = new List<DetailRow>();
    }

    Track track;
    StreamFormatInfo streamInfo;
    List<DetailSection> sections = new List<DetailSection>();
    List<Rectangle> copyRects = new List<Rectangle>();
    List<DetailRow> flatRows = new List<DetailRow>();
    int scrollY, scrollTarget, maxScrollY;
    int hoverRow = -1;
    int pressedRow = -1;
    bool hoverDone;
    readonly TouchScroller touchScroll = new TouchScroller();
    string copiedLabel = "";
    DateTime copiedUntil = DateTime.MinValue;
    Rectangle sheetRect, doneBtnRect, bodyClipRect;

    public SongDetailsSheet()
    {
    }

    public void ShowDetails(Control host, Track t, StreamFormatInfo sInfo, string localFilePath)
    {
        if (t == null) return;
        track = t;
        streamInfo = sInfo;
        closing = false;
        touchScroll.Cancel();
        Anim.ResetScroll(this, "detscroll", ref scrollY, ref scrollTarget);
        hoverRow = -1;
        pressedRow = -1;
        copiedLabel = "";
        BuildSections(localFilePath);
        CaptureHostBackdrop(host);
        AnimateSheetOpen("details", 0.02f, 220, null);
    }

    void BuildSections(string localFilePath)
    {
        sections.Clear();
        int plays = Taste.GetPlayCount(track.Src);
        if (plays > 0)
        {
            DetailSection st = new DetailSection { Icon = IK.Stats, Title = "Statistics" };
            st.Rows.Add(new DetailRow { Label = "Times played", Value = plays + (plays == 1 ? " time" : " times") });
            if (track.Dur > 0)
                st.Rows.Add(new DetailRow { Label = "Estimated listening time", Value = Util.Fmt(plays * track.Dur) });
            sections.Add(st);
        }

        DetailSection dt = new DetailSection { Icon = IK.Info, Title = "Details" };
        dt.Rows.Add(new DetailRow { Label = "Title", Value = track.Title ?? "" });
        dt.Rows.Add(new DetailRow { Label = "Artist", Value = track.ArtistShown });
        if (!string.IsNullOrEmpty(track.Album))
            dt.Rows.Add(new DetailRow { Label = "Album", Value = track.Album });
        if (track.Dur > 0)
            dt.Rows.Add(new DetailRow { Label = "Duration", Value = Util.Fmt(track.Dur) });
        if (track.Year > 0)
            dt.Rows.Add(new DetailRow { Label = "Year", Value = track.Year.ToString() });

        int dl = DlStateFn != null ? DlStateFn(track) : -1;
        string sourceLabel = track.IsOnline
            ? (dl == 2 ? "YouTube Music (Downloaded offline)" : "YouTube Music")
            : "Local audio file";
        dt.Rows.Add(new DetailRow { Label = "Source", Value = sourceLabel });

        if (!string.IsNullOrEmpty(track.VideoId))
            dt.Rows.Add(new DetailRow { Label = "Media ID", Value = track.VideoId });
        else if (!string.IsNullOrEmpty(track.Src))
            dt.Rows.Add(new DetailRow { Label = "File path", Value = track.Src });

        if (streamInfo != null)
        {
            if (!string.IsNullOrEmpty(streamInfo.Client))
                dt.Rows.Add(new DetailRow { Label = "Client", Value = streamInfo.Client });
            if (!string.IsNullOrEmpty(streamInfo.Profile))
                dt.Rows.Add(new DetailRow { Label = "Profile", Value = streamInfo.Profile });
            if (streamInfo.Itag > 0)
                dt.Rows.Add(new DetailRow { Label = "Itag", Value = streamInfo.Itag.ToString() });
            if (!string.IsNullOrEmpty(streamInfo.MimeType))
                dt.Rows.Add(new DetailRow { Label = "MIME type", Value = streamInfo.MimeType });
            if (!string.IsNullOrEmpty(streamInfo.Codecs))
                dt.Rows.Add(new DetailRow { Label = "Codecs", Value = streamInfo.Codecs });
            if (streamInfo.BitrateKbps > 0)
                dt.Rows.Add(new DetailRow { Label = "Bitrate", Value = streamInfo.BitrateKbps + " kbps" });
            if (streamInfo.SampleRate > 0)
                dt.Rows.Add(new DetailRow { Label = "Sample rate", Value = streamInfo.SampleRate + " Hz" });
            if (streamInfo.LoudnessDb.HasValue)
                dt.Rows.Add(new DetailRow { Label = "Loudness", Value = streamInfo.LoudnessDb.Value.ToString("0.0") + " dB" });
            if (streamInfo.ContentLength > 0)
                dt.Rows.Add(new DetailRow { Label = "Stream size", Value = (streamInfo.ContentLength / 1048576.0).ToString("0.00") + " MB" });
        }
        else if (!string.IsNullOrEmpty(localFilePath) && File.Exists(localFilePath))
        {
            try
            {
                long sz = new FileInfo(localFilePath).Length;
                dt.Rows.Add(new DetailRow { Label = "File size", Value = (sz / 1048576.0).ToString("0.00") + " MB" });
            }
            catch { }
        }
        sections.Add(dt);

        if (track.IsOnline && !string.IsNullOrEmpty(track.VideoId))
        {
            DetailSection ln = new DetailSection { Icon = IK.Globe, Title = "Links" };
            string url = "https://music.youtube.com/watch?v=" + track.VideoId;
            ln.Rows.Add(new DetailRow
            {
                Label = "YouTube Music URL",
                Value = url,
                CustomClick = delegate
                {
                    try { Clipboard.SetText(url); } catch { }
                }
            });
            sections.Add(ln);
        }
    }

    public override void CloseOverlay()
    {
        touchScroll.Cancel();
        pressedRow = -1;
        AnimateSheetClose("details", 170, true, OnClosed);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            touchScroll.Cancel();
            Anim.Cancel(Anim.K(this, "details"));
            Anim.Cancel(Anim.K(this, "detscroll"));
        }
        base.Dispose(disposing);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (maxScrollY > 0)
        {
            Anim.SmoothScroll(this, "detscroll", scrollY, ref scrollTarget, -e.Delta * 0.85f, maxScrollY, 180,
                delegate(int v) { scrollY = v; Invalidate(); });
        }
        base.OnMouseWheel(e);
    }

    void ClearPressedRow() { pressedRow = -1; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (MoveSheetDrag(e, ClearPressedRow, null)) return;
        if (MoveSheetScroll(touchScroll, "detscroll", e, ref scrollY, ref scrollTarget, maxScrollY,
            "details", sheetRect.Height, ClearPressedRow, Invalidate, null))
            return;
        int hr = -1;
        bool hd = doneBtnRect.Contains(e.Location);
        if (!hd && bodyClipRect.Contains(e.Location))
        {
            for (int i = 0; i < copyRects.Count; i++)
                if (copyRects[i].Contains(e.Location)) { hr = i; break; }
        }
        bool overHeader = sheetRect.Contains(e.Location) && e.Y < bodyClipRect.Top;
        Cursor nextCur = (hd || hr >= 0 || !sheetRect.Contains(e.Location)) ? AppCursors.Hand
            : (overHeader ? AppCursors.Grab : AppCursors.Default);
        if (Cursor != nextCur) Cursor = nextCur;
        if (hr != hoverRow || hd != hoverDone)
        {
            hoverRow = hr;
            hoverDone = hd;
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
        if (!sheetRect.Contains(e.Location) || doneBtnRect.Contains(e.Location))
        {
            CloseOverlay();
            return;
        }
        if (e.Y < bodyClipRect.Top)
        {
            BeginSheetDrag("details", e.Y, sheetRect.Height, null);
            return;
        }
        pressedRow = -1;
        if (bodyClipRect.Contains(e.Location))
        {
            for (int i = 0; i < copyRects.Count && i < flatRows.Count; i++)
                if (copyRects[i].Contains(e.Location)) { pressedRow = i; break; }
        }
        BeginSheetBodyGesture(touchScroll, "detscroll", e.Location, scrollY, maxScrollY, "details", sheetRect.Height, null);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (EndSheetDrag()) { pressedRow = -1; return; }
        if (touchScroll.End(this, "detscroll", ref scrollY, ref scrollTarget, maxScrollY, delegate(int v) { scrollY = v; Invalidate(); }))
        {
            pressedRow = -1;
            return;
        }
        int pr = pressedRow;
        pressedRow = -1;
        if (e.Button == MouseButtons.Left && pr >= 0 && pr < copyRects.Count && pr < flatRows.Count &&
            bodyClipRect.Contains(e.Location) && copyRects[pr].Contains(e.Location))
        {
            DetailRow r = flatRows[pr];
            if (r.CustomClick != null) r.CustomClick();
            else if (!string.IsNullOrEmpty(r.Value))
            {
                try { Clipboard.SetText(r.Value); } catch { }
            }
            copiedLabel = r.Label + " copied";
            copiedUntil = DateTime.Now.AddSeconds(1.8);
            Invalidate();
        }
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    Rectangle ComputeSheetBounds(float anim)
    {
        int sw = Width < Dimensions.Dp(560) ? Width : Math.Min(Dimensions.Dp(520), Width - Dimensions.Dp(32));
        int sh = Math.Min(Math.Max(Dimensions.Dp(320), (int)(Height * Dimensions.SheetMaxHeightFraction)), Dimensions.Dp(660));
        int sx = (Width - sw) / 2;
        int sy = Height - sh + (int)Math.Round((1f - anim) * sh);
        return new Rectangle(sx, sy, sw, sh);
    }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        if (track == null)
        {
            dimAlpha = 0;
            settledBounds = Rectangle.Empty;
            drawBounds = Rectangle.Empty;
            sheetOpacity = 1f;
            contentSig = "";
            return false;
        }
        dimAlpha = M3BottomSheets.ScrimAlpha(sheetAnim);
        settledBounds = ComputeSheetBounds(1f);
        drawBounds = ComputeSheetBounds(sheetAnim);
        sheetOpacity = 1f;
        Bitmap tb = ArtLoader.GetThumb(track.Src);
        string copiedShow = (!string.IsNullOrEmpty(copiedLabel) && DateTime.Now < copiedUntil) ? copiedLabel : "";
        contentSig = string.Concat(
            settledBounds.Width.ToString(), "x", settledBounds.Height.ToString(), "|",
            Dimensions.ScaleVersion.ToString(), "|",
            Theme.SheetBg().ToArgb().ToString(), "|", Theme.Accent.ToArgb().ToString(), "|",
            Theme.Text.ToArgb().ToString(), "|", Theme.LightMode ? "1" : "0", "|",
            track.Src ?? "", "|", track.Title ?? "", "|", tb != null ? tb.GetHashCode().ToString() : "0", "|",
            sections.Count.ToString(), "|", scrollY.ToString(), "|", hoverRow.ToString(), "|", copiedShow);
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
        if (track == null) return;
        sheetRect = bounds;
        int sx = bounds.X, sy = bounds.Y, sw = bounds.Width, sh = bounds.Height;

        M3BottomSheets.DrawSheet(g, sheetRect, true, true);

        int pad = Dimensions.Dp(16);
        int innerW = Math.Max(140, sw - pad * 2);

        // Header
        int artSz = Dimensions.SheetHeaderArtworkSize;
        Rectangle artR = new Rectangle(sx + pad, sy + Dimensions.Dp(22), artSz, artSz);
        Bitmap bmp = ArtLoader.GetThumb(track.Src) ?? ArtLoader.Placeholder(track.Title + track.Artist);
        Gfx.DrawRoundImage(g, bmp, artR, Dimensions.Dp(14));
        int hdrTxtX = artR.Right + Dimensions.Dp(12);
        int hdrTxtW = Math.Max(60, sx + sw - pad - hdrTxtX);
        Txt.Draw(g, track.Title ?? "", Theme.TitleLarge, Theme.Text, new RectangleF(hdrTxtX, artR.Y + Dimensions.Dp(4), hdrTxtW, Dimensions.Dp(26)), 0);
        Txt.Draw(g, track.ArtistShown, Theme.Body, Theme.Muted, new RectangleF(hdrTxtX, artR.Y + Dimensions.Dp(32), hdrTxtW, Dimensions.Dp(20)), 0);

        if (!string.IsNullOrEmpty(copiedLabel) && DateTime.Now < copiedUntil)
        {
            int badgeW = Dimensions.Dp(136);
            int badgeH = Dimensions.Dp(22);
            Rectangle badgeR = new Rectangle(sx + sw - pad - badgeW, artR.Y - 2, badgeW, badgeH);
            using (SolidBrush bb = new SolidBrush(Theme.PrimaryContainer))
                Gfx.FillRoundF(g, badgeR, badgeH * 0.5f, bb);
            Txt.Draw(g, copiedLabel, Theme.LabelSmall, Theme.OnPrimaryContainer, badgeR, 1);
        }

        doneBtnRect = Rectangle.Empty;

        int bodyTop = artR.Bottom + Dimensions.Dp(14);
        int bodyBot = sy + sh - Dimensions.Dp(16);
        bodyClipRect = new Rectangle(sx + pad, bodyTop, innerW, Math.Max(40, bodyBot - bodyTop));

        copyRects.Clear();
        flatRows.Clear();

        GraphicsState st = g.Save();
        g.SetClip(bodyClipRect, CombineMode.Intersect);
        int y = bodyTop - scrollY;
        int totalH = 0;

        int secHdrH = Dimensions.Dp(40);
        int rowH = Dimensions.Dp(42);
        int rowStride = Dimensions.Dp(44);
        float secIco = Dimensions.DpF(24f);
        float copyIco = Dimensions.DpF(15f);
        float outerSegR = Dimensions.DpF(20f);
        float innerSegR = Dimensions.DpF(5f);

        for (int si = 0; si < sections.Count; si++)
        {
            DetailSection sec = sections[si];
            int cardH = secHdrH + sec.Rows.Count * rowStride + Dimensions.Dp(8);
            Rectangle cardR = new Rectangle(sx + pad, y, innerW, cardH);
            if (cardR.Bottom >= bodyClipRect.Top && cardR.Top <= bodyClipRect.Bottom)
            {
                M3Cards.DrawSegmentedItem(g, cardR, si == 0, si == sections.Count - 1, outerSegR, innerSegR, Theme.CardFill(false), 0f);
                Ico.Draw(g, sec.Icon, new RectangleF(cardR.X + Dimensions.Dp(14), cardR.Y + (secHdrH - secIco) * 0.5f, secIco, secIco), Theme.Accent);
                Txt.Draw(g, sec.Title, Theme.TitleMedium, Theme.Accent, new RectangleF(cardR.X + Dimensions.Dp(46), cardR.Y + Dimensions.Dp(8), cardR.Width - Dimensions.Dp(60), Dimensions.Dp(26)), 0);
            }

            int ry = cardR.Y + secHdrH;
            for (int ri = 0; ri < sec.Rows.Count; ri++)
            {
                DetailRow r = sec.Rows[ri];
                Rectangle rr = new Rectangle(cardR.X + Dimensions.Dp(8), ry, cardR.Width - Dimensions.Dp(16), rowH);
                int idx = flatRows.Count;
                flatRows.Add(r);
                copyRects.Add(rr);

                if (rr.Bottom >= bodyClipRect.Top && rr.Top <= bodyClipRect.Bottom)
                {
                    if (hoverRow == idx)
                    {
                        using (SolidBrush hb2 = new SolidBrush(Theme.SurfaceContainerHighest))
                            Gfx.FillRoundF(g, rr, Dimensions.DpF(10f), hb2);
                    }
                    Txt.Draw(g, r.Label, Theme.SmallBold, Theme.Text, new RectangleF(rr.X + Dimensions.Dp(10), rr.Y + Dimensions.Dp(2), rr.Width - Dimensions.Dp(38), Dimensions.Dp(18)), 0);
                    Txt.Draw(g, r.Value, Theme.Small, Theme.Muted, new RectangleF(rr.X + Dimensions.Dp(10), rr.Y + Dimensions.Dp(20), rr.Width - Dimensions.Dp(38), Dimensions.Dp(18)), 0);
                    Ico.Draw(g, IK.Copy, new RectangleF(rr.Right - copyIco - Dimensions.DpF(9f), rr.Y + (rowH - copyIco) * 0.5f, copyIco, copyIco),
                        hoverRow == idx ? Theme.Accent : Color.FromArgb(140, Theme.Muted));
                }
                ry += rowStride;
            }
            y += cardH + 4;
            totalH += cardH + 4;
        }
        maxScrollY = Math.Max(0, totalH - bodyClipRect.Height);
        Anim.ClampScroll(this, "detscroll", ref scrollY, ref scrollTarget, maxScrollY);
        g.Restore(st);
    }
}
