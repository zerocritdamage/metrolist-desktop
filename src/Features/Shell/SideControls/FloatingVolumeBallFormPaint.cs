using System;
using System.Drawing;
using System.Drawing.Drawing2D;

sealed partial class FloatingVolumeBallForm
{
    static int ClampByte(float v)
    {
        int iv = (int)Math.Round(v);
        if (iv < 0) return 0;
        if (iv > 255) return 255;
        return iv;
    }

    void RenderLayered(bool force)
    {
        if (IsDisposed || _bmp == null || !IsHandleCreated) return;
        float a = Math.Max(0f, Math.Min(1f, fadeAlpha));
        int alphaKey = ClampByte(a * 255f);
        if (alphaKey <= 1) return;

        int vol = host != null ? Math.Max(0, Math.Min(100, host.CurrentVolume)) : 80;
        bool effMuted = (host != null && host.IsMuted) || vol <= 0;

        string sig = _bmp.Width + "|" + _bmp.Height + "|" + alphaKey + "|" +
                     (DockOnLeft ? 1 : 0) + "|" + Math.Round(DockYFrac * 100f) + "|" +
                     (expanded ? 1 : 0) + "|" + Math.Round(expandT * 300f) + "|" + Math.Round(expandVel * 20f) + "|" +
                     Math.Round(ballFocusAmt * 100f) + "|" +
                     Math.Round(hoverAmt * 100f) + "|" + Math.Round(muteHoverAmt * 100f) + "|" +
                     vol + "|" + (effMuted ? 1 : 0) + "|" + dragMode + "|" + hoverPart + "|" +
                     Theme.Accent.ToArgb() + "|" + Theme.OnAccent.ToArgb() + "|" + Theme.SurfaceContainerHigh.ToArgb() + "|" +
                     Theme.SurfaceContainerHighest.ToArgb() + "|" + Theme.OutlineVariant.ToArgb() + "|" + (Theme.LightMode ? 1 : 0);
        if (!force && sig == lastSig) return;
        lastSig = sig;

        RectangleF ballRect, morphPillRect, volPill, volSliderRect, muteBtnRect;
        GetToolRects(out ballRect, out morphPillRect, out volPill, out volSliderRect, out muteBtnRect);

        using (Graphics g = Graphics.FromImage(_bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            // Click-through hit region matching only the visible ball or expanded capsule shape
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
            {
                if (!expanded && expandT < 0.08f)
                    g.FillEllipse(hb, RectangleF.Inflate(ballRect, Dimensions.DpF(2f), Dimensions.DpF(2f)));
                else
                    Gfx.FillRoundF(g, RectangleF.Inflate(morphPillRect, Dimensions.DpF(2f), Dimensions.DpF(2f)), Math.Min(morphPillRect.Width, morphPillRect.Height) * 0.5f, hb);
            }

            float ballAlpha = a * Math.Max(0.25f, Math.Min(1f, ballFocusAmt));
            bool morphActive = IsExpandMorphing();
            if (!morphActive && expandT <= 0.003f)
                DrawAssistiveBall(g, ballRect, ballAlpha, vol, effMuted);
            else if (!morphActive && expandT >= 0.997f)
                DrawLiquidVolumeCapsule(g, volPill, volSliderRect, muteBtnRect, a, vol, effMuted);
            else
                DrawMorphingBallToCapsule(g, ballRect, morphPillRect, volSliderRect, muteBtnRect, a, ballAlpha, vol, effMuted);
        }

        PushLayeredBitmap();
    }

    void DrawAssistiveBall(Graphics g, RectangleF ballRc, float a, int vol, bool effMuted)
    {
        float lift = Math.Max(hoverAmt, dragMode == 2 ? 1f : 0f);
        for (int s = 2; s >= 1; s--)
        {
            RectangleF sr = new RectangleF(
                ballRc.X - s * 0.8f,
                ballRc.Y + s * 0.9f,
                ballRc.Width + s * 1.6f,
                ballRc.Height + s * 1.6f);
            int sa = ClampByte((s == 2 ? 16f : 28f) * a);
            if (sa <= 0) continue;
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(sa, 0, 0, 0)))
                g.FillEllipse(sb, sr);
        }

