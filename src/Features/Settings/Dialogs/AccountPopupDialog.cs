using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Material 3 Account popup modal matching upstream signed-in/guest flows and logout confirmation.
class AccountDialogOverlay : SheetOverlayBase
{
    public Action OnLoginClicked;
    public Action OnSignOutClicked;
    public Action OnSyncLibraryClicked;
    public Func<bool> IsSyncingLibrary;
    public Func<string> GetSyncStatusText;
    public Action<string> OnSwitchProfileClicked;
    public Action<string> OnRemoveProfileClicked;
    public Action OnIntegrationsClicked;
    public Action OnSettingsClicked;
    public Action OnStatisticsClicked;
    public Action OnDismissing;
    public Action OnClosed;

    static Font RowFont { get { return Theme.PxFont("Segoe UI Semibold", 10.2f); } }
    static Font SubFont { get { return Theme.PxFont("Segoe UI", 8.6f); } }
    static Font PillFont { get { return Theme.PxFont("Segoe UI Semibold", 8.6f); } }

    Rectangle cardRect, topCardRect;
    Rectangle loginRowRect, loginSubRowRect, signOutBtnRect, syncRowRect;
    Rectangle statsRowRect, integrationsRowRect, settingsRowRect;
    Rectangle confirmCardRect, confirmCancelRect, confirmLogoutRect;
    List<BrowserSessionService.SavedAccountProfile> _profiles = new List<BrowserSessionService.SavedAccountProfile>();
    List<Rectangle> _profileRects = new List<Rectangle>();
    List<Rectangle> _profileRemoveRects = new List<Rectangle>();

    int hoverId = -1; // 1=login, 3=signout, 4=sync, 6=integrations, 7=settings, 9=stats, 100+i=profile, 200+i=removeProfile
    int pressedId = -1;
    readonly AnimMorph rowPressMorph;
    bool confirmLogout;
    float confirmAnim;
    int confirmHover = -1; // 0=Cancel, 1=Log out

    static bool IsSegmentedRowHit(int hit)
    {
        return hit == 6 || hit == 7 || hit == 9 || (hit >= 100 && hit < 200);
    }

    public AccountDialogOverlay()
    {
        rowPressMorph = new AnimMorph(this, "rp", delegate { Invalidate(); });
    }

    public void RefreshProfiles()
    {
        List<BrowserSessionService.SavedAccountProfile> all = BrowserSessionService.GetSavedProfiles();
        List<BrowserSessionService.SavedAccountProfile> filtered = new List<BrowserSessionService.SavedAccountProfile>();
        bool signedIn = BrowserSessionService.IsAuthenticated;
        for (int i = 0; i < all.Count && filtered.Count < 3; i++)
        {
            if (signedIn && all[i].IsCurrent) continue;
            filtered.Add(all[i]);
        }
        _profiles = filtered;
    }

    public void ShowOverlay(Control host)
    {
        if (Visible && !closing)
        {
            BringToFront();
            Focus();
            return;
        }
        confirmLogout = false;
        confirmAnim = 0f;
        confirmHover = -1;
        RefreshProfiles();
        CaptureHostBackdrop(host);
        rowPressMorph.Cancel();
        pressedId = -1;
        hoverId = -1;
        AnimateSheetOpen("dlg", 0f, 180, null);
    }

