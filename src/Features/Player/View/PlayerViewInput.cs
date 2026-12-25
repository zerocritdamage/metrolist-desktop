using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;

partial class PlayerView
{
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (overlayMode == 8 && lyrPickBodyRect.Contains(e.Location))
        {
            int maxScroll = Math.Max(0, lyrPickTotalH - Math.Max(1, lyrPickBodyRect.Height));
            Anim.SmoothScroll(this, "lyrpickscroll", lyrPickScrollY, ref lyrPickScrollTarget, -e.Delta * 0.85f, maxScroll, 190, delegate(int v)
            {
                lyrPickScrollY = v;
                UpdateInAppProviderHover(PointToClient(Cursor.Position));
                Invalidate();
            });
            return;
        }
        if (overlayMode != 0)
        {
            base.OnMouseWheel(e);
            return;
        }
        if (IsLyricsVisible() && lyricRect.Contains(e.Location))
        {
            userOffset -= e.Delta * 0.5f;
            if (!Synced) userOffset = Math.Max(0f, Math.Min(userOffset, Math.Max(0f, totalH - lyricRect.Height + 80f)));
            else autoScrollEnabled = false;
            Anim.Boost(450);
            Anim.Wake();
            Invalidate(lyricRect);
        }
        else
        {
            if (VolumeChanged != null) VolumeChanged(Math.Max(0, Math.Min(100, VolumePct + (e.Delta > 0 ? 5 : -5))));
        }
        base.OnMouseWheel(e);
    }

    int HitButton(Point pt)
    {
        bool wide = IsWideLayout();
        if (!ShowInlineLyrics || wide)
        {
            if (closeRect.Contains(pt)) return 10;
            if (!sleepBadgeRect.IsEmpty && sleepBadgeRect.Contains(pt)) return 2;
        }
        for (int i = 0; i < artistHits.Count; i++)
            if (artistHits[i].Rect.Contains(pt)) return 12;
        if (splitLeftRect.Contains(pt)) return (!wide && ShowInlineLyrics) ? 23 : 13;
        if (splitRightRect.Contains(pt)) return (!wide && ShowInlineLyrics) ? 28 : 15;
        if (prevCircleRect.Contains(pt)) return 16;
        if (playPillRect.Contains(pt)) return 17;
        if (nextCircleRect.Contains(pt)) return 18;
        if (!FullscreenLyrics || !ShowInlineLyrics || wide)
        {
            if (queueOpenBtnRect.Contains(pt)) return 11;
            if (sleepBtnRect.Contains(pt)) return 2;
            if (shuffleBtnRect.Contains(pt)) return 19;
            if (lyricsBtnRect.Contains(pt)) return 22;
            if (repeatBtnRect.Contains(pt)) return 20;
            if (moreCircleRect.Contains(pt)) return 14;
        }
        return -1;
    }

    int HitBotButton(Point pt)
    {
        if (FullscreenLyrics && ShowInlineLyrics && !IsWideLayout()) return -1;
        int limit = 5;
        for (int i = 0; i < limit; i++)
            if (!botRectsF[i].IsEmpty && botRectsF[i].Contains(pt)) return i;
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (HandleOverlayMouseMove(e)) return;

        if (draggingOffsetSlider)
        {
            float frac = Math.Max(0f, Math.Min(1f, (e.X - offSliderRect.X) / (float)Math.Max(1, offSliderRect.Width)));
            int rawMs = (int)Math.Round(-3000 + frac * 6000);
            int snapped = (int)Math.Round(rawMs / 50.0) * 50;
            snapped = Math.Max(-3000, Math.Min(3000, snapped));
            if (snapped != LyricsOffsetMs)
            {
                LyricsOffsetMs = snapped;
                if (LyricsOffsetChanged != null) LyricsOffsetChanged(LyricsOffsetMs);
                Invalidate();
            }
            base.OnMouseMove(e);
            return;
        }
        if (draggingSeek)
        {
            if (ListenTogetherService.IsGuestSeekLocked)
            {
                draggingSeek = false;
                Capture = false;
                Cursor = AppCursors.Default;
                Invalidate();
                base.OnMouseMove(e);
                return;
            }
            Cursor = AppCursors.Grabbing;
            dragSeekVal = Math.Max(0.0, Math.Min(1.0, (e.X - sliderRect.X) / (double)Math.Max(1, sliderRect.Width)));
            if (DurationSec > 0)
                TimeCur = Util.Fmt((int)Math.Round(dragSeekVal * DurationSec));
            if (ProgressDragging != null) ProgressDragging(dragSeekVal);
            long nowMs = clock.ElapsedMilliseconds;
            int minSeekStepMs = Anim.EcoMode ? 25 : 16;
            if (lastSeekDragPaintMs == 0 || (nowMs - lastSeekDragPaintMs) >= minSeekStepMs)
            {
                lastSeekDragPaintMs = nowMs;
                Rectangle dirty = !sliderRect.IsEmpty
                    ? Rectangle.Union(Rectangle.Inflate(sliderRect, 14, 18), Rectangle.Union(timeCurRect, timeTotRect))
                    : ClientRectangle;
                dirty.Intersect(ClientRectangle);
                if (!dirty.IsEmpty) Invalidate(dirty);
            }
            base.OnMouseMove(e);
            return;
        }
        if (sheetDragging)
        {
            int curScreenY = Cursor.Position.Y;
            int nowTick = Environment.TickCount;
            int dtMs = unchecked(nowTick - sheetLastTick);
            if (dtMs > 0)
            {
                float instVel = (curScreenY - sheetLastScreenY) * 1000f / dtMs;
                sheetDragVelY = sheetDragVelY * 0.4f + instVel * 0.6f;
                sheetLastScreenY = curScreenY;
                sheetLastTick = nowTick;
            }
            if (SheetDragMoved != null) SheetDragMoved(curScreenY - sheetDragDownScreenY);
            return;
        }
        if (sheetDragCandidate && !draggingSeek && !draggingLyrics && !draggingOffsetSlider)
        {
            int dx = Cursor.Position.X - sheetDragDownScreenX;
            int dy = Cursor.Position.Y - sheetDragDownScreenY;
            int slop = Dimensions.Dp(10);
            if (dy > slop && dy > Math.Abs(dx) * 1.25f)
            {
                draggingArt = false;
                artMoved = false;
                sheetDragCandidate = false;
                sheetDragging = true;
                sheetLastScreenY = Cursor.Position.Y;
                sheetLastTick = Environment.TickCount;
                sheetDragVelY = 0f;
                Capture = true;
                if (SheetDragStarted != null) SheetDragStarted(dy);
                return;
            }
            else if (Math.Abs(dx) > slop && Math.Abs(dx) >= Math.Abs(dy))
            {
                sheetDragCandidate = false;
            }
        }
        if (draggingArt)
        {
            if (Math.Abs(e.X - artDownX) > 10) artMoved = true;
            base.OnMouseMove(e);
            return;
        }
        if (draggingLyrics)
        {
            int dy = e.Y - lyricDragStartY;
            if (Math.Abs(dy) > 4)
            {
                if (lyricHoldTimer != null) lyricHoldTimer.Stop();
                holdLyricIdx = -1;
                lyricDragMoved = true;
            }
            if (lyricDragMoved)
            {
                Cursor = AppCursors.Grabbing;
                userOffset = lyricDragStartOff - dy;
                if (!Synced)
                    userOffset = Math.Max(0f, Math.Min(userOffset, Math.Max(0f, totalH - lyricRect.Height + 80f)));
                else
                    autoScrollEnabled = false;
                Invalidate(lyricRect);
            }
            base.OnMouseMove(e);
            return;
        }

        if (pressedBotBtn >= 0 && pressedBotBtn < 5)
        {
            RectangleF hitF = botRectsF[pressedBotBtn];
            hitF.Inflate(14f, 14f);
            bool inside = hitF.Contains(e.Location);
            if (inside != botPressInside) { botPressInside = inside; Invalidate(); }
        }

        int hb = HitButton(e.Location);
        int hbi = HitBotButton(e.Location);
        int ha = -1;
        for (int i = 0; i < artistHits.Count; i++)
        {
            if (artistHits[i].Rect.Contains(e.Location)) { ha = i; break; }
        }
        bool hr = IsLyricsVisible() && Synced && (!autoScrollEnabled || Math.Abs(userOffset) > 4f) && !resyncBtnRect.IsEmpty && resyncBtnRect.Contains(e.Location);
        if (hb != hoverBtn || hbi != hoverBotIdx || ha != hoverArtistIdx || hr != hoverResync)
        {
            hoverBtn = hb;
            hoverBotIdx = hbi;
            hoverArtistIdx = ha;
            hoverResync = hr;
            Anim.Wake();
            Invalidate();
        }

        bool overSeek = !ListenTogetherService.IsGuestSeekLocked && sliderRect.Contains(e.Location);
        bool overInteractive = hb >= 0 || ha >= 0 || hr || artRect.Contains(e.Location) ||
                               (!lyrCopyBarCopyRect.IsEmpty && lyrCopyBarCopyRect.Contains(e.Location)) ||
                               (!lyrCopyBarClearRect.IsEmpty && lyrCopyBarClearRect.Contains(e.Location)) ||
                               (IsLyricsVisible() && lyricRect.Contains(e.Location) && Lines.Count > 0 && !ListenTogetherService.IsGuestSeekLocked);
        Cursor = overSeek ? AppCursors.Grab : (overInteractive ? AppCursors.Hand : AppCursors.Default);
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
        {
            base.OnMouseDown(e);
            return;
        }
        Anim.Wake();

        if (HandleOverlayMouseDown(e)) return;

        // Normal Player Interactions
        if (sliderRect.Contains(e.Location))
        {
            if (ListenTogetherService.IsGuestSeekLocked)
            {
                base.OnMouseDown(e);
                return;
            }
            draggingSeek = true;
            Capture = true;
            Cursor = AppCursors.Grabbing;
            dragSeekVal = Math.Max(0.0, Math.Min(1.0, (e.X - sliderRect.X) / (double)Math.Max(1, sliderRect.Width)));
            if (DurationSec > 0)
                TimeCur = Util.Fmt((int)Math.Round(dragSeekVal * DurationSec));
            if (ProgressDragging != null) ProgressDragging(dragSeekVal);
            Invalidate();
            base.OnMouseDown(e);
            return;
        }

        int hb = HitButton(e.Location);
        if (hb == 16)
        {
            pressedTransportBtn = 1;
            lastPressedTransportBtn = 1;
            transportPressHoldUntil = DateTime.Now.AddMilliseconds(160);
            Invalidate();
            if (PrevRequested != null) PrevRequested();
        }
        else if (hb == 17)
        {
            pressedTransportBtn = 2;
            lastPressedTransportBtn = 2;
            transportPressHoldUntil = DateTime.Now.AddMilliseconds(160);
            Invalidate();
            if (PlayPauseRequested != null) PlayPauseRequested();
        }
        else if (hb == 18)
        {
            pressedTransportBtn = 3;
            lastPressedTransportBtn = 3;
            transportPressHoldUntil = DateTime.Now.AddMilliseconds(160);
            Invalidate();
            if (NextRequested != null) NextRequested();
        }
        else if (hb == 10 && CloseRequested != null) CloseRequested();
        else if (hb == 11)
        {
            pressedBotBtn = 0; lastPressedBotBtn = 0; botPressInside = true; botPressHoldUntil = DateTime.Now.AddMilliseconds(110);
            Invalidate();
        }
        else if (hb == 22)
        {
            pressedBotBtn = 3; lastPressedBotBtn = 3; botPressInside = true; botPressHoldUntil = DateTime.Now.AddMilliseconds(110);
            Invalidate();
        }
        else if (hb == 23)
        {
            pressedSplitBtn = 1; lastSplitPressed = 1; splitPressHoldUntil = DateTime.Now.AddMilliseconds(180);
            FullscreenLyrics = !FullscreenLyrics;
            Anim.Wake();
            Invalidate();
        }
        else if (hb == 28)
        {
            pressedSplitBtn = 2; lastSplitPressed = 2; splitPressHoldUntil = DateTime.Now.AddMilliseconds(180);
            OpenLyricsOptionsSheet();
        }
        else if (hb == 12)
        {
            for (int i = 0; i < artistHits.Count; i++)
            {
                if (artistHits[i].Rect.Contains(e.Location))
                {
                    if (SpecificArtistRequested != null) SpecificArtistRequested(artistHits[i].Name, artistHits[i].BrowseId);
                    else if (ArtistRequested != null) ArtistRequested();
                    return;
                }
            }
            if (ArtistRequested != null) ArtistRequested();
        }
        else if (hb == 13)
        {
            pressedSplitBtn = 1; lastSplitPressed = 1; splitPressHoldUntil = DateTime.Now.AddMilliseconds(180);
            Invalidate();
            if (ShareRequested != null) ShareRequested();
            else if (RadioRequested != null) RadioRequested();
        }
        else if (hb == 14)
        {
            if (MoreRequested != null) MoreRequested(PointToScreen(new Point(moreCircleRect.Left, moreCircleRect.Bottom)));
        }
        else if (hb == 15)
        {
            pressedSplitBtn = 2; lastSplitPressed = 2; splitPressHoldUntil = DateTime.Now.AddMilliseconds(180);
            Invalidate();
            if (LikeRequested != null) LikeRequested();
        }
        else if (hb == 19)
        {
            pressedBotBtn = 2; lastPressedBotBtn = 2; botPressInside = true; botPressHoldUntil = DateTime.Now.AddMilliseconds(110);
            Invalidate();
        }
        else if (hb == 20)
        {
            pressedBotBtn = 4; lastPressedBotBtn = 4; botPressInside = true; botPressHoldUntil = DateTime.Now.AddMilliseconds(110);
            Invalidate();
        }
        else if (hb == 2)
        {
            if (sleepBtnRect.Contains(e.Location))
            {
                pressedBotBtn = 1; lastPressedBotBtn = 1; botPressInside = true; botPressHoldUntil = DateTime.Now.AddMilliseconds(110);
                Invalidate();
            }
            else
            {
                if (SleepTimerRequested != null) SleepTimerRequested();
            }
        }
        else if (!lyrCopyBarCopyRect.IsEmpty && lyrCopyBarCopyRect.Contains(e.Location))
        {
            List<int> idxs = new List<int>(selectedLyricLines);
            idxs.Sort();
            List<string> picked = new List<string>();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int k = 0; k < idxs.Count; k++)
            {
                int li = idxs[k];
                if (li >= 0 && li < Lines.Count && !string.IsNullOrEmpty(Lines[li].Text))
                {
                    picked.Add(Lines[li].Text);
                    if (sb.Length > 0) sb.AppendLine();
                    sb.Append(Lines[li].Text);
                }
            }
            selectedLyricLines.Clear();
            Invalidate();
            if (picked.Count > 0 && LyricsShareRequested != null)
            {
                LyricsShareRequested(picked);
            }
            else if (sb.Length > 0)
            {
                try { Clipboard.SetText(sb.ToString()); } catch { }
                copiedFeedback = "Lyrics copied";
                copiedFeedbackUntil = DateTime.Now.AddSeconds(2);
                Invalidate();
            }
        }
        else if (!lyrCopyBarClearRect.IsEmpty && lyrCopyBarClearRect.Contains(e.Location))
        {
            selectedLyricLines.Clear();
            Invalidate();
        }
        else if (ShowInlineLyrics && !IsWideLayout() && artRect.Contains(e.Location))
        {
            ShowInlineLyrics = false;
            FullscreenLyrics = false;
            Invalidate();
        }
        else if (IsLyricsVisible() && Synced && (!autoScrollEnabled || Math.Abs(userOffset) > 4f) && !resyncBtnRect.IsEmpty && resyncBtnRect.Contains(e.Location))
        {
            autoScrollEnabled = true;
            userOffset = 0f;
            hoverResync = false;
            resyncBtnRect = Rectangle.Empty;
            Invalidate(lyricRect);
        }
        else if (IsLyricsVisible() && lyricRect.Contains(e.Location) && Lines.Count > 0)
        {
            int hl = HitLyricLine(e.Location);
            if (hl >= 0 && ((ModifierKeys & Keys.Control) == Keys.Control || selectedLyricLines.Count > 0))
            {
                ToggleLyricSelection(hl);
                return;
            }
            holdLyricFired = false;
            holdLyricIdx = hl;
            if (hl >= 0 && lyricHoldTimer != null)
            {
                lyricHoldTimer.Stop();
                lyricHoldTimer.Start();
            }
            draggingLyrics = true;
            lyricDragStartY = e.Y;
            lyricDragStartOff = userOffset;
            lyricDragMoved = false;
            Capture = true;
        }
        else if ((!ShowInlineLyrics || IsWideLayout()) && artRect.Contains(e.Location))
        {
            draggingArt = true;
            artDownX = e.X;
            artMoved = false;
            sheetDragCandidate = true;
            sheetDragDownScreenX = Cursor.Position.X;
            sheetDragDownScreenY = Cursor.Position.Y;
            sheetLastScreenY = sheetDragDownScreenY;
            sheetLastTick = Environment.TickCount;
            sheetDragVelY = 0f;
            Capture = true;
        }
        else if (overlayMode == 0 && hb < 0 && !sliderRect.Contains(e.Location) &&
                 !(IsLyricsVisible() && lyricRect.Contains(e.Location) && Lines.Count > 0))
        {
            sheetDragCandidate = true;
            sheetDragDownScreenX = Cursor.Position.X;
            sheetDragDownScreenY = Cursor.Position.Y;
            sheetLastScreenY = sheetDragDownScreenY;
            sheetLastTick = Environment.TickCount;
            sheetDragVelY = 0f;
            Capture = true;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (HandleOverlayMouseUp(e)) return;
        if (sheetDragging)
        {
            sheetDragging = false;
            sheetDragCandidate = false;
            Capture = false;
            int dy = Cursor.Position.Y - sheetDragDownScreenY;
            float vel = unchecked(Environment.TickCount - sheetLastTick) > 120 ? 0f : sheetDragVelY;
            sheetDragVelY = 0f;
            if (SheetDragEnded != null) SheetDragEnded(dy, vel);
            return;
        }
        sheetDragCandidate = false;
        if (lyricHoldTimer != null) lyricHoldTimer.Stop();
        holdLyricIdx = -1;
        if (holdLyricFired)
        {
            holdLyricFired = false;
            draggingLyrics = false;
            Capture = false;
            return;
        }
        if (draggingArt)
        {
            draggingArt = false;
            Capture = false;
            int dx = e.X - artDownX;
            if (Math.Abs(dx) > 65)
            {
                if (dx < 0 && NextRequested != null) NextRequested();
                else if (dx > 0 && PrevRequested != null) PrevRequested();
                return;
            }
            if (!artMoved && artRect.Contains(e.Location))
            {
                bool isLeftSide = e.X < artRect.X + artRect.Width * 0.35f;
                bool isRightSide = e.X > artRect.Right - artRect.Width * 0.35f;
                bool isDbl = (DateTime.Now - lastArtTapAt).TotalMilliseconds < 360 && Math.Abs(e.X - lastArtTapX) < 42;
                if (!ListenTogetherService.IsGuestSeekLocked && isDbl && (isLeftSide || isRightSide || IsWideLayout()))
                {
                    lastArtTapAt = DateTime.MinValue;
                    int delta = (e.X < artRect.X + artRect.Width * 0.5f) ? -10 : 10;
                    double target = Math.Max(0.0, Math.Min(Math.Max(0, DurationSec), pos + delta));
                    if (SeekRequested != null) SeekRequested(target);
                    seekOverlayDelta = delta;
                    seekOverlayUntil = DateTime.Now.AddMilliseconds(750);
                    Invalidate(artRect);
                    return;
                }
                lastArtTapAt = DateTime.Now;
                lastArtTapX = e.X;
                if (!IsWideLayout() && !ShowInlineLyrics && !isLeftSide && !isRightSide)
                {
                    ShowInlineLyrics = true;
                    FullscreenLyrics = false;
                    Anim.Wake();
                    Invalidate();
                }
            }
            base.OnMouseUp(e);
            return;
        }
        if (pressedTransportBtn != 0 || pressedSplitBtn != 0 || pressedBotBtn >= 0)
        {
            int fireBot = (pressedBotBtn >= 0 && botPressInside) ? pressedBotBtn : -1;
            if (pressedBotBtn >= 0 && !botPressInside)
                botPressHoldUntil = DateTime.MinValue;
            pressedTransportBtn = 0;
            pressedSplitBtn = 0;
            pressedBotBtn = -1;
            botPressInside = false;
            if (fireBot == 0) { if (QueueRequested != null) QueueRequested(); }
            else if (fireBot == 1) { if (SleepTimerRequested != null) SleepTimerRequested(); }
            else if (fireBot == 2) { if (ShuffleRequested != null) ShuffleRequested(); }
            else if (fireBot == 3) { ShowInlineLyrics = !ShowInlineLyrics; FullscreenLyrics = false; }
            else if (fireBot == 4) { if (RepeatRequested != null) RepeatRequested(); }
            Anim.Wake();
            Invalidate();
        }
        if (draggingOffsetSlider)
        {
            draggingOffsetSlider = false;
            Capture = false;
            Invalidate();
            base.OnMouseUp(e);
            return;
        }
        if (draggingLyrics)
        {
            draggingLyrics = false;
            Capture = false;
            Cursor = AppCursors.Default;
            if (lyricDragMoved)
            {
                if (Synced) autoScrollEnabled = false;
                Invalidate(lyricRect);
            }
            else if (Synced && ts.Length == Lines.Count)
            {
                for (int i = 0; i < Lines.Count; i++)
                {
                    if (string.IsNullOrEmpty(Lines[i].Text)) continue;
                    float y = LineY(i);
                    if (e.Y >= y && e.Y < y + hs[i])
                    {
                        if (!ListenTogetherService.IsGuestSeekLocked && SeekRequested != null && Lines[i].T >= 0)
                        {
                            autoScrollEnabled = true;
                            userOffset = 0f;
                            recentSeekHoldUntil = DateTime.Now.AddMilliseconds(600);
                            if (DurationSec > 0) Progress = Math.Max(0.0, Math.Min(1.0, Lines[i].T / DurationSec));
                            SeekRequested(Lines[i].T);
                        }
                        break;
                    }
                }
            }
            base.OnMouseUp(e);
            return;
        }
        if (draggingSeek)
        {
            draggingSeek = false;
            Capture = false;
            Cursor = (!ListenTogetherService.IsGuestSeekLocked && sliderRect.Contains(e.Location)) ? AppCursors.Grab : AppCursors.Default;
            Progress = dragSeekVal;
            if (DurationSec > 0)
                TimeCur = Util.Fmt((int)Math.Round(dragSeekVal * DurationSec));
            recentSeekHoldUntil = DateTime.Now.AddMilliseconds(600);
            if (ProgressCommitted != null) ProgressCommitted(dragSeekVal);
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (overlayMode == 5 && lyrSheetDrag.Active && !Capture)
        {
            EndLyricsSheetDrag();
        }
        if (sheetDragging && !Capture)
        {
            sheetDragging = false;
            sheetDragCandidate = false;
            int dy = Cursor.Position.Y - sheetDragDownScreenY;
            sheetDragVelY = 0f;
            if (SheetDragEnded != null) SheetDragEnded(dy, 0f);
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if ((Control.MouseButtons & MouseButtons.Left) == 0 &&
            (pressedBotBtn >= 0 || pressedSplitBtn != 0 || pressedTransportBtn != 0 || hoverBtn >= 0 || hoverBotIdx >= 0 || hoverArtistIdx >= 0 || hoverResync))
        {
            pressedBotBtn = -1;
            botPressInside = false;
            pressedSplitBtn = 0;
            pressedTransportBtn = 0;
            hoverBtn = -1;
            hoverBotIdx = -1;
            hoverArtistIdx = -1;
            hoverResync = false;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }
}
