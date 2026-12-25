using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

// Compiled ONLY in DEV builds (excluded cleanly from Production).
partial class M3ComponentGalleryForm : Form
{
    Form hostForm;
    bool allowClose = false;
    bool dragWin = false;
    Point dragStartScreen;
    Point dragOrigLoc;

    bool hoverClose = false;
    string hoverKey = "";
    string pressKey = "";
    float sliderValue = 0.62f;
    bool draggingSlider = false;
    int gallerySliderStyle = 0; // 0=Default, 1=Wavy
    bool galleryAnimate = false;
    double animPhaseSec = 0.0;
    Func<float, bool> animTickSub;
    int clickCount = 0;

    bool splitMenuOpen = false;
    float splitDeg = 0f;
    bool[] iconToggleState = new bool[] { true, false, false, true };
    bool[] connSegActive = new bool[] { true, false, false, true };
    float[] connSegPress = new float[] { 0f, 0f, 0f, 0f };
    int connPressIdx = -1;

    bool galleryNavFloating = false;
    int galleryNavTab = 0;
    float galleryNavPillAnim = 0f;
    int gallerySelectedListRow = 0;
    int gallerySnackbarTone = 0;
    string galleryPromptValue = "My Playlist";

    bool carouselUncontained = false;
    float carouselScrollX = 0f;
    float carouselMaxScroll = 0f;
    M3CarouselMetrics lastCarouselMetrics;
    bool draggingCarousel = false;
    int carouselDragStartX = 0;
    float carouselDragStartScroll = 0f;
    int hoverCarouselIdx = -1;

    int scrollY = 0;
    int maxScrollY = 0;

    readonly List<M3CarouselItemLayout> galleryCarouselItems = new List<M3CarouselItemLayout>(8);
    readonly RectangleF[] connRectsF = new RectangleF[4];
    readonly Dictionary<string, Rectangle> hitRects = new Dictionary<string, Rectangle>();

    static readonly string[] GalleryCarouselTitles = new string[]
    {
        "Hero Mix", "Chill Drive", "Night Synth", "Acoustic", "Lo-Fi Study", "Jazz Lounge", "Focus Beats"
    };
    static readonly string[] GalleryCarouselSubs = new string[]
    {
        "Featured", "Ambient", "Electronic", "Unplugged", "Instrumental", "Late Night", "Deep Work"
    };
    static readonly IK[] ConnIcons = new IK[] { IK.Queue, IK.Shuffle, IK.Lyrics, IK.Repeat };
    static readonly string[] ConnLabels = new string[] { "Queue", "Shuffle", "Lyrics", "Repeat" };
    static readonly string[] SliderStyleNames = new string[] { "Default", "Wavy" };
    static readonly M3NavDestination[] NavDemoItems = new M3NavDestination[]
    {
        new M3NavDestination(IK.Home, "Home"),
        new M3NavDestination(IK.Search, "Search"),
        new M3NavDestination(IK.Library, "Library")
    };

    Rectangle headerRect, closeBtnRect;
    Rectangle sliderTrackRect, animSectionRect, galleryNavRect;
    Rectangle carouselModeBtnRect, carouselViewportRect;

    protected override bool ShowWithoutActivation { get { return true; } }

