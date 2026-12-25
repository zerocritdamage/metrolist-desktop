using System;
using System.Drawing;
using System.Drawing.Drawing2D;

enum M3ButtonStyle
{
    Filled,
    Tonal,
    Outlined,
    Text,
    Elevated
}

enum M3IconButtonStyle
{
    Standard,
    Filled,
    Tonal,
    Outlined
}

enum M3FabSize
{
    Small,
    Regular,
    Extended
}

enum M3SegmentPosition
{
    Single,
    Leading,
    Middle,
    Trailing
}

struct M3ButtonColors
{
    public Color Container;
    public Color Content;
    public Color Outline;
    public Color DisabledContainer;
    public Color DisabledContent;

    public static M3ButtonColors Resolve(M3ButtonStyle style)
    {
        M3ButtonColors c = new M3ButtonColors();
        c.DisabledContent = Color.FromArgb(97, Theme.Text);
        if (style == M3ButtonStyle.Filled)
        {
            c.Container = Theme.Accent;
            c.Content = Theme.OnAccent;
            c.Outline = Color.Transparent;
            c.DisabledContainer = Color.FromArgb(31, Theme.Text);
        }
        else if (style == M3ButtonStyle.Tonal)
        {
            c.Container = Theme.SecondaryContainer;
            c.Content = Theme.OnSecondaryContainer;
            c.Outline = Color.Transparent;
            c.DisabledContainer = Color.FromArgb(31, Theme.Text);
        }
        else if (style == M3ButtonStyle.Outlined)
        {
            c.Container = Color.Transparent;
            c.Content = Theme.Text;
            c.Outline = Theme.OutlineVariant;
            c.DisabledContainer = Color.Transparent;
        }
        else if (style == M3ButtonStyle.Elevated)
        {
            c.Container = Theme.SurfaceContainerHigh;
            c.Content = Theme.Accent;
            c.Outline = Color.Transparent;
            c.DisabledContainer = Color.FromArgb(31, Theme.Text);
        }
        else
        {
            c.Container = Color.Transparent;
            c.Content = Theme.Accent;
            c.Outline = Color.Transparent;
            c.DisabledContainer = Color.Transparent;
        }
        return c;
    }

    public static M3ButtonColors ResolveIcon(M3IconButtonStyle style, bool toggled)
    {
        M3ButtonColors c = new M3ButtonColors();
        c.DisabledContent = Color.FromArgb(97, Theme.Text);
        if (style == M3IconButtonStyle.Filled)
        {
            c.Container = toggled ? Theme.Accent : Theme.SurfaceContainerHighest;
            c.Content = toggled ? Theme.OnAccent : Theme.Accent;
            c.Outline = Color.Transparent;
            c.DisabledContainer = Color.FromArgb(31, Theme.Text);
        }
        else if (style == M3IconButtonStyle.Tonal)
        {
            c.Container = toggled ? Theme.SecondaryContainer : Theme.SurfaceContainerHigh;
            c.Content = toggled ? Theme.OnSecondaryContainer : Theme.Muted;
            c.Outline = Color.Transparent;
            c.DisabledContainer = Color.FromArgb(31, Theme.Text);
        }
        else if (style == M3IconButtonStyle.Outlined)
        {
            c.Container = toggled ? Theme.Text : Color.Transparent;
            c.Content = toggled ? Theme.OnOf(Theme.Text) : Theme.Text;
            c.Outline = toggled ? Color.Transparent : Theme.OutlineVariant;
            c.DisabledContainer = Color.Transparent;
        }
        else
        {
            c.Container = Color.Transparent;
            c.Content = toggled ? Theme.Accent : Theme.Text;
            c.Outline = Color.Transparent;
            c.DisabledContainer = Color.Transparent;
        }
        return c;
    }

