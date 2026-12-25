using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

class IconBtn : Control
{
    public IK Kind;
    public Color Backdrop = Theme.Surface;
    public bool Active;
    public float Pad = 0.2f;
    public string AvatarKey;
    public M3IconButtonStyle Style = M3IconButtonStyle.Standard;
    float hoverAmt, pressAmt;

    public IconBtn(IK kind)
    {
        Kind = kind;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = AppCursors.Hand;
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

    protected override void OnMouseEnter(EventArgs e) { Hover(1f); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover(0f); Press(0f, 120); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Press(1f, 80); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Press(0f, 220); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (!(Backdrop.ToArgb() == Theme.Bg.ToArgb() && Theme.DrawCustomBgForControl(g, this, Backdrop)))
            g.Clear(Backdrop);
        RectangleF full = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);

        float sc = 1f - 0.1f * pressAmt;
        GraphicsState st = g.Save();
        g.TranslateTransform(Width / 2f, Height / 2f);
        g.ScaleTransform(sc, sc);
        g.TranslateTransform(-Width / 2f, -Height / 2f);
        Bitmap av = !string.IsNullOrEmpty(AvatarKey) ? ArtLoader.GetThumb(AvatarKey) : null;
        if (av != null)
        {
            Color stateBg = Enabled ? M3Buttons.ApplyStateLayer(Color.Transparent, Theme.Text, hoverAmt, pressAmt) : Color.Transparent;
            if (stateBg.A > 0)
                using (SolidBrush b = new SolidBrush(stateBg))
                    g.FillEllipse(b, full);
            int d = Math.Max(18, Math.Min(Width, Height) - 8);
            Rectangle avRc = new Rectangle((Width - d) / 2, (Height - d) / 2, d, d);
            Gfx.DrawRoundImage(g, av, avRc, Theme.RPill);
        }
        else
        {
            float iconSz = Math.Max(10f, Math.Min(Width, Height) * (1f - 2f * Pad));
            M3Buttons.DrawIconButton(g, full, Kind, false, Style, Active, hoverAmt, pressAmt, Enabled, iconSz);
        }
        g.Restore(st);
    }
}

sealed class TopBarTitleLabel : Control
{
    public TopBarTitleLabel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = false;
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Invalidate(); }
    protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); Invalidate(); }
    protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        if (!(BackColor.ToArgb() == Theme.Bg.ToArgb() && Theme.DrawCustomBgForControl(g, this, BackColor)))
            g.Clear(BackColor);
        Font drawFont = Font;
        try { float unused = drawFont.Size; } catch { drawFont = Theme.BigTitle; }
        Txt.DrawTopBarTitle(g, Text, drawFont, ForeColor, 0f, 0f, Width, Height);
    }
}
