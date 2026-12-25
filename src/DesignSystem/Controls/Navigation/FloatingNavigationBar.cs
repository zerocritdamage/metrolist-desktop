using System;
using System.Drawing;
using System.Windows.Forms;

class FloatingNavBarControl : Control, IUiComponent
{
    static readonly M3NavDestination[] ClassicItems = new M3NavDestination[]
    {
        new M3NavDestination(IK.Home, "Home"),
        new M3NavDestination(IK.Search, "Search"),
        new M3NavDestination(IK.Library, "Library")
    };
    int activeTab; // 0 = Home, 1 = Search, 2 = Library
    float classicPillAnim = 1f;
    int hoverIdx = -1;
    int downIdx = -1;

    public event Action<int> TabSelected;

    public FloatingNavBarControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = AppCursors.Hand;
        Height = Dimensions.ClassicNavBarHeight;
    }

    public int ActiveTab { get { return activeTab; } }

    public void SetActiveTab(int tab)
    {
        if (tab < 0 || tab > 2) tab = 0;
        int prev = activeTab;
        activeTab = tab;
        if (hoverIdx != -1 && IsHandleCreated && !ClientRectangle.Contains(PointToClient(Cursor.Position)))
        {
            hoverIdx = -1;
            downIdx = -1;
        }
        if (prev != activeTab && IsHandleCreated)
        {
            classicPillAnim = 0f;
            Anim.Run(Anim.K(this, "classicPill"), 0f, 1f, 220, Anim.OutQuart,
                delegate(float v) { if (IsDisposed) return; classicPillAnim = v; Invalidate(); }, null);
        }
        Invalidate();
    }

    public void ApplyTheme()
    {
        if (BackColor != Theme.Bg) BackColor = Theme.Bg;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    int HitIndex(Point pt)
    {
        return M3NavigationBar.HitTestClassic(new RectangleF(0f, 0f, Width, Height), ClassicItems.Length, pt);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitIndex(e.Location);
        if (h != hoverIdx)
        {
            hoverIdx = h;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible)
        {
            hoverIdx = -1;
            downIdx = -1;
        }
        base.OnVisibleChanged(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hoverIdx = -1;
        downIdx = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            downIdx = HitIndex(e.Location);
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        int up = HitIndex(e.Location);
        int pressed = downIdx;
        downIdx = -1;
        Invalidate();
        if (e.Button == MouseButtons.Left && up >= 0 && up == pressed && TabSelected != null)
            TabSelected(up);
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Theme.SurfaceContainer);
        M3NavigationBar.DrawClassic(g, new RectangleF(0f, 0f, Width, Height), ClassicItems, activeTab, hoverIdx, downIdx, classicPillAnim);
    }

    public void OnThemeChanged()
    {
        if (Visible) ApplyTheme();
    }

    public void OnScaleChanged()
    {
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Anim.Cancel(Anim.K(this, "classicPill"));
        }
        base.Dispose(disposing);
    }
}