    public static M3ButtonColors ResolveFab(bool useSecondaryContainer)
    {
        M3ButtonColors c = new M3ButtonColors();
        c.Container = useSecondaryContainer ? Theme.SecondaryContainer : Theme.PrimaryContainer;
        c.Content = useSecondaryContainer ? Theme.OnSecondaryContainer : Theme.OnPrimaryContainer;
        c.Outline = Color.Transparent;
        c.DisabledContainer = Color.FromArgb(31, Theme.Text);
        c.DisabledContent = Color.FromArgb(97, Theme.Text);
        return c;
    }
}

static class M3Buttons
{
    public const float HoverStateAlpha = 0.08f;
    public const float FocusStateAlpha = 0.12f;
    public const float PressStateAlpha = 0.12f;
    public const float DisabledContainerAlpha = 0.12f;
    public const float DisabledContentAlpha = 0.38f;

#if METROLIST_DEV
    public static float ConnectedGapPx()
    {
        return Math.Max(2f, Dimensions.DpF(2f));
    }
#endif

    public static float ConnectedInnerRadiusPx(float heightPx)
    {
        return heightPx <= Dimensions.DpF(36f) ? Dimensions.DpF(4f) : Dimensions.DpF(8f);
    }

    public static int FabDimensionPx(M3FabSize size)
    {
        return size == M3FabSize.Small ? Dimensions.Dp(40) : Dimensions.Dp(56);
    }

    public static float FabCornerRadiusPx(M3FabSize size)
    {
        return size == M3FabSize.Small ? Dimensions.DpF(12f) : Dimensions.DpF(16f);
    }

    public static Color ApplyStateLayer(Color container, Color content, float hoverAmt, float pressAmt)
    {
        float h = hoverAmt < 0f ? 0f : (hoverAmt > 1f ? 1f : hoverAmt);
        float p = pressAmt < 0f ? 0f : (pressAmt > 1f ? 1f : pressAmt);
        float a = Math.Min(0.20f, h * HoverStateAlpha + p * PressStateAlpha);
        if (a <= 0.001f) return container;
        if (container.A == 0)
            return Color.FromArgb(Math.Max(1, Math.Min(255, (int)Math.Round(255f * a))), content.R, content.G, content.B);
        if (container.A < 255)
        {
            Color rgb = Util.Lerp(
                Color.FromArgb(255, container.R, container.G, container.B),
                Color.FromArgb(255, content.R, content.G, content.B),
                a);
            return Color.FromArgb(container.A, rgb.R, rgb.G, rgb.B);
        }
        return Util.Lerp(container, content, a);
    }

    public static void ComputeConnectedSegmentRects(
        float startX, float y, float baseItemW, float height, int count, float gap,
        float[] pressAnims, float maxExpand, RectangleF[] outRects)
    {
        if (outRects == null || count <= 0 || outRects.Length < count) return;
        float[] delta = new float[count];
        if (pressAnims != null && count > 1 && maxExpand > 0.001f)
        {
            int n = Math.Min(count, pressAnims.Length);
            for (int i = 0; i < n; i++)
            {
                float pa = pressAnims[i];
                if (pa < 0f) pa = 0f;
                if (pa > 1f) pa = 1f;
                float gi = pa * maxExpand;
                if (gi < 0.001f) continue;
                delta[i] += gi;
                if (i == 0) delta[1] -= gi;
                else if (i == count - 1) delta[count - 2] -= gi;
                else { delta[i - 1] -= gi * 0.5f; delta[i + 1] -= gi * 0.5f; }
            }
        }
        float minW = Math.Min(baseItemW, Dimensions.DpF(20f));
        float[] widths = new float[count];
        float sum = 0f;
        for (int i = 0; i < count; i++)
        {
            float wF = Math.Max(minW, baseItemW + delta[i]);
            widths[i] = wF;
            sum += wF;
        }
        float targetSum = baseItemW * count;
        if (Math.Abs(sum - targetSum) > 0.01f)
        {
            float scale = targetSum / Math.Max(1f, sum);
            for (int i = 0; i < count; i++) widths[i] *= scale;
        }
        float fx = startX;
        for (int i = 0; i < count; i++)
        {
            outRects[i] = new RectangleF(fx, y, widths[i], height);
            fx += widths[i] + gap;
        }
    }

