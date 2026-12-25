using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Clean custom-drawn Material 3 Expressive onboarding flow
class OnboardingDialog : Control, IUiComponent
{
    static Font FHero { get { return Theme.PxFont("Segoe UI", 23f, FontStyle.Regular); } }
    static Font FTitle { get { return Theme.PxFont("Segoe UI Semibold", 18.5f, FontStyle.Regular); } }
    static Font FStep { get { return Theme.PxFont("Segoe UI Semibold", 9.0f, FontStyle.Regular); } }
    static Font FRowTitle { get { return Theme.PxFont("Segoe UI Semibold", 10.5f, FontStyle.Regular); } }
    static Font FRowSub { get { return Theme.PxFont("Segoe UI", 8.8f, FontStyle.Regular); } }
    static Font FCta { get { return Theme.PxFont("Segoe UI Semibold", 10.5f, FontStyle.Regular); } }
    static Font FBrand { get { return Theme.PxFont("Segoe UI Semibold", 11.5f, FontStyle.Regular); } }

    struct HitItem
    {
        public RectangleF Rect;
        public int Kind;
        public int Id;
    }

    const int HitNone = 0;
    const int HitMotionToggle = 1;
    const int HitSkip = 2;
    const int HitNext = 3;
    const int HitBack = 4;
    const int HitRow = 5;
    const int HitPalette = 6;

    readonly Action onThemeChanged, onBrowserSignIn, onAddFolder, onCompleted;
    readonly Func<bool> getLyricsOnline;
    readonly Action<bool> setLyricsOnline;
    readonly Func<bool> getRomanization;
    readonly Action<bool> setRomanization;

    readonly List<HitItem> hits = new List<HitItem>();

    int step = 0;
    float stepFade = 1f;
    float blobAngle = 0f;
    bool ambientMotion = true;
    int hoverKind = HitNone;
    int hoverId = -1;
    int pressKind = HitNone;
    int pressId = -1;

    OnboardingDialog(
        Action onThemeChanged,
        Action onBrowserSignIn,
        Action onAddFolder,
        Func<bool> getLyricsOnline,
        Action<bool> setLyricsOnline,
        Func<bool> getRomanization,
        Action<bool> setRomanization,
        Action onCompleted)
    {
        this.onThemeChanged = onThemeChanged;
        this.onBrowserSignIn = onBrowserSignIn;
        this.onAddFolder = onAddFolder;
        this.getLyricsOnline = getLyricsOnline;
        this.setLyricsOnline = setLyricsOnline;
        this.getRomanization = getRomanization;
        this.setRomanization = setRomanization;
        this.onCompleted = onCompleted;

        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Dock = DockStyle.Fill;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = Theme.Body;

        Anim.Subscribe(OnAnimTick, Anim.RateTier.Ambient);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Anim.Unsubscribe(OnAnimTick);
        base.Dispose(disposing);
    }

    bool OnAnimTick(float dt)
    {
        if (IsDisposed || !Visible) return false;
        if (dt <= 0f || dt > 0.08f) dt = 0.016f;

        bool redraw = false;
        if (stepFade < 0.998f)
        {
            stepFade = Math.Min(1f, stepFade + dt * 5.8f);
            Anim.RequestHighRate();
            redraw = true;
        }
        if (step == 0 && ambientMotion)
        {
            blobAngle = (blobAngle + dt * 6.5f) % 360f;
            redraw = true;
        }
        if (redraw) Invalidate();
        return redraw;
    }

    void SetStep(int targetStep)
    {
        int clamped = Math.Max(0, Math.Min(3, targetStep));
        if (clamped == step) return;
        step = clamped;
        stepFade = 0.05f;
        hoverKind = HitNone;
        hoverId = -1;
        pressKind = HitNone;
        pressId = -1;
        Cursor = AppCursors.Default;
        Anim.Wake();
        Invalidate();
    }

    void CloseOverlay()
    {
        Anim.Unsubscribe(OnAnimTick);
        Control parent = Parent;
        if (parent != null)
        {
            parent.Controls.Remove(this);
            parent.Invalidate(true);
        }
        if (onCompleted != null) onCompleted();
        Dispose();
    }

    public void RefreshStepTheme()
    {
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Invalidate();
    }

    public void OnThemeChanged()
    {
        RefreshStepTheme();
    }

