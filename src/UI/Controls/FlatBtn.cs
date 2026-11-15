using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class FlatBtn : Control
{
    public Color Fill = Theme.Container;
    public Color FillHover = Theme.SurfaceTop;
    public Color TextColor = Theme.Text;
    public Color Backdrop = Theme.Surface;
    float hoverAmt, pressAmt;

    public FlatBtn()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        Font = Theme.BodyBold;
    }

    void Hover(float to) { Anim.Run(Anim.K(this, "h"), hoverAmt, to, 140, Anim.Out, delegate(float v) { hoverAmt = v; Invalidate(); }, null); }
    void Press(float to, int ms) { Anim.Run(Anim.K(this, "p"), pressAmt, to, ms, Anim.Out, delegate(float v) { pressAmt = v; Invalidate(); }, null); }

    protected override void OnMouseEnter(EventArgs e) { Hover(1f); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover(0f); Press(0f, 120); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Press(1f, 80); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Press(0f, 200); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Backdrop);
        Color c = Util.Lerp(Fill, FillHover, hoverAmt);
        if (pressAmt > 0.01f) c = Util.Lerp(c, Color.Black, 0.2 * pressAmt);
        using (GraphicsPath p = Gfx.Round(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2))
        using (SolidBrush b = new SolidBrush(c))
            g.FillPath(b, p);
        Txt.Draw(g, Text, Font, TextColor, new RectangleF(0, 0, Width, Height), 1);
    }
}
