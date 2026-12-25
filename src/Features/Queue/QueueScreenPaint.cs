using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

partial class QueueView
{
    protected override void OnPaint(PaintEventArgs e)
    {
        if (!Direct2DEngine.IsActive && gpuPresenter != null) ReleaseGpuResources();
        PaintQueueContent(e.Graphics);
    }

    string SelectedAutoplayChipLabel()
    {
        if (AutoplayChips == null || AutoplayChips.Count == 0) return "";
        int idx = Math.Max(0, Math.Min(AutoplayChips.Count - 1, AutoplayChipIndex));
        RadioChip ch = AutoplayChips[idx];
        return (ch != null && !string.IsNullOrEmpty(ch.Title)) ? ch.Title : "All";
    }

    Rectangle ComputeAutoplayFilterBtnRect(int divX, int divY, int divW, int divH)
    {
        if (!autoplayOn || AutoplayChips == null || AutoplayChips.Count == 0)
            return Rectangle.Empty;
        string lbl = SelectedAutoplayChipLabel();
        int lblW = (int)Math.Ceiling(Txt.MeasureExact(lbl, Theme.SmallBold));
        int pillH = Dimensions.Dp(32);
        int pillW = Math.Min(Math.Max(Dimensions.Dp(54), lblW + Dimensions.Dp(13) + Dimensions.Dp(26)), Math.Max(Dimensions.Dp(80), divW / 2));
        int px = divX + divW - pillW - Dimensions.Dp(6);
        int py = divY + (divH - pillH) / 2;
        return new Rectangle(px, py, pillW, pillH);
    }

    Rectangle ComputeAutoplayRefreshBtnRect(int divX, int divY, int divW, int divH, Rectangle filterPill)
    {
        if (!autoplayOn) return Rectangle.Empty;
        int btnSz = Dimensions.Dp(32);
        int px = !filterPill.IsEmpty
            ? (filterPill.X - Dimensions.Dp(6) - btnSz)
            : (divX + divW - btnSz - Dimensions.Dp(6));
        int py = divY + (divH - btnSz) / 2;
        return new Rectangle(px, py, btnSz, btnSz);
    }

    void PaintAutoplayDivider(Graphics g, int x, int y, int w, int h)
    {
        Rectangle pill = ComputeAutoplayFilterBtnRect(x, y, w, h);
        Rectangle refreshBtn = ComputeAutoplayRefreshBtnRect(x, y, w, h, pill);
        string status = !autoplayOn ? "Autoplay is off"
            : (AutoplayLoading ? "Autoplay is on \u2022 Loading..." : "Autoplay is on");
        int textLeft = x + Dimensions.Dp(10);
        int rightControlLeft = !refreshBtn.IsEmpty ? refreshBtn.X : (!pill.IsEmpty ? pill.X : (x + w));
        int textRight = rightControlLeft - Dimensions.Dp(10);
        Txt.DrawExact(g, status, ChipFont, Theme.Muted,
            new RectangleF(textLeft, y, Math.Max(40, textRight - textLeft), h), 0);

        if (!refreshBtn.IsEmpty)
        {
            M3Buttons.DrawIconButton(g, refreshBtn, IK.Refresh, false,
                Theme.SurfaceContainerHigh, Theme.Text, Color.Transparent,
                refreshBtn.Height * 0.5f, hoverTag == 27 ? 1f : 0f, 0f, !AutoplayLoading, Dimensions.DpF(16f));
        }

        if (pill.IsEmpty) return;
        bool active = AutoplayChipIndex > 0;
        float rad = pill.Height * 0.5f;
        Color pillBg = active ? Theme.Accent : Theme.SurfaceContainerHigh;
        Color pillFg = active ? Theme.OnAccent : Theme.Text;
        M3Buttons.DrawDropdownPill(g, pill, rad, rad,
            SelectedAutoplayChipLabel(), Theme.SmallBold, pillBg, pillFg, hoverTag == 26 ? 1f : 0f, 0f);
    }

    void ComputeQueueChromeLayout(out int padX, out int maxW, out int cx, out int topY, out int hdrH, out int secY,
        out bool inSelection, out List<ListenTogetherSuggestion> sugs, out bool showVoteToggle)
    {
        padX = DockedMode ? Dimensions.Dp(12) : Math.Max(Dimensions.Dp(16), Math.Min(Dimensions.Dp(40), Width / 16));
        maxW = Math.Min(Width - padX * 2, 760);
        cx = (Width - maxW) / 2;

        topY = DockedMode ? Dimensions.Dp(12) : Dimensions.Dp(20);
        hdrH = Dimensions.Dp(64);
        inSelection = selectMode || selectedIndices.Count > 0;
        sugs = (ListenTogetherService.IsConnected && ListenTogetherService.EffectiveSongVotingEnabled && !inSelection)
            ? ListenTogetherService.GetSuggestionsSnapshot()
            : null;
        showVoteToggle = sugs != null && sugs.Count > 0;
        if (!showVoteToggle && voteTabActive)
        {
            voteTabActive = false;
            Anim.ResetScroll(this, "qscroll", ref scrollY, ref scrollTarget);
        }

        secY = topY + hdrH + Dimensions.Dp(12);
        int tbH = Dimensions.Dp(68);
        int tbY = Height - tbH - (DockedMode ? Dimensions.Dp(12) : Dimensions.Dp(16));
        int barTotalW = Math.Min(maxW, Dimensions.Dp(248));
        int tbX = (Width - barTotalW) / 2;
        rBottomBar = new Rectangle(tbX, tbY, barTotalW, tbH);

        bool showAutoplay = !inSelection && !voteTabActive;
        rAutoplayRow = showAutoplay ? new Rectangle(cx, secY + Dimensions.Dp(34), maxW, Dimensions.Dp(54)) : Rectangle.Empty;
        int listTop = showAutoplay ? (rAutoplayRow.Bottom + Dimensions.Dp(8)) : (secY + Dimensions.Dp(32));
        int listBottom = DockedMode ? (Height - Dimensions.Dp(4)) : Height;
        rListArea = new Rectangle(cx, listTop, maxW, Math.Max(80, listBottom - listTop));
    }

