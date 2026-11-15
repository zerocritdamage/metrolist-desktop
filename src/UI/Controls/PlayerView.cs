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
//  Metrolist Full BottomSheetPlayer View (1:1 with video behavior)
//  - Normal Mode (00:01 - 00:11):
//    Centered "Now Playing" / "<Title>" header
//    -> Large Square Rounded-20px Album Art container
//    -> Bold Title & Artist + 2 White Split-Pill Buttons [ Share | Heart ]
//    -> Thick M3 Slider (14px track + 4x32px vertical white bar thumb + end dot)
//    -> 3-Button Transport Row: 64x58 dark pill [Prev] + Morphing White Pill/Squircle [▷ Play / ⏸ Pause] + 64x58 dark pill [Next]
//    -> Bottom Row: 5 Connected M3 Segmented Buttons [Queue, Moon/Sleep, Shuffle, Lyrics, Repeat] + White Circle [⋮ More]
//  - Lyrics Mode (00:24 - 00:26):
//    "Lyrics from Kugou" header + Synced Lyrics with Romaji subtitle
//    -> Compact song row (44x44 art + Title/Artist + [Fullscreen | ⋯] split buttons)
//    -> Thick M3 Slider + 3-Button Transport Row + Bottom 5-Button Segmented Row STAY VISIBLE!
//  - Built-in M3 Overlays (00:17, 00:28, 00:46):
//    1) Sleep Timer M3 Dialog Card (slider with ticks + Set as default + End of song + Reset/Cancel/OK)
//    2) Player More (⋮) Bottom Sheet (thick volume slider + 3 action tiles + 9 rounded action rows)
//    3) Tempo and Pitch M3 Dialog Card (- / x1.0 / + and - / 0 / + with Reset/OK)
//    4) Song Details M3 Dialog Card
// ===============================================================
class PlayerView : Control
{
    public Bitmap Art;
    public Color Tint = Color.FromArgb(40, 40, 40);
    public string Title = "", Artist = "", Album = "", VideoId = "", ChannelId = "";
    public List<KeyValuePair<string, string>> Artists;
    public int DurationSec = 0;
    public List<LyricLine> Lines = new List<LyricLine>();
    public bool Synced;
    public string Status = "";

    // Playback state synced from MainForm
    public bool IsPlaying;
    public bool IsLiked;
    public bool IsPinnedSpeedDial;
    public int DlState; // 0 = not downloaded, 1 = downloading, 2 = downloaded
    public bool ShuffleOn;
    public int RepeatMode; // 0 = Off, 1 = All, 2 = One
    public double Progress; // 0..1
    public string TimeCur = "0:00";
    public string TimeTot = "0:00";
    public int VolumePct = 80;
    public bool Muted;
    public string SleepTimerLabel = "";
    public bool ShowInlineLyrics = false;
    public bool FullscreenLyrics = false;

    // Actions wired to MainForm
    public Action CloseRequested;
    public Action<double> SeekRequested;
    public Action<double> ProgressCommitted; // 0..1
    public Action ArtistRequested;
    public Action<string, string> SpecificArtistRequested;
    public Action PlayPauseRequested;
    public Action PrevRequested;
    public Action NextRequested;
    public Action ShuffleRequested;
    public Action RepeatRequested;
    public Action LikeRequested;
    public Action ShareRequested;
    public Action QueueRequested;
    public Action<Point> MoreRequested;
    public Action<int> VolumeChanged;
    public Action MuteRequested;
    public Action EqRequested;
    public Action SystemEqRequested;
    public Action SpeedPitchRequested;
    public Action SleepTimerRequested;
    public Action<int, bool> SleepTimerCommitted;
    public Action TempoPitchChanged;
    public Action RadioRequested;
    public Action AddToPlaylistRequested;
    public Action PinSpeedDialRequested;
    public Action DownloadRequested;
    public Action ListenTogetherRequested;
    public Action TranslateToggled;

    Rectangle closeRect, headerAreaRect, artRect, titleRect, artistRect;
    List<ArtistHit> artistHits = new List<ArtistHit>();
    int hoverArtistIdx = -1;
    Rectangle splitLeftRect, splitRightRect;
    Rectangle sliderRect, timeCurRect, timeTotRect;
    Rectangle prevCircleRect, playPillRect, nextCircleRect;
    Rectangle queueOpenBtnRect, sleepBtnRect, shuffleBtnRect, lyricsBtnRect, repeatBtnRect, moreCircleRect;
    Rectangle lyricRect;

    // Transport button horizontal spring weights (1:1 with Player.kt lines 1544-1593)
    // Idle: 0.45 : 1.30 : 0.45
    // Play/Pause pressed: 0.35 : 1.90 : 0.35
    // Prev pressed: 0.65 : 1.10 : 0.45
    // Next pressed: 0.45 : 1.10 : 0.65
    float wPrevAnim = 0.45f, wPlayAnim = 1.30f, wNextAnim = 0.45f;
    int pressedTransportBtn = 0; // 0 = none, 1 = prev, 2 = play/pause, 3 = next
    int lastPressedTransportBtn = 0;
    DateTime transportPressHoldUntil = DateTime.MinValue;
    DateTime recentSeekHoldUntil = DateTime.MinValue;

    public bool IsDraggingSeek
    {
        get { return draggingSeek; }
    }

    public bool RecentSeekHold
    {
        get { return DateTime.Now < recentSeekHoldUntil; }
    }

    // Overlay modes: 0 = None, 1 = Sleep Timer Dialog, 2 = More Bottom Sheet, 3 = Tempo & Pitch Dialog, 4 = Song Details Dialog
    int overlayMode = 0;
    float sheetAnim = 0f;
    float modalAnim = 1f;
    int sheetScrollY = 0;
    int sheetScrollTarget = 0;
    int sheetMaxScrollY = 0;
    bool draggingSheetVol = false;
    bool draggingSheetHandle = false, hoverSheetHandle = false;
    int sheetDragStartY = 0;
    float sheetDragBaseAnim = 1f;
    Rectangle sheetRect, sheetVolRect, sheetHandleZone;
    Rectangle[] sheetQuickRects = new Rectangle[3];
    Rectangle[] sheetRowRects = new Rectangle[9];
    int hoverSheetItem = -1;

    // Sleep timer modal state (00:17 - 00:18)
    int sleepMinutesVal = 30;
    int defaultSleepMinutes = 30;
    bool draggingSleepSlider = false;
    Rectangle modalCardRect, sleepSliderRect, sleepDefaultBtnRect, sleepEndSongBtnRect, sleepResetBtnRect, sleepCancelBtnRect, sleepOkBtnRect;
    int hoverModalBtn = -1;

    // Tempo & Pitch modal state (00:46 - 00:49)
    Rectangle tpTempoMinusRect, tpTempoPlusRect, tpPitchMinusRect, tpPitchPlusRect, tpResetBtnRect, tpOkBtnRect;

    int hoverBtn = -1;
    bool draggingSeek;
    double dragSeekVal;
    float wavePhase;

    double pos;
    int cur = -1;
    float scrollY, userOffset;
    DateTime manualUntil = DateTime.MinValue;
    bool draggingLyrics, lyricDragMoved, hoverResync;
    int lyricDragStartY;
    float lyricDragStartOff;
    Rectangle resyncBtnRect = Rectangle.Empty;
    float[] hs = new float[0], ts = new float[0], th = new float[0], rh = new float[0];
    float totalH;
    int laidW = -1, ver, laidVer = -1;
    Bitmap bg;
    string bgKey = "";
    System.Windows.Forms.Timer anim;
    Stopwatch clock = Stopwatch.StartNew();
    double lastSec;

    static readonly Font HeaderNowFont = new Font("Segoe UI", 10f, FontStyle.Regular);
    static readonly Font HeaderMixFont = new Font("Segoe UI", 9f, FontStyle.Regular);
    static readonly Font LyProviderFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
    static readonly Font LyFont = new Font("Segoe UI", 15.5f, FontStyle.Regular);
    static readonly Font RomFont = new Font("Segoe UI", 10f, FontStyle.Regular);
    static readonly Font TransFont = new Font("Segoe UI Italic", 10f);
    static readonly Font ResyncFont = new Font("Segoe UI", 9.2f, FontStyle.Bold);
    static readonly Font TitleFont = new Font("Segoe UI", 14.5f, FontStyle.Regular);
    static readonly Font ArtistFont = new Font("Segoe UI", 10.5f, FontStyle.Regular);
    static readonly Font FooterTitleFont = new Font("Segoe UI", 12f, FontStyle.Regular);
    static readonly Font FooterArtistFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
    static readonly Font PlayPillFont = new Font("Segoe UI", 12f, FontStyle.Regular);
    static readonly Font TimeFont = new Font("Segoe UI", 8.2f, FontStyle.Regular);
    static readonly Font DialogTitleFont = new Font("Segoe UI", 14.5f, FontStyle.Regular);
    static readonly Font DialogValFont = new Font("Segoe UI", 11.5f, FontStyle.Regular);
    static readonly Font SheetItemTitleFont = new Font("Segoe UI", 10.5f, FontStyle.Regular);
    static readonly Font SheetItemSubFont = new Font("Segoe UI", 8.8f, FontStyle.Regular);

