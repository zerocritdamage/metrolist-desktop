using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

// Centered flat Material 3 date range picker modal matching Android reference.
sealed class StatisticsDateRangeOverlay : SheetOverlayBase
{
    static readonly string[] ModeLabels = new string[]
    {
        "Custom range",
        "Week (Monday\u2013Sunday)",
        "Week (Friday\u2013Thursday)",
        "Month",
        "Year"
    };
    static readonly string[] WeekdayHeaders = new string[] { "S", "M", "T", "W", "T", "F", "S" };

    Action<DateTime, DateTime> onApply;
    int periodMode = 0; // 0=Custom, 1=Mon-Sun, 2=Fri-Thu, 3=Month, 4=Year
    bool editMode = false;
    bool pickingEnd = false;
    DateTime selStart = DateTime.Today;
    DateTime selEnd = DateTime.Today;
    DateTime viewMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

    float chipScrollX = 0f;
    float chipMaxScrollX = 0f;
    bool chipDragging = false;
    bool chipDragMoved = false;
    int chipDragStartX = 0;
    float chipDragStartScroll = 0f;

    int hoverZone = 0; // 0=none, 1=edit, 2=prevM, 3=nextM, 4=cancel, 5=apply, 100+i=chip, 200+d=day
    int pressedZone = 0;

    Rectangle cardRect, chipViewportRect, editBtnRect, prevMonthRect, nextMonthRect, calAreaRect, cancelRect, applyRect;
    Rectangle startInputBoxRect, endInputBoxRect;
    readonly Rectangle[] chipRects = new Rectangle[5];
    readonly Rectangle[] dayRects = new Rectangle[42];
    readonly DateTime[] dayDates = new DateTime[42];

    CueTextBox tbStart;
    CueTextBox tbEnd;
    bool syncingInputs = false;
    string inputError = "";

    protected override bool SupportsGpuSheet { get { return true; } }

    public StatisticsDateRangeOverlay()
    {
        tbStart = new CueTextBox();
        tbStart.BorderStyle = BorderStyle.None;
        tbStart.Placeholder = "YYYY-MM-DD";
        tbStart.Visible = false;
        tbStart.MaxLength = 10;
        tbStart.TextChanged += OnManualInputChanged;
        Controls.Add(tbStart);

        tbEnd = new CueTextBox();
        tbEnd.BorderStyle = BorderStyle.None;
        tbEnd.Placeholder = "YYYY-MM-DD";
        tbEnd.Visible = false;
        tbEnd.MaxLength = 10;
        tbEnd.TextChanged += OnManualInputChanged;
        Controls.Add(tbEnd);
    }

    public static void ComputeCalendarPeriodRange(int mode, DateTime anchor, out DateTime start, out DateTime end)
    {
        DateTime d = anchor.Date;
        if (mode == 1)
        {
            int back = ((int)d.DayOfWeek + 6) % 7;
            start = d.AddDays(-back);
            end = start.AddDays(6);
        }
        else if (mode == 2)
        {
            int back = ((int)d.DayOfWeek - (int)DayOfWeek.Friday + 7) % 7;
            start = d.AddDays(-back);
            end = start.AddDays(6);
        }
        else if (mode == 3)
        {
            start = new DateTime(d.Year, d.Month, 1);
            end = start.AddMonths(1).AddDays(-1);
        }
        else if (mode == 4)
        {
            start = new DateTime(d.Year, 1, 1);
            end = new DateTime(d.Year, 12, 31);
        }
        else
        {
            start = d;
            end = d;
        }
    }

