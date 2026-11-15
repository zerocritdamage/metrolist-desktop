using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// ===============================================================
//  Metrolist Dedicated Material 3 Screen & Navigation Controls
//  1:1 ports of AppNavigation.kt (screenshot_1.png)
//  and ListenTogetherScreen.kt (screenshot_4.png)
// ===============================================================

class MetrolistRailItem : Control
{
    public IK Kind;
    bool selected;
    float selAmt, hoverAmt;
    static readonly Font RailFont = new Font("Segoe UI", 8.5f, FontStyle.Regular);
    static readonly Font RailBoldFont = new Font("Segoe UI", 8.5f, FontStyle.Regular);

    public MetrolistRailItem(IK kind, string text)
    {
        Kind = kind;
        Text = text;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
    }

    public bool Selected
    {
        get { return selected; }
        set
        {
            if (selected == value) return;
            selected = value;
            Anim.Run(Anim.K(this, "sel"), selAmt, value ? 1f : 0f, 220, Anim.InOut,
                     delegate(float v) { selAmt = v; Invalidate(); }, null);
        }
    }

    void Hover(float to)
    {
        Anim.Run(Anim.K(this, "h"), hoverAmt, to, 140, Anim.Out,
                 delegate(float v) { hoverAmt = v; Invalidate(); }, null);
    }

    protected override void OnMouseEnter(EventArgs e) { Hover(1f); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover(0f); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color navBg = Theme.PureBlack ? Color.Black : Theme.Surface;
        g.Clear(navBg);

        // Material 3 NavigationBar compact capsule indicator with generous bottom padding
        int pillW = 48, pillH = 28;
        int pillX = (Width - pillW) / 2;
        int pillY = 9;
        Rectangle pillRect = new Rectangle(pillX, pillY, pillW, pillH);

        if (hoverAmt > 0.01f || selAmt > 0.01f)
        {
            int curW = (int)(28 + (pillW - 28) * Math.Max(selAmt, hoverAmt * 0.6f));
            Rectangle animPill = new Rectangle((Width - curW) / 2, pillY, curW, pillH);
            Color activePillCol = Theme.Container;
            Color fill = Util.Lerp(Util.Lerp(navBg, Theme.SurfaceHigh, hoverAmt), activePillCol, selAmt);
            using (GraphicsPath gp = Gfx.Round(animPill, pillH / 2))
            using (SolidBrush sb = new SolidBrush(fill))
                g.FillPath(sb, gp);
        }

        Color icoCol = Util.Lerp(Color.FromArgb(168, 171, 184), Color.FromArgb(228, 230, 255), selAmt);
        if (selAmt < 0.1f && hoverAmt > 0.1f) icoCol = Util.Lerp(Color.FromArgb(168, 171, 184), Color.White, hoverAmt * 0.7f);
        Ico.Draw(g, Kind, new RectangleF((Width - 20) / 2f, pillY + (pillH - 20) / 2f, 20, 20), icoCol, selAmt > 0.5f);

        Color txtCol = Util.Lerp(Color.FromArgb(168, 171, 184), Color.White, selAmt);
        Txt.Draw(g, Text, selAmt > 0.5f ? RailBoldFont : RailFont, txtCol,
                 new RectangleF(0, pillRect.Bottom + 4, Width, 18), 1);
    }
}

// ===============================================================
//  1:1 Port of ListenTogetherScreen.kt (screenshot_4.png)
//  - Top 76x76 #4E5472 circle with white people icon + "Listen Together" + 2-line subtitle
//  - Card 1 (#1B1C26 rounded-24px): "● Disconnected" + full-width #C5C6FF "[ 🔗 Connect ]" pill button
//  - Card 2 (#1B1C26 rounded-24px): "[ 👤 Username ]" input box + "[ 👥 Room code ]" input box + "[ + Create ]" tonal pill
//  - Card 3 (#1B1C26 rounded-20px): "[ ⚙ Settings - Configure server, username, and more  → ]"
// ===============================================================
class ListenTogetherView : Control
{
    public Func<Track> GetCurrentTrack;
    public Func<double> GetCurrentPosition;
    public Func<bool> GetIsPlaying;
    public Action<Track> PlaySuggestedTrack;
    public Action SettingsChanged;

    string roomCodeInput = "";
    int scrollY, scrollTarget, contentH, dragOff;
    bool hoverBar, dragBar;
    float barAlpha, enterAnim = 1f;
    System.Windows.Forms.Timer barHideTimer;

    Rectangle btnConnectRect, btnEditUserRect, btnEditCodeRect, btnCreateJoinRect, btnSettingsCardRect;
    int hoverBtn = -1;

