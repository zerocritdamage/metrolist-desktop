using System;
using System.Drawing;
using System.Windows.Forms;

sealed partial class DynamicIslandForm
{
    static bool StepSpring(ref float val, ref float vel, float target, float stiffness, float damping, float dt)
    {
        if (Math.Abs(target - val) <= 0.0012f && Math.Abs(vel) <= 0.004f)
        {
            if (val != target) { val = target; vel = 0f; return true; }
            vel = 0f;
            return false;
        }
        int steps = dt > 0.018f ? 2 : 1;
        float subDt = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            float acc = (target - val) * stiffness - vel * damping;
            vel += acc * subDt;
            val += vel * subDt;
        }
        return true;
    }

    bool OnAnimTick(float dt)
    {
        if (_resourcesDisposed || IsDisposed)
        {
            StopAnimSubscription();
            return false;
        }
        if (!Visible && !_wantVisible)
        {
            StopAnimSubscription();
            return false;
        }
        if (dt <= 0f) dt = 0.008f;
        if (dt > 0.05f) dt = 0.05f;

        bool moved = _dirty;
        _dirty = false;
        bool needHigh = false;

        if (_wantVisible)
        {
            if (_showT < 1f)
            {
                _showT = Math.Min(1f, _showT + (1.25f - _showT) * Math.Min(1f, dt * 14f));
                moved = true;
                needHigh = true;
            }
        }
        else
        {
            _showT = Math.Max(0f, _showT - dt * 13f);
            moved = true;
            needHigh = true;
            if (_showT <= 0.01f)
            {
                _showT = 0f;
                StopAnimSubscription();
                Hide();
                ReleaseTransientBitmaps();
                return false;
            }
        }

        DateTime nowUtc = DateTime.UtcNow;

        // Floating MiniPlayer stays visible (never hides into a top-edge droplet).
        if (FloatingMiniMode)
        {
            _islandAwake = true;
            _dropletWanted = false;
            _dropletLeaveUtc = DateTime.MinValue;
            _dropletT = 0f;
            _dropletVel = 0f;
            _awakeT = 1f;
            _awakeVel = 0f;
        }
        else if (_wantVisible && !_islandAwake && !MouseLocked)
        {
            int tick = Environment.TickCount;
            if (_lastDormantPollTick == 0 || unchecked(tick - _lastDormantPollTick) >= 22)
            {
                _lastDormantPollTick = tick;
                bool triggerHit = false;
                try
                {
                    Point curScr = Control.MousePosition;
                    float sc = IslandScale;
                    int midX = Left + PhysW / 2;
                    int zoneHalf = (int)Math.Round(72f * sc);
                    int topOff = (int)Math.Round(2f * sc);
                    int botOff = (int)Math.Round(16f * sc);
                    bool inTopZone = Math.Abs(curScr.X - midX) <= zoneHalf && curScr.Y >= Top - topOff && curScr.Y <= Top + botOff;
                    PointF localCur = new PointF((curScr.X - Left) / sc, (curScr.Y - Top) / sc);
                    bool inDroplet = _dropletT > 0.08f && RectangleF.Inflate(_rcDroplet, 12f, 10f).Contains(localCur);
                    triggerHit = inTopZone || inDroplet;
                }
                catch { }

                if (triggerHit)
                {
                    _dropletWanted = true;
                    _dropletLeaveUtc = DateTime.MinValue;
                }
                else if (_dropletWanted)
                {
                    if (_dropletLeaveUtc == DateTime.MinValue) _dropletLeaveUtc = nowUtc;
                    else if ((nowUtc - _dropletLeaveUtc).TotalMilliseconds >= 220.0) _dropletWanted = false;
                }
            }
        }
        else
        {
            _dropletWanted = false;
            _dropletLeaveUtc = DateTime.MinValue;
        }

        if (!FloatingMiniMode)
        {
            float dropTarget = (_wantVisible && !_islandAwake && _dropletWanted) ? 1f : 0f;
            if (StepSpring(ref _dropletT, ref _dropletVel, dropTarget, 420f, 28f, dt))
            {
                moved = true;
                needHigh = true;
            }

            if (_islandAwake)
            {
                if (_hovered || _draggingSeek || _draggingVol || _draggingLyrics || _volHovered || _draggingWindow)
                    _lastInteractionUtc = nowUtc;
                else if ((nowUtc - _lastInteractionUtc).TotalSeconds >= IdleToDropletSeconds)
                {
                    _islandAwake = false;
                    _expandedWanted = false;
                    _volWanted = false;
                    _hovered = false;
                    _volHovered = false;
                    _hoverPart = "";
                    _dropletWanted = false;
                    _dropletLeaveUtc = DateTime.MinValue;
                    moved = true;
                }
            }

            float awakeTarget = (_wantVisible && _islandAwake) ? 1f : 0f;
            if (StepSpring(ref _awakeT, ref _awakeVel, awakeTarget, 390f, 27f, dt))
            {
                moved = true;
                needHigh = true;
            }
        }

        bool isDormant = !FloatingMiniMode && _wantVisible && !_islandAwake && !_dropletWanted && _awakeT <= 0.002f && _dropletT <= 0.002f;
        if (isDormant)
        {
            if (!_lastFrameBlank) RenderFrame();
            return true;
        }

        if (MouseLocked || !_islandAwake)
        {
            _expandedWanted = false;
            _hovered = false;
            _volWanted = false;
            _volHovered = false;
        }
        else if (_draggingSeek || _draggingVol || _volWanted)
        {
            _expandedWanted = true;
        }
        else if (_draggingWindow)
        {
            _expandedWanted = false;
        }
        else if (_hovered)
        {
            if (!_expandedWanted && (nowUtc - _hoverEnterUtc).TotalMilliseconds >= 20.0)
                _expandedWanted = true;
        }
        else
        {
            if (_expandedWanted && (nowUtc - _hoverLeaveUtc).TotalMilliseconds >= 200.0)
                _expandedWanted = false;
        }

        if (MouseLocked || !_wantVisible || !_expandedWanted)
        {
            _volWanted = false;
            _volHovered = false;
        }
        else if (_draggingVol)
        {
            _volWanted = true;
        }
        else if (_volHovered)
        {
            if (!_volWanted && (nowUtc - _volHoverEnterUtc).TotalMilliseconds >= 20.0)
                _volWanted = true;
        }
        else
        {
            if (_volWanted && (nowUtc - _volHoverLeaveUtc).TotalMilliseconds >= 200.0)
                _volWanted = false;
        }

        float target = _expandedWanted ? 1f : 0f;
        if (StepSpring(ref _expandT, ref _expandVel, target, 410f, 27f, dt))
        {
            moved = true;
            needHigh = true;
        }

        float volTarget = _volWanted ? 1f : 0f;
        if (StepSpring(ref _volPopT, ref _volPopVel, volTarget, 420f, 28f, dt))
        {
            moved = true;
            needHigh = true;
        }

        float lyrTarget = (ShowLyrics && _expandedWanted) ? 1f : (ShowLyrics ? 1f : 0f);
        if (StepSpring(ref _lyricsAnimT, ref _lyricsVel, lyrTarget, 370f, 26f, dt))
        {
            moved = true;
            needHigh = true;
        }

        if (!ReferenceEquals(_animForLines, LyricsLines))
        {
            _animForLines = LyricsLines;
            _layoutForLines = null;
            _islandWordCache.Clear();
            _lyricCurIdx = -1;
            _exitWordLineIdx = -1;
            _exitWordUntil = DateTime.MinValue;
            _gapAnimAfterIdx = -2;
            _gapAnimOpen = 0f;
            _lyricScrollY = 0f;
            _lyricScrollVel = 0f;
            _lyricUserOffset = 0f;
            _lyricScaleAnim = new float[0];
            _lyricAlphaAnim = new float[0];
            _lyricStaggerY = new float[0];
            UpdateIslandMultiSinger();
            _layoutCount = -1;
            moved = true;
        }

        double nowAdj = SmoothLyricPos() + (LyricsOffsetMs / 1000.0);

        bool manualHold = _draggingLyrics || (DateTime.Now <= _lyricManualUntil && Math.Abs(_lyricUserOffset) > 0.5f);
        if (!manualHold)
        {
            int nc = -1;
            if (LyricsSynced && LyricsLines != null && LyricsLines.Count > 0)
            {
                double adj = PositionSec + 0.12 + (LyricsOffsetMs / 1000.0);
                for (int i = 0; i < LyricsLines.Count; i++)
                {
                    if (LyricsLines[i].T <= adj) nc = i;
                    else break;
                }
            }
            if (nc != _lyricCurIdx)
            {
                int prevCur = _lyricCurIdx;
                if (prevCur >= 0 && LyricsLines != null && prevCur < LyricsLines.Count &&
                    LyricsLines[prevCur].Words != null && LyricsLines[prevCur].Words.Count > 0)
                {
                    _exitWordLineIdx = prevCur;
                    _exitWordStartAdj = PositionSec + (LyricsOffsetMs / 1000.0);
                    _exitWordUntil = DateTime.Now.AddMilliseconds(250);
                }
                _lyricCurIdx = nc;
                if (nc >= 0 && prevCur >= 0 && LyricsLines != null && _lyricStaggerY.Length == LyricsLines.Count && DateTime.Now > _lyricManualUntil)
                {
                    float jumpPx = (nc < _lyricTs.Length && prevCur < _lyricTs.Length) ? Math.Abs(_lyricTs[nc] - _lyricTs[prevCur]) : 28f;
                    float baseStep = Math.Max(4f, Math.Min(10f, jumpPx * 0.24f));
                    int dir = nc > prevCur ? 1 : -1;
                    for (int i = 0; i < LyricsLines.Count; i++)
                    {
                        int d = i - nc;
                        if (dir > 0 && d > 0 && d <= 8)
                        {
                            float staggerPx = Math.Min(26f, d * baseStep);
                            _lyricStaggerY[i] = Math.Max(-26f, Math.Min(26f, _lyricStaggerY[i] + staggerPx));
                        }
                        else if (dir < 0 && d < 0 && d >= -8)
                        {
                            float staggerPx = Math.Max(-26f, d * baseStep);
                            _lyricStaggerY[i] = Math.Max(-26f, Math.Min(26f, _lyricStaggerY[i] + staggerPx));
                        }
                    }
                }
                moved = true;
            }
        }

        bool wordExitActive = _exitWordLineIdx >= 0 && DateTime.Now < _exitWordUntil;
        if (!wordExitActive && _exitWordLineIdx >= 0) _exitWordLineIdx = -1;

        int gAfter;
        double gStart, gEnd, gNext;
        bool inGap = TryGetActiveIntervalGap(nowAdj, out gAfter, out gStart, out gEnd, out gNext);
        if (_expandT > 0.35f && _lyricsAnimT > 0.1f && LyricsLines != null && LyricsLines.Count > 0)
        {
            int nLines = LyricsLines.Count;
            float targetGapOpen = (inGap && nowAdj < gNext - 0.12) ? 1f : 0f;
            if (inGap) _gapAnimAfterIdx = gAfter;
            float gapRate = 1f - (float)Math.Exp(-dt * 11.5f);
            if (Math.Abs(_gapAnimOpen - targetGapOpen) > 0.003f)
            {
                _gapAnimOpen += (targetGapOpen - _gapAnimOpen) * gapRate;
                moved = true;
                needHigh = true;
            }
            else _gapAnimOpen = targetGapOpen;
            if (_gapAnimOpen <= 0.003f && !inGap)
            {
                _gapAnimOpen = 0f;
                _gapAnimAfterIdx = -2;
            }

            if (_lyricScaleAnim.Length != nLines || _lyricAlphaAnim.Length != nLines || _lyricStaggerY.Length != nLines)
            {
                _lyricScaleAnim = new float[nLines];
                _lyricAlphaAnim = new float[nLines];
                _lyricStaggerY = new float[nLines];
                for (int i = 0; i < nLines; i++)
                {
                    bool initAct = LyricsSynced && !inGap && i == _lyricCurIdx;
                    int initDist = (LyricsSynced && _lyricCurIdx >= 0) ? Math.Abs(i - _lyricCurIdx) : 0;
                    _lyricScaleAnim[i] = LyricsSynced ? (initAct ? 1.0f : (initDist <= 1 ? 0.95f : 0.90f)) : 1.0f;
                    _lyricAlphaAnim[i] = LyricsSynced ? (initAct ? 1.0f : (initDist <= 1 ? 0.68f : 0.52f)) : 1.0f;
                }
            }
            float lerpRate = 1f - (float)Math.Exp(-dt * 12.5f);
            float alphaInRate = 1f - (float)Math.Exp(-dt * 13.0f);
            float alphaOutRate = 1f - (float)Math.Exp(-dt * 6.0f);
            for (int i = 0; i < nLines; i++)
            {
                bool act = LyricsSynced && !inGap && i == _lyricCurIdx;
                int dist = (LyricsSynced && _lyricCurIdx >= 0) ? Math.Abs(i - _lyricCurIdx) : 0;
                float tScale = (!LyricsSynced || DateTime.Now <= _lyricManualUntil) ? 1.0f
                    : (act ? 1.0f : (dist <= 1 ? 0.95f : 0.90f));
                float tAlpha = !LyricsSynced ? 1.0f : (act ? 1.0f : (dist <= 1 ? 0.68f : 0.52f));

                if (Math.Abs(_lyricScaleAnim[i] - tScale) > 0.002f)
                {
                    _lyricScaleAnim[i] += (tScale - _lyricScaleAnim[i]) * lerpRate;
                    moved = true;
                    needHigh = true;
                }
                else _lyricScaleAnim[i] = tScale;

                if (Math.Abs(_lyricAlphaAnim[i] - tAlpha) > 0.004f)
                {
                    float aRate = tAlpha < _lyricAlphaAnim[i] ? alphaOutRate : alphaInRate;
                    _lyricAlphaAnim[i] += (tAlpha - _lyricAlphaAnim[i]) * aRate;
                    moved = true;
                    needHigh = true;
                }
                else _lyricAlphaAnim[i] = tAlpha;

                if (Math.Abs(_lyricStaggerY[i]) > 0.15f)
                {
                    float stRate = 1f - (float)Math.Exp(-dt * Math.Max(5.0f, 13.0f - Math.Min(8, dist) * 0.9f));
                    _lyricStaggerY[i] -= _lyricStaggerY[i] * stRate;
                    if (Math.Abs(_lyricStaggerY[i]) <= 0.15f) _lyricStaggerY[i] = 0f;
                    moved = true;
                    needHigh = true;
                }
                else _lyricStaggerY[i] = 0f;
            }

            if (LyricsSynced && _lyricTs.Length == LyricsLines.Count && !_draggingLyrics && DateTime.Now > _lyricManualUntil)
            {
                if (Math.Abs(_lyricUserOffset) > 0.05f)
                {
                    _lyricUserOffset *= (float)Math.Exp(-dt * 10f);
                    if (Math.Abs(_lyricUserOffset) < 0.4f) _lyricUserOffset = 0f;
                    moved = true;
                    needHigh = true;
                }
                float lTarget = TargetLyricScrollY();
                double springF = 12.5 * 12.5 * (lTarget - _lyricScrollY) - 2.0 * 0.82 * 12.5 * _lyricScrollVel;
                _lyricScrollVel += (float)(springF * dt);
                _lyricScrollY += _lyricScrollVel * dt;
                if (Math.Abs(lTarget - _lyricScrollY) > 0.2f || Math.Abs(_lyricScrollVel) > 0.2f)
                {
                    moved = true;
                    needHigh = true;
                }
                else
                {
                    _lyricScrollY = lTarget;
                    _lyricScrollVel = 0f;
                }
            }
        }
        else if (_gapAnimOpen > 0f)
        {
            if (LyricsLines == null || LyricsLines.Count == 0 || !inGap)
            {
                _gapAnimOpen = 0f;
                _gapAnimAfterIdx = -2;
            }
            else if (inGap)
            {
                _gapAnimOpen = (nowAdj < gNext - 0.12) ? 1f : 0f;
                _gapAnimAfterIdx = gAfter;
            }
        }

        if (IsPlaying && _islandAwake && _awakeT > 0.05f)
        {
            bool sliderWave = _expandT > 0.35f && Theme.SliderStyle == 1;
            if (sliderWave)
            {
                _waveSec += dt;
                moved = true;
            }
            if (Theme.UiEnhancements && !FloatingMiniMode && _expandT < 0.98f)
            {
                _cookieAngle = (_cookieAngle + dt * 26f) % 360f;
                moved = true;
            }
        }

        bool volFlashActive = DateTime.UtcNow < _compactVolFlashUntil;
        if (volFlashActive) moved = true;

        bool lyricsLoading = ShowLyrics && _lyricsAnimT > 0.05f && (LyricsLines == null || LyricsLines.Count == 0) &&
                             ((LyricsStatus ?? "Looking").IndexOf("Looking", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              (LyricsStatus ?? "").IndexOf("Loading", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              (LyricsStatus ?? "").IndexOf("Searching", StringComparison.OrdinalIgnoreCase) >= 0);
        bool activeWordOrGap = _expandT > 0.35f && _lyricsAnimT > 0.1f && ShowLyrics && LyricsSynced &&
                               (wordExitActive || (IsPlaying && (_hasActiveWordSyncedLine() || inGap || _gapAnimOpen > 0.005f)));
        if (lyricsLoading || activeWordOrGap)
        {
            moved = true;
            needHigh = true;
        }

        string sig = TrackTitle + "|" + IsLiked + "|" + RepeatMode + "|" + ShowLyrics + "|" + ShowRomanization + "|" +
                     LyricsOffsetMs + "|" + MouseLocked + "|" + FloatingMiniMode + "|" + VolumePct + "|" + Muted + "|" +
                     TimeCur + "|" + EffectiveProgress().ToString("0.000") + "|" + volFlashActive + "|" +
                     (LyricsLines != null ? LyricsLines.Count : -1) + "|" + LyricsStatus + "|" + _lyricVer + "|" +
                     Theme.SliderStyle + "|" +
                     Theme.LyricsAnimationStyle + "|" + Theme.LyricsTextPosition + "|" + Theme.LyricsFollowSinger + "|" +
                     Theme.Bg.ToArgb() + "|" + Theme.Surface.ToArgb() + "|" + Theme.Container.ToArgb() + "|" +
                     Theme.Accent.ToArgb() + "|" + Theme.Text.ToArgb() + "|" + Theme.IslandBgColor.ToArgb();
        if (sig != _lastStateSig) { _lastStateSig = sig; moved = true; }

        if (_draggingSeek || _draggingVol || _draggingLyrics || _draggingWindow || needHigh)
            Anim.RequestHighRate();

        if (moved) RenderFrame();
        return true;
    }
}
