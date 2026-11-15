using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

partial class MainForm
{    // ===============================================================
    //  Metrolist 1:1 Portrait Scaffold, Bottom AppNavigationBar,
    //  Floating NewMiniPlayer, & Bottom Sheet Queue
    //  (MainActivity.kt, AppNavigation.kt, MiniPlayer.kt, Queue.kt)
    // ===============================================================
    void ApplyThemeColorsToControls()
    {
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        if (lblView != null) { lblView.ForeColor = Theme.Text; lblView.BackColor = Theme.Bg; }
        if (lblCount != null) { lblCount.ForeColor = Theme.Muted; lblCount.BackColor = Theme.Bg; }
        if (list != null) { list.BackColor = Theme.Bg; list.Invalidate(); }
        if (search != null) search.ApplyTheme();
        if (listenTogetherView != null) { listenTogetherView.BackColor = Theme.Bg; listenTogetherView.Invalidate(); }
        if (settingsView != null) { settingsView.BackColor = Theme.Bg; settingsView.Invalidate(); }
        if (equalizerView != null) { equalizerView.BackColor = Theme.Bg; equalizerView.Invalidate(); }
        if (bar != null) { bar.BackColor = Theme.Bg; bar.Invalidate(true); }
        if (seek != null) { seek.Backdrop = Theme.Surface; seek.Invalidate(); }
        if (queueSidebar != null) { queueSidebar.BackColor = Theme.Bg; queueSidebar.Invalidate(true); }
        if (lblQueueTitle != null) { lblQueueTitle.ForeColor = Theme.Text; lblQueueTitle.BackColor = Theme.Bg; }
        if (lblQueueCount != null) { lblQueueCount.ForeColor = Theme.Muted; lblQueueCount.BackColor = Theme.Bg; }
        if (lblQueueDuration != null) { lblQueueDuration.ForeColor = Theme.Muted; lblQueueDuration.BackColor = Theme.Bg; }
        if (playerView != null) playerView.ForceBgRefresh();
        if (island != null && !island.IsDisposed) island.RefreshTheme();
        foreach (IconBtn tb in new IconBtn[] { btnBack, btnTopHistory, btnTopStats, btnTopTogether, btnTopAccount, btnTopAdd })
            if (tb != null) { tb.Backdrop = Theme.Bg; tb.Invalidate(); }
        if (accountDialog != null && accountDialog.Visible) accountDialog.Invalidate();
        foreach (Control c in Controls) c.Invalidate();
        Invalidate(true);
    }