    int QueueBottomScrollPad()
    {
        return DockedMode ? Dimensions.Dp(12) : (Math.Max(0, Height - rBottomBar.Y) + Dimensions.Dp(16));
    }

    void PaintQueueTopChrome(Graphics g, int maxW, int cx, int topY, int hdrH, int secY,
        bool inSelection, List<ListenTogetherSuggestion> sugs, bool showVoteToggle)
    {
        Color surfaceCol = DockedMode ? Theme.SurfaceContainerHigh : Theme.PlayerSurfaceColor;
        Color surfaceHighCol = DockedMode ? Theme.SurfaceContainerHighest : Theme.PlayerSurfaceHighColor;
        Color accentCol = Theme.Accent;
        Color onAccentCol = Theme.OnAccent;
        Color secContCol = Theme.PrimaryContainer;
        Color onSecCol = Theme.OnPrimaryContainer;

        rLockBtn = rSelectBtn = rClearBtn = rCloseSelBtn = rSelectAllBtn = Rectangle.Empty;
        float hdrRad = Dimensions.DpF(12f);
        RectangleF hdrCardRf = new RectangleF(cx, topY, maxW, hdrH);
        using (SolidBrush hcb = new SolidBrush(DockedMode ? surfaceCol : Theme.SurfaceContainer))
            Gfx.FillRoundF(g, hdrCardRf, hdrRad, hcb);

        float hdrIco = Dimensions.DpF(22f);
        if (inSelection)
        {
            int btnSz = Dimensions.Dp(36);
            int btnY = topY + (hdrH - btnSz) / 2;
            rCloseSelBtn = new Rectangle(cx + Dimensions.Dp(12), btnY, btnSz, btnSz);
            using (SolidBrush cb = new SolidBrush(hoverTag == 10 ? surfaceHighCol : Theme.SurfaceContainerHigh))
                g.FillEllipse(cb, rCloseSelBtn);
            Ico.Draw(g, IK.Close, new RectangleF(rCloseSelBtn.X + (btnSz - hdrIco) * 0.5f, rCloseSelBtn.Y + (btnSz - hdrIco) * 0.5f, hdrIco, hdrIco), onSecCol);

            Txt.Draw(g, selectedIndices.Count + " selected", TitleFont, Theme.Text,
                new RectangleF(rCloseSelBtn.Right + Dimensions.Dp(12), btnY, maxW - Dimensions.Dp(120), btnSz), 0);

            rSelectAllBtn = new Rectangle(cx + maxW - btnSz - Dimensions.Dp(12), btnY, btnSz, btnSz);
            bool allSel = visibleIndices.Count > 0 && selectedIndices.Count >= visibleIndices.Count;
            using (SolidBrush sab = new SolidBrush(allSel ? accentCol : (hoverTag == 11 ? surfaceHighCol : Theme.SurfaceContainerHigh)))
                g.FillEllipse(sab, rSelectAllBtn);
            Ico.Draw(g, IK.SelectAll, new RectangleF(rSelectAllBtn.X + (btnSz - hdrIco) * 0.5f, rSelectAllBtn.Y + (btnSz - hdrIco) * 0.5f, hdrIco, hdrIco), allSel ? onAccentCol : onSecCol);
        }
        else
        {
            int lockSz = Dimensions.Dp(46);
            int lockY = topY + (hdrH - lockSz) / 2;
            rLockBtn = new Rectangle(cx + maxW - lockSz - Dimensions.Dp(10), lockY, lockSz, lockSz);
            Color lockFill = Locked
                ? (hoverTag == 1 ? Theme.Hover(secContCol, onSecCol, 0.12f) : secContCol)
                : (hoverTag == 1 ? Theme.Hover(Theme.SecondaryContainer, Theme.OnSecondaryContainer, 0.12f) : Theme.SecondaryContainer);
            Color lockFg = Locked ? onSecCol : Theme.OnSecondaryContainer;
            using (SolidBrush lb = new SolidBrush(lockFill))
                g.FillEllipse(lb, rLockBtn);
            Ico.Draw(g, Locked ? IK.Lock : IK.LockOpen, new RectangleF(rLockBtn.X + (lockSz - hdrIco) * 0.5f, rLockBtn.Y + (lockSz - hdrIco) * 0.5f, hdrIco, hdrIco), lockFg);

            string hdrTitle;
            string sub;
            if (voteTabActive)
            {
                int sc = sugs != null ? sugs.Count : 0;
                hdrTitle = "Song votes";
                int effVotesReq = ListenTogetherService.EffectiveVotesRequired;
                sub = sc + (sc == 1 ? " song" : " songs") + " \u2022 " +
                      (effVotesReq == 0 ? "Host approval" : (effVotesReq + " votes to play"));
            }
            else
            {
                int activeCount = (autoplayOn && AutoplayStartIndex >= 0 && AutoplayStartIndex <= allTracks.Count)
                    ? AutoplayStartIndex
                    : allTracks.Count;
                int totalSec = 0;
                for (int i = 0; i < activeCount; i++) if (allTracks[i] != null && allTracks[i].Dur > 0) totalSec += allTracks[i].Dur;
                hdrTitle = !string.IsNullOrEmpty(QueueTitle) ? QueueTitle : "Up next";
                sub = activeCount + (activeCount == 1 ? " track" : " tracks");
                if (totalSec > 0) sub += " \u2022 " + Util.Fmt(totalSec);
            }

            int titleX = cx + Dimensions.Dp(14);
            int titleW = Math.Max(60, rLockBtn.X - titleX - Dimensions.Dp(10));
            Txt.DrawExact(g, hdrTitle, HdrTitleFont, Theme.Text, new RectangleF(titleX, topY + Dimensions.Dp(9), titleW, Dimensions.Dp(26)), 0);
            Txt.DrawExact(g, sub, ChipFont, Theme.Muted, new RectangleF(titleX, topY + Dimensions.Dp(37), titleW, Dimensions.Dp(18)), 0);
        }

        for (int i = 0; i < filterChipRects.Length; i++) filterChipRects[i] = Rectangle.Empty;
        rTabQueue = Rectangle.Empty;
        rTabVote = Rectangle.Empty;
        if (showVoteToggle)
        {
            int sc = sugs != null ? sugs.Count : 0;
            string voteLbl = sc > 0 ? ("Vote (" + sc + ")") : "Vote";
            int togH = Dimensions.Dp(28);
            int togGap = Dimensions.Dp(2);
            int qW = Math.Max(Dimensions.Dp(58), (int)Math.Ceiling(Txt.Measure("Queue", PillBtnFont)) + Dimensions.Dp(22));
            int vW = Math.Max(Dimensions.Dp(56), (int)Math.Ceiling(Txt.Measure(voteLbl, PillBtnFont)) + Dimensions.Dp(22));
            int togX = cx + maxW - qW - togGap - vW;
            rTabQueue = new Rectangle(togX, secY, qW, togH);
            rTabVote = new Rectangle(togX + qW + togGap, secY, vW, togH);

            float outR = togH * 0.5f;
            float inR = Dimensions.DpF(5f);
            bool qAct = !voteTabActive;
            Color qBg = qAct ? Theme.PrimaryContainer : Theme.SurfaceContainerHigh;
            Color qFg = qAct ? Theme.OnPrimaryContainer : Theme.Muted;
            M3Buttons.DrawConnectedSegment(g, rTabQueue, M3SegmentPosition.Leading, outR, inR,
                qBg, qFg, hoverTag == 20 ? 1f : 0f, 0f, true, null, false, 0f, "Queue", PillBtnFont);

            bool vAct = voteTabActive;
            Color vBg = vAct ? Theme.PrimaryContainer : Theme.SurfaceContainerHigh;
            Color vFg = vAct ? Theme.OnPrimaryContainer : Theme.Muted;
            M3Buttons.DrawConnectedSegment(g, rTabVote, M3SegmentPosition.Trailing, outR, inR,
                vBg, vFg, hoverTag == 21 ? 1f : 0f, 0f, true, null, false, 0f, voteLbl, PillBtnFont);

            if (!voteTabActive && sc > 0)
            {
                float dotSz = Dimensions.DpF(7f);
                RectangleF dotR = new RectangleF(rTabVote.Right - dotSz - Dimensions.DpF(3f), rTabVote.Y + Dimensions.DpF(3f), dotSz, dotSz);
                using (Pen halo = new Pen(DockedMode ? Theme.Surface : Theme.SheetBg(), 1.5f))
                using (SolidBrush db = new SolidBrush(accentCol))
                {
                    g.DrawEllipse(halo, dotR);
                    g.FillEllipse(db, dotR);
                }
            }

            Txt.Draw(g, voteTabActive ? "Vote" : "Queue", SecHeadFont, Theme.Text,
                new RectangleF(cx + Dimensions.Dp(2), secY, Math.Max(50, togX - cx - Dimensions.Dp(10)), Dimensions.Dp(28)), 0);
        }
        else
        {
            Txt.Draw(g, "Queue", SecHeadFont, Theme.Text, new RectangleF(cx + Dimensions.Dp(2), secY, maxW, Dimensions.Dp(28)), 0);
        }

        if (!rAutoplayRow.IsEmpty)
        {
            using (SolidBrush apBg = new SolidBrush(hoverTag == 25 ? Theme.CardFill(true) : Theme.SurfaceContainer))
                Gfx.FillRoundF(g, rAutoplayRow, Dimensions.DpF(14f), apBg);

            float swW = Dimensions.DpF(50f);
            float swH = Dimensions.DpF(30f);
            RectangleF srSw = new RectangleF(
                rAutoplayRow.Right - Dimensions.DpF(12f) - swW,
                rAutoplayRow.Y + (rAutoplayRow.Height - swH) * 0.5f,
                swW, swH);
            Gfx.DrawExpressiveSwitch(g, srSw, autoplayKnob,
                Theme.Accent, Theme.SurfaceContainerHighest, Theme.OnAccent, Theme.Muted,
                Theme.Accent, Theme.Muted, Theme.OutlineVariant);

            int tx = rAutoplayRow.X + Dimensions.Dp(14);
            int tw = Math.Max(60, (int)srSw.X - tx - Dimensions.Dp(12));
            Txt.DrawExact(g, "Autoplay", RowTitleFont, Theme.Text,
                new RectangleF(tx, rAutoplayRow.Y + Dimensions.Dp(8), tw, Dimensions.Dp(20)), 0);
            Txt.DrawExact(g, "Add similar content to the end of the queue", RowSubFont, Theme.Muted,
                new RectangleF(tx, rAutoplayRow.Y + Dimensions.Dp(28), tw, Dimensions.Dp(18)), 0);
        }
    }

