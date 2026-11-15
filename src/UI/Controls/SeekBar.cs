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
//  Metrolist Material 3 Slider (Default, Squiggly, Wavy, Slim)
// ===============================================================
class SeekBar : Control
{
    public double Value;
    public Color Backdrop = Theme.Surface;
    public bool AllowSquiggly = false;
    public bool Playing = false;
    public bool IsDragging { get; private set; }
    public Action<double> Committed;
    public Action<double> Dragged;
    float grow;
    float phase;
    readonly Stopwatch waveClock = Stopwatch.StartNew();
    double lastWaveSec;
    System.Windows.Forms.Timer waveTimer;

    public SeekBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
    }

    public void UpdateWaveState(bool isPlaying)
    {
        Playing = isPlaying;
        bool needWave = AllowSquiggly && isPlaying && (Theme.SliderStyle == 1 || Theme.SliderStyle == 2);
        if (needWave && waveTimer == null)
        {
            waveTimer = new System.Windows.Forms.Timer();
            waveTimer.Interval = 4;
            waveTimer.Tick += delegate
            {
                double now = waveClock.Elapsed.TotalSeconds;
                float dt = Math.Min(0.05f, Math.Max(0f, (float)(now - lastWaveSec)));
                lastWaveSec = now;
                phase = (phase + dt * 6.6f) % (float)(Math.PI * 2.0);
                Invalidate();
            };
        }
        if (needWave && (waveTimer == null || !waveTimer.Enabled))
            lastWaveSec = waveClock.Elapsed.TotalSeconds;
        if (waveTimer != null) waveTimer.Enabled = needWave;
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && waveTimer != null) waveTimer.Dispose();
        base.Dispose(disposing);
    }

    double Frac(int x)
    {
        double pad = 8;
        return Math.Max(0, Math.Min(1, (x - pad) / Math.Max(1, Width - 2 * pad)));
    }

    void Grow(float to) { Anim.Run(Anim.K(this, "g"), grow, to, 140, Anim.Out, delegate(float v) { grow = v; Invalidate(); }, null); }

    protected override void OnMouseEnter(EventArgs e) { Grow(1f); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { if (!IsDragging) Grow(0f); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            IsDragging = true;
            Grow(1f);
            Value = Frac(e.X);
            Invalidate();
            if (Dragged != null) Dragged(Value);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsDragging)
        {
            Value = Frac(e.X);
            Invalidate();
            if (Dragged != null) Dragged(Value);
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (IsDragging)
        {
            IsDragging = false;
            Value = Frac(e.X);
            if (!ClientRectangle.Contains(e.Location)) Grow(0f);
            Invalidate();
            if (Committed != null) Committed(Value);
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Backdrop);

        int style = AllowSquiggly ? Theme.SliderStyle : 0;
        float pad = 8f, cy = Height / 2f;
        float h = style == 3 ? (2.5f + 1.5f * grow) : (4f + 2f * grow);
        float w = Width - 2 * pad;
        float fw = (float)(w * Math.Max(0, Math.Min(1, Value)));

        // Unplayed portion of track
        float unplayedX = pad + fw;
        float unplayedW = Math.Max(0f, w - fw);
        if (unplayedW > 1f)
        {
            RectangleF track = new RectangleF(unplayedX, cy - h / 2, unplayedW, h);
            using (GraphicsPath p = Gfx.Round(Rectangle.Round(track), (int)(h / 2)))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(65, Theme.Text)))
                g.FillPath(b, p);
        }

        // Played portion of track (Squiggly / Wavy / Default / Slim)
        if (fw > 2f)
        {
            if ((style == 1 || style == 2) && (Playing || grow > 0.05f))
            {
                float amp = (style == 1 ? 3.2f : 2.2f) * (Playing ? 1f : 0.4f * grow) * (1f - 0.5f * (IsDragging ? 1f : 0f));
                float waveLen = style == 1 ? 22f : 34f;
                int steps = Math.Max(4, (int)(fw / 2.5f));
                PointF[] pts = new PointF[steps + 1];
                for (int i = 0; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    float x = pad + t * fw;
                    // Dampen amplitude near endpoints for clean cap join
                    float edge = Math.Min(1f, Math.Min(x - pad, (pad + fw) - x) / 10f);
                    float y = cy + (float)Math.Sin((x / waveLen) * Math.PI * 2.0 - phase) * amp * edge;
                    pts[i] = new PointF(x, y);
                }
                using (Pen wp = new Pen(Theme.Accent, 3.2f))
                {
                    wp.StartCap = LineCap.Round;
                    wp.EndCap = LineCap.Round;
                    wp.LineJoin = LineJoin.Round;
                    g.DrawLines(wp, pts);
                }
            }
            else
            {
                using (GraphicsPath p = Gfx.Round(Rectangle.Round(new RectangleF(pad, cy - h / 2, fw, h)), (int)(h / 2)))
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                    g.FillPath(b, p);
            }
        }

        // Thumb handle (Material 3 vertical pill for Squiggly, circle for Default/Wavy)
        if (style == 1 && AllowSquiggly)
        {
            float thW = 4f + 2f * grow;
            float thH = 14f + 3f * grow;
            using (GraphicsPath p = Gfx.Round(Rectangle.Round(new RectangleF(pad + fw - thW / 2, cy - thH / 2, thW, thH)), 3))
            using (SolidBrush b = new SolidBrush(Theme.Accent))
                g.FillPath(b, p);
        }
        else if (grow > 0.02f || AllowSquiggly)
        {
            float r = AllowSquiggly ? (4.5f + 2f * grow) : (6f * grow);
            if (r > 0.5f)
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                    g.FillEllipse(b, pad + fw - r, cy - r, r * 2, r * 2);
            }
        }
    }
}
