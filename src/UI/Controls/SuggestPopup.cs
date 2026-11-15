using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// ===============================================================
//  Dropdown with search suggestions under the search box (recent searches, YouTube search queries)
// ===============================================================
class Suggestion
{
    public int Kind = 0;                // 0 artist, 1 track, 2 search query
    public string Text = "", Sub = "";
    public Track T = null;
}

class SuggestPopup : Control
{
    public List<Suggestion> Items = new List<Suggestion>();
    public int Selected = -1;
    public Action<Suggestion> Picked;

    int hover = -1;
    const int RowH = 34;

    public SuggestPopup()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
        Visible = false;
        Cursor = Cursors.Hand;
    }

    public void SetItems(List<Suggestion> l)
    {
        Items = l ?? new List<Suggestion>();
        Selected = -1;
        hover = -1;
        Height = Items.Count * RowH + 12;
        Visible = Items.Count > 0;
        if (Visible) BringToFront();
        Invalidate();
    }

    public new void Move(int delta)
    {
        if (Items.Count == 0) return;
        Selected = Selected + delta;
        if (Selected < 0) Selected = Items.Count - 1;
        if (Selected >= Items.Count) Selected = 0;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = (e.Y - 6) / RowH;
        if (h < 0 || h >= Items.Count) h = -1;
        if (h != hover) { hover = h; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hover != -1) { hover = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        int idx = (e.Y - 6) / RowH;
        if (idx >= 0 && idx < Items.Count && Picked != null) Picked(Items[idx]);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (Brush b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, ClientRectangle);
        using (GraphicsPath p = Gfx.Round(new Rectangle(0, 0, Width - 1, Height - 1), 8))
        {
            using (Brush b = new SolidBrush(Theme.Surface)) g.FillPath(b, p);
            using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
        }

        for (int i = 0; i < Items.Count; i++)
        {
            Suggestion it = Items[i];
            int y = 6 + i * RowH;
            Rectangle r = new Rectangle(6, y, Width - 12, RowH);

            bool sel = i == Selected || (Selected < 0 && i == hover);
            if (sel)
            {
                using (GraphicsPath rp = Gfx.Round(r, 6))
                using (Brush b = new SolidBrush(Theme.SurfaceHigh))
                    g.FillPath(b, rp);
            }

            IK ik = it.Kind == 0 ? IK.Person : (it.Kind == 1 ? IK.Note : IK.Search);
            Ico.Draw(g, ik, new RectangleF(r.Left + 8, r.Top + (RowH - 14) / 2, 14, 14), sel ? Theme.Text : Theme.Muted);

            int tx = r.Left + 32;
            using (Brush b = new SolidBrush(Theme.Text))
                g.DrawString(it.Text, Theme.Body, b, tx, r.Top + (RowH - 16) / 2);

            if (!string.IsNullOrEmpty(it.Sub))
            {
                using (Brush b = new SolidBrush(Theme.Muted))
                {
                    SizeF sz = g.MeasureString(it.Sub, Theme.Small);
                    g.DrawString(it.Sub, Theme.Small, b, r.Right - sz.Width - 10, r.Top + (RowH - (int)sz.Height) / 2);
                }
            }
        }
    }
}