    public PlayerView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        anim = new System.Windows.Forms.Timer();
        anim.Interval = 4;
        anim.Tick += delegate { Step(); };
    }

    public bool HasActiveOverlay
    {
        get { return overlayMode != 0; }
    }

    public void CloseOverlay()
    {
        if (overlayMode == 2 && sheetAnim > 0.05f)
        {
            Anim.Run(Anim.K(this, "sheet"), sheetAnim, 0f, 200, Anim.InOut,
                delegate(float v) { sheetAnim = v; Invalidate(); },
                delegate { overlayMode = 0; sheetAnim = 0f; Invalidate(); });
        }
        else if ((overlayMode == 1 || overlayMode == 3 || overlayMode == 4) && modalAnim > 0.05f)
        {
            Anim.Run(Anim.K(this, "modal"), modalAnim, 0f, 160, Anim.InOut,
                delegate(float v) { modalAnim = v; Invalidate(); },
                delegate { overlayMode = 0; sheetAnim = 0f; modalAnim = 1f; Invalidate(); });
        }
        else if (overlayMode != 0)
        {
            overlayMode = 0;
            sheetAnim = 0f;
            modalAnim = 1f;
            Invalidate();
        }
    }

    public void OpenMoreSheet()
    {
        overlayMode = 2;
        sheetScrollY = 0;
        sheetScrollTarget = 0;
        sheetAnim = 0f;
        Anim.Run(Anim.K(this, "sheet"), 0f, 1f, 240, Anim.OutQuart,
            delegate(float v) { sheetAnim = v; Invalidate(); }, null);
    }

    public void OpenSleepTimerModal()
    {
        overlayMode = 1;
        sleepMinutesVal = defaultSleepMinutes;
        modalAnim = 0f;
        Anim.Run(Anim.K(this, "modal"), 0f, 1f, 190, Anim.OutQuart,
            delegate(float v) { modalAnim = v; Invalidate(); }, null);
    }

    public void OpenTempoPitchModal()
    {
        overlayMode = 3;
        sheetAnim = 1f;
        modalAnim = 0f;
        Anim.Run(Anim.K(this, "modal"), 0f, 1f, 190, Anim.OutQuart,
            delegate(float v) { modalAnim = v; Invalidate(); }, null);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        lastSec = clock.Elapsed.TotalSeconds;
        anim.Enabled = Visible;
        if (!Visible) overlayMode = 0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            anim.Dispose();
            if (bg != null) bg.Dispose();
        }
        base.Dispose(disposing);
    }

    public void SetLyrics(List<LyricLine> lines, bool synced, string status)
    {
        Lines = lines ?? new List<LyricLine>();
        Synced = synced;
        Status = status ?? "";
        ver++;
        cur = -1;
        scrollY = 0;
        userOffset = 0;
        manualUntil = DateTime.MinValue;
        draggingLyrics = false;
        lyricDragMoved = false;
        hoverResync = false;
        resyncBtnRect = Rectangle.Empty;
        Invalidate();
    }

    public void RomUpdated()
    {
        ver++;
        Invalidate();
    }

    public void ForceBgRefresh()
    {
        bgKey = "";
        Invalidate();
    }

    float Target()
    {
        if (!Synced) return 0f;
        float boxH = Math.Max(140f, lyricRect.Height);
        if (cur < 0 || cur >= ts.Length) return -(boxH * 0.25f);
        return ts[cur] + hs[cur] / 2f - boxH / 2f;
    }

    float LineY(int i)
    {
        if (Synced) return lyricRect.Y + 8f + ts[i] - scrollY - userOffset;
        return lyricRect.Y + 12f + ts[i] - userOffset;
    }

    bool IsLyricsLoading()
    {
        return Lines.Count == 0 && !string.IsNullOrEmpty(Status) &&
               (Status.IndexOf("Looking", StringComparison.OrdinalIgnoreCase) >= 0 ||
                Status.IndexOf("Loading", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    public void Tick(double position)
    {
        pos = position;
        if (!Visible) return;
        if (overlayMode == 0)
            Invalidate(new Rectangle(sliderRect.X - 8, sliderRect.Y - 12, sliderRect.Width + 16, 64));
        if (!Synced) return;
        int nc = -1;
        for (int i = 0; i < Lines.Count; i++)
        {
            if (Lines[i].T <= pos + 0.3) nc = i; else break;
        }
        if (!draggingLyrics && nc != cur)
        {
            cur = nc;
            if (ShowInlineLyrics) Invalidate(lyricRect);
        }
    }

    void Step()
    {
        double now = clock.Elapsed.TotalSeconds;
        float dt = Math.Min(0.05f, Math.Max(0.0005f, (float)(now - lastSec)));
        lastSec = now;
        if (!Visible) return;

        // Spring weight animation for Prev / Play-Pause / Next (1:1 with Player.kt lines 1544-1593)
        int activePress = pressedTransportBtn;
        if (activePress == 0 && DateTime.Now < transportPressHoldUntil)
            activePress = lastPressedTransportBtn;
        float targetPrev = activePress == 1 ? 0.65f : (activePress == 2 ? 0.35f : 0.45f);
        float targetPlay = activePress == 2 ? 1.90f : (activePress == 1 || activePress == 3 ? 1.10f : 1.30f);
        float targetNext = activePress == 3 ? 0.65f : (activePress == 2 ? 0.35f : 0.45f);
        float springStep = Math.Min(1f, dt * 18f);
        if (Math.Abs(wPrevAnim - targetPrev) > 0.003f ||
            Math.Abs(wPlayAnim - targetPlay) > 0.003f ||
            Math.Abs(wNextAnim - targetNext) > 0.003f)
        {
            wPrevAnim += (targetPrev - wPrevAnim) * springStep;
            wPlayAnim += (targetPlay - wPlayAnim) * springStep;
            wNextAnim += (targetNext - wNextAnim) * springStep;
            Invalidate(new Rectangle(0, playPillRect.Y - 4, Width, playPillRect.Height + 8));
        }
        else if (wPrevAnim != targetPrev || wPlayAnim != targetPlay || wNextAnim != targetNext)
        {
            wPrevAnim = targetPrev;
            wPlayAnim = targetPlay;
            wNextAnim = targetNext;
            Invalidate(new Rectangle(0, playPillRect.Y - 4, Width, playPillRect.Height + 8));
        }

        if (IsPlaying && (Theme.SliderStyle == 1 || Theme.SliderStyle == 2))
        {
            wavePhase += dt * 4.5f;
            if (wavePhase > 62.83f) wavePhase -= 62.83f;
            Invalidate(new Rectangle(sliderRect.X - 4, sliderRect.Y - 8, sliderRect.Width + 8, sliderRect.Height + 16));
        }

        if (ShowInlineLyrics && IsLyricsLoading() && !lyricRect.IsEmpty)
            Invalidate(lyricRect);

        if (!ShowInlineLyrics || !Synced || Lines.Count == 0 || ts.Length != Lines.Count) return;
        if (draggingLyrics || DateTime.Now <= manualUntil) return;
        bool changed = false;
        if (userOffset != 0f)
        {
            userOffset *= (float)Math.Exp(-dt * 9f);
            if (Math.Abs(userOffset) < 0.5f) userOffset = 0f;
            changed = true;
        }
        float d = Target() - scrollY;
        if (Math.Abs(d) > 0.3f) { scrollY += d * (1f - (float)Math.Exp(-dt * 9f)); changed = true; }
        else if (d != 0f) { scrollY = Target(); changed = true; }
        if (changed) Invalidate(lyricRect);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (overlayMode == 2)
        {
            sheetScrollTarget = Math.Max(0, Math.Min(sheetMaxScrollY, sheetScrollTarget - (int)(e.Delta * 0.65f)));
            Anim.Run(Anim.K(this, "shscr"), sheetScrollY, sheetScrollTarget, 210, Anim.OutQuart,
                delegate(float v) { sheetScrollY = (int)Math.Round(v); Invalidate(); }, null);
            base.OnMouseWheel(e);
            return;
        }
        if (overlayMode != 0)
        {
            base.OnMouseWheel(e);
            return;
        }
        if (ShowInlineLyrics && lyricRect.Contains(e.Location))
        {
            userOffset -= e.Delta * 0.5f;
            if (!Synced) userOffset = Math.Max(0f, Math.Min(userOffset, Math.Max(0f, totalH - lyricRect.Height + 80f)));
            manualUntil = DateTime.Now.AddSeconds(8);
            Invalidate(lyricRect);
        }
        else
        {
            if (VolumeChanged != null) VolumeChanged(Math.Max(0, Math.Min(100, VolumePct + (e.Delta > 0 ? 5 : -5))));
        }
        base.OnMouseWheel(e);
    }

    int HitButton(Point pt)
    {
        if (closeRect.Contains(pt) || (!ShowInlineLyrics && headerAreaRect.Contains(pt))) return 10;
        for (int i = 0; i < artistHits.Count; i++)
            if (artistHits[i].Rect.Contains(pt)) return 12;
        if (splitLeftRect.Contains(pt)) return ShowInlineLyrics ? 23 : 13;
        if (splitRightRect.Contains(pt)) return ShowInlineLyrics ? 14 : 15;
        if (!FullscreenLyrics || !ShowInlineLyrics)
        {
            if (prevCircleRect.Contains(pt)) return 16;
            if (playPillRect.Contains(pt)) return 17;
            if (nextCircleRect.Contains(pt)) return 18;
            if (queueOpenBtnRect.Contains(pt)) return 11;
            if (sleepBtnRect.Contains(pt)) return 2;
            if (shuffleBtnRect.Contains(pt)) return 19;
            if (lyricsBtnRect.Contains(pt)) return 22;
            if (repeatBtnRect.Contains(pt)) return 20;
            if (moreCircleRect.Contains(pt)) return 14;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (overlayMode == 1)
        {
            if (draggingSleepSlider)
            {
                double v = Math.Max(0.0, Math.Min(1.0, (e.X - sleepSliderRect.X) / (double)Math.Max(1, sleepSliderRect.Width)));
                sleepMinutesVal = Math.Max(5, (int)Math.Round((5 + v * 115) / 5.0) * 5);
                Invalidate();
                return;
            }
            int hm = -1;
            if (sleepDefaultBtnRect.Contains(e.Location)) hm = 1;
            else if (sleepEndSongBtnRect.Contains(e.Location)) hm = 2;
            else if (sleepResetBtnRect.Contains(e.Location)) hm = 3;
            else if (sleepCancelBtnRect.Contains(e.Location)) hm = 4;
            else if (sleepOkBtnRect.Contains(e.Location)) hm = 5;
            else if (sleepSliderRect.Contains(e.Location)) hm = 6;
            if (hm != hoverModalBtn) { hoverModalBtn = hm; Invalidate(); }
            Cursor = hm > 0 ? Cursors.Hand : Cursors.Default;
            return;
        }
        if (overlayMode == 2)
        {
            if (draggingSheetHandle)
            {
                int targetH = Math.Min(Height - 48, 536);
                int dy = e.Y - sheetDragStartY;
                sheetAnim = Math.Max(0f, Math.Min(1f, sheetDragBaseAnim - dy / (float)Math.Max(140, targetH)));
                Invalidate();
                return;
            }
            if (draggingSheetVol)
            {
                int nv = (int)Math.Round(Math.Max(0.0, Math.Min(1.0, (e.X - sheetVolRect.X) / (double)Math.Max(1, sheetVolRect.Width))) * 100);
                VolumePct = nv;
                if (VolumeChanged != null) VolumeChanged(nv);
                Invalidate();
                return;
            }
            bool hHandle = sheetHandleZone.Contains(e.Location);
            int hs = -1;
            if (sheetVolRect.Contains(e.Location)) hs = 100;
            for (int q = 0; q < 3; q++) if (sheetQuickRects[q].Contains(e.Location)) hs = 10 + q;
            for (int r = 0; r < 9; r++) if (sheetRowRects[r].Contains(e.Location)) hs = 20 + r;
            if (hs != hoverSheetItem || hHandle != hoverSheetHandle)
            {
                hoverSheetItem = hs;
                hoverSheetHandle = hHandle;
                Invalidate();
            }
            Cursor = hHandle ? Cursors.SizeNS : (hs >= 0 ? Cursors.Hand : Cursors.Default);
            return;
        }
        if (overlayMode == 3)
        {
            int hm = -1;
            if (tpTempoMinusRect.Contains(e.Location)) hm = 1;
            else if (tpTempoPlusRect.Contains(e.Location)) hm = 2;
            else if (tpPitchMinusRect.Contains(e.Location)) hm = 3;
            else if (tpPitchPlusRect.Contains(e.Location)) hm = 4;
            else if (tpResetBtnRect.Contains(e.Location)) hm = 5;
            else if (tpOkBtnRect.Contains(e.Location)) hm = 6;
            if (hm != hoverModalBtn) { hoverModalBtn = hm; Invalidate(); }
            Cursor = hm > 0 ? Cursors.Hand : Cursors.Default;
            return;
        }
        if (overlayMode == 4)
        {
            Cursor = sleepOkBtnRect.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
            return;
        }

        if (draggingSeek)
        {
            dragSeekVal = Math.Max(0.0, Math.Min(1.0, (e.X - sliderRect.X) / (double)Math.Max(1, sliderRect.Width)));
            if (DurationSec > 0)
                TimeCur = Util.Fmt((int)Math.Round(dragSeekVal * DurationSec));
            Invalidate();
            base.OnMouseMove(e);
            return;
        }
        if (draggingLyrics)
        {
            int dy = e.Y - lyricDragStartY;
            if (Math.Abs(dy) > 4) lyricDragMoved = true;
            if (lyricDragMoved)
            {
                userOffset = lyricDragStartOff - dy;
                if (!Synced)
                    userOffset = Math.Max(0f, Math.Min(userOffset, Math.Max(0f, totalH - lyricRect.Height + 80f)));
                manualUntil = DateTime.Now.AddSeconds(8);
                Invalidate(lyricRect);
            }
            base.OnMouseMove(e);
            return;
        }

        int hb = HitButton(e.Location);
        int ha = -1;
        for (int i = 0; i < artistHits.Count; i++)
        {
            if (artistHits[i].Rect.Contains(e.Location)) { ha = i; break; }
        }
        bool hr = ShowInlineLyrics && Synced && Math.Abs(userOffset) > 4f && !resyncBtnRect.IsEmpty && resyncBtnRect.Contains(e.Location);
        if (hb != hoverBtn || ha != hoverArtistIdx || hr != hoverResync)
        {
            hoverBtn = hb;
            hoverArtistIdx = ha;
            hoverResync = hr;
            Invalidate();
        }

        bool overInteractive = hb >= 0 || ha >= 0 || hr || sliderRect.Contains(e.Location) || artRect.Contains(e.Location) ||
                               (ShowInlineLyrics && lyricRect.Contains(e.Location) && Lines.Count > 0);
        Cursor = overInteractive ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            base.OnMouseDown(e);
            return;
        }

        // 1. Sleep Timer M3 Modal (00:17 - 00:18)
        if (overlayMode == 1)
        {
            if (!modalCardRect.Contains(e.Location))
            {
                CloseOverlay();
                return;
            }
            if (sleepSliderRect.Contains(e.Location))
            {
                draggingSleepSlider = true;
                Capture = true;
                double v = Math.Max(0.0, Math.Min(1.0, (e.X - sleepSliderRect.X) / (double)Math.Max(1, sleepSliderRect.Width)));
                sleepMinutesVal = Math.Max(5, (int)Math.Round((5 + v * 115) / 5.0) * 5);
                Invalidate();
                return;
            }
            if (sleepDefaultBtnRect.Contains(e.Location))
            {
                defaultSleepMinutes = sleepMinutesVal;
                Invalidate();
                return;
            }
            if (sleepEndSongBtnRect.Contains(e.Location))
            {
                if (SleepTimerCommitted != null) SleepTimerCommitted(0, true);
                CloseOverlay();
                return;
            }
            if (sleepResetBtnRect.Contains(e.Location))
            {
                sleepMinutesVal = 30;
                if (SleepTimerCommitted != null) SleepTimerCommitted(0, false);
                CloseOverlay();
                return;
            }
            if (sleepCancelBtnRect.Contains(e.Location))
            {
                CloseOverlay();
                return;
            }
            if (sleepOkBtnRect.Contains(e.Location))
            {
                if (SleepTimerCommitted != null) SleepTimerCommitted(sleepMinutesVal, false);
                CloseOverlay();
                return;
            }
            return;
        }

        // 2. Player More (⋮) Bottom Sheet (00:28 - 00:30, 00:36 - 00:50)
        if (overlayMode == 2)
        {
            if (!sheetRect.Contains(e.Location))
            {
                CloseOverlay();
                return;
            }
            if (sheetHandleZone.Contains(e.Location))
            {
                draggingSheetHandle = true;
                sheetDragStartY = e.Y;
                sheetDragBaseAnim = sheetAnim;
                Capture = true;
                Anim.Cancel(Anim.K(this, "sheet"));
                return;
            }
            if (sheetVolRect.Contains(e.Location))
            {
                draggingSheetVol = true;
                Capture = true;
                int nv = (int)Math.Round(Math.Max(0.0, Math.Min(1.0, (e.X - sheetVolRect.X) / (double)Math.Max(1, sheetVolRect.Width))) * 100);
                VolumePct = nv;
                if (VolumeChanged != null) VolumeChanged(nv);
                Invalidate();
                return;
            }
            // Quick actions: 0 = Start radio, 1 = Add to playlist, 2 = Copy link
            if (sheetQuickRects[0].Contains(e.Location))
            {
                CloseOverlay();
                if (RadioRequested != null) RadioRequested();
                return;
            }
            if (sheetQuickRects[1].Contains(e.Location))
            {
                CloseOverlay();
                if (AddToPlaylistRequested != null) AddToPlaylistRequested();
                return;
            }
            if (sheetQuickRects[2].Contains(e.Location))
            {
                CloseOverlay();
                if (ShareRequested != null) ShareRequested();
                return;
            }
            // 9 action rows:
            // 0: View artist, 1: Add to library, 2: Pin to speed dial, 3: Download,
            // 4: Listen Together, 5: Details, 6: Equalizer, 7: System equalizer, 8: Advanced
            if (sheetRowRects[0].Contains(e.Location))
            {
                CloseOverlay();
                if (ArtistRequested != null) ArtistRequested();
                return;
            }
            if (sheetRowRects[1].Contains(e.Location))
            {
                if (LikeRequested != null) LikeRequested();
                Invalidate();
                return;
            }
            if (sheetRowRects[2].Contains(e.Location))
            {
                IsPinnedSpeedDial = !IsPinnedSpeedDial;
                if (PinSpeedDialRequested != null) PinSpeedDialRequested();
                Invalidate();
                return;
            }
            if (sheetRowRects[3].Contains(e.Location))
            {
                if (DownloadRequested != null) DownloadRequested();
                Invalidate();
                return;
            }
            if (sheetRowRects[4].Contains(e.Location))
            {
                CloseOverlay();
                if (ListenTogetherRequested != null) ListenTogetherRequested();
                return;
            }
            if (sheetRowRects[5].Contains(e.Location))
            {
                overlayMode = 4;
                modalAnim = 0f;
                Anim.Run(Anim.K(this, "modal"), 0f, 1f, 190, Anim.OutQuart,
                    delegate(float v) { modalAnim = v; Invalidate(); }, null);
                return;
            }
            if (sheetRowRects[6].Contains(e.Location))
            {
                CloseOverlay();
                if (EqRequested != null) EqRequested();
                return;
            }
            if (sheetRowRects[7].Contains(e.Location))
            {
                CloseOverlay();
                if (SystemEqRequested != null) SystemEqRequested();
                else
                {
                    try { Process.Start("mmsys.cpl"); } catch { }
                }
                return;
            }
            if (sheetRowRects[8].Contains(e.Location))
            {
                OpenTempoPitchModal();
                return;
            }
            return;
        }

        // 3. Tempo and Pitch M3 Modal (00:46 - 00:49)
        if (overlayMode == 3)
        {
            if (!modalCardRect.Contains(e.Location))
            {
                overlayMode = 2;
                Invalidate();
                return;
            }
            if (tpTempoMinusRect.Contains(e.Location))
            {
                MpvPlayer.PlaybackSpeed = Math.Max(0.25, Math.Round((MpvPlayer.PlaybackSpeed - 0.05) * 20.0) / 20.0);
                if (TempoPitchChanged != null) TempoPitchChanged();
                Invalidate();
                return;
            }
            if (tpTempoPlusRect.Contains(e.Location))
            {
                MpvPlayer.PlaybackSpeed = Math.Min(2.0, Math.Round((MpvPlayer.PlaybackSpeed + 0.05) * 20.0) / 20.0);
                if (TempoPitchChanged != null) TempoPitchChanged();
                Invalidate();
                return;
            }
            if (tpPitchMinusRect.Contains(e.Location))
            {
                MpvPlayer.PitchSemitones = Math.Max(-12, MpvPlayer.PitchSemitones - 1);
                if (TempoPitchChanged != null) TempoPitchChanged();
                Invalidate();
                return;
            }
            if (tpPitchPlusRect.Contains(e.Location))
            {
                MpvPlayer.PitchSemitones = Math.Min(12, MpvPlayer.PitchSemitones + 1);
                if (TempoPitchChanged != null) TempoPitchChanged();
                Invalidate();
                return;
            }
            if (tpResetBtnRect.Contains(e.Location))
            {
                MpvPlayer.PlaybackSpeed = 1.0;
                MpvPlayer.PitchSemitones = 0;
                if (TempoPitchChanged != null) TempoPitchChanged();
                Invalidate();
                return;
            }
            if (tpOkBtnRect.Contains(e.Location))
            {
                overlayMode = 2;
                Invalidate();
                return;
            }
            return;
        }

        // 4. Song Details M3 Modal
        if (overlayMode == 4)
        {
            if (!modalCardRect.Contains(e.Location) || sleepOkBtnRect.Contains(e.Location))
            {
                overlayMode = 2;
                Invalidate();
            }
            return;
        }

        // Normal Player Controls
        if (sliderRect.Contains(e.Location))
        {
            draggingSeek = true;
            Capture = true;
            dragSeekVal = Math.Max(0.0, Math.Min(1.0, (e.X - sliderRect.X) / (double)Math.Max(1, sliderRect.Width)));
            if (DurationSec > 0)
                TimeCur = Util.Fmt((int)Math.Round(dragSeekVal * DurationSec));
            Invalidate();
            base.OnMouseDown(e);
            return;
        }

        int hb = HitButton(e.Location);
        if (hb == 16)
        {
            pressedTransportBtn = 1;
            lastPressedTransportBtn = 1;
            transportPressHoldUntil = DateTime.Now.AddMilliseconds(160);
            Invalidate();
            if (PrevRequested != null) PrevRequested();
        }
        else if (hb == 17)
        {
            pressedTransportBtn = 2;
            lastPressedTransportBtn = 2;
            transportPressHoldUntil = DateTime.Now.AddMilliseconds(160);
            Invalidate();
            if (PlayPauseRequested != null) PlayPauseRequested();
        }
        else if (hb == 18)
        {
            pressedTransportBtn = 3;
            lastPressedTransportBtn = 3;
            transportPressHoldUntil = DateTime.Now.AddMilliseconds(160);
            Invalidate();
            if (NextRequested != null) NextRequested();
        }
        else if (hb == 10 && CloseRequested != null) CloseRequested();
        else if (hb == 11 && QueueRequested != null) QueueRequested();
        else if (hb == 22)
        {
            ShowInlineLyrics = !ShowInlineLyrics;
            FullscreenLyrics = false;
            Invalidate();
        }
        else if (hb == 23)
        {
            FullscreenLyrics = !FullscreenLyrics;
            Invalidate();
        }
        else if (hb == 12)
        {
            for (int i = 0; i < artistHits.Count; i++)
            {
                if (artistHits[i].Rect.Contains(e.Location))
                {
                    if (SpecificArtistRequested != null) SpecificArtistRequested(artistHits[i].Name, artistHits[i].BrowseId);
                    else if (ArtistRequested != null) ArtistRequested();
                    return;
                }
            }
            if (ArtistRequested != null) ArtistRequested();
        }
        else if (hb == 13)
        {
            if (ShareRequested != null) ShareRequested();
            else if (RadioRequested != null) RadioRequested();
        }
        else if (hb == 14)
        {
            OpenMoreSheet();
        }
        else if (hb == 15 && LikeRequested != null) LikeRequested();
        else if (hb == 19 && ShuffleRequested != null) ShuffleRequested();
        else if (hb == 20 && RepeatRequested != null) RepeatRequested();
        else if (hb == 2)
        {
            OpenSleepTimerModal();
        }
        else if (ShowInlineLyrics && artRect.Contains(e.Location))
        {
            ShowInlineLyrics = false;
            FullscreenLyrics = false;
            Invalidate();
        }
        else if (ShowInlineLyrics && Synced && Math.Abs(userOffset) > 4f && !resyncBtnRect.IsEmpty && resyncBtnRect.Contains(e.Location))
        {
            userOffset = 0f;
            manualUntil = DateTime.MinValue;
            hoverResync = false;
            resyncBtnRect = Rectangle.Empty;
            Invalidate(lyricRect);
        }
        else if (ShowInlineLyrics && lyricRect.Contains(e.Location) && Lines.Count > 0)
        {
            draggingLyrics = true;
            lyricDragStartY = e.Y;
            lyricDragStartOff = userOffset;
            lyricDragMoved = false;
            Capture = true;
        }
        else if (!ShowInlineLyrics && artRect.Contains(e.Location))
        {
            ShowInlineLyrics = true;
            FullscreenLyrics = false;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (pressedTransportBtn != 0)
        {
            pressedTransportBtn = 0;
            Invalidate();
        }
        if (draggingSleepSlider)
        {
            draggingSleepSlider = false;
            Capture = false;
            Invalidate();
            base.OnMouseUp(e);
            return;
        }
        if (draggingSheetHandle)
        {
            draggingSheetHandle = false;
            Capture = false;
            bool shouldClose = sheetAnim < 0.78f || (e.Y - sheetDragStartY) > 72;
            if (shouldClose)
            {
                CloseOverlay();
            }
            else
            {
                Anim.Run(Anim.K(this, "sheet"), sheetAnim, 1f, 200, Anim.OutQuart,
                    delegate(float v) { sheetAnim = v; Invalidate(); }, null);
            }
            base.OnMouseUp(e);
            return;
        }
        if (draggingSheetVol)
        {
            draggingSheetVol = false;
            Capture = false;
            Invalidate();
            base.OnMouseUp(e);
            return;
        }
        if (draggingLyrics)
        {
            draggingLyrics = false;
            Capture = false;
            if (lyricDragMoved)
            {
                manualUntil = DateTime.Now.AddSeconds(8);
                Invalidate(lyricRect);
            }
            else if (Synced && ts.Length == Lines.Count)
            {
                for (int i = 0; i < Lines.Count; i++)
                {
                    float y = LineY(i);
                    if (e.Y >= y && e.Y < y + hs[i])
                    {
                        if (SeekRequested != null && Lines[i].T >= 0)
                        {
                            userOffset = 0f;
                            manualUntil = DateTime.MinValue;
                            recentSeekHoldUntil = DateTime.Now.AddMilliseconds(600);
                            if (DurationSec > 0) Progress = Math.Max(0.0, Math.Min(1.0, Lines[i].T / DurationSec));
                            SeekRequested(Lines[i].T);
                        }
                        break;
                    }
                }
            }
            base.OnMouseUp(e);
            return;
        }
        if (draggingSeek)
        {
            draggingSeek = false;
            Capture = false;
            Progress = dragSeekVal;
            if (DurationSec > 0)
                TimeCur = Util.Fmt((int)Math.Round(dragSeekVal * DurationSec));
            recentSeekHoldUntil = DateTime.Now.AddMilliseconds(600);
            if (ProgressCommitted != null) ProgressCommitted(dragSeekVal);
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    void ComputeRects()
    {
        int colW = Math.Max(268, Math.Min(300, Width - 52));
        int padX = (Width - colW) / 2;

        closeRect = new Rectangle(12, 10, 34, 34);

        // Shared bottom layout for both Normal Mode and Lyrics Mode with cleaner, compact proportions (00:01 - 00:27 in video!)
        int artSize = Math.Min(colW, 240);
        int totalContentH = 40 + artSize + 36 + 38 + 50 + 34; // ~438px
        int availSpace = Math.Max(48, Height - totalContentH);

        int topMargin = Math.Max(10, (int)(availSpace * 0.09f));
        int gapArt    = Math.Max(12, (int)(availSpace * 0.16f));
        int gapTitle  = Math.Max(14, (int)(availSpace * 0.18f));
        int gapSlider = Math.Max(12, (int)(availSpace * 0.14f));
        int gapTrans  = Math.Max(14, (int)(availSpace * 0.17f));
        int gapBottom = Math.Max(14, (int)(availSpace * 0.16f));

        headerAreaRect = new Rectangle(padX, topMargin, colW, 40);

        int artX = (Width - artSize) / 2;
        int artY = headerAreaRect.Bottom + gapArt;

        int infoY = artY + artSize + gapTitle;
        int splitBtnW = 36, splitBtnH = 34, splitGap = 4;
        int splitTotalW = splitBtnW * 2 + splitGap;

        int slY = infoY + splitBtnH + gapSlider;
        sliderRect = new Rectangle(padX, slY - 4, colW, 28);
        timeCurRect = new Rectangle(padX, slY + 21, 60, 15);
        timeTotRect = new Rectangle(padX + colW - 60, slY + 21, 60, 15);

        List<KeyValuePair<string, string>> splitA = Track.SplitArtists(Artist, Artists, ChannelId);
        float aEndX = 0f;
        if (!ShowInlineLyrics)
        {
            artRect = new Rectangle(artX, artY, artSize, artSize);
            lyricRect = Rectangle.Empty;

            int textW = Math.Max(80, colW - splitTotalW - 12);
            titleRect = new Rectangle(padX, infoY - 1, textW, 22);
            artistRect = new Rectangle(padX, infoY + 20, textW, 20);
            artistHits = Txt.LayoutArtists(splitA, ArtistFont, artistRect.X, artistRect.Y, textW, 20f, false, out aEndX);

            int sx = padX + colW - splitTotalW;
            splitLeftRect = new Rectangle(sx, infoY + 2, splitBtnW, splitBtnH);
            splitRightRect = new Rectangle(sx + splitBtnW + splitGap, infoY + 2, splitBtnW, splitBtnH);
        }
        else if (!FullscreenLyrics)
        {
            // 1:1 with 00:24 - 00:26 in video:
            // Upper lyrics area + compact song row at infoY + slider + transport row + bottom 5 buttons all visible!
            lyricRect = new Rectangle(14, 14, Width - 28, Math.Max(140, infoY - 24));
            artRect = new Rectangle(padX, infoY - 1, 40, 40);

            int sx = padX + colW - splitTotalW;
            splitLeftRect = new Rectangle(sx, infoY + 2, splitBtnW, splitBtnH);
            splitRightRect = new Rectangle(sx + splitBtnW + splitGap, infoY + 2, splitBtnW, splitBtnH);

            int tx = artRect.Right + 10;
            int textW = Math.Max(70, sx - tx - 8);
            titleRect = new Rectangle(tx, infoY, textW, 20);
            artistRect = new Rectangle(tx, infoY + 20, textW, 18);
            artistHits = Txt.LayoutArtists(splitA, FooterArtistFont, artistRect.X, artistRect.Y, textW, 18f, false, out aEndX);
        }
        else
        {
            // Expanded fullscreen lyrics mode when clicking [Fullscreen] icon in lyrics mode
            int footerH = 136;
            lyricRect = new Rectangle(14, 16, Width - 28, Math.Max(180, Height - footerH - 24));
            int fy = Height - footerH + 6;
            artRect = new Rectangle(padX, fy, 42, 42);

            int sx = padX + colW - splitTotalW;
            splitLeftRect = new Rectangle(sx, fy + 4, splitBtnW, splitBtnH);
            splitRightRect = new Rectangle(sx + splitBtnW + splitGap, fy + 4, splitBtnW, splitBtnH);

            int tx = artRect.Right + 10;
            int textW = Math.Max(70, sx - tx - 8);
            titleRect = new Rectangle(tx, fy + 2, textW, 20);
            artistRect = new Rectangle(tx, fy + 22, textW, 18);
            artistHits = Txt.LayoutArtists(splitA, FooterArtistFont, artistRect.X, artistRect.Y, textW, 18f, false, out aEndX);

            int fSlY = fy + 54;
            sliderRect = new Rectangle(padX, fSlY, colW, 28);
            timeCurRect = new Rectangle(padX, fSlY + 25, 68, 16);
            timeTotRect = new Rectangle(padX + colW - 68, fSlY + 25, 68, 16);
        }

        if (!ShowInlineLyrics || !FullscreenLyrics)
        {
            // 3-Button Transport Row with dynamic spring weights (Player.kt lines 1544-1708)
            int trY = timeCurRect.Bottom + gapTrans;
            int trH = 50;
            int centerGap = 10;
            int availTrW = Math.Max(120, colW - centerGap * 2);
            float sumW = Math.Max(0.1f, wPrevAnim + wPlayAnim + wNextAnim);
            int prevW = Math.Max(42, (int)Math.Round(availTrW * (wPrevAnim / sumW)));
            int nextW = Math.Max(42, (int)Math.Round(availTrW * (wNextAnim / sumW)));
            int playW = Math.Max(64, availTrW - prevW - nextW);

            prevCircleRect = new Rectangle(padX, trY, prevW, trH);
            playPillRect = new Rectangle(prevCircleRect.Right + centerGap, trY, playW, trH);
            nextCircleRect = new Rectangle(playPillRect.Right + centerGap, trY, nextW, trH);

            // Bottom Row: 5 Connected M3 Segmented Buttons on left + 1 White Circle More button on right
            int botY = trY + trH + gapBottom;
            int btnW = 34, btnH = 34, btnGap = 4;
            int bx = padX;
            queueOpenBtnRect = new Rectangle(bx, botY, btnW, btnH); bx += btnW + btnGap;
            sleepBtnRect = new Rectangle(bx, botY, btnW, btnH); bx += btnW + btnGap;
            shuffleBtnRect = new Rectangle(bx, botY, btnW, btnH); bx += btnW + btnGap;
            lyricsBtnRect = new Rectangle(bx, botY, btnW, btnH); bx += btnW + btnGap;
            repeatBtnRect = new Rectangle(bx, botY, btnW, btnH);

            moreCircleRect = new Rectangle(padX + colW - 34, botY, 34, 34);
        }
        else
        {
            prevCircleRect = Rectangle.Empty;
            playPillRect = Rectangle.Empty;
            nextCircleRect = Rectangle.Empty;
            queueOpenBtnRect = Rectangle.Empty;
            sleepBtnRect = Rectangle.Empty;
            shuffleBtnRect = Rectangle.Empty;
            lyricsBtnRect = Rectangle.Empty;
            repeatBtnRect = Rectangle.Empty;
            moreCircleRect = Rectangle.Empty;
        }
    }

    static GraphicsPath AsymRound(Rectangle r, int rLeft, int rRight)
    {
        GraphicsPath p = new GraphicsPath();
        int dL = Math.Max(2, Math.Min(rLeft * 2, Math.Min(r.Width, r.Height)));
        int dR = Math.Max(2, Math.Min(rRight * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, dL, dL, 180, 90);
        p.AddArc(r.Right - dR, r.Y, dR, dR, 270, 90);
        p.AddArc(r.Right - dR, r.Bottom - dR, dR, dR, 0, 90);
        p.AddArc(r.X, r.Bottom - dL, dL, dL, 90, 90);
        p.CloseFigure();
        return p;
    }

    void EnsureBg()
    {
        Color solidBg = Theme.PureBlack ? Color.FromArgb(12, 13, 17) : Theme.Surface;
        string key = Width + "x" + Height + "|" + solidBg.ToArgb() + "|" + ShowInlineLyrics;
        if (bg != null && key == bgKey) return;
        if (bg == null || bg.Width != Width || bg.Height != Height)
        {
            if (bg != null) bg.Dispose();
            bg = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppPArgb);
        }
        bgKey = key;
        using (Graphics g = Graphics.FromImage(bg))
        {
            g.Clear(solidBg);
        }
    }

    bool RomVisible(int i) { return !string.IsNullOrEmpty(Lines[i].Rom); }
    bool TransVisible(int i) { return IntegrationsService.TranslateLyricsEnabled && !string.IsNullOrEmpty(Lines[i].Trans); }

    void LayoutLines(Graphics g)
    {
        if (laidW == lyricRect.Width && laidVer == ver) return;
        laidW = lyricRect.Width;
        laidVer = ver;
        int n = Lines.Count;
        hs = new float[n];
        ts = new float[n];
        th = new float[n];
        rh = new float[n];
        float y = 0;
        for (int i = 0; i < n; i++)
        {
            SizeF sz = g.MeasureString(Lines[i].Text, LyFont, Math.Max(50, lyricRect.Width - 28));
            th[i] = sz.Height;
            float h = sz.Height + 18f;
            if (RomVisible(i))
            {
                float rHeight = g.MeasureString(Lines[i].Rom, RomFont, Math.Max(50, lyricRect.Width - 28)).Height + 4f;
                rh[i] = rHeight;
                h += rHeight;
            }
            else rh[i] = 0f;
            if (TransVisible(i))
            {
                h += g.MeasureString(Lines[i].Trans, TransFont, Math.Max(50, lyricRect.Width - 28)).Height + 4f;
            }
            hs[i] = h;
            ts[i] = y;
            y += h;
        }
        totalH = y;
    }

    // Exact 1:1 Metrolist Thick M3 Slider: continuous single track + thumb "I" on top with background outer outline
    void DrawM3ThickSlider(Graphics g, Rectangle r, double val, Color actCol, Color bgCutout, bool showTicks)
    {
        float cy = r.Y + r.Height / 2f;
        int trackH = 10;
        int trackRad = trackH / 2;
        int x0 = r.X;
        int x1 = r.Right;
        float w = Math.Max(1f, x1 - x0);
        float clampedVal = (float)Math.Max(0.0, Math.Min(1.0, val));
        float px = x0 + clampedVal * w;

        Color inactCol = Color.FromArgb(46, 48, 60);

        // 1. Continuous single rounded track (no split / "chasing" inner rounded ends!)
        Rectangle fullTrackRect = new Rectangle(x0, (int)Math.Round(cy - trackH / 2f), Math.Max(8, x1 - x0), trackH);
        using (GraphicsPath fullTrackPath = Gfx.Round(fullTrackRect, trackRad))
        {
            using (SolidBrush ib = new SolidBrush(inactCol))
                g.FillPath(ib, fullTrackPath);

            // 2. Active filled portion clipped cleanly inside the continuous track
            int actFillW = (int)Math.Round(px - x0);
            if (actFillW > 0)
            {
                GraphicsState gs = g.Save();
                g.SetClip(fullTrackPath, CombineMode.Intersect);
                g.SetClip(new Rectangle(x0, fullTrackRect.Y - 2, actFillW, trackH + 4), CombineMode.Intersect);
                using (SolidBrush ab = new SolidBrush(actCol))
                    g.FillRectangle(ab, x0, fullTrackRect.Y - 2, actFillW, trackH + 4);
                g.Restore(gs);
            }
        }

        // 3. Ticks or right-end stop indicator dot on inactive portion
        if (showTicks)
        {
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(150, 180, 190, 215)))
            {
                int steps = 23;
                for (int s = 0; s <= steps; s++)
                {
                    float tx = x0 + 6f + (w - 12f) * (s / (float)steps);
                    if (Math.Abs(tx - px) > 7f)
                        g.FillEllipse(tb, tx - 1.5f, cy - 1.5f, 3f, 3f);
                }
            }
        }
        else if (x1 - px > 10f)
        {
            using (SolidBrush db = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
                g.FillEllipse(db, new RectangleF(x1 - 7.5f, cy - 1.75f, 3.5f, 3.5f));
        }

        // 4. Vertical bar thumb "I" drawn ON TOP OF the track with an outer outline of bgCutout (whitespace separation)
        float thumbW = 4f;
        float thumbH = 22f;
        float outlinePadX = 4f;
        float outlinePadY = 3f;
        Rectangle outerOutlineRect = new Rectangle(
            (int)Math.Round(px - thumbW / 2f - outlinePadX),
            (int)Math.Round(cy - thumbH / 2f - outlinePadY),
            (int)Math.Round(thumbW + outlinePadX * 2f),
            (int)Math.Round(thumbH + outlinePadY * 2f));
        using (GraphicsPath outP = Gfx.Round(outerOutlineRect, 5))
        using (SolidBrush outB = new SolidBrush(bgCutout))
            g.FillPath(outB, outP);

        Rectangle thumbRect = new Rectangle(
            (int)Math.Round(px - thumbW / 2f),
            (int)Math.Round(cy - thumbH / 2f),
            (int)thumbW,
            (int)thumbH);
        using (GraphicsPath thP = Gfx.Round(thumbRect, 2))
        using (SolidBrush thB = new SolidBrush(actCol))
            g.FillPath(thB, thP);
    }

    void DrawOutlinedActionBtn(Graphics g, Rectangle r, IK icon, bool active, bool hot, int posKind)
    {
        Color fill = active
            ? Color.White
            : (hot ? Color.FromArgb(38, 40, 52) : Color.FromArgb(22, 23, 30));
        Color fg = active ? Color.Black : (hot ? Color.White : Color.FromArgb(220, 224, 236));
        Color borderCol = active ? Color.White : Color.FromArgb(56, 58, 72);

        int rL = posKind == 0 ? 17 : 4;
        int rR = posKind == 2 ? 17 : 4;
        using (GraphicsPath p = AsymRound(r, rL, rR))
        {
            using (SolidBrush b = new SolidBrush(fill))
                g.FillPath(b, p);
            using (Pen bp = new Pen(borderCol, 1.15f))
                g.DrawPath(bp, p);
        }

        Ico.Draw(g, icon, new RectangleF(r.X + (r.Width - 17) / 2f, r.Y + (r.Height - 17) / 2f, 17, 17), fg);
    }

    // Clean synced lyrics view + Material 3 expressive loading indicator
    void DrawLyricsBox(Graphics g)
    {
        if (Lines.Count == 0)
        {
            resyncBtnRect = Rectangle.Empty;
            if (IsLyricsLoading())
            {
                float cx = lyricRect.X + lyricRect.Width / 2f;
                float cy = lyricRect.Y + lyricRect.Height / 2f - 14f;

                // Material 3 Expressive LoadingIndicator (#1 Uncontained morphing shape sequence)
                Gfx.DrawM3LoadingIndicator(g, cx, cy, 22f, clock.ElapsedMilliseconds / 1000.0, Color.FromArgb(196, 198, 255));

                Txt.Draw(g, Status, LyProviderFont, Color.FromArgb(165, 170, 190),
                         new RectangleF(lyricRect.X, cy + 34f, lyricRect.Width, 22f), 1);
                return;
            }

            string msg = string.IsNullOrEmpty(Status) ? "Lyrics not found" : Status;
            Txt.Draw(g, msg, LyFont, Color.FromArgb(110, 114, 128), lyricRect, 1);
            return;
        }

        LayoutLines(g);
        GraphicsState gs = g.Save();
        g.SetClip(lyricRect, CombineMode.Intersect);

        using (StringFormat sf = new StringFormat())
        {
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Near;

            for (int i = 0; i < Lines.Count; i++)
            {
                float y = LineY(i);
                if (y + hs[i] < lyricRect.Y + 18 || y > lyricRect.Bottom) continue;

                bool isActive = Synced && i == cur;
                int dist = Synced && cur >= 0 ? Math.Abs(i - cur) : 1;
                int inactAlpha = Math.Max(35, 115 - dist * 22);
                Color lineCol = isActive
                    ? Color.FromArgb(230, 236, 248)
                    : (!Synced ? Color.FromArgb(215, 218, 230) : Color.FromArgb(inactAlpha, 180, 186, 204));

                using (SolidBrush b = new SolidBrush(lineCol))
                    g.DrawString(Lines[i].Text, LyFont, b, new RectangleF(lyricRect.X + 8, y, lyricRect.Width - 16, th[i] + 6), sf);

                float subY = y + th[i] + 1;
                if (RomVisible(i))
                {
                    Color romCol = isActive ? Color.FromArgb(190, 205, 225) : Color.FromArgb(Math.Max(28, inactAlpha - 15), 160, 166, 184);
                    using (SolidBrush rb = new SolidBrush(romCol))
                        g.DrawString(Lines[i].Rom, RomFont, rb, new RectangleF(lyricRect.X + 8, subY, lyricRect.Width - 16, rh[i] + 4), sf);
                    subY += rh[i];
                }
                if (TransVisible(i))
                {
                    Color trCol = isActive ? Color.White : Color.FromArgb(Math.Max(30, inactAlpha), 160, 166, 184);
                    using (SolidBrush tb = new SolidBrush(trCol))
                        g.DrawString(Lines[i].Trans, TransFont, tb, new RectangleF(lyricRect.X + 8, subY, lyricRect.Width - 16, hs[i] - (subY - y)), sf);
                }
            }
        }
        g.Restore(gs);

        if (Synced && Lines.Count > 0 && Math.Abs(userOffset) > 4f)
        {
            int bw = 100, bh = 30;
            resyncBtnRect = new Rectangle(lyricRect.X + (lyricRect.Width - bw) / 2, lyricRect.Bottom - bh - 10, bw, bh);
            Color pillBg = hoverResync ? Color.FromArgb(245, 58, 56, 76) : Color.FromArgb(232, 38, 37, 52);
            Color accCol = Color.FromArgb(196, 198, 255);
            Color pillBd = Color.FromArgb(145, accCol.R, accCol.G, accCol.B);
            using (GraphicsPath rp = Gfx.Round(resyncBtnRect, bh / 2))
            using (SolidBrush rb = new SolidBrush(pillBg))
            using (Pen rpen = new Pen(pillBd, 1.15f))
            {
                g.FillPath(rb, rp);
                g.DrawPath(rpen, rp);
            }
            Ico.Draw(g, IK.Cached, new RectangleF(resyncBtnRect.X + 12f, resyncBtnRect.Y + 8f, 14f, 14f), accCol);
            Txt.Draw(g, "Re-sync", ResyncFont, Color.FromArgb(242, 242, 250),
                new RectangleF(resyncBtnRect.X + 26f, resyncBtnRect.Y, resyncBtnRect.Width - 34f, bh), 1);
        }
        else
        {
            resyncBtnRect = Rectangle.Empty;
        }
    }

    // 1:1 Sleep Timer Modal Card (00:17 - 00:18 in video)
    void DrawSleepTimerOverlay(Graphics g)
    {
        using (SolidBrush dimB = new SolidBrush(Color.FromArgb((int)(165 * modalAnim), 0, 0, 0)))
            g.FillRectangle(dimB, ClientRectangle);

        int cardW = Math.Min(324, Width - 32);
        int cardH = 290;
        int yOff = (int)((1f - modalAnim) * 18);
        modalCardRect = new Rectangle((Width - cardW) / 2, (Height - cardH) / 2 + yOff, cardW, cardH);
        Color cardBg = Color.FromArgb(26, 28, 35); // #1A1C23

        using (GraphicsPath cp = Gfx.Round(modalCardRect, 26))
        using (SolidBrush cb = new SolidBrush(cardBg))
            g.FillPath(cb, cp);

        int y = modalCardRect.Y + 22;
        Txt.Draw(g, "Sleep timer", DialogTitleFont, Color.White, new RectangleF(modalCardRect.X, y, cardW, 28), 1);
        y += 34;

        Txt.Draw(g, sleepMinutesVal + " minutes", DialogValFont, Color.FromArgb(220, 224, 236), new RectangleF(modalCardRect.X, y, cardW, 24), 1);
        y += 32;

        sleepSliderRect = new Rectangle(modalCardRect.X + 22, y, cardW - 44, 28);
        double slVal = (sleepMinutesVal - 5) / 115.0;
        DrawM3ThickSlider(g, sleepSliderRect, slVal, Color.FromArgb(156, 203, 251), cardBg, true);
        y += 42;

        // [ Set as default ] pill button
        int btn1W = 126, btnH = 36;
        sleepDefaultBtnRect = new Rectangle(modalCardRect.X + (cardW - btn1W) / 2, y, btn1W, btnH);
        using (GraphicsPath p1 = Gfx.Round(sleepDefaultBtnRect, 18))
        {
            using (SolidBrush b1 = new SolidBrush(hoverModalBtn == 1 ? Color.FromArgb(84, 108, 138) : Color.FromArgb(68, 90, 118)))
                g.FillPath(b1, p1);
        }
        Txt.Draw(g, "Set as default", Theme.SmallBold, Color.FromArgb(225, 238, 255), sleepDefaultBtnRect, 1);
        y += btnH + 10;

        // [ End of song ] outlined pill button
        int btn2W = 114;
        sleepEndSongBtnRect = new Rectangle(modalCardRect.X + (cardW - btn2W) / 2, y, btn2W, btnH);
        using (GraphicsPath p2 = Gfx.Round(sleepEndSongBtnRect, 18))
        {
            if (hoverModalBtn == 2)
            {
                using (SolidBrush b2 = new SolidBrush(Color.FromArgb(38, 255, 255, 255)))
                    g.FillPath(b2, p2);
            }
            using (Pen pen2 = new Pen(Color.FromArgb(96, 100, 114), 1.2f))
                g.DrawPath(pen2, p2);
        }
        Txt.Draw(g, "End of song", Theme.SmallBold, Color.FromArgb(186, 214, 248), sleepEndSongBtnRect, 1);

        // Bottom row: Reset on left, Cancel & OK on right
        int botY = modalCardRect.Bottom - 44;
        sleepResetBtnRect = new Rectangle(modalCardRect.X + 18, botY, 60, 30);
        sleepCancelBtnRect = new Rectangle(modalCardRect.Right - 134, botY, 64, 30);
        sleepOkBtnRect = new Rectangle(modalCardRect.Right - 66, botY, 48, 30);

        Color actTxt = Color.FromArgb(172, 206, 248);
        Txt.Draw(g, "Reset", Theme.SmallBold, hoverModalBtn == 3 ? Color.White : actTxt, sleepResetBtnRect, 1);
        Txt.Draw(g, "Cancel", Theme.SmallBold, hoverModalBtn == 4 ? Color.White : actTxt, sleepCancelBtnRect, 1);
        Txt.Draw(g, "OK", Theme.SmallBold, hoverModalBtn == 5 ? Color.White : actTxt, sleepOkBtnRect, 1);
    }

    // 1:1 Player More (⋮) Bottom Sheet (00:28 - 00:30, 00:36 - 00:50 in video)
    void DrawMoreBottomSheet(Graphics g)
    {
        int alpha = (int)(160 * sheetAnim);
        using (SolidBrush dimB = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0)))
            g.FillRectangle(dimB, ClientRectangle);

        int targetH = Math.Min(Height - 48, 536);
        int curTop = Height - (int)(targetH * sheetAnim);
        sheetRect = new Rectangle(0, curTop, Width, targetH + 24);
        Color sheetBg = Color.FromArgb(14, 15, 19); // #0E0F13
        Color cardCol = Color.FromArgb(24, 25, 32); // #181920
        Color cardHot = Color.FromArgb(36, 38, 48);
        Color accentBlue = Color.FromArgb(162, 204, 250); // #A2CCFA from video

        using (GraphicsPath sp = Gfx.Round(sheetRect, 24))
        using (SolidBrush sb = new SolidBrush(sheetBg))
            g.FillPath(sb, sp);

        // Drag handle pill at top (drag down to dismiss like mobile)
        sheetHandleZone = new Rectangle(0, curTop - 4, Width, 28);
        int handleW = (hoverSheetHandle || draggingSheetHandle) ? 42 : 32;
        Rectangle handleR = new Rectangle((Width - handleW) / 2, curTop + 10, handleW, 4);
        using (GraphicsPath hp = Gfx.Round(handleR, 2))
        using (SolidBrush hb = new SolidBrush((hoverSheetHandle || draggingSheetHandle) ? Color.FromArgb(170, 175, 198) : Color.FromArgb(95, 98, 112)))
            g.FillPath(hb, hp);

        int padX = 16;
        int availW = Width - padX * 2;
        int y = curTop + 26;

        // 1. Thick M3 Volume Slider Bar (Speaker icon inside left of active bar + protruding vertical "I" thumb)
        sheetVolRect = new Rectangle(padX, y, availW, 40);
        double vFrac = Muted ? 0.0 : Math.Max(0.0, Math.Min(1.0, VolumePct / 100.0));
        int vPx = sheetVolRect.X + (int)Math.Round(vFrac * sheetVolRect.Width);
        int vThumbW = 4;
        int vGapSide = 4; // 4px whitespace cutout each side of the thumb (matches seekbar outlinePadX)
        int splitHalf = vThumbW / 2 + vGapSide;
        int minActW = 36;
        int vCx = Math.Max(sheetVolRect.X + minActW + splitHalf, Math.Min(sheetVolRect.Right - 4, vPx));

        // Inactive right part of volume bar
        int inactX = vCx + splitHalf;
        int inactW = sheetVolRect.Right - inactX;
        if (inactW > 6)
        {
            Rectangle inactR = new Rectangle(inactX, y, inactW, 40);
            using (GraphicsPath ip = AsymRound(inactR, 4, 20))
            using (SolidBrush ib = new SolidBrush(Color.FromArgb(36, 38, 48)))
                g.FillPath(ib, ip);
        }

        // Active left part of volume bar
        int actW = Math.Max(minActW, vCx - splitHalf - sheetVolRect.X);
        Rectangle actR = new Rectangle(sheetVolRect.X, y, Math.Min(availW, actW), 40);
        using (GraphicsPath ap = AsymRound(actR, 20, 4))
        using (SolidBrush ab = new SolidBrush(accentBlue))
            g.FillPath(ab, ap);

        Ico.Draw(g, (Muted || VolumePct == 0) ? IK.Mute : IK.Volume,
                 new RectangleF(sheetVolRect.X + 12, y + 10, 20, 20), Color.FromArgb(20, 24, 32));

        // Vertical "I" thumb bar protruding above/below the 40px track like the seekbar thumb
        Rectangle vThumb = new Rectangle(vCx - vThumbW / 2, y - 5, vThumbW, 50);
        using (GraphicsPath tp = Gfx.Round(vThumb, 2))
        using (SolidBrush tb = new SolidBrush(accentBlue))
            g.FillPath(tb, tp);

        y += 56;

        // 2. 3 Quick Action Rectangular Cards: [ Start radio ] [ Add to playlist ] [ Copy link ]
        int qGap = 8;
        int qW = (availW - qGap * 2) / 3;
        int qH = 62;
        string[] qLabels = { "Start radio", "Add to playlist", "Copy link" };
        IK[] qIcons = { IK.Radio, IK.List, IK.Share };
        for (int q = 0; q < 3; q++)
        {
            Rectangle qr = new Rectangle(padX + q * (qW + qGap), y, qW, qH);
            sheetQuickRects[q] = qr;
            bool hot = hoverSheetItem == (10 + q);
            using (GraphicsPath qp = Gfx.Round(qr, 14))
            using (SolidBrush qb = new SolidBrush(hot ? cardHot : cardCol))
                g.FillPath(qb, qp);

            Ico.Draw(g, qIcons[q], new RectangleF(qr.X + (qW - 20) / 2f, qr.Y + 10, 20, 20), Color.FromArgb(220, 224, 236));
            Txt.Draw(g, qLabels[q], Theme.Small, Color.FromArgb(220, 224, 236), new RectangleF(qr.X + 4, qr.Y + 34, qW - 8, 20), 1);
        }

        y += qH + 14;

        // 3. Scrollable List of 9 Rounded Action Items (00:29 - 00:30)
        int listAreaY = y;
        int listAreaH = Math.Max(80, Height - listAreaY - 8);
        GraphicsState gs = g.Save();
        g.SetClip(new Rectangle(0, listAreaY, Width, listAreaH), CombineMode.Intersect);

        string[] titles = new string[]
        {
            "View artist",
            IsLiked ? "Added to library" : "Add to library",
            IsPinnedSpeedDial ? "Pinned to speed dial" : "Pin to speed dial",
            DlState == 2 ? "Downloaded" : (DlState == 1 ? "Downloading..." : "Download"),
            "Listen Together",
            "Details",
            "Equalizer",
            "System equalizer",
            "Advanced"
        };
        string[] subs = new string[]
        {
            !string.IsNullOrEmpty(Artist) ? Artist : "Artist",
            "",
            "",
            "",
            "",
            "View the song's details",
            "Open the audio equalizer",
            "Open system built-in equalizer",
            "Adjust the song's tempo and pitch"
        };
        IK[] icons = new IK[]
        {
            IK.Person,
            IsLiked ? IK.Check : IK.Library,
            IK.Add,
            DlState == 2 ? IK.DownloadDone : IK.Download,
            IK.ListenTogether,
            IK.Disc,
            IK.Stats,
            IK.Sparkle,
            IK.Equalizer
        };

        int ry = listAreaY - sheetScrollY;
        int totalRowsH = 0;
        for (int r = 0; r < 9; r++)
        {
            bool hasSub = !string.IsNullOrEmpty(subs[r]);
            int rhItem = hasSub ? 56 : 48;
            // Extra group gap before Details (index 5) matching 00:29 in video
            if (r == 5) { ry += 10; totalRowsH += 10; }

            Rectangle rr = new Rectangle(padX, ry, availW, rhItem);
            sheetRowRects[r] = (rr.Bottom > listAreaY && rr.Top < Height) ? rr : Rectangle.Empty;

            bool hot = hoverSheetItem == (20 + r);
            int topRad = (r == 0 || r == 5) ? 16 : 4;
            int botRad = (r == 4 || r == 8) ? 16 : 4;
            using (GraphicsPath rp = RoundedCorners(rr, topRad, topRad, botRad, botRad))
            using (SolidBrush rb = new SolidBrush(hot ? cardHot : cardCol))
                g.FillPath(rb, rp);

            Ico.Draw(g, icons[r], new RectangleF(rr.X + 16, rr.Y + (rhItem - 20) / 2f, 20, 20), Color.FromArgb(215, 220, 232));

            if (hasSub)
            {
                Txt.Draw(g, titles[r], SheetItemTitleFont, Color.White, new RectangleF(rr.X + 52, rr.Y + 8, availW - 64, 20), 0);
                Txt.Draw(g, subs[r], SheetItemSubFont, Color.FromArgb(156, 160, 176), new RectangleF(rr.X + 52, rr.Y + 28, availW - 64, 18), 0);
            }
            else
            {
                Txt.Draw(g, titles[r], SheetItemTitleFont, Color.White, new RectangleF(rr.X + 52, rr.Y + (rhItem - 20) / 2f, availW - 64, 20), 0);
            }

            ry += rhItem + 3;
            totalRowsH += rhItem + 3;
        }
        sheetMaxScrollY = Math.Max(0, totalRowsH - listAreaH + 16);
        g.Restore(gs);
    }

    // 1:1 Tempo and Pitch Modal Card (00:46 - 00:49 in video)
    void DrawTempoPitchOverlay(Graphics g)
    {
        DrawMoreBottomSheet(g);
        using (SolidBrush dimB = new SolidBrush(Color.FromArgb((int)(140 * modalAnim), 0, 0, 0)))
            g.FillRectangle(dimB, ClientRectangle);

        int cardW = Math.Min(308, Width - 40);
        int cardH = 212;
        int yOff = (int)((1f - modalAnim) * 18);
        modalCardRect = new Rectangle((Width - cardW) / 2, (Height - cardH) / 2 + yOff, cardW, cardH);
        Color cardBg = Color.FromArgb(26, 28, 35);

        using (GraphicsPath cp = Gfx.Round(modalCardRect, 26))
        using (SolidBrush cb = new SolidBrush(cardBg))
            g.FillPath(cb, cp);

        int y = modalCardRect.Y + 20;
        Txt.Draw(g, "Tempo and Pitch", DialogTitleFont, Color.White, new RectangleF(modalCardRect.X + 22, y, cardW - 44, 28), 0);
        y += 42;

        // Row 1: Speedometer icon | — | x1.0 | +
        Ico.Draw(g, IK.Speed, new RectangleF(modalCardRect.X + 24, y + 6, 22, 22), Color.FromArgb(190, 194, 210));
        tpTempoMinusRect = new Rectangle(modalCardRect.X + 74, y, 36, 34);
        tpTempoPlusRect = new Rectangle(modalCardRect.Right - 64, y, 36, 34);
        Txt.Draw(g, "\u2014", DialogTitleFont, hoverModalBtn == 1 ? Color.White : Color.FromArgb(210, 214, 228), tpTempoMinusRect, 1);
        string spdTxt = "x" + MpvPlayer.PlaybackSpeed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        Txt.Draw(g, spdTxt, SheetItemTitleFont, Color.White, new RectangleF(tpTempoMinusRect.Right, y + 6, tpTempoPlusRect.Left - tpTempoMinusRect.Right, 24), 1);
        Txt.Draw(g, "+", DialogTitleFont, hoverModalBtn == 2 ? Color.White : Color.FromArgb(210, 214, 228), tpTempoPlusRect, 1);
        y += 44;

        // Row 2: Pitch icon | — | 0 | +
        Ico.Draw(g, IK.Equalizer, new RectangleF(modalCardRect.X + 24, y + 6, 22, 22), Color.FromArgb(190, 194, 210));
        tpPitchMinusRect = new Rectangle(modalCardRect.X + 74, y, 36, 34);
        tpPitchPlusRect = new Rectangle(modalCardRect.Right - 64, y, 36, 34);
        Txt.Draw(g, "\u2014", DialogTitleFont, hoverModalBtn == 3 ? Color.White : Color.FromArgb(210, 214, 228), tpPitchMinusRect, 1);
        string pitchTxt = MpvPlayer.PitchSemitones.ToString();
        Txt.Draw(g, pitchTxt, SheetItemTitleFont, Color.White, new RectangleF(tpPitchMinusRect.Right, y + 6, tpPitchPlusRect.Left - tpPitchMinusRect.Right, 24), 1);
        Txt.Draw(g, "+", DialogTitleFont, hoverModalBtn == 4 ? Color.White : Color.FromArgb(210, 214, 228), tpPitchPlusRect, 1);

        int botY = modalCardRect.Bottom - 44;
        tpResetBtnRect = new Rectangle(modalCardRect.Right - 132, botY, 60, 30);
        tpOkBtnRect = new Rectangle(modalCardRect.Right - 64, botY, 48, 30);
        Color actTxt = Color.FromArgb(172, 206, 248);
        Txt.Draw(g, "Reset", Theme.SmallBold, hoverModalBtn == 5 ? Color.White : actTxt, tpResetBtnRect, 1);
        Txt.Draw(g, "OK", Theme.SmallBold, hoverModalBtn == 6 ? Color.White : actTxt, tpOkBtnRect, 1);
    }

    // Song Details M3 Modal Card
    void DrawDetailsOverlay(Graphics g)
    {
        DrawMoreBottomSheet(g);
        using (SolidBrush dimB = new SolidBrush(Color.FromArgb((int)(140 * modalAnim), 0, 0, 0)))
            g.FillRectangle(dimB, ClientRectangle);

        int cardW = Math.Min(320, Width - 32);
        int cardH = 240;
        int yOff = (int)((1f - modalAnim) * 18);
        modalCardRect = new Rectangle((Width - cardW) / 2, (Height - cardH) / 2 + yOff, cardW, cardH);
        using (GraphicsPath cp = Gfx.Round(modalCardRect, 24))
        using (SolidBrush cb = new SolidBrush(Color.FromArgb(26, 28, 35)))
            g.FillPath(cb, cp);

        int y = modalCardRect.Y + 20;
        Txt.Draw(g, "Song details", DialogTitleFont, Color.White, new RectangleF(modalCardRect.X + 20, y, cardW - 40, 26), 0);
        y += 34;

        string[] lines = new string[]
        {
            "Title: " + (Title ?? ""),
            "Artist: " + (Artist ?? ""),
            "Duration: " + (TimeTot ?? "0:00"),
            "Video ID: " + (!string.IsNullOrEmpty(VideoId) ? VideoId : "Local file"),
            "Audio format: Opus / AAC 160 kbps (WebM/M4A)"
        };
        foreach (string ln in lines)
        {
            Txt.Draw(g, ln, Theme.Small, Color.FromArgb(200, 204, 218), new RectangleF(modalCardRect.X + 20, y, cardW - 40, 20), 0);
            y += 24;
        }

        sleepOkBtnRect = new Rectangle(modalCardRect.Right - 68, modalCardRect.Bottom - 42, 50, 28);
        Txt.Draw(g, "OK", Theme.SmallBold, Color.FromArgb(172, 206, 248), sleepOkBtnRect, 1);
    }

    static GraphicsPath RoundedCorners(Rectangle r, int tl, int tr, int br, int bl)
    {
        GraphicsPath p = new GraphicsPath();
        int dtl = Math.Max(2, tl * 2), dtr = Math.Max(2, tr * 2), dbr = Math.Max(2, br * 2), dbl = Math.Max(2, bl * 2);
        p.AddArc(r.X, r.Y, dtl, dtl, 180, 90);
        p.AddArc(r.Right - dtr, r.Y, dtr, dtr, 270, 90);
        p.AddArc(r.Right - dbr, r.Bottom - dbr, dbr, dbr, 0, 90);
        p.AddArc(r.X, r.Bottom - dbl, dbl, dbl, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        if (Width < 10 || Height < 10) return;
        ComputeRects();
        EnsureBg();
        g.DrawImage(bg, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        double curProg = draggingSeek ? dragSeekVal : Progress;
        Color solidBg = Theme.PureBlack ? Color.FromArgb(12, 13, 17) : Theme.Surface;

        // Top-left Chevron Down close button visible in BOTH Normal and Lyrics modes
        if (hoverBtn == 10)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                g.FillEllipse(hb, closeRect);
        }
        Ico.Draw(g, IK.Down, new RectangleF(closeRect.X + 7, closeRect.Y + 7, 20, 20),
                 hoverBtn == 10 ? Color.White : Color.FromArgb(145, 220, 224, 236));

        if (!ShowInlineLyrics)
        {
            // 1. Centered 2-line Top Header: "Now Playing" + "<Album or Title>"
            Txt.Draw(g, "Now Playing", HeaderNowFont, Color.White, new RectangleF(headerAreaRect.X, headerAreaRect.Y + 1, headerAreaRect.Width, 19), 1);
            string mixSub = !string.IsNullOrEmpty(Album) ? Album : (!string.IsNullOrEmpty(Title) ? Title : "Metrolist");
            Txt.Draw(g, mixSub, HeaderMixFont, Color.FromArgb(160, 164, 178), new RectangleF(headerAreaRect.X, headerAreaRect.Y + 20, headerAreaRect.Width, 17), 1);

            // 2. Square Rounded-20px Album Art Container
            using (GraphicsPath ap = Gfx.Round(artRect, 20))
            using (SolidBrush ab = new SolidBrush(Color.FromArgb(24, 25, 33)))
                g.FillPath(ab, ap);

            Bitmap show = Art ?? ArtLoader.PlaceholderLarge(Title + Artist, artRect.Width);
            Gfx.DrawRoundImage(g, show, artRect, 20);

            // 3. Bold Song Title & Artist + 2 White Split-Pill Buttons [ Share | Heart ]
            Txt.Draw(g, Title, TitleFont, Color.White, titleRect, 0);
            if (artistHits.Count > 0)
                Txt.DrawArtists(g, artistHits, ArtistFont, Color.FromArgb(165, 168, 182), Theme.Accent, hoverArtistIdx, true);
            else
                Txt.Draw(g, Artist, ArtistFont, Color.FromArgb(165, 168, 182), new RectangleF(artistRect.X, artistRect.Y, titleRect.Width, 20), 0);

            using (GraphicsPath lp = AsymRound(splitLeftRect, 17, 4))
            using (SolidBrush lb = new SolidBrush(hoverBtn == 13 ? Color.FromArgb(235, 235, 240) : Color.White))
                g.FillPath(lb, lp);
            Ico.Draw(g, IK.Share, new RectangleF(splitLeftRect.X + (splitLeftRect.Width - 18) / 2f, splitLeftRect.Y + (splitLeftRect.Height - 18) / 2f, 18, 18), Color.Black);

            using (GraphicsPath rp = AsymRound(splitRightRect, 4, 17))
            using (SolidBrush rb = new SolidBrush(hoverBtn == 15 ? Color.FromArgb(235, 235, 240) : Color.White))
                g.FillPath(rb, rp);
            Ico.Draw(g, IsLiked ? IK.HeartFill : IK.Heart, new RectangleF(splitRightRect.X + (splitRightRect.Width - 18) / 2f, splitRightRect.Y + (splitRightRect.Height - 18) / 2f, 18, 18),
                     IsLiked ? Color.FromArgb(0xED, 0x55, 0x64) : Color.Black);
        }
        else
        {
            // Lyrics Mode (00:24 - 00:26 in video):
            // 1. Synced Lyrics with "Lyrics from Kugou" header
            DrawLyricsBox(g);

            // 2. Compact Song Row: 40x40 Rounded-8px Thumbnail + Title/Artist + 2 White Split-Pill Buttons [ Fullscreen | ⋯ ]
            Bitmap show = Art ?? ArtLoader.Placeholder(Title + Artist);
            Gfx.DrawRoundImage(g, show, artRect, 8);

            Txt.Draw(g, Title, FooterTitleFont, Color.White, titleRect, 0);
            if (artistHits.Count > 0)
                Txt.DrawArtists(g, artistHits, FooterArtistFont, Color.FromArgb(175, 178, 190), Theme.Accent, hoverArtistIdx, true);
            else
                Txt.Draw(g, Artist, FooterArtistFont, Color.FromArgb(175, 178, 190), artistRect, 0);

            using (GraphicsPath lp = AsymRound(splitLeftRect, 17, 4))
            using (SolidBrush lb = new SolidBrush(hoverBtn == 23 ? Color.FromArgb(225, 228, 240) : Color.White))
                g.FillPath(lb, lp);
            using (Pen fp = new Pen(Color.Black, 1.7f))
            {
                int fx = splitLeftRect.X + (splitLeftRect.Width - 12) / 2;
                int fy = splitLeftRect.Y + (splitLeftRect.Height - 12) / 2;
                g.DrawLines(fp, new Point[] { new Point(fx, fy + 4), new Point(fx, fy), new Point(fx + 4, fy) });
                g.DrawLines(fp, new Point[] { new Point(fx + 8, fy), new Point(fx + 12, fy), new Point(fx + 12, fy + 4) });
                g.DrawLines(fp, new Point[] { new Point(fx, fy + 8), new Point(fx, fy + 12), new Point(fx + 4, fy + 12) });
                g.DrawLines(fp, new Point[] { new Point(fx + 8, fy + 12), new Point(fx + 12, fy + 12), new Point(fx + 12, fy + 8) });
            }

            using (GraphicsPath rp = AsymRound(splitRightRect, 4, 17))
            using (SolidBrush rb = new SolidBrush(hoverBtn == 14 ? Color.FromArgb(225, 228, 240) : Color.White))
                g.FillPath(rb, rp);
            using (SolidBrush db = new SolidBrush(Color.Black))
            {
                int mcx = splitRightRect.X + splitRightRect.Width / 2;
                int mcy = splitRightRect.Y + splitRightRect.Height / 2;
                g.FillEllipse(db, mcx - 7, mcy - 1.5f, 3.5f, 3.5f);
                g.FillEllipse(db, mcx - 1.75f, mcy - 1.5f, 3.5f, 3.5f);
                g.FillEllipse(db, mcx + 3.5f, mcy - 1.5f, 3.5f, 3.5f);
            }
        }

        // 4. Thick Material 3 Slider + Time Labels (always visible in both Normal and Lyrics mode!)
        DrawM3ThickSlider(g, sliderRect, curProg, Color.White, solidBg, false);
        Txt.Draw(g, TimeCur, TimeFont, Color.White, timeCurRect, 0);
        Txt.Draw(g, TimeTot, TimeFont, Color.White, timeTotRect, 2);

        // 5. 3-Button Transport Row + Bottom 5-Button Segmented Row (visible in Normal mode AND standard Lyrics mode, matching 00:24 - 00:26!)
        if (!ShowInlineLyrics || !FullscreenLyrics)
        {
            Color prevBg = Theme.PureBlack
                ? (hoverBtn == 16 ? Color.FromArgb(46, 48, 62) : Color.FromArgb(30, 32, 42))
                : (hoverBtn == 16 ? Util.Lerp(Theme.SurfaceTop, Color.White, 0.14) : Theme.SurfaceTop);
            using (GraphicsPath pp = Gfx.Round(prevCircleRect, prevCircleRect.Height / 2))
            {
                using (SolidBrush pb = new SolidBrush(prevBg))
                    g.FillPath(pb, pp);
                if (!Theme.PureBlack)
                    using (Pen pPen = new Pen(Color.FromArgb(32, 255, 255, 255), 1f))
                        g.DrawPath(pPen, pp);
            }
            Ico.Draw(g, IK.Prev, new RectangleF(prevCircleRect.X + (prevCircleRect.Width - 20) / 2f, prevCircleRect.Y + (prevCircleRect.Height - 20) / 2f, 20, 20), Color.White);

            using (GraphicsPath playP = Gfx.Round(playPillRect, playPillRect.Height / 2))
            using (SolidBrush plb = new SolidBrush(hoverBtn == 17 ? Color.FromArgb(235, 235, 240) : Color.White))
                g.FillPath(plb, playP);
            string playLabel = IsPlaying ? "Pause" : "Play";
            float labelW = Txt.Measure(playLabel, PlayPillFont);
            float totalPlayW = 18f + 7f + labelW;
            float startPlayX = playPillRect.X + (playPillRect.Width - totalPlayW) / 2f;
            float playCenterY = playPillRect.Y + (playPillRect.Height - 18) / 2f;
            Ico.Draw(g, IsPlaying ? IK.Pause : IK.Play, new RectangleF(startPlayX, playCenterY, 18, 18), Color.Black);
            Txt.Draw(g, playLabel, PlayPillFont, Color.Black, new RectangleF(startPlayX + 25f, playPillRect.Y, labelW + 12f, playPillRect.Height), 0);

            Color nextBg = Theme.PureBlack
                ? (hoverBtn == 18 ? Color.FromArgb(46, 48, 62) : Color.FromArgb(30, 32, 42))
                : (hoverBtn == 18 ? Util.Lerp(Theme.SurfaceTop, Color.White, 0.14) : Theme.SurfaceTop);
            using (GraphicsPath np = Gfx.Round(nextCircleRect, nextCircleRect.Height / 2))
            {
                using (SolidBrush nb = new SolidBrush(nextBg))
                    g.FillPath(nb, np);
                if (!Theme.PureBlack)
                    using (Pen nPen = new Pen(Color.FromArgb(32, 255, 255, 255), 1f))
                        g.DrawPath(nPen, np);
            }
            Ico.Draw(g, IK.Next, new RectangleF(nextCircleRect.X + (nextCircleRect.Width - 20) / 2f, nextCircleRect.Y + (nextCircleRect.Height - 20) / 2f, 20, 20), Color.White);

            // 6. Bottom Row: 5 Connected M3 Segmented Buttons + White Circle More Button
            DrawOutlinedActionBtn(g, queueOpenBtnRect, IK.Queue, false, hoverBtn == 11, 0);
            DrawOutlinedActionBtn(g, sleepBtnRect, IK.Bedtime, !string.IsNullOrEmpty(SleepTimerLabel), hoverBtn == 2, 1);
            DrawOutlinedActionBtn(g, shuffleBtnRect, IK.Shuffle, ShuffleOn, hoverBtn == 19, 1);
            DrawOutlinedActionBtn(g, lyricsBtnRect, IK.Lyrics, ShowInlineLyrics, hoverBtn == 22, 1);
            DrawOutlinedActionBtn(g, repeatBtnRect, RepeatMode == 2 ? IK.RepeatOne : IK.Repeat, RepeatMode != 0, hoverBtn == 20, 2);

            using (SolidBrush mb = new SolidBrush(hoverBtn == 14 ? Color.FromArgb(235, 235, 240) : Color.White))
                g.FillEllipse(mb, moreCircleRect);
            Ico.Draw(g, IK.More, new RectangleF(moreCircleRect.X + (moreCircleRect.Width - 18) / 2f, moreCircleRect.Y + (moreCircleRect.Height - 18) / 2f, 18, 18), Color.Black);
        }

        // 7. Active M3 Overlay (Sleep Timer, More Bottom Sheet, Tempo & Pitch, Song Details)
        if (overlayMode == 1) DrawSleepTimerOverlay(g);
        else if (overlayMode == 2) DrawMoreBottomSheet(g);
        else if (overlayMode == 3) DrawTempoPitchOverlay(g);
        else if (overlayMode == 4) DrawDetailsOverlay(g);
    }
}
