using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

class FlatBtn : Control
{
    public Color Fill = Theme.Container;
    public Color FillHover = Theme.SurfaceTop;
    public Color TextColor = Theme.Text;
    public Color Backdrop = Theme.Surface;
    public M3ButtonStyle? Style = null;
    public Color Outline = Color.Transparent;
    public IK? Icon = null;
    public bool IconFilled = false;
    public float CornerRadius = -1f;
    float hoverAmt, pressAmt;

    public FlatBtn()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = AppCursors.Hand;
        Font = Theme.BodyBold;
    }

    void Hover(float to)
    {
        int lastQ = (int)Math.Round(hoverAmt * 8f);
        Anim.Run(Anim.K(this, "h"), hoverAmt, to, 140, Anim.Out, delegate(float v)
        {
            if (IsDisposed) return;
            hoverAmt = v;
            int q = (int)Math.Round(v * 8f);
            if (q != lastQ || Math.Abs(v - to) < 0.001f) { lastQ = q; Invalidate(); }
        }, null);
    }
    void Press(float to, int ms) { Anim.Run(Anim.K(this, "p"), pressAmt, to, ms, Anim.Out, delegate(float v) { if (IsDisposed) return; pressAmt = v; Invalidate(); }, null); }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Anim.Cancel(Anim.K(this, "h"));
            Anim.Cancel(Anim.K(this, "p"));
        }
        base.Dispose(disposing);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Cursor = Enabled ? AppCursors.Hand : AppCursors.Default;
        if (!Enabled) { hoverAmt = 0f; pressAmt = 0f; }
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnMouseEnter(EventArgs e) { if (Enabled) Hover(1f); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover(0f); Press(0f, 120); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (Enabled) Press(1f, 80); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Press(0f, 200); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        if (!(Backdrop.ToArgb() == Theme.Bg.ToArgb() && Theme.DrawCustomBgForControl(g, this, Backdrop)))
            g.Clear(Backdrop);

        Color fillCol;
        Color fgCol;
        Color outlineCol;
        bool elevated = Style.HasValue && Style.Value == M3ButtonStyle.Elevated;
        if (Style.HasValue)
        {
            M3ButtonColors mc = M3ButtonColors.Resolve(Style.Value);
            fillCol = Enabled ? mc.Container : mc.DisabledContainer;
            fgCol = Enabled ? mc.Content : mc.DisabledContent;
            outlineCol = Enabled ? mc.Outline : (mc.Outline.A > 0 ? Color.FromArgb(64, Theme.OutlineVariant) : Color.Transparent);
        }
        else
        {
            fillCol = Enabled ? Fill : Util.Lerp(Backdrop, Fill, 0.38f);
            fgCol = Enabled ? TextColor : Util.Lerp(Backdrop, TextColor, 0.38f);
            outlineCol = Enabled ? Outline : (Outline.A > 0 ? Color.FromArgb(64, Outline) : Color.Transparent);
        }

        M3Buttons.DrawButton(
            g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f),
            Text, Font, Icon, IconFilled,
            fillCol, fgCol, outlineCol, CornerRadius, Dimensions.DpF(18f),
            hoverAmt, pressAmt, Enabled, elevated);
    }
}
