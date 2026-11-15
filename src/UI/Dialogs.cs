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

// ===============================================================
//  Dark context menus + tiny prompt dialog
// ===============================================================
class DarkColors : ProfessionalColorTable
{
    static readonly Color Sel = Color.FromArgb(40, 40, 40);
    public override Color ToolStripDropDownBackground { get { return Theme.SurfaceTop; } }
    public override Color ImageMarginGradientBegin { get { return Theme.SurfaceTop; } }
    public override Color ImageMarginGradientMiddle { get { return Theme.SurfaceTop; } }
    public override Color ImageMarginGradientEnd { get { return Theme.SurfaceTop; } }
    public override Color MenuItemSelected { get { return Sel; } }
    public override Color MenuItemSelectedGradientBegin { get { return Sel; } }
    public override Color MenuItemSelectedGradientEnd { get { return Sel; } }
    public override Color MenuItemBorder { get { return Sel; } }
    public override Color MenuBorder { get { return Theme.Container; } }
    public override Color SeparatorDark { get { return Color.FromArgb(62, 62, 62); } }
    public override Color SeparatorLight { get { return Color.FromArgb(62, 62, 62); } }
    public override Color CheckBackground { get { return Theme.Container; } }
    public override Color CheckSelectedBackground { get { return Theme.Container; } }
    public override Color CheckPressedBackground { get { return Theme.Container; } }
}

