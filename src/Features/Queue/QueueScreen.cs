using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

// 1:1 port of ui/player/QueueScreen.kt
partial class QueueView : Control, IUiComponent
{
    public Track Current;
    public int CurrentIndex = -1;
    public string QueueTitle = "";
    public bool Playing;
    public bool ShuffleOn;
    public int RepeatMode;
    public string SleepTimerLabel = "";
    public bool Locked;
    public int FilterMode; // 0=All, 1=UpNext, 2=Liked, 3=Downloaded
    public bool DockedMode { get { return false; } set { } }
    public float ArtCookieAngle = 0f;

    public Func<Track, bool> IsLikedFn;
    public Func<Track, int> DlStateFn;
    public Func<Track, float> DlProgressFn;

    public Action CloseRequested;
    public Action<float> SheetDragChanged;
    public Action SheetDragEnded;
    public Action<bool> LockToggled;
    public Action<bool> AutoplayToggled;
    public Action ClearRequested;
    public Action<int> FilterChanged;
    public Action<int> TrackActivated;
    public Action<int, Point> TrackMoreClicked;
    public Action<int, int, bool> ReorderStep;
    public Action<int, int, bool> ReorderFinished;
    public Action<int> TrackSwipeRemoved;
    public Action<List<int>> BatchPlayRequested;
    public Action<List<int>> BatchAddToPlaylistRequested;
    public Action<List<int>> BatchDownloadRequested;
    public Action<List<int>> BatchRemoveRequested;
    public Action<List<int>> BatchLikeRequested;
    public Action SleepRequested;
    public Action ShuffleRequested;
    public Action LyricsRequested;
    public Action RepeatRequested;
    public Action<Track> VotePlayRequested;
    public Action<Track> VoteQueueNextRequested;
    public int AutoplayStartIndex = -1;
    public List<RadioChip> AutoplayChips = null;
    public int AutoplayChipIndex = 0;
    public bool AutoplayLoading = false;
    public Action<Rectangle> AutoplayFilterRequested;
    public Action AutoplayRefreshRequested;

    private class VoteHit
    {
        public Rectangle Rect;
        public string Kind = "";
        public ListenTogetherSuggestion Sug;
    }

    List<Track> allTracks = new List<Track>();
    List<int> visibleIndices = new List<int>();
    HashSet<int> selectedIndices = new HashSet<int>();
    bool selectMode = false;
    bool voteTabActive = false;
    bool autoplayOn = true;
    float autoplayKnob = 1f;
    bool autoplayKnobInit = false;

    Rectangle[] filterChipRects = new Rectangle[4];

    Rectangle rLockBtn, rSelectBtn, rClearBtn, rCloseSelBtn, rSelectAllBtn;
    Rectangle rTabQueue = Rectangle.Empty, rTabVote = Rectangle.Empty;
    Rectangle rAutoplayRow = Rectangle.Empty;
    Rectangle rAutoplayFilterBtn = Rectangle.Empty;
    Rectangle rAutoplayRefreshBtn = Rectangle.Empty;
    Rectangle rListArea, rBottomBar;
    Rectangle rSleepBtn, rShuffleBtn, rLyricsBtn, rRepeatBtn, rCollapseBtn;
    Rectangle[] batchBtnRects = new Rectangle[5];
    readonly List<VoteHit> voteHits = new List<VoteHit>();
    List<Rectangle> rowRects = new List<Rectangle>();
    List<Rectangle> rowCheckRects = new List<Rectangle>();
    List<Rectangle> rowMoreRects = new List<Rectangle>();
    List<Rectangle> rowDragRects = new List<Rectangle>();

    int scrollY = 0, scrollTarget = 0, maxScrollY = 0;
    int hoverTag = -1;
    int hoverRow = -1;
    float hoverRowAnim = 0f;
    int hoverMoreRow = -1;
    bool hoverOnDrag = false;
    int hoverVoteHit = -1;
    int rippleVisIdx = -1;
    float rippleX = 0f, rippleY = 0f, rippleT = 0f;
    int dragFromVisIdx = -1;
    int dragGrabOffY = 0;
    int dragOrigQi = -1;
    bool dragMoved = false;
    bool dragFinalAboveAutoplay = true;
    int dragCurY = 0;
    System.Windows.Forms.Timer holdTimer;
    bool holdArmed, holdFired;
    int holdQueueIdx = -1;
    Point holdPt;
    readonly TouchScroller touchScroll = new TouchScroller();
    readonly SheetDragDismiss sheetDrag = new SheetDragDismiss();
    float sheetDragAnim = 1f;
    int swipeVisIdx = -1;
    float swipeOffset = 0f;
    bool swipeDragging = false;
    int swipeAnchorX = 0;