    public override bool HandleEscape()
    {
        if (!Visible || closing) return false;
        if (confirmLogout)
        {
            SetConfirmLogout(false);
            return true;
        }
        CloseOverlay(false);
        return true;
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    public void CloseOverlay(bool immediate)
    {
        if (!Visible) return;
        hoverId = -1;
        pressedId = -1;
        rowPressMorph.Cancel();
        confirmHover = -1;
        confirmLogout = false;
        confirmAnim = 0f;
        Anim.Cancel(Anim.K(this, "dlgConf"));
        if (!immediate && closing) return;
        AnimateSheetClose("dlg", 150, immediate, true, delegate
        {
            hoverId = -1;
            confirmHover = -1;
            if (OnClosed != null) OnClosed();
        });
        if (!immediate && OnDismissing != null) OnDismissing();
    }

    void SetConfirmLogout(bool show)
    {
        if (confirmLogout == show && (show ? confirmAnim >= 0.99f : confirmAnim <= 0.01f)) return;
        confirmLogout = show;
        confirmHover = -1;
        Anim.Run(Anim.K(this, "dlgConf"), confirmAnim, show ? 1f : 0f, 150, Anim.OutQuart, delegate(float v)
        {
            if (IsDisposed) return;
            confirmAnim = v;
            Invalidate();
        }, null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            rowPressMorph.Cancel();
            Anim.Cancel(Anim.K(this, "dlg"));
            Anim.Cancel(Anim.K(this, "dlgConf"));
        }
        base.Dispose(disposing);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (closing) return;
        if (confirmLogout)
        {
            int nextC = confirmCancelRect.Contains(e.Location) ? 0 : (confirmLogoutRect.Contains(e.Location) ? 1 : -1);
            if (nextC != confirmHover)
            {
                confirmHover = nextC;
                Cursor = (nextC >= 0 || !confirmCardRect.Contains(e.Location)) ? AppCursors.Hand : AppCursors.Default;
                Invalidate();
            }
            return;
        }
        int hit = HitTest(e.Location);
        if (hit != hoverId)
        {
            hoverId = hit;
            if (pressedId >= 0)
            {
                if (hit != pressedId) rowPressMorph.Release();
                else if (e.Button == MouseButtons.Left) rowPressMorph.Press(pressedId);
            }
            Cursor = (hit >= 0 || !cardRect.Contains(e.Location)) ? AppCursors.Hand : AppCursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverId != -1 || pressedId != -1 || confirmHover != -1)
        {
            hoverId = -1;
            pressedId = -1;
            rowPressMorph.Release();
            confirmHover = -1;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || closing) return;
        Point pt = e.Location;
        if (confirmLogout)
        {
            if (confirmCancelRect.Contains(pt) || !confirmCardRect.Contains(pt))
            {
                SetConfirmLogout(false);
                return;
            }
            if (confirmLogoutRect.Contains(pt))
            {
                confirmLogout = false;
                confirmAnim = 0f;
                confirmHover = -1;
                if (OnSignOutClicked != null) OnSignOutClicked();
                RefreshProfiles();
                CloseOverlay(false);
                return;
            }
            return;
        }
        if (!cardRect.Contains(pt))
        {
            CloseOverlay();
            return;
        }
        int hit = HitTest(pt);
        if (IsSegmentedRowHit(hit))
        {
            pressedId = hit;
            rowPressMorph.Press(hit);
            Invalidate();
            return;
        }
        if (hit == 1)
        {
            CloseOverlay(true);
            if (OnLoginClicked != null) OnLoginClicked();
        }
        else if (hit == 3)
        {
            SetConfirmLogout(true);
        }
        else if (hit == 4)
        {
            if (OnSyncLibraryClicked != null) OnSyncLibraryClicked();
            Invalidate();
        }
        else if (hit >= 200 && hit < 200 + _profiles.Count)
        {
            int idx = hit - 200;
            string pid = _profiles[idx].Id;
            if (OnRemoveProfileClicked != null) OnRemoveProfileClicked(pid);
            RefreshProfiles();
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || closing) return;
        int wasPressed = pressedId;
        pressedId = -1;
        rowPressMorph.Release();
        Invalidate();
        if (wasPressed < 0 || HitTest(e.Location) != wasPressed) return;
        if (wasPressed >= 100 && wasPressed < 100 + _profiles.Count)
        {
            string pid = _profiles[wasPressed - 100].Id;
            CloseOverlay(true);
            if (OnSwitchProfileClicked != null) OnSwitchProfileClicked(pid);
        }
        else if (wasPressed == 6)
        {
            CloseOverlay(true);
            if (OnIntegrationsClicked != null) OnIntegrationsClicked();
        }
        else if (wasPressed == 7)
        {
            CloseOverlay(true);
            if (OnSettingsClicked != null) OnSettingsClicked();
        }
        else if (wasPressed == 9)
        {
            CloseOverlay(true);
            if (OnStatisticsClicked != null) OnStatisticsClicked();
        }
    }

    int HitTest(Point pt)
    {
        if (signOutBtnRect != Rectangle.Empty && signOutBtnRect.Contains(pt)) return 3;
        for (int i = 0; i < _profileRemoveRects.Count; i++)
            if (_profileRemoveRects[i].Contains(pt)) return 200 + i;
        for (int i = 0; i < _profileRects.Count; i++)
            if (_profileRects[i].Contains(pt)) return 100 + i;
        if (syncRowRect != Rectangle.Empty && syncRowRect.Contains(pt)) return 4;
        if (loginRowRect != Rectangle.Empty && loginRowRect.Contains(pt)) return 1;
        if (loginSubRowRect != Rectangle.Empty && loginSubRowRect.Contains(pt)) return 1;
        if (statsRowRect.Contains(pt)) return 9;
        if (integrationsRowRect.Contains(pt)) return 6;
        if (settingsRowRect.Contains(pt)) return 7;
        return -1;
    }

    void ComputeLayout()
    {
        bool signedIn = BrowserSessionService.IsAuthenticated;
        int profRows = _profiles != null ? _profiles.Count : 0;
        int cardW = Math.Max(Dimensions.Dp(268), Math.Min(Dimensions.Dp(344), Width - Dimensions.Dp(28)));
        int rowH = Dimensions.Dp(48);
        int topHeaderH = signedIn ? Dimensions.Dp(80) : Dimensions.Dp(78);
        int topSubH = Dimensions.Dp(42);
        int topUnifiedH = topHeaderH + topSubH;
        int savedRowH = Dimensions.Dp(42);
        int segGap = Dimensions.Dp(3);
        int savedBlockH = profRows > 0 ? (profRows * (savedRowH + segGap)) : 0;
        int sec2H = rowH * 3 + segGap * 2;
        int footerH = Dimensions.Dp(40);
        int pad = Dimensions.Dp(14);
        int gap = Dimensions.Dp(12);
        int cardH = pad + topUnifiedH + savedBlockH + gap + sec2H + footerH + pad;
        int cx = (Width - cardW) / 2;
        int cy = Math.Max(Dimensions.Dp(8), (Height - cardH) / 2);
        cardRect = new Rectangle(cx, cy, cardW, cardH);

        int innerX = cx + pad;
        int innerW = cardW - pad * 2;
        int y = cy + pad;

        topCardRect = new Rectangle(innerX, y, innerW, topUnifiedH);
        _profileRects.Clear();
        _profileRemoveRects.Clear();
        int remW = Dimensions.Dp(26);
        int remH = Dimensions.Dp(28);
        int remRightOff = Dimensions.Dp(34);

        if (signedIn)
        {
            loginRowRect = Rectangle.Empty;
            loginSubRowRect = Rectangle.Empty;
            int soSz = Dimensions.Dp(44);
            signOutBtnRect = new Rectangle(innerX + innerW - soSz - Dimensions.Dp(8), y + (topHeaderH - soSz) / 2, soSz, soSz);
            syncRowRect = new Rectangle(innerX, y + topHeaderH, innerW, topSubH);
            y += topUnifiedH;
        }
        else
        {
            signOutBtnRect = Rectangle.Empty;
            syncRowRect = Rectangle.Empty;
            loginRowRect = new Rectangle(innerX, y, innerW, topHeaderH);
            loginSubRowRect = new Rectangle(innerX, y + topHeaderH, innerW, topSubH);
            y += topUnifiedH;
        }

        for (int i = 0; i < profRows; i++)
        {
            y += segGap;
            Rectangle pr = new Rectangle(innerX, y, innerW, savedRowH);
            _profileRects.Add(pr);
            _profileRemoveRects.Add(new Rectangle(pr.Right - remRightOff, pr.Y + (savedRowH - remH) / 2, remW, remH));
            y += savedRowH;
        }
        y += gap;

        statsRowRect = new Rectangle(innerX, y, innerW, rowH);
        integrationsRowRect = new Rectangle(innerX, y + rowH + segGap, innerW, rowH);
        settingsRowRect = new Rectangle(innerX, y + (rowH + segGap) * 2, innerW, rowH);

        // Centered in-modal "Log out?" confirmation card
        int cw = Math.Max(Dimensions.Dp(236), Math.Min(cardW - Dimensions.Dp(24), Dimensions.Dp(290)));
        int ch = Dimensions.Dp(172);
        confirmCardRect = new Rectangle(cx + (cardW - cw) / 2, cy + (cardH - ch) / 2, cw, ch);
        int cPad = Dimensions.Dp(20);
        int cBtnH = Dimensions.Dp(34);
        int cBy = confirmCardRect.Bottom - Dimensions.Dp(14) - cBtnH;
        int outW = Math.Max(Dimensions.Dp(66), (int)Math.Ceiling(Txt.MeasureExact("Log out", Theme.BodyBold)) + Dimensions.Dp(22));
        int canW = Math.Max(Dimensions.Dp(62), (int)Math.Ceiling(Txt.MeasureExact("Cancel", Theme.BodyBold)) + Dimensions.Dp(22));
        confirmLogoutRect = new Rectangle(confirmCardRect.Right - cPad - outW, cBy, outW, cBtnH);
        confirmCancelRect = new Rectangle(confirmLogoutRect.Left - Dimensions.Dp(4) - canW, cBy, canW, cBtnH);
    }

    protected override bool SupportsGpuSheet { get { return true; } }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds, out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeLayout();
        bool ok = DescribeScaleModalGpu(cardRect, 8, 0.92f, 172f, 120f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);

        bool signedIn = BrowserSessionService.IsAuthenticated;
        string photoUrl = signedIn ? BrowserSessionService.AccountPhotoUrl : "";
        Bitmap av = !string.IsNullOrEmpty(photoUrl) ? ArtLoader.GetThumb("url:" + photoUrl) : null;
        int pAvSig = 0;
        for (int i = 0; i < _profiles.Count; i++)
        {
            Bitmap pb = !string.IsNullOrEmpty(_profiles[i].PhotoUrl) ? ArtLoader.GetThumb("url:" + _profiles[i].PhotoUrl) : null;
            if (pb != null) pAvSig = unchecked(pAvSig * 31 + pb.GetHashCode());
        }
        bool syncing = IsSyncingLibrary != null && IsSyncingLibrary();
        string syncSub = GetSyncStatusText != null ? (GetSyncStatusText() ?? "") : "";
        contentSig = string.Concat(
            Width, "x", Height, "|", Dimensions.ScaleVersion, "|",
            Theme.Bg.ToArgb(), "|", Theme.Accent.ToArgb(), "|", Theme.Text.ToArgb(), "|",
            Theme.LightMode ? 1 : 0, "|", signedIn ? 1 : 0, "|",
            BrowserSessionService.AccountName ?? "", "|", BrowserSessionService.AccountHandle ?? "", "|",
            BrowserSessionService.SignInInProgress ? 1 : 0, "|", syncing ? 1 : 0, "|", syncSub, "|",
            hoverId, "|", _profiles.Count, "|",
            rowPressMorph.ActiveIndex, ":", rowPressMorph.QuantizedFor(rowPressMorph.ActiveIndex), "|",
            confirmLogout ? 1 : 0, "|", (int)Math.Round(confirmAnim * 100f), "|", confirmHover, "|",
            av != null ? av.GetHashCode() : 0, "|", pAvSig);
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        PaintAccountCard(g);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        ComputeLayout();
        PaintScaleModalFallback(g, cardRect, 0.92f, 172f, 120f, PaintAccountCard);
    }

