using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

partial class TrackList
{
    void AnimTick(float dt)
    {
        if (dt <= 0f) dt = 0.016f;
        if (dt > 0.032f) dt = 0.032f;

        bool actionDirty = false;
        bool appBarDirty = false;
        bool confettiDirty = false;
        if (Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero)
        {
            const float fastSpatialDamp = 0.60f;
            const float fastSpatialOmega = 28.2843f;
            const float cornerSpatialDamp = 0.65f;
            const float effectsDamp = 1.0f;
            const float effectsOmega = 24.4949f;
            const float hoverOmega = 35.0f;

            long nowMs = sw.ElapsedMilliseconds;
            for (int k = 0; k < 4; k++)
            {
                bool held = (heroPressedBtn == k && heroPressInside) ||
                            (heroPressedBtn < 0 && heroLastPressedBtn == k && nowMs < heroPressHoldUntil);
                actionDirty |= Anim.SpringStep(ref heroActionPress[k], ref vHeroActionPress[k], held ? 1f : 0f, fastSpatialDamp, fastSpatialOmega, dt, 0.002f);
                float cLTgt, cRTgt;
                GetHeroCornerTargets(k, held, out cLTgt, out cRTgt);
                actionDirty |= Anim.SpringStep(ref heroActionCornerL[k], ref vHeroActionCornerL[k], cLTgt, cornerSpatialDamp, fastSpatialOmega, dt, 0.03f);
                actionDirty |= Anim.SpringStep(ref heroActionCornerR[k], ref vHeroActionCornerR[k], cRTgt, cornerSpatialDamp, fastSpatialOmega, dt, 0.03f);
                actionDirty |= Anim.SpringStep(ref heroActionHover[k], ref vHeroActionHover[k], (heroHoverActionBtn == k) ? 1f : 0f, effectsDamp, hoverOmega, dt, 0.005f);
            }

            actionDirty |= Anim.SpringStep(ref heroSubColorAnim, ref vHeroSubColorAnim, artistSubscribed ? 1f : 0f, effectsDamp, effectsOmega, dt, 0.003f);
            appBarDirty = Anim.SpringStep(ref heroAppBarProgress, ref vHeroAppBarProgress, ShouldShowHeroAppBar() ? 1f : 0f, effectsDamp, effectsOmega, dt, 0.003f);

            if (confettiActive && confetti.Count > 0)
            {
                for (int cIdx = confetti.Count - 1; cIdx >= 0; cIdx--)
                {
                    HeroConfetti p = confetti[cIdx];
                    p.VY += 420f * dt;
                    p.X += p.VX * dt;
                    p.Y += p.VY * dt;
                    p.Rot += p.VRot * dt;
                    p.Alpha -= 1.25f * dt;
                    if (p.Alpha <= 0f) confetti.RemoveAt(cIdx);
                    else confetti[cIdx] = p;
                }
                confettiActive = confetti.Count > 0;
                confettiDirty = true;
            }
            if (confettiDirty) Invalidate();
            else
            {
                if (appBarDirty) Invalidate(new Rectangle(0, 0, Width, GetHeroTopBarHeight() + 2));
                if (actionDirty)
                {
                    if (!heroPlayRect.IsEmpty) Invalidate(new Rectangle(0, Math.Max(0, heroPlayRect.Y - 6), Width, heroPlayRect.Height + 12));
                    else Invalidate();
                }
            }
        }

        bool spChanged = false;
        int spIdx = FindStatsPeriodRowIndex();
        if (spIdx >= 0)
        {
            Row spRow = Rows[spIdx];
            int n = spRow.Chips != null ? Math.Min(StatsPeriodMax, spRow.Chips.Length) : 0;
            if (n > 0)
            {
                const float spFastDamp = 0.60f;
                const float spFastOmega = 28.2843f;
                const float spCornerDamp = 0.65f;
                const float spFxDamp = 1.0f;
                const float spFxOmega = 24.4949f;
                const float spHoverOmega = 35.0f;
                float halfH = Dimensions.DpF(20f), innerRest = Dimensions.DpF(5f), innerPress = Dimensions.DpF(3f);

                if (!statsPeriodStateSynced)
                {
                    for (int k = 0; k < n; k++)
                    {
                        bool isSel0 = (k == spRow.SelectedChip);
                        statsPeriodPress[k] = 0f; vStatsPeriodPress[k] = 0f;
                        statsPeriodHover[k] = 0f; vStatsPeriodHover[k] = 0f;
                        statsPeriodAct[k] = isSel0 ? 1f : 0f; vStatsPeriodAct[k] = 0f;
                        statsPeriodCornerL[k] = isSel0 ? halfH : (k == 0 ? halfH : innerRest); vStatsPeriodCornerL[k] = 0f;
                        statsPeriodCornerR[k] = isSel0 ? halfH : (k == n - 1 ? halfH : innerRest); vStatsPeriodCornerR[k] = 0f;
                    }
                    statsPeriodStateSynced = true;
                }

                long nowMs = sw.ElapsedMilliseconds;
                for (int k = 0; k < n; k++)
                {
                    bool isSel = (k == spRow.SelectedChip);
                    bool held = (statsPeriodPressedIdx == k && statsPeriodPressInside) ||
                                (statsPeriodPressedIdx < 0 && statsPeriodLastPressedIdx == k && nowMs < statsPeriodPressHoldUntil);
                    spChanged |= Anim.SpringStep(ref statsPeriodPress[k], ref vStatsPeriodPress[k], held ? 1f : 0f, spFastDamp, spFastOmega, dt, 0.002f);
                    float targetL = held ? (k == 0 ? halfH : innerPress) : (isSel ? halfH : (k == 0 ? halfH : innerRest));
                    float targetR = held ? (k == n - 1 ? halfH : innerPress) : (isSel ? halfH : (k == n - 1 ? halfH : innerRest));
                    spChanged |= Anim.SpringStep(ref statsPeriodCornerL[k], ref vStatsPeriodCornerL[k], targetL, spCornerDamp, spFastOmega, dt, 0.04f);
                    spChanged |= Anim.SpringStep(ref statsPeriodCornerR[k], ref vStatsPeriodCornerR[k], targetR, spCornerDamp, spFastOmega, dt, 0.04f);
                    spChanged |= Anim.SpringStep(ref statsPeriodAct[k], ref vStatsPeriodAct[k], isSel ? 1f : 0f, spFxDamp, spFxOmega, dt, 0.003f);
                    spChanged |= Anim.SpringStep(ref statsPeriodHover[k], ref vStatsPeriodHover[k], (statsPeriodHoverIdx == k) ? 1f : 0f, spFxDamp, spHoverOmega, dt, 0.005f);
                }
                if (spChanged) InvalidateRowBounds(spIdx);
            }
        }

        bool fabAnimDirty = false;
        if (ShowLibraryFab && LibraryFabCompactOnScroll)
        {
            float fabTgt = scroll > Dimensions.Dp(48) ? 0f : 1f;
            fabAnimDirty = Anim.SpringStep(ref libFabExpandAnim, ref vLibFabExpandAnim, fabTgt, 0.92f, 22.0f, dt, 0.004f);
            if (fabAnimDirty)
            {
                int maxW = Dimensions.Dp(160);
                int maxH = Dimensions.Dp(76);
                int bot = Math.Max(12, Height - bottomContentPad);
                Invalidate(new Rectangle(Math.Max(0, Width - maxW - Dimensions.Dp(24)), Math.Max(0, bot - maxH), maxW + Dimensions.Dp(24), maxH + Dimensions.Dp(8)));
            }
        }
        else if (libFabExpandAnim != 1f || vLibFabExpandAnim != 0f)
        {
            libFabExpandAnim = 1f;
            vLibFabExpandAnim = 0f;
        }

        if (skeleton || hasBusy || paintedShimmer)
        {
            long nowShMs = sw.ElapsedMilliseconds;
            int minStep = Anim.EcoMode ? 50 : 33;
            if (nowShMs - lastShimmerPaintMs >= minStep)
            {
                lastShimmerPaintMs = nowShMs;
                Invalidate();
            }
            return;
        }
        if (needHqUpgradePass && !IsScrolling)
        {
            needHqUpgradePass = false;
            Invalidate();
        }
        if ((actionDirty || appBarDirty || confettiDirty) && !HasActiveHeroAnim()) UpdateTimer();
        if (spChanged && !HasActiveStatsPeriodAnim()) UpdateTimer();
        if (fabAnimDirty && !HasActiveLibFabAnim()) UpdateTimer();

        if (ArtLoader.DisableImages || (Theme.UiEnhancements && !loadingCur) || Current == null || Rows.Count == 0 || IsScrolling) return;
        if (loadingCur && !Anim.EcoMode) Anim.RequestHighRate();
        long nowRowMs = sw.ElapsedMilliseconds;
        int minRowMs = loadingCur ? (Anim.EcoMode ? 33 : 15) : 24;
        if (nowRowMs - lastTrackRowAnimMs < minRowMs) return;
        lastTrackRowAnimMs = nowRowMs;
        int first = IndexAt(scroll);
        if (first < 0) return;
        int stripW = Math.Min(Width, Dimensions.Dp(120));
        for (int i = first; i < Rows.Count && tops[i] - scroll < Height; i++)
        {
            Row r = Rows[i];
            if (r.T != null && Current != null && r.T.Src == Current.Src)
                Invalidate(new Rectangle(0, tops[i] - scroll, stripW, tops[i + 1] - tops[i]));
        }
    }

