using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// In-app Lyrics Search (overlayMode == 7) & Choose the Lyrics Provider (overlayMode == 8)
// 1:1 parity with Android LyricsSearchDialog.kt & LyricsProviderDialog.kt inside PlayerView (no external window)
partial class PlayerView
{
    sealed class OverlayProviderRow
    {
        public LyricsCandidate Cand;
        public string ShortPreview = "";
        public string FullPreview = "";
        public bool PreviewExpanded;
        public Rectangle CardRect;
        public Rectangle ChevronRect;
    }

    sealed class OverlayProviderGroup
    {
        public string Provider = "";
        public readonly List<OverlayProviderRow> Rows = new List<OverlayProviderRow>();
        public bool Expanded;
        public Rectangle HeaderRect;
        public Rectangle ChevronRect;
    }

    // 7. In-app Search lyrics modal state
    TextBox tbLyrSearchTitle, tbLyrSearchArtist;
    Rectangle lyrSrchTitleBoxRect, lyrSrchTitleClrRect, lyrSrchArtistBoxRect, lyrSrchArtistClrRect;
    Rectangle lyrSrchCancelRect, lyrSrchGoRect;

    // 8. In-app Choose the lyrics provider modal state
    readonly List<OverlayProviderGroup> lyrPickGroups = new List<OverlayProviderGroup>();
    readonly Dictionary<string, string[]> lyrPickPreviewCache = new Dictionary<string, string[]>(StringComparer.Ordinal);
    bool lyrPickSearching = false;
    int lyrPickGen = 0;
    int lyrPickLayoutVer = 0;
    int lyrPickScrollY = 0;
    int lyrPickScrollTarget = 0;
    int lyrPickTotalH = 0;
    Rectangle lyrPickBodyRect, lyrPickCloseRect, lyrPickBackRect, lyrPickResetRect;
    int lyrPickHoverKind = 0; // 1=hdr, 2=hdrChev, 3=rowCard, 4=rowChev
    int lyrPickHoverGroup = -1, lyrPickHoverRow = -1;

    static readonly string[] LyrPickOrder =
    {
        "BetterLyrics", "LrcLib", "YouTube Music", "SimpMusic",
        "Paxsenix", "lrc.red", "Unison", "KuGou", "NetEase"
    };

    static int LyrPickRank(string provider)
    {
        for (int i = 0; i < LyrPickOrder.Length; i++)
            if (string.Equals(LyrPickOrder[i], provider, StringComparison.OrdinalIgnoreCase))
                return i;
        return LyrPickOrder.Length;
    }

    void EnsureLyricsSearchInputs()
    {
        if (tbLyrSearchTitle == null)
        {
            tbLyrSearchTitle = CreateInAppSearchBox();
            tbLyrSearchTitle.GotFocus += delegate { Invalidate(); };
            tbLyrSearchTitle.LostFocus += delegate { Invalidate(); };
            tbLyrSearchTitle.TextChanged += delegate { Invalidate(); };
            Controls.Add(tbLyrSearchTitle);
        }
        if (tbLyrSearchArtist == null)
        {
            tbLyrSearchArtist = CreateInAppSearchBox();
            tbLyrSearchArtist.GotFocus += delegate { Invalidate(); };
            tbLyrSearchArtist.LostFocus += delegate { Invalidate(); };
            Controls.Add(tbLyrSearchArtist);
        }
    }

