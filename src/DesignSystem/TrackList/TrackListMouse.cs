using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

partial class TrackList
{
    void CancelHold()
    {
        holdArmed = false;
        if (holdTimer != null) holdTimer.Stop();
    }

    void OnHoldTimerTick(object sender, EventArgs e)
    {
        if (holdTimer != null) holdTimer.Stop();
        if (!holdArmed) return;
        holdArmed = false;
        if (dragHoriz || touchDraggingY) return;
        int idx = holdRowIdx;
        Point pt = holdPt;
        if (idx < 0 || idx >= Rows.Count) return;
        if (TriggerContextAt(idx, pt))
            holdFired = true;
    }

    bool TriggerContextAt(int idx, Point pt)
    {
        if (idx < 0 || idx >= Rows.Count) return false;
        Row r = Rows[idx];
        if (r.IsCardShelf || r.IsCardGrid)
        {
            if (CardContextRequested != null && r.Cards != null)
            {
                for (int k = 0; k < r.Cards.Count; k++)
                {
                    if (r.Cards[k].Bounds.Contains(pt))
                    {
                        CardContextRequested(r.Cards[k]);
                        return true;
                    }
                }
            }
            return false;
        }
        if (r.IsSpeedDial)
        {
            if (SpeedDialContextRequested != null)
            {
                if (r.SpeedDialArtistBounds != null && r.SpeedDialArtists != null)
                {
                    for (int k = 0; k < r.SpeedDialArtistBounds.Length && k < r.SpeedDialArtists.Count; k++)
                    {
                        if (r.SpeedDialArtistBounds[k].Contains(pt))
                        {
                            SpeedDialContextRequested(null, r.SpeedDialArtists[k]);
                            return true;
                        }
                    }
                }
                if (r.SpeedDialBounds != null && r.SpeedDialTracks != null)
                {
                    for (int k = 0; k < r.SpeedDialBounds.Length && k < r.SpeedDialTracks.Count; k++)
                    {
                        if (r.SpeedDialBounds[k].Contains(pt))
                        {
                            SpeedDialContextRequested(r.SpeedDialTracks[k], null);
                            return true;
                        }
                    }
                }
            }
            return false;
        }
        if (r.IsQuickPicksGrid)
        {
            if (r.QuickPickMoreClicked != null && r.QuickPickBounds != null && r.QuickPickTracks != null)
            {
                for (int k = 0; k < r.QuickPickBounds.Length && k < r.QuickPickTracks.Count; k++)
                {
                    if (r.QuickPickBounds[k].Contains(pt))
                    {
                        r.QuickPickMoreClicked(r.QuickPickTracks[k], PointToScreen(pt));
                        return true;
                    }
                }
            }
            return false;
        }
        if (r.IsAutoPlaylistRow && r.AutoPlaylists != null)
        {
            for (int k = 0; k < r.AutoPlaylists.Count; k++)
            {
                AutoPlaylistCard apc = r.AutoPlaylists[k];
                if (apc != null && apc.Bounds.Contains(pt) && apc.OnMoreClick != null)
                {
                    apc.OnMoreClick(PointToScreen(pt));
                    return true;
                }
            }
            return false;
        }
        if (r.IsYTItem && r.YTItem != null)
        {
            if (r.Tag is ShelfCard && CardContextRequested != null) { CardContextRequested((ShelfCard)r.Tag); return true; }
            if (YTItemContextRequested != null) { YTItemContextRequested(r.YTItem); return true; }
            if (ContextRequested != null) { ContextRequested(idx, pt); return true; }
            return false;
        }
        if (r.IsAlbumHeader)
        {
            return false;
        }
        if (r.Banner && r.Hero)
        {
            if (HeroMenuClicked != null) { HeroMenuClicked(pt); return true; }
            return false;
        }
        if (r.T != null || r.IsHeader)
        {
            if (ContextRequested != null) { ContextRequested(idx, pt); return true; }
        }
        return false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        lastMouse = e.Location;
        if (dragReorder && dragReorderRow >= 0 && dragReorderRow < Rows.Count)
        {
            dragReorderMouseY = e.Y;
            int viewBot = Math.Max(48, Height - bottomContentPad);
            if (e.Y < 32 && scroll > 0)
            {
                scroll = Math.Max(0, scroll - Math.Max(4, (32 - e.Y) / 3));
                ClampScroll();
            }
            else if (e.Y > viewBot - 32 && contentH > Height)
            {
                int maxS = Math.Max(0, contentH - Height);
                scroll = Math.Min(maxS, scroll + Math.Max(4, (e.Y - (viewBot - 32)) / 3));
                ClampScroll();
            }
            PerformLiveReorderStep(e.Y);
            Cursor = AppCursors.Grabbing;
            Invalidate();
            NotifyViewDirty();
            return;
        }
        if (dragReorderPendingRow >= 0 && e.Button == MouseButtons.Left && ReorderMode && !QueueMode)
        {
            if (Math.Abs(e.Y - downPt.Y) > 6 && dragReorderPendingRow < Rows.Count && Rows[dragReorderPendingRow].T != null)
            {
                CancelHold();
                dragReorder = true;
                dragReorderRow = dragReorderPendingRow;
                dragReorderPendingRow = -1;
                dragReorderMouseY = e.Y;
                dragReorderMoved = false;
                Capture = true;
                downKind = 2;
                Cursor = AppCursors.Grabbing;
                Invalidate();
                return;
            }
        }
        if (e.Button == MouseButtons.Left && downKind == 5 && heroPressedBtn >= 0)
        {
            RectangleF hit = heroActionRectsF[heroPressedBtn];
            hit.Inflate(14f, 14f);
            bool ins = hit.Contains(e.Location);
            if (ins != heroPressInside)
            {
                heroPressInside = ins;
                UpdateTimer();
                Invalidate();
            }
            return;
        }
        if (e.Button == MouseButtons.Left && downKind == 29 && statsPeriodPressedIdx >= 0 && !dragHoriz &&
            downIdx >= 0 && downIdx < Rows.Count && Rows[downIdx].ChipBounds != null && statsPeriodPressedIdx < Rows[downIdx].ChipBounds.Length)
        {
            Rectangle hit = Rows[downIdx].ChipBounds[statsPeriodPressedIdx];
            hit.Inflate(8, 8);
            bool ins = !hit.IsEmpty && hit.Contains(e.Location);
            if (ins != statsPeriodPressInside)
            {
                statsPeriodPressInside = ins;
                UpdateTimer();
                InvalidateRowBounds(downIdx);
            }
        }
        if (holdArmed && (Math.Abs(e.X - holdPt.X) > 8 || Math.Abs(e.Y - holdPt.Y) > 8))
            CancelHold();
        if (e.Button == MouseButtons.Left && downIdx >= 0 && downIdx < Rows.Count)
        {
            Row hr = Rows[downIdx];
            if (CanHorizScrollRow(hr))
            {
                int dx = e.X - downPt.X;
                int dy = e.Y - downPt.Y;
                if (!dragHoriz && Math.Abs(dx) > 6 && Math.Abs(dx) > Math.Abs(dy))
                {
                    dragHoriz = true;
                    dragHorizRow = downIdx;
                    if (hr.IsStatsPeriodBar)
                    {
                        statsPeriodPressedIdx = -1;
                        statsPeriodPressInside = false;
                        UpdateTimer();
                    }
                    dragHorizAnchorX = e.X;
                    dragStartScrollX = hr.ScrollX;
                    dragStartPagePos = hr.AnimPagePos;
                    dragHorizVelX = 0f;
                    dragHorizLastMoveMs = sw.Elapsed.TotalMilliseconds;
                    hr.HorizAnimMode = 0;
                    hr.ScrollXVel = 0f;
                    hr.TargetScrollX = hr.ScrollX;
                    lastDragPaintMs = 0.0;
                    pendingHorizDirtyRow = -1;
                    Anim.Cancel(Anim.K(hr, "cpage"));
                    cpageAnimating = false;
                    Capture = true;
                    Cursor = AppCursors.Grabbing;
                }
                if (dragHoriz && dragHorizRow == downIdx)
                {
                    int dragDx = e.X - dragHorizAnchorX;
                    float prevScrollXForVel = hr.ScrollX;
                    bool changed = false;
                    if (hr.IsChipRow || hr.IsStatsPeriodBar || hr.IsCardShelf || hr.IsMoodGrid || (hr.IsStatsChart && hr.ChartMode == 0))
                    {
                        float prevScrollX = hr.ScrollX;
                        float newScrollX = Math.Max(0f, Math.Min(hr.MaxScrollX, dragStartScrollX - dragDx));
                        if (Math.Abs(newScrollX - prevScrollX) >= 0.01f)
                        {
                            hr.ScrollX = newScrollX;
                            changed = true;
                        }
                    }
                    else
                    {
                        int stride = Math.Max(180, hr.PageStride > 0 ? hr.PageStride : (Width - BarW() - 28));
                        int maxP = Math.Max(1, hr.PageCount);
                        float prevPos = hr.AnimPagePos;
                        float newPos = dragStartPagePos - (float)dragDx / stride;
                        newPos = Math.Max(0f, Math.Min(maxP - 1f, newPos));
                        if (Math.Abs(newPos - prevPos) >= 0.0002f)
                        {
                            hr.AnimPagePos = newPos;
                            hr.ScrollX = newPos * stride;
                            changed = true;
                        }
                    }
                    if (changed)
                    {
                        double nowVelMs = sw.Elapsed.TotalMilliseconds;
                        double dtMs = nowVelMs - dragHorizLastMoveMs;
                        if (dtMs >= 1.0 && dtMs <= 120.0)
                        {
                            float instVel = (float)((hr.ScrollX - prevScrollXForVel) / (dtMs / 1000.0));
                            dragHorizVelX = dragHorizVelX * 0.55f + instVel * 0.45f;
                        }
                        dragHorizLastMoveMs = nowVelMs;
                        hr.TargetScrollX = hr.ScrollX;
                        Anim.Boost(450);
                        double nowMs;
                        if (IsCarouselDragPaintDue(out nowMs))
                        {
                            pendingHorizDirtyRow = -1;
                            lastDragPaintMs = nowMs;
                            bool overlapsBar = InvalidateCarouselRow(downIdx);
                            Update();
                            if (overlapsBar && ViewFlush != null) ViewFlush();
                        }
                        else
                        {
                            pendingHorizDirtyRow = downIdx;
                            Anim.Wake();
                        }
                    }
                    else
                    {
                        dragHorizVelX = 0f;
                    }
                    Anim.PumpIfDue();
                    return;
                }
            }
            else if (CanSwipeSongRow(downIdx) && !touchDraggingY)
            {
                int dxSw = e.X - downPt.X;
                int dySw = e.Y - downPt.Y;
                if (!swipeRowDragging && Math.Abs(dxSw) > Dimensions.Dp(12) && Math.Abs(dxSw) > Math.Abs(dySw) * 1.35f)
                {
                    dragVertPending = false;
                    CancelHold();
                    Anim.Cancel(Anim.K(this, "rowswipe"));
                    swipeRowDragging = true;
                    swipeRowIdx = downIdx;
                    swipeRowAnchorX = e.X;
                    Capture = true;
                }
                if (swipeRowDragging && swipeRowIdx == downIdx)
                {
                    float maxSw = Dimensions.DpF(88f);
                    swipeRowOffset = Math.Max(-maxSw, Math.Min(maxSw, e.X - swipeRowAnchorX));
                    Invalidate();
                    return;
                }
            }
        }
        if (!dragHoriz && !dragReorder && dragVertPending && e.Button == MouseButtons.Left && contentH > Height)
        {
            int dyTotal = e.Y - downPt.Y;
            int dxTotal = e.X - downPt.X;
            int vThresh = Math.Max(6, Dimensions.Dp(6));
            if (!touchDraggingY && Math.Abs(dyTotal) > vThresh && Math.Abs(dyTotal) >= Math.Abs(dxTotal))
            {
                touchDraggingY = true;
                isScrolling = true;
                scrollAnimating = false;
                touchFlingVelY = 0f;
                CancelHold();
                downKind = 2;
                dragVertAnchorY = e.Y;
                dragVertStartScroll = scroll;
                dragVertVelY = 0f;
                dragVertLastMoveMs = sw.Elapsed.TotalMilliseconds;
                Capture = true;
                Cursor = AppCursors.Default;
                SetHover(-1);
            }
            if (touchDraggingY)
            {
                int maxS = Math.Max(0, contentH - Height);
                int prevS = scroll;
                int nextS = Math.Max(0, Math.Min(maxS, dragVertStartScroll - (e.Y - dragVertAnchorY)));
                double nowVelMs = sw.Elapsed.TotalMilliseconds;
                double dtMs = nowVelMs - dragVertLastMoveMs;
                if (dtMs >= 1.0 && dtMs <= 120.0)
                {
                    float instVel = (float)((nextS - prevS) / (dtMs / 1000.0));
                    dragVertVelY = dragVertVelY * 0.55f + instVel * 0.45f;
                }
                else if (nextS == prevS)
                {
                    dragVertVelY = 0f;
                }
                dragVertLastMoveMs = nowVelMs;
                Cursor = AppCursors.Default;
                if (nextS != prevS)
                {
                    scroll = nextS;
                    scrollF = nextS;
                    scrollTarget = nextS;
                    Anim.Boost(450);
                    UpdateTimer();
                    double nowMs;
                    if (IsDragPaintDue(out nowMs))
                    {
                        pendingDragBarDirty = false;
                        lastDragPaintMs = nowMs;
                        Invalidate();
                        NotifyViewDirty();
                        Update();
                        if (ViewFlush != null) ViewFlush();
                    }
                    else
                    {
                        pendingDragBarDirty = true;
                        Anim.Wake();
                    }
                }
                Anim.PumpIfDue();
                return;
            }
        }
        if (!IsScrolling) UpdateHover(e.Location);
        base.OnMouseMove(e);
    }

