using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// 1:1 port of ui/selection/SelectionTopBar.kt & SelectionToolbar.kt
class SelectionTopBarControl : Control, IUiComponent
{
    int selectedCount;
    bool allSelected;
    int hoverBtn = -1; // 0 = Close, 1 = Select All, 2 = More Actions, 3 = Play, 4 = Add to Playlist
    int downBtn = -1;

    public event EventHandler CloseRequested;
    public event EventHandler SelectAllRequested;
    public event EventHandler MoreActionsRequested;
    public event EventHandler PlaySelectedRequested { add { } remove { } }
    public event EventHandler AddToPlaylistRequested { add { } remove { } }

    public SelectionTopBarControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = AppCursors.Hand;
        Height = Dimensions.TopAppBarHeight;
    }

    public int SelectedCount { get { return selectedCount; } }
    public bool AllSelected { get { return allSelected; } }

    public void UpdateCount(int count, bool isAllSelected)
    {
        selectedCount = Math.Max(0, count);
        allSelected = isAllSelected;
        Invalidate();
    }

    RectangleF CloseRect()
    {
        float s = Dimensions.DpF(40f);
        return new RectangleF(Dimensions.DpF(8f), (Height - s) * 0.5f, s, s);
    }

    RectangleF MoreRect()
    {
        float s = Dimensions.DpF(40f);
        return new RectangleF(Math.Max(Dimensions.DpF(160f), Width - s - Dimensions.DpF(8f)), (Height - s) * 0.5f, s, s);
    }

    RectangleF AllRect()
    {
        float s = Dimensions.DpF(40f);
        RectangleF mr = MoreRect();
        return new RectangleF(Math.Max(Dimensions.DpF(116f), mr.X - s - Dimensions.DpF(4f)), (Height - s) * 0.5f, s, s);
    }

    int HitBtn(Point pt)
    {
        if (CloseRect().Contains(pt.X, pt.Y)) return 0;
        if (AllRect().Contains(pt.X, pt.Y)) return 1;
        if (selectedCount > 0 && MoreRect().Contains(pt.X, pt.Y)) return 2;
        return -1;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitBtn(e.Location);
        if (h != hoverBtn) { hoverBtn = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hoverBtn = -1;
        downBtn = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { downBtn = HitBtn(e.Location); Invalidate(); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        int up = HitBtn(e.Location);
        int pr = downBtn;
        downBtn = -1;
        Invalidate();
        if (e.Button == MouseButtons.Left && up >= 0 && up == pr)
        {
            if (up == 0 && CloseRequested != null) CloseRequested(this, EventArgs.Empty);
            else if (up == 1 && SelectAllRequested != null) SelectAllRequested(this, EventArgs.Empty);
            else if (up == 2 && selectedCount > 0 && MoreActionsRequested != null) MoreActionsRequested(this, EventArgs.Empty);
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        RectangleF rf = new RectangleF(0f, 0f, Width, Height);
        using (SolidBrush bg = new SolidBrush(Theme.Bg))
            g.FillRectangle(bg, rf);

        float cIco = Dimensions.DpF(22f);
        M3Buttons.DrawIconButton(g, CloseRect(), IK.Close, false,
            Color.Transparent, Theme.Text, Color.Transparent, -1f,
            hoverBtn == 0 ? 1f : 0f, downBtn == 0 ? 1f : 0f, true, cIco);

        RectangleF cr = CloseRect();
        RectangleF ar = AllRect();
        RectangleF mr = MoreRect();

        int leftBound = (int)(cr.Right + Dimensions.DpF(8f));
        int rightBound = (int)(ar.X - Dimensions.DpF(6f));
        string title = selectedCount + " selected";
        TextRenderer.DrawText(g, title, Theme.TitleMedium,
            new Rectangle(leftBound, 0, Math.Max(40, rightBound - leftBound), Height),
            Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        M3Buttons.DrawIconButton(g, ar, allSelected ? IK.CheckBoxOn : IK.CheckBoxOff, false,
            Color.Transparent, allSelected ? Theme.Accent : Theme.Muted, Color.Transparent, -1f,
            hoverBtn == 1 ? 1f : 0f, downBtn == 1 ? 1f : 0f, true, cIco);

        bool moreEnabled = selectedCount > 0;
        M3Buttons.DrawIconButton(g, mr, IK.More, false,
            Color.Transparent, Theme.Text, Color.Transparent, -1f,
            moreEnabled && hoverBtn == 2 ? 1f : 0f, moreEnabled && downBtn == 2 ? 1f : 0f, moreEnabled, cIco);
    }

    public void OnThemeChanged()
    {
        if (Visible) Invalidate();
    }

    public void OnScaleChanged()
    {
        if (Visible) Invalidate();
    }
}
