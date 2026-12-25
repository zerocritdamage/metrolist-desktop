using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

// 1:1 port of ui/settings/SharedSettingsScreen.kt
class SItem
{
    public int Kind;                 // 0 section, 1 switch, 2 action, 3 picker, 4 status, 5 category nav, 6 storage bar
    public string Icon = "", Title = "", Sub = "", Btn = "", Value = "";
    public bool On, Loading, Danger, Disabled;
    public string[] Opts;
    public Color[] Swatches;
    public int Sel;
    public long UsedBytes, LimitBytes;
    public Action Click;
    public Action<bool> Toggled;
    public Action<int> Chosen;
    public float Knob;
}

partial class SettingsView : Control, IUiComponent, IMemoryTrimmable
{
    static Font SecFont { get { return Theme.PxFont("Segoe UI Semibold", 8.2f); } }
    static Font TitleFont { get { return Theme.PxFont("Segoe UI Semibold", 9.0f); } }
    static Font SubFont { get { return Theme.PxFont("Segoe UI", 7.8f); } }
    static Font BadgeFont { get { return Theme.PxFont("Segoe UI Semibold", 7.8f); } }

    public void RefreshScale()
    {
        if (searchTb != null) searchTb.Font = Theme.PxFont("Segoe UI", 9.5f);
        itemsVer++;
        lastLayoutW = -1;
        ClearGpuTiles();
        LayoutSearchBox();
        if (items != null && items.Count > 0) RecalcLayout();
        Invalidate();
    }

    List<SItem> items = new List<SItem>();
    List<SItem> baseItems = new List<SItem>();
    List<SItem> categories = new List<SItem>();
    int[] tops = new int[1];
    int[] hts = new int[0];
    int[] titleHts = new int[0];
    int[] subHts = new int[0];
    int scroll, scrollTarget, contentH, bottomContentPad, hover = -1, pressIdx = -1, lastLayoutW, itemsVer;
    readonly AnimMorph pressMorph;
    bool morphHeldBySheet;
    int hoverCat = -1;
    int hoverSwitch = -1, pressSwitch = -1;
    int hoverTrash = -1, pressTrash = -1;
    readonly TouchScroller touchScroll = new TouchScroller();
    bool anyLoading, hasLivePreview, hasPinnedLyricsPreview;
    float enterAnim = 1f;
    Stopwatch sw = Stopwatch.StartNew();
    Func<float, bool> animSub;
    float loadingShimmerAccum = 0f;

    TextBox searchTb = new CueTextBox();
    string searchQuery = "";
    bool suppressSearch = false;

    public bool ShowSearchBar = true;
    public int SelectedCategoryIndex = 0;
    public Action<int> CategorySelected = null;
    public Func<List<SItem>> SearchItemsProvider = null;
    public Action<string, string[], Color[], int, Action<int>> ChoicePickerRequested = null;

    public SettingsView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;

