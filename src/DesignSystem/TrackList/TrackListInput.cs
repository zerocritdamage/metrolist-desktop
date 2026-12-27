using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

partial class TrackList
{
    protected override void OnMouseEnter(EventArgs e)
    {
        mouseIn = true;
        base.OnMouseEnter(e);
        Form f = FindForm();
        if (!Focused && f != null && !(f.ActiveControl is TextBox) && !(f.ActiveControl is SearchBox)) Focus();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        mouseIn = false;
        hoverArtist = false;
        hoverArtistSubIdx = -1;
        if (fabLibraryHover || fabLibraryPressed)
        {
            fabLibraryHover = false;
            fabLibraryPressed = false;
            if (!fabLibraryRect.IsEmpty) Invalidate(Rectangle.Inflate(fabLibraryRect, 4, 4));
        }
        if (heroHoverActionBtn != -1) { heroHoverActionBtn = -1; UpdateTimer(); }
        if (statsPeriodHoverIdx != -1) { statsPeriodHoverIdx = -1; UpdateTimer(); }
        if (lastTopHot != -1) { lastTopHot = -1; Invalidate(new Rectangle(0, 0, Width, GetHeroTopBarHeight() + 2)); }
        if (lastHeroExtraHot != 0) { lastHeroExtraHot = 0; if (Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero) Invalidate(new Rectangle(0, Math.Max(0, tops[0] - scroll), Width, RowH(Rows[0]))); }
        if (lastLatestHot != 0) { lastLatestHot = 0; Invalidate(); }
        if (lastAboutHot) { lastAboutHot = false; Invalidate(); }
        lastSubHoverRow = -1;
        lastSubHoverItem = -1;
        SetHover(-1);
        base.OnMouseLeave(e);
    }

    bool RowUsesHoverFade(int i)
    {
        if (i < 0 || i >= Rows.Count) return false;
        Row r = Rows[i];
        if (r.T != null) return true;
        if (r.IsYTItem || r.IsSearchSuggestion || r.IsButton) return true;
        if (r.Banner && !r.Hero) return true;
        return false;
    }

    bool IsGroupedCardNeighbor(int idx, int grpStyle, bool isAlbumGrouped)
    {
        if (idx < 0 || idx >= Rows.Count) return false;
        Row nr = Rows[idx];
        if (nr == null) return false;
        if (isAlbumGrouped) return nr.T != null && nr.AlbumTrackNo > 0;
        if (grpStyle <= 0) return false;
        return (nr.T != null && nr.AlbumTrackNo == 0 && nr.CardGroupStyle == grpStyle) ||
               (nr.IsYTItem && nr.CardGroupStyle == grpStyle);
    }

    static int QuantizeRowHover(float v)
    {
        if (v <= 0.01f) return 0;
        int q = (int)Math.Round(v * 12f);
        return q < 1 ? 1 : (q > 12 ? 12 : q);
    }

    void FadeRow(int i, float to)
    {
        if (!RowUsesHoverFade(i) || i >= rowHover.Length) return;
        int ver = rowsVer;
        int lastQ = QuantizeRowHover(rowHover[i]);
        Anim.Run(Anim.K(this, "rh" + i), rowHover[i], to, 160, Anim.Out, delegate(float v)
        {
            if (ver == rowsVer && i < rowHover.Length)
            {
                rowHover[i] = v;
                int q = QuantizeRowHover(v);
                if (q != lastQ || Math.Abs(v - to) < 0.001f)
                {
                    lastQ = q;
                    int ry = tops[i] - scroll;
                    int rh = tops[i + 1] - tops[i];
                    if (ry + rh >= 0 && ry < Height)
                        Invalidate(new Rectangle(0, Math.Max(0, ry), Width, Math.Min(Height - Math.Max(0, ry), rh + 2)));
                }
            }
        }, delegate
        {
            if (ver == rowsVer && i < rowHover.Length)
            {
                rowHover[i] = to;
                InvalidateRowBounds(i);
            }
        });
    }

    void SetHover(int idx)
    {
        if (idx == hover) return;
        int old = hover;
        hover = idx;
        FadeRow(old, 0f);
        FadeRow(idx, 1f);
        if (HoverChanged != null) HoverChanged(idx);
        if (RowUsesHoverFade(old))
        {
            int ry = tops[old] - scroll;
            int rh = tops[old + 1] - tops[old];
            Invalidate(new Rectangle(0, Math.Max(0, ry), Width, Math.Max(1, rh)));
        }
        if (RowUsesHoverFade(idx))
        {
            int ry = tops[idx] - scroll;
            int rh = tops[idx + 1] - tops[idx];
            Invalidate(new Rectangle(0, Math.Max(0, ry), Width, Math.Max(1, rh)));
        }
    }