    void ComputeQueueRowHitRects(Rectangle rr, bool inSelection, bool canDrag,
        out Rectangle chkR, out Rectangle dragR, out Rectangle artR, out Rectangle moreR)
    {
        RectangleF rrF = new RectangleF(rr.X, rr.Y + 1.5f, rr.Width, rr.Height - 3f);
        int rowH = rr.Height;
        int artSz = SongRowComponent.ArtSize;
        int chkSz = Dimensions.Dp(22);
        int dragW = Dimensions.Dp(26);
        int actSz = Dimensions.Dp(28);
        chkR = new Rectangle(rr.X + Dimensions.Dp(10), rr.Y + (rowH - chkSz) / 2, chkSz, chkSz);
        dragR = Rectangle.Empty;
        int artX = rr.X + SongRowComponent.ArtPaddingX(false);
        if (inSelection)
            artX = rr.X + Dimensions.Dp(38);
        else if (canDrag)
        {
            dragR = new Rectangle(rr.X + Dimensions.Dp(6), rr.Y + (rowH - actSz) / 2, dragW, actSz);
            artX = rr.X + Dimensions.Dp(34);
        }
        artR = new Rectangle(artX, rr.Y + (rowH - artSz) / 2, artSz, artSz);
        moreR = SongRowComponent.ComputeMoreRect(rrF, false);
    }