    List<Row> ExpandCardGridRows(List<Row> input, out bool hadMultiRowGrid)
    {
        hadMultiRowGrid = false;
        if (input == null) return new List<Row>();
        List<Row> expanded = new List<Row>(input.Count);
        for (int idx = 0; idx < input.Count; idx++)
        {
            Row r = input[idx];
            if (r != null && r.IsCardGrid && r.Cards != null && r.Cards.Count > 0)
            {
                bool isWide = r.Cards[0].IsWidescreen;
                int availW, cols, gap, cardW, artH;
                GetGridMetrics(isWide, out availW, out cols, out gap, out cardW, out artH);
                if (cols > 0 && r.Cards.Count > cols)
                {
                    hadMultiRowGrid = true;
                    for (int start = 0; start < r.Cards.Count; start += cols)
                    {
                        int take = Math.Min(cols, r.Cards.Count - start);
                        List<ShelfCard> slice = new List<ShelfCard>(take);
                        for (int k = 0; k < take; k++) slice.Add(r.Cards[start + k]);
                        Row chunk = new Row();
                        chunk.Head = r.Head;
                        chunk.Sub = r.Sub;
                        chunk.Tag = r.Tag;
                        chunk.IsCardGrid = true;
                        chunk.Cards = slice;
                        chunk.GridHasMoreBelow = (start + take < r.Cards.Count);
                        expanded.Add(chunk);
                    }
                    continue;
                }
            }
            expanded.Add(r);
        }
        return expanded;
    }

