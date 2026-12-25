using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

// Player modal/sheet overlays (Lyrics Options)
partial class PlayerView
{
    // 5. Lyrics Options Sheet
    void DrawLyricsOptionsOverlay(Graphics g)
    {
        int alpha = (int)(165 * sheetAnim);
        using (SolidBrush dimB = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0)))
            g.FillRectangle(dimB, ClientRectangle);

        Color sheetBg = Theme.SheetBg();
        Color cardCol = SurfaceCol();
        Color cardHi = SurfaceHighCol();
        Color sec = SecContCol();
        Color onSec = OnSecCol();
        Color acc = AccentCol();
        Color txt = TextCol();
        Color muted = MutedCol();

        int targetH = Dimensions.Dp(352);
        targetH = Math.Min(Height - Dimensions.Dp(24), targetH);
        int curTop = Height - (int)(targetH * sheetAnim);
        sheetRect = new Rectangle(0, curTop, Width, targetH + Dimensions.Dp(24));
        M3BottomSheets.DrawSheet(g, new RectangleF(sheetRect.X, sheetRect.Y, sheetRect.Width, sheetRect.Height), true, true);

        int padX = Math.Max(Dimensions.Dp(16), (Width - Dimensions.Dp(460)) / 2);
        int availW = Width - padX * 2;
        int y = curTop + Dimensions.Dp(20);

        // Compact track header (52dp artwork matching Android LyricsMenu)
        int hdrArtSz = Dimensions.Dp(52);
        Rectangle hdrArt = new Rectangle(padX, y, hdrArtSz, hdrArtSz);
        Bitmap shArt = Art ?? ArtLoader.Placeholder(Title + Artist);
        Gfx.DrawRoundImage(g, shArt, hdrArt, Dimensions.Dp(8));
        Txt.Draw(g, Title, SheetItemTitleBold, txt, new RectangleF(hdrArt.Right + Dimensions.Dp(12), y + Dimensions.Dp(6), availW - hdrArtSz - Dimensions.Dp(24), Dimensions.Dp(22)), 0);
        Txt.Draw(g, Artist, SheetItemSubFont, muted, new RectangleF(hdrArt.Right + Dimensions.Dp(12), y + Dimensions.Dp(28), availW - hdrArtSz - Dimensions.Dp(24), Dimensions.Dp(18)), 0);
        if (!string.IsNullOrEmpty(copiedFeedback) && DateTime.Now < copiedFeedbackUntil)
            Txt.Draw(g, copiedFeedback, Theme.SmallBold, acc, new RectangleF(padX + availW - Dimensions.Dp(110), y + Dimensions.Dp(16), Dimensions.Dp(110), Dimensions.Dp(20)), 2);
        y += hdrArtSz + Dimensions.Dp(10);

        // Connected 4 primary tiles (68dp compact height, 2px gap, 24dp outer / 6dp inner)
        int tGap = 2;
        int tW = (availW - tGap * 3) / 4;
        int tH = Dimensions.Dp(68);
        float tileOuterR = Dimensions.DpF(24f);
        float tileInnerR = Dimensions.DpF(6f);
        lyrTileEditRect = new Rectangle(padX, y, tW, tH);
        lyrTileRefetchRect = new Rectangle(padX + (tW + tGap), y, tW, tH);
        lyrTileSourcesRect = new Rectangle(padX + (tW + tGap) * 2, y, tW, tH);
        lyrTileCopyRect = new Rectangle(padX + (tW + tGap) * 3, y, availW - (tW + tGap) * 3, tH);

        DrawLyricsPrimaryTile(g, lyrTileEditRect, IK.Edit, "Edit", sec, onSec, hoverModalBtn == 1, false, tileOuterR, tileInnerR);
        DrawLyricsPrimaryTile(g, lyrTileRefetchRect, IK.Cached, "Refetch", sec, onSec, hoverModalBtn == 2, false, tileInnerR, tileInnerR);
        DrawLyricsPrimaryTile(g, lyrTileSourcesRect, IK.Search, "Sources", lyricsSourcesOpen ? acc : sec, lyricsSourcesOpen ? OnAccentCol() : onSec, hoverModalBtn == 3, lyricsSourcesOpen, tileInnerR, tileInnerR);
        DrawLyricsPrimaryTile(g, lyrTileCopyRect, IK.Copy, "Copy", sec, onSec, hoverModalBtn == 4, false, tileInnerR, tileOuterR);
        y += tH + Dimensions.Dp(12);

        if (lyricsSourcesOpen)
        {
            int srchH = Dimensions.Dp(34);
            lyrSearchBtnRect = new Rectangle(padX, y, availW, srchH);
            bool hoverSearch = hoverModalBtn == 19;
            Color searchFill = hoverSearch ? Theme.Hover(sec, onSec, 0.10f) : sec;
            using (GraphicsPath spSearch = Gfx.Round(lyrSearchBtnRect, Dimensions.Dp(10)))
            using (SolidBrush sbSearch = new SolidBrush(searchFill))
                g.FillPath(sbSearch, spSearch);
            string searchLbl = "Search lyrics...";
            float lblW = Txt.MeasureExact(searchLbl, SheetItemTitleFont);
            float srchIco = Dimensions.DpF(16f), srchGap = Dimensions.DpF(8f);
            float iconX = lyrSearchBtnRect.X + (lyrSearchBtnRect.Width - (srchIco + srchGap + lblW)) * 0.5f;
            Ico.Draw(g, IK.Search, new RectangleF(iconX, lyrSearchBtnRect.Y + (srchH - srchIco) * 0.5f, srchIco, srchIco), onSec);
            Txt.Draw(g, searchLbl, SheetItemTitleFont, onSec, new RectangleF(iconX + srchIco + srchGap, lyrSearchBtnRect.Y, lblW + 10f, lyrSearchBtnRect.Height), 0);
            y += Dimensions.Dp(40);

            int cols = 4;
            int sGap = Dimensions.Dp(6);
            int sW = (availW - sGap * (cols - 1)) / cols;
            int sH = Dimensions.Dp(30);
            for (int s = 0; s < LyrSourceLabels.Length; s++)
            {
                int col = s % cols;
                int row = s / cols;
                Rectangle sr = new Rectangle(padX + col * (sW + sGap), y + row * (sH + sGap), sW, sH);
                lyrSourceOptRects[s] = sr;
                bool activeSrc = LyricsService.Source == LyrSourceIds[s];
                using (GraphicsPath sp2 = Gfx.Round(sr, Dimensions.Dp(10)))
                using (SolidBrush sb2 = new SolidBrush(activeSrc ? acc : (hoverModalBtn == 20 + s ? cardHi : cardCol)))
                    g.FillPath(sb2, sp2);
                Txt.Draw(g, LyrSourceLabels[s], TileLabelFont, activeSrc ? OnAccentCol() : txt, sr, 1);
            }
            y += (sH * 2 + sGap) + Dimensions.Dp(10);
        }
        else
        {
            lyrSearchBtnRect = Rectangle.Empty;
            for (int s = 0; s < lyrSourceOptRects.Length; s++) lyrSourceOptRects[s] = Rectangle.Empty;
        }

        int rowH = Dimensions.Dp(50), rowStep = rowH + 2;
        float rOut = Dimensions.DpF(20f), rIn = Dimensions.DpF(5f);
        int icoPadX = Dimensions.Dp(16), textPadX = Dimensions.Dp(52);
        float rowIco = Dimensions.DpF(24f);
        int swW = Dimensions.Dp(46), swH = Dimensions.Dp(28), swMarginR = Dimensions.Dp(12);
        Color rowCardCol = Theme.CardFill(false);

        // Row: AI translation (gated on configured AI API token)
        bool hasAiTok = IntegrationsService.HasAiToken;
        bool aiTrActive = hasAiTok && IntegrationsService.TranslateLyricsEnabled;
        Rectangle rTr = new Rectangle(padX, y, availW, rowH);
        M3Cards.DrawSegmentedItem(g, rTr, true, false, rOut, rIn, rowCardCol, 0f);
        Color trTitleCol = hasAiTok ? txt : Color.FromArgb(135, txt.R, txt.G, txt.B);
        Ico.Draw(g, IK.Translate, new RectangleF(rTr.X + icoPadX, rTr.Y + (rowH - rowIco) * 0.5f, rowIco, rowIco), hasAiTok ? txt : muted);
        if (hasAiTok)
        {
            Txt.Draw(g, "AI translation for this track", SheetItemTitleFont, trTitleCol, new RectangleF(rTr.X + textPadX, rTr.Y, availW - Dimensions.Dp(116), rowH), 0);
        }
        else
        {
            Txt.Draw(g, "AI translation for this track", SheetItemTitleFont, trTitleCol, new RectangleF(rTr.X + textPadX, rTr.Y + Dimensions.Dp(7), availW - Dimensions.Dp(116), Dimensions.Dp(19)), 0);
            Txt.Draw(g, "Tap to set up AI API token first", SheetItemSubFont, muted, new RectangleF(rTr.X + textPadX, rTr.Y + Dimensions.Dp(26), availW - Dimensions.Dp(116), Dimensions.Dp(17)), 0);
        }
        lyrSwTranslateRect = new Rectangle(rTr.Right - swW - swMarginR, rTr.Y + (rowH - swH) / 2, swW, swH);
        Color swBorder = hasAiTok ? OutlineCol() : Color.FromArgb(90, OutlineCol());
        Color swThumbOff = hasAiTok ? muted : Color.FromArgb(90, muted);
        Gfx.DrawExpressiveSwitch(g, new RectangleF(lyrSwTranslateRect.X, lyrSwTranslateRect.Y, lyrSwTranslateRect.Width, lyrSwTranslateRect.Height),
            aiTrActive ? 1f : 0f, acc, (hasAiTok && hoverModalBtn == 5) ? cardHi : sheetBg, OnAccentCol(), swThumbOff, acc, sheetBg, swBorder);
        y += rowStep;

        // Row: Romanization
        Rectangle rRom = new Rectangle(padX, y, availW, rowH);
        M3Cards.DrawSegmentedItem(g, rRom, false, false, rOut, rIn, rowCardCol, 0f);
        Ico.Draw(g, IK.Globe, new RectangleF(rRom.X + icoPadX, rRom.Y + (rowH - rowIco) * 0.5f, rowIco, rowIco), txt);
        Txt.Draw(g, "Romanization", SheetItemTitleFont, txt, new RectangleF(rRom.X + textPadX, rRom.Y, availW - Dimensions.Dp(116), rowH), 0);
        lyrSwRomanizeRect = new Rectangle(rRom.Right - swW - swMarginR, rRom.Y + (rowH - swH) / 2, swW, swH);
        Gfx.DrawExpressiveSwitch(g, new RectangleF(lyrSwRomanizeRect.X, lyrSwRomanizeRect.Y, lyrSwRomanizeRect.Width, lyrSwRomanizeRect.Height),
            ShowRomanization ? 1f : 0f, acc, hoverModalBtn == 6 ? cardHi : sheetBg, OnAccentCol(), muted, acc, sheetBg, OutlineCol());
        y += rowStep;

        // Row: Lyrics offset (navigates to inline LyricsOffsetEditor on click)
        Rectangle rOff = new Rectangle(padX, y, availW, rowH);
        lyrOffsetRowRect = rOff;
        Color offBg = hoverModalBtn == 7 ? Theme.CardFill(true) : rowCardCol;
        M3Cards.DrawSegmentedItem(g, rOff, false, true, rOut, rIn, offBg, 0f);
        Ico.Draw(g, IK.FastForward, new RectangleF(rOff.X + icoPadX, rOff.Y + (rowH - rowIco) * 0.5f, rowIco, rowIco), txt);
        Txt.Draw(g, "Lyrics offset", SheetItemTitleFont, txt, new RectangleF(rOff.X + textPadX, rOff.Y + Dimensions.Dp(7), Dimensions.Dp(180), Dimensions.Dp(19)), 0);
        Txt.Draw(g, (LyricsOffsetMs > 0 ? "+" : "") + LyricsOffsetMs + " ms", SheetItemSubFont, acc, new RectangleF(rOff.X + textPadX, rOff.Y + Dimensions.Dp(26), Dimensions.Dp(180), Dimensions.Dp(17)), 0);
        float chevSz = Dimensions.DpF(18f);
        Ico.Draw(g, IK.ChevronRight, new RectangleF(rOff.Right - Dimensions.Dp(32), rOff.Y + (rowH - chevSz) * 0.5f, chevSz, chevSz), hoverModalBtn == 7 ? txt : muted);
    }

    void DrawLyricsPrimaryTile(Graphics g, Rectangle r, IK icon, string label, Color bg, Color fg, bool hot, bool selected, float leftR, float rightR)
    {
        Color fill = (hot && !selected) ? Theme.Hover(bg, fg, 0.08f) : bg;
        using (GraphicsPath p = Gfx.AsymRoundF(new RectangleF(r.X, r.Y, r.Width, r.Height), leftR, rightR))
        using (SolidBrush b = new SolidBrush(fill))
            g.FillPath(b, p);
        float ico = Dimensions.DpF(22f);
        Ico.Draw(g, icon, new RectangleF(r.X + (r.Width - ico) * 0.5f, r.Y + Dimensions.DpF(12f), ico, ico), fg);
        Txt.Draw(g, label, TileLabelFont, fg, new RectangleF(r.X + 4, r.Y + Dimensions.Dp(38), r.Width - 8, Dimensions.Dp(18)), 1);
    }
}
