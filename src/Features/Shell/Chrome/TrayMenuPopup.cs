using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class TrayMenuPopup : Form, IUiComponent
{
    public Action OnOpenApp;
    public Action OnPlayPause;
    public Action OnPrev;
    public Action OnNext;
    public Action OnToggleIslandLock;
    public Action<int> OnVolumeChanged;
    public Action OnToggleMute;
    public Action OnExit;

    string trackTitle = "";
    string trackArtist = "";
    Image albumArt;
    bool hasTrack = false;
    bool isPlaying = false;
    bool islandLocked = false;
    int volumePct = 80;
    bool isMuted = false;

    Rectangle headerRect, prevRect, playRect, nextRect;
    Rectangle muteRect, volSliderRect, pctRect;
    Rectangle openRect, lockRect, exitRect;
    int divider1Y, divider2Y;

    // 0 header, 1 prev, 2 play, 3 next, 4 open, 5 lock, 6 exit, 7 mute, 8 volume slider
    int hoverIdx = -1;
    int pressedIdx = -1;
    bool volDragging = false;

    public TrayMenuPopup()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        KeyPreview = true;
        BackColor = Theme.Bg;
        Width = Dimensions.Dp(236);
        ComputeRects();
        HandleCreated += delegate { AppWindow.ApplyCaptureProtectionTo(this); };
        Deactivate += delegate
        {
            volDragging = false;
            Capture = false;
            Hide();
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            // Layered per-pixel alpha for true rounded corners with zero drop shadow
            cp.ExStyle |= 0x00080000 | 0x00000080 | 0x00000008; // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST
            return cp;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Visible) RenderLayered();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            volDragging = false;
            Capture = false;
            Hide();
            return;
        }
        base.OnKeyDown(e);
    }

    public void RefreshTheme()
    {
        if (IsDisposed) return;
        if (Visible) RenderLayered();
    }

    public void UpdateState(string title, string artist, Image art, bool hasCurrentTrack, bool playing, bool locked, int vol, bool muted)
    {
        trackTitle = title ?? "";
        trackArtist = artist ?? "";
        albumArt = art;
        hasTrack = hasCurrentTrack;
        isPlaying = playing;
        islandLocked = locked;
        if (!volDragging) volumePct = Math.Max(0, Math.Min(100, vol));
        isMuted = muted;
        if (Visible && !IsDisposed) RenderLayered();
    }

    void ComputeRects()
    {
        int w = Math.Max(Dimensions.Dp(210), Width);
        int pad = Dimensions.Dp(8);
        int innerW = w - pad * 2;

        headerRect = new Rectangle(pad, pad, innerW, Dimensions.Dp(46));

        int mediaY = headerRect.Bottom + Dimensions.Dp(6);
        int btnGap = Dimensions.Dp(6);
        int btnW = (innerW - btnGap * 2) / 3;
        int mediaH = Dimensions.Dp(32);
        prevRect = new Rectangle(pad, mediaY, btnW, mediaH);
        playRect = new Rectangle(prevRect.Right + btnGap, mediaY, btnW, mediaH);
        nextRect = new Rectangle(playRect.Right + btnGap, mediaY, innerW - btnW * 2 - btnGap * 2, mediaH);

        int volY = playRect.Bottom + Dimensions.Dp(6);
        int volH = Dimensions.Dp(36);
        int muteSz = Dimensions.Dp(24);
        int pctW = Dimensions.Dp(32);
        muteRect = new Rectangle(pad + Dimensions.Dp(2), volY + (volH - muteSz) / 2, muteSz, muteSz);
        pctRect = new Rectangle(pad + innerW - pctW - Dimensions.Dp(2), volY, pctW, volH);
        volSliderRect = new Rectangle(muteRect.Right + Dimensions.Dp(6), volY, Math.Max(40, pctRect.Left - Dimensions.Dp(6) - (muteRect.Right + Dimensions.Dp(6))), volH);

        divider1Y = volY + volH + Dimensions.Dp(6);

        int rowH = Dimensions.Dp(32);
        openRect = new Rectangle(pad, divider1Y + Dimensions.Dp(6), innerW, rowH);
        lockRect = new Rectangle(pad, openRect.Bottom + Dimensions.Dp(2), innerW, rowH);

        divider2Y = lockRect.Bottom + Dimensions.Dp(6);

        exitRect = new Rectangle(pad, divider2Y + Dimensions.Dp(6), innerW, rowH);

        int totalH = exitRect.Bottom + pad;
        if (Height != totalH) Height = totalH;
    }

    public void ShowAtCursor(Point screenPt)
    {
        if (IsDisposed) return;
        int w = Dimensions.Dp(236);
        if (Width != w) Width = w;
        ComputeRects();

        hoverIdx = -1;
        pressedIdx = -1;
        volDragging = false;

        Rectangle area = Rectangle.Empty;
        try { area = Screen.FromPoint(screenPt).WorkingArea; }
        catch { area = Screen.PrimaryScreen.WorkingArea; }

        int margin = Dimensions.Dp(8);
        int x = screenPt.X - Width + Dimensions.Dp(14);
        int y = screenPt.Y - Height - Dimensions.Dp(8);

        if (x + Width > area.Right - margin) x = area.Right - margin - Width;
        if (x < area.Left + margin) x = area.Left + margin;
        if (y < area.Top + margin) y = screenPt.Y + Dimensions.Dp(12);
        if (y + Height > area.Bottom - margin) y = area.Bottom - margin - Height;
        if (y < area.Top + margin) y = area.Top + margin;

        Location = new Point(x, y);
        Show();
        RenderLayered();
        try { Util.SetForegroundWindow(Handle); } catch { }
        Activate();
    }

    int HitTest(Point pt)
    {
        if (headerRect.Contains(pt)) return 0;
        if (prevRect.Contains(pt)) return 1;
        if (playRect.Contains(pt)) return 2;
        if (nextRect.Contains(pt)) return 3;
        if (muteRect.Contains(pt)) return 7;
        if (volSliderRect.Contains(pt)) return 8;
        if (openRect.Contains(pt)) return 4;
        if (lockRect.Contains(pt)) return 5;
        if (exitRect.Contains(pt)) return 6;
        return -1;
    }

    void ApplyVolumeFromX(int mouseX)
    {
        int padX = Dimensions.Dp(4);
        float halfThumb = Dimensions.DpF(1.9f);
        float left = volSliderRect.X + padX + halfThumb;
        float w = Math.Max(1f, volSliderRect.Width - padX * 2 - halfThumb * 2f);
        int nextPct = Math.Max(0, Math.Min(100, (int)Math.Round((mouseX - left) * 100.0 / w)));
        if (nextPct != volumePct || isMuted)
        {
            volumePct = nextPct;
            isMuted = false;
            if (OnVolumeChanged != null) OnVolumeChanged(volumePct);
            RenderLayered();
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ComputeRects();
        if (Visible) RenderLayered();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (volDragging)
        {
            ApplyVolumeFromX(e.X);
            return;
        }
        int next = HitTest(e.Location);
        Cursor = next >= 0 ? AppCursors.Hand : AppCursors.Default;
        if (next != hoverIdx)
        {
            hoverIdx = next;
            RenderLayered();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (volDragging) return;
        Cursor = AppCursors.Default;
        if (hoverIdx != -1 || pressedIdx != -1)
        {
            hoverIdx = -1;
            pressedIdx = -1;
            RenderLayered();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            int hit = HitTest(e.Location);
            if (hit == 8)
            {
                volDragging = true;
                pressedIdx = 8;
                hoverIdx = 8;
                Capture = true;
                ApplyVolumeFromX(e.X);
                RenderLayered();
                return;
            }
            if (hit >= 0)
            {
                pressedIdx = hit;
                RenderLayered();
                return;
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && volDragging)
        {
            volDragging = false;
            Capture = false;
            pressedIdx = -1;
            hoverIdx = HitTest(e.Location);
            RenderLayered();
            return;
        }
        if (e.Button == MouseButtons.Left && pressedIdx != -1)
        {
            int prev = pressedIdx;
            pressedIdx = -1;
            int hit = HitTest(e.Location);
            RenderLayered();
            if (prev == hit)
            {
                if (hit == 0 || hit == 4)
                {
                    Hide();
                    if (OnOpenApp != null) OnOpenApp();
                }
                else if (hit == 1)
                {
                    if (OnPrev != null) OnPrev();
                }
                else if (hit == 2)
                {
                    if (OnPlayPause != null) OnPlayPause();
                }
                else if (hit == 3)
                {
                    if (OnNext != null) OnNext();
                }
                else if (hit == 5)
                {
                    if (OnToggleIslandLock != null) OnToggleIslandLock();
                }
                else if (hit == 7)
                {
                    if (OnToggleMute != null) OnToggleMute();
                }
                else if (hit == 6)
                {
                    Hide();
                    if (OnExit != null) OnExit();
                }
            }
            return;
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int delta = e.Delta > 0 ? 5 : -5;
        int nextPct = Math.Max(0, Math.Min(100, volumePct + delta));
        if (nextPct != volumePct || isMuted)
        {
            volumePct = nextPct;
            isMuted = false;
            if (OnVolumeChanged != null) OnVolumeChanged(volumePct);
            RenderLayered();
        }
        base.OnMouseWheel(e);
    }

    static void DrawNoteGlyph(Graphics g, float cx, float cy, Color col)
    {
        using (Pen np = new Pen(col, Dimensions.DpF(1.5f)))
        using (SolidBrush nb = new SolidBrush(col))
        {
            np.StartCap = LineCap.Round;
            np.EndCap = LineCap.Round;
            np.LineJoin = LineJoin.Round;
            float headW = Dimensions.DpF(5.0f);
            float headH = Dimensions.DpF(3.8f);
            float headX = cx - Dimensions.DpF(3.8f);
            float headY = cy + Dimensions.DpF(1.6f);
            g.FillEllipse(nb, headX, headY, headW, headH);
            float stemX = headX + headW - Dimensions.DpF(0.6f);
            float topY = cy - Dimensions.DpF(5.0f);
            g.DrawLine(np, stemX, headY + headH * 0.4f, stemX, topY);
            g.DrawLine(np, stemX, topY, stemX + Dimensions.DpF(4.4f), topY + Dimensions.DpF(2.2f));
        }
    }

    void RenderLayered()
    {
        if (IsDisposed || !IsHandleCreated || !Visible || Width <= 1 || Height <= 1) return;

        ComputeRects();
        int w = Width;
        int h = Height;

        using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                PaintPopup(g, w, h);
            }

            Gfx.PushLayeredBitmap(Handle, bmp, Left, Top, 255);
        }
    }

    void PaintPopup(Graphics g, int w, int h)
    {
        float cardRad = Dimensions.DpF(12f);
        RectangleF cardRf = new RectangleF(0f, 0f, w, h);
        Color bgFill = Theme.LightMode ? Theme.SurfaceContainerHigh : Theme.SurfaceContainer;
        using (SolidBrush bg = new SolidBrush(bgFill))
            Gfx.FillRoundF(g, cardRf, cardRad, bg);

        using (Pen borderPen = new Pen(Color.FromArgb(Theme.LightMode ? 30 : 34, Theme.Text), 1f))
            Gfx.DrawRoundBorderHalf(g, cardRf, cardRad, borderPen);

        float itemRad = Dimensions.DpF(8f);

        // Header: album art + track title + artist
        RectangleF headRf = new RectangleF(headerRect.X, headerRect.Y, headerRect.Width, headerRect.Height);
        if (hoverIdx == 0 || pressedIdx == 0)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(pressedIdx == 0 ? 24 : 14, Theme.Text)))
                Gfx.FillRoundF(g, headRf, itemRad, hb);
        }

        int artSz = Dimensions.Dp(34);
        Rectangle artRect = new Rectangle(headerRect.X + Dimensions.Dp(6), headerRect.Y + (headerRect.Height - artSz) / 2, artSz, artSz);
        RectangleF artRf = new RectangleF(artRect.X, artRect.Y, artRect.Width, artRect.Height);
        bool drewArt = false;
        if (hasTrack && albumArt != null)
        {
            try
            {
                Gfx.DrawRoundImage(g, albumArt, artRect, Dimensions.Dp(8));
                drewArt = true;
            }
            catch { drewArt = false; }
        }
        if (!drewArt)
        {
            using (SolidBrush ab = new SolidBrush(Color.FromArgb(Theme.LightMode ? 24 : 30, Theme.Accent)))
                Gfx.FillRoundF(g, artRf, Dimensions.DpF(8f), ab);
            DrawNoteGlyph(g, artRf.X + artRf.Width * 0.5f, artRf.Y + artRf.Height * 0.5f, Theme.Accent);
        }

        int textLeft = artRect.Right + Dimensions.Dp(10);
        int textW = Math.Max(40, headerRect.Right - Dimensions.Dp(6) - textLeft);
        string title = (hasTrack && !string.IsNullOrEmpty(trackTitle)) ? trackTitle : "Metrolist";
        string sub = hasTrack ? (string.IsNullOrEmpty(trackArtist) ? "Playing track" : trackArtist) : "Not playing";
        Txt.Draw(g, title, Theme.BodyBold, Theme.Text, new RectangleF(textLeft, headerRect.Y + Dimensions.Dp(6), textW, Dimensions.Dp(18)), 0);
        Txt.Draw(g, sub, Theme.Small, Theme.Muted, new RectangleF(textLeft, headerRect.Y + Dimensions.Dp(24), textW, Dimensions.Dp(16)), 0);

        // Media controls: Prev / Play-Pause / Next
        Color secBg = Theme.LightMode ? Theme.SurfaceContainerLowest : Theme.SurfaceContainerHigh;

        RectangleF prevRf = new RectangleF(prevRect.X, prevRect.Y, prevRect.Width, prevRect.Height);
        using (SolidBrush pb = new SolidBrush(secBg))
            Gfx.FillRoundF(g, prevRf, itemRad, pb);
        if (hoverIdx == 1 || pressedIdx == 1)
        {
            using (SolidBrush ov = new SolidBrush(Color.FromArgb(pressedIdx == 1 ? 26 : 14, Theme.Text)))
                Gfx.FillRoundF(g, prevRf, itemRad, ov);
        }
        DrawSkipGlyph(g, prevRf.X + prevRf.Width * 0.5f, prevRf.Y + prevRf.Height * 0.5f, false, Theme.Text);

        RectangleF playRf = new RectangleF(playRect.X, playRect.Y, playRect.Width, playRect.Height);
        using (SolidBrush plb = new SolidBrush(Theme.Accent))
            Gfx.FillRoundF(g, playRf, itemRad, plb);
        if (hoverIdx == 2 || pressedIdx == 2)
        {
            using (SolidBrush ov = new SolidBrush(Color.FromArgb(pressedIdx == 2 ? 36 : 22, Theme.LightMode ? Color.Black : Color.White)))
                Gfx.FillRoundF(g, playRf, itemRad, ov);
        }
        DrawPlayPauseGlyph(g, playRf.X + playRf.Width * 0.5f, playRf.Y + playRf.Height * 0.5f, isPlaying, Theme.OnAccent);

        RectangleF nextRf = new RectangleF(nextRect.X, nextRect.Y, nextRect.Width, nextRect.Height);
        using (SolidBrush nb = new SolidBrush(secBg))
            Gfx.FillRoundF(g, nextRf, itemRad, nb);
        if (hoverIdx == 3 || pressedIdx == 3)
        {
            using (SolidBrush ov = new SolidBrush(Color.FromArgb(pressedIdx == 3 ? 26 : 14, Theme.Text)))
                Gfx.FillRoundF(g, nextRf, itemRad, ov);
        }
        DrawSkipGlyph(g, nextRf.X + nextRf.Width * 0.5f, nextRf.Y + nextRf.Height * 0.5f, true, Theme.Text);

        // Volume row: mute toggle + slider + percentage
        if (hoverIdx == 7 || pressedIdx == 7)
        {
            using (SolidBrush mb = new SolidBrush(Color.FromArgb(pressedIdx == 7 ? 26 : 14, Theme.Text)))
                Gfx.FillRoundF(g, new RectangleF(muteRect.X, muteRect.Y, muteRect.Width, muteRect.Height), Dimensions.DpF(6f), mb);
        }
        bool effMuted = isMuted || volumePct <= 0;
        DrawSpeakerGlyph(g, muteRect.X + muteRect.Width * 0.5f, muteRect.Y + muteRect.Height * 0.5f, effMuted, (hoverIdx == 7 || pressedIdx == 7) ? Theme.Text : Theme.Muted);

        int slPadX = Dimensions.Dp(4);
        RectangleF volRf = new RectangleF(volSliderRect.X + slPadX, volSliderRect.Y, Math.Max(16f, volSliderRect.Width - slPadX * 2), volSliderRect.Height);
        bool hotVol = volDragging || hoverIdx == 8;
        float frac = effMuted ? 0f : (volumePct / 100f);
        Color activeVolCol = isMuted ? Theme.Muted : Theme.Accent;
        Color inactiveTrackCol = Util.Lerp(Theme.SurfaceContainerHighest, activeVolCol, Theme.LightMode ? 0.14 : 0.20);
        M3Sliders.DrawThickSlider(g, volRf, frac, activeVolCol, inactiveTrackCol, activeVolCol, false,
            Dimensions.DpF(12f), hotVol ? Dimensions.DpF(32f) : Dimensions.DpF(30f), volDragging);

        string pctText = isMuted ? "0%" : (volumePct + "%");
        Txt.Draw(g, pctText, Theme.Small, Theme.Muted, pctRect, 2);

        // Hairline divider 1
        DrawDivider(g, divider1Y, w);

        // Action 1: Open Metrolist
        DrawActionRow(g, openRect, 4, itemRad, "Open Metrolist", Theme.Text, false, delegate(Graphics gg, float cx, float cy, Color col)
        {
            using (Pen ip = new Pen(col, Dimensions.DpF(1.35f)))
            {
                ip.StartCap = LineCap.Round;
                ip.EndCap = LineCap.Round;
                ip.LineJoin = LineJoin.Round;
                float s = Dimensions.DpF(4.8f);
                using (GraphicsPath rp = Gfx.RoundF(new RectangleF(cx - s, cy - s * 0.85f, s * 2f, s * 1.7f), Dimensions.DpF(2f)))
                    gg.DrawPath(ip, rp);
                gg.DrawLine(ip, cx - s + Dimensions.DpF(1f), cy - s * 0.85f + Dimensions.DpF(2.5f), cx + s - Dimensions.DpF(1f), cy - s * 0.85f + Dimensions.DpF(2.5f));
            }
        });

        // Action 2: Island mouse lock + inline toggle pill
        DrawActionRow(g, lockRect, 5, itemRad, "Island mouse lock", Theme.Text, false, delegate(Graphics gg, float cx, float cy, Color col)
        {
            using (Pen ip = new Pen(col, Dimensions.DpF(1.35f)))
            {
                ip.StartCap = LineCap.Round;
                ip.EndCap = LineCap.Round;
                ip.LineJoin = LineJoin.Round;
                float bw = Dimensions.DpF(8.4f);
                float bh = Dimensions.DpF(6.2f);
                using (GraphicsPath bp = Gfx.RoundF(new RectangleF(cx - bw * 0.5f, cy - Dimensions.DpF(0.6f), bw, bh), Dimensions.DpF(1.8f)))
                    gg.DrawPath(ip, bp);
                float sw = Dimensions.DpF(4.8f);
                gg.DrawArc(ip, cx - sw * 0.5f, cy - Dimensions.DpF(4.6f), sw, Dimensions.DpF(6.8f), 180f, 180f);
            }
        });

        float swW = Dimensions.DpF(26f);
        float swH = Dimensions.DpF(14f);
        RectangleF swRf = new RectangleF(lockRect.Right - Dimensions.Dp(8) - swW, lockRect.Y + (lockRect.Height - swH) * 0.5f, swW, swH);
        float swRad = swH * 0.5f;
        if (islandLocked)
        {
            using (SolidBrush sb = new SolidBrush(Theme.Accent))
                Gfx.FillRoundF(g, swRf, swRad, sb);
            float kSz = swH - Dimensions.DpF(4f);
            using (SolidBrush kb = new SolidBrush(Theme.OnAccent))
                g.FillEllipse(kb, swRf.Right - kSz - Dimensions.DpF(2f), swRf.Y + Dimensions.DpF(2f), kSz, kSz);
        }
        else
        {
            using (Pen sp = new Pen(Color.FromArgb(145, Theme.Muted), Dimensions.DpF(1.25f)))
                Gfx.DrawRoundBorderHalf(g, swRf, swRad, sp);
            float kSz = swH - Dimensions.DpF(5f);
            using (SolidBrush kb = new SolidBrush(Theme.Muted))
                g.FillEllipse(kb, swRf.X + Dimensions.DpF(2.5f), swRf.Y + Dimensions.DpF(2.5f), kSz, kSz);
        }

        // Hairline divider 2
        DrawDivider(g, divider2Y, w);

        // Action 3: Exit Metrolist
        Color exitCol = Theme.LightMode ? Color.FromArgb(196, 36, 48) : Color.FromArgb(255, 138, 145);
        DrawActionRow(g, exitRect, 6, itemRad, "Exit Metrolist", exitCol, true, delegate(Graphics gg, float cx, float cy, Color col)
        {
            using (Pen ip = new Pen(col, Dimensions.DpF(1.45f)))
            {
                ip.StartCap = LineCap.Round;
                ip.EndCap = LineCap.Round;
                ip.LineJoin = LineJoin.Round;
                float r = Dimensions.DpF(4.4f);
                gg.DrawArc(ip, cx - r, cy - r, r * 2f, r * 2f, -52f, 284f);
                gg.DrawLine(ip, cx, cy - r - Dimensions.DpF(1f), cx, cy - Dimensions.DpF(0.6f));
            }
        });
    }

    void DrawDivider(Graphics g, int y, int w)
    {
        int pad = Dimensions.Dp(12);
        GraphicsState st = g.Save();
        g.PixelOffsetMode = PixelOffsetMode.Half;
        using (Pen dp = new Pen(Color.FromArgb(Theme.LightMode ? 22 : 24, Theme.Text), 1f))
            g.DrawLine(dp, pad, y, w - pad, y);
        g.Restore(st);
    }

    void DrawActionRow(Graphics g, Rectangle rect, int idx, float rad, string label, Color textCol, bool danger, Action<Graphics, float, float, Color> drawIcon)
    {
        RectangleF rf = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height);
        if (hoverIdx == idx || pressedIdx == idx)
        {
            Color hoverFill = danger
                ? Color.FromArgb(pressedIdx == idx ? 42 : 26, 224, 62, 74)
                : Color.FromArgb(pressedIdx == idx ? 26 : 14, Theme.Text);
            using (SolidBrush hb = new SolidBrush(hoverFill))
                Gfx.FillRoundF(g, rf, rad, hb);
        }

        float iconCx = rect.X + Dimensions.Dp(16);
        float iconCy = rect.Y + rect.Height * 0.5f;
        drawIcon(g, iconCx, iconCy, danger ? textCol : (hoverIdx == idx ? Theme.Text : Theme.Muted));

        int textLeft = rect.X + Dimensions.Dp(32);
        int textRight = rect.Right - (idx == 5 ? Dimensions.Dp(40) : Dimensions.Dp(8));
        Txt.Draw(g, label, Theme.Body, textCol, new RectangleF(textLeft, rect.Y, Math.Max(40, textRight - textLeft), rect.Height), 0);
    }

    static void DrawSpeakerGlyph(Graphics g, float cx, float cy, bool muted, Color col)
    {
        using (SolidBrush sb = new SolidBrush(col))
        using (Pen p = new Pen(col, Dimensions.DpF(1.35f)))
        {
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            PointF[] spk = new PointF[]
            {
                new PointF(cx - Dimensions.DpF(4.8f), cy - Dimensions.DpF(2.0f)),
                new PointF(cx - Dimensions.DpF(2.4f), cy - Dimensions.DpF(2.0f)),
                new PointF(cx + Dimensions.DpF(0.4f), cy - Dimensions.DpF(4.4f)),
                new PointF(cx + Dimensions.DpF(0.4f), cy + Dimensions.DpF(4.4f)),
                new PointF(cx - Dimensions.DpF(2.4f), cy + Dimensions.DpF(2.0f)),
                new PointF(cx - Dimensions.DpF(4.8f), cy + Dimensions.DpF(2.0f))
            };
            g.FillPolygon(sb, spk);

            if (muted)
            {
                float xL = cx + Dimensions.DpF(2.2f);
                float xR = cx + Dimensions.DpF(5.2f);
                float dy = Dimensions.DpF(1.8f);
                g.DrawLine(p, xL, cy - dy, xR, cy + dy);
                g.DrawLine(p, xR, cy - dy, xL, cy + dy);
            }
            else
            {
                g.DrawArc(p, cx - Dimensions.DpF(1.0f), cy - Dimensions.DpF(2.6f), Dimensions.DpF(3.8f), Dimensions.DpF(5.2f), -55f, 110f);
                g.DrawArc(p, cx - Dimensions.DpF(0.6f), cy - Dimensions.DpF(4.4f), Dimensions.DpF(5.8f), Dimensions.DpF(8.8f), -55f, 110f);
            }
        }
    }

    static void DrawSkipGlyph(Graphics g, float cx, float cy, bool next, Color col)
    {
        using (SolidBrush sb = new SolidBrush(col))
        using (Pen p = new Pen(col, Dimensions.DpF(1.6f)))
        {
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            float w = Dimensions.DpF(4.6f);
            float h = Dimensions.DpF(4.4f);
            if (next)
            {
                PointF[] tri = new PointF[]
                {
                    new PointF(cx - w, cy - h),
                    new PointF(cx + w * 0.35f, cy),
                    new PointF(cx - w, cy + h)
                };
                g.FillPolygon(sb, tri);
                g.DrawLine(p, cx + w * 0.75f, cy - h + Dimensions.DpF(0.5f), cx + w * 0.75f, cy + h - Dimensions.DpF(0.5f));
            }
            else
            {
                PointF[] tri = new PointF[]
                {
                    new PointF(cx + w, cy - h),
                    new PointF(cx - w * 0.35f, cy),
                    new PointF(cx + w, cy + h)
                };
                g.FillPolygon(sb, tri);
                g.DrawLine(p, cx - w * 0.75f, cy - h + Dimensions.DpF(0.5f), cx - w * 0.75f, cy + h - Dimensions.DpF(0.5f));
            }
        }
    }

    static void DrawPlayPauseGlyph(Graphics g, float cx, float cy, bool playing, Color col)
    {
        using (SolidBrush sb = new SolidBrush(col))
        {
            if (playing)
            {
                float barW = Dimensions.DpF(2.6f);
                float barH = Dimensions.DpF(9.6f);
                float gap = Dimensions.DpF(2.6f);
                Gfx.FillRoundF(g, new RectangleF(cx - gap * 0.5f - barW, cy - barH * 0.5f, barW, barH), Dimensions.DpF(1.2f), sb);
                Gfx.FillRoundF(g, new RectangleF(cx + gap * 0.5f, cy - barH * 0.5f, barW, barH), Dimensions.DpF(1.2f), sb);
            }
            else
            {
                float w = Dimensions.DpF(4.5f);
                float h = Dimensions.DpF(5.2f);
                PointF[] tri = new PointF[]
                {
                    new PointF(cx - w * 0.65f, cy - h),
                    new PointF(cx + w * 1.1f, cy),
                    new PointF(cx - w * 0.65f, cy + h)
                };
                g.FillPolygon(sb, tri);
            }
        }
    }

    public void OnThemeChanged()
    {
        RefreshTheme();
    }

    public void OnScaleChanged()
    {
        if (Visible) Invalidate();
    }
}