    protected override void OnResize(EventArgs e)
    {
        if (sourceRows != null)
        {
            int aw, colsN, colsW, g0, cw0, ah0;
            GetGridMetrics(false, out aw, out colsN, out g0, out cw0, out ah0);
            GetGridMetrics(true, out aw, out colsW, out g0, out cw0, out ah0);
            if (colsN != lastGridCols || colsW != lastGridWideCols)
            {
                lastGridCols = colsN;
                lastGridWideCols = colsW;
                bool hadMulti;
                Rows = ExpandCardGridRows(sourceRows, out hadMulti);
                if (rowHover == null || rowHover.Length != Rows.Count)
                    rowHover = new float[Rows.Count];
                rowsVer++;
                if (gpuPresenter != null) gpuPresenter.ClearTiles();
                artistHitCache.Clear();
            }
        }
        base.OnResize(e);
    }

    public void SetRows(List<Row> rows, bool keepScroll)
    {
        int aw, colsN, colsW, g0, cw0, ah0;
        GetGridMetrics(false, out aw, out colsN, out g0, out cw0, out ah0);
        GetGridMetrics(true, out aw, out colsW, out g0, out cw0, out ah0);
        lastGridCols = colsN;
        lastGridWideCols = colsW;

        bool hadMulti;
        List<Row> expanded = ExpandCardGridRows(rows, out hadMulti);
        sourceRows = hadMulti && rows != null ? new List<Row>(rows) : null;
        Rows = expanded;
        rowsVer++;
        contentVersion++;
        gpuPendingArtRows.Clear();
        if (gpuPresenter != null) gpuPresenter.ClearTiles();
        NotifyViewDirty();
        RecalcTops();
        rowHover = new float[expanded.Count];
        hover = -1;
        sel = -1;
        dragHoriz = false;
        dragHorizRow = -1;
        dragHorizVelX = 0f;
        pendingHorizDirtyRow = -1;
        pendingDragBarDirty = false;
        hoverArtist = false;
        ripples.Clear();
        heroPressedBtn = -1;
        heroLastPressedBtn = -1;
        heroHoverActionBtn = -1;
        heroPressInside = false;
        heroPressHoldUntil = 0;
        lastTopHot = -1;
        lastHeroExtraHot = 0;
        lastLatestHot = 0;
        lastAboutHot = false;
        lastSubHoverRow = -1;
        lastSubHoverItem = -1;
        bool hasStatsPeriod = false;
        if (Rows != null)
        {
            for (int ri = 0; ri < Rows.Count; ri++)
                if (Rows[ri] != null && Rows[ri].IsStatsPeriodBar) { hasStatsPeriod = true; break; }
        }
        if (!hasStatsPeriod)
        {
            statsPeriodStateSynced = false;
            statsPeriodPressedIdx = -1;
            statsPeriodLastPressedIdx = -1;
            statsPeriodPressInside = false;
            statsPeriodPressHoldUntil = 0;
            statsPeriodHoverIdx = -1;
        }
        bool isHeroPage = Rows != null && Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero;
        if (!isHeroPage)
        {
            TrimCachedStrips();
            ReleaseHeroGpuScratch();
        }
        if (isHeroPage)
        {
            bool prevSub = artistSubscribed;
            artistSubscribed = Rows[0].HeroSubscribed;
            if (!keepScroll)
            {
                heroSubColorAnim = artistSubscribed ? 1f : 0f;
                vHeroSubColorAnim = 0f;
                heroAppBarProgress = 0f;
                vHeroAppBarProgress = 0f;
                confetti.Clear();
                confettiActive = false;
                for (int k = 0; k < 4; k++)
                {
                    heroActionPress[k] = 0f;
                    vHeroActionPress[k] = 0f;
                    heroActionHover[k] = 0f;
                    vHeroActionHover[k] = 0f;
                    vHeroActionCornerL[k] = 0f;
                    vHeroActionCornerR[k] = 0f;
                    GetHeroCornerTargets(k, false, out heroActionCornerL[k], out heroActionCornerR[k]);
                }
            }
            else if (!prevSub && artistSubscribed)
            {
                TriggerSubscribeConfetti();
            }
        }
        else
        {
            TrimCachedStrips();
        }
        artistHitCache.Clear();
        dragReorder = false;
        dragReorderRow = -1;
        dragReorderPendingRow = -1;
        dragReorderMoved = false;
        isScrolling = false;
        scrollAnimating = false;
        if (!keepScroll) scroll = 0;
        libFabExpandAnim = (ShowLibraryFab && LibraryFabCompactOnScroll && scroll > Dimensions.Dp(48)) ? 0f : 1f;
        vLibFabExpandAnim = 0f;
        nearEndFor = -1;
        ClampScroll();
        UpdateTimer();
        Invalidate();
        NotifyViewDirty();
    }

