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
//  Settings page: M3 Expressive grouped categories & clean rows
// ===============================================================
class SItem
{
    public int Kind;                 // 0 section, 1 switch, 2 action, 3 picker, 4 status, 5 category nav, 6 storage bar
    public string Icon = "", Title = "", Sub = "", Btn = "", Value = "";
    public bool On, Loading, Danger;
    public string[] Opts;
    public Color[] Swatches;
    public int Sel;
    public long UsedBytes, LimitBytes;
    public Action Click;
    public Action<bool> Toggled;
    public Action<int> Chosen;
    public float Knob;
}

class SettingsView : Control
{
    static readonly Font SecFont = new Font("Segoe UI Semibold", 8.0f);
    static readonly Font TitleFont = new Font("Segoe UI Semibold", 8.8f);
    static readonly Font SubFont = new Font("Segoe UI", 7.8f);
    static readonly Font BadgeFont = new Font("Segoe UI Semibold", 7.8f);

    List<SItem> items = new List<SItem>();
    int[] tops = new int[1];
    int[] hts = new int[0];
    int[] titleHts = new int[0];
    int[] subHts = new int[0];
    int scroll, scrollTarget, contentH, hover = -1, hoverSub = -1, lastLayoutW;
    bool anyLoading, hoverBar, dragBar;
    int dragOff;
    float barAlpha, enterAnim = 1f;
    Stopwatch sw = Stopwatch.StartNew();
    System.Windows.Forms.Timer timer;
    System.Windows.Forms.Timer barHideTimer;

