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

struct ArtistHit
{
    public string Name;
    public string BrowseId;
    public RectangleF Rect;
    public bool Ellipsized;
}

static class Txt
{
    static StringFormat Make(StringAlignment a)
    {
        StringFormat f = new StringFormat(StringFormatFlags.NoWrap);
        f.Alignment = a;
        f.LineAlignment = StringAlignment.Center;
        f.Trimming = StringTrimming.EllipsisCharacter;
        return f;
    }
    static StringFormat MakeTypo()
    {
        StringFormat f = new StringFormat(StringFormat.GenericTypographic);
        f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
        f.LineAlignment = StringAlignment.Center;
        f.Trimming = StringTrimming.None;
        return f;
    }
    static readonly StringFormat L = Make(StringAlignment.Near);
    static readonly StringFormat C = Make(StringAlignment.Center);
    static readonly StringFormat R = Make(StringAlignment.Far);
    static readonly StringFormat Typo = MakeTypo();
    static readonly Bitmap mbmp = new Bitmap(1, 1);
    static readonly Graphics mg = Graphics.FromImage(mbmp);

    public static float Measure(string s, Font f)
    {
        if (string.IsNullOrEmpty(s)) return 0f;
        lock (mg) return mg.MeasureString(s, f, 100000, L).Width;
    }

    public static float MeasureExact(string s, Font f)
    {
        if (string.IsNullOrEmpty(s)) return 0f;
        lock (mg) return mg.MeasureString(s, f, 100000, Typo).Width;
    }

    // align: 0 left, 1 center, 2 right
    public static void Draw(Graphics g, string s, Font f, Color c, RectangleF r, int align)
    {
        if (string.IsNullOrEmpty(s)) return;
        using (SolidBrush b = new SolidBrush(c))
            g.DrawString(s, f, b, r, align == 0 ? L : (align == 1 ? C : R));
    }

    public static List<ArtistHit> LayoutArtists(List<KeyValuePair<string, string>> artists, Font f, float x, float y, float maxW, float lineH, bool centered, out float endX)
    {
        List<ArtistHit> res = new List<ArtistHit>();
        endX = x;
        if (artists == null || artists.Count == 0 || maxW <= 8f) return res;

        float commaW = MeasureExact(", ", f);
        float[] widths = new float[artists.Count];
        float totalW = 0f;
        for (int i = 0; i < artists.Count; i++)
        {
            if (i > 0) totalW += commaW;
            widths[i] = MeasureExact(artists[i].Key, f);
            totalW += widths[i];
        }

        float curX = centered ? x + Math.Max(0f, (maxW - Math.Min(totalW, maxW)) / 2f) : x;
        float rightLim = x + maxW;
        for (int i = 0; i < artists.Count; i++)
        {
            if (i > 0)
            {
                if (curX + commaW >= rightLim - 10f) break;
                curX += commaW;
            }
            float avail = rightLim - curX;
            if (avail < 14f) break;
            bool ell = widths[i] > avail;
            float drawW = Math.Min(widths[i], avail);
            res.Add(new ArtistHit
            {
                Name = artists[i].Key,
                BrowseId = artists[i].Value ?? "",
                Rect = new RectangleF(curX, y, Math.Max(1f, drawW), lineH),
                Ellipsized = ell
            });
            curX += drawW;
            if (ell) break;
        }
        endX = curX;
        return res;
    }

    public static float DrawArtists(Graphics g, List<ArtistHit> hits, Font f, Color normalCol, Color hoverCol, int hoverIdx, bool underlineHover)
    {
        if (hits == null || hits.Count == 0) return 0f;
        float endX = hits[0].Rect.X;
        float commaW = MeasureExact(", ", f);
        using (SolidBrush nb = new SolidBrush(normalCol))
        using (SolidBrush hb = new SolidBrush(hoverCol))
        {
            for (int i = 0; i < hits.Count; i++)
            {
                ArtistHit h = hits[i];
                if (i > 0)
                {
                    RectangleF cr = new RectangleF(h.Rect.X - commaW, h.Rect.Y, commaW + 2f, h.Rect.Height);
                    g.DrawString(", ", f, nb, cr, Typo);
                }
                bool hot = (i == hoverIdx);
                RectangleF drawR = new RectangleF(h.Rect.X, h.Rect.Y, h.Rect.Width + 2f, h.Rect.Height);
                if (h.Ellipsized)
                {
                    StringFormat clipFmt = new StringFormat(Typo);
                    clipFmt.Trimming = StringTrimming.EllipsisCharacter;
                    g.DrawString(h.Name, f, hot ? hb : nb, h.Rect, clipFmt);
                }
                else
                {
                    g.DrawString(h.Name, f, hot ? hb : nb, drawR, Typo);
                }
                if (hot && underlineHover)
                {
                    using (Pen p = new Pen(hoverCol, 1.1f))
                    {
                        float uy = h.Rect.Bottom - 2f;
                        g.DrawLine(p, h.Rect.X, uy, h.Rect.Right, uy);
                    }
                }
                endX = h.Rect.Right;
            }
        }
        return endX;
    }
}