    void LayoutAll()
    {
        int W = ClientSize.Width, H = ClientSize.Height;
        if (W <= 0 || H <= 0 || bar == null) return;

        int topH = 54;
        int navBarH = 68;
        bool showMini = !playerWanted && cur != null;
        int miniH = showMini ? 58 : 0;
        int miniMarginBottom = showMini ? 6 : 0;
        int bottomAreaH = navBarH + miniH + miniMarginBottom + (showMini ? 4 : 0);
        int contentH = Math.Max(120, H - bottomAreaH);

        // 1. Bottom Material 3 AppNavigationBar (00:00, 00:33, 00:52 in video: 3 tabs -> Home, Search, Library)
        MetrolistRailItem[] navItems = { railHome, railSearch, railLibrary };
        for (int i = 0; i < navItems.Length; i++)
        {
            if (navItems[i] == null) continue;
            int x0 = (i * W) / 3;
            int x1 = ((i + 1) * W) / 3;
            navItems[i].Visible = !playerWanted;
            navItems[i].SetBounds(x0, H - navBarH, x1 - x0, navBarH);
        }

        // 2. TopAppBar Right Action IconButtons (00:00, 00:31, 00:34: History, Stats, Listen Together, Settings; or '+' on Equalizer)
        bool isSearch = view == ViewKind.Search;
        bool isEqualizer = view == ViewKind.Equalizer;
        bool isArtistHero = view == ViewKind.Artist;
        bool isSubRoute = view == ViewKind.Artist || view == ViewKind.ArtistItems || view == ViewKind.Album || view == ViewKind.History || view == ViewKind.Stats ||
                          view == ViewKind.Explore || view == ViewKind.Settings ||
                          view == ViewKind.Offline || view == ViewKind.Equalizer || view == ViewKind.ListenTogether;
        bool showTopActions = !isSearch && !isSubRoute;

        if (btnTopAdd != null) btnTopAdd.Visible = isEqualizer;
        if (btnTopTogether != null) btnTopTogether.Visible = showTopActions;
        if (btnTopAccount != null) btnTopAccount.Visible = showTopActions;
        if (btnTopStats != null) btnTopStats.Visible = showTopActions;
        if (btnTopHistory != null) btnTopHistory.Visible = showTopActions;

        int rx = W - 10;
        if (isEqualizer)
        {
            if (btnTopAdd != null) { rx -= 34; btnTopAdd.SetBounds(rx, 10, 34, 34); rx -= 6; }
        }
        else if (showTopActions)
        {
            if (btnTopAccount != null) { rx -= 32; btnTopAccount.SetBounds(rx, 10, 32, 34); rx -= 2; }
            if (btnTopTogether != null) { rx -= 32; btnTopTogether.SetBounds(rx, 10, 32, 34); rx -= 2; }
            if (btnTopStats != null) { rx -= 32; btnTopStats.SetBounds(rx, 10, 32, 34); rx -= 2; }
            if (btnTopHistory != null) { rx -= 32; btnTopHistory.SetBounds(rx, 10, 32, 34); rx -= 4; }
        }

        btnBack.Visible = isSubRoute && !isArtistHero;

        // 3. TopAppBar Left Title / Google-Style Rounded-28px Search Bar (screenshot_1.png: "Home" at x=16, no logo icon!)
        if (isArtistHero)
        {
            lblView.Visible = false;
            lblCount.Visible = false;
            search.Visible = false;
        }
        else if (isSearch)
        {
            lblView.Visible = false;
            lblCount.Visible = false;
            search.Visible = true;
            int searchW = Math.Max(160, W - 28);
            search.SetBounds(14, 9, searchW, 36);
        }
        else if (isSubRoute)
        {
            btnBack.SetBounds(10, 10, 34, 34);
            search.Visible = false;
            lblView.Visible = true;
            lblCount.Visible = false;
            int nameW = Math.Max(70, rx - (btnBack.Right + 6));
            lblView.SetBounds(btnBack.Right + 4, 11, nameW, 32);
        }
        else
        {
            search.Visible = false;
            lblView.Visible = true;
            lblCount.Visible = false;
            int nameW = Math.Max(70, rx - 18);
            lblView.SetBounds(16, 11, nameW, 32);
        }

        // 4. Main Content Area (TrackList, ListenTogetherView, SettingsView, EqualizerView)
        Rectangle bodyRect = new Rectangle(0, topH, W, Math.Max(100, contentH - topH));
        if (isArtistHero)
            list.SetBounds(0, 0, W, Math.Max(100, contentH));
        else
            list.SetBounds(bodyRect.X, bodyRect.Y, bodyRect.Width, bodyRect.Height);
        if (listenTogetherView != null) listenTogetherView.SetBounds(bodyRect.X, bodyRect.Y, bodyRect.Width, bodyRect.Height);
        settingsView.SetBounds(bodyRect.X, bodyRect.Y, bodyRect.Width, bodyRect.Height);
        if (equalizerView != null) equalizerView.SetBounds(bodyRect.X, bodyRect.Y, bodyRect.Width, bodyRect.Height);

        // 5. Metrolist NewMiniPlayer Pill (MiniPlayer.kt lines 376-491: 12px horizontal padding above NavigationBar)
        int pillW = Math.Max(280, Math.Min(680, W - 20));
        int pillX = (W - pillW) / 2;
        int pillY = H - navBarH - miniH - 6;
        bar.Visible = showMini;
        bar.SetBounds(pillX, pillY, pillW, 58);
        if (bar.Region != null)
        {
            Region oldReg = bar.Region;
            bar.Region = null;
            oldReg.Dispose();
        }
        LayoutBar();

        // 6. Full-Window BottomSheetPlayer & Bottom Sheet Queue (Player.kt & Queue.kt)
        if (!playerAnimating) playerView.SetBounds(0, playerWanted ? 0 : H, W, H);
        else { playerView.Width = W; playerView.Height = H; }
        if (playerWanted || playerAnimating)
        {
            playerView.BringToFront();
        }
        else
        {
            bar.BringToFront();
        }

        if (queueSidebar != null)
        {
            if (!queueAnimating)
            {
                queueSidebar.Visible = queueOpen;
                queueSidebar.SetBounds(0, 0, W, H);
            }
            else
            {
                queueSidebar.Width = W;
                queueSidebar.Height = H;
            }
            Region oldQReg = queueSidebar.Region;
            queueSidebar.Region = null;
            if (oldQReg != null) oldQReg.Dispose();

            if (lblQueueTitle != null) lblQueueTitle.SetBounds(16, 18, Math.Max(100, W - 165), 24);
            if (lblQueueCount != null) lblQueueCount.SetBounds(W - 148, 12, 100, 18);
            if (lblQueueDuration != null) lblQueueDuration.SetBounds(W - 148, 30, 100, 18);
            if (btnCloseQueue != null) btnCloseQueue.SetBounds(W - 42, 14, 32, 32);
            if (queueList != null) queueList.SetBounds(4, 64, W - 8, H - 68);
            if (queueOpen || queueAnimating) queueSidebar.BringToFront();
        }

        if (accountDialog != null && accountDialog.Visible)
        {
            accountDialog.SetBounds(0, 0, W, H);
            accountDialog.BringToFront();
        }

        Invalidate();
    }