static class Dialogs
{
    public static string Prompt(IWin32Window owner, string title, string label, string initial)
    {
        using (Form f = new Form())
        {
            f.Text = title;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.ClientSize = new Size(380, 140);
            f.MaximizeBox = false;
            f.MinimizeBox = false;
            f.ShowInTaskbar = false;
            f.BackColor = Theme.Surface;
            f.ForeColor = Theme.Text;
            f.Font = Theme.Body;
            f.HandleCreated += delegate { Gfx.DarkTitleBar(f.Handle); };

            Label l = new Label();
            l.Text = label;
            l.AutoSize = true;
            l.Location = new Point(20, 18);
            f.Controls.Add(l);

            TextBox tb = new TextBox();
            tb.Text = initial ?? "";
            tb.BackColor = Theme.SurfaceHigh;
            tb.ForeColor = Theme.Text;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.SetBounds(20, 46, 340, 26);
            f.Controls.Add(tb);

            FlatBtn ok = new FlatBtn();
            ok.Text = "OK";
            ok.Fill = Theme.Accent;
            ok.FillHover = Util.Lerp(Theme.Accent, Color.White, 0.2);
            ok.TextColor = Theme.OnAccent;
            ok.SetBounds(260, 92, 100, 34);
            ok.Click += delegate { f.DialogResult = DialogResult.OK; };
            f.Controls.Add(ok);

            FlatBtn cancel = new FlatBtn();
            cancel.Text = "Cancel";
            cancel.SetBounds(150, 92, 100, 34);
            cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; };
            f.Controls.Add(cancel);

            tb.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { f.DialogResult = DialogResult.OK; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { f.DialogResult = DialogResult.Cancel; e.SuppressKeyPress = true; }
            };
            f.Shown += delegate { tb.Focus(); tb.SelectAll(); };

            return f.ShowDialog(owner) == DialogResult.OK ? tb.Text.Trim() : null;
        }
    }

    public static int ChooseArtist(IWin32Window owner, List<KeyValuePair<string, string>> artists)
    {
        if (artists == null || artists.Count == 0) return -1;
        if (artists.Count == 1) return 0;
        int picked = -1;
        int rowH = 52;
        int headerH = 54;
        int listH = artists.Count * rowH + 12;
        int clientH = Math.Min(420, headerH + listH);
        using (Form f = new Form())
        {
            f.Text = "Artists";
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.ClientSize = new Size(340, clientH);
            f.MaximizeBox = false;
            f.MinimizeBox = false;
            f.ShowInTaskbar = false;
            f.BackColor = Theme.Surface;
            f.ForeColor = Theme.Text;
            f.Font = Theme.Body;
            f.HandleCreated += delegate { Gfx.DarkTitleBar(f.Handle); };

            Label l = new Label();
            l.Text = "Select artist";
            l.Font = Theme.HeadFont;
            l.ForeColor = Theme.Text;
            l.SetBounds(20, 14, 300, 28);
            f.Controls.Add(l);

            Panel p = new Panel();
            p.AutoScroll = true;
            p.BackColor = Theme.Surface;
            p.SetBounds(12, headerH, 316, clientH - headerH - 8);
            f.Controls.Add(p);

            for (int i = 0; i < artists.Count; i++)
            {
                int idx = i;
                FlatBtn btn = new FlatBtn();
                btn.Text = artists[i].Key;
                btn.Backdrop = Theme.Surface;
                btn.Fill = Theme.SurfaceHigh;
                btn.FillHover = Theme.SurfaceTop;
                btn.TextColor = Theme.Text;
                btn.SetBounds(4, i * rowH, 300, 44);
                btn.Click += delegate { picked = idx; f.DialogResult = DialogResult.OK; f.Close(); };
                p.Controls.Add(btn);
            }

            f.KeyPreview = true;
            f.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { f.DialogResult = DialogResult.Cancel; f.Close(); }
            };
            f.ShowDialog(owner);
        }
        return picked;
    }

    class ChoiceRowPanel : Control
    {
        public string[] Options;
        public int Current;
        public Color[] Swatches;
        public Action<int> Picked;
        int hover = -1, scroll;
        const int RowH = 44;

        public ChoiceRowPanel(string[] opts, int cur, Color[] swatches)
        {
            Options = opts;
            Current = cur;
            Swatches = swatches;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            Cursor = Cursors.Hand;
        }

        public void EnsureCurrentVisible()
        {
            int maxS = Math.Max(0, Options.Length * RowH - Height);
            int curY = Math.Max(0, Current) * RowH - (Height - RowH) / 2;
            scroll = Math.Max(0, Math.Min(maxS, curY));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int maxS = Math.Max(0, Options.Length * RowH - Height);
            scroll = Math.Max(0, Math.Min(maxS, scroll - e.Delta / 2));
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = (e.Y + scroll) / RowH;
            if (idx < 0 || idx >= Options.Length) idx = -1;
            if (idx != hover) { hover = idx; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int idx = (e.Y + scroll) / RowH;
                if (idx >= 0 && idx < Options.Length && Picked != null) Picked(idx);
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Theme.Surface);
            for (int i = 0; i < Options.Length; i++)
            {
                int y = i * RowH - scroll;
                if (y + RowH < 0 || y > Height) continue;
                bool sel = i == Current;
                bool hot = i == hover;
                Rectangle rc = new Rectangle(4, y + 2, Width - 8, RowH - 4);
                if (sel || hot)
                {
                    Color fill = sel ? Theme.Container : Theme.SurfaceHigh;
                    using (GraphicsPath p = Gfx.Round(rc, 12))
                    using (SolidBrush b = new SolidBrush(fill))
                        g.FillPath(b, p);
                }
                RectangleF radioRc = new RectangleF(rc.X + 12, rc.Y + (rc.Height - 18) / 2f, 18, 18);
                RadixIcons.Draw(g, sel ? "radio_button_checked" : "radio_button_unchecked", radioRc, sel ? Theme.Accent : Theme.Muted);

                int textLeft = rc.X + 42;
                if (Swatches != null && i < Swatches.Length)
                {
                    RectangleF swRc = new RectangleF(textLeft, rc.Y + (rc.Height - 14) / 2f, 14, 14);
                    using (SolidBrush sb = new SolidBrush(Swatches[i]))
                        g.FillEllipse(sb, swRc);
                    using (Pen sp = new Pen(Color.FromArgb(60, Theme.Text), 1f))
                        g.DrawEllipse(sp, swRc);
                    textLeft += 24;
                }
                Txt.Draw(g, Options[i], sel ? Theme.BodyBold : Theme.Body, sel ? Theme.Accent : Theme.Text,
                    new RectangleF(textLeft, rc.Y, rc.Right - 12 - textLeft, rc.Height), 0);
            }
        }
    }

    public static int Choose(IWin32Window owner, string title, string[] options, int current, Color[] swatches = null)
    {
        if (options == null || options.Length == 0) return -1;
        int picked = -1;
        int rowH = 44;
        int headerH = 54;
        int footerH = 48;
        int listH = Math.Min(360, options.Length * rowH + 4);
        int clientH = headerH + listH + footerH;
        using (Form f = new Form())
        {
            f.Text = title;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterParent;
            f.ClientSize = new Size(360, clientH);
            f.MaximizeBox = false;
            f.MinimizeBox = false;
            f.ShowInTaskbar = false;
            f.BackColor = Theme.Surface;
            f.ForeColor = Theme.Text;
            f.Font = Theme.Body;
            f.HandleCreated += delegate { Gfx.DarkTitleBar(f.Handle); };

            Label l = new Label();
            l.Text = title;
            l.Font = Theme.HeadFont;
            l.ForeColor = Theme.Text;
            l.SetBounds(20, 14, 320, 28);
            f.Controls.Add(l);

            ChoiceRowPanel list = new ChoiceRowPanel(options, current, swatches);
            list.SetBounds(12, headerH, 336, listH);
            list.Picked = delegate(int idx) { picked = idx; f.DialogResult = DialogResult.OK; f.Close(); };
            f.Controls.Add(list);
            f.Shown += delegate { list.EnsureCurrentVisible(); list.Invalidate(); };

            FlatBtn cancel = new FlatBtn();
            cancel.Text = "Cancel";
            cancel.Backdrop = Theme.Surface;
            cancel.SetBounds(252, headerH + listH + 7, 92, 34);
            cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
            f.Controls.Add(cancel);

            f.KeyPreview = true;
            f.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { f.DialogResult = DialogResult.Cancel; f.Close(); }
            };
            if (f.ShowDialog(owner) == DialogResult.OK) return picked;
        }
        return -1;
    }
}