    string GetHorizRowKey(int i)
    {
        if (Rows == null || i < 0 || i >= Rows.Count) return "i:" + i.ToString();
        Row r = Rows[i];
        if (r != null && r.IsStatsPeriodBar) return "stats:period";
        if (r != null && !string.IsNullOrEmpty(r.Head)) return "h:" + r.Head;
        if (i > 0 && Rows[i - 1] != null && !string.IsNullOrEmpty(Rows[i - 1].Head)) return "p:" + Rows[i - 1].Head;
        return "i:" + i.ToString();
    }

    public Dictionary<string, float> CaptureHorizScrollState()
    {
        if (Rows == null || Rows.Count == 0) return null;
        Dictionary<string, float> map = null;
        for (int i = 0; i < Rows.Count; i++)
        {
            Row r = Rows[i];
            if (CanHorizScrollRow(r) && r.ScrollX > 0.5f)
            {
                if (map == null) map = new Dictionary<string, float>(StringComparer.Ordinal);
                map[GetHorizRowKey(i)] = r.ScrollX;
            }
        }
        return map;
    }

    public void RestoreScrollState(int targetScrollY, Dictionary<string, float> horizByKey)
    {
        isScrolling = false;
        scrollAnimating = false;
        scroll = Math.Max(0, targetScrollY);
        scrollF = scroll;
        scrollTarget = scroll;
        ClampScroll();
        if (horizByKey != null && horizByKey.Count > 0 && Rows != null)
        {
            for (int i = 0; i < Rows.Count; i++)
            {
                Row r = Rows[i];
                if (!CanHorizScrollRow(r)) continue;
                float sx;
                if (horizByKey.TryGetValue(GetHorizRowKey(i), out sx))
                {
                    r.ScrollX = sx;
                    r.TargetScrollX = sx;
                    r.ScrollXVel = 0f;
                    r.HorizAnimMode = 0;
                    if (r.IsQuickPicksGrid || r.IsSpeedDial) SyncPagedRowFromScrollX(r);
                }
            }
        }
        if (IsArtistHeroPage())
        {
            heroAppBarProgress = ShouldShowHeroAppBar() ? 1f : 0f;
            vHeroAppBarProgress = 0f;
        }
        UpdateTimer();
        Invalidate();
        NotifyViewDirty();
    }