    // 1:1 Layout of Metrolist NewMiniPlayer (00:00, 00:33, 00:52 in video: [Person] + [Heart] outlined circles on right)
    void LayoutBar()
    {
        int W = bar.Width;
        if (seek != null) seek.Visible = false;
        int rightStart = W - 92;
        leftTextW = Math.Max(70, rightStart - 66);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        int W = ClientSize.Width, H = ClientSize.Height;
        int navBarH = 62;

        // Draw Bottom AppNavigationBar container background (screenshot_1.png & screenshot_4.png)
        Rectangle navRect = new Rectangle(0, H - navBarH, W, navBarH);
        using (SolidBrush nb = new SolidBrush(Theme.PureBlack ? Color.Black : Theme.Surface))
            g.FillRectangle(nb, navRect);
    }

    // 1:1 Port of Metrolist NewMiniPlayer (MiniPlayer.kt lines 376-491) + desktop mouse hover feedback
    void BarPaint(object sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Bg);

        Point bm = bar.PointToClient(Cursor.Position);
        bool inBar = bar.ClientRectangle.Contains(bm);
        int cyBtn = (bar.Height - 36) / 2;
        Rectangle artistCircle = new Rectangle(bar.Width - 86, cyBtn, 36, 36);
        Rectangle heartCircle = new Rectangle(bar.Width - 44, cyBtn, 36, 36);
        bool hotArt = inBar && bm.X < 62;
        bool hotArtistBtn = inBar && artistCircle.Contains(bm);
        bool hotHeartBtn = inBar && heartCircle.Contains(bm);
        bool hotBody = inBar && !hotArt && !hotArtistBtn && !hotHeartBtn;

        RectangleF pillRf = new RectangleF(0.75f, 0.75f, bar.Width - 1.5f, bar.Height - 1.5f);
        float pillRad = pillRf.Height / 2f;
        using (SolidBrush pillBg = new SolidBrush(Theme.Surface))
            Gfx.FillRoundF(g, pillRf, pillRad, pillBg);