    static readonly Font HeadlineFont = new Font("Segoe UI", 14.5f, FontStyle.Bold);
    static readonly Font SubFont = new Font("Segoe UI", 8.2f, FontStyle.Regular);
    static readonly Font StatusBoldFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);
    static readonly Font PillBtnFont = new Font("Segoe UI", 9.0f, FontStyle.Bold);
    static readonly Font InputFont = new Font("Segoe UI", 8.8f, FontStyle.Regular);
    static readonly Font SettingsTitleFont = new Font("Segoe UI", 9.2f, FontStyle.Bold);
    static readonly Font SettingsSubFont = new Font("Segoe UI", 7.8f, FontStyle.Regular);

    public ListenTogetherView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.Black;
        barHideTimer = new System.Windows.Forms.Timer();
        barHideTimer.Interval = 950;
        barHideTimer.Tick += delegate
        {
            barHideTimer.Stop();
            if (!hoverBar && !dragBar)
                Anim.Run(Anim.K(this, "bar"), barAlpha, 0f, 320, Anim.InOut, delegate(float v) { barAlpha = v; Invalidate(); }, null);
        };
    }

    public void AnimateEnter()
    {
        enterAnim = 0f;
        Anim.Run(Anim.K(this, "enter"), 0f, 1f, 210, Anim.OutQuart, delegate(float v) { enterAnim = v; Invalidate(); }, null);
    }

    void ShowFloatingBar()
    {
        if (contentH <= Height) return;
        barHideTimer.Stop();
        barHideTimer.Start();
        if (barAlpha < 0.99f)
            Anim.Run(Anim.K(this, "bar"), barAlpha, 1f, 120, Anim.Out, delegate(float v) { barAlpha = v; Invalidate(); }, null);
    }

    Rectangle BarThumb()
    {
        if (contentH <= Height || Height <= 16) return Rectangle.Empty;
        int trackTop = 4;
        int trackH = Height - 8;
        int th = Math.Max(28, (int)((long)trackH * Height / contentH));
        int maxS = Math.Max(1, contentH - Height);
        int ty = trackTop + (int)((long)scrollY * (trackH - th) / maxS);
        int w = (hoverBar || dragBar) ? 6 : 4;
        return new Rectangle(Width - w - 3, ty, w, th);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && barHideTimer != null) barHideTimer.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int max = Math.Max(0, contentH - Height);
        scrollTarget = Math.Max(0, Math.Min(max, scrollTarget - (int)(e.Delta * 0.85)));
        ShowFloatingBar();
        Anim.Run(Anim.K(this, "scroll"), scrollY, scrollTarget, 230, Anim.OutQuart, delegate(float v) { scrollY = (int)Math.Round(v); Invalidate(); }, null);
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragBar)
        {
            Rectangle th = BarThumb();
            int trackH = Math.Max(1, Height - 8 - th.Height);
            int maxS = Math.Max(0, contentH - Height);
            scrollY = scrollTarget = Math.Max(0, Math.Min(maxS, (int)((long)(e.Y - 4 - dragOff) * maxS / trackH)));
            ShowFloatingBar();
            Invalidate();
            base.OnMouseMove(e);
            return;
        }
        bool overBar = contentH > Height && e.X >= Width - 13;
        if (overBar != hoverBar)
        {
            hoverBar = overBar;
            if (hoverBar) ShowFloatingBar();
            else barHideTimer.Start();
            Invalidate();
        }
        int hb = -1;
        if (btnConnectRect.Contains(e.Location)) hb = 1;
        else if (btnEditUserRect.Contains(e.Location)) hb = 2;
        else if (btnEditCodeRect.Contains(e.Location)) hb = 3;
        else if (btnCreateJoinRect.Contains(e.Location)) hb = 4;
        else if (btnSettingsCardRect.Contains(e.Location)) hb = 5;

        if (hb != hoverBtn)
        {
            hoverBtn = hb;
            Cursor = hb > 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoverBar) { hoverBar = false; if (!dragBar) barHideTimer.Start(); Invalidate(); }
        if (hoverBtn != -1) { hoverBtn = -1; Cursor = Cursors.Default; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragBar) { dragBar = false; barHideTimer.Start(); Invalidate(); }
        base.OnMouseUp(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (e.Button != MouseButtons.Left) return;
        if (contentH > Height && e.X >= Width - 13)
        {
            Anim.Cancel(Anim.K(this, "scroll"));
            Rectangle th = BarThumb();
            if (e.Y >= th.Top && e.Y <= th.Bottom) dragOff = e.Y - th.Top;
            else
            {
                dragOff = th.Height / 2;
                int trackH = Math.Max(1, Height - 8 - th.Height);
                int maxS = Math.Max(0, contentH - Height);
                scrollY = scrollTarget = Math.Max(0, Math.Min(maxS, (int)((long)(e.Y - 4 - dragOff) * maxS / trackH)));
            }
            dragBar = true;
            ShowFloatingBar();
            Invalidate();
            return;
        }

        Form parentForm = FindForm();
        if (btnConnectRect.Contains(e.Location))
        {
            if (ListenTogetherService.IsConnected)
                ListenTogetherService.LeaveRoom();
            else
                ListenTogetherService.CreateRoom(ListenTogetherService.Username);
            Invalidate();
            return;
        }
        if (btnEditUserRect.Contains(e.Location))
        {
            string u = Dialogs.Prompt(parentForm, "Username", "Enter your username:", ListenTogetherService.Username);
            if (u != null)
            {
                ListenTogetherService.Username = u.Trim();
                if (SettingsChanged != null) SettingsChanged();
                Invalidate();
            }
            return;
        }
        if (btnEditCodeRect.Contains(e.Location))
        {
            string c = Dialogs.Prompt(parentForm, "Room code", "Enter room code (leave empty to create a room):", roomCodeInput);
            if (c != null)
            {
                roomCodeInput = c.Trim().ToUpperInvariant();
                Invalidate();
            }
            return;
        }
        if (btnCreateJoinRect.Contains(e.Location))
        {
            if (!string.IsNullOrEmpty(roomCodeInput))
                ListenTogetherService.JoinRoom(roomCodeInput, ListenTogetherService.Username);
            else
                ListenTogetherService.CreateRoom(ListenTogetherService.Username);
            Invalidate();
            return;
        }
        if (btnSettingsCardRect.Contains(e.Location))
        {
            string srv = Dialogs.Prompt(parentForm, "Listen Together Server", "Configure WebSocket server URL:", ListenTogetherService.ServerUrl);
            if (!string.IsNullOrEmpty(srv))
            {
                ListenTogetherService.ServerUrl = srv.Trim();
                if (SettingsChanged != null) SettingsChanged();
                Invalidate();
            }
            return;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.PureBlack ? Color.Black : Theme.Bg);
        if (enterAnim < 0.999f) g.TranslateTransform(0, (1f - enterAnim) * 14f);

        int cx = Width / 2;
        int colW = Math.Min(420, Math.Max(220, Width - 32));
        int lx = cx - colW / 2;
        int y = 8 - scrollY;

        // 1. Compact HeaderSection
        Rectangle badgeRect = new Rectangle(cx - 24, y, 48, 48);
        using (SolidBrush bb = new SolidBrush(Color.FromArgb(78, 84, 114)))
            g.FillEllipse(bb, badgeRect);
        Ico.Draw(g, IK.ListenTogether, new RectangleF(cx - 12, y + 12, 24, 24), Color.White);
        y += 56;

        Txt.Draw(g, "Listen Together", HeadlineFont, Color.White, new RectangleF(lx, y, colW, 24), 1);
        y += 26;

        string subCopy = "Listen to music with your friends in real-time. Create a room to be the host or join an existing room with a code.";
        int subH = 34;
        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
        using (SolidBrush subB = new SolidBrush(Color.FromArgb(165, 168, 182)))
        {
            SizeF sz = g.MeasureString(subCopy, SubFont, colW - 12, sf);
            subH = Math.Max(28, (int)Math.Ceiling(sz.Height) + 2);
            g.DrawString(subCopy, SubFont, subB, new RectangleF(lx + 6, y, colW - 12, subH), sf);
        }
        y += subH + 12;

        // 2. Card 1: Connection Status + Compact Lavender Pill Button
        bool connected = ListenTogetherService.IsConnected;
        Rectangle card1 = new Rectangle(lx, y, colW, 78);
        using (GraphicsPath gp = Gfx.Round(card1, 16))
        using (SolidBrush sb = new SolidBrush(Color.FromArgb(27, 28, 38))) // #1B1C26
            g.FillPath(sb, gp);

        string statStr = connected
            ? ("Connected (" + ListenTogetherService.RoomCode + ")")
            : "Disconnected";
        float statW = Txt.Measure(statStr, StatusBoldFont);
        float statStartX = cx - (statW + 14f) / 2f;
        using (SolidBrush dotB = new SolidBrush(connected ? Color.FromArgb(0x48, 0xCF, 0xAD) : Color.FromArgb(148, 150, 164)))
            g.FillEllipse(dotB, new RectangleF(statStartX, card1.Y + 15, 7f, 7f));
        Txt.Draw(g, statStr, StatusBoldFont, connected ? Color.FromArgb(0x48, 0xCF, 0xAD) : Color.FromArgb(170, 173, 188),
                 new RectangleF(statStartX + 13f, card1.Y + 9, statW + 14f, 18), 0);

        btnConnectRect = new Rectangle(card1.X + 14, card1.Y + 34, card1.Width - 28, 34);
        Color connFill = hoverBtn == 1 ? Color.FromArgb(212, 214, 255) : Color.FromArgb(197, 198, 255); // #C5C6FF
        using (GraphicsPath gp = Gfx.Round(btnConnectRect, 17))
        using (SolidBrush cb = new SolidBrush(connFill))
            g.FillPath(cb, gp);
        string connBtnTxt = connected ? "Disconnect" : "Connect";
        Txt.Draw(g, connBtnTxt, PillBtnFont, Color.FromArgb(24, 25, 38), btnConnectRect, 1);

        y += card1.Height + 10;

        // 3. Card 2: Compact Username + Room Code + Create/Join Pill
        Rectangle card2 = new Rectangle(lx, y, colW, 138);
        using (GraphicsPath gp = Gfx.Round(card2, 16))
        using (SolidBrush sb = new SolidBrush(Color.FromArgb(27, 28, 38))) // #1B1C26
            g.FillPath(sb, gp);

        // Input 1: [ 👤 Username ]
        btnEditUserRect = new Rectangle(card2.X + 14, card2.Y + 12, card2.Width - 28, 36);
        using (GraphicsPath gp = Gfx.Round(btnEditUserRect, 12))
        using (SolidBrush ib = new SolidBrush(hoverBtn == 2 ? Color.FromArgb(22, 24, 32) : Color.FromArgb(14, 15, 20)))
        using (Pen ip = new Pen(Color.FromArgb(62, 65, 80), 1f))
        {
            g.FillPath(ib, gp);
            g.DrawPath(ip, gp);
        }
        Ico.Draw(g, IK.Person, new RectangleF(btnEditUserRect.X + 12, btnEditUserRect.Y + 10, 16, 16), Color.FromArgb(160, 163, 178));
        bool hasUser = !string.IsNullOrEmpty(ListenTogetherService.Username) && ListenTogetherService.Username != "Metrolist User";
        string userLabel = hasUser ? ListenTogetherService.Username : "Username";
        Txt.Draw(g, userLabel, InputFont, hasUser ? Color.White : Color.FromArgb(160, 163, 178),
                 new RectangleF(btnEditUserRect.X + 36, btnEditUserRect.Y, btnEditUserRect.Width - 46, 36), 0);

        // Input 2: [ 👥 Room code ]
        btnEditCodeRect = new Rectangle(card2.X + 14, card2.Y + 54, card2.Width - 28, 36);
        using (GraphicsPath gp = Gfx.Round(btnEditCodeRect, 12))
        using (SolidBrush ib = new SolidBrush(hoverBtn == 3 ? Color.FromArgb(22, 24, 32) : Color.FromArgb(14, 15, 20)))
        using (Pen ip = new Pen(Color.FromArgb(62, 65, 80), 1f))
        {
            g.FillPath(ib, gp);
            g.DrawPath(ip, gp);
        }
        Ico.Draw(g, IK.ListenTogether, new RectangleF(btnEditCodeRect.X + 12, btnEditCodeRect.Y + 10, 16, 16), Color.FromArgb(160, 163, 178));
        bool hasCode = !string.IsNullOrEmpty(roomCodeInput);
        string codeLabel = hasCode ? roomCodeInput : "Room code";
        Txt.Draw(g, codeLabel, InputFont, hasCode ? Color.White : Color.FromArgb(160, 163, 178),
                 new RectangleF(btnEditCodeRect.X + 36, btnEditCodeRect.Y, btnEditCodeRect.Width - 46, 36), 0);

        // Full-width "[ + Create ]" (or Join) pill button
        btnCreateJoinRect = new Rectangle(card2.X + 14, card2.Y + 96, card2.Width - 28, 32);
        using (GraphicsPath gp = Gfx.Round(btnCreateJoinRect, 16))
        using (SolidBrush cb = new SolidBrush(hoverBtn == 4 ? Color.FromArgb(68, 71, 90) : Color.FromArgb(53, 55, 70)))
            g.FillPath(cb, gp);
        string actionLabel = hasCode ? "+   Join" : "+   Create";
        Txt.Draw(g, actionLabel, PillBtnFont, Color.FromArgb(215, 218, 232), btnCreateJoinRect, 1);

        y += card2.Height + 10;

        // 4. Card 3: Compact Settings Card
        btnSettingsCardRect = new Rectangle(lx, y, colW, 52);
        using (GraphicsPath gp = Gfx.Round(btnSettingsCardRect, 16))
        using (SolidBrush sb = new SolidBrush(hoverBtn == 5 ? Color.FromArgb(36, 38, 50) : Color.FromArgb(27, 28, 38)))
            g.FillPath(sb, gp);

        Ico.Draw(g, IK.Gear, new RectangleF(btnSettingsCardRect.X + 14, btnSettingsCardRect.Y + 17, 18, 18), Color.FromArgb(197, 198, 255));
        Txt.Draw(g, "Settings", SettingsTitleFont, Color.White, new RectangleF(btnSettingsCardRect.X + 42, btnSettingsCardRect.Y + 8, colW - 80, 18), 0);
        Txt.Draw(g, "Configure server, username, and more", SettingsSubFont, Color.FromArgb(160, 163, 178),
                 new RectangleF(btnSettingsCardRect.X + 42, btnSettingsCardRect.Y + 26, colW - 80, 17), 0);
        Ico.Draw(g, IK.ChevronRight, new RectangleF(btnSettingsCardRect.Right - 30, btnSettingsCardRect.Y + 18, 16, 16),
                 hoverBtn == 5 ? Color.White : Color.FromArgb(170, 174, 192));

        y += btnSettingsCardRect.Height + 16;
        contentH = y + scrollY;

        if (enterAnim < 0.999f)
        {
            g.ResetTransform();
            int fadeA = Math.Max(0, Math.Min(255, (int)((1f - enterAnim) * 150)));
            if (fadeA > 0)
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(fadeA, Theme.PureBlack ? Color.Black : Theme.Bg)))
                    g.FillRectangle(fb, ClientRectangle);
        }

        if (contentH > Height)
        {
            float aFrac = (hoverBar || dragBar) ? 1f : Math.Max(0.18f, barAlpha);
            Rectangle th = BarThumb();
            if (!th.IsEmpty)
            {
                Color barCol = (hoverBar || dragBar)
                    ? Color.FromArgb((int)(185 * aFrac), Theme.Muted)
                    : Color.FromArgb((int)(85 * aFrac), Theme.SurfaceTop);
                using (GraphicsPath bp = Gfx.Round(th, Math.Max(1, th.Width / 2)))
                using (SolidBrush bb = new SolidBrush(barCol))
                    g.FillPath(bb, bp);
            }
        }
    }
}