    public M3ComponentGalleryForm()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = "Metrolist [DEV] M3 Component Gallery";
        MinimumSize = new Size(360, 560);
        BackColor = Theme.Bg;
    }

    public void OpenBeside(Form host)
    {
        if (host == null || host.IsDisposed) return;
        hostForm = host;
        if (Owner != host) Owner = host;
        PositionBesideHost();
        if (!Visible) Show(host);
        RefreshTheme();
        Invalidate();
    }

    public void ToggleBeside(Form host)
    {
        if (Visible) Hide();
        else OpenBeside(host);
    }

    public void PositionBesideHost()
    {
        if (hostForm == null || hostForm.IsDisposed) return;
        Screen scr = Screen.FromControl(hostForm);
        Rectangle wa = scr.WorkingArea;
        int targetW = Dimensions.Dp(408);
        int targetH = Math.Max(Dimensions.Dp(700), Math.Min(wa.Height, hostForm.Height));
        int gap = Dimensions.Dp(8);
        int x;
        if (hostForm.Right + gap + targetW <= wa.Right)
            x = hostForm.Right + gap;
        else if (hostForm.Left - gap - targetW >= wa.Left)
            x = hostForm.Left - gap - targetW;
        else
            x = Math.Max(wa.Left, wa.Right - targetW);
        int y = Math.Max(wa.Top, Math.Min(wa.Bottom - targetH, hostForm.Top));
        SetBounds(x, y, targetW, targetH);
    }

    public void ForceClose()
    {
        allowClose = true;
        if (!IsDisposed) Close();
    }

    public void RefreshTheme()
    {
        if (BackColor != Theme.Bg) BackColor = Theme.Bg;
        if (IsHandleCreated) Gfx.ApplyWindowChrome(Handle, !Theme.LightMode);
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        SyncAnimSubscription();
    }

    void SyncAnimSubscription()
    {
        bool want = !IsDisposed && Visible && galleryAnimate;
        if (want && animTickSub == null)
        {
            animTickSub = delegate(float dt)
            {
                if (IsDisposed || !Visible || !galleryAnimate)
                {
                    animTickSub = null;
                    return false;
                }
                animPhaseSec += Math.Max(0.001, dt);
                if (!animSectionRect.IsEmpty)
                    Invalidate(Rectangle.Inflate(animSectionRect, 4, 4));
                else
                    Invalidate();
                return true;
            };
            Anim.Subscribe(animTickSub, Anim.RateTier.Ambient);
        }
        else if (!want && animTickSub != null)
        {
            Anim.Unsubscribe(animTickSub);
            animTickSub = null;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && animTickSub != null)
        {
            Anim.Unsubscribe(animTickSub);
            animTickSub = null;
        }
        base.Dispose(disposing);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        if (animTickSub != null)
        {
            Anim.Unsubscribe(animTickSub);
            animTickSub = null;
        }
        base.OnFormClosing(e);
    }

    string HitInteractiveKey(Point p)
    {
        if (p.Y <= headerRect.Bottom) return "";
        foreach (KeyValuePair<string, Rectangle> kv in hitRects)
        {
            if (!kv.Value.IsEmpty && kv.Value.Contains(p)) return kv.Key;
        }
        if (!galleryNavRect.IsEmpty && galleryNavRect.Contains(p))
        {
            int nh = galleryNavFloating
                ? M3NavigationBar.HitTestFloating(galleryNavRect, galleryNavPillAnim, galleryNavTab, p)
                : M3NavigationBar.HitTestClassic(galleryNavRect, NavDemoItems.Length, p);
            if (nh >= 0) return "nav:" + nh;
        }
        return "";
    }

    float HoverAmt(string key)
    {
        return hoverKey == key ? 1f : 0f;
    }

    float PressAmt(string key)
    {
        return pressKey == key ? 1f : 0f;
    }

    void SetConnPress(int idx, float target)
    {
        if (idx < 0 || idx >= connSegPress.Length) return;
        int capIdx = idx;
        Anim.Run(Anim.K(this, "cp" + idx), connSegPress[idx], target, target > 0.5f ? 90 : 180, Anim.Out,
            delegate(float v) { connSegPress[capIdx] = v; Invalidate(); }, null);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragWin)
        {
            Point cur = Cursor.Position;
            Location = new Point(dragOrigLoc.X + (cur.X - dragStartScreen.X), dragOrigLoc.Y + (cur.Y - dragStartScreen.Y));
            return;
        }
        if (draggingSlider)
        {
            UpdateSliderFromX(e.X);
            return;
        }
        if (draggingCarousel)
        {
            float nextScroll = carouselDragStartScroll - (e.X - carouselDragStartX);
            if (nextScroll < 0f) nextScroll = 0f;
            if (nextScroll > carouselMaxScroll) nextScroll = carouselMaxScroll;
            if (Math.Abs(nextScroll - carouselScrollX) > 0.25f)
            {
                carouselScrollX = nextScroll;
                Invalidate(carouselViewportRect);
            }
            return;
        }

        bool hc = !closeBtnRect.IsEmpty && closeBtnRect.Contains(e.Location);
        string hk = hc ? "" : HitInteractiveKey(e.Location);
        int hCar = -1;
        if (e.Y > headerRect.Bottom && !carouselViewportRect.IsEmpty && carouselViewportRect.Contains(e.Location))
        {
            for (int ci = 0; ci < galleryCarouselItems.Count; ci++)
            {
                if (galleryCarouselItems[ci].CardBounds.Contains(e.Location))
                {
                    hCar = galleryCarouselItems[ci].Index;
                    break;
                }
            }
        }
        bool overSlider = e.Y > headerRect.Bottom && !sliderTrackRect.IsEmpty && sliderTrackRect.Contains(e.Location);
        if (hc != hoverClose || hk != hoverKey || hCar != hoverCarouselIdx)
        {
            hoverClose = hc;
            hoverKey = hk;
            hoverCarouselIdx = hCar;
            Invalidate();
        }
        Cursor = (hc || !string.IsNullOrEmpty(hk) || hCar >= 0 || overSlider) ? AppCursors.Hand : AppCursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverClose || !string.IsNullOrEmpty(hoverKey) || hoverCarouselIdx >= 0)
        {
            hoverClose = false;
            hoverKey = "";
            hoverCarouselIdx = -1;
            if (!dragWin && !draggingSlider && !draggingCarousel) Cursor = AppCursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (closeBtnRect.Contains(e.Location)) { Hide(); return; }
        if (headerRect.Contains(e.Location))
        {
            dragWin = true;
            dragStartScreen = Cursor.Position;
            dragOrigLoc = Location;
            Capture = true;
            return;
        }
        if (e.Y <= headerRect.Bottom) return;

        if (!carouselViewportRect.IsEmpty && carouselViewportRect.Contains(e.Location))
        {
            draggingCarousel = true;
            carouselDragStartX = e.X;
            carouselDragStartScroll = carouselScrollX;
            Capture = true;
            return;
        }
        if (!sliderTrackRect.IsEmpty && sliderTrackRect.Contains(e.Location))
        {
            draggingSlider = true;
            Capture = true;
            UpdateSliderFromX(e.X);
            return;
        }
        string hk = HitInteractiveKey(e.Location);
        if (!string.IsNullOrEmpty(hk))
        {
            pressKey = hk;
            if (hk.StartsWith("conn:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hk.Substring(5), out idx))
                {
                    connPressIdx = idx;
                    SetConnPress(idx, 1f);
                }
            }
            Capture = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (connPressIdx >= 0)
        {
            SetConnPress(connPressIdx, 0f);
            connPressIdx = -1;
        }
        if (draggingCarousel)
        {
            int dx = Math.Abs(e.X - carouselDragStartX);
            if (!carouselUncontained && lastCarouselMetrics.MaxScroll > 0 && dx >= 4)
                carouselScrollX = M3Carousel.SnapScroll(carouselScrollX, lastCarouselMetrics);
            else if (dx < 4 && hoverCarouselIdx >= 0)
                clickCount++;
            draggingCarousel = false;
            Capture = false;
            Invalidate();
            return;
        }
        if (!string.IsNullOrEmpty(pressKey))
        {
            string upKey = e.Y > headerRect.Bottom ? HitInteractiveKey(e.Location) : "";
            if (upKey == pressKey) HandleKeyActivation(upKey);
            pressKey = "";
            Capture = false;
            Invalidate();
            return;
        }
        if (dragWin || draggingSlider)
        {
            dragWin = false;
            draggingSlider = false;
            Capture = false;
        }
    }

    void HandleKeyActivation(string key)
    {
        if (key == "slAnim")
        {
            galleryAnimate = !galleryAnimate;
            SyncAnimSubscription();
            clickCount++;
            return;
        }
        if (key.StartsWith("slStyle:", StringComparison.Ordinal))
        {
            int idx;
            if (int.TryParse(key.Substring(8), out idx) && idx >= 0 && idx < SliderStyleNames.Length)
                gallerySliderStyle = idx;
            clickCount++;
            return;
        }
        if (key == "sbTone" || key == "sbAct" || key == "sbClose")
        {
            gallerySnackbarTone = (gallerySnackbarTone + 1) % 3;
            clickCount++;
            return;
        }
        if (key == "dlgAlert")
        {
            clickCount++;
            M3DialogForm.ShowAlert(
                this,
                "Material 3 Basic Dialog",
                "Uses M3DialogForm (28dp modal surface / SurfaceContainerLow window, 24dp padding, and M3Buttons actions).",
                "Confirm",
                "Cancel",
                false);
            return;
        }
        if (key == "dlgPrompt")
        {
            clickCount++;
            string val = Dialogs.Prompt(this, "M3 Input Prompt", "Edit label preview", galleryPromptValue);
            if (!string.IsNullOrEmpty(val)) galleryPromptValue = val;
            return;
        }
        if (key == "navMode")
        {
            galleryNavFloating = !galleryNavFloating;
            clickCount++;
            return;
        }
        if (key.StartsWith("nav:", StringComparison.Ordinal))
        {
            int raw;
            if (int.TryParse(key.Substring(4), out raw))
            {
                int dest = raw;
                if (galleryNavFloating)
                {
                    if (raw == 0) dest = 0;
                    else if (raw == 1) dest = 2;
                    else if (raw == 10) dest = 1;
                    else dest = -1;
                }
                if (dest >= 0 && dest <= 2)
                {
                    galleryNavTab = dest;
                    if (dest == 0 || dest == 2)
                    {
                        float to = dest == 2 ? 1f : 0f;
                        Anim.Run(Anim.K(this, "gnav"), galleryNavPillAnim, to, 220, Anim.OutQuart,
                            delegate(float v) { galleryNavPillAnim = v; Invalidate(); }, null);
                    }
                    clickCount++;
                }
            }
            return;
        }
        if (key.StartsWith("list:", StringComparison.Ordinal))
        {
            int lidx;
            if (int.TryParse(key.Substring(5), out lidx))
                gallerySelectedListRow = (gallerySelectedListRow == lidx) ? -1 : lidx;
            clickCount++;
            return;
        }
        if (key == "carMode")
        {
            carouselUncontained = !carouselUncontained;
            carouselScrollX = 0f;
            return;
        }
        if (key == "split:trail")
        {
            splitMenuOpen = !splitMenuOpen;
            float to = splitMenuOpen ? 180f : 0f;
            Anim.Run(Anim.K(this, "spdeg"), splitDeg, to, 220, Anim.Out, delegate(float v) { splitDeg = v; Invalidate(); }, null);
            clickCount++;
            return;
        }
        if (key.StartsWith("ico:", StringComparison.Ordinal))
        {
            int idx;
            if (int.TryParse(key.Substring(4), out idx) && idx >= 0 && idx < iconToggleState.Length)
                iconToggleState[idx] = !iconToggleState[idx];
            clickCount++;
            return;
        }
        if (key.StartsWith("conn:", StringComparison.Ordinal))
        {
            int idx;
            if (int.TryParse(key.Substring(5), out idx) && idx >= 0 && idx < connSegActive.Length)
                connSegActive[idx] = !connSegActive[idx];
            clickCount++;
            return;
        }
        clickCount++;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!carouselViewportRect.IsEmpty && carouselViewportRect.Contains(e.Location) && carouselMaxScroll > 0f)
        {
            float next = Math.Max(0f, Math.Min(carouselMaxScroll, carouselScrollX - e.Delta * 0.5f));
            if (!carouselUncontained)
                next = M3Carousel.SnapScroll(next, lastCarouselMetrics);
            if (Math.Abs(next - carouselScrollX) > 0.25f)
            {
                carouselScrollX = next;
                Invalidate();
            }
            return;
        }
        if (maxScrollY > 0)
        {
            int nextY = Math.Max(0, Math.Min(maxScrollY, scrollY - e.Delta / 2));
            if (nextY != scrollY)
            {
                scrollY = nextY;
                Invalidate();
            }
        }
    }

    void UpdateSliderFromX(int x)
    {
        if (sliderTrackRect.Width <= 0) return;
        float v = (float)M3Sliders.ValueFromX(sliderTrackRect, x, M3Sliders.DefaultHandleWidthPx(true));
        if (Math.Abs(v - sliderValue) > 0.002f)
        {
            sliderValue = v;
            if (!animSectionRect.IsEmpty)
                Invalidate(Rectangle.Inflate(animSectionRect, 4, 4));
            else
                Invalidate(new Rectangle(sliderTrackRect.X - 8, sliderTrackRect.Y - 12, sliderTrackRect.Width + 16, sliderTrackRect.Height + 24));
        }
    }
}