    void DrawQueueRowRipple(Graphics g, int vi, int rowY, RectangleF rowRf, float rad)
    {
        if (vi != rippleVisIdx || rippleT <= 0.001f || rippleT >= 0.999f) return;
        GraphicsState st = g.Save();
        try
        {
            using (GraphicsPath p = Gfx.RoundF(rowRf, rad))
                g.SetClip(p, CombineMode.Intersect);
            float r = 30f + rippleT * rowRf.Width * 0.55f;
            int alpha = Math.Max(0, (int)(52 * (1f - rippleT)));
            using (SolidBrush rb = new SolidBrush(Color.FromArgb(alpha, Theme.Text)))
                g.FillEllipse(rb, rippleX - r, rowY + rippleY - r, r * 2f, r * 2f);
        }
        finally
        {
            g.Restore(st);
        }
    }

    void PaintQueueTrackRowAt(Graphics g, int vi, Track t, Rectangle rr, bool inSelection, bool canDrag,
        bool isCur, bool isSel, bool isHot, bool isHotMore, Rectangle chkR, Rectangle dragR, Rectangle artR, Rectangle moreR)
    {
        Color surfaceHighCol = DockedMode ? Theme.SurfaceContainerHighest : Theme.PlayerSurfaceHighColor;
        Color accentCol = Theme.Accent;
        Color onAccentCol = Theme.OnAccent;
        Color secContCol = Theme.PrimaryContainer;
        Color onSecCol = Theme.OnPrimaryContainer;
        int artSz = SongRowComponent.ArtSize;
        int chkSz = Dimensions.Dp(22);
        float rowRad = SongRowComponent.HoverCornerRadius;
        int artRad = SongRowComponent.ArtCornerRadius;
        RectangleF rrF = new RectangleF(rr.X, rr.Y + 1.5f, rr.Width, rr.Height - 3f);
        GraphicsState swipeSt = null;
        if (vi == swipeVisIdx && swipeOffset < -0.5f)
        {
            float pillW = Math.Max(Dimensions.DpF(40f), -swipeOffset - Dimensions.DpF(4f));
            RectangleF actR = new RectangleF(rrF.Right - pillW, rrF.Y + Dimensions.DpF(2f), pillW, rrF.Height - Dimensions.DpF(4f));
            using (SolidBrush ab = new SolidBrush(Theme.ErrorContainer))
                Gfx.FillRoundF(g, actR, actR.Height * 0.5f, ab);
            float dIco = Dimensions.DpF(18f);
            Ico.Draw(g, IK.Delete, new RectangleF(actR.X + (actR.Width - dIco) * 0.5f, actR.Y + (actR.Height - dIco) * 0.5f, dIco, dIco), Theme.OnErrorContainer);
            swipeSt = g.Save();
            g.TranslateTransform(swipeOffset, 0f);
        }
        try
        {

        float bgRad = isCur ? (rrF.Height * 0.5f) : rowRad;
        if (dragFromVisIdx == vi)
        {
            Color dragBg = isCur ? secContCol : Theme.SurfaceContainerHigh;
            using (SolidBrush rb = new SolidBrush(dragBg))
                Gfx.FillRoundF(g, rrF, bgRad, rb);
        }
        else
        {
            SongRowComponent.DrawRowBackground(g, rrF, isCur, isSel, isHot ? hoverRowAnim : 0f);
        }
        DrawQueueRowRipple(g, vi, rr.Y, rrF, bgRad);

        if (inSelection)
        {
            using (SolidBrush cb = new SolidBrush(isSel ? accentCol : surfaceHighCol))
                g.FillEllipse(cb, chkR);
            if (isSel)
            {
                float chkIco = Dimensions.DpF(14f);
                Ico.Draw(g, IK.Check, new RectangleF(chkR.X + (chkSz - chkIco) * 0.5f, chkR.Y + (chkSz - chkIco) * 0.5f, chkIco, chkIco), onAccentCol);
            }
        }
        else if (canDrag)
        {
            Color gripCol = isCur ? onSecCol : Theme.Muted;
            float gx1 = dragR.X + Dimensions.DpF(6f), gx2 = dragR.Right - Dimensions.DpF(6f);
            float gMid = dragR.Y + dragR.Height * 0.5f, gGap = Dimensions.DpF(4.5f);
            using (Pen dp = new Pen(gripCol, 1.8f))
            {
                g.DrawLine(dp, gx1, gMid - gGap, gx2, gMid - gGap);
                g.DrawLine(dp, gx1, gMid, gx2, gMid);
                g.DrawLine(dp, gx1, gMid + gGap, gx2, gMid + gGap);
            }
        }

        int textX;
        if (ArtLoader.DisableImages)
        {
            textX = inSelection ? (chkR.Right + Dimensions.Dp(10)) : (canDrag ? (dragR.Right + Dimensions.Dp(8)) : (rr.X + Dimensions.Dp(16)));
        }
        else
        {
            RectangleF artRf = new RectangleF(artR.X, artR.Y, artR.Width, artR.Height);
            Bitmap thumb = ArtLoader.GetThumb(t.Src);
            if (thumb != null || (isCur && Theme.UiEnhancements))
            {
                SongRowComponent.DrawThumbnail(g, rrF, artR, thumb, t.Title + t.Artist,
                    isCur, Playing, ArtCookieAngle, !inSelection && !canDrag, true, artRad, false, null, null);
            }
            else
            {
                using (SolidBrush ab = new SolidBrush(surfaceHighCol))
                    Gfx.FillRoundF(g, artRf, artRad, ab);
                float noteIco = Dimensions.DpF(20f);
                Ico.Draw(g, IK.Note, new RectangleF(artR.X + (artSz - noteIco) * 0.5f, artR.Y + (artSz - noteIco) * 0.5f, noteIco, noteIco), Theme.Muted);
            }
            textX = artR.Right + SongRowComponent.ArtToTextGap;
        }

        Color titleCol = (isCur || isSel) ? onSecCol : Theme.Text;
        Color subTxtCol = (isCur || isSel) ? SongRowComponent.ActiveSubtitleColor(onSecCol) : Theme.Muted;

        int textRight = moreR.X - Dimensions.Dp(6);
        RectangleF titleRf, subRf;
        SongRowComponent.ComputeTextLayout(rrF, textX, textRight, out titleRf, out subRf);
        Txt.DrawExact(g, t.Title, isCur ? Theme.BodyBold : Theme.BodyMed, titleCol, titleRf, 0);

        bool liked = IsLikedFn != null && IsLikedFn(t);
        int subX = textX;
        int ds = DlStateFn != null ? DlStateFn(t) : -1;
        float badgeSz = SongRowComponent.BadgeIconSize;
        float badgeY = subRf.Y + (subRf.Height - badgeSz) * 0.5f;
        if (!ArtLoader.DisableImages)
        {
            if (liked)
            {
                Ico.Draw(g, IK.HeartFill, new RectangleF(subX, badgeY, badgeSz, badgeSz), accentCol);
                subX += SongRowComponent.BadgeStep;
            }
            if (ds == 2)
            {
                Ico.Draw(g, IK.DownloadDone, new RectangleF(subX, badgeY, badgeSz, badgeSz), subTxtCol);
                subX += SongRowComponent.BadgeStep;
            }
            else if (ds == 1)
            {
                float dlProg = DlProgressFn != null ? DlProgressFn(t) : -1f;
                RectangleF prf = new RectangleF(subX, badgeY, badgeSz, badgeSz);
                if (dlProg >= 0f)
                    M3ProgressIndicators.DrawCircular(g, prf, dlProg, accentCol, Color.FromArgb(55, accentCol), 1.6f, false);
                else
                    M3ProgressIndicators.DrawCircularIndeterminate(g, prf, Environment.TickCount / 1000.0, accentCol, Color.FromArgb(55, accentCol), 1.6f);
                subX += SongRowComponent.BadgeStep;
            }
        }

        string subLine = t.ArtistShown;
        if (!string.IsNullOrEmpty(t.Album)) subLine += " \u2022 " + t.Album;
        if (t.Dur > 0) subLine += " \u2022 " + Util.Fmt(t.Dur);
        Txt.DrawExact(g, subLine, Theme.Small, subTxtCol,
            new RectangleF(subX, subRf.Y, Math.Max(40, textRight - subX), subRf.Height), 0);

        SongRowComponent.DrawMoreButton(g, moreR, isCur, isHotMore, onSecCol, Theme.Muted);
        }
        finally
        {
            if (swipeSt != null) g.Restore(swipeSt);
        }
    }

