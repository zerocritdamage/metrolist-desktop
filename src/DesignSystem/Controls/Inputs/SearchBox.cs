using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

class SearchBox : Control, IUiComponent
{
    CueTextBox tb = new CueTextBox();
    bool quiet;
    bool desktopMode;
    string hint = "Search songs, albums, artists";
    public string Hint
    {
        get { return hint; }
        set
        {
            string nv = value ?? "";
            if (hint != nv)
            {
                hint = nv;
                tb.Placeholder = hint;
                tb.Invalidate();
                Invalidate();
            }
        }
    }
    public bool ShowMicButton = true;
    public bool AlwaysShowClear = false;
    public event EventHandler QueryChanged;
    public event EventHandler Submitted;
    public event EventHandler MicClicked;
    public event EventHandler CloseClicked;
    public event Action<Keys> NavKey;         // Up / Down / Escape (for the suggestion list)
    public bool DesktopMode
    {
        get { return false; }
        set { desktopMode = false; }
    }

    public SearchBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = AppCursors.Default;
        tb.BorderStyle = BorderStyle.None;
        tb.Cursor = AppCursors.IBeam;
        tb.BackColor = Theme.SurfaceHigh;
        tb.ForeColor = Theme.Text;
        tb.Font = Theme.PxFont("Segoe UI", 11f);
        tb.Placeholder = hint;
        tb.PlaceholderColor = Theme.Muted;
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
        Height = Dimensions.Dp(42);
    }

    public string Query
    {
        get { return tb.Text; }
        set { tb.Text = value; }
    }

    public bool InputFocused { get { return tb.Focused; } }
    public event EventHandler InputGotFocus { add { tb.GotFocus += value; } remove { tb.GotFocus -= value; } }
    public event EventHandler InputLostFocus { add { tb.LostFocus += value; } remove { tb.LostFocus -= value; } }

    public void SetQueryQuiet(string s)
    {
        quiet = true;
        tb.Text = s ?? "";
        quiet = false;
        if (Visible) Invalidate();
    }
    public void FocusInput() { tb.Focus(); tb.SelectAll(); }

    public void RefreshScale()
    {
        if (tb != null) tb.Font = Theme.PxFont("Segoe UI", 11f);
        Height = Dimensions.Dp(42);
        OnResize(EventArgs.Empty);
        Invalidate();
    }

    public void ApplyTheme()
    {
        Color back = desktopMode ? Theme.SurfaceContainer : Theme.Bg;
        Color fill = (desktopMode || AlwaysShowClear) ? Theme.SurfaceContainerHigh : Theme.SurfaceHigh;
        if (BackColor != back) BackColor = back;
        if (tb.BackColor != fill) tb.BackColor = fill;
        if (tb.ForeColor != Theme.Text) tb.ForeColor = Theme.Text;
        if (tb.PlaceholderColor != Theme.Muted) tb.PlaceholderColor = Theme.Muted;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        int leftPad = Dimensions.Dp(46);
        int rightPad = Dimensions.Dp(44);
        tb.SetBounds(leftPad, (Height - tb.Height) / 2, Math.Max(10, Width - leftPad - rightPad), tb.Height);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.X > Width - Dimensions.Dp(38))
        {
            if (tb.Text.Length > 0) tb.Clear();
            else if (AlwaysShowClear && CloseClicked != null) CloseClicked(this, EventArgs.Empty);
            else if (ShowMicButton && MicClicked != null) MicClicked(this, EventArgs.Empty);
        }
        else tb.Focus();
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Color back = desktopMode ? Theme.SurfaceContainer : Theme.Bg;
        Color fill = (desktopMode || AlwaysShowClear) ? Theme.SurfaceContainerHigh : Theme.SurfaceHigh;
        if (BackColor != back) BackColor = back;
        if (tb.BackColor != fill) tb.BackColor = fill;
        if (tb.ForeColor != Theme.Text) tb.ForeColor = Theme.Text;
        if (tb.PlaceholderColor != Theme.Muted) tb.PlaceholderColor = Theme.Muted;
        if (tb.Placeholder != hint) tb.Placeholder = hint;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(back);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = Gfx.Round(r, Height / 2))
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
            if (AlwaysShowClear)
                using (Pen pen = new Pen(Color.FromArgb(60, Theme.OutlineVariant), 1f)) g.DrawPath(pen, p);
            else if (desktopMode)
                using (Pen pen = new Pen(Color.FromArgb(115, Theme.OutlineVariant), 1f)) g.DrawPath(pen, p);
        }
        float searchIcoSz = Dimensions.DpF(20f);
        Ico.Draw(g, IK.Search, new RectangleF(Dimensions.DpF(16f), (Height - searchIcoSz) / 2f, searchIcoSz, searchIcoSz), tb.Text.Length > 0 ? Theme.Text : Theme.Muted);
        if (tb.Text.Length == 0 && !AlwaysShowClear && ShowMicButton)
        {
            float micSz = Dimensions.DpF(18f);
            Ico.Draw(g, IK.Mic, new RectangleF(Width - Dimensions.DpF(31f), (Height - micSz) * 0.5f, micSz, micSz), Theme.Muted);
        }
        if (tb.Text.Length > 0 || AlwaysShowClear)
        {
            using (Pen pen = new Pen(Theme.Muted, Math.Max(1.4f, Dimensions.DpF(1.8f))))
            {
                float cx = Width - Dimensions.DpF(22f), cy = Height / 2f, half = Dimensions.DpF(5f);
                g.DrawLine(pen, cx - half, cy - half, cx + half, cy + half);
                g.DrawLine(pen, cx - half, cy + half, cx + half, cy - half);
            }
        }
    }

    public void OnThemeChanged()
    {
        DesktopMode = false;
        if (Visible) ApplyTheme();
    }

    public void OnScaleChanged()
    {
        RefreshScale();
    }
}
