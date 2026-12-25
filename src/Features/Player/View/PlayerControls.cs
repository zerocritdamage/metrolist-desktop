using System;
using System.Drawing;

// 1:1 port of ui/components/PlayerControls.kt & ui/player/PlayerBottomControls.kt
partial class PlayerView
{
    void DrawOutlinedActionBtn(Graphics g, RectangleF r, IK icon, int btnIndex, bool active, bool hot, int posKind)
    {
        if (r.Width <= 1f || r.Height <= 1f) return;
        Color acc = AccentCol();
        Color sec = SecContCol();
        float actF = (btnIndex >= 0 && btnIndex < botActAnim.Length) ? Math.Max(0f, Math.Min(1f, botActAnim[btnIndex])) : (active ? 1f : 0f);
        float hovF = (btnIndex >= 0 && btnIndex < botHoverAnim.Length) ? Math.Max(0f, Math.Min(1f, botHoverAnim[btnIndex])) : (hot ? 1f : 0f);
        float pressF = (btnIndex >= 0 && btnIndex < botPressAnim.Length) ? Math.Max(0f, Math.Min(1f, botPressAnim[btnIndex])) : 0f;

        Color inactFill = Theme.LightMode ? sec : Util.Lerp(BgCol(), sec, 0.50);
        Color fill = Util.Lerp(inactFill, acc, actF);
        Color fg = Util.Lerp(OnSecCol(), OnAccentCol(), actF);

        float halfH = r.Height * 0.5f;
        float rL = (btnIndex >= 0 && btnIndex < botCornerL.Length) ? Math.Max(2f, Math.Min(halfH, botCornerL[btnIndex])) : (posKind == 0 ? halfH : Dimensions.DpF(8f));
        float rR = (btnIndex >= 0 && btnIndex < botCornerR.Length) ? Math.Max(2f, Math.Min(halfH, botCornerR[btnIndex])) : (posKind == 2 ? halfH : Dimensions.DpF(8f));
        bool ephemeralIcon = actF > 0.01f && actF < 0.99f;
        bool prevEph = MaterialIcons.EphemeralColorPass;
        if (ephemeralIcon) MaterialIcons.EphemeralColorPass = true;
        try
        {
            M3Buttons.DrawConnectedSegment(g, r, rL, rR, fill, fg, hovF, pressF, true, icon, false, Dimensions.DpF(21f), null, null);
        }
        finally
        {
            if (ephemeralIcon) MaterialIcons.EphemeralColorPass = prevEph;
        }
    }

    void DrawTransportRow(Graphics g, Color acc, Color onAcc)
    {
        Color sec = SecContCol();
        Color sideBase = Theme.LightMode ? sec : Util.Lerp(BgCol(), sec, 0.55);
        Color sideIconCol = OnSecCol();
        int sideRad = prevCircleRect.Height / 2;
        float sideIco = Dimensions.DpF(24f);
        M3Buttons.DrawIconButton(g, prevCircleRect, IK.Prev, false, sideBase, sideIconCol, Color.Transparent, sideRad, hoverBtn == 16 ? 1f : 0f, 0f, true, sideIco);

        int playRad = Math.Max(Dimensions.Dp(14), Math.Min(playPillRect.Height / 2, (int)Math.Round(playCornerAnim)));
        string playLabel = IsPlaying ? "Pause" : "Play";
        M3Buttons.DrawButton(g, playPillRect, playLabel, PlayPillFont, IsPlaying ? IK.Pause : IK.Play, false,
            acc, onAcc, Color.Transparent, playRad, Dimensions.DpF(26f), hoverBtn == 17 ? 1f : 0f, 0f, true, false);

        M3Buttons.DrawIconButton(g, nextCircleRect, IK.Next, false, sideBase, sideIconCol, Color.Transparent, sideRad, hoverBtn == 18 ? 1f : 0f, 0f, true, sideIco);
    }

    void DrawBottomControlsRow(Graphics g, Color sec, Color onSec)
    {
        DrawOutlinedActionBtn(g, botRectsF[0], IK.Queue, 0, false, hoverBotIdx == 0, 0);
        DrawQueueVoteDotIfNeeded(g, botRectsF[0]);
        DrawOutlinedActionBtn(g, botRectsF[1], IK.Bedtime, 1, !string.IsNullOrEmpty(SleepTimerLabel), hoverBotIdx == 1, 1);
        DrawOutlinedActionBtn(g, botRectsF[2], IK.Shuffle, 2, ShuffleOn, hoverBotIdx == 2, 1);
        DrawOutlinedActionBtn(g, botRectsF[3], IK.Lyrics, 3, ShowInlineLyrics, hoverBotIdx == 3, 1);
        DrawOutlinedActionBtn(g, botRectsF[4], RepeatMode == 2 ? IK.RepeatOne : IK.Repeat, 4, RepeatMode != 0, hoverBotIdx == 4, 2);

        Color moreBase = Theme.LightMode ? sec : Util.Lerp(BgCol(), sec, 0.50);
        M3Buttons.DrawIconButton(g, moreCircleRect, IK.More, false, moreBase, onSec, Color.Transparent,
            moreCircleRect.Height * 0.5f, hoverBtn == 14 ? 1f : 0f, 0f, true, Dimensions.DpF(21f));
    }

    void DrawQueueVoteDotIfNeeded(Graphics g, RectangleF btnRect)
    {
        if (btnRect.IsEmpty) return;
        if (!ListenTogetherService.IsConnected || !ListenTogetherService.EffectiveSongVotingEnabled)
            return;
        if (ListenTogetherService.GetPendingVoteCount() == 0) return;

        float dotSz = Dimensions.DpF(7.5f);
        RectangleF dotR = new RectangleF(btnRect.Right - dotSz - Dimensions.DpF(5f), btnRect.Y + Dimensions.DpF(5f), dotSz, dotSz);
        using (Pen halo = new Pen(BgCol(), 1.5f))
        using (SolidBrush db = new SolidBrush(Theme.Accent))
        {
            g.DrawEllipse(halo, dotR);
            g.FillEllipse(db, dotR);
        }
    }
}
