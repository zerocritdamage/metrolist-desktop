using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

sealed partial class DynamicIslandForm
{
    void ComputeGeometry()
    {
        float et = Math.Max(0f, Math.Min(1.05f, _expandT));
        float lt = Math.Max(0f, Math.Min(1.05f, _lyricsAnimT));
        float dtDrop = Util.Clamp01(_dropletT);
        float dropSpanW = 112f;
        float dropH = (_hoverPart == "droplet" ? 26f : 24f) * dtDrop;
        float cx = CanvasW / 2f;
        _rcDroplet = new RectangleF(cx - dropSpanW * 0.5f, 0f, dropSpanW, dropH);

        float st = Util.Clamp01(_showT * _awakeT);
        float scale = 0.80f + 0.20f * st;

        float baseCompactW = FloatingMiniMode ? MiniCompactW : CompactW;
        float baseCompactH = FloatingMiniMode ? MiniCompactH : CompactH;
        float targetExpandedW = ExpandedPlayerW + LyricsPanelW * lt;
        float targetExpandedH = ExpandedH + LyricsExtraH * lt;
        float w = Util.Lerp(baseCompactW, targetExpandedW, et) * scale;
        float h = Util.Lerp(baseCompactH, targetExpandedH, et) * scale;
        float topY = PadY - (1f - st) * 14f;
        _rcPill = new RectangleF(cx - w / 2f, topY, w, h);

        // Direct compact controls for Draggable Floating MiniPlayer mode
        float cBtnSz = 30f;
        float cCy = _rcPill.Y + (_rcPill.Height - cBtnSz) * 0.5f;
        _rcCompactNext = new RectangleF(_rcPill.Right - 10f - cBtnSz, cCy, cBtnSz, cBtnSz);
        _rcCompactPlay = new RectangleF(_rcCompactNext.X - 6f - cBtnSz, cCy, cBtnSz, cBtnSz);

        float x0 = _rcPill.X;
        float y0 = _rcPill.Y;
        float padX = 16f;
        float playerW = Math.Min(_rcPill.Width, ExpandedPlayerW * scale);
        float playerRight = x0 + playerW;

        float artSz = Util.Lerp(64f, 82f, lt);
        float artTop = y0 + 16f;
        _rcArt = new RectangleF(x0 + padX, artTop, artSz, artSz);
        float colX = _rcArt.Right + 12f;
        float colW = Math.Max(40f, (playerRight - padX) - colX);
        _rcTitleArea = new RectangleF(colX, artTop + 1f, colW, Util.Lerp(36f, 44f, lt));
        float seekY = y0 + Util.Lerp(60f, 78f, lt);
        _rcSeek = new RectangleF(colX, seekY, colW, 20f);

        // 8 uniform action buttons with pill-shaped primary Play/Pause
        float btnSz = Util.Lerp(29f, 33f, lt);
        float playExtraW = 8f;
        float btnY = y0 + Util.Lerp(90f, 114f, lt);
        float rowLeft = x0 + padX;
        float rowW = Math.Max(200f, playerW - padX * 2f);
        float totalBtnW = btnSz * 8f + playExtraW;
        float gap = (rowW - totalBtnW) / 7f;
        float bx = rowLeft;
        _rcLike = new RectangleF(bx, btnY, btnSz, btnSz); bx += btnSz + gap;
        _rcPrev = new RectangleF(bx, btnY, btnSz, btnSz); bx += btnSz + gap;
        _rcPlay = new RectangleF(bx, btnY, btnSz + playExtraW, btnSz); bx += btnSz + playExtraW + gap;
        _rcNext = new RectangleF(bx, btnY, btnSz, btnSz); bx += btnSz + gap;
        _rcRepeat = new RectangleF(bx, btnY, btnSz, btnSz); bx += btnSz + gap;
        _rcLyricsBtn = new RectangleF(bx, btnY, btnSz, btnSz); bx += btnSz + gap;
        _rcLockBtn = new RectangleF(bx, btnY, btnSz, btnSz); bx += btnSz + gap;
        _rcVolBtn = new RectangleF(bx, btnY, btnSz, btnSz);

        // Hover-to-open M3 liquid-fill Volume capsule anchored beneath Volume button
        float vt = Math.Max(0f, Math.Min(1.05f, _volPopT));
        float vpScale = 0.72f + 0.28f * vt;
        float vpW = 34f * vpScale;
        float vpH = Util.Lerp(24f, 112f, vt);
        float vpCx = _rcVolBtn.X + _rcVolBtn.Width / 2f;
        float vpTop = _rcPill.Bottom + 6f * vt;
        _rcVolPopup = new RectangleF(vpCx - vpW / 2f, vpTop, vpW, vpH);
        _rcVolSlider = new RectangleF(_rcVolPopup.X, _rcVolPopup.Y + 4f, _rcVolPopup.Width, Math.Max(14f, _rcVolPopup.Height - 8f));

        // Right-side Metrolist Lyrics view panel
        float panelLeft = playerRight + 12f;
        float rightPanelW = Math.Max(0f, _rcPill.Right - panelLeft - padX);
        _rcLyricsPanel = new RectangleF(panelLeft, y0 + 12f, rightPanelW, Math.Max(10f, _rcPill.Height - 24f));
    }