    void InvalidateRowBounds(int idx)
    {
        if (idx < 0 || idx >= Rows.Count || tops == null || idx + 1 >= tops.Length) return;
        int ry = tops[idx] - scroll;
        int rh = tops[idx + 1] - tops[idx];
        if (ry + rh >= 0 && ry < Height)
            Invalidate(new Rectangle(0, Math.Max(0, ry), Width, Math.Min(Height - Math.Max(0, ry), rh + 2)));
    }

    void PopHeart(int idx)
    {
        popIdx = idx;
        int ver = rowsVer;
        Anim.Run(Anim.K(this, "pop"), 0f, 1f, 380, Anim.Linear,
            delegate(float v) { popT = v; if (ver == rowsVer) InvalidateRowBounds(idx); },
            delegate { popIdx = -1; if (ver == rowsVer) InvalidateRowBounds(idx); else Invalidate(); });
    }

    void StartRipple(int idx, int x, int y)
    {
        Ripple r = new Ripple();
        r.Idx = idx;
        r.X = x;
        r.Y = y - (tops[idx] - scroll);
        ripples.Add(r);
        int ver = rowsVer;
        int lastQ = -1;
        Anim.Run(Anim.K(r, "rip"), 0f, 1f, 380, Anim.Out,
            delegate(float v)
            {
                r.T = v;
                int q = (int)Math.Round(v * 12f);
                if (q != lastQ)
                {
                    lastQ = q;
                    if (ver == rowsVer) InvalidateRowBounds(idx);
                }
            },
            delegate { ripples.Remove(r); if (ver == rowsVer) InvalidateRowBounds(idx); else Invalidate(); });
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        CancelHold();
        holdFired = false;
        if (e.Button == MouseButtons.Left)
        {
            if (Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero)
            {
                if (heroBackRect.Contains(e.Location))
                {
                    if (HeroBackClicked != null) HeroBackClicked();
                    return;
                }
                if (heroMoreRect.Y < GetHeroTopBarHeight() && heroMoreRect.Contains(e.Location))
                {
                    if (HeroMenuClicked != null) HeroMenuClicked(new Point(heroMoreRect.Left, heroMoreRect.Bottom + 4));
                    return;
                }
            }
            if (ShowLibraryFab && !fabLibraryRect.IsEmpty && fabLibraryRect.Contains(e.Location))
            {
                fabLibraryPressed = true;
                Invalidate(Rectangle.Inflate(fabLibraryRect, 4, 4));
                return;
            }
            if (ShowRecognitionFab && fabRecognitionRect.Contains(e.Location))
            {
                if (RecognitionFabClicked != null) RecognitionFabClicked();
                return;
            }
            if (ShowShuffleFab && fabShuffleRect.Contains(e.Location))
            {
                if (ShuffleFabClicked != null) ShuffleFabClicked();
                return;
            }
            int idx = IndexAt(e.Y + scroll);
            downIdx = idx;
            downPt = e.Location;
            downKind = 0;
            dragHoriz = false;
            dragHorizRow = -1;
            bool stopFastFling = Math.Abs(touchFlingVelY) > 180f;
            touchFlingVelY = 0f;
            scrollAnimating = false;
            dragVertPending = !ReorderMode && contentH > Height;
            touchDraggingY = false;
            dragVertAnchorY = e.Y;
            dragVertStartScroll = scroll;
            dragVertVelY = 0f;
            dragVertLastMoveMs = sw.Elapsed.TotalMilliseconds;
            if (idx >= 0)
            {
                sel = idx;
                Row curR = Rows[idx];
                curR.HorizAnimMode = 0;
                curR.ScrollXVel = 0f;
                curR.TargetScrollX = curR.ScrollX;
                dragStartScrollX = curR.ScrollX;
                dragStartPagePos = curR.AnimPagePos;
                dragStartPage = curR.PageIndex;
                dragHorizAnchorX = e.X;
                dragHorizVelX = 0f;
                dragHorizLastMoveMs = 0.0;
                if (curR.DotBounds != null)
                {
                    for (int d = 0; d < curR.DotBounds.Length; d++)
                    {
                        if (curR.DotBounds[d].Contains(e.Location))
                        {
                            AnimateCarouselToPage(curR, d);
                            downKind = 2;
                            return;
                        }
                    }
                }
                if (Rows[idx].Banner && Rows[idx].Hero)
                {
                    if (!Rows[idx].IsHeroLoading)
                    {
                        for (int k = 0; k < 4; k++)
                        {
                            if (!heroActionRectsF[k].IsEmpty && heroActionRectsF[k].Contains(e.Location))
                            {
                                downKind = 5;
                                heroPressedBtn = k;
                                heroLastPressedBtn = k;
                                heroPressInside = true;
                                Capture = true;
                                UpdateTimer();
                                Invalidate();
                                return;
                            }
                        }
                        if (!heroMoreRect.IsEmpty && heroMoreRect.Contains(e.Location))
                        {
                            downKind = 2;
                            if (HeroMenuClicked != null) HeroMenuClicked(new Point(heroMoreRect.Left, heroMoreRect.Bottom + 4));
                            return;
                        }
                        if (!heroUnblockRect.IsEmpty && heroUnblockRect.Contains(e.Location))
                        {
                            downKind = 20;
                            Invalidate();
                            return;
                        }
                    }
                }
                if (Rows[idx].Banner && Rows[idx].Link) downKind = 3;
                else if (Rows[idx].IsStatsHero && Rows[idx].StatsShuffleBounds.Contains(e.Location)) downKind = 27;
                else if (Rows[idx].IsStatsPeriodBar)
                {
                    downKind = 29;
                    statsPeriodPressedIdx = -1;
                    statsPeriodPressInside = false;
                    Row spR = Rows[idx];
                    if (spR.ChipBounds != null)
                    {
                        int lim = Math.Min(StatsPeriodMax, spR.ChipBounds.Length);
                        for (int k = 0; k < lim; k++)
                        {
                            if (!spR.ChipBounds[k].IsEmpty && spR.ChipBounds[k].Contains(e.Location))
                            {
                                statsPeriodPressedIdx = k;
                                statsPeriodLastPressedIdx = k;
                                statsPeriodPressInside = true;
                                UpdateTimer();
                                break;
                            }
                        }
                    }
                    if (statsPeriodPressedIdx < 0)
                    {
                        statsPeriodLastPressedIdx = -1;
                        statsPeriodPressHoldUntil = 0;
                    }
                }
                else if (Rows[idx].IsStatsChart) downKind = 28;
                else if (Rows[idx].IsButton) downKind = 4;
                else if (Rows[idx].IsCardShelf || Rows[idx].IsCardGrid) downKind = 6;
                else if (Rows[idx].IsChipRow) downKind = 7;
                else if (Rows[idx].IsSpeedDial) downKind = 8;
                else if (Rows[idx].IsMoodGrid) downKind = 10;
                else if (Rows[idx].IsAutoPlaylistRow) downKind = 11;
                else if (Rows[idx].IsQuickPicksGrid) downKind = 12;
                else if (Rows[idx].IsHeader && Rows[idx].PlayAllClicked != null && Rows[idx].PlayAllBounds.Contains(e.Location)) downKind = 13;
                else if (Rows[idx].IsHeader && Rows[idx].HeaderClearClicked != null && Rows[idx].HeaderClearBounds.Contains(e.Location)) downKind = 26;
                else if (Rows[idx].IsHeader && Rows[idx].HeaderClicked != null) downKind = 17;
                else if (Rows[idx].IsSearchSuggestion) downKind = 14;
                else if (Rows[idx].IsYTItem)
                {
                    downKind = 15;
                    if (!MoreRect(idx).Contains(e.Location))
                        StartRipple(idx, e.X, e.Y);
                }
                else if (Rows[idx].IsTopResult) downKind = 21;
                else if (Rows[idx].IsLatestRelease) downKind = 19;
                else if (Rows[idx].IsAboutRow && Rows[idx].AboutCardBounds.Contains(e.Location)) downKind = 16;
                else if (Rows[idx].IsAlbumHeader) downKind = 18;
                else if (Rows[idx].IsSectionActions) downKind = 23;
                else if (Rows[idx].IsLibraryToolbar) downKind = 24;
                else if (Rows[idx].IsCollectionHeader) downKind = 25;
                else if (Rows[idx].T != null)
                {
                    if (MoreRect(idx).Contains(e.Location))
                    {
                        downKind = 2;
                        Rectangle mr = MoreRect(idx);
                        if (MoreClicked != null) MoreClicked(idx, new Point(mr.X + mr.Width / 2, mr.Y + mr.Height));
                    }
                    else if (ReorderMode && !QueueMode && e.X < GetRowArtX(idx) + Dimensions.Dp(4))
                    {
                        dragReorder = true;
                        dragReorderRow = idx;
                        dragReorderPendingRow = -1;
                        dragReorderGrabOffY = e.Y - (tops[idx] - scroll);
                        dragReorderMouseY = e.Y;
                        dragReorderMoved = false;
                        Capture = true;
                        downKind = 2;
                        Cursor = AppCursors.Grabbing;
                        Invalidate();
                        return;
                    }
                    else if (ReorderMode && !QueueMode)
                    {
                        dragReorderPendingRow = idx;
                        dragReorderGrabOffY = e.Y - (tops[idx] - scroll);
                    }
                    else if (HeartRect(idx).Contains(e.Location))
                    {
                        downKind = 2;
                        PopHeart(idx);
                        if (HeartClicked != null) HeartClicked(idx);
                    }
                    else
                    {
                        float dummyEnd;
                        ArtistHit hitTok;
                        if (HitArtistHitList(ArtistHitsForRow(idx, out dummyEnd), e.Location, out hitTok) >= 0)
                        {
                            downKind = 1;
                            downArtistHit = hitTok;
                        }
                        else StartRipple(idx, e.X, e.Y);
                    }
                }
                if (stopFastFling) downKind = 2;
                if (downKind == 27 || downKind == 29) InvalidateRowBounds(idx);
                else if (downKind != 28) Invalidate();
                if (!ReorderMode && downKind != 2 && downKind != 5 && downKind != 7 && downKind != 14 && downKind != 27 && downKind != 28 && downKind != 29)
                {
                    holdRowIdx = idx;
                    holdPt = e.Location;
                    holdArmed = true;
                    holdTimer.Stop();
                    holdTimer.Start();
                }
            }
        }
        else if (e.Button == MouseButtons.Right)
        {
            int idx = IndexAt(e.Y + scroll);
            if (idx >= 0)
            {
                sel = idx;
                Invalidate();
                TriggerContextAt(idx, e.Location);
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int idx = IndexAt(e.Y + scroll);
            if (idx >= 0 && Rows[idx].IsHeader && Activated != null) Activated(idx);
        }
        base.OnMouseDoubleClick(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Enter ||
            keyData == Keys.PageUp || keyData == Keys.PageDown) return true;
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Down) MoveSel(1);
        else if (e.KeyCode == Keys.Up) MoveSel(-1);
        else if (e.KeyCode == Keys.Enter) { if (sel >= 0 && Activated != null) Activated(sel); }
        else if (e.KeyCode == Keys.PageDown) SmoothTo(scrollTarget + (int)(Height * 0.9));
        else if (e.KeyCode == Keys.PageUp) SmoothTo(scrollTarget - (int)(Height * 0.9));
        base.OnKeyDown(e);
    }

    void MoveSel(int d)
    {
        int i = sel;
        do { i += d; } while (i >= 0 && i < Rows.Count && Rows[i].IsHeader);
        if (i < 0 || i >= Rows.Count) return;
        sel = i;
        int top = tops[i], bottom = tops[i + 1];
        if (top < scrollTarget) SmoothTo(top);
        else if (bottom > scrollTarget + Height) SmoothTo(bottom - Height);
        Invalidate();
    }
}