        searchTb.BorderStyle = BorderStyle.None;
        searchTb.Font = Theme.PxFont("Segoe UI", 9.5f);
        searchTb.BackColor = Theme.SurfaceContainerHighest;
        searchTb.ForeColor = Theme.Text;
        searchTb.Visible = false;
        searchTb.TextChanged += delegate
        {
            if (suppressSearch) return;
            searchQuery = searchTb.Text.Trim();
            Invalidate();
            ApplySearchFilter();
        };
        searchTb.GotFocus += delegate { Invalidate(); };
        searchTb.LostFocus += delegate
        {
            if (string.IsNullOrEmpty(searchTb.Text))
                searchTb.Visible = false;
            Invalidate();
        };
        Controls.Add(searchTb);
        pressMorph = new AnimMorph(this, "pressMorph", delegate { Invalidate(); });
    }

    public bool IsTwoPane { get { return false; } }

    public int ScrollOffset { get { return scroll; } }
    public int ContentVersion { get { return itemsVer; } }
    public int ScrollMax { get { return Math.Max(0, contentH - Math.Max(40, Height - TopStartY())); } }

    public bool IsScrolling { get { return Anim.IsRunning(Anim.K(this, "scroll")); } }
    public event Action Scrolled;

    void EnsureSettingsAnimSubscribed()
    {
        if (animSub == null)
            animSub = StepSettingsAnimFrame;
        Anim.Subscribe(animSub, Anim.RateTier.Ambient);
    }

    bool StepSettingsAnimFrame(float dt)
    {
        if (IsDisposed || !IsHandleCreated || !Visible || (!anyLoading && !hasLivePreview))
            return false;
        if (anyLoading)
        {
            loadingShimmerAccum += dt;
            float step = Anim.EcoMode ? 0.050f : 0.033f;
            if (loadingShimmerAccum >= step)
            {
                loadingShimmerAccum = 0f;
                Invalidate();
            }
            return true;
        }
        loadingShimmerAccum = 0f;
        if (hasPinnedLyricsPreview && string.IsNullOrEmpty(searchQuery))
        {
            int prevY = (ShowSearchBar ? Dimensions.Dp(70) : Dimensions.Dp(8)) - scroll;
            Rectangle prevRect = new Rectangle(X0(), prevY, ContentW(), Dimensions.Dp(178));
            return StepPreviewAnimation(dt, prevRect);
        }
        return false;
    }

    void NotifyScrolled()
    {
        if (hasPinnedLyricsPreview && string.IsNullOrEmpty(searchQuery) && Visible) Anim.Wake();
        Action cb = Scrolled;
        if (cb != null) cb();
    }

    public int BottomContentPad
    {
        get { return bottomContentPad; }
        set
        {
            int next = Math.Max(0, value);
            if (bottomContentPad == next) return;
            bottomContentPad = next;
            if (items != null) RecalcLayout();
        }
    }

    public void ScrollByWheel(int delta)
    {
        int max = ScrollMax;
        Anim.SmoothScroll(this, "scroll", scroll, ref scrollTarget, -delta * 0.9f, max, 230,
            delegate(int v) { scroll = v; LayoutSearchBox(); Invalidate(); NotifyScrolled(); });
    }

    int TopStartY()
    {
        int y = ShowSearchBar ? Dimensions.Dp(70) : Dimensions.Dp(8);
        if (hasPinnedLyricsPreview && string.IsNullOrEmpty(searchQuery))
            y += Dimensions.Dp(188);
        return y;
    }
    int PaneLeft() { return IsTwoPane ? Dimensions.Dp(248) : 0; }
    int ContentW()
    {
        int avail = Math.Max(240, Width - PaneLeft());
        return Math.Max(240, Math.Min(avail - Dimensions.Dp(32), 720));
    }
    int X0()
    {
        int avail = Math.Max(240, Width - PaneLeft());
        return PaneLeft() + Math.Max(Dimensions.Dp(16), (avail - ContentW()) / 2);
    }

    Rectangle SearchBarRect()
    {
        if (!ShowSearchBar) return Rectangle.Empty;
        return new Rectangle(X0(), Dimensions.Dp(8) - scroll, ContentW(), Dimensions.Dp(56));
    }

    void LayoutSearchBox()
    {
        if (!ShowSearchBar)
        {
            if (searchTb.Visible) searchTb.Visible = false;
            return;
        }
        Rectangle sr = SearchBarRect();
        bool wantVis = (searchTb.Focused || !string.IsNullOrEmpty(searchTb.Text)) && sr.Bottom > 0;
        if (!wantVis)
        {
            if (searchTb.Visible) searchTb.Visible = false;
            return;
        }
        if (searchTb.BackColor != Theme.SurfaceContainerHighest) searchTb.BackColor = Theme.SurfaceContainerHighest;
        if (searchTb.ForeColor != Theme.Text) searchTb.ForeColor = Theme.Text;
        int leftPad = Dimensions.Dp(48);
        int rightReserve = Dimensions.Dp(84);
        Rectangle targetBounds = new Rectangle(
            sr.X + leftPad,
            sr.Y + Math.Max(4, (sr.Height - searchTb.Height) / 2),
            Math.Max(60, sr.Width - rightReserve),
            searchTb.Height);
        if (searchTb.Bounds != targetBounds)
            searchTb.Bounds = targetBounds;
        if (!searchTb.Visible) searchTb.Visible = true;
    }

    public void SetCategories(List<SItem> cats, int selIdx)
    {
        categories = cats ?? new List<SItem>();
        SelectedCategoryIndex = Math.Max(0, Math.Min(Math.Max(0, categories.Count - 1), selIdx));
        Invalidate();
    }

    public void AnimateEnter()
    {
        enterAnim = 0f;
        string k = Anim.K(this, "enter");
        Anim.Run(k, 0f, 1f, 210, Anim.OutQuart, delegate(float v) { if (IsDisposed) { Anim.Cancel(k); return; } enterAnim = v; Invalidate(); }, null);
    }

    void ApplySearchFilter()
    {
        if (string.IsNullOrEmpty(searchQuery))
        {
            SetItemsCore(baseItems, false);
            return;
        }
        if (SearchItemsProvider == null) return;
        List<SItem> all = SearchItemsProvider();
        List<SItem> filtered = new List<SItem>();
        string q = searchQuery;
        SItem pendingSec = null;
        for (int i = 0; i < all.Count; i++)
        {
            SItem it = all[i];
            if (it.Kind == 7 || it.Kind == 8) continue;
            if (it.Kind == 0) { pendingSec = it; continue; }
            bool hit = (!string.IsNullOrEmpty(it.Title) && it.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                       (!string.IsNullOrEmpty(it.Sub) && it.Sub.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            if (hit)
            {
                if (pendingSec != null) { filtered.Add(pendingSec); pendingSec = null; }
                filtered.Add(it);
            }
        }
        SetItemsCore(filtered, false);
    }

    public void HoldActiveMorph()
    {
        if (pressMorph.ActiveIndex < 0) return;
        morphHeldBySheet = true;
        pressMorph.Pause();
    }

    public void ReleaseHeldMorph()
    {
        if (!morphHeldBySheet) return;
        morphHeldBySheet = false;
        pressMorph.Release();
    }

    public void ClearSearchQuiet()
    {
        suppressSearch = true;
        searchTb.Text = "";
        searchQuery = "";
        if (!searchTb.Focused) searchTb.Visible = false;
        suppressSearch = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (animSub != null) Anim.Unsubscribe(animSub);
            Anim.Cancel(Anim.K(this, "enter"));
            Anim.Cancel(Anim.K(this, "scroll"));
            pressMorph.Cancel();
            DisposeGpuResources();
        }
        base.Dispose(disposing);
    }

    bool HasIcon(SItem it) { return !string.IsNullOrEmpty(it.Icon); }
    int TextLeftPad(SItem it) { return HasIcon(it) ? Dimensions.Dp(54) : Dimensions.Dp(18); }

    int StatWidth(SItem it)
    {
        if (it.Loading) return Dimensions.Dp(100);
        if (string.IsNullOrEmpty(it.Value)) return 0;
        return Math.Min(Dimensions.Dp(160), (int)Math.Ceiling(Txt.Measure(it.Value, BadgeFont)) + Dimensions.Dp(14));
    }

    int RightPad(SItem it)
    {
        if (it.Kind == 1) return HasTwoTargetSwitch(it) ? Dimensions.Dp(84) : Dimensions.Dp(68);
        if (it.Kind == 2)
        {
            if (string.IsNullOrEmpty(it.Btn)) return Dimensions.Dp(38);
            int bw = (int)Math.Max(Dimensions.Dp(70), Txt.Measure(it.Btn, BadgeFont) + Dimensions.Dp(22));
            return bw + Dimensions.Dp(26);
        }
        if (it.Kind == 3)
        {
            string optLbl = (it.Opts != null && it.Sel >= 0 && it.Sel < it.Opts.Length) ? (it.Opts[it.Sel] ?? "") : "";
            int swExtra = (it.Swatches != null && it.Sel >= 0 && it.Sel < it.Swatches.Length) ? Dimensions.Dp(14) : 0;
            int optW = (int)Math.Ceiling(Txt.Measure(optLbl, BadgeFont)) + swExtra + Dimensions.Dp(48);
            return Math.Min(Dimensions.Dp(175), Math.Max(Dimensions.Dp(64), optW));
        }
        if (it.Kind == 5) return Dimensions.Dp(38);
        if (it.Kind == 4) return Math.Max(Dimensions.Dp(38), StatWidth(it) + Dimensions.Dp(26));
        return Dimensions.Dp(20);
    }

    string DisplaySub(SItem it)
    {
        return it.Sub ?? "";
    }

    int TextWidth(SItem it) { return Math.Max(80, ContentW() - TextLeftPad(it) - RightPad(it)); }

    int CalcTextBlockHeight(Graphics g, string text, Font font, int textW, float maxLines, int fallbackH)
    {
        if (string.IsNullOrEmpty(text)) return fallbackH;
        try
        {
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Trimming = StringTrimming.EllipsisWord;
                float oneLine = Math.Max(1f, g.MeasureString("Ag", font, new SizeF(textW, 1000f), sf).Height);
                SizeF sz = g.MeasureString(text, font, new SizeF(textW, 1000f), sf);
                return (int)Math.Ceiling(Math.Min(maxLines * oneLine, Math.Max(oneLine, sz.Height)));
            }
        }
        catch { return fallbackH; }
    }

    int CalcTitleHeight(Graphics g, SItem it)
    {
        return CalcTextBlockHeight(g, it.Title, TitleFont, TextWidth(it), 2.05f, Dimensions.Dp(19));
    }

    int CalcSubHeight(Graphics g, SItem it)
    {
        string s = DisplaySub(it);
        if (string.IsNullOrEmpty(s)) return 0;
        return CalcTextBlockHeight(g, s, SubFont, TextWidth(it), 3.05f, Dimensions.Dp(17));
    }

    void RecalcLayout()
    {
        LayoutSearchBox();
        if (items == null) return;
        tops = new int[items.Count + 1];
        hts = new int[items.Count];
        titleHts = new int[items.Count];
        subHts = new int[items.Count];
        int y = 4;
        using (Bitmap mb = new Bitmap(1, 1))
        using (Graphics mg = Graphics.FromImage(mb))
        {
            for (int i = 0; i < items.Count; i++)
            {
                SItem it = items[i];
                int th = it.Kind == 0 ? Dimensions.Dp(20) : CalcTitleHeight(mg, it);
                int sh = it.Kind == 0 ? 0 : CalcSubHeight(mg, it);
                titleHts[i] = th;
                subHts[i] = sh;
                int h;
                if (it.Kind == 0) h = Dimensions.Dp(32);
                else if (it.Kind == 5) h = Math.Max(Dimensions.Dp(72), string.IsNullOrEmpty(it.Sub) ? (th + Dimensions.Dp(32)) : (th + sh + Dimensions.Dp(24)));
                else if (it.Kind == 6) h = Dimensions.Dp(82);
                else if (it.Kind == 7) h = Dimensions.Dp(178);
                else if (it.Kind == 8) h = Dimensions.Dp(96);
                else h = Math.Max(Dimensions.Dp(72), sh == 0 ? (th + Dimensions.Dp(30)) : (th + sh + Dimensions.Dp(24)));
                tops[i] = y;
                hts[i] = h;
                y += h;
            }
        }
        tops[items.Count] = y;
        contentH = y + Dimensions.Dp(22) + bottomContentPad;
        lastLayoutW = Width;
        Clamp();
    }

    public void SetItems(List<SItem> list, bool keepScroll)
    {
        baseItems = list ?? new List<SItem>();
        if (!string.IsNullOrEmpty(searchQuery)) ClearSearchQuiet();
        SetItemsCore(list, keepScroll);
    }

    void SetItemsCore(List<SItem> list, bool keepScroll)
    {
        List<SItem> prevItems = keepScroll ? items : null;
        string activeMorphTitle = (prevItems != null && pressMorph.ActiveIndex >= 0 && pressMorph.ActiveIndex < prevItems.Count)
            ? prevItems[pressMorph.ActiveIndex].Title : null;
        int remapIdx = -1;
        List<SItem> raw = list ?? new List<SItem>();
        List<SItem> body = new List<SItem>(raw.Count);
        anyLoading = false;
        hasLivePreview = false;
        hasPinnedLyricsPreview = false;
        for (int i = 0; i < raw.Count; i++)
        {
            SItem it = raw[i];
            if (it.Kind == 7 && string.IsNullOrEmpty(searchQuery))
            {
                hasPinnedLyricsPreview = true;
                hasLivePreview = true;
                continue;
            }
            float targetKnob = it.On ? 1f : 0f;
            it.Knob = targetKnob;
            if (prevItems != null && it.Kind == 1 && !string.IsNullOrEmpty(it.Title))
            {
                for (int pi = 0; pi < prevItems.Count; pi++)
                {
                    SItem oldIt = prevItems[pi];
                    if (oldIt.Kind == 1 && string.Equals(oldIt.Title, it.Title, StringComparison.Ordinal))
                    {
                        if (Math.Abs(oldIt.Knob - targetKnob) > 0.005f)
                        {
                            Anim.Cancel(Anim.K(oldIt, "knob"));
                            it.Knob = oldIt.Knob;
                            SItem cap = it;
                            string kk = Anim.K(it, "knob");
                            Anim.Run(kk, cap.Knob, targetKnob, 200, Anim.InOut,
                                delegate(float v) { if (IsDisposed) { Anim.Cancel(kk); return; } cap.Knob = v; Invalidate(); }, null);
                        }
                        break;
                    }
                }
            }
            if (activeMorphTitle != null && remapIdx < 0 && string.Equals(it.Title, activeMorphTitle, StringComparison.Ordinal))
                remapIdx = body.Count;
            if (it.Loading) anyLoading = true;
            if (it.Kind == 7) hasLivePreview = true;
            body.Add(it);
        }
        items = body;
        itemsVer++;
        ClearGpuTiles();
        RecalcLayout();
        hover = -1;
        pressIdx = -1;
        pressSwitch = -1;
        hoverTrash = -1;
        pressTrash = -1;
        if (activeMorphTitle != null) pressMorph.Remap(remapIdx);
        else pressMorph.Cancel();
        if (!keepScroll)
        {
            morphHeldBySheet = false;
            Anim.ResetScroll(this, "scroll", ref scroll, ref scrollTarget);
        }
        Clamp();
        if (keepScroll && IsHandleCreated)
        {
            Point cp = PointToClient(Cursor.Position);
            if (ClientRectangle.Contains(cp)) UpdateHover(cp);
        }
        NotifyScrolled();
        bool needAnim = anyLoading || hasLivePreview;
        if (needAnim)
        {
            EnsureSettingsAnimSubscribed();
            Anim.Wake();
        }
        Invalidate();
    }

    void Clamp()
    {
        int viewH = Math.Max(40, Height - TopStartY());
        int max = Math.Max(0, contentH - viewH);
        Anim.ClampScroll(this, "scroll", ref scroll, ref scrollTarget, max);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutSearchBox();
        if (Width != lastLayoutW && items != null && items.Count > 0) RecalcLayout();
        else Clamp();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        ScrollByWheel(e.Delta);
        base.OnMouseWheel(e);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        Form f = FindForm();
        if (!Focused && f != null && !(f.ActiveControl is TextBoxBase) && !(f.ActiveControl is SearchBox)) Focus();
    }

    Rectangle CatItemRect(int idx)
    {
        return new Rectangle(Dimensions.Dp(12), Dimensions.Dp(46) + idx * Dimensions.Dp(46), Dimensions.Dp(224), Dimensions.Dp(42));
    }

    int CatIndexAt(Point pt)
    {
        if (!IsTwoPane || pt.X > Dimensions.Dp(244)) return -1;
        for (int i = 0; i < categories.Count; i++)
            if (CatItemRect(i).Contains(pt)) return i;
        return -1;
    }

    int IndexAt(int yy)
    {
        for (int i = 0; i < items.Count; i++)
            if (yy >= tops[i] && yy < tops[i + 1]) return i;
        return -1;
    }

    Rectangle CardRectAt(int i, int rowY)
    {
        int x0 = X0(), cw = ContentW();
        int h = hts[i];
        return new Rectangle(x0, rowY + 2, cw, h - 4);
    }

    Rectangle BtnRectAt(int i, int rowY)
    {
        SItem it = items[i];
        int w = (int)Math.Max(Dimensions.Dp(70), Txt.Measure(it.Btn, BadgeFont) + Dimensions.Dp(22));
        int h = Dimensions.Dp(28);
        int right = X0() + ContentW() - Dimensions.Dp(14);
        return new Rectangle(right - w, rowY + (hts[i] - h) / 2, w, h);
    }

    bool HasTwoTargetSwitch(SItem it)
    {
        return it != null && it.Kind == 1 && !it.Disabled && it.Click != null;
    }

    int SwitchDividerX(int i, int rowY)
    {
        return SwitchRectAt(i, rowY).Left - Dimensions.Dp(12);
    }

    bool IsInSwitchZone(int i, int rowY, Point p)
    {
        return p.X >= SwitchDividerX(i, rowY);
    }

    Rectangle SwitchRectAt(int i, int rowY)
    {
        int swW = Dimensions.Dp(46);
        int swH = Dimensions.Dp(26);
        int right = X0() + ContentW() - Dimensions.Dp(14);
        return new Rectangle(right - swW, rowY + (hts[i] - swH) / 2, swW, swH);
    }

    bool HasTrashAction(SItem it)
    {
        return it != null && it.Kind == 6 && !it.Disabled && it.Click != null;
    }

    Rectangle TrashRectAt(int i, int rowY)
    {
        int sz = Dimensions.Dp(36);
        int right = X0() + ContentW() - Dimensions.Dp(10);
        return new Rectangle(right - sz, rowY + (hts[i] - sz) / 2, sz, sz);
    }

    bool IsClickable(SItem it)
    {
        if (it.Disabled && !(it.Kind == 1 && it.Click != null)) return false;
        return it.Kind == 1 || it.Kind == 2 || it.Kind == 3 || it.Kind == 5;
    }

    void UpdateHover(Point p)
    {
        int ch = CatIndexAt(p);
        int idx = -1;
        if (ch < 0 && p.Y >= 0 && p.X >= X0() && p.X <= X0() + ContentW())
            idx = IndexAt(p.Y - TopStartY() + scroll);
        int nextSw = -1;
        int nextTrash = -1;
        if (idx >= 0)
        {
            int ry = TopStartY() + tops[idx] - scroll;
            if (HasTwoTargetSwitch(items[idx]) && IsInSwitchZone(idx, ry, p)) nextSw = idx;
            else if (HasTrashAction(items[idx]) && TrashRectAt(idx, ry).Contains(p)) nextTrash = idx;
        }
        bool hand = ch >= 0 || nextTrash >= 0 || (idx >= 0 && IsClickable(items[idx])) || (ShowSearchBar && SearchBarRect().Contains(p));
        Cursor = hand ? AppCursors.Hand : AppCursors.Default;
        if (idx != hover || ch != hoverCat || nextSw != hoverSwitch || nextTrash != hoverTrash)
        {
            hover = idx;
            hoverCat = ch;
            hoverSwitch = nextSw;
            hoverTrash = nextTrash;
            Invalidate();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int topS = TopStartY();
        int viewH = Math.Max(40, Height - topS);
        int maxS = Math.Max(0, contentH - viewH);
        if (touchScroll.Move(this, "scroll", e, ref scroll, ref scrollTarget, maxS,
            delegate
            {
                pressMorph.Release();
                pressIdx = -1;
                pressSwitch = -1;
                pressTrash = -1;
                hover = -1;
                hoverSwitch = -1;
                hoverTrash = -1;
                hoverCat = -1;
                Invalidate();
            },
            delegate { LayoutSearchBox(); Invalidate(); NotifyScrolled(); }))
        {
            base.OnMouseMove(e);
            return;
        }
        UpdateHover(e.Location);
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (!morphHeldBySheet) pressMorph.Release();
        hover = -1; hoverCat = -1; hoverSwitch = -1; hoverTrash = -1; pressIdx = -1; pressSwitch = -1; pressTrash = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }

        Rectangle sr = SearchBarRect();
        if (ShowSearchBar && sr.Contains(e.Location))
        {
            if (!string.IsNullOrEmpty(searchTb.Text) && e.X >= sr.Right - Dimensions.Dp(40))
            {
                ClearSearchQuiet();
                ApplySearchFilter();
            }
            else
            {
                searchTb.BackColor = Theme.SurfaceContainerHighest;
                searchTb.ForeColor = Theme.Text;
                searchTb.Visible = true;
                searchTb.Focus();
                LayoutSearchBox();
            }
            base.OnMouseDown(e);
            return;
        }

        Focus();
        int topS = TopStartY();
        int vH = Math.Max(40, Height - topS);
        int maxS = Math.Max(0, contentH - vH);

        int catHit = CatIndexAt(e.Location);
        if (catHit >= 0)
        {
            SelectedCategoryIndex = catHit;
            ClearSearchQuiet();
            if (CategorySelected != null) CategorySelected(catHit);
            Invalidate();
            base.OnMouseDown(e);
            return;
        }

        if (e.Y >= 0 && e.X >= X0() && e.X <= X0() + ContentW())
        {
            int idx = IndexAt(e.Y - TopStartY() + scroll);
            if (idx >= 0 && HasTrashAction(items[idx]) && TrashRectAt(idx, TopStartY() + tops[idx] - scroll).Contains(e.Location))
            {
                pressTrash = idx;
                Invalidate();
            }
            else if (idx >= 0 && IsClickable(items[idx]))
            {
                pressIdx = idx;
                pressSwitch = (HasTwoTargetSwitch(items[idx]) && IsInSwitchZone(idx, TopStartY() + tops[idx] - scroll, e.Location)) ? idx : -1;
                if (pressSwitch != idx) pressMorph.Press(idx);
                Invalidate();
            }
        }
        touchScroll.Begin(this, "scroll", e.Location, scroll, maxS);
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        int topS = TopStartY();
        int vH = Math.Max(40, Height - topS);
        int maxS = Math.Max(0, contentH - vH);
        if (touchScroll.End(this, "scroll", ref scroll, ref scrollTarget, maxS,
            delegate(int v) { scroll = v; LayoutSearchBox(); Invalidate(); NotifyScrolled(); }))
        {
            pressIdx = -1;
            pressSwitch = -1;
            pressTrash = -1;
            UpdateHover(e.Location);
            Invalidate();
            base.OnMouseUp(e);
            return;
        }

        int wasPressed = pressIdx;
        int wasPressSw = pressSwitch;
        int wasPressTrash = pressTrash;
        pressIdx = -1;
        pressSwitch = -1;
        pressTrash = -1;
        if (e.Button == MouseButtons.Left && wasPressTrash >= 0 && wasPressTrash < items.Count)
        {
            Invalidate();
            int hitIdx = (e.Y >= 0 && e.X >= X0() && e.X <= X0() + ContentW()) ? IndexAt(e.Y - TopStartY() + scroll) : -1;
            if (hitIdx == wasPressTrash && HasTrashAction(items[wasPressTrash]) &&
                TrashRectAt(wasPressTrash, TopStartY() + tops[wasPressTrash] - scroll).Contains(e.Location))
            {
                if (Capture) Capture = false;
                items[wasPressTrash].Click();
            }
            base.OnMouseUp(e);
            return;
        }
        bool inClickedItem = e.Button == MouseButtons.Left && wasPressed >= 0 &&
            e.Y >= 0 && e.X >= X0() && e.X <= X0() + ContentW() &&
            IndexAt(e.Y - TopStartY() + scroll) == wasPressed && wasPressed < items.Count;
        if (inClickedItem)
        {
            morphHeldBySheet = false;
            pressMorph.Pause();
        }
        else
        {
            morphHeldBySheet = false;
            pressMorph.Release();
        }
        Invalidate();

        if (Capture) Capture = false;
        if (inClickedItem)
        {
            int idx = wasPressed;
            SItem it = items[idx];
            if (it.Kind == 1)
            {
                if (it.Disabled)
                {
                    if (it.Click != null) it.Click();
                }
                else if (HasTwoTargetSwitch(it) && !(wasPressSw == idx && IsInSwitchZone(idx, TopStartY() + tops[idx] - scroll, e.Location)))
                {
                    it.Click();
                }
                else
                {
                    it.On = !it.On;
                    SItem cap = it;
                    string kk = Anim.K(it, "knob");
                    Anim.Run(kk, cap.Knob, cap.On ? 1f : 0f, 200, Anim.InOut, delegate(float v) { if (IsDisposed) { Anim.Cancel(kk); return; } cap.Knob = v; Invalidate(); }, null);
                    if (it.Toggled != null) it.Toggled(it.On);
                }
            }
            else if (!it.Disabled && (it.Kind == 2 || it.Kind == 5) && it.Click != null)
            {
                it.Click();
            }
            else if (!it.Disabled && it.Kind == 3 && it.Opts != null && it.Opts.Length > 0)
            {
                if (ChoicePickerRequested != null)
                {
                    SItem cap = it;
                    ChoicePickerRequested(it.Title, it.Opts, it.Swatches, it.Sel, delegate(int picked)
                    {
                        if (picked >= 0 && picked < cap.Opts.Length)
                        {
                            cap.Sel = picked;
                            Invalidate();
                            if (cap.Chosen != null) cap.Chosen(picked);
                        }
                    });
                }
                else
                {
                    int picked = Dialogs.Choose(FindForm(), it.Title, it.Opts, it.Sel, it.Swatches);
                    if (picked >= 0 && picked < it.Opts.Length)
                    {
                        it.Sel = picked;
                        Invalidate();
                        if (it.Chosen != null) it.Chosen(picked);
                    }
                }
            }
            if (!morphHeldBySheet) pressMorph.Release();
        }
        base.OnMouseUp(e);
    }

    public void OnThemeChanged()
    {
        if (BackColor != Theme.Bg) BackColor = Theme.Bg;
        itemsVer++;
        if (Visible)
        {
            if (searchTb != null)
            {
                if (searchTb.BackColor != Theme.SurfaceContainerHighest) searchTb.BackColor = Theme.SurfaceContainerHighest;
                if (searchTb.ForeColor != Theme.Text) searchTb.ForeColor = Theme.Text;
            }
            Invalidate();
        }
    }

    public void OnScaleChanged()
    {
        RefreshScale();
    }
}