        Color bodyCol = Theme.LightMode
            ? Util.Lerp(Theme.SurfaceContainerHigh, Color.White, 0.08f * lift)
            : Util.Lerp(Theme.SurfaceContainerHigh, Color.White, 0.04f + 0.06f * lift);
        int bodyA = ClampByte((208f + 38f * lift) * a);
        using (SolidBrush bb = new SolidBrush(Color.FromArgb(bodyA, bodyCol)))
            g.FillEllipse(bb, ballRc);

        DrawAssistiveBallContent(g, ballRc, a, lift, vol, effMuted);

        int rimA = ClampByte(((Theme.LightMode ? 88f : 108f) + 52f * lift) * a);
        if (rimA > 0)
        {
            RectangleF rimRc = new RectangleF(ballRc.X + 0.5f, ballRc.Y + 0.5f, ballRc.Width - 1f, ballRc.Height - 1f);
            using (Pen rp = new Pen(Color.FromArgb(rimA, Theme.OutlineVariant), 1f))
                g.DrawEllipse(rp, rimRc);
        }
    }

    void DrawAssistiveBallContent(Graphics g, RectangleF ballRc, float a, float lift, int vol, bool effMuted)
    {
        float discInset = TrackInset;
        RectangleF discRc = RectangleF.Inflate(ballRc, -discInset, -discInset);
        if (discRc.Width > 4f && discRc.Height > 4f)
        {
            DrawRecessedTrough(
                g,
                discRc,
                ClampByte((Theme.LightMode ? 155f : 175f) * a),
                ClampByte((Theme.LightMode ? 24f : 44f) * a));
        }

        float ringInset = Dimensions.DpF(5f);
        RectangleF ringRc = RectangleF.Inflate(ballRc, -ringInset, -ringInset);
        float strokeW = Dimensions.DpF(2.0f);
        if (ringRc.Width > 2f && ringRc.Height > 2f)
        {
            int trkA = ClampByte((48f + 22f * lift) * a);
            if (trkA > 0)
            {
                using (Pen tp = new Pen(Color.FromArgb(trkA, Theme.Text), strokeW))
                    g.DrawEllipse(tp, ringRc);
            }

            if (!effMuted && vol > 0)
            {
                float sweep = (float)(360.0 * Math.Max(0, Math.Min(100, vol)) / 100.0);
                int arcA = ClampByte((215f + 40f * lift) * a);
                if (arcA > 0 && sweep > 0.5f)
                {
                    using (Pen ap = new Pen(Color.FromArgb(arcA, Theme.Accent), strokeW))
                    {
                        ap.StartCap = LineCap.Round;
                        ap.EndCap = LineCap.Round;
                        g.DrawArc(ap, ringRc, -90f, sweep);
                    }
                }
            }
        }

        float icoSz = Dimensions.DpF(12.5f);
        RectangleF icoRc = new RectangleF(
            ballRc.X + (ballRc.Width - icoSz) * 0.5f,
            ballRc.Y + (ballRc.Height - icoSz) * 0.5f,
            icoSz,
            icoSz);
        Color icoCol = effMuted ? Theme.Muted : (lift > 0.25f ? Theme.Accent : Theme.Text);
        int icoA = ClampByte((215f + 40f * lift) * a);
        Ico.Draw(g, effMuted ? IK.Mute : IK.Volume, icoRc, Color.FromArgb(icoA, icoCol));
    }

    static GraphicsPath BuildCapsuleBottomFillPath(RectangleF r, float fillTopY)
    {
        float rad = Math.Min(r.Width, r.Height) * 0.5f;
        float dia = rad * 2f;
        if (dia <= 1f || r.Bottom - fillTopY <= 0.5f) return null;
        if (fillTopY <= r.Top + 0.5f) return Gfx.RoundF(r, rad);

        float topCy = r.Top + rad;
        float botCy = r.Bottom - rad;
        RectangleF topBox = new RectangleF(r.Left, r.Top, dia, dia);
        RectangleF botBox = new RectangleF(r.Left, r.Bottom - dia, dia, dia);
        GraphicsPath p = new GraphicsPath();

        if (fillTopY >= botCy)
        {
            double ratio = Math.Max(0.0, Math.Min(0.999, (fillTopY - botCy) / rad));
            float deg = (float)(Math.Asin(ratio) * 180.0 / Math.PI);
            float sweep = 180f - 2f * deg;
            if (sweep <= 0.1f)
            {
                p.Dispose();
                return null;
            }
            p.AddArc(botBox, deg, sweep);
            p.CloseFigure();
            return p;
        }

        if (fillTopY >= topCy)
        {
            p.AddLine(r.Right, fillTopY, r.Right, botCy);
            p.AddArc(botBox, 0f, 180f);
            p.AddLine(r.Left, botCy, r.Left, fillTopY);
            p.CloseFigure();
            return p;
        }

        double topRatio = Math.Max(0.0, Math.Min(0.999, (topCy - fillTopY) / rad));
        float topDeg = (float)(Math.Asin(topRatio) * 180.0 / Math.PI);
        if (topDeg > 0.05f)
            p.AddArc(topBox, 360f - topDeg, topDeg);
        if (botCy - topCy > 0.1f)
            p.AddLine(r.Right, topCy, r.Right, botCy);
        p.AddArc(botBox, 0f, 180f);
        if (botCy - topCy > 0.1f)
            p.AddLine(r.Left, botCy, r.Left, topCy);
        if (topDeg > 0.05f)
            p.AddArc(topBox, 180f, topDeg);
        p.CloseFigure();
        return p;
    }

    static void DrawRecessedTrough(Graphics g, RectangleF innerRc, int trkA, int grooveA)
    {
        float innerRad = Math.Max(1f, Math.Min(innerRc.Width, innerRc.Height) * 0.5f);
        Color troughCol = Theme.LightMode
            ? Util.Lerp(Theme.SurfaceContainerHighest, Color.Black, 0.06f)
            : Util.Lerp(Theme.Bg, Color.Black, 0.32f);
        if (trkA > 0)
        {
            using (SolidBrush trkB = new SolidBrush(Color.FromArgb(trkA, troughCol)))
                Gfx.FillRoundF(g, innerRc, innerRad, trkB);
        }

        if (grooveA > 0 && innerRc.Width > 3f && innerRc.Height > 3f)
        {
            RectangleF grooveRc = new RectangleF(innerRc.X + 0.5f, innerRc.Y + 0.5f, innerRc.Width - 1f, innerRc.Height - 1f);
            float grooveRad = Math.Max(1f, Math.Min(grooveRc.Width, grooveRc.Height) * 0.5f);
            using (GraphicsPath gp = Gfx.RoundF(grooveRc, grooveRad))
            using (Pen gPen = new Pen(Color.FromArgb(grooveA, Color.Black), 1f))
                g.DrawPath(gPen, gp);
        }
    }

    void DrawRecessedLiquidTrack(Graphics g, RectangleF innerRc, float a, int vol, bool effMuted, bool showHandle, bool activeDrag)
    {
        DrawRecessedTrough(
            g,
            innerRc,
            ClampByte((Theme.LightMode ? 175f : 195f) * a),
            ClampByte((Theme.LightMode ? 28f : 52f) * a));

        double vFrac = effMuted ? 0.0 : (vol / 100.0);
        float fillH = (float)(innerRc.Height * vFrac);
        float fillTopY = innerRc.Bottom - fillH;

        if (fillH > 0.5f)
        {
            using (GraphicsPath fillP = BuildCapsuleBottomFillPath(innerRc, fillTopY))
            {
                if (fillP != null)
                {
                    Color fillCol = activeDrag
                        ? Util.Lerp(Theme.Accent, Color.White, 0.08f)
                        : Theme.Accent;
                    int fillA = ClampByte((240f + 15f * hoverAmt) * a);
                    using (SolidBrush fb = new SolidBrush(Color.FromArgb(fillA, fillCol)))
                        g.FillPath(fb, fillP);
                }
            }

            if (showHandle && !effMuted && fillH > Dimensions.DpF(36f) && (fillTopY - innerRc.Top) > Dimensions.DpF(6f))
            {
                float gw = innerRc.Width * 0.40f;
                float gh = Dimensions.DpF(2.2f);
                RectangleF gripRc = new RectangleF(innerRc.X + (innerRc.Width - gw) * 0.5f, fillTopY + Dimensions.DpF(4.5f), gw, gh);
                int gA = ClampByte(135f * a);
                if (gA > 0)
                {
                    using (SolidBrush gb = new SolidBrush(Color.FromArgb(gA, Theme.OnAccent)))
                        Gfx.FillRoundF(g, gripRc, gh * 0.5f, gb);
                }
            }
        }
    }

    void DrawMorphingBallToCapsule(Graphics g, RectangleF ballRc, RectangleF morphRc, RectangleF volSliderRc,
        RectangleF muteRect, float a, float ballAlpha, int vol, bool effMuted)
    {
        float t = Math.Max(0f, Math.Min(1f, expandT));
        float bodyVisA = ballAlpha + (a - ballAlpha) * Util.SmoothStep(0f, 0.35f, t);
        float lift = Math.Max(hoverAmt, Util.SmoothStep(0f, 0.4f, t));
        int baseAlpha = (int)Math.Round(208f + 34f * t);
        DrawPillShadowAndBody(g, morphRc, bodyVisA, lift, baseAlpha);

        float cx = morphRc.X + morphRc.Width * 0.5f;
        float cy = morphRc.Y + morphRc.Height * 0.5f;
        RectangleF innerMorph = RectangleF.Inflate(morphRc, -TrackInset, -TrackInset);
        float troughBlend = Util.SmoothStep(0f, 0.5f, t);
        float wellA = ((Theme.LightMode ? 155f : 175f) * ballAlpha) * (1f - troughBlend) +
                      ((Theme.LightMode ? 175f : 195f) * a) * troughBlend;
        float grooveA = ((Theme.LightMode ? 24f : 44f) * ballAlpha) * (1f - troughBlend) +
                        ((Theme.LightMode ? 28f : 52f) * a) * troughBlend;
        if (innerMorph.Width > 4f && innerMorph.Height > 4f)
            DrawRecessedTrough(g, innerMorph, ClampByte(wellA), ClampByte(grooveA));

        float liquidFade = Util.SmoothStep(0.22f, 0.80f, t);
        float levelScale = Util.SmoothStep(0.16f, 0.86f, t);
        double effFrac = (!effMuted && vol > 0) ? (vol / 100.0) * levelScale : 0.0;
        float fillH = (float)(innerMorph.Height * effFrac);
        float fillTopY = innerMorph.Bottom - fillH;

        if (liquidFade > 0.02f && innerMorph.Width > 4f && innerMorph.Height > 4f && fillH > 0.5f)
        {
            using (GraphicsPath fillP = BuildCapsuleBottomFillPath(innerMorph, fillTopY))
            {
                if (fillP != null)
                {
                    int fillA = ClampByte((240f + 15f * hoverAmt) * a * liquidFade);
                    if (fillA > 0)
                    {
                        using (SolidBrush fb = new SolidBrush(Color.FromArgb(fillA, Theme.Accent)))
                            g.FillPath(fb, fillP);
                    }
                }
            }

            float gripFade = Util.SmoothStep(0.70f, 0.96f, t);
            if (gripFade > 0.02f && fillH > Dimensions.DpF(36f) && (fillTopY - innerMorph.Top) > Dimensions.DpF(6f))
            {
                float gw = innerMorph.Width * 0.40f;
                float gh = Dimensions.DpF(2.2f);
                RectangleF gripRc = new RectangleF(innerMorph.X + (innerMorph.Width - gw) * 0.5f, fillTopY + Dimensions.DpF(4.5f), gw, gh);
                int gA = ClampByte(135f * a * gripFade);
                if (gA > 0)
                {
                    using (SolidBrush gb = new SolidBrush(Color.FromArgb(gA, Theme.OnAccent)))
                        Gfx.FillRoundF(g, gripRc, gh * 0.5f, gb);
                }
            }
        }

        float ringFade = 1f - Util.SmoothStep(0.05f, 0.44f, t);
        if (ringFade > 0.02f)
        {
            float ringDia = Math.Max(2f, Math.Min(innerMorph.Width, innerMorph.Height));
            RectangleF ringRc = new RectangleF(cx - ringDia * 0.5f, cy - ringDia * 0.5f, ringDia, ringDia);
            float strokeW = Dimensions.DpF(2.0f);
            int trkRingA = ClampByte((48f + 22f * lift) * bodyVisA * ringFade);
            if (trkRingA > 0)
            {
                using (Pen tp = new Pen(Color.FromArgb(trkRingA, Theme.Text), strokeW))
                    g.DrawEllipse(tp, ringRc);
            }
            if (!effMuted && vol > 0)
            {
                float fullSweep = (float)(360.0 * Math.Max(0, Math.Min(100, vol)) / 100.0);
                float sweep = fullSweep * (0.25f + 0.75f * Anim.Out(ringFade));
                int arcA = ClampByte((215f + 40f * lift) * bodyVisA * ringFade);
                if (arcA > 0 && sweep > 0.5f)
                {
                    using (Pen ap = new Pen(Color.FromArgb(arcA, Theme.Accent), strokeW))
                    {
                        ap.StartCap = LineCap.Round;
                        ap.EndCap = LineCap.Round;
                        g.DrawArc(ap, ringRc, -90f, sweep);
                    }
                }
            }
        }

        float icoSz = Dimensions.DpF(12.5f);
        float muteSz = Math.Min(Math.Max(4f, innerMorph.Width - Dimensions.DpF(2f)), Dimensions.DpF(22f));
        float muteCy = innerMorph.Bottom - muteSz * 0.5f - Dimensions.DpF(2f);
        float iconY = cy + (muteCy - cy) * Util.SmoothStep(0.06f, 0.88f, t);
        RectangleF icoRc = new RectangleF(cx - icoSz * 0.5f, iconY - icoSz * 0.5f, icoSz, icoSz);
        bool iconCovered = liquidFade > 0.25f && !effMuted && fillH > 1f && fillTopY < (icoRc.Y + icoRc.Height * 0.55f);
        Color ballIcoCol = effMuted ? Theme.Muted : (lift > 0.25f ? Theme.Accent : Theme.Text);
        Color capIcoCol = iconCovered ? Theme.OnAccent : (effMuted ? Theme.Muted : Theme.Text);
        Color icoCol = Util.Lerp(ballIcoCol, capIcoCol, liquidFade);
        int icoA = ClampByte(((215f + 40f * lift) * bodyVisA) * (1f - liquidFade) + ((iconCovered ? 245f : 210f) * a) * liquidFade);
        Ico.Draw(g, effMuted ? IK.Mute : IK.Volume, icoRc, Color.FromArgb(icoA, icoCol));

        DrawPillRim(g, morphRc, bodyVisA, lift);
    }

    static void DrawPillShadowAndBody(Graphics g, RectangleF r, float a, float hoverAmt, int baseAlpha)
    {
        for (int si = 2; si >= 1; si--)
        {
            RectangleF sr = new RectangleF(r.X - si * 0.8f, r.Y + si * 1.1f, r.Width + si * 1.6f, r.Height + si * 1.6f);
            int sa = ClampByte((si == 2 ? 18f : 32f) * a);
            if (sa <= 0) continue;
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(sa, 0, 0, 0)))
                Gfx.FillRoundF(g, sr, Math.Max(1f, Math.Min(sr.Width, sr.Height) * 0.5f), sb);
        }

        Color bodyCol = Theme.LightMode
            ? Util.Lerp(Theme.SurfaceContainerHigh, Color.White, 0.08f * hoverAmt)
            : Util.Lerp(Theme.SurfaceContainerHigh, Color.White, 0.03f + 0.05f * hoverAmt);
        int bodyA = ClampByte((baseAlpha + 20f * hoverAmt) * a);
        using (SolidBrush bb = new SolidBrush(Color.FromArgb(bodyA, bodyCol)))
            Gfx.FillRoundF(g, r, Math.Max(1f, Math.Min(r.Width, r.Height) * 0.5f), bb);
    }

    static void DrawPillRim(Graphics g, RectangleF r, float a, float hoverAmt)
    {
        int rimA = ClampByte(((Theme.LightMode ? 76f : 96f) + 32f * hoverAmt) * a);
        if (rimA <= 0) return;
        RectangleF borderRect = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
        float borderRad = Math.Max(1f, Math.Min(borderRect.Width, borderRect.Height) * 0.5f);
        using (GraphicsPath bp = Gfx.RoundF(borderRect, borderRad))
        using (Pen rp = new Pen(Color.FromArgb(rimA, Theme.OutlineVariant), 1f))
            g.DrawPath(rp, bp);
    }

    void DrawLiquidVolumeCapsule(Graphics g, RectangleF pill, RectangleF innerRc, RectangleF muteRect, float a, int vol, bool effMuted)
    {
        DrawPillShadowAndBody(g, pill, a, hoverAmt, 242);
        DrawRecessedLiquidTrack(g, innerRc, a, vol, effMuted, true, dragMode == 3);

        double vFrac = effMuted ? 0.0 : (vol / 100.0);
        float fillH = (float)(innerRc.Height * vFrac);
        float fillTopY = innerRc.Bottom - fillH;
        bool iconCovered = !effMuted && fillH > 1f && fillTopY < (muteRect.Y + muteRect.Height * 0.55f);
        if (muteHoverAmt > 0.02f)
        {
            Color hBase = iconCovered ? Theme.OnAccent : Theme.Text;
            int hBgA = ClampByte(36f * muteHoverAmt * a);
            using (SolidBrush mhb = new SolidBrush(Color.FromArgb(hBgA, hBase)))
                g.FillEllipse(mhb, muteRect);
        }

        float icoSz = Dimensions.DpF(12.5f);
        RectangleF icoRc = new RectangleF(
            muteRect.X + (muteRect.Width - icoSz) * 0.5f,
            muteRect.Y + (muteRect.Height - icoSz) * 0.5f,
            icoSz,
            icoSz);
        Color icoCol = iconCovered
            ? Theme.OnAccent
            : (effMuted ? Theme.Muted : (hoverPart == 3 ? Theme.Accent : Theme.Text));
        int icoA = ClampByte((iconCovered ? 245f : (effMuted ? 215f : (200f + 55f * muteHoverAmt))) * a);
        Ico.Draw(g, effMuted ? IK.Mute : IK.Volume, icoRc, Color.FromArgb(icoA, icoCol));

        DrawPillRim(g, pill, a, hoverAmt);
    }

    void PushLayeredBitmap()
    {
        if (IsDisposed || _bmp == null || !IsHandleCreated) return;
        Gfx.PushLayeredBitmap(Handle, _bmp, Left, Top, 255);
    }
}
