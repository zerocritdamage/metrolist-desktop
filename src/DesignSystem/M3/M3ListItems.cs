using System;
using System.Drawing;

#if METROLIST_DEV
enum M3ListDensity
{
    Compact = 48,
    OneLine = 56,
    TwoLine = 72,
    ThreeLine = 88
}
#endif

static class M3ListItems
{
#if METROLIST_DEV
    public static int HeightPx(M3ListDensity density)
    {
        return Dimensions.Dp((float)density);
    }

    public static int HorizontalPaddingPx()
    {
        return Dimensions.Dp(16f);
    }

    public static int LeadingGapPx()
    {
        return Dimensions.Dp(16f);
    }

    public static int TrailingGapPx()
    {
        return Dimensions.Dp(12f);
    }
#endif

    public static void DrawStateBackground(
        Graphics g, RectangleF bounds, bool active, bool selected,
        float hoverAmt, float pressAmt, float cornerRadius)
    {
        if (g == null || bounds.Width <= 1f || bounds.Height <= 1f) return;
        float rad = cornerRadius >= 0f ? cornerRadius : Dimensions.DpF(12f);

        if (active)
        {
            Color fill = M3Buttons.ApplyStateLayer(Theme.PrimaryContainer, Theme.OnPrimaryContainer, hoverAmt, pressAmt);
            using (SolidBrush sb = new SolidBrush(fill))
                Gfx.FillRoundF(g, bounds, bounds.Height * 0.5f, sb);
        }
        else if (selected)
        {
            Color fill = M3Buttons.ApplyStateLayer(Theme.PrimaryContainer, Theme.OnPrimaryContainer, hoverAmt, pressAmt);
            using (SolidBrush sb = new SolidBrush(fill))
                Gfx.FillRoundF(g, bounds, rad, sb);
        }
        else if (hoverAmt > 0.01f || pressAmt > 0.01f)
        {
            Color stateCol = M3Buttons.ApplyStateLayer(Color.Transparent, Theme.Text, hoverAmt, pressAmt);
            if (stateCol.A > 0)
            {
                using (SolidBrush hb = new SolidBrush(stateCol))
                    Gfx.FillRoundF(g, bounds, rad, hb);
            }
        }
    }

#if METROLIST_DEV
    public static void DrawListItem(
        Graphics g, RectangleF bounds,
        string headline, string supporting,
        IK? leadingIcon, bool leadingFilled, Color? leadingTint,
        string trailingText, IK? trailingIcon,
        bool selected, bool segmented, bool isFirst, bool isLast,
        float hoverAmt, float pressAmt)
    {
        if (g == null || bounds.Width <= 4f || bounds.Height <= 4f) return;

        Color headlineCol = selected ? Theme.OnPrimaryContainer : Theme.Text;
        Color supportingCol = selected ? Color.FromArgb(215, Theme.OnPrimaryContainer) : Theme.Muted;

        if (segmented)
        {
            Color baseFill = selected ? Theme.PrimaryContainer : Theme.CardFill(false);
            M3Cards.DrawSegmentedItem(
                g, bounds, isFirst, isLast,
                M3Cards.GroupOuterRadiusPx(), M3Cards.GroupInnerRadiusPx(),
                baseFill, headlineCol, hoverAmt, pressAmt, pressAmt * 0.6f);
        }
        else
        {
            DrawStateBackground(g, bounds, false, selected, hoverAmt, pressAmt, Dimensions.DpF(12f));
        }

        float padX = HorizontalPaddingPx();
        float x = bounds.X + padX;
        float rightEdge = bounds.Right - padX;
        bool threeLineAlign = bounds.Height >= Dimensions.DpF(80f);
        float topPadding = threeLineAlign ? Dimensions.DpF(12f) : 0f;

        if (leadingIcon.HasValue)
        {
            float icoSz = Dimensions.DpF(24f);
            float iy = threeLineAlign ? (bounds.Y + topPadding) : (bounds.Y + (bounds.Height - icoSz) * 0.5f);
            Color lCol = leadingTint.HasValue ? leadingTint.Value : (selected ? Theme.OnPrimaryContainer : Theme.Muted);
            Ico.Draw(g, leadingIcon.Value, new RectangleF(x, iy, icoSz, icoSz), lCol, leadingFilled);
            x += icoSz + LeadingGapPx();
        }

        if (trailingIcon.HasValue)
        {
            float tIcoSz = Dimensions.DpF(20f);
            float tX = rightEdge - tIcoSz;
            float tY = threeLineAlign ? (bounds.Y + topPadding) : (bounds.Y + (bounds.Height - tIcoSz) * 0.5f);
            Color tCol = selected ? Theme.OnPrimaryContainer : Theme.Muted;
            Ico.Draw(g, trailingIcon.Value, new RectangleF(tX, tY, tIcoSz, tIcoSz), tCol, false);
            rightEdge = tX - TrailingGapPx();
        }

        if (!string.IsNullOrEmpty(trailingText))
        {
            float tw = Math.Min(Dimensions.DpF(96f), Txt.Measure(trailingText, Theme.SmallBold) + Dimensions.DpF(4f));
            RectangleF trRf = new RectangleF(rightEdge - tw, bounds.Y, tw, bounds.Height);
            Txt.Draw(g, trailingText, Theme.SmallBold, selected ? Theme.OnPrimaryContainer : Theme.Muted, trRf, 2);
            rightEdge -= tw + TrailingGapPx();
        }

        float textW = Math.Max(20f, rightEdge - x);
        if (string.IsNullOrEmpty(supporting))
        {
            float h = Dimensions.DpF(20f);
            float y = threeLineAlign ? (bounds.Y + topPadding) : (bounds.Y + (bounds.Height - h) * 0.5f);
            Txt.Draw(g, headline ?? "", Theme.BodyMed, headlineCol, new RectangleF(x, y, textW, h), 0);
        }
        else
        {
            float h1 = Dimensions.DpF(20f);
            float h2 = Dimensions.DpF(17f);
            float gap = Dimensions.DpF(2f);
            float totH = h1 + gap + h2;
            float topY = threeLineAlign ? (bounds.Y + topPadding) : (bounds.Y + (bounds.Height - totH) * 0.5f);
            Txt.Draw(g, headline ?? "", selected ? Theme.BodyBold : Theme.BodyMed, headlineCol, new RectangleF(x, topY, textW, h1), 0);
            Txt.Draw(g, supporting, Theme.Small, supportingCol, new RectangleF(x, topY + h1 + gap, textW, h2), 0);
        }
    }
#endif
}