    public void ShowPicker(Control host, DateTime initialFrom, DateTime initialTo, Action<DateTime, DateTime> onApply)
    {
        if (host == null || host.IsDisposed) return;
        this.onApply = onApply;
        DateTime today = DateTime.Today;
        DateTime a = initialFrom.Date > today ? today : initialFrom.Date;
        DateTime b = initialTo.Date > today ? today : initialTo.Date;
        if (a > b) { DateTime tmp = a; a = b; b = tmp; }
        selStart = a;
        selEnd = b;
        periodMode = 0;
        editMode = false;
        pickingEnd = false;
        inputError = "";
        chipScrollX = 0f;
        hoverZone = 0;
        pressedZone = 0;
        viewMonth = new DateTime(b.Year, b.Month, 1);
        SyncInputValues();
        SyncInputVisibility();
        CaptureHostBackdrop(host);
        ComputeLayout(0);
        AnimateSheetOpen("statsDateDlg", 0f, 180, null);
    }

    public override bool HandleEscape()
    {
        if (!Visible || closing) return false;
        CloseOverlay(false);
        return true;
    }

    public override void CloseOverlay()
    {
        CloseOverlay(false);
    }

    public void CloseOverlay(bool immediate)
    {
        hoverZone = 0;
        pressedZone = 0;
        chipDragging = false;
        if (tbStart != null) tbStart.Visible = false;
        if (tbEnd != null) tbEnd.Visible = false;
        AnimateSheetClose("statsDateDlg", 140, immediate, false, null);
    }

