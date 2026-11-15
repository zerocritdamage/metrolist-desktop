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
//  Small custom controls
// ===============================================================
// ===============================================================
//  Tiny tween engine: one shared timer drives every animation
// ===============================================================
static class Anim
{
    class Tw
    {
        public string Key;
        public float From, To;
        public int Ms;
        public Func<float, float> Ease;
        public Action<float> Set;
        public Action Done;
        public double StartMs;
    }

    static readonly List<Tw> active = new List<Tw>();
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static System.Windows.Forms.Timer timer;

    public static float Linear(float t) { return t; }
    public static float Out(float t) { float u = 1f - t; return 1f - u * u * u; }
    public static float OutQuart(float t) { float u = 1f - t; float u2 = u * u; return 1f - u2 * u2; }
    public static float InOut(float t)
    {
        return t < 0.5f ? 4f * t * t * t : 1f - (float)Math.Pow(-2f * t + 2f, 3) / 2f;
    }

    public static string K(object owner, string name)
    {
        return RuntimeHelpers.GetHashCode(owner) + ":" + name;
    }

    public static void Cancel(string key)
    {
        for (int i = active.Count - 1; i >= 0; i--) if (active[i].Key == key) active.RemoveAt(i);
    }

    public static void Run(string key, float from, float to, int ms, Func<float, float> ease, Action<float> set, Action done)
    {
        Cancel(key);
        if (ms <= 0 || Math.Abs(from - to) < 0.0001f)
        {
            set(to);
            if (done != null) done();
            return;
        }
        Tw t = new Tw();
        t.Key = key; t.From = from; t.To = to; t.Ms = ms; t.Ease = ease; t.Set = set; t.Done = done;
        t.StartMs = clock.Elapsed.TotalSeconds * 1000.0;
        active.Add(t);
        if (timer == null)
        {
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 4;
            timer.Tick += Tick;
        }
        if (!timer.Enabled) timer.Start();
    }

    static void Tick(object sender, EventArgs e)
    {
        double now = clock.Elapsed.TotalSeconds * 1000.0;
        List<Tw> snap = new List<Tw>(active);
        foreach (Tw t in snap)
        {
            if (!active.Contains(t)) continue;
            float p = Math.Min(1f, (float)((now - t.StartMs) / t.Ms));
            try { t.Set(t.From + (t.To - t.From) * t.Ease(p)); } catch { active.Remove(t); continue; }
            if (p >= 1f)
            {
                active.Remove(t);
                try { if (t.Done != null) t.Done(); } catch { }
            }
        }
        if (active.Count == 0) timer.Stop();
    }
}
