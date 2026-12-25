using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Reusable Material 3 dialog primitives (OutlinedTextField, ExpressiveSwitch Row, Dropdown trigger, Rounded Card)
class M3TextField : Control
{
    readonly TextBox tb;
    bool focused;

    public M3TextField()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = M3Dialogs.WindowBg;
        tb = new CueTextBox();
        tb.BorderStyle = BorderStyle.None;
        tb.BackColor = Theme.SurfaceContainerHigh;
        tb.ForeColor = Theme.Text;
        tb.Font = Theme.Body;
        tb.GotFocus += delegate { focused = true; Invalidate(); };
        tb.LostFocus += delegate { focused = false; Invalidate(); };
        tb.TextChanged += delegate(object s, EventArgs e) { OnTextChanged(e); };
        tb.KeyDown += delegate(object s, KeyEventArgs e) { OnKeyDown(e); };
        Controls.Add(tb);
        Cursor = AppCursors.IBeam;
    }

    public TextBox InnerTextBox { get { return tb; } }

    public override string Text
    {
        get { return tb.Text; }
        set { tb.Text = value ?? ""; }
    }

    public bool Multiline
    {
        get { return tb.Multiline; }
        set { tb.Multiline = value; PerformLayout(); }
    }

    public bool ReadOnly
    {
        get { return tb.ReadOnly; }
        set { tb.ReadOnly = value; }
    }

    public ScrollBars ScrollBars
    {
        get { return tb.ScrollBars; }
        set { tb.ScrollBars = value; }
    }

    public bool UseSystemPasswordChar
    {
        get { return tb.UseSystemPasswordChar; }
        set { tb.UseSystemPasswordChar = value; }
    }

    public int SelectionStart
    {
        get { return tb.SelectionStart; }
        set { tb.SelectionStart = value; }
    }

    public int SelectionLength
    {
        get { return tb.SelectionLength; }
        set { tb.SelectionLength = value; }
    }

    public override Font Font
    {
        get { return tb.Font; }
        set { base.Font = value; if (tb != null) tb.Font = value; PerformLayout(); }
    }

    public override Color BackColor
    {
        get { return base.BackColor; }
        set { base.BackColor = value; Invalidate(); }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (tb == null) return;
        int px = Dimensions.Dp(12);
        if (tb.Multiline)
        {
            int py = Dimensions.Dp(8);
            tb.SetBounds(px, py, Math.Max(20, Width - px * 2), Math.Max(16, Height - py * 2));
        }
        else
        {
            int th = Math.Max(16, tb.PreferredHeight);
            tb.SetBounds(px, Math.Max(2, (Height - th) / 2), Math.Max(20, Width - px * 2), th);
        }
    }

    protected override void OnClick(EventArgs e)
    {
        tb.Focus();
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color bg = Parent != null ? Parent.BackColor : BackColor;
        g.Clear(bg);
        Rectangle r = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
        float rad = Dimensions.DpF(12f);
        using (GraphicsPath gp = Gfx.RoundF(new RectangleF(r.X, r.Y, r.Width, r.Height), rad))
        {
            using (SolidBrush sb = new SolidBrush(Theme.CardFill(false)))
                g.FillPath(sb, gp);
            Color borderCol = focused ? Theme.Accent : Theme.OutlineVariant;
            using (Pen pen = new Pen(borderCol, focused ? 1.6f : 1.0f))
                g.DrawPath(pen, gp);
        }
    }
}

class M3CheckRow : Control
{
    bool isChecked;
    bool hovered;
    string subtitle = "";

    public event EventHandler CheckedChanged;

    public M3CheckRow()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = AppCursors.Hand;
        BackColor = M3Dialogs.WindowBg;
        Height = Dimensions.Dp(46);
    }

    public bool Checked
    {
        get { return isChecked; }
        set
        {
            if (isChecked == value) return;
            isChecked = value;
            Invalidate();
            if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
        }
    }

    public string Subtitle
    {
        get { return subtitle; }
        set { subtitle = value ?? ""; Invalidate(); }
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e)
    {
        Checked = !Checked;
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color bg = Parent != null ? Parent.BackColor : BackColor;
        g.Clear(bg);

        Rectangle r = new Rectangle(0, 0, Math.Max(20, Width - 1), Math.Max(20, Height - 1));
        Color cardFill = Theme.CardFill(hovered);
        using (GraphicsPath gp = Gfx.Round(r, Dimensions.Dp(16)))
        using (SolidBrush sb = new SolidBrush(cardFill))
            g.FillPath(sb, gp);

        int swW = Dimensions.Dp(44);
        int swH = Dimensions.Dp(26);
        Rectangle swRect = new Rectangle(r.Right - swW - Dimensions.Dp(12), r.Y + (r.Height - swH) / 2, swW, swH);
        Gfx.DrawExpressiveSwitch(g, swRect, isChecked, hovered);

        int tx = r.X + Dimensions.Dp(14);
        int tw = Math.Max(40, swRect.X - tx - Dimensions.Dp(8));
        if (!string.IsNullOrEmpty(subtitle))
        {
            Txt.Draw(g, Text, Theme.BodyBold, Theme.Text, new RectangleF(tx, r.Y + Dimensions.Dp(6), tw, Dimensions.Dp(20)), 0);
            Txt.Draw(g, subtitle, Theme.Small, Theme.Muted, new RectangleF(tx, r.Y + Dimensions.Dp(24), tw, Dimensions.Dp(16)), 0);
        }
        else
        {
            Txt.Draw(g, Text, Theme.Body, Theme.Text, new RectangleF(tx, r.Y, tw, r.Height), 0);
        }
    }
}

class M3DropdownButton : Control
{
    bool hovered;

    public M3DropdownButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = AppCursors.Hand;
        BackColor = M3Dialogs.WindowBg;
        Height = Dimensions.Dp(38);
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color bg = Parent != null ? Parent.BackColor : BackColor;
        g.Clear(bg);

        Rectangle r = new Rectangle(1, 1, Math.Max(16, Width - 3), Math.Max(16, Height - 3));
        Color fill = hovered ? Theme.Hover(Theme.SurfaceContainerHigh, Theme.Text, 0.08f) : Theme.SurfaceContainerHigh;
        using (GraphicsPath gp = Gfx.Round(r, Dimensions.Dp(12)))
        {
            using (SolidBrush sb = new SolidBrush(fill))
                g.FillPath(sb, gp);
            using (Pen pen = new Pen(Theme.OutlineVariant, 1f))
                g.DrawPath(pen, gp);
        }

        int icoSz = Dimensions.Dp(16);
        Ico.Draw(g, IK.Down, new RectangleF(r.Right - icoSz - Dimensions.Dp(12), r.Y + (r.Height - icoSz) * 0.5f, icoSz, icoSz), Theme.Muted);
        Txt.Draw(g, Text, Theme.Body, Theme.Text, new RectangleF(r.X + Dimensions.Dp(12), r.Y, Math.Max(40, r.Width - icoSz - Dimensions.Dp(28)), r.Height), 0);
    }
}
