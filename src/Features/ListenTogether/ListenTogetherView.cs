using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// 1:1 port of ui/listentogether/ListenTogetherScreen.kt + host moderation & inline settings
partial class ListenTogetherView : Control, IUiComponent
{
    private class InlineBtnHit
    {
        public Rectangle Rect;
        public string Kind = ""; // accept_req, decline_req, block_req, kick_user, block_user, unblock_user, size_preset, votes_preset
        public string UserId = "";
        public string Username = "";
        public int Value = 0;
    }

    public Func<Track> GetCurrentTrack;
    public Func<double> GetCurrentPosition;
    public Func<bool> GetIsPlaying;
    public Action SettingsChanged;

    string roomCodeInput = "";
    int tabMode = 0; // 0 = Host, 1 = Join
    bool settingsMode = false;
    int scrollY, scrollTarget, contentH;
    float enterAnim = 1f, copyPillAnim = 0f;
    DateTime copiedUntil = DateTime.MinValue;
    System.Windows.Forms.Timer copyFeedbackTimer;

    CueTextBox txtUsername;
    CueTextBox txtRoomCode;
    CueTextBox txtServerUrl;
    bool syncingBoxes = false;

    Rectangle tabHostRect, tabJoinRect, btnEditUserRect, btnEditCodeRect, btnCopyCodeRect, btnCreateJoinRect, btnSettingsCardRect;
    Rectangle btnServerInputRect, btnResetServerRect, btnSizeDecRect, btnSizeIncRect, btnAutoApproveRect, btnBringToFrontRect, btnSongVotingRect;
    readonly List<InlineBtnHit> dynamicHits = new List<InlineBtnHit>();
    int hoverBtn = -1; // 1=HostTab, 4=CreateJoin/Leave, 5=Settings, 6=JoinTab, 7=CopyCode, 9=ResetSrv, 10=SizeDec, 11=SizeInc, 12=AutoApprove, 13=BringToFront, 14=SongVoting
    int hoverDynamicIdx = -1;
    readonly TouchScroller touchScroll = new TouchScroller();

    static Font HeadlineFont { get { return Theme.PxFont("Segoe UI", 18.0f, FontStyle.Bold); } }
    static Font SubFont { get { return Theme.PxFont("Segoe UI", 8.5f, FontStyle.Regular); } }
    static Font StatusBoldFont { get { return Theme.PxFont("Segoe UI", 9.5f, FontStyle.Bold); } }
    static Font PillBtnFont { get { return Theme.PxFont("Segoe UI", 9.5f, FontStyle.Bold); } }
    static Font InputFont { get { return Theme.PxFont("Segoe UI", 9.0f, FontStyle.Regular); } }
    static Font RoomCodeFont { get { return Theme.PxFont("Consolas", 16.5f, FontStyle.Bold); } }
    static Font BadgeFont { get { return Theme.PxFont("Segoe UI Semibold", 7.8f, FontStyle.Regular); } }
    static Font SmallPillFont { get { return Theme.PxFont("Segoe UI Semibold", 7.6f, FontStyle.Bold); } }
    static Font SettingsTitleFont { get { return Theme.PxFont("Segoe UI", 9.2f, FontStyle.Bold); } }
    static Font SettingsSubFont { get { return Theme.PxFont("Segoe UI", 7.8f, FontStyle.Regular); } }

    public void RefreshScale()
    {
        Font inf = InputFont;
        if (txtUsername != null) txtUsername.Font = inf;
        if (txtRoomCode != null) txtRoomCode.Font = inf;
        if (txtServerUrl != null) txtServerUrl.Font = inf;
        Invalidate();
    }
    static readonly int[] RoomSizePresets = new int[] { 2, 4, 8, 12, 16 };
    static readonly int[] VoteReqPresets = new int[] { 0, 1, 2, 3, 4 };

    public bool InSettingsMode { get { return settingsMode; } }

