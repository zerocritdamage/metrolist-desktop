using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;

// Modal and overlay mouse input handlers for PlayerView
partial class PlayerView
{
    bool HandleOverlayMouseMove(MouseEventArgs e)
    {
        if (overlayMode == 5)
        {
            if (lyrSheetDrag.Move(this, "sheet", e, ref sheetAnim, delegate { hoverModalBtn = -1; }, delegate { Invalidate(); }))
                return true;
            int hm = -1;
            if (lyrTileEditRect.Contains(e.Location)) hm = 1;
            else if (lyrTileRefetchRect.Contains(e.Location)) hm = 2;
            else if (lyrTileSourcesRect.Contains(e.Location)) hm = 3;
            else if (lyrTileCopyRect.Contains(e.Location)) hm = 4;
            else if (lyrSwTranslateRect.Contains(e.Location)) hm = 5;
            else if (lyrSwRomanizeRect.Contains(e.Location)) hm = 6;
            else if (lyrOffsetRowRect.Contains(e.Location)) hm = 7;
            else if (lyricsSourcesOpen)
            {
                if (lyrSearchBtnRect.Contains(e.Location)) hm = 19;
                else
                {
                    for (int i = 0; i < lyrSourceOptRects.Length; i++)
                        if (lyrSourceOptRects[i].Contains(e.Location)) { hm = 20 + i; break; }
                }
            }
            if (hm != hoverModalBtn) { hoverModalBtn = hm; Invalidate(); }
            bool overHeader = sheetRect.Contains(e.Location) && e.Y < lyrTileEditRect.Top;
            Cursor = (hm > 0 || !sheetRect.Contains(e.Location)) ? AppCursors.Hand
                : (overHeader ? AppCursors.Grab : AppCursors.Default);
            return true;
        }
        if (overlayMode == 7)
        {
            int hm = -1;
            if (lyrSrchTitleClrRect.Contains(e.Location)) hm = 1;
            else if (lyrSrchArtistClrRect.Contains(e.Location)) hm = 2;
            else if (lyrSrchCancelRect.Contains(e.Location)) hm = 3;
            else if (lyrSrchGoRect.Contains(e.Location)) hm = 4;
            if (hm != hoverModalBtn) { hoverModalBtn = hm; Invalidate(); }
            bool overInput = lyrSrchTitleBoxRect.Contains(e.Location) || lyrSrchArtistBoxRect.Contains(e.Location);
            Cursor = hm > 0 ? AppCursors.Hand : (overInput ? AppCursors.IBeam : AppCursors.Default);
            return true;
        }
        if (overlayMode == 8)
        {
            UpdateInAppProviderHover(e.Location);
            return true;
        }
        return false;
    }