    void RenderFrame()
    {
        if (!Visible || IsDisposed) return;
        ComputeGeometry();

        float effShow = Util.Clamp01(_showT * _awakeT);
        float dropShow = FloatingMiniMode ? 0f : Util.Clamp01(_showT * _dropletT);

        if (effShow <= 0.005f && dropShow <= 0.005f)
        {
            if (!_lastFrameBlank)
            {
                EnsureBackBmp();
                if (_backBmp != null)
                {
                    using (Graphics bgClr = Graphics.FromImage(_backBmp))
                        bgClr.Clear(Color.Transparent);
                    PushLayeredBitmap();
                }
                _lastFrameBlank = true;
            }
            ReleaseTransientBitmaps();
            return;
        }

        _lastFrameBlank = false;
        EnsureBackBmp();
        if (_backBmp == null) return;

        using (Graphics g = Graphics.FromImage(_backBmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float sc = IslandScale;
            if (Math.Abs(sc - 1f) > 0.01f) g.ScaleTransform(sc, sc);

            if (dropShow > 0.01f)
                DrawDroplet(g, dropShow);

            float et = Util.Clamp01(_expandT);
            int globalAlpha = (int)Math.Round(effShow * 255f);
            if (globalAlpha > 2)
            {
                float rad = FloatingMiniMode
                    ? Util.Lerp(20f, 26f, et)
                    : Util.Lerp(_rcPill.Height / 2f, 26f, et);

                Color surfCol = GetIslandBgColor();
                using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(globalAlpha * 0.97f), surfCol)))
                    Gfx.FillRoundF(g, _rcPill, rad, bg);

                GraphicsState stClip = g.Save();
                using (GraphicsPath pillClip = Gfx.RoundF(_rcPill, rad))
                {
                    g.SetClip(pillClip);

                    float compactAlpha = Util.Clamp01(1f - _expandT * 2.2f) * effShow;
                    if (compactAlpha > 0.02f)
                        DrawCompactContent(g, compactAlpha);

                    float expandedAlpha = Util.Clamp01((_expandT - 0.30f) / 0.65f) * effShow;
                    if (expandedAlpha > 0.02f)
                        DrawExpandedContent(g, expandedAlpha);
                }
                g.Restore(stClip);

                int rimAlpha = (int)(globalAlpha * ((_hovered && !MouseLocked) ? 0.50f : 0.34f));
                Color rimCol = Util.Lerp(Theme.OutlineVariant, Theme.Accent, (_hovered && !MouseLocked) ? 0.35 : 0.12);
                using (Pen rim = new Pen(Color.FromArgb(rimAlpha, rimCol), 1f))
                    Gfx.DrawRoundOutline(g, Rectangle.Round(_rcPill), rad, rim);

                float volAlpha = Util.Clamp01(_volPopT) * Util.Clamp01((_expandT - 0.35f) / 0.65f) * effShow;
                if (volAlpha > 0.02f && _rcVolPopup.Height > 22f)
                    DrawVerticalVolumePopup(g, volAlpha);
            }
        }

        PushLayeredBitmap();
    }

    static GraphicsPath BuildDewdropPath(float cx, float spanW, float h)
    {
        GraphicsPath p = new GraphicsPath();
        float hs = spanW * 0.5f;
        PointF p0 = new PointF(cx - hs, 0f);
        PointF c1 = new PointF(cx - hs * 0.61f, 0f);
        PointF c2 = new PointF(cx - hs * 0.50f, h * 0.30f);
        PointF p1 = new PointF(cx - hs * 0.37f, h * 0.62f);
        PointF c3 = new PointF(cx - hs * 0.217f, h);
        PointF c4 = new PointF(cx - hs * 0.11f, h);
        PointF p2 = new PointF(cx, h);
        PointF c5 = new PointF(cx + hs * 0.11f, h);
        PointF c6 = new PointF(cx + hs * 0.217f, h);
        PointF p3 = new PointF(cx + hs * 0.37f, h * 0.62f);
        PointF c7 = new PointF(cx + hs * 0.50f, h * 0.30f);
        PointF c8 = new PointF(cx + hs * 0.61f, 0f);
        PointF p4 = new PointF(cx + hs, 0f);

        p.AddBezier(p0, c1, c2, p1);
        p.AddBezier(p1, c3, c4, p2);
        p.AddBezier(p2, c5, c6, p3);
        p.AddBezier(p3, c7, c8, p4);
        p.AddLine(p4, p0);
        p.CloseFigure();
        return p;
    }

    void DrawDroplet(Graphics g, float alpha)
    {
        if (alpha <= 0.01f || _rcDroplet.Height <= 1.5f) return;
        int a = (int)Math.Round(Util.Clamp01(alpha) * 255f);
        float cx = _rcDroplet.X + _rcDroplet.Width * 0.5f;
        float spanW = _rcDroplet.Width;
        float h = _rcDroplet.Height;

        Color surfCol = GetIslandBgColor();
        using (GraphicsPath fillPath = BuildDewdropPath(cx, spanW, h))
        using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(a * 0.97f), surfCol)))
            g.FillPath(bg, fillPath);
    }

    void DrawCompactVolFlash(Graphics g, float alpha)
    {
        int a = (int)Math.Round(Util.Clamp01(alpha) * 245f);
        string lbl = (Muted || VolumePct <= 0) ? "Muted" : ("Vol " + VolumePct + "%");
        float w = 54f;
        float h = 20f;
        RectangleF chip = new RectangleF(_rcPill.Right - 8f - w, _rcPill.Y + (_rcPill.Height - h) * 0.5f, w, h);
        using (SolidBrush cb = new SolidBrush(Color.FromArgb(a, Theme.PrimaryContainer)))
            Gfx.FillRoundF(g, chip, h * 0.5f, cb);
        Txt.Draw(g, lbl, FCompactSub, Color.FromArgb(a, Theme.OnPrimaryContainer), chip, 1);
    }

    void DrawCompactContent(Graphics g, float alpha)
    {
        int a = (int)(alpha * 255f);
        bool showVolFlash = DateTime.UtcNow < _compactVolFlashUntil;

        if (FloatingMiniMode)
        {
            float artSz = Math.Max(26f, _rcPill.Height - 16f);
            float artPad = (_rcPill.Height - artSz) * 0.5f;
            RectangleF artRf = new RectangleF(_rcPill.X + artPad, _rcPill.Y + artPad, artSz, artSz);
            Rectangle artRi = Rectangle.Round(artRf);
            if (AlbumArt != null)
                Gfx.DrawRoundImageAlpha(g, AlbumArt, artRi, 10, alpha);
            else
            {
                using (SolidBrush ab = new SolidBrush(Color.FromArgb(a, Theme.Container)))
                    Gfx.FillRoundF(g, artRf, 10f, ab);
                Ico.Draw(g, IK.Note, RectangleF.Inflate(artRf, -8f, -8f), Color.FromArgb(a, Theme.OnContainer));
            }

            float tx = artRf.Right + 10f;
            float rightLim = showVolFlash ? (_rcPill.Right - 68f) : (_rcCompactPlay.X - 6f);
            float tw = Math.Max(30f, rightLim - tx);
            string title = string.IsNullOrEmpty(TrackTitle) ? "Metrolist" : TrackTitle;
            string artist = string.IsNullOrEmpty(TrackArtist) ? "Nothing playing" : TrackArtist;
            Txt.Draw(g, title, FCompactTitle, Color.FromArgb(a, Theme.Text), new RectangleF(tx, _rcPill.Y + 9f, tw, 18f), 0);
            Txt.Draw(g, artist, FCompactSub, Color.FromArgb((int)(a * 0.85f), Theme.Muted), new RectangleF(tx, _rcPill.Y + 26f, tw, 16f), 0);

            if (showVolFlash)
            {
                DrawCompactVolFlash(g, alpha);
            }
            else
            {
                DrawUniformBtn(g, _rcCompactPlay, IsPlaying ? IK.Pause : IK.Play,
                    Color.FromArgb(a, Theme.OnAccent), _hoverPart == "compact_play", true, false, a, false, Theme.Accent);
                DrawUniformBtn(g, _rcCompactNext, IK.Next,
                    Color.FromArgb(a, Theme.Text), _hoverPart == "compact_next", false, false, a, false, Theme.Container);
            }
            return;
        }

        float cArtSz = Math.Max(14f, _rcPill.Height - 10f);
        float cArtPad = (_rcPill.Height - cArtSz) * 0.5f;
        RectangleF rcMiniArtF = new RectangleF(_rcPill.X + cArtPad, _rcPill.Y + cArtPad, cArtSz, cArtSz);
        Rectangle rcMiniArt = Rectangle.Round(rcMiniArtF);
        if (Theme.UiEnhancements)
        {
            using (GraphicsPath poly = Gfx.BuildScallopedPolygon(rcMiniArtF, 9, 0.075f, IsPlaying ? _cookieAngle : 0f))
            {
                if (AlbumArt != null)
                    Gfx.DrawPolygonImage(g, AlbumArt, poly, rcMiniArtF, alpha);
                else
                {
                    using (SolidBrush ab = new SolidBrush(Color.FromArgb(a, Theme.Container)))
                        g.FillPath(ab, poly);
                    RectangleF rcNote = new RectangleF(rcMiniArtF.X + 5f, rcMiniArtF.Y + 5f, rcMiniArtF.Width - 10f, rcMiniArtF.Height - 10f);
                    Ico.Draw(g, IK.Note, rcNote, Color.FromArgb(a, Theme.OnContainer));
                }
            }
        }
        else if (AlbumArt != null)
        {
            Gfx.DrawRoundImageAlpha(g, AlbumArt, rcMiniArt, rcMiniArt.Width, alpha);
        }
        else
        {
            using (SolidBrush ab = new SolidBrush(Color.FromArgb(a, Theme.Container)))
                g.FillEllipse(ab, rcMiniArt);
            RectangleF rcNote = new RectangleF(rcMiniArt.X + 5f, rcMiniArt.Y + 5f, rcMiniArt.Width - 10f, rcMiniArtF.Height - 10f);
            Ico.Draw(g, IK.Note, rcNote, Color.FromArgb(a, Theme.OnContainer));
        }

        float rightReserve = showVolFlash ? 66f : (MouseLocked ? 28f : 14f);
        string txt = string.IsNullOrEmpty(TrackTitle) ? "Metrolist" : TrackTitle;
        float textX = rcMiniArt.Right + 8f;
        float textW = Math.Max(30f, _rcPill.Width - (textX - _rcPill.X) - rightReserve);
        Txt.Draw(g, txt, FCompactTitle, Color.FromArgb(a, Theme.Text), new RectangleF(textX, _rcPill.Y + 1f, textW, _rcPill.Height - 2f), 0);

        if (showVolFlash)
            DrawCompactVolFlash(g, alpha);
        else if (MouseLocked)
            Ico.Draw(g, IK.Lock, new RectangleF(_rcPill.Right - 24f, _rcPill.Y + (_rcPill.Height - 12f) / 2f, 12f, 12f), Color.FromArgb((int)(a * 0.85f), Theme.Accent));
    }

    void DrawExpandedContent(Graphics g, float alpha)
    {
        int a = (int)(alpha * 255f);
        float playerRight = _rcPill.X + Math.Min(_rcPill.Width, ExpandedPlayerW);
        Rectangle rcArtI = Rectangle.Round(_rcArt);
        int artRad = 10;
        if (AlbumArt != null)
        {
            Gfx.DrawRoundImageAlpha(g, AlbumArt, rcArtI, artRad, alpha);
        }
        else
        {
            using (SolidBrush ab = new SolidBrush(Color.FromArgb(a, Theme.Container)))
                Gfx.FillRoundF(g, _rcArt, artRad, ab);
            Ico.Draw(g, IK.Note, _rcArt, Color.FromArgb(a, Theme.OnContainer));
        }
        if (_hoverPart == "art" || _hoverPart == "title")
        {
            using (Pen hp = new Pen(Color.FromArgb((int)(a * 0.65f), Theme.Accent), 1.1f))
                Gfx.DrawRoundOutline(g, rcArtI, artRad, hp);
        }

        string title = string.IsNullOrEmpty(TrackTitle) ? "Metrolist" : TrackTitle;
        string artist = string.IsNullOrEmpty(TrackArtist) ? "Nothing playing" : TrackArtist;
        float timerY = _rcSeek.Y - 15f;
        RectangleF rcT = new RectangleF(_rcTitleArea.X, _rcTitleArea.Y, _rcTitleArea.Width, 22f);
        float subW = (timerY < _rcTitleArea.Y + 38f) ? Math.Max(40f, _rcTitleArea.Width - 82f) : _rcTitleArea.Width;
        RectangleF rcSub = new RectangleF(_rcTitleArea.X, _rcTitleArea.Y + 21f, subW, 17f);
        Txt.Draw(g, title, FExpTitle, Color.FromArgb(a, Theme.Text), rcT, 0);
        Txt.Draw(g, artist, FExpArtist, Color.FromArgb((int)(a * 0.88f), Theme.Muted), rcSub, 0);

        string timerTxt = (TimeCur ?? "0:00") + " / " + (TimeTot ?? "0:00");
        using (SolidBrush bTime = new SolidBrush(Color.FromArgb((int)(a * 0.85f), Theme.Muted)))
        using (StringFormat sfTime = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Far })
        {
            g.DrawString(timerTxt, FSmallMeta, bTime, new RectangleF(playerRight - 104f, timerY, 88f, 15f), sfTime);
        }

        // Shared playback slider in logical units (unitScale = 1.0f avoids double DPI scaling)
        double frac = EffectiveProgress();
        Color slAct = Color.FromArgb(a, Theme.Accent);
        M3Sliders.DrawPlaybackSlider(g, _rcSeek, frac, 0.0, Theme.SliderStyle == 1 ? M3SliderStyle.Wavy : M3SliderStyle.Default,
            IsPlaying, _draggingSeek, _waveSec, slAct, Color.FromArgb((int)(a * 0.30f), Theme.Accent),
            1.0f, true, _hoverPart == "seek");

        // Uniform 8-button row with M3 pill Play/Pause
        Color likePink = Color.FromArgb(255, 92, 118);
        DrawUniformBtn(g, _rcLike, IsLiked ? IK.HeartFill : IK.Heart,
            IsLiked ? Color.FromArgb(a, likePink) : Color.FromArgb((int)(a * 0.90f), Theme.Text),
            _hoverPart == "like", false, IsLiked, a, IsLiked, Util.Lerp(Theme.IslandBgColor, likePink, 0.22));
        DrawUniformBtn(g, _rcPrev, IK.Prev, Color.FromArgb(a, Theme.Text), _hoverPart == "prev", false, false, a, false, Theme.Accent);
        DrawUniformBtn(g, _rcPlay, IsPlaying ? IK.Pause : IK.Play, Color.FromArgb(a, Theme.OnAccent), _hoverPart == "play", true, false, a, false, Theme.Accent);
        DrawUniformBtn(g, _rcNext, IK.Next, Color.FromArgb(a, Theme.Text), _hoverPart == "next", false, false, a, false, Theme.Accent);
        DrawUniformBtn(g, _rcRepeat, RepeatMode == 2 ? IK.RepeatOne : IK.Repeat,
            RepeatMode != 0 ? Color.FromArgb(a, Theme.OnContainer) : Color.FromArgb(a, Theme.Muted),
            _hoverPart == "repeat", false, RepeatMode != 0, a, false, Theme.Container);
        DrawUniformBtn(g, _rcLyricsBtn, IK.Lyrics,
            ShowLyrics ? Color.FromArgb(a, Theme.OnContainer) : Color.FromArgb(a, Theme.Muted),
            _hoverPart == "lyrics", false, ShowLyrics, a, false, Theme.Container);
        DrawUniformBtn(g, _rcLockBtn, MouseLocked ? IK.Lock : IK.LockOpen,
            MouseLocked ? Color.FromArgb(a, Theme.OnContainer) : Color.FromArgb(a, Theme.Muted),
            _hoverPart == "lock", false, MouseLocked, a, false, Theme.Container);
        bool volHot = _hoverPart == "vol_btn" || _hoverPart == "vol_popup" || _hoverPart == "vol" || _draggingVol;
        bool isMuted = Muted || VolumePct <= 0;
        DrawUniformBtn(g, _rcVolBtn, isMuted ? IK.Mute : IK.Volume,
            isMuted ? Color.FromArgb(a, Theme.OnErrorContainer) : (_volWanted ? Color.FromArgb(a, Theme.OnContainer) : (volHot ? Color.FromArgb(a, Theme.Accent) : Color.FromArgb(a, Theme.Muted))),
            volHot, false, isMuted || _volWanted, a, false, isMuted ? Theme.ErrorContainer : Theme.Container);

        if (_lyricsAnimT > 0.08f && _rcLyricsPanel.Width > 32f)
            DrawSideLyricsPage(g, alpha * Util.Clamp01((_lyricsAnimT - 0.15f) / 0.85f), playerRight);
    }

    // M3 liquid-fill volume capsule matching FloatingVolumeBallForm
    void DrawVerticalVolumePopup(Graphics g, float alpha)
    {
        int a = (int)(alpha * 255f);
        if (a <= 3) return;
        float rad = _rcVolPopup.Width * 0.5f;

        Color outerBg = Theme.SurfaceContainerHigh;
        using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(a * 0.96f), outerBg)))
            Gfx.FillRoundF(g, _rcVolPopup, rad, bg);

        float inset = 4f;
        RectangleF inner = new RectangleF(_rcVolPopup.X + inset, _rcVolPopup.Y + inset,
            Math.Max(4f, _rcVolPopup.Width - inset * 2f), Math.Max(8f, _rcVolPopup.Height - inset * 2f));
        float innerRad = inner.Width * 0.5f;
        double vFrac = _draggingVol ? _dragVolFrac : Math.Max(0.0, Math.Min(1.0, (Muted ? 0 : VolumePct) / 100.0));
        bool isMuted = Muted || VolumePct <= 0;

        using (SolidBrush trk = new SolidBrush(Color.FromArgb((int)(a * 0.72f), Theme.SurfaceContainerLowest)))
            Gfx.FillRoundF(g, inner, innerRad, trk);

        GraphicsState gs = g.Save();
        using (GraphicsPath clip = Gfx.RoundF(inner, innerRad))
        {
            g.SetClip(clip);
            float fillH = (float)(inner.Height * vFrac);
            if (fillH > 0.5f)
            {
                RectangleF fillRf = new RectangleF(inner.X, inner.Bottom - fillH, inner.Width, fillH);
                Color fillCol = isMuted ? Theme.Muted : Theme.Accent;
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(a, fillCol)))
                    g.FillRectangle(fb, fillRf);

                if (fillH > 12f)
                {
                    float gripW = Math.Min(10f, inner.Width * 0.48f);
                    float gripH = 2.4f;
                    RectangleF grip = new RectangleF(inner.X + (inner.Width - gripW) * 0.5f, fillRf.Y + 4.5f, gripW, gripH);
                    using (SolidBrush gb = new SolidBrush(Color.FromArgb((int)(a * 0.55f), Theme.OnAccent)))
                        Gfx.FillRoundF(g, grip, gripH * 0.5f, gb);
                }
            }
        }
        g.Restore(gs);

        float icoSz = Math.Min(14f, inner.Width * 0.62f);
        RectangleF icoRf = new RectangleF(inner.X + (inner.Width - icoSz) * 0.5f, inner.Bottom - icoSz - 6f, icoSz, icoSz);
        Color icoCol = vFrac > 0.16 && !isMuted ? Color.FromArgb(a, Theme.OnAccent) : Color.FromArgb(a, Theme.Muted);
        Ico.Draw(g, isMuted ? IK.Mute : IK.Volume, icoRf, icoCol);

        int vRimA = (int)(a * ((_hoverPart == "vol" || _hoverPart == "vol_popup" || _draggingVol) ? 0.52f : 0.34f));
        Color vRimCol = Util.Lerp(Theme.OutlineVariant, Theme.Accent, (_hoverPart == "vol" || _hoverPart == "vol_popup" || _draggingVol) ? 0.40 : 0.15);
        using (Pen vRim = new Pen(Color.FromArgb(vRimA, vRimCol), 1f))
            Gfx.DrawRoundOutline(g, Rectangle.Round(_rcVolPopup), rad, vRim);
    }

    void DrawUniformBtn(Graphics g, RectangleF rc, IK icon, Color iconCol, bool hovered, bool primaryPill, bool activeTint, int alpha, bool filled, Color tintCol)
    {
        float rad = rc.Height * 0.5f;
        if (primaryPill)
        {
            Color pillCol = hovered ? Util.Lerp(Theme.Accent, Color.White, 0.12) : Theme.Accent;
            using (SolidBrush pb = new SolidBrush(Color.FromArgb(alpha, pillCol)))
                Gfx.FillRoundF(g, rc, rad, pb);
        }
        else if (hovered || activeTint)
        {
            Color bgC = activeTint ? tintCol : Theme.SurfaceHigh;
            int bgA = activeTint ? (hovered ? alpha : (int)(alpha * 0.88f)) : (int)(alpha * 0.78f);
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(bgA, bgC)))
                Gfx.FillRoundF(g, rc, rad, hb);
        }

        float icoSz = Math.Min(rc.Width, rc.Height) * 0.50f;
        RectangleF ir = new RectangleF(rc.X + (rc.Width - icoSz) * 0.5f, rc.Y + (rc.Height - icoSz) * 0.5f, icoSz, icoSz);
        Ico.Draw(g, icon, ir, iconCol, filled);
    }

    void PushLayeredBitmap()
    {
        if (_dibDc == IntPtr.Zero || !IsHandleCreated) return;
        Gfx.PushLayeredDC(Handle, _dibDc, Left, Top, _dibW, _dibH, 255);
    }
}
