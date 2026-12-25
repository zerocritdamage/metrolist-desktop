using System;
using System.Drawing;
using System.Windows.Forms;

sealed partial class DynamicIslandForm
{
    static Point ToLogical(Point p)
    {
        float sc = IslandScale;
        if (Math.Abs(sc - 1f) <= 0.01f) return p;
        return new Point((int)Math.Round(p.X / sc), (int)Math.Round(p.Y / sc));
    }

    static float ToLogicalY(int y)
    {
        return y / IslandScale;
    }

    double CalcVertVolFrac(int mouseY)
    {
        float h = Math.Max(1f, _rcVolSlider.Height);
        return Math.Max(0.0, Math.Min(1.0, (_rcVolSlider.Bottom - ToLogicalY(mouseY)) / h));
    }

    string HitTestPart(Point p)
    {
        if (MouseLocked) return "";
        if (!FloatingMiniMode && !_islandAwake)
            return (_dropletT > 0.15f && _rcDroplet.Contains(p)) ? "droplet" : "";
        if (_expandT < 0.45f)
        {
            if (FloatingMiniMode)
            {
                if (_rcCompactPlay.Contains(p)) return "compact_play";
                if (_rcCompactNext.Contains(p)) return "compact_next";
            }
            return _rcPill.Contains(p) ? "pill" : "";
        }
        if (_volPopT > 0.25f)
        {
            if (_rcVolSlider.Contains(p)) return "vol";
            if (_rcVolPopup.Contains(p)) return "vol_popup";
        }
        if (_rcSeek.Contains(p)) return "seek";
        if (_rcLike.Contains(p)) return "like";
        if (_rcPrev.Contains(p)) return "prev";
        if (_rcPlay.Contains(p)) return "play";
        if (_rcNext.Contains(p)) return "next";
        if (_rcRepeat.Contains(p)) return "repeat";
        if (_rcLyricsBtn.Contains(p)) return "lyrics";
        if (_rcLockBtn.Contains(p)) return "lock";
        if (_rcVolBtn.Contains(p)) return "vol_btn";
        if (_rcArt.Contains(p)) return "art";
        if (_rcTitleArea.Contains(p)) return "title";
        if (_lyricsAnimT > 0.3f && _rcLyricsPanel.Contains(p)) return "lyrics_panel";
        return _rcPill.Contains(p) ? "pill" : "";
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (MouseLocked || (!FloatingMiniMode && !_islandAwake)) return;
        _lastInteractionUtc = DateTime.UtcNow;
        if (!_hovered)
        {
            _hovered = true;
            _hoverEnterUtc = DateTime.UtcNow;
            _dirty = true;
            EnsureAnimSubscribed();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_draggingSeek && !_draggingVol && !_draggingLyrics && !_draggingWindow)
        {
            _hovered = false;
            _volHovered = false;
            _hoverPart = "";
            _hoverLeaveUtc = DateTime.UtcNow;
            _volHoverLeaveUtc = DateTime.UtcNow;
            _dirty = true;
            EnsureAnimSubscribed();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (MouseLocked) return;

        if (_draggingWindow)
        {
            Point curScr = Control.MousePosition;
            int dx = curScr.X - _winDragStartMouse.X;
            int dy = curScr.Y - _winDragStartMouse.Y;
            if (!_winDragMoved && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
                _winDragMoved = true;
            if (_winDragMoved)
            {
                Screen scr = Screen.FromPoint(curScr);
                Rectangle wa = scr.WorkingArea;
                int nx = Math.Max(wa.Left - PhysW / 3, Math.Min(wa.Right - PhysW * 2 / 3, _winDragStartLoc.X + dx));
                int ny = Math.Max(wa.Top, Math.Min(wa.Bottom - Math.Min(PhysH, 90), _winDragStartLoc.Y + dy));
                Location = new Point(nx, ny);
                Cursor = AppCursors.Grabbing;
            }
            return;
        }

        Point lp = ToLogical(e.Location);
        if (!FloatingMiniMode && !_islandAwake)
        {
            string dropPart = HitTestPart(lp);
            if (dropPart != _hoverPart)
            {
                _hoverPart = dropPart;
                _dirty = true;
                EnsureAnimSubscribed();
            }
            Cursor = (dropPart == "droplet") ? AppCursors.Hand : AppCursors.Default;
            return;
        }
        _lastInteractionUtc = DateTime.UtcNow;
        if (!_hovered)
        {
            _hovered = true;
            _hoverEnterUtc = DateTime.UtcNow;
            _dirty = true;
            EnsureAnimSubscribed();
        }
        if (_draggingSeek)
        {
            _dragFrac = Math.Max(0.0, Math.Min(1.0, (lp.X - _rcSeek.X) / Math.Max(1f, _rcSeek.Width)));
            RenderFrame();
            return;
        }
        if (_draggingVol)
        {
            _dragVolFrac = CalcVertVolFrac(e.Y);
            if (OnSetVolume != null) OnSetVolume((int)Math.Round(_dragVolFrac * 100.0));
            RenderFrame();
            return;
        }
        if (_draggingLyrics)
        {
            int dy = lp.Y - _lyricDragStartY;
            if (Math.Abs(dy) > 4) _lyricDragMoved = true;
            if (_lyricDragMoved)
            {
                _lyricUserOffset = _lyricDragStartOff - dy;
                if (!LyricsSynced)
                    _lyricUserOffset = Math.Max(0f, Math.Min(_lyricUserOffset, Math.Max(0f, _lyricTotalH - _rcLyricsPanel.Height + 36f)));
                _lyricManualUntil = DateTime.Now.AddSeconds(4);
                _dirty = true;
                RenderFrame();
            }
            return;
        }
        string part = HitTestPart(lp);
        bool inVol = part == "vol_btn" || part == "vol_popup" || part == "vol";
        if (inVol != _volHovered)
        {
            _volHovered = inVol;
            if (inVol) _volHoverEnterUtc = DateTime.UtcNow;
            else _volHoverLeaveUtc = DateTime.UtcNow;
            _dirty = true;
            EnsureAnimSubscribed();
        }
        if (part != _hoverPart)
        {
            _hoverPart = part;
            _dirty = true;
            EnsureAnimSubscribed();
            bool isClickable = part == "like" || part == "prev" || part == "play" || part == "next" ||
                               part == "repeat" || part == "lyrics" || part == "lock" || part == "vol_btn" ||
                               part == "art" || part == "title" || part == "seek" || part == "vol" ||
                               part == "lyrics_panel" || part == "compact_play" || part == "compact_next" ||
                               (part == "pill" && _expandT < 0.45f);
            Cursor = isClickable ? (part == "pill" && FloatingMiniMode ? AppCursors.Grab : AppCursors.Hand) : AppCursors.Default;
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (MouseLocked || (!FloatingMiniMode && !_islandAwake)) return;
        _lastInteractionUtc = DateTime.UtcNow;
        Point lp = ToLogical(e.Location);
        if (_expandT >= 0.45f && _lyricsAnimT > 0.3f && _rcLyricsPanel.Contains(lp))
        {
            _lyricUserOffset -= e.Delta * 0.45f;
            if (!LyricsSynced)
                _lyricUserOffset = Math.Max(0f, Math.Min(_lyricUserOffset, Math.Max(0f, _lyricTotalH - _rcLyricsPanel.Height + 36f)));
            _lyricManualUntil = DateTime.Now.AddSeconds(3);
            _dirty = true;
            EnsureAnimSubscribed();
            return;
        }
        if (OnSetVolume != null)
        {
            int delta = e.Delta > 0 ? 5 : -5;
            OnSetVolume(Math.Max(0, Math.Min(100, (Muted ? 0 : VolumePct) + delta)));
            if (_expandT < 0.55f)
                _compactVolFlashUntil = DateTime.UtcNow.AddMilliseconds(1200);
            _dirty = true;
            EnsureAnimSubscribed();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (MouseLocked) return;

        Point lp = ToLogical(e.Location);
        string part = HitTestPart(lp);

        if (e.Button == MouseButtons.Right && (FloatingMiniMode || _islandAwake) && !string.IsNullOrEmpty(part))
        {
            if (OnPlayPause != null) OnPlayPause();
            _dirty = true;
            EnsureAnimSubscribed();
            return;
        }
        if (e.Button != MouseButtons.Left) return;

        if (part == "droplet")
        {
            _islandAwake = true;
            _dropletWanted = false;
            _dropletLeaveUtc = DateTime.MinValue;
            _lastInteractionUtc = DateTime.UtcNow;
            _hovered = true;
            _hoverEnterUtc = DateTime.UtcNow;
            _expandedWanted = true;
            _hoverPart = "";
            _dirty = true;
            EnsureAnimSubscribed();
            RenderFrame();
            return;
        }
        if (!FloatingMiniMode && !_islandAwake) return;
        _lastInteractionUtc = DateTime.UtcNow;

        if (part == "compact_play") { if (OnPlayPause != null) OnPlayPause(); return; }
        if (part == "compact_next") { if (OnNext != null) OnNext(); return; }

        if (FloatingMiniMode && (part == "pill" || (part == "title" && _expandT >= 0.45f)))
        {
            _draggingWindow = true;
            _winDragMoved = false;
            _winDragStartMouse = Control.MousePosition;
            _winDragStartLoc = Location;
            Capture = true;
            return;
        }

        if (part == "seek")
        {
            _draggingSeek = true;
            _dragFrac = Math.Max(0.0, Math.Min(1.0, (lp.X - _rcSeek.X) / Math.Max(1f, _rcSeek.Width)));
            Capture = true;
            RenderFrame();
            return;
        }
        if (part == "vol")
        {
            _draggingVol = true;
            _dragVolFrac = CalcVertVolFrac(e.Y);
            if (OnSetVolume != null) OnSetVolume((int)Math.Round(_dragVolFrac * 100.0));
            Capture = true;
            RenderFrame();
            return;
        }
        if (_expandT < 0.45f && part == "pill")
        {
            _expandedWanted = true;
            _dirty = true;
            EnsureAnimSubscribed();
            return;
        }
        if (part == "lyrics_panel" && LyricsLines != null && LyricsLines.Count > 0)
        {
            _draggingLyrics = true;
            _lyricDragStartY = lp.Y;
            _lyricDragStartOff = _lyricUserOffset;
            _lyricDragMoved = false;
            Capture = true;
            return;
        }
        if (part == "play") { if (OnPlayPause != null) OnPlayPause(); }
        else if (part == "next") { if (OnNext != null) OnNext(); }
        else if (part == "prev") { if (OnPrev != null) OnPrev(); }
        else if (part == "like") { if (OnToggleLike != null) OnToggleLike(); }
        else if (part == "repeat") { if (OnCycleRepeat != null) OnCycleRepeat(); }
        else if (part == "lyrics") { if (OnToggleLyrics != null) OnToggleLyrics(); }
        else if (part == "lock")
        {
            MouseLocked = !MouseLocked;
            ApplyMouseLockStyle();
            if (OnToggleMouseLock != null) OnToggleMouseLock(MouseLocked);
        }
        else if (part == "vol_btn") { if (OnToggleMute != null) OnToggleMute(); }
        else if (part == "art" || part == "title") { if (OnRestoreApp != null) OnRestoreApp(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Point lp = ToLogical(e.Location);
        if (_islandAwake) _lastInteractionUtc = DateTime.UtcNow;

        if (_draggingWindow)
        {
            _draggingWindow = false;
            Capture = false;
            if (_winDragMoved)
            {
                try
                {
                    Screen scr = Screen.FromPoint(Control.MousePosition);
                    Rectangle wa = scr.WorkingArea;
                    int x = Left;
                    int y = Top;
                    int snap = 22;
                    int minX = wa.Left;
                    int maxX = wa.Right - PhysW;
                    int minY = wa.Top;
                    int maxY = wa.Bottom - PhysH;
                    if (Math.Abs(x - minX) <= snap) x = minX;
                    else if (Math.Abs(x - maxX) <= snap) x = maxX;
                    if (Math.Abs(y - minY) <= snap) y = minY;
                    else if (Math.Abs(y - maxY) <= snap) y = maxY;
                    x = Math.Max(minX, Math.Min(maxX, x));
                    y = Math.Max(minY, Math.Min(maxY, y));
                    Location = new Point(x, y);
                    FloatingXFrac = maxX > minX ? (float)(x - minX) / (maxX - minX) : 0.5f;
                    FloatingYFrac = maxY > minY ? (float)(y - minY) / (maxY - minY) : 0.04f;
                    if (OnFloatingPositionSaved != null) OnFloatingPositionSaved(FloatingXFrac, FloatingYFrac);
                }
                catch { }
            }
            else if (OnRestoreApp != null)
            {
                // Quick click on empty area of Floating MiniPlayer opens the main window.
                OnRestoreApp();
            }
            Cursor = AppCursors.Default;
            return;
        }

        if (_draggingSeek)
        {
            _draggingSeek = false;
            Capture = false;
            double f = Math.Max(0.0, Math.Min(1.0, (lp.X - _rcSeek.X) / Math.Max(1f, _rcSeek.Width)));
            Progress = f;
            _seekHoldFrac = f;
            _seekHoldUntilUtc = DateTime.UtcNow.AddMilliseconds(650);
            if (OnSeekFraction != null) OnSeekFraction(f);
            _dirty = true;
            RenderFrame();
        }
        if (_draggingVol)
        {
            _draggingVol = false;
            Capture = false;
            double vf = CalcVertVolFrac(e.Y);
            if (OnSetVolume != null) OnSetVolume((int)Math.Round(vf * 100.0));
        }
        if (_draggingLyrics)
        {
            _draggingLyrics = false;
            Capture = false;
            _lyricManualUntil = DateTime.Now.AddSeconds(4);
            if (!_lyricDragMoved && LyricsSynced && LyricsLines != null)
            {
                for (int i = 0; i < _lyricHits.Count; i++)
                {
                    if (_lyricHits[i].Value.Contains(lp))
                    {
                        int idx = _lyricHits[i].Key;
                        if (idx >= 0 && idx < LyricsLines.Count && LyricsLines[idx].T >= 0 && OnSeekSeconds != null)
                        {
                            _lyricUserOffset = 0f;
                            _lyricManualUntil = DateTime.MinValue;
                            OnSeekSeconds(LyricsLines[idx].T);
                        }
                        break;
                    }
                }
            }
            _dirty = true;
            RenderFrame();
        }
        bool insidePopup = _volPopT > 0.1f && _rcVolPopup.Contains(lp);
        if (!_draggingSeek && !_draggingVol && !_draggingLyrics && !_rcPill.Contains(lp) && !insidePopup)
        {
            _hovered = false;
            _volHovered = false;
            _hoverLeaveUtc = DateTime.UtcNow;
            _volHoverLeaveUtc = DateTime.UtcNow;
            _dirty = true;
            EnsureAnimSubscribed();
        }
    }
}
