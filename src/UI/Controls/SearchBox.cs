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

class SearchBox : Control
{
    TextBox tb = new TextBox();
    bool quiet;
    public string Hint = "Search songs, albums, artists";
    public event EventHandler QueryChanged;
    public event EventHandler Submitted;
    public event Action<Keys> NavKey;         // Up / Down / Escape (for the suggestion list)

    public SearchBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        tb.BorderStyle = BorderStyle.None;
        tb.BackColor = Theme.SurfaceHigh;
        tb.ForeColor = Theme.Text;
        tb.Font = new Font("Segoe UI", 11f);
        tb.TextChanged += delegate
        {
            Invalidate();
            if (!quiet && QueryChanged != null) QueryChanged(this, EventArgs.Empty);
        };
        tb.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (Submitted != null) Submitted(this, EventArgs.Empty);
            }
            else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up || e.KeyCode == Keys.Escape)
            {
                if (NavKey != null) NavKey(e.KeyCode);
                if (e.KeyCode != Keys.Escape) e.SuppressKeyPress = true;
            }
        };
        tb.GotFocus += delegate { Invalidate(); };
        tb.LostFocus += delegate { Invalidate(); };
        Controls.Add(tb);
        Height = 42;
    }

    public string Query
    {
        get { return tb.Text; }
        set { tb.Text = value; }
    }

    public bool InputFocused { get { return tb.Focused; } }
    public event EventHandler InputLostFocus { add { tb.LostFocus += value; } remove { tb.LostFocus -= value; } }

    public void SetQueryQuiet(string s)
    {
        quiet = true;
        tb.Text = s ?? "";
        quiet = false;
        Invalidate();
    }
    public void FocusInput() { tb.Focus(); tb.SelectAll(); }

    public void ApplyTheme()
    {
        BackColor = Theme.Bg;
        tb.BackColor = Theme.SurfaceHigh;
        tb.ForeColor = Theme.Text;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        tb.SetBounds(46, (Height - tb.Height) / 2, Math.Max(10, Width - 46 - 40), tb.Height);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.X > Width - 38 && tb.Text.Length > 0) tb.Clear();
        else tb.Focus();
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (tb.BackColor != Theme.SurfaceHigh) tb.BackColor = Theme.SurfaceHigh;
        if (tb.ForeColor != Theme.Text) tb.ForeColor = Theme.Text;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Bg);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = Gfx.Round(r, Height / 2))
        {
            using (SolidBrush b = new SolidBrush(Theme.SurfaceHigh)) g.FillPath(b, p);
            if (tb.Focused)
                using (Pen pen = new Pen(Theme.Accent, 1.5f)) g.DrawPath(pen, p);
        }
        Ico.Draw(g, IK.Search, new RectangleF(16, (Height - 20) / 2f, 20, 20), Theme.Muted);
        if (tb.Text.Length == 0)
            Txt.Draw(g, Hint, tb.Font, Theme.Muted, new RectangleF(46, 0, Width - 60, Height), 0);
        else
        {
            using (Pen pen = new Pen(Theme.Muted, 1.8f))
            {
                float cx = Width - 22, cy = Height / 2f;
                g.DrawLine(pen, cx - 5, cy - 5, cx + 5, cy + 5);
                g.DrawLine(pen, cx - 5, cy + 5, cx + 5, cy - 5);
            }
        }
    }
}