    TextBox CreateInAppSearchBox()
    {
        TextBox tb = new CueTextBox();
        tb.BorderStyle = BorderStyle.None;
        tb.Font = Theme.Body;
        tb.Visible = false;
        tb.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                SubmitInAppLyricsSearch();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                CloseOverlay();
            }
        };
        return tb;
    }

    void HideInAppSearchInputs()
    {
        if (tbLyrSearchTitle != null && tbLyrSearchTitle.Visible) tbLyrSearchTitle.Visible = false;
        if (tbLyrSearchArtist != null && tbLyrSearchArtist.Visible) tbLyrSearchArtist.Visible = false;
    }

    public void OpenInAppLyricsSearchModal()
    {
        EnsureLyricsSearchInputs();
        string cleanT = LyricsService.CleanSearchTitle(Title ?? "", Artist ?? "");
        tbLyrSearchTitle.Text = !string.IsNullOrWhiteSpace(cleanT) ? cleanT : (Title ?? "").Trim();
        tbLyrSearchArtist.Text = (Artist ?? "").Trim();

        modalClosing = false;
        overlayMode = 7;
        hoverModalBtn = -1;
        modalAnim = 0f;
        int minStepMs = Anim.EcoMode ? 25 : 16;
        long lastMs = 0;
        Anim.Run(Anim.K(this, "modal"), 0f, 1f, 180, Anim.OutQuart,
            delegate(float v)
            {
                if (IsDisposed) return;
                modalAnim = v;
                long nowMs = clock.ElapsedMilliseconds;
                if (lastMs == 0 || (nowMs - lastMs) >= minStepMs || v >= 0.999f)
                {
                    lastMs = nowMs;
                    Invalidate();
                }
            },
            delegate
            {
                if (!IsDisposed) Invalidate();
                if (!modalClosing && overlayMode == 7 && tbLyrSearchTitle != null && !IsDisposed)
                {
                    tbLyrSearchTitle.Visible = true;
                    tbLyrSearchArtist.Visible = true;
                    tbLyrSearchTitle.Focus();
                    tbLyrSearchTitle.SelectionStart = tbLyrSearchTitle.Text.Length;
                }
            });
        Invalidate();
    }

    void SubmitInAppLyricsSearch()
    {
        string qt = tbLyrSearchTitle != null ? tbLyrSearchTitle.Text.Trim() : "";
        string qa = tbLyrSearchArtist != null ? tbLyrSearchArtist.Text.Trim() : "";
        if (qt.Length == 0) return;

        HideInAppSearchInputs();
        OpenInAppLyricsProviderPicker(qt, qa);
    }

    void OpenInAppLyricsProviderPicker(string qTitle, string qArtist)
    {
        modalClosing = false;
        HideInAppSearchInputs();
        overlayMode = 8;
        hoverModalBtn = -1;
        lyrPickHoverKind = 0;
        lyrPickHoverGroup = -1;
        lyrPickHoverRow = -1;
        Anim.ResetScroll(this, "lyrpickscroll", ref lyrPickScrollY, ref lyrPickScrollTarget);
        lyrPickTotalH = 0;
        lyrPickGroups.Clear();
        lyrPickPreviewCache.Clear();
        lyrPickLayoutVer++;
        lyrPickSearching = true;
        int myGen = ++lyrPickGen;

        Track hint = new Track
        {
            Title = qTitle,
            Artist = qArtist,
            Album = Album ?? "",
            Dur = DurationSec,
            Src = TrackSrc ?? ""
        };

        Anim.Wake();
        Invalidate();

        LyricsService.SearchCandidatesAsync(
            qTitle, qArtist, DurationSec, string.IsNullOrWhiteSpace(qArtist),
            delegate { return IsDisposed || overlayMode != 8 || myGen != lyrPickGen; },
            delegate(List<LyricsCandidate> cands, bool isDone)
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (IsDisposed || overlayMode != 8 || myGen != lyrPickGen) return;
                        ApplyInAppProviderResults(cands, !isDone);
                    }));
                }
                catch { }
            },
            hint);
    }

    static string OverlayCandKey(LyricsCandidate c)
    {
        if (c == null) return "";
        return (c.Provider ?? "") + "|" + (c.Title ?? "") + "|" + (c.Artist ?? "") + "|" + c.DurationSec + "|" + c.Synced + "|" + c.WordSynced;
    }

    void ApplyInAppProviderResults(List<LyricsCandidate> cands, bool searching)
    {
        lyrPickSearching = searching;
        Dictionary<string, bool> expGrps = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> expRows = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < lyrPickGroups.Count; i++)
        {
            OverlayProviderGroup g = lyrPickGroups[i];
            expGrps[g.Provider] = g.Expanded;
            for (int r = 0; r < g.Rows.Count; r++)
                if (g.Rows[r].PreviewExpanded) expRows.Add(OverlayCandKey(g.Rows[r].Cand));
        }

        Dictionary<string, OverlayProviderGroup> byP = new Dictionary<string, OverlayProviderGroup>(StringComparer.OrdinalIgnoreCase);
        if (cands != null)
        {
            for (int i = 0; i < cands.Count; i++)
            {
                LyricsCandidate c = cands[i];
                string pname = string.IsNullOrEmpty(c.Provider) ? "Other" : c.Provider;
                OverlayProviderGroup grp;
                if (!byP.TryGetValue(pname, out grp))
                {
                    grp = new OverlayProviderGroup();
                    grp.Provider = pname;
                    bool prev;
                    if (expGrps.TryGetValue(pname, out prev)) grp.Expanded = prev;
                    byP[pname] = grp;
                }
                string ck = OverlayCandKey(c);
                string[] cachedPrev;
                if (!lyrPickPreviewCache.TryGetValue(ck, out cachedPrev))
                {
                    string raw = c.Synced ? c.RawLrc : (c.RawPlain ?? c.RawLrc ?? "");
                    cachedPrev = new string[]
                    {
                        LyricsService.FormatCandidatePreview(raw, c.Synced, 5),
                        LyricsService.FormatCandidatePreview(raw, c.Synced, 80)
                    };
                    lyrPickPreviewCache[ck] = cachedPrev;
                }
                OverlayProviderRow row = new OverlayProviderRow();
                row.Cand = c;
                row.ShortPreview = cachedPrev[0];
                row.FullPreview = cachedPrev[1];
                row.PreviewExpanded = expRows.Contains(ck);
                grp.Rows.Add(row);
            }
        }

        lyrPickGroups.Clear();
        foreach (OverlayProviderGroup g in byP.Values) lyrPickGroups.Add(g);
        lyrPickGroups.Sort(delegate(OverlayProviderGroup a, OverlayProviderGroup b)
        {
            int ra = LyrPickRank(a.Provider);
            int rb = LyrPickRank(b.Provider);
            if (ra != rb) return ra.CompareTo(rb);
            return string.Compare(a.Provider, b.Provider, StringComparison.OrdinalIgnoreCase);
        });

        RelayoutInAppProviderPicker();
        if (lyrPickSearching) Anim.Wake();
        Invalidate();
    }

    static string OverlayTimingLabel(LyricsCandidate c)
    {
        if (c == null || !c.Synced) return "Unsynced lyrics";
        string lbl = c.WordSynced ? "Word-synced lyrics" : "Line-synced lyrics";
        return c.HasProviderRom ? (lbl + " \u00B7 Romaji") : lbl;
    }

    static string OverlayProviderCapabilities(List<OverlayProviderRow> rows)
    {
        bool w = false, l = false, p = false, rom = false;
        for (int i = 0; i < rows.Count; i++)
        {
            LyricsCandidate c = rows[i].Cand;
            if (c.HasProviderRom) rom = true;
            if (c.Synced && c.WordSynced) w = true;
            else if (c.Synced) l = true;
            else p = true;
        }
        string cap;
        if (w && l) cap = "Word-synced \u00B7 Line-synced lyrics";
        else if (w) cap = "Word-synced lyrics";
        else if (l && p) cap = "Line-synced \u00B7 Unsynced lyrics";
        else if (l) cap = "Line-synced lyrics";
        else cap = "Unsynced lyrics";
        if (rom) cap += " \u00B7 Romaji";
        if (rows.Count > 1) cap += " \u00B7 " + rows.Count;
        return cap;
    }

    void RelayoutInAppProviderPicker()
    {
        if (lyrPickBodyRect.Width <= 40) return;
        int cw = lyrPickBodyRect.Width - Dimensions.Dp(4);
        int y = 0;
        int hdrH = Dimensions.Dp(54);
        int gap = Dimensions.Dp(3);
        int chevSz = Dimensions.Dp(30);
        int padIn = Dimensions.Dp(8);

        using (Graphics mg = CreateGraphics())
        {
            for (int gi = 0; gi < lyrPickGroups.Count; gi++)
            {
                OverlayProviderGroup grp = lyrPickGroups[gi];
                grp.HeaderRect = new Rectangle(0, y, cw, hdrH);
                grp.ChevronRect = new Rectangle(cw - Dimensions.Dp(10) - chevSz, y + (hdrH - chevSz) / 2, chevSz, chevSz);
                y += hdrH;

                if (grp.Expanded)
                {
                    int childW = cw - padIn * 2;
                    for (int ri = 0; ri < grp.Rows.Count; ri++)
                    {
                        OverlayProviderRow row = grp.Rows[ri];
                        string prev = row.PreviewExpanded ? row.FullPreview : row.ShortPreview;
                        int textW = Math.Max(60, childW - Dimensions.Dp(40));
                        SizeF prevSz = mg.MeasureString(string.IsNullOrEmpty(prev) ? " " : prev, Theme.Small, textW);
                        int prevBoxH = Math.Max(Dimensions.Dp(28), (int)Math.Ceiling(prevSz.Height) + Dimensions.Dp(16));
                        int topMetaH = Dimensions.Dp(44);
                        int cardH = Dimensions.Dp(8) + topMetaH + Dimensions.Dp(4) + prevBoxH + Dimensions.Dp(8);
                        row.CardRect = new Rectangle(padIn, y, childW, cardH);
                        row.ChevronRect = new Rectangle(row.CardRect.Right - Dimensions.Dp(10) - chevSz, y + Dimensions.Dp(10), chevSz, chevSz);
                        y += cardH + gap;
                    }
                    y += Dimensions.Dp(6);
                }
                else
                {
                    for (int ri = 0; ri < grp.Rows.Count; ri++)
                    {
                        grp.Rows[ri].CardRect = Rectangle.Empty;
                        grp.Rows[ri].ChevronRect = Rectangle.Empty;
                    }
                }
                y += gap;
            }
        }
        lyrPickTotalH = y + Dimensions.Dp(8);
        lyrPickLayoutVer++;
        int maxS = Math.Max(0, lyrPickTotalH - Math.Max(1, lyrPickBodyRect.Height));
        Anim.ClampScroll(this, "lyrpickscroll", ref lyrPickScrollY, ref lyrPickScrollTarget, maxS);
    }

    // Draw 7. In-app Search lyrics modal
    void DrawLyricsSearchOverlay(Graphics g)
    {
        using (SolidBrush dimB = new SolidBrush(Color.FromArgb((int)(175 * modalAnim), 0, 0, 0)))
            g.FillRectangle(dimB, ClientRectangle);

        Color cardBg = SurfaceCol();
        Color cardHi = SurfaceHighCol();
        Color acc = AccentCol();
        Color onAcc = OnAccentCol();
        Color txt = TextCol();
        Color muted = MutedCol();

        int cardW = Math.Min(Dimensions.Dp(336), Width - Dimensions.Dp(28));
        int cardH = Dimensions.Dp(286);
        int yOff = (int)((1f - modalAnim) * Dimensions.Dp(16));
        modalCardRect = new Rectangle((Width - cardW) / 2, Math.Max(Dimensions.Dp(12), (Height - cardH) / 2 + yOff), cardW, cardH);

        using (GraphicsPath cp = Gfx.Round(modalCardRect, Dimensions.Dp(28)))
        using (SolidBrush cb = new SolidBrush(cardBg))
            g.FillPath(cb, cp);

        int pad = Dimensions.Dp(22);
        int y = modalCardRect.Y + Dimensions.Dp(20);
        float icoSz = Dimensions.DpF(22f);
        Ico.Draw(g, IK.Search, new RectangleF(modalCardRect.X + (cardW - icoSz) * 0.5f, y, icoSz, icoSz), muted);
        y += Dimensions.Dp(28);
        Txt.Draw(g, "Search lyrics", DialogTitleFont, txt, new RectangleF(modalCardRect.X, y, cardW, Dimensions.Dp(26)), 1);
        y += Dimensions.Dp(34);

        int boxW = cardW - pad * 2;
        int boxH = Dimensions.Dp(48);
        int clrSz = Dimensions.Dp(28);
        lyrSrchTitleBoxRect = new Rectangle(modalCardRect.X + pad, y, boxW, boxH);
        lyrSrchTitleClrRect = new Rectangle(lyrSrchTitleBoxRect.Right - clrSz - Dimensions.Dp(8), y + (boxH - clrSz) / 2, clrSz, clrSz);
        DrawInAppOutlinedField(g, lyrSrchTitleBoxRect, lyrSrchTitleClrRect, "Song title", tbLyrSearchTitle, cardBg, acc, txt, muted, hoverModalBtn == 1);
        y += boxH + Dimensions.Dp(14);

        lyrSrchArtistBoxRect = new Rectangle(modalCardRect.X + pad, y, boxW, boxH);
        lyrSrchArtistClrRect = new Rectangle(lyrSrchArtistBoxRect.Right - clrSz - Dimensions.Dp(8), y + (boxH - clrSz) / 2, clrSz, clrSz);
        DrawInAppOutlinedField(g, lyrSrchArtistBoxRect, lyrSrchArtistClrRect, "Song artist", tbLyrSearchArtist, cardBg, acc, txt, muted, hoverModalBtn == 2);

        if (!modalClosing && overlayMode == 7 && modalAnim >= 0.98f && tbLyrSearchTitle != null)
        {
            if (!tbLyrSearchTitle.Visible) { tbLyrSearchTitle.Visible = true; tbLyrSearchArtist.Visible = true; }
            PositionInAppTextBox(tbLyrSearchTitle, lyrSrchTitleBoxRect, lyrSrchTitleClrRect, cardBg, txt);
            PositionInAppTextBox(tbLyrSearchArtist, lyrSrchArtistBoxRect, lyrSrchArtistClrRect, cardBg, txt);
        }
        else
        {
            HideInAppSearchInputs();
        }

        int btnH = Dimensions.Dp(38);
        int btnY = modalCardRect.Bottom - btnH - Dimensions.Dp(18);
        int srchW = Dimensions.Dp(92), canW = Dimensions.Dp(86), bGap = Dimensions.Dp(10);
        lyrSrchGoRect = new Rectangle(modalCardRect.Right - pad - srchW, btnY, srchW, btnH);
        lyrSrchCancelRect = new Rectangle(lyrSrchGoRect.X - bGap - canW, btnY, canW, btnH);

        using (GraphicsPath cpCan = Gfx.Round(lyrSrchCancelRect, btnH / 2))
        {
            if (hoverModalBtn == 3)
            {
                using (SolidBrush hb = new SolidBrush(cardHi)) g.FillPath(hb, cpCan);
            }
            using (Pen ep = new Pen(OutlineCol(), 1.15f)) g.DrawPath(ep, cpCan);
        }
        Txt.Draw(g, "Cancel", Theme.SmallBold, acc, lyrSrchCancelRect, 1);

        bool canSearch = tbLyrSearchTitle != null && !string.IsNullOrWhiteSpace(tbLyrSearchTitle.Text);
        Color srchBg = canSearch ? (hoverModalBtn == 4 ? Theme.Hover(acc, onAcc, 0.12f) : acc) : cardHi;
        Color srchFg = canSearch ? onAcc : muted;
        using (GraphicsPath cpGo = Gfx.Round(lyrSrchGoRect, btnH / 2))
        using (SolidBrush sbGo = new SolidBrush(srchBg))
            g.FillPath(sbGo, cpGo);
        Txt.Draw(g, "Search", Theme.SmallBold, srchFg, lyrSrchGoRect, 1);
    }

    void DrawInAppOutlinedField(Graphics g, Rectangle boxR, Rectangle clrR, string label, TextBox tb, Color cardBg, Color acc, Color txt, Color muted, bool clrHot)
    {
        bool focused = tb != null && tb.Focused;
        Color borderCol = focused ? acc : OutlineCol();
        using (GraphicsPath fp = Gfx.Round(boxR, Dimensions.Dp(12)))
        using (Pen p = new Pen(borderCol, focused ? 1.7f : 1.1f))
            g.DrawPath(p, fp);

        float lblW = Txt.MeasureExact(label, Theme.Small) + Dimensions.DpF(10f);
        RectangleF lblMask = new RectangleF(boxR.X + Dimensions.Dp(12), boxR.Y - Dimensions.Dp(8), lblW, Dimensions.Dp(16));
        using (SolidBrush mb = new SolidBrush(cardBg))
            g.FillRectangle(mb, lblMask);
        Txt.Draw(g, label, Theme.Small, focused ? acc : muted, lblMask, 1);

        if (clrHot)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(40, txt)))
                g.FillEllipse(hb, clrR);
        }
        float xSz = Dimensions.DpF(14f);
        Ico.Draw(g, IK.Close, new RectangleF(clrR.X + (clrR.Width - xSz) * 0.5f, clrR.Y + (clrR.Height - xSz) * 0.5f, xSz, xSz), muted);
    }

    static void PositionInAppTextBox(TextBox tb, Rectangle boxR, Rectangle clrR, Color cardBg, Color txt)
    {
        if (tb == null) return;
        int tx = boxR.X + Dimensions.Dp(14);
        int tw = Math.Max(40, clrR.X - tx - Dimensions.Dp(4));
        int th = Math.Max(18, tb.PreferredHeight);
        int ty = boxR.Y + (boxR.Height - th) / 2 + 1;
        if (tb.Left != tx || tb.Top != ty || tb.Width != tw)
            tb.SetBounds(tx, ty, tw, th);
        if (tb.BackColor != cardBg) tb.BackColor = cardBg;
        if (tb.ForeColor != txt) tb.ForeColor = txt;
    }

    // Draw 8. In-app Choose the lyrics provider modal
    void DrawLyricsProviderGpuLoadingBar(Direct2DPresenter p)
    {
        if (p == null || overlayMode != 8 || !lyrPickSearching || lyrPickGroups.Count == 0 || lyrPickBodyRect.IsEmpty)
            return;
        Color acc = AccentCol();
        int barW = Math.Max(40, lyrPickBodyRect.Width - Dimensions.Dp(16));
        int barX = lyrPickBodyRect.X + Dimensions.Dp(8);
        int barY = lyrPickBodyRect.Bottom - Dimensions.Dp(8);
        float barH = Dimensions.DpF(4f);
        float r = barH * 0.5f;
        p.FillRoundedSolid(new RectangleF(barX, barY, barW, barH), r, Color.FromArgb(65, acc));
        float segW = Math.Max(26f, barW * 0.32f);
        float tPhase = (float)((clock.Elapsed.TotalSeconds * 0.85) % 1.0);
        float segX = barX - segW + tPhase * (barW + segW);
        float dL = Math.Max(barX, segX), dR = Math.Min(barX + barW, segX + segW);
        if (dR > dL)
            p.FillRoundedSolid(new RectangleF(dL, barY, dR - dL, barH), r, acc);
    }

    void DrawLyricsProviderPickerOverlay(Graphics g, bool skipGpuLoadingBar)
    {
        using (SolidBrush dimB = new SolidBrush(Color.FromArgb((int)(175 * modalAnim), 0, 0, 0)))
            g.FillRectangle(dimB, ClientRectangle);

        Color cardBg = SurfaceCol();
        Color cardHi = SurfaceHighCol();
        Color sec = SecContCol();
        Color acc = AccentCol();
        Color txt = TextCol();
        Color muted = MutedCol();

        int cardW = Math.Min(Dimensions.Dp(366), Width - Dimensions.Dp(24));
        int cardH = Math.Min(Dimensions.Dp(540), Height - Dimensions.Dp(42));
        modalCardRect = new Rectangle((Width - cardW) / 2, Math.Max(Dimensions.Dp(16), (Height - cardH) / 2), cardW, cardH);

        using (GraphicsPath cp = Gfx.Round(modalCardRect, Dimensions.Dp(28)))
        using (SolidBrush cb = new SolidBrush(cardBg))
            g.FillPath(cb, cp);

        int pad = Dimensions.Dp(18);
        int hdrTop = modalCardRect.Y + Dimensions.Dp(16);
        int btnSz = Dimensions.Dp(30);
        lyrPickBackRect = new Rectangle(modalCardRect.X + pad, hdrTop, btnSz, btnSz);
        lyrPickCloseRect = new Rectangle(modalCardRect.Right - pad - btnSz, hdrTop, btnSz, btnSz);

        if (hoverModalBtn == 1)
        {
            using (SolidBrush hb = new SolidBrush(cardHi)) g.FillEllipse(hb, lyrPickBackRect);
        }
        if (hoverModalBtn == 2)
        {
            using (SolidBrush hb = new SolidBrush(cardHi)) g.FillEllipse(hb, lyrPickCloseRect);
        }
        float bIco = Dimensions.DpF(18f);
        Ico.Draw(g, IK.Back, new RectangleF(lyrPickBackRect.X + (btnSz - bIco) * 0.5f, lyrPickBackRect.Y + (btnSz - bIco) * 0.5f, bIco, bIco), muted);
        Ico.Draw(g, IK.Close, new RectangleF(lyrPickCloseRect.X + (btnSz - bIco) * 0.5f, lyrPickCloseRect.Y + (btnSz - bIco) * 0.5f, bIco, bIco), muted);

        Txt.Draw(g, "Choose the lyrics provider", SheetItemTitleBold, txt,
            new RectangleF(lyrPickBackRect.Right + Dimensions.Dp(6), hdrTop, lyrPickCloseRect.X - lyrPickBackRect.Right - Dimensions.Dp(12), btnSz), 0);

        int bodyTop = hdrTop + btnSz + Dimensions.Dp(12);
        int bodyBot = modalCardRect.Bottom - Dimensions.Dp(62);
        Rectangle nextBody = new Rectangle(modalCardRect.X + pad, bodyTop, cardW - pad * 2, Math.Max(80, bodyBot - bodyTop));
        if (nextBody.Width != lyrPickBodyRect.Width || nextBody.X != lyrPickBodyRect.X || nextBody.Y != lyrPickBodyRect.Y)
        {
            lyrPickBodyRect = nextBody;
            RelayoutInAppProviderPicker();
        }
        else
        {
            lyrPickBodyRect = nextBody;
        }

        int resetH = Dimensions.Dp(38);
        lyrPickResetRect = new Rectangle(modalCardRect.X + pad, bodyBot + Dimensions.Dp(8), cardW - pad * 2, resetH);
        Color resetBg = hoverModalBtn == 3 ? Theme.Hover(cardHi, txt, 0.14f) : cardHi;
        RectangleF resetRf = new RectangleF(lyrPickResetRect.X, lyrPickResetRect.Y, lyrPickResetRect.Width, lyrPickResetRect.Height);
        using (SolidBrush rb = new SolidBrush(resetBg))
            Gfx.FillRoundF(g, resetRf, Dimensions.DpF(19f), rb);
        float rIco = Dimensions.DpF(16f);
        string resetLabel = "Reset to auto";
        int rLblW = (int)Math.Ceiling(g.MeasureString(resetLabel, Theme.Small).Width) + Dimensions.Dp(4);
        float totalRW = rIco + Dimensions.Dp(6) + rLblW;
        float rStartX = lyrPickResetRect.X + (lyrPickResetRect.Width - totalRW) * 0.5f;
        Ico.Draw(g, IK.Refresh, new RectangleF(rStartX, lyrPickResetRect.Y + (resetH - rIco) * 0.5f, rIco, rIco), txt);
        Txt.Draw(g, resetLabel, Theme.Small, txt,
            new RectangleF(rStartX + rIco + Dimensions.Dp(6), lyrPickResetRect.Y, rLblW + Dimensions.Dp(8), resetH), 0);

        if (lyrPickGroups.Count == 0)
        {
            if (lyrPickSearching)
            {
                float cx = lyrPickBodyRect.X + lyrPickBodyRect.Width * 0.5f;
                float cy = lyrPickBodyRect.Y + lyrPickBodyRect.Height * 0.42f;
                M3ProgressIndicators.DrawLoadingIndicator(g, cx, cy, Dimensions.DpF(20f), clock.Elapsed.TotalSeconds, acc);
                Txt.Draw(g, "Searching lyrics providers...", Theme.Small, muted,
                    new RectangleF(lyrPickBodyRect.X, cy + Dimensions.Dp(32), lyrPickBodyRect.Width, Dimensions.Dp(20)), 1);
            }
            else
            {
                Txt.Draw(g, "No lyrics found for this query.", Theme.Body, muted, lyrPickBodyRect, 1);
            }
            return;
        }

        GraphicsState clipState = g.Save();
        g.SetClip(lyrPickBodyRect);

        float outerR = Dimensions.DpF(18f);
        float innerR = Dimensions.DpF(5f);
        float childOuterR = Dimensions.DpF(14f);
        float childInnerR = Dimensions.DpF(4f);
        Color childBgBase = Theme.SurfaceContainer;
        Color lowestBg = Color.FromArgb(14, 15, 20);
        int baseX = lyrPickBodyRect.X;
        int baseY = lyrPickBodyRect.Y - lyrPickScrollY;
        float chevIco = Dimensions.DpF(17f);

        for (int gi = 0; gi < lyrPickGroups.Count; gi++)
        {
            OverlayProviderGroup grp = lyrPickGroups[gi];
            Rectangle hR = grp.HeaderRect;
            hR.Offset(baseX, baseY);

            int botY = hR.Bottom;
            if (grp.Expanded && grp.Rows.Count > 0)
                botY = grp.Rows[grp.Rows.Count - 1].CardRect.Bottom + baseY + Dimensions.Dp(8);
            RectangleF grpRf = new RectangleF(hR.X, hR.Y, hR.Width, Math.Max(hR.Height, botY - hR.Y));
            if (grpRf.Bottom < lyrPickBodyRect.Top || grpRf.Top > lyrPickBodyRect.Bottom) continue;

            bool hdrHot = lyrPickHoverGroup == gi && (lyrPickHoverKind == 1 || lyrPickHoverKind == 2);
            Color hdrBg = hdrHot ? Theme.Hover(cardHi, txt, 0.12f) : cardHi;
            M3Cards.DrawSegmentedItem(g, grpRf, gi == 0, gi == lyrPickGroups.Count - 1, outerR, innerR, hdrBg, 0f);

            int tx = hR.X + Dimensions.Dp(14);
            Rectangle chevR = grp.ChevronRect;
            chevR.Offset(baseX, baseY);
            int tw = Math.Max(40, chevR.X - tx - Dimensions.Dp(8));
            bool isActive = !string.IsNullOrEmpty(ActiveLyricsProvider) &&
                string.Equals(grp.Provider, ActiveLyricsProvider, StringComparison.OrdinalIgnoreCase);
            if (isActive)
            {
                int badgeW = Dimensions.Dp(52);
                int badgeH = Dimensions.Dp(18);
                int maxNameW = Math.Max(40, tw - badgeW - Dimensions.Dp(8));
                int nameW = Math.Max(40, Math.Min(maxNameW, (int)Math.Ceiling(g.MeasureString(grp.Provider, SheetItemTitleBold).Width) + Dimensions.Dp(4)));
                Txt.Draw(g, grp.Provider, SheetItemTitleBold, txt, new RectangleF(tx, hR.Y + Dimensions.Dp(8), nameW, Dimensions.Dp(20)), 0);
                RectangleF badgeRf = new RectangleF(tx + nameW + Dimensions.Dp(6), hR.Y + Dimensions.Dp(9), badgeW, badgeH);
                using (SolidBrush ab = new SolidBrush(Color.FromArgb(46, acc.R, acc.G, acc.B)))
                    Gfx.FillRoundF(g, badgeRf, badgeH * 0.5f, ab);
                Txt.Draw(g, "Active", Theme.Small, acc, badgeRf, 1);
            }
            else
            {
                Txt.Draw(g, grp.Provider, SheetItemTitleBold, txt, new RectangleF(tx, hR.Y + Dimensions.Dp(8), tw, Dimensions.Dp(20)), 0);
            }
            Txt.Draw(g, OverlayProviderCapabilities(grp.Rows), Theme.Small, muted, new RectangleF(tx, hR.Y + Dimensions.Dp(29), tw, Dimensions.Dp(16)), 0);

            Color cBg = (lyrPickHoverGroup == gi && lyrPickHoverKind == 2) ? Theme.Hover(sec, txt, 0.14f) : sec;
            using (SolidBrush cb2 = new SolidBrush(cBg)) g.FillEllipse(cb2, chevR);
            Ico.Draw(g, grp.Expanded ? IK.ChevronUp : IK.Down,
                new RectangleF(chevR.X + (chevR.Width - chevIco) * 0.5f, chevR.Y + (chevR.Height - chevIco) * 0.5f, chevIco, chevIco), txt);

            if (grp.Expanded)
            {
                for (int ri = 0; ri < grp.Rows.Count; ri++)
                {
                    OverlayProviderRow row = grp.Rows[ri];
                    Rectangle cr = row.CardRect;
                    cr.Offset(baseX, baseY);
                    if (cr.Bottom < lyrPickBodyRect.Top || cr.Top > lyrPickBodyRect.Bottom) continue;

                    bool rowHot = lyrPickHoverGroup == gi && lyrPickHoverRow == ri && lyrPickHoverKind == 3;
                    Color rBg = rowHot ? Theme.Hover(childBgBase, txt, 0.10f) : childBgBase;
                    M3Cards.DrawSegmentedItem(g, cr, ri == 0, ri == grp.Rows.Count - 1, childOuterR, childInnerR, rBg, 0f);

                    LyricsCandidate c = row.Cand;
                    List<string> hp = new List<string>();
                    if (!string.IsNullOrWhiteSpace(c.Title)) hp.Add(c.Title.Trim());
                    if (!string.IsNullOrWhiteSpace(c.Album)) hp.Add(c.Album.Trim());
                    if (!string.IsNullOrWhiteSpace(c.Artist)) hp.Add(c.Artist.Trim());
                    string headText = hp.Count > 0 ? string.Join(" - ", hp.ToArray()) : grp.Provider;
                    string metaText = (c.DurationSec > 0 ? Util.Fmt(c.DurationSec) + " · " : "") + OverlayTimingLabel(c);

                    Rectangle cChevR = row.ChevronRect;
                    cChevR.Offset(baseX, baseY);
                    int cTx = cr.X + Dimensions.Dp(10);
                    int cTw = Math.Max(40, cChevR.X - cTx - Dimensions.Dp(8));
                    Txt.Draw(g, headText, Theme.SmallBold, txt, new RectangleF(cTx, cr.Y + Dimensions.Dp(8), cTw, Dimensions.Dp(18)), 0);
                    Txt.Draw(g, metaText, Theme.Small, muted, new RectangleF(cTx, cr.Y + Dimensions.Dp(27), cTw, Dimensions.Dp(16)), 0);

                    Color ccBg = (lyrPickHoverGroup == gi && lyrPickHoverRow == ri && lyrPickHoverKind == 4) ? Theme.Hover(cardHi, txt, 0.14f) : cardHi;
                    using (SolidBrush cb3 = new SolidBrush(ccBg)) g.FillEllipse(cb3, cChevR);
                    Ico.Draw(g, row.PreviewExpanded ? IK.ChevronUp : IK.Down,
                        new RectangleF(cChevR.X + (cChevR.Width - chevIco) * 0.5f, cChevR.Y + (cChevR.Height - chevIco) * 0.5f, chevIco, chevIco), txt);

                    Rectangle prevBox = new Rectangle(cr.X + Dimensions.Dp(8), cr.Y + Dimensions.Dp(52), cr.Width - Dimensions.Dp(16), cr.Height - Dimensions.Dp(60));
                    if (prevBox.Height > 12)
                    {
                        using (SolidBrush lb = new SolidBrush(lowestBg)) Gfx.FillRoundF(g, prevBox, Dimensions.DpF(10f), lb);
                        string pTxt = row.PreviewExpanded ? row.FullPreview : row.ShortPreview;
                        if (!string.IsNullOrEmpty(pTxt))
                        {
                            RectangleF pRf = new RectangleF(prevBox.X + Dimensions.Dp(10), prevBox.Y + Dimensions.Dp(8), Math.Max(20, prevBox.Width - Dimensions.Dp(20)), Math.Max(14, prevBox.Height - Dimensions.Dp(16)));
                            using (SolidBrush tb = new SolidBrush(Color.FromArgb(228, txt)))
                            using (StringFormat sf = new StringFormat(StringFormatFlags.LineLimit))
                            {
                                sf.Trimming = StringTrimming.EllipsisWord;
                                g.DrawString(pTxt, Theme.Small, tb, pRf, sf);
                            }
                        }
                    }
                }
            }
        }

        if (!skipGpuLoadingBar && lyrPickSearching)
        {
            int barW = Math.Max(40, lyrPickBodyRect.Width - Dimensions.Dp(16));
            int barX = lyrPickBodyRect.X + Dimensions.Dp(8);
            int barY = lyrPickBodyRect.Bottom - Dimensions.Dp(8);
            float barH = Dimensions.DpF(4f);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(65, acc)))
                Gfx.FillRoundF(g, new RectangleF(barX, barY, barW, barH), barH * 0.5f, tb);
            float segW = Math.Max(26f, barW * 0.32f);
            float tPhase = (float)((clock.Elapsed.TotalSeconds * 0.85) % 1.0);
            float segX = barX - segW + tPhase * (barW + segW);
            float dL = Math.Max(barX, segX), dR = Math.Min(barX + barW, segX + segW);
            if (dR > dL)
            {
                using (SolidBrush ab = new SolidBrush(acc))
                    Gfx.FillRoundF(g, new RectangleF(dL, barY, dR - dL, barH), barH * 0.5f, ab);
            }
        }

        g.Restore(clipState);
    }

    void UpdateInAppProviderHover(Point pt)
    {
        int hm = -1;
        if (lyrPickBackRect.Contains(pt)) hm = 1;
        else if (lyrPickCloseRect.Contains(pt)) hm = 2;
        else if (lyrPickResetRect.Contains(pt)) hm = 3;

        int hk = 0, hg = -1, hr = -1;
        if (hm < 0 && lyrPickBodyRect.Contains(pt))
        {
            Point doc = new Point(pt.X - lyrPickBodyRect.X, pt.Y - lyrPickBodyRect.Y + lyrPickScrollY);
            for (int gi = 0; gi < lyrPickGroups.Count; gi++)
            {
                OverlayProviderGroup grp = lyrPickGroups[gi];
                if (grp.HeaderRect.Contains(doc))
                {
                    hg = gi;
                    hk = grp.ChevronRect.Contains(doc) ? 2 : 1;
                    break;
                }
                if (grp.Expanded)
                {
                    for (int ri = 0; ri < grp.Rows.Count; ri++)
                    {
                        OverlayProviderRow row = grp.Rows[ri];
                        if (row.CardRect.Contains(doc))
                        {
                            hg = gi;
                            hr = ri;
                            hk = row.ChevronRect.Contains(doc) ? 4 : 3;
                            break;
                        }
                    }
                    if (hk != 0) break;
                }
            }
        }

        if (hm != hoverModalBtn || hk != lyrPickHoverKind || hg != lyrPickHoverGroup || hr != lyrPickHoverRow)
        {
            hoverModalBtn = hm;
            lyrPickHoverKind = hk;
            lyrPickHoverGroup = hg;
            lyrPickHoverRow = hr;
            Invalidate();
        }
        Cursor = (hm > 0 || hk != 0) ? AppCursors.Hand : AppCursors.Default;
    }

    void HandleInAppProviderClick(Point pt)
    {
        if (!modalCardRect.Contains(pt)) { CloseOverlay(); return; }
        if (lyrPickCloseRect.Contains(pt)) { CloseOverlay(); return; }
        if (lyrPickBackRect.Contains(pt)) { OpenInAppLyricsSearchModal(); return; }
        if (lyrPickResetRect.Contains(pt))
        {
            CloseOverlay();
            if (LyricsRefetchRequested != null) BeginInvoke(LyricsRefetchRequested);
            return;
        }
        if (!lyrPickBodyRect.Contains(pt)) return;

        Point doc = new Point(pt.X - lyrPickBodyRect.X, pt.Y - lyrPickBodyRect.Y + lyrPickScrollY);
        for (int gi = 0; gi < lyrPickGroups.Count; gi++)
        {
            OverlayProviderGroup grp = lyrPickGroups[gi];
            if (grp.HeaderRect.Contains(doc))
            {
                grp.Expanded = !grp.Expanded;
                RelayoutInAppProviderPicker();
                UpdateInAppProviderHover(pt);
                Invalidate();
                return;
            }
            if (grp.Expanded)
            {
                for (int ri = 0; ri < grp.Rows.Count; ri++)
                {
                    OverlayProviderRow row = grp.Rows[ri];
                    if (row.ChevronRect.Contains(doc))
                    {
                        row.PreviewExpanded = !row.PreviewExpanded;
                        RelayoutInAppProviderPicker();
                        UpdateInAppProviderHover(pt);
                        Invalidate();
                        return;
                    }
                    if (row.CardRect.Contains(doc))
                    {
                        LyricsCandidate picked = row.Cand;
                        CloseOverlay();
                        if (LyricsCandidateSelected != null && picked != null)
                            BeginInvoke(LyricsCandidateSelected, picked);
                        return;
                    }
                }
            }
        }
    }
}
