using System;
using System.Drawing;
using System.Windows.Forms;

// Shared touch drag-scroll and inertial fling controller for non-VirtualListView scrollable surfaces.
sealed class TouchScroller
{
    bool pending;
    bool dragging;
    Point downPt;
    int anchorY;
    float startScroll;
    float velY;
    int lastTick;

    public bool Pending { get { return pending; } }
    public bool Dragging { get { return dragging; } }
    public float Velocity { get { return velY; } }
    public Point DownPoint { get { return downPt; } }
    public float StartScroll { get { return startScroll; } }

    public void Begin(Control owner, string animName, Point pt, float currentScroll, float maxScroll)
    {
        if (maxScroll <= 0f) return;
        Anim.Cancel(Anim.K(owner, animName));
        pending = true;
        dragging = false;
        downPt = pt;
        anchorY = pt.Y;
        startScroll = currentScroll;
        velY = 0f;
        lastTick = Environment.TickCount;
    }

    public void Cancel()
    {
        pending = false;
        dragging = false;
        velY = 0f;
    }

    void UpdateVelocity(float deltaScroll)
    {
        int nowTick = Environment.TickCount;
        int dtMs = unchecked(nowTick - lastTick);
        if (dtMs >= 1 && dtMs <= 120)
        {
            float instVel = (float)(deltaScroll / (dtMs / 1000.0));
            velY = velY * 0.55f + instVel * 0.45f;
        }
        else if (Math.Abs(deltaScroll) < 0.001f)
        {
            velY = 0f;
        }
        lastTick = nowTick;
    }

    float ComputeFlingDelta()
    {
        int idleMs = unchecked(Environment.TickCount - lastTick);
        if (idleMs > 85 || Math.Abs(velY) <= 80f) return 0f;
        float cap = Dimensions.DpF(480f);
        return Math.Max(-cap, Math.Min(cap, velY * 0.24f));
    }

    public bool Move(Control owner, string animName, MouseEventArgs e,
        ref int scroll, ref int scrollTarget, int maxScroll,
        Action onDragStart, Action onScrolled)
    {
        return Move(owner, animName, e, ref scroll, ref scrollTarget, maxScroll, onDragStart, onScrolled, null);
    }

    public bool Move(Control owner, string animName, MouseEventArgs e,
        ref int scroll, ref int scrollTarget, int maxScroll,
        Action onDragStart, Action onScrolled, Func<int, int, bool> onPullPastTop)
    {
        if (!pending || e.Button != MouseButtons.Left || maxScroll <= 0) return false;
        int dyTotal = e.Y - downPt.Y;
        int dxTotal = e.X - downPt.X;
        int vThresh = Math.Max(6, Dimensions.Dp(6));
        if (!dragging && Math.Abs(dyTotal) > vThresh && Math.Abs(dyTotal) >= Math.Abs(dxTotal))
        {
            dragging = true;
            anchorY = e.Y;
            startScroll = scroll;
            velY = 0f;
            lastTick = Environment.TickCount;
            owner.Capture = true;
            owner.Cursor = AppCursors.Default;
            if (onDragStart != null) onDragStart();
            if (onPullPastTop != null && scroll <= 0 && dyTotal > 0 && onPullPastTop(-dyTotal, dyTotal))
            {
                Cancel();
                return true;
            }
        }
        if (dragging)
        {
            int raw = (int)Math.Round(startScroll) - (e.Y - anchorY);
            if (onPullPastTop != null && raw < 0 && dyTotal > 0 && startScroll <= 0.5f && onPullPastTop(raw, dyTotal))
            {
                Cancel();
                return true;
            }
            int prevS = scroll;
            int nextS = Math.Max(0, Math.Min(maxScroll, raw));
            UpdateVelocity(nextS - prevS);
            owner.Cursor = AppCursors.Default;
            if (nextS != prevS)
            {
                Anim.SetScrollDirect(owner, animName, ref scroll, ref scrollTarget, nextS, maxScroll);
                if (onScrolled != null) onScrolled();
            }
            return true;
        }
        return false;
    }

    public bool End(Control owner, string animName,
        ref int scroll, ref int scrollTarget, int maxScroll,
        Action<int> applyScroll)
    {
        pending = false;
        if (!dragging) return false;
        dragging = false;
        owner.Capture = false;
        float flingDelta = maxScroll > 0 ? ComputeFlingDelta() : 0f;
        velY = 0f;
        if (Math.Abs(flingDelta) > 0.5f)
            Anim.SmoothScroll(owner, animName, scroll, ref scrollTarget, flingDelta, maxScroll, 280, applyScroll);
        return true;
    }

    public bool MoveF(Control owner, string animName, MouseEventArgs e,
        ref float scroll, ref float scrollTarget, float maxScroll, int threshPx,
        Action onDragStart, Action onScrolled, Func<float, int, bool> onPullPastTop)
    {
        if (!pending || e.Button != MouseButtons.Left || maxScroll <= 0.5f) return false;
        int dy = e.Y - downPt.Y;
        if (!dragging && Math.Abs(dy) > threshPx)
        {
            dragging = true;
            anchorY = e.Y;
            startScroll = scroll;
            velY = 0f;
            lastTick = Environment.TickCount;
            owner.Capture = true;
            if (onDragStart != null) onDragStart();
            if (onPullPastTop != null && scroll <= 0.5f && dy > 0 && onPullPastTop(-dy, dy))
            {
                Cancel();
                return true;
            }
        }
        if (dragging)
        {
            float raw = startScroll - (e.Y - anchorY);
            if (onPullPastTop != null && onPullPastTop(raw, dy))
            {
                Cancel();
                return true;
            }
            float prevS = scroll;
            float nextS = Math.Max(0f, Math.Min(maxScroll, raw));
            UpdateVelocity(nextS - prevS);
            if (Math.Abs(nextS - prevS) > 0.25f)
            {
                Anim.SetScrollDirectF(owner, animName, ref scroll, ref scrollTarget, nextS, maxScroll);
                if (onScrolled != null) onScrolled();
            }
            return true;
        }
        return false;
    }

    public bool EndF(Control owner, string animName,
        ref float scroll, ref float scrollTarget, float maxScroll,
        Action<float> applyScroll)
    {
        pending = false;
        if (!dragging) return false;
        dragging = false;
        owner.Capture = false;
        float flingDelta = maxScroll > 0.5f ? ComputeFlingDelta() : 0f;
        velY = 0f;
        if (Math.Abs(flingDelta) > 0.5f)
            Anim.SmoothScrollF(owner, animName, scroll, ref scrollTarget, flingDelta, maxScroll, 280, applyScroll);
        return true;
    }
}