    bool HandleOverlayMouseDown(MouseEventArgs e)
    {
        // 5. Lyrics Options Sheet
        if (overlayMode == 5)
        {
            if (!sheetRect.Contains(e.Location)) { CloseOverlay(); return true; }
            int lyrSheetH = Math.Max(120, sheetRect.Height - Dimensions.Dp(24));
            if (e.Y < lyrTileEditRect.Top)
            {
                hoverModalBtn = -1;
                lyrSheetDrag.Start(this, "sheet", e.Y, sheetAnim, lyrSheetH, true);
                return true;
            }
            if (lyrTileEditRect.Contains(e.Location))
            {
                CloseOverlay();
                Capture = false;
                if (LyricsEditRequested != null) BeginInvoke(LyricsEditRequested);
                return true;
            }
            if (lyrTileRefetchRect.Contains(e.Location))
            {
                CloseOverlay();
                Capture = false;
                if (LyricsRefetchRequested != null) BeginInvoke(LyricsRefetchRequested);
                return true;
            }
            if (lyrTileSourcesRect.Contains(e.Location))
            {
                Capture = false;
                OpenInAppLyricsSearchModal();
                return true;
            }
            if (lyrTileCopyRect.Contains(e.Location))
            {
                if (Lines != null && Lines.Count > 0)
                {
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    foreach (LyricLine ln in Lines) sb.AppendLine(ln.Text);
                    try { Clipboard.SetText(sb.ToString()); } catch { }
                    copiedFeedback = "Lyrics copied";
                    copiedFeedbackUntil = DateTime.Now.AddSeconds(1.8);
                    Invalidate();
                }
                return true;
            }
            if (lyricsSourcesOpen)
            {
                if (lyrSearchBtnRect.Contains(e.Location))
                {
                    OpenInAppLyricsSearchModal();
                    return true;
                }
                for (int i = 0; i < lyrSourceOptRects.Length; i++)
                {
                    if (lyrSourceOptRects[i].Contains(e.Location))
                    {
                        lyricsSourcesOpen = false;
                        if (LyricsSourceSelected != null) LyricsSourceSelected(LyrSourceIds[i]);
                        Invalidate();
                        return true;
                    }
                }
            }
            if (lyrSwTranslateRect.Contains(e.Location))
            {
                if (TranslateToggled != null) TranslateToggled();
                Invalidate();
                return true;
            }
            if (lyrSwRomanizeRect.Contains(e.Location))
            {
                ShowRomanization = !ShowRomanization;
                if (RomanizationToggled != null) RomanizationToggled(ShowRomanization);
                ver++;
                Invalidate();
                return true;
            }
            if (lyrOffsetRowRect.Contains(e.Location))
            {
                CloseOverlay();
                ShowInlineLyrics = true;
                showOffsetEditor = true;
                Invalidate();
                return true;
            }
            lyrSheetDrag.Start(this, "sheet", e.Y, sheetAnim, lyrSheetH, false);
            return true;
        }

        if (showOffsetEditor && offEditorCardRect.Contains(e.Location))
        {
            if (offDoneBtnRect.Contains(e.Location))
            {
                showOffsetEditor = false;
                Invalidate();
                return true;
            }
            if (offResetBtnRect.Contains(e.Location))
            {
                LyricsOffsetMs = 0;
                if (LyricsOffsetChanged != null) LyricsOffsetChanged(0);
                Invalidate();
                return true;
            }
            if (offMinus50Rect.Contains(e.Location))
            {
                LyricsOffsetMs = Math.Max(-10000, LyricsOffsetMs - 50);
                if (LyricsOffsetChanged != null) LyricsOffsetChanged(LyricsOffsetMs);
                Invalidate();
                return true;
            }
            if (offPlus50Rect.Contains(e.Location))
            {
                LyricsOffsetMs = Math.Min(10000, LyricsOffsetMs + 50);
                if (LyricsOffsetChanged != null) LyricsOffsetChanged(LyricsOffsetMs);
                Invalidate();
                return true;
            }
            if (offSliderRect.Contains(e.Location))
            {
                draggingOffsetSlider = true;
                Capture = true;
                float frac = Math.Max(0f, Math.Min(1f, (e.X - offSliderRect.X) / (float)Math.Max(1, offSliderRect.Width)));
                int snapped = (int)Math.Round((-3000 + frac * 6000) / 50.0) * 50;
                LyricsOffsetMs = Math.Max(-3000, Math.Min(3000, snapped));
                if (LyricsOffsetChanged != null) LyricsOffsetChanged(LyricsOffsetMs);
                Invalidate();
                return true;
            }
            return true;
        }

        // 7. In-app Search lyrics Modal
        if (overlayMode == 7)
        {
            if (!modalCardRect.Contains(e.Location) || lyrSrchCancelRect.Contains(e.Location))
            {
                CloseOverlay();
                return true;
            }
            if (lyrSrchTitleClrRect.Contains(e.Location) && tbLyrSearchTitle != null)
            {
                tbLyrSearchTitle.Text = "";
                tbLyrSearchTitle.Focus();
                Invalidate();
                return true;
            }
            if (lyrSrchArtistClrRect.Contains(e.Location) && tbLyrSearchArtist != null)
            {
                tbLyrSearchArtist.Text = "";
                tbLyrSearchArtist.Focus();
                Invalidate();
                return true;
            }
            if (lyrSrchGoRect.Contains(e.Location))
            {
                SubmitInAppLyricsSearch();
                return true;
            }
            if (lyrSrchTitleBoxRect.Contains(e.Location) && tbLyrSearchTitle != null)
            {
                tbLyrSearchTitle.Focus();
                return true;
            }
            if (lyrSrchArtistBoxRect.Contains(e.Location) && tbLyrSearchArtist != null)
            {
                tbLyrSearchArtist.Focus();
                return true;
            }
            return true;
        }

        // 8. In-app Choose the lyrics provider Modal
        if (overlayMode == 8)
        {
            HandleInAppProviderClick(e.Location);
            return true;
        }
        return false;
    }

    bool EndLyricsSheetDrag()
    {
        return lyrSheetDrag.End(this, "sheet", ref sheetAnim,
            delegate(float v) { sheetAnim = v; },
            CloseOverlay,
            delegate { sheetAnim = 1f; Invalidate(); });
    }

    bool HandleOverlayMouseUp(MouseEventArgs e)
    {
        if (overlayMode == 5)
        {
            EndLyricsSheetDrag();
            return true;
        }
        return false;
    }
}
