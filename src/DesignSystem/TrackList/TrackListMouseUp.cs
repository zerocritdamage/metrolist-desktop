using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

partial class TrackList
{
    // one click on a song starts it (like a streaming app); a click on the artist name opens the artist
    protected override void OnMouseUp(MouseEventArgs e)
    {
        dragReorderPendingRow = -1;
        if (dragReorder)
        {
            bool didMove = dragReorderMoved;
            dragReorder = false;
            dragReorderRow = -1;
            dragReorderMoved = false;
            Capture = false;
            if (ClientRectangle.Contains(e.Location)) UpdateHover(e.Location);
            else Cursor = AppCursors.Default;
            Invalidate();
            NotifyViewDirty();
            if (didMove && ReorderDragFinished != null) ReorderDragFinished();
            base.OnMouseUp(e);
            return;
        }
        if (fabLibraryPressed)
        {
            fabLibraryPressed = false;
            if (!fabLibraryRect.IsEmpty) Invalidate(Rectangle.Inflate(fabLibraryRect, 4, 4));
            if (e.Button == MouseButtons.Left && ShowLibraryFab && !fabLibraryRect.IsEmpty && fabLibraryRect.Contains(e.Location) && LibraryFabClicked != null)
                LibraryFabClicked();
            base.OnMouseUp(e);
            return;
        }
        CancelHold();
        if (holdFired)
        {
            holdFired = false;
            dragHoriz = false;
            dragHorizRow = -1;
            dragVertPending = false;
            touchDraggingY = false;
            Capture = false;
            downIdx = -1;
            downKind = 0;
            base.OnMouseUp(e);
            return;
        }
        pendingDragBarDirty = false;
        dragVertPending = false;
        if (swipeRowDragging)
        {
            int swIdx = swipeRowIdx;
            float swOff = swipeRowOffset;
            swipeRowDragging = false;
            Capture = false;
            downIdx = -1;
            downKind = 0;
            float trigger = Dimensions.DpF(56f);
            if (swIdx >= 0 && swIdx < Rows.Count && Rows[swIdx].T != null)
            {
                if (swOff >= trigger && RowSwipeQueueNext != null) RowSwipeQueueNext(Rows[swIdx].T);
                else if (swOff <= -trigger && RowSwipeToggleLike != null) RowSwipeToggleLike(Rows[swIdx].T);
            }
            float startOff = swOff;
            Anim.Run(Anim.K(this, "rowswipe"), startOff, 0f, 160, Anim.OutQuart,
                delegate(float v) { if (!IsDisposed) { swipeRowOffset = v; Invalidate(); } },
                delegate { if (!IsDisposed) { swipeRowOffset = 0f; swipeRowIdx = -1; Invalidate(); } });
            base.OnMouseUp(e);
            return;
        }
        if (touchDraggingY)
        {
            touchDraggingY = false;
            Capture = false;
            downIdx = -1;
            downKind = 0;
            double idleMs = dragVertLastMoveMs > 0.0 ? (sw.Elapsed.TotalMilliseconds - dragVertLastMoveMs) : 9999.0;
            if (idleMs <= 85.0 && Math.Abs(dragVertVelY) > 65f)
            {
                touchFlingVelY = Math.Max(-3600f, Math.Min(3600f, dragVertVelY));
                isScrolling = true;
                Anim.Boost(500);
                UpdateTimer();
                Anim.Wake();
            }
            else
            {
                isScrolling = false;
                OnScrollSettled();
                Invalidate();
                NotifyViewDirty();
            }
            dragVertVelY = 0f;
            if (ClientRectangle.Contains(e.Location)) UpdateHover(e.Location);
            else Cursor = AppCursors.Default;
            base.OnMouseUp(e);
            return;
        }
        if (dragHoriz)
        {
            int finishedRow = dragHorizRow;
            pendingHorizDirtyRow = -1;
            double idleMs = dragHorizLastMoveMs > 0.0 ? (sw.Elapsed.TotalMilliseconds - dragHorizLastMoveMs) : 9999.0;
            if (dragHorizRow >= 0 && dragHorizRow < Rows.Count)
            {
                Row hr = Rows[dragHorizRow];
                if (hr.IsChipRow || hr.IsStatsPeriodBar || hr.IsMoodGrid || (hr.IsStatsChart && hr.ChartMode == 0))
                {
                    if (idleMs <= 85.0 && Math.Abs(dragHorizVelX) > 45f && hr.MaxScrollX > 0)
                    {
                        hr.ScrollXVel = Math.Max(-3200f, Math.Min(3200f, dragHorizVelX));
                        hr.HorizAnimMode = 2;
                        Anim.Boost(500);
                        Anim.Wake();
                    }
                }
                else if (hr.IsCardShelf)
                {
                    if (hr.MaxScrollX > 0)
                    {
                        float flingVel = (idleMs <= 85.0 && Math.Abs(dragHorizVelX) > 45f)
                            ? Math.Max(-2400f, Math.Min(2400f, dragHorizVelX))
                            : 0f;
                        float projected = hr.ScrollX + flingVel / 6.0f;
                        M3CarouselMetrics cm = new M3CarouselMetrics();
                        cm.MaxScroll = hr.MaxScrollX;
                        cm.ItemStep = hr.PageStride > 0 ? hr.PageStride : Math.Max(80, Dimensions.CarouselItemSize);
                        hr.TargetScrollX = M3Carousel.SnapScroll(projected, cm);
                        hr.ScrollXVel = 0f;
                        hr.HorizAnimMode = 1;
                        Anim.Boost(450);
                        Anim.Wake();
                    }
                }
                else
                {
                    int stride = Math.Max(180, hr.PageStride > 0 ? hr.PageStride : (Width - BarW() - 28));
                    int dragDx = e.X - dragHorizAnchorX;
                    int maxP = Math.Max(1, hr.PageCount);
                    int targetPage = dragStartPage;
                    if (dragDx < -stride * 0.22f || (idleMs <= 85.0 && dragHorizVelX > 380f))
                        targetPage = Math.Min(maxP - 1, dragStartPage + 1);
                    else if (dragDx > stride * 0.22f || (idleMs <= 85.0 && dragHorizVelX < -380f))
                        targetPage = Math.Max(0, dragStartPage - 1);
                    else
                        targetPage = Math.Max(0, Math.Min(maxP - 1, (int)Math.Round(hr.AnimPagePos)));
                    AnimateCarouselToPage(hr, targetPage);
                }
            }
            dragHoriz = false;
            dragHorizRow = -1;
            dragHorizVelX = 0f;
            statsPeriodPressedIdx = -1;
            statsPeriodPressInside = false;
            Capture = false;
            downIdx = -1;
            if (finishedRow >= 0) InvalidateCarouselRow(finishedRow);
            if (ClientRectangle.Contains(e.Location)) UpdateHover(e.Location);
            else Cursor = AppCursors.Default;
            base.OnMouseUp(e);
            return;
        }
        if (e.Button == MouseButtons.Left && downKind == 5)
        {
            Capture = false;
            int b = heroPressedBtn;
            bool fire = b >= 0 && heroPressInside;
            heroPressedBtn = -1;
            heroPressInside = false;
            heroPressHoldUntil = sw.ElapsedMilliseconds + 110;
            downIdx = -1;
            downKind = 0;
            UpdateTimer();
            Invalidate();
            if (fire)
            {
                if (b == 0)
                {
                    if (BannerSubscribeClicked != null)
                    {
                        BannerSubscribeClicked();
                        if (Rows.Count > 0 && Rows[0].Hero && Rows[0].HeroSubscribed != artistSubscribed)
                        {
                            artistSubscribed = Rows[0].HeroSubscribed;
                            UpdateTimer();
                            Invalidate();
                        }
                    }
                    else
                    {
                        artistSubscribed = !artistSubscribed;
                        if (artistSubscribed) TriggerSubscribeConfetti();
                        UpdateTimer();
                        Invalidate();
                    }
                }
                else if (b == 1) { if (BannerRadioClicked != null) BannerRadioClicked(); }
                else if (b == 2) { if (BannerShuffleClicked != null) BannerShuffleClicked(); }
                else if (b == 3) { if (BannerPlayClicked != null) BannerPlayClicked(); }
            }
            base.OnMouseUp(e);
            return;
        }
        if (e.Button == MouseButtons.Left && downIdx >= 0 && downKind != 2)
        {
            int idx = IndexAt(e.Y + scroll);
            if (downKind == 20 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].Banner && Rows[idx].Hero)
            {
                downIdx = -1;
                if (!heroUnblockRect.IsEmpty && heroUnblockRect.Contains(e.Location) && HeroUnblockClicked != null)
                    HeroUnblockClicked();
                return;
            }
            if (downKind == 19 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsLatestRelease)
            {
                downIdx = -1;
                Row lr = Rows[idx];
                if (lr.LatestCard != null)
                {
                    if (!lr.LatestPlayBounds.IsEmpty && lr.LatestPlayBounds.Contains(e.Location))
                    {
                        if (CardPlayClicked != null) CardPlayClicked(lr.LatestCard);
                    }
                    else if (!lr.LatestCardBounds.IsEmpty && lr.LatestCardBounds.Contains(e.Location))
                    {
                        if (CardActivated != null) CardActivated(lr.LatestCard);
                    }
                }
                return;
            }
            if (downKind == 12 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsQuickPicksGrid)
            {
                downIdx = -1;
                Row qpr = Rows[idx];
                if (qpr.QuickPickMoreBounds != null && qpr.QuickPickMoreClicked != null)
                {
                    for (int k = 0; k < qpr.QuickPickMoreBounds.Length && k < qpr.QuickPickTracks.Count; k++)
                    {
                        if (qpr.QuickPickMoreBounds[k].Contains(e.Location))
                        {
                            qpr.QuickPickMoreClicked(qpr.QuickPickTracks[k], e.Location);
                            return;
                        }
                    }
                }
                if (qpr.QuickPickBounds != null && qpr.QuickPickClicked != null)
                {
                    for (int k = 0; k < qpr.QuickPickBounds.Length && k < qpr.QuickPickTracks.Count; k++)
                    {
                        if (qpr.QuickPickBounds[k].Contains(e.Location))
                        {
                            qpr.QuickPickClicked(qpr.QuickPickTracks[k]);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 13 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsHeader)
            {
                downIdx = -1;
                if (Rows[idx].PlayAllBounds.Contains(e.Location) && Rows[idx].PlayAllClicked != null)
                    Rows[idx].PlayAllClicked();
                return;
            }
            if (downKind == 26 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsHeader)
            {
                downIdx = -1;
                if (Rows[idx].HeaderClearBounds.Contains(e.Location) && Rows[idx].HeaderClearClicked != null)
                    Rows[idx].HeaderClearClicked();
                return;
            }
            if (downKind == 14 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsSearchSuggestion)
            {
                downIdx = -1;
                Row sgr = Rows[idx];
                if (sgr.SuggestionFillBounds.Contains(e.Location))
                {
                    if (sgr.SuggestionFillClicked != null) sgr.SuggestionFillClicked(sgr.SuggestionText);
                    return;
                }
                if (sgr.SuggestionClicked != null) sgr.SuggestionClicked(sgr.SuggestionText);
                return;
            }
            if (downKind == 15 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsYTItem)
            {
                downIdx = -1;
                Row ytr = Rows[idx];
                if (MoreRect(idx).Contains(e.Location))
                {
                    if (ytr.Tag is ShelfCard && CardContextRequested != null) { CardContextRequested((ShelfCard)ytr.Tag); return; }
                    if (YTItemContextRequested != null && ytr.YTItem != null) { YTItemContextRequested(ytr.YTItem); return; }
                    return;
                }
                if (ytr.YTItemClicked != null && ytr.YTItem != null) ytr.YTItemClicked(ytr.YTItem);
                return;
            }
            if (downKind == 17 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsHeader)
            {
                downIdx = -1;
                if (Rows[idx].HeaderClicked != null)
                    Rows[idx].HeaderClicked();
                return;
            }
            if (downKind == 16 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsAboutRow)
            {
                downIdx = -1;
                if (Rows[idx].AboutCardBounds.Contains(e.Location) && AboutCardClicked != null)
                    AboutCardClicked();
                return;
            }
            if (downKind == 8 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsSpeedDial)
            {
                downIdx = -1;
                Row sr = Rows[idx];
                if (sr.RandomizeBounds.Contains(e.Location))
                {
                    if (sr.RandomizeClicked != null) sr.RandomizeClicked();
                    return;
                }
                if (sr.SpeedDialArtistBounds != null && sr.SpeedDialArtistClicked != null && sr.SpeedDialArtists != null)
                {
                    for (int k = 0; k < sr.SpeedDialArtistBounds.Length && k < sr.SpeedDialArtists.Count; k++)
                    {
                        if (sr.SpeedDialArtistBounds[k].Contains(e.Location))
                        {
                            sr.SpeedDialArtistClicked(sr.SpeedDialArtists[k]);
                            return;
                        }
                    }
                }
                if (sr.SpeedDialBounds != null && sr.SpeedDialClicked != null)
                {
                    for (int k = 0; k < sr.SpeedDialBounds.Length && k < sr.SpeedDialTracks.Count; k++)
                    {
                        if (sr.SpeedDialBounds[k].Contains(e.Location))
                        {
                            sr.SpeedDialClicked(sr.SpeedDialTracks[k]);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 10 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsMoodGrid)
            {
                downIdx = -1;
                Row mr = Rows[idx];
                if (mr.MoodBounds != null && mr.MoodClicked != null && mr.MoodItems != null)
                {
                    for (int k = 0; k < mr.MoodBounds.Length && k < mr.MoodItems.Count; k++)
                    {
                        if (mr.MoodBounds[k].Contains(e.Location))
                        {
                            mr.MoodClicked(mr.MoodItems[k]);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 11 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsAutoPlaylistRow)
            {
                downIdx = -1;
                Row ar = Rows[idx];
                if (ar.AutoPlaylists != null)
                {
                    foreach (AutoPlaylistCard apc in ar.AutoPlaylists)
                    {
                        if (ar.AutoPlaylistListMode && !apc.MoreBounds.IsEmpty && apc.MoreBounds.Contains(e.Location))
                        {
                            if (apc.OnMoreClick != null) apc.OnMoreClick(PointToScreen(e.Location));
                            return;
                        }
                        if (apc.Bounds.Contains(e.Location))
                        {
                            if (apc.OnClick != null) apc.OnClick();
                            else if (ar.AutoPlaylistClicked != null) ar.AutoPlaylistClicked(apc.FilterIdx);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 25 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsCollectionHeader)
            {
                downIdx = -1;
                Row ch = Rows[idx];
                if (ch.CollectionShowActions)
                {
                    if (ch.ColShuffleBounds.Contains(e.Location) && ch.ColShuffleClicked != null) { ch.ColShuffleClicked(); return; }
                    if (ch.ColPlayAllBounds.Contains(e.Location) && ch.ColPlayAllClicked != null) { ch.ColPlayAllClicked(); return; }
                }
                return;
            }
            if (downKind == 24 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsLibraryToolbar)
            {
                downIdx = -1;
                Row lt = Rows[idx];
                if (!lt.LibReorderBounds.IsEmpty && lt.LibReorderBounds.Contains(e.Location))
                {
                    if (lt.LibReorderClicked != null) lt.LibReorderClicked();
                    return;
                }
                if (!lt.LibTypeBounds.IsEmpty && lt.LibTypeBounds.Contains(e.Location))
                {
                    if (lt.LibTypeClickedAt != null) lt.LibTypeClickedAt(lt.LibTypeBounds);
                    else if (lt.LibTypeClicked != null) lt.LibTypeClicked();
                    return;
                }
                if (!lt.LibReorderMode && lt.LibSortLabelBounds.Contains(e.Location))
                {
                    if (lt.LibSortClickedAt != null) lt.LibSortClickedAt(lt.LibSortLabelBounds);
                    else if (lt.LibSortClicked != null) lt.LibSortClicked();
                    return;
                }
                if (!lt.LibReorderMode && lt.LibSortDirBounds.Contains(e.Location)) { if (lt.LibSortDirClicked != null) lt.LibSortDirClicked(); return; }
                if (!lt.LibSearchBounds.IsEmpty && lt.LibSearchBounds.Contains(e.Location)) { if (lt.LibSearchClicked != null) lt.LibSearchClicked(); return; }
                if (!lt.LibListToggleBounds.IsEmpty && lt.LibListToggleBounds.Contains(e.Location)) { if (lt.LibViewModeClicked != null) lt.LibViewModeClicked(false); return; }
                if (!lt.LibGridToggleBounds.IsEmpty && lt.LibGridToggleBounds.Contains(e.Location)) { if (lt.LibViewModeClicked != null) lt.LibViewModeClicked(true); return; }
                return;
            }
            if (downKind == 7 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsChipRow)
            {
                downIdx = -1;
                Row chr = Rows[idx];
                if (chr.ChipBounds != null && chr.ChipClicked != null)
                {
                    for (int k = 0; k < chr.ChipBounds.Length; k++)
                    {
                        if (chr.ChipBounds[k].Contains(e.Location))
                        {
                            chr.ChipClicked(k);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 21 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsTopResult)
            {
                downIdx = -1;
                Row trr = Rows[idx];
                if (!trr.TopMoreBounds.IsEmpty && trr.TopMoreBounds.Contains(e.Location))
                {
                    if (trr.TopMoreClicked != null) trr.TopMoreClicked();
                }
                else if (!trr.TopPlayBounds.IsEmpty && trr.TopPlayBounds.Contains(e.Location))
                {
                    if (trr.TopPlayClicked != null) trr.TopPlayClicked();
                }
                else if (!trr.TopSaveBounds.IsEmpty && trr.TopSaveBounds.Contains(e.Location))
                {
                    if (trr.TopSaveClicked != null) trr.TopSaveClicked();
                }
                else
                {
                    if (trr.TopSubMoreBounds != null)
                    {
                        for (int k = 0; k < trr.TopSubMoreBounds.Length; k++)
                        {
                            if (!trr.TopSubMoreBounds[k].IsEmpty && trr.TopSubMoreBounds[k].Contains(e.Location))
                            {
                                if (trr.TopSubMoreClicked != null) trr.TopSubMoreClicked(k);
                                return;
                            }
                        }
                    }
                    if (trr.TopSubBounds != null)
                    {
                        for (int k = 0; k < trr.TopSubBounds.Length; k++)
                        {
                            if (!trr.TopSubBounds[k].IsEmpty && trr.TopSubBounds[k].Contains(e.Location))
                            {
                                if (trr.TopSubTrackClicked != null) trr.TopSubTrackClicked(k);
                                return;
                            }
                        }
                    }
                    if (trr.TopOpenClicked != null) trr.TopOpenClicked();
                }
                return;
            }
            if (downKind == 18 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsAlbumHeader)
            {
                downIdx = -1;
                Row alr = Rows[idx];
                if (!alr.AlbumDescToggleBounds.IsEmpty && alr.AlbumDescToggleBounds.Contains(e.Location))
                {
                    if (alr.AlbumDescToggleClicked != null) alr.AlbumDescToggleClicked();
                    Invalidate();
                    return;
                }
                if (alr.AlbumBookmarkBounds.Contains(e.Location))
                {
                    if (alr.AlbumBookmarkClicked != null) alr.AlbumBookmarkClicked();
                    Invalidate();
                    return;
                }
                if (alr.AlbumPlayBounds.Contains(e.Location))
                {
                    if (alr.AlbumPlayClicked != null) alr.AlbumPlayClicked();
                    return;
                }
                if (alr.AlbumShuffleBounds.Contains(e.Location))
                {
                    if (alr.AlbumShuffleClicked != null) alr.AlbumShuffleClicked();
                    else if (alr.AlbumPlayClicked != null) alr.AlbumPlayClicked();
                    return;
                }
                ArtistHit albHit;
                if (HitArtistHitList(alr.AlbumArtistHits, e.Location, out albHit) >= 0)
                {
                    if (SpecificArtistClicked != null) SpecificArtistClicked(albHit.Name, albHit.BrowseId);
                    else if (alr.AlbumArtistClicked != null) alr.AlbumArtistClicked();
                    return;
                }
                if (alr.AlbumArtistBounds.Contains(e.Location))
                {
                    if (alr.AlbumArtistClicked != null) alr.AlbumArtistClicked();
                    return;
                }
                return;
            }
            if (downKind == 23 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsSectionActions)
            {
                downIdx = -1;
                Row sar = Rows[idx];
                if (sar.SectionPlayBounds.Contains(e.Location))
                {
                    if (sar.SectionPlayClicked != null) sar.SectionPlayClicked();
                    return;
                }
                if (sar.SectionShuffleBounds.Contains(e.Location))
                {
                    if (sar.SectionShuffleClicked != null) sar.SectionShuffleClicked();
                    return;
                }
                return;
            }
            if (downKind == 6 && idx == downIdx && idx >= 0 && idx < Rows.Count && (Rows[idx].IsCardShelf || Rows[idx].IsCardGrid))
            {
                downIdx = -1;
                Row cr = Rows[idx];
                foreach (ShelfCard sc in cr.Cards)
                {
                    if (sc.PlayBounds.Contains(e.Location) && CardPlayClicked != null)
                    {
                        CardPlayClicked(sc);
                        return;
                    }
                    if (sc.Bounds.Contains(e.Location))
                    {
                        if (CardActivated != null) CardActivated(sc);
                        return;
                    }
                }
                return;
            }
            if (downKind == 27 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsStatsHero)
            {
                downIdx = -1;
                InvalidateRowBounds(idx);
                if (Rows[idx].StatsShuffleBounds.Contains(e.Location) && Rows[idx].StatsShuffleClicked != null)
                    Rows[idx].StatsShuffleClicked();
                return;
            }
            if (downKind == 29 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsStatsPeriodBar)
            {
                Row pr = Rows[idx];
                downIdx = -1;
                bool hadSegPress = statsPeriodPressedIdx >= 0;
                statsPeriodPressedIdx = -1;
                statsPeriodPressInside = false;
                if (hadSegPress)
                {
                    statsPeriodPressHoldUntil = sw.ElapsedMilliseconds + 110;
                    UpdateTimer();
                }
                InvalidateRowBounds(idx);
                if (!pr.StatsModeBounds.IsEmpty && pr.StatsModeBounds.Contains(e.Location))
                {
                    if (pr.StatsModeClickedAt != null) pr.StatsModeClickedAt(pr.StatsModeBounds);
                    return;
                }
                if (pr.ChipBounds != null && pr.ChipClicked != null)
                {
                    for (int k = 0; k < pr.ChipBounds.Length; k++)
                    {
                        if (!pr.ChipBounds[k].IsEmpty && pr.ChipBounds[k].Contains(e.Location))
                        {
                            pr.ChipClicked(k);
                            return;
                        }
                    }
                }
                return;
            }
            if (downKind == 28 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsStatsChart)
            {
                Row cr = Rows[idx];
                downIdx = -1;
                if (cr.ChartMode == 1 && cr.HeatmapCellBounds != null && cr.HeatmapCounts != null)
                {
                    for (int k = 0; k < cr.HeatmapCellBounds.Length; k++)
                    {
                        if (k < cr.HeatmapCounts.Length && cr.HeatmapCounts[k] >= 0 &&
                            !cr.HeatmapCellBounds[k].IsEmpty && cr.HeatmapCellBounds[k].Contains(e.Location))
                        {
                            cr.SelectedDayIdx = k;
                            InvalidateRowBounds(idx);
                            if (bottomContentPad > 0) NotifyViewDirty();
                            return;
                        }
                    }
                }
                else if (cr.ChartMode == 0)
                {
                    if (cr.ChartBarBounds != null)
                    {
                        for (int k = 0; k < cr.ChartBarBounds.Length; k++)
                        {
                            if (!cr.ChartBarBounds[k].IsEmpty && cr.ChartBarBounds[k].Contains(e.Location))
                            {
                                cr.SelectedHourIdx = k;
                                InvalidateRowBounds(idx);
                                if (bottomContentPad > 0) NotifyViewDirty();
                                return;
                            }
                        }
                    }
                    if (cr.MaxScrollX > 0 && !cr.ChartTrackBounds.IsEmpty && cr.ChartTrackBounds.Contains(e.Location))
                    {
                        float frac = Math.Max(0f, Math.Min(1f, (e.X - cr.ChartTrackBounds.X) / (float)Math.Max(1, cr.ChartTrackBounds.Width)));
                        cr.TargetScrollX = frac * cr.MaxScrollX;
                        cr.ScrollXVel = 0f;
                        cr.HorizAnimMode = 1;
                        Anim.Boost(450);
                        Anim.Wake();
                        return;
                    }
                }
                return;
            }
            if (downKind == 4 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].IsButton)
            {
                downIdx = -1;
                if (Rows[idx].ActionClicked != null) Rows[idx].ActionClicked();
                return;
            }
            if (downKind == 3 && idx == downIdx && idx >= 0 && idx < Rows.Count && Rows[idx].Banner)
            {
                downIdx = -1;
                if (ArtistClicked != null) ArtistClicked(idx);
            }
            else if (idx == downIdx && idx < Rows.Count && Rows[idx].T != null &&
                Math.Abs(e.X - downPt.X) < 8 && Math.Abs(e.Y - downPt.Y) < 8)
            {
                if (SelectionMode && !QueueMode)
                {
                    downIdx = -1;
                    string sSrc = Rows[idx].T.Src;
                    if (!string.IsNullOrEmpty(sSrc))
                    {
                        if (!SelectedSrcs.Remove(sSrc)) SelectedSrcs.Add(sSrc);
                        if (SelectionChanged != null) SelectionChanged();
                        Invalidate();
                    }
                    return;
                }
                if (downKind == 1)
                {
                    downIdx = -1;
                    if (!string.IsNullOrEmpty(downArtistHit.Name) && SpecificArtistClicked != null)
                        SpecificArtistClicked(downArtistHit.Name, downArtistHit.BrowseId);
                    else if (ArtistClicked != null)
                        ArtistClicked(idx);
                    downArtistHit = new ArtistHit();
                }
                else
                {
                    bool dup = idx == lastActIdx && (DateTime.Now - lastActTime).TotalMilliseconds < 500;
                    if (!dup)
                    {
                        lastActIdx = idx;
                        lastActTime = DateTime.Now;
                        downIdx = -1;
                        if (Activated != null) Activated(idx);
                    }
                }
            }
        }
        downIdx = -1;
        base.OnMouseUp(e);
    }
}