    // ---- column geometry (single source of truth for alignment) ----
    bool IsArtistHeroPage() { return Rows.Count > 0 && Rows[0].Banner && Rows[0].Hero; }
    bool ShowInlineArtistHeart() { return !ArtLoader.DisableImages && !QueueMode && IsArtistHeroPage() && Width >= Dimensions.Dp(960); }
    int MoreBtnSize() { return SongRowComponent.MoreButtonSize(); }
    int MoreX() { return QueueMode ? Width - Dimensions.Dp(4) - SongRowComponent.MorePaddingX(true) - MoreBtnSize() : Width - SongRowComponent.RowMarginX(false) - SongRowComponent.MorePaddingX(false) - MoreBtnSize(); }
    int GetRowMoreX(int i)
    {
        return Width - BarW() - GetRowMarginX(i) - SongRowComponent.MorePaddingX(QueueMode) - MoreBtnSize();
    }
    int GetRowMarginX(int i)
    {
        if (QueueMode) return Dimensions.Dp(4);
        bool grouped = i >= 0 && i < Rows.Count && (Rows[i].AlbumTrackNo > 0 || Rows[i].CardGroupStyle > 0);
        return SongRowComponent.RowMarginX(grouped);
    }
    int GetRowLeadShift()
    {
        if (SelectionMode && !QueueMode) return Dimensions.Dp(26);
        if (ReorderMode && !QueueMode) return Dimensions.Dp(28);
        return 0;
    }
    int GetRowArtX(int i)
    {
        return GetRowMarginX(i) + SongRowComponent.ArtPaddingX(QueueMode) + GetRowLeadShift();
    }
    int GetRowTextX(int i)
    {
        int leadShift = GetRowLeadShift();
        if (i >= 0 && i < Rows.Count && Rows[i].AlbumTrackNo > 0 && !QueueMode)
            return GetRowMarginX(i) + Dimensions.Dp(10) + Dimensions.Dp(36) + Dimensions.Dp(8) + leadShift;
        if (ArtLoader.DisableImages)
            return GetRowMarginX(i) + Dimensions.Dp(14) + leadShift;
        return GetRowArtX(i) + GetRowArtSize() + SongRowComponent.ArtToTextGap;
    }
    int HeartX() { return MoreX() - Dimensions.Dp(34); }

    Rectangle MoreRect(int i)
    {
        return MoreRectAt(i, tops[i] - scroll);
    }
    Rectangle MoreRectAt(int i, int rowY)
    {
        RectangleF rowRf = SongRowComponent.ComputeRowBounds(GetRowMarginX(i), rowY, Width, BarW(), CurrentTrackH);
        return SongRowComponent.ComputeMoreRect(rowRf, QueueMode);
    }
    Rectangle HeartRect(int i)
    {
        return HeartRectAt(i, tops[i] - scroll);
    }
    Rectangle HeartRectAt(int i, int rowY)
    {
        if (!ShowInlineArtistHeart()) return Rectangle.Empty;
        int sz = Dimensions.Dp(30);
        return new Rectangle(GetRowMoreX(i) - Dimensions.Dp(34), rowY + (CurrentTrackH - sz) / 2, sz, sz);
    }

