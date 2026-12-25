using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

class ListenTogetherJoinToast : Control, IUiComponent
{
    public Action<string> OnAccept;
    public Action<string, string> OnDecline;
    public Action<string, string> OnBlock;

    string currentUserId = "";
    string currentUsername = "";
    int queuedCount = 0;
#if METROLIST_DEV
    bool previewMode = false;
    public Action<string> OnPreviewAction;

    // Debug-only: shows the toast with sample data; buttons just dismiss it and report the action.
    public void ShowPreview(string username, int queued)
    {
        previewMode = true;
        currentUserId = "preview";
        currentUsername = username;
        queuedCount = Math.Max(1, queued);
        if (BackColor != Theme.SurfaceContainerHigh) BackColor = Theme.SurfaceContainerHigh;
        Visible = true;
        BringToFront();
        Invalidate();
    }
#endif

    Rectangle rAccept = Rectangle.Empty;
    Rectangle rDecline = Rectangle.Empty;
    Rectangle rBlock = Rectangle.Empty;
    Rectangle rClose = Rectangle.Empty;
    int hoverIdx = 0; // 1=Accept, 2=Decline, 3=Block, 4=Close

    static Font TitleFont { get { return Theme.PxFont("Segoe UI Semibold", 9.0f, FontStyle.Bold); } }
    static Font SubFont { get { return Theme.PxFont("Segoe UI", 8.0f, FontStyle.Regular); } }
    static Font BtnFont { get { return Theme.PxFont("Segoe UI Semibold", 8.0f, FontStyle.Bold); } }
    static Font CountFont { get { return Theme.PxFont("Segoe UI Semibold", 7.6f, FontStyle.Bold); } }

