using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Material 3 Expressive floating notification toast + track alert banner
class UndoSnackbarControl : Control, IUiComponent
{
    public Action LayoutChanged;

    string message = "";
    string actionText = "Undo";
    string headerText = "";
    string trackSrc = "";
    string trackTitle = "";
    string trackArtist = "";
    bool richMode = false;
    bool errorMode = false;
    bool noticeMode = false;
    Action undoAction;

    System.Windows.Forms.Timer hideTimer;
    System.Windows.Forms.Timer progressTimer;
    DateTime showStartUtc = DateTime.UtcNow;
    int durationTotalMs = 3500;
    float enterAnim = 1f;

    Rectangle undoRect = Rectangle.Empty;
    Rectangle closeRect = Rectangle.Empty;
    int hoverTag = 0; // 1=Action, 2=Close

    static Font HeaderFont { get { return Theme.PxFont("Segoe UI Semibold", 7.6f, FontStyle.Bold); } }
    static Font TitleFont { get { return Theme.PxFont("Segoe UI Semibold", 8.8f, FontStyle.Bold); } }
    static Font SubFont { get { return Theme.PxFont("Segoe UI", 8.0f, FontStyle.Regular); } }
    static Font MsgFont { get { return Theme.PxFont("Segoe UI", 8.6f, FontStyle.Regular); } }
    static Font ActionFont { get { return Theme.PxFont("Segoe UI Semibold", 8.0f, FontStyle.Bold); } }

    public int PreferredHeight
    {
        get { return (richMode || errorMode || noticeMode) ? M3Snackbar.TwoLineHeightPx : M3Snackbar.SingleLineHeightPx; }
    }

    public UndoSnackbarControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.SurfaceContainerHigh;
        Visible = false;

        hideTimer = new System.Windows.Forms.Timer();
        hideTimer.Interval = 4500;
        hideTimer.Tick += delegate
        {
            Dismiss();
        };