        if (hotBody && cur != null)
        {
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(14, 255, 255, 255)))
                Gfx.FillRoundF(g, pillRf, pillRad, hb);
        }

        // 1. Left Circular Progress Indicator (44x44) + 36x36 Circular Album Thumbnail (MiniPlayerArtworkView)
        RectangleF arcRect = new RectangleF(9.5f, 7.5f, 43f, 43f);
        Rectangle artRect = new Rectangle(13, 11, 36, 36);

        using (Pen trackPen = new Pen(Color.FromArgb(hotArt ? 85 : 45, Theme.Text), 3f))
            g.DrawEllipse(trackPen, arcRect);

        float prog = (float)Math.Max(0.0, Math.Min(1.0, seek != null ? seek.Value : 0.0));
        if (prog > 0.002f)
        {
            using (Pen progPen = new Pen(Theme.Accent, 3f))
            {
                progPen.StartCap = LineCap.Round;
                progPen.EndCap = LineCap.Round;
                g.DrawArc(progPen, arcRect, -90f, 360f * prog);
            }
        }

        if (cur != null)
        {
            Bitmap b = ArtLoader.GetThumb(cur.Src) ?? ArtLoader.Placeholder(cur.Title + cur.Artist);
            Gfx.DrawRoundImage(g, b, artRect, Theme.RPill);
            if (barBmp != null) Gfx.DrawRoundImageAlpha(g, barBmp, artRect, Theme.RPill, barArtAmt);

            if (IsLoadingNow() || !expectPlaying || hotArt)
            {
                using (SolidBrush overlay = new SolidBrush(Color.FromArgb(hotArt ? 145 : 115, 0, 0, 0)))
                    g.FillEllipse(overlay, artRect);
                Ico.Draw(g, expectPlaying ? IK.Pause : IK.Play, new RectangleF(artRect.X + 9, artRect.Y + 9, 18, 18), Color.White);
            }

            // 2. Center Song Title (14pt Bold) + Artist Name (12pt Muted)
            Txt.Draw(g, cur.Title, Theme.BodyBold, hotBody ? Theme.Accent : Theme.Text, new RectangleF(66, 11, leftTextW, 22), 0);
            Txt.Draw(g, IsLoadingNow() ? "Loading\u2026" : cur.ArtistShown, Theme.Small, Theme.Muted, new RectangleF(66, 33, leftTextW, 20), 0);

            // 3. Right Outlined Circular Buttons: [Person/Artist] and [Heart/Like] (00:00, 00:33, 00:52 in video)
            bool liked = IsLiked(cur);

            if (hotArtistBtn)
            {
                using (SolidBrush ab = new SolidBrush(Color.FromArgb(38, Theme.Accent)))
                    g.FillEllipse(ab, artistCircle);
            }
            if (hotHeartBtn)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(38, liked ? Color.FromArgb(0xFF, 0x52, 0x52) : Theme.Accent)))
                    g.FillEllipse(hb, heartCircle);
            }

            using (Pen circlePenA = new Pen(hotArtistBtn ? Theme.Accent : Color.FromArgb(65, 255, 255, 255), 1.1f))
                g.DrawEllipse(circlePenA, artistCircle);
            using (Pen circlePenH = new Pen(hotHeartBtn ? (liked ? Color.FromArgb(0xFF, 0x52, 0x52) : Theme.Accent) : Color.FromArgb(65, 255, 255, 255), 1.1f))
                g.DrawEllipse(circlePenH, heartCircle);

            Ico.Draw(g, IK.Person, new RectangleF(artistCircle.X + 9, artistCircle.Y + 9, 18, 18),
                     hotArtistBtn ? Color.White : Color.FromArgb(224, 226, 240));
            Ico.Draw(g, liked ? IK.HeartFill : IK.Heart, new RectangleF(heartCircle.X + 9, heartCircle.Y + 9, 18, 18),
                     liked ? Color.FromArgb(0xFF, 0x52, 0x52) : (hotHeartBtn ? Color.White : Color.FromArgb(224, 226, 240)));
        }
        else
        {
            Gfx.DrawRoundImage(g, ArtLoader.Placeholder("none"), artRect, Theme.RPill);
            Txt.Draw(g, "Metrolist", Theme.BodyBold, Theme.Text, new RectangleF(66, 11, leftTextW, 22), 0);
            Txt.Draw(g, "Tap any song to start playing", Theme.Small, Theme.Muted, new RectangleF(66, 33, leftTextW, 20), 0);
        }

        // 4. Smooth Dimmed App-Colored Pill Outline Border (not bright/jagged)
        Color appDimCol = Util.Lerp(Theme.Accent, Theme.Muted, 0.35);
        Color outlineCol = Color.FromArgb(inBar ? 115 : 68, appDimCol);
        using (GraphicsPath borderPath = Gfx.RoundF(pillRf, pillRad))
        using (Pen borderPen = new Pen(outlineCol, 1f))
            g.DrawPath(borderPen, borderPath);
    }
}