    public ListenTogetherJoinToast()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.SurfaceContainerHigh;
        Visible = false;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        M3Snackbar.ApplyRoundedRegion(this, M3Snackbar.CornerRadiusPx);
    }

    public void SyncPendingRequests()
    {
#if METROLIST_DEV
        if (previewMode) return;
#endif
        if (!ListenTogetherService.IsConnected || !ListenTogetherService.IsHost)
        {
            currentUserId = "";
            currentUsername = "";
            queuedCount = 0;
            if (Visible) Visible = false;
            return;
        }
        List<ListenTogetherJoinRequest> pending = ListenTogetherService.GetPendingJoinRequestsSnapshot();
        if (pending == null || pending.Count == 0)
        {
            currentUserId = "";
            currentUsername = "";
            queuedCount = 0;
            if (Visible) Visible = false;
            return;
        }
        ListenTogetherJoinRequest first = pending[0];
        currentUserId = first.UserId ?? "";
        currentUsername = string.IsNullOrWhiteSpace(first.Username) ? "Listener" : first.Username.Trim();
        queuedCount = pending.Count;
        if (BackColor != Theme.SurfaceContainerHigh) BackColor = Theme.SurfaceContainerHigh;
        if (!Visible) Visible = true;
        BringToFront();
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = 0;
        if (!rAccept.IsEmpty && rAccept.Contains(e.Location)) h = 1;
        else if (!rDecline.IsEmpty && rDecline.Contains(e.Location)) h = 2;
        else if (!rBlock.IsEmpty && rBlock.Contains(e.Location)) h = 3;
        else if (!rClose.IsEmpty && rClose.Contains(e.Location)) h = 4;
        if (h != hoverIdx)
        {
            hoverIdx = h;
            Cursor = h > 0 ? AppCursors.Hand : AppCursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoverIdx != 0)
        {
            hoverIdx = 0;
            Cursor = AppCursors.Default;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            base.OnMouseDown(e);
            return;
        }
        string uid = currentUserId;
        string uname = currentUsername;
#if METROLIST_DEV
        if (previewMode)
        {
            string act = null;
            if (!rAccept.IsEmpty && rAccept.Contains(e.Location)) act = "Accept";
            else if (!rDecline.IsEmpty && rDecline.Contains(e.Location)) act = "Decline";
            else if (!rBlock.IsEmpty && rBlock.Contains(e.Location)) act = "Block";
            else if (!rClose.IsEmpty && rClose.Contains(e.Location)) act = "Close";
            if (act != null)
            {
                previewMode = false;
                Visible = false;
                if (OnPreviewAction != null) OnPreviewAction(act + " pressed for " + uname);
                return;
            }
        }
#endif
        if (!rAccept.IsEmpty && rAccept.Contains(e.Location))
        {
            if (OnAccept != null && !string.IsNullOrEmpty(uid)) OnAccept(uid);
            SyncPendingRequests();
            return;
        }
        if (!rDecline.IsEmpty && rDecline.Contains(e.Location))
        {
            if (OnDecline != null && !string.IsNullOrEmpty(uid)) OnDecline(uid, uname);
            SyncPendingRequests();
            return;
        }
        if (!rBlock.IsEmpty && rBlock.Contains(e.Location))
        {
            if (OnBlock != null && (!string.IsNullOrEmpty(uid) || !string.IsNullOrEmpty(uname))) OnBlock(uid, uname);
            SyncPendingRequests();
            return;
        }
        if (!rClose.IsEmpty && rClose.Contains(e.Location))
        {
            ListenTogetherSounds.StopJoinRequestAlertLoop();
            Visible = false;
            return;
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (BackColor != Theme.SurfaceContainerHigh) BackColor = Theme.SurfaceContainerHigh;
        g.Clear(Theme.SurfaceContainerHigh);

        M3Snackbar.DrawContainer(g, new RectangleF(0f, 0f, Width, Height), M3SnackbarTone.Standard, M3Snackbar.CornerRadiusPx, true);

        int pad = Dimensions.Dp(13);
        int icoBgSz = Dimensions.Dp(34);
        RectangleF icoCircle = new RectangleF(pad, pad, icoBgSz, icoBgSz);
        using (SolidBrush ib = new SolidBrush(Theme.PrimaryContainer))
            g.FillEllipse(ib, icoCircle);
        float icoSz = Dimensions.DpF(17f);
        Ico.Draw(g, IK.ListenTogether,
            new RectangleF(icoCircle.X + (icoBgSz - icoSz) * 0.5f, icoCircle.Y + (icoBgSz - icoSz) * 0.5f, icoSz, icoSz),
            Theme.OnPrimaryContainer);

        int closeSz = Dimensions.Dp(26);
        rClose = new Rectangle(Width - pad - closeSz, pad + Dimensions.Dp(1), closeSz, closeSz);
        M3Snackbar.DrawDismissButton(g, rClose, hoverIdx == 4 ? 1f : 0f, 0f);

        int textX = (int)icoCircle.Right + Dimensions.Dp(11);
        int textRight = rClose.X - Dimensions.Dp(6);
        int textW = Math.Max(40, textRight - textX);

        string titleText = queuedCount > 1 ? ("Join request (+" + (queuedCount - 1) + " more)") : "Join request";
        Txt.Draw(g, titleText, queuedCount > 1 ? CountFont : TitleFont, Theme.Text,
            new RectangleF(textX, pad - Dimensions.Dp(1), textW, Dimensions.Dp(18)), 0);

        string subText = currentUsername + " wants to join your room";
        Txt.Draw(g, subText, SubFont, Theme.Muted,
            new RectangleF(textX, pad + Dimensions.Dp(17), textW, Dimensions.Dp(17)), 0);

        int btnH = Dimensions.Dp(30);
        int btnY = Height - pad - btnH;
        int btnGap = Dimensions.Dp(8);
        int totalBtnW = Math.Max(90, Width - pad * 2);
        int btnW = (totalBtnW - btnGap * 2) / 3;

        rAccept = new Rectangle(pad, btnY, btnW, btnH);
        rDecline = new Rectangle(rAccept.Right + btnGap, btnY, btnW, btnH);
        rBlock = new Rectangle(rDecline.Right + btnGap, btnY, Width - pad - (rDecline.Right + btnGap), btnH);

        M3Buttons.DrawButton(g, rAccept, "Accept", BtnFont, null, false, M3ButtonStyle.Filled, hoverIdx == 1 ? 1f : 0f, 0f, true);
        M3Buttons.DrawButton(g, rDecline, "Decline", BtnFont, null, false, M3ButtonStyle.Outlined, hoverIdx == 2 ? 1f : 0f, 0f, true);
        M3Buttons.DrawButton(g, rBlock, "Block", BtnFont, null, false,
            Color.FromArgb(42, Theme.Error), Theme.Error, Color.FromArgb(120, Theme.Error),
            -1f, 0f, hoverIdx == 3 ? 1f : 0f, 0f, true, false);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Region != null)
        {
            Region reg = Region;
            Region = null;
            try { reg.Dispose(); } catch { }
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