    public static void DrawButton(
        Graphics g, RectangleF r, string text, Font font, IK? icon, bool iconFilled,
        M3ButtonStyle style, float hoverAmt, float pressAmt, bool enabled)
    {
        M3ButtonColors c = M3ButtonColors.Resolve(style);
        Color fill = enabled ? c.Container : c.DisabledContainer;
        Color fg = enabled ? c.Content : c.DisabledContent;
        Color outline = enabled ? c.Outline : (c.Outline.A > 0 ? Color.FromArgb(64, Theme.OutlineVariant) : Color.Transparent);
        DrawButton(g, r, text, font, icon, iconFilled, fill, fg, outline, -1f, Dimensions.DpF(18f), hoverAmt, pressAmt, enabled, style == M3ButtonStyle.Elevated);
    }

    public static void DrawButton(
        Graphics g, RectangleF r, string text, Font font, IK? icon, bool iconFilled,
        Color container, Color content, Color outline, float cornerRadius, float iconSize,
        float hoverAmt, float pressAmt, bool enabled, bool elevated)
    {
        if (g == null || r.Width <= 1f || r.Height <= 1f) return;
        float rad = cornerRadius >= 0f ? Math.Min(r.Height * 0.5f, cornerRadius) : (r.Height * 0.5f);
        Color fg = enabled ? content : Color.FromArgb(97, content);
        Color fill = enabled ? ApplyStateLayer(container, fg, hoverAmt, pressAmt) : container;

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        if (elevated && enabled)
        {
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(Theme.LightMode ? 24 : 52, 0, 0, 0)))
                Gfx.FillRoundF(g, new RectangleF(r.X, r.Y + Dimensions.DpF(1.5f), r.Width, r.Height), rad, sh);
        }

        if (fill.A > 0)
        {
            using (GraphicsPath gp = Gfx.RoundF(r, rad))
            using (SolidBrush sb = new SolidBrush(fill))
                g.FillPath(sb, gp);
        }

        if (outline.A > 0)
        {
            RectangleF strokeR = new RectangleF(r.X + 0.5f, r.Y + 0.5f, Math.Max(1f, r.Width - 1f), Math.Max(1f, r.Height - 1f));
            float strokeRad = Math.Max(0f, rad - 0.5f);
            using (GraphicsPath op = Gfx.RoundF(strokeR, strokeRad))
            using (Pen pen = new Pen(outline, 1f))
                g.DrawPath(pen, op);
        }

        DrawCenteredContent(g, r, icon, iconFilled, iconSize, text, font, fg);
        g.Restore(st);
    }

    public static void DrawIconButton(
        Graphics g, RectangleF r, IK icon, bool iconFilled,
        M3IconButtonStyle style, bool toggled, float hoverAmt, float pressAmt, bool enabled, float iconSize)
    {
        M3ButtonColors c = M3ButtonColors.ResolveIcon(style, toggled);
        Color fill = enabled ? c.Container : c.DisabledContainer;
        Color fg = enabled ? c.Content : c.DisabledContent;
        Color outline = enabled ? c.Outline : (c.Outline.A > 0 ? Color.FromArgb(64, Theme.OutlineVariant) : Color.Transparent);
        DrawIconButton(g, r, icon, iconFilled, fill, fg, outline, -1f, hoverAmt, pressAmt, enabled, iconSize);
    }

    public static void DrawIconButton(
        Graphics g, RectangleF r, IK icon, bool iconFilled,
        Color container, Color content, Color outline, float cornerRadius,
        float hoverAmt, float pressAmt, bool enabled, float iconSize)
    {
        if (g == null || r.Width <= 1f || r.Height <= 1f) return;
        float rad = cornerRadius >= 0f ? Math.Min(r.Height * 0.5f, cornerRadius) : (r.Height * 0.5f);
        float icoSz = iconSize > 0f ? iconSize : Dimensions.DpF(20f);
        Color fg = enabled ? content : Color.FromArgb(97, content);
        Color fill = enabled ? ApplyStateLayer(container, fg, hoverAmt, pressAmt) : container;

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        if (fill.A > 0)
        {
            using (GraphicsPath gp = Gfx.RoundF(r, rad))
            using (SolidBrush sb = new SolidBrush(fill))
                g.FillPath(sb, gp);
        }

        if (outline.A > 0)
        {
            RectangleF strokeR = new RectangleF(r.X + 0.5f, r.Y + 0.5f, Math.Max(1f, r.Width - 1f), Math.Max(1f, r.Height - 1f));
            float strokeRad = Math.Max(0f, rad - 0.5f);
            using (GraphicsPath op = Gfx.RoundF(strokeR, strokeRad))
            using (Pen pen = new Pen(outline, 1f))
                g.DrawPath(pen, op);
        }

        Ico.Draw(g, icon, new RectangleF(r.X + (r.Width - icoSz) * 0.5f, r.Y + (r.Height - icoSz) * 0.5f, icoSz, icoSz), fg, iconFilled);
        g.Restore(st);
    }

    public static void DrawConnectedSegmentBg(
        Graphics g, RectangleF r, float radiusLeft, float radiusRight,
        Color container, Color content, float hoverAmt, float pressAmt)
    {
        if (g == null || r.Width <= 1f || r.Height <= 1f) return;
        Color c = ApplyStateLayer(container, content, hoverAmt, pressAmt);
        if (c.A == 0) return;

        float halfH = r.Height * 0.5f;
        float rL = Math.Max(1f, Math.Min(halfH, radiusLeft));
        float rR = Math.Max(1f, Math.Min(halfH, radiusRight));

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using (GraphicsPath gp = Gfx.AsymRoundF(r, rL, rR))
        using (SolidBrush sb = new SolidBrush(c))
            g.FillPath(sb, gp);
        g.Restore(st);
    }

    public static void DrawDropdownPill(
        Graphics g, RectangleF r, float radiusLeft, float radiusRight,
        string label, Font font, Color container, Color content, float hoverAmt, float pressAmt)
    {
        if (g == null || r.Width <= 1f || r.Height <= 1f) return;
        DrawConnectedSegmentBg(g, r, radiusLeft, radiusRight, container, content, hoverAmt, pressAmt);
        float chevF = Dimensions.DpF(12.5f);
        float cGap = Dimensions.DpF(4.5f);
        float padL = Dimensions.DpF(12f);
        float padR = Dimensions.DpF(9f);
        float innerAvail = Math.Max(16f, r.Width - padL - padR);
        float maxLblW = Math.Max(14f, innerAvail - chevF - cGap);
        string text = label ?? "";
        float lblW = Math.Min(maxLblW, Txt.MeasureExact(text, font));
        float contentW = lblW + cGap + chevF;
        float tx = r.X + padL + (innerAvail - contentW) * 0.5f;
        Txt.Draw(g, text, font, content, new RectangleF(tx, r.Y, lblW + 2f, r.Height), 0);
        Ico.Draw(g, IK.Down, new RectangleF(tx + lblW + cGap, r.Y + (r.Height - chevF) * 0.5f + Dimensions.DpF(0.6f), chevF, chevF), content, false);
    }

    public static void DrawConnectedSegment(
        Graphics g, RectangleF r, float radiusLeft, float radiusRight,
        Color container, Color content, float hoverAmt, float pressAmt, bool enabled,
        IK? icon, bool iconFilled, float iconSize, string label, Font font)
    {
        if (g == null || r.Width <= 1f || r.Height <= 1f) return;
        Color fg = enabled ? content : Color.FromArgb(97, content);
        DrawConnectedSegmentBg(g, r, radiusLeft, radiusRight, container, fg, enabled ? hoverAmt : 0f, enabled ? pressAmt : 0f);
        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        DrawCenteredContent(g, r, icon, iconFilled, iconSize > 0f ? iconSize : Dimensions.DpF(18f), label, font, fg);
        g.Restore(st);
    }

    public static void DrawConnectedSegment(
        Graphics g, RectangleF r, M3SegmentPosition pos, float outerRadius, float innerRadius,
        Color container, Color content, float hoverAmt, float pressAmt, bool enabled,
        IK? icon, bool iconFilled, float iconSize, string label, Font font)
    {
        float rL = (pos == M3SegmentPosition.Single || pos == M3SegmentPosition.Leading) ? outerRadius : innerRadius;
        float rR = (pos == M3SegmentPosition.Single || pos == M3SegmentPosition.Trailing) ? outerRadius : innerRadius;
        DrawConnectedSegment(g, r, rL, rR, container, content, hoverAmt, pressAmt, enabled, icon, iconFilled, iconSize, label, font);
    }