    void PaintQueueBottomToolbar(Graphics g, bool inSelection)
    {
        Color accentCol = Theme.Accent;
        int colSize = Dimensions.Dp(56);
        int pillGap = Dimensions.Dp(8);
        int pillW = Math.Max(Dimensions.Dp(168), rBottomBar.Width - colSize - pillGap);
        int pillH = rBottomBar.Height;
        RectangleF pillRf = new RectangleF(rBottomBar.X, rBottomBar.Y, pillW, pillH);
        using (SolidBrush tb = new SolidBrush(Theme.SurfaceContainerHighest))
            Gfx.FillRoundF(g, pillRf, pillH * 0.5f, tb);

        Rectangle squircleRect = new Rectangle(rBottomBar.X + pillW + pillGap, rBottomBar.Y + (pillH - colSize) / 2, colSize, colSize);

        int pillPad = Dimensions.Dp(12);
        int slotW = Math.Max(Dimensions.Dp(36), (pillW - pillPad * 2) / 3);
        int startX = rBottomBar.X + pillPad;
        int tbBtnSz = Dimensions.Dp(42);
        int by = rBottomBar.Y + (pillH - tbBtnSz) / 2;
        int slotXOff = (slotW - tbBtnSz) / 2;

        if (inSelection && selectedIndices.Count > 0)
        {
            rSleepBtn = rShuffleBtn = rLyricsBtn = rRepeatBtn = rCollapseBtn = Rectangle.Empty;
            batchBtnRects[0] = new Rectangle(startX + slotW * 0 + slotXOff, by, tbBtnSz, tbBtnSz);
            batchBtnRects[1] = new Rectangle(startX + slotW * 1 + slotXOff, by, tbBtnSz, tbBtnSz);
            batchBtnRects[2] = Rectangle.Empty;
            batchBtnRects[3] = new Rectangle(startX + slotW * 2 + slotXOff, by, tbBtnSz, tbBtnSz);
            batchBtnRects[4] = squircleRect;

            float tbIco = Dimensions.DpF(22f);
            float sqIco = Dimensions.DpF(24f);
            M3Buttons.DrawIconButton(g, batchBtnRects[0], IK.Play, false, Color.Transparent, accentCol, Color.Transparent, -1f, hoverTag == 50 ? 1f : 0f, 0f, true, tbIco);
            M3Buttons.DrawIconButton(g, batchBtnRects[1], IK.PlaylistAdd, false, Color.Transparent, Theme.Text, Color.Transparent, -1f, hoverTag == 51 ? 1f : 0f, 0f, true, tbIco);
            M3Buttons.DrawIconButton(g, batchBtnRects[3], IK.Delete, false, Color.Transparent, Theme.Error, Color.Transparent, -1f, hoverTag == 53 ? 1f : 0f, 0f, true, tbIco);

            Color sqFill = Theme.TertiaryContainer;
            M3Buttons.DrawIconButton(g, squircleRect, IK.Heart, false, sqFill, Theme.OnTertiaryContainer, Color.Transparent,
                Dimensions.DpF(16f), hoverTag == 54 ? 1f : 0f, 0f, true, sqIco);
        }
        else
        {
            for (int i = 0; i < 5; i++) batchBtnRects[i] = Rectangle.Empty;
            rLyricsBtn = Rectangle.Empty;
            rSleepBtn = new Rectangle(startX + slotW * 0 + slotXOff, by, tbBtnSz, tbBtnSz);
            rShuffleBtn = new Rectangle(startX + slotW * 1 + slotXOff, by, tbBtnSz, tbBtnSz);
            rRepeatBtn = new Rectangle(startX + slotW * 2 + slotXOff, by, tbBtnSz, tbBtnSz);
            rCollapseBtn = squircleRect;

            float tbIco = Dimensions.DpF(22f);
            float botIco = Dimensions.DpF(24f);
            M3Buttons.DrawIconButton(g, rSleepBtn, IK.Bedtime, false, Color.Transparent, !string.IsNullOrEmpty(SleepTimerLabel) ? accentCol : Theme.Text, Color.Transparent, -1f, hoverTag == 40 ? 1f : 0f, 0f, true, tbIco);
            M3Buttons.DrawIconButton(g, rShuffleBtn, IK.Shuffle, false, Color.Transparent, ShuffleOn ? accentCol : Theme.Text, Color.Transparent, -1f, hoverTag == 41 ? 1f : 0f, 0f, true, tbIco);
            M3Buttons.DrawIconButton(g, rRepeatBtn, RepeatMode == 2 ? IK.RepeatOne : IK.Repeat, false, Color.Transparent, RepeatMode != 0 ? accentCol : Theme.Text, Color.Transparent, -1f, hoverTag == 43 ? 1f : 0f, 0f, true, tbIco);

            Color colFill = Theme.TertiaryContainer;
            M3Buttons.DrawIconButton(g, rCollapseBtn, IK.Down, false, colFill, Theme.OnTertiaryContainer, Color.Transparent,
                Dimensions.DpF(16f), hoverTag == 45 ? 1f : 0f, 0f, true, botIco);
        }
    }

