using System;
using System.Drawing;
using System.Windows.Forms;

// Reusable O(log N) virtualized vertical list base control with prefix-sum layout,
// exponential smooth scrolling, wheel routing, and Anim frame ticks.
abstract class VirtualListView : Control
{
    protected int scroll;
    protected int scrollTarget;
    protected int contentH;
    protected int maxRowH;
    protected int bottomContentPad;
    protected float scrollF;
    protected bool scrollAnimating;
    protected bool isScrolling;
    protected bool touchDraggingY;
    protected float touchFlingVelY;
    protected int[] tops = new int[1];
    protected Func<float, bool> frameSub;

    public Action ViewDirty;
    public Action ViewFlush;

    public int ScrollY { get { return scroll; } }
    public int ContentHeight { get { return contentH; } }
    public int ScrollOffset { get { return scroll; } }
    public int ScrollMax { get { return Math.Max(0, contentH - Height); } }

    public int BottomContentPad
    {
        get { return bottomContentPad; }
        set
        {
            int v = Math.Max(0, value);
            if (bottomContentPad == v) return;
            bottomContentPad = v;
            RecalcTops();
            Invalidate();
        }
    }

    public virtual bool IsScrolling { get { return isScrolling || touchDraggingY || Math.Abs(touchFlingVelY) > 1f; } }

    protected abstract int ItemCount { get; }
    protected abstract int GetItemHeight(int index);
    protected virtual int ContentTailPadding { get { return 16; } }
    protected virtual bool NeedsAdditionalFrameTick() { return false; }
    protected virtual bool OnVirtualFrameTick(float dt) { return false; }
    protected virtual void OnScrollSettled() { }
    protected virtual bool HandleHorizontalWheel(int delta, Point clientPt) { return false; }
    protected virtual bool HandleShiftWheel(int delta, Point clientPt) { return false; }

    protected VirtualListView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        TabStop = true;
        frameSub = OnBaseFrameTick;
        Anim.Subscribe(frameSub, Anim.RateTier.Ambient);
    }

    protected void NotifyViewDirty()
    {
        if (ViewDirty != null) ViewDirty();
    }

    protected int BarW() { return 0; }

    protected void RecalcTops()
    {
        int n = ItemCount;
        tops = new int[n + 1];
        int y = 0;
        int maxH = 0;
        for (int i = 0; i < n; i++)
        {
            tops[i] = y;
            int h = GetItemHeight(i);
            if (h > maxH) maxH = h;
            y += h;
        }
        tops[n] = y;
        maxRowH = maxH;
        contentH = y + ContentTailPadding + bottomContentPad;
        ClampScroll();
    }

    protected int IndexAt(int yy)
    {
        int n = ItemCount;
        if (n == 0 || yy < 0 || tops == null || tops.Length <= n || yy >= tops[n]) return -1;
        int lo = 0;
        int hi = n - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (tops[mid] <= yy) lo = mid;
            else hi = mid - 1;
        }
        return lo;
    }

    protected void ClampScroll()
    {
        int prev = scroll;
        int max = Math.Max(0, contentH - Height);
        if (scroll > max) scroll = max;
        if (scroll < 0) scroll = 0;
        scrollF = scroll;
        scrollTarget = scroll;
        if (scroll != prev) NotifyViewDirty();
    }

    protected void SmoothTo(int target)
    {
        touchFlingVelY = 0f;
        int max = Math.Max(0, contentH - Height);
        target = Math.Max(0, Math.Min(max, target));
        if (!scrollAnimating) scrollF = scroll;
        scrollTarget = target;
        if (Math.Abs(target - scrollF) < 0.35f)
        {
            scrollF = target;
            scroll = target;
            scrollAnimating = false;
            isScrolling = false;
            Invalidate();
            NotifyViewDirty();
            return;
        }
        isScrolling = true;
        scrollAnimating = true;
        Anim.Boost(450);
        Anim.Wake();
    }

    public void ScrollToTop()
    {
        SmoothTo(0);
    }

    public void ScrollWheelDelta(int delta)
    {
        SmoothTo(scrollTarget - (int)(delta * 0.85));
    }

    protected bool NeedFrameTick()
    {
        return scrollAnimating || Math.Abs(touchFlingVelY) > 1f || NeedsAdditionalFrameTick();
    }

    protected void UpdateTimer()
    {
        if (NeedFrameTick() && Visible) Anim.Wake();
    }

    bool OnBaseFrameTick(float dt)
    {
        if (IsDisposed || !IsHandleCreated || !Visible) return false;
        if (scrollAnimating)
        {
            float diff = scrollTarget - scrollF;
            if (Math.Abs(diff) < 0.35f)
            {
                scrollF = scrollTarget;
                scroll = scrollTarget;
                scrollAnimating = false;
                isScrolling = false;
                Invalidate();
                NotifyViewDirty();
                OnScrollSettled();
            }
            else
            {
                float k = 1f - (float)Math.Exp(-dt * 15.0f);
                scrollF += diff * k;
                int ns = (int)Math.Round(scrollF);
                if (ns != scroll)
                {
                    scroll = ns;
                    NotifyViewDirty();
                    Invalidate();
                }
            }
        }

        if (!touchDraggingY && Math.Abs(touchFlingVelY) > 12f)
        {
            int max = Math.Max(0, contentH - Height);
            scrollF += touchFlingVelY * dt;
            touchFlingVelY *= (float)Math.Exp(-dt * 5.2f);
            bool hitBound = false;
            if (scrollF <= 0f) { scrollF = 0f; hitBound = true; }
            else if (scrollF >= max) { scrollF = max; hitBound = true; }
            int ns = (int)Math.Round(scrollF);
            scrollTarget = ns;
            if (ns != scroll)
            {
                scroll = ns;
                NotifyViewDirty();
                Invalidate();
            }
            if (hitBound || Math.Abs(touchFlingVelY) <= 12f)
            {
                touchFlingVelY = 0f;
                isScrolling = false;
                Invalidate();
                NotifyViewDirty();
                OnScrollSettled();
            }
            else
            {
                isScrolling = true;
                Anim.RequestHighRate();
            }
        }

        bool subHighRate = OnVirtualFrameTick(dt);
        if (scrollAnimating || Math.Abs(touchFlingVelY) > 1f || subHighRate)
            Anim.RequestHighRate();
        return NeedFrameTick();
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_MOUSEHWHEEL = 0x020E;
        if (m.Msg == WM_MOUSEHWHEEL && Visible)
        {
            int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            Point scrPt = m.LParam != IntPtr.Zero
                ? new Point((short)(m.LParam.ToInt32() & 0xFFFF), (short)((m.LParam.ToInt32() >> 16) & 0xFFFF))
                : Cursor.Position;
            if (delta != 0 && HandleHorizontalWheel(delta, PointToClient(scrPt)))
            {
                m.Result = IntPtr.Zero;
                return;
            }
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (ModifierKeys == Keys.Shift)
        {
            Point p = PointToClient(Cursor.Position);
            if (HandleShiftWheel(e.Delta, p))
                return;
        }
        SmoothTo(scrollTarget - (int)(e.Delta * 0.85));
        base.OnMouseWheel(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && NeedFrameTick()) Anim.Wake();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RecalcTops();
        NotifyViewDirty();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (frameSub != null)
            {
                Anim.Unsubscribe(frameSub);
                frameSub = null;
            }
        }
        base.Dispose(disposing);
    }
}