#if METROLIST_DEV
    public static void DrawSplitButton(
        Graphics g, RectangleF leadingRect, RectangleF trailingRect,
        string label, Font font, IK? leadingIcon, bool leadingIconFilled,
        IK trailingIcon, float trailingRotateDeg, M3ButtonStyle style,
        float leadHover, float leadPress, float trailHover, float trailPress, bool enabled)
    {
        M3ButtonColors c = M3ButtonColors.Resolve(style);
        Color fill = enabled ? c.Container : c.DisabledContainer;
        Color fg = enabled ? c.Content : c.DisabledContent;
        DrawSplitButton(g, leadingRect, trailingRect, label, font, leadingIcon, leadingIconFilled,
            trailingIcon, trailingRotateDeg, fill, fg, leadHover, leadPress, trailHover, trailPress, enabled);
    }
#endif

    public static void DrawSplitButton(
        Graphics g, RectangleF leadingRect, RectangleF trailingRect,
        string label, Font font, IK? leadingIcon, bool leadingIconFilled,
        IK trailingIcon, float trailingRotateDeg, Color container, Color content,
        float leadHover, float leadPress, float trailHover, float trailPress, bool enabled)
    {
        if (g == null) return;
        float h = Math.Max(leadingRect.Height, trailingRect.Height);
        if (h <= 1f) return;
        float outerR = h * 0.5f;
        float innerR = ConnectedInnerRadiusPx(h);
        float icoSz = Math.Max(Dimensions.DpF(14f), Math.Min(Dimensions.DpF(20f), h * 0.5f));
        Color fg = enabled ? content : Color.FromArgb(97, content);

        if (!leadingRect.IsEmpty && leadingRect.Width > 1f)
        {
            DrawConnectedSegment(g, leadingRect, M3SegmentPosition.Leading, outerR, innerR,
                container, fg, leadHover, leadPress, enabled, leadingIcon, leadingIconFilled, icoSz, label, font);
        }

        if (!trailingRect.IsEmpty && trailingRect.Width > 1f)
        {
            DrawConnectedSegmentBg(g, trailingRect, innerR, outerR, container, fg, enabled ? trailHover : 0f, enabled ? trailPress : 0f);
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = trailingRect.X + trailingRect.Width * 0.5f;
            float cy = trailingRect.Y + trailingRect.Height * 0.5f;
            if (Math.Abs(trailingRotateDeg) > 0.1f)
            {
                g.TranslateTransform(cx, cy);
                g.RotateTransform(trailingRotateDeg);
                Ico.Draw(g, trailingIcon, new RectangleF(-icoSz * 0.5f, -icoSz * 0.5f, icoSz, icoSz), fg, false);
            }
            else
            {
                Ico.Draw(g, trailingIcon, new RectangleF(cx - icoSz * 0.5f, cy - icoSz * 0.5f, icoSz, icoSz), fg, false);
            }
            g.Restore(st);
        }
    }

    public static void DrawFab(
        Graphics g, RectangleF r, M3FabSize size, IK icon, string label,
        Color container, Color content, float hoverAmt, float pressAmt, bool elevated)
    {
        if (g == null || r.Width <= 1f || r.Height <= 1f) return;
        float rad = Math.Min(r.Height * 0.5f, FabCornerRadiusPx(size));
        Color fill = ApplyStateLayer(container, content, hoverAmt, pressAmt);

        GraphicsState st = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        if (elevated)
        {
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(Theme.LightMode ? 30 : 54, 0, 0, 0)))
                Gfx.FillRoundF(g, new RectangleF(r.X, r.Y + Dimensions.DpF(2f), r.Width, r.Height), rad, sh);
        }

        using (GraphicsPath gp = Gfx.RoundF(r, rad))
        using (SolidBrush sb = new SolidBrush(fill))
            g.FillPath(sb, gp);

        if (size == M3FabSize.Extended)
        {
            using (GraphicsPath bp = Gfx.RoundF(r, rad))
            using (Pen bd = new Pen(Color.FromArgb(40, Theme.OutlineVariant), 1f))
                g.DrawPath(bd, bp);
        }

        float icoSz = size == M3FabSize.Regular ? Dimensions.DpF(24f) : Dimensions.DpF(20f);
        if (size == M3FabSize.Extended && !string.IsNullOrEmpty(label))
        {
            Font f = Theme.BodyBold;
            float txtW = Txt.Measure(label, f);
            float gap = Dimensions.DpF(8f);
            float totW = icoSz + gap + txtW;
            float startX = r.X + Math.Max(Dimensions.DpF(12f), (r.Width - totW) * 0.5f);
            Ico.Draw(g, icon, new RectangleF(startX, r.Y + (r.Height - icoSz) * 0.5f, icoSz, icoSz), content);
            Txt.Draw(g, label, f, content,
                new RectangleF(startX + icoSz + gap, r.Y, Math.Max(20f, r.Right - (startX + icoSz + gap) - Dimensions.DpF(8f)), r.Height), 0);
        }
        else
        {
            Ico.Draw(g, icon, new RectangleF(r.X + (r.Width - icoSz) * 0.5f, r.Y + (r.Height - icoSz) * 0.5f, icoSz, icoSz), content);
        }

        g.Restore(st);
    }

    static void DrawCenteredContent(
        Graphics g, RectangleF r, IK? icon, bool iconFilled, float iconSize,
        string label, Font font, Color fg)
    {
        bool hasIcon = icon.HasValue;
        bool hasLabel = !string.IsNullOrEmpty(label) && font != null;
        if (hasIcon && hasLabel)
        {
            float gap = r.Height < Dimensions.DpF(48f) ? Dimensions.DpF(6f) : Dimensions.DpF(10f);
            float txtW = Txt.Measure(label, font);
            float totW = iconSize + gap + txtW;
            float padX = Dimensions.DpF(8f);
            float sx = r.X + Math.Max(padX, (r.Width - totW) * 0.5f);
            float iy = r.Y + (r.Height - iconSize) * 0.5f;
            Ico.Draw(g, icon.Value, new RectangleF(sx, iy, iconSize, iconSize), fg, iconFilled);
            float tx = sx + iconSize + gap;
            float tw = Math.Max(12f, r.Right - tx - Dimensions.DpF(4f));
            Txt.Draw(g, label, font, fg, new RectangleF(tx, r.Y, tw, r.Height), 0);
        }
        else if (hasIcon)
        {
            float ix = r.X + (r.Width - iconSize) * 0.5f;
            float iy = r.Y + (r.Height - iconSize) * 0.5f;
            Ico.Draw(g, icon.Value, new RectangleF(ix, iy, iconSize, iconSize), fg, iconFilled);
        }
        else if (hasLabel)
        {
            Txt.Draw(g, label, font, fg, r, 1);
        }
    }
}
