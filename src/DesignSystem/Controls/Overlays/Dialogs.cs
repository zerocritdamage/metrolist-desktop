using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// ===============================================================
//  Tiny prompt dialog & choice list
// ===============================================================
static class Dialogs
{
    public static string Prompt(IWin32Window owner, string title, string label, string initial, string okText = "OK")
    {
        int pad = Dimensions.Dp(18);
        using (M3DialogForm f = new M3DialogForm(title, Dimensions.Dp(360), Dimensions.Dp(148)))
        {
            int dlgW = f.ClientSize.Width;
            int dlgH = f.ClientSize.Height;
            Label l = new Label();
            l.Text = label;
            l.AutoSize = true;
            l.Location = new Point(pad, Dimensions.Dp(10));
            f.Controls.Add(l);

            M3TextField tb = f.AddTextField(pad, Dimensions.Dp(36), dlgW - pad * 2, Dimensions.Dp(34));
            tb.Text = initial ?? "";

            int btnW = Dimensions.Dp(92);
            int btnH = Dimensions.Dp(34);
            int botY = dlgH - btnH - Dimensions.Dp(14);
            FlatBtn ok = f.AddActionButton(string.IsNullOrEmpty(okText) ? "OK" : okText, M3ButtonStyle.Filled, dlgW - pad - btnW, botY, btnW, btnH);
            ok.Click += delegate { f.DialogResult = DialogResult.OK; };

            FlatBtn cancel = f.AddActionButton("Cancel", M3ButtonStyle.Tonal, ok.Left - btnW - M3Dialogs.ActionSpacingPx, botY, btnW, btnH);
            cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; };

            tb.InnerTextBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { f.DialogResult = DialogResult.OK; e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { f.DialogResult = DialogResult.Cancel; e.SuppressKeyPress = true; }
            };
            f.Shown += delegate { tb.InnerTextBox.Focus(); tb.InnerTextBox.SelectAll(); };

            return f.ShowDialog(owner) == DialogResult.OK ? tb.Text.Trim() : null;
        }
    }

    class ChoiceRowPanel : Control
    {
        public string[] Options;
        public int Current;
        public Color[] Swatches;
        public Action<int> Picked;
        int hover = -1, scroll;
        int RowH() { return Dimensions.Dp(46); }

        public ChoiceRowPanel(string[] opts, int cur, Color[] swatches)
        {
            Options = opts;
            Current = cur;
            Swatches = swatches;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = M3Dialogs.WindowBg;
            Cursor = AppCursors.Hand;
        }

        public void EnsureCurrentVisible()
        {
            int rh = RowH();
            int maxS = Math.Max(0, Options.Length * rh - Height);
            int curY = Math.Max(0, Current) * rh - (Height - rh) / 2;
            scroll = Math.Max(0, Math.Min(maxS, curY));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int maxS = Math.Max(0, Options.Length * RowH() - Height);
            scroll = Math.Max(0, Math.Min(maxS, scroll - e.Delta / 2));
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = (e.Y + scroll) / Math.Max(1, RowH());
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
                int idx = (e.Y + scroll) / Math.Max(1, RowH());
                if (idx >= 0 && idx < Options.Length && Picked != null) Picked(idx);
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : M3Dialogs.WindowBg);
            int rh = RowH();
            float outerR = Dimensions.DpF(16f);
            float innerR = Dimensions.DpF(4f);
            for (int i = 0; i < Options.Length; i++)
            {
                int y = i * rh - scroll;
                if (y + rh < 0 || y > Height) continue;
                bool sel = i == Current;
                bool hot = i == hover;
                RectangleF rc = new RectangleF(Dimensions.Dp(4), y + 1.5f, Width - Dimensions.Dp(8), rh - 3f);
                Color fill = sel ? Theme.PrimaryContainer : Theme.CardFill(hot);
                M3Cards.DrawSegmentedItem(g, rc, i == 0, i == Options.Length - 1, outerR, innerR, fill, 0f);

                float icoSz = Dimensions.DpF(18f);
                RectangleF radioRc = new RectangleF(rc.X + Dimensions.DpF(12f), rc.Y + (rc.Height - icoSz) / 2f, icoSz, icoSz);
                MaterialIcons.Draw(g, sel ? "radio_button_checked" : "radio_button_unchecked", radioRc, sel ? Theme.OnPrimaryContainer : Theme.Muted);

                float textLeft = rc.X + Dimensions.DpF(42f);
                if (Swatches != null && i < Swatches.Length)
                {
                    float swSz = Dimensions.DpF(14f);
                    RectangleF swRc = new RectangleF(textLeft, rc.Y + (rc.Height - swSz) / 2f, swSz, swSz);
                    using (SolidBrush sb = new SolidBrush(Swatches[i]))
                        g.FillEllipse(sb, swRc);
                    using (Pen sp = new Pen(Color.FromArgb(60, Theme.Text), 1f))
                        g.DrawEllipse(sp, swRc);
                    textLeft += Dimensions.DpF(24f);
                }
                Color txtCol = sel ? Theme.OnPrimaryContainer : Theme.Text;
                Txt.Draw(g, Options[i], sel ? Theme.BodyBold : Theme.Body, txtCol,
                    new RectangleF(textLeft, rc.Y, rc.Right - Dimensions.DpF(12f) - textLeft, rc.Height), 0);
            }
        }
    }

    public static int Choose(IWin32Window owner, string title, string[] options, int current, Color[] swatches = null)
    {
        if (options == null || options.Length == 0) return -1;
        int picked = -1;
        int rowH = Dimensions.Dp(46);
        int headerH = Dimensions.Dp(10);
        int footerH = Dimensions.Dp(54);
        int reqW = Dimensions.Dp(360);
        int listH = Math.Min(Dimensions.Dp(370), options.Length * rowH + 6);
        int clientH = headerH + listH + footerH;
        using (M3DialogForm f = new M3DialogForm(title, reqW, clientH))
        {
            int dlgW = f.ClientSize.Width;
            int effListH = Math.Max(rowH, f.ClientSize.Height - headerH - footerH);
            ChoiceRowPanel list = new ChoiceRowPanel(options, current, swatches);
            list.BackColor = f.BackColor;
            list.SetBounds(Dimensions.Dp(12), headerH, dlgW - Dimensions.Dp(24), effListH);
            list.Picked = delegate(int idx) { picked = idx; f.DialogResult = DialogResult.OK; f.Close(); };
            f.Controls.Add(list);
            f.Shown += delegate { list.EnsureCurrentVisible(); list.Invalidate(); };

            FlatBtn cancel = f.AddActionButton("Cancel", M3ButtonStyle.Tonal, dlgW - Dimensions.Dp(110), headerH + effListH + Dimensions.Dp(10), Dimensions.Dp(94), Dimensions.Dp(34));
            cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };

            if (f.ShowDialog(owner) == DialogResult.OK) return picked;
        }
        return -1;
    }
}