        progressTimer = new System.Windows.Forms.Timer();
        progressTimer.Interval = 33;
        progressTimer.Tick += delegate
        {
            if (!Visible)
            {
                progressTimer.Stop();
                return;
            }
            Invalidate();
        };
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        M3Snackbar.ApplyRoundedRegion(this, M3Snackbar.CornerRadiusPx);
    }

    public void ShowMessage(string msg, Action onUndo, int durationMs)
    {
        ShowMessage(msg, onUndo, durationMs, "Undo");
    }

    // An error toast keeps the slot until dismissed or expired; lower-priority toasts are dropped meanwhile.
    public bool IsErrorActive { get { return errorMode && Visible; } }

    public void ShowError(string title, string msg, Action onRetry, int durationMs)
    {
        bool modeChanged = !errorMode;
        errorMode = true;
        richMode = false;
        noticeMode = false;
        headerText = string.IsNullOrEmpty(title) ? "Something went wrong" : title;
        trackSrc = "";
        trackTitle = "";
        trackArtist = "";
        message = msg ?? "";
        actionText = "Retry";
        undoAction = onRetry;
        StartTimersAndShow(durationMs, modeChanged);
    }

    public void ShowNotice(string title, string msg, Action onAction, int durationMs, string actionLabel)
    {
        if (IsErrorActive) return;
        bool modeChanged = !noticeMode;
        noticeMode = true;
        errorMode = false;
        richMode = false;
        headerText = string.IsNullOrEmpty(title) ? "Notice" : title;
        trackSrc = "";
        trackTitle = "";
        trackArtist = "";
        message = msg ?? "";
        actionText = string.IsNullOrEmpty(actionLabel) ? "Details" : actionLabel;
        undoAction = onAction;
        StartTimersAndShow(durationMs, modeChanged);
    }

    public void ShowMessage(string msg, Action onUndo, int durationMs, string actionLabel)
    {
        if (IsErrorActive) return;
        errorMode = false;
        bool modeChanged = richMode || noticeMode;
        richMode = false;
        noticeMode = false;
        headerText = "";
        trackSrc = "";
        trackTitle = "";
        trackArtist = "";
        message = msg ?? "";
        actionText = string.IsNullOrEmpty(actionLabel) ? "Undo" : actionLabel;
        undoAction = onUndo;
        StartTimersAndShow(durationMs, modeChanged);
    }

    public void ShowTrackNotification(string header, Track track, Action onAction, int durationMs, string actionLabel)
    {
        if (IsErrorActive) return;
        errorMode = false;
        bool modeChanged = !richMode;
        richMode = true;
        noticeMode = false;
        headerText = header ?? "Listen Together";
        if (track != null)
        {
            trackSrc = !string.IsNullOrEmpty(track.Src)
                ? track.Src
                : (!string.IsNullOrEmpty(track.VideoId) ? ("yt:" + track.VideoId) : "");
            trackTitle = string.IsNullOrEmpty(track.Title) ? (track.VideoId ?? "Song") : track.Title;
            trackArtist = track.ArtistShown ?? "";
        }
        else
        {
            trackSrc = "";
            trackTitle = headerText;
            trackArtist = "";
        }
        message = trackTitle;
        actionText = string.IsNullOrEmpty(actionLabel) ? "Play" : actionLabel;
        undoAction = onAction;
        StartTimersAndShow(durationMs, modeChanged);
    }

    void StartTimersAndShow(int durationMs, bool modeChanged)
    {
        durationTotalMs = Math.Max(1500, durationMs);
        showStartUtc = DateTime.UtcNow;
        if (BackColor != Theme.SurfaceContainerHigh) BackColor = Theme.SurfaceContainerHigh;
        if (hideTimer != null)
        {
            hideTimer.Stop();
            hideTimer.Interval = durationTotalMs;
            hideTimer.Start();
        }
        if (progressTimer != null)
        {
            progressTimer.Stop();
            progressTimer.Start();
        }
        enterAnim = 0f;
        Anim.Run(Anim.K(this, "sb_enter"), 0f, 1f, 220, Anim.OutQuart,
            delegate(float v) { enterAnim = v; Invalidate(); }, null);
        if (LayoutChanged != null)
            LayoutChanged();
        Visible = true;
        BringToFront();
        Invalidate();
    }

    public void Dismiss()
    {
        if (hideTimer != null) hideTimer.Stop();
        if (progressTimer != null) progressTimer.Stop();
        Anim.Cancel(Anim.K(this, "sb_enter"));
        errorMode = false;
        noticeMode = false;
        undoAction = null;
        hoverTag = 0;
        if (Visible) Visible = false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int ht = 0;
        if (undoAction != null && !undoRect.IsEmpty && undoRect.Contains(e.Location)) ht = 1;
        else if (!closeRect.IsEmpty && closeRect.Contains(e.Location)) ht = 2;
        if (ht != hoverTag)
        {
            hoverTag = ht;
            Cursor = ht > 0 ? AppCursors.Hand : AppCursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (undoAction != null && !undoRect.IsEmpty && undoRect.Contains(e.Location))
            {
                Action act = undoAction;
                Dismiss();
                if (act != null) act();
                return;
            }
            if (!closeRect.IsEmpty && closeRect.Contains(e.Location))
            {
                Dismiss();
                return;
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoverTag != 0)
        {
            hoverTag = 0;
            Cursor = AppCursors.Default;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (BackColor != Theme.SurfaceContainerHigh) BackColor = Theme.SurfaceContainerHigh;
        g.Clear(Theme.SurfaceContainerHigh);

        M3SnackbarTone tone = errorMode ? M3SnackbarTone.Error : ((richMode || noticeMode) ? M3SnackbarTone.Accent : M3SnackbarTone.Standard);
        RectangleF bounds = new RectangleF(0f, 0f, Width, Height);
        M3Snackbar.DrawContainer(g, bounds, tone, M3Snackbar.CornerRadiusPx, true);

        double elapsed = (DateTime.UtcNow - showStartUtc).TotalMilliseconds;
        double frac = Math.Max(0.0, Math.Min(1.0, 1.0 - elapsed / Math.Max(1.0, (double)durationTotalMs)));
        M3Snackbar.DrawCountdownBar(g, bounds, (float)frac, tone);

        int contentH = Math.Max(Dimensions.Dp(24), Height - Dimensions.Dp(8));

        if (enterAnim < 0.999f)
            g.TranslateTransform(0f, (1f - enterAnim) * Dimensions.DpF(6f));

        int padX = Dimensions.Dp(12);
        int closeSz = Dimensions.Dp(24);
        closeRect = new Rectangle(Width - padX - closeSz, (contentH - closeSz) / 2, closeSz, closeSz);
        M3Snackbar.DrawDismissButton(g, closeRect, hoverTag == 2 ? 1f : 0f, 0f);

        int rightEdge = closeRect.X - Dimensions.Dp(6);

        if (undoAction != null)
        {
            int uw = Math.Max(Dimensions.Dp(54), (int)Math.Ceiling(Txt.Measure(actionText, ActionFont)) + Dimensions.Dp(20));
            int uh = Dimensions.Dp(28);
            undoRect = new Rectangle(rightEdge - uw, (contentH - uh) / 2, uw, uh);
            M3Snackbar.DrawActionButton(g, undoRect, actionText, ActionFont, tone, hoverTag == 1 ? 1f : 0f, 0f);
            rightEdge = undoRect.Left - Dimensions.Dp(8);
        }
        else
        {
            undoRect = Rectangle.Empty;
        }

        if (errorMode || noticeMode)
        {
            Color badgeBg = errorMode ? Theme.ErrorContainer : Theme.PrimaryContainer;
            Color badgeFg = errorMode ? Theme.OnErrorContainer : Theme.OnPrimaryContainer;
            Color hdrCol = errorMode ? Theme.Error : Theme.Accent;

            int badgeSz = Dimensions.Dp(30);
            RectangleF badgeRf = new RectangleF(padX, (contentH - badgeSz) * 0.5f, badgeSz, badgeSz);
            using (SolidBrush ib = new SolidBrush(badgeBg))
                g.FillEllipse(ib, badgeRf);
            float errIco = Dimensions.DpF(16f);
            Ico.Draw(g, IK.Info,
                new RectangleF(badgeRf.X + (badgeSz - errIco) * 0.5f, badgeRf.Y + (badgeSz - errIco) * 0.5f, errIco, errIco),
                badgeFg);

            int textX = (int)badgeRf.Right + Dimensions.Dp(11);
            int textW = Math.Max(40, rightEdge - textX);
            int textTop = (contentH - Dimensions.Dp(37)) / 2;
            Txt.Draw(g, headerText, HeaderFont, hdrCol, new RectangleF(textX, textTop, textW, Dimensions.Dp(16)), 0);
            Txt.Draw(g, message, MsgFont, Theme.Text, new RectangleF(textX, textTop + Dimensions.Dp(17), textW, Dimensions.Dp(20)), 0);
        }
        else if (richMode)
        {
            int artSz = Dimensions.Dp(40);
            Rectangle artR = new Rectangle(padX, (contentH - artSz) / 2, artSz, artSz);
            Bitmap thumb = !string.IsNullOrEmpty(trackSrc) ? ArtLoader.GetThumb(trackSrc) : null;
            if (thumb != null)
            {
                Gfx.DrawRoundImage(g, thumb, artR, Dimensions.Dp(10));
                int bSz = Dimensions.Dp(15);
                RectangleF bRf = new RectangleF(artR.Right - bSz + Dimensions.Dp(2), artR.Bottom - bSz + Dimensions.Dp(2), bSz, bSz);
                using (Pen halo = new Pen(Theme.SurfaceContainerHigh, 1.5f))
                using (SolidBrush bb = new SolidBrush(Theme.Accent))
                {
                    g.DrawEllipse(halo, bRf);
                    g.FillEllipse(bb, bRf);
                }
                float bIco = Dimensions.DpF(8.5f);
                Ico.Draw(g, IK.ListenTogether,
                    new RectangleF(bRf.X + (bSz - bIco) * 0.5f, bRf.Y + (bSz - bIco) * 0.5f, bIco, bIco),
                    Theme.OnAccent);
            }
            else
            {
                RectangleF icoCircle = new RectangleF(artR.X, artR.Y, artSz, artSz);
                using (SolidBrush ib = new SolidBrush(Theme.PrimaryContainer))
                    g.FillEllipse(ib, icoCircle);
                float icoSz = Dimensions.DpF(19f);
                Ico.Draw(g, IK.ListenTogether,
                    new RectangleF(icoCircle.X + (artSz - icoSz) * 0.5f, icoCircle.Y + (artSz - icoSz) * 0.5f, icoSz, icoSz),
                    Theme.OnPrimaryContainer);
            }

            int textX = artR.Right + Dimensions.Dp(11);
            int textW = Math.Max(40, rightEdge - textX);
            int textTop = (contentH - Dimensions.Dp(37)) / 2;
            Txt.Draw(g, headerText, HeaderFont, Theme.Accent, new RectangleF(textX, textTop, textW, Dimensions.Dp(16)), 0);
            string subLine = string.IsNullOrEmpty(trackArtist) ? trackTitle : (trackTitle + " \u2022 " + trackArtist);
            Txt.Draw(g, subLine, TitleFont, Theme.Text, new RectangleF(textX, textTop + Dimensions.Dp(17), textW, Dimensions.Dp(20)), 0);
        }
        else
        {
            int badgeSz = Dimensions.Dp(26);
            RectangleF badgeRf = new RectangleF(padX, (contentH - badgeSz) * 0.5f, badgeSz, badgeSz);
            using (SolidBrush ib = new SolidBrush(Theme.PrimaryContainer))
                g.FillEllipse(ib, badgeRf);
            float infoIco = Dimensions.DpF(14f);
            Ico.Draw(g, IK.Info,
                new RectangleF(badgeRf.X + (badgeSz - infoIco) * 0.5f, badgeRf.Y + (badgeSz - infoIco) * 0.5f, infoIco, infoIco),
                Theme.OnPrimaryContainer);

            int textX = (int)badgeRf.Right + Dimensions.Dp(10);
            int textW = Math.Max(40, rightEdge - textX);
            Txt.Draw(g, message, MsgFont, Theme.Text, new RectangleF(textX, 0f, textW, contentH), 0);
        }
        g.ResetTransform();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Anim.Cancel(Anim.K(this, "sb_enter"));
            if (hideTimer != null)
            {
                hideTimer.Stop();
                hideTimer.Dispose();
                hideTimer = null;
            }
            if (progressTimer != null)
            {
                progressTimer.Stop();
                progressTimer.Dispose();
                progressTimer = null;
            }
            if (Region != null)
            {
                Region reg = Region;
                Region = null;
                try { reg.Dispose(); } catch { }
            }
        }
        base.Dispose(disposing);
    }

    public void OnThemeChanged()
    {
        if (BackColor != Theme.SurfaceContainerHigh) BackColor = Theme.SurfaceContainerHigh;
        if (Visible) Invalidate();
    }

    public void OnScaleChanged()
    {
        Invalidate();
    }
}
