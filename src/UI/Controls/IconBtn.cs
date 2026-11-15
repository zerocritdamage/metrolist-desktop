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

class IconBtn : Control
{
    public IK Kind;
    public Color Backdrop = Theme.Surface;
    public bool Active;
    public float Pad = 0.2f;
    public string AvatarKey;
    float hoverAmt, pressAmt, popT = -1f, spin;
    bool busy;
    readonly Stopwatch spinClock = Stopwatch.StartNew();
    double lastSpinSec;
    System.Windows.Forms.Timer spinTimer;

    public IconBtn(IK kind)
    {
        Kind = kind;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
    }

    // Shows a rotating ring (used on the play button while a song is loading).
    public bool Busy
    {
        get { return busy; }
        set
        {
            if (busy == value) return;
            busy = value;
            if (busy)
            {
                lastSpinSec = spinClock.Elapsed.TotalSeconds;
                if (spinTimer == null)
                {
                    spinTimer = new System.Windows.Forms.Timer();
                    spinTimer.Interval = 4;
                    spinTimer.Tick += delegate
                    {
                        double now = spinClock.Elapsed.TotalSeconds;
                        float dt = Math.Min(0.05f, Math.Max(0f, (float)(now - lastSpinSec)));
                        lastSpinSec = now;
                        spin = (spin + dt * 520f) % 360f;
                        Invalidate();
                    };
                }
                spinTimer.Start();
            }
            else if (spinTimer != null) spinTimer.Stop();
            Invalidate();
        }
    }

    // Little "pop" used when a song is liked.
    public void Pop()
    {
        Anim.Run(Anim.K(this, "pop"), 0f, 1f, 380, Anim.Linear, delegate(float v) { popT = v; Invalidate(); },
                 delegate { popT = -1f; Invalidate(); });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && spinTimer != null) spinTimer.Dispose();
        base.Dispose(disposing);
    }

    void Hover(float to) { Anim.Run(Anim.K(this, "h"), hoverAmt, to, 140, Anim.Out, delegate(float v) { hoverAmt = v; Invalidate(); }, null); }
    void Press(float to, int ms) { Anim.Run(Anim.K(this, "p"), pressAmt, to, ms, Anim.Out, delegate(float v) { pressAmt = v; Invalidate(); }, null); }

    protected override void OnMouseEnter(EventArgs e) { Hover(1f); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover(0f); Press(0f, 120); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Press(1f, 80); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Press(0f, 220); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Backdrop);
        RectangleF full = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
        Color ic = Active ? Theme.Accent : Theme.Text;

        int a = (int)(34 * hoverAmt + 30 * pressAmt);
        if (a > 0)
            using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Min(255, a), 255, 255, 255)))
                g.FillEllipse(b, full);

        if (busy)
        {
            RectangleF ring = RectangleF.Inflate(full, -1f, -1f);
            using (Pen tr = new Pen(Color.FromArgb(55, Theme.Accent), 2.5f)) g.DrawEllipse(tr, ring);
            using (Pen rp = new Pen(Theme.Accent, 2.5f))
            {
                rp.StartCap = LineCap.Round;
                rp.EndCap = LineCap.Round;
                g.DrawArc(rp, ring, spin, 110f);
            }
        }

        float pad = Pad * Math.Min(Width, Height);
        float sc = 1f - 0.1f * pressAmt;
        if (popT >= 0f) sc *= 1f + 0.38f * (float)Math.Sin(Math.PI * popT);
        if (!Enabled) ic = Color.FromArgb(90, ic);
        GraphicsState st = g.Save();
        g.TranslateTransform(Width / 2f, Height / 2f);
        g.ScaleTransform(sc, sc);
        g.TranslateTransform(-Width / 2f, -Height / 2f);
        Bitmap av = !string.IsNullOrEmpty(AvatarKey) ? ArtLoader.GetThumb(AvatarKey) : null;
        if (av != null)
        {
            int d = Math.Max(18, Math.Min(Width, Height) - 8);
            Rectangle avRc = new Rectangle((Width - d) / 2, (Height - d) / 2, d, d);
            Gfx.DrawRoundImage(g, av, avRc, Theme.RPill);
        }
        else
            Ico.Draw(g, Kind, new RectangleF(pad, pad, Width - 2 * pad, Height - 2 * pad), ic);
        g.Restore(st);
    }
}