    void UpdateHover(Point p)
    {
        bool hasHero = Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero;
        int topH = GetHeroTopBarHeight();
        int topHot = -1;
        if (hasHero)
        {
            if (heroBackRect.Contains(p)) topHot = 0;
            else if (heroMoreRect.Y < topH && heroMoreRect.Contains(p)) topHot = 2;
        }
        if (topHot != lastTopHot)
        {
            lastTopHot = topHot;
            Invalidate(new Rectangle(0, 0, Width, topH + 2));
        }
        if (topHot >= 0)
        {
            if (heroHoverActionBtn != -1) { heroHoverActionBtn = -1; UpdateTimer(); }
        if (statsPeriodHoverIdx != -1) { statsPeriodHoverIdx = -1; UpdateTimer(); }
            Cursor = AppCursors.Hand;
            SetHover(-1);
            return;
        }
        bool overLibFab = ShowLibraryFab && !fabLibraryRect.IsEmpty && fabLibraryRect.Contains(p);
        if (overLibFab != fabLibraryHover)
        {
            fabLibraryHover = overLibFab;
            if (!fabLibraryRect.IsEmpty) Invalidate(Rectangle.Inflate(fabLibraryRect, 4, 4));
        }
        if (overLibFab)
        {
            if (lastSubHoverRow != -1)
            {
                int prevSubRow = lastSubHoverRow;
                lastSubHoverRow = -1;
                lastSubHoverItem = -1;
                if (prevSubRow >= 0 && prevSubRow < Rows.Count) InvalidateRowBounds(prevSubRow);
            }
            Cursor = AppCursors.Hand;
            SetHover(-1);
            return;
        }
        if ((ShowShuffleFab && fabShuffleRect.Contains(p)) || (ShowRecognitionFab && fabRecognitionRect.Contains(p)))
        {
            if (lastSubHoverRow != -1)
            {
                int prevSubRow = lastSubHoverRow;
                lastSubHoverRow = -1;
                lastSubHoverItem = -1;
                if (prevSubRow >= 0 && prevSubRow < Rows.Count) InvalidateRowBounds(prevSubRow);
            }
            Cursor = AppCursors.Hand;
            SetHover(-1);
            if (!fabShuffleRect.IsEmpty) Invalidate(fabShuffleRect);
            if (!fabRecognitionRect.IsEmpty) Invalidate(fabRecognitionRect);
            return;
        }
        int idx = IndexAt(p.Y + scroll);
        bool art = false;
        int artSub = -1;
        bool hand = false;
        bool grab = false;
        bool sizeNs = false;
        int newHeroHover = -1;
        int newStatsPeriodHover = -1;
        int heroExtraHot = 0;
        int latestHot = 0;
        bool aboutHot = false;
        bool multiTargetDirty = false;
        int subItem = -1;
        if (idx >= 0 && idx < Rows.Count)
        {
            Row r = Rows[idx];
            if (r.IsCardShelf || r.IsCardGrid)
            {
                multiTargetDirty = true;
                if (r.Cards != null)
                {
                    for (int k = 0; k < r.Cards.Count; k++)
                    {
                        if (r.Cards[k].Bounds.Contains(p))
                        {
                            subItem = k + (r.Cards[k].PlayBounds.Contains(p) ? 10000 : 0);
                            break;
                        }
                    }
                }
                if (subItem >= 0) hand = true;
                else if (CanHorizScrollRow(r) && (GetRowHorizMax(r) > 0.5f || r.PageCount > 1) && p.X >= Dimensions.GridScreenPadding && p.X <= Width - Dimensions.GridScreenPadding) grab = true;
            }
            else if (r.IsChipRow)
            {
                multiTargetDirty = true;
                if (r.ChipBounds != null)
                {
                    for (int k = 0; k < r.ChipBounds.Length; k++)
                        if (r.ChipBounds[k].Contains(p)) { subItem = k; break; }
                }
                if (subItem >= 0) hand = true;
                else if (GetRowHorizMax(r) > 0.5f && p.X >= Dimensions.GridScreenPadding && p.X <= Width - Dimensions.GridScreenPadding) grab = true;
            }
            else if (r.IsSpeedDial)
            {
                multiTargetDirty = true;
                if (r.RandomizeBounds.Contains(p)) subItem = 2000;
                else
                {
                    if (r.SpeedDialArtistBounds != null)
                    {
                        for (int k = 0; k < r.SpeedDialArtistBounds.Length; k++)
                            if (r.SpeedDialArtistBounds[k].Contains(p)) { subItem = k; break; }
                    }
                    if (subItem < 0 && r.SpeedDialBounds != null)
                    {
                        for (int k = 0; k < r.SpeedDialBounds.Length; k++)
                            if (r.SpeedDialBounds[k].Contains(p)) { subItem = 1000 + k; break; }
                    }
                }
                if (subItem >= 0) hand = true;
                else if ((GetRowHorizMax(r) > 0.5f || r.PageCount > 1) && p.X >= Dimensions.GridScreenPadding && p.X <= Width - Dimensions.GridScreenPadding) grab = true;
            }
            else if (r.IsQuickPicksGrid)
            {
                multiTargetDirty = true;
                if (r.QuickPickMoreBounds != null)
                {
                    for (int k = 0; k < r.QuickPickMoreBounds.Length; k++)
                        if (r.QuickPickMoreBounds[k].Contains(p)) { subItem = 1000 + k; break; }
                }
                if (subItem < 0 && r.QuickPickBounds != null)
                {
                    for (int k = 0; k < r.QuickPickBounds.Length; k++)
                        if (r.QuickPickBounds[k].Contains(p)) { subItem = k; break; }
                }
                if (subItem >= 0) hand = true;
                else if ((GetRowHorizMax(r) > 0.5f || r.PageCount > 1) && p.X >= Dimensions.GridScreenPadding && p.X <= Width - Dimensions.GridScreenPadding) grab = true;
            }
            else if (r.IsMoodGrid)
            {
                multiTargetDirty = true;
                if (r.MoodBounds != null)
                {
                    for (int k = 0; k < r.MoodBounds.Length; k++)
                        if (r.MoodBounds[k].Contains(p)) { subItem = k; break; }
                }
                if (subItem >= 0) hand = true;
                else if (GetRowHorizMax(r) > 0.5f && p.X >= Dimensions.GridScreenPadding && p.X <= Width - Dimensions.GridScreenPadding) grab = true;
            }
            else if (r.IsAutoPlaylistRow)
            {
                multiTargetDirty = true;
                if (r.AutoPlaylists != null)
                {
                    for (int k = 0; k < r.AutoPlaylists.Count; k++)
                    {
                        AutoPlaylistCard apc = r.AutoPlaylists[k];
                        if (apc == null) continue;
                        if (r.AutoPlaylistListMode && !apc.MoreBounds.IsEmpty && apc.MoreBounds.Contains(p))
                        {
                            hand = true;
                            subItem = 1000 + k;
                            break;
                        }
                        if (apc.Bounds.Contains(p))
                        {
                            hand = true;
                            subItem = k;
                            break;
                        }
                    }
                }
            }
            else if (r.IsLibraryToolbar)
            {
                multiTargetDirty = true;
                if (!r.LibReorderBounds.IsEmpty && r.LibReorderBounds.Contains(p)) { hand = true; subItem = 6; }
                else if (!r.LibTypeBounds.IsEmpty && r.LibTypeBounds.Contains(p)) { hand = true; subItem = 7; }
                else if (!r.LibReorderMode && r.LibSortLabelBounds.Contains(p)) { hand = true; subItem = 1; }
                else if (!r.LibReorderMode && r.LibSortDirBounds.Contains(p)) { hand = true; subItem = 2; }
                else if (!r.LibSearchBounds.IsEmpty && r.LibSearchBounds.Contains(p)) { hand = true; subItem = 3; }
                else if (!r.LibListToggleBounds.IsEmpty && r.LibListToggleBounds.Contains(p)) { hand = true; subItem = 4; }
                else if (!r.LibGridToggleBounds.IsEmpty && r.LibGridToggleBounds.Contains(p)) { hand = true; subItem = 5; }
                else subItem = 0;
            }
            else if (r.IsSearchSuggestion)
            {
                hand = true;
                multiTargetDirty = true;
                subItem = r.SuggestionFillBounds.Contains(p) ? 2 : 0;
            }
            else if (r.IsAlbumHeader)
            {
                multiTargetDirty = true;
                subItem = r.AlbumPlayBounds.Contains(p) ? 1
                        : (r.AlbumBookmarkBounds.Contains(p) ? 2
                        : (r.AlbumMoreBounds.Contains(p) ? 3
                        : ((!r.AlbumDescToggleBounds.IsEmpty && r.AlbumDescToggleBounds.Contains(p)) ? 4
                        : (r.AlbumShuffleBounds.Contains(p) ? 5 : 0))));
                if (subItem == 0)
                {
                    if (r.AlbumArtistHits != null && r.AlbumArtistHits.Count > 0)
                    {
                        ArtistHit tmpAlb;
                        int albHitIdx = HitArtistHitList(r.AlbumArtistHits, p, out tmpAlb);
                        if (albHitIdx >= 0) subItem = 100 + albHitIdx;
                    }
                    else if (!r.AlbumArtistBounds.IsEmpty && r.AlbumArtistBounds.Contains(p))
                    {
                        subItem = 99;
                    }
                }
                if (subItem > 0) hand = true;
            }
            else if (r.IsCollectionHeader)
            {
                bool inShuf = r.CollectionShowActions && r.ColShuffleBounds.Contains(p);
                bool inPlay = r.CollectionShowActions && r.ColPlayAllBounds.Contains(p);
                if (inShuf || inPlay) hand = true;
                multiTargetDirty = true;
                subItem = inShuf ? 1 : (inPlay ? 2 : 0);
            }
            else if (r.IsSectionActions)
            {
                bool inPlay = r.SectionPlayBounds.Contains(p);
                bool inShuf = r.SectionShuffleBounds.Contains(p);
                if (inPlay || inShuf) hand = true;
                multiTargetDirty = true;
                subItem = inPlay ? 1 : (inShuf ? 2 : 0);
            }
            else if (r.IsTopResult)
            {
                multiTargetDirty = true;
                int topSub = 0;
                if (!r.TopMoreBounds.IsEmpty && r.TopMoreBounds.Contains(p)) topSub = 2;
                else if (!r.TopPlayBounds.IsEmpty && r.TopPlayBounds.Contains(p)) topSub = 3;
                else if (!r.TopSaveBounds.IsEmpty && r.TopSaveBounds.Contains(p)) topSub = 4;
                else
                {
                    if (r.TopSubMoreBounds != null)
                    {
                        for (int k = 0; k < r.TopSubMoreBounds.Length; k++)
                        {
                            if (!r.TopSubMoreBounds[k].IsEmpty && r.TopSubMoreBounds[k].Contains(p)) { topSub = 100 + k; break; }
                        }
                    }
                    if (topSub == 0 && r.TopSubBounds != null)
                    {
                        for (int k = 0; k < r.TopSubBounds.Length; k++)
                        {
                            if (!r.TopSubBounds[k].IsEmpty && r.TopSubBounds[k].Contains(p)) { topSub = 10 + k; break; }
                        }
                    }
                    if (topSub == 0 && !r.TopHeaderBounds.IsEmpty && r.TopHeaderBounds.Contains(p)) topSub = 1;
                }
                subItem = topSub;
                if (topSub > 0) hand = true;
            }
            else if (r.IsStatsHero)
            {
                if (r.StatsShuffleBounds.Contains(p)) { hand = true; subItem = 1; }
                multiTargetDirty = true;
            }
            else if (r.IsStatsPeriodBar)
            {
                multiTargetDirty = true;
                if (!r.StatsModeBounds.IsEmpty && r.StatsModeBounds.Contains(p))
                {
                    subItem = 100;
                    hand = true;
                }
                else if (r.ChipBounds != null)
                {
                    for (int k = 0; k < r.ChipBounds.Length; k++)
                    {
                        if (!r.ChipBounds[k].IsEmpty && r.ChipBounds[k].Contains(p))
                        { subItem = k; newStatsPeriodHover = k; hand = true; break; }
                    }
                }
                if (!hand && GetRowHorizMax(r) > 0.5f && p.X >= Dimensions.GridScreenPadding && p.X <= Width - Dimensions.GridScreenPadding)
                    grab = true;
            }
            else if (r.IsStatsChart)
            {
                if (r.ChartMode == 1 && r.HeatmapCellBounds != null && r.HeatmapCounts != null)
                {
                    for (int k = 0; k < r.HeatmapCellBounds.Length; k++)
                    {
                        if (k < r.HeatmapCounts.Length && r.HeatmapCounts[k] >= 0 && !r.HeatmapCellBounds[k].IsEmpty && r.HeatmapCellBounds[k].Contains(p))
                        { hand = true; subItem = 100 + k; break; }
                    }
                }
                else if (r.ChartMode == 0)
                {
                    if (r.ChartBarBounds != null)
                    {
                        for (int k = 0; k < r.ChartBarBounds.Length; k++)
                        {
                            if (!r.ChartBarBounds[k].IsEmpty && r.ChartBarBounds[k].Contains(p))
                            { hand = true; subItem = 200 + k; break; }
                        }
                    }
                    if (!hand && !r.ChartTrackBounds.IsEmpty && r.ChartTrackBounds.Contains(p))
                    { hand = true; subItem = 299; }
                    else if (!hand && r.MaxScrollX > 0 && p.X >= Dimensions.GridScreenPadding && p.X <= Width - Dimensions.GridScreenPadding)
                    { grab = true; }
                }
            }
            else if (r.IsButton)
            {
                hand = true;
                multiTargetDirty = true;
                subItem = 0;
            }
            else if (r.IsYTItem)
            {
                hand = true;
                multiTargetDirty = true;
                subItem = MoreRect(idx).Contains(p) ? 1 : 0;
            }
            else if (r.IsLatestRelease)
            {
                if (r.LatestPlayBounds.Contains(p)) { latestHot = 2; hand = true; }
                else if (r.LatestCardBounds.Contains(p)) { latestHot = 1; hand = true; }
            }
            else if (r.IsAboutRow)
            {
                if (r.AboutCardBounds.Contains(p)) { aboutHot = true; hand = true; }
            }
            else if (r.IsHeader && r.HeaderClicked != null)
            {
                hand = true;
            }
            else if (r.IsHeader && r.PlayAllClicked != null && r.PlayAllBounds.Contains(p))
            {
                hand = true;
                multiTargetDirty = true;
                subItem = 1;
            }
            else if (r.IsHeader && r.HeaderClearClicked != null && r.HeaderClearBounds.Contains(p))
            {
                hand = true;
                multiTargetDirty = true;
                subItem = 2;
            }
            else if (r.Banner && r.Hero)
            {
                if (!r.IsHeroLoading)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        if (!heroActionRectsF[k].IsEmpty && heroActionRectsF[k].Contains(p))
                        {
                            newHeroHover = k;
                            break;
                        }
                    }
                    bool hotMore = heroMoreRect.Y >= topH && heroMoreRect.Contains(p);
                    bool hotUb = heroUnblockRect.Contains(p);
                    heroExtraHot = hotMore ? 1 : (hotUb ? 2 : 0);
                    if (newHeroHover >= 0 || heroExtraHot > 0) hand = true;
                }
            }
            else if (r.Banner && r.Link) hand = true;
            else if (r.T != null)
            {
                if (ReorderMode && !QueueMode && p.X < GetRowArtX(idx) + Dimensions.Dp(4))
                    grab = true;
                else
                    hand = true;
                float dummyEnd;
                ArtistHit tmp;
                artSub = HitArtistHitList(ArtistHitsForRow(idx, out dummyEnd), p, out tmp);
                art = artSub >= 0;
                multiTargetDirty = true;
                subItem = artSub >= 0 ? (100 + artSub)
                        : (HeartRect(idx).Contains(p) ? 200 : (MoreRect(idx).Contains(p) ? 300 : 0));
            }
        }
        if (newHeroHover != heroHoverActionBtn)
        {
            heroHoverActionBtn = newHeroHover;
            UpdateTimer();
        }
        if (newStatsPeriodHover != statsPeriodHoverIdx)
        {
            statsPeriodHoverIdx = newStatsPeriodHover;
            UpdateTimer();
        }
        if (heroExtraHot != lastHeroExtraHot)
        {
            lastHeroExtraHot = heroExtraHot;
            if (hasHero) Invalidate(new Rectangle(0, Math.Max(0, tops[0] - scroll), Width, tops[1] - tops[0]));
        }
        if (latestHot != lastLatestHot)
        {
            lastLatestHot = latestHot;
            if (idx >= 0 && idx < Rows.Count && Rows[idx].IsLatestRelease)
            {
                Rectangle lr = Rows[idx].LatestCardBounds;
                if (!lr.IsEmpty) Invalidate(lr); else Invalidate();
            }
            else Invalidate();
        }
        if (aboutHot != lastAboutHot)
        {
            lastAboutHot = aboutHot;
            if (idx >= 0 && idx < Rows.Count && Rows[idx].IsAboutRow)
            {
                Rectangle ar = Rows[idx].AboutCardBounds;
                if (!ar.IsEmpty) Invalidate(ar); else Invalidate();
            }
            else Invalidate();
        }
        if (art != hoverArtist || artSub != hoverArtistSubIdx)
        {
            hoverArtist = art;
            hoverArtistSubIdx = artSub;
            multiTargetDirty = true;
        }
        Cursor = dragHoriz ? AppCursors.Grabbing : (sizeNs ? AppCursors.SizeNS : (grab ? AppCursors.Grab : (hand ? AppCursors.Hand : AppCursors.Default)));
        SetHover(idx);
        if (multiTargetDirty)
        {
            if (idx != lastSubHoverRow || subItem != lastSubHoverItem)
            {
                if (lastSubHoverRow >= 0 && lastSubHoverRow < Rows.Count && lastSubHoverRow != idx)
                {
                    int ory = tops[lastSubHoverRow] - scroll;
                    int orh = tops[lastSubHoverRow + 1] - tops[lastSubHoverRow];
                    if (ory + orh >= 0 && ory < Height)
                        Invalidate(new Rectangle(0, Math.Max(0, ory), Width, Math.Max(1, orh)));
                }
                if (idx >= 0 && idx < Rows.Count)
                {
                    int ry = tops[idx] - scroll;
                    int rh = tops[idx + 1] - tops[idx];
                    Invalidate(new Rectangle(0, Math.Max(0, ry), Width, Math.Max(1, rh)));
                }
                lastSubHoverRow = idx;
                lastSubHoverItem = subItem;
            }
        }
        else if (lastSubHoverRow != -1)
        {
            if (lastSubHoverRow >= 0 && lastSubHoverRow < Rows.Count)
            {
                int ory = tops[lastSubHoverRow] - scroll;
                int orh = tops[lastSubHoverRow + 1] - tops[lastSubHoverRow];
                if (ory + orh >= 0 && ory < Height)
                    Invalidate(new Rectangle(0, Math.Max(0, ory), Width, Math.Max(1, orh)));
            }
            lastSubHoverRow = -1;
            lastSubHoverItem = -1;
        }
    }

    static bool CanHorizScrollRow(Row r)
    {
        return r != null && (r.IsChipRow || r.IsStatsPeriodBar || r.IsCardShelf || r.IsMoodGrid || r.IsQuickPicksGrid || r.IsSpeedDial || (r.IsStatsChart && r.ChartMode == 0));
    }

    static float GetRowHorizMax(Row r)
    {
        if (r == null) return 0f;
        if (r.IsSpeedDial)
            return Math.Max(0, (Math.Max(1, r.PageCount) - 1) * Math.Max(0, r.PageStride));
        return Math.Max(0, r.MaxScrollX);
    }

    static void SyncPagedRowFromScrollX(Row r)
    {
        if (r == null || (!r.IsQuickPicksGrid && !r.IsSpeedDial)) return;
        float maxX = GetRowHorizMax(r);
        int maxP = Math.Max(1, r.PageCount);
        if (maxX <= 0f || maxP <= 1)
        {
            r.AnimPagePos = 0f;
            r.PageIndex = 0;
            return;
        }
        r.AnimPagePos = Math.Max(0f, Math.Min(maxP - 1f, (r.ScrollX / maxX) * (maxP - 1)));
        r.PageIndex = Math.Max(0, Math.Min(maxP - 1, (int)Math.Round(r.AnimPagePos)));
    }

    bool HasActiveHorizAnim()
    {
        if (Rows == null) return false;
        for (int i = 0; i < Rows.Count; i++)
            if (Rows[i].HorizAnimMode != 0) return true;
        return false;
    }

    bool SmoothCarouselBy(int rowIdx, float deltaPx)
    {
        if (rowIdx < 0 || rowIdx >= Rows.Count) return false;
        Row r = Rows[rowIdx];
        if (!CanHorizScrollRow(r)) return false;
        float maxX = GetRowHorizMax(r);
        if (maxX <= 0f) return false;
        Anim.Cancel(Anim.K(r, "cpage"));
        cpageAnimating = false;
        if (r.HorizAnimMode != 1)
        {
            if ((r.IsQuickPicksGrid || r.IsSpeedDial) && r.PageCount > 1)
                r.ScrollX = Math.Max(0f, Math.Min(maxX, r.AnimPagePos * maxX / (r.PageCount - 1)));
            r.TargetScrollX = r.ScrollX;
        }
        float nextTarget = Math.Max(0f, Math.Min(maxX, r.TargetScrollX + deltaPx));
        if (Math.Abs(nextTarget - r.ScrollX) < 0.25f && Math.Abs(nextTarget - r.TargetScrollX) < 0.25f)
            return false;
        r.TargetScrollX = nextTarget;
        r.ScrollXVel = 0f;
        r.HorizAnimMode = 1;
        Anim.Boost(450);
        Anim.Wake();
        return true;
    }

    public bool ScrollHorizWheelDelta(int delta, Point clientPt)
    {
        int idx = IndexAt(clientPt.Y + scroll);
        if (idx < 0 || idx >= Rows.Count || !CanHorizScrollRow(Rows[idx])) return false;
        return SmoothCarouselBy(idx, delta * 0.75f);
    }

    bool StepHorizAnim(float dt)
    {
        if (Rows == null || Rows.Count == 0) return false;
        if (dt <= 0f) dt = 0.016f;
        if (dt > 0.032f) dt = 0.032f;
        bool any = false;
        for (int i = 0; i < Rows.Count; i++)
        {
            Row r = Rows[i];
            if (r.HorizAnimMode == 0) continue;
            if (dragHoriz && i == dragHorizRow) continue;
            float maxX = GetRowHorizMax(r);
            if (maxX <= 0f)
            {
                r.HorizAnimMode = 0;
                r.ScrollXVel = 0f;
                continue;
            }
            float prevX = r.ScrollX;
            if (r.HorizAnimMode == 1)
            {
                r.TargetScrollX = Math.Max(0f, Math.Min(maxX, r.TargetScrollX));
                float diff = r.TargetScrollX - r.ScrollX;
                if (Math.Abs(diff) < 0.35f)
                {
                    r.ScrollX = r.TargetScrollX;
                    r.HorizAnimMode = 0;
                }
                else
                {
                    float k = 1f - (float)Math.Exp(-dt * 18.0f);
                    r.ScrollX += diff * k;
                }
            }
            else if (r.HorizAnimMode == 2)
            {
                const float friction = 6.0f;
                float decay = (float)Math.Exp(-dt * friction);
                float step = r.ScrollXVel * (1f - decay) / friction;
                float nextX = r.ScrollX + step;
                r.ScrollXVel *= decay;
                if (nextX <= 0f)
                {
                    nextX = 0f;
                    r.ScrollXVel = 0f;
                    r.HorizAnimMode = 0;
                }
                else if (nextX >= maxX)
                {
                    nextX = maxX;
                    r.ScrollXVel = 0f;
                    r.HorizAnimMode = 0;
                }
                else if (Math.Abs(r.ScrollXVel) < 12f)
                {
                    r.ScrollXVel = 0f;
                    r.HorizAnimMode = 0;
                }
                r.ScrollX = nextX;
                r.TargetScrollX = nextX;
            }
            SyncPagedRowFromScrollX(r);
            if (r.HorizAnimMode == 0)
            {
                InvalidateCarouselRow(i);
            }
            else if (Math.Abs(r.ScrollX - prevX) >= 0.05f)
            {
                double nowMs = sw.Elapsed.TotalMilliseconds;
                double minMs = Anim.EcoMode ? 25.0 : 16.0;
                if (nowMs - lastHorizAnimPaintMs >= minMs)
                {
                    lastHorizAnimPaintMs = nowMs;
                    InvalidateCarouselRow(i);
                }
            }
            if (r.HorizAnimMode != 0) any = true;
        }
        return any;
    }

    protected override bool HandleHorizontalWheel(int delta, Point clientPt)
    {
        return ScrollHorizWheelDelta(delta, clientPt);
    }

    protected override bool HandleShiftWheel(int delta, Point clientPt)
    {
        int idx = IndexAt(clientPt.Y + scroll);
        if (idx >= 0 && idx < Rows.Count && CanHorizScrollRow(Rows[idx]))
        {
            SmoothCarouselBy(idx, -delta * 0.85f);
            return true;
        }
        return false;
    }

    void AnimateCarouselToPage(Row r, int targetPage)
    {
        if (r == null) return;
        r.HorizAnimMode = 0;
        r.ScrollXVel = 0f;
        int maxP = Math.Max(1, r.PageCount);
        targetPage = Math.Max(0, Math.Min(maxP - 1, targetPage));
        r.PageIndex = targetPage;
        float from = r.AnimPagePos;
        float to = (float)targetPage;
        if (Math.Abs(from - to) < 0.005f)
        {
            r.AnimPagePos = to;
            if (r.PageStride > 0) r.ScrollX = to * r.PageStride;
            r.TargetScrollX = r.ScrollX;
            int rIdx = Rows.IndexOf(r);
            if (rIdx >= 0) InvalidateCarouselRow(rIdx);
            return;
        }
        cpageAnimating = true;
        double lastPagePaintMs = 0.0;
        Anim.Run(Anim.K(r, "cpage"), from, to, 280, Anim.Out, delegate(float v)
        {
            r.AnimPagePos = v;
            if (r.PageStride > 0) r.ScrollX = v * r.PageStride;
            r.TargetScrollX = r.ScrollX;
            double nowMs = sw.Elapsed.TotalMilliseconds;
            double minMs = Anim.EcoMode ? 25.0 : 16.0;
            if (nowMs - lastPagePaintMs >= minMs)
            {
                lastPagePaintMs = nowMs;
                int rIdx = Rows.IndexOf(r);
                if (rIdx >= 0) InvalidateCarouselRow(rIdx);
            }
        }, delegate
        {
            cpageAnimating = false;
            r.AnimPagePos = to;
            if (r.PageStride > 0) r.ScrollX = to * r.PageStride;
            r.TargetScrollX = r.ScrollX;
            int rIdx = Rows.IndexOf(r);
            if (rIdx >= 0) InvalidateCarouselRow(rIdx);
        });
    }

    int TrackIndexForRow(int rowIdx)
    {
        int n = 0;
        for (int k = 0; k < rowIdx && k < Rows.Count; k++)
            if (Rows[k].T != null) n++;
        return n;
    }

    void PerformLiveReorderStep(int mouseY)
    {
        if (dragReorderRow < 0 || dragReorderRow >= Rows.Count || Rows[dragReorderRow].T == null) return;
        int firstSong = -1, lastSong = -1;
        for (int k = 0; k < Rows.Count; k++)
        {
            if (Rows[k].T != null)
            {
                if (firstSong < 0) firstSong = k;
                lastSong = k;
            }
        }
        if (firstSong < 0 || lastSong <= firstSong) return;

        int dragCenterY = mouseY - dragReorderGrabOffY + CurrentTrackH / 2 + scroll;
        int targetRow = dragReorderRow;
        if (dragCenterY <= tops[firstSong])
            targetRow = firstSong;
        else if (dragCenterY >= tops[lastSong + 1])
            targetRow = lastSong;
        else
        {
            for (int k = firstSong; k <= lastSong; k++)
            {
                if (Rows[k].T == null) continue;
                if (dragCenterY >= tops[k] && dragCenterY < tops[k + 1])
                {
                    targetRow = k;
                    break;
                }
            }
        }

        if (targetRow != dragReorderRow && targetRow >= 0 && targetRow < Rows.Count && Rows[targetRow].T != null)
        {
            int fromTr = TrackIndexForRow(dragReorderRow);
            int toTr = TrackIndexForRow(targetRow);
            Row item = Rows[dragReorderRow];
            Rows.RemoveAt(dragReorderRow);
            Rows.Insert(targetRow, item);
            artistHitCache.Clear();
            RecalcTops();
            dragReorderRow = targetRow;
            dragReorderMoved = true;
            if (ReorderTrackMoved != null) ReorderTrackMoved(fromTr, toTr);
        }
    }

    bool IsDragPaintDue(out double nowMs)
    {
        nowMs = sw.Elapsed.TotalMilliseconds;
        double minInterval = Math.Max(4.0, Anim.FrameIntervalMs * 0.90);
        return nowMs - lastDragPaintMs >= minInterval;
    }

    bool IsCarouselDragPaintDue(out double nowMs)
    {
        nowMs = sw.Elapsed.TotalMilliseconds;
        double minInterval = Anim.EcoMode ? 25.0 : 16.0;
        return nowMs - lastDragPaintMs >= minInterval;
    }
}