    public void OnScaleChanged()
    {
        if (Visible) Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            CloseOverlay();
            return true;
        }
        if (keyData == Keys.Right || keyData == Keys.Enter)
        {
            if (step < 3) SetStep(step + 1);
            else CloseOverlay();
            return true;
        }
        if (keyData == Keys.Left && step > 0)
        {
            SetStep(step - 1);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    bool GetBoolSetting(Func<bool> getter, bool fallback)
    {
        if (getter == null) return fallback;
        try { return getter(); } catch { return fallback; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hk = HitNone, hi = -1;
        for (int i = hits.Count - 1; i >= 0; i--)
        {
            if (hits[i].Rect.Contains(e.X, e.Y))
            {
                hk = hits[i].Kind;
                hi = hits[i].Id;
                break;
            }
        }
        if (hk != hoverKind || hi != hoverId)
        {
            hoverKind = hk;
            hoverId = hi;
            Cursor = hk != HitNone ? AppCursors.Hand : AppCursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverKind != HitNone || pressKind != HitNone)
        {
            hoverKind = HitNone;
            hoverId = -1;
            pressKind = HitNone;
            pressId = -1;
            Cursor = AppCursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        for (int i = hits.Count - 1; i >= 0; i--)
        {
            if (hits[i].Rect.Contains(e.X, e.Y))
            {
                pressKind = hits[i].Kind;
                pressId = hits[i].Id;
                Invalidate();
                return;
            }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int pk = pressKind, pi = pressId;
        pressKind = HitNone;
        pressId = -1;
        if (pk == HitNone) return;

        bool stillInside = false;
        for (int i = hits.Count - 1; i >= 0; i--)
        {
            if (hits[i].Kind == pk && hits[i].Id == pi && hits[i].Rect.Contains(e.X, e.Y))
            {
                stillInside = true;
                break;
            }
        }
        if (!stillInside)
        {
            Invalidate();
            return;
        }
        ExecuteHit(pk, pi);
    }

    void ExecuteHit(int kind, int id)
    {
        if (kind == HitMotionToggle)
        {
            ambientMotion = !ambientMotion;
            Anim.Wake();
            Invalidate();
            return;
        }
        if (kind == HitSkip)
        {
            CloseOverlay();
            return;
        }
        if (kind == HitBack)
        {
            if (step > 0) SetStep(step - 1);
            return;
        }
        if (kind == HitNext)
        {
            if (step < 3) SetStep(step + 1);
            else CloseOverlay();
            return;
        }
        if (kind == HitPalette)
        {
            if (id >= 0 && id < Theme.Palettes.Length)
            {
                Theme.PaletteIndex = id;
                if (onThemeChanged != null) onThemeChanged();
                RefreshStepTheme();
            }
            return;
        }
        if (kind == HitRow)
        {
            if (step == 1)
            {
                if (id == 0)
                {
                    Theme.LightMode = !Theme.LightMode;
                    if (onThemeChanged != null) onThemeChanged();
                    RefreshStepTheme();
                }
                else if (id == 1)
                {
                    Theme.DynamicTheme = !Theme.DynamicTheme;
                    if (onThemeChanged != null) onThemeChanged();
                    RefreshStepTheme();
                }
            }
            else if (step == 2)
            {
                if (id == 0)
                {
                    bool curVal = GetBoolSetting(getLyricsOnline, true);
                    if (setLyricsOnline != null) setLyricsOnline(!curVal);
                    Invalidate();
                }
                else if (id == 1)
                {
                    bool curVal = GetBoolSetting(getRomanization, true);
                    if (setRomanization != null) setRomanization(!curVal);
                    Invalidate();
                }
                else if (id == 2)
                {
                    Theme.LyricsAnimationStyle = (Theme.LyricsAnimationStyle + 1) % Theme.LyricsAnimationStyleNames.Length;
                    Invalidate();
                }
                else if (id == 3)
                {
                    Theme.LyricsTextPosition = Theme.LyricsTextPosition == 0 ? 1 : 0;
                    Invalidate();
                }
                else if (id == 4)
                {
                    MpvPlayer.NormalizeAudio = !MpvPlayer.NormalizeAudio;
                    Invalidate();
                }
            }
            else if (step == 3)
            {
                if (id == 0 && onBrowserSignIn != null) onBrowserSignIn();
                else if (id == 1 && onAddFolder != null) onAddFolder();
            }
        }
    }

    bool IsHot(int kind, int id) { return hoverKind == kind && hoverId == id; }
    bool IsPressed(int kind, int id) { return pressKind == kind && pressId == id; }

    static Color Blend(Color bg, Color fg, float t)
    {
        return Util.Lerp(bg, fg, Math.Max(0f, Math.Min(1f, t)));
    }

    float ScaleAlpha(float f)
    {
        return Math.Max(0f, Math.Min(1f, f * (0.25f + 0.75f * stepFade)));
    }

    Color FadeCol(Color target, float weight)
    {
        return Blend(Theme.Bg, target, ScaleAlpha(weight));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Bg);
        hits.Clear();

        int W = Math.Max(300, Width);
        int H = Math.Max(460, Height);
        int sidePad = Dimensions.Dp(20);
        int colW = Math.Min(W - sidePad * 2, Dimensions.Dp(420));
        int colX = (W - colW) / 2;

        if (step == 0)
            PaintWelcome(g, W, H, colX, colW);
        else
            PaintSetupStep(g, W, H, colX, colW);
    }

    void PaintWelcome(Graphics g, int W, int H, int colX, int colW)
    {
        // Decorative ambient organic blob top-right and subtle sweeping horizon arc
        float blobSz = Math.Min(W, H) * 0.56f;
        RectangleF blobRc = new RectangleF(colX + colW * 0.42f, -blobSz * 0.30f, blobSz, blobSz);
        using (GraphicsPath blob = Gfx.BuildScallopedPolygon(blobRc, 8, 0.085f, blobAngle))
        {
            using (SolidBrush bf = new SolidBrush(FadeCol(Theme.SurfaceContainer, 0.85f)))
                g.FillPath(bf, blob);
            using (Pen bp = new Pen(FadeCol(Theme.OutlineVariant, 0.55f), 1.15f))
                g.DrawPath(bp, blob);
        }

        float arcW = Math.Max(W * 1.45f, Dimensions.DpF(620f));
        float arcX = (W - arcW) * 0.5f;
        float arcY = H * 0.43f;
        using (Pen arcPen = new Pen(FadeCol(Theme.OutlineVariant, 0.42f), 1.1f))
            g.DrawArc(arcPen, arcX, arcY, arcW, arcW * 0.55f, 195f, 150f);

        // Top minimal brand bar + ambient motion toggle
        int topY = Dimensions.Dp(20);
        float noteSz = Dimensions.DpF(20f);
        Color ink = FadeCol(Theme.Text, 1f);
        Ico.Draw(g, IK.Note, new RectangleF(colX, topY + Dimensions.DpF(5f), noteSz, noteSz), ink);
        Txt.Draw(g, "Metrolist", FBrand, ink, new RectangleF(colX + noteSz + Dimensions.DpF(8f), topY, Dimensions.DpF(140f), Dimensions.DpF(30f)), 0);

        float motSz = Dimensions.DpF(34f);
        RectangleF motRc = new RectangleF(colX + colW - motSz, topY - Dimensions.DpF(2f), motSz, motSz);
        hits.Add(new HitItem { Rect = motRc, Kind = HitMotionToggle, Id = 0 });
        if (IsHot(HitMotionToggle, 0) || IsPressed(HitMotionToggle, 0))
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(IsPressed(HitMotionToggle, 0) ? 42 : 24, Theme.Text)))
                g.FillEllipse(hb, motRc);
        }
        float motIco = Dimensions.DpF(18f);
        Ico.Draw(g, ambientMotion ? IK.Pause : IK.Play,
            new RectangleF(motRc.X + (motRc.Width - motIco) * 0.5f, motRc.Y + (motRc.Height - motIco) * 0.5f, motIco, motIco), ink);

        // Bottom-anchored editorial hero copy + single pill CTA
        int botMargin = Dimensions.Dp(24);
        float ctaH = Dimensions.DpF(50f);
        RectangleF ctaRc = new RectangleF(colX, H - botMargin - ctaH, colW, ctaH);

        float skipH = Dimensions.DpF(26f);
        float skipW = Txt.Measure("Skip setup", FRowSub) + Dimensions.DpF(14f);
        RectangleF skipRc = new RectangleF(colX, ctaRc.Top - Dimensions.DpF(24f) - skipH, skipW, skipH);
        hits.Add(new HitItem { Rect = skipRc, Kind = HitSkip, Id = 0 });

        string subTxt = "Set up your theme, lyrics, and music library before your first listen.";
        float subH = MeasureWrapHeight(g, subTxt, Theme.Body, colW) + Dimensions.DpF(4f);
        RectangleF subRc = new RectangleF(colX, skipRc.Top - Dimensions.DpF(14f) - subH, colW, subH);

        string heroTxt = "Welcome to Metrolist";
        float heroH = Dimensions.DpF(34f);
        RectangleF heroRc = new RectangleF(colX, subRc.Top - Dimensions.DpF(8f) - heroH, colW, heroH);

        float badgeH = Dimensions.DpF(18f);
        RectangleF badgeRc = new RectangleF(colX, heroRc.Top - Dimensions.DpF(6f) - badgeH, colW, badgeH);

        Txt.Draw(g, "Step 1 of 4", FStep, FadeCol(Theme.Muted, 0.92f), badgeRc, 0);
        Txt.Draw(g, heroTxt, FHero, ink, heroRc, 0);
        DrawWrappedText(g, subTxt, Theme.Body, FadeCol(Theme.Muted, 0.95f), subRc);

        Color skipCol = IsHot(HitSkip, 0) ? Blend(Theme.Accent, Theme.Text, 0.25f) : FadeCol(Theme.Accent, 1f);
        Txt.Draw(g, "Skip setup", FRowSub, skipCol, skipRc, 0);
        if (IsHot(HitSkip, 0))
        {
            using (Pen ul = new Pen(skipCol, 1f))
                g.DrawLine(ul, skipRc.X, skipRc.Bottom - Dimensions.DpF(4f), skipRc.X + Txt.Measure("Skip setup", FRowSub), skipRc.Bottom - Dimensions.DpF(4f));
        }

        DrawPillButton(g, ctaRc, "Begin setup", true, IK.ArrowRight, true, HitNext, 0);
    }