    static Font TitleFont { get { return Theme.PxFont("Segoe UI Semibold", 15f, FontStyle.Bold); } }
    static Font HdrTitleFont { get { return Theme.PxFont("Segoe UI Semibold", 16f, FontStyle.Bold); } }
    static Font SecHeadFont { get { return Theme.PxFont("Segoe UI Semibold", 14.5f, FontStyle.Bold); } }
    static Font ChipFont { get { return Theme.PxFont("Segoe UI Semibold", 9.5f, FontStyle.Bold); } }
    static Font RowTitleFont { get { return Theme.PxFont("Segoe UI Semibold", 10.5f, FontStyle.Bold); } }
    static Font RowSubFont { get { return Theme.PxFont("Segoe UI", 9f, FontStyle.Regular); } }
    static Font PillBtnFont { get { return Theme.PxFont("Segoe UI Semibold", 8.0f, FontStyle.Bold); } }

    public QueueView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.SheetBg();
        holdTimer = new System.Windows.Forms.Timer();
        holdTimer.Interval = 450;
        holdTimer.Tick += delegate
        {
            holdTimer.Stop();
            if (!holdArmed || dragFromVisIdx >= 0) return;
            holdArmed = false;
            if (holdQueueIdx >= 0 && holdQueueIdx < allTracks.Count)
            {
                holdFired = true;
                selectMode = true;
                if (selectedIndices.Contains(holdQueueIdx)) selectedIndices.Remove(holdQueueIdx);
                else selectedIndices.Add(holdQueueIdx);
                if (selectedIndices.Count == 0) selectMode = false;
                Invalidate();
            }
        };
    }

    int QueueRowH() { return SongRowComponent.RowHeight; }
    int QueueRowGap() { return 0; }
    int QueueRowStride() { return QueueRowH() + QueueRowGap(); }

    public bool AutoplayOn
    {
        get { return autoplayOn; }
        set
        {
            if (autoplayOn == value && autoplayKnobInit) return;
            autoplayOn = value;
            autoplayKnobInit = true;
            if (!Visible)
            {
                Anim.Cancel(Anim.K(this, "qautoplay"));
                autoplayKnob = value ? 1f : 0f;
            }
            else
            {
                AnimateAutoplayKnob(value);
            }
        }
    }

    void AnimateAutoplayKnob(bool on)
    {
        string ak = Anim.K(this, "qautoplay");
        float target = on ? 1f : 0f;
        Anim.Run(ak, autoplayKnob, target, 200, Anim.InOut,
            delegate(float v) { if (IsDisposed) { Anim.Cancel(ak); return; } autoplayKnob = v; Invalidate(); },
            delegate { if (!IsDisposed) { autoplayKnob = target; Invalidate(); } });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (holdTimer != null)
            {
                holdTimer.Stop();
                holdTimer.Dispose();
                holdTimer = null;
            }
            Anim.Cancel(Anim.K(this, "qscroll"));
            Anim.Cancel(Anim.K(this, "qautoplay"));
            Anim.Cancel(Anim.K(this, "qrip"));
            Anim.Cancel(Anim.K(this, "qhov"));
            CancelSheetDrag();
            DisposeGpuResources();
        }
        base.Dispose(disposing);
    }

    public void CancelSheetDrag()
    {
        Anim.Cancel(Anim.K(this, "qdrag"));
        sheetDrag.Cancel(this);
        sheetDragAnim = 1f;
    }

    bool IsInSheetHandleZone(Point pt)
    {
        return !DockedMode && SheetDragDismiss.IsInHandleZone(new Rectangle(0, 0, Width, Height), pt);
    }

    bool TryEndQueueSheetDrag()
    {
        return sheetDrag.End(this, "qdrag", ref sheetDragAnim,
            delegate(float v) { sheetDragAnim = v; if (SheetDragChanged != null) SheetDragChanged(v); },
            delegate { if (CloseRequested != null) CloseRequested(); },
            delegate { sheetDragAnim = 1f; if (SheetDragEnded != null) SheetDragEnded(); });
    }

    int AutoplayDividerVisIndex(bool inSelection)
    {
        if (inSelection || voteTabActive || visibleIndices.Count == 0) return -1;
        if (!autoplayOn) return visibleIndices.Count;
        if (AutoplayStartIndex >= 0)
        {
            for (int vi = 0; vi < visibleIndices.Count; vi++)
                if (visibleIndices[vi] >= AutoplayStartIndex) return vi;
        }
        return visibleIndices.Count;
    }

    void TriggerRowRipple(int vi, Point pt)
    {
        if (vi < 0 || vi >= rowRects.Count) return;
        Rectangle rr = rowRects[vi];
        rippleVisIdx = vi;
        rippleX = pt.X;
        rippleY = pt.Y - rr.Y;
        rippleT = 0f;
        string rk = Anim.K(this, "qrip");
        Anim.Run(rk, 0f, 1f, 360, Anim.Out,
            delegate(float v) { if (IsDisposed) { Anim.Cancel(rk); return; } rippleT = v; Invalidate(); },
            delegate { if (!IsDisposed) { rippleT = 0f; rippleVisIdx = -1; Invalidate(); } });
    }

    void AnimateHoverRow()
    {
        string hk = Anim.K(this, "qhov");
        hoverRowAnim = 0f;
        Anim.Run(hk, 0f, 1f, 110, Anim.Out,
            delegate(float v) { if (IsDisposed) { Anim.Cancel(hk); return; } hoverRowAnim = v; Invalidate(); },
            delegate { if (!IsDisposed) { hoverRowAnim = 1f; Invalidate(); } });
    }

    int AutoplayDividerHeight(bool inSelection)
    {
        if (inSelection || voteTabActive || visibleIndices.Count == 0) return 0;
        return Dimensions.Dp(44);
    }

    void PerformLiveQueueReorderStep()
    {
        if (dragFromVisIdx < 0 || dragFromVisIdx >= allTracks.Count || allTracks.Count <= 0) return;
        int rowH = QueueRowH();
        int stride = QueueRowStride();
        bool inSel = selectMode || selectedIndices.Count > 0;
        int divVisIdx = AutoplayDividerVisIndex(inSel);
        int divH = AutoplayDividerHeight(inSel);
        int floatTopY = Math.Max(rListArea.Y, Math.Min(Math.Max(rListArea.Y, rListArea.Bottom - rowH), dragCurY - dragGrabOffY));
        int dragCenterRelY = (floatTopY + rowH / 2) - rListArea.Y + scrollY;

        int targetVi;
        bool wantAboveAp;
        bool boundaryChanged;
        if (autoplayOn && AutoplayStartIndex >= 0 && AutoplayStartIndex <= allTracks.Count && divVisIdx >= 0 && divH > 0)
        {
            bool curInAp = dragFromVisIdx >= divVisIdx;
            int divMidY = divVisIdx * stride + divH / 2;
            if (dragCenterRelY < divMidY)
            {
                wantAboveAp = true;
                int maxIdx = curInAp ? divVisIdx : Math.Max(0, divVisIdx - 1);
                targetVi = Math.Max(0, Math.Min(maxIdx, dragCenterRelY / stride));
            }
            else
            {
                wantAboveAp = false;
                int belowRel = dragCenterRelY - divH;
                int minIdx = curInAp ? divVisIdx : Math.Max(0, divVisIdx - 1);
                targetVi = Math.Max(minIdx, Math.Min(allTracks.Count - 1, belowRel / stride));
            }
            boundaryChanged = (curInAp && wantAboveAp) || (!curInAp && !wantAboveAp);
        }
        else
        {
            wantAboveAp = true;
            boundaryChanged = false;
            targetVi = Math.Max(0, Math.Min(allTracks.Count - 1, dragCenterRelY / stride));
        }

        if (targetVi == dragFromVisIdx && !boundaryChanged) return;

        int fromVi = dragFromVisIdx;
        if (targetVi != fromVi)
        {
            Track mv = allTracks[fromVi];
            allTracks.RemoveAt(fromVi);
            allTracks.Insert(targetVi, mv);
            if (CurrentIndex == fromVi) CurrentIndex = targetVi;
            else if (fromVi < CurrentIndex && targetVi >= CurrentIndex) CurrentIndex--;
            else if (fromVi > CurrentIndex && targetVi <= CurrentIndex) CurrentIndex++;
        }
        if (boundaryChanged)
        {
            if (dragFromVisIdx >= divVisIdx && wantAboveAp) AutoplayStartIndex++;
            else AutoplayStartIndex = Math.Max(0, AutoplayStartIndex - 1);
        }
        dragFromVisIdx = targetVi;
        dragMoved = true;
        dragFinalAboveAutoplay = wantAboveAp;
        gpuDataVer++;
        if (ReorderStep != null) ReorderStep(fromVi, targetVi, wantAboveAp);
    }

    void FinishDragReorder()
    {
        if (dragFromVisIdx < 0) return;
        int origQi = dragOrigQi;
        int finalVi = dragFromVisIdx;
        bool moved = dragMoved;
        bool aboveAp = dragFinalAboveAutoplay;
        dragFromVisIdx = -1;
        dragOrigQi = -1;
        dragMoved = false;
        hoverOnDrag = false;
        Cursor = AppCursors.Default;
        Capture = false;
        gpuDataVer++;
        if (moved && ReorderFinished != null)
            ReorderFinished(origQi, finalVi, aboveAp);
        Invalidate();
    }

    int QueueItemTopY(int vi, int stride, int divVisIdx, int divH)
    {
        return rListArea.Y + vi * stride + ((divVisIdx >= 0 && vi >= divVisIdx) ? divH : 0) - scrollY;
    }

    public void InvalidateCurrentCookie()
    {
        if (IsDisposed || !IsHandleCreated || !Visible || voteTabActive || !Theme.UiEnhancements) return;
        if (CurrentIndex < 0 && Current == null) return;
        int rowH = QueueRowH();
        int stride = QueueRowStride();
        bool inSel = selectMode || selectedIndices.Count > 0;
        int divVisIdx = AutoplayDividerVisIndex(inSel);
        int divH = AutoplayDividerHeight(inSel);
        int stripW = Math.Min(rListArea.Width, Dimensions.Dp(110));
        if (stripW <= 0 || rListArea.Height <= 0) return;
        for (int vi = 0; vi < visibleIndices.Count; vi++)
        {
            int qi = visibleIndices[vi];
            bool isCur = (qi == CurrentIndex) || (CurrentIndex < 0 && Current != null && qi >= 0 && qi < allTracks.Count && allTracks[qi].Src == Current.Src);
            if (!isCur) continue;
            int ry = (vi < rowRects.Count) ? rowRects[vi].Y : QueueItemTopY(vi, stride, divVisIdx, divH);
            if (ry + rowH >= rListArea.Y && ry <= rListArea.Bottom)
                Invalidate(new Rectangle(rListArea.X, ry, stripW, rowH));
            break;
        }
    }

    void CancelHold()
    {
        holdArmed = false;
        if (holdTimer != null) holdTimer.Stop();
    }

    public void SetQueue(List<Track> tracks, Track cur, int curIdx)
    {
        allTracks = tracks != null ? new List<Track>(tracks) : new List<Track>();
        Current = cur;
        CurrentIndex = curIdx;
        dragFromVisIdx = -1;
        dragOrigQi = -1;
        dragMoved = false;

        List<int> toRemove = new List<int>();
        foreach (int idx in selectedIndices)
            if (idx < 0 || idx >= allTracks.Count) toRemove.Add(idx);
        for (int i = 0; i < toRemove.Count; i++) selectedIndices.Remove(toRemove[i]);
        if (selectedIndices.Count == 0 && selectMode && allTracks.Count == 0) selectMode = false;

        RebuildVisibleIndices();
        gpuDataVer++;
        Invalidate();
    }

    public void ClearSelection()
    {
        selectMode = false;
        selectedIndices.Clear();
        gpuDataVer++;
        Invalidate();
    }

    void RebuildVisibleIndices()
    {
        visibleIndices.Clear();
        for (int i = 0; i < allTracks.Count; i++)
        {
            Track t = allTracks[i];
            if (t == null) continue;
            if (FilterMode == 1 && CurrentIndex >= 0 && i < CurrentIndex) continue;
            if (FilterMode == 2 && (IsLikedFn == null || !IsLikedFn(t))) continue;
            if (FilterMode == 3 && (DlStateFn == null || DlStateFn(t) != 2)) continue;
            visibleIndices.Add(i);
        }
        gpuDataVer++;
    }


    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (maxScrollY > 0)
        {
            Anim.SmoothScroll(this, "qscroll", scrollY, ref scrollTarget, -e.Delta * 0.85f, maxScrollY, 200,
                delegate(int v) { scrollY = v; Invalidate(); });
        }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (holdArmed && (Math.Abs(e.X - holdPt.X) > 8 || Math.Abs(e.Y - holdPt.Y) > 8))
            CancelHold();
        if (sheetDrag.Move(this, "qdrag", new MouseEventArgs(e.Button, e.Clicks, e.X, Top + e.Y, e.Delta), ref sheetDragAnim,
            delegate
            {
                CancelHold();
                holdQueueIdx = -1;
                hoverTag = -1;
                hoverRow = -1;
                hoverMoreRow = -1;
                hoverVoteHit = -1;
                hoverOnDrag = false;
                Invalidate();
            },
            delegate { if (SheetDragChanged != null) SheetDragChanged(sheetDragAnim); }))
        {
            base.OnMouseMove(e);
            return;
        }
        if (dragFromVisIdx >= 0 && rListArea.Height > 0)
        {
            if (Cursor != AppCursors.Grabbing) Cursor = AppCursors.Grabbing;
            dragCurY = Math.Max(rListArea.Y, Math.Min(rListArea.Bottom, e.Y));
            PerformLiveQueueReorderStep();
            Invalidate();
            return;
        }
        if (!selectMode && !voteTabActive && !Locked && dragFromVisIdx < 0 && holdQueueIdx >= 0 && e.Button == MouseButtons.Left && !touchScroll.Dragging)
        {
            int dxSw = e.X - holdPt.X;
            int dySw = e.Y - holdPt.Y;
            if (!swipeDragging && dxSw < -Dimensions.Dp(12) && Math.Abs(dxSw) > Math.Abs(dySw) * 1.35f)
            {
                int foundVi = -1;
                for (int vi = 0; vi < visibleIndices.Count; vi++)
                    if (visibleIndices[vi] == holdQueueIdx) { foundVi = vi; break; }
                if (foundVi >= 0)
                {
                    touchScroll.Cancel();
                    CancelHold();
                    Anim.Cancel(Anim.K(this, "qswipe"));
                    swipeDragging = true;
                    swipeVisIdx = foundVi;
                    swipeAnchorX = e.X;
                    Capture = true;
                }
            }
            if (swipeDragging)
            {
                float maxSw = Dimensions.DpF(96f);
                swipeOffset = Math.Max(-maxSw, Math.Min(0f, e.X - swipeAnchorX));
                Invalidate();
                return;
            }
        }
        if (touchScroll.Move(this, "qscroll", e, ref scrollY, ref scrollTarget, maxScrollY,
            delegate
            {
                CancelHold();
                holdQueueIdx = -1;
                hoverTag = -1;
                hoverRow = -1;
                hoverMoreRow = -1;
                hoverVoteHit = -1;
                Invalidate();
            },
            delegate { Invalidate(); },
            delegate(int raw, int dy)
            {
                if (!DockedMode && raw < 0 && dy > 0 && touchScroll.StartScroll <= 0.5f)
                {
                    sheetDragAnim = 1f;
                    sheetDrag.Start(this, "qdrag", Top + e.Y, sheetDragAnim, Math.Max(120, Height), true);
                    return true;
                }
                return false;
            }))
        {
            base.OnMouseMove(e);
            return;
        }

        int hi = -1, hr = -1, hm = -1, hv = -1;
        bool hd = false;
        if (rLockBtn.Contains(e.Location)) hi = 1;
        else if (rSelectBtn.Contains(e.Location)) hi = 2;
        else if (rClearBtn.Contains(e.Location)) hi = 3;
        else if (rCloseSelBtn.Contains(e.Location)) hi = 10;
        else if (rSelectAllBtn.Contains(e.Location)) hi = 11;
        else if (!rTabQueue.IsEmpty && rTabQueue.Contains(e.Location)) hi = 20;
        else if (!rTabVote.IsEmpty && rTabVote.Contains(e.Location)) hi = 21;
        else if (!rAutoplayRow.IsEmpty && rAutoplayRow.Contains(e.Location)) hi = 25;
        else if (rSleepBtn.Contains(e.Location)) hi = 40;
        else if (rShuffleBtn.Contains(e.Location)) hi = 41;
        else if (rLyricsBtn.Contains(e.Location)) hi = 42;
        else if (rRepeatBtn.Contains(e.Location)) hi = 43;
        else if (rCollapseBtn.Contains(e.Location)) hi = 45;
        else if (rBottomBar.Contains(e.Location)) hi = -1;
        else
        {
            for (int i = 0; i < 4; i++) if (filterChipRects[i].Contains(e.Location)) { hi = 30 + i; break; }
            if (hi < 0) for (int i = 0; i < 5; i++) if (batchBtnRects[i].Contains(e.Location)) { hi = 50 + i; break; }
            if (hi < 0 && rListArea.Contains(e.Location))
            {
                if (voteTabActive)
                {
                    for (int i = 0; i < voteHits.Count; i++)
                        if (voteHits[i].Rect.Contains(e.Location)) { hv = i; hi = 200 + i; break; }
                }
                else
                {
                    if (!rAutoplayFilterBtn.IsEmpty && rAutoplayFilterBtn.Contains(e.Location))
                    {
                        hi = 26;
                    }
                    else if (!AutoplayLoading && !rAutoplayRefreshBtn.IsEmpty && rAutoplayRefreshBtn.Contains(e.Location))
                    {
                        hi = 27;
                    }
                    else
                    {
                        for (int i = 0; i < rowRects.Count; i++)
                        {
                            if (rowRects[i].Contains(e.Location))
                            {
                                hr = i;
                                hi = 100 + i;
                                if (i < rowMoreRects.Count && rowMoreRects[i].Contains(e.Location)) hm = i;
                                hd = !Locked && FilterMode == 0 && !selectMode && selectedIndices.Count == 0 &&
                                     i < rowDragRects.Count && !rowDragRects[i].IsEmpty && rowDragRects[i].Contains(e.Location);
                                break;
                            }
                        }
                    }
                }
            }
        }
        if (hi < 0 && !hd && IsInSheetHandleZone(e.Location))
            hd = true;
        bool hoverChanged = hi != hoverTag || hr != hoverRow || hm != hoverMoreRow || hv != hoverVoteHit;
        if (hoverChanged || hd != hoverOnDrag)
        {
            bool rowChanged = hr != hoverRow;
            hoverTag = hi;
            hoverRow = hr;
            hoverMoreRow = hm;
            hoverVoteHit = hv;
            hoverOnDrag = hd;
            Cursor = hd ? AppCursors.Grab : (hi >= 0 ? AppCursors.Hand : AppCursors.Default);
            if (rowChanged)
            {
                if (hoverRow >= 0) AnimateHoverRow();
                else { Anim.Cancel(Anim.K(this, "qhov")); hoverRowAnim = 0f; }
            }
            if (hoverChanged) Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hoverOnDrag = false;
        if (hoverTag != -1 || hoverRow != -1 || hoverMoreRow != -1 || hoverVoteHit != -1)
        {
            Anim.Cancel(Anim.K(this, "qhov"));
            hoverRowAnim = 0f;
            hoverTag = -1;
            hoverRow = -1;
            hoverMoreRow = -1;
            hoverVoteHit = -1;
            Cursor = AppCursors.Default;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        CancelHold();
        holdFired = false;
        if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right) return;

        if (e.Button == MouseButtons.Left)
        {
            if (!rTabQueue.IsEmpty && rTabQueue.Contains(e.Location)) { if (voteTabActive) { voteTabActive = false; Anim.ResetScroll(this, "qscroll", ref scrollY, ref scrollTarget); Invalidate(); } return; }
            if (!rTabVote.IsEmpty && rTabVote.Contains(e.Location)) { if (!voteTabActive) { voteTabActive = true; Anim.ResetScroll(this, "qscroll", ref scrollY, ref scrollTarget); Invalidate(); } return; }
            if (!rAutoplayRow.IsEmpty && rAutoplayRow.Contains(e.Location))
            {
                autoplayOn = !autoplayOn;
                autoplayKnobInit = true;
                AnimateAutoplayKnob(autoplayOn);
                if (AutoplayToggled != null) AutoplayToggled(autoplayOn);
                Invalidate();
                return;
            }
            if (rLockBtn.Contains(e.Location)) { Locked = !Locked; if (LockToggled != null) LockToggled(Locked); Invalidate(); return; }
            if (rSelectBtn.Contains(e.Location)) { selectMode = true; Invalidate(); return; }
            if (rClearBtn.Contains(e.Location)) { if (ClearRequested != null) ClearRequested(); return; }
            if (rCloseSelBtn.Contains(e.Location)) { ClearSelection(); return; }
            if (rSelectAllBtn.Contains(e.Location))
            {
                if (selectedIndices.Count >= visibleIndices.Count) selectedIndices.Clear();
                else for (int i = 0; i < visibleIndices.Count; i++) selectedIndices.Add(visibleIndices[i]);
                Invalidate();
                return;
            }
            for (int i = 0; i < 4; i++)
            {
                if (filterChipRects[i].Contains(e.Location))
                {
                    FilterMode = i;
                    Anim.ResetScroll(this, "qscroll", ref scrollY, ref scrollTarget);
                    RebuildVisibleIndices();
                    if (FilterChanged != null) FilterChanged(i);
                    Invalidate();
                    return;
                }
            }
            for (int i = 0; i < 5; i++)
            {
                if (batchBtnRects[i].Contains(e.Location) && selectedIndices.Count > 0)
                {
                    List<int> sel = new List<int>(selectedIndices);
                    sel.Sort();
                    if (i == 0 && BatchPlayRequested != null) BatchPlayRequested(sel);
                    else if (i == 1 && BatchAddToPlaylistRequested != null) BatchAddToPlaylistRequested(sel);
                    else if (i == 2 && BatchDownloadRequested != null) BatchDownloadRequested(sel);
                    else if (i == 3 && BatchRemoveRequested != null) { BatchRemoveRequested(sel); ClearSelection(); }
                    else if (i == 4 && BatchLikeRequested != null) BatchLikeRequested(sel);
                    return;
                }
            }

            if (rSleepBtn.Contains(e.Location))   { if (SleepRequested != null) SleepRequested(); return; }
            if (rShuffleBtn.Contains(e.Location)) { if (ShuffleRequested != null) ShuffleRequested(); return; }
            if (rLyricsBtn.Contains(e.Location))  { if (LyricsRequested != null) LyricsRequested(); return; }
            if (rRepeatBtn.Contains(e.Location))  { if (RepeatRequested != null) RepeatRequested(); return; }
            if (rCollapseBtn.Contains(e.Location)) { if (CloseRequested != null) CloseRequested(); return; }
            if (rBottomBar.Contains(e.Location)) return;
            if (!DockedMode && !rListArea.Contains(e.Location))
            {
                sheetDragAnim = 1f;
                sheetDrag.Start(this, "qdrag", Top + e.Y, sheetDragAnim, Math.Max(120, Height), IsInSheetHandleZone(e.Location));
                return;
            }
        }

        if (rListArea.Contains(e.Location))
        {
            if (e.Button == MouseButtons.Left)
                touchScroll.Begin(this, "qscroll", e.Location, scrollY, maxScrollY);
            if (voteTabActive)
            {
                if (e.Button == MouseButtons.Left)
                {
                    for (int i = 0; i < voteHits.Count; i++)
                    {
                        VoteHit vh = voteHits[i];
                        if (!vh.Rect.Contains(e.Location) || vh.Sug == null) continue;
                        if (vh.Kind == "play")
                        {
                            Track tr = Track.FromOnline(vh.Sug.TrackId, vh.Sug.Title, vh.Sug.Artist, vh.Sug.DurationSec);
                            ListenTogetherService.ApproveSuggestion(vh.Sug.TrackId);
                            if (VotePlayRequested != null) VotePlayRequested(tr);
                        }
                        else if (vh.Kind == "next")
                        {
                            Track tr = Track.FromOnline(vh.Sug.TrackId, vh.Sug.Title, vh.Sug.Artist, vh.Sug.DurationSec);
                            ListenTogetherService.ApproveSuggestion(vh.Sug.TrackId);
                            if (VoteQueueNextRequested != null) VoteQueueNextRequested(tr);
                        }
                        else if (vh.Kind == "reject")
                        {
                            ListenTogetherService.RejectSuggestion(vh.Sug.TrackId, "Declined by host");
                        }
                        else if (vh.Kind == "vote")
                        {
                            Track tr = Track.FromOnline(vh.Sug.TrackId, vh.Sug.Title, vh.Sug.Artist, vh.Sug.DurationSec);
                            ListenTogetherService.SuggestTrackToRoom(tr);
                        }
                        Invalidate();
                        return;
                    }
                }
                return;
            }
            if (e.Button == MouseButtons.Left && !rAutoplayFilterBtn.IsEmpty && rAutoplayFilterBtn.Contains(e.Location))
            {
                if (AutoplayFilterRequested != null) AutoplayFilterRequested(rAutoplayFilterBtn);
                return;
            }
            if (e.Button == MouseButtons.Left && !AutoplayLoading && !rAutoplayRefreshBtn.IsEmpty && rAutoplayRefreshBtn.Contains(e.Location))
            {
                if (AutoplayRefreshRequested != null) AutoplayRefreshRequested();
                return;
            }
            for (int vi = 0; vi < rowRects.Count && vi < visibleIndices.Count; vi++)
            {
                if (!rowRects[vi].Contains(e.Location)) continue;
                int qi = visibleIndices[vi];

                if (e.Button == MouseButtons.Right)
                {
                    if (TrackMoreClicked != null) TrackMoreClicked(qi, PointToScreen(e.Location));
                    return;
                }
                if (rowDragRects[vi].Contains(e.Location) && !Locked && FilterMode == 0)
                {
                    int divVisIdx = AutoplayDividerVisIndex(selectMode || selectedIndices.Count > 0);
                    dragFromVisIdx = vi;
                    dragOrigQi = visibleIndices[vi];
                    dragGrabOffY = Math.Max(0, Math.Min(QueueRowH(), e.Y - rowRects[vi].Y));
                    dragCurY = e.Y;
                    dragMoved = false;
                    dragFinalAboveAutoplay = !(autoplayOn && divVisIdx >= 0 && vi >= divVisIdx);
                    Cursor = AppCursors.Grabbing;
                    Capture = true;
                    Invalidate();
                    return;
                }
                if (rowMoreRects[vi].Contains(e.Location))
                {
                    if (TrackMoreClicked != null) TrackMoreClicked(qi, PointToScreen(new Point(rowMoreRects[vi].Right, rowMoreRects[vi].Bottom)));
                    return;
                }
                TriggerRowRipple(vi, e.Location);
                if (selectMode || selectedIndices.Count > 0 || rowCheckRects[vi].Contains(e.Location) && (selectMode || selectedIndices.Count > 0))
                {
                    if (selectedIndices.Contains(qi)) selectedIndices.Remove(qi);
                    else selectedIndices.Add(qi);
                    if (selectedIndices.Count == 0) selectMode = false;
                    Invalidate();
                    return;
                }
                holdQueueIdx = qi;
                holdPt = e.Location;
                holdArmed = true;
                holdTimer.Stop();
                holdTimer.Start();
                return;
            }
            if (e.Button == MouseButtons.Left && maxScrollY <= 0 && !DockedMode)
            {
                sheetDragAnim = 1f;
                sheetDrag.Start(this, "qdrag", Top + e.Y, sheetDragAnim, Math.Max(120, Height), false);
                return;
            }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        CancelHold();
        if (TryEndQueueSheetDrag())
        {
            holdQueueIdx = -1;
            base.OnMouseUp(e);
            return;
        }
        if (swipeDragging)
        {
            touchScroll.Cancel();
            int swVi = swipeVisIdx;
            float swOff = swipeOffset;
            swipeDragging = false;
            Capture = false;
            holdQueueIdx = -1;
            if (swOff <= -Dimensions.DpF(64f) && swVi >= 0 && swVi < visibleIndices.Count && TrackSwipeRemoved != null)
            {
                swipeVisIdx = -1;
                swipeOffset = 0f;
                TrackSwipeRemoved(visibleIndices[swVi]);
            }
            else
            {
                Anim.Run(Anim.K(this, "qswipe"), swOff, 0f, 150, Anim.OutQuart,
                    delegate(float v) { if (!IsDisposed) { swipeOffset = v; Invalidate(); } },
                    delegate { if (!IsDisposed) { swipeOffset = 0f; swipeVisIdx = -1; Invalidate(); } });
            }
            Invalidate();
            base.OnMouseUp(e);
            return;
        }
        if (touchScroll.End(this, "qscroll", ref scrollY, ref scrollTarget, maxScrollY,
            delegate(int v) { scrollY = v; Invalidate(); }))
        {
            holdQueueIdx = -1;
            Invalidate();
            base.OnMouseUp(e);
            return;
        }
        if (holdFired)
        {
            holdFired = false;
            return;
        }
        if (dragFromVisIdx >= 0)
        {
            FinishDragReorder();
            base.OnMouseUp(e);
            return;
        }
        if (e.Button == MouseButtons.Left && rListArea.Contains(e.Location) && holdQueueIdx >= 0 && !selectMode && selectedIndices.Count == 0)
        {
            int qi = holdQueueIdx;
            holdQueueIdx = -1;
            if (TrackActivated != null) TrackActivated(qi);
        }
        holdQueueIdx = -1;
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (sheetDrag.Active && !Capture)
            TryEndQueueSheetDrag();
        else if (dragFromVisIdx >= 0 && !Capture)
            FinishDragReorder();
        base.OnMouseCaptureChanged(e);
    }

    public void OnThemeChanged()
    {
        if (BackColor != Theme.Bg) BackColor = Theme.Bg;
        if (Visible) Invalidate();
    }

    public void OnScaleChanged()
    {
        if (Visible) Invalidate();
    }
}