    void SyncInputValues()
    {
        syncingInputs = true;
        try
        {
            tbStart.Text = selStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            tbEnd.Text = selEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        finally
        {
            syncingInputs = false;
        }
    }

    void SyncInputVisibility()
    {
        bool show = Visible && !closing && editMode && sheetAnim >= 0.96f;
        Color boxBg = Theme.SurfaceContainer;
        tbStart.BackColor = boxBg;
        tbStart.ForeColor = Theme.Text;
        tbStart.PlaceholderColor = Theme.Muted;
        tbStart.Font = Theme.Body;
        tbEnd.BackColor = boxBg;
        tbEnd.ForeColor = Theme.Text;
        tbEnd.PlaceholderColor = Theme.Muted;
        tbEnd.Font = Theme.Body;

        if (show)
        {
            int px = Dimensions.Dp(12);
            int th = Math.Max(18, tbStart.PreferredHeight);
            tbStart.SetBounds(startInputBoxRect.X + px, startInputBoxRect.Y + (startInputBoxRect.Height - th) / 2,
                Math.Max(40, startInputBoxRect.Width - px * 2), th);
            tbEnd.SetBounds(endInputBoxRect.X + px, endInputBoxRect.Y + (endInputBoxRect.Height - th) / 2,
                Math.Max(40, endInputBoxRect.Width - px * 2), th);
        }
        if (tbStart.Visible != show) tbStart.Visible = show;
        if (tbEnd.Visible != show) tbEnd.Visible = show;
    }

    void OnManualInputChanged(object sender, EventArgs e)
    {
        if (syncingInputs || !editMode) return;
        DateTime d1, d2;
        bool ok1 = DateTime.TryParseExact(tbStart.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d1);
        bool ok2 = DateTime.TryParseExact(tbEnd.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d2);
        if (!ok1 || !ok2)
        {
            inputError = "Use YYYY-MM-DD format";
            Invalidate();
            return;
        }
        DateTime today = DateTime.Today;
        DateTime minD = new DateTime(2015, 1, 1);
        if (d1 < minD || d2 < minD || d1 > today || d2 > today)
        {
            inputError = "Dates must be between 2015-01-01 and today";
            Invalidate();
            return;
        }
        if (d1 > d2) { DateTime tmp = d1; d1 = d2; d2 = tmp; }
        inputError = "";
        selStart = d1.Date;
        selEnd = d2.Date;
        viewMonth = new DateTime(selEnd.Year, selEnd.Month, 1);
        Invalidate();
    }

    bool CanAdvanceMonth()
    {
        DateTime curMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        return viewMonth < curMonth;
    }

    bool CanGoPrevMonth()
    {
        return viewMonth > new DateTime(2015, 1, 1);
    }

    void StepMonth(int delta)
    {
        if (delta < 0 && CanGoPrevMonth())
        {
            viewMonth = viewMonth.AddMonths(-1);
            Invalidate();
        }
        else if (delta > 0 && CanAdvanceMonth())
        {
            viewMonth = viewMonth.AddMonths(1);
            Invalidate();
        }
    }

    void ComputeLayout(int yOff)
    {
        int maxW = Math.Max(Dimensions.Dp(268), Width - Dimensions.Dp(28));
        int cardW = Math.Min(maxW, Dimensions.Dp(356));
        int maxH = Math.Max(Dimensions.Dp(360), Height - Dimensions.Dp(36));
        int cardH = editMode ? Math.Min(maxH, Dimensions.Dp(360)) : Math.Min(maxH, Dimensions.Dp(532));
        int cx = (Width - cardW) / 2;
        int cy = (Height - cardH) / 2 + yOff;
        cardRect = new Rectangle(cx, cy, cardW, cardH);

        int padX = Dimensions.Dp(18);
        int chipTop = cy + Dimensions.Dp(16);
        int chipH = Dimensions.Dp(34);
        chipViewportRect = new Rectangle(cx + padX, chipTop, Math.Max(60, cardW - padX * 2), chipH);

        int chipGap = Dimensions.Dp(8);
        int totalChipW = 0;
        int[] cw = new int[ModeLabels.Length];
        for (int i = 0; i < ModeLabels.Length; i++)
        {
            cw[i] = (int)Math.Ceiling(Txt.MeasureExact(ModeLabels[i], Theme.SmallBold)) + Dimensions.Dp(26);
            totalChipW += cw[i] + (i > 0 ? chipGap : 0);
        }
        chipMaxScrollX = Math.Max(0, totalChipW - chipViewportRect.Width);
        if (chipScrollX < 0f) chipScrollX = 0f;
        if (chipScrollX > chipMaxScrollX) chipScrollX = chipMaxScrollX;

        int rx = chipViewportRect.X - (int)Math.Round(chipScrollX);
        for (int i = 0; i < ModeLabels.Length; i++)
        {
            chipRects[i] = new Rectangle(rx, chipTop, cw[i], chipH);
            rx += cw[i] + chipGap;
        }

        int editSz = Dimensions.Dp(36);
        int hdrTop = chipTop + chipH + Dimensions.Dp(14);
        editBtnRect = new Rectangle(cx + cardW - padX - editSz, hdrTop + Dimensions.Dp(16), editSz, editSz);

        int divY = hdrTop + Dimensions.Dp(58);
        int actBtnH = Dimensions.Dp(36);
        int actY = cy + cardH - actBtnH - Dimensions.Dp(12);
        int applyW = Dimensions.Dp(74);
        int cancelW = Dimensions.Dp(78);
        applyRect = new Rectangle(cx + cardW - padX - applyW, actY, applyW, actBtnH);
        cancelRect = new Rectangle(applyRect.Left - Dimensions.Dp(6) - cancelW, actY, cancelW, actBtnH);

        if (editMode)
        {
            int boxH = Dimensions.Dp(42);
            startInputBoxRect = new Rectangle(cx + padX, divY + Dimensions.Dp(26), cardW - padX * 2, boxH);
            endInputBoxRect = new Rectangle(cx + padX, startInputBoxRect.Bottom + Dimensions.Dp(26), cardW - padX * 2, boxH);
            calAreaRect = Rectangle.Empty;
            prevMonthRect = Rectangle.Empty;
            nextMonthRect = Rectangle.Empty;
            for (int i = 0; i < 42; i++) dayRects[i] = Rectangle.Empty;
        }
        else
        {
            startInputBoxRect = Rectangle.Empty;
            endInputBoxRect = Rectangle.Empty;
            int wkY = divY + Dimensions.Dp(10);
            int wkH = Dimensions.Dp(24);
            int mHdrY = wkY + wkH + Dimensions.Dp(6);
            int navSz = Dimensions.Dp(32);
            nextMonthRect = new Rectangle(cx + cardW - padX - navSz, mHdrY, navSz, navSz);
            prevMonthRect = new Rectangle(nextMonthRect.Left - Dimensions.Dp(4) - navSz, mHdrY, navSz, navSz);

            int gridTop = mHdrY + navSz + Dimensions.Dp(6);
            int summaryTop = actY - Dimensions.Dp(44);
            int availGridH = Math.Max(Dimensions.Dp(168), summaryTop - gridTop - Dimensions.Dp(6));
            int availGridW = cardW - padX * 2;
            int cellW = availGridW / 7;
            int cellH = Math.Min(Dimensions.Dp(40), availGridH / 6);
            int gridW = cellW * 7;
            int gridX = cx + (cardW - gridW) / 2;
            calAreaRect = new Rectangle(gridX, gridTop, gridW, cellH * 6);

            DateTime firstOfMonth = new DateTime(viewMonth.Year, viewMonth.Month, 1);
            int leadingBlanks = (int)firstOfMonth.DayOfWeek;
            int daysInMonth = DateTime.DaysInMonth(viewMonth.Year, viewMonth.Month);
            for (int slot = 0; slot < 42; slot++)
            {
                int dayNum = slot - leadingBlanks + 1;
                if (dayNum < 1 || dayNum > daysInMonth)
                {
                    dayRects[slot] = Rectangle.Empty;
                    dayDates[slot] = DateTime.MinValue;
                    continue;
                }
                int col = slot % 7;
                int row = slot / 7;
                dayRects[slot] = new Rectangle(gridX + col * cellW, gridTop + row * cellH, cellW, cellH);
                dayDates[slot] = new DateTime(viewMonth.Year, viewMonth.Month, dayNum);
            }
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width > 0 && Height > 0)
        {
            ComputeLayout(0);
            SyncInputVisibility();
        }
    }

    protected override bool TryDescribeGpuSheet(out int dimAlpha, out Rectangle settledBounds,
        out Rectangle drawBounds, out float sheetOpacity, out string contentSig)
    {
        ComputeLayout(0);
        bool ok = DescribeScaleModalGpu(cardRect, 4, 0.94f, 148f, 112f, out dimAlpha, out settledBounds, out drawBounds, out sheetOpacity);
        contentSig = string.Concat(
            settledBounds.Width, "x", settledBounds.Height, "|", Dimensions.ScaleVersion, "|",
            Theme.SurfaceContainerHigh.ToArgb(), "|", Theme.Accent.ToArgb(), "|", Theme.Text.ToArgb(), "|",
            Theme.LightMode ? 1 : 0, "|", periodMode, "|", editMode ? 1 : 0, "|", pickingEnd ? 1 : 0, "|",
            selStart.Ticks, "|", selEnd.Ticks, "|", viewMonth.Ticks, "|",
            (int)Math.Round(chipScrollX * 2f), "|", hoverZone, "|", pressedZone, "|", inputError);
        SyncInputVisibility();
        return ok;
    }

    protected override void PaintGpuSheetContent(Graphics g, Rectangle settledBounds)
    {
        ComputeLayout(0);
        PaintModalContent(g);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        ComputeLayout(0);
        PaintScaleModalFallback(g, cardRect, 0.94f, 148f, 112f, PaintModalContent);
        SyncInputVisibility();
    }

    void PaintModalContent(Graphics g)
    {
        if (cardRect.Width < 40 || cardRect.Height < 40) return;

        float rad = Dimensions.DpF(28f);
        RectangleF cardRf = new RectangleF(cardRect.X, cardRect.Y, cardRect.Width, cardRect.Height);
        using (SolidBrush cb = new SolidBrush(Theme.SurfaceContainerHigh))
            Gfx.FillRoundF(g, cardRf, rad, cb);
        using (GraphicsPath borderP = Gfx.RoundF(cardRf, rad))
        using (Pen bp = new Pen(Color.FromArgb(44, Theme.OutlineVariant), 1f))
            g.DrawPath(bp, borderP);

        int padX = Dimensions.Dp(18);
        // 1. Scrollable preset mode chips
        GraphicsState st = g.Save();
        g.SetClip(chipViewportRect, CombineMode.Intersect);
        for (int i = 0; i < ModeLabels.Length; i++)
        {
            Rectangle cr = chipRects[i];
            if (cr.Right < chipViewportRect.Left - 2 || cr.Left > chipViewportRect.Right + 2) continue;
            bool active = (i == periodMode);
            bool hot = (hoverZone == 100 + i && !chipDragging);
            bool prs = (pressedZone == 100 + i && !chipDragging);
            Color baseBg = active ? Theme.SecondaryContainer : Theme.SurfaceContainer;
            Color fg = active ? Theme.OnSecondaryContainer : Theme.Text;
            Color fill = M3Buttons.ApplyStateLayer(baseBg, fg, hot ? 1f : 0f, prs ? 1f : 0f);
            RectangleF crRf = new RectangleF(cr.X, cr.Y, cr.Width, cr.Height);
            using (SolidBrush sb = new SolidBrush(fill))
                Gfx.FillRoundF(g, crRf, cr.Height * 0.5f, sb);
            Txt.Draw(g, ModeLabels[i], active ? Theme.SmallBold : Theme.Small, fg, crRf, 1);
        }
        g.Restore(st);

        // 2. Title + date headline + edit toggle
        int hdrTop = chipViewportRect.Bottom + Dimensions.Dp(14);
        string subTitle = (periodMode == 0) ? "Select dates" : "Select a date";
        Txt.Draw(g, subTitle, Theme.Small, Theme.Muted,
            new RectangleF(cardRect.X + padX, hdrTop, cardRect.Width - padX * 2 - Dimensions.Dp(40), Dimensions.Dp(18)), 0);

        string headline = FormatShortDate(selStart) + " \u2013 " + FormatShortDate(selEnd);
        Txt.Draw(g, headline, Theme.TitleMedium, Theme.Text,
            new RectangleF(cardRect.X + padX, hdrTop + Dimensions.Dp(20), Math.Max(40, editBtnRect.Left - cardRect.X - padX - Dimensions.Dp(6)), Dimensions.Dp(32)), 0);

        M3Buttons.DrawIconButton(g, editBtnRect, editMode ? IK.List : IK.Edit, false,
            editMode ? Theme.SecondaryContainer : Color.Transparent,
            editMode ? Theme.OnSecondaryContainer : Theme.Muted,
            Color.Transparent, editBtnRect.Height * 0.5f,
            hoverZone == 1 ? 1f : 0f, pressedZone == 1 ? 1f : 0f, true, Dimensions.DpF(18f));

        int divY = hdrTop + Dimensions.Dp(58);
        using (Pen divP = new Pen(Color.FromArgb(40, Theme.OutlineVariant), 1f))
            g.DrawLine(divP, cardRect.X, divY, cardRect.Right, divY);

        if (editMode)
        {
            PaintManualInputMode(g, padX, divY);
        }
        else
        {
            PaintCalendarMode(g, padX, divY);
        }

        // 3. Bottom 2-line formatted summary + Cancel / Apply buttons
        int actY = applyRect.Y;
        int summaryTop = actY - Dimensions.Dp(44);
        Txt.Draw(g, selStart.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture) + " \u2013",
            Theme.Small, Theme.Muted, new RectangleF(cardRect.X + padX, summaryTop, cardRect.Width - padX * 2, Dimensions.Dp(18)), 0);
        Txt.Draw(g, selEnd.ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture),
            Theme.Small, Theme.Muted, new RectangleF(cardRect.X + padX, summaryTop + Dimensions.Dp(18), cardRect.Width - padX * 2, Dimensions.Dp(18)), 0);