    void PaintAccountCard(Graphics g)
    {
        bool signedIn = BrowserSessionService.IsAuthenticated;
        Color cardBg = Theme.Bg;
        int shOff = Dimensions.Dp(6);
        using (GraphicsPath spOuter = Gfx.Round(new Rectangle(cardRect.X - shOff / 2, cardRect.Y + shOff / 2, cardRect.Width + shOff, cardRect.Height + shOff), Dimensions.Dp(30)))
        using (SolidBrush sbOuter = new SolidBrush(Color.FromArgb(32, 0, 0, 0)))
            g.FillPath(sbOuter, spOuter);
        using (GraphicsPath spInner = Gfx.Round(new Rectangle(cardRect.X - 1, cardRect.Y + Dimensions.Dp(2), cardRect.Width + 2, cardRect.Height + 2), Dimensions.Dp(29)))
        using (SolidBrush sbInner = new SolidBrush(Color.FromArgb(44, 0, 0, 0)))
            g.FillPath(sbInner, spInner);

        using (GraphicsPath cp = Gfx.Round(cardRect, Dimensions.Dp(28)))
        using (SolidBrush cb = new SolidBrush(cardBg))
            g.FillPath(cb, cp);

        float outerSegR = Dimensions.DpF(20f);
        float innerSegR = Dimensions.DpF(5f);

        // Section 1: Unified Account / Sign-in card with subtle divider
        RectangleF topRf = new RectangleF(topCardRect.X, topCardRect.Y, topCardRect.Width, topCardRect.Height);
        bool hasSaved = _profiles != null && _profiles.Count > 0;
        float topBotR = !hasSaved ? outerSegR : innerSegR;
        M3Cards.DrawSegmentedItem(g, topRf, true, !hasSaved, outerSegR, innerSegR, Theme.SurfaceContainer, 0f);

        if (signedIn)
        {
            int topHeaderH = syncRowRect.Y - topCardRect.Y;
            int avSz = Dimensions.Dp(56);
            Rectangle avRect = new Rectangle(topCardRect.X + Dimensions.Dp(14), topCardRect.Y + (topHeaderH - avSz) / 2, avSz, avSz);
            RectangleF avRf = new RectangleF(avRect.X, avRect.Y, avRect.Width, avRect.Height);
            string photoUrl = BrowserSessionService.AccountPhotoUrl;
            Bitmap av = !string.IsNullOrEmpty(photoUrl) ? ArtLoader.GetThumb("url:" + photoUrl) : null;
            using (GraphicsPath poly = Gfx.BuildScallopedPolygon(avRf, 9, 0.075f, 0f))
            {
                using (SolidBrush ab = new SolidBrush(Theme.Accent))
                    g.FillPath(ab, poly);
                if (av != null)
                {
                    float phSz = Dimensions.DpF(48f);
                    RectangleF phRf = new RectangleF(avRf.X + (avSz - phSz) * 0.5f, avRf.Y + (avSz - phSz) * 0.5f, phSz, phSz);
                    using (GraphicsPath innerPoly = Gfx.BuildScallopedPolygon(phRf, 9, 0.075f, 0f))
                        Gfx.DrawPolygonImage(g, av, innerPoly, phRf, 1f);
                }
                else
                {
                    float avIco = Dimensions.DpF(28f);
                    MaterialIcons.Draw(g, "account", new RectangleF(avRect.X + (avSz - avIco) * 0.5f, avRect.Y + (avSz - avIco) * 0.5f, avIco, avIco), Theme.OnAccent);
                }
            }

            string nm = !string.IsNullOrEmpty(BrowserSessionService.AccountName) ? BrowserSessionService.AccountName : "YouTube Account";
            string sub = !string.IsNullOrEmpty(BrowserSessionService.AccountHandle) ? BrowserSessionService.AccountHandle : BrowserSessionService.AccountEmail;
            if (!string.IsNullOrEmpty(BrowserSessionService.SourceBrowser))
                sub = string.IsNullOrEmpty(sub) ? ("Via " + BrowserSessionService.SourceBrowser) : (sub + " \u00b7 " + BrowserSessionService.SourceBrowser);
            if (string.IsNullOrEmpty(sub)) sub = "Connected";

            int txtW = Math.Max(60, signOutBtnRect.X - avRect.Right - Dimensions.Dp(10));
            Txt.Draw(g, nm, Theme.TitleLarge, Theme.Text, new RectangleF(avRect.Right + Dimensions.Dp(12), topCardRect.Y + Dimensions.Dp(16), txtW, Dimensions.Dp(26)), 0);
            Txt.Draw(g, sub, SubFont, Theme.Muted, new RectangleF(avRect.Right + Dimensions.Dp(12), topCardRect.Y + Dimensions.Dp(43), txtW, Dimensions.Dp(18)), 0);

            if (hoverId == 3)
            {
                using (SolidBrush sb = new SolidBrush(Theme.ErrorContainer))
                    g.FillEllipse(sb, signOutBtnRect);
            }
            float loIco = Dimensions.DpF(21f);
            Color loFg = hoverId == 3 ? Theme.OnErrorContainer : Theme.Error;
            Ico.Draw(g, IK.Logout, new RectangleF(signOutBtnRect.X + (signOutBtnRect.Width - loIco) * 0.5f, signOutBtnRect.Y + (signOutBtnRect.Height - loIco) * 0.5f, loIco, loIco), loFg);

            if (hoverId == 4)
            {
                RectangleF syncRf = new RectangleF(syncRowRect.X, syncRowRect.Y, syncRowRect.Width, syncRowRect.Height);
                GraphicsState st = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                using (GraphicsPath hp = Gfx.RoundCornersF(syncRf, 0f, 0f, topBotR, topBotR))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(20, Theme.Text)))
                    g.FillPath(hb, hp);
                g.Restore(st);
            }