// ===============================================================
//  1:1 Port of EqScreen.kt (00:31 - 00:32 in video)
//  - Top frequency response curve graph (2.5 to -2.5 dB, 100 / 1k / 10k Hz)
//  - (•) Disabled radio row + imported/built-in equalizer profiles
//  - Empty state icon + "No equalizer profiles" + light-blue [ Import profile ] pill button
// ===============================================================
class EqualizerView : Control
{
    public Action OnEqChanged;
    List<string> customProfiles = new List<string>();
    Dictionary<string, double[]> customBands = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);

    Rectangle graphRect, disabledRowRect, importBtnRect;
    List<Rectangle> profileRects = new List<Rectangle>();
    int hoverItem = -1;
    int dragBand = -1;
    float enterAnim = 1f;

    static readonly Font AxisFont = new Font("Segoe UI", 8f, FontStyle.Regular);
    static readonly Font RadioFont = new Font("Segoe UI", 11f, FontStyle.Regular);
    static readonly Font EmptyFont = new Font("Segoe UI", 11.5f, FontStyle.Regular);
    static readonly Font PillFont = new Font("Segoe UI", 9.5f, FontStyle.Regular);

    public EqualizerView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Color.Black;
    }

    public void AnimateEnter()
    {
        enterAnim = 0f;
        Anim.Run(Anim.K(this, "enter"), 0f, 1f, 210, Anim.OutQuart, delegate(float v) { enterAnim = v; Invalidate(); }, null);
    }

    public void ImportProfileInteractive()
    {
        Form owner = FindForm();
        using (OpenFileDialog ofd = new OpenFileDialog())
        {
            ofd.Title = "Import Equalizer APO / AutoEQ Profile (.txt, .json)";
            ofd.Filter = "Equalizer Profile (*.txt;*.json)|*.txt;*.json|All files (*.*)|*.*";
            if (ofd.ShowDialog(owner) == DialogResult.OK)
            {
                try
                {
                    double[] bands = new double[10];
                    foreach (string line in System.IO.File.ReadAllLines(ofd.FileName, System.Text.Encoding.UTF8))
                    {
                        if (line.IndexOf("Fc", StringComparison.OrdinalIgnoreCase) >= 0 &&
                            line.IndexOf("Gain", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            var mFc = System.Text.RegularExpressions.Regex.Match(line, @"Fc\s+([\d.]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            var mGain = System.Text.RegularExpressions.Regex.Match(line, @"Gain\s+([+-]?[\d.]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                            double fc, gain;
                            if (mFc.Success && mGain.Success &&
                                double.TryParse(mFc.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out fc) &&
                                double.TryParse(mGain.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out gain))
                            {
                                int bestIdx = 0;
                                double bestDist = double.MaxValue;
                                for (int b = 0; b < 10; b++)
                                {
                                    double d = Math.Abs(Math.Log(fc) - Math.Log(MpvPlayer.EqFreqs[b]));
                                    if (d < bestDist) { bestDist = d; bestIdx = b; }
                                }
                                bands[bestIdx] = Math.Max(-12.0, Math.Min(12.0, gain));
                            }
                        }
                    }
                    string pName = System.IO.Path.GetFileNameWithoutExtension(ofd.FileName);
                    if (!customProfiles.Contains(pName)) customProfiles.Add(pName);
                    customBands[pName] = bands;
                    for (int i = 0; i < 10; i++) MpvPlayer.EqBands[i] = bands[i];
                    MpvPlayer.EqPresetName = pName;
                    MpvPlayer.EqEnabled = true;
                    if (OnEqChanged != null) OnEqChanged();
                    Invalidate();
                }
                catch { }
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragBand >= 0 && graphRect.Width > 20 && graphRect.Height > 20)
        {
            double normY = (graphRect.Bottom - e.Y) / (double)graphRect.Height;
            normY = Math.Max(0.0, Math.Min(1.0, normY));
            double db = (normY - 0.5) * 10.0; // -5 to +5 dB interactive drag
            MpvPlayer.EqBands[dragBand] = Math.Round(db * 2.0) / 2.0;
            MpvPlayer.EqEnabled = true;
            if (string.IsNullOrEmpty(MpvPlayer.EqPresetName)) MpvPlayer.EqPresetName = "Custom";
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }

        int hi = -1;
        if (disabledRowRect.Contains(e.Location)) hi = 0;
        else if (importBtnRect.Contains(e.Location)) hi = 1;
        else if (graphRect.Contains(e.Location)) hi = 2;
        else
        {
            for (int i = 0; i < profileRects.Count; i++)
                if (profileRects[i].Contains(e.Location)) { hi = 10 + i; break; }
        }
        if (hi != hoverItem)
        {
            hoverItem = hi;
            Cursor = hi >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (e.Button != MouseButtons.Left) return;

        if (graphRect.Contains(e.Location) && graphRect.Width > 20)
        {
            int band = (int)Math.Round(((e.X - graphRect.X) / (double)graphRect.Width) * 9.0);
            dragBand = Math.Max(0, Math.Min(9, band));
            Capture = true;
            OnMouseMove(e);
            return;
        }
        if (disabledRowRect.Contains(e.Location))
        {
            MpvPlayer.EqEnabled = false;
            if (OnEqChanged != null) OnEqChanged();
            Invalidate();
            return;
        }
        if (importBtnRect.Contains(e.Location))
        {
            ImportProfileInteractive();
            return;
        }
        for (int i = 0; i < profileRects.Count && i < customProfiles.Count; i++)
        {
            if (profileRects[i].Contains(e.Location))
            {
                string pName = customProfiles[i];
                double[] b;
                if (customBands.TryGetValue(pName, out b))
                {
                    for (int k = 0; k < 10; k++) MpvPlayer.EqBands[k] = b[k];
                }
                MpvPlayer.EqPresetName = pName;
                MpvPlayer.EqEnabled = true;
                if (OnEqChanged != null) OnEqChanged();
                Invalidate();
                return;
            }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragBand >= 0)
        {
            dragBand = -1;
            Capture = false;
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.PureBlack ? Color.Black : Theme.Bg);
        if (enterAnim < 0.999f) g.TranslateTransform(0, (1f - enterAnim) * 14f);

        int padX = 16;
        int cardW = Width - padX * 2;
        int y = 8;

        // 1. Frequency Response Graph Card (00:31 in video: #12141A rounded-16px card with 2.5 / 0 / -2.5 & 100 / 1k / 10k)
        Rectangle cardR = new Rectangle(padX, y, cardW, 184);
        using (GraphicsPath cp = Gfx.Round(cardR, 14))
        using (SolidBrush cb = new SolidBrush(Color.FromArgb(18, 20, 26)))
            g.FillPath(cb, cp);

        graphRect = new Rectangle(cardR.X + 36, cardR.Y + 14, cardR.Width - 50, 140);
        Color gridCol = Color.FromArgb(38, 42, 54);
        using (Pen gp = new Pen(gridCol, 1f))
        {
            // Horizontal grid lines (2.5, 0, -2.5)
            g.DrawLine(gp, graphRect.X, graphRect.Y, graphRect.Right, graphRect.Y);
            g.DrawLine(gp, graphRect.X, graphRect.Y + graphRect.Height / 2, graphRect.Right, graphRect.Y + graphRect.Height / 2);
            g.DrawLine(gp, graphRect.X, graphRect.Bottom, graphRect.Right, graphRect.Bottom);

            // Vertical log grid lines (100, 1k, 10k)
            int x100 = graphRect.X + (int)(graphRect.Width * 0.18f);
            int x1k  = graphRect.X + (int)(graphRect.Width * 0.53f);
            int x10k = graphRect.X + (int)(graphRect.Width * 0.88f);
            g.DrawLine(gp, x100, graphRect.Y, x100, graphRect.Bottom);
            g.DrawLine(gp, x1k,  graphRect.Y, x1k,  graphRect.Bottom);
            g.DrawLine(gp, x10k, graphRect.Y, x10k, graphRect.Bottom);

            Txt.Draw(g, "2.5",  AxisFont, Color.FromArgb(140, 144, 160), new RectangleF(cardR.X + 6, graphRect.Y - 6, 28, 16), 0);
            Txt.Draw(g, "0",    AxisFont, Color.FromArgb(140, 144, 160), new RectangleF(cardR.X + 12, graphRect.Y + graphRect.Height / 2 - 8, 22, 16), 0);
            Txt.Draw(g, "-2.5", AxisFont, Color.FromArgb(140, 144, 160), new RectangleF(cardR.X + 4, graphRect.Bottom - 8, 30, 16), 0);

            Txt.Draw(g, "100", AxisFont, Color.FromArgb(140, 144, 160), new RectangleF(x100 - 16, graphRect.Bottom + 4, 32, 16), 1);
            Txt.Draw(g, "1k",  AxisFont, Color.FromArgb(140, 144, 160), new RectangleF(x1k - 16,  graphRect.Bottom + 4, 32, 16), 1);
            Txt.Draw(g, "10k", AxisFont, Color.FromArgb(140, 144, 160), new RectangleF(x10k - 16, graphRect.Bottom + 4, 32, 16), 1);
        }

        // Frequency response curve + shaded area under curve
        PointF[] pts = new PointF[10];
        for (int b = 0; b < 10; b++)
        {
            float px = graphRect.X + (graphRect.Width * b) / 9f;
            double gain = MpvPlayer.EqEnabled ? MpvPlayer.EqBands[b] : 0.0;
            float norm = (float)Math.Max(-1.0, Math.Min(1.0, gain / 5.0));
            float py = graphRect.Y + graphRect.Height / 2f - norm * (graphRect.Height / 2f - 4f);
            pts[b] = new PointF(px, py);
        }

        using (GraphicsPath fillPath = new GraphicsPath())
        {
            fillPath.AddLine(graphRect.X, graphRect.Bottom, pts[0].X, pts[0].Y);
            fillPath.AddCurve(pts, 0.35f);
            fillPath.AddLine(pts[9].X, pts[9].Y, graphRect.Right, graphRect.Bottom);
            fillPath.CloseFigure();
            using (SolidBrush areaB = new SolidBrush(Color.FromArgb(46, 150, 198, 250)))
                g.FillPath(areaB, fillPath);
        }
        using (Pen curvePen = new Pen(Color.FromArgb(162, 204, 250), 2.2f))
        {
            g.DrawCurve(curvePen, pts, 0.35f);
        }

        y += cardR.Height + 14;

        // 2. (•) Disabled Radio Row (00:31 in video)
        disabledRowRect = new Rectangle(padX, y, cardW, 42);
        Color accentBlue = Color.FromArgb(162, 204, 250);
        bool isDisabled = !MpvPlayer.EqEnabled;
        Rectangle radioOuter = new Rectangle(padX + 6, y + 11, 20, 20);
        using (Pen rp = new Pen(isDisabled ? accentBlue : Color.FromArgb(130, 134, 150), 2f))
            g.DrawEllipse(rp, radioOuter);
        if (isDisabled)
        {
            using (SolidBrush rb = new SolidBrush(accentBlue))
                g.FillEllipse(rb, new Rectangle(radioOuter.X + 5, radioOuter.Y + 5, 10, 10));
        }
        Txt.Draw(g, "Disabled", RadioFont, Color.White, new RectangleF(padX + 40, y + 10, cardW - 50, 24), 0);
        y += 48;

        // 3. Custom profiles list or Empty State ("No equalizer profiles" + [ Import profile ] pill button, 00:31 in video)
        profileRects.Clear();
        if (customProfiles.Count > 0)
        {
            for (int i = 0; i < customProfiles.Count; i++)
            {
                Rectangle pr = new Rectangle(padX, y, cardW, 40);
                profileRects.Add(pr);
                bool sel = MpvPlayer.EqEnabled && string.Equals(MpvPlayer.EqPresetName, customProfiles[i], StringComparison.OrdinalIgnoreCase);
                Rectangle ro = new Rectangle(padX + 6, y + 10, 20, 20);
                using (Pen rp = new Pen(sel ? accentBlue : Color.FromArgb(130, 134, 150), 2f))
                    g.DrawEllipse(rp, ro);
                if (sel)
                {
                    using (SolidBrush rb = new SolidBrush(accentBlue))
                        g.FillEllipse(rb, new Rectangle(ro.X + 5, ro.Y + 5, 10, 10));
                }
                Txt.Draw(g, customProfiles[i], RadioFont, Color.White, new RectangleF(padX + 40, y + 9, cardW - 50, 24), 0);
                y += 42;
            }
            importBtnRect = new Rectangle((Width - 128) / 2, y + 12, 128, 38);
            using (GraphicsPath ip = Gfx.Round(importBtnRect, 19))
            using (SolidBrush ib = new SolidBrush(hoverItem == 1 ? Color.FromArgb(182, 216, 255) : accentBlue))
                g.FillPath(ib, ip);
            Txt.Draw(g, "Import profile", PillFont, Color.FromArgb(18, 22, 30), importBtnRect, 1);
        }
        else
        {
            int centerY = y + Math.Max(40, (Height - y - 130) / 2);
            // 3 vertical equalizer bars icon in center (00:31 in video)
            int cx = Width / 2;
            using (SolidBrush barB = new SolidBrush(Color.FromArgb(156, 160, 176)))
            {
                g.FillRectangle(barB, cx - 14, centerY + 14, 6, 18);
                g.FillRectangle(barB, cx - 3,  centerY,      6, 32);
                g.FillRectangle(barB, cx + 8,  centerY + 8,  6, 24);
            }
            Txt.Draw(g, "No equalizer profiles", EmptyFont, Color.White, new RectangleF(20, centerY + 44, Width - 40, 24), 1);

            importBtnRect = new Rectangle(cx - 64, centerY + 76, 128, 38);
            using (GraphicsPath ip = Gfx.Round(importBtnRect, 19))
            using (SolidBrush ib = new SolidBrush(hoverItem == 1 ? Color.FromArgb(182, 216, 255) : accentBlue))
                g.FillPath(ib, ip);
            Txt.Draw(g, "Import profile", PillFont, Color.FromArgb(18, 22, 30), importBtnRect, 1);
        }

        if (enterAnim < 0.999f)
        {
            g.ResetTransform();
            int fadeA = Math.Max(0, Math.Min(255, (int)((1f - enterAnim) * 150)));
            if (fadeA > 0)
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(fadeA, Theme.PureBlack ? Color.Black : Theme.Bg)))
                    g.FillRectangle(fb, ClientRectangle);
        }
    }
}

// ===============================================================
//  Metrolist Account & Quick Menu Dialog Overlay
//  Mirrors Metrolist Account Dialog: Header (Metrolist + X),
//  Profile / Login + Token Import, Quick Toggles, Integrations & Settings
// ===============================================================
class AccountDialogOverlay : Control
{
    public Func<bool> GetMoreContent;
    public Action<bool> OnMoreContentChanged;
    public Action<bool> OnAutoDetectChanged;
    public Action OnLoginClicked;
    public Action OnImportCookiesClicked;
    public Action OnSignOutClicked;
    public Action<string> OnSwitchProfileClicked;
    public Action<string> OnRemoveProfileClicked;
    public Action OnIntegrationsClicked;
    public Action OnSettingsClicked;
    public Action OnClosed;

    static readonly Font TitleFont = new Font("Segoe UI Semibold", 13f);
    static readonly Font RowFont = new Font("Segoe UI Semibold", 9.8f);
    static readonly Font SubFont = new Font("Segoe UI", 8.5f);
    static readonly Font PillFont = new Font("Segoe UI Semibold", 8.5f);

    Bitmap bgSnap;
    Rectangle cardRect, closeRect;
    Rectangle loginRowRect, secondRowRect, signOutBtnRect;
    Rectangle autoDetectRowRect, moreContentRowRect;
    Rectangle integrationsRowRect, settingsRowRect;
    List<BrowserSessionService.SavedAccountProfile> _profiles = new List<BrowserSessionService.SavedAccountProfile>();
    List<Rectangle> _profileRects = new List<Rectangle>();
    List<Rectangle> _profileRemoveRects = new List<Rectangle>();
    int hoverId = -1; // 0=close,1=login,2=second,3=signout,4=autodetect,5=morecontent,6=integrations,7=settings,100+i=profile,200+i=removeProfile

    public AccountDialogOverlay()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Visible = false;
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
        RefreshProfiles();
        DisposeSnap();
        if (host != null && host.ClientSize.Width > 0 && host.ClientSize.Height > 0)
        {
            SetBounds(0, 0, host.ClientSize.Width, host.ClientSize.Height);
            try
            {
                // Composite only client child controls (avoid Form.DrawToBitmap non-client titlebar capture)
                Bitmap bmp = new Bitmap(host.ClientSize.Width, host.ClientSize.Height);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Theme.PureBlack ? Color.Black : Theme.Bg);
                    for (int i = host.Controls.Count - 1; i >= 0; i--)
                    {
                        Control c = host.Controls[i];
                        if (c == this || !c.Visible || c.Width <= 0 || c.Height <= 0) continue;
                        try
                        {
                            using (Bitmap cb = new Bitmap(c.Width, c.Height))
                            {
                                c.DrawToBitmap(cb, new Rectangle(0, 0, c.Width, c.Height));
                                g.DrawImageUnscaled(cb, c.Left, c.Top);
                            }
                        }
                        catch { }
                    }
                }
                bgSnap = bmp;
            }
            catch { DisposeSnap(); }
        }
        hoverId = -1;
        Visible = true;
        BringToFront();
        Focus();
        Invalidate();
    }

    public void CloseOverlay()
    {
        if (!Visible) return;
        Visible = false;
        hoverId = -1;
        DisposeSnap();
        if (OnClosed != null) OnClosed();
    }

    void DisposeSnap()
    {
        if (bgSnap != null) { bgSnap.Dispose(); bgSnap = null; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeSnap();
        base.Dispose(disposing);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitTest(e.Location);
        if (hit != hoverId)
        {
            hoverId = hit;
            Cursor = (hit >= 0 || !cardRect.Contains(e.Location)) ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverId != -1) { hoverId = -1; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Point pt = e.Location;
        if (!cardRect.Contains(pt) || closeRect.Contains(pt))
        {
            CloseOverlay();
            return;
        }
        int hit = HitTest(pt);
        if (hit == 1)
        {
            CloseOverlay();
            if (OnLoginClicked != null) OnLoginClicked();
        }
        else if (hit == 2)
        {
            if (!BrowserSessionService.IsAuthenticated)
            {
                CloseOverlay();
                if (OnImportCookiesClicked != null) OnImportCookiesClicked();
            }
        }
        else if (hit == 3)
        {
            if (OnSignOutClicked != null) OnSignOutClicked();
            RefreshProfiles();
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
        else if (hit >= 100 && hit < 100 + _profiles.Count)
        {
            int idx = hit - 100;
            string pid = _profiles[idx].Id;
            CloseOverlay();
            if (OnSwitchProfileClicked != null) OnSwitchProfileClicked(pid);
        }
        else if (hit == 4)
        {
            bool nv = !BrowserSessionService.AutoDetectEnabled;
            if (OnAutoDetectChanged != null) OnAutoDetectChanged(nv);
            Invalidate();
        }
        else if (hit == 5)
        {
            bool cur = GetMoreContent != null && GetMoreContent();
            if (OnMoreContentChanged != null) OnMoreContentChanged(!cur);
            Invalidate();
        }
        else if (hit == 6)
        {
            CloseOverlay();
            if (OnIntegrationsClicked != null) OnIntegrationsClicked();
        }
        else if (hit == 7)
        {
            CloseOverlay();
            if (OnSettingsClicked != null) OnSettingsClicked();
        }
    }

    int HitTest(Point pt)
    {
        if (closeRect.Contains(pt)) return 0;
        if (signOutBtnRect != Rectangle.Empty && signOutBtnRect.Contains(pt)) return 3;
        for (int i = 0; i < _profileRemoveRects.Count; i++)
            if (_profileRemoveRects[i].Contains(pt)) return 200 + i;
        for (int i = 0; i < _profileRects.Count; i++)
            if (_profileRects[i].Contains(pt)) return 100 + i;
        if (loginRowRect.Contains(pt)) return 1;
        if (secondRowRect != Rectangle.Empty && secondRowRect.Contains(pt)) return 2;
        if (autoDetectRowRect.Contains(pt)) return 4;
        if (moreContentRowRect.Contains(pt)) return 5;
        if (integrationsRowRect.Contains(pt)) return 6;
        if (settingsRowRect.Contains(pt)) return 7;
        return -1;
    }

    void ComputeLayout()
    {
        bool signedIn = BrowserSessionService.IsAuthenticated;
        int profRows = _profiles != null ? _profiles.Count : 0;
        int cardW = Math.Max(260, Math.Min(360, Width - 28));
        int hdrH = 46;
        int rowH = 50;
        int profH = 66;
        int savedRowH = 46;
        int segGap = 3;
        int savedBlockH = profRows > 0 ? (profRows * (savedRowH + segGap)) : 0;
        int sec1H = (signedIn ? (profH + segGap + rowH) : (rowH + segGap + rowH)) + savedBlockH;
        int sec2H = rowH + segGap + rowH;
        int sec3H = rowH + segGap + rowH;
        int pad = 16;
        int gap = 10;
        int cardH = pad + hdrH + sec1H + gap + sec2H + gap + sec3H + pad;
        int cx = (Width - cardW) / 2;
        int cy = Math.Max(12, (Height - cardH) / 2);
        cardRect = new Rectangle(cx, cy, cardW, cardH);
        closeRect = new Rectangle(cx + cardW - pad - 32, cy + pad + 4, 32, 32);

        int innerX = cx + pad;
        int innerW = cardW - pad * 2;
        int y = cy + pad + hdrH;

        _profileRects.Clear();
        _profileRemoveRects.Clear();

        if (signedIn)
        {
            secondRowRect = Rectangle.Empty;
            signOutBtnRect = new Rectangle(innerX + innerW - 78, y + 18, 68, 30);
            y += profH + segGap;
            for (int i = 0; i < profRows; i++)
            {
                Rectangle pr = new Rectangle(innerX, y, innerW, savedRowH);
                _profileRects.Add(pr);
                _profileRemoveRects.Add(new Rectangle(pr.Right - 34, pr.Y + 9, 26, 28));
                y += savedRowH + segGap;
            }
            loginRowRect = new Rectangle(innerX, y, innerW, rowH);
            y += rowH + gap;
        }
        else
        {
            signOutBtnRect = Rectangle.Empty;
            loginRowRect = new Rectangle(innerX, y, innerW, rowH);
            secondRowRect = new Rectangle(innerX, y + rowH + segGap, innerW, rowH);
            y += rowH * 2 + segGap;
            for (int i = 0; i < profRows; i++)
            {
                y += segGap;
                Rectangle pr = new Rectangle(innerX, y, innerW, savedRowH);
                _profileRects.Add(pr);
                _profileRemoveRects.Add(new Rectangle(pr.Right - 34, pr.Y + 9, 26, 28));
                y += savedRowH;
            }
            y += gap;
        }

        autoDetectRowRect = new Rectangle(innerX, y, innerW, rowH);
        moreContentRowRect = new Rectangle(innerX, y + rowH + segGap, innerW, rowH);
        y += rowH * 2 + segGap + gap;

        integrationsRowRect = new Rectangle(innerX, y, innerW, rowH);
        settingsRowRect = new Rectangle(innerX, y + rowH + segGap, innerW, rowH);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (bgSnap != null)
            g.DrawImage(bgSnap, 0, 0, Width, Height);
        else
            g.Clear(Theme.PureBlack ? Color.Black : Theme.Bg);

        using (SolidBrush scrim = new SolidBrush(Color.FromArgb(bgSnap != null ? 172 : 120, 0, 0, 0)))
            g.FillRectangle(scrim, ClientRectangle);

        ComputeLayout();
        bool signedIn = BrowserSessionService.IsAuthenticated;

        Color cardBg = Theme.PureBlack ? Color.FromArgb(8, 9, 12) : Theme.Bg;

        using (GraphicsPath cp = Gfx.Round(cardRect, 24))
        using (SolidBrush cb = new SolidBrush(cardBg))
        using (Pen bp = new Pen(Color.FromArgb(32, 255, 255, 255), 1f))
        {
            g.FillPath(cb, cp);
            g.DrawPath(bp, cp);
        }

        // Header: "Metrolist" + [X]
        Txt.Draw(g, "Metrolist", TitleFont, Theme.Text, new RectangleF(cardRect.X + 20, cardRect.Y + 20, cardRect.Width - 70, 28), 0);
        if (hoverId == 0)
        {
            using (SolidBrush hb = new SolidBrush(Theme.SurfaceHigh))
                g.FillEllipse(hb, closeRect);
        }
        RadixIcons.Draw(g, "close", new RectangleF(closeRect.X + 7, closeRect.Y + 7, 18, 18), Theme.Text);

        // Section 1: Account / Login segmented cards
        if (signedIn)
        {
            Rectangle profCard = new Rectangle(cardRect.X + 16, cardRect.Y + 62, cardRect.Width - 32, 66);
            using (GraphicsPath pp = RoundCorners(profCard, 16, 16, 6, 6))
            using (SolidBrush pb = new SolidBrush(Theme.Surface))
                g.FillPath(pb, pp);

            Rectangle avRect = new Rectangle(profCard.X + 12, profCard.Y + 11, 44, 44);
            string photoUrl = BrowserSessionService.AccountPhotoUrl;
            Bitmap av = !string.IsNullOrEmpty(photoUrl) ? ArtLoader.GetThumb("url:" + photoUrl) : null;
            if (av != null)
                Gfx.DrawRoundImage(g, av, avRect, Theme.RPill);
            else
            {
                using (SolidBrush ab = new SolidBrush(Theme.SurfaceTop))
                    g.FillEllipse(ab, avRect);
                RadixIcons.Draw(g, "account", new RectangleF(avRect.X + 10, avRect.Y + 10, 24, 24), Theme.Accent);
            }

            string nm = !string.IsNullOrEmpty(BrowserSessionService.AccountName) ? BrowserSessionService.AccountName : "YouTube Account";
            string sub = !string.IsNullOrEmpty(BrowserSessionService.AccountHandle) ? BrowserSessionService.AccountHandle : BrowserSessionService.AccountEmail;
            if (!string.IsNullOrEmpty(BrowserSessionService.SourceBrowser))
                sub = string.IsNullOrEmpty(sub) ? ("Via " + BrowserSessionService.SourceBrowser) : (sub + " · " + BrowserSessionService.SourceBrowser);
            if (string.IsNullOrEmpty(sub)) sub = "Connected";

            int txtW = Math.Max(60, signOutBtnRect.X - avRect.Right - 16);
            Txt.Draw(g, nm, RowFont, Theme.Text, new RectangleF(avRect.Right + 12, profCard.Y + 13, txtW, 20), 0);
            Txt.Draw(g, sub, SubFont, Theme.Muted, new RectangleF(avRect.Right + 12, profCard.Y + 34, txtW, 18), 0);

            Color soBg = hoverId == 3 ? Color.FromArgb(46, 255, 92, 92) : Color.FromArgb(26, 255, 92, 92);
            using (GraphicsPath sp = Gfx.Round(signOutBtnRect, 15))
            using (SolidBrush sb = new SolidBrush(soBg))
                g.FillPath(sb, sp);
            Txt.Draw(g, "Sign out", PillFont, Color.FromArgb(255, 138, 138), signOutBtnRect, 1);

            DrawActionRow(g, loginRowRect, 6, 16, hoverId == 1, "person",
                BrowserSessionService.SignInInProgress ? "Waiting for sign-in..." : "Switch account", false);
            for (int i = 0; i < _profileRects.Count && i < _profiles.Count; i++)
                DrawSavedProfileRow(g, _profileRects[i], _profileRemoveRects[i], 6, 6,
                    hoverId == (100 + i), hoverId == (200 + i), _profiles[i]);
        }
        else
        {
            bool hasSaved = _profiles != null && _profiles.Count > 0;
            DrawActionRow(g, loginRowRect, 16, 6, hoverId == 1, "person",
                BrowserSessionService.SignInInProgress ? "Waiting for browser sign-in..." : "Login", false);
            DrawActionRow(g, secondRowRect, 6, hasSaved ? 6 : 16, hoverId == 2, "key", "Import cookies.txt", false);
            for (int i = 0; i < _profileRects.Count && i < _profiles.Count; i++)
            {
                int botR = (i == _profileRects.Count - 1) ? 16 : 6;
                DrawSavedProfileRow(g, _profileRects[i], _profileRemoveRects[i], 6, botR,
                    hoverId == (100 + i), hoverId == (200 + i), _profiles[i]);
            }
        }

        // Section 2: Toggles segmented cards
        DrawToggleRow(g, autoDetectRowRect, 16, 6, hoverId == 4, "cached",
            "Auto-detect browser", BrowserSessionService.AutoDetectEnabled);
        bool moreOn = GetMoreContent != null && GetMoreContent();
        DrawToggleRow(g, moreContentRowRect, 6, 16, hoverId == 5, "discover_tune",
            "Personalized feed", moreOn);

        // Section 3: Integrations & Settings segmented cards
        DrawActionRow(g, integrationsRowRect, 16, 6, hoverId == 6, "tune", "Integrations", true);
        DrawActionRow(g, settingsRowRect, 6, 16, hoverId == 7, "settings", "Settings", true);
    }

    static GraphicsPath RoundCorners(Rectangle r, int tl, int tr, int br, int bl)
    {
        GraphicsPath p = new GraphicsPath();
        int maxR = Math.Min(r.Width, r.Height) / 2;
        tl = Math.Max(1, Math.Min(maxR, tl));
        tr = Math.Max(1, Math.Min(maxR, tr));
        br = Math.Max(1, Math.Min(maxR, br));
        bl = Math.Max(1, Math.Min(maxR, bl));
        p.AddArc(r.X, r.Y, tl * 2, tl * 2, 180, 90);
        p.AddArc(r.Right - tr * 2, r.Y, tr * 2, tr * 2, 270, 90);
        p.AddArc(r.Right - br * 2, r.Bottom - br * 2, br * 2, br * 2, 0, 90);
        p.AddArc(r.X, r.Bottom - bl * 2, bl * 2, bl * 2, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void DrawSegmentedCard(Graphics g, Rectangle r, int topRad, int botRad, bool hover)
    {
        using (GraphicsPath gp = RoundCorners(r, topRad, topRad, botRad, botRad))
        using (SolidBrush sb = new SolidBrush(hover ? Theme.SurfaceHigh : Theme.Surface))
            g.FillPath(sb, gp);
    }

    static void DrawIconChip(Graphics g, Rectangle row, bool hover, string icon)
    {
        Rectangle ic = new Rectangle(row.X + 12, row.Y + (row.Height - 36) / 2, 36, 36);
        using (GraphicsPath ip = Gfx.Round(ic, 10))
        using (SolidBrush ib = new SolidBrush(hover ? Theme.Container : Theme.SurfaceTop))
            g.FillPath(ib, ip);
        RadixIcons.Draw(g, icon, new RectangleF(ic.X + 9, ic.Y + 9, 18, 18), hover ? Theme.Accent : Theme.Text);
    }

    static void DrawSavedProfileRow(Graphics g, Rectangle r, Rectangle remRect, int topRad, int botRad,
        bool hoverRow, bool hoverRem, BrowserSessionService.SavedAccountProfile prof)
    {
        DrawSegmentedCard(g, r, topRad, botRad, hoverRow && !hoverRem);
        Rectangle avRect = new Rectangle(r.X + 12, r.Y + (r.Height - 32) / 2, 32, 32);
        Bitmap av = !string.IsNullOrEmpty(prof.PhotoUrl) ? ArtLoader.GetThumb("url:" + prof.PhotoUrl) : null;
        if (av != null)
            Gfx.DrawRoundImage(g, av, avRect, Theme.RPill);
        else
        {
            using (SolidBrush ab = new SolidBrush(hoverRow ? Theme.Container : Theme.SurfaceTop))
                g.FillEllipse(ab, avRect);
            RadixIcons.Draw(g, "person", new RectangleF(avRect.X + 7, avRect.Y + 7, 18, 18), hoverRow ? Theme.Accent : Theme.Text);
        }

        string title = !string.IsNullOrEmpty(prof.Name) ? prof.Name : "YouTube Account";
        string sub = !string.IsNullOrEmpty(prof.Handle) ? prof.Handle : (!string.IsNullOrEmpty(prof.Email) ? prof.Email : "Saved profile");
        int txtW = Math.Max(40, remRect.X - avRect.Right - 14);
        Txt.Draw(g, title, RowFont, Theme.Text, new RectangleF(avRect.Right + 10, r.Y + 6, txtW, 18), 0);
        Txt.Draw(g, sub, SubFont, Theme.Muted, new RectangleF(avRect.Right + 10, r.Y + 24, txtW, 16), 0);

        if (hoverRem)
        {
            using (SolidBrush rb = new SolidBrush(Color.FromArgb(42, 255, 92, 92)))
                g.FillEllipse(rb, remRect);
        }
        RadixIcons.Draw(g, "close", new RectangleF(remRect.X + 6, remRect.Y + 7, 14, 14),
            hoverRem ? Color.FromArgb(255, 138, 138) : Theme.Muted);
    }

    static void DrawActionRow(Graphics g, Rectangle r, int topRad, int botRad, bool hover, string icon, string label, bool chevron)
    {
        DrawSegmentedCard(g, r, topRad, botRad, hover);
        DrawIconChip(g, r, hover, icon);
        int textRight = chevron ? 34 : 14;
        Txt.Draw(g, label, RowFont, Theme.Text, new RectangleF(r.X + 58, r.Y, r.Width - 58 - textRight, r.Height), 0);
        if (chevron)
            RadixIcons.Draw(g, "navigate_next", new RectangleF(r.Right - 30, r.Y + (r.Height - 16) / 2f, 16, 16), hover ? Theme.Text : Theme.Muted);
    }

    static void DrawToggleRow(Graphics g, Rectangle r, int topRad, int botRad, bool hover, string icon, string label, bool on)
    {
        DrawSegmentedCard(g, r, topRad, botRad, hover);
        DrawIconChip(g, r, hover, icon);
        Txt.Draw(g, label, RowFont, Theme.Text, new RectangleF(r.X + 58, r.Y, r.Width - 122, r.Height), 0);

        Rectangle sw = new Rectangle(r.Right - 58, r.Y + (r.Height - 26) / 2, 46, 26);
        Color trackBg = on ? Theme.Accent : Theme.SurfaceTop;
        using (GraphicsPath tp = Gfx.Round(sw, 13))
        using (SolidBrush tb = new SolidBrush(trackBg))
            g.FillPath(tb, tp);
        if (!on)
        {
            using (GraphicsPath tp = Gfx.Round(sw, 13))
            using (Pen borderPen = new Pen(Color.FromArgb(140, Theme.Muted), 1.3f))
                g.DrawPath(borderPen, tp);
        }
        int knobD = on ? 20 : 15;
        int kx = on ? (sw.Right - 3 - knobD) : (sw.X + 5);
        int ky = sw.Y + (sw.Height - knobD) / 2;
        Rectangle knob = new Rectangle(kx, ky, knobD, knobD);
        using (SolidBrush kb = new SolidBrush(on ? Theme.OnAccent : Theme.Muted))
            g.FillEllipse(kb, knob);
        if (on)
            RadixIcons.Draw(g, "check", new RectangleF(knob.X + 3.5f, knob.Y + 3.5f, knobD - 7f, knobD - 7f), Theme.Accent);
    }
}