        bool canApply = string.IsNullOrEmpty(inputError);
        M3Buttons.DrawButton(g, cancelRect, "Cancel", Theme.BodyBold, null, false,
            M3ButtonStyle.Text, hoverZone == 4 ? 1f : 0f, pressedZone == 4 ? 1f : 0f, true);
        M3Buttons.DrawButton(g, applyRect, "Apply", Theme.BodyBold, null, false,
            M3ButtonStyle.Text, hoverZone == 5 ? 1f : 0f, pressedZone == 5 ? 1f : 0f, canApply);
    }

    void PaintManualInputMode(Graphics g, int padX, int divY)
    {
        Txt.Draw(g, "Start date (YYYY-MM-DD)", Theme.LabelSmall, Theme.Muted,
            new RectangleF(startInputBoxRect.X, startInputBoxRect.Y - Dimensions.Dp(18), startInputBoxRect.Width, Dimensions.Dp(16)), 0);
        using (SolidBrush sb = new SolidBrush(Theme.SurfaceContainer))
            Gfx.FillRoundF(g, startInputBoxRect, Dimensions.DpF(12f), sb);
        using (GraphicsPath gp = Gfx.RoundF(startInputBoxRect, Dimensions.DpF(12f)))
        using (Pen bp = new Pen(Color.FromArgb(65, Theme.OutlineVariant), 1f))
            g.DrawPath(bp, gp);

        Txt.Draw(g, "End date (YYYY-MM-DD)", Theme.LabelSmall, Theme.Muted,
            new RectangleF(endInputBoxRect.X, endInputBoxRect.Y - Dimensions.Dp(18), endInputBoxRect.Width, Dimensions.Dp(16)), 0);
        using (SolidBrush sb = new SolidBrush(Theme.SurfaceContainer))
            Gfx.FillRoundF(g, endInputBoxRect, Dimensions.DpF(12f), sb);
        using (GraphicsPath gp = Gfx.RoundF(endInputBoxRect, Dimensions.DpF(12f)))
        using (Pen bp = new Pen(Color.FromArgb(65, Theme.OutlineVariant), 1f))
            g.DrawPath(bp, gp);

        if (!string.IsNullOrEmpty(inputError))
        {
            Txt.Draw(g, inputError, Theme.LabelSmall, Color.FromArgb(235, 118, 118),
                new RectangleF(cardRect.X + padX, endInputBoxRect.Bottom + Dimensions.Dp(8), cardRect.Width - padX * 2, Dimensions.Dp(18)), 0);
        }
    }

    void PaintCalendarMode(Graphics g, int padX, int divY)
    {
        int wkY = divY + Dimensions.Dp(10);
        int wkH = Dimensions.Dp(24);
        int cellW = calAreaRect.Width / 7;
        for (int c = 0; c < 7; c++)
        {
            Txt.Draw(g, WeekdayHeaders[c], Theme.SmallBold, Theme.Muted,
                new RectangleF(calAreaRect.X + c * cellW, wkY, cellW, wkH), 1);
        }

        int mHdrY = prevMonthRect.Y;
        string mLbl = viewMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        Txt.Draw(g, mLbl, Theme.BodyBold, Theme.Text,
            new RectangleF(cardRect.X + padX, mHdrY, Math.Max(60, prevMonthRect.Left - cardRect.X - padX - Dimensions.Dp(4)), prevMonthRect.Height), 0);

        M3Buttons.DrawIconButton(g, prevMonthRect, IK.ChevronLeft, false, Color.Transparent, Theme.Text,
            Color.Transparent, prevMonthRect.Height * 0.5f, hoverZone == 2 ? 1f : 0f, pressedZone == 2 ? 1f : 0f,
            CanGoPrevMonth(), Dimensions.DpF(20f));
        M3Buttons.DrawIconButton(g, nextMonthRect, IK.ChevronRight, false, Color.Transparent, Theme.Text,
            Color.Transparent, nextMonthRect.Height * 0.5f, hoverZone == 3 ? 1f : 0f, pressedZone == 3 ? 1f : 0f,
            CanAdvanceMonth(), Dimensions.DpF(20f));

        DateTime today = DateTime.Today;
        Color bandCol = Color.FromArgb(Theme.LightMode ? 44 : 58, Theme.Accent);
        for (int slot = 0; slot < 42; slot++)
        {
            Rectangle dr = dayRects[slot];
            if (dr.IsEmpty) continue;
            DateTime d = dayDates[slot];
            bool future = d > today;
            bool inRange = (d >= selStart && d <= selEnd);
            bool isStart = (d == selStart);
            bool isEnd = (d == selEnd);
            bool isToday = (d == today);
            bool isRangeMulti = (selEnd > selStart);

            float circSz = Math.Min(dr.Width, dr.Height) - Dimensions.DpF(4f);
            float circX = dr.X + (dr.Width - circSz) * 0.5f;
            float circY = dr.Y + (dr.Height - circSz) * 0.5f;
            RectangleF circRf = new RectangleF(circX, circY, circSz, circSz);

            if (inRange && isRangeMulti)
            {
                using (SolidBrush bb = new SolidBrush(bandCol))
                {
                    if (isStart) g.FillRectangle(bb, dr.X + dr.Width * 0.5f, circY, dr.Width * 0.5f, circSz);
                    else if (isEnd) g.FillRectangle(bb, dr.X, circY, dr.Width * 0.5f, circSz);
                    else g.FillRectangle(bb, dr.X, circY, dr.Width, circSz);
                }
            }

            if (isStart || isEnd)
            {
                using (SolidBrush sb = new SolidBrush(Theme.Accent))
                    g.FillEllipse(sb, circRf);
            }
            else if (!future && hoverZone == 200 + slot)
            {
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(30, Theme.Text)))
                    g.FillEllipse(hb, circRf);
            }
            else if (isToday)
            {
                using (Pen tp = new Pen(Theme.Accent, 1.25f))
                    g.DrawEllipse(tp, circRf);
            }

            Color fg = (isStart || isEnd) ? Theme.OnAccent
                : (future ? Color.FromArgb(85, Theme.Muted) : Theme.Text);
            Txt.Draw(g, d.Day.ToString(CultureInfo.InvariantCulture), (isStart || isEnd || isToday) ? Theme.SmallBold : Theme.Small, fg, dr, 1);
        }
    }

    static string FormatShortDate(DateTime d)
    {
        return d.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
    }

    int HitZone(Point p)
    {
        if (chipViewportRect.Contains(p))
        {
            for (int i = 0; i < ModeLabels.Length; i++)
                if (chipRects[i].Contains(p)) return 100 + i;
            return 0;
        }
        if (editBtnRect.Contains(p)) return 1;
        if (!editMode)
        {
            if (CanGoPrevMonth() && prevMonthRect.Contains(p)) return 2;
            if (CanAdvanceMonth() && nextMonthRect.Contains(p)) return 3;
            for (int s = 0; s < 42; s++)
            {
                if (!dayRects[s].IsEmpty && dayDates[s] <= DateTime.Today && dayRects[s].Contains(p))
                    return 200 + s;
            }
        }
        if (cancelRect.Contains(p)) return 4;
        if (string.IsNullOrEmpty(inputError) && applyRect.Contains(p)) return 5;
        return 0;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (!cardRect.Contains(e.Location))
        {
            CloseOverlay(false);
            return;
        }
        if (chipViewportRect.Contains(e.Location))
        {
            chipDragging = true;
            chipDragMoved = false;
            chipDragStartX = e.X;
            chipDragStartScroll = chipScrollX;
            Capture = true;
        }
        pressedZone = HitZone(e.Location);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (chipDragging)
        {
            int dx = e.X - chipDragStartX;
            if (Math.Abs(dx) > 4) chipDragMoved = true;
            if (chipDragMoved && chipMaxScrollX > 0f)
            {
                chipScrollX = Math.Max(0f, Math.Min(chipMaxScrollX, chipDragStartScroll - dx));
                Invalidate();
            }
            Cursor = chipMaxScrollX > 0f ? AppCursors.Grabbing : AppCursors.Hand;
            return;
        }
        int hz = HitZone(e.Location);
        if (hz != hoverZone)
        {
            hoverZone = hz;
            Invalidate();
        }
        Cursor = hz > 0 ? AppCursors.Hand : (chipViewportRect.Contains(e.Location) && chipMaxScrollX > 0f ? AppCursors.Grab : AppCursors.Default);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        bool wasChipDrag = chipDragging && chipDragMoved;
        chipDragging = false;
        chipDragMoved = false;
        Capture = false;
        int pz = pressedZone;
        pressedZone = 0;
        if (e.Button != MouseButtons.Left || wasChipDrag) { Invalidate(); return; }

        int hz = HitZone(e.Location);
        if (hz != pz || hz == 0) { Invalidate(); return; }

        if (hz == 1)
        {
            editMode = !editMode;
            inputError = "";
            SyncInputValues();
            ComputeLayout(0);
            SyncInputVisibility();
            Invalidate();
        }
        else if (hz == 2) StepMonth(-1);
        else if (hz == 3) StepMonth(1);
        else if (hz == 4) CloseOverlay(false);
        else if (hz == 5)
        {
            if (!string.IsNullOrEmpty(inputError)) return;
            Action<DateTime, DateTime> cb = onApply;
            DateTime a = selStart, b = selEnd;
            CloseOverlay(false);
            if (cb != null) cb(a, b);
        }
        else if (hz >= 100 && hz < 105)
        {
            periodMode = hz - 100;
            pickingEnd = false;
            if (periodMode > 0)
            {
                DateTime s, en;
                ComputeCalendarPeriodRange(periodMode, selStart, out s, out en);
                DateTime today = DateTime.Today;
                if (s > today) s = today;
                if (en > today) en = today;
                selStart = s;
                selEnd = en;
                viewMonth = new DateTime(selEnd.Year, selEnd.Month, 1);
                SyncInputValues();
            }
            Invalidate();
        }
        else if (hz >= 200 && hz < 242)
        {
            DateTime picked = dayDates[hz - 200];
            if (picked == DateTime.MinValue || picked > DateTime.Today) return;
            if (periodMode == 0)
            {
                if (!pickingEnd)
                {
                    selStart = picked;
                    selEnd = picked;
                    pickingEnd = true;
                }
                else
                {
                    if (picked < selStart)
                    {
                        selEnd = selStart;
                        selStart = picked;
                    }
                    else
                    {
                        selEnd = picked;
                    }
                    pickingEnd = false;
                }
            }
            else
            {
                DateTime s, en;
                ComputeCalendarPeriodRange(periodMode, picked, out s, out en);
                DateTime today = DateTime.Today;
                if (s > today) s = today;
                if (en > today) en = today;
                selStart = s;
                selEnd = en;
            }
            SyncInputValues();
            Invalidate();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (chipViewportRect.Contains(e.Location) && chipMaxScrollX > 0f)
        {
            chipScrollX = Math.Max(0f, Math.Min(chipMaxScrollX, chipScrollX - e.Delta * 0.6f));
            Invalidate();
        }
        else if (!editMode && calAreaRect.Contains(e.Location))
        {
            StepMonth(e.Delta > 0 ? -1 : 1);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverZone != 0) { hoverZone = 0; Invalidate(); }
    }
}