            // Thin horizontal divider
            using (Pen div = new Pen(Color.FromArgb(45, Theme.OutlineVariant), 1f))
                g.DrawLine(div, topCardRect.X, syncRowRect.Y, topCardRect.Right, syncRowRect.Y);
            bool syncing = IsSyncingLibrary != null && IsSyncingLibrary();
            string syncSub = (!syncing && GetSyncStatusText != null) ? (GetSyncStatusText() ?? "") : "";
            float sIco = Dimensions.DpF(18f);
            MaterialIcons.Draw(g, "sync", new RectangleF(syncRowRect.X + Dimensions.Dp(18), syncRowRect.Y + (syncRowRect.Height - sIco) * 0.5f, sIco, sIco), Theme.Muted);
            int stReserve = 0;
            if (!string.IsNullOrEmpty(syncSub))
            {
                stReserve = Math.Min((int)(syncRowRect.Width * 0.45f), (int)Math.Ceiling(Txt.MeasureExact(syncSub, SubFont)) + Dimensions.Dp(8));
                Txt.Draw(g, syncSub, SubFont, Theme.Muted, new RectangleF(syncRowRect.Right - Dimensions.Dp(14) - stReserve, syncRowRect.Y, stReserve, syncRowRect.Height), 2);
            }
            Txt.Draw(g, syncing ? "Syncing library..." : "Sync library now", SubFont, Theme.Muted,
                new RectangleF(syncRowRect.X + Dimensions.Dp(46), syncRowRect.Y, Math.Max(40, syncRowRect.Width - Dimensions.Dp(60) - stReserve), syncRowRect.Height), 0);
        }
        else
        {
            if (hoverId == 1)
            {
                GraphicsState st = g.Save();
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(14, Theme.Text)))
                using (GraphicsPath hp = Gfx.AsymRoundVertF(topRf, outerSegR, topBotR))
                    g.FillPath(hb, hp);
                g.Restore(st);
            }
            int topHeaderH = loginRowRect.Height;
            int avSz = Dimensions.Dp(54);
            Rectangle avRect = new Rectangle(loginRowRect.X + Dimensions.Dp(14), loginRowRect.Y + (topHeaderH - avSz) / 2, avSz, avSz);
            RectangleF avRf = new RectangleF(avRect.X, avRect.Y, avRect.Width, avRect.Height);
            using (GraphicsPath poly = Gfx.BuildScallopedPolygon(avRf, 9, 0.075f, 0f))
            {
                using (SolidBrush ab = new SolidBrush(Theme.Accent))
                    g.FillPath(ab, poly);
                float avIco = Dimensions.DpF(27f);
                MaterialIcons.Draw(g, "account", new RectangleF(avRect.X + (avSz - avIco) * 0.5f, avRect.Y + (avSz - avIco) * 0.5f, avIco, avIco), Theme.OnAccent);
            }
            string headLabel = BrowserSessionService.SignInInProgress ? "Signing in..." : "Sign in";
            Txt.Draw(g, headLabel, Theme.TitleLarge, Theme.Text,
                new RectangleF(avRect.Right + Dimensions.Dp(14), loginRowRect.Y, Math.Max(60, loginRowRect.Right - avRect.Right - Dimensions.Dp(24)), topHeaderH), 0);

            using (Pen div = new Pen(Color.FromArgb(45, Theme.OutlineVariant), 1f))
                g.DrawLine(div, topCardRect.X, loginSubRowRect.Y, topCardRect.Right, loginSubRowRect.Y);

            float pIco = Dimensions.DpF(18f);
            MaterialIcons.Draw(g, "person", new RectangleF(loginSubRowRect.X + Dimensions.Dp(18), loginSubRowRect.Y + (loginSubRowRect.Height - pIco) * 0.5f, pIco, pIco), Theme.Muted);
            Txt.Draw(g, "Sign in with your browser", SubFont, Theme.Muted,
                new RectangleF(loginSubRowRect.X + Dimensions.Dp(46), loginSubRowRect.Y, Math.Max(40, loginSubRowRect.Width - Dimensions.Dp(60)), loginSubRowRect.Height), 0);
        }

        for (int i = 0; i < _profileRects.Count && i < _profiles.Count; i++)
        {
            bool roundBot = (i == _profileRects.Count - 1);
            DrawSavedProfileRow(g, _profileRects[i], _profileRemoveRects[i], false, roundBot,
                hoverId == (100 + i), rowPressMorph.ValueFor(100 + i), hoverId == (200 + i), _profiles[i]);
        }

        // Section 2: 3-row Statistics / Integrations / Settings segmented card
        DrawActionRow(g, statsRowRect, true, false, hoverId == 9, rowPressMorph.ValueFor(9), "trending_up", "Statistics");
        DrawActionRow(g, integrationsRowRect, false, false, hoverId == 6, rowPressMorph.ValueFor(6), "tune", "Integrations");
        DrawActionRow(g, settingsRowRect, false, true, hoverId == 7, rowPressMorph.ValueFor(7), "settings", "Settings");

        // Footer
        int footTop = settingsRowRect.Bottom + Dimensions.Dp(12);
        Txt.Draw(g, "Metrolist (" + BuildInfo.AppVersion + ")", PillFont, Theme.Accent, new RectangleF(cardRect.X, footTop, cardRect.Width, Dimensions.Dp(16)), 1);
        Txt.Draw(g, "GPL-3.0 \u2022 " + BuildInfo.Publisher, SubFont, Theme.Muted, new RectangleF(cardRect.X, footTop + Dimensions.Dp(16), cardRect.Width, Dimensions.Dp(15)), 1);

        // In-modal "Log out?" confirmation prompt
        if (confirmLogout || confirmAnim > 0.01f)
            PaintLogoutConfirmation(g);
    }

    void PaintLogoutConfirmation(Graphics g)
    {
        float ca = Math.Max(0f, Math.Min(1f, confirmAnim));
        if (ca <= 0.01f) return;

        using (GraphicsPath cp = Gfx.Round(cardRect, Dimensions.Dp(28)))
        using (SolidBrush veil = new SolidBrush(Color.FromArgb((int)Math.Round(145f * ca), 0, 0, 0)))
            g.FillPath(veil, cp);

        float rad = Dimensions.DpF(24f);
        RectangleF cr = new RectangleF(confirmCardRect.X, confirmCardRect.Y, confirmCardRect.Width, confirmCardRect.Height);
        using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)Math.Round(255f * ca), M3Dialogs.ModalBg)))
            Gfx.FillRoundF(g, cr, rad, bg);
        using (GraphicsPath p = Gfx.RoundF(new RectangleF(cr.X + 0.5f, cr.Y + 0.5f, cr.Width - 1f, cr.Height - 1f), rad))
        using (Pen border = new Pen(Color.FromArgb((int)Math.Round(55f * ca), Theme.OutlineVariant), 1f))
            g.DrawPath(border, p);

        int cPad = Dimensions.Dp(20);
        int innerW = confirmCardRect.Width - cPad * 2;
        int alpha = (int)Math.Round(255f * ca);
        Txt.Draw(g, "Log out?", Theme.TitleLarge, Color.FromArgb(alpha, Theme.Text),
            new RectangleF(confirmCardRect.X + cPad, confirmCardRect.Y + Dimensions.Dp(18), innerW, Dimensions.Dp(26)), 0);

        string msg = "You will be signed out of your YouTube Music account on this device. Downloaded and local content will remain available.";
        using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
        using (SolidBrush mb = new SolidBrush(Color.FromArgb((int)Math.Round(220f * ca), Theme.Muted)))
        {
            sf.FormatFlags = StringFormatFlags.LineLimit;
            sf.Trimming = StringTrimming.Word;
            g.DrawString(msg, Theme.Small, mb,
                new RectangleF(confirmCardRect.X + cPad, confirmCardRect.Y + Dimensions.Dp(50), innerW, Dimensions.Dp(64)), sf);
        }

        if (confirmHover == 0)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)Math.Round(22f * ca), Theme.Text)))
                Gfx.FillRoundF(g, confirmCancelRect, confirmCancelRect.Height * 0.5f, hb);
        }
        Txt.Draw(g, "Cancel", Theme.BodyBold, Color.FromArgb(alpha, Theme.Text), confirmCancelRect, 1);

        if (confirmHover == 1)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)Math.Round(28f * ca), Theme.Error)))
                Gfx.FillRoundF(g, confirmLogoutRect, confirmLogoutRect.Height * 0.5f, hb);
        }
        Txt.Draw(g, "Log out", Theme.BodyBold, Color.FromArgb(alpha, Theme.Error), confirmLogoutRect, 1);
    }

    static void DrawSavedProfileRow(Graphics g, Rectangle r, Rectangle remRect, bool roundTop, bool roundBot,
        bool hovered, float pressAmt, bool hoverRem, BrowserSessionService.SavedAccountProfile prof)
    {
        float p = Math.Max(0f, Math.Min(1f, pressAmt));
        Color baseFill = hovered ? Theme.SurfaceContainerHighest : Theme.CardFill(false);
        Color rowFill = p > 0.01f ? M3Buttons.ApplyStateLayer(baseFill, Theme.Text, 0f, p * 0.45f) : baseFill;
        M3Cards.DrawSegmentedItem(g, new RectangleF(r.X, r.Y, r.Width, r.Height), roundTop, roundBot, Dimensions.DpF(20f), Dimensions.DpF(5f), rowFill, p);
        int avSz = Dimensions.Dp(32);
        Rectangle avRect = new Rectangle(r.X + Dimensions.Dp(12), r.Y + (r.Height - avSz) / 2, avSz, avSz);
        RectangleF avRf = new RectangleF(avRect.X, avRect.Y, avRect.Width, avRect.Height);
        Bitmap av = !string.IsNullOrEmpty(prof.PhotoUrl) ? ArtLoader.GetThumb("url:" + prof.PhotoUrl) : null;
        bool hoverRow = hovered;
        using (GraphicsPath poly = Gfx.BuildScallopedPolygon(avRf, 9, 0.075f, 0f))
        {
            if (av != null)
                Gfx.DrawPolygonImage(g, av, poly, avRf, 1f);
            else
            {
                using (SolidBrush ab = new SolidBrush(hoverRow ? Theme.SecondaryContainer : Theme.SurfaceContainerHighest))
                    g.FillPath(ab, poly);
                float pIco = Dimensions.DpF(18f);
                MaterialIcons.Draw(g, "person", new RectangleF(avRect.X + (avSz - pIco) * 0.5f, avRect.Y + (avSz - pIco) * 0.5f, pIco, pIco), hoverRow ? Theme.OnSecondaryContainer : Theme.Text);
            }
        }

        string title = !string.IsNullOrEmpty(prof.Name) ? prof.Name : "YouTube Account";
        string sub = !string.IsNullOrEmpty(prof.Handle) ? prof.Handle : (!string.IsNullOrEmpty(prof.Email) ? prof.Email : "Saved profile");
        int txtW = Math.Max(40, remRect.X - avRect.Right - Dimensions.Dp(14));
        Txt.Draw(g, title, RowFont, Theme.Text, new RectangleF(avRect.Right + Dimensions.Dp(10), r.Y + Dimensions.Dp(6), txtW, Dimensions.Dp(18)), 0);
        Txt.Draw(g, sub, SubFont, Theme.Muted, new RectangleF(avRect.Right + Dimensions.Dp(10), r.Y + Dimensions.Dp(23), txtW, Dimensions.Dp(16)), 0);

        if (hoverRem)
        {
            using (SolidBrush rb = new SolidBrush(Theme.ErrorContainer))
                g.FillEllipse(rb, remRect);
        }
        float rmIco = Dimensions.DpF(14f);
        MaterialIcons.Draw(g, "close", new RectangleF(remRect.X + (remRect.Width - rmIco) * 0.5f, remRect.Y + (remRect.Height - rmIco) * 0.5f, rmIco, rmIco),
            hoverRem ? Theme.OnErrorContainer : Theme.Muted);
    }

    static void DrawActionRow(Graphics g, Rectangle r, bool roundTop, bool roundBot, bool hovered, float pressAmt, string icon, string label)
    {
        float p = Math.Max(0f, Math.Min(1f, pressAmt));
        Color baseFill = hovered ? Theme.SurfaceContainerHighest : Theme.CardFill(false);
        Color rowFill = p > 0.01f ? M3Buttons.ApplyStateLayer(baseFill, Theme.Text, 0f, p * 0.45f) : baseFill;
        M3Cards.DrawSegmentedItem(g, new RectangleF(r.X, r.Y, r.Width, r.Height), roundTop, roundBot, Dimensions.DpF(20f), Dimensions.DpF(5f), rowFill, p);
        float icoSz = Dimensions.DpF(24f);
        MaterialIcons.Draw(g, icon, new RectangleF(r.X + Dimensions.Dp(18), r.Y + (r.Height - icoSz) * 0.5f, icoSz, icoSz), Theme.Accent);
        int textX = Dimensions.Dp(56);
        Txt.Draw(g, label, RowFont, Theme.Text, new RectangleF(r.X + textX, r.Y, Math.Max(40, r.Width - textX - Dimensions.Dp(14)), r.Height), 0);
    }
}