    public SettingsView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        barHideTimer = new System.Windows.Forms.Timer();
        barHideTimer.Interval = 950;
        barHideTimer.Tick += delegate
        {
            barHideTimer.Stop();
            if (!hoverBar && !dragBar)
                Anim.Run(Anim.K(this, "bar"), barAlpha, 0f, 320, Anim.InOut, delegate(float v) { barAlpha = v; Invalidate(); }, null);
        };
    }

    public void AnimateEnter()
    {
        enterAnim = 0f;
        Anim.Run(Anim.K(this, "enter"), 0f, 1f, 210, Anim.OutQuart, delegate(float v) { enterAnim = v; Invalidate(); }, null);
    }

    void ShowFloatingBar()
    {
        if (contentH <= Height) return;
        barHideTimer.Stop();
        barHideTimer.Start();
        if (barAlpha < 0.99f)
            Anim.Run(Anim.K(this, "bar"), barAlpha, 1f, 120, Anim.Out, delegate(float v) { barAlpha = v; Invalidate(); }, null);
    }

    Rectangle BarThumb()
    {
        if (contentH <= Height || Height <= 16) return Rectangle.Empty;
        int trackTop = 4;
        int trackH = Height - 8;
        int th = Math.Max(28, (int)((long)trackH * Height / contentH));
        int maxS = Math.Max(1, contentH - Height);
        int ty = trackTop + (int)((long)scroll * (trackH - th) / maxS);
        int w = (hoverBar || dragBar) ? 6 : 4;
        return new Rectangle(Width - w - 3, ty, w, th);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (timer != null) timer.Dispose();
            if (barHideTimer != null) barHideTimer.Dispose();
        }
        base.Dispose(disposing);
    }

    int ContentW() { return Math.Max(320, Math.Min(Width - 48, 760)); }
    int X0() { return Math.Max(20, (Width - ContentW()) / 2); }

    bool HasIcon(SItem it) { return !string.IsNullOrEmpty(it.Icon); }

    int TextLeftPad(SItem it)
    {
        if (it.Kind == 5) return 66;
        return HasIcon(it) ? 48 : 18;
    }

    int StatWidth(SItem it)
    {
        if (it.Loading) return 110;
        if (string.IsNullOrEmpty(it.Value)) return 0;
        return Math.Min(170, (int)Math.Ceiling(Txt.Measure(it.Value, BadgeFont)) + 12);
    }

    int RightPad(SItem it)
    {
        if (it.Kind == 1) return 72;
        if (it.Kind == 2)
        {
            if (string.IsNullOrEmpty(it.Btn)) return 40;
            int bw = (int)Math.Max(72, Txt.Measure(it.Btn, BadgeFont) + 24);
            return bw + 28;
        }
        if (it.Kind == 3 || it.Kind == 5) return 40;
        if (it.Kind == 4) return Math.Max(40, StatWidth(it) + 28);
        return 20;
    }

    string DisplaySub(SItem it)
    {
        if (it.Kind == 3 && it.Opts != null && it.Sel >= 0 && it.Sel < it.Opts.Length)
            return it.Opts[it.Sel];
        return it.Sub ?? "";
    }

    int TextWidth(SItem it) { return Math.Max(100, ContentW() - TextLeftPad(it) - RightPad(it)); }

    int CalcTitleHeight(SItem it)
    {
        if (string.IsNullOrEmpty(it.Title)) return 19;
        int textW = TextWidth(it);
        try
        {
            using (Bitmap b = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(b))
            {
                float oneLine = g.MeasureString("Ag", TitleFont, textW).Height;
                float twoLines = (float)Math.Ceiling(oneLine * 2.1f);
                SizeF sz = g.MeasureString(it.Title, TitleFont, textW);
                if (sz.Height > oneLine * 1.35f)
                    return Math.Max(30, Math.Min((int)Math.Ceiling(twoLines) + 2, (int)Math.Ceiling(sz.Height) + 2));
                return 19;
            }
        }
        catch { return 19; }
    }

    int CalcSubHeight(SItem it)
    {
        string s = DisplaySub(it);
        if (string.IsNullOrEmpty(s)) return 0;
        int textW = TextWidth(it);
        try
        {
            using (Bitmap b = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(b))
            {
                float oneLine = g.MeasureString("Ag", SubFont, textW).Height;
                float threeLines = (float)Math.Ceiling(oneLine * 3.15f);
                SizeF sz = g.MeasureString(s, SubFont, textW);
                if (sz.Height > oneLine * 1.35f)
                    return Math.Max(28, Math.Min((int)Math.Ceiling(threeLines) + 4, (int)Math.Ceiling(sz.Height) + 4));
                return 17;
            }
        }
        catch { return 17; }
    }

    void RecalcLayout()
    {
        if (items == null) return;
        tops = new int[items.Count + 1];
        hts = new int[items.Count];
        titleHts = new int[items.Count];
        subHts = new int[items.Count];
        int y = 4;
        for (int i = 0; i < items.Count; i++)
        {
            SItem it = items[i];
            int th = it.Kind == 0 ? 20 : CalcTitleHeight(it);
            int sh = it.Kind == 0 ? 0 : CalcSubHeight(it);
            titleHts[i] = th;
            subHts[i] = sh;
            int h;
            if (it.Kind == 0) h = 34;
            else if (it.Kind == 5) h = string.IsNullOrEmpty(it.Sub) ? (th + 36) : (th + sh + 22);
            else if (it.Kind == 6) h = 76;
            else h = sh == 0 ? (th + 32) : (th + sh + 20);
            tops[i] = y;
            hts[i] = h;
            y += h;
        }
        tops[items.Count] = y;
        contentH = y + 24;
        lastLayoutW = Width;
        Clamp();
    }

    public void SetItems(List<SItem> list, bool keepScroll)
    {
        items = list;
        anyLoading = false;
        for (int i = 0; i < list.Count; i++)
        {
            SItem it = list[i];
            it.Knob = it.On ? 1f : 0f;
            if (it.Loading) anyLoading = true;
        }
        RecalcLayout();
        hover = -1;
        if (!keepScroll) { scroll = 0; scrollTarget = 0; }
        Clamp();
        if (anyLoading && timer == null)
        {
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 4;
            timer.Tick += delegate { Invalidate(); };
        }
        if (timer != null) timer.Enabled = anyLoading;
        Invalidate();
    }

    void Clamp()
    {
        int max = Math.Max(0, contentH - Height);
        if (scroll > max) scroll = max;
        if (scroll < 0) scroll = 0;
        scrollTarget = scroll;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width != lastLayoutW && items != null && items.Count > 0) RecalcLayout();
        else Clamp();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int max = Math.Max(0, contentH - Height);
        scrollTarget = Math.Max(0, Math.Min(max, scrollTarget - (int)(e.Delta * 0.9)));
        ShowFloatingBar();
        Anim.Run(Anim.K(this, "scroll"), scroll, scrollTarget, 230, Anim.OutQuart, delegate(float v) { scroll = (int)Math.Round(v); Invalidate(); }, null);
        base.OnMouseWheel(e);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        Form f = FindForm();
        if (!Focused && f != null && !(f.ActiveControl is TextBox) && !(f.ActiveControl is SearchBox)) Focus();
    }

    int IndexAt(int yy)
    {
        for (int i = 0; i < items.Count; i++)
            if (yy >= tops[i] && yy < tops[i + 1]) return i;
        return -1;
    }

    Rectangle CardRect(int i)
    {
        int x0 = X0(), cw = ContentW();
        int y = tops[i] - scroll, h = hts[i];
        return new Rectangle(x0, y + 2, cw, h - 4);
    }

    Rectangle BtnRect(int i)
    {
        SItem it = items[i];
        int w = (int)Math.Max(72, Txt.Measure(it.Btn, BadgeFont) + 24);
        int right = X0() + ContentW() - 16;
        return new Rectangle(right - w, tops[i] - scroll + (hts[i] - 28) / 2, w, 28);
    }

    Rectangle SwitchRect(int i)
    {
        int right = X0() + ContentW() - 16;
        return new Rectangle(right - 46, tops[i] - scroll + (hts[i] - 26) / 2, 46, 26);
    }

    bool IsClickable(SItem it)
    {
        return it.Kind == 1 || it.Kind == 2 || it.Kind == 3 || it.Kind == 5;
    }

    void Update(Point p)
    {
        int idx = -1;
        if (p.X >= X0() && p.X <= X0() + ContentW())
            idx = IndexAt(p.Y + scroll);
        bool hand = idx >= 0 && IsClickable(items[idx]);
        Cursor = hand ? Cursors.Hand : Cursors.Default;
        if (idx != hover || hoverSub != -1) { hover = idx; hoverSub = -1; Invalidate(); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragBar)
        {
            Rectangle th = BarThumb();
            int trackH = Math.Max(1, Height - 8 - th.Height);
            int maxS = Math.Max(0, contentH - Height);
            scroll = scrollTarget = Math.Max(0, Math.Min(maxS, (int)((long)(e.Y - 4 - dragOff) * maxS / trackH)));
            ShowFloatingBar();
            Invalidate();
            base.OnMouseMove(e);
            return;
        }
        bool overBar = contentH > Height && e.X >= Width - 13;
        if (overBar != hoverBar)
        {
            hoverBar = overBar;
            if (hoverBar) ShowFloatingBar();
            else barHideTimer.Start();
            Invalidate();
        }
        Update(e.Location);
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        hover = -1; hoverSub = -1;
        if (hoverBar) { hoverBar = false; if (!dragBar) barHideTimer.Start(); }
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
        if (contentH > Height && e.X >= Width - 13)
        {
            Anim.Cancel(Anim.K(this, "scroll"));
            Rectangle th = BarThumb();
            if (e.Y >= th.Top && e.Y <= th.Bottom) dragOff = e.Y - th.Top;
            else
            {
                dragOff = th.Height / 2;
                int trackH = Math.Max(1, Height - 8 - th.Height);
                int maxS = Math.Max(0, contentH - Height);
                scroll = scrollTarget = Math.Max(0, Math.Min(maxS, (int)((long)(e.Y - 4 - dragOff) * maxS / trackH)));
            }
            dragBar = true;
            ShowFloatingBar();
            Invalidate();
            base.OnMouseDown(e);
            return;
        }
        if (e.X < X0() || e.X > X0() + ContentW()) { base.OnMouseDown(e); return; }
        int idx = IndexAt(e.Y + scroll);
        if (idx < 0) { base.OnMouseDown(e); return; }
        SItem it = items[idx];
        if (it.Kind == 1)
        {
            it.On = !it.On;
            SItem cap = it;
            Anim.Run(Anim.K(it, "knob"), cap.Knob, cap.On ? 1f : 0f, 200, Anim.InOut, delegate(float v) { cap.Knob = v; Invalidate(); }, null);
            if (it.Toggled != null) it.Toggled(it.On);
        }
        else if ((it.Kind == 2 || it.Kind == 5) && it.Click != null)
        {
            it.Click();
        }
        else if (it.Kind == 3 && it.Opts != null && it.Opts.Length > 0)
        {
            int picked = Dialogs.Choose(FindForm(), it.Title, it.Opts, it.Sel, it.Swatches);
            if (picked >= 0 && picked < it.Opts.Length)
            {
                it.Sel = picked;
                Invalidate();
                if (it.Chosen != null) it.Chosen(picked);
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragBar)
        {
            dragBar = false;
            barHideTimer.Start();
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    static GraphicsPath RoundCorners(Rectangle r, int tl, int tr, int br, int bl)
    {
        GraphicsPath p = new GraphicsPath();
        int maxR = Math.Min(r.Width, r.Height) / 2;
        tl = Math.Max(1, Math.Min(maxR, tl));
        tr = Math.Max(1, Math.Min(maxR, tr));
        br = Math.Max(1, Math.Min(maxR, br));
        bl = Math.Max(1, Math.Min(maxR, bl));
        p.AddArc(r.X, r.Y, tl * 2, tl * 2, 180, 90);
        p.AddArc(r.Right - tr * 2, r.Y, tr * 2, tr * 2, 270, 90);
        p.AddArc(r.Right - br * 2, r.Bottom - br * 2, br * 2, br * 2, 0, 90);
        p.AddArc(r.X, r.Bottom - bl * 2, bl * 2, bl * 2, 90, 90);
        p.CloseFigure();
        return p;
    }

    void Bar(Graphics g, Rectangle rc, int rad)
    {
        double wave = 0.5 + 0.5 * Math.Sin(sw.ElapsedMilliseconds / 1000.0 * 4.2 - rc.X / 140.0);
        using (GraphicsPath p = Gfx.Round(rc, rad))
        using (SolidBrush b = new SolidBrush(Util.Lerp(Theme.SurfaceHigh, Theme.SurfaceTop, wave)))
            g.FillPath(b, p);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Bg);
        int x0 = X0(), cw = ContentW();
        if (enterAnim < 0.999f) g.TranslateTransform(0, (1f - enterAnim) * 12f);

        for (int i = 0; i < items.Count; i++)
        {
            int y = tops[i] - scroll, h = hts[i];
            if (y + h < 0 || y > Height) continue;
            SItem it = items[i];

            if (it.Kind == 0)
            {
                Txt.Draw(g, it.Title, SecFont, Theme.Accent, new RectangleF(x0 + 8, y + 11, cw - 16, 20), 0);
                continue;
            }

            bool prevCard = i > 0 && items[i - 1].Kind != 0;
            bool nextCard = i + 1 < items.Count && items[i + 1].Kind != 0;
            int topRad = prevCard ? 6 : 16;
            int botRad = nextCard ? 6 : 16;
            Rectangle card = CardRect(i);
            bool clickable = IsClickable(it);
            Color cardFill = clickable && hover == i ? Theme.SurfaceHigh : Theme.Surface;
            Color subCol = Util.Lerp(Theme.Muted, Theme.Text, 0.16);

            using (GraphicsPath p = RoundCorners(card, topRad, topRad, botRad, botRad))
            using (SolidBrush b = new SolidBrush(cardFill))
                g.FillPath(b, p);

            if (HasIcon(it))
            {
                if (it.Kind == 5)
                {
                    Rectangle badge = new Rectangle(card.X + 12, card.Y + (card.Height - 36) / 2, 36, 36);
                    using (GraphicsPath bp = Gfx.Round(badge, 10))
                    using (SolidBrush bb = new SolidBrush(hover == i ? Theme.Container : Theme.SurfaceTop))
                        g.FillPath(bb, bp);
                    RectangleF ir = new RectangleF(badge.X + 9, badge.Y + 9, 18, 18);
                    RadixIcons.Draw(g, it.Icon, ir, hover == i ? Theme.Accent : Theme.Text);
                }
                else
                {
                    RectangleF ir = new RectangleF(card.X + 16, card.Y + (card.Height - 18) / 2f, 18, 18);
                    RadixIcons.Draw(g, it.Icon, ir, it.Danger ? Color.FromArgb(245, 130, 140) : Theme.Muted);
                }
            }

            int textLeft = card.X + TextLeftPad(it);
            int textW = TextWidth(it);
            string sub = DisplaySub(it);
            int subH = i < subHts.Length ? subHts[i] : 17;

            if (it.Kind == 6)
            {
                Txt.Draw(g, it.Title, TitleFont, Theme.Text, new RectangleF(textLeft, card.Y + 10, cw - TextLeftPad(it) - 20, 19), 0);
                int barW = Math.Max(80, cw - TextLeftPad(it) - 20);
                Rectangle track = new Rectangle(textLeft, card.Y + 34, barW, 7);
                using (GraphicsPath tp = Gfx.Round(track, 3))
                using (SolidBrush tb = new SolidBrush(Theme.SurfaceTop))
                    g.FillPath(tb, tp);
                float frac = it.LimitBytes > 0 ? Math.Max(0.02f, Math.Min(1f, (float)it.UsedBytes / it.LimitBytes)) : 0f;
                if (it.UsedBytes > 0 && frac > 0f)
                {
                    Rectangle fillR = new Rectangle(track.X, track.Y, Math.Max(8, (int)(track.Width * frac)), track.Height);
                    using (GraphicsPath fp = Gfx.Round(fillR, 3))
                    using (SolidBrush fb = new SolidBrush(Theme.Accent))
                        g.FillPath(fb, fp);
                }
                Txt.Draw(g, sub, SubFont, subCol, new RectangleF(textLeft, card.Y + 47, barW, 17), 0);
                continue;
            }

            int titleH = (titleHts != null && i < titleHts.Length) ? titleHts[i] : 18;
            Color titleCol = it.Danger ? Color.FromArgb(255, 170, 175) : Theme.Text;
            if (string.IsNullOrEmpty(sub))
            {
                using (StringFormat tSf = new StringFormat())
                using (SolidBrush tBr = new SolidBrush(titleCol))
                {
                    tSf.Trimming = StringTrimming.EllipsisWord;
                    g.DrawString(it.Title ?? "", TitleFont, tBr, new RectangleF(textLeft, card.Y + Math.Max(8f, (card.Height - titleH) / 2f), textW, titleH), tSf);
                }
            }
            else
            {
                int totalTextH = titleH + 1 + subH;
                int textTop = card.Y + Math.Max(8, (card.Height - totalTextH) / 2);
                using (StringFormat tSf = new StringFormat())
                using (SolidBrush tBr = new SolidBrush(titleCol))
                {
                    tSf.Trimming = StringTrimming.EllipsisWord;
                    g.DrawString(it.Title ?? "", TitleFont, tBr, new RectangleF(textLeft, textTop, textW, titleH), tSf);
                }
                int swOff = 0;
                if (it.Kind == 3 && it.Swatches != null && it.Sel >= 0 && it.Sel < it.Swatches.Length)
                {
                    RectangleF swRc = new RectangleF(textLeft, textTop + titleH + 5, 9, 9);
                    using (SolidBrush sb = new SolidBrush(it.Swatches[it.Sel]))
                        g.FillEllipse(sb, swRc);
                    swOff = 14;
                }
                using (StringFormat subSf = new StringFormat())
                using (SolidBrush subBr = new SolidBrush(subCol))
                {
                    subSf.Trimming = StringTrimming.EllipsisWord;
                    g.DrawString(sub, SubFont, subBr, new RectangleF(textLeft + swOff, textTop + titleH + 1, Math.Max(60, textW - swOff), subH), subSf);
                }
            }

            if (it.Kind == 1)
            {
                Rectangle sr = SwitchRect(i);
                Color track = Util.Lerp(Theme.SurfaceTop, Theme.Accent, it.Knob);
                using (GraphicsPath p = Gfx.Round(sr, 13))
                using (SolidBrush b = new SolidBrush(track))
                    g.FillPath(b, p);
                if (it.Knob < 0.5f)
                {
                    using (GraphicsPath p = Gfx.Round(sr, 13))
                    using (Pen pen = new Pen(Color.FromArgb((int)((1f - it.Knob) * 140), Theme.Muted), 1.3f))
                        g.DrawPath(pen, p);
                }
                float ks = 15f + it.Knob * 5f;
                float offX = sr.X + (sr.Height - 15f) / 2f;
                float onX = sr.Right - (sr.Height - 20f) / 2f - 20f;
                float kx = offX + it.Knob * (onX - offX);
                float ky = sr.Y + (sr.Height - ks) / 2f;
                using (SolidBrush kb = new SolidBrush(Util.Lerp(Theme.Muted, Theme.OnAccent, it.Knob)))
                    g.FillEllipse(kb, kx, ky, ks, ks);
                if (it.Knob > 0.65f)
                {
                    RectangleF ck = new RectangleF(kx + 3.5f, ky + 3.5f, ks - 7f, ks - 7f);
                    RadixIcons.Draw(g, "check", ck, Color.FromArgb((int)((it.Knob - 0.65f) / 0.35f * 255), Theme.Accent));
                }
            }
            else if (it.Kind == 2)
            {
                if (!string.IsNullOrEmpty(it.Btn))
                {
                    Rectangle br = BtnRect(i);
                    bool hot = hover == i;
                    Color fill = it.Danger ? Util.Lerp(Color.FromArgb(92, 42, 48), Color.FromArgb(124, 54, 62), hot ? 1 : 0)
                                           : Util.Lerp(Theme.Container, Theme.SurfaceTop, hot ? 1 : 0);
                    using (GraphicsPath p = Gfx.Round(br, 14))
                    using (SolidBrush b = new SolidBrush(fill))
                        g.FillPath(b, p);
                    Txt.Draw(g, it.Btn, BadgeFont, it.Danger ? Color.FromArgb(255, 180, 185) : Theme.Text, br, 1);
                }
                else
                {
                    RectangleF ch = new RectangleF(card.Right - 32, card.Y + (card.Height - 16) / 2f, 16, 16);
                    RadixIcons.Draw(g, "navigate_next", ch, Theme.Muted);
                }
            }
            else if (it.Kind == 3 || it.Kind == 5)
            {
                RectangleF ch = new RectangleF(card.Right - 32, card.Y + (card.Height - 16) / 2f, 16, 16);
                RadixIcons.Draw(g, "navigate_next", ch, hover == i ? Theme.Text : Theme.Muted);
            }
            else if (it.Kind == 4)
            {
                int sw = Math.Max(80, StatWidth(it));
                Rectangle vr = new Rectangle(card.Right - sw - 16, card.Y + (card.Height - 20) / 2, sw, 20);
                if (it.Loading) Bar(g, new Rectangle(vr.Right - 100, vr.Y + 4, 100, 12), 5);
                else Txt.Draw(g, it.Value, BadgeFont, it.Danger ? Color.FromArgb(245, 150, 155) : (it.On ? Theme.Accent : subCol), vr, 2);
            }
        }

        if (enterAnim < 0.999f)
        {
            g.ResetTransform();
            int fadeA = Math.Max(0, Math.Min(255, (int)((1f - enterAnim) * 140)));
            if (fadeA > 0)
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(fadeA, Theme.Bg)))
                    g.FillRectangle(fb, ClientRectangle);
        }

        if (contentH > Height)
        {
            float aFrac = (hoverBar || dragBar) ? 1f : Math.Max(0.18f, barAlpha);
            Rectangle th = BarThumb();
            if (!th.IsEmpty)
            {
                Color barCol = (hoverBar || dragBar)
                    ? Color.FromArgb((int)(185 * aFrac), Theme.Muted)
                    : Color.FromArgb((int)(255 * aFrac * 0.30f), Theme.SurfaceTop);
                using (GraphicsPath bp = Gfx.Round(th, Math.Max(1, th.Width / 2)))
                using (SolidBrush bb = new SolidBrush(barCol))
                    g.FillPath(bb, bp);
            }
        }
    }
}