    void PaintSetupStep(Graphics g, int W, int H, int colX, int colW)
    {
        float slideY = (1f - stepFade) * Dimensions.DpF(8f);
        float topY = Dimensions.DpF(24f) + slideY;

        IK headIcon = step == 1 ? IK.Sparkle : (step == 2 ? IK.Globe : IK.Account);
        float iconSz = Dimensions.DpF(26f);
        Ico.Draw(g, headIcon, new RectangleF(colX, topY, iconSz, iconSz), FadeCol(Theme.Accent, 1f));

        float curY = topY + iconSz + Dimensions.DpF(18f);
        RectangleF badgeRc = new RectangleF(colX, curY, colW, Dimensions.DpF(18f));
        Txt.Draw(g, string.Format("Step {0} of 4", step + 1), FStep, FadeCol(Theme.Muted, 0.92f), badgeRc, 0);
        curY = badgeRc.Bottom + Dimensions.DpF(4f);

        string title = step == 1 ? "Appearance" : (step == 2 ? "Lyrics and playback" : "Connect your music");
        string sub = step == 1
            ? "Choose your theme mode, dynamic artwork colors, and accent palette."
            : (step == 2
                ? "Choose how synced lyrics, romanization, and playback behave."
                : "Sign in to sync YouTube Music or add local folders. You can change this anytime in Settings.");

        RectangleF titleRc = new RectangleF(colX, curY, colW, Dimensions.DpF(28f));
        Txt.Draw(g, title, FTitle, FadeCol(Theme.Text, 1f), titleRc, 0);
        curY = titleRc.Bottom + Dimensions.DpF(6f);

        float subH = MeasureWrapHeight(g, sub, Theme.Body, colW) + Dimensions.DpF(2f);
        RectangleF subRc = new RectangleF(colX, curY, colW, subH);
        DrawWrappedText(g, sub, Theme.Body, FadeCol(Theme.Muted, 0.95f), subRc);
        curY = subRc.Bottom + Dimensions.DpF(18f);

        if (step == 1) PaintStepAppearance(g, colX, colW, curY);
        else if (step == 2) PaintStepLyrics(g, colX, colW, curY);
        else PaintStepConnect(g, colX, colW, curY);

        // Bottom bar: Back arrow on left, optional Skip text button, primary Continue/Finish pill on right
        int botMargin = Dimensions.Dp(22);
        float botH = Dimensions.DpF(46f);
        float botY = H - botMargin - botH;

        float backSz = botH;
        RectangleF backRc = new RectangleF(colX, botY, backSz, backSz);
        hits.Add(new HitItem { Rect = backRc, Kind = HitBack, Id = 0 });
        if (IsHot(HitBack, 0) || IsPressed(HitBack, 0))
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(IsPressed(HitBack, 0) ? 40 : 22, Theme.Text)))
                g.FillEllipse(hb, backRc);
        }
        float backIco = Dimensions.DpF(20f);
        Ico.Draw(g, IK.Back, new RectangleF(backRc.X + (backRc.Width - backIco) * 0.5f, backRc.Y + (backRc.Height - backIco) * 0.5f, backIco, backIco),
            FadeCol(Theme.Text, 0.92f));

        if (step == 3)
        {
            float skipW = Dimensions.DpF(64f);
            RectangleF skipRc = new RectangleF(backRc.Right + Dimensions.DpF(6f), botY, skipW, botH);
            hits.Add(new HitItem { Rect = skipRc, Kind = HitSkip, Id = 0 });
            Color skipCol = IsHot(HitSkip, 0) ? FadeCol(Theme.Text, 1f) : FadeCol(Theme.Muted, 0.95f);
            Txt.Draw(g, "Skip", FCta, skipCol, skipRc, 1);

            float nextX = skipRc.Right + Dimensions.DpF(12f);
            RectangleF nextRc = new RectangleF(nextX, botY, Math.Max(Dimensions.DpF(140f), (colX + colW) - nextX), botH);
            DrawPillButton(g, nextRc, "Finish", true, IK.None, false, HitNext, 0);
        }
        else
        {
            float nextX = backRc.Right + Dimensions.DpF(14f);
            RectangleF nextRc = new RectangleF(nextX, botY, Math.Max(Dimensions.DpF(160f), (colX + colW) - nextX), botH);
            DrawPillButton(g, nextRc, "Continue", true, IK.None, false, HitNext, 0);
        }
    }

    void PaintStepAppearance(Graphics g, float colX, float colW, float y)
    {
        float outerR = Dimensions.DpF(18f);
        float innerR = Dimensions.DpF(4f);
        float cardGap = Dimensions.DpF(2f);
        float groupGap = Dimensions.DpF(14f);

        string[] modes = { "Dark", "Light" };
        int curM = Theme.LightMode ? 1 : 0;

        float r0H = Dimensions.DpF(56f);
        RectangleF r0 = new RectangleF(colX, y, colW, r0H);
        DrawDropdownCardRow(g, r0, true, false, outerR, innerR, "Theme mode", null, modes[curM], 0);
        y += r0H + cardGap;

        float r1H = Dimensions.DpF(66f);
        RectangleF r1 = new RectangleF(colX, y, colW, r1H);
        DrawSwitchCardRow(g, r1, false, true, outerR, innerR, "Dynamic colors", "Match accent colors to current album art", Theme.DynamicTheme, 1);
        y += r1H + groupGap;

        float palH = Dimensions.DpF(86f);
        RectangleF palRc = new RectangleF(colX, y, colW, palH);
        M3Cards.DrawSegmentedItem(g, palRc, true, true, outerR, innerR, FadeCol(Theme.CardFill(false), 1f), 0f);

        float padX = Dimensions.DpF(16f);
        Txt.Draw(g, "Accent palette", FRowTitle, FadeCol(Theme.Text, 1f),
            new RectangleF(palRc.X + padX, palRc.Y + Dimensions.DpF(10f), palRc.Width - padX * 2, Dimensions.DpF(20f)), 0);

        int palCount = Math.Min(6, Theme.Palettes.Length);
        float swSz = Dimensions.DpF(32f);
        float swRowW = palRc.Width - padX * 2f;
        float swGap = palCount > 1 ? Math.Max(Dimensions.DpF(8f), (swRowW - palCount * swSz) / (palCount - 1)) : 0f;
        float sx = palRc.X + padX;
        float sy = palRc.Y + Dimensions.DpF(40f);
        for (int i = 0; i < palCount; i++)
        {
            RectangleF sr = new RectangleF(sx, sy, swSz, swSz);
            hits.Add(new HitItem { Rect = sr, Kind = HitPalette, Id = i });
            bool sel = i == Theme.PaletteIndex;
            bool hot = IsHot(HitPalette, i);
            Color seed = FadeCol(Theme.Palettes[i].Seed, 1f);
            using (SolidBrush sb = new SolidBrush(seed))
                g.FillEllipse(sb, sr);
            if (sel || hot)
            {
                using (Pen rp = new Pen(FadeCol(sel ? Theme.Text : Theme.Muted, sel ? 0.95f : 0.65f), sel ? 2.0f : 1.2f))
                    g.DrawEllipse(rp, sr.X - 2f, sr.Y - 2f, sr.Width + 4f, sr.Height + 4f);
            }
            if (sel)
            {
                float chkSz = Dimensions.DpF(15f);
                Ico.Draw(g, IK.Check, new RectangleF(sr.X + (sr.Width - chkSz) * 0.5f, sr.Y + (sr.Height - chkSz) * 0.5f, chkSz, chkSz), Theme.OnOf(seed));
            }
            sx += swSz + swGap;
        }
    }

    void PaintStepLyrics(Graphics g, float colX, float colW, float y)
    {
        float outerR = Dimensions.DpF(18f);
        float innerR = Dimensions.DpF(4f);
        float cardGap = Dimensions.DpF(2f);
        float groupGap = Dimensions.DpF(12f);

        bool lyrOn = GetBoolSetting(getLyricsOnline, true);
        bool romOn = GetBoolSetting(getRomanization, true);
        string animName = Theme.LyricsAnimationStyleNames[Math.Max(0, Math.Min(Theme.LyricsAnimationStyleNames.Length - 1, Theme.LyricsAnimationStyle))];
        string alignName = Theme.LyricsTextPosition == 0 ? "Left" : "Center";

        float r0H = Dimensions.DpF(62f);
        DrawSwitchCardRow(g, new RectangleF(colX, y, colW, r0H), true, true, outerR, innerR,
            "Synced lyrics", "Fetch time-synced lyrics online automatically", lyrOn, 0);
        y += r0H + groupGap;

        float r1H = Dimensions.DpF(62f);
        DrawSwitchCardRow(g, new RectangleF(colX, y, colW, r1H), true, false, outerR, innerR,
            "Show romanization", "Show romaji & pinyin below CJK lyrics", romOn, 1);
        y += r1H + cardGap;

        float r2H = Dimensions.DpF(58f);
        DrawDropdownCardRow(g, new RectangleF(colX, y, colW, r2H), false, true, outerR, innerR,
            "Word animation", "How active lyric words highlight", animName, 2);
        y += r2H + groupGap;

        float r3H = Dimensions.DpF(54f);
        DrawDropdownCardRow(g, new RectangleF(colX, y, colW, r3H), true, false, outerR, innerR,
            "Lyrics alignment", null, alignName, 3);
        y += r3H + cardGap;

        float r4H = Dimensions.DpF(60f);
        DrawSwitchCardRow(g, new RectangleF(colX, y, colW, r4H), false, true, outerR, innerR,
            "Audio normalization", "Keep volume balanced across tracks", MpvPlayer.NormalizeAudio, 4);
    }

    void PaintStepConnect(Graphics g, float colX, float colW, float y)
    {
        float outerR = Dimensions.DpF(18f);
        float innerR = Dimensions.DpF(4f);
        float cardGap = Dimensions.DpF(2f);

        DrawActionCardRow(g, new RectangleF(colX, y, colW, Dimensions.DpF(68f)), true, false, outerR, innerR,
            IK.Globe, "Sign in with YouTube Music", "Import your browser session to sync playlists and likes", 0);
        y += Dimensions.DpF(68f) + cardGap;

        DrawActionCardRow(g, new RectangleF(colX, y, colW, Dimensions.DpF(68f)), false, true, outerR, innerR,
            IK.Folder, "Add local music folder", "Scan MP3, FLAC, M4A, or WAV tracks from your PC", 1);
    }

    void DrawDropdownCardRow(Graphics g, RectangleF r, bool first, bool last, float outerR, float innerR, string title, string sub, string valText, int rowId)
    {
        hits.Add(new HitItem { Rect = r, Kind = HitRow, Id = rowId });
        Color fill = FadeCol(Theme.CardFill(false), 1f);
        if (IsPressed(HitRow, rowId)) fill = Blend(fill, Theme.Text, 0.10f);
        else if (IsHot(HitRow, rowId)) fill = Blend(fill, Theme.Text, 0.05f);
        M3Cards.DrawSegmentedItem(g, r, first, last, outerR, innerR, fill, 0f);

        float padX = Dimensions.DpF(16f);
        float chevSz = Dimensions.DpF(14f);
        float valW = Math.Min(Dimensions.DpF(120f), Txt.Measure(valText ?? "", FRowTitle) + Dimensions.DpF(6f));
        float rightEdge = r.Right - padX;
        float valX = rightEdge - chevSz - Dimensions.DpF(4f) - valW;
        Ico.Draw(g, IK.Down, new RectangleF(rightEdge - chevSz, r.Y + (r.Height - chevSz) * 0.5f, chevSz, chevSz), FadeCol(Theme.Text, 0.80f));
        Txt.Draw(g, valText ?? "", FRowTitle, FadeCol(Theme.Accent, 1f), new RectangleF(valX, r.Y, valW, r.Height), 2);

        float textW = Math.Max(60f, valX - r.X - padX - Dimensions.DpF(8f));
        DrawRowTitleSub(g, new RectangleF(r.X + padX, r.Y, textW, r.Height), title, sub);
    }

    void DrawSwitchCardRow(Graphics g, RectangleF r, bool first, bool last, float outerR, float innerR, string title, string sub, bool isOn, int rowId)
    {
        hits.Add(new HitItem { Rect = r, Kind = HitRow, Id = rowId });
        Color fill = FadeCol(Theme.CardFill(false), 1f);
        if (IsPressed(HitRow, rowId)) fill = Blend(fill, Theme.Text, 0.10f);
        else if (IsHot(HitRow, rowId)) fill = Blend(fill, Theme.Text, 0.05f);
        M3Cards.DrawSegmentedItem(g, r, first, last, outerR, innerR, fill, 0f);

        float padX = Dimensions.DpF(16f);
        float swW = Dimensions.DpF(46f);
        float swH = Dimensions.DpF(28f);
        RectangleF swRc = new RectangleF(r.Right - padX - swW, r.Y + (r.Height - swH) * 0.5f, swW, swH);
        Color trkOff = FadeCol(IsHot(HitRow, rowId) ? Theme.SurfaceContainerHighest : Theme.SurfaceContainerHigh, 1f);
        Color accF = FadeCol(Theme.Accent, 1f);
        Gfx.DrawExpressiveSwitch(g, swRc, isOn ? 1f : 0f, accF, trkOff, FadeCol(Theme.OnAccent, 1f), FadeCol(Theme.Muted, 0.92f),
            accF, FadeCol(Theme.SurfaceContainerHigh, 1f), FadeCol(Theme.OutlineVariant, 0.95f));

        float textW = Math.Max(60f, swRc.X - r.X - padX - Dimensions.DpF(12f));
        DrawRowTitleSub(g, new RectangleF(r.X + padX, r.Y, textW, r.Height), title, sub);
    }

    void DrawActionCardRow(Graphics g, RectangleF r, bool first, bool last, float outerR, float innerR, IK icon, string title, string sub, int rowId)
    {
        hits.Add(new HitItem { Rect = r, Kind = HitRow, Id = rowId });
        Color fill = FadeCol(Theme.CardFill(false), 1f);
        if (IsPressed(HitRow, rowId)) fill = Blend(fill, Theme.Text, 0.10f);
        else if (IsHot(HitRow, rowId)) fill = Blend(fill, Theme.Text, 0.05f);
        M3Cards.DrawSegmentedItem(g, r, first, last, outerR, innerR, fill, 0f);

        float padX = Dimensions.DpF(16f);
        float icoSz = Dimensions.DpF(20f);
        Ico.Draw(g, icon, new RectangleF(r.X + padX, r.Y + (r.Height - icoSz) * 0.5f, icoSz, icoSz), FadeCol(Theme.Accent, 1f));

        float chevSz = Dimensions.DpF(16f);
        float chevX = r.Right - padX - chevSz;
        Ico.Draw(g, IK.ChevronRight, new RectangleF(chevX, r.Y + (r.Height - chevSz) * 0.5f, chevSz, chevSz), FadeCol(Theme.Muted, 0.85f));

        float textX = r.X + padX + icoSz + Dimensions.DpF(14f);
        float textW = Math.Max(60f, chevX - textX - Dimensions.DpF(8f));
        DrawRowTitleSub(g, new RectangleF(textX, r.Y, textW, r.Height), title, sub);
    }

    void DrawRowTitleSub(Graphics g, RectangleF textBox, string title, string sub)
    {
        Color tc = FadeCol(Theme.Text, 1f);
        if (string.IsNullOrEmpty(sub))
        {
            Txt.Draw(g, title, FRowTitle, tc, textBox, 0);
            return;
        }
        float tH = Dimensions.DpF(20f);
        float subH = Math.Min(textBox.Height - tH - Dimensions.DpF(4f), MeasureWrapHeight(g, sub, FRowSub, textBox.Width) + Dimensions.DpF(2f));
        float totalH = tH + Dimensions.DpF(2f) + subH;
        float top = textBox.Y + (textBox.Height - totalH) * 0.5f;
        Txt.Draw(g, title, FRowTitle, tc, new RectangleF(textBox.X, top, textBox.Width, tH), 0);
        DrawWrappedText(g, sub, FRowSub, FadeCol(Theme.Muted, 0.92f), new RectangleF(textBox.X, top + tH + Dimensions.DpF(2f), textBox.Width, subH + Dimensions.DpF(2f)));
    }

    void DrawPillButton(Graphics g, RectangleF r, string label, bool primary, IK trailingIcon, bool iconAfterText, int hitKind, int hitId)
    {
        hits.Add(new HitItem { Rect = r, Kind = hitKind, Id = hitId });
        Color baseFill = primary ? Theme.Accent : Theme.SecondaryContainer;
        Color fg = FadeCol(primary ? Theme.OnAccent : Theme.OnSecondaryContainer, 1f);
        Color fill = FadeCol(baseFill, 1f);
        if (IsPressed(hitKind, hitId)) fill = Blend(fill, fg, 0.14f);
        else if (IsHot(hitKind, hitId)) fill = Blend(fill, fg, 0.08f);

        using (SolidBrush fb = new SolidBrush(fill))
            Gfx.FillRoundF(g, r, r.Height * 0.5f, fb);

        float textW = Txt.Measure(label, FCta);
        if (trailingIcon != IK.None && iconAfterText)
        {
            float icoSz = Dimensions.DpF(18f);
            float gap = Dimensions.DpF(8f);
            float totalW = textW + gap + icoSz;
            float sx = r.X + (r.Width - totalW) * 0.5f;
            Txt.Draw(g, label, FCta, fg, new RectangleF(sx, r.Y, textW + 4f, r.Height), 0);
            Ico.Draw(g, trailingIcon, new RectangleF(sx + textW + gap, r.Y + (r.Height - icoSz) * 0.5f, icoSz, icoSz), fg);
        }
        else
        {
            Txt.Draw(g, label, FCta, fg, r, 1);
        }
    }

    static float MeasureWrapHeight(Graphics g, string text, Font f, float maxW)
    {
        if (string.IsNullOrEmpty(text) || maxW <= 8f) return 0f;
        using (StringFormat sf = new StringFormat())
        {
            sf.Trimming = StringTrimming.EllipsisWord;
            return g.MeasureString(text, f, new SizeF(maxW, 200f), sf).Height;
        }
    }

    static void DrawWrappedText(Graphics g, string text, Font f, Color col, RectangleF rc)
    {
        if (string.IsNullOrEmpty(text)) return;
        using (StringFormat sf = new StringFormat())
        using (SolidBrush sb = new SolidBrush(col))
        {
            sf.Trimming = StringTrimming.EllipsisWord;
            g.DrawString(text, f, sb, rc, sf);
        }
    }

    public static void Show(
        Form owner,
        Action onThemeChanged,
        Action onBrowserSignIn,
        Action onAddFolder,
        Func<bool> getLyricsOnline,
        Action<bool> setLyricsOnline,
        Action onCompleted = null,
        Func<bool> getRomanization = null,
        Action<bool> setRomanization = null)
    {
        if (owner == null || owner.IsDisposed) return;
        for (int i = 0; i < owner.Controls.Count; i++)
        {
            OnboardingDialog existing = owner.Controls[i] as OnboardingDialog;
            if (existing != null)
            {
                existing.BringToFront();
                existing.Focus();
                return;
            }
        }
        OnboardingDialog ov = new OnboardingDialog(onThemeChanged, onBrowserSignIn, onAddFolder,
            getLyricsOnline, setLyricsOnline, getRomanization, setRomanization, onCompleted);
        owner.Controls.Add(ov);
        ov.SetBounds(0, 0, owner.ClientSize.Width, owner.ClientSize.Height);
        ov.BringToFront();
        ov.Focus();
    }
}
