using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

partial class ListenTogetherView
{
    void ShiftListenTogetherHitsY(int dy)
    {
        if (dy == 0) return;
        GpuDocPresenter.ShiftRectY(ref tabHostRect, dy);
        GpuDocPresenter.ShiftRectY(ref tabJoinRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnEditUserRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnEditCodeRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnCopyCodeRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnCreateJoinRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnSettingsCardRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnServerInputRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnResetServerRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnSizeDecRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnSizeIncRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnAutoApproveRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnBringToFrontRect, dy);
        GpuDocPresenter.ShiftRectY(ref btnSongVotingRect, dy);
        for (int i = 0; i < dynamicHits.Count; i++)
            dynamicHits[i].Rect.Y += dy;
    }

    int PaintDocumentToGraphics(Graphics g, int docScrollY)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Bg);

        dynamicHits.Clear();
        tabHostRect = Rectangle.Empty;
        tabJoinRect = Rectangle.Empty;
        btnEditUserRect = Rectangle.Empty;
        btnEditCodeRect = Rectangle.Empty;
        btnCopyCodeRect = Rectangle.Empty;
        btnCreateJoinRect = Rectangle.Empty;
        btnSettingsCardRect = Rectangle.Empty;
        btnServerInputRect = Rectangle.Empty;
        btnResetServerRect = Rectangle.Empty;
        btnSizeDecRect = Rectangle.Empty;
        btnSizeIncRect = Rectangle.Empty;
        btnAutoApproveRect = Rectangle.Empty;
        btnBringToFrontRect = Rectangle.Empty;
        btnSongVotingRect = Rectangle.Empty;

        int cx = Width / 2;
        int colW = Math.Min(Dimensions.Dp(440), Math.Max(Dimensions.Dp(260), Width - Dimensions.Dp(32)));
        int lx = cx - colW / 2;
        int y = Dimensions.Dp(12) - docScrollY;

        if (settingsMode)
            PaintSettingsView(g, lx, colW, ref y);
        else
            PaintMainView(g, lx, colW, ref y);

        contentH = y + docScrollY;
        gpuDocHitOriginScrollY = docScrollY;
        return contentH;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (settingsMode && ListenTogetherService.IsActive)
        {
            settingsMode = false;
            HideInlineBoxes();
        }
        gpuDoc.InvalidateSig();
        Graphics g = e.Graphics;
        if (enterAnim < 0.999f) g.TranslateTransform(0, (1f - enterAnim) * 14f);
        PaintDocumentToGraphics(g, scrollY);

        if (enterAnim < 0.999f)
        {
            g.ResetTransform();
            int fadeA = Math.Max(0, Math.Min(255, (int)((1f - enterAnim) * 150)));
            if (fadeA > 0)
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(fadeA, Theme.Bg)))
                    g.FillRectangle(fb, ClientRectangle);
        }
    }

    void PaintMainView(Graphics g, int lx, int colW, ref int y)
    {
        // 1. Asymmetric HeroHeader: Bold 2-line "Listen\nTogether" left + 80dp Cookie9Sided PrimaryContainer badge right
        int badgeSz = Dimensions.Dp(80);
        int heroH = Math.Max(badgeSz, Dimensions.Dp(96));
        RectangleF badgeRf = new RectangleF(lx + colW - badgeSz, y + (heroH - badgeSz) * 0.5f, badgeSz, badgeSz);
        using (GraphicsPath poly = Gfx.BuildScallopedPolygon(badgeRf, 9, 0.075f, 0f))
        using (SolidBrush bb = new SolidBrush(Theme.PrimaryContainer))
            g.FillPath(bb, poly);
        float badgeIco = Dimensions.DpF(36f);
        Ico.Draw(g, IK.ListenTogether, new RectangleF(badgeRf.X + (badgeSz - badgeIco) * 0.5f, badgeRf.Y + (badgeSz - badgeIco) * 0.5f, badgeIco, badgeIco), Theme.OnPrimaryContainer);

        int heroTxtW = Math.Max(100, (int)badgeRf.X - lx - Dimensions.Dp(12));
        Txt.Draw(g, "Listen\nTogether", HeadlineFont, Theme.Text, new RectangleF(lx, y + Dimensions.Dp(2), heroTxtW, Dimensions.Dp(66)), 0);
        Txt.Draw(g, "Sync playback with friends in real time", SubFont, Theme.Muted, new RectangleF(lx, y + Dimensions.Dp(70), heroTxtW, Dimensions.Dp(20)), 0);
        y += heroH + Dimensions.Dp(14);

        int cardPad = Dimensions.Dp(16);
        int cardRad = Dimensions.Dp(20);
        int cardGap = Dimensions.Dp(12);
        bool inRoom = ListenTogetherService.IsConnected && !string.IsNullOrEmpty(ListenTogetherService.RoomCode);
        Color onlineCol = Color.FromArgb(0x48, 0xCF, 0xAD);

        if (inRoom)
        {
            PositionInlineBox(txtUsername, Rectangle.Empty, 0, 0, false);
            PositionInlineBox(txtRoomCode, Rectangle.Empty, 0, 0, false);
            PositionInlineBox(txtServerUrl, Rectangle.Empty, 0, 0, false);

            // Active Room Status + Copiable Room Code + End/Leave Action
            int codeBoxH = Dimensions.Dp(48);
            int cjH = Dimensions.Dp(44);
            int roomCardH = cardPad + Dimensions.Dp(24) + Dimensions.Dp(12) + codeBoxH + Dimensions.Dp(12) + cjH + cardPad;
            Rectangle roomCard = new Rectangle(lx, y, colW, roomCardH);
            using (GraphicsPath gp = Gfx.Round(roomCard, cardRad))
            using (SolidBrush sb = new SolidBrush(Theme.CardFill(false)))
                g.FillPath(sb, gp);

            int innerW = colW - cardPad * 2;
            int ry = roomCard.Y + cardPad;
            float dotSz = Dimensions.DpF(8f);
            using (SolidBrush dotB = new SolidBrush(onlineCol))
                g.FillEllipse(dotB, new RectangleF(roomCard.X + cardPad, ry + Dimensions.DpF(7f), dotSz, dotSz));

            int roleW = Dimensions.Dp(54);
            int roleH = Dimensions.Dp(22);
            Rectangle roleR = new Rectangle(roomCard.Right - cardPad - roleW, ry, roleW, roleH);
            Color roleBg = ListenTogetherService.IsHost ? Theme.PrimaryContainer : Theme.SecondaryContainer;
            Color roleFg = ListenTogetherService.IsHost ? Theme.OnPrimaryContainer : Theme.OnSecondaryContainer;
            using (GraphicsPath rbp = Gfx.Round(roleR, roleH / 2))
            using (SolidBrush rbb = new SolidBrush(roleBg))
                g.FillPath(rbb, rbp);
            Txt.Draw(g, ListenTogetherService.IsHost ? "Host" : "Guest", BadgeFont, roleFg, roleR, 1);

            string topStat = ListenTogetherService.IsHost ? "Hosting room" : "Connected to room";
            Txt.Draw(g, topStat, StatusBoldFont, onlineCol,
                new RectangleF(roomCard.X + cardPad + Dimensions.Dp(14), ry, Math.Max(60, roleR.X - (roomCard.X + cardPad + Dimensions.Dp(20))), Dimensions.Dp(22)), 0);

            ry += Dimensions.Dp(24) + Dimensions.Dp(12);
            btnCopyCodeRect = new Rectangle(roomCard.X + cardPad, ry, innerW, codeBoxH);
            using (GraphicsPath gp = Gfx.Round(btnCopyCodeRect, Dimensions.Dp(14)))
            using (SolidBrush ib = new SolidBrush(hoverBtn == 7 ? Theme.SurfaceContainerHighest : Theme.Bg))
            using (Pen ip = new Pen(hoverBtn == 7 ? Theme.Accent : Theme.OutlineVariant, 1f))
            {
                g.FillPath(ib, gp);
                g.DrawPath(ip, gp);
            }

            bool justCopied = DateTime.Now < copiedUntil || copyPillAnim > 0.5f;
            string pillText = justCopied ? "Copied" : "Copy";
            float cpIcoSz = Dimensions.DpF(14f);
            float cpGap = Dimensions.DpF(5f);
            float cpPadX = Dimensions.DpF(12f);
            float copyTxtW = Txt.Measure("Copy", BadgeFont);
            float copiedTxtW = Txt.Measure("Copied", BadgeFont);
            float activeTxtW = Txt.Measure(pillText, BadgeFont);
            float wCopy = cpPadX * 2f + cpIcoSz + cpGap + copyTxtW;
            float wCopied = cpPadX * 2f + cpIcoSz + cpGap + copiedTxtW;
            int copyPillW = (int)Math.Ceiling(wCopy + (wCopied - wCopy) * copyPillAnim);
            int copyPillH = Dimensions.Dp(30);
            Rectangle copyPillR = new Rectangle(btnCopyCodeRect.Right - copyPillW - Dimensions.Dp(9), btnCopyCodeRect.Y + (codeBoxH - copyPillH) / 2, copyPillW, copyPillH);
            Color cpBg = Util.Lerp(Theme.PrimaryContainer, Theme.Accent, copyPillAnim);
            Color cpFg = Util.Lerp(Theme.OnPrimaryContainer, Theme.OnAccent, copyPillAnim);
            if (hoverBtn == 7) cpBg = Theme.Hover(cpBg, cpFg, 0.10f);
            using (GraphicsPath cpp = Gfx.Round(copyPillR, copyPillH / 2))
            using (SolidBrush cpb = new SolidBrush(cpBg))
                g.FillPath(cpb, cpp);
            float groupW = cpIcoSz + cpGap + activeTxtW;
            float startX = copyPillR.X + (copyPillR.Width - groupW) * 0.5f;
            Ico.Draw(g, justCopied ? IK.Check : IK.Copy,
                new RectangleF(startX, copyPillR.Y + (copyPillH - cpIcoSz) * 0.5f, cpIcoSz, cpIcoSz), cpFg);
            Txt.Draw(g, pillText, BadgeFont, cpFg,
                new RectangleF(startX + cpIcoSz + cpGap, copyPillR.Y, activeTxtW + Dimensions.DpF(2f), copyPillH), 0);

            Txt.Draw(g, "ROOM CODE", BadgeFont, Theme.Muted,
                new RectangleF(btnCopyCodeRect.X + Dimensions.Dp(14), btnCopyCodeRect.Y + Dimensions.Dp(5), Math.Max(60, copyPillR.X - btnCopyCodeRect.X - Dimensions.Dp(18)), Dimensions.Dp(14)), 0);
            Txt.Draw(g, ListenTogetherService.RoomCode, RoomCodeFont, Theme.Text,
                new RectangleF(btnCopyCodeRect.X + Dimensions.Dp(14), btnCopyCodeRect.Y + Dimensions.Dp(18), Math.Max(60, copyPillR.X - btnCopyCodeRect.X - Dimensions.Dp(18)), Dimensions.Dp(26)), 0);

            ry += codeBoxH + Dimensions.Dp(12);
            btnCreateJoinRect = new Rectangle(roomCard.X + cardPad, ry, innerW, cjH);
            Color cjBg = hoverBtn == 4 ? Theme.Hover(Theme.ErrorContainer, Theme.OnErrorContainer, 0.12f) : Theme.ErrorContainer;
            using (GraphicsPath gp = Gfx.Round(btnCreateJoinRect, cjH / 2))
            using (SolidBrush cb = new SolidBrush(cjBg))
                g.FillPath(cb, gp);
            Txt.Draw(g, ListenTogetherService.IsHost ? "End session" : "Leave room", PillBtnFont, Theme.OnErrorContainer, btnCreateJoinRect, 1);

            y += roomCard.Height + cardGap;

            // Pending Join Requests Card (Host only)
            if (ListenTogetherService.IsHost)
            {
                List<ListenTogetherJoinRequest> pending = ListenTogetherService.GetPendingJoinRequestsSnapshot();
                if (pending.Count > 0)
                {
                    int rRowH = Dimensions.Dp(52);
                    int rGap = Dimensions.Dp(6);
                    int reqCardH = cardPad + Dimensions.Dp(22) + Dimensions.Dp(10) + pending.Count * rRowH + Math.Max(0, pending.Count - 1) * rGap + cardPad;
                    Rectangle reqCard = new Rectangle(lx, y, colW, reqCardH);
                    using (GraphicsPath gp = Gfx.Round(reqCard, cardRad))
                    using (SolidBrush sb = new SolidBrush(Theme.CardFill(false)))
                        g.FillPath(sb, gp);

                    int qy = reqCard.Y + cardPad;
                    Txt.Draw(g, "Join requests (" + pending.Count + ")", StatusBoldFont, Theme.Accent,
                        new RectangleF(reqCard.X + cardPad, qy, innerW, Dimensions.Dp(22)), 0);
                    qy += Dimensions.Dp(22) + Dimensions.Dp(10);

                    int avSz = Dimensions.Dp(30);
                    int pillH = Dimensions.Dp(26);
                    int btnAccW = Dimensions.Dp(54);
                    int btnDecW = Dimensions.Dp(56);
                    int btnBlkW = Dimensions.Dp(48);
                    int pGap = Dimensions.Dp(5);

                    for (int i = 0; i < pending.Count; i++)
                    {
                        ListenTogetherJoinRequest req = pending[i];
                        Rectangle rowR = new Rectangle(reqCard.X + cardPad, qy, innerW, rRowH);
                        using (GraphicsPath rp = Gfx.Round(rowR, Dimensions.Dp(12)))
                        using (SolidBrush rb = new SolidBrush(Theme.Bg))
                            g.FillPath(rb, rp);

                        RectangleF avRf = new RectangleF(rowR.X + Dimensions.Dp(10), rowR.Y + (rRowH - avSz) * 0.5f, avSz, avSz);
                        using (SolidBrush ab = new SolidBrush(Theme.PrimaryContainer))
                            g.FillEllipse(ab, avRf);
                        string rName = string.IsNullOrWhiteSpace(req.Username) ? "Listener" : req.Username.Trim();
                        Txt.Draw(g, rName.Substring(0, 1).ToUpperInvariant(), BadgeFont, Theme.OnPrimaryContainer, avRf, 1);

                        int btnY = rowR.Y + (rRowH - pillH) / 2;
                        Rectangle rBlk = new Rectangle(rowR.Right - Dimensions.Dp(8) - btnBlkW, btnY, btnBlkW, pillH);
                        Rectangle rDec = new Rectangle(rBlk.X - pGap - btnDecW, btnY, btnDecW, pillH);
                        Rectangle rAcc = new Rectangle(rDec.X - pGap - btnAccW, btnY, btnAccW, pillH);

                        int accIdx = dynamicHits.Count;
                        dynamicHits.Add(new InlineBtnHit { Rect = rAcc, Kind = "accept_req", UserId = req.UserId, Username = rName });
                        DrawSmallPill(g, rAcc, "Accept",
                            hoverDynamicIdx == accIdx ? Theme.Hover(Theme.Accent, Theme.OnAccent, 0.14f) : Theme.Accent,
                            Theme.OnAccent, false);

                        int decIdx = dynamicHits.Count;
                        dynamicHits.Add(new InlineBtnHit { Rect = rDec, Kind = "decline_req", UserId = req.UserId, Username = rName });
                        DrawSmallPill(g, rDec, "Decline",
                            Theme.CardFill(hoverDynamicIdx == decIdx),
                            Theme.Text, true);

                        int blkIdx = dynamicHits.Count;
                        dynamicHits.Add(new InlineBtnHit { Rect = rBlk, Kind = "block_req", UserId = req.UserId, Username = rName });
                        DrawSmallPill(g, rBlk, "Block",
                            hoverDynamicIdx == blkIdx ? Theme.Hover(Theme.ErrorContainer, Theme.OnErrorContainer, 0.12f) : Theme.ErrorContainer,
                            Theme.OnErrorContainer, false);

                        int nameX = (int)avRf.Right + Dimensions.Dp(10);
                        int nameW = Math.Max(36, rAcc.X - nameX - Dimensions.Dp(6));
                        Txt.Draw(g, rName, SettingsTitleFont, Theme.Text,
                            new RectangleF(nameX, rowR.Y + Dimensions.Dp(8), nameW, Dimensions.Dp(18)), 0);
                        Txt.Draw(g, "Wants to join", SettingsSubFont, Theme.Muted,
                            new RectangleF(nameX, rowR.Y + Dimensions.Dp(26), nameW, Dimensions.Dp(16)), 0);

                        qy += rRowH + rGap;
                    }
                    y += reqCard.Height + cardGap;
                }
            }

            // Connected Users Card
            List<ListenTogetherUser> users = ListenTogetherService.GetUsersSnapshot();
            if (users.Count == 0)
            {
                users.Add(new ListenTogetherUser
                {
                    UserId = ListenTogetherService.UserId,
                    Username = string.IsNullOrEmpty(ListenTogetherService.Username) ? "You" : ListenTogetherService.Username,
                    IsHost = ListenTogetherService.IsHost,
                    IsConnected = true
                });
            }

            int uRowH = Dimensions.Dp(48);
            int uGap = Dimensions.Dp(6);
            int emptyHintH = users.Count <= 1 ? Dimensions.Dp(24) : 0;
            int guestLockHintH = !ListenTogetherService.IsHost ? Dimensions.Dp(22) : 0;
            int usersCardH = cardPad + Dimensions.Dp(22) + Dimensions.Dp(10) + users.Count * uRowH + Math.Max(0, users.Count - 1) * uGap + emptyHintH + guestLockHintH + cardPad;
            Rectangle usersCard = new Rectangle(lx, y, colW, usersCardH);
            using (GraphicsPath gp = Gfx.Round(usersCard, cardRad))
            using (SolidBrush sb = new SolidBrush(Theme.CardFill(false)))
                g.FillPath(sb, gp);

            int uy = usersCard.Y + cardPad;
            Txt.Draw(g, "Connected users (" + users.Count + " / " + ListenTogetherService.EffectiveMaxRoomSize + ")", StatusBoldFont, Theme.Text,
                new RectangleF(usersCard.X + cardPad, uy, innerW, Dimensions.Dp(22)), 0);
            uy += Dimensions.Dp(22) + Dimensions.Dp(10);

            int uAvSz = Dimensions.Dp(30);
            int modH = Dimensions.Dp(26);
            int kickW = Dimensions.Dp(46);
            int blockW = Dimensions.Dp(48);
            int modGap = Dimensions.Dp(5);

            for (int i = 0; i < users.Count; i++)
            {
                ListenTogetherUser u = users[i];
                Rectangle rowR = new Rectangle(usersCard.X + cardPad, uy, innerW, uRowH);
                using (GraphicsPath rp = Gfx.Round(rowR, Dimensions.Dp(12)))
                using (SolidBrush rb = new SolidBrush(Theme.Bg))
                    g.FillPath(rb, rp);

                RectangleF avRf = new RectangleF(rowR.X + Dimensions.Dp(10), rowR.Y + (uRowH - uAvSz) * 0.5f, uAvSz, uAvSz);
                Color avBg = u.IsHost ? Theme.Accent : Theme.SecondaryContainer;
                Color avFg = u.IsHost ? Theme.OnAccent : Theme.OnSecondaryContainer;
                using (SolidBrush ab = new SolidBrush(avBg))
                    g.FillEllipse(ab, avRf);
                string uName = string.IsNullOrWhiteSpace(u.Username) ? "User" : u.Username.Trim();
                string initial = uName.Substring(0, 1).ToUpperInvariant();
                Txt.Draw(g, initial, BadgeFont, avFg, avRf, 1);

                bool isSelf = !string.IsNullOrEmpty(ListenTogetherService.UserId) && u.UserId == ListenTogetherService.UserId;
                int rightUsedX = rowR.Right - Dimensions.Dp(10);
                if (u.IsHost)
                {
                    int badgeW = Dimensions.Dp(48);
                    Rectangle uBadgeR = new Rectangle(rowR.Right - badgeW - Dimensions.Dp(10), rowR.Y + (uRowH - Dimensions.Dp(20)) / 2, badgeW, Dimensions.Dp(20));
                    using (GraphicsPath ubp = Gfx.Round(uBadgeR, uBadgeR.Height / 2))
                    using (SolidBrush ubb = new SolidBrush(Theme.PrimaryContainer))
                        g.FillPath(ubb, ubp);
                    Txt.Draw(g, "Host", BadgeFont, Theme.OnPrimaryContainer, uBadgeR, 1);
                    rightUsedX = uBadgeR.X - Dimensions.Dp(8);
                }
                else if (ListenTogetherService.IsHost && !isSelf)
                {
                    int btnY = rowR.Y + (uRowH - modH) / 2;
                    Rectangle rBlock = new Rectangle(rowR.Right - Dimensions.Dp(8) - blockW, btnY, blockW, modH);
                    Rectangle rKick = new Rectangle(rBlock.X - modGap - kickW, btnY, kickW, modH);

                    int kickIdx = dynamicHits.Count;
                    dynamicHits.Add(new InlineBtnHit { Rect = rKick, Kind = "kick_user", UserId = u.UserId, Username = uName });
                    DrawSmallPill(g, rKick, "Kick", Theme.CardFill(hoverDynamicIdx == kickIdx), Theme.Text, true);

                    int blkIdx = dynamicHits.Count;
                    dynamicHits.Add(new InlineBtnHit { Rect = rBlock, Kind = "block_user", UserId = u.UserId, Username = uName });
                    DrawSmallPill(g, rBlock, "Block",
                        hoverDynamicIdx == blkIdx ? Theme.Hover(Theme.ErrorContainer, Theme.OnErrorContainer, 0.12f) : Theme.ErrorContainer,
                        Theme.OnErrorContainer, false);

                    rightUsedX = rKick.X - Dimensions.Dp(8);
                }

                string displayName = isSelf ? (uName + " (You)") : uName;
                int nameX = (int)avRf.Right + Dimensions.Dp(10);
                int nameW = Math.Max(40, rightUsedX - nameX);
                Txt.Draw(g, displayName, SettingsTitleFont, Theme.Text,
                    new RectangleF(nameX, rowR.Y + Dimensions.Dp(7), nameW, Dimensions.Dp(18)), 0);

                Color uDot = u.IsConnected ? onlineCol : Theme.Muted;
                using (SolidBrush udb = new SolidBrush(uDot))
                    g.FillEllipse(udb, new RectangleF(nameX, rowR.Y + Dimensions.DpF(30.5f), Dimensions.DpF(6f), Dimensions.DpF(6f)));
                string uSub = u.IsConnected ? (u.IsHost ? "Room host \u2022 Online" : "Listener \u2022 Online") : "Reconnecting...";
                Txt.Draw(g, uSub, SettingsSubFont, Theme.Muted,
                    new RectangleF(nameX + Dimensions.Dp(10), rowR.Y + Dimensions.Dp(25), Math.Max(30, nameW - Dimensions.Dp(10)), Dimensions.Dp(16)), 0);

                uy += uRowH + uGap;
            }

            if (users.Count <= 1)
            {
                Txt.Draw(g, "Share the room code above so friends can join", SettingsSubFont, Theme.Muted,
                    new RectangleF(usersCard.X + cardPad, uy, innerW, Dimensions.Dp(18)), 0);
                uy += Dimensions.Dp(24);
            }
            if (!ListenTogetherService.IsHost)
            {
                Txt.Draw(g, "Guest mode: playback is synced to host", SettingsSubFont, Theme.Muted,
                    new RectangleF(usersCard.X + cardPad, uy, innerW, Dimensions.Dp(18)), 0);
            }

            y += usersCard.Height + cardGap;
        }
        else
        {
            PositionInlineBox(txtServerUrl, Rectangle.Empty, 0, 0, false);

            // 2. Connected Host / Join Segmented Tabs
            int tabH = Dimensions.Dp(40);
            int tabGap = Dimensions.Dp(2);
            int tabHalfW = (colW - tabGap) / 2;
            tabHostRect = new Rectangle(lx, y, tabHalfW, tabH);
            tabJoinRect = new Rectangle(lx + tabHalfW + tabGap, y, colW - tabHalfW - tabGap, tabH);
            float tOutR = tabH * 0.5f;
            float tInR = Dimensions.DpF(6f);

            bool hostAct = tabMode == 0;
            Color hostBg = hostAct ? Theme.PrimaryContainer : Theme.CardFill(false);
            Color hostFg = hostAct ? Theme.OnPrimaryContainer : Theme.Muted;
            M3Buttons.DrawConnectedSegment(g, tabHostRect, M3SegmentPosition.Leading, tOutR, tInR,
                hostBg, hostFg, hoverBtn == 1 ? 1f : 0f, 0f, true, null, false, 0f, "Host", PillBtnFont);

            bool joinAct = tabMode == 1;
            Color joinBg = joinAct ? Theme.PrimaryContainer : Theme.CardFill(false);
            Color joinFg = joinAct ? Theme.OnPrimaryContainer : Theme.Muted;
            M3Buttons.DrawConnectedSegment(g, tabJoinRect, M3SegmentPosition.Trailing, tOutR, tInR,
                joinBg, joinFg, hoverBtn == 6 ? 1f : 0f, 0f, true, null, false, 0f, "Join", PillBtnFont);

            y += tabH + Dimensions.Dp(14);

            // 3. Action Card
            int inputH = Dimensions.Dp(40);
            int inputRad = Dimensions.Dp(12);
            float inputIco = Dimensions.DpF(18f);
            int inputTxtOff = Dimensions.Dp(38);
            int inputW = colW - cardPad * 2;
            int cjH = Dimensions.Dp(46);

            bool busy = ListenTogetherService.IsConnecting || ListenTogetherService.WaitingForApproval;
            string note = ListenTogetherService.StatusText ?? "";
            bool hasNote = busy || (!string.IsNullOrEmpty(note) && note != "Disconnected" && note != "Left room" && note != "Ended session");
            int noteH = hasNote ? Dimensions.Dp(24) : Dimensions.Dp(4);

            int cardH = cardPad + Dimensions.Dp(26) + inputH + Dimensions.Dp(8)
                + (tabMode == 1 ? (inputH + Dimensions.Dp(8)) : 0)
                + noteH + cjH + cardPad;
            Rectangle actionCard = new Rectangle(lx, y, colW, cardH);
            using (GraphicsPath gp = Gfx.Round(actionCard, cardRad))
            using (SolidBrush sb = new SolidBrush(Theme.CardFill(false)))
                g.FillPath(sb, gp);

            string statStr = tabMode == 0 ? "Host a new listening room (max " + ListenTogetherService.MaxRoomSize + ")" : "Join with an existing room code";
            float dotSz = Dimensions.DpF(8f);
            using (SolidBrush dotB = new SolidBrush(Theme.Accent))
                g.FillEllipse(dotB, new RectangleF(actionCard.X + cardPad, actionCard.Y + cardPad + Dimensions.DpF(6f), dotSz, dotSz));
            Txt.Draw(g, statStr, StatusBoldFont, Theme.Text,
                     new RectangleF(actionCard.X + cardPad + Dimensions.Dp(14), actionCard.Y + cardPad - Dimensions.Dp(1), inputW - Dimensions.Dp(14), Dimensions.Dp(22)), 0);

            int curY = actionCard.Y + cardPad + Dimensions.Dp(26);
            btnEditUserRect = new Rectangle(actionCard.X + cardPad, curY, inputW, inputH);
            DrawInlineField(g, btnEditUserRect, IK.Person, txtUsername, ListenTogetherService.Username, "Username", inputIco, Dimensions.Dp(12), inputTxtOff);
            curY += inputH + Dimensions.Dp(8);

            if (tabMode == 1)
            {
                btnEditCodeRect = new Rectangle(actionCard.X + cardPad, curY, inputW, inputH);
                DrawInlineField(g, btnEditCodeRect, IK.ListenTogether, txtRoomCode, roomCodeInput, "Room code", inputIco, Dimensions.Dp(12), inputTxtOff);
                curY += inputH + Dimensions.Dp(8);
            }
            else
            {
                PositionInlineBox(txtRoomCode, Rectangle.Empty, 0, 0, false);
            }

            if (hasNote)
            {
                Color noteCol = busy ? Theme.Accent : Theme.Error;
                Txt.Draw(g, note, SettingsSubFont, noteCol, new RectangleF(actionCard.X + cardPad, curY, inputW, Dimensions.Dp(18)), 0);
                curY += Dimensions.Dp(24);
            }
            else
            {
                curY += Dimensions.Dp(4);
            }

            btnCreateJoinRect = new Rectangle(actionCard.X + cardPad, curY, inputW, cjH);
            Color cjBg = busy
                ? (hoverBtn == 4 ? Theme.Hover(Theme.SecondaryContainer, Theme.OnSecondaryContainer, 0.12f) : Theme.SecondaryContainer)
                : (hoverBtn == 4 ? Theme.Hover(Theme.Accent, Theme.OnAccent, 0.14f) : Theme.Accent);
            Color cjFg = busy ? Theme.OnSecondaryContainer : Theme.OnAccent;
            using (GraphicsPath gp = Gfx.Round(btnCreateJoinRect, cjH / 2))
            using (SolidBrush cb = new SolidBrush(cjBg))
                g.FillPath(cb, gp);
            string actionLabel = busy
                ? (ListenTogetherService.WaitingForApproval ? "Cancel join request" : "Cancel connecting")
                : (tabMode == 0 ? "Create room" : "Join room");
            Txt.Draw(g, actionLabel, PillBtnFont, cjFg, btnCreateJoinRect, 1);

            y += actionCard.Height + cardGap;
        }

        // 4. SettingsNavigationCard (opens inline settings sub-view, no window popup; disabled while active)
        bool ltActive = ListenTogetherService.IsActive;
        int setH = Dimensions.Dp(60);
        btnSettingsCardRect = new Rectangle(lx, y, colW, setH);
        using (GraphicsPath gp = Gfx.Round(btnSettingsCardRect, cardRad))
        using (SolidBrush sb = new SolidBrush(Theme.CardFill(!ltActive && hoverBtn == 5)))
            g.FillPath(sb, gp);

        float gearSz = Dimensions.DpF(20f);
        float chevSz = Dimensions.DpF(18f);
        Color gearCol = ltActive ? Color.FromArgb(115, Theme.Muted) : Theme.Accent;
        Color setTitleCol = ltActive ? Color.FromArgb(135, Theme.Text) : Theme.Text;
        Color setSubCol = ltActive ? Color.FromArgb(135, Theme.Muted) : Theme.Muted;
        Color chevCol = ltActive ? Color.FromArgb(95, Theme.Muted) : (hoverBtn == 5 ? Theme.Text : Theme.Muted);
        Ico.Draw(g, IK.Gear, new RectangleF(btnSettingsCardRect.X + cardPad, btnSettingsCardRect.Y + (setH - gearSz) * 0.5f, gearSz, gearSz), gearCol);
        Txt.Draw(g, "Settings", SettingsTitleFont, setTitleCol, new RectangleF(btnSettingsCardRect.X + Dimensions.Dp(46), btnSettingsCardRect.Y + Dimensions.Dp(11), colW - Dimensions.Dp(84), Dimensions.Dp(20)), 0);
        int blkCount = ListenTogetherService.GetBlockedUsersSnapshot().Count;
        string setSub = ltActive
            ? "Leave room to change Listen Together settings"
            : ("Room size (" + ListenTogetherService.MaxRoomSize + "), server & blocked users" + (blkCount > 0 ? (" (" + blkCount + ")") : ""));
        Txt.Draw(g, setSub, SettingsSubFont, setSubCol,
                 new RectangleF(btnSettingsCardRect.X + Dimensions.Dp(46), btnSettingsCardRect.Y + Dimensions.Dp(32), colW - Dimensions.Dp(84), Dimensions.Dp(17)), 0);
        Ico.Draw(g, IK.ChevronRight, new RectangleF(btnSettingsCardRect.Right - Dimensions.Dp(32), btnSettingsCardRect.Y + (setH - chevSz) * 0.5f, chevSz, chevSz), chevCol);

        y += btnSettingsCardRect.Height + Dimensions.Dp(16);
    }

    void PaintSettingsView(Graphics g, int lx, int colW, ref int y)
    {
        PositionInlineBox(txtRoomCode, Rectangle.Empty, 0, 0, false);

        int cardPad = Dimensions.Dp(16);
        int cardRad = Dimensions.Dp(20);
        int cardGap = Dimensions.Dp(12);
        int innerW = colW - cardPad * 2;
        int inputH = Dimensions.Dp(38);
        float inputIco = Dimensions.DpF(16f);

        Txt.Draw(g, "Listen Together Settings", HeadlineFont, Theme.Text, new RectangleF(lx, y, colW, Dimensions.Dp(34)), 0);
        y += Dimensions.Dp(36);
        Txt.Draw(g, "Manage room capacity, approvals, server, and blocked users", SubFont, Theme.Muted, new RectangleF(lx, y, colW, Dimensions.Dp(18)), 0);
        y += Dimensions.Dp(26);

        // Card 1: Profile & Server (all inline TextBoxes)
        int srvHdrH = Dimensions.Dp(22);
        int card1H = cardPad + Dimensions.Dp(20) + inputH + Dimensions.Dp(12) + srvHdrH + inputH + cardPad;
        Rectangle c1 = new Rectangle(lx, y, colW, card1H);
        using (GraphicsPath gp = Gfx.Round(c1, cardRad))
        using (SolidBrush sb = new SolidBrush(Theme.CardFill(false)))
            g.FillPath(sb, gp);

        int cy = c1.Y + cardPad;
        Txt.Draw(g, "Display username", SettingsSubFont, Theme.Muted, new RectangleF(c1.X + cardPad, cy, innerW, Dimensions.Dp(16)), 0);
        cy += Dimensions.Dp(20);
        btnEditUserRect = new Rectangle(c1.X + cardPad, cy, innerW, inputH);
        DrawInlineField(g, btnEditUserRect, IK.Person, txtUsername, ListenTogetherService.Username, "Username", inputIco, Dimensions.Dp(11), Dimensions.Dp(34));
        cy += inputH + Dimensions.Dp(12);

        Txt.Draw(g, "WebSocket server URL", SettingsSubFont, Theme.Muted, new RectangleF(c1.X + cardPad, cy, innerW - Dimensions.Dp(96), Dimensions.Dp(18)), 0);
        int rstW = Dimensions.Dp(92);
        int rstH = Dimensions.Dp(20);
        btnResetServerRect = new Rectangle(c1.Right - cardPad - rstW, cy - Dimensions.Dp(1), rstW, rstH);
        DrawSmallPill(g, btnResetServerRect, "Reset default", Theme.CardFill(hoverBtn == 9), Theme.Accent, true);
        cy += srvHdrH;

        btnServerInputRect = new Rectangle(c1.X + cardPad, cy, innerW, inputH);
        DrawInlineField(g, btnServerInputRect, IK.Globe, txtServerUrl, ListenTogetherService.ServerUrl, ListenTogetherService.DefaultServerUrl, inputIco, Dimensions.Dp(11), Dimensions.Dp(34));

        y += c1.Height + cardGap;

        // Card 2: Room Rules (Max room size + presets + Auto-approve + Bring-to-front + Song Voting rules)
        int card2H = cardPad + Dimensions.Dp(22) + Dimensions.Dp(40) + Dimensions.Dp(32) + Dimensions.Dp(14)
                   + Dimensions.Dp(44) + Dimensions.Dp(8) + Dimensions.Dp(44) + Dimensions.Dp(12)
                   + Dimensions.Dp(44) + Dimensions.Dp(8) + Dimensions.Dp(22) + Dimensions.Dp(28) + cardPad;
        Rectangle c2 = new Rectangle(lx, y, colW, card2H);
        using (GraphicsPath gp = Gfx.Round(c2, cardRad))
        using (SolidBrush sb = new SolidBrush(Theme.CardFill(false)))
            g.FillPath(sb, gp);

        int r2y = c2.Y + cardPad;
        Txt.Draw(g, "Room controls", StatusBoldFont, Theme.Text, new RectangleF(c2.X + cardPad, r2y, innerW, Dimensions.Dp(22)), 0);
        r2y += Dimensions.Dp(24);

        Txt.Draw(g, "Max room size", SettingsTitleFont, Theme.Text, new RectangleF(c2.X + cardPad, r2y, Dimensions.Dp(160), Dimensions.Dp(20)), 0);
        Txt.Draw(g, "Host + listeners (2 to 16)", SettingsSubFont, Theme.Muted, new RectangleF(c2.X + cardPad, r2y + Dimensions.Dp(19), Dimensions.Dp(180), Dimensions.Dp(16)), 0);

        int stepSz = Dimensions.Dp(30);
        btnSizeIncRect = new Rectangle(c2.Right - cardPad - stepSz, r2y + Dimensions.Dp(2), stepSz, stepSz);
        Rectangle sizeValR = new Rectangle(btnSizeIncRect.X - Dimensions.Dp(40), r2y + Dimensions.Dp(2), Dimensions.Dp(40), stepSz);
        btnSizeDecRect = new Rectangle(sizeValR.X - stepSz, r2y + Dimensions.Dp(2), stepSz, stepSz);

        DrawSmallPill(g, btnSizeDecRect, "-", Theme.Bg, ListenTogetherService.MaxRoomSize > 2 ? Theme.Text : Theme.Muted, true);
        Txt.Draw(g, ListenTogetherService.MaxRoomSize.ToString(), StatusBoldFont, Theme.Accent, sizeValR, 1);
        DrawSmallPill(g, btnSizeIncRect, "+", Theme.Bg, ListenTogetherService.MaxRoomSize < 16 ? Theme.Text : Theme.Muted, true);

        r2y += Dimensions.Dp(40);
        int preGap = Dimensions.Dp(6);
        int preW = Math.Max(34, (innerW - preGap * (RoomSizePresets.Length - 1)) / RoomSizePresets.Length);
        int preH = Dimensions.Dp(26);
        for (int i = 0; i < RoomSizePresets.Length; i++)
        {
            int val = RoomSizePresets[i];
            int px = c2.X + cardPad + i * (preW + preGap);
            int pw = (i == RoomSizePresets.Length - 1) ? (c2.Right - cardPad - px) : preW;
            Rectangle pr = new Rectangle(px, r2y, pw, preH);
            int hitIdx = dynamicHits.Count;
            dynamicHits.Add(new InlineBtnHit { Rect = pr, Kind = "size_preset", Value = val });
            bool sel = ListenTogetherService.MaxRoomSize == val;
            Color bg = sel ? Theme.PrimaryContainer : (hoverDynamicIdx == hitIdx ? Theme.SurfaceContainerHighest : Theme.Bg);
            Color fg = sel ? Theme.OnPrimaryContainer : Theme.Muted;
            DrawSmallPill(g, pr, val + " max", bg, fg, !sel);
        }

        r2y += preH + Dimensions.Dp(14);
        int swW = Dimensions.Dp(46);
        int swH = Dimensions.Dp(26);
        btnAutoApproveRect = new Rectangle(c2.Right - cardPad - swW, r2y + Dimensions.Dp(8), swW, swH);
        Txt.Draw(g, "Auto-approve join requests", SettingsTitleFont, Theme.Text,
            new RectangleF(c2.X + cardPad, r2y + Dimensions.Dp(2), innerW - swW - Dimensions.Dp(12), Dimensions.Dp(20)), 0);
        Txt.Draw(g, "Off = toast prompt & Accept/Decline for every guest", SettingsSubFont, Theme.Muted,
            new RectangleF(c2.X + cardPad, r2y + Dimensions.Dp(22), innerW - swW - Dimensions.Dp(12), Dimensions.Dp(16)), 0);
        Gfx.DrawExpressiveSwitch(g, btnAutoApproveRect, ListenTogetherService.AutoApproveJoinRequests, false);

        r2y += Dimensions.Dp(44) + Dimensions.Dp(8);
        btnBringToFrontRect = new Rectangle(c2.Right - cardPad - swW, r2y + Dimensions.Dp(8), swW, swH);
        Txt.Draw(g, "Bring window to front on join", SettingsTitleFont, Theme.Text,
            new RectangleF(c2.X + cardPad, r2y + Dimensions.Dp(2), innerW - swW - Dimensions.Dp(12), Dimensions.Dp(20)), 0);
        Txt.Draw(g, "Focus Metrolist on Discord join & incoming requests", SettingsSubFont, Theme.Muted,
            new RectangleF(c2.X + cardPad, r2y + Dimensions.Dp(22), innerW - swW - Dimensions.Dp(12), Dimensions.Dp(16)), 0);
        Gfx.DrawExpressiveSwitch(g, btnBringToFrontRect, ListenTogetherService.BringToFrontOnJoin, false);

        r2y += Dimensions.Dp(44) + Dimensions.Dp(12);
        btnSongVotingRect = new Rectangle(c2.Right - cardPad - swW, r2y + Dimensions.Dp(8), swW, swH);
        Txt.Draw(g, "Song voting", SettingsTitleFont, Theme.Text,
            new RectangleF(c2.X + cardPad, r2y + Dimensions.Dp(2), innerW - swW - Dimensions.Dp(12), Dimensions.Dp(20)), 0);
        Txt.Draw(g, "Off = guests change songs immediately without permission", SettingsSubFont, Theme.Muted,
            new RectangleF(c2.X + cardPad, r2y + Dimensions.Dp(22), innerW - swW - Dimensions.Dp(12), Dimensions.Dp(16)), 0);
        Gfx.DrawExpressiveSwitch(g, btnSongVotingRect, ListenTogetherService.SongVotingEnabled, false);

        r2y += Dimensions.Dp(44) + Dimensions.Dp(8);
        bool votingOn = ListenTogetherService.SongVotingEnabled;
        Color vLabelCol = votingOn ? Theme.Text : Color.FromArgb(120, Theme.Text);
        Color vSubCol = votingOn ? Theme.Muted : Color.FromArgb(100, Theme.Muted);
        Txt.Draw(g, "Votes needed to auto-play", SettingsSubFont, vSubCol,
            new RectangleF(c2.X + cardPad, r2y, innerW, Dimensions.Dp(18)), 0);
        r2y += Dimensions.Dp(22);

        int vpGap = Dimensions.Dp(6);
        int vpW = Math.Max(34, (innerW - vpGap * (VoteReqPresets.Length - 1)) / VoteReqPresets.Length);
        int vpH = Dimensions.Dp(26);
        for (int i = 0; i < VoteReqPresets.Length; i++)
        {
            int val = VoteReqPresets[i];
            int px = c2.X + cardPad + i * (vpW + vpGap);
            int pw = (i == VoteReqPresets.Length - 1) ? (c2.Right - cardPad - px) : vpW;
            Rectangle pr = new Rectangle(px, r2y, pw, vpH);
            int hitIdx = -1;
            if (votingOn)
            {
                hitIdx = dynamicHits.Count;
                dynamicHits.Add(new InlineBtnHit { Rect = pr, Kind = "votes_preset", Value = val });
            }
            bool sel = ListenTogetherService.VotesRequired == val;
            string lbl = val == 0 ? "Host" : (val + (val == 1 ? " vote" : " votes"));
            Color bg = !votingOn
                ? (sel ? Color.FromArgb(80, Theme.SurfaceContainerHighest) : Color.FromArgb(95, Theme.Bg))
                : (sel ? Theme.PrimaryContainer : (hoverDynamicIdx == hitIdx ? Theme.SurfaceContainerHighest : Theme.Bg));
            Color fg = !votingOn
                ? Color.FromArgb(100, Theme.Muted)
                : (sel ? Theme.OnPrimaryContainer : Theme.Muted);
            DrawSmallPill(g, pr, lbl, bg, fg, votingOn && !sel);
        }

        y += c2.Height + cardGap;

        // Card 3: Blocked Users (inline list with Unblock pills)
        List<string> blocked = ListenTogetherService.GetBlockedUsersSnapshot();
        int bRowH = Dimensions.Dp(44);
        int bGap = Dimensions.Dp(6);
        int listH = blocked.Count == 0
            ? Dimensions.Dp(28)
            : (blocked.Count * bRowH + Math.Max(0, blocked.Count - 1) * bGap);
        int card3H = cardPad + Dimensions.Dp(22) + Dimensions.Dp(10) + listH + cardPad;
        Rectangle c3 = new Rectangle(lx, y, colW, card3H);
        using (GraphicsPath gp = Gfx.Round(c3, cardRad))
        using (SolidBrush sb = new SolidBrush(Theme.CardFill(false)))
            g.FillPath(sb, gp);

        int by = c3.Y + cardPad;
        Txt.Draw(g, "Blocked users (" + blocked.Count + ")", StatusBoldFont, Theme.Text,
            new RectangleF(c3.X + cardPad, by, innerW, Dimensions.Dp(22)), 0);
        by += Dimensions.Dp(22) + Dimensions.Dp(10);

        if (blocked.Count == 0)
        {
            Txt.Draw(g, "No blocked users. Blocked guests cannot rejoin your rooms.", SettingsSubFont, Theme.Muted,
                new RectangleF(c3.X + cardPad, by, innerW, Dimensions.Dp(22)), 0);
        }
        else
        {
            int avSz = Dimensions.Dp(28);
            int unbW = Dimensions.Dp(68);
            int unbH = Dimensions.Dp(26);
            for (int i = 0; i < blocked.Count; i++)
            {
                string bName = blocked[i];
                Rectangle rowR = new Rectangle(c3.X + cardPad, by, innerW, bRowH);
                using (GraphicsPath rp = Gfx.Round(rowR, Dimensions.Dp(12)))
                using (SolidBrush rb = new SolidBrush(Theme.Bg))
                    g.FillPath(rb, rp);

                RectangleF avRf = new RectangleF(rowR.X + Dimensions.Dp(10), rowR.Y + (bRowH - avSz) * 0.5f, avSz, avSz);
                using (SolidBrush ab = new SolidBrush(Theme.ErrorContainer))
                    g.FillEllipse(ab, avRf);
                Txt.Draw(g, bName.Substring(0, 1).ToUpperInvariant(), BadgeFont, Theme.OnErrorContainer, avRf, 1);

                Rectangle rUnb = new Rectangle(rowR.Right - Dimensions.Dp(8) - unbW, rowR.Y + (bRowH - unbH) / 2, unbW, unbH);
                int hitIdx = dynamicHits.Count;
                dynamicHits.Add(new InlineBtnHit { Rect = rUnb, Kind = "unblock_user", Username = bName });
                DrawSmallPill(g, rUnb, "Unblock", Theme.CardFill(hoverDynamicIdx == hitIdx), Theme.Accent, true);

                int nx = (int)avRf.Right + Dimensions.Dp(10);
                Txt.Draw(g, bName, SettingsTitleFont, Theme.Text,
                    new RectangleF(nx, rowR.Y, Math.Max(40, rUnb.X - nx - Dimensions.Dp(8)), bRowH), 0);

                by += bRowH + bGap;
            }
        }

        y += c3.Height + Dimensions.Dp(16);
    }

    static void DrawSmallPill(Graphics g, Rectangle r, string text, Color bg, Color fg, bool outline)
    {
        using (GraphicsPath gp = Gfx.Round(r, r.Height / 2))
        using (SolidBrush sb = new SolidBrush(bg))
        {
            g.FillPath(sb, gp);
            if (outline)
            {
                using (Pen p = new Pen(Theme.OutlineVariant, 1f))
                    g.DrawPath(p, gp);
            }
        }
        Txt.Draw(g, text, SmallPillFont, fg, r, 1);
    }
}