    int TextRight(int i)
    {
        int mx = GetRowMoreX(i);
        if (QueueMode) return mx - Dimensions.Dp(6);
        return ShowInlineArtistHeart() ? HeartX() - Dimensions.Dp(8) : mx - Dimensions.Dp(6);
    }

    List<ArtistHit> ArtistHitsForRow(int i, out float endX)
    {
        return ArtistHitsForRowAt(i, tops[i] - scroll, out endX);
    }

    List<ArtistHit> ArtistHitsForRowAt(int i, int rowY, out float endX)
    {
        endX = 0f;
        if (i < 0 || i >= Rows.Count) return new List<ArtistHit>();
        Track t = Rows[i].T;
        if (t == null || string.IsNullOrEmpty(t.Artist)) return new List<ArtistHit>();

        bool showTrailingHeart = ShowInlineArtistHeart();
        if (artistCacheVer != rowsVer || artistCacheW != Width ||
            artistCacheSel != SelectionMode || artistCacheReorder != ReorderMode ||
            artistCacheQueue != QueueMode || artistCacheInlineHeart != showTrailingHeart || artistCacheNoImg != ArtLoader.DisableImages)
        {
            artistHitCache.Clear();
            artistCacheVer = rowsVer;
            artistCacheW = Width;
            artistCacheSel = SelectionMode;
            artistCacheReorder = ReorderMode;
            artistCacheQueue = QueueMode;
            artistCacheInlineHeart = showTrailingHeart;
            artistCacheNoImg = ArtLoader.DisableImages;
        }

        bool liked = IsLiked != null && IsLiked(t);
        int ds = DownloadState != null ? DownloadState(t) : -1;
        int tx = GetRowTextX(i);
        int subX = tx;
        if (!ArtLoader.DisableImages)
        {
            if (liked && !showTrailingHeart) subX += SongRowComponent.BadgeStep;
            if (ds == 1 || ds == 2) subX += SongRowComponent.BadgeStep;
        }
        int maxW = Math.Max(30, TextRight(i) - subX);

        CachedArtistRow cached;
        if (!artistHitCache.TryGetValue(i, out cached) ||
            !string.Equals(cached.TrackSrc, t.Src, StringComparison.Ordinal) ||
            cached.Liked != liked || cached.DlState != ds ||
            cached.SubX != subX || Math.Abs(cached.MaxW - maxW) > 0.5f)
        {
            List<KeyValuePair<string, string>> parts = Track.SplitArtists(t.Artist, t.Artists, t.IsOnline ? (t.ChannelId ?? "") : "");
            float relEnd;
            List<ArtistHit> relHits = Txt.LayoutArtists(parts, Theme.Small, subX, 0f, maxW, Dimensions.DpF(17f), false, out relEnd);
            cached = new CachedArtistRow
            {
                TrackSrc = t.Src,
                Liked = liked,
                DlState = ds,
                SubX = subX,
                MaxW = maxW,
                RelEndX = relEnd,
                RelHits = relHits
            };
            artistHitCache[i] = cached;
        }

        endX = cached.RelEndX;
        RectangleF rowRf = SongRowComponent.ComputeRowBounds(GetRowMarginX(i), rowY, Width, BarW(), CurrentTrackH);
        RectangleF tmpTitleRf, subRf;
        SongRowComponent.ComputeTextLayout(rowRf, tx, tx + 100, out tmpTitleRf, out subRf);
        float subTopY = subRf.Y;
        List<ArtistHit> res = new List<ArtistHit>(cached.RelHits.Count);
        for (int k = 0; k < cached.RelHits.Count; k++)
        {
            ArtistHit h = cached.RelHits[k];
            h.Rect = new RectangleF(h.Rect.X, subTopY, h.Rect.Width, h.Rect.Height);
            res.Add(h);
        }
        return res;
    }

    int HitArtistHitList(List<ArtistHit> hits, Point p, out ArtistHit matched)
    {
        matched = new ArtistHit();
        if (hits == null) return -1;
        for (int k = 0; k < hits.Count; k++)
        {
            if (hits[k].Rect.Contains(p))
            {
                matched = hits[k];
                return k;
            }
        }
        return -1;
    }
}