    void PaintQueueBottomGradientScrim(Graphics g)
    {
        int scrimTop = Math.Max(rListArea.Y, rBottomBar.Y - Dimensions.Dp(52));
        int scrimH = Height - scrimTop;
        if (scrimH <= 2 || Width <= 0) return;
        Color sheetBg = Theme.SheetBg();
        RectangleF scrimR = new RectangleF(0f, scrimTop, Width, scrimH);
        using (LinearGradientBrush lg = new LinearGradientBrush(scrimR, Color.FromArgb(0, sheetBg), Color.FromArgb(255, sheetBg), LinearGradientMode.Vertical))
        {
            lg.WrapMode = WrapMode.TileFlipXY;
            ColorBlend cb = new ColorBlend(3);
            cb.Positions = new float[] { 0f, 0.55f, 1f };
            cb.Colors = new Color[] { Color.FromArgb(0, sheetBg), Color.FromArgb(195, sheetBg), Color.FromArgb(255, sheetBg) };
            lg.InterpolationColors = cb;
            g.FillRectangle(lg, scrimR);
        }
    }

    void PaintQueueContent(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        Color bgCol = DockedMode ? Theme.Surface : Theme.PlayerBgColor;
        Color surfaceHighCol = DockedMode ? Theme.SurfaceContainerHighest : Theme.PlayerSurfaceHighColor;
        Color accentCol = Theme.Accent;
        Color onAccentCol = Theme.OnAccent;

        if (DockedMode)
        {
            g.Clear(Theme.SurfaceContainer);
            RectangleF cardF = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (SolidBrush cb = new SolidBrush(Theme.Surface))
                Gfx.FillRoundF(g, cardF, Dimensions.DpF(16f), cb);
            using (GraphicsPath gp = Gfx.RoundF(cardF, Dimensions.DpF(16f)))
            using (Pen bp = new Pen(Color.FromArgb(75, Theme.OutlineVariant), 1f))
                g.DrawPath(bp, gp);
        }
        else
        {
            g.Clear(bgCol);
            RectangleF sheetRf = new RectangleF(0f, 0f, Width, Height);
            M3BottomSheets.DrawSheetContainer(g, sheetRf, false);
            M3BottomSheets.DrawDragHandle(g, sheetRf, Dimensions.DpF(8f));
        }

        int padX, maxW, cx, topY, hdrH, secY;
        bool inSelection, showVoteToggle;
        List<ListenTogetherSuggestion> sugs;
        ComputeQueueChromeLayout(out padX, out maxW, out cx, out topY, out hdrH, out secY, out inSelection, out sugs, out showVoteToggle);
        PaintQueueTopChrome(g, maxW, cx, topY, hdrH, secY, inSelection, sugs, showVoteToggle);

        // 4. Queue Rows List OR Vote Tab List
        voteHits.Clear();
        rowRects.Clear();
        rowCheckRects.Clear();
        rowMoreRects.Clear();
        rowDragRects.Clear();

        if (voteTabActive)
        {
            int sc = sugs != null ? sugs.Count : 0;
            if (sc == 0)
            {
                maxScrollY = 0;
                Anim.ResetScroll(this, "qscroll", ref scrollY, ref scrollTarget);
                int midY = rListArea.Y + Math.Max(16, (rListArea.Height - Dimensions.Dp(44)) / 2);
                Txt.Draw(g, "No voted songs yet", RowTitleFont, Theme.Muted,
                    new RectangleF(rListArea.X, midY, rListArea.Width, Dimensions.Dp(22)), 1);
                Txt.Draw(g, "Tap Vote on any song to suggest what plays next", RowSubFont, Theme.Muted,
                    new RectangleF(rListArea.X, midY + Dimensions.Dp(24), rListArea.Width, Dimensions.Dp(18)), 1);
            }
            else
            {
                int rowH = QueueRowH();
                int stride = QueueRowStride();
                int totalH = sc * stride + QueueBottomScrollPad();
                maxScrollY = Math.Max(0, totalH - rListArea.Height);
                Anim.ClampScroll(this, "qscroll", ref scrollY, ref scrollTarget, maxScrollY);

                GraphicsState voteClipState = g.Save();
                g.SetClip(rListArea, CombineMode.Intersect);

                int artSz = Dimensions.Dp(44);
                float rowRad = Dimensions.DpF(12f);
                float artRad = Dimensions.DpF(6f);
                int vPillH = Dimensions.Dp(26);
                int pGap = Dimensions.Dp(5);

                for (int i = 0; i < sc; i++)
                {
                    ListenTogetherSuggestion sug = sugs[i];
                    int ry = rListArea.Y + i * stride - scrollY;
                    Rectangle rr = new Rectangle(rListArea.X, ry, rListArea.Width, rowH);
                    if (ry + rowH < rListArea.Y - 20 || ry > rListArea.Bottom + 20) continue;

                    RectangleF rrF = new RectangleF(rr.X, rr.Y, rr.Width, rr.Height);
                    using (SolidBrush rb = new SolidBrush(Theme.SurfaceContainer))
                        Gfx.FillRoundF(g, rrF, rowRad, rb);

                    int voteTextX = rr.X + Dimensions.Dp(14);
                    if (!ArtLoader.DisableImages)
                    {
                        Rectangle artR = new Rectangle(rr.X + Dimensions.Dp(10), rr.Y + (rowH - artSz) / 2, artSz, artSz);
                        RectangleF artRf = new RectangleF(artR.X, artR.Y, artR.Width, artR.Height);
                        string srcKey = !string.IsNullOrEmpty(sug.TrackId) ? ("yt:" + sug.TrackId) : "";
                        Bitmap thumb = !string.IsNullOrEmpty(srcKey) ? ArtLoader.GetThumb(srcKey) : null;
                        if (thumb != null)
                        {
                            Gfx.DrawRoundImage(g, thumb, artR, (int)artRad);
                        }
                        else
                        {
                            using (SolidBrush ab = new SolidBrush(surfaceHighCol))
                                Gfx.FillRoundF(g, artRf, artRad, ab);
                            float noteIco = Dimensions.DpF(20f);
                            Ico.Draw(g, IK.Note, new RectangleF(artR.X + (artSz - noteIco) * 0.5f, artR.Y + (artSz - noteIco) * 0.5f, noteIco, noteIco), Theme.Muted);
                        }
                        voteTextX = artR.Right + Dimensions.Dp(12);
                    }

                    int rightEdge = rr.Right - Dimensions.Dp(10);
                    int btnY = rr.Y + (rowH - vPillH) / 2;
                    if (ListenTogetherService.IsHost)
                    {
                        int rejW = Dimensions.Dp(26);
                        int nxtW = Dimensions.Dp(46);
                        int plyW = Dimensions.Dp(46);
                        Rectangle rRej = new Rectangle(rightEdge - rejW, btnY, rejW, vPillH);
                        Rectangle rNxt = new Rectangle(rRej.X - pGap - nxtW, btnY, nxtW, vPillH);
                        Rectangle rPly = new Rectangle(rNxt.X - pGap - plyW, btnY, plyW, vPillH);

                        int plyIdx = voteHits.Count;
                        voteHits.Add(new VoteHit { Rect = rPly, Kind = "play", Sug = sug });
                        M3Buttons.DrawButton(g, rPly, "Play", PillBtnFont, null, false,
                            accentCol, onAccentCol, Color.Transparent, -1f, 0f, hoverVoteHit == plyIdx ? 1f : 0f, 0f, true, false);

                        int nxtIdx = voteHits.Count;
                        voteHits.Add(new VoteHit { Rect = rNxt, Kind = "next", Sug = sug });
                        M3Buttons.DrawButton(g, rNxt, "Next", PillBtnFont, null, false,
                            Theme.SurfaceContainerHigh, Theme.Text, Theme.OutlineVariant, -1f, 0f, hoverVoteHit == nxtIdx ? 1f : 0f, 0f, true, false);

                        int rejIdx = voteHits.Count;
                        voteHits.Add(new VoteHit { Rect = rRej, Kind = "reject", Sug = sug });
                        M3Buttons.DrawButton(g, rRej, "\u00d7", PillBtnFont, null, false,
                            Theme.ErrorContainer, Theme.OnErrorContainer, Color.Transparent, -1f, 0f, hoverVoteHit == rejIdx ? 1f : 0f, 0f, true, false);

                        rightEdge = rPly.X - Dimensions.Dp(8);
                    }
                    else
                    {
                        int waitW = Dimensions.Dp(62);
                        Rectangle rWait = new Rectangle(rightEdge - waitW, btnY, waitW, vPillH);
                        M3Buttons.DrawButton(g, rWait, "Waiting", PillBtnFont, null, false,
                            Theme.SecondaryContainer, Theme.OnSecondaryContainer, Color.Transparent, -1f, 0f, 0f, 0f, true, false);
                        rightEdge = rWait.X - Dimensions.Dp(8);
                    }

                    int textX = voteTextX;
                    int textW = Math.Max(40, rightEdge - textX);
                    string sTitle = string.IsNullOrEmpty(sug.Title) ? sug.TrackId : sug.Title;
                    string artistTxt = string.IsNullOrEmpty(sug.Artist) ? "Unknown Artist" : sug.Artist;
                    string subText;
                    if (ListenTogetherService.IsHost)
                    {
                        int effReq = ListenTogetherService.EffectiveVotesRequired;
                        string reqTarget = effReq > 0 ? ("/" + effReq) : "";
                        subText = artistTxt + " \u2022 " + sug.SuggestedBy + " (" + sug.VoteCount + reqTarget + " vote" + (sug.VoteCount == 1 ? "" : "s") + ")";
                    }
                    else
                    {
                        subText = artistTxt + " \u2022 Waiting host approval";
                    }
                    Txt.DrawExact(g, sTitle, RowTitleFont, Theme.Text, new RectangleF(textX, rr.Y + Dimensions.Dp(8), textW, Dimensions.Dp(21)), 0);
                    Txt.DrawExact(g, subText, RowSubFont, Theme.Muted, new RectangleF(textX, rr.Y + Dimensions.Dp(29), textW, Dimensions.Dp(18)), 0);
                }

                g.Restore(voteClipState);
            }
        }
        else if (visibleIndices.Count == 0)
        {
            Txt.Draw(g, "No tracks in this view.", RowTitleFont, Theme.Muted, rListArea, 1);
            maxScrollY = 0;
            Anim.ResetScroll(this, "qscroll", ref scrollY, ref scrollTarget);
        }
        else
        {
            int rowH = QueueRowH();
            int stride = QueueRowStride();
            int divVisIdx = AutoplayDividerVisIndex(inSelection);
            int divH = AutoplayDividerHeight(inSelection);
            int totalH = visibleIndices.Count * stride + divH + QueueBottomScrollPad();
            maxScrollY = Math.Max(0, totalH - rListArea.Height);
            Anim.ClampScroll(this, "qscroll", ref scrollY, ref scrollTarget, maxScrollY);

            GraphicsState listClipState = g.Save();
            g.SetClip(rListArea, CombineMode.Intersect);

            rAutoplayFilterBtn = Rectangle.Empty;
            rAutoplayRefreshBtn = Rectangle.Empty;

            bool canDrag = !Locked && FilterMode == 0 && !inSelection;
            for (int vi = 0; vi < visibleIndices.Count; vi++)
            {
                if (dragFromVisIdx == vi)
                {
                    rowRects.Add(Rectangle.Empty);
                    rowCheckRects.Add(Rectangle.Empty);
                    rowMoreRects.Add(Rectangle.Empty);
                    rowDragRects.Add(Rectangle.Empty);
                    continue;
                }
                int qi = visibleIndices[vi];
                Track t = allTracks[qi];
                int ry = QueueItemTopY(vi, stride, divVisIdx, divH);

                Rectangle rr = new Rectangle(rListArea.X, ry, rListArea.Width, rowH);
                rowRects.Add(rr);

                if (ry + rowH < rListArea.Y - 20 || ry > rListArea.Bottom + 20)
                {
                    rowCheckRects.Add(Rectangle.Empty);
                    rowMoreRects.Add(Rectangle.Empty);
                    rowDragRects.Add(Rectangle.Empty);
                    continue;
                }

                Rectangle chkR, dragR, artR, moreR;
                ComputeQueueRowHitRects(rr, inSelection, canDrag, out chkR, out dragR, out artR, out moreR);
                rowCheckRects.Add(chkR);
                rowDragRects.Add(dragR);
                rowMoreRects.Add(moreR);

                bool isCur = (qi == CurrentIndex) || (Current != null && t.Src == Current.Src && CurrentIndex < 0);
                bool isSel = selectedIndices.Contains(qi);
                bool isHot = vi == hoverRow;
                bool isHotMore = vi == hoverMoreRow;
                PaintQueueTrackRowAt(g, vi, t, rr, inSelection, canDrag, isCur, isSel, isHot, isHotMore, chkR, dragR, artR, moreR);
            }

            if (divVisIdx >= 0 && divH > 0)
            {
                int dy = rListArea.Y + divVisIdx * stride - scrollY;
                if (dy + divH >= rListArea.Y && dy <= rListArea.Bottom)
                {
                    rAutoplayFilterBtn = ComputeAutoplayFilterBtnRect(rListArea.X, dy, rListArea.Width, divH);
                    rAutoplayRefreshBtn = ComputeAutoplayRefreshBtnRect(rListArea.X, dy, rListArea.Width, divH, rAutoplayFilterBtn);
                    PaintAutoplayDivider(g, rListArea.X, dy, rListArea.Width, divH);
                }
            }

            if (IsDragTargetEffective(divVisIdx))
            {
                int iy;
                if (divVisIdx >= 0 && divH > 0 && dragTargetVisIdx == divVisIdx)
                    iy = dragTargetAboveAutoplay ? (rListArea.Y + divVisIdx * stride - scrollY) : (rListArea.Y + divVisIdx * stride + divH - scrollY);
                else if (divVisIdx >= 0 && divH > 0 && dragTargetVisIdx > divVisIdx)
                    iy = rListArea.Y + dragTargetVisIdx * stride + divH - scrollY;
                else
                    iy = rListArea.Y + dragTargetVisIdx * stride - scrollY;
                using (Pen ip = new Pen(accentCol, 2.5f))
                    g.DrawLine(ip, rListArea.X + Dimensions.Dp(12), iy, rListArea.Right - Dimensions.Dp(12), iy);
            }

            // Paint lifted dragged row last so it always floats on top of rows, divider, and insertion line.
            if (dragFromVisIdx >= 0 && dragFromVisIdx < visibleIndices.Count)
            {
                int dqi = visibleIndices[dragFromVisIdx];
                Track dt = allTracks[dqi];
                int dry = dragCurY - rowH / 2;
                Rectangle drr = new Rectangle(rListArea.X, dry, rListArea.Width, rowH);
                Rectangle dChk, dDrag, dArt, dMore;
                ComputeQueueRowHitRects(drr, inSelection, canDrag, out dChk, out dDrag, out dArt, out dMore);
                bool dIsCur = (dqi == CurrentIndex) || (Current != null && dt.Src == Current.Src && CurrentIndex < 0);
                PaintQueueTrackRowAt(g, dragFromVisIdx, dt, drr, inSelection, canDrag, dIsCur, selectedIndices.Contains(dqi), true, false, dChk, dDrag, dArt, dMore);
                using (Pen dp = new Pen(Color.FromArgb(145, accentCol), 1.2f))
                    Gfx.DrawRoundOutline(g, drr, dIsCur ? (drr.Height * 0.5f) : Dimensions.DpF(12f), dp);
            }

            g.Restore(listClipState);
        }

        if (!DockedMode)
            PaintQueueBottomGradientScrim(g);
        PaintQueueBottomToolbar(g, inSelection);
    }
}