    public ListenTogetherView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.Black;
        copyFeedbackTimer = new System.Windows.Forms.Timer();
        copyFeedbackTimer.Interval = 1850;
        copyFeedbackTimer.Tick += delegate
        {
            copyFeedbackTimer.Stop();
            copiedUntil = DateTime.MinValue;
            Anim.Run(Anim.K(this, "copypill"), copyPillAnim, 0f, 220, Anim.OutQuart, delegate(float v) { copyPillAnim = v; Invalidate(); }, null);
            Invalidate();
        };
        InitInlineBoxes();
    }

    void InitInlineBoxes()
    {
        txtUsername = CreateInlineBox(false, "Username");
        txtUsername.MaxLength = 40;
        txtUsername.Text = ListenTogetherService.Username ?? "";
        txtUsername.TextChanged += delegate
        {
            if (syncingBoxes) return;
            CommitUsername(false);
        };
        txtUsername.Leave += delegate { CommitUsername(true); if (txtUsername != null) txtUsername.Visible = false; Invalidate(); };
        txtUsername.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CommitUsername(true);
                if (txtUsername != null) txtUsername.Visible = false;
                Focus();
                Invalidate();
            }
        };

        txtRoomCode = CreateInlineBox(true, "Room code");
        txtRoomCode.MaxLength = 20;
        txtRoomCode.TextChanged += delegate
        {
            if (syncingBoxes) return;
            roomCodeInput = (txtRoomCode.Text ?? "").Trim().ToUpperInvariant();
        };
        txtRoomCode.Leave += delegate { if (txtRoomCode != null) txtRoomCode.Visible = false; Invalidate(); };
        txtRoomCode.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                roomCodeInput = (txtRoomCode.Text ?? "").Trim().ToUpperInvariant();
                if (!string.IsNullOrEmpty(roomCodeInput))
                {
                    CommitUsername(true);
                    if (txtRoomCode != null) txtRoomCode.Visible = false;
                    Focus();
                    ListenTogetherService.JoinRoom(roomCodeInput, ListenTogetherService.Username);
                    Invalidate();
                }
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                if (txtRoomCode != null) txtRoomCode.Visible = false;
                Focus();
                Invalidate();
            }
        };

        txtServerUrl = CreateInlineBox(false, ListenTogetherService.DefaultServerUrl);
        txtServerUrl.MaxLength = 256;
        txtServerUrl.Text = ListenTogetherService.ServerUrl ?? ListenTogetherService.DefaultServerUrl;
        txtServerUrl.TextChanged += delegate
        {
            if (syncingBoxes) return;
            CommitServerUrl(false);
        };
        txtServerUrl.Leave += delegate { CommitServerUrl(true); if (txtServerUrl != null) txtServerUrl.Visible = false; Invalidate(); };
        txtServerUrl.KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CommitServerUrl(true);
                if (txtServerUrl != null) txtServerUrl.Visible = false;
                Focus();
                Invalidate();
            }
        };

        Controls.Add(txtUsername);
        Controls.Add(txtRoomCode);
        Controls.Add(txtServerUrl);
        ApplyTheme();
    }

    CueTextBox CreateInlineBox(bool uppercase, string cue)
    {
        CueTextBox tb = new CueTextBox();
        tb.BorderStyle = BorderStyle.None;
        tb.Font = InputFont;
        tb.Visible = false;
        tb.TabStop = false;
        tb.CharacterCasing = uppercase ? CharacterCasing.Upper : CharacterCasing.Normal;
        tb.Placeholder = cue ?? "";
        tb.PlaceholderColor = Theme.Muted;
        tb.GotFocus += delegate { Invalidate(); };
        tb.LostFocus += delegate { Invalidate(); };
        tb.MouseWheel += delegate(object s, MouseEventArgs we) { OnMouseWheel(we); };
        return tb;
    }

    void CommitUsername(bool notify)
    {
        if (txtUsername == null) return;
        string trimmed = (txtUsername.Text ?? "").Trim();
        if (!string.IsNullOrEmpty(trimmed))
            ListenTogetherService.Username = trimmed;
        if (notify && SettingsChanged != null) SettingsChanged();
    }

    void CommitServerUrl(bool notify)
    {
        if (txtServerUrl == null) return;
        string trimmed = (txtServerUrl.Text ?? "").Trim();
        if (!string.IsNullOrEmpty(trimmed))
            ListenTogetherService.ServerUrl = trimmed;
        if (notify && SettingsChanged != null) SettingsChanged();
    }

    public void ApplyTheme()
    {
        CueTextBox[] boxes = new CueTextBox[] { txtUsername, txtRoomCode, txtServerUrl };
        for (int i = 0; i < boxes.Length; i++)
        {
            if (boxes[i] == null) continue;
            if (boxes[i].BackColor != Theme.Bg) boxes[i].BackColor = Theme.Bg;
            if (boxes[i].ForeColor != Theme.Text) boxes[i].ForeColor = Theme.Text;
            if (boxes[i].PlaceholderColor != Theme.Muted) boxes[i].PlaceholderColor = Theme.Muted;
        }
        Invalidate();
    }

    public void SetSettingsMode(bool open)
    {
        if (open && ListenTogetherService.IsActive) return;
        if (settingsMode == open) return;
        CommitUsername(false);
        CommitServerUrl(false);
        HideInlineBoxes();
        settingsMode = open;
        Anim.ResetScroll(this, "scroll", ref scrollY, ref scrollTarget);
        SyncBoxTextsFromService();
        AnimateEnter();
        Invalidate();
    }

    void SyncBoxTextsFromService()
    {
        syncingBoxes = true;
        try
        {
            if (txtUsername != null && !txtUsername.Focused)
                txtUsername.Text = ListenTogetherService.Username ?? "";
            if (txtRoomCode != null && !txtRoomCode.Focused)
                txtRoomCode.Text = roomCodeInput ?? "";
            if (txtServerUrl != null && !txtServerUrl.Focused)
                txtServerUrl.Text = ListenTogetherService.ServerUrl ?? ListenTogetherService.DefaultServerUrl;
        }
        finally { syncingBoxes = false; }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible)
        {
            HideInlineBoxes();
            gpuDoc.ReleaseTextures();
        }
        else
        {
            SyncBoxTextsFromService();
            ApplyTheme();
        }
    }

    void HideInlineBoxes()
    {
        if (txtUsername != null && txtUsername.Visible) txtUsername.Visible = false;
        if (txtRoomCode != null && txtRoomCode.Visible) txtRoomCode.Visible = false;
        if (txtServerUrl != null && txtServerUrl.Visible) txtServerUrl.Visible = false;
    }

    bool IsInlineRectInViewport(Rectangle hostRect)
    {
        return Visible && !hostRect.IsEmpty &&
               hostRect.Top >= Dimensions.Dp(4) && hostRect.Bottom <= Height - Dimensions.Dp(4);
    }

    Rectangle GetInlineTextBounds(Rectangle hostRect, int leftOffset, int rightPad, CueTextBox tb)
    {
        int x = hostRect.X + leftOffset;
        int w = Math.Max(40, hostRect.Right - x - rightPad);
        int textH = Math.Max(12, tb != null ? tb.PreferredHeight : InputFont.Height);
        int y = hostRect.Y + (hostRect.Height - textH) / 2;
        return new Rectangle(x, y, w, textH);
    }

    void PositionInlineBox(CueTextBox tb, Rectangle hostRect, int leftOffset, int rightPad, bool shouldShow)
    {
        if (tb == null) return;
        bool inViewport = shouldShow && IsInlineRectInViewport(hostRect);
        if (!inViewport)
        {
            if (tb.Visible) tb.Visible = false;
            return;
        }
        Rectangle tr = GetInlineTextBounds(hostRect, leftOffset, rightPad, tb);
        if (tb.BackColor != Theme.Bg) tb.BackColor = Theme.Bg;
        if (tb.ForeColor != Theme.Text) tb.ForeColor = Theme.Text;
        if (tb.PlaceholderColor != Theme.Muted) tb.PlaceholderColor = Theme.Muted;
        if (tb.Left != tr.X || tb.Top != tr.Y || tb.Width != tr.Width || tb.Height != tr.Height)
            tb.SetBounds(tr.X, tr.Y, tr.Width, tr.Height);
        if (!tb.Visible) tb.Visible = true;
    }

    void ActivateInlineBox(CueTextBox tb, Rectangle hostRect, int leftOffset, int rightPad)
    {
        if (tb == null || hostRect.IsEmpty) return;
        SyncBoxTextsFromService();
        PositionInlineBox(tb, hostRect, leftOffset, rightPad, true);
        if (tb.Visible)
        {
            tb.Focus();
            tb.SelectionStart = tb.Text != null ? tb.Text.Length : 0;
            tb.SelectionLength = 0;
            Invalidate();
        }
    }

    void DrawInlineField(Graphics g, Rectangle rect, IK icon, CueTextBox tb, string valueText, string placeholder, float iconSize, int iconOff, int textOff)
    {
        bool focused = tb != null && tb.Focused;
        bool showNative = tb != null && tb.Visible && focused && enterAnim >= 0.999f && IsInlineRectInViewport(rect);

        using (GraphicsPath gp = Gfx.Round(rect, Dimensions.Dp(12)))
        using (SolidBrush ib = new SolidBrush(Theme.Bg))
        using (Pen ip = new Pen(focused ? Theme.Accent : Theme.OutlineVariant, 1f))
        {
            g.FillPath(ib, gp);
            g.DrawPath(ip, gp);
        }
        Ico.Draw(g, icon, new RectangleF(rect.X + iconOff, rect.Y + (rect.Height - iconSize) * 0.5f, iconSize, iconSize), Theme.Muted);

        if (showNative)
        {
            PositionInlineBox(tb, rect, textOff, Dimensions.Dp(10), true);
        }
        else
        {
            if (tb != null && tb.Visible) tb.Visible = false;
            bool hasVal = !string.IsNullOrEmpty(valueText);
            string shown = hasVal ? valueText : placeholder;
            Rectangle tr = GetInlineTextBounds(rect, textOff, Dimensions.Dp(10), tb);
            Txt.Draw(g, shown, InputFont, hasVal ? Theme.Text : Theme.Muted, tr, 0);
        }
    }

    public void AnimateEnter()
    {
        HideInlineBoxes();
        enterAnim = 0f;
        Anim.Run(Anim.K(this, "enter"), 0f, 1f, 210, Anim.OutQuart, delegate(float v) { enterAnim = v; Invalidate(); }, null);
    }

    public int ScrollOffset { get { return scrollY; } }
    public int ScrollMax { get { return Math.Max(0, contentH - Height); } }

    public void ScrollByWheel(int delta)
    {
        if (txtUsername != null && txtUsername.Visible) txtUsername.Visible = false;
        if (txtRoomCode != null && txtRoomCode.Visible) txtRoomCode.Visible = false;
        if (txtServerUrl != null && txtServerUrl.Visible) txtServerUrl.Visible = false;
        int max = ScrollMax;
        Anim.SmoothScroll(this, "scroll", scrollY, ref scrollTarget, -delta * 0.85f, max, 230,
            delegate(int v) { scrollY = v; Invalidate(); });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DisposeGpuResources();
            if (copyFeedbackTimer != null) copyFeedbackTimer.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        ScrollByWheel(e.Delta);
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int maxS = Math.Max(0, contentH - Height);

        if (touchScroll.Move(this, "scroll", e, ref scrollY, ref scrollTarget, maxS,
            delegate { hoverBtn = -1; hoverDynamicIdx = -1; },
            delegate { Invalidate(); }))
        {
            base.OnMouseMove(e);
            return;
        }

        int hd = -1;
        for (int i = 0; i < dynamicHits.Count; i++)
        {
            if (dynamicHits[i].Rect.Contains(e.Location)) { hd = i; break; }
        }

        int hb = -1;
        if (hd < 0)
        {
            if (!btnResetServerRect.IsEmpty && btnResetServerRect.Contains(e.Location)) hb = 9;
            else if (!btnSizeDecRect.IsEmpty && btnSizeDecRect.Contains(e.Location)) hb = 10;
            else if (!btnSizeIncRect.IsEmpty && btnSizeIncRect.Contains(e.Location)) hb = 11;
            else if (!btnAutoApproveRect.IsEmpty && btnAutoApproveRect.Contains(e.Location)) hb = 12;
            else if (!btnBringToFrontRect.IsEmpty && btnBringToFrontRect.Contains(e.Location)) hb = 13;
            else if (!btnSongVotingRect.IsEmpty && btnSongVotingRect.Contains(e.Location)) hb = 14;
            else if (!tabHostRect.IsEmpty && tabHostRect.Contains(e.Location)) hb = 1;
            else if (!tabJoinRect.IsEmpty && tabJoinRect.Contains(e.Location)) hb = 6;
            else if (!btnCopyCodeRect.IsEmpty && btnCopyCodeRect.Contains(e.Location)) hb = 7;
            else if (!btnCreateJoinRect.IsEmpty && btnCreateJoinRect.Contains(e.Location)) hb = 4;
            else if (!ListenTogetherService.IsActive && !btnSettingsCardRect.IsEmpty && btnSettingsCardRect.Contains(e.Location)) hb = 5;
        }

        bool overInput = (!btnEditUserRect.IsEmpty && btnEditUserRect.Contains(e.Location)) ||
                         (!btnEditCodeRect.IsEmpty && btnEditCodeRect.Contains(e.Location)) ||
                         (!btnServerInputRect.IsEmpty && btnServerInputRect.Contains(e.Location));

        Cursor targetCursor = overInput ? AppCursors.IBeam : ((hb > 0 || hd >= 0) ? AppCursors.Hand : AppCursors.Default);
        if (Cursor != targetCursor) Cursor = targetCursor;

        if (hb != hoverBtn || hd != hoverDynamicIdx)
        {
            hoverBtn = hb;
            hoverDynamicIdx = hd;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoverBtn != -1 || hoverDynamicIdx != -1)
        {
            hoverBtn = -1;
            hoverDynamicIdx = -1;
            Cursor = AppCursors.Default;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        touchScroll.End(this, "scroll", ref scrollY, ref scrollTarget, ScrollMax,
            delegate(int v) { scrollY = v; Invalidate(); });
        base.OnMouseUp(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;

        if (!btnEditUserRect.IsEmpty && btnEditUserRect.Contains(e.Location))
        {
            ActivateInlineBox(txtUsername, btnEditUserRect, settingsMode ? Dimensions.Dp(34) : Dimensions.Dp(38), Dimensions.Dp(10));
            return;
        }
        if (!btnEditCodeRect.IsEmpty && btnEditCodeRect.Contains(e.Location))
        {
            ActivateInlineBox(txtRoomCode, btnEditCodeRect, Dimensions.Dp(38), Dimensions.Dp(10));
            return;
        }
        if (!btnServerInputRect.IsEmpty && btnServerInputRect.Contains(e.Location))
        {
            ActivateInlineBox(txtServerUrl, btnServerInputRect, Dimensions.Dp(34), Dimensions.Dp(10));
            return;
        }

        Focus();

        int maxS = Math.Max(0, contentH - Height);

        for (int i = 0; i < dynamicHits.Count; i++)
        {
            InlineBtnHit h = dynamicHits[i];
            if (!h.Rect.Contains(e.Location)) continue;
            if (h.Kind == "accept_req")
            {
                ListenTogetherService.ApproveUser(h.UserId, true);
            }
            else if (h.Kind == "decline_req")
            {
                ListenTogetherService.RejectUser(h.UserId, "Declined by host");
            }
            else if (h.Kind == "block_req" || h.Kind == "block_user")
            {
                ListenTogetherService.BlockUser(h.Username, h.UserId);
                if (SettingsChanged != null) SettingsChanged();
            }
            else if (h.Kind == "kick_user")
            {
                ListenTogetherService.KickUser(h.UserId, "Kicked by host");
            }
            else if (h.Kind == "unblock_user")
            {
                ListenTogetherService.UnblockUser(h.Username);
                if (SettingsChanged != null) SettingsChanged();
            }
            else if (h.Kind == "size_preset")
            {
                ListenTogetherService.SetMaxRoomSize(h.Value);
                if (SettingsChanged != null) SettingsChanged();
            }
            else if (h.Kind == "votes_preset")
            {
                if (ListenTogetherService.SongVotingEnabled)
                {
                    ListenTogetherService.SetVotesRequired(h.Value);
                    if (SettingsChanged != null) SettingsChanged();
                }
            }
            Invalidate();
            return;
        }

        if (settingsMode)
        {
            if (!btnResetServerRect.IsEmpty && btnResetServerRect.Contains(e.Location))
            {
                ListenTogetherService.ServerUrl = ListenTogetherService.DefaultServerUrl;
                syncingBoxes = true;
                try
                {
                    if (txtServerUrl != null)
                        txtServerUrl.Text = ListenTogetherService.DefaultServerUrl;
                }
                finally { syncingBoxes = false; }
                SyncBoxTextsFromService();
                if (SettingsChanged != null) SettingsChanged();
                Invalidate();
                return;
            }
            if (!btnSizeDecRect.IsEmpty && btnSizeDecRect.Contains(e.Location))
            {
                ListenTogetherService.SetMaxRoomSize(ListenTogetherService.MaxRoomSize - 1);
                if (SettingsChanged != null) SettingsChanged();
                Invalidate();
                return;
            }
            if (!btnSizeIncRect.IsEmpty && btnSizeIncRect.Contains(e.Location))
            {
                ListenTogetherService.SetMaxRoomSize(ListenTogetherService.MaxRoomSize + 1);
                if (SettingsChanged != null) SettingsChanged();
                Invalidate();
                return;
            }
            if (!btnAutoApproveRect.IsEmpty && btnAutoApproveRect.Contains(e.Location))
            {
                ListenTogetherService.AutoApproveJoinRequests = !ListenTogetherService.AutoApproveJoinRequests;
                if (SettingsChanged != null) SettingsChanged();
                Invalidate();
                return;
            }
            if (!btnBringToFrontRect.IsEmpty && btnBringToFrontRect.Contains(e.Location))
            {
                ListenTogetherService.BringToFrontOnJoin = !ListenTogetherService.BringToFrontOnJoin;
                if (SettingsChanged != null) SettingsChanged();
                Invalidate();
                return;
            }
            if (!btnSongVotingRect.IsEmpty && btnSongVotingRect.Contains(e.Location))
            {
                ListenTogetherService.SongVotingEnabled = !ListenTogetherService.SongVotingEnabled;
                if (SettingsChanged != null) SettingsChanged();
                Invalidate();
                return;
            }
            return;
        }

        if (!tabHostRect.IsEmpty && tabHostRect.Contains(e.Location))
        {
            if (tabMode != 0)
            {
                if (txtRoomCode != null && txtRoomCode.Visible) txtRoomCode.Visible = false;
                tabMode = 0;
                Invalidate();
            }
            return;
        }
        if (!tabJoinRect.IsEmpty && tabJoinRect.Contains(e.Location))
        {
            if (tabMode != 1) { tabMode = 1; Invalidate(); }
            return;
        }
        if (!btnCopyCodeRect.IsEmpty && btnCopyCodeRect.Contains(e.Location))
        {
            string rc = ListenTogetherService.RoomCode;
            if (!string.IsNullOrEmpty(rc))
            {
                try { Clipboard.SetText(rc); } catch { }
                copiedUntil = DateTime.Now.AddMilliseconds(1800);
                copyFeedbackTimer.Stop();
                copyFeedbackTimer.Start();
                Anim.Run(Anim.K(this, "copypill"), copyPillAnim, 1f, 200, Anim.OutQuart, delegate(float v) { copyPillAnim = v; Invalidate(); }, null);
                Invalidate();
            }
            return;
        }
        if (!btnCreateJoinRect.IsEmpty && btnCreateJoinRect.Contains(e.Location))
        {
            CommitUsername(true);
            if (txtRoomCode != null)
                roomCodeInput = (txtRoomCode.Text ?? "").Trim().ToUpperInvariant();

            if (ListenTogetherService.IsConnected || ListenTogetherService.IsConnecting || ListenTogetherService.WaitingForApproval)
            {
                ListenTogetherService.LeaveRoom();
            }
            else if (tabMode == 0)
            {
                ListenTogetherService.CreateRoom(ListenTogetherService.Username);
            }
            else
            {
                string code = roomCodeInput;
                if (string.IsNullOrEmpty(code))
                {
                    ActivateInlineBox(txtRoomCode, btnEditCodeRect, Dimensions.Dp(38), Dimensions.Dp(10));
                    ListenTogetherService.StatusText = "Enter a room code to join";
                    Invalidate();
                    return;
                }
                ListenTogetherService.JoinRoom(code, ListenTogetherService.Username);
            }
            Invalidate();
            return;
        }
        if (!btnSettingsCardRect.IsEmpty && btnSettingsCardRect.Contains(e.Location))
        {
            if (!ListenTogetherService.IsActive)
                SetSettingsMode(true);
            return;
        }
        touchScroll.Begin(this, "scroll", e.Location, scrollY, ScrollMax);
    }

    public void OnThemeChanged()
    {
        if (!Visible) return;
        if (BackColor != Theme.Bg) BackColor = Theme.Bg;
        ApplyTheme();
    }

    public void OnScaleChanged()
    {
        RefreshScale();
    }
}
